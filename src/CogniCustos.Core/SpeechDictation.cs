using System.Threading.Channels;

namespace CogniCustos.Core;

/// <summary>Design 29, R6: where the sound comes from: the microphone, or a made-up one in the checks.</summary>
public interface IAudioSource : IDisposable
{
    /// <summary>Starts capturing; 20 ms frames of 16 kHz mono samples (-1..1) come to <paramref name="frame"/>. Throws when it cannot open.</summary>
    void Start(Action<float[]> frame);

    void Stop();
}

/// <summary>One segment's text, and the language it was recognised in ("zh", "en", or "" when not known).</summary>
public sealed record SpeechSegmentText(string Text, string Language);

/// <summary>Design 29, R17: a segment took longer than the limit.</summary>
public sealed class SpeechTooSlowException(TimeSpan limit) : Exception($"recognition took longer than {limit.TotalSeconds:0} s");

/// <summary>
/// Design 29, R7–R11 and R18: one dictation from an audio source. Frames go through <see cref="SpeechGate"/> and
/// <see cref="SpeechSegmenter"/>; a segment that passes <see cref="SpeechGate.HasSpeech"/> is recognised (in order,
/// one at a time, while recording goes on) and its text handed to the phrase callback. The clock hears each voiced
/// frame at its own time and each text at the time of the last voiced frame, so recognition time does not stretch
/// the quiet count. Pure program: the checks drive it with made-up sound and a made-up recogniser.
/// </summary>
public static class SpeechDictation
{
    public static readonly TimeSpan SegmentLimit = TimeSpan.FromSeconds(30);

    public sealed record Outcome(DictationResult Result, int SegmentsHeard, int Recognitions);

