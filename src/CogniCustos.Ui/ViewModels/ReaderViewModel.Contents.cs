using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 27, R1–R4: one page in the contents: its number or the student's name for it, and its flag.</summary>
public sealed partial class ReaderPageRow : ObservableObject
{
    private readonly ReaderViewModel _owner;
    private string? _name;
    private bool _flagged;
    private bool _isCurrent;
    private bool _isEditing;
    private string _editText = string.Empty;
    private string? _head;

    internal ReaderPageRow(ReaderViewModel owner, int page)
    {
        _owner = owner;
        Page = page;
        OpenCommand = new RelayCommand(() => _owner.GoToPage(Page));
        ToggleFlagCommand = new RelayCommand(() => _owner.ToggleFlag(this), () => _owner.MarksReady);
        RenameCommand = new RelayCommand(BeginRename, () => _owner.MarksReady);
    }

    public int Page { get; }

    /// <summary>The student's name for the page, or null.</summary>
    public string? Name
    {
        get => _name;
        internal set
        {
            if (!Set(ref _name, string.IsNullOrWhiteSpace(value) ? null : value.Trim())) return;
            OnPropertyChanged(nameof(Display));
            OnPropertyChanged(nameof(Tip));
            OnPropertyChanged(nameof(HasName));
        }
    }

    public bool HasName => _name is not null;

    /// <summary>R1: "第 N 页", or "N · 名字".</summary>
    public string Display => _name is null ? string.Format(Localizer.Get("Reader.Page.Default"), Page) : $"{Page} · {_name}";

    /// <summary>R2: the whole name first, then the page's first line (A2), or A3 when it has none. Read once, when first wanted.</summary>
    public string Tip
    {
        get
        {
            _head ??= _owner.PageHeadOf(Page);
            var head = _head.Length > 0 ? string.Format(Localizer.Get("Reader.Page.Head"), _head) : Localizer.Get("Reader.Page.NoText");
            return _name is null ? head : _name + "\n" + head;
        }
    }

    public bool IsFlagged
    {
        get => _flagged;
        internal set
        {
            if (!Set(ref _flagged, value)) return;
            OnPropertyChanged(nameof(FlagTip));
        }
    }

    /// <summary>A5: what pressing the flag does.</summary>
    public string FlagTip => Localizer.Get(_flagged ? "Reader.Flag.Remove" : "Reader.Flag.Add");

    public string RenameTip => Localizer.Get("Reader.Page.Rename");

    /// <summary>R1: the row of the page on screen has the AccentSoft ground (and its tools show).</summary>
    public bool IsCurrent
    {
        get => _isCurrent;
        internal set => Set(ref _isCurrent, value);
    }

    public bool IsEditing
    {
        get => _isEditing;
        private set => Set(ref _isEditing, value);
    }

    public string EditText
    {
        get => _editText;
        set => Set(ref _editText, (value ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " "));
    }

    public RelayCommand OpenCommand { get; }
    public RelayCommand ToggleFlagCommand { get; }
    public RelayCommand RenameCommand { get; }

    /// <summary>R3: the pencil, a double click, or F2 on the row.</summary>
    public void BeginRename()
    {
        if (!_owner.MarksReady) return;
        EditText = _name ?? string.Empty;
        IsEditing = true;
    }

    /// <summary>R3: Enter or leaving the box keeps it; an empty box gives the page number back.</summary>
    public void CommitRename()
    {
        if (!IsEditing) return;
        IsEditing = false;
        var name = ReaderViewModel.ClipPageName(EditText);
        if (name == (_name ?? string.Empty)) return;
        Name = name;
        _owner.MarksChanged();
    }

    /// <summary>R3: Esc leaves the name as it was.</summary>
    public void CancelRename() => IsEditing = false;

    internal void RefreshText()
    {
        OnPropertyChanged(nameof(Display));
        OnPropertyChanged(nameof(Tip));
        OnPropertyChanged(nameof(FlagTip));
        OnPropertyChanged(nameof(RenameTip));
    }

