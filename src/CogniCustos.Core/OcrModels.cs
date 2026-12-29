using System.IO.Compression;

namespace CogniCustos.Core;

/// <summary>
/// The two PP-OCRv3 mobile ONNX files the built-in picture-text reader needs (design 22a, G7.1).
/// They are NOT part of the default package: the student downloads them in Settings when wanted.
/// Source: the rapidocr-onnxruntime 1.2.3 wheel on PyPI (PaddleOCR PP-OCRv3, Apache-2.0); bytes and
/// SHA-256 are checked after extraction, so a changed wheel can only fail, never install.
/// </summary>
public static class OcrModelCatalog
{
    public const string FolderName = "ocr";
    public const string Name = "PP-OCRv3";
    public const string Provider = "rapidocr-onnxruntime";
    public const string Version = "1.2.3";

    public const string DetFile = "ch_PP-OCRv3_det_infer.onnx";
    public const string RecFile = "ch_PP-OCRv3_rec_infer.onnx";

    public const long DetBytes = 2_432_880;
    public const string DetSha256 = "3439588c030faea393a54515f51e983d8e155b19a2e8aba7891934c1cf0de526";

    public const long RecBytes = 10_690_752;
    public const string RecSha256 = "897a3ededb38fee0dae2c1ccee38241f37df202c9509e3abca02e9217c5ee615";

    /// <summary>The PyPI wheel that carries the two files (12.3 MB).</summary>
    public const string Url = "https://files.pythonhosted.org/packages/b7/ef/0df9a58310895ab357f85df67935af6a8fb98f0965c7476cee6fcb966a7e/rapidocr_onnxruntime-1.2.3-py3-none-any.whl";

    public const long Bytes = 12_326_259;
    public const string Sha256 = "c707d3a6eb72d13119afe9602d3cc36d8b2a4a4d74e9575cf1b0e67ed6a27819";

    /// <summary>Shown in install offers ("about this many MB").</summary>
    public const double SizeMb = 13.1;

    public static string Folder(string modelsRoot) => Path.Combine(modelsRoot, FolderName);

    /// <summary>Both files are in <paramref name="modelsRoot"/>'s ocr folder.</summary>
    public static bool Installed(string modelsRoot) => InstalledIn(Folder(modelsRoot));

    public static bool InstalledIn(string folder) =>
        File.Exists(Path.Combine(folder, DetFile)) && File.Exists(Path.Combine(folder, RecFile));
}

/// <summary>
/// Downloads <see cref="OcrModelCatalog.Url"/> into a temporary file, opens the wheel as a zip, extracts
/// the two model files, checks each one's byte count and SHA-256, and only then moves them into place.
/// Cancelling or a failed check leaves nothing behind.
/// </summary>
public sealed class OcrModelInstaller
{
    private readonly string _modelsRoot;
    private readonly HttpMessageHandler? _handler;

    public OcrModelInstaller(string modelsRoot, TimeSpan? stallLimit = null, HttpMessageHandler? handler = null)
    {
        _modelsRoot = modelsRoot;
        StallLimit = stallLimit ?? BuiltInModelInstaller.DefaultStall;
        _handler = handler;
    }

    public TimeSpan StallLimit { get; }

    public string Folder => OcrModelCatalog.Folder(_modelsRoot);

    public bool IsInstalled => OcrModelCatalog.InstalledIn(Folder);

    /// <summary>Unfinished downloads from an earlier run are removed at start-up.</summary>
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

