namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Where a material in the knowledge base came from (design 06, 6.1). Mail, Web and PortalPage: text that was read from a mail, a web
/// page or a portal page and put into the knowledge base; PortalPage since 12-17, as its text is cleared in another place. MailFile: a
/// file that came with a mail (design 55, R22). Recording: the unchecked text of a recording, whose pages are minutes (design 47, 3-7).
/// </summary>
public enum KnowledgeOrigin { Local, Portal, AiSummary, ReviewSheet, Mail, Web, Legacy, PortalPage, MailFile, Recording }

/// <param name="From">What follows "from" in the preview: the file path, the portal host, the source of saved material; else null.</param>
/// <param name="Indexed">Passages with a vector; -1 when there is no local embedding model (nothing is said on the row).</param>
/// <param name="Course">Design 46, 2-3 R6: the course code it belongs to (a portal file: its course's); null: none.</param>
/// <param name="Textbook">2-3 R6: the material is a textbook (design 46, 2-4).</param>
/// <param name="Cloud">Design 55, R22: a cloud model may read it; false keeps it for the models on this computer.</param>
public sealed record KnowledgeDocumentInfo(string Id, string Name, KnowledgeOrigin Origin, string? Path, string? From,
    bool CanOpen, bool FileMissing, bool FileChanged, int Pages, IReadOnlyList<int> EmptyPages, int Passages,
    int Indexed, DateTime AddedAt, bool CanDelete, bool DeletesFile, string? Course = null, bool Textbook = false, bool Cloud = true);

public enum KnowledgeImportProblem { None, NotAvailable, NotFound, Unsupported, TooLarge, NoText, Unreadable, Cancelled, Failed, Protected }

/// <param name="ImagePages">12-07: pages whose text was read from a picture by the local vision model ("1–3"); empty: none.</param>
/// <param name="ImageSkipped">12-07: picture pages over the limit, not read.</param>
/// <param name="NoVision">12-07: no text, and no local vision model to read the pictures.</param>
/// <param name="FromMail">Design 55, R22: the file came with a mail; by default only the models on this computer may read it.</param>
/// <param name="WasCloud">Design 55 (Fable 12-17 ⑥): a file from mail already in the knowledge base, which a cloud model was allowed to
/// read; read again, the switch starts on.</param>
/// <param name="WasTextbook">Design 46, 2-4 R1: in the knowledge base as a textbook already, so the tick 「这是教材」 starts on.</param>
public sealed record KnowledgeImportItem(string Path, string Name, KnowledgeImportProblem Problem, int Pages,
    int Passages, IReadOnlyList<int> EmptyPages, bool Replaces, bool IsOffice,
    string ImagePages = "", int ImageSkipped = 0, bool NoVision = false, bool FromMail = false, bool WasCloud = false, bool WasTextbook = false);

public sealed record KnowledgeImportPreview(string Id, IReadOnlyList<KnowledgeImportItem> Items, bool Trimmed)
{
    public static KnowledgeImportPreview NotAvailable { get; } = new(string.Empty, [], false);

    /// <summary>Design 55, R22: a file to add came with a mail, so the preview asks whether a cloud model may read it too.</summary>
    public bool FromMail => Items.Any(i => i.FromMail && i.Problem == KnowledgeImportProblem.None);
}

/// <param name="FromPictures">12-07: the pages counted are being read from pictures.</param>
public sealed record KnowledgeReadProgress(int File, int Files, string Name, int Page, int Pages, bool Converting, bool FromPictures = false);

/// <param name="MarksCarried">Design 46, 2-3 R5: imported again, the pages whose names and flags went to the new version.</param>
/// <param name="ReviewMarked">2-3 R4: imported again, the review points now on another page or not in the new version.</param>
/// <param name="Terms">Design 46, 2-4: how many terms a textbook gave; -1: not a textbook.</param>
public sealed record KnowledgeImported(string DocumentId, string Name, int Pages, int Passages, int MarksCarried = 0, int ReviewMarked = 0, int Terms = -1);

/// <param name="KeptHere">Design 55, R22: files from mail were added with 「云端模型也可以看」 off, so only the models here read them.</param>
public sealed record KnowledgeImportResult(IReadOnlyList<KnowledgeImported> Imported,
    IReadOnlyList<KnowledgeImportItem> Failed, string? Failure, bool KeptHere = false);

/// <summary>One source under an answer: the material, the page (originals only) and the passage (design 06, R28–R30).</summary>
public sealed record AnswerSourceInfo(string DocumentId, string Name, KnowledgeOrigin Origin, int? Page, string? PassageId, bool ByMeaning);
