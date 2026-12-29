using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

namespace CogniCustos.Ui.Mvvm;

/// <summary>
/// Draws a text with the given words marked (design 06, F7; shared with the global search, so the name says nothing about the
/// knowledge base): <c>local:HighlightText.Source</c> and <c>local:HighlightText.Terms</c> on a TextBlock. Matches are found
/// without regard to case; neighbouring matches become one marked run.
/// </summary>
public static class HighlightText
{
    public static readonly AttachedProperty<string?> SourceProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, string?>("Source", typeof(HighlightText));

    public static readonly AttachedProperty<IReadOnlyList<string>?> TermsProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, IReadOnlyList<string>?>("Terms", typeof(HighlightText));

    static HighlightText()
    {
        SourceProperty.Changed.AddClassHandler<TextBlock>((block, _) => Render(block));
        TermsProperty.Changed.AddClassHandler<TextBlock>((block, _) => Render(block));
    }

    public static string? GetSource(TextBlock block) => block.GetValue(SourceProperty);
    public static void SetSource(TextBlock block, string? value) => block.SetValue(SourceProperty, value);
    public static IReadOnlyList<string>? GetTerms(TextBlock block) => block.GetValue(TermsProperty);
    public static void SetTerms(TextBlock block, IReadOnlyList<string>? value) => block.SetValue(TermsProperty, value);

    /// <summary>The pieces of a text, each marked or not; neighbouring marked pieces are merged.</summary>
    public static IReadOnlyList<(string Text, bool Marked)> Split(string text, IReadOnlyList<string>? terms)
    {
        var marks = new bool[text.Length];
        foreach (var term in (terms ?? []).Where(t => !string.IsNullOrWhiteSpace(t)))
            for (var at = text.IndexOf(term, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(term, at + 1, StringComparison.OrdinalIgnoreCase))
                for (var i = at; i < at + term.Length && i < marks.Length; i++) marks[i] = true;
        var pieces = new List<(string, bool)>();
        var start = 0;
        for (var i = 1; i <= text.Length; i++)
        {
            if (i < text.Length && marks[i] == marks[start]) continue;
            pieces.Add((text[start..i], text.Length > 0 && marks[start]));
            start = i;
        }

        return pieces;
    }

    private static void Render(TextBlock block)
    {
        var text = GetSource(block) ?? string.Empty;
        var inlines = new InlineCollection();
        foreach (var (piece, marked) in Split(text, GetTerms(block)))
        {
            var run = new Run(piece);
            if (marked)
            {
                run.FontWeight = FontWeight.SemiBold;
                run[!TextElement.BackgroundProperty] = new DynamicResourceExtension("TodayChip");
            }

            inlines.Add(run);
        }

        block.Inlines = inlines;
    }
}
