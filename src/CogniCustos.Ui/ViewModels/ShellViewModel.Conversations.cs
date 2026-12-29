using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 32 in the shell: the panel goes on with the last conversation at start (R14), shows a saved one again (R15, R16, R19), and
/// knows which conversation it is showing, so an answer that arrives after the student moved on is not lost from its own (R9).
/// </summary>
public sealed partial class ShellViewModel : IHistoryHost
{
    /// <summary>A question whose answer has not arrived yet.</summary>
    private sealed record WaitingTurn(ChatMessage Question, ChatMessage Answer);

    /// <summary>One conversation as the panel knows it: its saved id once it has one, and the questions still waiting in it.</summary>
    private sealed class PanelTalk
    {
        public long? Id { get; set; }
        public List<WaitingTurn> Waiting { get; } = [];
    }

    /// <summary>R15: how many messages one read brings.</summary>
    private const int ConversationPage = 200;

    private PanelTalk _talk = new();

    /// <summary>Conversations left while an answer was on its way.</summary>
    private readonly List<PanelTalk> _leftTalks = [];

    private int _earlierMessages;
    private bool _showEndWhenOpened;
    private bool _savingOff;

    /// <summary>The 历史 list in the panel.</summary>
    public AssistantHistoryViewModel History { get; private set; } = null!;

    /// <summary>R31: the block in the privacy settings.</summary>
    public ConversationSavingViewModel Saving { get; private set; } = null!;

    /// <summary>Without it there is no history button.</summary>
    public bool ConversationsSupported { get; private set; }

    /// <summary>R15: 「载入更早的 200 条」 at the top.</summary>
    public RelayCommand LoadEarlierCommand { get; private set; } = null!;

    /// <summary>R26: the star under an answer; parameter: the <see cref="ChatMessage"/>.</summary>
    public RelayCommand StarCommand { get; private set; } = null!;

    /// <summary>R28: 写批注, 改批注; parameter: the <see cref="ChatMessage"/>.</summary>
    public RelayCommand EditNoteCommand { get; private set; } = null!;

    public RelayCommand SaveNoteCommand { get; private set; } = null!;

    public RelayCommand CancelNoteCommand { get; private set; } = null!;

    /// <summary>「去待确认」 under an old answer.</summary>
    public RelayCommand OpenInboxCommand { get; private set; } = null!;

    /// <summary>The panel's view scrolls: to a message (its top at the top), or to the end.</summary>
    public event Action<ChatMessage?>? ChatScrollRequested;

    /// <summary>R23: a conversation of 6 messages or more has an outline.</summary>
    public const int OutlineFrom = 6;

    public bool HasOutline => Chat.Count(m => !m.IsStatus) >= OutlineFrom;

    public bool HasEarlierMessages => _earlierMessages > 0;

    public string EarlierMessagesText => string.Format(Localizer.Get("Chat.Hist.LoadEarlier"), Math.Min(ConversationPage, _earlierMessages));

    /// <summary>R22, T26: saving is off, said above the input box.</summary>
    public bool SavingOff => _savingOff;

