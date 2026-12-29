using System.Text.Json;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// 12-24: eighteen pictures as students send them (chats, a lock screen, a mail, a course site, photos of a circular, a poster, an examination slip,
/// a whiteboard …), read by the reader that ships with the program: tests/real-pictures.json holds its words and what each picture should give.
/// </summary>
internal static partial class Program
{
    private sealed record PictureWant(string Title, string Date, string Start, string End, string Place, string Kind);

    private static IEnumerable<PictureWant> Wants(JsonElement list) => list.EnumerateArray().Select(e =>
    {
        string S(string n) => e.TryGetProperty(n, out var v) ? v.GetString() ?? "" : "";
        return new PictureWant(S("title"), S("date"), S("start"), S("end"), S("place"), S("kind"));
    });

    /// <summary>The same thing said with some of the same words: one word of three letters or two characters is in both.</summary>
    private static bool ShareWords(string a, string b)
    {
        static HashSet<string> Words(string s) => [.. System.Text.RegularExpressions.Regex.Matches(s.ToLowerInvariant(), @"[a-z]{3,}|[a-z]*\d+[a-z]*").Select(m => m.Value),
            .. System.Text.RegularExpressions.Regex.Matches(s, @"[\u4e00-\u9fff]+").SelectMany(m => Enumerable.Range(0, Math.Max(0, m.Value.Length - 1)).Select(i => m.Value.Substring(i, 2)))];
        return a.Length == 0 || b.Length == 0 || Words(a).Overlaps(Words(b));
    }

