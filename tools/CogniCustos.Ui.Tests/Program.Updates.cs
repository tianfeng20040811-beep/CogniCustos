using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>检查更新 on the settings page (line Q, 12-23).</summary>
internal static partial class Program
{
    private static void UpdateTests()
    {
        Test("updates_nothing_is_downloaded_before_the_student_asks_and_it_can_be_stopped", (_, _) =>
        {
            var source = new RecordingSource { NextCheck = new UpdateOutcome(UpdateStep.Newer, "9.9.9", 127) };
            var shell = new ShellViewModel(source);
            Pump();
            var storage = shell.Settings.Storage;
            storage.SetCurrent(@"C:\data", "1.0.23");
            Check(!storage.CanDownload && !storage.HasUpdateLine && !storage.HasNewProgram, "something is said before a check");

            source.CheckGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            storage.CheckUpdateCommand.Execute(null);
            storage.CheckUpdateCommand.Execute(null); // pressed twice
            Pump();
            Check(storage.IsChecking && storage.UpdateLine == Localizer.Get("Settings.Storage.Checking") && !storage.CheckUpdateCommand.CanExecute(null), "the check does not show it runs");
            source.CheckGate.SetResult();
            PumpUntil(() => !storage.IsChecking, "the check to end");
            Check(source.Checks == 1, $"{source.Checks} checks for two presses");
            Check(source.UpdateDownloads == 0 && storage.CanDownload && storage.DownloadUpdateLabel.Contains("127") && storage.UpdateLine.Contains("9.9.9"),
                $"after the check: downloads {source.UpdateDownloads}, '{storage.DownloadUpdateLabel}', '{storage.UpdateLine}'");

            // it runs, says how far it is, asks before the window closes, and stops when asked
            storage.DownloadUpdateCommand.Execute(null);
            PumpUntil(() => source.Report is not null, "the download to start");
            storage.DownloadUpdateCommand.Execute(null);
            source.Report!.Report(0.5);
            PumpUntil(() => storage.DownloadPercent == 50, "the progress");
            Check(storage.IsDownloading && !storage.CanDownload && storage.UpdateLine.Contains("50%") && storage.UpdateLine.Contains("63") && storage.UpdateLine.Contains("127 MB"), storage.UpdateLine);
            Check(shell.UnfinishedWork().SequenceEqual([Localizer.Get("Quit.Item.Update")]), string.Join("|", shell.UnfinishedWork()));
            source.Report!.Report(1);
            PumpUntil(() => storage.DownloadPercent == 100, "the end of the download");
            Check(storage.UpdateLine == Localizer.Get("Settings.Update.Unpacking"), storage.UpdateLine);
            storage.StopDownloadCommand.Execute(null);
            PumpUntil(() => !storage.IsDownloading, "the download to stop");
            Check(source.UpdateDownloads == 1 && storage.UpdateLine == Localizer.Get("Settings.Update.Cancelled") && storage.CanDownload && storage.DownloadUpdateLabel.Contains("127"),
                $"after the stop: {source.UpdateDownloads}, '{storage.UpdateLine}', can download {storage.CanDownload}");
            Check(shell.UnfinishedWork().Count == 0, "closing still asks after the download stopped");

            // it works the second time, and the button opens the folder at the new program
            source.NextUpdateDownload = new UpdateOutcome(UpdateStep.Ready, "9.9.9", 127, @"D:\made-up\updates\ver9.9.9\CogniCustos\CogniCustos.exe");
            storage.DownloadUpdateCommand.Execute(null);
            PumpUntil(() => storage.HasNewProgram, "the new program");
            Check(!storage.CanDownload && storage.UpdateLine.Contains("CogniCustos.exe") && !storage.UpdateLine.Contains(@"D:\"), storage.UpdateLine);
            storage.OpenUpdatesCommand.Execute(null);
            Check(source.Opened == @"D:\made-up\updates\ver9.9.9\CogniCustos\CogniCustos.exe", $"opened '{source.Opened}'");
        });

        Test("updates_every_ending_has_its_sentence_in_both_languages_and_follows_the_language", (_, _) =>
        {
            foreach (var step in Enum.GetValues<UpdateStep>())
                foreach (var latest in new[] { "", "9.9.9" })
                {
                    Localizer.SetLanguage(Localizer.Chinese);
                    var storage = new StorageViewModel();
                    storage.SetCurrent(@"C:\data", "1.0.23");
                    storage.BeginCheck();
                    storage.EndCheck(new UpdateOutcome(step, latest, 127, null, 454, 12));
                    var zh = storage.UpdateLine;
                    Localizer.SetLanguage(Localizer.English);
                    storage.RefreshText();
                    var en = storage.UpdateLine;
                    Localizer.SetLanguage(Localizer.Chinese);
                    Check(zh.Length > 5 && en.Length > 5 && zh != en && !(zh + en).Contains('!') && !(zh + en).Contains("{") && !en.Any(c => c > 0x2E80), $"{step} '{latest}': '{zh}' / '{en}'");
                    Check(step != UpdateStep.NoSpace || (zh.Contains("454") && en.Contains("12")), $"{step}: '{zh}'");
                    Check(storage.CanDownload == (latest.Length > 0 && step is not (UpdateStep.UpToDate or UpdateStep.Ready or UpdateStep.NoPackage)), $"{step} '{latest}': download offered {storage.CanDownload}");
                }
        });

        Test("updates_the_page_shows_one_button_to_press_next", (vm, w) =>
        {
            vm.OpenSettingsSection("Section.Storage");
            Pump();
            Button Button(string name) => w.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
            var storage = vm.Settings.Storage;
            Check(Button("CheckUpdate").IsEffectivelyVisible && !Button("DownloadUpdate").IsVisible && !Button("StopDownload").IsVisible && !Button("OpenUpdates").IsVisible, "buttons before a check");
            storage.BeginCheck();
            storage.EndCheck(new UpdateOutcome(UpdateStep.Newer, "9.9.9", 127));
            Pump();
            Check(Button("DownloadUpdate").IsVisible && !Button("StopDownload").IsVisible, "no download button after a newer version was found");
            storage.BeginDownload();
            Pump();
            Check(!Button("DownloadUpdate").IsVisible && Button("StopDownload").IsVisible && w.GetVisualDescendants().OfType<ProgressBar>().First(p => p.Name == "UpdateProgress").IsVisible, "no way to stop, or no bar, while it downloads");
            storage.EndDownload(new UpdateOutcome(UpdateStep.Ready, "9.9.9", 127, @"D:\x\CogniCustos.exe"));
            Pump();
            Check(Button("OpenUpdates").IsVisible && !Button("DownloadUpdate").IsVisible && !Button("StopDownload").IsVisible, "no button to the new version's folder");
        });

        Test("updates_a_clear_says_first_that_the_copy_from_before_an_upgrade_goes_too", (_, _) =>
        {
            foreach (var kept in new[] { false, true })
            {
                var shell = new ShellViewModel(new RecordingSource { HasUpgradeBackup = kept, ReadText = new ReadTextInfo(3, 1) { Copies = kept ? 1 : 0 } });
                Pump();
                shell.Settings.Privacy.ReadTextClearCommand.Execute(null);
                Pump();
                Check(shell.Dialog.Kind == DialogKind.ReadTextClear && shell.Dialog.Body.Contains(Localizer.Get("Privacy.ClearRead.Copy")) == kept, $"kept {kept}: {shell.Dialog.Body}");
                shell.Dialog.Buttons.Single(b => b.Text == Localizer.Get("Dialog.Cancel")).Command.Execute(null);
                Pump();
                shell.PortalBin.ClearCommand.Execute(null);
                Pump();
                Check(shell.Dialog.Kind == DialogKind.PortalClear && shell.Dialog.Body.Contains(Localizer.Get("Privacy.Clear.Backup").Trim()) == kept, $"kept {kept}: {shell.Dialog.Body}");
            }
        });
    }
}

internal sealed partial class RecordingSource
{
    public bool HasUpgradeBackup { get; set; }
    public ReadTextInfo ReadText { get; set; } = new(0, 0);
    public ReadTextInfo ReadTextStored() => ReadText;
    public UpdateOutcome NextCheck { get; set; } = new(UpdateStep.UpToDate);
    public UpdateOutcome? NextUpdateDownload { get; set; }
    public TaskCompletionSource? CheckGate { get; set; }
    public int Checks { get; private set; }
    public int UpdateDownloads { get; private set; }
    public IProgress<double>? Report { get; private set; }
    public string? Opened { get; private set; }

    public async Task<UpdateOutcome> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        Checks++;
        if (CheckGate is { } gate) await gate.Task.WaitAsync(ct);
        return NextCheck;
    }

    /// <summary>Runs until it is stopped, unless a test gave it an end.</summary>
    public async Task<UpdateOutcome> DownloadUpdateAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
        UpdateDownloads++;
        Report = progress;
        if (NextUpdateDownload is { } end) return end;
        try { await Task.Delay(Timeout.Infinite, ct); }
        catch (OperationCanceledException) { /* stopped */ }
        return new UpdateOutcome(UpdateStep.Cancelled);
    }

}
