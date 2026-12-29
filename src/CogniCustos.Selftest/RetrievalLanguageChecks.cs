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
        public List<string> ChatSystems { get; } = [];
        public List<string> Others { get; } = [];
        public List<string> OtherSystems { get; } = [];
        public string Id { get; init; } = "builtin:a1";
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
                OtherSystems.Add(system);
                return chat.Length > 0 ? chat[^1] : "";
            }

            ChatUsers.Add(user);
            ChatSystems.Add(system);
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

    /// <summary>
    /// [C18] A local model that can be held to a shape. Held, it gives <paramref name="line"/> for search words; asked the plain way
    /// it talks first ("Here are the keywords:" on a line of its own), as small models do.
    /// </summary>
    private sealed class HeldModel(string line, params string[] chat) : IConstrainedModelProvider
    {
        public TimeSpan? Delay { get; init; }
        public List<ConstrainedOutput> Held { get; } = [];
        public int PlainKeywordCalls { get; private set; }
        public string Id => "builtin:held";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        private static bool AsksWords(string system) =>
            system.StartsWith("You turn a student", StringComparison.Ordinal) || system.StartsWith("你把学生的问题", StringComparison.Ordinal);

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            if (!AsksWords(system)) return Task.FromResult(chat.Length > 0 ? chat[^1] : "");
            PlainKeywordCalls++;
            return Task.FromResult("Here are the keywords:\n" + line.Trim('"'));
        }

        public async Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (!AsksWords(system)) throw new InvalidOperationException("only search words are held in this test");
            Held.Add(output);
            if (Delay is { } wait) await Task.Delay(wait, ct);
            return line;
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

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

        await Check("a1 plural: one ending rule for model words and material words (12-10 ruling)", () =>
        {
            var pairs = new (string Word, string Stem)[]
            {
                ("requirements", "requirement"), ("requirement", "requirement"), ("notes", "note"), ("studies", "study"),
                ("status", "status"), ("analysis", "analysis"), ("class", "class"), ("bus", "bus"),
            };
            var wrong = pairs.Where(p => SearchTerms.Stem(p.Word) != p.Stem).Select(p => $"{p.Word}->{SearchTerms.Stem(p.Word)}").ToList();
            // design 50, C4: classes and class meet now (this line used to hold the known limit)
            var meet = SearchTerms.Stem("classes") == SearchTerms.Stem("class");
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0 && meet);
        });

        await Check("a1 plural: sses, shes, xes, ches and quizzes meet their singular; caches, niches and sizes keep the e (design 50, C4)", () =>
        {
            var pairs = new (string Plural, string Singular)[]
            {
                ("classes", "class"), ("hashes", "hash"), ("indexes", "index"), ("searches", "search"), ("quizzes", "quiz"),
                ("caches", "cache"), ("sizes", "size"), ("niches", "niche"), ("aches", "ache"), ("avalanches", "avalanche"),
                ("matches", "match"), ("boxes", "box"), ("addresses", "address"),
            };
            var apart = pairs.Where(p => SearchTerms.Stem(p.Plural) != SearchTerms.Stem(p.Singular))
                .Select(p => $"{p.Plural}->{SearchTerms.Stem(p.Plural)} / {p.Singular}->{SearchTerms.Stem(p.Singular)}").ToList();
            foreach (var w in apart) Console.WriteLine("      " + w);
            return Task.FromResult(apart.Count == 0);
        });

        await Check("a1 plural: a model word in the singular finds the plural in an English page", async () =>
        {
            var own = Own("a1plural");
            Directory.CreateDirectory(own);
            try
            {
                var kb = new SqliteKnowledgeBase(Path.Combine(own, "kb.db"));
                kb.Import(new MaterialImport("Lecture 3.pdf", "material", null,
                    ["Gathering requirements: interviews, questionnaires and observation are the main ways to collect requirements."]));
                // the model gives the singular of both words; the page has only plurals
                var hits = await kb.SearchWidenedAsync("需求怎么收集", GlossaryMatch.None, ["requirement", "interview"], 3);
                var other = await kb.SearchWidenedAsync("需求怎么收集", GlossaryMatch.None, ["budget", "invoice"], 3);
                // 12-29: the beginning of a word on the page ("print" on the page on the printer queue), and the thing named first ("circular, buffer, …" was 2 of 6 words); one word alone is none
                kb.Import(new MaterialImport("Lecture 4.pdf", "material", null, ["A printer queue serves documents in the order they were sent. A circular buffer lets a fixed array hold a queue without moving items."]));
                var begun = await kb.SearchWidenedAsync("打印机按什么顺序处理文件", GlossaryMatch.None, ["print", "order", "job", "scheduling", "spooler", "documents"], 3);
                var first = await kb.SearchWidenedAsync("环形缓冲区有什么用", GlossaryMatch.None, ["circular", "buffer", "sliding", "window", "algorithm", "optimization"], 3);
                var alone = await kb.SearchWidenedAsync("二叉搜索树怎么删", GlossaryMatch.None, ["binary", "tree", "search", "queue", "heap", "index"], 3);
                Console.WriteLine($"      singular words found {hits.Count}, unrelated words found {other.Count}; begun {begun.Count}, named first {first.Count}, one word alone {alone.Count}");
                return hits.Count == 1 && other.Count == 0 && begun.Count == 1 && begun[0].Text!.Contains("printer queue") && first.Count == 1 && first[0].Text!.Contains("circular buffer") && alone.Count == 0;
            }
            finally { Drop(own); }
        });

        await Check("12-11 spelling: British and American spellings meet; words with no rule stay as they are", async () =>
        {
            await Task.CompletedTask;
            var pairs = new (string A, string B)[]
            {
                ("modeling", "modelling"), ("labeled", "labelled"), ("traveler", "traveller"), ("canceled", "cancelled"),
                ("organize", "organise"), ("organization", "organisation"), ("analyze", "analyse"), ("analyzing", "analysing"),
                ("behavior", "behaviour"), ("color", "colour"), ("center", "centre"), ("meter", "metre"), ("theater", "theatre"), ("fiber", "fibre"),
            };
            var wrong = pairs.Where(p => SpellingVariants.Other(p.A) != p.B || SpellingVariants.Other(p.B) != p.A)
                .Select(p => $"{p.A}->{SpellingVariants.Other(p.A)}, {p.B}->{SpellingVariants.Other(p.B)}").ToList();
            var kept = new[] { "model", "order", "water", "motor", "size", "rise", "laboratory", "filling", "number", "letter" }
                .Where(w => SpellingVariants.Other(w) is not null).Select(w => $"{w}->{SpellingVariants.Other(w)}").ToList();
            foreach (var w in wrong.Concat(kept)) Console.WriteLine("      " + w);
            return wrong.Count == 0 && kept.Count == 0;
        });

        await Check("12-11 spelling: a model word in American spelling finds the British page, and the other way", async () =>
        {
            var own = Own("spelling");
            Directory.CreateDirectory(own);
            try
            {
                var kb = new SqliteKnowledgeBase(Path.Combine(own, "kb.db"));
                kb.Import(new MaterialImport("Plan.pdf", "material", null,
                    ["Week 3: Use case modelling and the behaviour of the system.", "Week 5: Organizing the analyzed data."]));
                var uk = await kb.SearchWidenedAsync("用例建模", GlossaryMatch.None, ["use case", "modeling"], 3);
                var us = await kb.SearchWidenedAsync("数据整理", GlossaryMatch.None, ["organising", "analysed"], 3);
                var none = await kb.SearchWidenedAsync("预算", GlossaryMatch.None, ["budget"], 3);
                Console.WriteLine($"      modeling -> {uk.FirstOrDefault()?.Text}; organising -> {us.FirstOrDefault()?.Text}; budget {none.Count}");
                return uk.Count > 0 && uk[0].Text.Contains("modelling") && us.Count > 0 && us[0].Text.Contains("Organizing") && none.Count == 0;
            }
            finally { Drop(own); }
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
                var due = await rt.ChatReplyAsync("ABC221 的作业什么时候交？");   // read from the row of the plan since 12-25
                var homework = await rt.ChatReplyAsync("ABC221 的小组汇报和期末考试怎么准备？");
                var kb = rt.KnowledgeStore!;
                var dorm = await kb.SearchWidenedAsync("ABC221 的宿舍申请什么时候截止", StudyGlossary.Match("ABC221 的宿舍申请什么时候截止", true, false), []);

                var own2 = Own("a1gl2");
                try
                {
                    var model2 = new A1Model("", Says("In week 8."));
                    var rt2 = Make(own2, model2, english: false, chinese: true);
                    // for the week of a quiz the program reads the whole plan (12-24); what happens in it goes to the search
                    var week = await rt2.ChatReplyAsync("When is the midterm quiz of XYZ110?");
                    var quiz = await rt2.ChatReplyAsync("What happens in the midterm quiz of XYZ110?");
                    var same = await rt2.ChatReplyAsync("宿舍申请什么时候截止？");
                    var ok = homework.Sources.Select(s => s.Page).SequenceEqual(new int?[] { 2 }) && homework.Retrieval!.Contains("stage=glossary")
                             && due.ByProgram && due.Answer.Contains('6') && due.Retrieval!.Contains("stage=program") && due.Sources.Any(s => s.Page == 2)
                             && dorm.Count == 0
                             && week.Retrieval!.Contains("stage=program") && week.Sources.Any(s => s.Page == 2)
                             && quiz.Sources.Select(s => s.Page).SequenceEqual(new int?[] { 2 }) && quiz.Retrieval!.Contains("stage=glossary")
                             && same.Retrieval!.Contains("stage=none") && model2.KeywordCalls == 0;
                    if (!ok) Console.WriteLine($"      due: {due.Retrieval} {due.Answer} | {homework.Retrieval} {string.Join(",", homework.Sources.Select(s => s.Page))} dorm={dorm.Count} {quiz.Retrieval} {same.Retrieval} kw={model2.KeywordCalls} week={week.ByProgram} {week.Answer} {string.Join(",", week.Sources.Select(s => s.Page))} quiz={string.Join(",", quiz.Sources.Select(s => s.Page))}");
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
                var good = new A1Model("use case modelling", Says("讲用例建模。"));
                var found = await Make(Next(), good).ChatReplyAsync("用例建模讲了什么？");
                var chineseWords = new A1Model("用例建模，用例图", Says("不知道。"));
                var none = await Make(Next(), chineseWords).ChatReplyAsync("用例建模讲了什么？");
                var first = new A1Model("use case modelling", Says("第 9 周。"));
                var firstPass = await Make(Next(), first).ChatReplyAsync("requirements elicitation 是什么意思？");   // "Test 1 考什么" is read from the row of the plan now (12-25)
                var far = new FarModel();
                await Make(Next(), far).ChatReplyAsync("用例建模讲了什么？");
                var off = new A1Model("use case modelling", Says("不知道。"));
                var offRt = Make(Next(), off);
                SettingsStore.Save(offRt.SettingsPath, SettingsStore.Load(offRt.SettingsPath) with { KbModelKeywords = false });
                await offRt.ChatReplyAsync("用例建模讲了什么？");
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
                var slow = new A1Model("use case modelling", Says("不知道。")) { KeywordDelay = TimeSpan.FromSeconds(10) };
                var rt = Make(own, slow);   // making the folder and its database takes 1 to 3 seconds when other checks run beside this one (12-17)
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var reply = await rt.ChatReplyAsync("用例建模讲了什么？");
                var seconds = clock.Elapsed.TotalSeconds;
                var ok = reply.Sources.Count == 0 && seconds is > 5 and < 9 && reply.Answer.Length > 0;
                if (!ok) Console.WriteLine($"      seconds={seconds:0.0} sources={reply.Sources.Count}");
                return ok;
            }
            finally { Drop(own); }
        });

        await Check("[C18] the held word line: one line of 1 to 8 comma words, English letters, digits, spaces, hyphens; Chinese characters; 40 tokens", () =>
        {
            var en = CogniCustosRuntime.KeywordOutput("en");
            var zh = CogniCustosRuntime.KeywordOutput("zh");
            string Pattern(ConstrainedOutput o)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(o.JsonSchema);
                return doc.RootElement.GetProperty("type").GetString() == "string" ? doc.RootElement.GetProperty("pattern").GetString()! : "";
            }

            bool Fits(string pattern, string line) => System.Text.RegularExpressions.Regex.IsMatch(line, pattern);
            var enPattern = Pattern(en);
            var zhPattern = Pattern(zh);
            var nine = string.Join(", ", Enumerable.Repeat("model", 9));
            var shape = en.MaxTokens == 40 && zh.MaxTokens == 40 && !en.KeepPrefix && !zh.KeepPrefix
                        && en.Gbnf.StartsWith("root ::= w (sep w){0,7}", StringComparison.Ordinal) && !en.Gbnf.Contains("\\n", StringComparison.Ordinal)
                        && zh.Gbnf.Contains("w ::= [\\u4E00-\\u9FFF]{1,8}", StringComparison.Ordinal) && zh.Gbnf.Contains("\\uFF0C", StringComparison.Ordinal);
            var enOk = Fits(enPattern, "use case modelling, use-case diagram, UML 2") && Fits(enPattern, "requirements")
                       && !Fits(enPattern, "用例建模") && !Fits(enPattern, "use case modelling\nactors") && !Fits(enPattern, "Here are: models")
                       && !Fits(enPattern, nine) && Fits(enPattern, string.Join(", ", Enumerable.Repeat("model", 8)));
            var zhOk = Fits(zhPattern, "关系模型，关系代数") && Fits(zhPattern, "关系模型, 范式") && Fits(zhPattern, "范式")
                       && !Fits(zhPattern, "relational model") && !Fits(zhPattern, "关系模型。") && !Fits(zhPattern, "第3周")
                       && !Fits(zhPattern, string.Join("，", Enumerable.Repeat("范式", 9)));
            Console.WriteLine($"      shape={shape} en={enOk} zh={zhOk}");
            return Task.FromResult(shape && enOk && zhOk);
        });

        await Check("[C18] Ollama's word line comes as a JSON string: quotes off; cut short by the cap, the unfinished last word is dropped", () =>
        {
            var pairs = new (string Raw, string Line)[]
            {
                ("\"use case modelling, actors\"", "use case modelling, actors"), ("\"use case modelling, act", "use case modelling"),
                ("\"modell", ""), ("use case modelling, actors", "use case modelling, actors"), ("\"关系模型，关系代", "关系模型"),
                ("  \"范式\"  ", "范式"), ("", ""),
            };
            var wrong = pairs.Where(p => CogniCustosRuntime.KeywordLine(p.Raw) != p.Line).Select(p => $"{p.Raw} -> {CogniCustosRuntime.KeywordLine(p.Raw)}").ToList();
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("[C18] a model held to the word line: its English words find page 1 where its plain, talking answer did not; its Chinese words reach the record line", async () =>
        {
            var folders = new List<string>();
            string Next() { var f = Own("c18"); folders.Add(f); return f; }
            try
            {
                var english = new HeldModel("use case modelling, use case diagram", Says("第 3 周讲用例建模。"));
                var week = await Make(Next(), english).ChatReplyAsync("用例建模是哪一周讲的？");
                var quoted = new HeldModel("\"use case modelling\"", Says("第 3 周。"));
                var fromOllama = await Make(Next(), quoted).ChatReplyAsync("用例建模是哪一周讲的？");
                var chinese = new HeldModel("关系模型，关系代数", Says("In week 2."));
                var relational = await Make(Next(), chinese, english: false, chinese: true).ChatReplyAsync("What do we learn about tuple calculus?");   // the relational model is in the glossary now
                bool Found(ChatReply r) => r.Sources.Select(s => s.Page).SequenceEqual(new int?[] { 1 }) && r.Retrieval!.Contains("stage=model");
                // Chinese material: C18 holds the words only. The widened search does not find this Chinese page from the model's words
                // yet: its course code counts as English, so the question's own words stay in the coverage (C18 ②, open items)
                var ok = Found(week) && Found(fromOllama) && relational.Retrieval!.Contains("model-words=关系模型|关系代数")
                         && english.Held.Count == 1 && english.PlainKeywordCalls == 0 && english.Held[0] == CogniCustosRuntime.KeywordOutput("en")
                         && chinese.Held.Count == 1 && chinese.Held[0] == CogniCustosRuntime.KeywordOutput("zh") && chinese.PlainKeywordCalls == 0;
                Console.WriteLine($"      {week.Retrieval} | {fromOllama.Retrieval} | {relational.Retrieval} | held {english.Held.Count}/{chinese.Held.Count} plain {english.PlainKeywordCalls}/{chinese.PlainKeywordCalls}");
                return ok;
            }
            finally { folders.ForEach(Drop); }
        });

        await Check("[C18 ①] the model's Chinese words go to the full-text query in two-character pieces: 关系模型，数据库原理 find a Chinese page with no Latin letters (page 1); 宿舍，奖学金 find nothing", async () =>
        {
            var own = Own("c18pieces");
            Directory.CreateDirectory(own);
            try
            {
                var kb = new SqliteKnowledgeBase(Path.Combine(own, "kb.db"));
                kb.Import(new MaterialImport("数据库原理_课程安排.pdf", "material", null,
                [
                    "数据库原理 课程安排。讲师：讲师甲。地点：三号楼二层。第 1 周：绪论。第 2 周：关系模型。第 3 周：范式。",
                    "考核方式。作业一占 10%，第 5 周交。期中小测在第 8 周，占 20%。小组汇报在第 12 周，占 10%。期末考试占 60%。",
                ]));
                // both words are on page 1 and longer than a two-character piece: sent whole, neither meets the index
                var hits = await kb.SearchWidenedAsync("Which week covers the relational model?", GlossaryMatch.None, ["关系模型", "数据库原理"], 3);
                var other = await kb.SearchWidenedAsync("Which week covers the relational model?", GlossaryMatch.None, ["宿舍", "奖学金"], 3);
                Console.WriteLine($"      found [{string.Join(",", hits.Select(h => "p" + h.Page))}] {hits.FirstOrDefault()?.Snippet}; unrelated words found {other.Count}");
                return hits.Select(h => (int?)h.Page).SequenceEqual(new int?[] { 1 }) && other.Count == 0;
            }
            finally { Drop(own); }
        });

        await Check("[C18 ②] an English question on a Chinese page with only a course code in letters: the question's own words leave and more than half of the model's must be there; 关系模型，范式 find page 1, 关系模型，关系代数 and 游泳池，地点 (half) find nothing", async () =>
        {
            var own = Own("c18cover");
            Directory.CreateDirectory(own);
            try
            {
                var kb = new SqliteKnowledgeBase(Path.Combine(own, "kb.db"));
                kb.Import(new MaterialImport("XYZ110_课程安排.pdf", "material", null, LibraryC));
                const string Q = "Which week covers the relational model?";
                var both = await kb.SearchWidenedAsync(Q, GlossaryMatch.None, ["关系模型", "范式"], 3);
                var half = await kb.SearchWidenedAsync(Q, GlossaryMatch.None, ["关系模型", "关系代数"], 3);
                // Fable's example: 地点 is on every course plan, so one general word of two is not enough
                var pool = await kb.SearchWidenedAsync("Where is the swimming pool?", GlossaryMatch.None, ["游泳池", "地点"], 3);
                Console.WriteLine($"      both [{string.Join(",", both.Select(h => "p" + h.Page))}] {both.FirstOrDefault()?.Score:0.00}; half {half.Count}; pool {pool.Count}");
                return both.Select(h => (int?)h.Page).SequenceEqual(new int?[] { 1 }) && half.Count == 0 && pool.Count == 0;
            }
            finally { Drop(own); }
        });

        await Check("[C18] a held model that takes 10 seconds for the word line is left after about 6 (KeywordWait), nothing found", async () =>
        {
            var own = Own("c18slow");
            try
            {
                var slow = new HeldModel("use case modelling", Says("不知道。")) { Delay = TimeSpan.FromSeconds(10) };
                var rt = Make(own, slow);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var reply = await rt.ChatReplyAsync("用例建模是哪一周讲的？");
                var seconds = clock.Elapsed.TotalSeconds;
                var ok = reply.Sources.Count == 0 && seconds is > 5 and < 9 && reply.Answer.Length > 0 && slow.Held.Count == 1;
                Console.WriteLine($"      seconds={seconds:0.0} sources={reply.Sources.Count} {reply.Retrieval}");
                return ok;
            }
            finally { Drop(own); }
        });

        await Check("FB-19 (3): only asking for the answer's language names it; asking, typing or searching in a language does not", () =>
        {
            var not = new[]
            {
                "Can I ask in Chinese about English materials?", "用中文问英文资料行吗", "Can I type in Malay?", "能用英文搜中文资料吗",
                "I searched in English but found nothing", "可以用马来语提问吗",
            };
            var named = new[] { "用英文回答", "in Malay please", "翻成中文", "Please answer in English", "帮我翻成英文", "用中文解释一下", "英文问题用中文回答" };
            var wrong = not.Where(AnswerLanguage.Named).Select(s => s + " -> named")
                .Concat(named.Where(s => !AnswerLanguage.Named(s)).Select(s => s + " -> not named")).ToList();
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("a1 language: Of, the last line (also after a tool), and Wrong", async () =>
        {
            var cases = AnswerLanguage.Of("ABC221 的 Test 1 在第几周") == "zh" && AnswerLanguage.Of("What does 封装 mean?") == "en"
                        && AnswerLanguage.Of("explain 多态") == "zh" && AnswerLanguage.Of("好") == PromptLanguage.Code
                        && AnswerLanguage.Of("How do I import a PDF?\n请看下面") == "en" && AnswerLanguage.Of("数据库") == "zh" && AnswerLanguage.Of("FIFO 呢") == "zh" && AnswerLanguage.Of("and the TLB?") == "en"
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
            var ruled = AnswerLanguage.Wrong("共享锁（S 锁）用于读，多个事务可以同时持有。排他锁（X 锁）用于写。", "en", "im confused about shared vs exclusive locks\n共享锁（S 锁）用来读，多个事务可以同时持有。排他锁（X 锁）用来写。")   // 12-25
                        && AnswerLanguage.Wrong("期末考试占60%。", "en", "What is the weight of the final exam?\n期末考试占 60%。")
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

        await Check("a1 language 12-14: German is not English, the retry names the language, a Malay question is not pushed into English", async () =>
        {
            const string German = "Die Prüfung der Quiz von XYZ110 fällt in der 8. Woche.";
            const string Q = "When is the midterm quiz of XYZ110?";
            const string Ms = "Bilakah kuiz pertengahan semester XYZ110?";
            const string MsAnswer = "Kuiz pertengahan semester XYZ110 adalah pada minggu ke-8 dan untuk 20% markah.";
            // (1) a German answer to an English question is wrong; (2) plain English, with a Chinese course name or a
            // name with ä ö ü, is right
            var german = AnswerLanguage.Wrong(German, "en", Q, Q) && !AnswerLanguage.IsEnglish(German);
            var english = !AnswerLanguage.Wrong("The midterm quiz of XYZ110 is in week 8.", "en", Q, Q)
                          && !AnswerLanguage.Wrong("The midterm quiz of 数据结构 (XYZ110) is in week 8, set by Dr. Müller.", "en", Q, Q)
                          && !AnswerLanguage.Wrong("Dr. Jürgen Böhm will hold the quiz in the 8th week of the term.", "en", Q, Q);
            // (3) the retry names the language: English for an English question, 简体中文 for a Chinese one
            var lines = AnswerLanguage.StrongLine("en", Q).Contains("answer in English", StringComparison.Ordinal)
                        && AnswerLanguage.StrongLine("zh", "期中小测在第几周？").Contains("用简体中文", StringComparison.Ordinal)
                        && !AnswerLanguage.StrongLine("en", Ms).Contains("English", StringComparison.Ordinal);
            // (4) a Malay question: a Malay answer stands, and it is not checked against English
            var malay = !AnswerLanguage.IsEnglish(Ms) && !AnswerLanguage.Wrong(MsAnswer, "en", Ms, Ms);
            // 12-14 review: the question's language is read from its first line, as Of reads it. A Malay question with an
            // English paragraph under it stays Malay (its Malay answer is right); an English question with one still wants English
            const string Para = "\nThe stack is a last-in, first-out structure. You push an item on the top and pop it from the top.";
            var pasted = !AnswerLanguage.Wrong("Perenggan ini menerangkan bahawa tindanan adalah struktur yang terakhir masuk, pertama keluar.", "en", "Apakah maksud perenggan ini?" + Para, "Apakah maksud perenggan ini?" + Para)
                         && AnswerLanguage.Wrong(German, "en", Q + Para, Q + Para);
            // 12-14 review: names and a citation in a short English answer are not another language; German still is
            const string Who = "Who are the members of group 3?";
            var names = !AnswerLanguage.Wrong("Goh Kai Ren, Yang Qiu, Ooi Dan Mei and Ke Lan.", "en", Who, Who)
                        && !AnswerLanguage.Wrong("The idea of the stack is from Smith et al. 2020, as the slides say.", "en", Q, Q)
                        && !AnswerLanguage.Wrong("Smith et al. 2020; Jones et al. 2021.", "en", "Which papers does the reading list give?", "Which papers does the reading list give?")
                        && AnswerLanguage.Wrong("Die Gruppe hat vier Mitglieder und die Namen sind auf der Folie.", "en", Who, Who);
            malay = malay && pasted;
            english = english && names;

            // end to end: the English question answered in German is asked again with the English line and the English
            // second answer is shown; the Malay question answered in Malay is not asked again
            var own = Own("a1de");
            var own2 = Own("a1ms");
            try
            {
                var de = new A1Model("", Says(German), Says("The midterm quiz of XYZ110 is in week 8."));
                // no course code here: a course code with an empty knowledge base is answered by the program, not the model
                const string Q2 = "What is the difference between a stack and a queue?";
                var deReply = await Make(own, de, english: false).ChatReplyAsync(Q2);
                // 12-17: the second try of an English question goes out under the short English instructions (the Chinese ones got Chinese again, 3B)
                var deOk = de.ChatUsers.Count == 1 && de.Others.Count == 1 && de.Others[0].EndsWith(AnswerLanguage.StrongLine("en", Q2), StringComparison.Ordinal)
                           && deReply.Answer.Trim() == "The midterm quiz of XYZ110 is in week 8." && deReply.TranslateTo is null
                           // 12-14 ruling: the first request lists the tools, the retry has none
                           && de.ChatSystems[0].Contains("kb.search", StringComparison.Ordinal) && !de.OtherSystems[0].Contains("kb.search", StringComparison.Ordinal)
                           && de.OtherSystems[0].StartsWith("You are the student's assistant.", StringComparison.Ordinal);
                var ms = new A1Model("", Says(MsAnswer), Says("The quiz is in week 8."));
                var msReply = await Make(own2, ms, english: false).ChatReplyAsync("Apakah beza antara tindanan dan baris gilir?");
                var msOk = ms.ChatUsers.Count == 1 && msReply.Answer.Trim() == MsAnswer;
                var ok = german && english && lines && malay && deOk && msOk;
                if (!ok) Console.WriteLine($"      german={german} english={english} lines={lines} malay={malay} e2e-de={deOk} ({de.ChatUsers.Count}: {deReply.Answer}) e2e-ms={msOk} ({ms.ChatUsers.Count})");
                return ok;
            }
            finally { Drop(own); Drop(own2); }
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
