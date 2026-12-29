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

    /// <summary>The dates follow one another ("1月5号到7号"), every day of them.</summary>
    public bool InARow { get; init; }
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
        // design 59: a name lies in one line. "Library notice The 24-hour study area" is a heading and the start of the line under it (3B 12-17)
        if (title.Length > 0 && message.Contains('\n') && !message.Split('\n').Any(l => Normalize(l).Contains(Normalize(title), StringComparison.Ordinal))) title = string.Empty;
        if (title.Length > 0)
        {
            var bare = WithoutDatesAndTimes(title);
            if (Regex.Replace(bare, @"[\s\p{P}\p{S}]", string.Empty).Length == 0 || CogniCustosRuntime.OnlyAsksToAdd(bare)) title = string.Empty;
            else title = WithoutLead(ImageEvents.WholeName(title, message), message);   // design 59: a name the 40 characters cut goes on as the sentence has it
        }

        // 12-17: "在DK1考试" is 考试 at DK1, and "请带学生证" is no place
        // a clock time is no place ("1点半开始签到", 1.5B 12-17)
        var place = NoPlace.IsMatch(frame.PlaceText) || ClockWords.IsMatch(frame.PlaceText) || OnlyWhen(frame.PlaceText) ? string.Empty : Keep(frame.PlaceText);
        // "this Saturday 10 to 11" is when, "call my mum" is the thing itself (1.5B, 12-24)
        if (place.Length > 0 && (Regex.Replace(Daily.Replace(WithoutDatesAndTimes(place), " "), @"[\s\p{P}\p{S}]", string.Empty).Length == 0
            || IsTheThing(place, title) || OnlyWith(place, message))) place = string.Empty;
        if (AtPlace.Match(title) is { Success: true } at) (title, place) = (at.Groups["t"].Value, place.Length > 0 ? place : at.Groups["p"].Value);

        return frame with
        {
            Which = which,
            All = candidates > 0 && frame.All,
            DateText = Keep(frame.DateText),
            TimeText = Keep(frame.TimeText) is { Length: > 0 } hour && HourLike.IsMatch(hour) && Normalize(NameNumber.Hidden(message)).Contains(Normalize(hour), StringComparison.Ordinal) ? hour : string.Empty,   // not "1 to 2pm" of "Move Quiz 1 to 2pm"
            TitleText = title,
            PlaceText = place,
        };
    }

    /// <summary>"Put Test 2 to Monday 9am in LT1" gave the name "Test 2 to" (12-24): the word that leads to the day or the hour.</summary>
    internal static string WithoutLead(string title, string message)
    {
        var at = message.IndexOf(title, StringComparison.OrdinalIgnoreCase);
        return at >= 0 && LeadWord.Match(title) is { Success: true, Index: > 1 } lead && WhenNext.IsMatch(message[(at + title.Length)..]) ? title[..lead.Index] : title;
    }

    /// <summary>"a film" (3B, 12-24) is called "film", "The night shift" "night shift". "A level maths" keeps its capital A.</summary>
    internal static string WithoutArticle(string title) => Article.Replace(title, string.Empty);

    private static readonly Regex Article = new(@"^(?:an?|[Tt]he|An)\s+(?=[A-Za-z]{3})", RegexOptions.CultureInvariant);

    private static readonly Regex LeadWord = new(@"\s+(?:to|at|from|until|till|by|on|for)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WhenNext = new(@"^\s*(?:the\s+)?(?:\d|(?:this|next|coming)\s|today\b|tomorrow\b|tonight\b|noon\b|midnight\b|(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?\b|(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Who it is done with is no place: "跟社团去爬山" gave 社团 as one (12-24). A word for a place stays ("在食堂和图书馆").</summary>
    private static bool OnlyWith(string place, string message)
    {
        if (ImageEvents.OnlySaysWhere(place)) return false;
        var at = message.IndexOf(place, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return false;
        for (; at >= 0; at = message.IndexOf(place, at + 1, StringComparison.OrdinalIgnoreCase))
            if (!WithLead.IsMatch(message[..at])) return false;
        return true;
    }

    private static readonly Regex WithLead = new(@"(?:[跟和与同陪](?:我们?的?)?|\bwith\s+(?:(?:the|my|our|a|an|some)\s+)?)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NoPlace = new(@"^\s*(?:和(?!平|园|庭|风)|跟|与|同(?!济|仁)|陪|with\b|请|记得|带|不要|别|要(?!塞)|需要?|须|务必|勿|空腹|please\b|bring\b|remember\b|don'?t\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"call my mum" given as the place of "call my mum at 8": what is done, not where. A proper name in front of the thing ("Penang Hill hike") is a place.</summary>
    internal static bool IsTheThing(string place, string title) =>
        place.Contains(' ') && !place.Any(SearchTerms.IsCjk) && !SaysPlace.IsMatch(place) && title.StartsWith(place, StringComparison.OrdinalIgnoreCase)
        && (title.Length == place.Length || !Regex.IsMatch(place, @"\s\p{Lu}"));

    private static readonly Regex SaysPlace = new(@"\d|\b(?:room|hall|lab|library|office|cent(?:re|er)|building|block|campus|cafe|canteen|cafeteria|gym|clinic|hospital|school|station|airport|studio|theat(?:re|er)|house|park|mall|street|road|online|zoom|teams|webex)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"on 31 December I'll get up at 7": the 3B gave "on" as the hour, and was asked back with it (12-25).</summary>
    private static readonly Regex HourLike = new(@"\d|[一二两三四五六七八九十半点早晚夜午晨整全]|\b(?:noon|midnight|midday|morning|afternoon|evening|night|day|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|half|quarter|pukul|pagi|petang|malam|tengah)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ClockWords = new(@"\d{1,2}\s*(?:[:：]\s?\d{2}|点|(?:am|pm)\b)|[一二两三四五六七八九十]{1,2}点", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AtPlace = new(@"^在\s*(?<p>[A-Za-z]{1,4}\s?\d{1,4}[A-Za-z]?|\S{1,8}?(?:教室|机房|实验室|会议室|讨论室|自习室|办公室|报告厅|图书馆|体育馆|礼堂|楼|中心|操场|球场|食堂|广场)(?:\s*(?:讨论室|自习室|会议室|研讨室|阅览室))?(?:\s*[A-Za-z]?\d{1,4}\s*室?)?)\s*(?<t>[^\s\d的里内外上].+)$", RegexOptions.CultureInvariant);

    /// <summary>The words left once every date and clock time the program reads is taken out (R3, R10).</summary>
    public static string WithoutDatesAndTimes(string text)
    {
        var t = WithoutHoursBeside(NameNumber.Hidden(WithoutWholeDay(text ?? string.Empty)));
        foreach (var (words, _) in ImageEvents.DatesIn(t, TurnClock.Today)) t = t.Replace(words, " ", StringComparison.Ordinal);
        t = FromTo.Replace(t, " ");
        foreach (var time in AllTimes(t))
        {
            // "in the evening at 8": the hour is read from "evening" on, and "in the" goes with it
            t = Regex.Replace(t, @"\bin\s+(?:the\s+)?" + Regex.Escape(time.Text), " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            t = t.Replace("从" + time.Text, " ", StringComparison.Ordinal).Replace(time.Text, " ", StringComparison.Ordinal);
        }

        // "dinner in the evening of 28 December at 7"
        t = Regex.Replace(t, @"(?<=\S)\s+(?:in|during)\s+the\s+(?:early\s+|late\s+)?(?:morning|afternoon|evening)(?:\s+of)?\s*$", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return NameNumber.Shown(Regex.Replace(t, @"\s+", " ").Trim());
    }

    private static readonly Regex WholeDay = new(@"(?:一整天|全天|整天)(?![候制课])(?:都|全)?(?:要|得|会)?|(?:,\s*)?\b(?:all\s+day(?:\s+long)?|(?:for\s+)?the\s+(?:whole|entire)\s+day|(?:for\s+)?(?:a\s+)?(?:full|whole)[\s-]day)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>「一整天」, 「全天」, "all day", "the whole day": it takes the whole day, and no hour is asked for.</summary>
    public static bool SaysWholeDay(string? text) => WholeDay.IsMatch(text ?? string.Empty);

    public static string WithoutWholeDay(string text) => WholeDay.IsMatch(text) ? Regex.Replace(WholeDay.Replace(text, " "), @"\s{2,}", " ").Trim() : text;

    /// <summary>"on 28 December in the evening at 8": the hour is read from "evening" on, and "in the" goes with it.</summary>
    private static readonly Regex InThe = new(@"(?<=\s)in\s+(?:the\s+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"meeting tomorrow 3 to 5": the hours that stand beside a day go before the day itself does; "from 2:30 to 4" goes as a whole.</summary>
    public static string WithoutHoursBeside(string text) =>
        HoursBesideDate(text, TurnClock.Today) is { } beside && text.IndexOf(beside.Text, StringComparison.Ordinal) is >= 0 and var where ? InThe.Replace(text[..where], string.Empty) + " " + text[(where + beside.Text.Length)..]
            : HoursFromTo(text) is null ? text : FromTo.Replace(text, " ");

    /// <summary>Every clock time the image reader finds in <paramref name="text"/>, left to right, each read once.</summary>
    public static IReadOnlyList<(string Text, string Start, string End, bool EndAssumed, bool AmPmUnclear)> AllTimes(string text)
    {
        var found = new List<(string, string, string, bool, bool)>();
        var rest = NameNumber.Hidden(text ?? string.Empty);
        for (var i = 0; i < 6 && ImageEvents.TimeOf(rest) is { } t && t.Text.Length > 0; i++)
        {
            var at = rest.IndexOf(t.Text, StringComparison.Ordinal);
            // "read chapters 8 to 11 tomorrow morning": numbers of what is read, no hours
            if (at <= 0 || Regex.IsMatch(t.Text, @"[ap]\.?m|:|[点點時时]", RegexOptions.IgnoreCase) || !Numbered.IsMatch(rest[..at])) found.Add(t);
            if (at < 0) break;
            rest = rest[..at] + new string(' ', t.Text.Length) + rest[(at + t.Text.Length)..];
        }

        return found;
    }

    private static readonly Regex Numbered = new(@"\b(?:chapters?|pages?|questions?|units|sections?|exercises?|slides|problems?|weeks|verses?|levels?)\s+(?:from\s+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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
        var inARow = false;
        // design 22a, L1: the program's reading of the whole sentence comes first. One date in the sentence: that one, whatever
        // the model copied. Several: the model's span says which, when it reads as one of them; else they are handed back
        var saidDates = ImageEvents.DatesIn(message, today).GroupBy(d => d.Date).Select(g => g.First()).ToList();
        // "the quiz is next Friday, not this Friday": the day it is not on is none of the days said
        DateTime? notOn = null;
        if (saidDates.Count > 1 && CogniCustosRuntime.NotThat.Match(message) is { Success: true } not && ImageEvents.DatesIn(message[(not.Index + not.Length)..], today) is [var no, ..]
            && saidDates.RemoveAll(d => d.Date == no.Date) > 0) notOn = no.Date;
        var spanDates = frame.DateText.Length > 0 ? ImageEvents.DatesIn(frame.DateText, today) : [];
        // 12-16 Fable on C04 (N4 with a month): "12月15日到17日", "12/15-17", "Dec 15 to 17", "15–17 Dec" give both ends before any single date
        if (fresh && (ImageEvents.MonthDayRange(message, today) ?? ImageEvents.MonthToMonth(message, today)) is { } monthRange) (dates, inARow) = EveryDay(monthRange);
        else if (saidDates.Count == 1) (dateWords, date) = (saidDates[0].Text, saidDates[0].Date);
        // 22a N1, N3 (C04): for a new thing, several dates said are all offered (T11); the model's span does not pick one
        else if (spanDates.Count > 0 && !(fresh && saidDates.Count > 1)) (dateWords, date) = (frame.DateText, spanDates[0].Date);
        else if (saidDates.Count > 1) dates = saidDates;
        // 22a N4 (C04): "15号到17号" is not spread over three days: its two ends are offered, as in N3
        else if (fresh && DayRange(message, today) is { } range) (dates, inARow) = EveryDay(range);
        // 22a D3 (C02): "18号" alone is this month's 18th (typed words only; the picture and mail readers do not take it)
        else if (DayOnly(message, today) is { } day) (dateWords, date) = (day.Text, day.Date);

        // 22a D2 (C02): "next Friday" while this week's Friday is still to come reads two ways; the student picks (T11)
        var choice = false;
        if (date is { } nd && dateWords is not null && NextWeekday.IsMatch(dateWords.Trim()) && nd.AddDays(-7) > today && notOn != nd.AddDays(-7))
        {
            dates = [(AnswerDates.Day(nd.AddDays(-7), today), nd.AddDays(-7)), (AnswerDates.Day(nd, today), nd)];
            (date, dateWords, choice) = (null, null, true);
        }

        // "国庆节" is 31 August in Malaysia and 1 October in China: two readings of one day as well
        if (date is null && dates.Count == 0 && Holidays.TwoWays(message, today) is { } holiday)
            (dates, choice) = ([(AnswerDates.Day(holiday.First, today), holiday.First), (AnswerDates.Day(holiday.Second, today), holiday.Second)], true);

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
        // "from 2:30 to 4": the hour with minutes was read alone, and "to 4" went into the name
        if ((saidTimes.Count == 0 ? HoursBesideDate(message, today) ?? HoursFromTo(message)
                : HoursFromTo(message) is { } whole && saidTimes.All(t => t.EndAssumed && whole.Text.Contains(t.Text.Trim(), StringComparison.Ordinal)) ? whole : null) is { } hours)
        {
            saidTimes.Clear();
            saidTimes.Add((hours.Text, hours.Start, hours.End, false, hours.Unclear));
        }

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
        // 12-24 ruling: "今晚12点", "tonight at 12" is the end of the day said; the words stay with it, and the card goes to the next day (NightTwelve)
        else if (SpokenTimes.NightTwelve(message) is { Before: false } night)
            (timeWords, start, end, endAssumed) = (night.Text, night.Time, HourAfter(night.Time), true);
        else if (saidTimes.Count == 1 && !(saidTimes[0].AmPmUnclear && spanTime is { AmPmUnclear: false }))
            (timeWords, start, end, endAssumed, unclear) = (saidTimes[0].Text, saidTimes[0].Start, saidTimes[0].End, saidTimes[0].EndAssumed, saidTimes[0].AmPmUnclear);
        else if (held.Count == 1 && !(fresh && saidTimes.Count > 1))   // the model copied "7点" out of "晚上7点": the sentence's time that holds the span
            (timeWords, start, end, endAssumed, unclear) = (held[0].Text, held[0].Start, held[0].End, held[0].EndAssumed, held[0].AmPmUnclear);
        else if (spanTime is { } v && !(fresh && saidTimes.Count > 1)) (timeWords, start, end, endAssumed, unclear) = (frame.TimeText, v.Start, v.End, v.EndAssumed, v.AmPmUnclear);
        else if (saidTimes.Count > 1) times = saidTimes.Select(t => (t.Text, t.Start, t.End, t.EndAssumed)).ToList();
        // 22a K1: "12点", "十二点半" with no half of the day is noon, not a question
        else if (NoonSaid(message) is { } noon) (timeWords, start, end, endAssumed) = (noon.Text, noon.Start, HourAfter(noon.Start), true);
        // "三点", "at 3": R15e asks morning or afternoon; a span that is no clock time at all ("半小时") is not a time (22a, I7)
        else if (Regex.IsMatch(frame.TimeText, @"\d\s*[点时:：]|[零一二两三四五六七八九十]\s*" + SpokenTimes.HourMark + @"|\bat\s+\d", RegexOptions.IgnoreCase))
            (unread, timeWords) = (true, BareHour.Match(message) is { Success: true } its && BareSpan(message, its) is var span && (span.Contains(frame.TimeText.Trim(), StringComparison.Ordinal) || frame.TimeText.Contains(span, StringComparison.Ordinal)) ? span : null);
        // 22a K2 (C03): the whole sentence counts (L1), when the model copied no time: "明天3点开会", "at 3"
        else if (BareHour.Match(message) is { Success: true } bare && bare.Value.Trim() is not ("一点" or "一点儿"))
            (unread, timeWords) = (true, BareSpan(message, bare));

        return new FrameReading(date, dateWords, start, end, endAssumed, timeWords, unclear, unread, dates, times, clash, endOnly, backwards, overnight, choice) { InARow = inARow };
    }

    /// <summary>
    /// Real window, 12-23: the half of the day a sentence says with no hour ("这周六上午", "Saturday afternoon", "下午吧"), kept for the hour that follows. In
    /// the clause of the day, or in a sentence of one clause ("我上午有课，周六去看牙" says nothing of Saturday); null with an hour in it, or with two halves.
    /// </summary>
    public static string? HalfAlone(string? message, string? dateWords)
    {
        var said = message ?? string.Empty;
        // the half of "from 9:30 to 12 on Saturday morning" belongs to both hours
        if ((HoursFromTo(said) is null ? said : FromTo.Replace(said, " ")) is var others && (AllTimes(others).Count > 0 || BareHour.IsMatch(others))) return null;
        var clauses = Regex.Split(said, @"[，,。．;；！!？?\n]+").Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        var its = clauses.Count == 1 ? clauses[0] : string.IsNullOrEmpty(dateWords) ? null : clauses.FirstOrDefault(c => c.Contains(dateWords, StringComparison.Ordinal));
        if (its is null) return null;
        var halves = HalfSaid.Matches(its).Select(m => m.Value.ToLowerInvariant().TrimEnd('s') switch
        {
            "morning" or "pagi" => "上午", "afternoon" or "petang" => "下午", "noon" or "midday" => "中午", "evening" or "tonight" or "night" or "malam" => "晚上",
            var zh => SpokenTimes.PlainPeriod(zh)!,
        }).Distinct().ToList();
        return halves.Count == 1 ? halves[0] : null;
    }

    private static readonly Regex HalfSaid = new($@"(?:{SpokenTimes.Period})(?![好茶])|(?<!\bgood\s+)\b(?:mornings?|afternoons?|evenings?|tonight|nights?|noon|midday|pagi|petang|malam)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The hour said with the half of the day kept from before (<see cref="HalfAlone"/>). Null when the two do not go together ("周六上午", then "三点"): it is
    /// asked. <paramref name="answer"/>: the half was said as the answer to that question, and is taken as said.
    /// </summary>
    public static (string Start, string End, bool EndAssumed)? WithHalf(string timeWords, string half, bool english, bool answer)
    {
        var (from, to) = half switch { "凌晨" => (0, 6), "早上" or "早晨" or "上午" => (5, 12), "中午" => (11, 15), "下午" => (12, 19), "傍晚" => (16, 21), _ => (16, 24) };
        var at = !english && ImageEvents.TimeOf(half + timeWords) is { AmPmUnclear: false } t ? (t.Start, t.End, t.EndAssumed)
            : WithPeriod(timeWords, half is not ("凌晨" or "早上" or "早晨" or "上午"), english);
        return at is { } said && (answer || int.Parse(said.Start[..2], CultureInfo.InvariantCulture) is var hour && hour >= from && hour < to) ? said : null;
    }

    // 12-24: 「明天三点到五点开会」, then 「下午」: the end said was lost with the question, and the entry was one hour long
    private static readonly Regex BareEnd = new(@"^\s*(?:到|至|-|–|—|~|～)\s*(?:\d{1,2}|[零一二两三四五六七八九十]{1,3})\s*" + SpokenTimes.HourMark + @"(?:半|一刻|三刻|\d{1,2}\s*分?|" + SpokenTimes.MinuteWords + ")?", RegexOptions.CultureInvariant);

    /// <summary>The hour without its half of the day, with the end that stands behind it.</summary>
    private static string BareSpan(string message, Match bare) => bare.Value.Trim() + (BareEnd.Match(message[(bare.Index + bare.Length)..]) is { Success: true } end ? end.Value.TrimEnd() : string.Empty);

    // "from 3 to 5", "between 2 and 4"; not "from 3 to 5 January", "from 10 to 12 people"
    private static readonly Regex FromTo = new(@"\b(?:(?:from|at)\s+(?<t>(?<h1>1[0-2]|[1-9])(?::(?<m1>[0-5]\d))?\s*(?:to|till|until|-|–)\s*(?<h2>1[0-2]|[1-9])(?::(?<m2>[0-5]\d))?)|between\s+(?<h1>1[0-2]|[1-9])(?::(?<m1>[0-5]\d))?\s+and\s+(?<h2>1[0-2]|[1-9])(?::(?<m2>[0-5]\d))?)(?![\d:/]|\.\d|\s*(?:[ap]\.?m\b|%|st\b|nd\b|rd\b|th\b|o['’]?clock"
        + @"|(?:people|persons?|pages?|chapters?|weeks?|days?|hours?|hrs?|minutes?|mins?|marks?|points?|times|km|items?|questions?|(?:jan|feb|mar|apr|may|jun|jul|aug|sept?|oct|nov|dec)[a-z]*)\b))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"meeting tomorrow from 3 to 5": the two hours, without their half of the day.</summary>
    private static (string Text, string Start, string End, bool Unclear)? HoursFromTo(string? text)
    {
        if (FromTo.Match(text ?? string.Empty) is not { Success: true } m || Numbered.IsMatch(text![..m.Index] + " ")) return null;
        int h1 = int.Parse(m.Groups["h1"].Value, CultureInfo.InvariantCulture), h2 = int.Parse(m.Groups["h2"].Value, CultureInfo.InvariantCulture);
        string m1 = m.Groups["m1"].Success ? m.Groups["m1"].Value : "00", m2 = m.Groups["m2"].Success ? m.Groups["m2"].Value : "00";
        var said = $"{h1}{(m1 == "00" ? string.Empty : $":{m1}")} to {h2}{(m2 == "00" ? string.Empty : $":{m2}")}";
        if (h1 == 12 && h2 is >= 1 and <= 6) return (said, $"12:{m1}", $"{h2 + 12:00}:{m2}", false);
        return h2 < h1 || h2 == h1 && string.CompareOrdinal(m2, m1) <= 0 ? null : (said, $"{h1:00}:{m1}", $"{h2:00}:{m2}", true);
    }

    private static readonly Regex ToTwelve = new(@"^\s*(?:from\s+|at\s+|between\s+)?(?<a>(?:1[01]|[1-9])(?::[0-5]\d)?)\s*(?:to|till|until|and|-|–)\s*12(?<m>:[0-5]\d)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string HalfOfDay = SpokenTimes.Period;
    private static readonly Regex HalfWord = new($@"{HalfOfDay}|(?<![A-Za-z])[ap]\.?m\b\.?|\b(?:noon|tonight|mornings?|afternoons?|evenings?|at\s+night|pagi|petang|malam|tengah\s?hari)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>22a K2 (C03): a typed clock time from 7 to 11 with no word for the half of the day, and no end of 13:00 or later.</summary>
    // "09:00-11:00", "08:30" (12-25): a zero in front is the 24-hour clock, and nobody writes nine in the evening that way
    private static readonly Regex ZeroClock = new(@"(?<!\d)0[7-9]\s*[:：]\s*\d{2}", RegexOptions.CultureInvariant);

    internal static bool TypedUnclear(string text, string start, string end, bool endAssumed) =>
        !HalfWord.IsMatch(text) && !ZeroClock.IsMatch(text) && int.TryParse(start[..2], NumberStyles.None, CultureInfo.InvariantCulture, out var h) && h is >= 7 and <= 11
        && (endAssumed || string.CompareOrdinal(end, "13:00") < 0);

    // K4: "到五点", "至下午5点", "until 5pm"; not the end of a span ("三点到五点"), not a change ("改到下午三点")
    private static readonly Regex UntilOnly = new(
        $@"(?<![点时分半刻\d:：]\s*)(?<![改调挪推移延前]\s*)(?:到|至)\s*(?<t>(?:{HalfOfDay})?\s*(?:\d{{1,2}}|[零一二两三四五六七八九十]{{1,3}})\s*[点时](?:半|一刻|三刻|\d{{1,2}}\s*分?|{SpokenTimes.MinuteWords})?|\d{{1,2}}[:：]\d{{2}})"
        + @"|(?<![A-Za-z])(?:until|till)\s+(?<t>\d{1,2}(?:[.:]\d{2})?\s*(?:[ap]\.?m\.?)?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // K2: a clock time with no word for the half of the day, read from the whole sentence
    // not the day's own numeral: "周六三点" is 三点, "周三点名" is no hour
    private static readonly Regex BareHour = new(
        @"(?<![\d:：.])(?:\d{1,2}|(?<!周|星期|礼拜)[零一二两三四五六七八九十]{1,3})\s*" + SpokenTimes.HourMark + @"(?:半|一刻|三刻|\d{1,2}\s*分?|" + SpokenTimes.MinuteWords + @")?|(?<![A-Za-z])at\s+\d{1,2}(?:[.:]\d{2})?(?![\d:]|\.\d|\s*[ap]\.?m)"
        // "esok jam 7" (12-29); not "3 jam 20 minit"
        + @"|(?<![A-Za-z])(?<!\d\s?)(?:pukul|jam)\s+\d{1,2}(?:[.:]\d{2})?(?![\d:]|\.\d|\s*(?:pagi|petang|malam|tengah|minit|[ap]\.?m))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // 12-24: one 12 o'clock, not an end ("到12点", "11点到12点"), with no word near it that puts it in the night ("今晚12点" is not noon)
    private static readonly Regex Twelve = new(
        // "周五12点", "周五十二点": the day's own number stands before it; "二十二点" is another hour
        @"(?<!第)(?<!(?:到|至|-|–|~|前|后)\s*)(?>(?:(?<![\d:：.])12|(?:(?<![零一二两三四五六七八九十])|(?<=(?:周|星期|礼拜)[一二三四五六]))十二)\s*[点时](?:半|一刻|三刻|\d{1,2}(?:\s*分)?|" + SpokenTimes.MinuteWords + @")?)(?!\s*(?:到|至|-|–|~|\d|前|之前|以前))",
        RegexOptions.CultureInvariant);

    private static readonly Regex NightSaid = new("晚|夜|凌晨|tonight|midnight", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>22a K1: the one clock time of the sentence is "12点" with no half of the day: noon ("12点半" is 12:30).</summary>
    private static (string Text, string Start)? NoonSaid(string message)
    {
        if (NightSaid.IsMatch(message) || BareHour.Matches(message).Count != 1 || Twelve.Match(message) is not { Success: true } m) return null;
        return SpokenTimes.FindAll("中午" + m.Value.Trim()) is [{ End: null } one] ? (m.Value.Trim(), one.Start) : null;
    }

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
            // "chapters 8 to 11 tomorrow": what is read, no hours
            if (!m.Success && (m = HoursBeforeDate.Match(s[..at])).Success && Numbered.IsMatch(s[..m.Index] + " ")) continue;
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
        if ((HoursBesideDate(s, TurnClock.Today) ?? HoursFromTo(s)) is { } hb) { yield return hb.Start; yield return hb.End; }
        // "2 hours of revision on Saturday", then "10am": the end is as long after the hour
        if (RelativeDates.LongSaid(s) is > 0 and var takes)
            foreach (var t in AllTimes(s))
                if (int.Parse(t.Start[..2], CultureInfo.InvariantCulture) * 60 + int.Parse(t.Start[3..], CultureInfo.InvariantCulture) + takes is < 24 * 60 and var until) yield return $"{until / 60:00}:{until % 60:00}";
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

    /// <summary>22a D2: the "next Friday" of a sentence, when it is one day read two ways.</summary>
    public static string? NextDayIn(string message) => Regex.Match(message, @"\bnext\s+(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } m ? m.Value : null;

    private static readonly Regex NextWeekday = new(@"\Anext\s+(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // "18号", "18日" with no month before it; not a building, a line or a room ("18号楼"), not "3日内"
    private static readonly Regex DayAlone = new(@"(?<![\d月/.\-年第])(?<d>[1-9]|[12]\d|3[01])\s*[号日](?![楼线门房室座馆院内后题柜窗墙卷码]|机(?!场|票)|图(?!书)|桌(?!游)|选手|教学楼|宿舍楼|会议室|考场|教室|场地|厅|[之以][内后]|游(?!泳)|前[门台面厅院排])",
        RegexOptions.CultureInvariant);

    // 22a N4 (C04): "15号到17号", "15到17号", "15日至17日"
    private static readonly Regex DaysBetween = new(
        @"(?<![\d月/.\-年])(?<a>[1-9]|[12]\d|3[01])\s*[号日]?\s*(?:到|至|-|–|~)\s*(?<b>[1-9]|[12]\d|3[01])\s*(?<u>[号日])(?![楼线门房室座馆院内后前])",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24: "1月5号到7号去槟城玩" is three days in a row and not a choice of its two ends: every day of it, up to two weeks. A longer one stays as its two ends.
    /// </summary>
    private static (IReadOnlyList<(string, DateTime)> Days, bool InARow) EveryDay(IReadOnlyList<(string Text, DateTime Date)> ends)
    {
        if (ends is not [var (first, from), var (last, to)] || (to - from).Days is not (> 0 and < CogniCustosRuntime.MostDaysInARow)) return (ends, false);
        return (Enumerable.Range(0, (to - from).Days + 1).Select(i => from.AddDays(i)).Select(d => (d == from ? first : d == to ? last : Between(d), d)).ToList(), true);

        // a day between is written as the ends are: "16号" between 15号 and 17号, "12月16日", "12/16", "Dec 16", "16 Dec"
        string Between(DateTime d)
        {
            if (first.Any(SearchTerms.IsCjk) || last.Any(SearchTerms.IsCjk))
                return (first.Contains('月', StringComparison.Ordinal) || last.Contains('月', StringComparison.Ordinal) ? $"{d.Month}月" : string.Empty) + d.Day + (first[^1] is '日' or '号' ? first[^1] : last[^1] is '号' ? '号' : '日');
            if (Regex.Match(first, @"^(\d{1,2})/\d{1,2}$") is { Success: true } slash)
                return int.Parse(slash.Groups[1].Value, CultureInfo.InvariantCulture) == from.Month ? $"{d.Month}/{d.Day}" : $"{d.Day}/{d.Month}";
            return d.ToString(char.IsLetter(first[0]) ? "MMM d" : "d MMM", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>12-24, the 1.5B: "lunch with Amy tomorrow noon" came with the place "tomorrow noon": a day or an hour is no place.</summary>
    private static bool OnlyWhen(string text) =>
        text.Trim().Length > 0 && WhenWord.Replace(WithoutDatesAndTimes(text), string.Empty).Trim().Length == 0;

    private static readonly Regex WhenWord = new(@"\b(?:at|on|in|the|this|next|noon|midday|midnight|morning|afternoon|evening|night|tonight|today|tomorrow)\b|上午|下午|早上|晚上|中午|今天|明天|后天|今晚|明晚", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>12-24: several days in a row are said ("28号到30号回老家", "Jan 5 to 7").</summary>
    public static bool DaysInARow(string message, DateTime today) =>
        (ImageEvents.MonthDayRange(message, today) ?? ImageEvents.MonthToMonth(message, today) ?? DayRange(message, today)) is { } ends && EveryDay(ends).InARow;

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
        // 「2号之前交房租」, said on the 25th: the 2nd of the month to come, and nobody has to be asked (12-26); one that has passed a few days ago is still asked about
        if (today.Day - days[0] >= LongPast && new DateTime(today.Year, today.Month, 1).AddMonths(1) is var next && days[0] <= DateTime.DaysInMonth(next.Year, next.Month)) return (all[0].Value.Trim(), next.AddDays(days[0] - 1));
        return (all[0].Value.Trim(), new DateTime(today.Year, today.Month, days[0]));
    }

    /// <summary>
    /// F5 (real window, 12-24): a day of the month said alone in a change ("把测验改到31号上午11点", "the 31st" as an answer), with its month: this month's, or the next
    /// month's that has it once this one's is over. The readers of a change know a day with a month only, and the new day was lost: the card kept the old one.
    /// </summary>
    public static string WithMonth(string? text, DateTime today)
    {
        var said = DayAlone.Replace(text ?? string.Empty, m => Coming(m.Groups["d"].Value) is { } day ? $"{day.Month}月{day.Day}{m.Value.TrimEnd()[^1]}" : m.Value);
        said = OrdinalFree.Replace(said, m => Coming(m.Groups["d"].Value) is { } day ? day.ToString("d MMMM", CultureInfo.InvariantCulture) : m.Value);
        return OrdinalAlone.Replace(said, m => Coming(m.Groups["d"].Value) is { } day ? day.ToString("d MMMM", CultureInfo.InvariantCulture) : m.Value);

        DateTime? Coming(string digits)
        {
            var d = int.Parse(digits, CultureInfo.InvariantCulture);
            if (d is < 1 or > 31) return null;
            var month = new DateTime(today.Year, today.Month, 1);
            if (d < today.Day) month = month.AddMonths(1);
            while (d > DateTime.DaysInMonth(month.Year, month.Month)) month = month.AddMonths(1);
            return month.AddDays(d - 1);
        }
    }

    // "The 22nd would be better", "Ines is busy then, the 5th would work": no preposition, and what follows speaks of a day; "the 3rd is better" may be the third of a list
    private static readonly Regex OrdinalFree = new(@"(?<=^\W*|[,;:.(]\s*|\b(?:maybe|rather|say|not|and|or|than|how\s+about|what\s+about|perhaps|then|so|but|my|is)\s+)(?:the\s+)(?<d>[4-9]|[12]\d|3[01])(?:st|nd|rd|th)\b(?=\s*(?:$|[,;!?)]|(?:at|instead|please|pls|then|thanks|thx|morning|afternoon|evening|(?:would|could|will|might|should|may)\s+(?:be|work|do|suit|also)|(?:is|was)\s+(?:better|fine|good|ok(?:ay)?|free|best|easier|possible)|works?|suits?)\b))(?!\s*,?\s*(?:of\b|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // "the 31st", "31st at 4pm", "make it the 28th", "to the 28th": the others ("on the 5th") are written out before the turn reads the sentence
    private static readonly Regex OrdinalAlone = new(
        @"(?<=^\W*(?:(?:make|move|change|push|put|bring)\s+(?:it|that|this)\s+)?(?:(?:back|forward)\s+)?|\b(?:to|on|by|until|till|from)\s+)(?:the\s+)?(?<d>\d{1,2})(?:st|nd|rd|th)\b(?=\s*(?:$|[,.;:!?)]|(?:at|to|till|until|instead|please|pls|then|from|in\s+the|thanks|thx|thank\s+you|ok(?:ay)?|because|cos|cause|since|if|and|or|but|so|with|for|now|also|too|rather|not|i|we|he|she|they|morning|afternoon|evening|night|noon|(?:would|could|will|might|should|may)\s+(?:be|work|do|suit|also)|(?:is|was)\s+(?:better|fine|good|ok(?:ay)?|free|best|easier|possible|when|the\s+(?:day|date)))\b|\d))(?!\s*,?\s*(?:of\b|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // "home from 28 to 30 December": the first of the two days, which the readers leave behind when they take the second one out
    private static readonly Regex FirstOfRange = new(@"\b(?:from\s+)?\d{1,2}\s*(?:to|till|until|through|-|–)\s*(?=\d{1,2}\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // 「我1月2号到4号在槟城」: both days and the word between them (it was called 「我到在槟城」, 3B, 12-26)
    private const string MonthEn = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)";

    /// <summary>"Meeting Dec 8 to 12 at 2pm" left a "to 12" in the name.</summary>
    private static readonly Regex RangeEn = new(@"\b(?:from\s+)?" + MonthEn + @"\.?\s+\d{1,2}(?:st|nd|rd|th)?\s*(?:to|until|till|through|-|–)\s*(?:" + MonthEn + @"\.?\s+)?\d{1,2}(?:st|nd|rd|th)?\b(?!\s*(?:[:.]\d|[ap]\.?m|o['’]?clock))"
        + @"|\b(?:from\s+)?\d{1,2}(?:st|nd|rd|th)?\s*(?:to|until|till|through|-|–)\s*\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?" + MonthEn + @"\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RangeZh = new(@"(?:从\s*)?(?:\d{1,2}\s*月\s*)?\d{1,2}\s*[日号]\s*(?:到|至|-|–|~|～)\s*(?:\d{1,2}\s*月\s*)?\d{1,2}\s*[日号]", RegexOptions.CultureInvariant);

    /// <summary>12-23: the sentence without "29号" said alone, which <see cref="WithoutDatesAndTimes"/> leaves ("29号 约了室友打球").</summary>
    public static string WithoutDayOnly(string text) => RangeZh.IsMatch(text) ? WithoutDayOnly(RangeZh.Replace(text, " ")) : RangeEn.IsMatch(text) ? WithoutDayOnly(RangeEn.Replace(text, " ")) : FirstOfRange.IsMatch(text) ? FirstOfRange.Replace(text, " ") : DayRange(text, TurnClock.Today) is not null ? DaysBetween.Replace(text, " ") : DayOnly(text, TurnClock.Today) is null ? text : Regex.Replace(DayAlone.Replace(text, "\u0002"), @"\u0002(?:\s*(?:之|以)?前)?", " ");

    /// <summary>
    /// Real window, 12-23: a weekday every week ("每周四晚上七点有社团活动", "every Tuesday", "on Thursdays"), as that weekday once: the calendar has no entries
    /// that repeat, so the next one is put down and the answer says it is only that one (T87). Null when the sentence says none.
    /// </summary>
    public static (string Once, string Day)? WeeklyAsOnce(string? message)
    {
        // 「这学期我周一下午三点有实验课」, "this semester I have lab on Monday at 3pm" (12-25): every week as well, and the term was put into the name
        if (ThisTerm.Match(message ?? string.Empty) is { Success: true } term && message!.Remove(term.Index, term.Length).Trim(' ', ',', '，') is var rest && !Weekly.IsMatch(rest) && ADayOfWeek.Match(rest) is { Success: true } its)
            return (rest, its.Value);
        if (Weekly.Match(message ?? string.Empty) is not { Success: true } m) return null;
        return (Weekly.Replace(message!, w => w.Groups["d"].Value), m.Groups["d"].Value);
    }

    private const string EnDay = "(?:mon|tues|wednes|thurs|fri|satur|sun)day";

    private static readonly Regex
        ThisTerm = new(@"(?:这个?|本)学期(?:里|都|开始)?|\b(?:in\s+)?this\s+(?:semester|term|sem)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        ADayOfWeek = new(@"(?<![上下这本一二三四五六七八九十两\d])(?:周|星期|礼拜)[一二三四五六日天]|(?<!\b(?:next|this|last|coming)\s)\b" + EnDay + @"\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Weekly = new(
        @"每一?个?\s*(?<d>(?:周|星期|礼拜)[一二三四五六日天])(?!\s*[次节一二三四五六日天])|\b(?:every|each)\s+(?<d>" + EnDay + @")\b(?:\s+(?=morning|afternoon|evening|night))?|\b(?:every\s+week|weekly)\s+on\s+(?<d>" + EnDay + @")s?\b|\b(?<d>" + EnDay + @")s\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"每天", "every day": no one day can be read from it.</summary>
    public static bool RepeatsDaily(string? message) => Daily.IsMatch(message ?? string.Empty);

    private static readonly Regex Daily = new(@"每天|每日|每晚|每早|天天|\b(?:every\s*(?:day|morning|afternoon|evening|night)|daily|each\s+day)\b|\bsetiap\s+hari\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 22a D3 (C02): a written date without a year that has passed this year ("12月1号" on 12-10, "18号" on the 20th): the date it
    /// would be next (next year; next month for a day said alone), which T30 asks about. Null when the words carry a year, are no
    /// written date, or the day is still to come. Design 40 R2: null too when this year's day is one to seven days past (T9 asks;
    /// the parser keeps this year's date) and when next year's day is within the next 180 days (taken without a question; the
    /// parser has already moved it). R3: a day said alone goes to the next month that has it (the 30th said on 31 January is 30 March).
    /// </summary>
    private const int LongPast = 10;

    public static DateTime? PassedNext(string? words, DateTime date, DateTime today)
    {
        today = today.Date;
        if (words is not null && date.Date >= today && DayAlone.Match(words.Trim()) is { Success: true } whole && whole.Length == words.Trim().Length) return null;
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

    /// <summary>The same for an item as it was read; design 48, 4-9, R4: a day word counted from its message's day too ("明天（周五）").</summary>
    public static DateClash? PictureClash(ImageEventCandidate c) => MessageDays.ClashOf(c) ?? PictureClash(c.SourceLine, c.Words, c.Date);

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

    /// <summary>
    /// 22a M3, as line A has it in the course version (12-23): an hour said with no half of the day is the one nearer to what it was (16:30 to 三点 is
    /// 15:00, 10:00 to 三点 is 15:00, 14:00 to 十点 is 10:00); as near both ways, the half it was in. Something with no hours (<paramref name="was"/> null)
    /// goes by the middle of the day. The card shows the hour, and nothing changes before it is confirmed.
    /// </summary>
    public static (string Start, string End, bool EndAssumed)? LikeBefore(string timeWords, string? was, bool english)
    {
        static TimeSpan At(string hour) => TimeSpan.Parse(hour, System.Globalization.CultureInfo.InvariantCulture);
        var before = was is null ? new TimeSpan(12, 30, 0) : At(was);
        var late = before >= TimeSpan.FromHours(12);
        // "10:00", as the calendar itself writes it, is ten in the morning; and nobody is asked to come at ten at night because the thing was in the afternoon (12-26)
        if (Regex.IsMatch(timeWords.Trim(), @"^(?:at\s+)?1[01]:\d{2}$", RegexOptions.IgnoreCase) && before < TimeSpan.FromHours(21)) return WithPeriod(timeWords, false, english);
        return new[] { late, !late }.Select(afternoon => WithPeriod(timeWords, afternoon, english)).Where(a => a is not null)
            .Where(a => At(a!.Value.Start) < TimeSpan.FromHours(22) || before >= TimeSpan.FromHours(20))
            // nobody moves the lecture of 10:00 to 04:00: an hour of the night only for what was within two hours of it (a run from 07:00 to 六点)
            .OrderBy(a => At(a!.Value.Start) < TimeSpan.FromHours(7) && (At(a.Value.Start) - before).Duration() > TimeSpan.FromHours(2) ? 1 : 0)
            .ThenBy(a => (At(a!.Value.Start) - before).Duration()).FirstOrDefault();
    }

    /// <summary>R15e: the time words read again with the morning or afternoon the student chose; null when still unread.</summary>
    public static (string Start, string End, bool EndAssumed)? WithPeriod(string timeWords, bool afternoon, bool english)
    {
        // "9 to 12" in the morning ends at noon; "12 am" is midnight
        if (english && !afternoon && ToTwelve.Match(timeWords) is { Success: true } noon && ImageEvents.TimeOf($"{noon.Groups["a"].Value}am to 12{noon.Groups["m"].Value}pm") is { AmPmUnclear: false } till) return (till.Start, till.End, till.EndAssumed);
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
