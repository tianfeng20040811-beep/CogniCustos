using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CogniCustos.Core;

/// <summary>Design 27, 5.2: one file's page names (page → name) and flagged pages.</summary>
public sealed record ReaderFileMarks(IReadOnlyDictionary<int, string> Names, IReadOnlyList<int> Flags)
{
    public static ReaderFileMarks Empty { get; } = new(new Dictionary<int, string>(), []);

    public bool IsEmpty => Names.Count == 0 && Flags.Count == 0;
}

/// <summary>
/// Design 27, R7 and 5.2: the close reader's page names and flags, in <c>&lt;Root&gt;\state\reader-marks.json</c>, keyed by
/// the SHA-256 of the file the student picked, so a moved or renamed file keeps them. Never throws on reading: an
/// unreadable file is set aside as <c>reader-marks.bad.json</c> and the store starts empty.
/// </summary>
public sealed class ReaderMarksStore
{
    /// <summary>At most this many files are remembered; past it the one touched longest ago goes.</summary>
    public const int MaxFiles = 300;

    private readonly Func<DateOnly> _today;
    private readonly object _gate = new();

    public ReaderMarksStore(string root, Func<DateOnly>? today = null)
    {
        FilePath = Path.Combine(root, "state", "reader-marks.json");
        _today = today ?? (() => DateOnly.FromDateTime(DateTime.Now));
    }

    public string FilePath { get; }

    private string BadPath => Path.Combine(Path.GetDirectoryName(FilePath)!, "reader-marks.bad.json");

    /// <summary>The lower-case SHA-256 of the file's bytes (64 hex digits). Slow for big files: call it off the UI thread.</summary>
    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>The marks of one file; pages outside 1..<paramref name="pageCount"/> are left out.</summary>
    public ReaderFileMarks Get(string hash, int pageCount)
    {
        lock (_gate)
        {
            var files = Load();
            if (files[hash] is not JsonObject entry) return ReaderFileMarks.Empty;
            var names = new Dictionary<int, string>();
            if (entry["names"] is JsonObject named)
                foreach (var (key, value) in named)
                    if (int.TryParse(key, out var page) && page >= 1 && page <= pageCount
                        && value is JsonValue v && v.TryGetValue<string>(out var name) && !string.IsNullOrWhiteSpace(name))
                        names[page] = name.Trim();
            var flags = new SortedSet<int>();
            if (entry["flags"] is JsonArray flagged)
                foreach (var item in flagged)
                    if (item is JsonValue v && v.TryGetValue<int>(out var page) && page >= 1 && page <= pageCount)
                        flags.Add(page);
            return new ReaderFileMarks(names, flags.ToList());
        }
    }

    /// <summary>
    /// Keeps one file's marks (an empty set removes its entry). Writes a temporary file and then replaces; an
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> means nothing changed on disk.
    /// </summary>
    public void Save(string hash, ReaderFileMarks marks)
    {
        lock (_gate)
        {
            var files = Load(forSave: true);
            if (marks.IsEmpty)
            {
                files.Remove(hash);
            }
            else
            {
                var names = new JsonObject();
                foreach (var (page, name) in marks.Names.Where(n => n.Key >= 1 && !string.IsNullOrWhiteSpace(n.Value)).OrderBy(n => n.Key))
                    names[page.ToString(System.Globalization.CultureInfo.InvariantCulture)] = name.Trim();
                var flags = new JsonArray();
                foreach (var page in marks.Flags.Where(p => p >= 1).Distinct().Order()) flags.Add(page);
                files[hash] = new JsonObject
                {
                    ["names"] = names,
                    ["flags"] = flags,
                    ["touched"] = _today().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                };
            }

            // past the limit, the files touched longest ago go (the one saved now is never among them)
            while (files.Count > MaxFiles)
            {
                var oldest = files.Where(f => f.Key != hash)
                    .OrderBy(f => (f.Value as JsonObject)?["touched"]?.GetValue<string>() ?? string.Empty, StringComparer.Ordinal)
                    .First().Key;
                files.Remove(oldest);
            }

            var root = new JsonObject { ["version"] = 1, ["files"] = files.DeepClone() };
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            File.Move(temp, FilePath, overwrite: true);
        }
    }

    /// <summary>The "files" object; an unreadable file is renamed to reader-marks.bad.json and an empty one used.</summary>
    private JsonObject Load(bool forSave = false)
    {
        if (!File.Exists(FilePath)) return new JsonObject();
        try
        {
            var node = JsonNode.Parse(File.ReadAllText(FilePath));
            if (node is JsonObject { } obj && obj["files"] is JsonObject files) return (JsonObject)files.DeepClone();
            throw new JsonException("no files object");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            try { File.Move(FilePath, BadPath, overwrite: true); }
            catch (Exception moveFailed) when (moveFailed is IOException or UnauthorizedAccessException) { }
            return new JsonObject();
        }
        catch (Exception ex) when (!forSave && (ex is IOException or UnauthorizedAccessException))
        {
            // only held for a moment. Before a save this is thrown on (12-23): an empty list written back would take the marks of every other file
            return new JsonObject();
        }
    }
}
