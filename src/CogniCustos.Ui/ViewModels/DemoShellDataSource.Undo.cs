using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 48, 4-3 with sample data: a confirmed sample card or plan leaves its entries on the sample calendar and can be taken back.</summary>
public sealed partial class DemoShellDataSource
{
    private sealed record DemoGroup(string Reference, bool IsPlan, DateTime At, IReadOnlyList<CalendarEntry> Wrote, DateTime? UndoneAt = null, bool SomeLeft = false);

    private readonly List<DemoGroup> _demoGroups = [];

    /// <summary>Tests: the next undo fails, and nothing is changed.</summary>
    public bool UndoFails { get; set; }

    private void DemoWrote(string reference, IReadOnlyList<CalendarEntry> wrote, bool isPlan = false)
    {
        _demoGroups.RemoveAll(g => g.Reference == reference);
        _demoGroups.Insert(0, new DemoGroup(reference, isPlan, DateTime.Now, wrote));
    }

    private IEnumerable<(int Key, CalendarEntry Was, CalendarEntry Now)> StillThere(DemoGroup group) =>
        group.Wrote.Select((was, i) => (Key: i, Was: was, Now: _entries.FirstOrDefault(e => e.Id == was.Id))).Where(x => x.Now is not null).Select(x => (x.Key, x.Was, x.Now!));

    public UndoFacts UndoFactsOf(string reference)
    {
        if (_demoGroups.FirstOrDefault(g => g.Reference == reference) is not { UndoneAt: null } group) return UndoFacts.None;
        var there = StillThere(group).ToList();
        return new UndoFacts(there.Count > 0, there.Count(x => x.Was == x.Now),
            there.Where(x => x.Was != x.Now).Select(x => new UndoChanged(x.Key, x.Now.Title, x.Now.Date, x.Now.Start, x.Now.End, Done: false)).ToList());
    }

    public UndoEnded UndoGroup(string reference, IReadOnlyCollection<int> also)
    {
        if (UndoFails || _demoGroups.FindIndex(g => g.Reference == reference) is not (>= 0 and var at) || _demoGroups[at] is not { UndoneAt: null } group) return new UndoEnded(false, 0, 0);
        var there = StillThere(group).ToList();
        var going = there.Where(x => x.Was == x.Now || also.Contains(x.Key)).ToList();
        if (going.Count == 0) return new UndoEnded(false, 0, there.Count);
        foreach (var (_, _, now) in going) _entries.Remove(now);
        _demoGroups[at] = group with { UndoneAt = DateTime.Now, SomeLeft = going.Count < there.Count };
        if (going.Count == there.Count) _demoConfirmed.Remove(reference);
        return new UndoEnded(true, going.Count, there.Count - going.Count);
    }

    public IReadOnlyList<ConfirmedGroup> ConfirmedGroups() =>
        _demoGroups.Take(IShellDataSource.ConfirmedShown).Select(g => new ConfirmedGroup(g.Reference,
            g.IsPlan ? Localizer.Get("Plan.Inbox.Tag") : g.Wrote[0].Title, g.Wrote.Count, g.At, UndoFactsOf(g.Reference).CanUndo, g.UndoneAt, g.SomeLeft, OwnName: g.IsPlan)).ToList();
}
