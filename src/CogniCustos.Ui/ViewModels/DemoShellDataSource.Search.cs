using System;
using System.Collections.Generic;
using System.Linq;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Global search in the demo: a fixed set of results for screenshots and the interface tests.</summary>
public sealed partial class DemoShellDataSource
{
    private readonly List<string> _recentSearches = ["SDLC", "数据库"];

    public IReadOnlyList<SearchResult> Search(string query)
    {
        var today = DateTime.Today;
        var doc = Knowledge.FirstOrDefault()?.Id ?? "1";
        var all = new List<SearchResult>
        {
            new(SearchGroupKind.Task, "SDLC 作业：需求分析报告", string.Empty, "t1", today.AddDays(3)),
            new(SearchGroupKind.Task, "复习 SDLC 第 2 章", string.Empty, "t2", today.AddDays(-1)),
            new(SearchGroupKind.Calendar, "SDLC 小组讨论", string.Empty, "1", today.AddDays(1), TimeSpan.FromHours(14), TimeSpan.FromHours(16)),
            new(SearchGroupKind.Pending, "SDLC 测验时间改了", "门户 · 测验 2", "p1"),
            new(SearchGroupKind.Material, "SDLC_Lecture4.pdf", "…the SDLC phases are planning, analysis…", doc, Page: 4),
            new(SearchGroupKind.Review, "SDLC 有哪几个阶段？", "SDLC_Lecture4.pdf|计划、分析、设计、实现、测试、维护", "r1", Page: 4),
            new(SearchGroupKind.Notes, "问：SDLC 和敏捷有什么不同？", "requests", "requests", today.AddDays(-2), TimeSpan.FromHours(20.2)),
        };
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return all.Where(r => words.All(w => (r.Title + " " + r.Detail).Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    public IReadOnlyList<string> RecentSearches() => _recentSearches.ToList();

    public void RememberSearch(string term)
    {
        if (string.IsNullOrWhiteSpace(term)) return;
        _recentSearches.RemoveAll(t => t.Equals(term, StringComparison.OrdinalIgnoreCase));
        _recentSearches.Insert(0, term.Trim());
        if (_recentSearches.Count > 8) _recentSearches.RemoveRange(8, _recentSearches.Count - 8);
    }

    public void ForgetSearch(string? term)
    {
        if (term is null) _recentSearches.Clear();
        else _recentSearches.RemoveAll(t => t == term);
    }
}
