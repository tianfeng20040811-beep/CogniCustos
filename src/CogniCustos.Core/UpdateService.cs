using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace CogniCustos.Core;

/// <summary>How a check or a download ended; the settings page has one sentence for each.</summary>
public enum UpdateState
{
    /// <summary>Nothing newer is published.</summary>
    UpToDate,

    /// <summary>A newer version is published and can be downloaded.</summary>
    Newer,

    /// <summary>The newer version is on this computer already, unpacked and checked.</summary>
    Ready,

    /// <summary>A newer version is published, but without a package for Windows.</summary>
    NoPackage,

    /// <summary>The site could not be reached (no network, a blocked site, no answer in time).</summary>
    Offline,

    /// <summary>GitHub answers this address too often and asks to wait.</summary>
    TooMany,

    /// <summary>The site answered with something that is not a release.</summary>
    NoAnswer,

    /// <summary>The disk has no room for the package and what it unpacks to.</summary>
    NoSpace,

    /// <summary>What arrived is not the published file, or it does not open; it was deleted.</summary>
    Damaged,

    /// <summary>The updates folder cannot be written, or a file in it is in use.</summary>
    CannotWrite,

    Cancelled,
}

/// <summary>One published version: its tag and the package for Windows.</summary>
/// <param name="Bytes">The size GitHub states; 0 when it states none.</param>
/// <param name="Sha256">The checksum GitHub states, lower case; empty when it states none.</param>
public sealed record UpdatePackage(string Tag, string Version, string Url, long Bytes, string Sha256);

/// <summary>What a check or a download found.</summary>
/// <param name="Program">The new version's program file, when <see cref="UpdateState.Ready"/>.</param>
/// <param name="NeedMb">Room needed, for <see cref="UpdateState.NoSpace"/>.</param>
public sealed record UpdateResult(UpdateState State, string Current, UpdatePackage? Package = null,
    string? Program = null, long NeedMb = 0, long FreeMb = 0);

/// <summary>
/// Looks for a newer version on the project's GitHub releases page and, when the student asks for it, downloads and
/// unpacks it under the data folder. It never replaces the program that is running: the student closes it and opens the
/// new one, and the data stays where it is.
///
/// Looking and downloading are two steps: the package is between 130 MB and 1.2 GB, so nothing is downloaded before the
/// student has seen how large it is. A download is put together in <c>updates\.new</c> and moves to
/// <c>updates\&lt;tag&gt;</c> only when it is complete and checked, so a folder with a tag's name always holds a whole
/// program, and the program that is running from such a folder is never touched.
/// </summary>
public sealed class UpdateService
{
    /// <summary>The folder in the data folder the new versions go into.</summary>
    public const string FolderName = "updates";

    private const string StagingName = ".new";
    private const string ReadyName = "ready.json";
    private const string InUseName = "in-use";

    /// <summary>The program's file name in every package since 1.0.20.</summary>
    public const string ProgramFile = "CogniCustos.exe";

    private readonly string _root;
    private readonly HttpMessageHandler? _handler;
    private readonly TimeSpan _answer;
    private readonly TimeSpan _stall;
    private readonly Func<long>? _free;
    private readonly string _running;

    /// <param name="updatesRoot">The updates folder in the data folder.</param>
    /// <param name="handler">For the checks: answers instead of GitHub.</param>
    /// <param name="answer">How long to wait for the answer to "is there a newer version".</param>
    /// <param name="stall">No data for this long stops the download.</param>
    /// <param name="freeBytes">For the checks: the free space on the disk.</param>
    /// <param name="runningFolder">For the checks: the folder the running program is in.</param>
    public UpdateService(string updatesRoot, HttpMessageHandler? handler = null, TimeSpan? answer = null, TimeSpan? stall = null,
        Func<long>? freeBytes = null, string? runningFolder = null, string? current = null)
    {
        _root = Path.GetFullPath(updatesRoot);
        _handler = handler;
        _answer = answer ?? TimeSpan.FromSeconds(20);
        _stall = stall ?? BuiltInModelInstaller.DefaultStall;
        _free = freeBytes;
        _running = Path.GetFullPath(runningFolder ?? AppContext.BaseDirectory);
        Current = current ?? CurrentVersion();
    }

