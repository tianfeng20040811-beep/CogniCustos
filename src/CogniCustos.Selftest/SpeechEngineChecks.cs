using CogniCustos.Adapters;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 50, C5: which speech model answers the next press, without restarting. No model file, no graphics card, no microphone.</summary>
internal static partial class Program
{
    /// <summary>A clock the check moves by hand, so a slow graphics card takes no time here.</summary>
    private sealed class HandClock : TimeProvider
    {
        public TimeSpan Now { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.Ticks;
    }

    /// <summary>Speech models that only write down what was asked of them: "load small", "run turbo zh", "close small".</summary>
    private sealed class FakeSpeechRuntime : ISpeechRuntime
    {
        public List<string> Log { get; } = [];
        public bool ProcessorOnly { get; set; }

        /// <summary>What a run does: the model's name in, the text and language out; may throw or wait.</summary>
        public Func<string, Task<(string Text, string Language)>> Run { get; set; } = name => Task.FromResult((name + " heard this", "en"));
        public Func<string, bool> Loads { get; set; } = _ => true;

        /// <summary>How long a load takes.</summary>
        public TimeSpan LoadTime { get; set; }

        public ISpeechEngine Load(string path, SpeechGpu? gpu, bool gpuLater)
        {
            var name = Path.GetFileName(path) == SpeechModelCatalog.Turbo.FileName ? "turbo" : "small";
            Thread.Sleep(LoadTime);
            Log.Add($"load {name}{(gpu is null ? "" : " on " + gpu.Index)}{(gpu is null && gpuLater ? ", card later" : "")}");
            return Loads(name) ? new Engine(this, name) : throw new InvalidOperationException("made up: " + name + " does not load");
        }

        private sealed class Engine(FakeSpeechRuntime owner, string name) : ISpeechEngine
        {
            private bool _closed;

            public async Task<(string Text, string Language)> RunAsync(float[] samples, string language, string prompt, bool shortWindow, CancellationToken ct)
            {
                ObjectDisposedException.ThrowIf(_closed, this);
                owner.Log.Add($"run {name} {language}");
                var said = await owner.Run(name).ConfigureAwait(false);
                ObjectDisposedException.ThrowIf(_closed, this); // let go in the middle of a sentence
                return said;
            }

            public void Dispose()
            {
                _closed = true;
                owner.Log.Add("close " + name);
            }
        }
    }

