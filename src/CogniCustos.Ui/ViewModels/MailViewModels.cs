using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 48, 4-4 R5: one entry a mail may be about, as the card's button.</summary>
public sealed class MailChangeChoiceView(CardItem card, MailChangeChoice choice)
{
    public CardItem Card { get; } = card;

    public string Key => choice.Key;

    public bool Picked => choice.Picked;

    /// <summary>「Quiz 1（12月22日 周二 09:00–10:00）」; the last one is none of them, which adds the new time as something new when there is one.</summary>
    public string Text => choice.Title.Length == 0
        ? Localizer.Get(Card.Mail?.Change?.Kind == MailChangeKind.Moved ? "Mail.Change.Choice.New" : "Mail.Change.Choice.None")
        : InboxEntry.EntryTime(choice.Date, choice.Start, choice.End) is { Length: > 0 } when ? string.Format(Localizer.Get("Mail.Change.Choice"), choice.Title, when) : choice.Title;
}

/// <summary>The mail card's members of an inbox entry (design 11, 5.1, 5.3, 6.5). Every program-written word follows the language (R31).</summary>
public sealed partial class InboxEntry
{
    public MailCardInfo? Mail => Head.Mail;

    public bool IsMail => Head.Mail is not null;

    // design 48, 4-6 d: a small tag, why it is there, and 「不是」
    public bool HasDoubt => Head.Mail is { Doubt: not MailDoubt.None };
    public bool DoubtIsCareful => Head.Mail is { Doubt: MailDoubt.Suspicious };
    public string DoubtText => MailText.Doubt(Head.Mail?.Doubt ?? MailDoubt.None);
    public string DoubtWhy => MailText.DoubtWhy(Head.Mail?.Doubt ?? MailDoubt.None);

    /// <summary>Design 48, 4-6 b: the card offers 「以后不读这个发件人」.</summary>
    public bool CanStopReading { get; set; }

    /// <summary>
    /// Design 48, 4-6 e: where the card came from, for the choice above the list. An item found in a mail's file is mail; what was
    /// typed, pasted or read from a picture, and a study plan, are "chat".
    /// </summary>
    public string SourceKey => IsPortal ? "portal" : IsMail || Head.Origin is { FileName.Length: > 0 } ? "mail" : Head.FromWeb ? "web" : "chat";

    /// <summary>The tag is blue (a source, not an alarm) for the portal and for mail that is not an exam or a deadline (R17).</summary>
    public bool TagIsCalm => IsPortal || IsImage || Head.Mail is { Important: false };

    /// <summary>Design 07, F12: a pending entry from a picture.</summary>
    public bool IsImage => Head.Origin is not null;

    /// <summary>
    /// The date's basis and the checks it needs, one line each (13 px, amber); then what the entry overlaps (design 31, R8 and
    /// section 4: the basis lines first, the overlap lines after them, in the same style).
    /// </summary>
    public IReadOnlyList<string> Cautions => [.. ImageCautions.Of(Head.Origin), .. Head.TimeHints];

    public bool HasCautions => Cautions.Count > 0;   // C17: a typed task with no due date has none

    // ---------- the third and fourth lines ----------

    public string SenderText => Head.Mail is { } m ? MailText.Sender(m.SenderName, m.SenderAddress) : string.Empty;

    public string SentText => Head.Mail is { SentAt: { } at } ? MailText.When(at, DateTime.Now) : Localizer.Get("Mail.Sent.Unknown");

    public bool HasAttachments => Head.Mail is { Attachments.Count: > 0 };

    /// <summary>Design 55: the dialog lists this mail's files in their own part, so the facts leave the names out.</summary>
    public bool FilesListed { get; set; }

    public bool ShowsAttachmentNames => HasAttachments && !FilesListed;

    public string AttachmentText => Head.Mail is { } m
        ? m.Attachments.Count == 1 ? Localizer.Get("Mail.Attachments.One") : string.Format(Localizer.Get("Mail.Attachments.Many"), m.Attachments.Count)
        : string.Empty;

    /// <summary>"name · address · 昨天 16:20".</summary>
    public string MailFromLine => IsMail ? SenderText + " · " + SentText : string.Empty;

