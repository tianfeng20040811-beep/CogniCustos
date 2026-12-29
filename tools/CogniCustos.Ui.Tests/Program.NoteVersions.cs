using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 47, 3-5: the history of the AI notes and of the guidance (the demo source keeps versions like the real one).</summary>
internal static partial class Program
{
    private static void NoteVersionTests()
    {
        Test("ai_notes_history_buttons_where_there_are_versions_and_the_page_lists_them", (vm, w) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var sandbox = vm.Sandbox;
            var rows = sandbox.Sections.ToDictionary(r => r.Key);
            Check(rows["brief"].HasHistory && rows["notes"].HasHistory && !rows["output"].HasHistory && !rows["proposals"].HasHistory
                  && sandbox.HasGuidanceHistory, "history buttons: brief, notes and the guidance have versions; the empty output and the proposals have none");
            var buttons = w.GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible && b.Name is "SandboxSectionHistory" or "SandboxGuidanceHistory").ToList();
            Check(buttons.Count == 3 && buttons.All(b => b.Bounds.Height >= 36 && (b.Content as string) == Localizer.Get("Sandbox.History")),
                $"three 「历史版本」 buttons are on screen (found {buttons.Count})");

            var brief = buttons.First(b => b.DataContext is SandboxSectionRow { Key: "brief" });
            brief.Focus();
            brief.Command!.Execute(null);
            Pump();
            var history = sandbox.History;
            var view = w.GetVisualDescendants().OfType<SandboxHistoryView>().Single();
            var cards = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "SandboxSectionsCard");
            Check(history.IsOpen && view.IsEffectivelyVisible && !cards.IsEffectivelyVisible, "the history does not stand in for the page's cards");
            Check(history.Title.Contains(Localizer.Get("Sandbox.Section.brief")) && history.KeptText.Contains("20"),
                $"the title names the section and the page says how many are kept: {history.Title} / {history.KeptText}");
            Check(history.Versions.Count == 2 && history.Versions[0].Current && !history.Versions[1].Current && history.Selected == history.Versions[0],
                "two versions, the one in use on top and selected");
            Check(history.Versions[0].Stamp.Contains(Localizer.Get("Sandbox.ByAi")) && history.Versions.All(r => r.Preview.Length <= SandboxVersionRow.PreviewLength + 1),
                "each row says who wrote it and shows at most 40 characters");
            var focused = TopLevel.GetTopLevel(w)!.FocusManager!.GetFocusedElement();
            Check(focused is ListBox { Name: "SandboxHistoryList" } || (focused as Visual)?.FindAncestorOfType<ListBox>()?.Name == "SandboxHistoryList",
                $"the cursor is not in the version list (it is on {focused?.GetType().Name})");

            // the version in use: nothing to use again, cannot be deleted, and the reason is written out
            Check(!history.UseCommand.CanExecute(null) && !history.DeleteCommand.CanExecute(null) && history.Selected!.HasReason
                  && history.Selected.Reason == Localizer.Get("Sandbox.History.Reason.Current"), "the version in use can be used again or deleted");

            history.Selected = history.Versions[1];
            Pump();
            var older = history.Selected!;
            Check(older.Lines.Count == 1 && older.Lines[0].Differs && older.DiffText == Localizer.Get("Sandbox.History.Differs.One")
                  && older.Lines[0].SpokenText.StartsWith(Localizer.Get("Sandbox.History.Marked"), StringComparison.Ordinal),
                "the older version's line is not marked as missing from the version in use (in words too)");
            Check(history.UseCommand.CanExecute(null) && history.DeleteCommand.CanExecute(null) && !older.HasReason, "the older AI version cannot be used or deleted");

