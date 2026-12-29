using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 50, A, and design 47, 3-8: a sentence that goes on about the guide's answer or about the picture sent before.</summary>
internal static partial class Program
{
    /// <summary>Says yes to the sentences of <paramref name="yes"/> when asked what they follow on from; every frame is the one <see cref="Frame"/> gives.</summary>
    private sealed class FollowModel(string id, params string[] yes) : IConstrainedModelProvider
    {
        public List<string> Asked { get; } = [];
        public List<string> Systems { get; } = [];
        public List<string> Users { get; } = [];
        public int Frames { get; private set; }
        public string Act { get; set; } = "ask";

        /// <summary>A yes is said only of the picture, never of the guide's answer.</summary>
        public bool OnlyPicture { get; init; }
        public string DateText { get; set; } = "";
        public string TitleText { get; set; } = "";
        public string Can { get; set; } = "yes";

        /// <summary>The one yes/no question gets no answer, as from a model still loading.</summary>
        public bool Late { get; init; }
        public string Id => id;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Users.Add(user);
            return Task.FromResult("made-up answer");
        }

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (output.KeepPrefix)
            {
                Frames++;
                return Task.FromResult(System.Text.Json.JsonSerializer.Serialize(new { act = Act, kind = "event", which = Array.Empty<int>(), all = false, date_text = DateText, time_text = "", title_text = TitleText, place_text = "" },
                    new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            }

            if (ReferenceEquals(output, FollowUp.Output))
            {
                Asked.Add(user);
                Systems.Add(system);
                if (Late) throw new OperationCanceledException();
                return Task.FromResult(yes.Any(y => user.EndsWith("｜学生：" + y, StringComparison.Ordinal) && (!OnlyPicture || system == FollowUp.System(FollowKind.Picture))) ? """{"answer": "yes"}""" : """{"answer": "no"}""");
            }

            if (ReferenceEquals(output, GuidePick.CanOutput)) return Task.FromResult("{\"answer\": \"" + Can + "\"}");
            if (ReferenceEquals(output, WorkNow.WhereOutput)) return Task.FromResult("""{"where": "reply"}""");
            return Task.FromResult("""{"about_app": false}""");
        }
    }

