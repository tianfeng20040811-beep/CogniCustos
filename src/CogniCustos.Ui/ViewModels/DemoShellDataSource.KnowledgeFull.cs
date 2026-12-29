namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 06, F7 in the demo: made-up passages for each material and a plain word search over them.</summary>
public sealed partial class DemoShellDataSource
{
    private static readonly string[] DemoSentences =
    [
        "用例图描述参与者和系统之间的交互，参与者是系统边界外的角色。",
        "include 关系表示一个用例总会调用另一个用例；extend 只在条件满足时插入。",
        "系统边界用一个矩形表示，用例画在边界里面。",
        "Use case descriptions list the main flow and the alternative flows.",
        "需求分析先确定干系人，再写功能需求和非功能需求。",
        "活动图展示一个流程里各步骤的先后和分支。",
    ];

    /// <summary>Tests (review 12-23, item 20): makes one material as long as a real text file.</summary>
    public void SetPassages(string documentId, int count)
    {
        var at = Knowledge.FindIndex(d => d.Id == documentId);
        Knowledge[at] = Knowledge[at] with { Passages = count };
    }

    /// <summary>The demo material's passages: its count, spread over its pages, sentences from a fixed list.</summary>
    private List<KnowledgePassageInfo> DemoPassages(KnowledgeDocumentInfo doc, string? highlight)
    {
        var pages = Math.Max(1, doc.Pages);
        return Enumerable.Range(0, Math.Max(1, doc.Passages)).Select(i =>
        {
            var id = $"{doc.Id}-{i + 1}";
            var page = doc.Pages == 0 ? 0 : 1 + i * pages / Math.Max(1, doc.Passages);
            return new KnowledgePassageInfo(id, page, DemoSentences[(i + doc.Id.Length) % DemoSentences.Length], id == highlight);
        }).ToList();
    }

    public KnowledgePassagePage KnowledgePassages(string documentId, int? page = null, int skip = 0, int take = 40, string? highlight = null)
    {
        if (Knowledge.FirstOrDefault(d => d.Id == documentId) is not { } doc) return KnowledgePassagePage.Empty;
        var all = DemoPassages(doc, highlight).Where(p => page is null || p.Page == page).ToList();
        return new KnowledgePassagePage(all.Skip(skip).Take(take).ToList(), all.Count);
    }

    public Task<IReadOnlyList<KnowledgeSearchRow>> KnowledgeSearchAsync(string query, bool byMeaning = false, CancellationToken ct = default)
    {
        var words = query.Split([' ', '　'], StringSplitOptions.RemoveEmptyEntries);
        IReadOnlyList<KnowledgeSearchRow> rows = Knowledge
            .SelectMany(doc => DemoPassages(doc, null).Select(p => (doc, p)))
            .Where(x => words.All(w => x.p.Text.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .Take(30)
            .Select(x => new KnowledgeSearchRow(x.doc.Id, x.doc.Name, x.doc.Origin, x.p.Page == 0 ? null : x.p.Page, x.p.Id, x.p.Text, words, false))
            .ToList();
        return Task.FromResult(rows);
    }
}
