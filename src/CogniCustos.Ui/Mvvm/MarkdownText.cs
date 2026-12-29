using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace CogniCustos.Ui.Mvvm;

/// <summary>One run of formatted text; a line break is its own piece with <see cref="Text"/> "\n".</summary>
public sealed record MarkdownPiece(string Text, bool Bold = false, bool Code = false, bool Heading = false);

/// <summary>
/// The small part of Markdown models actually write, shown as formatting instead of symbols:
/// headings, bold, bullet and numbered lists, inline code and code blocks. Everything else stays as
/// typed (a lone * or _ is not touched, so "a*b" survives).
/// </summary>
public static partial class MarkdownText
{
    public static readonly AttachedProperty<string?> SourceProperty =
        AvaloniaProperty.RegisterAttached<SelectableTextBlock, string?>("Source", typeof(MarkdownText));

    static MarkdownText() => SourceProperty.Changed.AddClassHandler<SelectableTextBlock>(Render);

    public static void SetSource(SelectableTextBlock block, string? value) => block.SetValue(SourceProperty, value);

    public static string? GetSource(SelectableTextBlock block) => block.GetValue(SourceProperty);

    private static void Render(SelectableTextBlock block, AvaloniaPropertyChangedEventArgs e)
    {
        var inlines = new InlineCollection();
        foreach (var piece in Parse(e.NewValue as string))
        {
            if (piece.Text == "\n")
            {
                inlines.Add(new LineBreak());
                continue;
            }

            var run = new Run(piece.Text);
            if (piece.Bold || piece.Heading) run.FontWeight = FontWeight.SemiBold;
            if (piece.Heading) run.FontSize = 16;
            if (piece.Code) run.FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace");
            inlines.Add(run);
        }

        block.Inlines = inlines;
    }

    /// <summary>The same words for a line that shows no formatting (the record of requests, the starred answers): the marks stood there as stars (12-29).</summary>
    public static string Plain(string? text) => string.Concat(Parse(text).Select(p => p.Text));

    public static IReadOnlyList<MarkdownPiece> Parse(string? text)
    {
        var pieces = new List<MarkdownPiece>();
        var lines = MathText.Plain(text).Replace("\r\n", "\n").Split('\n');
        var inCode = false;
        var first = true;
        foreach (var line in lines)
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inCode = !inCode;
                continue;
            }

            if (!first) pieces.Add(new MarkdownPiece("\n"));
            first = false;

            if (inCode)
            {
                pieces.Add(new MarkdownPiece(line, Code: true));
                continue;
            }

            if (Heading().Match(line) is { Success: true } heading)
            {
                pieces.Add(new MarkdownPiece(heading.Groups[1].Value.Replace("**", ""), Heading: true));
                continue;
            }

            var body = line;
            if (Bullet().Match(line) is { Success: true } bullet)
            {
                pieces.Add(new MarkdownPiece(bullet.Groups[1].Value + "• "));
                body = bullet.Groups[2].Value;
            }

            Inline(body, pieces);
        }

        return pieces;
    }

    private static void Inline(string text, List<MarkdownPiece> pieces)
    {
        var at = 0;
        foreach (Match match in Marks().Matches(text))
        {
            if (match.Index > at) pieces.Add(new MarkdownPiece(text[at..match.Index]));
            if (match.Groups["bold"].Success) pieces.Add(new MarkdownPiece(match.Groups["bold"].Value, Bold: true));
            else pieces.Add(new MarkdownPiece(match.Groups["code"].Value, Code: true));
            at = match.Index + match.Length;
        }

        if (at < text.Length) pieces.Add(new MarkdownPiece(text[at..]));
    }

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+(.+?)\s*#*\s*$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^(\s*)[-*+]\s+(.*)$")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"\*\*(?<bold>[^*\n]+?)\*\*|`(?<code>[^`\n]+)`")]
    private static partial Regex Marks();
}
