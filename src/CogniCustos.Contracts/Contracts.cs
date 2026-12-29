namespace CogniCustos.Contracts;

/// <summary>Read tools only inspect state; write tools must go through the approval gate.</summary>
public enum ToolKind { Read, Write }

/// <summary>Every model the system can reach is selected by role, never by name at the call site.</summary>
public enum ModelRole { Reasoning, Embedding, SpeechToText, Vision }

public sealed record ToolParameter(string Name, string Type, string Description, bool Required = false);

public sealed record ToolDescriptor(
    string Name,
    string Description,
    IReadOnlyList<ToolParameter> Parameters,
    ToolKind Kind);

public sealed record ToolResult(bool Ok, string Content, object? Data = null)
{
    public static ToolResult Fail(string message) => new(false, message);
    public static ToolResult Ok0(string message, object? data = null) => new(true, message, data);

    /// <summary>
    /// Design 48, 4-3 R2: the rows of tasks and schedule_blocks a confirmed write touched, none when it wrote nothing. Null when the
    /// write does not say: the proposal it belongs to then has no undo, rather than one that would take back half of it.
    /// </summary>
    public IReadOnlyList<WrittenRow>? Rows { get; init; }

    public static ToolResult Wrote(string message, params WrittenRow[] rows) => new(true, message) { Rows = rows };
}

/// <summary>
/// Design 48, 4-3 R1: one row a confirmed proposal wrote. <paramref name="Op"/> is insert, update or archive;
/// <paramref name="CopyId"/> is the archived copy that keeps an updated row's old values.
/// </summary>
public sealed record WrittenRow(string Table, int RowId, string Op, int? CopyId = null)
{
    public const string Tasks = "tasks";
    public const string Blocks = "schedule_blocks";
    public const string Insert = "insert";
    public const string Update = "update";
    public const string Archive = "archive";
}

/// <summary>
/// The single shape every capability has. This is deliberately MCP-shaped
/// (name + description + JSON-schema-ish parameters + one invoke entry point)
/// so a real MCP server can be layered on top without touching the tools.
/// </summary>
public interface ITool
{
    ToolDescriptor Describe();
    Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default);
}

public interface IToolRegistry
{
    void Register(ITool tool);
    IReadOnlyList<ITool> All { get; }
    ITool? Find(string name);
    /// <summary>Invoke by name. Errors are returned as a failed ToolResult, never thrown.</summary>
    Task<ToolResult> InvokeAsync(string name, IReadOnlyDictionary<string, string> args, CancellationToken ct = default);
    /// <summary>Compact catalog injected into the reasoning prompt.</summary>
    string DescribeForPrompt();
}

public interface IModelProvider
{
    string Id { get; }
    ModelRole Role { get; }
    bool IsAvailable { get; }
    Task<string> CompleteAsync(string system, string user, CancellationToken ct = default);
    Task<float[]> EmbedAsync(string text, CancellationToken ct = default);
}

/// <summary>
/// Design 22, R2: the shape an answer must take. The bundled model follows <see cref="Gbnf"/>, Ollama follows <see cref="JsonSchema"/>.
/// Design 40, 10.2-1: <paramref name="KeepPrefix"/> (only the intent frame) lets the bundled model keep the computed prompt prefix
/// between calls; any other constrained call is run the plain way with the grammar and leaves that prefix alone.
/// </summary>
public sealed record ConstrainedOutput(string Gbnf, string JsonSchema, int MaxTokens, bool KeepPrefix = false)
{
    /// <summary>12-26: the reading of what a sentence means has a long instruction of its own, and it is kept beside the intent frame's.</summary>
    public bool KeepsAlso { get; init; }

    /// <summary>12-26: the one call a trained reader does, when there is one beside the model (<see cref="IConstrainedModelProvider.HasReader"/>).</summary>
    public bool ByReader { get; init; }

