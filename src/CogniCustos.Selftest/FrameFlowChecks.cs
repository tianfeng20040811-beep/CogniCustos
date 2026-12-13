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
        public string Id => "builtin:frame-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult("好的。");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            FrameCalls++;
            var next = _next < frames.Length ? frames[_next++] : J("chat");
            if (next == "throw") throw new InvalidOperationException("scripted failure");
            return Task.FromResult(next);
        }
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

        await Check("frame flow: 明天3点 asks morning or afternoon; 下午 stages 15:00; 下周一 with 记成全天 stages all day", async () =>
        {
            var (rt, own) = Make("ff-ampm", J("add", date: "明天", time: "3点", title: "开会"), J("add", date: "下周一", title: "交报告"));
            try
            {
                var problems = new List<string>();
                var ask = await rt.ChatReplyAsync("明天3点开会");
                var pm = ask.Actions?.FirstOrDefault(a => a.Id.EndsWith("ampm:pm", StringComparison.Ordinal));
                if (pm is null) problems.Add("no 下午 button: " + ask.Answer);
                else
                {
                    await rt.ChatChoiceAsync(pm.Id, pm.Label);
                    if (!Waiting(rt).Any(p => p.Payload.Contains("\"start\":\"15:00\"", StringComparison.Ordinal) && p.Payload.Contains("2026-12-11", StringComparison.Ordinal)))
                        problems.Add("not staged at 15:00");
                }

                var monday = await rt.ChatReplyAsync("帮我记一下下周一交报告");
                var allDay = monday.Actions?.FirstOrDefault(a => a.Id.EndsWith("allday", StringComparison.Ordinal));
                if (allDay is null) problems.Add("no all-day button: " + monday.Answer);
                else
                {
                    await rt.ChatChoiceAsync(allDay.Id, allDay.Label);
                    if (!Waiting(rt).Any(p => p.Payload.Contains("2026-12-14", StringComparison.Ordinal) && p.Payload.Contains("\"start\":\"\"", StringComparison.Ordinal)))
                        problems.Add("not staged all day on 12-14");
                }

                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop3(own); }
        });

        await Check("frame flow: cancel after staging keeps the card (T21); a question stages nothing; a failure on a request answers T14", async () =>
        {
            var (rt, own) = Make("ff-cancel",
                J("add", date: "明天", time: "晚上8点", title: "交作业"),
                J("cancel"),
                J("ask", date: "12月20日", title: "考试"),
                "throw");
            try
            {
                var problems = new List<string>();
                await rt.ChatReplyAsync("明天晚上8点提醒我交作业");
                var cancel = await rt.ChatReplyAsync("算了不要了");
                if (cancel.Answer != FrameMessages.T21() || Waiting(rt).Count != 1) problems.Add("cancel: " + cancel.Answer);
                var ask = await rt.ChatReplyAsync("考试是12月20日吗");
                if (Waiting(rt).Count != 1 || ask.ByProgram) problems.Add("ask staged or was the program's");
                rt.ResetConversation();
                var failed = await rt.ChatReplyAsync("帮我把明天的课加到日历");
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
                };
                foreach (var (said, want) in titles)
                    if (CogniCustosRuntime.TitleFromSentenceForTests(said) is var got && got != want) problems.Add($"title of '{said}': '{got}', want '{want}'");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop3(own); }
        });

        await Check("frame flow: a button still works five unrelated turns later and expires on the sixth; old buttons after a reset expire", async () =>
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
                return alive && expired.Answer == FrameMessages.Expired() && Waiting(rt).Count == 0;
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
                        if (!b.Title.Contains("线上（Webex）")) problems.Add("place not 线上（Webex）");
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
    }
}
