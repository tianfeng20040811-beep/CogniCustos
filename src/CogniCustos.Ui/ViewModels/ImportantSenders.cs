using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 28, R21, R22: the words of a mail from an important sender, made here so a language switch rewords them.</summary>
public static class MailListedText
{
    public static string Topic(MailTopic topic) => Localizer.Get("Mail.Topic." + topic.ToString().ToLowerInvariant());

    /// <summary>R22: "作业和截止（按规则分的） · AI 摘要：…"; the summary's state when there is none.</summary>
    public static string TopicLine(MailListedInfo info)
    {
        var topic = Topic(info.Topic) + (info.ByModel ? string.Empty : Localizer.Get("Mail.Topic.ByRule.Paren"));
        var summary = info.SummaryState switch
        {
            MailSummaryState.Ready when info.Summary is { Length: > 0 } s => Localizer.Get("Mail.Sum.Label") + Localizer.Get("Mail.Demo.Colon") + s,
            MailSummaryState.NoModel => Localizer.Get("Mail.Sum.NoModel"),
            MailSummaryState.None => Localizer.Get("Mail.Sum.None"),
            _ => Localizer.Get("Mail.Sum.Waiting"),
        };
        // design 39 Z6 (12-10 ruling): one sentence after the summary when the mail had a line giving an order to an AI
        return topic + " · " + summary + (info.AiOrder ? " · " + Localizer.Get("Mail.Sum.AiNote") : string.Empty);
    }

    /// <summary>R21: the program's line, in a fixed order: date, time, place, links (3), attachments (3, "+N").</summary>
    public static string FactsLine(MailListedInfo info)
    {
        var parts = new List<string>();
        if (info.Date is { Length: > 0 } date) parts.Add(string.Format(Localizer.Get("Mail.Facts.Date"), date));
        if (info.Time is { Length: > 0 } time) parts.Add(string.Format(Localizer.Get("Mail.Facts.Time"), time));
        if (info.Place is { Length: > 0 } place) parts.Add(string.Format(Localizer.Get("Mail.Facts.Place"), place));
        if (info.Links.Count > 0) parts.Add(string.Format(Localizer.Get("Mail.Facts.Links"), string.Join(", ", info.Links.Take(3))));
        if (info.Attachments.Count > 0)
            parts.Add(string.Format(Localizer.Get("Mail.Facts.Attach"),
                string.Join(", ", info.Attachments.Take(3)) + (info.Attachments.Count > 3 ? $" +{info.Attachments.Count - 3}" : string.Empty)));
        return Localizer.Get("Mail.Facts.Label") + Localizer.Get("Mail.Demo.Colon")
               + (parts.Count == 0 ? Localizer.Get("Mail.Facts.None") : string.Join(" · ", parts));
    }

    public static string CardState(MailCardState state, MailVerdict verdict) => state switch
    {
        MailCardState.Waiting => Localizer.Get("Mail.State.Waiting"),
        MailCardState.Confirmed => Localizer.Get("Mail.State.Confirmed"),
        MailCardState.Dismissed => Localizer.Get("Mail.State.Dismissed"),
        _ => Localizer.Get("Mail.Report.Verdict." + verdict),
    };
}

/// <summary>Design 28, 4: one entry of the list, with 移除.</summary>
public sealed class ImportantEntryRow
{
    public ImportantEntryRow(string entry, Action<string> remove)
    {
        Entry = entry;
        RemoveCommand = new RelayCommand(() => remove(entry));
    }

    public string Entry { get; }
    public RelayCommand RemoveCommand { get; }
}

/// <summary>Design 28, 4: one recent sender to pick; 添加 adds the address.</summary>
public sealed class RecentSenderRow
{
    public RecentSenderRow(MailRecentSender sender, Action<string> add)
    {
        Sender = sender;
        AddCommand = new RelayCommand(() => add(sender.Address));
    }

    public MailRecentSender Sender { get; }
    public string Name => Sender.Name.Length > 0 ? Sender.Name : Sender.Address;
    public string Address => Sender.Address;
    public string CountText => string.Format(Localizer.Get("Mail.Imp.PickCount"), Sender.Count);
    public RelayCommand AddCommand { get; }
}

/// <summary>Design 28, 4: the 「重要发件人」 card on Settings › Mail reading.</summary>
public sealed class ImportantSendersViewModel : ObservableObject
{
    public const int MaxCandidates = 15;