    /// <summary>12-27: a few words back to a remark, or an explanation in two sentences: what the second small file beside the model was trained for (<see cref="IConstrainedModelProvider.HasTalker"/>). The answer has a tab behind it and how sure of it the model was.</summary>
    public bool ByTalker { get; init; }

    /// <summary>12-28: behind the answer stand a tab and the share its number had among all the model could have written (the built-in engine only).</summary>
    public bool TellsShare { get; init; }

    /// <summary>12-27: how sure the model is of one word of its answer, and what it would have answered with the word that comes next (the built-in engine with a trained reader only).</summary>
    public AnswerFork? Fork { get; init; }
}

/// <summary>
/// 12-27: where the answer has come to <paramref name="Behind"/> (blanks left out) one of <paramref name="Words"/> follows. The answer is given with the share the chosen word had among them, and,
/// when it is <paramref name="Of"/> with a share under <paramref name="Below"/>, with the answer of the word that came next as well: "answer TAB share TAB other answer or nothing".
/// </summary>
public sealed record AnswerFork(string Behind, IReadOnlyList<string> Words, string Of, double Below);

/// <summary>Design 22, R2: a local model that can be held to a fixed output shape (the intent frame).</summary>
public interface IConstrainedModelProvider : IModelProvider
{
    Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default);

    /// <summary>
    /// Design 40, 10.2-4: compute in the background what a later call with this system prompt and output keeps (the bundled model's
    /// frame prefix), so that call does not wait for it. Nothing by default.
    /// </summary>
    Task WarmUpAsync(string system, ConstrainedOutput output, CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>12-26: a small file trained for reading what a sentence means lies beside this model; the model itself stays as it is for every other call.</summary>
    bool HasReader => false;

    /// <summary>12-27: another one, trained for short talk and short explanations.</summary>
    bool HasTalker => false;
}

/// <summary>A model reached at a network address (Ollama, an OpenAI-compatible server).</summary>
public interface INetworkModel { string BaseUrl { get; } }

/// <summary>A provider that can hand its answer over piece by piece, so the first piece can be timed (design 08, F-M2).</summary>
public interface IStreamingModelProvider : IModelProvider
{
    /// <param name="onText">Called for every non-empty piece of text, in order.</param>
    Task<string> CompleteAsync(string system, string user, Action<string> onText, CancellationToken ct = default);
}

/// <summary>What Ollama reported at the end of one streamed answer (its own counters; durations in milliseconds).</summary>
public sealed record ModelRunStats(double LoadMs, int PromptTokens, double PromptMs, int EvalTokens, double EvalMs)
{
    /// <summary>Generated tokens per second, from Ollama's own counters; null when it reported no time.</summary>
    public double? TokensPerSecond => EvalMs > 0 ? EvalTokens / (EvalMs / 1000d) : null;
}

public interface IModelRouter
{
    IReadOnlyList<IModelProvider> All { get; }
    IModelProvider Resolve(ModelRole role);
}

public enum ProposalStatus { Pending, Approved, Rejected }

/// <summary>One landing point of a proposal: a target plus the payload its applier understands.</summary>
public sealed record Change(string Target, string Payload);

/// <summary>
/// A change the AI wants to make. It lives in the sandbox until a human approves it.
/// One proposal = one change set = one card, one decision, one transaction
/// (docs/PARTITION-MODEL.md §1.4, §6.2).
/// </summary>
public sealed record Proposal(
    string Id,
    string Title,
    string Summary,
    IReadOnlyList<Change> Changes,
    ProposalStatus Status,
    DateTimeOffset CreatedAt,
    string? Tag = null)
{
    /// <summary>Convenience for the single-change case (the card shows one line).</summary>
    public string Target => Changes.Count > 0 ? Changes[0].Target : string.Empty;

    public string Payload => Changes.Count > 0 ? Changes[0].Payload : string.Empty;

    /// <summary>True when confirming this proposal writes to more than one place.</summary>
    public bool IsChangeSet => Changes.Count > 1;

    /// <summary>When the student confirmed or ignored it; null while it waits.</summary>
    public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>
    /// Design 48, 4-3 R5: when the student took the confirmed group back. The status is Rejected then, so nothing goes on saying that it
    /// is in the calendar; it stays Approved when things the student changed later were left in place.
    /// </summary>
    public DateTimeOffset? UndoneAt { get; init; }
}

