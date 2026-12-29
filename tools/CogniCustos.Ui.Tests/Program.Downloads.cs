using System.Reflection;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 60, section 7 items 6 and 7 (line B): the text reader's download can be cancelled; one download runs at a time.</summary>
internal static partial class Program
{
    private static void DownloadUiTests()
    {
        // 7.6: while the text reader downloads, a cancel button with the other models' words stops it and says so (real presses)
        Test("ocr_download_can_be_cancelled_with_the_other_models_words", (_, _) =>
        {
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                var source = new RecordingSource { OcrAvailable = true, HoldDownloads = true };
                var shell = new ShellViewModel(source);
                var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                window.Show();
                try
                {
                    shell.OpenSettingsSection("Section.Model");
                    Pump();
                    var model = shell.Settings.Model;
                    var buttons = window.GetVisualDescendants().OfType<Button>().ToList();
                    var install = buttons.Single(b => b.Name == "OcrModelInstall");
                    var cancel = buttons.Single(b => b.Name == "OcrModelCancel");
                    Check(install.IsEffectivelyVisible && install.IsEnabled && !cancel.IsVisible, $"{language}: before the download only the download button is there");

                    install.BringIntoView();
                    Pump();
                    ClickAt(window, install);
                    PumpUntil(() => model.OcrInstalling && source.OcrInstallCalls == 1);
                    Check(model.OcrInstalling && cancel.IsEffectivelyVisible, $"{language}: the cancel button must show while the reader downloads");
                    Check(Equals(cancel.Content, Localizer.Get("Settings.Roles.Install.Cancel")),
                        $"{language}: the cancel button must use the other models' words: {cancel.Content}");

                    cancel.BringIntoView();
                    Pump();
                    ClickAt(window, cancel);
                    PumpUntil(() => !model.OcrInstalling);
                    Check(source.OcrCancelSeen, $"{language}: the cancel did not reach the download");
                    Check(model.OcrProgressText == Localizer.Get("Settings.Roles.Install.Cancelled"),
                        $"{language}: a cancelled download must say so with the other models' words: {model.OcrProgressText}");
                    Check(!cancel.IsVisible && install.IsEnabled, $"{language}: after the cancel the download can be started again");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        // the local model (up to 4.7 GB) can be cancelled too, once at a time, and what went wrong stays under the row
        Test("a_local_model_download_can_be_cancelled_and_says_what_went_wrong", (_, _) =>
        {
            foreach (var language in new[] { "zh", "en" })
            {
                Localizer.SetLanguage(language);
                var source = new RecordingSource { HoldDownloads = true };
                var shell = new ShellViewModel(source);
                var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                window.Show();
                try
                {
                    shell.OpenSettingsSection("Section.Model");
                    Pump();
                    var model = shell.Settings.Model;
                    var cancel = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ModelListInstallCancel");
                    Task Install() => (Task)typeof(ShellViewModel).GetMethod("InstallChosenModelAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(shell, ["qwen2.5-3b"])!;
                    Check(!cancel.IsVisible, $"{language}: nothing is downloading yet");
                    var first = Install();
                    var second = Install();
                    PumpUntil(() => source.LocalInstallCalls >= 1);
                    Pump();
                    Check(second.IsCompleted && source.LocalInstallCalls == 1, $"{language}: two presses started {source.LocalInstallCalls} downloads");
                    Check(cancel.IsEffectivelyVisible, $"{language}: the cancel button must show while the model downloads");
                    cancel.BringIntoView();
                    Pump();
                    ClickAt(window, cancel);
                    PumpUntil(() => first.IsCompleted && !model.IsBusy);
                    Check(source.LocalCancelSeen && !cancel.IsVisible, $"{language}: the cancel did not reach the download");
                    // the student stopped it: said once, and nothing stays under the row as a reason would
                    Check(shell.Toast == Localizer.Get("Settings.Roles.Install.Cancelled") && !model.HasInstallNote, $"{language}: said '{shell.Toast}', under the row '{model.InstallNote}'");

                    source.LocalInstallFails = "made-up: the disk is full";
                    var third = Install();
                    PumpUntil(() => source.LocalInstallCalls == 2);
                    Check(model.InstallNote != "made-up: the disk is full" && model.IsBusy, $"{language}: the old note must go when a new download starts");
                    source.ReleaseDownloads();
                    PumpUntil(() => third.IsCompleted && !model.IsBusy);
                    Check(model.InstallNote == "made-up: the disk is full" && model.IsIdle, $"{language}: the reason must stay under the row: {model.InstallNote}");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        // 7.7: called twice in a row, the text reader's and a role's download each start once; once it ends, a new one can start
        Test("a_second_call_while_a_download_runs_starts_no_second_download", (_, _) =>
        {
            var source = new RecordingSource { OcrAvailable = true, HoldDownloads = true };
            var shell = new ShellViewModel(source);
            Task Call(string name, params object[] args) =>
                (Task)typeof(ShellViewModel).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(shell, args)!;

            var first = Call("InstallOcrAsync");
            var second = Call("InstallOcrAsync");
            PumpUntil(() => source.OcrInstallCalls >= 1);
            Thread.Sleep(100);
            Pump();
            Check(source.OcrInstallCalls == 1 && second.IsCompleted, $"the text reader's download ran {source.OcrInstallCalls} times for two calls");
            source.ReleaseDownloads();
            PumpUntil(() => first.IsCompleted && !shell.Settings.Model.OcrInstalling);
            Check(first.IsCompletedSuccessfully && !shell.Settings.Model.OcrInstalling, "the first text reader download did not end");
            var again = Call("InstallOcrAsync");
            PumpUntil(() => source.OcrInstallCalls >= 2);
            Check(source.OcrInstallCalls == 2, "after the first text reader download ended, a new one must start");
            source.ReleaseDownloads();
            PumpUntil(() => again.IsCompleted);

            var role = Call("InstallRoleAsync", "speech", "speech:whisper-small");
            var roleAgain = Call("InstallRoleAsync", "speech", "speech:whisper-small");
            PumpUntil(() => source.RoleInstallCalls >= 1);
            Thread.Sleep(100);
            Pump();
            Check(source.RoleInstallCalls == 1 && roleAgain.IsCompleted, $"the speech model download ran {source.RoleInstallCalls} times for two calls");
            source.ReleaseDownloads();
            PumpUntil(() => role.IsCompleted);
            var roleLater = Call("InstallRoleAsync", "speech", "speech:whisper-small");
            PumpUntil(() => source.RoleInstallCalls >= 2);
            Check(source.RoleInstallCalls == 2, "after the first speech model download ended, a new one must start");
            source.ReleaseDownloads();
            PumpUntil(() => roleLater.IsCompleted);
            Check(roleLater.IsCompletedSuccessfully, "the second speech model download did not end");
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 60, 7.6 and 7.7: this host offers the text reader's download.</summary>
    public bool OcrAvailable { get; set; }

    /// <summary>Downloads wait until <see cref="ReleaseDownloads"/> or a cancel; off: the interface's own answers.</summary>
    public bool HoldDownloads { get; set; }

    private TaskCompletionSource<string?> _downloadGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _ocrInstallCalls;
    private int _roleInstallCalls;

    public int OcrInstallCalls => Volatile.Read(ref _ocrInstallCalls);

    public int RoleInstallCalls => Volatile.Read(ref _roleInstallCalls);

    public bool OcrCancelSeen { get; private set; }

    /// <summary>Every held download ends now, successfully; later ones wait again.</summary>
    public void ReleaseDownloads() =>
        Interlocked.Exchange(ref _downloadGate, new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult(null);

    private int _localInstallCalls;

    public int LocalInstallCalls => Volatile.Read(ref _localInstallCalls);

    public bool LocalCancelSeen { get; private set; }

    /// <summary>What a held local model download answers when it is let go; null: it succeeded.</summary>
    public string? LocalInstallFails { get; set; }

    public string? InstallLocalModel(string id, IProgress<double> progress, CancellationToken ct = default)
    {
        if (HeldAt is { } at)
        {
            InstallCalls++;
            progress.Report(at);
            return ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(20)) ? StoppedByStudent : null;
        }

        if (!HoldDownloads) return InstallBuiltIn(progress);
        Interlocked.Increment(ref _localInstallCalls);
        try
        {
            Volatile.Read(ref _downloadGate).Task.WaitAsync(ct).GetAwaiter().GetResult();
            return LocalInstallFails;
        }
        catch (OperationCanceledException)
        {
            LocalCancelSeen = true;
            return "cancelled";
        }
    }

    public bool OcrInstalled() => false;

    public bool OcrInstallAvailable() => OcrAvailable;

    public async Task<string?> InstallOcrModelAsync(IProgress<double> progress, CancellationToken ct = default)
    {
        if (!HoldDownloads) return "This host cannot install the picture-text reader.";
        Interlocked.Increment(ref _ocrInstallCalls);
        try
        {
            return await Volatile.Read(ref _downloadGate).Task.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            OcrCancelSeen = true;
            return "cancelled";
        }
    }

    public async Task<string?> InstallRoleModelAsync(string role, string key, IProgress<double> progress, CancellationToken ct = default)
    {
        if (!HoldDownloads) return Localizer.Get("Settings.Roles.Unsupported");
        Interlocked.Increment(ref _roleInstallCalls);
        try
        {
            return await Volatile.Read(ref _downloadGate).Task.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return "cancelled";
        }
    }
}
