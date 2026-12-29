using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>What one read hands the flow (design 03, 6.3).</summary>
internal sealed record PortalFlowInput(long SiteId, long ReadId, DateTimeOffset At, PortalExtraction Read, bool MetLogin,
    IReadOnlyList<(string Course, PortalActivity Document)> Documents, string SeedHost,
    IReadOnlyList<TaskItem> Tasks, IReadOnlyList<ScheduleBlock> Blocks)
{
    /// <summary>A course the student did not choose (12-29); null when every course is read. False for one whose course is not known.</summary>
    public Func<string?, bool>? Elsewhere { get; init; }
}

internal sealed record PortalFlowResult(IReadOnlyList<PortalStagedCard> Staged, PortalReadCounts Counts);

/// <summary>
/// One read against what the app already knows (design 03, F3 and F4): each event is matched by its identity, linked to the
/// task it became, compared with the portal's own last value, and asked about at most once per change. The student's "no" is
/// remembered; a time change edits the same task; "gone" needs both the month calendar and the course page to say so.
/// Replaces PortalDiff.Compare, PortalProposals.StageAsync / StageGone and PortalEventStore.Record. Never holds a ledger
/// transaction across a gate call.
/// </summary>
internal sealed class PortalFlow(ApprovalGate gate, PortalLedger ledger, IKnowledgeBase? knowledge)
{
    private readonly List<PortalStagedCard> _staged = [];
    private int _new, _changed, _files, _gone, _unchanged, _pending, _undated, _declined, _overdue, _submitted, _withdrawn, _held, _handedIn, _elsewhere;

    public PortalFlowResult Run(PortalFlowInput input)
    {
        var today = DateOnly.FromDateTime(input.At.LocalDateTime);
        var rows = ledger.Events(input.SiteId).ToDictionary(r => r.Key, StringComparer.Ordinal);
        var cards = ledger.OpenCards().Where(c => c.EventId is not null)
            .GroupBy(c => c.EventId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        var tasks = input.Tasks.ToDictionary(t => t.Id);
        var linked = rows.Values.Where(r => r.TaskId is not null).Select(r => r.TaskId!.Value).ToHashSet();
        var legacy = LegacyCards(cards);
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var e in input.Read.Events)
        {
            if (string.IsNullOrWhiteSpace(e.Due) && string.IsNullOrWhiteSpace(e.Date))
            {
                _undated++; // FL-1
                continue;
            }

            var key = e.Key;
            if (!seenKeys.Add(key)) continue;
            // a course the student did not choose (12-29): left alone, unless it is in the tasks already or its card waits
            if (input.Elsewhere?.Invoke(e.Course) == true && !Followed(rows.GetValueOrDefault(key), cards))
            {
                _elsewhere++;
                continue;
            }

            var now = (Day: (e.Due ?? e.Date)!, Time: e.DueTime);

            // the row: by key; else an old title key (ID-5); else a new one. Since the real portal check (12-06) an
            // assignment page alone starts one too: a deadline next month is in neither the month nor the upcoming view;
            // overdue and submitted ones are still skipped below (FL-2, FL-3)
            if (!rows.TryGetValue(key, out var row))
            {
                var old = new[] { PortalIdentity.LegacyKey(e.Course, e.Kind, e.Title), PortalIdentity.LegacyKey(e.Course, e.Kind, e.RawTitle ?? e.Title) }
                    .Select(k => rows.GetValueOrDefault(k)).FirstOrDefault(r => r is not null);
                if (old is not null)
                {
                    ledger.Rekey(old.Id, key);
                    rows.Remove(old.Key);
                    row = old with { Key = key };
                }
                else
                {
                    var id = ledger.Insert(input.SiteId, e, key, input.At);
                    row = new LedgerEvent(id, key, e.Course, e.Kind, e.Title, null, null, e.Url, e.CourseRef, true, null, null, null, null, null, null);
                }

                rows[key] = row;
            }

            var seen0 = (Day: row.Due, Time: row.DueTime);
            ledger.Seen(row.Id, e, input.At);
            var open = cards.GetValueOrDefault(row.Id) ?? [];

            // an event that came back: a waiting "gone" card goes (GN-9)
            foreach (var gone in open.Where(c => c is { Kind: PortalStagedKind.Gone, State: "waiting" }).ToList())
                Drop(gone, input.At);

            if (row.TaskId is { } taskId)
            {
                if (!tasks.TryGetValue(taskId, out var task))
                {
                    // the student deleted the task: like "no", remembered with the value last read (LK-3)
                    ledger.SetLink(row.Id, null, null);
                    ledger.Decide(row.Id, "removed", seen0.Day, seen0.Time, input.At);
                    row = row with { TaskId = null, BlockId = null, Decision = "removed", DecidedDue = seen0.Day, DecidedTime = seen0.Time };
                    DropHandedIn(open, input.At);
                    Unlinked(input, e, row, now, open, today, tasks, linked, legacy);
                }
                else if (!task.Done)
                {
                    Linked(input, e, row, task, seen0, now, open);
                    HandedIn(e, row, task, now, open, input.At);
                }
                else
                {
                    // a task already done: nothing to ask (LK-4); the value below still follows the portal
                    DropHandedIn(open, input.At);
                    if (PortalDisplay.StatusCode(e.Status) == "not-submitted" && row.SubmittedOffered) ledger.SetSubmittedOffered(row.Id, false);
                }
            }
            else
            {
                Unlinked(input, e, row, now, open, today, tasks, linked, legacy);
            }

            // the portal's value, kept for next time; a time the portal stopped giving on the same day is kept (5)
            var time = now.Time ?? (seen0.Day == now.Day ? seen0.Time : null);
            ledger.SetValue(row.Id, now.Day, time);
        }

        if (!input.MetLogin) Missing(input, rows.Values.ToList(), seenKeys, cards, tasks, today);
        Files(input, cards, legacy);

        var counts = new PortalReadCounts(_new, 0, _changed, _files, _gone, _unchanged, _pending, _undated)
        {
            Declined = _declined, SkippedOverdue = _overdue, SkippedSubmitted = _submitted, Withdrawn = _withdrawn, GoneHeld = _held,
            Submitted = _handedIn, OtherCourses = _elsewhere,
        };
        return new PortalFlowResult(_staged, counts);
    }

