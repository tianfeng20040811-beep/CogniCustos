using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One line of the "Not taken" list (design 03, 5.2): title · course · fact · reason · days left, and 放回待确认.</summary>
public sealed class SetAsideItem
{
    public SetAsideItem(PortalSetAsideRow row, Action<SetAsideItem> putBack)
    {
        Row = row;
        PutBackCommand = new RelayCommand(() => putBack(this));
    }

    public PortalSetAsideRow Row { get; }

    // design 25, R10 (C11): a due date and a new time are when something is set to happen: the day with its weekday
    private static string Short(DateTime day, string? clock = null) => WhenText.DateAndTime(day, clock);

    public string Line
    {
        get
        {
            var parts = new List<string> { Row.Title };
            if (!string.IsNullOrWhiteSpace(Row.Course)) parts.Add(Row.Course!);
            var fact = Row.Kind switch
            {
                PortalCardKind.File => Localizer.Get("Inbox.SetAside.File"),
                PortalCardKind.TimeChanged when Row.Due is { } d => string.Format(Localizer.Get("Inbox.SetAside.NewTime"), Short(d, Row.DueTime)),
                _ when Row.Due is { } d => string.Format(Localizer.Get("Inbox.SetAside.Due"), Short(d)),
                _ => null,
            };
            if (fact is not null) parts.Add(fact);
            parts.Add(Row.Reason switch
            {
                PortalSetAsideReason.Overdue => Localizer.Get("Inbox.SetAside.Reason.Overdue"),
                PortalSetAsideReason.Withdrawn => Localizer.Get("Inbox.SetAside.Reason.Withdrawn"),
                _ => string.Format(Localizer.Get(Row.Kind switch
                {
                    PortalCardKind.File => "Inbox.SetAside.Reason.File",
                    PortalCardKind.TimeChanged => "Inbox.SetAside.Reason.Time",
                    _ => "Inbox.SetAside.Reason.Add",
                }), Short(Row.DecidedOn)),
            });
            parts.Add(Row.DaysLeft <= 0 ? Localizer.Get("Inbox.SetAside.LeftToday") : string.Format(Localizer.Get("Inbox.SetAside.Left"), Row.DaysLeft));
            return string.Join(" · ", parts);
        }
    }

    public bool CanPutBack => Row.CanPutBack;

    /// <summary>Why it cannot go back, at the end of the line; empty when it can.</summary>
    public string WhyNot => Row.CanPutBack ? string.Empty : Localizer.Get(Row.WhyNot == PortalProblem.TaskGone ? "Portal.Error.TaskGone" : "Portal.Error.TooLate");

    public bool HasWhyNot => !Row.CanPutBack;

    public RelayCommand PutBackCommand { get; }
}

/// <summary>One recycle-bin row (design 03, 5.4).</summary>
public sealed class BinItem
{
    public BinItem(PortalBinRow row, Action<BinItem> restore, Action<BinItem> delete)
    {
        Row = row;
        RestoreCommand = new RelayCommand(() => restore(this));
        DeleteCommand = new RelayCommand(() => delete(this));
    }

    public PortalBinRow Row { get; }

    public string KindText => Localizer.Get(Row.Kind == PortalBinKind.Card ? "Portal.Bin.Kind.Card" : "Portal.Bin.Kind.Pages");

    public string Title => Row.Kind == PortalBinKind.Card
        ? (string.IsNullOrWhiteSpace(Row.Course) ? Row.Title : Row.Title + " · " + Row.Course)
        : Row.ReadAt is { } at
            ? string.Format(Localizer.Get("Portal.Bin.PagesTitle"), WhenText.Stamp(at, DateTime.Today), Row.Pages)   // R11 (C11)
            : string.Format(Localizer.Get("Portal.Bin.PagesOld"), Row.Pages);

    public string Since => string.Format(Localizer.Get("Portal.Bin.Since"), WhenText.StampDay(Row.BinnedOn, DateTime.Today));   // R11 (C11)

    public bool IsCard => Row.Kind == PortalBinKind.Card;

    public bool CanRestore => Row.CanRestore;

    public RelayCommand RestoreCommand { get; }

    public RelayCommand DeleteCommand { get; }
}

