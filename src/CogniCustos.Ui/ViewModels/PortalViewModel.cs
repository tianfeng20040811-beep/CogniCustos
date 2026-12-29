using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Where one step of the portal card stands: its dot is ticked, filled or grey (plan section 十.3, UI-2).</summary>
public enum PortalStepState { Todo, Now, Done }

/// <summary>Which button of the portal card is the filled one. Never more than one at a time (UI-3).</summary>
public enum PortalPrimary { None, Save, SignIn, Read, GetWebView2 }

/// <summary>The dot in front of one step: a tick when done, the accent with its number when it is the student's turn.</summary>
public sealed class PortalStepDot : ObservableObject
{
    private PortalStepState _state;

    public PortalStepDot(int number) => Number = number.ToString(CultureInfo.InvariantCulture);

    public string Number { get; }

    public PortalStepState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            OnPropertyChanged(nameof(IsDone));
            OnPropertyChanged(nameof(IsNow));
            OnPropertyChanged(nameof(IsTodo));
        }
    }

    public bool IsDone => _state == PortalStepState.Done;

    public bool IsNow => _state == PortalStepState.Now;

    public bool IsTodo => _state == PortalStepState.Todo;
}

/// <summary>One number of a read's result: "2" + "新的截止".</summary>
public sealed record PortalCountBlock(string Number, string Label);

/// <summary>The portal's sentences, written in the UI from Lang keys (F5): no Core text reaches the screen.</summary>
public static class PortalText
{
    /// <summary>"今天 14:05", "昨天 09:10", or "11月28日 14:05" (design 25, R11; C11).</summary>
    public static string When(DateTime at) => When(at, DateTime.Now);

    public static string When(DateTime at, DateTime now)
    {
        var clock = at.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (at.Date == now.Date) return string.Format(Localizer.Get("Portal.When.Today"), clock);
        if (at.Date == now.Date.AddDays(-1)) return string.Format(Localizer.Get("Portal.When.Yesterday"), clock);
        return WhenText.Stamp(at, now);
    }

    /// <summary>The one sentence a problem gets ("Portal.Error.{name}"); empty for none.</summary>
    public static string Problem(PortalProblem problem) =>
        problem == PortalProblem.None ? string.Empty : Localizer.Get("Portal.Error." + problem);

    /// <summary>
    /// How "下载并收录" ended, when it did not succeed: one sentence and at most one button (01 section 4).
    /// The card stays waiting and nothing is in the knowledge base in every one of these.
    /// </summary>
    public static (string Sentence, PortalDownloadAction Action) DownloadProblem(PortalDownloadResult result) => result.Problem switch
    {
        PortalProblem.Expired or PortalProblem.NotSignedIn => (Localizer.Get("Portal.Download.Expired"), PortalDownloadAction.SignIn),
        PortalProblem.Offline => (Localizer.Get("Portal.Download.Offline"), PortalDownloadAction.Retry),
        PortalProblem.TooLarge => (Localizer.Get("Portal.Download.TooLarge"), PortalDownloadAction.None),
        PortalProblem.NoText => (result.Extension is { Length: > 0 } extension
            ? string.Format(Localizer.Get("Portal.Download.NoText"), extension)
            : Localizer.Get("Portal.Download.NoTextPlain"), PortalDownloadAction.None),
        PortalProblem.NotAFile => (Localizer.Get("Portal.Download.NotAFile"), PortalDownloadAction.None),
        PortalProblem.Cancelled => (Localizer.Get("Portal.Download.Cancelled"), PortalDownloadAction.None),
        // another read or download runs, or the address is not allowed yet: the portal's own sentence says so
        PortalProblem.Busy => (Localizer.Get("Portal.Error.Busy"), PortalDownloadAction.Retry),
        PortalProblem.NotAllowed => (Localizer.Get("Portal.Error.NotAllowed"), PortalDownloadAction.SignIn),
        _ => (Localizer.Get("Portal.Download.Failed"), PortalDownloadAction.Retry),
    };

