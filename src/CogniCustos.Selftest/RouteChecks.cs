using System.Text.RegularExpressions;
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

        // Fable, 待定 1110 item 21 (line A 12-17 find: "Hello there" was stamped as a general request)
        await Check("route: a greeting or thanks with one common tail (there, everyone, all, a lot, so much; 呀 啊 啦 哦) is small talk, and a request after it is not", () =>
        {
            string[] talk = ["Hello there", "hi everyone", "thanks all", "thanks a lot!", "Thank you so much.", "你好呀", "谢谢啦", "谢谢啊～", "好的哦", "晚安啦"];
            string[] not = ["Hello there, add a meeting tomorrow at 3", "thanks a lot for the notes, now summarise chapter 2", "你好呀，明天下午三点开会", "hellothere", "thanks alot more"];
            return Task.FromResult(talk.All(RequestClassifier.IsSmallTalk) && !not.Any(RequestClassifier.IsSmallTalk));
        });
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

        await Check("guide 36 (5.4): the twelve fixed how-to questions, one more per new topic in each language, four near misses find nothing", () =>
        {
            (string Q, string Id)[] found =
            [
                ("怎么在对话里加日程", "chat-schedule"), ("怎么把图片里的通知加进日历", "picture-schedule"), ("怎么设置重要发件人", "mail-senders"),
                ("怎么用语音输入", "voice"), ("资料精读里怎么插小旗", "reader-pages"), ("怎么换到另一台电脑", "move-computer"),
                ("How do I confirm a proposal in the chat?", "confirm"), ("How do I check whether this computer can run everything?", "check-computer"),
                ("How do I use voice input?", "voice"), ("Can I ask in Chinese about English materials?", "other-language"),
                ("How do I save an explanation to the knowledge base?", "reader-save"), ("Where do I add an important sender?", "mail-senders"),
                // one more per new topic, Chinese and English
                ("说话能代替打字吗", "voice"), ("Can I speak instead of typing?", "voice"),
                ("跟助手说一句就能加日程吗", "chat-schedule"), ("Can I add a calendar entry by chatting?", "chat-schedule"),
                ("截图里的考试时间能加进日历吗", "picture-schedule"), ("How do I add events from a screenshot?", "picture-schedule"),
                ("线上课的链接在哪里点", "online-class"), ("How do I join an online class?", "online-class"),
                ("页码目录怎么改名", "reader-pages"), ("How do I flag a page in intensive reading?", "reader-pages"),
                ("讲解的依据在哪里看", "reader-evidence"), ("How do I check an explanation against the page?", "reader-evidence"),
                ("讲解怎么导出成文件", "reader-save"), ("How do I export an explanation?", "reader-save"),
                ("回答的语言不对怎么办", "other-language"), ("The answer came in the wrong language, what do I do?", "other-language"),
                ("怎么移除重要发件人", "mail-senders"), ("How do I remove an important sender?", "mail-senders"),
                ("怎么检查这台电脑", "check-computer"), ("How do I copy the computer check result?", "check-computer"),
                ("换电脑以后数据怎么搬", "move-computer"), ("How do I move my data to a new computer?", "move-computer"),
                ("窗口怎么保持在最前", "window"), ("How do I keep the window on top?", "window"),
                ("怎么做速记卡", "quick-cards"), ("How do I make flashcards?", "quick-cards"), // 3-3
                ("提醒卡怎么不自动收起来", "reminders"), ("提醒多久收起可以改吗", "reminders"), ("Can the cards stay until I click?", "reminders"), // user, 12-24
                ("关了窗口还会提醒吗", "reminder-settings"), ("How do I turn off Windows notifications?", "reminder-settings"), // design 45, 1-3
                // design 44: the accounts have a page of their own, and the questions about reading mail stay with the page they had
                ("没有 Thunderbird 怎么连邮箱", "mail-account"), ("应用专用密码是什么", "mail-account"), ("What is an app password?", "mail-account"),
                ("How do I connect my mailbox without Thunderbird?", "mail-account"), ("怎么读邮件", "mail"), ("How do I read mail?", "mail"),
                ("Thunderbird 怎么设置", "mail"), ("How do I set up Thunderbird?", "mail"), ("怎么下载邮件附件", "mail"),
                // design 48, 4-6: what to leave out of mail
                ("怎么不读某个人的邮件", "mail-rules"), ("How do I stop reading a sender?", "mail-rules"), ("怎么把促销邮件算成广告", "mail-rules"),
                ("新邮件一到就读怎么开", "mail-rules"), ("How do I read new mail as soon as it arrives?", "mail-rules"),
            ];
            var misses = found.Where(f => rt.Manual.SearchGuide(f.Q).FirstOrDefault()?.Id != f.Id)
                .Select(f => $"{f.Q} -> {rt.Manual.SearchGuide(f.Q).FirstOrDefault()?.Id ?? "none"}").ToList();
            var near = new[] { "语音识别的原理是什么", "电脑的组成有哪些", "What is a hyperlink in HTML?", "Explain how a microphone works" }
                .Where(q => rt.Manual.SearchGuide(q).Count > 0).Select(q => $"{q} -> {rt.Manual.SearchGuide(q)[0].Id}").ToList();
            if (misses.Count + near.Count > 0) Console.WriteLine($"      misses: {string.Join(" | ", misses)}; near misses found: {string.Join(" | ", near)}");
            return Task.FromResult(misses.Count == 0 && near.Count == 0);
        });

        await Check("guide 36 (5.4): a how question with no date goes to the guide although it says 加进日历; with a time or as a request it stays a change", () =>
        {
            RequestRoute? Route(string q) => RequestClassifier.ByRules(q, s => rt.Manual.SearchGuide(s))?.Route;
            var how = Route("怎么把图片里的通知加进日历");
            var timed = Route("怎么把明天下午三点的组会加进日历");
            var asked = Route("帮我把图片里的通知加进日历");
            Console.WriteLine($"      how {how}, with a time {timed}, a request {asked}");
            return Task.FromResult(how == RequestRoute.HowTo && timed == RequestRoute.Planner && asked == RequestRoute.Planner);
        });

        await Check("guide: the practice page, which is not offered (ruling of 12-24), is named on no page of the guide", () =>
        {
            var layout = SelfDocsLayout.Resolve(AppContext.BaseDirectory);
            var named = Directory.EnumerateFiles(layout.GuideRoot!, "*.md", SearchOption.AllDirectories)
                .Where(f => Regex.IsMatch(File.ReadAllText(f), "练薄弱页|练这一页|practi[cs]e weak pages", RegexOptions.IgnoreCase)).Select(Path.GetFileName).ToList();
            foreach (var q in new[] { "怎么练薄弱页", "How do I practise my weak pages?" }) Console.WriteLine($"      {q} -> {rt.Manual.SearchGuide(q).FirstOrDefault()?.Id ?? "none"}");
            if (named.Count > 0) Console.WriteLine("      named in: " + string.Join(", ", named));
            return Task.FromResult(named.Count == 0);
        });

        await Check("guide: asked whether a timetable, a course plan or a picture can go on the calendar, its page opens without a model; an event, a date or a request stays a change (12-24, built-in 1.5B)", () =>
        {
            RouteDecision? Route(string q) => RequestClassifier.ByRules(q, s => rt.Manual.SearchGuide(s));
            (string Said, string Topic)[] asked =
            [
                ("课程表能放进日历吗", "timetable-picture"), ("课表可以导入日历吗？", "timetable-picture"), ("请问我的课表能不能加进日历", "timetable-picture"), ("教学计划能写进日历吗", "course-plan"),
                ("Can my class timetable go on the calendar?", "timetable-picture"), ("Can I import my timetable into the calendar?", "timetable-picture"),
            ];
            string[] changes = ["明天的会能放进日历吗", "课表能不能帮我放进日历", "课表明天能放进日历吗", "能把课表里周一的课放进日历吗，帮我加一下", "把课程表放进日历", "数据结构课能放进日历吗"];
            var wrong = asked.Where(a => Route(a.Said) is not { Route: RequestRoute.HowTo } r || r.Guide.FirstOrDefault()?.Id.EndsWith(a.Topic, StringComparison.Ordinal) != true)
                .Select(a => $"{a.Said} -> {Route(a.Said)?.Route} {Route(a.Said)?.Basis} {Route(a.Said)?.Guide.FirstOrDefault()?.Id} {Route(a.Said)?.Guide.FirstOrDefault()?.Score:0.00} {Route(a.Said)?.Guide.FirstOrDefault()?.TitleHits}")
                .Concat(changes.Where(c => Route(c)?.Route == RequestRoute.HowTo).Select(c => $"{c} -> HowTo")).ToList();
            if (wrong.Count > 0) Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("guide: asked what it can do or what it is, in whatever words, the first topic is the overview (12-24, a new student's first sentence)", async () =>
        {
            var asked = new[]
            {
                "你好，你能帮我做什么？", "你能做什么", "你可以帮我干什么呀", "你会什么", "你都能做些什么？", "能帮我做什么", "你有什么功能", "这个软件是干什么用的", "你是谁？", "你好，你是谁",
                "你是做什么的", "助手能干啥", "这个助手有什么用", "Hi, what can you do for me?", "what can you do", "What can you help me with?", "How can you help me?", "who are you",
                "Hello! What does this app do?", "What can this app do?", "What is this app for?",
            };
            var other = new[]
            {
                "你能帮我做什么菜的菜谱", "你能帮我把明天的会改到后天吗", "这个系统的用例有哪些", "死锁是什么", "你是什么意思", "what does it do", "What can I do to pass the exam?", "What do you think of this plan?",
                "这个算法能做什么", "who are you talking about", "What is this app's competitor analysis about?", "周五我要做什么", "How can you prove it?",
            };
            // 12-24: one's things on a new computer. What names something else, or asks nothing, is not that question
            var moving = new[]
            {
                "新买的电脑怎么把原来的数据搬过来", "换了新笔记本，之前的东西怎么弄过去", "换电脑了，新电脑上怎么把日程和笔记转过去？", "可以把任务复制到另一台电脑吗", "I got a new laptop, how do I move my stuff to it",
                "How can I transfer all my data to a new computer?", "can I copy my calendar and tasks to another laptop",
            };
            var notMoving = new[]
            {
                "换了新电脑，帮我把周五的会改到周六", "怎么把照片搬到新电脑", "周六把新电脑搬到宿舍", "新电脑放在哪里比较好", "How do I get a new laptop for this course?", "how do I move my photos to a new laptop",
                "buy a new laptop on Friday at 3pm", "怎么把新的笔记本里的内容整理一下", "how do I copy the notes of another chapter",
            };
            var folder = Path.Combine(AppContext.BaseDirectory, "overview-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var fresh = CogniCustosRuntime.Create(folder);
                var wrong = other.Concat(notMoving).Where(q => RequestClassifier.OwnTopic(q) is not null).Select(q => $"{q} is taken for it").ToList();
                foreach (var q in asked.Concat(moving))
                {
                    var (reply, title) = (await fresh.ChatReplyAsync(q), moving.Contains(q) ? q.Any(c => c > 0x2E7F) ? "换到另一台电脑" : "Move to another computer" : q.Any(c => c > 0x2E7F) ? "这个程序能做什么" : "What this app does");
                    if (!reply.Answer.Contains(title, StringComparison.Ordinal)) wrong.Add($"{q} -> {reply.Answer.Replace("\n", " ")[..Math.Min(60, reply.Answer.Length)]}");
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("design 42 (5.4, X1): a how question about deadlines goes to the guide by the rules; deadlines asked about or set do not", () =>
        {
            RequestRoute? Route(string q) => RequestClassifier.ByRules(q, s => rt.Manual.SearchGuide(s))?.Route;
            var how = new[] { "How do I add a deadline?", "How can I change a deadline?", "怎么加截止日期", "截止日期怎么设置？", "How do I set a due date for a task?" };
            var notHow = new[]
            {
                "Is there a deadline for the SAD report?", "有没有截止日期？", "What deadlines do I have this week?", "我这周有哪些截止？",
                "Add a deadline for the SAD report on Friday", "把SAD报告的截止日期改到周五", "How do I add the SAD deadline on Friday 3pm?",
                "I'm in the middle of my report",
            };
            var wrong = how.Where(q => Route(q) != RequestRoute.HowTo).Select(q => $"{q} -> {Route(q)}")
                .Concat(notHow.Where(q => Route(q) == RequestRoute.HowTo).Select(q => $"{q} -> how-to")).ToList();
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("FB-09: 怎么还、怎么没、怎么办、怎么回事 and the like do not open a how question; 怎么样才能 and 该怎么 still do", () =>
        {
            RequestRoute? Route(string q) => RequestClassifier.ByRules(q, s => rt.Manual.SearchGuide(s))?.Route;
            var notHow = new[]
            {
                "怎么还没加进日历？", "怎么没把作业加进日历", "怎么办，我把考试加错了", "怎么回事，加进日历的组会不见了", "怎么又把组会加了两遍",
                "怎么样了，组会加进日历了吗", "怎么不把作业加进日历",
            };
            var how = new[] { "怎么把图片里的通知加进日历", "怎么样才能把图片里的通知加进日历", "怎么样把图片里的通知加进日历", "该怎么把图片里的通知加进日历" };
            var wrong = notHow.Where(q => Route(q) == RequestRoute.HowTo).Select(q => $"{q} -> how-to")
                .Concat(how.Where(q => Route(q) != RequestRoute.HowTo).Select(q => $"{q} -> {Route(q)}")).ToList();
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("review 12-11 (m2): a how question that names a time the calendar reads (15:00, 8:00, 三点) is an add, not the guide", () =>
        {
            RequestRoute? Route(string q) => RequestClassifier.ByRules(q, s => rt.Manual.SearchGuide(s))?.Route;
            var cases = new[] { "怎么把截图里15:00的考试加进日历", "怎么把8:00的早课加进日历", "怎么把三点的组会加进日历" };
            var wrong = cases.Where(q => Route(q) != RequestRoute.Planner).Select(q => $"{q} -> {Route(q)}").ToList();
            // no time: 「第三点」 and 「点击」 are not hours
            var notTimes = new[] { "怎么把图片里的通知加进日历", "怎么把通知的第三点加进日历" };
            wrong.AddRange(notTimes.Where(q => Route(q) != RequestRoute.HowTo).Select(q => $"{q} -> {Route(q)}"));
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("review 12-11 (m3): asking how and then asking outright is a request; asking how alone, or asking to be told, stays with the guide", () =>
        {
            RequestRoute? Route(string q) => RequestClassifier.ByRules(q, s => rt.Manual.SearchGuide(s))?.Route;
            var asks = new[] { "How do I add the quiz to my calendar? Can you just add it for me", "怎么把作业加进日历？帮我加一下" };
            var howOnly = new[] { "怎么把图片里的通知加进日历", "How do I add something to the calendar?", "怎么把图片里的通知加进日历？请告诉我" };
            var wrong = asks.Where(q => Route(q) != RequestRoute.Planner).Select(q => $"{q} -> {Route(q)}")
                .Concat(howOnly.Where(q => Route(q) != RequestRoute.HowTo).Select(q => $"{q} -> {Route(q)}")).ToList();
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("review 12-14 (m3): a later question is not a request; a later sentence or clause that asks the assistant to do it, or a command, is", () =>
        {
            RequestRoute? Route(string q) => RequestClassifier.ByRules(q, s => rt.Manual.SearchGuide(s))?.Route;
            // a follow-up question after a how question: the guide, even when it says "remind me" or names a change
            var guide = new[]
            {
                "How do I set a reminder? Will it remind me on my phone?", "怎么把通知加进日历？为什么我加进日历后看不到？",
                "怎么设置提醒？提醒我的时间可以改吗？", "怎么删除日程？能不能批量删除？",
                "怎么把图片里的通知加进日历？请告诉我", "How do I add the quiz to my calendar? Can you tell me",
            };
            // asking the assistant to do it, in a later sentence or after a comma: the planner
            var planner = new[]
            {
                "怎么把作业加进日历？你帮我加一下吧。", "怎么把作业加进日历，你帮我加一下吧",
                "How do I add the quiz to my calendar? Can you add it for me?", "How do I add the quiz to my calendar, can you just add it for me",
                "怎么加日程？能不能帮我加进日历？",
            };
            // the later sentence itself, then the route; 「怎么设置提醒」 reaches the reminders topic since its asks line has it (12-14)
            var reminder = "怎么设置提醒？提醒我的时间可以改吗？";
            var wrong = guide.Where(RequestClassifier.LaterSentenceAsks).Select(q => $"{q}: later sentence taken as a request")
                .Concat(planner.Where(q => !RequestClassifier.LaterSentenceAsks(q)).Select(q => $"{q}: later request missed"))
                .Concat(guide.Where(q => Route(q) != RequestRoute.HowTo).Select(q => $"{q} -> {Route(q)}"))
                .Concat(planner.Where(q => Route(q) != RequestRoute.Planner).Select(q => $"{q} -> {Route(q)}")).ToList();
            var topic = rt.Manual.SearchGuide(reminder).FirstOrDefault()?.Id;
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}; {reminder} -> {topic ?? "no topic"}");
            return Task.FromResult(wrong.Count == 0 && topic == "reminders");
        });

        await Check("review 12-14 (m2): 「第 3 点」, 「第13点」, 「第十三点」 and 「这两点」, 「那几点」, 「以下三点」, 「上述两点」, 「前三点」 are not hours; 下午三点, 3点, 15:00, 三点半 are", () =>
        {
            RequestRoute? Route(string q) => RequestClassifier.ByRules(q, s => rt.Manual.SearchGuide(s))?.Route;
            var notTimes = new[] { "第 3 点", "第13点", "第十三点", "这两点", "那几点", "以下三点", "上述两点", "前三点" }
                .Select(w => $"怎么把通知里的{w}加进日历").ToArray();
            var times = new[] { "下午三点", "3点", "15:00", "三点半" }.Select(w => $"怎么把{w}的组会加进日历").ToArray();
            var wrong = notTimes.Where(q => Route(q) != RequestRoute.HowTo).Select(q => $"{q} -> {Route(q)}")
                .Concat(times.Where(q => Route(q) != RequestRoute.Planner).Select(q => $"{q} -> {Route(q)}")).ToList();
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("guide 36 (5.4): every topic has its three head lines, a unique order, a body of at most 700 characters, the same names in both languages", () =>
        {
            if (RepoRoot() is not { } repo) return Task.FromResult(true); // outside a repository: nothing to read
            var root = Path.Combine(repo, "docs", "user-guide");
            var zh = Directory.GetFiles(Path.Combine(root, "zh"), "*.md").Select(Path.GetFileName).Order().ToList();
            var en = Directory.GetFiles(Path.Combine(root, "en"), "*.md").Select(Path.GetFileName).Order().ToList();
            var problems = new List<string>();
            if (!zh.SequenceEqual(en)) problems.Add("names differ: " + string.Join(",", zh.Except(en).Concat(en.Except(zh))));
            foreach (var language in new[] { "zh", "en" })
            {
                var orders = new Dictionary<string, string>();
                foreach (var file in Directory.GetFiles(Path.Combine(root, language), "*.md"))
                {
                    var text = File.ReadAllText(file).Replace("\r\n", "\n");
                    var parts = text.Split("---\n", 3);
                    var head = parts.Length == 3 ? parts[1].Split('\n', StringSplitOptions.RemoveEmptyEntries) : [];
                    var name = $"{language}/{Path.GetFileName(file)}";
                    if (head.Length < 3 || !head[0].StartsWith("title: ") || !head[1].StartsWith("asks: ") || !head[2].StartsWith("order: "))
                    {
                        problems.Add(name + ": head lines");
                        continue;
                    }
                    var order = head[2]["order: ".Length..].Trim();
                    if (orders.TryGetValue(order, out var other)) problems.Add($"{name}: order {order} also in {other}");
                    orders[order] = name;
                    if (parts[2].Trim().Length > 700) problems.Add($"{name}: body {parts[2].Trim().Length} characters");
                    var steps = parts[2].Split('\n').Count(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\d+\. "));
                    if (steps is < 3 or > 7) problems.Add($"{name}: {steps} steps");
                }
            }
            if (problems.Count > 0) Console.WriteLine("      " + string.Join(" | ", problems));
            return Task.FromResult(problems.Count == 0);
        });

        // 12-29: the pages in Malay stand beside the English ones, step by step, and name what the Malay screen shows; every page of the three languages says where to click first
        await Check("guide (12-29): the Malay pages hold the same topics, order and steps as the English ones, every page says where it is found, and every name in bold is one of the screen's own words", () =>
        {
            if (RepoRoot() is not { } repo) return Task.FromResult(true); // outside a repository: nothing to read
            var problems = new List<string>();
            Dictionary<string, (string Head, string Body)> Pages(string language) => Directory.GetFiles(Path.Combine(repo, "docs", "user-guide", language), "*.md").ToDictionary(f => Path.GetFileNameWithoutExtension(f)!, f =>
                File.ReadAllText(f).Replace("\r\n", "\n").Split("---\n", 3) is [_, var head, var body] ? (head, body.Trim()) : (string.Empty, string.Empty));
            static int Steps(string body) => body.Split('\n').Count(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\d+\. "));
            static string Of(string head, string key) => head.Split('\n').FirstOrDefault(l => l.StartsWith(key + ": ", StringComparison.Ordinal))?[(key.Length + 2)..].Trim() ?? string.Empty;
            var (en, ms) = (Pages("en"), Pages("ms"));
            if (!en.Keys.Order().SequenceEqual(ms.Keys.Order())) problems.Add("names differ: " + string.Join(",", en.Keys.Except(ms.Keys).Concat(ms.Keys.Except(en.Keys))));
            foreach (var (id, page) in ms)
                if (en.TryGetValue(id, out var its) && (Of(page.Head, "order") != Of(its.Head, "order") || Steps(page.Body) != Steps(its.Body) || page.Body.Split('\n').Length != its.Body.Split('\n').Length || Of(page.Head, "title").Length == 0 || Of(page.Head, "asks").Length == 0)) problems.Add($"ms/{id}: not like en/{id}");
            foreach (var language in new[] { "zh", "en", "ms" })
            {
                var words = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(repo, "src", "CogniCustos.Ui", "Resources", $"Lang.{language}.axaml")), ">([^<>]+)<").Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).TrimEnd('.', '…', ':', '：', ' ')).ToHashSet(StringComparer.Ordinal);
                foreach (var (id, page) in Pages(language))
                {
                    if (Of(page.Head, "where").Length == 0) problems.Add($"{language}/{id}: does not say where");
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(page.Body, @"\*\*([^*]+)\*\*"))
                        if (!words.Contains(m.Groups[1].Value.TrimEnd('.', '…', ':', '：', ' '))) problems.Add($"{language}/{id}: \"{m.Groups[1].Value}\" is on no button");
                }
            }

            foreach (var topic in rt.Manual.Topics("ms")) if (topic.Language != "ms" || topic.Where.Length == 0) problems.Add($"{topic.Id}: read in {topic.Language}");
            if (problems.Count > 0) Console.WriteLine("      " + string.Join(" | ", problems.Take(12)));
            return Task.FromResult(problems.Count == 0);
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

        await Check("howto (12-11 ruling): with a Chinese interface, an English question sends the model the English instruction, headings and topic", async () =>
        {
            var folder = Own("howtolang");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var model = new ScriptedChatProvider("1. 在「今天」页点「新增日程」。", "1. On **Today** click **New entry**.");
                runtime.AddModel(model);
                var zh = await runtime.ChatReplyAsync("怎么添加日程？");
                var en = await runtime.ChatReplyAsync("How do I add a calendar entry?");
                var shown = model.Systems.Select(s => s.Split('\n')[0]).ToList();
                Console.WriteLine($"      systems: {string.Join(" | ", shown)}; {model.Users.Count} call(s)");
                return model.Users.Count == 2 && zh.Route?.Did == "guide" && en.Route?.Did == "guide"
                       && model.Systems[0].StartsWith("你是 CogniCustos", StringComparison.Ordinal) && model.Users[0].Contains("--- 使用说明 ---")
                       && model.Users[0].Contains("学生的问题：")
                       && model.Systems[1].StartsWith("You are the CogniCustos", StringComparison.Ordinal) && !model.Systems[1].Any(c => c >= 0x4E00 && c <= 0x9FFF)
                       && model.Users[1].Contains("--- The guide ---") && model.Users[1].Contains("The student's question: ")
                       && model.Users[1].Contains("**Add**");
            }
            finally { Drop(folder); }
        });

        // design 42, A (R1-R4) and C (R9-R10), 12-16 coordinator
        await Check("howto: a small model on this computer gets the guide topic as written, no model call; the size rule (design 42, A)", async () =>
        {
            var folder = Own("howtosmall");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var builtin = new GuideSizeModel("builtin:test-1.5b");
                var runtime = CogniCustosRuntime.Create(folder);
                runtime.AddModel(builtin);
                var page = await runtime.ChatReplyAsync("怎么添加日程？");
                // a fallback chain is judged by its first model: built-in first is small, a 7B first is not
                var mixedFolder = Own("howtosmall-chain");
                var big = new GuideSizeModel("ollama:qwen2.5:7b");
                var chained = CogniCustosRuntime.Create(mixedFolder);
                chained.AddModel(big);
                chained.AddModel(new GuideSizeModel("builtin:test-1.5b"));
                var worded = await chained.ChatReplyAsync("怎么添加日程？");
                Drop(mixedFolder);
                bool Small(string id) => OnDevice.IsSmall(new GuideSizeModel(id));
                var sizes = Small("builtin:x") && Small("ollama:qwen2.5:1.5b") && Small("ollama:smollm2:360m")
                            && !Small("ollama:qwen2.5:3b") && !Small("ollama:qwen2.5:7b") && !Small("ollama:llama3.2")
                            && !Small("stub:scripted") && !Small("cloud:qwen2.5:1.5b");
                Console.WriteLine($"      built-in: {page.Route?.Did}, {builtin.Calls} call(s), {page.Answer.Split('\n')[0]}; 7B first: {worded.Route?.Did}, {big.Calls} call(s); sizes {sizes}");
                return page.Route is { Kind: "how-to", Did: "guide-page", ByProgram: true } && builtin.Calls == 0
                       && page.Answer.StartsWith("使用说明《", StringComparison.Ordinal) && page.Answer.Contains("》里写着：\n\n")
                       && page.Answer.Contains("新增日程") && !page.Answer.Contains("没有答上来") && !page.Answer.Contains("中 / EN")
                       && worded.Route?.Did == "guide" && big.Calls >= 1 && sizes;
            }
            finally { PromptLanguage.Set(was); Drop(folder); }
        });

        await Check("howto: the see-also line, and T51 under a guide answer when the screen is in the other language (design 42, A R3 and C)", async () =>
        {
            var folder = Own("howtot51");
            var bareFolder = Own("howtot51-none");
            var was = PromptLanguage.Code;
            try
            {
                // R3 on made-up topics: a second topic at nine tenths of the first and with a title term is named, not pasted
                var first = new GuideHit("a", "zh", "添加日程", "1. 点「日历」。", 1.0, 2);
                var near = new GuideHit("b", "zh", "修改日程", "1. 点那一条。", 0.95, 1);
                var named = GuideAnswers.Page([first, near]);
                var r3 = named == "使用说明《添加日程》里写着：\n\n1. 点「日历」。\n\n相近的还有《修改日程》。"
                         && GuideAnswers.Page([first, near with { Score = 0.85 }]) == "使用说明《添加日程》里写着：\n\n1. 点「日历」。"
                         && GuideAnswers.Page([first, near with { TitleHits = 0 }]) == "使用说明《添加日程》里写着：\n\n1. 点「日历」。"
                         && GuideAnswers.Page([new GuideHit("a", "en", "Add an entry", "1. Click **Calendar**.", 1.0, 2), near with { Language = "en", Title = "Change an entry" }])
                            == "From the guide topic \"Add an entry\":\n\n1. Click **Calendar**.\n\nSee also \"Change an entry\"."
                         // Fable 12-17 (待定 1110 起第 19 条): a topic the first one's own text already points to is not named again
                         && GuideAnswers.Page([first with { Body = "1. 点「日历」。改已有的，见《修改日程》。" }, near])
                            == "使用说明《添加日程》里写着：\n\n1. 点「日历」。改已有的，见《修改日程》。"
                         && GuideAnswers.Page([new GuideHit("a", "en", "Add an entry", "1. Click **Calendar**. To change one, see \"Change an entry\".", 1.0, 2),
                                near with { Language = "en", Title = "Change an entry" }])
                            == "From the guide topic \"Add an entry\":\n\n1. Click **Calendar**. To change one, see \"Change an entry\"."
                         && GuideAnswers.ScreenLanguageLine("zh", "zh") is null && GuideAnswers.ScreenLanguageLine("en", "en") is null && GuideAnswers.ScreenLanguageLine("ms", "ms") is null
                         // 12-29: Malay has its own pages and its own screen
                         && GuideAnswers.ScreenLanguageLine("ms", "zh")?.Contains("skrin anda dalam bahasa Cina", StringComparison.Ordinal) == true && GuideAnswers.ScreenLanguageLine("ms", "en")?.Contains("bahasa Inggeris", StringComparison.Ordinal) == true
                         && GuideAnswers.ScreenLanguageLine("en", "ms")?.Contains("your screen is in Malay", StringComparison.Ordinal) == true && GuideAnswers.ScreenLanguageLine("zh", "ms")?.Contains("马来文界面", StringComparison.Ordinal) == true;

                var builtin = new GuideSizeModel("builtin:test-1.5b");
                var runtime = CogniCustosRuntime.Create(folder);
                runtime.AddModel(builtin);
                PromptLanguage.Set("zh");
                var same = await runtime.ChatReplyAsync("怎么添加日程？");
                var enOnZh = await runtime.ChatReplyAsync("How do I add a calendar entry?");
                PromptLanguage.Set("en");
                var zhOnEn = await runtime.ChatReplyAsync("怎么添加日程？");
                // with no model the topic as written (guide-verbatim) gets the line too; "nothing found" does not
                var bare = CogniCustosRuntime.Create(bareFolder);
                var verbatim = await bare.ChatReplyAsync("怎么添加日程？");
                var none = await bare.ChatReplyAsync("这个软件支持蓝牙耳机吗？");
                PromptLanguage.Set(was);
                const string ZhLine = "上面的按钮名是中文界面的叫法，你现在用的是英文界面；点左下角的语言按钮（中 / EN / BM）可以换。";
                const string EnLine = "The button names above are the English ones; your screen is in Chinese. Use the language button at the bottom left (中 / EN / BM) to change it.";
                Console.WriteLine($"      R3 {r3}; same {same.Route?.Did}; en on zh {enOnZh.Route?.Did}; zh on en {zhOnEn.Route?.Did}; no model {verbatim.Route?.Did}; none {none.Route?.Did}");
                return r3 && same.Route?.Did == "guide-page" && !same.Answer.Contains("中 / EN")
                       && enOnZh.Route?.Did == "guide-page" && enOnZh.Answer.StartsWith("From the guide topic", StringComparison.Ordinal) && enOnZh.Answer.EndsWith("\n\n" + EnLine, StringComparison.Ordinal)
                       && zhOnEn.Route?.Did == "guide-page" && zhOnEn.Answer.EndsWith("\n\n" + ZhLine, StringComparison.Ordinal)
                       && verbatim.Route?.Did == "guide-verbatim" && verbatim.Answer.EndsWith("\n\n" + ZhLine, StringComparison.Ordinal)
                       && none.Route?.Did == "guide-none" && !none.Answer.Contains("中 / EN") && builtin.Calls == 0;
            }
            finally { PromptLanguage.Set(was); Drop(folder); Drop(bareFolder); }
        });

        await Check("howto: the names in a model's guide answer are checked against the guide it was given (design 42, B R5-R8)", () =>
        {
            const string Guide = "1. 点「日历」，再点「新增日程」。\n2. Click **New entry** on the **Today** page.";
            static bool Kept(string answer, string question = "怎么添加日程？") => GuideNames.Unsourced(answer, Guide, question, ["添加、修改、删除日程"]).Count == 0;
            var found = GuideNames.Find("先打开设置页，再点「发送」；click the Settings page, then press **Got it**. 下午三点开会，按照说明来。");
            Console.WriteLine("      found: " + string.Join(" | ", found.Select(n => n.Core is null ? n.Text : $"{n.Text} ({n.Core})")));
            return Task.FromResult(found.Select(n => n.Text).SequenceEqual(["发送", "Got it", "设置页", "Settings page"])
                && found.Single(n => n.Text == "设置页").Core == "设置" && found.Single(n => n.Text == "Settings page").Core == "Settings"
                && Kept("点「新增日程」。") && Kept("点 **新增日程**。") && Kept("点“新增日程。”") && Kept("Click **NEW ENTRY**.") && Kept("Click **ｎｅｗ ｅｎｔｒｙ**.")
                && Kept("打开日历页，点「新增日程」。") && Kept("Go to the Today page.")      // a verb-led name counts when its core is in the guide
                && Kept("点「周四组会」。", "把「周四组会」加进日历怎么做？")                  // the student's own words
                && Kept("点「添加、修改、删除日程」那一篇。")                                   // the topic's title is not checked
                && Kept("先想好时间，再写下来。")                                             // R8: no names, kept
                && !Kept("点 **Add reminder**。") && !Kept("打开提醒页。") && !Kept("Click the Reminders tab.")
                && GuideNames.Unsourced("Click **Add** then **New entry**", "Click **Address book**.", "", []).SequenceEqual(["Add", "New entry"]));
        });

        await Check("howto: a 7B answer with a made-up button is replaced by the topic as written; one with the guide's names is kept (design 42, B)", async () =>
        {
            var was = PromptLanguage.Code;
            var folders = new List<string>();
            async Task<(ChatReply Reply, int Calls)> Ask(string question, string answer)
            {
                var folder = Own("howtonames");
                folders.Add(folder);
                var model = new GuideSizeModel("ollama:qwen2.5:7b", answer, answer);
                var runtime = CogniCustosRuntime.Create(folder);
                runtime.AddModel(model);
                return (await runtime.ChatReplyAsync(question), model.Calls);
            }

            try
            {
                PromptLanguage.Set("zh");
                var madeUp = await Ask("提醒怎么设置？", "1. 打开日历，点 **Add reminder** 按钮，选好提醒的时间。");
                var gotIt = await Ask("提醒卡怎么收起来？", "点「知道了」就关掉了。");   // "怎么关掉" has the program's own answer since 12-24
                var plain = await Ask("提醒怎么设置？", "不用设置，给日程写上时间就行。");
                PromptLanguage.Set("en");
                var madeUpEn = await Ask("How do I set a reminder?", "1. Open the **Reminders** section.\n2. Tap **New Reminder**.");
                PromptLanguage.Set(was);
                Console.WriteLine($"      made up: {madeUp.Reply.Route?.Did}, {madeUp.Reply.Answer.Split('\n')[0]}; 知道了: {gotIt.Reply.Route?.Did}; no names: {plain.Reply.Route?.Did}; en: {madeUpEn.Reply.Route?.Did}, {madeUpEn.Reply.Answer.Split('\n')[0]}");
                return madeUp.Reply.Route is { Kind: "how-to", Did: "guide-names", ByProgram: true } && madeUp.Calls == 1
                       && madeUp.Reply.Answer.StartsWith("模型写的步骤和说明对不上，下面是使用说明《", StringComparison.Ordinal) && !madeUp.Reply.Answer.Contains("Add reminder")
                       && madeUp.Reply.Notes.Count == 0 && madeUp.Reply.Route.Guide.Count == 1
                       && gotIt.Reply.Route?.Did == "guide" && gotIt.Reply.Answer.StartsWith("点「知道了」", StringComparison.Ordinal)
                       && plain.Reply.Route?.Did == "guide" && plain.Reply.Answer.StartsWith("不用设置", StringComparison.Ordinal)
                       && madeUpEn.Reply.Route?.Did == "guide-names" && madeUpEn.Reply.Answer.StartsWith("The model's steps did not match the guide, so here is the topic \"", StringComparison.Ordinal)
                       && !madeUpEn.Reply.Answer.Contains("New Reminder") && !madeUpEn.Reply.Answer.Contains("中 / EN");
            }
            finally { PromptLanguage.Set(was); foreach (var f in folders) Drop(f); }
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
                return reply.Route is { Kind: "how-to", Did: "guide-none" } && reply.Answer.Contains("使用说明里没有一篇正好写") && reply.Answer.Contains("不编步骤") && !reply.Answer.Contains("made-up") && model.Users.Count == 0;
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

    /// <summary>Design 42: a model known only by its id (size rule tests); counts the calls and answers a guide question with the
    /// given words (by default plain steps whose names are in the calendar topic).</summary>
    private sealed class GuideSizeModel(string id, string zh = "1. 在「今天」页点「新增日程」。", string en = "1. On **Today** click **New entry**.") : IModelProvider
    {
        public int Calls;
        public string Id => id;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(user.Contains("学生的问题") ? zh : en);
        }
    }
}