    /// <summary>Design 11, F13: "来自 名字" on the today page; the address when there is no name; nothing when neither.</summary>
    public string TodayFrom => Head.Mail is { } m && (m.SenderName.Length > 0 ? m.SenderName : m.SenderAddress) is { Length: > 0 } who
        ? string.Format(Localizer.Get("Mail.Today.From"), who)
        : string.Empty;

    public bool HasTodayFrom => TodayFrom.Length > 0;

    public string Preview => Head.Mail?.Preview ?? string.Empty;

    public bool HasPreview => Preview.Length > 0;

    /// <summary>What confirming does, or that it cannot be confirmed now.</summary>
    public string MailEffect => Head.Mail is not { } m ? string.Empty
        : m.Change is { Asks: true } ? Localizer.Get("Mail.Effect.Ask")
        : IsNotice ? Localizer.Get("Mail.Effect.Notice")
        : !m.CanConfirm ? Localizer.Get("Mail.Effect.Blocked")
        : TakesOff ? Localizer.Get("Mail.Effect.TakeOff")
        : m.Change is { Settled: true } ? Localizer.Get("Mail.Effect.Change")
        : m is { HasEvent: true, TaskDue: null } ? Localizer.Get("Mail.Effect.Event")   // an all-day invitation: no task with it
        : m.HasEvent ? Localizer.Get("Mail.Effect.Both")
        : Localizer.Get("Mail.Effect.Task");

    public bool HasMailEffect => IsMail;

    /// <summary>R22: at most one line saying what the program filled in by rule.</summary>
    public string? MailCaution => Head.Mail is not { } m ? null
        : m.Change is { } change && ChangeLine(change) is { } told ? told
        : m.Edited ? Localizer.Get("Mail.Caution.Edited")
        : m.DateFrom is { } given ? DateFromLine(given) + TimeTail(m, given)
        : !m.HasEvent && m.TaskDue is null ? Localizer.Get("Mail.Caution.NoDate")
        : m.TimeKind == MailTimeKind.Deadline && m.FoundClock is { } clock ? string.Format(Localizer.Get("Mail.Caution.DueClock"), clock)
        : m.TimeKind == MailTimeKind.Start ? Localizer.Get("Mail.Caution.EndAssumed")
        : m.TimeKind == MailTimeKind.None && !m.HasEvent && m.TaskDue is not null ? Localizer.Get("Mail.Caution.DateOnly")
        : null;

    public bool HasMailCaution => MailCaution is not null;

    // ---------- design 48, 4-4: a mail that changes something the calendar has ----------

    /// <summary>R6: confirming takes the entry off the calendar (to the archive).</summary>
    public bool TakesOff => Head.Mail?.Change is { Settled: true, Kind: MailChangeKind.CalledOff or MailChangeKind.PutOff };

    /// <summary>What the mail says, and the question when several entries come close; null once the student said it is something new.</summary>
    internal static string? ChangeLine(MailChangeInfo change)
    {
        if (change.Choices.Any(c => c.Picked) && !change.Settled) return null;
        var key = "Mail.Change." + change.Kind;
        return change.Entry is { } entry ? string.Format(Localizer.Get(key), entry.Title)
            : Localizer.Get(change.Choices.Count > 0 ? key + ".Ask" : key + ".None");
    }

    /// <summary>R5: the entries as buttons; the one picked is marked, and another can still be picked.</summary>
    public IReadOnlyList<MailChangeChoiceView> ChangeChoices => _changeChoices ??= Head.Mail?.Change?.Choices.Select(c => new MailChangeChoiceView(Head, c)).ToList() ?? [];

    private IReadOnlyList<MailChangeChoiceView>? _changeChoices;

    public bool HasChangeChoices => ChangeChoices.Count > 0;

    /// <summary>
    /// Design 55, R17: a card whose files hold several dated items (M16, or an invitation with several events) offers 「认日程」
    /// beside that line; the chat lists the items to pick from.
    /// </summary>
    public bool CanFindDates => Head.Mail is { Edited: false, DateFrom.Kind: MailDateFromKind.FileMany or MailDateFromKind.InviteMany };

