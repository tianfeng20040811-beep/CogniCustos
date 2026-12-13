using System.Diagnostics;
using System.Text;
using CogniCustos.Contracts;
using CogniCustos.Core;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace CogniCustos.Adapters;

/// <summary>
/// Design 29, R1–R5 and R12–R18: the local Whisper model (Whisper.net, in process). P1 has the small model on the
/// processor only. The model loads on the first use and stays until the program exits. A missing file, a failed load
/// or a failed first recognition makes it unavailable for this run, so <see cref="VoiceInput"/> answers with the
/// Windows engine and the settings row says why (T8, T9). Recorded sound and recognised text are never logged.
/// </summary>
public sealed class WhisperSpeechRecognizer : ISpeechRecognizer, IDisposable
{
    private readonly string? _modelsRoot;
    private readonly string? _appDir;
    private readonly Func<IAudioSource>? _microphone;
    private readonly object _loadGate = new();
    private WhisperFactory? _factory;
    private string? _failure;
    private bool _recognisedOnce;
    private SpeechOptions _options = SpeechOptions.Default;
    private readonly Func<SpeechGpu?>? _gpu;
    private SpeechGpu? _onGpu;
    private string? _gpuFailure;

    /// <param name="gpu">Design 29, R20 (P2): the discrete GPU in use, or null; turbo runs there when its file is here.</param>
    public WhisperSpeechRecognizer(string? modelsRoot, string? appDir, Func<IAudioSource>? microphone = null, string? modelPath = null,
        Func<SpeechGpu?>? gpu = null)
    {
        _modelsRoot = modelsRoot;
        _appDir = appDir;
        _microphone = microphone;
        _gpu = gpu;
        var found = SpeechModelCatalog.Locate(SpeechModelCatalog.Small, modelsRoot, appDir, out var expected);
        ModelPath = modelPath is not null ? (File.Exists(modelPath) ? modelPath : null) : found;
        ExpectedPath = modelPath ?? expected;
    }

    /// <summary>R3: turbo while it runs (or will run) on the GPU, otherwise small.</summary>
    public LocalModelChoice Choice => Gpu is not null ? SpeechModelCatalog.Turbo : SpeechModelCatalog.Small;
    public string Id => "model:" + Choice.Id;
    public string Engine => Choice.Name;

    /// <summary>The turbo file (P2), never taken from COGNI_ASR_MODEL.</summary>
    public string? TurboPath => SpeechModelCatalog.Locate(SpeechModelCatalog.Turbo, _modelsRoot, _appDir, out _, variable: string.Empty);

