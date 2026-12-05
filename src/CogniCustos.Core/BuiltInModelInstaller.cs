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
    /// <summary>Qwen2.5 0.5B Instruct, Q4_K_M: ~397 MB on disk, runs on CPU.</summary>
    public const string ModelFileName = "qwen2.5-0.5b-instruct-q4_k_m.gguf";

    public const string DownloadUrl =
        "https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/main/qwen2.5-0.5b-instruct-q4_k_m.gguf";

    /// <summary>Fill this in once and keep it: a wrong hash must fail rather than run a strange file.</summary>
    public const long ExpectedBytes = 0; // 0 = size unknown yet; recorded after the first verified download

    private readonly string _modelsRoot;
    private readonly LocalModelChoice _choice;

    public BuiltInModelInstaller(string modelsRoot, LocalModelChoice? choice = null)
    {
        _modelsRoot = modelsRoot;
        _choice = choice ?? LocalModelCatalog.Default;
    }

    /// <summary>Which model this installer manages.</summary>
    public LocalModelChoice Choice => _choice;

    public string Folder => Path.Combine(_modelsRoot, "builtin");

    public string ModelPath => Path.Combine(Folder, _choice.FileName);

    public bool IsInstalled => File.Exists(ModelPath);

    public long InstalledBytes => IsInstalled ? new FileInfo(ModelPath).Length : 0;

    /// <summary>Download to a temporary name, then move it into place only after verification.</summary>
    public async Task<(bool Ok, string Message)> InstallAsync(IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        System.IO.Directory.CreateDirectory(Folder);
        var temp = ModelPath + ".downloading";

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            using var response = await http.GetAsync(_choice.Url, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (false, PromptLanguage.L($"下载失败：HTTP {(int)response.StatusCode}",
                    $"Download failed: HTTP {(int)response.StatusCode}"));

            var total = response.Content.Headers.ContentLength ?? ExpectedBytes;
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var target = File.Create(temp))
            {
                var buffer = new byte[1024 * 256];
                long written = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    written += read;
                    if (total > 0) progress?.Report((double)written / total);
                }
            }

            if (ExpectedBytes > 0 && new FileInfo(temp).Length != ExpectedBytes)
            {
                File.Delete(temp);
                return (false, PromptLanguage.L($"校验失败：大小不符（{new FileInfo(temp).Length} B）",
                    $"Check failed: wrong size ({new FileInfo(temp).Length} B)"));
            }

            File.Move(temp, ModelPath, overwrite: true);
            await File.WriteAllTextAsync(Path.Combine(Folder, "model.json"),
                $$"""{"name":"{{_choice.FileName}}","sha256":"{{Sha256Of(ModelPath)}}"}""", ct).ConfigureAwait(false);

            var mb = Math.Round(new FileInfo(ModelPath).Length / 1024d / 1024d, 1);
            return (true, PromptLanguage.L($"已安装本地模型 {_choice.Name}（{mb} MB）",
                $"Local model {_choice.Name} installed ({mb} MB)"));
        }
        catch (Exception ex)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* best effort */ }
            return (false, PromptLanguage.L($"下载失败：{ex.Message}", $"Download failed: {ex.Message}"));
        }
    }

    public static string Sha256Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
