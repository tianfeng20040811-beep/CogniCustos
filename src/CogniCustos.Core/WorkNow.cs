using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 57: two small questions the model on this computer answers before a sentence is taken for an entry. Does what the student wants
/// come in the answer, or go into their calendar or tasks? And, when the sentence brings a text along, do they want that text back in
/// another form? The intent frame read "翻译成英文：老师，我明天要去医院" as an event called "去医院" on all tiers (12-17).
/// </summary>
public static class WorkNow
{
    /// <summary>What a small question is shown of a long message: its beginning and its end, where the request stands.</summary>
    private const int Head = 140, Tail = 60;

    /// <summary>A longer text is not worked on in one go: the local models have room for about this much and its answer.</summary>
    public const int MaxText = 1500;

    private static string Part(string key, string name, bool chinese, string? sentence = null) =>
        PromptCatalog.Segment(key, chinese ? name : name + "-en", sentence is null ? null : new Dictionary<string, string> { ["sentence"] = Short(sentence) })
            .Replace("\r\n", "\n");

    internal static string Short(string sentence)
    {
        var one = Regex.Replace(sentence.Trim(), @"\s*\n\s*", " ");
        return one.Length <= Head + Tail + 10 ? one : one[..Head] + "……" + one[^Tail..];
    }

    public static string WhereSystem(bool chinese) => Part(PromptKeys.WorkWhere, "instruction", chinese);

    public static string WhereUser(string sentence, bool chinese) => Part(PromptKeys.WorkWhere, "examples", chinese, sentence);

    public static readonly ConstrainedOutput WhereOutput = new(
        "root ::= \"{\\\"where\\\": \\\"\" (\"reply\" | \"plan\") \"\\\"}\"",
        """{"type":"object","properties":{"where":{"type":"string","enum":["reply","plan"]}},"required":["where"]}""", 14);

    /// <summary>True: in the answer, now; false: into the calendar or the tasks; null: not an answer of that shape.</summary>
    public static bool? InTheReply(string? raw) => Word(raw, "where") switch { "reply" => true, "plan" => false, _ => null };

    public static string JobSystem(bool chinese) => Part(PromptKeys.WorkJob, "instruction", chinese);

    public static string JobUser(string sentence, bool chinese) => Part(PromptKeys.WorkJob, "examples", chinese, sentence);

    public static readonly ConstrainedOutput JobOutput = new(
        "root ::= \"{\\\"job\\\": \\\"\" (\"rewrite\" | \"answer\") \"\\\"}\"",
        """{"type":"object","properties":{"job":{"type":"string","enum":["rewrite","answer"]}},"required":["job"]}""", 14);

    /// <summary>Asked to name the job, the 3B got 3 of 64 sentences wrong; asked "is it the same text, yes or no", 16 (12-17).</summary>
    public static bool IsRewrite(string? raw) => Word(raw, "job") == "rewrite";

    private static string? Word(string? raw, string field)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var json = JsonDocument.Parse(raw.Trim());
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(field, out var value)
                   && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly Regex Quoted = new(@"「([^」]+)」|『([^』]+)』|“([^”]+)”|""([^""]+)""", RegexOptions.CultureInvariant);

    /// <summary>
    /// The request and the text a sentence brings along: the text stands after a colon (not one inside a clock time), after a line break,
    /// or between quotation marks, with two letters or more on both sides ("把这段话翻译成英文：今天的课很有意思", "「作业要按时交」用英文怎么说").
    /// Null when it brings none.
    /// </summary>
    public static (string Request, string Text)? Parts(string? message)
    {
        var all = (message ?? string.Empty).Replace("\r\n", "\n").Trim();
        static bool Says(string part) => part.Count(char.IsLetter) >= 2;
        foreach (var cut in new[] { CogniCustosRuntime.LabelColon(all), all.IndexOf('\n') })
            if (cut > 0 && Says(all[..cut]) && Says(all[(cut + 1)..])) return (all[..cut].Trim(), all[(cut + 1)..].Trim());
        foreach (Match m in Quoted.Matches(all))
            if (Says(m.Value) && Says(all.Remove(m.Index, m.Length)))
                return (all.Remove(m.Index, m.Length).Trim(' ', '，', ','), m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value.Trim());
        return null;
    }

    public static bool BringsText(string? message) => Parts(message) is not null;

    /// <summary>The language of the request, not of the text: "翻译成英文：…" is Chinese, "into Chinese please: …" is not.</summary>
    public static bool AskedInChinese(string? message) =>
        (Parts(message)?.Request ?? message ?? string.Empty).Count(c => c is >= '\u4e00' and <= '\u9fff') >= 2;

    public static string TextSystem(bool chinese) => Part(PromptKeys.WorkText, "instruction", chinese);

    public static string TextUser((string Request, string Text) parts, bool chinese) =>
        PromptCatalog.Segment(PromptKeys.WorkText, chinese ? "examples" : "examples-en", new Dictionary<string, string> { ["request"] = parts.Request, ["text"] = parts.Text })
            .Replace("\r\n", "\n");

    /// <summary>
    /// A weekday the result names and the text does not, beside the text's own: the 7B wrote "Khamis" (Thursday) for 星期五 (12-17). Null when
    /// they agree, or when the text names none.
    /// </summary>
    public static (DayOfWeek InText, DayOfWeek Written)? OtherWeekday(string text, string result)
    {
        var own = RelativeDates.WeekdaysIn(text, joined: true);
        if (own.Count == 0) return null;
        foreach (var day in RelativeDates.WeekdaysIn(result))
            if (!own.Contains(day)) return (own[0], day);
        return null;
    }

    private static readonly Regex Label = new(@"^\s*(?:结果|Result)\s*[:：]\s*", RegexOptions.CultureInvariant);
    private static readonly Regex Script = new(@"^\s*(?:要求|文字|结果|Request|Text|Result)\s*[:：]", RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>
    /// The finished text without the quotation marks or the label a model puts before it; marks inside it stay. Empty when the model wrote the
    /// examples of the prompt out again (the 3B did, once in 33).
    /// </summary>
    public static string Finished(string? answer)
    {
        var text = Label.Replace((answer ?? string.Empty).Trim(), string.Empty, 1);
        if (Script.IsMatch(text)) return string.Empty;
        foreach (var (open, close) in new[] { ('"', '"'), ('“', '”'), ('「', '」') })
            if (text.Length > 2 && text[0] == open && text[^1] == close && text[1..^1].IndexOfAny([open, close]) < 0) return text[1..^1].Trim();
        return text;
    }
}
