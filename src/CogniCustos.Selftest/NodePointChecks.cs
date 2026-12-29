using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 33, 7.1 item 1: the key points of a mind-map node, with a made-up model.</summary>
internal static partial class Program
{
    private sealed class NodeModel(string reply, TimeSpan? delay = null) : IModelProvider
    {
        public int Calls { get; private set; }
        public string LastUser { get; private set; } = string.Empty;
        public string Id => "builtin:node";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Calls++;
            LastUser = user;
            if (delay is { } wait) await Task.Delay(wait, ct);
            return reply;
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>A model that hands its answer over in pieces and then hangs, as a slow computer does at the limit.</summary>
    private sealed class GivesUpModel : IModelProvider
    {
        public string Id => "ollama:gives-up:3b";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => throw new TaskCanceledException("the model's own time limit");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private sealed class PiecesModel(params string?[] pieces) : IStreamingModelProvider
    {
        /// <summary>Stopped, it gives back what it had with no error, as LLamaSharp's own loop does.</summary>
        public bool EndsQuietly { get; init; }
        public int Calls { get; private set; }
        public string LastUser { get; private set; } = string.Empty;
        public string Id => "builtin:pieces";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => CompleteAsync(system, user, static _ => { }, ct);

        /// <summary>One reply a call; a null at the end of a reply's text means: hang there until stopped.</summary>
        public async Task<string> CompleteAsync(string system, string user, Action<string> onText, CancellationToken ct = default)
        {
            LastUser = user;
            var reply = pieces[Math.Min(Calls++, pieces.Length - 1)] ?? string.Empty;
            var whole = reply.TrimEnd('…');
            for (var k = 0; k < whole.Length; k += 7) onText(whole.Substring(k, Math.Min(7, whole.Length - k)));
            if (reply.EndsWith('…')) await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(EndsQuietly ? ConfigureAwaitOptions.SuppressThrowing : ConfigureAwaitOptions.None);
            return whole;
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private const string NodePage =
        "A stack keeps items in order. Push adds an item to the top. Pop removes the top item. The newest item leaves first.";

    private static async Task NodePointChecks()
    {
        var lecture = new DocLecture(new ModelRouter());
        var limit = TimeSpan.FromSeconds(15);

        await Check("node points: 3 points, one quote not on the page: 2 with a source first, 1 without (design 33, R15)", async () =>
        {
            var model = new NodeModel("{\"points\":[{\"text\":\"push 把新元素放在顶上\",\"quote\":\"Push adds an item to the top.\"}," +
                                      "{\"text\":\"栈有大小上限\",\"quote\":\"A stack has a fixed size.\"}," +
                                      "{\"text\":\"最新的 item 先出去\",\"quote\":\"The newest item leaves first.\"}]}");
            var run = await lecture.NodePointsAsync("ABC123_L3.pdf", 2, "Stacks › Push", NodePage, "", model, limit);
            return run.Status == NodePointsStatus.Ok && run.Points.Count == 3 && run.Points.Count(p => p.Found) == 2
                   && run.Points[2] is { Found: false, Text: "栈有大小上限", Possible: false } && run.Calls == 1;
        });

        await Check("node points: a point in another language is a source only when its numbers and names are in that sentence, else a possible one, which comes after the sources; one whose quote is not on the page is neither (design 43, R9)", async () =>
        {
            const string page = "Push adds an item to the top. A hash table keeps its load factor below 75 percent. The newest item leaves first.";
            var model = new NodeModel("{\"points\":[{\"text\":\"新元素放在顶上\",\"quote\":\"Push adds an item to the top.\"}," +
                                      "{\"text\":\"栈有大小上限\",\"quote\":\"A stack has a fixed size.\"}," +
                                      "{\"text\":\"装填因子（load factor）低于 80%\",\"quote\":\"A hash table keeps its load factor below 75 percent.\"}," +
                                      "{\"text\":\"装填因子（load factor）低于 75%\",\"quote\":\"A hash table keeps its load factor below 75 percent.\"}]}");
            var run = await lecture.NodePointsAsync("ABC123_L3.pdf", 2, "Stacks › Push", page, "", model, limit);
            var got = string.Join(" | ", run.Points.Select(p => $"{p.Text} {(p.Found ? "source" : p.Possible ? "possible" : "none")}"));
            Console.WriteLine("      " + got);
            return got == "装填因子（load factor）低于 75% source | 新元素放在顶上 possible | 装填因子（load factor）低于 80% possible | 栈有大小上限 none";
        });

        await Check("node points: 6 points keep 4; an empty array is K4; no text means no call (design 33, R13/R14)", async () =>
        {
            var six = new NodeModel("{\"points\":[" + string.Join(",", Enumerable.Range(1, 6).Select(i => $"{{\"text\":\"第 {i} 个元素放在最上面\",\"quote\":\"\"}}")) + "]}");
            var many = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", six, limit);
            var empty = new NodeModel("{\"points\":[]}");
            var none = await lecture.NodePointsAsync("a.pdf", 2, "Trees", NodePage, "", empty, limit);
            var blank = new NodeModel("{\"points\":[{\"text\":\"x\",\"quote\":\"\"}]}");
            var noText = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", "", "", blank, limit);
            return many.Points.Count == 4 && none.Status == NodePointsStatus.Empty && empty.Calls == 1 && noText.Status == NodePointsStatus.Empty && blank.Calls == 0;
        });

        await Check("node points: a model taking 20 s stops at the limit (design 33, R17)", async () =>
        {
            var slow = new NodeModel("{\"points\":[]}", TimeSpan.FromSeconds(20));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var run = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", slow, TimeSpan.FromMilliseconds(300));
            return run.Status == NodePointsStatus.TimedOut && watch.Elapsed < TimeSpan.FromSeconds(5);
        });

        await Check("node points: at the limit the points already whole are given, a half one is not; none whole is K5 alone (design 33, R17)", async () =>
        {
            const string two = "{\"points\":[{\"text\":\"push 把新元素放在顶上\",\"quote\":\"Push adds an item to the top.\"},{\"text\":\"栈有大小上限\",\"quote\":\"A stack has a fixed size.\"},";
            var some = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", new PiecesModel(two + "{\"text\":\"最新的先出去\",\"quo…"), TimeSpan.FromMilliseconds(300));
            var none = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", new PiecesModel("{\"points\":[{\"text\":\"新元素…"), TimeSpan.FromMilliseconds(300));
            var stopped = false;
            using var cancel = new CancellationTokenSource(200);
            try
            {
                await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", new PiecesModel(two + "…"), limit, cancel.Token);
            }
            catch (OperationCanceledException)
            {
                stopped = true; // the student's own cancel is not a time-out
            }

            var quiet = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", new PiecesModel(two + "…") { EndsQuietly = true }, TimeSpan.FromMilliseconds(300));
            return quiet is { Status: NodePointsStatus.TimedOut, Points.Count: 2 } && some.Status == NodePointsStatus.TimedOut && some.Points.Count == 2 && some.Points[0] is { Found: true, Text: "push 把新元素放在顶上" } && !some.Points[1].Found
                   && none.Status == NodePointsStatus.TimedOut && none.Points.Count == 0 && stopped;
        });

        await Check("node points and evidence: a model that gives up on its own time limit is a time-out, not a cancel (design 33, K5)", async () =>
        {
            var card = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", new GivesUpModel(), limit);
            var evidence = await lecture.EvidenceAsync(2, ["栈有大小上限"], NodePage, "", new GivesUpModel(), limit);
            return card is { Status: NodePointsStatus.TimedOut, Points.Count: 0 } && evidence.TimedOut;
        });

        await Check("node points: a second try for the language that the limit cuts keeps the first answer and says so (design 33, R16/R17)", async () =>
        {
            var before = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var model = new PiecesModel("{\"points\":[{\"text\":\"A new item goes on top\",\"quote\":\"Push adds an item to the top.\"}]}", "{\"points\":[{\"text\":\"新…");
                var run = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", model, DocLecture.NodeLanguageRetryNeeds + TimeSpan.FromMilliseconds(300));
                return model.Calls == 2 && run is { Status: NodePointsStatus.Ok, LanguageOff: true, Points: [{ Text: "A new item goes on top" }] };
            }
            finally
            {
                PromptLanguage.Set(before);
            }
        });

