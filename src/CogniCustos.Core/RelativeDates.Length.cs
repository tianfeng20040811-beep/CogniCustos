using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, own tries: "meeting tomorrow at 3pm for 2 hours", 「明天下午三点开会两个小时」. Of 28 ways to say how long a thing takes none was read: the entry was one hour long, "the end time is a
/// guess", and the two hours stood in its name. How long it takes is its end, so the sentence is read as "meeting tomorrow at 3pm to 5pm", by whichever model and by the rules without one.
/// Not a length: "in 2 hours", 「提前半小时」, 「推迟两个小时」, "30 minutes to get there", 「学了三个小时」.
/// </summary>
public static partial class RelativeDates
{
    private const string LongNumberZh = @"(?:\d{1,3}(?:\.\d)?|[一二两俩三四五六七八九十]{1,3})";

    internal const string LongZh = "(?<l>(?<![第\\d.一二两三四五六七八九十])(?:" + LongNumberZh + @"\s*个?\s*半?\s*(?:小时|钟头)(?:零?" + LongNumberZh + @"分钟?|半)?|半\s*个?\s*(?:小时|钟头)|" + LongNumberZh + @"\s*分钟|[一两三]\s*刻钟))";

    private const string LongNumberEn = @"(?:\d{1,3}(?:\.\d{1,2})?|an?|one|two|three|four|five|six|seven|eight|ten|a\s+couple\s+of)";

    internal const string LongEn = @"(?<l>(?<![\d.:])\b(?:" + LongNumberEn + @"(?:\s+and\s+a\s+half)?[\s-]*(?:hours?|hrs?|h)\b(?:\s+and\s+a\s+half\b|\s*(?:and\s+)?\d{1,2}\s*(?:minutes?|mins?|m)\b)?|\d{1,2}\s*h\s*\d{2}\b|half\s+an?\s+hour\b"
        + @"|(?:\d{1,3}|fifteen|twenty|thirty|forty|forty[\s-]five|fifty|sixty|ninety)[\s-]*(?:minutes?|mins?)\b))";

    private const string AboutEn = @"(?:(?:about|around|roughly|approximately|approx\.?|at\s+least|up\s+to|maybe|only|just|probably|like)\s+)*";

    // what stands behind it makes it something else: "2 hours before", "30 minutes to get there", 「两小时后」, 「半小时的路程」
    private const string NotSoZh = @"(?!\s*(?:左右|多)?(?:之?[前后內内]|以[前后内]|里|的?(?:路程?|车程)|一次|才?(?:能)?到(?![十\d])|就(?:到|开始|要)|过去|多?没|没))",
        NotSoEn = @"(?!\s+(?:before|after|later|earlier|ago|away|early|late|shorter|longer|sooner|less|more|extra|back(?!\s+to)|forward|ahead|from\s+now|in\s+advance|prior|every|each|per|to\s+(?:get|go|reach|arrive|walk|drive|come|be)|by\s+(?:bus|car|train|foot|bike)|walk|drive|ride|of\s+(?:travel|driving|walking))\b)";