    public string FindDatesText => Localizer.Get("MailFiles.FindDates");

    // ---------- design 55, R18, R19: what the sender marked (line E's rulings ㉗–㉚ of 12-17) ----------

    /// <summary>R19: a card that says 重要邮件 already gets no second tag; the line goes into 邮件信息 instead.</summary>
    private bool SaysImportant => Head.Mail is { Listed: null, Important: true };

    /// <summary>R19, M5: the small tag after the category, on a card that does not say 重要邮件.</summary>
    public bool HasFlagChip => Head.Mail is { SenderFlagged: true } && !SaysImportant;

    /// <summary>R19: the line in 邮件信息, on a card that says 重要邮件.</summary>
    public bool HasFlagLine => Head.Mail is { SenderFlagged: true } && SaysImportant;

    public string FlagText => Localizer.Get("Mail.Flag");

    /// <summary>R18, M6: the sender's marked passages, at the top of 邮件内容.</summary>
    public IReadOnlyList<string> MarkedLines => Head.Mail?.Marked ?? [];

    public bool HasMarked => MarkedLines.Count > 0;

    public string MarkedHeading => Localizer.Get("Mail.Marked");

    // ---------- the details dialog ----------

    public string SenderFull => SenderText;

    public string SentFull => Head.Mail is { SentAt: { } at }
        ? WhenText.Stamp(at, DateTime.Today)   // design 25, R11 (C11)
        : Localizer.Get("Mail.Sent.Unknown");

    public string SourceText => Head.Mail is { } m
        ? m.ReadAt is { } read
            ? string.Format(Localizer.Get("Mail.Source.ReadAt"), MailText.Source(m.Source, m.Mailbox, m.Folder),
                m.AutoRead ? string.Format(Localizer.Get("Mail.When.Auto"), MailText.When(read, DateTime.Now)) : MailText.When(read, DateTime.Now))
            : MailText.Source(m.Source, m.Mailbox, m.Folder)
        : string.Empty;

    /// <summary>Names joined, at most five, "and N in all" for more (design 55: the files themselves are in their own part).</summary>
    public string AttachmentsFull
    {
        get
        {
            if (Head.Mail is not { Attachments.Count: > 0 } m) return string.Empty;
            var separator = Localizer.Current.StartsWith("zh", StringComparison.Ordinal) ? "、" : ", ";
            var names = string.Join(separator, m.Attachments.Take(5));
            if (m.Attachments.Count > 5) names += " " + string.Format(Localizer.Get("Mail.Detail.AttachmentsMore"), m.Attachments.Count);
            return names;
        }
    }

    /// <summary>The words the date was read from: the mail's, or the attachment's line (design 55, R16).</summary>
    public string? EvidenceText => Head.Mail is { Evidence: { Length: > 0 } words } m
        ? string.Format(Localizer.Get(m.DateFrom is { Kind: MailDateFromKind.File } ? "Mail.Detail.Evidence.File" : "Mail.Detail.Evidence"), words)
        : null;

    /// <summary>
    /// Design 55 (M14, M15, M16): where the date came from when a file of the mail gave it. An invitation that repeats says only
    /// its first time went in (R15); a cancel says the calendar was not changed (4-4 is not in yet).
    /// </summary>
    internal static string DateFromLine(MailDateFromInfo given)
    {
        var line = given.Kind switch
        {
            MailDateFromKind.Invite => Localizer.Get(given.ZoneUnknown ? "Mail.Caution.Invite.Zone" : "Mail.Caution.Invite"),
            MailDateFromKind.InviteCancelled => Localizer.Get("Mail.Caution.Invite.Cancelled"),
            MailDateFromKind.File => given.Page > 0
                ? string.Format(Localizer.Get("Mail.Caution.File"), given.File, given.Page)
                : string.Format(Localizer.Get("Mail.Caution.File.NoPage"), given.File),
            _ => given.Files > 1
                ? string.Format(Localizer.Get("Mail.Caution.Files.Many"), given.Files, given.Count)
                : string.Format(Localizer.Get("Mail.Caution.File.Many"), given.File, given.Count),
        };
        var gap = Localizer.Current.StartsWith("zh", StringComparison.Ordinal) ? string.Empty : " ";
        if (given is { Kind: MailDateFromKind.Invite, Until: { } until }) line += gap + string.Format(Localizer.Get("Mail.Caution.Invite.Until"), MailText.Day(until));
        if (given is not { Kind: MailDateFromKind.Invite, Repeats: { } repeats }) return line;
        var again = Localizer.Get((repeats == "WEEKLY" ? "Mail.Caution.Invite.Weekly" : "Mail.Caution.Invite.Repeats") + (given.Next ? ".Next" : string.Empty));
        return line + gap + again;
    }

