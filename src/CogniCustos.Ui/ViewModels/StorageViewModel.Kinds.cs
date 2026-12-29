using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-7 A: the table on Settings › 存储与数据, above 数据目录与更新. Each kind says how much space it takes, where it is and
/// whether it can be cleared. The sizes are counted off the UI thread, with 「正在算…」 meanwhile. A clear goes back to the shell, which
/// owns the confirmations that already exist: 隐私设置's dialog for the text read, AI 笔记's two presses and words for its records.
/// </summary>
public sealed partial class StorageViewModel
{
    private bool _counting;

    /// <summary>The six kinds, in the design's order; 升级前的备份 after the data it is a copy of, only while there is one.</summary>
    public IReadOnlyList<StorageKindRow> Kinds => _kinds ??= AllKinds.Where(r => r.Kind != StorageKind.UpgradeCopy || r.Facts is not null).ToList();

    private List<StorageKindRow>? _kinds;

    private List<StorageKindRow> AllKinds => _allKinds ??= Enum.GetValues<StorageKind>().Select(k => new StorageKindRow(this, k)).ToList();

    private List<StorageKindRow>? _allKinds;

    /// <summary>The models this program downloaded, under the 下载的模型 row.</summary>
    public ObservableCollection<DownloadedModelRow> Models { get; } = [];

    public StorageKindRow Row(StorageKind kind) => AllKinds.First(r => r.Kind == kind);

    /// <summary>Milliseconds on a steady clock; a test sets its own (as <see cref="OfflineViewModel.Today"/>).</summary>
    public Func<long> Ticks { get; set; } = () => Environment.TickCount64;

    /// <summary>The page opened, or a clear finished: the shell counts in the background and calls <see cref="SetKinds"/>.</summary>
    public event Action? CountRequested;

    /// <summary>The second press of a two-press clear (扫描页认出的字, the AI's records).</summary>
    public event Action<StorageKind>? ClearRequested;

    /// <summary>读到的原文: the shell opens 隐私设置's own dialog.</summary>
    public event Action? ReadTextClearRequested;

    /// <summary>门户下载的文件: Explorer at the folder.</summary>
    public event Action<string>? OpenFolderRequested;

    /// <summary>The second press of 删除 on a downloaded model, with its id.</summary>
    public event Action<string>? DeleteModelRequested;

    /// <summary>隐私设置's link: the shell opens this section.</summary>
    public event Action? SectionRequested;

    /// <summary>Nothing downloaded: the link to 模型配置, where models are downloaded (design 53, #4).</summary>
    public event Action? ModelSectionRequested;

    internal void RequestModelSection() => ModelSectionRequested?.Invoke();

    /// <summary>The link 隐私设置 keeps where 数据目录与更新 used to be.</summary>
    public RelayCommand OpenSectionCommand => _openSection ??= new RelayCommand(() => SectionRequested?.Invoke());

    private RelayCommand? _openSection;

    /// <summary>True from the request until the sizes come back; the rows say 「正在算…」 and their buttons wait.</summary>
    public bool IsCounting
    {
        get => _counting;
        private set
        {
            if (!Set(ref _counting, value)) return;
            foreach (var row in Kinds) row.Refresh();
        }
    }

    public bool HasModels => Models.Count > 0;

    public bool NoModels => !_counting && Models.Count == 0;

    public string NoModelsText => Localizer.Get("Storage.Models.None");

    public string KindsHeader => Localizer.Get("Storage.Header");

    /// <summary>Each time the section opens the sizes are counted again; a button left armed is put back.</summary>
    public void Opened()
    {
        DisarmAll(null);
        CountRequested?.Invoke();
    }

    /// <summary>Leaving the section puts an armed button back.</summary>
    public void Left() => DisarmAll(null);

    public void BeginCount()
    {
        IsCounting = true;
        OnPropertyChanged(nameof(NoModels));
    }

