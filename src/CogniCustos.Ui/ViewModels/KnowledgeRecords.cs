namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Where a material in the knowledge base came from (design 06, 6.1). Mail, Web and PortalPage: text that was read from a mail, a web
/// page or a portal page and put into the knowledge base; PortalPage since 12-17, as its text is cleared in another place.
/// </summary>
public enum KnowledgeOrigin { Local, Portal, AiSummary, ReviewSheet, Mail, Web, Legacy, PortalPage }

/// <param name="From">What follows "from" in the preview: the file path, the portal host, the source of saved material; else null.</param>
/// <param name="Indexed">Passages with a vector; -1 when there is no local embedding model (nothing is said on the row).</param>
public sealed record KnowledgeDocumentInfo(string Id, string Name, KnowledgeOrigin Origin, string? Path, string? From,
    bool CanOpen, bool FileMissing, bool FileChanged, int Pages, IReadOnlyList<int> EmptyPages, int Passages,
    int Indexed, DateTime AddedAt, bool CanDelete, bool DeletesFile);

public enum KnowledgeImportProblem { None, NotAvailable, NotFound, Unsupported, TooLarge, NoText, Unreadable, Cancelled, Failed }

/// <param name="ImagePages">12-07: pages whose text was read from a picture by the local vision model ("1–3"); empty: none.</param>
/// <param name="ImageSkipped">12-07: picture pages over the limit, not read.</param>
/// <param name="NoVision">12-07: no text, and no local vision model to read the pictures.</param>
public sealed record KnowledgeImportItem(string Path, string Name, KnowledgeImportProblem Problem, int Pages,
    int Passages, IReadOnlyList<int> EmptyPages, bool Replaces, bool IsOffice,
    string ImagePages = "", int ImageSkipped = 0, bool NoVision = false);

public sealed record KnowledgeImportPreview(string Id, IReadOnlyList<KnowledgeImportItem> Items, bool Trimmed)
{
    public static KnowledgeImportPreview NotAvailable { get; } = new(string.Empty, [], false);
}

/// <param name="FromPictures">12-07: the pages counted are being read from pictures.</param>
public sealed record KnowledgeReadProgress(int File, int Files, string Name, int Page, int Pages, bool Converting, bool FromPictures = false);

public sealed record KnowledgeImported(string DocumentId, string Name, int Pages, int Passages);

public sealed record KnowledgeImportResult(IReadOnlyList<KnowledgeImported> Imported,
    IReadOnlyList<KnowledgeImportItem> Failed, string? Failure);

/// <summary>One source under an answer: the material, the page (originals only) and the passage (design 06, R28–R30).</summary>
public sealed record AnswerSourceInfo(string DocumentId, string Name, KnowledgeOrigin Origin, int? Page, string? PassageId, bool ByMeaning);
