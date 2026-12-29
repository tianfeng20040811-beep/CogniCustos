using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Testing;

namespace CogniCustos.Selftest;

/// <summary>Design 22a, section 5: tests/calendar-cases.txt with a scripted model and the 12-10 transcriptions as the pictures' text.</summary>
internal static partial class Program
{
    /// <summary>Answers the frame call of a turn with that turn's scripted frame, and the normal chat with its scripted reply.</summary>
    private sealed class CaseModel : IConstrainedModelProvider
    {
        public string? NextFrame;
        public string? NextReply;
        public string Id => "builtin:case-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) =>
            Task.FromResult(System.Text.Json.JsonSerializer.Serialize(new { action = "answer", text = NextReply ?? "好的。" },
                new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));

        public async Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (!output.KeepPrefix) return """{"about_app": false}""";   // design 56: the guide pick is not a frame
            var next = NextFrame ?? CalendarCases.FrameJson("chat");
            if (next != "throw") NextFrame = null;   // a model that is broken stays broken for the whole turn, however many things the sentence holds
            if (next == "throw") throw new InvalidOperationException("scripted failure");
            // V14 (12-17): "frame timeout" waits until the frame call's time limit gives up, as a slow model does
            if (next == "wait") await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
            return next;
        }
    }

    /// <summary>The repository's tests folder, found from the self-test's folder upwards.</summary>
    private static string? CasesFile()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "tests", "calendar-cases.txt"))) return Path.Combine(dir.FullName, "tests", "calendar-cases.txt");
        return null;
    }

    private static async Task CalendarCaseChecksAsync()
    {
        if (CasesFile() is not { } file)
        {
            await Check("calendar cases: tests/calendar-cases.txt is found", () => Task.FromResult(false));
            return;
        }

        var (fixtures, cases) = CalendarCases.Parse(file);
        var was = PromptLanguage.Code;
        PromptLanguage.Set("zh");
        // V14 (12-17): a case with a "frame timeout" turn gives the frame call 2 seconds instead of 20. The other cases keep the
        // usual limit, so a slow or busy computer never turns their scripted answers, which come at once, into a time-out.
        var limitWas = CogniCustosRuntime.FrameLimit;
        try
        {
            foreach (var c in cases)
            {
                await Check($"calendar case {c.Id} {c.Title}", async () =>
                {
                    var own = Path.Combine(AppContext.BaseDirectory, "cases-" + c.Id + "-" + Guid.NewGuid().ToString("N")[..6]);
                    try
                    {
                        var rt = CogniCustosRuntime.Create(own);
                        var model = new CaseModel();
                        rt.AddModel(model);
                        CogniCustosRuntime.FrameLimit = c.Turns.Any(t => t.Frame?.Trim() == "timeout") ? TimeSpan.FromSeconds(2) : limitWas;
                        var clock = CalendarCases.DefaultToday;
                        rt.FrameClock = () => clock;
                        var said = new List<string>();
                        var problems = await CalendarCases.RunAsync(c, rt, fixtures,
                            turn =>
                            {
                                clock = turn.Today ?? clock;
                                model.NextFrame = turn.Frame is null ? null : CalendarCases.FrameJson(turn.Frame);
                                model.NextReply = turn.Reply ?? (turn.Words.Any(c => c is >= '\u4e00' and <= '\u9fff') ? null : "All right.");   // in the language of the sentence: 「好的。」 to an English one is no answer (design 64, 4.5)
                                // design 22a, G7.1: "ocr on" reads the fixture through a stand-in for the built-in reader
                                rt.Ocr = turn.Ocr == "on" ? new FakeReader(turn.Picture is { } q && fixtures.TryGetValue(q, out var read) ? read : null) : null;
                                rt.Vision = turn.Vision switch
                                {
                                    "off" => new FakeVision(null, state: VisionAvailability.NotRunning),
                                    "none" => new FakeVision(null, state: VisionAvailability.NotInstalled),
                                    "empty" => new FakeVision(""),
                                    _ => new FakeVision(turn.Picture is { } p && fixtures.TryGetValue(p, out var text) ? text : null),
                                };
                            },
                            _ => rt.ReadImageAsync(TinyPng), said.Add);
                        foreach (var p in problems.Count == 0 ? [] : said.Concat(problems)) Console.WriteLine("      " + p);   // what was said, when a case fails
                        return problems.Count == 0;
                    }
                    finally
                    {
                        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                        try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
                    }
                });
            }
        }
        finally
        {
            PromptLanguage.Set(was);
            CogniCustosRuntime.FrameLimit = limitWas;
        }

        // FB-08 (12-16): eval\frame-46-cases.txt, the official numbers of set a, reads as the 46 scored rows on one fixed day
        await Check("calendar cases: eval/frame-46-cases.txt is the 46 rows on Thursday 2026-12-17 (FB-08)", () =>
        {
            var eval = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(file))!, "eval", "frame-46-cases.txt");
            if (!File.Exists(eval)) return Task.FromResult(false);
            var (fx, rows) = CalendarCases.Parse(eval);
            var day = new DateTime(2026, 12, 17, 10, 0, 0);
            return Task.FromResult(rows.Select(r => r.Id).SequenceEqual(Enumerable.Range(1, 46).Select(i => $"F{i:00}"))
                && rows.All(r => r.Turns.Count > 0 && r.Turns[0].Today == day && r.Turns.Skip(1).All(u => u.Today is null))
                && rows.All(r => !r.Turns[^1].Setup && r.Turns.Any(u => !u.Setup && u.Expect.Count > 0))
                && rows.SelectMany(r => r.Turns).All(u => u.Picture is null || fx.ContainsKey(u.Picture)));
        });

        // FB-08 (3), Fable 12-16: no sentence the official count scores is one of the frame prompt's own examples; the 13 set
        // aside for that reason are eval\frame-46-seen.txt, which still reads and still holds such sentences
        await Check("calendar cases: no scored sentence of eval/frame-46-cases.txt is one of the frame prompt's examples (FB-08)", () =>
        {
            var dir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(file))!, "eval");
            var official = Path.Combine(dir, "frame-46-cases.txt");
            var seenFile = Path.Combine(dir, "frame-46-seen.txt");
            if (!File.Exists(official) || !File.Exists(seenFile)) return Task.FromResult(false);
            var examples = PromptCatalog.Get(PromptKeys.IntentFrame).Segments
                .SelectMany(s => s.Text.Split('\n'))
                .Select(l => System.Text.RegularExpressions.Regex.Match(l, @"学生：\s*(.+?)\s*$"))
                .Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            var scored = CalendarCases.Parse(official).Item2.SelectMany(r => r.Turns)
                .Where(u => !u.Setup && u.Press is null && u.Words.Length > 0).Select(u => u.Words).ToList();
            var same = scored.Where(examples.Contains).Distinct().ToList();
            foreach (var s in same) Console.WriteLine("      scored and one of the prompt's examples: " + s);
            var (_, seenRows) = CalendarCases.Parse(seenFile);
            return Task.FromResult(examples.Count == 12 && same.Count == 0 && seenRows.Count == 13
                && seenRows.SelectMany(r => r.Turns).Any(u => examples.Contains(u.Words)));
        });

        // FB-08: a setup turn is run and not checked; a line under it, or a line the reader does not know, stops the file
        await Check("calendar cases: setup turns, and lines the reader does not know (FB-08)", async () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "cases-fb08-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            try
            {
                string Write(string name, string text)
                {
                    var path = Path.Combine(dir, name);
                    File.WriteAllText(path, text);
                    return path;
                }

                bool Refused(string path)
                {
                    try { CalendarCases.Parse(path); return false; }
                    catch (FormatException) { return true; }
                }

                if (!Refused(Write("under-setup.txt", "## X1 t\nsetup\n> 你好\n= staged 0\n"))
                    || !Refused(Write("unknown.txt", "## X2 t\n> 你好\nstaged 0\n"))
                    || !Refused(Write("no-turn.txt", "## X3 t\n= staged 0\n> 你好\n")))
                    return false;
                var (fx, cs) = CalendarCases.Parse(Write("good.txt", "## X4 t\nsetup\n> 你好\n> 你好\n= staged 0\n= says 我在。\n"));   // a greeting on the built-in model is answered by the program (design 64, 4.2)
                var rt = CogniCustosRuntime.Create(Path.Combine(dir, "data"));
                rt.AddModel(new CaseModel());
                var problems = await CalendarCases.RunAsync(cs[0], rt, fx, _ => { }, _ => rt.ReadImageAsync(TinyPng));
                foreach (var problem in problems) Console.WriteLine("      " + problem);
                return cs[0].Turns is [{ Setup: true, Expect.Count: 0 }, { Setup: false, Expect.Count: 2 }] && problems.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(dir, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
