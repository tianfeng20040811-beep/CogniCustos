using System.Globalization;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 29, section 7: the speech checks, without a microphone.</summary>
internal static partial class Program
{
    private const int Rate = SpeechGate.SampleRate;

    /// <summary>White noise with this RMS in dBFS.</summary>
    private static float[] Noise(double seconds, double dbfs, int seed)
    {
        var random = new Random(seed);
        var peak = Math.Pow(10, dbfs / 20) * Math.Sqrt(3); // uniform noise: RMS = peak / sqrt(3)
        var samples = new float[(int)(seconds * Rate)];
        for (var i = 0; i < samples.Length; i++) samples[i] = (float)((random.NextDouble() * 2 - 1) * peak);
        return samples;
    }

    /// <summary>A 440 Hz tone with this RMS in dBFS added onto <paramref name="into"/> from <paramref name="at"/> seconds.</summary>
    private static void AddTone(float[] into, double at, double seconds, double dbfs)
    {
        var amplitude = Math.Pow(10, dbfs / 20) * Math.Sqrt(2);
        var start = (int)(at * Rate);
        var count = (int)(seconds * Rate);
        for (var i = 0; i < count && start + i < into.Length; i++) into[start + i] += (float)(amplitude * Math.Sin(2 * Math.PI * 440 * i / Rate));
    }

    /// <summary>Speech-like sound: 180 ms tone, 40 ms quiet, over -55 dBFS noise.</summary>
    private static float[] Talk(double seconds, int seed)
    {
        var samples = Noise(seconds, -55, seed);
        for (var at = 0.0; at + 0.18 <= seconds; at += 0.22) AddTone(samples, at, 0.18, -20);
        return samples;
    }

    private static float[] Join(params float[][] parts) => parts.SelectMany(p => p).ToArray();

    /// <summary>A made-up recorder: hands every frame over at once.</summary>
    private sealed class FakeAudio(float[] samples) : IAudioSource
    {
        public void Start(Action<float[]> frame)
        {
            for (var at = 0; at + SpeechGate.FrameSamples <= samples.Length; at += SpeechGate.FrameSamples)
                frame(samples.AsSpan(at, SpeechGate.FrameSamples).ToArray());
        }

        public void Stop() { }
        public void Dispose() { }
    }

    private static async Task<(SpeechDictation.Outcome Outcome, int Calls, List<string> Said)> FakeDictation(float[] samples, string answer,
        CancellationToken ct = default)
    {
        var calls = 0;
        var said = new List<string>();
        var start = DateTime.UtcNow;
        var ticks = 0;
        var outcome = await SpeechDictation.RunAsync(new FakeAudio(samples), (_, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(answer);
        }, DictationLimits.Default, said.Add, ct, now: () => start + TimeSpan.FromSeconds(samples.Length / (double)Rate + ticks++));
        return (outcome, calls, said);
    }

