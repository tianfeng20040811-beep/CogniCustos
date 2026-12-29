namespace CogniCustos.Core;

/// <summary>One local model the app can download: identity, size, and where it comes from.</summary>
public sealed record LocalModelChoice(
    string Id,
    string FileName,
    string Url,
    double SizeGb,
    int MinRamGb,
    string Name,
    long Bytes = 0,
    string? Sha256 = null,
    string License = "");

/// <summary>
/// The local models offered in the picker. Licence names (design 39, Z7 R6) are as each model page on
/// huggingface.co/Qwen states them, read 2026-12-10.
/// The Qwen2.5 ones are Instruct in Q4_K_M from Qwen's own repositories. No GGUF of Qwen3.5 was found under Qwen (2026-12-26), so
/// those come from unsloth's conversions, pinned to one commit, with the size and SHA-256 the download is checked against. A later
/// row with the same memory floor is the better one: <see cref="Recommend"/> takes the last that fits.
/// </summary>
public static class LocalModelCatalog
{
    /// <summary>
    /// The built-in default is Qwen3.5 2B (12-27; the proposal's 1.5B-4B). On the group's own sentences it understood more of them than the 1.5B, and the small
    /// reading file beside it (<c>Qwen3.5-2B-Q4_K_M.reader</c>) goes with it. 0.5B stays as the smallest fallback.
    /// </summary>
    public const string DefaultId = "qwen3.5-2b";

    public static IReadOnlyList<LocalModelChoice> All { get; } =
    [
        new("qwen2.5-0.5b", "qwen2.5-0.5b-instruct-q4_k_m.gguf",
            "https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/main/qwen2.5-0.5b-instruct-q4_k_m.gguf",
            0.4, 4, "Qwen2.5 0.5B", License: "Apache-2.0"),
        new("qwen2.5-1.5b", "qwen2.5-1.5b-instruct-q4_k_m.gguf",
            "https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/qwen2.5-1.5b-instruct-q4_k_m.gguf",
            1.0, 8, "Qwen2.5 1.5B", License: "Apache-2.0"),
        new("qwen2.5-3b", "qwen2.5-3b-instruct-q4_k_m.gguf",
            "https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF/resolve/main/qwen2.5-3b-instruct-q4_k_m.gguf",
            2.0, 16, "Qwen2.5 3B", License: "Qwen Research License"),
        new("qwen2.5-7b", "qwen2.5-7b-instruct-q4_k_m.gguf",
            "https://huggingface.co/Qwen/Qwen2.5-7B-Instruct-GGUF/resolve/main/qwen2.5-7b-instruct-q4_k_m.gguf",
            4.7, 32, "Qwen2.5 7B", License: "Apache-2.0"),
        new(DefaultId, "Qwen3.5-2B-Q4_K_M.gguf",
            "https://huggingface.co/unsloth/Qwen3.5-2B-GGUF/resolve/f6d5376be1edb4d416d56da11e5397a961aca8ae/Qwen3.5-2B-Q4_K_M.gguf",
            1.2, 8, "Qwen3.5 2B", 1_280_835_840, "aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223", "Apache-2.0"),
        new("qwen3.5-4b", "Qwen3.5-4B-Q4_K_M.gguf",
            "https://huggingface.co/unsloth/Qwen3.5-4B-GGUF/resolve/e87f176479d0855a907a41277aca2f8ee7a09523/Qwen3.5-4B-Q4_K_M.gguf",
            2.6, 16, "Qwen3.5 4B", 2_740_937_888, "00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4", "Apache-2.0")
    ];

    public static LocalModelChoice Default => ById(DefaultId)!;

    public static LocalModelChoice? ById(string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? null
            : All.FirstOrDefault(choice => string.Equals(choice.Id, id, StringComparison.OrdinalIgnoreCase));

    public static LocalModelChoice? ByFileName(string? fileName) =>
        string.IsNullOrWhiteSpace(fileName)
            ? null
            : All.FirstOrDefault(choice => string.Equals(choice.FileName, fileName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The biggest model whose stated memory floor this machine clears. The floor is a judgement,
    /// not a measurement: it leaves room for the OS and the app, and a machine that is short on RAM
    /// simply gets the next size down rather than a model that will not fit.
    /// </summary>
    public static LocalModelChoice Recommend(long availableRamBytes)
    {
        var ramGb = availableRamBytes / 1024d / 1024d / 1024d;
        // design 04, G17: 15% slack, so a machine sold as 8 GB that reports 7.7 GB still gets the 8 GB choice
        return All.LastOrDefault(choice => choice.MinRamGb * 0.85 <= ramGb) ?? Default;
    }

    /// <summary>Physical memory as .NET reports it, for the recommendation above.</summary>
    public static long AvailableRamBytes()
    {
        try
        {
            var info = GC.GetGCMemoryInfo();
            if (info.TotalAvailableMemoryBytes > 0) return info.TotalAvailableMemoryBytes;
        }
        catch (Exception)
        {
            // fall through to the conservative default
        }

        return 8L * 1024 * 1024 * 1024;
    }
}
