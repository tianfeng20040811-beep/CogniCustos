using System.Text;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using CogniCustos.Documents;

namespace CogniCustos.Core;

/// <summary>One item pulled from outside (a web page or an inbox file).</summary>
/// <param name="Key">A stable identity for dedupe (Message-ID for mail; URL for a page).</param>
/// <param name="From">Who sent it, when the source knows (mail only).</param>
/// <param name="When">When it arrived, when the source knows.</param>
/// <param name="Mail">The whole mail as read (design 11, F1); null for a page or a plain text file's extras.</param>
/// <param name="AltKey">The key a folder file had before the upgrade (R7): read before means read.</param>
/// <param name="Mailbox">Thunderbird: the mailbox; a folder: the folder's own name.</param>
/// <param name="Folder">Thunderbird: the folder inside the mailbox; a folder source: empty.</param>
public sealed record FetchedItem(string Kind, string Source, string Title, string Text, string? Url = null,
    string Key = "", string? From = null, DateTime? When = null,
    ParsedMail? Mail = null, string? AltKey = null, string? Mailbox = null, string? Folder = null)
{
    /// <summary>Design 44: "imap" for a mail read from an account; null: Thunderbird when there is a folder, else the mail folder.</summary>
    public string? SourceKind { get; init; }

    /// <summary>
    /// Design 44, R7: set when only the head of a mail read before was fetched. The poller asks for the whole mail when it judges
    /// it again; null then means it can no longer be had, and the source has counted it.
    /// </summary>
    public Func<CancellationToken, Task<FetchedItem?>>? Whole { get; init; }
}

/// <summary>A place the poller reads from. Web pages and an inbox folder are enough for v1.</summary>
public interface IInfoSource
{
    string Kind { get; }
    Task<IReadOnlyList<FetchedItem>> FetchAsync(CancellationToken ct);
}

/// <summary>
/// Keyword screening: "important change" is judged by the words in the item, and a date is
/// pulled out when one is written in a plain form (2026-04-06, 4月6日, 04/06).
/// Cheap on purpose: this runs before any model, so it works offline.
/// </summary>
public sealed class InfoKeywords
{
    private static readonly string[] Defaults =
    [
        "考试", "作业", "截止", "deadline", "due", "缴费", "注册", "选课", "成绩", "放假",
        "会议", "讲座", "调课", "补课", "重要", "通知", "变更",
    ];

    /// <summary>
    /// Real mail is mostly advertising; these words mean "nothing to act on", so a message
    /// carrying them is skipped even when it also contains an important-sounding word.
    /// </summary>
    private static readonly string[] Ignored =
    [
        "unsubscribe", "退订", "newsletter", "促销", "优惠", "限时", "coinbase", "tracking update",
        "privacy policy", "cookie", "webinar recording", "verify your account", "sign-in",
        "登录活动", "安全提醒", "您的 Google", "деталь",
    ];

    private readonly string[] _words;

