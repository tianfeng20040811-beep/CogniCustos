namespace CogniCustos.Ui.ViewModels;

/// <summary>The notes of the today page's card are one text, the notes section of the AI notes: one paragraph is one note.</summary>
public static class NoteText
{
    // Enter on the AI notes page stores "\r\n": two notes written there are two here
    public static List<string> Notes(string? stored) =>
        (stored ?? string.Empty).Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>
    /// One note as it is kept. An empty line inside it would make two notes of it when it is read again (review 12-23, 12);
    /// a line with a space in it looks the same and does not.
    /// </summary>
    public static string AsOne(string? text)
    {
        var note = (text ?? string.Empty).Replace("\r\n", "\n").Trim();
        return note.Length == 0 ? note : string.Join('\n', note.Split('\n').Select(line => line.Trim().Length == 0 ? " " : line.TrimEnd()));
    }

    /// <summary>
    /// The stored text with one note written: a new one (<paramref name="was"/> null) at the end, else in the place of the one it
    /// was; an empty text takes the note out. The assistant or the AI notes page may have written since the card was drawn: a note
    /// that is not there any more is added, so nothing typed is lost and nothing of the others changes.
    /// </summary>
    /// <param name="at">Where the card had it, for two notes with the same words.</param>
    public static string Change(string? stored, string? was, int at, string? text)
    {
        var notes = Notes(stored);
        var note = AsOne(text);
        var place = was is null ? -1 : at >= 0 && at < notes.Count && notes[at] == was ? at : notes.IndexOf(was);
        if (note.Length == 0)
        {
            if (place >= 0) notes.RemoveAt(place);
        }
        else if (place < 0) notes.Add(note);
        else notes[place] = note;
        return string.Join("\n\n", notes);
    }
}
