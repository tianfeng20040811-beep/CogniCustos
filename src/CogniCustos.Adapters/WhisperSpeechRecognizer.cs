using System.Diagnostics;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Adapters;

/// <summary>
/// Design 29, R1–R5 and R12–R18: the local Whisper model (Whisper.net, in process). The model loads on the first use and
/// stays until another one is wanted (design 50, C5) or the program exits. A missing file, a failed load or a failed first
/// recognition makes it unavailable, so <see cref="VoiceInput"/> answers with the Windows engine and the settings row says
/// why (T8, T9). Recorded sound and recognised text are never logged.
/// </summary>
/// <remarks>
/// C5: every press of the microphone looks again at which model is wanted: turbo when its file is here and a discrete GPU is
/// in use, else small. So a download that ended, a file that was deleted and hardware acceleration turned on or off all count
/// from the next press, without restarting. Whoever is recognising keeps the model it began with; that one is let go when it
/// has finished.
/// </remarks>
public sealed class WhisperSpeechRecognizer : ISpeechRecognizer, IDisposable
{
    private readonly string? _modelsRoot;
    private readonly string? _appDir;
    private readonly Func<IAudioSource>? _microphone;
    private readonly object _loadGate = new();
    private readonly ISpeechRuntime _runtime;
    private readonly TimeProvider _clock;
    private readonly Func<SpeechGpu?>? _gpu;
    private readonly Func<bool>? _gpuLater;
    private readonly string? _givenPath;
    private Held? _held;
    private volatile string? _failure;
    private volatile string? _gpuFailure;
    private SpeechOptions _options = SpeechOptions.Default;

    /// <summary>A loaded model, how many are using it, and whether it goes when they have finished.</summary>
    private sealed class Held(ISpeechEngine engine, SpeechGpu? gpu)
    {
        public ISpeechEngine Engine { get; } = engine;
        public SpeechGpu? Gpu { get; } = gpu;
        public int Users { get; set; }
        public bool LetGo { get; set; }

        /// <summary>R5 and R21: it has recognised something, so a later failure is that sentence's and not the model's.</summary>
        public bool Worked { get; set; }
    }

