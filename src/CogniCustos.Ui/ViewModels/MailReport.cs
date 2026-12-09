using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 11, F10: one row of "这次读到的邮件": subject, sender and time, and what became of it.</summary>
public sealed class MailReportRow
{
    public MailReportRow(MailReadItem item, Action<string> open)
    {
        Item = item;
        OpenCommand = new RelayCommand(() => open(item.Key));
    }

    public MailReadItem Item { get; }
    public string Subject => Item.Subject;
    public string FromLine => MailText.Sender(Item.SenderName, Item.SenderAddress) + " · "
                              + (Item.SentAt is { } at ? MailText.When(at, DateTime.Now) : Localizer.Get("Mail.Sent.Unknown"))
                              + (Item.Attachments > 0 ? " · " + string.Format(Localizer.Get("Mail.Report.Attach"), Item.Attachments) : string.Empty);
    public string Verdict => Localizer.Get("Mail.Report.Verdict." + Item.Verdict);
    public bool IsCard => Item.Verdict == MailVerdict.Card;
    public bool IsNotCard => !IsCard;
    public RelayCommand OpenCommand { get; }
}

/// <summary>
/// Design 11, F10: the overlay listing the mails one read found, newest first (no sent time last), at most 50.
/// A row opens that mail's kept text above it; closing that comes back here.
/// </summary>
public sealed class MailReportViewModel : ObservableObject
{
    public const int MaxRows = 50;

    private bool _open;
    private MailReadResult? _read;
    private int _more;

    public MailReportViewModel() => CloseCommand = new RelayCommand(Close);

    public ObservableCollection<MailReportRow> Rows { get; } = [];

    public bool IsOpen
    {
        get => _open;
        private set => Set(ref _open, value);
    }

    public string Title => Localizer.Get("Mail.Report.Title");
    public string CloseText => Localizer.Get("Mail.View.Close");

    public string CountText => _read is { } r
        ? string.Format(Localizer.Get("Mail.Report.Count"), r.NewMails) + " · " + MailText.When(r.At, DateTime.Now)
        : string.Empty;

    public string SkippedText => _read is { AlreadyRead: > 0 } r ? string.Format(Localizer.Get("Mail.Report.Skipped"), r.AlreadyRead) : string.Empty;
    public bool HasSkipped => SkippedText.Length > 0;
    public string MoreText => _more > 0 ? string.Format(Localizer.Get("Mail.Report.More"), _more) : string.Empty;
    public bool HasMore => _more > 0;
    public string EmptyText => Localizer.Get("Mail.Report.Empty");
    public bool IsEmpty => Rows.Count == 0;

    public RelayCommand CloseCommand { get; }

    public void Open(MailReadResult read, IReadOnlyList<MailReadItem> items, Action<string> openMail)
    {
        _read = read;
        var ordered = items.OrderBy(i => i.SentAt is null).ThenByDescending(i => i.SentAt).ToList();
        _more = Math.Max(0, ordered.Count - MaxRows);
        Rows.Clear();
        foreach (var item in ordered.Take(MaxRows)) Rows.Add(new MailReportRow(item, openMail));
        IsOpen = true;
        RefreshText();
    }

    public void Close() => IsOpen = false;

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Title), nameof(CloseText), nameof(CountText), nameof(SkippedText), nameof(HasSkipped),
                     nameof(MoreText), nameof(HasMore), nameof(EmptyText), nameof(IsEmpty) })
            OnPropertyChanged(name);
        var rows = Rows.ToList();
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
    }
}
