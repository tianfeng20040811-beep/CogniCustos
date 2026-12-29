using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Search result groups, in the order the panel shows them.</summary>
/// <summary>The groups in the order shown, numbered as the runtime's SearchKind; MailFile: design 55, R24.</summary>
public enum SearchGroupKind { Task, Calendar, Pending, Material, MailFile, Review, Notes, Chat }

/// <summary>
/// One result as the source hands it over (三层规划 十.2). <paramref name="Detail"/> is the kind's own extra
/// text (a summary, an excerpt, "讲义名|要点", a notes section); the second line is worded here.
/// </summary>
public sealed record SearchResult(SearchGroupKind Kind, string Title, string Detail, string Ref,
    DateTime? Date = null, TimeSpan? Start = null, TimeSpan? End = null, int? Page = null, bool Done = false, bool Recording = false, string? PassageId = null);

/// <summary>One row of the panel: two lines, the matched words marked.</summary>
public sealed class SearchRow : ObservableObject
{
    private bool _selected;

    public SearchRow(SearchResult result, string secondLine, bool late)
    {
        Result = result;
        SecondLine = secondLine;
        IsLate = late;
    }

    public SearchResult Result { get; }
    public string Title => Result.Title;
    public string SecondLine { get; }
    public bool IsLate { get; }

    /// <summary>What a screen reader says for the row.</summary>
    public string FullText => SecondLine.Length == 0 ? Title : Title + ", " + SecondLine;

    public string Glyph => Result.Kind switch
    {
        SearchGroupKind.Task => "\uE73A",
        SearchGroupKind.Calendar => "\uE787",
        SearchGroupKind.Pending => "\uE8F4",
        SearchGroupKind.Material => "\uE8A5",
        SearchGroupKind.MailFile => "\uE723", // design 55, R24: the paper clip of the files from mail
        SearchGroupKind.Review => "\uE82D",
        SearchGroupKind.Chat => "\uE8BD", // design 32, R34
        _ => "\uE70B",
    };

    public bool IsSelected
    {
        get => _selected;
        set => Set(ref _selected, value);
    }
}

/// <summary>One group: "任务 · 2", its first rows, and "查看全部 N 条".</summary>
public sealed class SearchGroup
{
    public SearchGroup(SearchGroupKind kind, string header, IReadOnlyList<SearchRow> rows, int total, string? showAll, RelayCommand? showAllCommand)
    {
        Kind = kind;
        Header = header;
        Rows = rows;
        Total = total;
        ShowAllText = showAll ?? string.Empty;
        ShowAllCommand = showAllCommand;
    }

    public SearchGroupKind Kind { get; }
    public string Header { get; }
    public IReadOnlyList<SearchRow> Rows { get; }
    public int Total { get; }
    public string ShowAllText { get; }
    public bool HasShowAll => ShowAllText.Length > 0;
    public RelayCommand? ShowAllCommand { get; }
}

/// <summary>One recent search in the list under an empty box.</summary>
public sealed class RecentSearch
{
    public RecentSearch(string term, RelayCommand use, RelayCommand remove)
    {
        Term = term;
        UseCommand = use;
        RemoveCommand = remove;
    }

    public string Term { get; }
    public RelayCommand UseCommand { get; }
    public RelayCommand RemoveCommand { get; }
}

/// <summary>
/// The search box at the top right of each main page (三层规划 十.2): typing searches after 150 ms, from
/// this computer's database only; ↑↓ move, Enter opens, Esc closes the panel and then clears the box.
/// Recent searches show while the box is focused and empty; a term is kept only when a result was opened.
/// </summary>
public sealed class SearchViewModel : ObservableObject
{
    public const int PerGroup = 3;
    public const int PerSingleGroup = 8;

    private readonly IShellDataSource _source;
    private readonly Func<DateTime> _clock;
    private readonly DispatcherTimer? _debounce;
    private string _query = string.Empty;
    private bool _focused;
    private bool _panelOpen;
    private bool _narrow;
    private bool _expanded;
    private int _selected = -1;
    private int _version;
    private SearchGroupKind? _all;
    private IReadOnlyList<SearchResult> _results = [];
    private string _searched = string.Empty;

