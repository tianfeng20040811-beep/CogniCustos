using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 56: a question about this program finds its guide topic in the student's own words, or goes on as it was.</summary>
internal static partial class Program
{
    /// <summary>
    /// Answers the intent frame with <paramref name="frame"/>, a guide pick with <paramref name="pick"/> ("throw": the call fails) and the
    /// second question with <paramref name="kind"/>, whether the app can do it with <paramref name="can"/>, and design 57's two questions with
    /// <paramref name="where"/> (null: an answer that is not of the form) and <paramref name="job"/>; <paramref name="about"/> is what the
    /// smallest model says of a sentence (design 56, R6).
    /// </summary>
    private sealed class GuideModel(string pick, string? frame = null, string id = "ollama:pick-test:7b", string kind = "usage", string can = "no",
        string? where = null, string job = "answer", string about = "other") : IConstrainedModelProvider
    {
        public List<string> Offered { get; } = [];
        public List<string> Asked { get; } = [];
        public List<string> Systems { get; } = [];
        public List<string> Users { get; } = [];
        public int WhereAsked { get; private set; }
        public int AboutAsked { get; private set; }
        public int FramesAsked { get; private set; }
        public string Says { get; set; } = "made-up answer";

        /// <summary>What it says at the first plain calls, in order; <see cref="Says"/> once they are used up.</summary>
        public Queue<string> SaysFirst { get; init; } = new();

        /// <summary>What it says when the prompt gives it no tools; the same as ever when null.</summary>
        public string? SaysWithoutTools { get; init; }

        /// <summary>What it says once a tool's result stands in the prompt; the same as ever when null.</summary>
        public string? SaysAfterTools { get; init; }
        public TimeSpan Takes { get; init; }

        /// <summary>The lines of a message it takes for the student's own words (design 57, R3); any other line is the pasted text's.</summary>
        public IReadOnlyList<string> OwnLines { get; init; } = [];
        public int LinesAsked { get; private set; }

        /// <summary>Who does the thing in a sentence with a day in it (design 57, R1).</summary>
        public string Who { get; init; } = "student";
        public int WhoAsked { get; private set; }

        /// <summary>What it says of a sentence after a text it made (design 57, R12).</summary>
        public string Next { get; set; } = "ask";
        public int NextAsked { get; private set; }
        public string Id => id;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            lock (Systems)
            {
                Systems.Add(system);
                Users.Add(user);
                if (SaysFirst.TryDequeue(out var first)) return Task.FromResult(first);
            }

            return Task.FromResult(SaysWithoutTools is { } plain && (system.Contains("这一次没有工具") || user.Contains("Now answer the student in plain words.")) ? plain
                : SaysAfterTools is { } after && user.Contains("--- 你已经调用的工具与结果 ---") ? after : Says);
        }

        /// <summary>The frame it reads of one question, by what it was sent; null for a question read as usual.</summary>
        public Func<string, string?>? FrameOf { get; init; }

        /// <summary>What it reads of every sentence after the first one; the same frame as ever when null.</summary>
        public string? ThenFrame { get; init; }

        private const string AskFrame = """{"act": "ask", "kind": "event", "which": [], "all": false, "date_text": "", "time_text": "", "title_text": "", "place_text": ""}""";

        public async Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (output.KeepPrefix)
            {
                FramesAsked++;
                return FrameOf?.Invoke(user) ?? (FramesAsked > 1 && ThenFrame is { } then ? then : frame ?? AskFrame);
            }

            if (ReferenceEquals(output, WorkNow.WhereOutput))
            {
                WhereAsked++;
                return where is null ? "?" : "{\"where\": \"" + where + "\"}";
            }

            if (ReferenceEquals(output, WorkNow.NextOutput))
            {
                NextAsked++;
                return "{\"next\": \"" + Next + "\"}";
            }

            if (ReferenceEquals(output, WorkNow.WhoOutput))
            {
                WhoAsked++;
                return "{\"who\": \"" + Who + "\"}";
            }

            if (ReferenceEquals(output, WorkNow.LineOutput))
            {
                LinesAsked++;
                var shown = user.Replace("\r\n", "\n").TrimEnd().Split('\n')[^2];   // "一行：…" or "Line: …", and then the empty answer
                return OwnLines.Any(l => shown.EndsWith(l, StringComparison.Ordinal)) ? "{\"line\": \"ask\"}" : "{\"line\": \"text\"}";
            }

            if (ReferenceEquals(output, GuidePick.AboutOutput))
            {
                AboutAsked++;
                return "{\"about\": \"" + about + "\"}";
            }

            if (ReferenceEquals(output, WorkNow.JobOutput)) return "{\"job\": \"" + job + "\"}";
            if (ReferenceEquals(output, GuidePick.KindOutput))
            {
                lock (Asked) Asked.Add(user);
                return "{\"kind\": \"" + kind + "\"}";
            }

            if (ReferenceEquals(output, GuidePick.CanOutput)) return "{\"answer\": \"" + can + "\"}";