    /// <summary>
    /// R20/R21: the GPU turbo runs on: the one it loaded on, or before the first load the one it would take. Null after a
    /// GPU failure, without the turbo file, or without a discrete GPU in use.
    /// </summary>
    private SpeechGpu? Gpu
    {
        get
        {
            if (_onGpu is not null) return _onGpu;
            if (_factory is not null || _gpuFailure is not null || TurboPath is null) return null;
            try
            {
                return _gpu?.Invoke();
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    /// <summary>The file found (R2), else null.</summary>
    public string? ModelPath { get; }

    /// <summary>Where it was looked for last (T8).</summary>
    public string ExpectedPath { get; }

    public bool IsAvailable => _failure is null && (Gpu is not null || (ModelPath is not null && File.Exists(ModelPath)));

    /// <summary>T6 on the GPU; T5 (or T7 when turbo waits, or the GPU failure) on the processor; T8 or T9 otherwise.</summary>
    public string Detail
    {
        get
        {
            if (_failure is { } why) return SpeechMessages.CannotLoad(why);
            if (Gpu is { } gpu) return SpeechMessages.OnGpu(gpu.Name);
            if (ModelPath is null || !File.Exists(ModelPath)) return SpeechMessages.NotFound(ExpectedPath);
            if (_gpuFailure is { } gpuWhy) return SpeechMessages.GpuFailed(gpuWhy);
            return TurboPath is not null ? SpeechMessages.TurboIdle : SpeechMessages.Ready;
        }
    }

    /// <summary>R21: why turbo is not on the GPU after it tried; null otherwise.</summary>
    public string? GpuFailure => _gpuFailure;

    /// <summary>The reason it fell back, for the settings row; null while it works.</summary>
    public string? Failure => _failure;

    public void Configure(SpeechOptions options) => _options = options;

    /// <summary>R4: loaded on first use, processor only in P1. Null and <see cref="Failure"/> set when it cannot load.</summary>
    private WhisperFactory? Factory()
    {
        lock (_loadGate)
        {
            if (_factory is not null || _failure is not null) return _factory;
            // R3/R20 (P2): turbo on the discrete GPU the built-in model uses; R21: any failure there means small on the processor
            if (Gpu is { } gpu && TurboPath is { } turbo)
            {
                try
                {
                    RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu];
                    _factory = WhisperFactory.FromPath(turbo, new WhisperFactoryOptions { UseGpu = true, GpuDevice = gpu.Index });
                    // 12-10 check 1: with the Vulkan library missing, Whisper.net quietly takes the processor one; turbo
                    // there is slow, so it counts as a GPU failure and small answers
                    if (RuntimeOptions.LoadedLibrary is { } loaded && loaded != RuntimeLibrary.Vulkan)
                    {
                        try { _factory.Dispose(); } catch (Exception) { }
                        _factory = null;
                        throw new InvalidOperationException(SpeechMessages.NoGpuLibrary);
                    }

                    _onGpu = gpu;
                    return _factory;
                }
                catch (Exception ex)
                {
                    _gpuFailure = ex.Message;
                }
            }

            if (ModelPath is null) return null;
            try
            {
                // the library order is set once per run: after a GPU attempt the loaded library also runs on the processor
                if (_gpuFailure is null) RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu];
                _factory = WhisperFactory.FromPath(ModelPath, new WhisperFactoryOptions { UseGpu = false });
            }
            catch (Exception ex)
            {
                _failure = ex.Message;
            }

            return _factory;
        }
    }

    /// <summary>
    /// One segment (16 kHz mono) into text. <paramref name="language"/> "zh" or "en" fixes the language; null follows the
    /// options (auto detects). Returns the cleaned text and the language it came out in.
    /// </summary>
    public async Task<SpeechSegmentText> TranscribeAsync(float[] samples, string? language, CancellationToken ct = default)
    {
        var factory = Factory() ?? throw new InvalidOperationException(_failure ?? "no speech model");
        try
        {
            var wanted = language ?? SpeechLanguages.Of(_options.Language);
            var onGpu = _onGpu is not null;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var first = await RunAsync(factory, samples, wanted, ct).ConfigureAwait(false);
            timer.Stop();
            // 12-10 guard: a GPU sentence slower than 6 s and 1.5 x its length means the GPU is not really used; this
            // sentence's words are kept, the rest of the run is small on the processor (no switching back)
            var audio = samples.Length / (double)SpeechGate.SampleRate;
            if (onGpu && SpeechGpuGuard.TooSlow(timer.Elapsed, audio))
                SmallAfterGpuFailure(SpeechMessages.GpuSlow(timer.Elapsed.TotalSeconds, audio));
            // R14: a detected language other than Chinese or English: once more in the interface language
            if (wanted == SpeechLanguages.Auto && first.Language is not (SpeechLanguages.Chinese or SpeechLanguages.English))
            {
                var ui = _options.UiCulture.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? SpeechLanguages.Chinese : SpeechLanguages.English;
                first = await RunAsync(factory, samples, ui, ct).ConfigureAwait(false);
            }

            _recognisedOnce = true;
            return first;
        }
        catch (Exception ex) when (!_recognisedOnce && _onGpu is not null && ex is not OperationCanceledException)
        {
            // R21: turbo failed on the GPU at its first segment: small on the processor, once more
            SmallAfterGpuFailure(ex.Message);
            return await TranscribeAsync(samples, language, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!_recognisedOnce && ex is not OperationCanceledException)
        {
            _failure = ex.Message; // R5: the first recognition failed; Windows answers for the rest of this run
            throw;
        }
    }

    private void SmallAfterGpuFailure(string reason)
    {
        lock (_loadGate)
        {
            _gpuFailure = reason;
            _onGpu = null;
            try { _factory?.Dispose(); } catch (Exception) { }
            _factory = null;
        }
    }

    private async Task<SpeechSegmentText> RunAsync(WhisperFactory factory, float[] samples, string language, CancellationToken ct)
    {
        var builder = factory.CreateBuilder()
            .WithNoContext()
            .WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 2, 8));
        var turbo = _onGpu is not null;
        // R13: the shorter window only for small; turbo on the GPU repeats sentences with it
        if (!turbo && samples.Length <= SpeechGate.SampleRate * 12) builder = builder.WithAudioContextSize(768);
        builder = language == SpeechLanguages.Auto ? builder.WithLanguageDetection() : builder.WithLanguage(language);
        var prompt = SpeechPrompt.Build(_options with { Language = language }, turbo);
        if (prompt.Length > 0) builder = builder.WithPrompt(prompt);
        await using var processor = builder.Build();
        var text = new StringBuilder();
        string? detected = null;
        await foreach (var segment in processor.ProcessAsync(samples, ct).ConfigureAwait(false))
        {
            detected ??= segment.Language;
            var part = SpeechText.Clean(segment.Text);
            if (part.Length == 0) continue;
            if (text.Length > 0 && NeedsSpace(text[^1], part[0])) text.Append(' ');
            text.Append(part);
        }

        var said = language == SpeechLanguages.Auto ? detected ?? string.Empty : language;
        var cleaned = SpeechText.Clean(text.ToString());
        // 12-10 ruling: Chinese segments in Simplified characters; English and digits are left alone
        if (SpeechText.IsChinese(cleaned, said)) cleaned = ToSimplified(cleaned);
        return new SpeechSegmentText(cleaned, said);
    }

