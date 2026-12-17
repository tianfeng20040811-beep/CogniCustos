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
        if (_whichChoice is null && CurrentFrame is { Waiting: "none" } after && after.Candidates.Count > 0 && after.StagedPicks.Count > 0)
        {
            var named = message.Trim();
            if (await PickAfterStagingAsync(after, named, FrameClock().Date, ct).ConfigureAwait(false) is { } more)
            {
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
        + @"|一下|给我|想要|我们|我|俩|想|都|全|要|加|添|放|记|排|进|到|日历|日程|里|上|吧|呀|啊|哦|嗯|了|请|好|行|的|这|那"
        + @"|\b(?:both|two|all|of|them|these|please|add|yes|ok|okay|sure|the|to|my|it|calendar|thanks|i'd|i’d|i|and|want|like|would|need|just|go|ahead|take|everything|every|each|events?|items?|pls|thx)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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
        return (PromptLanguage.A($"按我说的 {s}", $"Use mine: {s}"),
            kind == "image" ? PromptLanguage.A($"按图里的 {o}", $"Use the picture's: {o}") : PromptLanguage.A($"按原文 {o}", $"Use the text's: {o}"));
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
            $"You said {AnswerDates.Day(said, today, code)}; {whereEn} {AnswerDates.Day(source, today, code)}{(past ? " (already past)" : "")}. Which one should I add?");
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
        if (first is { } head && IsChangeRequest(head.Words)) return first;
        if (!text.Contains('\n') || RequestAtEnd(text) is not { } end) return first;
        if (first is not { } asked || !AsksSomethingElse(asked.Words)) return end;
        var cut = end.Attached.IndexOf('\n');
        var middle = cut < 0 ? string.Empty : end.Attached[(cut + 1)..].Trim();
        return ImageEvents.LooksLikeNotice(middle) ? (asked.Words + "\n" + end.Words, middle) : first;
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
        @"挪|移到|改到|改成|改为|改一下|推迟|延后|提前到|换到|调到|取消|删|\b(?:move|moved|reschedul\w*|postpone\w*|change|delay|cancel|delete|shift)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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

    /// <summary>
    /// #19 for typed text: a change request with pasted text that holds a dated, timed item. Asks first when the student's own
    /// date differs; otherwise the program stages the item itself. Null when the message is not like that.
    /// </summary>
    private async Task<ChatReply?> PastedItemAsync(string message, CancellationToken ct)
    {
        if (SplitAttached(message) is not { } parts || !IsChangeRequest(parts.Words) || MoveWords.IsMatch(parts.Words)) return null;
        var today = FrameClock().Date;
        var scan = ImageEvents.Find(parts.Attached, today, "text");
        var item = scan.First ?? scan.Past;
        if (item is null) return null;
        var said = SaidDate(parts.Words, today);
        // review 12-07: the student's date (round 3: and the title words that set one item apart) names one of the text's
        // items: that one, with no question; several, or none named: list them, stage nothing
        var (picked, choose) = Resolve(parts.Words, scan.All, said);
        if (picked is not null)
        {
            // C06 ruling 5 (Fable 12-17): a date that disagrees with its weekday is asked about first (T10, two buttons)
            if (await AskClashFirstAsync(picked, scan.All, parts.Words, "text", ct).ConfigureAwait(false) is { } pickedClash) return pickedClash;
            return ChatReply.Of((await StageItemAsync(picked, "text", ct).ConfigureAwait(false)).Sentence) with { ByProgram = true };
        }
        if (choose is not null) return ChatReply.Of(ImageMessages.WhichOne(choose, today, "text")) with { ByProgram = true };
        if (said is { } s && s.Date.Date != item.Date.Date) return AskDate(item, s.Date, s.Words, "text", today, []);
        if (scan.First is null)
            return ChatReply.Of(PromptLanguage.A($"原文里的日期「{item.Words}」是 {ImageMessages.Day(item.Date, today)}，已经过去了，没有提议。",
                $"The text's date \"{item.Words}\" is {ImageMessages.Day(item.Date, today)}, which has passed, so nothing was put under To confirm.")) with { ByProgram = true };
        if (await AskClashFirstAsync(scan.First, scan.All, parts.Words, "text", ct).ConfigureAwait(false) is { } firstClash) return firstClash;
        var (sentence, _) = await StageItemAsync(scan.First, "text", ct).ConfigureAwait(false);
        // review C1: never drop the others silently
        if (scan.Timed > 1) sentence += "\n\n" + MoreInText(scan.Timed);
        return ChatReply.Of(sentence) with { ByProgram = true };
    }

    internal static string MoreInText(int count) => PromptLanguage.A(
        $"原文里一共认出 {count} 处带时间的安排，只提了第一处；其余的分开发给我，或在日历页手动添加。",
        $"Items with a time found in the text: {count}. Only the first was put under To confirm. Send the others one at a time, or add them on the Calendar page.");

    /// <summary>The question with its two buttons; nothing is staged until one is pressed.</summary>
    private ChatReply AskDate(ImageEventCandidate item, DateTime said, string saidWords, string kind, DateTime today, IReadOnlyList<string> notes)
    {
        var (mine, theirs) = ChoiceLabels(said, item.Date, kind);
        _dateChoice = new PendingDateChoice(item, said, saidWords, kind, mine, theirs);
        return new ChatReply(ChoiceQuestion(said, item.Date, today, kind), notes) { ByProgram = true, Choices = [mine, theirs] };
    }

    /// <summary>One schedule proposal for the item, and the program's sentence about it (or why it was not staged).</summary>
    private async Task<(string Sentence, string? ProposalId)> StageItemAsync(ImageEventCandidate item, string kind, CancellationToken ct, string? note = null)
    {
        var payload = ImageEvents.Payload(item, kind);
        if (BuiltinTools.WaitingAlready((ApprovalGate)Gate, PlannerTools.TargetScheduleAdd, payload) is not null)
            return (ImageMessages.AlreadyPending(), null);
        var day0 = item.Date.ToString("yyyy-MM-dd");
        var sameDay = await Schedule.ListRangeAsync(day0, day0, ct).ConfigureAwait(false);
        if (sameDay.Any(b => b.Start == item.Start && b.End == item.End && string.Equals(b.Title, item.Title, StringComparison.Ordinal)))
            return (ImageMessages.AlreadyInCalendar(), null);
        var origin = kind switch
        {
            "image" => PromptLanguage.L("来自图片", "From a picture"),
            "typed" => PromptLanguage.L("来自对话", "From the chat"), // design 22, 5
            _ => PromptLanguage.L("来自粘贴的原文", "From pasted text"),
        };
        // design 26, R22: an address in the summary's 原文 line shows as [链接 host]; the stored picture text and paste are not changed
        var stamp = AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code);   // design 25, R11 (C11): "12月17日 00:23"
        var summary = $"{origin}（{stamp}）\n" + PromptLanguage.L("原文：", "Text: ")
                      + MeetingLinks.MaskForDisplay(item.SourceLine, PromptLanguage.Code == "en" ? "en" : "zh")
                      + (note is null ? string.Empty : "\n" + note);   // 22a K5 (C03): the card's own line about the end
        var proposal = ((ApprovalGate)Gate).Propose(
            PromptLanguage.L($"{origin}的安排：{day0} {item.Start}-{item.End} {item.Title}", $"{origin}: {day0} {item.Start}-{item.End} {item.Title}"),
            summary, PlannerTools.TargetScheduleAdd, payload);
        await Sandbox.AppendThoughtAsync($"staged an item ({kind}) -> {proposal.Id}", ct).ConfigureAwait(false);
        return (StagedTruth.Sentence(item.Date, item.Start, item.End, item.Title, item.EndAssumed) + LinkSentence(item, kind), proposal.Id);
    }

    /// <summary>
    /// Design 26, section 4: the program's sentence after the staged one: the link attached (and, from a picture, check it), several
    /// links to pick from, or the class is online and the link is in the notice. "修改" / "Edit" is the To confirm button's name.
    /// </summary>
    public static string LinkSentence(ImageEventCandidate item, string kind)
    {
        if (MeetingLinks.HostOf(item.Link) is { Length: > 0 } host)
            return PromptLanguage.A($"已带上链接（{host}）。", $" The link ({host}) is attached.")
                   + (kind == "image" ? PromptLanguage.A("链接是从图片里认出来的，打开前核对一下。", " The link was read from a picture. Check it before you open it.") : string.Empty);
        if (item.LinkChoices.Count > 1)
            return PromptLanguage.A($"原文里有 {item.LinkChoices.Count} 个会议链接，没有带上；可以在「修改」里选。",
                $" The notice has {item.LinkChoices.Count} meeting links; none was attached. Pick one under \"Edit\".");
        if (item.Online is not null)
            return PromptLanguage.A("链接在原通知里，可以在「修改」里粘贴。", " The link is in the original notice. You can paste it under \"Edit\".");
        return string.Empty;
    }
}

