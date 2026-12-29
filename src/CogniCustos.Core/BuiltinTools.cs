using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Small adapter so a tool is one descriptor plus one delegate.</summary>
public sealed class DelegateTool : ITool
{
    private readonly ToolDescriptor _descriptor;
    private readonly Func<IReadOnlyDictionary<string, string>, CancellationToken, Task<ToolResult>> _invoke;

    public DelegateTool(ToolDescriptor descriptor, Func<IReadOnlyDictionary<string, string>, CancellationToken, Task<ToolResult>> invoke)
    {
        _descriptor = descriptor;
        _invoke = invoke;
    }

    public ToolDescriptor Describe() => _descriptor;
    public Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default) => _invoke(args, ct);
}

public static class BuiltinTools
{
    public const string TargetTasksAdd = "tasks.add";
    public const string TargetTasksComplete = "tasks.complete";
    public const string TargetKbIndex = "kb.index";

    /// <summary>Replace a task with a corrected one; the old row is archived, never deleted.</summary>
    public const string TargetTasksUpdate = "tasks.update";

    /// <summary>
    /// The same proposal (same target, same payload) already waiting in To confirm. Small models repeat
    /// a call with the arguments written another way ("09:00" and "上午九点"; F2, 2026-11-28), which the
    /// chat loop's own repeat check cannot see; the payload is the same once the tool has read them.
    /// </summary>
    /// <summary>
    /// Design 12, R14 (F15): a deadline the app cannot read (<see cref="TaskDue.TryParse"/>) would be treated as none
    /// everywhere; refuse it so the model writes it again as a date.
    /// </summary>
    internal static ToolResult? UnreadableDue(string? due) =>
        string.IsNullOrWhiteSpace(due) || TaskDue.TryParse(due, out _, out _)
            ? null
            : ToolResult.Fail($"cannot read the due date '{due}'; write it as yyyy-MM-dd (optionally with HH:mm), or leave it out");

    internal static Proposal? WaitingAlready(IApprovalGate gate, string target, string payload) =>
        gate.Pending().FirstOrDefault(p => p.Changes.Count == 1
                                           && string.Equals(p.Changes[0].Target, target, StringComparison.OrdinalIgnoreCase)
                                           && p.Changes[0].Payload == payload);

    // design 22a, section 9 (S01): one thing, one card; the same title on the same day a second time in one turn is dropped
    internal static ToolResult SameThisTurn() => ToolResult.Ok0(PromptLanguage.L(
        "这一轮已经提过同一件事（同一标题、同一天），没有再生成一条。",
        "The same item (same title, same day) was already proposed in this turn; not staged again."));

    internal static ToolResult NotStagedAgain(Proposal existing) =>
        ToolResult.Ok0(PromptLanguage.L(
            $"和待确认里的提议 {existing.Id} 完全一样，没有再生成一条。",
            $"Identical to proposal {existing.Id}, which is already waiting in To confirm; not staged again."));

    /// <summary>What kb.search hands the model: each passage with its source and page. Also used when passages are left out for a
    /// cloud model (design 55, R23).</summary>
    public static ToolResult KbSearchResult(IReadOnlyList<KnowledgeHit> hits)
    {
        if (hits.Count == 0) return ToolResult.Ok0("(no matches)");
        var text = string.Join("\n\n", hits.Select(h => $"[{h.Source}{PageWords.ForModel(h)}] score={h.Score:0.00}\n{h.Snippet}"));
        return ToolResult.Ok0(text, hits);
    }