    private IShellDataSource? _source;
    private string _input = string.Empty;
    private string _error = string.Empty;
    private string _since = string.Empty;
    private string _progress = string.Empty;

    public ImportantSendersViewModel()
    {
        AddCommand = new RelayCommand(() => Add(_input));
        SaveSinceCommand = new RelayCommand(SaveSince);
    }

    public ObservableCollection<ImportantEntryRow> Entries { get; } = [];
    public ObservableCollection<RecentSenderRow> Candidates { get; } = [];
    public RelayCommand AddCommand { get; }
    public RelayCommand SaveSinceCommand { get; }

    /// <summary>The input box: an address, a display name or @domain.</summary>
    public string Input
    {
        get => _input;
        set => Set(ref _input, value ?? string.Empty);
    }

    public string ErrorText => _error;
    public bool HasError => _error.Length > 0;
    public bool HasCandidates => Candidates.Count > 0;
    public bool HasEntries => Entries.Count > 0;
    public string CountText => $"{Entries.Count} / 20";

    /// <summary>R6: yyyy-MM-dd; empty until the first entry.</summary>
    public string Since
    {
        get => _since;
        set => Set(ref _since, value ?? string.Empty);
    }

    public string ProgressText => _progress;
    public bool HasProgress => _progress.Length > 0;

    /// <summary>Raised after the list changed (the report and the by-sender view follow).</summary>
    public event Action? Changed;

    public void Use(IShellDataSource source)
    {
        _source = source;
        Reload();
    }

    public void Reload()
    {
        if (_source is null) return;
        IReadOnlyList<string> list;
        IReadOnlyList<MailRecentSender> recent;
        DateTime? since;
        try
        {
            list = _source.ImportantSenders();
            since = _source.ImportantSince();
            recent = _source.RecentMailSenders(MaxCandidates * 2);
        }
        catch (Exception)
        {
            return;
        }

        Entries.Clear();
        foreach (var entry in list) Entries.Add(new ImportantEntryRow(entry, Remove));
        Candidates.Clear();
        foreach (var sender in recent.Where(s => !list.Any(e => string.Equals(e, s.Address, StringComparison.OrdinalIgnoreCase))).Take(MaxCandidates))
            Candidates.Add(new RecentSenderRow(sender, address => Add(address)));
        Since = since?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        foreach (var name in new[] { nameof(HasCandidates), nameof(HasEntries), nameof(CountText) }) OnPropertyChanged(name);
    }

    /// <summary>R1–R3; the message under the box says why an entry was not added.</summary>
    public ImportantAddResult Add(string raw)
    {
        var result = _source?.AddImportantSender(raw) ?? ImportantAddResult.NotAvailable;
        ShowError(result switch
        {
            ImportantAddResult.Full => Localizer.Get("Mail.Imp.Err.Full"),
            ImportantAddResult.Same => Localizer.Get("Mail.Imp.Err.Same"),
            ImportantAddResult.Bad => Localizer.Get("Mail.Imp.Err.Bad"),
            _ => string.Empty,
        });
        if (result == ImportantAddResult.Added)
        {
            if (string.Equals(raw, _input, StringComparison.Ordinal)) Input = string.Empty;
            Reload();
            Changed?.Invoke();
        }

        return result;
    }

    public void Remove(string entry)
    {
        if (_source?.RemoveImportantSender(entry) != true) return;
        ShowError(string.Empty);
        Reload();
        Changed?.Invoke();
    }

    /// <summary>R6: 180 days ago to today; anything else is refused with Mail.Imp.Err.Date.</summary>
    public void SaveSince()
    {
        var ok = DateTime.TryParseExact(_since.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                 && _source?.SetImportantSince(date) == true;
        ShowError(ok ? string.Empty : Localizer.Get("Mail.Imp.Err.Date"));
        if (ok) Changed?.Invoke();
    }

    public void ShowProgress(string text)
    {
        _progress = text;
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(HasProgress));
    }

    private void ShowError(string text)
    {
        _error = text;
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(HasError));
    }

    public void RefreshText()
    {
        if (_error.Length > 0) ShowError(string.Empty);
        OnPropertyChanged(nameof(CountText));
        var rows = Candidates.ToList();
        Candidates.Clear();
        foreach (var row in rows) Candidates.Add(row);
    }
}
