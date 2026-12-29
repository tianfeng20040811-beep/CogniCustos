namespace CogniCustos.Core;

/// <summary>Design 55: the runtime's side of the files that came with mail: what a cloud model may read, and what clearing keeps.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>
    /// R23: a file from mail (under mail-files) is read only by the models on this computer, unless the student let a cloud model
    /// read it when adding it to the knowledge base (R22). Any other file: false.
    /// </summary>
    public bool KeptFromCloud(string path)
    {
        if (MailFiles is null || BelowMailFiles(path) is not { } below) return false;
        return KnowledgeStore?.Documents().Any(d => d.Cloud && d.Path is { } stored && string.Equals(BelowMailFiles(stored), below,
            StringComparison.OrdinalIgnoreCase)) != true;
    }

    /// <summary>R29: the files from mail added to the knowledge base, as paths below mail-files; clearing keeps them.</summary>
    public IReadOnlySet<string> MailFilesInKnowledge()
    {
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in KnowledgeStore?.Documents() ?? [])
            if (d.Path is { } stored && BelowMailFiles(stored) is { } below) kept.Add(below);
        return kept;
    }

    /// <summary>
    /// The path below the mail-files folder, with backslashes; also for a path saved before the data folder moved (found by its
    /// mail-files part, as a portal file is). Null for anything else.
    /// </summary>
    public string? BelowMailFiles(string path)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        var root = Path.GetFullPath(MailFiles.Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return full[root.Length..].Replace('/', '\\');
        var parts = full.Replace('/', '\\').Split('\\');
        var at = Array.FindLastIndex(parts, p => p.Equals(MailFileStore.FolderName, StringComparison.OrdinalIgnoreCase));
        return at >= 0 && at < parts.Length - 1 ? string.Join('\\', parts[(at + 1)..]) : null;
    }
}