    /// <summary>The repository the check reads; an environment variable lets a fork point it elsewhere.</summary>
    public static string Owner => Environment.GetEnvironmentVariable("COGNICUSTOS_UPDATE_OWNER") ?? "wth373737";

    public static string Repo => Environment.GetEnvironmentVariable("COGNICUSTOS_UPDATE_REPO") ?? "CogniCustos";

    /// <summary>The page a student can open to see the versions.</summary>
    public static string ReleasesPage => $"https://github.com/{Owner}/{Repo}/releases";

    /// <summary>The running program's version, as "major.minor.build".</summary>
    public string Current { get; }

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
        else if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];

        var stop = text.IndexOfAny(['_', '-', '+', ' ']);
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

    /// <summary>Asks GitHub for the newest version. Nothing is downloaded and nothing is written.</summary>
    public async Task<UpdateResult> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var http = Client();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(_answer);
            using var response = await http
                .GetAsync($"https://api.github.com/repos/{Owner}/{Repo}/releases/latest", limit.Token).ConfigureAwait(false);

            // GitHub allows an address 60 questions an hour, and a campus shares one address
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                return new UpdateResult(UpdateState.TooMany, Current);
            if (!response.IsSuccessStatusCode) return new UpdateResult(UpdateState.NoAnswer, Current);

            var json = await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
            return Judge(json);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new UpdateResult(UpdateState.Cancelled, Current);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            DownloadTrouble.Note(_root, "update check", ex);
            return new UpdateResult(UpdateState.Offline, Current);
        }
        catch (JsonException ex)
        {
            // a sign-in page of a campus network answers with a web page instead
            DownloadTrouble.Note(_root, "update check", ex);
            return new UpdateResult(UpdateState.NoAnswer, Current);
        }
    }

    private UpdateResult Judge(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var tag = Text(doc.RootElement, "tag_name");
        // the tag becomes a folder name: anything that is not one plain name is not a version of ours
        if (tag.Length == 0 || tag is "." or ".." || tag.StartsWith('.') || tag.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return new UpdateResult(UpdateState.NoAnswer, Current);

        var parsed = ParseTag(tag);
        if (Compare(parsed, ParseTag(Current)) <= 0) return new UpdateResult(UpdateState.UpToDate, Current);

        var version = $"{parsed.Major}.{parsed.Minor}.{parsed.Build}";
        var package = Pick(doc.RootElement, tag, version);
        if (package is null)
            return new UpdateResult(UpdateState.NoPackage, Current, new UpdatePackage(tag, version, string.Empty, 0, string.Empty));

        return ProgramIn(Path.Combine(_root, tag)) is { } ready
            ? new UpdateResult(UpdateState.Ready, Current, package, ready)
            : new UpdateResult(UpdateState.Newer, Current, package);
    }

    /// <summary>The package for this kind of Windows; a source archive or a package for another system is never taken.</summary>
    private static UpdatePackage? Pick(JsonElement release, string tag, string version)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = Text(asset, "name");
            var url = Text(asset, "browser_download_url");
            if (!name.StartsWith("CogniCustos", StringComparison.OrdinalIgnoreCase)
                || !name.EndsWith("win-x64.zip", StringComparison.OrdinalIgnoreCase)
                || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;

            var bytes = asset.TryGetProperty("size", out var size) && size.TryGetInt64(out var value) ? value : 0;
            var digest = Text(asset, "digest");
            var sha = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : string.Empty;
            return new UpdatePackage(tag, version, url, bytes, sha);
        }

        return null;
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    /// <summary>
    /// Downloads <paramref name="package"/>, compares its size and checksum with what GitHub states, unpacks it, and only then
    /// gives it its place. Cancelling, a lost connection or a failed check leaves nothing behind.
    /// </summary>
    public async Task<UpdateResult> DownloadAsync(UpdatePackage package, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        UpdateResult Ended(UpdateState state) => new(state, Current, package);

        var place = Path.Combine(_root, package.Tag);
        if (ProgramIn(place) is { } already) return new UpdateResult(UpdateState.Ready, Current, package, already);
        if (Inside(_running, place)) return Ended(UpdateState.CannotWrite); // cannot happen for a newer version; never delete the running program

        var staging = Path.Combine(_root, StagingName);
        var zipPath = Path.Combine(staging, "package.zip");
        var mine = false;
        try
        {
            RemoveLeftovers(_root); // what a download that did not finish left
            Directory.CreateDirectory(staging);
            // held open for as long as this download runs, so a second window neither clears nor shares the folder
            await using var held = new FileStream(Path.Combine(staging, InUseName), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1,
                FileOptions.DeleteOnClose);
            mine = true;

            // the package itself, and at least as much again for what it unpacks to
            if (Short(package.Bytes * 2) is { } early) return early with { Package = package };

            await FetchAsync(package, zipPath, progress, ct).ConfigureAwait(false);
            if (package.Bytes > 0 && new FileInfo(zipPath).Length != package.Bytes) return Damaged();
            if (package.Sha256.Length > 0 && !string.Equals(await HashAsync(zipPath, ct).ConfigureAwait(false), package.Sha256, StringComparison.OrdinalIgnoreCase))
                return Damaged();

            var unpacked = Path.Combine(staging, "unpacked");
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                if (Short(zip.Entries.Sum(entry => entry.Length)) is { } late) return late with { Package = package };
                foreach (var entry in zip.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    Unpack(entry, unpacked);
                }
            }

            File.Delete(zipPath);
            var program = FindProgram(unpacked);
            if (program is null) return Damaged();

            // the program's own folder becomes updates\<tag>\CogniCustos, whatever the package called it
            var ready = Path.Combine(staging, "ready");
            Directory.CreateDirectory(ready);
            Directory.Move(Path.GetDirectoryName(program)!, Path.Combine(ready, "CogniCustos"));
            await CarryModelsAsync(Path.Combine(ready, "CogniCustos"), ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(ready, ReadyName), JsonSerializer.Serialize(new
            {
                tag = package.Tag,
                sha256 = package.Sha256,
                downloaded = DateTimeOffset.Now.ToString("O"),
            }), CancellationToken.None).ConfigureAwait(false);

            DeleteFolder(place); // a folder without a whole program in it: an older app's half-finished download
            Directory.Move(ready, place);
            RemoveOutdated();
            return new UpdateResult(UpdateState.Ready, Current, package, ProgramIn(place));

            UpdateResult Damaged()
            {
                DownloadTrouble.Note(_root, package.Tag, new InvalidDataException("size, checksum or contents differ from the release"));
                return Ended(UpdateState.Damaged);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Ended(UpdateState.Cancelled);
        }
        catch (Exception ex)
        {
            DownloadTrouble.Note(_root, package.Tag, ex);
            return Ended(ex switch
            {
                InvalidDataException => UpdateState.Damaged,
                HttpRequestException { StatusCode: not null } => UpdateState.NoAnswer,
                HttpRequestException or TimeoutException or OperationCanceledException => UpdateState.Offline,
                IOException { InnerException: System.Net.Sockets.SocketException } => UpdateState.Offline,
                HttpIOException => UpdateState.Offline,
                IOException { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) } => UpdateState.NoSpace,
                _ => UpdateState.CannotWrite,
            });
        }
        finally
        {
            if (mine) RemoveLeftovers(_root);
        }
    }

    private async Task FetchAsync(UpdatePackage package, string to, IProgress<double>? progress, CancellationToken ct)
    {
        using var http = Client();
        using var first = CancellationTokenSource.CreateLinkedTokenSource(ct);
        first.CancelAfter(_stall);
        using var response = await http.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, first.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = package.Bytes > 0 ? package.Bytes : response.Content.Headers.ContentLength ?? 0;

        await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var target = File.Create(to);
        var buffer = new byte[1024 * 256];
        long written = 0;
        while (true)
        {
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stall.CancelAfter(_stall);
            int read;
            try
            {
                read = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException("no data for " + _stall.TotalSeconds + " s");
            }

            if (read == 0) break;
            await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            written += read;
            if (total > 0) progress?.Report(Math.Clamp((double)written / total, 0, 1));
        }
    }

    /// <summary>One file of the package; a name that points outside the folder stops the whole update.</summary>
    private static void Unpack(ZipArchiveEntry entry, string to)
    {
        var target = Path.GetFullPath(Path.Combine(to, entry.FullName));
        if (!Inside(target, to)) throw new InvalidDataException("an entry points outside the package");
        if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
        {
            Directory.CreateDirectory(target);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        entry.ExtractToFile(target, overwrite: true);
    }

    /// <summary>CogniCustos.exe at the top of the package or one folder down (packages have been made both ways).</summary>
    private static string? FindProgram(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        var top = Path.Combine(folder, ProgramFile);
        if (File.Exists(top)) return top;
        return Directory.EnumerateDirectories(folder).Select(inner => Path.Combine(inner, ProgramFile)).FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// The models that came beside the running program are taken along when the new package has none of that kind: without
    /// this a student whose package carried the chat model would open the new version and find no model to talk to.
    /// </summary>
    private async Task CarryModelsAsync(string program, CancellationToken ct)
    {
        var from = Path.Combine(_running, "models");
        if (!Directory.Exists(from)) return;
        foreach (var kind in Directory.EnumerateDirectories(from))
        {
            var target = Path.Combine(program, "models", Path.GetFileName(kind));
            if (Directory.Exists(target) && Directory.EnumerateFiles(target).Any()) continue;
            var files = Directory.EnumerateFiles(kind).Where(file => !file.EndsWith(".downloading", StringComparison.OrdinalIgnoreCase)).ToList();
            if (files.Count == 0 || Free() < files.Sum(file => new FileInfo(file).Length) + Spare) continue;
            Directory.CreateDirectory(target);
            foreach (var file in files)
            {
                await using var source = File.OpenRead(file);
                await using var copy = File.Create(Path.Combine(target, Path.GetFileName(file)));
                await source.CopyToAsync(copy, 1024 * 1024, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Versions older than the running one are of no use any more; the running one and newer ones stay.</summary>
    private void RemoveOutdated()
    {
        foreach (var folder in Directory.EnumerateDirectories(_root))
        {
            var name = Path.GetFileName(folder);
            if (name.StartsWith('.') || !File.Exists(Path.Combine(folder, ReadyName))) continue;
            if (Compare(ParseTag(name), ParseTag(Current)) >= 0 || Inside(_running, folder)) continue;
            if (DataHome.LooksLikeData(Path.Combine(folder, "CogniCustos", "data"))) continue; // never a folder with someone's data in it
            try { DeleteFolder(folder); } catch (Exception) { /* open in another window: next time */ }
        }
    }

    /// <summary>The program in a finished updates folder; null when the folder is not there or not whole.</summary>
    private static string? ProgramIn(string place)
    {
        var program = Path.Combine(place, "CogniCustos", ProgramFile);
        return File.Exists(Path.Combine(place, ReadyName)) && File.Exists(program) ? program : null;
    }

    private const long Spare = 200L * 1024 * 1024;

    private UpdateResult? Short(long bytes)
    {
        var need = bytes + Spare;
        var free = Free();
        return free >= need ? null : new UpdateResult(UpdateState.NoSpace, Current, NeedMb: need / 1048576, FreeMb: free / 1048576);
    }

    private long Free()
    {
        if (_free is not null) return _free();
        try
        {
            return new DriveInfo(Path.GetPathRoot(_root)!).AvailableFreeSpace;
        }
        catch (ArgumentException)
        {
            return long.MaxValue; // a network folder has no drive letter to ask; writing says it when there is no room
        }
    }

    private static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false)).ToLowerInvariant();
    }

    private HttpClient Client()
    {
        var http = new HttpClient(NetworkContacts.Counting(NetworkContacts.Update, _handler), disposeHandler: _handler is null); // design 45, 1-7 C
        http.Timeout = Timeout.InfiniteTimeSpan; // each step has its own limit
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CogniCustos-Update");
        return http;
    }

    /// <summary>Clears what a download that did not finish left (the app was closed, the computer lost power); one that is running is left alone.</summary>
    public static void RemoveLeftovers(string updatesRoot)
    {
        var staging = Path.Combine(updatesRoot, StagingName);
        try
        {
            File.Delete(Path.Combine(staging, InUseName)); // refused while a window downloads
            DeleteFolder(staging);
        }
        catch (Exception)
        {
            // in use: the next start or the next download clears it
        }
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private static bool Inside(string inner, string outer) =>
        (Path.TrimEndingDirectorySeparator(Path.GetFullPath(inner)) + Path.DirectorySeparatorChar)
        .StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(outer)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
