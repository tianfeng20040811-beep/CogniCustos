using System.Security.Cryptography;

namespace CogniCustos.Core;

/// <summary>
/// Downloads one local model file (docs/PARTITION-MODEL.md §8.7): downloaded to a temporary
/// name, checked by size and SHA-256, and moved into place only after that check.
///
/// Nothing here runs a model: it only manages the file that
/// <c>CogniCustos.Adapters.LlamaModelProvider</c> later loads. Which model it manages comes from
/// <see cref="LocalModelCatalog"/>; the parameterless constructor keeps the original default so
/// existing callers and checks keep working.
/// </summary>
public sealed class BuiltInModelInstaller
{
    /// <summary>The default model's file (follows <see cref="LocalModelCatalog.Default"/>).</summary>
    public static string ModelFileName => LocalModelCatalog.Default.FileName;

    public static string DownloadUrl => LocalModelCatalog.Default.Url;

    /// <summary>No data for this long stops the download (design 04, I5).</summary>
    public static readonly TimeSpan DefaultStall = TimeSpan.FromSeconds(60);

    private readonly string _modelsRoot;
    private readonly LocalModelChoice _choice;
    private readonly HttpMessageHandler? _handler;

    private readonly string _folderName;

    /// <param name="folderName">Design 29, R22: "builtin" for language models, "speech" for the speech model.</param>
    public BuiltInModelInstaller(string modelsRoot, LocalModelChoice? choice = null, TimeSpan? stallLimit = null, HttpMessageHandler? handler = null,
        string folderName = "builtin")
    {
        _modelsRoot = modelsRoot;
        _folderName = folderName;
        _choice = choice ?? LocalModelCatalog.Default;
        StallLimit = stallLimit ?? DefaultStall;
        _handler = handler;
    }

    /// <summary>Which model this installer manages.</summary>
    public LocalModelChoice Choice => _choice;

    public TimeSpan StallLimit { get; }

    public string Folder => Path.Combine(_modelsRoot, _folderName);

    public string ModelPath => Path.Combine(Folder, _choice.FileName);

    public bool IsInstalled => File.Exists(ModelPath);

    public long InstalledBytes => IsInstalled ? new FileInfo(ModelPath).Length : 0;

    /// <summary>Unfinished downloads from an earlier run are removed at start-up (I7).</summary>
    public static void RemoveLeftovers(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.EnumerateFiles(folder, "*.downloading")) File.Delete(file);
        }
        catch (Exception)
        {
            // a file in use stays until the next start
        }
    }

    /// <summary>
    /// Download to a temporary name; it becomes the model only when its size matches what the server said (and its
    /// SHA-256 matches the catalog, when the catalog has one). Cancelling, a stall or a failed check leaves nothing (I3-I5).
    /// </summary>
    public async Task<(bool Ok, string Message)> InstallAsync(IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        System.IO.Directory.CreateDirectory(Folder);
        var temp = ModelPath + ".downloading";

        try
        {
            using var http = new HttpClient(NetworkContacts.Counting(NetworkContacts.Download, _handler), disposeHandler: _handler is null); // design 45, 1-7 C
            http.Timeout = Timeout.InfiniteTimeSpan;
            using var response = await http.GetAsync(_choice.Url, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return (false, DownloadTrouble.Status((int)response.StatusCode)); // design 60, 7.6

            var total = response.Content.Headers.ContentLength ?? (_choice.Bytes > 0 ? _choice.Bytes : 0);
            // room for the file and a little more before anything is written
            var need = (long)((total > 0 ? total : _choice.SizeGb * 1024 * 1024 * 1024) * 1.1);
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Folder))!).AvailableFreeSpace;
            if (free < need)
                return (false, PromptLanguage.L($"磁盘空间不够：要 {need / 1048576} MB，只剩 {free / 1048576} MB",
                    $"Not enough disk space: {need / 1048576} MB needed, {free / 1048576} MB free",
                    $"Ruang cakera tidak mencukupi: {need / 1048576} MB diperlukan, {free / 1048576} MB kosong"));

            long written = 0;
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var target = File.Create(temp))
            {
                var buffer = new byte[1024 * 256];
                while (true)
                {
                    using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    stall.CancelAfter(StallLimit);
                    int read;
                    try
                    {
                        read = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        throw new TimeoutException(PromptLanguage.L($"{(int)StallLimit.TotalSeconds} 秒没有收到数据，下载停了",
                            $"No data for {(int)StallLimit.TotalSeconds} s; the download stopped", $"Tiada data diterima selama {(int)StallLimit.TotalSeconds} saat; muat turun dihentikan"));
                    }

                    if (read == 0) break;
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    written += read;
                    if (total > 0) progress?.Report((double)written / total);
                }
            }

            if (total > 0 && written != total)
            {
                File.Delete(temp);
                return (false, PromptLanguage.L($"校验失败：大小不符（收到 {written} B，应为 {total} B），已删除",
                    $"Check failed: wrong size ({written} B received, {total} B expected); deleted",
                    $"Semakan gagal: saiz tidak betul ({written} B diterima, {total} B dijangka); fail telah dipadam"));
            }

            // design 50, C6: the check of a gigabyte takes seconds; 「取消下载」 stops it too, and after it nothing can be cancelled any more
            var hash = await Sha256OfAsync(temp, ct).ConfigureAwait(false);
            if (_choice.Sha256 is { Length: > 0 } expected && !string.Equals(hash, expected, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(temp);
                return (false, PromptLanguage.L("校验失败：SHA-256 不符，已删除", "Check failed: the SHA-256 does not match; deleted"));
            }

            ct.ThrowIfCancellationRequested();
            File.Move(temp, ModelPath, overwrite: true);
            var verified = _choice.Sha256 is { Length: > 0 };
            await File.WriteAllTextAsync(Path.Combine(Folder, "model.json"),
                $$"""{"name":"{{_choice.FileName}}","sha256":"{{hash}}","bytes":{{written}},"verified":{{(verified ? "true" : "false")}}}""", CancellationToken.None).ConfigureAwait(false);

            var mb = Math.Round(written / 1024d / 1024d, 1);
            var check = verified
                ? PromptLanguage.L("大小和校验值都相符", "size and checksum match")
                : PromptLanguage.L("大小相符，这个文件没有可核对的校验值", "the size matches; this file has no checksum to compare");
            return (true, PromptLanguage.L($"已安装本机模型 {_choice.Name}（{mb} MB，{check}）",
                $"Local model {_choice.Name} installed ({mb} MB; {check})", $"Model tempatan {_choice.Name} dipasang ({mb} MB; {check})"));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* best effort */ }
            return (false, PromptLanguage.L("已取消下载，没有留下文件", "Download cancelled; nothing was left behind"));
        }
        catch (Exception ex)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* best effort */ }
            // design 60, 7.6: the student's words; .NET's own goes to the log in the models folder
            DownloadTrouble.Note(_modelsRoot, _choice.Name, ex);
            return (false, DownloadTrouble.Say(ex));
        }
    }

    private static async Task<string> Sha256OfAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false)).ToLowerInvariant();
    }

    public static string Sha256Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