/// <summary>Design 48, 4-3 R4: how a thing the group wrote stands now, next to how it was right after the write.</summary>
public enum UndoItemState
{
    /// <summary>As it was written: undoing takes it back.</summary>
    AsWritten,

    /// <summary>Moved, renamed or partly deleted since: left, unless the student ticks it.</summary>
    Changed,

    /// <summary>A task marked done since: left, unless the student ticks it.</summary>
    Done,

    /// <summary>Not there any more (deleted, or taken back): nothing to take back.</summary>
    Gone,
}

/// <summary>
/// One thing a confirmed group wrote: a task, a calendar entry, or a task with its own calendar entry, which go together (R6).
/// <paramref name="Key"/> names it in <see cref="IApprovalGate.Undo"/>; the title and the time are as they are now.
/// </summary>
public sealed record UndoItem(int Key, string Title, string? Date, string? Start, string? End, bool HasTask, bool HasBlock, UndoItemState State)
{
    /// <summary>It was there before the group: undoing puts it back as it was. False: the group added it, and undoing takes it away.</summary>
    public bool Restores { get; init; }
}

/// <summary>What undoing a confirmed group would do. <see cref="CanUndo"/> is false when no record was kept (R8) or it was undone already.</summary>
public sealed record UndoPreview(bool CanUndo, IReadOnlyList<UndoItem> Items, DateTimeOffset? UndoneAt = null)
{
    public static UndoPreview None { get; } = new(false, []);

    public int Undoes => Items.Count(i => i.State == UndoItemState.AsWritten);

    public IReadOnlyList<UndoItem> ChangedLater => Items.Where(i => i.State is UndoItemState.Changed or UndoItemState.Done).ToList();
}

/// <summary>How an undo ended: how many things were taken back, and how many the student changed later were left.</summary>
public sealed record UndoOutcome(bool Ok, int Undone, int Left, string Detail);

/// <summary>
/// The confirmation handler. The AI can only propose; the application applies.
/// This is the one rule the whole architecture is built around.
/// </summary>
/// <summary>One change rendered for the confirmation card (docs/PARTITION-MODEL.md §6.4).</summary>
public sealed record ChangeNarrative(string Target, string Label, string Line, string? Problem)
{
    public bool Ok => Problem is null;
}

/// <summary>What confirming this proposal would do, computed without writing anything.</summary>
public sealed record ProposalPreview(bool Ok, IReadOnlyList<ChangeNarrative> Changes, string? Problem)
{
    public string Text => string.Join("\n", Changes.Select(c => c.Line));
}

public interface IApprovalGate
{
    Proposal Propose(string title, string summary, string target, string payload);

    /// <summary>One card, several landing points, applied together or not at all.</summary>
    Proposal ProposeSet(string title, string summary, IReadOnlyList<Change> changes,
        string? tag = null);

    /// <summary>Dry run: render every change and check it can be applied, writing nothing.</summary>
    ProposalPreview Preview(string id);
    IReadOnlyList<Proposal> All();
    IReadOnlyList<Proposal> Pending();
    Proposal? Get(string id);
    ToolResult Approve(string id);
    ToolResult Reject(string id);

    /// <summary>Design 48, 4-3 R4: what undoing a confirmed group would take back, and what was changed since. Writes nothing.</summary>
    UndoPreview PreviewUndo(string id);