    /// <summary>Design 26 section 7 (ruling 12-10 17:20, 2): words of a class (not 课件, 课程, 课表).</summary>
    private static readonly Regex ClassWords = new(
        @"\b(?:class|classes|lecture|lectures|tutorial|tutorials|lab|labs|seminar)\b|上课(?![件程表本])|课堂|讲座|辅导课|实验课|网课(?![件程表本])|这节课|本节课|的课(?![件程表本])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 26 section 7 (ruling 12-10 17:20, 2): a class held online: a class word and an online word, a platform or a meeting link
    /// (in the text or, for an HTML mail, its link words). The date is checked by the caller.
    /// </summary>
    public static bool OnlineClass(string title, string text, IEnumerable<(string Url, int Line)>? links = null)
    {
        var all = title + "\n" + text;
        if (!ClassWords.IsMatch(MeetingLinks.MaskForCloud(all).Text)) return false;
        return MeetingLinks.Platform(all) is not null || MeetingLinks.Candidates(text, links).Count > 0;
    }

    public InfoKeywords(IEnumerable<string>? words = null)
        => _words = (words ?? Defaults).Where(w => w.Length > 0).ToArray();

    public IReadOnlyList<string> Words => _words;

    /// <summary>
    /// The first pass over every fetched item: "important" gets a finer summary and a
    /// proposal, "promo" is advertising, everything else is "routine".
    /// </summary>
    public string Label(string title, string text)
    {
        var haystack = (title + " " + text).ToLowerInvariant();

        if (Ignored.Any(w => haystack.Contains(w.ToLowerInvariant()))) return "promo";
        return _words.Any(w => haystack.Contains(w.ToLowerInvariant())) || LatinAny.IsMatch(haystack) ? "important" : "routine";
    }

    /// <summary>Design 28, R7: mail from an important sender is never "promo": important words make it important, else routine.</summary>
    public string LabelListed(string title, string text)
    {
        var haystack = (title + " " + text).ToLowerInvariant();
        return _words.Any(w => haystack.Contains(w.ToLowerInvariant())) || LatinAny.IsMatch(haystack) ? "important" : "routine";
    }

    public bool LooksImportant(string title, string text)
    {
        var haystack = (title + " " + text).ToLowerInvariant();
        if (Ignored.Any(w => haystack.Contains(w, StringComparison.OrdinalIgnoreCase))) return false;

        return _words.Any(w => haystack.Contains(w, StringComparison.OrdinalIgnoreCase)) || LatinAny.IsMatch(haystack);
    }

    // design 11, 6.2: Latin words match as whole words, any case ("example" is not an exam). Malay words [UNVERIFIED].
    private static Regex LatinWords(string words) => new(@"\b(?:" + words + @")\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LatinExam = LatinWords("exam|exams|examination|examinations|midterm|mid-term|quiz|quizzes|peperiksaan|ujian|kuiz");
    private static readonly Regex LatinWork = LatinWords("assignment|assignments|submission|submissions|deadline|due|overdue|tugasan");
    private static readonly Regex LatinAdmin = LatinWords("registration|pendaftaran|yuran");
    private static readonly Regex LatinAny = LatinWords(
        "exam|exams|examination|examinations|midterm|mid-term|quiz|quizzes|peperiksaan|ujian|kuiz|assignment|assignments|submission|submissions|deadline|due|overdue|tugasan|registration|pendaftaran|yuran|postponed|rescheduled|cancelled|canceled|ditunda|dibatalkan");

    /// <summary>The category key as stored: exam, assignment, admin, event, notice.</summary>
    public static string Category(string bucket) => bucket switch
    {
        "考试" => "exam",
        "作业" => "assignment",
        "行政" => "admin",
        "活动" => "event",
        _ => "notice",
    };

    /// <summary>True when the text states a time range ("09:00 - 11:00"), not one clock time.</summary>
    public static bool IsRange(string text)
    {
        var t = WrittenTimes.OnTheClock(text);
        return Regex.IsMatch(t, @"\d{1,2}[:：]\d{2}\s*(?:" + Ap + @")?" + Joined + @"\d{1,2}[:：]\d{2}", RegexOptions.IgnoreCase) // design 39, Z13a R1
               || MeridiemRange.IsMatch(t) || SaidSpan(text) is not null;
    }

    /// <summary>What joins the two ends of a time range.</summary>
    private const string Joined = @"\s*(?:[-–—~～至到]+|\b(?:to|till|until|hingga|sehingga|sampai)\b)\s*";

    // design 50, C8: "9点到11点": no 上午 or 下午, and 7 to 12 are read as they are, as one such time is
    private static readonly Regex BareSpan = new(
        @"(?<![\d第共这那上中下晚午早晨傍夜凌半])(?<h1>\d{1,2})\s*点(?<m1>半)?\s*(?:到|至|-|–|—|~|～)\s*(?<h2>\d{1,2})\s*点(?<m2>半)?", RegexOptions.Compiled);

    /// <summary>
    /// Design 50, C8: a time span said with 点, or one that runs past midnight, read as the same words typed in the chat are (design 40,
    /// R10, R11): "下午2点到4点" is 14:00 to 16:00; "晚上9点到12点", "22:00-2:00" and "10pm to 2am" end at 23:59 that day, with the end
    /// on the next day in <c>NextDay</c>. The first one in the text; null when there is none.
    /// </summary>
    private static (int Index, string Start, string End, string? NextDay)? SaidSpan(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var found = new List<(int Index, string Start, string End, string? NextDay)>();
        if (SpokenTimes.Backwards(text) is { NextDay: true } late)
            found.Add((text.IndexOf(late.Text, StringComparison.Ordinal), late.Start, "23:59", late.End));
        if (SpokenTimes.FindAll(text).FirstOrDefault(f => f.End is not null && f.Text.IndexOfAny(['点', '时']) >= 0) is { End: { } end } said)
            found.Add((text.IndexOf(said.Text, StringComparison.Ordinal), said.Start, end, null));
        foreach (Match m in BareSpan.Matches(text))
        {
            int h1 = int.Parse(m.Groups["h1"].Value), h2 = int.Parse(m.Groups["h2"].Value);
            if (h1 is < 7 or > 12 || h2 is < 7 or > 12 || h2 <= h1 || CountBefore.IsMatch(text[..m.Index]) || ListAfter.IsMatch(text[(m.Index + m.Length)..])) continue;
            found.Add((m.Index, $"{h1:00}:{(m.Groups["m1"].Success ? 30 : 0):00}", $"{h2:00}:{(m.Groups["m2"].Success ? 30 : 0):00}", null));
            break;
        }

        return found.Count == 0 ? null : found.MinBy(f => f.Index);
    }

    private const string Ap = @"[ap]\.?m\.?(?![\p{L}])";

    /// <summary>Two times joined by -, –, to or hingga, the second with am or pm (design 11, R38).</summary>
    private static readonly Regex MeridiemRange = new(
        @"(?<![\d.:])(?<h1>\d{1,2})(?:[.:](?<m1>\d{2}))?\s*(?<ap1>" + Ap + @")?" + Joined + @"(?<h2>\d{1,2})(?:[.:](?<m2>\d{2}))?\s*(?<ap2>" + Ap + ")",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Z13a (17:11) (1): words that make 「N点」 a count of points, right before the number (spaces or a measure word between).</summary>
    private static readonly Regex CountBefore = new(@"(?:以下|如下|下列|以上|上述|这|那|第|共|其中|每|几)(?:\s|个|条|项)*$", RegexOptions.Compiled);

    /// <summary>Z13a (17:11) (2): a listing noun or a colon right after 「N点」.</summary>
    private static readonly Regex ListAfter = new(@"^\s*(?:要求|内容|建议|意见|注意|事项|问题|原因|理由|说明|区别|好处|要点|原则|结论|看法|想法|[:：])", RegexOptions.Compiled);

    /// <summary>One time with am or pm: "9.00 am", "9 am", "2pm".</summary>
    private static readonly Regex MeridiemSingle = new(
        @"(?<![\d.:])(?<h>\d{1,2})(?:[.:](?<m>\d{2}))?\s*(?<ap>" + Ap + ")",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>R20: the line the date was found on, trimmed, at most 120 characters.</summary>
    public static string EvidenceLine(string text, int index)
    {
        var start = text.LastIndexOf('\n', Math.Max(0, Math.Min(index, text.Length - 1))) + 1;
        var end = text.IndexOf('\n', Math.Min(index, text.Length));
        var line = (end < 0 ? text[start..] : text[start..end]).Trim();
        return SensitiveContentChecker.ClipSafely(line, 120);
    }

    public string Bucket(string title, string text)
    {
        var haystack = title + " " + text;
        if (haystack.Contains("考试") || LatinExam.IsMatch(haystack)) return "考试";
        if (haystack.Contains("缴费") || haystack.Contains("注册") || LatinAdmin.IsMatch(haystack)) return "行政";
        if (haystack.Contains("会议") || haystack.Contains("讲座")) return "活动";
        if (haystack.Contains("作业") || haystack.Contains("截止") || LatinWork.IsMatch(haystack)) return "作业";
        return "通知";
    }

    /// <summary>The category as the interface shows it. <see cref="Bucket"/> keeps the Chinese key the rules compare.</summary>
    public static string BucketLabel(string bucket) => bucket switch
    {
        "考试" => PromptLanguage.L("考试", "Exam"),
        "行政" => PromptLanguage.L("行政", "Admin"),
        "活动" => PromptLanguage.L("活动", "Event"),
        "作业" => PromptLanguage.L("作业", "Assignment"),
        "通知" => PromptLanguage.L("通知", "Notice"),
        _ => bucket,
    };

    /// <summary>"Exam: subject" or "考试：subject", in the language current when the proposal is made.</summary>
    public string Headline(string title, string text) =>
        BucketLabel(Bucket(title, text)) + PromptLanguage.L("：", ": ") + title.Trim();

    /// <summary>The first plausible date in the text, as a date only (no time guessing).</summary>
    public DateTime? FindDate(string text, DateTime today) => FindDateWithText(text, today)?.Date;

    /// <summary>A date with no year that is at most this many days before the mail was sent is the day just gone, not next year's.</summary>
    private const int RecentDays = 60;

    /// <summary>
    /// The first plausible date, the words it was written as and where (R18, R20). A date without a year takes the
    /// reference day's year (the sent date when known), or the next year when that falls well before the reference.
    /// </summary>
    public (DateTime Date, string Matched, int Index)? FindDateWithText(string text, DateTime reference)
    {
        // design 11, R38/R39 (F11): every date written in a form we read, in text order; the first that is not
        // before the reference day wins, and when all are before it, the first one
        var found = new List<(DateTime Date, string Matched, int Index)>();
        foreach (Match ymd in Regex.Matches(text, @"(?<y>20\d{2})[-/.](?<m>\d{1,2})[-/.](?<d>\d{1,2})"))
            if (Build(ymd.Groups["y"].Value, ymd.Groups["m"].Value, ymd.Groups["d"].Value) is { } full)
                found.Add((full, ymd.Value, ymd.Index));

        foreach (Match md in Regex.Matches(text, @"(?:(?<y>20\d{2})\s*年\s*)?(?<m>\d{1,2})\s*月\s*(?<d>\d{1,2})\s*[日号]"))
            if (Dated(md.Groups["y"], md.Groups["m"].Value, md.Groups["d"].Value, reference) is { } day)
                found.Add((day, md.Value, md.Index));

        foreach (Match named in MonthNameDate.Matches(text))
        {
            var word = named.Groups["mon1"].Success ? named.Groups["mon1"].Value : named.Groups["mon2"].Value;
            if (MonthOf(word) is not { } month) continue;
            var dayText = named.Groups["d1"].Success ? named.Groups["d1"].Value : named.Groups["d2"].Value;
            var year = named.Groups["y1"].Success ? named.Groups["y1"] : named.Groups["y2"];
            if (Dated(year, month.ToString(), dayText, reference) is { } day)
                found.Add((day, named.Value.Trim(), named.Index));
        }

        found.AddRange(WrittenDates.Read(text, reference, (month, day) => WithoutYear(month.ToString(), day.ToString(), reference)));

        if (found.Count == 0) return null;
        var ordered = found.OrderBy(f => f.Index).ToList();
        return ordered.FirstOrDefault(f => f.Date >= reference.Date) is { Matched: not null } upcoming ? upcoming : ordered[0];

        // a written year is used as it is; without one, the reference year, or next year when that falls before it
        static DateTime? Dated(Group year, string month, string day, DateTime reference)
        {
            if (year.Success) return Build(year.Value, month, day);
            return WithoutYear(month, day, reference);
        }

        static DateTime? WithoutYear(string month, string day, DateTime reference)
        {
            var sameYear = Build(reference.Year.ToString(), month, day);
            // 29 February of a year that has none is the next year's, when that has one
            if (sameYear is null) return Build((reference.Year + 1).ToString(), month, day);
            // "4 月 6 日" written in November means next year's April, not last April. A day just gone is that day ("as announced on
            // 20 December, the test is on 5 January", sent on the 24th; design 11, R39): put into the next year, it won over the real one
            return sameYear.Value < reference.Date.AddDays(-RecentDays) ? sameYear.Value.AddYears(1) : sameYear.Value;
        }
    }

    /// <summary>English names and three-letter forms, and Malay names (R38).</summary>
    private static readonly Dictionary<string, int> MonthNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["january"] = 1, ["jan"] = 1, ["januari"] = 1,
        ["february"] = 2, ["feb"] = 2, ["februari"] = 2,
        ["march"] = 3, ["mar"] = 3, ["mac"] = 3,
        ["april"] = 4, ["apr"] = 4,
        ["may"] = 5, ["mei"] = 5,
        ["june"] = 6, ["jun"] = 6,
        ["july"] = 7, ["jul"] = 7, ["julai"] = 7,
        ["august"] = 8, ["aug"] = 8, ["ogos"] = 8,
        ["september"] = 9, ["sep"] = 9, ["sept"] = 9,
        ["october"] = 10, ["oct"] = 10, ["oktober"] = 10,
        ["november"] = 11, ["nov"] = 11,
        ["december"] = 12, ["dec"] = 12, ["disember"] = 12,
    };

    /// <summary>These are ordinary words in lower case ("may", "mac", "march", "mar"): a month only when capitalised.</summary>
    private static readonly HashSet<string> CapitalOnly = new(StringComparer.Ordinal) { "may", "mac", "march", "mar" };

    private static int? MonthOf(string word)
    {
        var bare = word.TrimEnd('.');
        if (!MonthNames.TryGetValue(bare, out var month)) return null;
        if (CapitalOnly.Contains(bare.ToLowerInvariant()) && !char.IsUpper(bare[0])) return null;
        return month;
    }

    private const string MonthAlternatives =
        "january|januari|jan|february|februari|feb|march|mac|mar|april|apr|may|mei|june|jun|july|julai|jul|august|aug|ogos|"
        + "september|sept|sep|october|oktober|oct|november|nov|december|disember|dec";

    /// <summary>"11 December 2026", "11th Dec", "December 11, 2026", "11 Disember 2026".</summary>
    private static readonly Regex MonthNameDate = new(
        @"(?<![\p{L}\d])(?:(?<d1>\d{1,2})(?:st|nd|rd|th|hb)?(?:\s+(?:of\s+)?|-)(?<mon1>(?:" + MonthAlternatives + @")\.?)(?![\p{L}])(?:(?:,?\s+|-)(?<y1>20\d{2}))?"
        + @"|(?<mon2>(?:" + MonthAlternatives + @")\.?)(?![\p{L}])\s+(?<d2>\d{1,2})(?:st|nd|rd|th)?(?!\d)(?:,?\s+(?<y2>20\d{2}))?)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// A time of day, when the text states one: "9:00", "09:00-10:30", "上午 9 点".
    /// Returns null when the message is not specific, so the caller can keep its default.
    /// </summary>
    public (string Start, string End)? FindTime(string text) => FindTime(text, out _);

    /// <summary>
    /// <see cref="FindTime(string)"/>; <paramref name="unsure"/> is the text of a 1:00 to 6:59 time written with no 上午/下午 or
    /// am/pm ("3点开会", "Talk 2:00 - 4:00"). Such a time is not read (12-16 ruling, 待定_第二轮 line 500 (1), as 22a K2 rules
    /// for pictures and notices): a mail has nobody to ask, so the task says what it wrote instead.
    /// </summary>
    public (string Start, string End)? FindTime(string text, out string? unsure) => FindTime(text, out unsure, out _);

    /// <summary>The same; <paramref name="nextDay"/> is the end the text says on the next day ("00:00") when the end given back is 23:59 for it (design 50, C8).</summary>
    public (string Start, string End)? FindTime(string text, out string? unsure, out string? nextDay)
    {
        unsure = null;
        nextDay = null;
        var said = SaidSpan(text);
        var asWritten = text;
        text = WrittenTimes.OnTheClock(text);
        // design 39, Z13a: the marker needs a boundary ("12:30 Amirul" is not 00:30) and either case ("PM"); R1
        const string Range = @"(?<h1>\d{1,2})[:：](?<m1>\d{2})\s*(?<ap1>" + Ap + @")?" + Joined + @"(?<h2>\d{1,2})[:：](?<m2>\d{2})\s*(?<ap2>" + Ap + ")?";
        var range = Regex.Match(text, Range, RegexOptions.IgnoreCase);
        if (said is { NextDay: { } after } late && (Regex.Match(asWritten, Range, RegexOptions.IgnoreCase) is not { Success: true } first || late.Index <= first.Index))
        {
            nextDay = after;
            return (late.Start, late.End);
        }

        if (range.Success)
        {
            var ap1 = range.Groups["ap1"].Value;
            var ap2 = range.Groups["ap2"].Value;
            var end = Clock(range.Groups["h2"].Value, range.Groups["m2"].Value, ap2);
            var start = Clock(range.Groups["h1"].Value, range.Groups["m1"].Value, ap1);
            // R2: one end marked, the other takes the same marker, unless the start would then not be before the end
            if (ap1.Length == 0 && ap2.Length > 0 && Clock(range.Groups["h1"].Value, range.Groups["m1"].Value, ap2) is { } shared
                && end is not null && string.CompareOrdinal(shared, end) < 0) start = shared;
            if (ap1.Length > 0 && ap2.Length == 0 && start is not null && Clock(range.Groups["h2"].Value, range.Groups["m2"].Value, ap1) is { } sharedEnd
                && string.CompareOrdinal(start, sharedEnd) < 0) end = sharedEnd;
            // 12-16 ruling (1): no am/pm at either end and a start from 1:00 to 6:59: morning or afternoon is not said
            if (ap1.Length == 0 && ap2.Length == 0 && Unsure(range.Groups["h1"].Value))
            {
                unsure = range.Value.Trim();
                return null;
            }

            // R4: an end that is not after the start is not a reading
            if (start is not null && end is not null) return string.CompareOrdinal(start, end) < 0 ? (start, end) : null;
        }

        // design 11, R38 (F11): "9.00 am - 11.00 am", "2 to 4pm", "9 am hingga 11 am"; the first takes the second's am/pm
        var meridiemRange = MeridiemRange.Match(text);
        if (meridiemRange.Success)
        {
            var ap2 = meridiemRange.Groups["ap2"].Value;
            var ap1 = meridiemRange.Groups["ap1"].Success ? meridiemRange.Groups["ap1"].Value : ap2;
            var start = Clock(meridiemRange.Groups["h1"].Value, Minutes(meridiemRange.Groups["m1"]), ap1);
            var end = Clock(meridiemRange.Groups["h2"].Value, Minutes(meridiemRange.Groups["m2"]), ap2);
            // "11 to 1 pm" and "10-2pm" begin in the morning: the pm is the end's only
            if (!meridiemRange.Groups["ap1"].Success && start is not null && end is not null && string.CompareOrdinal(start, end) >= 0)
                start = Clock(meridiemRange.Groups["h1"].Value, Minutes(meridiemRange.Groups["m1"]), ap2.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? "am" : "pm");
            if (start is not null && end is not null) return string.CompareOrdinal(start, end) < 0 ? (start, end) : null;
        }

        if (said is { } spoken) return (spoken.Start, spoken.End);

        var single = Regex.Match(text, @"(?<!\d)(?<h>\d{1,2})[:：](?<m>\d{2})\s*(?<ap>" + Ap + @")?(?!\d)", RegexOptions.IgnoreCase); // Z13a R1
        if (single.Success)
        {
            if (single.Groups["ap"].Value.Length == 0 && Unsure(single.Groups["h"].Value))
            {
                unsure = single.Value.Trim();
                return null;
            }

            var start = Clock(single.Groups["h"].Value, single.Groups["m"].Value, single.Groups["ap"].Value);
            if (start is not null)
            {
                var hour = int.Parse(start[..2]);
                var endHour = Math.Min(23, hour + 1);
                return (start, $"{endHour:00}{start[2..]}");
            }
        }

        // "9.00 am", "9 am", "2pm": a dotted or bare hour counts only with am or pm ("9.00" alone may be a mark or a version)
        var meridiem = MeridiemSingle.Match(text);
        if (meridiem.Success && Clock(meridiem.Groups["h"].Value, Minutes(meridiem.Groups["m"]), meridiem.Groups["ap"].Value) is { } at)
            return (at, $"{Math.Min(23, int.Parse(at[..2]) + 1):00}{at[2..]}");

        // design 39, Z13a R3 as ruled 12-10 17:11 (coordinator): 上午、早上、凌晨 as written; 下午、晚上、傍晚 add 12; 中午 is 12 or 12:30
        // only. 「N点」 is a clock time unless (1) 以下、这、第… stand right before it, (2) a listing noun (要求、意见…) or a colon follows,
        // or (3) N is over 24. 「N点半」「N点整」「N点钟」 and a period word before it are a time whatever stands around them.
        foreach (Match chinese in Regex.Matches(text, @"(?<p>上午|早上|凌晨|中午|下午|晚上|傍晚|夜里|半夜|深夜|午夜)?\s*(?<!\d)(?<h>\d{1,2})\s*点(?<half>半)?(?<mod>整|钟)?"))
        {
            var period = chinese.Groups["p"].Value;
            var sure = period.Length > 0 || chinese.Groups["half"].Success || chinese.Groups["mod"].Success;
            if (!sure && (CountBefore.IsMatch(text[..chinese.Index]) || ListAfter.IsMatch(text[(chinese.Index + chinese.Length)..]))) continue;
            var hour = int.Parse(chinese.Groups["h"].Value);
            if (hour > 24) continue;   // (3)
            // 12-16 ruling (1): 「晚上12点」 (夜里、半夜、深夜、午夜 too) and 「24点」 end that day: 23:59, a deadline like "11:59 PM",
            // not the next day's 00:00 (the date is read apart from the time); 「晚上12点半」 and 「凌晨12点」 say no time
            if (hour == 24 || (hour == 12 && period is "晚上" or "夜里" or "半夜" or "深夜" or "午夜"))
                return chinese.Groups["half"].Success ? null : ("23:59", "23:59");
            if (hour == 12 && period == "凌晨") return null;
            if (period is "中午" or "午夜" && hour != 12) continue;
            // 12-16 ruling (1): 1 to 6 o'clock with no 上午/下午 is not read as the small hours any more
            if (period.Length == 0 && Unsure(chinese.Groups["h"].Value))
            {
                unsure = chinese.Value.Trim();
                return null;
            }

            if (period is "下午" or "晚上" or "傍晚" && hour < 12) hour += 12;
            // coordinator 12-16 (beside the ruling): 夜里、半夜、深夜 read 7 to 11 as the evening and 1 to 6 as written, like 凌晨
            if (period is "夜里" or "半夜" or "深夜" && hour is >= 7 and < 12) hour += 12;
            if (hour > 23) continue;   // R4

            var minute = chinese.Groups["half"].Success ? 30 : 0;
            var start = $"{hour:00}:{minute:00}";
            return (start, $"{Math.Min(23, hour + 1):00}:{minute:00}");
        }

        return null;

        static string Minutes(Group g) => g.Success ? g.Value : "00";

        static bool Unsure(string h) => int.TryParse(h, out var hour) && hour is >= 1 and <= 6;

        static string? Clock(string h, string m, string? ap = null)
        {
            if (!int.TryParse(h, out var hour) || !int.TryParse(m, out var minute)) return null;
            if (minute is < 0 or > 59) return null;

            // "11:59 PM" is late evening, not late morning: the meridiem is part of the time
            var meridiem = (ap ?? string.Empty).Replace(".", string.Empty).Trim().ToUpperInvariant();
            if (meridiem.Length > 0)
            {
                var pm = meridiem.StartsWith("P", StringComparison.Ordinal);
                // 12-16 ruling (1): "14:00 pm" is 14:00, the pm only said twice; "14:00 am" says two things, so nothing
                if (pm && hour is >= 13 and <= 23) return $"{hour:00}:{minute:00}";
                if (hour is < 1 or > 12) return null;
                if (pm && hour < 12) hour += 12;
                if (!pm && hour == 12) hour = 0;
            }

            // 12-16 ruling (1): 24:00 ends that day, 23:59 as a deadline (like "11:59 PM")
            if (hour == 24 && minute == 0 && meridiem.Length == 0) return "23:59";
            if (hour is < 0 or > 23) return null;
            return $"{hour:00}:{minute:00}";
        }
    }

    /// <summary>
    /// A place, only when the text labels one: "地点：教学楼 A201", "Venue: Dewan Kuliah A",
    /// "Tempat: DK A". A place that is merely mentioned in a sentence is not picked up:
    /// a wrong room is worse than "not stated", so nothing is guessed.
    /// </summary>
    public string? FindPlace(string? text)
    {
        // Chinese labels may be followed by a colon or just a space ("地点 A301");
        // Latin labels need the colon, or ordinary sentences ("the place was full") would match.
        foreach (Match match in Regex.Matches(text ?? string.Empty,
                     @"(?:(?:地点|地址|考场|教室|场地)\s*(?:[:：]|\s)|(?<![A-Za-z])(?:venue|location|place|room|tempat|lokasi)\s*[:：])\s*(?<p>[^\r\n。；;，,！!？?()（）]{1,60})",
                     RegexOptions.IgnoreCase))
        {
            var place = match.Groups["p"].Value;

            // stop where the next field starts: "图书馆 时间：15:00", "Dewan Kuliah A. Time: 3pm"
            var next = Regex.Match(place, @"(\.\s|\s+(时间|日期|time|date|masa|tarikh)\b)", RegexOptions.IgnoreCase);
            if (next.Success) place = place[..next.Index];

            place = place.Trim().TrimEnd('.', '、', ':', '：');
            if (place.Length == 0) return null;
            // design 26: a web address after the label ("Meeting room: https://…") is the class link, never a place
            if (place.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || place.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;
            return place.Length > 40 ? place[..40] : place;
        }

        return null;
    }

    /// <summary>One line that says what happened, when: what the pending card shows.</summary>
    public string Brief(string title, string text, DateTime? date, (string Start, string End)? time)
    {
        var parts = new List<string>();

        if (date is not null)
        {
            parts.Add(date.Value.ToString("yyyy-MM-dd"));
            if (time is not null) parts.Add($"{time.Value.Start}-{time.Value.End}");
        }
        else if (time is not null)
        {
            parts.Add(time.Value.Start);
        }

        parts.Add(Headline(title, text));
        return string.Join(" · ", parts);
    }

    private static DateTime? Build(string y, string m, string d)
    {
        if (!int.TryParse(y, out var year) || !int.TryParse(m, out var month) || !int.TryParse(d, out var day))
            return null;
        if (month is < 1 or > 12 || day is < 1 or > 31) return null;
        try
        {
            return new DateTime(year, month, day);
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>
/// Reads configured web pages through <see cref="WebReader"/>, so the poller obeys the same
/// allow-list as the settings page's "read once" button: a site nobody approved contributes
/// nothing, and a sign-in wall is reported instead of being stored as if it were content.
/// </summary>
public sealed class WebInfoSource : IInfoSource
{
    private readonly IReadOnlyList<string> _urls;
    private readonly WebReader? _reader;
    private readonly IReadOnlyList<string> _notes;

    public WebInfoSource(IReadOnlyList<string> urls, WebReader? reader = null)
    {
        _urls = urls;
        _reader = reader;
        _notes = [];
    }

    public WebInfoSource(IReadOnlyList<string> urls, IReadOnlyList<string> notes, WebReader reader)
        : this(urls, reader) => _notes = notes;

    /// <summary>Review item 29 (12-23): the pages the last read got nothing from, and why, in a sentence for the student.</summary>
    public IReadOnlyList<WebPageMissed> Missed { get; private set; } = [];

    public string Kind => "web";

    /// <summary>Why a source contributed nothing, in one line each (shown by --fetch-now).</summary>
    public IReadOnlyList<string> Notes => _notes;

    public async Task<IReadOnlyList<FetchedItem>> FetchAsync(CancellationToken ct)
    {
        var items = new List<FetchedItem>();
        Missed = [];
        if (_reader is null) return items;
        var missed = new List<WebPageMissed>();

        foreach (var url in _urls)
        {
            var page = await _reader.ReadAsync(url, ct).ConfigureAwait(false);
            if (!page.Ok)
            {
                // the verdict is the point: "not allowed" and "needs a login" are different
                // outcomes, and both must be visible rather than silently skipped
                if (_notes is List<string> list) list.Add(url + " → " + page.Detail);
                var why = page.Detail; // 读一次 on the settings page shows the same sentence with "not read" in front
                foreach (var lead in new[] { "没读成：", "Not read: " })
                    if (why.StartsWith(lead, StringComparison.Ordinal)) why = why[lead.Length..];
                missed.Add(new WebPageMissed(url, page.Host, why));
                continue;
            }

            items.Add(new FetchedItem("web", page.Host, page.Title, page.Text, page.Url,
                $"web:{url}|{page.Text.Length}|{StableHash(page.Text)}"));
        }

        Missed = missed;
        return items;
    }

    /// <summary>
    /// A short hash of the text that is the same in every run. string.GetHashCode() is not: it is
    /// randomised per process, so every restart offered the same page again (plan defect 25).
    /// </summary>
    private static string StableHash(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}

/// <summary>
/// Reads a mail folder on this computer: one file per mail. A .eml is read as a mail (subject, sender, sent time,
/// body, attachment names: design 11, F1); a .txt or .md is its first line and its text. Top level only, newest 200,
/// nothing over 8 MB (R6). No account, no network.
/// </summary>
public sealed class InboxInfoSource : IInfoSource, IMailSourceReport
{
    public const int MaxFiles = 200;
    public const long MaxBytes = 8L * 1024 * 1024;

    private readonly string _folder;

    public InboxInfoSource(string folder) => _folder = folder;

    public string Kind => "email";

    public MailSourceReport LastReport { get; private set; } = new("folder", "", 0, 0, 0, MailTrouble.None);

    public static bool IsMailFile(string path) => Path.GetExtension(path).ToLowerInvariant() is ".txt" or ".eml" or ".md";

    public Task<IReadOnlyList<FetchedItem>> FetchAsync(CancellationToken ct)
    {
        var items = new List<FetchedItem>();
        var name = Path.GetFileName(_folder.TrimEnd('\\', '/'));
        if (!Directory.Exists(_folder))
        {
            LastReport = new MailSourceReport("folder", name, 0, 0, 0, MailTrouble.FolderMissing);
            return Task.FromResult<IReadOnlyList<FetchedItem>>(items);
        }

        var files = Directory.EnumerateFiles(_folder, "*.*", SearchOption.TopDirectoryOnly).Where(IsMailFile)
            .Select(f => new FileInfo(f)).OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        var unreadable = 0;
        foreach (var file in files.Take(MaxFiles))
        {
            ct.ThrowIfCancellationRequested();
            // design 55, R3: an .eml may carry files up to 25 MB (about 35 MB as base64 lines); a large one has its text read
            // from its first MaxBytes, like a Thunderbird mail, and its files listed from the whole file
            var eml = file.Extension.Equals(".eml", StringComparison.OrdinalIgnoreCase);
            if (file.Length > (eml ? MailParts.MaxMessageBytes : MaxBytes))
            {
                unreadable++;
                continue;
            }

            try
            {
                var bytes = ReadStart(file.FullName, MaxBytes, out var hash, out var whole);
                var text = TextBytes.Decode(bytes);
                // R7: the Message-ID when there is one, else a hash of the whole file; the old path-and-time key still counts
                var oldKey = $"inbox:{file.FullName}|{file.LastWriteTimeUtc.Ticks}";
                if (eml)
                {
                    var mail = MailMessageParser.Parse(text) with { Origin = new MailOrigin(file.FullName, false) };
                    if (!whole && mail.Attachments.Count == 0) mail = mail with { BodyTruncated = true }; // else its words are whole, only a file behind them is not
                    var key = mail.MessageId.Length > 0 ? "mail:" + mail.MessageId : "inbox:" + hash;
                    items.Add(new FetchedItem("email", name, mail.Subject, mail.Body, file.FullName, key,
                        mail.FromRaw.Length > 0 ? mail.FromRaw : null, mail.SentAt?.LocalDateTime, mail, oldKey, name, ""));
                }
                else
                {
                    var tidy = MailMessageParser.Tidy(text.Replace("\r\n", "\n"));
                    var first = tidy.Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? string.Empty;
                    var mail = new ParsedMail("", first, new MailSender("", ""), "", null, tidy.Trim(), false, false, []);
                    items.Add(new FetchedItem("email", name, first, tidy, file.FullName, "inbox:" + hash, null, null, mail, oldKey, name, ""));
                }
            }
            catch (IOException)
            {
                unreadable++;
            }
            catch (UnauthorizedAccessException)
            {
                unreadable++;
            }
        }

        LastReport = new MailSourceReport("folder", name, items.Count, unreadable, Math.Max(0, files.Count - MaxFiles),
            files.Count == 0 ? MailTrouble.FolderEmpty : MailTrouble.None);
        return Task.FromResult<IReadOnlyList<FetchedItem>>(items);
    }

    /// <summary>A file's first <paramref name="limit"/> bytes (<paramref name="whole"/>: that was all of it) and R7's hash of all of it.</summary>
    private static byte[] ReadStart(string path, long limit, out string hash, out bool whole)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var start = new byte[(int)Math.Min(stream.Length, limit)];
        stream.ReadExactly(start);
        whole = start.Length == stream.Length;
        stream.Seek(0, SeekOrigin.Begin);
        hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))[..16].ToLowerInvariant();
        return start;
    }
}

/// <summary>A page the reading got nothing from: not allowed yet, a sign-in, no network.</summary>
public sealed record WebPageMissed(string Url, string Host, string Why);

/// <summary>What one poll produced.</summary>
public sealed record PollResult(int Fetched, int Important, IReadOnlyList<string> ProposalIds,
    IReadOnlyList<string> Titles, int SourceCount = 0, int Skipped = 0)
{
    /// <summary>The mail part of the run, when a mail source was read and the ledger is wired (design 11).</summary>
    public MailReadOutcome? Mail { get; init; }

    /// <summary>The web pages that were not read (review item 29).</summary>
    public IReadOnlyList<WebPageMissed> Missed { get; init; } = [];

    /// <summary>
    /// One press of 读取网页 in the student's words (review item 29, 12-23). It said "fetched 0, likely important 0" when every page
    /// had been refused; now it says which page was not read and what to do. Only the first one is explained: they are all on
    /// the settings page.
    /// </summary>
    public string WebSummary
    {
        get
        {
            var read = Fetched + Skipped;
            var why = Missed.Count == 0 ? string.Empty
                : Missed.Count == 1
                    ? PromptLanguage.L($"{Missed[0].Host} 没有读到：{Missed[0].Why}", $"{Missed[0].Host} was not read: {Missed[0].Why}",
                        $"{Missed[0].Host} tidak dibaca: {Missed[0].Why}")
                    : PromptLanguage.L($"有 {Missed.Count} 个网页没有读到。{Missed[0].Host}：{Missed[0].Why}",
                        $"{Missed.Count} pages were not read. {Missed[0].Host}: {Missed[0].Why}",
                        $"{Missed.Count} halaman tidak dibaca. {Missed[0].Host}: {Missed[0].Why}");
            if (read == 0 && why.Length > 0) return why;
            var said = Fetched == 0
                ? PromptLanguage.L("网页没有新内容。", "There is nothing new on the pages.")
                : ProposalIds.Count == 0
                    ? PromptLanguage.L($"读了 {Fetched} 个网页的新内容，没有像通知的。", Fetched == 1 ? "One page has new text; nothing in it looks like a notice." : $"{Fetched} pages have new text; nothing in it looks like a notice.",
                        $"{Fetched} halaman mempunyai teks baharu; tiada satu pun yang kelihatan seperti notis.")
                    : PromptLanguage.L($"读了 {Fetched} 个网页的新内容，{ProposalIds.Count} 条放进了待确认。",
                        (Fetched == 1 ? "One page has new text; " : $"{Fetched} pages have new text; ") + (ProposalIds.Count == 1 ? "one item is" : $"{ProposalIds.Count} items are") + " waiting in To confirm.",
                        $"{Fetched} halaman mempunyai teks baharu; {ProposalIds.Count} item menunggu di Pengesahan.");
            return why.Length == 0 ? said : said + PromptLanguage.L("", " ") + why;
        }
    }

    public string Summary =>
        SourceCount == 0
            ? PromptLanguage.L("没有可以读的来源", "No sources to read from")
            : Fetched == 0 && Skipped > 0
                ? PromptLanguage.L($"没有新内容：{Skipped} 条都读过了", $"Nothing new: {Skipped} already read", $"Tiada yang baharu: {Skipped} item sudah dibaca")
                : PromptLanguage.L(
                    $"读到 {Fetched} 条" + (Skipped > 0 ? $"（跳过已读 {Skipped} 条）" : "") +
                    $"，其中 {Important} 条像重要变化，已生成 {ProposalIds.Count} 个待确认提议",
                    $"Read {Fetched}" + (Skipped > 0 ? $" (skipped {Skipped} already read)" : "") +
                    $", likely important: {Important}, proposals to confirm: {ProposalIds.Count}",
        $"{Fetched} item dibaca" + (Skipped > 0 ? $" ({Skipped} item yang sudah dibaca dilangkau)" : "") + $", mungkin penting: {Important}, cadangan untuk disahkan: {ProposalIds.Count}");
}

/// <summary>
/// The daily "look for changes" job (docs/PARTITION-MODEL.md §1): every item lands in the
/// raw zone first; only keyword-hit items become proposals, and only a user confirmation
/// writes tasks or schedule blocks.
/// </summary>
public sealed class InfoPoller
{
    private readonly IRawStore _raw;
    private readonly IApprovalGate _gate;
    private IReadOnlyList<IInfoSource> _sources;
    private readonly InfoKeywords _keywords;
    private readonly string _settingsPath;
    private readonly MailLog? _mail;
    private readonly Func<(IReadOnlyList<string> List, DateTime? Since)> _important;

    /// <param name="important">Design 28: the important-senders list and start date, read at each run; none when null.</param>
    public InfoPoller(IRawStore raw, IApprovalGate gate, IReadOnlyList<IInfoSource> sources,
        string settingsPath, InfoKeywords? keywords = null, MailLog? mail = null,
        Func<(IReadOnlyList<string> List, DateTime? Since)>? important = null)
    {
        _mail = mail;
        _important = important ?? (() => ([], null));
        _raw = raw;
        _gate = gate;
        _sources = sources;
        _keywords = keywords ?? new InfoKeywords();
        _settingsPath = settingsPath;
    }

    public InfoKeywords Keywords => _keywords;

    /// <summary>Design 55: where a mail's files are listed and taken out; without it a mail's files are only named.</summary>
    public MailFileStore? Files { get; set; }

    /// <summary>Design 55, R3, R4: what each read may take out by itself (a new one per read).</summary>
    public Func<MailFileAllowance> FileAllowance { get; set; } = () => new MailFileAllowance();

    /// <summary>
    /// Design 26 section 7 (line F's ruling 12-10 17:20, 2): whether the calendar already has an entry on this day (yyyy-MM-dd) at this
    /// start (HH:mm), so an online class mail does not make a second card for it. Null: not known (no check).
    /// </summary>
    public Func<string, string, bool>? InCalendar { get; set; }

    /// <summary>Design 48, 4-4: the entries a mail that moves something or calls it off may be about; null reads every mail as something new.</summary>
    public NoticeChanges? Notices { get; set; }

    /// <summary>Design 48, 4-6 b: the senders whose mails are not read, asked for at each run.</summary>
    public Func<IReadOnlyList<string>> NotRead { get; set; } = () => [];

    /// <summary>Design 48, 4-6 c: the student's own words for advertising, asked for at each run.</summary>
    public Func<IReadOnlyList<string>> OwnAdWords { get; set; } = () => [];

    /// <summary>Replace the sources (used when the user switches a mailbox on or off).</summary>
    public void UseSources(IReadOnlyList<IInfoSource> sources) => _sources = sources;

    /// <summary>Design 26, R5: the 0-based body line of a date found in the subject, a line break and the body; null when it is in the subject.</summary>
    public static int? BodyLine(string title, string body, int index)
    {
        var all = (title ?? string.Empty) + "\n" + (body ?? string.Empty);
        var line = all.AsSpan(0, Math.Clamp(index, 0, all.Length)).Count('\n') - ((title ?? string.Empty).Count(c => c == '\n') + 1);
        return line >= 0 ? line : null;
    }

    /// <summary>Design 50, C8: under a card whose text says an end on the next day (as T44 does for a typed one); in the interface's language.</summary>
    public static string T142(string end, bool mail) => PromptLanguage.L(
        $"{(mail ? "信里" : "原文")}写到第二天 {end}；日历一天一条，先记到 23:59。",
        $"The {(mail ? "mail" : "text")} says until {end} the next day; one entry covers one day, so it ends at 23:59.",
        $"{(mail ? "E-mel" : "Teks")} ini menyatakan hingga {end} hari berikutnya; satu entri hanya meliputi satu hari, jadi entri ini tamat pada pukul 23:59.");

    /// <summary>The body under a card's head: addresses shown as [链接 host] (design 26, R22), at most 2000 characters.</summary>
    public static string ShownBody(string text)
    {
        var shown = MeetingLinks.MaskForDisplay(text, PromptLanguage.Code == "en" ? "en" : "zh");
        return shown.Length > 2000 ? shown[..2000] + "…" : shown;
    }

    /// <summary>At most one automatic run per calendar day.</summary>
    public bool IsDue(DateTime today)
    {
        var settings = SettingsStore.Load(_settingsPath);
        return !string.Equals(settings.LastFetchDate, today.ToString("yyyy-MM-dd"), StringComparison.Ordinal);
    }

    public void MarkRan(DateTime today)
    {
        var settings = SettingsStore.Load(_settingsPath);
        SettingsStore.Save(_settingsPath, settings with { LastFetchDate = today.ToString("yyyy-MM-dd") });
    }

    public async Task<PollResult> RunAsync(DateTime today, CancellationToken ct = default, string trigger = "daily")
    {
        var result = await RunSourcesAsync(_sources, today, ct, trigger).ConfigureAwait(false);

        // only the scheduled run consumes the day; a manual subset run must not
        MarkRan(today);
        return result;
    }

    /// <summary>User test 12-06 (#25): how far back "check again" goes.</summary>
    public const int RecheckDays = 14;

    /// <summary>The start of a mail that says what it is about; the older mails quoted below have words of their own (12-29).</summary>
    public const int JudgedChars = 4000;

    /// <summary>The sources the scheduled run reads (the runtime picks the mail ones out of them).</summary>
    public IReadOnlyList<IInfoSource> Sources => _sources;

    /// <summary>
    /// Run only some sources (the drawer's web tile, the mail button): the same pipeline, without consuming the
    /// daily marker. Mail sources are recorded in the mail ledger as one read (design 11, F3).
    /// </summary>
    private int _running;

    /// <summary>Design 39, Z3 (R5): true while any read (mail or web) runs through the pipeline.</summary>
    public bool Busy => Volatile.Read(ref _running) > 0;

    public async Task<PollResult> RunSourcesAsync(IReadOnlyList<IInfoSource> sources, DateTime today,
        CancellationToken ct = default, string trigger = "manual", bool recheckRecent = false, IProgress<(int Done, int Total)>? progress = null)
    {
        Interlocked.Increment(ref _running);
        try
        {
            return await RunSourcesCoreAsync(sources, today, ct, trigger, recheckRecent, progress).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }

    private async Task<PollResult> RunSourcesCoreAsync(IReadOnlyList<IInfoSource> sources, DateTime today,
        CancellationToken ct, string trigger, bool recheckRecent, IProgress<(int Done, int Total)>? progress)
    {
        var fetched = 0;
        var important = 0;
        var skipped = 0;
        var proposalIds = new List<string>();
        var titles = new List<string>();

        var hasMail = _mail is not null && sources.Any(s => s.Kind == "email");
        long readId = 0;
        var startedAt = DateTimeOffset.Now;
        if (hasMail) readId = _mail!.Begin(trigger, startedAt);
        int newMails = 0, alreadyRead = 0, cards = 0, routine = 0, promo = 0, unreadable = 0, rechecked = 0, listedCount = 0;
        var (importantList, importantSince) = _important();
        var notReadList = NotRead();
        var ownAdWords = OwnAdWords();
        var reports = new List<MailSourceReport>();
        // design 55: files are listed and taken while mail is read, within one allowance for the whole read
        var allowance = hasMail && Files is not null ? FileAllowance() : null;
        int filesTaken = 0, filesLeft = 0;
        var places = new Dictionary<string, Dictionary<string, (long From, long To)>>(StringComparer.OrdinalIgnoreCase);

        // design 44: a mail account's connection stays open until its mails were handled, and closes however this ends
        await using var held = new HeldConnection();
        int looked = 0, listedSoFar = 0; // design 48, 4-6 e: "mail 3 of 20"; a source further on adds its mails to the total when it is opened
        foreach (var source in sources)
        {
            IReadOnlyList<FetchedItem> items;
            await held.TakeAsync(source as IHoldsConnection).ConfigureAwait(false);
            var remote = source as IRemoteMails;
            try
            {
                items = await source.FetchAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                if (source.Kind == "email") reports.Add(source is ImapMailSource account ? account.LastReport with { Trouble = MailTrouble.Failed }
                    : new MailSourceReport(source is ThunderbirdMailSource ? "thunderbird" : "folder", "", 0, 0, 0, MailTrouble.Failed));
                continue;
            }

            var passedOver = 0;
            listedSoFar += items.Count;
            var recheckedBefore = rechecked;

            foreach (var fetchedItem in items)
            {
                progress?.Report((++looked, listedSoFar));
                var item = fetchedItem;
                var isMail = item.Kind == "email";
                string? begun = null;
                try
                {
                    // a message that was already read is not news; the ledger remembers every key (and the key it had
                    // before the upgrade), so a daily run only reports what changed (R7)
                    var key = item.Key.Length > 0 ? item.Key : item.Source + "|" + item.Title;
                    var readUnderOldKey = !_raw.WasIngested(key) && item.AltKey is { Length: > 0 } alt && _raw.WasIngested(alt);
                    if (readUnderOldKey) _raw.MarkIngested(key, item.Source); // remembered under the new key too: a copy is not new
                    // user test 12-06 (#25): "check the last two weeks again": a mail read before, sent in the last 14 days, that never
                    // made a card is judged again; one that made a card (waiting or confirmed) is not
                    var again = recheckRecent && isMail && (readUnderOldKey || _raw.WasIngested(key))
                                && item.When is { } sent && sent.Date >= today.Date.AddDays(-RecheckDays)
                                // review C8: only a mail with a ledger row and no card; one read before the ledger existed
                                // (no row) may have made a card already, so it counts as handled
                                && _mail?.ByKey(key) is { ProposalId: null or "" };
                    // design 28: the sender on the list (R7), and on or after the start date (R8: R9 to R11 handle only these)
                    var sender = item.Mail?.From ?? MailMessageParser.SplitSender(item.From ?? string.Empty);
                    var hit = isMail ? ImportantSenders.Match(importantList, sender.Name, sender.Address) : null;
                    var listed = hit is not null && (item.When is not { } sentDay || importantSince is null || sentDay.Date >= importantSince.Value.Date);
                    var readBefore = readUnderOldKey || _raw.WasIngested(key);
                    // design 48, 4-6 b: not read, not kept, not judged again; only counted, each mail once. It is not marked as read:
                    // when the sender comes off the list the next read takes it as new
                    if (isMail && NotReadSenders.Blocks(notReadList, importantList, sender.Name, sender.Address))
                    {
                        skipped++;
                        var once = "not-read|" + key;
                        if (readBefore) alreadyRead++;
                        else if (!_raw.WasIngested(once))
                        {
                            _raw.MarkIngested(once, item.Source);
                            passedOver++;
                        }
                        continue;
                    }

                    var row = listed && readBefore && !again ? _mail?.ByKey(key) : null;
                    // R9: read before, from a listed sender, never sorted: handled once more and counted as rechecked
                    var backfill = listed && readBefore && !again && hasMail && (row is null || row.ImpSender is null);
                    // design 44, R7: only the head of a mail read before was fetched; one judged again is fetched whole now
                    if ((again || backfill) && item.Whole is { } whole)
                    {
                        if (await whole(ct).ConfigureAwait(false) is not { } full) continue;
                        item = full;
                    }

                    if (backfill && row is { ProposalId: { Length: > 0 } })
                    {
                        // a card exists: the raw text is not stored again and no new card is made; the row moves to this read
                        var known = allowance is null ? null : PartsOf(item.Mail, key, items, places, ct);
                        _mail!.Add(row with { ReadId = readId, Attachments = NamesOf(known) ?? row.Attachments }
                            with { ImpSender = hit, Topic = MailDigest.RuleTopic(_keywords, item.Title, item.Text), TopicBy = "rule",
                                   LinkHosts = item.Mail?.LinkHosts ?? [], SenderFlag = item.Mail?.SenderFlag ?? row.SenderFlag,
                                   Marked = item.Mail?.Marked ?? row.Marked, // design 55, R18
                                   CloudLinks = item.Mail?.CloudLinks ?? row.CloudLinks }); // design 55, R26
                        if (known is not null) Count(KeepFiles(key, item.Mail!.Origin!, known, auto: true, allowance!, ct, remote));
                        rechecked++;
                        listedCount++;
                        continue;
                    }

                    // with a row and no card, the "check again" path (it may make a card); with no row, no card ("before")
                    var noCardBefore = backfill && row is null;
                    if (backfill) again = true;
                    if (!again && readBefore)
                    {
                        skipped++;
                        if (isMail) alreadyRead++;
                        continue;
                    }

                    // an empty body is stored as its title line, never as nothing (R11, Q5)
                    var stored = item.Text.Trim().Length > 0 ? item.Text : item.Title.Trim().Length > 0 ? item.Title : "(no text)";
                    // review 12-23: a mail counts as read once its card and row are written. Its files are read in between, which can take a
                    // while: stopped or closed there, it was never handled and its card was lost. A mail begun before and not finished is
                    // handled without looking into its files, so a file that brings the program down does so once
                    var unfinished = isMail && !again && _raw.WasIngested(Begun + key);
                    var artifact = _raw.Put(item.Kind, item.Source, stored, item.Title);
                    if (!isMail || again) _raw.MarkIngested(key, item.Source);
                    else
                    {
                        _raw.MarkIngested(Begun + key, item.Source);
                        begun = key;
                    }
                    fetched++;
                    // review T4 (12-07): a mail judged again is not new mail
                    if (isMail && again) rechecked++;
                    else if (isMail) newMails++;

                    // what a mail is about is judged by its start: far below, the older mails of the same exchange have words of their own (12-29)
                    var start = isMail && item.Text.Length > JudgedChars ? item.Text[..JudgedChars] : item.Text;
                    var label = hit is not null ? _keywords.LabelListed(item.Title, start) : _keywords.Label(item.Title, start);
                    // design 48, 4-6 c: the student's own words decide before the program's; an important sender's mail is never folded away
                    if (isMail && hit is null && AdWords.Match(ownAdWords, item.Title, sender.Name) is not null) label = "promo";
                    if (listed) listedCount++;
                    _raw.SetLabel(artifact.Id, label);

                    var bucket = _keywords.Bucket(item.Title, start);
                    // dates come from the subject and the body only, never the headers; a year left out is the sent date's (R18)
                    var reference = item.When ?? today;
                    // when a mail quoted below was sent is no date of this one (a real mailbox, 12-29)
                    var words = isMail ? MailQuote.WithoutSent(item.Text) : item.Text;
                    var found = _keywords.FindDateWithText(item.Title + "\n" + words, reference);
                    var due = found?.Date;
                    string? unsureTime = null, nextDay = null;
                    var time = due is null ? null : _keywords.FindTime(words, out unsureTime, out nextDay);
                    // design 26 section 7 (line F's ruling 12-10 17:20, 2): a class mail is routine unless it says the class is online
                    // (an online word, a platform or a meeting link) and gives a date the program reads; then it gets a card with the
                    // link, but not when the calendar already has an entry on that day at that start. Class words are not important words
                    if (label == "routine" && due is not null
                        && InfoKeywords.OnlineClass(item.Title, item.Text, item.Mail?.Links.Select(l => (l.Url, l.Line)))
                        && !(time is not null && InCalendar?.Invoke(due.Value.ToString("yyyy-MM-dd"), time.Value.Start) == true))
                    {
                        label = "important";
                        _raw.SetLabel(artifact.Id, label);
                    }
                    // design 48, 4-4: a mail that says something moved or is called off is about an entry the calendar has; the first day it
                    // gives is the old one, so the card's day and hours are the new time's. A class mail is routine, unless it changes such an entry
                    ChangeNotice? notice = null;
                    NoticeChanges.Found? about = null;
                    if (isMail && label != "promo" && Notices is { } entries && ChangeNotice.Read(item.Title, words, reference) is { HourUnsure: false } told)
                    {
                        (notice, about) = (told, await entries.FindAsync(told, today, ct).ConfigureAwait(false));
                        if (label == "routine" && about.Fit != NoticeChanges.Fit.None)
                        {
                            label = "important";
                            _raw.SetLabel(artifact.Id, label);
                        }

                        var had = about.Fit == NoticeChanges.Fit.One ? about.Targets[0].Date : null;
                        (due, unsureTime, nextDay) = (told.Date ?? told.Clue.OldDate ?? had ?? due, null, null);
                        time = told.Kind == ChangeNoticeKind.Moved && told.Start is { } newStart ? (newStart, told.End ?? newStart) : null;
                    }

                    // design 55, R1, R15, R16: a mail that makes a card has its files taken before the card is written, so an
                    // invitation's time and place, or the one date the attachments give when the mail gives none, go into the card.
                    // The same tests as the card's below (not the past date: the invitation may move it)
                    IReadOnlyList<MailPart>? fileParts = null;
                    var partsRead = false;
                    var filesKept = false;
                    MailFileDate? fileDate = null;
                    if (isMail && hasMail && allowance is not null && item.Mail?.Origin is { } early)
                    {
                        fileParts = PartsOf(item.Mail, key, items, places, ct);
                        partsRead = true;
                        var sentOld = item.When is { } sentWhen && sentWhen.Date < today.Date.AddDays(-14);
                        var cardLikely = label == "important" && !noCardBefore
                                         && !(listed ? due is null && sentOld : item.Folder is { Length: > 0 } && sentOld)
                                         && !(due is { } bodyDue && bodyDue.Date < today.Date);
                        if (fileParts is not null && cardLikely)
                        {
                            Count(KeepFiles(key, early, fileParts, auto: listed || AtHand(early), allowance, ct, remote));
                            filesKept = true;
                            fileDate = unfinished ? null : DateFromFiles(key, today, item.When, bodyHasDate: due is not null, ct);
                        }
                    }

                    // R15: the invitation's time wins over the mail's words; a cancel or several events fill in nothing.
                    // R16: one item in the attachments fills the card when the mail gave no date
                    if (fileDate is { Source: MailDateSource.Invite or MailDateSource.File, Date: { } fromFile })
                    {
                        found = null;
                        nextDay = null;
                        due = fromFile;
                        time = fileDate.Start is { } fileStart ? (fileStart, fileDate.End ?? fileStart) : null;
                    }
                    else if (fileDate is { Source: MailDateSource.InviteCancelled or MailDateSource.InviteMany })
                    {
                        found = null;
                        due = null;
                        time = null;
                    }

                    // design 48, 4-4 R6: an invitation taken back is about its own entry; a new time in an invitation wins over the mail's words
                    if (fileDate is { Source: MailDateSource.InviteCancelled, CalledOff: { } off } && Notices is { } notices && label == "important")
                    {
                        notice = ChangeNotice.Of(off);
                        about = await notices.FindAsync(notice, today, ct).ConfigureAwait(false);
                    }
                    else if (fileDate is { Source: MailDateSource.Invite, Date: { } invited } && notice is { Kind: ChangeNoticeKind.Moved })
                        notice = notice with { Date = invited, Start = fileDate.Start, End = fileDate.End, EndAssumed = fileDate.EndAssumed, Place = fileDate.Place };

                    // a homework or fee notice's clock time is when it is due, never an event of its own (design 12, R13); an
                    // invitation's event is an event (R15), and a file's item says its own end (R16)
                    var isRange = fileDate is { Start: not null } timed
                        ? !timed.EndAssumed && time is not null && time.Value.Start != time.Value.End
                        : notice is not null ? time is not null && !notice.EndAssumed && time.Value.Start != time.Value.End
                        : time is not null && InfoKeywords.IsRange(words) && time.Value.Start != time.Value.End;
                    var timeKind = time is null ? "none"
                        : fileDate?.Source != MailDateSource.Invite && (bucket is "作业" or "行政" || time.Value.Start == "23:59") ? "deadline"
                        : isRange ? "range"
                        : "start";
                    if (timeKind == "deadline" && isRange) time = (time!.Value.End, time.Value.End);
                    // R15, R16: the place the invitation or the file's line gives (none when it gives none: the mail's may be another)
                    var place = fileDate is { Source: MailDateSource.Invite or MailDateSource.File, Date: not null }
                        ? fileDate.Place
                        : fileDate is { Source: MailDateSource.InviteCancelled or MailDateSource.InviteMany } ? null
                        : notice is { Kind: ChangeNoticeKind.Moved } ? notice.Place
                        : _keywords.FindPlace(item.Text);
                    string? proposalId = null;
                    string? skipReason = null;
                    string? proposedStart = null, proposedEnd = null;

                    if (label == "important")
                    {
                        important++;
                        // design 12, R13: no date or clock time the source did not state; one name for the task and its
                        // entry; an entry only for a dated, timed exam, event or notice (a deadline shows on its day already)
                        var name = SensitiveContentChecker.ClipSafely(_keywords.Headline(item.Title, item.Text), 60);
                        var isEvent = due is not null && time is not null && timeKind is "range" or "start";
                        // the coordinator's list 1113, 3 (Fable): an all-day invitation is one all-day entry, its times empty; one over several
                        // days is put on the first, and the card says until when
                        var allDay = fileDate is { Source: MailDateSource.Invite, Date: not null, Start: null };
                        var changes = new List<Change>
                        {
                            new(BuiltinTools.TargetTasksAdd, System.Text.Json.JsonSerializer.Serialize(new
                            {
                                title = name,
                                due = due?.ToString("yyyy-MM-dd"),
                                level = "mid",
                                note = PromptLanguage.L(
                                    $"抓取自 {item.Source}" + (place is null ? "" : $"，地点：{place}")
                                    + (unsureTime is null ? "" : $"；{(isMail ? "信里" : "原文")}写的是「{unsureTime}」，没说上午还是下午"),
                                    $"Fetched from {item.Source}" + (place is null ? "" : $", place: {place}")
                                    + (unsureTime is null ? "" : $"; {(isMail ? "the mail" : "the text")} says \"{unsureTime}\", without morning or afternoon"),
                                    $"Diambil daripada {item.Source}" + (place is null ? "" : $", tempat: {place}") + (unsureTime is null ? "" : $"; {(isMail ? "e-mel" : "teks")} menyatakan \"{unsureTime}\", tanpa menyebut pagi atau petang")),
                            })),
                        };

                        if (allDay)
                        {
                            (proposedStart, proposedEnd) = (string.Empty, string.Empty);
                            changes = [new Change(PlannerTools.TargetScheduleAdd, System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
                            {
                                ["date"] = due!.Value.ToString("yyyy-MM-dd"), ["start"] = proposedStart, ["end"] = proposedEnd, ["title"] = name, ["place"] = place,
                            }))];
                        }

                        // design 26, R9, R4, R5, R11, R12: the class link the mail gives (addresses in the body and an HTML mail's link
                        // words, the one by the date when there are several) and, when the mail names no place, the online one
                        string? link = null, online = null;
                        IReadOnlyList<string> linkChoices = [];
                        var eventPlace = place;
                        if (isEvent)
                        {
                            (link, linkChoices) = MeetingLinks.Pick(item.Text, found is { } foundAt ? BodyLine(item.Title, item.Text, foundAt.Index) : null,
                                item.Mail?.Links.Select(l => (l.Url, l.Line)));
                            online = MeetingLinks.PlatformOf(item.Title + "\n" + item.Text, link, linkChoices);
                            if (place is null && online is not null) eventPlace = MeetingLinks.OnlinePlace(online);
                            proposedStart = time!.Value.Start;
                            proposedEnd = time.Value.End;
                            changes.Add(new Change(PlannerTools.TargetScheduleAdd,
                                System.Text.Json.JsonSerializer.Serialize(MeetingLinks.WithLinkKeys(new Dictionary<string, object?>
                                {
                                    ["date"] = due!.Value.ToString("yyyy-MM-dd"),
                                    ["start"] = proposedStart,
                                    ["end"] = proposedEnd,
                                    ["title"] = name,
                                    ["place"] = eventPlace,
                                }, link, linkChoices, online))));
                        }

                        // design 48, 4-4: the change of the entry it is about, or the new entry with the question which one it is (R5)
                        var card = notice is not null && about is not null && Notices is { } made ? made.CardFor(notice, about, changes) : null;
                        if (card is not null) changes = [.. card.Changes];
                        // the card changes what waits there already: that is what the mail proposed, not a correction of the student's
                        if (card is { WaitingId: not null } && changes.FirstOrDefault(c => c.Target == PlannerTools.TargetScheduleAdd) is { } entry)
                            (proposedStart, proposedEnd) = (NoticeChanges.Text(entry.Payload, "start"), NoticeChanges.Text(entry.Payload, "end"));

                        // the pending card leads with the brief: date/time first, then the category
                        var title = card?.Title ?? _keywords.Brief(item.Title, item.Text, due, isEvent ? time : null);
                        // a web page is a notice, not mail (plan defect 24)
                        // design 28, R23: a listed sender's card says so
                        var tag = item.Kind == "web"
                            ? PromptLanguage.L("重要通知", "Important notice")
                            : hit is not null ? PromptLanguage.L("重要发件人", "Important sender")
                            : PromptLanguage.L("重要邮件", "Important mail");
                        var fromLine = string.IsNullOrWhiteSpace(item.From)
                            ? ""
                            : PromptLanguage.L($"发件人：{item.From}\n", $"From: {item.From}\n", $"Daripada: {item.From}\n");
                        // the sent time on this computer's clock (Q3)
                        var whenLine = item.When is { } when
                            ? PromptLanguage.L($"时间：{when:yyyy-MM-dd HH:mm}\n", $"Received: {when:yyyy-MM-dd HH:mm}\n", $"Diterima: {when:yyyy-MM-dd HH:mm}\n")
                            : "";
                        var description = PromptLanguage.L(
                                              $"{tag} · {bucket}\n来源：{item.Source}\n",
                                              $"{tag} · {InfoKeywords.BucketLabel(bucket)}\nSource: {item.Source}\n", $"{tag} · {InfoKeywords.BucketLabel(bucket)}\nSumber: {item.Source}\n") +
                                          fromLine + whenLine +
                                          (eventPlace is null ? "" : PromptLanguage.L($"地点：{eventPlace}\n", $"Place: {eventPlace}\n", $"Tempat: {eventPlace}\n")) +
                                          (isEvent && nextDay is not null ? T142(nextDay, isMail) + "\n" : "") + (card?.Line is { } line ? line + "\n" : "") + "\n" +
                                          ShownBody(item.Text);

                        // design 11, R37 (F15): a change already waiting in To confirm gets no second card;
                        // the mail is still logged, pointing at the card already there
                        var same = isMail
                            ? changes.Select(c => BuiltinTools.WaitingAlready(_gate, c.Target, c.Payload)).FirstOrDefault(p => p is not null)
                            : null;
                        // review 12-24: a web page is read again whenever its text differs, a visitor counter or a date is enough, and
                        // each time the same card came back, also after it was confirmed or ignored. The very same thing is asked once
                        same ??= _gate.All().LastOrDefault(p => p.Changes.Count == changes.Count
                            && changes.All(c => p.Changes.Any(x => string.Equals(x.Target, c.Target, StringComparison.OrdinalIgnoreCase) && x.Payload == c.Payload))
                            && (!isMail || p.Status == ProposalStatus.Pending));
                        // design 11, R41 (F12): Thunderbird mail sent more than 14 days before today and any mail whose
                        // date has passed get no card. Mail with no sent time is not old; the folder source is not filtered by age.
                        if (noCardBefore)
                            skipReason = "before";
                        // design 28, R10: a listed mail with a date of today or later makes a card however old the mail is
                        else if (listed && due is { } listedDue)
                            skipReason = listedDue.Date < today.Date ? "past" : null;
                        else if (listed)
                            skipReason = item.When is { } listedSent && listedSent.Date < today.Date.AddDays(-14) ? "old" : null;
                        else if (isMail && item.Folder is { Length: > 0 } && item.When is { } sentAt && sentAt.Date < today.Date.AddDays(-14))
                            skipReason = "old";
                        else if (isMail && due is { } dueDay && dueDay.Date < today.Date)
                            skipReason = "past";
                        if (skipReason is not null)
                        {
                            // logged, not proposed
                        }
                        else if (card is { Same: true })
                        {
                            skipReason = "same"; // design 48, 4-4: the calendar is like that already
                        }
                        else if (card?.WaitingId is { } waitingId && _gate.Revise(waitingId, changes, card.Title, description).Ok)
                        {
                            proposalId = waitingId; // R4: the card that waits for the same entry is changed, no second one
                            skipReason = "changed";
                        }
                        else if (same is not null)
                        {
                            proposalId = same.Id;
                            skipReason = "duplicate";
                        }
                        else
                        {
                            var proposal = _gate.ProposeSet(title, description, changes, tag: tag);
                            _raw.LinkProposal(artifact.Id, proposal.Id); // design 06, F10: the card can offer this text
                            proposalId = proposal.Id;
                            proposalIds.Add(proposal.Id);
                            titles.Add(item.Title);
                            if (isMail) cards++;
                        }
                    }
                    else if (isMail)
                    {
                        if (label == "promo") promo++;
                        else routine++;
                    }

                    if (isMail && hasMail)
                    {
                        var mail = item.Mail;
                        // design 55: the files as the mail holds them; their names replace the parser's, so both places agree
                        var parts = partsRead ? fileParts : allowance is null ? null : PartsOf(mail, key, items, places, ct);
                        _mail!.Add(new MailFacts(key, readId, artifact.Id,
                            item.SourceKind ?? (item.Folder is { Length: > 0 } ? "thunderbird" : "folder"),
                            item.Mailbox ?? item.Source, item.Folder ?? "",
                            mail?.Subject ?? item.Title, mail?.From.Name ?? "", mail?.From.Address ?? "",
                            mail?.SentAt ?? (item.When is { } w ? new DateTimeOffset(w) : null),
                            MailMessageParser.Preview(mail?.Body ?? item.Text), NamesOf(parts) ?? mail?.Attachments ?? [], mail?.BodyWasHtml ?? false,
                            mail?.BodyTruncated ?? false, label, InfoKeywords.Category(bucket),
                            due?.ToString("yyyy-MM-dd"), time?.Start, timeKind == "range" ? time?.End : null, place,
                            fileDate is { Source: MailDateSource.File, Line: { } fileLine } ? fileLine
                            : notice is not null ? notice.Said
                            : found is { } f ? InfoKeywords.EvidenceLine(item.Title + "\n" + item.Text, f.Index) : null,
                            timeKind, due?.ToString("yyyy-MM-dd"), proposedStart, proposedEnd, proposalId, skipReason)
                        {
                            // design 28, R11
                            ImpSender = listed ? hit : null,
                            Topic = listed ? MailDigest.RuleTopic(_keywords, item.Title, item.Text) : null,
                            TopicBy = listed ? "rule" : null,
                            LinkHosts = listed ? mail?.LinkHosts ?? [] : [],
                            SenderFlag = mail?.SenderFlag,
                            Marked = mail?.Marked ?? [], // design 55, R18: what the sender marked, for the top of the mail's text
                            CloudLinks = mail?.CloudLinks ?? [], // design 55, R26: listed after the mail's files
                            DateFrom = fileDate?.ToJson(), // design 55, R15, R16: the card's line says where the date came from
                        });
                        // R1: taken now when the sender is on the list, the mail made a card, or the sender marked it important
                        // and it is not advertising; otherwise only listed (R2). A card mail's were taken before its card
                        if (parts is not null && !filesKept)
                            Count(KeepFiles(key, mail!.Origin!, parts,
                                listed || ((proposalId is not null || (mail.SenderFlag == "high" && label != "promo")) && AtHand(mail.Origin!)), allowance!, ct, remote));
                    }

                    Finished();
                }
                catch (OperationCanceledException)
                {
                    // stopped by the student: the next read takes this mail up again, its files too
                    if (begun is not null && _mail?.ByKey(begun) is null) _raw.ForgetIngested(Begun + begun);
                    else Finished();
                    throw;
                }
                catch
                {
                    // one mail that cannot be handled is skipped and counted; the rest go on (R29)
                    if (isMail) unreadable++;
                    Finished();
                }

                void Finished()
                {
                    if (begun is null) return;
                    _raw.MarkIngested(begun, item.Source);
                    _raw.ForgetIngested(Begun + begun);
                }
            }

            // after the mails: an account's report also counts what could not be fetched while they were handled (design 44)
            if (source.Kind == "email")
            {
                var report = (source is IMailSourceReport reporting ? reporting.LastReport : new MailSourceReport("folder", "", items.Count, 0, 0, MailTrouble.None)) with { NotRead = passedOver };
                reports.Add(rechecked > recheckedBefore ? report with { Rechecked = rechecked - recheckedBefore } : report);
            }

            // design 55, section 7: of a mail on the network only an important sender's files are fetched while reading; a mail that
            // came whole (up to 256 KB) already has its files here, so R1 applies to it as to a mail on this computer
            bool AtHand(MailOrigin origin) => !ImapRules.IsRef(origin.Path) || remote?.AtHand(origin.Path) == true;
        }

        await held.TakeAsync(null).ConfigureAwait(false);

        MailReadOutcome? outcome = null;
        if (hasMail)
        {
            var mailSources = reports;
            var trouble = mailSources.Count > 0 && mailSources.All(r => r.Trouble != MailTrouble.None)
                ? mailSources[0].Trouble
                : MailTrouble.None;
            outcome = new MailReadOutcome(readId, startedAt, trigger, newMails, alreadyRead, cards, routine, promo,
                unreadable + mailSources.Sum(r => r.Unreadable), mailSources.Sum(r => r.LeftOut), trouble, mailSources)
                { Rechecked = rechecked, Listed = listedCount, FilesTaken = filesTaken, FilesLeft = filesLeft };
            _mail!.End(outcome);
            // design 48, 4-6 a: mail programs also write to their files when nothing came in; such a look is not "the last read"
            if (trigger == "watch" && outcome is { NewMails: 0, Listed: 0, Unreadable: 0 } && mailSources.All(r => r is { NotRead: 0, Trouble: MailTrouble.None or MailTrouble.FolderEmpty }))
                _mail.Drop(readId);
        }

        return new PollResult(fetched, important, proposalIds, titles, sources.Count, skipped)
        {
            Mail = outcome, Missed = sources.OfType<WebInfoSource>().SelectMany(s => s.Missed).ToList(),
        };

        void Count((int Taken, int Left) files)
        {
            filesTaken += files.Taken;
            filesLeft += files.Left;
        }
    }

    /// <summary>The source whose connection is open now; the one before it is let go when the next begins, or when the read ends.</summary>
    private sealed class HeldConnection : IAsyncDisposable
    {
        private IHoldsConnection? _source;

        public async Task TakeAsync(IHoldsConnection? next)
        {
            var before = _source;
            _source = next;
            if (before is not null) await before.ReleaseAsync().ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync() => await TakeAsync(null).ConfigureAwait(false);
    }

    /// <summary>
    /// Design 55: a mail's files where it was read (R27); null when it was not read from a file or cannot be read again. A mailbox
    /// mail read line by line (an important sender's) has no place yet: the first of a mailbox finds all of them in one walk.
    /// </summary>
    private static IReadOnlyList<MailPart>? PartsOf(ParsedMail? mail, string key, IReadOnlyList<FetchedItem> items,
        Dictionary<string, Dictionary<string, (long From, long To)>> places, CancellationToken ct)
    {
        if (mail?.Origin is not { } origin) return null;
        try
        {
            if (origin is { Mailbox: true, From: < 0 } && mail.MessageId.Length > 0)
            {
                if (!places.TryGetValue(origin.Path, out var known))
                    places[origin.Path] = known = ThunderbirdMail.SpansOf(origin.Path, items
                        .Where(i => i.Mail?.Origin is { Mailbox: true, From: < 0 } o && string.Equals(o.Path, origin.Path, StringComparison.OrdinalIgnoreCase))
                        .Select(i => i.Mail!.MessageId), ct);
                if (!known.TryGetValue(mail.MessageId, out var at)) return null;
                origin = origin with { From = at.From, To = at.To };
            }

            return MailFileStore.ListParts(origin, key, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;   // the mail keeps the names the parser found
        }
    }

    /// <summary>
    /// Design 55, R15, R16: what a mail's taken files say about its date, by rules only. An invitation's event wins over the
    /// mail's own words (R15); the attachments are read only when the mail gives no date (R16), and each one read keeps how
    /// many dated items it holds. A file that cannot be read is passed over.
    /// </summary>
    private MailFileDate? DateFromFiles(string key, DateTime today, DateTime? sent, bool bodyHasDate, CancellationToken ct)
    {
        List<MailFile> taken;
        try
        {
            taken = Files!.OfMail(key).Where(f => f.State == MailFileState.Taken).OrderBy(f => f.Ord).ToList();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }

        foreach (var invite in taken.Where(f => f.Kind == MailFileKind.Calendar))
        {
            try
            {
                if (Files.TextOf(invite.Id, 512 * 1024) is { } ics && MailFileDates.FromInvite(invite.Name, IcsReader.Read(ics.Text), today) is { } fromInvite)
                    return fromInvite;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // an invitation that cannot be read says nothing
            }
        }

        if (bodyHasDate) return null;
        var read = new List<(string Name, bool Paged, IReadOnlyList<MailFileItem> Items)>();
        foreach (var file in taken.Where(f => !f.InText && MailFileDates.Readable(f.Name)))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                // review 12-23: a PDF that never ends does not hold up the whole read; its count stays unknown, 「认日程」 can still try it
                BeforeFileRead?.Invoke();
                ct.ThrowIfCancellationRequested();
                var reading = Task.Run(() => MailFileDates.PagesOf(Files!, file), ct);
                if (!reading.Wait(FileReadLimit, ct) || reading.Result is not { } pages) continue;
                var items = MailFileDates.ItemsIn(pages.Pages, today, sent);
                Files.SetDatesFound(file.Id, items.Count);
                read.Add((file.Name, pages.Paged, items));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // a file that cannot be read is passed over; its count stays unknown
            }
        }

        return MailFileDates.FromFiles(read);
    }

    /// <summary>How long one attachment may take to be read for its dates while mail is read.</summary>
    public static TimeSpan FileReadLimit { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>For the self-tests: called just before a file is read for its dates.</summary>
    public static Action? BeforeFileRead { get; set; }

    /// <summary>Before a mail's key: it was begun and not finished.</summary>
    private const string Begun = "begun|";

    /// <summary>The names the ledger keeps: the files the program shows (R8), cleaned (R11).</summary>
    private static IReadOnlyList<string>? NamesOf(IReadOnlyList<MailPart>? parts) =>
        parts?.Where(MailFileStore.Shown).Select(p => MailFileRules.SafeName(p.Name)).Take(MailMessageParser.MaxAttachmentNames).ToList();

    /// <summary>Design 55: records a mail's files and, when <paramref name="auto"/> (R1), takes them within the allowance (R3, R4).</summary>
    private (int Taken, int Left) KeepFiles(string key, MailOrigin origin, IReadOnlyList<MailPart> parts, bool auto,
        MailFileAllowance allowance, CancellationToken ct, IRemoteMails? remote)
    {
        try
        {
            var rows = Files!.Record(key, MailFileStore.SourceRefOf(origin, key), parts);
            if (auto) rows = Files.TakeAuto(key, allowance, ct, remote);
            var taken = rows.Count(r => r.State == MailFileState.Taken);
            return (taken, rows.Count - taken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return (0, 0);   // the mail itself was read; its files can be taken later
        }
    }
}

/// <summary>
/// The web list as the settings page edits it: add and remove pages, and approve the domains that
/// may actually be read. Adding a URL does not start reading it — that is the point, and it is the
/// same rule the cookie plugin on this machine follows for a new site.
/// </summary>
public sealed class WebSourcesService
{
    private readonly string _settingsPath;

    public WebSourcesService(string settingsPath) => _settingsPath = settingsPath;

    public IReadOnlyList<string> Urls => SettingsStore.Load(_settingsPath).WebSources ?? [];

    /// <summary>Domains the person approved; a URL outside these is never fetched.</summary>
    public IReadOnlyList<string> AllowedDomains =>
        SettingsStore.Load(_settingsPath).WebAllowedDomains ?? [];

    public bool IsAllowed(string url) =>
        WebReader.HostOf(url) is { Length: > 0 } host &&
        AllowedDomains.Any(d => WebReader.DomainAllows(d, host));

    /// <summary>The host a URL belongs to: what the person approves.</summary>
    public static string HostOf(string url) => WebReader.HostOf(url);

    public (bool Ok, string Message) Add(string url)
    {
        url = (url ?? "").Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return (false, PromptLanguage.L("请填写 http(s) 开头的网址。", "Enter an address that starts with http(s)."));

        var settings = SettingsStore.Load(_settingsPath);
        var urls = (settings.WebSources ?? []).ToList();
        if (urls.Contains(url)) return (true, PromptLanguage.L("这个网址已经在列表里了", "This address is already in the list"));

        urls.Add(url);
        SettingsStore.Save(_settingsPath, settings with { WebSources = urls });

        var approved = IsAllowed(url);
        return (true, approved
            ? PromptLanguage.L($"已添加 {uri.Host}", $"Added {uri.Host}", $"{uri.Host} ditambah")
            : PromptLanguage.L($"已添加 {uri.Host}，但还没有允许读取这个域名（点「允许此域名」之后才会读）。",
                $"Added {uri.Host}, but this domain is not allowed yet (it is read only after you click \"Allow domain\").",
                $"{uri.Host} ditambah, tetapi domain ini belum dibenarkan (domain ini hanya dibaca selepas anda mengklik \"Benarkan domain\")."));
    }

    public bool Remove(string url)
    {
        var settings = SettingsStore.Load(_settingsPath);
        var urls = (settings.WebSources ?? []).Where(u => u != url).ToList();
        SettingsStore.Save(_settingsPath, settings with { WebSources = urls });
        return true;
    }

    /// <summary>Approve one domain (exact host, or a parent domain to cover its subdomains).</summary>
    public (bool Ok, string Message) Allow(string domainOrUrl)
    {
        var domain = (domainOrUrl ?? string.Empty).Trim().TrimStart('.');
        if (domain.Contains("://", StringComparison.Ordinal)) domain = HostOf(domain);
        if (domain.Length == 0) return (false, PromptLanguage.L("请填写要允许的域名。", "Enter the domain to allow."));

        var settings = SettingsStore.Load(_settingsPath);
        var domains = (settings.WebAllowedDomains ?? []).ToList();
        if (domains.Any(d => WebReader.DomainAllows(d, domain))) return (true, PromptLanguage.L($"{domain} 已经在允许列表里",
            $"{domain} is already on the allowed list", $"{domain} sudah ada dalam senarai yang dibenarkan"));

        domains.Add(domain.ToLowerInvariant());
        SettingsStore.Save(_settingsPath, settings with { WebAllowedDomains = domains });
        return (true, PromptLanguage.L($"已允许读取 {domain}", $"Reading {domain} is now allowed", $"{domain} kini boleh dibaca"));
    }

    public (bool Ok, string Message) Revoke(string domain)
    {
        var settings = SettingsStore.Load(_settingsPath);
        // every entry that lets this host be read goes, a parent domain too: "no longer read" has to be true
        var domains = (settings.WebAllowedDomains ?? [])
            .Where(d => !WebReader.DomainAllows(d, domain))
            .ToList();
        SettingsStore.Save(_settingsPath, settings with { WebAllowedDomains = domains });
        return (true, PromptLanguage.L($"已撤销 {domain}", $"Withdrew {domain}", $"Kebenaran untuk {domain} ditarik balik"));
    }
}

/// <summary>Default sources built from settings: configured pages plus an inbox folder.</summary>
public static class InfoSources
{
    public static IReadOnlyList<IInfoSource> From(AppSettings settings, HttpMessageHandler? handler = null,
        Func<string, string?>? cookieFor = null, Func<PortalReadLog?>? log = null)
    {
        var sources = new List<IInfoSource>();

        // Thunderbird first: it is the path that works for every mailbox, because the user
        // already logged in there and Thunderbird keeps the mail on disk
        if (settings.UseThunderbird)
            sources.Add(new ThunderbirdMailSource());

        if (settings.WebSources is { Count: > 0 })
        {
            // the same gate the settings page uses: nothing is read from an unapproved domain
            var allowed = settings.WebAllowedDomains ?? [];
            var reader = new WebReader(
                handler is null ? new HttpWebFetcher() : new HttpWebFetcher(handler),
                () => allowed,
                cookieFor,
                log);
            sources.Add(new WebInfoSource(settings.WebSources, reader));
        }

        if (!string.IsNullOrWhiteSpace(settings.InboxPath))
            sources.Add(new InboxInfoSource(settings.InboxPath!));

        return sources;
    }
}
