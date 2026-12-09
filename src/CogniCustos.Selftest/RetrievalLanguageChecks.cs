using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 23 (7.1): the search across Chinese and English, the program's "not found", and the answer's language.</summary>
internal static partial class Program
{
    /// <summary>A model on this computer: search-word prompts get <paramref name="keywords"/>; chat calls get the next of <paramref name="chat"/>.</summary>
    private sealed class A1Model(string? keywords, params string[] chat) : IModelProvider
    {
        private int _next;
        public TimeSpan? KeywordDelay { get; init; }
        public int KeywordCalls { get; private set; }
        public List<string> ChatUsers { get; } = [];
        public List<string> Others { get; } = [];
        public string Id => "builtin:a1";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            if (system.StartsWith("You turn a student", StringComparison.Ordinal) || system.StartsWith("你把学生的问题", StringComparison.Ordinal))
            {
                KeywordCalls++;
                if (KeywordDelay is { } wait) await Task.Delay(wait, ct);
                return keywords ?? throw new InvalidOperationException("down");
            }

            if (!system.Contains("{\"action\"", StringComparison.Ordinal))
            {
                Others.Add(user);
                return chat.Length > 0 ? chat[^1] : "";
            }

            ChatUsers.Add(user);
            return chat[Math.Min(_next++, chat.Length - 1)];
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>A reasoning model on another computer: never asked for search words.</summary>
    private sealed class FarModel : IModelProvider, INetworkModel
    {
        public int Calls { get; private set; }
        public string Id => "ollama:far";
        public string BaseUrl => "http://10.0.0.9:11434";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult("""{"action":"answer","text":"不知道。"}""");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private static string Says(string text) => "{\"action\":\"answer\",\"text\":\"" + text + "\"}";

    private static readonly string[] LibraryE =
    [
        "Course Plan ABC221 Systems Analysis. Lecturer: Dr Example. Venue: Hall B2. Week 1: Introduction to systems analysis. Week 2: Requirements elicitation. Week 3: Use case modelling.",
        "Assessment. Assignment 1 (20%) is due in week 6. Test 1 (15%) is in week 9. Group presentation (15%) is in week 13. Final exam: 50%.",
    ];

    private static readonly string[] LibraryC =
    [
        "XYZ110 数据库原理 课程安排。讲师：讲师甲。地点：三号楼二层。第 1 周：绪论。第 2 周：关系模型。第 3 周：范式。",
        "考核方式。作业一占 10%，第 5 周交。期中小测在第 8 周，占 20%。小组汇报在第 12 周，占 10%。期末考试占 60%。",
    ];

    private static async Task RetrievalLanguageChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        CogniCustosRuntime Make(string folder, IModelProvider? model, bool english = true, bool chinese = false)
        {
            var rt = CogniCustosRuntime.Create(folder);
            rt.ClassifyByModel = false;
            if (model is not null) rt.AddModel(model);
            if (english) rt.Knowledge.Import(new MaterialImport("ABC221_course_plan.pdf", "material", Path.Combine(folder, "ABC221_course_plan.pdf"), LibraryE));
            if (chinese) rt.Knowledge.Import(new MaterialImport("XYZ110_课程安排.pdf", "material", Path.Combine(folder, "XYZ110_课程安排.pdf"), LibraryC));
            return rt;
        }

        await Check("a1 retrieval: numbers alone do not match an English page (R2)", async () =>
        {
            var own = Own("a1r2");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.Knowledge.Import(new MaterialImport("plan.pdf", "material", null, ["Week 3: lab report worth 15 marks. Week 15: revision."]));
                return (await rt.Knowledge.SearchAsync("2026 年 3 月 15 日有什么安排")).Count == 0;
            }
            finally { Drop(own); }
        });

        await Check("a1 glossary: 不及格 is fail only; 作业…什么时候交 gives assignment and due; mid-term quiz gives 期中 and 测验", async () =>
        {
            var fail = StudyGlossary.Match("不及格怎么办", true, false);
            var homework = StudyGlossary.Match("ABC221 的作业什么时候交", true, false);
            var english = StudyGlossary.Match("mid-term quiz", false, true);
            var ok = fail.Groups.Count == 1 && fail.Groups[0].Sayings.Contains("fail") && !fail.Groups[0].Sayings.Contains("pass")
                     && homework.Groups.Any(g => g.Topic && g.Sayings.Contains("assignment"))
                     && homework.Groups.Any(g => !g.Topic && g.Sayings.Contains("due"))
                     && english.Groups.Any(g => g.Sayings.Contains("期中")) && english.Groups.Any(g => g.Sayings.Contains("测验"));
            await Task.CompletedTask;
            return ok;
        });

