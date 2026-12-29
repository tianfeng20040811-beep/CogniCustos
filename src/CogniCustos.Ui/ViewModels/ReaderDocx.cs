using System.Text.RegularExpressions;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 33, R35–R36 (N3): what a .docx export holds, made from the result without asking a model. The .txt and .md
/// exports of design 27 are not touched.
/// </summary>
public static class ReaderDocx
{
    public const int BoxedChars = 300;

    private static readonly Regex Fence = new(@"^\s*```", RegexOptions.CultureInvariant);
    private static readonly Regex Heading = new(@"^#{1,6}[ \t]+(.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex Bullet = new(@"^(?<indent>[ \t]*)[-*•][ \t]+(?<text>.+)$", RegexOptions.CultureInvariant);
    private static readonly Regex Numbered = new(@"^(?<indent>[ \t]*)(?<n>\d{1,3})(?:[.)][ \t]+|、[ \t]*)(?<text>.+)$", RegexOptions.CultureInvariant);
    private static readonly Regex BoldMarks = new(@"\*\*(?=\S)(.+?)(?<=\S)\*\*", RegexOptions.CultureInvariant);

    /// <summary>
    /// R36: the action's name; the source line (D2); the boxed text (S5, 300 characters); the result (a map as a three-level
    /// list, a text result by R35) with each found supporting sentence after its item; the label last.
    /// </summary>
    public static IReadOnlyList<DocxBlock> Blocks(ReaderExchange exchange, bool highlightsOn, DateTime day)
    {
        var blocks = new List<DocxBlock>
        {
            new(DocxKind.Title, exchange.Question),
            new(DocxKind.Source, string.Format(Localizer.Get("Reader.Docx.Source"), exchange.DocumentTitle, exchange.Page, day.ToString("yyyy-MM-dd"))),
        };
        var boxed = exchange.Excerpt.Replace("\r", "").Trim();
        if (boxed.Length > 0)
            blocks.Add(new DocxBlock(DocxKind.Source, Localizer.Get("Reader.Kb.Boxed") + (boxed.Length > BoxedChars ? boxed[..BoxedChars] + "…" : boxed)));

        // R35: with 标重点 on, the highlights are bold like ** pairs; otherwise their marks go
        // design 33, R56: an answer approach is written as its numbered steps
        var body = exchange.Map is { } map && !exchange.IsFlow ? MindMapOutline.ToMarkdown(map.Root)
            : highlightsOn ? ReaderHighlights.Bold(exchange.Answer) : ReaderHighlights.Strip(exchange.Answer);
        var result = Paragraphs(body);

        // a found sentence follows the first item that starts like its point; any left over go after the result. Design 43: one that
        // may be the sentence goes too, and says so
        var found = exchange.EvidenceRows.Where(r => r.HasSentence).ToList();
        foreach (var block in result)
        {
            blocks.Add(block);
            if (block.Kind is DocxKind.Title or DocxKind.Heading or DocxKind.Code) continue;
            var plain = Plain(block.Text);
            var match = found.FirstOrDefault(r => Plain(r.Point.TrimEnd('…')) is { Length: > 0 } p && plain.StartsWith(p, StringComparison.Ordinal));
            if (match is null) continue;
            blocks.Add(new DocxBlock(DocxKind.Evidence, match.Line));
            found.Remove(match);
        }

        blocks.AddRange(found.Select(r => new DocxBlock(DocxKind.Evidence, r.Line)));
        if (exchange.HiddenNote.Length > 0) blocks.Add(new DocxBlock(DocxKind.Label, exchange.HiddenNote)); // R54: what ＿＿ stands for
        if (exchange.EvidenceLabel.Length > 0) blocks.Add(new DocxBlock(DocxKind.Label, exchange.EvidenceLabel));
        return blocks;
    }

    /// <summary>
    /// R35: a <c>#</c> line is a heading; a dash line is a list item (two spaces a level, at most three); a numbered line
    /// at the left edge is a step with its own number; fence lines go and what is between them stays as written, one
    /// paragraph with its own lines (a comment line is not a heading there); any other line is a paragraph.
    /// </summary>
    public static IReadOnlyList<DocxBlock> Paragraphs(string? text)
    {
        var blocks = new List<DocxBlock>();
        List<string>? code = null;
        void EndCode()
        {
            if (code is { Count: > 0 } && code.Any(l => l.Trim().Length > 0)) blocks.Add(new DocxBlock(DocxKind.Code, string.Join("\n", code)));
            code = null;
        }

        foreach (var raw in (text ?? string.Empty).Replace("\r", "").Split('\n'))
        {
            if (Fence.IsMatch(raw))
            {
                if (code is null) code = [];
                else EndCode();
                continue;
            }

            if (code is not null)
            {
                code.Add(raw.TrimEnd());
                continue;
            }

            if (raw.Trim().Length == 0) continue;
            if (Heading.Match(raw.TrimStart()) is { Success: true } h)
                blocks.Add(new DocxBlock(DocxKind.Heading, h.Groups[1].Value.Trim()));
            else if (Bullet.Match(raw) is { Success: true } b)
                blocks.Add(new DocxBlock(DocxKind.List, b.Groups["text"].Value.Trim(), Level(b.Groups["indent"].Value)));
            else if (Numbered.Match(raw) is { Success: true } n && Level(n.Groups["indent"].Value) == 0)
                blocks.Add(new DocxBlock(DocxKind.Step, n.Groups["text"].Value.Trim(), 0, int.Parse(n.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture)));
            else if (Numbered.Match(raw) is { Success: true } deeper)
                blocks.Add(new DocxBlock(DocxKind.List, deeper.Groups["text"].Value.Trim(), Level(deeper.Groups["indent"].Value)));
            else
                blocks.Add(new DocxBlock(DocxKind.Body, raw.Trim()));
        }

        EndCode(); // an answer cut off inside a block
        return blocks;
    }

    /// <summary>R37: the save box's types in order: .txt (the default), .docx (D1), .md.</summary>
    public static IReadOnlyList<(string Name, string Pattern)> SaveTypes() =>
    [
        (Localizer.Get("Reader.Export.Txt"), "*.txt"),
        (Localizer.Get("Reader.Docx.Type"), "*.docx"),
        ("Markdown", "*.md"),
    ];

    private static int Level(string indent) => Math.Min(2, indent.Replace("\t", "  ").Length / 2);

    private static string Plain(string text) => BoldMarks.Replace(text, "$1").Replace(" ", "").Trim();
}