        await Check("evidence: at the limit the points already answered count, the others are not looked up (design 27, R28, 7.1 item 5)", async () =>
        {
            var model = new PiecesModel("{\"evidence\":[{\"i\":1,\"quote\":\"Push adds an item to the top.\"},{\"i\":2,\"quote\":\"A stack has a fixed size.\"},{\"i\":3,\"quo…");
            var run = await lecture.EvidenceAsync(2, ["A new item goes on top", "A stack is limited in size", "The latest one is out first"], NodePage, "", model, TimeSpan.FromMilliseconds(300));
            // a model that ends quietly at the limit: the unanswered point must not read "not found"
            var quiet = await lecture.EvidenceAsync(2, ["A new item goes on top", "The latest one is out first"], NodePage, "",
                new PiecesModel("{\"evidence\":[{\"i\":1,\"quote\":\"Push adds an item to the top.\"},…") { EndsQuietly = true }, TimeSpan.FromMilliseconds(300));
            return quiet is { TimedOut: true, Found: 1, NotLookedUp: 1 }
                   && run is { TimedOut: true, Outcome: EvidenceOutcome.Partial, Found: 1, NotLookedUp: 1 }
                   && run.Points.Select(p => p.State).SequenceEqual([EvidenceState.Found, EvidenceState.NotFound, EvidenceState.NotAsked]);
        });

