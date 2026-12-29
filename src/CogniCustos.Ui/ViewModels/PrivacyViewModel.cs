using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One line of the outbound record: what happened to one request meant for a cloud model.</summary>
/// <param name="Decision">sent, sent-redacted, sent-after-consent, refused-by-user, refused-no-consent, send-failed (older files: refused, sent-overridden).</param>
/// <param name="Reasons">What the local check found, already masked ("student_id: ******32"). A failed send adds
/// "attempted: &lt;decision&gt;" and "error: &lt;message&gt;".</param>
public sealed record OutboundLogRow(DateTime At, string Decision, string Provider, int Length, IReadOnlyList<string> Reasons,
    string? Check = null, int? CheckMs = null);

/// <summary>The local-model check before the cloud as the privacy section shows it (design 05, 5.5).</summary>
public sealed record OutboundCheckInfo(bool Supported, bool On, bool ChosenByStudent, string? Model, bool ModelAvailable,
    bool CloudInUse, int MaxChars)
{
    public static OutboundCheckInfo Unsupported { get; } = new(false, false, false, null, false, false, 0);
}

/// <summary>One record as the privacy section shows it, worded in the language current when it was built.</summary>
public sealed class OutboundLogItem
{
    private const string AttemptedPrefix = "attempted: ";
    private const string ErrorPrefix = "error: ";

    public OutboundLogItem(OutboundLogRow row)
    {
        Row = row;
        Decision = Label("Privacy.Decision.", row.Decision);
        Time = WhenText.Stamp(row.At, DateTime.Today);   // design 25, R11 (C11)
        Where = Uri.TryCreate(row.Provider, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host) ? uri.Host : row.Provider;

        // what the check found, kept apart from what a failed send says about itself
        var findings = row.Reasons
            .Where(r => !r.StartsWith(AttemptedPrefix, StringComparison.Ordinal) && !r.StartsWith(ErrorPrefix, StringComparison.Ordinal)
                        && !r.StartsWith(ModelPrefix, StringComparison.Ordinal))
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

        // how the local model took part (design 05, 5.6); its flag is not one of the rules' findings
        var check = row.Check switch
        {
            "model-clean" => string.Format(Localizer.Get("Privacy.Log.Check.model-clean"), Seconds(row.CheckMs)),
            "model-flagged" => string.Format(Localizer.Get("Privacy.Log.Check.model-flagged"),
                OutboundConsentViewModel.CategoryLabel(Tail(row.Reasons, ModelPrefix))),
            "model-timeout" or "model-missing" or "model-error" => Localizer.Get("Privacy.Log.Check." + row.Check),
            "model-partial" => string.Format(Localizer.Get("Privacy.Log.Check.model-partial"), 400),
            _ => null,
        };
        Detail = check is null ? detail : string.Format(Localizer.Get("Privacy.Log.With"), detail, check);
    }

    private const string ModelPrefix = "local-model: ";

    private static string Seconds(int? ms) => ((ms ?? 0) / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);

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
    public bool WasSentAfterCheck => Row.Decision is "sent-redacted" or "sent-after-consent" or "sent-overridden" or "sent-unscreened";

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
        Time = WhenText.Stamp(row.At, DateTime.Today);   // design 25, R11 (C11)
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

    /// <summary>Design 03, 5.8: a row of the daily automatic read carries a grey "自动" tag.</summary>
    public bool IsAuto => Row.Auto;

    public string AutoText => Localizer.Get("Privacy.Portal.Auto");

    /// <summary>Design 48, 4-8 (R2): a row of a read the student asked for in the chat carries a grey "对话" tag.</summary>
    public bool IsChat => Row.Chat;

