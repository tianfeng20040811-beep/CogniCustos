using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>What the dialog is currently asking.</summary>
public enum DialogKind
{
    None,
    IncomingDecision,
    Info,
    LocalModelDelete,
    IgnoreConfirm,
    Composer,
    NoteChoice,
    NoteEdit,
    PendingEdit,

    /// <summary>The school portal's "sign out and clear": asked once, because it deletes the browser folder.</summary>
    PortalSignOut,

    /// <summary>清空记录 in the privacy settings: the second step, because the rows cannot be brought back.</summary>
    PortalLogClear,

    /// <summary>Design 03, 5.5: the 30-day question about the recycle bin, also 全部清理.</summary>
    PortalBinAsk,

    /// <summary>立即删除 one recycle-bin entry.</summary>
    PortalBinDelete,

    /// <summary>清除读到的门户内容.</summary>
    PortalClear,

    /// <summary>Design 06, F6: an unconfirmed piece, shown as the application read it.</summary>
    RawMaterial,
    /// <summary>Design 21, Y4: closing the window while something would be lost.</summary>
    QuitAsk,

    /// <summary>Design 26, R18: open a class link that is not on a usual meeting site, or is not encrypted.</summary>
    OpenLink,

    /// <summary>Design 39, Z3: 清除读到的邮件和网页原文, the second step.</summary>
    ReadTextClear,

    /// <summary>删除 a mail account: asked once, because its app password is deleted too and cannot be shown again.</summary>
    MailAccountRemove,

    /// <summary>Design 32, R32: 清空对话记录, the second step.</summary>
    ConversationsClear,

    /// <summary>An entry of the next seven days, pressed: the whole of it, to change or delete (user, 12-24).</summary>
    EntryEdit,

    /// <summary>It was deleted, and it was one thing with a task: whether the task goes too.</summary>
    EntryPairedTask,
}

/// <summary>One button in the dialog footer. A danger button (it cannot be undone) is red, not the accent.</summary>
public sealed record DialogButton(string Text, RelayCommand Command, bool Primary = false, bool Danger = false)
{
    public bool IsFilled => Primary && !Danger;
}

/// <summary>
/// The single dialog surface used by every flow (incoming decision and its edit form, ignore
/// confirmation, the AI composer and the note choice/editor). Keeping one surface
/// means one layout, one backdrop and one Esc rule.
/// </summary>
public sealed class DialogViewModel : ObservableObject
{
    private DialogKind _kind = DialogKind.None;
    private string _title = string.Empty;
    private string _body = string.Empty;
    private bool _showComposer;
    private bool _showEditor;
    private string _editorText = string.Empty;
    private string _composerText = string.Empty;
    private bool _bodyWithEntry;
    private InboxEntry? _entry;
    private PendingEditViewModel? _form;
    private string _rememberText = string.Empty;
    private bool _remember;
    private string _editorError = string.Empty;
    private Kept? _under;

    /// <summary>A dialog as it was, with what was typed in it.</summary>
    private sealed record Kept(DialogKind Kind, string Title, string Body, IReadOnlyList<DialogButton> Buttons, bool Composer, bool Editor,
        string EditorText, string ComposerText, InboxEntry? Entry, PendingEditViewModel? Form, bool BodyWithEntry, bool Stays, string RememberText, bool Remember);

    public DialogViewModel()
    {
        CancelCommand = new RelayCommand(() => RequestClose?.Invoke());

        Buttons = [];
    }

    /// <summary>Raised when the user wants the dialog gone (cancel / Esc / backdrop).</summary>
    public event Action? RequestClose;

    public ObservableCollection<DialogButton> Buttons { get; }

    public RelayCommand CancelCommand { get; }

    public DialogKind Kind => _kind;

    public bool IsOpen => _kind != DialogKind.None;

    /// <summary>
    /// User test 12-07: a press on the dark layer closes the dialog the way Esc does, deciding nothing; not while the student
    /// types in it (a message, a note, a correction), so a stray press does not lose the words.
    /// </summary>
    // pre-push review 12-07: nor a notice opened with stays (the start-up notice is said once; the click that brings
    // the window forward must not close it unread)
    public bool ClosesOnBackdrop => IsOpen && !ShowComposer && !ShowEditor && !HasForm && !_stays;

    private bool _stays;

    public string Title => _title;

    public string Body => _body;

    /// <summary>
    /// The item a decision is about, when the dialog was opened from one: the dialog shows the
    /// same tag, time, place and source lines as its row instead of a one-line summary.
    /// </summary>
    public InboxEntry? Entry => _entry;

    public bool HasEntry => _entry is not null;

    /// <summary>The edit form of a pending item, while it is open.</summary>
    public PendingEditViewModel? Form => _form;

    public bool HasForm => _form is not null;

    /// <summary>
    /// The body line. Next to an item it is left out (the item says it all), unless the question needs it
    /// (a portal card: "it may appear again the next time the portal is read").
    /// </summary>
    public bool ShowBody => (_entry is null || _bodyWithEntry) && !string.IsNullOrWhiteSpace(_body);

