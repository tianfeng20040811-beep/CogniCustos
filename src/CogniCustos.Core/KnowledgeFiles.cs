using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// The file behind a stored material (design 06, R29). Moved here from the window's data source (design 31, step 12) so
/// the program's own sentences can count the same materials the plan page shows.
/// </summary>
public static class KnowledgeFiles
{
    /// <summary>
    /// The stored path when the file is there; else, for a portal download, the same file under this home's portal-files
    /// (the data folder was moved); null when neither is there.
    /// </summary>
    public static string? Find(KnowledgeDocument document, string root)
    {
        if (document.Path is not { Length: > 0 } path) return null;
        if (File.Exists(path)) return path;
        var parts = path.Replace('/', '\\').Split('\\');
        var at = Array.FindIndex(parts, p => p.Equals("portal-files", StringComparison.OrdinalIgnoreCase));
        if (at < 0) return null;
        var moved = Path.Combine([Path.Combine(root, "portal-files"), .. parts[(at + 1)..]]);
        return File.Exists(moved) ? moved : null;
    }
}
