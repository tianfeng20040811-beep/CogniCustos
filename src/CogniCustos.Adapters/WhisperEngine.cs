using System.Text;
using CogniCustos.Core;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace CogniCustos.Adapters;

/// <summary>One loaded speech model.</summary>
public interface ISpeechEngine : IDisposable
{
    /// <summary>One segment into raw text and the language it came out in (empty when none was detected).</summary>
    Task<(string Text, string Language)> RunAsync(float[] samples, string language, string prompt, bool shortWindow, CancellationToken ct);
}

/// <summary>What loads speech models. The self-tests put their own here, so loading, changing and letting go are tested without a model file.</summary>
public interface ISpeechRuntime
{
    /// <param name="gpu">The graphics card to run on; null: the processor.</param>
    /// <param name="gpuLater">Design 50, C5: on the processor now, but a model may be wanted on the graphics card later in this run.</param>
    ISpeechEngine Load(string path, SpeechGpu? gpu, bool gpuLater);

    /// <summary>The library loaded in this run cannot use a graphics card, and it is loaded once per run.</summary>
    bool ProcessorOnly { get; }
}

/// <summary>Whisper.net. It loads its native library once per run and uses that one for every model after it.</summary>
public sealed class WhisperRuntime : ISpeechRuntime
{
    public static readonly WhisperRuntime Instance = new();

    public bool ProcessorOnly => RuntimeOptions.LoadedLibrary is { } loaded && loaded != RuntimeLibrary.Vulkan;

    public ISpeechEngine Load(string path, SpeechGpu? gpu, bool gpuLater)
    {
        // C5: the graphics library also runs a model on the processor; the other way round is not possible until the next start
        RuntimeOptions.RuntimeLibraryOrder = gpu is not null || gpuLater ? [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu] : [RuntimeLibrary.Cpu];
        if (gpu is null) return new WhisperEngine(WhisperFactory.FromPath(path, new WhisperFactoryOptions { UseGpu = false }));

        var factory = WhisperFactory.FromPath(path, new WhisperFactoryOptions { UseGpu = true, GpuDevice = gpu.Index });
        // 12-10 check 1: with the Vulkan library missing, Whisper.net quietly takes the processor one; turbo there is slow, so
        // it counts as a GPU failure and small answers
        if (!ProcessorOnly) return new WhisperEngine(factory);
        try { factory.Dispose(); } catch (Exception) { }
        throw new InvalidOperationException(SpeechMessages.NoGpuLibrary);
    }

    private sealed class WhisperEngine(WhisperFactory factory) : ISpeechEngine
    {
        public async Task<(string Text, string Language)> RunAsync(float[] samples, string language, string prompt, bool shortWindow, CancellationToken ct)
        {
            var builder = factory.CreateBuilder()
                .WithNoContext()
                .WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 2, 8));
            if (shortWindow) builder = builder.WithAudioContextSize(768);
            builder = language == SpeechLanguages.Auto ? builder.WithLanguageDetection() : builder.WithLanguage(language);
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

            return (text.ToString(), detected ?? string.Empty);
        }

        private static bool NeedsSpace(char before, char after) => before < 0x2E80 && after < 0x2E80 && !char.IsWhiteSpace(before);

        public void Dispose() => factory.Dispose();
    }
}
