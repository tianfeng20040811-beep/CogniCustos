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
                $"{Cards.Count} confirmation card(s) staged ({Unchanged} unchanged, {Undated} without a date)");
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

    /// <summary>A file-backed target: archives a row the portal no longer lists.</summary>
    public const string TargetArchive = "portal.archive";

    /// <summary>Every target a portal card can carry; each one has a plain-language rendering rule (F2).</summary>
    public static IReadOnlyList<string> Targets { get; } =
    [
        BuiltinTools.TargetTasksAdd, BuiltinTools.TargetTasksUpdate,
        PlannerTools.TargetScheduleAdd, PlannerTools.TargetScheduleUpdate,
        TargetFile, TargetArchive,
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
        var known = knowledge.Documents().Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var (course, document) in documents)
        {
            var title = string.IsNullOrWhiteSpace(course) ? document.Title : $"{course} · {document.Title}";
            if (!known.Add(title)) continue;   // already in the knowledge base

            var payload = JsonSerializer.Serialize(new { url = document.Url.ToString(), title, course });
            if (BuiltinTools.WaitingAlready(gate, TargetFile, payload) is { } waiting)
            {
                staged?.Add(FileCard(waiting, course, document, alreadyPending: true));
                continue;
            }

            var card = gate.ProposeSet(
                PromptLanguage.L($"下载课件：{title}", $"Download material: {title}"),
                PromptLanguage.L(
                    $"确认后从门户下载这份文件并收进知识库（可引用）。来源：{sourceLabel ?? "门户"}",
                    $"Confirming downloads this file from the portal and adds it to the knowledge base (citable). From {sourceLabel ?? "the portal"}."),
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
                PromptLanguage.L($"门户上找不到了：{title}", $"Gone from the portal: {title}"),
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
                notes.Add(PromptLanguage.L($"「{e.Title}」没有日期，先不出卡", $"\"{e.Title}\" has no date; no card"));
                continue;
            }

            var (target, payload, action) = Build(match);
            if (target is null) continue;

            // a card that is already waiting for this exact change is not staged twice (no id in the
            // note: it is read by people, and the app writes its own sentences from the counts)
            if (BuiltinTools.WaitingAlready(gate, target, payload) is { } existing)
            {
                alreadyPending++;
                staged.Add(EventCard(existing, match, action, alreadyPending: true));
                notes.Add(PromptLanguage.L($"「{e.Title}」已在待确认", $"\"{e.Title}\" is already pending"));
                continue;
            }

            var summary = match.CardSummary;
            if (!string.IsNullOrWhiteSpace(sourceLabel)) summary += PromptLanguage.L($"（来源：{sourceLabel}）", $" (from {sourceLabel})");

            var card = gate.ProposeSet(match.CardTitle, summary, [new Change(target, payload)], Tag);
            cards.Add(card);
            staged.Add(EventCard(card, match, action, alreadyPending: false));
            await Task.Yield();
        }

        return new PortalPlanResult(cards, notes, unchanged, undated) { Staged = staged, AlreadyPending = alreadyPending };
    }

    /// <summary>The change a match turns into: a task deadline, or a calendar block when it has a time range.</summary>
    public static (string? Target, string Payload, string Action) Build(PortalMatch match)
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
                return (PlannerTools.TargetScheduleUpdate, payload, "update-block");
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
                return (BuiltinTools.TargetTasksUpdate, payload, "update-task");
            }
        }

        if (timed)
        {
            var payload = JsonSerializer.Serialize(new
            {
                date = e.Date,
                start = e.Start,
                end = e.End,
                title = e.StoredTitle
            });
            return (PlannerTools.TargetScheduleAdd, payload, "add-block");
        }

        var addPayload = JsonSerializer.Serialize(new
        {
            title = e.StoredTitle,
            due = e.Due,
            level = LevelFor(e.Due)
        });
        return (BuiltinTools.TargetTasksAdd, addPayload, "add-task");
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
