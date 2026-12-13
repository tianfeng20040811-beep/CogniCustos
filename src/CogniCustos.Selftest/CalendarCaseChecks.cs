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

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            var next = NextFrame ?? CalendarCases.FrameJson("chat");
            NextFrame = null;
            if (next == "throw") throw new InvalidOperationException("scripted failure");
            return Task.FromResult(next);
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
                        var clock = CalendarCases.DefaultToday;
                        rt.FrameClock = () => clock;
                        var problems = await CalendarCases.RunAsync(c, rt, fixtures,
                            turn =>
                            {
                                clock = turn.Today ?? clock;
                                model.NextFrame = turn.Frame is null ? null : CalendarCases.FrameJson(turn.Frame);
                                model.NextReply = turn.Reply;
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
                            _ => rt.ReadImageAsync(TinyPng));
                        foreach (var p in problems) Console.WriteLine("      " + p);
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
        finally { PromptLanguage.Set(was); }
    }
}
