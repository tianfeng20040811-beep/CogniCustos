using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Three kinds of sentence that went wrong when thirty new ones were put to the final package of the course version (12-24): a text to be worded for somebody
/// was read as a question about the mail received, "where do I click" for a class held online opened no page of the guide on the built-in model, and what a
/// tool that failed said was handed to the student. All sentences here are made up.
/// </summary>
internal static partial class Program
{
    private static async Task UnseenSentenceChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        static string Ask() => """{"act": "ask", "kind": "event", "which": [], "all": false, "date_text": "", "time_text": "", "title_text": "", "place_text": ""}""";

        await Check("unseen sentences (E30): a text to be worded for somebody is written, in whatever words it is asked for; the mail received is still read", async () =>
        {
            var today = new DateTime(2026, 12, 24);
            string[] senders = ["Dr Lim Wei Hong", "教务处"];
            MailJudgement Judge(string s) => MailQuestion.Judge(s, senders, [], today);
            // the request and what the text is to say
            string[] worded =
            [
                "Help me word an email to Dr Quill saying my part will be a day late",
                "can you help me phrase a message to my teammate saying I can't make it on Sunday",
                "How do I word an email to my supervisor saying I need two more days?",
                "please put together a short note to the lab assistant saying my board is broken",
                "I'd like some help phrasing an email to the finance office to say my refund has not arrived", "I need help writing an email to the registrar to say my name is spelled wrong",
                "Could you email Prof Tan that I will miss the tutorial?",
                "帮我组织一封给导师的邮件，说我这章要晚两天交", "给班主任的邮件怎么措辞，我下周要去医院", "怎么跟系里发邮件说我的选课选错了",
                "帮我想个短信给组员，说今晚的会我去不了", "麻烦帮我措辞一下给助教的消息：我的实验报告传错文件了",
                "I am down with a fever, help me draft a text to my group saying I will skip the call", "ok so how do I politely write a note to my roommate to say the music is too loud",
                "我发烧了，帮我写封邮件给老师，说我去不了实验课",
                "用英文给小组群发条消息，说我明天晚到十分钟", "帮我用英文写封邮件给老师，问能不能补考", "写封英文邮件，问 Dr Lim 下周二下午有没有空",
            ];
            // only that it is the student's own to send
            string[] outgoing =
            [
                "Polish my email to the exam office", "Shorten this email for me", "What's a polite way to tell my lecturer by email that I overslept?",
                "Help me word an email to Dr Lim about my part being a day late", "帮我润色一下我的邮件", "用邮件告诉老师我的部分会晚一天", "给老师的邮件开头怎么称呼",
                "英文邮件，跟老师说我的小测成绩好像算错了", "写封英文邮件，问 Dr Lim 下周二下午有没有空",
            ];
            string[] received =
            [
                "What did my lecturer email me about today?", "Any new email from Dr Lim?", "Did Dr Lim email my group yesterday?", "What is in my latest email to do with the quiz?",
                "老师给我们的邮件最近说了什么", "学校给学生的邮件里有没有放假通知", "今天收到的邮件里有没有要交的", "最近的邮件帮我整理一下",
                "今天收到的英文邮件，说了什么",
            ];
            string[] noText = ["把明天三点的会加进日历，再帮我写个通知，说会议改到三点", "Add the dentist at 3, then help me write a note saying I will be out", "How should I phrase my answer in the exam?", "帮我整理一下老师发的通知：各位同学，周五停课", "教务处的邮件怎么说的", "Can you email me the slides?", "提醒我明天组织一下语言给老师发邮件说请假的事"];
            foreach (var (s, only) in new[] { ("给小林写两句生日祝福", true), ("write two birthday lines for Mia", true), ("帮我写封邮件给老师，说我病了", true), ("死锁的四个条件是什么", false), ("写一段关于死锁的说明", false), ("give me three title ideas for my essay on deadlocks", false) })
                if (WorkNow.OnlyWords(s) != only) throw new InvalidOperationException($"only words: {s}");
            var asked = WorkNow.TextFor("写封英文邮件，问 Dr Lim 下周二下午有没有空") is { } free ? free.Request + "|" + free.Text : "none";
            var due = WorkNow.TextFor("帮我写封邮件，问王老师作业什么时候交") is { } when ? when.Request + "|" + when.Text : "none";
            var wrong = new[] { (asked, "写封英文邮件，给Dr Lim|您下周二下午有没有空"), (due, "帮我写封邮件，给王老师|作业什么时候交") }.Where(x => x.Item1 != x.Item2).Select(x => $"asked of somebody: {x.Item1}, wanted {x.Item2}").Concat(worded.Where(s => WorkNow.TextFor(s) is null).Select(s => "not read as a text: " + s))
                .Concat(outgoing.Where(s => Judge(s) != MailJudgement.None).Select(s => $"{Judge(s)}: {s}"))
                .Concat(received.Where(s => Judge(s) != MailJudgement.Read).Select(s => $"{Judge(s)}: {s}"))
                .Concat(received.Concat(noText).Where(s => WorkNow.TextFor(s) is not null).Select(s => $"taken for a text: {s} ({WorkNow.TextFor(s)})")).ToList();

            var folder = Own("unseen-mail");
            try
            {
                foreach (var id in new[] { "builtin:unseen-test:1.5b", "ollama:unseen-test:7b" })
                    foreach (var (sentence, says) in new[] { (worded[0], "Dear Dr Quill, my part will be a day late."), (worded[7], "老师您好，我这章要晚两天交。") })
                    {
                        var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        rt.AddModel(new GuideModel("""{"about_app": false}""", Ask(), id: id) { Says = says });
                        var reply = await rt.ChatReplyAsync(sentence);
                        if (!reply.Answer.StartsWith(says[..8], StringComparison.Ordinal) || rt.Gate.Pending().Count > 0) wrong.Add($"{id}: '{reply.Answer}' ({reply.Route?.Basis})");
                    }
            }
            finally { Drop(folder); }

            foreach (var line in wrong) Console.WriteLine("      " + line);
            return wrong.Count == 0;
        });