    /// <summary>What the background count found.</summary>
    public void SetKinds(IReadOnlyList<StorageFacts> facts, IReadOnlyList<DownloadedModel> models)
    {
        // the models first: the 下载的模型 row reads them when it refreshes
        Models.Clear();
        foreach (var model in models) Models.Add(new DownloadedModelRow(this, model));
        var copy = Row(StorageKind.UpgradeCopy);
        var listed = copy.Facts is not null;
        foreach (var row in AllKinds) row.Set(facts.FirstOrDefault(f => f.Kind == row.Kind));
        if (listed != copy.Facts is not null)
        {
            _kinds = null;
            OnPropertyChanged(nameof(Kinds));
        }

        IsCounting = false;
        OnPropertyChanged(nameof(HasModels));
        OnPropertyChanged(nameof(NoModels));
    }

    internal void Act(StorageKindRow row)
    {
        switch (row.Kind)
        {
            case StorageKind.Raw:
                ReadTextClearRequested?.Invoke();
                break;
            case StorageKind.PortalFiles when row.Facts?.Folder is { Length: > 0 } folder:
                OpenFolderRequested?.Invoke(folder);
                break;
            case StorageKind.ReaderText or StorageKind.Process or StorageKind.UpgradeCopy:
                if (!row.Armed)
                {
                    DisarmAll(row);
                    row.Arm(Ticks());
                    return;
                }

                if (row.TooSoon(Ticks())) return;
                row.Disarm();
                ClearRequested?.Invoke(row.Kind);
                break;
        }
    }

    internal void Delete(DownloadedModelRow model)
    {
        if (model.InUse) return;
        if (!model.Armed)
        {
            DisarmAll(model);
            model.Arm(Ticks());
            return;
        }

        if (model.TooSoon(Ticks())) return;
        model.Disarm();
        DeleteModelRequested?.Invoke(model.Id);
    }

    /// <summary>Only one button is armed at a time.</summary>
    private void DisarmAll(object? except)
    {
        foreach (var row in Kinds)
            if (!ReferenceEquals(row, except))
                row.Disarm();
        foreach (var model in Models)
            if (!ReferenceEquals(model, except))
                model.Disarm();
    }

    private void RefreshKindsText()
    {
        OnPropertyChanged(nameof(KindsHeader));
        OnPropertyChanged(nameof(NoModelsText));
        foreach (var row in Kinds) row.Refresh();
        foreach (var model in Models) model.Refresh();
    }

    /// <summary>"0 KB", "820 KB", "23.4 MB", "1.07 GB": a space before the unit (design 25, R8).</summary>
    public static string SizeOf(long bytes)
    {
        const double mb = 1024d * 1024d;
        if (bytes <= 0) return "0 KB";
        if (bytes < 1024 * 1024) return ((bytes + 1023) / 1024).ToString(CultureInfo.InvariantCulture) + " KB";
        if (bytes < 1024L * 1024 * 1024) return (bytes / mb).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        return (bytes / (mb * 1024)).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
    }
}

/// <summary>
/// Two presses, like AI 笔记's 清空记录 (L8): the first arms the button for 8 seconds and says what goes, the second does it. A double
/// click does it once (design 53, #11): its second press, within the system's double-click time of the first, only arms.
/// </summary>
public abstract class ArmedButton : ObservableObject
{
    private bool _armed;
    private long _armedAt;

    /// <summary>The system's double-click time in milliseconds (500 where the platform does not say).</summary>
    public static double DoubleClickMs =>
        Avalonia.Application.Current?.PlatformSettings?.GetDoubleTapTime(Avalonia.Input.PointerType.Mouse).TotalMilliseconds ?? 500;

    /// <summary>Armed so lately that this press is the second of the double click that armed it.</summary>
    internal bool TooSoon(long now) => Armed && now - _armedAt < DoubleClickMs;
    private Avalonia.Threading.DispatcherTimer? _timer;

