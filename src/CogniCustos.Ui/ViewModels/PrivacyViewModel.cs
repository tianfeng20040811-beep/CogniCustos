using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One line of the outbound record: what happened to one request meant for a cloud model.</summary>
/// <param name="Decision">sent, sent-redacted, sent-after-consent, refused-by-user, refused-no-consent, send-failed (older files: refused, sent-overridden).</param>
/// <param name="Reasons">What the local check found, already masked ("student_id: ******32"). A failed send adds
/// "attempted: &lt;decision&gt;" and "error: &lt;message&gt;".</param>
public sealed record OutboundLogRow(DateTime At, string Decision, string Provider, int Length, IReadOnlyList<string> Reasons);

/// <summary>One record as the privacy section shows it, worded in the language current when it was built.</summary>
public sealed class OutboundLogItem
{
    private const string AttemptedPrefix = "attempted: ";
    private const string ErrorPrefix = "error: ";

    public OutboundLogItem(OutboundLogRow row)
    {
        Row = row;
        Decision = Label("Privacy.Decision.", row.Decision);
        Time = row.At.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        Where = Uri.TryCreate(row.Provider, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host) ? uri.Host : row.Provider;

        // what the check found, kept apart from what a failed send says about itself
        var findings = row.Reasons
            .Where(r => !r.StartsWith(AttemptedPrefix, StringComparison.Ordinal) && !r.StartsWith(ErrorPrefix, StringComparison.Ordinal))
            .Select(Finding)
            .ToList();
        var detail = findings.Count == 0
            ? string.Format(Localizer.Get("Privacy.Log.Clean"), row.Length)
            : string.Format(Localizer.Get("Privacy.Log.Found"), row.Length, string.Join(Localizer.Get("Privacy.Log.Sep"), findings));

        var attempted = Tail(row.Reasons, AttemptedPrefix);
        var error = Tail(row.Reasons, ErrorPrefix);
        if (attempted is not null || error is not null)
        {
            detail = string.Format(Localizer.Get("Privacy.Log.Failed"), detail,
                attempted is null ? Localizer.Get("Privacy.Attempt.Unknown") : Label("Privacy.Attempt.", attempted),
                error ?? "?");
        }

        Detail = detail;
    }

    public OutboundLogRow Row { get; }

    public string Time { get; }

    /// <summary>The decision in words ("sent redacted", "you chose not to send").</summary>
    public string Decision { get; }

    /// <summary>Where it went (the host only).</summary>
    public string Where { get; }

    /// <summary>Length, what was found (by kind, masked) and, for a failed send, what was attempted and the error.</summary>
    public string Detail { get; }

    /// <summary>Nothing left the device (refused by the user or with nobody to ask).</summary>
    public bool WasRefused => Row.Decision.StartsWith("refused", StringComparison.Ordinal);

    /// <summary>Text left the device with the user's say-so, redacted or as written.</summary>
    public bool WasSentAfterCheck => Row.Decision is "sent-redacted" or "sent-after-consent" or "sent-overridden";

    public bool Failed => Row.Decision == "send-failed";

    /// <summary>"student_id: ******32" becomes "Student ID ******32"; a reason in any other form stays as it is.</summary>
    private static string Finding(string reason)
    {
        var colon = reason.IndexOf(": ", StringComparison.Ordinal);
        if (colon <= 0) return reason;
        var key = "Privacy.Kind." + reason[..colon];
        return Localizer.HasKey(key) ? Localizer.Get(key) + " " + reason[(colon + 2)..] : reason;
    }

    private static string? Tail(IReadOnlyList<string> reasons, string prefix) =>
        reasons.FirstOrDefault(r => r.StartsWith(prefix, StringComparison.Ordinal)) is { } hit ? hit[prefix.Length..] : null;

    /// <summary>The words for a value the core writes, or the value itself when there are none.</summary>
    private static string Label(string prefix, string value) =>
        Localizer.HasKey(prefix + value) ? Localizer.Get(prefix + value) : value;
}

/// <summary>One portal request as the privacy section shows it (F8): when, what, where, and how it ended; never page content.</summary>
public sealed class PortalAccessItem
{
    public PortalAccessItem(PortalAccessRow row)
    {
        Row = row;
        Time = row.At.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        var action = "Privacy.Portal.Action." + row.Action;
        ActionText = Localizer.HasKey(action)
            ? string.Format(Localizer.Get(action), row.FileName ?? string.Empty)
            : row.Action;
        Where = row.Host + row.Path;
        var result = "Privacy.Portal.Result." + row.Result;
        ResultText = Localizer.HasKey(result) ? Localizer.Get(result) : row.Result;
    }

    public PortalAccessRow Row { get; }

    public string Time { get; }

