using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Mvvm;

/// <summary>
/// Design 27, R75: the reader's results go through <see cref="HighlightSourceProperty"/> instead of <c>Source</c>. The
/// AI's <c>==words==</c> marks (as <see cref="ReaderHighlights"/> recognises them) are drawn on the highlight colour when
/// <see cref="ShowHighlightsProperty"/> is true and taken away when it is false. <c>Source</c> does not touch <c>==</c>, so
/// the chat bubbles are not affected.
/// </summary>
public static partial class MarkdownText
{
    private const char HighlightStart = '';
    private const char HighlightEnd = '';

    public static readonly AttachedProperty<string?> HighlightSourceProperty =
        AvaloniaProperty.RegisterAttached<SelectableTextBlock, string?>("HighlightSource", typeof(MarkdownText));

    public static readonly AttachedProperty<bool> ShowHighlightsProperty =
        AvaloniaProperty.RegisterAttached<SelectableTextBlock, bool>("ShowHighlights", typeof(MarkdownText), true);

    public static readonly AttachedProperty<IBrush?> HighlightBrushProperty =
        AvaloniaProperty.RegisterAttached<SelectableTextBlock, IBrush?>("HighlightBrush", typeof(MarkdownText));

    // a field initialiser: the partial class has one static constructor, in the other file
    private static readonly IDisposable[] HighlightHandlers =
    [
        HighlightSourceProperty.Changed.AddClassHandler<SelectableTextBlock>((b, _) => RenderHighlighted(b)),
        ShowHighlightsProperty.Changed.AddClassHandler<SelectableTextBlock>((b, _) => RenderHighlighted(b)),
        HighlightBrushProperty.Changed.AddClassHandler<SelectableTextBlock>((b, _) => RenderHighlighted(b)),
    ];

    public static void SetHighlightSource(SelectableTextBlock block, string? value) => block.SetValue(HighlightSourceProperty, value);
    public static string? GetHighlightSource(SelectableTextBlock block) => block.GetValue(HighlightSourceProperty);
    public static void SetShowHighlights(SelectableTextBlock block, bool value) => block.SetValue(ShowHighlightsProperty, value);
    public static bool GetShowHighlights(SelectableTextBlock block) => block.GetValue(ShowHighlightsProperty);
    public static void SetHighlightBrush(SelectableTextBlock block, IBrush? value) => block.SetValue(HighlightBrushProperty, value);
    public static IBrush? GetHighlightBrush(SelectableTextBlock block) => block.GetValue(HighlightBrushProperty);

    /// <summary>The pieces with a flag for the highlighted runs (for the renderer and the tests).</summary>
    public static IReadOnlyList<(MarkdownPiece Piece, bool Highlighted)> ParseHighlighted(string? text, bool show)
    {
        var source = text ?? string.Empty;
        var marks = ReaderHighlights.Find(source);
        var marked = new System.Text.StringBuilder();
        var at = 0;
        foreach (var (index, length, words) in marks)
        {
            marked.Append(source, at, index - at);
            if (show) marked.Append(HighlightStart).Append(words).Append(HighlightEnd);
            else marked.Append(words);
            at = index + length;
        }

        marked.Append(source, at, source.Length - at);
        var result = new List<(MarkdownPiece, bool)>();
        var inside = false;
        foreach (var piece in Parse(marked.ToString()))
        {
            if (piece.Text == "\n" || piece.Text.IndexOfAny([HighlightStart, HighlightEnd]) < 0)
            {
                result.Add((piece, inside && piece.Text != "\n"));
                continue;
            }

            var part = new System.Text.StringBuilder();
            foreach (var c in piece.Text)
            {
                if (c is HighlightStart or HighlightEnd)
                {
                    if (part.Length > 0) result.Add((piece with { Text = part.ToString() }, inside));
                    part.Clear();
                    inside = c == HighlightStart;
                    continue;
                }

                part.Append(c);
            }

            if (part.Length > 0) result.Add((piece with { Text = part.ToString() }, inside));
        }

        return result;
    }

    private static void RenderHighlighted(SelectableTextBlock block)
    {
        var brush = block.GetValue(HighlightBrushProperty) ?? new SolidColorBrush(Color.Parse(ReaderHighlights.HexOf(null)));
        var inlines = new InlineCollection();
        foreach (var (piece, highlighted) in ParseHighlighted(block.GetValue(HighlightSourceProperty), block.GetValue(ShowHighlightsProperty)))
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
            if (highlighted)
            {
                run.Background = brush;
                run[!TextElement.ForegroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("ReaderHighlightInk");
            }

            inlines.Add(run);
        }

        block.Inlines = inlines;
    }
}
