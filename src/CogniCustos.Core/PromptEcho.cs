using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 57, R8: a small model sometimes answers with sentences of its own instructions. Asked "suggest a title for my report", the 3B wrote out
/// the two lines of the prompt that say which language to answer in (12-17). Those sentences go; what is the model's own stays.
/// </summary>
public static class PromptEcho
{
    /// <summary>Shorter pieces may be the same by chance ("直接回答问题。").</summary>
    private const int Shortest = 14;

    /// <summary>The program's own lines about earlier turns, as the prompt writes them ("• 学生问过「…」，你答过「…」").</summary>
    private static readonly Regex EarlierLine = new(@"^[ \t]*•[ \t]*(?:学生问过「|The student asked "").*$\n?", RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>The label the calls already made carry in the prompt ("工具：{…}"), at the start of an answer.</summary>
    private static readonly Regex CallLabel = new(@"\A\s*(?:[-*•]\s*)?(?:调用工具|工具|Call)\s*[:：]\s*(?=\{|\n|\z)", RegexOptions.CultureInvariant);

    public static string WithoutCallLabel(string text) => CallLabel.Replace(text, string.Empty);

    private static readonly Regex Piece = new(@"[^。！？!?\n]+[。！？!?\n]*", RegexOptions.CultureInvariant);

    public static string Strip(string? answer, string instructions)
    {
        var text = answer ?? string.Empty;
        if (text.Length < Shortest || instructions.Length == 0) return text;
        var own = EarlierLine.Replace(text, string.Empty);
        if (!WithoutCallLabel(own).StartsWith('{')) own = WithoutCallLabel(own);   // before a call the label goes together with the call
        var found = own.Length != text.Length;
        var kept = Piece.Replace(own, piece =>
        {
            var said = piece.Value.Trim();
            if (said.Length < Shortest || !instructions.Contains(said, StringComparison.Ordinal)) return piece.Value;
            found = true;
            return string.Empty;
        });
        return found ? kept.Trim() : text;
    }

    // Chinese has no spaces: every two characters standing side by side count as a word
    private static readonly Regex Word = new(@"(?<w>[A-Za-z']+)|(?=(?<w>[\u4e00-\u9fff]{2}))", RegexOptions.CultureInvariant);

    private static HashSet<string> Words(string? text) =>
        Word.Matches(text ?? string.Empty).Select(m => m.Groups["w"].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The answer says again, in nearly the same words, the line the program added to the prompt: six words in ten or more are that line's.</summary>
    public static bool Restates(string? answer, string line)
    {
        var (said, ours) = (Words(answer), Words(line));
        return said.Count >= 8 && said.Count(ours.Contains) * 10 >= said.Count * 6;
    }

    /// <summary>R6: what a failed tool said is about its own arguments when it names one of them; "no task #5" is about the student's things.</summary>
    public static bool IsComplaint(string said, IEnumerable<string> arguments) =>
        arguments.Any(a => Regex.IsMatch(said, $@"(?<![A-Za-z]){Regex.Escape(a)}(?![A-Za-z])", RegexOptions.CultureInvariant));

    /// <summary>
    /// R6: the answer reads out what a tool said about its own arguments ("section must be one of: brief, notes, proposals, output", the 7B on
    /// 帮我用英文写一句话跟老师请假, 12-17): two in five of those words or more are there (a Chinese answer keeps only
    /// the names), and they are a quarter of the answer or more.
    /// </summary>
    public static bool ReadsOut(string? answer, string complaint)
    {
        var (said, ours) = (Words(answer), Words(complaint));
        var both = ours.Count(said.Contains);
        return both >= 4 && both * 5 >= ours.Count * 2 && both * 4 >= said.Count;
    }
}
