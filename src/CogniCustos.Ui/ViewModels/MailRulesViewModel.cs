using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One list the student keeps under "what to leave out" in Settings › Mail reading: a box, the entries, and one step back.</summary>
public sealed class MailRuleList : ObservableObject
{
    private readonly Func<IReadOnlyList<string>> _read;
    private readonly Func<string, string> _add;
    private readonly Func<string, bool> _remove;
    private readonly string _name;
    private readonly int _max;
    private string _input = string.Empty;
    private string _error = string.Empty;
    private string _removed = string.Empty;

    /// <param name="name">What the keys of its texts start with.</param>
    /// <param name="add">Adds one entry; the reason when it was not added, as the end of a key ("Full"), else "".</param>
    public MailRuleList(string name, int max, Func<IReadOnlyList<string>> read, Func<string, string> add, Func<string, bool> remove)
    {
        (_name, _max, _read, _add, _remove) = (name, max, read, add, remove);
        AddCommand = new RelayCommand(AddTyped);
        PutBackCommand = new RelayCommand(() => { if (_removed.Length > 0) Add(_removed); });
    }

    public ObservableCollection<ImportantEntryRow> Entries { get; } = [];
    public RelayCommand AddCommand { get; }
    public RelayCommand PutBackCommand { get; }

    public string Title => Localizer.Get(_name + "Title");
    public string Note => Localizer.Get(_name + "Note");
    public string Placeholder => Localizer.Get(_name + "Placeholder");
    public string CountText => $"{Entries.Count} / {_max}";
    public bool HasEntries => Entries.Count > 0;

    public string Input
    {
        get => _input;
        set => Set(ref _input, value ?? string.Empty);
    }

    public string ErrorText => _error;
    public bool HasError => _error.Length > 0;
    public bool HasRemoved => _removed.Length > 0;
    public string RemovedText => HasRemoved ? string.Format(Localizer.Get("Mail.Rules.Removed"), _removed) : string.Empty;

    public event Action? Changed;

    /// <summary>One entry a line or between commas; what was not added is named and stays in the box.</summary>
    private void AddTyped()
    {
        var entries = _input.Split([',', ';', '，', '；', '、', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (entries.Count == 0) entries.Add(string.Empty);
        List<(string Entry, string Why)> not = [];
        foreach (var entry in entries)
            if (_add(entry) is { Length: > 0 } why && !(why == "Same" && entries.Count > 1)) not.Add((entry, why));
        Input = string.Join(", ", not.Select(n => n.Entry));
        _error = string.Join(' ', not.GroupBy(n => n.Why).Select(g => entries.Count == 1 ? Localizer.Get(_name + "Err." + g.Key)
            : string.Format(Localizer.Get("Mail.Rules.NotAdded"), string.Join(", ", g.Select(n => n.Entry)), Localizer.Get(_name + "Err." + g.Key))));
        _removed = string.Empty;
        Reload();
        Changed?.Invoke();
    }

    /// <summary>Adds one from outside the box; the sentence when it was not added, else null.</summary>
    public string? Add(string entry)
    {
        var why = _add(entry);
        if (why.Length == 0) _removed = string.Empty;
        Reload();
        Changed?.Invoke();
        return why.Length == 0 ? null : Localizer.Get(_name + "Err." + why);
    }

    private void Remove(string entry)
    {
        if (!_remove(entry)) return;
        (_removed, _error) = (entry, string.Empty);
        Reload();
        Changed?.Invoke();
    }

    public void Reload()
    {
        Entries.Clear();
        foreach (var entry in _read()) Entries.Add(new ImportantEntryRow(entry, Remove));
        RefreshText();
    }

    public void ForgetError()
    {
        _error = string.Empty;
        RefreshText();
    }

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Title), nameof(Note), nameof(Placeholder), nameof(CountText), nameof(HasEntries), nameof(ErrorText), nameof(HasError), nameof(HasRemoved), nameof(RemovedText) })
            OnPropertyChanged(name);
    }
}

/// <summary>Design 48, 4-6: the folded card 「不读的和当广告的」 in Settings › Mail reading.</summary>
public sealed class MailRulesViewModel : ObservableObject
{
    private IShellDataSource? _source;

    public MailRulesViewModel()
    {
        NotRead = new MailRuleList("Mail.NotRead.", 20, () => _source?.NotReadSenders() ?? [],
            raw => (_source?.AddNotReadSender(raw) ?? NotReadAddResult.NotAvailable) is var r && r == NotReadAddResult.Added ? "" : r == NotReadAddResult.NotAvailable ? "Bad" : r.ToString(),
            entry => _source?.RemoveNotReadSender(entry) == true);
        AdWords = new MailRuleList("Mail.AdWords.", 30, () => _source?.AdWords() ?? [],
            raw => (_source?.AddAdWord(raw) ?? AdWordAddResult.NotAvailable) is var r && r == AdWordAddResult.Added ? "" : r == AdWordAddResult.NotAvailable ? "Bad" : r.ToString(),
            word => _source?.RemoveAdWord(word) == true);
        Trusted = new MailRuleList("Mail.Trusted.", 100, () => _source?.TrustedMailSenders() ?? [],
            raw => _source?.TrustMailSender(raw) == true ? "" : "Bad",
            address => _source?.ForgetTrustedMailSender(address) == true);
        Lists = [NotRead, AdWords, Trusted];
        foreach (var list in Lists) list.Changed += () => { OnPropertyChanged(nameof(Summary)); Changed?.Invoke(); };
    }

    public MailRuleList NotRead { get; }

    /// <summary>4-6 c: the student's own words for advertising.</summary>
    public MailRuleList AdWords { get; }

    /// <summary>4-6 d: senders whose mail gets no tag; 「不是」 on a tag adds to it.</summary>
    public MailRuleList Trusted { get; }

    public IReadOnlyList<MailRuleList> Lists { get; }

    /// <summary>The line beside the folded heading: what is in it.</summary>
    public string Summary => string.Format(Localizer.Get("Mail.Rules.Summary"), NotRead.Entries.Count, AdWords.Entries.Count);

    public event Action? Changed;

    public void Use(IShellDataSource source)
    {
        _source = source;
        Reload();
    }

    public void Reload()
    {
        foreach (var list in Lists) list.Reload();
        OnPropertyChanged(nameof(Summary));
    }

    public void RefreshText()
    {
        foreach (var list in Lists) list.ForgetError();
        OnPropertyChanged(nameof(Summary));
    }
}
