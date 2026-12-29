using System.Diagnostics;
using System.Globalization;
using System.Speech.Recognition;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Adapters;

/// <summary>
/// The recogniser that ships with Windows (SAPI, via System.Speech): no download, no model
/// server, a few milliseconds to start. It picks the acoustic model that matches the interface
/// language, and says plainly when there is no microphone or no recogniser installed — a button
/// that silently does nothing is worse than one that explains itself.
///
/// Capture ends for exactly three reasons, and the caller can tell which: the person stopped it
/// (cancellation), the person stopped speaking (the recogniser finished), or the time box ran out.
/// </summary>
public sealed class SystemSpeechRecognizer : ISpeechRecognizer
{
    private Func<string>? _detail; // built when read, so it follows a language switch
    private bool _probed;
    private bool _available;

    public string Id => "system";
    public string Engine => "Windows speech";

    public bool IsAvailable
    {
        get
        {
            Probe();
            return _available;
        }
    }

    public string Detail
    {
        get
        {
            Probe();
            return _detail?.Invoke() ?? string.Empty;
        }
    }

    /// <summary>
    /// Availability is decided once: the recogniser list is cheap, opening the audio device is
    /// not, and a failing device is not going to start working between two clicks.
    /// </summary>
    private void Probe()
    {
        if (_probed) return;
        _probed = true;

        try
        {
            var installed = SpeechRecognitionEngine.InstalledRecognizers();
            if (installed.Count == 0)
            {
                _available = false;
                _detail = () => PromptLanguage.L("系统里没有安装语音识别引擎（Windows 语音识别未启用）。",
                    "No speech recognition engine is installed (Windows speech recognition is not turned on).");
                return;
            }

            using var engine = new SpeechRecognitionEngine();
            engine.SetInputToDefaultAudioDevice();
            _available = true;
            _detail = () => PromptLanguage.L($"系统语音识别 · {installed.Count} 个引擎 · 默认麦克风可用",
                $"Windows speech · {installed.Count} engine(s) · default microphone ready",
                $"Pertuturan Windows · {installed.Count} enjin · mikrofon lalai sedia");
        }
        catch (Exception ex)
        {
            _available = false;
            _detail = () => PromptLanguage.L("没有可用的麦克风或语音识别引擎：",
                "No usable microphone or speech recognition engine: ") + ex.Message + NonAsciiPathHint();
        }
    }

    /// <summary>
    /// A non-ASCII install path makes SAPI's capture fail with 0x80070005 on this machine while
    /// the same executable works from an ASCII path. Saying so turns a mystery into a move.
    /// </summary>
    private static string NonAsciiPathHint()
    {
        var directory = AppContext.BaseDirectory;
        return directory.Any(c => c > 127)
            ? PromptLanguage.L(
                "\n这个程序所在的路径含非 ASCII 字符（" + directory + "）。Windows 语音识别在这里会被拒绝"
                + "（0x80070005），把它放到纯英文路径下（例如 C:\\CogniCustos）再试。",
                "\nThis program's folder path holds non-ASCII characters (" + directory + "). Windows speech recognition is refused there"
                + " (0x80070005); move it to a plain English path (for example C:\\CogniCustos) and try again.",
                "\nLaluan folder aplikasi ini mengandungi aksara bukan ASCII (" + directory + "). Pengecaman pertuturan Windows tidak dibenarkan di situ (0x80070005); alihkan aplikasi ini ke laluan yang hanya mengandungi huruf Inggeris (contohnya C:\\CogniCustos) dan cuba lagi.")
            : string.Empty;
    }

