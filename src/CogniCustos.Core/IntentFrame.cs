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
    IReadOnlyList<(string Text, string Start, string End, bool EndAssumed)> Times)
{
    public bool HasTime => Start is not null && !AmPmUnclear;
    public bool SeveralDates => Dates.Count > 1;
    public bool SeveralTimes => Times.Count > 1;
}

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

    public static ConstrainedOutput Output { get; } = new(Gbnf, JsonSchema, MaxTokens);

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
    public static FrameReading Read(IntentFrameValue frame, string message, DateTime today)
    {
        today = today.Date;
        DateTime? date = null;
        string? dateWords = null;
        IReadOnlyList<(string, DateTime)> dates = [];
        // design 22a, L1: the program's reading of the whole sentence comes first. One date in the sentence: that one, whatever
        // the model copied. Several: the model's span says which, when it reads as one of them; else they are handed back
        var saidDates = ImageEvents.DatesIn(message, today).GroupBy(d => d.Date).Select(g => g.First()).ToList();
        var spanDates = frame.DateText.Length > 0 ? ImageEvents.DatesIn(frame.DateText, today) : [];
        if (saidDates.Count == 1) (dateWords, date) = (saidDates[0].Text, saidDates[0].Date);
        else if (spanDates.Count > 0) (dateWords, date) = (frame.DateText, spanDates[0].Date);
        else if (saidDates.Count > 1) dates = saidDates;

        string? start = null, end = null, timeWords = null;
        bool endAssumed = false, unclear = false, unread = false;
        IReadOnlyList<(string, string, string, bool)> times = [];
        var saidTimes = AllTimes(message).GroupBy(t => (t.Start, t.End)).Select(g => g.First()).ToList();
        var spanTime = frame.TimeText.Length > 0 ? ImageEvents.TimeOf(frame.TimeText) : null;
        var held = frame.TimeText.Length > 0 ? saidTimes.Where(w => w.Text.Contains(frame.TimeText, StringComparison.Ordinal)).ToList() : [];
        if (saidTimes.Count == 1 && !(saidTimes[0].AmPmUnclear && spanTime is { AmPmUnclear: false }))
            (timeWords, start, end, endAssumed, unclear) = (saidTimes[0].Text, saidTimes[0].Start, saidTimes[0].End, saidTimes[0].EndAssumed, saidTimes[0].AmPmUnclear);
        else if (held.Count == 1)   // the model copied "7点" out of "晚上7点": the sentence's time that holds the span
            (timeWords, start, end, endAssumed, unclear) = (held[0].Text, held[0].Start, held[0].End, held[0].EndAssumed, held[0].AmPmUnclear);
        else if (spanTime is { } v) (timeWords, start, end, endAssumed, unclear) = (frame.TimeText, v.Start, v.End, v.EndAssumed, v.AmPmUnclear);
        else if (saidTimes.Count > 1) times = saidTimes.Select(t => (t.Text, t.Start, t.End, t.EndAssumed)).ToList();
        // "三点", "at 3": R15e asks morning or afternoon; a span that is no clock time at all ("半小时") is not a time (22a, I7)
        else if (Regex.IsMatch(frame.TimeText, @"\d\s*[点时:：]|[零一二两三四五六七八九十]\s*[点时]|\bat\s+\d", RegexOptions.IgnoreCase)) unread = true;

        return new FrameReading(date, dateWords, start, end, endAssumed, timeWords, unclear, unread, dates, times);
    }

    /// <summary>R15e: the time words read again with the morning or afternoon the student chose; null when still unread.</summary>
    public static (string Start, string End, bool EndAssumed)? WithPeriod(string timeWords, bool afternoon, bool english)
    {
        var said = english ? timeWords + (afternoon ? " pm" : " am") : (afternoon ? "下午" : "上午") + timeWords;
        if (ImageEvents.TimeOf(said) is { AmPmUnclear: false } t) return (t.Start, t.End, t.EndAssumed);
        // "3pm" without the space, for "at 3"
        if (english && ImageEvents.TimeOf(Regex.Replace(timeWords, @"(\d)\s*$", "$1" + (afternoon ? "pm" : "am"))) is { AmPmUnclear: false } t2)
            return (t2.Start, t2.End, t2.EndAssumed);
        return null;
    }
}