    private static bool Followed(LedgerEvent? row, Dictionary<long, List<LedgerCard>> cards) =>
        row is not null && (row.TaskId is not null || (cards.GetValueOrDefault(row.Id) ?? []).Any(c => c.State == "waiting"));

    // ---------- an event linked to a live task ----------

    private void Linked(PortalFlowInput input, PortalEvent e, LedgerEvent row, TaskItem task, (string? Day, string? Time) seen0,
        (string Day, string? Time) now, List<LedgerCard> open)
    {
        var waiting = open.FirstOrDefault(c => c is { Kind: PortalStagedKind.TimeChanged, State: "waiting" });
        var set = open.FirstOrDefault(c => c is { Kind: PortalStagedKind.TimeChanged, State: "declined" });
        var changed = seen0.Day is not null && (!Same(seen0, now) || Gained(seen0, now));   // TM-8: no value yet is not a change
        TaskDue.TryParse(task.Due, out var mineDay, out var mineTime);
        var mine = (Day: (string?)Iso(mineDay), Time: Clock(mineTime));
        // the task's side of the comparison: a portal time of 00:00 is the day before at 23:59 there (TaskDue.BeforeMidnight)
        var mineIsNow = Equal(mine, TaskDue.BeforeMidnight(now.Day, now.Time));

        if (!changed)
        {
            if (waiting is not null) Pending(waiting, e, row, now, PortalStagedKind.TimeChanged);
            // 12-24: a task written before that rule has the 00:00 itself, which every page reads as that whole day: asked once
            else if (now.Time == "00:00" && task.Due?.Trim() == now.Day + " 00:00" && row.Decision is null && set is null)
                Stage(PortalStagedKind.TimeChanged, e, row, now, (now.Day, null), null, PortalFlowNote.None, RetimeChanges(row, e, now, null));
            else _unchanged++;
            return;
        }

        if (mineIsNow)
        {
            // the task already says what the portal says now: nothing to ask, and nothing kept any more (TM-3, DM-4)
            if (waiting is not null) Drop(waiting, input.At);
            ledger.Decide(row.Id, null, null, null, input.At);
            _unchanged++;
            return;
        }

        var showMine = !Equal(mine, TaskDue.BeforeMidnight(seen0.Day, seen0.Time)) && !mineIsNow;
        if (waiting is not null)
        {
            var old = ValueOf(waiting.ProposalId, "old");
            // the portal went back to the card's old value: the card goes (TM-6)
            if (old is { } back && Same(back, now)) Drop(waiting, input.At);
            else Stage(PortalStagedKind.TimeChanged, e, row, now, old ?? seen0, showMine ? mine : null, PortalFlowNote.ChangedAgain,
                RetimeChanges(row, e, now, null), waiting.ProposalId);
            return;
        }

        if (set is not null && gate.Reopen(set.ProposalId).Ok)
        {
            ledger.Decide(row.Id, null, null, null, input.At);
            Stage(PortalStagedKind.TimeChanged, e, row, now, seen0, showMine ? mine : null, PortalFlowNote.KeptTimeBefore,
                RetimeChanges(row, e, now, null), set.ProposalId);
            return;
        }

        Stage(PortalStagedKind.TimeChanged, e, row, now, seen0, showMine ? mine : null, PortalFlowNote.None, RetimeChanges(row, e, now, null));
    }