    public SearchViewModel(IShellDataSource source, Func<DateTime> clock)
    {
        _source = source;
        _clock = clock;
        try
        {
            _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _debounce.Tick += (_, _) =>
            {
                _debounce.Stop();
                _ = RunAsync();
            };
        }
        catch (Exception)
        {
            _debounce = null; // no dispatcher (a plain unit test): search at once
        }

        // review U8 (12-06): the × disappears once clicked; the typing goes back to the box
        ClearCommand = new RelayCommand(() =>
        {
            Query = string.Empty;
            FocusRequested?.Invoke();
        });
        GlassCommand = new RelayCommand(Glass);
        AskCommand = new RelayCommand(() => AskRequested?.Invoke(_query.Trim()));
        ClearRecentCommand = new RelayCommand(() =>
        {
            try { _source.ForgetSearch(null); } catch (Exception) { }
            LoadRecent();
        });
    }

    /// <summary>A result was chosen: the shell goes to it.</summary>
    public event Action<SearchResult>? OpenRequested;

    /// <summary>"问助手" with the words in the box.</summary>
    public event Action<string>? AskRequested;

    /// <summary>The view puts the keyboard in the box (Ctrl+F, the magnifier).</summary>
    public event Action? FocusRequested;

    public RelayCommand ClearCommand { get; }
    public RelayCommand GlassCommand { get; }
    public RelayCommand AskCommand { get; }
    public RelayCommand ClearRecentCommand { get; }

    public ObservableCollection<SearchGroup> Groups { get; } = [];
    public ObservableCollection<RecentSearch> Recent { get; } = [];

    /// <summary>The words of the last search, for marking them in the titles.</summary>
    public IReadOnlyList<string> Words { get; private set; } = [];

    public string Query
    {
        get => _query;
        set
        {
            if (!Set(ref _query, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasText));
            _all = null;
            if (!LongEnough(_query))
            {
                _version++;
                _results = [];
                _searched = string.Empty;
                Rebuild();
            }
            else if (_debounce is null) _ = RunAsync();
            else
            {
                _debounce.Stop();
                _debounce.Start();
            }

            PanelOpen = _focused;
            Refresh();
        }
    }

    public bool HasText => _query.Length > 0;

    /// <summary>The assistant panel is open, so the page is narrow: the box is a 36×36 magnifier until clicked.</summary>
    public bool Narrow
    {
        get => _narrow;
        set
        {
            if (!Set(ref _narrow, value)) return;
            _expanded = false; // a change of width starts from the folded magnifier
            Refresh();
        }
    }

    public bool ShowBox => !_narrow || _expanded;
    public bool ShowGlassOnly => _narrow && !_expanded;

    /// <summary>12-24: the box was opened from the magnifier on a narrow page: it lies over what stands beside the magnifier.</summary>
    public bool IsOverPage => _narrow && _expanded;

    public double BoxWidth => 220;

    public bool Focused
    {
        get => _focused;
        set
        {
            if (!Set(ref _focused, value)) return;
            if (value)
            {
                LoadRecent();
                PanelOpen = true;
            }

            Refresh();
        }
    }

    public bool PanelOpen
    {
        get => _panelOpen;
        set
        {
            if (!Set(ref _panelOpen, value)) return;
            if (!value && _narrow && _query.Length == 0) _expanded = false;
            Refresh();
        }
    }

    public bool ShowRecent => _panelOpen && _query.Length == 0 && Recent.Count > 0;
    public bool ShowResults => _panelOpen && LongEnough(_query) && Groups.Count > 0;
    public bool ShowNone => _panelOpen && LongEnough(_query) && Groups.Count == 0 && _searched == _query.Trim();
    public bool ShowPanel => ShowRecent || ShowResults || ShowNone;

    public string NoneText => string.Format(Localizer.Get("Search.None"), _query.Trim());
    public string AskText => string.Format(Localizer.Get("Search.Ask"), _query.Trim());

    /// <summary>The rows shown, top to bottom (↑↓ walk these).</summary>
    public IReadOnlyList<SearchRow> VisibleRows => Groups.SelectMany(g => g.Rows).ToList();

    public SearchRow? SelectedRow => _selected >= 0 && _selected < VisibleRows.Count ? VisibleRows[_selected] : null;

    public static bool LongEnough(string? query)
    {
        var q = (query ?? string.Empty).Trim();
        return q.Length > 0 && (q.Any(c => c > 0x2E7F) || q.Length >= 2);
    }