    /// <summary>At the end of the constructor: R14.</summary>
    private void WireConversations()
    {
        History = new AssistantHistoryViewModel(_source, _clock, this);
        Saving = new ConversationSavingViewModel(_source, ReadSavingSwitch, AskClearConversations);
        // counted when the section is opened, or shown again with the settings
        Settings.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SettingsViewModel.ShowPrivacy) && Settings.ShowPrivacy) Saving.Refresh(); };
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SettingsOpen) && SettingsOpen && Settings.ShowPrivacy) Saving.Refresh(); };
        LoadEarlierCommand = new RelayCommand(LoadEarlier);
        StarCommand = new RelayCommand(p => { if (p is ChatMessage message) ToggleStar(message); });
        EditNoteCommand = new RelayCommand(p => { if (p is ChatMessage { StoredId: not null } message) EditNote(message); });
        SaveNoteCommand = new RelayCommand(p => { if (p is ChatMessage { NoteEditing: true } message) SaveUserNote(message); });
        CancelNoteCommand = new RelayCommand(p => { if (p is ChatMessage message) EndNote(message); });
        OpenInboxCommand = new RelayCommand(() => Navigate(NavPage.Inbox));
        ConversationsSupported = _source.ConversationsSupported;
        Chat.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasOutline));
        ReadSavingSwitch();
        if (!ConversationsSupported || _source.LastConversation() is not { Messages.Count: > 0 } last) return;
        Put(last);
        _showEndWhenOpened = true;
    }

    private void ReadSavingSwitch()
    {
        _savingOff = ConversationsSupported && !_source.SaveConversations;
        OnPropertyChanged(nameof(SavingOff));
    }

    /// <summary>R32: the question says how much goes, stars and notes included.</summary>
    private void AskClearConversations()
    {
        Saving.Refresh();
        var stored = Saving.Counts;
        if (stored.Conversations == 0) return;
        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        Dialog.Open(DialogKind.ConversationsClear, Localizer.Get("Chat.Hist.Clear.Title"),
            string.Format(Localizer.Get("Chat.Hist.Clear.Body"), stored.Conversations, stored.Starred, stored.Noted),
            BuildDialogButtons(DialogKind.ConversationsClear));
    }

    /// <summary>R32: every conversation; the panel empties as for a new one. The AI notes are not touched.</summary>
    private void ClearConversations()
    {
        FinishDialog();
        var cleared = _source.ClearConversations();
        if (cleared)
        {
            History.Close();
            Stop(OnTheirWay()); // what they would be saved into is gone
            _leftTalks.Clear();
            _talk.Waiting.Clear();
            Leave();
            OnPropertyChanged(nameof(ChatIsEmpty));
            _source.NewConversation();
        }

        Saving.Refresh();
        SetToast(Localizer.Get(cleared ? "Chat.Hist.Cleared" : "Chat.Hist.Clear.Failed"));
    }

    /// <summary>The panel was opened: the first time it shows the end of what was loaded at start.</summary>
    private void PanelOpened()
    {
        if (!_showEndWhenOpened) return;
        _showEndWhenOpened = false;
        ChatScrollRequested?.Invoke(null);
    }

    // ---------- a turn goes in, its answer arrives ----------

    /// <summary>The student's line and the line that holds the answer's place, in the conversation on screen.</summary>
    private void AddTurn(ChatMessage question, ChatMessage pending)
    {
        History.Close();
        Chat.Add(question);
        Chat.Add(pending);
        _talk.Waiting.Add(new WaitingTurn(question, pending));
        OnPropertyChanged(nameof(ChatIsEmpty));
    }

    /// <summary>R5, R9: where the turn was saved goes to its own conversation, on screen or not; not saved says so (T20).</summary>
    private void TurnArrived(ChatMessage pending, AssistantReply? reply, bool answered)
    {
        var talk = _leftTalks.Append(_talk).FirstOrDefault(t => t.Waiting.Any(w => w.Answer == pending));
        if (talk is null) return;
        var turn = talk.Waiting.First(w => w.Answer == pending);
        talk.Waiting.Remove(turn);
        if (talk.Waiting.Count == 0) _leftTalks.Remove(talk);
        if (reply?.ConversationId is { } id) talk.Id = id;
        pending.NoAnswer = !answered;
        turn.Question.StoredId = reply?.QuestionId;
        pending.StoredId = reply?.MessageId;
        if (reply?.NotSaved is { } why) SetToast(string.Format(Localizer.Get("Chat.Hist.NotSaved"), why));
        History.RefreshUnlessBusy();
    }

    /// <summary>R36: the answers on screen that repeated a text just cleared are read again.</summary>
    private void RefreshClearedAnswers()
    {
        foreach (var message in Chat.Where(m => m is { IsAssistant: true, StoredId: not null }).ToList())
            if (_source.StoredMessage(message.StoredId!.Value) is { NoAnswer: false } now) message.TakeStored(now);
    }

    /// <summary>R26: written at once; when that fails the star goes back and it is said.</summary>
    private void ToggleStar(ChatMessage message)
    {
        if (message.StoredId is not { } id) return;
        message.Starred = !message.Starred;
        if (_source.SetStar(id, message.Starred)) return;
        message.Starred = !message.Starred;
        SetToast(Localizer.Get("Chat.Hist.Mark.Failed"));
    }

    /// <summary>A note begun under another answer stays open with what was typed. The pencil pressed again leaves the box as it is.</summary>
    private static void EditNote(ChatMessage message) => message.NoteEditing = true;

    /// <summary>R28: saved emptied, the note is gone. A failure keeps the box and what was typed.</summary>
    private void SaveUserNote(ChatMessage message)
    {
        if (message.StoredId is not { } id) return;
        var note = message.NoteDraft.Trim();
        if (note.Length > ChatMessage.MaxUserNote || !_source.SetReplyNote(id, note.Length == 0 ? null : note))
        {
            SetToast(Localizer.Get("Chat.Hist.Mark.Failed"));
            return;
        }

        message.UserNote = note;
        EndNote(message);
    }

    private void EndNote(ChatMessage message)
    {
        message.NoteEditing = false;
        InputFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    // ---------- another conversation on screen ----------

    /// <summary>
    /// What is on screen makes way; answers still on their way go on in their own conversation (R9, R19). With saving off nobody could
    /// ever see them, so they are stopped.
    /// </summary>
    private void Leave(long? next = null)
    {
        if (!ConversationsSupported || !_source.SaveConversations) StopWaiting();
        if (_talk.Waiting.Count > 0) _leftTalks.Add(_talk);
        _talk = _leftTalks.FirstOrDefault(t => next is not null && t.Id == next) ?? new PanelTalk { Id = next };
        _leftTalks.Remove(_talk);
        _showEndWhenOpened = false;
        SetEarlier(0);
        Chat.Clear();
    }

    /// <summary>R17: the panel empties; the conversation stays in the history.</summary>
    private void StartConversation()
    {
        History.Close();
        Leave();
        OnPropertyChanged(nameof(ChatIsEmpty));
        _source.NewConversation();
    }

    /// <summary>Puts a saved conversation on screen, with the questions still waiting in it.</summary>
    private void Put(StoredConversation saved)
    {
        Leave(saved.Id);
        SetEarlier(saved.Earlier);
        foreach (var message in saved.Messages) Chat.Add(FromStored(message));
        foreach (var turn in _talk.Waiting)
        {
            Chat.Add(turn.Question);
            Chat.Add(turn.Answer);
        }

        OnPropertyChanged(nameof(ChatIsEmpty));
        RefreshCardStates();
    }

    /// <summary>R19, R27: also while an answer is on its way. The conversation on screen is only scrolled.</summary>
    public bool OpenConversation(long id, long? messageId = null)
    {
        ChatMessage? Shown() => messageId is null ? null : Chat.FirstOrDefault(m => m.StoredId == messageId);
        var here = _talk.Id == id && _source.CurrentConversation() == id && (messageId is null || Shown() is not null);
        if (!here)
        {
            if (_source.OpenConversation(id, messageId) is not { } saved)
            {
                SetToast(Localizer.Get("Chat.Hist.Gone"));
                return false;
            }

            Put(saved);
        }

        History.Close();
        AssistantOpen = true;
        ChatScrollRequested?.Invoke(Shown());
        InputFocusRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    void IHistoryHost.ConversationDeleted(long id)
    {
        Stop(_leftTalks.Append(_talk).Where(t => t.Id == id).SelectMany(t => t.Waiting).Select(w => w.Answer)); // nowhere to be saved
        _leftTalks.RemoveAll(t => t.Id == id);
        if (_talk.Id != id) return;
        _talk.Waiting.Clear();
        Leave();
        OnPropertyChanged(nameof(ChatIsEmpty));
        _source.NewConversation();
    }

    IReadOnlyList<ChatMessage> IHistoryHost.Shown => Chat;

    void IHistoryHost.GoTo(ChatMessage message)
    {
        History.Close();
        ChatScrollRequested?.Invoke(message);
        InputFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    void IHistoryHost.Say(string text) => SetToast(text);

    void IHistoryHost.HistoryClosed() => InputFocusRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>R15: up to 200 more above; the view keeps the lines the student was looking at where they are.</summary>
    private void LoadEarlier()
    {
        if (_talk.Id is not { } id || Chat.FirstOrDefault(m => m.StoredId is not null)?.StoredId is not { } before) return;
        if (_source.EarlierMessages(id, before) is not { } page)
        {
            SetToast(Localizer.Get("Chat.Hist.Gone"));
            return;
        }

        var at = 0;
        foreach (var message in page.Messages) Chat.Insert(at++, FromStored(message));
        SetEarlier(page.Messages.Count == 0 ? 0 : page.Earlier);
        RefreshCardStates();
        History.RefreshUnlessBusy(); // the outline has the row too
    }

    private void SetEarlier(int count)
    {
        _earlierMessages = count;
        OnPropertyChanged(nameof(HasEarlierMessages));
        OnPropertyChanged(nameof(EarlierMessagesText));
    }

    /// <summary>R16: a saved message as the panel shows it again: its links open what they opened, its buttons no longer act.</summary>
    private ChatMessage FromStored(StoredChatMessage saved)
    {
        if (saved.IsUser)
            return new ChatMessage(ChatRole.User, saved.Text.Length == 0 && saved.PictureName is not null ? Localizer.Get("Assistant.Image.OnlyPicture") : saved.Text,
                at: saved.At)
            {
                IsHistoric = true,
                StoredId = saved.Id,
                WasCut = saved.Cut,
                PictureName = saved.PictureName,
                OnlyPicture = saved.Text.Length == 0,
                PictureText = saved.PictureText,
                PictureTruncated = saved.PictureCut,
            };

        var message = new ChatMessage(ChatRole.Assistant, saved.NoAnswer ? Localizer.Get("Assistant.NoAnswer") : saved.Text, at: saved.At)
        {
            IsHistoric = true,
            NoAnswer = saved.NoAnswer,
            StoredId = saved.Id,
            Starred = saved.Starred,
            UserNote = saved.UserNote,
            WasCut = saved.Cut,
            Note = saved.Notes.Count == 0 ? null : string.Join("\n", saved.Notes),
            ClashLine = saved.ClashLine,
            StampInfo = saved.Stamp,
            RouteInfo = saved.Route,
            Stamp = RouteText.Line(saved.Route, saved.Stamp),
            StampTip = RouteText.Tip(saved.Route),
        };
        message.SetOldButtons(saved.Buttons);
        message.SetSources(saved.Sources, OpenSourceAsync);
        message.SetGuide(saved.Route?.Guide, OpenGuideTopic);
        message.SetCardStates(saved.Cards.Distinct(StringComparer.Ordinal).Select(id => new CardStateLine(id, _source.ProposalTitle(id))));
        return message;
    }

    /// <summary>R16: where the proposals of old answers stand now; asked when the panel opens and when To confirm is read again.</summary>
    private void RefreshCardStates()
    {
        foreach (var same in Chat.SelectMany(m => m.CardStates).GroupBy(c => c.Reference, StringComparer.Ordinal).ToList())
        {
            ChatCardState state;
            try
            {
                state = _source.ChatCardStateOf(same.Key);
            }
            catch (Exception)
            {
                continue; // a source that cannot answer now leaves the lines as they are
            }

            foreach (var line in same) line.State = state;
        }
    }
}
