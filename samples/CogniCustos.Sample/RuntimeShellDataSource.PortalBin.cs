using System.Globalization;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 03, F13 and F14 through the bridge: what was not taken, the recycle bin, the check, and the deletions the student
/// agreed to. The check runs on the first tick, then when an hour has passed or the day changed (3.8).
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    private DateTime? _lastPortalSweep;

    private static PortalCardKind CardKindOf(PortalStagedKind kind) => kind switch
    {
        PortalStagedKind.NewEvent => PortalCardKind.NewEvent,
        PortalStagedKind.TimeChanged => PortalCardKind.TimeChanged,
        PortalStagedKind.File => PortalCardKind.File,
        PortalStagedKind.Gone => PortalCardKind.Gone,
        PortalStagedKind.Mismatch => PortalCardKind.Mismatch,
        _ => PortalCardKind.NewDeadline,
    };

    private static PortalProblem ProblemOf(PortalDecisionProblem problem) => problem switch
    {
        PortalDecisionProblem.None => PortalProblem.None,
        PortalDecisionProblem.TaskGone => PortalProblem.TaskGone,
        PortalDecisionProblem.TooLate => PortalProblem.TooLate,
        _ => PortalProblem.Failed,
    };

    public IReadOnlyList<PortalSetAsideRow> PortalSetAside()
    {
        var today = DateTime.Today;
        return _rt.Portal.SetAside().Select(item =>
        {
            var decided = item.DecidedAt.LocalDateTime.Date;
            var left = PortalRules.SetAsideDays - (today - decided).Days;
            DateTime? due = DateTime.TryParse(item.Due, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;
            return new PortalSetAsideRow(item.ProposalId, CardKindOf(item.Kind), item.Title, string.IsNullOrWhiteSpace(item.Course) ? null : item.Course,
                due, item.DueTime, decided,
                item.Reason switch { "overdue" => PortalSetAsideReason.Overdue, "withdrawn" => PortalSetAsideReason.Withdrawn, _ => PortalSetAsideReason.Student },
                Math.Max(0, left), item.CanPutBack, ProblemOf(item.WhyNot));
        }).ToList();
    }

    public PortalActionResult PortalPutBack(string reference)
    {
        var outcome = _rt.Portal.PutBack(reference);
        return new PortalActionResult(outcome.Ok, ProblemOf(outcome.Problem));
    }

    public IReadOnlyList<PortalBinRow> PortalBin() => _rt.Portal.Bin()
        .Select(b => new PortalBinRow(b.Id, b.IsPages ? PortalBinKind.Pages : PortalBinKind.Card, b.Title,
            string.IsNullOrWhiteSpace(b.Course) ? null : b.Course, b.ReadAt?.LocalDateTime, b.Pages, b.BinnedAt.LocalDateTime.Date, b.CanRestore))
        .ToList();

    public PortalActionResult PortalBinDelete(IReadOnlyCollection<string> ids)
    {
        var outcome = _rt.Portal.Purge(ids);
        return new PortalActionResult(outcome.Ok, outcome.Ok ? PortalProblem.None : PortalProblem.Failed, outcome.Items);
    }

    public PortalActionResult PortalClearContent()
    {
        if (_rt.Portal.IsBusy) return new PortalActionResult(false, PortalProblem.Busy);
        var outcome = _rt.Portal.ClearContent();
        return new PortalActionResult(outcome.Ok, outcome.Ok ? PortalProblem.None : _rt.Portal.IsBusy ? PortalProblem.Busy : PortalProblem.Failed, outcome.Items);
    }

    public PortalStoredInfo PortalStored()
    {
        var s = _rt.Portal.Stored();
        return new PortalStoredInfo(s.Waiting, s.SetAside, s.BinItems, s.Pages);
    }

    public PortalTickInfo PortalTick(DateTime now)
    {
        // 3.8: the first tick after start, then an hour later or when the local day changed
        if (_lastPortalSweep is { } last && now - last < TimeSpan.FromHours(1) && now.Date == last.Date) return PortalTickInfo.Nothing;
        _lastPortalSweep = now;
        var result = _rt.Portal.Sweep(new DateTimeOffset(now));
        var ask = result.AskDue && result.BinIds.Count > 0
            ? new PortalBinAsk(result.BinItems, (result.BinOldest ?? new DateTimeOffset(now)).LocalDateTime.Date, result.BinIds)
            : null;
        return new PortalTickInfo(false, false, ask, result.SetAside + result.Binned > 0);
    }

    public void PortalBinAnswered(DateTime now) => _rt.Portal.BinAnswered(new DateTimeOffset(now));
}
