namespace CogniCustos.Ui.ViewModels;

// The school portal as the shell sees it (plan section 十.3). The UI project has no Core reference,
// so these are its own shapes: the sample's bridge maps Core's results onto them, and every sentence
// about them is written in the UI from Lang keys, never taken from Core text. No name here repeats a
// Core or Portal.Windows type name, because the bridge imports all three namespaces at once.

/// <summary>Step ② of the settings card.</summary>
public enum PortalLoginState { SignedOut, SignedIn, Expired }

/// <summary>
/// Why a read, a sign-in, a sign-out or a download did not end normally. Every value except
/// <see cref="None"/> has one sentence in Lang ("Portal.Error.{name}"); the UI never shows Core text.
/// </summary>
public enum PortalProblem
{
    None, NotAvailable, NoSeed, NotSignedIn, Expired, Offline, NotAllowed,
    PageNotRecognised, Partial, Busy, Cancelled, TooLarge, NotAFile, NoText, WindowOpen, Failed,

    /// <summary>Design 03, CS-3: a card cannot go back: its task is gone, or its deadline passed more than 7 days ago.</summary>
    TaskGone, TooLate,
}

/// <summary>The one button an error offers.</summary>
public enum PortalNextStep { None, SaveSeed, SignIn, Retry }

/// <summary>What the settings card draws. Read when the section opens, after every portal action and on a language switch.</summary>
/// <param name="Available">False when this data source has no portal.</param>
/// <param name="SavedSeed">The saved portal address; "" when none was saved.</param>
/// <param name="SuggestedSeed">Pre-fills the box when nothing is saved.</param>
/// <param name="SignedInAt">Local time of the sign-in, when signed in.</param>
/// <param name="HasBrowserData">The sign-in window's browser folder exists on this computer (so sign-out is offered after a restart too).</param>
/// <param name="LastReadAt">Local time of the last read that read at least one page.</param>
/// <param name="Busy">A read, sign-in, sign-out or download is running.</param>
public sealed record PortalStatusInfo(
    bool Available,
    string SavedSeed,
    string SuggestedSeed,
    PortalLoginState Login,
    DateTime? SignedInAt,
    bool HasBrowserData,
    DateTime? LastReadAt,
    int LastReadPages,
    bool Busy)
{
    public bool SeedSaved => SavedSeed.Length > 0;

    public static PortalStatusInfo NotWired { get; } =
        new(false, "", "", PortalLoginState.SignedOut, null, false, null, 0, false);
}

/// <summary>
/// How 登录门户 ended. <see cref="Rejected"/>: the portal's page still asked for a sign-in;
/// <see cref="Offline"/>: the check could not reach it; <see cref="NotConfirmed"/>: the check failed otherwise.
/// </summary>
public enum PortalSignInOutcome { SignedIn, Cancelled, Closed, NoCookies, WindowFailed, Unsupported, NoSeed, Busy, Rejected, Offline, NotConfirmed }

public sealed record PortalSignInResult(PortalSignInOutcome Outcome, DateTime? At = null);

/// <summary>
/// <see cref="ClearedAfterRestart"/>: signed out, but the browser folder was in use; it is deleted at the
/// next start. <see cref="WindowOpen"/>: refused while the sign-in window is open.
/// </summary>
public enum PortalSignOutOutcome { Cleared, ClearedAfterRestart, WindowOpen, NotAvailable }

public sealed record PortalSignOutResult(PortalSignOutOutcome Outcome);

/// <summary>Pages read so far in one read, and the most one read takes (96).</summary>
public sealed record PortalReadProgress(int PagesRead, int MaxPages)
{
    /// <summary><see cref="MaxPages"/> is how many pages there are, no longer the most one read takes.</summary>
    public bool Known { get; init; }
}

/// <summary>
/// One read in numbers; every sentence about it is written by the UI (F5). The counts are cards this
/// read staged; <see cref="AlreadyPending"/> counts the ones it found already waiting.
/// </summary>
/// <param name="ReadId">The read's id as text; "" when no read row was written.</param>
/// <param name="PagesMissed">Pages the read tried and could not read (a partial read).</param>
/// <param name="NewDeadlines">New deadlines and new dated events together ("新的截止").</param>
public sealed record PortalReadResult(
    string ReadId, DateTime At,
    int PagesRead, int MaxPages, int PagesMissed, int EventsFound,
    int NewDeadlines, int TimeChanged, int Files, int Gone, int Unchanged, int AlreadyPending,
    PortalProblem Problem, PortalNextStep Next)
{
    /// <summary>Cards that ask whether a task is done, because the portal says it is handed in (design 48, 4-7).</summary>
    public int Submitted { get; init; }

    public int Cards => NewDeadlines + TimeChanged + Files + Gone + Submitted;

    public bool HasNews => Cards > 0;

    /// <summary>The earliest and latest date among what this read recognised; null when it recognised nothing dated.</summary>
    public DateTime? DatesFrom { get; init; }

    public DateTime? DatesTo { get; init; }

    /// <summary>Design 03, C2 (PO3): what this read did not bring up: decided before, past the deadline, already submitted.</summary>
    public int Declined { get; init; }
    public int SkippedOverdue { get; init; }
    public int SkippedSubmitted { get; init; }

    /// <summary>Deadlines of courses the student did not choose (12-29).</summary>
    public int OtherCourses { get; init; }

    /// <summary>Pages one read's guard left out (12-29).</summary>
    public int PagesLeft { get; init; }

    /// <summary>Courses asked for that the portal does not show, and the ones it shows (12-29).</summary>
    public IReadOnlyList<string> CoursesNotFound { get; init; } = [];

    public IReadOnlyList<string> CoursesSeen { get; init; } = [];

    /// <summary>"Gone" cards held back because a page lost several at once (GN-5).</summary>
    public int GoneHeld { get; init; }

    public static PortalReadResult NotWired { get; } = new("", DateTime.MinValue, 0, ShellViewModel.PortalMaxPages, 0, 0,
        0, 0, 0, 0, 0, 0, PortalProblem.NotAvailable, PortalNextStep.None);
}