    public Task<SpeechResult> ListenAsync(string culture, TimeSpan timeout, CancellationToken ct = default)
    {
        return Task.Run(async () =>
        {
            var clock = Stopwatch.StartNew();
            SpeechRecognitionEngine? engine = null;

            try
            {
                var installed = SpeechRecognitionEngine.InstalledRecognizers();
                var index = PickIndex(installed.Select(r => r.Culture).ToList(), culture);
                if (index < 0)
                {
                    var english = (culture ?? string.Empty).StartsWith("en", StringComparison.OrdinalIgnoreCase);
                    var have = string.Join(", ", installed.Select(r => r.Culture.Name).Distinct());
                    return new SpeechResult(false, string.Empty,
                        PromptLanguage.L(
                            $"系统里没有{(english ? "英文" : "中文")}语音识别（已装：{have}）。请在 Windows 设置里添加对应语言的语音包。",
                            $"Windows has no {(english ? "English" : "Chinese")} speech recognition installed (installed: {have}). Add the speech pack in Windows Settings.",
                            $"Windows tidak mempunyai pengecaman pertuturan bahasa {(english ? "Inggeris" : "Cina")} (yang ada: {have}). Tambah pek pertuturan dalam Tetapan Windows."),
                        clock.ElapsedMilliseconds, Id);
                }

                engine = new SpeechRecognitionEngine(installed[index]);
                engine.SetInputToDefaultAudioDevice();
                engine.LoadGrammar(new DictationGrammar());

                var completion = new TaskCompletionSource<RecognitionResult?>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                // keep the newest hypothesis so "press again to stop" can still return words that
                // were already spoken but not yet finalised
                string? hypothesis = null;
                engine.SpeechHypothesized += (_, e) => hypothesis = e.Result?.Text;
                engine.SpeechRecognized += (_, e) => hypothesis = e.Result?.Text ?? hypothesis;
                engine.RecognizeCompleted += (_, e) => completion.TrySetResult(e.Result);

                engine.RecognizeAsync(RecognizeMode.Single);

                using var deadline = new CancellationTokenSource(timeout);
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
                using var stop = linked.Token.Register(() =>
                {
                    try { engine.RecognizeAsyncCancel(); } catch { /* already gone */ }
                });

                var result = await completion.Task.ConfigureAwait(false);
                var elapsed = clock.ElapsedMilliseconds;
                var text = (result?.Text ?? hypothesis ?? string.Empty).Trim();
                var stoppedByUser = ct.IsCancellationRequested;
                var timedOut = deadline.IsCancellationRequested;

                if (text.Length == 0)
                {
                    var reason = stoppedByUser
                        ? PromptLanguage.L("已停止，没有听到内容。", "Stopped; nothing was heard.")
                        : timedOut
                            ? PromptLanguage.L($"没有听到内容（已等 {(int)timeout.TotalSeconds} 秒）。",
                                $"Nothing was heard (waited {(int)timeout.TotalSeconds} s).", $"Tiada apa-apa yang didengar (selepas menunggu {(int)timeout.TotalSeconds} saat).")
                            : PromptLanguage.L("没有听到内容。", "Nothing was heard.");
                    return new SpeechResult(false, string.Empty, reason, elapsed, Id);
                }

                return SpeechResult.Said(text, elapsed, Id);
            }
            catch (Exception ex)
            {
                return new SpeechResult(false, string.Empty,
                    PromptLanguage.L("语音识别失败：", "Speech recognition failed: ") + ex.Message + NonAsciiPathHint(),
                    clock.ElapsedMilliseconds, Id);
            }
            finally
            {
                engine?.Dispose();
            }
        });
    }

