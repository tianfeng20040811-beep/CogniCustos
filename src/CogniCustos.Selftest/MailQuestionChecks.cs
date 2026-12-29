using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 41: questions about the student's own mail, against a made-up ledger (no real mailbox is touched).</summary>
internal static partial class Program
{
    /// <summary>
    /// Design 41: a model on this computer. The intent frame gets "ask" unless the sentence has its own frame; the mail question's
    /// one word (R4) is looked up by sentence ("other" when not listed); the chat gets a fixed answer. Everything it saw is kept.
    /// </summary>
    private sealed class MailModel(IReadOnlyDictionary<string, string> kinds, IReadOnlyDictionary<string, string>? frames = null)
        : IConstrainedModelProvider
    {
        public List<string> KindAsked { get; } = [];
        public List<string> Seen { get; } = [];
        public string Id => "builtin:check-mail";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            lock (Seen) Seen.Add(system + "\n" + user);
            return Task.FromResult("""{"action":"answer","text":"好的。"}""");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            lock (Seen) Seen.Add(system + "\n" + user);
            if (ReferenceEquals(output, MailQuestion.KindOutput))
            {
                var sentence = user.StartsWith("学生：", StringComparison.Ordinal) ? user[3..] : user;
                lock (KindAsked) KindAsked.Add(sentence);
                return Task.FromResult(kinds.TryGetValue(sentence, out var kind) ? kind : "other");
            }

            var own = frames?.FirstOrDefault(f => user.Contains(f.Key, StringComparison.Ordinal)).Value;
            return Task.FromResult(own ?? """{"act": "ask", "kind": "event", "which": [], "all": false, "date_text": "", "time_text": "", "title_text": "", "place_text": ""}""");
        }
    }

    /// <summary>41-1 ②: a model on this computer whose R4 answer fails ("throw") or is no word it may answer ("maybe").</summary>
    private sealed class NoKindModel(string how) : IConstrainedModelProvider
    {
        public List<string> KindAsked { get; } = [];
        public string Id => "builtin:check-nokind";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) =>
            Task.FromResult("""{"action":"answer","text":"好的。"}""");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (!ReferenceEquals(output, MailQuestion.KindOutput))
                return Task.FromResult("""{"act": "ask", "kind": "event", "which": [], "all": false, "date_text": "", "time_text": "", "title_text": "", "place_text": ""}""");
            KindAsked.Add(user.StartsWith("学生：", StringComparison.Ordinal) ? user[3..] : user);
            return how == "throw" ? throw new InvalidOperationException("HTTP 500") : Task.FromResult("maybe");
        }
    }

    /// <summary>Design 41, acceptance 4: a cloud model that keeps everything it is sent.</summary>
    private sealed class KeepingCloud : ICloudModelProvider
    {
        public List<string> Sent { get; } = [];
        public string Endpoint => "stub://cloud";
        public string Id => "stub:cloud-keeping";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            lock (Sent) Sent.Add(system + "\n" + user);
            return Task.FromResult("""{"action":"answer","text":"好的。"}""");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>Design 41, step 5: six made-up mails in one good read: with a summary, without one, English, an ad, two weeks old, one that made a card.</summary>
    private static readonly string[] LedgerWords =
        ["Quiz 2 venue change", "DK B on Friday", "Quiz 2 moves", "期末考试安排已公布", "请登录门户查看", "Lab 5 report reminder", "Mega Sale",
         "Week 10 slides", "Group meeting on Thursday", "lim.wh@example.edu", "Tan Mei Ling"];

    private static DateTimeOffset At(int month, int day, int hour, int minute = 0) => new(new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Local));

    private static MailFacts Fact(string key, long read, string subject, string name, string address, DateTimeOffset sent, string preview, string label = "notice") =>
        new(key, read, null, "folder", "inbox", "inbox", subject, name, address, sent, preview, [], false, false, label, "other",
            null, null, null, null, null, "none", null, null, null, null);

    /// <summary>Design 41, step 5: the six mails, as one good read; the last one made a card that is still waiting. Returns the card.</summary>
    private static Proposal FillLedger(CogniCustosRuntime rt, DateTimeOffset readAt)
    {
        var card = ((ApprovalGate)rt.Gate).Propose("made-up card", "made-up", PlannerTools.TargetScheduleAdd,
            """{"title":"made-up card","date":"2026-12-17","start":"15:00","end":"16:00"}""");
        var read = rt.Mail.Begin("manual", readAt);
        rt.Mail.Add(Fact("m1", read, "ABC123 Quiz 2 venue change", "Dr Lim Wei Hong", "lim.wh@example.edu", At(12, 15, 9, 10),
            "Dear all, Quiz 2 will be held in DK B on Friday 18 December at 10am. The seating plan is on the e-learning page.")
            with
            {
                Summary = "Quiz 2 moves to DK B, Fri 18 Dec 10:00.", Topic = "exam", ImpSender = "lim.wh@example.edu",
                FoundDate = "2026-12-18", FoundClock = "10:00", FoundPlace = "DK B", LinkHosts = ["elearning.example.edu"],
            });
        rt.Mail.Add(Fact("m2", read, "期末考试安排已公布", "教务处", "registry@example.edu", At(12, 14, 16), "各位同学：期末考试时间表已经公布，请登录门户查看。"));
        rt.Mail.Add(Fact("m3", read, "Lab 5 report reminder", "Ms Tan Mei Ling", "tan.ml@example.edu", At(12, 13, 11),
            "Please submit your Lab 5 report by Sunday.") with { Summary = "Lab 5 report is due on Sunday.", Topic = "assignment", Attachments = ["lab5-template.docx"] });
        rt.Mail.Add(Fact("m4", read, "12.12 Mega Sale ends tonight", "Shop Deals", "deals@shop.example", At(12, 12, 20), "Up to 90% off.", "promo"));
        rt.Mail.Add(Fact("m5", read, "Week 10 slides", "Dr Lim Wei Hong", "lim.wh@example.edu", At(11, 26, 15), "The Week 10 slides are on the portal."));
        rt.Mail.Add(Fact("m6", read, "Group meeting on Thursday", "Ahmad Faiz", "ahmad.f@example.edu", At(12, 15, 20), "Let us meet on Thursday 3pm at the library.")
            with { ProposalId = card.Id });
        rt.Mail.End(new MailReadOutcome(read, readAt, "manual", 6, 0, 1, 0, 1, 0, 0, MailTrouble.None, []));
        return card;
    }

    private static async Task MailQuestionChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        var wednesday = new DateTime(2026, 12, 16, 10, 0, 0);
        string[] toRead = ["最近的邮件说了什么", "今天有新邮件吗", "Dr Lim 发来的信讲什么", "这周邮件里有没有要交的", "老师发给我的邮件写了什么",
            "what do my recent emails say", "any new email from Dr Lim?"];
        string[] notToRead = ["帮我写一封邮件给老师请假", "电子邮件用的是什么协议", "邮箱怎么设置", "把明天三点的会加进日历，再发邮件告诉组员", "What is email spoofing?",
            "明天提醒我查邮件", "Ahmad 今天来上课吗"];
        var kinds = new Dictionary<string, string>
        {
            ["老师发给我的邮件写了什么"] = "read", ["帮我写一封邮件给老师请假"] = "write", ["电子邮件用的是什么协议"] = "other",
            ["What is email spoofing?"] = "other", ["邮箱怎么设置"] = "other",
        };
        var frames = new Dictionary<string, string>
        {
            ["把明天三点的会加进日历"] = """{"act": "add", "kind": "event", "which": [], "all": false, "date_text": "明天", "time_text": "三点", "title_text": "会", "place_text": ""}""",
        };
        static bool IsMail(ChatReply r) => r.Route is { Kind: "mail" } && r.ByProgram;

        // design 41, acceptance 1 and 2, R3 and R4: which are recognised, and which the program decided alone
        await Check("[41] design 41, R1–R4: the questions about received mail are answered from the ledger; writing one, mail in general, the guide and an add are not", async () =>
        {
            var own = Own("mailask");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                var model = new MailModel(kinds, frames);
                rt.AddModel(model);
                FillLedger(rt, At(12, 16, 8));
                var read = new List<string>();
                var missed = new List<string>();
                var taken = new List<string>();
                var bases = new List<string>();
                foreach (var q in toRead)
                {
                    var r = await rt.ChatReplyAsync(q);
                    if (IsMail(r)) { read.Add(q); bases.Add(r.Route!.Basis); } else missed.Add(q);
                }

                foreach (var q in notToRead)
                    if (IsMail(await rt.ChatReplyAsync(q))) taken.Add(q);
                var asked = model.KindAsked.Where(a => a != "邮箱怎么设置").ToList();
                // 12-24: the letter to a teacher asking for leave (F9) is written by the program, so no model is asked what the sentence is about
                // 12-25: "What is email spoofing?" is read as a question about the course before mail is thought of, so nobody is asked about it either
                var wantAsked = new[] { "老师发给我的邮件写了什么", "电子邮件用的是什么协议" };
                Console.WriteLine($"      read {read.Count}/{toRead.Length} (bases {string.Join(",", bases)}); missed [{string.Join(" / ", missed)}]; taken [{string.Join(" / ", taken)}]");
                Console.WriteLine($"      the model was asked (R4): [{string.Join(" / ", model.KindAsked)}]");
                return missed.Count == 0 && taken.Count == 0 && asked.OrderBy(a => a).SequenceEqual(wantAsked.OrderBy(a => a))
                       && bases.Count(b => b == "model") == 1 && bases.Count(b => b == "mail-rule") == toRead.Length - 1;
            }
            finally { Drop(own); }
        });

        // design 41, R5–R7 and R10: the last 7 days, newest first, no ad, each as R6; nothing of the mail reaches a model or the record
        await Check("[41] design 41, R5–R7, R10: the last 7 days' mail is listed newest first with summary or opening, what was found and the card; no model and no record holds its words", async () =>
        {
            var own = Own("mailanswer");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                var model = new MailModel(kinds);
                var cloud = new KeepingCloud();
                rt.AddModel(model);
                rt.AddModel(cloud);
                FillLedger(rt, At(12, 16, 8));
                var zh = await rt.ChatReplyAsync("最近的邮件说了什么");
                rt.ResetConversation();
                var en = await rt.ChatReplyAsync("what do my recent emails say");
                var sentBefore = cloud.Sent.Count;
                await rt.ChatReplyAsync("今天好累");
                var store = (SandboxStore)rt.Sandbox;
                var records = store.Requests().Where(r => r.Model == "program:mail").ToList();
                var everything = string.Join("\n", cloud.Sent.Concat(model.Seen));
                var leaked = LedgerWords.Where(w => everything.Contains(w, StringComparison.Ordinal)).ToList();
                var recordLeak = LedgerWords.Where(w => records.Any(r => (r.Question + r.Answer + string.Join(" ", r.Retrieved)).Contains(w, StringComparison.Ordinal))).ToList();
                const string wantZh = """
                    最近 7 天读到 4 封邮件：
                    1. 12月15日 20:00 · Ahmad Faiz · Group meeting on Thursday
                       开头：Let us meet on Thursday 3pm at the library.
                       程序抽出的：还在待确认里
                    2. 12月15日 09:10 · Dr Lim Wei Hong · ABC123 Quiz 2 venue change
                       AI 摘要：Quiz 2 moves to DK B, Fri 18 Dec 10:00.
                       程序抽出的：12月18日 周五 10:00 · DK B
                    3. 12月14日 16:00 · 教务处 · 期末考试安排已公布
                       开头：各位同学：期末考试时间表已经公布，请登录门户查看。
                    4. 12月13日 11:00 · Ms Tan Mei Ling · Lab 5 report reminder
                       AI 摘要：Lab 5 report is due on Sunday.
                    像广告的 1 封也没有列。全部在「这次读到的邮件」里看。
                    以上是 12月16日 08:00 读到的，这台电脑没有现在去查邮箱。
                    """;
                Console.WriteLine("      zh:\n" + string.Join("\n", zh.Answer.Split('\n').Select(l => "        " + l)));
                Console.WriteLine("      en:\n" + string.Join("\n", en.Answer.Split('\n').Select(l => "        " + l)));
                Console.WriteLine($"      line {zh.Route?.Did} {zh.Route?.Count}; cloud calls during the mail turns {sentBefore}; records [{string.Join(" | ", records.Select(r => r.Answer))}] [{string.Join(",", records.FirstOrDefault()?.Retrieved ?? [])}]; leaked to a model [{string.Join(" / ", leaked)}], to the record [{string.Join(" / ", recordLeak)}]");
                return zh.Answer == wantZh.Replace("\r\n", "\n") && zh.Route is { Did: "mail", Count: 4 }
                       && en.Answer.StartsWith("4 emails were read in the last 7 days:\n1. 15 Dec, 20:00 · Ahmad Faiz · Group meeting on Thursday\n   Opening: ")
                       && en.Answer.Contains("   Extracted by the app: Fri 18 Dec, 10:00 · DK B") && en.Answer.Contains("still under To confirm")
                       && en.Answer.Contains("1 that looks like an ad is left out. See them all under") && en.Answer.EndsWith("the mailbox was not checked just now.")
                       && sentBefore == 0 && records.Count == 2 && records.All(r => r.Answer is "（邮件：列了 4 封）" or "(mail: 4 listed)")
                       && records.All(r => r.Retrieved.SequenceEqual(["mail.ledger"])) && leaked.Count == 0 && recordLeak.Count == 0;
            }
            finally { Drop(own); }
        });

        // design 41, R5: a sender, a kind, the days the sentence names, and the newest three when the last 7 days have none
        await Check("[41] design 41, R5, R7: a named sender, a kind that is not there, today with none, and older mail when the last 7 days have none", async () =>
        {
            var own = Own("mailpick");
            var older = Own("mailolder");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                rt.AddModel(new MailModel(kinds));
                FillLedger(rt, At(12, 16, 8));
                var lim = (await rt.ChatReplyAsync("Dr Lim 发来的信讲什么")).Answer;
                rt.ResetConversation();
                var due = (await rt.ChatReplyAsync("这周邮件里有没有要交的")).Answer;
                rt.ResetConversation();
                var today = (await rt.ChatReplyAsync("今天有新邮件吗")).Answer;
                var old = CogniCustosRuntime.Create(older);
                old.FrameClock = () => wednesday;
                old.AddModel(new MailModel(kinds));
                var read = old.Mail.Begin("manual", At(12, 16, 8));
                old.Mail.Add(Fact("o1", read, "Week 10 slides", "Dr Lim Wei Hong", "lim.wh@example.edu", At(11, 26, 15), "The Week 10 slides are on the portal."));
                old.Mail.End(new MailReadOutcome(read, At(12, 16, 8), "manual", 1, 0, 0, 0, 0, 0, 0, MailTrouble.None, []));
                var fallback = (await old.ChatReplyAsync("最近的邮件说了什么")).Answer;
                foreach (var (name, text) in new[] { ("lim", lim), ("due", due), ("today", today), ("older", fallback) })
                    Console.WriteLine($"      {name}: {text.Replace("\n", " ¶ ")}");
                return lim.StartsWith("最近 7 天读到 Dr Lim Wei Hong 的 1 封邮件：\n1. 12月15日 09:10 · Dr Lim Wei Hong · ABC123 Quiz 2 venue change") && !lim.Contains("Week 10")
                       && !lim.Contains("广告")
                       && due.StartsWith("没有认出讲作业的邮件，这是全部。\n这周读到 3 封邮件：\n1. 12月15日 20:00") && !due.Contains("Lab 5") && due.Contains("3. 12月14日 16:00 · 教务处")
                       && today == "今天没有读到邮件。\n以上是 12月16日 08:00 读到的，这台电脑没有现在去查邮箱。"
                       && fallback.StartsWith("最近 7 天没有读到邮件，这是更早的：\n1. 11月26日 15:00 · Dr Lim Wei Hong · Week 10 slides");
            }
            finally
            {
                Drop(own);
                Drop(older);
            }
        });

        // design 41, R5, R7: the same subject from the same sender once, at most five, and T47 counts the rest
        await Check("[41] design 41, R5, R7: the same subject from one sender is listed once, five at most, and the rest are counted", async () =>
        {
            var own = Own("mailmany");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                rt.AddModel(new MailModel(kinds));
                var read = rt.Mail.Begin("manual", At(12, 16, 8));
                for (var i = 1; i <= 6; i++)
                    rt.Mail.Add(Fact($"n{i}", read, $"Notice {i}", "Unit Office", "unit@example.edu", At(12, 10 + i, 9), $"Made-up notice number {i}."));
                rt.Mail.Add(Fact("n7", read, "Notice 6", "Unit Office", "unit@example.edu", At(12, 15, 8), "An older copy of notice 6."));
                rt.Mail.End(new MailReadOutcome(read, At(12, 16, 8), "manual", 7, 0, 0, 0, 0, 0, 0, MailTrouble.None, []));
                var answer = await rt.ChatReplyAsync("最近有什么邮件");
                Console.WriteLine($"      {answer.Answer.Replace("\n", " ¶ ")}");
                return answer.Answer.StartsWith("最近 7 天读到 6 封邮件：\n1. 12月16日 09:00 · Unit Office · Notice 6") && !answer.Answer.Contains("older copy")
                       && answer.Answer.Contains("5. 12月12日 09:00") && !answer.Answer.Contains("6. ") && answer.Answer.Contains("还有 1 封没有列出。全部在「这次读到的邮件」里看。")
                       && answer.Route is { Did: "mail", Count: 5 };
            }
            finally { Drop(own); }
        });

        // design 41, acceptance 3, R8, R9: the next sentence about the mails just listed, before the intent frame
        await Check("[41] design 41, R8, R9: 第二封 in full, by subject and by sender; adding one says where its card is; small talk goes on; six turns and a new conversation forget the list", async () =>
        {
            var own = Own("mailnext");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                var model = new MailModel(kinds);
                rt.AddModel(model);
                FillLedger(rt, At(12, 16, 8));
                await rt.ChatReplyAsync("最近的邮件说了什么");
                var second = (await rt.ChatReplyAsync("第二封详细说说")).Answer;
                var lab = (await rt.ChatReplyAsync("Lab 5 那封呢")).Answer;
                var office = (await rt.ChatReplyAsync("教务处那封说了什么")).Answer;
                var seen = model.Seen.Count;
                var addWaiting = await rt.ChatReplyAsync("把第一封加进日历");
                var addNone = await rt.ChatReplyAsync("把第二封加进日历");
                var modelAsked = model.Seen.Count - seen;
                var tired = await rt.ChatReplyAsync("今天好累");
                var ahmad = await rt.ChatReplyAsync("Ahmad 今天来上课吗");
                for (var i = 0; i < 6; i++) await rt.ChatReplyAsync($"随便聊聊第 {i} 句");
                var expired = await rt.ChatReplyAsync("第二封详细说说");
                await rt.ChatReplyAsync("最近的邮件说了什么");
                var weekWord = await rt.ChatReplyAsync("第二个星期的作业多吗");
                var lastWeek = (await rt.ChatReplyAsync("上周 Dr Lim 发来的信讲什么")).Answer;
                await rt.ChatReplyAsync("最近的邮件说了什么");
                rt.ResetConversation();
                var reset = await rt.ChatReplyAsync("第二封详细说说");
                foreach (var (name, text) in new[] { ("second", second), ("lab", lab), ("office", office), ("add waiting", addWaiting.Answer), ("add none", addNone.Answer) })
                    Console.WriteLine($"      {name}: {text.Replace("\n", " ¶ ")}");
                Console.WriteLine($"      model calls for the two adds {modelAsked}; small talk mail {tired.Route?.Kind}; Ahmad {ahmad.Route?.Kind}; after six turns {expired.Route?.Kind}; after a new conversation {reset.Route?.Kind}");
                Console.WriteLine($"      第二个星期 {weekWord.Route?.Kind}; last week: {lastWeek.Replace("\n", " ¶ ")}");
                return second.StartsWith("2. 12月15日 09:10 · Dr Lim Wei Hong · ABC123 Quiz 2 venue change\n   AI 摘要：") && second.Contains("   链接（只写主机名）：elearning.example.edu")
                       && second.Contains("   开头全文：Dear all, Quiz 2 will be held in DK B") && second.EndsWith("这台电脑没有现在去查邮箱。")
                       && lab.StartsWith("4. 12月13日 11:00 · Ms Tan Mei Ling · Lab 5 report reminder") && lab.Contains("   附件：lab5-template.docx")
                       && office.StartsWith("3. 12月14日 16:00 · 教务处 · 期末考试安排已公布")
                       && addWaiting.Answer == "这一条已经在待确认里。" && addNone.Answer.StartsWith("这封邮件里没有读出可以直接放进日历的时间。") && modelAsked == 0
                       && addWaiting.Route is { Kind: "mail" } && rt.Gate.Pending().Count == 1
                       && tired.Route?.Kind != "mail" && ahmad.Route?.Kind != "mail" && expired.Route?.Kind != "mail" && reset.Route?.Kind != "mail"
                       && weekWord.Route?.Kind != "mail" && lastWeek == "上周没有读到 Dr Lim Wei Hong 的邮件。\n以上是 12月16日 08:00 读到的，这台电脑没有现在去查邮箱。";
            }
            finally { Drop(own); }
        });

        // Fable 12-17 (closing table 52, 1.1 item 6; pending list line 744): right after the list, "how do I change my email password" was taken
        // as a question about the mail "ABC123 Quiz 2 venue change" (R8, by the word "change"). A sentence that asks how, why or about the
        // mailbox's password, login or settings points at no listed mail; 怎么说, 怎么写 and 怎么讲 ask what a mail says and still do.
        // Fable 12-19 (pending list line 1251) let a how or why question through when it names one mail: see the next two checks
        await Check("[41] design 41, R8 (pending list line 744): right after the list, a how, why or password question points at no mail; 怎么说, 怎么写 and 怎么讲 still do", async () =>
        {
            var own = Own("mailhow");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                rt.AddModel(new MailModel(kinds));
                FillLedger(rt, At(12, 16, 8));
                await rt.ChatReplyAsync("最近的邮件说了什么");
                var password = await rt.ChatReplyAsync("how do I change my email password");
                var said = await rt.ChatReplyAsync("Dr Lim 那封信怎么说的");
                var portal = await rt.ChatReplyAsync("教务处那封邮件说的门户密码怎么改");
                var told = await rt.ChatReplyAsync("教务处那封怎么讲");
                var written = await rt.ChatReplyAsync("Lab 5 那封里怎么写的");
                foreach (var (name, r) in new[] { ("password", password), ("said", said), ("portal", portal), ("told", told), ("written", written) })
                    Console.WriteLine($"      {name}: {r.Route?.Kind}/{r.Route?.Basis} {r.Answer.Split('\n')[0]}");
                return password.Route?.Kind != "mail" && portal.Route?.Kind != "mail"
                       && IsMail(said) && said.Answer.StartsWith("2. 12月15日 09:10 · Dr Lim Wei Hong · ABC123 Quiz 2 venue change", StringComparison.Ordinal)
                       && IsMail(told) && told.Answer.StartsWith("3. 12月14日 16:00 · 教务处 · 期末考试安排已公布", StringComparison.Ordinal)
                       && IsMail(written) && written.Answer.StartsWith("4. 12月13日 11:00 · Ms Tan Mei Ling · Lab 5 report reminder", StringComparison.Ordinal);
            }
            finally { Drop(own); }
        });

        // Fable 12-19 (pending list line 1251): right after the list, a how or why question that names one mail ("那封", "信里", "in that email")
        // is about that mail and opens it; one that names none does not; the password, login and settings words never do, and a question how to
        // reply to one ("这封信怎么回") asks for a reply, not for the mail
        await Check("[41] design 41, R8 (pending list line 1251): right after the list, a how or why question that names one mail opens it; password words and how to reply do not", async () =>
        {
            var own = Own("mailnamed");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                rt.AddModel(new MailModel(kinds));
                FillLedger(rt, At(12, 16, 8));
                await rt.ChatReplyAsync("最近的邮件说了什么");
                var why = await rt.ChatReplyAsync("why did the venue change in that email");
                var hand = await rt.ChatReplyAsync("Lab 5 那封里说怎么交");
                var others = new List<(string Name, ChatReply Reply)>();
                foreach (var sentence in new[] { "为什么收不到邮件", "怎么改邮箱密码", "邮件怎么设置", "那封邮件的密码是多少", "Dr Lim 那封信怎么回" })
                    others.Add((sentence, await rt.ChatReplyAsync(sentence)));
                foreach (var (name, r) in new[] { ("why", why), ("hand", hand) }.Concat(others))
                    Console.WriteLine($"      {name}: {r.Route?.Kind}/{r.Route?.Basis} {r.Answer.Split('\n')[0]}");
                return IsMail(why) && why.Answer.StartsWith("2. 15 Dec, 09:10 · Dr Lim Wei Hong · ABC123 Quiz 2 venue change", StringComparison.Ordinal)
                       && IsMail(hand) && hand.Answer.StartsWith("4. 12月13日 11:00 · Ms Tan Mei Ling · Lab 5 report reminder", StringComparison.Ordinal)
                       && others.All(o => o.Reply.Route?.Kind != "mail");
            }
            finally { Drop(own); }
        });

        // the same rule on MailQuestion.Pointed alone, with every sentence of line 1251 and a mail whose subject is Chinese
        await Check("[41] design 41, R8 (pending list line 1251): which listed mail a how, why, password or reply sentence points at", () =>
        {
            var sent = At(12, 15, 9);
            MailFacts[] listed =
            [
                Fact("p1", 0, "ABC123 Quiz 2 venue change", "Dr Lim Wei Hong", "lim.wh@example.edu", sent, "Quiz 2 moves to DK B."),
                Fact("p2", 0, "Lab 5 report reminder", "Ms Tan Mei Ling", "tan.ml@example.edu", sent, "Please submit your Lab 5 report by Sunday."),
                Fact("p3", 0, "ABC123 测验地点更改", "教务处", "registry@example.edu", sent, "测验改在 DK B。"),
                Fact("p4", 0, "门户密码重置通知", "IT Help Desk", "it.help@example.edu", sent, "门户密码将在周五重置。"),
            ];
            var cases = new (string Sentence, int[] Expected)[]
            {
                ("Lab 5 那封里说怎么交", [2]), ("why did the venue change in that email", [1]), ("那封信里为什么要改地点", [3]),
                ("Dr Lim 那封信是怎么回事", [1]), ("Dr Lim 那封信怎么说的", [1]),
                ("how do I change my email password", []), ("怎么改邮箱密码", []), ("为什么收不到邮件", []), ("邮件怎么设置", []),
                ("那封邮件的密码是多少", []), ("why did the venue change", []), ("Dr Lim 那封信怎么回", []), ("how should I reply to that email from Dr Lim", []),
            };
            var ok = true;
            foreach (var (sentence, expected) in cases)
            {
                var got = MailQuestion.Pointed(sentence, listed);
                var same = got.SequenceEqual(expected);
                ok &= same;
                Console.WriteLine($"      {(same ? "ok" : "WRONG")} {sentence}: [{string.Join(",", got)}] (wanted [{string.Join(",", expected)}])");
            }

            return Task.FromResult(ok);
        });

        // design 41, R8 (read 12-17): an open question of the intent frame comes first for a bare "第二个"
        await Check("[41] design 41, R8 (read 12-17): while the intent frame waits for an answer, 第二个 goes to the frame and 第二封 still to the mail", async () =>
        {
            var own = Own("mailframe");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                var meeting = new Dictionary<string, string>
                {
                    ["小组会加进日历"] = """{"act": "add", "kind": "event", "which": [], "all": false, "date_text": "", "time_text": "", "title_text": "小组会", "place_text": ""}""",
                };
                rt.AddModel(new MailModel(kinds, meeting));
                FillLedger(rt, At(12, 16, 8));
                await rt.ChatReplyAsync("最近的邮件说了什么");
                var asked = await rt.ChatReplyAsync("帮我把小组会加进日历");
                var waiting = rt.CurrentFrame?.Waiting;
                var bare = await rt.ChatReplyAsync("第二个");
                var named = await rt.ChatReplyAsync("第二封详细说说");
                Console.WriteLine($"      asked: '{asked.Answer}' (waiting {waiting}); 第二个 → {bare.Route?.Kind} '{bare.Answer.Replace("\n", " ¶ ")}'; 第二封 → {named.Route?.Kind}");
                return asked.Route?.Kind != "mail" && waiting is not (null or "none") && bare.Route?.Kind != "mail"
                       && named.Route is { Kind: "mail" } && named.Answer.StartsWith("2. 12月15日 09:10 · Dr Lim Wei Hong");
            }
            finally { Drop(own); }
        });

        // design 41, R1 and R8 (read 12-17): with a frame open, the frame's "ask" and the guide's word score; a question left open from before
        await Check("[41] design 41, R1, R8 (read 12-17): a frame's ask that scores in the guide still lists the mail, a how question keeps the guide with no model call, and a question left open before the listing does not take 第二个", async () =>
        {
            var own = Own("mailguide");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                var meeting = new Dictionary<string, string>
                {
                    ["小组会加进日历"] = """{"act": "add", "kind": "event", "which": [], "all": false, "date_text": "", "time_text": "", "title_text": "小组会", "place_text": ""}""",
                };
                var model = new MailModel(kinds, meeting);
                rt.AddModel(model);
                FillLedger(rt, At(12, 16, 8));
                var hit = rt.Manual.SearchGuide("最近的邮件说了什么");
                await rt.ChatReplyAsync("帮我把小组会加进日历");   // its question stays open (a new conversation ends it since design 56, R8)
                var open = rt.CurrentFrame?.Waiting;
                var listed = await rt.ChatReplyAsync("最近的邮件说了什么");
                var second = await rt.ChatReplyAsync("第二个");
                var asked = model.KindAsked.Count;
                var howTo = await rt.ChatReplyAsync("邮箱怎么设置");
                Console.WriteLine($"      guide score {(hit.Count > 0 ? hit[0].Score : 0)} (threshold {RequestClassifier.GuideThreshold}); open frame '{open}'; listed {listed.Route?.Kind}/{listed.Route?.Basis}; 第二个 {second.Route?.Kind} '{second.Answer.Split('\n')[0]}'; how {howTo.Route?.Kind}/{howTo.Route?.Basis}; R4 asked {model.KindAsked.Count - asked}");
                return hit.Count > 0 && hit[0].Score >= RequestClassifier.GuideThreshold && open is not (null or "none")
                       && listed.Route is { Kind: "mail", Basis: "mail-rule" } && listed.Answer.StartsWith("最近 7 天读到 4 封邮件：")
                       && second.Route is { Kind: "mail" } && second.Answer.StartsWith("2. 12月15日 09:10 · Dr Lim Wei Hong")
                       && howTo.Route?.Kind != "mail" && model.KindAsked.Count == asked;
            }
            finally { Drop(own); }
        });

        // design 41, acceptance 6: no read yet, the only read failed, a good read and then a failed one
        await Check("[41] design 41, R7: never read says T49; a failed last read says T50 with its reason; an empty ledger and a good read before a failed one are named in T48", async () =>
        {
            var own = Own("mailstates");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                rt.AddModel(new MailModel(kinds));
                var never = (await rt.ChatReplyAsync("最近的邮件说了什么")).Answer;
                var bad = rt.Mail.Begin("manual", At(12, 16, 7));
                rt.Mail.End(new MailReadOutcome(bad, At(12, 16, 7), "manual", 0, 0, 0, 0, 0, 0, 0, MailTrouble.FolderMissing, []));
                var failedOnly = (await rt.ChatReplyAsync("最近的邮件说了什么")).Answer;
                var none = rt.Mail.Begin("manual", At(12, 16, 7, 30));
                rt.Mail.End(new MailReadOutcome(none, At(12, 16, 7, 30), "manual", 0, 0, 0, 0, 0, 0, 0, MailTrouble.None, []));
                var empty = (await rt.ChatReplyAsync("最近的邮件说了什么")).Answer;
                FillLedger(rt, At(12, 16, 8));
                var bad2 = rt.Mail.Begin("daily", At(12, 16, 9));
                rt.Mail.End(new MailReadOutcome(bad2, At(12, 16, 9), "daily", 0, 0, 0, 0, 0, 0, 0, MailTrouble.ThunderbirdMissing, []));
                var failedAfterGood = (await rt.ChatReplyAsync("最近的邮件说了什么")).Answer;
                Console.WriteLine($"      never: '{never}'; failed only: '{failedOnly}'; empty: '{empty.Replace('\n', ' ')}'; failed after a good read: '{failedAfterGood.Replace('\n', ' ')}'");
                return never == "还没有读过邮件。先到设置里打开邮件读取。"
                       && empty == "最近 7 天没有读到邮件。\n以上是 12月16日 07:30 读到的，这台电脑没有现在去查邮箱。"
                       && failedOnly == "上次读邮件（12月16日 07:00）没有成功：找不到邮件所在的文件夹。"
                       && failedAfterGood.StartsWith("上次读邮件（12月16日 09:00）没有成功：没有找到 Thunderbird。\n最近 7 天读到 4 封邮件：")
                       && failedAfterGood.EndsWith("以上是 12月16日 08:00 读到的，这台电脑没有现在去查邮箱。");
            }
            finally { Drop(own); }
        });

        // design 41, R1: without the intent frame (no model on this computer) the program alone decides; a change request is not a mail question
        await Check("[41] design 41, R1, R3; 41-1 ②: without a model, six of the seven are read by the rules and R4's one is listed as the model cannot answer; no sentence of item 2 and no change request is", async () =>
        {
            var own = Own("mailnoframe");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => wednesday;
                FillLedger(rt, At(12, 16, 8));
                var read = new List<string>();
                foreach (var q in toRead.Concat(notToRead).Concat(["把邮件里说的考试挪到周五"]))
                    if (IsMail(await rt.ChatReplyAsync(q))) read.Add(q);
                Console.WriteLine($"      read without a model: [{string.Join(" / ", read)}]");
                // Fable 12-17 on 41-1 ②: R4's one ("老师发给我的邮件写了什么") was left to the chat; with no model to ask it is listed now
                return read.SequenceEqual(toRead);
            }
            finally { Drop(own); }
        });

        await Check("[41-1 ②] the model on this computer fails or gives no word: about the student's own mail lists the ledger (mail-rule); email in general, writing one, how or a password, no mail word, or the model's own other do not", async () =>
        {
            var folders = new List<string>();
            try
            {
                // the coordinator's cases of 12-17 03:40, both languages; the last is a sender named with no word for mail
                string[] listed = ["Dr Lim 有没有发邮件给我", "老师发给我的邮件写了什么", "Did Dr Lim email me?", "what's in my latest email"];
                string[] chat = ["电子邮件用的是什么协议", "What is email spoofing?", "帮我写一封邮件给老师请假", "how do I change my email password", "Did Dr Lim send me anything?"];
                var lines = new List<string>();
                var ok = true;
                foreach (var how in new[] { "throw", "maybe" })
                {
                    var own = Own("mail41b" + how);
                    folders.Add(own);
                    var model = new NoKindModel(how);
                    var rt = CogniCustosRuntime.Create(own);
                    rt.AddModel(model);
                    rt.FrameClock = () => wednesday;
                    FillLedger(rt, At(12, 16, 8));
                    // each sentence in a new conversation: after a listing, R8 reads the next sentence against the listed subjects
                    var wrong = new List<string>();
                    foreach (var q in listed)
                    {
                        rt.ResetConversation();
                        if (await rt.ChatReplyAsync(q) is var r && (!IsMail(r) || r.Route?.Basis != "mail-rule")) wrong.Add(q + "=" + r.Route?.Kind + "/" + r.Route?.Basis);
                    }

                    foreach (var q in chat)
                    {
                        rt.ResetConversation();
                        if (IsMail(await rt.ChatReplyAsync(q))) wrong.Add(q + "=mail");
                    }
                    // ② is what lists the two Chinese ones: R3 leaves them to R4, which cannot answer here
                    var throughTwo = listed.Take(2).All(model.KindAsked.Contains);
                    ok &= wrong.Count == 0 && throughTwo;
                    lines.Add($"{how}: wrong [{string.Join(" / ", wrong)}], R4 asked [{string.Join(" / ", model.KindAsked)}]");
                }

                // the model answered other: its answer stands, nothing is listed
                var answered = Own("mail41bother");
                folders.Add(answered);
                var other = new MailModel(new Dictionary<string, string> { ["Dr Lim 有没有发邮件给我"] = "other" });
                var rtOther = CogniCustosRuntime.Create(answered);
                rtOther.AddModel(other);
                rtOther.FrameClock = () => wednesday;
                FillLedger(rtOther, At(12, 16, 8));
                var stands = await rtOther.ChatReplyAsync("Dr Lim 有没有发邮件给我");
                ok &= !IsMail(stands) && other.KindAsked.Contains("Dr Lim 有没有发邮件给我");
                Console.WriteLine($"      {string.Join(" | ", lines)} | answered other: {IsMail(stands)}");
                return ok;
            }
            finally { folders.ForEach(Drop); }
        });

        await Check("[41-1 ③] sorted to the guide by the rules: 能不能告诉我最近的邮件说了什么 lists the mail; 告诉我邮件怎么设置 keeps the guide", async () =>
        {
            var own = Own("mail41c");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.ClassifyByModel = false;
                rt.FrameClock = () => wednesday;
                FillLedger(rt, At(12, 16, 8));
                var show = await rt.ChatReplyAsync("能不能告诉我最近的邮件说了什么");
                var how = await rt.ChatReplyAsync("告诉我邮件怎么设置");
                Console.WriteLine($"      show: {show.Route?.Kind}/{show.Route?.Basis} | how: {how.Route?.Kind}/{how.Route?.Basis}");
                return IsMail(show) && show.Route!.Basis == "mail-rule" && !IsMail(how) && how.Route?.Kind != "mail";
            }
            finally { Drop(own); }
        });

        // design 41, R7: the mail report's name is the interface's own; the copy used without a window equals the language files
        await Check("[41] design 41, R7: the mail report's name used without a window equals Mail.Report.Title in both language files", () =>
        {
            string? Lang(string code)
            {
                for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                {
                    var file = Path.Combine(dir.FullName, "src", "CogniCustos.Ui", "Resources", $"Lang.{code}.axaml");
                    if (!File.Exists(file)) continue;
                    var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(file), @"x:Key=""Mail\.Report\.Title"">([^<]*)<");
                    return m.Success ? m.Groups[1].Value : null;
                }

                return null;
            }

            var saved = InterfaceNames.Lookup;
            var was = PromptLanguage.Code;
            InterfaceNames.Lookup = null;
            try
            {
                PromptLanguage.Set("zh");
                var zh = InterfaceNames.MailReport;
                PromptLanguage.Set("en");
                var en = InterfaceNames.MailReport;
                Console.WriteLine($"      zh '{zh}' / '{Lang("zh")}'; en '{en}' / '{Lang("en")}'");
                return Task.FromResult(zh == Lang("zh") && en == Lang("en"));
            }
            finally
            {
                PromptLanguage.Set(was);
                InterfaceNames.Lookup = saved;
            }
        });

        // design 41, R2–R4 read 12-17: an office's or a person's name alone is not about mail; the mailbox's own troubles go to R4
        await Check("[41] design 41, R2–R4 (read 12-17): a sender named without mail needs a word for sent or a letter; how, why and the mailbox's password go to R4", () =>
        {
            string[] senders = ["Dr Lim Wei Hong", "lim.wh@example.edu", "USM Registry", "registry@example.edu", "图书馆", "library@example.edu", "Ahmad Faiz"];
            var today = new DateTime(2026, 12, 16);
            string[] none = ["USM 的期末考试什么时候", "图书馆几点关门", "USM 今天几点关门", "USM 有没有游泳池", "Ahmad 今天来上课吗", "我的信用卡丢了",
                "Dr Lim 的课在哪上", "Dr Lim 说了什么"];
            string[] ask = ["我的邮箱密码忘了怎么办", "my email password is wrong", "有没有办法把邮件导出", "email 和 message 有什么区别", "how do I see my new emails",
                "电子邮件用的是什么协议", "Did Dr Lim send me anything?", "帮我回 Dr Lim 那封信", "Can Dr Lim send me the slides?"];
            string[] read = ["Dr Lim 发来的信讲什么", "Dr Lim 那封信讲了啥", "USM 发来的通知说什么", "Has Dr Lim sent me anything?", "最近的邮件说了什么",
                "any new email from Dr Lim?"];
            List<string> Wrong(string[] list, MailJudgement want) => list.Where(q => MailQuestion.Judge(q, senders, [], today) != want)
                .Select(q => $"{q}={MailQuestion.Judge(q, senders, [], today)}").ToList();
            var wrong = Wrong(none, MailJudgement.None).Concat(Wrong(ask, MailJudgement.Ask)).Concat(Wrong(read, MailJudgement.Read)).ToList();
            Console.WriteLine($"      wrong [{string.Join(" / ", wrong)}]");
            return Task.FromResult(wrong.Count == 0);
        });

        // design 41, R2 and R5: a sender's name counts by a whole word that names someone; titles and an office's common words do not
        await Check("[41] design 41, R2, R5: Lim and 教务处 name a sender; help, Dr, a lower-case lim and lim in a formula do not", () =>
        {
            string[] senders = ["Dr Lim Wei Hong", "lim.wh@example.edu", "教务处", "IT Help Desk", "helpdesk@example.edu"];
            var lim = MailQuestion.NamedSenders("Dr Lim 那封信讲了啥", senders);
            var office = MailQuestion.NamedSenders("教务处发的通知说什么", senders);
            var help = MailQuestion.NamedSenders("Help me with deadlock", senders);
            var title = MailQuestion.NamedSenders("Dr said nothing", senders);
            var lower = MailQuestion.NamedSenders("what did lim say", senders);
            var formula = MailQuestion.NamedSenders("how do I work out lim x->0 of sin x / x", senders);
            var address = MailQuestion.NamedSenders("lim.wh@example.edu 发的那封", senders);
            Console.WriteLine($"      Lim [{string.Join(",", lim)}]; 教务处 [{string.Join(",", office)}]; help [{string.Join(",", help)}]; Dr [{string.Join(",", title)}]; lim [{string.Join(",", lower)}]; formula [{string.Join(",", formula)}]; address [{string.Join(",", address)}]");
            return Task.FromResult(lim.SequenceEqual(["Dr Lim Wei Hong"]) && office.SequenceEqual(["教务处"]) && help.Count == 0 && title.Count == 0
                                   && lower.Count == 0 && formula.Count == 0 && address.SequenceEqual(["lim.wh@example.edu"]));
        });
    }
}
