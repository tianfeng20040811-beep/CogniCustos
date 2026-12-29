using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One line of the environment check; a line that starts with the failed mark is shown in the alert colour.</summary>
public sealed record EnvCheckLine(string Text, bool Failed);

/// <summary>
/// Design 24, 4.1: 「检查这台电脑」 in Settings › General. The shell runs the check (in the background, R4f) and hands the
/// lines back; nothing is kept on disk.
/// </summary>
public sealed class EnvCheckViewModel : ObservableObject
{
    private bool _running;

    public EnvCheckViewModel()
    {
        RunCommand = new RelayCommand(() => RunRequested?.Invoke(), () => !_running);
        CopyCommand = new RelayCommand(() => CopyRequested?.Invoke(CopyText), () => Lines.Count > 0);
    }

    public ObservableCollection<EnvCheckLine> Lines { get; } = [];

    public RelayCommand RunCommand { get; }

    public RelayCommand CopyCommand { get; }

    /// <summary>The shell runs the check.</summary>
    public event Action? RunRequested;

    /// <summary>The page puts the text on the clipboard.</summary>
    public event Action<string>? CopyRequested;

    public bool IsRunning => _running;

    public bool HasResult => Lines.Count > 0;

    public string RunText => Localizer.Get(_running ? "EnvCheck.Running" : "EnvCheck.Run");

    /// <summary>The lines as they are, one per line, for pasting into a message.</summary>
    public string CopyText => string.Join("\r\n", Lines.Select(l => l.Text));

    public void Begin()
    {
        _running = true;
        Lines.Clear();
        Changed();
    }

    public void End(IReadOnlyList<string> lines)
    {
        _running = false;
        Lines.Clear();
        foreach (var line in lines.Where(l => !string.IsNullOrWhiteSpace(l)))
            Lines.Add(new EnvCheckLine(line, line.StartsWith("[没通过]", StringComparison.Ordinal) || line.StartsWith("[Failed]", StringComparison.Ordinal)));
        Changed();
    }

    /// <summary>The lines are in the language the check ran in (12-24, real window: fourteen Chinese lines on the English page): one more press says them again.</summary>
    internal void ForgetSaid()
    {
        if (_running || Lines.Count == 0) return;
        Lines.Clear();
        Changed();
    }

    public void RefreshText() => OnPropertyChanged(nameof(RunText));

    private void Changed()
    {
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(RunText));
        RunCommand.RaiseCanExecuteChanged();
        CopyCommand.RaiseCanExecuteChanged();
    }
}
