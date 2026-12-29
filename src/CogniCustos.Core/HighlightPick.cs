using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 50, C12: a result that came back with no usable highlight marks is asked about once more. The model on this
/// computer sees the result's own sentences numbered and answers 1 to 3 numbers, held to that shape; the program puts the
/// marks (<c>==…==</c>, design 27 R71) round those sentences, so not one word of the result changes.
/// </summary>
public static partial class HighlightPick
{
    public const int MaxSentences = 30;
    public const int MinChars = 6;

    /// <summary>A longer sentence is not coloured: half a paragraph in colour points at nothing.</summary>
    public const int MaxChars = 240;

    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The model this turn uses marks highlights: a cloud model, or a local one of 3 billion parameters or more (a name that
    /// shows no size counts as that, except the bundled file's). The 1.5B never marked one in the 12-17 runs (FB-17 (v)), so
    /// the switch over the results is not shown with it.
    /// </summary>
    public static bool Marks(IModelProvider provider)
    {
        var used = provider is FallbackModelProvider chain && !chain.CloudFirst ? chain.Primary : provider;
        if (!OnDevice.Is(used)) return true;
        return EvidencePick.SizeOf(NameOf(used)) is { } size ? size >= 3.0 : !used.Id.StartsWith("builtin:", StringComparison.Ordinal);
    }

    /// <summary>The model that can be asked again: on this computer, 3 billion or more, and it can be held to a shape.</summary>
    public static IConstrainedModelProvider? Askable(IModelProvider? provider)
    {
        var used = provider is FallbackModelProvider chain ? chain.CloudFirst ? null : chain.Primary : provider;
        return used is IConstrainedModelProvider held && OnDevice.Is(used) && Marks(used) ? held : null;
    }

    private static string NameOf(IModelProvider provider) => provider.Id[(provider.Id.IndexOf(':') + 1)..];

    /// <summary>
    /// The sentences of a result that can be coloured, as places in it: one line each, without a list number or bullet, not a
    /// heading, a table row, code, a line that only leads to a list ("分三步："), or text with "=" (a mark cannot hold one).
    /// </summary>
    public static IReadOnlyList<(int Index, int Length)> Sentences(string? text)
    {
        var source = text ?? string.Empty;
        var found = new List<(int Index, int Length)>();
        var inCode = false;
        for (var at = 0; at < source.Length && found.Count < MaxSentences;)
        {
            var end = source.IndexOf('\n', at);
            if (end < 0) end = source.Length;
            var line = source[at..end];
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal)) inCode = !inCode;
            else if (!inCode && !trimmed.StartsWith('#') && !trimmed.StartsWith('|'))
            {
                var from = Lead().Match(line).Length;
                foreach (var (start, length) in Cut(line, from))
                {
                    var words = line.Substring(start, length);
                    var bare = words.Replace("**", string.Empty).TrimEnd();
                    if (words.Length is < MinChars or > MaxChars || words.IndexOfAny(['=', '`', '$']) >= 0 || bare.Length == 0 || bare[^1] is ':' or '：') continue;
                    if (Count(words, "**") % 2 != 0) continue; // half a bold run: the mark would cut it
                    found.Add((at + start, length));
                    if (found.Count >= MaxSentences) break;
                }
            }

            at = end + 1;
        }