    /// <summary>What a sign-in ended with; a throw (null) is "that did not work".</summary>
    public static string SignInKey(PortalSignInOutcome? outcome) => outcome switch
    {
        PortalSignInOutcome.SignedIn => "Portal.SignIn.Ok",
        PortalSignInOutcome.Cancelled => "Portal.SignIn.Cancelled",
        PortalSignInOutcome.Closed => "Portal.SignIn.Closed",
        PortalSignInOutcome.NoCookies => "Portal.SignIn.NoCookies",
        PortalSignInOutcome.WindowFailed => "Portal.SignIn.WindowFailed",
        PortalSignInOutcome.Unsupported => "Portal.SignIn.Unsupported",
        PortalSignInOutcome.NoSeed => "Portal.Error.NoSeed",
        PortalSignInOutcome.Busy => "Portal.Error.Busy",
        PortalSignInOutcome.Rejected => "Portal.SignIn.Rejected",
        PortalSignInOutcome.Offline => "Portal.SignIn.Offline",
        PortalSignInOutcome.NotConfirmed => "Portal.SignIn.NotConfirmed",
        _ => "Portal.Error.Failed",
    };

    /// <summary>What a sign-out ended with; a throw (null) is "that did not work".</summary>
    public static string SignOutKey(PortalSignOutOutcome? outcome) => outcome switch
    {
        PortalSignOutOutcome.Cleared => "Portal.SignOut.Done",
        PortalSignOutOutcome.ClearedAfterRestart => "Portal.SignOut.Later",
        PortalSignOutOutcome.WindowOpen => "Portal.Error.WindowOpen",
        PortalSignOutOutcome.NotAvailable => "Portal.Error.NotAvailable",
        _ => "Portal.Error.Failed",
    };

    /// <summary>The counts are shown for a read that ended normally or read only part of the pages.</summary>
    public static bool HasCounts(PortalReadResult result) => result.Problem is PortalProblem.None or PortalProblem.Partial;

    /// <summary>The items this read compared: those of the courses chosen (12-29).</summary>
    public static int Compared(PortalReadResult? result) => result is { } r ? Math.Max(0, r.EventsFound - r.OtherCourses) : 0;

    /// <summary>12-29: a course asked for that the portal does not show, with the courses it shows; "" when all were found.</summary>
    public static string NotFound(PortalReadResult? result) => result is { CoursesNotFound.Count: > 0 } r
        ? string.Format(Localizer.Get("Portal.NotFound"), string.Join(", ", r.CoursesNotFound), string.Join(", ", r.CoursesSeen))
        : string.Empty;

    /// <summary>What the Inbox's status line says when a read started there ends.</summary>
    public static string ReadDone(PortalReadResult result)
    {
        if (!HasCounts(result)) return Problem(result.Problem);
        var line = result.HasNews
            ? string.Format(Localizer.Get("Portal.Toast.News"), result.Cards)
            : string.Format(Localizer.Get("Portal.NoChange"), Compared(result));
        var gap = Localizer.Current == Localizer.Chinese ? string.Empty : " ";
        if (NotFound(result) is { Length: > 0 } missing) line += gap + missing;
        if (result.Problem != PortalProblem.Partial) return line;
        return line + gap + string.Format(Localizer.Get("Portal.Partial"), Math.Max(1, result.PagesMissed));
    }

    /// <summary>"学校门户 · 今天 14:05 读取 · 5 条" over the first card of one read.</summary>
    public static string Batch(DateTime readAt, int count) =>
        string.Format(Localizer.Get("Portal.Batch"), When(readAt), count);
}

/// <summary>
/// 学校门户 in the settings (plan section 十.3): three steps (address, sign-in, read) with one filled button at a
/// time, the read's progress with a cancel, its result as numbers, one sentence for any problem, what the
/// reader can and cannot do, and the way to its record. It only shows state and reports intent through
/// events; the shell does the work and hands back plain values (<see cref="PortalStatusInfo"/>,
/// <see cref="PortalReadResult"/>), which this card words from Lang keys.
/// </summary>
public sealed class PortalViewModel : ObservableObject
{
    /// <summary>The width of the read's progress bar.</summary>
    public const double BarWidth = 150;

    private PortalStatusInfo _status = PortalStatusInfo.NotWired;
    private bool _seedShown;
    private string _seed = string.Empty;
    private string? _seedMessage;
    private string? _actionKey;
    private bool _signingIn;
    private bool _signingOut;
    private bool _reading;
    private int _pagesRead;
    private int _maxPages = ShellViewModel.PortalMaxPages;
    private bool _pagesKnown;
    private PortalReadResult? _result;

