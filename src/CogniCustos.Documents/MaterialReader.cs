using System.Text;

namespace CogniCustos.Documents;

/// <summary>Why a file could not be read as learning material.</summary>
public enum MaterialProblem
{
    None,
    NotFound,
    Unsupported,
    TooLarge,
    /// <summary>No text at all: usually a scanned PDF (no text layer).</summary>
    NoText,
    /// <summary>The file could not be opened or converted; <see cref="MaterialText.Detail"/> says why.</summary>
    Unreadable,
    /// <summary>Review 12-23, item 27: the file has an open password.</summary>
    Protected,
}

/// <summary>A file's text page by page, or the reason there is none.</summary>
public sealed record MaterialText(string Name, string Path, IReadOnlyList<string> Pages, MaterialProblem Problem, string Detail = "")
{
    public bool Ok => Problem == MaterialProblem.None;

    /// <summary>For each page, how many characters at each line's start are bold (<see cref="DocumentBook.Lines"/>); null for a text file.</summary>
    public IReadOnlyList<IReadOnlyList<int>>? Bold { get; init; }
}

/// <summary>
/// Reads learning material for the knowledge base (proposal UC04): PDF directly, Word and
/// PowerPoint through the same conversion the reader uses, and plain text or Markdown.
/// </summary>
public static class MaterialReader
{
    public static readonly string[] Extensions = [".pdf", ".ppt", ".pptx", ".doc", ".docx", ".txt", ".md"];

    private const long MaxTextBytes = 8 * 1024 * 1024;

    static MaterialReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static MaterialText Read(string path, string cacheDirectory,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var name = System.IO.Path.GetFileName(path);
        MaterialText Fail(MaterialProblem problem, string detail = "") => new(name, path, [], problem, detail);

        if (!File.Exists(path)) return Fail(MaterialProblem.NotFound);
        var extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
        if (!Extensions.Contains(extension)) return Fail(MaterialProblem.Unsupported, extension);

        try
        {
            if (extension is ".txt" or ".md")
            {
                if (new FileInfo(path).Length > MaxTextBytes) return Fail(MaterialProblem.TooLarge);
                // a form feed is the only page break a text file has
                var pages = Decode(File.ReadAllBytes(path)).Split('\f');
                return pages.All(string.IsNullOrWhiteSpace)
                    ? Fail(MaterialProblem.NoText)
                    : new MaterialText(name, path, pages, MaterialProblem.None);
            }

            var opened = DocumentOpener.TryOpen(path, cacheDirectory, out var message);
            if (opened is null)
                return Fail(message == OfficePdfConverter.ProtectedText ? MaterialProblem.Protected : MaterialProblem.Unreadable, message);
            using var book = opened.Book;
            var read = new List<string>(book.PageCount);
            var bold = new List<IReadOnlyList<int>>(book.PageCount);
            for (var page = 1; page <= book.PageCount; page++)
            {
                ct.ThrowIfCancellationRequested();
                var lines = book.Lines(page);
                read.Add(string.Join('\n', lines.Select(l => l.Text)));
                bold.Add(lines.Select(l => l.Bold).ToList());
                progress?.Report((page, book.PageCount));
            }

            // 12-07: a document without any text keeps its (empty) pages, so its pictures can still be read page by page
            return read.All(string.IsNullOrWhiteSpace)
                ? new MaterialText(name, path, read, MaterialProblem.NoText)
                : new MaterialText(name, path, read, MaterialProblem.None) { Bold = bold };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Fail(MaterialProblem.Unreadable, ex.Message);
        }
    }

    /// <summary>UTF-8 or UTF-16 by their marks, else UTF-8 if it is valid, else GB18030 (Chinese Windows notepads).</summary>
    private static string Decode(byte[] bytes)
    {
        if (bytes is [0xEF, 0xBB, 0xBF, ..]) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding("GB18030").GetString(bytes);
        }
    }
}
