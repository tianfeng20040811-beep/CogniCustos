using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 22, R1: what the local model fills in for one sentence. It copies words from the sentence and nothing else; every date and
/// clock time is read from those words by the program (R4).
/// </summary>
public sealed record IntentFrameValue(
    string Act,
    string Kind,
    IReadOnlyList<int> Which,
    bool All,
    string DateText,
    string TimeText,
    string TitleText,
    string PlaceText);

/// <summary>
/// Design 22, R4: what the program read from a frame. <see cref="Dates"/> and <see cref="Times"/> hold every different reading of the
/// whole sentence when the frame named none and there was more than one (R15d asks which).
/// </summary>
public sealed record FrameReading(
    DateTime? Date,
    string? DateWords,
    string? Start,
    string? End,
    bool EndAssumed,
    string? TimeWords,
    bool AmPmUnclear,
    bool TimeUnread,
    IReadOnlyList<(string Text, DateTime Date)> Dates,
    IReadOnlyList<(string Text, string Start, string End, bool EndAssumed)> Times,
    DateClash? Clash = null,
    string? EndOnly = null,
    bool Backwards = false,
    string? Overnight = null,
    bool Choice = false)   // 22a D2 (C02): the dates are two readings of one date ("next Friday"); the student picks one, never both
{
    public bool HasTime => Start is not null && !AmPmUnclear;
    public bool SeveralDates => Dates.Count > 1;
    public bool SeveralTimes => Times.Count > 1;
}

/// <summary>22a D4 (C02): a written date and the weekday written with it that do not agree ("12月18日周四", the 18th is a Friday).</summary>
public sealed record DateClash(string Written, DateTime Date, string SaidDay, DateTime ByWeekday);

/// <summary>Design 22, R1–R4: the frame's shape, the prompt, the strict parser, the check against the sentence, and the reading.</summary>
public static class IntentFrame
{
    public static readonly IReadOnlyList<string> Acts = ["add", "pick", "supply", "change", "cancel", "ask", "chat"];
    public static readonly IReadOnlyList<string> Kinds = ["event", "task"];

    /// <summary>R1: the longest span the model may copy.</summary>
    public const int MaxSpan = 40;

    /// <summary>R2: the most tokens one frame may take.</summary>
    public const int MaxTokens = 160;

    /// <summary>R23: the longest student sentence put into the suffix.</summary>
    public const int MaxMessage = 300;

    private static string Alternatives(IEnumerable<string> words) => string.Join(" | ", words.Select(w => "\"\\\"" + w + "\\\"\""));

    /// <summary>R2: the bundled model's grammar, field order fixed.</summary>
    public static readonly string Gbnf = string.Join('\n',
        "root ::= \"{\" \"\\\"act\\\": \" act \", \\\"kind\\\": \" kind \", \\\"which\\\": \" which \", \\\"all\\\": \" bool \", \\\"date_text\\\": \" str \", \\\"time_text\\\": \" str \", \\\"title_text\\\": \" str \", \\\"place_text\\\": \" str \"}\"",
        "act ::= " + Alternatives(Acts),
        "kind ::= " + Alternatives(Kinds),
        "which ::= \"[]\" | \"[\" num (\", \" num){0,4} \"]\"",
        "num ::= [1-9]",
        "bool ::= \"true\" | \"false\"",
        "str ::= \"\\\"\" ch{0," + MaxSpan + "} \"\\\"\"",
        "ch ::= [^\"\\\\\\n\\r]");

