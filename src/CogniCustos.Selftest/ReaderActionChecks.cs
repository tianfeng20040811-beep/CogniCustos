using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 14 (8.1): reader quick actions in Core, with in-process fake models only.</summary>
internal static partial class Program
{
    private static async Task ReaderActionChecksAsync()
    {
        var languageBefore = PromptLanguage.Code;
        PromptLanguage.Set("en");
        try
        {
            await ReaderActionChecksCoreAsync();
        }
        finally
        {
            PromptLanguage.Set(languageBefore);
        }
    }

    private static async Task ReaderActionChecksCoreAsync()
    {
        static DocActionRequest Req(string id, string region, string? custom = null, string form = ReaderActionCatalog.FormText,
            ReadingPrefs? prefs = null, string page = "PAGE TEXT") =>
            new("SAD Lecture 5.pdf", 12, page, region, id, custom, form, prefs ?? new ReadingPrefs("auto", "standard", true));

        static (DocLecture Lecture, List<string> Systems, List<string> Users) Recording()
        {
            var systems = new List<string>();
            var users = new List<string>();
            var router = new ModelRouter();
            // design 23, S10: a reply too short to be judged for its language, so each action is one call here
            router.Add(new ShortReplyRecorder(systems, users));
            return (new DocLecture(router), systems, users);
        }

        const string English = "Generalization lets a use case inherit the behaviour of a parent use case and add its own steps.";

        await Check("reader actions: the defaults are the seven built-ins, in order, all shown (design 33: approach last)", () =>
        {
            var list = ReaderActionRules.List(null);
            var ids = string.Join(",", list.Select(a => a.Id));
            Console.WriteLine($"      {ids}");
            return Task.FromResult(ids == "explain,deep,example,translate,quiz,mindmap,approach" && list.All(a => a.BuiltIn && !a.Hidden)
                                   && list[5].Form == ReaderActionCatalog.FormMap && list.Last().Form == ReaderActionCatalog.FormFlow
                                   && list.Take(5).All(a => a.Form == ReaderActionCatalog.FormText));
        });

        await Check("reader actions: a hand-edited list is cleaned", () =>
        {
            var stored = new List<ReaderActionEntry>
            {
                new() { Id = "deep", Hidden = true },
                new() { Id = "deep", Name = "again" },                                  // repeated id
                new() { Id = "weird" },                                                 // unknown id
                new() { Id = "c-0000000a", Instruction = "x" },                         // custom without a name
                new() { Id = "c-0000000b", Name = new string('n', 30), Instruction = new string('i', 500), Form = "cards" },
            };
            for (var i = 0; i < 10; i++) stored.Add(new ReaderActionEntry { Id = $"c-1000000{i:x}", Name = $"N{i}", Instruction = "do it" });
            var list = ReaderActionRules.Normalize(stored);
            var long_ = list.First(e => e.Id == "c-0000000b");
            Console.WriteLine($"      {list.Count} entries: {string.Join(",", list.Select(e => e.Id))}");
            // design 33, R51: the cap is 13 now; 2 kept + 10 custom + 6 built-ins added = 18, so customs go from the end
            return Task.FromResult(ReaderActionRules.MaxActions == 13 && list.Count == ReaderActionRules.MaxActions && list[0] is { Id: "deep", Hidden: true }
                                   && list.Count(e => e.Id == "deep") == 1 && list.All(e => e.Id != "weird" && e.Id != "c-0000000a")
                                   && ReaderActionCatalog.BuiltIns.All(b => list.Count(e => e.Id == b.Id) == 1)
                                   && ReaderActionRules.NameUnits(long_.Name) <= 16 && long_.Instruction!.Length == 400 && long_.Form == "text");
        });

        await Check("reader actions: validate refuses what the rules forbid", () =>
        {
            List<ReaderActionEntry> Base() => ReaderActionCatalog.BuiltIns.Select(b => new ReaderActionEntry { Id = b.Id }).ToList();
            List<ReaderActionEntry> With(ReaderActionEntry e) { var l = Base(); l.Add(e); return l; }
            ReaderActionEntry C(string name, string instruction, string id = "c-abcdef01") => new() { Id = id, Name = name, Instruction = instruction, Form = "text" };
            var refused = new[]
            {
                ReaderActionRules.Validate(With(C(" ", "x"))),
                ReaderActionRules.Validate(With(C("SWOT分析SWOT分析a", "x"))),                         // 17 units
                ReaderActionRules.Validate(With(C("ok", new string('i', 401)))),
                ReaderActionRules.Validate(Base().Concat(Enumerable.Range(0, 7).Select(i => C($"n{i}", "x", $"c-0000000{i}"))).ToList()),
                ReaderActionRules.Validate(Base().Skip(1).ToList()),
                ReaderActionRules.Validate(Base().Append(C("same", "x", "c-00000001")).Append(C("SAME", "y", "c-00000002")).ToList()),
            };
            var passed = new[]
            {
                ReaderActionRules.Validate(With(C("SWOT分析SWOT分析", "x"))),                          // exactly 16
                ReaderActionRules.Validate(With(C("ok", new string('i', 400)))),
                ReaderActionRules.Validate(Base().Concat(Enumerable.Range(0, 6).Select(i => C($"n{i}", "x", $"c-0000000{i}"))).ToList()),
            };
            Console.WriteLine($"      refused {refused.Count(r => r is not null)}/6, passed {passed.Count(p => p is null)}/3; 'SWOT分析' = {ReaderActionRules.NameUnits("SWOT分析")} units");
            return Task.FromResult(refused.All(r => r is not null) && passed.All(p => p is null) && ReaderActionRules.NameUnits("SWOT分析") == 8);
        });

        await Check("reader actions: they live in the one settings file and other keys stay", () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "readerset-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "settings.json");
                SettingsStore.Save(path, new AppSettings() with { OllamaModel = "qwen2.5:3b" });
                var reader = new ReaderSettings
                {
                    Actions = [new() { Id = "explain", Name = "讲人话" }, new() { Id = "c-3f9a2b10", Name = "考点提炼", Instruction = "列出考点", Form = "text" }],
                    AnswerLanguage = "en", Depth = "brief", KeepTerms = false,
                };
                SettingsStore.Save(path, SettingsStore.Load(path) with { Reader = reader });
                var back = SettingsStore.Load(path);
                var list = ReaderActionRules.List(back.Reader);
                var prefs = ReadingPrefs.From(back.Reader);
                Console.WriteLine($"      {list.Count} actions, first '{list[0].Name}', prefs {prefs}; files {Directory.GetFiles(dir).Length}");
                return Task.FromResult(back.OllamaModel == "qwen2.5:3b" && list.Count == ReaderActionCatalog.BuiltIns.Count + 1 && list[0].Name == "讲人话"
                                       && list.Any(a => a.Id == "c-3f9a2b10" && a.CustomInstruction == "列出考点")
                                       && prefs == new ReadingPrefs("en", "brief", false) && Directory.GetFiles(dir).Length == 1);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        });

