using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 49, 6.4: 日历 › 更多 › 导出到手机日历（.ics）, checked against 53's rows: two presses to get there (#1), one filled
/// button (#3), nothing to export says what to do (#4), a second press while the save box is open does nothing (#11), the result
/// says where it went and opens it (#12), a failure says nothing changed and offers 再试一次 (#16, #19, #20), the keyboard (#25),
/// the icon button's names (#26) and a language switch with the line showing (#27).
/// </summary>
internal static partial class Program
{
    private static void CalendarExportTests()
    {
        Test("calendar_export_opens_from_more_with_ninety_days_and_counts_and_one_filled_button", (_, _) =>
        {
            var source = new RecordingSource { ExportCounts = [2, 5, 9] };
            WithCalendar(source, (shell, w) =>
            {
                var more = Find<Button>(w, "CalendarMore");
                Check(ToolTip.GetTip(more) as string == Localizer.Get("Calendar.More")
                      && Avalonia.Automation.AutomationProperties.GetName(more) == Localizer.Get("Calendar.More"), "更多 has no tip or no name");
                var menu = (MenuFlyout)more.Flyout!;
                menu.ShowAt(more);
                Pump();
                var item = menu.Items.OfType<MenuItem>().First();
                Check(item.Name == "CalendarExportMenu" && item.Header as string == "Export for phone calendar (.ics)", $"the menu holds '{item.Header}'");
                menu.Hide();
                Pump();

                var panel = OpenExportPanel(w);
                var export = shell.Calendar.Export;
                Check(export.Days90 && !export.Days30 && !export.DaysAll && !export.WithLinks, "the panel does not start on 90 days without links");
                Check(export.Days30Text == "Next 30 days (2)" && export.Days90Text == "Next 90 days (5)" && export.DaysAllText == "Everything ahead (9)",
                    $"counts: {export.Days30Text} / {export.Days90Text} / {export.DaysAllText}");
                Check(source.ExportCalls.All(c => c.CountOnly), "opening the panel made a file");
                var filled = panel.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("filled") && b.IsEffectivelyVisible).ToList();
                Check(filled.Count == 1 && filled[0].Name == "CalendarExportGo" && filled[0].IsEffectivelyEnabled, $"{filled.Count} filled buttons");
                Check(TopLevel.GetTopLevel(panel)?.FocusManager?.GetFocusedElement() is RadioButton { Name: "CalendarExport90" },
                    "the keyboard does not start on the chosen days");
            });
        });