    public static IEnumerable<ITool> Create(
        ISandbox sandbox,
        IApprovalGate gate,
        ITaskStore tasks,
        IKnowledgeBase kb,
        Func<IReadOnlyList<Proposal>> pending,
        Func<IReadOnlyList<IModelProvider>> models)
    {
        yield return new DelegateTool(
            new ToolDescriptor("time.now", "Return the current local date and time.", Array.Empty<ToolParameter>(), ToolKind.Read),
            (_, _) => Task.FromResult(ToolResult.Ok0(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"))));

        yield return new DelegateTool(
            new ToolDescriptor("task.list", "List the student's tasks and deadlines from the main database.", Array.Empty<ToolParameter>(), ToolKind.Read),
            async (_, ct) =>
            {
                var items = await tasks.ListAsync(ct).ConfigureAwait(false);
                if (items.Count == 0) return ToolResult.Ok0("(no tasks)");
                var text = string.Join("\n", items.Select(t =>
                    $"#{t.Id} {(t.Done ? "[x]" : "[ ]")} {t.Title}{(string.IsNullOrWhiteSpace(t.Due) ? "" : "  due " + t.Due)}"));
                return ToolResult.Ok0(text, items);
            });

        yield return new DelegateTool(
            new ToolDescriptor("task.add", "Propose a new task. It is staged in the sandbox; the student must approve it before it reaches the database.",
                new[]
                {
                    new ToolParameter("title", "string", "Task title", true),
                    new ToolParameter("due", "string", "Due date, e.g. 2026-11-20 or 'Friday'"),
                    new ToolParameter("level", "string", "long | mid | short (default short)"),
                }, ToolKind.Write),
            async (args, _) =>
            {
                args.TryGetValue("title", out var title);
                args.TryGetValue("due", out var due);
                due = RelativeDates.Normalize(due, TurnClock.Today); // "Friday" / "周五前" becomes the date (22a, G9: the turn's today)
                args.TryGetValue("level", out var rawLevel);
                if (string.IsNullOrWhiteSpace(title)) return ToolResult.Fail("title is required");
                if (UnreadableDue(due) is { } refusal) return refusal;
                if (TurnWords.AddedBefore(title!, due)) return SameThisTurn();

                if (!SqliteTaskStore.TryNormalizeLevel(rawLevel, out var level))
                return ToolResult.Fail($"unknown level '{rawLevel}' (expected long | mid | short)");
                var payload = JsonSerializer.Serialize(new { title, due, level });
                if (WaitingAlready(gate, TargetTasksAdd, payload) is { } same) return NotStagedAgain(same);
                var p = gate.Propose(PromptLanguage.L($"新增任务：{title}", $"Add task: {title}", $"Tambah tugas: {title}"),
                    PromptLanguage.L($"截止：{(string.IsNullOrWhiteSpace(due) ? "（无）" : due)}", $"Due: {(string.IsNullOrWhiteSpace(due) ? "(none)" : due)}", $"Tarikh akhir: {(string.IsNullOrWhiteSpace(due) ? "(tiada)" : due)}"),
                    TargetTasksAdd, payload);
                await sandbox.WriteSectionAsync("proposals", $"- [{p.CreatedAt:HH:mm:ss}] {p.Title}  ({p.Id})\n", CancellationToken.None).ConfigureAwait(false);
                await sandbox.AppendThoughtAsync($"proposed task '{title}' -> {p.Id}", CancellationToken.None).ConfigureAwait(false);
                return ToolResult.Ok0($"staged as proposal {p.Id}: \"{title}\". Waiting for the student to confirm.", p);
            });

        yield return new DelegateTool(
            new ToolDescriptor("task.complete", "Propose marking a task as done. Requires confirmation.",
                new[] { new ToolParameter("id", "int", "Task id from task.list", true) }, ToolKind.Write),
            async (args, _) =>
            {
                if (!args.TryGetValue("id", out var raw) || !int.TryParse(raw, out var id))
                    return ToolResult.Fail("id must be an integer");
                var items = await tasks.ListAsync().ConfigureAwait(false);
                var target = items.FirstOrDefault(t => t.Id == id);
                if (target is null) return ToolResult.Fail($"no task #{id}");
                var payload = JsonSerializer.Serialize(new { id });
                var p = gate.Propose(PromptLanguage.L($"完成任务 #{id}：{target.Title}", $"Complete task #{id}: {target.Title}", $"Siapkan tugas #{id}: {target.Title}"),
                    PromptLanguage.L("标记为完成", "Mark as done"), TargetTasksComplete, payload);
                await sandbox.AppendThoughtAsync($"proposed completing #{id} -> {p.Id}").ConfigureAwait(false);
                return ToolResult.Ok0($"staged as proposal {p.Id}. Waiting for confirmation.", p);
            });

        yield return new DelegateTool(
            new ToolDescriptor("sandbox.write", "Write one section of the AI's own sandbox document. This is free writing: no approval needed, text only.",
                new[]
                {
                    new ToolParameter("section", "string", "brief | notes | proposals | output", true),
                    new ToolParameter("content", "string", "Full replacement text for that section", true),
                }, ToolKind.Write),
            async (args, ct) =>
            {
                args.TryGetValue("section", out var section);
                args.TryGetValue("content", out var content);
                if (string.IsNullOrWhiteSpace(section)) return ToolResult.Fail("section is required");
                var kept = 0;
                if (sandbox is SandboxStore store) kept = await store.WriteKeepingAsync(section!, content ?? "", ct).ConfigureAwait(false);
                else await sandbox.WriteSectionAsync(section!, content ?? "", ct).ConfigureAwait(false);
                // said to the model, so that it does not tell the student their own line was changed or taken out
                return ToolResult.Ok0($"wrote section '{section}' ({content?.Length ?? 0} chars) to {sandbox.DocumentPath}"
                    + (kept > 0 ? $"; {kept} line(s) the student wrote there are still in it, only the student can change or remove them" : string.Empty),
                    kept > 0 ? new StudentLinesKept(kept, section!) : null);
            });

        yield return new DelegateTool(
            new ToolDescriptor("sandbox.read", "Read the sandbox document, or one section of it.",
                new[] { new ToolParameter("section", "string", "Optional section name") }, ToolKind.Read),
            async (args, ct) =>
            {
                args.TryGetValue("section", out var section);
                var text = await sandbox.ReadAsync(string.IsNullOrWhiteSpace(section) ? null : section, ct).ConfigureAwait(false);
                return ToolResult.Ok0(text);
            });

        yield return new DelegateTool(
            new ToolDescriptor("kb.search", "Search the curated knowledge base for passages relevant to a query.",
                new[]
                {
                    new ToolParameter("query", "string", "Search text", true),
                    new ToolParameter("topk", "int", "How many passages (default 5)"),
                }, ToolKind.Read),
            async (args, ct) =>
            {
                args.TryGetValue("query", out var query);
                if (string.IsNullOrWhiteSpace(query)) return ToolResult.Fail("query is required");
                var topK = args.TryGetValue("topk", out var k) && int.TryParse(k, out var n) ? n : 5;
                var hits = await kb.SearchAsync(query!, topK, ct).ConfigureAwait(false);
                return KbSearchResult(hits);
            });

        yield return new DelegateTool(
            new ToolDescriptor("kb.index", "Propose adding a document to the curated knowledge base. Requires confirmation.",
                new[]
                {
                    new ToolParameter("source", "string", "Source label or path", true),
                    new ToolParameter("text", "string", "Document text", true),
                }, ToolKind.Write),
            async (args, _) =>
            {
                args.TryGetValue("source", out var source);
                args.TryGetValue("text", out var text);
                if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(text))
                    return ToolResult.Fail("source and text are required");
                var payload = JsonSerializer.Serialize(new { source, text });
                var p = gate.Propose(PromptLanguage.L($"收进知识库：{source}", $"Add to the knowledge base: {source}", $"Tambah ke pangkalan pengetahuan: {source}"),
                    PromptLanguage.L($"{text!.Length} 字", $"{text!.Length} chars", $"{text!.Length} aksara"), TargetKbIndex, payload);
                await sandbox.AppendThoughtAsync($"proposed indexing '{source}' -> {p.Id}").ConfigureAwait(false);
                return ToolResult.Ok0($"staged as proposal {p.Id}. Waiting for confirmation.", p);
            });

        yield return new DelegateTool(
            new ToolDescriptor("proposal.list", "List pending proposals that are waiting for the student's confirmation.", Array.Empty<ToolParameter>(), ToolKind.Read),
            (_, _) =>
            {
                var pendingItems = pending();
                if (pendingItems.Count == 0) return Task.FromResult(ToolResult.Ok0("(no pending proposals)"));
                var text = string.Join("\n", pendingItems.Select(p => $"{p.Id}  {p.Title}  -> {p.Target}"));
                return Task.FromResult(ToolResult.Ok0(text, pendingItems));
            });

        yield return new DelegateTool(
            new ToolDescriptor("model.list", "List the model providers the system can use right now.", Array.Empty<ToolParameter>(), ToolKind.Read),
            (_, _) =>
            {
                var list = models();
                var text = list.Count == 0
                    ? "(none configured; a standby provider answers)"
                    : string.Join("\n", list.Select(m => $"{m.Id}  role={m.Role}  available={m.IsAvailable}"));
                return Task.FromResult(ToolResult.Ok0(text));
            });
    }
}
