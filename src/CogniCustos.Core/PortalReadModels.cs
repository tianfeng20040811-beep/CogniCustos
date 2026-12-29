using CogniCustos.Contracts;

namespace CogniCustos.Core;

// The school portal's structured results (plan section 十.3, F5). The app writes every sentence about a
// read from these values; the text members on the older types (Summary, Notes, Detail) stay for the
// command-line tools only. No name here repeats a UI or Portal.Windows type name, because the sample's
// bridge imports all three namespaces at once.
//
// Values the log stores as text, shared with the bridge and the app's Lang keys:
// - request action: "read" | "download" | "sign-in" | "sign-out";
// - request result: "ok" | "redirect" | "needs-login" | "http-error" | "too-large" | "not-allowed" |
//   "unreachable" | "cancelled" | "failed";
// - card status: "submitted" | "not-submitted" (null when the portal did not say).

/// <summary>Whether the session can read the portal now (for the seed host).</summary>
public enum PortalSessionState { SignedOut, SignedIn, Expired }

/// <summary>What one request with the sign-in window's cookies found: the page itself, the sign-in form again, no answer, or something else.</summary>
public enum PortalSignInCheck { Valid, NeedsLogin, Unreachable, Failed }

/// <summary>Why a read did not end normally; <see cref="None"/> when it read and staged.</summary>
public enum PortalReadProblem
{
    None, NoSeed, BadSeed, NotSignedIn, Expired, Unreachable, NotAllowed,
    NothingRecognised, Partial, Busy, Cancelled, Failed,
}

/// <summary>
/// What went wrong with one request, or with the refusal made before it. <see cref="RequestLimit"/>: the
/// read had already sent its 240 requests, so this one was not sent.
/// </summary>
public enum PortalFetchProblem
{
    None, BadAddress, NotAllowed, InsecureRedirect, TooManyRedirects, NeedsLogin,
    HttpError, NotFound, TooLarge, Unreachable, Timeout, Cancelled, RequestLimit,
}

/// <summary>Which kind of card a staging pass made.</summary>
/// <summary>What a portal card is. <see cref="Mismatch"/>: a task of the student's with the same title and another date (LK-2).
/// <see cref="Submitted"/>: the portal says it is handed in and the task is still open (design 48, 4-7).</summary>
public enum PortalStagedKind { NewDeadline, NewEvent, TimeChanged, File, Gone, Mismatch, Submitted }

/// <summary>Why a card is back, said on the card (design 03, 5.1).</summary>
public enum PortalFlowNote { None, DeclinedBefore, ExpiredBefore, RemovedBefore, KeptTimeBefore, ChangedAgain, BackOnPortal, TitleMatch, NotOnPortal, NewWhenPutBack }

/// <summary>Why "download and add" on a file card did not finish; the card then stays pending.</summary>
public enum PortalFileProblem
{
    None, NotPending, NotAFileCard, Busy, Expired, Unreachable, NotAllowed, TooLarge,
    NotAFile, Empty, Unreadable, NoText, NoKnowledgeBase, Cancelled, Failed,
}

/// <summary>How one read runs. Whatever is asked, a read stays on the seed's site and stops at 96 pages and 240 requests.
/// <see cref="Trigger"/> is what started it, one of <see cref="PortalTrigger"/> (design 48, 4-8, R1).</summary>
public sealed record PortalScanOptions(
    IProgress<PortalCrawlProgress>? Progress = null,
    int MaxPages = PortalCrawler.DefaultMaxPages,
    string Trigger = PortalTrigger.Manual);

/// <summary>
/// Design 48, 4-8 (R1): what started a read, as the read record keeps it. Records written before hold "auto" or
/// "manual" and read as before; any other word reads as manual. Only "auto" is the daily read (R3).
/// </summary>
public static class PortalTrigger
{
    public const string Manual = "manual";
    public const string Auto = "auto";
    public const string Chat = "chat";

    public static string Known(string? trigger) => trigger == Auto ? Auto : trigger == Chat ? Chat : Manual;
}

/// <summary>Pages read and requests sent so far in one read.</summary>
/// <param name="MaxPages">The most pages this read takes; the pages it needs once <see cref="Known"/>.</param>
public sealed record PortalCrawlProgress(int PagesRead, int Requests, int MaxPages)
{
    /// <summary>The courses and the calendars are read, so how many pages there are is known.</summary>
    public bool Known { get; init; }
}

