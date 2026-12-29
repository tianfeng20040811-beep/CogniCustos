using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Writing a note on the today page: its card's "+", a row's 「修改」, and the editor both open.</summary>
public sealed partial class ShellViewModel
{
    private void BeginNewNote()
    {
        _dialogItem = null;
        _dialogCard = Cards[2];
        _dialogOrigin = DialogOrigin.Note;
        OpenDialog(DialogKind.NoteEdit, Localizer.Get("Dialog.NewNote"), string.Empty, editor: true);
    }

    private void EditNote() =>
        OpenDialog(DialogKind.NoteEdit, Localizer.Get("Dialog.EditTitle"), string.Empty,
            editor: true, editorText: _dialogItem?.Title ?? string.Empty);

    /// <summary>What is in the editor is not what is stored: a changed note, or a new one with words in it.</summary>
    private bool NoteChanged(string typed) => NoteText.AsOne(typed) != NoteText.AsOne(_dialogItem?.Title);

    /// <summary>A note is being written and is not saved, also while the question about closing lies over it.</summary>
    private bool HasUnsavedNote => Dialog.TypedIn(DialogKind.NoteEdit) is { } typed && NoteChanged(typed);

    private void SaveNote()
    {
        var typed = Dialog.EditorText;
        if (NoteChanged(typed))
        {
            if (_source.NoteEdited(_dialogItem, typed) is { } failure)
            {
                Dialog.EditorError = failure; // the editor stays open with the words
                return;
            }

            if (_dialogItem is { } item) item.Title = NoteText.AsOne(typed);
            Cards[2].Refresh();
        }

        FinishDialog();
    }
}
