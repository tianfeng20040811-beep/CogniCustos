using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>What the daily read is doing today (design 03, 5.3).</summary>
public enum PortalDailyState { Off, WaitingTime, DoneToday, WaitingSignIn, Retrying, GaveUp, Cancelled }

/// <summary>The daily read as the settings card shows it.</summary>
public sealed record PortalDailyInfo(bool On, bool CanTurnOn, PortalDailyState State, DateTime? DoneAt, int Attempts)
{
    public static PortalDailyInfo NotAvailable { get; } = new(false, false, PortalDailyState.Off, null, 0);
}

/// <summary>
/// Design 03, F12 and F15: the prompt card after a read that brought something new, the sign-in card when the daily read cannot
/// run, and the daily read itself (started from the portal check on the reminder timer).
/// </summary>
public sealed partial class ShellViewModel
{
    private int _promptNew, _promptChanged, _promptFiles, _promptGone, _promptSubmitted;
    private bool _signInCardOpen;
    private bool _autoReading;
    private PortalDailyInfo _daily = PortalDailyInfo.NotAvailable;

    private RelayCommand? _promptOpen, _promptLater, _signInCardOpen2, _signInCardLater;

    // ---------- F12: the prompt card ----------

    public bool HasPortalPrompt => _promptNew + _promptChanged + _promptFiles + _promptGone + _promptSubmitted > 0;

    public string PortalPromptTitle => string.Format(Localizer.Get("Portal.Prompt.Title"), _promptNew + _promptChanged + _promptFiles + _promptGone + _promptSubmitted);

    /// <summary>Only numbers, never a title (PC-5): "2 new deadlines · 1 time change".</summary>
    public string PortalPromptParts
    {
        get
        {
            var parts = new List<string>();
            if (_promptNew > 0) parts.Add(string.Format(Localizer.Get("Portal.Prompt.Part.New"), _promptNew));
            if (_promptChanged > 0) parts.Add(string.Format(Localizer.Get("Portal.Prompt.Part.Changed"), _promptChanged));
            if (_promptFiles > 0) parts.Add(string.Format(Localizer.Get("Portal.Prompt.Part.Files"), _promptFiles));
            if (_promptGone > 0) parts.Add(string.Format(Localizer.Get("Portal.Prompt.Part.Gone"), _promptGone));
            if (_promptSubmitted > 0) parts.Add(string.Format(Localizer.Get("Portal.Prompt.Part.Submitted"), _promptSubmitted));
            return string.Join(" · ", parts);
        }
    }

    /// <summary>逐条决定: To confirm, and the card closes.</summary>
    public RelayCommand PortalPromptOpenCommand => _promptOpen ??= new RelayCommand(() =>
    {
        ClosePortalPrompt();
        CloseOverlays();
        Navigate(NavPage.Inbox);
    });

    /// <summary>先不看: the card closes; this read does not ask again (PC-4).</summary>
    public RelayCommand PortalPromptLaterCommand => _promptLater ??= new RelayCommand(ClosePortalPrompt);

    private void ClosePortalPrompt()
    {
        _promptNew = _promptChanged = _promptFiles = _promptGone = _promptSubmitted = 0;
        RaisePrompt();
    }

    private void RaisePrompt()
    {
        OnPropertyChanged(nameof(HasPortalPrompt));
        OnPropertyChanged(nameof(PortalPromptTitle));
        OnPropertyChanged(nameof(PortalPromptParts));
    }

    /// <summary>
    /// PC-1 to PC-3: after a read that brought something new. Not while To confirm is in front (its line says it); not after a read
    /// the student started while the portal settings are still open (the numbers are there). One card; a second read adds to it.
    /// </summary>
    private void PromptAfterRead(PortalReadResult result, bool auto)
    {
        if (!result.HasNews) return;
        if (IsInboxPage && !SettingsOpen)
        {
            if (auto) SetToast(PortalText.ReadDone(result));
            return;
        }

        if (!auto && SettingsOpen && Settings.ShowPortal) return;
        _promptNew += result.NewDeadlines;
        _promptChanged += result.TimeChanged;
        _promptFiles += result.Files;
        _promptGone += result.Gone;
        _promptSubmitted += result.Submitted;
        RaisePrompt();
    }