        await Check("a1 codes: ABC123讲座 and ABC221的 are course codes", async () =>
        {
            await Task.CompletedTask;
            return CourseCodes.First("ABC123讲座") == "ABC123" && CourseCodes.First("ABC221的作业") == "ABC221"
                   && CourseCodes.First("CAT 304 lab") == "CAT304" && CourseCodes.First("没有代码") is null;
        });

        await Check("a1 retrieval: the glossary finds page 2 in English for a Chinese question, and in Chinese for an English one", async () =>
        {
            var own = Own("a1gl");
            try
            {
                var model = new A1Model("", Says("第 6 周交。"));
                var rt = Make(own, model, english: true, chinese: false);
                var homework = await rt.ChatReplyAsync("ABC221 的作业什么时候交？");
                var kb = rt.KnowledgeStore!;
                var dorm = await kb.SearchWidenedAsync("ABC221 的宿舍申请什么时候截止", StudyGlossary.Match("ABC221 的宿舍申请什么时候截止", true, false), []);

                var own2 = Own("a1gl2");
                try
                {
                    var model2 = new A1Model("", Says("In week 8."));
                    var rt2 = Make(own2, model2, english: false, chinese: true);
                    var quiz = await rt2.ChatReplyAsync("When is the midterm quiz of XYZ110?");
                    var same = await rt2.ChatReplyAsync("宿舍申请什么时候截止？");
                    var ok = homework.Sources.Select(s => s.Page).SequenceEqual(new int?[] { 2 }) && homework.Retrieval!.Contains("stage=glossary")
                             && dorm.Count == 0
                             && quiz.Sources.Select(s => s.Page).SequenceEqual(new int?[] { 2 }) && quiz.Retrieval!.Contains("stage=glossary")
                             && same.Retrieval!.Contains("stage=none") && model2.KeywordCalls == 0;
                    if (!ok) Console.WriteLine($"      {homework.Retrieval} {string.Join(",", homework.Sources.Select(s => s.Page))} dorm={dorm.Count} {quiz.Retrieval} {same.Retrieval} kw={model2.KeywordCalls}");
                    return ok;
                }
                finally { Drop(own2); }
            }
            finally { Drop(own); }
        });

        await Check("a1 retrieval: the model's English words find page 1; Chinese words, nothing; not asked when not needed", async () =>
        {
            var folders = new List<string>();
            string Next() { var f = Own("a1kw"); folders.Add(f); return f; }
            try
            {
                var good = new A1Model("requirements elicitation", Says("讲需求获取。"));
                var found = await Make(Next(), good).ChatReplyAsync("需求获取讲了什么？");
                var chineseWords = new A1Model("需求获取，需求分析", Says("不知道。"));
                var none = await Make(Next(), chineseWords).ChatReplyAsync("需求获取讲了什么？");
                var first = new A1Model("requirements elicitation", Says("第 9 周。"));
                var firstPass = await Make(Next(), first).ChatReplyAsync("ABC221 的 Test 1 在第几周？");
                var far = new FarModel();
                await Make(Next(), far).ChatReplyAsync("需求获取讲了什么？");
                var off = new A1Model("requirements elicitation", Says("不知道。"));
                var offRt = Make(Next(), off);
                SettingsStore.Save(offRt.SettingsPath, SettingsStore.Load(offRt.SettingsPath) with { KbModelKeywords = false });
                await offRt.ChatReplyAsync("需求获取讲了什么？");
                var ok = found.Sources.Select(s => s.Page).SequenceEqual(new int?[] { 1 }) && found.Retrieval!.Contains("stage=model")
                         && none.Sources.Count == 0 && chineseWords.KeywordCalls == 1
                         && first.KeywordCalls == 0 && firstPass.Retrieval!.Contains("stage=first")
                         && far.Calls == 1 && off.KeywordCalls == 0;
                if (!ok) Console.WriteLine($"      {found.Retrieval} none={none.Sources.Count} first={first.KeywordCalls} {firstPass.Retrieval} far={far.Calls} off={off.KeywordCalls}");
                return ok;
            }
            finally { folders.ForEach(Drop); }
        });

        await Check("a1 retrieval: a model that takes 10 seconds for search words is left after about 6, with nothing found", async () =>
        {
            var own = Own("a1slow");
            try
            {
                var slow = new A1Model("requirements elicitation", Says("不知道。")) { KeywordDelay = TimeSpan.FromSeconds(10) };
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var reply = await Make(own, slow).ChatReplyAsync("需求获取讲了什么？");
                var seconds = clock.Elapsed.TotalSeconds;
                var ok = reply.Sources.Count == 0 && seconds is > 5 and < 9 && reply.Answer.Length > 0;
                if (!ok) Console.WriteLine($"      seconds={seconds:0.0} sources={reply.Sources.Count}");
                return ok;
            }
            finally { Drop(own); }
        });