    public static async Task<Outcome> RunAsync(IAudioSource source, Func<float[], CancellationToken, Task<string>> recognize,
        DictationLimits limits, Action<string> phrase, CancellationToken ct, Func<DateTime>? now = null, TimeSpan? segmentLimit = null)
    {
        now ??= () => DateTime.UtcNow;
        var limit = segmentLimit ?? SegmentLimit;
        var frames = Channel.CreateUnbounded<float[]>(new UnboundedChannelOptions { SingleReader = true });
        var gate = new SpeechGate();
        var segmenter = new SpeechSegmenter();
        var start = now();
        var clock = new DictationClock(limits, start);
        var sync = new object();
        long frameCount = 0;
        DateTime? lastVoiced = null;
        var heard = 0;
        var recognitions = 0;
        var texts = 0;
        Exception? failure = null;
        var queue = Task.CompletedTask;

        void Recognise(float[] segment, DateTime? voicedAt)
        {
            if (!SpeechGate.HasSpeech(segment)) return; // R10: not sent to the model
            heard++;
            var padded = SpeechSegmenter.PadShort(segment); // R12
            queue = queue.ContinueWith(async _ =>
            {
                if (failure is not null) return;
                using var timeout = new CancellationTokenSource(limit); // R18: never the student's cancelled token
                try
                {
                    Interlocked.Increment(ref recognitions);
                    var work = recognize(padded, timeout.Token);
                    var finished = await Task.WhenAny(work, Task.Delay(limit)).ConfigureAwait(false);
                    if (finished != work) throw new SpeechTooSlowException(limit);
                    var text = SpeechText.Clean(await work.ConfigureAwait(false));
                    if (text.Length == 0) return;
                    lock (sync)
                    {
                        clock.Text(voicedAt ?? now());
                        texts++;
                    }

                    phrase(text);
                }
                catch (Exception ex)
                {
                    failure ??= ex is OperationCanceledException && timeout.IsCancellationRequested ? new SpeechTooSlowException(limit) : ex;
                }
            }, TaskScheduler.Default).Unwrap();
        }

        source.Start(frame => frames.Writer.TryWrite(frame));
        DictationEnd end;
        try
        {
            while (true)
            {
                if (ct.IsCancellationRequested)
                {
                    end = DictationEnd.UserStopped;
                    break;
                }

                while (frames.Reader.TryRead(out var frame))
                {
                    var at = start + TimeSpan.FromMilliseconds(20 * frameCount++);
                    var voiced = gate.Push(frame);
                    if (voiced)
                    {
                        lastVoiced = at;
                        lock (sync) clock.Sound(at);
                    }

                    if (segmenter.Push(frame, voiced) is { } segment) Recognise(segment, lastVoiced);
                }

                if (failure is not null)
                {
                    end = DictationEnd.Failed;
                    break;
                }

                DictationEnd? due;
                lock (sync) due = clock.Check(now());
                if (due is { } reason)
                {
                    end = reason;
                    break;
                }

                try
                {
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    wait.CancelAfter(50);
                    await frames.Reader.WaitToReadAsync(wait.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }
        }
        finally
        {
            source.Stop();
        }

        // R18: the segment in hand is recognised before returning
        while (frames.Reader.TryRead(out var frame))
        {
            var voiced = gate.Push(frame);
            if (voiced) lastVoiced = start + TimeSpan.FromMilliseconds(20 * frameCount);
            frameCount++;
            if (segmenter.Push(frame, voiced) is { } segment) Recognise(segment, lastVoiced);
        }

        if (segmenter.Flush() is { } rest) Recognise(rest, lastVoiced);
        await queue.ConfigureAwait(false);

        DictationResult result;
        if (failure is SpeechTooSlowException) result = new DictationResult(DictationEnd.Failed, SpeechMessages.TooSlow);
        else if (failure is not null) result = new DictationResult(DictationEnd.Failed, failure.Message);
        else if (heard == 0) result = new DictationResult(DictationEnd.NoSound); // R11: whoever stopped it
        else if (texts == 0) result = new DictationResult(DictationEnd.HeardNoText);
        else result = new DictationResult(end is DictationEnd.HeardNoText or DictationEnd.NoSound ? DictationEnd.Silence : end);
        return new Outcome(result with { HeardText = texts > 0 }, heard, recognitions);
    }
}

/// <summary>Design 29 section 4: the messages the recogniser itself gives (the settings row has its own keys).</summary>
public static class SpeechMessages
{
    public static string NoMicrophone => PromptLanguage.L("没有找到麦克风。", "No microphone was found.");

    public static string CannotOpen(string reason) => PromptLanguage.L(
        $"打不开麦克风：{reason}。请在 Windows 设置 › 隐私和安全性 › 麦克风里允许桌面应用使用麦克风。",
        $"The microphone could not be opened: {reason}. Allow desktop apps to use it in Windows Settings › Privacy & security › Microphone.",
        $"Mikrofon tidak dapat dibuka: {reason}. Benarkan aplikasi desktop menggunakannya di Tetapan Windows › Privasi & keselamatan › Mikrofon.");

    public static string TooSlow => PromptLanguage.L(
        "这台电脑识别得太慢，已停止。可以在设置的语音一行改用 Windows 语音识别。",
        "Recognition is too slow on this computer, so it stopped. You can switch to Windows speech recognition in the speech row in Settings.");

    /// <summary>Design 60, V4 (was T5): the model is no longer built in.</summary>
    public static string Ready => PromptLanguage.L("Whisper small，在处理器上运行，不联网。",
        "Whisper small, running on the processor, offline.");

    /// <summary>Design 60, V1 (was T8): Whisper small is not downloaded; Windows listens.</summary>
    public static string NotDownloaded => PromptLanguage.L("现在用的是 Windows 语音识别。想认得更准，下载本机语音模型，中文英文都认。",
        "Windows speech recognition is in use. For better accuracy, download the local speech model; it handles Chinese and English.");

    /// <summary>T8, kept for a model file named on purpose (a test or --voice-file) that is not there.</summary>
    public static string NotFound(string path) => PromptLanguage.L($"没有找到语音模型文件 {path}，现在用的是 Windows 语音识别。",
        $"The speech model file {path} was not found, so Windows speech recognition is used.",
        $"Fail model pertuturan {path} tidak ditemui, jadi pengecaman pertuturan Windows digunakan.");

    public static string CannotLoad(string reason) => PromptLanguage.L($"语音模型加载不了（{reason}），现在用的是 Windows 语音识别。",
        $"The speech model could not be loaded ({reason}), so Windows speech recognition is used.",
        $"Model pertuturan tidak dapat dimuatkan ({reason}), jadi pengecaman pertuturan Windows digunakan.");

    /// <summary>T6 (P2).</summary>
    public static string OnGpu(string gpu) => PromptLanguage.L($"Whisper large-v3-turbo，在独立显卡（{gpu}）上运行，不联网。",
        $"Whisper large-v3-turbo, running on the discrete GPU ({gpu}), offline.",
        $"Whisper large-v3-turbo, berjalan pada GPU berasingan ({gpu}), luar talian.");

    /// <summary>T7 (P2).</summary>
    public static string TurboIdle => PromptLanguage.L("large-v3-turbo 已下载；现在没有启用独立显卡，用的是 small。",
        "large-v3-turbo is downloaded; no discrete GPU is in use, so small is used.");

    /// <summary>T143 (design 50, C5): turbo is here and a discrete GPU is in use, but the library of this run is the processor's.</summary>
    public static string TurboNextStart => PromptLanguage.L("large-v3-turbo 已下载，重开程序以后用上；现在用的是 small。",
        "large-v3-turbo is downloaded and will be used after you restart the program; small is used for now.");

    /// <summary>T144 (design 50, C5): one sentence of a dictation failed; the model itself still works.</summary>
    public static string NotRecognised => PromptLanguage.L("这一句没能认出来，请再说一次。", "That sentence could not be recognised. Say it again.");

    /// <summary>R21: turbo failed on the GPU; small on the processor answers.</summary>
    public static string GpuFailed(string reason) => PromptLanguage.L($"large-v3-turbo 在显卡上运行不了（{reason}），用的是处理器上的 small。",
        $"large-v3-turbo could not run on the GPU ({reason}), so small runs on the processor.",
        $"large-v3-turbo tidak dapat berjalan pada GPU ({reason}), jadi model small berjalan pada pemproses.");

    /// <summary>12-10 ruling (check 1): turbo asked for the GPU but the GPU speech library did not load.</summary>
    public static string NoGpuLibrary => PromptLanguage.L("显卡用的语音运行库没有载入", "the GPU speech library did not load");

    /// <summary>12-10 ruling (guard): a sentence took too long on the GPU, so the GPU is treated as not in use.</summary>
    public static string GpuSlow(double seconds, double audio) => PromptLanguage.L(
        $"一句 {audio:0.0} 秒的话识别用了 {seconds:0.0} 秒，显卡像是没用上",
        $"a {audio:0.0}-second sentence took {seconds:0.0} seconds, so the GPU seems not to be in use",
        $"ayat sepanjang {audio:0.0} saat mengambil masa {seconds:0.0} saat, jadi GPU nampaknya tidak digunakan");

    public static string WindowsChosen => PromptLanguage.L("按你的选择，用的是 Windows 语音识别。", "Windows speech recognition is used, as you chose.");
}
