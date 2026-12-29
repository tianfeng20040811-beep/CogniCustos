using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>What the walk through the real window found on 12-23 (coordinator, records 04 to 34): each finding with the sentences that showed it, and others like them.</summary>
internal static partial class Program
{
    /// <summary>A model on this computer that answers none of the small questions in time and reads every sentence as something to add.</summary>
    private sealed class NoOpinion(string frame, string text) : IConstrainedModelProvider
    {
        public int Asked { get; private set; }
        public string Id => "ollama:qwen2.5:7b";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult(text);
        public Task<float[]> EmbedAsync(string text1, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            Asked++;
            if (!output.KeepPrefix) throw new TimeoutException("scripted");
            return Task.FromResult(frame);
        }
    }

    /// <summary>A model with a small window, as the built-in one: it refuses a prompt that does not fit, and can stop at its length limit. One character is one token.</summary>
    private sealed class SmallWindow(int room, string says, bool stops, int system) : IModelProvider
    {
        public string Id => "builtin:small-window";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string systemPrompt, string user, CancellationToken ct = default)
        {
            var needs = system + user.Length + 50;
            if (needs > room) throw new PromptTooLongException(needs, room);
            if (stops) AnswerMarks.Current?.Stopped.Add(says);
            return Task.FromResult(says);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult<float[]>([]);
    }

    private static async Task RealWindowChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        await Check("real window (12-23) 16, 23, 24: what is on these few days, tomorrow and the day after, this week and next is read by the program, every day of it; what is about something else is not", () =>
        {
            var today = new DateTime(2026, 12, 17);   // a Thursday
            string Span(int from, int to) => string.Join(" ", Enumerable.Range(from, to - from + 1));
            var cases = new (string Said, string? Days)[]
            {
                ("这几天我都有啥事儿", Span(17, 23)), ("这几天我还有啥子安排", Span(17, 23)), ("明后两天我有啥要忙的", "18 19"), ("问一下这周和下周我还有什么安排", Span(17, 27)), ("这周和下周我还有什么安排", Span(17, 27)), ("明后两天有什么安排", "18 19"), ("明后天有事吗", "18 19"),
                ("今明两天有啥事", "17 18"), ("最近有啥安排啊", Span(17, 23)), ("接下来几天忙不忙", Span(17, 23)), ("这两天有事儿吗", "17 18 19"), ("这几天有什么事要做", Span(17, 23)), ("这几天有没有什么安排", Span(17, 23)),
                ("下周有啥安排呀", Span(21, 27)), ("明天和下周有什么安排", "18 " + Span(21, 27)), ("这周末和下周有什么安排", Span(19, 27)), ("下下周有什么安排", "28 29 30 31 1 2 3"), ("未来一周有什么安排", Span(17, 23)), ("这一周我有哪些事", Span(17, 20)),
                ("明天上午和晚上有空吗", "18"), ("下周的周三有什么安排", "23"), ("what's on this week and next", Span(17, 27)), ("what have I got on the next few days", Span(17, 23)), ("am I busy these few days", Span(17, 23)),
                ("anything on in the next two days", "17 18 19"), ("what's coming up this week", Span(17, 20)), ("do I have anything on this weekend and next week", Span(19, 27)), ("what's on Friday next week", "25"),
                ("最近有什么好看的电影", null), ("最近有什么邮件", null), ("你最近忙吗", null), ("最近忙吗", null), ("最近在干什么", null), ("接下来要做什么", null), ("这两天学校有什么活动", null), ("图书馆最近有什么安排", null), ("这几天天气怎么样", null),
                ("这周和下周的讲义讲什么", null), ("明后天要带什么", null), ("what's coming up in chapter 3", null), ("未来三十天有什么安排", null), ("最近天气怎么样", null), ("这几天帮我安排复习", null),
            };
            var wrong = cases.Select(c => (c, Got: DayAsked.Read(c.Said, today) is { } a ? string.Join(" ", a.Days.Select(d => d.Day)) : null)).Where(x => x.Got != x.c.Days).Select(x => $"{x.c.Said} -> {x.Got ?? "none"}").ToList();
            var asChange = cases.Where(c => c.Days is not null && CogniCustosRuntime.IsChangeRequest(c.Said)).Select(c => c.Said).ToList();
            Console.WriteLine($"      {cases.Length} questions, wrong: {string.Join(" | ", wrong)}; taken for a change: {string.Join(" | ", asChange)}");
            return Task.FromResult(wrong.Count == 0 && asChange.Count == 0);
        });