    public string ChatText => Localizer.Get("Privacy.Portal.Chat");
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
        ReadTextClearCommand = new RelayCommand(() => ReadTextClearRequested?.Invoke(), () => HasReadText);
    }

    /// <summary>清空记录: the shell asks once more, then clears and refreshes.</summary>
    public RelayCommand PortalClearCommand { get; }

    // ---------- design 39, Z3: 清除读到的邮件和网页原文 ----------

    private Func<ReadTextInfo>? _loadReadText;
    private ReadTextInfo _readText = new(0, 0);

    public void AttachReadText(Func<ReadTextInfo> load) => _loadReadText = load;

    /// <summary>The shell asks once more (with the counts), then clears.</summary>
    public RelayCommand ReadTextClearCommand { get; private set; } = null!;

    public event Action? ReadTextClearRequested;

    public ReadTextInfo ReadText => _readText;

    /// <summary>R5: nothing to clear, nothing to press.</summary>
    public bool HasReadText => _readText.Any;

    /// <summary>The copy from before an upgrade, said for as long as there is one (pending line 2640).</summary>
    public UpgradeCopyNotice? Copy { get; set; }

    public string ReadTextNote => HasReadText ? string.Empty : Localizer.Get("Privacy.ClearRead.Empty");

    public void RefreshReadText()
    {
        try
        {
            _readText = _loadReadText?.Invoke() ?? new ReadTextInfo(0, 0);
        }
        catch (Exception)
        {
            _readText = new ReadTextInfo(0, 0);
        }

        OnPropertyChanged(nameof(ReadText));
        OnPropertyChanged(nameof(HasReadText));
        OnPropertyChanged(nameof(ReadTextNote));
        Copy?.Look();
        ReadTextClearCommand.RaiseCanExecuteChanged();
    }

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

    // ---------- the local-model check before the cloud (design 05, 5.5) ----------

    private Func<Task<OutboundCheckInfo>>? _readCheck;
    private Func<bool, string?>? _writeCheck;
    private OutboundCheckInfo _check = OutboundCheckInfo.Unsupported;
    private bool _applying;

    public void AttachModelCheck(Func<Task<OutboundCheckInfo>> read, Func<bool, string?> write)
    {
        _readCheck = read;
        _writeCheck = write;
    }

    public bool ShowModelCheck => _check.Supported;

    /// <summary>The tick: clicking saves at once (no save button).</summary>
    public bool ModelCheckOn
    {
        get => _check.On;
        set
        {
            if (_applying || value == _check.On || _writeCheck is null) return;
            var failure = _writeCheck(value);
            if (failure is not null)
            {
                Message = failure;
                OnPropertyChanged(nameof(ModelCheckOn)); // back to what it was
                return;
            }

            Message = string.Empty;
            ApplyModelCheck(_check with { On = value, ChosenByStudent = true });
            _ = ReadModelCheckAsync();
        }
    }

    public string ModelCheckState
    {
        get
        {
            var model = _check.Model is { } id && id.Contains(':') ? id[(id.IndexOf(':') + 1)..] : _check.Model ?? string.Empty;
            var state = !_check.On
                ? Localizer.Get(_check.ChosenByStudent ? "Privacy.ModelCheck.Off" : "Privacy.ModelCheck.AutoOff")
                : _check.ModelAvailable
                    ? string.Format(Localizer.Get("Privacy.ModelCheck.On"), model, _check.MaxChars)
                    : Localizer.Get("Privacy.ModelCheck.OnNoModel");
            return _check.CloudInUse ? state : state + " " + Localizer.Get("Privacy.ModelCheck.NoCloud");
        }
    }

    /// <summary>Shows a state read in the background (tests call it directly).</summary>
    public void ApplyModelCheck(OutboundCheckInfo info)
    {
        _applying = true;
        try
        {
            _check = info;
            OnPropertyChanged(nameof(ShowModelCheck));
            OnPropertyChanged(nameof(ModelCheckOn));
            OnPropertyChanged(nameof(ModelCheckState));
        }
        finally { _applying = false; }
    }

    /// <summary>Reading the state asks whether the local model answers, so it runs off the UI thread.</summary>
    public async Task ReadModelCheckAsync()
    {
        if (_readCheck is null) return;
        try
        {
            var info = await _readCheck().ConfigureAwait(true);
            ApplyModelCheck(info);
        }
        catch (Exception)
        {
            // the tick keeps its last state
        }
    }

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
            _loadError = Localizer.Reason(ex);
        }

        Rebuild();
        RefreshPortal();
    }

    /// <summary>Reads the portal access record again, newest first.</summary>
    public void RefreshPortal()
    {
        RefreshReadText();   // design 39, Z3: the row sits under the reading record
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
    /// <summary>The reason a record could not be read is in the language before (12-24): read again, in the new one.</summary>
    internal void ForgetSaid()
    {
        if (_loadError is not null) Refresh();
    }

    public void RefreshText()
    {
        Rebuild();
        RebuildPortal();
        OnPropertyChanged(nameof(ReadTextNote));
        Copy?.Reword();
        OnPropertyChanged(nameof(ModelCheckState));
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
