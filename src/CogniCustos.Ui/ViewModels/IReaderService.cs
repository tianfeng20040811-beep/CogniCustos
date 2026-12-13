namespace CogniCustos.Ui.ViewModels;

/// <summary>One rasterised page, as the UI receives it: BGRA32, top row first.</summary>
public sealed record ReaderPageImage(byte[] Bgra, int Width, int Height);

/// <summary>One row of the page index.</summary>
public sealed record ReaderSection(int Page, string Title);

/// <summary>Summary + page index, produced by reading the whole file once.</summary>
/// <param name="Excerpt">User test round 2 (12-06): no model gave a summary; <paramref name="Summary"/> and the index are cut from the file's own text.</param>
public sealed record ReaderOutline(string Summary, IReadOnlyList<ReaderSection> Sections, bool Excerpt = false);

/// <summary>
/// Everything the reader window needs from the outside world, behind one seam.
///
/// The UI never touches a PDF library: it asks for a page as pixels, for the text of a
/// rectangle, and for answers. The demo fills this with a drawn dummy document; the runnable
/// sample fills it with PDFium + the models. That is what keeps the UI project free of
/// Core, of Docnet and of every model call.
/// </summary>
public interface IReaderService
{
    /// <summary>Open a file. Null on success, else the reason it could not be opened.</summary>
    string? Open(string path);

    string Title { get; }

    int PageCount { get; }

    /// <summary>Rasterise a page about <paramref name="targetWidth"/> pixels wide.</summary>
    ReaderPageImage? Render(int page, int targetWidth);

    string PageText(int page);

    /// <summary>Text of the selection (normalised 0..1, origin top-left). Empty when the
    /// region is a picture: the service decides whether to look at it with a vision model.</summary>
    string TextIn(int page, double x0, double y0, double x1, double y1);

    /// <summary>Read the whole file once → summary + page index. May take seconds.</summary>
    Task<ReaderOutline> OutlineAsync(CancellationToken ct = default);

    /// <summary>
    /// Design 27, R51: the same pass, telling how far reading the pages from pictures has got (page being read, pages to
    /// read); nothing is reported for a file with a text layer.
    /// </summary>
    Task<ReaderOutline> OutlineAsync(IProgress<(int Done, int Total)>? pictures, CancellationToken ct = default) =>
        OutlineAsync(ct);

    /// <summary>Design 27, R2: the page's first meaningful line (no footer), at most 80 characters; empty when it has none.</summary>
    string PageHead(int page)
    {
        foreach (var line in PageText(page).Split('\n'))
        {
            var t = line.Trim();
            if (t.Length >= 3) return t.Length > 80 ? t[..80] + "…" : t;
        }

        return string.Empty;
    }

    /// <summary>Design 27, R53: a local vision model can read the words in a box without a text layer.</summary>
    bool CanReadPictures => false;

    /// <summary>Design 27, 10.8: a page without a text layer (its words come from the picture).</summary>
    bool IsPicturePage(int page) => false;

    /// <summary>10.8: 「重新认这一页」: forget the kept text of a picture page and read it again. True when new text came.</summary>
    Task<bool> RereadPictureAsync(int page, CancellationToken ct = default) => Task.FromResult(false);

    /// <summary>Design 27, R52: how many pages of this file have been read from pictures so far (kept after a cancel).</summary>
    int PicturePagesRead => 0;

    /// <summary>Design 27, 10.2: picture pages that "read every page" would still read.</summary>
    int PicturePagesLeft => 0;

    /// <summary>
    /// Design 27, R22–R29: each point against the page and the box, with a local model first (the one that answered when it
    /// is local), within <paramref name="limit"/>. Null: nothing could be looked up (no file, no local model and no cloud result).
    /// </summary>
    Task<ReaderEvidenceResult?> EvidenceAsync(int page, double x0, double y0, double x1, double y1, IReadOnlyList<string> points,
        string modelId, bool cloud, TimeSpan limit, CancellationToken ct = default) => Task.FromResult<ReaderEvidenceResult?>(null);

    /// <summary>Design 33, N1: the key points of one mind-map node with their source sentences (R13–R18); null: no file.</summary>
    Task<ReaderNodeResult?> NodePointsAsync(ReaderNodeRequest request, TimeSpan limit, CancellationToken ct = default) =>
        Task.FromResult<ReaderNodeResult?>(null);

    /// <summary>Design 27, R10: suggested short names for these pages (at most 10), from their text only; null when no model.</summary>
    Task<IReadOnlyList<(int Page, string Name)>?> SuggestPageNamesAsync(IReadOnlyList<int> pages, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<(int Page, string Name)>?>(null);

    /// <summary>Design 27, 10.2: reads the rest of the picture pages (at most 30 in all), telling how far it has got.</summary>
    Task ReadAllPicturesAsync(IProgress<(int Done, int Total)>? progress, CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>Answer a question about one selection on one page.</summary>
    Task<string> AskAsync(int page, double x0, double y0, double x1, double y1, string question,
        CancellationToken ct = default);

    /// <summary>
    /// Condense an explanation into one review key point. Null when nothing can (no model, a
    /// failed call): the reader then cuts a sentence from the explanation and marks it as such.
    /// </summary>
    Task<string?> KeyPointAsync(string question, string answer, CancellationToken ct = default) =>
        Task.FromResult<string?>(null);

    /// <summary>
    /// Design 14: run one quick action (by id) on the text under a selection. The service looks the action up
    /// itself (instruction, form, reading preferences): the reader hands over no prompt text.
    /// </summary>
    Task<ReaderActionResult> RunActionAsync(int page, double x0, double y0, double x1, double y1,
        string actionId, CancellationToken ct = default) =>
        Task.FromResult(new ReaderActionResult(ReaderActionStatus.Unsupported, string.Empty, string.Empty, string.Empty, 0, 0));

    /// <summary>
    /// Design 27, R81: the same, with the map's language chosen on its canvas ("zh", "en" or "both"; null: the stored
    /// choice). A service without it runs the action as before.
    /// </summary>
    Task<ReaderActionResult> RunActionAsync(int page, double x0, double y0, double x1, double y1,
        string actionId, string? mapLanguage, CancellationToken ct = default) =>
        RunActionAsync(page, x0, y0, x1, y1, actionId, ct);

    void Close();
}