    // ---------- handed in on the portal, the task still open (design 48, 4-7) ----------

    /// <summary>
    /// R1 to R3: the page's own words say it is handed in and the linked task is not done: one card asks whether to mark it done.
    /// Asked once; the student's no stands. When the page says it is not handed in (it was returned), the card goes and the
    /// next hand-in is asked about again. A page that was not read, or says nothing about it, changes nothing.
    /// </summary>
    private void HandedIn(PortalEvent e, LedgerEvent row, TaskItem task, (string Day, string? Time) now, List<LedgerCard> open, DateTimeOffset at)
    {
        var waiting = open.FirstOrDefault(c => c is { Kind: PortalStagedKind.Submitted, State: "waiting" });
        switch (PortalDisplay.StatusCode(e.Status))
        {
            case "not-submitted":
                if (waiting is not null) Drop(waiting, at);
                if (row.SubmittedOffered) ledger.SetSubmittedOffered(row.Id, false);
                return;
            case "submitted" when waiting is not null:
                Pending(waiting, e, row, now, PortalStagedKind.Submitted);
                return;
            case "submitted" when !row.SubmittedOffered:
                break;
            default:
                return;
        }

        var name = PortalDisplay.CleanTitle(e.Title, e.Course);
        var card = gate.ProposeSet(
            PromptLanguage.L($"门户上显示《{name}》已经提交，要标成做完吗？", $"The portal shows \"{name}\" as submitted. Mark it as done?",
                $"Portal menunjukkan \"{name}\" sudah dihantar. Tandakan tugas ini selesai?"),
            PromptLanguage.L("确认后把这条任务标成做完，别的不变。", "Confirming marks this task as done and changes nothing else."),
            [new Change(BuiltinTools.TargetTasksComplete, JsonSerializer.Serialize(new { id = task.Id, title = task.Title }))], PortalProposals.Tag);
        ledger.EnsureCard(card.Id, row.Id, PortalStagedKind.Submitted, e.StoredTitle, at);
        ledger.SetSubmittedOffered(row.Id, true);
        _handedIn++;
        _staged.Add(new PortalStagedCard(card, PortalStagedKind.Submitted, e.Course ?? string.Empty, e.Title, e.Kind, now.Day, now.Time, null,
            null, null, e.Status, e.Url, false) { EventId = row.Id });
    }