        await Check("node points 12-24 (real window): the card is asked for in the map's language, whatever the interface; without one, in the interface's", async () =>
        {
            var before = PromptLanguage.Code;
            try
            {
                var asked = new List<string>();
                async Task<NodePointsRun> Run(string code, string? language, string point)
                {
                    PromptLanguage.Set(code);
                    var model = new PiecesModel("{\"points\":[{\"text\":\"" + point + "\",\"quote\":\"Push adds an item to the top.\"}]}");
                    var run = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", model, TimeSpan.FromSeconds(7), language: language);
                    asked.Add(model.LastUser);
                    return run;
                }

                var english = await Run("zh", "en", "A new item goes on top");
                var chinese = await Run("en", "zh", "新元素放在最上面");
                var plain = await Run("zh", "", "新元素放在最上面");
                var off = await Run("zh", "en", "新元素放在最上面");
                return !english.LanguageOff && !chinese.LanguageOff && !plain.LanguageOff && off.LanguageOff
                       && asked[0] == asked[3] && asked[1] == asked[2] && asked[0] != asked[1];
            }
            finally
            {
                PromptLanguage.Set(before);
            }
        });

        await Check("node points: a point says something, a name does not (12-24, F25)", () =>
        {
            string[] names = ["节点入队", "节点出队", "节点顺序", "队列的基本操作", "先进先出原则", "时间复杂度", "有向图", "功能需求", "不同的排序方法", "数据库规范化的三个主要目的", "入队和出队操作",
                "队列操作：入队", "一句完整的话", "Enqueue", "Node enqueue", "Order of the nodes", "Types of stacks in the memory", "a whole sentence", "Operasi baris gilir", "支持向量机", "返回值类型", "size_t stacksize; 线程栈的大小",
                "What is computer security?", "如何描述访问的存储单元？", "This is done in two ways:", "满足下面三个条件：", "<property name=\"name\" column=\"fooname\" />", "tx = session.beginTransaction(); session.update(honey);", "flag[0] = true;",
                "进入临界区：flag[turn] = true; turn = (turn + 1) % N;", "Public key cryptography works if…", "The operating system provides", "2.1 进程管理系统调用", "避免部分依赖", "接收方如何确认数据是否收到", "为什么要用管道", "线程栈的大小是栈的大小。", "覆盖技术的不足", "响应方式 异步",
                "Operating systems concepts", "System calls table", "Process states diagram", "Data structures course", "Memory addresses translation", "Stack use cases", "Access rights matrix", "Requirements of the system",
                "数据发送过程", "消息传递机制", "进程请求资源的过程", "线程共享内存", "存储转发延迟", "缓冲区管理策略", "数据库访问控制", "节点连接方式", "发送确认", "接收方确认机制", "资源请求算法", "内存访问权限", "要解决的问题", "可能的解决方法", "进程 P0 进入临界区的条件是"];
            string[] says = ["入队时把新节点放在队尾。", "栈有大小上限", "最新的先出去", "新元素放在最上面", "队列先进先出", "时间复杂度为 O(n)", "入队：在队尾加一个节点", "front == rear 时队列为空", "酶能加快化学反应的速度",
                "删除从队头进行", "Stacks are LIFO", "Push adds an item to the top", "A new item goes on top", "Enqueue: adds a node at the rear", "Use a stack to undo the last step", "Item baharu diletakkan di atas dan tidak boleh dialih",
                "The newest item leaves first", "front = rear means empty", "Stop when i > n", "调度算法决定如何分配时间片", "第二范式避免每一列只依赖主键的一部分", "flag[0] = true 表示 P0 想进入临界区；", "Give every transaction a timestamp", "Pipelining minimizes delay", "TCP guarantees delivery in order", "Packets take different routes", "Receivers send an ACK", "2NF requires full dependency on the key", "Threads share the heap",
                "接收方发送 ACK", "接收方收到消息后发送确认", "发送方发送数据，接收方返回确认", "数据包走不同的路径", "每一列依赖整个主键", "两个站点同时发送和接收数据", "管道连接两个命令", "分组交换降低了延迟", "可能出现难以重现的错误", "0 容量：发送方必须等待接收方"];
            var wrong = names.Where(NodePointText.IsSentence).Concat(says.Where(s => !NodePointText.IsSentence(s))).ToList();
            if (wrong.Count > 0) Console.WriteLine("      " + string.Join(" | ", wrong));
            return Task.FromResult(wrong.Count == 0 && NodePointText.OneLine("\uFFFD 新元素放在\n栈的顶上，\n用 push 加") == "新元素放在栈的顶上，用 push 加" && NodePointText.OneLine("-1 means\nempty") == "-1 means empty"
                                   && NodePointText.About("线程", ["线程是一条执行流", "是线程内的指令执行", "线程有什么用？"], 4) is ["线程是一条执行流"]);
        });

