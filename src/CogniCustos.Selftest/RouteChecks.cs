using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 05 (8.1): sorting, the guide and "how do I…", request records kept and cleared.</summary>
internal static partial class Program
{
    /// <summary>A reasoning model on this computer that answers one word and counts its calls.</summary>
    private sealed class WordModel(string? reply, string id = "builtin:word", TimeSpan? delay = null) : IModelProvider
    {
        public int Calls { get; private set; }
        public string Id { get; } = id;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Calls++;
            if (delay is { } wait) await Task.Delay(wait, ct);
            return reply ?? throw new InvalidOperationException("down");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private sealed class NetworkModel(string id, string baseUrl) : IModelProvider, INetworkModel
    {
        public string Id { get; } = id;
        public string BaseUrl { get; } = baseUrl;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult("chat");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>Runs a side effect before its first reply (another proposal arriving mid-turn).</summary>
    private sealed class SideEffectModel(Action first, params string[] replies) : IModelProvider
    {
        private int _next;
        public string Id => "builtin:side";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            if (_next == 0) first();
            return Task.FromResult(replies[Math.Min(_next++, replies.Length - 1)]);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private static async Task RouteChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        var own = Own("route");
        var rt = CogniCustosRuntime.Create(own);
        rt.Knowledge.Import(new MaterialImport("SAD notes.txt", "material", null,
            ["用例图描述参与者和系统之间的交互。include 是基础用例一定执行的子流程，extend 只在满足条件时插入。"]));

        await Check("route: twenty fixed sentences are sorted by the rules, and no model is asked", async () =>
        {
            (string Text, RequestRoute Route, string Basis)[] table =
            [
                ("/tasks", RequestRoute.Command, "slash"),
                ("帮我安排这周的复习", RequestRoute.StudyPlan, "plan-request"),
                ("帮我做个 CAT304 的复习计划", RequestRoute.StudyPlan, "plan-request"),
                ("明天下午安排复习", RequestRoute.Planner, "change-request"),
                ("帮我加一个任务：周五前交 SAD 报告", RequestRoute.Planner, "change-request"),
                ("把周四的小组讨论改到周五下午三点", RequestRoute.Planner, "change-request"),
                ("能把复习挪到周四吗？", RequestRoute.Planner, "change-request"),
                ("怎么添加日程？", RequestRoute.HowTo, "howto-guide"),
                ("这个软件能做什么？", RequestRoute.HowTo, "howto-app"),
                ("How do I confirm a proposal?", RequestRoute.HowTo, "howto-guide"),
                ("AI 笔记在哪里看？", RequestRoute.HowTo, "howto-guide"),
                ("什么是用例图？", RequestRoute.Materials, "question"),
                ("今天天气怎么样？", RequestRoute.Chat, "question"),
                ("include 和 extend 有什么区别？", RequestRoute.Materials, "question"),
                ("你好", RequestRoute.Chat, "small-talk"),
                ("谢谢", RequestRoute.Chat, "small-talk"),
                ("周五下午三点小组讨论", RequestRoute.Planner, "statement-with-time"),
                ("怎么复习操作系统比较好？", RequestRoute.Chat, "question"),
                ("学习计划怎么用？", RequestRoute.HowTo, "howto-guide"),
                ("待确认里的提议可以改吗？", RequestRoute.HowTo, "howto-guide"),
            ];
            var model = new WordModel("chat");
            var wrong = new List<string>();
            foreach (var (text, route, basis) in table)
            {
                var d = await RequestClassifier.ClassifyAsync(text, q => rt.Manual.SearchGuide(q), () => model);
                // whether a question is about the materials is decided by what the knowledge base holds (A2 step 5)
                var got = d.Route;
                if (d.Basis == "question" && got == RequestRoute.Chat
                    && (await rt.Knowledge.SearchAsync(text, 3)).Count > 0) got = RequestRoute.Materials;
                Console.WriteLine($"      {text} -> {RequestClassifier.Code(got)} / {d.Basis}");
                if (got != route || d.Basis != basis) wrong.Add($"{text}: {RequestClassifier.Code(got)}/{d.Basis}");
            }

            if (wrong.Count > 0) Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
            return wrong.Count == 0 && model.Calls == 0;
        });

        await Check("route: an undecided sentence asks the on-device model for one word; a cloud model is never asked", async () =>
        {
            (string Text, string Word, RequestRoute Route)[] cases =
            [
                ("讲个笑话", "chat", RequestRoute.Chat),
                ("操作系统的死锁", "materials", RequestRoute.Materials),
                ("记得带计算器", "plan", RequestRoute.Planner),
            ];
            var ok = true;
            foreach (var (text, word, route) in cases)
            {
                var byRules = RequestClassifier.ByRules(text, q => rt.Manual.SearchGuide(q));
                var model = new WordModel(word);
                var d = await RequestClassifier.ClassifyAsync(text, q => rt.Manual.SearchGuide(q), () => model);
                Console.WriteLine($"      {text}: rules {(byRules is null ? "none" : byRules.Basis)} -> {RequestClassifier.Code(d.Route)} ({d.Basis}, {d.ClassifierModel})");
                ok &= byRules is null && d.Route == route && d.Basis == "model" && model.Calls == 1 && d.ClassifierModel == model.Id;
            }

            // only models on this computer: not the cloud, not a hosted name, not another computer's Ollama
            var router = new ModelRouter();
            router.Add(new StubCloud());
            router.Add(new NetworkModel("ollama:qwen3-coder:480b-cloud", "http://127.0.0.1:11434"));
            router.Add(new NetworkModel("ollama:qwen2.5:3b", "http://192.168.1.9:11434"));
            var none = OnDevice.Reasoning(router);
            router.Add(new NetworkModel("ollama:qwen2.5:3b", "http://localhost:11434"));
            var local = OnDevice.Reasoning(router);
            var noModel = await RequestClassifier.ClassifyAsync("讲个笑话", q => [], () => OnDevice.Reasoning(new ModelRouter()));
            Console.WriteLine($"      no model -> {RequestClassifier.Code(noModel.Route)}; loopback picked: {local?.Id}");
            return ok && none is null && local is INetworkModel { BaseUrl: "http://localhost:11434" } && noModel.Route == RequestRoute.Other;
        });

        await Check("route: no word, a wrong word or five seconds without an answer is handled as before", async () =>
        {
            var unsure = await RequestClassifier.ClassifyAsync("讲个笑话", q => [], () => new WordModel("我不确定"));
            var broken = await RequestClassifier.ClassifyAsync("讲个笑话", q => [], () => new WordModel(null));
            var slow = await RequestClassifier.ClassifyAsync("讲个笑话", q => [], () => new WordModel("chat", delay: TimeSpan.FromSeconds(5)),
                limit: TimeSpan.FromMilliseconds(300));
            var labels = new[] { RequestClassifier.ParseLabel("plan"), RequestClassifier.ParseLabel("  Materials."), RequestClassifier.ParseLabel("how-to"),
                RequestClassifier.ParseLabel(""), RequestClassifier.ParseLabel("(内置模型调用失败)") };
            Console.WriteLine($"      unsure {unsure.Basis}/{RequestClassifier.Code(unsure.Route)}, broken {broken.Basis}, slow {slow.Basis}; labels {string.Join(",", labels.Select(l => l ?? "null"))}");
            bool Before(RouteDecision d) => d is { Route: RequestRoute.Other, Lookup: false, HoldChanges: false, GuidanceFirst: false };
            return Before(unsure) && Before(broken) && Before(slow)
                   && labels.SequenceEqual(new[] { "plan", "materials", "howto", null, null });
        });

        await Check("route: a question never runs a changing tool; small talk and a model-sorted chat do not either", async () =>
        {
            var folder = Own("routehold");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var add = """{"action":"tool","tool":"task.add","args":{"title":"made up"}}""";
                var done = """{"action":"answer","text":"好的。"}""";
                // a model asked first for one word ("chat"), then answering with a task.add it is not allowed to run
                runtime.AddModel(new ScriptedChatProvider("chat", add, done, add, done, add, done));
                foreach (var text in new[] { "讲个笑话", "你好", "什么是死锁？" }) await runtime.ChatReplyAsync(text);
                var pending = runtime.Gate.Pending().Count;
                Console.WriteLine($"      pending after three turns: {pending}");
                return pending == 0;
            }
            finally { Drop(folder); }
        });

        await Check("route: every answer carries its route, and the request record keeps it; an older record still reads", async () =>
        {
            var folder = Own("routerec");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                runtime.ClassifyByModel = false;
                runtime.Knowledge.Import(new MaterialImport("SAD notes.txt", "material", null, ["include 是一定执行的子流程，extend 是有条件插入的。"]));
                runtime.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"include 一定执行，extend 有条件。"}"""));
                var materials = await runtime.ChatReplyAsync("include 和 extend 有什么区别？");
                var command = await runtime.ChatReplyAsync("/tasks");
                var store = (SandboxStore)runtime.Sandbox;
                store.RecordRequest(new RequestTrace("an older one", "local:x", [], [], "old answer"));
                var records = store.Requests(5);
                var newest = records.FirstOrDefault(r => r.Question.StartsWith("include", StringComparison.Ordinal));
                var stored = RouteTrace.FromJson(newest?.Route);
                var older = records.First(r => r.Question == "an older one");
                Console.WriteLine($"      materials {materials.Route?.Kind}/{materials.Route?.Did} {materials.Route?.Count}; command {command.Route?.Kind}; stored {stored?.Kind}");
                return materials.Route is { Kind: "materials", Did: "passages", Count: 1, Basis: "question" }
                       && command.Route is { Kind: "command", ByProgram: true }
                       && stored is { Kind: "materials", Did: "passages" } && older.Route is null && RouteTrace.FromJson("{broken") is null;
            }
            finally { Drop(folder); }
        });

        await Check("route: proposals are counted from this turn's tool results, not from the pending list", async () =>
        {
            var folder = Own("routestaged");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                runtime.ClassifyByModel = false;
                runtime.AddModel(new SideEffectModel(
                    () => runtime.Gate.Propose("from the mail", "arrived meanwhile", BuiltinTools.TargetTasksAdd, """{"title":"mail","level":"short"}"""),
                    """{"action":"tool","tool":"task.add","args":{"title":"交 SAD 报告","due":"2026-12-11"}}""",
                    """{"action":"answer","text":"已提议。"}"""));
                var reply = await runtime.ChatReplyAsync("帮我加一个任务：周五前交 SAD 报告");
                var record = ((SandboxStore)runtime.Sandbox).Requests(1).First();
                Console.WriteLine($"      route {reply.Route?.Did} {reply.Route?.Count}; notes {string.Join(" | ", reply.Notes)}; record proposals {record.Proposals.Count}");
                return reply.Route is { Kind: "planner", Did: "proposals", Count: 1 } && record.Proposals.Count == 1
                       && reply.Notes.Any(n => n.Contains("1 条提议")) && runtime.Gate.Pending().Count == 2;
            }
            finally { Drop(folder); }
        });

        await Check("records: at most 500 requests and 90 days are kept, the work log 90 days", async () =>
        {
            var folder = Own("records");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var store = (SandboxStore)runtime.Sandbox;
                for (var i = 0; i < 503; i++) store.RecordRequest(new RequestTrace($"q{i}", "local:x", [], [], "a"));
                await store.AppendThoughtAsync("user: a made-up question");
                var byCount = store.PruneRequests(DateTimeOffset.Now);
                var left = store.RequestCount();
                var oldest = store.Requests(500).Last().Question;
                var byAge = store.PruneRequests(DateTimeOffset.Now.AddDays(91));
                var thoughts = File.ReadAllText(store.ThoughtsPath);
                Console.WriteLine($"      by count {byCount}, left {left} (oldest {oldest}); by age {byAge}, left {store.RequestCount()}");
                return byCount == 3 && left == 500 && oldest == "q3" && byAge == 500 && store.RequestCount() == 0
                       && !thoughts.Contains("made-up question");
            }
            finally { Drop(folder); }
        });

        await Check("records: clearing removes every request and the work log, also from the database file", async () =>
        {
            var folder = Own("recclear");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var store = (SandboxStore)runtime.Sandbox;
                const string secret = "zqx-made-up-question-7781";
                store.RecordRequest(new RequestTrace(secret, "local:x", [], [], "answer " + secret));
                await store.AppendThoughtAsync("user: " + secret);
                var removed = runtime.ClearRequestRecords();
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var needle = System.Text.Encoding.UTF8.GetBytes(secret);
                var found = Directory.GetFiles(folder, "cognicustos.db*", SearchOption.AllDirectories)
                    .Any(f => File.ReadAllBytes(f).AsSpan().IndexOf(needle) >= 0);
                var thoughts = File.ReadAllText(store.ThoughtsPath);
                Console.WriteLine($"      removed {removed}; still in the database files: {found}; in THOUGHTS.md: {thoughts.Contains(secret)}");
                return removed == 1 && store.RequestCount() == 0 && !found && !thoughts.Contains(secret);
            }
            finally { Drop(folder); }
        });

        await Check("guide: both languages hold the same topics, each with a title and asks", () =>
        {
            var zh = rt.Manual.Topics("zh");
            var en = rt.Manual.Topics("en");
            Console.WriteLine($"      zh {zh.Count}, en {en.Count}");
            return Task.FromResult(zh.Count >= 9 && zh.Select(t => t.Id).Order().SequenceEqual(en.Select(t => t.Id).Order())
                                   && zh.Concat(en).All(t => t.Title.Length > 0 && t.Asks.Count > 0 && t.Order < 999 && t.Body.Length > 0));
        });

        await Check("guide: twelve how-to questions find their topic; three study questions find none", () =>
        {
            (string Q, string Id)[] found =
            [
                ("怎么添加日程", "add-schedule"), ("日历怎么加安排", "add-schedule"), ("怎么确认助手的提议", "confirm"), ("提议可以改吗", "confirm"),
                ("怎么让助手排学习计划", "study-plan"), ("这个软件能做什么", "start"), ("AI 笔记在哪里看", "ai-notes"), ("怎么写给助手的指导", "ai-notes"),
                ("怎么配置云端模型", "models"), ("发云端前会检查什么", "privacy"), ("How do I add a task?", "tasks"), ("Where do I see what the AI wrote?", "ai-notes"),
            ];
            var misses = found.Where(f => rt.Manual.SearchGuide(f.Q).FirstOrDefault()?.Id != f.Id)
                .Select(f => $"{f.Q} -> {rt.Manual.SearchGuide(f.Q).FirstOrDefault()?.Id ?? "none"}").ToList();
            var none = new[] { "怎么复习操作系统比较好", "什么是用例图", "死锁的四个条件是什么" }.Where(q => rt.Manual.SearchGuide(q).Count > 0).ToList();
            if (misses.Count + none.Count > 0) Console.WriteLine($"      misses: {string.Join(" | ", misses)}; found for study questions: {string.Join(" | ", none)}");
            return Task.FromResult(misses.Count == 0 && none.Count == 0);
        });

        await Check("guide: a packaged folder needs no source tree; fs.read stays inside guide, source and README", async () =>
        {
            var folder = Own("package");
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, "guide", "zh"));
                Directory.CreateDirectory(Path.Combine(folder, "source", "src"));
                File.WriteAllText(Path.Combine(folder, "guide", "zh", "add-schedule.md"), "---\ntitle: 添加日程\nasks: 怎么添加日程\norder: 30\n---\n1. 点「日历」。\n");
                File.WriteAllText(Path.Combine(folder, "source", "src", "A.cs"), "// a made-up source file\n");
                File.WriteAllText(Path.Combine(folder, "README.md"), "# CogniCustos\n");
                File.WriteAllText(Path.Combine(folder, "private.txt"), "made-up private note");
                var layout = SelfDocsLayout.Resolve(folder);
                var docs = new SelfDocs(layout);
                await docs.IndexAsync();
                var tools = ObjectiveTools.Create(docs, rt.Checker, () => null, rt.Audit, layout, []).ToList();
                var read = tools.First(t => t.Describe().Name == "fs.read");
                async Task<bool> Reads(string path) => (await read.InvokeAsync(new Dictionary<string, string> { ["path"] = path })).Ok;
                var guideOk = await Reads(Path.Combine("guide", "zh", "add-schedule.md"));
                var sourceOk = await Reads(Path.Combine("source", "src", "A.cs"));
                var readmeOk = await Reads("README.md");
                var privateRefused = !await Reads("private.txt");
                var found = docs.SearchGuide("怎么添加日程").FirstOrDefault()?.Id;
                Console.WriteLine($"      guide {guideOk}, source {sourceOk}, README {readmeOk}, private refused {privateRefused}, found {found}");
                return layout.SourceRoots.Count == 1 && guideOk && sourceOk && readmeOk && privateRefused && found == "add-schedule";
            }
            finally { Drop(folder); }
        });

        await Check("howto: the answer comes from the guide and runs no tool; with no model the guide text is the answer", async () =>
        {
            var folder = Own("howto");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var plain = await runtime.ChatReplyAsync("怎么添加日程？");   // no model registered: the guide as written
                var model = new ScriptedChatProvider("1. 点「今天」页的「新增日程」。", """{"action":"tool","tool":"task.add","args":{"title":"x"}}""");
                runtime.AddModel(model);
                var worded = await runtime.ChatReplyAsync("怎么添加日程？");
                var tool = await runtime.ChatReplyAsync("怎么添加日程？");   // a tool call instead of an answer: the guide text, nothing run
                Console.WriteLine($"      no model: {plain.Route?.Did}; model: {worded.Route?.Did} {worded.Route?.Count}; tool: {tool.Route?.Did}; pending {runtime.Gate.Pending().Count}");
                return plain.Route is { Kind: "how-to", Did: "guide-verbatim", ByProgram: true } && plain.Answer.Contains("「新增日程」")
                       && worded.Route is { Kind: "how-to", Did: "guide", Count: >= 1 } && worded.Answer.Contains("新增日程")
                       && worded.Route.Guide.Any(g => g.Id == "add-schedule")
                       && model.Users[0].Contains("使用说明") && model.Users[0].Contains("「添加」")
                       && tool.Route is { Did: "guide-verbatim" } && runtime.Gate.Pending().Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("howto: nothing found is said by the program, not invented by a model", async () =>
        {
            var folder = Own("howtonone");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var model = new ScriptedChatProvider("made-up steps");
                runtime.AddModel(model);
                var reply = await runtime.ChatReplyAsync("这个软件支持蓝牙耳机吗？");
                Console.WriteLine($"      {reply.Route?.Kind}/{reply.Route?.Did}; asked the model {model.Users.Count} time(s)");
                return reply.Route is { Kind: "how-to", Did: "guide-none" } && reply.Answer.Contains("使用说明里没有找到") && !reply.Answer.Contains("made-up");
            }
            finally { Drop(folder); }
        });

        await Check("doc.search: the guide comes first, then README, then source", async () =>
        {
            var r = await rt.Tools.InvokeAsync("doc.search", new Dictionary<string, string> { ["query"] = "怎么添加日程" });
            var first = r.Content.Split('\n').FirstOrDefault() ?? "";
            Console.WriteLine($"      first: {first}");
            return r.Ok && first.Contains("使用说明");
        });

        await Check("prompts: the classifier prompt is locked; the help prompt carries the language rule", () =>
            Task.FromResult(PromptCatalog.Get(PromptKeys.RouteClassify).Segments.All(s => s.Kind == PromptSegmentKind.Locked)
                            && PromptCatalog.Get(PromptKeys.HelpAnswer).WantsLanguage
                            && !PromptCatalog.Get(PromptKeys.RouteClassify).WantsLanguage));

        Drop(own);
    }
}
