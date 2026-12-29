using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 49, 5-4 R5, R6: a data folder chosen in 数据目录与更新 that already holds data is not refused any more. The section says what
/// is in it and asks; 「用它」 only changes which folder the program uses from the next start on. A folder a newer version wrote, or one
/// that cannot be read, is not used, and the line says why.
/// </summary>
public sealed partial class StorageViewModel
{
    private DataFolderLook? _found;
    private string _foundPath = string.Empty;
    private RelayCommand? _useFound;
    private RelayCommand? _leaveFound;
    private RelayCommand? _pickDataRoot;

    /// <summary>搬到另一台电脑, below 数据目录与更新.</summary>
    public DataMoveViewModel Move { get; } = new();

    /// <summary>「用它」 with the folder asked about.</summary>
    public event Action<string>? UseFolderRequested;

    /// <summary>「选文件夹…」: the view opens Windows' picker.</summary>
    public event Action? PickDataRootRequested;

    public RelayCommand PickDataRootCommand => _pickDataRoot ??= new RelayCommand(() => PickDataRootRequested?.Invoke(), () => !_copying);

    public RelayCommand UseFoundCommand => _useFound ??= new RelayCommand(() =>
    {
        if (_found is null) return;
        var path = _foundPath;
        CloseQuestion();
        UseFolderRequested?.Invoke(path);
    });

    public RelayCommand LeaveFoundCommand => _leaveFound ??= new RelayCommand(() =>
    {
        CloseQuestion();
        DataRootText = DataRootCurrent;
    });

    /// <summary>The question is on screen.</summary>
    public bool AsksToUse => _found is not null;

    public string UseQuestion => _found is not { } look
        ? string.Empty
        : string.Format(Localizer.Get("DataFolder.Ask"), DataMoveViewModel.Count("Events", look.Events), DataMoveViewModel.Count("Tasks", look.Tasks),
            DataMoveViewModel.Count("Materials", look.Materials), look.LastUsed is { } used ? WhenText.Stamp(used, DateTime.Today) : Localizer.Get("DataFolder.LastUsed.Unknown"));

    public string UseLabel => Localizer.Get("DataFolder.Use");

    public string LeaveLabel => Localizer.Get("DataFolder.Leave");

    public string PickDataRootLabel => Localizer.Get("DataFolder.Pick");

    public string PickDataRootTitle => Localizer.Get("DataFolder.Pick.Title");

    /// <summary>The folder is being looked at: the buttons wait, and nothing is said yet.</summary>
    public void BeginLook()
    {
        CloseQuestion();
        ShowStatus(string.Empty);
        IsCopying = true;
    }

    public void AskToUse(string path, DataFolderLook look)
    {
        IsCopying = false;
        (_foundPath, _found) = (path, look);
        RefreshQuestion();
    }

    private void CloseQuestion()
    {
        if (_found is null) return;
        (_foundPath, _found) = (string.Empty, null);
        RefreshQuestion();
    }

    private void RefreshQuestion()
    {
        OnPropertyChanged(nameof(AsksToUse));
        OnPropertyChanged(nameof(UseQuestion));
    }

    private void RefreshDataFolderText()
    {
        OnPropertyChanged(nameof(UseQuestion));
        OnPropertyChanged(nameof(UseLabel));
        OnPropertyChanged(nameof(LeaveLabel));
        OnPropertyChanged(nameof(PickDataRootLabel));
        Move.RefreshText();
    }
}
