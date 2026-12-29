using CogniCustos.Contracts;
using System.Globalization;

namespace CogniCustos.Core;

/// <summary>
/// Design 03, F13 and F14: what was not taken, the recycle bin, the check that moves things along, and the deletions the
/// student agrees to. Nothing in the bin is ever deleted by the program on its own (RB-3).
/// </summary>
public sealed partial class PortalService
{
    /// <summary>The bin ids of the last 30-day question; a key in <see cref="PortalLedger"/>'s small values.</summary>
    private const string BinAnsweredKey = "bin.answered";

    private static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(at.LocalDateTime);

    private static DateOnly? DayOf(string? text) =>
        DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>CS-3: whether a set-aside card can wait again, and why not.</summary>
    private PortalDecisionProblem WhyNot(LedgerSetAside card, DateOnly today)
    {
        var due = DayOf(card.EventDue) ?? DayOf(card.Due);
        if (due is { } d && today.DayNumber - d.DayNumber > PortalRules.LateDays) return PortalDecisionProblem.TooLate;
        if (card.Kind is PortalStagedKind.TimeChanged or PortalStagedKind.Mismatch && card.TaskId is null) return PortalDecisionProblem.TaskGone;
        return PortalDecisionProblem.None;
    }

    /// <summary>The cards set aside and not in the bin yet, newest decision first (5.2).</summary>
    public IReadOnlyList<PortalSetAsideItem> SetAside()
    {
        if (_ledger is null) return [];
        var today = Day(_clock());
        return _ledger.Declined().Where(c => c.BinnedAt is null)
            .OrderByDescending(c => c.DecidedAt)
            .Select(c =>
            {
                var why = WhyNot(c, today);
                return new PortalSetAsideItem(c.ProposalId, c.Kind, c.Course, c.Title, c.Due, c.DueTime, c.DecidedAt, c.Reason ?? "student",
                    why == PortalDecisionProblem.None, why);
            })
            .ToList();
    }

    /// <summary>The recycle bin: set-aside cards past their seven days, and the pages of each read (RB-1), newest first.</summary>
    public IReadOnlyList<PortalBinItem> Bin()
    {
        if (_ledger is null) return [];
        var today = Day(_clock());
        var cards = _ledger.Declined().Where(c => c.BinnedAt is not null)
            .Select(c => new PortalBinItem("c:" + c.ProposalId, false, c.Course, c.Title, 0, null, 0, c.BinnedAt!.Value,
                WhyNot(c, today) == PortalDecisionProblem.None));
        var pages = _ledger.BinnedPages()
            .Select(g => new PortalBinItem("p:" + g.ReadId.ToString(CultureInfo.InvariantCulture), true, "", "", g.ReadId, g.ReadAt, g.RawIds.Count,
                g.BinnedAt, false));
        return cards.Concat(pages).OrderByDescending(i => i.BinnedAt).ToList();
    }

    /// <summary>
    /// CS-3: 放回待确认 from "not taken" or from the bin. The card waits again under the same id; its event's decision is cleared;
    /// when the portal no longer shows the item the card says so. Too late or its task gone: it stays where it is.
    /// </summary>
    public PortalDecisionOutcome PutBack(string proposalId)
    {
        if (_ledger is null) return new(false, PortalDecisionProblem.NotFound, "no ledger");
        _flowLock.Wait();
        try
        {
            var card = _ledger.Declined().FirstOrDefault(c => c.ProposalId == proposalId);
            if (card is null) return new(false, PortalDecisionProblem.NotFound, "not set aside");
            var why = WhyNot(card, Day(_clock()));
            if (why != PortalDecisionProblem.None) return new(false, why, why.ToString());
            var reopened = _gate.Reopen(proposalId);
            if (!reopened.Ok) return new(false, PortalDecisionProblem.Failed, reopened.Content);
            var (note, now) = (card.EventId is not null && !card.EventActive ? "not-on-portal" : null, ((string Due, string? Time)?)null);
            // design 48, 4-4 R8: the portal says another day or hour by now: the card is put back with that one, and says so
            if (card is { EventActive: true, EventDue: { Length: > 0 } due } && (due != card.Due || card.EventTime != card.DueTime)
                && _gate.Get(proposalId) is { Changes: [{ } change] } there && WithDue(change.Payload, due, card.EventTime) is { } payload
                && _gate.Revise(proposalId, [change with { Payload = payload }]).Ok)
                (note, now) = ("new-when-put-back", (due, card.EventTime));
            _ledger.PutBack(proposalId, card.EventId, note, now);
            return new(true, PortalDecisionProblem.None, reopened.Content);
        }
        finally
        {
            _flowLock.Release();
        }
    }