    /// <summary>"读取页面", "下载 a.pdf（你确认的）", "登录（在登录窗口里）", "退出并清除登录信息".</summary>
    public string ActionText { get; }

    /// <summary>The host and the path, query values masked.</summary>
    public string Where { get; }

    public string ResultText { get; }

    /// <summary>Nothing came back that the app could use (anything but read or redirected).</summary>
    public bool Failed => Row.Result is not ("ok" or "redirect");
}

/// <summary>
/// The privacy section of the settings page: how text is checked before it may go to a cloud
/// model, and the outbound record — every request, including the ones refused (plan C9; demo
/// step 5 "open the outbound record").
/// </summary>
public sealed class PrivacyViewModel : ObservableObject, ILocalizedViewModel
{
    public const int Shown = 50;

    /// <summary>The portal access record shows the newest 100 requests (F8).</summary>
    public const int PortalShown = 100;

    private Func<IReadOnlyList<OutboundLogRow>>? _load;
    private IReadOnlyList<OutboundLogRow> _rows = [];
    private string? _loadError;
    private string _message = string.Empty;

    private Func<IReadOnlyList<PortalAccessRow>>? _loadPortal;
    private IReadOnlyList<PortalAccessRow> _portalRows = [];
    private bool _portalLoadFailed;

    public PrivacyViewModel()
    {
        RefreshCommand = new RelayCommand(Refresh);
        PortalRefreshCommand = new RelayCommand(RefreshPortal);
        PortalClearCommand = new RelayCommand(() => PortalClearRequested?.Invoke(), () => HasPortalRecords);
    }

    /// <summary>清空记录: the shell asks once more, then clears and refreshes.</summary>
    public RelayCommand PortalClearCommand { get; }

    public event Action? PortalClearRequested;

    public ObservableCollection<OutboundLogItem> Records { get; } = [];

    public bool IsEmpty => Records.Count == 0;

    public bool HasRecords => Records.Count > 0;

    public RelayCommand RefreshCommand { get; }

    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrWhiteSpace(_message);

    /// <summary>Set by the shell: reads the most recent records from the data source.</summary>
    public void Attach(Func<IReadOnlyList<OutboundLogRow>> load) => _load = load;

    // ---------- the portal access record (F8), the second block of the section ----------

    public ObservableCollection<PortalAccessItem> PortalRecords { get; } = [];

    public bool PortalIsEmpty => PortalRecords.Count == 0 && !_portalLoadFailed;

    public bool HasPortalRecords => PortalRecords.Count > 0;

    /// <summary>"读不到门户读取记录。" when reading the record failed (no exception text on screen).</summary>
    public string PortalMessage => _portalLoadFailed ? Localizer.Get("Privacy.Portal.LoadFailed") : string.Empty;

    public bool HasPortalMessage => _portalLoadFailed;

    public RelayCommand PortalRefreshCommand { get; }

    /// <summary>Set by the shell: reads the newest portal access rows from the data source.</summary>
    public void AttachPortal(Func<IReadOnlyList<PortalAccessRow>> load) => _loadPortal = load;

    /// <summary>Reads both records again, newest first.</summary>
    public void Refresh()
    {
        try
        {
            _rows = (_load?.Invoke() ?? []).OrderByDescending(r => r.At).Take(Shown).ToList();
            _loadError = null;
        }
        catch (Exception ex)
        {
            _rows = [];
            _loadError = ex.Message;
        }

        Rebuild();
        RefreshPortal();
    }

    /// <summary>Reads the portal access record again, newest first.</summary>
    public void RefreshPortal()
    {
        try
        {
            _portalRows = (_loadPortal?.Invoke() ?? []).OrderByDescending(r => r.At).Take(PortalShown).ToList();
            _portalLoadFailed = false;
        }
        catch (Exception)
        {
            _portalRows = [];
            _portalLoadFailed = true;
        }

        RebuildPortal();
    }

    /// <summary>The language changed: the same records, worded again (nothing is read again).</summary>
    public void RefreshText()
    {
        Rebuild();
        RebuildPortal();
    }

    private void RebuildPortal()
    {
        PortalRecords.Clear();
        foreach (var row in _portalRows) PortalRecords.Add(new PortalAccessItem(row));
        OnPropertyChanged(nameof(PortalIsEmpty));
        OnPropertyChanged(nameof(HasPortalRecords));
        PortalClearCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(PortalMessage));
        OnPropertyChanged(nameof(HasPortalMessage));
    }

    private void Rebuild()
    {
        Message = _loadError is null ? string.Empty : Localizer.Get("Privacy.LoadFailed") + " " + _loadError;
        Records.Clear();
        foreach (var row in _rows) Records.Add(new OutboundLogItem(row));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasRecords));
    }
}
