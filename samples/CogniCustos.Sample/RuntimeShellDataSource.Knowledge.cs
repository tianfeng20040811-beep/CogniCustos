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

    private readonly ConcurrentDictionary<string, List<ReadFile>> _previews = new(StringComparer.Ordinal);

    /// <summary>
    /// A file read for the preview, with its size and SHA-256 taken when it was read (design 46, 2-3 R1), and, for a file taken
    /// out of mail, its path below mail-files (design 55, R22).
    /// </summary>
    private sealed record ReadFile(MaterialText Text, long? Bytes, string? Sha256, string? MailFile = null);

    /// <summary>Design 55, R22: what a material from mail keeps in source_ref, before its path below mail-files.</summary>
    private const string MailFileRef = "mailfile:";

    private SqliteKnowledgeBase? KnowledgeStore => _rt.KnowledgeStore;

    private KnowledgeOrigin OriginOf(KnowledgeDocument d) =>
        d.Kind == "review" ? KnowledgeOrigin.ReviewSheet
        : d.Kind == "summary" ? KnowledgeOrigin.AiSummary
        : d.Kind == PageWords.Recording ? KnowledgeOrigin.Recording // design 47, 3-7
        : d.SourceRef is { } f && f.StartsWith(MailFileRef, StringComparison.Ordinal) ? KnowledgeOrigin.MailFile // design 55, R22
        : ReadTextOf(d) is { } read ? read.Origin
        : d.SourceRef is { } h && h.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? KnowledgeOrigin.Portal
        : d.SourceRef == "knowledge.json" ? KnowledgeOrigin.Legacy
        : KnowledgeOrigin.Local;

    /// <summary>
    /// The file behind a material: its path, or a portal file re-found under the current data folder (in Core since design 31, step 12),
    /// or a file from mail re-found there (design 55, R30).
    /// </summary>
    private string? FileOf(KnowledgeDocument d) => KnowledgeFiles.Find(d, _rt.Root); // R30 is in Find since 待定 1016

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
            KnowledgeOrigin.Local or KnowledgeOrigin.MailFile or KnowledgeOrigin.Recording => file ?? d.Path, // where it is now (design 49, 5-4 R7)
            KnowledgeOrigin.Portal => Uri.TryCreate(d.SourceRef, UriKind.Absolute, out var u) ? u.Host : d.SourceRef,
            KnowledgeOrigin.Mail or KnowledgeOrigin.Web or KnowledgeOrigin.PortalPage => read?.From,
            _ => null,
        };
        // design 46, 2-3 R2: "changed" only once a look in the background has compared the file (RuntimeShellDataSource.Reimport.cs)
        var changed = file is not null && FileChangedOf(d);
        return new KnowledgeDocumentInfo(d.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), read?.Name ?? d.Name, origin, d.Path, from, // the path its questions, last page and review sheet are kept under; opening it finds the file (49 5-4 R7)
            file is not null && DocumentOpener.IsSupported(file), d.Path is { Length: > 0 } && file is null && origin != KnowledgeOrigin.Recording, changed, // a recording is not needed again (47 3-7, R8)
            d.Pages, d.EmptyPages, d.Passages, -1, d.ImportedAt.LocalDateTime, origin != KnowledgeOrigin.ReviewSheet,
            file is not null && Path.GetFullPath(file).StartsWith(portalRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
            KnowledgeFiles.CourseOf(d.Name, d.Path), d.Kind == "textbook", // design 46, 2-3 R6: the list's filters
            d.Cloud); // design 55, R22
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
            var texts = new List<ReadFile>();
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
                // design 49, 5-4 R7: read from where the file is now, and keep the path the records know it by
                var disk = MovedMaterials.Resolve(path, _rt.Root) ?? path;
                var text = MaterialReader.Read(disk, _rt.Root, pageProgress, ct);
                if (disk != path) text = text with { Path = path, Name = name };
                // 12-07: pages without text (a scan, screenshots saved as PDF) are read from pictures: the built-in text reader
                // first, the local vision model when that reads too little (12-16 ruling)
                var pictures = new ImagePagesResult(text.Pages, [], 0, false);
                if (text.Problem is MaterialProblem.None or MaterialProblem.NoText && text.Pages.Any(string.IsNullOrWhiteSpace)
                    && !Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase)
                    && !Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase))
                {
                    var pictureProgress = new DirectProgress<(int Done, int Total)>(p =>
                        progress?.Report(new KnowledgeReadProgress(file, chosen.Count, name, Math.Min(p.Done + 1, p.Total), p.Total, false, true)));
                    pictures = ImagePageText.FillAsync(disk, _rt.Root, text.Pages, (png, c) => _rt.ReadPagePictureAsync(png, c), pictureProgress, ct)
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
                        MaterialProblem.Protected => KnowledgeImportProblem.Protected,
                        _ => KnowledgeImportProblem.Unreadable,
                    }, 0, 0, [], false, office, NoVision: text.Problem == MaterialProblem.NoText && pictures.VisionMissing));
                    continue;
                }

                if (text.Pages.Count > MaxPages)
                {
                    items.Add(new KnowledgeImportItem(path, name, KnowledgeImportProblem.TooLarge, text.Pages.Count, 0, [], false, office));
                    continue;
                }

                // design 55, R22: a file taken out of mail keeps the attachment's own name (the kept copy may be "name (2).pdf")
                var mailFile = _rt.BelowMailFiles(path);
                if (mailFile is not null && _rt.MailFiles.NameAt(mailFile) is { Length: > 0 } attachment)
                    (name, text) = (attachment, text with { Name = attachment });
                var preview = store.Preview(new MaterialImport(name, "material", path, text.Pages));
                var stamp = KnowledgeFiles.Stamp(disk);
                texts.Add(new ReadFile(text, stamp?.Bytes, stamp?.Sha256, mailFile));
                items.Add(new KnowledgeImportItem(path, preview.Name, KnowledgeImportProblem.None, preview.Pages, preview.Passages,
                    preview.EmptyPages, preview.Replaces, office, ImagePageText.Ranges(pictures.ImagePages), pictures.Skipped,
                    FromMail: mailFile is not null,
                    // Fable 12-17 ⑥: read again, a file from mail starts with the answer it had
                    WasCloud: mailFile is not null && OldVersionOf(store, path) is { Cloud: true },
                    WasTextbook: OldVersionOf(store, path) is { Kind: "textbook" })); // design 46, 2-4 R1
            }

            var id = Guid.NewGuid().ToString("N");
            // a new read drops the one before (6.2)
            _previews.Clear();
            _previews[id] = texts;
            return new KnowledgeImportPreview(id, items, trimmed);
        }, ct);
    }

    public Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, CancellationToken ct = default) => Import(previewId, null, null, ct);

    /// <summary>Design 55, R22: the student's answer to 「云端模型也可以看」 goes with the files from mail.</summary>
    public Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, bool cloudForMail, CancellationToken ct = default) =>
        Import(previewId, cloudForMail, null, ct);

    /// <summary>Design 46, 2-4 R1: with the ticks 「这是教材」.</summary>
    public Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, bool? cloudForMail, IReadOnlySet<string> textbooks, CancellationToken ct = default) =>
        Import(previewId, cloudForMail, textbooks, ct);

    private Task<KnowledgeImportResult> Import(string previewId, bool? cloudForMail, IReadOnlySet<string>? textbooks, CancellationToken ct)
    {
        if (KnowledgeStore is not { } store || !_previews.TryGetValue(previewId, out var texts))
            return Task.FromResult(new KnowledgeImportResult([], [], CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Unsupported")));
        return Task.Run(() =>
        {
            var imported = new List<KnowledgeImported>();
            var failed = new List<KnowledgeImportItem>();
            string? failure = null;
            foreach (var (text, bytes, sha256, mailFile) in texts)
            {
                try
                {
                    // design 46, 2-3 R4, R5: what the old version had, read before the swap takes it away
                    var old = OldVersionOf(store, text.Path);
                    var oldPages = old is null ? null : store.PageTexts(old.Id);
                    // design 55, R22: a file from mail is marked so, keeps its name, and a cloud model reads it only when the student
                    // said so; read again without an answer, it keeps what it had (a new one stays here)
                    var material = mailFile is null
                        ? new MaterialImport(text.Name, "material", text.Path, text.Pages) { Bytes = bytes, Sha256 = sha256 }
                        : new MaterialImport(text.Name, "material", text.Path, text.Pages, SourceRef: MailFileRef + mailFile)
                        {
                            Bytes = bytes, Sha256 = sha256, Cloud = cloudForMail ?? (old is null ? false : null),
                        };
                    // design 46, 2-4 R1: no tick asked for (an import without the dialog): it stays what it was
                    material = material with { Textbook = textbooks is null ? null : textbooks.Contains(text.Path), Bold = text.Bold };
                    var stored = store.Import(material);
                    var (marks, review) = old is null ? (0, 0) : FollowNewVersion(store, old, oldPages!, stored, text.Pages);
                    imported.Add(new KnowledgeImported(stored.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), stored.Name,
                        stored.Pages, stored.Passages, marks, review, stored.Kind == "textbook" ? store.TermCount(stored.Id) : -1));
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[kb] {text.Name}: {ex.Message}");
                    failure = CogniCustos.Ui.Localization.Localizer.WriteFailed(PlainErrors.Say(ex));
                    failed.Add(new KnowledgeImportItem(text.Path, text.Name, KnowledgeImportProblem.Failed, text.Pages.Count, 0, [], false, false));
                }
            }

            // review 12-23, item 26: nothing written: the text read stays, so the same preview can be confirmed again
            if (imported.Count > 0) _previews.TryRemove(previewId, out _);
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
    internal IReadOnlyList<AnswerSourceInfo> SourcesOf(ChatReply reply) => SourcesOf(reply.Sources);

    private IReadOnlyList<AnswerSourceInfo> SourcesOf(IReadOnlyList<AnswerSource> sources) =>
        sources.Select(s =>
        {
            var d = new KnowledgeDocument(s.DocumentId, s.Name, s.Kind, null, 0, [], 0, DateTimeOffset.MinValue, SourceRef: s.SourceRef);
            return new AnswerSourceInfo(s.DocumentId.ToString(System.Globalization.CultureInfo.InvariantCulture), NameOf(d), OriginOf(d),
                s.Page, s.PassageId?.ToString(System.Globalization.CultureInfo.InvariantCulture), s.Via is "vector");
        }).ToList();
}