    /// <summary>The change with another day and hour; null when it carries none (a file, a thing gone from the portal).</summary>
    private static string? WithDue(string payload, string due, string? time)
    {
        try
        {
            if (System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(payload) is not { } fields || !fields.ContainsKey("due")) return null;
            var changed = fields.ToDictionary(f => f.Key, f => (object?)f.Value);
            (changed["due"], changed["time"]) = (due, time);
            return System.Text.Json.JsonSerializer.Serialize(changed);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The check (3.8), idempotent, a missed one made up: waiting cards more than 7 days past their deadline are set aside (CS-2);
    /// cards set aside 7 days go into the bin (RT-1); pages not read again for 7 days go into the bin (RT-2); old event rows are
    /// forgotten (RT-5). Says whether the 30-day question is due (RB-2).
    /// </summary>
    public PortalSweepResult Sweep(DateTimeOffset now)
    {
        if (_ledger is null) return new(0, 0, false, 0, null, []);
        var today = Day(now);
        var setAside = 0;
        var binned = 0;
        var done = 0;
        _flowLock.Wait();
        try
        {
            foreach (var askedId in _ledger.AnsweredSubmitted())
            {
                if (_gate.Get(askedId) is { Status: ProposalStatus.Pending }) _gate.Reject(askedId);
                _ledger.SetState(askedId, "dropped", null, now);
                done++;
            }

            foreach (var card in _ledger.WaitingCards())
            {
                if (DayOf(card.Due) is not { } due || today.DayNumber - due.DayNumber <= PortalRules.LateDays) continue;
                if (card.Kind is not (PortalStagedKind.NewDeadline or PortalStagedKind.NewEvent or PortalStagedKind.TimeChanged or PortalStagedKind.Mismatch))
                    continue;
                if (_gate.Get(card.ProposalId) is not { Status: ProposalStatus.Pending } || !_gate.Reject(card.ProposalId).Ok) continue;
                if (card.Kind == PortalStagedKind.Mismatch)
                {
                    if (card.EventId is { } e) _ledger.Decide(e, "kept-time", card.Due, null, now);
                    _ledger.SetState(card.ProposalId, "dropped", null, now);
                    continue;
                }

                if (card.EventId is { } id) _ledger.Decide(id, card.Kind == PortalStagedKind.TimeChanged ? "kept-time" : "declined", card.Due, null, now);
                _ledger.SetState(card.ProposalId, "declined", "overdue", now);
                setAside++;
            }

            foreach (var card in _ledger.Declined().Where(c => c.BinnedAt is null))
            {
                if (today.DayNumber - Day(card.DecidedAt).DayNumber < PortalRules.SetAsideDays) continue;
                _ledger.BinCard(card.ProposalId, now);
                binned++;
            }

            var pages = _ledger.PagesReadBefore(today.AddDays(-(PortalRules.PageDays - 1)));
            _ledger.BinPages(pages, now);
            if (pages.Count > 0) binned++;

            _ledger.Forget(today.AddDays(-PortalRules.ForgetDays));
        }
        finally
        {
            _flowLock.Release();
        }

        var bin = Bin();
        DateTimeOffset? oldest = bin.Count == 0 ? null : bin.Min(b => b.BinnedAt);
        var answered = _ledger.Value(BinAnsweredKey) is { } a && DateTimeOffset.TryParse(a, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? Day(at) : (DateOnly?)null;
        var askDue = oldest is { } first && today.DayNumber - Day(first).DayNumber >= PortalRules.BinAskDays
                     && (answered is null || today.DayNumber - answered.Value.DayNumber >= PortalRules.BinAskDays);
        return new PortalSweepResult(setAside, binned, askDue, bin.Count, oldest, bin.Select(b => b.Id).ToList()) { Answered = done };
    }

    /// <summary>RB-2: any answer to the 30-day question (clear, not now, show me, Escape) counts; asked again 30 days later.</summary>
    public void BinAnswered(DateTimeOffset now) => _ledger?.PutValue(BinAnsweredKey, now.ToString("O", CultureInfo.InvariantCulture), now);

    /// <summary>
    /// RB-4, RB-5: deletes exactly the bin entries named (what the dialog showed), in one go: the proposals and their export, the
    /// card rows, the pages with their text files, the names of events nothing else needs; one line in the reading record.
    /// </summary>
    public PortalPurgeOutcome Purge(IReadOnlyCollection<string> binIds)
    {
        if (_ledger is null || binIds.Count == 0) return new(false, 0);
        _flowLock.Wait();
        try
        {
            var bin = Bin().ToDictionary(b => b.Id, StringComparer.Ordinal);
            var chosen = binIds.Where(bin.ContainsKey).Select(id => bin[id]).ToList();
            if (chosen.Count == 0) return new(false, 0);
            var cards = chosen.Where(b => !b.IsPages).Select(b => b.Id[2..]).ToList();
            var groups = _ledger.BinnedPages().ToDictionary(g => g.ReadId);
            var pages = chosen.Where(b => b.IsPages).SelectMany(b => groups.TryGetValue(b.ReadId, out var g) ? g.RawIds : []).ToList();
            var events = _ledger.EventsOfCards(cards);
            _gate.Purge(cards);
            var files = _ledger.Delete(cards, pages, events);
            var left = DeleteRawFiles(files);
            Log?.Write(null, new PortalRequestRecord(_clock(), "clear", "", "", chosen.Count.ToString(CultureInfo.InvariantCulture), 0, "ok", 0));
            return new(true, chosen.Count, left);
        }
        catch (Exception)
        {
            return new(false, 0);
        }
        finally
        {
            _flowLock.Release();
        }
    }

    /// <summary>
    /// RB-6, 「清除读到的门户内容」: every portal card not confirmed, every page (except those taken into the knowledge base),
    /// events with no task; events a task uses keep only their identity. Not while a read or a download runs.
    /// </summary>
    public PortalPurgeOutcome ClearContent()
    {
        if (_ledger is null) return new(false, 0);
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return new(false, 0);
        _flowLock.Wait();
        try
        {
            // a copy kept from before an upgrade holds the same pages: it goes first, or nothing is cleared
            if (_raw is SqliteRawStore store && !DatabaseBackups.Drop(store.DatabaseFile)) return new(false, 0);
            var counts = Stored();
            var cards = _ledger.UnconfirmedCards();
            var pages = _ledger.AllPages();
            _gate.Purge(cards.Where(id => _gate.Get(id) is { Status: not ProposalStatus.Approved }).ToList());
            var files = _ledger.Delete(cards, pages, []);
            _ledger.ForgetAllEvents();
            var left = DeleteRawFiles(files);
            var items = counts.Waiting + counts.SetAside + counts.BinItems + counts.Pages;
            Log?.Write(null, new PortalRequestRecord(_clock(), "clear", "", "", items.ToString(CultureInfo.InvariantCulture), 0, "ok", 0));
            return new(true, items, left);
        }
        catch (Exception)
        {
            return new(false, 0);
        }
        finally
        {
            _flowLock.Release();
            Volatile.Write(ref _busy, 0);
        }
    }

    /// <summary>The numbers in "what is kept on this computer" (5.4).</summary>
    public PortalStoredCounts Stored() => _ledger is null
        ? new(0, 0, 0, 0)
        : new(_gate.Pending().Count(p => _ledger.Card(p.Id) is not null), _ledger.CountSetAside(), Bin().Count, _ledger.PageCount());

    /// <summary>
    /// Returns how many files another program held, so they are still there. Their rows are gone by now; the next start removes
    /// them (<see cref="SqliteRawStore.RemoveOrphans"/>).
    /// </summary>
    private int DeleteRawFiles(IEnumerable<string> relativePaths)
    {
        if (_raw is null) return 0;
        var stateDir = Path.GetDirectoryName(_raw.Root);
        if (stateDir is null) return 0;
        var left = 0;
        foreach (var relative in relativePaths)
        {
            var path = Path.GetFullPath(Path.Combine(stateDir, relative));
            if (path.StartsWith(Path.GetFullPath(_raw.Root), StringComparison.OrdinalIgnoreCase) && !SqliteRawStore.DeleteFile(path)) left++;
        }

        return left;
    }
}
