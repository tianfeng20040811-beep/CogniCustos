using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>The mail card's members of an inbox entry (design 11, 5.1, 5.3, 6.5). Every program-written word follows the language (R31).</summary>
public sealed partial class InboxEntry
{
    public MailCardInfo? Mail => Head.Mail;

    public bool IsMail => Head.Mail is not null;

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
        : !m.CanConfirm ? Localizer.Get("Mail.Effect.Blocked")
        : m.HasEvent ? Localizer.Get("Mail.Effect.Both")
        : Localizer.Get("Mail.Effect.Task");

    public bool HasMailEffect => IsMail;

    /// <summary>R22: at most one line saying what the program filled in by rule.</summary>
    public string? MailCaution => Head.Mail is not { } m ? null
        : m.Edited ? Localizer.Get("Mail.Caution.Edited")
        : !m.HasEvent && m.TaskDue is null ? Localizer.Get("Mail.Caution.NoDate")
        : m.TimeKind == MailTimeKind.Deadline && m.FoundClock is { } clock ? string.Format(Localizer.Get("Mail.Caution.DueClock"), clock)
        : m.TimeKind == MailTimeKind.Start ? Localizer.Get("Mail.Caution.EndAssumed")
        : m.TimeKind == MailTimeKind.None && !m.HasEvent && m.TaskDue is not null ? Localizer.Get("Mail.Caution.DateOnly")
        : null;

    public bool HasMailCaution => MailCaution is not null;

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

    /// <summary>Names joined, at most five, "and N in all" for more, then "(names only, not downloaded)".</summary>
    public string AttachmentsFull
    {
        get
        {
            if (Head.Mail is not { Attachments.Count: > 0 } m) return string.Empty;
            var separator = Localizer.Current.StartsWith("zh", StringComparison.Ordinal) ? "、" : ", ";
            var names = string.Join(separator, m.Attachments.Take(5));
            if (m.Attachments.Count > 5) names += " " + string.Format(Localizer.Get("Mail.Detail.AttachmentsMore"), m.Attachments.Count);
            return Localizer.Current.StartsWith("zh", StringComparison.Ordinal)
                ? $"{names}（{Localizer.Get("Mail.Detail.AttachmentsNote")}）"
                : $"{names} ({Localizer.Get("Mail.Detail.AttachmentsNote")})";
        }
    }

    public string? EvidenceText => Head.Mail is { Evidence: { Length: > 0 } words } ? string.Format(Localizer.Get("Mail.Detail.Evidence"), words) : null;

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
    public bool HasWrites => HasDetails && !string.IsNullOrWhiteSpace(Head.Heading) && !IsPlan;

    public bool HasPlainDetails => HasDetails && !HasWrites;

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

