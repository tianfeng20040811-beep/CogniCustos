using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One source tag under an answer (design 06, 5.5): the material's name, its page for originals, and a click that
/// always goes somewhere (R29). A material removed since turns the tag pale and unclickable.
/// </summary>
public sealed class SourceChip : ObservableObject
{
    private readonly Func<SourceChip, Task> _open;
    private bool _gone;

    public SourceChip(AnswerSourceInfo source, bool extra, Func<SourceChip, Task> open)
    {
        Source = source;
        IsExtra = extra;
        _open = open;
        OpenCommand = new RelayCommand(() => _ = _open(this), () => !_gone);
    }

    public AnswerSourceInfo Source { get; }

    /// <summary>Beyond the first four: shown only after 「还有 N 处」.</summary>
    public bool IsExtra { get; }

    public string Label => Source.Name;

    private bool IsRecording => Source.Origin == KnowledgeOrigin.Recording;

    /// <summary>A recording's text is shown by the minute and says that nobody checked it (design 47, 3-7).</summary>
    public string PageText => Source.Page is { } page ? "· " + string.Format(Localizer.Get(IsRecording ? "Source.Minute" : "Source.Page"), page) : string.Empty;

    public bool HasPage => Source.Page is not null;

    public string Tip => _gone ? Localizer.Get("Source.Gone")
        : Localizer.Get(IsRecording ? "Source.Tip.Recording" : Source.Page is null ? "Source.Tip.View" : "Source.Tip.Open")
          + (Source.ByMeaning ? "\n" + Localizer.Get("Source.Tip.Meaning") : string.Empty);

    public bool IsGone
    {
        get => _gone;
        set
        {
            if (!Set(ref _gone, value)) return;
            OnPropertyChanged(nameof(Tip));
            OnPropertyChanged(nameof(Opacity));
            OpenCommand.RaiseCanExecuteChanged();
        }
    }

    public double Opacity => _gone ? 0.5 : 1.0;

    public RelayCommand OpenCommand { get; }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(PageText));
        OnPropertyChanged(nameof(Tip));
    }
}
