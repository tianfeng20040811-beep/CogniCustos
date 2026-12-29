using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>What one staging pass produced: the cards it made, and why it made fewer than the events.</summary>
public sealed record PortalPlanResult(
    IReadOnlyList<Proposal> Cards,
    IReadOnlyList<string> Notes,
    int Unchanged,
    int Undated)
{
    /// <summary>Every card this pass staged, and every one it found already waiting (AlreadyPending set).</summary>
    public IReadOnlyList<PortalStagedCard> Staged { get; init; } = [];

    /// <summary>Events whose card was already waiting, so none was staged again.</summary>
    public int AlreadyPending { get; init; }

    public string Summary
    {
        get
        {
            var text = PromptLanguage.L(
                $"生成 {Cards.Count} 张待确认卡（不变 {Unchanged} 条，无日期跳过 {Undated} 条）",
                $"{Cards.Count} confirmation card(s) staged ({Unchanged} unchanged, {Undated} without a date)",
                $"{Cards.Count} kad pengesahan disediakan ({Unchanged} tidak berubah, {Undated} tanpa tarikh)");
            return Notes.Count == 0 ? text : text + " · " + string.Join(" · ", Notes);
        }
    }
}

/// <summary>
/// Turns portal events into confirmation cards — one card per event, exactly as the person asked:
/// new things and things whose time moved get a card; unchanged things stay silent; anything without
/// a date is reported instead of guessed at.
///
/// A card is a single change so that confirming or rejecting it decides one event only. The write
/// itself is the applier's job (<c>tasks.add</c>, <c>tasks.update</c>, <c>schedule.add</c>,
/// <c>schedule.update</c>), which means the same gate, transaction and archive rules as every other
/// write in the app.
/// </summary>
public static class PortalProposals
{
    public const string Tag = "门户";

    /// <summary>A file-backed target: confirms the download and the knowledge-base import.</summary>
    public const string TargetFile = "portal.file";

    /// <summary>Archives the task (and its all-day entry) linked to an event the portal no longer lists.</summary>
    public const string TargetArchive = "portal.archive";

    /// <summary>A portal deadline taken in: a task and an all-day entry, linked to the event (design 03, LK-1).</summary>
    public const string TargetAdd = "portal.add";

    /// <summary>The portal moved a deadline: the same task and entry get the new date (TM-4).</summary>
    public const string TargetRetime = "portal.retime";

    /// <summary>Every target a portal card can carry; each one has a plain-language rendering rule (F2).</summary>
    public static IReadOnlyList<string> Targets { get; } =
    [
        BuiltinTools.TargetTasksAdd, BuiltinTools.TargetTasksUpdate,
        PlannerTools.TargetScheduleAdd, PlannerTools.TargetScheduleUpdate,
        TargetFile, TargetArchive, TargetAdd, TargetRetime,
    ];

    /// <summary>
    /// One card per course document worth keeping ("download the slides into the knowledge base?").
    /// The downloaded file becomes a citable knowledge-base document with the URL as its source.
    /// </summary>
    /// <param name="staged">Receives one entry per card staged or found already waiting.</param>
    public static IReadOnlyList<Proposal> StageDocuments(
        IReadOnlyList<(string Course, PortalActivity Document)> documents,
        IKnowledgeBase knowledge,
        IApprovalGate gate,
        string? sourceLabel = null,
        ICollection<PortalStagedCard>? staged = null)
    {
        var cards = new List<Proposal>();
        var kept = PortalDisplay.KeptFiles(knowledge);
        var offered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (course, document) in documents)
        {
            var title = string.IsNullOrWhiteSpace(course) ? document.Title : $"{course} · {document.Title}";
            if (kept.Contains(PortalDisplay.CleanDocumentTitle(title)) || !offered.Add(title)) continue;   // already in the knowledge base

            var payload = JsonSerializer.Serialize(new { url = document.Url.ToString(), title, course });
            if (BuiltinTools.WaitingAlready(gate, TargetFile, payload) is { } waiting)
            {
                staged?.Add(FileCard(waiting, course, document, alreadyPending: true));
                continue;
            }

            var card = gate.ProposeSet(
                PromptLanguage.L($"下载课件：{title}", $"Download material: {title}", $"Muat turun bahan: {title}"),
                PromptLanguage.L(
                    $"确认后从门户下载这份文件并收进知识库（可引用）。来源：{sourceLabel ?? "门户"}",
                    $"Confirming downloads this file from the portal and adds it to the knowledge base (citable). From {sourceLabel ?? "the portal"}.",
                    $"Selepas disahkan, fail ini dimuat turun daripada portal dan ditambah ke dalam pangkalan pengetahuan (boleh dipetik). Daripada {sourceLabel ?? "portal"}."),
                [new Change(TargetFile, payload)], Tag);
            cards.Add(card);
            staged?.Add(FileCard(card, course, document, alreadyPending: false));
        }

