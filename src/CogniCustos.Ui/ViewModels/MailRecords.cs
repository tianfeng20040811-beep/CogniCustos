namespace CogniCustos.Ui.ViewModels;

// The mail records the interface sees (design 11, 6.5). The UI does not reference Core, so these are its own;
// the names differ from Core's because the bridge sees both.

/// <remarks>Account: design 44, a mail account read without Thunderbird.</remarks>
public enum MailSourceKind { Folder, Thunderbird, Account }

public enum MailCategory { Notice, Exam, Assignment, Admin, Event }

public enum MailTimeKind { None, Range, Start, Deadline }

/// <remarks>Same, Changed (design 48, 4-4): the calendar is like that already; the card that waited for the same entry got the new time.</remarks>
public enum MailVerdict { Card, Routine, Promo, Duplicate, Old, Past, Before, Same, Changed }

/// <summary>Design 48, 4-4: what a mail says happens to something: moved, called off, put off with no new time yet, another class link.</summary>
public enum MailChangeKind { Moved, CalledOff, PutOff, Link }

/// <summary>R5: an entry the mail may be about, as a button; <paramref name="Key"/> is the source's. An empty title: none of them.</summary>
public sealed record MailChangeChoice(string Key, string Title, DateTime? Date, string Start, string End, bool Picked);

/// <summary>The entry the card changes: when it was, and when it will be (the same for one called off and for another link).</summary>
public sealed record MailChangeEntry(string Title, DateTime? WasDate, string WasStart, string WasEnd, DateTime? Date, string Start, string End);

/// <summary>
/// Design 48, 4-4: the mail changes something. <paramref name="Entry"/>: the entry the card changes; null while it is something new, or only told.
/// <paramref name="Choices"/> (R5): the entries it may be about, and none of them.
/// </summary>
public sealed record MailChangeInfo(MailChangeKind Kind, MailChangeEntry? Entry, IReadOnlyList<MailChangeChoice> Choices)
{
    public bool Settled => Entry is not null;

    /// <summary>The student has not said which one yet: nothing can be confirmed.</summary>
    public bool Asks => Choices.Count > 0 && !Choices.Any(c => c.Picked);
}

/// <summary>Design 11, F10: one mail newly read in a read, for "这次读到的邮件".</summary>
public sealed record MailReadItem(string Key, string Subject, string SenderName, string SenderAddress,
    DateTime? SentAt, MailVerdict Verdict, int Attachments)
{
    /// <summary>Design 48, 4-6 c: the student's own word this mail is under advertising for; null when the program put it there.</summary>
    public string? AdWord { get; init; }

    /// <summary>Design 48, 4-6 d.</summary>
    public MailDoubt Doubt { get; init; }

    /// <summary>Design 28, R25: set when the mail is from an important sender.</summary>
    public MailListedInfo? Listed { get; init; }

    /// <summary>Design 55, R19: the sender marked it important and it is not advertising (ruling ㉗).</summary>
    public bool SenderFlagged { get; init; }

    /// <summary>Design 55, R26: how many cloud-drive links it has; the report lists them after its files.</summary>
    public int CloudLinks { get; init; }
}

/// <summary>Design 28: the five categories of mail from important senders.</summary>
public enum MailTopic { Assignment, Exam, Change, Notice, Reply }

/// <summary>Design 28, 4: what became of a mail's card (ApprovalGate status); None: no card.</summary>
public enum MailCardState { None, Waiting, Confirmed, Dismissed, Undone }

/// <summary>Design 28, R22: Ready (a summary), Waiting (not written yet), None (could not be written), NoModel.</summary>
public enum MailSummaryState { Ready, Waiting, None, NoModel }

/// <summary>Design 28, R21, R22: one mail from an important sender: the entry it matched, its category, summary and extracted facts.</summary>
/// <remarks>AiOrder: design 39 Z6, the mail has a line giving an order to an AI; the row says it was ignored.</remarks>
public sealed record MailListedInfo(string Entry, MailTopic Topic, bool ByModel, string? Summary, MailSummaryState SummaryState,
    string? Date, string? Time, string? Place, IReadOnlyList<string> Links, IReadOnlyList<string> Attachments, MailCardState Card,
    bool AiOrder = false)
{
    /// <summary>The language the summary was written in ("zh", "en", "ms"); null when it is not known (design 49, 5-2 R9).</summary>
    public string? SummaryLanguage { get; init; }
}

