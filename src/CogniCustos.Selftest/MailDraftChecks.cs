using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>F9 (real window, 12-24): a message to somebody whose content was said is written at once; the program asks only when it was not.</summary>
internal static partial class Program
{
    private static async Task MailDraftChecks()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder) { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }
        var today = new DateTime(2026, 12, 24);

        await Check("mail draft (F9): what it is to say is found wherever it stands in the sentence; what was not said is a blank, and no reason, day or name is made up", () =>
        {
            const string No = "____（原因）", NoEn = "____ (reason)";
            (string Said, string Kind, string[] Has, string[] Not)[] cases =
            [
                ("我生病了，帮我给老师发个邮件请假", "Leave", ["主题：请假", "老师您好：", "我生病了，____（日期）的 ____（课号或课名）课想请假。", "学生：____（姓名、学号）"], [No, "请假，"]),
                ("帮我给老师发个邮件请假", "Leave", ["因为 " + No, "____（日期）"], []),
                ("帮我给老师发个邮件：我生病了，明天的课要请假", "Leave", ["我生病了，12月25日（周五）的"], [No, "说我"]),
                ("我发烧了，明天上不了课，能帮我给李老师写封邮件吗？", "Leave", ["李老师您好：", "我发烧了，明天上不了课，12月25日（周五）的"], [No]),
                ("帮我告诉老师我明天请假", "Leave", ["因为 " + No, "12月25日（周五）的"], ["主题"]),
                ("帮我跟老师请个假，我要去医院", "Leave", ["我要去医院，____（日期）"], [No]),
                ("帮我跟导师请两天病假", "Leave", ["老师您好：", "想从 ____（日期）起请两天病假。", "因为 " + No], ["课号"]),
                ("家里有事想请假，帮我写封邮件给数据库老师", "Leave", ["家里有事，____（日期）的数据库课想请假", "主题：请假：数据库"], [No]),
                ("帮我写个请假条，我感冒了", "Leave", ["我感冒了，"], ["主题", No]),
                ("帮我写封请假的邮件", "Leave", ["因为 " + No], []),
                // evaluation C29 (12-24): the built-in 1.5B turned it down
                ("帮我写两句话跟老师请假，说我发烧了", "Leave", ["老师您好：", "我发烧了，____（日期）"], ["说我", "两句"]), ("帮我写几句话给室友，说我今晚晚点回去", "Other", ["室友，你好：", "我今晚晚点回去。"], ["姓名"]),
                ("我明天去不了 CPT112 的课，帮我给老师发个邮件", "Leave", ["因为 " + No, "12月25日（周五）的 CPT112 课想请假", "主题：请假：CPT112"], ["课号或课名"]),
                ("从昨天开始发烧，帮我给老师发邮件请假", "Leave", ["从昨天开始发烧，____（日期）"], ["12月23日"]),
                ("我胃疼，明天下午的高数课请假，帮我给老师发个消息", "Leave", ["我胃疼，12月25日（周五）下午的高数课想请假"], ["主题", No]),
                ("老师您好，我感冒了，帮我给老师发个邮件请假谢谢", "Leave", ["我感冒了，"], ["老师您好，"]),
                ("帮我给老师发个邮件，说我明天去不了", "Leave", ["我明天去不了，因为 " + No], ["说我"]),
                ("帮我给老师发个邮件，说明天的数据库课我去不了，我要去面试", "Leave", ["12月25日（周五）的数据库课想请假", "面试"], ["说明天"]),
                ("帮我跟组长请个假，我发烧了", "Leave", ["我发烧了"], ["课号"]),
                ("帮我起草一封给王老师的邮件，请假原因随便编一个", "Leave", ["王老师您好：", "因为 " + No], ["随便"]),
                ("这两天嗓子发炎说不出话，周一的英语课想请假，帮我写封邮件", "Leave", ["这两天嗓子发炎说不出话，12月28日（周一）的英语课想请假"], [No]),
                ("昨天淋雨感冒了，头晕，帮我给体育老师请个假", "Leave", ["昨天淋雨感冒了，头晕，____（日期）"], [No]),
                ("我后天要回学校办手续，帮我写邮件给主管请半天假", "Leave", ["我后天要回学校办手续，12月26日（周六）想请半天假。"], ["起请", "课号"]),
                ("给老师写封邮件请假，理由你帮我想一个", "Leave", ["因为 " + No], ["你帮我"]),
                ("帮我编辑一条短信给老师，说我生病了", "Leave", ["我生病了，"], ["主题", No]),
                ("能帮我写一封请病假的邮件吗", "Leave", ["因为 " + No, "课想请病假"], []),
                ("帮我给老师写个假条，下周一到下周三我要去比赛", "Leave", ["12月28日（周一）到12月30日（周三）的", "我要去比赛"], [No]),
                ("我这部分能不能晚两天交，帮我给老师发个邮件问问", "Later", ["我这部分想晚两天交", "因为 " + No], ["作业名称"]),
                ("我电脑坏了，帮我给老师发个邮件申请延期", "Later", ["主题：申请延期", "我电脑坏了，", "____（作业名称）", "延期到 ____（日期）", "不知道可不可以"], [No]),
                ("帮我写封邮件给老师，数据库作业想晚两天交", "Later", ["因为 " + No, "数据库的作业想晚两天交"], ["课号"]),
                ("帮我给王教授发邮件，实验报告想延期到下周一，因为我住院了", "Later", ["王教授您好：", "我住院了，", "实验报告想申请延期到 12月28日（周一）"], [No, "作业名称"]),
                ("我电脑坏了作业想晚两天交，帮我给老师发个邮件", "Later", ["我电脑坏了，", "作业想晚两天交，不知道"], [No]),
                ("Can you email my lecturer that I'm sick?", "Leave", ["Subject: Absence from ____ (course code) on ____ (date)", "Dear ____ (lecturer's name),", "I'm sick. I would like to ask for leave from the ____ (course code) class on ____ (date).", "____ (your name and student ID)"], [NoEn]),
                ("I'm sick, can you email my lecturer?", "Leave", ["I'm sick. I would like"], [NoEn]),
                ("I have a fever so please email Dr Tan for me", "Leave", ["Dear Dr Tan,", "I have a fever. I would like"], [NoEn]),
                ("Write an email to my lecturer to ask for leave tomorrow", "Leave", ["on Friday, 25 December", "because " + NoEn], []),
                ("Please email my supervisor that I can't come tomorrow", "Leave", ["I can't come tomorrow because " + NoEn, "on Friday, 25 December", "Dear ____ (name),"], ["course code"]),
                ("Help me write an email to my database lecturer, I have food poisoning", "Leave", ["from the database class", "I have food poisoning."], [NoEn]),
                ("my mum is ill and I won't be able to come to class tomorrow, please tell my lecturer", "Leave", ["My mum is ill and I won't be able to come to class tomorrow."], [NoEn, "Subject"]),
                ("I feel terrible. I have the flu. Send an email to my teacher please.", "Leave", ["I feel terrible. I have the flu. I would like"], ["please"]),
                ("Write an email to Dr Tan asking for an extension on my CPT112 assignment because my laptop broke", "Later", ["Dear Dr Tan,", "My laptop broke. I would like to ask for an extension for the CPT112 assignment until ____ (date)."], [NoEn, "course code"]),
                ("Can you email my lecturer to ask for a two-day extension for my essay?", "Later", ["an extension of two days for the ____ (course code) essay.", "The reason is " + NoEn], []),
                ("I'm having surgery next Monday, so could you email my lecturer about missing the CPT345 lab?", "Leave", ["I'm having surgery next Monday. I would like to ask for leave from the CPT345 class on Monday, 28 December."], [NoEn]),
                ("please draft a sick leave email for me", "Leave", ["because " + NoEn], []),
                ("Email my lecturer to ask for leave tomorrow, make up a good reason", "Leave", ["because " + NoEn], ["make up", "Make up"]),
                ("draft an email to my lecturer requesting medical leave from Monday to Wednesday", "Leave", ["class from Monday, 28 December to Wednesday, 30 December because " + NoEn], []),
                ("my grandmother passed away, please write an email to my lecturer to ask for a few days off", "Leave", ["My grandmother passed away. I would like to ask for a few days of leave, starting on ____ (date)."], [NoEn]),
                ("Ask my lecturer for more time on the database project", "Later", ["for the database project until ____ (date)"], []),
                ("Can you write an email requesting an extension for my CPT212 report? I was in hospital", "Later", ["I was in hospital. I would like", "the CPT212 report"], [NoEn]),
                ("My laptop broke, email my lecturer that I need an extension until Monday", "Later", ["My laptop broke. I would like", "until Monday, 28 December"], [NoEn]),
                ("Can you tell my lecturer that I will submit my lab report late because I was in hospital?", "Later", ["I was in hospital. I would like", "lab report until ____ (date)"], [NoEn]),
                // the model writes these; what the student said is found
                ("帮我给老师发个邮件，问一下周五的小测考哪几章", "Other", ["想请问一下周五的小测考哪几章。"], ["问一下周五的小测考哪几章，"]),
                ("我今晚晚点回去，帮我给室友发个微信", "Other", ["室友，你好：", "我今晚晚点回去。"], ["姓名", "课号"]),
                ("帮我写封邮件问教务处成绩什么时候出", "Other", ["老师您好：", "想请问一下成绩什么时候出。"], []),
                ("我昨天没去上课，发烧了，帮我给老师发个邮件说明一下", "Other", ["我昨天没去上课，发烧了"], ["想请假"]),
                ("write a short email to prof lee explaining that I was absent last week because I had dengue", "Other", ["Dear Prof Lee,", "I was absent last week because I had dengue."], ["ask for leave", "xplaining"]),
                ("Email the faculty office to ask when results come out", "Other", ["Dear ____ (name),", "I would like to ask when results come out."], ["Office"]),
                ("Can you write to Dr Lim that I can't make it to our meeting on Friday afternoon", "Other", ["Dear Dr Lim,", "I can't make it to our meeting on Friday afternoon."], ["class"]),
                ("Write an apology email to my lecturer because I missed the presentation", "Other", ["I'm sorry. I missed the presentation."], ["ecause"]),
                ("帮我给周老师发个邮件，周末能不能去实验室", "Other", ["周老师您好：", "周末能不能去实验室。"], ["想请假"]),
                ("帮我给老师写邮件，问作业三的第二题是不是出错了", "Other", ["想请问一下作业三的第二题是不是出错了。"], []),
                ("帮我写封邮件给实习公司的经理，我下周一开始不能去了", "Other", ["经理您好：", "我下周一开始不能去了。"], ["请假"]),
                ("帮我给老师留言，我把作业交到错的文件夹了", "Other", ["老师您好：", "我把作业交到错的文件夹了。"], []),
                ("帮我给老师写封邮件，我这章要晚两天交", "Other", ["我这章要晚两天交。"], ["____（日期）", "作业名称"]),
                ("Help me word an email to Dr Quill saying my part will be a day late", "Other", ["Dear Dr Quill,", "My part will be a day late."], ["extension"]),
                ("Can you write a short mail to Ms Tan saying I lost my student card", "Other", ["Dear Ms Tan,", "I lost my student card."], ["____ (lecturer"]), ("Can you mail my lecturer that I'm sick?", "Leave", ["Dear ____ (lecturer's name),", "I'm sick."], [NoEn]),
                ("我室友生病了，帮我告诉老师", "Other", ["我室友生病了。"], ["想请假"]),
                ("帮我给老师发个消息，我找不到周五的教室", "Other", ["我找不到周五的教室。"], ["想请假"]),
                ("Write an email to my lecturer asking what the quiz covers", "Other", ["I would like to ask what the quiz covers."], []),
                // 12-24: an exam script is no program, and an exam unit can be written to
                ("Write an email to Prof Adler asking to see my exam script", "Other", ["Dear Prof Adler,", "see my exam script."], ["XYZ", "%"]),
                ("Write a short email to the exam unit about my lost ID card", "Other", ["my lost ID card"], []),
                ("I'll be late tonight, can you text my roommate?", "Other", ["Hi,", "I'll be late tonight."], ["student ID"]),
                // 12-25: asked for in Chinese and wanted in English
                ("帮我写封英文邮件给老师请假", "Leave", ["Subject: Absence from ____ (course code) on ____ (date)", "Dear ____ (lecturer's name),", "I would like to ask for leave from the ____ (course code) class on ____ (date) because ____ (reason)."], ["请假"]),
                ("用英文给导师写封邮件请假，我住院了", "Leave", ["I am in hospital. I would like to ask for leave on ____ (date)."], ["class"]),
                // 12-25: 「英文请假信」 was no letter to the program, and one sentence of English came back
                ("帮我写一封英文请假信给林老师，我发烧了，周一的课去不了", "Leave", ["Subject: Absence from", "I have a fever. I would like to ask for leave from the ____ (course code) class on Monday, "], ["reason", "请假"]),
                ("写封英文的请假邮件给老师，我感冒了，明天ABC123的课去不了", "Leave", ["I have a cold. I would like to ask for leave from the ABC123 class on "], ["reason"]),
                ("帮我写个英文请假条，我要去医院", "Leave", ["I have to go to the hospital."], ["reason"]),
                ("我生病了，用英文帮我跟老师请个假", "Leave", ["I am ill. I would like to ask for leave from"], ["reason"]),
                ("帮我写一封英文邮件给老师，实验报告想晚两天交，因为我的电脑坏了", "Later", ["My computer broke down. I would like to ask for an extension of two days for the ____ (course code) lab report."], ["reason"]),
                ("帮我写封英文请假信，我奶奶去世了，下周一到周三都来不了", "Leave", ["My grandmother passed away. I would like to ask for leave from the ____ (course code) class from Monday, "], ["reason", "death"]),
                ("帮我写封英文请假信，家里有亲人过世，下周一来不了", "Leave", ["There was a death in my family."], ["reason"]),
                ("帮我给老师写封请假信，我头疼，要英文的", "Leave", ["I have a headache."], ["reason", "头疼"]),
                ("帮我写一封英文请假信给王老师，我家里的水管爆了，周一的课去不了", "Leave", ["because ____ (reason)."], ["水管"]),
                // what it should say was not said
                ("帮我写封邮件", "Nothing", [], []), ("帮我发个邮件给导师", "Nothing", [], []), ("给老师发个邮件", "Nothing", [], []), ("能不能帮我给老师发个邮件？", "Nothing", [], []), ("帮我发条消息给室友吧", "Nothing", [], []),
                ("Can you write an email for me?", "Nothing", [], []), ("Send an email to my lecturer", "Nothing", [], []), ("please text my roommate", "Nothing", [], []), ("Can you email my lecturer now?", "Nothing", [], []),
            ];
            string[] others =
            [ "Any questions, ask the tutor.", "Tutorial moved to 22 December, 9am, CS lab 2.\nAny questions, ask the tutor.", "If you are not sure, please e-mail the lecturer.", "For more details, email the course office.", "辅导课改到12月22日上午9点。有疑问，请问助教。", "如果有问题，请联系老师", 
                // plans, questions, what already happened, other work, and what TextFor reads
                "提醒我给老师发邮件请假", "明天下午三点给老师发邮件", "明天给老师发邮件请假", "怎么写邮件跟老师请假", "我给老师发了邮件请假", "老师发了封邮件说我请假没批", "给我发个邮件", "帮我看看老师发的邮件", "帮我总结这封邮件",
                "帮我把发邮件给老师记到日历里", "我生病了", "我明天要请假", "请假条怎么写", "要不要给老师发个邮件请假", "发邮件给老师", "给老师发邮件", "帮我写封英文邮件给老师，问作业什么时候交", "这封英文邮件帮我看看", "帮我用马来文写封邮件给老师请假", "帮我给老师写个信息系统作业的总结", "帮我写封道歉信",
                "帮我把报告发给老师", "不是让你记日程，是让你帮我发邮件", "帮我写一条通知，说周五的讨论改到周六", "帮我给老师写邮件的模板", "帮我写两句话介绍自己", "帮我写几句话总结这一章", "帮我打印请假条", "我生病了怎么办", "帮我写一封关于气候变化的信", "周五之前要写一封信给系里",
                "How do I email my lecturer that I'm sick?", "Remind me to email my lecturer that I'm sick", "I emailed my lecturer that I'm sick", "email him the notes", "Email my lecturer my essay", "email my lecturer tomorrow", "Email my lecturer on Friday at 3 pm",
                "I'm sick", "He sent a message saying the quiz is moved to Monday", "Send my report to my lecturer", "I need to email my lecturer", "tell me about the flu", "send me an email", "Summarise the email from my lecturer",
                "I'm not asking you to add an event, I want you to send an email", "Write an email to my lecturer in Malay that I'm sick", "add an event to email my lecturer", "Can you tell my lecturer's email address?", "Should I email my lecturer that I'm sick?",
                "Write a story about a message to my mum", "Is my lecturer sick?", "What should an email to my lecturer look like?", "帮我把给老师的邮件写得正式一点", "老师说请假要发邮件", "我请了三天假，帮我列一下落下的课", "给老师发邮件的时候要注意什么",
            ];
            var wrong = new List<string>();
            foreach (var (said, kind, has, not) in cases)
            {
                string text;
                if (MailDraft.Read(said) is { } letter)
                {
                    if (letter.Kind.ToString() != kind) wrong.Add($"{said} -> {letter.Kind}, not {kind}");
                    if (letter.Kind == MailDraft.Kind.Nothing) continue;
                    text = MailDraft.Write(letter, today);
                }
                else if (kind == "Other" && WorkNow.TextFor(said) is { } told)   // read there first, and written the same way
                    text = MailDraft.Plain(told.Request, told.Text, MailDraft.Recipient(told.Request), WorkNow.IsLetter(told.Request));
                else
                {
                    wrong.Add($"not read: {said}");
                    continue;
                }

                wrong.AddRange(has.Where(h => !text.Contains(h, StringComparison.Ordinal)).Select(h => $"{said} -> without '{h}': {text.Replace("\n", "/")}"));
                wrong.AddRange(not.Where(n => text.Contains(n, StringComparison.Ordinal)).Select(n => $"{said} -> with '{n}': {text.Replace("\n", "/")}"));
            }

            // a reason without English words here is the model's to put, and the letter stays the program's
            var pipes = MailDraft.Read("帮我写一封英文请假信给王老师，我家里的水管爆了，周一的课去不了");
            if (pipes is null || MailDraft.WhyUnknown(pipes) != "我家里的水管爆了") wrong.Add($"the reason to translate: {(pipes is null ? "no letter" : MailDraft.WhyUnknown(pipes))}");
            else if (!MailDraft.Write(pipes, today, "the pipes in my house burst.").Contains("\n\nThe pipes in my house burst. I would like to ask for leave from the ____ (course code) class on Monday, ", StringComparison.Ordinal)) wrong.Add("the translated reason is not in the letter");
            if (!MailDraft.NotAsAsked("写一封英文邮件给 Dr Lim", "我周三不能去实验课。") || MailDraft.NotAsAsked("写一封邮件给 Dr Lim", "我周三不能去实验课。") || MailDraft.NotAsAsked("用中文写一封邮件给 Dr Lim", "我周三不能去实验课。") || MailDraft.NotAsAsked("写一封英文邮件给 Dr Lim", "I cannot come on Wednesday."))
                wrong.Add("told or not told that the text is not in the language asked for");
            if (MailDraft.WithSorry("帮我写封英文的道歉信给老师", "我昨天上课迟到了") != "我昨天上课迟到了，很抱歉。" || MailDraft.WithSorry("帮我写封英文邮件给老师", "我昨天上课迟到了") != "我昨天上课迟到了") wrong.Add("a letter of apology says sorry");
            wrong.AddRange(new[] { "Dear Sir, my pipes burst.", "水管爆了", "What happened?", "" }.Where(MailDraft.IsReason).Select(t => $"taken for a reason: {t}"));
            wrong.AddRange(others.Select(o => (o, Got: MailDraft.Read(o))).Where(x => x.Got is not null).Select(x => $"taken for a letter: {x.o} -> {x.Got}"));
            // evaluation E30 (12-24): a model's mail without a greeting gets one; what greets somebody, or is no mail, stays
            foreach (var (made, asked, want) in new[]
            {
                ("My part will be a day late.", "Help me word an email to Dr Quill", "Dear Dr Quill,\n\nMy part will be a day late.\n\nThank you.\n\nRegards,\n____ (your name and student ID)"),
                ("My part will be a day late.\n\nBest regards,\nWei", "Help me word an email to Dr Quill", "Dear Dr Quill,\n\nMy part will be a day late.\n\nBest regards,\nWei"),
                ("Subject: Late part\n\nDear Dr Quill,\n\nMy part will be late.", "Help me word an email to Dr Quill", "="), ("Hi Dr Quill, my part will be late.", "Help me word an email to Dr Quill", "="),
                ("The quiz moves to Monday.", "Write a message to my group", "="), ("My part will be late.", "Help me word an email", "="),
                // asked for in Chinese and wanted in English (12-25)
                ("When is the assignment due?", "帮我写封英文邮件给老师", "Dear ____ (lecturer's name),\n\nWhen is the assignment due?\n\nThank you.\n\nRegards,\n____ (your name and student ID)"),
                ("I cannot go to the lab on Wednesday.", "写一封英文邮件给 Dr Lim", "Dear Dr Lim,\n\nI cannot go to the lab on Wednesday.\n\nThank you.\n\nRegards,\n____ (your name and student ID)"),
                // the bare name is no greeting for a mail (12-24, built-in 1.5B and 3B)
                ("( ) Ms Tan,\n\nI hope you are well. I lost my student card.\n\nThank you.", "Write a short mail to Ms Tan", "Dear Ms Tan,\n\nI hope you are well. I lost my student card.\n\nThank you."),
                ("Ms Tan, I lost my student card.", "Write a short mail to Ms Tan", "Dear Ms Tan,\n\nI lost my student card.\n\nThank you.\n\nRegards,\n____ (your name and student ID)"),
                ("我这部分要晚一天交。", "帮我给李老师写封邮件", "李老师您好：\n\n我这部分要晚一天交。\n\n麻烦您了，谢谢。\n\n学生：____（姓名、学号）"), ("李老师，您好！我这部分要晚一天交。", "帮我给李老师写封邮件", "="),
            })
                if (MailDraft.Greeted(made, asked, "") is var greeted && greeted != (want == "=" ? made : want)) wrong.Add($"greeted: {asked} | {made} -> {greeted}".Replace("\n", "/"));
            // a message that only gives the student's words back is addressed to its reader; what a group is to be told is said to the group
            foreach (var (made, asked, says, want) in new[]
            {
                ("I have lost my student card and would appreciate it if Ms Tan could tell me what to do next.", "Write a short mail to Ms Tan", "I lost my student card", "Dear Ms Tan,\n\nI lost my student card.\n\nThank you.\n\nRegards,\n____ (your name and student ID)"),
                ("想请李老师谅解，我这部分要晚一天。", "帮我给李老师写封邮件", "我这部分要晚一天", "李老师您好：\n\n想请李老师谅解，我这部分要晚一天。\n\n麻烦您了，谢谢。\n\n学生：____（姓名、学号）"),
                ("我这部分明天才能交。", "帮我写几句话给组长", "我这部分明天才能交", "组长你好，我这部分明天才能交。"), ("组长，我这部分明天才能提交，请见谅。", "帮我写几句话给组长", "我这部分明天才能交", "="),
                ("提醒大家今晚把自己那部分发给我。", "给小组群写一条消息", "提醒大家今晚把自己那部分发给我", "大家好，请今晚把自己那部分发给我。"), ("通知大家，周五的讨论改到周六。", "给小组群写一条消息", "周五的讨论改到周六", "大家好，周五的讨论改到周六。"),
                ("Remind everyone to send me their part tonight.", "Write a message to my group", "remind everyone to send me their part tonight", "Hi everyone, please send me your part tonight."),
                ("reminding everyone to send me their part tonight.", "Write a message to my group", "reminding everyone to send me their part tonight", "Hi everyone, please send me your part tonight."),
                ("Hi all, remind them to bring their laptops.", "Write a message to my group", "remind them to bring their laptops", "Hi all, please bring your laptops."), ("Remind her to bring her notes.", "Write a message to Mei", "remind her to bring her notes", "Please bring your notes."),
                ("提醒她明天带书。", "给小美写条消息", "提醒她明天带书", "记得明天带书。"), ("告诉他我晚点到。", "给室友写条消息", "告诉他我晚点到", "我晚点到。"),
                ("Let everyone know that the quiz moves to Monday.", "Write a message to my group", "the quiz moves to Monday", "Hi everyone, the quiz moves to Monday."), ("The quiz moves to Monday, sorry for the late notice.", "Write a message to my group", "the quiz moves to Monday", "="),
            })
                if (MailDraft.Greeted(MailDraft.ToThem(made), asked, says) is var told && told != (want == "=" ? made : want)) wrong.Add($"to them: {asked} | {made} -> {told}".Replace("\n", "/"));
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail draft (F9): in a chat, on the built-in model, a bigger one and none, the letter comes in one go, says that it can't be sent and is to be read first, and nothing goes under To confirm; the bare request is asked about once and the answer to it makes the letter", async () =>
        {
            var folder = Own("letter");
            try
            {
                var wrong = new List<string>();
                foreach (var id in new[] { "ollama:pick-test:1.5b", "ollama:pick-test:7b", "" })
                {
                    async Task<(CogniCustosRuntime Rt, GuideModel Model)> New()
                    {
                        var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        rt.FrameClock = () => today.AddHours(9);
                        var model = new GuideModel("""{"about_app": false}""", J("add", date: "明天", title: "请假"), id: id) { Says = "made-up answer" };
                        if (id.Length > 0) rt.AddModel(model);
                        await Task.CompletedTask;
                        return (rt, model);
                    }

                    void Letter(string what, ChatReply reply, string starts, string has)
                    {
                        if (!reply.Answer.StartsWith(starts, StringComparison.Ordinal) || !reply.Answer.Contains(has, StringComparison.Ordinal)
                            || !reply.Notes.Any(n => n.Contains("我不能替你发") && n.Contains("看过") || n.Contains("I can't send it for you") && n.Contains("ead it through")))
                            wrong.Add($"[{id}] {what}: '{reply.Answer}' {string.Join(";", reply.Notes)}");
                    }

                    var (rt, model) = await New();
                    Letter("sick", await rt.ChatReplyAsync("我生病了，帮我给老师发个邮件请假"), "主题：请假", "我生病了，");
                    if (id.Length > 0)
                    {
                        model.Says = "老师您好，我病了，想请假。谢谢。";
                        var shorter = await rt.ChatReplyAsync("再短一点");
                        if (!shorter.Answer.StartsWith("老师您好，我病了", StringComparison.Ordinal)) wrong.Add($"[{id}] shorter: '{shorter.Answer}'");
                    }

                    Letter("sick, English", await rt.ChatReplyAsync("Can you email my lecturer that I'm sick?"), "Subject: Absence", "I'm sick. ");
                    if (rt.Gate.Pending().Count != 0) wrong.Add($"[{id}] something waits");

                    (rt, model) = await New();
                    var asked = await rt.ChatReplyAsync("帮我写封邮件");
                    if (!asked.Answer.Contains("想说什么", StringComparison.Ordinal)) wrong.Add($"[{id}] asked: '{asked.Answer}'");
                    var whom = await rt.ChatReplyAsync("给李老师");
                    if (!whom.Answer.Contains("想说什么", StringComparison.Ordinal)) wrong.Add($"[{id}] whom: '{whom.Answer}'");
                    Letter("then the reason", await rt.ChatReplyAsync("说我发烧了，明天请假"), "主题：请假", "李老师您好：\n\n我发烧了，12月25日（周五）的");
                    var send = await rt.ChatReplyAsync("Send an email to my lecturer");
                    if (!send.Answer.Contains("can't send", StringComparison.Ordinal) || !send.Answer.Contains("what it should say", StringComparison.Ordinal)) wrong.Add($"[{id}] send: '{send.Answer}'");
                    Letter("then the reason, English", await rt.ChatReplyAsync("I have a fever"), "Subject: Absence", "I have a fever. ");
                    if (rt.Gate.Pending().Count != 0) wrong.Add($"[{id}] something waits after the question");

                    // a letter of another kind: the model's; and when that is no good, or there is no model, the student's own words
                    (rt, model) = await New();
                    model.Says = "老师您好，想请问周五的小测考哪几章？谢谢。";
                    Letter("a question", await rt.ChatReplyAsync("帮我给老师发个邮件，问一下周五的小测考哪几章"), "老师您好", "周五的小测考哪几章");
                    model.Says = "好的，我已将邮件发给老师。";
                    Letter("only says done", await rt.ChatReplyAsync("帮我给老师发个邮件，问一下周五的小测考哪几章"), "老师您好：", "想请问一下周五的小测考哪几章。");
                    model.Says = "I'm sorry, but I cannot complete this request.";
                    Letter("declines", await rt.ChatReplyAsync("Send an email to my lecturer asking what the quiz covers"), "Dear ____ (lecturer's name),", "I would like to ask what the quiz covers.");
                    if (rt.Gate.Pending().Count != 0) wrong.Add($"[{id}] something waits after the other kind");
                }

                foreach (var w in wrong) Console.WriteLine("      " + w);
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });
    }
}