    public bool Armed
    {
        get => _armed;
        private set
        {
            if (!Set(ref _armed, value)) return;
            Refresh();
        }
    }

    public RelayCommand CancelCommand => _cancel ??= new RelayCommand(Disarm);

    private RelayCommand? _cancel;

    internal void Arm(long now)
    {
        _armedAt = now;
        Armed = true;
        try
        {
            _timer?.Stop();
            _timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            _timer.Tick += (_, _) => Disarm();
            _timer.Start();
        }
        catch (InvalidOperationException)
        {
            // no dispatcher (tests): the arming simply stays
        }
    }

    public void Disarm()
    {
        _timer?.Stop();
        Armed = false;
    }

    public abstract void Refresh();
}

/// <summary>One kind on the table.</summary>
public sealed class StorageKindRow : ArmedButton
{
    private readonly StorageViewModel _owner;
    private StorageFacts? _facts;

    public StorageKindRow(StorageViewModel owner, StorageKind kind)
    {
        _owner = owner;
        Kind = kind;
        ActionCommand = new RelayCommand(() => _owner.Act(this), () => CanAct);
    }

    public StorageKind Kind { get; }

    public StorageFacts? Facts => _facts;

    public string Name => Localizer.Get($"Storage.{Kind}.Name");

    /// <summary>Whether it can be cleared, and what clearing does.</summary>
    public string Note => Kind == StorageKind.UpgradeCopy ? CopyNote : Localizer.Get($"Storage.{Kind}.Note");

    /// <summary>The copy: the day it was kept, what is in it, and when it goes by itself.</summary>
    private string CopyNote => _facts is { Day: { } day }
        ? string.Format(Localizer.Get("Storage.UpgradeCopy.Note"), WhenText.StampDay(day, DateTime.Today))
          + (Localizer.Current == Localizer.Chinese ? string.Empty : " ")
          + string.Format(Localizer.Get(_facts.Count switch { 0 => "Storage.UpgradeCopy.Next", 1 => "Storage.UpgradeCopy.Days.One", _ => "Storage.UpgradeCopy.Days" }), _facts.Count)
        : string.Empty;

    public string SizeText
    {
        get
        {
            if (_owner.IsCounting || _facts is null) return Localizer.Get("Storage.Counting");
            if (Kind == StorageKind.Process)
                return string.Format(Localizer.Get(_facts.Count == 1 ? "Storage.Records.One" : "Storage.Records"), _facts.Count);
            return _facts.Bytes is { } bytes ? StorageViewModel.SizeOf(bytes) : Localizer.Get("Storage.Unknown");
        }
    }

    /// <summary>「数据文件夹 › state › raw」: the folder, never the whole path (design 53, #5; design 25, R8).</summary>
    public string WhereText
    {
        get
        {
            if (_facts is null) return string.Empty;
            var start = Localizer.Get("Storage.Base." + _facts.Base);
            return _facts.Folders.Count == 0 ? start : start + " › " + string.Join(" › ", _facts.Folders);
        }
    }

    public bool HasWhere => WhereText.Length > 0;

    public bool HasAction => Kind is StorageKind.UpgradeCopy or StorageKind.Raw or StorageKind.PortalFiles or StorageKind.ReaderText or StorageKind.Process;

    public string ActionText => Kind switch
    {
        StorageKind.UpgradeCopy => Localizer.Get(Armed ? "Storage.Models.Armed" : "Storage.UpgradeCopy.Delete"),
        StorageKind.Raw => Localizer.Get("Storage.Clear"),
        StorageKind.PortalFiles => Localizer.Get("Storage.OpenFolder"),
        StorageKind.ReaderText => Localizer.Get(Armed ? "Storage.ReaderText.Armed" : "Storage.Clear"),
        StorageKind.Process => Localizer.Get(Armed ? "Sandbox.Clear.Armed" : "Sandbox.Clear"),
        _ => string.Empty,
    };

