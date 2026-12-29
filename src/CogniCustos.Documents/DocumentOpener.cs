namespace CogniCustos.Documents;

/// <summary>An opened document plus the file it was normalised from.</summary>
public sealed record OpenedDocument(DocumentBook Book, string OriginalPath, string? ConvertedFrom)
{
    public string Title => Book.Title;
    public int PageCount => Book.PageCount;
}

/// <summary>
/// The one entry point the app uses: hand it any supported file, get pages back.
///
/// PDF is native. ppt/pptx/doc/docx are converted to PDF once (cached beside the app's data)
/// because one rendering path for everything is worth more than four of them, and because
/// the text layer then comes from the same place regardless of the original format.
/// </summary>
public static class DocumentOpener
{
    public static readonly string[] SupportedExtensions = [".pdf", ".doc", ".docx", ".ppt", ".pptx"];

    public static bool IsSupported(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>
    /// Open a file. Returns the document, or null with a message explaining why not.
    /// <paramref name="cacheDirectory"/> is where converted PDFs live (the app's data dir).
    /// </summary>
    public static OpenedDocument? TryOpen(string path, string cacheDirectory, out string message,
        Action<string>? log = null)
    {
        message = string.Empty;
        if (!File.Exists(path))
        {
            message = (OfficePdfConverter.English ? "File not found: " : "文件不存在：") + path; // design 39, Z9 R2
            return null;
        }

        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".pdf")
        {
            try
            {
                return new OpenedDocument(DocumentBook.OpenPdf(path), path, null);
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return null;
            }
        }

        if (!OfficePdfConverter.IsOfficeDocument(path))
        {
            message = OfficePdfConverter.English
                ? $"{ext} files are not supported yet. Supported: PDF, Word, PowerPoint."
                : $"暂不支持 {ext} 文件（支持 PDF / Word / PowerPoint）。";
            return null;
        }

        if (!OperatingSystem.IsWindows())
        {
            message = OfficePdfConverter.English
                ? "Office files can only be converted automatically on Windows; please save as PDF and open that."
                : "只有 Windows 上才能自动转换 Office 文件；请另存为 PDF 再打开。";
            return null;
        }

        var pdfPath = ConvertedPath(path, cacheDirectory);

        if (!IsConverted(pdfPath))
        {
            if (OfficePdfConverter.TryConvert(path, pdfPath, OfficePdfConverter.Limit, log) is { } failure)
            {
                message = failure;
                return null;
            }
        }

        try
        {
            return new OpenedDocument(DocumentBook.OpenPdf(pdfPath), path, pdfPath);
        }
        catch (Exception ex)
        {
            log?.Invoke("the converted PDF cannot be opened: " + (ex.InnerException ?? ex).Message);
            // a damaged conversion used to be found again at every try; without it the next try converts again
            try { File.Delete(pdfPath); } catch (Exception) { /* held: the next try deletes it */ }
            message = OfficePdfConverter.English // 12-19; review 12-23, item 27
                ? "The PDF made from this file cannot be opened. Open the file once more and it is converted again. If that does not help:\n" + OfficePdfConverter.SaveAsEn
                : "由这份文件转成的 PDF 打不开。再打开一次，会重新转。还是不行的话：\n" + OfficePdfConverter.SaveAsZh;
            return null;
        }
    }

    /// <summary>
    /// 12-24: the program that must turn this file into a PDF before it opens ("Word", "PowerPoint"); null when it opens as it is
    /// (a PDF, or one converted before). That takes seconds, so the window does it first, away from its own thread
    /// (<see cref="Convert"/>), and then opens the result.
    /// </summary>
    public static string? ConvertsWith(string path, string cacheDirectory)
    {
        if (!OperatingSystem.IsWindows() || !OfficePdfConverter.IsOfficeDocument(path) || !File.Exists(path)) return null;
        return IsConverted(ConvertedPath(path, cacheDirectory)) ? null : OfficePdfConverter.ProgramFor(path);
    }

    /// <summary>Makes the PDF for <see cref="TryOpen"/>; null when it is there, else the reason.</summary>
    public static string? Convert(string path, string cacheDirectory, Action<string>? log = null) =>
        OperatingSystem.IsWindows()
            ? OfficePdfConverter.TryConvert(path, ConvertedPath(path, cacheDirectory), OfficePdfConverter.Limit, log)
            : null; // TryOpen says it

    private static string ConvertedPath(string path, string cacheDirectory) => Path.Combine(cacheDirectory, "reader",
        Path.GetFileNameWithoutExtension(path) + "-" + Fingerprint(path) + ".pdf");

    private static bool IsConverted(string pdfPath) => File.Exists(pdfPath) && new FileInfo(pdfPath).Length > 0;

    /// <summary>Reuse a conversion until the source file itself changes.</summary>
    private static string Fingerprint(string path)
    {
        var info = new FileInfo(path);
        var stamp = $"{info.Length}-{info.LastWriteTimeUtc.Ticks}";
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(stamp));
        return System.Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }
}