    public async Task<(bool Ok, string Message)> InstallAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Folder);
        var wheel = Path.Combine(Folder, "rapidocr-onnxruntime.whl.downloading");

        try
        {
            using var http = new HttpClient(NetworkContacts.Counting(NetworkContacts.Download, _handler), disposeHandler: _handler is null); // the reading model is a download too (12-19 merge)
            http.Timeout = Timeout.InfiniteTimeSpan;
            using var response = await http.GetAsync(OcrModelCatalog.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return (false, DownloadTrouble.Status((int)response.StatusCode)); // design 60, 7.6

            var total = response.Content.Headers.ContentLength ?? OcrModelCatalog.Bytes;
            var need = (long)(total * 1.1);
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Folder))!).AvailableFreeSpace;
            if (free < need)
                return (false, PromptLanguage.L($"磁盘空间不够：要 {need / 1048576} MB，只剩 {free / 1048576} MB",
                    $"Not enough disk space: {need / 1048576} MB needed, {free / 1048576} MB free",
                    $"Ruang cakera tidak mencukupi: {need / 1048576} MB diperlukan, {free / 1048576} MB kosong"));

            long written = 0;
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var target = File.Create(wheel))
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
                    if (total > 0) progress?.Report(Math.Clamp((double)written / total, 0, 1));
                }
            }

            if (written != OcrModelCatalog.Bytes)
            {
                Cleanup();
                return (false, PromptLanguage.L($"校验失败：下载大小不符（收到 {written} B），已删除",
                    $"Check failed: wrong download size ({written} B received); deleted", $"Semakan gagal: saiz muat turun tidak betul ({written} B diterima); fail telah dipadam"));
            }

            var wheelHash = BuiltInModelInstaller.Sha256Of(wheel);
            if (!string.Equals(wheelHash, OcrModelCatalog.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                Cleanup();
                return (false, PromptLanguage.L("校验失败：下载文件的 SHA-256 不符，已删除", "Check failed: the download's SHA-256 does not match; deleted"));
            }

            var detTemp = Path.Combine(Folder, OcrModelCatalog.DetFile + ".downloading");
            var recTemp = Path.Combine(Folder, OcrModelCatalog.RecFile + ".downloading");
            using (var zip = ZipFile.OpenRead(wheel))
            {
                if (!Extract(zip, "rapidocr_onnxruntime/models/" + OcrModelCatalog.DetFile, detTemp)
                    || !Extract(zip, "rapidocr_onnxruntime/models/" + OcrModelCatalog.RecFile, recTemp))
                {
                    Cleanup();
                    return (false, PromptLanguage.L("校验失败：模型文件不在下载包里，已删除", "Check failed: the model files are not in the download; deleted"));
                }
            }

            if (!Matches(detTemp, OcrModelCatalog.DetBytes, OcrModelCatalog.DetSha256)
                || !Matches(recTemp, OcrModelCatalog.RecBytes, OcrModelCatalog.RecSha256))
            {
                Cleanup();
                return (false, PromptLanguage.L("校验失败：模型文件的大小或 SHA-256 不符，已删除",
                    "Check failed: a model file's size or SHA-256 does not match; deleted"));
            }

            File.Move(detTemp, Path.Combine(Folder, OcrModelCatalog.DetFile), overwrite: true);
            File.Move(recTemp, Path.Combine(Folder, OcrModelCatalog.RecFile), overwrite: true);
            TryDelete(wheel);
            var mb = Math.Round((OcrModelCatalog.DetBytes + OcrModelCatalog.RecBytes) / 1024d / 1024d, 1);
            return (true, PromptLanguage.L($"已安装识字模型 {OcrModelCatalog.Name}（{mb} MB，大小和校验值都相符）",
                $"Text reader {OcrModelCatalog.Name} installed ({mb} MB; size and checksum match)",
                $"Pembaca teks {OcrModelCatalog.Name} dipasang ({mb} MB; saiz dan nilai semakan sepadan)"));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Cleanup();
            return (false, PromptLanguage.L("已取消下载，没有留下文件", "Download cancelled; nothing was left behind"));
        }
        catch (Exception ex)
        {
            Cleanup();
            // design 60, 7.6: the student's words; .NET's own goes to the log in the models folder
            DownloadTrouble.Note(_modelsRoot, OcrModelCatalog.Name, ex);
            return (false, DownloadTrouble.Say(ex));
        }
    }

    private static bool Extract(ZipArchive zip, string entry, string to)
    {
        var found = zip.GetEntry(entry);
        if (found is null) return false;
        found.ExtractToFile(to, overwrite: true);
        return true;
    }

    private static bool Matches(string path, long bytes, string sha256) =>
        File.Exists(path) && new FileInfo(path).Length == bytes
        && string.Equals(BuiltInModelInstaller.Sha256Of(path), sha256, StringComparison.OrdinalIgnoreCase);

    private void Cleanup()
    {
        TryDelete(Path.Combine(Folder, "rapidocr-onnxruntime.whl.downloading"));
        TryDelete(Path.Combine(Folder, OcrModelCatalog.DetFile + ".downloading"));
        TryDelete(Path.Combine(Folder, OcrModelCatalog.RecFile + ".downloading"));
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
    }
}
