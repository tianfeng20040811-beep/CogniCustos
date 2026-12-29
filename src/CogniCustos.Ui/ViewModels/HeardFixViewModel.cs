using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-6: what dictation heard after the known words were put right.</summary>
public sealed record VoiceFix(string Text, IReadOnlyList<(string From, string To)> Changes);

/// <summary>The three boxes the microphone writes into.</summary>
public enum VoiceBox { Input, Dialog, Reader }

/// <summary>
/// Design 47, 3-6 (R5): the line under the box the words went into, 「按读音改了 1 处：狂选 → 框选」, and the button that puts
/// back what was heard. It stays until the box is sent or emptied.
/// </summary>
public sealed class HeardFixViewModel : ObservableObject
{
    /// <summary>
    /// Names of pages and functions a student says, by their text key; the Chinese name is the one put right. No name of two
    /// characters but 框选: short ones sound like everyday words (设置, 任务) and would change correct sentences.
    /// </summary>
    public static readonly string[] NameKeys =
    [
        "Voice.Term.Select", "Voice.Term.Unchecked", "Nav.Inbox", "Nav.Knowledge", "Reader.Title", "Plan.Title", "Study.Map.Title", "Review.Export.FileName",
        "Settings.Email.Header", "Settings.Web.Header", "Section.Portal", "Section.Model", "Portal.Bin.Title", "Reader.Quick.Name.deep",
        "Reader.Quick.Name.mindmap",
    ];

    private readonly List<(string Heard, VoiceFix Fix)> _phrases = [];
    private readonly Func<VoiceBox, string> _read;
    private readonly Action<VoiceBox, string> _write;
    private VoiceBox _box;

    public HeardFixViewModel(Func<VoiceBox, string> read, Action<VoiceBox, string> write)
    {
        _read = read;
        _write = write;
        UndoCommand = new RelayCommand(Undo);
    }

    public RelayCommand UndoCommand { get; }

    public bool InInput => _phrases.Count > 0 && _box == VoiceBox.Input;
    public bool InDialog => _phrases.Count > 0 && _box == VoiceBox.Dialog;
    public bool InReader => _phrases.Count > 0 && _box == VoiceBox.Reader;

    public string Text
    {
        get
        {
            var all = _phrases.SelectMany(p => p.Fix.Changes).ToList();
            return all.Count == 0 ? string.Empty
                : string.Format(Localizer.Get("Voice.Fixed"), all.Count, string.Join(Localizer.Get("Voice.Fixed.Between"), all.Select(c => c.From + " → " + c.To)));
        }
    }

    internal void Add(VoiceBox box, string heard, VoiceFix fix)
    {
        if (fix.Changes.Count == 0) return;
        if (box != _box) _phrases.Clear();
        _box = box;
        _phrases.Add((heard, fix));
        Notify();
    }

    /// <summary>The box changed: once it is empty (sent, or cleared by hand) there is nothing left to put back.</summary>
    internal void BoxChanged(VoiceBox box)
    {
        if (_phrases.Count > 0 && box == _box && _read(box).Trim().Length == 0) Clear();
    }

    /// <summary>The words as heard. A phrase edited since then gets only its changed words back, where they still stand.</summary>
    private void Undo()
    {
        var text = _read(_box);
        foreach (var (heard, fix) in Enumerable.Reverse(_phrases))
        {
            if (Last(text, fix.Text, heard) is { } whole) { text = whole; continue; }
            foreach (var (from, to) in fix.Changes.Reverse()) text = Last(text, to, from) ?? text;
        }

        var box = _box;
        Clear();
        _write(box, text);
    }

    private static string? Last(string text, string find, string put)
    {
        var at = text.LastIndexOf(find, StringComparison.Ordinal);
        return at < 0 ? null : text[..at] + put + text[(at + find.Length)..];
    }

    private void Clear()
    {
        _phrases.Clear();
        Notify();
    }

    internal void Notify()
    {
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(InInput));
        OnPropertyChanged(nameof(InDialog));
        OnPropertyChanged(nameof(InReader));
    }
}
