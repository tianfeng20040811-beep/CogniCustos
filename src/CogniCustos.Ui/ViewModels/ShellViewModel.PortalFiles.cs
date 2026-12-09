using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// After a course file is downloaded and added: one window saying where it was saved, with 「打开文件夹」 that selects
/// the file (real portal check, 12-06). Downloads finishing while it is open join the same window. The sentence under
/// the card stays as it was.
/// </summary>
public sealed partial class ShellViewModel
{
    private bool _savedOpen;
    private string? _lastSaved;
    private RelayCommand? _openSaved;
    private RelayCommand? _closeSaved;

    public ObservableCollection<string> SavedLines { get; } = [];

    public bool SavedOpen
    {
        get => _savedOpen;
        private set => Set(ref _savedOpen, value);
    }

    public string SavedTitle => SavedLines.Count > 1
        ? string.Format(Localizer.Get("Portal.Saved.TitleMany"), SavedLines.Count)
        : Localizer.Get("Portal.Saved.Title");

    public RelayCommand OpenSavedCommand => _openSaved ??= new RelayCommand(() =>
    {
        if (_lastSaved is { } path) _source.OpenFolder(Path.GetDirectoryName(path) ?? path, path);
        CloseSaved();
    });

    public RelayCommand CloseSavedCommand => _closeSaved ??= new RelayCommand(CloseSaved);

    /// <summary>A file was saved: say where, in the window that may already be open.</summary>
    public void ShowSaved(string name, string path)
    {
        SavedLines.Add(string.Format(Localizer.Get("Portal.Saved.Line"), name, Path.GetDirectoryName(path) ?? path));
        _lastSaved = path;
        SavedOpen = true;
        OnPropertyChanged(nameof(SavedTitle));
    }

    private void CloseSaved()
    {
        SavedOpen = false;
        SavedLines.Clear();
        OnPropertyChanged(nameof(SavedTitle));
    }
}