/// <summary>Design 28, R1–R3: what adding an entry did.</summary>
public enum ImportantAddResult { Added, Full, Same, Bad, NotAvailable, NotRead }

/// <summary>Design 48, 4-6 b: what adding a sender whose mails are not read came to; Important: the entry is on the important list.</summary>
public enum NotReadAddResult { Added, Full, Same, Bad, Important, NotAvailable }

/// <summary>Design 48, 4-6 d: the small tag on a mail from an unknown sender: it may be an ad, or it asks to be careful. A guess, nothing more.</summary>
public enum MailDoubt { None, Ad, Suspicious }

/// <summary>Design 48, 4-6 c: what adding a word for advertising came to.</summary>
public enum AdWordAddResult { Added, Full, Same, Bad, NotAvailable }

/// <summary>Design 28, 4: a recent sender to pick from (not all ads, not on the list yet).</summary>
public sealed record MailRecentSender(string Name, string Address, int Count);

/// <summary>Design 28, R14: what one sorting round did; NoModel: there is no model on this computer.</summary>
public sealed record MailDigestInfo(int Total, int Done, int Summaries, bool NoModel);

/// <summary>Design 28, R26: one list entry with its mails since the start date (newest first, at most 30; More is the rest).</summary>
public sealed record MailSenderGroup(string Entry, DateTime Since, IReadOnlyList<MailSenderMail> Mails, int More);

/// <summary>Design 28, R26: one mail under its entry.</summary>
public sealed record MailSenderMail(string Key, string Subject, DateTime? SentAt, string SenderAddress, MailVerdict Verdict, MailListedInfo Listed)
{
    /// <summary>Design 55, R19: the sender marked it important and it is not advertising (ruling ㉗).</summary>
    public bool SenderFlagged { get; init; }
}

public enum MailProblem { None, NotAvailable, NotSetUp, FolderMissing, FolderEmpty, NoMailboxSelected, ThunderbirdMissing, Busy, Failed, BadFolder, OwnFolder, SignInFailed, ServerUnreachable, CertificateBad, PasswordMissing }

/// <summary>Design 44, 4.3: what went wrong in one place mail is read from, and which place (an account: the part after the @).</summary>
public sealed record MailPlaceProblem(MailProblem Problem, string Place);

public enum MailNextStep { None, OpenSettings, Retry }

/// <summary>
/// One mail card: what the mail said (subject, sender, sent time, preview, attachments, category: unchanged by edits)
/// and what the proposal now holds (date, times, place, the task's due: follows the student's edits, R23).
/// </summary>
public sealed record MailCardInfo(
    string Key, string Subject, string SenderName, string SenderAddress, DateTime? SentAt,
    MailSourceKind Source, string Mailbox, string Folder,
    string Preview, IReadOnlyList<string> Attachments,
    MailCategory Category, bool Important,
    bool HasEvent, DateTime? Date, string? Start, string? End, string? Place, DateTime? TaskDue,
    MailTimeKind TimeKind, string? FoundClock, string? Evidence, bool Edited,
    string ReadId, DateTime? ReadAt, bool AutoRead,
    bool CanConfirm = true)
{
    /// <summary>Design 28, R23: set when the mail is from an important sender.</summary>
    public MailListedInfo? Listed { get; init; }

    /// <summary>Design 48, 4-4: set when the mail moves something, calls it off or gives another class link.</summary>
    public MailChangeInfo? Change { get; init; }

    /// <summary>Something called off (or another link) with no entry to change: the card only tells it, 「知道了」 is its button.</summary>
    public bool TellsOnly => Change is { } c ? c is { Settled: false, Asks: false, Kind: not MailChangeKind.Moved } : DateFrom?.Kind == MailDateFromKind.InviteCancelled;

    /// <summary>Design 55, R15, R16: set when the date came from a file of the mail (an invitation, an attachment).</summary>
    public MailDateFromInfo? DateFrom { get; init; }

    /// <summary>Design 55, R19: the sender marked it important and it is not advertising (ruling ㉗).</summary>
    public bool SenderFlagged { get; init; }

    /// <summary>Design 55, R18: what the sender marked, at most three passages; empty for advertising (ruling ㉗).</summary>
    public IReadOnlyList<string> Marked { get; init; } = [];

    /// <summary>Design 48, 4-6 d.</summary>
    public MailDoubt Doubt { get; init; }
}

/// <summary>Design 55, R15, R16: where a mail card's date came from when a file of the mail gave it.</summary>
public enum MailDateFromKind
{
    Invite,
    InviteCancelled,
    InviteMany,
    File,
    FileMany,
}