    /// <summary>
    /// Design 55, step 6 (window pass 12-17): a date an invitation or an attachment gave still says what the mail's own would
    /// (R22): only a start, so one hour is assumed; a due clock the task does not keep; no time of day, so no calendar entry.
    /// The words name no source, since the line before already does.
    /// </summary>
    internal static string TimeTail(MailCardInfo m, MailDateFromInfo given)
    {
        if (given.Kind is not (MailDateFromKind.Invite or MailDateFromKind.File)) return string.Empty;
        var tail = m.TimeKind == MailTimeKind.Deadline && m.FoundClock is { } clock ? string.Format(Localizer.Get("Mail.Caution.From.DueClock"), clock)
            : m.TimeKind == MailTimeKind.Start ? Localizer.Get("Mail.Caution.From.EndAssumed")
            : m.TimeKind == MailTimeKind.None && !m.HasEvent && m.TaskDue is not null ? Localizer.Get("Mail.Caution.From.DateOnly")
            : null;
        return tail is null ? string.Empty : (Localizer.Current.StartsWith("zh", StringComparison.Ordinal) ? string.Empty : " ") + tail;
    }

    public bool HasEvidence => EvidenceText is not null;

    public string WritesHeading => Localizer.Get("Mail.Detail.Writes");

    // ---------- design 54: the parts of the details that fold away, and the line each shows while folded ----------

    public string DetailsHeading => Localizer.Get("Fold.MailDetails");

    public string TextHeading => Localizer.Get("Fold.MailText");

    /// <summary>"name · address · 1 个附件": who it is from stays readable while the details are folded.</summary>
    public string DetailsSummary => HasAttachments ? SenderFull + " · " + AttachmentText : SenderFull;

    /// <summary>The words the date was taken from, else how the mail starts.</summary>
    public string TextSummary => Head.Mail is { Evidence: { Length: > 0 } words } ? words : Preview;

    /// <summary>The lines confirming really writes; a plain row has none, only where it came from.</summary>
    public bool HasWrites => HasDetails && !AsksIgnore && !string.IsNullOrWhiteSpace(Head.Heading) && !IsPlan;

    public bool HasPlainDetails => HasDetails && !AsksIgnore && !HasWrites;

    /// <summary>The dialog that asks whether to ignore it shows this entry: what confirming would write is left out there (real window 12-23, item 20).</summary>
    public bool AsksIgnore { get; init; }

    public string WritesSummary => Details.Count switch
    {
        0 => string.Empty,
        1 => Details[0],
        var n => string.Format(Localizer.Get("Fold.Writes.Many"), n, Details[0]),
    };

    /// <summary>R7: the preview in three pieces, the middle one being the words the date was taken from; then it is not said twice.</summary>
    public string PreviewBefore => PreviewCut.Before;

    public string PreviewWords => PreviewCut.Words;

    public string PreviewAfter => PreviewCut.After;

    public bool HasOwnEvidence => HasEvidence && PreviewWords.Length == 0;

    private (string Before, string Words, string After) PreviewCut
    {
        get
        {
            var text = MailText.WholeWords(Preview);
            var words = Head.Mail?.Evidence is { Length: > 0 } e ? System.Text.RegularExpressions.Regex.Replace(e, @"\s+", " ").Trim() : string.Empty;
            var at = words.Length == 0 ? -1 : text.IndexOf(words, StringComparison.OrdinalIgnoreCase);
            return at < 0 ? (text, string.Empty, string.Empty) : (text[..at], text.Substring(at, words.Length), text[(at + words.Length)..]);
        }
    }