    /// <summary>Ctrl+F on a main page.</summary>
    public void RequestFocus()
    {
        _expanded = true;
        Refresh();
        FocusRequested?.Invoke();
    }

    /// <summary>The magnifier: focus when empty or narrow, Enter when there are words.</summary>
    private void Glass()
    {
        if (_narrow && !_expanded) { RequestFocus(); return; }
        if (LongEnough(_query)) Enter();
        else RequestFocus();
    }

    public void MoveSelection(int step)
    {
        var rows = VisibleRows;
        if (rows.Count == 0) return;
        Select(Math.Clamp((_selected < 0 ? -1 : _selected) + step, 0, rows.Count - 1));
    }

    /// <summary>
    /// Enter opens the selected result (the first one when none is chosen).
    /// Review U7 (12-06): while the rows on screen still belong to the previous words, search the current words
    /// first and open their first result, never an old one.
    /// </summary>
    public void Enter()
    {
        if (LongEnough(_query) && _searched != _query.Trim())
        {
            _debounce?.Stop();
            _ = EnterAfterSearchAsync();
            return;
        }

        var row = SelectedRow ?? VisibleRows.FirstOrDefault();
        if (row is not null) Open(row);
    }

    /// <summary>The search for the words now in the box, then their first result (for Enter while a search is pending).</summary>
    public async Task EnterAfterSearchAsync()
    {
        var words = _query.Trim();
        await RunAsync();
        if (_searched != words || _query.Trim() != words) return;
        var row = VisibleRows.FirstOrDefault();
        if (row is not null) Open(row);
    }

    /// <summary>Esc: first the panel, then the words.</summary>
    public void Escape()
    {
        if (PanelOpen && ShowPanel) PanelOpen = false;
        else if (_query.Length > 0) Query = string.Empty;
        else if (_narrow) { _expanded = false; Refresh(); }
    }

    public void Open(SearchRow row)
    {
        var term = _query.Trim();
        try { _source.RememberSearch(term); } catch (Exception) { }
        PanelOpen = false;
        if (_narrow) { _expanded = false; Refresh(); }
        OpenRequested?.Invoke(row.Result);
    }

    public void UseRecent(string term)
    {
        Query = term;
        FocusRequested?.Invoke();
    }

    private void LoadRecent()
    {
        Recent.Clear();
        IReadOnlyList<string> terms;
        try { terms = _source.RecentSearches(); }
        catch (Exception) { terms = []; }
        foreach (var term in terms.Take(5))
        {
            var t = term;
            Recent.Add(new RecentSearch(t, new RelayCommand(() => UseRecent(t)), new RelayCommand(() =>
            {
                try { _source.ForgetSearch(t); } catch (Exception) { }
                LoadRecent();
                FocusRequested?.Invoke();
            })));
        }

        Refresh();
    }

    /// <summary>Runs now (tests and the debounce timer call this).</summary>
    public async Task RunAsync()
    {
        var query = _query.Trim();
        var version = ++_version;
        IReadOnlyList<SearchResult> results;
        try
        {
            results = await Task.Run(() => _source.Search(query)).ConfigureAwait(true);
        }
        catch (Exception)
        {
            results = [];
        }

        if (version != _version) return;
        _results = results;
        _searched = query;
        Words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Rebuild();
    }

    private void Rebuild()
    {
        Groups.Clear();
        var kinds = _results.Select(r => r.Kind).Distinct().OrderBy(k => k).ToList();
        foreach (var kind in kinds)
        {
            if (_all is { } only && only != kind) continue;
            var all = _results.Where(r => r.Kind == kind).ToList();
            var limit = _all == kind ? all.Count : kinds.Count == 1 ? PerSingleGroup : PerGroup;
            var rows = all.Take(limit).Select(r => new SearchRow(r, SecondLine(r), IsLate(r))).ToList();
            var header = string.Format(Localizer.Get("Search.Group"), Localizer.Get("Search.Kind." + kind), all.Count);
            var more = all.Count > limit
                ? (string.Format(Localizer.Get("Search.ShowAll"), all.Count), new RelayCommand(() => { _all = kind; Rebuild(); FocusRequested?.Invoke(); }))
                : ((string?)null, (RelayCommand?)null);
            Groups.Add(new SearchGroup(kind, header, rows, all.Count, more.Item1, more.Item2));
        }

        Select(VisibleRows.Count > 0 ? 0 : -1);
        Refresh();
    }