/// <summary>
/// Design 55, R15, R16: the file the card's date came from (M14, M15, M16): its name, the page (0: a file without pages), how
/// many items (several are not filled in), in how many files, and whether the invitation repeats ("WEEKLY", "OTHER").
/// </summary>
public sealed record MailDateFromInfo(MailDateFromKind Kind, string File, int Count = 1, int Page = 0, int Files = 1,
    string? Repeats = null, bool ZoneUnknown = false)
{
    /// <summary>A repeat that had started: the date is its next time.</summary>
    public bool Next { get; init; }

    /// <summary>An all-day invitation over several days: the last one.</summary>
    public DateTime? Until { get; init; }
}

/// <summary>What one mail read did, as the status line and the settings page say it.</summary>
public sealed record MailReadResult(string ReadId, DateTime At, bool Automatic,
    int NewMails, int AlreadyRead, int Cards, int Routine, int Promo, int Unreadable, int LeftOut,
    bool Offline, MailProblem Problem, MailProblem OtherProblem, MailNextStep Next)
{
    /// <summary>Review T4 (12-07): mails read before and judged again by "check the last two weeks again".</summary>
    public int Rechecked { get; init; }

    /// <summary>Design 28: mails from important senders handled in this read.</summary>
    public int Listed { get; init; }

    /// <summary>Design 48, 4-6 b: mails passed over because their sender is on the "do not read" list.</summary>
    public int NotRead { get; init; }

    /// <summary>Design 44: every place with a problem, so two accounts that failed are both named; empty: the two properties above say it.</summary>
    public IReadOnlyList<MailPlaceProblem> Problems { get; init; } = [];

    /// <summary>Design 44, R2, R6: accounts with mails this read did not get to, and how many.</summary>
    public IReadOnlyList<(string Place, int Count)> Unfinished { get; init; } = [];

    public static MailReadResult NotWired { get; } = new("", DateTime.MinValue, false, 0, 0, 0, 0, 0, 0, 0,
        false, MailProblem.NotAvailable, MailProblem.None, MailNextStep.None);

    /// <summary>Which step a problem points to: settings for the set-up ones, try again for a failure.</summary>
    public static MailNextStep NextFor(MailProblem problem) => problem switch
    {
        MailProblem.NotSetUp or MailProblem.FolderMissing or MailProblem.FolderEmpty or MailProblem.NoMailboxSelected
            or MailProblem.ThunderbirdMissing or MailProblem.SignInFailed or MailProblem.PasswordMissing => MailNextStep.OpenSettings,
        MailProblem.Failed or MailProblem.ServerUnreachable => MailNextStep.Retry,
        _ => MailNextStep.None,
    };
}

/// <summary>How mail reading is set up, and the last read that finished.</summary>
public sealed record MailStatusInfo(bool Available,
    string FolderPath, string FolderName, int FolderFiles, MailProblem FolderProblem,
    bool ThunderbirdOn, int ThunderbirdFound, int ThunderbirdSelected,
    bool Busy, MailReadResult? LastRead, int WaitingFromLastRead)
{
    public bool FolderSet => FolderPath.Length > 0;

    /// <summary>Design 44: mail accounts a read goes to.</summary>
    public int Accounts { get; init; }

    public bool IsSetUp => FolderSet || (ThunderbirdOn && ThunderbirdSelected > 0) || Accounts > 0;

    public static MailStatusInfo NotWired { get; } = new(false, "", "", 0, MailProblem.None, false, 0, 0, false, null, 0);
}

/// <summary>The text the program read and kept for one mail; <see cref="Body"/> null: the kept text is gone.</summary>
public sealed record MailOriginal(string Key, string Subject, string SenderName, string SenderAddress,
    DateTime? SentAt, MailSourceKind Source, string Mailbox, string Folder,
    IReadOnlyList<string> Attachments, string? Body, bool WasHtml, bool Truncated)
{
    /// <summary>Design 55, R19: the sender marked it important and it is not advertising (ruling ㉗).</summary>
    public bool SenderFlagged { get; init; }

    /// <summary>Design 55, R18: what the sender marked, at most three passages; empty for advertising (ruling ㉗).</summary>
    public IReadOnlyList<string> Marked { get; init; } = [];

    /// <summary>Design 55, R26: how many cloud-drive links are listed above the text; the note under it says so (ruling ㊲).</summary>
    public int CloudLinks { get; init; }
}