        await Check("a1 language: Of, the last line (also after a tool), and Wrong", async () =>
        {
            var cases = AnswerLanguage.Of("ABC221 的 Test 1 在第几周") == "zh" && AnswerLanguage.Of("What does 封装 mean?") == "en"
                        && AnswerLanguage.Of("explain 多态") == "zh" && AnswerLanguage.Of("好") == PromptLanguage.Code
                        && AnswerLanguage.Of("How do I import a PDF?\n请看下面") == "en" && AnswerLanguage.Of("数据库") == "zh"
                        && AnswerLanguage.Named("帮我翻成英文");
            var wrong = !AnswerLanguage.Wrong("ABC221 的 Test 1 在 Week 9。", "zh", "ABC221 的 Test 1 在第几周 Test 1 (15%) is in Week 9")
                        && AnswerLanguage.Wrong("The test is in week nine of the semester, worth fifteen percent.", "zh", "Test 1 在第几周")
                        && !AnswerLanguage.Wrong("OK, done.", "zh", "");
            // the 12-10 ruling on R17: a copied English sentence for a Chinese question is wrong; a bare link, or a Chinese
            // answer quoting the English, is not; and the same the other way round
            const string page2 = "Assessment. Assignment 1 (20%) is due in week 6. Test 1 (15%) is in week 9.";
            var copied = AnswerLanguage.Wrong("Assignment 1 (20%) is due in week 6.", "zh", "ABC221 的作业什么时候交？\n" + page2)
                         && !AnswerLanguage.Wrong("https://meet.example.com/abc-defg-hij", "zh", "上课链接是什么？")
                         && !AnswerLanguage.Wrong("资料里写的是 \"Assignment 1 (20%) is due in week 6.\"，也就是第 6 周交。", "zh", "ABC221 的作业什么时候交？\n" + page2)
                         && AnswerLanguage.Wrong("期末考试占百分之六十，在考试周进行。", "en", "What is the weight of the final exam?\n期末考试占百分之六十，在考试周进行。");
            // 12-10 ruling: a short Chinese answer to an English question is wrong; a Chinese how-to answer naming English
            // interface words is not; our own language line alone counts as empty, and is dropped when text follows
            const string guide = "\"Import material\"\nClick Knowledge in the left navigation, then Import, choose files, check the preview, then Add to knowledge base.";
            var ruled = AnswerLanguage.Wrong("期末考试占60%。", "en", "What is the weight of the final exam?\n期末考试占 60%。")
                        && !AnswerLanguage.Wrong("在左侧导航点 Knowledge，再点 Import，选好文件、看过预览后点 Add to knowledge base。", "zh", "怎么导入 PDF？\n" + guide)
                        && AnswerLanguage.WithoutOwnLine("回答语言：简体中文") == ""
                        && AnswerLanguage.WithoutOwnLine("  Answer language: English  ") == ""
                        && AnswerLanguage.WithoutOwnLine("回答语言：简体中文\n第 8 周。") == "第 8 周。"
                        && AnswerLanguage.WithoutOwnLine("第 8 周，回答语言：中文") == "第 8 周，回答语言：中文";
            wrong = wrong && copied && ruled;
            var own = Own("a1line");
            try
            {
                var model = new A1Model("", """{"action":"tool","tool":"task.list","args":{}}""", Says("你没有任务。"));
                var rt = Make(own, model, english: false);
                await rt.ChatReplyAsync("我有哪些任务？");
                var lines = model.ChatUsers.Count == 2 && model.ChatUsers.All(u => u.EndsWith(AnswerLanguage.ChatLine("zh"), StringComparison.Ordinal));
                // design 23, section 8: a change request gets no last line (it broke the tool call on the built-in 1.5B)
                var change = new A1Model("", Says("好的。"));
                var own2 = Own("a1line2");
                var rt2 = Make(own2, change, english: false);
                await rt2.ChatReplyAsync("帮我把周五下午三点到四点的小组讨论加进日程");
                Drop(own2);
                // 12-10 ruling: a reply that is only "回答语言：简体中文" is asked again
                var echo = new A1Model("", Says("回答语言：简体中文"), Says("面向对象是一种写程序的方法。"));
                var own3 = Own("a1line3");
                var echoed = await Make(own3, echo, english: false).ChatReplyAsync("什么是面向对象编程？");
                Drop(own3);
                var echoOk = echoed.Answer.Trim() == "面向对象是一种写程序的方法。";
                var none = change.ChatUsers.Count >= 1 && change.ChatUsers.All(u => !u.Contains(AnswerLanguage.ChatLine("zh"), StringComparison.Ordinal));
                if (!(cases && wrong && lines && none && echoOk)) Console.WriteLine($"      cases={cases} wrong={wrong} lines={lines} ({model.ChatUsers.Count}) change-request without the line={none} echo asked again={echoOk}");
                return cases && wrong && lines && none && echoOk;
            }
            finally { Drop(own); }
        });