        await Check("node points: names only are asked for once more, and then the page's own sentences are listed as what they are (12-24, F25)", async () =>
        {
            const string names = "{\"points\":[{\"text\":\"节点入队\",\"quote\":\"Push adds an item to the top.\"},{\"text\":\"节点顺序\",\"quote\":\"\"}]}";
            const string whole = "{\"points\":[{\"text\":\"新元素放在最上面\",\"quote\":\"Push adds an item to the top.\"},{\"text\":\"节点顺序\",\"quote\":\"\"}]}";
            var better = new RepliesModel(names, whole);
            var second = await lecture.NodePointsAsync("a.pdf", 2, "栈 › 入栈", NodePage, "", better, limit, language: "zh");
            var never = new RepliesModel(names);
            var named = await lecture.NodePointsAsync("a.pdf", 2, "栈 › 出栈（Pop）", NodePage, "", never, limit, language: "zh");
            var other = await lecture.NodePointsAsync("a.pdf", 2, "栈 › 入栈", NodePage, "", new RepliesModel(names), limit, language: "zh");
            var late = new RepliesModel(names);
            var once = await lecture.NodePointsAsync("a.pdf", 2, "Stacks › Pop", NodePage, "", late, TimeSpan.FromSeconds(7), language: "zh");
            var nothing = await lecture.NodePointsAsync("a.pdf", 2, "栈 › 应用", NodePage, "", new RepliesModel("{\"points\":[{\"text\":\"栈的应用\",\"quote\":\"\"}]}"), limit, language: "zh");
            return better.Users.Count == 2 && second is { Status: NodePointsStatus.Ok, Points: [{ Text: "新元素放在最上面", FromPage: false }] }
                   && better.Users[0].Contains("只讲「入栈」", StringComparison.Ordinal) && !better.Users[0].Contains("节点", StringComparison.Ordinal)
                   && !better.Users[0].Contains("上一次", StringComparison.Ordinal) && better.Users[1].Contains("上一次写的不能用", StringComparison.Ordinal)
                   && never.Users.Count == 2 && named is { Status: NodePointsStatus.Ok, LanguageOff: false, Points: [{ Text: "Pop removes the top item.", FromPage: true, Found: true }] }
                   && other.Points is [{ Text: "Push adds an item to the top.", FromPage: true }] // no word of the node is on the page: the sentence the model named
                   && late.Users.Count == 1 && once.Points is [{ Text: "Pop removes the top item.", FromPage: true }]
                   && nothing is { Status: NodePointsStatus.NoSentence, Points.Count: 0 };
        });