    private static readonly Regex
        // 「…，两个小时」, 「…，大概要开一个半小时」, 「（90分钟）」: a clause of its own
        LongClauseZh = new(@"[，,。；;、\s（(]+(?:(?:大概|大约|差不多|估计|预计|可能|应该|全程|一共|总共|共|约|时长|时间|长度|持续|需要|要|得|会|是|为|有|就|用|只|每次|进行|开|上|打|学|写|做|复习|练|跑|玩|看|聊|谈|讲|考|待|训练|排练|自习|占用?|[:：])\s*){0,5}"
            + LongZh + NotSoZh + @"(?:左右|吧|的样子|整|以内|就?够了?|就(?:行|好|可以)|差不多|呢|啊)*[）)]?(?=[，,。；;！!\s]|$)", RegexOptions.CultureInvariant),
        // 「给我留两个小时写演讲稿」, 「空出半小时来复习」
        KeepsZh = new(@"(?:请|麻烦你?|帮我|给我|替我|我(?:要|想|打算|得)?|再)*(?:预?留(?:出)?|空(?:出|着)?|腾(?:出)?|抽(?:出)?|安排|拿(?:出)?|花|用)(?:上|个|给我)?\s*" + LongZh + NotSoZh + @"(?:左右)?(?:的?时间)?(?:来|去|给|用来|用于)?", RegexOptions.CultureInvariant),
        // 「两个小时的会」, 「半小时的面试」
        LongOfZh = new(LongZh + @"(?:左右)?的(?!路|车程)", RegexOptions.CultureInvariant),
        // 「开会两个小时」, 「学三个小时数据库」
        LongInZh = new(@"(?<=[\p{IsCJKUnifiedIdeographs}A-Za-z)）])(?<!推|[往向][后前][放错]|提前|提早|推迟|推后|延后|延迟|延长|缩短|顺延|延|拖|挪|移|调|缓|等|晚|早|迟|往后|往前|后移|前移|赶|靠|压|砍|减|增|加|多给|再给|每|隔|过|还有|还剩|剩下|剩|不到|了|已经|走|走路|坐车|开车|车程|路程|路上|过去|通勤|耽误|第|近|前|后|到|在|多|少|快|慢|走要|车要|路要)"
            + LongZh + NotSoZh + @"(?:左右|吧|的样子|整)*", RegexOptions.CultureInvariant),
        // ", it lasts an hour and a half", ", should take about 2 hours"
        LongClauseEn = new(@"\s*[,;.]?\s*(?:\b(?:and|so)\s+)?(?:\b(?:it|that|this|which|they)\s*)?(?:(?:['’](?:s|ll)|\b(?:should|will|would|might|may|can|is\s+going\s+to))\s+)?(?:\b(?:probably|usually|only|normally)\s+)?(?:\b(?:lasts?|takes?|be|is|was|runs?(?:\s+for)?|goes\s+on(?:\s+for)?|last\s+for|lasts\s+for|lasting|taking)\s+|(?<=['’]s\s))"
            + @"(?:for\s+)?" + AboutEn + LongEn + @"(?:\s+long\b|\s+or\s+so\b|\s+in\s+total\b)?" + NotSoEn, Loose),
        // "for 2 hours", "for about an hour"
        LongForEn = new(@"\s*,?\s*\bfor\s+" + AboutEn + @"(?:the\s+)?" + LongEn + @"(?:\s+or\s+so\b|\s+straight\b|\s+in\s+total\b)?" + NotSoEn, Loose),
        // ", 2 hours", "(2h)", "3pm 2 hours"
        LongAsideEn = new(@"(?:\s*[,;–-]\s*|\s*\(\s*|(?<=\d\s*[ap]\.?m\.?|:\d\d)\s+)(?:duration:?\s+)?" + AboutEn + LongEn + @"(?:\s+long\b|\s+or\s+so\b|\s+in\s+total\b)?\s*\)?(?=\s*(?:[,.;!]|$))", Loose),
        // "block 2 hours tomorrow from 10am for the speech draft", "put 2 hours of revision on Friday"
        KeepsEn = new(@"(?<lead>^|[,;.]\s*|\b(?:and|then|ok(?:ay)?|please|to|so)\s+)(?:(?:can|could)\s+you\s+|I\s+(?:want|need|would\s+like|['’]?d\s+like|plan)\s+(?:to\s+)?|let['’]?s\s+)*(?<verb>block|put|set\s+aside|reserve|schedule|book|keep|spend|plan|add|allow|give\s+me|give|need|want|have)(?:\s+(?:in|off|out|aside|me|down))?\s+"
            + AboutEn + LongEn + @"(?:\s+(?:free|aside|off))?" + NotSoEn + @"(?<of>\s+(?:of|on|at|with|to|for)\s+(?:the\s+|my\s+|our\s+)?)?", Loose),
        // "2 hours of revision on Saturday"
        LongOfEn = new(@"^\s*" + AboutEn + LongEn + @"\s+(?:of|for)\s+(?:the\s+|my\s+)?(?=[a-z])", Loose),
        // "a 2-hour meeting", "a half-hour call", "2 hr lab"
        LongWhatEn = new(@"\b(?<art>an?\s+)?(?<l>(?:\d{1,3}(?:\.\d)?|one|two|three|four|five|half|fifteen|thirty|forty-five|ninety|one-and-a-half|two-and-a-half)[\s-]+(?:hours?|hrs?|minutes?|mins?))(?:[\s-]long)?\s+(?=[a-z])" +
            @"(?!(?:before|after|later|earlier|ago|away|early|late|ahead|from|in|prior|every|each|per|to|by|and|or|on|at|of|for|with|free|break|notice|delay|now|then|until|till|left|between|extension|long)\b)", Loose);

