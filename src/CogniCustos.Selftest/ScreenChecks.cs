using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 05 (8.1, 15–22): the local model's look at what the student typed before the cloud.</summary>
internal static partial class Program
{
    private static async Task ScreenChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);

        // a gate with an audit file, a scripted look, and a send that counts
        (OutboundGuard Guard, OutboundAudit Audit, string Folder) Gate(Func<string, CancellationToken, Task<ScreenOutcome>>? screen, bool on = true)
        {
            var folder = Own("screen");
            Directory.CreateDirectory(folder);
            var audit = new OutboundAudit(Path.Combine(folder, "outbound-audit.jsonl"));
            var guard = new OutboundGuard(audit) { Screen = screen, ModelCheckOn = () => on };
            return (guard, audit, folder);
        }

        static Task<string> Send(string s, string u, CancellationToken ct) => Task.FromResult("cloud answer");

        await Check("screen: the verdict line is read strictly", () =>
        {
            var cases = new (string? Reply, bool? Flagged, string? Category)[]
            {
                ("NO", false, null), ("no.", false, null), ("YES:password", true, "password"), ("yes: bank card", true, "bank"),
                ("", null, null), ("我觉得没问题", null, null), ("(内置模型调用失败：超时)", null, null), ("NOTHING", null, null),
            };
            var wrong = cases.Where(c =>
            {
                var v = SensitiveContentChecker.ParseVerdict(c.Reply);
                return c.Flagged is null ? v is not null : v is null || v.Value.Flagged != c.Flagged || v.Value.Category != c.Category;
            }).Select(c => c.Reply).ToList();
            if (wrong.Count > 0) Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("screen: only a model on this computer is asked (not the cloud, not a hosted name, not another computer)", async () =>
        {
            var router = new ModelRouter();
            router.Add(new StubCloud());
            router.Add(new NetworkModel("ollama:gpt-oss:20b-cloud", "http://127.0.0.1:11434"));
            router.Add(new NetworkModel("ollama:qwen2.5:3b", "http://10.0.0.8:11434"));
            var none = await new SensitiveContentChecker(router, () => true).ScreenAsync("我的取款密码是六个八");
            var local = new WordModel("YES:password");
            router.Add(local);
            var flagged = await new SensitiveContentChecker(router, () => true).ScreenAsync("我的取款密码是六个八");
            Console.WriteLine($"      without a local model: {none.Kind}; with one: {flagged.Kind} {flagged.Category} ({flagged.ModelId})");
            return none.Kind == ScreenKind.NoLocalModel && flagged is { Kind: ScreenKind.Flagged, Category: "password" } && local.Calls == 1;
        });

        await Check("screen: the model flags what the rules missed and the student is asked; with nobody to ask nothing is sent", async () =>
        {
            var (guard, audit, folder) = Gate((_, _) => Task.FromResult(new ScreenOutcome(ScreenKind.Flagged, "password", "builtin:x", 900, 12)));
            try
            {
                var consent = new ScriptedConsent(OutboundChoice.SendOriginal);
                guard.Consent = consent;
                using (OutboundFocus.Enter("我的取款密码是六个八")) await guard.SendAsync("https://api.example.com", "sys", "我的取款密码是六个八", Send);
                var asked = consent.Asked.Single();
                var first = audit.Recent(1)[0];

                var (headless, headlessAudit, folder2) = Gate((_, _) => Task.FromResult(new ScreenOutcome(ScreenKind.Flagged, "password", "builtin:x", 900, 12)));
                var refused = false;
                try
                {
                    using (OutboundFocus.Enter("我的取款密码是六个八")) await headless.SendAsync("https://api.example.com", "sys", "我的取款密码是六个八", Send);
                }
                catch (OutboundRefusedException ex) { refused = ex.Decision == "refused-no-consent"; }
                var second = headlessAudit.Recent(1)[0];
                try { Directory.Delete(folder2, true); } catch { }
                Console.WriteLine($"      asked {asked.Kind} {asked.Category}; record {first.Decision}/{first.Check}; headless {second.Decision}");
                return asked is { Kind: OutboundQuestionKind.ModelFlagged, Category: "password", Findings.Count: 0 } && asked.Focus == "我的取款密码是六个八"
                       && first is { Decision: "sent-after-consent", Check: "model-flagged" } && first.Reasons.Contains("local-model: password")
                       && refused && second is { Decision: "refused-no-consent", Check: "model-flagged" };
            }
            finally { try { Directory.Delete(folder, true); } catch { } }
        });

        await Check("screen: a time-out, no model, an unusable reply or a long text asks before sending, and the record says rules only", async () =>
        {
            var ok = true;
            foreach (var (kind, why, check) in new[] { (ScreenKind.TimedOut, "timeout", "model-timeout"), (ScreenKind.NoLocalModel, "missing", "model-missing"),
                         (ScreenKind.Failed, "error", "model-error"), (ScreenKind.TooLong, "long", "model-partial") })
            {
                var (guard, audit, folder) = Gate((_, _) => Task.FromResult(new ScreenOutcome(kind, null, "builtin:x", 1000, 400)));
                var consent = new ScriptedConsent(OutboundChoice.SendOriginal);
                guard.Consent = consent;
                using (OutboundFocus.Enter("帮我总结一下这一章")) await guard.SendAsync("https://api.example.com", "sys", "帮我总结一下这一章", Send);
                var record = audit.Recent(1)[0];
                ok &= consent.Asked.Single() is { Kind: OutboundQuestionKind.Unscreened } q && q.Why == why
                      && record.Decision == "sent-unscreened" && record.Check == check;
                try { Directory.Delete(folder, true); } catch { }
            }

            // and the real look times out within the limit it is given, not 8 seconds
            var router = new ModelRouter();
            router.Add(new WordModel("NO", delay: TimeSpan.FromSeconds(5)));
            var slow = new SensitiveContentChecker(router, () => true) { WarmLimit = TimeSpan.FromMilliseconds(300), ColdLimit = TimeSpan.FromMilliseconds(300) };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var timed = await slow.ScreenAsync("帮我总结一下这一章");
            Console.WriteLine($"      four kinds asked: {ok}; a slow model: {timed.Kind} after {clock.ElapsedMilliseconds} ms");
            return ok && timed.Kind == ScreenKind.TimedOut && clock.ElapsedMilliseconds < 3000;
        });

        await Check("screen: the same text is checked once in ten minutes; switched off means rules only and no question", async () =>
        {
            var looks = 0;
            var (guard, audit, folder) = Gate((_, _) => { looks++; return Task.FromResult(new ScreenOutcome(ScreenKind.Clean, null, "builtin:x", 700, 8)); });
            var (off, offAudit, folder2) = Gate((_, _) => { looks += 100; return Task.FromResult(new ScreenOutcome(ScreenKind.Clean, null, "builtin:x", 1, 1)); }, on: false);
            try
            {
                using (OutboundFocus.Enter("解释一下 SDLC"))
                {
                    for (var i = 0; i < 3; i++) await guard.SendAsync("https://api.example.com", "sys", "解释一下 SDLC " + i, Send);
                    await off.SendAsync("https://api.example.com", "sys", "解释一下 SDLC", Send);
                }
                var last = audit.Recent(1)[0];
                var offRecord = offAudit.Recent(1)[0];
                Console.WriteLine($"      looks {looks}; record {last.Check} {last.CheckMs} ms; switched off {offRecord.Check}");
                return looks == 1 && last is { Decision: "sent", Check: "model-clean", CheckMs: 700 } && offRecord is { Decision: "sent", Check: "rules" };
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch { }
                try { Directory.Delete(folder2, true); } catch { }
            }
        });

        await Check("screen: requests without typed text are checked by the rules only and never ask about the model", async () =>
        {
            var looks = 0;
            var (guard, audit, folder) = Gate((_, _) => { looks++; return Task.FromResult(new ScreenOutcome(ScreenKind.TimedOut, null, "builtin:x", 1, 1)); });
            try
            {
                guard.Consent = new ScriptedConsent();
                await guard.SendAsync("https://api.example.com", "整理大纲", "第三章的讲义文字……", Send);   // no OutboundFocus: a summary, not typed
                var record = audit.Recent(1)[0];
                return looks == 0 && record is { Decision: "sent", Check: "rules" };
            }
            finally { try { Directory.Delete(folder, true); } catch { } }
        });

        await Check("screen: a turn that did not go to the cloud is not sent later as background", async () =>
        {
            var folder = Own("screenturns");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                runtime.ClassifyByModel = false;
                var local = new LocalStub("本机的回答");
                runtime.AddModel(local);
                await runtime.ChatReplyAsync("我的秘密计划是周末去看海");   // answered on this computer: never checked for the cloud
                var cloud = new RecordingCloudStub();
                runtime.CloudModels.SetFactory((url, model, key) => cloud);
                runtime.CloudModels.UseCloud("stub-model", "http://127.0.0.1:9/v1", "k");
                runtime.Outbound.Screen = null;
                await runtime.ChatReplyAsync("解释一下 SDLC");
                var leaked = cloud.Users.Any(u => u.Contains("秘密计划"));
                Console.WriteLine($"      the cloud saw {cloud.Users.Count} request(s); earlier local turn in them: {leaked}");
                return cloud.Users.Count > 0 && !leaked;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
            }
        });

        await Check("settings: the model-check choice round-trips, follows the local model when unset, and survives a model setting saved later", () =>
        {
            var folder = Own("screenset");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var unsetNoModel = runtime.ModelCheckOn();
                runtime.AddModel(new LocalStub("x"));
                var unsetWithModel = runtime.ModelCheckOn();
                var (saved, _) = runtime.SetModelCheck(false);
                runtime.CloudModels.UseCloud("stub-model", "https://api.example.com/v1", "made-up-key");   // another setting saved afterwards
                var kept = SettingsStore.Load(runtime.SettingsPath).OutboundModelCheck;
                Console.WriteLine($"      unset: {unsetNoModel}/{unsetWithModel}; saved {saved}; after a cloud save: {kept}; on now {runtime.ModelCheckOn()}");
                return Task.FromResult(!unsetNoModel && unsetWithModel && saved && kept == false && !runtime.ModelCheckOn());
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
            }
        });
    }

    /// <summary>A cloud model that keeps what reached it.</summary>
    private sealed class RecordingCloudStub : ICloudModelProvider
    {
        public List<string> Users { get; } = [];
        public string Endpoint => "http://127.0.0.1:9/v1";
        public string Id => "cloud:stub-model";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Users.Add(user);
            return Task.FromResult("""{"action":"answer","text":"cloud answer"}""");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }
}
