using CogniCustos.Contracts;
using CogniCustos.Documents;

namespace CogniCustos.Core;

/// <summary>A progress that reports at once on the caller's thread (Progress&lt;T&gt; posts later, possibly after the work).</summary>
public sealed class DirectProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}

/// <summary>What came of reading a document's text-less pages as pictures.</summary>
/// <param name="Pages">The page texts, with the pages read from pictures filled in (marked with <see cref="ImagePageText.Mark"/>).</param>
/// <param name="ImagePages">The 1-based pages whose text came from a picture.</param>
/// <param name="Skipped">Text-less pages over the limit, not read.</param>
/// <param name="VisionMissing">There were text-less pages, but no local vision model to read them.</param>
public sealed record ImagePagesResult(IReadOnlyList<string> Pages, IReadOnlyList<int> ImagePages, int Skipped, bool VisionMissing);

/// <summary>
/// Picture-only PDF pages (scans, screenshots saved as PDF): each text-less page is drawn and read by the local vision
/// model (design 07's reading, used for design 06's import and the close reader). Main session decision 12-07.
/// </summary>
public static class ImagePageText
{
    /// <summary>At most this many pages are read from pictures in one go.</summary>
    public const int MaxPages = 30;

    /// <summary>Design 27, 10.2 (12-10 ruling): the close reader reads only this many pages when a file opens.</summary>
    public const int OpeningPages = 8;

    /// <summary>The mark a page read from a picture carries at its start, in the stored text and in quotes from it.</summary>
    /// Design 25 (4.1): 识图 is the word for reading pictures; text stored before 12-11 carries <see cref="OldMark"/>.
    public const string Mark = "[识图]";

    /// <summary>The mark stored before design 25; still read as a mark so earlier imports keep working.</summary>
    public const string OldMark = "[认图]";

    /// <summary>True when the text came from a picture.</summary>
    public static bool IsMarked(string? text) => MarkOf(text) is not null;

    /// <summary>The text without its mark (for titles and the summary, where the mark would be read as content).</summary>
    public static string Unmarked(string? text) =>
        MarkOf(text) is { } mark ? text!.TrimStart()[mark.Length..].TrimStart() : text ?? string.Empty;

    /// <summary>12-24: how the mark reads outside the Chinese interface. Only for showing: never stored, never recognised.</summary>
    public const string EnglishMark = "[read from a picture]";

    /// <summary>
    /// 12-24: a stored passage as the student reads it. The stored mark is Chinese whatever the interface is, so it is reworded
    /// here at the start of the text; the Chinese interface shows the text as it is stored.
    /// </summary>
    public static string Shown(string? text) =>
        MarkOf(text) is { } mark && ShownMark(mark) is var shown && shown != mark ? shown + text!.TrimStart()[mark.Length..] : text ?? string.Empty;

    /// <summary>The same for a line or an answer that quotes a passage: the mark can stand anywhere in it.</summary>
    public static string ShownWithin(string? text) =>
        (text ?? string.Empty).Replace(Mark, ShownMark(Mark), StringComparison.Ordinal).Replace(OldMark, ShownMark(OldMark), StringComparison.Ordinal);

    private static string ShownMark(string mark) => PromptLanguage.L(mark, EnglishMark);

    private static string? MarkOf(string? text)
    {
        var start = text?.TrimStart();
        if (start is null) return null;
        if (start.StartsWith(Mark, StringComparison.Ordinal)) return Mark;
        return start.StartsWith(OldMark, StringComparison.Ordinal) ? OldMark : null;
    }

    /// <summary>"1–3, 5": page numbers with runs joined.</summary>
    public static string Ranges(IReadOnlyList<int> pages)
    {
        var parts = new List<string>();
        var sorted = pages.Distinct().Order().ToList();
        for (var i = 0; i < sorted.Count;)
        {
            var j = i;
            while (j + 1 < sorted.Count && sorted[j + 1] == sorted[j] + 1) j++;
            parts.Add(j == i ? sorted[i].ToString() : j == i + 1 ? $"{sorted[i]}, {sorted[j]}" : $"{sorted[i]}–{sorted[j]}");
            i = j + 1;
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    /// Fills the text-less pages of <paramref name="path"/> from pictures. <paramref name="read"/> is the runtime's
    /// <c>ReadImageAsync</c>; an <see cref="ImageReadOutcome.Unavailable"/> answer stops and reports the vision model missing.
    /// Design 27, R52: <paramref name="alreadyRead"/> pages were read before (they come in filled) and count against
    /// <see cref="MaxPages"/>; <paramref name="pageRead"/> hears of each page as it is read, so a cancel keeps them.
    /// </summary>
    public static async Task<ImagePagesResult> FillAsync(string path, string cacheDirectory, IReadOnlyList<string> pages,
        Func<byte[], CancellationToken, Task<ImageReading>> read, IProgress<(int Done, int Total)>? progress = null,
        CancellationToken ct = default, int alreadyRead = 0, Action<int, string>? pageRead = null, int limit = MaxPages)
    {
        var empty = Enumerable.Range(1, pages.Count).Where(p => string.IsNullOrWhiteSpace(pages[p - 1])).ToList();
        if (empty.Count == 0) return new ImagePagesResult(pages, [], 0, false);

        var chosen = empty.Take(Math.Max(0, Math.Min(limit, MaxPages) - Math.Max(0, alreadyRead))).ToList();
        var skipped = empty.Count - chosen.Count;
        var filled = pages.ToList();
        var done = new List<int>();
        var opened = DocumentOpener.TryOpen(path, cacheDirectory, out _);
        if (opened is null) return new ImagePagesResult(pages, [], 0, false);
        using var book = opened.Book;
        for (var i = 0; i < chosen.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var page = chosen[i];
            progress?.Report((i, chosen.Count));
            if (page > book.PageCount) break;
            var png = book.Render(page).ToPng();
            var reading = await read(png, ct).ConfigureAwait(false);
            if (reading.Outcome == ImageReadOutcome.Unavailable)
                return new ImagePagesResult(pages, [], 0, true);
            if (reading.Outcome == ImageReadOutcome.Cancelled) throw new OperationCanceledException(ct);
            if (reading.Outcome == ImageReadOutcome.Read && !string.IsNullOrWhiteSpace(reading.Text))
            {
                filled[page - 1] = Mark + " " + reading.Text.Trim();
                done.Add(page);
                pageRead?.Invoke(page, filled[page - 1]);
            }
        }

        progress?.Report((chosen.Count, chosen.Count));
        return new ImagePagesResult(filled, done, skipped, false);
    }

    /// <summary>The picture inside a box of a page (fractions of the page), for a box without a text layer.</summary>
    public static byte[] BoxPicture(DocumentBook book, int page, double x0, double y0, double x1, double y1) =>
        book.Render(page).Crop(x0, y0, x1, y1).ToPng();
}