    /// <summary>Where course files are saved, and a folder per course (real portal check, 12-06).</summary>
    public PortalFilesViewModel Files { get; } = new();

    public PortalViewModel()
    {
        SaveSeedCommand = new RelayCommand(() => SaveSeedRequested?.Invoke(Seed.Trim()));
        SignInCommand = new RelayCommand(() => SignInRequested?.Invoke());
        BringLoginToFrontCommand = new RelayCommand(() => BringLoginToFrontRequested?.Invoke());
        SignOutCommand = new RelayCommand(() => SignOutRequested?.Invoke());
        ReadCommand = new RelayCommand(() =>
        {
            Files.TakeOnly(); // courses typed and not saved yet count (12-29)
            ReadRequested?.Invoke();
        });
        CancelCommand = new RelayCommand(() => CancelRequested?.Invoke());
        SeeInboxCommand = new RelayCommand(() => SeeInboxRequested?.Invoke());
        ViewLogCommand = new RelayCommand(() => ViewLogRequested?.Invoke());
        GetWebView2Command = new RelayCommand(GetWebView2);
        CheckWebView2Command = new RelayCommand(() => CheckWebView2Requested?.Invoke());
        Update();
    }

    // ---------- what the student asks for; the shell answers ----------

    public event Action<string>? SaveSeedRequested;
    public event Action? SignInRequested;
    public event Action? SignOutRequested;
    public event Action? ReadRequested;
    public event Action? CancelRequested;
    public event Action? SeeInboxRequested;
    public event Action? ViewLogRequested;

    /// <summary>45's 1-2, R2: 去微软官网安装 WebView2; the shell opens the address in the default browser.</summary>
    public event Action<string>? OpenWebView2PageRequested;

    /// <summary>45's 1-2, R3: 装好了，重新检查; the shell looks for the runtime again and answers with <see cref="ShowWebView2Check"/>.</summary>
    public event Action? CheckWebView2Requested;

    /// <summary>The section was opened: the shell reads the status again.</summary>
    public event Action? RefreshRequested;

    public RelayCommand SaveSeedCommand { get; }
    public RelayCommand SignInCommand { get; }
    public RelayCommand SignOutCommand { get; }
    public RelayCommand ReadCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand SeeInboxCommand { get; }
    public RelayCommand ViewLogCommand { get; }
    public RelayCommand GetWebView2Command { get; }
    public RelayCommand CheckWebView2Command { get; }

    // ---------- the whole card ----------

    public PortalStatusInfo Status => _status;

    public bool Available => _status.Available;

    /// <summary>A source without a portal (the tests' fake ones): the card says so and every button is off.</summary>
    public bool NotAvailable => !_status.Available;

    /// <summary>A read, a sign-in, a sign-out or a download runs: nothing else starts meanwhile.</summary>
    public bool Busy => _status.Busy || _reading || _signingIn || _signingOut;

    public bool IsReading => _reading;

    public PortalStepDot Step1 { get; } = new(1);
    public PortalStepDot Step2 { get; } = new(2);
    public PortalStepDot Step3 { get; } = new(3);

    /// <summary>
    /// The one filled button: 保存 without a saved address, 登录门户 / 重新登录 while not signed in (or when the
    /// last read asks for a sign-in), else 读取一次 / 再试一次; none while reading (取消 is outlined). When the sign-in is next
    /// and this computer has no WebView2, 去微软官网安装 WebView2 is the one (45's 1-2): 登录门户 cannot be pressed then.
    /// </summary>
    public PortalPrimary Primary
    {
        get
        {
            if (!Available || _reading) return PortalPrimary.None;
            if (!_status.SeedSaved || _result?.Next == PortalNextStep.SaveSeed) return PortalPrimary.Save;
            if (!IsSignedIn || _result?.Next == PortalNextStep.SignIn) return _webView2Missing ? PortalPrimary.GetWebView2 : PortalPrimary.SignIn;
            return PortalPrimary.Read;
        }
    }

    // ---------- step 1: the address ----------