    private void Select(int index)
    {
        var rows = VisibleRows;
        for (var i = 0; i < rows.Count; i++) rows[i].IsSelected = i == index;
        _selected = index;
        OnPropertyChanged(nameof(SelectedRow));
    }

    private bool IsLate(SearchResult r) => r.Kind == SearchGroupKind.Task && !r.Done && r.Date is { } due && due.Date < _clock().Date;

    private static string DueLine(DateTime due, DateTime today)
    {
        var days = (due.Date - today).Days;
        var left = days < 0 ? string.Format(Localizer.Get("Search.Task.Late"), -days)
            : days == 0 ? Localizer.Get("Search.Task.Today")
            : string.Format(Localizer.Get("Search.Task.Left"), days);
        return string.Format(Localizer.Get("Search.Task.Due"), Day(due), left);
    }

    /// <summary>The second line of a row, by kind (三层规划 十.2, 结果面板).</summary>
    public string SecondLine(SearchResult r)
    {
        var today = _clock().Date;
        switch (r.Kind)
        {
            case SearchGroupKind.Task:
                if (r.Done) return Localizer.Get("Search.Task.Done");
                return r.Date is { } due ? DueLine(due, today) : Localizer.Get("Search.Task.NoDue");
            case SearchGroupKind.Calendar:
                var when = r.Date is { } d ? Day(d) : string.Empty;
                return r.Start is { } s && r.End is { } e ? $"{when} {s:hh\\:mm}–{e:hh\\:mm}" : when;
            case SearchGroupKind.Pending:
                var facts = r.Detail.Length == 0 && r.Date is { } until ? DueLine(until, today) : r.Detail;
                return facts.Length > 0 ? string.Format(Localizer.Get("Search.Pending.With"), facts) : Localizer.Get("Search.Pending");
            case SearchGroupKind.Material:
                var excerpt = r.Detail.Length > 0 ? " · " + r.Detail : string.Empty;
                return (r.Recording && r.Page is null ? Localizer.Get("Knowledge.Origin.Recording")
                    : string.Format(Localizer.Get(r.Recording ? "Search.Material.Minute" : "Search.Material.Page"), r.Page ?? 1)) + excerpt;
            case SearchGroupKind.MailFile:
                // design 55, R24: the mail it came in, and the day it was taken out
                var came = r.Detail.Length > 0 ? string.Format(Localizer.Get("Search.MailFile.From"), r.Detail) : Localizer.Get("Search.MailFile");
                return r.Date is { } taken ? came + " · " + Day(taken) : came;
            case SearchGroupKind.Review:
                var parts = r.Detail.Split('|', 2);
                return string.Format(Localizer.Get("Search.Review.Line"), parts[0], r.Page ?? 1, parts.Length > 1 ? parts[1] : string.Empty);
            case SearchGroupKind.Chat:
                // design 32, R34: the conversation it was said in, and when
                return r.Date is { } said ? r.Detail + " · " + (r.Start is { } clock ? WhenText.Stamp(said.Date + clock, today) : WhenText.StampDay(said, today)) : r.Detail;
            default:
                var section = Localizer.HasKey("Search.Notes." + r.Detail) ? Localizer.Get("Search.Notes." + r.Detail) : Localizer.Get("Search.Notes.Other");
                // design 25, R11 (C11): when the note was written, without a weekday
                return r.Date is { } at ? section + " · " + (r.Start is { } t ? WhenText.Stamp(at.Date + t, today) : WhenText.StampDay(at, today)) : section;
        }
    }

    private static string Day(DateTime d) => WhenText.Date(d); // design 12, F16: the one date format

    private void Refresh()
    {
        OnPropertyChanged(nameof(ShowBox));
        OnPropertyChanged(nameof(ShowGlassOnly));
        OnPropertyChanged(nameof(IsOverPage));
        OnPropertyChanged(nameof(ShowRecent));
        OnPropertyChanged(nameof(ShowResults));
        OnPropertyChanged(nameof(ShowNone));
        OnPropertyChanged(nameof(ShowPanel));
        OnPropertyChanged(nameof(NoneText));
        OnPropertyChanged(nameof(AskText));
        OnPropertyChanged(nameof(Words));
    }
}
