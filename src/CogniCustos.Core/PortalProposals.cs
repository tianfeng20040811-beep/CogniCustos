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

    /// <summary>
    /// One card per course document worth keeping ("download the slides into the knowledge base?").
    /// The downloaded file becomes a citable knowledge-base document with the URL as its source.
    /// </summary>
    public static IReadOnlyList<Proposal> StageDocuments(
        IReadOnlyList<(string Course, PortalActivity Document)> documents,
        IKnowledgeBase knowledge,
        IApprovalGate gate,
        string? sourceLabel = null)
    {
        var cards = new List<Proposal>();
        var known = knowledge.Documents().Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var (course, document) in documents)
        {
            var title = string.IsNullOrWhiteSpace(course) ? document.Title : $"{course} · {document.Title}";
            if (!known.Add(title)) continue;   // already in the knowledge base

            var payload = JsonSerializer.Serialize(new { url = document.Url.ToString(), title, course });
            if (BuiltinTools.WaitingAlready(gate, TargetFile, payload) is not null) continue;

            cards.Add(gate.ProposeSet(
                PromptLanguage.L($"下载课件：{title}", $"Download material: {title}"),
                PromptLanguage.L(
                    $"确认后从门户下载这份文件并收进知识库（可引用）。来源：{sourceLabel ?? "门户"}",
                    $"Confirming downloads this file from the portal and adds it to the knowledge base (citable). From {sourceLabel ?? "the portal"}."),
                [new Change(TargetFile, payload)], Tag));
        }

        return cards;
    }

    /// <summary>One card per event the portal dropped since the previous scan (archived, never deleted).</summary>
    public static IReadOnlyList<Proposal> StageGone(IReadOnlyList<StoredPortalEvent> missing, IApprovalGate gate)
    {
        var cards = new List<Proposal>();
        foreach (var row in missing)
        {
            var title = string.IsNullOrWhiteSpace(row.Course) ? row.Title : $"{row.Course} · {row.Title}";
            var payload = JsonSerializer.Serialize(new { title });
            if (BuiltinTools.WaitingAlready(gate, TargetArchive, payload) is not null) continue;

            cards.Add(gate.ProposeSet(
                PromptLanguage.L($"门户上找不到了：{title}", $"Gone from the portal: {title}"),
                PromptLanguage.L(
                    "上次扫描还在，这次没有出现。确认后归档（不删除）；它再出现时会重新提议。",
                    "It was seen in the previous scan and is missing now. Confirming archives it (it is not deleted); if it comes back, it is proposed again."),
                [new Change(TargetArchive, payload)], Tag));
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
        var notes = new List<string>();
        var unchanged = 0;
        var undated = 0;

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

            var (changes, _) = Build(match);
            if (changes is null || changes.Count == 0) continue;

            // a card that is already waiting for one of these changes is not staged twice
            var waiting = changes
                .Select(change => BuiltinTools.WaitingAlready(gate, change.Target, change.Payload))
                .FirstOrDefault(existing => existing is not null);
            if (waiting is { } existing)
            {
                notes.Add(PromptLanguage.L($"「{e.Title}」已在待确认（{existing.Id}）", $"\"{e.Title}\" is already pending ({existing.Id})"));
                continue;
            }

            var summary = match.CardSummary;
            if (!string.IsNullOrWhiteSpace(sourceLabel)) summary += PromptLanguage.L($"（来源：{sourceLabel}）", $" (from {sourceLabel})");

            cards.Add(gate.ProposeSet(match.CardTitle, summary, changes, Tag));
            await Task.Yield();
        }

        return new PortalPlanResult(cards, notes, unchanged, undated);
    }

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
        // when the page gives no clock time (it then shows as "all day")
        var blockPayload = JsonSerializer.Serialize(new
        {
            date = e.Date,
            start = timed ? e.Start : string.Empty,
            end = timed ? e.End : string.Empty,
            title = e.StoredTitle
        });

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