    private const uint LcmapSimplifiedChinese = 0x02000000;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern int LCMapStringEx(string locale, uint flags, string source, int sourceLength, char[]? destination, int destinationLength,
        IntPtr version, IntPtr reserved, IntPtr sortHandle);

    /// <summary>Traditional to Simplified characters with Windows' own mapping (LCMapStringEx); unchanged when it fails.</summary>
    public static string ToSimplified(string text)
    {
        if (text.Length == 0 || !OperatingSystem.IsWindows()) return text;
        try
        {
            var size = LCMapStringEx("zh-CN", LcmapSimplifiedChinese, text, text.Length, null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (size <= 0) return text;
            var buffer = new char[size];
            var written = LCMapStringEx("zh-CN", LcmapSimplifiedChinese, text, text.Length, buffer, size, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            return written > 0 ? new string(buffer, 0, written) : text;
        }
        catch (Exception)
        {
            return text; // no such function: keep what the model wrote
        }
    }

    private static bool NeedsSpace(char before, char after) => before < 0x2E80 && after < 0x2E80 && !char.IsWhiteSpace(before);

    public async Task<DictationResult> DictateAsync(string culture, DictationLimits limits, Action<string> phrase, CancellationToken ct = default)
    {
        if (!IsAvailable) return new DictationResult(DictationEnd.Failed, Detail);
        if (_microphone is null || !MicrophoneCapture.HasDevice) return new DictationResult(DictationEnd.Failed, SpeechMessages.NoMicrophone);
        if (Factory() is null) return new DictationResult(DictationEnd.Failed, Detail);
        using var source = _microphone();
        // R14 (12-10 ruling): only the first segment detects; the rest keep its language
        string? language = null;
        try
        {
            var outcome = await SpeechDictation.RunAsync(source, async (samples, token) =>
            {
                var said = await TranscribeAsync(samples, language, token).ConfigureAwait(false);
                if (language is null && said.Language is SpeechLanguages.Chinese or SpeechLanguages.English) language = said.Language;
                return said.Text;
            }, limits, phrase, ct).ConfigureAwait(false);
            return outcome.Result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // R6: the device would not open
            return new DictationResult(DictationEnd.Failed, SpeechMessages.CannotOpen(ex.Message));
        }
    }

    /// <summary>One utterance: a dictation whose phrases are joined.</summary>
    public async Task<SpeechResult> ListenAsync(string culture, TimeSpan timeout, CancellationToken ct = default)
    {
        var watch = Stopwatch.StartNew();
        var said = new List<string>();
        var limits = DictationLimits.Default with { NoSoundAtStart = timeout };
        var result = await DictateAsync(culture, limits, said.Add, ct).ConfigureAwait(false);
        return said.Count > 0
            ? SpeechResult.Said(string.Join(" ", said), watch.ElapsedMilliseconds, Id)
            : SpeechResult.Fail(result.Error.Length > 0 ? result.Error : result.End.ToString(), Id);
    }

    public void Dispose()
    {
        lock (_loadGate)
        {
            _factory?.Dispose();
            _factory = null;
        }
    }
}