        await Check("a1 language: asked again once; still wrong gives T4 and a translation; a tool call on the retry keeps the first", async () =>
        {
            var folders = new List<string>();
            string Next() { var f = Own("a1again"); folders.Add(f); return f; }
            try
            {
                const string English = "Abstraction hides the details and shows only what matters to the caller.";
                var fixedUp = await Make(Next(), new A1Model("", Says(English), Says("抽象就是隐藏细节，只露出调用者需要的部分。")), english: false)
                    .ChatReplyAsync("什么是抽象？");
                var twice = new A1Model("", Says(English), Says(English));
                var twiceRt = Make(Next(), twice, english: false);
                var stayed = await twiceRt.ChatReplyAsync("什么是抽象？");
                var tooled = Make(Next(), new A1Model("", Says(English), """{"action":"tool","tool":"task.add","args":{"title":"x"}}"""), english: false);
                var kept = await tooled.ChatReplyAsync("什么是抽象？");
                var pending = tooled.Gate.Pending().Count;
                var translated = await twiceRt.TranslateAnswerAsync(stayed.Answer, "zh", stayed.ServedBy);
                var sent = twice.Others.LastOrDefault() ?? "";
                var ok = fixedUp.Answer.Contains("抽象") && fixedUp.TranslateTo is null && !fixedUp.Notes.Any(n => n.Contains("没有用", StringComparison.Ordinal) || n.Contains("did not answer in", StringComparison.Ordinal))
                         && stayed.TranslateTo == "zh" && stayed.Notes.Count > 0
                         && kept.Answer == English && kept.TranslateTo == "zh" && pending == 0
                         && translated is not null && sent.StartsWith(English, StringComparison.Ordinal) && !sent.Contains("什么是抽象", StringComparison.Ordinal);
                if (!ok) Console.WriteLine($"      fixed={fixedUp.Answer}|{fixedUp.TranslateTo} stayed={stayed.TranslateTo} kept={kept.Answer}|{pending} sent={sent}");
                return ok;
            }
            finally { folders.ForEach(Drop); }
        });

        await Check("a1 not found: a course code answers by the program; a task of that code, no code, tools or an empty base go on", async () =>
        {
            var folders = new List<string>();
            string Next() { var f = Own("a1nf"); folders.Add(f); return f; }
            try
            {
                var asked = new A1Model("dormitory, application", Says("宿舍申请一般在学期初。"));
                var program = await Make(Next(), asked).ChatReplyAsync("ABC221 的宿舍申请什么时候截止？");
                var withTask = new A1Model("dormitory, application", Says("看你的任务。"));
                var taskRt = Make(Next(), withTask);
                await taskRt.Tasks.AddAsync("ABC221 宿舍申请材料", null);
                await taskRt.ChatReplyAsync("ABC221 的宿舍申请什么时候截止？");
                var noCode = new A1Model("dormitory, application", Says("一般在学期初。"));
                var guessed = await Make(Next(), noCode).ChatReplyAsync("宿舍申请什么时候截止？");
                var tools = new A1Model("dormitory, application", """{"action":"tool","tool":"task.list","args":{}}""", Says("没有相关任务。"));
                var withTools = await Make(Next(), tools).ChatReplyAsync("宿舍申请什么时候截止？");
                var empty = new A1Model("", Says("不知道。"));
                var emptyReply = await Make(Next(), empty, english: false).ChatReplyAsync("ABC221 的宿舍申请什么时候截止？");
                var t1 = PromptLanguage.L("你的资料里没查到相关内容", "Nothing about this was found in your materials");
                var ok = program.ByProgram && asked.ChatUsers.Count == 0 && program.Answer.Contains("dormitory", StringComparison.Ordinal)
                         && withTask.ChatUsers.Count == 1
                         && noCode.ChatUsers.Count == 1 && guessed.Notes.FirstOrDefault()?.StartsWith(t1, StringComparison.Ordinal) == true
                         && !withTools.Notes.Any(n => n.StartsWith(t1, StringComparison.Ordinal))
                         && emptyReply.ByProgram && empty.ChatUsers.Count == 0 && emptyReply.Answer.Contains("ABC221", StringComparison.Ordinal);
                if (!ok) Console.WriteLine($"      program={program.ByProgram}|{program.Answer} task={withTask.ChatUsers.Count} nocode={string.Join("/", guessed.Notes)} tools={string.Join("/", withTools.Notes)} empty={emptyReply.Answer}");
                return ok;
            }
            finally { folders.ForEach(Drop); }
        });
    }
}