    /// <summary>One rule at a time, on short texts: "MM-dd HH:mm title @place" for every item, "| MM-dd title" for those with only a day.</summary>
    private static async Task PictureLineChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N"));
        var today = new DateTime(2026, 12, 23);   // a Wednesday
        static string Said(ImageEventScan s) => string.Join("; ", s.All.Select(c => $"{c.Date:MM-dd} {c.Start}{(c.EndAssumed ? "" : "-" + c.End)} {c.Title}{(c.Place is { Length: > 0 } p ? " @" + p : "")}")
            .Concat(s.Undated.Select(c => $"| {c.Date:MM-dd} {c.Title}")));
        foreach (var (name, text, want) in new[]
        {
            ("a sentence broken by the width of a bubble", "The project demo has been set for\nMonday, 4 January 2027, 2:30 PM in\nMeeting Room 3. Bring your laptop.", "01-04 14:30 project demo @Meeting Room 3"),
            ("a time broken before its PM", "Group meeting on Thu 24 Dec, 4:00\nPM - 6:00 PM in Room 5.12", "12-24 16:00-18:00 Group meeting @Room 5.12"),
            ("two items under each other stay two", "12月28日 14:00 数据库小组讨论\n12月29日 16:00 毕业设计例会", "12-28 14:00 数据库小组讨论; 12-29 16:00 毕业设计例会"),
            ("a later message corrects the hour", "Miro\nProgress presentation on 29 Dec, 2.30pm\n10:11\nPip\nok\n10:13\nMiro\nsorry it's 3.30pm, not 2.30\n11:47", "12-29 15:30 Progress presentation"),
            ("a later message corrects the hour, in Chinese", "阿Zen\n周五下午三点小组讨论\nMomo\n收到\n阿Zen\n说错了，是下午四点，不是三点\nMomo\n好的", "12-25 16:00 小组讨论"),
            ("another hour that is not this one stays", "Miro\nQuiz 2 on 29 Dec, 2.30pm\n10:11\nPip\nthe bus is at 5pm, not 4\n10:13\nMiro\nok\n10:14", "12-29 14:30 Quiz 2"),
            ("tomorrow under yesterday's messages is today", "昨天22:17\n班长\n@所有人明天晚上七点半，三教204开班会，都要到\n橘子\n收到\n班长\n别迟到\n橘子\n好", "12-23 19:30 开班会 @三教204"),
            ("the clocks of the messages are no hour", "Kelas ganti: Selasa 29/12, 8.30 malam, online\n8:12 PG\n~ Kiki\nBaik Dr 8:14 PG\n~ Awang\nnoted 8:17 PG", "12-29 20:30 Kelas ganti @线上"),
            ("a class that is off is not offered beside the one that is on", "Kelas esok 24/12 pukul 9 pagi DIBATALKAN\nKelas ganti: Selasa 29/12, 8.30 malam", "12-29 20:30 Kelas ganti"),
            ("the clock of the lock screen and of the notifications", "Wednesday, 23 December\n7:42\nRoom booking confirmed 3m ago\nDiscussion Room L2-05, Thu 24 Dec, 4:00\nPM - 6:00 PM.\nMum 22m ago\nCall me tonight ya\nWeather 6:00 AM\nRain expected", "12-24 16:00-18:00 Room booking confirmed @Discussion Room L2-05; | 12-23 Call me tonight ya"),
            ("a mail that quotes the old one", "Dear all,\nTest 2 has been moved from\nMonday, 28 December 2026, 10.00 am to\nTuesday, 5 January 2027, 2.00 pm - 3.30 pm.\nOn Mon, 14 Dec 2026 at 9:02 AM, Dr Quill wrote:\nTest 2 will be held on Monday, 28 December 2026,\n10.00 am - 11.30 am at DK 4.", "01-05 14:00-15:30 Test 2"),
            ("日 read as a nought", "交报告\n12月300（周三）下午5点", "12-30 17:00 交报告"),
            ("a printed range with a long dash", "停水通知\n停水时间：12月26日（星期六）\n8:30—17:00", "12-26 08:30-17:00 停水"),
            ("a numbered list of events keeps each its name and place", "活动预告\n01 桌游之夜\n时间12月27日（周日）18:30\n地点学生活动中心201\n02 草坪电影\n时间12月28日（周一）19:30\n地点图书馆前草坪", "12-27 18:30 桌游之夜 @学生活动中心201; 12-28 19:30 草坪电影 @图书馆前草坪"),
            ("a poster with its day and its hour apart", "SAT\n16.01\n2027\nCAMPUS\nBAND\nNITE\n20 food stalls\ntickets RM 12, doors 7.30m till late PM", "01-16 19:30 CAMPUS BAND NITE"),
            ("an item of today at the top of a cut-out notice is no screen clock", "12月23日 15:00\n数据库小组讨论\n三教204", "12-23 15:00 数据库小组讨论 @三教204"),
            ("a message with a round hour keeps it beside the clocks of the bubbles", "Orin\n明天小组讨论 14:00\n11:42\nPip\nok 11:43\nOrin\n别迟到 11:47", "12-24 14:00 小组讨论"),
            ("tomorrow under an old message's date counts from it", "12月21日 14:33\n阿Zen\n明天下午三点小组讨论\nMomo\n好\n12月22日 20:16\n阿Zen\n周五下午四点小测\nMomo\n收到", "12-25 16:00 小测"),
            ("who comes late loses the right to sit an examination: that one is not off", "12月28日 9:00 高数考试，迟到取消考试资格\n12月29日 14:00 英语考试", "12-28 09:00 高数考试; 12-29 14:00 英语考试"),
            ("a talk with a comma and a question in its name", "讲座：人工智能，机遇与挑战\n12月28日 19:00\n地点：报告厅", "12-28 19:00 讲座：人工智能, 机遇与挑战 @报告厅"),
            ("the 12 o'clock of tonight is the next day's midnight", "跨年直播\n今晚12点 操场集合", "12-24 00:00 跨年直播 @操场"),
            ("what is to be handed in by the 12 o'clock of tonight is due tonight", "数据结构作业\n今晚12点前提交", "12-23 23:59 数据结构作业"),
            ("12 at noon stays", "12月28日中午12点 聚餐", "12-28 12:00 聚餐"),
            ("tonight at 12 in English", "NEW YEAR COUNTDOWN\nTonight at 12 midnight, Main Hall A", "12-24 00:00 NEW YEAR COUNTDOWN @Main Hall A"),
            ("a day with a dot in a Chinese notice", "【通知】本周五（12.25）下午3点在三教204开班会，请准时参加。", "12-25 15:00 开班会 @三教204"),
            ("labels for the time and the place of an examination", "高等数学（上）期末考试\n考试时间：2027年1月4日（周一）9:00—11:00\n考试地点：主校区体育馆", "01-04 09:00-11:00 高等数学（上）期末考试 @主校区体育馆"),
            ("a short message with the thing, the day, the hour and the room", "Reminder: quiz 2 tomorrow 10am, DK1", "12-24 10:00 quiz 2 @DK1"),
            ("a question in a chat ends in no 见", "那 this Friday 3pm library 见?", "12-25 15:00 library"),
            ("a place with no colon after its label", "同学们，明天上午9点实验课，地点Lab 3", "12-24 09:00 实验课 @Lab 3"),
            ("a whiteboard with each name above its day", "SEPruject时向表\nStudent\n立 report\n12月300（周三）5pm前 takes\nDemo a Lab 2 m\n1月120（周二）10:00 Course\n每组15min!不要迎到\nh 3~4", "12-30 17:00 立 report; 01-12 10:00 Demo @Lab 2"),
            ("names under their days stay under them", "本周活动\n12月28日（周一）14:00\n摄影讲座\n12月30日（周三）17:00\n作业答疑", "12-28 14:00 摄影讲座; 12-30 17:00 作业答疑"),
            ("a decimal beside no weekday is no date", "CPU usage 16.01\nmemory 7.30 GB", ""),
            ("a week's table gives no item", "12月 周一 周二 周三 周四 周五\n28 29 30 31 1\n1 数据结构 概率论\n08:00 08:45\n14:00 14:45", ""),
            ("a course code that stands below belongs to what is below", "When Thu 7 Jan 2027, 3pm - 3:45pm\nWhat supervision meeting\nYour day\nlunch\nABC205 Tutorial", "01-07 15:00-15:45 supervision meeting"),
            ("yesterday's lock screen: its clock is no item, and what it says of tomorrow is today", "中国移动 5G\n12:08 12月22日周二\n校园通·3分钟前\n体测补测安排在12月28日(周一)14:00-16:00，北操场集合\n室友群·上午9:47\n今晚七点吃火锅不?\n班长·上午10:12\n明天下午三点小组讨论", "12-28 14:00-16:00 体测补测 @北操场; 12-23 15:00 小组讨论"),
            ("the lock screen of the day before, in English, the day over the clock", "Tuesday, 22 December\n7:42\nRoom booking confirmed 3m ago\nDiscussion Room L2-05, Thu 24 Dec, 4:00\nPM - 6:00 PM.\nMum 22m ago\nCall me tonight ya\nPip 1h ago\nGroup meeting tomorrow at 10:30 am", "12-24 16:00-18:00 Room booking confirmed @Discussion Room L2-05; 12-23 10:30 Group meeting"),
            ("a chat's day row under the phone's bar still says when its messages were sent", "9:41 5G\n阿Zen\n12月21日 14:33\n明天下午三点小组讨论\nMomo\n好\n12月22日 20:16\n阿Zen\n周五下午四点小测\nMomo\n收到", "12-25 16:00 小测"),
            ("an item of yesterday with its clock first at a round minute is no screen", "15:00 12月22日\n数据库小组讨论\n12月28日 14:00\n毕业设计例会", "12-28 14:00 毕业设计例会"),
            ("the taskbar of a computer, yesterday", "Course announcement\nQuiz 2\nMonday 28 December 2026, 10:00 am\nDK1\nBring your student card.\nOpen the course page\n15:24\n2026/12/22", "12-28 10:00 Quiz 2 @DK1"),
            ("a day with no hour beside an item with one", "Briefing on 6 January 2027, 9:00 am\nThe form must reach the office by 15 January 2027.", "01-06 09:00 Briefing; | 01-15 The form"),
        })
            await Check("picture lines: " + name, () =>
            {
                var was = PromptLanguage.Code;
                PromptLanguage.Set("zh");
                var got = Said(Answered(ImageEvents.Find(text, today)));
                PromptLanguage.Set(was);
                if (got != want) Console.WriteLine($"      got  {got}\n      want {want}\n      from {string.Join(" ‖ ", PictureLines.Parts(text, today).Select(p => $"[{p.Day:MM-dd}] {p.Text.Replace("\n", "⏎")}"))}");
                return Task.FromResult(got == want);
            });

