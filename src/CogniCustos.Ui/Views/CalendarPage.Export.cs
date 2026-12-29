using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 49, 6.4: 更多 › 导出到手机日历（.ics）. The menu item opens a panel under 更多 (the days, the class links); 导出… asks
/// where to save. In the panel Enter is 导出… (Space still picks a choice) and Esc closes it; either way the focus goes back to
/// 更多 (53 #25).
/// </summary>
public sealed partial class CalendarPage
{
    private Flyout? _exportPanel;

    /// <summary>Design 48, 4-2: 更多 › 从课表图片加每周的课.</summary>
    private void OnTimetableMenuClicked(object? sender, RoutedEventArgs e) => _ = TimetablePanel.PickAsync(TopLevel.GetTopLevel(this), DataContext as ViewModels.ShellViewModel);

    /// <summary>The menu item, and 再试一次 under a failed export.</summary>
    private void OnExportMenuClicked(object? sender, RoutedEventArgs e) => OpenExport();

    /// <summary>Reads the counts, then opens the panel once the menu has closed.</summary>
    internal void OpenExport()
    {
        if (_calendar is null || this.FindControl<Button>("CalendarMore") is not { } more) return;
        if (_exportPanel is null && FlyoutBase.GetAttachedFlyout(more) is Flyout panel)
        {
            _exportPanel = panel;
            panel.Opened += (_, _) => Dispatcher.UIThread.Post(FocusChoice);
            panel.Closed += (_, _) => more.Focus(NavigationMethod.Tab);
            if (panel.Content is Control content) content.AddHandler(KeyDownEvent, OnExportPanelKey, RoutingStrategies.Tunnel);
        }
        _calendar.Export.Prepare();
        Dispatcher.UIThread.Post(() => _exportPanel?.ShowAt(more));
    }

    /// <summary>The panel opens on the chosen days, so the keyboard starts there; 取消 when nothing can be chosen.</summary>
    private void FocusChoice()
    {
        var choices = new[] { "CalendarExport30", "CalendarExport90", "CalendarExportAll" }
            .Select(name => this.FindControl<RadioButton>(name));
        var target = (Control?)choices.FirstOrDefault(r => r is { IsChecked: true, IsEffectivelyVisible: true })
            ?? this.FindControl<Button>("CalendarExportCancel");
        target?.Focus(NavigationMethod.Tab);
    }

    private void OnExportPanelKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _exportPanel?.Hide();
        }
        else if (e.Key == Key.Enter && e.Source is not Button { Name: "CalendarExportCancel" })
        {
            e.Handled = true;
            if (_calendar?.Export.CanExport == true) Export();
        }
    }

    private void OnExportCancelClicked(object? sender, RoutedEventArgs e) => _exportPanel?.Hide();

    private void OnExportClicked(object? sender, RoutedEventArgs e) => Export();

    /// <summary>
    /// 导出…: the file is made now; when there is nothing in it the panel stays open and says so. Otherwise the panel closes and the
    /// save box opens on Downloads with R1's name; closing it without a place writes nothing.
    /// </summary>
    private async void Export()
    {
        if (_calendar is not { } calendar) return;
        var export = calendar.Export.Begin();
        if (export is null)
        {
            if (calendar.Export.HasNote) _exportPanel?.Hide();
            return;
        }
        _exportPanel?.Hide();
        try
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage)
            {
                calendar.Export.SaveFailed();
                return;
            }
            var downloads = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads);
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = export.FileName,
                SuggestedStartLocation = downloads,
                DefaultExtension = "ics",
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType(Localizer.Get("Calendar.Export.FileType")) { Patterns = ["*.ics"] }],
            });
            if (file is null) calendar.Export.Cancelled();
            else if (file.TryGetLocalPath() is { } path) calendar.Export.SaveTo(path, export);
            else calendar.Export.SaveFailed();
        }
        catch (Exception)
        {
            calendar.Export.SaveFailed();
        }
    }
}
