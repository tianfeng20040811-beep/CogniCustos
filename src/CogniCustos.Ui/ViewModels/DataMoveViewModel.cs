using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 49, 5-4 R1–R4: Settings › 存储与数据 › 搬到另一台电脑. The student chooses an empty folder or a USB stick; the section says how
/// much goes along and where to, which material files cannot be found, and what is done again over there; 「开始复制」 copies and checks.
/// The data folder in use stays in use. The look and the copy run off the UI thread, and the copy can be cancelled.
/// </summary>
public sealed class DataMoveViewModel : ObservableObject
{
    private enum Step { Idle, Planning, Ready, Copying }

    private Step _step;
    private Func<IShellDataSource?> _source = () => null;
    private DataMovePreview? _plan;
    private bool _withMaterials = true;
    private int _percent;
    private CancellationTokenSource? _cancel;
    private int _run;

    /// <summary>The line at the end, made again when the language changes.</summary>
    private Func<string>? _result;
    private bool _failed;
    private string? _doneFolder;
    private IReadOnlyList<string> _notCopied = [];

    public DataMoveViewModel()
    {
        PickCommand = new RelayCommand(() => PickRequested?.Invoke(), () => _step is Step.Idle or Step.Ready);
        StartCommand = new RelayCommand(() => _ = CopyAsync(), () => CanStart);
        CancelCommand = new RelayCommand(Cancel);
        OpenCommand = new RelayCommand(() =>
        {
            if (_doneFolder is { } folder) _source()?.OpenFolder(folder, null);
        });
    }

    internal void Attach(Func<IShellDataSource?> source) => _source = source;

    /// <summary>The view opens Windows' folder picker and hands the choice to <see cref="ChosenAsync"/>.</summary>
    public event Action? PickRequested;

    /// <summary>Something new shows below the button: the view scrolls to it (the section is the last on the page).</summary>
    public event Action? Shown;

    public RelayCommand PickCommand { get; }

    public RelayCommand StartCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand OpenCommand { get; }

    public string Header => Localizer.Get("DataMove.Header");

    public string Note => Localizer.Get("DataMove.Note");

    public string PickLabel => Localizer.Get("DataMove.Pick");

    public string PickTitle => Localizer.Get("DataMove.Pick.Title");

    public string StartLabel => Localizer.Get("DataMove.Start");

    public string CancelLabel => Localizer.Get("DataMove.Cancel");

    public string OpenLabel => Localizer.Get("Storage.OpenFolder");

    /// <summary>The panel with what goes along: from the choice until the copy ends.</summary>
    public bool ShowsPlan => _plan is { Problem: null } && _step is Step.Ready or Step.Copying;

    public bool IsCopying => _step == Step.Copying;

    public bool IsReady => _step == Step.Ready;

    /// <summary>「正在算…」 or how far the copy is.</summary>
    public string BusyText => _step switch
    {
        Step.Planning => Localizer.Get("DataMove.Planning"),
        Step.Copying => string.Format(Localizer.Get("DataMove.Copying"), _percent),
        _ => string.Empty,
    };

    public bool IsBusy => _step is Step.Planning or Step.Copying;

    public string ToText => _plan is { } p ? string.Format(Localizer.Get("DataMove.To"), p.Folder) : string.Empty;

    public string DataText => _plan is { } p ? string.Format(Localizer.Get("DataMove.Data"), StorageViewModel.SizeOf(p.DataBytes)) : string.Empty;

    public bool HasMaterials => _plan is { Materials: > 0 };

    public string MaterialsText => _plan is { } p
        ? string.Format(Localizer.Get("DataMove.Materials"), Count("Files", p.Materials), StorageViewModel.SizeOf(p.MaterialBytes))
        : string.Empty;

    /// <summary>R3: ticked at first; unticked, the files stay here.</summary>
    public bool WithMaterials
    {
        get => _withMaterials;
        set
        {
            if (!Set(ref _withMaterials, value)) return;
            OnPropertyChanged(nameof(LeavesMaterials));
            RefreshRoom();
        }
    }

    public bool LeavesMaterials => HasMaterials && !_withMaterials;

    public string LeavesMaterialsText => Localizer.Get("DataMove.Materials.Left");

    /// <summary>R3: the files that are nowhere, named; they do not stop the copy.</summary>
    public IReadOnlyList<string> Missing => _plan?.Missing ?? [];

    public bool HasMissing => Missing.Count > 0;

    public string MissingText => string.Format(Localizer.Get("DataMove.Missing"), Count("Files", Missing.Count));

    /// <summary>R2: what is done again on the other computer.</summary>
    public string NotTakenText => Localizer.Get("DataMove.NotTaken");

    /// <summary>Not enough room for what is ticked: said before the copy, and 「开始复制」 waits.</summary>
    public string RoomText => _plan is { Free: { } free } && free < Needed
        ? string.Format(Localizer.Get("DataMove.Room"), StorageViewModel.SizeOf(free), StorageViewModel.SizeOf(Needed))
        : string.Empty;

    public bool HasRoomText => RoomText.Length > 0;

