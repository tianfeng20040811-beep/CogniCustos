using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-29: the program's own questions stay. The trained reader says what a sentence means; what its words leave open is found by the program: one day or the other, a date and a weekday that do not
/// match, an end without a start, two entries that fit the same words. A reading that settles such a thing by itself is a guess, and the student was to decide it (the calendar cases asked with both
/// built-in models: 「把讲座改到周五」 moved one of two lectures, 「明天或者后天下午两点开会」 became two cards).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const RegexOptions OqLoose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private const string OqDayEn = "(?:(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?|isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)";

    private const string OqMonthEn = "(?:jan|feb|mar|mac|apr|may|mei|jun|jul|aug|ogos|sep|oct|okt|nov|dec|dis)[a-z]*";

    private const string OqDayZh = "(?:这|本|下)?个?(?:周|星期|礼拜)[一二三四五六日天]";

    private const string OqDateZh = @"(?:(?<!\d)\d{4}[-/.]\d{1,2}[-/.]\d{1,2}(?!\d)|\d{1,2}\s*月\s*\d{1,2}\s*[日号]?|(?<!\d)\d{1,2}\s*[日号]|(?<![\d/])\d{1,2}/\d{1,2}(?![\d/]))";

    // a date with its weekday right beside it, 「12月25日周四」, "Thursday 25 December", "25/12 (Thu)": one day is meant, whatever is written
    private static readonly Regex OqOneDay = new($@"{OqDateZh}[\s，,（(]*{OqDayZh}|{OqDayZh}[\s，,（(]*{OqDateZh}"
            + $@"|\b{OqDayEn}\b[\s,(]*(?:the\s+)?\d{{1,2}}(?:st|nd|rd|th)?\s+(?:of\s+)?{OqMonthEn}\b|\b{OqDayEn}\b[\s,(]*{OqMonthEn}\.?\s+\d{{1,2}}\b|\b{OqDayEn}\b[\s,(]*\d{{1,2}}/\d{{1,2}}(?![\d/])"
            + $@"|\b{OqMonthEn}\.?\s+\d{{1,2}}(?:st|nd|rd|th)?[\s,(]*\b{OqDayEn}\b|\b\d{{1,2}}(?:st|nd|rd|th)?\s+(?:of\s+)?{OqMonthEn}[\s,(]*\b{OqDayEn}\b|(?<![\d/])\d{{1,2}}/\d{{1,2}}[\s,(]*\b{OqDayEn}\b", OqLoose),
        OqOr = new(@"或者?|还是|要么|\bor\b", OqLoose),
        OqUntil = new(@"[到至]|\b(?:until|till?|to|by|ends?)\b", OqLoose),
        // 「帮我加个日程」, "add meeting": an order to put something down, and nothing more. 「怎么加日程」, 「能加日程吗」 ask about the program
        OqBareAddZh = new(@"^\W*(?:(?:请|麻烦|能不能|可不可以|能|可以)?你?(?:帮我|给我|替我|帮忙)|我?(?:想要?|要|需要)|请|麻烦)?再?(?:添加|新增|新建|创建|安排|登记|加|建|记|排)(?:一?[个条项]|一下)?(?:新的?)?(?:日程安排|日程|行程|安排|事件|活动|任务|待办事项|待办)[吧呗呀啊]?\W*$", OqLoose),
        OqBareAddEn = new(@"^\W*(?:(?:please|pls|plz|(?:can|could|would)\s+you|i\s+(?:want|need|would\s+like)\s+to|i['’]?d\s+like\s+to|let['’]?s|help\s+me(?:\s+to)?|hey|hi|ok(?:ay)?)[\s,]+)*(?:add|create|make|schedule|set\s+up|put\s+in|new)\s+(?:(?:an?|another|one|new|the)\s+)*(?:(?:calendar|schedule)\s+)?(?:events?|entry|appointment|meeting|task|to-?do)(?:\s+(?:to|in|into|on)\s+(?:my|the)\s+(?:calendar|schedule|list|tasks?))?(?:\s+for\s+me)?(?:[\s,]+(?:please|pls|plz))?[\s.!]*$", OqLoose),
        OqTaskWord = new(@"任务|待办|\b(?:task|to-?do)\b", OqLoose),
        // 「你能帮我把明天的会记下来吗」: asked politely, and an order
        OqOrders = new(@"(?:帮我|给我|替我)[^，,。？?]{0,14}(?:加|记|放|写|存|排)(?:上|下|进|入|到|一)|\b(?:can|could|would)\s+you\s+(?:please\s+)?(?:add|note|put|write|jot|save|record)\b", OqLoose),
        OqAlso = new(@"^\W*(?:对了)?(?:还有|另外|再加上?|外加|然后还有)|^\W*(?:and\s+)?(?:also|plus)\b", OqLoose),
        OqWhich = new(@"^(?:找到 \d+ 条「|待确认里有 \d+ 张卡，|\d+ entries match ""|\d+ cards are waiting\.|\d+ entri sepadan dengan|\d+ kad sedang menunggu)", OqLoose),
        // where it goes tells nothing of which one it is
        OqGoesTo = new(@"(?:[改挪移调换搬延]|推迟|提前)(?:到|至|成|为).*$|\bto\b.*$", OqLoose | RegexOptions.Singleline),
        OqNew = new(@"^\s*(?:加|add\b)", OqLoose),
        OqBareHours = new(@"(?<=[日号天一二三四五六]\s*)(\d{1,2})\s*[到至\-–~～]\s*(\d{1,2})(?=\s*[。.]?\s*$)", OqLoose),
        OqTyped = new(@"(?<![\d/月.\-])\d{1,2}\s*[到至\-–~～]\s*\d{1,2}(?!\s*[日号月/\d\-])", OqLoose),
        OqPieces = new(@"[\s（）()，,、：:「」""]+", OqLoose);

    // what the one is called that the talk was about, when two entries fit
    private List<string> _oqOnly = [];

    private static bool OqBareAdd(string words) => OqBareAddZh.IsMatch(words) || OqBareAddEn.IsMatch(words);

    /// <summary>「12月25日周四」, and the 25th is a Friday.</summary>
    private bool OqDayWrong(string words) => OqOneDay.Matches(words).Any(m => !m.Value.Contains('下') && MismatchOf(m.Value, FrameClock().Date) is not null);

    /// <summary>Why the question that the rules ask is not looked at once more; null when it may be.</summary>
    private string? OqStays(string said, ChatReply reply)
    {
        _oqOnly = [];
        if (!NwReader || !reply.ByProgram) return null;
        if (reply.Answer.StartsWith(FrameMessages.T31(), StringComparison.Ordinal)) return "more things than are taken at once";
        if (CurrentFrame is { Waiting: not "none" } open && open.LastUsed >= FrameClock().AddSeconds(-1))
        {
            if (open.Waiting == "mismatch" && OqOneDay.IsMatch(said)) return "the date and the weekday do not match";
            if (open.Waiting == "conflict" && OqOr.IsMatch(said) && !AsksByForm(said)) return "one or the other";
            if (open.Waiting == "conflict" && open.InARow) return "every day of a stretch, or one of them";
            if (open.Waiting == "time" && reply.Answer.StartsWith(FrameMessages.T25(open.Title), StringComparison.Ordinal) && OqUntil.IsMatch(said)) return "only its end was said";
            if (open.Waiting is "title" or "date" && (OqBareAdd(said) || OqOrders.IsMatch(said) && SaysDay(said))) return "an order to put something down, and nothing more";
        }

        // of a change: 「把复习改到12月18日周四」
        if (OqDayWrong(said) && reply.Actions is { Count: > 1 } && reply.Answer.TrimEnd() is { Length: > 0 } asked && asked[^1] is ('？' or '?')) return "the date and the weekday do not match";
        return OqWhich.IsMatch(reply.Answer) && !OqTold(said, reply) ? "two fit, and nothing that was said tells which" : null;
    }

    /// <summary>「12月15日 9-11 培训」, read as 「加培训，12月15日9到11。」: the two numbers behind the day are hours, and are written as hours.</summary>
    private static Meaning OqHours(Meaning read, string said) =>
        read.Kind == MeaningReader.Order && read.Say.Any(s => OqBareHours.IsMatch(s)) && OqTyped.IsMatch(said) ? read with { Say = [.. read.Say.Select(s => OqBareHours.Replace(s, "$1点到$2点"))] } : read;

    /// <summary>What a reading of new things has left out of the sentence: a stretch of days of which it holds one, or a thing that stands there with a day and an hour of its own.</summary>
    private string? OqLost(Meaning read, string said)
    {
        if (read.Kind != MeaningReader.Order || read.Say.Count == 0 || read.Say.Any(s => !OqNew.IsMatch(s))) return null;
        var today = FrameClock().Date;
        var days = read.Say.SelectMany(AkDaysOf).Select(d => d.Date).Distinct().ToList();
        // "Training Dec 15 to 17 at 2pm", read as "on Dec 15 from 2pm to 4pm"
        if (read.Say.Count == 1 && days.Count < 2 && IntentFrame.DaysInARow(said, today) && SeDaysOf(OneSpelling.Of(said), today, DateTime.MinValue, DateTime.MinValue) is null) return "a stretch of days was said, and one of them was read";
        // 「周一上午九点上课，周二下午两点开会，周三晚上七点吃饭，周四上午十点小组会」, and the last of them is in no line of it
        var whole = Clause.Split(said).Select(c => (Days: AkDaysOf(c), Text: c)).Where(c => c.Days.Count == 1 && (HourSaid.IsMatch(c.Text) || IntentFrame.AllTimes(c.Text).Count > 0)).ToList();
        return whole.Count > read.Say.Count && read.Say.Count > 1 && whole.Any(c => !days.Contains(c.Days[0].Date)) ? $"{whole.Count} things were said, and {read.Say.Count} of them were read" : null;
    }

    /// <summary>「把讲座改到下午四点」, and two lectures stand there: the hour is where it goes, and tells nothing of which one it is; and the talk was not about this one alone.</summary>
    private bool OqEither(string name, string said, bool chinese, IEnumerable<string> names)
    {
        if (!NwReader || MeantLeans.IsMatch(said) || _ftSwapped == _sentenceFrom) return false;
        var front = OqGoesTo.Replace(said, " ").Trim();
        if (front.Length < 2 || front.Length >= said.Trim().Length || SaysDay(front) || HourSaid.IsMatch(front) || BareHourIn(front) is not null || SaidWhole(front, name) || SharedWith(front, name, chinese) is not { Length: > 1 } shared) return false;
        var twins = names.Distinct(StringComparer.OrdinalIgnoreCase).Where(n => shared.Split(' ').All(w => n.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        if (twins.Count < 2 || OqSpokenOf(name, twins)) return false;
        _oqTwo = _sentenceFrom;
        return true;
    }

    // "skip the rest", 「剩下的不要了」, when all but one are down and only the hour of that one is still asked (Answers.cs, SaysNo)
    private static readonly Regex OqTheRest = new(@"^\W*(?:(?:ok|okay|no|please)\W+)?(?:skip|forget|drop|leave\s+out)\s+the\s+(?:rest|others?)\W*$|^\W*(?:剩下|其余|其他|其它|后面)的?(?:都|就)?(?:先)?(?:不要|不加|不用|算|跳过)(?:加|记)?(?:了|吧)*\W*$", Loose);

    // the sentence whose reading took one of two that fit
    private int _oqTwo = -1;

    /// <summary>Of several entries that fit the same words, the last of the turns before this one that spoke of any of them spoke of this one only.</summary>
    private bool OqSpokenOf(string name, IReadOnlyList<string> names)
    {
        List<string> Own(string n) => [.. OqPieces.Split(n).Where(p => p.Length > 1 && names.Count(o => o.Contains(p, StringComparison.OrdinalIgnoreCase)) == 1)];
        foreach (var turn in _talkSoFar.AsEnumerable().Reverse().Take(4))
            if (names.Where(n => Own(n).Any(p => (turn.Said + "\n" + turn.Answer).Contains(p, StringComparison.OrdinalIgnoreCase))).ToList() is { Count: > 0 } these) return these is [var one] && one.Equals(name, StringComparison.OrdinalIgnoreCase);
        return false;
    }

    /// <summary>One of the entries that are asked about was told apart from the others: by the sentence itself, or by the last of the turns before it that spoke of any of them.</summary>
    private bool OqTold(string said, ChatReply reply)
    {
        var labels = (reply.Actions ?? []).Where(a => a.Id.Contains("pick:", StringComparison.Ordinal) || a.Id.Contains("card:", StringComparison.Ordinal)).Select(a => a.Label).ToList();
        if (labels.Count < 2) return true;
        var own = labels.Select(l => OqPieces.Split(l).Where(p => p.Length > 1 && !p.All(char.IsDigit)).Where(p => labels.Count(o => o.Contains(p, StringComparison.OrdinalIgnoreCase)) == 1).ToList()).ToList();
        List<List<string>> Named(string text) => [.. own.Where(pieces => pieces.Any(p => text.Contains(p, StringComparison.OrdinalIgnoreCase)))];
        var these = Named(OqGoesTo.Replace(said, string.Empty));
        foreach (var turn in _talkSoFar.AsEnumerable().Reverse().Take(4))
            if (these.Count == 0) these = Named(turn.Said + "\n" + turn.Answer);
        if (these is not [var one]) return false;
        _oqOnly = one;
        return true;
    }
}