        await Check("node points: a plain list of sentences is read, each with the source after it; names in such a list are none (12-24, F25)", async () =>
        {
            var list = new RepliesModel("```json\n[\"新元素放在最上面。\",\"原文：Push adds an item to the top.\",\"入栈操作\"]\n``` [\"多余的\"]");
            var read = await lecture.NodePointsAsync("a.pdf", 2, "栈 › 入栈", NodePage, "", list, limit, language: "zh");
            var inside = new RepliesModel("{\"points\":[\"The newest item leaves first.\",\"1NF: '1 piece of data per cell'\"]}");
            var english = await lecture.NodePointsAsync("a.pdf", 2, "Stacks › Second rule", NodePage, "", inside, limit, language: "en");
            return list.Users.Count == 1 && read.Points is [{ Text: "新元素放在最上面。", Quote: "Push adds an item to the top.", Possible: true }]
                   && inside.Users.Count == 1 && english.Points is [{ Text: "The newest item leaves first.", Found: true }];
        });

        await Check("node points: a sentence under another heading of the row, a bare name of a variable and a line that has nothing to do with it are no sources (12-24, F25)", async () =>
        {
            const string page = "Flow Control\n• Half Duplex\n• Each station either sends or receives, not both\n• Can switch roles in next time period\n• Full Duplex\n• Stations both send and receive simultaneously\n"
                                + "1NF\n1 piece of data per cell\n2NF\nEvery column depends on whole primary key\n3NF\nNo column depends on anything but the primary key\nT1: update Hugh(!!!!!)";
            const string code = "线程控制块的字段说明，按声明的顺序列出\nsize_t stacksize; // 线程栈的大小\nstruct sched_param schedparam; // 线程的调度参数 优先级\n* [x] expand the image size generated earlier";
            async Task<string> Card(string node, string text, string language, params (string Text, string Quote)[] points)
            {
                var reply = System.Text.Json.JsonSerializer.Serialize(new { points = points.Select(p => new { text = p.Text, quote = p.Quote }) });
                var run = await lecture.NodePointsAsync("a.pdf", 2, node, text, "", new NodeModel(reply), limit, language: language);
                return string.Join(" | ", run.Points.Where(p => !p.FromPage).Select(p => $"{(p.Found ? "source" : p.Possible ? "possible" : "none")}: {p.Quote}"));
            }

            string[] got =
            [
                await Card("Flow Control › Full Duplex", page, "en", ("Stations can switch roles in the next period.", "Can switch roles in next time period"), ("Stations send and receive at the same time.", "Stations both send and receive simultaneously")),
                await Card("范式 › 第二范式", page, "zh", ("第二范式要求没有列依赖主键以外的东西", "2NF：No column depends on anything but the primary key."), ("第二范式要求每一列依赖整个主键", "2NF：Every column depends on the whole primary key.")),
                await Card("流量控制 › 全双工", page, "zh", ("全双工允许同时发送和接收数据", "• Stations both send and receive simultaneously")),
                await Card("Shell 中的管道 › 命令行脚本", "Shell中的管道\n只需使用一根竖线连接两个命令即可\n$ git clone the tutorial repository to this folder first", "zh", ("写脚本时使用竖线就能连接两个命令", "只需使用一根竖线连接两个命令即可\n$ git clone the tutorial repository to this folder first\n这一行页上没有")),
                await Card("锁 › 谓词锁", page, "zh", ("谓词锁通过设置变量来锁定数据", "T1: update Hugh(!!!!!)")),
                await Card("线程控制块 › 线程栈", code, "zh", ("线程栈的大小和位置由 schedparam 字段决定", "schedparam;"), ("线程栈的大小由 stacksize 字段决定", "stacksize;"), ("编写线程时可以简化操作", "expand the image size generated")),
            ];
            string[] want =
            [
                "source: Stations both send and receive simultaneously", "source: Every column depends on whole primary key",
                "possible: • Stations both send and receive simultaneously", "source: 只需使用一根竖线连接两个命令即可", "none: T1: update Hugh(!!!!!)",
                "source: size_t stacksize; // 线程栈的大小 | none: schedparam; | none: expand the image size generated",
            ];
            var wrong = got.Zip(want).Where(p => p.First != p.Second).Select(p => p.First).ToList();
            if (wrong.Count > 0) Console.WriteLine("      " + string.Join("\n      ", wrong));
            return wrong.Count == 0 && NodePointText.FirstSentence("进程先检查标志，再决定是否进入。如果有请求，则进入。") == "进程先检查标志，再决定是否进入。"
                   && NodePointText.FirstSentence("确认机制。接收方发送 ACK。") == "确认机制。接收方发送 ACK。" && NodePointText.FirstSentence("A lock is held. Then it is released.") == "A lock is held.";
        });

