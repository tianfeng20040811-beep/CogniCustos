using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 57: work done in the answer, told apart from what goes into the calendar or the tasks.</summary>
internal static partial class Program
{
    private static async Task WorkNowChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder) { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }
        static string Frame(string act, string title = "", string date = "", string time = "") =>
            $$"""{"act": "{{act}}", "kind": "event", "which": [], "all": false, "date_text": "{{date}}", "time_text": "{{time}}", "title_text": "{{title}}", "place_text": ""}""";

        await Check("work now (design 57, R3): the request and the text a sentence brings along are told apart; a clock time is not a label", () =>
        {
            var cases = new (string Sentence, string? Request, string? Text)[]
            {
                ("把这段话翻译成英文：今天的课很有意思", "把这段话翻译成英文", "今天的课很有意思"),
                ("翻译成英文\n老师，我明天要去医院", "翻译成英文", "老师，我明天要去医院"),
                ("「作业要按时交」用英文怎么说", "用英文怎么说", "作业要按时交"),
                ("how do I say \"good luck\" in Chinese", "how do I say  in Chinese", "good luck"),
                ("make this shorter: see you at 15:30 in the hall", "make this shorter", "see you at 15:30 in the hall"),
                ("改得客气一点\n老师：我周五来不了", "改得客气一点", "老师：我周五来不了"),   // the line break comes before the colon
                ("明天 15:30 开会", null, null), ("帮我写个请假条", null, null), ("注：", null, null),
            };
            var wrong = cases.Where(c => WorkNow.Parts(c.Sentence) is var p && (p?.Request != c.Request || p?.Text != c.Text)).Select(c => c.Sentence).ToList();
            var language = WorkNow.AskedInChinese("翻译成英文：see you") && !WorkNow.AskedInChinese("into Chinese please: 明天见，同学们");
            var shown = WorkNow.Finished("\"Today's class was interesting.\"") == "Today's class was interesting." && WorkNow.Finished("“甲”和“乙”") == "“甲”和“乙”"
                        && WorkNow.Finished("结果：See you.") == "See you." && WorkNow.Finished("Sure, here they are:\n\n要求：译成英文\n文字：我们明天见") == ""
                        && WorkNow.Finished("Sure, here it is:\n\nResult: Okay, a joke.") == "Okay, a joke."
                        && WorkNow.Finished("Method: stir it.\nResult: it got warm.", "方法：搅拌。\n结果：变热了。") == "Method: stir it.\nResult: it got warm.";
            // the language the text stays in is said with the request; a text that came back as it was, or not in the language asked for, is known
            var kept = WorkNow.TextUser(("再短一点", "大家好，周五下午开会。"), true).Contains("要求：再短一点（用中文写）\n")
                       && WorkNow.TextUser(("make it warmer", "Thank you for the help with the lab."), false).Contains("Request: make it warmer (write it in English)\n")
                       && WorkNow.TextUser(("翻译成英文", "大家好，周五下午开会。"), true).Contains("要求：翻译成英文\n")
                       && WorkNow.TextUser(("shorter", "Terima kasih, saya akan datang pada hari Isnin dengan kawan."), false).Contains("Request: shorter\n");
            var left = WorkNow.Unchanged(("delete the last sentence", "See you. Bye now."), "See you.  Bye now") && !WorkNow.Unchanged(("加上标点", "今天天气好"), "今天，天气好。")
                       && !WorkNow.Unchanged(("再短一点", "大家好，周五下午开会。"), "周五下午开会。");
            shown = shown && kept && left;
            Console.WriteLine($"      {cases.Length} sentences, wrong: {string.Join(" | ", wrong)}; language {language}; marks {shown}");
            return Task.FromResult(wrong.Count == 0 && language && shown);
        });

        await Check("work now (design 57, R4, R12): words in place of others, with the date beside a weekday, and a sentence or an item left out are done by the program; the language a translation goes into, and what stayed behind", () =>
        {
            var today = new DateTime(2026, 12, 17);
            const string quiz = "1. 哪个是先进先出？\nA. 栈\nB. 队列\n\n2. 删除栈顶元素怎么做？\nA. 从头部删除\nB. 从尾部删除";
            const string note = "Dear Alex,\n\nThank you for your help. I am grateful for the time you put in.\n\nBest regards,\n[Your Name]";
            var wrong = new List<string>();
            foreach (var (request, text, expected) in new (string, string, string?)[]
            {
                ("把周六改成周日", "大家好，原定于周五的讨论改到周六下午三点。", "大家好，原定于周五的讨论改到周日下午三点。"),
                ("把周六改成周日", "讨论改到2026-12-19（周六）下午3点，周五不用来。", "讨论改到2026-12-20（周日）下午3点，周五不用来。"),
                ("把周三改成周四", "阿明，周三（2026年12月23日）一起吃饭吧？", "阿明，周四（2026年12月24日）一起吃饭吧？"),
                ("把「周日」改成「周一」", "12月20日（周日）交", "12月21日（周一）交"), ("把周五改成周一", "2026-12-18（周五）开会", "2026-12-21（周一）开会"),
                ("say fifteen instead of ten", "I'll be ten minutes late, on the tenth floor.", "I'll be fifteen minutes late, on the tenth floor."),
                ("把三点改成四点", "下午三点在图书馆", "下午四点在图书馆"), ("把3点改成4点", "周五13点和3点", "周五13点和4点"),
                ("change Saturday to Sunday", "We meet on Saturday, 19 December.", null), ("把老师换成更客气的称呼", "老师好", null), ("把时间改成周五下午", "时间：周三下午", null),
                ("change it to Monday", "It is on Friday.", null), ("把第二题换成简答题", quiz, null), ("把语气改得客气点", "语气", null),
                ("把最后一句删掉", "老师您好，我想请一天假去办签证。谢谢您的理解！", "老师您好，我想请一天假去办签证。"), ("最后一句不要了", "只有一句话。", null),
                ("delete the last sentence", note, "Dear Alex,\n\nThank you for your help.\n\nBest regards,\n[Your Name]"),
                ("去掉第二句", "1. 秋风轻拂。\n2. 果实累累。\n3. 天高云淡。", "1. 秋风轻拂。\n2. 天高云淡。"), ("去掉第二句", "秋风轻拂，满地金黄\n秋夜静谧\n秋收时节", "秋风轻拂，满地金黄\n秋收时节"),
                ("drop the second one", "1. \"A to B\"\n2. \"C\"\n3. \"D\"", "1. \"A to B\"\n2. \"D\""), ("去掉第一题", quiz, "1. 删除栈顶元素怎么做？\nA. 从头部删除\nB. 从尾部删除"),
                ("最后加一句谢谢", "周五开会。周六休息。", null), ("第二句是什么意思", "周五开会。周六休息。", null),
            })
                if (TextWork.ByHand(request, text, today) is var made && made != expected) wrong.Add($"{request} -> '{made?.Replace("\n", "/")}'");

            const string zh = "老师，我下周三要去比赛，能不能晚两天交？", en = "The lab on Wednesday is moved to room 204. Please bring your laptop.";
            foreach (var (request, text, language, also) in new (string, string, string?, string?)[]
            {
                ("翻译成英文", zh, "英文", null), ("翻译成英文，语气客气一点", zh, "英文", "语气客气一点"), ("改成英文的，短一点", zh, "英文", "短一点"), ("中译英", zh, "英文", null),
                ("把这段短文翻译成英文", zh, "英文", null), ("翻译一下", zh, "英文", null), ("翻译一下", en, "中文", null), ("把这段英文翻译成中文", en, "中文", null),
                ("how would you put this in Malay", en, "马来文", null), ("turn this into formal Chinese", en, "中文", "make it formal"), ("into Chinese please, shorter", en, "中文", "shorter"),
                ("turn this into formal English", en, null, null), ("correct my English", en, null, null), ("再短一点", zh, null, null), ("terjemahkan ke bahasa Inggeris", "saya tidak faham soalan ini", "英文", null),
            })
                if (TextWork.TranslateInto(request, text) is var into && (into?.Language != language || into?.Also != also)) wrong.Add($"{request} -> {into?.Language}, {into?.Also}");

            if (TextWork.LeftOver("中文", "Best regards, Lin", "最好的 regards，Lin") != "regards" || TextWork.LeftOver("英文", "办理签证", "I need to办理签证 next week") != "办理签证"
                || TextWork.LeftOver("中文", "write to mei@usm.my", "请写信给 mei@usm.my") is not null || TextWork.LeftOver("日文", "明天见", "明日会") is not null
                || TextWork.LeftOver("英文", "明天见", "See you tomorrow.") is not null) wrong.Add("left over");
            if (TextWork.Itself("Sure, here is the message you need to write:\n\n---\n\nHi everyone,\n\nI am late.\n\n---") != "Hi everyone,\n\nI am late."
                || TextWork.Itself("好的，以下是两道选择题：\n\n1. 栈") != "1. 栈" || TextWork.Itself("大家好：\n周五开会") != "大家好：\n周五开会") wrong.Add("the text itself");
            foreach (var (said, request, text) in new (string, string?, string?)[]
            {
                ("把「下午三点在图书馆见」里的三点改成四点", "把三点改成四点", "下午三点在图书馆见"), ("change 3 pm to 4 pm in \"see you at 3 pm in the library\"", "change 3 pm to 4 pm", "see you at 3 pm in the library"),
                ("把「组会」里的时间改成四点", null, null), ("把小组会改成四点", null, null),
            })
                if (TextWork.Quoted(said) is var found && (found?.Request != request || found?.Text != text)) wrong.Add($"{said} -> {found}");
            // the 1.5B and the 7B answered a request for a notice with what they had done; a notice, and a reply the student wants sent, are what was asked for
            foreach (var (answer, done) in new[]
            {
                ("好的，我已将周五下午三点的讨论改到周六。", true), ("请确认后，我将帮助您发布这条通知。", true), ("Sure, I have moved the discussion to Saturday.", true),
                ("各位，原定周五下午三点的讨论已改到周六。", false), ("好的，我会准时参加。", false), ("阿明，我会帮你带书。", false), ("Hi all, I have moved the discussion to Saturday.", false),
            })
                if (WorkNow.OnlySaysDone(answer) != done) wrong.Add($"says done: {answer}");
            // 12-24: a mail that was "written in the sandbox"; the student's own message about a mail is no such claim, nor is an answer with the text in it
            foreach (var (answer, message, nowhere) in new[]
            {
                ("I have written the mail for you in the sandbox. Please review and confirm it before I send it.", "Can you write a short mail to Ms Tan saying I lost my student card", true),
                ("我已经为您写好了邮件，请在待确认里查看。", "帮我写封邮件给陈老师", true), ("我已将邮件放在草稿里，请确认。", "帮我写封邮件给陈老师", true), ("I've sent your message to the group.", "tell my group I'm late", true),
                ("Hi all, I have sent the email to Dr Tan.", "write a message to my group saying I have sent the email to Dr Tan", false), ("I have written the mail:\nDear Ms Tan, I lost my student card.", "write a mail to Ms Tan", false),
                ("An email has been drafted and is ready for your review. Please confirm if you would like to send it to Professor Adler.", "Write an email to Prof Adler asking to see my exam script", true),
                ("邮件已经写好，请您查看。", "帮我写封邮件给陈老师", true), ("The email was sent by Dr Tan on Friday.", "who sent the email about the quiz", false), ("邮件已发送给全体同学。", "这封邮件发给谁了", false),
                ("我已经把报告写好了，今晚发给大家。", "跟组员说报告写好了", false), ("You have two messages from Dr Tan.", "any mail?", false),
                ("I've drafted a thank you note for you in the sandbox under the 'output' section. You can review it there or ask me to refine it further.", "write a thank you note to my groupmate who covered for me", true),
                ("I have made a note of it.", "remember that the lab moved", false),
            })
                if (WorkNow.SaysWritten(answer, message) != nowhere) wrong.Add($"says written: {answer}");
            if (!WorkNow.AsksForIt("draft a notice for my group: the Friday discussion is moved to Saturday 3 pm")) wrong.Add("a notice to draft");
            // 12-24: a mail to somebody takes nothing from the materials unless a lecture is named
            foreach (var (said, to) in new[]
            {
                ("Write an email to Prof Adler asking to see my exam script", true), ("帮我写封邮件给王老师，问能不能看一下我的考卷", true), ("给班主任写条短信，说我明天请假", true), ("帮我给辅导员发个消息，问奖学金什么时候发", true),
                ("Write a summary of lecture 3", false), ("帮我写一段关于死锁的介绍", false), ("write a message to my group with the main points of lecture 3", false), ("把第5讲的重点写成消息发给组员", false),
                ("发信息系统的定义给我", false), ("回复间隔是什么", false), ("what is message passing", false), ("write down what a semaphore is", false),
            })
                if (WorkNow.WritesTo(said) != to) wrong.Add($"writes to somebody: {said}");
            if (!TextWork.StillSaid("不要提到签证", "我要办理签证") || TextWork.StillSaid("不要提到签证", "我有事") || TextWork.StillSaid("再短一点", "再短一点")) wrong.Add("still said");
            if (CogniCustosRuntime.WithoutInnerWords("它总是开着不关！”}") != "它总是开着不关！" || CogniCustosRuntime.WithoutInnerWords("a set {1, 2}") != "a set {1, 2}") wrong.Add("the end of the form");
            Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("work now (12-24): a short message that asks for a favour nobody asked for, asks a question or drops half of what was said is not kept; a polite word more is", () =>
        {
            const string said = "我今晚不回去吃饭了";
            var parts = WorkNow.TextFor("帮我给室友发条消息说" + said) ?? throw new InvalidOperationException("no text for others");
            string[] bad = ["我今晚不回去吃饭了，请帮我关窗户。", "今晚我不回去了，有空吗？", "一起吃饭吧。"], good = ["我今晚不回去吃饭了。", "我今晚不回去吃饭了，请见谅。"];
            var wrong = bad.Where(b => !WorkNow.LosesTheSaid(parts, b)).Concat(good.Where(g => WorkNow.LosesTheSaid(parts, g))).ToList();
            if (wrong.Count > 0) Console.WriteLine($"      {parts.Request} | {parts.Text} :: {string.Join(" ; ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("work now (design 57, R3, R4): a text to translate or polish is done at once by one plain call; the day in it is not read as the student's", async () =>
        {
            var folder = Own("work-text");
            try
            {
                async Task<(ChatReply Reply, GuideModel Model, CogniCustosRuntime Runtime)> Turn(string sentence, string? where, string job, string says, string frame, string id = "ollama:pick-test:7b")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, id, where: where, job: job) { Says = says };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(sentence), model, runtime);
                }

                const string leave = "翻译成英文：老师，我明天要去医院，能不能请假一天";
                var add = Frame("add", "去医院", "明天");
                var (done, one, rt) = await Turn(leave, "reply", "rewrite", "\"Teacher, may I take a day off tomorrow to go to the hospital?\"", add);
                var atOnce = done.Answer == "Teacher, may I take a day off tomorrow to go to the hospital?" && done.Route is { Kind: "chat", Basis: "text-back" }
                             && one.FramesAsked == 0 && one.Users.Count == 1 && one.Users[0].StartsWith("老师，我明天要去医院") && one.Systems[0].Contains("翻译成英文") && rt.Gate.Pending().Count == 0 && done.ServedBy is not null;
                // "has been moved" in the text is not a claim of the assistant's: no line about the calendar under it (12-17, 3B)
                var (moved, _, _) = await Turn("把「期中考试推迟到下周五」翻成英文", "reply", "rewrite", "The midterm exam has been postponed to next Friday.", Frame("ask"));
                atOnce &= moved.Answer == "The midterm exam has been postponed to next Friday." && moved.Notes.Count == 0;
                // a weekday that is not the text's gets a line under the answer ("Khamis" is Thursday)
                var (khamis, _, _) = await Turn("转成马来文：请在星期五之前回复", "reply", "rewrite", "Silakan balas sebelum Khamis.", Frame("ask"));
                var (jumaat, _, _) = await Turn("转成马来文：请在星期五之前回复", "reply", "rewrite", "Silakan balas sebelum Jumaat.", Frame("ask"));
                // "before Friday" in a text, asked for on a Friday: the text goes to the model as it is, without the date of the next one (01-01: "Please reply before January 8th.")
                var (thisDay, hariIni) = ("周" + "日一二三四五六"[(int)DateTime.Today.DayOfWeek], DateTime.Today.DayOfWeek);
                foreach (var (ask, keeps) in new[] { ($"转成马来文：请在{thisDay}之前回复", $"请在{thisDay}之前回复"), ($"Translate into Chinese: Please reply before {hariIni}.", $"before {hariIni}"), ($"帮我给组员写条消息，说{thisDay}之前把稿子发给我", $"{thisDay}之前") })
                    if (await Turn(ask, "reply", "rewrite", "Baik.", Frame("ask")) is var (_, asked, _) && !(asked.Users.Count > 0 && asked.Users.All(u => u.Contains(keeps, StringComparison.Ordinal))))
                    {
                        atOnce = false;
                        Console.WriteLine($"      the weekday of today in a text: '{ask}' went to the model as '{string.Join(" | ", asked.Users)}'");
                    }

                var days = new (string Text, string Result, bool Agree)[]
                {
                    ("周六日图书馆不开", "The library is closed on Saturday and Sunday.", true), ("周二、四有课", "Classes are on Tuesday and Thursday.", true),
                    ("每周一次，周五交", "Hand it in once a week, on Friday.", true), ("明天见", "See you on Friday.", true), ("I sat in the sun on Monday", "我周一晒了太阳", true),
                    ("the quiz is on Wednesday", "测验在周三", true), ("the quiz is on Wednesday", "测验在周四", false), ("周五三点交", "Hand it in on Thursday at three.", false),
                }.Where(d => WorkNow.OtherWeekday(d.Text, d.Result) is null != d.Agree).Select(d => d.Text).ToList();
                atOnce &= khamis.Notes.Count == 1 && khamis.Notes[0].StartsWith("原文里是周五，这里写成了周四") && jumaat.Notes.Count == 0 && days.Count == 0;
                // the same words as something to put down go on; the smallest model is not asked, and what the words name ("翻译成英文") is done there too
                var (plan, _, _) = await Turn("提醒我：明天交作业", "plan", "rewrite", "好的。", Frame("add", "交作业", "明天"));
                var (small, tiny, _) = await Turn(leave, "reply", "rewrite", "好的。", add, "ollama:pick-test:1.5b");
                var (kept, tiny2, _) = await Turn("提醒我：明天交作业", "reply", "rewrite", "好的。", Frame("add", "交作业", "明天"), "ollama:pick-test:1.5b");
                var goesOn = plan.Route?.Kind == "planner" && small is { Route.Basis: "text-back", Answer: "好的。" } && kept.Route?.Kind == "planner" && tiny.WhereAsked + tiny2.WhereAsked == 0;
                // text to explain: an ordinary question, with the materials looked up
                var (explain, _, _) = await Turn("解释一下：死锁的四个条件", "reply", "answer", "互斥、占有并等待……", Frame("ask"));
                var question = explain.Route?.Basis != "text-back";
                Console.WriteLine($"      at once {atOnce} [{done.Route?.Basis}] '{done.Answer}'; goes on {goesOn} [{plan.Route?.Basis}, {small.Route?.Basis}]; question [{explain.Route?.Basis}]; weekday line '{string.Join("|", khamis.Notes)}' {string.Join("|", days)}");
                return atOnce && goesOn && question;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 63, B12): a pasted passage to translate takes the words of the student's textbook along", async () =>
        {
            var folder = Own("work-words");
            try
            {
                var ok = true;
                foreach (var (ask, text, word, said, expected, id, along) in new[]
                         {
                             ("把下面这段翻译成中文：", "The baseline is dated and signed. Every change after that needs a request.", "Baseline", new TermSaid("基线", "大家同意过的版本。", "zh", "m"), "Baseline 译作「基线」", "builtin:qwen2.5-1.5b-instruct-q4_k_m", true),
                             ("translate this into English:", "基线定下来以后，每次改动都要先提申请，改完再测一遍。", "基线", new TermSaid("agreed version", "-", "en", "m"), "基线 as \"agreed version\"", "ollama:pick-test:3b", true),
                             ("translate this into English:", "基线定下来以后，每次改动都要先提申请，改完再测一遍。", "基线", new TermSaid("agreed version", "-", "en", "m"), "基线 as \"agreed version\"", "builtin:qwen2.5-1.5b-instruct-q4_k_m", false),
                             ("把下面这段翻译成中文：", "The meeting is dated and signed. Every change after that needs a request.", "Baseline", new TermSaid("基线", "大家同意过的版本。", "zh", "m"), "基线", "builtin:qwen2.5-1.5b-instruct-q4_k_m", false),
                         })
                {
                    var own = Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]);
                    var rt = CogniCustosRuntime.Create(own);
                    rt.KnowledgeStore!.Import(new MaterialImport("Own.pdf", "textbook", Path.Combine(own, "Own.pdf"), [$"Glossary\n{word}: A version that has been agreed.\nScope: What the project will deliver."]));
                    if (rt.KnowledgeStore.TermsFor(word) is not [var term, ..]) { Console.WriteLine($"      {word}: the textbook gave no term"); ok = false; continue; }
                    rt.KnowledgeStore.SetTermSaid(term.Id, said);
                    var model = new GuideModel("""{"about_app": false}""", Frame("ask"), id, where: "reply", job: "rewrite") { Says = ask[0] == 't' ? "After the baseline is set, every change needs a request and a test." : "基线标有日期并且签过字，之后每次改动都要提申请。", OwnLines = [ask] };
                    rt.AddModel(model);
                    var reply = await rt.ChatReplyAsync(ask + "\n" + text);
                    if (reply.Route?.Basis == "text-back" && model.Systems.Any(s => s.Contains(expected, StringComparison.Ordinal)) == along) continue;
                    Console.WriteLine($"      {ask} / {id}: [{reply.Route?.Basis}] the words {(along ? "are missing" : "go along")}: {string.Join(" || ", model.Systems.Select(s => s.ReplaceLineEndings(" ")[..Math.Min(160, s.Length)]))}");
                    ok = false;
                }

                return ok;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 57, R3): in a pasted text of several lines the model says which line is the student's: above it, under it, or none; a notice alone still gets its card", async () =>
        {
            var folder = Own("work-lines");
            try
            {
                var day = DateTime.Today.AddDays(9);
                var said = day.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture);
                var notice = $"Dear all,\nThe quiz will be held on {said} at 9 am in Lab 3.\nPlease bring your matric card.";
                var add = Frame("add", "quiz", said, "9 am");
                async Task<(ChatReply Reply, GuideModel Model, CogniCustosRuntime Runtime)> Turn(string message, string? where, string job, string says, string[] own, string id = "ollama:pick-test:7b")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", add, id, where: where, job: job) { Says = says, OwnLines = own };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(message), model, runtime);
                }

                var (above, one, rt1) = await Turn("翻译成中文：\n" + notice, "reply", "rewrite", "各位好，测验……", ["翻译成中文："]);
                var (under, two, rt2) = await Turn(notice + "\n翻译成中文", "reply", "rewrite", "各位好，测验……", ["翻译成中文"]);
                static bool Back(ChatReply r, GuideModel m, CogniCustosRuntime rt) => r is { Answer: "各位好，测验……", Route.Basis: "text-back" } && m.FramesAsked == 0
                    && m.Users is [var only] && only.StartsWith("Dear all,", StringComparison.Ordinal) && only.TrimEnd().EndsWith("matric card.", StringComparison.Ordinal) && m.Systems[0].Contains("翻译成中文") && rt.Gate.Pending().Count == 0;
                // nothing of the student's own: it is there to be put down, and the model is not asked where it goes
                var (alone, three, rt3) = await Turn(notice, "reply", "rewrite", "好的。", []);
                var card = three.WhereAsked == 0 && three.LinesAsked == 1 && rt3.Gate.Pending() is [{ Payload: var payload }] && payload.Contains(day.ToString("yyyy-MM-dd"));
                // a question about the notice is answered from the notice; its words ("is moved to Friday") are not a request of the student's
                var (about, four, rt4) = await Turn("要带什么？\n" + notice.Replace("held on", "moved to"), "reply", "rewrite", "带学生证。", ["要带什么？"]);   // a question, whatever the model calls it
                var asked = about.Answer == "带学生证。" && about.Route?.Basis == "frame-notice" && about.Sources.Count == 0 && about.Notes.Count == 0 && four.FramesAsked == 0 && rt4.Gate.Pending().Count == 0;
                // in one call, from the notice alone; not found is said as not found, and what a word means is for the chat
                asked &= four.Systems is [var ask] && ask.Contains("里面没有写") && four.Users is [var put] && put.Contains("matric card.") && put.Contains("学生问：要带什么？");
                var (missing, _, _) = await Turn("谁来监考？\n" + notice, "reply", "answer", "答：里面没有写谁监考。\n学生问：在哪里考\n答：在 Lab 3。", ["谁来监考？"]);
                var (meaning, deep, _) = await Turn("matric card 是什么意思？\n" + notice, "reply", "answer", "学生证。", ["matric card 是什么意思？"]);
                var (general, wide, _) = await Turn("matric card 是什么？\n" + notice, "reply", "answer", "里面没有写。", ["matric card 是什么？"]);
                var found = missing.Answer == FrameMessages.T77() && !meaning.Answer.Contains("没有找到答案") && deep.Systems.All(s => !s.Contains("里面没有写"))
                            && wide.Systems.Count > 1 && !general.Answer.Contains("没有找到答案");
                if (!found) Console.WriteLine($"      missing: {missing.Answer} | meaning: {meaning.Answer} | general: {general.Answer} ({wide.Systems.Count})");
                asked &= found;
                // whether it is today or tomorrow is counted, not asked: the model here would say "the day after tomorrow" of any day (7B, 12-19)
                foreach (var (question, ahead, starts) in new[]
                {
                    ("is it tomorrow", 1, "Yes. "), ("is it tomorrow", 9, "No. "), ("Is it today?", 0, "Yes. "), ("is that on the day after tomorrow?", 1, "No. "),
                    ("是明天吗", 1, "是，"), ("是不是今天？", 9, "不是，"), ("后天吗", 2, "是，"), ("是今晚吗", 1, "不是，"),
                })
                {
                    var on = DateTime.Today.AddDays(ahead);
                    var (told, quiet, _) = await Turn(question + "\n" + notice.Replace(said, on.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)), "reply", "answer",
                        "No, it is not tomorrow; it is for the day after tomorrow.", [question]);
                    var named = told.Answer.Contains(on.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)) || told.Answer.Contains($"{on.Month}月{on.Day}日");
                    if (told.ByProgram && told.Answer.StartsWith(starts, StringComparison.Ordinal) && named && quiet.Users.Count == 0 && told.Route?.Basis == "frame-notice") continue;
                    Console.WriteLine($"      day asked, {question} +{ahead}: {told.Answer} {told.Route?.Basis} ({quiet.Users.Count})");
                    asked = false;
                }

                // another question about the day still goes to the model, with the days counted for it
                var (whenIs, counted, _) = await Turn("还有几天？\n" + notice, "reply", "answer", "还有 9 天。", ["还有几天？"]);
                asked &= whenIs.Answer == "还有 9 天。" && counted.Users is [var hinted] && hinted.Contains("还有 9 天");

                // a text with no day in it is no notice: the question goes the usual way
                var (exercise, five, _) = await Turn("这道题怎么做\nQ1. Explain the difference between BFS and DFS.\nGive one example of each.", "reply", "answer", "广度优先……", ["这道题怎么做"]);
                // on one line nobody is asked whose it is; the smallest model is asked nothing, words that name another form are enough there
                var (line, six, _) = await Turn("翻译成英文：老师，我明天要去医院", "reply", "rewrite", "Teacher, …", []);
                var (small, seven, _) = await Turn("翻译成中文：\n" + notice, "reply", "rewrite", "各位好，测验……", ["翻译成中文："], "ollama:pick-test:1.5b");
                var others = five.FramesAsked == 1 && exercise.Route?.Basis is not ("text-back" or "frame-notice") && six.LinesAsked == 0 && line.Route?.Basis == "text-back"
                             && seven.LinesAsked == 0 && seven.WhereAsked == 0 && small is { Route.Basis: "text-back", Answer: "各位好，测验……" };
                // how a notice ends and how a letter begins are no words to the assistant, even when the model says so (12-17, 3B and 7B)
                var (closing, eight, rt8) = await Turn(notice + "\n收到请回复。", "reply", "answer", "好的，收到。", ["收到请回复。"]);
                var (team, nine, rt9) = await Turn($"Hi team,\nthe quiz is on {said} at 9 am\nlet me know if you can't make it", "reply", "answer", "Sure.", ["Hi team,"]);
                var (draft, ten, _) = await Turn("老师好，请问作业可以晚一天交吗？\n帮我改得正式点", "reply", "rewrite", "老师您好，……", ["老师好，请问作业可以晚一天交吗？", "帮我改得正式点"]);
                others &= eight.LinesAsked == 1 && rt8.Gate.Pending().Count == 1 && nine.LinesAsked == 1 && rt9.Gate.Pending().Count == 1
                          && draft.Route?.Basis == "text-back" && ten.Users is [var polished] && polished.Contains("要求：帮我改得正式点（用中文写）\n文字：老师好，");
                Console.WriteLine($"      closing [{closing.Route?.Basis}] '{closing.Answer.Split('\n')[0]}', greeting [{team.Route?.Basis}] '{team.Answer.Split('\n')[0]}', draft [{draft.Route?.Basis}]");
                Console.WriteLine($"      above {Back(above, one, rt1)}, under {Back(under, two, rt2)} '{under.Answer}'; alone: card {card} [{alone.Route?.Basis}] '{alone.Answer.Split('\n')[0]}'; about it {asked} [{about.Route?.Basis}] '{about.Answer}' {string.Join("|", about.Notes)}; others {others} [{exercise.Route?.Basis}, {line.Route?.Basis}, {small.Route?.Basis}]");
                return Back(above, one, rt1) && Back(under, two, rt2) && card && asked && others;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 57, R9): a thing to do with no hour is put down by the program; an hour the model made up is never shown as an arrangement; a sentence about the program gets the guide, not \"which day?\"", async () =>
        {
            var folder = Own("work-todo");
            try
            {
                async Task<(ChatReply Reply, GuideModel Model, CogniCustosRuntime Runtime)> Turn(string message, string frame, string? where, string says, string pick = """{"about_app": false}""")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel(pick, frame, where: where) { Says = says };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(message), model, runtime);
                }

                static string Task_(string title, string date = "") => Frame("add", title, date).Replace("\"kind\": \"event\"", "\"kind\": \"task\"");
                var friday = RelativeDates.FindAll("周五", DateTime.Today)[0].Date is var on && on == DateTime.Today ? on.AddDays(7) : on;   // "before Friday", said on a Friday: the next one
                const string madeUp = "安排如下：\n\n- 日期：明天\n- 时间：09:00 - 10:00\n- 事项：带电脑";
                var (memo, one, _) = await Turn("备忘：明天带电脑", Task_("带电脑", "明天"), "plan", madeUp);
                var asks = one.Systems.Count == 0 && memo is { ByProgram: true, Route.Kind: "planner" } && memo.Answer.Contains("几点") && !memo.Answer.Contains("09:00");
                var (due, two, rt2) = await Turn("周五前把报告写完", Task_("把报告写完", "周五"), "plan", madeUp);
                var task = two.Systems.Count == 0 && rt2.Gate.Pending() is [{ Payload: var payload }] && payload.Contains(friday.ToString("yyyy-MM-dd")) && due.Answer.Contains("新增任务「把报告写完」");
                // no answer of that shape from the model: a thing to do on a day is put down all the same; wanted now, it is written in the answer
                var (old, three, _) = await Turn("备忘：明天带电脑", Task_("带电脑", "明天"), null, "好的。");
                var (now, four, _) = await Turn("帮我写一段明天的开场白", Task_("写一段开场白", "明天"), "reply", "大家好，欢迎。");
                var goesOn = three.Systems.Count == 0 && old is { ByProgram: true } && old.Answer.Contains("几点") && four.Systems.Count > 0 && now.Answer.Contains("大家好，欢迎。");
                // the tool loop staged nothing: an hour in the answer that nobody said and no plan has is the model's own, and the program speaks;
                // an hour of the calendar, or the student's, may stay
                const string ask = "帮我把明天的日程理一下";
                var (loop, _, rt5) = await Turn(ask, Frame("change", "", "明天"), null, madeUp);
                var said = CogniCustosRuntime.Create(Path.Combine(folder, "said"));
                await said.Schedule.AddAsync(DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), "14:00", "15:00", "组会", null);
                said.AddModel(new GuideModel("""{"about_app": false}""", Frame("change", "", "明天")) { Says = "明天 14:00 有组会。" });
                var known = await said.ChatReplyAsync(ask);
                var plain = !loop.Answer.Contains("09:00") && !loop.Answer.Contains("安排如下") && loop.Answer.StartsWith("这一轮没有改动日历", StringComparison.Ordinal)
                            && rt5.Gate.Pending().Count == 0 && known.Answer.StartsWith("明天 14:00 有组会。", StringComparison.Ordinal) && known.Answer.Contains("这一轮没有改动日历");
                var ends = new[] { "we have a race on Sunday, how much water should I drink", "I'm meeting my supervisor at 3, what should I ask about", "my report is due Thursday, how long should the abstract be", "tomorrow is the quiz. what's a deadlock" }.All(WorkNow.EndsInQuestion)
                           && !new[] { "Friday 3 pm talk, how to write a CV", "lab on Monday at 9, where we did the last one", "seminar: what AI can not do, Friday 2 pm", "add a meeting on Friday at 3", "周四讲座讲怎么写简历" }.Any(WorkNow.EndsInQuestion);
                // a sentence read as an answer to nothing, with no day in it: about the program, so the guide
                const string top = """{"about_app": true, "topic": "Window and text size"}""";
                var (pinned, six, _) = await Turn("keep this on top while I watch a lecture", Frame("supply"), "plan", "ok", top);
                var (remind, seven, _) = await Turn("remind me to call my supervisor", Frame("supply", "call my supervisor"), "plan", "ok");
                var guide = pinned.Route is { Kind: "how-to", Basis: "guide-pick" } && remind.Route?.Kind == "planner" && remind.ByProgram;
                Console.WriteLine($"      memo {asks} '{memo.Answer}'; by Friday {task} '{due.Answer.Split('\n')[0]}'; goes on {goesOn} [{old.Route?.Kind}, {now.Route?.Kind}]; made up {plain} '{loop.Answer.Replace("\n", " / ")}' '{known.Answer.Replace("\n", " / ")}'; guide {guide} [{pinned.Route?.Basis}, {remind.Route?.Basis}] asked {six.Offered.Count}, {seven.Offered.Count}");
                // "把那个删掉" names nothing: no page of the guide is looked for (the 7B picked one about exporting)
                var points = new[] { "把那个删掉", "删掉它", "delete that one please" }.All(CogniCustosRuntime.DeletesNothingNamed) && !new[] { "把讲解删掉", "delete my notes", "别再弹那么多通知了" }.Any(CogniCustosRuntime.DeletesNothingNamed);
                Console.WriteLine($"      a question of its own at the end {ends}; nothing named to delete {points}");
                return asks && task && goesOn && plain && guide && ends && points;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 57, R6, R7, R8): a model that only asks for tools gets one more turn without them; no note about proposals under work done in the answer; sentences of the prompt are left out", async () =>
        {
            var folder = Own("work-last");
            try
            {
                const string call = """{"action":"tool","tool":"task.list","args":{}}""", add = """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-02","start":"15:00","end":"16:00","title":"请假条"}}""";
                async Task<(ChatReply Reply, GuideModel Model)> Turn(string sentence, string frame, string says, string last, string? where = null, string? after = null)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, where: where) { Says = says, SaysWithoutTools = last, SaysAfterTools = after };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(sentence), model);
                }

                var (joke, asked) = await Turn("讲个笑话听听", Frame("chat"), call, "有只猫去面试，说自己擅长抓鼠标。");
                // the label of the script in front of a call that cannot be read (3B, 12-17: the student saw "工具：" and nothing else)
                var (broken, twice) = await Turn("我有点紧张，说点什么", Frame("chat"), "工具：\n{\"action\":\"tool\",\"tool\":\"task.list\",\"args\":{", "深呼吸，慢慢来。");
                var label = ToolSyntax.Remove("工具：\n大家好，欢迎。\n工具：\n" + call + "\n结果：") is ("工具：\n大家好，欢迎。" or "大家好，欢迎。", true)
                            && PromptEcho.Strip("工具：\n大家好，欢迎来到今天的小组会。", "# 语言") == "大家好，欢迎来到今天的小组会。" && PromptEcho.Strip("工具：剪刀、胶水和一张卡纸，别的都不用。", "# 语言") == "工具：剪刀、胶水和一张卡纸，别的都不用。";
                var (still, _) = await Turn("讲个笑话听听", Frame("chat"), call, call);
                // a tool's name is nothing to tell the student (3B, 12-17)
                var (mail, _) = await Turn("make up a short apology for my group", Frame("ask"), "当然，你可以使用task.add来添加一个任务，然后用 task.complete 完成它。", "Sorry we are late.", "reply");
                // the 7B put the sentence into its notes under a section that is not there, then read the tool's complaint out (12-17)
                const string complaint = "The section parameter must be one of: brief, notes, proposals, output. Please choose an appropriate section.";
                var (english, thrice) = await Turn("帮我用英文写一句话跟老师请假", Frame("ask"), """{"action":"tool","tool":"sandbox.write","args":{"section":"letter","content":"May I take tomorrow off?"}}""", "May I take tomorrow off?", after: complaint);
                var (stuck, _) = await Turn("帮我用英文写一句话跟老师请假", Frame("ask"), """{"action":"tool","tool":"sandbox.write","args":{"section":"letter","content":"May I take tomorrow off?"}}""", complaint, after: complaint);
                // the 4B told of a draft in the sandbox that had been refused there (12-29): the draft itself is the answer
                var (thanked, _) = await Turn("write a thank you note to my groupmate who covered for me", Frame("ask"), """{"action":"tool","tool":"sandbox.write","args":{"section":"thank you","content":"Hi Mei, thank you so much for covering for me yesterday."}}""",
                    "Thank you!", after: "I've drafted a thank you note for you in the sandbox under the 'output' section. You can review it there or ask me to refine it further.");
                Console.WriteLine($"      a draft its notes refused -> '{thanked.Answer}'");
                if (thanked.Answer != "Hi Mei, thank you so much for covering for me yesterday.") return false;
                const string threw = "sandbox.write threw: section must be one of: brief, notes, proposals, output";
                var readsOut = PromptEcho.ReadsOut(complaint, threw) && PromptEcho.ReadsOut("section 必须是 brief、notes、proposals、output 之一，请选一个。", threw)
                               && PromptEcho.ReadsOut("The sandbox.write section must be one of: brief, notes, proposals, output. Please provide the content for one of these sections.", threw)
                               && PromptEcho.IsComplaint(threw, ["section", "content"]) && !PromptEcho.IsComplaint("no task #5", ["id", "due"]) && !PromptEcho.IsComplaint("the class did not match", ["id"])
                               && !PromptEcho.ReadsOut("Which section of the report is it for, the brief or the notes?", threw) && !PromptEcho.ReadsOut("要加到哪一部分？", threw) && !PromptEcho.ReadsOut(null, threw)
                               // a short one, word for word (3B, 12-24)
                               && PromptEcho.ReadsOut("错误：section is required\n\n请提供一个合适的沙箱写入内容。", "section is required") && PromptEcho.ReadsOut("Title is required.", "title is required")
                               && !PromptEcho.ReadsOut("老师：我想恢复出厂设置，因为手机最近常常死机。", "section is required") && !PromptEcho.ReadsOut("Every section of the report is needed.", "section is required") && !PromptEcho.ReadsOut(null, "section is required");
                var (bare, asksAgain) = await Turn("我有点累，说点什么", Frame("chat"), """{"action":"tool","tool":"sandbox.write","args":{"content":"累"}}""", "先歇十分钟，喝点水。", after: "错误：section is required\n\n请提供一个合适的沙箱写入内容。");
                var (leave, _) = await Turn("帮我写个检讨书", Frame("add", "写个检讨书"), add, "老师：我迟到了，对不起。", "reply");   // F9: a note for leave is written by the program
                var (question, _) = await Turn("几点？", Frame("ask"), add, "现在是下午。");
                static bool Note(ChatReply reply) => reply.Notes.Any(n => n.StartsWith("这次只当作提问"));
                const string prompt = "# 语言\n但用户自己的语言优先：如果他这一轮的提问用的是别的语言，就整段改用那种语言回答。\n直接回答问题。\nWrite in plain words and keep it short.";
                var echoes = new (string Answer, string Want)[]
                {
                    ("但用户自己的语言优先：如果他这一轮的提问用的是别的语言，就整段改用那种语言回答。", ""), ("Sorting Algorithms Compared", "Sorting Algorithms Compared"),
                    ("可以叫「排序算法比较」。\nWrite in plain words and keep it short.", "可以叫「排序算法比较」。"), ("直接回答问题。", "直接回答问题。"), ("", ""),
                    ("要翻译哪一段？\n• 学生问过「讲个笑话」，你答过「好的。有只猫去面试。」\n• 学生问过「谢谢」，你答过「不客气。」", "要翻译哪一段？"),
                    ("你问过两件事：\n• 讲个笑话\n• 道谢", "你问过两件事：\n• 讲个笑话\n• 道谢"),
                };
                // the line for a second try in the right language, said again in nearly the same words (3B, 12-17), and answers that are not that
                var line = AnswerLanguage.StrongLine("en", "make this sentence sound more formal");
                var restates = PromptEcho.Restates("The last response was in Chinese. This time, please respond in English. Course names, terms, and file names can remain as they are.", line)
                               && !PromptEcho.Restates("A queue is served in the order the items arrive; a stack gives back the last one first.", line)
                               && !PromptEcho.Restates("Which sentence do you mean?", line) && !PromptEcho.Restates(null, line)
                               && PromptEcho.Restates("上次回答的语言不对。这一次请整段用简体中文回答，课程名、术语和文件名可以保留原文。", AnswerLanguage.StrongLine("zh"))
                               && !PromptEcho.Restates("队列先进先出，栈后进先出；两者都能用数组或者链表来实现。", AnswerLanguage.StrongLine("zh"));
                // the frame called it a question, so the model is asked only when the line would be written
                var (names, _) = await Turn("给我们小组想个名字", Frame("ask"), add, "「晚风组」怎么样？", "reply");
                var (plan, _) = await Turn("给我们小组想个名字", Frame("ask"), add, "「晚风组」怎么样？", "plan");
                // the 1.5B, 12-17: the line of worked-out dates written out again, and what a tool is for given as the answer
                var day = RelativeDates.Hint("12月24日停课一天", DateTime.Today);
                var hour = SpokenTimes.Hint("下午两点半开会");
                var inner = day.Length > 0 && hour.Length > 0 && CogniCustosRuntime.WithoutInnerWords("12月24日停课一天。\n\n" + day) == "12月24日停课一天。"
                            && CogniCustosRuntime.WithoutInnerWords("下午开会。" + hour) == "下午开会。" && CogniCustosRuntime.WithoutInnerWords("先换算（1 小时 = 60 分钟）再相加。") == "先换算（1 小时 = 60 分钟）再相加。";
                var (campus, _) = await Turn("give me a tongue twister", Frame("ask"), "The school portal reads left on this computer: assignments and tests due from today on, portal cards waiting in To confirm.", "She sells sea shells.", "reply");
                inner &= campus.Answer == "She sells sea shells.";
                if (!inner) Console.WriteLine($"      inner words: '{day}' '{hour}' '{CogniCustosRuntime.WithoutInnerWords("停课。" + day + hour)}' '{campus.Answer}'");
                var wrong = echoes.Where(e => PromptEcho.Strip(e.Answer, prompt) != e.Want).Select(e => $"'{e.Answer}' -> '{PromptEcho.Strip(e.Answer, prompt)}'").ToList();
                Console.WriteLine($"      after {asked.Systems.Count} calls: '{joke.Answer}'; tools to the end: '{still.Answer}'; a complaint read out '{english.Answer}' after {thrice.Systems.Count}, again '{stuck.Answer}', {readsOut}; leave note '{leave.Answer}' {Note(leave)}; a question {Note(question)}; a call that cannot be read '{broken.Answer}' after {twice.Systems.Count}, labels {label}; a name for the group {Note(names)}, {Note(plan)}; restates {restates}; echoes wrong: {string.Join(" | ", wrong)}");
                Console.WriteLine($"      a tool's name told to the student -> '{mail.Answer}'; its short complaint -> '{bare.Answer}' after {asksAgain.Systems.Count}");
                return mail.Answer == "Sorry we are late." && bare.Answer == "先歇十分钟，喝点水。" && asksAgain.Systems.Count == 3 && broken.Answer == "深呼吸，慢慢来。" && broken.Notes.Count == 0 && twice.Systems.Count == 2 && label && joke.Answer == "有只猫去面试，说自己擅长抓鼠标。" && asked.Systems.Count == CogniCustosRuntime.MaxToolSteps + 1 && asked.Users[^1].Contains("--- 已经查到的 ---")
                       && english.Answer == "May I take tomorrow off?" && thrice.Systems.Count == 1 && stuck.Answer == "May I take tomorrow off?" && readsOut
                       && still.Answer.StartsWith("试了几步还没有得出回答") && leave.Answer.StartsWith("老师：我迟到了，对不起。") && !Note(leave) && Note(question) && !Note(names) && Note(plan) && restates && inner && wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 57, R11): what is wanted now is made in one call that names no tool; asked to look at the student's own plans it goes through the tools; a text put into the model's notes stands in the answer", async () =>
        {
            var folder = Own("work-once");
            try
            {
                const string call = """{"action":"tool","tool":"task.add","args":{"title":"message Amir","due":"Friday"}}""", wanted = "draft a short message telling Amir I can't come on Friday",
                    message = "Hi Amir, I can't come on Friday. Sorry!";
                async Task<(ChatReply Reply, GuideModel Model, int Cards)> Turn(string sentence, string frame, string says, string id = "ollama:pick-test:7b")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, id, where: "reply") { Says = says, Who = "assistant" };
                    runtime.AddModel(model);
                    var reply = await runtime.ChatReplyAsync(sentence);
                    return (reply, model, runtime.Gate.Pending().Count);
                }

                static bool Plain(GuideModel m) => !m.Systems[0].Contains("task.add", StringComparison.Ordinal)
                    && (m.Systems[0].StartsWith("You are the student's assistant. Today is ", StringComparison.Ordinal) || m.Systems[0].StartsWith("你是学生的助手，今天是 ", StringComparison.Ordinal));
                var wrong = new List<string>();
                void Want(string what, bool ok) { if (!ok) wrong.Add(what); }

                var (once, one, _) = await Turn(wanted, Frame("add", "message Amir", "Friday"), message);
                Want($"one call: {one.Systems.Count}, '{once.Answer}'", once.Answer == message && one.Systems.Count == 1 && Plain(one) && one.Systems[0].Contains(DateTime.Today.Year.ToString()));
                var (small, tiny, _) = await Turn("帮我写个检讨书", Frame("add", "写个检讨书"), "老师：我明天请假一天。", "ollama:pick-test:1.5b");   // F9: a note for leave is the program's
                Want($"1.5B: {tiny.Systems.Count}, '{small.Answer}'", small.Answer.StartsWith("老师：我明天请假一天。", StringComparison.Ordinal) && tiny.Systems.Count == 1 && Plain(tiny));
                var (_, looks, _) = await Turn("帮我看看这周有哪些任务，写成一段话", Frame("add", "任务"), "这周没有任务。");
                Want("the student's own tasks without the tools", !Plain(looks));
                // a tool asked for all the same, or the request said back: the tool loop goes on, and nothing is put down
                var (_, asks, cards) = await Turn(wanted, Frame("add", "message Amir", "Friday"), call);
                Want($"a tool asked for: {asks.Systems.Count} calls, {cards} card(s)", asks.Systems.Count > 1 && cards == 0);
                var (_, echo, _) = await Turn(wanted, Frame("add", "message Amir", "Friday"), wanted + "? (name)");
                Want("the request said back", echo.Systems.Count > 1);
                Want("told apart from an answer", !WorkNow.OnlyRepeats(message, wanted) && !WorkNow.OnlyRepeats("We did good work.", "rewrite this: we did good work") && !WorkNow.OnlyRepeats("好", "帮我写"));

                const string notes = "同学们好，欢迎来到今天的班会。我们先说三件事。";
                Want("notes 1", WorkNow.WithWritten("我已经在沙箱里写好了，你可以看看。", notes, "帮我写一段明天班会的开场白") == notes);
                Want("notes 2", WorkNow.WithWritten("", notes, "帮我写一段明天班会的开场白") == notes);
                Want("notes 3", WorkNow.WithWritten("这样开头比较自然。", notes, "帮我写一段明天班会的开场白") == "这样开头比较自然。\n\n" + notes);
                Want("notes 4", WorkNow.WithWritten("开场白：" + notes, notes, "帮我写一段明天班会的开场白") == "开场白：" + notes);
                Want("notes 5", WorkNow.WithWritten("记好了。", notes, "把这段话记到笔记里") == "记好了。");
                const string thanks = "Hi Mei, thank you so much for covering for me yesterday.";
                const string told = "I've drafted a thank you note for you in the sandbox under the 'output' section. You can review it there or ask me to refine it further.";
                Want("notes 6", WorkNow.WithWritten(told, thanks, "write a thank you note to my groupmate who covered for me") == thanks);
                Want("notes 7", WorkNow.WithWritten("I have written the mail for you.", thanks, "write a mail to Mei to thank her") == thanks);
                Want("notes 8", WorkNow.WithWritten("Noted.", thanks, "take a note: thank Mei for yesterday") == "Noted.");
                Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 57, R1): with a day in the sentence two things have to agree before it is work for the answer; a plan stays a plan", async () =>
        {
            var folder = Own("work-dated");
            try
            {
                // sentence, what the frame read, where the model says it goes, who it says does it, in the answer or not, and how often the second question is asked
                var cases = new (string Sentence, string Frame, string Where, string Who, bool Now, int Asked)[]
                {
                    ("帮我写一段明天班会的开场白", Frame("add", "班会的开场白", "明天"), "reply", "student", true, 0),
                    ("明天要考数据结构，给我出五道题", Frame("add", "考数据结构", "明天"), "plan", "assistant", true, 1),
                    ("周一要做展示，讲稿怎么开头比较好", Frame("change", "展示", "周一"), "reply", "student", true, 0),
                    ("I need a short speech for Saturday's wedding", Frame("add", "short speech", "Saturday"), "reply", "assistant", true, 1),
                    ("write an email to Dr Lim asking to move our Friday meeting", Frame("change", "meeting", "Friday"), "reply", "student", true, 0),
                    ("今晚看完第三章", Frame("add", "看完第三章", "今晚"), "reply", "student", false, 1),   // 3B, 12-17
                    ("明天中午给同学讲题", Frame("add", "给同学讲题", "明天"), "reply", "student", false, 1),
                    ("周四讲座讲怎么写简历", Frame("add", "讲座", "周四"), "plan", "assistant", false, 0),
                    ("explain the project to Ben on Tuesday at 11 am", Frame("add", "explain the project to Ben", "Tuesday", "11 am"), "plan", "assistant", false, 0),
                    ("帮我记一下周五取快递", Frame("add", "取快递", "周五"), "plan", "assistant", false, 0),
                    ("麻烦把下周一的实验课放进日历", Frame("add", "实验课", "下周一"), "plan", "assistant", false, 0),
                    // a notice on one line is not said to the assistant, whatever the model answers: it is not asked
                    ("大家好，周五的小组讨论改到周六下午三点", Frame("change", "小组讨论", "周六", "下午三点"), "reply", "assistant", false, 0),
                    ("Hi everyone, the quiz is on Friday at 9 am", Frame("add", "quiz", "Friday", "9 am"), "reply", "assistant", false, 0),
                };
                var wrong = new List<string>();
                foreach (var (sentence, frame, where, who, now, asked) in cases)
                foreach (var small in new[] { false, true })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, small ? "ollama:pick-test:1.5b" : "ollama:pick-test:7b", where: where) { Says = "大家好。", Who = who };
                    runtime.AddModel(model);
                    var reply = await runtime.ChatReplyAsync(sentence);
                    // the built-in 1.5B is asked nothing: the words that ask for it decide alone
                    var expected = small ? WorkNow.AsksForIt(sentence) : now;
                    if ((reply.Route?.Kind != "planner") != expected || !expected && !reply.ByProgram || runtime.Gate.Pending().Count > 0 && expected || model.WhoAsked != (small ? 0 : asked))
                        wrong.Add($"{(small ? "1.5B: " : "")}{sentence} -> {reply.Route?.Kind}/{reply.Route?.Basis}, asked {model.WhoAsked}: {reply.Answer.Split('\n')[0]}");
                }

                // the other way round: a plan the frame took for a question; a question, a sigh, or one of the two saying otherwise stays as read
                foreach (var (sentence, frame, where, who, plan) in new[]
                {
                    ("后天考线性代数", Frame("ask", "考线性代数", "后天"), "plan", "student", true),
                    ("ask the speaker about funding on Wednesday", Frame("ask", "ask the speaker about funding", "Wednesday"), "plan", "student", true),
                    ("看看周五的课", Frame("ask", "课", "周五"), "plan", "assistant", false), ("周五的课", Frame("ask", "课", "周五"), "reply", "student", false),
                    ("今天脑子转不动了，剩下的明天再看", Frame("chat", "", "明天"), "plan", "student", false),
                    ("后天考线性代数要带尺子吗", Frame("ask", "考线性代数", "后天"), "plan", "student", false),   // W19: 「后天考线性代数吗」 is read from the calendar
                })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", frame, where: where) { Says = "好。", Who = who });
                    var reply = await runtime.ChatReplyAsync(sentence);
                    if ((reply.Route?.Kind == "planner") != plan) wrong.Add($"read as a question: {sentence} -> {reply.Route?.Kind}/{reply.Route?.Basis}: {reply.Answer.Split('\n')[0]}");
                }

                var plans = new[] { "明天下午三点写报告", "周六教表弟写作业", "周日写生日贺卡", "周五去教务处问补考的事", "give the book back to Sara on Monday", "write the lab report on Saturday morning",
                    "帮我加明天下午三点开会", "你能帮我把明天的会记下来吗", "help mum with the garden on Saturday", "周四讲座讲怎么写简历" }.Where(WorkNow.AsksForIt).ToList();
                if (plans.Count > 0) wrong.Add("words taken for a request: " + string.Join("; ", plans));
                Console.WriteLine($"      {cases.Length} sentences, two sizes of model, wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("work now (12-17): the name is what is to be done, not the note word or the day; kept in mind is no cancellation, called off is no plan; an item already waiting can still be changed", async () =>
        {
            var folder = Own("work-names");
            try
            {
                var names = new (string Copied, string Name)[]
                {
                    ("备忘：明天带电脑", "带电脑"), ("明天要买打印纸", "买打印纸"), ("提醒我", ""), ("memo: bring lab coat", "bring lab coat"), ("待办：周五我得还书", "还书"),
                    ("要点整理", "要点整理"), ("明天要点名", "明天要点名"), ("Note-taking workshop", "Note-taking workshop"), ("周三例会", "周三例会"), ("课", "课"),
                    ("Add a seminar", "seminar"), ("Schedule a meeting with Dr Lee", "meeting with Dr Lee"), ("加一个讲座", "讲座"), ("Book a room", "Book a room"),
                    ("加班费申请", "加班费申请"),
                }.Where(n => CogniCustosRuntime.NameInForTests(n.Copied) != n.Name).Select(n => $"{n.Copied} -> '{CogniCustosRuntime.NameInForTests(n.Copied)}'").ToList();
                async Task<(ChatReply Reply, CogniCustosRuntime Runtime)> Turn(string message, string frame)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", frame, where: "plan"));
                    return (await runtime.ChatReplyAsync(message), runtime);
                }

                // no title from the model: the words left, in English too
                var (card, _) = await Turn("I need to collect my new matric card tomorrow", Frame("add", "", "tomorrow"));
                var (remind, _) = await Turn("提醒我下周一带学生证", Frame("supply", "提醒我", "下周一"));
                var titled = card.Answer.Contains("\"collect my new matric card\"") && remind.Answer.Contains("「带学生证」");
                var (poster, _) = await Turn("don't let me forget the poster printing on Tuesday", Frame("cancel", "poster printing", "Tuesday"));
                var day = DateTime.Today.AddDays(9);
                var said = day.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture);
                var (off, offRt) = await Turn($"Hello all,\nOur lab session on {said} is cancelled.\nSee you next week in the same room.", Frame("add", "lab session", said));
                var (moved, _) = await Turn($"{day:M月d日}的实验课取消，{day.AddDays(2):M月d日}下午3点补课", Frame("add", "实验课"));
                var (until, untilRt) = await Turn("周五前把文献看完", Frame("add", "把文献看完", "周五"));
                var kept = poster.Answer.Contains("poster printing") && poster.Route?.Basis == "frame-add" && off.Route?.Basis == "frame-c13" && offRt.Gate.Pending().Count == 0
                           && moved.Route?.Basis != "frame-c13" && untilRt.Gate.Pending() is [{ Target: BuiltinTools.TargetTasksAdd }];

                // the same thing said again: the program says it is waiting, and the next sentence changes that card (3B and 7B answered "The time has been changed")
                var again = CogniCustosRuntime.Create(Path.Combine(folder, "again"));
                var add = Frame("add", "导师见面", $"{day:M月d日}", "下午两点");
                again.AddModel(new FrameModel(add, add, Frame("change", "", "", "下午四点")));
                var sentence = $"{day:M月d日}下午两点导师见面";
                await again.ChatReplyAsync(sentence);
                again.ResetConversation();
                var twice = await again.ChatReplyAsync(sentence);
                var change = await again.ChatReplyAsync("改成下午四点");
                var one = again.Gate.Pending() is [{ Payload: var payload }] && payload.Contains("16:00") && twice.Actions is { Count: 2 } && change.ByProgram;
                Console.WriteLine($"      names {string.Join(" | ", names)}; titled {titled} '{card.Answer}' '{remind.Answer}'; kept {kept} [{poster.Route?.Basis}, {off.Route?.Basis} '{off.Answer.Split('\n')[0]}', {moved.Route?.Basis}, {until.Answer.Split('\n')[0]}]; again {one} '{twice.Answer}' '{change.Answer}'");
                return names.Count == 0 && titled && kept && one;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 57, R12): right after a text was made, a sentence that changes it gets that text back changed; a question, a plan, a sentence about the program and a new conversation do not", async () =>
        {
            if (RepoRoot() is null) return true;
            var folder = Own("work-next");
            try
            {
                const string letter = "老师您好，我下周想请一天假去办签证。谢谢您的理解！", shorter = "老师您好，我下周想请一天假。";
                var wrong = new List<string>();
                async Task<(CogniCustosRuntime Runtime, GuideModel Model)> Made(string says = letter, string id = "ollama:pick-test:3b")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": true, "topic": "窗口和字的大小"}""", Frame("ask"), id, where: "reply") { Says = says, Next = "edit" };
                    runtime.AddModel(model);
                    var first = await runtime.ChatReplyAsync("帮我写一段话，跟老师请假");
                    if (first.Answer != says) wrong.Add("the text itself: " + first.Answer);
                    return (runtime, model);
                }

                // changed, and changed again: the whole text stands in the one call, with the sentence as the request
                var (runtime, model) = await Made();
                model.Says = shorter;
                var once = await runtime.ChatReplyAsync("再短一点");
                var sent = model.Users[^1];
                var twice = await runtime.ChatReplyAsync("把最后一句删掉");
                if (once.Route?.Basis != "text-back" || once.Answer != shorter || !sent.Contains("再短一点") || !sent.Contains(letter) || twice.Route?.Basis != "text-back" || !model.Users[^1].Contains(shorter) || model.NextAsked != 2)
                    wrong.Add($"changed -> {once.Route?.Basis} '{once.Answer}', again {twice.Route?.Basis}, asked {model.NextAsked}");

                // nothing changed: the same text once more, and a line that says so
                var (stuck, _) = await Made();
                if (!(await stuck.ChatReplyAsync("再短一点")).Notes.Any(n => n.Contains("没有改出来"))) wrong.Add("nothing said about a text that came back as it was");

                foreach (var (said, asked, back) in new (string, int, bool)[]
                {
                    ("能不能再客气一点", 1, true), ("把请假时间改成周四下午", 1, true), ("把「下周」换成「周五」", 0, true), ("change 签证 to 护照", 0, true), ("结尾加一句周五回来", 1, true), ("改成英文的", 0, true), ("can you make it warmer?", 1, true),
                    ("字太小了", 0, false), ("怎么让字大一点", 0, false), ("请假要几天前说", 0, false), ("周四和阿明吃饭", 0, false), ("把小组会删了", 0, false), ("谢谢", 0, false),
                })
                {
                    var (r, m) = await Made();
                    var reply = await r.ChatReplyAsync(said);
                    if (m.NextAsked != asked || (reply.Route?.Basis == "text-back") != back) wrong.Add($"{said} -> {reply.Route?.Basis}, asked {m.NextAsked}");
                }

                // the smallest model is asked nothing, and the exact changes are still made, by the program
                var (tiny, quiet) = await Made(id: "ollama:pick-test:1.5b");
                var swapped = await tiny.ChatReplyAsync("把「下周」换成「周五」");
                if (swapped is not { ByProgram: true, Route.Basis: "text-back" } || swapped.Answer != letter.Replace("下周", "周五") || quiet.NextAsked != 0) wrong.Add($"by the program -> {swapped.Route?.Basis} '{swapped.Answer}'");
                var cut = await tiny.ChatReplyAsync("把最后一句删掉");
                if (cut.Answer != "老师您好，我周五想请一天假去办签证。") wrong.Add($"after that -> '{cut.Answer}'");

                // "翻译成英文" alone: the text just made, the text the student pasted, or the answer before it; with nothing before it, as ever
                async Task<(ChatReply Reply, GuideModel Model)> Then(string? first, string says, string then, string frame = "chat")
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var m = new GuideModel("""{"about_app": false}""", Frame(frame), "ollama:pick-test:3b", where: "plan") { Says = says, Next = "edit" };
                    rt.AddModel(m);
                    if (first is not null) await rt.ChatReplyAsync(first);
                    m.Says = "done";
                    return (await rt.ChatReplyAsync(then), m);
                }
                const string pasted = "The lab on Wednesday is in room 204 now and everyone needs a laptop.";
                foreach (var (first, says, then, taken, system) in new (string?, string, string, string?, string)[]
                {
                    (pasted, "The lab is in room 204.", "翻译成中文", pasted, "中文"), ("讲个笑话", "为什么电脑会生病？因为窗户总开着。", "into English please", "为什么电脑会生病？因为窗户总开着。", "英文"),
                    (null, "好的。", "翻译成英文", null, ""), ("讲个笑话", "为什么电脑会生病？", "翻译成中文", null, ""),
                })
                {
                    var (r, m) = await Then(first, says, then);
                    if ((r.Route?.Basis == "text-back") != (taken is not null) || taken is not null && (m.Users[^1] != taken || !m.Systems[^1].Contains("翻译成" + system))) wrong.Add($"{first} / {then} -> {r.Route?.Basis}; the last call: {string.Concat(m.Systems[^1].Take(120))} | {string.Concat(m.Users[^1].Take(120))}");
                }

                // the model says it is something else; nothing was made before it; a new conversation; thanks in between; the built-in model is not asked
                var (other, asks) = await Made();
                asks.Next = "new";
                if ((await other.ChatReplyAsync("再短一点")).Route?.Basis == "text-back" || asks.NextAsked != 1) wrong.Add("something else");
                var bare = CogniCustosRuntime.Create(Path.Combine(folder, "bare"));
                var none = new GuideModel("""{"about_app": false}""", Frame("ask"), where: "reply") { Next = "edit" };
                bare.AddModel(none);
                await bare.ChatReplyAsync("再短一点");
                var (fresh, anew) = await Made();
                fresh.ResetConversation();
                await fresh.ChatReplyAsync("再短一点");
                var (thanked, later) = await Made();
                await thanked.ChatReplyAsync("谢谢");
                await thanked.ChatReplyAsync("再短一点");
                var (small, built) = await Made(id: "builtin:pick-test");
                await small.ChatReplyAsync("再短一点");
                if (none.NextAsked + anew.NextAsked + later.NextAsked + built.NextAsked != 0) wrong.Add($"asked with no text just made: {none.NextAsked} {anew.NextAsked} {later.NextAsked} {built.NextAsked}");
                foreach (var w in wrong) Console.WriteLine("      " + w);
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 57, R1): what the frame read as an entry is done in the answer when the model says so; a plan is never dropped when it cannot be asked", async () =>
        {
            var folder = Own("work-where");
            try
            {
                var cases = new (string Sentence, string Frame, string? Where, bool Planner, int Asked)[]
                {
                    ("帮我写个检讨书", Frame("add", "写个检讨书"), "reply", false, 1), ("帮我写个检讨书", Frame("add", "写个检讨书"), "plan", true, 1),
                    ("split thirty people into four groups", Frame("change"), "reply", false, 1), ("write a slogan for my poster", Frame("change", "slogan"), "reply", false, 0),   // a few words to write, by the form of the sentence: the model is not asked (12-25)
                    ("把「期中考试推迟到下周五」翻成英文", Frame("ask"), "reply", false, 0),   // not "日历里没有找到「期中考试」"; a translation with its text beside it asks nothing (12-24)
                    ("晚上七点和阿明吃饭", Frame("add", "和阿明吃饭", time: "晚上七点"), "reply", true, 1),   // an hour in it: one answer alone does not decide (see the next check)
                    ("讲座不去了", Frame("cancel"), "reply", true, 0), ("帮我加个组会", Frame("add", "组会"), null, true, 1),
                    ("复习一下昨天讲的内容", Frame("supply", "复习", "昨天"), "reply", false, 1),   // the only day in it has passed
                    ("can it nudge me before class starts", Frame("supply"), "plan", false, 0),   // a question by its form
                    ("牛顿第二定律怎么推", Frame("ask"), "plan", false, 0),   // a question to the frame: nothing to ask about
                };
                var wrong = new List<string>();
                foreach (var (sentence, frame, where, planner, asked) in cases)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, where: where);
                    runtime.AddModel(model);
                    runtime.FormFirst = false;   // what the scripted model read is under test
                    var reply = await runtime.ChatReplyAsync(sentence);
                    if ((reply.Route?.Kind == "planner") != planner || model.WhereAsked != asked)
                        wrong.Add($"{sentence} ({where ?? "no answer"}) -> {reply.Route?.Kind}/{reply.Route?.Basis}, asked {model.WhereAsked}: {reply.Answer.Split('\n')[0]}");
                }

                // R2: the built-in 1.5B cannot be asked, so the words of the sentence decide: something to keep goes on, work to do now is for the answer
                foreach (var (sentence, frame, planner) in new[]
                {
                    ("帮我写个请假条", Frame("change"), false), ("帮我列一个论文大纲", Frame("add", "列一个论文大纲"), false), ("帮我写一段小组会的开场白", Frame("add", "写一段小组会的开场白"), false),
                    ("把这些数从小到大排一下", Frame("add", "这些数从小到大"), false), ("recommend a book on algorithms", Frame("change"), false),
                    ("write an opening line for our presentation", Frame("add", "opening line"), false), ("复习一下昨天讲的内容", Frame("add", "复习", "昨天"), false),
                    ("我有个讲座要去", Frame("add", "讲座"), true), ("要交实验报告", Frame("add", "交实验报告"), true), ("帮我加个组会", Frame("add", "组会"), true),
                    ("remind me to call my supervisor", Frame("add", "call my supervisor"), true), ("note something down for me", Frame("add"), true),
                    ("周五写报告", Frame("add", "写报告", "周五"), true),
                })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, "ollama:pick-test:1.5b", where: "reply");
                    runtime.AddModel(model);
                    var reply = await runtime.ChatReplyAsync(sentence);
                    if ((reply.Route?.Kind == "planner") != planner || model.WhereAsked != 0)
                        wrong.Add($"1.5B: {sentence} -> {reply.Route?.Kind}/{reply.Route?.Basis}, asked {model.WhereAsked}: {reply.Answer.Split('\n')[0]}");
                }

                // C13: asked to take something out, the program never puts anything down, whatever act was read (3B, 12-17)
                foreach (var (sentence, frame) in new[] { ("把明天的小组会删掉", Frame("change", "小组会", "明天")), ("取消明天的小组会吧", Frame("add", "小组会", "明天")), ("delete the group meeting tomorrow", Frame("change", "group meeting", "tomorrow")) })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, where: "plan");
                    runtime.AddModel(model);
                    var reply = await runtime.ChatReplyAsync(sentence);
                    if (reply.Route?.Basis != "frame-c13" || runtime.Gate.Pending().Count > 0) wrong.Add($"{sentence} -> {reply.Route?.Basis}: {reply.Answer.Split('\n')[0]}");
                }

                var kept = new[] { "提醒我取消订阅", "把小组会改到周五", "把讲座的地点删掉", "cancel my gym plan reminder", "把这段话删短一点" }.Where(CogniCustosRuntime.AsksToDelete).ToList();
                if (kept.Count > 0) wrong.Add("taken for a deletion: " + string.Join("; ", kept));

                // an answer to the program's own question is never asked about ("是哪一天？" - "明天")
                var open = CogniCustosRuntime.Create(Path.Combine(folder, "open"));
                var first = new GuideModel("""{"about_app": false}""", Frame("add", "组会"), where: "plan");
                open.AddModel(first);
                await open.ChatReplyAsync("帮我加个组会");
                await open.ChatReplyAsync("明天");
                Console.WriteLine($"      {cases.Length} sentences, wrong: {string.Join(" | ", wrong)}; asked {first.WhereAsked} time(s) over a question and its answer");
                return wrong.Count == 0 && first.WhereAsked == 1;
            }
            finally { Drop(folder); }
        });
    }
}