    private static async Task SpeechChecks()
    {
        await Check("speech: the gate hears tones on noise, not silence or steady noise (design 29, R8/R10)", () =>
        {
            var silent = new float[3 * Rate];
            var noise = Noise(3, -30, 1);
            float[] Tones(double floor, int seed)
            {
                var s = Noise(0.3 + 5 * 0.3 + 4 * 0.15 + 0.3, floor, seed);
                for (var i = 0; i < 5; i++) AddTone(s, 0.3 + i * 0.45, 0.3, -20);
                return s;
            }

            var ok = !SpeechGate.HasSpeech(silent) && !SpeechGate.HasSpeech(noise)
                     && SpeechGate.HasSpeech(Tones(-55, 2)) && SpeechGate.HasSpeech(Tones(-30, 3));
            return Task.FromResult(ok);
        });

        await Check("speech: two sentences a second apart are two segments; 30 s of talk is cut at 25 s (R9)", () =>
        {
            var two = SpeechSegmenter.Split(Join(Noise(0.5, -55, 4), Talk(1.5, 5), Noise(1.0, -55, 6), Talk(1.5, 7), Noise(1.0, -55, 8)));
            var long30 = SpeechSegmenter.Split(Join(Noise(0.5, -55, 9), Talk(30, 10), Noise(1.0, -55, 11)));
            Console.WriteLine($"      two: {two.Count} segments; 30 s: {string.Join(", ", long30.Select(s => (s.Length / (double)Rate).ToString("0.0", CultureInfo.InvariantCulture)))} s");
            return Task.FromResult(two.Count == 2 && long30.Count == 2 && Math.Abs(long30[0].Length / (double)Rate - 25) < 0.05);
        });

        await Check("speech: silence ends as no sound and the model is never called, also when stopped (R11)", async () =>
        {
            var (quiet, calls, _) = await FakeDictation(Noise(3, -60, 12), "should not be asked");
            using var stopped = new CancellationTokenSource();
            stopped.Cancel();
            var (early, earlyCalls, _) = await FakeDictation(new float[2 * Rate], "should not be asked", stopped.Token);
            var (spoken, spokenCalls, said) = await FakeDictation(Join(Noise(0.5, -55, 13), Talk(2, 14), Noise(1.5, -55, 15)), "  add a revision session � ");
            return quiet.Result.End == DictationEnd.NoSound && calls == 0
                   && early.Result.End == DictationEnd.NoSound && earlyCalls == 0
                   && spokenCalls == 1 && said.SequenceEqual(["add a revision session"]) && spoken.Result.HeardText
                   && spoken.Result.End == DictationEnd.Silence;
        });

        await Check("speech: the output keeps the words, drops a wholly bracketed line (R16)", () =>
            Task.FromResult(SpeechText.Clean("讨论�") == "讨论" && SpeechText.Clean("(字幕:J Chong)") == string.Empty
                            && SpeechText.Clean("把 (a) 改成 (b)") == "把 (a) 改成 (b)" && SpeechText.Clean("【音乐】") == string.Empty
                            && SpeechText.Clean("(a) 和 (b)") == "(a) 和 (b)"));

        await Check("speech: the prompt: a word list for small, a sentence for turbo, at most 12 terms and 160 characters (R15)", () =>
        {
            var none = new SpeechOptions(SpeechLanguages.Auto, "zh-CN", []);
            var four = new SpeechOptions(SpeechLanguages.Auto, "zh-CN", ["框选", "提问", "ABC123", "Chapter", "提问"]);
            var many = new SpeechOptions(SpeechLanguages.English, "en-GB", Enumerable.Range(1, 20).Select(i => "Term" + i).ToList());
            var longOnes = new SpeechOptions(SpeechLanguages.Chinese, "zh-CN", Enumerable.Range(1, 12).Select(i => "Software Process " + i).ToList());
            var smallMany = SpeechPrompt.Build(many, turbo: false);
            var ok = SpeechPrompt.Build(none, turbo: false) == string.Empty
                     && SpeechPrompt.Build(none, turbo: true) == "这是学习助手的语音指令。"
                     && SpeechPrompt.Build(four, turbo: false) == "框选，提问，ABC123，Chapter。"
                     && SpeechPrompt.Build(four, turbo: true) == "这是学习助手的语音指令，可能提到框选、提问、ABC123、Chapter。"
                     && smallMany == string.Join(", ", Enumerable.Range(1, 12).Select(i => "Term" + i)) + "."
                     && SpeechPrompt.Build(many, turbo: true).StartsWith("This is a voice command for a study assistant. It may mention Term1, Term2", StringComparison.Ordinal)
                     && SpeechPrompt.Build(longOnes, turbo: true).Length <= SpeechPrompt.MaxChars
                     && SpeechPrompt.Build(longOnes, turbo: false).Length <= SpeechPrompt.MaxChars
                     && SpeechPrompt.PageTerms("The Use Case diagram shows Use Case links. ABC123 covers Use Case and Actors.").Take(2).SequenceEqual(["Use Case", "ABC123"]);
            return Task.FromResult(ok);
        });

        await Check("speech: Traditional characters become Simplified, English stays as it is (12-10 ruling)", () =>
        {
            var chinese = "明天下午3點加一條小組討論";
            var english = "Add a revision session for CPC354W on Friday at 8pm.";
            var ok = SpeechText.IsChinese(chinese, null) && !SpeechText.IsChinese(english, "en")
                     && WhisperSpeechRecognizer.ToSimplified(chinese) == "明天下午3点加一条小组讨论"
                     && WhisperSpeechRecognizer.ToSimplified(english) == english;
            return Task.FromResult(ok);
        });

        await Check("speech: Simplified Chinese words go first only for Chinese, or automatic with an English interface (12-10 ruling)", () =>
        {
            var anchors = string.Join("，", SpeechPrompt.ChineseAnchors);
            var ok = SpeechPrompt.Build(new SpeechOptions(SpeechLanguages.Chinese, "zh-CN", ["ABC123"]), turbo: false) == anchors + "，ABC123。"
                     && SpeechPrompt.Build(new SpeechOptions(SpeechLanguages.Auto, "en-GB", ["Ask"]), turbo: false) == anchors + "，Ask。"
                     && SpeechPrompt.Build(new SpeechOptions(SpeechLanguages.Auto, "zh-CN", ["提问"]), turbo: false) == "提问。"
                     && SpeechPrompt.Build(new SpeechOptions(SpeechLanguages.English, "en-GB", ["Ask"]), turbo: false) == "Ask.";
            return Task.FromResult(ok);
        });

        await Check("speech: turbo runs on a discrete GPU only, says where, and small says turbo waits (P2, R3/R20)", () =>
        {
            var app = Path.Combine(AppContext.BaseDirectory, "speech-p2-" + Guid.NewGuid().ToString("N")[..6]);
            var folder = Path.Combine(app, "models", "speech");
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, SpeechModelCatalog.Small.FileName), "x");
                using var smallOnly = new WhisperSpeechRecognizer(null, app, gpu: () => new SpeechGpu(1, "NVIDIA GeForce RTX 4060 Laptop GPU"));
                var noTurbo = smallOnly.Id == "model:whisper-small" && smallOnly.Detail == SpeechMessages.Ready;
                File.WriteAllText(Path.Combine(folder, SpeechModelCatalog.Turbo.FileName), "x");
                using var onGpu = new WhisperSpeechRecognizer(null, app, gpu: () => new SpeechGpu(1, "NVIDIA GeForce RTX 4060 Laptop GPU"));
                using var noGpu = new WhisperSpeechRecognizer(null, app, gpu: () => null);
                var installer = new BuiltInModelInstaller(Path.Combine(app, "models"), SpeechModelCatalog.Turbo, folderName: SpeechModelCatalog.FolderName);
                var ok = noTurbo
                         && onGpu.Id == "model:whisper-turbo" && onGpu.Detail.Contains("RTX 4060", StringComparison.Ordinal) && onGpu.IsAvailable
                         && noGpu.Id == "model:whisper-small" && noGpu.Detail == SpeechMessages.TurboIdle
                         && LlamaModelProvider.IsDiscrete("NVIDIA GeForce RTX 4060 Laptop GPU") && !LlamaModelProvider.IsDiscrete("Intel(R) UHD Graphics")
                         && installer.ModelPath == Path.Combine(folder, SpeechModelCatalog.Turbo.FileName);
                return Task.FromResult(ok);
            }
            finally
            {
                try { Directory.Delete(app, true); } catch { }
            }
        });

        await Check("speech: a model put in after the recogniser was made is found without making it again (design 60, R4)", () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "speech-r4-" + Guid.NewGuid().ToString("N")[..6]);
            var models = Path.Combine(root, "data", "models");
            var app = Path.Combine(root, "app");
            Directory.CreateDirectory(app);
            var variable = Environment.GetEnvironmentVariable(SpeechModelCatalog.PathVariable);
            try
            {
                Environment.SetEnvironmentVariable(SpeechModelCatalog.PathVariable, null);
                using var whisper = new WhisperSpeechRecognizer(models, app, gpu: () => null);
                var before = whisper.ModelPath is null && !whisper.IsAvailable && whisper.Detail.Length > 0;
                var file = Path.Combine(models, SpeechModelCatalog.FolderName, SpeechModelCatalog.Small.FileName);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "x");
                var after = whisper.ModelPath == file && whisper.IsAvailable && whisper.Detail == SpeechMessages.Ready;
                whisper.Reload();
                return Task.FromResult(before && after && whisper.Failure is null);
            }
            finally
            {
                Environment.SetEnvironmentVariable(SpeechModelCatalog.PathVariable, variable);
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("speech: the GPU guard trips above 6 s and 1.5 x the recording, whichever is larger (12-10 ruling)", () =>
            !SpeechGpuGuard.TooSlow(TimeSpan.FromSeconds(5.9), 1) && SpeechGpuGuard.TooSlow(TimeSpan.FromSeconds(6.1), 1)
            && !SpeechGpuGuard.TooSlow(TimeSpan.FromSeconds(14), 10) && SpeechGpuGuard.TooSlow(TimeSpan.FromSeconds(15.5), 10)
            && SpeechMessages.GpuSlow(20, 3).Length > 0 && SpeechMessages.NoGpuLibrary.Length > 0 ? Task.FromResult(true) : Task.FromResult(false));

        await Check("speech: a missing local model falls back to Windows and says why (R5, R19)", () =>
        {
            var whisper = new WhisperSpeechRecognizer(null, null, modelPath: Path.Combine(AppContext.BaseDirectory, "no-such-model.bin"));
            var voice = new VoiceInput(new FakeSpeech("system", true, "system ok", "from system"), whisper, preferModel: true);
            var chosen = voice.UseModel(true);
            return Task.FromResult(voice.Active.Id == "system" && voice.WantsModel && !voice.PreferModel
                                   && voice.FallbackReason == whisper.Detail && whisper.Detail.Contains("no-such-model.bin", StringComparison.Ordinal)
                                   && chosen == whisper.Detail);
        });

        await Check("speech: made-up English speech comes back with its words (skipped without a model or an English voice)", async () =>
        {
            var model = SpeechModelCatalog.Locate(SpeechModelCatalog.Small, null, AppContext.BaseDirectory, out var expected);
            if (model is null)
            {
                Console.WriteLine("      SKIP speech: 没有模型文件 " + expected);
                return true;
            }

            var samples = Synthesise("Add a revision session on Friday at eight pm");
            if (samples is null)
            {
                Console.WriteLine("      SKIP speech: 没有英文合成语音");
                return true;
            }

            using var whisper = new WhisperSpeechRecognizer(null, null, modelPath: model);
            var text = (await whisper.TranscribeAsync(SpeechSegmenter.PadShort(samples), null)).Text;
            Console.WriteLine("      heard: " + text);
            return text.Contains("revision", StringComparison.OrdinalIgnoreCase) && text.Contains("friday", StringComparison.OrdinalIgnoreCase);
        });
    }

    /// <summary>Design 47, 3-6: words heard as others of the same sound, and what must stay as it was said.</summary>
    private static async Task HeardWordChecks()
    {
        var fix = new HomophoneFix(["框选", "未核对", "待确认", "资料精读", "知识库", "知识库配置", "学校门户", .. HomophoneFix.StudyTerms, "Reader", "提"], ["ABC123", "CAT 304"]);

        await Check("heard words: a known word heard as another of the same sound is put right (47 3-6, R2)", () =>
        {
            (string Heard, string Text, int Changes)[] cases =
            [
                ("把取消狂选这个按钮给它去了吧", "把取消框选这个按钮给它去了吧", 1),
                ("AI 为核对，让用户学的不是很放心", "AI 未核对，让用户学的不是很放心", 1),
                ("资料精度的三栏可以收起来吗", "资料精读的三栏可以收起来吗", 1),
                ("打开知识库配制和资料精度", "打开知识库配置和资料精读", 2),
                ("把框选取消掉", "把框选取消掉", 0),
            ];
            var wrong = cases.Where(c => fix.Fix(c.Heard) is var r && (r.Text != c.Text || r.Changes.Count != c.Changes)).ToList();
            foreach (var c in wrong) Console.WriteLine($"      {c.Heard} → {fix.Fix(c.Heard).Text}");
            return Task.FromResult(wrong.Count == 0 && fix.Fix("狂选").Changes.SequenceEqual([new HeardChange("狂选", "框选")]));
        });

        await Check("heard words: ordinary sentences stay as they were said (47 3-6: rather not than wrong)", () =>
        {
            string[] said =
            [
                "我应该要早一点起床才对", "这是应该的不用跟我客气", "气球放气以后就飞走了", "帮我把明天的会议改到星期五下午三点", "这个设计看起来很简洁",
                "下一章和上一章有什么关系", "这一段不清楚再讲一遍", "图书馆旁边那家店的咖啡很便宜", "老师今天讲得太快我没听懂", "请帮我翻译这一页",
                "还有几个作业没有做完", "给我出三道选择题", "牛顿第二定律讲的是力和加速度的关系", "我们约在食堂门口见面", "他从来不迟到就是有时候忘了带书",
                "下课以后我想先去买点水果", "外面下雨了你记得带伞", "我和室友商量好了轮流打扫房间", "把后天的约会往后挪半个小时", "add a revision session on Friday",
            ];
            var changed = said.Where(s => fix.Fix(s) is var r && (r.Changes.Count > 0 || r.Text != s)).ToList();
            foreach (var s in changed) Console.WriteLine($"      {s} → {fix.Fix(s).Text}");
            return Task.FromResult(changed.Count == 0);
        });

        await Check("heard words: two words of one sound change nothing, and none is needed (47 3-6, R2)", () =>
        {
            var two = new HomophoneFix(["精读", "精度"], []);
            return Task.FromResult(two.Fix("资料经度").Changes.Count == 0 && HomophoneFix.None.Fix("狂选") is { Text: "狂选", Changes.Count: 0 }
                                   && new HomophoneFix(["框选"], []).Fix("矿宣").Changes.Count == 0); // no character in common
        });

        await Check("heard words: a course code said digit by digit is written as the known code (47 3-6, R3)", () =>
        {
            (string Heard, string Text)[] cases =
            [
                ("A B C 一二三的作业什么时候交", "ABC123的作业什么时候交"), ("abc 123 quiz", "ABC123 quiz"), ("CAT三零四在哪里上课", "CAT304在哪里上课"),
                ("ABC 123 的作业", "ABC 123 的作业"), ("ABC123", "ABC123"), ("XYZ 一二三", "XYZ 一二三"), ("we meet at 304", "we meet at 304"),
            ];
            var wrong = cases.Where(c => fix.Fix(c.Heard).Text != c.Text).ToList();
            foreach (var c in wrong) Console.WriteLine($"      {c.Heard} → {fix.Fix(c.Heard).Text}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("heard words: Malay stays the chosen speech language; anything unknown is automatic", () => Task.FromResult(
            SpeechLanguages.Of("ms") == "ms" && SpeechLanguages.Of("fr") == "auto"
            && SpeechPrompt.Build(new SpeechOptions("ms", "zh-CN", ["ABC123"]), turbo: false) == "ABC123."));
    }

    /// <summary>16 kHz mono from an English Windows voice, or null when there is none.</summary>
    private static float[]? Synthesise(string sentence)
    {
#pragma warning disable CA1416 // Windows only, like the program
        using var synth = new System.Speech.Synthesis.SpeechSynthesizer();
        var voice = synth.GetInstalledVoices().FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName == "en");
        if (voice is null) return null;
        synth.SelectVoice(voice.VoiceInfo.Name);
        using var stream = new MemoryStream();
        synth.SetOutputToAudioStream(stream, new System.Speech.AudioFormat.SpeechAudioFormatInfo(Rate,
            System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono));
        synth.Speak(sentence);
        synth.SetOutputToNull();
#pragma warning restore CA1416
        var bytes = stream.ToArray();
        var samples = new float[bytes.Length / 2];
        for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
        return samples;
    }
}