    public string MailOpenText => Localizer.Get("Mail.Detail.Open");

    public string FromLabel => Localizer.Get("Mail.Detail.From");

    public string SentLabel => Localizer.Get("Mail.Detail.Sent");

    public string SourceLabel => Localizer.Get("Mail.Detail.Source");

    public string AttachmentsLabel => Localizer.Get("Mail.Detail.Attachments");

    // ---------- the words of a mail card, made here so a language switch rewords them ----------

    private static string MailTitle(MailCardInfo mail) =>
        string.IsNullOrWhiteSpace(mail.Subject) ? Localizer.Get("Mail.Subject.None") : mail.Subject;

    private static string MailTag(MailCardInfo mail) =>
        Localizer.Get(mail.Listed is not null ? "Mail.Tag.Listed" : mail.Important ? "Card.Tag.Mail" : "Mail.Tag.Normal"); // design 28, R23

    public static string MailCategoryText(MailCategory category) => Localizer.Get(category switch
    {
        MailCategory.Exam => "Mail.Category.Exam",
        MailCategory.Assignment => "Mail.Category.Assignment",
        MailCategory.Admin => "Mail.Category.Admin",
        MailCategory.Event => "Mail.Category.Event",
        _ => "Mail.Category.Notice",
    });

    /// <summary>Design 48, 4-4: when the entry was, drawn struck through before the new time; null when the time stays.</summary>
    private static string? MailOldTime(MailCardInfo mail) => mail.Change is { Kind: MailChangeKind.Moved, Entry: { } entry }
        && EntryTime(entry.WasDate, entry.WasStart, entry.WasEnd) is { Length: > 0 } was && was != EntryTime(entry.Date, entry.Start, entry.End) ? was : null;

    internal static string EntryTime(DateTime? date, string start, string end) => date is not { } day ? string.Empty
        : start.Length == 0 ? MailText.Day(day) : end.Length == 0 || end == start ? $"{MailText.Day(day)} {start}" : $"{MailText.Day(day)} {start}–{end}";

    /// <summary>
    /// The fact strip: "12/11 周五 09:00–11:00"; a deadline without an entry: "12/14 周一 截止"; nothing when the mail gave
    /// no date. Design 11 also had all-day entries here; under design 12, R13 a date without a time is a deadline only.
    /// </summary>
    private static string MailTime(MailCardInfo mail)
    {
        if (mail.Change?.Entry is { } entry) return EntryTime(entry.Date, entry.Start, entry.End);
        // which entry is not said yet, or nothing is written: no time of its own
        if (mail.TellsOnly || mail.Change is { Asks: true, Kind: not MailChangeKind.Moved }) return string.Empty;
        if (mail.HasEvent && mail.Date is { } date)
        {
            if (!string.IsNullOrWhiteSpace(mail.Start) && !string.IsNullOrWhiteSpace(mail.End)) return $"{MailText.Day(date)} {mail.Start}–{mail.End}";
            return $"{MailText.Day(date)} {Localizer.Get("Mail.AllDay")}";
        }

        if (mail.TaskDue is { } due)
        {
            var clock = mail.TimeKind == MailTimeKind.Deadline && !mail.Edited && mail.FoundClock is { } c ? $" {c}" : string.Empty;
            return string.Format(Localizer.Get("Mail.Due"), MailText.Day(due) + clock);
        }

        return string.Empty;
    }
}

/// <summary>The program's words about mail (design 11, 6.5).</summary>
public static class MailText
{
    /// <summary>Design 48, 4-6 d: the tag's word, and its sentence for the pointer.</summary>
    public static string Doubt(MailDoubt doubt) => doubt == MailDoubt.None ? string.Empty : Localizer.Get(doubt == MailDoubt.Ad ? "Mail.Doubt.Ad" : "Mail.Doubt.Suspicious");

