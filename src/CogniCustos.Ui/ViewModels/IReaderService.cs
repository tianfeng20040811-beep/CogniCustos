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
/// <summary>
/// Review 12-23, item 22: a typed question got no answer. <see cref="Status"/> is one of <see cref="ReaderActionStatus"/>; the message is
/// empty when that status has its own sentence.
/// </summary>
public sealed class ReaderAskFailedException(string status, string message) : Exception(message)
{
    public string Status { get; } = status;
}

public interface IReaderService
{
    /// <summary>Open a file. Null on success, else the reason it could not be opened.</summary>
    string? Open(string path);

    /// <summary>12-24: "Word" or "PowerPoint" when it has to turn this file into a PDF before <see cref="Open"/>; null when nothing is to be done first.</summary>
    string? ConvertsWith(string path) => null;

    /// <summary>Makes that PDF. Takes seconds, so it is called off the UI thread; null when it is there, else the reason.</summary>
    string? Convert(string path) => null;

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

    /// <summary>
    /// Design 43, R13: for each short node of a map, the page's own words for it; empty when they are not on the page, null when
    /// it cannot be looked for (no text on the page, or a term of another language that is not in the glossary). No model.
    /// </summary>
    IReadOnlyList<string?> TermsOnPage(int page, IReadOnlyList<string> nodes) => nodes.Select(_ => (string?)null).ToList();

    /// <summary>Design 27, R26: where a source sentence stands on its page, one area a line; empty when its place is not known.</summary>
    IReadOnlyList<PageArea> PlaceOf(int page, string quote) => [];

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
    /// Design 23, R17–R21 (S10): the same, with the answer's language checked. A service without the check gives the plain answer.
    /// </summary>
    async Task<ReaderAnswer> AskCheckedAsync(int page, double x0, double y0, double x1, double y1, string question,
        CancellationToken ct = default) => new(await AskAsync(page, x0, y0, x1, y1, question, ct).ConfigureAwait(false));

    /// <summary>
    /// Condense an explanation into one review key point. Null when nothing can (no model, a
    /// failed call): the reader then cuts a sentence from the explanation and marks it as such.
    /// </summary>
    Task<string?> KeyPointAsync(string question, string answer, CancellationToken ct = default) =>
        Task.FromResult<string?>(null);

    /// <summary>Design 50, C12: the model that answers now marks highlights; false hides the 「标重点」 switch (the 1.5B never marks any).</summary>
    bool MarksHighlights => true;

    /// <summary>
    /// Design 50, C12: the same answer with its 1 to 3 most important sentences marked, by one more question to the local model
    /// that wrote it. Null: nothing to mark (a small or cloud model, a short answer, the time ran out).
    /// </summary>
    Task<string?> MarkHighlightsAsync(string answer, string modelId, CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <summary>
    /// Design 47, 3-2 R3: what this page itself says about being examined, for the lines under an explanation. Without
    /// <paramref name="askModel"/>, or with no model that may judge, only what the page says in as many words. Null: no such look-up.
    /// </summary>
    Task<ReaderExamHints?> PageHintsAsync(int page, bool askModel, CancellationToken ct = default) => Task.FromResult<ReaderExamHints?>(null);

    /// <summary>Design 47, 3-2 R5: how many questions these sentences of the page give (0: 「考考我」 is not offered).</summary>
    int QuizCount(int page, IReadOnlyList<string> quotes) => 0;

    /// <summary>The questions, made of these sentences only. What is answered is kept with the page and is not a round. No round: why not.</summary>
    Task<(IPracticeRound? Round, string? Failure)> QuizAsync(int page, IReadOnlyList<string> quotes, CancellationToken ct = default) =>
        Task.FromResult<(IPracticeRound?, string?)>((null, null));

    /// <summary>Design 47, 3-2 R4: the same over the whole file (pages with text, 60 at most), telling the page it is at.</summary>
    Task<ReaderExamHints?> FileHintsAsync(IProgress<int>? progress, CancellationToken ct = default) => Task.FromResult<ReaderExamHints?>(null);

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

    // ---- design 46, 2-4 R7, R8: what the student's textbooks say ----

    /// <summary>The textbooks' own meanings of a boxed word or short phrase, no model; empty when no book has it.</summary>
    IReadOnlyList<ReaderBookTerm> BookTerms(string selection) => [];

    /// <summary>One of them put into the interface's language, on a click; kept, so the next time it is there at once. Null: it could not be done.</summary>
    Task<ReaderBookTerm?> SayTermAsync(ReaderBookTerm term, CancellationToken ct = default) => Task.FromResult<ReaderBookTerm?>(null);

    void Close();
}

/// <summary>Where a textbook's meaning comes from.</summary>
public enum ReaderTermSource { Glossary, Sentence, Index }

/// <summary>Design 46, 2-4: one entry of 「本书的意思」. <paramref name="Meaning"/>: the book's own words; for an index the page numbers it prints.</summary>
/// <param name="Page">The page of the file, from 1; 0 when the file has no pages.</param>
/// <param name="CanSay">The meaning is not in the interface's language, so a translation may be asked for.</param>
public sealed record ReaderBookTerm(long Id, string DocumentId, string Book, string Word, string Meaning, int Page, ReaderTermSource Source,
    string SaidWord = "", string SaidMeaning = "", bool CanSay = false);
