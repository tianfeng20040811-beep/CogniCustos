using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 54, R4: the parts the student folded away, kept for the next card and the next start.</summary>
public sealed partial class ShellViewModel : IFoldMemory
{
    private Dictionary<string, bool>? _partsOpen;

    private Dictionary<string, bool> PartsOpen => _partsOpen ??= new(_source.PartsOpen(), StringComparer.Ordinal);

    public bool? PartOpen(string part) => PartsOpen.TryGetValue(part, out var open) ? open : null;

    public void SetPartOpen(string part, bool open)
    {
        if (PartOpen(part) == open) return;
        PartsOpen[part] = open;
        _source.SetPartOpen(part, open); // a choice that cannot be kept never breaks the card
    }
}