        // the same for a text that was pasted
        foreach (var (name, text, want) in new[]
        {
            ("a PDF's broken lines, and the new hall of a moved examination", "ABC UNIVERSITY - FACULTY OF COMPUTER SCIENCE\nRe: Change of examination venue\nPlease be informed that the final examination for ABC123 Introduction to\nData Systems on Monday, 4 January 2027, 2.15 pm to 5.15 pm has been moved\nfrom Exam Hall B to Exam Hall C.\nStudents must be seated 15 minutes before the paper starts.", "01-04 14:15-17:15 ABC123 final examination for Introduction to Data Systems @Exam Hall C"),
            ("a chat exported by WhatsApp: the clocks of the messages are none, the later message corrects the hour", "[10:11, 23/12/2026] Miro: Progress presentation is on Tue 29 Dec, 2.30pm, Meeting Room 3\n[10:13, 23/12/2026] Pip: ok\n[11:47, 23/12/2026] Miro: sorry it's 3.30pm, not 2.30", "12-29 15:30 Progress presentation @Meeting Room 3"),
            ("a chat file of WhatsApp: tomorrow counts from the day of its message", "21/12/2026, 10:11 - Miro: quiz tomorrow 9am\n22/12/2026, 18:02 - Pip: group discussion tomorrow 4pm at the library\n22/12/2026, 18:05 - Miro: ok", "12-23 16:00 group discussion @library"),
            ("a chat copied from WeChat: the thing alone is the name", "班长:\n@所有人 12月25日晚上七点半，三教204开班会，评奖学金的事，都要到，有事找我请假\n\n橘子:\n收到", "12-25 19:30 开班会 @三教204"),
            ("a class that is off beside its replacement", "ABC205 class on Thursday 24 December, 9 am is cancelled. The replacement class is on Tuesday, 29 December, 8.30 pm, online via Webex.", "12-29 20:30 ABC205 replacement class @线上（Webex）"),
            ("three items under one heading are named by their own words", "期末安排：\n1、12月28日（周一）14:00-16:00 体测补测，北操场\n2、12月30日（周三）17:00前 交实验报告\n3、1月5日（周二）18:30 摄影分享会，艺术楼B107", "12-28 14:00-16:00 体测补测 @北操场; 12-30 17:00 交实验报告; 01-05 18:30 摄影分享会 @艺术楼B107"),
            ("labels in Malay", "TAKLIMAT LATIHAN INDUSTRI\nTarikh: 6 Januari 2027 (Rabu)\nMasa: 9.00 pagi - 12.00 tengah hari\nTempat: Dewan Kuliah A, Aras 1", "01-06 09:00-12:00 TAKLIMAT LATIHAN INDUSTRI @Dewan Kuliah A, Aras 1"),
            ("a hand-in tonight at 12", "数据结构作业今晚12点前交到 Moodle，逾期不收。", "12-23 23:59 数据结构作业"),
            ("something that begins tonight at 12", "跨年直播今晚12点在操场，大家早点来占位。", "12-24 00:00 跨年直播 @操场"),
            ("a weekday alone on its line is a day, not the writer of a message", "周四：\n上午九点 小组讨论\n周五：\n下午三点 实验报告讲评", "12-24 09:00 小组讨论; 12-25 15:00 实验报告讲评"),
            // F19 (real window, 12-24): a notice that says several things; the first two are what was sent to the program, the others were made up beside them
            ("a class off, its replacement and an exercise", "Hi all,\nThe ABC123 tutorial on Thursday 31 Dec is cancelled. The replacement is on Saturday 2 Jan, 10am to 12pm, in Lab 3.\nPlease also hand in Exercise 4 by 5 Jan, 5pm.\nThanks, Dr Tan", "01-02 10:00-12:00 ABC123 tutorial @Lab 3; 01-05 17:00 ABC123 Exercise 4"),
            ("a class off, its new day and an exercise, in Chinese", "各位同学：\nABC123 本周四（12月31日）的辅导课取消，改到 1月2日（周六）上午10点到12点，地点实验室三。\n另外，练习四请在 1月5日下午5点前交。\n陈老师", "01-02 10:00-12:00 ABC123 辅导课 @实验室三; 01-05 17:00 ABC123 练习四"),
            ("a lecture that will not be held and one instead", "Dear students,\nThis week's CMT221 lecture (Fri 8 Jan) will not be held. We will meet instead on Monday 11 Jan, 3pm to 5pm, Lecture Hall 2.\nAssignment 2 is now due on 13 Jan at 11:59pm.\nRegards,\nDr Lim", "01-11 15:00-17:00 CMT221 lecture @Lecture Hall 2; 01-13 23:59 CMT221 Assignment 2"),
            ("another hall and a report", "Hi everyone, the venue for the STA110 midterm on Thursday 7 January, 9am - 11am has been changed from DK A to Exam Hall C. Please bring your student card. Don't forget to submit the lab report before Friday 8 January, 6pm.", "01-07 09:00-11:00 STA110 midterm @Exam Hall C; 01-08 18:00 STA110 lab report"),
            ("no tutorial, a make-up session and a problem set", "There will be no MAT101 tutorial on Wednesday 30 Dec. A make-up session will take place on Sunday 3 Jan from 2pm to 4pm in Room B12. Problem Set 5 should be handed in by Monday 4 Jan, 12 noon.", "01-03 14:00-16:00 MAT101 make-up session @Room B12; 01-04 12:00 MAT101 Problem Set 5"),
            ("a class missed for a holiday, made up, in one sentence", "同学们好：\n原定本周五（1月1日）的 CMT221 数据结构课因放假停上一次，补课时间是 1月3日（周日）下午2点到4点，在第二教学楼305。\n实验报告二请于1月6日晚上8点前交到学习平台。", "01-03 14:00-16:00 CMT221 数据结构课 @第二教学楼305; 01-06 20:00 CMT221 实验报告二"),
            ("the time stays, the room changes, and a draft", "通知：STA110 期中测验时间不变，还是1月7日（周四）上午9点到11点，教室由主楼201改为主楼305。\n小组作业一的初稿请在1月8日中午12点前发给助教。", "01-07 09:00-11:00 STA110 期中测验 @主楼305; 01-08 12:00 STA110 小组作业一的初稿"),
            ("off, the new day in a sentence of its own, and a chapter", "MAT101 习题课通知\n12月30日（周三）的习题课取消。\n改到1月4日（周一）晚上7点到9点，地点还是实验室二。\n练习册第五章记得在1月5日上午10点前交。", "01-04 19:00-21:00 MAT101 习题课 @实验室二; 01-05 10:00 MAT101 练习册第五章"),
            ("only something to hand in, the thing behind the day", "请各位同学于1月5日下午5点前提交课程论文初稿。\n1月8日（周五）上午10点在三教204开班会。", "01-05 17:00 课程论文初稿; 01-08 10:00 开班会 @三教204"),
            ("a hand-in named by the heading above it keeps that name", "CMT221 Assignment 2\nPlease submit your assignment by 5 Jan 2027, 5pm.\nQuiz 3: 8 Jan 2027, 10am, DK1", "01-05 17:00 CMT221 Assignment 2; 01-08 10:00 CMT221 Quiz 3 @DK1"),
            ("lines the writer broke stay lines", "周五下午三点 小组讨论\n图书馆二楼\n记得带电脑", "12-25 15:00 小组讨论 @图书馆二楼"),
        })
            await Check("picture lines, pasted: " + name, () =>
            {
                var was = PromptLanguage.Code;
                PromptLanguage.Set("zh");
                var got = Said(ImageEvents.Find(text, today, "text"));
                PromptLanguage.Set(was);
                if (got != want) Console.WriteLine($"      got  {got}\n      want {want}\n      from {string.Join(" ‖ ", (PictureLines.PastedParts(text, today) ?? []).Select(p => $"[{p.Day:MM-dd}] {p.Text.Replace("\n", "⏎")}"))}");
                return Task.FromResult(got == want);
            });

