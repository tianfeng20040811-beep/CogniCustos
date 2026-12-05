using System.Runtime.InteropServices;
using System.Text;
using CogniCustos.Contracts;
using CogniCustos.Core;
using LLama;
using LLama.Common;
using LLama.Native;

namespace CogniCustos.Adapters;

/// <summary>
/// The bundled local model (docs/PARTITION-MODEL.md §8.7): llama.cpp through LLamaSharp,
/// loading a GGUF file from <c>&lt;root&gt;/models/builtin</c>. Loading is lazy so starting
/// the app costs nothing until the model is actually used.
///
/// Honest failure: when the file is missing the provider reports unavailable and the
/// router falls back to standby instead of pretending to answer.
/// </summary>
public sealed class LlamaModelProvider : IStreamingModelProvider, IDisposable
{
    private readonly string _modelPath;
    private readonly int _contextSize;
    private readonly int _gpuLayers;
    private readonly bool _preferVulkan;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private LLamaWeights? _weights;
    private StatelessExecutor? _executor;

    /// <param name="gpuLayers">0 = CPU only; a high number offloads every layer to the GPU backend.</param>
    /// <param name="preferVulkan">Use the Vulkan build (works on AMD Radeon) instead of the CPU one.</param>
    public LlamaModelProvider(string modelPath, int contextSize = DefaultContext, int gpuLayers = 0,
        bool preferVulkan = false)
    {
        _modelPath = modelPath;
        _contextSize = contextSize;
        _gpuLayers = gpuLayers;
        _preferVulkan = preferVulkan;
    }

    /// <summary>What this instance will actually use, for logs and the settings page.</summary>
    public string Backend => _preferVulkan && _gpuLayers > 0
        ? PromptLanguage.L($"vulkan · {_gpuLayers} 层", $"vulkan · {_gpuLayers} layers")
        : "cpu";

    /// <summary>The context window this instance was built with; the advanced panel shows it.</summary>
    public int ContextSize => _contextSize;

    /// <summary>Hard output cap per answer (was a literal inside the inference call).</summary>
    public const int MaxTokens = 512;

    /// <summary>The context window: the system prompt with its tool list and a passage does not fit 2048 (design 04, B4).</summary>
    public const int DefaultContext = 4096;

    /// <summary>The same sampling temperature as the Ollama path: small models call tools more steadily (B5).</summary>
    public const float Temperature = 0.2f;

    /// <summary>How the conversation is wrapped for this model family.</summary>
    public static string ChatTemplate => ChatTemplates.QwenInstruct;

    public string Id => "builtin:" + Path.GetFileNameWithoutExtension(_modelPath);

    public ModelRole Role => ModelRole.Reasoning;

    public bool IsAvailable => File.Exists(_modelPath);

    /// <summary>Qwen2.5 / Qwen2 template, from the shared contract so the panel cannot drift.</summary>
    private static string Wrap(string system, string user) =>
        Template.Fill(ChatTemplates.QwenInstruct, new Dictionary<string, string>
        {
            ["system"] = system,
            ["user"] = user,
        });

    public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        => CompleteAsync(system, user, static _ => { }, ct);

