using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Models in the shell (design 04): the roles table's events, the badge from the last table (never a probe on this
/// thread), who answered under each answer, and the wait with 「改用本机模型回答」 after 10 s of a silent cloud.
/// </summary>
public sealed partial class ShellViewModel
{
    private readonly DispatcherTimer _waitTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private IReadOnlyList<ModelRoleRow>? _roles;
    private CancellationTokenSource? _install;

    /// <summary>The waiting bubbles show "已等 N 秒" from this long (W9) and the button after this long of a cloud wait (W4).</summary>
    public static readonly TimeSpan WaitShownAfter = TimeSpan.FromSeconds(10);

    private void WireModelRoles()
    {
        var roles = Settings.Model.Roles;
        roles.RefreshRequested += probe => _ = RefreshRolesAsync(probe);
        roles.ChoiceRequested += (role, key) => _ = ChooseModelAsync(role, key);
        // design 29: the speech language under the speech row
        roles.SpeechLanguage = _source.SpeechLanguage();
        roles.SpeechLanguageRequested += language => _source.SetSpeechLanguage(language);
        roles.TestRequested += (role, cloud) => _ = TestRoleAsync(role, cloud);
        roles.InstallRequested += (role, key) => _ = InstallRoleAsync(role, key);
        roles.InstallCancelRequested += () => _install?.Cancel();
        Settings.Model.OcrInstallRequested += () => _ = InstallOcrAsync();
        roles.CloudEnabledRequested += enabled =>
        {
            var failure = _source.SetCloudEnabled(enabled);
            if (failure is not null) Settings.Model.Roles.ShowRefusal("reasoning", failure);
            _ = RefreshRolesAsync(false);
        };
        roles.CloudConfigureRequested += () => Settings.Model.RequestScrollToCloud();
        roles.OtherSizesRequested += () =>
        {
            Settings.Model.RefreshModelChoices(_source.LocalModelOptions(), _source.RecommendedLocalModelId());
            Settings.Model.OpenModelPicker();
        };
        _waitTimer.Tick += (_, _) => TickWaiting(DateTime.Now);
        // the table once in the background after start (T2): the badge and the settings page use it
        _ = RefreshRolesAsync(true);
    }

    private static void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    /// <summary>Read the table (probe: on this computer; never the cloud), off the UI thread (T3).</summary>
    public async Task RefreshRolesAsync(bool probe)
    {
        if (probe) OnUi(Settings.Model.Roles.BeginChecking);
        try
        {
            var rows = await Task.Run(() => _source.ModelRolesAsync(probe)).ConfigureAwait(false);
            OnUi(() =>
            {
                _roles = rows;
                Settings.Model.Roles.Apply(rows);
                Settings.Model.SetOllamaAddress(_source.OllamaAddress());
                UpdateModelBadge();
            });
        }
        catch
        {
            OnUi(Settings.Model.Roles.ShowUnreadable);
        }
    }