            lock (Offered) Offered.Add(system);
            if (pick == "throw") throw new InvalidOperationException("scripted failure");
            if (Takes > TimeSpan.Zero) await Task.Delay(Takes, ct).ConfigureAwait(false);
            return pick;
        }
    }

    private static async Task GuidePickChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder) { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }

        await Check("guide 56: every topic says in one line what a student comes to it for, in both languages", async () =>
        {
            if (RepoRoot() is not { } repo) return true; // outside a repository: nothing to read
            var docs = new SelfDocs(repo);
            await docs.IndexAsync();
            var bad = new[] { ("zh", 60), ("en", 140) }.SelectMany(l => docs.Topics(l.Item1).Where(t => t.About.Length == 0 || t.About.Length > l.Item2)
                .Select(t => $"{l.Item1}/{t.Id} ({t.About.Length})")).ToList();
            Console.WriteLine($"      {docs.TopicCount("zh")} + {docs.TopicCount("en")} topics; wrong: {string.Join(", ", bad)}");
            return docs.TopicCount("zh") > 0 && bad.Count == 0;
        });

        await Check("guide 56 (R2): each topic's own questions put it among the first three; a word few topics use beats a common one", async () =>
        {
            if (RepoRoot() is not { } repo) return true;
            var docs = new SelfDocs(repo);
            await docs.IndexAsync();
            int asked = 0, first = 0;
            var lost = new List<string>();
            foreach (var language in new[] { "zh", "en" })
                foreach (var topic in docs.Topics(language))
                    foreach (var ask in topic.Asks)
                    {
                        var near = docs.NearestTopics(ask, 3);
                        asked++;
                        if (near.Count > 0 && near[0].Topic.Id == topic.Id) first++;
                        else if (near.All(t => t.Topic.Id != topic.Id)) lost.Add($"{ask} ({topic.Id})");
                    }
            var rare = docs.NearestTopics("电脑上没有 WebView2 怎么办", 1).FirstOrDefault()?.Topic.Id;
            var nothing = docs.NearestTopics("what is a deadlock", 3).Count;
            Console.WriteLine($"      {asked} questions, {first} put their topic first, {lost.Count} not in three: {string.Join(" | ", lost)}; WebView2 -> {rare}; deadlock -> {nothing}");
            return asked > 200 && first >= asked * 9 / 10 && lost.Count <= 3 && rare == "portal" && nothing == 0;
        });

        // 12-25, on the built-in model: 「快捷键有哪些」 got keys that do not exist, 「没有网能用吗」 "I cannot access the network"
        await Check("guide ask: a page's own question opens that page, with small words round it and without a model; other sentences are left alone", async () =>
        {
            if (RepoRoot() is not { } repo) return true;
            var docs = new SelfDocs(repo);
            await docs.IndexAsync();
            var pages = new (string Said, string Topic)[]
            {
                ("快捷键有哪些", "language-keys"), ("请问快捷键有哪些呀？", "language-keys"), ("怎么换成英文界面", "language-keys"), ("怎么让它读我的邮件", "mail"), ("怎么删掉一个日程", "add-schedule"),
                ("没有网能用吗", "privacy"), ("要不要装别的东西", "start"), ("怎么换个大一点的模型", "models"), ("点了确认之后去哪看", "confirm"), ("怎么把日程导到手机上", "phone-calendar"),
                ("does it work offline?", "privacy"), ("hey, how can I delete an event?", "add-schedule"), ("Where are my files stored", "data"), ("how do I use a bigger model", "models"), ("do I need to install anything else?", "start")
            };
            var other = new[] { "快捷键", "明天下午三点小组会", "怎么证明这个定理", "没有网", "what is a deadlock", "delete the event on Friday", "how do I solve question 3", "小组会改到四点", "你好" };
            var wrong = pages.Where(p => docs.AskedFor(p.Said)?.Id != p.Topic).Select(p => $"{p.Said} -> {docs.AskedFor(p.Said)?.Id ?? "none"}")
                .Concat(other.Where(o => docs.AskedFor(o) is not null).Select(o => $"{o} -> {docs.AskedFor(o)!.Id}")).ToList();
            var own = docs.Topics("zh").Concat(docs.Topics("en")).SelectMany(t => t.Asks.Concat(t.Also).Select(a => (Ask: a, t.Id))).ToList();
            var lost = own.Where(a => docs.AskedFor(a.Ask)?.Id != a.Id).Select(a => $"{a.Ask} ({a.Id})").ToList();
            Console.WriteLine($"      {own.Count} questions of the pages, {lost.Count} shared by two or too short: {string.Join(" | ", lost.Take(12))}; wrong: {string.Join(" | ", wrong)}");
            return wrong.Count == 0 && lost.Count <= own.Count / 20;
        });

        await Check("guide pick (R3): the form holds the titles offered; anything else is read as no answer", () =>
        {
            GuideTopic T(string title) => new("id-" + title.Length, "zh", title, [], "1. 步骤。", 1) { About = "讲什么" };
            var topics = new List<GuideTopic> { T("读学校门户"), T("检查\"这台\"电脑") };
            var output = GuidePick.Output(topics);
            var yes = GuidePick.Parse("""{"about_app": true, "topic": "读学校门户"}""", topics);
            var no = GuidePick.Parse("""{"about_app": false}""", topics);
            var refused = new[] { null, "", "读学校门户", "{", "[]", """{"topic": "读学校门户"}""", """{"about_app": true}""", """{"about_app": true, "topic": "没有这一篇"}""" }
                .Count(x => GuidePick.Parse(x, topics) is null);
            var prompt = GuidePick.System(topics, chinese: true);
            Console.WriteLine($"      {output.Gbnf.Replace("\n", " / ")}");
            return Task.FromResult(yes is { AboutApp: true, Title: "读学校门户" } && no is { AboutApp: false } && refused == 8 && !output.KeepPrefix
                   && output.Gbnf.Contains("\\\"这台\\\"") && output.JsonSchema.Contains("about_app")
                   && prompt.Contains("- 读学校门户：讲什么") && !prompt.Contains("{{"));
        });

        await Check("guide pick (R3, R5): small talk about the program becomes the guide topic the local model picked; the next ones are named", async () =>
        {
            if (RepoRoot() is null) return true;
            var folder = Own("guide-pick");
            try
            {
                async Task<(ChatReply Reply, GuideModel Model)> Turn(string pick, string sentence, string id = "ollama:pick-test:7b", string kind = "usage",
                    string? frame = null, string? where = null)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.FormFirst = false;   // these answers are scripted for the older way: no model is asked first what the sentence means
                    var model = new GuideModel(pick, frame, id, kind, where: where);
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(sentence), model);
                }

                var sentence = "学校那个登录按钮是灰的，按不动";
                var (picked, asked) = await Turn("""{"about_app": true, "topic": "读学校门户"}""", sentence);
                var (other, _) = await Turn("""{"about_app": false}""", sentence);
                var (broken, _) = await Turn("not a form", sentence);
                var (failed, _) = await Turn("throw", sentence);
                var (hello, quiet) = await Turn("""{"about_app": true, "topic": "读学校门户"}""", "你好");
                var (about, rules) = await Turn("""{"about_app": true, "topic": "读学校门户"}""", "怎么添加日程？");
                var (none, far) = await Turn("""{"about_app": true, "topic": "读学校门户"}""", "what is a deadlock");
                // below 7 billion the model only says whether it is about the app; the topic is the nearest by words
                var (small, _) = await Turn("""{"about_app": true, "topic": "读学校门户"}""", "电脑上没有 WebView2 怎么办", "ollama:pick-test:3b");
                // 12-17: nearly one of the topic's own questions, and the 3B said it is not about the app: the second question decides, for the 7B the first one stands
                var (fewer, _) = await Turn("""{"about_app": false}""", "通知能少一点吗", "ollama:pick-test:3b");
                var (minePlan, _) = await Turn("""{"about_app": false}""", "这周的学习计划排得满不满", "ollama:pick-test:3b", kind: "mine");
                var (bigger, _) = await Turn("""{"about_app": false}""", "通知能少一点吗", "ollama:pick-test:7b");
                var nearly = fewer.Route?.Basis == "guide-pick" && minePlan.Route?.Basis != "guide-pick" && bigger.Route?.Basis != "guide-pick";
                if (!nearly) Console.WriteLine($"      nearly its own: {fewer.Route} / {minePlan.Route} / {bigger.Route}");
                // the second question: looking up their own things is never answered from the guide, whatever the first answer was
                var (own, ownAsked) = await Turn("""{"about_app": true, "topic": "添加任务、设截止、勾完成"}""", "上周勾完成的任务有哪些", kind: "mine"); // 12-24: 「这周还有哪些作业没交」 and 「我的任务都勾完了没」 are answered from the tasks, no model asked
                var (content, _) = await Turn("""{"about_app": true, "topic": "问资料里的内容"}""", "帮我总结一下这份资料", kind: "content");
                var (unread, _) = await Turn("""{"about_app": true, "topic": "添加任务、设截止、勾完成"}""", "上周勾完成的任务有哪些", kind: "");
                // "do" is enough for the guide, but not when the sentence brings the text to work on
                var (work, _) = await Turn("""{"about_app": true, "topic": "用中文问英文资料"}""", "把这段话翻译成英文：今天的课很有意思", kind: "do");
                var (trouble, _) = await Turn("""{"about_app": true, "topic": "到点提醒"}""", "我遇到一个问题：提醒不弹出来", kind: "usage");
                // nor when the model said just before that the result is wanted in the answer (design 57, R1; the 7B on "turn these notes into bullet points")
                const string toAdd = """{"act": "add", "kind": "task", "which": [], "all": false, "date_text": "", "time_text": "", "title_text": "笔记", "place_text": ""}""";
                const string notesTopic = """{"about_app": true, "topic": "看和改 AI 笔记、写给助手的指导"}""";
                var (bullets, _) = await Turn(notesTopic, "把这些笔记整理成要点", kind: "do", frame: toAdd, where: "reply");
                var (where, _) = await Turn(notesTopic, "把这些笔记整理成要点", kind: "usage", frame: toAdd, where: "reply");
                // the words name the same topic: still a question about the app
                var (mark, _) = await Turn("""{"about_app": true, "topic": "页码目录：改名和插小旗"}""", "想在第 12 页做个记号，下次好找", kind: "do", frame: toAdd, where: "reply");
                // R6: the smallest one is not asked, so its small talk carries the line; the bigger ones do not need it
                const string shown = "你把我的专业记错了，在哪纠正";
                var (missed, notAsked) = await Turn("""{"about_app": true, "topic": "看和改 AI 笔记、写给助手的指导"}""", shown, "builtin:pick-test");
                var (sure, _) = await Turn("""{"about_app": false}""", shown);
                var (greeting, _) = await Turn("""{"about_app": false}""", "谢谢", "builtin:pick-test");
                static bool Line(ChatReply reply) => reply.Notes.Any(n => n.StartsWith("要是在问这个程序怎么用"));
                Console.WriteLine($"      picked {picked.Route?.Kind}/{picked.Route?.Basis} {string.Join(",", picked.Route?.Guide.Select(g => g.Id) ?? [])}; notes {string.Join(" ", picked.Notes)}");
                Console.WriteLine($"      not about the app {other.Route?.Kind}; broken {broken.Route?.Kind}; failed {failed.Route?.Kind}; hello {hello.Route?.Kind} ({quiet.Offered.Count}); rules {about.Route?.Basis} ({rules.Offered.Count}); nothing near {none.Route?.Kind} ({far.Offered.Count})");
                Console.WriteLine($"      3B: {string.Join(",", small.Route?.Guide.Select(g => g.Id) ?? [])}; line under the 1.5B's small talk {Line(missed)}: {missed.Notes.FirstOrDefault(n => n.StartsWith("要是"))}; under the 7B's {Line(sure)}; under thanks {Line(greeting)}");
                Console.WriteLine($"      own things {own.Route?.Kind} ({ownAsked.Asked.Count}); course materials {content.Route?.Kind}; second answer not of the form {unread.Route?.Kind}; with its own text {work.Route?.Kind}, a fault after a colon {trouble.Route?.Kind}; work said to be for the answer {bullets.Route?.Kind}, a question about the app {where.Route?.Kind}, both name the topic {mark.Route?.Kind}; the 1.5B is asked {notAsked.Offered.Count + notAsked.Asked.Count} times");
                return picked.Route is { Kind: "how-to", Basis: "guide-pick", ClassifierModel: "ollama:pick-test:7b" } && picked.Route.Guide.Single().Id == "portal"
                       && asked.Asked.Single().EndsWith("学生：" + sentence + "\n答：") && own.Route is { Kind: "chat" } && ownAsked.Asked.Count == 1
                       && content.Route is { Kind: not "how-to" } && unread.Route is { Kind: "chat" } && notAsked.Offered.Count == 0 && notAsked.Asked.Count == 0
                       && nearly && small.Route?.Guide.Single().Id == "portal" && Line(missed) && !Line(sure) && !Line(greeting)
                       && (string.Join(" ", picked.Notes) + picked.Answer).Contains("要是问的不是这个，还有《") && asked.Offered.Single().Contains("读学校门户：")
                       && other.Route is { Kind: "chat" } && broken.Route is { Kind: "chat" } && failed.Route is { Kind: "chat" }
                       && work.Route is { Kind: "chat" } && trouble.Route is { Kind: "how-to" } && bullets.Route is { Kind: "chat" } && where.Route is { Kind: "how-to" } && mark.Route is { Kind: "how-to" }
                       && quiet.Offered.Count == 0 && rules.Offered.Count == 0 && about.Route is { Basis: "howto-guide" } && far.Offered.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("guide pick (1457): asked to put something back the way it was, the model of 7 billion or more picks the topic that is not in the guide and the program says what is true; no page stands in for it", async () =>
        {
            if (RepoRoot() is null) return true;
            var folder = Own("guide-nopage");
            try
            {
                async Task<(ChatReply Reply, GuideModel Model)> Turn(string pick, string sentence, string id = "ollama:pick-test:7b", string kind = "usage")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.FormFirst = false;   // these answers are scripted for the older way: no model is asked first what the sentence means
                    var model = new GuideModel(pick, null, id, kind);
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(sentence), model);
                }

                static string Pick(string title) => "{\"about_app\": true, \"topic\": \"" + title + "\"}";
                var (zh, en) = (GuidePick.NoPage(true), GuidePick.NoPage(false));
                // 12-23, 3B on the unchanged program: "好的，我们可以回到昨天的状态。…我们可以重置你的任务、计划和日程。" with nothing changed
                const string sentence = "我把设置弄乱了，能恢复成昨天那样吗";
                var (undo, asked) = await Turn(Pick(zh.Title), sentence);
                // below 7 billion the topic is not offered (12-24: the 3B picked it for questions that have a page of their own)
                var (_, small) = await Turn(Pick(zh.Title), sentence, "ollama:pick-test:3b");
                var (english, _) = await Turn(Pick(en.Title), "I messed up my settings, can I get them back the way they were yesterday");
                // it opens no page that does not fit either; how to do a thing the guide does explain still opens its page
                // (the page the words put first: one named here falls out of the six offered whenever a page's words change)
                const string back = "把知识库恢复到上周的状态";
                var wrongPage = CogniCustosRuntime.Create(Path.Combine(folder, "nearest")).Manual.NearestTopics(back, 1)[0].Topic.Title;
                var (unfit, unfitModel) = await Turn(Pick(wrongPage), back, "ollama:pick-test:3b");
                var (page, _) = await Turn(Pick("换到另一台电脑"), "换电脑以后怎么找回原来的资料", "ollama:pick-test:3b");
                // a text to write is not taken for a question about the program, and the model is not asked
                var (written, writer) = await Turn(Pick("看和改 AI 笔记、写给助手的指导"), "帮我写一段话，说明我为什么要恢复出厂设置", "ollama:pick-test:3b");
                // a question the second answer calls course knowledge stays a question (a real page picked is covered by R3 and R5)
                var (course, _) = await Turn(Pick(zh.Title), "怎么恢复二叉搜索树的平衡", kind: "other");
                static bool Said(ChatReply r, string start) => r.ByProgram && r.Answer.StartsWith(start, StringComparison.Ordinal)
                    && r.Route is { Kind: "how-to", Basis: "guide-pick", Did: "guide-none" } && r.Route.Guide.Count == 0 && r.Notes.Count == 0;
                Console.WriteLine($"      7B {undo.Route?.Kind}/{undo.Route?.Basis}/{undo.Route?.Did} by program {undo.ByProgram}: {undo.Answer[..Math.Min(30, undo.Answer.Length)]}; 3B offered it: {small.Offered.Any(o => o.Contains(zh.Title, StringComparison.Ordinal))}; English: {english.Answer[..Math.Min(40, english.Answer.Length)]}");
                Console.WriteLine($"      offered {asked.Offered.Count}: {asked.Offered.LastOrDefault()}; course knowledge {course.Route?.Kind}; unfit {unfit.Route?.Kind}/{unfit.Route?.Did}, offered {string.Join(" / ", unfitModel.Offered)}; page {page.Route?.Kind}/{page.Route?.Did}; to write {written.Route?.Kind}/{written.Route?.Basis}/{written.Route?.Did}, offered {writer.Offered.Count}");
                return Said(undo, "这一步我做不了，什么都没有动。") && small.Offered.Count == 1 && !small.Offered[0].Contains(zh.Title, StringComparison.Ordinal) && Said(english, "I can't do this, and nothing was changed.")
                       && asked.Offered.Single().Contains(zh.Title, StringComparison.Ordinal) && course.Route is { Kind: "chat" }
                       && Said(unfit, "这一步我做不了，什么都没有动。") && written.Route is { Kind: "chat" } && writer.Offered.Count == 0 && page.Route is { Kind: "how-to" } && !page.Answer.StartsWith("这一步我做不了", StringComparison.Ordinal);
            }
            finally { Drop(folder); }
        });

        await Check("guide pick (R6): the smallest model only says whether a sentence is about the app and not about the materials; the words pick the topic, or name the nearest", async () =>
        {
            if (RepoRoot() is null) return true;
            var folder = Own("guide-small");
            try
            {
                async Task<(ChatReply Reply, GuideModel Model)> Turn(string sentence, string about, string kind = "usage", string id = "builtin:pick-test")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("throw", null, id, kind, about: about);
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(sentence), model);
                }

                static bool Line(ChatReply reply) => reply.Notes.Any(n => n.StartsWith("要是在问这个程序怎么用"));
                // fair: between GuidePick.WorthAsking and NearEnough by words (5.0 on 12-17); "右下角老弹出来，太烦了，怎么弄没" became near
                // (11.0) once design 45's topic on Windows notifications was in the guide
                const string near = "你把我的专业记错了，在哪纠正", fair = "每次打开都要等好久，怎么快一点";
                var (taken, one) = await Turn(near, "app");
                var (material, two) = await Turn(near, "app", "content");   // "帮我看看资料里参与者那一部分" also says "app" on the 1.5B
                var (other, three) = await Turn(near, "other");
                var (named, four) = await Turn(fair, "app");
                var (left, five) = await Turn(fair, "other");
                var (far, six) = await Turn("what is a deadlock", "app");
                var (tag, _) = await Turn(near, "app", id: "ollama:pick-test:1.5b");
                // the rules found a topic: no model is asked, and the nearest by words stands under it
                var (ruled, seven) = await Turn("电脑上没有 WebView2 怎么办", "app");
                var all = ruled.Answer + string.Join(" ", ruled.Notes);
                Console.WriteLine($"      near {taken.Route?.Kind}/{taken.Route?.Basis} {string.Join(",", taken.Route?.Guide.Select(g => g.Id) ?? [])} ({one.AboutAsked}+{one.Asked.Count}); materials {material.Route?.Kind} {Line(material)} ({two.Asked.Count}); not about it {other.Route?.Kind} {Line(other)} ({three.Asked.Count})");
                Console.WriteLine($"      fairly near {named.Route?.Kind} {Line(named)} ({four.AboutAsked}+{four.Asked.Count}), not about it {left.Route?.Kind} {Line(left)}; nothing near asked {six.AboutAsked}; by the rules {string.Join(",", ruled.Route?.Guide.Select(g => g.Id) ?? [])} asked {seven.AboutAsked}, names the portal {all.Contains("《读学校门户》")}");
                return taken.Route is { Kind: "how-to", Basis: "guide-pick" } && taken.Route.Guide.Single().Id == "ai-notes" && taken.Answer.StartsWith("使用说明《") && one.Systems.Count == 0
                       && (one.AboutAsked, one.Asked.Count) == (1, 1) && material.Route is { Kind: "chat" } && Line(material) && two.Asked.Count == 1
                       && other.Route is { Kind: "chat" } && Line(other) && three.Asked.Count == 0 && named.Route is { Kind: "chat" } && Line(named) && (four.AboutAsked, four.Asked.Count) == (1, 0)
                       && left.Route is { Kind: "chat" } && !Line(left) && six.AboutAsked == 0 && tag.Route is { Kind: "how-to" }
                       && seven.AboutAsked == 0 && ruled.Route is { Kind: "how-to" } && all.Contains("《读学校门户》") && new[] { one, two, three, four, five, six, seven }.All(m => m.Offered.Count == 0);
            }
            finally { Drop(folder); }
        });

        // R5 (12-17, the coordinator's rulings on line C's window run): when the rules and the words put the same topic first, the others are
        // named under it only with half the first one's score by words, and not when the text above already points to them. Before, none was
        // named here ("提醒怎么关掉" on the built-in 1.5B); named regardless, the next two were mostly unrelated ("提醒怎么关掉": the check before
        // the cloud, the notices from mail); and 《添加、修改、删除日程》 ends with 「见《在对话里加日程》」, which the line said again. The same in
        // English, where the guide writes see "…": "how do I read mail" has no line ("Important senders" is pointed to), and under "how do I add
        // an event" the line keeps only the topic the text does not point to. Fable 12-17 (待定 1110 起第 18 条): the line goes after the answer's own
        // text with a model's answer too, and the note that named the given topics above a model's answer is gone; the chips under the answer
        // name them, so a topic is named once by the text or, failing that, by the chips
        await Check("guide pick (R5): the rules and the words agree on the topic; only topics with half its score by words, and not named above or in the chips, are named after the answer's own text, in Chinese and English, with any model or none", async () =>
        {
            if (RepoRoot() is null) return true;
            var folder = Own("guide-agree");
            try
            {
                async Task<ChatReply> Ask(string? id, string sentence)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    if (id is not null) runtime.AddModel(new GuideModel("throw", null, id, about: "app"));
                    return await runtime.ChatReplyAsync(sentence);
                }

                const string Head = "要是问的不是这个，还有《", HeadEn = "If that is not what you meant, see \"";
                static string Near(ChatReply r)
                {
                    var all = r.Answer + "\n" + string.Join("\n", r.Notes);
                    var at = all.IndexOf(Head, StringComparison.Ordinal);
                    if (at < 0) at = all.IndexOf(HeadEn, StringComparison.Ordinal);
                    return at < 0 ? string.Empty : all[at..].Split('\n')[0];
                }

                static int Count(string text, string part) => (text.Length - text.Replace(part, "").Length) / part.Length;
                static bool Topic(ChatReply r, string id) => r.Route is { Kind: "how-to" } && r.Route.Guide.FirstOrDefault()?.Id == id;
                // named once: by the text (answer and notes), or else by the chips under the answer (Route.Guide)
                static bool Once(ChatReply r, string title, string marked)
                {
                    var said = Count(r.Answer + "\n" + string.Join("\n", r.Notes), marked);
                    return said == 1 || said == 0 && r.Route?.Guide.Any(g => g.Title == title) == true;
                }

                // R5's line, when there is one, is in the answer after its own text, followed at most by design 42's line on the screen's language
                // (R9, an English question on a Chinese screen); no note names the guide
                static bool Placed(ChatReply r)
                {
                    var near = Near(r);
                    var at = near.Length == 0 ? -1 : r.Answer.LastIndexOf("\n\n" + near, StringComparison.Ordinal);
                    var after = at < 0 ? string.Empty : r.Answer[(at + 2 + near.Length)..].Trim();
                    return (near.Length == 0 || at > 0 && (after.Length == 0 || after.Contains("(中 / EN / BM)") || after.Contains("（中 / EN / BM）")))
                           && !r.Notes.Any(n => n.Contains("出自使用说明") || n.Contains("From the guide") || n.Contains(Head) || n.Contains(HeadEn));
                }
                var ok = true;
                foreach (var id in new[] { "ollama:pick-test:7b", "ollama:pick-test:3b", "builtin:pick-test", null })
                {
                    var off = await Ask(id, "提醒怎么设置");   // "提醒怎么关掉" has the program's own answer since 12-24
                    var add = await Ask(id, "怎么添加日程？");
                    var part = await Ask(id, "怎么问资料里的一段");
                    var mail = await Ask(id, "how do I read mail");
                    var evt = await Ask(id, "how do I add an event");
                    if (off.Route?.Guide.FirstOrDefault() is null) Console.WriteLine($"      no topic for 提醒怎么设置: {off.Route?.Kind}/{off.Route?.Basis} {off.Answer.Replace("\n", " / ")}");
                    Console.WriteLine($"      {id ?? "no model"}: {off.Route?.Did} {off.Route?.Guide.FirstOrDefault()?.Id} [{Near(off)}]; {add.Route?.Did} {add.Route?.Guide.FirstOrDefault()?.Id} [{Near(add)}]; {part.Route?.Did} {part.Route?.Guide.FirstOrDefault()?.Id} [{Near(part)}]");
                    Console.WriteLine($"        {mail.Route?.Did} {mail.Route?.Guide.FirstOrDefault()?.Id} [{Near(mail)}]; {evt.Route?.Did} {evt.Route?.Guide.FirstOrDefault()?.Id} [{Near(evt)}]");
                    Console.WriteLine($"        placed {string.Concat(new[] { off, add, part, mail, evt }.Select(r => Placed(r) ? "y" : "n"))}; once: add {Once(add, "在对话里加日程", "《在对话里加日程》")}, chatting {Once(evt, "Add to the calendar by chatting", "\"Add to the calendar by chatting\"")}, part {Once(part, "问资料里的内容", "《问资料里的内容》")}, mail {Once(mail, "Important senders", "\"Important senders\"")}; chips add [{string.Join("|", add.Route?.Guide.Select(g => g.Title) ?? [])}]; notes {string.Join(" / ", new[] { off, add, part, mail, evt }.SelectMany(r => r.Notes))}");
                    // a close topic is named once: by the topic's own text, by the chips naming what the model was given, else by the line;
                    // the program's answer to "怎么问资料里的一段" points nowhere else, so the line names 《问资料里的内容》
                    static string All(ChatReply r) => r.Answer + "\n" + string.Join("\n", r.Notes);
                    ok &= new[] { off, add, part, mail, evt }.All(Placed)
                          && (Topic(off, "reminders") || Topic(off, "reminder-settings"))
                          // post-course (12-19 merge): the reminder settings topic, where Windows notifications are turned off, is the one a model may
                          // pick for 提醒怎么关掉, or R5 lists it under the reminders topic
                          && (Near(off).Length == 0 || Near(off).Contains("《提醒设置：", StringComparison.Ordinal))
                          && Topic(add, "add-schedule") && (Near(add).Length == 0 || Near(add).Contains("《添加任务、设截止、勾完成》", StringComparison.Ordinal))
                          && Once(add, "在对话里加日程", "《在对话里加日程》")
                          && Topic(part, "reader") && Once(part, "问资料里的内容", "《问资料里的内容》")
                          && (part.Route?.Did == "guide" || Near(part).StartsWith(Head + "问资料里的内容》，", StringComparison.Ordinal))
                          // design 44: with a page for the mail accounts beside it, the chips may name that one, and the line the two others: what to leave out (design 48, 4-6) and the important senders
                          && Topic(mail, "mail") && (Near(mail).Length == 0 || Near(mail) == HeadEn + "Senders and ads to leave out\" and \"Important senders\" under Help at the bottom left.") && Once(mail, "Important senders", "\"Important senders\"")
                          // design 42's see-also line (R3) no longer says "Add to the calendar by chatting" again after the topic's own
                          // see "…" on the 1.5B (Fable 12-17, 待定 1110 起第 19 条)
                          && Topic(evt, "add-schedule") && Count(All(evt), "\"Add entries from a picture or a pasted notice\"") == 1
                          && Once(evt, "Add to the calendar by chatting", "\"Add to the calendar by chatting\"")
                          && Near(evt) == HeadEn + "Add entries from a picture or a pasted notice\" under Help at the bottom left.";
                }

                // a model's answer points to a topic by its name alone: said without the marks, it is not named again under the answer
                async Task<ChatReply> Written(string says)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("throw", null, "ollama:pick-test:7b", about: "app") { Says = says });
                    return await runtime.ChatReplyAsync("怎么换到另一台电脑");
                }

                var plain = await Written("好的。");
                var named = await Written("先看数据放在哪、更新和换电脑那一篇，再照着做。");
                Console.WriteLine($"      7B, the topic not in its answer: [{Near(plain)}]; named in it without the marks: [{Near(named)}]");
                return ok && plain.Route?.Did == "guide" && Near(plain).StartsWith(Head + "数据放在哪、更新和换电脑》，", StringComparison.Ordinal)
                       && plain.Answer.StartsWith("好的。\n\n" + Head, StringComparison.Ordinal) && Placed(plain) && plain.Notes.Count == 0
                       && named.Route?.Did == "guide" && Near(named).Length == 0 && named.Notes.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("guide answers (design 56, R9, R10): a yes-or-no question gets the topic as written, under 能 or 要看情况 when the model on this computer chose that; the prompt's own headings come off; a failed pick leaves the words to decide", async () =>
        {
            if (RepoRoot() is null) return true;
            var folder = Own("guide-yesno");
            try
            {
                async Task<(ChatReply Reply, GuideModel Model)> Turn(string pick, string sentence, string id, string says, string can = "no")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.FormFirst = false;   // these answers are scripted for the older way: no model is asked first what the sentence means
                    var model = new GuideModel(pick, null, id, can: can) { Says = says };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(sentence), model);
                }

                var voice = "{\"about_app\": true, \"topic\": \"" + CogniCustosRuntime.Create(Path.Combine(folder, "titles")).Manual.Topic("voice", "zh")!.Title + "\"}";
                const string can = "麦克风能不能一直开着听半小时", how = "麦克风认出来的字有错，去哪里改";
                var (written, small) = await Turn(voice, can, "ollama:pick-test:3b", "能，可以一直说。");
                var (worded, large) = await Turn(voice, can, "ollama:pick-test:7b", "不能，最多听 1 分钟。");
                var (yes, _) = await Turn(voice, can, "ollama:pick-test:3b", "不能。", "yes");
                var (unsaid, _) = await Turn(voice, can, "ollama:pick-test:7b", "不能。", "unsaid");
                var (odd, _) = await Turn(voice, can, "ollama:pick-test:7b", "不能。", "maybe");
                // two questions at once: one word cannot say which of them it answers
                var (two, _) = await Turn(voice, can + "？手机上也能用吗？", "ollama:pick-test:3b", "不能。", "yes");
                var (steps, third) = await Turn(voice, how, "ollama:pick-test:7b", "使用说明\n1. 点输入框旁的麦克风。");
                // the 3B added steps the guide has not (12-17), so it gets the topic as written, like the built-in model
                var (asWritten, threeB) = await Turn(voice, how, "ollama:pick-test:3b", "1. 在通知设置里调整。");
                var (words, _) = await Turn("throw", "资料精读的讲解好长", "ollama:pick-test:7b", "1. 点「讲解」。");
                // a computer too slow for it is asked twice, not at every sentence
                var slow = CogniCustosRuntime.Create(Path.Combine(folder, "slow"));
                slow.FormFirst = false;
                var late = new GuideModel(voice) { Takes = TimeSpan.FromSeconds(5) };
                slow.AddModel(late);
                slow.GuidePickLimit = slow.GuidePickFirstLimit = TimeSpan.FromMilliseconds(50);
                var notes = new List<string>();
                for (var i = 0; i < 4; i++) notes.Add(string.Join(" ", (await slow.ChatReplyAsync("你把我的专业记错了，在哪纠正")).Notes));
                // the first one after a pause may have to wait for the model to load; the next ones are cut short as usual
                var cold = CogniCustosRuntime.Create(Path.Combine(folder, "cold"));
                cold.FormFirst = false;
                cold.AddModel(new GuideModel("""{"about_app": true, "topic": "读学校门户"}""") { Takes = TimeSpan.FromMilliseconds(400) });
                cold.GuidePickLimit = TimeSpan.FromMilliseconds(50);
                var waited = await cold.ChatReplyAsync("电脑上没有 WebView2 怎么办");
                var cut = await cold.ChatReplyAsync("电脑上没有 WebView2 怎么办");
                var forms = new (string Sentence, bool YesNo)[]
                {
                    ("能不能提前叫我", true), ("你会不会存我的密码", true), ("手机上能收到提醒吗？", true), ("can it read my mail", true), ("boleh tak guna telefon", true),
                    ("How do I set a reminder? Will it ring on my phone?", true),
                    ("怎么加日程", false), ("在哪里改提醒", false), ("how do I add an event", false), ("where does this keep my files", false), ("不能用了怎么办", false),
                };
                var misread = forms.Where(f => CogniCustosRuntime.AsksYesOrNo(f.Sentence) != f.YesNo).Select(f => f.Sentence).ToList();
                var lines = new (string Sentence, string? Said, string Want)[]
                {
                    ("能不能提前叫我", "yes", "能。"), ("你会不会存我的密码", "no", ""), ("可不可以换声音", "yes", "可以。"), ("有没有不用鼠标的办法", "yes", "有。"),
                    ("我用中文问行不行", "yes", "行。"), ("手机上能收到提醒吗？", "yes", "能。"), ("发出去之前你会帮我查一遍吗", "yes", "会。"), ("提前多久是固定的吗", "yes", "是。"),
                    ("麦克风开着费电吗", "yes", "可以。"), ("我说的话会不会传到网上去", "depends", "要看情况。"), ("能不能提前叫我", "unsaid", ""), ("能不能提前叫我", null, ""),
                };
                var misworded = lines.Where(l => GuidePick.FirstLine(l.Sentence, l.Said, true) != l.Want).Select(l => $"{l.Sentence} -> {GuidePick.FirstLine(l.Sentence, l.Said, true)}").ToList();
                var english = string.Concat(new[] { "yes", "no", "depends", "unsaid" }.Select(a => GuidePick.FirstLine("can it talk", a, false)));
                var labels = new (string Raw, string Want)[]
                {
                    ("The guide\n1. Open Settings.", "1. Open Settings."), ("学生的问题：能不能说话\n回答：能。", "能。"), ("**使用说明**\n\n1. 点「设置」。", "1. 点「设置」。"),
                    ("1. 打开使用说明\n2. 点「设置」。", "1. 打开使用说明\n2. 点「设置」。"), ("The guide", "The guide"), ("Answer: yes.", "yes."),
                };
                var left = labels.Where(l => CogniCustosRuntime.DropLabels(l.Raw) != l.Want).Select(l => CogniCustosRuntime.DropLabels(l.Raw)).ToList();
                Console.WriteLine($"      3B: {written.Answer.Split('\n')[0]} ({small.Systems.Count} answers asked of it); 7B: {worded.Answer.Split('\n')[0]}; how: {steps.Answer.Split('\n')[0]}; failed pick: {words.Route?.Kind}/{words.Route?.Basis}");
                Console.WriteLine($"      loading: {waited.Route?.Basis} {string.Join(",", waited.Route?.Guide.Select(g => g.Id) ?? [])}; the next one, too slow: {cut.Route?.Basis}");
                Console.WriteLine($"      7B, not said: {unsaid.Answer.Split('\n')[0]}; misworded: {string.Join(" | ", misworded)}; {english}");
                Console.WriteLine($"      forms misread: {string.Join(" | ", misread)}; labels left: {string.Join(" | ", left)}; four sentences on a slow computer, asked {late.Offered.Count} times: {notes[^1]}");
                return written.Answer.StartsWith("使用说明《") && written.Answer.Contains("最多听 1 分钟") && written.Answer.Contains("要是问的不是这个，还有《") && small.Systems.Count == 0
                       && worded.Answer == written.Answer && large.Systems.Count == 0 && yes.Answer == "能。\n\n" + written.Answer
                       && unsaid.Answer.EndsWith(written.Answer, StringComparison.Ordinal) && unsaid.Answer.StartsWith("使用说明里没直接写这一点", StringComparison.Ordinal) && odd.Answer == written.Answer && two.Answer.StartsWith("使用说明《") && misworded.Count == 0 && english == "Yes.It depends."
                       && steps.Answer.StartsWith("1. 点输入框旁") && third.Systems.Count == 1 && asWritten.Answer.StartsWith("使用说明《") && threeB.Systems.Count == 0
                       && waited.Route is { Basis: "guide-pick" } && waited.Route.Guide.Single().Id == "portal" && cut.Route is { Kind: "how-to" } && cut.Route.Basis != "guide-pick"
                       && words.Route is { Kind: "how-to" } && misread.Count == 0 && left.Count == 0
                       && late.Offered.Count == 2 && !notes[0].Contains("要是在问这个程序怎么用") && notes[^1].Contains("要是在问这个程序怎么用");
            }
            finally { Drop(folder); }
        });

        await Check("frame (design 56, R7, R8): with nothing open, a question or an add with no name and no day is a question; a request, a change and a cancellation go on; a new conversation drops the open question", async () =>
        {
            var folder = Own("guide-supply");
            try
            {
                static string Frame(string act, string title = "", string kind = "event", string date = "") =>
                    $$"""{"act": "{{act}}", "kind": "{{kind}}", "which": [], "all": false, "date_text": "{{date}}", "time_text": "", "title_text": "{{title}}", "place_text": ""}""";
                // the acts and titles the real models gave for these sentences (12-17)
                // where: what the model says of design 57's question; null: it cannot be asked, and the form of the sentence decides
                var cases = new (string Sentence, string Frame, bool Request, string? Where)[]
                {
                    ("讲多久", Frame("supply"), false, null), ("哪一个", Frame("pick"), false, null),
                    ("懒得打字，能不能直接说", Frame("supply", "懒得打字，能不能直接说"), false, null),
                    ("讲解能不能弄成 Word 交给同学", Frame("add", "讲解", "task"), false, null),
                    ("窗口拉窄了以后东西都挤在一起", Frame("add"), false, null),
                    ("where does this keep my stuff on disk", Frame("add"), false, null),
                    ("can it nudge me before class starts", Frame("supply", "can it nudge me before class starts"), false, null),
                    ("能不能提前一个小时提醒我上课", Frame("supply", "上课"), false, null), ("提醒我交作业", Frame("add", "交作业"), true, null),
                    ("老是忘记上课，能不能提前叫我一声", Frame("ask"), false, null), ("can I talk instead of typing", Frame("ask"), false, null),
                    ("帮我记一件事", Frame("supply"), true, null), ("我想加一个组会", Frame("add", "组会"), true, null), ("小组会", Frame("add", "小组会"), true, null),
                    ("我有个讲座要去", Frame("add", "讲座"), true, null), ("I have a dentist appointment", Frame("add", "dentist appointment"), true, null),
                    ("turn these notes into bullet points", Frame("supply", "turn these notes into bullet points", "task"), false, "reply"),
                    ("note something down for me", Frame("supply"), true, "plan"), ("想记点东西", Frame("add"), true, "plan"), ("窗口拉窄了东西都挤在一起", Frame("add"), false, "reply"),
                    ("今天图书馆几点关门", Frame("supply", "图书馆", date: "今天"), false, null),
                };
                var wrong = new List<string>();
                foreach (var (sentence, frame, request, where) in cases)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", frame, where: where));
                    var reply = await runtime.ChatReplyAsync(sentence);
                    if ((reply.Route?.Kind == "planner") != request) wrong.Add($"{sentence} -> {reply.Route?.Kind}/{reply.Route?.Basis}: {reply.Answer.Split('\n')[0]}");
                    if (!request) continue;
                    var open = runtime.CurrentFrame is not null;
                    runtime.ResetConversation();
                    if (!open || runtime.CurrentFrame is not null) wrong.Add($"{sentence}: open {open}, after a new conversation {runtime.CurrentFrame is not null}");
                }

                // the smallest model is not asked where it goes: 帮我 and an add it read are enough, and changes and cancellations go on.
                // With a day in the sentence, only a question with no name in it has nothing to add: a question word may stand inside a plan
                const string tiny = "ollama:pick-test:1.5b", big = "ollama:pick-test:7b";
                var more = new (string Sentence, string Frame, bool Program, string? Where, string Id)[]
                {
                    ("帮我把作业记上", Frame("add", "作业", "task"), true, null, tiny), ("帮我把作业记上", Frame("add", "作业", "task"), true, "plan", big),
                    ("组会改时间了", Frame("change"), true, null, tiny), ("讲座不去了", Frame("cancel"), true, null, tiny), ("my class got moved", Frame("change"), true, null, tiny),
                    ("窗口拉窄了东西都挤在一起", Frame("add"), false, null, tiny),
                    ("周四讲座讲怎么写简历", Frame("add", "讲座讲怎么写简历", date: "周四"), true, null, big), ("周五和几个同学讨论项目", Frame("add", "和几个同学讨论项目", date: "周五"), true, null, big),
                    ("if I just tell you I have a quiz on Monday, does it get saved", Frame("supply", date: "Monday"), false, null, big), ("明天有什么", Frame("supply", date: "明天"), true, null, tiny),   // 22a Q1
                    ("后天上午我有空吗", Frame("supply", "我有空吗", date: "后天上午"), true, null, tiny),   // 22a Q1: read in the calendar
                };
                foreach (var (sentence, frame, program, where, id) in more)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", frame, id, where: where));
                    var reply = await runtime.ChatReplyAsync(sentence);
                    if ((reply.Route?.Kind == "planner") != program) wrong.Add($"{sentence} ({id[^4..]}) -> {reply.Route?.Kind}/{reply.Route?.Basis}: {reply.Answer.Split('\n')[0]}");
                }

                Console.WriteLine($"      {cases.Length + more.Length} sentences, wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });
    }
}