    public static string DoubtWhy(MailDoubt doubt) => doubt == MailDoubt.None ? string.Empty : Localizer.Get(doubt == MailDoubt.Ad ? "Mail.Doubt.AdWhy" : "Mail.Doubt.SuspiciousWhy");

    /// <summary>
    /// Design 54, R7: a preview cut at its length limit ends at a whole sentence or word and says that it goes on; a shorter one,
    /// or one that ends its sentence, is left as it is.
    /// </summary>
    public static string WholeWords(string preview)
    {
        const int cutFrom = 150; // the readers keep at most 160
        var text = preview.TrimEnd();
        if (preview.Length < cutFrom || (preview.Length < 160 && text.Length > 0 && ".。!！?？".Contains(text[^1]))) return preview;
        var keep = text.Length * 6 / 10;
        var sentence = Math.Max(Math.Max(text.LastIndexOf(". ", StringComparison.Ordinal), text.LastIndexOf('。')),
            Math.Max(text.LastIndexOfAny(['！', '？']), Math.Max(text.LastIndexOf("! ", StringComparison.Ordinal), text.LastIndexOf("? ", StringComparison.Ordinal))));
        if (sentence >= keep) return text[..(sentence + 1)] + " …";
        var space = text.LastIndexOf(' ');
        return (space >= keep && text[^1] < 0x2E80 ? text[..space] : text) + " …";
    }

    /// <summary>"今天 14:05", "昨天 09:10", "11月28日 14:05"; the year only when R11 asks for it ("2025年11月28日 14:05"; C11).</summary>
    public static string When(DateTime at, DateTime now) => PortalText.When(at, now);

    /// <summary>"12月11日 周五" / "Fri 11 Dec": the one date format (design 12, F16).</summary>
    public static string Day(DateTime date) => WhenText.Date(date);

    /// <summary>R9: the address always follows the name; neither: "sender not stated".</summary>
    public static string Sender(string name, string address)
    {
        if (name.Length > 0 && address.Length > 0) return $"{name} · {address}";
        if (address.Length > 0) return address;
        if (name.Length > 0) return name;
        return Localizer.Get("Mail.From.Unknown");
    }

    public static string Source(MailSourceKind kind, string mailbox, string folder) => kind switch
    {
        MailSourceKind.Thunderbird => string.Format(Localizer.Get("Mail.Source.Thunderbird"), mailbox, folder),
        MailSourceKind.Account => string.Format(Localizer.Get("Mail.Source.Account"), mailbox),
        _ => string.Format(Localizer.Get("Mail.Source.Folder"), mailbox),
    };

    /// <param name="place">Design 44: the account a problem is about; the others do not name one.</param>
    public static string Problem(MailProblem problem, string? place = null) =>
        string.Format(Localizer.Get("Mail.Error." + problem), string.IsNullOrEmpty(place) ? Localizer.Get("Mail.Account.Unnamed") : place);

    /// <summary>The status line after a read (5.2, S4–S8).</summary>
    public static string LastRead(MailReadResult read, DateTime now)
    {
        var when = read.Automatic ? string.Format(Localizer.Get("Mail.When.Auto"), When(read.At, now)) : When(read.At, now);
        if (read.Problem != MailProblem.None) return string.Format(Localizer.Get("Mail.Status.Failed"), when, Problems(read));
        // review T4 (12-07): a recheck says what it judged again, apart from the new mail, and that it looks at the newest 20 per folder
        var line = read.Rechecked > 0 ? string.Format(Localizer.Get("Mail.Status.Recheck"), when, read.NewMails, read.Rechecked, read.Cards)
            : read.Cards > 0 ? string.Format(Localizer.Get("Mail.Status.News"), when, read.NewMails, read.Cards)
            : read.NewMails > 0 ? string.Format(Localizer.Get("Mail.Status.NoneImportant"), when, read.NewMails)
            : string.Format(Localizer.Get("Mail.Status.NothingNew"), when);
        if (read.OtherProblem != MailProblem.None) line += " " + string.Format(Localizer.Get("Mail.Status.OtherSource"), Problems(read));
        if (read.Unreadable > 0) line += " " + string.Format(Localizer.Get("Mail.Status.Unreadable"), read.Unreadable);
        if (read.LeftOut > 0) line += " " + string.Format(Localizer.Get("Mail.Status.LeftOut"), read.LeftOut);
        if (read.NotRead > 0) line += " " + string.Format(Localizer.Get("Mail.Status.NotRead"), read.NotRead); // design 48, 4-6 b
        foreach (var (place, count) in read.Unfinished) line += " " + string.Format(Localizer.Get("Mail.Status.Unfinished"), place, count);
        if (read.Offline) line += " " + Localizer.Get("Mail.Status.Offline");
        return line;
    }

