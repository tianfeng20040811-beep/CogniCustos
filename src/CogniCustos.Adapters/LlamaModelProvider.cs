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
        // 12-06: the first GPU run of a process may compile the Vulkan shaders (58 s the first time on the test laptop,
        // 1.8-6 s once the driver has them cached, also after a restart and from another folder). Until the first
        // token comes back the screen may say why it is slow; once one came, it never says it again in this run.
        var watchGpu = _preferVulkan && _gpuLayers > 0 && !_gpuAnswered;
        if (watchGpu) GpuPreparing = true;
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
                if (watchGpu && !_gpuAnswered)
                {
                    _gpuAnswered = true;
                    GpuPreparing = false;
                }

                if (!string.IsNullOrEmpty(token)) onText(token);
            }

            return builder.ToString().Trim();
        }
        finally
        {
            if (watchGpu) GpuPreparing = false;
            _gate.Release();
        }
    }

    /// <summary>12-06: true while the first GPU answer of this run is loading and has no token yet (it may be compiling shaders).</summary>
    public static bool GpuPreparing { get; private set; }

    private bool _gpuAnswered;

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

        // user test 12-06 (#22): the Vulkan set has no CPU backend, and llama.dll will not load without one. It only worked
        // when an earlier CPU run had left ggml-cpu.dll behind; a fresh install that starts on the GPU failed
        // ("The native library cannot be correctly loaded"). The CPU backend comes from the best CPU build.
        if (source == vulkan && !File.Exists(Path.Combine(vulkan, "ggml-cpu.dll")))
        {
            var cpu = Path.Combine(Directory.Exists(best) ? best : native, "ggml-cpu.dll");
            var target = Path.Combine(AppContext.BaseDirectory, "ggml-cpu.dll");
            if (File.Exists(cpu) && !File.Exists(target))
            {
                try { File.Copy(cpu, target); }
                catch (IOException) { /* in use: it is there already */ }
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
            // Vulkan build loads but keeps every layer on the CPU. User test 12-06 (#22): Vulkan0 is often the
            // integrated GPU (on the test laptop: Intel, with the RTX 4060 as Vulkan1), so the discrete one is chosen
            var (device, description) = PickVulkanDevice();
            parameters.Devices = [device];
            LastDevice = description;
        }

        try
        {
            _weights = LLamaWeights.LoadFromFile(parameters);
        }
        catch (Exception ex) when (IsNativeLoadFailure(ex))
        {
            // user test 12-06 (#23): a computer without the VC++ runtime (or with a broken copy) cannot load llama.dll;
            // say what it means in the student's words instead of a crash or an English loader message
            throw new InvalidOperationException(CogniCustos.Core.PromptLanguage.L(
                "内置模型的底层程序库加载不了，这台电脑可能缺少 Microsoft Visual C++ 运行库。发布包里本来带着这几个文件（msvcp140.dll、vcruntime140.dll 等），请确认解压时没有漏掉；也可以改用 Ollama 或云端模型。",
                "The built-in model's native library could not be loaded; this computer may be missing the Microsoft Visual C++ runtime. The package carries those files (msvcp140.dll, vcruntime140.dll and others), so check nothing was left out when unzipping; or use Ollama or a cloud model instead."), ex);
        }

        _executor = new StatelessExecutor(_weights, parameters);
        return _executor;
    }

    /// <summary>#22: the GPU the built-in model last ran on ("NVIDIA GeForce RTX 4060 Laptop GPU"); null until it ran on one.</summary>
    public static string? LastDevice { get; private set; }

    [System.Runtime.InteropServices.DllImport("ggml-base", CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
    private static extern IntPtr ggml_backend_dev_description(IntPtr device);

    /// <summary>#22: the Vulkan device to use: a discrete GPU before an integrated one; Vulkan0 when nothing can be told apart.</summary>
    private static (string Name, string Description) PickVulkanDevice()
    {
        var found = new List<(string Name, string Description)>();
        try
        {
            var count = (int)LLama.Native.NativeApi.ggml_backend_dev_count();
            for (var i = 0; i < count; i++)
            {
                var dev = LLama.Native.NativeApi.ggml_backend_dev_get((nuint)i);
                var name = System.Runtime.InteropServices.Marshal.PtrToStringAnsi(LLama.Native.NativeApi.ggml_backend_dev_name(dev)) ?? string.Empty;
                if (!name.StartsWith("Vulkan", StringComparison.OrdinalIgnoreCase)) continue;
                string description;
                try { description = System.Runtime.InteropServices.Marshal.PtrToStringAnsi(ggml_backend_dev_description(dev)) ?? name; }
                catch (Exception) { description = name; }
                found.Add((name, description));
            }
        }
        catch (Exception)
        {
            // the device list cannot be read: the first Vulkan device, as before
        }

        return ChooseDevice(found);
    }

    /// <summary>#22: the rule, apart from the native calls so it can be tested.</summary>
    public static (string Name, string Description) ChooseDevice(IReadOnlyList<(string Name, string Description)> devices)
    {
        if (devices.Count == 0) return ("Vulkan0", "Vulkan0");
        static int Score(string d)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(d, @"NVIDIA|GeForce|RTX|Quadro|Radeon\s*(RX|Pro)|\bArc\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return 2;
            if (System.Text.RegularExpressions.Regex.IsMatch(d, @"Intel|UHD|Iris|Graphics Controller|Radeon\(TM\) Graphics|Vega|llvmpipe|Basic Render", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return 0;
            return 1;
        }

        return devices.Select((d, i) => (d, i)).OrderByDescending(x => Score(x.d.Description)).ThenBy(x => x.i).First().d;
    }

    /// <summary>The native llama library (or one it needs) could not be loaded, as opposed to a bad model file.</summary>
    internal static bool IsNativeLoadFailure(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or TypeInitializationException) return true;
            if (e.GetType().Name == "RuntimeError" && e.Message.Contains("native library", StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    public void Dispose()
    {
        _executor = null;
        _weights?.Dispose();
        _weights = null;
        _gate.Dispose();
    }
}