    /// <summary>Nothing to clear, no folder, or still counting: the button waits.</summary>
    public bool CanAct => !_owner.IsCounting && _facts is not null && Kind switch
    {
        StorageKind.UpgradeCopy => true,
        StorageKind.Raw => _facts.Count > 0,
        StorageKind.PortalFiles => _facts.Folder is { Length: > 0 },
        StorageKind.ReaderText => _facts.Count > 0,
        StorageKind.Process => _facts.Count > 0,
        _ => false,
    };

    /// <summary>What the second press deletes: AI 笔记's own sentence for its records.</summary>
    public string WarnText => !Armed
        ? string.Empty
        : Kind == StorageKind.Process
            ? string.Format(Localizer.Get("Sandbox.Clear.Warn"), _facts?.Count ?? 0)
            : Kind == StorageKind.UpgradeCopy ? Localizer.Get("Storage.UpgradeCopy.Warn")
            : string.Format(Localizer.Get("Storage.ReaderText.Warn"), _facts?.Count ?? 0);

    public string CancelText => Localizer.Get(Kind == StorageKind.Process ? "Sandbox.Clear.Cancel" : "Dialog.Cancel");

    public RelayCommand ActionCommand { get; }

    public bool IsModels => Kind == StorageKind.Models;

    /// <summary>The downloaded models, only under the 下载的模型 row.</summary>
    public IEnumerable<DownloadedModelRow> ModelRows => IsModels ? _owner.Models : [];

    /// <summary>下载的模型 with nothing downloaded says so (not while counting).</summary>
    public bool ShowNoModels => IsModels && _owner.NoModels;

    public string NoModelsText => Localizer.Get("Storage.Models.None");

    /// <summary>The one next step when nothing is downloaded (design 53, #4).</summary>
    public string ToModelsText => Localizer.Get("Storage.Models.ToModels");

    public RelayCommand ToModelsCommand => _toModels ??= new RelayCommand(_owner.RequestModelSection);

    private RelayCommand? _toModels;

    internal void Set(StorageFacts? facts)
    {
        _facts = facts;
        Refresh();
    }

    public override void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(WhereText));
        OnPropertyChanged(nameof(HasWhere));
        OnPropertyChanged(nameof(ActionText));
        OnPropertyChanged(nameof(CanAct));
        OnPropertyChanged(nameof(WarnText));
        OnPropertyChanged(nameof(CancelText));
        OnPropertyChanged(nameof(ShowNoModels));
        OnPropertyChanged(nameof(NoModelsText));
        OnPropertyChanged(nameof(ToModelsText));
        ActionCommand.RaiseCanExecuteChanged();
    }
}

/// <summary>One model file this program downloaded.</summary>
public sealed class DownloadedModelRow : ArmedButton
{
    private readonly StorageViewModel _owner;
    private readonly DownloadedModel _model;

    public DownloadedModelRow(StorageViewModel owner, DownloadedModel model)
    {
        _owner = owner;
        _model = model;
        DeleteCommand = new RelayCommand(() => _owner.Delete(this), () => !InUse);
    }

    public string Id => _model.Id;

    public string Name => _model.Name;

    public bool InUse => _model.InUse;

    public bool CanDelete => !InUse;

    public string SizeText => StorageViewModel.SizeOf(_model.Bytes);

    public string InUseText => Localizer.Get("Storage.Models.InUse");

    public string DeleteText => Localizer.Get(Armed ? "Storage.Models.Armed" : "Storage.Models.Delete");

    public string WarnText => Armed ? string.Format(Localizer.Get("Storage.Models.Warn"), SizeText) : string.Empty;

    public string CancelText => Localizer.Get("Dialog.Cancel");

    public RelayCommand DeleteCommand { get; }

    public override void Refresh()
    {
        OnPropertyChanged(nameof(InUseText));
        OnPropertyChanged(nameof(DeleteText));
        OnPropertyChanged(nameof(WarnText));
        OnPropertyChanged(nameof(CancelText));
    }
}
