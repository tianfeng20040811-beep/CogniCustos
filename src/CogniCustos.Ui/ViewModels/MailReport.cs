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

    // design 28, R25: a mail from an important sender has a small tag and two more lines
    public bool IsListed => Item.Listed is not null;
    public string ListedTag => Localizer.Get("Mail.Tag.Listed");
    public string TopicLine => Item.Listed is { } l ? MailListedText.TopicLine(l) : string.Empty;
    public string FactsLine => Item.Listed is { } l ? MailListedText.FactsLine(l) : string.Empty;

    // design 28, ruling 3: a mail that needs a reply can become one task proposal
    public bool IsReply => Item.Listed?.Topic == MailTopic.Reply;
    public MailReplyTask? ReplyTask { get; init; }
}

/// <summary>Design 28, ruling 3: 「记成任务」 on one mail; after a click it says where the proposal went, or why it did not.</summary>
public sealed class MailReplyTask : ObservableObject
{
    private readonly Func<string, string, string?> _propose;
    private string _state = string.Empty;

    public MailReplyTask(string key, string subject, Func<string, string, string?> propose)
    {
        Key = key;
        Subject = subject;
        _propose = propose;
        Command = new RelayCommand(Make, () => _state.Length == 0);
    }

    public string Key { get; }
    public string Subject { get; }
    public RelayCommand Command { get; }
    public string Text => Localizer.Get("Mail.Reply.MakeTask");
    public string State => _state;
    public bool HasState => _state.Length > 0;
    public bool CanMake => _state.Length == 0;

    public event Action? Made;

    private void Make()
    {
        var error = _propose(Key, string.Format(Localizer.Get("Mail.Reply.TaskTitle"), Subject));
        _state = error ?? Localizer.Get("Mail.Reply.Done");
        foreach (var name in new[] { nameof(State), nameof(HasState), nameof(CanMake) }) OnPropertyChanged(name);
        Command.RaiseCanExecuteChanged();
        if (error is null) Made?.Invoke();
    }
}

/// <summary>Design 28, R26: one mail under its entry in 「按发件人看」.</summary>
public sealed class MailSenderMailRow
{
    public MailSenderMailRow(MailSenderMail mail, Action<string> open)
    {
        Mail = mail;
        OpenCommand = new RelayCommand(() => open(mail.Key));
    }

    public MailSenderMail Mail { get; }
    public string Subject => Mail.Subject;
    public string FromLine => Mail.SenderAddress + " · " + (Mail.SentAt is { } at ? MailText.When(at, DateTime.Now) : Localizer.Get("Mail.Sent.Unknown"));
    public string TopicLine => MailListedText.TopicLine(Mail.Listed);
    public string FactsLine => MailListedText.FactsLine(Mail.Listed);
    public string State => MailListedText.CardState(Mail.Listed.Card, Mail.Verdict);
    public RelayCommand OpenCommand { get; }
    public string OpenText => Localizer.Get("Mail.Report.Open");
    public bool IsReply => Mail.Listed.Topic == MailTopic.Reply;
    public MailReplyTask? ReplyTask { get; init; }
}

/// <summary>Design 28, R26: one entry of the list and its mails; the head line is made by the program, empty categories left out.</summary>
public sealed class MailSenderGroupRow : ObservableObject
{
    private bool _expanded;

    public MailSenderGroupRow(MailSenderGroup group, Action<string> open, Func<string, string, MailReplyTask?>? reply = null)
    {
        Group = group;
        Mails = group.Mails.Select(m => new MailSenderMailRow(m, open)
            { ReplyTask = m.Listed.Topic == MailTopic.Reply ? reply?.Invoke(m.Key, m.Subject) : null }).ToList();
        ToggleCommand = new RelayCommand(() => Expanded = !Expanded);
    }

    public MailSenderGroup Group { get; }
    public IReadOnlyList<MailSenderMailRow> Mails { get; }
    public RelayCommand ToggleCommand { get; }

    public bool Expanded
    {
        get => _expanded;
        set => Set(ref _expanded, value);
    }