            vm.CloseTopmost(); // Esc
            Pump();
            focused = TopLevel.GetTopLevel(w)!.FocusManager!.GetFocusedElement();
            Check(!history.IsOpen && cards.IsEffectivelyVisible, "Esc did not close the history");
            Check(focused is Button { Name: "SandboxSectionHistory", DataContext: SandboxSectionRow { Key: "brief" } },
                $"the cursor did not go back to the brief's 「历史版本」 (it is on {(focused as Control)?.Name ?? focused?.GetType().Name})");
        });

        Test("ai_notes_history_use_saves_it_again_and_the_page_shows_it", (vm, _) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var sandbox = vm.Sandbox;
            sandbox.Sections.Single(r => r.Key == "brief").HistoryCommand.Execute(null);
            Pump();
            var history = sandbox.History;
            history.Selected = history.Versions[1];
            var words = history.Selected!.Version.Text;
            history.UseCommand.Execute(null);
            Pump();
            Check(history.Versions.Count == 3 && history.Versions[0].Current && history.Versions[0].Version.Text == words
                  && history.Versions[0].Version.ByStudent && history.Versions.Count(r => r.Version.Text == words) == 2,
                "using a version did not save it again as the newest, the student's");
            Check(history.Message == Localizer.Get("Sandbox.History.Used") && history.Selected == history.Versions[0], "no word that it is in use, or the new version is not selected");
            var brief = sandbox.Sections.Single(r => r.Key == "brief");
            Check(brief.Text == words && brief.EditedByUser, "the page behind still shows the old text");

            // the guidance too, and the version that now reads the same cannot be used again
            history.Close();
            sandbox.EditGuidanceCommand.Execute(null);
            sandbox.GuidanceDraft = "Short answers.";
            sandbox.SaveGuidanceCommand.Execute(null);
            Pump();
            sandbox.GuidanceHistoryCommand.Execute(null);
            Pump();
            Check(history.Versions.Count == 2 && history.Title.Contains(Localizer.Get("Sandbox.Guidance")), "the guidance has no history");
            history.Selected = history.Versions[1];
            history.UseCommand.Execute(null);
            Pump();
            Check(sandbox.Guidance == Localizer.Get("Demo.Sandbox.Guidance") && history.Versions.Count == 3, "the guidance was not put back");
            history.Selected = history.Versions[2];
            Check(!history.UseCommand.CanExecute(null) && history.Selected!.Reason == Localizer.Get("Sandbox.History.Reason.Same"),
                "a version that reads the same as the one in use can be used again");
        });

        Test("ai_notes_history_delete_takes_two_presses_and_keeps_the_two_it_must", (vm, w) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var sandbox = vm.Sandbox;
            sandbox.Sections.Single(r => r.Key == "brief").HistoryCommand.Execute(null);
            Pump();
            var history = sandbox.History;
            history.Selected = history.Versions[1];
            var id = history.Selected!.Id;
            history.DeleteCommand.Execute(null);
            Pump();
            var delete = w.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SandboxHistoryDelete");
            Check(history.DeleteArmed && history.Versions.Count == 2 && history.DeleteWarn == Localizer.Get("Sandbox.History.Delete.Warn")
                  && delete.Classes.Contains("danger") && (delete.Content as string) == Localizer.Get("Sandbox.History.Delete.Armed"),
                "the first press deleted, or did not say what goes");
            history.CancelDeleteCommand.Execute(null);
            Check(!history.DeleteArmed && history.Versions.Count == 2, "cancel did not disarm");
            history.DeleteCommand.Execute(null);
            history.DeleteCommand.Execute(null);
            Pump();
            Check(history.Versions.Count == 1 && history.Versions.All(r => r.Id != id) && history.Message == Localizer.Get("Sandbox.History.Deleted")
                  && history.OnlyOne && history.Selected == history.Versions[0], "the second press did not delete it, or the page did not say so");

            // R4: the student's last own save cannot go either, and the page says why
            var mine = new SandboxVersionRow(new SandboxVersionInfo(7, "my words", DateTime.Now, true, false, true), "newer AI words");
            Check(!mine.CanDelete && mine.CanRestore && mine.Reason == Localizer.Get("Sandbox.History.Reason.LastOwn"),
                "the student's last own save can be deleted");

            // leaving the page closes the history; coming back shows the sections
            vm.Navigate(NavPage.Today);
            Pump();
            vm.Navigate(NavPage.Sandbox);
            Pump();
            Check(!history.IsOpen, "the history was still open after leaving the page");
        });

        Test("ai_notes_history_double_click_deletes_nothing_and_uses_once", (vm, w) =>
        {
            // 53 #11: the first press turns 「删掉这一版」 red; the second press of the same double click must not delete (SecondPress)
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var history = vm.Sandbox.History;
            vm.Sandbox.Sections.Single(r => r.Key == "brief").HistoryCommand.Execute(null);
            Pump();
            history.Selected = history.Versions[1];
            Settle(w);
            var count = history.Versions.Count;
            void Twice(string name)
            {
                var at = CenterIn(Find<Button>(w, name), w);
                w.MouseDown(at, MouseButton.Left);
                w.MouseUp(at, MouseButton.Left);
                Settle(w);
                w.MouseDown(at, MouseButton.Left);
                w.MouseUp(at, MouseButton.Left);
                Pump();
            }

            Twice("SandboxHistoryDelete");
            Check(history.DeleteArmed && history.Versions.Count == count,
                $"a double click on delete: armed {history.DeleteArmed}, versions {count} -> {history.Versions.Count}");
            history.CancelDeleteCommand.Execute(null);
            Settle(w);

            // 「用这一版」 in one double click saves it once: at the second press it is the version in use already
            Twice("SandboxHistoryUse");
            Check(history.Versions.Count == count + 1 && history.Message == Localizer.Get("Sandbox.History.Used"),
                $"a double click on use: versions {count} -> {history.Versions.Count}, message '{history.Message}'");
            history.Close();
            Pump();
        });

        Test("ai_notes_history_fits_in_both_languages_and_follows_a_language_switch", (vm, w) =>
        {
            foreach (var (language, assistant) in new[] { (Localizer.Chinese, false), (Localizer.English, false), (Localizer.Chinese, true), (Localizer.English, true) })
            {
                vm.SetLanguageCommand.Execute(language);
                vm.AssistantOpen = assistant; // 53 #22: the narrowest page is with the assistant panel open
                vm.Navigate(NavPage.Sandbox);
                Pump();
                vm.Sandbox.Sections.Single(r => r.Key == "brief").HistoryCommand.Execute(null);
                Pump();
                var history = vm.Sandbox.History;
                history.Selected = history.Versions[1];
                Pump();
                // the page ends above the ask pill when the assistant is closed, and left of the assistant panel when it is open
                var pill = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AskPill");
                var panel = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AssistantPanel");
                var page = w.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "SandboxHistory");
                var pageBottom = page.TranslatePoint(new Point(0, page.Bounds.Height), w)!.Value.Y;
                var bottom = Math.Min(pageBottom, pill.IsEffectivelyVisible ? pill.TranslatePoint(new Point(0, 0), w)!.Value.Y : w.Bounds.Height);
                var right = panel.IsEffectivelyVisible ? panel.TranslatePoint(new Point(0, 0), w)!.Value.X : w.Bounds.Width;
                foreach (var name in new[] { "SandboxHistoryBack", "SandboxHistoryUse", "SandboxHistoryDelete" })
                {
                    var button = w.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
                    var at = button.TranslatePoint(new Point(0, 0), w)!.Value;
                    var text = button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
                    Check(button.IsEffectivelyVisible && at.X >= 0 && at.X + button.Bounds.Width <= right && at.Y + button.Bounds.Height <= bottom
                          && button.Bounds.Height >= 36 && (text is null || text.DesiredSize.Width <= button.Bounds.Width),
                        $"{language}, assistant {assistant}: {name} is cut off, off screen or under the ask pill "
                        + $"(x {at.X:0} to {at.X + button.Bounds.Width:0} of {right:0}, bottom {at.Y + button.Bounds.Height:0} of {bottom:0}, "
                        + $"height {button.Bounds.Height:0}, words {text?.DesiredSize.Width ?? 0:0} in {button.Bounds.Width:0})");
                }

                var list = w.GetVisualDescendants().OfType<ListBox>().Single(b => b.Name == "SandboxHistoryList");
                var listCard = w.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SandboxHistoryListCard");
                Check(list.IsEffectivelyVisible && listCard.TranslatePoint(new Point(0, listCard.Bounds.Height), w)!.Value.Y <= bottom,
                    $"{language}, assistant {assistant}: the version list runs under the ask pill");

                // a language switch with the page open: the program's words change, the selection and the notes do not
                var other = language == Localizer.Chinese ? Localizer.English : Localizer.Chinese;
                var id = history.Selected!.Id;
                vm.SetLanguageCommand.Execute(other);
                Pump();
                Check(history.IsOpen && history.Selected?.Id == id
                      && history.Title == string.Format(Localizer.Get("Sandbox.History.Title"), Localizer.Get("Sandbox.Section.brief"))
                      && history.Selected.DiffText == Localizer.Get("Sandbox.History.Differs.One"),
                    $"{language} → {other}: the history lost its place or kept the old language (open {history.IsOpen}, {history.Selected?.Id} for {id}, '{history.Title}', '{history.Selected?.DiffText}')");
                history.Close();
                Pump();
            }
        });
    }
}