/// <summary>
/// One read in numbers. The card counts are cards this read staged; <see cref="AlreadyPending"/> counts
/// the ones it found already waiting, <see cref="Undated"/> the events it skipped for having no date.
/// </summary>
public sealed record PortalReadCounts(int NewDeadlines, int NewEvents, int TimeChanged, int Files, int Gone,
    int Unchanged, int AlreadyPending, int Undated)
{
    public static PortalReadCounts Zero { get; } = new(0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>Events the student said no to and that did not change (DM-3): no card.</summary>
    public int Declined { get; init; }

    /// <summary>New deadlines not offered: more than 7 days past (FL-2), already submitted (FL-3).</summary>
    public int SkippedOverdue { get; init; }

    public int SkippedSubmitted { get; init; }

    /// <summary>Deadlines of courses the student did not choose (12-29): seen, not offered.</summary>
    public int OtherCourses { get; init; }

    /// <summary>Waiting new-deadline cards the portal took back (GN-8).</summary>
    public int Withdrawn { get; init; }

    /// <summary>"Gone" cards held back this time because a page lost several at once (GN-5).</summary>
    public int GoneHeld { get; init; }

    /// <summary>Cards that ask whether a task is done, because the portal says it is handed in (design 48, 4-7).</summary>
    public int Submitted { get; init; }

    public int Cards => NewDeadlines + NewEvents + TimeChanged + Files + Gone + Submitted;
}

/// <summary>A page that was not read: diagnostics for the command line and the read row, never shown in the app.</summary>
public sealed record PortalPageNote(string Url, PortalPageKind Kind, WebVerdict Verdict, PortalFetchProblem Problem, string Detail);

/// <summary>
/// One card a staging pass made, or found already waiting (<see cref="AlreadyPending"/>, so its facts can
/// be refreshed). Dates are "yyyy-MM-dd", times "HH:mm"; <see cref="Status"/> is Moodle's own words.
/// </summary>
/// <param name="DueTime">The deadline's time of day, or an event's start.</param>
/// <param name="EndTime">An event's end (a calendar entry); null for a deadline.</param>
/// <param name="OldDue">Time-changed cards: the matched row's date before the change.</param>
/// <param name="OldTime">Time-changed calendar entries: the old start (a task stores no time of day).</param>
public sealed record PortalStagedCard(Proposal Card, PortalStagedKind Kind, string Course, string Title,
    PortalEventKind? Activity, string? Due, string? DueTime, string? EndTime, string? OldDue, string? OldTime,
    string? Status, string? SourceUrl, bool AlreadyPending)
{
    /// <summary>The ledger row the card is about (portal_events.id).</summary>
    public long? EventId { get; init; }

    public PortalFlowNote Note { get; init; }

    /// <summary>The task's own due when it differs from both the portal's old and new value (TM-3).</summary>
    public string? MineDue { get; init; }

    public string? MineTime { get; init; }
}

/// <summary>
/// What the app needs to draw a portal card: one row per proposal in portal_cards. The title is cleaned
/// for display (<see cref="PortalDisplay"/>); <see cref="Status"/> is "submitted", "not-submitted" or null.
/// </summary>
public sealed record PortalCardFacts(string ProposalId, long ReadId, PortalStagedKind Kind, string Course, string Title,
    PortalEventKind? Activity, string? Due, string? DueTime, string? EndTime, string? OldDue, string? OldTime,
    string? Status, string? SourceUrl, DateTimeOffset UpdatedAt)
{
    public long? EventId { get; init; }

    public PortalFlowNote Note { get; init; }

    public string? MineDue { get; init; }

    public string? MineTime { get; init; }
}

/// <summary>
/// One request (or a refusal made before any request: <see cref="Status"/> 0) as a reader reports it to
/// the log. <see cref="Path"/> is <see cref="PortalDisplay.MaskedPath"/>; nothing of the page is kept.
/// </summary>
public sealed record PortalRequestRecord(DateTimeOffset At, string Action, string Host, string Path, string? FileName,
    int Status, string Result, long Bytes);

/// <summary>One read as the log keeps it.</summary>
public sealed record PortalReadRow(long Id, string SeedHost, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt,
    int PagesRead, int Requests, int EventsFound, PortalReadCounts Counts, PortalReadProblem Problem);

/// <summary>One line of the portal access log (F8). <see cref="ReadId"/> is null for downloads, sign-in and sign-out.</summary>
public sealed record PortalRequestRow(long Id, long? ReadId, DateTimeOffset At, string Action,
    string Host, string Path, string? FileName, int Status, string Result)
{
    /// <summary>Design 48, 4-8: what started the row's read (<see cref="PortalTrigger"/>); manual for a row of no read.</summary>
    public string Trigger { get; init; } = PortalTrigger.Manual;

    /// <summary>Design 03, 5.8: the row came from the daily automatic read (its read's trigger is "auto").</summary>
    public bool Auto => Trigger == PortalTrigger.Auto;

    /// <summary>Design 48, 4-8 (R2): the row came from a read the student asked for in the chat.</summary>
    public bool Chat => Trigger == PortalTrigger.Chat;
}

/// <summary>
/// The sign-in state for one host: signed out when the jar is empty or does not cover it; expired once a
/// read or a download met a sign-in page, until the next sign-in or sign-out.
/// </summary>
public sealed record PortalLoginStatus(PortalSessionState State, DateTimeOffset? SignedInAt, DateTimeOffset? ExpiredAt);

/// <summary>Where "download and add" stands. <see cref="Stage"/>: "download" (bytes), "read" (pages) or "import".</summary>
public sealed record PortalFileProgress(string Stage, long Bytes, long? TotalBytes, int Page, int Pages);

/// <summary>How "download and add" ended. <see cref="Detail"/> is for the command line and the log only, never the app.</summary>
public sealed record PortalFileOutcome(bool Ok, string? Name, int Pages, int Passages, PortalFileProblem Problem,
    string Detail)
{
    /// <summary>The file's extension (".pptx") when it was downloaded but had no text to read; else null.</summary>
    public string? Extension { get; init; }

    /// <summary>Where the file was saved, for "open the folder" (real portal check, 12-06); null when it failed.</summary>
    public string? SavedPath { get; init; }
}

/// <summary>A course page this read understood: its id, its short name, the activity numbers it lists (GN-3 ②).</summary>
public sealed record PortalCourseSeen(string CourseRef, string ShortName, IReadOnlySet<string> ActivityIds);

/// <summary>What one read understood: the events, the course pages, the month calendar pages.</summary>
public sealed record PortalExtraction(IReadOnlyList<PortalEvent> Events, IReadOnlyList<PortalCourseSeen> Courses,
    IReadOnlyList<PortalMonthGrid> Grids);

/// <summary>Why a decision on a portal card did not go through.</summary>
public enum PortalDecisionProblem { None, NotFound, NotWaiting, Blocked, TaskGone, TooLate, Failed }

/// <summary>A portal card the student did not take (design 03, 5.2).</summary>
public sealed record PortalSetAsideItem(string ProposalId, PortalStagedKind Kind, string Course, string Title, string? Due, string? DueTime,
    DateTimeOffset DecidedAt, string Reason, bool CanPutBack, PortalDecisionProblem WhyNot);

/// <summary>One recycle-bin entry: a card ("c:{proposal}") or the pages of one read ("p:{read}") (RB-1).</summary>
public sealed record PortalBinItem(string Id, bool IsPages, string Course, string Title, long ReadId, DateTimeOffset? ReadAt, int Pages,
    DateTimeOffset BinnedAt, bool CanRestore);

/// <summary>What one check moved, and whether the 30-day question is due (3.8).</summary>
public sealed record PortalSweepResult(int SetAside, int Binned, bool AskDue, int BinItems, DateTimeOffset? BinOldest, IReadOnlyList<string> BinIds)
{
    /// <summary>"Is it done?" cards whose task was ticked or removed since (design 48, 4-7): taken away.</summary>
    public int Answered { get; init; }
}

public sealed record PortalPurgeOutcome(bool Ok, int Items, int FilesLeft = 0);

/// <summary>The numbers in "what is kept on this computer" (5.4).</summary>
public sealed record PortalStoredCounts(int Waiting, int SetAside, int BinItems, int Pages);

/// <summary>How a decision on a portal card ended; <see cref="Detail"/> is for the command line only.</summary>
public sealed record PortalDecisionOutcome(bool Ok, PortalDecisionProblem Problem, string Detail);

/// <summary>Where course files go (real portal check, 12-06): a root, folders chosen per course, and the courses' names.</summary>
public sealed record PortalFolderSettings(string? Root, IReadOnlyDictionary<string, string> CourseFolders,
    IReadOnlyDictionary<string, string> CourseNames)
{
    /// <summary>The courses to read, as the student gave them (<see cref="PortalCourses"/>); none is every course.</summary>
    public IReadOnlyList<string> Only { get; init; } = [];
}