    /// <summary>The question about a task that is done or gone answers itself.</summary>
    private void DropHandedIn(List<LedgerCard> open, DateTimeOffset at)
    {
        foreach (var card in open.Where(c => c is { Kind: PortalStagedKind.Submitted, State: "waiting" }).ToList()) Drop(card, at);
    }

    // ---------- an event without a task ----------

    private void Unlinked(PortalFlowInput input, PortalEvent e, LedgerEvent row, (string Day, string? Time) now, List<LedgerCard> open,
        DateOnly today, Dictionary<int, TaskItem> tasks, HashSet<int> linked, Dictionary<string, Proposal> legacy)
    {
        var waiting = open.FirstOrDefault(c => c is { State: "waiting" } && c.Kind is PortalStagedKind.NewDeadline or PortalStagedKind.Mismatch);
        var set = open.FirstOrDefault(c => c is { State: "declined" } && c.Kind is PortalStagedKind.NewDeadline);

        if (row.Decision is "declined" or "removed")
        {
            var decided = (Day: row.DecidedDue, Time: row.DecidedTime);
            if (decided.Day is not null && Same(decided, now))
            {
                _declined++; // the student's "no" stands while the portal does not change (DM-3)
                return;
            }

            ledger.Decide(row.Id, null, null, null, input.At);
            var note = row.Decision == "removed" ? PortalFlowNote.RemovedBefore
                : set?.Reason == "overdue" ? PortalFlowNote.ExpiredBefore : PortalFlowNote.DeclinedBefore;
            var reuse = set is not null && row.Decision == "declined" && gate.Reopen(set.ProposalId).Ok ? set.ProposalId : null;
            Stage(PortalStagedKind.NewDeadline, e, row, now, decided.Day is null ? null : decided, null, note, AddChanges(row, e, now), reuse);
            return;
        }

        if (waiting is not null)
        {
            if (waiting.Kind == PortalStagedKind.NewDeadline && ValueOf(waiting.ProposalId, "new") is { } shown && !Equal(shown, now))
                Stage(PortalStagedKind.NewDeadline, e, row, now, null, null, PortalFlowNote.None, AddChanges(row, e, now), waiting.ProposalId);
            else Pending(waiting, e, row, now, waiting.Kind);
            return;
        }

        // a card the portal had taken back: back in To confirm (GN-8)
        if (open.FirstOrDefault(c => c is { State: "declined", Reason: "withdrawn" }) is { } withdrawn && gate.Reopen(withdrawn.ProposalId).Ok)
        {
            Stage(PortalStagedKind.NewDeadline, e, row, now, null, null, PortalFlowNote.BackOnPortal, AddChanges(row, e, now), withdrawn.ProposalId);
            return;
        }

        // a card from before this version, for the same title: taken over, same id (6.1, 6)
        legacy.Remove(PortalDiff.Normalize(e.StoredTitle), out var before);

        // the student's own task of that name (LK-2): link it; a different date is asked about once
        var match = tasks.Values
            .Where(t => !linked.Contains(t.Id) && SameTitle(t.Title, e))
            .OrderBy(t => TaskDue.TryParse(t.Due, out var d, out _) ? Math.Abs(d.DayNumber - DateOnly.Parse(now.Day, CultureInfo.InvariantCulture).DayNumber) : int.MaxValue)
            .FirstOrDefault();
        var day = DateOnly.Parse(now.Day, CultureInfo.InvariantCulture);
        if (match is not null)
        {
            TaskDue.TryParse(match.Due, out var mineDay, out var mineTime);
            var sameDay = match.Due is not null && Iso(mineDay) == TaskDue.BeforeMidnight(now.Day, now.Time).Day;
            if (match.Done || sameDay || today.DayNumber - day.DayNumber > PortalRules.LateDays)
            {
                linked.Add(match.Id);
                ledger.SetLink(row.Id, match.Id, BlockOf(input.Blocks, match));
                if (before is not null) DropLegacy(before, input.At);
                _unchanged++;
                if (!match.Done) HandedIn(e, row, match, now, open, input.At);
                return;
            }

            linked.Add(match.Id);
            Stage(PortalStagedKind.Mismatch, e, row, now, (Iso(mineDay), Clock(mineTime)), null, PortalFlowNote.TitleMatch,
                RetimeChanges(row, e, now, match.Id), before?.Id);
            return;
        }

        if (today.DayNumber - day.DayNumber > PortalRules.LateDays)
        {
            _overdue++; // FL-2
            if (before is not null) DropLegacy(before, input.At);
            return;
        }

        if (PortalDisplay.StatusCode(e.Status) == "submitted")
        {
            _submitted++; // FL-3
            if (before is not null) DropLegacy(before, input.At);
            return;
        }

        Stage(PortalStagedKind.NewDeadline, e, row, now, null, null, PortalFlowNote.None, AddChanges(row, e, now), before?.Id);
    }