    /// <summary>
    /// User test 12-06 (#17): continuous dictation. Every recognised phrase is handed over as it comes; the
    /// <see cref="DictationClock"/> ends it (one minute, quiet after speech, no sound at the start) unless the student does.
    /// </summary>
    public Task<DictationResult> DictateAsync(string culture, DictationLimits limits, Action<string> phrase, CancellationToken ct = default)
    {
        return Task.Run(async () =>
        {
            SpeechRecognitionEngine? engine = null;
            try
            {
                var installed = SpeechRecognitionEngine.InstalledRecognizers();
                var index = PickIndex(installed.Select(r => r.Culture).ToList(), culture);
                if (index < 0)
                    return new DictationResult(DictationEnd.Failed, PromptLanguage.L("系统里没有对应语言的语音识别。", "Windows has no speech recognition for this language."));
                engine = new SpeechRecognitionEngine(installed[index]);
                engine.SetInputToDefaultAudioDevice();
                engine.LoadGrammar(new DictationGrammar());
                var clock = new DictationClock(limits, DateTime.UtcNow);
                var gate = new object();
                var tail = new DictationTail();
                var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                engine.SpeechDetected += (_, _) => { lock (gate) clock.Sound(DateTime.UtcNow); };
                engine.SpeechHypothesized += (_, e) => { lock (gate) { clock.Sound(DateTime.UtcNow); tail.Hypothesis(e.Result?.Text); } };
                engine.SpeechRecognitionRejected += (_, _) => { lock (gate) { clock.Sound(DateTime.UtcNow); tail.Recognized(); } };
                engine.SpeechRecognized += (_, e) =>
                {
                    var text = e.Result?.Text?.Trim() ?? string.Empty;
                    lock (gate) tail.Recognized();
                    if (text.Length == 0) return;
                    lock (gate) clock.Text(DateTime.UtcNow);
                    phrase(text);
                };
                engine.RecognizeCompleted += (_, _) => completed.TrySetResult();
                engine.RecognizeAsync(RecognizeMode.Multiple);

                DictationEnd end;
                while (true)
                {
                    if (ct.IsCancellationRequested) { end = DictationEnd.UserStopped; break; }
                    DictationEnd? due;
                    lock (gate) due = clock.Check(DateTime.UtcNow);
                    if (due is { } d) { end = d; break; }
                    try { await Task.Delay(200, ct).ConfigureAwait(false); } catch (OperationCanceledException) { }
                }

                // review U1 (12-06): stop (not cancel) so SAPI finalises the phrase still being spoken, wait a moment
                // for it, and hand over the newest hypothesis if it never got finalised
                try { engine.RecognizeAsyncStop(); } catch { /* already stopped */ }
                await Task.WhenAny(completed.Task, Task.Delay(1500)).ConfigureAwait(false);
                try { engine.RecognizeAsyncCancel(); } catch { /* already stopped */ }
                string? last;
                lock (gate) last = tail.Take();
                if (last is not null)
                {
                    lock (gate) clock.Text(DateTime.UtcNow);
                    phrase(last);
                }
                return new DictationResult(end) { HeardText = clock.HeardText };
            }
            catch (Exception ex)
            {
                return new DictationResult(DictationEnd.Failed, PromptLanguage.L("语音识别失败：", "Speech recognition failed: ") + ex.Message + NonAsciiPathHint());
            }
            finally
            {
                engine?.Dispose();
            }
        });
    }

    /// <summary>
    /// Review U1 (12-06): the words heard since the last finalised phrase. A hypothesis that SAPI never turned into
    /// a recognised phrase (the student pressed stop mid-sentence, or the minute ran out) is still handed over.
    /// </summary>
    public sealed class DictationTail
    {
        private string? _pending;

        public void Hypothesis(string? text)
        {
            var t = text?.Trim();
            if (!string.IsNullOrEmpty(t)) _pending = t;
        }

        /// <summary>A phrase was finalised (or rejected): what was pending is no longer the tail.</summary>
        public void Recognized() => _pending = null;

        /// <summary>The unfinalised tail, once; null when there is none.</summary>
        public string? Take()
        {
            var t = _pending;
            _pending = null;
            return t;
        }
    }

    /// <summary>
    /// The installed recogniser for the interface language, else a neutral one; -1 when there is
    /// neither. Another language is never used: it would hear Chinese or English as French.
    /// </summary>
    public static int PickIndex(IReadOnlyList<CultureInfo> installed, string culture)
    {
        var wanted = (culture ?? string.Empty).StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
        for (var i = 0; i < installed.Count; i++)
            if (installed[i].Name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)) return i;
        for (var i = 0; i < installed.Count; i++)
            if (installed[i].Equals(CultureInfo.InvariantCulture)) return i;
        return -1;
    }
}
