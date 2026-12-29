using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// The file behind a stored material (design 06, R29), moved here from the window's data source (design 31, step 12) so
/// the program's own sentences can count the same materials the plan page shows; and design 46, 2-3 R1, R2: whether a
/// material's file still holds what was imported. The file's size and SHA-256 are kept when it is read; a later look reads
/// the file again only when its time is later than the import or its size is different.
/// </summary>
public static class KnowledgeFiles
{
    /// <summary>
    /// The file behind a stored material, wherever it is now: its own path, the list that came with a data folder from another computer,
    /// or this home's portal-files and mail-files (design 55, R30). One rule for everything that opens a material: <see cref="MovedMaterials.Resolve"/>.
    /// </summary>
    public static string? Find(KnowledgeDocument document, string root) => MovedMaterials.Resolve(document.Path, root);

    /// <summary>The file's size and SHA-256 (lower-case hex, as <see cref="ReaderMarksStore.Hash"/> writes it); null when it cannot be read.</summary>
    public static (long Bytes, string Sha256)? Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.Length, ReaderMarksStore.Hash(path)) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// R2: whether <paramref name="file"/> now holds something else than what was imported as <paramref name="document"/>.
    /// A file whose time is not later than the import and whose size is the same is not read. A later time or another size
    /// reads it, and only another SHA-256 counts. An older row (no stamp) whose file is not later learns the stamp here (R1).
    /// An older row whose file was saved after the import counts as changed: there is nothing to compare with, and reading
    /// the text again could start Word or the vision model in the background. A file that cannot be read counts as unchanged.
    /// </summary>
    public static bool Changed(KnowledgeDocument document, string file, SqliteKnowledgeBase store)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(file);
            if (!info.Exists) return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }

        var later = info.LastWriteTimeUtc > document.ImportedAt.UtcDateTime.AddSeconds(2);
        if (document.Sha256 is { } imported)
        {
            if (!later && info.Length == document.Bytes) return false;
            return Stamp(file) is { } now && !string.Equals(now.Sha256, imported, StringComparison.Ordinal);
        }

        if (later) return true;
        if (Stamp(file) is { } first) store.SetFileStamp(document.Id, first.Bytes, first.Sha256);
        return false;
    }

    /// <summary>
    /// Design 46, 2-3 R6 (design 31 uses it too): the course a material belongs to. A portal file is kept in
    /// portal-files\&lt;course&gt;\, and that folder is its course even when the name carries no code; anything else takes
    /// the first course code in its name, else in its file's name. Null: no course code.
    /// </summary>
    public static string? CourseOf(string name, string? path)
    {
        if (path is { Length: > 0 })
        {
            var parts = path.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
            var at = Array.FindLastIndex(parts, p => p.Equals("portal-files", StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && at + 2 < parts.Length && !parts[at + 1].StartsWith('.'))
                return CourseCodes.First(parts[at + 1]) ?? parts[at + 1];
        }

        return CourseCodes.First(name) ?? CourseCodes.First(Path.GetFileName(path));
    }
}