    private static readonly Regex
        LongHourZh = new(@"(?<![\d:：.第一二三四五六七八九十])(?<half>" + SpokenTimes.Period + @")?\s*(?:(?<h>\d{1,2}|[零一二两三四五六七八九十]{1,3})\s*[点點](?<m>半|钟|整|[0-5]?\d分?|一刻|三刻|[一二三四五]?十[一二三四五六七八九]?分?)?|(?<h>[01]?\d|2[0-3])[:：](?<m>[0-5]\d))", RegexOptions.CultureInvariant),
        LongHourEn = new(@"(?<![\d:.])(?:(?<h>\d{1,2})(?:[:.](?<m>[0-5]\d))?\s*(?<half>[ap]\.?m\b\.?)|(?<h>[01]?\d|2[0-3]):(?<m>[0-5]\d)|\b(?:at|from|around|about|say)\s+(?<h>1[0-2]|[1-9])(?:\s+o['’]?clock)?(?![\d:.]|\s*(?:[ap]\.?m\b|%|st\b|nd\b|rd\b|th\b|hours?\b|hrs?\b|minutes?\b|mins?\b|h\b))|(?<noon>\bnoon\b|\bmidday\b))", Loose),
        // the hour has an end of its own already, or it is what a thing is due by
        LongEndsZh = new(@"^\s*(?:左右)?\s*(?:到|至|-|–|—|~|～)\s*(?:" + SpokenTimes.Period + @")?\s*(?:\d|[一二两三四五六七八九十])|^\s*(?:之前|以前|前|截止|之后|以后)", RegexOptions.CultureInvariant),
        LongEndsEn = new(@"^\s*(?:to|till|until|through|-|–|—|~)\s*\d", Loose),
        LongDueEn = new(@"\b(?:by|before|until|till|due|after|to)\s*(?:at\s*)?$", Loose),
        KeptFor = new(@"(?<lead>^|\b(?:and|then|ok(?:ay)?|please|to|so)\s+)add\s+(?<when>[^,;]*?\d[^,;]*?)\s+(?:for|to\s+(?:do|work\s+on|finish|write|prepare))\s+(?:the\s+|my\s+|our\s+)?(?<x>[a-z][^,.;]{1,60}?)\s*[.!]*$", Loose),
        HalfWordEn = new(@"\b(?<w>morning|afternoon|evening|tonight|night)\b", Loose);

    private static readonly Regex Labelled = new(@"(?:\b(?:duration|length|tempoh(?:\s+masa)?)\b|时长|持续时间|时间长度|历时|为时)(?:\s*[(（][^)）\n]{0,20}[)）])?\s*(?:[:：=]|\bis\b|为|是)?\s*(?:about|around|约|大约|共)?\s*(?:" + LongEn + "|" + LongZh + ")", Loose);

    /// <summary>"Duration: 90 minutes", 「时长：两小时」 in a notice: the minutes; 0 when the line has no such label. "Arrive 15 minutes early" is none.</summary>
    internal static int LengthLabelled(string line) => Labelled.Match(line) is { Success: true } m ? LongIn(m.Groups["l"].Value) : 0;