        // real window 12-24: "里面的活动帮我都加进日历" after four items was asked "which one"
        foreach (var (said, after, want) in new[]
        {
            ("里面的活动帮我都加进日历", false, 4), ("里面的活动帮我都加进日历", true, 4), ("add all the events in the picture", false, 4), ("把考试都加进日历", false, 2), ("把考试都加进日历", true, 2),
            ("add all the exams", true, 2), ("三个考试都加上", true, 0), ("我都要考试了", true, 0),
        })
            await Check($"picture lines: '{said}' {(after ? "after the listing" : "with the picture")} puts {want} of four under To confirm", async () =>
            {
                var was = PromptLanguage.Code;
                try
                {
                    PromptLanguage.Set("zh");
                    string On(int days) => DateTime.Today.AddDays(days) is var d ? $"{d.Month}月{d.Day}日" : "";
                    var rt = CogniCustosRuntime.Create(Own("four"));
                    rt.ClassifyByModel = false;
                    rt.Vision = new FakeVision($"{On(5)} 14:00 高等数学考试\n{On(6)} 9:00 数据结构考试\n{On(7)} 16:00 毕业设计例会\n{On(8)} 19:00 摄影讲座");
                    var picture = await rt.ReadImageAsync(TinyPng);
                    var reply = await rt.ChatReplyWithImageAsync(after ? "把这张图里的安排加进日历" : said, picture);
                    if (after) reply = await rt.ChatReplyAsync(said);
                    Console.WriteLine($"      {reply.Answer.Replace("\n", "⏎")}");
                    return rt.Gate.Pending().Count == want;
                }
                finally
                {
                    PromptLanguage.Set(was);
                }
            });

