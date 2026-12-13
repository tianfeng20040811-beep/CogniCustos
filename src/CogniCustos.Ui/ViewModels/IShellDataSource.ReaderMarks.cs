namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 27, R7: one file's page names and flags. <paramref name="FileKey"/> says which file (the source's own key,
/// the SHA-256 of the file's bytes in the real one); the reader hands it back unchanged when it saves.
/// </summary>
public sealed record ReaderPageMarks(string FileKey, IReadOnlyDictionary<int, string> Names, IReadOnlyList<int> Flags)
{
    public static ReaderPageMarks EmptyFor(string key) => new(key, new Dictionary<int, string>(), []);
}

/// <summary>Design 27, 5.4: the close reader's page names and flags. Every member has a default.</summary>
public partial interface IShellDataSource
{
    /// <summary>
    /// The marks kept for the file at <paramref name="path"/> (the file the student picked), pages outside
    /// 1..<paramref name="pageCount"/> left out. Slow (reads the whole file): call it off the UI thread. Null when the
    /// file cannot be read for its key; the reader then shows A15 and keeps nothing this time.
    /// </summary>
    ReaderPageMarks? ReaderMarks(string path, int pageCount) => ReaderPageMarks.EmptyFor("sandbox:" + path);

    /// <summary>Keeps the marks. Null on success, otherwise why not (shown with A15).</summary>
    string? SaveReaderMarks(ReaderPageMarks marks) => null;
}
