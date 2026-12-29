namespace CogniCustos.Core;

/// <summary>
/// Design 32, R10: a turn as the model's background keeps it. <paramref name="Private"/>: its prompt held the student's own notes;
/// <paramref name="Unsent"/>: it never went to a cloud model. Neither goes to a cloud model later as background.
/// </summary>
public sealed record TurnMemo(string Question, string Answer, bool Private, bool Unsent);

/// <summary>
/// Design 32, R9: the conversation a turn belongs to. Without an id until its first turn is saved; two answers that come back in any
/// order go into the same one. A new or another conversation is another slot.
/// </summary>
public sealed class ConversationSlot
{
    public long? Id { get; internal set; }

    /// <summary>The conversation was deleted while an answer was on its way: that answer is not saved, so it does not come back.</summary>
    internal bool Dropped { get; set; }
}

/// <summary>
/// Design 32 (1-5): saving the conversations. Every public chat entry goes through <see cref="KeptAsync"/>, which saves the turn once
/// (<see cref="Keep"/>) into the conversation it was asked in; what a turn noted on its way (<see cref="Remember"/>, the tools it used)
/// travels with the async call. Off unless the window turns it on (R3): the command line and the self-tests save nothing.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>One turn from the moment it was asked.</summary>
    private sealed class TurnUnderWay(ConversationSlot slot, int talk, bool keep, DateTimeOffset asked)
    {
        public ConversationSlot Slot { get; } = slot;
        public int Talk { get; } = talk;
        public bool Keep { get; } = keep;
        public DateTimeOffset Asked { get; } = asked;
        public TurnMemo? Memo { get; set; }

        /// <summary>What was said before in its own conversation, once the student has left that one.</summary>
        public IReadOnlyList<(string Question, string Answer, bool Private, bool Unsent, bool FromRead)>? Before { get; set; }

        /// <summary>The turn was put into the background of the conversation on screen.</summary>
        public bool InBackground { get; set; }

        /// <summary>R35: the tools whose text of mail or the portal this turn used.</summary>
        public SortedSet<string> Tools { get; } = new(StringComparer.Ordinal);
    }

    private readonly AsyncLocal<TurnUnderWay?> _turn = new();
    private readonly AsyncLocal<TurnUnderWay?> _heldTurn = new();
    private readonly List<TurnUnderWay> _underWay = [];   // guarded by _turns, as the slot is
    private ConversationSlot _slot = new();
    private int _talk;        // changes with every new or opened conversation
    private bool _keepConversations;

    /// <summary>The saved conversations of this data folder.</summary>
    public ConversationStore Conversations { get; private init; } = null!;

    /// <summary>
    /// R3: whether turns are saved. Turned on again, the next turn begins a new saved conversation (R22); what the model has as its
    /// background does not change.
    /// </summary>
    public bool KeepConversations
    {
        get => _keepConversations;
        set
        {
            lock (_turns)
            {
                if (value && !_keepConversations) _slot = new ConversationSlot();
                _keepConversations = value;
            }
        }
    }

    /// <summary>The saved conversation on screen; null while nothing of it is saved.</summary>
    public long? CurrentConversation
    {
        get { lock (_turns) return _slot.Id; }
    }

    /// <summary>
    /// R9: the conversation of the turn about to be asked, held now although work comes first (a picture is read before the message is
    /// answered). Used by the next chat call in this async flow; disposing lets go of it.
    /// </summary>
    public IDisposable HoldConversation()
    {
        var before = _heldTurn.Value;
        _heldTurn.Value = Begin();
        return new Held(() =>
        {
            if (_heldTurn.Value is { } held) End(held);
            _heldTurn.Value = before;
        });
    }

    private sealed class Held(Action done) : IDisposable
    {
        private Action? _done = done;
        public void Dispose() => Interlocked.Exchange(ref _done, null)?.Invoke();
    }

    private TurnUnderWay Begin(TurnUnderWay? held = null)
    {
        lock (_turns)
        {
            var turn = held is null ? new TurnUnderWay(_slot, _talk, _keepConversations, DateTimeOffset.Now)
                : new TurnUnderWay(held.Slot, held.Talk, held.Keep, held.Asked);
            _underWay.Add(turn);
            return turn;
        }
    }

    private void End(TurnUnderWay turn)
    {
        lock (_turns) _underWay.Remove(turn);
    }

    /// <summary>R2: a public chat entry. One that calls another is one turn, saved once. A turn that throws is not saved (R4).</summary>
    private async Task<ChatReply> KeptAsync(string said, ConversationPicture? picture, Func<Task<ChatReply>> answer, CancellationToken ct)
    {
        if (_turn.Value is not null || (picture is null && string.IsNullOrWhiteSpace(said))) return await OneTurnAsync(answer, ct).ConfigureAwait(false);
        var turn = Begin(_heldTurn.Value);
        _turn.Value = turn;   // for the calls below only: an async method's own flow
        try
        {
            var reply = await OneTurnAsync(answer, ct).ConfigureAwait(false);
            // stopped: the panel shows no half answer, so none is saved; what the turn had already done is shown, and saved
            return ct.IsCancellationRequested && !DidSomething(reply) ? reply : Keep(turn, said, picture, reply);
        }
        finally
        {
            End(turn);
        }
    }

    private static bool DidSomething(ChatReply reply) =>
        reply.ByProgram || reply.Cards is { Count: > 0 } || reply.StudyPlan is not null || reply.ImageProposalId is not null;

    /// <summary>R4–R8: the turn saved into its conversation. A failure is logged and never costs the answer (R5).</summary>
    private ChatReply Keep(TurnUnderWay turn, string said, ConversationPicture? picture, ChatReply reply)
    {
        reply = reply with { Memo = turn.Memo };
        if (!turn.Keep || !_keepConversations) return reply;
        try
        {
            ConversationSaved? saved;
            lock (turn.Slot)
            {
                if (turn.Slot.Dropped) return reply;
                saved = Conversations.Append(turn.Slot.Id, new ConversationEntry(said ?? string.Empty, new ConversationExtra { Picture = picture }, turn.Asked),
                    new ConversationEntry(string.IsNullOrWhiteSpace(reply.Answer) ? string.Empty : reply.Answer, ExtraOf(turn, said ?? string.Empty, reply), DateTimeOffset.Now));
                if (saved is null) return reply;
                turn.Slot.Id = saved.ConversationId;
            }

            // the student left this conversation and came back while the answer was on its way: its background has the turn too
            if (turn.Memo is not null && !turn.InBackground)
                lock (_turns)
                    if (ReferenceEquals(_slot, turn.Slot)) LoadTurns(saved.ConversationId);
            return reply with { MessageId = saved.AnswerId, QuestionId = saved.QuestionId, ConversationId = saved.ConversationId };
        }
        catch (Exception ex)
        {
            Log?.Invoke("conversation not saved: " + ex.Message);
            return reply with { NotSaved = WhyNotSaved(ex) };
        }
    }

    /// <summary>Why a turn could not be written, in the interface language (T20); the usual causes in plain words.</summary>
    private static string WhyNotSaved(Exception ex) => ex is not Microsoft.Data.Sqlite.SqliteException db ? PlainErrors.Say(ex)
        : db.SqliteErrorCode switch
        {
            8 => PromptLanguage.L("数据文件是只读的", "the data file is read-only"),
            13 => PromptLanguage.L("磁盘满了", "the disk is full"),
            5 or 6 => PromptLanguage.L("数据文件正被别的程序占用", "another program is using the data file"),
            _ => PlainErrors.Say(ex),
        };

    /// <summary>One line in the program's log, for what the window could not do.</summary>
    public void LogLine(string text) => Log?.Invoke(text);

    /// <summary>R6: what is saved beside an answer. Not: the unconfirmed material by name, the chip, addresses, picture bytes, a proposal's contents.</summary>
    private static ConversationExtra ExtraOf(TurnUnderWay turn, string said, ChatReply reply)
    {
        var cards = new[] { reply.ImageProposalId, reply.StudyPlan?.ProposalId }.OfType<string>().Concat(reply.Cards ?? []).Distinct(StringComparer.Ordinal).ToList();
        var buttons = (reply.Choices ?? []).Concat(reply.Actions?.Select(a => a.Label) ?? []).Distinct(StringComparer.Ordinal).Take(6).ToList();
        return new ConversationExtra
        {
            State = string.IsNullOrWhiteSpace(reply.Answer) ? "none" : null,
            Served = reply.ByProgram ? "program" : reply.ServedBy,
            FellBack = reply.FellBack,
            Route = reply.Route?.ToJson(),
            Notes = reply.Notes.Count == 0 ? null : reply.Notes.Select(n => n.Length <= 500 ? n : ConversationStore.Cut(n, 499) + "…").ToList(),
            NamesMaterial = reply.Unconfirmed.Count > 0,
            Clash = reply.ClashLine,
            Sources = reply.Sources.Count == 0 ? null : reply.Sources.Take(8).ToList(),
            Cards = cards.Count == 0 ? null : cards,
            Buttons = buttons.Count == 0 ? null : buttons,
            Tools = turn.Tools.Count == 0 ? null : turn.Tools.ToList(),
            Turn = turn.Memo is not { } memo ? null : new ConversationTurn(
                // written only where they are not the two saved texts, so the background after a restart is the same word for word (R12)
                memo.Question == said.Trim() ? null : memo.Question, memo.Answer == reply.Answer.Trim() ? null : ConversationStore.Cut(memo.Answer, 2000), memo.Private, memo.Unsent),
        };
    }

    /// <summary>R6: a picture as it is saved: the file's name without its folder, and the text read from it.</summary>
    private static ConversationPicture PictureOf(string? name, ImageReading image)
    {
        var file = Path.GetFileName((name ?? string.Empty).Trim());
        if (file.Length == 0) file = PromptLanguage.L("图片", "picture");
        var text = image.Ok ? image.Text : string.Empty;
        return new ConversationPicture(ConversationStore.Cut(file, 80), text.Length == 0 ? null : ConversationStore.Cut(text, 2000), text.Length > 2000);
    }

    // ---------- what a turn notes on its way ----------

    private bool IsCurrent(TurnUnderWay turn) => ReferenceEquals(turn.Slot, _slot) || turn.Talk == _talk;

    /// <summary>
    /// The turns before this one. A question that waited for the one before it (one turn at a time) may start after the student has
    /// gone on to another conversation: it reads its own conversation, not the one on screen. Called under the lock of _turns.
    /// </summary>
    private IReadOnlyList<(string Question, string Answer, bool Private, bool Unsent, bool FromRead)> Told()
    {
        if (_turn.Value is not { } turn || IsCurrent(turn)) return _turns;
        return turn.Before ??= turn.Slot.Id is { } id ? Conversations.Turns(id, TurnsKept) : [];
    }

    /// <summary>False while the turn in this flow belongs to a conversation the student has left.</summary>
    private bool InCurrentConversation()
    {
        if (_turn.Value is not { } turn) return true;
        lock (_turns) return IsCurrent(turn);
    }

    /// <summary>R9, R10: the turn's own copy of what <see cref="Remember"/> was given; false when the background on screen is another conversation's.</summary>
    private bool NoteMemo(string question, string answer, bool isPrivate, bool unsent)
    {
        if (_turn.Value is not { } turn) return true;
        turn.Memo = new TurnMemo(question, answer, isPrivate, unsent);
        lock (_turns) return turn.InBackground = IsCurrent(turn);
    }

    /// <summary>Design 31, R12: the overlap line stands after the answer in the background, so also in the copy that is saved.</summary>
    private void NoteClash(string line)
    {
        if (_turn.Value is { Memo: { } memo } turn) turn.Memo = memo with { Answer = memo.Answer + "\n" + line };
    }

    /// <summary>R35: which of the tools that bring text of mail or the portal this turn used, from what the turn recorded.</summary>
    private void NoteTools(Trace trace)
    {
        if (_turn.Value is not { } turn) return;
        foreach (var tool in ReadTextCleanup.AnswerTools)
            if (trace.Retrieved.Any(r => r.StartsWith(tool, StringComparison.Ordinal) && (r.Length == tool.Length || r[tool.Length] == ':')))
                turn.Tools.Add(tool);
        if (trace.Portal) turn.Tools.Add(PortalTools.StatusName);
        if (trace.Model == "program:file") turn.Tools.Add(ReadTextCleanup.MailFileDates);
    }

    /// <summary>The background the next question would carry, for a cloud model or one on this computer (the self-test of R12).</summary>
    public string BackgroundForTests(bool forCloud) => EarlierTurns(forCloud, new Trace());

    // ---------- opening, deleting ----------

    private void ChangeSlot(ConversationSlot slot)
    {
        lock (_turns)
        {
            _slot = slot;
            _talk++;
        }
    }

    private void LoadTurns(long id)
    {
        _turns.Clear();
        _turns.AddRange(Conversations.Turns(id, TurnsKept));
    }

    /// <summary>
    /// R11: a saved conversation goes on: its last turns are the background again, as they were (R12). False when it is not there.
    /// An answer still on its way in it is saved into it as well.
    /// </summary>
    public bool OpenConversation(long id)
    {
        if (!Conversations.Exists(id)) return false;
        ResetConversation();
        lock (_turns)
        {
            ChangeSlot(_underWay.FirstOrDefault(t => t.Slot.Id == id && !t.Slot.Dropped)?.Slot ?? new ConversationSlot { Id = id });
            LoadTurns(id);
        }

        return true;
    }

    /// <summary>R21: the conversation and its messages. The one on screen: a new conversation begins. True when that one was deleted.</summary>
    public bool DeleteConversation(long id)
    {
        var current = CurrentConversation == id;
        Drop(slot => slot.Id == id);
        Conversations.Delete(id);
        if (current) ResetConversation();
        return current;
    }

    /// <summary>R32: every saved conversation, with its stars and notes; a new conversation begins. The request records are not touched.</summary>
    public ConversationTotals ClearConversations()
    {
        Drop(_ => true);
        var gone = Conversations.Clear();
        ResetConversation();
        return gone;
    }

    /// <summary>R36: the saved answers that repeat what was just cleared, and the background of the conversation on screen with them.</summary>
    private void ClearSavedAnswers(IReadOnlyList<string> said)
    {
        var changed = Conversations.ClearReadAnswers(SandboxStore.AnswerCleared, said);
        lock (_turns)
            if (_slot.Id is { } id && changed.Contains(id)) LoadTurns(id);
    }

    /// <summary>Answers still on their way do not bring back what is about to be deleted.</summary>
    private void Drop(Func<ConversationSlot, bool> which)
    {
        List<ConversationSlot> slots;
        lock (_turns) slots = _underWay.Select(t => t.Slot).Append(_slot).Distinct().ToList();
        foreach (var slot in slots)
            lock (slot)
                if (which(slot)) slot.Dropped = true;
    }
}