        await Check("reader action: the prompt is material, guidance, task, preference lines, language, in that order", async () =>
        {
            PromptLanguage.Set("zh");
            try
            {
                var (lecture, systems, users) = Recording();
                lecture.Guidance = () => "周五下午不排复习。\n回答先给结论，再给要点。";
                var result = await lecture.RunActionAsync(Req("explain", English, prefs: new ReadingPrefs("auto", "brief", true)));
                var u = users.Single();
                int At(string s) => u.IndexOf(s, StringComparison.Ordinal);
                var order = new[]
                {
                    At("材料：SAD Lecture 5.pdf，当前第 12 页。"), At("这一页的文字"), At("学弟/学妹用方框选中的内容："), At("--- 学生的偏好"),
                    At("要做的事：把选中的内容讲明白"), At("篇幅：只写三句话以内。"), At("专业术语不要翻译"), At("（请用简体中文回答。）"),
                };
                Console.WriteLine($"      positions {string.Join(",", order)}; status {result.Status}");
                return result.Status == DocActionStatus.Ok && order.All(i => i >= 0) && order.Zip(order.Skip(1)).All(p => p.First < p.Second)
                       && u.TrimEnd().EndsWith("（请用简体中文回答。）") && u.Contains("• 周五下午不排复习。 回答先给结论，再给要点。")
                       && systems.Single() == DocLecture.Persona;
            }
            finally { PromptLanguage.Set("en"); }
        });

