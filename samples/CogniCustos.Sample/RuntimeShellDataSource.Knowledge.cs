using System.Collections.Concurrent;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Documents;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 06 F1–F3 through the bridge: read with a preview, add on confirm, list, remove, and where a source goes.</summary>
public sealed partial class RuntimeShellDataSource
{
    /// <summary>A material holds at most this many pages (R8).</summary>
    private const int MaxPages = 3000;

    private readonly ConcurrentDictionary<string, List<MaterialText>> _previews = new(StringComparer.Ordinal);

    private SqliteKnowledgeBase? KnowledgeStore => _rt.KnowledgeStore;

    private KnowledgeOrigin OriginOf(KnowledgeDocument d) =>
        d.Kind == "review" ? KnowledgeOrigin.ReviewSheet
        : d.Kind == "summary" ? KnowledgeOrigin.AiSummary
        : ReadTextOf(d) is { } read ? read.Origin
        : d.SourceRef is { } h && h.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? KnowledgeOrigin.Portal
        : d.SourceRef == "knowledge.json" ? KnowledgeOrigin.Legacy
        : KnowledgeOrigin.Local;

    /// <summary>The file behind a material: its path, or a portal file re-found under the current data folder (in Core since design 31, step 12).</summary>
    private string? FileOf(KnowledgeDocument d) => KnowledgeFiles.Find(d, _rt.Root);

    /// <summary>
    /// 12-17, the coordinator's second knowledge fix: a material put in with 收录 is the mail or page that was read, never the
    /// student's own file. Its name
    /// is the mail's subject or the page's title, its origin the kind of text it was (mail, web page or portal page, which also says
    /// where that text is cleared once the material leaves the knowledge base) and its source where it was read: the mailbox, the
    /// site, the portal address. The app reads these three kinds. Null for every other material. An accepted text is never cleared,
    /// so its text is gone only if the data was damaged: then the stored name stays and no source is named.
    /// </summary>
    private (string Name, KnowledgeOrigin Origin, string? From)? ReadTextOf(KnowledgeDocument d)
    {
        if (RawRefOf(d) is not { } r) return null;
        if (_rt.Raw.Get(r["raw:".Length..]) is not { } raw) return (d.Name, d.Kind == "web" ? KnowledgeOrigin.Web : KnowledgeOrigin.Mail, null);
        var origin = raw.Kind switch
        {
            "email" => KnowledgeOrigin.Mail,
            "portal" => KnowledgeOrigin.PortalPage,
            _ => KnowledgeOrigin.Web,
        };
        var from = raw.Source.Trim() is { Length: > 0 } where ? where : null;
        return (raw.Title.Trim() is { Length: > 0 } title ? title : from ?? d.Name, origin, from);
    }

    /// <summary>The name a material is shown by: its own, or the title of the mail or page it came from (12-17).</summary>
    private string NameOf(KnowledgeDocument d) => ReadTextOf(d)?.Name ?? d.Name;

