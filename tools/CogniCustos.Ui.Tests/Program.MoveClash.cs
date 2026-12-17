using Avalonia.Controls;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// C19 step 6b, design 31 R8b: a portal card that moves an entry carries what the new time overlaps on its first row (the data
/// source works it out; --check covers that); To confirm shows it under the card's time like any card's overlap, in both languages.
/// </summary>
internal static partial class Program
{
    private static void MoveClashTests()
    {
        Test("clash_portal_move_card_says_what_its_new_time_overlaps_under_its_time_in_both_languages", (_, _) =>
        {
            var lab = new ClashInfo("XYZ110 Lab", "16:30–18:00", false);
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    Localizer.SetLanguage(language);
                    var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
                    var moved = PortalCard("pc-moved", PortalCardKind.TimeChanged, "Lab Report 3", "DEF204", due: InDays(7), dueTime: "17:00",
                        endTime: "18:00", oldDue: InDays(5));
                    moved.Clashes = [lab];
                    source.PortalRows.Add(moved);
                    source.PortalRows.Add(PortalCard("pc-new", PortalCardKind.NewDeadline, "Essay 1", due: InDays(4), dueTime: "23:59"));
                    var (shell, window) = PortalShell(source);
                    try
                    {
                        shell.SetLanguageCommand.Execute(language);
                        shell.Navigate(NavPage.Inbox);
                        Pump();
                        List<string> Lines(string reference) => Shown<ItemsControl>(window, "CardCautions")
                            .Where(c => c.DataContext is InboxEntry e && e.Head.Ref == reference)
                            .SelectMany(c => (c.ItemsSource as IEnumerable<string>) ?? []).ToList();
                        var said = Lines("pc-moved");
                        Check(said.Count > 0 && said.Distinct().SequenceEqual(ClashText.Lines([lab])),
                            $"{language}: the moved card says '{string.Join(" | ", said)}'");
                        Check(Lines("pc-new").Count == 0, $"{language}: the new card says '{string.Join(" | ", Lines("pc-new"))}'");
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });
    }
}
