using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One choice in a filter above the knowledge list: its key ("" is "all") and the words shown for it.</summary>
public sealed record KnowledgeFilterOption(string Key, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Design 46, 2-3 R6: filters above the knowledge list, by course, type and source, shown only when there are more than
/// <see cref="FiltersFrom"/> minus one materials. Each offers only what the list has. They change what the list shows,
/// never which materials an answer may use.
/// </summary>
public sealed partial class KnowledgeViewModel
{
    /// <summary>The filters show from this many materials on (more than 8).</summary>
    public const int FiltersFrom = 9;

    private const string All = "";
    private const string NoCourse = "\u0000none";
    private static readonly string[] TypeOrder = ["material", "textbook", "review", "ai", "originals", "recording"];
    private static readonly string[] SourceOrder = ["own", "portal", "mail", "web"]; // design 55 split 「邮件和网页」 in two

    private string _courseFilter = All;
    private string _typeFilter = All;
    private string _sourceFilter = All;
    private bool _rebuilding;

    public ObservableCollection<KnowledgeFilterOption> CourseOptions { get; } = [];
    public ObservableCollection<KnowledgeFilterOption> TypeOptions { get; } = [];
    public ObservableCollection<KnowledgeFilterOption> SourceOptions { get; } = [];

    public bool ShowFilters => Rows.Count >= FiltersFrom;

    public KnowledgeFilterOption? CourseFilter
    {
        get => CourseOptions.FirstOrDefault(o => o.Key == _courseFilter);
        set => Choose(ref _courseFilter, value);
    }

    public KnowledgeFilterOption? TypeFilter
    {
        get => TypeOptions.FirstOrDefault(o => o.Key == _typeFilter);
        set => Choose(ref _typeFilter, value);
    }

    public KnowledgeFilterOption? SourceFilter
    {
        get => SourceOptions.FirstOrDefault(o => o.Key == _sourceFilter);
        set => Choose(ref _sourceFilter, value);
    }

    public bool IsFiltered => ShowFilters && (_courseFilter != All || _typeFilter != All || _sourceFilter != All);

    public int ShownCount => Rows.Count(r => r.IsShown);

    public string FilterCountText => string.Format(Localizer.Get("Knowledge.Filter.Count"), ShownCount, Rows.Count);

    public bool NoneMatch => IsFiltered && ShownCount == 0;

    private RelayCommand? _clearFilters;

    public RelayCommand ClearFiltersCommand => _clearFilters ??= new RelayCommand(ClearFilters);

    public void ClearFilters()
    {
        _courseFilter = _typeFilter = _sourceFilter = All;
        ApplyFilters();
    }

    private void Choose(ref string field, KnowledgeFilterOption? option)
    {
        // a list being rebuilt sets the box to nothing for a moment: that is not the student choosing "all"
        if (_rebuilding || option is null || field == option.Key) return;
        field = option.Key;
        ApplyFilters();
    }

    /// <summary>After the list is read again (or the language changed): the choices it has now, keeping what is still there.</summary>
    private void RebuildFilters()
    {
        _rebuilding = true;
        try
        {
            Fill(CourseOptions, Localizer.Get("Knowledge.Filter.Course.All"),
                Rows.Select(r => r.CourseKey.Length == 0 ? NoCourse : r.CourseKey).Distinct()
                    .OrderBy(k => k == NoCourse ? 1 : 0).ThenBy(k => k, StringComparer.OrdinalIgnoreCase)
                    .Select(k => new KnowledgeFilterOption(k, k == NoCourse ? Localizer.Get("Knowledge.Filter.Course.None") : k)));
            Fill(TypeOptions, Localizer.Get("Knowledge.Filter.Type.All"),
                TypeOrder.Where(t => Rows.Any(r => r.TypeKey == t)).Select(t => new KnowledgeFilterOption(t, Localizer.Get("Knowledge.Filter.Type." + t))));
            Fill(SourceOptions, Localizer.Get("Knowledge.Filter.Source.All"),
                SourceOrder.Where(s => Rows.Any(r => r.SourceKey == s)).Select(s => new KnowledgeFilterOption(s, Localizer.Get("Knowledge.Filter.Source." + s))));
            if (CourseOptions.All(o => o.Key != _courseFilter)) _courseFilter = All;
            if (TypeOptions.All(o => o.Key != _typeFilter)) _typeFilter = All;
            if (SourceOptions.All(o => o.Key != _sourceFilter)) _sourceFilter = All;
        }
        finally { _rebuilding = false; }

        ApplyFilters(select: false);
    }

    private static void Fill(ObservableCollection<KnowledgeFilterOption> options, string all, IEnumerable<KnowledgeFilterOption> found)
    {
        options.Clear();
        options.Add(new KnowledgeFilterOption(All, all));
        foreach (var option in found) options.Add(option);
    }

    private bool Passes(KnowledgeRow row) =>
        !ShowFilters
        || (_courseFilter == All || (_courseFilter == NoCourse ? row.CourseKey.Length == 0 : string.Equals(row.CourseKey, _courseFilter, StringComparison.OrdinalIgnoreCase)))
        && (_typeFilter == All || row.TypeKey == _typeFilter)
        && (_sourceFilter == All || row.SourceKey == _sourceFilter);

    /// <summary>Shows the rows the filters let through; a chosen row that goes out of sight gives way to the first shown.</summary>
    private void ApplyFilters(bool select = true)
    {
        foreach (var row in Rows) row.IsShown = Passes(row);
        if (select && Selected is { IsShown: false } && Rows.FirstOrDefault(r => r.IsShown) is { } first) Select(first);
        OnPropertyChanged(nameof(ShowFilters));
        OnPropertyChanged(nameof(CourseFilter));
        OnPropertyChanged(nameof(TypeFilter));
        OnPropertyChanged(nameof(SourceFilter));
        OnPropertyChanged(nameof(IsFiltered));
        OnPropertyChanged(nameof(ShownCount));
        OnPropertyChanged(nameof(FilterCountText));
        OnPropertyChanged(nameof(NoneMatch));
    }
}
