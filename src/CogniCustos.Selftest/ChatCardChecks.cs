using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Testing;

namespace CogniCustos.Selftest;

/// <summary>[C12] Design 22, 4.1 and design 40, section 3: which proposals a turn gives the window as cards under its answer.</summary>
internal static partial class Program
{
    private static async Task ChatCardChecks()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        static IReadOnlyList<string> Waiting(CogniCustosRuntime rt) =>
            rt.Gate.All().Where(p => p.Status == ProposalStatus.Pending && p.Target == PlannerTools.TargetScheduleAdd).Select(p => p.Id).ToList();
        static string Ids(IReadOnlyList<string>? ids) => ids is null ? "null" : "[" + string.Join(",", ids) + "]";

        await Check("chat cards (22 4.1, 40 3-4): a typed turn that stages an entry gives its id as the one card; changing it by typing keeps the id and gives no card; a new thing gives its own", async () =>
        {
            var own = Own("cards-typed");
            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                rt.AddModel(new FrameModel(
                    J("add", date: "周五", time: "下午三点", title: "小组会"),
                    J("change", time: "下午四点"),
                    J("add", date: "明天", time: "晚上8点", title: "交作业")));
                var problems = new List<string>();
                var added = await rt.ChatReplyAsync("帮我设一个周五下午三点的小组会");
                var first = Waiting(rt);
                Console.WriteLine($"      added: {added.Answer.Replace("\n", " / ")} | cards {Ids(added.Cards)} | buttons {string.Join(", ", added.Actions?.Select(a => a.Id) ?? [])}");
                if (first.Count != 1 || added.Cards is not [var card] || card != first[0]) problems.Add("added: cards " + Ids(added.Cards) + ", waiting " + Ids(first));
                // 40, 3-2 hides these two beside one card: the turn must still carry them (the command line and LeadNote use them)
                if (added.Actions?.Any(a => a.Id.EndsWith(":ok", StringComparison.Ordinal)) != true
                    || added.Actions?.Any(a => a.Id.EndsWith(":drop", StringComparison.Ordinal)) != true) problems.Add("added: no :ok / :drop button");
                var changed = await rt.ChatReplyAsync("改成下午四点");
                Console.WriteLine($"      changed: {changed.Answer.Replace("\n", " / ")} | cards {Ids(changed.Cards)} | waiting {Ids(Waiting(rt))}");
                if (changed.Cards is not null || Waiting(rt) is not [var same] || same != first[0]) problems.Add("changed: cards " + Ids(changed.Cards) + ", waiting " + Ids(Waiting(rt)));
                var other = await rt.ChatReplyAsync("明天晚上8点提醒我交作业");
                var now = Waiting(rt);
                Console.WriteLine($"      new thing: {other.Answer.Replace("\n", " / ")} | cards {Ids(other.Cards)} | waiting {Ids(now)}");
                if (other.Cards is not [var second] || second == first[0] || now.Count != 2 || !now.Contains(second)) problems.Add("new thing: cards " + Ids(other.Cards) + ", waiting " + Ids(now));
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(own);
            }
        });

        await Check("chat cards (22 4.1): a question that stages nothing (上午还是下午) gives no card; the press that stages it (下午) gives its card", async () =>
        {
            var own = Own("cards-press");
            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => CalendarCases.DefaultToday;
                rt.AddModel(new FrameModel(J("add", date: "明天", time: "8点", title: "开会")));
                var ask = await rt.ChatReplyAsync("明天8点开会");
                var pm = ask.Actions?.FirstOrDefault(a => a.Id.EndsWith("ampm:pm", StringComparison.Ordinal));
                var pressed = pm is null ? null : await rt.ChatChoiceAsync(pm.Id, pm.Label);
                var waiting = Waiting(rt);
                Console.WriteLine($"      asked: cards {Ids(ask.Cards)}; pressed: {pressed?.Answer.Replace("\n", " / ")} | cards {Ids(pressed?.Cards)} | waiting {Ids(waiting)}");
                return ask.Cards is null && waiting is [var id] && pressed?.Cards is [var card] && card == id;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(own);
            }
        });

        await Check("chat cards (22 4.1): a picture turn that stages its entry gives that proposal as the card", async () =>
        {
            const string notice = "ABC123 Lab\nThursday, 17 December 2026, 2:00pm-4:00pm\nLab 3";
            var own = Own("cards-picture");
            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.AddModel(new ClashModel());
                rt.FrameClock = () => CalendarCases.DefaultToday;
                rt.Vision = new FakeVision(notice);
                var reply = await rt.ChatReplyWithImageAsync("帮我加进日历", await rt.ReadImageAsync(TinyPng));
                var waiting = Waiting(rt);
                Console.WriteLine($"      picture: {reply.Answer.Replace("\n", " / ")} | cards {Ids(reply.Cards)} | staged {reply.ImageProposalId ?? "null"} | waiting {Ids(waiting)}");
                return reply.ImageProposalId is { } staged && reply.Cards is [var card] && card == staged && waiting is [var id] && id == staged;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(own);
            }
        });

        await Check("chat cards (12-17 ruling, P09): a task gets a card like a calendar entry; a proposal that writes two things gets none", async () =>
        {
            var own = Own("cards-task");
            var was = PromptLanguage.Code;
            PromptLanguage.Set("en");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.ClassifyByModel = false;
                var model = new ScriptedChatProvider(
                    """{"action":"tool","tool":"task.add","args":{"title":"CST334 essay","due":"2027-03-05","level":"short"}}""",
                    """{"action":"answer","text":"It waits under To confirm."}""", """{"action":"answer","text":"ok"}""");
                rt.AddModel(model);
                var reply = await rt.ChatReplyAsync("add a task: CST334 essay, due 5 March");
                var task = reply.Cards is [var id] && rt.Gate.Get(id)?.Target == BuiltinTools.TargetTasksAdd;
                // a turn during which one proposal of two writes is put there
                model.OnCall = () =>
                {
                    model.OnCall = null;
                    rt.Gate.ProposeSet("two", "", [new Change(BuiltinTools.TargetTasksAdd, """{"title":"a","due":null,"level":"short"}"""),
                        new Change(PlannerTools.TargetScheduleAdd, """{"date":"2027-03-05","start":"09:00","end":"10:00","title":"b"}""")]);
                };
                var before = rt.Gate.Pending().Count;
                var two = await rt.ChatReplyAsync("explain what a stack is");
                var none = two.Cards is null && rt.Gate.Pending().Count == before + 1;
                Console.WriteLine($"      task card {task}: {Ids(reply.Cards)} | two writes in one, no card {none}: {Ids(two.Cards)}, waiting {before} -> {string.Join(" ; ", rt.Gate.Pending().Select(p => p.Title + "/" + p.Changes.Count))}");
                return task && none;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(own);
            }
        });

        await Check("chat cards (22 4.1): a planner turn that stages two entries gives both, in the order they were put under To confirm; the next question gives none", async () =>
        {
            var own = Own("cards-planner");
            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.ClassifyByModel = false; // the planner's own way: the intent frame is not under test here
                rt.AddModel(new ScriptedChatProvider(
                    """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-02","start":"15:00","end":"16:00","title":"测验"}}""",
                    """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-03","start":"10:00","end":"11:00","title":"小组会"}}""",
                    """{"action":"answer","text":"放进待确认了。"}""", """{"action":"answer","text":"好"}"""));
                var reply = await rt.ChatReplyAsync("帮我安排 3 月 2 日下午三点的测验和 3 月 3 日上午十点的小组会");
                var titles = reply.Cards?.Select(id => rt.Gate.Get(id)?.Changes is [{ } change] ? change.Payload : "?")
                    .Select(payload => System.Text.Json.JsonDocument.Parse(payload).RootElement.GetProperty("title").GetString()).ToList() ?? [];
                var next = await rt.ChatReplyAsync("那天还有别的吗");
                Console.WriteLine($"      planner: cards {Ids(reply.Cards)} = {string.Join(", ", titles)} | next: cards {Ids(next.Cards)}");
                return titles is ["测验", "小组会"] && next.Cards is null && Waiting(rt).Count == 2;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(own);
            }
        });
    }
}
