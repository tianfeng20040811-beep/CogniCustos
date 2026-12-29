using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace CogniCustos.Selftest;

/// <summary>Design 47, 3-7: a recording into text. Made-up sound and a made-up speech model; nothing is recorded or recognised here.</summary>
internal static partial class Program
{
    /// <summary>A recording handed over as frames of 20 ms, as the reader does.</summary>
    private sealed class MadeLecture(float[] samples) : ILectureAudio
    {
        public double Seconds => samples.Length / (double)Rate;
        public IEnumerable<float[]> Frames() => samples.Chunk(SpeechGate.FrameSamples).Where(f => f.Length == SpeechGate.FrameSamples);
    }

    private static LectureJob MadeJob(MadeLecture audio) =>
        new("0123456789abcdef", @"C:\made-up\week 5.m4a", "week 5.m4a", 1000, DateTime.UtcNow, audio.Seconds, DateTimeOffset.Now);

    private static async Task LectureChecks()
    {
        await Check("lecture: cut at pauses into pieces of at most 28 seconds, the silent stretches left out (47 3-7, R3)", () =>
        {
            // 6 s of speech, 20 s of nothing, 21 s of speech, a pause between sentences, 35 s of speech without one, 15 s of nothing,
            // then two short sentences, which stay together
            var sound = Join(Talk(6, 1), Noise(20, -70, 2), Talk(21, 3), Noise(0.6, -55, 4), Talk(35, 5), new float[15 * Rate], Talk(3, 6), Noise(0.6, -55, 7), Talk(3, 8));
            var cutter = new LectureCutter();
            var pieces = sound.Chunk(SpeechGate.FrameSamples).Where(f => f.Length == SpeechGate.FrameSamples).Select(cutter.Push).ToList()
                .Append(cutter.Flush()).OfType<LectureSound>().ToList();
            Console.WriteLine("      " + string.Join(", ", pieces.Select(p => $"{p.Start:0.0}–{p.End:0.0}")));
            bool At(int i, double from, double to) => Math.Abs(pieces[i].Start - from) < 0.5 && Math.Abs(pieces[i].End - to) < 0.5;
            return Task.FromResult(pieces.Count == 5 && pieces.All(p => p.Samples.Length <= 28 * Rate)
                && At(0, 0, 6) && At(1, 26, 47) && Math.Abs(pieces[2].Start - 47.6) < 0.5 && pieces[2].End is > 67 and < 76
                && At(3, pieces[2].End, 82.6) && At(4, 97.6, 104.2));
        });

        await Check("lecture: stopped halfway and gone on from what is on disk, nothing twice and nothing lost (47 3-7, R4)", async () =>
        {
            var own = Path.Combine(Path.GetTempPath(), "cc-lecture-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var audio = new MadeLecture(Join(Talk(5, 1), new float[70 * Rate], Talk(5, 2), new float[5 * Rate], Talk(5, 3), new float[60 * Rate], Talk(5, 4)));
                async Task<LectureJob> Run(LectureJob job, LectureStore store, List<int> asked, int stopAfter)
                {
                    using var stop = new CancellationTokenSource();
                    var saves = 0;
                    try
                    {
                        return await LectureTranscriber.RunAsync(job, audio, (samples, _) =>
                        {
                            asked.Add(samples.Length);
                            return Task.FromResult($"Sentence {job.Pieces.Count + asked.Count}.");
                        }, new LectureTurn(), j =>
                        {
                            store.Save(j);
                            if (++saves == stopAfter) stop.Cancel();
                        }, stop.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        return store.Load(job.Id)!; // as the next start of the program finds it
                    }
                }

                var whole = await Run(MadeJob(audio), new LectureStore(Path.Combine(own, "whole")), [], 0);
                var store = new LectureStore(Path.Combine(own, "halves"));
                List<int> first = [], second = [];
                var half = await Run(MadeJob(audio), store, first, 2);
                var full = await Run(half, store, second, 0);
                var minutes = LectureText.Minutes(full);
                Console.WriteLine($"      first run {first.Count} pieces to {half.Position:0.0} s, second {second.Count}; minutes: {string.Join(" / ", minutes.Select(m => m.Replace("\n", " + ")))}");
                store.Delete(full.Id);
                return !half.Done && half.Pieces.Count == 2 && first.Count == 2 && second.Count == 2 && full is { Done: true, Failure: null }
                    && full.Pieces.Select(p => (Math.Round(p.Start, 2), Math.Round(p.End, 2), p.Text))
                        .SequenceEqual(whole.Pieces.Select(p => (Math.Round(p.Start, 2), Math.Round(p.End, 2), p.Text)))
                    && minutes is ["Sentence 1.", "Sentence 2.\nSentence 3.", "Sentence 4."] && store.List().Count == 0
                    && store.Load("..\\outside") is null;
            }
            finally
            {
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("lecture: three of the same in a row keep the first, two stay (47 3-7, R3)", () =>
        {
            static LecturePiece P(int at, string text) => new(at, at + 5, text);
            var thinned = LectureText.WithoutRepeats([P(0, "Thank you."), P(10, "thank you"), P(20, "Thank you!"), P(30, "The queue."), P(40, "The queue."), P(50, "Thank you.")]);
            var tidy = LectureText.Tidy("好的。好的。好的。好的。今天讲队列。对。对。");
            var english = LectureText.Tidy("Yes. Yes. Yes. The value is 3.5 here.");
            Console.WriteLine($"      {string.Join(" | ", thinned.Select(p => p.Text))} / {tidy} / {english}");
            return Task.FromResult(thinned.Select(p => p.Start).SequenceEqual([0.0, 30, 40, 50]) && tidy == "好的。今天讲队列。对。对。"
                && english == "Yes. The value is 3.5 here.");
        });

        await Check("lecture: the microphone goes first; the piece in progress is done again afterwards (47 3-7, R4)", async () =>
        {
            var audio = new MadeLecture(Join(Talk(5, 1), new float[5 * Rate], Talk(5, 2)));
            var turn = new LectureTurn();
            var calls = 0;
            var held = new TaskCompletionSource();
            IDisposable? microphone = null;
            var run = LectureTranscriber.RunAsync(MadeJob(audio), audio, async (_, ct) =>
            {
                if (++calls == 1)
                {
                    microphone = turn.Hold(); // the student presses the microphone while the first piece is being recognised
                    held.SetResult();
                    await Task.Delay(Timeout.Infinite, ct);
                }

                return "Heard " + calls + ".";
            }, turn, _ => { }, CancellationToken.None);
            await held.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await Task.Delay(100);
            var waited = calls == 1 && !run.IsCompleted;
            microphone!.Dispose();
            var done = await run.WaitAsync(TimeSpan.FromSeconds(10));
            return waited && done.Pieces.Select(p => p.Text).SequenceEqual(["Heard 2.", "Heard 3."]);
        });

        await Check("lecture: wav, mp3 and m4a are read as 16 kHz mono, any number of channels (47 3-7, R2)", () =>
        {
            var own = Path.Combine(Path.GetTempPath(), "cc-recording-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(own);
            try
            {
                var wav = Path.Combine(own, "a.wav");
                // 6 s, 44.1 kHz stereo: a tone in the left channel only, silent from 2 s to 4 s
                using (var writer = new WaveFileWriter(wav, new WaveFormat(44100, 16, 2)))
                    for (var i = 0; i < 6 * 44100; i++)
                    {
                        writer.WriteSample(i / 44100 is 2 or 3 ? 0 : (float)(0.5 * Math.Sin(2 * Math.PI * 440 * i / 44100)));
                        writer.WriteSample(0);
                    }

                MediaFoundationApi.Startup();
                using (var read = new WaveFileReader(wav)) MediaFoundationEncoder.EncodeToMp3(read, Path.Combine(own, "b.mp3"), 128000);
                using (var read = new WaveFileReader(wav)) MediaFoundationEncoder.EncodeToAac(read, Path.Combine(own, "c.m4a"), 128000);
                File.WriteAllText(Path.Combine(own, "d.mp3"), "not a recording");
                var ok = true;
                foreach (var name in new[] { "a.wav", "b.mp3", "c.m4a" })
                {
                    var reader = new RecordingReader(Path.Combine(own, name));
                    var sound = reader.Frames().SelectMany(f => f).ToArray();
                    double Loud(double from, double to) => Math.Sqrt(sound[(int)(from * Rate)..(int)(to * Rate)].Average(s => (double)s * s));
                    var (first, middle, last) = (Loud(0.5, 1.5), Loud(2.5, 3.5), Loud(4.5, 5.5));
                    Console.WriteLine($"      {name}: {reader.Seconds:0.00} s, {sound.Length / (double)Rate:0.00} s read; {first:0.000} {middle:0.000} {last:0.000}");
                    // half of 0.5 / sqrt(2): the other channel is silent
                    ok &= Math.Abs(reader.Seconds - 6) < 0.2 && Math.Abs(sound.Length / (double)Rate - 6) < 0.2
                          && Math.Abs(first - 0.177) < 0.02 && middle < 0.01 && Math.Abs(last - 0.177) < 0.02;
                }

                var refused = false;
                try { _ = new RecordingReader(Path.Combine(own, "d.mp3")).Seconds; }
                catch (Exception) { refused = true; }
                return Task.FromResult(ok && refused && RecordingReader.IsRecording("X.M4A") && !RecordingReader.IsRecording("x.pdf"));
            }
            finally
            {
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("lecture: the text is found by its minute and quoted as not checked, never as a page (47 3-7, R6)", async () =>
        {
            var own = Path.Combine(Path.GetTempPath(), "cc-lecture-kb-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(own);
            try
            {
                var db = Path.Combine(own, "kb.db");
                var kb = new SqliteKnowledgeBase(db);
                kb.Import(new MaterialImport("Week 5 lecture", PageWords.Recording, null, ["Welcome back.", "", "A priority queue serves the smallest key first."]) { Cloud = false });
                kb.Import(new MaterialImport("Queues.pdf", "material", null, ["A plain queue serves whoever came first."]));
                var minute = (await kb.SearchAsync("priority queue smallest key"))[0];
                var page = (await kb.SearchAsync("plain queue whoever came"))[0];
                string Line(string code)
                {
                    using (PromptLanguage.AnswerIn(code))
                        return AnswerSource.Line([new AnswerSource(1, "Week 5 lecture", minute.Kind!, null, 3, 1, "keyword"), new AnswerSource(2, "Queues.pdf", "material", null, 1, 2, "keyword")]);
                }

                var before = PromptLanguage.Code;
                PromptLanguage.Set("zh");
                var forModel = PageWords.ForModel(minute) + "|" + PageWords.ForModel(page);
                PromptLanguage.Set("en");
                var forEnglish = PageWords.ForModel(minute) + "|" + PageWords.ForModel(page);
                PromptLanguage.Set(before);
                Console.WriteLine($"      {forModel}\n      {forEnglish}\n      {Line("zh")}\n      {Line("en")}");
                // the same recording once more under a new title: one document, with the title given now; never another material's
                var file = Path.Combine(own, "rec.m4a");
                kb.Import(new MaterialImport("Lecture A", PageWords.Recording, file, ["One."]));
                var titled = kb.Import(new MaterialImport("Lecture B", PageWords.Recording, file, ["Two."])).Name;
                var taken = kb.Import(new MaterialImport("Queues.pdf", PageWords.Recording, file, ["Three."])).Name;
                Console.WriteLine($"      again: {titled} / {taken}");
                return titled == "Lecture B" && taken == "Lecture B" && minute is { Kind: PageWords.Recording, Page: 3 } && page is { Kind: "material", Page: 1 }
                    && forModel == " 第 3 分钟（录音转写，没核对过，可能有听错的字）| 第 1 页"
                    && forEnglish == " minute 3 (transcript of a recording, not checked, may contain misheard words)| p.1"
                    && Line("zh") == "出处：Week 5 lecture 第 3 分钟（录音转写，未核对）；Queues.pdf 第 1 页"
                    && Line("en") == "Sources: Week 5 lecture min 3 (transcript, not checked); Queues.pdf p. 1";
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