    public string Head
    {
        get
        {
            if (Group.Mails.Count == 0) return Group.Entry + Localizer.Get("Mail.Demo.Colon")
                                               + string.Format(Localizer.Get("Mail.BySender.NoMail"), Group.Since.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            var parts = Group.Mails.GroupBy(m => m.Listed.Topic).OrderBy(g => g.Key).Select(g =>
            {
                var cards = g.Count(m => m.Listed.Card == MailCardState.Waiting);
                return string.Format(Localizer.Get("Mail.BySender.Count"), MailListedText.Topic(g.Key), g.Count())
                       + (cards > 0 ? string.Format(Localizer.Get("Mail.BySender.Cards"), cards) : string.Empty);
            });
            return Group.Entry + Localizer.Get("Mail.Demo.Colon") + string.Join(" · ", parts);
        }
    }

    public string MoreText => Group.More > 0 ? string.Format(Localizer.Get("Mail.Report.More"), Group.More) : string.Empty;
    public bool HasMore => Group.More > 0;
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
    private bool _adsOpen;
    private bool _bySender;
    private Func<IReadOnlyList<MailSenderGroup>>? _groups;
    private Action<string>? _openMail;

    public MailReportViewModel()
    {
        CloseCommand = new RelayCommand(Close);
        ToggleAdsCommand = new RelayCommand(() => AdsOpen = !AdsOpen);
        ReadTabCommand = new RelayCommand(() => BySender = false);
        BySenderTabCommand = new RelayCommand(() => BySender = true);
    }

    public ObservableCollection<MailReportRow> Rows { get; } = [];

    /// <summary>Design 28, R24: the mails that look like ads, folded into the last row.</summary>
    public ObservableCollection<MailReportRow> AdRows { get; } = [];

    public RelayCommand ToggleAdsCommand { get; }
    public RelayCommand ReadTabCommand { get; }
    public RelayCommand BySenderTabCommand { get; }

    public bool AdsOpen
    {
        get => _adsOpen;
        set => Set(ref _adsOpen, value);
    }

    public bool HasAds => AdRows.Count > 0;
    public string AdsText => string.Format(Localizer.Get("Mail.Report.Ads"), AdRows.Count);
    public string AdsNote => Localizer.Get("Mail.Report.Ads.Note");

    /// <summary>Design 28, R26 (P2): the two tabs show only when there is a list.</summary>
    public ObservableCollection<MailSenderGroupRow> Groups { get; } = [];

    public bool ShowTabs { get; private set; }
    public string ReadTabText => Localizer.Get("Mail.Report.Tab.Read");
    public string BySenderTabText => Localizer.Get("Mail.Report.Tab.BySender");

    public bool BySender
    {
        get => _bySender;
        set
        {
            if (!Set(ref _bySender, value)) return;
            OnPropertyChanged(nameof(ShowRead));
            if (value) LoadGroups();
        }
    }

    public bool ShowRead => !_bySender;

    /// <summary>Design 28, ruling 3: how a reply task is proposed (the shell sets it); none means no button.</summary>
    public Func<string, string, string?>? ProposeReply { get; set; }

    /// <summary>A reply task was proposed: the shell reloads To confirm.</summary>
    public event Action? ReplyMade;

    private MailReplyTask? ReplyFor(string key, string subject)
    {
        if (ProposeReply is null) return null;
        var task = new MailReplyTask(key, subject, ProposeReply);
        task.Made += () => ReplyMade?.Invoke();
        return task;
    }

    /// <summary>Design 28, R26: where the by-sender groups come from (the shell sets it).</summary>
    public void UseGroups(Func<IReadOnlyList<MailSenderGroup>> groups, bool hasList)
    {
        _groups = groups;
        ShowTabs = hasList;
        OnPropertyChanged(nameof(ShowTabs));
        if (!hasList) BySender = false;
    }

    private void LoadGroups()
    {
        Groups.Clear();
        IReadOnlyList<MailSenderGroup> groups;
        try
        {
            groups = _groups?.Invoke() ?? [];
        }
        catch (Exception)
        {
            groups = [];
        }

        foreach (var group in groups) Groups.Add(new MailSenderGroupRow(group, _openMail ?? (_ => { }), ReplyFor));
    }

    public bool IsOpen
    {
        get => _open;
        private set => Set(ref _open, value);
    }

    public string Title => Localizer.Get("Mail.Report.Title");
    public string CloseText => Localizer.Get("Mail.View.Close");

    public string CountText => _read is { } r
        ? string.Format(Localizer.Get("Mail.Report.Count"), r.NewMails)
          + (r.Rechecked > 0 ? " · " + string.Format(Localizer.Get("Mail.Report.Rechecked"), r.Rechecked) : string.Empty)
          + " · " + MailText.When(r.At, DateTime.Now)
        : string.Empty;

    public string SkippedText => _read is { AlreadyRead: > 0 } r ? string.Format(Localizer.Get("Mail.Report.Skipped"), r.AlreadyRead) : string.Empty;
    public bool HasSkipped => SkippedText.Length > 0;
    public string MoreText => _more > 0 ? string.Format(Localizer.Get("Mail.Report.More"), _more) : string.Empty;
    public bool HasMore => _more > 0;
    public string EmptyText => Localizer.Get("Mail.Report.Empty");
    public bool IsEmpty => Rows.Count == 0 && AdRows.Count == 0;

    public RelayCommand CloseCommand { get; }

    public void Open(MailReadResult read, IReadOnlyList<MailReadItem> items, Action<string> openMail)
    {
        _read = read;
        _openMail = openMail;
        var ordered = items.OrderBy(i => i.SentAt is null).ThenByDescending(i => i.SentAt).ToList();
        _more = Math.Max(0, ordered.Count - MaxRows);
        Rows.Clear();
        AdRows.Clear();
        foreach (var item in ordered.Take(MaxRows))
            (item.Verdict == MailVerdict.Promo ? AdRows : Rows).Add(new MailReportRow(item, openMail)
                { ReplyTask = item.Listed?.Topic == MailTopic.Reply ? ReplyFor(item.Key, item.Subject) : null });
        AdsOpen = false;
        IsOpen = true;
        if (_bySender) LoadGroups();
        RefreshText();
    }

    public void Close() => IsOpen = false;

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Title), nameof(CloseText), nameof(CountText), nameof(SkippedText), nameof(HasSkipped),
                     nameof(MoreText), nameof(HasMore), nameof(EmptyText), nameof(IsEmpty), nameof(HasAds), nameof(AdsText), nameof(AdsNote),
                     nameof(ReadTabText), nameof(BySenderTabText) })
            OnPropertyChanged(name);
        foreach (var list in new[] { Rows, AdRows })
        {
            var rows = list.ToList();
            list.Clear();
            foreach (var row in rows) list.Add(row);
        }

        if (_bySender) LoadGroups();
    }
}
