using System.Globalization;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 03, F13 and F14 through the bridge: what was not taken, the recycle bin, the check, and the deletions the student
/// agreed to. The check runs on the first tick, then when an hour has passed or the day changed (3.8).
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    private DateTime? _lastPortalSweep;
    private DateTime? _lastDailyCheck;
    private readonly DateTime _portalStarted = DateTime.Now;
    private bool _portalJustSignedIn;

    private static PortalCardKind CardKindOf(PortalStagedKind kind) => kind switch
    {
        PortalStagedKind.NewEvent => PortalCardKind.NewEvent,
        PortalStagedKind.TimeChanged => PortalCardKind.TimeChanged,
        PortalStagedKind.File => PortalCardKind.File,
        PortalStagedKind.Gone => PortalCardKind.Gone,
        PortalStagedKind.Mismatch => PortalCardKind.Mismatch,
        PortalStagedKind.Submitted => PortalCardKind.Submitted,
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
        return new PortalActionResult(outcome.Ok, outcome.Ok ? PortalProblem.None : PortalProblem.Failed, outcome.Items, outcome.FilesLeft);
    }

    public PortalActionResult PortalClearContent()
    {
        if (_rt.Portal.IsBusy) return new PortalActionResult(false, PortalProblem.Busy);
        var outcome = _rt.Portal.ClearContent();
        return new PortalActionResult(outcome.Ok, outcome.Ok ? PortalProblem.None : _rt.Portal.IsBusy ? PortalProblem.Busy : PortalProblem.Failed, outcome.Items, outcome.FilesLeft);
    }

    public PortalStoredInfo PortalStored()
    {
        var s = _rt.Portal.Stored();
        return new PortalStoredInfo(s.Waiting, s.SetAside, s.BinItems, s.Pages);
    }

    public PortalTickInfo PortalTick(DateTime now)
    {
        PortalBinAsk? ask = null;
        var changed = false;
        // 3.8: the first tick after start, then an hour later or when the local day changed
        if (_lastPortalSweep is not { } last || now - last >= TimeSpan.FromHours(1) || now.Date != last.Date)
        {
            _lastPortalSweep = now;
            var result = _rt.Portal.Sweep(new DateTimeOffset(now));
            ask = result.AskDue && result.BinIds.Count > 0
                ? new PortalBinAsk(result.BinItems, (result.BinOldest ?? new DateTimeOffset(now)).LocalDateTime.Date, result.BinIds)
                : null;
            changed = result.SetAside + result.Binned + result.Answered > 0;
        }

        // DR-4: the daily read is asked about every 60 s, the first time 20 s after start
        var step = PortalDailyStep.None;
        if (now - _portalStarted >= TimeSpan.FromSeconds(20) && (_lastDailyCheck is not { } d || now - d >= TimeSpan.FromSeconds(60)))
        {
            _lastDailyCheck = now;
            step = CogniCustos.Core.PortalDaily.Decide(DailyFacts(now), new DateTimeOffset(now));
            if (step == PortalDailyStep.Read) _portalJustSignedIn = false;
        }

        return new PortalTickInfo(step == PortalDailyStep.Read, step == PortalDailyStep.RemindSignIn, ask, changed);
    }

    private PortalDailyFacts DailyFacts(DateTime now)
    {
        var ticked = SettingsStore.Load(_rt.SettingsPath).PortalDailyRead;
        var seed = SavedPortalSeed();
        var hasSeed = TryPortalAddress(seed, out var uri);
        if (ticked) RestorePortalSession();   // DR-1: the sign-in kept from last time
        return _rt.Portal.DailyFacts(ticked, hasSeed, hasSeed ? uri.Host : null, _portalJustSignedIn, new DateTimeOffset(now)) with
        {
            Busy = _rt.Portal.IsBusy || Volatile.Read(ref _portalSigningIn) != 0 || Volatile.Read(ref _portalSigningOut) != 0,
        };
    }

    public string? SetPortalDailyRead(bool on)
    {
        var info = PortalDaily();
        if (on && !info.CanTurnOn) return Localizer.Get("Portal.Daily.NeedSignIn");
        try
        {
            SettingsStore.Save(_rt.SettingsPath, SettingsStore.Load(_rt.SettingsPath) with { PortalDailyRead = on });
            return null;
        }
        catch (Exception)
        {
            return Localizer.Get("Portal.Error.Failed");
        }
    }

    public PortalDailyInfo PortalDaily()
    {
        var now = DateTime.Now;
        var f = DailyFacts(now);
        var canTurnOn = f.HasSeed && f.Session != PortalSessionState.SignedOut;
        var state = !f.Ticked ? PortalDailyState.Off
            : f.ReadDoneToday ? PortalDailyState.DoneToday
            : f.CancelledAutoToday ? PortalDailyState.Cancelled
            : f.Session != PortalSessionState.SignedIn ? PortalDailyState.WaitingSignIn
            : f.FailedAutoToday >= CogniCustos.Core.PortalDaily.MaxAttempts ? PortalDailyState.GaveUp
            : f.FailedAutoToday > 0 ? PortalDailyState.Retrying
            : PortalDailyState.WaitingTime;
        return new PortalDailyInfo(f.Ticked, canTurnOn, state, f.ReadDoneAt?.LocalDateTime, f.FailedAutoToday);
    }

    public void PortalSignInReminded(DateTime now) => _rt.Portal.DailyReminded(new DateTimeOffset(now));

    public void PortalBinAnswered(DateTime now) => _rt.Portal.BinAnswered(new DateTimeOffset(now));
}
