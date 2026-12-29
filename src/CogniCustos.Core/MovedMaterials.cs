using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CogniCustos.Core;

/// <summary>One file in <c>materials\</c>: where it was on the computer it came from, its name there now, and its SHA-256.</summary>
public sealed record MovedMaterial(
    [property: JsonPropertyName("from")] string From,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("sha256")] string Sha256);

/// <summary>
/// Design 49, 5-4 (R3, R7): <c>materials.json</c> in a data folder that came from another computer. The records keep the path a
/// material had there (questions, the last page and the review sheet are kept under it), and this says which file in
/// <c>materials\</c> it is now. <see cref="Resolve"/> is the one place a material's file is looked for: the knowledge base, close
/// reading, the review sheet and the study plan's materials all go through it.
/// </summary>
public static class MovedMaterials
{
    public const string FolderName = "materials";

    public const string FileName = "materials.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // file names in Chinese stay readable
    };

    private sealed record Content([property: JsonPropertyName("version")] int Version, [property: JsonPropertyName("files")] IReadOnlyList<MovedMaterial>? Files);

    /// <summary>The list of each folder as last read, with the file's time and size then: a page of materials asks for every one.</summary>
    private static readonly ConcurrentDictionary<string, (DateTime Time, long Size, IReadOnlyDictionary<string, string> ByPath)> Kept =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The file a recorded path stands for now, in a program whose data folder is <paramref name="root"/>: the path itself when the
    /// file is there; else what materials.json says (R7); else, for a portal download or a file from mail, the same file under this
    /// folder's portal-files or mail-files (design 06, R29; design 55, R30). Null when it is in none of them.
    /// </summary>
    public static string? Resolve(string? path, string root)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (File.Exists(path)) return path;
        return Listed(path, root) ?? InOwnFolders(path, root);
    }

    /// <summary>The same file under this folder's portal-files or mail-files; null for any other path, or when it is not there.</summary>
    internal static string? InOwnFolders(string path, string root)
    {
        var parts = path.Replace('/', '\\').Split('\\');
        var at = Array.FindIndex(parts, p => p.Equals("portal-files", StringComparison.OrdinalIgnoreCase));
        if (at >= 0 && Under(Path.Combine(root, "portal-files"), parts[(at + 1)..]) is { } portal && File.Exists(portal)) return portal;
        // R30: the part below the last mail-files, as CogniCustosRuntime.BelowMailFiles reads it
        var mail = Array.FindLastIndex(parts, p => p.Equals(MailFileStore.FolderName, StringComparison.OrdinalIgnoreCase));
        return mail >= 0 && Under(Path.Combine(root, MailFileStore.FolderName), parts[(mail + 1)..]) is { } moved && File.Exists(moved)
            ? moved
            : null;
    }

    /// <summary>The rest of a stored path under this home's folder; null when there is none, or it would step out of the folder.</summary>
    private static string? Under(string folder, string[] rest) =>
        rest.Length == 0 || rest.Any(p => p is "." or "..") ? null : Path.Combine([folder, .. rest]);

    /// <summary>The file materials.json names for a path, when it is there.</summary>
    private static string? Listed(string path, string root)
    {
        if (!ByPath(root).TryGetValue(Key(path), out var name)) return null;
        var file = Path.Combine(root, FolderName, name);
        return File.Exists(file) ? file : null;
    }

    private static IReadOnlyDictionary<string, string> ByPath(string root)
    {
        var file = Path.Combine(root, FileName);
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists) return new Dictionary<string, string>();
            if (Kept.TryGetValue(file, out var kept) && kept.Time == info.LastWriteTimeUtc && kept.Size == info.Length) return kept.ByPath;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var material in Load(root)) map[Key(material.From)] = material.Name;
            Kept[file] = (info.LastWriteTimeUtc, info.Length, map);
            return map;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Dictionary<string, string>();
        }
    }

    /// <summary>What the list says; empty when there is none or it cannot be read. A name that is not a plain file name is left out.</summary>
    public static IReadOnlyList<MovedMaterial> Load(string root)
    {
        try
        {
            var file = Path.Combine(root, FileName);
            if (!File.Exists(file)) return [];
            var content = JsonSerializer.Deserialize<Content>(File.ReadAllText(file), Json);
            return content?.Files?.Where(f => f is { From.Length: > 0, Name.Length: > 0 } && f.Name is not ("." or "..")
                                              && f.Name.IndexOfAny(['\\', '/', ':']) < 0).ToList() ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    public static void Save(string root, IReadOnlyList<MovedMaterial> files) =>
        File.WriteAllText(Path.Combine(root, FileName), JsonSerializer.Serialize(new Content(1, files), Json));

    private static string Key(string path) => path.Replace('/', '\\');
}