    /// <summary>The portal address being typed ("https://…/my/").</summary>
    public string Seed
    {
        get => _seed;
        set
        {
            if (!Set(ref _seed, value ?? string.Empty)) return;
            _seedMessage = null;
            OnPropertyChanged(nameof(CanSave));
            OnPropertyChanged(nameof(ShowSaved));
            OnPropertyChanged(nameof(SeedMessage));
            OnPropertyChanged(nameof(HasSeedMessage));
        }
    }

    public bool CanSave => Available && !Busy && _seed.Trim().Length > 0;

    public bool SaveIsPrimary => Primary == PortalPrimary.Save;

    /// <summary>Green "已保存" while the box shows the saved address.</summary>
    public bool ShowSaved =>
        _status.SeedSaved && _seedMessage is null &&
        string.Equals(_seed.Trim(), _status.SavedSeed, StringComparison.OrdinalIgnoreCase);

    /// <summary>Why the address was not saved, as the source said it (one sentence).</summary>
    public string SeedMessage => _seedMessage ?? string.Empty;

    public bool HasSeedMessage => _seedMessage is not null;

    // ---------- step 2: signing in ----------

    public bool IsSignedIn => _status.Login == PortalLoginState.SignedIn;

    public bool IsExpired => _status.Login == PortalLoginState.Expired;

    /// <summary>未登录 / 已登录 · 今天 14:02 / 登录已过期.</summary>
    public string LoginText => _status.Login switch
    {
        PortalLoginState.SignedIn => _status.SignedInAt is { } at
            ? string.Format(Localizer.Get("Portal.State.SignedIn"), PortalText.When(at))
            : string.Format(Localizer.Get("Portal.State.SignedIn"), string.Empty).Trim(' ', '·'),
        PortalLoginState.Expired => Localizer.Get("Portal.State.Expired"),
        _ => Localizer.Get("Portal.State.SignedOut"),
    };

    /// <summary>登录门户 the first time, 重新登录 once a sign-in exists or expired.</summary>
    public string SignInLabel => Localizer.Get(_status.Login == PortalLoginState.SignedOut ? "Portal.SignIn" : "Portal.SignInAgain");

    public bool SignInIsPrimary => Primary == PortalPrimary.SignIn;

    /// <summary>Signing in needs a saved address, and the WebView2 Runtime for its window (45's 1-2, R3).</summary>
    public bool CanSignIn => Available && _status.SeedSaved && !Busy && !_webView2Missing;

    /// <summary>
    /// 退出并清除登录信息: while signed in or expired, and also after a restart while the sign-in window's
    /// browser folder is still on this computer.
    /// </summary>
    public bool ShowSignOut => Available && (_status.Login != PortalLoginState.SignedOut || _status.HasBrowserData);

    public bool CanSignOut => Available && !Busy;

    /// <summary>What the last sign-in or sign-out did, in one sentence.</summary>
    public string ActionMessage => _actionKey is null ? string.Empty : Localizer.Get(_actionKey);

    private bool _webView2Missing;
    private bool _webView2StillMissing;

    /// <summary>The page 去微软官网安装 WebView2 opens, shown when the pointer rests on it (45's 1-2, R2).</summary>
    public const string WebView2Page = "https://developer.microsoft.com/microsoft-edge/webview2/";

    public string WebView2PageAddress => WebView2Page;

    /// <summary>
    /// Design 24, R7, with 45's 1-2: the WebView2 Runtime is not on this computer. The card says so in one sentence, with
    /// 去微软官网安装 WebView2 and 装好了，重新检查 under it; 登录门户 cannot be pressed meanwhile.
    /// </summary>
    public bool WebView2Missing
    {
        get => _webView2Missing;
        set
        {
            if (!Set(ref _webView2Missing, value)) return;
            if (!value) _webView2StillMissing = false;
            Update();
        }
    }

    private long? _lastGetAt;

    /// <summary>
    /// 45's 1-2, R2: the official page in the default browser, at once. A second press within 1.5 seconds is the same press
    /// (53, row 11: a double click opens one page, not two).
    /// </summary>
    private void GetWebView2()
    {
        var now = Environment.TickCount64;
        if (_lastGetAt is { } last && now - last < 1500) return;
        _lastGetAt = now;
        OpenWebView2PageRequested?.Invoke(WebView2Page);
    }

