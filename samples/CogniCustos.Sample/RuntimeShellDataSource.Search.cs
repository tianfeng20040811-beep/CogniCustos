using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Global search (三层规划 十.2): the runtime's local search, worded for the panel.</summary>
public sealed partial class RuntimeShellDataSource
{
    public IReadOnlyList<SearchResult> Search(string query) =>
        _rt.Search.SearchAsync(query).GetAwaiter().GetResult()
            .Select(h => new SearchResult((SearchGroupKind)(int)h.Kind, h.Title, h.Detail, h.Ref,
                h.Date?.ToDateTime(TimeOnly.MinValue), h.Start, h.End, h.Page, h.Done))
            .ToList();

    public IReadOnlyList<string> RecentSearches() => _rt.Search.Recent();

    public void RememberSearch(string term) => _rt.Search.Remember(term);

    public void ForgetSearch(string? term) => _rt.Search.Forget(term);
}
