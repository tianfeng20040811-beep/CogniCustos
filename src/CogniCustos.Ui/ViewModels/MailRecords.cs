namespace CogniCustos.Ui.ViewModels;

// The mail records the interface sees (design 11, 6.5). The UI does not reference Core, so these are its own;
// the names differ from Core's because the bridge sees both.

public enum MailSourceKind { Folder, Thunderbird }

public enum MailCategory { Notice, Exam, Assignment, Admin, Event }

public enum MailTimeKind { None, Range, Start, Deadline }

public enum MailVerdict { Card, Routine, Promo, Duplicate, Old, Past }

/// <summary>Design 11, F10: one mail newly read in a read, for "这次读到的邮件".</summary>
public sealed record MailReadItem(string Key, string Subject, string SenderName, string SenderAddress,
    DateTime? SentAt, MailVerdict Verdict, int Attachments);

public enum MailProblem { None, NotAvailable, NotSetUp, FolderMissing, FolderEmpty, NoMailboxSelected, ThunderbirdMissing, Busy, Failed, BadFolder, OwnFolder }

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
    bool CanConfirm = true);

/// <summary>What one mail read did, as the status line and the settings page say it.</summary>
public sealed record MailReadResult(string ReadId, DateTime At, bool Automatic,
    int NewMails, int AlreadyRead, int Cards, int Routine, int Promo, int Unreadable, int LeftOut,
    bool Offline, MailProblem Problem, MailProblem OtherProblem, MailNextStep Next)
{
    /// <summary>Review T4 (12-07): mails read before and judged again by "check the last two weeks again".</summary>
    public int Rechecked { get; init; }

    public static MailReadResult NotWired { get; } = new("", DateTime.MinValue, false, 0, 0, 0, 0, 0, 0, 0,
        false, MailProblem.NotAvailable, MailProblem.None, MailNextStep.None);

    /// <summary>Which step a problem points to: settings for the set-up ones, try again for a failure.</summary>
    public static MailNextStep NextFor(MailProblem problem) => problem switch
    {
        MailProblem.NotSetUp or MailProblem.FolderMissing or MailProblem.FolderEmpty or MailProblem.NoMailboxSelected
            or MailProblem.ThunderbirdMissing => MailNextStep.OpenSettings,
        MailProblem.Failed => MailNextStep.Retry,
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

    public bool IsSetUp => FolderSet || (ThunderbirdOn && ThunderbirdSelected > 0);

    public static MailStatusInfo NotWired { get; } = new(false, "", "", 0, MailProblem.None, false, 0, 0, false, null, 0);
}

/// <summary>The text the program read and kept for one mail; <see cref="Body"/> null: the kept text is gone.</summary>
public sealed record MailOriginal(string Key, string Subject, string SenderName, string SenderAddress,
    DateTime? SentAt, MailSourceKind Source, string Mailbox, string Folder,
    IReadOnlyList<string> Attachments, string? Body, bool WasHtml, bool Truncated);