    /// <summary>What went wrong in a read, a sentence per place (design 44: each account that failed is named).</summary>
    public static string Problems(MailReadResult read) => read.Problems.Count > 0
        ? string.Join(" ", read.Problems.Select(p => Problem(p.Problem, p.Place)).Distinct())
        : Problem(read.Problem != MailProblem.None ? read.Problem : read.OtherProblem);

    /// <summary>R27: "邮件 · 今天 14:05 读取 · 等你决定 3 条".</summary>
    public static string Batch(DateTime readAt, bool auto, int waiting, DateTime now) =>
        string.Format(Localizer.Get(auto ? "Mail.Batch.Auto" : "Mail.Batch"), When(readAt, now), waiting);
}

/// <summary>
/// The kept text of one mail, shown as it is (R26): plain, selectable text, no links, no pictures, no model. Two ways
/// out: the close button and a press on the backdrop (and Esc in the window). Design 55, R20: the words of a text,
/// calendar or mail file of a mail show here too; closing one opened from a mail's text goes back to that mail.
/// </summary>
public sealed class MailViewerViewModel : ObservableObject
{
    /// <summary>R20: at most this many characters of a file are shown.</summary>
    public const int FileChars = 100_000;

    private bool _open;
    private MailOriginal? _mail;
    private MailFileInfo? _file;
    private MailFileText? _fileText;
    private string? _fileFrom;
    private MailOriginal? _back;

    public MailViewerViewModel() => CloseCommand = new RelayCommand(Close);

    public bool IsOpen
    {
        get => _open;
        private set => Set(ref _open, value);
    }

    public RelayCommand CloseCommand { get; }

    /// <summary>The mail shown, or the mail whose file is shown with a way back; null when none.</summary>
    public MailOriginal? Mail => _file is null ? _mail : _back;

    /// <summary>A file's words are shown, not a mail's.</summary>
    public bool IsFile => _file is not null;

    public bool ShowsMail => _file is null;

    public string Title => Localizer.Get(IsFile ? "MailFiles.View.Title" : "Mail.View.Title");

    public string CloseText => Localizer.Get("Mail.View.Close");

    public string Subject => _file is { } f ? f.Name
        : _mail is null ? string.Empty
        : string.IsNullOrWhiteSpace(_mail.Subject) ? Localizer.Get("Mail.Subject.None") : _mail.Subject;

    public string SenderText => IsFile
        ? _fileFrom is { Length: > 0 } from ? string.Format(Localizer.Get("MailFiles.View.From"), from) : string.Empty
        : _mail is null ? string.Empty : MailText.Sender(_mail.SenderName, _mail.SenderAddress);

    public bool HasSenderText => SenderText.Length > 0;

    public string SentAndSource => _file is { } f ? MailFileWords.Kind(f.Kind) + " · " + MailFileWords.Size(f.Bytes)
        : _mail is null ? string.Empty
        : (_mail.SentAt is { } at ? WhenText.Stamp(at, DateTime.Today) : Localizer.Get("Mail.Sent.Unknown"))   // R11 (C11)
          + " · " + MailText.Source(_mail.Source, _mail.Mailbox, _mail.Folder);

    public bool HasAttachments => !IsFile && _mail is { Attachments.Count: > 0 };

    /// <summary>The names, for a mail whose files were not listed (read before design 55); a listed one shows its files instead.</summary>
    public string AttachmentsLine => HasAttachments
        ? Localizer.Get("Mail.Detail.Attachments") + (Localizer.Current.StartsWith("zh", StringComparison.Ordinal) ? "：" : ": ")
          + string.Join(Localizer.Current.StartsWith("zh", StringComparison.Ordinal) ? "、" : ", ", _mail!.Attachments)
        : string.Empty;

