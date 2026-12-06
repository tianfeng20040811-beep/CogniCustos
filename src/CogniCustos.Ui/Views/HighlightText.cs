using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace CogniCustos.Ui.Views;

/// <summary>A text with the searched words marked (TodayChip background, semi-bold): the search panel's titles.</summary>
public sealed class HighlightText : TextBlock
{
    public static readonly StyledProperty<string?> SourceProperty =
        AvaloniaProperty.Register<HighlightText, string?>(nameof(Source));

    public static readonly StyledProperty<IReadOnlyList<string>?> WordsProperty =
        AvaloniaProperty.Register<HighlightText, IReadOnlyList<string>?>(nameof(Words));

    public string? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public IReadOnlyList<string>? Words
    {
        get => GetValue(WordsProperty);
        set => SetValue(WordsProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty || change.Property == WordsProperty) Build();
    }

    /// <summary>The marked spans of a text: (start, length), merged and in order.</summary>
    public static IReadOnlyList<(int Start, int Length)> Marks(string text, IReadOnlyList<string>? words)
    {
        var spans = new List<(int Start, int End)>();
        foreach (var word in words ?? [])
        {
            if (word.Length == 0) continue;
            var at = 0;
            while ((at = text.IndexOf(word, at, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                spans.Add((at, at + word.Length));
                at += word.Length;
            }
        }

        var merged = new List<(int Start, int Length)>();
        foreach (var (start, end) in spans.OrderBy(s => s.Start))
        {
            if (merged.Count > 0 && start <= merged[^1].Start + merged[^1].Length)
            {
                var last = merged[^1];
                merged[^1] = (last.Start, Math.Max(last.Start + last.Length, end) - last.Start);
            }
            else merged.Add((start, end - start));
        }

        return merged;
    }

    private void Build()
    {
        var text = Source ?? string.Empty;
        Inlines ??= new InlineCollection();
        Inlines.Clear();
        var at = 0;
        IBrush? chip = null;
        if (Application.Current?.TryFindResource("TodayChip", Application.Current.ActualThemeVariant, out var found) == true)
            chip = found as IBrush ?? (found is Color c ? new SolidColorBrush(c) : null);
        foreach (var (start, length) in Marks(text, Words))
        {
            if (start > at) Inlines.Add(new Run(text[at..start]));
            Inlines.Add(new Run(text.Substring(start, length)) { FontWeight = FontWeight.SemiBold, Background = chip });
            at = start + length;
        }

        if (at < text.Length) Inlines.Add(new Run(text[at..]));
    }
}