    /// <param name="gpu">Design 29, R20 (P2): the discrete GPU in use, or null; turbo runs there when its file is here.</param>
    /// <param name="gpuLater">Design 50, C5: a discrete GPU may come into use later in this run (asked when small is loaded).</param>
    /// <param name="runtime">Stands in for Whisper.net in the self-tests, as <paramref name="clock"/> does for the time.</param>
    public WhisperSpeechRecognizer(string? modelsRoot, string? appDir, Func<IAudioSource>? microphone = null, string? modelPath = null,
        Func<SpeechGpu?>? gpu = null, Func<bool>? gpuLater = null, ISpeechRuntime? runtime = null, TimeProvider? clock = null)
    {
        _modelsRoot = modelsRoot;
        _appDir = appDir;
        _microphone = microphone;
        _gpu = gpu;
        _gpuLater = gpuLater;
        _givenPath = modelPath;
        _runtime = runtime ?? WhisperRuntime.Instance;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>R3: what the next press uses: turbo on the GPU, otherwise small.</summary>
    public LocalModelChoice Choice => Gpu is not null ? SpeechModelCatalog.Turbo : SpeechModelCatalog.Small;
    public string Id => "model:" + Choice.Id;
    public string Engine => Choice.Name;

    /// <summary>The turbo file (P2), never taken from COGNI_ASR_MODEL.</summary>
    public string? TurboPath => SpeechModelCatalog.Locate(SpeechModelCatalog.Turbo, _modelsRoot, _appDir, out _, variable: string.Empty);

    /// <summary>
    /// R20/R21: the GPU turbo runs on at the next press. Null after a GPU failure, without the turbo file, without a discrete
    /// GPU in use, or when the library of this run cannot use one.
    /// </summary>
    private SpeechGpu? Gpu => _gpuFailure is null && !_runtime.ProcessorOnly && TurboPath is not null ? GpuInUse() : null;

    private SpeechGpu? GpuInUse()
    {
        try
        {
            return _gpu?.Invoke();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The file found (R2), else null. Design 60, R4: looked up each time, like <see cref="TurboPath"/>, so a model downloaded
    /// after start is used without restarting; a path given to the constructor still wins.
    /// </summary>
    public string? ModelPath => _givenPath is not null
        ? (File.Exists(_givenPath) ? _givenPath : null)
        : SpeechModelCatalog.Locate(SpeechModelCatalog.Small, _modelsRoot, _appDir, out _);

    /// <summary>Where it was looked for last (T8).</summary>
    public string ExpectedPath
    {
        get
        {
            if (_givenPath is not null) return _givenPath;
            SpeechModelCatalog.Locate(SpeechModelCatalog.Small, _modelsRoot, _appDir, out var expected);
            return expected;
        }
    }

    /// <summary>
    /// Design 60, R4 and design 50, C5: called after a download and when the local model is chosen in Settings. A load failure
    /// remembered from before is forgotten, so the next press of the microphone loads again; so is a GPU failure when it was
    /// turbo that came in. A dictation running now keeps what it has.
    /// </summary>
    public void Reload(LocalModelChoice? downloaded = null)
    {
        _failure = null;
        if (downloaded == SpeechModelCatalog.Turbo) _gpuFailure = null;
    }

    public bool IsAvailable => _failure is null && (Gpu is not null || (ModelPath is not null && File.Exists(ModelPath)));

    /// <summary>T6 on the GPU; T5 (or T7 when turbo waits, or the GPU failure) on the processor; T8 or T9 otherwise.</summary>
    public string Detail
    {
        get
        {
            if (_failure is { } why) return SpeechMessages.CannotLoad(why);
            if (Gpu is { } gpu) return SpeechMessages.OnGpu(gpu.Name);
            // design 60, V1: not downloaded; a file named on purpose still names its path (T8)
            if (ModelPath is null || !File.Exists(ModelPath)) return _givenPath is not null ? SpeechMessages.NotFound(_givenPath) : SpeechMessages.NotDownloaded;
            if (_gpuFailure is { } gpuWhy) return SpeechMessages.GpuFailed(gpuWhy);
            if (TurboPath is null) return SpeechMessages.Ready;
            return _runtime.ProcessorOnly && GpuInUse() is not null ? SpeechMessages.TurboNextStart : SpeechMessages.TurboIdle;
        }
    }

    /// <summary>R21: why turbo is not on the GPU after it tried; null otherwise.</summary>
    public string? GpuFailure => _gpuFailure;

    /// <summary>The reason it fell back, for the settings row; null while it works.</summary>
    public string? Failure => _failure;

    public void Configure(SpeechOptions options) => _options = options;

    /// <summary>
    /// Design 50, C5: a press of the microphone begins, so the model that is wanted now is the one it gets. The other one goes
    /// at once, or when whoever is using it has finished.
    /// </summary>
    public void Renew()
    {
        lock (_loadGate)
        {
            if (_held is { } held && held.Gpu?.Index != Gpu?.Index) LetGo(held);
        }
    }

    /// <summary>R4: the loaded model, loaded on first use; null when there is none or it cannot load. Each one taken is given back.</summary>
    private Held? Take()
    {
        lock (_loadGate)
        {
            if (_held is null && _failure is null) _held = Load();
            if (_held is { } held) held.Users++;
            return _held;
        }
    }

    private void Give(Held held)
    {
        lock (_loadGate)
        {
            held.Users--;
            if (held is { LetGo: true, Users: 0 }) Close(held);
        }
    }

    private void LetGo(Held held)
    {
        lock (_loadGate)
        {
            if (_held == held) _held = null;
            if (held.LetGo) return;
            held.LetGo = true;
            if (held.Users == 0) Close(held);
        }
    }

    private static void Close(Held held)
    {
        try { held.Engine.Dispose(); } catch (Exception) { }
    }

    private Held? Load()
    {
        // R3/R20 (P2): turbo on the discrete GPU the built-in model uses; R21: any failure there means small on the processor
        if (Gpu is { } gpu && TurboPath is { } turbo)
        {
            try
            {
                return new Held(_runtime.Load(turbo, gpu, gpuLater: true), gpu);
            }
            catch (Exception ex)
            {
                _gpuFailure = ex.Message;
            }
        }

        // design 60, R4: looked up once here, so the file found is the file loaded
        if (ModelPath is not { } path) return null;
        try
        {
            return new Held(_runtime.Load(path, null, _gpuFailure is not null || GpuMayCome()), null);
        }
        catch (Exception ex)
        {
            _failure = ex.Message;
            return null;
        }
    }

    private bool GpuMayCome()
    {
        try
        {
            return _gpuLater?.Invoke() == true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// One segment (16 kHz mono) into text. <paramref name="language"/> "zh" or "en" fixes the language; null follows the
    /// options (auto detects). Returns the cleaned text and the language it came out in.
    /// </summary>
    /// <param name="options">Instead of the dictation's: a recording has its own language and no words of the page in view (design 47, 3-7).</param>
    public async Task<SpeechSegmentText> TranscribeAsync(float[] samples, string? language, CancellationToken ct = default, SpeechOptions? options = null)
    {
        SpeechSegmentText? heard = null;
        while (true)
        {
            // what the first run heard is kept when nothing is left to ask a second time
            if (Take() is not { } held) return heard ?? throw new InvalidOperationException(Detail);
            try
            {
                var (said, slow) = await OnceAsync(held, samples, language, options ?? _options, ct).ConfigureAwait(false);
                held.Worked = true;
                if (slow is not null) SmallAfterGpuFailure(held, slow);
                // R14: a detected language other than Chinese or English: once more in the interface language
                if (language is null && SpeechLanguages.Of((options ?? _options).Language) == SpeechLanguages.Auto
                    && said.Language is not (SpeechLanguages.Chinese or SpeechLanguages.English))
                {
                    heard = said;
                    language = (options ?? _options).UiCulture.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? SpeechLanguages.Chinese : SpeechLanguages.English;
                    continue;
                }

                return said;
            }
            catch (Exception ex) when (!held.Worked && ex is not OperationCanceledException)
            {
                if (held.Gpu is null)
                {
                    _failure = ex.Message; // R5: the first recognition failed; Windows answers until the student downloads or chooses again
                    LetGo(held);
                    if (heard is not null) return heard;
                    throw;
                }

                SmallAfterGpuFailure(held, ex.Message); // R21: turbo failed on the GPU at its first segment: small, once more
            }
            finally
            {
                Give(held);
            }
        }
    }

    private void SmallAfterGpuFailure(Held held, string reason)
    {
        _gpuFailure = reason;
        LetGo(held);
    }

    /// <summary>One run over one segment, and the guard's sentence when a GPU run was too slow.</summary>
    private async Task<(SpeechSegmentText Said, string? Slow)> OnceAsync(Held held, float[] samples, string? language, SpeechOptions options, CancellationToken ct)
    {
        var wanted = language ?? SpeechLanguages.Of(options.Language);
        var turbo = held.Gpu is not null;
        var from = _clock.GetTimestamp();
        // R13: the shorter window only for small; turbo on the GPU repeats sentences with it
        var (text, detected) = await held.Engine.RunAsync(samples, wanted, SpeechPrompt.Build(options with { Language = wanted }, turbo),
            shortWindow: !turbo && samples.Length <= SpeechGate.SampleRate * 12, ct).ConfigureAwait(false);
        var took = _clock.GetElapsedTime(from);
        // 12-10 guard: a GPU sentence slower than 6 s and 1.5 x its length means the GPU is not really used; this
        // sentence's words are kept, the rest of the run is small on the processor (no switching back). Without small, a slow
        // sentence is better than none
        var audio = samples.Length / (double)SpeechGate.SampleRate;
        var slow = turbo && ModelPath is not null && SpeechGpuGuard.TooSlow(took, audio) ? SpeechMessages.GpuSlow(took.TotalSeconds, audio) : null;
        var said = wanted == SpeechLanguages.Auto ? detected : wanted;
        var cleaned = SpeechText.Clean(text);
        // 12-10 ruling: Chinese segments in Simplified characters; English and digits are left alone
        if (SpeechText.IsChinese(cleaned, said)) cleaned = ToSimplified(cleaned);
        return (new SpeechSegmentText(cleaned, said), slow);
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

    public async Task<DictationResult> DictateAsync(string culture, DictationLimits limits, Action<string> phrase, CancellationToken ct = default)
    {
        if (!IsAvailable) return new DictationResult(DictationEnd.Failed, Detail);
        if (_microphone is null || !MicrophoneCapture.HasDevice) return new DictationResult(DictationEnd.Failed, SpeechMessages.NoMicrophone);
        // the model loads while the microphone already listens, so the window keeps answering and the first words are not lost;
        // every segment takes the model again
        var ready = Task.Run(() =>
        {
            Renew();
            if (Take() is not { } held) return false;
            Give(held);
            return true;
        }, CancellationToken.None);
        using var source = _microphone();
        // R14 (12-10 ruling): only the first segment detects; the rest keep its language
        string? language = null;
        try
        {
            var outcome = await SpeechDictation.RunAsync(source, async (samples, token) =>
            {
                if (!await ready.ConfigureAwait(false)) throw new InvalidOperationException(Detail);
                var said = await SegmentAsync(samples, language, token).ConfigureAwait(false);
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

    /// <summary>One segment of a dictation. When it fails, the student reads what it means; the library's own words go to the error stream.</summary>
    private async Task<SpeechSegmentText> SegmentAsync(float[] samples, string? language, CancellationToken ct)
    {
        try
        {
            return await TranscribeAsync(samples, language, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.Error.WriteLine($"[speech] {ex.GetType().Name}: {ex.Message}");
            throw new InvalidOperationException(IsAvailable ? SpeechMessages.NotRecognised : Detail, ex);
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
            if (_held is { } held) LetGo(held);
        }
    }
}
