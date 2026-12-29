using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One thing the student changed since: left where it is unless it is ticked (design 48, 4-3 R4).</summary>
public sealed class UndoChoice(UndoChanged thing, Action changed) : ObservableObject
{
    private bool _chosen;

    public int Key => thing.Key;

    /// <summary>The group had moved it, not added it: ticked, it is put back as it was.</summary>
    public bool Restores => thing.Restores;

    public bool Chosen
    {
        get => _chosen;
        set
        {
            if (Set(ref _chosen, value)) changed();
        }
    }

    /// <summary>"ABC123 讲座 · 3月2日 周二 15:00–16:00 · 改过" / "… · changed", "… · marked done".</summary>
    public string Text
    {
        get
        {
            var parts = new List<string> { thing.Title };
            if (thing.Day is { } day) parts.Add(thing.End is null ? WhenText.DateAndTime(day, thing.Start) : WhenText.Block(day, thing.Start, thing.End));
            parts.Add(Localizer.Get(thing.Done ? "Undo.Item.Done" : "Undo.Item.Changed"));
            return string.Join(" · ", parts);
        }
    }

    public void Reword() => OnPropertyChanged(nameof(Text));
}

/// <summary>
/// Design 48, 4-3 R7: 「撤销」 beside a confirmed group, wherever it stands: the line on the page after confirming, a card in the
/// conversation, the list under To confirm. The first press reads what would go and says it, with what the student changed since to
/// tick; the second does it. It stays open until it is answered: there may be a list to read, so no time runs out on it.
/// </summary>
public sealed class UndoGroupViewModel : ObservableObject
{
    private readonly Func<string, UndoFacts> _facts;
    private readonly Func<UndoGroupViewModel, IReadOnlyCollection<int>, Task> _undo;
    private ConfirmedGroup _group;
    private UndoFacts _now = UndoFacts.None;
    private bool _asking;
    private bool _busy;
    private Func<string>? _outcome;

    public UndoGroupViewModel(ConfirmedGroup group, Func<string, UndoFacts> facts, Func<UndoGroupViewModel, IReadOnlyCollection<int>, Task> undo)
    {
        _group = group;
        _facts = facts;
        _undo = undo;
        AskCommand = new RelayCommand(Ask);
        SureCommand = new RelayCommand(Sure);
        KeepCommand = new RelayCommand(() => Asking = false);
    }

    public string Reference => _group.Reference;

    public string Title => _group.OwnName && _group.Count > 0 ? StudyPlanText.Counted("Undo.Title.Named", _group.Count, _group.Title, _group.Count)
        : _group.Count > 1 ? string.Format(Localizer.Get("Undo.Title.More"), _group.Title, _group.Count)
        : _group.Title;

    /// <summary>「已确认：…」, the line that stays on the page until the student leaves it.</summary>
    public string JustText => string.Format(Localizer.Get("Undo.Just"), Title);

    /// <summary>In the list: when it was confirmed, and when it was taken back.</summary>
    public string When
    {
        get
        {
            var parts = new List<string>();
            if (_group.ConfirmedAt is { } at) parts.Add(string.Format(Localizer.Get("Undo.ConfirmedAt"), WhenText.Stamp(at, DateTime.Today)));
            if (_group.UndoneAt is { } undone) parts.Add(string.Format(Localizer.Get(_group.SomeLeft ? "Undo.UndoneAt.Some" : "Undo.UndoneAt"), WhenText.Stamp(undone, DateTime.Today)));
            return string.Join(" · ", parts);
        }
    }

    public RelayCommand AskCommand { get; }

    public RelayCommand SureCommand { get; }

    public RelayCommand KeepCommand { get; }

    /// <summary>「撤销」 is there: the group has a record, was not taken back, and the question is not open.</summary>
    public bool ShowAsk => _group.CanUndo && !_asking && !_busy;

    public bool Asking
    {
        get => _asking;
        private set
        {
            if (!Set(ref _asking, value)) return;
            OnPropertyChanged(nameof(ShowAsk));
            OnPropertyChanged(nameof(ShowQuestion));
        }
    }

    public bool ShowQuestion => _asking && !_busy;

    /// <summary>The undo is running (it may wait for a portal read to end).</summary>
    public bool Busy
    {
        get => _busy;
        private set
        {
            if (!Set(ref _busy, value)) return;
            OnPropertyChanged(nameof(ShowAsk));
            OnPropertyChanged(nameof(ShowQuestion));
        }
    }