        return cards;
    }

    /// <summary>One card per event the portal dropped since the previous scan (archived, never deleted).</summary>
    /// <param name="staged">Receives one entry per card staged or found already waiting.</param>
    public static IReadOnlyList<Proposal> StageGone(IReadOnlyList<StoredPortalEvent> missing, IApprovalGate gate,
        ICollection<PortalStagedCard>? staged = null)
    {
        var cards = new List<Proposal>();
        foreach (var row in missing)
        {
            var title = string.IsNullOrWhiteSpace(row.Course) ? row.Title : $"{row.Course} · {row.Title}";
            var payload = JsonSerializer.Serialize(new { title });
            if (BuiltinTools.WaitingAlready(gate, TargetArchive, payload) is { } waiting)
            {
                staged?.Add(GoneCard(waiting, row, alreadyPending: true));
                continue;
            }

            var card = gate.ProposeSet(
                PromptLanguage.L($"门户上找不到了：{title}", $"Gone from the portal: {title}", $"Tiada lagi di portal: {title}"),
                PromptLanguage.L(
                    "上次扫描还在，这次没有出现。确认后归档（不删除）；它再出现时会重新提议。",
                    "It was seen in the previous scan and is missing now. Confirming archives it (it is not deleted); if it comes back, it is proposed again."),
                [new Change(TargetArchive, payload)], Tag);
            cards.Add(card);
            staged?.Add(GoneCard(card, row, alreadyPending: false));
        }

        return cards;
    }

    public static async Task<PortalPlanResult> StageAsync(
        IReadOnlyList<PortalEvent> events,
        ITaskStore tasks,
        IScheduleStore schedule,
        IApprovalGate gate,
        string? sourceLabel = null,
        CancellationToken ct = default)
    {
        var knownTasks = await tasks.ListAsync(ct).ConfigureAwait(false);
        var knownBlocks = await schedule.ListRangeAsync("0000-01-01", "9999-12-31", ct).ConfigureAwait(false);

        var matches = PortalDiff.Compare(events, knownTasks, knownBlocks);
        var cards = new List<Proposal>();
        var staged = new List<PortalStagedCard>();
        var notes = new List<string>();
        var unchanged = 0;
        var undated = 0;
        var alreadyPending = 0;

        foreach (var match in matches)
        {
            if (match.Change == PortalChange.Unchanged)
            {
                unchanged++;
                continue;
            }

            var e = match.Event;
            if (!e.HasWhen)
            {
                undated++;
                notes.Add(PromptLanguage.L($"「{e.Title}」没有日期，先不出卡", $"\"{e.Title}\" has no date; no card", $"\"{e.Title}\" tidak mempunyai tarikh; tiada kad dibuat"));
                continue;
            }

            var (changes, action) = Build(match);
            if (changes is null || changes.Count == 0) continue;

            // a card that is already waiting for one of these changes is not staged twice (no id in the
            // note: it is read by people, and the app writes its own sentences from the counts)
            if (WaitingFor(gate, changes) is { } existing)
            {
                alreadyPending++;
                staged.Add(EventCard(existing, match, action, alreadyPending: true));
                notes.Add(PromptLanguage.L($"「{e.Title}」已在待确认", $"\"{e.Title}\" is already pending", $"\"{e.Title}\" sudah menunggu untuk disahkan"));
                continue;
            }

            var summary = match.CardSummary;
            if (!string.IsNullOrWhiteSpace(sourceLabel)) summary += PromptLanguage.L($"（来源：{sourceLabel}）", $" (from {sourceLabel})", $" (daripada {sourceLabel})");

            var card = gate.ProposeSet(match.CardTitle, summary, changes, Tag);
            cards.Add(card);
            staged.Add(EventCard(card, match, action, alreadyPending: false));
            await Task.Yield();
        }

        return new PortalPlanResult(cards, notes, unchanged, undated) { Staged = staged, AlreadyPending = alreadyPending };
    }

    /// <summary>
    /// A waiting card that already carries one of these changes (same target, same payload). Unlike
    /// <see cref="BuiltinTools.WaitingAlready"/>, which only sees one-change proposals, a card with several
    /// changes counts: a deadline card carries its calendar entry and its task, and a read that missed it
    /// staged the same card again on every read. A one-change card from before that (the task alone) still
    /// counts for the two-change card of the same event.
    /// </summary>
    private static Proposal? WaitingFor(IApprovalGate gate, IReadOnlyList<Change> changes) =>
        gate.Pending().FirstOrDefault(pending => pending.Changes.Any(have => changes.Any(want =>
            string.Equals(have.Target, want.Target, StringComparison.OrdinalIgnoreCase) && have.Payload == want.Payload)));

    /// <summary>
    /// What a match turns into. A dated event always goes on the calendar; a deadline also becomes
    /// a task, so confirming once fills both places rather than only one of them.
    /// </summary>
    public static (IReadOnlyList<Change>? Changes, string Action) Build(PortalMatch match)
    {
        var e = match.Event;
        var timed = e.IsTimed && !string.IsNullOrWhiteSpace(e.End);

        if (match.Change == PortalChange.TimeChanged)
        {
            if (timed && match.Block is { } block)
            {
                var payload = JsonSerializer.Serialize(new
                {
                    id = block.Id,
                    date = e.Date,
                    start = e.Start,
                    end = e.End,
                    title = e.StoredTitle
                });
                return ([new Change(PlannerTools.TargetScheduleUpdate, payload)], "update-block");
            }

            if (!timed && match.Task is { } task)
            {
                var payload = JsonSerializer.Serialize(new
                {
                    id = task.Id,
                    title = e.StoredTitle,
                    due = e.Due,
                    level = task.Level
                });
                return ([new Change(BuiltinTools.TargetTasksUpdate, payload)], "update-task");
            }
        }

        // the calendar entry is the part that was missing: a dated event always gets one, even
        // when the page gives no clock time (it then shows as "all day"). A deadline that only
        // carries a due date goes on that day; a null date would write a calendar row with no day.
        var entry = new Dictionary<string, object?>
        {
            ["date"] = string.IsNullOrWhiteSpace(e.Date) ? e.Due : e.Date,
            ["start"] = timed ? e.Start : string.Empty,
            ["end"] = timed ? e.End : string.Empty,
            ["title"] = e.StoredTitle,
        };
        // design 48, 4-4 R9: the page says it is a test or a class
        if (e.Kind is PortalEventKind.Test or PortalEventKind.Class) entry["category"] = e.Kind == PortalEventKind.Test ? ScheduleCategory.Exam : ScheduleCategory.Class;
        var blockPayload = JsonSerializer.Serialize(entry);

        var changes = new List<Change> { new(PlannerTools.TargetScheduleAdd, blockPayload) };

        // a deadline (or anything without a clock time) is also a task, so it shows in the task
        // list as well; a pure timed event stays on the calendar only
        if (!timed)
        {
            var due = string.IsNullOrWhiteSpace(e.Due) ? e.Date : e.Due;
            var taskPayload = JsonSerializer.Serialize(new
            {
                title = e.StoredTitle,
                due,
                level = LevelFor(due)
            });
            changes.Add(new Change(BuiltinTools.TargetTasksAdd, taskPayload));
        }

        return (changes, timed ? "add-block" : "add-all-day");
    }

    /// <summary>
    /// What a card made from one event says, for the app to draw (<see cref="PortalStagedCard"/>): the
    /// kind from Build's action, the portal's own time of day, and the matched row's old date (and old
    /// start for a calendar entry; a task keeps no time of day).
    /// </summary>
    private static PortalStagedCard EventCard(Proposal card, PortalMatch match, string action, bool alreadyPending)
    {
        var e = match.Event;
        var kind = action switch
        {
            "add-block" => PortalStagedKind.NewEvent,
            "update-task" or "update-block" => PortalStagedKind.TimeChanged,
            _ => PortalStagedKind.NewDeadline,
        };
        var block = action is "add-block" or "update-block";

        return new PortalStagedCard(card, kind, e.Course ?? string.Empty, e.Title, e.Kind,
            Due: block ? e.Date : e.Due ?? e.Date,
            DueTime: block ? e.Start : e.DueTime ?? e.Start,
            EndTime: block ? e.End : null,
            OldDue: action switch
            {
                "update-task" => match.Task?.Due,
                "update-block" => match.Block?.Date,
                _ => null,
            },
            OldTime: action == "update-block" ? match.Block?.Start : null,
            Status: e.Status, SourceUrl: e.Url, AlreadyPending: alreadyPending);
    }

    private static PortalStagedCard FileCard(Proposal card, string course, PortalActivity document, bool alreadyPending) =>
        new(card, PortalStagedKind.File, course ?? string.Empty, document.Title, PortalEventKind.Resource,
            null, null, null, null, null, null, document.Url.ToString(), alreadyPending);

    private static PortalStagedCard GoneCard(Proposal card, StoredPortalEvent row, bool alreadyPending) =>
        new(card, PortalStagedKind.Gone, row.Course ?? string.Empty, row.Title, row.Kind,
            row.Due, null, null, null, null, row.Status, null, alreadyPending);

    /// <summary>
    /// The planning horizon a deadline belongs to: this week / this month / later. Only a hint for
    /// the task list grouping; the date itself is what the card is about.
    /// </summary>
    public static string LevelFor(string? due)
    {
        if (!DateTime.TryParse(due, out var date)) return "short";
        var days = (date.Date - DateTime.Today).TotalDays;
        return days switch
        {
            <= 7 => "short",
            <= 30 => "mid",
            _ => "long"
        };
    }
}
