namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 06 in the demo: six made-up materials, a reading that answers by the words in the path ("scan" has no
/// text, "broken" cannot be read, .pptx is Office), adding and removing in memory.
/// </summary>
public sealed partial class DemoShellDataSource
{
    private List<KnowledgeDocumentInfo>? _knowledge;
    private readonly Dictionary<string, List<KnowledgeImportItem>> _knowledgePreviews = [];
    private int _knowledgeNext = 100;

    private List<KnowledgeDocumentInfo> Knowledge => _knowledge ??=
    [
        Demo("1", "SAD 第 3 讲（自编）.pdf", KnowledgeOrigin.Local, DemoSadPath, 3, [2], 9, -1, true),
        Demo("2", "用例图笔记（自编）.md", KnowledgeOrigin.Local, "demo-notes.md", 1, [], 4, -2, false),
        Demo("3", "AI 归纳：需求分析", KnowledgeOrigin.AiSummary, null, 1, [], 1, -3, false),
        Demo("4", "SAD 第 3 讲（复习表）", KnowledgeOrigin.ReviewSheet, DemoSadPath, 0, [], 2, -4, true),
        Demo("5", "CAT304 Week 5 slides.pdf", KnowledgeOrigin.Portal, "portal-files/CAT304/week5.pdf", 18, [], 36, -6, false, missing: true),
        Demo("6", "组会通知（收录的邮件）", KnowledgeOrigin.Mail, null, 1, [], 1, -8, false, from: "学校邮箱 · 收件箱（演示）"),
    ];

    /// <param name="from">What follows "from" when it is not the path: where a mail put into the knowledge base was read (12-17).</param>
    private static KnowledgeDocumentInfo Demo(string id, string name, KnowledgeOrigin origin, string? path, int pages, IReadOnlyList<int> empty,
        int passages, int daysAgo, bool canOpen, bool missing = false, string? from = null) =>
        new(id, name, origin, path, from ?? path, canOpen, missing, false, pages, empty, passages, -1, DateTime.Today.AddDays(daysAgo).AddHours(9),
            origin != KnowledgeOrigin.ReviewSheet, origin == KnowledgeOrigin.Portal);

    public IReadOnlyList<KnowledgeDocumentInfo> KnowledgeDocuments() => Knowledge.OrderByDescending(d => d.AddedAt).ToList();

    public KnowledgeDocumentInfo? KnowledgeDocument(string documentId) => Knowledge.FirstOrDefault(d => d.Id == documentId);

    public Task<KnowledgeImportPreview> KnowledgeReadAsync(IReadOnlyList<string> paths, IProgress<KnowledgeReadProgress>? progress = null,
        CancellationToken ct = default)
    {
        // a scan that is being read until the test or the picture is done with it
        if (paths.FirstOrDefault(p => p.Contains("slow", StringComparison.OrdinalIgnoreCase)) is { } slow)
        {
            progress?.Report(new KnowledgeReadProgress(1, paths.Count, System.IO.Path.GetFileName(slow), 4, 30, false, FromPictures: true));
            return Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => KnowledgeImportPreview.NotAvailable, CancellationToken.None);
        }

        var items = paths.Take(10).Select((path, i) =>
        {
            var name = System.IO.Path.GetFileName(path);
            var office = System.IO.Path.GetExtension(path).ToLowerInvariant() is ".pptx" or ".ppt" or ".docx" or ".doc";
            progress?.Report(new KnowledgeReadProgress(i + 1, paths.Count, name, 12, 12, false));
            if (path.Contains("scan", StringComparison.OrdinalIgnoreCase))
                return new KnowledgeImportItem(path, name, KnowledgeImportProblem.NoText, 0, 0, [], false, office);
            if (path.Contains("broken", StringComparison.OrdinalIgnoreCase))
                return new KnowledgeImportItem(path, name, KnowledgeImportProblem.Unreadable, 0, 0, [], false, office);
            var replaces = Knowledge.Any(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase));
            // design 55, R22: a file taken out of mail asks whether a cloud model may read it too
            var fromMail = path.StartsWith(MailFilesRoot, StringComparison.OrdinalIgnoreCase);
            // the attachment's own name, as the real store keeps it with the file
            if (fromMail && MailFiles.Values.SelectMany(f => f).FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)) is { } mailFile)
                name = mailFile.Name;
            // Fable 12-17 ⑥: read again, a file from mail starts with the answer it had
            var wasCloud = fromMail && Knowledge.FirstOrDefault(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase)) is { Cloud: true };
            return new KnowledgeImportItem(path, name, KnowledgeImportProblem.None, 12, 41, [7], replaces, office, FromMail: fromMail, WasCloud: wasCloud,
                WasTextbook: Knowledge.Any(d => d.Textbook && string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase)));
        }).ToList();
        var id = "demo-" + (_knowledgeNext++);
        _knowledgePreviews[id] = items;
        return Task.FromResult(new KnowledgeImportPreview(id, items, paths.Count > 10));
    }

    /// <summary>Design 55, R22: the answers to 「云端模型也可以看」, in order.</summary>
    public List<bool> ImportCloudChoices { get; } = [];

    public Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, CancellationToken ct = default) => DemoImport(previewId, null);

    public Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, bool cloudForMail, CancellationToken ct = default)
    {
        ImportCloudChoices.Add(cloudForMail);
        return DemoImport(previewId, cloudForMail);
    }

    /// <summary>Design 46, 2-4 R1: the files ticked 「这是教材」, one list for each import.</summary>
    public List<IReadOnlyList<string>> ImportTextbooks { get; } = [];

    public Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, bool? cloudForMail, IReadOnlySet<string> textbooks, CancellationToken ct = default)
    {
        if (cloudForMail is { } cloud) ImportCloudChoices.Add(cloud);
        ImportTextbooks.Add(textbooks.ToList());
        return DemoImport(previewId, cloudForMail, textbooks);
    }

    private Task<KnowledgeImportResult> DemoImport(string previewId, bool? cloudForMail, IReadOnlySet<string>? textbooks = null)
    {
        if (!_knowledgePreviews.Remove(previewId, out var items))
            return Task.FromResult(new KnowledgeImportResult([], [], CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Missing")));
        var imported = new List<KnowledgeImported>();
        foreach (var item in items.Where(i => i.Problem == KnowledgeImportProblem.None))
        {
            Knowledge.RemoveAll(d => string.Equals(d.Path, item.Path, StringComparison.OrdinalIgnoreCase));
            var id = (_knowledgeNext++).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Knowledge.Add(new KnowledgeDocumentInfo(id, item.Name, item.FromMail ? KnowledgeOrigin.MailFile : KnowledgeOrigin.Local, item.Path, item.Path,
                true, false, false, item.Pages, item.EmptyPages, item.Passages, -1, DateTime.Now, true, false,
                Cloud: !item.FromMail || cloudForMail == true, Textbook: textbooks?.Contains(item.Path) == true));
            imported.Add(new KnowledgeImported(id, item.Name, item.Pages, item.Passages, Terms: textbooks?.Contains(item.Path) == true ? 35 : -1));
        }

        return Task.FromResult(new KnowledgeImportResult(imported, items.Where(i => i.Problem != KnowledgeImportProblem.None).ToList(), null));
    }

    public void KnowledgeDiscard(string previewId) => _knowledgePreviews.Remove(previewId);

    public string? KnowledgeDelete(string documentId)
    {
        var document = Knowledge.FirstOrDefault(d => d.Id == documentId);
        if (document is null) return CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Missing");
        if (!document.CanDelete) return CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Review.Tip");
        Knowledge.Remove(document);
        return null;
    }
}
