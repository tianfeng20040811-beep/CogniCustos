namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 29, section 4: one entry of the speech language dropdown.</summary>
public sealed class SpeechLanguageItem(string key, string text)
{
    public string Key { get; } = key;
    public string Text { get; } = text;
    public override string ToString() => Text;
}