        await Check("reader action: page text only for a short selection of a text action", async () =>
        {
            var (lecture, _, users) = Recording();
            await lecture.RunActionAsync(Req("explain", new string('a', 599)));
            await lecture.RunActionAsync(Req("explain", new string('a', 600)));
            await lecture.RunActionAsync(Req("translate", "short text"));
            await lecture.RunActionAsync(Req("quiz", "short text"));
            await lecture.RunActionAsync(Req("mindmap", new string('a', 60), form: ReaderActionCatalog.FormMap));
            await lecture.RunActionAsync(Req("c-00000001", "short text", custom: "List the points."));
            var withPage = users.Select(u => u.Contains("PAGE TEXT")).ToList();
            Console.WriteLine($"      page text: {string.Join(",", withPage)}");
            return withPage.SequenceEqual(new[] { true, false, false, false, false, true });
        });

        await Check("reader action: a long selection is cut at 1500 and the result says so", async () =>
        {
            var (lecture, _, users) = Recording();
            var region = new string('x', 1495) + " 98765432 " + new string('y', 200);
            var result = await lecture.RunActionAsync(Req("explain", region));
            Console.WriteLine($"      selection {result.SelectionChars}, used {result.UsedChars}; number cut apart {users.Single().Contains("987654") && !users.Single().Contains("98765432")}");
            return result.UsedChars < result.SelectionChars && result.UsedChars <= DocLecture.ActionRegionChars
                   && !(users.Single().Contains("987654") && !users.Single().Contains("98765432"));
        });

        await Check("reader action: who decides the language", async () =>
        {
            var (lecture, _, users) = Recording();
            PromptLanguage.Set("zh");
            try
            {
                await lecture.RunActionAsync(Req("c-00000001", English, custom: "Explain this in English, simply."));        // ① named
                await lecture.RunActionAsync(Req("translate", English));                                                       // ② English → 中文
                await lecture.RunActionAsync(Req("translate", "需求分为功能需求和非功能需求两类。"));                          // ② already Chinese → English
                await lecture.RunActionAsync(Req("explain", English, prefs: new ReadingPrefs("en", "standard", true)));       // ③
                await lecture.RunActionAsync(Req("explain", English));                                                         // ④ interface
                await lecture.RunActionAsync(Req("c-00000002", English, custom: "List the main points."));                     // ④ own words
            }
            finally { PromptLanguage.Set("en"); }
            var last = users.Select(u => u.TrimEnd().Split('\n').Last().Trim()).ToList();
            Console.WriteLine("      " + string.Join(" | ", last));
            return !users[0].Contains("（请用简体中文回答。）") && !users[0].Contains("(Answer in English.)")
                   && last[1] == "译成：简体中文。" && last[2] == "Translate into: English."
                   && last[3] == "(Answer in English.)" && last[4] == "（请用简体中文回答。）" && last[5] == "(Answer in English.)";
        });

