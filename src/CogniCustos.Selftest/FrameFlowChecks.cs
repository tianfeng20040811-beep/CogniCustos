using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Batch A3 (design 22, 7.1): the program acting on scripted frames.</summary>
internal static partial class Program
{
    /// <summary>Answers each frame call with the next scripted JSON; plain calls get "好的。". Throws when told to (R5).</summary>
    private sealed class FrameModel(params string[] frames) : IConstrainedModelProvider
    {
        private int _next;
        public int FrameCalls { get; private set; }
        public int PlainCalls { get; private set; }   // [C17] a plain call is the tool loop's (or the chat's)
        public string Id => "builtin:frame-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            PlainCalls++;
            return Task.FromResult("好的。");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (!output.KeepPrefix) return Task.FromResult("""{"about_app": false}""");   // design 56: the guide pick is not a frame
            FrameCalls++;
            var next = _next < frames.Length ? frames[_next++] : J("chat");
            if (next == "throw") throw new InvalidOperationException("scripted failure");
            return Task.FromResult(next);
        }
    }

    /// <summary>[C15] Answers a frame call with <paramref name="frame"/> (or "chat"); keeps what each plain call was given.</summary>
    private sealed class PromptModel(string? frame) : IConstrainedModelProvider
    {
        public List<string> Users { get; } = [];
        public string Id => "builtin:prompt-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Users.Add(user);
            return Task.FromResult("好的。");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) =>
            Task.FromResult(frame ?? J("chat"));
    }

    /// <summary>[C09] Answers a frame call with <paramref name="frame"/>; the first plain call asks for <paramref name="tool"/>, the rest answer.</summary>
    private sealed class ToolModel(string frame, string tool) : IConstrainedModelProvider
    {
        public bool ToolAsked { get; private set; }
        public string Id => "builtin:tool-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            if (ToolAsked) return Task.FromResult("""{"action":"answer","text":"好的。"}""");
            ToolAsked = true;
            return Task.FromResult(tool);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) =>
            Task.FromResult(frame);
    }

    /// <summary>[C15] A cloud model (not on this computer, so no frame) that hands each call to <paramref name="inner"/>.</summary>
    private sealed class PromptCloud(PromptModel inner) : ICloudModelProvider
    {
        public string Endpoint => "stub://cloud";
        public string Id => "stub:cloud-prompt";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => inner.CompleteAsync(system, user, ct);
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private static string J(string act, string kind = "event", string which = "[]", bool all = false, string date = "", string time = "", string title = "", string place = "") =>
        $$"""{"act": "{{act}}", "kind": "{{kind}}", "which": {{which}}, "all": {{(all ? "true" : "false")}}, "date_text": "{{date}}", "time_text": "{{time}}", "title_text": "{{title}}", "place_text": "{{place}}"}""";

    private static async Task FrameFlowChecksAsync()
    {
        static string Own3(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop3(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        var thursday = new DateTime(2026, 12, 10, 9, 0, 0);
        (CogniCustosRuntime Rt, string Own) Make(string name, params string[] frames)
        {
            var own = Own3(name);
            var rt = CogniCustosRuntime.Create(own);
            rt.FrameClock = () => thursday;
            rt.AddModel(new FrameModel(frames));
            return (rt, own);
        }

        static IReadOnlyList<Proposal> Waiting(CogniCustosRuntime rt) =>
            rt.Gate.All().Where(p => p.Status == ProposalStatus.Pending && p.Target == PlannerTools.TargetScheduleAdd).ToList();

        // [C07] 22 R25 / step 15: where the model writes the values, the one date the student said wins and the answer gets T23;
        // a sentence with two dates is left as the model wrote it
        async Task<(string Payload, ChatReply Reply)> R25(string name, string said, string modelDate)
        {
            var own = Own3(name);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => thursday;
                rt.ClassifyByModel = false; // the tool loop writes the values here; the frame is not under test
                rt.AddModel(new ScriptedChatProvider(
                    $$$"""{"action":"tool","tool":"schedule.add","args":{"date":"{{{modelDate}}}","start":"15:00","end":"16:00","title":"测验"}}""",
                    """{"action":"answer","text":"好的，已经放进待确认。"}"""));
                var reply = await rt.ChatReplyAsync(said);
                var payload = rt.Gate.Pending().FirstOrDefault()?.Payload ?? string.Empty;
                return (payload, reply);
            }
            finally { Drop3(own); }
        }

        await Check("[C07] R25: the model writes the wrong day; the proposal has the day the student said and the answer carries T23", async () =>
        {
            var (payload, reply) = await R25("r25one", "帮我安排 12 月 22 日下午三点到四点的测验", "2026-12-23");
            var text = reply.Answer + "\n" + string.Join("\n", reply.Notes);
            var ok = payload.Contains("2026-12-22", StringComparison.Ordinal) && !payload.Contains("2026-12-23", StringComparison.Ordinal)
                     && (text.Contains("日期按你说的", StringComparison.Ordinal) || text.Contains("follows your words", StringComparison.Ordinal));
            if (!ok) Console.WriteLine($"      payload={payload} answer={reply.Answer} notes={string.Join(" | ", reply.Notes)}");
            return ok;
        });

        await Check("[C07] R25: two dates in one sentence are not checked; the model's date stays and there is no T23", async () =>
        {
            var (payload, reply) = await R25("r25two", "帮我安排 12 月 22 日或者 12 月 23 日下午三点到四点的测验", "2026-12-24");
            var text = reply.Answer + "\n" + string.Join("\n", reply.Notes);
            var ok = payload.Contains("2026-12-24", StringComparison.Ordinal)
                     && !text.Contains("日期按你说的", StringComparison.Ordinal) && !text.Contains("follows your words", StringComparison.Ordinal);
            if (!ok) Console.WriteLine($"      payload={payload} answer={reply.Answer} notes={string.Join(" | ", reply.Notes)}");
            return ok;
        });

        // [C15] 22 step 13: a turn the frame read looks the portal up first (portal.status) only when the frame read a question
        async Task<(bool Looked, string Basis)> PortalFirst(string name, string said, string? frame, bool local = true)
        {
            var own = Own3(name);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => thursday;
                rt.AddTool(PortalTools.Read(_ => Task.FromResult("read once"), rt.Portal, () => thursday));
                rt.SetMcp(true);
                var model = new PromptModel(local ? frame : null);
                if (local) rt.AddModel(model);
                else rt.AddModel(new PromptCloud(model));
                var reply = await rt.ChatReplyAsync(said);
                // never read on this computer: the program says so and no model is asked (design 50, A7)
                var looked = model.Users.Any(u => u.Contains("portal.status", StringComparison.Ordinal)) || reply is { ByProgram: true } && reply.Answer.Contains("还没有读过学校门户", StringComparison.Ordinal);
                return (looked, reply.Route?.Basis ?? "");
            }
            finally { Drop3(own); }
        }

        await Check("[C15] step 13: 「门户上明天有作业要交吗」 read as ask looks the portal up first", async () =>
        {
            var (looked, basis) = await PortalFirst("c15ask", "门户上明天有作业要交吗", J("ask", date: "明天", title: "作业"));
            Console.WriteLine($"      portal.status first: {looked}; basis {basis}");
            return looked && basis == "frame-ask";
        });

        // design 40, section 10: only add, change, cancel, supply and pick skip it; a question the small model read as chat still looks it up
        await Check("[C15] design 40: 「门户上明天有什么作业」 read as chat still looks the portal up first", async () =>
        {
            var (looked, basis) = await PortalFirst("c15chat", "门户上明天有什么作业", J("chat"));
            Console.WriteLine($"      portal.status first: {looked}; basis {basis}");
            return looked && basis == "frame-chat";
        });

        await Check("[C15] step 13: 「把门户上的作业加进日历」 read as add does not look the portal up first", async () =>
        {
            var (looked, basis) = await PortalFirst("c15add", "把门户上的作业加进日历", J("add", kind: "task", title: "作业"));
            Console.WriteLine($"      portal.status first: {looked}; basis {basis}");
            return !looked;
        });

        // 「把…加进日历」 is a command (IsChangeRequest) and never looked the portal up; a statement the frame reads as add did
        await Check("[C15] step 13: 「门户上的那个测验下周三截止」 read as add (not a command) does not look the portal up first", async () =>
        {
            var (looked, basis) = await PortalFirst("c15add2", "门户上的那个测验下周三截止", J("add", kind: "task", date: "下周三", title: "测验"));
            Console.WriteLine($"      command: {CogniCustosRuntime.IsChangeRequest("门户上的那个测验下周三截止")}; portal.status first: {looked}; basis {basis}");
            return !looked;
        });

        await Check("[C15] step 13: with no local model (no frame) a portal question still looks the portal up first", async () =>
        {
            var (looked, basis) = await PortalFirst("c15none", "门户上明天有作业要交吗", null, local: false);
            Console.WriteLine($"      portal.status first: {looked}; basis {basis}");
            return looked;
        });

        // [C09] 22 R20 / R26, step 16 and 7.1: the fallback chip and the light mode (Thursday 2026-12-10 09:00)
        await Check("[C09] 7.1: 「考试是12月20日吗」 is ask: no card, no chip (no clock time)", async () =>
        {
            var (rt, own) = Make("c09ask", J("ask", date: "12月20日", title: "考试"));
            try
            {
                var reply = await rt.ChatReplyAsync("考试是12月20日吗");
                var ok = Waiting(rt).Count == 0 && reply.Chip is null;
                if (!ok) Console.WriteLine($"      cards={Waiting(rt).Count} chip={reply.Chip?.Label}");
                return ok;
            }
            finally { Drop3(own); }
        });

        await Check("[C09] 7.1: 「明天下午三点有课吗」 stages nothing and shows the chip with the date and start", async () =>
        {
            var (rt, own) = Make("c09chip", J("ask", date: "明天", time: "下午三点", title: "课"));
            try
            {
                var reply = await rt.ChatReplyAsync("明天下午三点有课吗");
                var ok = Waiting(rt).Count == 0 && reply.Chip is { } chip && chip.Id.StartsWith("chip:", StringComparison.Ordinal)
                         && chip.Label.Contains("15:00", StringComparison.Ordinal) && chip.Label.Contains("12月11日 周五", StringComparison.Ordinal);
                if (!ok) Console.WriteLine($"      cards={Waiting(rt).Count} chip={reply.Chip?.Label} {reply.Chip?.Id} answer={reply.Answer}");
                return ok;
            }
            finally { Drop3(own); }
        });

        await Check("[C09] step 16: after three 9-second frames, 「明天下午三点有雨吗」 asks no frame, has the chip, basis frame-light", async () =>
        {
            var model = new FrameModel(J("ask", date: "明天", time: "下午三点", title: "雨"));
            var own = Own3("c09light");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => thursday;
                rt.AddModel(model);
                rt.NoteFrameTime(9000);
                rt.NoteFrameTime(9000);
                rt.NoteFrameTime(9000);
                var reply = await rt.ChatReplyAsync("明天下午三点有雨吗");
                var ok = rt.FrameLight && model.FrameCalls == 0 && reply.Chip is not null && reply.Route?.Basis == "frame-light" && Waiting(rt).Count == 0;
                if (!ok) Console.WriteLine($"      light={rt.FrameLight} frames={model.FrameCalls} chip={reply.Chip?.Label} basis={reply.Route?.Basis}");
                return ok;
            }
            finally { Drop3(own); }
        });

        await Check("[C09] R20: pressing the chip stages one card on that date and start; after the next turn it has expired", async () =>
        {
            var (rt, own) = Make("c09press", J("ask", date: "明天", time: "下午三点", title: "雨"), J("ask", date: "明天", time: "下午三点", title: "雨"));
            try
            {
                var first = await rt.ChatReplyAsync("明天下午三点有雨吗");
                var pressed = first.Chip is { } c ? await rt.ChatChoiceAsync(c.Id, c.Label) : null;
                var cards = Waiting(rt);
                var staged = cards.Count == 1 && cards[0].Payload.Contains("\"date\":\"2026-12-11\"", StringComparison.Ordinal)
                             && cards[0].Payload.Contains("\"start\":\"15:00\"", StringComparison.Ordinal);
                // a second chip, then another typed turn: pressing it answers the expired sentence and stages nothing
                var second = await rt.ChatReplyAsync("明天下午三点有雨吗");
                await rt.ChatReplyAsync("谢谢");
                var late = second.Chip is { } c2 ? await rt.ChatChoiceAsync(c2.Id, c2.Label) : null;
                var expired = late is not null && late.Answer == FrameMessages.Expired() && Waiting(rt).Count == 1;
                var ok = staged && expired;
                if (!ok) Console.WriteLine($"      pressed={pressed?.Answer} cards={cards.Count} {cards.FirstOrDefault()?.Payload} second-chip={second.Chip?.Id} late={late?.Answer}");
                return ok;
            }
            finally { Drop3(own); }
        });

        // [C09] design 40, 10.1-2: the chip's words and language, and the turns that get none
        await Check("[C09] design 40: the chip reads 「加进日历：12月11日 周五 15:00」, with the interface in English \"Add to calendar: Fri 11 Dec, 15:00\"", async () =>
        {
            var was = PromptLanguage.Code;
            var (rt, own) = Make("c09words", J("ask", date: "明天", time: "下午三点", title: "课"), J("ask", date: "明天", time: "下午三点", title: "课"));
            try
            {
                PromptLanguage.Set("zh");
                var zh = (await rt.ChatReplyAsync("明天下午三点有课吗")).Chip?.Label;
                PromptLanguage.Set("en"); // an action button follows the interface language (design 40, Q5), not the question's
                var en = (await rt.ChatReplyAsync("明天下午三点有课吗")).Chip?.Label;
                Console.WriteLine($"      zh: {zh}; en: {en}");
                return zh == "加进日历：12月11日 周五 15:00" && en == "Add to calendar: Fri 11 Dec, 15:00";
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop3(own);
            }
        });

        await Check("[C09] design 40: the model asked for schedule.add (held, it is a question): no chip", async () =>
        {
            var own = Own3("c09held");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => thursday;
                var model = new ToolModel(J("chat"),
                    """{"action":"tool","tool":"schedule.add","args":{"date":"2026-12-11","start":"15:00","end":"16:00","title":"小组讨论"}}""");
                rt.AddModel(model);
                var reply = await rt.ChatReplyAsync("明天下午三点图书馆有讲座吗"); // W19: 「有小组讨论吗」 is read from the calendar, no model asked
                var ok = model.ToolAsked && Waiting(rt).Count == 0 && reply.Chip is null && reply.Route?.Basis == "frame-chat";
                if (!ok) Console.WriteLine($"      tool asked={model.ToolAsked} cards={Waiting(rt).Count} chip={reply.Chip?.Label} basis={reply.Route?.Basis}");
                return ok;
            }
            finally { Drop3(own); }
        });

        await Check("[C09] design 40: a portal answer (「门户上明天下午三点的测验要交吗」) gets no chip", async () =>
        {
            var own = Own3("c09portal");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => thursday;
                rt.AddTool(PortalTools.Read(_ => Task.FromResult("read once"), rt.Portal, () => thursday));
                rt.SetMcp(true);
                var model = new PromptModel(J("ask", date: "明天", time: "下午三点", title: "测验"));
                rt.AddModel(model);
                var reply = await rt.ChatReplyAsync("门户上明天下午三点的测验要交吗");
                var looked = model.Users.Any(u => u.Contains("portal.status", StringComparison.Ordinal)) || reply is { ByProgram: true } && reply.Answer.Contains("还没有读过学校门户", StringComparison.Ordinal);
                var ok = looked && reply.Chip is null;
                if (!ok) Console.WriteLine($"      portal looked up={looked} chip={reply.Chip?.Label} basis={reply.Route?.Basis}");
                return ok;
            }
            finally { Drop3(own); }
        });

        // a guard, not a test of the change: a move goes the change way (the rules' change-request), never through ask or chat
        await Check("[C09] design 40: 「小组会挪到明天下午三点」 with a failed frame goes the change way: no chip", async () =>
        {
            var (rt, own) = Make("c09move", "throw");
            try
            {
                var reply = await rt.ChatReplyAsync("小组会挪到明天下午三点");
                // 12-24: read by its form when the frame failed, so the program says itself that there is none of that name
                var ok = reply.Chip is null && Waiting(rt).Count == 0 && (reply.Route?.Basis == "change-request" || reply.ByProgram && reply.Answer.Contains("都没有找到「小组会」"));
                if (!ok) Console.WriteLine($"      chip={reply.Chip?.Label} basis={reply.Route?.Basis}");
                return ok;
            }
            finally { Drop3(own); }
        });

        await Check("[C09] design 40: light mode, 「明天下午三点小组讨论，有点紧张」 is read all the same (W17); day, hour and thing are said, so a card waits, and nothing is in the calendar (12-25)", async () =>
        {
            var was = PromptLanguage.Code;
            var model = new FrameModel();
            var own = Own3("c09lightplan");
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => thursday;
                rt.AddModel(model);
                rt.NoteFrameTime(9000);
                rt.NoteFrameTime(9000);
                rt.NoteFrameTime(9000);
                // said alone, day, hour and event are a plan for every model since 12-24 (C13); since 12-25 also with how the student feels about it: the card is confirmed or ignored
                var reply = await rt.ChatReplyAsync("明天下午三点小组讨论，有点紧张");
                var ok = rt.FrameLight && model.FrameCalls <= 1 && reply.Route?.Basis != "frame-light"
                         && Waiting(rt).Count == 1 && (await rt.Schedule.ListRangeAsync("2026-12-01", "2026-12-31")).Count == 0;
                if (!ok) Console.WriteLine($"      light={rt.FrameLight} frames={model.FrameCalls} route={reply.Route?.Kind}/{reply.Route?.Basis} chip={reply.Chip?.Label} cards={Waiting(rt).Count} answer={reply.Answer}");
                return ok;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop3(own);
            }
        });

        await Check("frame flow: the flight in three turns asks the time, stages one at 19:00, and a reminder line adds nothing", async () =>
        {
            var (rt, own) = Make("ff-flight",
                J("add", date: "大后天", title: "坐飞机去槟城国际机场"),
                J("supply", time: "晚上7点"),
                J("add"),
                J("supply", time: "晚上8点"));
            try
            {
                var problems = new List<string>();
                var one = await rt.ChatReplyAsync("在大后天添加我要去坐飞机去槟城国际机场");
                if (!one.Answer.Contains("几点", StringComparison.Ordinal) || one.Actions is not { Count: 1 }) problems.Add("1: " + one.Answer);
                var two = await rt.ChatReplyAsync("我是晚上7点的飞机");
                var staged = Waiting(rt);
                if (staged.Count != 1 || !staged[0].Payload.Contains("\"start\":\"19:00\"", StringComparison.Ordinal)
                    || !staged[0].Payload.Contains("2026-12-13", StringComparison.Ordinal)) problems.Add("2: " + two.Answer + " | " + string.Join(";", staged.Select(p => p.Payload)));
                var three = await rt.ChatReplyAsync("记得提醒我");
                if (!three.Answer.Contains(FrameMessages.T19(), StringComparison.Ordinal) || Waiting(rt).Count != 1) problems.Add("3: " + three.Answer);
                var id = staged.FirstOrDefault()?.Id;
                var four = await rt.ChatReplyAsync("改成晚上8点");
                var after = Waiting(rt);
                if (after.Count != 1 || after[0].Id != id || !after[0].Payload.Contains("\"start\":\"20:00\"", StringComparison.Ordinal)) problems.Add("4: " + four.Answer);
                // 22a 9.1 (line F 12-10): To confirm shows the changed time, and the summary says what changed
                else if (!after[0].Title.Contains("2026-12-13 20:00-21:00", StringComparison.Ordinal) || after[0].Title.Contains("19:00", StringComparison.Ordinal)
                         || !after[0].Summary.Contains("改成晚上8点", StringComparison.Ordinal))
                    problems.Add("4 shown: " + after[0].Title + " | " + after[0].Summary.Replace("\n", " / "));
                if (!two.ByProgram || two.Route?.Basis != "frame-supply") problems.Add("route " + two.Route?.Basis);
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop3(own); }
        });

        await Check("frame flow: 明天8点 asks morning or afternoon; 下午 stages 20:00; 明天3点 is taken as 15:00 and said to be a guess; 下周一 with 记成全天 stages all day", async () =>
        {
            var (rt, own) = Make("ff-ampm", J("add", date: "明天", time: "8点", title: "开会"), J("add", date: "明天", time: "3点", title: "彩排"), J("add", date: "下周一", title: "返校"), J("add", date: "下周一", title: "交报告"));
            try
            {
                var problems = new List<string>();
                var ask = await rt.ChatReplyAsync("明天8点开会");
                var pm = ask.Actions?.FirstOrDefault(a => a.Id.EndsWith("ampm:pm", StringComparison.Ordinal));
                if (pm is null) problems.Add("no 下午 button: " + ask.Answer);
                else
                {
                    await rt.ChatChoiceAsync(pm.Id, pm.Label);
                    if (!Waiting(rt).Any(p => p.Payload.Contains("\"start\":\"20:00\"", StringComparison.Ordinal) && p.Payload.Contains("2026-12-11", StringComparison.Ordinal)))
                        problems.Add("not staged at 20:00");
                }

                // three o'clock is the afternoon, and the answer says that this was not said
                var three = await rt.ChatReplyAsync("明天3点彩排");
                if (!three.Answer.Contains("没说上午还是下午，先按下午3点记的", StringComparison.Ordinal)) problems.Add("no word on the guess: " + three.Answer);
                if (!Waiting(rt).Any(p => p.Payload.Contains("\"start\":\"15:00\"", StringComparison.Ordinal) && p.Payload.Contains("2026-12-11", StringComparison.Ordinal)))
                    problems.Add("not staged at 15:00");

                var monday = await rt.ChatReplyAsync("帮我记一下下周一返校");
                var allDay = monday.Actions?.FirstOrDefault(a => a.Id.EndsWith("allday", StringComparison.Ordinal));
                if (allDay is null) problems.Add("no all-day button: " + monday.Answer);
                else
                {
                    await rt.ChatChoiceAsync(allDay.Id, allDay.Label);
                    if (!Waiting(rt).Any(p => p.Payload.Contains("2026-12-14", StringComparison.Ordinal) && p.Payload.Contains("\"start\":\"\"", StringComparison.Ordinal)))
                        problems.Add("not staged all day on 12-14");
                }

                // 22a S01 (12-17): a day to hand something in on is when a task is due; no hour is asked for
                var due = await rt.ChatReplyAsync("帮我记一下下周一交报告");
                if (!due.Answer.Contains("新增任务「交报告」", StringComparison.Ordinal) || !due.Answer.Contains("12月14日 周一", StringComparison.Ordinal)) problems.Add("not a task due 12-14: " + due.Answer);

                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop3(own); }
        });

        await Check("frame flow: cancel after staging keeps the card (T21); a question stages nothing; a failure on a request answers T14", async () =>
        {
            var (rt, own) = Make("ff-cancel",
                J("add", date: "明天", time: "晚上8点", title: "交作业"),
                J("cancel"),   // 12-25: 算了不要了 is answered by the program, so this is what the model reads of the question: it is one all the same
                "throw");
            try
            {
                var problems = new List<string>();
                rt.FormFirst = false;   // what the scripted model reads is under test
                await rt.ChatReplyAsync("明天晚上8点提醒我交作业");
                var cancel = await rt.ChatReplyAsync("算了不要了");
                if (cancel.Answer != FrameMessages.T21() || Waiting(rt).Count != 1) problems.Add("cancel: " + cancel.Answer);
                var ask = await rt.ChatReplyAsync("考试是12月20日吗");
                if (Waiting(rt).Count != 1 || !ask.ByProgram || !ask.Answer.Contains("12月20日")) problems.Add($"ask staged, or the day was not read out (W19): {ask.Route} " + ask.Answer);
                rt.ResetConversation();
                var failed = await rt.ChatReplyAsync("帮我把那几件事都加到日历");   // 12-24: with a day in it the program reads the sentence without the model
                if (failed.Answer != FrameMessages.T14() || Waiting(rt).Count != 1) problems.Add("failure: " + failed.Answer);
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop3(own); }
        });

        await Check("frame flow (22a 9.1, M8): after a staged card 周六吧, 改成 and its title change it; 明天晚上8点提醒我交作业 is a new card", async () =>
        {
            var (rt, own) = Make("ff-m8",
                J("add", date: "周五", time: "下午三点", title: "小组会"),
                J("ask", date: "周六"),                         // the acts the real models gave (12-10): the 1.5B read 周六吧 as a question,
                J("change", time: "下午四点"),                  // all three tiers read 改成下午四点 and 小组会周日吧 as a change,
                J("change", date: "周日", title: "小组会"),
                J("supply", date: "明天", time: "晚上8点"));   // and the 3B read the homework sentence as a supply (line F's check)
            try
            {
                var problems = new List<string>();
                static (string Title, string Date, string Start, string End) Card(Proposal p)
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(p.Payload);
                    string F(string n) => doc.RootElement.TryGetProperty(n, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
                    return (F("title"), F("date"), F("start"), F("end"));
                }

                string Cards() => string.Join("; ", Waiting(rt).Select(p => $"{Card(p)} [{p.Title}]"));
                bool Has(string title, string date, string start, string end) =>
                    Waiting(rt).Any(p => Card(p) == (title, date, start, end) && p.Title.Contains($"{date} {start}-{end}", StringComparison.Ordinal));

                await rt.ChatReplyAsync("帮我设一个周五下午三点的小组会，提前半小时提醒我");
                if (!Has("小组会", "2026-12-11", "15:00", "16:00")) problems.Add("staged: " + Cards());
                var b = await rt.ChatReplyAsync("周六吧");
                if (Waiting(rt).Count != 1 || !Has("小组会", "2026-12-12", "15:00", "16:00")) problems.Add("(b) 周六吧: " + b.Answer + " | " + Cards());
                var a = await rt.ChatReplyAsync("改成下午四点");
                if (Waiting(rt).Count != 1 || !Has("小组会", "2026-12-12", "16:00", "17:00")) problems.Add("(a) 改成下午四点: " + a.Answer + " | " + Cards());
                var c = await rt.ChatReplyAsync("小组会周日吧");
                if (Waiting(rt).Count != 1 || !Has("小组会", "2026-12-13", "16:00", "17:00")) problems.Add("(c) 小组会周日吧: " + c.Answer + " | " + Cards());
                var hw = await rt.ChatReplyAsync("明天晚上8点提醒我交作业");
                if (Waiting(rt).Count != 2 || !Has("交作业", "2026-12-11", "20:00", "21:00") || !Has("小组会", "2026-12-13", "16:00", "17:00")
                    || hw.Answer.Contains("已改成", StringComparison.Ordinal)) problems.Add("new thing: " + hw.Answer + " | " + Cards());

                // the program's reading alone, no model: (a), (b), (c), new things, and the title it takes for a new thing
                var reads = new (string Said, string Title, bool Changes)[]
                {
                    ("周六吧", "小组会", true), ("三点不行，四点", "小组会", true), ("好的，帮我加上吧", "小组会", true), ("记得提醒我", "小组会", true),
                    ("推迟到下周一", "小组会", true), ("Lab 那个周四", "ABC123 Lab", true),
                    ("明天晚上8点提醒我交作业", "小组会", false), ("周三下午三点还有个小组会，也加上", "ABC123 Lab", false),
                    ("周四下午两点还有个讲座，提前十分钟提醒我", "小组会", false), ("周末去旅行", "小组会", false),
                };
                foreach (var (said, title, changes) in reads)
                    if (CogniCustosRuntime.ChangesStagedForTests(said, title) != changes)
                        problems.Add($"reads '{said}' (card {title}) as {(changes ? "a new thing" : "a change")}");
                var titles = new (string Said, string Title)[]
                {
                    ("明天晚上8点提醒我交作业", "交作业"), ("周三下午三点还有个小组会，也加上", "小组会"), ("帮我设一个周五下午三点的小组会，提前半小时提醒我", "小组会"),
                    ("周四下午两点还有个讲座，提前十分钟提醒我", "讲座"), ("Also add the study group at 3pm on Wednesday", "study group"), ("也帮我加上", ""),
                    // 12-17: "把 … 放进日历" and "你能 …" left "把 的实验课" as the name
                    ("你能帮我把明天下午的小组会记下来吗", "小组会"), ("可以把后天的讲座加进日历吗", "讲座"), ("能不能把周五三点的牙医预约存一下", "牙医预约"),
                    ("你可以帮我记一下明天上午十点的面试吗", "面试"), ("麻烦把下周一的实验课放进日历", "实验课"), ("帮我把明天的考试写进日历好吗", "考试"),
                    ("把放映会加进日历", "放映会"), ("把明天和Ali的讨论记下来", "和Ali的讨论"), ("周五上午十点会议", "会议"), ("明天下午茶活动", "下午茶活动"),
                    ("你能帮我把明天的会记下来吗", ""),
                };
                foreach (var (said, want) in titles)
                    if (CogniCustosRuntime.TitleFromSentenceForTests(said) is var got && got != want) problems.Add($"title of '{said}': '{got}', want '{want}'");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop3(own); }
        });

        await Check("frame flow: a button still works five unrelated turns later and not on the sixth: what it stood for still waits and the answer says where; the button of a question has expired", async () =>
        {
            var (rt, own) = Make("ff-life", J("add", date: "下周一", title: "交报告"));
            try
            {
                var ask = await rt.ChatReplyAsync("帮我记一下下周一交报告");
                var allDay = ask.Actions![0];
                for (var i = 0; i < 5; i++) await rt.ChatReplyAsync("讲个笑话");
                var alive = rt.CurrentFrame is not null;
                await rt.ChatReplyAsync("讲个笑话");
                var expired = await rt.ChatChoiceAsync(allDay.Id, allDay.Label);
                // 12-23, review 2: the card this button stood under still waits. "Say again what to add" would make a second one, so the
                // answer says where it is; a button that only answered a question has nothing waiting and has expired
                var question = await rt.ChatChoiceAsync(allDay.Id.Replace(":ok", ":allday"), "记成全天");
                return alive && allDay.Id.EndsWith(":ok", StringComparison.Ordinal) && expired.Answer == FrameMessages.OldButtons() && rt.Gate.Pending().Count == 1
                       && question.Answer == FrameMessages.Expired() && Waiting(rt).Count == 0;
            }
            finally { Drop3(own); }
        });
        await Check("frame flow, real-window 12-10: a class notice pasted in the assistant keeps its Webex link, its course code and 线上（Webex）; the bubble follows the question (English), the buttons the interface (中文) (20 principle 7, 25 R13)", async () =>
        {
            const string said = "ABC123 Week 12 class will be conducted online via Webex on Thursday, 17 December 2026, 5:30 PM. Join: https://abc-uni.webex.com/meet/xyz123";
            var (rt, own) = Make("ff-paste", J("add", date: "Thursday, 17 December 2026", time: "5:30 PM", title: "Week 12 class", place: "online via Webex"));
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var problems = new List<string>();
                var staged = await rt.ChatReplyAsync(said);
                var labels = string.Join(" | ", (staged.Actions ?? []).Select(a => a.Label));
                Console.WriteLine($"      staged '{staged.Answer}' [{labels}]");
                if (!staged.Answer.Contains("The link (abc-uni.webex.com) is attached.")) problems.Add("no link sentence");
                if (!staged.Answer.StartsWith("Put under To confirm", StringComparison.Ordinal)) problems.Add("the staging sentence is not in the question's language");
                if ((staged.Actions ?? []).Any(a => a.Label.Any(c => c is >= 'a' and <= 'z'))) problems.Add("an English button");
                var ok = (staged.Actions ?? []).FirstOrDefault(a => a.Id.EndsWith(":ok", StringComparison.Ordinal) || a.Label.StartsWith("确认", StringComparison.Ordinal));
                if (ok is null) problems.Add("no confirm button");
                else
                {
                    var written = await rt.ChatChoiceAsync(ok.Id, ok.Label);
                    Console.WriteLine($"      written '{written.Answer}'");
                    if (!written.Answer.Contains("17:30", StringComparison.Ordinal)) problems.Add("no written sentence");
                    var blocks = await rt.Schedule.ListRangeAsync("2026-12-17", "2026-12-17");
                    var b = blocks.FirstOrDefault();
                    Console.WriteLine($"      block {b?.Start}–{b?.End} '{b?.Title}' link {b?.Link}");
                    if (b is null) problems.Add("not written");
                    else
                    {
                        if (b.Link != "https://abc-uni.webex.com/meet/xyz123") problems.Add("link " + (b.Link ?? "null"));
                        if (!b.Title.Contains("ABC123")) problems.Add("course code lost");
                        if (!PlannerTools.Shown(b).Contains("线上（Webex）")) problems.Add("place not 线上（Webex）");
                        if (b.Start != "17:30") problems.Add("start " + b.Start);
                    }
                }
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { PromptLanguage.Set(was); Drop3(own); }
        });

        // design 25, T4 (R13): the program's sentences in the bubble follow the question, the card's buttons the interface
        await Check("program_sentences_follow_the_question: English interface + Chinese question, Chinese interface + English question, and 好 keeps the interface language", async () =>
        {
            static bool Han(string s) => s.Any(c => c >= 0x4E00 && c <= 0x9FFF);
            static bool Latin(string s) => s.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');
            var was = PromptLanguage.Code;
            var problems = new List<string>();
            try
            {
                foreach (var (ui, said, frame, bubbleZh) in new[]
                {
                    ("en", "把周五下午三点的组会加进日历", J("add", date: "周五", time: "下午三点", title: "组会"), true),
                    ("zh", "Add a group meeting on Friday at 3 pm", J("add", date: "Friday", time: "3 pm", title: "group meeting"), false),
                })
                {
                    var (rt, own) = Make("ff-t4-" + ui, frame);
                    try
                    {
                        PromptLanguage.Set(ui);
                        var reply = await rt.ChatReplyAsync(said);
                        var labels = (reply.Actions ?? []).Select(a => a.Label).ToList();
                        Console.WriteLine($"      {ui}: '{reply.Answer}' [{string.Join(" | ", labels)}]");
                        var answer = reply.Answer;
                        if (bubbleZh ? !Han(answer) : Han(answer)) problems.Add($"{ui}: the bubble is not in the question's language");
                        if (labels.Count == 0) problems.Add($"{ui}: no buttons");
                        if (labels.Any(l => ui == "en" ? Han(l) : Latin(l) && !Han(l))) problems.Add($"{ui}: a button is not in the interface language");
                        if (Waiting(rt).Count != 1) problems.Add($"{ui}: {Waiting(rt).Count} card(s) staged");
                    }
                    finally { PromptLanguage.Set(was); Drop3(own); }
                }

                foreach (var ui in new[] { "en", "zh" })
                {
                    PromptLanguage.Set(ui);
                    if (AnswerLanguage.Of("好") != ui) problems.Add($"好 under {ui} answers in {AnswerLanguage.Of("好")}");
                }
            }
            finally { PromptLanguage.Set(was); }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("[C05] 12-16 ruling: a length said with the new start is read; a reminder lead or a bare clock is not a length", () =>
        {
            var lengths = new (string Said, int? Minutes)[]
            {
                ("改成下午三点，一个小时", 60), ("改成下午三点，一小时", 60), ("改到三点开两个小时", 120), ("改成下午三点，一个半小时", 90),
                ("改成下午三点，半小时", 30), ("改成下午三点，半个小时", 30), ("改成下午三点 1.5小时", 90), ("改成下午三点，90分钟", 90),
                ("改成下午三点，一个钟头", 60), ("move it to 3pm for an hour", 60), ("move it to 3pm, 2 hours", 120),
                ("move it to 3pm for half an hour", 30), ("move it to 3pm for an hour and a half", 90), ("move it to 3pm, 45 minutes", 45),
                ("改成下午三点", null), ("改成下午三点到四点", null), ("改成下午三点，提前一小时提醒我", null), ("move it to 3pm", null),
                ("改成下午三点，几个小时", null), ("改成下午三点，24小时", null), ("move it to 3pm and remind me an hour before", null),
                ("move it to 3pm, five hours", 300), ("move it to 3pm for thirty minutes", 30), ("move it to 3pm for forty-five minutes", 45),
            };
            var wrong = lengths.Where(l => CogniCustosRuntime.SaidLengthForTests(l.Said) is var got
                                           && (got is null ? l.Minutes is not null : l.Minutes != (int)got.Value.TotalMinutes))
                .Select(l => $"'{l.Said}' -> {CogniCustosRuntime.SaidLengthForTests(l.Said)?.TotalMinutes.ToString() ?? "none"}, want {l.Minutes?.ToString() ?? "none"}").ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("[C02] design 40 R2-R4: which passed dates T30 asks about, the next month that has the day, and T30's two buttons", () =>
        {
            var problems = new List<string>();
            var dec10 = new DateTime(2026, 12, 10);
            DateTime Parsed(string words, DateTime today) => ImageEvents.DatesIn(words, today)[0].Date.Date;
            foreach (var (words, today, want) in new (string, DateTime, DateTime?)[]
            {
                ("12月3号", dec10, null),                          // 7 days past: T9 asks (R2)
                ("12月2号", dec10, new DateTime(2027, 12, 2)),     // 8 days past, next year's is 357 days ahead: T30
                ("1月5号", dec10, null),                           // next year's within 180 days: taken without a question
                ("6月8号", dec10, null),                           // the 180th day
                ("6月9号", dec10, new DateTime(2027, 6, 9)),       // the 181st day: T30
                ("12月18号", dec10, null),                         // still to come
            })
            {
                var got = IntentFrame.PassedNext(words, Parsed(words, today), today);
                if (got != want) problems.Add($"'{words}' on {today:yyyy-MM-dd}: {got?.ToString("yyyy-MM-dd") ?? "no question"}, want {want?.ToString("yyyy-MM-dd") ?? "no question"}");
            }

            var jan31 = new DateTime(2027, 1, 31);
            foreach (var (words, today, want) in new (string, DateTime, DateTime?)[]
            {
                ("30号", jan31, new DateTime(2027, 3, 30)),       // no 30 February: the next month that has it (R3)
                ("29号", jan31, new DateTime(2027, 3, 29)),       // 2027 is not a leap year
                ("31号", jan31, null),                            // today
                ("18号", new DateTime(2026, 12, 20), new DateTime(2027, 1, 18)),
            })
            {
                var day = IntentFrame.DayOnly(words, today)?.Date;
                var got = day is { } d ? IntentFrame.PassedNext(words, d, today) : null;
                if (got != want) problems.Add($"'{words}' on {today:yyyy-MM-dd}: {got?.ToString("yyyy-MM-dd") ?? "no question"}, want {want?.ToString("yyyy-MM-dd") ?? "no question"}");
            }

            var was = PromptLanguage.Code;
            try
            {
                foreach (var (code, yes, no) in new[] { ("zh", "是", "不加"), ("en", "Yes", "Don't add") })
                {
                    PromptLanguage.Set(code);
                    if (FrameMessages.Yes() != yes || FrameMessages.DontAdd() != no) problems.Add($"{code}: T30 buttons '{FrameMessages.Yes()}' '{FrameMessages.DontAdd()}'");
                }
            }
            finally { PromptLanguage.Set(was); }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("[C23] design 40 R6, R8: weekday words in Chinese, English and Malay; the Malay month short forms Okt and Dis", () =>
        {
            var problems = new List<string>();
            foreach (var (word, want) in new (string, DayOfWeek?)[]
            {
                ("周四", DayOfWeek.Thursday), ("星期四", DayOfWeek.Thursday), ("礼拜天", DayOfWeek.Sunday), ("Thu", DayOfWeek.Thursday),
                ("Thursday", DayOfWeek.Thursday), ("THURS", DayOfWeek.Thursday), ("Khamis", DayOfWeek.Thursday), ("jumaat", DayOfWeek.Friday),
                ("Isnin", DayOfWeek.Monday), ("Selasa", DayOfWeek.Tuesday), ("Rabu", DayOfWeek.Wednesday), ("Sabtu", DayOfWeek.Saturday),
                ("Ahad", DayOfWeek.Sunday), ("Thursdays", null), ("discussi", null), ("Mac", null), ("depan", null), ("esok", null),
            })
                if (RelativeDates.WeekdayNamed(word) != want) problems.Add($"'{word}' -> {RelativeDates.WeekdayNamed(word)?.ToString() ?? "none"}, want {want?.ToString() ?? "none"}");

            var dec10 = new DateTime(2026, 12, 10);
            foreach (var (text, want) in new (string, string?)[]
            {
                ("18 Dis 2026", "2026-12-18"), ("18 DIS 2026", "2026-12-18"), ("18 Okt 2027", "2027-10-18"), ("18 OKT 2027", "2027-10-18"),
                ("18 okt 2027", "2027-10-18"), ("18 Disember 2026", "2026-12-18"), ("18 dis 2026", null), ("Display 18 2026", null),
            })
            {
                var got = ImageEvents.DatesIn(text, dec10).Select(d => d.Date.ToString("yyyy-MM-dd")).FirstOrDefault();
                if (got != want) problems.Add($"'{text}' -> {got ?? "no date"}, want {want ?? "no date"}");
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("[C03] design 40 R10, R12: an evening start and a bare end of 1 to 5 or 12 is the next morning; a start or end said alone follows the other's half of the day", () =>
        {
            var problems = new List<string>();
            foreach (var (text, want) in new (string, string?)[]
            {
                ("晚上9点到12点", "21:00 00:00 next"), ("晚上10点到2点", "22:00 02:00 next"), ("晚上11点半到1点", "23:30 01:00 next"),
                ("晚上9点到12点半", "21:00 00:30 next"), ("下午7点到1点", "19:00 01:00 next"), ("晚上10点到凌晨2点", "22:00 02:00 next"),
                ("晚上9点到6点", "21:00 18:00 ask"), ("下午5点到2点", "17:00 14:00 ask"), ("下午3点到2点", "15:00 14:00 ask"),
                ("9pm to 12", "21:00 00:00 next"), ("10pm-2", "22:00 02:00 next"), ("10:30pm until 1:30", "22:30 01:30 next"),
                ("10pm-2am", "22:00 02:00 next"), ("21:00-2:00", "21:00 02:00 next"), ("21:00-0:30", "21:00 00:30 next"),
                ("21:00-12:00", "21:00 12:00 ask"), ("13:00-2:00", "13:00 02:00 ask"),
                ("晚上8点到10点", null), ("9pm to 11", null), ("10pm for 2 hours", null), ("10pm to 2 hours", null), ("5pm to 2", null),
            })
            {
                var got = SpokenTimes.Backwards(text) is { } b ? $"{b.Start} {b.End} {(b.NextDay ? "next" : "ask")}" : null;
                if (got != want) problems.Add($"Backwards('{text}') = {got ?? "none"}, want {want ?? "none"}");
            }

            foreach (var (end, start, en, want) in new (string, string, bool, string?)[]
            {
                ("五点", "15:00", false, "17:00"), ("两点", "15:00", false, null), ("一点", "11:00", false, "13:00"), ("12点", "11:00", false, "12:00"),
                ("下午五点", "15:00", false, "17:00"), ("下午两点", "15:00", false, null), ("5", "15:00", true, "17:00"), ("1", "11:00", true, "13:00"),
            })
                if (IntentFrame.EndAfter(end, start, en) != want) problems.Add($"EndAfter('{end}', {start}) = {IntentFrame.EndAfter(end, start, en) ?? "none"}, want {want ?? "none"}");

            foreach (var (start, end, en, want) in new (string, string, bool, string?)[]
            {
                ("三点", "下午五点", false, "15:00"), ("七点", "晚上九点", false, "19:00"), ("九点", "上午十一点", false, "09:00"),
                ("三点", "五点", false, null), ("十点", "下午一点", false, null), ("三点", "下午两点", false, null), ("at 3", "5pm", true, "15:00"),
                ("3", "17:00", true, "15:00"),
            })
                if (IntentFrame.StartBefore(start, end, en) != want) problems.Add($"StartBefore('{start}', '{end}') = {IntentFrame.StartBefore(start, end, en) ?? "none"}, want {want ?? "none"}");

            // R11: the payload says the end on the next day only when there is one, so other payloads stay the same strings
            var day = new DateTime(2026, 12, 12);
            var plain = new ImageEventCandidate(day, "21:00", "23:59", "复习", null, "周六", "said", day, false, false, false, false, "周六晚上9点到12点复习");
            if (ImageEvents.Payload(plain, "typed").Contains("endNextDay", StringComparison.Ordinal)) problems.Add("a payload without a next day has endNextDay");
            if (!ImageEvents.Payload(plain with { EndNextDay = "00:00" }, "typed").Contains("\"endNextDay\":\"00:00\"", StringComparison.Ordinal))
                problems.Add("the payload does not keep endNextDay 00:00");

            using (PromptLanguage.AnswerIn("en"))
                if (FrameMessages.Overnight("02:00") != "You said until 02:00 the next day; one entry covers one day, so it ends at 23:59.")
                    problems.Add($"T44 en: {FrameMessages.Overnight("02:00")}");
            using (PromptLanguage.AnswerIn("zh"))
                if (FrameMessages.Overnight("02:00") != "原话到第二天 02:00；日历一天一条，先记到 23:59。") problems.Add($"T44 zh: {FrameMessages.Overnight("02:00")}");

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("[C06-3] 12-17 Fable (22a P11): a request after a pasted notice is the student's; one the notice writes to its readers is not", () =>
        {
            var problems = new List<string>();
            const string notice = "ABC123 replacement class\nThursday, 17 December 2026, 8.00pm-9.00pm, online (link in e-learning).";
            void Expect(string message, string? words, string? attached)
            {
                var got = CogniCustosRuntime.SplitAttached(message);
                if (got?.Words != words || attached is not null && got?.Attached != attached)
                    problems.Add($"'{message.Replace("\n", "/")}': words '{got?.Words?.Replace("\n", "/")}', attached '{got?.Attached?.Replace("\n", "/")}'");
            }

            Expect("帮我加进日历\n" + notice, "帮我加进日历", notice);                      // first, as before
            Expect(notice + "\n帮我加进日历", "帮我加进日历", notice);                      // on a line of its own
            Expect(notice + "帮我加进日历", "帮我加进日历", notice);                        // after the last sentence, no new line
            Expect(notice + "\nPlease add it to my calendar", "Please add it to my calendar", notice);
            Expect(notice + "\n帮我在12月18号加这节课", "帮我在12月18号加这节课", notice);     // a date and 这节课 may stand in it
            Expect("帮我总结一下\n" + notice + "\nPlease add this to your calendar.", "帮我总结一下", null);   // the notice's own words
            Expect("这个通知说的是什么？\n" + notice + "\n帮我加进日历", "这个通知说的是什么？\n帮我加进日历", notice);
            Expect(notice + "\n请各位同学准时参加", "ABC123 replacement class", null);       // to the readers: no request at the end
            Expect("明天下午三点开会\n帮我加上", null, null);                                // typed on two lines, no notice
            Expect("明天下午三点开会，帮我加上", null, null);                                 // one line: the typed way
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("[C06-3b] a request after a pasted notice sets the answer's language; a first line of the student's own still does (R15)", () =>
        {
            var problems = new List<string>();
            const string en = "ABC123 replacement class\nThursday, 17 December 2026, 8.00pm-9.00pm, online (link in e-learning).";
            const string zh = "ABC123 补课通知\n12月17日（周四）晚上8点到9点，线上上课，链接在 e-learning。";
            void Expect(string message, string want)
            {
                if (AnswerLanguage.Of(message) != want) problems.Add($"'{message.Replace("\n", "/")}': {AnswerLanguage.Of(message)}, want {want}");
            }

            Expect(en + "\n帮我加进日历", "zh");                                      // the request after an English notice
            Expect(en + "帮我加进日历", "zh");                                          // after its last sentence, no new line
            Expect(zh + "\nPlease add it to my calendar", "en");                       // the other way round
            Expect("帮我加进日历\n" + en, "zh");                                       // the request first: R15 as before
            Expect("帮我总结一下\n" + en + "\nPlease add this to your calendar.", "zh"); // the notice's own last line is no request
            Expect("What does this say?\n" + zh + "\n帮我加进日历", "en");              // a first line of the student's own
            Expect(en + "\n请各位同学准时参加", "en");                                 // no request at the end: the first line
            Expect("明天下午三点开会\nPlease add it", "zh");                             // typed on two lines, no notice: the first line
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("[C04c] 12-16 Fable on C04 item 2: after 都加, T9 lists every day that has passed; 过去的也加 / 只加后面的, and 仍按…加 with the days", () =>
        {
            var problems = new List<string>();
            void Expect(string got, string want)
            {
                if (got != want) problems.Add($"'{got}', want '{want}'");
            }

            var (d7, d8, d9) = (new DateTime(2026, 12, 7), new DateTime(2026, 12, 8), new DateTime(2026, 12, 9));
            using (TurnClock.Use(new DateTime(2026, 12, 10, 9, 0, 0)))
            {
                using (PromptLanguage.AnswerIn("zh"))
                {
                    Expect(FrameMessages.T9([d8]), "12月8日 周二已经过去了。还要加吗？");
                    Expect(FrameMessages.T9([d7, d9]), "12月7日 周一、12月9日 周三已经过去了。还要加吗？");
                    Expect(FrameMessages.AddAnyway([d7, d9]), "仍按12月7日 周一、12月9日 周三加");
                    Expect(FrameMessages.AddPastToo(2), "过去的也加");
                    Expect(FrameMessages.OnlyLater(), "只加后面的");
                }

                using (PromptLanguage.AnswerIn("en"))
                {
                    Expect(FrameMessages.T9([d8]), "Tue 8 Dec has passed. Add it anyway?");
                    Expect(FrameMessages.T9([d7, d8, d9]), "Mon 7 Dec, Tue 8 Dec and Wed 9 Dec have passed. Add them anyway?");
                    Expect(FrameMessages.AddAnyway([d7, d9]), "Add on Mon 7 Dec and Wed 9 Dec anyway");
                    Expect(FrameMessages.AddPastToo(1), "Add it too");
                    Expect(FrameMessages.AddPastToo(2), "Add them too");
                    Expect(FrameMessages.OnlyLater(), "Only the later ones");
                }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("[C04b] 12-16 Fable on C04: a range of days with its month gives both ends; two bare numbers beside a date are its hours; \"9-11 Dec 15\" is 15 Dec; T55, T56", () =>
        {
            var problems = new List<string>();
            var dec10 = new DateTime(2026, 12, 10);
            foreach (var (text, want) in new (string, string?)[]
            {
                ("12月15日到17日下午两点培训", "12月15日 2026-12-15 | 12月17日 2026-12-17"), ("12月15号到17号", "12月15号 2026-12-15 | 12月17号 2026-12-17"),
                ("12/15-17 下午两点培训", "12/15 2026-12-15 | 12/17 2026-12-17"), ("15/12-17 培训", "15/12 2026-12-15 | 17/12 2026-12-17"),
                ("Training Dec 15 to 17 at 2pm", "Dec 15 2026-12-15 | Dec 17 2026-12-17"), ("Training 15–17 Dec 2pm", "15 Dec 2026-12-15 | 17 Dec 2026-12-17"),
                ("12月30日到1月2日下午两点培训", "12月30日 2026-12-30 | 1月2日 2027-01-02"), ("9-11 Dec 2026", "9 Dec 2026-12-09 | 11 Dec 2026-12-11"),
                ("12/15 15-17 培训", null), ("12/15-17:00 培训", null), ("Training 9-11 Dec 15", null), ("12月17日到15日下午两点", null),
                ("5/6-8 培训", null), ("12/15-17点", null), ("Dec 15 to 17:00", null), ("Dec 15 to 5pm", null), ("15-17 Dec 15", null),
            })
            {
                var got = ImageEvents.MonthDayRange(text, dec10) is { } r ? string.Join(" | ", r.Select(d => $"{d.Text} {d.Date:yyyy-MM-dd}")) : null;
                if (got != want) problems.Add($"MonthDayRange('{text}') = {got ?? "none"}, want {want ?? "none"}");
            }

            // the picture and mail readers keep "11 Dec" where no day follows the month
            foreach (var (text, want) in new (string, string)[]
            {
                ("Training 9-11 Dec 15", "2026-12-15"), ("11 Dec 10-12", "2026-12-11"), ("9-11 Dec 2026", "2026-12-11"), ("Seminar 9-11 Dec", "2026-12-11"),
                ("9-11 Dec 3pm", "2026-12-11"), ("9-11 Dec 15:00", "2026-12-11"), ("Dec 15", "2026-12-15"),
            })
            {
                var got = string.Join(",", ImageEvents.DatesIn(text, dec10).Select(d => d.Date.ToString("yyyy-MM-dd")));
                if (got != want) problems.Add($"DatesIn('{text}') = {got}, want {want}");
            }

            foreach (var (text, want) in new (string, string?)[]
            {
                ("12/15 15-17 培训", "15-17 15:00 17:00 clear"), ("Training 9-11 Dec 15", "9-11 09:00 11:00 ask"), ("12月15日 1-3 培训", "1-3 01:00 03:00 ask"),
                ("12月15日 11-13 培训", "11-13 11:00 13:00 clear"), ("12/15-17 培训", null), ("12/15 15-17日", null), ("12/15 15-17点", null),
                ("12/15 17-15", null), ("12/15 9-11am", null),
            })
            {
                var got = IntentFrame.HoursBesideDate(text, dec10) is { } h ? $"{h.Text} {h.Start} {h.End} {(h.Unclear ? "ask" : "clear")}" : null;
                if (got != want) problems.Add($"HoursBesideDate('{text}') = {got ?? "none"}, want {want ?? "none"}");
            }

            foreach (var (words, pm, want) in new (string, bool, string?)[]
            {
                ("9-11", false, "09:00 11:00"), ("9-11", true, "21:00 23:00"), ("11-1", false, "11:00 13:00"), ("1-3", true, "13:00 15:00"),
            })
            {
                var got = IntentFrame.WithPeriod(words, pm, false) is { } w ? $"{w.Start} {w.End}" : null;
                if (got != want) problems.Add($"WithPeriod('{words}', {(pm ? "pm" : "am")}) = {got ?? "none"}, want {want ?? "none"}");
            }

            using (PromptLanguage.AnswerIn("en"))
            {
                if (FrameMessages.T55("Seminar") != "\"Seminar\" was not added.") problems.Add($"T55 en: {FrameMessages.T55("Seminar")}");
                if (FrameMessages.T56(2) != "The rest was not added. Still under To confirm: 2.") problems.Add($"T56 en: {FrameMessages.T56(2)}");
            }

            using (PromptLanguage.AnswerIn("zh"))
            {
                if (FrameMessages.T55("交流会") != "「交流会」没有加。") problems.Add($"T55 zh: {FrameMessages.T55("交流会")}");
                if (FrameMessages.T56(1) != "剩下的没有加。待确认里还有 1 条。") problems.Add($"T56 zh: {FrameMessages.T56(1)}");
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        // [C17] design 22, step 17: a task typed in the chat goes through the program's flow. The model writes no value and the tool
        // loop is not called (no plain model call at all)
        (CogniCustosRuntime Rt, string Own, FrameModel Model) Task3(string name, params string[] frames)
        {
            var own = Own3(name);
            var model = new FrameModel(frames);
            var rt = CogniCustosRuntime.Create(own);
            rt.FrameClock = () => thursday;
            rt.AddModel(model);
            return (rt, own, model);
        }

        static List<string> TasksWaiting(CogniCustosRuntime rt) => rt.Gate.All()
            .Where(p => p.Status == ProposalStatus.Pending && p.Target == BuiltinTools.TargetTasksAdd)
            .Select(p =>
            {
                using var doc = System.Text.Json.JsonDocument.Parse(p.Payload);
                string F(string n) => doc.RootElement.TryGetProperty(n, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
                return F("title") + " | " + F("due");
            }).ToList();

        await Check("[C17] 「周五前交报告，记个任务」: one task under To confirm due Fri 12-11, by the program with no plain model call; confirmed, it is in the task list", async () =>
        {
            var (rt, own, model) = Task3("c17due", J("add", kind: "task", date: "周五前", title: "交报告"));
            try
            {
                var reply = await rt.ChatReplyAsync("周五前交报告，记个任务");
                var waiting = TasksWaiting(rt);
                var labels = (reply.Actions ?? []).Select(a => a.Label).ToList();
                var staged = waiting is ["交报告 | 2026-12-11"] && Waiting(rt).Count == 0 && reply.ByProgram
                             && reply.Answer.Contains("放进待确认", StringComparison.Ordinal) && labels is ["确认加进任务", "忽略这一条"];
                var press = reply.Actions?.FirstOrDefault(a => a.Id.EndsWith(":ok", StringComparison.Ordinal));
                var done = press is null ? null : await rt.ChatChoiceAsync(press.Id, press.Label);
                var listed = (await rt.Tasks.ListAsync()).Any(t => t.Title == "交报告" && t.Due == "2026-12-11" && !t.Done);
                Console.WriteLine($"      '{reply.Answer}' [{string.Join(" | ", labels)}] -> '{done?.Answer}'; waiting [{string.Join("; ", waiting)}]; plain {model.PlainCalls}, frame {model.FrameCalls}");
                return staged && listed && done?.Answer == "已加进任务：交报告，截止 12月11日 周五。" && model.PlainCalls == 0 && model.FrameCalls <= 1;   // 12-26: the program reads such a sentence itself
            }
            finally { Drop3(own); }
        });

        await Check("[C17] 「记个任务：读第三章」: asks 什么时候截止？ with 不设截止 and stages nothing; pressed (or 没有截止 typed), one task with no due date, no plain model call", async () =>
        {
            var problems = new List<string>();
            foreach (var answer in new[] { "press", "没有截止" })
            {
                var (rt, own, model) = Task3("c17nodue", J("add", kind: "task", title: "读第三章"));
                try
                {
                    var asked = await rt.ChatReplyAsync("记个任务：读第三章");
                    if (asked.Answer != "什么时候截止？" || (asked.Actions ?? []).Select(a => a.Label).ToList() is not ["不设截止"] || TasksWaiting(rt).Count != 0)
                        problems.Add($"asked: '{asked.Answer}' [{string.Join(" | ", (asked.Actions ?? []).Select(a => a.Label))}], waiting {TasksWaiting(rt).Count}");
                    var nodue = asked.Actions?.FirstOrDefault(a => a.Id.EndsWith(":nodue", StringComparison.Ordinal));
                    var staged = answer == "press"
                        ? nodue is null ? null : await rt.ChatChoiceAsync(nodue.Id, nodue.Label)
                        : await rt.ChatReplyAsync(answer);
                    var waiting = TasksWaiting(rt);
                    Console.WriteLine($"      {answer}: '{staged?.Answer}'; waiting [{string.Join("; ", waiting)}]; plain {model.PlainCalls}, frame {model.FrameCalls}");
                    if (waiting is not ["读第三章 | "] || Waiting(rt).Count != 0) problems.Add($"{answer}: waiting [{string.Join("; ", waiting)}]");
                    if (staged is null || !staged.Answer.Contains("放进待确认", StringComparison.Ordinal)) problems.Add($"{answer}: '{staged?.Answer}'");
                    if (model.PlainCalls != 0 || model.FrameCalls > 1) problems.Add($"{answer}: plain {model.PlainCalls}, frame {model.FrameCalls}");
                }
                finally { Drop3(own); }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("[C17] the due date answered (下周一 → 12-14); 改成周六 changes that card (12-24; before, a task was not changed from the chat); 帮我写一封邮件给老师请假 read as add/task goes the old way", async () =>
        {
            var problems = new List<string>();
            var (rt, own, model) = Task3("c17answer", J("add", kind: "task", title: "读第三章"), J("supply", date: "下周一"), J("change", date: "周六"));
            try
            {
                await rt.ChatReplyAsync("记个任务：读第三章");
                var staged = await rt.ChatReplyAsync("下周一");
                if (TasksWaiting(rt) is not ["读第三章 | 2026-12-14"]) problems.Add($"下周一: waiting [{string.Join("; ", TasksWaiting(rt))}] '{staged.Answer}'");
                var change = await rt.ChatReplyAsync("改成周六");
                if (TasksWaiting(rt) is not ["读第三章 | 2026-12-12"] || Waiting(rt).Count != 0 || change.Answer != "「读第三章」的截止已改成 12月12日 周六，还在待确认里。")
                    problems.Add($"改成周六: waiting [{string.Join("; ", TasksWaiting(rt))}], cards {Waiting(rt).Count}, '{change.Answer}'");
                Console.WriteLine($"      下周一: '{staged.Answer}'; 改成周六: '{change.Answer}'");
            }
            finally { Drop3(own); }

            var (rt2, own2, model2) = Task3("c17mail", J("add", kind: "task", title: "写一封邮件给老师请假"));
            try
            {
                var reply = await rt2.ChatReplyAsync("帮我写一封邮件给老师请假");
                Console.WriteLine($"      写邮件: '{reply.Answer}' by program {reply.ByProgram}; plain {model2.PlainCalls}; frame open {rt2.CurrentFrame is not null}");
                // F9 (12-24): the program writes it itself, with blanks for what was not said; before that a model did
                if (!reply.ByProgram || !reply.Answer.StartsWith("主题：请假", StringComparison.Ordinal) || TasksWaiting(rt2).Count != 0 || Waiting(rt2).Count != 0 || rt2.CurrentFrame is { IsTask: true })
                    problems.Add($"写邮件: by program {reply.ByProgram}, plain {model2.PlainCalls}, tasks {TasksWaiting(rt2).Count}");
            }
            finally { Drop3(own2); }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("[C17] the task gate: a request to write, draft or send a mail, a letter or a message stays on the old way; a task stays a task (Fable, open item 620)", () =>
        {
            var tasks = new[]
            {
                "周五前交报告，记个任务", "下周三之前交实验报告", "记个任务：读第三章", "周五要交报告", "交信息系统作业，周五截止",
                "回家前交报告，记个待办", "记个任务：周五前给老师发邮件交报告", "remind me to submit the lab report by Friday",
                "add a task: email the lecturer about the deadline", "the report is due on Friday",
            };
            var writes = new[]
            {
                "帮我写封邮件跟老师说作业要晚点交", "write an email asking to submit my report late", "给老师发个消息说我明天交不了作业",
                "帮我起草一封信，说报告周五前交", "回复老师的邮件，说作业周五截止", "email my lecturer that I will submit late",
                "draft a message to my group about the deadline", "帮我写一封邮件，问作业能不能晚点交",
            };
            var wrong = tasks.Where(s => !CogniCustosRuntime.TaskTurnSaidForTests(s)).Select(s => s + " -> not a task")
                .Concat(writes.Where(CogniCustosRuntime.TaskTurnSaidForTests).Select(s => s + " -> a task")).ToList();
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        // [C13] design 22, 10.3; design 40, 10: a delete is listed and led to the Calendar page, nothing is deleted
        await Check("[C13] the thing to delete is read from the model's title words, else from the sentence; none for 删掉它 / 不要了", () =>
        {
            var cases = new (string Said, string Title, string Want)[]
            {
                ("把明天的小组会删掉", "", "小组会"), ("帮我把周五的讲座删了", "", "讲座"), ("取消明天的作业提醒", "", "作业"), ("小组会不去了", "", "小组会"),
                ("delete tomorrow's group meeting", "", "group meeting"), ("cancel the quiz on Friday", "", "quiz"), ("把明天的小组会删掉", "明天的小组会", "小组会"),
                ("删掉它", "", ""), ("不要了", "", ""), ("把明天的都删了", "", ""),
            };
            var wrong = cases.Select(c => (c, Got: CogniCustosRuntime.DeleteThingForTests(c.Said, c.Title))).Where(x => x.Got != x.c.Want)
                .Select(x => $"'{x.c.Said}' -> '{x.Got}', want '{x.c.Want}'").ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("[C13] the listed answer and the press, word for word, in Chinese and English; the calendar keeps its entry", async () =>
        {
            var problems = new List<string>();
            foreach (var (said, frame, title, list, label, pressed) in new[]
            {
                ("把明天的小组会删掉", J("cancel", date: "明天", title: "小组会"), "小组会",
                    "日历里找到 1 条「小组会」：\n- 小组会 12月11日 周五 15:00–16:00\n删除要在日历页做，我没有删任何东西。", "去日历页看这一天", "在日历页看 12月11日 周五，要改、要删都在那里。"),
                ("delete tomorrow's group meeting", J("cancel", date: "tomorrow", title: "group meeting"), "Group meeting",
                    "1 calendar entry matches \"group meeting\":\n- Group meeting Fri 11 Dec, 15:00–16:00\nDeleting is done on the Calendar page. I have not deleted anything.",
                    "Open this day in the calendar", "Fri 11 Dec on the Calendar page: change or delete the entry there."),
            })
            {
                var own = Own3("c13text");
                try
                {
                    var rt = CogniCustosRuntime.Create(own);
                    rt.FrameClock = () => thursday;
                    rt.AddModel(new FrameModel([frame]));
                    await rt.Schedule.AddAsync("2026-12-11", "15:00", "16:00", title, null);
                    var reply = await rt.ChatReplyAsync(said);
                    var buttons = (reply.Actions ?? []).Select(a => a.Label + "=" + a.Id).ToList();
                    var press = await rt.ChatReplyAsync(label);
                    Console.WriteLine($"      '{reply.Answer.Replace("\n", " / ")}' [{string.Join(" | ", buttons)}] -> '{press.Answer}' open {press.Open}");
                    if (reply.Answer != list || buttons is not [var b] || b != label + "=cal:day:2026-12-11" || !reply.ByProgram) problems.Add(said + ": listed");
                    if (press.Answer != pressed || press.Open != "cal:day:2026-12-11") problems.Add(said + ": pressed");
                    if ((await rt.Schedule.ListRangeAsync("2026-01-01", "2027-12-31")).Count != 1 || rt.Gate.Pending().Count != 0) problems.Add(said + ": something changed");
                }
                finally { Drop3(own); }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("[C13] a card under To confirm that is not in the calendar: the answer says it is there and how to drop it; nothing changes", async () =>
        {
            var own = Own3("c13wait");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => thursday;
                rt.AddModel(new FrameModel([J("cancel", date: "明天", title: "小组会")]));
                rt.Gate.ProposeSet("新增日程：小组会", "", [new CogniCustos.Contracts.Change(PlannerTools.TargetScheduleAdd,
                    """{"title":"小组会","date":"2026-12-11","start":"15:00","end":"16:00"}""")]);
                var reply = await rt.ChatReplyAsync("把明天的小组会删掉");
                var pending = rt.Gate.Pending().Count;
                Console.WriteLine($"      '{reply.Answer}' [{string.Join(" | ", reply.Choices ?? [])}]; pending {pending}");
                return reply.Answer == "「小组会」还在待确认里，没有进日历。要撤掉，点下面的「忽略这一条」。" && reply.Choices is ["忽略这一条"] && pending == 1 && reply.ByProgram;
            }
            finally { Drop3(own); }
        });
    }
}
