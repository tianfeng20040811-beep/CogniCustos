using System.Text.RegularExpressions;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 47, 3-3: quick cards.</summary>
internal static partial class Program
{
    private static async Task QuickCardChecks()
    {
        (int, string)[] pages =
        [
            (1, "Software testing\nVerification vs Validation\nVerification refers to checking that the product matches its specification.\nValidation is defined as checking that the product meets the needs of its users."),
            (2, "Course information\nThe final report counts for 40% of the final grade."),
            (3, "内聚和耦合的区别\n所谓内聚，就是一个模块内部各部分联系的紧密程度。\n耦合是指不同模块之间互相依赖的程度，数值越低越好。"),
            (4, "The difference between a stack and a queue is the order of removal.\nA stack removes the item that was added last, never the first one."),
        ];

        await Check("quick cards: the words the material defines and the pairs it compares, each with its sentence and page; nothing about the course (47 3-3, R2, R5)", () =>
        {
            var words = CardMaker.Words(pages);
            foreach (var w in words) Console.WriteLine($"      {w.Front} | p{w.Page} {w.Quote}" + (w.Other is null ? string.Empty : $" | p{w.OtherPage} {w.OtherQuote}"));
            bool Has(string front, int page) => words.Any(w => string.Equals(w.Front, front, StringComparison.OrdinalIgnoreCase) && w.Page == page);
            return Task.FromResult(Has("Verification", 1) && Has("Validation", 1) && Has("内聚", 3) && Has("耦合", 3) && Has("Verification vs Validation", 1) && Has("内聚 vs 耦合", 3)
                && words.All(w => w.Quote.Length > 0 && w.Page != 2 && (w.Other is null || w.OtherQuote.Length > 0))
                // a queue has no sentence of its own beyond the comparing one: both sides would show the same sentence, and that is still one each
                && words.Select(w => w.Front.ToLowerInvariant()).Distinct().Count() == words.Count
                // a textbook's word goes first when a sentence here is about it; one that is only mentioned, or not here, does not come
                && CardMaker.Words(pages, ["validation", "specification", "polymorphism"]) is [{ Term: "validation", Page: 1, Own: false }, ..] withTerms && withTerms.Count == words.Count
                // only the textbook's word is ticked for the student; the rest is a guess
                && withTerms.Count(w => w.Sure) == 1 && withTerms[0].Sure && !words.Any(w => w.Sure));
        });

        await Check("quick cards: what is printed around a slide, labels, opinions and half lines give no word (R2)", () =>
        {
            (int, string)[] slides =
            [
                (1, "Schedulers Schedulers\nBasket weaving 101 - Dr. A. Nobody\nA scheduler is the part of a kernel that picks the next process to run\nIdea: a queue that is sorted by how long each process has waited\n1"),
                (2, "Caches\nBasket weaving 101 - Dr. A. Nobody\nA small memory that keeps copies of the data used most recently\n2"),
                (3, "Page faults\nBasket weaving 101 - Dr. A. Nobody\nPage faults are an important part of every machine.\nTurns out there is a trap for every page that is not in memory.\nHomework: a list of the faults you can find in your own program\n3"),
                (4, "银行家算法\nBasket weaving 101 - Dr. A. Nobody\n银行家算法是一种避免死锁的资源分配方法\n思路：先假装分配，再检查是不是安全的状态\n实验二：给出每一步以后还剩多少资源的程序\n4"),
                (5, "安全序列\nBasket weaving 101 - Dr. A. Nobody\n成功：返回一个可以让所有进程跑完的先后次序\n安全序列是一种\n公式 图 1\n5"),
            ];
            var words = CardMaker.Words(CardMaker.Readable(slides));
            var fronts = string.Join(" | ", words.Select(w => $"{w.Front} p{w.Page}"));
            Console.WriteLine($"      {fronts}");
            return Task.FromResult(fronts.ToLowerInvariant() == "scheduler p1 | caches p2 | 银行家算法 p4" && CardMaker.Readable(slides).All(p => !p.Text.Contains("Nobody") && !Regex.IsMatch(p.Text, @"^\d$", RegexOptions.Multiline))
                && CardMaker.Readable(slides)[0].Text.StartsWith("Schedulers\n", StringComparison.Ordinal));
        });

        await Check("quick cards: lecture notes with headings, colons and no full stops give their words too; labels do not (R2)", () =>
        {
            (string Page, string Words)[] table =
            [
                ("最短作业优先\n最短作业优先每次挑运行时间最短的进程。\n缺点：事先不知道进程要运行多久，只能估计；长进程可能一直轮不到，这叫饥饿。\n作业第 2 题：说明护航效应和饥饿的区别。", "最短作业优先 饥饿"),
                ("ABC123 第6讲：死锁和它的处理办法\n死锁的四个必要条件：互斥、占有并等待、不可抢占、循环等待。\n注意：这一页的内容期末一定会考到。\n调度要回答的问题是：就绪队列里先让谁用处理器。", "死锁的四个必要条件"),
                ("Design principles\nLecturer: Dr Somebody from the School of Things\n• Cohesion: how closely the parts of one module belong together\n• Coupling – the degree to which one module depends on another\n• Example: a class that prints and also saves the file\n• A semaphore is a variable that controls access to a shared resource", "Cohesion Coupling semaphore"),
            ];
            var wrong = new List<string>();
            foreach (var (page, want) in table)
            {
                var got = string.Join(' ', CardMaker.Words([(1, page)]).Where(w => w.Other is null).Select(w => w.Term));
                if (got != want) wrong.Add($"[{got}] not [{want}]");
            }

            var line = CardMaker.Words([(1, table[2].Page)])[0];
            if (CardMaker.Excerpt(line) != "how closely the parts of one module belong together" || line.Quote != "Cohesion: how closely the parts of one module belong together") wrong.Add($"{CardMaker.Excerpt(line)} | {line.Quote}");
            if (CardMaker.Find("semaphores", [(1, table[2].Page)]) is not { Page: 1 }) wrong.Add("a word of a line without a full stop is not found");
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("quick cards: a word the student types gets its best sentence, or none (R2)", () =>
        {
            var found = CardMaker.Find("validations", pages);
            var mention = CardMaker.Find("specification", pages);
            Console.WriteLine($"      {found?.Quote} / {mention?.Quote}");
            return Task.FromResult(found is { Page: 1, Own: true } && found.Quote.StartsWith("Validation is defined", StringComparison.Ordinal) && mention is { Page: 1 }
                && CardMaker.Find("polymorphism", pages) is null && CardMaker.Find("  ", pages) is null && CardMaker.Pair("内聚", "内聚", pages) is null);
        });

        await Check("quick cards: the line without a model is the sentence's own words, without naming the word again, cut where a word ends (R3)", () =>
        {
            (string Term, string Quote, string Line)[] table =
            [
                ("Use case", "A use case is defined as a sequence of actions that gives an actor a result of value.", "a sequence of actions that gives an actor a result of value"),
                ("Starvation", "Starvation occurs when a process waits for a resource that always goes to somebody else first.", "Starvation occurs when a process waits for a resource that…"),
                ("legacy system", "The term legacy system refers to old software that the organisation still depends on.", "old software that the organisation still depends on"),
                ("sampling", "Choosing a small group to stand for a large one is called sampling.", "Choosing a small group to stand for a large one"),
                ("call stack", "The call stack keeps one frame for every call, which is why deep recursion can run out of memory.", "The call stack keeps one frame for every call, which is why…"),
                ("内聚", "所谓内聚，就是一个模块内部各部分联系的紧密程度。", "一个模块内部各部分联系的紧密程度"),
                ("饥饿", "缺点：事先不知道进程要运行多久，只能估计；长进程可能一直轮不到，这叫饥饿。", "长进程可能一直轮不到"),
                ("主键", "表里能唯一确定一行的那一列称为主键。", "表里能唯一确定一行的那一列"),
                ("聚集索引", "聚集索引决定了表里的数据在磁盘上按什么次序存放，所以一张表只能有一个。", "聚集索引决定了表里的数据在磁盘上按什么次序存放…"),
            ];
            var ok = true;
            foreach (var (term, quote, line) in table)
            {
                var made = CardMaker.Excerpt(new CardWord(term, 1, quote));
                var fine = made == line && CardMaker.Fits(made, EvidencePick.IsChinese(quote));
                if (!fine) Console.WriteLine($"      {term}: [{made}] {made.Length}");
                ok &= fine;
            }

            return Task.FromResult(ok);
        });

        await Check("quick cards: a line with a number, a not or a condition of its own, or without the sentence's not, does not pass (R3)", () =>
        {
            var plain = new CardWord("Stack", 4, "A stack removes the item that was added last, never the first one.");
            var limit = new CardWord("时间片", 1, "时间片是指每个进程一次最多能连续运行的时间，常见的是 20 毫秒。");
            var pair = new CardWord("Cohesion", 1, "Cohesion refers to how closely the parts of one module belong together.", "Coupling", 1, "Coupling is defined as the degree to which one module depends on another.");
            var coupling = new CardWord("耦合", 1, "耦合是指不同模块之间互相依赖的程度。");
            var deadlock = new CardWord("Deadlock", 1, "A deadlock occurs when two processes wait for each other.");
            var datagram = new CardWord("datagram", 3, "A datagram refers to a packet that is sent without setting up a connection and may never arrive.");
            (CardWord Word, string Line, bool Fine)[] table =
            [
                (plain, "removes the last item, not the first", true), (plain, "removes the item added last", false), (plain, "never the first of 3 items", false),
                (plain, "only the last item, never the first", false), (plain, "后进先出，不是先进先出", false), (plain, "stack", false), (plain, "", false),
                (limit, "进程一次最多连续运行多久，如 20 毫秒", true), (limit, "进程一次运行 50 毫秒", false), (limit, "进程不能一直运行", false), (limit, "如果进程超时就换下一个", false),
                // 「不同」 and 「非常」 deny nothing, a number may be written either way, and "when" gives an "if"
                (coupling, "模块之间互相依赖的程度", true), (coupling, "非常依赖别的模块", true), (coupling, "三个模块互相依赖", false), (coupling, "模块必须互相依赖", false),
                // 20 ms is common, not the rule; a packet that may get lost is not always lost (1.5B wrote the first, 12-24)
                (limit, "进程一次最多能连续运行的时间是20毫秒", false), (limit, "进程一次最多运行多久，常见 20 毫秒", true),
                (datagram, "sent without a connection, never arrives", false), (datagram, "sent without a connection, may not arrive", true),
                (deadlock, "2 processes wait for each other", true), (deadlock, "if two processes wait for each other", true), (deadlock, "three processes wait for each other", false),
                (pair, "inside one module / between modules", true), (pair, "inside / between · belonging / depending", true), (pair, "both are about modules", false), (pair, "a / b · c / d · e / f", false),
            ];
            var wrong = table.Where(t => CardMaker.LineProblem(t.Word, t.Line) is null != t.Fine).Select(t => $"{t.Word.Front}: [{t.Line}] {CardMaker.LineProblem(t.Word, t.Line) ?? "passes"}").ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("quick cards: a bad line is asked once more with the reason; too long is cut, wrong or no model gives the sentence's own words (R3, R4)", async () =>
        {
            var word = new CardWord("Cohesion", 1, "Cohesion refers to how closely the parts of one module belong together.");
            var pair = new CardWord("Cohesion", 1, word.Quote, "Coupling", 2, "Coupling is defined as the degree to which one module depends on another.");
            static string Json(string line, string? hint = null) => hint is null ? $$"""{"line": "{{line}}"}""" : $$"""{"line": "{{line}}", "hint": "{{hint}}"}""";
            var limit = TimeSpan.FromSeconds(5);
            const string good = "how tightly a module's parts belong together";
            var once = new ScriptedChoices(Json(good, "like glue"));
            var a = await CardMaker.WriteAsync(word, once, true, limit);
            var twice = new ScriptedChoices(Json("7 parts of one module"), Json(good));
            var b = await CardMaker.WriteAsync(word, twice, false, limit);
            var length = await CardMaker.WriteAsync(word, new ScriptedChoices(Json("how closely all the different parts inside of one single module belong together")), false, limit);
            var never = await CardMaker.WriteAsync(word, new ScriptedChoices(Json("7 parts of one module")), false, limit);
            var gone = await CardMaker.WriteAsync(word, new ScriptedChoices("!"), false, limit);
            var none = await CardMaker.WriteAsync(word, null, true, limit);
            var foreignHint = await CardMaker.WriteAsync(word, new ScriptedChoices(Json(good, "像胶水一样粘在一起")), true, limit);
            var both = await CardMaker.WriteAsync(pair, new ScriptedChoices(Json("inside / between")), true, limit);
            var half = await CardMaker.WriteAsync(pair, new ScriptedChoices(Json("all of the parts inside of one module / all of the modules between each other")), false, limit);
            // what 1.5B did, 12-24: the word again at the front of its line, and the sentence copied until it had to be cut
            var again = await CardMaker.WriteAsync(word, new ScriptedChoices(Json("Cohesion is " + good)), false, limit);
            var datagram = new CardWord("datagram", 3, "A datagram refers to a packet that is sent without setting up a connection and may never arrive.");
            var copied = await CardMaker.WriteAsync(datagram, new ScriptedChoices(Json("packet that is sent without setting up a connection and may never arrive")), false, limit);
            // the sentence's own words fit: no model for the line; it still gives the hint; a long sentence is its work
            var asked = new ScriptedChoices(Json(good, "like glue"));
            var fits = await CardMaker.CardAsync(word, asked, false, limit);
            var unasked = asked.Calls == 0;
            var hinted = await CardMaker.CardAsync(word, asked, true, limit);
            var written = await CardMaker.CardAsync(datagram, new ScriptedChoices(Json("sent without a connection, may not arrive")), false, limit);
            const string own = "how closely the parts of one module belong together";
            var chosen = unasked && fits is { Line: own, Hint: "", MadeBy: CardMaker.Program } && hinted is { Line: own, Hint: "like glue", MadeBy: CardMaker.Program }
                && written is { Line: "sent without a connection, may not arrive", MadeBy: "ollama:test:3b" };
            var stopped = false;
            using (var stop = new CancellationTokenSource())
            {
                stop.Cancel();
                try { await CardMaker.WriteAsync(word, new ScriptedChoices(Json(good)), false, limit, stop.Token); } catch (OperationCanceledException) { stopped = true; }
            }

            Console.WriteLine($"      {a} / {b.Line} / {length.Line} / {never} / {both.Line} / [{half.Line}] / stopped {stopped}");
            return a is { Line: good, Hint: "like glue", MadeBy: "ollama:test:3b" } && b.Line == good && twice.Calls == 2 && twice.Asked[1].Contains("\"7\"", StringComparison.Ordinal)
                && length.Line.EndsWith('…') && length.Line.Length <= CardMaker.EnLine && length.MadeBy == "ollama:test:3b"
                && new[] { never, gone, none }.All(l => l is { Line: "how closely the parts of one module belong together", Hint: "", MadeBy: CardMaker.Program })
                && foreignHint is { Line: good, Hint: "" } && both is { Line: "inside / between", Hint: "" } && half is { Line: "", MadeBy: CardMaker.Program }
                && again.Line == good && copied.MadeBy == CardMaker.Program && copied.Line.StartsWith("a packet that is sent", StringComparison.Ordinal) && chosen && stopped;
        });

        await Check("quick cards: kept once per word, changed, marked and removed with the document; an older data folder gets the table (R6-R8)", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "cards-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(own);
            try
            {
                var db = Path.Combine(own, "c.db");
                _ = new SqliteStudyLog(db);
                ExecSql(db, "DROP TABLE cards;");
                var log = new SqliteStudyLog(db);
                log.Opened("a.pdf", "A", 5);
                var untouched = log.Forget("a.pdf"); // without the table too
                log.Opened("a.pdf", "A", 5);
                var store = new CardStore(db);
                var line = new CardLine("one line", "a hint", "ollama:test:3b");
                var first = store.Add("a.pdf", "one", "A", new CardWord("Use case", 3, "A use case is a sequence."), line);
                var again = store.Add("a.pdf", "one", "A", new CardWord("use cases", 4, "Use cases are useful."), line);
                var pair = store.Add("a.pdf", "one", "A", new CardWord("include", 2, "Include is one.", "extend", 5, "Extend is another."), line with { Line = "" });
                var turned = store.Add("a.pdf", "one", "A", new CardWord("extend", 5, "Extend is another.", "include", 2, "Include is one."), line);
                store.Add("b.pdf", "two", "B", new CardWord("Use case", 1, "A use case is a sequence."), line);
                var edited = store.Edit(first!.Id, " my words ", "") && store.SetState(first.Id, CardStates.Again);
                var list = store.List("a.pdf");
                var moved = store.List("elsewhere.pdf", "one").Count;
                var deleted = store.Delete(pair!.Id) && !store.Delete(pair.Id);
                log.Forget("a.pdf");
                Console.WriteLine($"      {list.Count} cards, {string.Join(" / ", list.Select(c => c.Word.Front + " p" + c.Page))}; moved {moved}, left {store.All().Count}");
                return Task.FromResult(untouched && again is null && turned is null && edited && deleted && moved == 2 && store.All() is [{ Path: "b.pdf" }]
                    && list is [{ PairOf: "extend", PairPage: 5, PairQuote: "Extend is another.", State: CardStates.New }, { Line: "my words", Hint: "", Edited: true, State: CardStates.Again, Page: 3 }]);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