    /// <summary>The same inference, with every non-empty token handed to <paramref name="onText"/> as it comes (design 08, F-M2).</summary>
    public async Task<string> CompleteAsync(string system, string user, Action<string> onText, CancellationToken ct = default)
    {
        // a failure is an exception, never an answer: a sentence returned here would be shown, or kept as a summary (T7)
        if (!IsAvailable)
            throw new FileNotFoundException(PromptLanguage.L("内置模型文件不存在", "The bundled model file does not exist"), _modelPath);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var executor = EnsureExecutor();
            var prompt = Wrap(system, user);
            // counted before sending: llama.cpp would otherwise shift the context and drop the system prompt (B4)
            var tokens = _weights!.Tokenize(prompt, true, true, Encoding.UTF8).Length;
            if (tokens + MaxTokens > _contextSize) throw new PromptTooLongException(tokens + MaxTokens, _contextSize);

            var parameters = new InferenceParams
            {
                MaxTokens = LlamaModelProvider.MaxTokens,
                AntiPrompts = ["<|im_end|>", "<|endoftext|>"],
                SamplingPipeline = new LLama.Sampling.DefaultSamplingPipeline { Temperature = Temperature },
            };

            var builder = new StringBuilder();
            await foreach (var token in executor.InferAsync(prompt, parameters, ct).ConfigureAwait(false))
            {
                builder.Append(token);
                if (!string.IsNullOrEmpty(token)) onText(token);
            }

            return builder.ToString().Trim();
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
        => Task.FromResult(Array.Empty<float>());

    /// <summary>
    /// The CPU backend ships its libraries under <c>runtimes/&lt;rid&gt;/native</c> (best build
    /// in avx2/). The default loader only looks beside the executable, so put the best
    /// build there once. No API surface needed: one copy, then the normal probing works.
    /// </summary>
    /// <summary>
    /// The CPU backend ships several native libraries (llama.dll plus ggml*, mtmd) under
    /// <c>runtimes/&lt;rid&gt;/native</c>, with the best build in avx2/. The default loader
    /// only probes beside the executable, so copy that whole set there once.
    /// </summary>
    private void EnsureNativeBesideApp()
    {
        var native = Path.Combine(AppContext.BaseDirectory, "runtimes",
            RuntimeInformation.RuntimeIdentifier, "native");
        if (!Directory.Exists(native)) return;

        var vulkan = Path.Combine(native, "vulkan");
        var best = Path.Combine(native, "avx2");

        var source = _preferVulkan && _gpuLayers > 0 && Directory.Exists(vulkan)
            ? vulkan
            : Directory.Exists(best) ? best : native;

        foreach (var file in Directory.EnumerateFiles(source))
        {
            var target = Path.Combine(AppContext.BaseDirectory, Path.GetFileName(file));

            // a set left behind by the other backend would shadow this one (the CPU build
            // of llama.dll does not know Vulkan), so switching backends overwrites
            if (File.Exists(target) && !_preferVulkan && _gpuLayers == 0) continue;

            try
            {
                File.Copy(file, target, overwrite: true);
            }
            catch (IOException)
            {
                // another process is using the file; the loader keeps the previous copy
            }
        }
    }

    /// <summary>
    /// llama.cpp opens the GGUF with a narrow (non-Unicode) file call on Windows, so a data
    /// directory whose path contains non-ASCII characters cannot be opened by it. When that
    /// happens the file is mirrored once into an ASCII path under LocalApplicationData and
    /// loaded from there; everything else keeps using the real location.
    /// </summary>
    private string ResolveLoadPath()
    {
        if (_modelPath.All(c => c < 128)) return _modelPath;

        // a Windows 8.3 short path is plain ASCII and points at the same file, so a
        // non-ASCII data directory works without copying half a gigabyte
        var shortPath = ShortPathOf(_modelPath);
        if (!string.IsNullOrEmpty(shortPath) && shortPath.All(c => c < 128)) return shortPath;

        var asciiDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CogniCustos", "models");
        Directory.CreateDirectory(asciiDir);

        var mirrored = Path.Combine(asciiDir, Path.GetFileName(_modelPath));
        var sourceLength = new FileInfo(_modelPath).Length;
        if (File.Exists(mirrored) && new FileInfo(mirrored).Length == sourceLength) return mirrored;

        File.Copy(_modelPath, mirrored, overwrite: true);
        return mirrored;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathNameW(string lpszLongPath, System.Text.StringBuilder lpszShortPath, uint cchBuffer);

    private static string? ShortPathOf(string path)
    {
        try
        {
            var buffer = new System.Text.StringBuilder(1024);
            var length = GetShortPathNameW(path, buffer, (uint)buffer.Capacity);
            return length > 0 && length < buffer.Capacity ? buffer.ToString() : null;
        }
        catch
        {
            return null;
        }
    }

    private StatelessExecutor EnsureExecutor()
    {
        if (_executor is not null) return _executor;

        // the CPU backend ships its native library under runtimes/<rid>/native (with AVX
        // variants in subfolders); point the loader there before the first native call
        EnsureNativeBesideApp();

        var parameters = new ModelParams(ResolveLoadPath())
        {
            ContextSize = (uint)_contextSize,
            GpuLayerCount = _gpuLayers,
        };

        if (_preferVulkan && _gpuLayers > 0)
        {
            // 0.30 hands device selection to llama.cpp via these names; without it the
            // Vulkan build loads but keeps every layer on the CPU
            parameters.Devices = ["Vulkan0"];
        }

        _weights = LLamaWeights.LoadFromFile(parameters);
        _executor = new StatelessExecutor(_weights, parameters);
        return _executor;
    }

    public void Dispose()
    {
        _executor = null;
        _weights?.Dispose();
        _weights = null;
        _gate.Dispose();
    }
}
