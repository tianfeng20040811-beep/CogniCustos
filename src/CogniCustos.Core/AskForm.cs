using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-27: a question about the days, about what is due or about a free hour is answered by the program from the calendar, and it knows such a question by a handful of sentences
/// ("What is on tomorrow?", 「接下来一个礼拜哪天事最多？」). The model writes them in its own words now and then ("What is in jan?", "How many deadlines are due this week?",
/// 「后面一个礼拜哪天最挤？」), and then a model was left to answer from what it remembers: in the six sets with the trained model's own readings about one question about the
/// calendar in eight. Here the question is taken by its parts (what is asked: what is on, what is due, free or not, the fullest day; and the day or the days it is about) and put
/// into the sentence the program knows. A question writes nothing, so a looser reading costs nothing. Null: it is no such question, and it goes the way it always went.
/// </summary>
internal static class AskForm
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private const string Part = @"(?:\s+(?:morning|afternoon|evening|night))",
        Wd = @"(?:mon(?:day)?|tues?(?:day)?|wed(?:nesday)?|thu(?:rs?(?:day)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?)",
        Mon = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)",
        Span = "(?:today|tonight|(?:tomorrow|tmrw?)" + Part + @"?|this\s+(?:morning|afternoon|evening|week|weekend|month)|next\s+(?:week|weekend|month)|the\s+weekend|(?:this\s+|next\s+)?" + Wd + Part + "?|" + Mon + @"|the\s+week\s+of\s+[\w ]{3,14}?|the\s+next\s+(?:\d+|two|three|four|five|six|seven|few)\s+days|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?" + Mon + "|" + Mon + @"\s+\d{1,2}(?:st|nd|rd|th)?)",
        Lead = @"^\W*(?:(?:so|and|ok(?:ay)?|then|hey|um+|wait|also|btw|right)[,\s]+)*",
        End = @"\s*[?.!]*\s*$";

    private static readonly Regex
        // "What is in jan?", "whats tmr", "What is happening on friday"
        OnDays = new(Lead + @"(?:what(?:['’]?s|\s+is|\s+are)|whats)\s+(?<on>(?:(?:on|in|happening|planned|scheduled|going\s+on|there|up|coming\s+up|booked)\s+)*)(?:(?:on|in|for|during)\s+)?(?<d>" + Span + ")" + End, Loose),
        // "any appointments in jan", "do i have anything on friday"
        AnyOn = new(Lead + @"(?:(?:do\s+i\s+have|have\s+i\s+got|is\s+there|are\s+there|got|is(?=\s+anything\s+(?:on|planned|scheduled|happening|going\s+on|booked)\b))\s+)?any(?:thing|\s+(?:appointments?|plans?|events?|classes|lectures?|meetings?|things?|stuff))(?:\s+(?:on|planned|scheduled|happening|going\s+on|booked))?\s+(?:(?:on|in|for|during)\s+)?(?<d>" + Span + @")(?:\s*,?\s+or\s+(?:can|could|may)\s+i\b[^?]*)?" + End, Loose),
        // "What is still due this week?", "How many deadlines are due this week?", "What is due before October?"
        Due = new(Lead + @"(?:what|which\s+(?:tasks?|deadlines?|assignments?|things?|ones?)|how\s+many\s+(?:tasks?|deadlines?|assignments?|things?))(?:['’]?s|\s+is|\s+are|\s+do\s+i\s+have)?\s+(?:else\s+)?(?:(?:is|are)\s+)?(?:still\s+)?(?:due|to\s+(?:hand|turn)\s+in|to\s+submit)(?:\s+(?:before|by)\s+(?<b>" + Span + @")|\s+(?:(?:on|in|for|during)\s+)?(?<d>" + Span + "))?" + End, Loose),
        Deadlines = new(Lead + @"(?:what\s+else\s+has\s+a\s+deadline|(?:what|which)\s+deadlines?\s+(?:do\s+i\s+have|are\s+(?:there|coming\s+up|left)|have\s+i\s+got))(?:\s+(?:(?:on|in|for|during)\s+)?(?<d>" + Span + "))?" + End, Loose),
        // "Would breakfast on Friday at 10 clash with anything?": whether that hour is free
        WouldClash = new(Lead + @"would\s+(?:an?\s+|the\s+|my\s+)?(?<x>[^?]{2,40}?)\s+(?:on\s+)?(?<d>" + Span + @")\s+(?:at|from)\s+(?<t>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\.?)?|noon|midday)\s+(?:clash|overlap|collide|conflict)\s+with\s+(?:anything|something|any\s+of\s+(?:it|them|that))" + End, Loose),
        Known = new(@"^\W*(?:what\s+is\s+on|what\s+do\s+i\s+have|what\s+is\s+due|what\s+is\s+still\s+to\s+do|what\s+comes\s+first|am\s+i\s+free|which\s+day\s+is\s+(?:the\s+)?busiest|which\s+is\s+due\s+first)\b", Loose),
        MonthOnly = new("^" + Mon + "$", Loose), Dated = new(@"^(?:the\s+)?(?<n>\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?(?<m>" + Mon + ")$|^(?<m>" + Mon + @")\s+(?<n>\d{1,2})(?:st|nd|rd|th)?$", Loose),
        ByDay = new("^(?:" + Wd + Part + @"?|\d)", Loose),
        // "Which day is free this week?", "When am I free this week, all day?", "Which day this week am I completely free?": the days with nothing on them (12-27)
        FreeDays = new(Lead + @"(?:(?:which|what)\s+(?:day|days|dates?)\s+(?:(?:is|are|am\s+i|do\s+i\s+have|have\s+i\s+got)\s+(?:completely\s+|totally\s+|all\s+|really\s+|actually\s+)?(?:free|empty|clear|open)\s+(?:(?:in|for|of|on)\s+)?(?<d>" + Span + @")|(?:(?:in|for|of)\s+)?(?<d>" + Span + @")\s+(?:is|are|am\s+i|do\s+i\s+have|have\s+i\s+got|has|have)\s+(?:completely\s+|totally\s+|all\s+|really\s+|actually\s+)?(?:free|empty|clear|open|nothing(?:\s+(?:on|at\s+all))?))|when\s+am\s+i\s+free\s+(?:(?:in|for|on)\s+)?(?<d>(?:this|next)\s+week)(?=[,\s]*(?:(?:for\s+)?(?:the\s+)?(?:all|whole|entire|full)\s+day)?\s*\??$))(?:[,\s]*(?:(?:for\s+)?(?:the\s+)?(?:all|whole|entire|full)\s+day|at\s+all|completely))?" + End, Loose),
        KnownFree = new(@"^\W*which\s+days\s+(?:this|next)\s+week\s+are\s+free\s*\?*$", Loose),
        // "What is free tonight after 7:30 pm?", "What are the new times of A&E night?", "Am I free tomorrow afternoon after 4?"
        FreeAfter = new(@"^\W*what\s+is\s+(?:free|left)\s+(?<d>.{3,30}?)\s+after\s+(?<t>[^?]{1,12})\?*$", Loose),
        // "what am i doing after 4 next weds"
        OnAfter = new(@"^\W*what(?:\s+am\s+i\s+(?:doing|up\s+to)|\s+do\s+i\s+have(?:\s+on)?|\s+have\s+i\s+got(?:\s+on)?|(?:['’]?s|\s+is)\s+(?:on|happening|planned|there))\s+(?<w>after|before)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?)\s+(?:on\s+)?(?<d>" + Span + @")\s*\?*$", Loose),
        NewTimes = new(@"^\W*what\s+(?:are|is)\s+(?:the\s+)?(?:new|current|updated)\s+(?:times?|hours?|dates?|days?)\s+(?:of|for)\s+(?<x>[^?]{2,60}?)(?:\s+now)?\?*$", Loose),
        HalfAfter = new(@"^(?<a>\W*am\s+i\s+free\s+.{2,20}?)\s+(?<p>morning|afternoon|evening|night)\s+(?<w>after|before|from|until)\s+(?<h>\d{1,2}(?:[:.]\d{2})?)(?<r>[^?\d]{0,4})\?*$", Loose),
        // 「练演讲和英语演讲比赛之间隔多久？」, 「写读后感会撞吗？」, 「今天晚上到周五晚上哪天有空？」
        BetweenZh = new(@"之间(?:还)?(?:隔着?|间隔|相隔|相差|差|空)(?:了)?多(?:久|长时间|少时间|长)", RegexOptions.CultureInvariant),
        WillHitZh = new(@"(?<=点(?:半|一刻|三刻|\d{1,2}分?)?.{1,20})(?:会不会撞|会撞吗|撞不撞|会撞车吗|冲不冲突)\s*[？?]*$", RegexOptions.CultureInvariant),
        EveningsZh = new(@"^(?<a>今天|今|明天|明|后天|(?:这|下)?(?:周|星期|礼拜)[一二三四五六日天])(?:晚上|晚)到(?<b>今天|明天|明|后天|(?:这|下)?(?:周|星期|礼拜)[一二三四五六日天])(?:晚上|晚)[，, ]?哪一?(?:天|晚)(?:晚上)?(?=有空|没事|没安排|空着|是空的)", RegexOptions.CultureInvariant),
        // 「明天晚上七点到九点写语文读后感跟别的有冲突吗？」, "Would Netball clash with gym class on Friday from 5 to 6?": whether those hours are free (12-27)
        HoursHitZh = new(@"^(?<w>(?:今天|明天|后天|大后天|(?:这|本|下)?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}月\d{1,2}[日号])(?:早上|上午|中午|下午|傍晚|晚上)?\s*从?(?:\d{1,2}[:：]\d{2}|[一二两三四五六七八九十\d]{1,3}点(?:半|一刻|三刻|\d{1,2}分?)?)(?:到|至|-)(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}[:：]\d{2}|[一二两三四五六七八九十\d]{1,3}点(?:半|一刻|三刻|\d{1,2}分?)?))[^，,。？?]{1,20}?(?:跟别的|和别的)?(?:会有冲突|有冲突|会冲突|会撞)吗\s*[？?]*$", RegexOptions.CultureInvariant),
        ClashNew = new(Lead + @"would\s+(?<a>[^?]{2,40}?)\s+(?:clash|overlap|collide|conflict)\s+with\s+(?:an?\s+|the\s+|my\s+)?(?<x>[^?]{2,40}?)\s+(?:on\s+)?(?<d>" + Span + @")\s+from\s+(?<t>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\.?)?)\s+(?:to|till|until)\s+(?<u>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\.?)?)" + End, Loose),
        // 「后面一个礼拜哪天最挤？」
        Busiest = new(@"^(?<d>[^，,。？?]{2,14}?)(?:里|中|内|之中)?哪一?天(?:的)?(?<w>(?:事情?|安排|活动|东西|课)?(?:最挤|最满|最紧张|最紧|最累|最多|最忙|排得最满|最不闲|最赶))(?:啊|呀|呢|的)?\s*[？?]*$", RegexOptions.CultureInvariant),
        Ahead = new(@"^(?:后面|往后|未来|之后|接下去|接下来)(?:的|这)?(?:一?个?(?:礼拜|星期|周)|[七7]天)$", RegexOptions.CultureInvariant),
        // 「周日白天有空吗？」: the whole day
        ByDaylight = new(@"白天(?=(?:是不是|应该|还)?(?:有空|空吗|空不空|空着|有没有空|没事|有事吗|有没有事|有安排吗|有什么安排))", RegexOptions.CultureInvariant),
        // 「十一月之前要交什么？」: before its first day
        BeforeMonth = new(@"(?<m>[一二三四五六七八九十]{1,2}|\d{1,2})月份?(?:之前|以前|前)(?=.{0,8}(?:要交|截止|到期|要做完?|交什么))", RegexOptions.CultureInvariant),
        KnownZh = new("有什么安排|有啥安排|有空吗|有没有空|之前要交什么|要交什么|还有什么没做|最早的是什么|哪天(?:事最多|最忙)", RegexOptions.CultureInvariant);

    private static readonly string[] Months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"],
        Weekdays = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    /// <summary>The question in the sentence the program answers by itself; null when it is none of these.</summary>
    /// <param name="names">What stands in the calendar: "Would Motorbike service on Friday at 3 pm clash with anything?" is asked of a thing that is there, and is answered as it stands.</param>
    public static string? Of(string sentence, IReadOnlyCollection<string>? names = null)
    {
        var s = sentence.Trim();
        if (s.Length is < 4 or > 90 || s.Contains('\n')) return null;
        return s.Any(SearchTerms.IsCjk) ? OfChinese(s) : OfEnglish(s, names ?? []);
    }

    /// <summary>A question about the days or about what is due: one of those above, or one the program knows as it stands.</summary>
    public static bool Knows(string sentence) => Of(sentence) is not null || Known.IsMatch(sentence) || KnownZh.IsMatch(sentence);

    private static string? OfEnglish(string s, IReadOnlyCollection<string> names)
    {
        if (OnDays.Match(s) is { Success: true } on)
        {
            // "what is today" asks for the date
            if (on.Groups["on"].Length == 0 && Regex.IsMatch(on.Groups["d"].Value, "^today$", Loose) && !Regex.IsMatch(s, @"\b(?:on|in|for)\s+today", Loose)) return null;
            return "What is on " + Days(on.Groups["d"].Value) + "?";
        }

        if (AnyOn.Match(s) is { Success: true } any) return "What is on " + Days(any.Groups["d"].Value) + "?";
        if (Due.Match(s) is not { Success: true } due) due = Deadlines.Match(s);
        if (due.Success)
        {
            if (due.Groups["b"].Success) return "What is due before " + (MonthOnly.IsMatch(due.Groups["b"].Value.Trim()) ? "1 " + Month(due.Groups["b"].Value) : Days(due.Groups["b"].Value, bare: true)) + "?";
            return due.Groups["d"].Success ? "What is due " + Days(due.Groups["d"].Value, onDay: true) + "?" : "What is still to do?";
        }

        if (ClashNew.Match(s) is { Success: true } hits && hits.Groups["x"].Value.Trim() is var newer && !names.Any(n => n.Length > 1 && (n.Contains(newer, StringComparison.OrdinalIgnoreCase) || newer.Contains(n, StringComparison.OrdinalIgnoreCase)))) return $"Am I free {Days(hits.Groups["d"].Value, onDay: true)} from {hits.Groups["t"].Value.Trim()} to {hits.Groups["u"].Value.Trim()}?";
        if (!KnownFree.IsMatch(s) && FreeDays.Match(s) is { Success: true } freeDays) return "Which days " + Days(freeDays.Groups["d"].Value) + " are free?";
        if (FreeAfter.Match(s) is { Success: true } left) return "What is on " + Days(left.Groups["d"].Value) + " after " + left.Groups["t"].Value.Trim() + "?";
        if (OnAfter.Match(s) is { Success: true } behind) return "What is on " + Days(behind.Groups["d"].Value) + " " + behind.Groups["w"].Value.ToLowerInvariant() + " " + behind.Groups["h"].Value.Trim() + "?";
        if (NewTimes.Match(s) is { Success: true } times) return "When is " + times.Groups["x"].Value.Trim() + "?";
        if (HalfAfter.Match(s) is { Success: true } half) return half.Groups["a"].Value + " " + half.Groups["w"].Value + " " + half.Groups["h"].Value + (half.Groups["p"].Value.Equals("morning", StringComparison.OrdinalIgnoreCase) ? " am?" : " pm?");
        if (WouldClash.Match(s) is { Success: true } would && would.Groups["x"].Value.Trim() is var thing && !names.Any(n => n.Length > 1 && (n.Contains(thing, StringComparison.OrdinalIgnoreCase) || thing.Contains(n, StringComparison.OrdinalIgnoreCase)))) return "Am I free " + Days(would.Groups["d"].Value, onDay: true) + " at " + would.Groups["t"].Value.Trim() + "?";
        return null;
    }

    private static string? OfChinese(string s)
    {
        var asWritten = s;
        if (Busiest.Match(s) is { Success: true } busiest && busiest.Groups["d"].Value.Trim() is { Length: > 0 } span)
        {
            // 「这周哪天最忙？」 is known as it stands
            if (Ahead.IsMatch(span)) return "接下来一个礼拜哪天事最多？";
            return busiest.Groups["w"].Value is "最忙" or "事最多" ? null : span + "哪天最忙？";
        }

        // 「剪头发改到下星期五下午4点半会撞吗？」 asks what would be if it were moved
        s = EveningsZh.Replace(System.Text.RegularExpressions.Regex.IsMatch(s, "(?:改|挪|移|换|调|推|提前?|延)[到成至]") ? BetweenZh.Replace(s, "之间有多长时间") : WillHitZh.Replace(BetweenZh.Replace(s, "之间有多长时间"), "跟别的有冲突吗？"), m => $"{(m.Groups["a"].Value.TrimEnd('天') is "今" ? "今天" : m.Groups["a"].Value.TrimEnd('天') is "明" ? "明天" : m.Groups["a"].Value)}到{(m.Groups["b"].Value is "明" ? "明天" : m.Groups["b"].Value)}哪天晚上");
        s = HoursHitZh.Replace(s, "${w}有空吗？");
        var t = BeforeMonth.Replace(ByDaylight.Replace(s, string.Empty), m => Number(m.Groups["m"].Value) + "月1日之前");
        return t == asWritten ? null : t;
    }

    private static int Number(string month) => int.TryParse(month, out var n) ? n : month switch { "十" => 10, "十一" => 11, "十二" => 12, _ => "一二三四五六七八九".IndexOf(month, StringComparison.Ordinal) + 1 };

    private static string Month(string word) => Months.First(m => m.StartsWith(word.Trim()[..3], StringComparison.OrdinalIgnoreCase));

    /// <summary>The day or the days in the spelling the program reads: "tmr" is tomorrow, "jan" in January, "fri" Friday, "oct 4" 4 October.</summary>
    private static string Days(string words, bool onDay = false, bool bare = false)
    {
        var d = Regex.Replace(words.Trim().ToLowerInvariant(), @"\s+", " ");
        d = Regex.Replace(d, @"\btmrw?\b", "tomorrow");
        if (Dated.Match(d) is { Success: true } dated) return (onDay ? "on " : string.Empty) + dated.Groups["n"].Value + " " + Month(dated.Groups["m"].Value);
        if (MonthOnly.IsMatch(d)) return (bare ? string.Empty : "in ") + Month(d);
        d = Regex.Replace(d, @"\b" + Wd + @"\b", m => Weekdays.First(w => w.StartsWith(m.Value[..3], StringComparison.OrdinalIgnoreCase)), Loose);
        d = Regex.Replace(d, @"\b" + Mon + @"\b", m => Month(m.Value), Loose);
        if (!bare && Regex.IsMatch(d, @"^the\s+(?:week\s+of|next\s)", Loose)) return "in " + d;
        return onDay && ByDay.IsMatch(d) ? "on " + d : d;
    }
}
