using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 32: the saved conversations for the window. Only a source told so by the window saves (<see cref="UseConversations"/>, R3); the
/// command line asks through the same source and keeps nothing. A failure to read or write is logged and answered as "not done".
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    /// <summary>The window is up: turns are saved while the student's switch is on.</summary>
    public void UseConversations()
    {
        ConversationsSupported = true;
        _rt.KeepConversations = SaveConversations;
    }

    public bool ConversationsSupported { get; private set; }

    public bool SaveConversations => SettingsStore.Load(_rt.SettingsPath).SaveConversations;

    public string? SetSaveConversations(bool on)
    {
        try
        {
            SettingsStore.Update(_rt.SettingsPath, s => s with { SaveConversations = on });
            _rt.KeepConversations = ConversationsSupported && on;
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public StoredConversation? LastConversation() => !ConversationsSupported || !_rt.KeepConversations ? null
        : Kept(() => _rt.Conversations.Latest() is { } id ? OpenConversation(id) : null, null);

    public StoredConversation? OpenConversation(long id, long? reachMessageId = null) =>
        Kept(() => _rt.OpenConversation(id) ? Stored(id, _rt.Conversations.Messages(id, reachId: reachMessageId)) : null, null);

    public StoredConversation? EarlierMessages(long id, long beforeMessageId) =>
        Kept(() => Stored(id, _rt.Conversations.Messages(id, beforeId: beforeMessageId)), null);

    public StoredChatMessage? StoredMessage(long id) => Kept(() => _rt.Conversations.Message(id) is { } m ? Stored(m) : null, null);

    public long? CurrentConversation() => _rt.CurrentConversation;

    public IReadOnlyList<ConversationRow> Conversations() =>
        Kept<IReadOnlyList<ConversationRow>>(() => _rt.Conversations.List()
            .Select(c => new ConversationRow(c.Id, c.Title, c.UpdatedAt.LocalDateTime, c.Messages, c.Starred, c.Noted)).ToList(), []);

    public bool RenameConversation(long id, string title) => Kept(() => _rt.Conversations.Rename(id, title), false);

    public bool DeleteConversation(long id) => Kept(() =>
    {
        _rt.DeleteConversation(id);
        return true;
    }, false);

    public bool SetStar(long messageId, bool on) => Kept(() => _rt.Conversations.SetStar(messageId, on), false);

    public bool SetReplyNote(long messageId, string? note) => Kept(() => _rt.Conversations.SetNote(messageId, note, DateTimeOffset.Now), false);

    public IReadOnlyList<StarRow> StarredReplies() =>
        Kept<IReadOnlyList<StarRow>>(() => _rt.Conversations.Starred()
            .Select(s => new StarRow(s.ConversationId, s.MessageId, ConversationStore.Clip(s.Text, 60), s.Title, s.At.LocalDateTime)).ToList(), []);

    public ConversationCounts ConversationCounts() => Kept(() =>
    {
        var t = _rt.Conversations.Totals();
        return new ConversationCounts(t.Conversations, t.Messages, t.Starred, t.Noted);
    }, new ConversationCounts(0, 0, 0, 0));

    public bool ClearConversations() => Kept(() =>
    {
        _rt.ClearConversations();
        return true;
    }, false);

    public string? ProposalTitle(string reference) => Kept(() => _rt.Gate.Get(reference)?.Title, null);

    private T Kept<T>(Func<T> read, T otherwise)
    {
        try
        {
            return read();
        }
        catch (Exception ex)
        {
            _rt.LogLine("conversations: " + ex.Message);
            return otherwise;
        }
    }

    private StoredConversation Stored(long id, ConversationPage page) =>
        new(id, _rt.Conversations.Get(id)?.Title ?? string.Empty, page.Messages.Select(Stored).ToList(), page.Earlier);

    /// <summary>One row for the panel: the stamp, the route and the sources are worded as under a new answer.</summary>
    internal StoredChatMessage Stored(ConversationMessage m)
    {
        var x = m.Extra;
        var route = RouteTrace.FromJson(x?.Route);
        return new StoredChatMessage(m.Id, m.IsUser, m.IsUser ? m.Text : SandboxStore.AnswerShown(m.Text), m.At.LocalDateTime)
        {
            Cut = x?.Cut == true,
            NoAnswer = !m.IsUser && x?.State == "none",
            Cleared = !m.IsUser && x?.State == "cleared",
            Starred = m.Starred,
            UserNote = m.Note,
            PictureName = x?.Picture?.Name,
            PictureText = x?.Picture?.Text,
            PictureCut = x?.Picture?.Cut == true,
            Notes = x?.Notes ?? [],
            ClashLine = x?.Clash,
            Route = RouteOf(route),
            Stamp = route is not null ? StampOfRoute(route)
                : x?.Served is "program" ? new AnswerStamp("program", string.Empty, false)
                : x?.Served is "standby" ? new AnswerStamp("none", string.Empty, false)
                : x?.Served is { } by ? StampOf(by) with { FellBack = x.FellBack }
                : null,
            Sources = x?.Sources is { } sources ? SourcesOf(sources) : [],
            Cards = x?.Cards ?? [],
            Buttons = x?.Buttons ?? [],
        };
    }

    /// <summary>Where the turn was saved goes with the answer.</summary>
    private static AssistantReply Saved(AssistantReply answer, ChatReply reply) =>
        answer with { ConversationId = reply.ConversationId, MessageId = reply.MessageId, QuestionId = reply.QuestionId, NotSaved = reply.NotSaved };
}