    /// <summary>45's 1-2, R3: 装好了，重新检查 found nothing: 还是没找到 under the two buttons.</summary>
    public bool WebView2StillMissing => _webView2Missing && _webView2StillMissing;

    public bool GetWebView2IsPrimary => Primary == PortalPrimary.GetWebView2;

    /// <summary>Design 21, Y3: where the sign-in happens; not while it cannot happen (no WebView2, 45's 1-2).</summary>
    public bool ShowSignInWhere => Available && !_webView2Missing;

    /// <summary>
    /// 45's 1-2, R3: what 装好了，重新检查 found. Found: the sentence and the buttons go and 登录门户 can be pressed; a window that
    /// failed for want of the runtime is not brought up again then (its reason is gone).
    /// </summary>
    public void ShowWebView2Check(bool installed)
    {
        _webView2StillMissing = !installed;
        if (installed && _actionKey == "Portal.SignIn.WindowFailed") _actionKey = null;
        if (_webView2Missing == !installed) Update();
        else WebView2Missing = !installed;
    }

    /// <summary>
    /// The line under the buttons. A window that did not open because WebView2 is missing says nothing of its own: the sentence
    /// and the two buttons above say it (45's 1-2, R4).
    /// </summary>
    public bool HasActionMessage => _actionKey is not null && !_signingIn && !(_webView2Missing && _actionKey == "Portal.SignIn.WindowFailed");

    /// <summary>Design 21, Y3: while the sign-in window is open the waiting line is a link that brings it to the front.</summary>
    public bool ShowBringLoginToFront => _signingIn;

    public RelayCommand BringLoginToFrontCommand { get; }

    public event Action? BringLoginToFrontRequested;

    // ---------- step 3: reading ----------

    /// <summary>读取一次, or 再试一次 after the portal could not be reached or the read failed.</summary>
    public string ReadLabel => Localizer.Get(_result?.Next == PortalNextStep.Retry ? "Portal.Retry" : "Portal.ReadOnce");

    public bool ReadIsPrimary => Primary == PortalPrimary.Read;

    /// <summary>Reading needs a saved address and a sign-in.</summary>
    public bool CanRead => Available && _status.SeedSaved && IsSignedIn && !Busy;

    public bool ShowReadButton => !_reading;

    /// <summary>"上次读取：今天 14:05 · 读了 7 页", or "还没有读取过".</summary>
    public string LastReadText => _status.LastReadAt is { } at
        ? string.Format(Localizer.Get("Portal.LastRead"), PortalText.When(at), _status.LastReadPages)
        : Localizer.Get("Portal.NeverRead");

    /// <summary>"已读 5 页（最多 96 页）", and "已读 12 页，共 21 页" once the courses are read.</summary>
    public string ProgressText => string.Format(Localizer.Get(_pagesKnown ? "Portal.ProgressOf" : "Portal.Progress"), _pagesRead, _maxPages);

    public double ProgressWidth => _maxPages <= 0 ? 0 : BarWidth * Math.Clamp((double)_pagesRead / _maxPages, 0, 1);

    // ---------- the result of the last read ----------

    /// <summary>The non-zero numbers: "2 新的截止", "1 时间变了", "1 课件", "1 门户上不见了".</summary>
    public ObservableCollection<PortalCountBlock> Counts { get; } = [];

    public PortalReadResult? Result => _result;

    /// <summary>The row of numbers and the link to To confirm.</summary>
    public bool ShowResultRow => ShowCounts || ShowSeeInbox;

    public bool ShowCounts => !_reading && _result is { HasNews: true } r && PortalText.HasCounts(r);

    /// <summary>How many portal items wait in To confirm after this read (new ones and ones still waiting).</summary>
    private int Waiting => _result is { } r ? r.Cards + r.AlreadyPending : 0;

    public bool ShowSeeInbox => !_reading && _result is { } r && PortalText.HasCounts(r) && Waiting > 0;

    /// <summary>"去待确认看看（5）›".</summary>
    public string SeeInboxText => string.Format(Localizer.Get("Portal.SeeInbox"), Waiting);

    public bool ShowNoChange => !_reading && _result is { HasNews: false } r && PortalText.HasCounts(r);

    /// <summary>"没有新的变化，门户上的 6 项都和上次一样。"</summary>
    public string NoChangeText => string.Format(Localizer.Get("Portal.NoChange"), PortalText.Compared(_result));

