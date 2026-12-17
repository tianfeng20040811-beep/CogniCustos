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
public sealed class LlamaModelProvider : IStreamingModelProvider, IConstrainedModelProvider, IDisposable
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
    public string Backend => _preferVulkan && _gpuLayers > 0 && !VulkanMissing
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
    public Task<string> CompleteAsync(string system, string user, Action<string> onText, CancellationToken ct = default) =>
        InferAsync(system, user, MaxTokens, () => new LLama.Sampling.DefaultSamplingPipeline { Temperature = Temperature }, onText, ct);

    /// <summary>Design 22, step 9: the frame prefix is computed once and kept; each call forks it and adds only its own suffix.</summary>
    public bool CacheConstrainedPrefix { get; set; } = true;

    /// <summary>Design 22, step 9: the frame's own context size (prefix under 1000 tokens, suffix 350, answer 160).</summary>
    public const int FrameContext = 2048;

    private LLama.Batched.BatchedExecutor? _frameExecutor;
    private LLama.Batched.Conversation? _framePrefix;

    /// <summary>The text of the finished frame prefix; null while none is finished (design 40, 10.2-2). Written under the lock.</summary>
    private string? _framePrefixText;

    /// <summary>Design 40, 10.2-3: the prefix build that runs now (or ran last), and the text it builds.</summary>
    private Task? _prefixBuild;
    private string? _prefixBuilding;
    private readonly object _prefixLock = new();

    /// <summary>Design 40, 10.2-3: a prefix build is stopped only when the program closes, never by one sentence's time limit.</summary>
    private readonly CancellationTokenSource _life = new();

    /// <summary>A stand-in for the student's part when only the prefix is wanted (the prefix ends where the student's part starts).</summary>
    private const string WarmUpUser = "[warm-up]";

    /// <summary>Design 22, step 9: how the last constrained call went ("cached", "prefix built", "uncached"; null when it gave up), for the timing runs.</summary>
    public static string? LastFramePath { get; private set; }

    /// <summary>One Infer call decodes one batch; a prefix longer than a batch needs several (step 9).</summary>
    private static async Task InferAll(LLama.Batched.BatchedExecutor executor, CancellationToken ct)
    {
        do
        {
            var result = await executor.Infer(ct).ConfigureAwait(false);
            if (result != LLama.Native.DecodeResult.Ok) throw new InvalidOperationException("frame decode failed: " + result);
        }
        while (executor.BatchQueueCount > 0);
    }

    /// <summary>The prompt as the plain call would send it, cut where the student's part starts: everything before it is the same each time.</summary>
    private static (string Prefix, string Suffix) SplitPrompt(string system, string user)
    {
        var full = Wrap(system, user);
        var cut = full.LastIndexOf(user, StringComparison.Ordinal);
        if (cut <= 0) throw new InvalidOperationException("frame prompt has no user part");
        return (full[..cut], full[cut..]);
    }

    /// <summary>Design 22, R2: greedy sampling held to a GBNF grammar, at most <see cref="ConstrainedOutput.MaxTokens"/> tokens.</summary>
    public async Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
    {
        LastFramePath = null; // set once this call gets its answer: a call that gives up leaves none
        // design 40, 10.2-1: only the intent frame keeps a prefix. Any other constrained call goes the plain way with the grammar, with the
        // usual context size (a long text is not stopped by the frame's 2048), and leaves the frame's prefix alone
        if (!CacheConstrainedPrefix || !output.KeepPrefix)
        {
            LastFramePath = "uncached";
            return await InferAsync(system, user, output.MaxTokens,
                () => new LLama.Sampling.GreedySamplingPipeline { Grammar = new LLama.Sampling.Grammar(output.Gbnf, "root") }, static _ => { }, ct)
                .ConfigureAwait(false);
        }

        if (!IsAvailable)
            throw new FileNotFoundException(PromptLanguage.L("内置模型文件不存在", "The built-in model file does not exist"), _modelPath);

        var (prefixText, suffixText) = SplitPrompt(system, user);
        var path = "cached";
        while (true)
        {
            if (PrefixBuildFor(prefixText) is { } build)
            {
                // design 40, 10.2-3: this sentence may give up at its time limit; the build goes on and the next sentence finds it done
                path = "prefix built";
                await build.WaitAsync(ct).ConfigureAwait(false);
            }

            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                // another prefix took its place between the build and here (the prompt changed): build again
                if (_framePrefix is null || _frameExecutor is null || _framePrefixText != prefixText) continue;
                LastFramePath = path;
                var suffix = _frameExecutor.Context.Tokenize(suffixText, false, true);
                if (_framePrefix.TokenCount + suffix.Length + output.MaxTokens > FrameContext)
                    throw new PromptTooLongException(_framePrefix.TokenCount + suffix.Length + output.MaxTokens, FrameContext);

                using var turn = _framePrefix.Fork();
                turn.Prompt(suffix);
                await InferAll(_frameExecutor, ct).ConfigureAwait(false);
                using var sampler = new LLama.Sampling.GreedySamplingPipeline { Grammar = new LLama.Sampling.Grammar(output.Gbnf, "root") };
                var decoder = new StreamingTokenDecoder(Encoding.UTF8, _weights!);
                for (var i = 0; i < output.MaxTokens; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var token = sampler.Sample(_frameExecutor.Context.NativeHandle, turn.GetSampleIndex());
                    if (token.IsEndOfGeneration(_weights!.NativeHandle)) break;
                    decoder.Add(token);
                    turn.Prompt(token);
                    await InferAll(_frameExecutor, ct).ConfigureAwait(false);
                }

                return decoder.Read().Trim();
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    /// <summary>
    /// Design 40, 10.2-4: start computing the frame prefix for this system prompt in the background (the cursor entered the ask box).
    /// The task ends when the prefix is ready; cancelling <paramref name="ct"/> stops only the waiting, never the build.
    /// </summary>
    public Task WarmUpAsync(string system, ConstrainedOutput output, CancellationToken ct = default)
    {
        if (!CacheConstrainedPrefix || !output.KeepPrefix || !IsAvailable) return Task.CompletedTask;
        var (prefixText, _) = SplitPrompt(system, WarmUpUser);
        return PrefixBuildFor(prefixText)?.WaitAsync(ct) ?? Task.CompletedTask;
    }

    /// <summary>Null when the frame prefix for <paramref name="prefixText"/> is ready; otherwise the build that makes it (started when none runs for it).</summary>
    private Task? PrefixBuildFor(string prefixText)
    {
        lock (_prefixLock)
        {
            if (_framePrefixText == prefixText) return null;
            if (_prefixBuild is { IsCompleted: false } && _prefixBuilding == prefixText) return _prefixBuild;
            _prefixBuilding = prefixText;
            _prefixBuild = Task.Run(() => BuildPrefixAsync(prefixText));
            return _prefixBuild;
        }
    }

    /// <summary>
    /// Design 40, 10.2-2 and -3: the frame prefix, computed under the gate. The old text is forgotten before anything is rebuilt, so a build
    /// stopped half-way is never taken for a finished one; only the program closing stops a build, never one sentence's time limit.
    /// </summary>
    private async Task BuildPrefixAsync(string prefixText)
    {
        var life = _life.Token;
        await _gate.WaitAsync(life).ConfigureAwait(false);
        try
        {
            if (_framePrefixText == prefixText) return; // an earlier build made it meanwhile
            lock (_prefixLock) _framePrefixText = null;
            EnsureExecutor();
            _framePrefix?.Dispose();
            _framePrefix = null;
            _frameExecutor?.Dispose();
            _frameExecutor = null;
            var executor = new LLama.Batched.BatchedExecutor(_weights!, new ModelParams(_modelPath) { ContextSize = FrameContext });
            _frameExecutor = executor;
            var prefix = executor.Create();
            _framePrefix = prefix;
            prefix.Prompt(executor.Context.Tokenize(prefixText, true, true));
            await InferAll(executor, life).ConfigureAwait(false);
            lock (_prefixLock) _framePrefixText = prefixText;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string> InferAsync(string system, string user, int maxTokens, Func<LLama.Sampling.ISamplingPipeline> sampling,
        Action<string> onText, CancellationToken ct)
    {
        // a failure is an exception, never an answer: a sentence returned here would be shown, or kept as a summary (T7)
        if (!IsAvailable)
            throw new FileNotFoundException(PromptLanguage.L("内置模型文件不存在", "The built-in model file does not exist"), _modelPath);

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
            if (tokens + maxTokens > _contextSize) throw new PromptTooLongException(tokens + maxTokens, _contextSize);

            var parameters = new InferenceParams
            {
                MaxTokens = maxTokens,
                AntiPrompts = ["<|im_end|>", "<|endoftext|>"],
                SamplingPipeline = sampling(),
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
    /// Review S1/S4: the native set beside the exe. The CPU build is picked by the instruction sets this CPU has
    /// (avx512, avx2, avx, noavx), so a CPU without AVX2 no longer crashes at the first question. The Vulkan set is used
    /// only when vulkan-1.dll loads; its CPU backend (ggml-cpu.dll) comes from the same CPU build. The set copied is
    /// recorded in native-set.txt beside the exe, and every file is overwritten whenever the wanted set differs, so
    /// turning acceleration off really goes back to the CPU build.
    /// </summary>
    private void EnsureNativeBesideApp()
    {
        var native = Path.Combine(AppContext.BaseDirectory, "runtimes",
            RuntimeInformation.RuntimeIdentifier, "native");
        if (!Directory.Exists(native))
        {
            // no native folders to choose from (a development layout): the loader's own pick, as before
            LastNativeSet = _preferVulkan && _gpuLayers > 0 ? "vulkan-default" : "default";
            return;
        }

        var cpuName = CpuBuild(native);
        var cpu = cpuName.Length == 0 ? native : Path.Combine(native, cpuName);
        var vulkan = Path.Combine(native, "vulkan");
        var wantVulkan = _preferVulkan && _gpuLayers > 0 && Directory.Exists(vulkan);
        VulkanMissing = false;
        if (wantVulkan && !VulkanLoads())
        {
            wantVulkan = false;
            VulkanMissing = true;
        }

        var wanted = wantVulkan ? "vulkan+" + cpuName : (cpuName.Length == 0 ? "native" : cpuName);
        LastNativeSet = wanted;
        var marker = Path.Combine(AppContext.BaseDirectory, "native-set.txt");
        string? recorded = null;
        try { recorded = File.Exists(marker) ? File.ReadAllText(marker).Trim() : null; }
        catch (IOException) { }

        var same = recorded == wanted;
        var files = new List<string>();
        if (wantVulkan)
        {
            files.AddRange(Directory.EnumerateFiles(vulkan));
            // the Vulkan set has no CPU backend, and llama.dll will not load without one (#22): take it from this CPU's build
            if (!File.Exists(Path.Combine(vulkan, "ggml-cpu.dll")) && File.Exists(Path.Combine(cpu, "ggml-cpu.dll")))
                files.Add(Path.Combine(cpu, "ggml-cpu.dll"));
        }
        else
        {
            files.AddRange(Directory.EnumerateFiles(cpu).Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)));
        }

        var allCopied = true;
        foreach (var file in files)
        {
            var target = Path.Combine(AppContext.BaseDirectory, Path.GetFileName(file));
            if (same && File.Exists(target)) continue;
            try
            {
                File.Copy(file, target, overwrite: true);
            }
            catch (IOException)
            {
                // another process is using the file; the loader keeps the previous copy, and the next start tries again
                allCopied = false;
            }
            catch (UnauthorizedAccessException)
            {
                allCopied = false;
            }
        }

        if (allCopied && !same)
        {
            try { File.WriteAllText(marker, wanted); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Review A2: the native set that was put beside the program is the Vulkan one.</summary>
    public static bool UsesVulkanSet(string? nativeSet) => nativeSet?.StartsWith("vulkan", StringComparison.Ordinal) == true;

    /// <summary>Which native set the last load used ("avx2", "vulkan+avx2", "noavx"); null before the first load.</summary>
    public static string? LastNativeSet { get; private set; }

    /// <summary>Review S4: acceleration was on, but this computer has no Vulkan driver, so the CPU build was used.</summary>
    public static bool VulkanMissing { get; private set; }

    /// <summary>Review S1: the best CPU build this processor can run, among the folders the package ships.</summary>
    internal static string CpuBuild(string native) =>
        CpuBuild(native, System.Runtime.Intrinsics.X86.Avx512F.IsSupported, System.Runtime.Intrinsics.X86.Avx2.IsSupported,
            System.Runtime.Intrinsics.X86.Avx.IsSupported);

    /// <summary>The rule apart from the processor, so it can be tested: the first shipped folder this CPU can run; "" for the base folder.</summary>
    public static string CpuBuild(string native, bool avx512, bool avx2, bool avx)
    {
        var order = new List<string>();
        if (avx512) order.Add("avx512");
        if (avx2) order.Add("avx2");
        if (avx) order.Add("avx");
        order.Add("noavx");
        foreach (var name in order)
            if (Directory.Exists(Path.Combine(native, name)) && File.Exists(Path.Combine(native, name, "llama.dll"))) return name;
        return string.Empty;
    }

    /// <summary>Design 24, R4g: the environment check's Vulkan row (the loader opens or not).</summary>
    public static bool ProbeVulkan()
    {
        try
        {
            return VulkanLoads();
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Design 24, R4g: where a copy of the model would go when the app folder's path is not plain English; null when
    /// no candidate works. No folder is created and nothing is copied.
    /// </summary>
    public static string? ProbeMirror() =>
        PickMirrorDir(MirrorCandidates(), dir => Directory.Exists(dir) ? ShortPathOf(dir) : null);

    /// <summary>Review S4: the Vulkan loader is part of the graphics driver; without it the Vulkan build cannot start.</summary>
    private static bool VulkanLoads()
    {
        if (!NativeLibrary.TryLoad("vulkan-1.dll", out var handle)) return false;
        NativeLibrary.Free(handle);
        return true;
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

        // review S8 (12-06): with a Chinese Windows user name the per-user folder is not ASCII either; the mirror
        // goes to the first folder whose path (or short path) is plain ASCII
        var asciiDir = PickMirrorDir(MirrorCandidates(), dir =>
        {
            try { Directory.CreateDirectory(dir); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
            return ShortPathOf(dir);
        }) ?? throw new InvalidOperationException(PromptLanguage.L(
            "模型文件所在的文件夹路径里有中文，内置模型读不了；也找不到一个纯英文路径的文件夹来放一份副本。请把程序解压到只有英文字母的文件夹（例如 D:\\CogniCustos）再试。",
            "The model file's folder path has non-English characters, which the built-in model cannot read, and no folder with a plain English path was found for a copy. Unzip the app into a folder whose path has only English letters (for example D:\\CogniCustos) and try again."));
        Directory.CreateDirectory(asciiDir);

        var mirrored = Path.Combine(asciiDir, Path.GetFileName(_modelPath));
        var sourceLength = new FileInfo(_modelPath).Length;
        if (File.Exists(mirrored) && new FileInfo(mirrored).Length == sourceLength) return mirrored;

        // the copy is about a gigabyte: say where it goes (the log and the model status show it)
        MirrorNotice = PromptLanguage.L(
            $"程序文件夹的路径里有中文，内置模型第一次使用前要把模型复制一份到 {asciiDir}（约 {sourceLength / (1024 * 1024)} MB），之后不再复制。",
            $"The app folder's path has non-English characters, so before its first use the built-in model is copied once to {asciiDir} (about {sourceLength / (1024 * 1024)} MB).");
        var partial = mirrored + ".part";
        File.Copy(_modelPath, partial, overwrite: true);
        File.Move(partial, mirrored, overwrite: true);
        return mirrored;
    }

    /// <summary>Review S8: set when the model had to be copied to a plain-ASCII folder; null otherwise.</summary>
    public static string? MirrorNotice { get; private set; }

    /// <summary>
    /// Review S8 (12-07): said at start-up, before any copy: the model at <paramref name="modelPath"/> will be copied once
    /// to a plain-ASCII folder before its first answer (its path is not ASCII, has no ASCII short path, and no
    /// copy is there yet). Null when nothing will be copied.
    /// </summary>
    public static string? MirrorPlan(string modelPath)
    {
        try
        {
            if (string.IsNullOrEmpty(modelPath) || modelPath.All(c => c < 128) || !File.Exists(modelPath)) return null;
            if (ShortPathOf(modelPath) is { Length: > 0 } alias && alias.All(c => c < 128)) return null;
            var length = new FileInfo(modelPath).Length;
            foreach (var dir in MirrorCandidates())
            {
                var copy = Path.Combine(dir, Path.GetFileName(modelPath));
                if (File.Exists(copy) && new FileInfo(copy).Length == length) return null;
            }

            var target = PickMirrorDir(MirrorCandidates(), dir => Directory.Exists(dir) ? ShortPathOf(dir) : null)
                         ?? MirrorCandidates().FirstOrDefault(d => d.All(c => c < 128)) ?? "C:\\CogniCustos-models";
            return PromptLanguage.L(
                $"程序所在文件夹的路径里有中文，内置模型读不了这样的路径。第一次提问前，程序会把模型复制一份到 {target}（约 {length / (1024 * 1024)} MB），这一次会多等一两分钟，以后不再复制。想避免复制，可以把程序解压到只有英文字母的文件夹（例如 D:\\CogniCustos）。",
                $"The app folder's path has non-English characters, which the built-in model cannot read. Before the first question the app copies the model once to {target} (about {length / (1024 * 1024)} MB); that first answer takes a minute or two longer, later ones do not. To avoid the copy, unzip the app into a folder whose path has only English letters (for example D:\\CogniCustos).");
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Where a mirror may go, in order: the per-user folder, ProgramData, then the system drive.</summary>
    private static IEnumerable<string> MirrorCandidates()
    {
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CogniCustos", "models");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CogniCustos", "models");
        var drive = Path.GetPathRoot(Environment.SystemDirectory);
        if (!string.IsNullOrEmpty(drive)) yield return Path.Combine(drive, "CogniCustos-models");
    }

    /// <summary>
    /// Review S8: the first candidate folder whose path is plain ASCII, or whose short (8.3) path is; null when none is.
    /// <paramref name="shortPath"/> creates the folder and gives its short path (null when it cannot).
    /// </summary>
    public static string? PickMirrorDir(IEnumerable<string> candidates, Func<string, string?> shortPath)
    {
        foreach (var dir in candidates)
        {
            if (string.IsNullOrEmpty(dir)) continue;
            if (dir.All(c => c < 128)) return dir;
            var alias = shortPath(dir);
            if (!string.IsNullOrEmpty(alias) && alias.All(c => c < 128)) return alias;
        }

        return null;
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
            // review A2 (12-07): with the CPU set loaded (no usable Vulkan) no layer goes to a GPU and no device is named
            GpuLayerCount = UsesVulkanSet(LastNativeSet) ? _gpuLayers : 0,
        };

        (string Name, string Description)? chosenVulkan = null;
        if (_preferVulkan && _gpuLayers > 0 && UsesVulkanSet(LastNativeSet))
        {
            // 0.30 hands device selection to llama.cpp via these names; without it the
            // Vulkan build loads but keeps every layer on the CPU. User test 12-06 (#22): Vulkan0 is often the
            // integrated GPU (on the test laptop: Intel, with the RTX 4060 as Vulkan1), so the discrete one is chosen
            var (device, description) = PickVulkanDevice();
            parameters.Devices = [device];
            LastDevice = description;
            chosenVulkan = (device, description);
        }

        try
        {
            _weights = LLamaWeights.LoadFromFile(parameters);
            // design 29, R20: the speech model may follow onto this GPU when it is a discrete one
            if (chosenVulkan is { } loaded) LastVulkanDevice = loaded;
        }
        catch (Exception ex) when (IsNativeLoadFailure(ex) && LastNativeSet?.StartsWith("vulkan", StringComparison.Ordinal) == true)
        {
            // review S4: the GPU set did not load; say it is the graphics side, not the VC++ runtime
            throw new InvalidOperationException(CogniCustos.Core.PromptLanguage.L(
                "内置模型的显卡加速（Vulkan）在这台电脑上启动不了，可能是显卡驱动太旧或不支持。请在设置的「模型配置」里关掉硬件加速，改用 CPU 运行，然后重新打开程序。",
                "The built-in model's graphics acceleration (Vulkan) could not start on this computer; the graphics driver may be too old or not support it. Turn hardware acceleration off under Settings › Model Configuration to run on the CPU, then restart the app."), ex);
        }
        catch (Exception ex) when (ex.GetType().Name.Contains("UnknownDevice", StringComparison.Ordinal))
        {
            // review A2: a device name the loaded build does not know; say it in the student's words
            throw new InvalidOperationException(CogniCustos.Core.PromptLanguage.L(
                "内置模型找不到可用的显卡。请在设置的「模型配置」里关掉硬件加速，改用 CPU 运行。",
                "The built-in model found no graphics card it can use. Turn hardware acceleration off under Settings › Model Configuration to run on the CPU."), ex);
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

    /// <summary>Design 29, R20: the Vulkan device the built-in model loaded on in this run ("Vulkan1", its description); null until then.</summary>
    public static (string Name, string Description)? LastVulkanDevice { get; private set; }

    private const string DiscretePattern = @"NVIDIA|GeForce|RTX|Quadro|Radeon\s*(RX|Pro)|\bArc(?:\(TM\))?\s+[AB]\d{3}";

    /// <summary>Design 29, R20: the description names a discrete GPU (the rule ChooseDevice gives 2 points).</summary>
    public static bool IsDiscrete(string description) =>
        System.Text.RegularExpressions.Regex.IsMatch(description, DiscretePattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);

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
            if (IsDiscrete(d)) return 2;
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
        // design 40, 10.2-3: closing the program is the one thing that stops a prefix build; let it stop before the model is freed
        _life.Cancel();
        var stopped = true;
        try { stopped = _prefixBuild?.Wait(TimeSpan.FromSeconds(10)) ?? true; }
        catch (AggregateException) { /* cancelled or failed: it has let go of the model */ }
        if (!stopped) return; // still decoding: the process exit frees the native objects, not this call under the build's feet

        _executor = null;
        _framePrefix?.Dispose();
        _frameExecutor?.Dispose();
        _weights?.Dispose();
        _weights = null;
        _gate.Dispose();
        _life.Dispose();
    }
}