    // ---------- gone from the portal (F4) ----------

    private void Missing(PortalFlowInput input, IReadOnlyList<LedgerEvent> rows, HashSet<string> seen,
        Dictionary<long, List<LedgerCard>> cards, Dictionary<int, TaskItem> tasks, DateOnly today)
    {
        var grids = input.Read.Grids.Where(g => g is { Found: true, Events: > 0, First: not null, Last: not null }).ToList();
        var candidates = new List<(LedgerEvent Row, PortalMonthGrid Grid, bool Before)>();

        foreach (var row in rows.Where(r => r.Active && !r.Key.StartsWith("f:", StringComparison.Ordinal) && !seen.Contains(r.Key)))
        {
            if (!DateOnly.TryParse(row.Due, CultureInfo.InvariantCulture, out var due)) continue;

            // ① a month calendar read this time shows its day, and other events, and not it
            var grid = grids.FirstOrDefault(g => g.First <= due && due <= g.Last);
            if (grid is null) continue;

            // ② its course page was read, lists activities, and not this one (activity keys only)
            if (row.Key.StartsWith("a:", StringComparison.Ordinal))
            {
                var activity = row.Key.Split(':')[1];
                var course = input.Read.Courses.FirstOrDefault(c => c.CourseRef == row.CourseRef);
                if (row.CourseRef is null || course is null || course.ActivityIds.Count == 0 || course.ActivityIds.Contains(activity)) continue;
            }

            var before = row.MissingSince is not null;
            ledger.Missing(row.Id, input.At);
            var open = cards.GetValueOrDefault(row.Id) ?? [];

            // a waiting new-deadline card for something the portal took back: set aside, no decision (GN-8)
            foreach (var card in open.Where(c => c.State == "waiting").ToList())
            {
                if (card.Kind == PortalStagedKind.NewDeadline && due >= today)
                {
                    if (gate.Reject(card.ProposalId).Ok) ledger.SetState(card.ProposalId, "declined", "withdrawn", input.At);
                    _withdrawn++;
                }
                else if (card.Kind == PortalStagedKind.Mismatch)
                {
                    Drop(card, input.At);
                }
            }

            // GN-4: on or after today, a live task not done, not kept, no card already
            if (due < today || row.TaskId is not { } taskId || !tasks.TryGetValue(taskId, out var task) || task.Done) continue;
            if (row.Decision == "kept" || open.Any(c => c.Kind == PortalStagedKind.Gone && c.State == "waiting")) continue;
            candidates.Add((row, grid, before));
        }

        // GN-5: a page that lost 3 or more at once, over half of what it should show, is held back this time
        foreach (var group in candidates.GroupBy(c => c.Grid.Url))
        {
            var fresh = group.Where(c => !c.Before).ToList();
            var g = group.First().Grid;
            var expected = rows.Count(r => r.TaskId is not null && DateOnly.TryParse(r.Due, CultureInfo.InvariantCulture, out var d) && g.First <= d && d <= g.Last);
            var hold = fresh.Count >= 3 && fresh.Count * 2 > expected;
            foreach (var (row, _, before) in group)
            {
                if (hold && !before)
                {
                    _held++;
                    continue;
                }

                var title = Titled(row.Course, row.Title);
                var payload = JsonSerializer.Serialize(new { @event = row.Id, title });
                var card = gate.ProposeSet(
                    PromptLanguage.L($"门户上找不到了：{title}", $"Gone from the portal: {title}", $"Tiada lagi di portal: {title}"),
                    PromptLanguage.L("上次读取还在，这次月历和课程页上都没有。确认后归档（不删除）。",
                        "It was there last time; neither the month calendar nor the course page lists it now. Confirming archives it (nothing is deleted)."),
                    [new Change(PortalProposals.TargetArchive, payload)], PortalProposals.Tag);
                _gone++;
                _staged.Add(new PortalStagedCard(card, PortalStagedKind.Gone, row.Course, row.Title, row.Kind, row.Due, row.DueTime,
                    null, null, null, null, null, false) { EventId = row.Id });
            }
        }
    }