        await Check("real window (12-23) 16: an answer about the student's own days with an hour or a day that none of their plans has is replaced by what the calendar holds, in the conversation too; one that is right but was not looked up as well", async () =>
        {
            var folder = Own("own-days");
            try
            {
                async Task<(ChatReply Reply, string Kept)> Ask(string said, string answer, bool materials = false)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.FrameClock = () => new DateTime(2026, 12, 23, 22, 0, 0);
                    await runtime.Schedule.AddAsync("2026-12-25", "16:30", "17:30", "要跟组员碰个头", null);
                    await runtime.Schedule.AddAsync("2026-12-28", "09:00", "10:00", "数学辅导课", null);
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", J("ask"), id: "ollama:pick-test:1.5b") { Says = answer });
                    var reply = await runtime.ChatReplyAsync(said);
                    return (reply, runtime.LastRememberedAnswerForTests());
                }

                const string made = "你在12月26日早上8:00到10:00有周五碰头会，地点是会议室。";
                var (one, kept) = await Ask("这几天我都有什么安排要去学校弄的", made);
                var replaced = one.ByProgram && one.Answer.Contains("要跟组员碰个头") && one.Answer.Contains("数学辅导课") && !one.Answer.Contains("8:00") && kept == one.Answer;
                var (right, _) = await Ask("这几天我都有什么安排要去学校弄的", "12月25日 16:30 要跟组员碰头，12月28日 09:00 有数学辅导课。");
                // W19 (12-24): it was right, and still nothing had been looked up for it: the calendar is read out here as well
                var stays = right.ByProgram && right.Answer.Contains("要跟组员碰个头") && right.Answer.Contains("数学辅导课");
                // not about what is on: how to plan, what to bring, no word of the student's own
                var (how, _) = await Ask("我这几天的复习该怎么安排比较好", "可以每天19:00复习一章。");
                var (other, _) = await Ask("图书馆这几天有什么安排给新生的讲座", "图书馆12月26日 14:00有讲座。");
                Console.WriteLine($"      '{one.Answer.Replace("\n", " / ")}'; a right one read from the calendar too {stays}; how-to '{how.Answer.Split('\n')[0]}'; other '{other.Answer.Split('\n')[0]}'");
                return replaced && stays && how.Answer.StartsWith("可以每天", StringComparison.Ordinal) && other.Answer.StartsWith("图书馆12月26日", StringComparison.Ordinal);
            }
            finally { Drop(folder); }
        });

        await Check("real window (12-23) 08, 34: a card that was ignored is done with: the next sentence about something else brings nothing back, wherever it was ignored; a card still waiting, and a confirmed one, are as before", async () =>
        {
            var folder = Own("ignored");
            try
            {
                var wrong = new List<string>();
                async Task<CogniCustosRuntime> Waiting(params string[] frames)
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 23, 22, 0, 0);
                    await rt.Schedule.AddAsync("2026-12-25", "16:30", "17:30", "要跟组员碰个头", null);
                    rt.AddModel(new FrameModel([J("add", date: "周日", time: "上午十点", title: "体检"), .. frames]));
                    await rt.ChatReplyAsync("周日上午十点体检，帮我排进去");
                    if (rt.Gate.Pending().Count != 1) wrong.Add("no card to begin with");
                    return rt;
                }

                foreach (var (how, said) in new[] { ("button", "周五碰头那个往后挪一个小时"), ("card", "周五碰头那个往后挪一个小时"), ("button", "改成下午四点"), ("card", "make it 4 pm"), ("card", "推迟到周五") })
                {
                    var rt = await Waiting(J("change", date: "周五", title: "碰头"), J("change"));
                    if (how == "button") await rt.ChatChoiceAsync($"f{rt.CurrentFrame!.Id}:drop", "忽略这一条"); else rt.Gate.Reject(rt.Gate.Pending()[0].Id);
                    var reply = await rt.ChatReplyAsync(said);
                    if (rt.Gate.Pending().Count != 0 || reply.Answer.Contains("体检") || said.Contains("碰头") != reply.Answer.StartsWith("已改好：「要跟组员碰个头」", StringComparison.Ordinal))
                        wrong.Add($"{how}: {said} -> {rt.Gate.Pending().Count} waiting, '{reply.Answer}'");
                }

                // still waiting: the other thing is not it; its own change is
                var still = await Waiting(J("change", date: "周五", title: "碰头"), J("change"));
                var other = await still.ChatReplyAsync("周五碰头那个往后挪一个小时");
                if (still.Gate.Pending().FirstOrDefault(p => p.Target == "schedule.add") is not { Payload: var same } || !same.Contains("2026-12-27") || !still.Gate.All().Any(p => p is { Target: "schedule.update", Status: ProposalStatus.Approved } && p.Payload.Contains("17:30")) || !other.Answer.Contains("要跟组员碰个头")) wrong.Add($"waiting: '{other.Answer}'");
                still = await Waiting(J("change"));
                var later = await still.ChatReplyAsync("往后挪一个小时");
                if (still.Gate.Pending() is not [{ Payload: var moved }] || !moved.Contains("\"start\":\"11:00\"") || !moved.Contains("\"end\":\"12:00\"") || !later.Answer.Contains("11:00")) wrong.Add($"an hour later: '{later.Answer}'");

                // confirmed: it is an entry of the calendar by then, and moves at once (the user's rule of 12-24)
                var done = await Waiting(J("change", time: "三点"));
                done.Gate.Approve(done.Gate.Pending()[0].Id);
                var kept = await done.ChatReplyAsync("改成下午三点");
                if (!kept.Answer.StartsWith("已改好：「体检」现在是 12月27日 周日 15:00–16:00（原来是 12月27日 周日 10:00–11:00）", StringComparison.Ordinal) || done.Gate.Pending().Count != 0) wrong.Add($"confirmed: '{kept.Answer}'");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("real window (12-23) 11 to 15, 34: a change the student asks for is written at once, with a card that says when it was; no hour or day read is said with the time it has; nothing of that name is T40; never a question whose answer changes nothing", async () =>
        {
            var folder = Own("in-calendar");
            try
            {
                var wrong = new List<string>();
                var roots = new Dictionary<CogniCustosRuntime, string>();
                string dbOf(CogniCustosRuntime rt) => Directory.EnumerateFiles(roots[rt], "cognicustos.db", SearchOption.AllDirectories).First();
                CogniCustosRuntime Days(string friday, params string[] frames)
                {
                    var root = Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]);
                    var rt = CogniCustosRuntime.Create(root);
                    roots[rt] = root;
                    rt.FrameClock = () => new DateTime(2026, 12, 23, 22, 0, 0);
                    rt.Schedule.AddAsync("2026-12-25", "16:30", "17:30", friday, null).GetAwaiter().GetResult();
                    rt.Schedule.AddAsync("2026-12-28", "09:00", "10:00", "数学辅导课", null).GetAwaiter().GetResult();
                    rt.AddModel(new FrameModel(frames.Length == 0 ? [J("change", title: "碰头")] : frames));
                    return rt;
                }

                static Proposal? Written(CogniCustosRuntime rt) => rt.Gate.All().Where(p => p is { Target: "schedule.update", Status: ProposalStatus.Approved }).MaxBy(p => p.DecidedAt);
                static string Card(CogniCustosRuntime rt) => Written(rt) is { Changes: [{ Payload: var p }] } && System.Text.Json.Nodes.JsonNode.Parse(p) is { } n
                    ? $"{n["title"]} {n["date"]} {n["start"]}-{n["end"]}" : $"{rt.Gate.Pending().Count} waiting";
                foreach (var (said, card) in new (string, string?)[]
                {
                    ("把周五跟组员碰头改到下午五点半", "要跟组员碰个头 2026-12-25 17:30-18:30"), ("周五要跟组员碰个头改成下午5点30", "要跟组员碰个头 2026-12-25 17:30-18:30"), ("周五碰头那个往后挪一个小时", "要跟组员碰个头 2026-12-25 17:30-18:30"),
                    ("把跟组员碰头改到周六", "要跟组员碰个头 2026-12-26 16:30-17:30"), ("把周五的碰头改到周六下午三点", "要跟组员碰个头 2026-12-26 15:00-16:00"), ("把碰头改到下午三点", "要跟组员碰个头 2026-12-25 15:00-16:00"),
                    ("把辅导课推迟到周三", "数学辅导课 2026-12-30 09:00-10:00"), ("数学辅导课改成下午三点", "数学辅导课 2026-12-28 15:00-16:00"), ("把辅导课提前半小时", "数学辅导课 2026-12-28 08:30-09:30"), ("把辅导课往后推两天", "数学辅导课 2026-12-30 09:00-10:00"),
                    ("Move Friday's team catch-up to 5:30 pm", "Team catch-up 2026-12-25 17:30-18:30"), ("Push the team catch-up back an hour", "Team catch-up 2026-12-25 17:30-18:30"), ("Bring the team catch-up forward by half an hour", "Team catch-up 2026-12-25 16:00-17:00"),
                    ("把小组讨论改到周六下午三点", null), ("牙医那个往后挪一个小时", null), ("周五要跟组员碰个头，改天再约吃饭", null), ("把碰头改一下", null), ("把碰头改到周五下午四点半", null),
                })
                {
                    var rt = Days(said[0] < 0x80 ? "Team catch-up" : "要跟组员碰个头");
                    var reply = await rt.ChatReplyAsync(said);
                    var told = reply.Answer.Contains("原来是") || reply.Answer.Contains("(it was");
                    if (rt.Gate.Pending().Count != 0 || (card is null ? Written(rt) is not null || told : Card(rt) != card || !told || reply.Cards is not [_])) wrong.Add($"{said} -> {Card(rt)}; '{reply.Answer.Replace("\n", " / ")}'");
                    if (reply.Answer.Contains("要改它吗")) wrong.Add($"{said} -> asked '{reply.Answer}'");
                    var now = (await rt.Schedule.ListRangeAsync("2026-12-01", "2027-01-31")).Select(b => $"{b.Title} {b.Date} {b.Start}-{b.End}").ToList();
                    if (now.Count != 2 || (card is null ? !now.Any(b => b.EndsWith("2026-12-25 16:30-17:30", StringComparison.Ordinal)) : !now.Contains(card))) wrong.Add($"{said}: the calendar has " + string.Join(", ", now));
                }

                // nothing read: when it is now, and the next sentence may say it
                var later = Days("要跟组员碰个头", J("change", title: "碰头"), J("change", date: "周六", time: "下午三点"));
                var when = await later.ChatReplyAsync("把碰头改一下");
                if (!when.Answer.Contains("12月25日 周五 16:30–17:30") || when.Actions is not [{ Id: "cal:day:2026-12-25" }]) wrong.Add($"T53: '{when.Answer}'");
                await later.ChatReplyAsync("周六下午三点吧");
                if (Card(later) != "要跟组员碰个头 2026-12-26 15:00-16:00") wrong.Add("after T53: " + Card(later));
                // another day alone is for the same entry; the old one is archived each time
                await later.ChatReplyAsync("改到周日");
                if (Card(later) != "要跟组员碰个头 2026-12-27 15:00-16:00") wrong.Add("again: " + Card(later));
                var after = await later.Schedule.ListRangeAsync("2026-12-01", "2027-01-31");
                if (later.Gate.Pending().Count != 0 || after.Count != 2 || after.Count(b => b is { Date: "2026-12-27", Start: "15:00", End: "16:00", Title: "要跟组员碰个头" }) != 1) wrong.Add("confirmed: " + string.Join(", ", after.Select(b => $"{b.Date} {b.Start} {b.Title}")));
                using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbOf(later)};Pooling=False"))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT date || ' ' || start || ' ' || archived_reason FROM schedule_blocks WHERE archived_at IS NOT NULL;";
                    if (cmd.ExecuteScalar() as string != "2026-12-25 16:30 changed in the chat") wrong.Add("archive: " + cmd.ExecuteScalar());
                }

                // deleted on the Calendar page while its card waited: the card says so, in words
                var gone = Days("要跟组员碰个头");
                await gone.ChatReplyAsync("听说跟组员碰头改到周六了，帮我改一下");   // only heard: it waits
                var entry = (await gone.Schedule.ListRangeAsync("2026-12-25", "2026-12-25"))[0];
                await gone.Schedule.ArchiveAsync(entry.Id, "test");
                var preview = gone.Gate.Preview(gone.Gate.Pending()[0].Id);
                if (preview.Ok || preview.Problem is not { } problem || problem.Contains('#') || ApprovalGate.Gone(gone.Gate.Approve(gone.Gate.Pending()[0].Id).Content) is null) wrong.Add("gone: " + preview.Problem);

                // the same name on a card that waits: that card changes, as before
                var waits = CogniCustosRuntime.Create(Path.Combine(folder, "card"));
                waits.FrameClock = () => new DateTime(2026, 12, 23, 22, 0, 0);
                waits.AddModel(new FrameModel(J("add", date: "周五", time: "下午四点半", title: "跟组员碰头"), J("change", time: "下午五点半", title: "碰头")));
                await waits.ChatReplyAsync("周五下午四点半跟组员碰头");
                await waits.ChatReplyAsync("把周五跟组员碰头改到下午五点半");
                if (waits.Gate.Pending() is not [{ Payload: var w }] || !w.Contains("17:30")) wrong.Add("the waiting card did not change");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("12-23: what counts as only another day or hour after a change card (改到周日, 还是四点吧), and what is a thing of its own", () =>
        {
            string[] only = ["改到周日", "还是四点吧", "周六下午三点", "改成下午四点", "往后推一个小时", "那就周日吧", "推迟两天", "地点改到 DK1", "make it Sunday", "Saturday 3 pm", "an hour later", "change it to 5 pm", "那改到下周一上午十点吧", "提前半小时"];
            string[] own = ["明天下午三点看牙", "周日上午十点体检", "把辅导课改到周日", "周六有什么安排", "I have a quiz on Sunday", "周六下午三点和室友打球", "帮我写一条通知，说周五的讨论改到周六"];
            var wrong = only.Where(o => !CogniCustosRuntime.OnlyWhenForTests(o)).Concat(own.Where(CogniCustosRuntime.OnlyWhenForTests)).ToList();
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("real window (12-23): how far a thing is moved: an hour later, half an hour earlier; a clock time or a reminder lead is not that", () =>
        {
            static double? Minutes(string said) => CogniCustosRuntime.ShiftSaidForTests(said) is var (time, days) ? time.TotalMinutes + days * 1440 : null;
            var cases = new (string Said, double? Minutes)[]
            {
                ("推迟两天", 2880), ("往后推一周", 10080), ("提前一天", -1440), ("postpone it by two days", 2880), ("bring it forward by half an hour", -30), ("move it one hour later", 60), ("两天后推迟到四点", null),
                ("往后挪一个小时", 60), ("提前半小时", -30), ("推迟两个小时", 120), ("晚一个小时", 60), ("早半个小时", -30), ("往前挪一个半小时", -90), ("push it back an hour", 60), ("half an hour earlier", -30),
                ("推迟到四点", null), ("提前半小时提醒我", null), ("开一个小时", null), ("改成下午三点，一个小时", null), ("提前到周三", null),
            };
            var wrong = cases.Where(c => Minutes(c.Said) != c.Minutes).Select(c => $"{c.Said} -> {CogniCustosRuntime.ShiftSaidForTests(c.Said)}").ToList();
            Console.WriteLine($"      {cases.Length} sentences, wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        // a conversation with the frames the model wrote for each sentence: what stands under To confirm after the last one, and what was said
        async Task<(CogniCustosRuntime Runtime, ChatReply Last, string Card)> Talk(string folder, string[] frames, params string[] said)
        {
            var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
            rt.FrameClock = () => new DateTime(2026, 12, 23, 9, 0, 0);   // a Wednesday
            rt.AddModel(new FrameModel(frames));
            var last = ChatReply.Of("");
            foreach (var one in said) last = await rt.ChatReplyAsync(one);
            var card = string.Join(" + ", rt.Gate.Pending().Reverse().Select(p => System.Text.Json.Nodes.JsonNode.Parse(p.Payload) is { } n
                ? $"{n["title"]}{(n["place"] is { } at && at.ToString().Length > 0 ? " @" + at : "")} {n["date"] ?? n["due"]} {n["start"]}".TrimEnd() : "?"));
            return (rt, last, card);
        }

        await Check("real window (12-23) 04: morning, afternoon or tonight said with the day counts for the hour said after it; where it was not said of that thing, or does not go with the hour, 上午还是下午 is asked, and the typed answer is read", async () =>
        {
            var folder = Own("half-day");
            try
            {
                var wrong = new List<string>();
                foreach (var (first, date, title, then, hour, start) in new (string, string, string, string, string, string?)[]
                {
                    ("这周六上午看牙", "这周六", "看牙", "十点吧", "十点", "2026-12-26 10:00"), ("Dentist on Saturday afternoon", "Saturday", "Dentist", "at 3", "at 3", "2026-12-26 15:00"), ("今晚组会", "今晚", "组会", "八点", "八点", "2026-12-23 20:00"),
                    ("周六上午看牙", "周六", "看牙", "三点", "三点", null), ("我上午有课，周六去看牙", "周六", "看牙", "十点", "十点", "2026-12-26 10:00"), ("早上好，周六开会", "周六", "开会", "九点", "九点", null), ("周六下午茶", "周六", "下午茶", "三点", "三点", "2026-12-26 15:00"),
                })
                {
                    var (_, last, card) = await Talk(folder, [J("add", date: date, title: title), J("supply", time: hour)], first, then);
                    var asked = last.Answer.Contains("上午") && last.Answer.Contains("下午") && last.Actions is { Count: 2 };
                    if (start is null ? card.Length > 0 || !asked : !card.EndsWith(start, StringComparison.Ordinal)) wrong.Add($"{first}, {then} -> '{card}' '{last.Answer}'");
                }

                var (_, said, answered) = await Talk(folder, [J("add", date: "周六", title: "看牙"), J("supply", time: "三点"), J("chat")], "周六看牙", "三点", "下午吧");
                if (!answered.EndsWith("2026-12-26 15:00", StringComparison.Ordinal)) wrong.Add($"三点, 下午吧 -> '{answered}' '{said.Answer}'");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("real window (12-23) 05, 07, 43, 44: the name on a card has no day word, no 要 or 约了 in front and no leftover of the request; a name that only looks like it stays whole", async () =>
        {
            var folder = Own("titles");
            try
            {
                var wrong = new List<string>();
                foreach (var (said, frame, card) in new (string, string, string)[]
                {
                    ("明天晚上八点线上开会", J("add", date: "明天", time: "晚上八点", title: "明天线上开会"), "线上开会 @线上 2026-12-24 20:00"),
                    ("明天下午三点「明天会更好」合唱", J("add", date: "明天", time: "下午三点", title: "「明天会更好」合唱"), "「明天会更好」合唱 2026-12-24 15:00"),
                    ("明天下午三点要跟组员碰个头", J("add", date: "明天", time: "下午三点", title: "要跟组员碰个头"), "跟组员碰个头 2026-12-24 15:00"),
                    ("后天上午十点我还约了看牙", J("add", date: "后天", time: "上午十点", title: "我还约了看牙"), "看牙 2026-12-25 10:00"),
                    ("29号下午三点我约了室友打球", J("add", date: "29号", time: "下午三点", title: "29号 约了室友打球"), "和室友打球 2026-12-29 15:00"),
                    ("另外记个待办：下周三之前把统计第二章习题写完", J("add", "task", date: "下周三", title: "另外 之前把统计第二章习题写完"), "把统计第二章习题写完 2026-12-30"),
                    ("明天下午三点本月之星评选", J("add", date: "明天", time: "下午三点", title: "本月之星评选"), "本月之星评选 2026-12-24 15:00"),
                })
                {
                    var (_, last, got) = await Talk(folder, [frame], said);
                    if (got != card) wrong.Add($"{said} -> '{got}' '{last.Answer.Split('\n')[0]}'");
                }

                foreach (var name in new[] { "要点整理", "约了导师", "原子物理课", "还书", "要闻讨论会", "前端作业", "之前的录音整理" })
                    if (CogniCustosRuntime.NameInForTests(name) != name) wrong.Add($"{name} -> {CogniCustosRuntime.NameInForTests(name)}");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("real window (12-23) 27: a number or a dot in front of a line of a list is not its name, and a place said in the line is the place; a name with a number in it stays", () =>
        {
            var today = new DateTime(2026, 12, 23);
            var wrong = new List<string>();
            foreach (var (line, title, place) in new (string, string, string?)[]
            {
                ("1. 12月29日上午10点在第二教学楼305开班会", "开班会", "第二教学楼305"), ("2. 12月30日下午3点 英语角 学生中心", "英语角", "学生中心"), ("1.12月29日上午10点开班会", "开班会", null), ("1、12月29日上午10点开班会", "开班会", null),
                ("(1) 12月29日上午10点开班会", "开班会", null), ("① 12月29日上午10点开班会", "开班会", null), ("• 12月29日上午10点开班会", "开班会", null), ("一、12月29日上午10点开班会", "开班会", null), ("第一，12月29日上午10点开班会", "开班会", null),
                ("12月29日上午10点 1.5 小时讲座", "1.5 小时讲座", null), ("12月29日上午10点 3D 打印讲座", "3D 打印讲座", null), ("12月29日上午10点 一、二班合影", "一、二班合影", null), ("2nd rehearsal 29 December 10 am", "2nd rehearsal", null),
            })
                foreach (var kind in new[] { "image", "text" })
                    if (ImageEvents.Find(line, today, kind).First is not { } item || item.Title != title || (string.IsNullOrEmpty(item.Place) ? null : item.Place) != place)
                        wrong.Add($"{kind} {line} -> {ImageEvents.Find(line, today, kind).First?.Title} @{ImageEvents.Find(line, today, kind).First?.Place}");
            // each item of a list keeps its own place
            var both = ImageEvents.Find("班级通知\n1. 12月29日上午10点 班会\n地点：第二教学楼305\n2. 12月30日下午3点 英语角\n地点：学生中心", today, "text").Futures ?? [];
            if (both is not [{ Place: "第二教学楼305" }, { Place: "学生中心" }]) wrong.Add("own places: " + string.Join(", ", both.Select(b => $"{b.Title} @{b.Place}")));
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("real window (12-23): a hand-in at 23:59 on a picture or in a pasted text is a task due then, as a typed one is; an hour in the day stays an entry", async () =>
        {
            var folder = Own("night-due");
            try
            {
                var wrong = new List<string>();
                foreach (var (text, want) in new[]
                {
                    ("实验报告 12月28日 23:59 交", "tasks.add 实验报告 2026-12-28 23:59"), ("Lab report due 28 December, 11:59 pm", "tasks.add Lab report 2026-12-28 23:59"), ("实验课 12月28日 下午2点 DK2", "schedule.add 实验课 2026-12-28 14:00"),
                    ("实验报告 12月28日 23:59 交\n读书笔记 12月30日 23:59 交", "tasks.add 实验报告 2026-12-28 23:59 + tasks.add 读书笔记 2026-12-30 23:59"),
                })
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 23, 9, 0, 0);
                    rt.Vision = new FakeVision(text);
                    rt.AddModel(new FrameModel(J("add", all: true), J("add", all: true)));
                    var reply = await rt.ChatReplyWithImageAsync("帮我加进日历", await rt.ReadImageAsync(TinyPng));
                    if (rt.Gate.Pending().Count == 0 && reply.Actions?.FirstOrDefault(a => a.Id.EndsWith(":all", StringComparison.Ordinal)) is { } all) reply = await rt.ChatChoiceAsync(all.Id, all.Label);
                    var got = string.Join(" + ", rt.Gate.Pending().Reverse().Select(p => System.Text.Json.Nodes.JsonNode.Parse(p.Payload) is { } n ? $"{p.Target} {n["title"]} {n["due"] ?? n["date"] + " " + n["start"]}" : "?"));
                    if (got != want) wrong.Add($"{text.Replace("\n", " / ")} -> '{got}' '{reply.Answer.Replace("\n", " / ")}'");
                    if (reply.Actions?.FirstOrDefault(a => a.Id.EndsWith(":ok", StringComparison.Ordinal)) is not { } ok) wrong.Add("no button to confirm");
                    else
                    {
                        var done = await rt.ChatChoiceAsync(ok.Id, ok.Label);
                        if ((await rt.Tasks.ListAsync()).Count + (await rt.Schedule.ListRangeAsync("2026-12-01", "2027-01-31")).Count != want.Split(" + ").Length || rt.Gate.Pending().Count != 0) wrong.Add($"{text}: confirmed '{done.Answer}'");
                    }
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("real window (12-23) 48: an entry named with no day is found for a deletion, on the small model too; 52: 「那第二件是在哪儿」 is a line of the list just given, and with nothing said before it is asked which is meant", async () =>
        {
            var folder = Own("named");
            try
            {
                var wrong = new List<string>();
                async Task<CogniCustosRuntime> Two(params string[] frames)
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 23, 22, 0, 0);
                    await rt.Schedule.AddAsync("2026-12-25", "16:30", "17:30", "要跟组员碰个头", null);
                    await rt.Schedule.AddAsync("2026-12-28", "09:00", "10:00", "数学辅导课 @DK2", null);
                    rt.AddModel(new FrameModel(frames));
                    return rt;
                }

                foreach (var act in new[] { "cancel", "ask", "chat", "change" })
                {
                    var rt = await Two(J(act, title: "数学辅导课"));
                    var reply = await rt.ChatReplyAsync("把数学辅导课删了");
                    if (!reply.Answer.Contains("数学辅导课 @DK2") || !reply.Answer.Contains("我没有删任何东西") || reply.Actions is not [{ Id: "cal:day:2026-12-28" }, ..]) wrong.Add($"{act}: '{reply.Answer.Replace("\n", " / ")}'");
                }

                foreach (var said in new[] { "那第二件是在哪儿", "第二件在哪", "第三个是几点", "where is the second one?" })
                {
                    var none = await Two(J("ask"));
                    var reply = await none.ChatReplyAsync(said);
                    if (!reply.ByProgram || !(reply.Answer.Contains("你说的是哪件事") || reply.Answer.Contains("Which one do you mean"))) wrong.Add($"new chat, {said} -> '{reply.Answer}'");
                    var after = await Two(J("ask"));
                    await after.ChatReplyAsync("这几天我都有啥事儿");
                    var second = await after.ChatReplyAsync(said);
                    if (said.Contains('三') ? !second.Answer.Contains("只列了 2 条") : !second.Answer.Contains("数学辅导课 @DK2")) wrong.Add($"after a list, {said} -> '{second.Answer}'");
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("real window (12-23) 50, 51: every Thursday at seven: the calendar repeats nothing, so the next one goes under To confirm and the answer says it is only that one; every day likewise (W20, 12-24)", async () =>
        {
            var folder = Own("weekly");
            try
            {
                var wrong = new List<string>();
                foreach (var (said, frame, card) in new (string, string, string?)[]
                {
                    ("每周四晚上七点有社团活动，帮我排上", J("add", date: "每周四", time: "晚上七点", title: "社团活动"), "社团活动 2026-12-24 19:00"), ("每周二下午四点我要去健身房，帮我记到日历里", J("add", date: "每周二", time: "下午四点", title: "去健身房"), "去健身房 2026-12-29 16:00"),
                    ("Add yoga every Tuesday at 6 pm", J("add", date: "every Tuesday", time: "6 pm", title: "yoga"), "yoga 2026-12-29 18:00"), ("每天早上七点跑步，帮我排上", J("add", date: "每天", time: "早上七点", title: "跑步"), "跑步 2026-12-24 07:00"), ("周四晚上七点有社团活动，帮我排上", J("add", date: "周四", time: "晚上七点", title: "社团活动"), "社团活动 2026-12-24 19:00"),
                })
                {
                    var (_, last, got) = await Talk(folder, [frame], said);
                    var once = last.Answer.Contains("先放最近的一次") || last.Answer.Contains("This is the next one only");
                    if (card is null ? got.Length > 0 || !last.Answer.Contains("每天重复现在还做不了") || !last.Answer.Contains("哪一天") : got != card || once != (said.Contains('每') || said.Contains("every"))) wrong.Add($"{said} -> '{got}' '{last.Answer.Replace("\n", " / ")}'");
                }

                var reads = new (string, string?)[] { ("每周三次", null), ("每个周五下午", "周五"), ("on Mondays at 3", "Monday"), ("每周四次", null), ("each Friday morning", "Friday") };
                foreach (var (said, day) in reads)
                    if (IntentFrame.WeeklyAsOnce(said)?.Day != day) wrong.Add($"{said} -> {IntentFrame.WeeklyAsOnce(said)?.Day}");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("real window (12-23) 29 to 32, 46, 47: a notice or a mail to be written is written, whatever waits and whatever days are in it, and the program says it can't send it; somebody else's notice of a move stays a move; 「再短一点」 on the small model is about the text just made", async () =>
        {
            var folder = Own("write");
            try
            {
                var wrong = new List<string>();
                string[] writes = ["帮我写一条通知，说周五的讨论改到周六", "帮我发封邮件给老师说我明天请假", "写个消息给组员：周五下午四点半的讨论改到周六", "帮我给导师写封邮件，说明天的会我去不了", "Write a message to my group saying the discussion on Friday is moved to Saturday", "please draft an email telling her that I will be late tomorrow", "Send a message to the group saying the quiz is on Monday"];
                string[] not = ["通知我周五的讨论改到周六", "老师通知周五的讨论改到周六", "把周五的讨论改到周六", "明天下午三点给老师发邮件", "老师发消息说周五的讨论改到周六", "提醒我明天给妈妈写信说生日的事", "帮我把发邮件给老师记到日历里", "周五之前要写一封信给系里", "He sent a message saying the quiz is moved to Monday", "Remind me to send an email saying thanks tomorrow"];
                wrong.AddRange(writes.Where(w => WorkNow.TextFor(w) is null).Select(w => "not read: " + w));
                wrong.AddRange(not.Where(n => WorkNow.TextFor(n) is not null).Select(n => $"taken for a text: {n} ({WorkNow.TextFor(n)})"));
                string[] rewords = ["再短一点", "再短一点，我要发群里", "正式一点", "改得客气一点吧", "能不能简单点", "make it shorter", "Can you make it more formal?", "a bit friendlier please"];
                string[] things = ["会议短一点", "把周五的会缩短一点", "短信", "正式的会是几点", "make the meeting shorter", "长城几点开门"];
                wrong.AddRange(rewords.Where(r => WorkNow.RewordsByForm(r) is null).Select(r => "not about the text: " + r));
                wrong.AddRange(things.Where(t => WorkNow.RewordsByForm(t) is not null).Select(t => "taken for the text: " + t));

                foreach (var id in new[] { "ollama:pick-test:1.5b", "ollama:pick-test:7b" })
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 23, 9, 0, 0);
                    var model = new GuideModel("""{"about_app": false}""", J("add", date: "周五", time: "下午四点半", title: "讨论"), id: id) { Says = "made-up answer" };
                    rt.AddModel(model);
                    await rt.ChatReplyAsync("周五下午四点半讨论");
                    var before = rt.Gate.Pending() is [{ Payload: var p }] ? p : "none";
                    model.Says = "各位同学：原定周五的讨论改到周六，请互相转告。";
                    var notice = await rt.ChatReplyAsync("帮我发一条通知给组员，说周五的讨论改到周六");
                    if (!notice.Answer.StartsWith("各位同学", StringComparison.Ordinal) || !notice.Notes.Any(n => n.Contains("我不能替你发"))) wrong.Add($"{id}: notice '{notice.Answer}' {string.Join(";", notice.Notes)}");
                    if ((rt.Gate.Pending() is [{ Payload: var q }] ? q : "none") != before) wrong.Add($"{id}: the card changed");
                    if (!id.EndsWith("1.5b", StringComparison.Ordinal)) continue;
                    model.Says = "周五讨论改到周六，请转告。";
                    var shorter = await rt.ChatReplyAsync("再短一点，我要发群里");
                    if (!shorter.Answer.StartsWith("周五讨论改到周六", StringComparison.Ordinal) || shorter.Route?.Basis != "text-back") wrong.Add($"shorter: '{shorter.Answer}' {shorter.Route?.Basis}");
                    // "it is done" is no notice: asked once more, then the student's own words (F9; before that "没有写好")
                    model.Says = "好的，我已将周五的讨论改到周六。";
                    var done = await rt.ChatReplyAsync("帮我写一条通知，说周五的讨论改到周六");
                    if (done.Answer != "周五的讨论改到周六。") wrong.Add($"only says done: '{done.Answer}'");
                }

                foreach (var said in new[] { "不是让你记日程，是让你帮我发邮件", "I'm not asking you to add an event, I want you to send an email" })
                {
                    var (rt, last, _) = await Talk(folder, [J("add", title: "发邮件"), J("add", title: "不是让你记日程")], "发邮件给老师", said);
                    if (rt.Gate.Pending().Count != 0 || !(last.Answer.Contains("没有记成日程") || last.Answer.Contains("nothing was put in the calendar")) || rt.CurrentFrame is not null) wrong.Add($"{said} -> '{last.Answer}'");
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("12-24: a long text of which the model got only the start and the end, and an answer that stopped at the length limit, are said to be so; one that fits, and a long memory cut, are not; too long after every cut is said in words", async () =>
        {
            var folder = Own("marks");
            try
            {
                var wrong = new List<string>();
                var text = string.Concat(Enumerable.Range(1, 60).Select(i => $"第{i}段讲的是数据库里第{i}种索引怎么建、什么时候用、有什么代价。"));
                async Task<ChatReply> Ask(int room, string says, bool stops, string said, int fixedPart = 200)
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.AddModel(new SmallWindow(room, says, stops, fixedPart));
                    return await rt.ChatReplyAsync(said);
                }

                var long1 = await Ask(1200, "索引能让查询变快，也要占地方。", false, "总结一下下面这段：" + text);
                if (!long1.Notes.Any(n => n.Contains("只读了开头和最后几行"))) wrong.Add("cut, not said: " + string.Join(";", long1.Notes));
                if (long1.Answer.Contains("tokens")) wrong.Add("inner words: " + long1.Answer);
                var fits = await Ask(100000, "索引能让查询变快，也要占地方。", false, "总结一下下面这段：" + text);
                if (fits.Notes.Any(n => n.Contains("只读了开头") || n.Contains("没有写完"))) wrong.Add("fits: " + string.Join(";", fits.Notes));
                var never = await Ask(100, "x", false, "总结一下下面这段：" + text, 5000);
                if (never.Answer.Contains("tokens") || !never.Answer.Contains("一次读不完")) wrong.Add("never fits: " + never.Answer);
                const string Speech = "各位同学大家好，欢迎来到我们社团的招新现场，我们社团成立于五年前，每周三晚上都会在活动室里一起练习";
                var stopped = await Ask(100000, Speech, true, "帮我写一篇 800 字的社团招新发言稿");
                if (!stopped.Notes.Any(n => n.Contains("后面没有写完"))) wrong.Add($"stopped, not said: '{stopped.Answer}' {string.Join(";", stopped.Notes)}");
                var whole = await Ask(100000, Speech + "。", false, "帮我写一篇 800 字的社团招新发言稿");
                if (whole.Notes.Any(n => n.Contains("后面没有写完"))) wrong.Add("whole: " + string.Join(";", whole.Notes));
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("12-24: an answer that says it sent, handed in or downloaded something is not shown: the program does none of these; what somebody else did, how it is done, and a text for others stay", async () =>
        {
            var folder = Own("sent");
            try
            {
                var wrong = new List<string>();
                foreach (var (said, answer, goes) in new[]
                {
                    ("帮我把报告交给王老师", "邮件已发送给王老师。", true), ("帮我把报告交给王老师", "好的，我已经帮你提交了报告。", true), ("hand in my report please", "I've submitted your report.", true), ("Send my report to the lecturer", "Your report has been sent.", true),
                    ("作业怎么交", "打开门户，点「提交」。作业已提交后会显示绿色的勾。", false), ("老师回我了吗", "老师已经发给你一封邮件。", false), ("什么是上传", "上传就是把文件从你的电脑送到服务器。", false), ("How do I submit it?", "Once you have submitted it, a tick is shown.", false),
                })
                {
                    if (goes != (CogniCustosRuntime.SentClaimForTests(answer.Split('。', '.')[0], said) || answer.Split('。').Any(p => CogniCustosRuntime.SentClaimForTests(p, said)))) wrong.Add($"read: {answer}");
                }

                var rt = CogniCustosRuntime.Create(Path.Combine(folder, "a"));
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"邮件已发送给王老师。"}"""));
                var reply = await rt.ChatReplyAsync("把我的报告发给王老师");
                if (reply.Answer.Contains("已发送") || !reply.Answer.Contains("我不能替你发送")) wrong.Add("shown: " + reply.Answer);
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("12-24 (acceptance of design 57): a translation asked for in as many words with its text beside it is one, also when the model gives no opinion; a day and a test is a plan on the built-in model too; the dates worked out for the model are not read out", async () =>
        {
            var folder = Own("a57");
            try
            {
                var wrong = new List<string>();
                foreach (var said in new[] { "翻译成英文：老师，我明天要去医院，能不能请假一天", "把「期中考试推迟到下周五」翻成英文", "Translate this into Chinese: the quiz on Friday is moved to Monday" })
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 23, 9, 0, 0);
                    var model = new NoOpinion(J("add", date: "明天", title: "去医院"), said[0] > 0x7F ? "Teacher, may I have tomorrow off? I have to go to the hospital." : "周五的小测改到周一。");
                    rt.AddModel(model);
                    var reply = await rt.ChatReplyAsync(said);
                    if (reply.Route?.Basis != "text-back" || rt.Gate.Pending().Count > 0 || model.Asked > 0) wrong.Add($"{said} -> {reply.Route?.Basis} asked {model.Asked} '{reply.Answer}'");
                }

                foreach (var said in new[] { "后天考线性代数", "周五交实验报告", "明天下午三点开组会", "下周一有个小测", "I have a quiz on Friday" })
                    if (!WorkNow.PlanByForm(said)) wrong.Add("no plan: " + said);
                foreach (var said in new[] { "明天考虑一下", "明天考数据结构，给我出五道题", "周五考什么", "后天天气怎么样", "明天交流会讲什么", "帮我写明天开会的开场白", "明天好累啊", "What is on Friday" })
                    if (WorkNow.PlanByForm(said)) wrong.Add("taken for a plan: " + said);
                var (_, last, card) = await Talk(folder, [J("ask")], "后天考线性代数");
                if (!last.Answer.Contains("线性代数") || !last.Answer.Contains("几点")) wrong.Add($"exam: '{last.Answer}' {card}");
                foreach (var (raw, kept) in new[]
                {
                    ("The library closes at 6 pm this Friday. (日期换算, already converted to today: this Friday → 2026-12-25 (Friday))..", "The library closes at 6 pm this Friday."),
                    ("周五交。（日期换算，已按今天算好：周五 → 2026-12-25（周五））", "周五交。"), ("北京时间（时间换算见附录）", "北京时间"), ("汇率换算（按今天）", "汇率换算（按今天）"),
                })
                    if (CogniCustosRuntime.WithoutInnerWords(raw) is var shown && shown != kept) wrong.Add($"left: {shown}");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("review 12-24: the same mail's reply task has one name in both languages; the search finds the words the window shows around a title", async () =>
        {
            var folder = Own("titles24");
            var before = PromptLanguage.Code;
            try
            {
                var wrong = new List<string>();
                var subject = string.Concat(Enumerable.Repeat("Lab report resubmission ", 5)).Trim();
                static string Clip(string text, int room) => SensitiveContentChecker.ClipSafely(text, room);
                var (zh, en) = (StoredTitles.Clipped("回复：" + subject, 55, Clip), StoredTitles.Clipped("Reply: " + subject, 55, Clip));
                if (StoredTitles.Show(zh, english: true) != en || en.Length > 64) wrong.Add($"{zh} | {en}");
                var rt = CogniCustosRuntime.Create(folder);
                await rt.Tasks.AddAsync("复习：Quiz 1", "2026-12-28");
                await rt.Tasks.AddAsync("Exam: Quiz 2", "2026-12-28");
                rt.Gate.ProposeSet("完成任务 #1：Quiz 1", "", [new Change(BuiltinTools.TargetTasksComplete, """{"id":1}""")]);
                async Task Finds(string language, string words, string title)
                {
                    PromptLanguage.Set(language);
                    var hits = await rt.Search.SearchAsync(words);
                    if (!hits.Any(h => h.Title == title)) wrong.Add($"{language} {words}: {string.Join(", ", hits.Select(h => h.Title))}");
                }

                await Finds("en-US", "revise quiz", "复习：Quiz 1");
                await Finds("en-US", "Complete task", "完成任务 #1：Quiz 1");
                await Finds("zh-CN", "考试", "Exam: Quiz 2");
                await Finds("zh-CN", "复习", "复习：Quiz 1");
                PromptLanguage.Set("en-US");
                if ((await rt.Search.SearchAsync("banana")).Count > 0 || (await rt.Search.SearchAsync("exam quiz 1")).Count > 0) wrong.Add("found what is not there");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { PromptLanguage.Set(before == "en" ? "en-US" : "zh-CN"); Drop(folder); }
        });

        await Check("a card from a picture or a pasted text keeps the day it was read against, so a relative day on it is told from that day", () =>
        {
            var today = new DateTime(2026, 12, 17);
            var item = ImageEvents.Find("数据库讲座 12月22日 下午2点 DK2", today).First!;
            var payload = ImageEvents.Payload(item);
            Console.WriteLine("      " + payload);
            return Task.FromResult(payload.Contains("\"anchor\":\"2026-12-17\""));
        });
    }
}