    public ObservableCollection<UndoChoice> Changed { get; } = [];

    public bool HasChanged => Changed.Count > 0;

    private int Goes => _now.Undoes + Changed.Count(c => c.Chosen);

    /// <summary>How many of those that go were there before the group: they are put back as they were, not taken away.</summary>
    private int Back => _now.Restores + Changed.Count(c => c.Chosen && c.Restores);

    private int _wentBack;

    public bool CanSure => Goes > 0;

    /// <summary>「会撤掉 {0} 条，{1} 条你后来改过，留下」, counted again at every tick. A group that only moved something says 改回原来的样子:
    /// 撤掉 would read as if the entry itself went.</summary>
    public string Question
    {
        get
        {
            var stay = Changed.Count(c => !c.Chosen);
            return Goes == 0 ? Localizer.Get("Undo.AllChanged")
                : stay == 0 ? Worded("Undo.WillAll", Goes, Back, Goes)
                : Worded("Undo.Will", Goes, Back, Goes, stay);
        }
    }

    private static string Worded(string key, int count, int back, params object[] args) =>
        back == count ? StudyPlanText.Counted(key + ".Back", count, args)
        : back == 0 ? StudyPlanText.Counted(key, count, args)
        : StudyPlanText.Sentences([StudyPlanText.Counted(key, count, args), string.Format(Localizer.Get("Undo.SomeBack"), back)]);

    /// <summary>How it ended, or why nothing was done.</summary>
    public string Outcome => _outcome?.Invoke() ?? string.Empty;

    public bool HasOutcome => _outcome is not null;

    /// <summary>The group was read again: when it was taken back, whether it still can be.</summary>
    public void Show(ConfirmedGroup group)
    {
        _group = group;
        if (!group.CanUndo) Asking = false;
        foreach (var name in new[] { nameof(Title), nameof(JustText), nameof(When), nameof(ShowAsk) }) OnPropertyChanged(name);
    }

    public void Reword()
    {
        foreach (var choice in Changed) choice.Reword();
        foreach (var name in new[] { nameof(Title), nameof(JustText), nameof(When), nameof(Question), nameof(Outcome) }) OnPropertyChanged(name);
    }

    private void Ask()
    {
        Say(null);
        if (!Read())
        {
            Say(() => Localizer.Get("Undo.Nothing"));
            return;
        }

        Asking = true;
    }

    /// <summary>Reads what it would do now; what was ticked stays ticked. False when nothing of the group is left.</summary>
    private bool Read()
    {
        var ticked = Changed.Where(c => c.Chosen).Select(c => c.Key).ToHashSet();
        try
        {
            _now = _facts(Reference);
        }
        catch (Exception)
        {
            _now = UndoFacts.None;
        }

        Changed.Clear();
        foreach (var thing in _now.Changed) Changed.Add(new UndoChoice(thing, Recount) { Chosen = ticked.Contains(thing.Key) });
        OnPropertyChanged(nameof(HasChanged));
        Recount();
        return _now.CanUndo;
    }

    private void Recount()
    {
        OnPropertyChanged(nameof(Question));
        OnPropertyChanged(nameof(CanSure));
    }

    private void Sure()
    {
        if (_busy || !_asking) return;

        // something was moved or marked done while the question stood here: it says the new numbers first
        var said = Question;
        if (!Read())
        {
            Asking = false;
            Say(() => Localizer.Get("Undo.Nothing"));
            return;
        }

        if (Question != said || !CanSure) return;
        _wentBack = Back;
        _ = RunAsync(Changed.Where(c => c.Chosen).Select(c => c.Key).ToList());
    }

    private async Task RunAsync(IReadOnlyCollection<int> also)
    {
        Busy = true;
        try
        {
            await _undo(this, also);
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>The end of it, said where it was asked.</summary>
    public void End(UndoEnded ended)
    {
        Asking = false;
        Changed.Clear();
        OnPropertyChanged(nameof(HasChanged));
        var back = Math.Min(_wentBack, ended.Undone);
        if (!ended.Ok) Say(() => Localizer.Get("Undo.Failed"));
        else if (ended.Left > 0) Say(() => Worded("Undo.DoneLeft", ended.Undone, back, ended.Undone, ended.Left));
        else Say(() => Worded("Undo.Done", ended.Undone, back, ended.Undone));
    }

    private void Say(Func<string>? outcome)
    {
        _outcome = outcome;
        OnPropertyChanged(nameof(Outcome));
        OnPropertyChanged(nameof(HasOutcome));
    }
}
