namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 32, R18: one saved conversation in the history list.</summary>
public sealed record ConversationRow(long Id, string Title, DateTime UpdatedAt, int Messages, int Starred, int Noted);

/// <summary>One saved message as the panel shows it again (R16).</summary>
public sealed record StoredChatMessage(long Id, bool IsUser, string Text, DateTime At)
{
    /// <summary>R7: the text was cut when it was saved.</summary>
    public bool Cut { get; init; }

    /// <summary>R4: the turn ended without an answer.</summary>
    public bool NoAnswer { get; init; }

    /// <summary>R36: the answer went when the read text was cleared; the text says only that.</summary>
    public bool Cleared { get; init; }

    public bool Starred { get; init; }

    /// <summary>The student's own note on this answer.</summary>
    public string? UserNote { get; init; }

    /// <summary>R6: the picture sent with the message: its file name and the text read from it.</summary>
    public string? PictureName { get; init; }
    public string? PictureText { get; init; }
    public bool PictureCut { get; init; }

    public IReadOnlyList<string> Notes { get; init; } = [];
    public string? ClashLine { get; init; }
    public AnswerStamp? Stamp { get; init; }
    public AnswerRoute? Route { get; init; }
    public IReadOnlyList<AnswerSourceInfo> Sources { get; init; } = [];

    /// <summary>The proposals this answer made, by id; the panel asks where each stands now.</summary>
    public IReadOnlyList<string> Cards { get; init; } = [];

    /// <summary>The labels of the buttons that were under the answer.</summary>
    public IReadOnlyList<string> Buttons { get; init; } = [];
}

/// <summary>Messages of one conversation, oldest first; <paramref name="Earlier"/>: how many of it come before them (R15).</summary>
public sealed record StoredConversation(long Id, string Title, IReadOnlyList<StoredChatMessage> Messages, int Earlier);

/// <summary>R27: a starred answer in the list of all of them.</summary>
public sealed record StarRow(long ConversationId, long MessageId, string Text, string Title, DateTime At);

/// <summary>R31, R32: what is saved.</summary>
public sealed record ConversationCounts(int Conversations, int Messages, int Starred, int Noted);

/// <summary>Design 32: the saved conversations with the assistant. By default a source keeps none.</summary>
public partial interface IShellDataSource
{
    /// <summary>Whether this source can save conversations at all; without it there is no history button.</summary>
    bool ConversationsSupported => false;

    /// <summary>R31: the student's switch.</summary>
    bool SaveConversations => false;

    /// <summary>R22: turned on again, the next turn begins a new saved conversation. Null on success, else why it was not kept.</summary>
    string? SetSaveConversations(bool on) => CogniCustos.Ui.Localization.Localizer.Get("Chat.Hist.Unsupported");

    /// <summary>R14: the conversation to go on with when the program starts, already opened; null: none, or saving is off.</summary>
    StoredConversation? LastConversation() => null;

    /// <summary>
    /// R19: a saved conversation goes on, its last turns are the assistant's background again. With <paramref name="reachMessageId"/> as
    /// much of it as it takes to show that message (R27). Null: it is not there any more.
    /// </summary>
    StoredConversation? OpenConversation(long id, long? reachMessageId = null) => null;

    /// <summary>R15: the messages just before one.</summary>
    StoredConversation? EarlierMessages(long id, long beforeMessageId) => null;

    /// <summary>One saved message as it is now (R36: the text of an answer may have been cleared); null: not there any more.</summary>
    StoredChatMessage? StoredMessage(long id) => null;

    /// <summary>The saved conversation the next question goes into; null while it is not saved yet.</summary>
    long? CurrentConversation() => null;

    /// <summary>R18: every saved conversation, the newest first.</summary>
    IReadOnlyList<ConversationRow> Conversations() => [];

    /// <summary>R20. False: not saved.</summary>
    bool RenameConversation(long id, string title) => false;

    /// <summary>R21: the conversation and all its messages. False: nothing was deleted.</summary>
    bool DeleteConversation(long id) => false;

    /// <summary>R26. False: not saved.</summary>
    bool SetStar(long messageId, bool on) => false;

    /// <summary>R28; null or empty takes the note away. False: not saved.</summary>
    bool SetReplyNote(long messageId, string? note) => false;

    /// <summary>R27: every starred answer, the newest first.</summary>
    IReadOnlyList<StarRow> StarredReplies() => [];

    ConversationCounts ConversationCounts() => new(0, 0, 0, 0);

    /// <summary>R32: every conversation, star and note. False: it failed and nothing was deleted.</summary>
    bool ClearConversations() => false;

    /// <summary>What a proposal is called, for a line about it under an old answer; null: not known any more.</summary>
    string? ProposalTitle(string reference) => null;
}
