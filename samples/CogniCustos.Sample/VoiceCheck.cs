using System.Diagnostics;
using CogniCustos.Adapters;
using CogniCustos.Core;
using NAudio.Wave;

namespace CogniCustos.Sample;

/// <summary>
/// Design 29, steps 2–3. <c>--voice-check [seconds]</c>: the recognisers, and with seconds a real recording through
/// the microphone (peak level, voiced frames, text). <c>--voice-file &lt;16 kHz wav&gt; [--lang auto|zh|en]
/// [--speech-model &lt;bin&gt;] [--terms a,b] [--gpu n] [--after-llm &lt;gguf&gt;]</c>: the same path on a file: engine, model, the R10 check per segment, text, time, memory.
/// Recognised text is printed here only; nothing is logged.
/// </summary>
public static class VoiceCheck
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        var culture = Environment.GetEnvironmentVariable("COGNI_LANG") ?? "zh";
        var whisper = Whisper(args);
        var voice = new VoiceInput(new SystemSpeechRecognizer(), whisper, preferModel: true);
        voice.Configure(new SpeechOptions(Option(args, "--lang") ?? SpeechLanguages.Auto, culture, []));

        Console.WriteLine($"exe     : {AppContext.BaseDirectory}");
        Console.WriteLine($"culture : {culture}");
        foreach (var recogniser in voice.Recognizers)
            Console.WriteLine($"[{recogniser.Id}] available={recogniser.IsAvailable}\n    {recogniser.Detail}");
        Console.WriteLine($"microphone: {(MicrophoneCapture.HasDevice ? "found" : "none")}");
        var status = voice.Status();
        Console.WriteLine($"active  : {status.Engine} available={status.Available}");

        var seconds = args.Length > 1 && int.TryParse(args[1], out var s) ? s : 0;
        if (seconds <= 0)
        {
            Console.WriteLine("(add a number of seconds to really record, e.g. --voice-check 4)");
            return status.Available ? 0 : 2;
        }

        // design 29, step 3: record that many seconds, then recognise what was heard
        using var mic = new MicrophoneCapture();
        var gate = new SpeechGate();
        var voiced = 0;
        var peak = double.NegativeInfinity;
        var samples = new List<float>();
        mic.Start(frame =>
        {
            lock (samples)
            {
                samples.AddRange(frame);
                if (gate.Push(frame)) voiced++;
                peak = Math.Max(peak, gate.LastLevel);
            }
        });
        Console.WriteLine($"recording {seconds}s...");
        Thread.Sleep(TimeSpan.FromSeconds(seconds));
        mic.Stop();
        float[] all;
        lock (samples) all = samples.ToArray();
        Console.WriteLine($"peak level {peak:0.0} dBFS, voiced frames {voiced}");
        return Recognise(whisper, all, Option(args, "--lang"));
    }

    /// <summary>Design 34, 5.5 and 10.1: the build, model and time lines first, and no path anywhere in the output.</summary>
    public static int RunFile(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        using (EvalOutput.Begin()) return RunFilePathless(args);
    }

    private static int RunFilePathless(string[] args)
    {
        // 12-14 review, after the push: an error exit also starts with build, model, time (the speech model is not loaded yet)
        int Stop(string line)
        {
            EvalOutput.Header("(not loaded) " + (Option(args, "--speech-model") is { } named ? Path.GetFileName(named) : "speech model"));
            Console.WriteLine(line);
            return 2;
        }

        var at = Array.IndexOf(args, "--voice-file");
        if (at < 0 || at + 1 >= args.Length)
            return Stop("usage: --voice-file <16 kHz mono wav> [--lang auto|zh|en] [--speech-model <bin>]");

        // 10.1: named by its file name; an unhandled exception would print the whole path
        if (!File.Exists(args[at + 1])) return Stop($"not found: {Path.GetFileName(args[at + 1])}");

        float[] samples;
        try
        {
            using var reader = new WaveFileReader(args[at + 1]);
            if (reader.WaveFormat.SampleRate != SpeechGate.SampleRate || reader.WaveFormat.Channels != 1 || reader.WaveFormat.BitsPerSample != 16)
                return Stop($"not 16 kHz 16-bit mono: {reader.WaveFormat}");

            var bytes = new byte[reader.Length];
            var read = reader.Read(bytes, 0, bytes.Length);
            samples = new float[read / 2];
            for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidDataException)
        {
            // a file that is busy or not a wav: said without its path
            return Stop($"cannot read {Path.GetFileName(args[at + 1])}: {ex.GetType().Name}");
        }

        // P2: --after-llm <gguf> loads the built-in model on Vulkan first (as the app does), so turbo follows it onto
        // the discrete GPU in the same process; --gpu <n> forces Vulkan device n
        SpeechGpu? gpu = null;
        if (Option(args, "--after-llm") is { } gguf)
        {
            // 12-14 review of the post-push fixes: a model file that is not there or does not load stops with the header and
            // one line naming the file only, instead of an unhandled exception with the whole path on stderr
            if (!File.Exists(gguf)) return Stop($"llm model not found: {Path.GetFileName(gguf)}");
            try
            {
                var llm = new LlamaModelProvider(gguf, gpuLayers: 99, preferVulkan: true);
                var watch = Stopwatch.StartNew();
                var reply = llm.CompleteAsync("Answer in one word.", "Say OK.").GetAwaiter().GetResult();
                Console.WriteLine($"llm     : {LlamaModelProvider.LastVulkanDevice?.Name} {LlamaModelProvider.LastVulkanDevice?.Description}, {watch.ElapsedMilliseconds} ms, '{reply.Trim()}'");
                gpu = SpeechSetup.GpuOf(LlamaModelProvider.LastVulkanDevice);
            }
            catch (Exception ex)
            {
                return Stop($"llm model could not be loaded: {Path.GetFileName(gguf)}: {ex.GetType().Name}");
            }
        }

        // design 50, C5: --before-llm <gguf> recognises once with small, then loads the built-in model on the card and recognises
        // again in the same process, as when turbo comes in after small was used
        var before = Option(args, "--before-llm");
        if (before is not null && !File.Exists(before)) return Stop($"llm model not found: {Path.GetFileName(before)}");

        if (Option(args, "--gpu") is { } forced && int.TryParse(forced, out var index)) gpu = new SpeechGpu(index, "Vulkan" + index);
        var whisper = Recognizer(DataHome.Resolve(), null, Option(args, "--speech-model"), gpu is null && before is null ? null : () => gpu, gpuLater: before is null ? null : () => true);
        var language = Option(args, "--lang");
        // --terms "a,b,c": the words the app would give the prompt (R15), e.g. the interface words
        var terms = (Option(args, "--terms") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var options = new SpeechOptions(SpeechLanguages.Of(language), Environment.GetEnvironmentVariable("COGNI_LANG") ?? "zh-CN", terms);
        whisper.Configure(options);
        EvalOutput.Header($"{whisper.Id} {(whisper.ModelPath is { } modelFile ? Path.GetFileName(modelFile) : "(no model file)")}");
        Console.WriteLine("prompt  : " + SpeechPrompt.Build(options, turbo: false));
        Console.WriteLine($"engine  : {whisper.Id}, model {whisper.ModelPath ?? "(none) " + whisper.ExpectedPath}, turbo {whisper.TurboPath ?? "(none)"}");
        Console.WriteLine($"detail  : {whisper.Detail}");
        var code = Recognise(whisper, samples, language);
        if (before is null || code != 0) return code;
        try
        {
            var llm = new LlamaModelProvider(before, gpuLayers: 99, preferVulkan: true);
            Console.WriteLine($"llm     : '{llm.CompleteAsync("Answer in one word.", "Say OK.").GetAwaiter().GetResult().Trim()}' on {LlamaModelProvider.LastVulkanDevice?.Description}");
        }
        catch (Exception ex)
        {
            return Stop($"llm model could not be loaded: {Path.GetFileName(before)}: {ex.GetType().Name}");
        }

        gpu = SpeechSetup.GpuOf(LlamaModelProvider.LastVulkanDevice);
        Console.WriteLine($"next    : {whisper.Id}; {whisper.Detail}");
        whisper.Renew();
        return Recognise(whisper, samples, language);
    }

    private static int Recognise(WhisperSpeechRecognizer whisper, float[] samples, string? language)
    {
        if (!whisper.IsAvailable)
        {
            Console.WriteLine("model   : " + whisper.Detail);
            return 2;
        }

        var segments = SpeechSegmenter.Split(samples);
        Console.WriteLine($"audio   : {samples.Length / (double)SpeechGate.SampleRate:0.0} s, {segments.Count} segments");
        var calls = 0;
        string? fixedLanguage = language is SpeechLanguages.Chinese or SpeechLanguages.English ? language : null;
        var texts = new List<string>();
        var watch = Stopwatch.StartNew();
        foreach (var segment in segments)
        {
            var speech = SpeechGate.HasSpeech(segment);
            Console.WriteLine($"segment : {segment.Length / (double)SpeechGate.SampleRate:0.00} s, speech {speech}");
            if (!speech) continue;
            calls++;
            var one = Stopwatch.StartNew();
            var said = whisper.TranscribeAsync(SpeechSegmenter.PadShort(segment), fixedLanguage).GetAwaiter().GetResult();
            fixedLanguage ??= said.Language is SpeechLanguages.Chinese or SpeechLanguages.English ? said.Language : null;
            Console.WriteLine($"  text ({one.ElapsedMilliseconds} ms, {said.Language}, {whisper.Id}): {said.Text}");
            if (said.Text.Length > 0) texts.Add(said.Text);
        }

        Console.WriteLine(calls == 0 ? "result  : no sound (T3), the model was not called" : $"result  : {string.Join(" ", texts)}");
        Console.WriteLine($"ran on  : {whisper.Id}; {whisper.Detail}");
        Console.WriteLine($"time    : {watch.ElapsedMilliseconds} ms for {calls} model calls; peak working set {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MB");
        return 0;
    }

    private static WhisperSpeechRecognizer Whisper(string[] args) =>
        Recognizer(DataHome.Resolve(), () => new MicrophoneCapture(), Option(args, "--speech-model"));

    /// <summary>
    /// Review 12-17 ④: the recogniser the app would build: Whisper small from the data folder's models\speech (where Settings
    /// downloads it) first, then beside the program; --speech-model still wins.
    /// </summary>
    internal static WhisperSpeechRecognizer Recognizer(string home, Func<IAudioSource>? microphone, string? modelPath, Func<SpeechGpu?>? gpu = null,
        Func<bool>? gpuLater = null) => new(SpeechSetup.ModelsRoot(home), AppContext.BaseDirectory, microphone, modelPath, gpu, gpuLater);

    private static string? Option(string[] args, string name)
    {
        var at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
}