    public bool ShowPartial => !_reading && _result is { Problem: PortalProblem.Partial };

    /// <summary>"另有 2 项还在待确认。": cards an earlier read staged that still wait, reported apart from the new ones.</summary>
    public bool ShowStillWaiting => !_reading && _result is { AlreadyPending: > 0 } r && PortalText.HasCounts(r);

    public string StillWaitingText => string.Format(Localizer.Get("Portal.StillWaiting"), _result?.AlreadyPending ?? 0);

    /// <summary>"读到的日期：12月5日 周六 至 12月15日 周二": the span of the dates this read recognised (when the items are set; R10, C11).</summary>
    public bool ShowRange => !_reading && _result is { DatesFrom: not null, DatesTo: not null } r && PortalText.HasCounts(r);

    public string RangeText => _result is { DatesFrom: { } from, DatesTo: { } to }
        ? string.Format(Localizer.Get("Portal.Range"), WhenText.Date(from), WhenText.Date(to))
        : string.Empty;

    /// <summary>Design 03, C2: "另有 2 项你没采用、1 项过了截止，这次没有提。" (only the parts that are not 0).</summary>
    public string SkippedText
    {
        get
        {
            if (_result is not { } r) return string.Empty;
            var parts = new List<string>();
            if (r.Declined > 0) parts.Add(string.Format(Localizer.Get("Portal.Skipped.Declined"), r.Declined));
            if (r.SkippedOverdue > 0) parts.Add(string.Format(Localizer.Get("Portal.Skipped.Overdue"), r.SkippedOverdue));
            if (r.SkippedSubmitted > 0) parts.Add(string.Format(Localizer.Get("Portal.Skipped.Submitted"), r.SkippedSubmitted));
            if (r.OtherCourses > 0) parts.Add(string.Format(Localizer.Get("Portal.Skipped.Elsewhere"), r.OtherCourses));
            return parts.Count == 0 ? string.Empty : string.Format(Localizer.Get("Portal.Skipped"), string.Join(Localizer.Get("Portal.Skipped.Join") is "," ? ", " : Localizer.Get("Portal.Skipped.Join"), parts));
        }
    }

    public bool ShowSkipped => !_reading && SkippedText.Length > 0;

    public string GoneHeldText => _result is { GoneHeld: > 0 } r ? string.Format(Localizer.Get("Portal.GoneHeld"), r.GoneHeld) : string.Empty;

    public bool ShowGoneHeld => !_reading && GoneHeldText.Length > 0;

    /// <summary>12-29: one read's guard was reached: how many pages are left, and what to do about it.</summary>
    public string LeftText => _result is { PagesLeft: > 0 } r ? string.Format(Localizer.Get("Portal.Left"), r.PagesLeft, r.MaxPages) : string.Empty;

    public bool ShowLeft => !_reading && LeftText.Length > 0;

    public string NotFoundText => PortalText.NotFound(_result);

    public bool ShowNotFound => !_reading && NotFoundText.Length > 0;

    /// <summary>"有 2 页没读到，结果可能不全。" next to the numbers.</summary>
    public string PartialText => string.Format(Localizer.Get("Portal.Partial"), Math.Max(1, _result?.PagesMissed ?? 0));

    /// <summary>One sentence when the read did not end normally; the one button it offers is the filled one above.</summary>
    public bool HasError => !_reading && _result is { } r && !PortalText.HasCounts(r);

    public string ErrorText => HasError ? PortalText.Problem(_result!.Problem) : string.Empty;

    // ---------- what the shell reports ----------

    /// <summary>
    /// What the source says now. The box is filled once from it (the saved address, or the suggested one
    /// when nothing is saved); after that it keeps what the student typed.
    /// </summary>
    public void ShowStatus(PortalStatusInfo status)
    {
        _status = status ?? PortalStatusInfo.NotWired;
        if (!_seedShown && _status.Available)
        {
            _seedShown = true;
            _seed = _status.SeedSaved ? _status.SavedSeed : _status.SuggestedSeed;
        }

        Update();
    }

