using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 门户: one seed address, one sign-in, one "scan now" button. Everything else (which pages, which
/// dates, how the cards are made) belongs to the portal reader; this page only shows the state and
/// reports what happened, so the interface stays thin enough for someone else to restyle later.
/// </summary>
public sealed class PortalViewModel : ObservableObject
{
    private string _seed = string.Empty;
    private string _status = string.Empty;
    private bool _busy;

    public PortalViewModel()
    {
        SaveSeedCommand = new RelayCommand(() => SaveSeedRequested?.Invoke(Seed.Trim()));
        SignInCommand = new RelayCommand(() => _ = RunAsync(SignInRequestedAsync), () => !Busy);
        ScanCommand = new RelayCommand(() => _ = RunAsync(ScanRequestedAsync), () => !Busy);
    }

    public RelayCommand SaveSeedCommand { get; }
    public RelayCommand SignInCommand { get; }
    public RelayCommand ScanCommand { get; }

    public event Action<string>? SaveSeedRequested;
    public Func<Task<string>>? SignInRequestedAsync;
    public Func<Task<string>>? ScanRequestedAsync;

    /// <summary>The course-site dashboard ("https://…/sidang2627/my/").</summary>
    public string Seed
    {
        get => _seed;
        set => Set(ref _seed, value);
    }

    public string Status
    {
        get => _status;
        private set
        {
            if (!Set(ref _status, value)) return;
            OnPropertyChanged(nameof(HasStatus));
        }
    }

    public bool HasStatus => !string.IsNullOrEmpty(_status);

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (!Set(ref _busy, value)) return;
            OnPropertyChanged(nameof(CanUseButtons));
            OnPropertyChanged(nameof(SignInText));
            OnPropertyChanged(nameof(ScanText));
            SignInCommand.RaiseCanExecuteChanged();
            ScanCommand.RaiseCanExecuteChanged();
        }
    }

    public bool CanUseButtons => !_busy;

    public string SignInText => Localizer.Get(_busy ? "Settings.Portal.Working" : "Settings.Portal.SignIn");
    public string ScanText => Localizer.Get(_busy ? "Settings.Portal.Working" : "Settings.Portal.Scan");
    public string Note => Localizer.Get("Settings.Portal.Note");

    public void SetSeed(string seed) => Seed = seed ?? string.Empty;

    public void ShowStatus(string text) => Status = text ?? string.Empty;

    private async Task RunAsync(Func<Task<string>>? work)
    {
        if (work is null || Busy) return;
        Busy = true;
        try
        {
            ShowStatus(await work().ConfigureAwait(true));
        }
        finally
        {
            Busy = false;
        }
    }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(SignInText));
        OnPropertyChanged(nameof(ScanText));
        OnPropertyChanged(nameof(Note));
    }
}
