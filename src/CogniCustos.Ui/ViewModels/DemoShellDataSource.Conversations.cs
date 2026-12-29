using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 32: saved conversations in the demo, in memory only; none at the start.</summary>
public sealed partial class DemoShellDataSource
{
    private sealed class DemoConversation
    {
        public long Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; }
        public List<StoredChatMessage> Messages { get; } = [];
    }

    private const int DemoPage = 200;
    private readonly List<DemoConversation> _conversations = [];
    private DemoConversation _conversation = new();
    private long _lastConversationId;
    private long _lastMessageId;

    public bool ConversationsSupported => true;

    public bool SaveConversations { get; private set; } = true;

    public string? SetSaveConversations(bool on)
    {
        if (on && !SaveConversations) _conversation = new DemoConversation(); // R22
        SaveConversations = on;
        return null;
    }

    /// <summary>For screenshots and tests: a conversation said earlier. Its messages get their ids here.</summary>
    public long AddConversation(string title, DateTime at, IEnumerable<StoredChatMessage> messages)
    {
        var made = new DemoConversation { Id = ++_lastConversationId, Title = title, UpdatedAt = at };
        made.Messages.AddRange(messages.Select(m => m with { Id = ++_lastMessageId }));
        _conversations.Add(made);
        return made.Id;
    }

    public void NewConversation() => _conversation = new DemoConversation();

    public StoredConversation? LastConversation() =>
        SaveConversations && _conversations.MaxBy(c => c.UpdatedAt) is { } last ? OpenConversation(last.Id) : null;

    public StoredConversation? OpenConversation(long id, long? reachMessageId = null)
    {
        if (_conversations.FirstOrDefault(c => c.Id == id) is not { } found) return null;
        _conversation = found;
        var from = Math.Max(0, found.Messages.Count - DemoPage);
        if (reachMessageId is { } reach && found.Messages.FindIndex(m => m.Id == reach) is >= 0 and var at) from = Math.Min(from, at);
        return new StoredConversation(id, found.Title, found.Messages.Skip(from).ToList(), from);
    }

    public StoredConversation? EarlierMessages(long id, long beforeMessageId)
    {
        if (_conversations.FirstOrDefault(c => c.Id == id) is not { } found) return null;
        var to = Math.Max(0, found.Messages.FindIndex(m => m.Id == beforeMessageId));
        var from = Math.Max(0, to - DemoPage);
        return new StoredConversation(id, found.Title, found.Messages.GetRange(from, to - from), from);
    }

    public long? CurrentConversation() => _conversation.Id == 0 ? null : _conversation.Id;

    public IReadOnlyList<ConversationRow> Conversations() => _conversations.OrderByDescending(c => c.UpdatedAt)
        .Select(c => new ConversationRow(c.Id, c.Title, c.UpdatedAt, c.Messages.Count, c.Messages.Count(m => m.Starred), c.Messages.Count(m => m.UserNote is not null)))
        .ToList();

    public bool RenameConversation(long id, string title)
    {
        if (_conversations.FirstOrDefault(c => c.Id == id) is not { } found || title.Trim().Length == 0) return false;
        found.Title = title.Trim();
        return true;
    }

    public bool DeleteConversation(long id)
    {
        _conversations.RemoveAll(c => c.Id == id);
        if (_conversation.Id == id) _conversation = new DemoConversation();
        return true;
    }

    public bool SetStar(long messageId, bool on) => Change(messageId, m => m with { Starred = on });

    public bool SetReplyNote(long messageId, string? note) =>
        note is not { Length: > 500 } && Change(messageId, m => m with { UserNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim() });

    public IReadOnlyList<StarRow> StarredReplies() => _conversations
        .SelectMany(c => c.Messages.Where(m => m.Starred).Select(m => new StarRow(c.Id, m.Id, m.Text.Length > 60 ? m.Text[..60] + "…" : m.Text, c.Title, m.At)))
        .OrderByDescending(s => s.At).ToList();

    public ConversationCounts ConversationCounts()
    {
        var all = Conversations();
        return new ConversationCounts(all.Count, all.Sum(c => c.Messages), all.Sum(c => c.Starred), all.Sum(c => c.Noted));
    }

    public bool ClearConversations()
    {
        _conversations.Clear();
        _conversation = new DemoConversation();
        return true;
    }

    private bool Change(long messageId, Func<StoredChatMessage, StoredChatMessage> change)
    {
        foreach (var c in _conversations)
        {
            if (c.Messages.FindIndex(m => m.Id == messageId) is not (>= 0 and var at)) continue;
            c.Messages[at] = change(c.Messages[at]);
            return true;
        }

        return false;
    }

    /// <summary>One turn saved the runtime's way: into the conversation it was asked in, once the answer is there.</summary>
    private async Task<AssistantReply?> KeptAsync(string said, string? picture, Func<Task<AssistantReply?>> answer)
    {
        var into = _conversation;
        var reply = await answer().ConfigureAwait(true);
        if (!SaveConversations) return reply;
        if (into.Id == 0)
        {
            into.Id = ++_lastConversationId;
            var line = said.Length > 0 ? string.Join(' ', said.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                : string.Format(CultureInfo.InvariantCulture, Localizer.Get("Chat.Hist.Picture.Name"), picture);
            into.Title = line.Length > 24 ? line[..24] + "…" : line;
            _conversations.Add(into);
        }

        into.UpdatedAt = DateTime.Now;
        var question = new StoredChatMessage(++_lastMessageId, true, said, DateTime.Now)
        {
            PictureName = picture,
            PictureText = picture is null ? null : Localizer.Get("Demo.Image.Text"),
        };
        var text = reply is null ? string.Empty : reply is { Answer.Length: 0, Plan: { } plan } ? StudyPlanText.Reply(plan, false) : reply.Answer;
        var kept = new StoredChatMessage(++_lastMessageId, false, text, DateTime.Now)
        {
            NoAnswer = text.Length == 0,
            Notes = reply?.Notes ?? [],
            ClashLine = reply?.ClashLine,
            Stamp = reply?.Stamp,
            Route = reply?.Route,
            Sources = reply?.Sources ?? [],
            Cards = reply?.Cards ?? [],
            Buttons = reply?.Choices ?? [],
        };
        into.Messages.Add(question);
        into.Messages.Add(kept);
        return reply is null ? null : reply with { ConversationId = into.Id, MessageId = kept.Id, QuestionId = question.Id };
    }
}