        return found;
    }

    /// <summary>How many sentences may be coloured: one of two or three, two of up to six, else three. One alone: none.</summary>
    public static int Most(int sentences) => sentences switch { < 2 => 0, <= 3 => 1, <= 6 => 2, _ => 3 };

    public static ConstrainedOutput Shape(int sentences, int most)
    {
        var numbers = string.Join(" | ", Enumerable.Range(1, sentences).Select(n => $"\"{n}\""));
        var gbnf = "root ::= \"{\\\"s\\\": [\" n" + (most > 1 ? $" (\", \" n){{0,{most - 1}}}" : string.Empty) + " \"]}\"\nn ::= " + numbers;
        var schema = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object>
            {
                ["s"] = new Dictionary<string, object>
                {
                    ["type"] = "array", ["minItems"] = 1, ["maxItems"] = most,
                    ["items"] = new Dictionary<string, object> { ["type"] = "integer", ["enum"] = Enumerable.Range(1, sentences).ToArray() },
                },
            },
            ["required"] = new[] { "s" },
            ["additionalProperties"] = false,
        });
        return new ConstrainedOutput(gbnf, schema, 24);
    }

    /// <summary>The numbers in the answer, each once, in the sentences' order; none that is not a sentence, and at most <paramref name="most"/>.</summary>
    public static IReadOnlyList<int> Parse(string? raw, int sentences, int most) =>
        Number().Matches(raw ?? string.Empty).Select(m => int.TryParse(m.Value, out var n) ? n : 0)
            .Where(n => n >= 1 && n <= sentences).Distinct().Take(most).Order().ToList();

    /// <summary>The result with <c>==</c> round the picked sentences; every other character as it was.</summary>
    public static string Mark(string text, IReadOnlyList<(int Index, int Length)> sentences, IReadOnlyList<int> picked)
    {
        var result = new StringBuilder(text);
        foreach (var n in picked.OrderDescending())
        {
            var (index, length) = sentences[n - 1];
            result.Insert(index + length, "==").Insert(index, "==");
        }

        return result.ToString();
    }

    public static (string System, string User) Prompt(string text, IReadOnlyList<(int Index, int Length)> sentences, int most)
    {
        var lang = EvidencePick.IsChinese(text) ? "zh" : "en";
        string Seg(string id) => PromptCatalog.Segment(PromptKeys.LectureHighlightPick, id + "-" + lang);
        var user = new StringBuilder().AppendLine(Seg("list"));
        for (var k = 0; k < sentences.Count; k++)
            user.AppendLine($"[{k + 1}] " + text.Substring(sentences[k].Index, sentences[k].Length).Replace("**", string.Empty));
        return (Seg("system"), user.AppendLine().Append(string.Format(Seg("ask"), most)).ToString());
    }

    /// <summary>
    /// One line's sentences: cut after 。！？ and after a . ! ? that ends an English one (a space or the line's end after it; not
    /// before a small letter, not after "e.g." or "Fig."). Closing quotes and brackets go with it, and the ** that closes a bold run.
    /// </summary>
    private static IEnumerable<(int Start, int Length)> Cut(string line, int from)
    {
        var start = from;
        for (var i = from; i < line.Length; i++)
        {
            if (!Ends(line, i)) continue;
            var end = i + 1;
            while (end < line.Length && "。！？.!?”’\"'」』）)]".Contains(line[end])) end++;
            if (Count(line[start..end], "**") % 2 != 0 && line.AsSpan(end).StartsWith("**")) end += 2;
            if (Trimmed(start, end) is { Length: > 0 } one) yield return one;
            start = end;
            i = end - 1;
        }

        if (Trimmed(start, line.Length) is { Length: > 0 } last) yield return last;

        (int Start, int Length) Trimmed(int a, int b)
        {
            while (a < b && char.IsWhiteSpace(line[a])) a++;
            while (b > a && char.IsWhiteSpace(line[b - 1])) b--;
            return (a, b - a);
        }
    }

    private static bool Ends(string line, int at)
    {
        if (line[at] is '。' or '！' or '？') return true;
        if (line[at] is not ('.' or '!' or '?')) return false;
        var next = at + 1;
        while (next < line.Length && ".!?”’\"'」』）)]*".Contains(line[next])) next++;
        if (next < line.Length && !char.IsWhiteSpace(line[next])) return false;
        while (next < line.Length && char.IsWhiteSpace(line[next])) next++;
        if (next < line.Length && char.IsLower(line[next])) return false;
        return line[at] != '.' || !Short().IsMatch(line[..at]);
    }

    private static int Count(string text, string part)
    {
        var n = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    // a quote mark, then a bullet or a list number
    [GeneratedRegex(@"^\s*(?:>\s*)*(?:(?:[-*+•·]|\d{1,2}[.)、]|[（(]\d{1,2}[）)]|[一二三四五六七八九十]{1,2}、)\s*)?")]
    private static partial Regex Lead();

    [GeneratedRegex(@"\b(?:e\.g|i\.e|vs|cf|fig|eq|no|dr|prof|mr|mrs|ms)$", RegexOptions.IgnoreCase)]
    private static partial Regex Short();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Number();
}

public sealed partial class DocLecture
{
    /// <summary>
    /// Design 50, C12: <paramref name="answer"/> with the model's 1 to 3 sentences marked; null when there is nothing to ask
    /// (too few sentences, no such model), the time ran out or the answer named none. A cancel from the caller is thrown.
    /// </summary>
    public async Task<string?> MarkHighlightsAsync(string answer, IModelProvider? provider, CancellationToken ct = default)
    {
        var sentences = HighlightPick.Sentences(answer);
        var most = HighlightPick.Most(sentences.Count);
        if (most == 0 || HighlightPick.Askable(provider) is not { } model) return null;

        var (system, user) = HighlightPick.Prompt(answer, sentences, most);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(HighlightPick.Budget);
        try
        {
            PromptTrace?.Invoke(system, user);
            var raw = await model.CompleteConstrainedAsync(system, user, HighlightPick.Shape(sentences.Count, most), budget.Token).ConfigureAwait(false);
            var picked = HighlightPick.Parse(raw, sentences.Count, most);
            _log?.Invoke($"highlight pick: {sentences.Count} sentences, answered \"{Clip(Collapse(raw), 60)}\" -> {(picked.Count == 0 ? "none" : string.Join(", ", picked))}");
            return picked.Count == 0 ? null : HighlightPick.Mark(answer, sentences, picked);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _log?.Invoke($"highlight pick: time ran out after {HighlightPick.Budget.TotalSeconds:0} s");
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log?.Invoke("highlight pick failed: " + ex.Message);
            return null;
        }
    }
}