        await Check("node points: text in another form is asked for once more; a page that has the node's words is not said to have nothing (12-24, F25)", async () =>
        {
            const string strings = "新元素放在最上面。原文：Push adds an item to the top.";
            var form = new RepliesModel(strings, "{\"points\":[{\"text\":\"新元素放在最上面\",\"quote\":\"Push adds an item to the top.\"}]}");
            var second = await lecture.NodePointsAsync("a.pdf", 2, "栈 › 入栈", NodePage, "", form, limit, language: "zh");
            var never = await lecture.NodePointsAsync("a.pdf", 2, "栈 › 入栈", NodePage, "", new RepliesModel(strings), limit, language: "zh");
            var empty = new RepliesModel("{\"points\":[]}");
            var there = await lecture.NodePointsAsync("a.pdf", 2, "栈 › 出栈（Pop）", NodePage, "", empty, limit, language: "zh");
            var not = await lecture.NodePointsAsync("a.pdf", 2, "栈 › 入栈", NodePage, "", new RepliesModel("{\"points\":[]}"), limit, language: "zh");
            return form.Users.Count == 2 && second.Points is [{ Text: "新元素放在最上面", FromPage: false }] && never is { Status: NodePointsStatus.NoSentence, Points.Count: 0 }
                   && empty.Users.Count == 1 && there is { Status: NodePointsStatus.Ok, Points: [{ Text: "Pop removes the top item.", FromPage: true }] }
                   && not is { Status: NodePointsStatus.Empty, Points.Count: 0 };
        });

