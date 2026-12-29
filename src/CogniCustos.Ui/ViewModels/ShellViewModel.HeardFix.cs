namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-6: the words dictation put right, under the box they went into.</summary>
public sealed partial class ShellViewModel
{
    private HeardFixViewModel? _heardFix;

    public HeardFixViewModel HeardFix => _heardFix ??= WireHeardFix();

    private HeardFixViewModel WireHeardFix()
    {
        var line = new HeardFixViewModel(BoxText, SetBoxText);
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(InputText)) line.BoxChanged(VoiceBox.Input); };
        Dialog.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DialogViewModel.ComposerText)) line.BoxChanged(VoiceBox.Dialog); };
        Reader.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ReaderViewModel.Question)) line.BoxChanged(VoiceBox.Reader); };
        return line;
    }

    private string BoxText(VoiceBox box) => box switch
    {
        VoiceBox.Dialog => Dialog.ComposerText,
        VoiceBox.Reader => Reader.Question,
        _ => InputText,
    } ?? string.Empty;

    private void SetBoxText(VoiceBox box, string text)
    {
        if (box == VoiceBox.Dialog) Dialog.ComposerText = text;
        else if (box == VoiceBox.Reader) Reader.Question = text;
        else InputText = text;
    }

    /// <summary>One phrase heard: known words put right, then added to the box.</summary>
    private void AddHeard(VoiceBox box, string heard) => AddHeard(box, heard, _source.FixHeard(heard));

    internal void AddHeard(VoiceBox box, string heard, VoiceFix fix)
    {
        var had = BoxText(box);
        SetBoxText(box, had.Trim().Length == 0 ? fix.Text : had.TrimEnd() + " " + fix.Text);
        HeardFix.Add(box, heard, fix);
    }
}
