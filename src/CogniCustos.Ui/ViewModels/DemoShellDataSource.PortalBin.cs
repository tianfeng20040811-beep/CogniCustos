namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 03, F13 and F14 in the sandbox: two cards not taken, a bin with a card and a read's pages, all made up.</summary>
public sealed partial class DemoShellDataSource
{
    private readonly List<PortalSetAsideRow> _demoSetAside =
    [
        new("demo-set-aside-1", PortalCardKind.NewDeadline, "Essay 1 draft", "ABC101", DateTime.Today.AddDays(5), "23:59",
            DateTime.Today.AddDays(-2), PortalSetAsideReason.Student, 5, true, PortalProblem.None),
        new("demo-set-aside-2", PortalCardKind.TimeChanged, "Lab 3 report", "DEF202", DateTime.Today.AddDays(-12), "17:00",
            DateTime.Today.AddDays(-4), PortalSetAsideReason.Overdue, 3, false, PortalProblem.TooLate),
    ];

    private readonly List<PortalBinRow> _demoBin =
    [
        new("c:demo-bin-1", PortalBinKind.Card, "Quiz 2", "ABC101", null, 0, DateTime.Today.AddDays(-9), true),
        new("p:7", PortalBinKind.Pages, "", null, DateTime.Today.AddDays(-12).AddHours(9), 6, DateTime.Today.AddDays(-5), false),
    ];

    /// <summary>Tests set this to make the next check ask the 30-day question.</summary>
    public PortalBinAsk? DemoBinAsk { get; set; }

    /// <summary>How many times the 30-day question was answered (tests read it).</summary>
    public int DemoBinAnswers { get; private set; }

    public IReadOnlyList<PortalSetAsideRow> PortalSetAside() => _demoSetAside.ToList();

    public PortalActionResult PortalPutBack(string reference)
    {
        var card = _demoSetAside.FirstOrDefault(r => r.Ref == reference);
        if (card is not null)
        {
            if (!card.CanPutBack) return new(false, card.WhyNot);
            _demoSetAside.Remove(card);
            return new(true, PortalProblem.None);
        }

        var bin = _demoBin.FirstOrDefault(b => b.Id == "c:" + reference);
        if (bin is null) return new(false, PortalProblem.Failed);
        _demoBin.Remove(bin);
        return new(true, PortalProblem.None);
    }

    public IReadOnlyList<PortalBinRow> PortalBin() => _demoBin.ToList();

    public PortalActionResult PortalBinDelete(IReadOnlyCollection<string> ids)
    {
        var removed = _demoBin.RemoveAll(b => ids.Contains(b.Id));
        return new(removed > 0, removed > 0 ? PortalProblem.None : PortalProblem.Failed, removed);
    }

    public PortalActionResult PortalClearContent()
    {
        var items = _demoSetAside.Count + _demoBin.Count;
        _demoSetAside.Clear();
        _demoBin.Clear();
        return new(true, PortalProblem.None, items);
    }

    public PortalStoredInfo PortalStored() => new(2, _demoSetAside.Count, _demoBin.Count, 14);

    public PortalTickInfo PortalTick(DateTime now)
    {
        var ask = DemoBinAsk;
        DemoBinAsk = null;
        var info = new PortalTickInfo(DemoAutoReadDue, DemoSignInDue, ask, false);
        DemoAutoReadDue = DemoSignInDue = false;
        return info;
    }

    public void PortalBinAnswered(DateTime now) => DemoBinAnswers++;

    // ---------- design 03, F15 in the sandbox ----------

    private bool _demoDaily;

    /// <summary>Tests set these to make the next check ask for a daily read or the sign-in card.</summary>
    public bool DemoAutoReadDue { get; set; }

    public bool DemoSignInDue { get; set; }

    public int DemoReminded { get; private set; }

    public string? SetPortalDailyRead(bool on)
    {
        _demoDaily = on;
        return null;
    }

    public PortalDailyInfo PortalDaily() => new(_demoDaily, true, _demoDaily ? PortalDailyState.WaitingTime : PortalDailyState.Off, null, 0);

    public void PortalSignInReminded(DateTime now) => DemoReminded++;
}