    /// <summary>The address was saved (failure null) or refused with one sentence.</summary>
    public void SeedSaved(string? failure, PortalStatusInfo status)
    {
        _status = status;
        if (failure is null)
        {
            _seedMessage = null;
            if (_status.SeedSaved) _seed = _status.SavedSeed;
            if (_result?.Next == PortalNextStep.SaveSeed) _result = null;
        }
        else
        {
            _seedMessage = failure;
        }

        Update();
    }

    public void BeginSignIn()
    {
        _signingIn = true;
        _actionKey = "Portal.SignIn.Waiting";
        Update();
    }

    /// <summary>The sign-in window closed; null when it threw.</summary>
    public void EndSignIn(PortalSignInResult? result, PortalStatusInfo status)
    {
        _signingIn = false;
        _status = status;
        _actionKey = PortalText.SignInKey(result?.Outcome);
        // what asked for a sign-in (an expired or refused read) is answered
        if (result?.Outcome == PortalSignInOutcome.SignedIn && _result?.Next == PortalNextStep.SignIn) _result = null;
        Update();
    }

    public void BeginSignOut()
    {
        _signingOut = true;
        Update();
    }

    /// <summary>The sign-out ended; null when it threw.</summary>
    public void EndSignOut(PortalSignOutResult? result, PortalStatusInfo status)
    {
        _signingOut = false;
        _status = status;
        _actionKey = PortalText.SignOutKey(result?.Outcome);
        Update();
    }

    public void BeginRead(int maxPages)
    {
        _reading = true;
        _pagesRead = 0;
        _maxPages = maxPages > 0 ? maxPages : ShellViewModel.PortalMaxPages;
        _pagesKnown = false;
        _result = null;
        _actionKey = null;
        Update();
    }

    /// <summary>Pages read so far; ignored once the read has ended (a late report).</summary>
    public void ReportProgress(PortalReadProgress progress)
    {
        if (!_reading) return;
        _pagesRead = Math.Max(0, progress.PagesRead);
        if (progress.MaxPages > 0) _maxPages = progress.MaxPages;
        _pagesKnown = progress.Known;
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(ProgressWidth));
    }

    public void ShowResult(PortalReadResult result, PortalStatusInfo status)
    {
        _reading = false;
        _result = result;
        _status = status;
        Update();
    }

    /// <summary>Back to the plain card for this status (the screenshot states start from here).</summary>
    public void Reset(PortalStatusInfo status)
    {
        _reading = false;
        _signingIn = false;
        _signingOut = false;
        _result = null;
        _actionKey = null;
        _seedMessage = null;
        _status = status;
        _seedShown = status.Available;
        _seed = status.SeedSaved ? status.SavedSeed : status.SuggestedSeed;
        Update();
    }

    /// <summary>Asked when the section opens, so the sign-in state and the last read are current.</summary>
    public void RequestRefresh() => RefreshRequested?.Invoke();

    /// <summary>The language changed: everything is worded again from the same state.</summary>
    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        _seedMessage = null;
        Files.ForgetSaid();
        Update();
    }

    public void RefreshText()
    {
        Update();
        Files.RefreshText();
    }

    private void Update()
    {
        Step1.State = _status.SeedSaved ? PortalStepState.Done : PortalStepState.Now;
        Step2.State = !_status.SeedSaved ? PortalStepState.Todo : IsSignedIn ? PortalStepState.Done : PortalStepState.Now;
        Step3.State = _status.SeedSaved && IsSignedIn ? PortalStepState.Now : PortalStepState.Todo;
        RebuildCounts();
        OnAllPropertiesChanged();
    }

    private void RebuildCounts()
    {
        Counts.Clear();
        if (_reading || _result is not { } r || !PortalText.HasCounts(r)) return;
        Add(r.NewDeadlines, "Portal.Count.New");
        Add(r.TimeChanged, "Portal.Count.Changed");
        Add(r.Files, "Portal.Count.Files");
        Add(r.Gone, "Portal.Count.Gone");
        Add(r.Submitted, "Portal.Count.Submitted");

        void Add(int number, string key)
        {
            // design 25, B19: a count of one takes the .One key where there is one ("1 new deadline")
            if (number > 0) Counts.Add(new PortalCountBlock(number.ToString(CultureInfo.InvariantCulture),
                Localizer.Get(number == 1 && Localizer.HasKey(key + ".One") ? key + ".One" : key)));
        }
    }
}
