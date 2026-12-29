using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-27, "the rules do not decide alone", the part about writing. A change is written into the calendar at once only when all that its words say stands in it: an hour said as the end is
/// its end ("so finish at 10" had moved the start to 22:00), an hour said as the start is its start, a span is start and end or the old hour and the new one (「提早到一点开始，还是五点结束」
/// was written 13:00–16:00), a length is how long it now is or how far it moved (「提前一小时集合收工也提前两小时」 moved both ends by two hours), a weekday is its day. What does not
/// fit waits under "to confirm" like any change that is only shown; and where the rules had read the sentence by themselves, the model reads it as well (Doubt.cs).
/// Measured on the practice talks that are asked with right readings (way\tools\guard.py holds the same rule): of 372 changes written at once, 5 are held back, and each of the 5 was wrong.
/// </summary>
internal static class SaidInFull
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Month = "jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec";
    private const string Counted = @"(?:[ap]\.?m\b|minutes?|mins?|hours?|hrs?|h\b|days?|weeks?|wks?|months?|years?|st\b|nd\b|rd\b|th\b|%|(?:" + Month + @")[a-z]*\b|people|pax|pages?|times|x\b)";
    private const string Zh = "一二两三四五六七八九十";
    private const string ABit = "晚早快慢多少大小好有差高低远近短长排做吃看写学再些这那轻重松紧久点";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] Days3 = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    private static readonly Regex
        // an hour as it is typed: 8:30, 8.30 pm, 8 pm, noon, 下午两点半, 十点一刻, and a bare number behind "at", "to", "by", "till", "from", "not", "or", "and" or a dash;
        // the number of a weekday in front of it is none of it (「星期三四点」 was 34 o'clock, and so no hour at all)
        Clock = new(@"(?<![\d:：.$])(?<!rm\s)(?<h1>\d{1,2})[:：.](?<m1>[0-5]\d)(?![\d:：])\s*(?<ap1>[ap]\.?m\b\.?)?"
            + @"|(?<![\d:：.])(?<h2>\d{1,2})\s*(?<ap2>[ap]\.?m\b\.?)"
            + @"|(?<noon>\b(?:noon|midday|midnight)\b)"
            + @"|(?<half>上午|早上|早晨|中午|下午|傍晚|晚上|今晚|明晚|凌晨|半夜)?的?(?<![\d第])(?<!周|星期|礼拜)(?<zh>\d{1,2}|[" + Zh + @"]{1,3})点(?:(?<zhalf>半)|(?<zq>[一三])刻|钟|整|(?<zm>[0-5]?\d|[零〇]?[" + Zh + @"]{1,3})分?)?(?!\d)"
            + @"|(?:(?<=\b(?:at|to|by|till|til|until|from|around|not|or|and)\s)|(?<=\d\s?[-–]\s?))(?<h3>1[0-2]|[1-9])(?![\d:：.,/]\d|\d|\s*" + Counted + ")", Loose),
        // what stands in front of an hour, or behind it, and says which end of the thing it is
        EndWord = new(@"(?:finish(?:es|ed|ing)?|ends?|ended|ending|done|over|stops?|wraps?(?:\s+up)?|through|(?:runs?|goes|lasts?|stays?|extend\w*)\s+(?:it\s+)?to)\s+(?:(?:at|by|around|about)\s+)?$|结束时间[^，,。；;]{0,5}$|(?:结束|下课|收工|散会|持续到|一直到|开到|上到|延长到|延长至)(?:于|在|是)?\s*$", Loose),
        Until = new(@"\b(?:until|till|til)\s+(?:(?:around|about)\s+)?$", Loose),
        // "postponed until 3", "pushed till 4": where it now starts
        // and so with what cannot be before it: "cant see me till three", "closed until 2". "Does not finish until six" is its end all the same
        Delays = new(@"\b(?:postpon\w*|delay\w*|push\w*|put\s+off|defer\w*|mov\w+|shift\w*|bump\w*|wait\w*|reschedul\w*|closed|shut|(?:can['’]?t|cannot|can\s+not|won['’]?t|not|isn['’]?t|aren['’]?t|doesn['’]?t|don['’]?t|unable)(?![^,.;!?]{0,25}\b(?:end|finish|stop|clos|wrap|done\b|over\b)))\b[^,.;!?]{0,25}$", Loose),
        // 「延到六点」: put off until six, or going on until six; nobody can tell, so it is never written without being seen
        Either = new(@"(?:延到|延至)\s*$", RegexOptions.CultureInvariant),
        EndBehind = new(@"^\s*(?:结束|搞定|完事|完成|下课|收工|散会|散场|为止|(?:finish|end|done)\b)", Loose),
        StartWord = new(@"(?:starts?|started|starting|begins?|beginning|kicks?\s+off)\s+(?:(?:at|around|about|from)\s+)?$|(?:从|开始时间[^，,。；;]{0,5})\s*$", Loose),
        StartBehind = new(@"^\s*(?:开始|开场|出发|集合|(?:start|kick\s?off)\b)", Loose),
        // between two hours
        Span = new(@"^\s*(?:to|till|til|until|-|–|—|~|到|至)\s*$", Loose),
        Becomes = new(@"^\s*(?:的?(?:改成|改到|改为|换成|换到|变成|调到|调成|挪到)|→|->|=>)\s*$", RegexOptions.CultureInvariant),
        NotThat = new(@"^\s*,?\s*(?:not|instead\s+of|rather\s+than)\s+(?:at\s+)?$", Loose),
        IsNot = new(@"不是\s*$", RegexOptions.CultureInvariant),
        Refused = new(@"(?:别|不要|不用|甭|不能|不想)(?:再|给我|把[^，,。]{1,12})?(?:改|挪|移|推|换|调|放|定|约|写)?(?:到|成|在|去)?\s*$|\b(?:don['’]?t|do\s+not|never|not)\s+(?:(?!to\b|at\b)[^\s,.;!?]+\s+){0,5}(?:(?:to|at)\s+)?$", Loose),
        // an hour that is given up, with no other one beside it: "not 3", 「不是三点」
        GivenUp = new(@"\b(?:not|isn['’]?t|instead\s+of|rather\s+than)\s+(?:at\s+)?$|(?:不是|不在)\s*$", Loose),
        ThenIs = new(@"^\s*[，,]?\s*而?是\s*$", RegexOptions.CultureInvariant),
        // "at 8, no wait, 7.30", 「八点，哦不，七点半」: what was said first is taken back
        TakenBack = new(@"^[,，.。;；!！\s]*(?:(?:oh|er|um|uh|ah|哦|噢|啊|呃|嗯|诶)[\s,，]*)?(?:no\b(?!\s+(?:later|earlier|more|less|longer))|nah\b|nope\b|wait\b|actually\b|sorry\b|i\s+mean\b|make\s+(?:that|it)\b|scratch\s+that\b|不(?:对|是)?(?=[，,。\s])|说错|错了|等等|等下|应该是)", Loose),
        Length = new(@"(?<![A-Za-z\d.])(?:(?<n>\d+(?:\.\d+)?|an?|one|two|three|four|five|six|ten|fifteen|twenty(?:[\s-]five)?|thirty|forty(?:[\s-]five)?|fifty|ninety)\s*(?:-\s*)?(?<u>hours?|hrs?|h|minutes?|mins?)(?![A-Za-z])(?<eh>\s*(?:and|n|'n'?|&|\+|an)\s+(?:a\s+)?half(?!\s+(?:past|an?\s+hour)))?|(?<hh>half\s+an?\s+hour|half\s+hour))"
            + @"|(?<zn>半|[一两二三四五六]|\d+(?:\.\d+)?)个?(?<zh>半)?(?:小时|钟头|钟(?![点表头]))|(?<zm>\d+|[" + Zh + @"]{1,3})分钟|(?<q>一刻钟)", Loose),
        // "30 min not an hour", 「半小时，不是一小时」: how long it was, and is no more
        NotLength = new(@"(?:\b(?:not|instead\s+of|rather\s+than)\s+|(?:而)?不是|别|不要)(?:" + Length + ")", Loose),
        // 「提前一小时集合，收工也提前两小时」: a length at one of these words is how far it moved, and never how long it is
        MovedBy = new(@"(?:提前|提早|推迟|推后|延后|延迟|往后[推挪延]?|往前[提挪]?)了?(?<by>" + Length + @")|(?<by>" + Length + @")\s+(?:earlier|later|sooner)\b", Loose),
        // with one of these the length may be how far it moved; without, it is how long it is
        Shifts = new(@"\b(?:later|earlier|sooner|back|forward|up|extend\w*|shorten\w*|longer|shorter|delay\w*|more|less|extra|push\w*|bring|brought|mov\w+|shift\w*|by|late|early|cut)\b|提前|提早|推迟|推后|延后|延迟|往后|往前|延长|缩短|晚|早|多|少|加|减|挪|推|拖", Loose),
        // a reminder's lead, "an hour before the exam": no length of the thing
        Lead = new(@"\bremind|提醒|叫我|通知|\bbefore\b|\bahead\b|in\s+advance|之前|以前", Loose),
        Weekday = new(@"\b(?<e>mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?s?\b|(?:周|星期|礼拜)(?<z>[一二三四五六日天])", Loose),
        Every = new(@"\b(?:every|each|weekly|daily)\b|每", Loose),
        HalfDigit = new(@"\bhalf\s+(?<h>1[0-2]|[1-9])\b(?!\s*(?:hours?|hrs?|minutes?|mins?|days?|weeks?))", Loose),
        // "at 8 30", "not 9 15": an hour typed with a space in it
        SpacedClock = new(@"(?<=\b(?:at|to|by|till|til|until|from|around|not|or|and|is|its|it['’]s)\s)(?<h>1[0-2]|[1-9])\s(?<m>[0-5][05])(?![\d:：.]|\s*" + Counted + ")", Loose),
        Written = new(@"(?<!\d)(?<h>\d{1,2}):(?<m>\d{2})(?!\d)", RegexOptions.CultureInvariant),
        // the day as the answers print it: 「9月18日」, "18 Sep"
        PrintedDay = new(@"(?<!\d)\d{1,2}月\d{1,2}日|(?<!\d)\d{1,2}\s+[A-Za-z]{3,9}\b", RegexOptions.CultureInvariant),
        // a day in the words: its name, a date, "tomorrow", "next week", "a day later", 「那天」
        DaySaid = new(@"\b(?:today|tonight|tomorrow|tmr|tmrw|tom|yesterday|weekend|next|coming|following|this\s+(?:week|month|coming)|same\s+day|that\s+day|the\s+day\s+(?:after|before)|new\s+year\w*|christmas|(?:" + Month + @")[a-z]*)\b"
            + @"|\b(?:a|an|one|two|three|four|five|six|\d+)\s+(?:(?:more|extra|whole|full|further)\s+)?(?:days?|weeks?|wks?|months?)\b|(?<!\d)\d{1,2}(?:st|nd|rd|th)\b|(?<!\d)\d{1,2}\s*[/]\s*\d{1,2}(?!\d)"
            + "|今天|今晚|今早|明天|明晚|明早|后天|大后天|昨天|前天|下周|下下周|下个?星期|下个?礼拜|下个?月|这周|本周|这个?星期|这个?礼拜|周末|同一天|那天|当天|当晚|元旦|除夕|春节|国庆|中秋"
            + @"|\d{1,2}\s*[号日]|[" + Zh + @"]{1,3}[号日]|[" + Zh + @"\d]+\s*(?:天|周|个?星期|个?礼拜|个?月)", Loose),
        // back to where it was, or the places of two things changed: the day comes with it
        BackOrSwap = new(@"\b(?:back|as\s+(?:before|it\s+was)|original\w*|undo|revert\w*|usual|swap\w*|switch\w*|trade\w*)\b|原来|原先|本来|照旧|改回|还原|撤销|对调|互换|换一下|调换|原样", Loose),
        // a number that can be an hour, with nothing beside it that says what else it counts: "make it 6", "they said 10", "7" to "what time in the evening?"
        BareNumber = new(@"(?<![\d:：.,/$#])(?<!\b(?:room|rm|lab|hall|block|blk|level|floor|lt|dk|gate|bay|unit|no|week|chapter|lecture|tutorial|quiz|assignment|report|part|page|question|exercise|test|exam|paper|group|team|bus|line|platform|table|form)\.?\s?)(?:1[0-2]|[1-9])(?![\d:：.,/]\d|\d|\s*" + Counted + @"|\s*[楼层号栋室教班组个次遍页章节份人块元周天月年条张本门名位])", Loose),
        // an hour in the words that the hours of the change can come from: beside a clock and a length, the half of the day, a meal, and where it stands to something else
        HourHint = new(@"\b(?:noon|midday|midnight|mornings?|afternoons?|evenings?|nights?|tonight|lunch\w*|dinner\w*|breakfast|brunch|o['’]?clock|half|quarter|earlier|later|sooner|early|late|before|after|same\s+time|usual|as\s+(?:before|it\s+was)|original\w*|swap\w*|switch\w*|longer|shorter|extend\w*|shorten\w*|push\w*|bring|brought|forward|back|all\s+day|whole\s+day|straight|right\s+when|once)\b"
            + "|上午|早上|早晨|中午|下午|傍晚|晚上|今晚|明晚|当晚|凌晨|半夜|午饭|晚饭|早饭|之前|以前|之后|以后|完了?就|结束就|提前|提早|推迟|推后|延|缩|往前|往后|对调|互换|换一下|一样|同一时间|同一个时间|照旧|原来|全天|整天|一整天|早点|晚点|早些|晚些|早一|晚一", Loose);

    private sealed record Hour(int From, int To, HashSet<int> At);

    /// <summary>Null when all that the words say stands in the change from <paramref name="was"/> to <paramref name="now"/> (both as the answer prints them); else what does not.</summary>
    /// <param name="tiedOnly">Only the hours that the words tie to the change: the one given up and the one put in its place, a start, an end, a span. An hour that stands by itself may be
    /// that of something else ("mum lands at 3 so coffee at 5 instead"), and so may a length or a day.</param>
    public static string? Missing(string words, string was, string now, IEnumerable<string> names, bool tiedOnly = false)
    {
        var w = words;
        foreach (var name in names.Where(n => n.Length > 1).Distinct().OrderByDescending(n => n.Length)) w = w.Replace(name, " \uE000 ", StringComparison.OrdinalIgnoreCase);   // the name of the thing is no hour
        w = Corrected(Clock, SpacedClock.Replace(HalfDigit.Replace(w, "${h}:30"), "${h}:${m}"));
        var (o, n) = (Minutes(was), Minutes(now));
        int? so = o.Count > 0 ? o[0] : null, eo = o.Count > 1 ? o[1] : null, sn = n.Count > 0 ? n[0] : null, en = n.Count > 1 ? n[1] : null;
        static bool In(int? at, Hour h) => at is { } v && h.At.Contains(v);
        bool Known(Hour h) => In(sn, h) || In(en, h) || In(so, h) || In(eo, h);
        var hours = HoursOf(w);
        var (role, pair) = (new char[hours.Count], new int[hours.Count]);
        for (var i = 0; i + 1 < hours.Count; i++)
        {
            if (role[i] != '\0') continue;
            var gap = w[hours[i].To..hours[i + 1].From];
            if (Span.IsMatch(gap)) (role[i], role[i + 1]) = ('A', 'B');
            else if (Becomes.IsMatch(gap) || IsNot.IsMatch(w[..hours[i].From]) && ThenIs.IsMatch(gap)) (role[i], role[i + 1], pair[i], pair[i + 1]) = ('O', 'N', i + 1, i);   // the old hour, then the new
            else if (NotThat.IsMatch(gap)) (role[i], role[i + 1], pair[i], pair[i + 1]) = ('N', 'O', i + 1, i);   // "6 not 7"
        }

        for (var i = 0; i < hours.Count; i++)
        {
            if (role[i] != '\0') continue;
            var (before, behind) = (w[..hours[i].From], w[hours[i].To..]);
            role[i] = GivenUp.IsMatch(before) ? 'G'
                : Refused.IsMatch(before) ? 'g'   // 「别改到四点，五点吧」: the hour that is refused stands in no change
                : Either.IsMatch(before) && !EndBehind.IsMatch(behind) && !StartBehind.IsMatch(behind) ? 'X'
                : Until.Match(before) is { Success: true } until ? Delays.IsMatch(before[..until.Index]) ? 'S' : 'E'
                : EndWord.IsMatch(before) || EndBehind.IsMatch(behind) ? 'E'
                : StartWord.IsMatch(before) || StartBehind.IsMatch(behind) ? 'S' : ' ';
        }

        for (var i = 0; i < hours.Count; i++)
        {
            var (h, said) = (hours[i], w[hours[i].From..hours[i].To].Trim());
            switch (role[i])
            {
                // 「小组会延到四点」 of a meeting that ends at four can only be the new start; 「小组会延到四点半」 of the same one makes it a little longer (12-24, HL1784, HL1785)
                case 'X' when In(eo, h) && In(sn, h) || so is { } began && eo is { } ended && sn == began && en is { } till && h.At.Contains(till) && till > ended && till - ended < ended - began: break;
                case 'X': return $"{said}, its start or its end";
                case 'E' when !In(en, h): return $"its end, {said}";
                case 'S' when !In(sn, h): return $"its start, {said}";
                case 'A' when !(In(sn, h) && In(en, hours[i + 1]) || In(so, h) && In(sn, hours[i + 1]) || In(eo, h) && In(en, hours[i + 1])): return $"from {said} to {w[hours[i + 1].From..hours[i + 1].To].Trim()}";
                case 'O':
                    var to = hours[pair[i]];
                    // the hour that is given up says which end is spoken of: 「九点改成八点」 of a thing that ends at eight
                    // and an hour that it does not have, where its hours are known, is given up by nothing that can be written: said after the change was made already, or of something else
                    if (In(so, h) || In(eo, h) ? !(In(so, h) && In(sn, to) || In(eo, h) && In(en, to)) : so is not null || !Known(to)) return $"{said} becomes {w[to.From..to.To].Trim()}";
                    break;
                case 'N' when !In(so, hours[pair[i]]) && !In(eo, hours[pair[i]]) && !Known(h): return $"the hour {said}";
                // given up, and it is no hour that the thing has: said of something else, or the student takes it for another hour
                case 'G' when so is not null && !In(so, h) && !In(eo, h): return $"not {said}, and it is not at {said}";
                case ' ' when !tiedOnly && !Known(h): return $"the hour {said}";
            }
        }

        if (tiedOnly) return null;
        w = NotLength.Replace(w, " ");
        if (!Lead.IsMatch(w))
            foreach (var by in MovedBy.Matches(Corrected(Length, w)).SelectMany(m => LengthsOf(m.Groups["by"].Value)))
                if (!(so is { } c0 && sn is { } c1 && Math.Abs(c1 - c0) == by || eo is { } d0 && en is { } d1 && Math.Abs(d1 - d0) == by)) return $"moved by {by} minutes";
        if (!Lead.IsMatch(w))
            foreach (var length in LengthsOf(Corrected(Length, w)))
            {
                var fits = sn is { } a && en is { } b && b - a == length;
                if (!fits && Shifts.IsMatch(w)) fits = so is { } a0 && sn is { } a1 && Math.Abs(a1 - a0) == length || eo is { } b0 && en is { } b1 && Math.Abs(b1 - b0) == length;
                if (!fits) return $"the length, {length} minutes";
            }

        if (!Every.IsMatch(w) && DaysOf(Corrected(Weekday, w)) is { Count: > 0 } days && DaysOf(was + " " + now) is { Count: > 0 } has && !days.IsSubsetOf(has)) return "the day";
        return null;
    }

    private static string Corrected(Regex kind, string w)
    {
        var found = kind.Matches(w);
        for (var i = found.Count - 2; i >= 0; i--)
            if (w[(found[i].Index + found[i].Length)..found[i + 1].Index] is { Length: <= 30 } gap && TakenBack.IsMatch(gap))
                w = w.Remove(found[i].Index, found[i].Length).Insert(found[i].Index, new string(' ', found[i].Length));
        return w;
    }

    internal static List<int> Minutes(string printed) => Written.Matches(printed).Select(m => int.Parse(m.Groups["h"].Value, Inv) * 60 + int.Parse(m.Groups["m"].Value, Inv)).ToList();

    /// <summary>What stands behind the last "so", 「所以」 or 「那就」 of the words; all of them where there is none. "He has class until 5.15 so make it half past": the first half is why.</summary>
    public static string TheOrderIn(string words) => Reason.Matches(words) is { Count: > 0 } why && why[^1] is var last && words[(last.Index + last.Length)..] is { Length: > 3 } order ? order : words;

    private static readonly Regex Reason = new(@"\bso\b(?!\s+(?:far|much|many|long|that)\b)|所以|因此|那就|于是", Loose);

    /// <summary>"so make it 6": a number that can be an hour, with nothing beside it that says what else it counts.</summary>
    public static bool NumberAlone(string words) => BareNumber.IsMatch(words);

    /// <summary>
    /// What the change from <paramref name="was"/> to <paramref name="now"/> alters and the words do not speak of: another day where no day is said, other hours where no hour, length or half
    /// of the day is. Null when there is nothing of the kind. It is the other side of <see cref="Missing"/>: a change that waited for a confirmation, because the program was not sure of it, was
    /// written with the next order about the same thing, whatever that order was about ("To confirm: move it to 10:00–12:00", and then 「去陶陶居啊」 wrote the hours with the place).
    /// </summary>
    /// <param name="byName">Only a day or an hour that is named counts, and it is the one the thing gets: no "that day", no "as usual", no "later".</param>
    public static string? Unsaid(string words, string was, string now, IEnumerable<string> names, bool byName = false)
    {
        var w = words;
        foreach (var name in names.Where(n => n.Length > 1).Distinct().OrderByDescending(n => n.Length)) w = w.Replace(name, " \uE000 ", StringComparison.OrdinalIgnoreCase);
        w = HalfDigit.Replace(w, "${h}:30");
        static string Squeezed(string day) => Regex.Replace(day, @"\s+", " ").ToLowerInvariant();
        // the day it had says nothing of the day it gets: "the tuesday meeting is in room 2" is no word for the friday that waits
        if (PrintedDay.Match(was) is { Success: true } d0 && PrintedDay.Match(now) is { Success: true } d1 && Squeezed(d0.Value) != Squeezed(d1.Value)
            && (byName || !DaySaid.IsMatch(w) && !BackOrSwap.IsMatch(w) && !(Every.IsMatch(w) && Weekday.IsMatch(w)))
            && !(DaysOf(now) is { Count: > 0 } gets ? DaysOf(w).Overlaps(gets) : !byName && Weekday.IsMatch(w))) return "the day, " + d1.Value;
        var (o, n) = (Minutes(was), Minutes(now));
        if (o.Count == 0 || n.Count == 0 || o.Take(2).SequenceEqual(n.Take(2)) || !byName && (LengthsOf(w).Any() || HourHint.IsMatch(w))) return null;
        // and so with the hours: one that is said is one that it gets ("the 4 pm thing" names it by the hour it had)
        var gotten = n.Take(2).ToList();
        if (HoursOf(w).Any(h => gotten.Any(h.At.Contains)) || BareNumber.Matches(w).Any(m => gotten.Any(v => v / 60 % 12 == int.Parse(m.Value, Inv) % 12))) return null;
        return "the hours, " + string.Join("–", Written.Matches(now).Take(2).Select(m => m.Value));
    }


    internal static HashSet<int> DaysOf(string text) =>
        Weekday.Matches(text).Select(m => m.Groups["e"].Success ? Array.IndexOf(Days3, m.Groups["e"].Value.ToLowerInvariant()[..3]) : m.Groups["z"].Value == "天" ? 6 : "一二三四五六日".IndexOf(m.Groups["z"].Value, StringComparison.Ordinal)).ToHashSet();

    // an hour without its half of the day is either one
    private static HashSet<int> At(int h, int min, char half) =>
        half == 'p' ? [(h % 12 + 12) * 60 + min] : half == 'a' ? [h % 12 * 60 + min] : h is > 12 or 0 ? [h * 60 + min] : [h % 12 * 60 + min, (h % 12 + 12) * 60 + min];

    private static List<Hour> HoursOf(string w)
    {
        var all = new List<Hour>();
        foreach (Match m in Clock.Matches(w))
        {
            HashSet<int>? at = null;
            if (m.Groups["h1"].Success)
            {
                var (h, min) = (int.Parse(m.Groups["h1"].Value, Inv), int.Parse(m.Groups["m1"].Value, Inv));
                if (h <= 23) at = At(h, min, m.Groups["ap1"].Success ? char.ToLowerInvariant(m.Groups["ap1"].Value[0]) : ' ');
            }
            else if (m.Groups["h2"].Success)
            {
                if (int.Parse(m.Groups["h2"].Value, Inv) is <= 12 and var h) at = At(h, 0, char.ToLowerInvariant(m.Groups["ap2"].Value[0]));
            }
            else if (m.Groups["noon"].Success) at = [m.Value.StartsWith("midn", StringComparison.OrdinalIgnoreCase) ? 0 : 720];
            else if (m.Groups["zh"].Success)
            {
                var (zh, half) = (m.Groups["zh"].Value, m.Groups["half"].Value);
                var minuteSaid = m.Groups["zhalf"].Success || m.Groups["zq"].Success || m.Groups["zm"].Success;
                // 「晚一点」, 「早一点」: a little, and no hour
                if (zh == "一" && half.Length == 0 && !minuteSaid && m.Index > 0 && ABit.Contains(w[m.Index - 1])) continue;
                var h = Number(zh);
                if (h is < 0 or > 24) continue;
                var min = m.Groups["zhalf"].Success ? 30 : m.Groups["zq"].Success ? m.Groups["zq"].Value == "一" ? 15 : 45 : m.Groups["zm"].Success ? Math.Max(0, Number(m.Groups["zm"].Value)) : 0;
                var later = half is "下午" or "傍晚" or "晚上" or "今晚" or "明晚";
                at = half == "中午" ? [(h == 12 ? 12 : h < 6 ? h + 12 : h) * 60 + min] : later && h >= 12 ? [h * 60 + min] : At(h % 24, min, later ? 'p' : half.Length > 0 ? 'a' : ' ');
            }
            else at = At(int.Parse(m.Groups["h3"].Value, Inv), 0, ' ');

            if (at is not null) all.Add(new Hour(m.Index, m.Index + m.Length, at));
        }

        return all;
    }

    /// <summary>Every length the words say, in minutes: "an hour and a half", 「两个小时」, "45 mins".</summary>
    internal static IEnumerable<int> LengthsOf(string w)
    {
        foreach (Match m in Length.Matches(w))
        {
            if (m.Groups["q"].Success) yield return 15;
            else if (m.Groups["zm"].Success)
            {
                if (Number(m.Groups["zm"].Value) is > 0 and var minutes) yield return minutes;
            }
            else if (m.Groups["zn"].Success)
            {
                var said = m.Groups["zn"].Value;
                var count = said == "半" ? 0.5 : double.TryParse(said, NumberStyles.AllowDecimalPoint, Inv, out var d) ? d : Number(said);
                if (count > 0) yield return (int)Math.Round((count + (m.Groups["zh"].Success ? 0.5 : 0)) * 60);
            }
            else if (m.Groups["hh"].Success) yield return 30;
            else
            {
                var count = m.Groups["n"].Value.ToLowerInvariant() switch { "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "ten" => 10, "fifteen" => 15, "twenty" => 20, "thirty" => 30, "forty" => 40, "fifty" => 50, "ninety" => 90, ['t', ..] twentyFive when twentyFive.EndsWith("five", StringComparison.Ordinal) => 25, ['f', ..] fortyFive when fortyFive.EndsWith("five", StringComparison.Ordinal) => 45, var digits => double.TryParse(digits, NumberStyles.AllowDecimalPoint, Inv, out var d) ? d : 0 };
                if (count > 0) yield return (int)Math.Round(count * (char.ToLowerInvariant(m.Groups["u"].Value[0]) == 'h' ? 60 : 1) + (m.Groups["eh"].Success ? 30 : 0));
            }
        }
    }

    private static int Number(string said)
    {
        if (int.TryParse(said, NumberStyles.None, Inv, out var n)) return n;
        var s = said.TrimStart('零', '〇');
        static int One(char c) => c == '两' ? 2 : "一二三四五六七八九".IndexOf(c) + 1 is > 0 and var v ? v : -1;
        if (s == "十") return 10;
        if (s.StartsWith('十')) return s.Length == 2 && One(s[1]) > 0 ? 10 + One(s[1]) : -1;
        if (s.IndexOf('十') is > 0 and var ten) return One(s[0]) > 0 ? One(s[0]) * 10 + (ten + 1 < s.Length ? Math.Max(0, One(s[ten + 1])) : 0) : -1;
        return s.Length == 1 ? One(s[0]) : -1;
    }
}

