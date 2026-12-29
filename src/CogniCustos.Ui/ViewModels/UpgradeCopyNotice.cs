using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// What stands beside a clear (ruling of 12-24, pending line 2640): the copy from before an upgrade still has what was cleared, the day it goes by itself,
/// and a button that deletes it now in two presses. On the privacy page it stands for as long as there is such a copy.
/// </summary>
public sealed class UpgradeCopyNotice : ObservableObject
{
    private readonly Func<int?> _daysLeft;
    private readonly bool _always;
    private int? _days;
    private bool _armed;
    private Func<string>? _outcome;
    private Avalonia.Threading.DispatcherTimer? _disarm;

    public UpgradeCopyNotice(Func<int?> daysLeft, bool always = false)
    {
        (_daysLeft, _always) = (daysLeft, always);
        DeleteCommand = new RelayCommand(Delete);
        CancelCommand = new RelayCommand(Disarm);
    }

    /// <summary>Deletes the copy; true when it is gone.</summary>
    public event Func<bool>? DeleteRequested;

    public bool HasCopy => _days is not null;

    public bool Shows => HasCopy || _outcome is not null;

    public string Text => _outcome?.Invoke() ?? Still(_days, _always);

    public bool Armed
    {
        get => _armed;
        private set
        {
            if (!Set(ref _armed, value)) return;
            OnPropertyChanged(nameof(Label));
        }
    }

    public string Label => Localizer.Get(_armed ? "Storage.Models.Armed" : "UpgradeCopy.DeleteNow");

    public RelayCommand DeleteCommand { get; }
    public RelayCommand CancelCommand { get; }

    /// <summary>「升级以前的那些，在升级前的备份里还有，到 1月23日 自动删除。」; empty when there is no copy.</summary>
    public static string Still(int? daysLeft, bool always = false)
    {
        if (daysLeft is not { } days) return string.Empty;
        var key = always ? "UpgradeCopy.Holds" : "UpgradeCopy.Still";
        return days <= 0 ? Localizer.Get(key + ".Next") : string.Format(Localizer.Get(key), WhenText.StampDay(DateTime.Today.AddDays(days), DateTime.Today));
    }

    /// <summary>Something was cleared, or the page was opened: is there a copy that still has it?</summary>
    public void Look()
    {
        Disarm();
        try
        {
            _days = _daysLeft();
        }
        catch (Exception)
        {
            _days = null;   // nothing is said that was not seen
        }

        _outcome = null;
        Reword();
    }

    /// <summary>The page was left.</summary>
    public void Hide()
    {
        if (!Shows) return;
        Disarm();
        (_days, _outcome) = (null, null);
        Reword();
    }

    public void Reword()
    {
        OnPropertyChanged(nameof(HasCopy));
        OnPropertyChanged(nameof(Shows));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Label));
    }

    private void Delete()
    {
        if (!HasCopy) return;
        if (!Armed)
        {
            Armed = true;
            try
            {
                _disarm?.Stop();
                _disarm = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
                _disarm.Tick += (_, _) => Disarm();
                _disarm.Start();
            }
            catch (InvalidOperationException) { /* no dispatcher (tests): the arming simply stays */ }
            return;
        }

        Disarm();
        var done = DeleteRequested?.Invoke() == true;
        if (done) _days = null;
        _outcome = () => Localizer.Get(done ? "Storage.UpgradeCopy.Deleted" : "Storage.Models.Failed");
        Reword();
    }

    private void Disarm()
    {
        _disarm?.Stop();
        Armed = false;
    }
}