    /// <summary>
    /// Design 48, 4-3 R5: takes a confirmed group back, all of it in one transaction. What was changed since stays, except the
    /// items named in <paramref name="alsoThese"/> (<see cref="UndoItem.Key"/>). A group already taken back does nothing.
    /// </summary>
    UndoOutcome Undo(string id, IReadOnlyCollection<int>? alsoThese = null);

    /// <summary>The last groups the student confirmed (and those taken back since), newest first.</summary>
    IReadOnlyList<Proposal> Confirmed(int most);

    /// <summary>
    /// The student's corrections to a proposal that is still waiting (proposal UC10: confirm, edit
    /// or reject). It stays pending; the new changes are dry-run before anything is stored.
    /// </summary>
    ToolResult Revise(string id, IReadOnlyList<Change> changes, string? title = null, string? note = null);

    /// <summary>The program's own sample card follows the interface language: title, summary and changes replaced, no note kept.</summary>
    ToolResult Relabel(string id, IReadOnlyList<Change> changes, string title, string summary);
    void RegisterApplier(string target, Func<string, ToolResult> apply);
}

/// <summary>The AI's own text-only workspace: free to write, never executable, always readable.</summary>
public interface ISandbox
{
    string Root { get; }
    string DocumentPath { get; }
    string ThoughtsPath { get; }
    Task AppendThoughtAsync(string text, CancellationToken ct = default);
    Task WriteSectionAsync(string section, string content, CancellationToken ct = default);
    Task<string> ReadAsync(string? section = null, CancellationToken ct = default);
}

public sealed record TaskItem(int Id, string Title, string? Due, bool Done, string Level = "short", int? ParentId = null);

public interface ITaskStore
{
    Task<int> AddAsync(string title, string? due, CancellationToken ct = default);
    Task<int> AddPlannedAsync(string title, string? due, string level, int? parentId, CancellationToken ct = default);
    Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken ct = default);
    Task<bool> CompleteAsync(int id, CancellationToken ct = default);

    /// <summary>The student's own edit. False when there is no such task.</summary>
    Task<bool> UpdateAsync(int id, string title, string? due, string level, CancellationToken ct = default);

    /// <summary>Tick a task off, or untick it.</summary>
    Task<bool> SetDoneAsync(int id, bool done, CancellationToken ct = default);

    /// <summary>Remove a task; tasks and calendar blocks that pointed at it keep existing.</summary>
    Task<bool> DeleteAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Take the row out of the app's view without destroying it (a portal correction archives the
    /// row it replaced). <paramref name="supersededBy"/> is the row that took its place.
    /// </summary>
    Task<bool> ArchiveAsync(int id, string reason, int? supersededBy = null, CancellationToken ct = default);
}

/// <summary>One block on the calendar. Times are local and stored as "HH:mm".</summary>
/// <param name="Link">Design 26: the class link (an http or https address), null without one. Only blocks carry one.</param>
/// <param name="Place">Design 48, 4-10: where it is, in its own field; null without one. The title no longer carries it.</param>
public sealed record ScheduleBlock(int Id, string Date, string Start, string End, string Title, int? TaskId, string? Link = null, string? Place = null,
    string? Category = null);

/// <summary>Design 48, 4-4 R9: what a calendar entry is, when whoever wrote it knew: an exam, a class, a deadline, study time; null when not said. Old entries are not guessed at.</summary>
public static class ScheduleCategory
{
    public const string Exam = "exam", Class = "class", Deadline = "deadline", Study = "study";

    public static readonly IReadOnlyList<string> All = [Exam, Class, Deadline, Study];

    /// <summary>As it is stored: one of the four, else none.</summary>
    public static string? OrNull(string? category) => category is not null && All.Contains(category) ? category : null;
}

