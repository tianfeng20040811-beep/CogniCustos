using System.Text.Json;
using System.Text.Json.Serialization;

namespace CogniCustos.Core;

/// <summary>
/// Design 27, 10.8 (P2): what the vision model read from a file's picture pages, kept on this computer only, at
/// <c>&lt;Root&gt;\state\reader-ocr\{SHA-256 of the file}.json</c>: per page the text, the model and the time. Opening the
/// same file again uses it instead of reading the pictures again. Nothing here leaves the computer; the text goes only
/// into the prompts the reader already builds. A file that cannot be read counts as empty; writes go through a temporary
/// file.
/// </summary>
public static class ReaderOcrStore
{
    public sealed record Page(string Text, string Model, DateTimeOffset Read);

    private sealed record FileData(int Version, Dictionary<string, Page> Pages);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly object Gate = new();

    public static string Folder(string root) => Path.Combine(root, "state", "reader-ocr");

    public static string PathOf(string root, string sha256) => Path.Combine(Folder(root), sha256.ToLowerInvariant() + ".json");

    /// <summary>The key of a file: the SHA-256 of the file the student chose (not a converted PDF).</summary>
    public static string KeyOf(string path) => BuiltInModelInstaller.Sha256Of(path);

    public static IReadOnlyDictionary<int, Page> Load(string root, string sha256)
    {
        lock (Gate)
        {
            return Read(PathOf(root, sha256));
        }
    }

    public static void Save(string root, string sha256, int page, string text, string model)
    {
        lock (Gate)
        {
            var path = PathOf(root, sha256);
            var pages = Read(path).ToDictionary(p => p.Key, p => p.Value);
            pages[page] = new Page(text, model, DateTimeOffset.Now);
            Write(path, pages);
        }
    }

    public static void Remove(string root, string sha256, int page)
    {
        lock (Gate)
        {
            var path = PathOf(root, sha256);
            var pages = Read(path).ToDictionary(p => p.Key, p => p.Value);
            if (!pages.Remove(page)) return;
            if (pages.Count == 0) File.Delete(path);
            else Write(path, pages);
        }
    }

    /// <summary>The whole file's cache, when the student forgets the file.</summary>
    public static void Delete(string root, string sha256)
    {
        lock (Gate)
        {
            var path = PathOf(root, sha256);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static Dictionary<int, Page> Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return [];
            var data = JsonSerializer.Deserialize<FileData>(File.ReadAllText(path), Json);
            return data?.Pages?
                       .Where(p => int.TryParse(p.Key, out var n) && n >= 1 && !string.IsNullOrWhiteSpace(p.Value?.Text))
                       .ToDictionary(p => int.Parse(p.Key), p => p.Value)
                   ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private static void Write(string path, Dictionary<int, Page> pages)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new FileData(1, pages.ToDictionary(p => p.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), p => p.Value)), Json));
        File.Move(temp, path, overwrite: true);
    }
}