    /// <summary>How many minutes the words mean; 0 when they say none.</summary>
    internal static int LongIn(string words)
    {
        var w = words.Trim().ToLowerInvariant();
        if (w.Any(SearchTerms.IsCjk))
        {
            w = Regex.Replace(w, @"\s+", string.Empty);
            if (Regex.Match(w, "^([一两二三])刻钟$") is { Success: true } q) return (SpokenTimes.NumberIn(q.Groups[1].Value) ?? 0) * 15;
            if (Regex.Match(w, @"^(.+?)分钟$") is { Success: true } only && !w.Contains("小时", StringComparison.Ordinal) && !w.Contains("钟头", StringComparison.Ordinal)) return NumberZh(only.Groups[1].Value) is { } n ? (int)n : 0;
            if (Regex.Match(w, @"^(?<n>.*?)个?(?<half>半)?个?(?:小时|钟头)(?<rest>.*)$") is not { Success: true } h) return 0;
            var number = h.Groups["n"].Value.TrimEnd('个');
            var hours = number.Length == 0 ? 0 : NumberZh(number) ?? 0;
            var more = h.Groups["rest"].Value is { Length: > 0 } rest ? rest == "半" ? 30 : NumberZh(rest.Trim('零', '分', '钟')) ?? 0 : 0;
            return (int)Math.Round(hours * 60) + (h.Groups["half"].Success ? 30 : 0) + (int)more;
        }

        if (Regex.IsMatch(w, @"^half\b", RegexOptions.CultureInvariant)) return 30;
        if (Regex.Match(w, @"^(\d{1,2})\s*h\s*(\d{2})$") is { Success: true } short1) return int.Parse(short1.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(short1.Groups[2].Value, CultureInfo.InvariantCulture);
        var andHalf = Regex.IsMatch(w, @"and[\s-]a[\s-]half", RegexOptions.CultureInvariant);
        w = Regex.Replace(w, @"[\s-]*and[\s-]a[\s-]half", string.Empty);
        if (Regex.Match(w, @"^(?<n>[\d.]+|[a-z]+(?:[\s-](?!hour|hr|min|h\b)[a-z]+)*)[\s-]*(?<u>h|hours?|hrs?|m|minutes?|mins?)(?:\s*(?:and\s+)?(?<m>\d{1,2})\s*m\w*)?$") is not { Success: true } e) return 0;
        var count = double.TryParse(e.Groups["n"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d
            : Regex.Replace(e.Groups["n"].Value, @"[\s-]+", " ") switch { "a" or "an" => 1, "a couple of" => 2, "fifteen" => 15, "twenty" => 20, "thirty" => 30, "forty" => 40, "forty five" => 45, "fifty" => 50, "sixty" => 60, "ninety" => 90, var t => Count(t) };
        var minutes = e.Groups["u"].Value[0] == 'm';
        return (int)Math.Round(count * (minutes ? 1 : 60)) + (andHalf ? 30 : 0) + (e.Groups["m"].Success ? int.Parse(e.Groups["m"].Value, CultureInfo.InvariantCulture) : 0);

        static double? NumberZh(string text) => double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : SpokenTimes.NumberIn(text == "俩" ? "两" : text);
    }

    /// <summary>「路上要半个小时」, "the bus takes 40 minutes": the way there, not the thing itself.</summary>
    private static bool OnTheWay(string said, int at)
    {
        var from = said.LastIndexOfAny(['，', ',', '。', ';', '；', '(', '（'], Math.Max(0, at - 1)) + 1;
        return Way.IsMatch(said[from..at]);
    }

    private static readonly Regex Way = new(@"路上|路程|车程|过去|赶过|坐车|开车|走路|步行|骑车|地铁|公交|打车|通勤|来回|\b(?:walk|walking|drive|driving(?!\s+(?:lessons?|practi[cs]e|tests?|class(?:es)?|exams?|school|course|theory|licen[cs]e|instructor)\b)|bus|train|taxi|ride|travel|travelling|commute|journey|way|get\s+there)\b", Loose);

    private readonly record struct Long(int At, int Length, int Minutes, string Put, bool Keeps);

    /// <summary>The first place where the sentence says how long something takes.</summary>
    private static Long? LongAt(string said, int from)
    {
        var english = !said.Any(SearchTerms.IsCjk);
        var found = new List<Long>();
        void Take(Regex form, Func<Match, string> put, bool keeps = false)
        {
            for (var m = form.Match(said, from); m.Success; m = m.NextMatch())
                if (LongIn(m.Groups["l"].Value) is >= 5 and <= 14 * 60 and var minutes && !OnTheWay(said, m.Groups["l"].Index))
                {
                    found.Add(new Long(m.Index, m.Length, minutes, put(m), keeps));
                    break;
                }
        }

        if (english)
        {
            Take(KeepsEn, m => m.Groups["lead"].Value + "add ", true);
            Take(LongOfEn, _ => "add ", true);
            Take(LongClauseEn, _ => string.Empty);
            Take(LongForEn, _ => string.Empty);
            Take(LongAsideEn, _ => string.Empty);
            Take(LongWhatEn, m => m.Groups["art"].Success ? "a " : string.Empty);
        }
        else
        {
            Take(KeepsZh, _ => "加一个", true);
            Take(LongClauseZh, _ => string.Empty);
            Take(LongOfZh, _ => string.Empty);
            Take(LongInZh, _ => string.Empty);
        }

        return found.Count == 0 ? null : found.OrderBy(f => f.At).ThenByDescending(f => f.Length).First();
    }

    private readonly record struct LongHour(int At, int Length, int Minutes, bool Half);

    /// <summary>The hours of the sentence that a length can belong to, in minutes; without a half of the day as the face of the clock has them.</summary>
    private static List<LongHour> LongHours(string said)
    {
        var english = !said.Any(SearchTerms.IsCjk);
        var hours = new List<LongHour>();
        var halves = HalfWordEn.Matches(said).Select(m => m.Groups["w"].Value.ToLowerInvariant()).Distinct().ToList();
        foreach (Match m in (english ? LongHourEn : LongHourZh).Matches(said))
        {
            var h = m.Groups["noon"].Success ? 12 : SpokenTimes.NumberIn(m.Groups["h"].Value) ?? -1;
            var minute = m.Groups["m"].Value switch { "" or "钟" or "整" => 0, "半" => 30, "一刻" => 15, "三刻" => 45, var t => SpokenTimes.NumberIn(t.TrimEnd('分')) ?? 0 };
            if (h is < 0 or > 23) continue;
            var half = m.Groups["half"].Value;
            bool? late = english ? half.Length > 0 ? half[0] is 'p' or 'P' : m.Groups["noon"].Success ? true
                    : h <= 12 && !m.Groups["m"].Success && halves is [var one] ? one switch { "morning" => h == 12, "tonight" or "night" => h is >= 5 and <= 11, _ => true } : null
                : half.Length == 0 ? null : SpokenTimes.PlainPeriod(half) switch { "凌晨" or "早上" or "早晨" or "上午" => h == 12, "中午" => h is 12 or 1 or 2, _ => true };
            if (h > 12 || h == 0 || late is null && english && m.Groups["m"].Success && half.Length == 0 && m.Value.Contains(':') && h >= 10 && m.Value.TrimStart().Length == 5) hours.Add(new LongHour(m.Index, m.Length, h * 60 + minute, true));
            else if (late is { } pm) hours.Add(new LongHour(m.Index, m.Length, (h % 12 + (pm ? 12 : 0)) * 60 + minute, true));
            else hours.Add(new LongHour(m.Index, m.Length, h * 60 + minute, false));
        }

        return hours;
    }

    /// <summary>The sentence with the end of a thing in it, where it says how long the thing takes.</summary>
    internal static string WithLength(string said)
    {
        if (said.Length is < 6 or > 300 || said.Contains('\n')) return said;
        var from = 0;
        for (var i = 0; i < 4 && LongAt(said, from) is { } l; i++)
        {
            var hours = LongHours(said).Where(h => h.At + h.Length <= l.At || h.At >= l.At + l.Length).ToList();
            // "2-hour lab on Monday at 9am and a 1-hour tutorial at 2pm": the hour of the same clause, else the one before it
            var clause = (From: ClauseEdge.Matches(said[..l.At]).Select(m => m.Index + m.Length).DefaultIfEmpty(0).Last(), To: ClauseEdge.Match(said, Math.Min(said.Length, l.At + l.Length)) is { Success: true } edge ? edge.Index : said.Length);
            var beside = hours.Where(h => h.At >= clause.From && h.At < clause.To).ToList();
            if (beside.Count == 0) beside = hours;
            var hour = beside.LastOrDefault(h => h.At + h.Length <= l.At) is { Length: > 0 } before ? before : beside.FirstOrDefault(h => h.At >= l.At + l.Length);
            if (hour.Length == 0) return said;
            var english = !said.Any(SearchTerms.IsCjk);
            var behind = said[(hour.At + hour.Length)..];
            if (english ? LongEndsEn.IsMatch(behind) || LongDueEn.IsMatch(said[..hour.At]) : LongEndsZh.IsMatch(behind) || Regex.IsMatch(said[..hour.At], @"(?:到|至|截止(?:时间)?(?:是|为|到)?)\s*$"))
            {
                from = l.At + l.Length;
                continue;
            }

            if (!english && l.Keeps) l = l with { Put = string.Empty };   // with an hour in it the sentence is one to put down as it stands

            // 「明晚十一点」: the day is in the word for the half of the day
            var span = (!english && Regex.Match(said[hour.At..], "^\\s*([今明])(?=[早晚])") is { Success: true } day ? day.Groups[1].Value + "天" : string.Empty) + Span(hour, l.Minutes, english);
            var (first, second) = hour.At < l.At ? ((hour.At, hour.Length, span), (l.At, l.Length, l.Put)) : ((l.At, l.Length, l.Put), (hour.At, hour.Length, span));
            var middle = said[(first.At + first.Length)..second.At];
            var head = said[..first.At] + first.Item3;
            said = Tidy(head + middle + second.Item3 + said[(second.At + second.Length)..], english);
            // "block 2 hours tomorrow from 10am for the speech draft": what it is for is what it is called
            if (english && l.Keeps) said = KeptFor.Replace(said, "${lead}add ${x} ${when}");
            from = Math.Min(said.Length, hour.At < l.At ? head.Length : head.Length + middle.Length + span.Length);
        }

        return said;

        static string Tidy(string s, bool english) => english ? Regex.Replace(Regex.Replace(s, @"[ \t]{2,}", " "), @"\s+(?=[,.;!?])|^\s*[,;]\s*", string.Empty).Trim() : Regex.Replace(s, @"[，,]{2,}", "，").Trim('，', ',', ' ');
    }

    private static readonly Regex ClauseEdge = new(@"[，,。；;]|\s(?:and|then|plus)\s|然后|接着|再", Loose);

    /// <summary>「下午3点到下午5点」, "3pm to 5pm"; null when it does not end on the same day or does not last.</summary>
    internal static string? SpanWords(int from, int until, bool english) => until <= from || until > 24 * 60 - 1 ? null : Span(new LongHour(0, 1, from, true), until - from, english);

    private static string Span(LongHour hour, int minutes, bool english)
    {
        var (a, b) = (hour.Minutes, hour.Minutes + minutes);
        if (hour.Half) return english ? $"{Face(a)} to {Face(b)}" : $"{InWords(a)}到{InWords(b)}";
        // "at 11 for 2 hours": past noon, as "11 to 1" is
        if (b > 12 * 60 + 59 && a is >= 7 * 60 and < 12 * 60) return english ? $"{Face(a)} to {Face(b)}" : $"{InWords(a)}到{InWords(b)}";
        if (b >= 13 * 60) b -= 12 * 60;
        return english ? $"from {a / 60}{(a % 60 > 0 ? $":{a % 60:00}" : string.Empty)} to {b / 60}{(b % 60 > 0 ? $":{b % 60:00}" : string.Empty)}"
            : $"{a / 60}点{(a % 60 > 0 ? $"{a % 60}分" : string.Empty)}到{b / 60}点{(b % 60 > 0 ? $"{b % 60}分" : string.Empty)}";

        // with the half of the day: 「09:00到12:00」 may be either half where hours are typed
        static string InWords(int m) => (m / 60 % 24) switch { < 6 => "凌晨", < 12 => "上午", 12 => "中午", < 18 => "下午", _ => "晚上" } + $"{(m / 60 % 12 == 0 ? 12 : m / 60 % 12)}点{(m % 60 > 0 ? $"{m % 60}分" : string.Empty)}";
        static string Face(int m) => $"{(m / 60 % 12 == 0 ? 12 : m / 60 % 12)}{(m % 60 > 0 ? $":{m % 60:00}" : string.Empty)}{(m / 60 % 24 < 12 ? "am" : "pm")}";
    }

    /// <summary>The first length in the words, in minutes; 0 when there is none.</summary>
    internal static int LongSaid(string words) => LongAt(words, 0)?.Minutes ?? 0;

    /// <summary>How long the thing takes, when the sentence says it and no hour, and the sentence without those words: "2 hours of revision on Saturday".</summary>
    internal static (int Minutes, string Without)? LengthAlone(string? sentence)
    {
        var said = (sentence ?? string.Empty).Trim();
        if (said.Length is < 4 or > 200 || said.Contains('\n') || LongHours(said).Count > 0 || LongAt(said, 0) is not { } l) return null;
        var rest = said[..l.At] + l.Put + said[(l.At + l.Length)..];
        return (l.Minutes, Regex.Replace(rest, @"[ \t]{2,}", " ").Trim(' ', '，', ',', ';', '；'));
    }
}
