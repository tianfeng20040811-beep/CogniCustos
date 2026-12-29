using System.Globalization;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 06, F7 through the bridge: a material's passages page by page, and the keyword search over every material.</summary>
public sealed partial class RuntimeShellDataSource
{
    public KnowledgePassagePage KnowledgePassages(string documentId, int? page = null, int skip = 0, int take = 40, string? highlight = null)
    {
        if (KnowledgeStore is not { } store || !long.TryParse(documentId, out var id)) return KnowledgePassagePage.Empty;
        var (passages, total) = store.PassagesOf(id, page, skip, take);
        return new KnowledgePassagePage(passages.Select(p =>
        {
            var key = p.Id.ToString(CultureInfo.InvariantCulture);
            return new KnowledgePassageInfo(key, p.Page, ImagePageText.Shown(p.Text), key == highlight);
        }).ToList(), total);
    }

    public async Task<IReadOnlyList<KnowledgeSearchRow>> KnowledgeSearchAsync(string query, bool byMeaning = false, CancellationToken ct = default)
    {
        if (KnowledgeStore is not { } store || string.IsNullOrWhiteSpace(query)) return [];
        var hits = await store.SearchAsync(query, 30, ct).ConfigureAwait(false);
        var terms = SearchTerms.ForQuery(query);
        var byId = store.Documents().ToDictionary(d => d.Id);
        return hits.Where(h => h.DocumentId is { } d && byId.ContainsKey(d)).Select(h =>
        {
            var doc = byId[h.DocumentId!.Value];
            // the words to mark: those of the question that the snippet holds
            var snippet = ImagePageText.Shown(h.Snippet);
            var shown = terms.Where(t => snippet.Contains(t, StringComparison.OrdinalIgnoreCase)).ToList();
            return new KnowledgeSearchRow(doc.Id.ToString(CultureInfo.InvariantCulture), NameOf(doc), OriginOf(doc), h.Page,
                h.PassageId?.ToString(CultureInfo.InvariantCulture) ?? "", snippet, shown, h.Via == "vector");
        }).ToList();
    }
}