public sealed partial class CogniCustosRuntime
{
    /// <summary>A change is written at once only when all that its words say stands in it.</summary>
    public bool WritesOnlyAllSaid { get; set; } = true;

    private static readonly Regex AddedBeside = new(
        @"[，,；;。]\s*(?:再|然后|另外|还有|顺便|并且?|也|帮我|请|\s)*(?:加(?![长急班快])|新增|添加?|记(?:下|一)|安排|提醒我)[^，,；;。]*(?:[，,][^，,；;。]*)?|(?:[,;.]|\b(?:and|then|also|plus)\b)\s*(?:(?:and|then|also|please|pls|can\s+you|could\s+you)\s+)*(?:add|schedule|book|create|put\s+(?:in|down)|set\s+up|remind\s+me|note\s+down)\b[^;]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>For measuring: off, the sentence of a reading counts as what was said.</summary>
    public bool OwnWordsDecide { get; set; } = true;

    // the turn in which a change waited because of it
    private int _notAllSaid = -9;

    // "badminton to Saturday", "the report to Sunday", 「看牙也提前到九点」: a part of the sentence that speaks of a thing of its own
    private static readonly Regex OtherPart = new(@"^\W*(?:(?:and|then|also|plus)\s+)*(?:(?:move|put|shift|push|change|bring|make|set|reschedule)\s+)?(?!(?:it|its|that|this|them|they|both|one|start\w*|end\w*|finish\w*|begin\w*|make|move|keep|from|at|on|to|till|until|for|by|same|only|just|now|then|so|i|we|you|not|no|or)\b)"
        + @"(?:(?:the|my|our)\s+)?[A-Za-z][\w'’&-]*(?:\s+[\w'’&-]+){0,4}?\s+(?:to|at|on|by|till|until)\s|^[，,、\s]*(?:还有|再|然后|另外|和|跟)?(?:把)?(?!它|他|这|那|时间|开始|结束|地点|一起|都|也|顺便|从|到|就|改|挪|推|换|移|再)[^，,。\s]{2,14}?(?:也|就)?(?:改|挪|推|换|移|调|延|提前|放|拖)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"move the group meeting to Thursday and the badminton to Saturday": the day of the other one is not of this one, so each is held against its own part.</summary>
    private string SwOwnPart(string words, string name)
    {
        if (SegmentsOf(words) is not { Count: > 1 } pieces || pieces.Count(p => SaysDay(p) || HourSaid.IsMatch(p) || BareHourIn(p) is not null || ShiftSaid(p) is not null) < 2) return words;
        var signs = name.Any(SearchTerms.IsCjk) ? Enumerable.Range(0, Math.Max(name.Length - 1, 0)).Select(i => name.Substring(i, 2)).ToList() : name.Split(' ').Where(w => w.Length > 2).ToList();
        var mine = pieces.Where(p => p.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (mine.Count == 0) mine = pieces.Where(p => signs.Any(s => p.Contains(s, StringComparison.OrdinalIgnoreCase))).ToList();   // "the report" of "lab report"
        if (mine is not [var own]) return words;
        return pieces.Any(p => p != own && OtherPart.IsMatch(p)) ? string.Join(" , ", pieces.Where(p => p == own || !OtherPart.IsMatch(p))) : words;
    }

    /// <summary>What of the words is not in the change. "wait its an hour earlier not later", right after it was put an hour later: the hour is counted from where it stood before that.</summary>
    private string? MissingOf(string words, string title, string was, string now, bool tiedOnly = false)
    {
        if (SaidInFull.Missing(words, was, now, [title, BareName(title)], tiedOnly) is not { } missing) return null;
        return missing.StartsWith("moved by", StringComparison.Ordinal) && _lastAtOnce is { } once && _turnNo - once.Turn <= 2 && once.Title.Equals(title, StringComparison.OrdinalIgnoreCase)
            && SaidInFull.Missing(words, once.Was, now, [title, BareName(title)], tiedOnly) is null ? null : missing;
    }

    /// <summary>The words that are of this thing: without what is added beside it, and without the part that speaks of another one.</summary>
    private string OfThis(string words, string title) => SwOwnPart(AddedBeside.Replace(OneSpelling.Of(words), m => m.Value.Contains(BareName(title), StringComparison.OrdinalIgnoreCase) ? m.Value : " "), BareName(title));

    /// <summary>What the program asked the hour of, as this turn began: the student's words of the turn before, which the question kept (CogniCustosRuntime.Meaning.cs, MeantAsync).</summary>
    private (int Turn, string Words)? _askedOf;

    /// <summary>The sentence that asked for the change in hand; it may be some turns old when the program asked which thing or which hour is meant.</summary>
    private (int Turn, string Said)? _changeSaid;

    /// <summary>The turn that began with the question to when something is to move still open: "5", "friday" is the answer to it.</summary>
    private int _whenAskedAt = -9;

    /// <summary>The words of the turn, as it began.</summary>
    private (int Turn, string Words)? _saidNow;

    /// <summary>Asked by the one place that writes at once (AtOnce.cs), with the words that this change carries out: the student's own, or the plain sentence of a reading. False: it waits with its card.</summary>
    private bool AllSaidIsIn(string title, string was, string now)
    {
        if (!WritesOnlyAllSaid || was == now) return true;
        var typed = _typed is { Length: > 0 and <= 260 } ? _typed : null;
        if (typed is not null && MissingOf(OfThis(typed, title), title, was, now) is { } missing)
        {
            _notAllSaid = _turnNo;
            NoteMeant("shown and not written, it is not all that was said: " + missing);
            return false;
        }

        // one sentence of a reading is carried out: what the student tied to the change is in the student's own words, and the sentence of the reading is no witness of it. It may have left out
        // the end ("from 5 to 7", read as "Move it to 5", was written 17:00–18:00), or the hour that is given up, which says that another thing was meant ("2 not 3", of a thing at four).
        // What stands before "so" is why, and its hours are those of something else
        var theirs = OwnWordsDecide && typed is not null && _sayCount <= 1 && _meant is { Typed: { Length: > 0 and <= 260 } asTyped } && !asTyped.Equals(typed, StringComparison.OrdinalIgnoreCase) ? asTyped : null;
        if (theirs is not null && MissingOf(OfThis(SaidInFull.TheOrderIn(theirs), title), title, was, now, tiedOnly: true) is { } leftOut)
        {
            NoteMeant("shown and not written, the reading left out what was said: " + leftOut);
            return false;
        }

        // a sentence that is carried out before the rules take their turn has no words of its own there ("its in room 7" wrote the hours that waited): the words of the turn then.
        // They may hold more than this change, so they are only asked what they do not say
        var whole = _saidNow is { } said && _turnNo - said.Turn <= 1 && said.Words.Length is > 0 and <= 260 ? said.Words : null;
        if ((typed ?? whole) is not { Length: > 0 } words) return true;
        // "ok do that", 「确认」: the student's word for the card as it stands
        if (words.Trim().Length <= 40 && (MeantAgrees.IsMatch(words) || NxYesEn.IsMatch(words) || NxYesZh.IsMatch(words))) return true;
        // the answer to "改到中午几点？" says the hour, and the day was said in the sentence that the program asked about
        var withAsked = _askedOf is { } asked && _turnNo - asked.Turn <= 1 ? words + " " + asked.Words : words;
        // "move yoga to Wednesday", "which of them?", "the Monday one": the day was said in the sentence that asked for this change, whatever came between (12-27, seven old talks)
        // (of the student's own sentence only: where a reading is carried out, that sentence is the reading's, and "and begin at the usual time" would say the 4.30 that was read into it)
        if (_meant is null && _changeSaid is { } ordered && ordered.Turn == _turnNo && ordered.Said.Length is > 0 and <= 260 && ordered.Said != words) withAsked += " " + ordered.Said;
        if (SaidInFull.Unsaid(OneSpelling.Of(withAsked), was, now, [title, BareName(title)]) is not { } unsaid) return true;
        // the sentence that is carried out is one of a reading, and the student named the day or the hour beside it: "ok sunday it is, at the mill" was read as the place alone.
        // Named, and no less: "the mill as usual" and 「那天只开到八点」 point at something, and say no day and no hour that waits
        // (one sentence only: where the turn speaks of several things, an hour of it may belong to another one)
        if (whole is not null && whole != words && _sayCount <= 1 && SaidInFull.Unsaid(OneSpelling.Of(whole), was, now, [title, BareName(title)], byName: true) is null) return true;
        NoteMeant("shown and not written, these words do not say " + unsaid);
        // it waits as it stands now, and "yes" to it writes it (AtOnce.cs, AgreedToCardAsync): the card that was shown is this one, with what this turn added
        if (_cardShown is { Task: false } shown && shown.Title.Equals(title, StringComparison.OrdinalIgnoreCase) && Gate.Get(shown.Id) is { Status: ProposalStatus.Pending } card)
        {
            var keep = shown.Keep;
            if (DateTime.TryParseExact(Field(card.Payload, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && Field(card.Payload, "title") is { Length: > 0 } bare)
            {
                var start = Field(card.Payload, "start");
                keep = c => KeepChangedAsync(bare, day, start, c);
            }

            _cardShown = (shown.Id, shown.Title, was, now, false, keep, _turnNo);
        }

        return false;
    }

    // ---- signs in the student's own words that a reading is not what was said (12-27: the model's own readings of 3,600 turns of the practice talks, replayed; of 440 changes written at once about twelve were none that
    // had been asked for). Such a change is shown with its button, and nothing is written.
    private static readonly Regex
        // "so saturday at ten then put it in", 「…记上」: something is put down, and the entry that is there stays where it is
        SwPutsIn = new(@"\b(?:put|stick|pop|slot|pencil|bung|chuck|throw|log)\s+(?:it|that|this|one|them)\s+(?:in|down)\b|\b(?:add|book)\s+(?:it|that|this|one)\b|(?:记|加|写|放|添)(?:上去|上|进去|进|下来|下)(?![班课节周])", Loose),
        SwHeard = new(@"听说|据说|听讲|好像|貌似|\bheard\b|\bapparently\b|\bsupposedly\b", Loose), SwGoesOn = new(@"^\W*(?:而且|还(?!是)|也|并且|另外|and\b|also\b|plus\b|oh\s+and\b)", Loose),
        SwChanges = new(@"\b(?:mov\w+|chang\w+|push\w*|shift\w*|resched\w*|swap\w*|bring|brought|postpon\w*|instead|earlier|later|now|not|make|new\s+time)\b|改|挪|推|移|换|提前|提早|延|不是|往后|往前", Loose),
        // "tutor's asking for tuesday lunch instead": what somebody else would like
        SwOtherLate = new(@"^\W*(?:(?:so|and|but|oh|hey|btw|ok(?:ay)?|also|apparently|just\s+saw|looks\s+like|turns\s+out)[,\s]+)*(?:[\w'’-]+\s+){0,3}?(?<n>[A-Za-z][\w'’-]*)\s+(?:is|are|was|were|got|gets|has\s+been|have\s+been|will\s+be)\s+(?:also\s+|now\s+|running\s+|gonna\s+be\s+)?(?:delayed|late|held\s+up|behind)\b"
            + @"|^[^\w]*(?:(?:刚刚?|刚才|哎|诶|那个|对了|好像|听说)[，,\s]*)*(?<n>[\u4e00-\u9fff]{2,10}?)(?:又|也|都|要|会|可能|临时|好像)*(?:晚点|误点|延误|晚到|堵在路上)", Loose),
        SwLateItself = new(@"^(?:it|this|that|which|everything|all|class(?:es)?|session|meeting|lesson|lecture|event|start|whole|thing|both|they)$|^(?:它|这个|那个|这次|那次|全部|都|所有|活动|开始|整个)", Loose),
        SwOthersAsk = new(@"^\W*(?!(?:i|we)\b)(?:[\w'’-]+\s+){0,3}?[\w-]+(?:['’]s|['’]re|\s+is|\s+are|\s+was|\s+were)?\s+(?:just\s+)?(?:asking|asked|asks)\s+(?:for|if|whether|about)\b", Loose),
        // 「模联大会礼拜天还有半天」: one more of them
        SwOneMore = new(@"还有(?:半|一|两|个|另)?(?:天|场|次|节|个|回|半天)|\bthere(?:['’]?s|\s+is)\s+(?:also\s+)?(?:another|one\s+more|a\s+second)\b", Loose),
        // "sunday same time works for her": when the other one can
        SwSuitsOther = new(@"\b(?:works?|suits?|good|fine|ok(?:ay)?|better)\s+(?:better\s+)?(?:for\s+)?(?:her|him|them|everyone|everybody|my\s+\w+)\b", Loose),
        // "and begin at the usual time"
        SwUsual = new(@"\b(?:usual|normal|regular)\s+(?:time|hours?|start|slot)\b|\bas\s+(?:usual|always)\b|照常|平时|老时间|往常|惯例", Loose),
        // 「那就四点半」, 「行就周日两点」, "ok then 4": the student decides
        SwDecides = new(@"^\W*(?:(?:ok(?:ay)?|行|好|嗯|可以|没事|算了)[啊吧的呀啦了]?[\s,，.。]*)*(?:那么?就|那|就)(?!是|行|好)|\b(?:then|make\s+it|let['’]?s|go\s+with)\b", Loose),
        // "vet cant do 9", 「理发店说六点满了」, 「聚餐改晚饭了」, "gave us the weekend": the sentence before says that it cannot stay as it is, and the bare hour or day behind it is where it goes
        SwNotAsItIs = new(@"\b(?:can['’]?t|cannot|cant|couldn['’]?t|won['’]?t|not\s+(?:free|open|in|there|available|around)|no\s+(?:longer|slots?|space|room)|closed?|full|fully|booked|busy|sick|away|clash(?:es)?|later|earlier|another\s+(?:day|time)|moved?|moving|chang(?:e|ed|ing)|push(?:ed)?|shift(?:ed)?|postponed?|delay(?:ed)?|resched\w*|swap(?:ped)?|instead|extend(?:ed)?|extension|gave\s+(?:us|me|everyone)|(?:called|calling)\s+off|cancel\w*)\b"
            + @"|改|挪|推[迟后到了]|新时间|提[前早]|延[后期到长]|换[到成个一]|调[到整]|[晚早]\s*(?:一?点|些|半|一)|满了|约满|没空|没位|不[行开在营接]|来不[了及]|去不[了成]|赶不上|关门|休息|有事|撞|冲突|才(?:在|有空|能|到|开)|只有|只能|多给|宽限|取消|请假|生病|病了", Loose),
        SwNumberOnly = new(@"^\W*\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?\W*$", Loose),
        SwSmall = new(@"^\W*(?:(?:eh|oh|ok(?:ay)?|hmm+|um+|ah|nah|no|yes|ya|yeah|right|well|never\s*mind|nvm)[\s,.!]+)*(?:(?:that|it)['’]?s?\s+(?:is\s+)?(?:fine|ok(?:ay)?|good|alright)[\s,.!]+)?", Loose),
        // 「这周三还是下周啊」: it is not settled
        SwEither = new(@"还是[^，,。！!？?]{1,14}[啊呀呢吗？?]|\bor\b(?!\s+(?:not|what)\b)[^.!?]{1,30}\?", Loose),
        // "long one is start 2 now", with two of that name: which of them is the model's guess
        SwWhichOne = new(@"\b(?:long(?:er)?|short(?:er)?|big(?:ger)?|small(?:er)?|other|second|first|last|earlier|later)\s+one\b|(?:长|短|另外?一?|第[一二三])的?那?个", Loose),
        // "30 min not an hour", "its monday not the saturday", 「从两个小时缩到一个半小时」: what it was, and is no more
        SwWasBefore = new(@"\b(?:and\s+)?not\s+(?:on\s+|the\s+|for\s+)?(?:an?\s+(?:half\s+)?hours?(?:\s+and\s+a\s+half)?|half\s+an\s+hour|(?:\d+|one|two|three|four)\s*(?:h|hrs?|hours?|m|mins?|minutes?)|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b|(?:不是|别)(?:(?:周|星期|礼拜)[一二三四五六日天]|[^，,。]{1,5}(?:小时|分钟|钟头))|从[^，,。到]{1,8}(?:小时|分钟|钟头)(?=[缩减加延改变增]?[短长少]?(?:到|成|为))", Loose),
        // "meet at 6 not 7": the thing that is at seven now
        SwNotHour = new(@"(?<!\d)\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?\s*,?\s*(?:and\s+)?not\s+(?:at\s+)?(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?(?!\s*(?:h|hrs?|hours?|m|mins?|minutes?|people|pax|%)\b|\d)", Loose),
        // "bed at 9 that night instead", with a lesson that evening: something of its own is named in front of the hour
        SwOwnAtEn = new(@"^\W*(?:(?:ok(?:ay)?|so|and|then|actually|oh|no|nah|nvm|wait|also|but|yeah|yes|right|hmm+|um)\W+)*(?<n>[a-z]{3,}(?:\s+[a-z]{3,}){0,2}?)\s+at\s+(?:half\s+|quarter\s+(?:to|past)\s+|about\s+|around\s+)?\d", Loose),
        SwOfTheThing = new(@"\b(?:it|its|that|this|one|both|they|them|start\w*|begin\w*|end\w*|finish\w*|mov\w+|mak\w+|put|push\w*|chang\w+|shift\w*|do|let\w*|lets|still|now|be|is|was|are|not|better|maybe|perhaps|instead|can|could|should|will|would|have|has|say|says|said|meet\w*|session|class(?:es)?|lesson|lecture|lab|exam|test|quiz|call|work|shift|on|works?|time|only|just|same|back|early|late|new|earlier|later|today|tomorrow|tonight|morning|afternoon|evening|night|noon|mon\w*|tue\w*|wed\w*|thu\w*|fri\w*|sat\w*|sun\w*|next|from|until|till|we|you|i)\b", Loose);

    private static readonly Regex
        SwEndWords = new(@"\b(?:until|till?|untill|end(?:s|ed|ing)?|finish\w*|done|over|out|back|through|clos\w*|long\w*|hours?|hrs?|h|to|stay\w*|run\w*|last\w*)\b|结束|为止|到\s*(?:[早晚凌傍上下中]|\d|[零一二两三四五六七八九十])|[开上做待玩打弄忙干睡坐站]到|完|散|下课|收工|收摊|收尾|小时|钟头|延|拖|加长|才走|才回", Loose),
        SwThatOne = new(@"\b(?:the|that|this|my)\s+(?:[\w'’]+\s+){0,2}(?:one|thing|session|class|lesson|slot|appt|appointment|meeting)\b|那(?:个|节|场|次|趟|件|堂|门)", Loose),
        SwNoTime = new(@"\b(?:can['’]?t|cannot|couldn['’]?t|won['’]?t|not)\s+(?:do|make|have|be\s+there)\b|(?:不行|不能|没空|来不了|去不了|不方便|满了|取消)", Loose),
        SwOnlyEnd = new(@"\b(?:end|finish)(?:es|s|ing)?\b[^,.;]{0,24}\b(?:earlier|later|sooner)\b|(?:早|晚|提前|推迟|延后)[^，。；]{0,6}(?:结束|下课|散场|收工)|(?:结束|下课|散场|收工)[^，。；]{0,4}(?:早|晚|提前|推迟|延后)", Loose),
        SwStartWords = new(@"\b(?:start\w*|begin\w*|from|whole|all\s+of\s+it|too|also|both)\b|开始|整个|都|也", Loose);

    private static readonly Regex
        SwOfText = new(@"(?:[那这]?[\d一二两三四五六七八九十几]+个?字|[那这]个?字|[那这]句话?|[那这]段话?|消息|开头|结尾|标点)(?:的)?(?:前面|后面|里面|中间|里|前|后)?(?:放|加|写|补|删|去掉|改|换)", RegexOptions.CultureInvariant),
        SwLastDay = new(@"截止|到期|之前|以前|前(?:要|得|必须)?交|交|最晚|\b(?:due|deadline|by|until|till|extend\w*|extension|hand\s+in|submit)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SwWritesTo = new(@"^\W*(?:帮我)?写(?:给|个|条|句|段)|(?:帮我)?给[^，,。\s]{1,10}(?:写|发)(?:个|条|句|段|一|封)|^\W*(?:please\s+|can\s+you\s+)?(?:write|draft|word)\b[^.!?]{0,40}\b(?:to|for|telling|saying|that)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        SwNotThat = new(@"(?<=[\s，,。]|^)不对(?!吧|劲|称)|哦不|啊不|\b(?:no\s+wait|wait\s+no|scratch\s+that|no\s+sorry|sorry\s+no|i\s+mean)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SwFromOn = new(@"(?<h>\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|钟|一刻|三刻)?(?:以后|之后|过后|往后)|\b(?:some\s*time\s+|any\s*time\s+)?after\s+(?<h>\d{1,2})(?:[:.]\d{2})?\s*(?:[ap]\.?m\b\.?)?(?=\W|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SwPoints = new(@"\b(?:that|there|then|same|next|following|prior|previous|earlier|later|sooner|forward|back|up|push\w*|postpone\w*|delay\w*|bring|week\w*|month\w*|tomorrow|tmrw?|today|tonight|swap\w*|switch\w*|after|before|first|last|end|early|late|ahead|\d{1,2}(?:st|nd|rd|th))\b|那|同一?天|当天|[前后下上隔换推提延明今第]|对调|周末|月底|\d+\s*[号日]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SwDayPoints = new(@"\b(?:day\s+(?:before|after|prior)|(?:next|same|previous|following|that)\s+(?:day|week)|week\s+(?:after|before))\b|[前头后隔次当那]一?[天日]|第[一二三]天|同一?天|下(?:周|星期|礼拜)|上(?:周|星期|礼拜)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The one thing of the reading was believed because it is the only one on the day that was said, and by nothing else (set in CheckedSentence, Meaning.cs).</summary>
    private bool _byDayOnly;

    private static readonly Regex SwTheyFit = new(@"\bthey\s+(?:can|could)\s+(?:only\s+|just\s+)?(?:fit|squeeze|slot)\s+(?:us|me|him|her|it)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Another thing of the calendar that a word of the sentence belongs to, and to nothing else there.</summary>
    private string? SwOtherNamed(string typed, string bare)
    {
        // "just before the bank, say 1": what it comes before is another thing, and is not the one that is meant
        typed = Regex.Replace(typed, @"\b(?:(?:right|just|straight)\s+)?(?:before|after)\s+(?:the\s+|my\s+)?[A-Za-z]+\b", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var words = Regex.Matches(typed, @"[A-Za-z]{4,}", RegexOptions.CultureInvariant).Select(m => m.Value.ToLowerInvariant()).Where(w => !SwNoName.Contains(w)).ToHashSet();
        if (words.Count == 0) return null;
        var hits = _meantNames.Where(n => !BareName(n).Equals(bare, StringComparison.OrdinalIgnoreCase) && Regex.Matches(n, @"[A-Za-z]{4,}", RegexOptions.CultureInvariant).Any(m => words.Contains(m.Value.ToLowerInvariant()) || words.Contains(m.Value.ToLowerInvariant() + "s"))).ToList();
        return hits is [var one] && !Regex.Matches(bare, @"[A-Za-z]{4,}", RegexOptions.CultureInvariant).Any(m => words.Contains(m.Value.ToLowerInvariant())) ? one : null;
    }

    private static readonly HashSet<string> SwNoName = ["with", "this", "that", "from", "then", "when", "what", "will", "have", "make", "move", "next", "last", "first", "after", "before", "until", "till", "week", "weeks", "days", "today", "tomorrow", "tonight", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "morning", "afternoon", "evening", "night", "hour", "hours", "minutes", "time", "just", "only", "also", "again", "actually", "please", "could", "would", "start", "starts", "finish", "ends", "meet", "meeting", "class", "exam", "test", "book", "work", "home", "call"];

    private string? NotSureEnough(string title, string was, string now)
    {
        if (_meant is not { Typed: { Length: > 0 and <= 260 } raw, Read: { Kind: MeaningReader.Order, Say: { Count: > 0 } say } } || _ofWhole is not null) return null;
        var typed = OneSpelling.Of(raw);
        var bare = BareName(title);
        var goesTo = default(DateTime);
        if (SwPutsIn.IsMatch(typed) && !SwChanges.IsMatch(typed)) return "something is put down by these words, and nothing is moved";
        if (SwOthersAsk.IsMatch(typed) && !CogniCustosRuntime.DoThat.IsMatch(typed)) return "somebody else asks for it";
        // "it wont be done by wed": a day before the one it had is not what was meant (12-27)
        if (NtNeedsMore.IsMatch(Regex.Replace(typed, "(?:不要|别|不想|不能|免得|省得)(?:再|又)?(?:拖|推迟|延后|往后)", " ", RegexOptions.CultureInvariant)) && AkDaysOf(was) is [var hadDay] && AkDaysOf(now) is [var getsDay] && getsDay < hadDay) return "it needs more time, and it would be sooner";
        // 「写给义工们 培训改在礼拜四晚上七点半」: what they are to be told; whether it is so in the calendar is shown (12-27)
        if (SwWritesTo.IsMatch(typed) || WorkNow.WantsText(typed)) return "a text is asked for";
        // 「晚上那两个字前面放地点 艺术中心」: the words of a message are changed by it
        if (SwOfText.IsMatch(typed)) return "it speaks of the words of a text";
        // 「琴弦顺便那天拿过去」, read as a new last day of a task: no word of moving it, and none of a last day
        if (SaidInFull.Minutes(now).Count == 0 && SaidInFull.Minutes(was).Count == 0 && MeantOnTheWay.IsMatch(typed) && say.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "move") && !SwChanges.IsMatch(typed) && !SwLastDay.IsMatch(typed)) return "something is done along the way, and nothing is moved by it";
        // 「换到周二了 不对 周二是二班 我们还是周一 但是改十点」: what was taken back in the same breath is not written
        if (SwNotThat.Match(typed) is { Success: true } backed && AkDaysOf(typed[..backed.Index]) is { Count: > 0 } first1 && AkDaysOf(now) is [var goes3] && first1.Contains(goes3) && !AkDaysOf(was).Contains(goes3) && AkDaysOf(typed[(backed.Index + backed.Length)..]).Any(d => d != goes3)) return "it was taken back in the same sentence";
        // 「琴弦顺便那天拿过去」, read as a change of the rehearsal by the small model: no day, no hour, no length and no word of a change
        if (_endPutRight != _turnNo && _ftSwapped != _sentenceFrom && say.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "move") && !SaysWhen(typed) && !HourSaid.IsMatch(typed) && BareHourIn(typed) is null && !typed.Any(char.IsAsciiDigit) && !SaidInFull.LengthsOf(typed).Any() && !SwChanges.IsMatch(typed) && !SwPoints.IsMatch(typed) && !ChangeAsked.IsMatch(typed) && !LeanChanges.IsMatch(typed)) return "nothing in these words changes it";
        // 「听说挪到线上了」, 「而且提前一个小时」: both only heard; the card that waits for the first of them is changed, and waits on
        if (SwGoesOn.IsMatch(typed) && _cardShown is { } heardCard && _turnNo - heardCard.Turn <= 2 && _talkSoFar.LastOrDefault() is { Said.Length: > 0 } heard && _turnNo - heard.Turn <= 1 && SwHeard.IsMatch(heard.Said)) return "it goes on with what was only heard";
        if (SwEither.IsMatch(typed)) return "it is not settled in these words";
        // "wait no other way round, keys r fri", read as a change of the farewell lunch: the word is of another thing's name (12-28)
        if (!SwChanges.IsMatch(typed) && !SaidIn(typed, bare) && SwOtherNamed(typed, bare) is { } another) return "the words are of " + another;
        // 「挪到下午四点以后 具体没说」, "to some time after 4": from that hour on, and no hour yet (12-27)
        if (SwFromOn.Match(typed) is { Success: true } on9 && SaidInFull.Minutes(now) is [var begins9, ..] && SaidInFull.Minutes(was) is var had9 && (had9.Count == 0 || had9[0] != begins9) && NumbersIn(on9.Groups["h"].Value).Any(h => h % 12 == begins9 / 60 % 12)) return "from that hour on, and no hour is said";
        // "dads flight is delayed 2 hrs": what is late is the flight. That the way to the airport moves with it was worked out, and it is shown first (12-27)
        if (SwOtherLate.Match(typed) is { Success: true } late && late.Groups["n"].Value.Trim() is { Length: > 1 } what9 && !SwLateItself.IsMatch(what9) && !SaidIn(what9, bare) && !SaidIn(typed[(late.Index + late.Length)..], bare)) return "something else is late";
        // "they can fit us in at quarter to three", with the lab induction spoken of just before: it is their hour, and the thing is not named (12-27)
        if (SwTheyFit.IsMatch(typed) && !SaidIn(typed, bare)) return "when others can fit it in, and the thing is not named";
        // 「那前一晚收完行李 八点开始」, read as a new last day of 「打包行李」 at eight: not called by its name, and no word of a change (12-27)
        if (SaidInFull.Minutes(was).Count == 0 && SaidInFull.Minutes(now).Count > 0 && AkDaysOf(was).Count > 0 && !typed.Contains(bare, StringComparison.OrdinalIgnoreCase) && !SwChanges.IsMatch(typed) && !SwLastDay.IsMatch(typed) && !ChangeAsked.IsMatch(typed)) return "a last day gets an hour, the task is not named in full, and no word of a change";
        // "9.15", right after "ok i can call home after": an hour or a day alone belongs to what was asked or changed just before, and nothing was
        if (SwSmall.Replace(typed, " ").Trim() is { Length: > 0 } alone && (SaysOnlyWhen(alone) || SwNumberOnly.IsMatch(alone)) && !(_lastAtOnce is { } once0 && _turnNo - once0.Turn <= 2 || _cardShown is { } card0 && _turnNo - card0.Turn <= 2 || _turnNo - _whenAskedAt <= 1 || _askedOf is { } asked0 && _turnNo - asked0.Turn <= 1 || SwDecides.IsMatch(typed) || SaidBefore(1).Concat(_talkSoFar.Where(s => _turnNo - s.Turn == 1).Select(s => s.Said)).Any(s => SwNotAsItIs.IsMatch(s))))
            return "only a day or an hour, and no change was talked of";
        // "finish 12 as usual" says when
        if (SwUsual.IsMatch(typed) && !HourSaid.IsMatch(typed) && !typed.Any(char.IsAsciiDigit)) return "it is to be as usual, and when that is was not said";
        if (SwOneMore.IsMatch(typed) && !SwChanges.IsMatch(typed)) return "there is one more of it by these words";
        if (SwSuitsOther.IsMatch(typed) && !SwChanges.IsMatch(typed)) return "it says what suits somebody else";
        if (SwWhichOne.IsMatch(typed)) return "one of several is meant";
        if (SwNotHour.Match(typed) is { Success: true } nots && int.Parse(nots.Groups["h"].Value, CultureInfo.InvariantCulture) is >= 1 and <= 12 and var wasHour && was != now && SaidInFull.Minutes(was) is { Count: > 0 } stood && !stood.Any(m => m / 60 % 12 == wasHour % 12)
            && SaidInFull.Minutes(now) is { Count: > 0 } goes && goes[0] != stood[0]) return $"it is not at {wasHour} now";
        if (!SaidIn(typed, bare) && SwOwnAtEn.Match(typed) is { Success: true } own && !SwOfTheThing.IsMatch(own.Groups["n"].Value) && !own.Groups["n"].Value.Split(' ').Any(w => bare.Contains(w, StringComparison.OrdinalIgnoreCase))) return "another thing is named: " + own.Groups["n"].Value;
        // "wait no other way round, keys r fri", read as a move to Thursday: a day nobody said, neither now nor in the sentences before, and no word that points at one (12-27)
        var (from, to9) = (SaidInFull.Minutes(was), SaidInFull.Minutes(now));
        if (from.Count == 2 && to9.Count == 2 && to9[1] - to9[0] - (from[1] - from[0]) >= 420) return "so much longer than it was";   // an hour and a half that would become twelve
        if (from.Count == 2 && to9.Count == 2 && from[0] == to9[0] && Math.Abs(to9[1] - from[1]) >= 150 && !SwEndWords.IsMatch(typed)) return "an end that far off, and no word of an end";   // 「三点十分到」, of a pick-up at nine: it is when they arrive (12-27)
        if (from.Count == 2 && to9.Count == 2 && from[0] != to9[0] && from[1] != to9[1] && SwOnlyEnd.IsMatch(typed) && !SwStartWords.IsMatch(typed)) return "only the end is spoken of";   // "and end 30 mins earlier"
        // "he offer wednesday that week 2 pm. i take it": the course of that Wednesday was taken for what is meant. "The saturday one" and "can't do saturday anymore" do mean it (12-27)
        if (_byDayOnly && !SwChanges.IsMatch(typed) && !SwThatOne.IsMatch(typed) && !CannotThen.IsMatch(typed) && !SwNoTime.IsMatch(typed) && !OtherTongue.Names(typed, [bare])) return "what is meant is known by its day only";
        // by the name of the day as well: "monday", said on a Monday, is the next one
        bool SaysThat(string words) => AkDaysOf(words).Contains(goesTo) || SaidInFull.DaysOf(words).Contains(((int)goesTo.DayOfWeek + 6) % 7);
        if (AkDaysOf(was) is [var stoodOn] && AkDaysOf(now) is [var goesTo1] && (goesTo = goesTo1) != stoodOn && _ftSwapped != _sentenceFrom && !SwPoints.IsMatch(typed) && !SaysThat(typed) && !_talkSoFar.Where(t => _turnNo - t.Turn <= 4).Any(t => SaysThat(OneSpelling.Of(t.Said)) || SwDayPoints.IsMatch(t.Said)))
            return $"nobody said {goesTo:yyyy-MM-dd}";
        return say.Count == 1 && was != now && MissingOf(SwWasBefore.Replace(typed, " "), title, was, now) is { } missing ? "not all that was typed: " + missing : null;
    }
}
