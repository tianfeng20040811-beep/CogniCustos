using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 48, 4-10 R3: a calendar entry's place, under its title and in the form's own box. Made-up entries only.</summary>
internal static partial class Program
{
    private static void PlaceTests()
    {
        Test("place_calendar_form_saves_shows_edits_and_clears_the_place_in_both_languages", (_, _) =>
        {
            var (shell, window, source) = LinkShell(DateTime.Today.AddHours(8));
            try
            {
                var day = DateTime.Today.AddDays(2);
                shell.Navigate(NavPage.Calendar);
                shell.Calendar.OpenForAdd(day);
                Pump();
                Check(window.GetVisualDescendants().OfType<TextBox>().Any(b => b.Name == "EntryPlaceBox" && b.IsEffectivelyVisible), "no place box in the form");
                Stage4Shot(window, "calendar-form-" + Localizer.Current);

                shell.Calendar.FormTitle = "ABC123 Lecture";
                shell.Calendar.FormStart = "10:00";
                shell.Calendar.FormEnd = "12:00";
                shell.Calendar.FormPlace = "  DK B  ";
                shell.Calendar.SaveCommand.Execute(null);
                Pump();
                Check(shell.Calendar.FormPlace.Length == 0, "the form kept the place after saving");
                shell.Calendar.OpenForAdd(day);
                shell.Calendar.FormTitle = "Group meeting";
                shell.Calendar.FormStart = "14:00";
                shell.Calendar.FormEnd = "15:00";
                shell.Calendar.SaveCommand.Execute(null);
                Pump();

                var stored = source.CalendarEntries(day, day);
                Check(stored.Single(e => e.Title == "ABC123 Lecture").Place == "DK B", "the place was not stored on its own, trimmed");
                Check(stored.Single(e => e.Title == "Group meeting").Place is null, "an empty box stored a place");

                IReadOnlyList<TextBlock> PlaceLines() => window.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.Name == "EntryPlace" && t.IsEffectivelyVisible).ToList();
                foreach (var (lang, line) in new[] { (Localizer.Chinese, "地点：DK B"), (Localizer.English, "Place: DK B") })
                {
                    Localizer.SetLanguage(lang);
                    Pump();
                    var row = LinkRow(shell, "ABC123 Lecture");
                    Check(row.HasPlace && row.PlaceText == line, $"{lang}: the row says '{row.PlaceText}'");
                    Check(!LinkRow(shell, "Group meeting").HasPlace, $"{lang}: an entry with no place has a place line");
                    var lines = PlaceLines();
                    Check(lines.Count == 1 && lines[0].Text == line, $"{lang}: {lines.Count} place lines on screen, '{lines.FirstOrDefault()?.Text}'");
                }
                Localizer.SetLanguage(Localizer.Chinese);
                Pump();

                LinkRow(shell, "ABC123 Lecture").EditCommand.Execute(null);
                Check(shell.Calendar.FormPlace == "DK B", $"the edit form shows '{shell.Calendar.FormPlace}'");
                shell.Calendar.FormPlace = "DK C";
                shell.Calendar.SaveCommand.Execute(null);
                Pump();
                Check(LinkRow(shell, "ABC123 Lecture").PlaceText == "地点：DK C", "the changed place is not shown");

                LinkRow(shell, "ABC123 Lecture").EditCommand.Execute(null);
                shell.Calendar.FormPlace = " ";
                shell.Calendar.SaveCommand.Execute(null);
                Pump();
                Check(!LinkRow(shell, "ABC123 Lecture").HasPlace && PlaceLines().Count == 0, "clearing the box did not remove the place");
                Check(source.CalendarEntries(day, day).Single(e => e.Title == "ABC123 Lecture").Place is null, "the cleared place is still stored");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
                window.Close();
            }
        });
    }
}
