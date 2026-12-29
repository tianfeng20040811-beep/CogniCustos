using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 32, R16: one proposal an old answer made, and where it stands now.</summary>
public sealed class CardStateLine(string reference, string? title) : Mvvm.ObservableObject
{
    private ChatCardState _state = ChatCardState.Waiting;

    public string Reference { get; } = reference;

    public ChatCardState State
    {
        get => _state;
        set
        {
            _state = value;
            Reword();
        }
    }

    /// <summary>T22 has 「去待确认」 beside it.</summary>
    public bool IsWaiting => _state == ChatCardState.Waiting;

    /// <summary>"「小组会」：还在待确认" — by name, so several are told apart; the state alone when it has no name any more.</summary>
    public string Text
    {
        get
        {
            var state = Localizer.Get(_state switch
            {
                ChatCardState.Waiting => "Chat.Hist.Card.Waiting",
                ChatCardState.Written => "Chat.Hist.Card.Written",
                ChatCardState.Ignored => "Chat.Hist.Card.Ignored",
                _ => "Chat.Hist.Card.Gone",
            });
            return string.IsNullOrWhiteSpace(title) ? state : string.Format(Localizer.Get("Chat.Hist.Card.Named"), title.Trim(), state);
        }
    }

    public void Reword()
    {
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(IsWaiting));
        OnPropertyChanged(nameof(Text));
    }
}

/// <summary>Design 32: what a message has once it is saved (its row, the star, the student's note), and what a loaded one shows (R16).</summary>
public sealed partial class ChatMessage
{
    private long? _storedId;
    private bool _starred;
    private string? _userNote;

    /// <summary>The row this message is saved in; null: not saved, so no star and no note (R5).</summary>
    public long? StoredId
    {
        get => _storedId;
        set
        {
            if (Set(ref _storedId, value)) OnPropertyChanged(nameof(CanMark));
        }
    }

    /// <summary>R4: the turn ended without an answer; there is nothing to star.</summary>
    public bool NoAnswer { get; set; }

    /// <summary>R26, R28: a saved answer has a star and a note button.</summary>
    public bool CanMark => IsAssistant && _storedId is not null && !NoAnswer;

    /// <summary>R26: the student's star.</summary>
    public bool Starred
    {
        get => _starred;
        set
        {
            if (!Set(ref _starred, value)) return;
            OnPropertyChanged(nameof(StarTip));
        }
    }

    public string StarTip => Localizer.Get(_starred ? "Chat.Hist.Unstar" : "Chat.Hist.Star");

    /// <summary>R28, R29: the student's own note on this answer (<see cref="Note"/> is the program's line above it).</summary>
    public string? UserNote
    {
        get => _userNote;
        set
        {
            if (!Set(ref _userNote, string.IsNullOrWhiteSpace(value) ? null : value)) return;
            OnPropertyChanged(nameof(HasUserNote));
            OnPropertyChanged(nameof(ShowsUserNote));
            OnPropertyChanged(nameof(UserNoteTip));
        }
    }

    public bool HasUserNote => _userNote is not null;

    /// <summary>R28: a note has at most this many characters.</summary>
    public const int MaxUserNote = 500;

    private bool _noteEditing;
    private string _noteDraft = string.Empty;

    /// <summary>The note is being written; the box starts with the present one.</summary>
    public bool NoteEditing
    {
        get => _noteEditing;
        set
        {
            if (value && !_noteEditing) NoteDraft = _userNote ?? string.Empty;
            if (Set(ref _noteEditing, value)) OnPropertyChanged(nameof(ShowsUserNote));
        }
    }

    public string NoteDraft
    {
        get => _noteDraft;
        set
        {
            if (Set(ref _noteDraft, value ?? string.Empty)) OnPropertyChanged(nameof(NoteCount));
        }
    }

    /// <summary>T17.</summary>
    public string NoteCount => string.Format(Localizer.Get("Chat.Hist.Note.Count"), _noteDraft.Length);

    public bool ShowsUserNote => HasUserNote && !_noteEditing;

    public string UserNoteTip => Localizer.Get(HasUserNote ? "Chat.Hist.EditNote" : "Chat.Hist.AddNote");

    /// <summary>R16: loaded from what was saved: its buttons no longer act; its links still open what they opened.</summary>
    public bool IsHistoric { get; init; }

    /// <summary>R16: the labels of the buttons that were under it, shown grey.</summary>
    public IReadOnlyList<string> OldButtons { get; private set; } = [];

    public bool HasOldButtons => OldButtons.Count > 0;

    public void SetOldButtons(IReadOnlyList<string> labels)
    {
        OldButtons = labels;
        OnPropertyChanged(nameof(OldButtons));
        OnPropertyChanged(nameof(HasOldButtons));
    }

    /// <summary>R36: the read text was cleared: what is saved now takes the place of the answer; nothing under it repeats it.</summary>
    public void TakeStored(StoredChatMessage now)
    {
        Note = now.Notes.Count == 0 ? null : string.Join("\n", now.Notes);
        if (!now.Cleared) return; // not compared by its text: a translation may be showing
        SetSources([], _ => Task.CompletedTask);
        SetUnconfirmed([], _ => { });
        SetChoices(null, _ => { });
        SetChip(null, _ => { });
        SetOldButtons([]);
        SetTranslate(null, null); // a translation of it is the same text once more
        Text = now.Text;
        ClashLine = null;
        MailFileGroups.Clear();
        OnPropertyChanged(nameof(HasMailFiles));
        SetMailFileMaterials(null, _ => Task.CompletedTask);
    }

    /// <summary>R16: where each proposal of this answer stands now.</summary>
    public ObservableCollection<CardStateLine> CardStates { get; } = [];

    public bool HasCardStates => CardStates.Count > 0;

    public void SetCardStates(IEnumerable<CardStateLine> lines)
    {
        CardStates.Clear();
        foreach (var line in lines) CardStates.Add(line);
        OnPropertyChanged(nameof(HasCardStates));
    }

    /// <summary>The file name of the picture sent with it.</summary>
    public string? PictureName { get; init; }

    /// <summary>The picture was sent without a word.</summary>
    public bool OnlyPicture { get; init; }

    /// <summary>T18: a loaded message names its picture; only the picture's text was kept.</summary>
    public bool HasPictureName => IsHistoric && PictureName is not null;

    public string PictureNameText => PictureName is null ? string.Empty : string.Format(Localizer.Get("Chat.Hist.Picture"), PictureName);

    /// <summary>R7, T21: the text was cut when it was saved.</summary>
    public bool WasCut { get; init; }

    /// <summary>R16: the time alone for a message of today, the day before it for an older one, written as everywhere (design 25, S4).</summary>
    private static string TimeText(DateTime at) =>
        at.Date == DateTime.Today ? at.ToString("HH:mm", CultureInfo.InvariantCulture) : WhenText.Stamp(at, DateTime.Today);

    /// <summary>A language switch: the words the program puts beside a saved message.</summary>
    public void RewordSaved()
    {
        OnPropertyChanged(nameof(Time));
        OnPropertyChanged(nameof(StarTip));
        OnPropertyChanged(nameof(UserNoteTip));
        OnPropertyChanged(nameof(PictureNameText));
        foreach (var line in CardStates) line.Reword();
    }
}
