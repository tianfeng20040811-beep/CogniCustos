using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 32, R18: 今天, 昨天 or 更早 above its conversations.</summary>
public sealed record HistoryHeader(string Text);

/// <summary>Design 32, R18, R20, R21: one saved conversation in the list, renamed and deleted in place.</summary>
public sealed class HistoryRow : ObservableObject
{
    public const int MaxTitle = 60;

    private readonly ConversationRow _info;
    private string _title;
    private string _editText = string.Empty;
    private bool _editing;
    private bool _armed;

    public HistoryRow(ConversationRow info, string line, bool current, Action<HistoryRow> open, Action<HistoryRow> edit,
        Action<HistoryRow> save, Action<HistoryRow> delete)
    {
        _info = info;
        _title = info.Title;
        Line = line;
        IsCurrent = current;
        OpenCommand = new RelayCommand(() => open(this));
        RenameCommand = new RelayCommand(() => edit(this));
        SaveNameCommand = new RelayCommand(() => save(this));
        CancelNameCommand = new RelayCommand(() => Editing = false);
        DeleteCommand = new RelayCommand(() => delete(this));
    }

    public long Id => _info.Id;

    public DateTime UpdatedAt => _info.UpdatedAt;

    public string Title
    {
        get => _title;
        set => Set(ref _title, value);
    }

    /// <summary>"14:05 · 6 条".</summary>
    public string Line { get; }

    /// <summary>T5: the conversation the next question goes into.</summary>
    public bool IsCurrent { get; }

    /// <summary>The name is being changed; the box starts with the present one.</summary>
    public bool Editing
    {
        get => _editing;
        set
        {
            if (value) EditText = _title;
            if (Set(ref _editing, value)) OnPropertyChanged(nameof(NotEditing));
        }
    }

    public bool NotEditing => !_editing;

    public string EditText
    {
        get => _editText;
        set => Set(ref _editText, value ?? string.Empty);
    }

    /// <summary>R21: 删除 was pressed once; the next press deletes.</summary>
    public bool Armed
    {
        get => _armed;
        set
        {
            if (Set(ref _armed, value)) OnPropertyChanged(nameof(NotArmed));
        }
    }

    public bool NotArmed => !_armed;

    /// <summary>T8; with the numbers when a star or a note goes with it.</summary>
    public string ArmedText => _info.Starred + _info.Noted > 0
        ? string.Format(Localizer.Get("Chat.Hist.Delete.Again.Marks"), _info.Starred, _info.Noted)
        : Localizer.Get("Chat.Hist.Delete.Again");

    public RelayCommand OpenCommand { get; }
    public RelayCommand RenameCommand { get; }
    public RelayCommand SaveNameCommand { get; }
    public RelayCommand CancelNameCommand { get; }
    public RelayCommand DeleteCommand { get; }
}

/// <summary>Design 32, R24: one sentence of the student's in the outline; a press shows it at the top of the conversation.</summary>
public sealed record OutlineRow(string Text, string Time, RelayCommand OpenCommand);

/// <summary>Design 32, R27: a starred answer of any conversation; a press opens its conversation at it.</summary>
public sealed record StarredRow(string Text, string From, RelayCommand OpenCommand);

/// <summary>What the history needs from the panel it sits in.</summary>
public interface IHistoryHost
{
    /// <summary>Shows a saved conversation; with a message, scrolled to it. False: it is not there any more.</summary>
    bool OpenConversation(long id, long? messageId = null);

    /// <summary>A conversation was deleted; the panel empties when it was showing it.</summary>
    void ConversationDeleted(long id);

    /// <summary>The messages in the panel, oldest first.</summary>
    IReadOnlyList<ChatMessage> Shown { get; }

    /// <summary>R25: scrolls to one of them.</summary>
    void GoTo(ChatMessage message);

    void Say(string text);

    /// <summary>The list closed without a choice: the keyboard goes back to the input box.</summary>
    void HistoryClosed();
}

/// <summary>Design 32, 3.3 and 3.4: the saved conversations (R18–R21), or the outline of the one on screen (R24, R25), in the conversation's place; never both.</summary>
public sealed partial class AssistantHistoryViewModel : ObservableObject
{
    private enum Showing { Nothing, History, Outline }

    private readonly IShellDataSource _source;
    private readonly Func<DateTime> _clock;
    private readonly IHistoryHost _host;
    private Showing _showing;