    private long Needed => _plan is { } p ? p.DataBytes + (_withMaterials ? p.MaterialBytes : 0) : 0;

    private bool CanStart => _step == Step.Ready && !HasRoomText;

    public string ResultText => _result?.Invoke() ?? string.Empty;

    public bool HasResult => _result is not null && !IsBusy;

    public bool ResultFailed => HasResult && _failed;

    public bool ResultDone => HasResult && !_failed;

    public bool CanOpen => HasResult && _doneFolder is not null;

    public IReadOnlyList<string> NotCopied => _notCopied;

    public bool HasNotCopied => HasResult && _notCopied.Count > 0;

    public string NotCopiedText => string.Format(Localizer.Get("DataMove.NotCopied"), Count("Files", _notCopied.Count));

    /// <summary>"3 tasks", "1 task", 「3 条任务」.</summary>
    internal static string Count(string what, int count) =>
        string.Format(Localizer.Get("DataMove.Count." + what + (count == 1 ? ".One" : string.Empty)), count);

    /// <summary>A place was chosen: what would go there is worked out in the background.</summary>
    public async Task ChosenAsync(string folder)
    {
        if (_source() is not { } source || _step is Step.Planning or Step.Copying) return;
        var run = ++_run;
        (_plan, _result, _doneFolder, _notCopied) = (null, null, null, []);
        _withMaterials = true;
        GoTo(Step.Planning);
        DataMovePreview plan;
        try
        {
            plan = await Task.Run(() => source.PlanDataMove(folder)).ConfigureAwait(true);
        }
        catch (Exception)
        {
            plan = new DataMovePreview(folder, 0, 0, 0, [], Problem: "DataMove.Problem.Failed");
        }

        if (run != _run) return;
        _plan = plan;
        if (plan.Problem is { } problem) Say(() => Localizer.Get(problem), failed: true);
        GoTo(plan.Problem is null ? Step.Ready : Step.Idle);
    }

    private async Task CopyAsync()
    {
        if (!CanStart || _source() is not { } source) return;
        var run = ++_run;
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        _percent = 0;
        (_result, _doneFolder, _notCopied) = (null, null, []);
        GoTo(Step.Copying);
        var progress = new Progress<double>(f =>
        {
            if (run != _run || _step != Step.Copying) return;
            _percent = (int)Math.Round(Math.Clamp(f, 0, 1) * 100);
            OnPropertyChanged(nameof(BusyText));
        });
        DataMoveResult result;
        try
        {
            var with = _withMaterials;
            result = await Task.Run(() => source.MoveDataOut(with, progress, cancel.Token)).ConfigureAwait(true);
        }
        catch (Exception)
        {
            result = new DataMoveResult("DataMove.Problem.Failed", null, null, []);
        }
        finally
        {
            _cancel = null;
        }

        if (result is { Problem: null, Folder: { } folder, Copied: { } copied })
        {
            (_doneFolder, _notCopied) = (folder, result.NotCopied);
            Say(() => DoneText(copied, folder), failed: false);
        }
        else
        {
            var problem = result.Problem ?? "DataMove.Problem.Failed";
            Say(() => Localizer.Get(problem), failed: true);
        }

        _plan = null;
        GoTo(Step.Idle);
    }

    /// <summary>Pictures and the cut-off check: the made-up plan at once, or the made-up result with one file left out.</summary>
    internal void ShowSample(DemoShellDataSource demo, bool done)
    {
        _plan = demo.MovePlan with { Folder = demo.MoveResult.Folder! };
        if (done && demo.MoveResult.Copied is { } copied)
        {
            (_plan, _doneFolder, _notCopied) = (null, demo.MoveResult.Folder, [@"D:\made-up\CST334\Tutorial 5 answers.docx"]);
            Say(() => DoneText(copied, demo.MoveResult.Folder!), failed: false);
        }

        GoTo(done ? Step.Idle : Step.Ready);
    }

    private static string DoneText(DataFolderLook copied, string folder) => string.Format(Localizer.Get("DataMove.Done"), Count("Events", copied.Events),
        Count("Tasks", copied.Tasks), Count("Materials", copied.Materials), folder);

    /// <summary>「取消」: before the copy the panel closes; during it the copy stops and leaves nothing there.</summary>
    private void Cancel()
    {
        if (_step == Step.Copying)
        {
            _cancel?.Cancel();
            return;
        }

        _run++;
        _plan = null;
        GoTo(Step.Idle);
    }

    private void Say(Func<string> text, bool failed) => (_result, _failed) = (text, failed);

    private void GoTo(Step step)
    {
        _step = step;
        RefreshText();
        if (ShowsPlan || HasResult) Shown?.Invoke();
    }

    private void RefreshRoom()
    {
        OnPropertyChanged(nameof(RoomText));
        OnPropertyChanged(nameof(HasRoomText));
        StartCommand.RaiseCanExecuteChanged();
    }

    public void RefreshText()
    {
        OnAllPropertiesChanged(); // every text and every state of the section
        PickCommand.RaiseCanExecuteChanged();
        StartCommand.RaiseCanExecuteChanged();
    }
}
