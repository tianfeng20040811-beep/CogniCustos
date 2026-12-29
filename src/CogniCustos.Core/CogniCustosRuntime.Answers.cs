using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// What the program asked is answered to the program (real window and the built-in 1.5B on the last package, 12-24: F6, F8, F03, F11). It asked 「是哪一天？」 and
/// 「明天」 went to the model, which made up a sentence. A day, an hour, yes or no and which one are read here, and no model is asked. Anything else in the
/// sentence goes on as before.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The turn the buttons of the last answer were shown in: a "是" is the answer to them only in the next one.</summary>
    private int _actionsTurn;

    /// <summary>The last change made or asked about, for "不是这个，我说的是小组会" and "周五那个" right after it.</summary>
    /// <param name="Said">The sentence that asked for it.</param>
    /// <param name="With">What was answered to "when should it move to".</param>
    /// <param name="Card">The change card made for it, or the card changed.</param>
    private sealed record LastChange(string Said, string Thing, ChangeTarget? Target, int Turn, string? With = null, string? Card = null);

    private LastChange? _lastChange;

    private const RegexOptions AnswerForm = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex YesAlone = new(
        @"^\W*(?:(?:对|是|嗯|好|行|可以|要|没错|当然)的?|(?:那|就|还是|仍|仍然|照样)*(?:加|改|记|放)(?:上|下|进去|下来)?|yes|yeah|yep|yup|sure|right|correct|ok(?:ay)?|(?:yes,?\s*)?(?:please|do\s+it|add\s+it|put\s+it\s+(?:in|down)|note\s+it(?:\s+down)?|go\s+ahead)(?:\s+anyway)?|ya|betul)(?:[，,\s]*(?:对|是|好|加|改|吧|呀|啊|的|呢|please))*\W*$", AnswerForm);

    private static readonly Regex NoAlone = new(
        @"^\W*(?:(?:那|就|还是|先)*(?:不是|不对|不|不要|不用|不加|别加|不改|别改|算了)|no|nope|nah|(?:no,?\s*)?(?:don['’]?t|do\s+not)(?:\s+(?:add|change)(?:\s+(?:it|that))?)?|tidak|tak)(?:了|吧|啦|的)*\W*$", AnswerForm);

    private static readonly Regex WholeDayAlone = new(@"^\W*(?:那|就|先|按|算|记成|是)*(?:全天|一整天|整天)(?:吧|的|啊)*\W*$|^\W*(?:it['’]?s\s+)?all\s+day(?:\s+please)?\W*$", AnswerForm);

    /// <summary>A button of the last answer said in other words: "是", "不用", "全天", "周五那个". Null when it is none of them.</summary>
    private ChatAction? Answered(string? message)
    {
        if (message is not { Length: > 0 and <= 60 } said || said.Contains('\n')) return null;
        var shown = _lastActions is { Count: > 0 } && _actionsTurn == _turnNo - 1 ? _lastActions : null;
        // 「周三有空吗」 was answered in between, and now 「周一那个」 (12-25)
        var later = shown?.Any(a => a.Id.Contains(":c1:pick:", StringComparison.Ordinal)) != true && _whichActions is var (kept, at) && _turnNo - at is 2 or 3 && _changeAsk is { Past: false, Options.Count: 0 } still && CurrentFrame?.Id == still.FrameId ? kept : null;
        shown = later ?? shown;
        if (shown is null) return null;
        ChatAction? By(string what) => shown.FirstOrDefault(a => a.Id.IndexOf(':') is > 0 and var at && a.Id[(at + 1)..] == what);
        // "what you said, or what the picture says?" (12-29)
        if (later is null && shown.Any(a => a.Id == SaidDay) && DaySaid(said) is { } day) return shown.First(a => a.Id == day);
        var one = By("c1:pick:0") is { } only && By("c1:pick:1") is null ? only : null;
        // a card is confirmed by its button alone: "好" under it is not here
        if (YesAlone.IsMatch(said)) return later is not null ? null : By("past:yes") ?? By("py:yes") ?? By("c1:past") ?? one ?? (By("c1:pick:0") is null ? By("c1:new") : null);   // "it is nowhere. Add it as a new entry?"
        if (NoAlone.IsMatch(said)) return later is not null ? null : By("past:later") ?? By("c1:keep") ?? By("no");
        if (WholeDayAlone.IsMatch(said)) return By("allday");
        if (_changeAsk is not { Past: false, Options.Count: 0 } ask || CurrentFrame?.Id != ask.FrameId) return null;
        if (ask.Newest && JustPut.IsMatch(said)) return By("c1:pick:0");
        var all = ask.Targets.Select((t, i) => (Target: t, At: i)).ToList();
        if (Points(said, ask.Targets.Select(t => t.Title).Append(ask.Thing)) is { } which)
            return all.Where(x => which.Fits(x.Target, x.At, all.Count)).ToList() is [var it] ? By("c1:pick:" + it.At) : null;
        // "图书馆那个": a word that only one of the names has
        return NamedOne.Match(said) is { Success: true } m && m.Groups["n"].Value.Trim() is { Length: >= 2 } word && all.Where(x => (x.Target.Title + " " + x.Target.Block?.Place).Contains(word, StringComparison.OrdinalIgnoreCase)).ToList() is [var named]
            ? By("c1:pick:" + named.At) : null;
    }

    private static readonly Regex JustPut = new(@"^\W*(?:是|要|改|我说的是)*\s*(?:我)?刚(?:刚|才)?(?:加|放|记|说|建|写)的?(?:那|这)?[个条场节次件]?\W*$|^\W*(?:the\s+)?(?:one\s+)?(?:i\s+)?just\s+(?:added|made|put\s+in)(?:\s+one)?\W*$", AnswerForm);
    private static readonly Regex NamedOne = new(@"^\W*(?:是|要改的?是?|改|我说的是)?\s*(?:在)?(?<n>[^，。,.!?！？]{2,20}?)的?(?:那|这)[个条场节次件]\W*$|^\W*(?:the\s+)?one\s+(?:in|at|for|of)\s+(?:the\s+|my\s+)?(?<n>[^,.!?]{2,30}?)\W*$"
        + @"|^\W*(?:(?:i\s+mean[t]?|it['’]?s|that['’]?s|change|move)\s+)?(?:the|my)\s+(?<n>[^,.!?]{2,30}?)\s+one\W*$|^\W*(?<n>[A-Za-z]{2,4}\s?\d{3}[A-Za-z]?)\W*$", AnswerForm);   // "the ABC221 one", "ABC221"

    /// <summary>What a sentence that only points says of the thing: its day, its hour, its half of the day, or its place in the list.</summary>
    private sealed record PointsTo(HashSet<DateTime> Days, string? Start, bool Unclear, string? Half, int? Nth)
    {
        public bool Fits(ChangeTarget t, int at, int count) =>
            (Days.Count == 0 || Days.Contains(t.Date.Date)) && (Nth is not { } n || (n < 0 ? count + n : n) == at)
            && (Start is null || t.Start == Start || Unclear && t.Start.Length > 0 && Clock(t.Start) is var c && Clock(Start) is var s && c.Minutes == s.Minutes && c.Hours % 12 == s.Hours % 12)
            && (Half is null || t.Start.Length > 0 && Clock(t.Start).Hours < 12 == Half is "凌晨" or "早上" or "早晨" or "上午" && t.Start.Length > 0);
    }

    /// <summary>"周五那个", "第二个", "下午三点的", "the one on Friday", "the second one": nothing else is said but the names given. Null for any other sentence.</summary>
    private PointsTo? Points(string said, IEnumerable<string> names)
    {
        var plain = IntentFrame.WithMonth(said, FrameClock().Date);
        if (ChangeAsked.IsMatch(plain) || AsksByForm(plain) || NotWord.IsMatch(plain)) return null;
        var (nth, rest) = ((int?)null, plain);
        if (NthOne.Match(plain) is { Success: true } m)
        {
            nth = NthOf(m);
            rest = plain.Remove(m.Index, m.Length);
        }

        var days = ImageEvents.DatesIn(rest, FrameClock().Date).Select(d => d.Date.Date).ToHashSet();
        var (time, bare, half) = (ImageEvents.TimeOf(rest), BareHourIn(rest), IntentFrame.HalfAlone(rest, null));
        var start = time?.Start ?? (bare is null ? null : IntentFrame.WithPeriod(bare, false, !bare.Any(SearchTerms.IsCjk))?.Start);
        if (nth is null && days.Count != 1 && start is null && half is null) return null;
        foreach (var name in names.Where(n => n.Length > 1).OrderByDescending(n => n.Length)) rest = rest.Replace(name, " ", StringComparison.OrdinalIgnoreCase);
        return PointWord.Replace(ContentOf(rest), string.Empty).Length > 0 ? null : new PointsTo(days, start, time is null || time.Value.AmPmUnclear, half, nth);
    }

    /// <summary>From nought; the last one is -1.</summary>
    private static int NthOf(Match m) => m.Groups["last"].Success ? -1 : "一二三四五六".IndexOf(m.Groups["zh"].Value, StringComparison.Ordinal) is >= 0 and var z && m.Groups["zh"].Success ? z
        : m.Groups["d"].Success ? int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture) - 1 : Array.IndexOf(["first", "second", "third", "fourth", "fifth", "sixth"], m.Groups["en"].Value.ToLowerInvariant());

    private static readonly Regex NotWord = new(@"不|别|没|\b(?:no|not|neither|none|never|don['’]?t)\b", AnswerForm);
    private static readonly Regex NthOne = new(@"第\s*(?:(?<zh>[一二三四五六])|(?<d>[1-6]))\s*[个条场节次件]|(?<last>最后)\s*(?:一)?[个条场节次件]|\b(?:the\s+)?(?:(?<en>first|second|third|fourth|fifth|sixth)|(?<last>last))(?:\s+one)?\b", AnswerForm);
    private static readonly Regex PointWord = new(@"我|说|指|要|改|是|的|那|这|一|[个条场节次件]|早上|上午|中午|下午|傍晚|晚上|凌晨|the|one|on|at|in|of|for|i|mean|meant|morning|afternoon|evening|night|noon", AnswerForm);

    /// <summary>
    /// F11: the frame waits for a day or an hour (or a card of it waits under To confirm) and the sentence says one and nothing else: the words the program reads it
    /// from. Null when there is more in it, when it says no to something, or when it asks.
    /// </summary>
    private string? OnlyValue(OpenFrame? open, string message)
    {
        if (open is null || message.Trim() is not { Length: > 0 and <= 40 } said || said.Contains('\n') || AsksByForm(said) || NotWord.IsMatch(said)) return null;
        var today = FrameClock().Date;
        var forDay = open.Waiting is "date" or "due" or "mismatch" or "passed" or "past";
        var forHour = open.Waiting is "time" or "ampm";
        var staged = open is { IsTask: false, Waiting: "none" } && PendingStaged(open).Count > 0;
        if (!forDay && !forHour && !staged && open.Waiting != "conflict") return null;
        // "31" to which day, "7" to what time
        if (forDay && DigitsAlone.Match(said) is { Success: true } day && int.Parse(day.Value, CultureInfo.InvariantCulture) is >= 1 and <= 31) said = InEnglish(open, said) ? day.Value + "th" : day.Value + "号";
        else if (forHour && HourAlone.Match(said) is { Success: true } hour && int.Parse(hour.Groups["h"].Value, CultureInfo.InvariantCulture) is >= 0 and <= 23 && !said.Contains("clock", StringComparison.OrdinalIgnoreCase))
            said = hour.Groups["m"].Success ? $"{hour.Groups["h"].Value}:{hour.Groups["m"].Value}" : InEnglish(open, said) ? "at " + hour.Groups["h"].Value : hour.Groups["h"].Value + "点";
        // an ordinal gets its month; "5号" keeps its words where a day gone this month is asked about (T30), and changes a card as any change does
        if (staged || !said.Any(SearchTerms.IsCjk)) said = IntentFrame.WithMonth(said, today);
        var read = IntentFrame.WithMonth(said, today);
        if (ImageEvents.DatesIn(read, today).Count > 1 || IntentFrame.AllTimes(read).Count > 1 || !OnlyWhen(HalfWords.Replace(read, " "))) return null;
        return SaysWhen(said) || BareHourIn(said) is not null || staged && ShiftSaid(said) is not null || !staged && IntentFrame.HalfAlone(said, null) is not null ? said : null;
    }

    /// <summary>
    /// F17: a card was put down just now, or its day or hour is being asked, and the sentence says only another one the way a student does: "make it 11 instead",
    /// "actually 2pm", "不对，是11点", "改成11点可以吗", "晚一个小时吧". Given back as the plain change ("change it to 11", "改成11点"), or as the plain answer to the
    /// question. The sentence itself when there is anything more in it.
    /// </summary>
    private string PlainChange(string message)
    {
        var open = CurrentFrame;
        var card = _changeWhen is not null || open is { StagedIds.Count: > 0, Waiting: "none" };
        if (!card && open?.Waiting is not ("date" or "due" or "time" or "ampm") || message.Trim() is not { Length: > 0 and <= 60 } said || said.Contains('\n') || LeadRequest.IsMatch(said)) return message;
        var core = SorryFirst.Replace(said, string.Empty);
        var can = CanYou.Match(core);
        core = CanYou.Replace(core, string.Empty);
        var tail = FineLast.Match(core);
        core = FineLast.Replace(core, string.Empty);
        if (can.Success) core = AskMark.Replace(core, string.Empty);
        var made = MadeIt.Match(core);
        if (made.Success) core = made.Groups["v"].Value;
        if (made.Success && Regex.IsMatch(core.Trim(), "^一点钟?$") && Regex.IsMatch(message, "[改换挪调推](?:成|到|为|至|在)\\s*一点")) core = "1点";   // 「改成一点」 is an hour, 「改一点」 is not
        core = core.Trim(' ', '，', ',', '。', '.', '！', '!');
        // 「周日上午十点去图书馆」 with the card of a dinner waiting is another thing to do (the place was taken for the dinner's)
        if (!made.Success && open is { StagedIds.Count: > 0 } && Regex.IsMatch(core, "去(?!年|掉)") && SaysDay(core) && SaysWhen(core)) return message;
        core = Regex.Replace(Regex.Replace(core, @"^晚(?=[\d一两二三半])", "推迟"), @"^早(?=[\d一两二三半])", "提前");
        if (core.Length == 0 || NotWord.IsMatch(core) || AsksByForm(core)) return message;
        // said plainly already, but for "half an hour earlier", which has no word of a change in it
        // and "11" where the program has asked when
        if (core == said && (ShiftSaid(core) is null || core.Any(SearchTerms.IsCjk)) && !(_changeWhen is { Half: null, Target.Task: null } && DigitsAlone.IsMatch(core))) return message;
        var zh = core.Any(SearchTerms.IsCjk) || open?.Language != "en" && !said.Any(char.IsAsciiLetter);
        if (HourAlone.Match(core) is { Success: true } hour && !core.Contains("clock", StringComparison.OrdinalIgnoreCase))
        {
            var h = int.Parse(hour.Groups["h"].Value, CultureInfo.InvariantCulture);
            if (h > 31 || hour.Groups["m"].Success && h > 23) return message;
            if (hour.Groups["m"].Success) core = $"{h}:{hour.Groups["m"].Value}";
            else if (h > 23 || open?.Waiting is "date" or "due") core = zh ? h + "号" : "the " + h + (h % 10 == 1 && h != 11 ? "st" : h % 10 == 2 && h != 12 ? "nd" : h % 10 == 3 && h != 13 ? "rd" : "th");
            else core = zh ? h + "点" : card ? h + ":00" : "at " + h;
        }

        var today = FrameClock().Date;
        var read = IntentFrame.WithMonth(core, today);
        var shift = ShiftSaid(core) is not null;
        if (!OnlyWhen(HalfWords.Replace(read, " ")) || ImageEvents.DatesIn(read, today).Count > 1 || IntentFrame.AllTimes(read).Count > 1
            || !shift && !SaysWhen(read) && BareHourIn(core) is null && IntentFrame.HalfAlone(core, null) is null) return message;
        if (!card) return core;
        if (shift) return zh ? core : "move it " + core;
        return zh ? "改成" + core : "change it to " + Regex.Replace(core, @"^(?:at|to|on)\s+", string.Empty, RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// F17: the card just put down waits, and the sentence only says how far to move it ("half an hour earlier"); or it was confirmed, and the sentence only says
    /// another day or hour ("改成11点"): a change of the entry it has become. No model is asked.
    /// </summary>
    private async Task<ChatReply?> ChangeCardAsync(string message, CancellationToken ct)
    {
        if (CurrentFrame is not { IsTask: false, StagedIds.Count: > 0, Waiting: "none", Title.Length: > 0, Date: { } on } open || message.Length > 60 || message.Contains('\n')
            || !ChangeAsked.IsMatch(message) || AsksByForm(message) || NotWord.IsMatch(message) || LeadRequest.IsMatch(message)) return null;
        var read = IntentFrame.WithMonth(message, FrameClock().Date);
        if (!OnlyWhen(HalfWords.Replace(read, " ")) || !SaysWhen(read) && BareHourIn(message) is null && ShiftSaid(message) is null) return null;
        // "push the group meeting back by half an hour" right after the card of a lunch: the words of the shift go out as a whole, with the name in them (12-25)
        if (ChangeForOther(message, StagedTitles(open))) return null;
        if (PendingStaged(open) is { Count: > 0 } cards)
        {
            if (cards.Count > 1 || ShiftSaid(message) is null || SaysWhen(read)) return null;
            (open.LastUsed, open.Idle) = (FrameClock(), 0);
            return ReviseCard(cards[0].Id, new PendingRevision(message, null, null, null, null, false, null));
        }

        return open.StagedIds.Any(id => Gate.Get(id)?.Status == ProposalStatus.Approved)
            ? await ChangeMissingAsync(message, open, ct, open.Title, (AnswerDates.Day(on, FrameClock().Date), on), again: true).ConfigureAwait(false) : null;
    }

    private static readonly Regex SorryFirst = new(
        @"^\W*(?:(?:不对|不是|错了|弄错了|搞错了|我?说错了|等等|等一下|哎呀?|哦|啊|呃|抱歉|对不起|不好意思|其实|要不然?|那就?|还是|算了|不(?=[，,。！!\s]))[，,。.！!\s]*)+(?:(?:应该)?是(?!不))?\s*"
        + @"|^\W*(?:(?:actually|sorry|oops|wait|oh|hm+|well|no|nope|not\s+that|my\s+bad|ah|ok(?:ay)?|on\s+second\s+thoughts?|maybe|i\s+mean(?:t)?|it['’]?s|it\s+should\s+be|should\s+be)\b[\s,.!]*)+", AnswerForm);
    private static readonly Regex CanYou = new(@"^(?:能不能|可不可以|可以|能|麻烦你?|请|帮我|我想|想)+\s*|^(?:please\s+)?(?:can|could|would)\s+(?:you|we|it|i)\s+(?:please\s+)?(?:be\s+)?|^please\s+|^(?:i['’]?d\s+(?:like|rather|prefer)|i\s+want|i\s+prefer)\s+(?:it\s+)?(?:to\s+)?", AnswerForm);
    private static readonly Regex FineLast = new(@"(?:\s*[，,]?\s*(?:可以吗|行吗|好吗|可以不|行不行|好不好|可不可以|吧|好了|谢谢|呢|哦|啊|\b(?:instead|then|please|thanks|thank\s+you|if\s+possible|ok(?:ay)?|if\s+that['’]?s\s+ok(?:ay)?)\b))+\s*[?？!！。.\s]*$", AnswerForm);
    private static readonly Regex AskMark = new(@"\s*(?:吗|么)?\s*[?？]+\s*$|\s*(?:吗|么)\s*$", AnswerForm);
    private static readonly Regex MadeIt = new(
        @"^(?:(?:make|change|move|set|push|put|switch|do|have)\s+(?:it|that|this)(?:\s+(?:to|at))?|(?:(?:go|switch)|(?:change|move|put)(?:\s+(?:it|that|this))?)\s+back\s+to|(?:how|what)\s+about|(?:let['’]?s\s+)?(?:do|say|try|go\s+with|make\s+it)|rather)\s+(?<v>\S.*)$"
        + @"|^(?:把|将)?(?:它|这个|这条|那个|刚才那个)?的?(?:时间|日期|钟点)?\s*(?:改|换|挪|调|推(?!迟|后))(?:成|到|为|至|在|去)?\s*(?<v>\S.*)$", AnswerForm);

    private static readonly Regex SpeaksOfReminder = new(@"提醒|通知|闹钟|叫我|叫醒|忘|\b(?:remind\w*|notif\w*|alert\w*|alarm|forget|ping)\b|\bingat", AnswerForm);

    /// <summary>"时间改一下", "晚一点", "change the time" with a card just put down: another time is wanted and none is said.</summary>
    private bool WantsOtherTime(string message) => CurrentFrame is { IsTask: false, StagedIds.Count: > 0, Waiting: "none", Title.Length: > 0 } && SaysOtherTime(message);

    private static bool SaysOtherTime(string message)
    {
        if (message.Trim() is not { Length: > 0 and <= 50 } said) return false;
        var core = CanYou.Replace(SorryFirst.Replace(said, string.Empty), string.Empty);
        return OtherTime.IsMatch(AskMark.Replace(FineLast.Replace(core, string.Empty), string.Empty).Trim(' ', '，', ',', '。', '.', '！', '!', '?', '？'));
    }

    private static readonly Regex OtherTime = new(
        @"^(?:把|将)?(?:它|这个|这条|那个|刚才那个|刚才那条)?的?(?:时间|日期|钟点|日子)?(?:要|想|得|再)?(?:改|换|调|挪)(?:一?改|一?换|一?下|个|整|成别的)*(?:时间|日期|钟点|日子)?$|^(?:再|想)?(?:早|晚)一点儿?$"
        + @"|^(?:change|move|reschedule|edit|adjust|switch)\s+(?:it|that|this|(?:the|its)\s+(?:time|date|day|hour))(?:\s+to\s+(?:another|a\s+different)\s+(?:time|day|date))?$|^(?:(?:make|move)\s+it\s+(?:a\s+(?:bit|little)\s+)?|a\s+(?:bit|little)\s+)(?:later|earlier)$|^(?:another|a\s+different)\s+(?:time|day)$", AnswerForm);

    /// <summary>T53 for the card that waits, or for the entry it has become: the next sentence says the day or the hour.</summary>
    private async Task<ChatReply?> AskWhenOfCardAsync(CancellationToken ct)
    {
        if (CurrentFrame is not { } open) return null;
        if (PendingStaged(open) is [var alone] && alone.Proposal is { Target: not BuiltinTools.TargetTasksAdd } && open.Date is { } day)
        {
            FromCard(open, alone.Proposal.Payload);
            var target = new ChangeTarget(alone.Id, open.Title, open.Date ?? day, open.AllDay ? string.Empty : open.Start ?? string.Empty, open.AllDay ? string.Empty : open.End ?? string.Empty);
            _changeWhen = new ChangeWhen(target, FrameClock());
            return FrameReply(FrameMessages.T53(open.Title, WhenShown(target)));
        }

        if (PendingStaged(open).Count > 0 || open.Date is not { } on) return null;
        return await ChangeMissingAsync(PromptLanguage.Code != "en" ? "改一下时间" : "change the time", open, ct, open.Title, (AnswerDates.Day(on, FrameClock().Date), on), again: true).ConfigureAwait(false);
    }

    /// <summary>F16: "周末", "这周末", "next weekend" with no other day in the sentence: its two days, or what is left of them today. Null when there is none.</summary>
    private static List<(string Text, DateTime Date)>? WeekendDays(string message, DateTime today)
    {
        if (WeekendSaid.Match(message) is not { Success: true } m) return null;
        var saturday = today.AddDays(5 - ((int)today.DayOfWeek + 6) % 7 + (m.Groups["next"].Success ? 7 : 0));
        if (saturday < today) return null;   // said on a Sunday: this one or the next, so the day is asked
        return [(AnswerDates.Day(saturday, today), saturday), (AnswerDates.Day(saturday.AddDays(1), today), saturday.AddDays(1))];
    }

    private static readonly Regex WeekendSaid = new(@"(?<!每个?|上个?|平时)(?<next>(?<!一)下个?)?周末(?!前|之前|以前|作业|特辑)|\b(?<next>next\s+)?(?<!(?:every|last|by\s+the|before\s+the)\s+)weekend\b", AnswerForm);
    private static readonly Regex WeekendLead = new(@"^(?:这个?|本|下个?)?周末(?:这?两天)?(?:都)?(?=去|要|和|跟|在|到|回)|^(?:这?两天|每天)?都(?:得|要)?(?=去|和|跟|在|到|回|来|上|做|打)|^两天(?=去|要|和|跟|在|到|回)|\s+(?:on\s+)?(?:both\s+days|each\s+day)?\s*(?:(?:this|next|the|on\s+the)\s+weekend)$|\s+(?:on\s+)?both(?:\s+days)?$", AnswerForm);
    private static readonly Regex EachOfThem = new(@"(?:天|末|[一二三四五六日])\s*(?:这?[两三四五]天)?\s*(?:(?:上午|下午|晚上|早上|中午)?\s*(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:点(?:半|钟|\d{1,2}分?)?|:\d\d)\s*)?(?:都|各|每天)(?!有(?:空|时间|没有|人|事|什么|啥|点|的|$)|没|不)|\bboth\b|\beach\s+(?:day|of)\b|\b(?:all|on)\s+(?:three|four|five)\s+days\b", AnswerForm);

    private static readonly Regex HalfWords = new($@"{SpokenTimes.Period}|\b(?:in\s+the\s+)?(?:morning|afternoon|evening|night|noon|midday)\b", AnswerForm);
    private static readonly Regex DigitsAlone = new(@"^\d{1,2}$", RegexOptions.CultureInvariant);

    /// <summary>"算了", "不用了", "no" to a question of the program's: nothing is to be added or changed.</summary>
    private static bool SaysNo(OpenFrame? open, string message) =>
        open is { Waiting: not "none" } && message.Length <= 40 && (RefusesOnly(message) || open.Waiting == "which" && NoAlone.IsMatch(message) || NotThisButRest.IsMatch(message)
            || CancelAlone.IsMatch(message) || (open.Queued || OqTheRest.IsMatch(message)) && Declines(message));   // 「剩下的都不要了」, "skip the rest" while the hour of one of several is asked

    /// <summary>「取消」, "cancel" and nothing more: the question that is open is dropped.</summary>
    private static readonly Regex CancelAlone = new(@"^\W*(?:取消|作罢|撤销|不弄了|不搞了)(?:了|吧|算了)*\W*$|^\W*(?:please\s+)?(?:cancel|stop|abort|drop\s+it|scrap\s+(?:it|that))(?:\s+(?:it|that|this|please))?\W*$", AnswerForm);

    /// <summary>Case Q07 on real models (12-24): "这个不加，后面的都加" while the hour of the first is asked was read as an entry of its own.</summary>
    private static readonly Regex NotThisButRest = new(
        @"^\W*(?:这|那|第一)[个条件场节](?:就|先)?(?:不加|不要|不记|跳过|算)了?[，,。；;\s]*(?:只)?(?:后面|其他|其它|其余|剩下|别)的?(?:\s*[一二两三\d]\s*[个条件])?(?:都|全|全部|就|照样|还是)*(?:加|要|记|放)(?:上|进去|了|吧)*\W*$"
        + @"|^\W*(?:not\s+(?:this|that|the\s+first)(?:\s+one)?|skip\s+(?:this|that|the\s+first)(?:\s+one)?)\W+(?:but\s+|just\s+)?add\s+(?:all\s+)?(?:the\s+)?(?:rest|others?)(?:\s+please)?\W*$", AnswerForm);

    /// <summary>F03: "记得提醒我", "remind me" with a card waiting or just confirmed says nothing new: the answer says when it reminds (R17).</summary>
    private static bool OnlyRemind(OpenFrame? open, string message) =>
        open is { IsTask: false, Waiting: "none", StagedIds.Count: > 0 } && message.Length <= 40 && (RemindAlone.IsMatch(message) || ConfirmAlone.IsMatch(message));

    /// <summary>Case M08 on real models (12-24): "确认" with a card waiting was answered with a page of the guide. It is the card's own button that writes, and the answer says so.</summary>
    private static readonly Regex ConfirmAlone = new(
        @"^\W*(?:好的?|嗯+|行|对的?|可以|是的?|那就?|我|请|帮我|没问题|[，,\s])*(?:确认|确定)(?:一下|吧|了|啦|写进日历|加进日历|无误|[，,\s])*\W*$"
        + @"|^\W*(?:(?:yes|yep|yeah|ok(?:ay)?|sure|please|i|right)[\s,]+)*confirm(?:ed)?(?:\s+(?:it|that|this|please))*\W*$", AnswerForm);

    /// <summary>"yes", 「好的」 and nothing else (12-24, real models): read only while a card waits.</summary>
    private static readonly Regex AgreesOnly = new(
        @"^\W*(?:好的|好[啊呀吧嘞哒]?|行[啊吧]?|可以[的啊]?|是的?|对[的啊]?|没问题|没错|嗯+|就这样吧?|就这么[办定]吧?|[，,。！!\s])+\W*$"
        + @"|^\W*(?:(?:yes|yep|yeah|yup|ok(?:ay)?|sure|right|correct|perfect|great|fine|sounds?\s+good|looks?\s+good|go\s+ahead|do\s+it|that(?:['’]?s|\s+is)\s+(?:right|correct|fine)|please(?:\s+do)?)\W*)+$", AnswerForm);

    private static readonly Regex RemindAlone = new(
        @"^\W*(?:请|麻烦|记得|别忘了?|到时候?|那|要|也|都|帮我|帮忙|你|可以|能|会|再|好的?|[，,\s])*(?:提醒|叫|通知)(?:我|一下|下|一声|\s)+(?:哦|啊|吧|了|呀|喔|哈|吗|么|就行|就好|谢谢|[，,\s])*\W*$"
        + @"|^\W*(?:(?:and|also|oh|ok(?:ay)?|please|then|you|will|can|could|don['’]?t\s+forget\s+to|remember\s+to|make\s+sure\s+(?:to|you))[\s,]+)*remind\s+me(?:\s+(?:please|then|too|about\s+(?:it|that)|of\s+(?:it|that)|before\s+(?:it|that)(?:\s+starts)?|when\s+it['’]?s\s+time|thanks))*\W*$", AnswerForm);

    /// <summary>
    /// F6, F8: right after a change, "不是这个，我说的是小组会", "周五那个", "no, I meant the group meeting": the same change for the other thing, with the day and the
    /// hour said before; what had been changed goes back. Null when there was no change just now or the sentence says something else.
    /// </summary>
    private async Task<ChatReply?> OtherThingAsync(string message, CancellationToken ct)
    {
        if (_lastChange is not { } last || last.Turn != _turnNo - 1 || message.Length > 80 || message.Contains('\n')) return null;
        var today = FrameClock().Date;
        var said = IntentFrame.WithMonth(message, today);
        // T41 answered with a day none of them has, or two of them have: it is asked again, of those two
        if (_changeAsk is { Past: false, Options.Count: 0, Targets.Count: > 1 } ask && ask.Turn == _turnNo - 1 && CurrentFrame is { } f && f.Id == ask.FrameId
            && Points(said, ask.Targets.Select(t => t.Title).Append(ask.Thing)) is { } fits && ask.Targets.Where((t, i) => fits.Fits(t, i, ask.Targets.Count)).ToList() is var left && (left.Count > 1 || !OfThem.IsMatch(said)))
        {
            if (left.Count > 1) ask = ask with { Targets = left };
            _changeAsk = ask with { Turn = _turnNo };
            _lastChange = last with { Turn = _turnNo };
            return FrameReply(FrameMessages.T41(ask.Targets.Count, ask.Thing), ask.Targets.Select((t, i) => new ChatAction(FrameMessages.CardLabel(t.Title, WhenShown(t)), Act(f, "c1:pick:" + i))).Append(new ChatAction(FrameMessages.AddAsNew(), Act(f, "c1:new"))).ToList());
        }

        var meant = Meant.Match(said);
        var words = meant.Success ? meant.Groups["t"].Value : said;
        var points = Points(words, [last.Thing, last.Target?.Title ?? string.Empty]);
        // "我说的是周日" with no 那个 is the day it goes to (WhenMeant)
        if (points is null ? !meant.Success : points.Nth is not null || !OfThem.IsMatch(words)) return null;
        var on = ImageEvents.DatesIn(words, today) is [var day] ? day : default;
        var thing = points is not null ? last.Thing : Regex.Replace(MeantTail.Replace(IntentFrame.WithoutDatesAndTimes(words), string.Empty), @"^\s*(?:的|the\b|my\b|our\b)\s*", string.Empty, RegexOptions.IgnoreCase).Trim(' ', '，', ',', '。', '.', '！', '!');
        if (thing.Length is < 2 or > 40 || points is null && OnlyWhen(HalfWords.Replace(words, " "))) return null;   // "我说的是周六" is the day it goes to
        // the very one that was changed
        if (last.Target is { } was && points is not null && points.Fits(was, 0, 1))
            return FrameReply(FrameMessages.ThatOne(was.Title, WhenShown(was)));
        // 「不是看牙，我说的是跟组员碰头那个」 (12-25), and it is the one that was changed: said, and nothing goes back
        if (last.Target is { } its && points is null && on.Text is null && NamedIn(meant.Groups["not"].Value, its.Title, strict: false) == 0)
        {
            var scores = (await AheadAsync(ct).ConfigureAwait(false)).Select(a => (a.Title, Score: NamedIn(thing, a.Title, strict: false))).Where(a => a.Score > 0).OrderByDescending(a => a.Score).ToList();
            if (scores.Count > 0 && scores.Where(a => a.Score == scores[0].Score).All(a => BareName(a.Title) == BareName(its.Title)))
            {
                _lastChange = last with { Turn = _turnNo };
                return FrameReply(FrameMessages.ThatOne(its.Title, await StandsNowAsync(BareName(its.Title), null, _turnNo, ct).ConfigureAwait(false) is { Start: { } from } now
                    ? DayText(now.Day, !message.Any(SearchTerms.IsCjk)) + $" {from:HH\\:mm}" + (now.End is { } to ? $"–{to:HH\\:mm}" : string.Empty) : WhenShown(its)));
            }
        }

        var back = TakeBack(last);
        _changeWhen = null;
        if (await ChangeMissingAsync(last.Said, CurrentFrame, ct, thing, on, again: true).ConfigureAwait(false) is not { } reply) return null;
        if (last.With is { } with && _changeWhen is { } when)
        {
            _changeWhen = null;
            reply = await ChangeWhenAsync(when, with, ct).ConfigureAwait(false) ?? reply;
        }

        // first what is as before again, then what was changed instead (or the question which one)
        return back is null ? reply : reply with { Answer = back + "\n" + reply.Answer };
    }

    private static string BareName(string title) => PlannerTools.SplitPlace(title).Title.Trim();

    private static readonly Regex Meant = new(
        @"^\W*(?:(?:不是|不对|错了|弄错了|搞错了|不)[这那]?[个条场]?(?:了|啦)?[，,。！!\s]*|不是(?<not>[^，,。！!]{1,12})[，,。！!\s]+)?(?:我(?:说|指|讲|要改|想改)的?(?:是|的是)|是说|我是说)\s*(?<t>\S.*)$"
        + @"|^\W*(?:不是|不对|错了|弄错了|搞错了)[这那]?[个条场]?(?:了|啦)?[，,。！!\s]+(?:应该)?是\s*(?<t>\S.*)$"
        + @"|^\W*(?:no|nope|sorry|wrong\s+one|not\s+(?:this|that)(?:\s+one)?)[\s,.!]+(?<t>(?:the\s+)?(?:one\b.*|\S+\s+one))$"
        + @"|^\W*(?:no|nope|sorry|wrong\s+one|not\s+(?:this|that)(?:\s+one)?)\b[\s,.!]*(?:not\s+(?:this|that)(?:\s+one)?[\s,.]*)?(?:i\s+(?:mean|meant|was\s+talking\s+about)|it['’]?s)\s+(?<t>\S.*)$|^\W*(?:not\s+(?:the\s+|my\s+|our\s+)?(?<not>[^,.!]{2,25})[,.!\s]+i\s+(?:mean|meant)|i\s+meant)\s+(?<t>\S.*)$", AnswerForm);

    /// <summary>"不对，我说的是周六" after a change: the day (or the hour) it should go to, without the words around it.</summary>
    private static string WhenMeant(string message) => Meant.Match(message) is { Success: true } m && !OfThem.IsMatch(m.Groups["t"].Value) ? m.Groups["t"].Value : message;

    /// <summary>The words point to one of several: "周五那个", "28号的", "the one on Friday", "the Friday one".</summary>
    private static readonly Regex OfThem = new(@"[那这](?:一)?[个条节件场堂次]|的\W*$|\bone\b", AnswerForm);

    private static readonly Regex MeantTail = new(@"(?:那|这)[个条场节次件]\W*$|\bone\W*$", AnswerForm);

    /// <summary>The card made for the wrong thing is taken away, or one that was waiting gets its day and hours back; the words say so. Null when nothing was changed.</summary>
    private string? TakeBack(LastChange last)
    {
        // written at once (the user's rule of 12-24): the entry goes back to what it was
        if (last is { Card: { } written, Target: { } there } && _lastAtOnce?.Id == written && Gate.Get(written) is { Status: ProposalStatus.Approved, UndoneAt: null })
        {
            if (Gate.Undo(written) is not { Ok: true, Left: 0 }) return null;
            _lastAtOnce = null;
            return FrameMessages.PutBack(there.Title, WhenShown(there));
        }

        if (last is not { Card: { } id, Target: { } was } || Gate.Get(id) is not { Status: ProposalStatus.Pending } card) return null;
        if (was.ProposalId == id)
        {
            if (was.Date == DateTime.MinValue) return null;
            ReviseCard(id, new PendingRevision(last.Said, was.Date, null, was.Start.Length > 0 ? was.Start : null, was.End.Length > 0 ? was.End : null, false, null));
            return FrameMessages.PutBack(was.Title, WhenShown(was));
        }

        return card.Changes.Count == 1 && Gate.Reject(id).Ok ? FrameMessages.T54Back(was.Title, WhenShown(was)) : null;
    }
}
