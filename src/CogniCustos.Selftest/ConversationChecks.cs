using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Testing;

namespace CogniCustos.Selftest;

/// <summary>Design 32 (1-5): the saved conversations with the assistant, S1–S16. Made-up data only.</summary>
internal static partial class Program
{
    private static async Task ConversationChecksAsync()
    {
        await ConversationStoreChecksAsync();
        await ConversationTurnChecksAsync();
        await ConversationMarkChecksAsync();
    }

    /// <summary>One folder and one list of problems for a check; the folder is gone afterwards.</summary>
    private static async Task<bool> ChatRun(Func<string, List<string>, Task> body)
    {
        var dir = Path.Combine(Scratch.Root, "cc-chat-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var problems = new List<string>();
        try
        {
            await body(dir, problems);
        }
        catch (Exception ex)
        {
            problems.Add(ex.ToString());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(dir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        foreach (var p in problems) Console.WriteLine("      " + p);
        return problems.Count == 0;
    }

    private static ConversationEntry Said(string text, DateTimeOffset? at = null) => new(text, new ConversationExtra(), at ?? DateTimeOffset.Now);

    private static ConversationEntry Told(string text, DateTimeOffset? at = null) =>
        new(text, new ConversationExtra { Served = "stub", Turn = new ConversationTurn(null, null, false, false) }, at ?? DateTimeOffset.Now);

    private static async Task ConversationStoreChecksAsync()
    {
        await Check("chat 1-5 S1: a new database has the two tables; a v20 one upgrades keeping tasks and calendar; the step runs twice without harm; a file past 21 without them gets them", () => ChatRun((dir, problems) =>
        {
            string Shape(string db) => $"{TableCount(db, "conversations")}/{TableCount(db, "conversation_messages")} v{UserVersion(db)}";
            var fresh = Path.Combine(dir, "new.db");
            _ = new SqliteTaskStore(fresh);
            if (Shape(fresh) != $"0/0 v{SqliteSchema.Version}") problems.Add("new: " + Shape(fresh));

            var db = Path.Combine(dir, "old.db");
            var tasks = new SqliteTaskStore(db);
            tasks.AddAsync("ABC123 lab report", "2026-12-28").GetAwaiter().GetResult();
            var schedule = new SqliteScheduleStore(db);
            ExecSql(db, "INSERT INTO schedule_blocks(date, start, end, title) VALUES ('2026-12-28', '10:00', '11:00', 'ABC123 Lecture');");
            ExecSql(db, "DROP TABLE conversations; DROP TABLE conversation_messages; PRAGMA user_version = 20;");
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var store = new ConversationStore(db);
            if (Shape(db) != $"0/0 v{SqliteSchema.Version}") problems.Add("from v20: " + Shape(db));
            if (!tasks.ListAsync().GetAwaiter().GetResult().Any(t => t.Title == "ABC123 lab report")) problems.Add("the task is gone");
            if (!schedule.ListRangeAsync("2026-12-28", "2026-12-28").GetAwaiter().GetResult().Any(b => b.Title == "ABC123 Lecture")) problems.Add("the calendar entry is gone");

            store.Append(null, Said("ABC123?"), Told("Yes."));
            ExecSql(db, "PRAGMA user_version = 20;");
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            _ = new ConversationStore(db);
            if (Shape(db) != $"1/2 v{SqliteSchema.Version}") problems.Add("run twice: " + Shape(db));

            // made while the step was empty: past 21, no tables
            ExecSql(db, "DROP TABLE conversations; DROP TABLE conversation_messages;");
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            _ = new ConversationStore(db);
            if (Shape(db) != $"0/0 v{SqliteSchema.Version}") problems.Add("past 21: " + Shape(db));
            return Task.CompletedTask;
        }));

        await Check("chat 1-5 S2: two turns are four rows, seq 1-4, titled with the first 24 characters of the first sentence; a picture alone gives its name", () => ChatRun((dir, problems) =>
        {
            var db = Path.Combine(dir, "chat.db");
            var store = new ConversationStore(db);
            const string First = "帮我看看  这周\n还有哪些作业没有交，按截止时间排一下给我看";
            var saved = store.Append(null, Said(First), Told("一"))!;
            store.Append(saved.ConversationId, Said("第二句"), Told("二"));
            var rows = store.Messages(saved.ConversationId).Messages;
            var shape = string.Join(" ", rows.Select(m => $"{m.Seq}{(m.IsUser ? "u" : "a")}:{m.Text.Length}"));
            if (shape != $"1u:{First.Length} 2a:1 3u:3 4a:1") problems.Add("rows: " + shape);
            var title = store.List().Single().Title;
            if (title != "帮我看看 这周 还有哪些作业没有交，按截止时间排…") problems.Add($"title: {title} ({title.Length})");
            if (saved.QuestionId != rows[0].Id || saved.AnswerId != rows[1].Id) problems.Add("the ids are not those of the rows");

            var picture = store.Append(null, new ConversationEntry("", new ConversationExtra { Picture = new ConversationPicture("timetable.png") }, DateTimeOffset.Now), Told("ok"))!;
            var named = store.Get(picture.ConversationId)!.Title;
            if (named != PromptLanguage.L("图片：timetable.png", "Picture: timetable.png")) problems.Add("picture title: " + named);
            if (store.Append(9999, Said("x"), Told("y")) is not null) problems.Add("a conversation that is gone was written to");
            return Task.CompletedTask;
        }));

        await Check("chat 1-5 S3: 20 001 characters are saved as 20 000 with the cut mark and never half a character; what is saved beside a text stays under 8000, the sources leaving first", () => ChatRun((dir, problems) =>
        {
            var store = new ConversationStore(Path.Combine(dir, "chat.db"));
            var saved = store.Append(null, Said("long"), Told(new string('a', 20_001)))!;
            var kept = store.Messages(saved.ConversationId).Messages[1];
            if (kept.Text.Length != 20_000 || kept.Extra?.Cut != true) problems.Add($"{kept.Text.Length}, cut {kept.Extra?.Cut}");
            store.Append(saved.ConversationId, Said("exact"), Told(new string('a', 20_000)));
            if (store.Messages(saved.ConversationId).Messages[3].Extra?.Cut != false) problems.Add("20 000 is marked as cut");
            store.Append(saved.ConversationId, Said("half"), Told(new string('a', 19_999) + "😀"));
            if (store.Messages(saved.ConversationId).Messages[5].Text is not { Length: 19_999 }) problems.Add("half a character was saved");

            var route = new string('r', 3000);
            var sources = Enumerable.Range(1, 8).Select(i => new AnswerSource(i, new string('n', 900), "pdf", null, i, i, "kb")).ToList();
            var json = new ConversationExtra { Served = "m", Sources = sources, Route = route, Notes = ["note"] }.ToJson();
            var back = ConversationExtra.FromJson(json);
            if (json.Length > ConversationExtra.MaxChars || back is not { Sources: null, Served: "m", Notes.Count: 1 } || back.Route != route) problems.Add($"extra: {json.Length} characters");
            if (ConversationExtra.FromJson("{ broken") is not null) problems.Add("a damaged row was read");
            return Task.CompletedTask;
        }));

        await Check("chat 1-5 S4: rename, delete with its messages, clear and the counts; the order is by the last message", () => ChatRun((dir, problems) =>
        {
            var db = Path.Combine(dir, "chat.db");
            var store = new ConversationStore(db);
            var t = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(8));
            var one = store.Append(null, Said("one", t), Told("answer one", t))!;
            var two = store.Append(null, Said("two", t.AddMinutes(1)), Told("answer two quokkaword", t.AddMinutes(1)))!;
            // the later one in time, with an earlier wall clock: the order goes by the moment
            var three = store.Append(null, Said("three", t.AddHours(1).ToOffset(TimeSpan.Zero)), Told("answer three", t.AddHours(1).ToOffset(TimeSpan.Zero)))!;
            string Order() => string.Join(",", store.List().Select(c => c.Title));
            if (Order() != "three,two,one" || store.Latest() != three.ConversationId) problems.Add("order: " + Order());

            if (!store.Rename(one.ConversationId, "  My   own\ntitle ") || store.Get(one.ConversationId) is not { Title: "My own title", TitledByStudent: true }) problems.Add("renamed: " + store.Get(one.ConversationId));
            if (store.Rename(one.ConversationId, "   ") || store.Get(one.ConversationId)!.Title != "My own title") problems.Add("an empty title was saved");
            store.Rename(two.ConversationId, new string('t', 80));
            if (store.Get(two.ConversationId)!.Title.Length != ConversationStore.MaxTitle) problems.Add("a title over 60");
            if (Order().StartsWith("three,", StringComparison.Ordinal) is false) problems.Add("renaming moved a conversation");

            store.SetStar(two.AnswerId, true);
            store.SetNote(two.AnswerId, "remember", t);
            if (store.Totals() != new ConversationTotals(3, 6, 1, 1)) problems.Add("counts: " + store.Totals());
            if (store.Get(two.ConversationId) is not { Messages: 2, Starred: 1, Noted: 1 }) problems.Add("one row's counts");
            if (store.SetStar(two.QuestionId, true) || store.SetNote(two.QuestionId, "x", t)) problems.Add("a question took a star or a note");

            if (!store.Delete(two.ConversationId) || store.Delete(two.ConversationId)) problems.Add("delete");
            if (store.Totals() != new ConversationTotals(2, 4, 0, 0) || store.Messages(two.ConversationId).Messages.Count != 0) problems.Add("after delete: " + store.Totals());
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.ReadAllBytes(db).AsSpan().IndexOf("quokkaword"u8) >= 0) problems.Add("a deleted answer can still be read in the file");
            if (store.Clear() != new ConversationTotals(2, 4, 0, 0) || store.Totals() != new ConversationTotals(0, 0, 0, 0) || store.Latest() is not null) problems.Add("clear");
            return Task.CompletedTask;
        }));

        await Check("chat 1-5 R15: 200 messages at a time, the earlier ones on request, further back when a message there is asked for", () => ChatRun((dir, problems) =>
        {
            var store = new ConversationStore(Path.Combine(dir, "chat.db"));
            ConversationSaved? saved = null;
            var first = 0L;
            for (var i = 0; i < 250; i++)
            {
                saved = store.Append(saved?.ConversationId, Said($"q{i}"), Told($"a{i}"));
                if (i == 0) first = saved!.AnswerId;
            }

            var page = store.Messages(saved!.ConversationId);
            if (page.Messages.Count != 200 || page.Earlier != 300 || page.Messages[^1].Text != "a249" || page.Messages[0].Text != "q150") problems.Add($"last: {page.Messages.Count}, {page.Earlier}, {page.Messages[0].Text}");
            var before = store.Messages(saved.ConversationId, page.Messages[0].Id);
            if (before.Messages.Count != 200 || before.Earlier != 100 || before.Messages[^1].Text != "a149") problems.Add($"before: {before.Messages.Count}, {before.Earlier}, {before.Messages[^1].Text}");
            var reach = store.Messages(saved.ConversationId, reachId: first);
            if (reach.Earlier != 0 || reach.Messages.Count != 500 || reach.Messages[1].Id != first) problems.Add($"reach: {reach.Messages.Count}, {reach.Earlier}");
            return Task.CompletedTask;
        }));
    }

    /// <summary>A runtime that saves conversations and answers from a script; the sorting by a model is not under test.</summary>
    private static CogniCustosRuntime ChatRuntime(string dir, IModelProvider? model, bool keep = true)
    {
        var rt = CogniCustosRuntime.Create(dir);
        rt.ClassifyByModel = false;
        if (model is not null) rt.AddModel(model);
        rt.KeepConversations = keep;
        return rt;
    }

    /// <summary>A model whose answer to a question comes when the check says so.</summary>
    private sealed class WaitingModel(Func<string, Task<string>> answer) : IModelProvider
    {
        public string Id => "stub:waiting";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => answer(user);
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private static string RowsOf(CogniCustosRuntime rt, long id) =>
        string.Join(" | ", rt.Conversations.Messages(id).Messages.Select(m => (m.IsUser ? "u:" : "a:") + ConversationStore.Clip(m.Text, 30)));

    private static async Task ConversationTurnChecksAsync()
    {
        await Check("chat 1-5 S5: off by default, three questions leave the two tables empty; an older settings file without the key reads as on", () => ChatRun(async (dir, problems) =>
        {
            var rt = CogniCustosRuntime.Create(dir);
            rt.ClassifyByModel = false;
            rt.AddModel(new ScriptedChatProvider(Says("好。")));
            foreach (var q in new[] { "什么是进程", "什么是线程", "它们有什么区别" })
                if (await rt.ChatReplyAsync(q) is not { MessageId: null, NotSaved: null, Memo: not null }) problems.Add("a turn says it was saved: " + q);
            if (rt.Conversations.Totals() != new ConversationTotals(0, 0, 0, 0)) problems.Add("saved: " + rt.Conversations.Totals());
            var file = Path.Combine(dir, "older.json");
            File.WriteAllText(file, """{ "SchemaVersion": 1, "UiLanguage": "zh" }""");
            if (!SettingsStore.Load(file).SaveConversations) problems.Add("an older file reads as off");
            SettingsStore.Update(file, s => s with { SaveConversations = false });
            if (SettingsStore.Load(file).SaveConversations) problems.Add("off is not kept");
        }));

        await Check("chat 1-5 S6: a slash command is saved without the background marks, an empty answer as none, a turn that throws not at all; every entry saves its turn once", () => ChatRun(async (dir, problems) =>
        {
            var answers = new Queue<string>([Says("进程是运行中的程序。")]);
            var rt = ChatRuntime(dir, new WaitingModel(_ => Task.FromResult(answers.Count > 0 ? answers.Dequeue() : Says("好。"))));
            var first = await rt.ChatReplyAsync("什么是进程");
            var id = rt.CurrentConversation ?? 0;
            var command = await rt.ChatReplyAsync("/help");
            var clock = rt.FrameClock;
            rt.FrameClock = () => throw new InvalidOperationException("made up");
            try
            {
                await rt.ChatReplyAsync("什么是线程");
                problems.Add("the turn that throws answered");
            }
            catch (InvalidOperationException) { }

            rt.FrameClock = clock;

            var gone = await rt.ChatChoiceAsync("all:999", "都加");
            var rows = rt.Conversations.Messages(id).Messages;
            if (rows.Count != 6 || rows[2].Text != "/help" || rows[4].Text != "都加") problems.Add("rows: " + RowsOf(rt, id));
            if (first.MessageId != rows[1].Id || first.QuestionId != rows[0].Id || rows[1].Extra is not { Turn: not null, Served: "stub:waiting", State: null }) problems.Add("the first turn: " + rows[1].Extra);
            if (command.Memo is not null || rows[3].Extra is not { Turn: null, Served: "program" }) problems.Add("the command: " + rows[3].Extra);
            if (rows.Count == 6 && rows[0].At > rows[1].At || rows[^1].Text != gone.Answer) problems.Add("the button's turn");

            // R4: the row of an answer that is empty
            var saved = rt.Conversations.Append(id, Said("空的"), new ConversationEntry("", new ConversationExtra { State = "none", Turn = new ConversationTurn(null, null, false, false) }, DateTimeOffset.Now))!;
            if (rt.Conversations.Messages(id).Messages.Single(m => m.Id == saved.AnswerId) is not { Text: "", Extra.State: "none" }) problems.Add("the empty answer");
            if (rt.Conversations.Turns(id, 9).Any(t => t.Question is "空的" or "/help")) problems.Add("an empty answer or a command is in the background");
        }));

        await Check("chat 1-5 S7: a turn with a picture: its name without the folder and its text are saved, no picture byte, and the background's question is the one with the picture's words", () => ChatRun(async (dir, problems) =>
        {
            var rt = ChatRuntime(dir, new ScriptedChatProvider(Says("是一张课表。")));
            const string Seen = "ABC123 Tutorial Tuesday 14:00 DK B";
            rt.Vision = new FakeVision(Seen);
            var reply = await rt.ChatReplyWithImageAsync("这张图写了什么", await rt.ReadImageAsync(TinyPng), @"C:\made-up\folder\week 9.png");
            var rows = rt.Conversations.Messages(rt.CurrentConversation ?? 0).Messages;
            if (rows.Count != 2 || rows[0] is not { Text: "这张图写了什么", Extra.Picture: { Name: "week 9.png", Text: Seen, Cut: false } }) problems.Add("the question: " + rows.FirstOrDefault()?.Extra?.ToJson());
            if (rows.Count == 2 && rows[1].Extra?.Turn?.Question is not { } q || !rows[1].Extra!.Turn!.Question!.StartsWith("这张图写了什么 ABC123", StringComparison.Ordinal)) problems.Add("turn.q: " + rows[1].Extra?.Turn?.Question);
            var alone = await rt.ChatReplyWithImageAsync("", new ImageReading(ImageReadOutcome.Read, new string('t', 2500), false, "m", 1), "long.png");
            var last = rt.Conversations.Messages(rt.CurrentConversation ?? 0).Messages[2];
            if (alone.MessageId is null || last is not { Text: "", Extra.Picture: { Text.Length: 2000, Cut: true } }) problems.Add("a picture alone: " + last.Text);
            var background = rt.BackgroundForTests(false);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.ReadAllBytes(Path.Combine(dir, "state", "cognicustos.db")).AsSpan().IndexOf(new byte[] { 0x89, 0x50, 0x4E, 0x47 }) >= 0) problems.Add("picture bytes in the database");
            var again = ChatRuntime(dir, null);
            if (!again.OpenConversation(again.Conversations.Latest() ?? 0) || again.BackgroundForTests(false) != background) problems.Add("the background after a restart: " + again.BackgroundForTests(false));
        }));

        await Check("chat 1-5 S8 (R12): six turns, a restart and OpenConversation: the background is the same word for word, also after an answer the program changed and a clash line", () => ChatRun(async (dir, problems) =>
        {
            // 700 letters that do not repeat: a text that turns in a circle is cut (TextLoop, 12-29)
            var longOne = string.Concat(Enumerable.Range(0, 700).Select(i => (char)(0x4E00 + i * 13 % 5003)));
            var rt = ChatRuntime(dir, new ScriptedChatProvider(Says("第一。"), Says(longOne + "尾"), Says("第三行一\\n第三行二"), Says("第四。"), Says("已经帮你加到日历了。第五。"),
                """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-02","start":"15:00","end":"16:00","title":"测验"}}""", Says("放进待确认了。")));
            foreach (var q in new[] { "什么是进程", "什么是线程", "  它们有什么\n区别 ", "举个例子", "那上面那件事呢" }) await rt.ChatReplyAsync(q);
            // an entry put under To confirm over one already there: the answer ends with the overlap line (design 31, R12)
            await rt.Schedule.AddAsync("2027-03-02", "15:30", "16:30", "XYZ110 讲座", null);
            var clash = await rt.ChatReplyAsync("帮我安排 3 月 2 日下午三点到四点的测验");
            if (clash.ClashLine is null || clash.Cards is not { Count: 1 }) problems.Add($"no overlap in the check: {clash.Answer}");
            var before = rt.BackgroundForTests(false);
            var id = rt.CurrentConversation ?? 0;
            var rows = rt.Conversations.Messages(id).Messages;
            if (rows.Count != 12) problems.Add($"{rows.Count} rows");
            if (rows[^1].Extra is not { Cards.Count: 1 } kept || kept.Clash != clash.ClashLine) problems.Add("the card or the overlap line is not saved: " + rows[^1].Extra?.ToJson());
            if (!before.Contains(clash.ClashLine ?? "?", StringComparison.Ordinal)) problems.Add("the background has no overlap line");
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var again = ChatRuntime(dir, null);
            if (again.BackgroundForTests(false).Length != 0) problems.Add("a background before anything was opened");
            if (!again.OpenConversation(id)) problems.Add("not opened");
            if (again.BackgroundForTests(false) != before) problems.Add($"before: {before}\n      after: {again.BackgroundForTests(false)}");
            if (again.OpenConversation(id + 50)) problems.Add("a conversation that is not there was opened");
        }));

        await Check("chat 1-5 (12-29): a short word behind an explanation is about that explanation, and the same text does not come twice", () => ChatRun(async (dir, problems) =>
        {
            const string told = "死锁是几个任务互相等待对方占用的资源，谁也得不到，结果都卡住了。要避免它，可以规定大家按同样的顺序去拿资源，或者拿不到的时候先把手里的放开，过一会儿再试。";
            const string example = "比如两个人在独木桥中间碰头，谁也不肯退，就都过不去。", brief = "几个人互相等，都动不了。", more = "它常见于多个程序同时写两张表：一个先锁甲再锁乙，另一个先锁乙再锁甲。";
            async Task Ask(string title, string[] replies, string[] said, string want)
            {
                var rt = ChatRuntime(Path.Combine(dir, title), new ScriptedChatProvider(replies));
                var last = "";
                foreach (var s in said) last = (await rt.ChatReplyAsync(s)).Answer;
                if (!last.Contains(want, StringComparison.Ordinal)) problems.Add($"{title}: wanted \"{want}\", got \"{last}\"");
            }

            await Ask("example", [Says(told), Says(example)], ["什么是死锁", "举个例子"], example);
            await Ask("shorter", [Says(told), Says(example), Says(brief)], ["什么是死锁", "举个例子", "短一点"], brief);
            await Ask("simpler", [Says(told), Says(brief)], ["什么是死锁", "没听懂"], brief);
            // neither try is shorter than what stood there: its first sentence is told by the program
            await Ask("first", [Says(told), Says(told + told), Says(told + told)], ["什么是死锁", "一句话总结"], "死锁是几个任务互相等待对方占用的资源，谁也得不到，结果都卡住了。");
            await Ask("again", [Says(told), Says(told), Says(more)], ["什么是死锁", "再详细一点"], more);
            // a message to somebody that is made shorter stays with the rules for messages
            if (AnswerLanguage.PlainChinese("再详细一点解释") != "再详细一点解释") problems.Add("一点解释: " + AnswerLanguage.PlainChinese("再详细一点解释"));
            if (!AnswerLanguage.PlainChinese("点解会咁").StartsWith("为什么", StringComparison.Ordinal)) problems.Add("点解: " + AnswerLanguage.PlainChinese("点解会咁"));
        }));

        await Check("chat 1-5 S9: a private turn stays out of the cloud's background after a restart and in the local one; without its marks it is taken as private", () => ChatRun(async (dir, problems) =>
        {
            var rt = ChatRuntime(dir, null);
            ConversationEntry A(string text, ConversationTurn turn) => new(text, new ConversationExtra { Turn = turn }, DateTimeOffset.Now);
            var id = rt.Conversations.Append(null, Said("公开的问"), A("公开的答", new(null, null, false, false)))!.ConversationId;
            rt.Conversations.Append(id, Said("私下的问"), A("私下的答", new(null, null, true, false)));
            var third = rt.Conversations.Append(id, Said("没标记的问"), A("没标记的答", new(null, null, false, false)))!;
            ExecSql(Path.Combine(dir, "state", "cognicustos.db"), "UPDATE conversation_messages SET extra = '{\"v\":1,\"turn\":{\"private\":false}}' WHERE id = " + third.AnswerId + ";");
            // each mark missing alone, so that one does not stand in for the other
            var fourth = rt.Conversations.Append(id, Said("也没标记的问"), A("也没标记的答", new(null, null, false, false)))!;
            ExecSql(Path.Combine(dir, "state", "cognicustos.db"), "UPDATE conversation_messages SET extra = '{\"v\":1,\"turn\":{\"unsent\":false}}' WHERE id = " + fourth.AnswerId + ";");
            rt.OpenConversation(id);
            var (cloud, local) = (rt.BackgroundForTests(true), rt.BackgroundForTests(false));
            if (!cloud.Contains("公开的问") || cloud.Contains("私下") || cloud.Contains("没标记")) problems.Add("cloud: " + cloud);
            // what a real turn writes: a model on this computer answered (nothing was sent), and a study plan (private as well)
            var here = ChatRuntime(Path.Combine(dir, "real"), new ScriptedChatProvider(Says("好。")));
            await here.ChatReplyAsync("什么是进程");
            await here.ChatReplyAsync("帮我排一个学习计划");
            var turns = here.Conversations.Messages(here.CurrentConversation ?? 0).Messages.Where(m => !m.IsUser).Select(m => $"{m.Extra?.Turn?.Private}/{m.Extra?.Turn?.Unsent}").ToList();
            if (string.Join(" ", turns) != "False/True True/True") problems.Add("the marks a turn writes: " + string.Join(" ", turns));
            if (!local.Contains("公开的问") || !local.Contains("私下的答") || local.Split("没标记的答").Length != 3) problems.Add("local: " + local);
        }));

        await Check("chat 1-5 S10 (R9): two questions sent at once are answered one after the other and go into one conversation; one that comes back after 新对话 goes into the old one and not into the new background; a deleted conversation does not come back", () => ChatRun(async (dir, problems) =>
        {
            var gates = new Dictionary<string, TaskCompletionSource<string>>();
            TaskCompletionSource<string> Gate(string word) { lock (gates) return gates.TryGetValue(word, out var g) ? g : gates[word] = new(TaskCreationOptions.RunContinuationsAsynchronously); }
            var rt = ChatRuntime(dir, new WaitingModel(user => new[] { "甲", "乙", "丙", "丁", "戊", "己" }.FirstOrDefault(w => user.StartsWith("问题" + w, StringComparison.Ordinal) || user.Contains("\n问题" + w)) is { } w ? Gate(w).Task : Task.FromResult(Says("好。"))));
            var a = rt.ChatReplyAsync("问题甲是什么");
            var b = rt.ChatReplyAsync("问题乙是什么");
            Gate("乙").SetResult(Says("乙的答"));
            if (await Task.WhenAny(b, Task.Delay(200)) == b) problems.Add("the second did not wait for the first");
            Gate("甲").SetResult(Says("甲的答"));
            var first = await a;
            var second = await b;
            var one = rt.CurrentConversation ?? 0;
            if (rt.Conversations.List().Count != 1 || RowsOf(rt, one) != "u:问题甲是什么 | a:甲的答 | u:问题乙是什么 | a:乙的答") problems.Add("two at once: " + RowsOf(rt, one));
            if (first.MessageId >= second.MessageId) problems.Add("the ids");

            var c = rt.ChatReplyAsync("问题丙是什么");
            rt.ResetConversation();
            Gate("丙").SetResult(Says("丙的答"));
            var late = await c;
            if (late.MessageId is null || !RowsOf(rt, one).EndsWith("u:问题丙是什么 | a:丙的答", StringComparison.Ordinal) || rt.CurrentConversation is not null) problems.Add("after a new conversation: " + RowsOf(rt, one));
            if (rt.BackgroundForTests(false).Length > 0) problems.Add("the new conversation has a background: " + rt.BackgroundForTests(false));

            // left and opened again while the answer is on its way: it is part of that conversation's background
            rt.OpenConversation(one);
            var d = rt.ChatReplyAsync("问题丁是什么");
            rt.ResetConversation();
            rt.OpenConversation(one);
            Gate("丁").SetResult(Says("丁的答"));
            await d;
            if (!rt.BackgroundForTests(false).Contains("丁的答") || !RowsOf(rt, one).EndsWith("a:丁的答", StringComparison.Ordinal)) problems.Add("opened again: " + rt.BackgroundForTests(false));
            if (CountOf(rt.BackgroundForTests(false), "丁的答") != 1) problems.Add("the turn is twice in the background");

            var e = rt.ChatReplyAsync("问题戊是什么");
            if (!rt.DeleteConversation(one)) problems.Add("the one on screen was not said to be");
            Gate("戊").SetResult(Says("戊的答"));
            if ((await e) is not { MessageId: null, NotSaved: null } || rt.Conversations.Totals() != new ConversationTotals(0, 0, 0, 0)) problems.Add("a deleted conversation came back: " + rt.Conversations.Totals());
            var next = await rt.ChatReplyAsync("什么是进程");
            if (next.MessageId is null || rt.Conversations.List().Count != 1) problems.Add("the next conversation is not saved");
            if (rt.ClearConversations().Conversations != 1 || rt.CurrentConversation is not null || rt.BackgroundForTests(false).Length > 0) problems.Add("clear");

            // the first question of a conversation is on its way when everything is cleared: nothing comes back either
            var f = rt.ChatReplyAsync("问题己是什么");
            rt.ClearConversations();
            Gate("己").SetResult(Says("己的答"));
            if ((await f).MessageId is not null || rt.Conversations.Totals().Messages != 0) problems.Add("cleared while its first answer was on its way: " + rt.Conversations.Totals());
        }));

        await Check("chat 1-5 R9: a question that waited its turn while the student went to another conversation reads its own; one that was stopped is not saved", () => ChatRun(async (dir, problems) =>
        {
            var slow = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var prompts = new List<string>();
            var rt = ChatRuntime(dir, new WaitingModel(user =>
            {
                lock (prompts) prompts.Add(user);
                return user.StartsWith("慢的问题", StringComparison.Ordinal) || user.Contains("\n慢的问题") ? slow.Task : Task.FromResult(Says("好。"));
            }));
            await rt.ChatReplyAsync("别处聊的青蛙");
            var elsewhere = rt.CurrentConversation ?? 0;
            rt.ResetConversation();
            await rt.ChatReplyAsync("这里聊的火车");
            var here = rt.CurrentConversation ?? 0;
            var first = rt.ChatReplyAsync("慢的问题是什么");
            var waited = rt.ChatReplyAsync("排在后面的问题");
            rt.OpenConversation(elsewhere);
            var there = rt.ChatReplyAsync("那边接着问");
            slow.SetResult(Says("慢的答"));
            await Task.WhenAll(first, waited, there);
            string Prompt(string word) { lock (prompts) return prompts.LastOrDefault(p => p.Contains(word, StringComparison.Ordinal)) ?? ""; }
            if (!Prompt("排在后面的问题").Contains("这里聊的火车") || Prompt("排在后面的问题").Contains("青蛙")) problems.Add("the one that waited read: " + Prompt("排在后面的问题"));
            if (!Prompt("那边接着问").Contains("青蛙") || Prompt("那边接着问").Contains("火车") || Prompt("那边接着问").Contains("排在后面")) problems.Add("the other conversation read: " + Prompt("那边接着问"));
            if (!RowsOf(rt, here).EndsWith("u:慢的问题是什么 | a:慢的答 | u:排在后面的问题 | a:好。", StringComparison.Ordinal)) problems.Add("saved here: " + RowsOf(rt, here));
            if (!RowsOf(rt, elsewhere).EndsWith("u:那边接着问 | a:好。", StringComparison.Ordinal)) problems.Add("saved there: " + RowsOf(rt, elsewhere));

            // stopped, and the model gives what it had all the same: the panel does not show it, so it is not in the history either
            using var stop = new CancellationTokenSource();
            var cut = ChatRuntime(Path.Combine(dir, "stopped"), new WaitingModel(_ => { stop.Cancel(); return Task.FromResult(Says("说到一半")); }));
            try { await cut.ChatReplyAsync("要停掉的问题", stop.Token); } catch (OperationCanceledException) { }
            if (cut.Conversations.Totals().Messages != 0) problems.Add("a stopped question was saved: " + RowsOf(cut, cut.Conversations.Latest() ?? 0));
        }));

        await Check("chat 1-5 R9: a picture read before the message is answered belongs to the conversation it was sent in; off and on again begins a new conversation with the same background (R22)", () => ChatRun(async (dir, problems) =>
        {
            var rt = ChatRuntime(dir, new ScriptedChatProvider(Says("好。")));
            await rt.ChatReplyAsync("什么是进程");
            var one = rt.CurrentConversation;
            async Task<ChatReply> WithPicture()
            {
                using var held = rt.HoldConversation();
                await Task.Yield();
                rt.ResetConversation(); // 新对话 while the picture is read
                return await rt.ChatReplyWithImageAsync("图里写了什么", new ImageReading(ImageReadOutcome.Read, "ABC123 notes", false, "m", 1), "p.png");
            }

            var reply = await WithPicture();
            if (reply.MessageId is null || rt.Conversations.List().Count != 1 || rt.Conversations.Messages(one ?? 0).Messages.Count != 4) problems.Add("the picture's turn is not in its conversation");
            if (rt.BackgroundForTests(false).Length > 0 || rt.AsksAboutLastPicture("这张图片说了什么")) problems.Add("the new conversation knows the picture");

            await rt.ChatReplyAsync("什么是线程");
            var two = rt.CurrentConversation;
            rt.KeepConversations = false;
            await rt.ChatReplyAsync("它有什么用");
            rt.KeepConversations = true;
            var before = rt.BackgroundForTests(false);
            await rt.ChatReplyAsync("再说一个");
            if (rt.Conversations.List().Count != 3 || rt.CurrentConversation == two || rt.Conversations.Messages(two ?? 0).Messages.Count != 2) problems.Add("off and on again: " + rt.Conversations.Totals());
            if (!before.Contains("什么是线程") || !before.Contains("它有什么用")) problems.Add("the background was lost: " + before);
        }));

        await Check("chat 1-5 R11: an hour alone typed after opening another conversation changes no entry the first one asked about (12-24)", () => ChatRun(async (dir, problems) =>
        {
            var model = new CaseModel { NextFrame = CalendarCases.FrameJson("chat") };
            var rt = ChatRuntime(dir, model);
            rt.ClassifyByModel = true; // the change is read from the frame
            rt.FrameClock = () => CalendarCases.DefaultToday;
            await rt.Schedule.AddAsync("2026-12-10", "19:00", "20:30", "复习", null);
            await rt.ChatReplyAsync("你好");
            var first = rt.CurrentConversation;
            rt.ResetConversation();
            model.NextFrame = CalendarCases.FrameJson("change title=复习");
            var asked = await rt.ChatReplyAsync("把复习改一下时间");
            if (first is null || rt.Gate.Pending().Count != 0 || !asked.Answer.Contains("复习", StringComparison.Ordinal)) problems.Add("the question: " + asked.Answer);
            rt.OpenConversation(first ?? 0);
            model.NextFrame = CalendarCases.FrameJson("chat");
            var after = await rt.ChatReplyAsync("改到下午四点");
            if (rt.Gate.Pending().Count != 0 || after.Answer.Contains("复习", StringComparison.Ordinal)) problems.Add("after opening: " + after.Answer);
        }));

        await Check("chat 1-5 S11 (R5): the database file cannot be written: the answer comes as usual, without a saved id, and says it was not saved", () => ChatRun(async (dir, problems) =>
        {
            var rt = ChatRuntime(dir, new ScriptedChatProvider(Says("进程是运行中的程序。")));
            var db = Path.Combine(dir, "state", "cognicustos.db");
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.SetAttributes(db, FileAttributes.ReadOnly);
            try
            {
                var reply = await rt.ChatReplyAsync("什么是进程");
                if (reply is not { MessageId: null, QuestionId: null, NotSaved: { Length: > 0 } } || !reply.Answer.Contains("运行中的程序")) problems.Add($"{reply.Answer}, id {reply.MessageId}, not saved {reply.NotSaved}");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                File.SetAttributes(db, FileAttributes.Normal);
            }

            if ((await rt.ChatReplyAsync("什么是线程")).MessageId is null) problems.Add("not saved once it can be written again");
        }));
    }

    /// <summary>Design 32, P2: stars, notes, what the tools reach, and clearing the read text.</summary>
    private static async Task ConversationMarkChecksAsync()
    {
        await Check("chat 1-5 S12 (R26, R27): a star set and taken away is there after a restart; the starred answers of all conversations, the newest first; a question cannot have one", () => ChatRun((dir, problems) =>
        {
            var db = Path.Combine(dir, "t.db");
            var store = new ConversationStore(db);
            var day = DateTimeOffset.Now.AddDays(-3);
            var a = store.Append(null, Said("问一", day), Told("答一", day))!;
            var b = store.Append(null, Said("问二", day.AddDays(1)), Told("答二", day.AddDays(1)))!;
            var c = store.Append(a.ConversationId, Said("问三", day.AddDays(2)), Told("答三", day.AddDays(2)))!;
            var order = string.Join(",", store.List().Select(x => x.Id));
            if (!store.SetStar(a.AnswerId, true) || !store.SetStar(b.AnswerId, true) || !store.SetStar(c.AnswerId, true) || !store.SetStar(b.AnswerId, false)) problems.Add("a star was not written");
            if (store.SetStar(a.QuestionId, true) || store.SetStar(9999, true)) problems.Add("a question, or nothing, has a star");
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var again = new ConversationStore(db);
            var stars = string.Join(" ", again.Starred().Select(s => $"{s.ConversationId}:{s.Text}:{s.Title}"));
            if (stars != $"{a.ConversationId}:答三:问一 {a.ConversationId}:答一:问一") problems.Add("the list: " + stars);
            if (again.Messages(b.ConversationId).Messages[1].Starred) problems.Add("the star taken away came back");
            if (string.Join(",", again.List().Select(x => x.Id)) != order) problems.Add("a star changed the order of the history");
            return Task.CompletedTask;
        }));

        await Check("chat 1-5 S13 (R13, R28): a word that is only in a note, a title or another conversation reaches no model; 501 characters are refused; emptied, the note is gone", () => ChatRun(async (dir, problems) =>
        {
            var seen = new List<string>();
            var rt = ChatRuntime(dir, new WaitingModel(user => { lock (seen) seen.Add(user); return Task.FromResult(Says("好的。")); }));
            await rt.ChatReplyAsync("别处的话 QUOKKA 是什么");
            rt.Conversations.Rename(rt.CurrentConversation ?? 0, "标题 WOMBAT");
            rt.ResetConversation();
            var first = await rt.ChatReplyAsync("什么是进程");
            if (!rt.Conversations.SetNote(first.MessageId ?? 0, "批注 NUMBAT", DateTimeOffset.Now)) problems.Add("the note was not saved");
            rt.Conversations.SetStar(first.MessageId ?? 0, true);
            lock (seen) seen.Clear();
            await rt.ChatReplyAsync("什么是线程");
            var id = rt.CurrentConversation ?? 0;
            rt.ResetConversation();
            rt.OpenConversation(id);
            await rt.ChatReplyAsync("它们有什么区别");
            if (seen.Count == 0 || !seen.Any(s => s.Contains("什么是进程", StringComparison.Ordinal))) problems.Add("the model got no background, so the check says nothing");
            foreach (var word in new[] { "NUMBAT", "WOMBAT", "QUOKKA" })
                if (seen.Any(s => s.Contains(word, StringComparison.Ordinal))) problems.Add(word + " reached the model");
            if (rt.Conversations.SetNote(first.MessageId ?? 0, new string('批', 501), DateTimeOffset.Now)) problems.Add("501 characters were saved");
            if (!rt.Conversations.SetNote(first.MessageId ?? 0, new string('批', 500), DateTimeOffset.Now)) problems.Add("500 characters were refused");
            if (!rt.Conversations.SetNote(first.MessageId ?? 0, " ", DateTimeOffset.Now) || rt.Conversations.Messages(id).Messages[1].Note is not null) problems.Add("the emptied note is still there");
        }));

        await Check("chat 1-5 S14 (R34): search finds a word of an answer and a word of a note, in Chinese and in English, every word needed, the newest first; nothing after a clear", () => ChatRun(async (dir, problems) =>
        {
            var rt = ChatRuntime(dir, null);
            var a = rt.Conversations.Append(null, Said("什么是 QUOKKA"), Told("一种 短尾矮袋鼠，lives in Australia"))!;
            var b = rt.Conversations.Append(null, Said("第二段"), Told("答"))!;
            rt.Conversations.SetNote(b.AnswerId, "老师说 短尾矮袋鼠 会考 numbat", DateTimeOffset.Now);
            async Task<string> Find(string words) => string.Join(" ", (await rt.Search.SearchAsync(words)).Where(h => h.Kind == SearchKind.Chat).Select(h => h.Ref));
            var one = $"{a.ConversationId}:{a.AnswerId}";
            var two = $"{b.ConversationId}:{b.AnswerId}";
            foreach (var (words, want) in new[] { ("短尾矮袋鼠", $"{two} {one}"), ("australia", one), ("NUMBAT", two), ("短尾矮袋鼠 australia", one), ("100%", "") })
                if (await Find(words) is var got && got != want) problems.Add($"{words}: {got}, not {want}");
            var hit = (await rt.Search.SearchAsync("numbat")).Single(h => h.Kind == SearchKind.Chat);
            if (hit is not { Title: "老师说 短尾矮袋鼠 会考 numbat", Detail: "第二段", Date: not null, Start: not null }) problems.Add("the row: " + hit);
            rt.ClearConversations();
            if (await Find("短尾矮袋鼠") is { Length: > 0 } left) problems.Add("after the clear: " + left);
        }));

        await Check("chat 1-5 S15 (R13): no tool, the MCP services' included, names or returns a saved conversation; fs.read refuses the database file", () => ChatRun(async (dir, problems) =>
        {
            var rt = ChatRuntime(dir, null);
            rt.Conversations.Append(null, Said("什么是 QUOKKA"), Told("QUOKKA 是一种动物"));
            var tools = rt.Tools.All.Select(t => t.Describe()).ToList();
            foreach (var t in tools)
                if ((t.Name + " " + t.Description).Contains("conversation", StringComparison.OrdinalIgnoreCase)) problems.Add("a tool speaks of conversations: " + t.Name);
            await using (var layer = await McpToolLayer.StartAsync(rt.Tools))
            {
                var offered = layer.Services.SelectMany(s => s.Tools).Except(tools.Select(t => t.Name)).ToList();
                if (offered.Count > 0) problems.Add("only over MCP: " + string.Join(", ", offered));
                foreach (var name in new[] { "raw.search", "raw.list", "kb.search", "sandbox.read" }.Where(n => rt.Tools.Find(n) is not null))
                {
                    var read = await layer.InvokeAsync(name, new Dictionary<string, string> { ["query"] = "QUOKKA" });
                    // what was asked for may be repeated; the answer's own words may not
                    if (read.Content.Contains("是一种动物", StringComparison.Ordinal)) problems.Add(name + " returns a saved answer");
                }
            }

            var db = Path.Combine(dir, "state", "cognicustos.db");
            var file = await rt.Tools.InvokeAsync("fs.read", new Dictionary<string, string> { ["path"] = db });
            if (file.Ok || !File.Exists(db)) problems.Add("fs.read read the database");
        }));

        await Check("chat 1-5 S16 (R35, R36): a mail was asked about; after 清除读到的原文 no saved conversation has its title or its text, the answer says it was cleared, the question, the star and the note stay, other answers are untouched and the background follows", () => ChatRun(async (dir, problems) =>
        {
            const string Title = "Quiet marsupial seminar", Body = "Purple lanterns hum behind the hall";
            var rt = ChatRuntime(dir, new ScriptedChatProvider(Says("普通的回答。"),
                """{"action":"tool","tool":"raw.search","args":{"query":"seminar"}}""", Says("The mail says: " + Title + ". " + Body + "."), Says("后面的回答。")));
            var inbox = Path.Combine(dir, "mail");
            Directory.CreateDirectory(inbox);
            File.WriteAllText(Path.Combine(inbox, "1.eml"),
                $"From: Course Office <office@example.edu>\r\nSubject: {Title}\r\nDate: {SentOn(-1, 9)}\r\nMessage-ID: <s16@example.edu>\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n{Body}.\r\n");
            SettingsStore.Save(rt.SettingsPath, SettingsStore.Load(rt.SettingsPath) with { InboxPath = inbox, LastFetchDate = "2000-01-01" });
            rt.SetMailFolder(inbox);
            await rt.RunMailReadAsync();
            await rt.ChatReplyAsync("什么是进程");
            var asked = await rt.ChatReplyAsync("Use raw.search to find what the seminar mail says");
            await rt.ChatReplyAsync("什么是线程");
            var id = rt.CurrentConversation ?? 0;
            string Kept()
            {
                using var conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(dir, "state", "cognicustos.db"));
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT group_concat(text || ' ' || COALESCE(extra, '') || ' ' || COALESCE(note, ''), char(10)) FROM conversation_messages;";
                return cmd.ExecuteScalar() as string ?? string.Empty;
            }

            if (!Kept().Contains(Body, StringComparison.Ordinal) || !rt.BackgroundForTests(false).Contains(Body, StringComparison.Ordinal)) problems.Add("the mail was not in the answer, so the check says nothing: " + asked.Answer);
            if (rt.Conversations.Messages(id).Messages[3].Extra?.Tools?.Contains("raw.search") != true) problems.Add("the tool was not noted (R35)");
            rt.Conversations.SetStar(asked.MessageId ?? 0, true);
            rt.Conversations.SetNote(asked.MessageId ?? 0, "记得去", DateTimeOffset.Now);
            var cleared = rt.ClearReadText("（原文已清除）");
            if (!cleared.Ok) problems.Add("not cleared");
            var kept = Kept();
            if (kept.Contains(Title, StringComparison.Ordinal) || kept.Contains(Body, StringComparison.Ordinal)) problems.Add("still there: " + kept);
            var rows = rt.Conversations.Messages(id).Messages;
            if (rows[2].Text != "Use raw.search to find what the seminar mail says") problems.Add("the question: " + rows[2].Text);
            if (rows[3] is not { Starred: true, Note: "记得去", Extra: { State: "cleared", Sources: null, Notes: null, Turn: null } } || rows[3].Text != SandboxStore.AnswerCleared) problems.Add("the answer: " + rows[3]);
            if (rows[1].Text != "普通的回答。" || rows[5].Text != "后面的回答。") problems.Add("another answer changed");
            var background = rt.BackgroundForTests(false);
            if (background.Contains(Body, StringComparison.Ordinal) || !background.Contains("普通的回答", StringComparison.Ordinal)) problems.Add("the background: " + background);
        }));
    }
}