    internal void CanPressChanged()
    {
        ToggleFlagCommand.RaiseCanExecuteChanged();
        RenameCommand.RaiseCanExecuteChanged();
    }
}

/// <summary>R6: the head of ten pages, folded or open.</summary>
public sealed class ReaderPageGroupRow : ObservableObject
{
    private readonly ReaderViewModel _owner;
    private bool _isExpanded;

    internal ReaderPageGroupRow(ReaderViewModel owner, int first, int last)
    {
        _owner = owner;
        First = first;
        Last = last;
        ToggleCommand = new RelayCommand(() => _owner.ToggleGroup(this));
    }

    public int First { get; }
    public int Last { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        internal set
        {
            if (!Set(ref _isExpanded, value)) return;
            OnPropertyChanged(nameof(Chevron));
        }
    }

    /// <summary>Down when open, right when folded.</summary>
    public string Chevron => _isExpanded ? "" : "";

    /// <summary>A8: "第 11–20 页 · 2 面小旗".</summary>
    public string Header
    {
        get
        {
            var range = string.Format(Localizer.Get("Reader.Group.Pages"), First, Last);
            var flags = _owner.FlagsBetween(First, Last);
            return flags == 0 ? range : range + " · " + string.Format(Localizer.Get("Reader.Group.Flags"), flags);
        }
    }

    public RelayCommand ToggleCommand { get; }

    internal void Refresh() => OnPropertyChanged(nameof(Header));
}

/// <summary>
/// Design 27, R1–R7: the contents are the pages themselves. Each row is "第 N 页" until the student names it; pages can
/// carry a flag; "only flagged" filters; more than 20 pages fold into groups of ten. Names and flags are kept per file
/// (by its bytes) through the shell; they never go into a prompt (R8).
/// </summary>
public sealed partial class ReaderViewModel
{
    /// <summary>R6: files with more pages than this fold into groups.</summary>
    public const int GroupOver = 20;

    public const int GroupSize = 10;

    /// <summary>R3: a page name is at most this wide (a CJK character counts 2).</summary>
    public const int MaxPageNameUnits = 40;

    private readonly List<ReaderPageRow> _pageRows = [];
    private readonly List<ReaderPageGroupRow> _groups = [];
    private ReaderPageMarks? _marks;
    private bool _marksReady;
    private bool _flaggedOnly;
    private Func<string, int, ReaderPageMarks?>? _loadMarks;
    private Func<ReaderPageMarks, string?>? _saveMarks;

    /// <summary>The rows and group heads the left column shows, in order.</summary>
    public ObservableCollection<object> Contents { get; } = [];

    public IReadOnlyList<ReaderPageRow> PageRows => _pageRows;

    public bool HasContents => _pageRows.Count > 0;