        await Check("node points: a quote in the point's own language is a source only when it bears the point out, a name standing on the page is none (12-24, F25)", async () =>
        {
            const string code = "线程控制块\nint schedpolicy; // 线程调度策略\nsize_t stacksize; // 线程栈的大小\nvoid* stackaddr; // 线程栈的位置，起始地址\n线程栈由内核在创建线程时分配。\nShell中的管道";
            static string One(string text, string quote) => "{\"points\":[{\"text\":\"" + text + "\",\"quote\":\"" + quote + "\"}]}";
            (string Text, string Quote, bool Source)[] cases =
            [
                ("线程栈的大小决定了线程的内存分配。", "size_t stacksize; // 线程栈的大小", false),
                ("使用竖线连接命令，形成管道", "Shell中的管道", false),
                ("线程栈的位置由 stackaddr 给出", "void* stackaddr; // 线程栈的位置，起始地址", true),
                ("创建线程的时候，内核会给它一个栈", "线程栈由内核在创建线程时分配。", true),
                ("线程栈的大小由 stacksize 表示", "size_t stacksize; // 线程栈的大小", true),
                ("锁必须先申请再使用", "线程栈由内核在创建线程时分配。", false),
                ("线程栈的大小存放在 stacksize 字段中", "size_t stacksize; // 线程栈的大小", true),
                ("线程栈不由内核在创建线程时分配", "线程栈由内核在创建线程时分配。", false),
            ];
            var wrong = new List<string>();
            foreach (var (text, quote, source) in cases)
            {
                var run = await lecture.NodePointsAsync("a.pdf", 2, "线程控制块 › 线程栈", code, "", new NodeModel(One(text, quote)), limit, language: "zh");
                if (run.Points is not [{ } p] || p.Found != source || p.Possible) wrong.Add(text);
            }

            if (wrong.Count > 0) Console.WriteLine("      " + string.Join(" | ", wrong));
            return wrong.Count == 0;
        });

        await Check("node points: the program's own sentence goes before the model's, a question or the opposite bears nothing out, and a label in front of a quote is left off (12-24, F25)", async () =>
        {
            const string page = "Full Duplex\n• Stations both send and receive simultaneously\nHalf Duplex\n• Each station either sends or receives, not both\n• How does sender know if it was received?\n• Receiver can send ACK\nBoth transactions obey the locking protocol";
            async Task<string> Card(string node, string language, params (string Text, string Quote)[] points)
            {
                var reply = System.Text.Json.JsonSerializer.Serialize(new { points = points.Select(p => new { text = p.Text, quote = p.Quote }) });
                var run = await lecture.NodePointsAsync("a.pdf", 2, node, page, "", new NodeModel(reply), limit, language: language);
                return string.Join(" | ", run.Points.Select(p => $"{(p.Found ? "source" : p.Possible ? "possible" : "none")}: {p.Quote}"));
            }

            string[] got =
            [
                await Card("Flow Control › Full Duplex", "en", ("Full Duplex stations both send and receive simultaneously", "Each station either sends or receives, not both")),
                await Card("Flow Control › Full Duplex", "en", ("Full Duplex allows simultaneous sending and receiving.", "Stations both send and receive simultaneously.")),
                await Card("Locks › Predicate locking", "en", ("Predicate locking uses a predicate to determine if a lock is needed.", "Both transactions obey the locking protocol")),
                await Card("流量控制 › 全双工", "zh", ("全双工可以同时发送和接收", "Full Duplex: 'Stations both send and receive simultaneously'"), ("全双工能够同时进行发送和接收", "Stations both send and receive simultaneously")),
                await Card("确认机制 › 接收方", "zh", ("接收方会通知发送方消息丢失了", "How does sender know if it was received?")),
            ];
            string[] want =
            [
                "none: Each station either sends or receives, not both", "source: Stations both send and receive simultaneously.", "none: Both transactions obey the locking protocol",
                "possible: Stations both send and receive simultaneously", "none: How does sender know if it was received?",
            ];
            var wrong = got.Zip(want).Where(p => p.First != p.Second).Select(p => p.First).ToList();
            if (wrong.Count > 0) Console.WriteLine("      " + string.Join("\n      ", wrong));
            return wrong.Count == 0;
        });