        await Check("reader action: depth and terms lines appear where the rules say", async () =>
        {
            var (lecture, _, users) = Recording();
            var brief = new ReadingPrefs("zh", "brief", true);
            await lecture.RunActionAsync(Req("explain", English, prefs: brief));                                     // depth + terms
            await lecture.RunActionAsync(Req("deep", English, prefs: brief));                                        // no depth
            await lecture.RunActionAsync(Req("explain", English, custom: "用三句话讲明白，保留英文术语。", prefs: brief)); // the instruction says both
            await lecture.RunActionAsync(Req("explain", "需求分为功能需求和非功能需求两类，各有各的写法和验证方式。", prefs: brief)); // same language: no terms
            bool Depth(int i) => users[i].Contains("篇幅：只写三句话以内。");
            bool Terms(int i) => users[i].Contains("专业术语不要翻译");
            Console.WriteLine($"      depth {Depth(0)},{Depth(1)},{Depth(2)},{Depth(3)}; terms {Terms(0)},{Terms(1)},{Terms(2)},{Terms(3)}");
            return Depth(0) && !Depth(1) && !Depth(2) && Depth(3) && Terms(0) && Terms(1) && !Terms(2) && !Terms(3);
        });

        await Check("reader action: the guidance box comes before the task and is cut at 400", async () =>
        {
            var (lecture, _, users) = Recording();
            lecture.Guidance = () => new string('g', 450);
            await lecture.RunActionAsync(Req("explain", English));
            lecture.Guidance = () => "   ";
            await lecture.RunActionAsync(Req("explain", English));
            var first = users[0];
            var g = first.Split('\n').First(l => l.StartsWith("• ")).TrimEnd().TrimEnd((char)0x2026).Length - 2;
            Console.WriteLine($"      guidance kept {g} chars; empty box shows a heading: {users[1].Contains("preferences")}");
            return g == DocLecture.ActionGuidanceChars && first.IndexOf("preferences", StringComparison.Ordinal) < first.IndexOf("Task:", StringComparison.Ordinal)
                   && !users[1].Contains("preferences");
        });

        await Check("reader action: a mind map uses its own system prompt and the locked format, and needs 40 characters", async () =>
        {
            var (lecture, systems, users) = Recording();
            var ok = await lecture.RunActionAsync(Req("mindmap", English, form: ReaderActionCatalog.FormMap));
            var shortOne = await lecture.RunActionAsync(Req("mindmap", new string('a', 39), form: ReaderActionCatalog.FormMap));
            Console.WriteLine($"      system '{systems[0][..12]}…', calls {users.Count}, short {shortOne.Status}");
            return systems.Count == 1 && systems[0] == PromptCatalog.Segment(PromptKeys.LectureMindMap, "role")
                   && users[0].Contains("Format example") && users[0].TrimEnd().EndsWith("(Write the nodes in English.)")
                   && ok.Status == DocActionStatus.Ok && shortOne.Status == DocActionStatus.TooShort;
        });

        await Check("reader action: no model, an empty reply and a failed call are statuses, not answers", async () =>
        {
            var none = await new DocLecture(new ModelRouter()).RunActionAsync(Req("explain", English));
            var emptyRouter = new ModelRouter();
            emptyRouter.Add(new LocalStub("   "));
            var empty = await new DocLecture(emptyRouter).RunActionAsync(Req("explain", English));
            var downRouter = new ModelRouter();
            downRouter.Add(new LocalStub(null));
            var failed = await new DocLecture(downRouter).RunActionAsync(Req("explain", English));
            Console.WriteLine($"      {none.Status} / {empty.Status} / {failed.Status}");
            return none is { Status: DocActionStatus.NoModel, Text: "" } && empty is { Status: DocActionStatus.Empty, Text: "" }
                   && failed is { Status: DocActionStatus.Failed, Text: "" } && failed.Message.Length > 0;
        });