    public bool ShowComposer
    {
        get => _showComposer;
        private set => Set(ref _showComposer, value);
    }

    public bool ShowEditor
    {
        get => _showEditor;
        private set => Set(ref _showEditor, value);
    }

    public string EditorText
    {
        get => _editorText;
        set => Set(ref _editorText, value);
    }

    public string ComposerText
    {
        get => _composerText;
        set => Set(ref _composerText, value);
    }

    /// <summary>Why the text in the editor was not stored; empty: nothing went wrong.</summary>
    public string EditorError
    {
        get => _editorError;
        set
        {
            if (Set(ref _editorError, value)) OnPropertyChanged(nameof(HasEditorError));
        }
    }

    public bool HasEditorError => _editorError.Length > 0;

    /// <summary>What is typed in this dialog's editor, on top or under a question asked over it; null when it is not open.</summary>
    public string? TypedIn(DialogKind kind) =>
        _kind == kind && _showEditor ? _editorText : _under is { Editor: true } under && under.Kind == kind ? under.EditorText : null;

    /// <summary>
    /// A question asked over the open dialog (closing the window while a note is being written): <see cref="BackToUnder"/>
    /// brings that one back as it was. Asked twice, the first dialog is still the one underneath.
    /// </summary>
    public void OpenOver(DialogKind kind, string title, string body, IEnumerable<DialogButton> buttons)
    {
        var under = _kind == kind ? _under
            : IsOpen ? new Kept(_kind, _title, _body, Buttons.ToList(), _showComposer, _showEditor, _editorText, _composerText, _entry, _form, _bodyWithEntry, _stays, _rememberText, _remember)
            : null;
        Open(kind, title, body, buttons);
        _under = under;
    }

    /// <summary>Back to the dialog a question was asked over; false when there is none.</summary>
    public bool BackToUnder()
    {
        if (_under is not { } was) return false;
        Open(was.Kind, was.Title, was.Body, was.Buttons, was.Composer, was.Editor, was.EditorText, was.ComposerText, was.Entry, was.Form, was.BodyWithEntry, was.Stays, was.RememberText);
        Remember = was.Remember;
        return true;
    }

    /// <summary>Design 26, R18: a tick box under the body ("don't ask again for this site"); empty: none.</summary>
    public string RememberText => _rememberText;

    public bool ShowRemember => _rememberText.Length > 0;

    public bool Remember
    {
        get => _remember;
        set => Set(ref _remember, value);
    }

    public void Open(DialogKind kind, string title, string body,
        IEnumerable<DialogButton> buttons, bool composer = false, bool editor = false,
        string editorText = "", string composerText = "", InboxEntry? entry = null, PendingEditViewModel? form = null,
        bool bodyWithEntry = false, bool stays = false, string remember = "")
    {
        _kind = kind;
        _under = null;
        EditorError = string.Empty;
        _rememberText = remember;
        Remember = false;
        _stays = stays;
        _form = form;
        _title = title;
        _body = body;
        _entry = entry;
        _bodyWithEntry = bodyWithEntry;
        ShowComposer = composer;
        ShowEditor = editor;
        EditorText = editorText;
        ComposerText = composerText;

        Buttons.Clear();
        foreach (var button in buttons) Buttons.Add(button);

        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Body));
        OnPropertyChanged(nameof(Entry));
        OnPropertyChanged(nameof(HasEntry));
        OnPropertyChanged(nameof(ShowBody));
        OnPropertyChanged(nameof(Form));
        OnPropertyChanged(nameof(HasForm));
        OnPropertyChanged(nameof(RememberText));
        OnPropertyChanged(nameof(ShowRemember));
    }

    public void Close()
    {
        _kind = DialogKind.None;
        _under = null;
        EditorError = string.Empty;
        _rememberText = string.Empty;
        Remember = false;
        OnPropertyChanged(nameof(RememberText));
        OnPropertyChanged(nameof(ShowRemember));
        _stays = false;
        _entry = null;
        _form = null;
        _bodyWithEntry = false;
        Buttons.Clear();
        ShowComposer = false;
        ShowEditor = false;
        ComposerText = string.Empty;
        EditorText = string.Empty;
        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(Entry));
        OnPropertyChanged(nameof(HasEntry));
        OnPropertyChanged(nameof(ShowBody));
        OnPropertyChanged(nameof(Form));
        OnPropertyChanged(nameof(HasForm));
    }

    /// <summary>Language switch: re-read the button labels the dialog was opened with.</summary>
    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid() => EditorError = string.Empty;

    public void RefreshText(Func<DialogKind, IEnumerable<DialogButton>> rebuild)
    {
        if (!IsOpen) return;
        var buttons = rebuild(_kind).ToList();
        if (buttons.Count == 0) return;

        Buttons.Clear();
        foreach (var button in buttons) Buttons.Add(button);
        OnPropertyChanged(nameof(ComposerPrompt));
    }

    public string ComposerPrompt => Localizer.Get("Composer.Prompt");
}
