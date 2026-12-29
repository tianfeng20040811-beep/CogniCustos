using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// User test 12-06 (#19): a calendar item in a picture or in pasted text. The program, not a model, finds the date and
/// the time span; when the student's own words name another day it asks first (two buttons) instead of staging; and when
/// a turn staged something, the closing sentence is the program's, never a model's "added" or "confirmed".
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>A question waiting for its answer: which date to use.</summary>
    private sealed record PendingDateChoice(ImageEventCandidate Item, DateTime Said, string SaidWords, string Kind, string SaidLabel, string SourceLabel);

    private PendingDateChoice? _dateChoice;

    /// <summary>Review round 3 (RC-1): the picture items just listed (WhichOne), in memory only, for the next message.</summary>
    private IReadOnlyList<ImageEventCandidate>? _whichChoice;

    /// <summary>
    /// Review round 3 (RC-1): the message after a picture's listing names exactly one listed item by its date or its title
    /// ("加 12/18 那个"): that item is staged from the remembered picture. Null otherwise; the listing is dropped either way.
    /// </summary>
    private async Task<ChatReply?> AnswerWhichAsync(string message, CancellationToken ct)
    {
        // design 22a, P3 (line F's ruling 12-10): a typed answer to a picture's listing ("第二个", "新的那个", "原来的", "都加",
        // "周五那个", "小组展示那个") picks from that listing: the program first, then the intent frame's pick against the listed
        // items, then the same buttons again with "which one?"; the listing is never dropped and no date is asked for.
        // A question about something else passes on with the listing kept (line A's reading, 待定 A｜22a)
        // design 22a, M11: after a card, "第三个" or "剩下的都加" is read by the program alone
        // design 57, R3: a message that brings a notice of its own answers no listing: "move it to Friday:" over a notice was read as a pick by the
        // title in it, and put the old item under To confirm
        if (_whichChoice is null && SplitAttached(message) is not null) return null;
        // design 48, 4-9: the day a screenshot's message was sent, typed
        if (_whichChoice is null && await AnswerSentDayAsync(message, ct).ConfigureAwait(false) is { } sent) return sent;
        if (_whichChoice is null && CurrentFrame is { Waiting: "none" } after && after.Candidates.Count > 0 && (after.StagedPicks.Count > 0 || after.Aside || _apSure == _sentenceFrom && ApPicksNow(message.Trim())))
        {
            var named = message.Trim();
            if (await PickAfterStagingAsync(after, named, FrameClock().Date, ct).ConfigureAwait(false) is { } more)
            {
                _usedPicture = true;
                RecordRequest(named, new Trace { Model = "program:frame" }, more.Answer, null);
                return more;
            }
        }

        if (_whichChoice is null && CurrentFrame is { Waiting: "which" } open && open.Candidates.Count > 0)
        {
            var words = message.Trim();
            var today = FrameClock().Date;
            if (await PickFromListingAsync(open, words, today, ct).ConfigureAwait(false) is { } picked)
            {
                _usedPicture = true;
                RecordRequest(words, new Trace { Model = "program:frame" }, picked.Answer, null);
                return picked;
            }

            return null;
        }

        if (_whichChoice is not { } listed) return null;
        _whichChoice = null;
        var m = message.Trim();
        if (MoveWords.IsMatch(m) || !(IsChangeRequest(m) || (m.Length <= 20 && m.IndexOfAny(['?', '？']) < 0))) return null;
        // user test 12-07: "两个都要" after the listing: every item shown in it (all future ones), each its own proposal, from the
        // picture; before, the message went to the model, which said "已经把这两个任务都添加到日历了" and staged nothing
        if (AsksForAll(m, listed.Count))
        {
            // review 12-07 (#4): only what was really put in is counted; an item already waiting or already in the calendar
            // is named with the reason instead
            if (await AskSentFirstAsync(listed.Take(5).ToList(), listed, m, ct).ConfigureAwait(false) is { } sentAll) return sentAll;   // design 48, 4-9
            var staged = new List<ImageEventCandidate>();
            var skipped = new List<string>();
            foreach (var item in listed.Take(5))
            {
                var (why, id) = await StageItemAsync(item, "image", ct).ConfigureAwait(false);
                if (id is not null) staged.Add(item);
                else skipped.Add(PromptLanguage.A($"{StagedTruth.Line(item)}：{why}", $"{StagedTruth.Line(item)}: {why}"));
            }

            var parts = new List<string>();
            if (staged.Count > 0) parts.Add(StagedTruth.Several(staged));
            parts.AddRange(skipped);
            return ChatReply.Of(string.Join("\n", parts)) with { ByProgram = true };
        }

        // design 22a, section 9 (line F 12-10): the same reading as with an intent frame: a date, the title words that set one
        // item apart, an ordinal ("第二个"), new or old; other words leave the listing as it is
        if (ProgramPick(listed, m, FrameClock().Date) is not { Count: 1 } listedPick)
        {
            _whichChoice = listed;
            return null;
        }

        if (await AskSentFirstAsync(listedPick, listed, m, ct).ConfigureAwait(false) is { } sentOne) return sentOne;   // design 48, 4-9
        var (sentence, _) = await StageItemAsync(listedPick[0], "image", ct).ConfigureAwait(false);
        return ChatReply.Of(sentence) with { ByProgram = true };
    }

    /// <summary>
    /// User test 12-07: a word that takes in every listed item, wherever it stands ("这俩都帮我加一下", "都给我加上", "这些加上",
    /// "add them all"); the words around it are checked by <see cref="AllFiller"/>, not by a fixed phrase.
    /// </summary>
    private static readonly Regex AllWords = new(
        // pre-push review 12-07: 所有 / 每个 / everything
        @"都|全|一起|这些|它们|所有|每个|每一个|\b(?:all|them|these|everything|every|each)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// A number of items ("两个", "俩", "三个", "3 条", "both", "three"): every item only when it is the number listed; "两个都要"
    /// after three items does not say which two.
    /// </summary>
    private static readonly Regex CountWords = new(
        // pre-push review 12-07: a bare digit next to "all" or 都 ("add all 3", "3都要")
        @"(?<n>两|俩|二|三|四|五)(?:个|条|项|样)?|(?<![\d/:.])(?<n>[2-5])\s*(?:个|条|项)|\b(?<n>both|two|three|four|five)\b"
        + @"|(?<=\ball\s+)(?<n>[2-5])\b|(?<![\d/:.])(?<n>[2-5])\s*(?=都|全)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static int Count(Match said) => said.Groups["n"].Value.ToLowerInvariant() switch
    {
        "两" or "俩" or "二" or "2" or "both" or "two" => 2,
        "三" or "3" or "three" => 3,
        "四" or "4" or "four" => 4,
        _ => 5,
    };

    /// <summary>
    /// Review 12-07 (#3): the words a "take them all" answer is made of. Only when nothing else is left is it one: "第一个和第三个都要",
    /// "12/15 和 12/20 的都要", "那天都排满了", "都记住了", "all right, thanks", "ok that's all", "不都要" keep other words.
    /// </summary>
    private static readonly Regex AllFiller = new(
        @"所有的|所有|每一个|每个|这两个|那两个|这几个|这俩|那俩|两个|两条|两项|这些|它们|全部|全都|一起|放进去|加进去|添加|进去|没问题|谢谢|帮我|帮忙|麻烦|好的|可以"
        // 12-24 (real window): "里面的活动帮我都加进日历" after four items was asked "which one": where they stand and what any item is called pick none of them
        + @"|[这那]?[张幅]?(?:图片|截图|照片|海报|图)(?:里面?|上面?|中)?|里面|上面|下面|活动|安排|事情|事项|内容|信息|东西|把"
        + @"|一下|下来|给我|想要|我们|我|俩|想|都|全|要|加|添|放|记|排|进|到|日历|日程|里|上|吧|呀|啊|哦|嗯|了|请|好|行|的|这|那"
        + @"|\b(?:both|two|all|of|them|these|please|add|yes|ok|okay|sure|the|to|my|it|calend[ae]r|calandar|calander|thanks|i'd|i’d|i|and|want|like|would|need|just|go|ahead|take|everything|every|each|events?|items?|pls|thx"
        + @"|can|could|you|me|for|in|on|from|put|this|picture|photo|image|screenshot|poster|things?|activit(?:y|ies)|entries|ones?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Below2 = new(@"下面的?|以下的?|下边的?|\b(?:below|following|these)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>F19 (real window, 12-24): "帮我把下面的放进日历：" over a notice of two things means both; it was asked "which one".</summary>
    internal static bool SaysBelow(string message) =>
        Below2.IsMatch(message) && Blank.Replace(AllFiller.Replace(Regex.Replace(Below2.Replace(message, " "), @"通知|公告|消息|\b(?:notices?|messages?)\b", " "), " "), "").Length == 0;

    private static readonly Regex Blank = new(@"[\s\p{P}\p{S}]", RegexOptions.CultureInvariant);

    /// <summary>
    /// "两个都要", "都加上吧", "这俩都帮我加一下", "both", "add them": every one of the <paramref name="listed"/> items, and nothing
    /// else said.
    /// </summary>
    /// <remarks>Public for the self-test.</remarks>
    public static bool AsksForAll(string message, int listed = 2)
    {
        var counts = CountWords.Matches(message);
        if (counts.Any(said => Count(said) != listed)) return false;
        var rest = AllFiller.Replace(CountWords.Replace(message, " "), " "); // counts first: "add all 3" needs its "all"
        return (counts.Count > 0 || AllWords.IsMatch(message)) && Blank.Replace(rest, "").Length == 0;
    }

    private static readonly Regex Adding = new(@"加|添|放[进到]|记[上下进到]|排[进上]|写进|(?:都|全)要[了吧啊哦]?[\s\p{P}]*$|\b(?:add|put|save)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24: "把考试都加进日历", "add all the quizzes": every item of the kind that is named, and nothing else said. Null when the words name no kind, say
    /// something more ("明天的考试都加上"), or name a number that is not theirs. <c>Passed</c>: one of the kind is over and stays out.
    /// </summary>
    internal static (IReadOnlyList<ImageEventCandidate> Items, bool Passed)? AllOfKind(IReadOnlyList<ImageEventCandidate> all, string message, DateTime today)
    {
        if (!AllWords.IsMatch(message) && !CountWords.IsMatch(message) || !Adding.IsMatch(message)) return null;
        var named = Kinds.Where(k => k.Words.IsMatch(message)).ToList();
        if (named.Count == 0) return null;
        var rest = AllFiller.Replace(CountWords.Replace(named.Aggregate(message, (left, k) => k.Words.Replace(left, " ")), " "), " ");
        if (Blank.Replace(rest, "").Length > 0) return null;
        // "报告" is a talk and a thing to hand in: the items of either kind
        var items = all.Where(c => named.Any(k => k.Words.IsMatch(c.Title))).ToList();
        var ahead = items.Where(c => c.Date >= today).ToList();
        if (ahead.Count == 0 || CountWords.Matches(message).Any(said => Count(said) != items.Count && Count(said) != ahead.Count)) return null;
        return (ahead, items.Count > ahead.Count);
    }

    /// <summary>For tests: the titles <see cref="AllOfKind"/> takes, or null.</summary>
    public static IReadOnlyList<string>? AllOfKindForTests(IReadOnlyList<ImageEventCandidate> all, string message, DateTime today) => AllOfKind(all, message, today)?.Items.Select(c => c.Title).ToList();

    // design 25, S4 (C01): the labels write the day as AnswerDates does; the old "12/18" labels, still on buttons from before, count too
    private static readonly Regex ChoiceLabel = new(@"^(?:按我说的|按原文|按图里的) (?:(?:\d{4}年)?\d{1,2}月\d{1,2}日|\d{1,2}/\d{1,2})$|^Use (?:mine|the text's|the picture's): (?:\d{1,2} [A-Z][a-z]{2}(?: \d{4})?|\d{1,2}/\d{1,2})$", RegexOptions.CultureInvariant);

    /// <summary>For tests: the two date buttons' labels.</summary>
    public static (string Said, string Source) ChoiceLabelsForTests(DateTime said, DateTime source, string kind) => ChoiceLabels(said, source, kind);

    /// <summary>For tests: a sent text is one of the date buttons (any kind, any language).</summary>
    public static bool IsChoiceLabel(string text) => ChoiceLabel.IsMatch((text ?? string.Empty).Trim());

    /// <summary>The date the student named in their own words, if any (a written date wins over a weekday).</summary>
    internal static (string Words, DateTime Date)? SaidDate(string words, DateTime today)
    {
        var dates = ImageEvents.DatesIn(words, today);
        return dates.Count == 0 ? null : (dates[0].Text, dates[0].Date);
    }

    /// <summary>The two button labels: they are sent back as the student's answer.</summary>
    /// <summary>Review 12-07: a picture's button says 按图里的 / the picture's; pasted text keeps 按原文.</summary>
    internal static (string Said, string Source) ChoiceLabels(DateTime said, DateTime source, string kind = "text")
    {
        // design 25, S4: the day as the messages write it (R11, without the weekday); design 40 Q5 (C01): buttons that answer a
        // question are in the question's language, as the question is (action buttons stay in the interface language)
        var today = TurnClock.Today;
        var s = AnswerDates.Date(said, today, PromptLanguage.AnswerCode);
        var o = AnswerDates.Date(source, today, PromptLanguage.AnswerCode);
        return (PromptLanguage.A($"按我说的 {s}", $"Use mine: {s}", $"Gunakan yang saya sebut: {s}"),
            kind == "image" ? PromptLanguage.A($"按图里的 {o}", $"Use the picture's: {o}", $"Gunakan yang dalam gambar: {o}") : PromptLanguage.A($"按原文 {o}", $"Use the text's: {o}", $"Gunakan yang dalam teks: {o}"));
    }

    /// <summary>"你说的是 12月11日 周五，原文写的是 11月26日 周四（已经过去了）。按哪个加？"</summary>
    public static string ChoiceQuestion(DateTime said, DateTime source, DateTime today, string kind = "text")
    {
        var past = source.Date < today.Date;
        // 12-07: a picture is not "原文"; pasted text is
        var where = kind == "image" ? "图里写的是" : "原文写的是";
        var whereEn = kind == "image" ? "the picture says" : "the text says";
        // design 40 Q5 (C01): the question is in the language the student asked in, as its two buttons are
        var code = PromptLanguage.AnswerCode;
        return PromptLanguage.A(
            $"你说的是 {AnswerDates.Day(said, today, code)}，{where} {AnswerDates.Day(source, today, code)}{(past ? "（已经过去了）" : "")}。按哪个加？",
            $"You said {AnswerDates.Day(said, today, code)}; {whereEn} {AnswerDates.Day(source, today, code)}{(past ? " (already past)" : "")}. Which one should I add?",
            $"Anda menyebut {AnswerDates.Day(said, today, code)}; {(kind == "image" ? "gambar" : "teks")} menyatakan {AnswerDates.Day(source, today, code)}{(past ? " (sudah lepas)" : "")}. Yang mana satu perlu saya tambah?");
    }

    /// <summary>
    /// The words of the student and the content they attached, or null when nothing is attached. C06 (Fable 12-17, 22a P11): the
    /// first line as before; when it is no request to add, the request may stand after the notice (see RequestAtEnd), and a first
    /// line that asks something else (a question, a summary) and such a request at the end are both the student's words.
    /// </summary>
    public static (string Words, string Attached)? SplitAttached(string message)
    {
        var text = (message ?? string.Empty).Replace("\r\n", "\n").Trim();
        var first = FirstLineSplit(text);
        if (first is { } head && IsChangeRequest(head.Words) && !(text.Contains('\n') && MayBeHeading(head.Words))) return first;
        if (!text.Contains('\n') || RequestAtEnd(text) is not { } end) return first;
        if (first is not { } asked || !AsksSomethingElse(asked.Words)) return end;
        var cut = end.Attached.IndexOf('\n');
        var middle = cut < 0 ? string.Empty : end.Attached[(cut + 1)..].Trim();
        // both ends were found to stand beside a notice, so a middle of one line is one too (12-24: "帮我总结一下", one line with a day, "加进日历" was only summed up)
        return middle.Length >= 10 ? (asked.Words + "\n" + end.Words, middle) : first;
    }

    /// <summary>The first line (or, on one line, what stands before the first label colon) and the notice after it.</summary>
    private static (string Words, string Attached)? FirstLineSplit(string text)
    {
        var cut = text.IndexOf('\n');
        if (cut < 0)
        {
            // "帮我在 12/11 加一个日程：<原文>" on one line: the part after the first colon that is not inside a clock time
            var colon = LabelColon(text);
            if (colon < 0 || text.Length - colon < 20) return null;
            cut = colon;
        }

        var words = text[..cut].Trim();
        var attached = text[(cut + 1)..].Trim();
        if (words.Length == 0 || attached.Length < 10) return null;
        // review C1: only a part that reads like a notice counts as attached; a typed request goes to the model
        return ImageEvents.LooksLikeNotice(attached) ? (words, attached) : null;
    }

    /// <summary>
    /// C06 (Fable 12-17, 22a P11): a request written after the pasted notice. The last line when all of it asks to add (dates,
    /// times and words that point at the notice may stand in it: 「帮我在12月18号加这节课」); else the longest end of the last line
    /// made only of add words that is a request (「地点：DK2帮我加进日历」 is 「地点：DK2」 and 「帮我加进日历」). A last line
    /// written to the reader ("Please add this to your calendar.", 「请各位同学…」) is the notice's own words. Two lines or more only.
    /// </summary>
    private static (string Words, string Attached)? RequestAtEnd(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.Count < 2) return null;
        var last = lines[^1];
        if (ToReader.IsMatch(last)) return null;
        var before = string.Join("\n", lines.Take(lines.Count - 1));
        if (IsChangeRequest(last) && OnlyAsksToAdd(RequestFiller.Replace(IntentFrame.WithoutDatesAndTimes(last), " ")))
            return ImageEvents.LooksLikeNotice(before) ? (last, before) : null;
        for (var i = 1; i < last.Length - 1; i++)
        {
            // the request starts on a word, never inside one ("calen|dar") or on the notice's closing ")." 
            if (char.IsAsciiLetterOrDigit(last[i - 1]) && char.IsAsciiLetterOrDigit(last[i])
                || char.IsPunctuation(last[i]) || char.IsSymbol(last[i]) || char.IsWhiteSpace(last[i])) continue;
            var tail = last[i..].Trim(' ', '，', ',', '。', '.', '；', ';', '：', ':');
            if (tail.Length < 2 || !OnlyAsksToAdd(tail) || !IsChangeRequest(tail)) continue;
            var notice = (before + "\n" + last[..i].Trim()).Trim();
            return ImageEvents.LooksLikeNotice(notice) ? (tail, notice) : null;
        }

        return null;
    }

    /// <summary>C06 (Fable 12-17, 22a P11): what a notice says to its readers ("your", 各位, 同学, 大家, 请于).</summary>
    private static readonly Regex ToReader = new(@"各位|同学|大家|请于|\byour\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C06: words a request about the notice may hold besides add words: ones that point at it ("加这节课", "add this
    /// class") and the 在 or 于 before a date.</summary>
    private static readonly Regex RequestFiller = new(@"这节课|这门课|这堂课|这次课|这件事|这场|这次|在|于|\bthis (?:class|event|one|lecture)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C06: words that ask about the pasted notice itself: a summary, a translation, what it says or means.</summary>
    private static readonly Regex AboutTheNotice = new(
        @"总结|概括|归纳|翻译|译成|解释一下|什么意思|说的是什么|说了什么|讲的是什么|\b(?:summari[sz]e|summary|translate|explain (?:this|it)|what does (?:this|it) (?:say|mean))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C06 (Fable 12-17, 22a P11): a first line that asks something other than an add: a question, a summary, a translation.</summary>
    private static bool AsksSomethingElse(string words) => OtherAsk.IsMatch(words);

    private static readonly Regex OtherAsk = new(
        @"[？?]\s*$|[吗呢]\s*[。.]?\s*$|总结|概括|归纳|翻译|译成|解释|讲讲|讲解|什么意思|说的是什么|说了什么|\b(?:summari[sz]e|summary|translate|explain|what does|meaning)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The first ':' or '：' that is not between two digits ("15:30" is a time, not a label).</summary>
    internal static int LabelColon(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not (':' or '：')) continue;
            var digitBefore = i > 0 && char.IsDigit(text[i - 1]);
            var digitAfter = i + 1 < text.Length && char.IsDigit(text[i + 1]);
            if (!(digitBefore && digitAfter)) return i;
        }

        return -1;
    }

    /// <summary>Review C1: "挪到/改到/推迟/move/reschedule": a change to something that exists, never a new entry from pasted text.</summary>
    private static readonly Regex MoveWords = new(
        @"挪|移到|改到|改成|改为|改一下|推迟|延后|[往向][后前](?:推|移|延|调)|提前到|换到|调到|取消|删|\b(?:move|moved|reschedul\w*|postpone\w*|change|delay|cancel|delete|shift)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string SaidDay = "day:mine", SourceDay = "day:source";

    /// <summary>
    /// The answer to <see cref="AskDate"/> typed instead of pressed: "按我说的", "图里的", "8号", "the one in the picture", "use 7 January". Null for a sentence
    /// that says anything more.
    /// </summary>
    private string? DaySaid(string said)
    {
        if (_dateChoice is not { } two) return null;
        if (MineAlone.IsMatch(said)) return SaidDay;
        if (SourceAlone.IsMatch(said)) return SourceDay;
        if (Points(LeadPick.Replace(said, string.Empty), []) is not { Start: null, Half: null, Nth: null, Days.Count: 1 } only) return null;
        return only.Days.Contains(two.Said.Date) ? SaidDay : only.Days.Contains(two.Item.Date.Date) ? SourceDay : null;
    }

    private static readonly Regex LeadPick = new(@"^\s*(?:(?:那|就|还是)*(?:按|照|用|选|以)|(?:use|take|pick|choose|go\s+with|add\s+(?:it\s+)?(?:on|for)|guna(?:kan)?|ikut|ambil)\s)\s*", AnswerForm);
    private static readonly Regex MineAlone = new(@"^\W*(?:那|就|还是)*(?:按|照|用|选|以)?我(?:自己)?(?:刚才|刚刚)?(?:说|讲|写|打|给)的(?:那个|那天|日期|日子|时间|来|加|算|为准)*(?:吧|啊|了|的)*\W*$"
        + @"|^\W*(?:(?:use|take|pick|choose|go\s+with|add)\s+)?(?:mine|my\s+(?:date|day|one)|(?:the\s+(?:one|date|day)|what)\s+i\s+(?:said|gave|typed|wrote))(?:\s+please)?\W*$|^\W*as\s+i\s+said\W*$"
        + @"|^\W*(?:(?:guna(?:kan)?|ikut|ambil)\s+)?yang\s+saya\s+(?:sebut|kata|cakap|taip)\W*$", AnswerForm);
    private static readonly Regex SourceAlone = new(@"^\W*(?:那|就|还是)*(?:按|照|用|选|以)?(?:图片|图|照片|截图|海报|通知|原文|文字)(?:里面|上面|里|上|中)?(?:写|说)?的?(?:那个|那天|日期|日子|时间|来|加|算|为准)*(?:吧|啊|了|的)*\W*$"
        + @"|^\W*(?:(?:use|take|pick|choose|go\s+with|add)\s+)?(?:the\s+)?(?:picture|photo|image|screenshot|poster|notice|text)(?:['’]?s)?(?:\s+(?:one|date|day))?(?:\s+please)?\W*$"
        + @"|^\W*(?:(?:use|take|pick|choose|go\s+with|add)\s+)?(?:the\s+(?:one|date|day)|what['’]?s|as)\s+(?:in|on|from)\s+the\s+(?:picture|photo|image|screenshot|poster|notice|text)(?:\s+please)?\W*$"
        + @"|^\W*(?:(?:guna(?:kan)?|ikut|ambil)\s+)?yang\s+(?:ada\s+)?(?:di\s+)?dalam\s+(?:gambar|teks|notis)(?:\s+(?:itu|tu))?\W*$", AnswerForm);

    /// <summary>The answer to a date question: stage with the chosen date. Null when this is not such an answer.</summary>
    private async Task<ChatReply?> AnswerDateChoiceAsync(string message, CancellationToken ct)
    {
        // a button pressed after the question went (a restart, or another message in between): say so, never hand it to a model
        if (_dateChoice is null && ChoiceLabel.IsMatch(message.Trim()))
            return ChatReply.Of(PromptLanguage.A("这个问题已经过期了，没有加任何日程。把原来的话（连同图片或原文）再发一次。",
                "That question has expired and nothing was added. Send your message (with the picture or the text) again.")) with { ByProgram = true };
        if (_dateChoice is not { } pending) return null;
        var m = message.Trim();
        _dateChoice = null;
        if (m != pending.SaidLabel && m != pending.SourceLabel) return null;
        var item = m == pending.SaidLabel
            ? pending.Item with { Date = pending.Said, Words = pending.SaidWords, Basis = "said", YearAssumed = false, SlashAmbiguous = false }
            : pending.Item;
        var (sentence, _) = await StageItemAsync(item, pending.Kind, ct).ConfigureAwait(false);
        return ChatReply.Of(sentence) with { ByProgram = true };
    }

    /// <summary>12-24: "把下面的安排加进日历：" over one line ("数据结构作业今晚12点前交到 Moodle，逾期不收。"): that line is what was brought, though one line alone does not look like a notice.</summary>
    private static (string Words, string Attached)? Below(string message)
    {
        var lines = WorkNow.Lines(message);
        return lines.Count == 2 && PointsBelow.IsMatch(lines[0]) && IsChangeRequest(lines[0]) ? (lines[0], lines[1]) : null;
    }

    private static readonly Regex PointsBelow = new(@"[:：]\s*$|下面|以下|下边|\bbelow\b|\bfollowing\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// #19 for typed text: a change request with pasted text that holds a dated, timed item. Asks first when the student's own
    /// date differs; otherwise the program stages the item itself. Null when the message is not like that.
    /// </summary>
    private async Task<ChatReply?> PastedItemAsync(string message, CancellationToken ct)
    {
        // 12-25: a notice by its form (it opens by greeting a class, or stands under a line that only wants the calendar to follow it) that moves, calls off or gives another
        // room to something that is there. The built-in's reading ran out of time on a busy computer, and the notice was said back to the student
        if (NoticeUnder(message) is { } under && await NoticeChangeAsync(under, "text", null, ct).ConfigureAwait(false) is { } changed)
            return await RestOfPasteAsync(under, changed, ct).ConfigureAwait(false);
        // 「通知：ABC123 课程小测安排在12月29日（周二）上午10:00-10:45，地点：讲堂B」, "Dear students, the replacement class will be held on Monday 28 December at 2pm in room 4.02.", on one
        // line: the small questions took it for a text to be worked on, and it was said back to the student (4B, 12-26)
        if (OneLineNotice(message) is { } line1)
        {
            if (await NoticeChangeAsync(line1, "text", null, ct).ConfigureAwait(false) is { } changed1) return await RestOfPasteAsync(line1, changed1, ct).ConfigureAwait(false);
            if (ChangeNotice.Read(null, line1, FrameClock().Date) is null && ImageEvents.Find(line1, FrameClock().Date, "text").First is not null
                && await NoticeItemsAsync(string.Empty, ImageEvents.Unfold(line1, FrameClock().Date), ct).ConfigureAwait(false) is { } put1) return put1;
        }

        if ((SplitAttached(message) ?? Below(message)) is not { } parts || !IsChangeRequest(parts.Words) || MoveWords.IsMatch(parts.Words)) return null;
        if (MayBeHeading(parts.Words))
        {
            // on one line its clauses are read by the typed rules (N2): "Exam schedule: CMT221 28 December 9 am, CAT201 30 December 2 pm" was one item.
            // In several lines the model on this computer says whether the line is the student's; where it cannot be asked, a line that ends in the
            // word is the notice's own
            if (CanAskWhere || !message.Trim().Contains('\n')) return null;
            if (EndsAsHeading.IsMatch(parts.Words)) return await NoticeItemsAsync(string.Empty, message, ct).ConfigureAwait(false);
        }

        return await NoticeItemsAsync(parts.Words, ImageEvents.Unfold(parts.Attached, FrameClock().Date), ct).ConfigureAwait(false);
    }

    private static readonly Regex
        NoticeFrom = new(@"^\s*(?:(?:课程|班级?|小组|微信|年级|选课)?群(?:里|聊|组|主)?(?:里)?(?:说|通知|发的?)?|(?:\w{1,3})?(?:老师|教授|助教|导师)(?:说|通知|发的)?|班长(?:说|通知)?|学校(?:说|通知)?|辅导员(?:说|通知)?|教务处?(?:说|通知)?)\s*[:：]"
            + @"|^\s*(?:from\s+(?:the\s+|my\s+|our\s+)?(?:(?:class|course|group|project)\s+)?(?:group(?:\s+chat)?|chat|whatsapp(?:\s+group)?|lecturer|professor|prof|tutor|teacher|school|faculty|office)|(?:the\s+|my\s+|our\s+)?(?:lecturer|professor|prof|tutor|teacher|group\s+chat|class\s+rep|faculty)(?:\s+(?:says?|said|wrote|writes|posted))?)\s*[:：]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        NoticeToAll = new(@"^\s*(?:(?:dear|hi|hello|good\s+(?:morning|afternoon|evening))\s+(?:all|everyone|everybody|class|(?:my\s+|our\s+)?(?:\w+\s+){0,2}(?:students?|members?|participants?))|attention(?:\s+(?:all|everyone|(?:all\s+)?students?))?|(?:各位|亲爱的)?(?:同学们?|组员们?|选手们?|会员们?|大家)(?:好|你们好|请注意|注意)?)\s*[,，:：!！]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What stands behind the label of a notice of one line, or behind its greeting, when it gives a day and an hour, or a last day; null for a line that asks for something.</summary>
    private string? OneLineNotice(string message)
    {
        var line = message.Trim();
        if (line.Length is < 14 or > 260 || line.Contains('\n') || StrongCommand.IsMatch(line) && !NoticeLine.IsMatch(line)) return null;
        var head = NoticeLine.Match(line) is { Success: true } label ? label : NoticeFrom.Match(line) is { Success: true } from ? from : NoticeToAll.Match(line);
        if (!head.Success) return null;
        var rest = line[head.Length..].Trim();
        if (rest.Length < 8 || AsksByForm(rest) || rest.EndsWith('?') || rest.EndsWith('？') || WorkNow.AsksForIt(line) || WorkNow.NamesRewrite(line)) return null;
        return SaysDay(rest) && (HourSaid.IsMatch(rest) || ImageEvents.TimeOf(rest) is not null || Regex.IsMatch(rest, @"截止|之前|前(?:提?交|完成)|\bdue\b|\bdeadline\b|\bby\b", RegexOptions.IgnoreCase)) ? rest : null;
    }

    /// <summary>The text of a notice that is one by its form alone: the whole message when it opens by greeting, or what stands under 「帮我改一下日历」, "update my calendar with this:". Null when the last line asks for something else.</summary>
    private static string? NoticeUnder(string message)
    {
        var lines = WorkNow.Lines(message);
        var from = lines.Count > 1 && WorkNow.Greets(lines[0]) ? 0 : lines.Count > 1 && Courtesy.FollowsCalendar(lines[0]) ? 1 : -1;
        if (from < 0 || lines[^1] is not { } last || !(WorkNow.ClosesNotice(last) || !IsChangeRequest(last) && !NamesAction(last) && !AsksByForm(last) && !WorkNow.AsksForIt(last) && !WorkNow.NamesRewrite(last)))
            return null;
        return string.Join("\n", lines.Skip(from));
    }

    /// <summary>T63: the hours of a notice that went into no item, and its day, until the next message.</summary>
    private (string DateWords, IReadOnlyList<(string Said, string Spoken)> Hours)? _leftHours;

    /// <summary>The hour as the next sentence says it, in the half of the day nearest the item ("8:40 开始入场" of an exam at 9:00 is in the morning).</summary>
    private static (string Said, string Spoken) HourNear(string said, string itemStart, bool zh)
    {
        static int Minutes(string t) => int.Parse(t[..2], System.Globalization.CultureInfo.InvariantCulture) * 60 + int.Parse(t[3..5], System.Globalization.CultureInfo.InvariantCulture);
        var (m, at) = (Minutes(said), Minutes(itemStart));
        if (m is >= 60 and < 720 && Math.Abs(m + 720 - at) < Math.Abs(m - at)) m += 720;
        var (h, min) = (m / 60, (m % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture));
        return (said, zh ? $"{(h < 12 ? "上午" : h < 18 ? "下午" : "晚上")}{(h > 12 ? h - 12 : h)}:{min}" : $"{(h > 12 ? h - 12 : h == 0 ? 12 : h)}:{min} {(h < 12 ? "am" : "pm")}");
    }

    /// <summary>The first line points at what stands under it: the student's own words, not its title ("这个我要去", "下周要交的").</summary>
    private static readonly Regex PointsAt = new(@"^\s*(?:这个|这场|这次|这些|这条|[下这本]周要|明天要|别忘|不要忘|these\b|this\s+one\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A title without what only makes it a heading ("期中考试安排", "体检通知", "Makluman Kelas ganti") or says when it is due ("Lab report 2 Due").</summary>
    internal static string NoticeTitle(string title)
    {
        if (ImageEvents.IsFallback(title)) return title;
        var t = Regex.Replace(title.Trim(), @"^(?:Makluman|Peringatan|Notis|Notice|Reminder|Announcement)\s+(?=\S)|(?:\s+(?:is|are|will\s+be))?\s+due$", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Trim();
        t = Regex.Replace(t, @"^(?:进行|举行|召开|开展|举办)(?=\S{2})", string.Empty);   // 「12月28日下午三点进行期末复习课」
        // "Assignment 2 is", 「作业二 截止」, 「线上开会 链接晚点发」, "project discussion zoom": what was said about it, and no part of its name (notices of one line, 12-26)
        if (Regex.Replace(t, @"\s+(?:is|are|was|will\s+be)$|\s*(?:的)?截止(?:日期|时间)?$|[\s，,]+(?:会议|腾讯会议)?链接[^，,]*$|\s+(?:on\s+|via\s+)?(?:zoom|google\s+meet|teams|microsoft\s+teams)$", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Trim() is { Length: > 1 } named) t = named;
        var bare = Regex.Replace(t, @"(?:的?(?:时间)?(?:安排|日程|时间表|通知|公告)|\s+(?:schedule|timetable|notice|announcement))\s*$", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Trim();
        return bare.Length >= 2 && !Regex.IsMatch(bare, @"^[A-Za-z]{2,5}\s?\d{3,4}[A-Za-z]?$") ? bare : t;
    }

    /// <summary>
    /// Design 57, R3: the only word of the line that asks for a change is one a heading has too ("期中考试安排", "温馨提醒", "讲座取消通知",
    /// "Exam schedule", "Change of venue"), so the line may be the notice's own, not the student's.
    /// </summary>
    internal static bool MayBeHeading(string words) =>
        !StrongCommand.IsMatch(words) && !CommandStart.IsMatch(words) && !AddWithDate.IsMatch(words) && ChangeVerb.IsMatch(words) && !ChangeVerb.IsMatch(HeadingWord.Replace(words, " "));

    private static readonly Regex HeadingWord = new(@"安排|提醒|取消|\b(?:schedule|plan|book|change|move|mark|cancel|jadual)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex EndsAsHeading = new(@"(?:安排|提醒|通知|公告|\b(?:schedule|plan|book|jadual))\s*(?:如下)?\s*[：:]?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Design 57, R3: a pasted notice with an item of its own under a first line that says no day and no hour, and asks for no change of something else.</summary>
    private bool NewNotice(string message) =>
        SplitAttached(message) is { } parts && !MoveWords.IsMatch(parts.Words) && SaidDate(parts.Words, FrameClock().Date) is null && ImageEvents.TimeOf(parts.Words) is null
        && ImageEvents.Find(parts.Attached, FrameClock().Date, "text").First is not null;

    /// <summary>
    /// Design 22, step 5 (22a P2, P3, P5 to P8): the items of a pasted notice go the way a picture's do: one is put under To confirm, several are
    /// listed with a button each and 都加, never the first one alone; one that has passed asks T9, a date that disagrees with its weekday T10.
    /// The card stays open, so "改成三点" after it changes it (M2). Null when the text has no item with a date and a time.
    /// </summary>
    private async Task<ChatReply?> NoticeItemsAsync(string words, string notice, CancellationToken ct, string title = "")
    {
        var today = FrameClock().Date;
        var scan = ImageEvents.Find(notice, today, "text");
        // a stretch of days with no hour of its own ("12月24日到1月2日闭馆") is asked about, as a picture's is
        if (AllOff(scan, ImageEvents.NoticeLines(notice, today), today) is { } off)
            return await NoticeChangeAsync(notice, "text", null, ct).ConfigureAwait(false) ?? FrameReply(off); // design 48, 4-4 R6: what the calendar has is taken off by a card
        if ((scan.First ?? scan.Past ?? Stretch(scan, today)) is not { } item) return null;
        var open = NewFrame("text", words.Length > 0 ? words : notice, notice: notice);
        open.Candidates.AddRange(scan.All.Take(9).Concat(scan.Past is { } past ? [past] : scan.First is null ? [item] : Array.Empty<ImageEventCandidate>()));
        if (open.Candidates.Count == 1 && FitsAsTitle(title, notice, today)) open.Candidates[0] = open.Candidates[0] with { Title = title };
        for (var i = 0; i < open.Candidates.Count; i++) open.Candidates[i] = open.Candidates[i] with { Title = NoticeTitle(open.Candidates[i].Title) };
        // "宿舍通知" over "12月20日上午九点到十一点停水" is 停水; a line whose name the program does not see ("…在学生活动中心有编程比赛说明会") is shown to the model
        if (open.Candidates is [var only] && ImageEvents.IsSender(only.Title) && ImageEvents.OwnWords(only.SourceLine) is { } own) open.Candidates[0] = only with { Title = own };
        else if (open.Candidates is [var unnamed] && !ImageEvents.NamesEvent(unnamed.Title) && (ImageEvents.IsFallback(unnamed.Title) || !FitsAsTitle(unnamed.Title, notice, today))
            && (await FrameAsync(notice, null, [], false, null, today, ct).ConfigureAwait(false)).Frame?.TitleText is { Length: > 0 } named && FitsAsTitle(named, notice, today))
            open.Candidates[0] = unnamed with { Title = NoticeTitle(named) };
        // 22a S01: the one time of the notice is when something is due: a task, as the same words typed make
        if (open.Candidates is [var due] && due.Date >= today && due.EndAssumed && DueAtHour(due.SourceLine) && !ClockUnclear(due))
        {
            (open.IsTask, open.Title, open.Date, open.DateWords, open.Start) = (true, TaskTitle(due.Title, today), due.Date, due.Words, due.Start);
            return await TaskStepAsync(open, string.Empty, ct).ConfigureAwait(false);
        }

        if (await PictureItemsAsync(open, words, null, today, ct).ConfigureAwait(false) is { } done)
        {
            if (NightsOf(scan.All) is { Count: > 0 } nights) done = done with { Answer = done.Answer + "\n" + string.Join("\n", nights) };
            var left = NotIncluded(notice, scan, today);
            if (scan.All.Select(c => c.Date.Date).Distinct().ToList() is [var day] && left.Select(w => ImageEvents.TimeOf(w)?.Start).OfType<string>().ToList() is { Count: > 0 } hours)
            {
                var zh = WorkNow.InChinese(notice);
                _leftHours = (zh ? $"{day.Month}月{day.Day}日" : day.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture),
                    hours.Select(h => HourNear(h, scan.All[0].Start, zh)).ToList());
            }
            return LeadNote(words, left.Count == 0 ? done : done with { Answer = done.Answer + "\n\n" + FrameMessages.T63(left) });
        }

        _frame = null;
        // P7: the student named a day no item of the text has
        return SaidDate(words, today) is { } said ? AskDate(item, said.Date, said.Words, "text", today, []) : null;
    }

    /// <summary>12-24: everything the text or the picture has is called off: the sentence that says so, for a class that is off must not go on the calendar; else null.</summary>
    private static string? AllOff(ImageEventScan scan, IEnumerable<string> lines, DateTime today)
    {
        var items = scan.All.Count > 0
            ? scan.All.All(c => ImageEvents.CalledOff(c.SourceLine)) ? scan.All.Select(c => $"{FrameMessages.When(c.Date, c.Start, null, false)} {c.Title.Split([',', '，', '。', '；', ';'], 2)[0].Trim()}").ToList() : []
            // a day with no hour ("12月28日停课一天"): its line as it is written
            : scan.Undated.Count > 0 || scan.Past is not null ? []
            : lines.Where(l => ImageEvents.CalledOff(l) && ImageEvents.DatesIn(l, today).Any(d => d.Date >= today)).Select(l => l.Trim().TrimEnd('。', '.')).Select(l => l.Length > 60 ? l[..60] + "…" : l).ToList();
        return items.Count > 0 ? FrameMessages.T158(items.Take(3).ToList()) : null;
    }

    /// <summary>22a P8: the hours and the days to come of a notice that are in none of its items, as they are written, four at most: never dropped without a word.</summary>
    private static List<string> NotIncluded(string notice, ImageEventScan scan, DateTime today)
    {
        var items = scan.All.Concat(scan.Past is { } past ? [past] : Array.Empty<ImageEventCandidate>()).ToList();
        if (items.Count == 0 && Stretch(scan, today) is { } days) items.Add(days);
        var read = items.SelectMany(c => new[] { c.Start, c.End, c.EndNextDay ?? c.End }).ToHashSet(StringComparer.Ordinal);
        var lines = ImageEvents.NoticeLines(notice, today).Where(l => !ImageEvents.Moves(l) && !ImageEvents.CalledOff(l));
        return scan.Undated.Where(u => items.All(c => c.Date.Date != u.Date.Date)).Select(u => u.Words)
            .Concat(lines.SelectMany(IntentFrame.AllTimes).Where(t => !read.Contains(t.Start)).Select(t => t.Text.Trim())).Distinct(StringComparer.Ordinal).Take(4).ToList();
    }

    private static ImageEventCandidate? Stretch(ImageEventScan scan, DateTime today) =>
        scan.Undated.FirstOrDefault(u => ImageEvents.MonthDayRange(u.SourceLine, today) is not null);

    /// <summary>The model's title for the one item of a notice: words of the notice, with no date, no time and no label in them.</summary>
    private static bool FitsAsTitle(string title, string notice, DateTime today)
    {
        static string Close(string s) => Regex.Replace(s, @"\s+", string.Empty);
        return title.Trim().Length >= 2 && WorkNow.Lines(notice).Any(l => Close(l).Contains(Close(title), StringComparison.Ordinal)) && !title.TrimEnd().EndsWith(':') && !title.TrimEnd().EndsWith('：')
               && ImageEvents.DatesIn(title, today).Count == 0 && ImageEvents.TimeOf(title) is null;
    }

    /// <summary>
    /// Design 57, R3 (22a P1): several lines with no request in them, or with one that says to put it down, are read as a notice, by lines and
    /// labels, not clause by clause as a typed sentence ("Date: 23 December 2026" over "Time: 2.00 pm - 3.00 pm" became an entry called "Date:" with
    /// no time). Only with an item still to come; a list of the student's own, a day on each line, stays with the typed rules (N2). Null: the typed rules.
    /// </summary>
    private async Task<ChatReply?> PastedPlanAsync(string message, string title, CancellationToken ct)
    {
        var today = FrameClock().Date;
        // the model's name for it is no name when it only says where ("Dewan Kuliah 2", 7B 12-17), and has no hall in it
        // nor when it is part of the place on the line under it ("Dewan Kuliah", 1.5B)
        title = ImageEvents.OnlySaysWhere(title) || title.Length > 0 && ImageEvents.Find(message, today, "text").First?.Place is { } hall && hall.Contains(title.Trim(), StringComparison.OrdinalIgnoreCase)
            ? string.Empty : ImageEvents.SplitRoom(title).Title;
        var (words, notice) = BroughtBy(message) is { Request.Length: > 0 } brought ? brought : (string.Empty, message);
        // dated items strung together on one line under a heading ("Exam schedule: CMT221 28 December 9 am, CAT201 30 December 2 pm") are read as lines
        if (WorkNow.Lines(message).Count < 2)
        {
            // "教务处通知：12月24日下午2点数据库讲座，一楼报告厅": the label is no part of its name
            if (NoticeLine.Match(message) is { Success: true } label0 && !StrongCommand.IsMatch(message) && ImageEvents.Find(message[label0.Length..], today, "text").First is not null)
                return await NoticeItemsAsync(string.Empty, ImageEvents.Unfold(message[label0.Length..].Trim(), today), ct, title).ConfigureAwait(false);
            if (LabelColon(message) is not (> 0 and <= 24 and var label) || !HeadingWord.IsMatch(message[..label]) || StrongCommand.IsMatch(message[..label])) return null;
            (words, notice) = (string.Empty, message);
        }

        notice = ImageEvents.Unfold(notice, today);
        if (WorkNow.Lines(notice).Count < 2) return null;
        if (words.Length == 0 && WorkNow.Lines(notice) is { Count: > 1 } lines && PointsAt.IsMatch(lines[0]) && ImageEvents.DatesIn(lines[0], today).Count == 0)
            (words, notice) = (lines[0], string.Join("\n", lines.Skip(1)));
        var found = ImageEvents.Find(notice, today, "text");
        if (found.First is null && (found.Past is not null || Stretch(found, today) is null) || WorkNow.Lines(notice) is { Count: > 1 } own && own.All(l => ImageEvents.DatesIn(l, today).Count > 0)) return null;
        return await NoticeItemsAsync(words, notice, ct, title).ConfigureAwait(false);
    }

    /// <summary>The question with its two buttons; nothing is staged until one is pressed.</summary>
    private ChatReply AskDate(ImageEventCandidate item, DateTime said, string saidWords, string kind, DateTime today, IReadOnlyList<string> notes)
    {
        var (mine, theirs) = ChoiceLabels(said, item.Date, kind);
        _dateChoice = new PendingDateChoice(item, said, saidWords, kind, mine, theirs);
        // two buttons of the program (12-29): as bare labels they were lost where 「换一种方式重读」 is put beside them
        return FrameReply(ChoiceQuestion(said, item.Date, today, kind), [new ChatAction(mine, SaidDay), new ChatAction(theirs, SourceDay)]) with { Notes = notes };
    }

    /// <summary>One schedule proposal for the item, and the program's sentence about it (or why it was not staged).</summary>
    private static string Origin(string kind) => kind switch
    {
        "image" => PromptLanguage.L("来自图片", "From a picture"),
        "typed" => PromptLanguage.L("来自对话", "From the chat"), // design 22, 5
        _ => PromptLanguage.L("来自粘贴的原文", "From pasted text"),
    };

    /// <summary>S01: the hand-in as a task due at that time, its card like a typed task's with where it came from.</summary>
    private async Task<(string Sentence, string? ProposalId)> StageDueAsync(ImageEventCandidate item, string kind, CancellationToken ct)
    {
        var today = FrameClock().Date;
        var title = DueTitle(item.Title, today);
        if (item.Start == "00:00")
        {
            var (day, time) = DueAtMidnight(item.Date, item.SourceLine);
            item = item with { Date = day, Start = time };
        }

        var due = item.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + " " + item.Start;
        if (Gate.Pending().FirstOrDefault(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c] && Field(c.Payload, "title") == title && Field(c.Payload, "due") == due) is { } same)
        {
            _twin = same.Id;
            return (FrameMessages.AlreadyStaged(), null);
        }

        if ((await Tasks.ListAsync(ct).ConfigureAwait(false)).Any(t => !t.Done && t.Title == title && t.Due == due)) return (FrameMessages.TaskThere(title), null);
        var code = PromptLanguage.Code;
        var stamp = AnswerDates.Stamp(DateTime.Now, code: code);
        var summary = PromptLanguage.L($"{Origin(kind)}（{stamp}）", $"{Origin(kind)} ({stamp})") + "\n" + PromptLanguage.L("原文：", "Text: ")
                      + MeetingLinks.MaskForDisplay(item.SourceLine, code == "en" ? "en" : "zh") + "\n" + PromptLanguage.L("截止：", "Due: ") + AnswerDates.Day(item.Date, today, code) + " " + item.Start;
        var proposal = ((ApprovalGate)Gate).Propose(PromptLanguage.L($"新增任务：{title}", $"Add task: {title}", $"Tambah tugas: {title}"), summary, BuiltinTools.TargetTasksAdd,
            System.Text.Json.JsonSerializer.Serialize(new { title, due, level = "short", from = new { kind, words = $"{item.Words} {item.Start}".Trim() } }));
        await Sandbox.AppendThoughtAsync($"staged a task ({kind}) -> {proposal.Id}", ct).ConfigureAwait(false);
        return (StagedTruth.Staged(proposal), proposal.Id);
    }

    private static string DueTitle(string title, DateTime today) => HandInTail.Replace(TaskTitle(title, today), string.Empty) is { Length: >= 2 } name ? name : title;

    private static readonly Regex HandInTail = new(@"\s+(?:之?前)?(?:上?交|提交|截止|due|deadline)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private async Task<(string Sentence, string? ProposalId)> StageItemAsync(ImageEventCandidate item, string kind, CancellationToken ct, string? note = null)
    {
        _twin = null;
        // design 48, 4-9: every way here asks first; a day that is only a guess never goes under To confirm
        if (item.Sent is not null) return (FrameMessages.T150([item.Words]), null);
        // 22a S01 for pictures and pasted texts too (real window, 12-23): "实验报告 12月25日 23:59 交" is due at that time, no entry from 23:59 to 23:59
        if (kind is "image" or "text" && item.EndAssumed && string.IsNullOrEmpty(item.EndNextDay) && DueAtHour(item.SourceLine)) return await StageDueAsync(item, kind, ct).ConfigureAwait(false);
        var source = FileSourceOf(item);   // design 55, R17: an item 「认日程」 listed carries its file and page
        var payload = ImageEvents.Payload(item, kind, source?.Name, source?.Page ?? 0);
        if (BuiltinTools.WaitingAlready((ApprovalGate)Gate, PlannerTools.TargetScheduleAdd, payload) is { } same)
        {
            _twin = same.Id;
            return (ImageMessages.AlreadyPending(), null);
        }

        var day0 = item.Date.ToString("yyyy-MM-dd");
        var sameDay = await Schedule.ListRangeAsync(day0, day0, ct).ConfigureAwait(false);
        // the title and the place are compared each on its own (design 48, 4-10); another place at the same time is worth a card
        bool Same(ScheduleBlock b)
        {
            var (title, place) = PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place);
            return string.Equals(title, item.Title, StringComparison.Ordinal) && (string.IsNullOrWhiteSpace(item.Place) || place is null
                || string.Equals(place, item.Place.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (sameDay.Any(b => b.Start == item.Start && b.End == item.End && Same(b)))
            return (ImageMessages.AlreadyInCalendar(), null);
            var origin = source?.Origin ?? Origin(kind);   // design 55, R17: 来自附件「x」 for an item 「认日程」 listed
        // design 26, R22: an address in the summary's 原文 line shows as [链接 host]; the stored picture text and paste are not changed
        var stamp = AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code);   // design 25, R11 (C11): "12月17日 00:23"
        var summary = PromptLanguage.L($"{origin}（{stamp}）", $"{origin} ({stamp})") + "\n" + PromptLanguage.L("原文：", "Text: ")
                      + MeetingLinks.MaskForDisplay(item.SourceLine, PromptLanguage.Code == "en" ? "en" : "zh")
                      + (note is null ? string.Empty : "\n" + note);   // 22a K5 (C03): the card's own line about the end
        var proposal = ((ApprovalGate)Gate).Propose(
            PromptLanguage.L($"{origin}的安排：{day0} {item.Start}-{item.End} {item.Title}", $"{origin}: {day0} {item.Start}-{item.End} {item.Title}"),
            summary, PlannerTools.TargetScheduleAdd, payload);
        await Sandbox.AppendThoughtAsync($"staged an item ({kind}) -> {proposal.Id}", ct).ConfigureAwait(false);
        // 22a K5: an end on the next day is said with the entry, typed, pasted or from a picture
        return (StagedTruth.Sentence(item.Date, item.Start, item.End, item.Title, item.EndAssumed) + LinkSentence(item, kind)
                + (item.EndNextDay is { Length: > 0 } nextDay ? "\n" + FrameMessages.Overnight(nextDay) : string.Empty)
                + (item.Basis == "pasted" ? "\n" + FrameMessages.T157() : string.Empty), proposal.Id);   // design 48, 4-9, R3: counted from today, said so
    }

    /// <summary>
    /// Design 26, section 4: the program's sentence after the staged one: the link attached (and, from a picture, check it), several
    /// links to pick from, or the class is online and the link is in the notice. "修改" / "Edit" is the To confirm button's name.
    /// </summary>
    public static string LinkSentence(ImageEventCandidate item, string kind)
    {
        if (MeetingLinks.HostOf(item.Link) is { Length: > 0 } host)
            return PromptLanguage.A($"已带上链接（{host}）。", $" The link ({host}) is attached.", $" Pautannya ({host}) disertakan.")
                   + (kind == "image" ? PromptLanguage.A("链接是从图片里认出来的，打开前核对一下。", " The link was read from a picture. Check it before you open it.") : string.Empty);
        if (item.LinkChoices.Count > 1)
            return PromptLanguage.A($"原文里有 {item.LinkChoices.Count} 个会议链接，没有带上；可以在「修改」里选。",
                $" The notice has {item.LinkChoices.Count} meeting links; none was attached. Pick one under \"Edit\".",
                $" Notis ini mempunyai {item.LinkChoices.Count} pautan mesyuarat; tiada satu pun disertakan. Pilih satu di \"Sunting\".");
        // real window, 12-23: a picture that only says 线上 was told to have the link in it
        if (item is { Online: not null, LinkSeen: false } && (kind is "image" or "typed"))
            return kind == "image" ? PromptLanguage.A("图片里没有写链接，拿到以后可以在「修改」里粘贴。", " The picture gives no link. When you have it, paste it under \"Edit\".")
                : PromptLanguage.A("这句话里没有链接，拿到以后可以在「修改」里粘贴。", " No link was given. When you have it, paste it under \"Edit\".");
        if (item.Online is not null)
            return PromptLanguage.A("链接在原通知里，可以在「修改」里粘贴。", " The link is in the original notice. You can paste it under \"Edit\".");
        return string.Empty;
    }
}

/// <summary>#19: the closing sentence of a turn that staged something is the program's own.</summary>
public static class StagedTruth
{
    /// <summary>S8: the sentence is about how the program looks or what it shows: the size of its text, its colours, the window, its notifications.</summary>
    public static bool AsksForSetting(string sentence) => !WorkNow.BringsText(sentence) && SettingAsked.IsMatch(sentence);

    /// <summary>
    /// 12-24: all reminders off, or another font: there is no such setting, and the program says so and what there is instead. How to do it ("怎么关掉通知")
    /// gets the same answer: the built-in 1.5B sent the student to the settings page of the school (12-24). A font in the student's own report or slides is no setting of the program.
    /// </summary>
    public static string? NoSuchSetting(string sentence)
    {
        if (sentence.Length > 80 || sentence.Contains('\n') || WorkNow.BringsText(sentence)) return null;
        if (HowToTurnOff.IsMatch(sentence))
            return PromptLanguage.A("没有关掉全部提醒的开关。Windows 通知可以关：「设置」›「提醒设置」里，去掉「窗口不在前面时发 Windows 通知」的勾。提醒卡上点「知道了」，那一条就不再提醒。",
                "There is no switch that turns all reminders off. The Windows notifications can be turned off: Settings › Reminder settings, clear \"Send Windows notifications when the window is not in front\". Press \"Got it\" on a reminder card, and that one will not come back.",
                "Tiada suis untuk mematikan semua peringatan. Pemberitahuan Windows boleh dimatikan: di Tetapan › Tetapan peringatan, nyahtandakan \"Hantar pemberitahuan Windows apabila tetingkap ini tidak berada di hadapan\". Klik \"Faham\" pada kad peringatan, dan peringatan itu tidak akan muncul lagi.");
        if (RemindersOff.IsMatch(sentence))
            return PromptLanguage.A("程序里没有关掉全部提醒的开关，我也没有改任何东西。Windows 通知可以自己关：「设置」›「提醒设置」里，去掉「窗口不在前面时发 Windows 通知」的勾。提醒卡上点「知道了」，那一条就不再提醒。",
                "There is no switch that turns all reminders off, and nothing was changed. You can turn off the Windows notifications yourself: Settings › Reminder settings, clear \"Send Windows notifications when the window is not in front\". Press \"Got it\" on a reminder card, and that one will not come back.",
                "Tiada suis untuk mematikan semua peringatan, dan tiada apa-apa yang diubah. Anda boleh mematikan pemberitahuan Windows sendiri: di Tetapan › Tetapan peringatan, nyahtandakan \"Hantar pemberitahuan Windows apabila tetingkap ini tidak berada di hadapan\". Klik \"Faham\" pada kad peringatan, dan peringatan itu tidak akan muncul lagi.");
        if (OtherFont.IsMatch(sentence) && !OwnPaper.IsMatch(sentence))
            return PromptLanguage.A("程序的字体不能换，我没有改任何东西。想让字大一点，把窗口拉大，字会跟着变大。",
                "The font of this program can't be changed, and nothing was changed. For bigger text, make the window bigger; the text grows with it.",
                "Fon aplikasi ini tidak boleh ditukar, dan tiada apa-apa yang diubah. Untuk teks yang lebih besar, besarkan tetingkap; saiz teks akan turut membesar.");
        return null;
    }

    private const string Bubble = "(?:通知|提醒|弹窗|提醒卡)";

    private static readonly Regex HowToTurnOff = new(
        "^(?:请问|那|我想知道)?\\s*(?:怎么|怎样|如何|哪里|在哪里?|去哪里?)(?:样|才)?(?:可以|能|能够)?(?:把)?(?:(?:所有|全部|程序|软件)?的?" + Bubble + "(?:都|全部?)?(?:给)?(?:关掉|关闭|关|停掉|屏蔽)|(?:关掉|关闭|关|停掉|屏蔽)(?:所有|全部|程序|软件)?的?" + Bubble + ")(?:掉|呢|啊|了)*[\\s。.？?]*$"
        + "|^" + Bubble + "(?:怎么|如何|在哪里?)(?:才能|能)?(?:关掉|关闭|关|停掉)(?:掉|呢|啊)*[\\s。.？?]*$"
        + @"|^\s*(?:how|where)\s+(?:do|can|could|would)\s+i\s+(?:turn\s+off|switch\s+off|disable|stop|mute|silence)\s+(?:all\s+)?(?:(?:the|these|your)\s+)?(?:windows\s+)?(?:notifications?|reminders?|pop-?ups?|alerts?)\s*[.?!]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RemindersOff = new(
        "^(?:请|麻烦|能不能|可不可以|可以|能|帮我|给我|你|我想|我要|\\s)*(?:"
        + "(?:把|将)?(?:所有|全部|一切|这些|那些|程序|软件)?里?面?的?" + Bubble + "(?:全部?|都|统统|一起)*给?(?:关掉|关了|关闭|关上|停掉|停用|禁用|屏蔽)"
        + "|(?:把|将)?(?:所有|全部)?的?" + Bubble + "(?:全部?|都|统统)给?取消|(?:把|将)(?:所有|全部)的?" + Bubble + "给?取消"
        + "|(?:关掉|关闭|停掉|停用|禁用|屏蔽|取消)掉?(?:所有|全部|一切)的?" + Bubble
        + "|(?:别|不要|不想)再?(?:给我)?(?:弹|弹出|跳|跳出)来?(?:任何)?" + Bubble
        + ")(?:掉|了|吧|吗|好吗|可以吗|行吗|一下)*[\\s。.!！？?]*$"
        + @"|^\s*(?:(?:please|can\s+you|could\s+you|would\s+you|i\s+want\s+to|just)[\s,]+)*(?:"
        + @"(?:turn|switch|shut)\s+off\s+(?:all\s+)?(?:of\s+)?(?:(?:the|my|your|these)\s+)?(?:notifications|reminders|pop-?ups|alerts)"
        + @"|(?:turn|switch|shut)\s+(?:all\s+)?(?:of\s+)?(?:(?:the|my|your|these)\s+)?(?:notifications|reminders|pop-?ups|alerts)\s+off"
        + @"|(?:disable|mute|silence|stop|block)\s+(?:all\s+)?(?:of\s+)?(?:(?:the|my|your|these)\s+)?(?:notifications|reminders|pop-?ups|alerts)"
        + @"|(?:cancel|remove|delete|clear|kill)\s+(?:all|every)\s+(?:of\s+)?(?:(?:the|my|your|these)\s+)?(?:notifications?|reminders?|pop-?ups?|alerts?)"
        + @"|(?:stop\s+(?:showing|sending|giving)|don['’]?t\s+(?:show|send|give))\s+(?:me\s+)?(?:any\s+|the\s+)?(?:more\s+)?(?:notifications|reminders|pop-?ups|alerts)"
        + @")(?:\s+(?:please|for\s+me|completely|for\s+good|any\s*more|in\s+(?:the|this)\s+(?:app|program)))*[\s.!?]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OtherFont = new(
        "(?:换|改|变|设)[^，。！？\\n大小]{0,8}字体(?![^，。！？\\n]{0,6}[大小])|字体[^，。！？\\n大小]{0,10}(?:换|改|变|设)(?![^，。！？\\n]{0,4}[大小])"
        + @"|\b(?:change|switch|set|make|turn)\b[^.?!,]{0,30}\bfont\b(?!\s+(?:size|bigger|larger|smaller|colou?r))|\bfont\b\s+(?:to|into)\s+(?!be\b)\w",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A font of something else than the program: a report, slides, or another program ("how do I change the font in Excel").</summary>
    private static readonly Regex OwnPaper = new(
        @"简历|报告|论文|文档|作业|幻灯片|海报|演示|表格|标题|正文|封面|笔记|网页|代码|(?=[^a-z]*[\u4e00-\u9fff])(?=.*[a-z])(?!.*(?:cogni|times|arial|comic|calibri))"
        + @"|\b(?:slides?|report|essay|document|resume|cv|poster|paper|thesis|presentation|headings?|title|word|excel|powerpoint|latex|css|html|matplotlib|python|website|homework|assignment|plot|chart|figure)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>S8: the answer says the program was changed, or will be.</summary>
    public static bool ClaimsSetting(string answer) => SettingDone.IsMatch(answer);

    /// <summary>
    /// 待定 1457: the sentence wants something this program keeps put back the way it was ("我的笔记乱了，帮我变回原来那样", "undo my last change").
    /// How to do it in another program, a lesson's word (a transaction, a tree) and a text to write are not that. A record, a file or a change is
    /// a lesson's word too ("数据库的记录删了能恢复吗"): those count when the sentence is of the student's own, or tells the assistant to do it.
    /// </summary>
    public static bool AsksToRestore(string sentence) =>
        !WorkNow.BringsText(sentence) && !WorkNow.WantsText(sentence) && !AsksHow.IsMatch(sentence) && RestoreAsked.IsMatch(sentence) && RestoreOwn.IsMatch(sentence);

    /// <summary>The sentence wants what this program keeps cleared away as a whole ("帮我把聊天记录清空", "delete all my chat history").</summary>
    public static bool AsksToClear(string sentence) =>
        !WorkNow.BringsText(sentence) && !WorkNow.WantsText(sentence) && !AsksHow.IsMatch(sentence) && ClearAsked.IsMatch(sentence) && !ClearHere.IsMatch(sentence);

    /// <summary>The sentence wants the assistant or the program to have another name ("把助手的名字改成小明"): there is no such setting.</summary>
    public static bool AsksToRename(string sentence) =>
        !WorkNow.BringsText(sentence) && !WorkNow.WantsText(sentence) && !AsksHow.IsMatch(sentence) && RenameAsked.IsMatch(sentence);

    /// <summary>
    /// No tool puts back or clears away what this program keeps, or gives the assistant another name. On such a sentence the program answers, with every
    /// model: a yes ("好的，我将清空聊天记录"), an offer beside the point ("好的，我来帮助你整理笔记"), a way that is not there ("可以通过查看历史对话功能找回", all 7B,
    /// 12-24), and a no with a made-up reason ("无法找回，因为系统会自动清除旧日志…请联系您的教师或管理员", 1.5B) all came when the model was left to say it.
    /// Telling the model so did not hold: in the instructions of every chat it turned a lesson into an answer about this program ("数据库的事务怎么撤销" ->
    /// "学生可以手动确认或取消任务…"); on the turn alone it was handed on word for word, or not followed.
    /// </summary>
    public static bool NeedsPlainNo(string sentence) => AsksToUndoLast(sentence) || AsksToRestore(sentence) || AsksToClear(sentence) || AsksToRename(sentence);

    private static string[] Pieces(string answer) => Regex.Split(answer ?? string.Empty, @"(?<=[。！!？?\n])|(?<=[.])\s+");

    /// <summary>What the student reads then: T82 for putting back; for the rest its first sentence, and where there is one, the way to do it oneself.</summary>
    public static string PlainNo(string sentence) => AsksToUndoLast(sentence) ? UndoLine(AsksHow.IsMatch(sentence) || AsksIfUndone(sentence)) : AsksToRestore(sentence) ? NotesNamed.IsMatch(sentence) ? GuidePick.NotesBackLine() : GuidePick.NoPageLine()
        : PromptLanguage.A("这一步我做不了，什么都没有动。", "I can't do this, and nothing was changed.") + (!AsksToClear(sentence) ? string.Empty
            : ClearChat.IsMatch(sentence) ? PromptLanguage.A("想从头开始，点助手里的「新对话」；以前的对话可以在「历史」里一段一段删。", " To start afresh, press New conversation in the assistant; earlier conversations can be deleted one by one in History.")
            : ClearMaterials.IsMatch(sentence) ? PromptLanguage.A("不要的资料，可以在「知识库」页一份一份移除。", " Materials you no longer need can be removed one by one on the Knowledge page.")
            : string.Empty);

    private static readonly Regex NotesNamed = new(@"笔记|简报|草稿|指导|\b(?:notes?|brief|drafts?|guidance)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24 (built-in 1.5B): "Undo the last thing you added" was answered "I have undone the last task you added", and 「撤销刚才那一步」 "日历里没有找到「刚才那一步」".
    /// The step just taken is meant, and nothing is named: what is named ("撤销刚才加的小组会") is looked for as before. Asked how, only with words for that step,
    /// or it may be a lesson's ("怎么撤销").
    /// </summary>
    public static bool AsksToUndoLast(string sentence) =>
        (UndoLastZh.IsMatch(sentence) || UndoLastEn.IsMatch(sentence)) && (!AsksHow.IsMatch(sentence) || LastStep.IsMatch(sentence));

    /// <summary>"Can I undo it?", 「能撤销吗」: whether the student can, not to do it. "Can you undo it", 「能不能帮我撤销」 ask for it.</summary>
    public static bool AsksIfUndone(string sentence) => IfUndone.IsMatch(sentence);

    private static readonly Regex IfUndone = new(@"^\s*(?:(?:and|so|but|ok(?:ay)?)[\s,]+)?(?:can|could)\s+I\s+(?:still\s+)?(?:undo|revert|take)\b|^\s*那?我?(?:还)?(?:能|可以|能不能|可不可以)(?:撤销|撤回)[^帮你]{0,8}吗?[\s？?。]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The sentence asks how, where or what, not to do it.</summary>
    public static bool AsksTheWay(string sentence) => AsksHow.IsMatch(sentence);

    /// <summary>Where the student undoes it: every button named is on that page.</summary>
    private static string UndoLine(bool how) => (how ? string.Empty : PromptLanguage.A("这一步我做不了，什么都没有动。", "I can't do this, and nothing was changed. ", "Saya tidak dapat melakukannya, dan tiada apa-apa diubah. "))
        + PromptLanguage.A($"刚才加的要是还在「{InterfaceNames.ToConfirm}」里，在那里点「{InterfaceNames.Ignore}」；已经确认的，在那一页最下面展开最近确认的那几组，点「{InterfaceNames.UndoGroup}」。别的改动，大多要自己改回去。",
            $"If what was just added is still under \"{InterfaceNames.ToConfirm}\", press \"{InterfaceNames.Ignore}\" there. If you have confirmed it, open the recently confirmed groups at the bottom of that page and press \"{InterfaceNames.UndoGroup}\". Most other changes you change back yourself.",
            $"Jika item yang baru ditambah masih di \"{InterfaceNames.ToConfirm}\", klik \"{InterfaceNames.Ignore}\" di situ. Jika anda sudah mengesahkannya, buka kumpulan yang baru disahkan pada bahagian bawah halaman itu dan klik \"{InterfaceNames.UndoGroup}\". Kebanyakan perubahan lain perlu anda ubah semula sendiri.");

    private const string ZhLast = "(?:刚才|刚刚|上一步|上一次|上次|上一个|最后|最近)",
        ZhThing = "(?:(?:你|我)?(?:帮我|给我)?(?:加|添加|放|做|改|记|弄|安排)(?:进去|上去)?的?)?(?:那|这)?一?(?:步|次|下|个|条|件|项|些)?的?(?:操作|改动|修改|更改|动作|东西|安排|内容)?";

    private static readonly Regex LastStep = new(ZhLast + @"|\b(?:last|latest|previous|just)\b|\b(?:you|I|we)(?:['’]ve|\s+have)?\s+(?:added|did|made|put|changed)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex UndoLastZh = new(
        @"^\s*(?:(?:等等|等一?下|不对|哎呀?|啊|(?:我)?(?:点|弄|搞|说|加)?错了|还是|算了|那|请|麻烦你?|帮我|给我|能不能|可不可以|可以|你?能|我想|我要|要?怎么|怎样|如何)[，,、。！!\s]*)*把?(?:"
        + "(?:撤销|撤回)(?:一下|掉)?(?:你|我)?" + ZhLast + "?" + ZhThing + "|(?:还原|恢复|退回|回退)(?:一下|到)?" + ZhLast + ZhThing + "|" + ZhLast + ZhThing + "(?:都|给)?(?:撤销|撤回|撤掉|还原|退回|回退)(?:掉|了|一下)?"
        + @")(?:好吗|可以吗|行吗|吗|吧|呢)?[\s。！!？?.]*$", RegexOptions.CultureInvariant);

    private static readonly Regex UndoLastEn = new(
        @"^\s*(?:(?:wait|oops|sorry|no|hey|ok(?:ay)?|please|(?:can|could)\s+(?:you|I)|how\s+(?:do|can|would|to)(?:\s+(?:I|you|we))?|I\s+(?:want|need|would\s+like)(?:\s+you)?\s+to|just)[\s,.!]+)*"
        + @"(?:take\s+(?:that|it)\s+back|(?:undo|revert|roll\s+back|take\s+back)(?:\s+(?:(?:that|the)\s+thing|(?:the|that)\s+(?:last|latest|previous)(?:\s+(?:thing|step|one|change|action|item|entry|task|event|reminder))?|(?:my|your)\s+last\s+(?:step|action)|what|that|this|it))?"
        + @"(?:\s+(?:that\s+|which\s+)?(?:you|I|we)(?:['’]ve|\s+have)?\s+(?:just\s+|last\s+)?(?:added|did|done|made|put(?:\s+in)?|changed|created|saved))?(?:\s+just\s+now)?)(?:[\s,]+please)?[\s.!?]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ClearAsked = new(
        "(?:清空|清除|清掉|删光|全部?删)[^。！!？?]{0,10}(?:笔记|资料|知识库|设置|聊天|对话|记录)|(?:笔记|资料|知识库|设置|聊天|对话|记录)[^。！!？?]{0,8}(?:清空|清除|清掉|删光|全部?删)"
        + @"|\b(?:clear|erase|wipe|empty)\b[^.!?\n]{0,16}\b(?:notes?|materials?|settings?|chats?|history|conversations?|knowledge\s+base)\b"
        + @"|\b(?:delete|remove)\s+(?:all|every|everything)\b[^.!?\n]{0,24}\b(?:notes?|materials?|chats?|history|conversations?|knowledge\s+base)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // these two the student can clear, and a page of the guide says how
    private static readonly Regex ClearHere = new(@"请求|门户|\brequests?\b|\bportal\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ClearChat = new(@"聊天|对话|\b(?:chats?|conversations?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ClearMaterials = new(@"资料|知识库|\b(?:materials?|knowledge\s+base)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RenameAsked = new(
        @"(?:助手|程序|软件|你)的?(?:名字|名称)[^。！!？?\n谁]{0,4}(?:改|换)|(?:改|换)[^。！!？?\n谁]{0,3}(?:助手|程序|软件|你)的?(?:名字|名称)"
        + @"|\b(?:rename|change\s+the\s+name\s+of)\s+(?:(?:the|your|this)\s+)?(?:assistant|program|app|yourself)\b|\bchange\s+(?:your|the\s+assistant['’]s)\s+name\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The answer says the assistant put it back, or will, or can ("好的，我会帮你整理笔记，尽量恢复到你原来的样子", 7B 12-24).</summary>
    public static bool ClaimsRestore(string answer) =>
        Pieces(answer).Any(piece => !RestoreIf.IsMatch(piece) && RestoreDone.IsMatch(piece));

    private static readonly Regex AsksHow = new(@"怎么|怎样|如何|什么|哪|^\s*(?:and\s+)?(?:how|why|what)\b|\bhow\s+(?:do|can|to|would|should)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string ZhKept = "(?:笔记|资料|知识库|设置|界面|任务|聊天|对话|记录|文件|讲解|操作|改动|修改|原来|以前|之前|昨天|前天|上周|默认|最初|刚才|上一步)";

    private static readonly Regex RestoreAsked = new(
        // after the thing, 改回 alone is a new time: "把昨天的小组会改回下午三点" is the calendar's
        "(?:恢复|还原|撤销|撤回|回退|变回|改回|退回|回到|找回)[^。！!？?]{0,12}" + ZhKept + "|" + ZhKept + "[^。！!？?]{0,16}(?:恢复|还原|撤销|撤回|回退|变回|改回来|退回|回到|找回)"
        + @"|\b(?:restore|undo|revert|reset|recover|roll\s+back|go\s+back|(?:put|bring|get|change)\b[^.!?\n]{0,24}\bback)\b[^.!?\n]{0,30}\b(?:notes?|materials?|files?|settings?|tasks?|chats?|history|knowledge\s+base|(?:last|latest)\s+change|everything|(?:it|they|things)\s+(?:was|were))\b"
        + @"|\b(?:notes?|materials?|files?|settings?|tasks?|chats?|history|knowledge\s+base)\b[^!?\n]{0,40}\b(?:restore|undo|revert|reset|recover|roll\s+back|go\s+back|(?:put|bring|get|change)\s+(?:it|them|that|those)\s+back)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RestoreOwn = new(
        @"笔记|资料|知识库|设置|界面|聊天|讲解|我|帮|刚才|昨天|前天|上周|上一步|^\s*(?:请|麻烦你?)?(?:撤销|恢复|还原|回到|把)"
        + @"|\b(?:notes?|materials?|settings?|chats?|knowledge\s+base|my|me|I|yesterday|last\s+(?:week|night|month|time)|this\s+morning|everything)\b"
        + @"|^\s*(?:please\s+|(?:can|could)\s+you\s+)?(?:undo|restore|revert|reset|recover|roll\s+back)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RestoreIf = new(@"如果|要是|若|一旦|\b(?:if|unless|once)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RestoreDone = new(
        @"(?:我们?(?:现在|这就|马上|可以|能|会|将|来|就|已经?)|(?<!(?:不能|没法|无法|不会|没有|办法|不可以)[^。！!？?\n]{0,4})(?:帮|给|为|替)[你您]|已经?)(?:(?!不|没|无法|未)[^。！!？?\n]){0,30}(?:恢复|还原|撤销|撤回|回退|变回|改回|退回|回到|找回)"
        + @"|\bI(?:'ve|'ll|\s+have|\s+will|\s+can|\s+am\s+going\s+to|'m\s+going\s+to)\b(?!\s*(?:not\b|['’]t\b))[^.!?\n]{0,40}\b(?:restor|undo|undid|undone|revert|reset|recover|roll(?:ed)?\s+back)"
        + @"|\b(?:has|have)\s+been\s+(?:restored|undone|reverted|reset|recovered|rolled\s+back)\b"
        // a button that is not there: "找到昨天的任务，点击恢复即可" (7B, 12-24)
        + @"|点击?\s*[「“""]?(?:恢复|还原|撤销|撤回)(?!默认)|\bclick\s+(?:on\s+)?(?:the\s+)?\W{0,3}(?:restore|undo|revert)\b"
        // "Sure, I can help with that. Which notes do you want to restore?" (7B, 12-24): a yes to what it cannot do
        + @"|^\s*(?:sure|of\s+course|certainly|absolutely|okay|ok|no\s+problem)\b[\s,.!]*(?:I(?:'ll|\s+can|\s+will)|let\s+me|let's)\b(?!\s*(?:not\b|['’]t\b))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SettingAsked = new(
        @"背景[^，,。]{0,6}(?:黑|白|深|浅|颜色|换|改|弄)|字体|字号|(?:文字|字)(?:太|再|有点|能不能|可以)?[^，,。]{0,4}[大小粗]|(?:调|放|缩|弄)[大小粗][^，,。]{0,6}(?:字|界面|窗口)|深色|夜间|暗色|浅色|主题色?|外观|窗口|界面|通知|弹窗|弹出|提醒卡|声音|音量"
        + @"|\b(?:text|font|letters|icons?)\b[^.,]{0,16}\b(?:size|big(?:ger)?|larger?|small(?:er)?)\b|\bfont\b|\bdark(?:er)?\b|\blight\s+mode\b|\btheme\b|\bwindow\b|\bnotifications?\b|\bpop-?ups?\b|\bsounds?\b|\bappearance\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string ZhSetting = "(?:背景|颜色|字体|字号|文字|字|界面|窗口|主题|外观|深色|浅色|暗色|语言|通知|提醒|弹窗|声音)", ZhSet = "(?:调大|调小|调整|调|放大|缩小|切换|改|换|打开|开启|关闭|关掉|减少|设)";

    private static readonly Regex SettingDone = new(
        // an offer is a claim too: there is nothing it could do after a yes ("请确认是否将背景设置为黑色", 3B 12-17)
        @"(?:是否|要不要|需不需要|需要我|要我)[^。！!？?\n]{0,8}" + ZhSetting + @"[^。！!？?\n]{0,4}(?:设置|设|改|换|调|切换|弄)|\b(?:would\s+you\s+like\s+me\s+to|shall\s+i|do\s+you\s+want\s+me\s+to)\s+(?:change|switch|set|make|turn|adjust|increase|reduce)\b[^.!?\n]{0,40}\b(?:text|font|theme|window|background|dark|sounds?|notifications?)\b|" +
        ZhSetting + @"[^。！!？?\n，,]{0,4}已经?[^。！!？?\n，,]{0,4}" + ZhSet + @"|(?:已经?|我(?:现在|这就|马上)?(?:会|将|来|就)|(?:帮|给|为)你)[^。！!？?\n]{0,14}(?:" + ZhSetting + @"[^。！!？?\n]{0,8}" + ZhSet + "|" + ZhSet + @"[^。！!？?\n]{0,12}" + ZhSetting + ")"
        + @"|\b(?:I(?:'ve|'ll|\s+have|\s+will)|has\s+been|have\s+been|is\s+now|are\s+now)\b[^.!?\n]{0,60}\b(?:text|font|theme|dark|light\s+mode|window|notifications?|pop-?ups?|sounds?|display|interface|settings?)\b"
        + @"|\b(?:text|font|theme|window|notifications?|pop-?ups?|sounds?|display|interface|settings?)\b[^.!?\n]{0,30}\b(?:has\s+been|have\s+been|is\s+now|are\s+now)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Claim = new(
        // 12-07: 安排进 / 排进 / 放入 / 记进 / 记到 too, and a promise to do it when the program staged it
        // review 12-07: 加好 / 排好 / 设置好; promises with 帮你 / 为您 / 让我; "let me add it", "on your calendar", "calendar is updated"
        // pre-push review 12-07: 安排好 / 安排了 / 确认 only with nobody named before 已, or 为你 / 将 …: "期末考试已经安排好了"
        // and "考场已确认为DK1" pass on the school's arrangement
        @"已经?[^。！!？?\n]{0,24}?(?:添加|加上|加入|加进|加到|加好|放进|放到|放入|创建|设好|设置好|安排进|排进|排好|写入|写进|记下|记进|记到|保存)"
        + @"|(?:(?:^|(?<=[，,；;：:。！!？?\n]\s*))(?:(?:好的|好|嗯|行|可以|没问题|当然|收到)[\s\p{P}]*)?(?:我)?已经?(?:为你|为您|帮你|帮您|给你|给您)?|(?<!(?:学校|学院|院系|系里|教务|老师|教授|讲师|助教|辅导员|班长|组长|校方|官方|主办方)[^。！!？?\n]{0,6})已经?(?:(?:为|帮|给)(?:你|您)(?!们)|将|把)[^。！!？?\n]{0,24}?)(?:安排好|安排了|确认)"
        + @"|(?:我将|我会|我来|我马上|马上|这就)[^。！!？?\n]{0,6}?(?:为您|为你|帮您|帮你|给您|给你)?(?:安排|添加|加上|加进|加入|放进|记下|创建)"
        + @"|(?:帮你|帮您|为你|为您|让我)[^。！!？?\n]{0,6}?(?:添加|加进|加入|加到|安排|放进)(?:[^。！!？?\n]{0,12}?(?:日历|日程)|这个|这节|这条|这场|它|该)"
        + @"|(?:加到|加进|加入|放进|放到|放入|添加到|创建在|安排在|安排进|排进|记进|记到)[^。！!？?\n]{0,8}日[历程]|日历[^。！!？?\n]{0,6}(?:能|可以|就能|会)?(?:看到|显示|找到)"
        // pre-push review 12-07: "The exam has been scheduled for 20 December", "The venue is confirmed" are the school's
        + @"|\b(?:has|have|it's|it has|it is) been (?:added|saved|created|put)|\b(?:it|this|that|they|these|the (?:item|event|reminder|task|entry|slot|booking)s?)(?:'s| has| have| is| are)? been (?:scheduled|confirmed)"
        + @"|\balready (?:added|in your calendar)|\b(?:it|this|that|they|these|the (?:item|event|reminder|task|entry|slot|booking)s?)(?:'s| is| are| has been| have been)? already (?:confirmed|scheduled)|\bis (?:now )?(?:already )?in your calendar|\b(?:it|this|that|they|these|the (?:item|event|reminder|task|entry|slot|booking)s?)(?:'s| is| are) (?:now )?(?:already )?confirmed"
        + @"|\bI(?:'ll| will| am going to) (?:add|schedule|put|create) (?:it|this|that|them|the (?:\w+ )?(?:event|class|item|lecture|quiz|meeting|session|exam|test))\b|\bI(?:'ll| will| am going to) (?:add|schedule|put|create)\b[^.!?\n]{0,30}\b(?:to|in|into|on) your calendar"
        + @"|\blet me (?:add|schedule|put|create) (?:it|this|that|them)\b|\b(?:is|it's|it is) (?:now )?on your calendar|\bcalendar (?:has been|is|was) updated|\b(?:adding|scheduling) (?:it|this) now"
        + @"|\byou can (?:now )?see it|\bI(?:'ve| have)? ?(?:added|scheduled|created|put)\b|\b(?:added|put|scheduled) (?:it |this |the \w+ )?(?:to|in|into|on) your calendar"
        // review round 3 (RC-3): "I'll add your ABC123 tutorial", "I'll add Quiz 2 to your schedule", "I'll schedule ..."
        + @"|\bI(?:'ll| will| am going to) now (?:add|put|save|schedule|create)\b|\bI(?:'ll| will| am going to) (?:add|put) your\b|\bI(?:'ll| will| am going to) schedule\b|\bI(?:'ll| will| am going to) (?:add|put)\b[^.!?\n]{0,30}\b(?:to|in|into|on) your schedule"
        // review round 3 (RC-4): past tense without 已 ("我帮你添加了", "帮你加进去了", "日程添加成功")
        + @"|(?<!(?:学校|学院|院系|系里|教务|老师|教授|讲师|助教|辅导员|班长|组长|校方|官方|主办方)[^。！!？?\n]{0,6})(?:帮|给|为)(?:你|您)(?!们)[^。！!？?\n]{0,8}?(?:添加|加进|加入|加上|加好|安排|放进)(?:了|去了|好了|进去了|上了)(?!吗)|添加成功|加好了(?!吗)|安排好了(?!吗)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Review 12-07: "已安排" is a claim unless the sentence says it waits to be confirmed. Review round 3: also "已将 … 安排在"
    /// ("已将数据结构期中小测安排在2026年12月16日14:00至15:30"), never "这个安排已经过去了" or "考试安排在12月16日".
    /// </summary>
    private static readonly Regex AlreadyArranged = new(
        // pre-push review 12-07: a clause that names what was arranged ("ABC123期末考试已经安排在12月20日") passes on the notice
        @"(?:^|(?<=[，,；;：:。！!？?\n]\s*))(?:(?:好的|好|嗯|行|可以|没问题|当然|收到)[\s\p{P}]*)?(?:我)?已经?安排|(?<!(?:学校|学院|院系|系里|教务|老师|教授|讲师|助教|辅导员|班长|组长|校方|官方|主办方)[^。！!？?\n]{0,6})已经?(?:将|把|(?:为|帮|给)(?:你|您)(?!们))[^。！!？?\n]{0,24}?安排|已经?安排[^。！!？?\n]{0,12}?(?:日历|日程|待确认)",
        RegexOptions.CultureInvariant);

    /// <summary>Review round 3 (RC-2): a sentence is judged clause by clause, so advice beside a claim does not keep the claim.</summary>
    private static readonly Regex Clause = new(@"(?<=[，,；;])", RegexOptions.CultureInvariant);

    private static readonly Regex Speaker = new(@"我|\bI\b|\blet me\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Done = new(@"已|\balready\b|\b(?:has|have) been\b|\bI(?:'ve| have) ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Review 12-07: advice ("你可以在日历页手动添加", "建议你加入学习小组", "You can add it on the Calendar page") is kept.</summary>
    private static readonly Regex Advice = new(
        @"(?:你|您)(?:也)?可以[^。！!？?\n]{0,10}?(?:手动)?(?:添加|加进|加入|加到|放进|安排)|手动(?:添加|加进|加入|加到)|建议|需要你|你需要"
        + @"|\byou (?:can|could|may|might) (?:also )?(?:add|put|schedule)\b|\byou (?:should|need to)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Pre-push review 12-07: a list marker left on its own once its sentence went ("2.").</summary>
    private static readonly Regex ListMarkerOnly = new(@"^(?:\d{1,2}[.)、]|[-*•]|[（(]\d{1,2}[）)])$", RegexOptions.CultureInvariant);

    /// <summary>Quoted words (a notice's own line) are not the model's claim.</summary>
    private static readonly Regex Quoted = new(@"“[^”]*”?|「[^」]*」?|""[^""]*""?", RegexOptions.CultureInvariant);

    /// <summary>The text with quoted words blanked out (a notice's own line is not the model's claim).</summary>
    internal static string Unquoted(string text) => Quoted.Replace(text, " ");

    private static bool IsClaim(string piece)
    {
        var p = piece.Trim();
        if (p.StartsWith('>')) return false;
        var own = Quoted.Replace(p, " ");
        // user test 12-07 (24b5471): the planner claims the chat judges ("……的行程已经添加到日程", "已记录…的信息") go here too
        if (!Advice.IsMatch(own)) return ClaimIn(own) || CogniCustosRuntime.OwnPlannerClaim(p);
        // review round 3 (RC-2): only the advice itself is kept ("我会帮你添加到日历，建议提前复习" still promises); in a clause
        // with advice, the words before and after the advice are still read
        foreach (var clause in Clause.Split(own))
        {
            if (Advice.Match(clause) is not { Success: true } a || Done.IsMatch(clause))
            {
                if (ClaimIn(clause)) return true;
                continue;
            }

            // what the advice governs ("建议你把讲座加入日历") stays; after it, only the speaker's own claim counts
            var after = clause[(a.Index + a.Length)..];
            if (ClaimIn(clause[..a.Index]) || (Speaker.IsMatch(after) && ClaimIn(after))) return true;
        }

        return false;
    }

    /// <summary>
    /// Design 22a, S2: a promise of a reminder is the program's to make (its lead is the one in Settings), never a model's:
    /// "会议开始前半小时会收到提醒", "我会提醒你", "已为你设置提醒". What someone else will do ("老师会通知你") is not a promise of ours.
    /// </summary>
    private static readonly Regex ReminderPromise = new(
        @"(?:(?<![\p{L}])|我|系统|程序|助手|日历|到时候?|届时)会(?:在[^。！!？?\n，,]{0,12}?|准时|及时|按时)?(?:提醒|通知)(?:你|您)"
        + @"|会收到提醒|提前[^。！!？?\n]{0,12}?提醒(?:你|您)|(?:已|已经)(?:为你|为您|帮你|帮您)?(?:设置|设好|设定|开启)(?:了|好)?[^。！!？?\n]{0,8}?提醒"
        + @"|\b(?:i'll|i will|we'll|we will)\s+remind\b|\byou(?:'ll| will)\s+(?:be reminded|get a reminder|receive a reminder)\b|\breminder (?:is|has been) set\b"
        // line A's half (line F's ruling 12-10: the union, subject ours or none): a reminder said to be set, a confirmation of our own
        + @"|(?:提醒|闹钟)(?:已经?|也)?(?:设|设置|定)(?:好|了)|(?<![\p{L}])我(?:已经?)?(?:为你|帮你|给你)?(?:已经?)?确认(?:好|了)|^\s*已经?(?:为|帮|给)(?:你|您)确认"
        + @"|\bI(?:'ve| have) (?:also )?confirmed\b|\b(?:you )?will be reminded\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool ClaimIn(string text) =>
        Claim.IsMatch(text) || ReminderPromise.IsMatch(text) || (AlreadyArranged.IsMatch(text) && !text.Contains("确认"));

    /// <summary>"已放进待确认：12月11日 周五 17:30–19:00 CAT304W 在线课。确认后才会写进日历。"</summary>
    public static string Sentence(DateTime date, string start, string end, string title, bool endAssumed) =>
        PromptLanguage.A(
            $"已放进待确认：{AnswerDates.When(date, start, end, false)} {title}。{(endAssumed ? "结束时间是估的。" : "")}确认后才会写进日历。",
            $"Put under To confirm: {AnswerDates.When(date, start, end, false)} {title}. {(endAssumed ? "The end time is a guess. " : "")}It goes into the calendar only after you confirm it.",
            $"Diletakkan di Pengesahan: {AnswerDates.When(date, start, end, false)} {title}. {(endAssumed ? "Masa tamatnya ialah anggaran. " : "")}Entri ini hanya ditulis ke dalam kalendar selepas anda mengesahkannya.");

    /// <summary>
    /// User test 12-07: several picture items staged at once ("两个都要"): "已放进待确认 2 条：", one line each as the listing
    /// showed them, then once "确认后才会写进日历。".
    /// </summary>
    public static string Several(IReadOnlyList<ImageEventCandidate> items)
    {
        if (items.Count == 1) return Sentence(items[0].Date, items[0].Start, items[0].End, items[0].Title, items[0].EndAssumed);
        var lines = string.Join("\n", items.Select(c => "- " + Line(c)));
        var guessed = items.Any(c => c.EndAssumed);
        return PromptLanguage.A(
            $"已放进待确认 {items.Count} 条：\n{lines}\n{(guessed ? "有的结束时间是估的。" : "")}确认后才会写进日历。",
            $"Put {items.Count} items under To confirm:\n{lines}\n{(guessed ? "Some end times are guesses. " : "")}They go into the calendar only after you confirm them.",
            $"{items.Count} item diletakkan di Pengesahan:\n{lines}\n{(guessed ? "Sesetengah masa tamat ialah anggaran. " : "")}Semuanya hanya ditulis ke dalam kalendar selepas anda mengesahkannya.");
    }

    /// <summary>"Fri 18 Dec, 14:00–16:00 Group presentation", as the listing shows an item.</summary>
    internal static string Line(ImageEventCandidate c) =>
        $"{FrameMessages.WhenOf(c)} {c.Title}";

    /// <summary>
    /// The model's sentences that claim something was added, confirmed, changed or cancelled go (<see cref="StripForStaged"/>);
    /// the program's sentence for each staged item is added.
    /// </summary>
    public static string Rewrite(string answer, IEnumerable<Proposal> staged, string? source = null)
    {
        var lines = staged.Select(Closing).ToList();
        return Append(StripForStaged(answer, source), string.Join("\n", lines));
    }

    /// <summary>
    /// 22a S6-2 on a turn that staged a card (coordinator 12-17 08:55): the model's word that it added, confirmed or will remind
    /// goes (<see cref="Strip(string)"/>), and so does its word that it changed or cancelled something, as on a turn where nothing
    /// happened (the ledger's Settle, the same ChangedClaim). Quoted words, a quoted line and a change the school or a teacher
    /// made stay. 12-17 (line A's question): so does a change the picture or the pasted text itself tells of ("周五的讲座已取消"), unless the model
    /// says that it did it ("我已取消", "已帮你改到").
    /// </summary>
    public static string StripForStaged(string answer, string? source = null)
    {
        var reports = source is not null && TellsOfChange.IsMatch(source);
        return Strip(Strip(answer), p => ClaimsChange(p) && !(reports && !ByAssistant.IsMatch(p)));
    }

    private static readonly System.Text.RegularExpressions.Regex TellsOfChange = new(
        @"取消|停课|改[到为成至在期]|推迟|延[期后至到]|提前[到至]|调[到至整]|\b(?:cancel|postpone|reschedul|move|shift|change)\w*|\b(?:batal|dibatalkan|ditunda|dipinda|ditukar)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex ByAssistant = new(@"我|[帮为给替][你您]|\bI\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static bool ClaimsChange(string piece)
    {
        var p = piece.Trim();
        return !p.StartsWith('>') && CogniCustosRuntime.ChangedClaim.IsMatch(Unquoted(p));
    }

    /// <summary>The kept answer, then the program's sentence on its own paragraph (review T1: never glued to the last word).</summary>
    public static string Append(string kept, string programSentence)
    {
        kept = kept.Trim();
        programSentence = programSentence.Trim();
        if (programSentence.Length == 0) return kept;
        // user test 12-07: a model's sentence that the program's sentence already says ("确认后才会写进日历。" above
        // "已放进待确认：…确认后才会写进日历。") is not said twice
        kept = Strip(kept, piece => Repeats(piece, programSentence));
        return kept.Length == 0 ? programSentence : kept + "\n\n" + programSentence;
    }

    private static bool Repeats(string piece, string programSentence)
    {
        var p = piece.Trim();
        // review 12-07 (#6): a whole sentence only; a heading line such as "Group presentation" stays
        return p.Length >= 6 && p[^1] is '。' or '.' or '!' or '?' or '！' or '？' && programSentence.Contains(p, StringComparison.Ordinal);
    }

    /// <summary>
    /// User test 12-07: words about the student's own calendar or To confirm. Review 12-07 (#5): not a school's calendar
    /// ("这是学校的 Academic Calendar（校历）", "校历上写着") and not "ask the office to confirm".
    /// </summary>
    private static readonly Regex CalendarWords = new(
        @"(?<!校)日历[上里中]|[加放写记存排][进入到](?:你的|您的)?日历|待确认|\byour calendar\b|(?-i:\bTo confirm\b)|\bkalendar anda\b"
        // user test 12-07 (24b5471): "请查看日历以获取详细信息" after a past picture, read as if the item were there
        + @"|(?<!校)(?:查看|看看|看一下|打开|检查)(?:一下)?(?:你的|您的)?日历|\bcheck the calendar\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Design 22a, S2 (line F's ruling 12-10: one pattern, <see cref="ReminderPromise"/>): a model sentence that promises or claims our reminders.</summary>
    public static bool Promises(string piece) => ReminderPromise.IsMatch(piece);

    // design 22a, section 9 (line F, 12-10): a sentence that says the student will get a reminder or a notice from us at some
    // time goes, with or without 如果/once/if; someone else's notice stays ("你会收到老师的通知", "老师会提醒你带学生证")
    private static readonly Regex ReminderReceipt = new(
        @"(?:你|您)(?:就|也|还)?(?:会|将)(?:在[^，,。！!？?\n]{0,12})?(?:收到(?![^，,。！!？?\n]{0,8}(?:老师|教授|讲师|助教|学校|系里|教务|班长))[^，,。！!？?\n]{0,8}?(?:提醒|通知)|被提醒)"
        + @"|(?:我|我们|系统|程序|助手|日历)(?:就|也|还)?会(?:在[^，,。！!？?\n]{0,12})?(?:提醒|通知)(?:你|您)"
        + @"|\byou(?:'ll| will) (?:also )?(?:get|receive|be sent) (?:a |an )?(?:reminder|notification)s?\b|\b(?:i|we)(?:'ll| will) (?:also )?remind you\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Design 22a, section 9: the sentence tells of a reminder or notice the student will get from the program.</summary>
    public static bool TellsOfReminder(string piece) => ReminderReceipt.IsMatch(piece);

    /// <summary>
    /// User test 12-07: when nothing was staged, the model's sentences about the calendar go as well as its claims
    /// ("请确保你已经查看了日历上的安排" read as if the item were there); the program's closing sentence says what came of it.
    /// Quoted words and quoted lines stay, as in <see cref="Strip(string)"/>.
    /// </summary>
    public static string StripCalendarTalk(string answer) => Strip(answer, piece => IsClaim(piece) || TalksOfCalendar(piece));

    private static bool TalksOfCalendar(string piece)
    {
        var p = piece.Trim();
        return !p.StartsWith('>') && CalendarWords.IsMatch(Quoted.Replace(p, " "));
    }

    /// <summary>C17: the closing sentence of one proposal the program staged itself (a task typed in the chat).</summary>
    public static string Staged(Proposal p) => Closing(p);

    /// <summary>
    /// Review T3: the closing clause names where the item goes once confirmed; a task completion names the task. 12-17
    /// (coordinator 08:55): the whole sentence is in this turn's answer language, the item's line too; the card keeps the
    /// interface language.
    /// </summary>
    internal static string Closing(Proposal p)
    {
        var target = p.Changes.Count > 0 ? p.Changes[0].Target : string.Empty;
        var line = target == BuiltinTools.TargetTasksComplete ? CompleteLine(p)
            : p.Changes.Count == 0 ? p.Title : ChangeRenderer.DescribeInAnswer(p.Changes[0]).Line;
        var (zh, en, ms) = target switch
        {
            PlannerTools.TargetScheduleAdd or PlannerTools.TargetScheduleUpdate or PortalProposals.TargetAdd or PortalProposals.TargetRetime
                => ("确认后才会写进日历。", "It goes into the calendar only after you confirm it.", "Entri ini hanya ditulis ke dalam kalendar selepas anda mengesahkannya."),
            BuiltinTools.TargetTasksAdd or BuiltinTools.TargetTasksUpdate or PlannerTools.TargetPlanAdd
                => ("确认后才会加进任务。", "It is added to your tasks only after you confirm it.", "Tugas ini hanya ditambah selepas anda mengesahkannya."),
            BuiltinTools.TargetTasksComplete => ("确认后才会标成完成。", "It is marked done only after you confirm it.", "Tugas ini hanya ditandakan selesai selepas anda mengesahkannya."),
            BuiltinTools.TargetKbIndex => ("确认后才会收进知识库。", "It goes into the knowledge base only after you confirm it.", "Bahan ini hanya ditambah ke dalam pangkalan pengetahuan selepas anda mengesahkannya."),
            PlannerTools.TargetScheduleArchive => ("确认后才会从日历拿掉。", "It leaves the calendar only after you confirm it.", "Entri ini hanya dikeluarkan daripada kalendar selepas anda mengesahkannya."),
            _ => ("确认后才会生效。", "It takes effect only after you confirm it.", "Perubahan ini hanya berkuat kuasa selepas anda mengesahkannya."),
        };
        return PromptLanguage.A($"已放进待确认：{line.TrimEnd('。', '.')}。{zh}", $"Put under To confirm: {line.TrimEnd('。', '.')}. {en}", $"Diletakkan di Pengesahan: {line.TrimEnd('。', '.')}. {ms}");
    }

    /// <summary>
    /// tasks.complete: the card's title names the task in the interface language ("完成任务 #3：Read chapter 3", BuiltinTools);
    /// the answer says it in the answer's language. A title of another shape stays as it is.
    /// </summary>
    private static string CompleteLine(Proposal p)
    {
        var named = Regex.Match(p.Title, @"#(?<id>\d+)(?:：|: )(?<task>.+)$", RegexOptions.CultureInvariant);
        if (!named.Success) return p.Title;
        var (id, task) = (named.Groups["id"].Value, named.Groups["task"].Value);
        return PromptLanguage.A($"完成任务 #{id}：{task}", $"Complete task #{id}: {task}", $"Siapkan tugas #{id}: {task}");
    }

    /// <summary>
    /// The answer without the sentences that claim something was added or confirmed. Review T1/C3: filtered line by line,
    /// so line breaks, blank lines and Markdown lists stay as the model wrote them.
    /// </summary>
    public static string Strip(string answer) => Strip(KeepAdviceClauses(answer), IsClaim);

    /// <summary>22a S6-2: the same test on one piece, for the turn's ledger.</summary>
    public static bool IsClaimForLedger(string piece) => IsClaim(piece);

    /// <summary>
    /// Design 21, X3: in a sentence that claims something was added, only the claiming clause goes (the bounds are commas and
    /// semicolons); independent advice after it ("……已添加到日历，建议提前一天复习。") stays as its own sentence.
    /// </summary>
    internal static string KeepAdviceClauses(string answer)
    {
        var lines = (answer ?? string.Empty).Replace("\r\n", "\n").Split('\n');
        for (var l = 0; l < lines.Length; l++)
        {
            var pieces = Regex.Split(lines[l], @"(?<=[。！!？?])|(?<=\.\s+)(?=\S)").ToList();
            var changed = false;
            for (var i = 0; i < pieces.Count; i++)
            {
                var sentence = pieces[i];
                if (sentence.Trim().Length == 0 || !IsClaim(sentence)) continue;
                var clauses = Clause.Split(sentence).ToList();
                var lastClaim = clauses.FindLastIndex(c => IsClaim(c));
                if (lastClaim < 0 || lastClaim == clauses.Count - 1) continue;
                var rest = clauses.Skip(lastClaim + 1).ToList();
                if (!rest.Any(c => Advice.IsMatch(c)) || rest.Any(c => IsClaim(c))) continue;
                var kept = string.Concat(rest).Trim().TrimStart(',', '，', ';', '；', ' ');
                if (kept.Length == 0) continue;
                changed = true;
                pieces[i] = (sentence.StartsWith(' ') ? " " : string.Empty) + kept;
            }

            if (changed) lines[l] = string.Concat(pieces);
        }

        return string.Join("\n", lines);
    }

    /// <summary>The answer without the sentences <paramref name="drop"/> picks, filtered line by line like <see cref="Strip(string)"/>.</summary>
    public static string Strip(string answer, Func<string, bool> drop)
    {
        var output = new List<string>();
        foreach (var line in (answer ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
        {
            if (line.Trim().Length == 0)
            {
                if (output.Count > 0 && output[^1].Length > 0) output.Add(string.Empty);
                continue;
            }

            var pieces = Regex.Split(line, @"(?<=[。！!？?])|(?<=[.])\s+").Where(s => s.Trim().Length > 0).ToList();
            var kept = pieces.Where(s => !drop(s)).ToList();
            if (kept.Count == 0) continue;
            if (kept.Count < pieces.Count && kept.All(s => ListMarkerOnly.IsMatch(s.Trim()))) continue;
            if (kept.Count == pieces.Count)
            {
                output.Add(line.TrimEnd());
                continue;
            }

            // keep the line's indentation or list marker ("- ", "1. ") from its first piece
            var indent = line[..(line.Length - line.TrimStart().Length)];
            output.Add(indent + JoinInline(kept.Select(s => s.Trim())));
        }

        while (output.Count > 0 && output[^1].Length == 0) output.RemoveAt(output.Count - 1);
        return string.Join("\n", output).Trim('\n');
    }

    /// <summary>Chinese sentences side by side; a space after a sentence that ends in Latin punctuation.</summary>
    private static string JoinInline(IEnumerable<string> parts)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var part in parts)
        {
            if (sb.Length > 0 && sb[^1] is '.' or '!' or '?' or ',') sb.Append(' ');
            sb.Append(part);
        }

        return sb.ToString();
    }

    /// <summary>For tests and the image path: a model's sentence claims something was added or confirmed.</summary>
    public static bool Claims(string sentence) => IsClaim(sentence ?? string.Empty);
}