/// <summary>#19: the closing sentence of a turn that staged something is the program's own.</summary>
public static class StagedTruth
{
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
        + @"|\bI(?:'ll| will| am going to) (?:add|put) your\b|\bI(?:'ll| will| am going to) schedule\b|\bI(?:'ll| will| am going to) (?:add|put)\b[^.!?\n]{0,30}\b(?:to|in|into|on) your schedule"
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
    /// Design 22a, S2: a promise of a reminder is the program's to make (its lead is fixed at 15 minutes), never a model's:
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
            $"Put under To confirm: {AnswerDates.When(date, start, end, false)} {title}. {(endAssumed ? "The end time is a guess. " : "")}It goes into the calendar only after you confirm it.");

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
            $"Put {items.Count} items under To confirm:\n{lines}\n{(guessed ? "Some end times are guesses. " : "")}They go into the calendar only after you confirm them.");
    }

    /// <summary>"Fri 18 Dec, 14:00–16:00 Group presentation", as the listing shows an item.</summary>
    internal static string Line(ImageEventCandidate c) =>
        $"{AnswerDates.When(c.Date, c.Start, c.End, false)} {c.Title}";

    /// <summary>
    /// The model's sentences that claim something was added, confirmed, changed or cancelled go (<see cref="StripForStaged"/>);
    /// the program's sentence for each staged item is added.
    /// </summary>
    public static string Rewrite(string answer, IEnumerable<Proposal> staged)
    {
        var lines = staged.Select(Closing).ToList();
        return Append(StripForStaged(answer), string.Join("\n", lines));
    }

    /// <summary>
    /// 22a S6-2 on a turn that staged a card (coordinator 12-17 08:55): the model's word that it added, confirmed or will remind
    /// goes (<see cref="Strip(string)"/>), and so does its word that it changed or cancelled something, as on a turn where nothing
    /// happened (the ledger's Settle, the same ChangedClaim). Quoted words, a quoted line and a change the school or a teacher
    /// made stay.
    /// </summary>
    public static string StripForStaged(string answer) => Strip(Strip(answer), ClaimsChange);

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
    private static string Closing(Proposal p)
    {
        var target = p.Changes.Count > 0 ? p.Changes[0].Target : string.Empty;
        var line = target == BuiltinTools.TargetTasksComplete ? CompleteLine(p)
            : p.Changes.Count == 0 ? p.Title : ChangeRenderer.DescribeInAnswer(p.Changes[0]).Line;
        var (zh, en) = target switch
        {
            PlannerTools.TargetScheduleAdd or PlannerTools.TargetScheduleUpdate or PortalProposals.TargetAdd or PortalProposals.TargetRetime
                => ("确认后才会写进日历。", "It goes into the calendar only after you confirm it."),
            BuiltinTools.TargetTasksAdd or BuiltinTools.TargetTasksUpdate or PlannerTools.TargetPlanAdd
                => ("确认后才会加进任务。", "It is added to your tasks only after you confirm it."),
            BuiltinTools.TargetTasksComplete => ("确认后才会标成完成。", "It is marked done only after you confirm it."),
            BuiltinTools.TargetKbIndex => ("确认后才会收进知识库。", "It goes into the knowledge base only after you confirm it."),
            _ => ("确认后才会生效。", "It takes effect only after you confirm it."),
        };
        return PromptLanguage.A($"已放进待确认：{line.TrimEnd('。', '.')}。{zh}", $"Put under To confirm: {line.TrimEnd('。', '.')}. {en}");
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
        return PromptLanguage.A($"完成任务 #{id}：{task}", $"Complete task #{id}: {task}");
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