    /// <summary>
    /// The fact strip: "12/11 周五 09:00–11:00"; a deadline without an entry: "12/14 周一 截止"; nothing when the mail gave
    /// no date. Design 11 also had all-day entries here; under design 12, R13 a date without a time is a deadline only.
    /// </summary>
    private static string MailTime(MailCardInfo mail)
    {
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

    public static string Source(MailSourceKind kind, string mailbox, string folder) => kind == MailSourceKind.Thunderbird
        ? string.Format(Localizer.Get("Mail.Source.Thunderbird"), mailbox, folder)
        : string.Format(Localizer.Get("Mail.Source.Folder"), mailbox);

    public static string Problem(MailProblem problem) => Localizer.Get("Mail.Error." + problem);

    /// <summary>The status line after a read (5.2, S4–S8).</summary>
    public static string LastRead(MailReadResult read, DateTime now)
    {
        var when = read.Automatic ? string.Format(Localizer.Get("Mail.When.Auto"), When(read.At, now)) : When(read.At, now);
        if (read.Problem != MailProblem.None)
            return string.Format(Localizer.Get("Mail.Status.Failed"), when, Problem(read.Problem));
        // review T4 (12-07): a recheck says what it judged again, apart from the new mail, and that it looks at the newest 20 per folder
        var line = read.Rechecked > 0 ? string.Format(Localizer.Get("Mail.Status.Recheck"), when, read.NewMails, read.Rechecked, read.Cards)
            : read.Cards > 0 ? string.Format(Localizer.Get("Mail.Status.News"), when, read.NewMails, read.Cards)
            : read.NewMails > 0 ? string.Format(Localizer.Get("Mail.Status.NoneImportant"), when, read.NewMails)
            : string.Format(Localizer.Get("Mail.Status.NothingNew"), when);
        if (read.OtherProblem != MailProblem.None) line += " " + string.Format(Localizer.Get("Mail.Status.OtherSource"), Problem(read.OtherProblem));
        if (read.Unreadable > 0) line += " " + string.Format(Localizer.Get("Mail.Status.Unreadable"), read.Unreadable);
        if (read.LeftOut > 0) line += " " + string.Format(Localizer.Get("Mail.Status.LeftOut"), read.LeftOut);
        if (read.Offline) line += " " + Localizer.Get("Mail.Status.Offline");
        return line;
    }

    /// <summary>R27: "邮件 · 今天 14:05 读取 · 等你决定 3 条".</summary>
    public static string Batch(DateTime readAt, bool auto, int waiting, DateTime now) =>
        string.Format(Localizer.Get(auto ? "Mail.Batch.Auto" : "Mail.Batch"), When(readAt, now), waiting);
}

/// <summary>
/// The kept text of one mail, shown as it is (R26): plain, selectable text, no links, no pictures, no model. Two ways
/// out: the close button and a press on the backdrop (and Esc in the window).
/// </summary>
public sealed class MailViewerViewModel : ObservableObject
{
    private bool _open;
    private MailOriginal? _mail;

    public MailViewerViewModel() => CloseCommand = new RelayCommand(Close);

    public bool IsOpen
    {
        get => _open;
        private set => Set(ref _open, value);
    }

    public RelayCommand CloseCommand { get; }

    public string Title => Localizer.Get("Mail.View.Title");

    public string CloseText => Localizer.Get("Mail.View.Close");

    public string Subject => _mail is null ? string.Empty
        : string.IsNullOrWhiteSpace(_mail.Subject) ? Localizer.Get("Mail.Subject.None") : _mail.Subject;

    public string SenderText => _mail is null ? string.Empty : MailText.Sender(_mail.SenderName, _mail.SenderAddress);

    public string SentAndSource => _mail is null ? string.Empty
        : (_mail.SentAt is { } at ? WhenText.Stamp(at, DateTime.Today) : Localizer.Get("Mail.Sent.Unknown"))   // R11 (C11)
          + " · " + MailText.Source(_mail.Source, _mail.Mailbox, _mail.Folder);

    public bool HasAttachments => _mail is { Attachments.Count: > 0 };

    public string AttachmentsLine => _mail is { Attachments.Count: > 0 } m
        ? Localizer.Get("Mail.Detail.Attachments") + "：" + string.Join(", ", m.Attachments) + $" ({Localizer.Get("Mail.Detail.AttachmentsNote")})"
        : string.Empty;

    /// <summary>The kept text, or a note in its place when it is empty or gone.</summary>
    public string Body => _mail is null ? string.Empty
        : _mail.Body is null ? Localizer.Get("Mail.View.Gone")
        : _mail.Body.Trim().Length == 0 ? Localizer.Get("Mail.View.Empty")
        : _mail.Body;

    public bool BodyIsNote => _mail is null || _mail.Body is null || _mail.Body.Trim().Length == 0;

    /// <summary>What this text is and is not: never the whole mail; converted from HTML; cut short.</summary>
    public IReadOnlyList<string> Notes
    {
        get
        {
            var notes = new List<string> { Localizer.Get("Mail.View.Note") };
            if (_mail is { WasHtml: true }) notes.Add(Localizer.Get("Mail.View.Html"));
            if (_mail is { Truncated: true }) notes.Add(string.Format(Localizer.Get("Mail.View.Truncated"), 4000));
            return notes;
        }
    }

    public void Open(MailOriginal mail)
    {
        _mail = mail;
        RefreshText();
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Title), nameof(CloseText), nameof(Subject), nameof(SenderText), nameof(SentAndSource),
                     nameof(HasAttachments), nameof(AttachmentsLine), nameof(Body), nameof(BodyIsNote), nameof(Notes) })
            OnPropertyChanged(name);
    }
}