    // ---------- the sign-in card (DR-6) ----------

    public bool HasPortalSignInCard => _signInCardOpen;

    /// <summary>重新登录: the same sign-in window as the settings page.</summary>
    public RelayCommand PortalSignInCardOpenCommand => _signInCardOpen2 ??= new RelayCommand(() =>
    {
        SetSignInCard(false);
        _ = SignInPortalAsync();
    });

    public RelayCommand PortalSignInCardLaterCommand => _signInCardLater ??= new RelayCommand(() => SetSignInCard(false));

    private void SetSignInCard(bool open)
    {
        if (_signInCardOpen == open) return;
        _signInCardOpen = open;
        OnPropertyChanged(nameof(HasPortalSignInCard));
    }

    // ---------- F15: the daily read ----------

    public bool PortalDailyOn
    {
        get => _daily.On;
        set
        {
            if (value == _daily.On) return;
            string? failure;
            try
            {
                failure = _source.SetPortalDailyRead(value);
            }
            catch (Exception)
            {
                failure = Localizer.Get("Portal.Error.Failed");
            }

            // DR-7: unticking stops a daily read that is running, with no card and no prompt
            if (failure is null && !value && _autoReading) _portalReadCts?.Cancel();
            RefreshPortalDaily();
            if (failure is not null)
            {
                SetToast(failure);
                OnPropertyChanged();
            }
        }
    }

    /// <summary>A session is needed to turn it on; turned on, it can always be turned off (DR-2).</summary>
    public bool PortalDailyEnabled => _daily.On || _daily.CanTurnOn;

    public string PortalDailyStateText => _daily.State switch
    {
        PortalDailyState.Off => _daily.CanTurnOn ? string.Empty : Localizer.Get("Portal.Daily.NeedSignIn"),
        PortalDailyState.WaitingTime => Localizer.Get("Portal.Daily.State.WaitingTime"),
        PortalDailyState.DoneToday => string.Format(Localizer.Get("Portal.Daily.State.Done"),
            _daily.DoneAt?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? ""),
        PortalDailyState.WaitingSignIn => Localizer.Get("Portal.Daily.State.WaitingSignIn"),
        PortalDailyState.Retrying => string.Format(Localizer.Get("Portal.Daily.State.Retrying"), _daily.Attempts),
        PortalDailyState.GaveUp => Localizer.Get("Portal.Daily.State.GaveUp"),
        PortalDailyState.Cancelled => Localizer.Get("Portal.Daily.State.Cancelled"),
        _ => string.Empty,
    };

    public bool PortalDailyStateIsWarn => _daily.State == PortalDailyState.WaitingSignIn;

    public void RefreshPortalDaily()
    {
        try
        {
            _daily = _source.PortalDaily();
        }
        catch (Exception)
        {
            _daily = PortalDailyInfo.NotAvailable;
        }

        foreach (var name in new[] { nameof(PortalDailyOn), nameof(PortalDailyEnabled), nameof(PortalDailyStateText), nameof(PortalDailyStateIsWarn) })
            OnPropertyChanged(name);
    }

    /// <summary>What the portal check asked for: a daily read, or the sign-in card (not while the portal settings are open, DR-6).</summary>
    private void ActOnPortalTick(PortalTickInfo info, DateTime now)
    {
        if (info.AutoReadDue && _portalReadCts is null) _ = ReadPortalAutoAsync();
        if (info.SignInReminderDue && !(SettingsOpen && Settings.ShowPortal) && !_signInCardOpen)
        {
            SetSignInCard(true);
            try { _source.PortalSignInReminded(now); } catch (Exception) { /* shown once more next time */ }
        }

        RefreshPortalDaily();
    }

    private async Task ReadPortalAutoAsync()
    {
        _autoReading = true;
        try
        {
            await ReadPortalCoreAsync(toast: false, auto: true).ConfigureAwait(true);
        }
        finally
        {
            _autoReading = false;
            RefreshPortalDaily();
        }
    }
}