        await Check("picture lines: a week's timetable is said to be one, and nothing is put under To confirm", async () =>
        {
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(Own("week-table"));
                rt.ClassifyByModel = false;
                rt.Vision = new FakeVision("第17周\n12月 周一 周二 周三 周四 周五\n28 29 30 31 1\n1 数据结构 概率论\n08:00 08:45 @东2-302\n14:00 14:45 计算机网络实验\n19:00 19:45 形势与政策");
                var picture = await rt.ReadImageAsync(TinyPng);
                var asked = await rt.ChatReplyWithImageAsync("把这张图里的安排加进日历", picture);
                var question = await rt.ChatReplyWithImageAsync("这张图里周一有什么课？", picture);
                Console.WriteLine($"      {asked.Answer.Replace("\n", "⏎")} | {question.Answer.Replace("\n", "⏎")}");
                return asked.Answer.Contains("一周的课表") && !question.Answer.Contains("不能整张放进日历") && rt.Gate.Pending().Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
            }
        });

        foreach (var (said, notice, want) in new[]
        {
            ("Add these to my calendar please:", "Hi all,\nThe ABC123 tutorial on Thursday 31 Dec is cancelled. The replacement is on Saturday 2 Jan, 10am to 12pm, in Lab 3.\nPlease also hand in Exercise 4 by 5 Jan, 5pm.\nThanks, Dr Tan", "ABC123 tutorial|ABC123 Exercise 4"),
            ("帮我把下面的放进日历：", "各位同学：\nABC123 本周四（12月31日）的辅导课取消，改到 1月2日（周六）上午10点到12点，地点实验室三。\n另外，练习四请在 1月5日下午5点前交。\n陈老师", "ABC123 辅导课|ABC123 练习四"),
        })
            await Check($"picture lines, pasted: '{said}' puts both items of the notice under To confirm, each with its own name (F19)", async () =>
            {
                var was = PromptLanguage.Code;
                try
                {
                    PromptLanguage.Set("zh");
                    var rt = CogniCustosRuntime.Create(Own("notice"));
                    rt.ClassifyByModel = false;
                    rt.FrameClock = () => new DateTime(2026, 12, 23, 10, 0, 0);
                    var reply = await rt.ChatReplyAsync(said + "\n\n" + notice);
                    var titles = rt.Gate.Pending().Select(p => JsonDocument.Parse(p.Changes[0].Payload!).RootElement.GetProperty("title").GetString()!).ToList();
                    Console.WriteLine($"      [{string.Join(" | ", titles)}] {reply.Answer.Replace("\n", "⏎")}");
                    return titles.Count == 2 && want.Split('|').All(titles.Contains);
                }
                finally
                {
                    PromptLanguage.Set(was);
                }
            });

        // F19 with design 48, 4-4: the class of the 31st is in the calendar already, so it is moved and nothing is added beside it; the exercise is new
        const string MovedEn = "Hi all,\nThe ABC123 tutorial on Thursday 31 Dec is cancelled. The replacement is on Saturday 2 Jan, 10am to 12pm, in Lab 3.\nPlease also hand in Exercise 4 by 5 Jan, 5pm.\nThanks, Dr Tan";
        const string MovedZh = "各位同学：\nABC123 本周四（12月31日）的辅导课取消，改到 1月2日（周六）上午10点到12点，地点实验室三。\n另外，练习四请在 1月5日下午5点前交。\n陈老师";
        foreach (var (what, message, entry, cards, offered) in new[]
        {
            ("asked, English", "Add these to my calendar please:\n\n" + MovedEn, "ABC123 Tutorial", "schedule.update 2027-01-02 10:00-12:00 Lab 3|tasks.add ABC123 Exercise 4", false),
            ("asked, Chinese", "帮我把下面的放进日历：\n\n" + MovedZh, "ABC123 辅导课", "schedule.update 2027-01-02 10:00-12:00 实验室三|tasks.add ABC123 练习四", false),
            ("asked, one sentence for the holiday", "把下面的都加进日历：\n\n同学们好：\n原定本周五（1月1日）的 CMT221 数据结构课因放假停上一次，补课时间是 1月3日（周日）下午2点到4点，在第二教学楼305。\n实验报告二请于1月6日晚上8点前交到学习平台。", "CMT221 数据结构课", "schedule.update 2027-01-03 14:00-16:00 第二教学楼305|tasks.add CMT221 实验报告二", false),
            ("asked, will not be held", "Please put everything below in my calendar:\n\nDear students,\nThis week's CMT221 lecture (Fri 8 Jan) will not be held. We will meet instead on Monday 11 Jan, 3pm to 5pm, Lecture Hall 2.\nAssignment 2 is now due on 13 Jan at 11:59pm.\nRegards,\nDr Lim", "CMT221 Lecture", "schedule.update 2027-01-11 15:00-17:00 Lecture Hall 2|tasks.add CMT221 Assignment 2", false),
        })
            await Check($"picture lines, pasted, 4-4: {what}: the class that is in the calendar gets a change, the hand-in is new", async () =>
            {
                var was = PromptLanguage.Code;
                try
                {
                    PromptLanguage.Set("zh");
                    var rt = CogniCustosRuntime.Create(Own("notice-moved"));
                    rt.ClassifyByModel = false;
                    rt.FrameClock = () => new DateTime(2026, 12, 23, 10, 0, 0);
                    var day = entry.Contains("CMT221 L") ? "2027-01-08" : entry.Contains("CMT221") ? "2027-01-01" : "2026-12-31";
                    await rt.Schedule.AddAsync(day, "14:00", "16:00", entry, null);
                    var reply = await rt.ChatReplyAsync(message);
                    var got = rt.Gate.Pending().SelectMany(p => p.Changes).Select(c => (c.Target, At: JsonDocument.Parse(c.Payload!).RootElement)).Select(c =>
                        c.Target + " " + (c.Target == "schedule.update" ? $"{Of(c.At, "date")} {Of(c.At, "start")}-{Of(c.At, "end")} {Of(c.At, "place")}" : Of(c.At, "title"))).ToList();
                    Console.WriteLine($"      [{string.Join(" | ", got)}] {reply.Answer.Replace("\n", "⏎")}");
                    return offered == reply.Answer.Contains("要加吗") && got.Order(StringComparer.Ordinal).SequenceEqual(cards.Split('|').Order(StringComparer.Ordinal));
                }
                finally
                {
                    PromptLanguage.Set(was);
                }

                static string Of(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.ToString() : "";
            });

        foreach (var (kind, dayOnly) in new[] { ("text", false), ("image", false), ("text", true), ("image", true) })
            await Check($"picture lines: a class that is called off is said as such and never put under To confirm ({kind}{(dayOnly ? ", no hour" : "")})", async () =>
            {
                var folder = Own("off-" + kind);
                var was = PromptLanguage.Code;
                try
                {
                    PromptLanguage.Set("zh");
                    var day = DateTime.Today.AddDays(8);
                    var notice = dayOnly ? $"教务处通知\n{day.Month}月{day.Day}日全天停课，补课时间另行通知。" : $"各位同学：{day.Month}月{day.Day}日上午9点的数据结构课取消，补课时间另行通知。";
                    var rt = CogniCustosRuntime.Create(folder);
                    rt.ClassifyByModel = false;
                    rt.Vision = new FakeVision(notice);
                    var reply = kind == "text" ? await rt.ChatReplyAsync("把下面的安排加进日历：\n" + notice) : await rt.ChatReplyWithImageAsync("把这张图里的安排加进日历", await rt.ReadImageAsync(TinyPng));
                    Console.WriteLine($"      {reply.Answer.Replace("\n", "⏎")} | {rt.Gate.Pending().Count}");
                    return reply.Answer.Contains(dayOnly ? "停课" : "取消") && reply.Answer.Contains("没有放进待确认") && !reply.Answer.Contains("已放进") && rt.Gate.Pending().Count == 0;
                }
                finally
                {
                    PromptLanguage.Set(was);
                }
            });
    }

    /// <summary>Design 48, 4-9, R3: a picture from a file does not say on which day 「昨天 22:17」 was; the program asks, and here the likeliest day is the answer.</summary>
    private static ImageEventScan Answered(ImageEventScan scan)
    {
        static ImageEventCandidate Day(ImageEventCandidate c) => c.Sent is { } ask ? MessageDays.From(c, ask.Days[0]) : c;
        var all = scan.All.Select(Day).ToList();
        return scan with { First = all.FirstOrDefault(), Futures = all, Undated = scan.Undated.Select(Day).ToList() };
    }

    private static async Task RealPictureChecksAsync()
    {
        var file = CasesFile() is { } cases ? Path.Combine(Path.GetDirectoryName(cases)!, "real-pictures.json") : null;
        if (file is null || !File.Exists(file)) return;
        await PictureLineChecksAsync();
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var today = DateTime.Parse(doc.RootElement.GetProperty("today").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        foreach (var p in doc.RootElement.GetProperty("pictures").EnumerateArray())
        {
            var name = p.GetProperty("file").GetString()!;
            await Check($"real pictures: {Path.GetFileNameWithoutExtension(name)}", () =>
            {
                var text = string.Join("\n", p.GetProperty("text").EnumerateArray().Select(l => l.GetString()));
                var scan = Answered(ImageEvents.Find(text, today));
                var got = CogniCustosRuntime.OfferedOf(scan);
                var wrong = new List<string>();
                var (must, may, never) = (Wants(p.GetProperty("must")).ToList(), Wants(p.GetProperty("may")).ToList(), Wants(p.GetProperty("never")).ToList());
                bool At(ImageEventCandidate c, PictureWant w) =>
                    c.Date.ToString("yyyy-MM-dd") == w.Date && (w.Start.Length == 0 || c.Start == w.Start) && ShareWords(c.Title, w.Title);
                foreach (var w in must)
                {
                    // a day with no hour beside items with one is not offered, it is said (T151)
                    if (w.Start.Length == 0 && got.All(c => c.Start.Length > 0) && scan.Undated.Any(c => c.Words.Any(char.IsDigit) && At(c, w))) continue;
                    var hits = got.Where(c => At(c, w)).ToList();
                    if (hits.Count == 0) wrong.Add($"missing: {w.Date} {w.Start} {w.Title}");
                    if (hits.Count > 1) wrong.Add($"twice: {w.Date} {w.Start} {w.Title}");
                    if (hits.Count != 1) continue;
                    if (w.End.Length > 0 && hits[0].End != w.End && !hits[0].EndAssumed) wrong.Add($"end {hits[0].End}, not {w.End}: {w.Title}");
                    if (w.End.Length > 0 && w.Start.Length > 0 && hits[0].EndAssumed && w.End != "12:00") wrong.Add($"the end {w.End} is written, not guessed: {w.Title}");
                    if (w.Place.Length > 0 && !(w.Place == "online" && hits[0].Place == "线上") && !ShareWords(hits[0].Place + " " + hits[0].Title, w.Place)) wrong.Add($"place '{hits[0].Place}', not {w.Place}");
                }

                foreach (var c in got.Where(c => c.Date >= today))
                {
                    if (never.Any(w => w.Date == c.Date.ToString("yyyy-MM-dd") && (w.Start.Length == 0 ? ShareWords(c.Title, w.Title) : c.Start == w.Start))) wrong.Add($"never: {c.Date:MM-dd} {c.Start} {c.Title}");
                    else if (!must.Concat(may).Any(w => At(c, w))) wrong.Add($"not in the picture: {c.Date:MM-dd} {c.Start} {c.Title}");
                }

                // the same screenshot sent the day after (real window 12-24, picture 06): the clock of the lock screen is still no item, nor is "tonight"
                if (name[..2] is "05" or "06")
                {
                    var later = today.AddDays(1);
                    var next = CogniCustosRuntime.OfferedOf(ImageEvents.Find(text, later)).Where(c => c.Date >= later).ToList();
                    foreach (var w in must.Where(w => string.CompareOrdinal(w.Date, later.ToString("yyyy-MM-dd")) >= 0 && next.Count(c => At(c, w)) != 1)) wrong.Add($"a day later, missing: {w.Date} {w.Start} {w.Title}");
                    foreach (var c in next.Where(c => !must.Concat(may).Any(w => At(c, w)))) wrong.Add($"a day later, not in the picture: {c.Date:MM-dd} {c.Start} {c.Title}");
                }

                foreach (var c in got) Console.WriteLine($"      {c.Date:MM-dd} {c.Start}-{c.End}{(c.EndAssumed ? "?" : "")} [{c.Title}] @{c.Place} | {c.SourceLine}");
                foreach (var c in scan.Undated.Except(got)) Console.WriteLine($"      | {c.Date:MM-dd} [{c.Title}] {c.Words} | {c.SourceLine}");
                foreach (var w in wrong) Console.WriteLine("      WRONG " + w);
                return Task.FromResult(wrong.Count == 0);
            });
        }
    }
}