    public AssistantHistoryViewModel(IShellDataSource source, Func<DateTime> clock, IHistoryHost host)
    {
        _source = source;
        _clock = clock;
        _host = host;
        ToggleHistoryCommand = new RelayCommand(() => Show(IsHistory ? Showing.Nothing : Showing.History));
        ToggleOutlineCommand = new RelayCommand(() => Show(IsOutline ? Showing.Nothing : Showing.Outline));
        BackCommand = new RelayCommand(() => Show(Showing.Nothing));
        ConversationsTabCommand = new RelayCommand(() => StarsTab = false);
        StarsTabCommand = new RelayCommand(() => StarsTab = true);
    }

    /// <summary>The 历史 button: opens the list, and closes it again.</summary>
    public RelayCommand ToggleHistoryCommand { get; }

    /// <summary>The 目录 button.</summary>
    public RelayCommand ToggleOutlineCommand { get; }

    /// <summary>「返回对话」.</summary>
    public RelayCommand BackCommand { get; }

    /// <summary>The list has the conversation's place.</summary>
    public bool IsOpen => _showing != Showing.Nothing;

    public bool IsHistory => _showing == Showing.History;

    public bool IsOutline => _showing == Showing.Outline;

    public string Title => Localizer.Get(IsOutline ? "Chat.Hist.Outline" : "Chat.Hist.Title");

    private void Show(Showing what)
    {
        if (_showing == what) return;
        _showing = what;
        Refresh();
        RaiseShowing();
        if (what == Showing.Nothing) _host.HistoryClosed();
    }