        await Check("unseen sentences (E24): where to click and how to get into a class held online open the guide by the rules; a day, a study question and other things to join do not", () =>
        {
            var folder = Own("unseen-guide");
            var manual = CogniCustosRuntime.Create(folder).Manual;
            RouteDecision? Route(string s) => RequestClassifier.ByRules(s, q => manual.SearchGuide(q));
            (string Said, string Topic)[] asked =
            [
                ("where do I click to join the zoom lesson", "online-class"), ("Which button do I press to get into the Teams meeting?", "online-class"), ("how do I enter my online class", "online-class"),
                ("Where can I join the Google Meet session?", "online-class"), ("How do I get into the virtual lecture?", "online-class"), ("what do I click to open the webex room", "online-class"),
                ("网课在哪里点进去", "online-class"), ("从哪里进腾讯会议", "online-class"), ("怎么进入 zoom 课堂", "online-class"), ("线上课点哪个按钮进", "online-class"), ("直播课在哪儿点开", "online-class"),
                ("怎么加入老师的线上会议", "online-class"), ("where do I click to change the language", "language"), ("点哪里可以把日历导出到手机", "phone-calendar"),
                ("which button exports my calendar to my phone", "phone-calendar"), ("网课入口在哪", "online-class"), ("where on earth do I click to be let into the Webex lecture", "online-class"), ("how do I go into the online seminar room", "online-class"), ("which icon do I tap to get into the video call with my class", "online-class"), ("我不会进腾讯会议，从哪里进", "online-class"), ("要进线上会议该按哪个按钮", "online-class"),
            ];
            string[] not =
            [
                "明天的网课在哪里进", "网课怎么上才能不走神", "在线课程怎么进步更快", "zoom 和 teams 哪个好", "How do I join two tables in SQL?", "where do I go to get my student card",
                "Is an online class worse than one in a room?", "What happens when I press the brake too hard?", "哪个点是极值点", "What button did the pilot press in the case study?",
                "哪个按钮是示波器的触发", "怎么打开视频会议的摄像头权限", "where do I press to stop a nosebleed", "how do I get to the online shop for textbooks",
            ];
            var wrong = asked.Where(a => Route(a.Said) is not { Route: RequestRoute.HowTo } r || !r.Guide[0].Id.Contains(a.Topic, StringComparison.Ordinal))
                .Select(a => $"{a.Said} -> {Route(a.Said)?.Route} {Route(a.Said)?.Basis} {string.Join(", ", manual.SearchGuide(a.Said).Select(h => $"{h.Id} {h.Score:0.00}"))}")
                .Concat(not.Where(n => Route(n)?.Route == RequestRoute.HowTo).Select(n => $"{n} -> {Route(n)!.Guide.FirstOrDefault()?.Id} {Route(n)!.Guide.FirstOrDefault()?.Score:0.00}")).ToList();
            foreach (var line in wrong) Console.WriteLine("      " + line);
            Drop(folder);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("unseen sentences (E23): what a tool that failed said is never the answer, in either language; without a cloud model the way to one is not offered", async () =>
        {
            const string cloud = "No cloud model is configured (enter an OpenAI-compatible endpoint in Settings).";
            const string cloudZh = "未配置云端模型（设置里填 OpenAI 兼容端点）。";
            string[] one = [cloud];
            (string Answer, string[] Failed, bool Handed)[] table =
            [
                ("Error: " + cloud, one, true), (cloud, one, true), ("I am sorry. " + cloud + " Try again later.", one, true), ("错误：" + cloudZh, [cloudZh], true), ("抱歉，" + cloudZh, [cloudZh], true),
                ("**Error:** something went wrong", one, true), ("错误: 工具没有返回", ["unknown tool 'phone.ping'"], true), ("no task #5", ["no task #5"], true), ("unknown tool 'phone.ping'", ["unknown tool 'phone.ping'"], true),
                ("The reminder shows on this computer only.", one, false), ("There is no task #5 in your list.", ["no task #5"], false), ("Error: the compiler says a semicolon is missing.", [], false),
                ("A type error means the value has another type than expected.", one, false), ("提醒只在这台电脑上出现。", [cloudZh], false),
            ];
            var wrong = table.Where(t => PromptEcho.HandsOnError(t.Answer, t.Failed) != t.Handed).Select(t => $"{!t.Handed}: {t.Answer}").ToList();

            var folder = Own("unseen-tool");
            try
            {
                async Task<(string Answer, GuideModel Model)> Turn(string sentence, string call, string after, string last)
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", Ask(), id: "ollama:unseen-test:3b") { Says = call, SaysAfterTools = after, SaysWithoutTools = last };
                    rt.AddModel(model);
                    return ((await rt.ChatReplyAsync(sentence)).Answer, model);
                }

                const string toCloud = """{"action":"tool","tool":"cloud.ask","args":{"text":"is it cold there"}}""", readFile = """{"action":"tool","tool":"fs.read","args":{"path":"C:/made-up/none.txt"}}""";
                var (told, model) = await Turn("is it usually cold in the exam hall", toCloud, "Error: " + cloud, "Halls are often cool, so bring a jacket.");
                if (told != "Halls are often cool, so bring a jacket.") wrong.Add($"en: '{told}'");
                if (model.Systems.Any(s => s.Contains("- cloud.ask", StringComparison.Ordinal))) wrong.Add("the cloud was offered");
                if (model.Systems.All(s => !s.Contains("- task.list", StringComparison.Ordinal))) wrong.Add("no tool was offered");
                if (model.Users.Count > 0 && model.Users[^1].Contains("cloud model is configured", StringComparison.Ordinal)) wrong.Add("the failure stood under what was looked up");
                var (toldZh, _) = await Turn("考场里一般冷不冷", toCloud, "错误：" + cloudZh, "考场空调常开得足，带件外套。");
                if (toldZh != "考场空调常开得足，带件外套。") wrong.Add($"zh: '{toldZh}'");
                var (still, _) = await Turn("is it usually cold in the exam hall", toCloud, "Error: " + cloud, "Error: " + cloud);
                if (still.Contains("cloud model", StringComparison.Ordinal) || still.Contains("Error", StringComparison.Ordinal) || still.Length == 0) wrong.Add($"to the end: '{still}'");
                var (file, _) = await Turn("考场里一般冷不冷", readFile, "错误：no such file", "带件外套就好。");
                if (file != "带件外套就好。") wrong.Add($"file: '{file}'");
                Console.WriteLine($"      '{told}' | '{toldZh}' | '{still}' | '{file}'");
            }
            finally { Drop(folder); }

            foreach (var line in wrong) Console.WriteLine("      " + line);
            return wrong.Count == 0;
        });
    }
}