    private static async Task FollowUpChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder) { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }
        static string Topic(ChatReply reply) => string.Join(",", reply.Route?.Guide.Select(g => g.Id) ?? []);

        await Check("follow-up (design 50, A5 and A6): a word that is not in the text before needs no model; only the word yes is a yes", () =>
        {
            const string page = "提醒设置\n截止日期、提前量";
            var other = new[] { "什么是死锁", "死锁是什么意思？", "请问什么是第三范式", "explain normal forms", "what is a primary key", "What's a deadlock?", "解释一下递归", "what does ACID mean", "what's the difference between TCP and UDP" };
            var on = new[] { "下一步是什么", "步骤是什么", "区别是什么", "解释一下", "解释清楚一点", "what are the steps", "what's the difference", "explain more", "什么是提前量", "提前量是什么意思", "这是什么意思", "what is it", "上面那个是什么", "怎么关掉", "能提前一天吗", "what if it fails", "什么时候提醒", "第二步是什么意思" };
            var wrong = other.Where(s => !FollowUp.AsksOtherWord(s, page)).Concat(on.Where(s => FollowUp.AsksOtherWord(s, page))).ToList();
            var longText = new string('字', 900);
            if (wrong.Count > 0) Console.WriteLine("      wrong: " + string.Join(" / ", wrong));
            return Task.FromResult(wrong.Count == 0
                && FollowUp.IsYes("""{"answer": "yes"}""") && !FollowUp.IsYes("""{"answer": "no"}""") && !FollowUp.IsYes("yes") && !FollowUp.IsYes(null) && !FollowUp.IsYes("[]")
                && FollowUp.User(FollowKind.Guide, "到点提醒", " 怎么关掉 ") == "刚讲过：《到点提醒》｜学生：怎么关掉"
                && FollowUp.User(FollowKind.Picture, longText, "在哪").Length < FollowUp.MaxText + 20
                && !FollowUp.System(FollowKind.Guide).Contains('\r') && FollowUp.System(FollowKind.Guide).Contains("刚讲过：《新增日程》｜学生：那删掉呢 → yes")
                && FollowUp.System(FollowKind.Picture).Contains("图里的字：Talk by Dr Tan"));
        });

        await Check("follow-up (design 50 A2, design 47 3-8): the sentence after a guide answer goes to the topic it brings up, or stays; one turn only, never for something to do", async () =>
        {
            if (RepoRoot() is null) return true;
            var folder = Own("follow-guide");
            try
            {
                async Task<(ChatReply Last, FollowModel Model)> Talk(string id, string[] yes, params string[] said)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new FollowModel(id, yes);
                    runtime.AddModel(model);
                    ChatReply reply = null!;
                    foreach (var s in said)
                        if (s == "(new)") runtime.ResetConversation();
                        else reply = await runtime.ChatReplyAsync(s);
                    return (reply, model);
                }

                const string tiny = "builtin:follow-test", three = "ollama:follow-test:3b", seven = "ollama:follow-test:7b";
                var bad = new List<string>();
                // which topic: the one the sentence brings up, on all three sizes
                foreach (var id in new[] { tiny, three, seven })
                    foreach (var (first, next, topic) in new[]
                             {
                                 ("怎么新增日程", "那删除呢", "add-schedule"), ("怎么导入资料", "那怎么移除", "ask-materials"),
                                 // review 12-23: words any topic could be asked about stay with the last one
                                 ("怎么新增日程", "那删掉呢", "add-schedule"), ("怎么导入资料", "那怎么删掉", "ask-materials"), ("怎么导入资料", "要是导错了呢", "ask-materials"),
                                 ("怎么读邮件", "多久读一次", "mail"), ("怎么新增日程", "能删掉吗", "add-schedule"), ("怎么新增日程", "那手机呢", "phone-calendar"),
                                 ("How do I add an event?", "can I undo it", "add-schedule"), ("怎么加任务", "截止日期怎么改", "tasks"),
                                 ("怎么读邮件", "那门户呢", "portal"), ("怎么导入资料", "一次能导几个", "ask-materials"), ("怎么新增日程", "是不是要花钱", "add-schedule"),
                                 ("How do I add a task?", "and how do I delete it", "tasks"), ("how do I import materials", "can I remove it", "ask-materials"),
                             })
                    {
                        var (reply, model) = await Talk(id, [next], first, next);
                        if (reply.Route is not { Kind: "how-to", Basis: "follow-guide", FollowUp: "guide:yes" } || !Topic(reply).StartsWith(topic, StringComparison.Ordinal) || model.Asked.Count != 1)
                            bad.Add($"{id} {first} > {next}: {reply.Route?.Basis} {reply.Route?.FollowUp} {Topic(reply)} ({model.Asked.Count})");
                    }

                // 12-26: whether the program runs on a phone is told by the program (T365); the page on the calendar's export alone read as "yes"
                var (phone, _) = await Talk(three, [], "怎么新增日程", "手机上也能用吗");
                if (phone.Route is not { Basis: "other-device" } || !phone.Answer.Contains("Windows", StringComparison.Ordinal)) bad.Add($"phone: {phone.Route?.Basis}");
                // 12-29: what needs the network is told by the program in one sentence, mail with it, and not by a page of the guide
                var (net, _) = await Talk(three, [], "怎么读邮件", "要联网吗");
                if (net.Route is not { Basis: "app-fact" } || !net.Answer.Contains("从邮箱服务器收信", StringComparison.Ordinal)) bad.Add($"net: {net.Route?.Basis} {net.Answer}");
                // a sentence that leans on the last answer is asked about before the intent frame; the others after it
                var (_, leaning) = await Talk(three, ["那删除呢"], "怎么新增日程", "那删除呢");
                if (leaning.Frames != 0) bad.Add($"the frame was asked {leaning.Frames} times about 那删除呢");
                // not about the program: as before, and the record says it was asked
                var (no, _) = await Talk(three, [], "怎么新增日程", "牛顿第二定律讲的是什么内容");
                if (no.Route is not { Kind: not "how-to", FollowUp: "guide:no" }) bad.Add($"no: {no.Route}");
                // A5: no model
                var (word, unasked) = await Talk(three, ["什么是死锁"], "怎么新增日程", "什么是死锁");
                if (word.Route is not { Kind: not "how-to" } || unasked.Asked.Count != 0) bad.Add($"A5: {word.Route} ({unasked.Asked.Count})");
                // R1: only the next sentence; a new conversation forgets it
                var (later, lateModel) = await Talk(three, ["那删除呢"], "怎么新增日程", "谢谢", "那删除呢");
                var (fresh, freshModel) = await Talk(three, ["那删除呢"], "怎么新增日程", "(new)", "那删除呢");
                if (lateModel.Asked.Count != 0 || freshModel.Asked.Count != 0) bad.Add($"kept too long: {later.Route} / {fresh.Route}");
                // review 12-23: the model is still loading, or there is none: a sentence that names nothing stays with the topic, one that does is as before
                foreach (var (next, stays) in new[] { ("那删除呢", true), ("那怎么改", true), ("牛顿第二定律呢", false) })
                    foreach (var none in new[] { false, true })
                    {
                        var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        if (!none) runtime.AddModel(new FollowModel(three, next) { Late = true });
                        await runtime.ChatReplyAsync("怎么新增日程");
                        var late = await runtime.ChatReplyAsync(next);
                        if (stays != (Topic(late) == "add-schedule" && late.Route?.Basis == "follow-guide")) bad.Add($"no answer ({(none ? "no model" : "late")}) {next}: {late.Route}");
                    }

                // and a chain: the follow-up's own answer is one to follow on from
                var (chain, chained) = await Talk(three, ["那门户呢", "多久读一次"], "怎么读邮件", "那门户呢", "多久读一次");
                if (Topic(chain) != "portal" || chained.Asked.Count != 2) bad.Add($"chain: {Topic(chain)} ({chained.Asked.Count})");
                // R3: something to do is done, not looked up
                var (todo, doModel) = await Talk(three, ["那帮我把明天的会删掉"], "怎么新增日程", "那帮我把明天的会删掉");
                if (todo.Route?.Kind == "how-to" || doModel.Asked.Count != 0) bad.Add($"R3: {todo.Route} ({doModel.Asked.Count})");
                // R5: the smallest gives the topic as written; where the model reads nothing on it, the program says so
                async Task<string> Unsaid(string id, string first, string next)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new FollowModel(id, next) { Can = "unsaid" });
                    await runtime.ChatReplyAsync(first);
                    return (await runtime.ChatReplyAsync(next)).Answer;
                }

                var (s3, s7, s1, en) = (await Unsaid(three, "怎么新增日程", "是不是要花钱"), await Unsaid(seven, "怎么新增日程", "是不是要花钱"),
                    await Unsaid(tiny, "怎么新增日程", "是不是要花钱"), await Unsaid(three, "How do I add a task?", "is it free of charge"));
                if (s3 != "《添加、修改、删除日程》里没有写这一点。" || s7 != s3 || !s1.Contains("在「今天」页点「新增日程」") || !en.EndsWith("does not cover this.", StringComparison.Ordinal))
                    bad.Add($"R5: {s3} | {s7} | {s1[..Math.Min(40, s1.Length)]} | {en}");
                // the 7B words the answer, and is told what came before
                var (_, seventh) = await Talk(seven, ["那删除呢"], "怎么新增日程", "那删除呢");
                if (!seventh.Users.Any(u => u.Contains("（刚才问过：怎么新增日程）那删除呢"))) bad.Add("the 7B was not told what was asked before");
                foreach (var b in bad) Console.WriteLine("      " + b);
                return bad.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("follow-up (design 50, A3 and A4): after a picture a question with no picture word is asked about, from 3B up; after a guide answer the guide comes first", async () =>
        {
            if (RepoRoot() is null) return true;
            var folder = Own("follow-picture");
            try
            {
                static bool OnPicture(ChatReply reply) => reply.Notes.Any(n => n.StartsWith("参考了刚才那张图片", StringComparison.Ordinal));
                async Task<(ChatReply Last, FollowModel Model)> Talk(string id, string[] yes, params string[] said)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new FollowModel(id, yes) { OnlyPicture = !yes.Contains("那删除呢") };
                    runtime.AddModel(model);
                    await runtime.ChatReplyWithImageAsync("这是什么", new ImageReading(ImageReadOutcome.Read, "Career Talk by Ms Lee. Dewan Kuliah A. Light refreshments provided.", false, "test", 0));
                    ChatReply reply = null!;
                    foreach (var s in said) reply = await runtime.ChatReplyAsync(s);
                    return (reply, model);
                }

                const string tiny = "builtin:follow-test", three = "ollama:follow-test:3b", food = "有没有吃的";
                var bad = new List<string>();
                var (yes, asked) = await Talk(three, [food], food);
                if (asked.Asked.Count != 1 || !asked.Asked[0].StartsWith("图里的字：Career Talk", StringComparison.Ordinal) || !OnPicture(yes)) bad.Add($"yes: {asked.Asked.Count} {yes.Route}");
                var (no, other) = await Talk(three, [], food);
                if (other.Asked.Count != 1 || OnPicture(no) || no.Route?.FollowUp != "picture:no") bad.Add($"no: {other.Asked.Count} {no.Route}");
                var (_, small) = await Talk(tiny, [food], food);
                if (small.Asked.Count != 0) bad.Add("the smallest model was asked about the picture");
                // both hold: the guide first, then the picture, never more than two questions
                var (guide, first) = await Talk(three, ["那删除呢"], "怎么新增日程", "那删除呢");
                if (guide.Route is not { Basis: "follow-guide", FollowUp: "guide:yes" } || first.Asked.Count != 1) bad.Add($"guide first: {guide.Route} ({first.Asked.Count})");
                var (after, both) = await Talk(three, [food], "怎么新增日程", food);
                if (both.Asked.Count != 2 || !both.Asked[0].StartsWith("刚讲过", StringComparison.Ordinal) || !OnPicture(after)) bad.Add($"both: {after.Route} {string.Join(" | ", both.Asked)}");
                // naming the picture goes to the picture; a leaning sentence the guide has nothing to do with is asked about, for much may have been spoken of since (12-29)
                var (byName, named) = await Talk(three, [], "怎么新增日程", "那张图里写了几点");
                var (leaning, leans) = await Talk(three, ["那讲的人是谁"], "怎么新增日程", "那讲的人是谁");
                var (other2, others) = await Talk(three, [], "怎么新增日程", "那讲的人是谁");
                if (named.Asked.Count != 0 || leans.Asked.Count != 2 || others.Asked.Count != 2 || !OnPicture(byName) || !OnPicture(leaning) || OnPicture(other2)) bad.Add($"named {named.Asked.Count} {OnPicture(byName)}, leaning {leans.Asked.Count} {OnPicture(leaning)}, not {others.Asked.Count} {OnPicture(other2)}");
                foreach (var b in bad) Console.WriteLine("      " + b);
                return bad.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("follow-up (design 50, A8): 怎么把明天的会改到周五 is answered from the guide when the frame reads a question, and done when it reads a change", async () =>
        {
            if (RepoRoot() is null) return true;
            var folder = Own("follow-how");
            try
            {
                async Task<ChatReply> Turn(string act, string sentence)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var clock = new DateTime(2026, 12, 14, 9, 0, 0);
                    runtime.FrameClock = () => clock;
                    await runtime.Schedule.AddAsync("2026-12-15", "10:00", "11:00", "小组会", null);
                    runtime.AddModel(new FollowModel("builtin:follow-test") { Act = act, DateText = "周五", TitleText = "小组会" });
                    return await runtime.ChatReplyAsync(sentence);
                }

                var (ask, change) = (await Turn("ask", "怎么把明天的小组会改到周五"), await Turn("change", "怎么把明天的小组会改到周五"));
                // review 12-23: adding a reference or dropping a course is no entry of the calendar
                foreach (var other in new[] { "怎么添加参考文献", "怎么取消选课" })
                    if (await Turn("ask", other) is { } o && Topic(o) == "add-schedule") { Console.WriteLine($"      {other}: {o.Route}"); return false; }
                // by hand or in the chat (12-24: the chat topic explains changing an entry too): either page answers it
                var fine = ask.Route is { Kind: "how-to" } && Topic(ask).Split(',')[0] is "add-schedule" or "chat-schedule" && change.Route is { Basis: "frame-c1" };
                if (!fine) Console.WriteLine($"      ask {Topic(ask)} {ask.Route}\n      change {change.Route} {change.Answer}");
                return fine;
            }
            finally { Drop(folder); }
        });

        await Check("settings button (design 50, A7): mail or the portal asked about before either was read is answered by the program, with a button that opens the settings", async () =>
        {
            var folder = Own("follow-settings");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var model = new FollowModel("ollama:follow-test:3b");
                runtime.AddModel(model);
                var mail = await runtime.ChatReplyAsync("最近有什么邮件");
                var pressed = mail.Actions is [{ Id: CogniCustosRuntime.MailSettingsAction } go] ? await runtime.ChatChoiceAsync(go.Id, go.Label) : null;
                var portal = await runtime.ChatReplyAsync("学校门户上有什么作业要交");
                var typed = portal.Actions is [{ } button] ? await runtime.ChatReplyAsync(button.Label) : null;
                var fine = mail.ByProgram && mail.Answer.Contains("还没有读过邮件") && pressed is { Open: "set:mail", ByProgram: true }
                           && portal.ByProgram && portal.Answer.Contains("还没有读过学校门户") && typed is { Open: "set:portal" } && model.Users.Count == 0;
                if (!fine) Console.WriteLine($"      mail {mail.Answer} [{string.Join(",", mail.Actions?.Select(a => a.Id) ?? [])}] > {pressed?.Open}\n      portal {portal.Answer} [{string.Join(",", portal.Actions?.Select(a => a.Id) ?? [])}] > {typed?.Open}; model asked {model.Users.Count}");
                return fine;
            }
            finally { Drop(folder); }
        });

        await Check("how early a reminder comes (12-24): the assistant names the time that is set, opens its setting, and never says that it is fixed", async () =>
        {
            var folder = Own("follow-lead");
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var model = new FollowModel("builtin:follow-test");
                runtime.AddModel(model);
                runtime.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
                await runtime.Schedule.AddAsync("2026-12-30", "15:00", "17:00", "小组会", null);
                var first = await runtime.ChatReplyAsync("小组会开始前一个小时提醒我一下");
                var pressed = first.Actions is [{ Id: CogniCustosRuntime.ReminderSettingsAction } go] ? await runtime.ChatChoiceAsync(go.Id, go.Label) : null;
                SettingsStore.Update(runtime.SettingsPath, s => s with { ReminderLeadMinutes = 60 });
                var second = await runtime.ChatReplyAsync("小组会开始前一个小时提醒我一下");
                var third = await runtime.ChatReplyAsync("小组会提前半小时提醒我");
                var fine = first.ByProgram && first.Answer.Contains("小组会") && first.Answer.Contains("现在是开始前 15 分钟") && pressed is { Open: "set:reminders", ByProgram: true }
                           && second.Answer.Contains("开始前 1 小时提醒，正好是你要的") && second.Actions is not { Count: > 0 } && third.Answer.Contains("现在是开始前 1 小时")
                           && !new[] { first, second, third }.Any(r => r.Answer.Contains("改不了")) && model.Users.Count == 0 && runtime.Gate.Pending().Count == 0;
                if (!fine) Console.WriteLine($"      1 {first.Answer} [{string.Join(",", first.Actions?.Select(a => a.Id) ?? [])}] > {pressed?.Open}\n      2 {second.Answer}\n      3 {third.Answer}; model {model.Users.Count}");
                return fine;
            }
            finally { Drop(folder); }
        });
    }
}