    private void RaiseShowing()
    {
        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(IsHistory));
        OnPropertyChanged(nameof(IsOutline));
        RaisePages();
        OnPropertyChanged(nameof(Title));
    }

    /// <summary>Something else takes the place (a question was asked, a conversation opened): closed without moving the keyboard.</summary>
    public void Close()
    {
        if (_showing == Showing.Nothing) return;
        _showing = Showing.Nothing;
        Refresh();
        RaiseShowing();
    }

    /// <summary>Escape: a name being changed or a delete pressed once first, then the list.</summary>
    public void StepBack()
    {
        if (Rows.FirstOrDefault(r => r.Editing) is { } editing) editing.Editing = false;
        else if (Rows.Any(r => r.Armed)) Disarm();
        else BackCommand.Execute(null);
    }

    // ---------- the two pages of the history (R27, T12) ----------

    private bool _starsTab;

    public RelayCommand ConversationsTabCommand { get; }

    public RelayCommand StarsTabCommand { get; }

    /// <summary>「星标」 instead of 「对话」; the list opens where it was left.</summary>
    public bool StarsTab
    {
        get => _starsTab;
        private set
        {
            if (!Set(ref _starsTab, value)) return;
            Refresh();
            RaisePages();
        }
    }

    public bool ShowConversations => IsHistory && !_starsTab;

    public bool ShowStars => IsHistory && _starsTab;

    public ObservableCollection<StarredRow> Stars { get; } = [];

    public bool NoStars => ShowStars && Stars.Count == 0;

    private void RaisePages()
    {
        OnPropertyChanged(nameof(ShowConversations));
        OnPropertyChanged(nameof(ShowStars));
    }

    private void RefreshStars()
    {
        Stars.Clear();
        if (!ShowStars) return;
        var today = _clock().Date;
        foreach (var star in _source.StarredReplies())
        {
            var (conversation, message) = (star.ConversationId, star.MessageId);
            Stars.Add(new StarredRow(string.Join(' ', Mvvm.MarkdownText.Plain(star.Text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
                star.Title + " · " + WhenText.StampDay(star.At, today), new RelayCommand(() =>
                {
                    if (!_host.OpenConversation(conversation, message)) Refresh();
                })));
        }
    }

    // ---------- the conversations (R18) ----------

    /// <summary>Headers and rows in one list, newest first, so a long history is only drawn where it is looked at.</summary>
    public ObservableCollection<object> Items { get; } = [];

    public IEnumerable<HistoryRow> Rows => Items.OfType<HistoryRow>();

    public bool NoConversations => ShowConversations && Items.Count == 0;

    /// <summary>Reads the open list again; nothing is kept while it is closed.</summary>
    public void Refresh()
    {
        RefreshOutline();
        RefreshStars();
        Items.Clear();
        if (ShowConversations)
        {
            var today = _clock().Date;
            var current = _source.CurrentConversation();
            string? group = null;
            foreach (var row in _source.Conversations())
            {
                var day = row.UpdatedAt.Date;
                var header = Localizer.Get(day >= today ? "Chat.Hist.Today" : day == today.AddDays(-1) ? "Chat.Hist.Yesterday" : "Chat.Hist.Earlier");
                if (header != group) Items.Add(new HistoryHeader(group = header));
                Items.Add(new HistoryRow(row, LineOf(row, today), row.Id == current, Open, Edit, SaveName, Delete));
            }
        }

        OnPropertyChanged(nameof(NoConversations));
        OnPropertyChanged(nameof(NoStars));
    }

    /// <summary>A turn was saved while the list is open: read again, unless a name or a delete is in the middle.</summary>
    public void RefreshUnlessBusy()
    {
        if (IsOpen && !Rows.Any(r => r.Editing || r.Armed)) Refresh();
    }

    // ---------- the outline (R24, R25) ----------

    /// <summary>R24 says 20 characters: Chinese ones. Twenty letters of English are three words, and the row has room for twice as many (12-24).</summary>
    public const int OutlineChars = 20;

    public ObservableCollection<OutlineRow> Outline { get; } = [];

    private bool _starredOnly;

    /// <summary>R27, T11: only the sentences whose answer has a star.</summary>
    public bool StarredOnly
    {
        get => _starredOnly;
        set
        {
            if (Set(ref _starredOnly, value)) RefreshOutline();
        }
    }

    public bool NoStarsHere => IsOutline && _starredOnly && Outline.Count == 0;

    private void RefreshOutline()
    {
        Outline.Clear();
        if (IsOutline)
        {
            var shown = _host.Shown;
            for (var i = 0; i < shown.Count; i++)
            {
                if (!shown[i].IsUser) continue;
                if (_starredOnly && !shown.Skip(i + 1).TakeWhile(m => !m.IsUser).Any(m => m.Starred)) continue;
                var said = shown[i];
                Outline.Add(new OutlineRow(OutlineText(said), said.Time, new RelayCommand(() => _host.GoTo(said))));
            }
        }

        OnPropertyChanged(nameof(NoStarsHere));
    }

    private static string OutlineText(ChatMessage said) => OutlineLine(said.PictureName is { } picture && said.OnlyPicture
        ? string.Format(Localizer.Get("Chat.Hist.Picture.Name"), picture)
        : string.Join(' ', said.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    public static string OutlineLine(string line)
    {
        var (width, cut) = (0, 0);
        while (cut < line.Length && (width += line[cut] < 0x2E80 ? 1 : 2) <= OutlineChars * 2) cut++;
        if (cut == line.Length) return line;
        // never half of a character that takes two places (an emoji)
        return line[..(char.IsHighSurrogate(line[cut - 1]) ? cut - 1 : cut)].TrimEnd() + "…";
    }

    private static string LineOf(ConversationRow row, DateTime today) =>
        (row.UpdatedAt.Date >= today.AddDays(-1) ? row.UpdatedAt.ToString("HH:mm", CultureInfo.InvariantCulture) : WhenText.Stamp(row.UpdatedAt, today))
        + " · " + string.Format(Localizer.Get("Chat.Hist.Count"), row.Messages);

    private void Open(HistoryRow row)
    {
        if (!_host.OpenConversation(row.Id)) Refresh();
    }

    private void Edit(HistoryRow row)
    {
        Disarm();
        foreach (var other in Rows.Where(r => r != row)) other.Editing = false;
        row.Editing = true;
    }

    /// <summary>R20: trimmed, at most 60 characters; an empty one is not saved.</summary>
    private void SaveName(HistoryRow row)
    {
        var name = string.Join(' ', row.EditText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length == 0 || name == row.Title)
        {
            row.Editing = false;
            return;
        }

        if (!_source.RenameConversation(row.Id, name))
        {
            _host.Say(Localizer.Get("Chat.Hist.Rename.Failed"));
            return;
        }

        row.Title = name;
        row.Editing = false;
    }

    /// <summary>R21: the first press asks, the second deletes the conversation and its messages.</summary>
    private void Delete(HistoryRow row)
    {
        if (!row.Armed)
        {
            Disarm();
            foreach (var other in Rows) other.Editing = false;
            row.Armed = true;
            return;
        }

        if (!_source.DeleteConversation(row.Id))
        {
            Disarm();
            _host.Say(Localizer.Get("Chat.Hist.Delete.Failed"));
            return;
        }

        _host.ConversationDeleted(row.Id);
        Refresh();
        _host.Say(string.Format(Localizer.Get("Chat.Hist.Deleted"), row.Title));
    }

    /// <summary>A press anywhere but on the row takes 「再点一次删除」 back.</summary>
    public void Disarm(HistoryRow? except = null)
    {
        foreach (var row in Rows.Where(r => r.Armed && r != except)) row.Armed = false;
    }

    /// <summary>A language switch.</summary>
    public void RefreshText()
    {
        Refresh();
        OnAllPropertiesChanged();
    }
}