public interface IScheduleStore
{
    /// <param name="link">Design 26, R14: the class link; one that is not an http or https address (R1) is stored as none.</param>
    /// <param name="place">Design 48, 4-10: where it is; blank is stored as none.</param>
    /// <param name="category">Design 48, 4-4 R9: a <see cref="ScheduleCategory"/>; anything else is stored as none.</param>
    Task<int> AddAsync(string date, string start, string end, string title, int? taskId, CancellationToken ct = default, string? link = null,
        string? place = null, string? category = null);
    Task<IReadOnlyList<ScheduleBlock>> ListDayAsync(string date, CancellationToken ct = default);
    Task<IReadOnlyList<ScheduleBlock>> ListRangeAsync(string fromDate, string toDate, CancellationToken ct = default);

    /// <summary>The user's own edit (docs/PARTITION-MODEL.md, partition table: the user writes the
    /// main database directly; only the AI has to propose). Returns false when no block has this id.</summary>
    Task<bool> UpdateAsync(int id, string date, string start, string end, string title, CancellationToken ct = default);

    /// <summary>The user's own delete. Returns false when no block has this id.</summary>
    Task<bool> DeleteAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Design 26, R14: sets or (null, empty) clears a block's class link; <see cref="UpdateAsync"/> never touches it. Returns false
    /// when no block has this id or the link is not an http or https address. A store without links keeps the default: false.
    /// </summary>
    Task<bool> SetLinkAsync(int id, string? link, CancellationToken ct = default) => Task.FromResult(false);

    /// <summary>
    /// Design 48, 4-10 R3: sets or (null, blank) clears a block's place, as <see cref="SetLinkAsync"/> does the link;
    /// <see cref="UpdateAsync"/> never touches it. Returns false when no block has this id. A store without places keeps the default: false.
    /// </summary>
    Task<bool> SetPlaceAsync(int id, string? place, CancellationToken ct = default) => Task.FromResult(false);

    /// <summary>Design 48, 4-4 R9: sets or (null, empty) clears what a block is; <see cref="UpdateAsync"/> never touches it. A store without it keeps the default: false.</summary>
    Task<bool> SetCategoryAsync(int id, string? category, CancellationToken ct = default) => Task.FromResult(false);

    /// <summary>Archive a block the portal replaced or dropped; the row stays for the record.</summary>
    Task<bool> ArchiveAsync(int id, string reason, int? supersededBy = null, CancellationToken ct = default);
}

/// <summary>One itemised sandbox write: never overwritten, always timestamped.</summary>
public sealed record SandboxEntry(
    int Id,
    string Section,
    string Kind,
    string Text,
    DateTimeOffset CreatedAt,
    string? SourceRef,
    string Status,
    string Visibility = "S");

/// <summary>One fetched artifact in the raw store: low trust, append only, never citable.</summary>
public sealed record RawArtifact(
    string Id,
    string Hash,
    string Kind,
    string Source,
    string Title,
    string Summary,
    string SummaryKind,
    string? BytesPath,
    int Chars,
    DateTimeOffset FetchedAt,
    string Status,
    string Visibility = "R1");

/// <summary>
/// The information side of the partition model. Only the application writes here;
/// retrieval may read summaries, never the bytes (docs/PARTITION-MODEL.md §3.1).
/// </summary>
public interface IRawStore
{
    string Root { get; }
    RawArtifact Put(string kind, string source, string text, string? title = null);
    RawArtifact? Get(string id);
    IReadOnlyList<RawArtifact> List(int limit = 20);
    IReadOnlyList<RawArtifact> SearchSummaries(string query, int limit = 10);
    /// <summary>Application-only path to the bytes; no tool is allowed to expose this.</summary>
    string? ReadText(string id);

    /// <summary>Application-only status change (kept / accepted / expired / binned).</summary>
    bool SetStatus(string id, string status);

    /// <summary>Design 06, F10: the proposal made from this piece (so its card can offer the text). Default: not kept.</summary>
    void LinkProposal(string id, string proposalId) { }

    /// <summary>Design 06, F10: the piece a proposal was made from; null when none or not kept.</summary>
    RawArtifact? ForProposal(string proposalId) => null;