    private KnowledgeDocumentInfo InfoOf(KnowledgeDocument d)
    {
        var read = ReadTextOf(d);
        var origin = OriginOf(d);
        var file = FileOf(d);
        var portalRoot = Path.GetFullPath(Path.Combine(_rt.Root, "portal-files"));
        var from = origin switch
        {
            KnowledgeOrigin.Local => d.Path,
            KnowledgeOrigin.Portal => Uri.TryCreate(d.SourceRef, UriKind.Absolute, out var u) ? u.Host : d.SourceRef,
            KnowledgeOrigin.Mail or KnowledgeOrigin.Web or KnowledgeOrigin.PortalPage => read?.From,
            _ => null,
        };
        var changed = origin == KnowledgeOrigin.Local && file is not null
                      && File.GetLastWriteTime(file) > d.ImportedAt.LocalDateTime.AddSeconds(2);
        return new KnowledgeDocumentInfo(d.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), read?.Name ?? d.Name, origin, d.Path, from,
            file is not null && DocumentOpener.IsSupported(file), d.Path is { Length: > 0 } && file is null, changed,
            d.Pages, d.EmptyPages, d.Passages, -1, d.ImportedAt.LocalDateTime, origin != KnowledgeOrigin.ReviewSheet,
            file is not null && Path.GetFullPath(file).StartsWith(portalRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<KnowledgeDocumentInfo> KnowledgeDocuments() =>
        KnowledgeStore?.Documents().Select(InfoOf).ToList() ?? [];

    public KnowledgeDocumentInfo? KnowledgeDocument(string documentId) =>
        long.TryParse(documentId, out var id) && KnowledgeStore?.Document(id) is { } d
            ? InfoOf(d) with { Id = documentId }
            : null;

    public Task<KnowledgeImportPreview> KnowledgeReadAsync(IReadOnlyList<string> paths, IProgress<KnowledgeReadProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (KnowledgeStore is not { } store) return Task.FromResult(KnowledgeImportPreview.NotAvailable);
        return Task.Run(() =>
        {
            var chosen = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var trimmed = chosen.Count > 10;
            if (trimmed) chosen = chosen.Take(10).ToList();
            var texts = new List<MaterialText>();
            var items = new List<KnowledgeImportItem>();
            for (var i = 0; i < chosen.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var path = chosen[i];
                var file = i + 1;
                var name = Path.GetFileName(path);
                var office = Path.GetExtension(path).ToLowerInvariant() is ".doc" or ".docx" or ".ppt" or ".pptx";
                progress?.Report(new KnowledgeReadProgress(file, chosen.Count, name, 0, 0, office));
                var pageProgress = new Progress<(int Done, int Total)>(p =>
                    progress?.Report(new KnowledgeReadProgress(file, chosen.Count, name, p.Done, p.Total, false)));
                var text = MaterialReader.Read(path, _rt.Root, pageProgress, ct);
                // 12-07: pages without text (a scan, screenshots saved as PDF) are read from pictures: the built-in text reader
                // first, the local vision model when that reads too little (12-16 ruling)
                var pictures = new ImagePagesResult(text.Pages, [], 0, false);
                if (text.Problem is MaterialProblem.None or MaterialProblem.NoText && text.Pages.Any(string.IsNullOrWhiteSpace)
                    && !Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase)
                    && !Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
                {
                    var pictureProgress = new DirectProgress<(int Done, int Total)>(p =>
                        progress?.Report(new KnowledgeReadProgress(file, chosen.Count, name, Math.Min(p.Done + 1, p.Total), p.Total, false, true)));
                    pictures = ImagePageText.FillAsync(path, _rt.Root, text.Pages, (png, c) => _rt.ReadPagePictureAsync(png, c), pictureProgress, ct)
                        .GetAwaiter().GetResult();
                    if (pictures.ImagePages.Count > 0)
                        text = text with { Pages = pictures.Pages, Problem = MaterialProblem.None };
                }

                if (text.Problem != MaterialProblem.None)
                {
                    // the detail has fixed Chinese in it: the log only, never the student's screen
                    if (text.Detail.Length > 0) Console.Error.WriteLine($"[kb] {name}: {text.Problem} {text.Detail}");
                    items.Add(new KnowledgeImportItem(path, name, text.Problem switch
                    {
                        MaterialProblem.NotFound => KnowledgeImportProblem.NotFound,
                        MaterialProblem.Unsupported => KnowledgeImportProblem.Unsupported,
                        MaterialProblem.TooLarge => KnowledgeImportProblem.TooLarge,
                        MaterialProblem.NoText => KnowledgeImportProblem.NoText,
                        _ => KnowledgeImportProblem.Unreadable,
                    }, 0, 0, [], false, office, NoVision: text.Problem == MaterialProblem.NoText && pictures.VisionMissing));
                    continue;
                }

                if (text.Pages.Count > MaxPages)
                {
                    items.Add(new KnowledgeImportItem(path, name, KnowledgeImportProblem.TooLarge, text.Pages.Count, 0, [], false, office));
                    continue;
                }

                var preview = store.Preview(new MaterialImport(name, "material", path, text.Pages));
                texts.Add(text);
                items.Add(new KnowledgeImportItem(path, preview.Name, KnowledgeImportProblem.None, preview.Pages, preview.Passages,
                    preview.EmptyPages, preview.Replaces, office, ImagePageText.Ranges(pictures.ImagePages), pictures.Skipped));
            }

            var id = Guid.NewGuid().ToString("N");
            // a new read drops the one before (6.2)
            _previews.Clear();
            _previews[id] = texts;
            return new KnowledgeImportPreview(id, items, trimmed);
        }, ct);
    }

    public Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, CancellationToken ct = default)
    {
        if (KnowledgeStore is not { } store || !_previews.TryRemove(previewId, out var texts))
            return Task.FromResult(new KnowledgeImportResult([], [], CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Unsupported")));
        return Task.Run(() =>
        {
            var imported = new List<KnowledgeImported>();
            var failed = new List<KnowledgeImportItem>();
            string? failure = null;
            foreach (var text in texts)
            {
                try
                {
                    var stored = store.Import(new MaterialImport(text.Name, "material", text.Path, text.Pages));
                    imported.Add(new KnowledgeImported(stored.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), stored.Name,
                        stored.Pages, stored.Passages));
                }
                catch (Exception ex)
                {
                    failure = ex.Message;
                    failed.Add(new KnowledgeImportItem(text.Path, text.Name, KnowledgeImportProblem.Failed, text.Pages.Count, 0, [], false, false));
                }
            }

            return new KnowledgeImportResult(imported, failed, failure);
        }, ct);
    }

    public void KnowledgeDiscard(string previewId) => _previews.TryRemove(previewId, out _);

    public string? KnowledgeDelete(string documentId)
    {
        if (KnowledgeStore is not { } store) return CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Unsupported");
        if (!long.TryParse(documentId, out var id) || store.Document(id) is not { } document)
            return CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Missing");
        var info = InfoOf(document);
        if (info.Origin == KnowledgeOrigin.ReviewSheet) return CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Review.Tip");
        if (!store.Delete(id)) return CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Missing");
        if (info.DeletesFile && FileOf(document) is { } file)
        {
            try { File.Delete(file); }
            catch (Exception ex) { Console.Error.WriteLine($"[kb] the downloaded copy stays: {ex.Message}"); }
        }

        // a text put in with 收录 goes back to the text read, where 清除读到的原文 clears it
        if (RawRefOf(document) is { } r)
            _rt.Raw.SetStatus(r["raw:".Length..], "dismissed");
        return null;
    }

    /// <summary>
    /// The text read that a material came from. 收录 (<see cref="CogniCustosRuntime.AcceptRawAsync"/>) names the material
    /// "raw:&lt;id&gt;" and leaves its source empty, so the name is read too; a file's name cannot hold a colon.
    /// </summary>
    private static string? RawRefOf(KnowledgeDocument document) =>
        document.SourceRef is { } r && r.StartsWith("raw:", StringComparison.Ordinal) ? r
        : document.Name.StartsWith("raw:", StringComparison.Ordinal) ? document.Name : null;

    /// <summary>The sources of an answer, as the interface shows them (a mail or page put in with 收录 by its title, 12-17).</summary>
    internal IReadOnlyList<AnswerSourceInfo> SourcesOf(ChatReply reply) =>
        reply.Sources.Select(s =>
        {
            var d = new KnowledgeDocument(s.DocumentId, s.Name, s.Kind, null, 0, [], 0, DateTimeOffset.MinValue, SourceRef: s.SourceRef);
            return new AnswerSourceInfo(s.DocumentId.ToString(System.Globalization.CultureInfo.InvariantCulture), NameOf(d), OriginOf(d),
                s.Page, s.PassageId?.ToString(System.Globalization.CultureInfo.InvariantCulture), s.Via is "vector");
        }).ToList();
}