    private async Task ChooseModelAsync(string role, string key)
    {
        string? failure;
        try
        {
            failure = await Task.Run(() => _source.SetModelChoiceAsync(role, key)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            failure = ex.Message;
        }

        if (failure is not null) OnUi(() => Settings.Model.Roles.ShowRefusal(role, failure));
        await RefreshRolesAsync(false).ConfigureAwait(false);
        OnUi(() => Settings.Model.SetLocalStatus(_source.LocalModelStatus()));
    }

    private async Task TestRoleAsync(string role, bool cloud)
    {
        ModelTestResult result;
        try
        {
            result = await Task.Run(() => _source.TestModelRoleAsync(role, cloud)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            result = new ModelTestResult(false, 0, ex.Message);
        }

        await RefreshRolesAsync(false).ConfigureAwait(false);
        OnUi(() => Settings.Model.Roles.ShowTest(role, cloud, result));
    }

    private async Task InstallRoleAsync(string role, string key)
    {
        _install = new CancellationTokenSource();
        var progress = new Progress<double>(f => Settings.Model.Roles.ShowInstall(role, Math.Clamp(f, 0, 1), null, false));
        string? failure;
        try
        {
            failure = await Task.Run(() => _source.InstallRoleModelAsync(role, key, progress, _install.Token)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            failure = ex.Message;
        }

        var cancelled = _install.IsCancellationRequested;
        OnUi(() => Settings.Model.Roles.ShowInstall(role, null,
            cancelled ? Localizer.Get("Settings.Roles.Install.Cancelled") : failure ?? Localizer.Get("Settings.Roles.Install.Done"), failure is not null && !cancelled));
        await RefreshRolesAsync(true).ConfigureAwait(false);
    }

    /// <summary>The picture-text reader is not bundled: the person downloads it in Settings (one download at a time).</summary>
    private async Task InstallOcrAsync()
    {
        var key = new CancellationTokenSource();
        _ocrInstall = key;
        OnUi(() =>
        {
            Settings.Model.SetOcrState(_source.OcrInstalled(), _source.OcrInstallAvailable());
            Settings.Model.BeginOcrInstall();
        });
        var progress = new Progress<double>(f => OnUi(() => Settings.Model.ReportOcrProgress(Math.Clamp(f, 0, 1))));
        string? failure;
        try
        {
            failure = await Task.Run(() => _source.InstallOcrModelAsync(progress, key.Token)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            failure = ex.Message;
        }

        OnUi(() =>
        {
            Settings.Model.EndOcrInstall(failure is null, failure ?? Localizer.Get("Settings.Model.OcrDone"));
            RefreshOcrState();
        });
    }

    private CancellationTokenSource? _ocrInstall;

    /// <summary>Re-read whether the picture-text reader is installed (cheap; no probe).</summary>
    public void RefreshOcrState() =>
        Settings.Model.SetOcrState(_source.OcrInstalled(), _source.OcrInstallAvailable());

    /// <summary>
    /// The badge says who the next question goes to first (T6), from the last table: never a probe. Nothing can answer:
    /// "没有可用的模型", and it leads to the model settings.
    /// </summary>
    private void UpdateModelBadge()
    {
        var cloud = _source.CloudSettings();
        var reasoning = _roles?.FirstOrDefault(r => r.Role == "reasoning");
        var cloudFirst = cloud.Configured && reasoning?.Cloud is not { Enabled: false };
        ModelIsCloud = cloudFirst;
        NoModel = !cloudFirst && reasoning is not null && reasoning.State != "ready" && reasoning.AnsweringInstead is null && reasoning.NextInLine.Count == 0;
        ModelBadge = cloudFirst ? string.Format(Localizer.Get("Assistant.Cloud"), cloud.Model)
            : NoModel ? Localizer.Get("Assistant.Badge.None")
            : reasoning is { Borrowed: true } && reasoning.State != "ready" && reasoning.NextInLine.Count > 0
                ? string.Format(Localizer.Get("Assistant.Badge.Borrowed"), reasoning.NextInLine[0])
                : string.Format(Localizer.Get("Assistant.Local"), _source.AnsweringModelName());
    }

    private bool _noModel;

    /// <summary>No model can answer: the badge is amber and opens the model settings.</summary>
    public bool NoModel
    {
        get => _noModel;
        private set => Set(ref _noModel, value);
    }

    public string ModelBadgeTip => Localizer.Get("Assistant.Badge.Tip");

    private RelayCommand? _openModelSettings;

    public RelayCommand OpenModelSettingsCommand => _openModelSettings ??= new RelayCommand(() => OpenSettingsSection("Section.Model"));

    // ---------- the waiting bubble (W4, W5, W9) ----------

    /// <summary>The progress a question carries: the cloud wait comes back here, from any thread.</summary>
    private AskProgress ProgressFor(ChatMessage pending)
    {
        var progress = new AskProgress
        {
            OnCloudWait = wait => OnUi(() =>
            {
                pending.Cloud = wait;
                TickWaiting(DateTime.Now);
            }),
        };
        pending.Progress = progress;
        pending.UseLocalCommand = new RelayCommand(() =>
        {
            if (pending.Progress?.SwitchToLocal?.Invoke() != true) return;
            pending.IsSwitching = true;
            pending.CanUseLocal = false;
            pending.Text = Localizer.Get("Assistant.Wait.Switching");
            pending.Cloud = null;
            TickWaiting(DateTime.Now);
        });
        if (!_waitTimer.IsEnabled) _waitTimer.Start();
        return progress;
    }

    /// <summary>Updates every waiting bubble at <paramref name="now"/> (tests call it instead of waiting 10 s).</summary>
    public void TickWaiting(DateTime now)
    {
        var waiting = Chat.Where(m => m.IsPending).ToList();
        if (waiting.Count == 0)
        {
            _waitTimer.Stop();
            return;
        }

        foreach (var message in waiting)
        {
            if (message.Cloud is { } cloud)
            {
                var seconds = (int)(now - cloud.FirstSentAt).TotalSeconds;
                var long_ = seconds >= WaitShownAfter.TotalSeconds;
                message.WaitText = long_ ? string.Format(Localizer.Get("Assistant.Wait.Cloud"), seconds, cloud.CapSeconds) : string.Empty;
                message.CanUseLocal = long_ && cloud.LocalName is not null && !message.IsSwitching;
                message.UseLocalTip = cloud.LocalName is null ? null : string.Format(Localizer.Get("Assistant.Wait.UseLocalTip"), cloud.LocalName);
            }
            else
            {
                var seconds = (int)(now - message.AskedAt).TotalSeconds;
                message.CanUseLocal = false;
                // 12-06: a long first wait on the graphics card says why (only while it is really getting ready)
                message.WaitText = seconds < WaitShownAfter.TotalSeconds ? string.Empty
                    : _source.GpuPreparing() ? Localizer.Get("Assistant.Wait.GpuFirst")
                    : string.Format(Localizer.Get("Assistant.Wait.Elapsed"), seconds);
            }
        }
    }

    /// <summary>"Ollama · qwen2.5:3b" / "程序写的，没有用模型" / "没有模型回答".</summary>
    public static string StampText(AnswerStamp? stamp) => stamp?.Engine switch
    {
        null => string.Empty,
        "program" => Localizer.Get("Assistant.Stamp.Program"),
        "none" => Localizer.Get("Assistant.Stamp.None"),
        "builtin" => string.Format(Localizer.Get("Settings.Roles.Engine.builtin"), stamp.Name),
        "ollama" => string.Format(Localizer.Get("Settings.Roles.Engine.ollama"), stamp.Name),
        "elsewhere" => string.Format(Localizer.Get("Settings.Roles.Engine.ollama"), stamp.Name),
        "cloud" => string.Format(Localizer.Get("Settings.Roles.Engine.cloud"), stamp.Name),
        _ => stamp.Name,
    };

    public string StampTip => Localizer.Get("Assistant.Stamp.Tip");
}