        Test("calendar_export_panel_closes_on_esc_and_gives_the_focus_back_to_more", (_, _) =>
        {
            var source = new RecordingSource { ExportCounts = [2, 5, 9] };
            WithCalendar(source, (shell, w) =>
            {
                var panel = OpenExportPanel(w);
                var radio = panel.GetVisualDescendants().OfType<RadioButton>().Single(r => r.Name == "CalendarExport90");
                radio.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = radio });
                Pump();
                Pump();
                var more = Find<Button>(w, "CalendarMore");
                Check(!ExportPanelOpen(w), "Esc did not close the panel");
                Check(w.FocusManager?.GetFocusedElement() == more, $"the focus went to {w.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}");
                Check(!shell.Calendar.Export.HasNote, "closing the panel said something");

                // Enter on a choice is 导出… (Space still picks a choice): the file is made and the panel closes for the save box
                panel = OpenExportPanel(w);
                radio = panel.GetVisualDescendants().OfType<RadioButton>().Single(r => r.Name == "CalendarExport30");
                radio.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = radio });
                Pump();
                Pump();
                Check(source.ExportCalls.Last() == (90, false, false) && !ExportPanelOpen(w), "Enter did not export the chosen 90 days");
            });
        });

        Test("calendar_export_with_nothing_ahead_says_how_to_add_and_with_a_read_failure_says_nothing_changed", (_, _) =>
        {
            var source = new RecordingSource { ExportCounts = [0, 0, 0] };
            WithCalendar(source, (shell, w) =>
            {
                var panel = OpenExportPanel(w);
                var export = shell.Calendar.Export;
                Check(!export.CanExport && export.StateText == Localizer.Get("Calendar.Export.NoneAhead"), $"nothing ahead: '{export.StateText}'");
                source.ExportCounts = [0, 3, 3];
                export.Prepare();
                export.Days30 = true;
                Check(!export.CanExport && export.StateText == Localizer.Get("Calendar.Export.None"), $"nothing in 30 days: '{export.StateText}'");
                export.Days90 = true;
                Check(export.CanExport && !export.HasStateText, "90 days with three entries cannot be exported");
                Check(panel.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CalendarExportGo").IsEffectivelyEnabled, "导出… stayed off");

                source.ExportCounts = null;
                export.Prepare();
                Check(!export.ShowsChoices && !export.CanExport && export.StateText == Localizer.Get("Calendar.Export.ReadFailed"),
                    $"a failed read: choices {export.ShowsChoices}, '{export.StateText}'");
            });
        });

        Test("calendar_export_saves_whole_says_where_and_what_it_does_not_do_and_a_second_press_waits", (_, _) =>
        {
            var source = new RecordingSource { ExportCounts = [2, 5, 9] };
            var folder = Path.Combine(AppContext.BaseDirectory, "cc-ics-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                WithCalendar(source, (shell, w) =>
                {
                    var export = shell.Calendar.Export;
                    OpenExportPanel(w);
                    export.WithLinks = true;
                    var file = export.Begin();
                    Check(file is not null && source.ExportCalls.Last() == (90, true, false), "导出… did not ask for 90 days with links");
                    Check(export.Begin() is null && !export.CanExport, "a second press while the save box is open made another file");
                    var path = Path.Combine(folder, file!.FileName);
                    Check(export.SaveTo(path, file) && File.ReadAllText(path) == file.Text && !File.Exists(path + ".part"), "the file is not whole");
                    Pump();
                    Check(export.Note == $"Exported 5 entries as \"{file.FileName}\". Copy the file to your phone and open it there." && export.ShowsSnapshot,
                        $"the line says '{export.Note}'");
                    Check(Shown<TextBlock>(w, "CalendarExportNoteText").Count == 1 && Shown<Button>(w, "CalendarExportShowInFolder").Count == 1
                          && Shown<Button>(w, "CalendarExportRetry").Count == 0, "the line, or its button, is not on the page");
                    Shown<Button>(w, "CalendarExportShowInFolder")[0].Command!.Execute(null);
                    Check(source.ExportFolders.LastOrDefault() == (folder, path), "在文件夹里看 did not open the folder on the file");

                    shell.ApplyLanguage(Localizer.Chinese);
                    Pump();
                    Check(export.Note == $"已导出 5 条，存成「{file.FileName}」。把这个文件传到手机上打开就行。", $"after switching: '{export.Note}'");
                    shell.ApplyLanguage(Localizer.English);
                    Pump();

                    var nowhere = Path.Combine(folder, "gone", "x.ics");
                    var again = export.Begin();
                    Check(again is not null && !export.SaveTo(nowhere, again) && export.NoteIsError && !File.Exists(nowhere + ".part"), "a failed save");
                    Pump();
                    Check(export.Note == Localizer.Get("Calendar.Export.SaveFailed") && Shown<Button>(w, "CalendarExportRetry").Count == 1
                          && Shown<Button>(w, "CalendarExportShowInFolder").Count == 0, $"a failed save says '{export.Note}'");
                    export.CloseNoteCommand.Execute(null);
                    Pump();
                    Check(Shown<TextBlock>(w, "CalendarExportNoteText").Count == 0, "the line did not close");
                });
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (IOException) { }
            }
        });
    }

    /// <summary>A window on the calendar page with <paramref name="source"/>, closed afterwards.</summary>
    private static void WithCalendar(RecordingSource source, Action<ShellViewModel, ShellWindow> body)
    {
        var shell = new ShellViewModel(source, () => DateTime.Today.AddHours(9));
        var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
        window.Show();
        Pump();
        try
        {
            shell.Navigate(NavPage.Calendar);
            Pump();
            body(shell, window);
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    /// <summary>Presses the menu item as a click would, and waits for the panel.</summary>
    private static Control OpenExportPanel(ShellWindow w)
    {
        var more = Find<Button>(w, "CalendarMore");
        var item = ((MenuFlyout)more.Flyout!).Items.OfType<MenuItem>().Single(i => i.Name == "CalendarExportMenu");
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Pump();
        Pump();
        Pump();
        Check(ExportPanelOpen(w), "the panel did not open");
        return (Control)((Flyout)FlyoutBase.GetAttachedFlyout(more)!).Content!;
    }

    private static bool ExportPanelOpen(ShellWindow w) =>
        FlyoutBase.GetAttachedFlyout(Find<Button>(w, "CalendarMore")) is { IsOpen: true };
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 49, 6.4: what an export of 30 days, 90 days and every day ahead holds; null makes the read throw.</summary>
    public int[]? ExportCounts { get; set; } = [0, 0, 0];

    public List<(int? Days, bool Links, bool CountOnly)> ExportCalls { get; } = [];

    public List<(string Folder, string? File)> ExportFolders { get; } = [];

    public CalendarExport? ExportCalendar(DateOnly today, int? days, bool withLinks, bool countOnly = false)
    {
        ExportCalls.Add((days, withLinks, countOnly));
        if (ExportCounts is not { } counts) throw new IOException("disk busy");
        var count = days switch { 30 => counts[0], 90 => counts[1], _ => counts[2] };
        return new CalendarExport(countOnly ? string.Empty : $"BEGIN:VCALENDAR\r\nX-COUNT:{count}\r\nEND:VCALENDAR\r\n", count, 0, $"cognicustos-{today:yyyy-MM-dd}.ics");
    }

    public void OpenFolder(string folder, string? selectFile)
    {
        ExportFolders.Add((folder, selectFile));
        Opened = selectFile ?? folder;
    }
}
