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

    /// <summary>Design 50, C6: the download from the model list (the roles table's own is <see cref="_install"/>).</summary>
    private CancellationTokenSource? _listInstall;

    /// <summary>The waiting bubbles show "已等 N 秒" from this long (W9) and the button after this long of a cloud wait (W4).</summary>
    public static readonly TimeSpan WaitShownAfter = TimeSpan.FromSeconds(10);

    /// <summary>「停下」 shows from this long: an answer the program gives at once never flashes a button.</summary>
    public static readonly TimeSpan StopShownAfter = TimeSpan.FromSeconds(2);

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
        Settings.Model.OcrInstallCancelRequested += () => _ocrInstall?.Cancel(); // design 60, 7.6
        roles.CloudEnabledRequested += enabled =>
        {
            var failure = _source.SetCloudEnabled(enabled);
            FollowCloudAccounts(failure); // design 45, 1-4 (R4): the drop-down follows the tick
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
                RefreshCloudAccounts();
                _roles = WithCloudNow(rows); // design 45, 1-4 (R4)
                Settings.Model.Roles.Apply(_roles);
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
            failure = Localizer.Reason(ex);
        }

        if (failure is not null) OnUi(() => Settings.Model.Roles.ShowRefusal(role, failure));
        await RefreshRolesAsync(false).ConfigureAwait(false);
        OnUi(() => Settings.Model.SetLocalStatus(_source.LocalModelStatus()));
    }

    private async Task TestRoleAsync(string role, bool cloud)
    {
        ModelTestResult result;
        var account = CloudAccounts.InUseId;
        try
        {
            result = await Task.Run(() => _source.TestModelRoleAsync(role, cloud)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            result = new ModelTestResult(false, 0, Localizer.Reason(ex));
        }

        await RefreshRolesAsync(false).ConfigureAwait(false);
        if (cloud && account != CloudAccounts.InUseId) return; // design 45, 1-4: another account by now; this was not its test
        OnUi(() => Settings.Model.Roles.ShowTest(role, cloud, result));
    }

    private async Task InstallRoleAsync(string role, string key)
    {
        // design 60, section 7 item 7: a second press while a download runs starts nothing; the mark is set before the first await
        if (_install is not null) return;
        var install = new CancellationTokenSource();
        _install = install;
        try
        {
            var progress = new Progress<double>(f => Settings.Model.Roles.ShowInstall(role, Math.Clamp(f, 0, 1), null, false));
            string? failure;
            try
            {
                failure = await Task.Run(() => _source.InstallRoleModelAsync(role, key, progress, install.Token)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                failure = Localizer.Reason(ex);
            }

            // pressed when the file was already in place: it is installed, and the row says so (design 50, C6)
            var cancelled = install.IsCancellationRequested && failure is not null;
            OnUi(() => Settings.Model.Roles.ShowInstall(role, null,
                cancelled ? Localizer.Get("Settings.Roles.Install.Cancelled") : failure ?? Localizer.Get("Settings.Roles.Install.Done"), failure is not null && !cancelled));
            await RefreshRolesAsync(true).ConfigureAwait(false);
        }
        finally
        {
            _install = null;
        }
    }

    /// <summary>The picture-text reader is not bundled: the person downloads it in Settings (one download at a time).</summary>
    private async Task InstallOcrAsync()
    {
        // design 60, section 7 item 7: a second press while it downloads starts nothing; the mark is set before the first await
        if (_ocrInstall is not null) return;
        var key = new CancellationTokenSource();
        _ocrInstall = key;
        try
        {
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
                failure = Localizer.Reason(ex);
            }

            // 7.6: a cancelled download says so with the other models' words
            var cancelled = key.IsCancellationRequested;
            OnUi(() =>
            {
                Settings.Model.EndOcrInstall(failure is null && !cancelled,
                    cancelled ? Localizer.Get("Settings.Roles.Install.Cancelled") : failure ?? Localizer.Get("Settings.Model.OcrDone"));
                RefreshOcrState();
            });
        }
        finally
        {
            _ocrInstall = null;
        }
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
        Reader?.RefreshHighlightSwitch(); // design 50, C12: 标重点 is not offered with a model that never marks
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
    private AskProgress ProgressFor(ChatMessage pending, CancellationTokenSource stop, string? action = null)
    {
        var progress = new AskProgress
        {
            Stop = stop.Token,
            Action = action,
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
        ArmStop(pending, stop);
        return progress;
    }

    /// <summary>12-23 (design 53, rows 8 and 9): this question can be stopped; the button shows once the wait is long enough to see it.</summary>
    private void ArmStop(ChatMessage pending, CancellationTokenSource stop)
    {
        pending.StopCommand = new RelayCommand(() =>
        {
            if (pending.IsStopping || !pending.IsPending) return;
            pending.IsStopping = true;
            pending.Text = Localizer.Get("Assistant.Wait.Stopping");
            TickWaiting(DateTime.Now);
            stop.Cancel();
        });
        if (!_waitTimer.IsEnabled) _waitTimer.Start();
    }

    /// <summary>A conversation that is not saved gives up what it still waits for when it leaves the screen (12-24): else the model works on an answer nobody can see, and the next question waits for it.</summary>
    private void StopWaiting()
    {
        if (_readingImage) _imageCancel?.Cancel();
        Stop(Chat);
        _queued.Clear();
        _before.Clear();
    }

    private static void Stop(IEnumerable<ChatMessage> answers)
    {
        foreach (var pending in answers.Where(m => m.IsPending).ToList()) pending.StopCommand?.Execute(null);
    }

    /// <summary>What waits for the student right now, to see whether a stopped question had already put something there or changed it.</summary>
    private List<(string? Ref, string Title, string When)> WaitingNow() => Cards[1].Items.Select(i => (i.Ref, i.Title, i.When)).ToList();

    /// <summary>
    /// The question was stopped. No half answer is shown. What it had already put under To confirm stays there and the line says so:
    /// nothing reaches the calendar or the tasks without a confirmation.
    /// </summary>
    private void ShowStopped(ChatMessage pending, string question, List<(string? Ref, string Title, string When)> before)
    {
        var language = Localizer.LanguageOf(question);
        var unasked = _queued.Contains(pending); // stopped before its turn came: it put nothing anywhere
        ShowAnswer(pending, Localizer.GetIn(language, "Assistant.Stopped"), null);   // reads To confirm again
        TurnArrived(pending, null, answered: false); // design 32: a stopped question is not saved
        if (unasked || WaitingNow().ToHashSet().SetEquals(before)) return;
        pending.Text = Localizer.GetIn(language, "Assistant.Stopped.Waiting");
        pending.InboxLink = true;
    }

    /// <summary>
    /// A reply that came although Stop was pressed: shown when it says what was done (a card under To confirm, a plan, the program's own
    /// words); a model's text is dropped, since the model may have been cut off in the middle of it.
    /// </summary>
    private static bool DoneAnyway(AssistantReply? reply) =>
        reply is not null && (reply.Cards is { Count: > 0 } || reply.Plan is not null || reply.PendingReference is not null || reply.Stamp?.Engine == "program");

    /// <summary>Updates every waiting bubble at <paramref name="now"/> (tests call it instead of waiting 10 s).</summary>
    public void TickWaiting(DateTime now)
    {
        var waiting = OnTheirWay().ToList();
        if (waiting.Count == 0)
        {
            _waitTimer.Stop();
            return;
        }

        foreach (var message in waiting)
        {
            message.CanStop = message.StopCommand is not null && !message.IsStopping && now - message.AskedAt >= StopShownAfter;
            if (message.IsStopping)
            {
                message.WaitText = string.Empty;
                message.CanUseLocal = false;
                continue;
            }

            if (message.Cloud is { } cloud)
            {
                var seconds = (int)(now - cloud.FirstSentAt).TotalSeconds;
                var long_ = seconds >= WaitShownAfter.TotalSeconds;
                message.WaitText = long_ ? string.Format(Localizer.Get("Assistant.Wait.Cloud"), seconds, cloud.CapSeconds) : string.Empty;
                message.CanUseLocal = long_ && cloud.LocalName is not null && !message.IsSwitching;
                message.UseLocalTip = cloud.LocalName is null ? null : string.Format(Localizer.Get("Assistant.Wait.UseLocalTip"), cloud.LocalName);
            }
            else if (_queued.Contains(message)) message.WaitText = string.Empty; // 12-23: its seconds start when its turn comes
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