    private static async Task SpeechEngineChecks()
    {
        var card = new SpeechGpu(1, "NVIDIA GeForce RTX 4060 Laptop GPU");

        // a models folder with these files (a made-up byte each), a recogniser over it, and the words it was asked for
        async Task<bool> With(string[] files, Func<WhisperSpeechRecognizer, FakeSpeechRuntime, HandClock, Action<SpeechGpu?>, string, Task<bool>> check)
        {
            var root = Path.Combine(Scratch.Root, "speech-c5-" + Guid.NewGuid().ToString("N")[..8]);
            var folder = Path.Combine(root, SpeechModelCatalog.FolderName);
            Directory.CreateDirectory(folder);
            var variable = Environment.GetEnvironmentVariable(SpeechModelCatalog.PathVariable);
            Environment.SetEnvironmentVariable(SpeechModelCatalog.PathVariable, null);
            try
            {
                foreach (var file in files) await File.WriteAllTextAsync(Path.Combine(folder, file), "x");
                var fake = new FakeSpeechRuntime();
                var clock = new HandClock();
                SpeechGpu? inUse = null;
                using var whisper = new WhisperSpeechRecognizer(root, null, gpu: () => inUse, gpuLater: () => true, runtime: fake, clock: clock);
                var ok = await check(whisper, fake, clock, g => inUse = g, folder);
                if (!ok) Console.WriteLine("      " + string.Join("; ", fake.Log) + " | " + whisper.Detail);
                return ok;
            }
            finally
            {
                Environment.SetEnvironmentVariable(SpeechModelCatalog.PathVariable, variable);
                try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        string small = SpeechModelCatalog.Small.FileName, turbo = SpeechModelCatalog.Turbo.FileName;
        var sound = new float[Rate * 3];

        await Check("speech C5: turbo downloaded after small was used answers the next press, without restarting; small is let go", () => With([small], async (whisper, fake, _, use, folder) =>
        {
            whisper.Renew();
            var first = await whisper.TranscribeAsync(sound, "en");
            use(card);                                                               // the built-in model answered on the card
            await File.WriteAllTextAsync(Path.Combine(folder, turbo), "x");          // and turbo came in
            whisper.Reload(SpeechModelCatalog.Turbo);
            var row = whisper.Id == "model:whisper-turbo" && whisper.Detail == SpeechMessages.OnGpu(card.Name);
            whisper.Renew();
            var second = await whisper.TranscribeAsync(sound, "en");
            return row && first.Text == "small heard this" && second.Text == "turbo heard this"
                   && fake.Log.SequenceEqual(["load small, card later", "run small en", "close small", "load turbo on 1", "run turbo en"]);
        }));

        await Check("speech C5: whoever is recognising keeps its model until it has finished", () => With([small], async (whisper, fake, _, use, folder) =>
        {
            var gate = new TaskCompletionSource<(string, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
            fake.Run = name => name == "small" ? gate.Task : Task.FromResult(("turbo heard this", "en"));
            var running = whisper.TranscribeAsync(sound, "en");
            use(card);
            await File.WriteAllTextAsync(Path.Combine(folder, turbo), "x");
            whisper.Reload(SpeechModelCatalog.Turbo);
            whisper.Renew();
            var other = await whisper.TranscribeAsync(sound, "en");
            var kept = !fake.Log.Contains("close small");
            gate.SetResult(("small finished", "en"));
            var said = await running;
            return kept && said.Text == "small finished" && other.Text == "turbo heard this" && fake.Log[^1] == "close small";
        }));

        await Check("speech C5: hardware acceleration turned off, or the turbo file deleted, is back to small at the next press", () => With([small, turbo], async (whisper, fake, _, use, folder) =>
        {
            use(card);
            await whisper.TranscribeAsync(sound, "en");
            use(null);
            var row = whisper.Id == "model:whisper-small" && whisper.Detail == SpeechMessages.TurboIdle;
            whisper.Renew();
            await whisper.TranscribeAsync(sound, "en");
            use(card);
            whisper.Renew();
            await whisper.TranscribeAsync(sound, "en");
            File.Delete(Path.Combine(folder, turbo));
            whisper.Renew();
            await whisper.TranscribeAsync(sound, "en");
            whisper.Renew(); // nothing changed: the model stays
            await whisper.TranscribeAsync(sound, "en");
            return row && whisper.Detail == SpeechMessages.Ready
                   && string.Join(" ", fake.Log.Where(l => l.StartsWith("run", StringComparison.Ordinal)).Select(l => l.Split(' ')[1])) == "turbo small turbo small small"
                   && fake.Log.Count(l => l.StartsWith("load", StringComparison.Ordinal)) == 4 && fake.Log.Count(l => l.StartsWith("close", StringComparison.Ordinal)) == 3;
        }));

        await Check("speech C5: a card that is too slow really hands over to small, and the row says so; the closed model is not used again (R14)", () => With([small, turbo], async (whisper, fake, clock, use, _) =>
        {
            use(card);
            fake.Run = name =>
            {
                if (name == "turbo") clock.Now += TimeSpan.FromSeconds(20);
                return Task.FromResult(name == "turbo" ? ("bonjour", "fr") : ("small heard this", "en")); // neither Chinese nor English: asked once more
            };
            var said = await whisper.TranscribeAsync(sound, null);
            whisper.Renew();
            await whisper.TranscribeAsync(sound, "en");
            return said.Text == "small heard this" && whisper.Id == "model:whisper-small"
                   && whisper.Detail == SpeechMessages.GpuFailed(SpeechMessages.GpuSlow(20, 3))
                   && fake.Log.SequenceEqual(["load turbo on 1", "run turbo auto", "close turbo", "load small, card later", "run small zh", "run small en"]);
        }));

        await Check("speech C5: a slow card keeps turbo when small is not here, and a sentence heard once is not lost", async () =>
            await With([turbo], async (whisper, fake, clock, use, _) =>
            {
                use(card);
                fake.Run = _ => { clock.Now += TimeSpan.FromSeconds(20); return Task.FromResult(("slow but there", "en")); };
                await whisper.TranscribeAsync(sound, "en");
                var said = await whisper.TranscribeAsync(sound, "en");
                return said.Text == "slow but there" && whisper.IsAvailable && fake.Log.SequenceEqual(["load turbo on 1", "run turbo en", "run turbo en"]);
            })
            && await With([small, turbo], async (whisper, fake, clock, use, _) =>
            {
                use(card);
                fake.Loads = name => name == "turbo";
                fake.Run = _ => { clock.Now += TimeSpan.FromSeconds(20); return Task.FromResult(("bonjour", "fr")); };
                var said = await whisper.TranscribeAsync(sound, null);
                return said.Text == "bonjour" && !whisper.IsAvailable; // small does not load either: Windows from the next press
            })
            && await With([small, turbo], async (whisper, fake, clock, use, _) =>
            {
                use(card);
                fake.Run = name =>
                {
                    if (name == "small") throw new InvalidOperationException("made up: small loads and then fails");
                    clock.Now += TimeSpan.FromSeconds(20);
                    return Task.FromResult(("bonjour", "fr"));
                };
                var said = await whisper.TranscribeAsync(sound, null);
                return said.Text == "bonjour" && !whisper.IsAvailable && fake.Log[^1] == "close small";
            }));

        await Check("speech C5: turbo failing at its first sentence is asked of small; small failing leaves it to Windows until it is downloaded or chosen again", () => With([small, turbo], async (whisper, fake, _, use, _) =>
        {
            use(card);
            fake.Run = name => name == "turbo" ? throw new InvalidOperationException("made up: no memory on the card") : Task.FromResult(("small heard this", "en"));
            var said = await whisper.TranscribeAsync(sound, "en");
            var handed = said.Text == "small heard this" && whisper.Detail.Contains("no memory on the card", StringComparison.Ordinal);
            // turbo downloaded again: the failure of the old file is forgotten
            whisper.Reload(SpeechModelCatalog.Turbo);
            fake.Run = _ => throw new InvalidOperationException("made up: nothing works");
            whisper.Renew();
            var failed = false;
            try { await whisper.TranscribeAsync(sound, "en"); } catch (InvalidOperationException) { failed = true; }
            var windows = !whisper.IsAvailable && whisper.Failure is not null;
            fake.Run = name => Task.FromResult((name + " heard this", "en"));
            whisper.Reload();
            whisper.Renew();
            var again = await whisper.TranscribeAsync(sound, "en");
            // choosing the local model again does not go back to a card that failed (12-10 ruling)
            return handed && failed && windows && whisper.IsAvailable && again.Text == "small heard this";
        }));

        await Check("speech C5: with the processor's library already loaded turbo waits for the next start, and the row says that", () => With([small, turbo], async (whisper, fake, _, use, _) =>
        {
            fake.ProcessorOnly = true;
            var idle = whisper.Detail == SpeechMessages.TurboIdle;
            use(card);
            whisper.Renew();
            var said = await whisper.TranscribeAsync(sound, "en");
            return idle && said.Text == "small heard this" && whisper.Detail == SpeechMessages.TurboNextStart && !fake.Log.Any(l => l.Contains("turbo", StringComparison.Ordinal));
        }));

        await Check("speech C5: a press of the microphone looks again at which model is wanted, and a failed sentence is said in the student's words", async () =>
        {
            if (!MicrophoneCapture.HasDevice)
            {
                Console.WriteLine("      SKIP no microphone on this computer");
                return true;
            }

            var root = Path.Combine(Scratch.Root, "speech-c5-" + Guid.NewGuid().ToString("N")[..8]);
            var folder = Path.Combine(root, SpeechModelCatalog.FolderName);
            Directory.CreateDirectory(folder);
            var was = Console.Error;
            var log = new StringWriter();
            try
            {
                foreach (var file in new[] { small, turbo }) await File.WriteAllTextAsync(Path.Combine(folder, file), "x");
                var fake = new FakeSpeechRuntime();
                SpeechGpu? inUse = null;
                // the sound comes from the check, not from the microphone
                using var whisper = new WhisperSpeechRecognizer(root, null, () => new FakeAudio(Join(Talk(2, 3), Noise(4, -55, 4))), gpu: () => inUse, runtime: fake);
                var said = new List<string>();
                // the call comes back at once while the model loads, and what is said meanwhile is recognised
                fake.LoadTime = TimeSpan.FromMilliseconds(700);
                var called = System.Diagnostics.Stopwatch.StartNew();
                var pressed = whisper.DictateAsync("en-GB", new DictationLimits(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15)), said.Add);
                var atOnce = called.ElapsedMilliseconds < 500;
                await pressed;
                fake.LoadTime = TimeSpan.Zero;
                async Task<DictationResult> Press() => await whisper.DictateAsync("en-GB", new DictationLimits(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15)), said.Add);
                inUse = card;
                await Press();
                Console.SetError(log);
                fake.Run = _ => throw new InvalidOperationException("Failed to process the audio");
                var failed = await Press();
                Console.SetError(was);
                Console.WriteLine($"      back at once {atOnce}; {string.Join(" / ", said)}; {failed.End}: {failed.Error}");
                return atOnce && said.Count >= 2 && said[0] == "small heard this" && said[^1] == "turbo heard this"
                       && failed.End == DictationEnd.Failed && failed.Error == SpeechMessages.NotRecognised && log.ToString().Contains("Failed to process", StringComparison.Ordinal);
            }
            finally
            {
                Console.SetError(was);
                try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        });
    }
}