    // ---------- course documents ----------

    private void Files(PortalFlowInput input, Dictionary<long, List<LedgerCard>> cards, Dictionary<string, Proposal> legacy)
    {
        if (knowledge is null) return;
        var kept = PortalDisplay.KeptFiles(knowledge);
        var offered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (course, document) in input.Documents)
        {
            var title = string.IsNullOrWhiteSpace(course) ? document.Title : $"{course} · {document.Title}";
            var row = ledger.FileRow(input.SiteId, PortalIdentity.FileKey(document), course, title, document.Url.ToString(), input.At);
            if (row.Decision == "declined") continue;   // "do not download" is not asked again (DM-5)
            if (kept.Contains(PortalDisplay.CleanDocumentTitle(title)) || !offered.Add(title)) continue;   // already in the knowledge base

            var payload = JsonSerializer.Serialize(new { url = document.Url.ToString(), title, course });
            var waiting = (cards.GetValueOrDefault(row.Id) ?? []).FirstOrDefault(c => c.State == "waiting");
            if (waiting is null && input.Elsewhere?.Invoke(course) == true) continue; // a course not chosen (12-29)
            var proposal = waiting is not null ? gate.Get(waiting.ProposalId)
                : BuiltinTools.WaitingAlready(gate, PortalProposals.TargetFile, payload);
            if (proposal is { Status: ProposalStatus.Pending })
            {
                _pending++;
                ledger.EnsureCard(proposal.Id, row.Id, PortalStagedKind.File, title, input.At);
                _staged.Add(FileCard(proposal, course, document, true, row.Id));
                continue;
            }

            var card = gate.ProposeSet(
                PromptLanguage.L($"下载课件：{title}", $"Download material: {title}", $"Muat turun bahan: {title}"),
                PromptLanguage.L($"确认后从门户下载这份文件并收进知识库（可引用）。来源：{input.SeedHost}",
                    $"Confirming downloads this file from the portal and adds it to the knowledge base (citable). From {input.SeedHost}.",
                    $"Selepas disahkan, fail ini dimuat turun daripada portal dan ditambah ke dalam pangkalan pengetahuan (boleh dipetik). Daripada {input.SeedHost}."),
                [new Change(PortalProposals.TargetFile, payload)], PortalProposals.Tag);
            _files++;
            _staged.Add(FileCard(card, course, document, false, row.Id));
        }
    }

    private static PortalStagedCard FileCard(Proposal card, string course, PortalActivity document, bool pending, long eventId) =>
        new(card, PortalStagedKind.File, course ?? string.Empty, document.Title, PortalEventKind.Resource,
            null, null, null, null, null, null, document.Url.ToString(), pending) { EventId = eventId };

    // ---------- making and changing cards ----------

    /// <summary>
    /// One card for one event (DM-1): a new proposal, or the same one rewritten (<paramref name="reuse"/>, still waiting or
    /// just reopened). <paramref name="old"/> is what the card shows struck through.
    /// </summary>
    private void Stage(PortalStagedKind kind, PortalEvent e, LedgerEvent row, (string Day, string? Time) now, (string? Day, string? Time)? old,
        (string? Day, string? Time)? mine, PortalFlowNote note, IReadOnlyList<Change> changes, string? reuse = null)
    {
        var title = e.StoredTitle;
        var (cardTitle, summary) = kind switch
        {
            PortalStagedKind.TimeChanged => (PromptLanguage.L($"时间有变化：{title}", $"Time changed: {title}", $"Masa berubah: {title}"),
                PromptLanguage.L("门户上的截止时间变了。确认后改同一条任务和它的全天日程。", "The portal moved this deadline. Confirming changes the same task and its all-day entry.")),
            PortalStagedKind.Mismatch => (PromptLanguage.L($"时间对不上：{title}", $"Dates differ: {title}", $"Tarikh berbeza: {title}"),
                PromptLanguage.L("你的任务里有同名的一项，日期和门户上的不同。", "A task of yours has this name with another date than the portal's.")),
            _ => (PromptLanguage.L($"新增：{title}", $"New: {title}", $"Baharu: {title}"),
                PromptLanguage.L("确认后加进任务，日历上同一天出一条全天日程。", "Confirming adds it to your tasks, with an all-day entry on that day.")),
        };

        Proposal? card = null;
        if (reuse is not null && gate.Get(reuse) is { Status: ProposalStatus.Pending } existing)
        {
            card = gate.Revise(existing.Id, changes, cardTitle).Ok ? gate.Get(existing.Id) : null;
            if (card is null) gate.Reject(existing.Id);
        }

        card ??= gate.ProposeSet(cardTitle, summary, changes, PortalProposals.Tag);
        ledger.EnsureCard(card.Id, row.Id, kind, title, DateTimeOffset.Now);
        ledger.SetState(card.Id, "waiting", null, DateTimeOffset.Now);
        if (kind == PortalStagedKind.NewDeadline) _new++;
        else _changed++;
        _staged.Add(new PortalStagedCard(card, kind, e.Course ?? string.Empty, e.Title, e.Kind, now.Day, now.Time, null,
            old?.Day, old?.Time, e.Status, e.Url, false)
        {
            EventId = row.Id, Note = note, MineDue = mine?.Day, MineTime = mine?.Time,
        });
    }

    /// <summary>A card still waiting and nothing new about it: counted, and its facts refreshed.</summary>
    private void Pending(LedgerCard waiting, PortalEvent e, LedgerEvent row, (string Day, string? Time) now, PortalStagedKind kind)
    {
        _pending++;
        if (gate.Get(waiting.ProposalId) is not { Status: ProposalStatus.Pending } card) return;
        var old = kind is PortalStagedKind.TimeChanged or PortalStagedKind.Mismatch ? ValueOf(card.Id, "old") : null;
        _staged.Add(new PortalStagedCard(card, kind, e.Course ?? string.Empty, e.Title, e.Kind, now.Day, now.Time, null,
            old?.Day, old?.Time, e.Status, e.Url, true) { EventId = row.Id });
    }

    private void Drop(LedgerCard card, DateTimeOffset at)
    {
        if (gate.Get(card.ProposalId) is { Status: ProposalStatus.Pending }) gate.Reject(card.ProposalId);
        ledger.SetState(card.ProposalId, "dropped", null, at);
    }

    private void DropLegacy(Proposal card, DateTimeOffset at)
    {
        if (gate.Get(card.Id) is { Status: ProposalStatus.Pending }) gate.Reject(card.Id);
        ledger.EnsureCard(card.Id, null, PortalStagedKind.NewDeadline, card.Title, at);
        ledger.SetState(card.Id, "dropped", null, at);
    }

    private static IReadOnlyList<Change> AddChanges(LedgerEvent row, PortalEvent e, (string Day, string? Time) now) =>
        [new Change(PortalProposals.TargetAdd, JsonSerializer.Serialize(new { @event = row.Id, title = e.StoredTitle, due = now.Day, time = now.Time }))];

    private static IReadOnlyList<Change> RetimeChanges(LedgerEvent row, PortalEvent e, (string Day, string? Time) now, int? task) =>
        [new Change(PortalProposals.TargetRetime, task is { } t
            ? JsonSerializer.Serialize(new { @event = row.Id, title = e.StoredTitle, due = now.Day, time = now.Time, task = t })
            : JsonSerializer.Serialize(new { @event = row.Id, title = e.StoredTitle, due = now.Day, time = now.Time }))];

    /// <summary>The value a card shows: "new" from its payload, "old" from the read log's facts.</summary>
    private (string? Day, string? Time)? ValueOf(string proposalId, string which)
    {
        if (which == "old") return ledger.OldValue(proposalId);

        if (gate.Get(proposalId) is not { } card || card.Changes.Count == 0) return null;
        try
        {
            using var doc = JsonDocument.Parse(card.Changes[0].Payload);
            var root = doc.RootElement;
            string? T(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            return (T("due"), T("time"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The waiting portal cards from before this version (no event): by the normalised title they write.</summary>
    private Dictionary<string, Proposal> LegacyCards(Dictionary<long, List<LedgerCard>> cards)
    {
        var withEvent = cards.Values.SelectMany(c => c).Select(c => c.ProposalId).ToHashSet(StringComparer.Ordinal);
        var map = new Dictionary<string, Proposal>(StringComparer.Ordinal);
        foreach (var card in gate.Pending().Where(p => p.Tag == PortalProposals.Tag && !withEvent.Contains(p.Id)))
        {
            var change = card.Changes.FirstOrDefault(c => c.Target is BuiltinTools.TargetTasksAdd or BuiltinTools.TargetTasksUpdate);
            if (change is null) continue;
            try
            {
                using var doc = JsonDocument.Parse(change.Payload);
                if (doc.RootElement.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String)
                    map.TryAdd(PortalDiff.Normalize(t.GetString()), card);
            }
            catch (JsonException)
            {
                // an unreadable card is left alone
            }
        }

        return map;
    }

    // ---------- comparing values ----------

    /// <summary>Same day, and the same time when both sides have one.</summary>
    private static bool Same((string? Day, string? Time) a, (string? Day, string? Time) b) =>
        a.Day == b.Day && (a.Time is null || b.Time is null || a.Time == b.Time);

    /// <summary>Same day, and the portal now gives a time it did not give before.</summary>
    private static bool Gained((string? Day, string? Time) a, (string? Day, string? Time) b) => a.Day == b.Day && a.Time is null && b.Time is not null;

    private static bool Equal((string? Day, string? Time) a, (string? Day, string? Time) b) => a.Day == b.Day && a.Time == b.Time;

    private static bool SameTitle(string title, PortalEvent e)
    {
        var mine = PortalDiff.Normalize(title);
        return mine.Length > 0 && (mine == PortalDiff.Normalize(e.StoredTitle) || mine == PortalDiff.Normalize(e.Title)
                                   || (e.RawTitle is not null && mine == PortalDiff.Normalize(e.RawTitle)));
    }

    private static int? BlockOf(IReadOnlyList<ScheduleBlock> blocks, TaskItem task) =>
        blocks.FirstOrDefault(b => b.TaskId == task.Id)?.Id
        ?? (TaskDue.TryParse(task.Due, out var d, out _) ? blocks.FirstOrDefault(b => b.Title == task.Title && b.Date == Iso(d))?.Id : null);

    private static string Titled(string course, string title) =>
        string.IsNullOrWhiteSpace(course) || title.StartsWith(course, StringComparison.OrdinalIgnoreCase) ? title : $"{course} · {title}";

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Clock(TimeOnly? time) => time?.ToString("HH:mm", CultureInfo.InvariantCulture);
}