/// <summary>What a portal card is. <see cref="Mismatch"/>: a task of the student's with the same name and another date.
/// <see cref="Submitted"/>: handed in on the portal, the task still open (design 48, 4-7).</summary>
public enum PortalCardKind { NewDeadline, NewEvent, TimeChanged, File, Gone, Mismatch, Submitted }

/// <summary>Why a card is back (design 03, 5.1): one more line on it.</summary>
public enum PortalCardNote { None, DeclinedBefore, ExpiredBefore, RemovedBefore, KeptTimeBefore, ChangedAgain, BackOnPortal, TitleMatch, NotOnPortal, NewWhenPutBack }

public enum PortalSubmission { Unknown, NotSubmitted, Submitted }

/// <summary>What a card from the school portal draws; null on every other inbox row.</summary>
/// <param name="Title">Cleaned for display: no "is due", "closes", Moodle type word or course prefix.</param>
/// <param name="Course">The course code ("ABC101"), or null.</param>
/// <param name="Activity">"assignment", "test", "class" or null.</param>
/// <param name="Due">The (new) date.</param>
/// <param name="DueTime">"HH:mm" as the portal gave it, or null when it gave no time (for an event: the start).</param>
/// <param name="EndTime">"HH:mm" end of a dated event (a calendar entry), else null.</param>
/// <param name="OldDue">Time-changed cards only: the date before the change.</param>
/// <param name="OldTime">Time-changed calendar entries only: the old start; a task's old time of day is not stored anywhere.</param>
/// <param name="ReadId">The read that staged it; "" (and <paramref name="ReadAt"/> null) for cards staged before schema v13 or by the command line.</param>
/// <param name="CanConfirm">False when the dry run says confirming would fail (UI-20).</param>
public sealed record PortalCardInfo(
    PortalCardKind Kind,
    string Title,
    string? Course,
    string? Activity,
    DateTime? Due, string? DueTime, string? EndTime,
    DateTime? OldDue, string? OldTime,
    PortalSubmission Submission,
    string ReadId, DateTime? ReadAt,
    bool CanConfirm = true)
{
    /// <summary>Why the card is back (design 03, 5.1).</summary>
    public PortalCardNote Note { get; init; }

    /// <summary>The task's own due when it differs from both the portal's old and new value (TM-3).</summary>
    public DateTime? MineDue { get; init; }

    public string? MineTime { get; init; }
}

public enum PortalDownloadStage { Downloading, Reading, Adding }

/// <summary>The one button under a download that did not succeed.</summary>
public enum PortalDownloadAction { None, SignIn, Retry }

/// <summary>Where "下载并收录" stands: bytes while downloading, pages while reading.</summary>
public sealed record PortalDownloadProgress(PortalDownloadStage Stage, long Bytes, long? TotalBytes, int Page, int Pages);

public sealed record PortalDownloadResult(bool Ok, string? Name, int Pages, PortalProblem Problem)
{
    /// <summary>".pptx" when the file came down but no text could be read from it; else null.</summary>
    public string? Extension { get; init; }

    /// <summary>Where the file was saved (real portal check, 12-06); null when it was not.</summary>
    public string? SavedPath { get; init; }
}

/// <summary>One line of the portal access log (F8). Never page content.</summary>
/// <param name="Action">"read", "download", "sign-in" or "sign-out".</param>
/// <param name="Path">The path plus the query with its values masked, e.g. "/mod/assign/view.php?id=…".</param>
/// <param name="FileName">Downloads only.</param>
/// <param name="Result">"ok", "redirect", "needs-login", "http-error", "too-large", "not-allowed", "unreachable", "cancelled" or "failed".</param>
public sealed record PortalAccessRow(DateTime At, string Action, string Host, string Path, string? FileName, string Result, bool Auto = false,
    bool Chat = false);