    /// <summary>The kept text, or a note in its place when it is empty or gone.</summary>
    public string Body => _fileText is { } t ? t.Text.Trim().Length == 0 ? Localizer.Get("MailFiles.View.Empty") : t.Text
        : _mail is null ? string.Empty
        : _mail.Body is null ? Localizer.Get("Mail.View.Gone")
        : _mail.Body.Trim().Length == 0 ? Localizer.Get("Mail.View.Empty")
        : _mail.Body;

    public bool BodyIsNote => _fileText is { } t ? t.Text.Trim().Length == 0 : _mail is null || _mail.Body is null || _mail.Body.Trim().Length == 0;

    /// <summary>Design 55, R19: the sender marked this mail important (not advertising).</summary>
    public bool IsFlagged => ShowsMail && _mail is { SenderFlagged: true };

    public string FlagText => Localizer.Get("Mail.Flag");

    /// <summary>Design 55, R18: what the sender marked, above the text (ruling ㉚).</summary>
    public IReadOnlyList<string> MarkedLines => ShowsMail && _mail is { } m ? m.Marked : [];

    public bool HasMarked => MarkedLines.Count > 0;

    public string MarkedHeading => Localizer.Get("Mail.Marked");

    /// <summary>The most characters of a mail's text that are kept (the reader's own limit, 12-29).</summary>
    public const int BodyChars = 20000;

    /// <summary>What this text is and is not: never the whole mail; converted from HTML; cut short. A file: only that it was cut.</summary>
    public IReadOnlyList<string> Notes
    {
        get
        {
            if (_fileText is { } t) return t.Cut ? [string.Format(Localizer.Get("MailFiles.View.Cut"), FileChars)] : [];
            // design 55, R26 (ruling ㊲): with cloud-drive links listed above, "links are not included" would be wrong for them
            var notes = new List<string> { Localizer.Get(_mail is { CloudLinks: > 0 } ? "Mail.View.Note.Cloud" : "Mail.View.Note") };
            if (_mail is { WasHtml: true }) notes.Add(Localizer.Get("Mail.View.Html"));
            if (_mail is { Truncated: true }) notes.Add(string.Format(Localizer.Get("Mail.View.Truncated"), BodyChars));
            return notes;
        }
    }

    public void Open(MailOriginal mail)
    {
        _mail = mail;
        _file = null;
        _fileText = null;
        _back = null;
        RefreshText();
        IsOpen = true;
    }

    /// <summary>R20: a file's words; over a mail's text, closing it goes back to that mail.</summary>
    public void OpenFile(MailFileInfo file, MailFileText text, string? fromSubject)
    {
        _back = IsOpen && _file is null ? _mail : null;
        _file = file;
        _fileText = text;
        _fileFrom = fromSubject;
        RefreshText();
        IsOpen = true;
    }

    /// <summary>A file opened over a mail goes back to the mail; anything else closes.</summary>
    public void Close()
    {
        if (_file is not null && _back is not null)
        {
            _mail = _back;
            _back = null;
            _file = null;
            _fileText = null;
            RefreshText();
            return;
        }

        CloseAll();
    }

    /// <summary>Closes whatever is shown, without going back (the reader is opening under it).</summary>
    public void CloseAll()
    {
        _file = null;
        _fileText = null;
        _back = null;
        IsOpen = false;
    }

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Title), nameof(CloseText), nameof(Subject), nameof(SenderText), nameof(HasSenderText), nameof(SentAndSource),
                     nameof(HasAttachments), nameof(AttachmentsLine), nameof(Body), nameof(BodyIsNote), nameof(Notes), nameof(IsFile), nameof(ShowsMail), nameof(Mail),
                     nameof(IsFlagged), nameof(FlagText), nameof(MarkedLines), nameof(HasMarked), nameof(MarkedHeading) })
            OnPropertyChanged(name);
    }
}
