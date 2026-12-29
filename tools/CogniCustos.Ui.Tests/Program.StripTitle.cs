using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Open item 606 (12-17, line B): on the narrowest window a card of the 7 days wraps its title in two lines, and the first line
/// holds a whole word: 「示例：」 above 「ABC123 …」, never 「示」 alone above 「例：ABC…」.
/// </summary>
internal static partial class Program
{
    private static void StripTitleTests()
    {
        Test("strip_a_narrow_card_keeps_a_whole_word_on_the_first_line_of_its_title", (_, _) =>
        {
            // what is drawn gets a place to break after the mark, and only there: times and English stay as they are
            Check(LineBreaks.AfterPhraseMarks("示例：ABC123") == "示例：\u200B\u2060ABC123" && LineBreaks.AfterPhraseMarks("作业:ABC") == "作业:\u200B\u2060ABC"
                  && LineBreaks.AfterPhraseMarks("截止 10:30") == "截止 10:30" && LineBreaks.AfterPhraseMarks("示例：复习") == "示例：复习"
                  && LineBreaks.AfterPhraseMarks("Lab:5") == "Lab:5", "the marks are placed where no break was needed");

            foreach (var (language, cards) in new[]
                     {
                         (Localizer.Chinese, new[] { ("示例：ABC123 第一次测验", "示例："), ("作业:ABC123DE 报告", "作业:") }),
                         (Localizer.English, new[] { ("Sample: ABC123 Test 1", "Sample:") }),
                     })
            {
                var (shell, window, source) = ClashShell(language);
                try
                {
                    window.Width = window.MinWidth; // the day columns at their narrowest, 100 wide (FB-31)
                    shell.Navigate(NavPage.Today);
                    Pump();
                    var free = shell.Strip.Where(d => !d.IsToday && d.Count == 0).Select(d => d.Date).ToList();
                    Check(free.Count >= cards.Length, $"{language}: {free.Count} free day(s) on the 7 days for {cards.Length} card(s)");
                    foreach (var ((title, _), day) in cards.Zip(free))
                        Check(source.AddCalendarEntry(day, "15:00", "16:00", title) is null, $"{language}: '{title}' was not added");
                    // every other free day gets an entry too: with a free day beside them the cards are wider (design 62)
                    foreach (var day in free.Skip(cards.Length))
                        Check(source.AddCalendarEntry(day, "15:00", "16:00", "Lab") is null, $"{language}: the entry of {day:d} was not added");
                    shell.RefreshTimeViews();
                    Pump();

                    foreach (var (title, first) in cards)
                    {
                        var block = window.GetVisualDescendants().OfType<TextBlock>()
                            .FirstOrDefault(b => b.Classes.Contains("stripTitle") && b.DataContext is StripEntry e && e.Title == title);
                        Check(block is not null, $"{language}: '{title}' is not on the 7 days");
                        if (block is null) continue;
                        var lines = block.TextLayout.TextLines;
                        var text = block.Text ?? string.Empty;
                        var top = text.Substring(lines[0].FirstTextSourceIndex, lines[0].Length).Replace("\u200B", string.Empty).Replace("\u2060", string.Empty).TrimEnd();
                        Check(lines.Count is 2 or 3, $"{language}: the card was not narrow, '{title}' is {lines.Count} line(s) in {block.Bounds.Width:0}");
                        Check(top == first, $"{language}: the first line of '{title}' is '{top}'");

                        // the title kept, and the one the hover says, are the student's own words
                        var entry = (StripEntry)block.DataContext!;
                        Check(entry.Title == title && !entry.FullTip.Contains('\u200B', StringComparison.Ordinal) && !entry.FullTip.Contains('\u2060', StringComparison.Ordinal),
                            $"{language}: the hover says '{entry.FullTip}'");
                    }
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });
    }
}