/// <summary>
/// Design 03, F13 and F14 on screen: the "Not taken" fold on To confirm, and "what is kept on this computer" with the recycle bin
/// in the portal settings. The shell reads the data source into it and answers its events.
/// </summary>
public sealed class PortalBinViewModel : ObservableObject
{
    private bool _setAsideOpen;
    private bool _binOpen;
    private bool _working;
    private PortalStoredInfo _stored = PortalStoredInfo.Empty;

    public PortalBinViewModel()
    {
        ToggleSetAsideCommand = new RelayCommand(() => SetAsideOpen = !SetAsideOpen);
        ToggleBinCommand = new RelayCommand(() => BinOpen = !BinOpen);
        PurgeAllCommand = new RelayCommand(() => PurgeAllRequested?.Invoke());
        ClearCommand = new RelayCommand(() => ClearRequested?.Invoke());
    }

    public ObservableCollection<SetAsideItem> SetAside { get; } = [];

    public ObservableCollection<BinItem> Bin { get; } = [];

    public event Action<SetAsideItem>? PutBackRequested;
    public event Action<BinItem>? RestoreRequested;
    public event Action<BinItem>? DeleteRequested;
    public event Action? PurgeAllRequested;
    public event Action? ClearRequested;

    public RelayCommand ToggleSetAsideCommand { get; }
    public RelayCommand ToggleBinCommand { get; }
    public RelayCommand PurgeAllCommand { get; }
    public RelayCommand ClearCommand { get; }

    /// <summary>After 清除读到的门户内容: what the copy from before an upgrade still has (pending line 2640).</summary>
    public UpgradeCopyNotice? Copy { get; set; }

    /// <summary>Open only for this run (5.2).</summary>
    public bool SetAsideOpen
    {
        get => _setAsideOpen;
        set => Set(ref _setAsideOpen, value);
    }

    public bool HasSetAside => SetAside.Count > 0;

    public string SetAsideHeader => string.Format(Localizer.Get("Inbox.SetAside.Header"), SetAside.Count);

    public bool BinOpen
    {
        get => _binOpen;
        set => Set(ref _binOpen, value);
    }

    public bool HasBin => Bin.Count > 0;

    public bool BinEmpty => Bin.Count == 0;

    /// <summary>A deletion runs: the bin's buttons are off.</summary>
    public bool Working
    {
        get => _working;
        set
        {
            if (Set(ref _working, value)) OnPropertyChanged(nameof(CanAct));
        }
    }

    public bool CanAct => !_working;

    public PortalStoredInfo Stored => _stored;

    public string StoredPages => string.Format(Localizer.Get("Portal.Stored.Pages"), _stored.Pages);

    public string StoredCards => string.Format(Localizer.Get("Portal.Stored.Cards"), _stored.Waiting, _stored.SetAside);

    public string BinLink => string.Format(Localizer.Get("Portal.Bin.Link"), Bin.Count);

    public void Show(IReadOnlyList<PortalSetAsideRow> setAside, IReadOnlyList<PortalBinRow> bin, PortalStoredInfo stored)
    {
        SetAside.Clear();
        foreach (var row in setAside.OrderByDescending(r => r.DecidedOn))
            SetAside.Add(new SetAsideItem(row, item => PutBackRequested?.Invoke(item)));
        Bin.Clear();
        foreach (var row in bin.OrderByDescending(r => r.BinnedOn))
            Bin.Add(new BinItem(row, item => RestoreRequested?.Invoke(item), item => DeleteRequested?.Invoke(item)));
        _stored = stored;
        RefreshText();
    }

    public void RefreshText()
    {
        Copy?.Reword();
        foreach (var name in new[] { nameof(HasSetAside), nameof(SetAsideHeader), nameof(HasBin), nameof(BinEmpty), nameof(Stored),
                     nameof(StoredPages), nameof(StoredCards), nameof(BinLink) })
            OnPropertyChanged(name);
        // the rows' words come from the language files: rebuild them
        var rows = SetAside.ToList();
        SetAside.Clear();
        foreach (var r in rows) SetAside.Add(r);
        var bins = Bin.ToList();
        Bin.Clear();
        foreach (var b in bins) Bin.Add(b);
    }
}
