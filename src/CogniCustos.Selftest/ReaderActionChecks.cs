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
                                       && prefs == new ReadingPrefs("en", "brief", false)
                                       && Directory.GetFiles(dir).Count(f => Path.GetFileName(f) != SettingsStore.LastGoodName) == 1); // 12-23: the last start's copy is not a place of its own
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
                    At("要做的事：把选中的内容讲明白"), At("篇幅：只写三句话以内。"), At("专业术语不要翻译"), At("直接从内容讲起：不要打招呼，不要夸人"), At("（请用简体中文回答。）"),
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

        await Check("reader action: a translation that only goes on in English is asked for once more and never shown", async () =>
        {
            const string Boxed = "the rules had", GoesOn = "the rules had to do with the following tasks:", Right = "规则已经";
            async Task<(int Calls, string System, string Last, DocActionResult Result)> Run(string passage, params string[] replies)
            {
                var model = new RepliesModel(replies);
                var router = new ModelRouter();
                router.Add(model);
                var result = await new DocLecture(router).RunActionAsync(Req("translate", passage));
                return (model.Users.Count, model.Systems[^1], model.Users[^1], result);
            }

            PromptLanguage.Set("zh");
            try
            {
                var (once, again, never) = (await Run(Boxed, Right), await Run(Boxed, GoesOn, Right), await Run(Boxed, GoesOn, GoesOn));
                // the 1.5B on the single word "Elicitation": the task said back, alone or before the translation
                const string Task = "把选中的内容翻译出来。只给译文，不要解释，不要加开场白。";
                var (said, before) = (await Run("Elicitation", Task, Task), await Run("Elicitation", Task + "\n需求获取"));
                var echo = said is { Calls: 2, Result: { Status: DocActionStatus.Failed, Text: "" } } && before is { Calls: 1, Result: { Status: DocActionStatus.Ok, Text: "需求获取" } };
                // so are the prompt it is asked with now and "不确定。", which the 1.5B gave to a single word (12-24)
                var role = PromptCatalog.Segment(PromptKeys.AnswerTranslate, "zh");
                var (saidRole, unsure) = (await Run("Elicitation", role[role.IndexOf("把学生", StringComparison.Ordinal)..] + "\n需求获取"), await Run("Elicitation", "不确定。", "需求获取"));
                echo &= saidRole is { Calls: 1, Result.Text: "需求获取" } && unsure is { Calls: 2, Result.Text: "需求获取" };
                // as a translator with the box alone, not as the tutor who answers in the student's language; an instruction of the student's own keeps the tutor
                var asked = once.System == role && once.Last == Boxed + "\n\n译成：简体中文。" && again.System == WorkNow.TranslateSystem("中文") && again.Last == Boxed
                            && DocLecture.BuildActionPrompt(Req("translate", Boxed, custom: "译成英文再译回来"), Boxed, "") is { } own && own.System == DocLecture.Persona;
                echo &= asked;
                var name = await Run("PostgreSQL", "PostgreSQL");
                var intoEnglish = await Run("需求分为功能需求和非功能需求两类。", "需求分为功能需求和非功能需求两类。", "Requirements are functional or non-functional.");
                Console.WriteLine($"      calls {once.Calls} {again.Calls} {never.Calls} {name.Calls} {intoEnglish.Calls}; not translated -> {never.Result.Status} '{never.Result.Message}'; the task said back is no translation {echo}");
                return echo && (once.Calls, again.Calls, never.Calls, name.Calls, intoEnglish.Calls) == (1, 2, 2, 1, 2)
                       && once.Result is { Status: DocActionStatus.Ok, Text: Right, TranslateTo: null } && again.Result is { Status: DocActionStatus.Ok, Text: Right }
                       && never.Result is { Status: DocActionStatus.Failed, Text: "" } && never.Result.Message.Contains("没有译出来", StringComparison.Ordinal)
                       && name.Result.Text == "PostgreSQL" && intoEnglish.Result.Text.StartsWith("Requirements", StringComparison.Ordinal);
            }
            finally { PromptLanguage.Set("en"); }
        });

        await Check("reader action: what counts as a translation", () =>
        {
            (string Passage, string Answer, string Into, bool Missing)[] cases =
            [
                ("Elicitation", "Elicitation is the process of gathering information.", "zh", true), ("Elicitation", "需求获取", "zh", false), ("Elicitation", "需求获取（Elicitation）", "zh", false),
                ("elicitation", "elicitation", "zh", true), ("Java", "Java", "zh", false), ("Dr Lim Wei", "Dr Lim Wei", "zh", false), ("git commit -m", "git commit -m", "zh", false),
                ("a stack is a list", "a stack is a list", "zh", true), ("x = 3 + y", "x = 3 + y", "zh", false), ("42", "42", "zh", false),
                ("Push adds an item to the top", "push 把一个元素放到栈顶", "zh", false), ("the rules had", "规则 had to do with the following tasks of the team", "zh", true),
                ("需求", "需求", "en", true), ("需求", "requirements", "en", false), ("小组讨论", "小组讨论 (group discussion)", "en", false), ("第3章", "Chapter 3", "en", false),
                // the built-in model, 12-24
                ("Notes for 15.564\nprocessors convert data into signals\nsignals are transported through channels", "Notes for 15.564 processors convert data into signals signals are transported through channels", "zh", true),
                ("for i in range(3): print(i); total = total + i", "for i in range(3): print(i); total = total + i", "zh", false),
                ("Elicitation", "不确定。", "zh", true), ("需求获取", "I'm not sure.", "en", true), ("我不确定。", "I'm not sure.", "en", false),
                ("ABC123 第5讲：进程调度\n本讲介绍三种调度算法。", "The passage the student boxed: ABC123 第5讲：进程调度\n本讲介绍三种调度算法。", "en", true),
                ("先来先服务\n平均等待时间是 17 毫秒，周转时间更长。", "First come, first served\nThe average waiting time is 17 milliseconds, the 周转 time is longer.", "en", false),
            ];
            var wrong = cases.Where(c => AnswerLanguage.NotTranslated(c.Answer, c.Passage, c.Into) != c.Missing).ToList();
            foreach (var c in wrong) Console.WriteLine($"      '{c.Passage}' -> '{c.Answer}' ({c.Into}) should be {(c.Missing ? "missing" : "a translation")}");
            return Task.FromResult(wrong.Count == 0);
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

        await Check("reader action: an answer in German is not an English one, an instruction in Malay may get Malay (12-16 ruling, FB-22)", async () =>
        {
            const string German = "Die Generalisierung ist eine Beziehung zwischen dem Anwendungsfall und der Oberklasse.";
            const string Right = "Generalization is when one use case takes over the steps of another.";
            const string Malay = "Petikan ini adalah tentang kes guna yang mewarisi langkah dari kes guna induk.";
            const string Chinese = "泛化就是一个用例继承另一个用例的行为，再加上自己的步骤。";
            const string OwnMalay = "Terangkan petikan ini untuk pelajar.";

            async Task<(int Calls, string LastUser, DocActionResult Result)> Run(DocActionRequest request, params string[] replies)
            {
                var model = new RepliesModel(replies);
                var router = new ModelRouter();
                router.Add(model);
                var result = await new DocLecture(router).RunActionAsync(request);
                return (model.Users.Count, model.Users[^1], result);
            }

            // pressing an action asks in English: German gets the one more try, and says so when it stays German
            var again = await Run(Req("explain", English), German, Right);
            var stays = await Run(Req("explain", English), German);
            // the student's own instruction in English, and one in Malay with "English" as the reading language
            var own = await Run(Req("c-abcdef01", English, custom: "Explain the passage to me."), German, Right);
            var chosen = await Run(Req("c-abcdef01", English, custom: OwnMalay, prefs: new ReadingPrefs("en", "standard", true)), Malay, Right);
            // an instruction in Malay: Malay stands; Chinese is asked again, and not pushed into English
            var malay = await Run(Req("c-abcdef01", English, custom: OwnMalay), Malay);
            var malayAgain = await Run(Req("c-abcdef01", English, custom: OwnMalay), Chinese, Malay);
            // English about a German passage keeps the passage's words
            var quoted = await Run(Req("explain", "Die Klasse ist der Bauplan für ein Objekt und die Vorlage."), "The class (die Klasse) is the plan of an object: der Bauplan.");
            var marks = $"{again.Calls} {stays.Calls} {own.Calls} {chosen.Calls} {malay.Calls} {malayAgain.Calls} {quoted.Calls}";
            Console.WriteLine($"      calls {marks}; stays -> '{stays.Result.Note}'");
            return marks == "2 2 2 2 1 2 1"
                   && again.Result.Text == Right && again.Result.TranslateTo is null && again.LastUser.EndsWith(AnswerLanguage.StrongLine("en"), StringComparison.Ordinal)
                   && stays.Result.TranslateTo == "en" && stays.Result.Note.Contains("did not answer in English", StringComparison.Ordinal)
                   && own.Result.Text == Right && chosen.Result.Text == Right
                   && malay.Result is { TranslateTo: null, Note: "" }
                   && malayAgain.Result.Text == Malay && malayAgain.LastUser.Contains("in the language of the question above", StringComparison.Ordinal)
                   // the map drawn again in English, and the points on a node's card
                   && ReaderPromptRules.MapLanguageOff("- Klassen\n  - Der Bauplan ist die Vorlage", "en", English)
                   && !ReaderPromptRules.MapLanguageOff("- Use cases\n  - The parent and the child", "en", English)
                   && ReaderPromptRules.MapLanguageOff("- Use cases\n  - The parent and the child", "both", English)
                   && !ReaderPromptRules.MapLanguageOff("- 用例（Use Case）\n  - 父用例和子用例", "both", English);
        });

        await Check("node points: points in German are not in English (12-16 ruling, FB-22)", async () =>
        {
            var lecture = new DocLecture(new ModelRouter());
            const string German = "{\"points\":[{\"text\":\"Das neue Element ist oben und die anderen sind unten\",\"quote\":\"Push adds an item to the top.\"}]}";
            const string Right = "{\"points\":[{\"text\":\"A new item goes on the top\",\"quote\":\"Push adds an item to the top.\"}]}";
            var model = new RepliesModel(German, Right);
            var run = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", model, TimeSpan.FromSeconds(30));
            var stays = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", new RepliesModel(German), TimeSpan.FromSeconds(30));
            return model.Users.Count == 2 && run is { LanguageOff: false, Points: [{ Text: "A new item goes on the top" }] } && stays.LanguageOff;
        });

        await Check("reader: which language a typed question asks for (12-24)", () =>
        {
            var cases = new (string Question, string Want)[]
            {
                ("把这段翻译成英文", "英文/en"), ("翻成中文", "中文/zh"), ("把这段中文译成英语。", "英语/en"), ("翻译一下这段成中文", "中文/zh"), ("把这段翻译英文", "英文/en"),
                ("用英文解释这一段", "英文/en"), ("用中文说说这段", "中文/zh"), ("翻译成马来文", "马来文/"), ("翻译成中文，术语保留英文", "中文/zh"),
                ("Translate this page to Chinese", "Chinese/zh"), ("Explain this passage in simple english", "English/en"), ("write in Malay", "Malay/"),
                ("Terjemahkan petikan ini ke bahasa Inggeris", "Inggeris/en"),
                ("这段英文在讲什么？", "-"), ("栈用英文怎么说？", "-"), ("用英文写的那一句是什么意思", "-"), ("这段英文翻译一下", "-"), ("用中文问可以吗", "-"),
                ("What does this page say?", "-"), ("How do you say stack in Chinese?", "-"), ("Why is the title written in English?", "-"), ("", "-"), ("为什么要转成二进制", "-"),
            };
            var wrong = cases.Select(c => (c.Question, c.Want, Got: AnswerLanguage.Target(c.Question) is { } t ? t.Name + "/" + t.Code : "-")).Where(c => c.Got != c.Want).ToList();
            foreach (var w in wrong) Console.WriteLine($"      '{w.Question}': {w.Got}, not {w.Want}");

            // 「翻译一下」 with no language: by what is boxed
            const string Zh = "栈是后进先出的数据结构。";
            const string En = "A stack is a last-in, first-out structure.";
            const string Ms = "Tindanan ialah struktur data yang masuk akhir dan keluar dahulu untuk pelajar.";
            var alone = new (string Question, string Material, string Want)[]
            {
                ("翻译一下", En, "中文/zh"), ("把这段翻译一下", Zh, "英文/en"), ("Translate this paragraph", En, "Chinese/zh"), ("Translate this paragraph", Zh, "English/en"),
                ("translate it", Ms, "English/en"), ("翻译这一段。", Ms, "中文/zh"), ("把这段翻译成中文", Zh, "中文/zh"), ("能帮我翻译一下吗？", En, "中文/zh"), ("Can you translate this?", Zh, "English/en"),
                ("这个词怎么翻译", En, "-"), ("这样翻译对吗", En, "-"), ("翻译一下", "", "-"), ("这一段在讲什么", En, "-"),
            };
            var off = alone.Select(c => (c.Question, c.Material, c.Want, Got: AnswerLanguage.Target(c.Question, c.Material) is { } t ? t.Name + "/" + t.Code : "-")).Where(c => c.Got != c.Want).ToList();
            foreach (var w in off) Console.WriteLine($"      '{w.Question}' over '{w.Material}': {w.Got}, not {w.Want}");
            return Task.FromResult(wrong.Count == 0 && off.Count == 0);
        });

        await Check("reader: a typed question ends with the language it asks for, and a wrong one is asked again once (12-24)", async () =>
        {
            const string EnglishAnswer = "A stack gives back the newest item first, so the last plate put down is the first one taken.";
            const string ChineseAnswer = "栈总是先把最新放进去的那一个还给你，所以最后放下的盘子最先被拿走。";
            const string GermanAnswer = "Der Stapel ist eine Struktur und das neue Element wird von oben genommen.";

            async Task<(int Calls, string First, string Last, string Text, string Note, string? To)> Ask(string question, params string[] replies)
            {
                var model = new RepliesModel(replies);
                var router = new ModelRouter();
                router.Add(model);
                var answer = await new DocLecture(router).AskCheckedAsync(new DocQuestion("f.pdf", 1, "PAGE", "boxed words", question, true), null);
                return (model.Users.Count, model.Users[0], model.Users[^1], answer.Text, answer.Note, answer.TranslateTo);
            }

            // the interface is English here
            var toEnglish = await Ask("把这段翻译成英文", EnglishAnswer);
            var toChinese = await Ask("Translate this into Chinese", ChineseAnswer);
            var toMalay = await Ask("翻译成马来文", "Petikan ini adalah tentang susunan yang dibaca dari atas ke bawah.");
            var again = await Ask("这段在讲什么？", EnglishAnswer, ChineseAnswer);
            var german = await Ask("What is this passage about?", GermanAnswer, EnglishAnswer);
            var stays = await Ask("这段在讲什么？", EnglishAnswer);
            var malay = await Ask("Apakah maksud petikan ini?", "Petikan ini adalah tentang susunan yang dibaca dari atas ke bawah.");
            var none = await Ask("", EnglishAnswer);
            var examples = await Ask("列三个英文例句", EnglishAnswer); // names a language, does not ask for the answer in it: not checked
            var about = await Ask("这段英文在讲什么？", EnglishAnswer, ChineseAnswer); // names the material's language: an ordinary question
            var shorter = await Ask("把这段英文改短一点", EnglishAnswer);
            var asEnglish = await Ask("用英文解释这一段", ChineseAnswer); // still not in the language asked for: the button translates into that one
            // a real 3B put the prompt's last line into Chinese and said it (12-24); a bracket of the student's own stays
            var echoed = await Ask("Translate this into Chinese", "问题：翻译成中文\n（学生要求全部用中文写）。\n\n" + ChineseAnswer, "不该再问");
            var own = await Ask("这段在讲什么？", ChineseAnswer + "（这门课的学生用英文交作业，也可以用中文写。）");
            var failing = await Ask("这段在讲什么？", EnglishAnswer, "!boom"); // the second try fails: the first answer is kept
            Console.WriteLine($"      calls {toEnglish.Calls} {toChinese.Calls} {toMalay.Calls} {again.Calls} {german.Calls} {stays.Calls} {malay.Calls} {none.Calls}; '{stays.Text.Split('\n')[0]}'");
            return toEnglish is { Calls: 1, Text: EnglishAnswer } && toEnglish.First.EndsWith("（学生要的是英文，整段用英文写。）", StringComparison.Ordinal)
                   && !toEnglish.First.Contains("请整段用简体中文回答", StringComparison.Ordinal) && !toEnglish.First.Contains("（请用简体中文回答。）", StringComparison.Ordinal)
                   && toChinese is { Calls: 1, Text: ChineseAnswer } && toChinese.First.EndsWith("(The student asked for Chinese: write it all in Chinese.)", StringComparison.Ordinal)
                   && echoed is { Calls: 1, Text: ChineseAnswer } && own.Text.EndsWith("也可以用中文写。）", StringComparison.Ordinal)
                   && toMalay.Calls == 1 && toMalay.First.EndsWith("（学生要的是马来文，整段用马来文写。）", StringComparison.Ordinal)
                   && again is { Calls: 2, Text: ChineseAnswer } && again.First.EndsWith("（请用简体中文回答。）", StringComparison.Ordinal) && again.Last.EndsWith(AnswerLanguage.StrongLine("zh"), StringComparison.Ordinal)
                   && german is { Calls: 2, Text: EnglishAnswer } && german.First.EndsWith("(Answer in English.)", StringComparison.Ordinal)
                   && stays is { Calls: 2, Text: EnglishAnswer, Note: "The model did not answer in Chinese this time.", To: "zh" } && again is { Note: "", To: null }
                   && asEnglish is { Calls: 2, Text: ChineseAnswer, To: "en" } && asEnglish.Last.EndsWith(AnswerLanguage.StrongLine("en"), StringComparison.Ordinal)
                   && about is { Calls: 2, Text: ChineseAnswer } && about.First.EndsWith("（请用简体中文回答。）", StringComparison.Ordinal)
                   && shorter.Calls == 1 && !shorter.First.Contains("简体中文", StringComparison.Ordinal)
                   && malay.Calls == 1 && malay.First.EndsWith("(Answer in the language of the question above.)", StringComparison.Ordinal)
                   && examples is { Calls: 1, Text: EnglishAnswer, To: null } && !examples.First.Contains("简体中文", StringComparison.Ordinal) && failing is { Calls: 2, Text: EnglishAnswer, To: "zh" }
                   && none.Calls == 1 && none.First.EndsWith("(Answer in English.)", StringComparison.Ordinal);
        });

        await Check("reader action: a typed question is unchanged", async () =>
        {
            var (lecture, _, users) = Recording();
            lecture.Guidance = () => "GUIDANCE-MARK";
            await lecture.AskAsync(new DocQuestion("f.pdf", 1, "page", "selected words", "what is this?", true), null);
            return !users.Single().Contains("GUIDANCE-MARK");
        });
    }

    /// <summary>One reply a call, the last one again when they run out; keeps the prompts.</summary>
    private sealed class RepliesModel(params string[] replies) : IModelProvider
    {
        public List<string> Systems { get; } = [];
        public List<string> Users { get; } = [];
        public string Id => "builtin:replies";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Systems.Add(system);
            Users.Add(user);
            var reply = replies[Math.Min(Users.Count, replies.Length) - 1];
            return reply.StartsWith('!') ? Task.FromException<string>(new InvalidOperationException(reply[1..])) : Task.FromResult(reply);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>Records the prompts and answers "ok" (under 8 letters: the language check of design 23 does not judge it).</summary>
    private sealed class ShortReplyRecorder(List<string> systems, List<string> users, string id = "test:recording") : IModelProvider
    {
        public string Id => id;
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