    /// <summary>R2: the same shape as a JSON schema, for Ollama's <c>format</c>.</summary>
    public static readonly string JsonSchema = JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["type"] = "object",
        ["properties"] = new Dictionary<string, object>
        {
            ["act"] = new { type = "string", @enum = Acts },
            ["kind"] = new { type = "string", @enum = Kinds },
            ["which"] = new { type = "array", items = new { type = "integer", minimum = 1, maximum = 9 }, maxItems = 5 },
            ["all"] = new { type = "boolean" },
            ["date_text"] = new { type = "string", maxLength = MaxSpan },
            ["time_text"] = new { type = "string", maxLength = MaxSpan },
            ["title_text"] = new { type = "string", maxLength = MaxSpan },
            ["place_text"] = new { type = "string", maxLength = MaxSpan },
        },
        ["required"] = new[] { "act", "kind", "which", "all", "date_text", "time_text", "title_text", "place_text" },
    });

    /// <summary>Design 40, 10.2-1: the one constrained output that keeps the built-in model's computed prefix.</summary>
    public static ConstrainedOutput Output { get; } = new(Gbnf, JsonSchema, MaxTokens, KeepPrefix: true);

    /// <summary>
    /// R23: the per-turn suffix, six lines. <paramref name="waiting"/> is the slot the open frame waits for (null: none),
    /// <paramref name="candidates"/> the program's own candidate lines, <paramref name="staged"/> what was already put under To confirm.
    /// Never the picture's or the notice's full text (R22).
    /// </summary>
    public static string Suffix(DateTime today, string? waiting, IReadOnlyList<string> candidates, bool justImage, string? staged, string message)
    {
        var said = Regex.Replace(message ?? string.Empty, @"\s+", " ").Trim();
        if (said.Length > MaxMessage) said = said[..MaxMessage];
        var list = candidates.Count == 0 ? "无" : string.Join("；", candidates.Take(9).Select((c, i) => $"{i + 1}. {OneLine(c)}"));
        return string.Join('\n',
            $"今天：{today:yyyy-MM-dd} {RelativeDates.WeekdayName(today)}",
            $"在等：{(string.IsNullOrWhiteSpace(waiting) ? "无" : waiting)}",
            $"候选：{list}",
            $"刚发图片：{(justImage ? "是" : "否")}",
            $"已提：{(string.IsNullOrWhiteSpace(staged) ? "无" : OneLine(staged))}",
            $"学生：{said}");
    }

    private static string OneLine(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    /// <summary>
    /// R2: strict reading. The whole answer is one object with every field of the right type, act and kind in their lists; anything
    /// else (prose around it, a cut-off object, a missing field) is a failure (null). Extra fields are not read.
    /// </summary>
    public static IntentFrameValue? Parse(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (!text.StartsWith('{') || !text.EndsWith('}')) return null;
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? Str(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var act = Str("act");
            var kind = Str("kind");
            var spans = new[] { Str("date_text"), Str("time_text"), Str("title_text"), Str("place_text") };
            if (act is null || !Acts.Contains(act) || kind is null || !Kinds.Contains(kind) || spans.Any(s => s is null)) return null;
            if (!root.TryGetProperty("all", out var all) || all.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
            if (!root.TryGetProperty("which", out var which) || which.ValueKind != JsonValueKind.Array) return null;
            var picks = new List<int>();
            foreach (var n in which.EnumerateArray())
            {
                if (n.ValueKind != JsonValueKind.Number || !n.TryGetInt32(out var i)) return null;
                picks.Add(i);
            }

            return new IntentFrameValue(act, kind, picks, all.GetBoolean(), spans[0]!, spans[1]!, spans[2]!, spans[3]!);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>R3: whitespace out, full-width to half-width, English lower case.</summary>
    public static string Normalize(string? s)
    {
        var folded = (s ?? string.Empty).Normalize(NormalizationForm.FormKC);
        var b = new StringBuilder(folded.Length);
        foreach (var c in folded)
            if (!char.IsWhiteSpace(c)) b.Append(char.ToLowerInvariant(c));
        return b.ToString();
    }

    /// <summary>
    /// R3: a span that is not in the sentence is emptied; numbers out of range leave; with no candidates which and all are cleared; a
    /// title that is only dates, times and the request itself is emptied.
    /// </summary>
    public static IntentFrameValue Check(IntentFrameValue frame, string message, int candidates)
    {
        var said = Normalize(message);
        string Keep(string span)
        {
            var s = span.Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (s.Length > MaxSpan) s = s[..MaxSpan];
            return s.Length > 0 && said.Contains(Normalize(s), StringComparison.Ordinal) ? s : string.Empty;
        }

        var which = candidates == 0 ? [] : frame.Which.Where(i => i >= 1 && i <= candidates).Distinct().Take(5).ToList();
        var title = Keep(frame.TitleText);
        if (title.Length > 0)
        {
            var bare = WithoutDatesAndTimes(title);
            if (Regex.Replace(bare, @"[\s\p{P}\p{S}]", string.Empty).Length == 0 || CogniCustosRuntime.OnlyAsksToAdd(bare)) title = string.Empty;
        }

        return frame with
        {
            Which = which,
            All = candidates > 0 && frame.All,
            DateText = Keep(frame.DateText),
            TimeText = Keep(frame.TimeText),
            TitleText = title,
            PlaceText = Keep(frame.PlaceText),
        };
    }

    /// <summary>The words left once every date and clock time the program reads is taken out (R3, R10).</summary>
    public static string WithoutDatesAndTimes(string text)
    {
        var t = text ?? string.Empty;
        foreach (var (words, _) in ImageEvents.DatesIn(t, TurnClock.Today)) t = t.Replace(words, " ", StringComparison.Ordinal);
        foreach (var time in AllTimes(t)) t = t.Replace(time.Text, " ", StringComparison.Ordinal);
        return Regex.Replace(t, @"\s+", " ").Trim();
    }

    /// <summary>Every clock time the image reader finds in <paramref name="text"/>, left to right, each read once.</summary>
    public static IReadOnlyList<(string Text, string Start, string End, bool EndAssumed, bool AmPmUnclear)> AllTimes(string text)
    {
        var found = new List<(string, string, string, bool, bool)>();
        var rest = text ?? string.Empty;
        for (var i = 0; i < 6 && ImageEvents.TimeOf(rest) is { } t && t.Text.Length > 0; i++)
        {
            found.Add(t);
            var at = rest.IndexOf(t.Text, StringComparison.Ordinal);
            if (at < 0) break;
            rest = rest[..at] + new string(' ', t.Text.Length) + rest[(at + t.Text.Length)..];
        }

        return found;
    }

    /// <summary>
    /// R4: dates and times are read by the program's own readers, from the spans or, when a span is empty, from the whole sentence
    /// (exactly one reading is used; two or more different ones are handed back for R15d). Only a start: the end is an hour later.
    /// </summary>
    public static FrameReading Read(IntentFrameValue frame, string message, DateTime today, bool fresh = false)
    {
        today = today.Date;
        DateTime? date = null;
        string? dateWords = null;
        IReadOnlyList<(string, DateTime)> dates = [];
        // design 22a, L1: the program's reading of the whole sentence comes first. One date in the sentence: that one, whatever
        // the model copied. Several: the model's span says which, when it reads as one of them; else they are handed back
        var saidDates = ImageEvents.DatesIn(message, today).GroupBy(d => d.Date).Select(g => g.First()).ToList();
        var spanDates = frame.DateText.Length > 0 ? ImageEvents.DatesIn(frame.DateText, today) : [];
        // 12-16 Fable on C04 (N4 with a month): "12月15日到17日", "12/15-17", "Dec 15 to 17", "15–17 Dec" give both ends before any single date
        if (fresh && ImageEvents.MonthDayRange(message, today) is { } monthRange) dates = monthRange;
        else if (saidDates.Count == 1) (dateWords, date) = (saidDates[0].Text, saidDates[0].Date);
        // 22a N1, N3 (C04): for a new thing, several dates said are all offered (T11); the model's span does not pick one
        else if (spanDates.Count > 0 && !(fresh && saidDates.Count > 1)) (dateWords, date) = (frame.DateText, spanDates[0].Date);
        else if (saidDates.Count > 1) dates = saidDates;
        // 22a N4 (C04): "15号到17号" is not spread over three days: its two ends are offered, as in N3
        else if (fresh && DayRange(message, today) is { } range) dates = range;
        // 22a D3 (C02): "18号" alone is this month's 18th (typed words only; the picture and mail readers do not take it)
        else if (DayOnly(message, today) is { } day) (dateWords, date) = (day.Text, day.Date);

        // 22a D2 (C02): "next Friday" while this week's Friday is still to come reads two ways; the student picks (T11)
        var choice = false;
        if (date is { } nd && dateWords is not null && NextWeekday.IsMatch(dateWords.Trim()) && nd.AddDays(-7) > today)
        {
            dates = [(AnswerDates.Day(nd.AddDays(-7), today), nd.AddDays(-7)), (AnswerDates.Day(nd, today), nd)];
            (date, dateWords, choice) = (null, null, true);
        }

        // 22a D4 (C02): a written date and a weekday next to it that disagree: nothing is taken, the student is asked (T10)
        DateClash? clash = null;
        if (date is { } wd && dateWords is not null && Regex.IsMatch(dateWords, @"\d") && WeekdayBeside(message, dateWords) is { } said
            && said.Day != wd.DayOfWeek)
        {
            var byWeekday = Enumerable.Range(-3, 7).Select(n => wd.AddDays(n)).First(x => x.DayOfWeek == said.Day);
            clash = new DateClash(dateWords, wd, said.Text, byWeekday);
            (date, dateWords) = (null, null);
        }

        string? start = null, end = null, timeWords = null, endOnly = null, overnight = null;
        bool endAssumed = false, unclear = false, unread = false, backwards = false;
        IReadOnlyList<(string, string, string, bool)> times = [];
        // 22a K2 (C03): typed, 7 to 11 without 上午 / 下午 / am / pm is not clear either ("明天 8:00 上课")
        var saidTimes = AllTimes(message).GroupBy(t => (t.Start, t.End)).Select(g => g.First())
            .Select(t => (t.Text, t.Start, t.End, t.EndAssumed, AmPmUnclear: t.AmPmUnclear || TypedUnclear(t.Text, t.Start, t.End, t.EndAssumed))).ToList();
        // 12-16 Fable on C04 (N4): two bare numbers beside a written date are its hours, not days: "12/15 15-17", "9-11 Dec 15"
        if (saidTimes.Count == 0 && HoursBesideDate(message, today) is { } hours)
            saidTimes.Add((hours.Text, hours.Start, hours.End, false, hours.Unclear));
        var spanTime = frame.TimeText.Length > 0 ? ImageEvents.TimeOf(frame.TimeText) : null;
        if (spanTime is { } st0 && TypedUnclear(st0.Text, st0.Start, st0.End, st0.EndAssumed)) spanTime = st0 with { AmPmUnclear = true };
        var until = UntilOnly.Match(message);
        var held = frame.TimeText.Length > 0 ? saidTimes.Where(w => w.Text.Contains(frame.TimeText, StringComparison.Ordinal)).ToList() : [];
        // 22a K5 (C03): the end is not after the start. With 凌晨 / am / 第二天 / 次日: one card to 23:59 and the said end kept
        // for the note; without: the student is asked (T26), the start kept for 只记开始
        if (SpokenTimes.Backwards(message) is { } cross)
        {
            (timeWords, start) = (cross.Text, cross.Start);
            if (cross.NextDay) (end, overnight) = ("23:59", cross.End);
            else (end, endAssumed, backwards) = (HourAfter(cross.Start), true, true);
        }
        // 22a K4 (C03): only an end ("开会到五点", "until 5pm"): no start is worked back from it, the student is asked (T25)
        else if (until.Success && (saidTimes.Count == 0 || saidTimes.Count == 1 && saidTimes[0].EndAssumed
                 && until.Groups["t"].Value.Contains(saidTimes[0].Text, StringComparison.Ordinal)))
            endOnly = until.Groups["t"].Value.Trim();
        else if (saidTimes.Count == 1 && !(saidTimes[0].AmPmUnclear && spanTime is { AmPmUnclear: false }))
            (timeWords, start, end, endAssumed, unclear) = (saidTimes[0].Text, saidTimes[0].Start, saidTimes[0].End, saidTimes[0].EndAssumed, saidTimes[0].AmPmUnclear);
        else if (held.Count == 1 && !(fresh && saidTimes.Count > 1))   // the model copied "7点" out of "晚上7点": the sentence's time that holds the span
            (timeWords, start, end, endAssumed, unclear) = (held[0].Text, held[0].Start, held[0].End, held[0].EndAssumed, held[0].AmPmUnclear);
        else if (spanTime is { } v && !(fresh && saidTimes.Count > 1)) (timeWords, start, end, endAssumed, unclear) = (frame.TimeText, v.Start, v.End, v.EndAssumed, v.AmPmUnclear);
        else if (saidTimes.Count > 1) times = saidTimes.Select(t => (t.Text, t.Start, t.End, t.EndAssumed)).ToList();
        // "三点", "at 3": R15e asks morning or afternoon; a span that is no clock time at all ("半小时") is not a time (22a, I7)
        else if (Regex.IsMatch(frame.TimeText, @"\d\s*[点时:：]|[零一二两三四五六七八九十]\s*[点时]|\bat\s+\d", RegexOptions.IgnoreCase)) unread = true;
        // 22a K2 (C03): the whole sentence counts (L1), when the model copied no time: "明天3点开会", "at 3"
        else if (BareHour.Match(message) is { Success: true } bare && bare.Value.Trim() is not ("一点" or "一点儿"))
            (unread, timeWords) = (true, bare.Value.Trim());

        return new FrameReading(date, dateWords, start, end, endAssumed, timeWords, unclear, unread, dates, times, clash, endOnly, backwards, overnight, choice);
    }

    private const string HalfOfDay = "凌晨|早上|早晨|上午|中午|下午|傍晚|晚上";
    private static readonly Regex HalfWord = new($@"{HalfOfDay}|(?<![A-Za-z])[ap]\.?m\b\.?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>22a K2 (C03): a typed clock time from 7 to 11 with no word for the half of the day, and no end of 13:00 or later.</summary>
    private static bool TypedUnclear(string text, string start, string end, bool endAssumed) =>
        !HalfWord.IsMatch(text) && int.TryParse(start[..2], NumberStyles.None, CultureInfo.InvariantCulture, out var h) && h is >= 7 and <= 11
        && (endAssumed || string.CompareOrdinal(end, "13:00") < 0);

    // K4: "到五点", "至下午5点", "until 5pm"; not the end of a span ("三点到五点"), not a change ("改到下午三点")
    private static readonly Regex UntilOnly = new(
        $@"(?<![点时分半刻\d:：]\s*)(?<![改调挪推移延前]\s*)(?:到|至)\s*(?<t>(?:{HalfOfDay})?\s*(?:\d{{1,2}}|[零一二两三四五六七八九十]{{1,3}})\s*[点时](?:半|一刻|三刻|\d{{1,2}}\s*分?)?|\d{{1,2}}[:：]\d{{2}})"
        + @"|(?<![A-Za-z])(?:until|till)\s+(?<t>\d{1,2}(?::\d{2})?\s*(?:[ap]\.?m\.?)?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // K2: a clock time with no word for the half of the day, read from the whole sentence
    private static readonly Regex BareHour = new(
        @"(?<![\d:：.])(?:\d{1,2}|[零一二两三四五六七八九十]{1,3})\s*[点时](?:半|一刻|三刻|\d{1,2}\s*分?)?|(?<![A-Za-z])at\s+\d{1,2}(?::\d{2})?(?![\d:]|\s*[ap]\.?m)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string HourSpan = @"(?<h1>[01]?\d|2[0-3])\s*(?:-|–|~|～|到|至|to)\s*(?<h2>[01]?\d|2[0-3])";

    // after the date, past a space; not a day ("12/15 15-17日"), not a time another reader takes ("15-17点", "9-11am", "15-17:30")
    private static readonly Regex HoursAfterDate = new(@"^\s+" + HourSpan + @"(?![\d:：./]|\s*(?:[日号月]|[ap]\.?m(?![A-Za-z])|点|时|o'?clock))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HoursBeforeDate = new(@"(?<![\d:：./\-–~])" + HourSpan + @"\s+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HoursAlone = new(@"^" + HourSpan + @"$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-16 Fable on C04 (N4): two bare numbers right beside a written date, past a space, are its hours: "12/15 15-17" is 15:00–17:00,
    /// "9-11 Dec 15" is 9 to 11 on 15 Dec. From 1 to 11 with no half of the day the student is asked (22a K2), as for "9点到11点".
    /// </summary>
    public static (string Text, string Start, string End, bool Unclear)? HoursBesideDate(string? text, DateTime today)
    {
        var s = text ?? string.Empty;
        foreach (var (words, _) in ImageEvents.DatesIn(s, today))
        {
            var at = s.IndexOf(words, StringComparison.Ordinal);
            if (at < 0) continue;
            var m = HoursAfterDate.Match(s[(at + words.Length)..]);
            if (!m.Success) m = HoursBeforeDate.Match(s[..at]);
            if (!m.Success) continue;
            int h1 = int.Parse(m.Groups["h1"].Value, CultureInfo.InvariantCulture), h2 = int.Parse(m.Groups["h2"].Value, CultureInfo.InvariantCulture);
            if (h2 <= h1) continue;
            string start = $"{h1:00}:00", end = $"{h2:00}:00", said = m.Value.Trim();
            return (said, start, end, h1 is >= 1 and <= 6 || TypedUnclear(said, start, end, false));
        }

        return null;
    }

    /// <summary>
    /// C03, for the S5 check of the calendar cases: every clock time a typed sentence may stand for: what the readers find, both
    /// ends of a span whose end comes first, and a time said without its half of the day or as an end alone (as a morning time;
    /// S5 compares on a 12-hour clock).
    /// </summary>
    public static IEnumerable<string> TypedClocks(string? text)
    {
        var s = text ?? string.Empty;
        foreach (var t in AllTimes(s)) { yield return t.Start; yield return t.End; }
        if (SpokenTimes.Backwards(s) is { } b) { yield return b.Start; yield return b.End; }
        if (HoursBesideDate(s, TurnClock.Today) is { } hb) { yield return hb.Start; yield return hb.End; }
        foreach (var w in BareHour.Matches(s).Select(m => m.Value).Concat(UntilOnly.Matches(s).Select(m => m.Groups["t"].Value)))
        {
            var said = w.Trim();
            var clock = ImageEvents.TimeOf(said) is { AmPmUnclear: false } t ? t.Start
                : (WithPeriod(said, false, false) ?? WithPeriod(said, false, true))?.Start;
            if (clock is not null) yield return clock;
        }
    }

    private static string HourAfter(string start)
    {
        var t = TimeOnly.ParseExact(start, "HH:mm", CultureInfo.InvariantCulture);
        return t.Hour == 23 ? "23:59" : t.AddHours(1).ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// K4 (C03): the end said alone, once the start is known: its own clock when clear, else the start's half of the day ("下午三点"
    /// then "五点" is 17:00, the K2 rule for a span); null when it is still not after the start.
    /// </summary>
    public static string? EndAfter(string endWords, string start, bool english)
    {
        if (ClearClock(endWords) is { } own) return string.CompareOrdinal(own, start) > 0 ? own : null;
        var morning = string.CompareOrdinal(start, "12:00") < 0;
        var clock = WithPeriod(endWords, !morning, english)?.Start;
        // 22a K2 (40 R12): "上午11点到1点" is 11:00–13:00: a bare end that is not after a morning start is the afternoon's
        if (morning && clock is not null && string.CompareOrdinal(clock, start) <= 0) clock = WithPeriod(endWords, true, english)?.Start;
        return clock is not null && string.CompareOrdinal(clock, start) > 0 ? clock : null;
    }

    /// <summary>
    /// 40 R12 (C03): the start said after T25 with no half of the day takes the half of the end said before it ("到下午五点", then
    /// "三点" is 15:00: K2, one end has the word and the other follows). Null when the end has no half of the day either (T20 asks
    /// once for both), or when the start is then not before the end (T20 asks about the start; nothing is guessed).
    /// </summary>
    public static string? StartBefore(string startWords, string endWords, bool english)
    {
        if (ClearClock(endWords) is not { } end) return null;
        var start = WithPeriod(startWords, string.CompareOrdinal(end, "12:00") >= 0, english)?.Start;
        return start is not null && string.CompareOrdinal(start, end) < 0 ? start : null;
    }

    /// <summary>The clock time of words that say their half of the day ("下午五点", "5pm") or a 24-hour time from 13:00; else null.</summary>
    private static string? ClearClock(string words) =>
        ImageEvents.TimeOf(words) is { } t && (!t.AmPmUnclear && HalfWord.IsMatch(words) || string.CompareOrdinal(t.Start, "13:00") >= 0) ? t.Start : null;

    /// <summary>K3: the start plus an hour (23:59 at most), the end when only the start is kept.</summary>
    public static string HourOn(string start) => HourAfter(start);

    private static readonly Regex NextWeekday = new(@"\Anext\s+(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // "18号", "18日" with no month before it; not a building, a line or a room ("18号楼"), not "3日内"
    private static readonly Regex DayAlone = new(@"(?<![\d月/.\-年])(?<d>[1-9]|[12]\d|3[01])\s*[号日](?![楼线门房室座馆院内后前])",
        RegexOptions.CultureInvariant);

    // 22a N4 (C04): "15号到17号", "15到17号", "15日至17日"
    private static readonly Regex DaysBetween = new(
        @"(?<![\d月/.\-年])(?<a>[1-9]|[12]\d|3[01])\s*[号日]?\s*(?:到|至|-|–|~)\s*(?<b>[1-9]|[12]\d|3[01])\s*(?<u>[号日])(?![楼线门房室座馆院内后前])",
        RegexOptions.CultureInvariant);

    /// <summary>22a N4 (C04): the two ends of a range of days of this month, when both are in this month and the first is the earlier.</summary>
    public static IReadOnlyList<(string Text, DateTime Date)>? DayRange(string? message, DateTime today)
    {
        if (DaysBetween.Match(message ?? string.Empty) is not { Success: true } m) return null;
        var (a, b) = (int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture));
        if (a >= b || b > DateTime.DaysInMonth(today.Year, today.Month)) return null;
        var unit = m.Groups["u"].Value;
        return [(a + unit, new DateTime(today.Year, today.Month, a)), (b + unit, new DateTime(today.Year, today.Month, b))];
    }

    /// <summary>22a N1 (C04): the sentence offers a choice ("或", "或者", "还是", "要么", "or"): its dates or times are one or the other.</summary>
    public static bool Either(string? message) => Regex.IsMatch(message ?? string.Empty, @"或|还是|要么|(?<![A-Za-z])or(?![A-Za-z])", RegexOptions.IgnoreCase);

    /// <summary>22a D3 (C02): a day of the month said alone ("18号"): this month's, when this month has that day.</summary>
    public static (string Text, DateTime Date)? DayOnly(string? message, DateTime today)
    {
        var all = DayAlone.Matches(message ?? string.Empty).ToList();
        var days = all.Select(m => int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture)).Distinct().ToList();
        if (days.Count != 1 || days[0] > DateTime.DaysInMonth(today.Year, today.Month)) return null;
        return (all[0].Value.Trim(), new DateTime(today.Year, today.Month, days[0]));
    }

    /// <summary>
    /// 22a D3 (C02): a written date without a year that has passed this year ("12月1号" on 12-10, "18号" on the 20th): the date it
    /// would be next (next year; next month for a day said alone), which T30 asks about. Null when the words carry a year, are no
    /// written date, or the day is still to come. Design 40 R2: null too when this year's day is one to seven days past (T9 asks;
    /// the parser keeps this year's date) and when next year's day is within the next 180 days (taken without a question; the
    /// parser has already moved it). R3: a day said alone goes to the next month that has it (the 30th said on 31 January is 30 March).
    /// </summary>
    public static DateTime? PassedNext(string? words, DateTime date, DateTime today)
    {
        today = today.Date;
        if (words is null || !Regex.IsMatch(words, @"\d") || Regex.IsMatch(words, @"\d{4}|\d{1,2}[/.]\d{1,2}[/.]\d{2}")) return null;
        if (DayAlone.Match(words.Trim()) is { Success: true } alone && alone.Length == words.Trim().Length)
        {
            var thisMonth = new DateTime(today.Year, today.Month, 1);
            if (date.Day > DateTime.DaysInMonth(today.Year, today.Month) || thisMonth.AddDays(date.Day - 1) >= today) return null;
            for (var month = thisMonth.AddMonths(1); ; month = month.AddMonths(1))   // a day up to 31 is in one of the next two months
                if (date.Day <= DateTime.DaysInMonth(month.Year, month.Month)) return month.AddDays(date.Day - 1);
        }

        if (date.Day > DateTime.DaysInMonth(today.Year, date.Month)) return null;
        var thisYear = new DateTime(today.Year, date.Month, date.Day);
        if (thisYear >= today || (today - thisYear).TotalDays <= RelativeDates.YearRollDays) return null;
        if (date.Day > DateTime.DaysInMonth(today.Year + 1, date.Month)) return null;
        var nextYear = thisYear.AddYears(1);
        return nextYear <= today.AddDays(AnswerDates.NoYearDays) ? null : nextYear;
    }

    /// <summary>D4: the weekday written right before or after the date ("12月18日周四", "12月18日（周四）", "Thu 18 Dec", "18 Dec, Thursday").</summary>
    /// <summary>
    /// 22a P5 (C06): a picture's item whose written date and the weekday written in or beside it disagree ("Fri 17 Dec 2026", the
    /// 17th is a Thursday): the clash T10 asks about, with the day nearest the date that has the weekday; else null.
    /// </summary>
    public static DateClash? PictureClash(string line, string dateWords, DateTime date)
    {
        if (!Regex.IsMatch(dateWords ?? string.Empty, @"\d")) return null;
        (string Text, DayOfWeek Day)? said = null;
        foreach (Match m in Regex.Matches(dateWords!, @"(?:周|星期|礼拜)[一二三四五六日天]|[A-Za-z]{3,9}"))
            if (RelativeDates.WeekdayNamed(m.Value) is { } named) { said = (m.Value, named); break; }   // 40 R6 (C23): Malay too
        said ??= WeekdayBeside(line ?? string.Empty, dateWords!);
        // C06 ruling 5 (Fable 12-17): a numeric date is checked against the weekday its line names, beside it or not, as design 21's
        // X1 reads it ("Fri: ABC123 Quiz 3 17/12/2026")
        if (said is null && RelativeDates.WeekdayMismatch(line)) said = RelativeDates.WeekdayOnLine(line);
        if (said is not { } s || s.Day == date.DayOfWeek) return null;
        var byWeekday = Enumerable.Range(-3, 7).Select(n => date.AddDays(n)).First(x => x.DayOfWeek == s.Day);
        return new DateClash(dateWords!, date, s.Text, byWeekday);
    }

    /// <summary>22a K1, K2 (C06): the words say the half of the day (上午, 下午, 晚上, am, pm...).</summary>
    public static bool SaysHalfOfDay(string? text) => HalfWord.IsMatch(text ?? string.Empty);

    private static (string Text, DayOfWeek Day)? WeekdayBeside(string message, string dateWords)
    {
        var at = message.IndexOf(dateWords, StringComparison.Ordinal);
        if (at < 0) return null;
        var after = Regex.Match(message[(at + dateWords.Length)..], @"\A[\s,，(（]*(?<w>(?:周|星期|礼拜)[一二三四五六日天]|[A-Za-z]{3,9})");
        var before = Regex.Match(message[..at], @"(?<w>(?:周|星期|礼拜)[一二三四五六日天]|[A-Za-z]{3,9})[\s,，.]*\z");
        // 40 R6 (C23): the weekday in Chinese, English (whole or short) or Malay ("18 Disember (Khamis)")
        foreach (var m in new[] { after, before })
            if (m.Success && RelativeDates.WeekdayNamed(m.Groups["w"].Value) is { } named) return (m.Groups["w"].Value, named);

        return null;
    }

    /// <summary>R15e: the time words read again with the morning or afternoon the student chose; null when still unread.</summary>
    public static (string Start, string End, bool EndAssumed)? WithPeriod(string timeWords, bool afternoon, bool english)
    {
        var said = english ? timeWords + (afternoon ? " pm" : " am") : (afternoon ? "下午" : "上午") + timeWords;
        if (ImageEvents.TimeOf(said) is { AmPmUnclear: false } t) return (t.Start, t.End, t.EndAssumed);
        // "3pm" without the space, for "at 3"
        if (english && ImageEvents.TimeOf(Regex.Replace(timeWords, @"(\d)\s*$", "$1" + (afternoon ? "pm" : "am"))) is { AmPmUnclear: false } t2)
            return (t2.Start, t2.End, t2.EndAssumed);
        // 12-16 Fable on C04: two bare hours beside a date ("9-11"); a morning span whose end is not after its start ends in the afternoon
        if (HoursAlone.Match(timeWords.Trim()) is { Success: true } bare)
        {
            int h1 = int.Parse(bare.Groups["h1"].Value, CultureInfo.InvariantCulture), h2 = int.Parse(bare.Groups["h2"].Value, CultureInfo.InvariantCulture);
            if (afternoon) (h1, h2) = (h1 < 12 ? h1 + 12 : h1, h2 < 12 ? h2 + 12 : h2);
            else if (h2 <= h1 && h2 < 12) h2 += 12;
            if (h2 > h1) return ($"{h1:00}:00", $"{h2:00}:00", false);
        }

        return null;
    }
}