    /// <summary>
    /// Deletes a row and its text file. The store only adds; a deletion happens only in a clean-up the student agreed to
    /// (design 03, RB-5). Stores that cannot delete say false.
    /// </summary>
    bool Delete(string id) => false;

    /// <summary>
    /// Optional model summary for R1. Null (or a failing summarizer) means the store falls
    /// back to its deterministic summary; an ingest must never depend on a model.
    /// </summary>
    Func<string, string?>? Summarizer { get; set; }

    /// <summary>
    /// When true, <see cref="Put"/> writes the deterministic summary immediately and asks
    /// the model afterwards, updating the row in place. Ingest stays fast; R1 still ends up
    /// model-written.
    /// </summary>
    bool BackgroundSummaries { get; set; }

    /// <summary>Raised after a background summary replaced the deterministic one.</summary>
    event Action<RawArtifact>? SummaryUpdated;

    /// <summary>Has this message key been ingested before (so a daily run can skip it)?</summary>
    bool WasIngested(string key);

    /// <summary>Remember a message key; called right after its content is stored.</summary>
    void MarkIngested(string key, string source);

    /// <summary>Takes the mark back: the message is handled again the next time it is seen.</summary>
    void ForgetIngested(string key);

    /// <summary>First-pass label on a raw item (important / routine / promo).</summary>
    void SetLabel(string id, string label);

    /// <summary>What the label says, or null when it was never set.</summary>
    string? GetLabel(string id);
}

/// <summary>
/// One match. <paramref name="Page"/> and <paramref name="DocumentId"/> say where it came from, for
/// the source line under an answer; <paramref name="Text"/> is the whole passage, for the model.
/// </summary>
/// <param name="PassageId">The stored passage (design 06, F3); null for hits that are not passages (the app's own docs).</param>
/// <param name="Via">keyword, vector or both: which search found it.</param>
public sealed record KnowledgeHit(string Source, string Snippet, double Score, int? Page = null, long? DocumentId = null, string? Text = null,
    long? PassageId = null, string? Via = null, string? Kind = null);

/// <summary>One stored material. <paramref name="Kind"/>: material, textbook, summary, web or recording (its pages are minutes).</summary>
/// <param name="Bytes">Design 46, 2-3 R1: the size of the file as it was read; null for older rows until the file is first seen, and
/// for materials without a file.</param>
/// <param name="Sha256">The same for the file's SHA-256, lower-case hex as <c>ReaderMarksStore.Hash</c> writes it.</param>
public sealed record KnowledgeDocument(
    long Id, string Name, string Kind, string? Path, int Pages, IReadOnlyList<int> EmptyPages, int Passages, DateTimeOffset ImportedAt,
    string Author = "user", string? SourceRef = null, string Representation = "original", int Vectors = 0,
    long? Bytes = null, string? Sha256 = null, bool Cloud = true);

/// <summary>Material to store: its pages' text, and the provenance every stored row carries.</summary>
public sealed record MaterialImport(
    string Name, string Kind, string? Path, IReadOnlyList<string> Pages,
    string Author = "user", string? SourceRef = null, string Representation = "original")
{
    /// <summary>Knowledge (citable) unless an older store said otherwise.</summary>
    public string Visibility { get; init; } = "K";

    /// <summary>Design 46, 2-3 R1: the size of the file the pages were read from, taken when it was read; null without a file.</summary>
    public long? Bytes { get; init; }

    /// <summary>That file's SHA-256 (lower-case hex), taken with <see cref="Bytes"/>.</summary>
    public string? Sha256 { get; init; }

    /// <summary>
    /// Design 55, R22: whether a cloud model may read it. False keeps it for the models on this computer (a file from mail,
    /// unless the student switched it on). Null: what the material it replaces had, else yes.
    /// </summary>
    public bool? Cloud { get; init; }

    /// <summary>Design 46, 2-4 R1: the tick 「这是教材」 of the import. Null: what the material it replaces was, else no.</summary>
    public bool? Textbook { get; init; }

    /// <summary>For each page, how many characters at the start of each line are bold, when the file says (a PDF); a glossary shows its words so.</summary>
    public IReadOnlyList<IReadOnlyList<int>>? Bold { get; init; }
}

