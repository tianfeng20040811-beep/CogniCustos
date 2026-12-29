using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;
using NAudio.Wave;

namespace CogniCustos.Sample;

/// <summary>
/// Design 47, 3-7, the acceptance through the bridge with a made-up speech model: a recording is stopped, the program starts
/// again and goes on, the text is read and kept, and a sentence of it is found with its minute and as not checked.
/// </summary>
internal static partial class SelfCheck
{
    /// <summary><c>--check-lectures</c>: this check alone, in its own throw-away folder. No model is needed.</summary>
    public static int RunLectures()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var root = Path.Combine(Environment.CurrentDirectory, "artifacts", "lecture-check");
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        Directory.CreateDirectory(root);
        Program.BuildAvaloniaApp().SetupWithoutStarting(); // the texts are compiled resources; nothing is shown
        var ok = LectureChecks(root);
        Console.WriteLine(ok ? "OK: lectures" : "CHECK FAIL");
        return ok ? 0 : 1;
    }

    private static bool LectureChecks(string root)
    {
        try
        {
            var folder = Path.Combine(root, "lecture");
            var runtime = CogniCustosRuntime.Create(folder);
            runtime.ClassifyByModel = false;
            runtime.AddModel(new ScriptModel((_, _) => """{"action":"answer","text":"The smallest key is served first."}"""));
            var file = Path.Combine(root, "Week 5 lecture.wav");
            string[] said = ["Welcome back to week five.", "A priority queue serves the smallest key first.", "The heap keeps that order.", "Read chapter six for Monday."];
            // a tone of 4 s every 45 s: pieces in minutes 1, 1, 2, 3
            using (var writer = new WaveFileWriter(file, new WaveFormat(16000, 16, 1)))
                for (var i = 0; i < 150 * 16000; i++)
                    writer.WriteSample(i / 16000 % 45 < 4 && i % 3520 < 2880 ? (float)(0.3 * Math.Sin(2 * Math.PI * 440 * i / 16000)) : 0);

            var heard = 0;
            var gate = new SemaphoreSlim(0);
            Func<float[], string, CancellationToken, Task<string>> model = async (_, language, ct) =>
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
                return language == "en" ? said[heard++] : "wrong language";
            };
            bool Until(Func<bool> done) => SpinWait.SpinUntil(done, TimeSpan.FromSeconds(20));

            var source = new RuntimeShellDataSource(runtime) { LectureModel = model };
            var offer = source.OfferLecture(file);
            source.LectureStart(file, "en");
            var again = source.OfferLecture(file).Problem.Length > 0;
            gate.Release(2);
            var running = Until(() => heard == 2 && source.Lectures() is [{ State: LectureState.Running, DoneMinutes: 0 }]);
            source.LectureStop(source.Lectures()[0].Id);
            var stopped = Until(() => source.Lectures() is [{ State: LectureState.Stopped, Minutes: 3 }]);

            // the program closed and opened again
            var next = new RuntimeShellDataSource(runtime) { LectureModel = model };
            var there = next.Lectures() is [{ State: LectureState.Stopped }];
            var id = next.Lectures()[0].Id;
            gate.Release(10);
            next.LectureResume(id);
            var ready = Until(() => next.Lectures() is [{ State: LectureState.Ready }]);
            var minutes = next.LectureMinutes(id);
            var text = string.Join("|", minutes.Select(m => m.Minute + ":" + m.Text.Replace("\n", "+")));

            // the first minute is left out; the others keep their numbers
            var kept = next.LectureKeepAsync(id, "Week 5", [2, 3]).GetAwaiter().GetResult();
            var row = next.KnowledgeDocuments().SingleOrDefault(d => d.Name == "Week 5");
            var gone = next.Lectures().Count == 0 && !Directory.EnumerateFiles(Path.Combine(runtime.Root, "lectures"), "*.json").Any() && File.Exists(file);
            var reply = next.AskReplyAsync("Which order does the heap keep?", new AskProgress()).GetAwaiter().GetResult();
            var cited = reply?.Sources.Any(s => s is { Name: "Week 5", Origin: KnowledgeOrigin.Recording, Page: 2 }) == true;
            var search = next.Search("heap keeps").Any(r => r is { Recording: true, Page: 2 });
            var without = !next.Search("welcome back").Any();
            var move = DataMove.Plan(runtime.Root); // R8: moving to another computer does not take the recording along
            var stays = move is { Materials.Count: 0, Missing.Count: 0 };

            var ok = offer is { Problem.Length: 0, Minutes: 3 } && again && running && stopped && there && ready && heard == 4
                     && text == $"1:{said[0]}+{said[1]}|2:{said[2]}|3:{said[3]}"
                     && kept.Imported.Count == 1 && row is { Origin: KnowledgeOrigin.Recording, Cloud: false, CanOpen: false, FileMissing: false, Pages: 3 }
                     && gone && cited && search && without && stays;
            Console.WriteLine($"lecture  : offer {offer.Minutes} min {offer.Problem}, twice refused {again}, running {running}, stopped {stopped}, after a restart {there}, " +
                              $"ready {ready} ({heard} pieces: {text}), kept {kept.Imported.Count} {kept.Failure}, row {row?.Origin} cloud {row?.Cloud}, " +
                              $"work files gone {gone}, cited minute 2 {cited}, search {search}, left out {without}, recording stays {stays}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"lecture  : {ex}");
            return false;
        }
    }
}
