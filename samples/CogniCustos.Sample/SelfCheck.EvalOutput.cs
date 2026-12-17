using System.Text.RegularExpressions;
using CogniCustos.Core;
using NAudio.Wave;

namespace CogniCustos.Sample;

/// <summary>
/// Design 34, 5.5 and 10.1 (line B): <c>--voice-file</c> and <c>--reader-evidence</c> start with the build, model and time
/// lines and print no path and no user name. Both run here in this process on made-up files in a folder under the user's
/// temporary folder (so a path that slips through would show the user name), and the rewriting is checked on fixed cases.
/// </summary>
internal static partial class SelfCheck
{
    private static bool EvalOutputChecks()
    {
        var folder = Path.Combine(Scratch.Root, "cc-header-" + Guid.NewGuid().ToString("N")[..6]);
        var home = Path.Combine(folder, "home");
        var was = Console.Out;
        var homeWas = Environment.GetEnvironmentVariable(DataHome.RootVariable);
        try
        {
            Directory.CreateDirectory(home);
            // the commands read the home folder; never the real one from this check
            Environment.SetEnvironmentVariable(DataHome.RootVariable, home);

            (string In, string Out)[] cases =
            [
                (@"C:\Course Files\Some One\a b\file.pdf opened", "file.pdf opened"),   // no user folder here: the package's privacy check reads this file
                ("model D:/models/x/model.gguf, turbo (none)", "model model.gguf, turbo (none)"),
                (@"\\server\share\dir\n.wav", "n.wav"),
                ("Ollama at http://127.0.0.1:11434 did not answer", "Ollama at http://127.0.0.1:11434 did not answer"),
                (@"open eval\evidence\ABC123_L3.pdf", "open ABC123_L3.pdf"),
                ("time  : 2026-12-14 10:00:00 +08:00", "time  : 2026-12-14 10:00:00 +08:00"),
            ];
            var wrong = cases.Where(c => EvalOutput.Pathless(c.In) != c.Out).Select(c => $"'{c.In}' -> '{EvalOutput.Pathless(c.In)}'").ToList();

            // 12-14 review: the user folder goes whole, whatever the slashes, case or long-path prefix, also with nothing after it.
            // A made-up user folder with a space (no user folder written into this file: the package's privacy check reads it)
            const string madeUpHome = @"D:\Home Folders\Ann Lee";
            (string In, string Out)[] homeCases =
            [
                (@"\\?\D:\Home Folders\Ann Lee\x.pdf opened", "x.pdf opened"),
                (@"//?/D:/Home Folders/Ann Lee/x.pdf", "x.pdf"),
                (@"\\.\D:\Home Folders\Ann Lee\a b\c.pdf", "c.pdf"),
                (@"saved in D:\Home Folders\Ann Lee", "saved in <home>"),
                (@"D:\Home Folders\Ann Lee opened", "<home> opened"),
                ("d:/home folders/ann lee/notes/x.pdf", "x.pdf"),
                (@"D:\\Home Folders\\Ann Lee\\x.pdf", "x.pdf"),
                (@"\\?\D:\Other Place\a b\c.pdf", "c.pdf"),
            ];
            wrong.AddRange(homeCases.Where(c => EvalOutput.Pathless(c.In, madeUpHome) != c.Out)
                .Select(c => $"'{c.In}' -> '{EvalOutput.Pathless(c.In, madeUpHome)}'"));
            // the real user folder, put together here at run time, never written down
            var realHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            (string In, string Out)[] realCases =
            [
                (realHome, "<home>"),
                (realHome + @"\a b\z.pdf", "z.pdf"),
                (@"\\?\" + realHome + @"\a b\z.pdf", "z.pdf"),
                (realHome.Replace('\\', '/').ToLowerInvariant() + "/z.pdf", "z.pdf"),
            ];
            wrong.AddRange(realCases.Where(c => EvalOutput.Pathless(c.In) != c.Out)
                .Select(c => $"real user folder case {Array.IndexOf(realCases, c) + 1} is wrong (its output is not printed: it would show the user folder)"));
            var caseCount = cases.Length + homeCases.Length + realCases.Length;

            // one second of silence and a model file that is not there
            var wav = Path.Combine(folder, "silence.wav");
            using (var writer = new WaveFileWriter(wav, new WaveFormat(16000, 16, 1))) writer.Write(new byte[32000], 0, 32000);
            var voice = Captured(() => VoiceCheck.RunFile(["--voice-file", wav, "--speech-model", Path.Combine(folder, "missing-model.bin")]));
            // 12-14 review: the error exits start with the header too: a file that is not there, a wrong format, not a wav at all
            var voiceMissing = Captured(() => VoiceCheck.RunFile(["--voice-file", Path.Combine(folder, "not-there.wav")]));
            var stereo = Path.Combine(folder, "stereo.wav");
            using (var writer = new WaveFileWriter(stereo, new WaveFormat(44100, 16, 2))) writer.Write(new byte[4000], 0, 4000);
            var voiceFormat = Captured(() => VoiceCheck.RunFile(["--voice-file", stereo]));
            var notWav = Path.Combine(folder, "not-a-wav.wav");
            File.WriteAllText(notWav, "made-up text, not audio");
            var voiceNotWav = Captured(() => VoiceCheck.RunFile(["--voice-file", notWav]));
            // 12-14 review of the post-push fixes: --after-llm with a model file that is not there
            var voiceNoLlm = Captured(() => VoiceCheck.RunFile(["--voice-file", wav, "--after-llm", Path.Combine(folder, "not-there.gguf")]));
            var noLlmTold = voiceNoLlm.Contains("llm model not found: not-there.gguf");

            // a made-up page and a model name Ollama cannot have: the run stops after the header, without loading a model
            var pdf = Path.Combine(folder, "made-up-page.pdf");
            BuildTextPdf(pdf, ["A made-up page about stacks. A stack keeps the last item on top."]);
            var evidence = Captured(() => ReaderEvidenceCheck.Run(["--reader-evidence", pdf, "1", "explain", "--model", "made-up-missing:0b"]));
            // 12-14 review: a points file another program holds shut stops the run with one line, not the exception and its path
            var points = Path.Combine(folder, "made-up-points.txt");
            File.WriteAllText(points, "stack||A stack keeps the last item on top.");
            string evidenceBusy;
            using (new FileStream(points, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                evidenceBusy = Captured(() => ReaderEvidenceCheck.Run(["--reader-evidence", pdf, "1", "--points", points, "--model", "made-up-missing:0b"]));
            var busyTold = evidenceBusy.Contains("cannot read a file: IOException");
            // 12-14 review of the post-push fixes: the usage line starts with the header too
            var evidenceUsage = Captured(() => ReaderEvidenceCheck.Run(["--reader-evidence"]));
            var usageTold = evidenceUsage.Contains("usage: --reader-evidence");

            var problems = new List<string>(wrong);
            if (!usageTold) problems.Add("--reader-evidence (usage) does not print the usage line");
            if (!noLlmTold) problems.Add("--voice-file --after-llm (no file) does not say the model file is not there");
            if (!busyTold) problems.Add("--reader-evidence (busy file) does not say it cannot read the file");
            foreach (var (name, output) in new[]
                     {
                         ("--voice-file", voice), ("--voice-file (no file)", voiceMissing), ("--voice-file (stereo)", voiceFormat),
                         ("--voice-file (not a wav)", voiceNotWav), ("--voice-file (no llm file)", voiceNoLlm), ("--reader-evidence", evidence), ("--reader-evidence (busy file)", evidenceBusy), ("--reader-evidence (usage)", evidenceUsage),
                     })
            {
                var lines = output.Replace("\r", "").Split('\n');
                if (lines.Length < 3 || !lines[0].StartsWith("build : ", StringComparison.Ordinal) || !lines[1].StartsWith("model : ", StringComparison.Ordinal)
                    || !lines[2].StartsWith("time  : ", StringComparison.Ordinal))
                    problems.Add($"{name} does not start with build, model, time: '{string.Join(" | ", lines.Take(3))}'");
                if (Regex.IsMatch(output, @"(?<![A-Za-z0-9])[A-Za-z]:[\\/]") || output.Contains(folder, StringComparison.OrdinalIgnoreCase)
                    || output.Contains(AppContext.BaseDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                    || (Environment.UserName.Length >= 3 && output.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase)))
                    problems.Add($"{name} prints a path or the user name");
            }

            foreach (var p in problems) Console.WriteLine("  header: " + p);
            Console.WriteLine($"header   : --voice-file and --reader-evidence start with build, model, time and print no path; {caseCount - wrong.Count}/{caseCount} rewrite cases, ok {problems.Count == 0}");
            return problems.Count == 0;
        }
        catch (Exception ex)
        {
            Console.SetOut(was);
            Console.WriteLine($"header   : FAILED {ex.GetType().Name}: {EvalOutput.Pathless(ex.Message)}");
            return false;
        }
        finally
        {
            Console.SetOut(was);
            Environment.SetEnvironmentVariable(DataHome.RootVariable, homeWas);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { }
        }

        string Captured(Func<int> run)
        {
            var into = new StringWriter();
            Console.SetOut(into);
            try
            {
                run();
            }
            finally
            {
                Console.SetOut(was);
            }

            return into.ToString();
        }
    }
}