    /// <summary>R7: names and flags are known for this file (until then the pencil and the flags cannot be pressed).</summary>
    public bool MarksReady
    {
        get => _marksReady;
        private set
        {
            if (!Set(ref _marksReady, value)) return;
            foreach (var row in _pageRows) row.CanPressChanged();
            ToggleCurrentFlagCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>The shell hands the store in (as for the column layout).</summary>
    public void UseMarksStore(Func<string, int, ReaderPageMarks?> load, Func<ReaderPageMarks, string?> save)
    {
        _loadMarks = load;
        _saveMarks = save;
    }

    // ---------- filter (R5) ----------

    public bool FlaggedOnly
    {
        get => _flaggedOnly;
        set
        {
            if (!Set(ref _flaggedOnly, value)) return;
            OnPropertyChanged(nameof(ShowAll));
            RebuildContents();
        }
    }

    /// <summary>The "全部" side of the switch.</summary>
    public bool ShowAll
    {
        get => !_flaggedOnly;
        set => FlaggedOnly = !value;
    }

    public int FlagCount => _pageRows.Count(r => r.IsFlagged);

    public string FilterAllText => Localizer.Get("Reader.Filter.All");

    public string FilterFlaggedText => string.Format(Localizer.Get("Reader.Filter.Flagged"), FlagCount);

    /// <summary>A7: "only flagged" with nothing flagged.</summary>
    public bool ShowNoFlags => _flaggedOnly && FlagCount == 0 && _pageRows.Count > 0;

    // ---------- the flag beside the page label (R4) ----------

    public bool CurrentPageFlagged => RowOf(_currentPage)?.IsFlagged == true;

    public string CurrentFlagTip => Localizer.Get(CurrentPageFlagged ? "Reader.Flag.Remove" : "Reader.Flag.Add");

    private RelayCommand? _toggleCurrentFlag;

    public RelayCommand ToggleCurrentFlagCommand => _toggleCurrentFlag ??= new RelayCommand(() =>
    {
        if (RowOf(_currentPage) is { } row) ToggleFlag(row);
    }, () => _marksReady && _pageCount > 0);

    /// <summary>R3: F2 on the contents renames the page on screen.</summary>
    public void RenameCurrentPage() => RowOf(_currentPage)?.BeginRename();

    // ---------- building ----------

    /// <summary>R1: one row per page; the marks are read off the UI thread (the key is the file's SHA-256).</summary>
    private void BuildPageRows(string path)
    {
        _openPath = path; // design 27, R41: the checksum of the file a note came from
        _pageRows.Clear();
        _groups.Clear();
        _marks = null;
        MarksReady = false;
        for (var page = 1; page <= _pageCount; page++) _pageRows.Add(new ReaderPageRow(this, page) { IsCurrent = page == _currentPage });
        if (_pageCount > GroupOver)
            for (var first = 1; first <= _pageCount; first += GroupSize)
                _groups.Add(new ReaderPageGroupRow(this, first, Math.Min(first + GroupSize - 1, _pageCount)));
        // R6: only the group of the page on screen is open
        if (GroupOf(_currentPage) is { } open) open.IsExpanded = true;
        _flaggedOnly = false;
        OnPropertyChanged(nameof(FlaggedOnly));
        OnPropertyChanged(nameof(ShowAll));
        RebuildContents();
        _ = LoadMarksAsync(path, _pageCount, _session);
    }

    private async Task LoadMarksAsync(string path, int pageCount, int session)
    {
        var load = _loadMarks;
        if (load is null || path.Length == 0) return;
        ReaderPageMarks? marks;
        try
        {
            marks = await Task.Run(() => load(path, pageCount)).ConfigureAwait(true);
        }
        catch (Exception)
        {
            marks = null;
        }

        if (session != _session) return;
        if (marks is null)
        {
            // R7 and 5.2: the key could not be worked out; say so, keep nothing this time
            Status = string.Format(Localizer.Get("Reader.Marks.NotSaved"), Localizer.Get("Reader.Marks.NoKey"));
            return;
        }

        _marks = marks;
        foreach (var row in _pageRows)
        {
            row.Name = marks.Names.TryGetValue(row.Page, out var name) ? name : null;
            row.IsFlagged = marks.Flags.Contains(row.Page);
        }

        MarksReady = true;
        FlagsChanged();
    }

    private void ClearPageRows()
    {
        ResetNaming();
        _openPath = string.Empty;
        _pageRows.Clear();
        _groups.Clear();
        _marks = null;
        MarksReady = false;
        _flaggedOnly = false;
        Contents.Clear();
        OnPropertyChanged(nameof(HasContents));
        FlagsChanged();
    }

    /// <summary>R5, R6: what the column shows: all rows, only flagged ones (never grouped), or groups with their open rows.</summary>
    private void RebuildContents()
    {
        Contents.Clear();
        if (_flaggedOnly)
        {
            foreach (var row in _pageRows.Where(r => r.IsFlagged)) Contents.Add(row);
        }
        else if (_groups.Count == 0)
        {
            foreach (var row in _pageRows) Contents.Add(row);
        }
        else
        {
            foreach (var group in _groups)
            {
                Contents.Add(group);
                if (!group.IsExpanded) continue;
                for (var page = group.First; page <= group.Last; page++) Contents.Add(_pageRows[page - 1]);
            }
        }

        OnPropertyChanged(nameof(HasContents));
        OnPropertyChanged(nameof(ShowNoFlags));
    }

    internal void ToggleGroup(ReaderPageGroupRow group)
    {
        group.IsExpanded = !group.IsExpanded;
        RebuildContents();
    }

    /// <summary>Called when the page on screen changes: its row is marked, and a folded group around it opens (R6).</summary>
    private void PageRowsFollow(int page)
    {
        foreach (var row in _pageRows) row.IsCurrent = row.Page == page;
        if (GroupOf(page) is { IsExpanded: false } group)
        {
            group.IsExpanded = true;
            if (!_flaggedOnly) RebuildContents();
        }

        OnPropertyChanged(nameof(CurrentPageFlagged));
        OnPropertyChanged(nameof(CurrentFlagTip));
    }

    private ReaderPageRow? RowOf(int page) => page >= 1 && page <= _pageRows.Count ? _pageRows[page - 1] : null;

    private ReaderPageGroupRow? GroupOf(int page) => _groups.FirstOrDefault(g => page >= g.First && page <= g.Last);

    internal int FlagsBetween(int first, int last) => _pageRows.Count(r => r.IsFlagged && r.Page >= first && r.Page <= last);

    internal string PageHeadOf(int page)
    {
        try
        {
            return _service?.PageHead(page) ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    // ---------- changes ----------

    internal void ToggleFlag(ReaderPageRow row)
    {
        if (!_marksReady) return;
        row.IsFlagged = !row.IsFlagged;
        FlagsChanged();
        if (_flaggedOnly) RebuildContents();
        MarksChanged();
    }

    private void FlagsChanged()
    {
        foreach (var group in _groups) group.Refresh();
        OnPropertyChanged(nameof(FlagCount));
        OnPropertyChanged(nameof(FilterFlaggedText));
        OnPropertyChanged(nameof(ShowNoFlags));
        OnPropertyChanged(nameof(CurrentPageFlagged));
        OnPropertyChanged(nameof(CurrentFlagTip));
    }

    /// <summary>R7: a name or a flag changed: keep them (a failure says A15 and changes nothing on screen).</summary>
    internal void MarksChanged()
    {
        if (_marks is null || _saveMarks is null) return;
        var names = _pageRows.Where(r => r.Name is not null).ToDictionary(r => r.Page, r => r.Name!);
        var flags = _pageRows.Where(r => r.IsFlagged).Select(r => r.Page).ToList();
        _marks = _marks with { Names = names, Flags = flags };
        string? failure;
        try
        {
            failure = _saveMarks(_marks);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is not null) Status = string.Format(Localizer.Get("Reader.Marks.NotSaved"), failure);
    }

    /// <summary>R3: one line, at most <see cref="MaxPageNameUnits"/> wide.</summary>
    public static string ClipPageName(string? text)
    {
        var t = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        var units = 0;
        var end = 0;
        foreach (var c in t)
        {
            units += c >= '⺀' ? 2 : 1;
            if (units > MaxPageNameUnits) break;
            end++;
        }

        return t[..end].Trim();
    }

    private void RefreshContentsText()
    {
        foreach (var row in _pageRows) row.RefreshText();
        foreach (var group in _groups) group.Refresh();
        OnPropertyChanged(nameof(FilterAllText));
        OnPropertyChanged(nameof(FilterFlaggedText));
        OnPropertyChanged(nameof(CurrentFlagTip));
    }
}