/// <summary>What storing would do, before anything is written.</summary>
public sealed record ImportPreview(string Name, int Pages, int Passages, IReadOnlyList<int> EmptyPages, bool Replaces);

public interface IKnowledgeBase
{
    Task IndexAsync(string source, string text, CancellationToken ct = default);
    Task<IReadOnlyList<KnowledgeHit>> SearchAsync(string query, int topK = 5, CancellationToken ct = default);
    ImportPreview Preview(MaterialImport material);
    KnowledgeDocument Import(MaterialImport material);
    IReadOnlyList<KnowledgeDocument> Documents();
    bool Delete(long documentId);
}

public sealed record Reminder(string Id, string Text, DateTimeOffset DueAt, bool Fired);

/// <summary>Result of the local check that runs before anything is sent to a cloud model.</summary>
public sealed record SensitiveCheckResult(bool Flagged, IReadOnlyList<string> Reasons, string RedactedPreview)
{
    /// <summary>Design 05, F16: true only when the local model really looked and gave a verdict.</summary>
    public bool ModelLooked { get; init; }

    public static SensitiveCheckResult Clean(string text) =>
        new(false, Array.Empty<string>(), text.Length <= 200 ? text : text[..200] + "…");
}

/// <summary>
/// The privacy gatekeeper: local checks decide whether text may leave the device.
/// A cloud provider must never be reachable without passing through this.
/// </summary>
public interface ISensitiveContentChecker
{
    Task<SensitiveCheckResult> CheckAsync(string text, CancellationToken ct = default);
}

/// <summary>Every outbound attempt is recorded, including the ones that were refused.</summary>
public sealed record OutboundRecord(
    DateTimeOffset At,
    string Provider,
    string TextHash,
    int Length,
    bool Flagged,
    string Decision,
    IReadOnlyList<string> Reasons,
    string? Check = null,
    int? CheckMs = null);

public interface IOutboundAudit
{
    void Record(OutboundRecord record);
    IReadOnlyList<OutboundRecord> Recent(int count = 20);
}

/// <summary>A model that leaves the device. Always wrapped by the outbound guard.</summary>
public interface ICloudModelProvider : IModelProvider
{
    string Endpoint { get; }
}

/// <summary>Search over the application's own documentation and source, so the AI can explain the system.</summary>
public interface ISelfDocs
{
    Task<int> IndexAsync(CancellationToken ct = default);
    IReadOnlyList<KnowledgeHit> Search(string query, int topK = 5);
    string Root { get; }
}

/// <summary>
/// Review of 12-23 (3, 6): what the model calls of one chat turn left out without saying so: a request cut to fit a small window, an answer that stopped at
/// the model's length limit. The turn starts one, the calls fill it in, and the program says it under the answer.
/// </summary>
public sealed class AnswerMarks
{
    private static readonly AsyncLocal<AnswerMarks?> Now = new();

    public static AnswerMarks? Current => Now.Value;

    public static AnswerMarks Start() => Now.Value = new AnswerMarks();

    /// <summary>The request as it was, and as the model got it; null when nothing was cut.</summary>
    public (string Whole, string Sent)? Request { get; set; }

    /// <summary>The answers that ended at the limit, not at their end.</summary>
    public List<string> Stopped { get; } = [];
}

/// <summary>A prompt plus its answer room does not fit the local model's context window (design 04, B4).</summary>
public sealed class PromptTooLongException(int tokens, int limit)
    : Exception($"the prompt needs {tokens} tokens; the model holds {limit}")
{
    public int Tokens { get; } = tokens;

    public int Limit { get; } = limit;
}