        await Check("node points: a point on another one of the row is left out, and a line in letters is not joined to the Chinese one after it (12-24, F25)", async () =>
        {
            const string forms = "1NF\n1 piece of data per cell\n2NF\nEvery column depends on whole primary key\n3NF\nNo column depends on anything but the primary key";
            var model = new NodeModel("{\"points\":[{\"text\":\"第二范式要求每格只有一个数据\",\"quote\":\"1NF: '1 piece of data per cell'\"},{\"text\":\"第二范式要求每一列依赖整个主键\",\"quote\":\"2NF: 'Every column depends on whole primary key'\"},"
                                      + "{\"text\":\"第二范式不允许依赖主键以外的列\",\"quote\":\"3NF: 'No column depends on anything but the primary key'\"}]}");
            var run = await lecture.NodePointsAsync("a.pdf", 5, "范式 › 第二范式", forms, "", model, limit, language: "zh");
            var pipe = await lecture.NodePointsAsync("a.pdf", 5, "Shell 中的管道 › 命令行脚本", "* [x] expand the image size by to\n对于编写灵活的命令行脚本非常方便", "", new NodeModel("{\"points\":[]}"), limit, language: "zh");
            return run.Points is [{ Text: "第二范式要求每一列依赖整个主键", Found: true, Quote: "Every column depends on whole primary key" }]
                   && pipe.Points is [{ Text: "对于编写灵活的命令行脚本非常方便", FromPage: true }]
                   && !NodePointText.IsOfAnother("Each layer adds 10GB", "Layer 2") && !NodePointText.IsOfAnother("We study first, second and third normal form", "Second normal form")
                   && NodePointText.IsOfAnother("Designs that satisfy third normal form avoid redundancy", "第二范式") && !NodePointText.IsOfAnother("third normal form", "范式");
        });

        await Check("node points: a sentence of 20 English words stays whole; a longer point ends where a part of it ends (12-24, F25)", () =>
        {
            const string twenty = "The receiver sends an acknowledgment back to the sender whenever a message has arrived without any damage on the unreliable channel";
            var clause = "接收方收到消息以后要发回确认，" + new string('甲', 40) + "，" + new string('乙', 40);
            var words = string.Join(' ', Enumerable.Repeat("acknowledgment", 14)) + " is long";
            var cut = NodePointText.Short(clause, DocLecture.MaxNodePointUnits);
            var cutWords = NodePointText.Short(words, DocLecture.MaxNodePointUnits);
            return Task.FromResult(NodePointText.Short(twenty, DocLecture.MaxNodePointUnits) == twenty
                                   && cut == "接收方收到消息以后要发回确认，" + new string('甲', 40) + "…"
                                   && cutWords.EndsWith("acknowledgment…", StringComparison.Ordinal) && ReaderActionRules.NameUnits(cutWords) <= DocLecture.MaxNodePointUnits);
        });

        await Check("node points: the prompt names only this node's path, not the other nodes (design 33, 7.1)", async () =>
        {
            var model = new NodeModel("{\"points\":[]}");
            await lecture.NodePointsAsync("a.pdf", 2, "Stacks › Push", NodePage, "", model, limit);
            return model.LastUser.Contains("Stacks › Push", StringComparison.Ordinal) && !model.LastUser.Contains("Queue", StringComparison.Ordinal)
                   && model.LastUser.Contains("Push adds an item", StringComparison.Ordinal);
        });
    }
}
