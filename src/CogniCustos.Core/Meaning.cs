using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// What a sentence of the student means, written down by the model on this computer so that it can be understood without the talk before. The model only reads: the program checks the names, takes the
/// days and hours from the student's own words, works out, writes and answers.
/// </summary>
/// <param name="Kind">One of <see cref="MeaningReader.Kinds"/>.</param>
/// <param name="Lean">What the sentence leans on: the thing, day or topic spoken of just before; empty when it stands on its own.</param>
/// <param name="Say">What is wanted, one plain sentence for each thing; empty for talk.</param>
public sealed record Meaning(string Kind, string Lean, IReadOnlyList<string> Say);

public static partial class MeaningReader
{
    /// <summary>The wish was written out by the program, not by a model: the text writer is told it.</summary>
    internal const string KnownWish = "=known";

    public const string Order = "order", Ask = "ask", App = "app", Text = "text", Outside = "outside", Know = "know", Chat = "chat";

    public static readonly IReadOnlyList<string> Kinds = [Order, Ask, App, Text, Outside, Know, Chat];

    public const int MostSentences = 3;

    private const int MaxLean = 60, MaxSay = 170;

    /// <summary>The form the answer is held to: a grammar for the built-in engine, a schema for Ollama.</summary>
    public static ConstrainedOutput Output { get; } = Make();

    /// <summary>12-26: the same form for a model with a trained reader beside it, or one trained as a whole: no long instruction, so nothing is kept.</summary>
    /// <remarks>
    /// 12-27: it says as well how sure it is of the kind, and where it hears talk without being sure, what else it may have been. Counted on 578 sentences of talks nobody had asked before: of the kinds
    /// it was less than 97 % sure of, one in four was wrong, of the others one in thirty; and of the wrong ones the kind that came next was right in four of five.
    /// </remarks>
    public static ConstrainedOutput ReaderOutput { get; } = Output with { KeepsAlso = false, ByReader = true, Fork = new("\"kind\":\"", Kinds, Chat, 0.95) };

    /// <summary>What the engine gives for <see cref="ConstrainedOutput.Fork"/>: the reading, how sure it is of its kind, and the other reading, when there is one.</summary>
    public static (string First, double Sure, Meaning? Other) Forked(string? raw) =>
        raw?.Split('\t') is [var first, var share, var other] && double.TryParse(share, NumberStyles.Float, CultureInfo.InvariantCulture, out var sure) ? (first, sure, Parse(other)) : (raw ?? string.Empty, 1, null);

    private static ConstrainedOutput Make()
    {
        var gbnf = string.Join('\n',
            "root ::= \"{\\\"lean\\\": \\\"\" ch{0," + MaxLean + "} \"\\\", \\\"kind\\\": \\\"\" kind \"\\\", \\\"say\\\": [\" (say (\", \" say){0," + (MostSentences - 1) + "})? \"]}\"",
            "kind ::= " + string.Join(" | ", Kinds.Select(k => "\"" + k + "\"")),
            "say ::= \"\\\"\" ch{1," + MaxSay + "} \"\\\"\"",
            "ch ::= [^\"\\\\\\n\\r]");
        var schema = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object>
            {
                ["lean"] = new { type = "string" },
                ["kind"] = new { type = "string", @enum = Kinds },
                ["say"] = new { type = "array", items = new { type = "string" }, maxItems = MostSentences },
            },
            ["required"] = new[] { "lean", "kind", "say" },
        });
        return new ConstrainedOutput(gbnf, schema, 180) { KeepsAlso = true };
    }

    public static string System(bool chinese) => chinese ? PlainZh : PlainEn;

    /// <summary>What a model that was trained for this step alone is told (12-26): the training holds the rest, so there are no rules and no solved examples.</summary>
    public const string TrainedSystem = "Read what the student says to the study assistant and write down what is wanted in plain standard sentences, as one line of JSON.";

    // a source file on Windows ends its lines with two marks, and a small model reads those as something else (12-17)
    private static readonly string PlainZh = Plain(Zh), PlainEn = Plain(En);

    private static string Plain(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The time, the lines the sentence can be about, the turns before and the sentence itself; in front of them solved examples (<see cref="ExampleBook"/>), when there are any.</summary>
    public static string User(bool chinese, DateTime now, IReadOnlyList<string> lines, IReadOnlyList<(string Said, string Answer)> before, string said, string examples = "")
    {
        var clock = now.ToString("HH:mm", CultureInfo.InvariantCulture);
        var text = examples + (chinese ? $"现在：{now.Year}年{now.Month}月{now.Day}日 {RelativeDates.WeekdayName(now)} {clock}\n这几行：\n" : $"Now: {now.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture)}, {clock}\nThe lines:\n");
        text += string.Join('\n', lines.Select(l => "- " + l)) + "\n\n";
        foreach (var (words, answer) in before)
            text += chinese ? $"学生：{OneLine(words, 200)}\n助手：{OneLine(answer, 260)}\n" : $"Student: {OneLine(words, 200)}\nAssistant: {OneLine(answer, 260)}\n";
        return text + (chinese ? "新话：" : "New: ") + OneLine(said, 300);
    }

    private static string OneLine(string text, int most)
    {
        var line = Regex.Replace(text, @"\s+", " ").Trim();
        return line.Length <= most ? line : line[..most];
    }

    /// <summary>Null when it is not of the form: then the sentence is read the way it was read before.</summary>
    public static Meaning? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Split('\t')[0];   // what stands behind it: Forked
        try
        {
            using var doc = JsonDocument.Parse(raw[raw.IndexOf('{')..(raw.LastIndexOf('}') + 1)]);
            var root = doc.RootElement;
            if (!root.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String || !Kinds.Contains(kind.GetString()!) || !root.TryGetProperty("say", out var say) || say.ValueKind != JsonValueKind.Array) return null;
            var sentences = say.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => Regex.Replace(s.GetString()!, @"\s+", " ").Trim()).Where(s => s.Length > 1).Distinct().Take(MostSentences).ToList();
            var lean = root.TryGetProperty("lean", out var on) && on.ValueKind == JsonValueKind.String ? on.GetString()!.Trim() : string.Empty;
            return kind.GetString() is var k && k != Chat && sentences.Count == 0 ? null : new Meaning(k!, lean, k == Chat ? [] : sentences);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