        await Check("reader action: a cloud model is asked through the guard", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "readercloud-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                runtime.Outbound.Screen = null;
                var cloud = new CapturingCloud();
                var local = new LocalStub("LOCAL");
                runtime.CloudModels.SetFactory((url, model, key) => cloud);
                runtime.AddModel(local);
                runtime.CloudModels.UseCloud("stub-model", "http://127.0.0.1:9/v1", "k");
                var consent = new ScriptedConsent(OutboundChoice.Cancel, OutboundChoice.SendRedacted);
                runtime.Outbound.Consent = consent;
                var lecture = new DocLecture(runtime.Models);
                var refused = await lecture.RunActionAsync(Req("c-00000001", English, custom: "我的学号是 98765432，帮我讲明白。"));
                var afterRefusal = cloud.Users.Count;
                var redacted = await lecture.RunActionAsync(Req("c-00000001", English, custom: "我的学号是 98765432，帮我讲讲。"));
                var decisions = runtime.Audit.Recent(10).Select(r => r.Decision).ToList();
                Console.WriteLine($"      refused {refused.Status} (cloud got {afterRefusal}, local calls {local.Calls}); then {redacted.Status}; audit {string.Join(",", decisions)}");
                return refused.Status == DocActionStatus.Refused && afterRefusal == 0 && local.Calls == 0
                       && redacted.Status == DocActionStatus.Ok && cloud.Users.Count == 1 && !cloud.Users[0].Contains("98765432")
                       && decisions.Contains("refused-by-user") && decisions.Contains("sent-redacted");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("reader action: a cloud failure falls back and the note is apart from the text", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "readerfall-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                runtime.Outbound.Screen = null;
                runtime.CloudModels.SetFactory((url, model, key) => new FailingCloud());
                runtime.AddModel(new LocalStub("LOCAL_ANSWER"));
                runtime.CloudModels.UseCloud("stub-model", "http://127.0.0.1:9/v1", "k");
                var result = await new DocLecture(runtime.Models).RunActionAsync(Req("explain", English));
                Console.WriteLine($"      text '{result.Text}', note '{result.Note}'");
                return result is { Status: DocActionStatus.Ok, Text: "LOCAL_ANSWER" } && result.Note.Length > 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("reader action: example words copied from the format are dropped", () =>
        {
            var copied = ReaderPromptRules.DropExampleLines("- Use cases\n  - 水的三态\n  - Include\n  - Extend", "Use cases relate by include and extend.");
            var kept = ReaderPromptRules.DropExampleLines("- Ice\n  - melts", "Ice melts at zero degrees.");
            Console.WriteLine($"      '{copied.Replace("\n", " / ")}'; '{kept.Replace("\n", " / ")}'");
            return Task.FromResult(!copied.Contains("水的三态") && copied.Contains("Include") && kept.Contains("Ice"));
        });

        await Check("prompts: the mind-map entry is in the catalogue with its format locked", () =>
        {
            var spec = PromptCatalog.All.Single(s => s.Key == PromptKeys.LectureMindMap);
            var kinds = spec.Segments.ToDictionary(s => s.Id, s => s.Kind);
            return Task.FromResult(kinds["role"] == PromptSegmentKind.Editable && kinds["format-zh"] == PromptSegmentKind.Locked
                                   && kinds["format-en"] == PromptSegmentKind.Locked && !spec.WantsLanguage);
        });

        await Check("reader action: a typed question is unchanged", async () =>
        {
            var (lecture, _, users) = Recording();
            lecture.Guidance = () => "GUIDANCE-MARK";
            await lecture.AskAsync(new DocQuestion("f.pdf", 1, "page", "selected words", "what is this?", true), null);
            return !users.Single().Contains("GUIDANCE-MARK");
        });
    }

    /// <summary>Records the prompts and answers "ok" (under 8 letters: the language check of design 23 does not judge it).</summary>
    private sealed class ShortReplyRecorder(List<string> systems, List<string> users) : IModelProvider
    {
        public string Id => "test:recording";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            systems.Add(system);
            users.Add(user);
            return Task.FromResult("ok");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }
}
