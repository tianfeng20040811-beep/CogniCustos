using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>User test, 12-24 (F10 to F12): a summary, an explanation, a translation or other words asked for, with a pasted text beside it.</summary>
internal static partial class Program
{
    private static async Task PastedAskChecksAsync()
    {
        // made up in the shape of the pages that were read as an entry: slides run together, with "Today's Lecture" and numbers that look like times
        const string Slides = "Lecture notes for 10.301: Data Networks Outline: Computer Networks n Sending data between two computers n Sending data among many computers "
                              + "n Network Protocols l software for networks n Real-life networks l LANs l WANs l The Internet 1 Today’s Lecture: Point-to-Point Networks n Hardware l signals l channels 2 Page 1";
        const string Zh = "操作系统用进程来管理正在运行的程序。每个进程有自己的地址空间和打开的文件。处理机在几个进程之间很快地换来换去，看起来它们像是同时在跑。换一次要存下寄存器和页表。";
        const string Notice = "各位同学：数据库小测定在12月28日（周一）下午3点，地点DK2，请带学生证，迟到十五分钟不能进场。";
        const string EnNotice = "Dear all,\nThe database quiz is moved to Monday, 28 December 2026, 3:00 pm at DK2. Bring your matric card.\nThank you.";
        var today = new DateTime(2026, 12, 24);

        await Check("pasted text (user test 12-24, F10): asked to sum up, explain, translate or reword a text pasted beside it, the sentence is told from the text wherever it stands; an add, a plan, an assignment and a question about the course are left alone", () =>
        {
            var wrong = new List<string>();
            void Is(string sentence, bool rewords, string request, string? textStarts = null)
            {
                var read = PastedAsk.Read(sentence, today);
                if (read is not { } r || r.Rewords != rewords || r.Request != request || textStarts is not null && !r.Text.StartsWith(textStarts, StringComparison.Ordinal))
                    wrong.Add($"{sentence.Replace('\n', '/')[..Math.Min(40, sentence.Length)]} -> {(read is { } w ? $"{w.Request} | {(w.Rewords ? "reword" : "tell")} | {w.Text[..Math.Min(20, w.Text.Length)]}" : "none")}");
            }

            // the seven of the test
            Is("用中文总结一下这段：\n" + Slides, false, "用中文总结一下这段", "Lecture notes");
            Is("帮我总结一下这段：" + Slides, false, "帮我总结一下这段", "Lecture notes");
            Is(Slides + "\n\n用中文总结一下", false, "用中文总结一下", "Lecture notes");
            Is("总结一下下面这段讲义，用中文写：\n" + Slides, false, "总结一下下面这段讲义，用中文写", "Lecture notes");
            Is("Summarise this in Chinese:\n" + Slides, false, "Summarise this in Chinese", "Lecture notes");
            Is("这段讲了什么？\n" + Slides, false, "这段讲了什么？", "Lecture notes");
            Is("把下面这段翻译成中文：\n" + Slides, true, "把下面这段翻译成中文", "Lecture notes");
            // others, in Chinese and in English, over a lecture and over a notice with a day and an hour
            foreach (var (request, rewords) in new[]
            {
                ("概括一下", false), ("帮我概括成三句话", false), ("解释一下这段", false), ("能不能帮我归纳一下重点", false), ("列出这段的要点", false), ("给我讲讲下面这段", false), ("用一句话总结", false),
                ("请把这段话总结一下，不要超过一百字", false), ("明天要考了，帮我总结一下这段", false), ("把这段用简单的话讲解一下", false), ("把下面这段改写得简单一点", true), ("翻译一下这段", true),
                ("用英文总结下面的内容", false), ("这段主要内容是什么", false), ("Summarize the following", false), ("Can you sum up this for me", false), ("Explain this in simple words", false),
                ("give me the main points", false), ("Please give me a short summary", false), ("translate this into Malay", true), ("what is this about?", false), ("TL;DR please", false),
                ("rewrite this in plain English", true), ("ringkaskan teks ini", false), ("一句话总结", false), ("帮我写个总结", false), ("把重点列出来", false),
            })
                foreach (var text in new[] { Slides, Zh, Notice })
                {
                    Is(request + "\n" + text, rewords, request, text[..4]);
                    Is(request + "：" + text, rewords, request, text[..4]);
                    if (!request.Contains("下面") && !request.Contains("following")) Is(text + "\n" + request, rewords, request, text[..4]);
                }

            // on one line with no colon, and round a quotation
            Is("帮我总结一下这段 " + Slides, false, "帮我总结一下这段", "Lecture notes");
            Is("总结一下这段，用中文写。" + Slides, false, "总结一下这段，用中文写", "Lecture notes");
            Is(Zh + "用一句话总结上面这段", false, "用一句话总结上面这段", "操作系统");
            Is($"总结一下「{Zh}」", false, "总结一下", "操作系统");
            Is("帮我总结一下：Lecture 3\n" + Slides, false, "帮我总结一下", "Lecture 3");
            Is("总结一下\n" + EnNotice, false, "总结一下", "Dear all");
            Is("总结重点：\n" + Zh, false, "总结重点", "操作系统");
            // the last line of a text may tell of adding something, of tasks and of schedules
            foreach (var end in new[] { "把新进程加到就绪队列末尾", "先加入任务队列", "Then add it to the queue.", "Each thread is given to the tasks in the schedule." })
                Is("用中文总结一下这段：\n" + Slides + "\n" + end, false, "用中文总结一下这段", "Lecture notes");

            // asked for in the student's own words, an entry is an entry; so is a plan; the other lines are no request about a text
            foreach (var sentence in new[]
            {
                "帮我把这个加进日历：\n" + Notice, "帮我加进日历：" + Notice, Notice + "\n帮我加进日历", "加到日程里\n" + EnNotice, "add this to my calendar:\n" + EnNotice, EnNotice + "\nput this on my calendar",
                "总结一下并加进日历：\n" + Notice, "帮我总结一下\n" + Notice + "\n加进日历", "summarise this and add it to my calendar:\n" + EnNotice, "提醒我总结这段：\n" + Zh, "提醒我28号去考试：\n" + Notice,
                Notice, EnNotice, Zh, Slides, "周五下午三点总结会，地点在系办公室，记得带上这个学期的考勤表和经费单子",
                "期末总结会\n时间：12月28日下午3点\n地点：系办公室，请各班班长带上考勤表和经费单子参加", "总结报告\n12月28日下午5点前交到系办公室，逾期不收，记得写上姓名和课程代码",
                "周五前总结一下：第三章讲的进程、第四章讲的线程，还有第五章的调度，写成一页纸", "明天下午三点总结这学期的项目：先看进度，再看还差哪些材料，最后分工，每个人带自己的部分",
                "Summary: the database quiz is moved to Monday 28 December at 3 pm in DK2, bring a pen and a card.",
                "Assignment 2\nDue 28 December 2026, 5 pm\nSummarise the following paper in 500 words.", "Lab 4 due 28 December 5 pm\nSubmit it online.\nExplain your results in one page.",
                "跟你说一下这周的安排：周五下午三点交报告，周六晚上七点聚餐，周日上午十点去图书馆", "这周的重点：\n周五下午三点交实验报告\n周六上午十点小组会，带上数据",
                "写总结\n28号前交给老师，包括实验过程和结论，记得附上照片和原始数据", "把实验总结写好\n12月28日交给老师，带上数据和图表，别忘了签名", "要交一份500字总结：12月28日下午5点前发到系里的邮箱，写明姓名和课程代码",
                "Write a one-page summary\nMonday 28 December, 5 pm, on the portal, with references and a cover page", "Need to write an outline: Monday 28 December, five sections, two pages each, with references",
                "Summary of the meeting\nMonday 28 December, 3 pm, DK2. Bring the budget sheet and last month's list.", "Lab 4, 28 December 5 pm, deadline is strict\nSummarise in 500 words.", "期末复习重点整理\n12月28日下午3点，DK2，带学生证和计算器，考第一章到第六章",
                "Explain this: deadlock and starvation in operating systems", "总结第三章", "总结一下第三章的重点", "帮我总结一下：死锁的四个必要条件和预防方法", "解释一下：TCP 和 UDP 有什么区别，各用在什么地方", "解释一下这个概念：虚拟内存和页面置换算法之间的关系是怎样的",
                "Explain: what is the difference between a process and a thread?", "Summarise: the four conditions for deadlock and how to prevent them", "总结一下", "翻译：今天的课很有意思",
            })
                if (PastedAsk.Read(sentence, today) is { } taken) wrong.Add($"taken: {sentence.Replace('\n', '/')[..Math.Min(50, sentence.Length)]} -> {taken.Request}");
            foreach (var w in wrong.Take(40)) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("pasted text (real window 12-24, F28): 「把这句话改得更礼貌：老师我明天不来了」 wants a sentence in other words, however short it is and whatever day it names; a change of an entry is one", () =>
        {
            var wrong = new List<string>();
            foreach (var (request, text) in new[]
            {
                ("帮我把下面这句话改得更礼貌", "老师我明天不来了"), ("把这句话改成英文", "周五下午三点小组开会"), ("把这段话改短一点", "我们小组周五交报告，周六开会"), ("帮我改一下这句英文", "I very like this course"),
                ("把下面这段改成正式一点的语气", "明天下午三点的课我去不了"), ("这句话怎么改比较好", "老师，我周五能不能晚交一天"), ("这句应该怎么说得客气一点", "你明天别迟到"), ("把这封邮件写得委婉一些", "我周一交不了作业"),
                ("把这条消息改短", "明天三点在 DK2 开会，大家都要来"), ("检查一下这个句子", "He go to school on Monday"), ("把那句话换成书面语", "我明天不去了"),
                ("Make this sentence more polite", "I am not coming tomorrow"), ("Change this sentence so it sounds formal", "I can't make the 3pm tutorial on Friday"), ("Please turn this message into a short one", "The meeting on Friday is moved to 4 pm"),
                ("fix my wording", "I will late on Monday"), ("Can you make this paragraph shorter", "We meet on Friday at 3 pm. We bring the slides."),
            })
                if (PastedAsk.Read(request + "：" + text, today) is not { Rewords: true } read || read.Request != request || read.Text != text) wrong.Add($"none: {request}");
            // what is changed here is an entry, a card or its time, or nothing at all follows
            foreach (var sentence in new[]
            {
                "把这封邮件里的会改到周五下午三点", "把下面这条改成三点", "把这个会议的时间改到周五：下午三点", "把这条消息里的考试改到28号上午九点", "把标题改成：小组会 周五三点", "把这个改到周五", "把这句话改成英文",
                "这段时间的课都改到线上：周五三点开始", "move this message to Friday 3 pm", "change this meeting: Friday 3 pm", "Change the tutorial to Friday: 3 pm in DK2", "把这封信改到周五寄：下午三点前",
            })
                if (PastedAsk.Read(sentence, today) is { } taken) wrong.Add($"taken: {sentence} -> {taken.Request}");
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("pasted text (user test 12-24, F10 to F12), whatever model it is: the text is told from itself in one call, no entry, no lookup and no line about the calendar, however long it is; what the prompt writes round the question is not shown; another language is asked once more; an entry asked for is still made", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "pasted-ask-" + Guid.NewGuid().ToString("N")[..6]);
            static string Frame(string act, string title, string date = "", string time = "") =>
                $$"""{"act": "{{act}}", "kind": "event", "which": [], "all": false, "date_text": "{{date}}", "time_text": "{{time}}", "title_text": "{{title}}", "place_text": ""}""";
            const string Said = "这段讲的是计算机网络。\n- 两台计算机之间怎么传数据\n- 很多台计算机之间怎么传数据";
            const string SaidEn = "The text is about computer networks.\n- How two computers send data\n- How many computers do";
            var longText = string.Join(" ", Enumerable.Range(1, 60).Select(i => $"Part {i} of the lecture tells how layer {i} of a network passes data on, and what it costs."));
            var wrong = new List<string>();
            try
            {
                foreach (var id in new[] { "ollama:pick-test:1.5b", "ollama:pick-test:7b" })
                {
                    (CogniCustosRuntime Runtime, GuideModel Model) New(string says, string frame, params string[] first)
                    {
                        var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        runtime.FrameClock = () => today.AddHours(10);
                        var model = new GuideModel("""{"about_app": false}""", frame, id, where: "plan") { Says = says, SaysFirst = new Queue<string>(first) };
                        runtime.AddModel(model);
                        return (runtime, model);
                    }

                    void Want(string what, bool good) { if (!good) wrong.Add(id[^4..] + " " + what); }
                    foreach (var sentence in new[]
                    {
                        "用中文总结一下这段：\n" + Slides, "帮我总结一下这段：" + Slides, Slides + "\n\n用中文总结一下", "总结一下下面这段讲义，用中文写：\n" + Slides, "Summarise this in Chinese:\n" + Slides,
                        "这段讲了什么？\n" + Slides, "用中文总结一下这段：" + longText, "总结一下下面这段讲义，用中文写：\n" + longText.Replace(". ", ".\n"), "帮我概括一下：\n" + Notice, Notice + "\n总结一下",
                    })
                    {
                        var (runtime, model) = New(Said, Frame("add", "Computer Networks", "28 December"));
                        var reply = await runtime.ChatReplyAsync(sentence);
                        Want($"{sentence[..24].Replace('\n', '/')} -> {reply.Route?.Kind}/{reply.Route?.Basis}, {model.Users.Count} call(s), {runtime.Gate.Pending().Count} card(s), {string.Join(";", reply.Notes)}: {reply.Answer.Split('\n')[0]}",
                            reply.Answer == Said && reply.Notes.Count == 0 && reply.Route?.Basis == "frame-notice" && model.Users.Count == 1 && runtime.Gate.Pending().Count == 0 && model.FramesAsked == 0);
                    }

                    // in English, asked in English; the same for a Chinese text
                    foreach (var text in new[] { Slides, Zh, longText })
                    {
                        var (runtime, model) = New(SaidEn, Frame("add", "Computer Networks"));
                        var reply = await runtime.ChatReplyAsync("Can you sum up this in English:\n" + text);
                        Want($"English over {text[..12]} -> {string.Join(";", reply.Notes)}: {reply.Answer.Split('\n')[0]}", reply.Answer == SaidEn && reply.Notes.Count == 0 && model.Users[0].EndsWith("Write it in English.", StringComparison.Ordinal));
                    }

                    // F12: the words of the prompt and the student's own in front of the answer
                    foreach (var before in new[] { "用中文总结一下这段（用中文回答）\n答：", "学生说：用中文总结一下这段\n请用中文写。\n", "「用中文总结一下这段」：\n", "（用中文回答）", "答：" })
                    {
                        var (runtime, _) = New(before + Said, Frame("add", "Computer Networks"));
                        var reply = await runtime.ChatReplyAsync("用中文总结一下这段：\n" + Slides);
                        Want($"shown: {reply.Answer.Split('\n')[0]}", reply.Answer == Said);
                    }

                    // in the wrong language: once more, then said so
                    var (once, twice) = (New(Said, Frame("add", "x"), SaidEn), New(SaidEn, Frame("add", "x")));
                    var better = await once.Runtime.ChatReplyAsync("用中文总结一下这段：\n" + Zh);
                    var still = await twice.Runtime.ChatReplyAsync("用中文总结一下这段：\n" + Zh);
                    Want($"asked again {once.Model.Users.Count}: {better.Answer.Split('\n')[0]}", better.Answer == Said && better.Notes.Count == 0 && once.Model.Users.Count == 2);
                    Want($"still English {twice.Model.Users.Count}: {string.Join(";", still.Notes)}", still.Answer == SaidEn && still.Notes.Count == 1 && still.TranslateTo == "zh");

                    // "再短一点" right after is about the summary
                    var shorter = New("这段讲计算机网络。", Frame("add", "x"), Said);
                    shorter.Model.Next = "edit";
                    await shorter.Runtime.ChatReplyAsync("用中文总结一下这段：\n" + Slides);
                    var cut = await shorter.Runtime.ChatReplyAsync("再短一点");
                    Want($"shorter -> {cut.Route?.Basis}: {cut.Answer}", cut.Route?.Basis == "text-back" && shorter.Model.Users[^1].Contains("两台计算机之间怎么传数据"));

                    // what is really to be put down still is, the notice under it or over it
                    foreach (var sentence in new[] { "帮我把这个加进日历：\n" + Notice, "帮我加进日历：" + Notice, Notice + "\n帮我加进日历", "帮我总结一下\n" + Notice + "\n加进日历", "add this to my calendar:\n" + EnNotice })
                    {
                        var (runtime, _) = New(Said, Frame("add", "数据库小测", "12月28日", "下午3点"));
                        var reply = await runtime.ChatReplyAsync(sentence);
                        Want($"{sentence[..16].Replace('\n', '/')} -> no card, {reply.Route?.Kind}/{reply.Route?.Basis}: {reply.Answer.Split('\n')[0]}", runtime.Gate.Pending().Count == 1);
                    }
                }

                foreach (var w in wrong.Take(40)) Console.WriteLine("      " + w);
                return wrong.Count == 0;
            }
            finally { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }
        });

        await Check("pasted text, told: a clause said over and over and points given twice stand once (built-in 1.5B, 12-24)", () =>
        {
            var twice = "这段文字主要讲了什么：\n- 日期：12月28日（周一）\n- 时间：下午3点\n- 地点：DK2\n\n总结：\n- 日期：12月28日（周一）\n- 时间：下午3点\n- 地点：DK2";
            var wrong = new (string Text, string Want)[]
            {
                ("最后讨论了数字信号传输的困难和解决方案，包括数字信号传输的困难和解决方案，包括数字信号传输的困难和解决方案，包括数字信号传输的困难和解决方案。", "最后讨论了数字信号传输的困难和解决方案，包括数字信号传输的困难和解决方案。"),
                ("重点讲了硬件和软件。此外，还介绍了点对点网络协议的软件。讲义还讨论了信号。此外，还介绍了点对点网络协议的软件。", "重点讲了硬件和软件。此外，还介绍了点对点网络协议的软件。讲义还讨论了信号。"),
                ("A stack is last in, first out. A queue is first in, first out. A stack is last in, first out.", "A stack is last in, first out. A queue is first in, first out."),
                (twice, "这段文字主要讲了什么：\n- 日期：12月28日（周一）\n- 时间：下午3点\n- 地点：DK2"),
                ("1. 硬件有信号和通道。\n2. 软件是协议。\n\n硬件有信号，软件是协议。", "1. 硬件有信号和通道。\n2. 软件是协议。\n\n硬件有信号，软件是协议。"),
                ("Analog to analog, analog to digital, digital to analog, digital to digital.", "Analog to analog, analog to digital, digital to analog, digital to digital."),
            }.Where(x => WorkNow.WithoutRepeats(x.Text) != x.Want).Select(x => WorkNow.WithoutRepeats(x.Text)).ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });
    }
}
