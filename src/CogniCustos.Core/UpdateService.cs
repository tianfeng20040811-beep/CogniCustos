using System.IO.Compression;
using System.Text.Json;

namespace CogniCustos.Core;

/// <summary>What one update check found, and where the new build ended up (if it was downloaded).</summary>
public sealed record UpdateCheckResult(
    bool HasUpdate,
    string Current,
    string Latest,
    string? Folder,
    string Message);

/// <summary>
/// Checks the project's GitHub releases for a newer build, downloads it and unpacks it next to the
/// data — and stops there. Replacing a running exe on Windows is a separate, riskier step, so this
/// only prepares the new folder and says where it is; the person (or a future launcher) switches.
/// </summary>
public static class UpdateService
{
    /// <summary>The repository the update check reads; an environment variable lets a fork point it elsewhere.</summary>
    public static string Owner => Environment.GetEnvironmentVariable("COGNICUSTOS_UPDATE_OWNER") ?? "wth373737";

    public static string Repo => Environment.GetEnvironmentVariable("COGNICUSTOS_UPDATE_REPO") ?? "CogniCustos";

    /// <summary>The running build's version, as "major.minor.build".</summary>
    public static string CurrentVersion()
    {
        var version = typeof(UpdateService).Assembly.GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
    }

    /// <summary>"ver1.0.9_261201" → (1, 0, 9). Unparseable tags sort as zero.</summary>
    public static (int Major, int Minor, int Build) ParseTag(string tag)
    {
        var text = (tag ?? string.Empty).Trim();
        if (text.StartsWith("ver", StringComparison.OrdinalIgnoreCase)) text = text[3..];

        var stop = text.IndexOf('_');
        if (stop >= 0) text = text[..stop];

        var parts = text.Split('.');
        int Read(int index) => index < parts.Length && int.TryParse(parts[index], out var value) ? value : 0;
        return (Read(0), Read(1), Read(2));
    }

    public static int Compare((int Major, int Minor, int Build) left, (int Major, int Minor, int Build) right)
    {
        if (left.Major != right.Major) return left.Major.CompareTo(right.Major);
        if (left.Minor != right.Minor) return left.Minor.CompareTo(right.Minor);
        return left.Build.CompareTo(right.Build);
    }

    /// <summary>
    /// Makes an unpacked release one shape: a single "CogniCustos" folder. Current packages already
    /// carry it; older ones have the files at the root and are moved under it. Returns that folder.
    /// </summary>
    public static string NormalizePackage(string folder)
    {
        var program = Path.Combine(folder, "CogniCustos");
        if (Directory.Exists(program)) return program;

        Directory.CreateDirectory(program);
        foreach (var entry in Directory.GetFileSystemEntries(folder))
        {
            var name = Path.GetFileName(entry);
            if (name is "package.zip" or "ready.json" or "CogniCustos") continue;

            var destination = Path.Combine(program, name);
            if (Directory.Exists(entry)) Directory.Move(entry, destination);
            else File.Move(entry, destination);
        }

        return program;
    }

    /// <summary>
    /// Asks GitHub for the latest release and, when it is newer, downloads its zip into
    /// <paramref name="updatesRoot"/>&lt;tag&gt;\ and unpacks it into <c>app\</c>.
    /// </summary>
    public static async Task<UpdateCheckResult> CheckAndDownloadAsync(string updatesRoot,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var current = CurrentVersion();

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("CogniCustos-Update");

            var json = await http
                .GetStringAsync($"https://api.github.com/repos/{Owner}/{Repo}/releases/latest", ct)
                .ConfigureAwait(false);

            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            if (tag.Length == 0)
                return new UpdateCheckResult(false, current, current, null,
                    PromptLanguage.L("最新发布没有版本号，无法比较。", "The latest release has no tag to compare."));

            var latest = string.Join('.', new[]
            {
                ParseTag(tag).Major.ToString(),
                ParseTag(tag).Minor.ToString(),
                ParseTag(tag).Build.ToString()
            });
            var comparison = Compare(ParseTag(tag), ParseTag("ver" + current));
            if (comparison <= 0)
                return new UpdateCheckResult(false, current, latest, null,
                    PromptLanguage.L($"已经是最新版本（{current}）。", $"Already up to date ({current})."));

            string? url = null;
            if (doc.RootElement.TryGetProperty("assets", out var assets))
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                    url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    if (url is not null) break;
                }
            }

            if (string.IsNullOrWhiteSpace(url))
                return new UpdateCheckResult(true, current, latest, null,
                    PromptLanguage.L($"发现新版本 {latest}，但这个发布没有 zip 包。",
                        $"A newer release ({latest}) exists but it has no zip asset."));

            // the tag becomes a folder name: refuse anything that is not one plain name
            if (tag is "." or ".." || tag.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return new UpdateCheckResult(false, current, latest, null,
                    PromptLanguage.L("最新发布的版本号不能用作文件夹名，没有下载。",
                        "The latest release tag cannot be used as a folder name; nothing was downloaded."));

            var folder = Path.Combine(Path.GetFullPath(updatesRoot), tag);
            var zipPath = Path.Combine(folder, "package.zip");
            Directory.CreateDirectory(folder);

            await using (var source = await http.GetStreamAsync(url, ct).ConfigureAwait(false))
            await using (var target = File.Create(zipPath))
            {
                var buffer = new byte[1024 * 256];
                long written = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    written += read;
                    // the asset size is not in the JSON we parse, so nothing better than "moving"
                    progress?.Report(0);
                }
            }

            // the package carries its own "CogniCustos/" top level, so unpacking it anywhere gives
            // one complete program folder; the tag folder above it is the version, not a wrapper
            // start from an empty tag folder (only the zip just downloaded): a half-finished earlier
            // unpack or an old "app" folder would make the extract fail or end up inside the program
            foreach (var entry in Directory.GetFileSystemEntries(folder))
            {
                if (string.Equals(Path.GetFileName(entry), "package.zip", StringComparison.OrdinalIgnoreCase)) continue;
                if (Directory.Exists(entry)) Directory.Delete(entry, recursive: true);
                else File.Delete(entry);
            }
            var program = Path.Combine(folder, "CogniCustos");

            ZipFile.ExtractToDirectory(zipPath, folder);

            // an older package has files at the root instead; move them under the same name so the
            // result is one shape either way
            program = NormalizePackage(folder);

            await File.WriteAllTextAsync(Path.Combine(folder, "ready.json"),
                $$"""{"tag":"{{tag}}","app":"CogniCustos","downloaded":"{{DateTimeOffset.Now:O}}"}""", ct)
                .ConfigureAwait(false);

            return new UpdateCheckResult(true, current, latest, program,
                PromptLanguage.L($"已下载 {latest}，程序在 {program}；替换是下一步。",
                    $"Downloaded {latest} into {program}; replacing the program is the next step."));
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, current, current, null,
                PromptLanguage.L($"检查更新失败：{ex.Message}", $"Update check failed: {ex.Message}"));
        }
    }
}
