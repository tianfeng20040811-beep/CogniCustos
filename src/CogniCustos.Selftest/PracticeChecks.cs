using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 47, 3-1: practice questions, the rounds and their numbers.</summary>
internal static partial class Program
{
    private const string PracticePageEn = """
        Lecture 3   Modularity
        Cohesion refers to how closely the parts of one module belong together.
        Coupling is defined as the degree to which one module depends on
        another, and good design keeps it low.
        The Unified Modeling Language (UML) was adopted as a standard by the Object
        Management Group after three years of work.
        A modern compiler can check about 40% of these rules without running the program.
        The process of removing duplicate data is called normalisation.
        Contents ........................ 12
        What is the difference between cohesion and coupling?
        Read this at home.
        See https://example.org/uml for more about the standard and its history.
        """;

    private const string PracticePageZh = """
        第三章　模块化
        所谓内聚，就是一个模块内部各部分联系的紧密程度。
        耦合是指模块之间互相依赖的程度，好的设计让它尽量低，这样改一个模块的时候
        不会牵动别的模块。
        需求评审一般分成 5 个阶段，每个阶段都要有书面记录。
        把重复的数据去掉的过程称为规范化。
        目录…………………… 3
        这一章讲什么？
        """;

    private sealed class ScriptedChoices(params string[] replies) : IConstrainedModelProvider
    {
        public int Calls;
        public List<string> Asked { get; } = [];
        public string Id => "ollama:test:3b";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult(string.Empty);
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            Asked.Add(user);
            var reply = replies[Math.Min(Calls++, replies.Length - 1)];
            return reply == "!" ? throw new InvalidOperationException("the model is gone") : Task.FromResult(reply);
        }
    }

    private static async Task PracticeChecks()
    {
        await Check("practice: the sentences and answers of an English and a Chinese page (R1 to R4)", () =>
        {
            static string Show(string page) => string.Join("\n", PracticeMaker.Sources(page).Select(s => $"{s.From} {s.Answer} | {PracticeMaker.Gap(s.Quote, s.Answer)}"));
            var en = Show(PracticePageEn);
            var zh = Show(PracticePageZh);
            const string wantEn = """
                Definition Cohesion | ____ refers to how closely the parts of one module belong together.
                Definition Coupling | ____ is defined as the degree to which one module depends on another, and good design keeps it low.
                ShortForm Unified Modeling Language | The ____ (____) was adopted as a standard by the Object Management Group after three years of work.
                Number 40 | A modern compiler can check about ____% of these rules without running the program.
                Definition normalisation | The process of removing duplicate data is called ____.
                """;
            const string wantZh = """
                Definition 内聚 | 所谓____，就是一个模块内部各部分联系的紧密程度。
                Definition 耦合 | ____是指模块之间互相依赖的程度，好的设计让它尽量低，这样改一个模块的时候不会牵动别的模块。
                Number 5 | 需求评审一般分成 ____ 个阶段，每个阶段都要有书面记录。
                Definition 规范化 | 把重复的数据去掉的过程称为____。
                """;
            var ok = en == wantEn.Replace("\r\n", "\n") && zh == wantZh.Replace("\r\n", "\n");
            if (!ok) Console.WriteLine(en + "\n---\n" + zh);
            return Task.FromResult(ok);
        });

        await Check("practice: the term a sentence opens with and explains (R3); what is said about the course is not asked", () =>
        {
            (string Sentence, string? Term)[] table =
            [
                ("A deadlock is a situation in which two processes wait for each other.", "deadlock"), ("A page fault occurs when a page is not in main memory.", "page fault"),
                ("The page table maps each virtual page to a frame.", "page table"), ("A process control block stores the state of one process.", "process control block"),
                ("The translation lookaside buffer (TLB) is a small cache for the page table.", "translation lookaside buffer"), ("Starvation occurs when a process never gets the CPU.", "Starvation"),
                ("Virtual memory lets a program use more memory than there is.", "Virtual memory"), ("Refactoring improves the structure of code and keeps what it does.", "Refactoring"),
                ("Shortest job first gives the minimum average waiting time.", "Shortest job first"), ("The stack holds the return address of each call.", null), ("Paging splits memory into parts of one size.", "Paging"),
                ("Black-box testing derives test cases from the requirements.", "Black-box testing"), ("McCabe's cyclomatic complexity counts the paths through a program.", "cyclomatic complexity"),
                ("The Banker's algorithm avoids deadlock by looking ahead.", "Banker's algorithm"), ("Tom is a student who works in the library.", null), ("Peter Denning gives a talk about memory every year.", null), ("The system is a set of parts that work together.", null),
                ("This is a method that every student should know.", null), ("Most systems are a mix of old and new parts.", null), ("The project is a group task for the whole term.", null),
                ("When a process starts it is given a time slice.", null), ("Users give each other access to their files.", null), ("The report describes the design of the system.", null),
                ("The negative feedback greatly reduces the gain of the circuit.", "negative feedback"), ("Demand and supply meet at one price in a free market.", null), ("缓存通常是一种小而快的存储器。", "缓存"),
                ("索引是一种能加快查找的数据结构。", "索引"), ("主键用来唯一标识表里的每一行。", "主键"), ("聚集索引决定了数据在磁盘上的存放顺序。", "聚集索引"), ("事务是一组要么全部执行、要么全部不执行的操作。", "事务"),
                ("这是一种很常见的做法。", null), ("程序是一组指令。", null), ("如果是一个空表，就直接返回。", null), ("老师决定了每组的题目。", null), ("它用来保存中间结果。", null),
            ];
            var wrong = table.Where(t => PracticeMaker.Subject(t.Sentence) != t.Term).Select(t => $"\"{t.Sentence}\": {PracticeMaker.Subject(t.Sentence) ?? "none"}, not {t.Term ?? "none"}").ToList();
            // a single word after "the" is a term when the page is about it
            if (PracticeMaker.Subject("The stack holds the return address of each call.", ["the stack"]) != "stack") wrong.Add("a word of the heading");
            const string page = "Stacks\nThe group project counts for 40% of the final grade, and the report is due in week 12.\nPlease read chapter 8 of the textbook before the tutorial on Friday.\n"
                                + "Round robin gives each process a time slice of 10 to 100 milliseconds in turn.\nMost operating systems, including Windows and Linux, ignore deadlock because it is rare.\n"
                                + "The least recently used (LRU) policy replaces the page that has not been used for the longest time.\n作业调度决定了哪个作业先进入内存，进了内存才轮到进程调度。";
            var asked = string.Join(", ", PracticeMaker.Sources(page).Select(s => s.Answer));
            if (asked != "Round robin, least recently used, 作业调度") wrong.Add("the page asks for: " + asked);
            // unseen articles, 12-24: an aside in brackets, a part of a longer name, a range of years, a helper word on the term
            const string asides = "In 1964 the company announced the IBM System/360 for customers of every size.\nSuch cells may be the oldest on Earth (see Purple Earth hypothesis) and are still studied.\n"
                                  + "1946年至1947年间，丹齐格独立开发了通用的线性规划方法。\n机会成本必须是指放弃的机会中收益最高的那个项目。\n";
            asked = string.Join(", ", PracticeMaker.Sources(asides).Select(s => s.Answer));
            if (asked != "机会成本") wrong.Add("the asides ask for: " + asked);
            const string leaning = "This is called thrashing, and the computer does almost no work.\nThese are called tripolar mitosis and multipolar mitosis, respectively.\n它也被称为抖动，这时候机器几乎不做事。\n"
                                   + "Around the same time Gene Amdahl, Elaine M. McGraw and Arthur Samuel implemented hashing for the machine.\nThe common measure of inflation is the change in a price index over one year.\n"
                                   + "简单来说长鞭效应就是指需求的变动沿着供应链一级一级放大。\n";
            asked = string.Join(", ", PracticeMaker.Sources(leaning).Select(s => s.Answer));
            if (asked != "Gene Amdahl, 长鞭效应") wrong.Add("the leaning sentences ask for: " + asked);
            const string history = "The first of these concepts was provided by the French chemist Antoine Lavoisier around that time.\nOpen addressing was first described by Andrey Ershov in a report on compilers.\n"
                                   + "The first published work on chaining is credited to Arnold Dumey, an engineer.\n1947年，丹齐格发明了单纯形法，能解决大多数线性规划问题。\n1980年代，家用电脑开始普及，价格一年比一年低。\n"
                                   + "20世纪30年代末期，苏联数学家开展了线性规划的应用研究。\n没有分开以前，这一对细丝并不能称为“染色体”，要等到后期才行。\n培养箱里的细胞大约每过20小时就会分裂一次。\n"
                                   + "通货膨胀用物价指数来衡量，最常用的是消费者物价指数（CPI），每个月公布一次。\n";
            asked = string.Join(", ", PracticeMaker.Sources(history).Select(s => s.Answer));
            if (asked != "Andrey Ershov, 20, 消费者物价指数") wrong.Add("the page of history asks for: " + asked);
            // a number in the middle of a Chinese sentence counts as well; a term explained by itself, the end of a range and what something may be called are not asked
            const string middle = "The term photosynthesis usually refers to oxygenic photosynthesis, which releases oxygen from water.\nThe plates typically move from zero to 10 cm in a year, some of them faster.\n"
                                  + "考虑到任何产品都可以被称为“存在缺陷”的产品，这个概念并不确定。\n每个数据页有8KB，前96个字节用来放页头里的信息。\n一个表最多只能有1个聚集索引，因为数据只能按一种次序存放。\n";
            asked = string.Join(", ", PracticeMaker.Sources(middle).Select(s => s.Answer));
            if (asked != "8, 1") wrong.Add("the numbers in the middle ask for: " + asked);
            const string pairs = "几乎所有的管理系统都配备了一个开放式数据库连接（ODBC）驱动程序，方便互相集成。\n有些细胞里丙酮酸会转化为乙醇和二氧化碳（CO2），这叫酒精发酵。\n"
                                 + "关系数据库管理系统（RDBMS）按表来存放数据，表和表之间用键连接。\n商品的生产量依据利润最大化条件决定，它在短期里往往是固定的。\n程序本身只是指令和数据的描述，进程才是真正在执行的那一个。\n"
                                 + "Early papers on search trees are by P.F. Windley, Andrew Donald Booth, and later Thomas Hibbard.\n";
            asked = string.Join(", ", PracticeMaker.Sources(pairs).Select(s => s.Answer));
            if (asked != "关系数据库管理系统, 程序, Andrew Donald Booth") wrong.Add("the pairs ask for: " + asked);
            const string cuts = "混凝土广泛使用于房屋、桥梁、公路和水坝等各种构造物。\n有多种纤维被用于分散配筋的纤维混凝土里面。\n弹簧系统这可以用来做测量实验，给出任意力的测量值。\n"
                                + "市场营销（英语：Marketing，台湾称为行销）研究怎样把东西卖给需要的人。\n心脏舒张的时候压力最低，这时的读数称为血液低压或舒张压。\n";
            asked = string.Join(", ", PracticeMaker.Sources(cuts).Select(s => s.Answer));
            if (asked != "") wrong.Add("the cut words ask for: " + asked);
            const string numbers = "参考民法第154条第1项，要约人因要约而受拘束，不能随便反悔。\n据估计，地球上细菌的总数约有5×1030个，比别的生物都多。\n微软的.NET Framework里也带着多种默认的数据结构可以用。\n"
                                   + "后来，Datapoint Corporation的约翰·墨菲开发了第一个令牌传递网络。\n";
            asked = string.Join(", ", PracticeMaker.Sources(numbers).Select(s => s.Answer));
            if (asked != "Datapoint Corporation") wrong.Add("the article numbers ask for: " + asked);
            const string titles = "The first known mention of a mix has been attributed to a Professor of Marketing at a business school.\nPreference is measured by any one of the concerns mentioned above, depending on the user.\n"
                                  + "冯特是历史上第一个把自己称为心理学家的人，他建了第一间实验室。\n";
            asked = string.Join(", ", PracticeMaker.Sources(titles).Select(s => s.Answer));
            if (asked != "") wrong.Add("the titles ask for: " + asked);
            const string rome = "公元前509年，罗马共和国成立，国王被赶下了台。\n国王起初主要负责重大的宗教职责，代表社群与众神沟通。\n习惯法只适用于罗马公民，因此也称为市民法。\nEric Rasmusen refers to these four essential elements by a short name of four letters.\n";
            asked = string.Join(", ", PracticeMaker.Sources(rome).Select(s => s.Answer));
            if (asked != "市民法") wrong.Add("the page about Rome asks for: " + asked);
            // the evaluation lecture ABC123_L3: "last-in" is not "the last one", an operation is a term, a person is none
            const string stack = "A stack is a last-in, first-out (LIFO) data structure.\nPush adds an item to the top; pop removes the top item.\nPeek returns the top item without removing it, as push and peek leave the rest alone.\n"
                                 + "Breadth-first search uses a queue to visit nodes level by level.\nMaria adds a second example of her own at the end of the page.\n";
            asked = string.Join(", ", PracticeMaker.Sources(stack).Select(s => s.Answer));
            if (asked != "stack, Push, Peek, Breadth-first search") wrong.Add("the page about stacks asks for: " + asked);
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("practice: length, end mark, headings, contents lines and addresses (R2); one answer once a page (R4); a marked sentence stays out (R14)", () =>
        {
            var problems = new List<string>();
            void Want(bool ok, string what) { if (!ok) problems.Add(what); }
            Want(!PracticeMaker.IsUsable("A stack is a list read from one end."), "36 characters pass");
            Want(PracticeMaker.IsUsable("A stack is defined as a list that is read from one end."), "a plain sentence does not pass");
            Want(!PracticeMaker.IsUsable("A stack is defined as a list that is read from one end"), "no end mark passes");
            Want(!PracticeMaker.IsUsable("What is a stack, and why would a program read a list from one end?"), "a question passes");
            Want(!PracticeMaker.IsUsable("A stack is defined as " + new string('x', 210) + "."), "over 220 characters pass");
            Want(PracticeMaker.IsUsable("栈是指先进后出的线性表，只从一头读。") && !PracticeMaker.IsUsable("栈是先进后出的表。"), "the Chinese length");
            Want(!PracticeMaker.IsUsable("1.2 Stacks and queues .......................... 14."), "a contents line passes");
            const string twice = "Cohesion refers to how closely the parts of a module belong together. In short, cohesion refers to how well one module does one job for the program.";
            Want(PracticeMaker.Sources(twice).Count == 1, "one answer is asked twice on a page");
            Want(PracticeMaker.Sources(PracticePageEn, skip: s => s.StartsWith("Cohesion", StringComparison.Ordinal)).All(s => s.Answer != "Cohesion"), "a sentence left out is used");
            var bank = PracticeMaker.Sources("The scheduler keeps every waiting process in a ready queue until a core is free. Each time slice lasts a moment and then the next one runs.", ["ready queue", "time slices"]);
            Want(bank is [{ Answer: "ready queue", From: PracticeAnswerFrom.TermBank }, { Answer: "time slice", From: PracticeAnswerFrom.TermBank }], "the term book's words: " + string.Join(", ", bank.Select(b => b.Answer)));
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("practice: what counts as the right word typed in (R13)", () =>
        {
            const string uml = "The Unified Modeling Language (UML) was adopted as a standard after three years of work.";
            (string Given, string Answer, string Quote, bool Right)[] table =
            [
                (" cohesion. ", "Cohesion", "Cohesion refers to …", true), ("ＣＯＨＥＳＩＯＮ", "Cohesion", "", true), ("the use cases", "use case", "", true), ("use-case", "use case", "", true),
                ("normalization", "normalisation", "", true), ("behavior", "behaviours", "", true), ("UML", "Unified Modeling Language", uml, true), ("unified modelling language", "UML", uml, true),
                ("UML", "Unified Modeling Language", "The Unified Modeling Language was adopted.", false), ("内聚", "内聚", "", true), ("「内聚」", "内聚", "", true), ("内 聚", "耦合", "", false),
                ("40", "40", "about 40% of these rules", true), ("40%", "40", "about 40% of these rules", true), ("４０", "40", "about 40% of", true), ("40 marks", "40", "about 40% of these rules", false), ("41", "40", "", false),
                ("1200", "1,200", "about 1,200 users", true), ("4", "40", "", false), ("coupling", "cohesion", "", false), ("", "cohesion", "", false), ("  ", "cohesion", "", false), ("C", "C#", "", false), ("c#", "C#", "", true),
                ("cohesion and coupling", "cohesion", "", false),
            ];
            var wrong = table.Where(t => PracticeMaker.IsRight(t.Given, t.Answer, t.Quote) != t.Right).Select(t => $"\"{t.Given}\" for \"{t.Answer}\": should be {t.Right}").ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("practice: a multiple-choice question is checked before it is asked (R7)", () =>
        {
            var source = new PracticeSource("The Unified Modeling Language (UML) was adopted as a standard by the Object Management Group.", "Unified Modeling Language", PracticeAnswerFrom.Name);
            const string good = "Which notation was adopted as a standard by this group?";
            (string Question, string[] Wrong, bool Fine)[] table =
            [
                (good, ["Entity Relationship Model", "Data Flow Diagram", "Business Process Notation"], true),
                ("Which group adopted the unified modelling language as a standard?", ["A", "B", "C"], false), ("What does UML stand for in this lecture?", ["A", "B", "C"], false), ("", ["A", "B", "C"], false),
                ("这个小组采用了哪一种表示法作为标准？", ["A", "B", "C"], false), (good, ["Data Flow Diagram", "data flow diagrams", "Flowchart"], false), (good, ["UML", "Flowchart", "Petri Net"], false),
                (good, ["Unified Modelling Languages", "Flowchart", "Petri Net"], false), (good, ["Object Management Group", "Flowchart", "Petri Net"], false), (good, ["All of the above", "Flowchart", "Petri Net"], false),
                (good, ["None of these", "Flowchart", "Petri Net"], false), (good, ["Flowchart", "Petri Net"], false), (good, ["Flowchart", "", "Petri Net"], false), (good, [new string('x', 80), "Flowchart", "Petri Net"], false),
            ];
            var wrong = table.Where(t => PracticeMaker.ChoiceProblem(source, t.Question, t.Wrong) is null != t.Fine)
                .Select(t => $"{t.Question} [{string.Join(" | ", t.Wrong)}]: {PracticeMaker.ChoiceProblem(source, t.Question, t.Wrong) ?? "passes"}").ToList();
            var zh = new PracticeSource("所谓内聚，就是一个模块内部各部分联系的紧密程度。", "内聚", PracticeAnswerFrom.Definition);
            if (PracticeMaker.ChoiceProblem(zh, "模块内部各部分联系的紧密程度叫什么？", ["继承", "多态", "复用"]) is { } p1) wrong.Add("zh good: " + p1);
            if (PracticeMaker.ChoiceProblem(zh, "模块内部各部分联系的紧密程度叫什么？", ["继承", "多态", "以上都不对"]) is null) wrong.Add("zh: 以上都不对 passes");
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("practice: a bad try is asked once more with the reason, then it is a fill-in; so is a model that fails or is missing (R7)", async () =>
        {
            var source = new PracticeSource("Cohesion refers to how closely the parts of one module belong together.", "Cohesion", PracticeAnswerFrom.Definition);
            const string good = """{"question": "What is the name for how closely the parts of one module belong together?", "wrong": ["Inheritance", "Polymorphism", "Abstraction"]}""";
            const string bad = """{"question": "What does cohesion mean in this lecture?", "wrong": ["Inheritance", "Polymorphism", "Abstraction"]}""";
            var limit = TimeSpan.FromSeconds(5);
            var first = new ScriptedChoices(good);
            var a = await PracticeMaker.MakeAsync(3, source, first, new Random(1), limit);
            var second = new ScriptedChoices(bad, good);
            var b = await PracticeMaker.MakeAsync(3, source, second, new Random(1), limit);
            var never = new ScriptedChoices(bad);
            var c = await PracticeMaker.MakeAsync(3, source, never, new Random(1), limit);
            var gone = await PracticeMaker.MakeAsync(3, source, new ScriptedChoices("!"), new Random(1), limit);
            var garbage = await PracticeMaker.MakeAsync(3, source, new ScriptedChoices("not json"), new Random(1), limit);
            var none = await PracticeMaker.MakeAsync(3, source, null, new Random(1), limit);
            var places = Enumerable.Range(1, 40).Select(i => PracticeMaker.Choice(3, source, "q", ["x", "y", "z"], "m", new Random(i)).Options.ToList().IndexOf("Cohesion")).Distinct().Count();
            var ok = a is { Kind: PracticeKinds.Choice, Options.Count: 4, MadeBy: "ollama:test:3b" } && a.Options.Contains("Cohesion") && first.Calls == 1 && !first.Asked[0].Contains("last try", StringComparison.Ordinal)
                     && b.Kind == PracticeKinds.Choice && second.Calls == 2 && second.Asked[1].Contains("gives the answer", StringComparison.Ordinal)
                     && never.Calls == 2 && new[] { c, gone, garbage, none }.All(q => q is { Kind: PracticeKinds.FillIn, Options.Count: 0, MadeBy: "program", Page: 3 } && q.Question.StartsWith("____ refers", StringComparison.Ordinal))
                     && places == 4;
            return ok;
        });

        await Check("practice: a round takes five from the chosen pages evenly, last round's wrong ones first, then new sentences, then the other kind (R9, R10, R14)", () =>
        {
            static string Page(string topic, int sentences) => string.Join("\n", Enumerable.Range(1, sentences).Select(i => $"{topic} idea{(char)('a' + i)} refers to the part of the lecture about step {i} of the method."));
            var problems = new List<string>();
            void Want(bool ok, string what) { if (!ok) problems.Add(what); }
            var pages = new[] { (4, Page("First", 6)), (7, Page("Second", 6)), (9, Page("Third", 1)) };
            var plan = PracticeRound.Plan(pages, [], canChoose: true, new Random(3));
            Want(plan.Slots.Count == 5 && plan.ThinPages.SequenceEqual([9]), $"{plan.Slots.Count} questions, thin pages {string.Join(",", plan.ThinPages)}");
            Want(plan.Slots.Count(s => s.Page == 4) is 2 or 3 && plan.Slots.Count(s => s.Page == 7) is 2 or 3, "not spread evenly");
            Want(plan.Slots.Count(s => s.Kind == PracticeKinds.Choice) == 3, "not three multiple-choice questions");
            Want(plan.Slots.Select(s => s.Source.Quote).Distinct().Count() == 5, "a sentence is asked twice in a round");
            Want(PracticeRound.Plan(pages, [], canChoose: false, new Random(3)).Slots.All(s => s.Kind == PracticeKinds.FillIn), "without a model: not all fill-in");

            PracticeItem Item(long id, PracticeSlot s, bool right, bool own = false, bool bad = false) =>
                new(id, 1, s.Page, s.Kind, "q", [], s.Source.Answer, s.Source.Quote, "x", right, own, bad, 10, "program");
            PracticeRoundRecord Round(long id, params PracticeItem[] items) => new(id, "f", "s", "t", DateTimeOffset.Now, null, items);
            // the first round: two wrong, one the student called right, one marked as a bad question
            var one = Round(1, Item(1, plan.Slots[0], false), Item(2, plan.Slots[1], false), Item(3, plan.Slots[2], false, own: true), Item(4, plan.Slots[3], false, bad: true), Item(5, plan.Slots[4], true));
            var next = PracticeRound.Plan(pages, [one], canChoose: true, new Random(4));
            Want(next.Slots.Count == 5 && next.Slots.Take(2).All(s => s.Again) && next.Slots.Take(2).Select(s => s.Source.Quote).ToHashSet().SetEquals([plan.Slots[0].Source.Quote, plan.Slots[1].Source.Quote]), "last round's wrong ones do not come first");
            Want(next.Slots.Skip(2).All(s => !s.Again && plan.Slots.All(p => p.Source.Quote != s.Source.Quote)), "an old sentence comes before a new one");
            Want(next.Slots[0].Kind != plan.Slots[0].Kind, "the wrong one is asked in the same kind again");

            // everything asked once: then again in the other kind; the marked one never
            var small = new[] { (4, Page("First", 3)) };
            var all = PracticeRound.Plan(small, [], true, new Random(5));
            var asked = Round(1, Item(1, all.Slots[0], true), Item(2, all.Slots[1], true, bad: true), Item(3, all.Slots[2], true));
            var over = PracticeRound.Plan(small, [asked], true, new Random(6));
            Want(all.Slots.Count == 3 && over.Slots.Count == 2 && over.Slots.All(s => s.Source.Quote != all.Slots[1].Source.Quote)
                 && over.Slots.All(s => all.Slots.Single(b => b.Source.Quote == s.Source.Quote).Kind != s.Kind), "when the sentences run out");
            var manyWrong = Round(1, plan.Slots.Select((s, i) => Item(i + 1, s, false)).ToArray());
            Want(PracticeRound.Plan(pages, [manyWrong], true, new Random(7)).Slots.Count(s => s.Again) == 3, "more than three wrong ones come back");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("practice: rounds are kept as they are answered, with own calls, bad questions and times; an older version of the file has its own line; removing the document removes them (R12, R14, R15)", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "practice-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(own);
            try
            {
                var db = Path.Combine(own, "p.db");
                var store = new PracticeStore(db);
                var log = new SqliteStudyLog(db);
                log.Opened("a.pdf", "A", 9);
                static PracticeQuestion Q(int page, string answer) => new(page, PracticeKinds.Choice, "q " + answer, ["w1", answer, "w2", "w3"], answer, "The quote about " + answer + ".", "ollama:x");
                var problems = new List<string>();
                void Want(bool ok, string what) { if (!ok) problems.Add(what); }

                var i1 = store.Add(null, "a.pdf", "one", "A", Q(5, "alpha"), "alpha", true, 40);
                var i2 = store.Add(i1.Round, "a.pdf", "one", "A", Q(5, "beta"), "x", false, 4000);
                var i3 = store.Add(i1.Round, "a.pdf", "one", "A", Q(5, "gamma"), "y", false, 20);
                var i4 = store.Add(i1.Round, "a.pdf", "one", "A", Q(6, "delta"), "z", false, 20);
                store.SetOwnCall(i3.Id, true);
                store.SetBad(i4.Id, true);
                Want(!store.SetOwnCall(i1.Id, true), "a right answer can be called right");
                store.Finish(i1.Round);
                var second = store.Add(null, "a.pdf", "one", "A", Q(5, "beta"), "beta", true, 30);

                var again = new PracticeStore(db).Rounds("a.pdf", "one");
                Want(again.Count == 2 && again[0].FinishedAt is not null && again[1].FinishedAt is null && again[0].Items.Count == 4, "the rounds after a restart");
                Want(again[0].Items[0].Options.SequenceEqual(["w1", "alpha", "w2", "w3"]), "the order of the options is not kept");
                Want(again[0].Items[1].Seconds == 300, "a question left open counts longer than five minutes");
                var lines = PracticeRound.Lines(again, "one");
                Want(lines is [{ Page: 5, OldVersion: false, Rounds: [{ Right: 2, Asked: 3, Own: 1, Seconds: 360 }, { Right: 1, Asked: 1, Own: 0, Seconds: 30 }] }], "the numbers: " + string.Join("; ", lines.Select(l => $"{l.Page} {string.Join(",", l.Rounds)}")));

                store.Add(null, "a.pdf", "two", "A", Q(5, "alpha"), "alpha", true, 10);
                var both = PracticeRound.Lines(store.Rounds("a.pdf", "two"), "two");
                Want(both is [{ Page: 5, OldVersion: false, Rounds.Count: 1 }, { Page: 5, OldVersion: true, Rounds.Count: 2 }], "a changed file's older rounds are joined to the new ones");
                Want(PracticeRound.Lines(store.Rounds("a.pdf"), "").All(l => !l.OldVersion), "an unreadable file calls its rounds old");
                Want(store.Rounds("moved.pdf", "one").Count == 2 && store.Rounds("moved.pdf").Count == 0, "a moved file's rounds are not found by its content");

                store.Add(null, "b.pdf", "three", "B", Q(1, "alpha"), "alpha", true, 10);
                log.Forget("a.pdf");
                Want(store.Rounds("a.pdf", "one").Count == 0 && store.Rounds("b.pdf").Count == 1, "removing the document leaves its rounds, or takes another's");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return Task.FromResult(problems.Count == 0);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("practice: the letters a printed Chinese page names by their shape are read as the letters they are", () =>
        {
            // as Edge writes them: U+2F42 U+4EF6 (文件), U+2F00 (一), U+2F64 (用), U+2EC6 (角); a place in the text stays the same place
            const string printed = "\u2F42\u4EF6\u7CFB\u7EDF\u662F\u2F00\u79CD\u7BA1\u7406\u2F42\u4EF6\u7684\u8F6F\u4EF6\uFF0C\u2F64\u2F3E\u4ECE\u2EC6\u8272\u5F97\u5230\u6743\u9650\u3002";
            var plain = CogniCustos.Documents.RadicalLetters.Plain(printed);
            var every = string.Concat(Enumerable.Range(0x2F00, 214).Select(c => (char)c));
            const string same = "A page: 文件, ﬁle, Ω, ①, 用戶";
            return Task.FromResult(plain == "文件系统是一种管理文件的软件，用户从角色得到权限。" && plain.Length == printed.Length
                                   && CogniCustos.Documents.RadicalLetters.Plain(every).All(c => c is >= '\u4E00' and <= '\u9FFF')
                                   && CogniCustos.Documents.RadicalLetters.Plain(same) == same && PracticeMaker.Sources(plain).Any(s => s.Answer == "文件系统"));
        });

        await Check("practice: a data folder that passed step 25 while it was empty gets the tables when it is opened", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "practice-old-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(own);
            try
            {
                var db = Path.Combine(own, "p.db");
                _ = new SqliteStudyLog(db);
                ExecSql(db, "DROP TABLE practice_items; DROP TABLE practice_rounds;");
                var log = new SqliteStudyLog(db);
                log.Opened("a.pdf", "A", 3);
                var forgets = log.Forget("a.pdf"); // without the tables too
                return Task.FromResult(forgets && new PracticeStore(db).Rounds("a.pdf").Count == 0);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
