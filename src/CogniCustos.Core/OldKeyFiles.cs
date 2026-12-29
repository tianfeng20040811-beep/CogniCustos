using System.Text.Json;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

public sealed partial record AppSettings
{
    /// <summary>
    /// Design 45, 1-4 (R7): the data folders used before this one, newest last, noted when the data folder is changed. Copying
    /// leaves the old folder as it was, and this is how its old key files are found.
    /// </summary>
    public List<string>? OldDataFolders { get; init; }
}

/// <summary>
/// Design 45, 1-4 (R7): files an earlier version or a broken save left behind, with an API key or an app password that is not
/// encrypted: <c>settings.broken-*.json</c>, <c>secrets.broken-*.json</c> and an old folder's <c>secrets.json</c>. They are looked for
/// only in this program's data folder and in the old data folders it noted itself, never anywhere else on the disk; only the
/// name and the folder are given out, never what is inside; nothing is deleted here on its own.
/// </summary>
public static class OldKeyFiles
{
    /// <summary>A larger file is not one of these.</summary>
    private const long MaxBytes = 4 * 1024 * 1024;

    private const int MaxFolders = 20;

    /// <summary>The settings with <paramref name="folder"/> noted as an old data folder (the newest <c>20</c> are kept).</summary>
    public static AppSettings Noted(AppSettings settings, string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var list = (settings.OldDataFolders ?? []).Where(f => !Same(f, folder)).Append(folder).TakeLast(MaxFolders).ToList();
        return settings with { OldDataFolders = list };
    }

    /// <summary>
    /// Where to look: the settings' own folder, the data folder, the folders noted when the data folder was changed, and the
    /// folder a first start copied its data from (<see cref="DataHome.MarkerFileName"/>).
    /// </summary>
    public static IReadOnlyList<string> Folders(string configRoot, string dataRoot, AppSettings settings)
    {
        var folders = new List<string>();
        void Add(string? folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) return;
            try
            {
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
                if (!folders.Any(f => Same(f, full))) folders.Add(full);
            }
            catch (Exception)
            {
                // a folder name that is no longer one is not looked at
            }
        }

        Add(configRoot);
        Add(dataRoot);
        foreach (var folder in settings.OldDataFolders ?? []) Add(folder);
        // a data folder that was copied whole brought the marker along
        Add(CopiedFrom(configRoot));
        Add(CopiedFrom(dataRoot));
        return folders;
    }

    /// <summary>The files with a key or password in plain text, as full paths; a folder that is not there now is passed over.</summary>
    public static IReadOnlyList<string> Find(string configRoot, string dataRoot, AppSettings settings)
    {
        var live = Path.Combine(Path.GetFullPath(configRoot), "state", "secrets.json");
        var found = new List<string>();
        foreach (var folder in Folders(configRoot, dataRoot, settings))
        {
            // the files are in state\; the oldest versions kept them in the folder itself
            foreach (var place in new[] { Path.Combine(folder, "state"), folder })
            {
                try
                {
                    if (!Directory.Exists(place)) continue;
                    found.AddRange(Directory.EnumerateFiles(place, "*.json", SearchOption.TopDirectoryOnly)
                        .Where(file => KindOf(Path.GetFileName(file)) is { } kind
                                       // the one in use holds today's mail passwords; it is sealed when the program starts
                                       && !Same(file, live)
                                       && HasPlainSecret(file, kind))
                        .OrderBy(file => file, StringComparer.OrdinalIgnoreCase));
                }
                catch (Exception)
                {
                    // a folder that cannot be read now (a drive not plugged in) is looked at next time
                }
            }
        }

        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The second press: deletes the files that were listed, and of those only the ones that are still what the list says (found
    /// again, so a path from anywhere else is never deleted). Returns how many went and which stayed.
    /// </summary>
    public static (int Deleted, IReadOnlyList<string> Left) Delete(string configRoot, string dataRoot, AppSettings settings,
        IReadOnlyCollection<string> listed)
    {
        var deleted = 0;
        var left = new List<string>();
        foreach (var file in Find(configRoot, dataRoot, settings).Where(f => listed.Contains(f, StringComparer.OrdinalIgnoreCase)))
        {
            try
            {
                File.Delete(file);
                deleted++;
            }
            catch (Exception)
            {
                left.Add(file);
            }
        }

        return (deleted, left);
    }

    private enum Kind
    {
        Settings,
        Secrets,
    }

    private static Kind? KindOf(string name) =>
        name.Equals("secrets.json", StringComparison.OrdinalIgnoreCase) ? Kind.Secrets
        : !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? null
        : name.StartsWith("secrets.broken-", StringComparison.OrdinalIgnoreCase) ? Kind.Secrets
        : name.StartsWith("settings.broken-", StringComparison.OrdinalIgnoreCase) ? Kind.Settings
        : null;

    private static bool HasPlainSecret(string file, Kind kind)
    {
        try
        {
            if (new FileInfo(file).Length > MaxBytes) return false;
            var text = SettingsStore.ReadWhenFree(file);
            try
            {
                using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                return kind == Kind.Secrets
                    ? doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.EnumerateObject().Any(p => Plain(p.Value))
                    : HasPlainKey(doc.RootElement);
            }
            catch (JsonException)
            {
                // a broken file is what most of these are: its fields are read as text
                return PlainInText(text, kind);
            }
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The three old fields' key, and every account's (design 45, 1-4, R1).</summary>
    private static bool HasPlainKey(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return false;
        foreach (var p in root.EnumerateObject())
        {
            if (p.Name.Equals(nameof(AppSettings.CloudApiKey), StringComparison.OrdinalIgnoreCase) && Plain(p.Value)) return true;
            if (!p.Name.Equals(nameof(AppSettings.CloudAccounts), StringComparison.OrdinalIgnoreCase) || p.Value.ValueKind != JsonValueKind.Array) continue;
            if (p.Value.EnumerateArray().Any(a => a.ValueKind == JsonValueKind.Object
                    && a.EnumerateObject().Any(f => f.Name.Equals(nameof(CloudAccount.ApiKey), StringComparison.OrdinalIgnoreCase) && Plain(f.Value))))
                return true;
        }

        return false;
    }

    private static bool Plain(JsonElement value) => value.ValueKind == JsonValueKind.String && Plain(value.GetString());

    private static bool Plain(string? value) => !string.IsNullOrWhiteSpace(value) && !SecretBox.IsSealed(value);

    // a name, a colon and a text; the text may have no closing quote where the file breaks off
    private static readonly Regex Field = new("\"(?<name>(?:[^\"\\\\\\r\\n]|\\\\.)*)\"\\s*:\\s*\"(?<value>(?:[^\"\\\\\\r\\n]|\\\\.)*)",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static bool PlainInText(string text, Kind kind) => Field.Matches(text).Any(m =>
        (kind == Kind.Secrets
         || m.Groups["name"].Value.Equals(nameof(AppSettings.CloudApiKey), StringComparison.OrdinalIgnoreCase)
         || m.Groups["name"].Value.Equals(nameof(CloudAccount.ApiKey), StringComparison.OrdinalIgnoreCase))
        && Plain(m.Groups["value"].Value));

    /// <summary>The folder named in <c>migrated-from.txt</c>; null when there is none.</summary>
    private static string? CopiedFrom(string root)
    {
        try
        {
            var marker = Path.Combine(root, DataHome.MarkerFileName);
            if (!File.Exists(marker)) return null;
            var line = File.ReadLines(marker).FirstOrDefault(l => l.StartsWith("from: ", StringComparison.Ordinal));
            return line is null ? null : line[6..].Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool Same(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);
}
