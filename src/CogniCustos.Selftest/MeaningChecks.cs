using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// 12-26: a model that is good enough writes down what a sentence means, as a plain sentence; the program checks that against the student's own words and does the rest. The model's part is
/// scripted; what is tested is what the program lets through, what it corrects, and what it never asks a model for.
/// </summary>
internal static partial class Program
{
    private static async Task MeaningChecks()
    {
        const string Dentist = "has 2026-12-28 10:00-10:30 Dentist", Meeting = "has 2026-12-29 15:00-16:00 Group meeting", Book = "due 2026-12-28 Return library book";
        const string Tooth = "has 2026-12-28 10:00-10:30 看牙医", Huddle = "has 2026-12-29 15:00-16:00 小组会";

        async Task All(string name, params TalkCase[] cases) => await Check(name, async () =>
        {
            var wrong = new List<string>();
            foreach (var c in cases) wrong.AddRange(await TalkCaseAsync(c));
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return wrong.Count == 0;
        });

        await All("meaning: a sentence that says everything itself is the rules', and no model is asked what it means",
            new("a thing with day and hour", false, ["add gym on sunday 7am"], [("add gym on sunday 7am", "mean:order|gym|Add gym on Sun 27 Dec at 6 am.")], ["asked 0", "card 2026-12-27 07:00-08:00 gym"]),
            new("a named move", false, ["move the group meeting to thursday at 4pm"], [("move the group meeting to thursday at 4pm", "mean:order|Group meeting|Move Dentist to Friday.")], ["asked 0", "has 2026-12-31 16:00-17:00 Group meeting", Dentist]),
            new("a question about a day", true, ["周二有什么安排"], [("周二有什么安排", "mean:chat||")], ["asked 0", "says 小组会"]),
            new("moved, he says", true, ["小组会改到周三下午四点"], [("小组会改到周三下午四点", "mean:order|看牙医|把看牙医改到周三。")], ["asked 0", "has 2026-12-30 16:00-17:00 小组会", Tooth]));

        await All("meaning: what leans on the talk is carried out as it was understood, with the day and the hour the student typed",
            new("half an hour", false, ["whats on tuesday", "push it back half an hour"], [("push it back half an hour", "mean:order|Group meeting|Move Group meeting half an hour later.")], ["has 2026-12-29 15:30-16:30 Group meeting", Dentist]),
            new("the hour that was typed", false, ["coffee with Ravi tomorrow at 5pm", "then dinner with Miro at 7"], [("then dinner with Miro at 7", "mean:order|coffee with Ravi|Add dinner with Miro on Sat 26 Dec at 17:30.")], ["cards 2", "card 2026-12-26 19:00-20:00 dinner with Miro"]),
            new("the hour that was typed, zh", true, ["小组会改到几点好呢", "那就五点吧"], [("那就五点吧", "mean:order|小组会|把小组会改到12月29日 周二 19:00。")], ["not 19:00", Tooth]),
            new("a quarter past eight", false, ["bus to the airport 3 jan 5.30am, add", "flight is at 8.15"], [("flight is at 8.15", "mean:order|bus to the airport|Add flight on Sun 3 Jan at 8.15.")], ["cards 1", "says morning or the afternoon"]),   // the half of a flight is asked, whoever writes the sentence (12-27)
            new("no hour was said", false, ["when am i free next week, need to study for the final", "ok put 2 hours on wednesday morning"], [("ok put 2 hours on wednesday morning", "mean:order|study for the final|Add study for the final on Wed 30 Dec from 9 to 11.")], ["cards 0", "says What time"]),
            new("the hours that stand, and the ones that were said", true, ["把小组会改到1月3号", "两点到四点"], [("两点到四点", "mean:order|小组会|把小组会改到1月3日 周日 15:00-16:00 两点到四点。")], ["has 2027-01-03 14:00-16:00 小组会"]),
            new("only a length", false, ["my dentist will take an hour not half"], [("my dentist will take an hour not half", "mean:order|Dentist|Make Dentist one hour long.")], ["has 2026-12-28 10:00-11:00 Dentist", Meeting]));

        await All("meaning: what was not ordered changes nothing, and a thing nobody spoke of is left alone",
            new("a question", false, ["whats on tuesday", "would friday be better for that"], [("would friday be better for that", "mean:order|Group meeting|Move Group meeting to Friday.")], [Meeting, Dentist]),
            new("what always happens", true, ["周二有什么安排", "这个会每次都要拖半小时"], [("这个会每次都要拖半小时", "mean:order|小组会|把小组会延长半小时。")], [Huddle, Tooth, "cards 0"]),
            new("another thing", false, ["what time is the dentist", "make it a bit later"], [("make it a bit later", "mean:order|Lab report 3|Move Lab report 3 to 4 Jan.")], [Dentist, Meeting, "due 2026-12-30 Lab report 3"]),
            new("a new appointment", true, ["周二下午有空吗", "那约他五点半在食堂见"], [("那约他五点半在食堂见", "mean:order|小组会|把小组会改到12月29日 周二 17:30。")], [Huddle, "card 2026-12-29 17:30-18:30 约他在食堂见"]),
            new("a made-up name", false, ["whats on tuesday", "shift that to thursday then"], [("shift that to thursday then", "mean:order|Team lunch|Move Team lunch to Thursday.")], [Dentist, Book]));

        await All("meaning: questions, remarks, texts and what only others can know each go their own way; the model's own words hold no claim",
            new("a remark", false, ["ugh long day"], [("ugh long day", "mean:chat||")], ["says Sounds rough", "cards 0"], Word: "Sounds rough. Take it easy tonight."),
            new("knowledge", false, ["what is a join in sql"], [("what is a join in sql", "mean:know|join|What is a join in SQL?")], ["says combines rows", "cards 0"], Word: "A join combines rows from two tables by a shared column."),
            new("cannot be looked up", false, ["is the bus late today"], [("is the bus late today", "mean:outside|bus|Is the bus late today?")], ["cards 0", "says can't", "plain 0"]),
            new("a claim", false, ["ugh long day"], [("ugh long day", "mean:chat||")], ["not I moved", "cards 0", Meeting], Word: "I moved your meeting to Friday."),
            new("a number that stands nowhere", false, ["whats on tuesday", "and how many people come to it"], [("and how many people come to it", "mean:ask|Group meeting|How many people come to Group meeting?")], ["not 47", "cards 0"], Word: "47 people come to the group meeting."));

        await All("meaning: no answer or a broken one, and a model that is too small, go on as before",
            new("not read", false, ["whats on tuesday", "push it back half an hour"], [("push it back half an hour", "Group meeting|change")], ["has 2026-12-29 15:30-16:30 Group meeting"]),
            new("late twice, then it rests", false, ["whats on tuesday", "push it back half an hour", "push it back half an hour", "push it back half an hour"], [("push it back half an hour", "mean:timeout")], ["asked 2"]),
            new("too small", false, ["whats on tuesday", "push it back half an hour"], [("push it back half an hour", "mean:order|Group meeting|Move Dentist to Friday.")], ["asked 0", Dentist], "ollama:reader-test:3b"),
            new("built-in, too small", false, ["whats on tuesday", "push it back half an hour"], [("push it back half an hour", "mean:order|Group meeting|Move Dentist to Friday.")], ["asked 0", Dentist], "builtin:reader-test-1.5b"));

        await All("meaning: the rules read the first sentence of a talk, and what they leave over is read once and done once",
            new("known at once", false, ["whats on tuesday"], [("whats on tuesday", "mean:chat||")], ["asked 0", "says Group meeting"]),
            new("tests in a week", false, ["any tests next week"], [("any tests next week", "mean:ask||What is due next week?")], ["asked 0", "says No exam or test"]),
            new("tests in a week, zh", true, ["下周有考试吗"], [("下周有考试吗", "mean:ask||下周有什么安排？")], ["asked 0", "says 没有考试"]),
            new("left over", false, ["ugh long day"], [("ugh long day", "mean:chat||")], ["asked 1", "says Sounds rough", "cards 0"], Word: "Sounds rough. Take it easy tonight."),
            new("a message, as it was said", true, ["跟他们说我病了"], [("跟他们说我病了", "mean:text|小组会|给小组会的人写条消息：我病了。")], ["asked 0", "says 大家好，我病了。", "cards 0"], Word: "我病了，祝你们好！"));

        await All("meaning: what answers the program's own question or agrees to what it has shown is the rules', and a remark in between gets the question once more",
            new("that is what was shown", true, ["开会是周二还是周三", "能早一个小时吗", "那就这么改"], [("能早一个小时吗", "mean:ask|小组会|能早一个小时吗？"), ("那就这么改", "mean:order|小组会|把小组会提前一个小时。")], ["has 2026-12-29 14:00-15:00 小组会", Tooth]),
            new("what if", false, ["whats on tuesday", "what if i add lunch at 3"], [("what if i add lunch at 3", "mean:order|lunch|Add lunch on Tue 29 Dec at 3 pm.")], ["asked 0", "cards 0", Meeting]),
            new("a wish that is no hour", false, ["add study group on monday", "make it fun"], [("make it fun", "mean:order|study group|Make study group fun.")], ["asked 0", "says What time?", "cards 0"], Word: "Sounds good."),
            new("a remark in between", false, ["add study group on monday", "the library is closed"], [("the library is closed", "mean:outside||Is the library closed on Monday?")], ["says What time?", "cards 0"], Word: "That is a pity."),
            new("before or after", false, ["whats on tuesday", "and is that before or after the dentist"], [("and is that before or after the dentist", "mean:ask|Dentist|When is the dentist?")], ["asked 0", "says After it"]),
            new("an hour, and no thing", false, ["am i free on monday", "ok 4pm"], [("ok 4pm", "mean:order|Return library book|Move Return library book to Mon 28 Dec at 4 pm.")], ["asked 0", "says What should I call it", Book]),
            new("told no longer", false, ["whats on tuesday", "tell them im sick", "actually no, dont tell them"], [("actually no, dont tell them", "mean:text||Write that I am sick.")], ["asked 0", "says Nothing was changed"], Word: "Hi! I'm sick."),
            new("starts at", false, ["add hiking on friday, all day", "start 7am"], [("start 7am", "mean:order|hiking|Make hiking start at 7 am.")], ["asked 0", "cards 1", "card 2027-01-01 07:00-08:00 hiking"]));

        await All("plain answers: what is due before or after a day, what is still to do, where a page is and which files are there, without a model",
            new("before", false, ["What is due before Fri 8 Jan?"], [], ["asked 0", "says Due before Fri 8 Jan", "says Lab report 3", "not Dentist"]),
            new("before, zh", true, ["12月29日之前要交的任务"], [], ["asked 0", "says 还图书馆的书", "not 实验三报告"]),
            new("after", false, ["what tasks are due after Mon 28 Dec?"], [], ["asked 0", "says Lab report 3", "not Return library book"]),
            new("still to do", false, ["What is still to do?"], [], ["asked 0", "says 2 tasks", "says Lab report 3"]),
            new("still to do, zh", true, ["还有什么没做？"], [], ["asked 0", "says 还图书馆的书", "says 实验三报告"]),
            new("first of a week", false, ["What comes first next week?"], [], ["asked 0", "says Dentist"]),
            new("the half of the day in front", false, ["add gym tomorrow morning 9"], [], ["asked 0", "card 2026-12-26 09:00-10:00 gym"]),
            new("no files yet", false, ["what files are in the library?"], [], ["asked 0", "says no files"]));

        await All("meaning: a change that is only spoken of writes nothing, and what others wish is shown",
            new("not to the last day", true, ["周二有什么安排", "不要把事情推到最后一天"], [("不要把事情推到最后一天", "mean:order|小组会|把小组会推到最后一天。")], [Huddle, Tooth, "cards 0"]),
            new("too long", true, ["周二有什么安排", "改成三点到五点就太长了"], [("改成三点到五点就太长了", "mean:order|小组会|把小组会改成三点到五点。")], [Huddle, Tooth, "cards 0"]),
            new("moves a lot", false, ["whats on tuesday", "i really move a lot"], [("i really move a lot", "mean:order|Group meeting|Move Group meeting.")], [Meeting, Dentist, "cards 0"], Word: "Sounds busy."),
            new("whether it would do", true, ["周二有什么安排", "改成四点行不"], [("改成四点行不", "mean:order|小组会|把小组会改到四点。")], [Huddle, Tooth]),
            new("the others wish", false, ["my group wants to meet on thursday instead"], [("my group wants to meet on thursday instead", "mean:order|Group meeting|Move Group meeting to Thursday.")], [Meeting, "says 31 Dec"]));

        await All("meaning: \"yes please\" writes what was just shown, and the same is done for the next thing",
            new("yes please", false, ["can I move the dentist to 5 January?", "yes please"], [("yes please", "mean:chat||")], ["has 2027-01-05 10:00-10:30 Dentist", Meeting, "not You asked"]),
            new("as well", false, ["move the dentist to 5 january", "and the group meeting to 5 january as well"], [("and the group meeting to 5 january as well", "mean:order|Group meeting|Move Group meeting to 5 january.")], ["has 2027-01-05 10:00-10:30 Dentist", "has 2027-01-05 15:00-16:00 Group meeting"]),
            new("that day too", true, ["周六早上七点健身", "周日也一样"], [("周日也一样", "mean:order|健身|把健身改到周日。")], ["cards 2", "card 2026-12-26 07:00-08:00 健身", "card 2026-12-27 07:00-08:00 健身"]));

        await All("meaning: cards that wait stay as they are, and which one of two is asked",
            new("both are done", false, ["i finished the lab report", "i returned the library book", "ok both are done"], [("ok both are done", "mean:order||Mark Lab report 3 as done.//Mark Return library book as done.")], ["cards 2", "says 2 cards"]),
            new("which lunch", false, ["add lunch with mia tomorrow at 1pm", "add lunch with ben on sunday at 1pm", "cancel the lunch"], [("cancel the lunch", "mean:order|lunch with mia|Delete lunch with mia.")], ["cards 2", "says 2 cards"]),
            new("confirm it", false, ["add gym on sunday 7am", "confirm it"], [("confirm it", "mean:app||How do I confirm a card in this program?")], ["asked 0", "cards 1", "says Still waiting"]));

        await All("meaning: an open question waits only as long as the talk is about it",
            new("another question", true, ["加学习小组，周一", "算了，下次小组会是什么时候"], [("算了，下次小组会是什么时候", "mean:ask|小组会|下次小组会是什么时候？")], ["cards 0", "says 12月29日"]),
            new("the day before", false, ["i have band practice next thursday at 8", "remind me the day before"], [("remind me the day before", "mean:order||Add remind me on Wed 30 Dec.")], ["asked 0", "cards 0", "says morning or the afternoon", "not Which day"]),
            new("with him", false, ["add dinner with my brother on sunday", "add lunch with him at 1pm"], [("add lunch with him at 1pm", "mean:order||Add lunch with him at 1 pm.")], ["card 2026-12-27 13:00-14:00 lunch with him"]),
            new("left behind", false, ["add badminton on thursday", "move the group meeting to wednesday at 4pm", "is that ok for the dentist too", "tell the others"], [("is that ok for the dentist too", "mean:chat||"), ("tell the others", "mean:text||Tell the others about badminton.")], ["says 30 December", "says 4pm", "not badminton"], Word: "That should be fine."),
            new("asked of the plan", false, ["add study group on monday", "when is the mid-term"], [("when is the mid-term", "mean:ask||When is the mid-term test?")], ["says Week 8", "cards 0"], Plan: true));

        await All("meaning: the day is read as the rules read it, and time for a task is no second task",
            new("of that week", true, ["下周哪天最空", "那就周五下午两点到四点复习数据库"], [("那就周五下午两点到四点复习数据库", "mean:order||加复习数据库，12月25日 周五下午两点到四点。")], ["cards 1", "card 2027-01-01 14:00-16:00 复习数据库"]),
            new("another day", true, ["下周有什么安排", "周三呢"], [("周三呢", "mean:ask|看牙医|看牙医是周三吗？")], ["asked 0", "says 12月30日", "not 看牙医"]),
            new("the day after", true, ["周二有什么安排", "后一天呢"], [("后一天呢", "mean:ask|小组会|12月29日 周二 16:00 以后有空吗？")], ["asked 0", "says 12月30日"]),
            new("the 8th of january", false, ["am i free on the 8th of january"], [], ["asked 0", "says Fri 8 Jan", "says final exam"]),
            new("hours for it", true, ["实验三报告什么时候交", "明天上午给它留两个小时"], [("明天上午给它留两个小时", "mean:order|实验三报告|加实验三报告，明天上午两个小时。")], ["says 实验三报告", "says 几点", "due 2026-12-30 实验三报告"]),
            new("hours for the exam", true, ["期末考试是哪天", "那周六上午给它留三个小时"], [("那周六上午给它留三个小时", "mean:order|ABC221 期末考试|把 ABC221 期末考试改到周六上午，留三个小时。")], ["says 复习", "says 几点", "has 2027-01-08 09:00-11:00 ABC221 期末考试"]),
            new("hours for it, en", false, ["when is the lab report due", "keep 2 hours for it on sunday from 9am"], [("keep 2 hours for it on sunday from 9am", "mean:order|Lab report 3|Move Lab report 3 to Sunday at 9 am.")], ["card 2026-12-27 09:00-11:00 Lab report 3", "due 2026-12-30 Lab report 3"]),
            new("cannot make it", true, ["看牙医是哪天", "我那天去不了，下周哪天有空", "那就周四下午三点"], [("我那天去不了，下周哪天有空", "mean:ask||下周哪天有空？"), ("那就周四下午三点", "mean:ask||12月31日 周四下午三点有空吗？")], ["has 2026-12-31 15:00-15:30 看牙医", Huddle]));

        await All("course plan: two plain questions in one sentence are both answered, and the number comes first",
            new("two weeks", false, ["when is the quiz and when is the mid-term test?"], [], ["asked 0", "says Week 5", "says Week 14", "says Week 8"], Plan: true),
            new("two shares", false, ["how much are quiz 2 and the final exam"], [], ["asked 0", "says 5%", "says 50%"], Plan: true),
            new("two weeks, zh", true, ["小测一是哪周，期中呢"], [], ["asked 0", "says 第 5 周", "says 第 8 周"], Plan: true),
            new("dropping a course", true, ["我想退这门课"], [], ["asked 0", "says 选课系统", "cards 0"], Plan: true));

        await All("course plan: marks, what is needed, whether it is enough, the tests of a course and what the plan does not say",
            new("marks of a score", false, ["i got 65 in the mid-term, how many marks is that"], [], ["asked 0", "says 13 of its 20 marks", "says your lecturer"], Plan: true),
            new("marks of a score, zh", true, ["期中我考了65分，算多少分"], [], ["asked 0", "says 折合 13 分", "says 以老师说的为准"], Plan: true),
            new("what is needed", false, ["what do i need in the final to get 70 in total"], [], ["asked 0", "says 80 on average there: 60 out of 100"], Plan: true),
            new("two scores", false, ["i got 40 in quiz 1 and 80 in quiz 2, what is that together"], [], ["asked 0", "says 6 of 10 marks"], Plan: true),
            new("will I pass", false, ["will i pass ABC221"], [], ["asked 0", "says I can't say", "says Final exam 50%"], Plan: true),
            new("the tests of a course", true, ["ABC221 有哪些考试"], [], ["asked 0", "says 小测一：5%，第 5 周", "says 期末考试：50%"], Plan: true),
            new("due on a day the plan does not say", false, ["is the assignment due on 5 march"], [], ["asked 0", "says Week 11", "says gives no day"], Plan: true),
            new("exams of a month", false, ["any exams next month"], [], ["asked 0", "says Fri 8 Jan", "not Quiz"], Plan: true));

        await All("asked beside the calendar: a fine, a page, the files, a whole report",
            new("library fine", false, ["what is the fine for a late library book"], [], ["asked 0", "says ask the library"]),
            new("where a page is", false, ["where is the tasks page"], [], ["asked 0", "says on the left"]),
            new("which files", true, ["知识库里有哪些文件"], [], ["asked 0", "says 1 份资料"], Plan: true),
            new("the whole report", false, ["do my lab report for me"], [("do my lab report for me", "mean:text||Write lab report 3.")], ["says your own work", "cards 0"]));

        await All("meaning: another kind of thing is not changed, a place that is none is not set, and the question keeps its own words",
            new("a report is no exam", true, ["把期末报告改到1月10日"], [("把期末报告改到1月10日", "mean:order||把ABC221 期末考试改到1月10日")], ["has 2027-01-08 09:00-11:00 ABC221 期末考试", "cards 0"]),
            new("the room is too small", false, ["move the group meeting to 4pm", "the room is too small"], [("the room is too small", "mean:order|Group meeting|Set the place of Group meeting to the room")], ["has 2026-12-29 16:00-17:00 Group meeting", "not at the room"]),
            new("the same place", false, ["move the group meeting to 4pm", "the place is the same"], [("the place is the same", "mean:order|Group meeting|Set the place of Group meeting to the same place")], ["has 2026-12-29 16:00-17:00 Group meeting", "not at the same place"]),
            new("what it runs into stays", true, ["把小组会改到12月28日上午十点", "撞了吗", "那改到下午两点"], [("那改到下午两点", "mean:order|看牙医|把看牙医改到下午两点")], ["has 2026-12-28 14:00-15:00 小组会", "has 2026-12-28 10:00-10:30 看牙医"]),
            new("the part that was named", true, ["期中占多少", "那小测二什么时候考"], [("那小测二什么时候考", "mean:ask||期中考试是第几周？")], ["says 第 14 周", "not 第 8 周"], Plan: true),
            new("the day that was named", false, ["move the dentist to 4 jan", "so monday is totally free now?"], [("so monday is totally free now?", "mean:ask|Dentist|Am I free on Mon 4 Jan?")], ["says Mon 28 Dec", "not 4 Jan", "cards 0"]),
            new("a long name", false, ["There is a joint preparation meeting for the international student cultural exchange festival committee tomorrow at 3pm"], [], ["cards 1", "says festival committee"]));

        await All("a notice of one line is read in its place, and a sentence that asks for something is none",
            new("a quiz", true, ["通知：ABC123 课程小测安排在12月29日（周二）上午10:00-10:45，地点：讲堂B，请带学生证。"], [], ["asked 0", "cards 1", "card 2026-12-29 10:00-10:45 ABC123 课程小测"]),
            new("a class", false, ["Dear students, the replacement class for ABC221 will be held on Monday 28 December at 2pm in room 4.02."], [], ["asked 0", "cards 1", "says ABC221 replacement class", "says 14:00"]),
            new("a last day", false, ["Reminder: Assignment 2 is due on 5 January, 11:59 pm."], [], ["asked 0", "cards 1", "says \"Assignment 2\""]),
            new("from a group", true, ["群里说：明天晚上八点线上开会，链接晚点发。"], [], ["asked 0", "cards 1", "says 20:00", "says 线上开会"]),
            new("asks for a text", false, ["Dear class: how do I write that to my students for Monday 2pm?"], [], ["cards 0"]));

        await All("said beside the calendar: what I got, what it costs, coming late, what I cannot make",
            new("a mark nobody noted", false, ["what did I get for quiz 1"], [], ["asked 0", "says will not guess"], Plan: true),
            new("the day, and no mark", false, ["what have i got on monday"], [], ["asked 0", "says Dentist"]),
            new("free", false, ["is it free"], [], ["asked 0", "says This program is free"]),
            new("free, zh", true, ["这个要钱吗"], [], ["asked 0", "says 不收钱"]),
            new("late", false, ["can I come late to the DEF204 class"], [], ["asked 0", "says for your lecturer"]),
            new("cannot make it", true, ["我赶不上周二的小组会了"], [], ["asked 0", "says 日历没有动", "says 12月29日 周二 15:00–16:00 小组会"]),
            new("would it clash", false, ["would 10am on 28 December for the group meeting clash with anything?"], [], ["asked 0", "says would overlap", "says Dentist", "has 2026-12-29 15:00-16:00 Group meeting"]),
            new("a page's own question", false, ["what does the star do"], [], ["asked 0"]),
            new("the mail, not the rule", true, ["帮我写封邮件跟老师说作业要晚点交"], [], ["says 主题：申请延期", "cards 0"], Plan: true));

        await All("said beside the calendar (2): the last thing of a day, names behind an hour, the hour said before the name, and notes that are not there",
            new("the last thing", true, ["周二最后一件事是什么"], [], ["asked 0", "plain 0", "says 小组会"]),
            new("the last thing waits", false, ["add dinner with Mei on tuesday at 7pm", "what's the last thing on tuesday"], [], ["asked 0", "says dinner with Mei"]),
            new("a haircut at five", true, ["明天下午五点加理发"], [], ["asked 0", "card 2026-12-26 17:00-18:00 理发"]),
            new("work late", true, ["明天晚上七点加班"], [], ["asked 0", "card 2026-12-26 19:00-20:00 加班"]),
            new("would I still make it", false, ["if the group meeting moves to 10am on monday, will I still make the dentist?"], [], ["asked 0", "says Dentist", "has 2026-12-29 15:00-16:00 Group meeting"]),
            new("a call by tomorrow morning", true, ["加个任务：给银行打电话，明天早上截止"], [], ["asked 0", "cards 1", "says 给银行打电话"]),
            new("the hour first, then the name", false, ["am i free on thursday", "ok 4pm then", "gym"], [], ["cards 1", "card 2026-12-31 16:00-17:00 gym"]),
            new("the hour first, then the name, then the half of the day", true, ["周四有空吗", "那就四点", "复习", "下午"], [], ["cards 1", "card 2026-12-31 16:00-17:00 复习"]),
            new("I note it myself", true, ["明天加一下理发", "算了我自己记着"], [], ["cards 0", "says 没有加"]),
            new("no notes there", true, ["用讲义给我出两道选择题"], [], ["asked 0", "plain 0", "says 知识库"]),
            new("only the plan there", false, ["summarise my lecture notes"], [], ["asked 0", "plain 0", "says ABC221 plan"], Plan: true),
            new("to be read tomorrow", false, ["read my notes tomorrow at 5pm"], [], ["asked 0", "cards 1", "says 17:00"]),
            new("the pass mark", false, ["what is the passing mark"], [], ["asked 0", "plain 0", "not 50", "not 40"], Plan: true),
            new("which counts more", true, ["期中和期末哪个占得多"], [], ["asked 0", "plain 0", "says 期末"], Plan: true),
            new("would a card clash", false, ["add lunch with Mia on monday at 1pm", "would 10am for the lunch clash with the dentist?"], [], ["asked 0", "cards 1", "card 2026-12-28 13:00-14:00 lunch with Mia", "says Dentist"]));

        await All("everyday forms: a task behind a comma, how early a reminder comes, the list of tasks, a mark for late work, a card that is not needed any more",
            new("a task behind a comma", true, ["加个任务，买牛奶"], [], ["asked 0", "plain 0", "says 什么时候截止"]),
            new("with its last day", true, ["新任务，买牛奶，周日前"], [], ["asked 0", "cards 1", "says 「买牛奶」", "says 12月27日"]),
            new("on my list", false, ["put buy milk on my list"], [], ["asked 0", "plain 0", "says due"]),
            new("a task, buy milk", false, ["add a task, buy milk", "sunday"], [], ["asked 0", "cards 1", "says \"buy milk\"", "says 27 Dec"]),
            new("bought already", true, ["加个任务，买牛奶，周日前", "买好了"], [], ["asked 0", "cards 1", "says 忽略这一条"]),
            new("how early", true, ["小组会会提前多久提醒我"], [], ["asked 0", "says 15 分钟"]),
            new("an hour earlier", true, ["小组会会提前多久提醒我", "再提前一个小时呢"], [], ["asked 0", "says 提前一小时", "not 开始的时候"]),
            new("an hour before", false, ["when do I get reminded about the dentist", "and an hour before?"], [], ["asked 0", "says an hour before", "says 15 minutes"]),
            new("the tasks", true, ["任务里还有什么"], [], ["asked 0", "says 实验三报告", "says 还图书馆的书"]),
            new("two days late", false, ["the assignment is 2 days late, i would have got 80, what do i get"], [], ["asked 0", "plain 0", "says 60"], Plan: true),
            new("two days late, zh", true, ["我作业晚交两天，本来能拿80分，最后算多少"], [], ["asked 0", "plain 0", "says 60"], Plan: true),
            new("free, and what for", false, ["when am i free next week, need to study for the final", "ok put 2 hours on wednesday morning", "start from 10"], [], ["asked 0", "plain 0", "cards 1", "card 2026-12-30 10:00-12:00 study for the final"]),
            new("free, and what for, zh", true, ["要复习期末，下周什么时候有空", "周四下午两点到四点"], [], ["asked 0", "plain 0", "cards 1", "card 2026-12-31 14:00-16:00 复习期末"]),
            new("free for a haircut", true, ["什么时候有空去剪头发"], [], ["asked 0", "plain 0", "says 没有安排的日子", "says 看牙医"]),
            new("on my phone", false, ["can I use it on my phone"], [], ["asked 0", "plain 0", "says Windows computers only", "not Yes"]),
            new("on a Mac", true, ["苹果电脑能用吗"], [], ["asked 0", "plain 0", "says Windows 10"]),
            new("the same time on Wednesday", false, ["gym on sunday 7am", "and wednesday too same time"], [], ["asked 0", "cards 2", "card 2026-12-30 07:00-08:00 gym"]));

        await Check("a part of the course in the week the plan has it in: a wrong week is put right, and a part without a week is said to have none", async () =>
        {
            const string En = "ABC221 plan.pdf, page 1: ABC221 Database Systems\nFinal exam 50%\nWeek 5 SQL joins; Quiz 1\nWeek 8 Mid-term test (Weeks 1-7)\nWeek 11 Assignment due\nWeek 14 Transactions; Quiz 2";
            const string Zh = "ABC221 教学计划.pdf：期末考试 50%\n第5周 SQL 连接；小测一\n第8周 期中考试（第1至7周）\n第11周 作业截止\n第14周 事务；小测二";
            var wrong = new List<string>();
            foreach (var (said, facts, want) in new[]
            {
                ("The Mid-term test covers Weeks 1-7 and is held in Week 8, while the Final exam is held in Week 14.", En, "The Mid-term test covers Weeks 1-7 and is held in Week 8, while the plan gives no week for the Final exam."),
                ("Quiz 1 is in Week 14.", En, "Quiz 1 is in Week 5."), ("Quiz 1 (5%) in Week 5 and Quiz 2 (5%) in Week 14.", En, "Quiz 1 (5%) in Week 5 and Quiz 2 (5%) in Week 14."),
                ("The assignment is due in Week 11.", En, "The assignment is due in Week 11."), ("Before the final, go over Week 14 again.", En, "Before the final, go over Week 14 again."),
                ("The final project is due in Week 11.", En, "The final project is due in Week 11."), ("The final exam covers Weeks 1-14.", En, "The final exam covers Weeks 1-14."),
                ("期末考试在第14周，期中在第8周。", Zh, "计划里没写期末考试在哪一周，期中在第8周。"), ("小测二在第5周。", Zh, "小测二在第14周。"), ("第8周是期中考试，考第1至7周。", Zh, "第8周是期中考试，考第1至7周。"),
                ("The mid-term is in Week 11.", Zh, "The mid-term is in Week 8."),
            })
                if (WeekTied.PartsRight(said, facts) is var got && got != want) wrong.Add($"{said} -> {got}");
            Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
            await Task.CompletedTask;
            return wrong.Count == 0;
        });

        await All("other things students ask for: everything deleted, a timer, a page opened, a new conversation, a holiday, a phone in the exam",
            new("clear the calendar", false, ["clear my calendar"], [], ["asked 0", "plain 0", "says I have not deleted anything"]),
            new("all tasks deleted", true, ["把任务全删了"], [], ["asked 0", "plain 0", "says 我没有删任何东西", "not 没有找到"]),
            new("one entry deleted", true, ["把小组会删了"], [], ["asked 0", "plain 0", "says 小组会"]),
            new("a timer", false, ["set a timer for 25 minutes"], [], ["asked 0", "plain 0", "cards 0", "says I have no timer"]),
            new("an alarm", true, ["明天早上七点的闹钟"], [], ["asked 0", "cards 1", "says 我没有闹钟"]),
            new("settings", true, ["打开设置"], [], ["asked 0", "plain 0", "says 点左边的"]),
            new("a new conversation", true, ["新开一个对话"], [], ["asked 0", "plain 0", "says 新对话"]),
            new("the spring festival", true, ["春节是哪天"], [], ["asked 0", "plain 0", "says 2027年2月6日"]),
            new("until the new year", false, ["how many days until chinese new year"], [], ["asked 0", "plain 0", "says Chinese New Year", "says 43 days"]),
            new("dinner on its eve", true, ["除夕晚上六点吃年夜饭"], [], ["asked 0", "cards 1", "says 2月5日"]),
            new("the final exam is no holiday", false, ["when is the final exam"], [], ["asked 0", "plain 0", "says 8 Jan"]),
            new("a table for two", false, ["book me a table for two tonight"], [], ["asked 0", "plain 0", "cards 0", "says I can't book"]),
            new("hours of meetings", true, ["下周我一共要开几个小时的会"], [], ["asked 0", "plain 0", "says 1 小时"]));

        await All("told to others and told by others: a message to somebody called by a name moves nothing, what a friend said waits, who said it is no part of a name",
            new("a message to Mia", true, ["跟米娅说小组会改到四点了"], [], [Huddle, "cards 0", "asked 0", "says 小组会改到四点了"]),
            new("a message to Lin", true, ["告诉小林小组会改到四点了"], [], [Huddle, "cards 0", "asked 0", "says 小组会改到四点了"]),
            new("a message to Mia, en", false, ["tell mia the meeting moved to 4"], [], [Meeting, "cards 0", "asked 0", "says he meeting moved to 4"]),
            new("Mia told me", false, ["mia told me the meeting moved to 4"], [], [Meeting, "asked 0", "says To confirm: move"]),
            new("Lin said", true, ["小林说小组会改到四点了"], [], [Huddle, "asked 0", "says 已放进待确认：把「小组会」改到"]),
            new("the lecturer said", true, ["谭老师说小组会改到四点了"], [], ["has 2026-12-29 16:00-17:00 小组会", "asked 0"]),
            new("the clinic said", false, ["the clinic said the dentist moved to 3pm"], [], ["has 2026-12-28 15:00-15:30 Dentist", "asked 0"]),
            new("dinner at grandma's", false, ["mum told me we have dinner at grandmas tomorrow at 7pm"], [], ["cards 1", "card 2026-12-26 19:00-20:00 dinner at grandmas", "asked 0"]),
            new("dinner", true, ["妈妈说明天晚上七点吃饭"], [], ["cards 1", "card 2026-12-26 19:00-20:00 吃饭", "asked 0"]),
            new("heard of a talk", true, ["听说周六下午三点有讲座"], [], ["cards 1", "card 2026-12-26 15:00-16:00 讲座", "asked 0"]),
            new("two days later", true, ["实验报告老师说可以晚两天交"], [], ["due 2027-01-01 实验三报告", "asked 0"]));

        await All("several hand-ins in one sentence, a day that is no name, a birthday, a tag question, the week summed up",
            new("three of next week", false, ["i have 3 assignments due next week: essay on monday, slides on wednesday and the survey on friday"], [], ["cards 3", "says \"essay\"", "says Mon 28 Dec", "says \"slides\"", "says Wed 30 Dec", "says \"survey\"", "says Fri 1 Jan", "asked 0"]),
            new("three of next week, zh", true, ["下周有三个作业：周一交作文，周三交幻灯片，周五交问卷"], [], ["cards 3", "says 作文", "says 12月28日", "says 幻灯片", "says 12月30日", "says 问卷", "says 1月1日", "asked 0"]),
            new("two of them", false, ["i need to hand in the essay on monday and the slides on wednesday"], [], ["cards 2", "says \"essay\"", "says \"slides\"", "asked 0"]),
            new("the list runs on", false, ["essay due monday, slides due wednesday, survey due friday"], [], ["cards 3", "says Fri 1 Jan", "not Fri 25 Dec", "asked 0"]),
            new("by next Friday", true, ["演讲稿下周五之前要交"], [], ["cards 1", "says 1月1日", "says 演讲稿", "asked 0"]),
            new("what is due before it", true, ["下周五之前要交什么"], [], ["cards 0", "says 实验三报告", "asked 0"]),
            new("a birthday", true, ["记一下我妈生日，3月3号"], [], ["cards 1", "says 全天", "says 3月3日", "asked 0"]),
            new("a birthday party", false, ["birthday party for mia on 2 jan at 6pm"], [], ["cards 1", "card 2027-01-02 18:00-19:00 birthday party for mia", "asked 0"]),
            new("due tomorrow, right", false, ["its due tomorrow right"], [], ["cards 0", "says no tasks are due", "asked 0"]),
            new("due tomorrow, right, zh", true, ["是明天交对吧"], [], ["cards 0", "says 没有要交的", "asked 0"]),
            new("the week summed up", false, ["give me an overview of next week"], [], ["cards 0", "says Group meeting", "says Dentist", "asked 0"]),
            new("the library's hours", false, ["how late is the library open"], [], ["cards 0", "says can't look up", "asked 0"]));

        await All("said in passing: a shift that somebody got, days without an 'and', the day before, being there earlier, a message on arrival, the hour one gave",
            new("a shift", false, ["got a shift at the cafe mon 6 to 10pm"], [], ["cards 1", "card 2026-12-28 18:00-22:00 shift", "asked 0"]),
            new("got anything", false, ["got anything on tuesday"], [], ["cards 0", "says Group meeting", "asked 0"]),
            new("mon wed fri", false, ["gym mon wed fri at 7pm"], [], ["cards 3", "card 2026-12-28 19:00-20:00 gym", "card 2026-12-30 19:00-20:00 gym", "card 2027-01-01 19:00-20:00 gym", "asked 0"]),
            new("Monday, Wednesday, Friday, zh", true, ["一三五晚上七点健身"], [], ["cards 3", "card 2026-12-28 19:00-20:00 健身", "card 2026-12-30 19:00-20:00 健身", "card 2027-01-01 19:00-20:00 健身", "asked 0"]),
            new("three to five people", true, ["三五个人一起吃饭，周六晚上七点"], [], ["cards 1", "says 12月26日", "asked 0"]),
            new("printed the day before", false, ["wait when do i hand in the lab report", "then remind me to print it the day before", "5pm"], [], ["cards 1", "says 29 Dec 17:00"]),
            new("printed the day before, zh", true, ["实验报告啥时候交", "那提醒我前一天去打印", "下午五点"], [], ["cards 1", "says 17:00"]),
            new("two hours before the flight", false, ["my flight home is 2 jan 11.40am from penang", "i should be at the airport 2 hours before"], [], ["cards 2", "card 2027-01-02 11:40-12:40 flight home from penang", "card 2027-01-02 09:40-10:40 be at the airport"]),
            new("two hours before the flight, zh", true, ["我1月2号上午11点40的飞机回家", "得提前两个小时到机场"], [], ["cards 2", "card 2027-01-02 11:40-12:40 飞机回家", "card 2027-01-02 09:40-10:40 到机场"]),
            new("a message on arrival", true, ["我1月2号上午11点40的飞机回家", "到了记得给我妈发消息", "晚上九点"], [], ["cards 2", "card 2027-01-02 21:00-22:00 给妈妈发消息"]),
            new("the hour one gave", true, ["小组会几点", "我说的是几点来着"], [], [Huddle, "cards 0", "says 15:00"]),
            new("the dentist rang", true, ["牙医刚打电话，说改九点半"], [], ["cards 0", "has 2026-12-28 09:30-10:00 看牙医", "asked 0"]),
            new("how it is with the student", true, ["这两天脑子有点乱，我最近到底有哪些事"], [], ["cards 0", "says 看牙医", "says 小组会", "says 实验三报告", "asked 0"]),
            new("Sunday afternoon then", false, ["great ill do the report on sunday afternoon then, block 2 hours", "2pm"], [], ["cards 1", "card 2026-12-27 14:00-16:00 do the report"]),
            new("Saturday night 9 to 12", false, ["revision saturday night 9 to 12"], [], ["cards 1", "card 2026-12-26 21:00-23:59 revision", "asked 0"]),
            new("reminded of all the work", true, ["提醒我所有作业"], [], ["cards 0", "says 不用一条条设", "asked 0"]),
            new("a share is no mark", false, ["the ABC221 assignment is worth 20%, what if i hand it in two days late?"], [], ["cards 0", "says 20%", "not 20 − 2", "asked 0"], Plan: true));

        await All("put right without a word of change: a day or an hour behind an arrow, 'not … but …', 'is bad for', and what only looks like it",
            new("an arrow", false, ["dentist -> 11:30"], [], ["asked 0", "has 2026-12-28 11:30-12:00 Dentist"]),
            new("more like", false, ["the group meeting more like 4.15 pm"], [], ["has 2026-12-29 16:15-17:15 Group meeting"]),
            new("not on, but on", false, ["group meeting not on the 29th but on wednesday"], [], ["has 2026-12-30 15:00-16:00 Group meeting"]),
            new("a bad day", false, ["monday is bad for the dentist, make it the 30th"], [], ["has 2026-12-30 10:00-10:30 Dentist"]),
            new("postponed", false, ["the group meeting was postponed by 2 days"], [], ["has 2026-12-31 15:00-16:00 Group meeting"]),
            new("no swap of am and pm", false, ["the dentist is at 2pm, not 10am"], [], ["has 2026-12-28 14:00-14:30 Dentist"]),
            new("an arrow, zh", true, ["看牙医 -> 上午十一点半"], [], ["has 2026-12-28 11:30-12:00 看牙医"]),
            new("the hour is wrong, zh", true, ["小组会时间不对，下午四点开始"], [], ["has 2026-12-29 16:00-17:00 小组会"]),
            new("only then it is right, zh", true, ["小组会下午4点才对"], [], ["has 2026-12-29 16:00-17:00 小组会"]),
            new("one day earlier, zh", true, ["小组会改前一天"], [], ["has 2026-12-28 15:00-16:00 小组会"]),
            new("the day after tomorrow is no 'one day later', zh", true, ["把小组会改到后天"], [], ["has 2026-12-27 15:00-16:00 小组会"]),
            new("asked, not ordered, zh", true, ["小组会能不能换成30号"], [], ["says 要是这样改", "has 2026-12-29 15:00-16:00 小组会"]),
            new("asked, then agreed, zh", true, ["小组会放周一两点行吗", "没事就这么改"], [], ["has 2026-12-28 14:00-15:00 小组会"]),
            new("somebody who comes along is no new name, zh", true, ["小组会叫上小林"], [], ["has 2026-12-29 15:00-16:00 小组会", "not 上小林"]));

        await All("two things that change places, and two that are changed in one sentence",
            new("swapped", false, ["swap the dentist and the group meeting please"], [], ["has 2026-12-29 15:00-15:30 Dentist", "has 2026-12-28 10:00-11:00 Group meeting"]),
            new("swapped and back", false, ["swap the dentist and the group meeting", "undo"], [], ["has 2026-12-28 10:00-10:30 Dentist", "has 2026-12-29 15:00-16:00 Group meeting"]),
            new("them", false, ["what do i have next week", "swap them"], [], ["has 2026-12-29 15:00-15:30 Dentist", "has 2026-12-28 10:00-11:00 Group meeting"]),
            new("swapped, zh", true, ["看牙医和小组会对调一下"], [], ["has 2026-12-29 15:00-15:30 看牙医", "has 2026-12-28 10:00-11:00 小组会"]),
            new("each its own hour", false, ["move the dentist to 11 and the group meeting to 4 pm"], [("move the dentist to 11 and the group meeting to 4 pm", "mean:order||Move Dentist to 11.//Move Group meeting to 4 pm.")], ["has 2026-12-28 11:00-11:30 Dentist", "has 2026-12-29 16:00-17:00 Group meeting"]),
            new("each its own day, zh", true, ["小组会改到周四，看牙医改到周三上午十一点"], [("小组会改到周四，看牙医改到周三上午十一点", "mean:order||把小组会改到周四。//把看牙医改到周三上午十一点。")], ["has 2026-12-31 15:00-16:00 小组会", "has 2026-12-30 11:00-11:30 看牙医"]),
            new("the room and nothing else, zh", true, ["小组会换教室了，改到 DK B"], [], ["has 2026-12-29 15:00-16:00 小组会", "says DK B"]));

        await All("asked about hours, last days and what is done",
            new("after six is in the evening", false, ["am i free after 6 on tuesday"], [], ["asked 0", "says after 18:00", "not Group meeting"]),
            new("before four", false, ["anything on tuesday before 4"], [], ["says 15:00–16:00 Group meeting"]),
            new("after six, zh", true, ["周二六点之后还有事吗"], [], ["says 18:00 以后", "cards 0"]),
            new("is it done", false, ["is the lab report done"], [], ["says not marked as done", "says Lab report 3", "cards 0"]),
            new("is it done, zh", true, ["实验三报告做完了吗"], [], ["says 还没有标成完成", "cards 0"]),
            new("the right last day, zh", true, ["实验三报告30号交对吧"], [], ["says 对", "not 不对"]),
            new("the wrong last day, zh", true, ["实验三报告是29号截止吗"], [], ["says 不对", "due 2026-12-30 实验三报告"]),
            new("what comes before", false, ["whats before the final"], [], ["says Group meeting", "not Dentist"]),
            new("all that comes before", false, ["what do i have before the final"], [], ["says Dentist", "says Group meeting", "says Lab report 3"]),
            new("the other task, zh", true, ["实验三报告哪天截止", "图书馆那本书呢"], [], ["says 12月28日"]),
            new("this week", false, ["whats on this week"], [], ["asked 0", "says nothing in your calendar"], Plan: true));

        await All("cards that wait, a part of a day kept free, a last day behind a thing to do",
            new("a waiting card to a day and an hour", false, ["add lunch with noor on 28 december at 12:15", "move lunch with noor to wednesday at 11:15"], [], ["card 2026-12-30 11:15-12:15 lunch with noor"]),
            new("only that part of the day", false, ["keep friday afternoon free"], [], ["card 2027-01-01 12:00-18:00 keep free"]),
            new("only that part of the day, zh", true, ["周一下午别安排事情"], [], ["card 2026-12-28 12:00-18:00 留空"]),
            new("by saturday", false, ["back up my laptop by saturday"], [], ["card 2026-12-26 - back up my laptop"]),
            new("both by one day", false, ["finish the poster and print the slides, both by monday"], [], ["card 2026-12-28 - finish the poster", "card 2026-12-28 - print the slides"]),
            new("noted, and its hour is asked, zh", true, ["明天的航班帮我记一下"], [], ["says 几点", "cards 0"]),
            new("clear a day deletes nothing", false, ["what is on tuesday?", "clear that day"], [], ["says Deleting is done on", "has 2026-12-29 15:00-16:00 Group meeting"]),
            new("off, zh", true, ["用不着去看牙医了"], [], ["says 我没有删任何东西", "has 2026-12-28 10:00-10:30 看牙医"]),
            new("handed in this morning", false, ["gave the lab report in this morning, whats left"], [], ["says Complete task", "says Return library book"]));

        await All("put right in the words students use: by a slip owned up to, a number behind the thing, the same day at another hour, a length alone, both hours at once",
            new("got it wrong", false, ["i got it wrong, the dentist is at 11 not 10"], [], ["has 2026-12-28 11:00-11:30 Dentist"]),
            new("an hour behind the thing", false, ["add eye test tomorrow at 10am", "eye test 10.30 actly"], [], ["cards 1", "card 2026-12-26 10:30-11:30 eye test"]),
            new("same day", false, ["the group meeting same day but 10am"], [], ["has 2026-12-29 10:00-11:00 Group meeting"]),
            new("same day, zh", true, ["小组会还是那天，改成上午十点"], [], ["has 2026-12-29 10:00-11:00 小组会"]),
            new("only a length", false, ["dentist: only 20 min"], [], ["has 2026-12-28 10:00-10:20 Dentist"]),
            new("only a length, zh", true, ["小组会就开四十分钟"], [], ["has 2026-12-29 15:00-15:40 小组会"]),
            new("not half", false, ["the dentist will take an hour not half"], [], ["has 2026-12-28 10:00-11:00 Dentist"]),
            new("both hours", false, ["gym tomorrow at 7pm and lunch with mia tomorrow at noon", "gym at 8, lunch at 12.30"], [], ["cards 2", "card 2026-12-26 20:00-21:00 gym", "card 2026-12-26 12:30-13:30 lunch with mia"]),
            new("the deadline moved", false, ["the deadline for the lab report moved to the 31st"], [], ["due 2026-12-31 Lab report 3", "has 2026-12-29 15:00-16:00 Group meeting"]),
            new("deadline, an arrow", false, ["lab report deadline -> sunday"], [], ["due 2026-12-27 Lab report 3"]),
            new("the same for that one", false, ["move the dentist to 11am", "and the group meeting the same"], [], ["has 2026-12-28 11:00-11:30 Dentist", "says Group meeting"]),
            new("on a monday, to monday", false, ["move the lab report to friday"], [], ["due 2027-01-01 Lab report 3"]));

        await All("asked in the words students use: when it was agreed, when I am free, whether it clashes, what is lost without two parts",
            new("what time was it put", false, ["what time did i put the dentist at"], [], ["says 10:00"]),
            new("when did we say", false, ["when did we say for the group meeting"], [], ["says 15:00"]),
            new("when we agreed, zh", true, ["小组会我们定的几点来着"], [], ["says 15:00"]),
            new("when am i free", false, ["when am i free?"], [], ["says Mon 28 Dec", "says Tue 29 Dec"]),
            new("when am i free, zh", true, ["我什么时候有空"], [], ["says 12月28日", "says 12月29日"]),
            new("free, while a day is asked", false, ["can we move the group meeting", "when am i free?"], [], ["says Mon 28 Dec", "has 2026-12-29 15:00-16:00 Group meeting"]),
            new("evenings, zh", true, ["我哪天晚上有空"], [], ["says 12月2", "cards 0"]),
            new("clash of what was told", false, ["when is the dentist", "oh does it overlap with anything now"], [], ["says nothing else is at that time"]),
            new("clash of what was told, zh", true, ["看牙医几点", "跟别的冲突吗"], [], ["says 那段时间没有别的安排"]),
            new("after work", false, ["work finishes at 5 on monday, do i have anything after"], [], ["cards 0", "not To confirm"]),
            new("two parts gone", false, ["if i skip quiz 1 and quiz 2, how much do i lose"], [], ["says 10"], Plan: true),
            new("which button", false, ["delete the group meeting", "fine which button"], [], ["says Yes, delete", "has 2026-12-29 15:00-16:00 Group meeting"]),
            new("a page the reader named", false, ["it should shut up while i am in class"], [("it should shut up while i am in class", "mean:app|page:reminder-settings|How do I keep it quiet during class?")], ["log the page is named: reminder-settings"]),
            new("no page, as the reader said", false, ["can it order pizza from this app"], [("can it order pizza from this app", "mean:app|page:none|Can this program order pizza?")], ["cards 0"]));

        await Check("trained reader (12-26): the small file is looked for beside the model, and a model without one is asked as before", () =>
        {
            var folder = Path.Combine(Scratch.Root, "reader-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            var model = Path.Combine(folder, "some-2B-Q4.gguf");
            File.WriteAllBytes(model, new byte[10]);
            using var without = new CogniCustos.Adapters.LlamaModelProvider(model);
            var before = CogniCustos.Adapters.LlamaModelProvider.ReaderFor(model) is null && !((IConstrainedModelProvider)without).HasReader;
            File.WriteAllBytes(Path.Combine(folder, "some-2B-Q4.reader"), new byte[10]);
            using var with = new CogniCustos.Adapters.LlamaModelProvider(model);
            return Task.FromResult(before && ((IConstrainedModelProvider)with).HasReader && MeaningReader.ReaderOutput is { ByReader: true, KeepsAlso: false, Fork.Of: "chat" } && MeaningReader.Output is { ByReader: false, KeepsAlso: true, Fork: null });
        });

        await All("only what the words say: a hope, another sort of work, two kinds in one name, the weather (12-26)",
            new("hoped", false, ["I hope the group meeting gets moved to 4"], [], ["has 2026-12-28 10:00-10:30 Dentist", "has 2026-12-29 15:00-16:00 Group meeting", "has 2027-01-08 09:00-11:00 ABC221 final exam", "due 2026-12-30 Lab report 3"]),
            new("not moved", false, ["the group meeting hasn't been moved to 4"], [], ["has 2026-12-28 10:00-10:30 Dentist", "has 2026-12-29 15:00-16:00 Group meeting", "has 2027-01-08 09:00-11:00 ABC221 final exam", "due 2026-12-30 Lab report 3"]),
            new("another work", false, ["the presentation moved to friday at 3pm"], [], ["has 2026-12-28 10:00-10:30 Dentist", "has 2026-12-29 15:00-16:00 Group meeting", "has 2027-01-08 09:00-11:00 ABC221 final exam", "due 2026-12-30 Lab report 3"]),
            new("another test", false, ["the quiz moved to friday at 3pm"], [], ["has 2026-12-28 10:00-10:30 Dentist", "has 2026-12-29 15:00-16:00 Group meeting", "has 2027-01-08 09:00-11:00 ABC221 final exam", "due 2026-12-30 Lab report 3"]),
            new("two kinds in one name", false, ["group meeting presentation moved to Friday 3pm"], [], ["has 2026-12-28 10:00-10:30 Dentist", "has 2026-12-29 15:00-16:00 Group meeting", "has 2027-01-08 09:00-11:00 ABC221 final exam", "due 2026-12-30 Lab report 3"]),
            new("two kinds in one name, zh", true, ["小组会的展示挪到周五下午三点了"], [], ["has 2026-12-28 10:00-10:30 看牙医", "has 2026-12-29 15:00-16:00 小组会", "due 2026-12-30 实验三报告"]),
            new("not finished", true, ["小组会没改到四点"], [], ["has 2026-12-28 10:00-10:30 看牙医", "has 2026-12-29 15:00-16:00 小组会", "due 2026-12-30 实验三报告"]),
            new("one hour more", true, ["小组会多开一个小时"], [], ["has 2026-12-29 15:00-17:00 小组会"]),
            new("last time said", true, ["上次说的小组会改到四点"], [], ["has 2026-12-29 16:00-17:00 小组会"]),
            new("the weather", false, ["it's going to rain on Monday, move the dentist to Tuesday"], [], ["has 2026-12-29 10:00-10:30 Dentist"]),
            new("the weather, zh", true, ["周一要下雨，把看牙医改到周二"], [], ["has 2026-12-29 10:00-10:30 看牙医"]),
            new("messed up", false, ["i think i messed up the interview"], [("i think i messed up the interview", "mean:order||Delete interview.")], ["has 2026-12-28 10:00-10:30 Dentist", "has 2026-12-29 15:00-16:00 Group meeting", "has 2027-01-08 09:00-11:00 ABC221 final exam", "due 2026-12-30 Lab report 3", "cards 0", "not No calendar entry"]),
            new("only a kind of work", false, ["the report is now due friday"], [], ["due 2027-01-01 Lab report 3"]));
        await All("hours in a row, one day for both, the next free part of a day, a day to be safe (12-26)",
            new("church, then lunch", false, ["church on sunday 9 to 10.30 then lunch with my aunt at 12"], [], ["card 2026-12-27 09:00-10:30 church", "card 2026-12-27 12:00-13:00 lunch with my aunt"]),
            new("church, then lunch, zh", true, ["周日九点到十点半做礼拜，然后十二点跟阿姨吃饭"], [], ["card 2026-12-27 09:00-10:30 做礼拜", "card 2026-12-27 12:00-13:00 跟阿姨吃饭"]),
            new("one day for both", false, ["dentist check at 9am then coffee with Mia at 3pm tomorrow"], [], ["card 2026-12-26 09:00-10:00 dentist check", "card 2026-12-26 15:00-16:00 coffee with Mia"]),
            new("one day for both, zh", true, ["上午九点看房然后下午两点上课，都是明天"], [], ["card 2026-12-26 09:00-10:00 看房", "card 2026-12-26 14:00-15:00 上课"]),
            new("no weekend", false, ["when is my next free afternoon that isnt weekend"], [], ["says Mon 28 Dec", "not Sat 26 Dec"]),
            new("no weekend, zh", true, ["最近哪个晚上有空，周末不算"], [], ["says 12月28日 周一", "not 12月26日 周六"]),
            new("to be safe", false, ["add a task: renew bus pass, due 11 jan", "put 9 jan to be safe"], [], ["card 2027-01-09 - renew bus pass"]),
            new("a day early", false, ["move lab report 3 a day early"], [], ["due 2026-12-29 Lab report 3"]),
            new("and the book", false, ["move lab report 3 a day early", "and library book by sunday"], [], ["due 2026-12-29 Lab report 3", "due 2026-12-27 Return library book"]),
            new("the day behind the thing", true, ["待办加一个：给导师发初稿，下周五"], [], ["card 2027-01-01 - 给导师发初稿"]),
            new("its end", false, ["the group meeting should end at 4.30"], [], ["has 2026-12-29 15:00-16:30 Group meeting"]),
            new("its end alone, zh", true, ["明天下午三点学车", "改成五点结束"], [], ["card 2026-12-26 15:00-17:00 学车"]),
            new("a block with a length", false, ["block 2 hours on Saturday from 10am for the speech draft"], [], ["card 2026-12-26 10:00-12:00 speech draft"]),
            new("that day", false, ["what day is New Year's Day", "hike on that day at 10am"], [], ["card 2027-01-01 10:00-11:00 hike"]),
            new("which of the two first", false, ["which comes first, the assignment or the midterm?"], [], ["says midterm", "says 8"], Plan: true),
            new("what is known of the total", false, ["i got 70 for quiz 1", "so where am i standing now"], [], ["says 3.5"], Plan: true));
        await All("a right reading is used: his cold and my day, put off, put there, a day early (12-26)",
            new("his cold, and my day", true, ["周六中午十二点跟阿凯吃烤肉", "他感冒了，下周六吧"], [("他感冒了，下周六吧", "mean:order|跟阿凯吃烤肉|把跟阿凯吃烤肉改到下周六。")], ["card 2027-01-02 12:00-13:00 跟阿凯吃烤肉"]),
            new("put off", true, ["周六中午十二点跟阿凯吃烤肉", "还是等他好了再说"], [("还是等他好了再说", "mean:order|跟阿凯吃烤肉|删掉跟阿凯吃烤肉。")], ["says 忽略", "cards 1"]),
            new("put there", false, ["when is my next free afternoon that isnt weekend", "put grocery run there, 4pm"], [("put grocery run there, 4pm", "mean:order|Mon 28 Dec|Add grocery run on Mon 28 Dec at 4pm.")], ["card 2026-12-28 16:00-17:00 grocery run"]),
            new("mornings only", false, ["add a call with my supervisor", "shes only free in the mornings on thurs", "10.30"], [("shes only free in the mornings on thurs", "mean:order|call with my supervisor|Add call with my supervisor on thursday morning.")], ["card 2026-12-31 10:30-11:30 call with my supervisor"]),
            new("a day early, read so", false, ["want to hand in lab report 3 a day early, change it in my list"], [("want to hand in lab report 3 a day early, change it in my list", "mean:order|Lab report 3|Move Lab report 3 one day earlier.")], ["due 2026-12-29 Lab report 3"]),
            new("one of two the same", true, ["期末考试那条重复了吧，删一条"], [("期末考试那条重复了吧，删一条", "mean:order|ABC221 期末考试|删掉ABC221 期末考试。")], ["says 删除要在日历页做"]));

        await All("an hour said without morning or afternoon: taken as is usual and said to be a guess, seven to nine is asked (12-27)",
            new("four", false, ["yoga on monday at 4"], [], ["card 2026-12-28 16:00-17:00 yoga", "says You did not say morning or afternoon"]),
            new("ten, and then the evening", false, ["yoga on monday at 10", "no, in the evening"], [], ["card 2026-12-28 22:00-23:00 yoga", "cards 1"]),
            new("four, zh", true, ["加瑜伽，周一四点"], [], ["card 2026-12-28 16:00-17:00 瑜伽", "says 没说上午还是下午"]),
            new("ten, and then the evening, zh", true, ["加瑜伽，周一十点", "晚上"], [], ["card 2026-12-28 22:00-23:00 瑜伽", "cards 1"]),
            new("half past eight is asked", false, ["add yoga on monday at 8:30"], [], ["cards 0", "says morning or the afternoon"]),
            new("half past eight is asked, zh", true, ["加瑜伽，周一8:30"], [], ["cards 0", "says 上午还是下午"]),
            new("a zero in front", false, ["add yoga on monday at 08:30"], [], ["card 2026-12-28 08:30-09:30 yoga", "not You did not say"]),
            new("the vet", false, ["vet on monday at 9"], [], ["card 2026-12-28 09:00-10:00 vet"]),
            new("a flight is asked", false, ["add my flight to penang monday at 5"], [], ["cards 0", "says morning or the afternoon"]),
            new("nine to five", false, ["shift on monday 9 to 5"], [], ["card 2026-12-28 09:00-17:00 shift", "not You did not say"]),
            new("ten to twelve", false, ["add yoga on monday from 10:00 to 12:00"], [], ["card 2026-12-28 10:00-12:00 yoga"]),
            new("eleven to half past twelve", false, ["add yoga on monday from 11 to 12.30"], [], ["card 2026-12-28 11:00-12:30 yoga"]),
            new("the last night of the year", true, ["加跨年倒数，12月31日11点"], [], ["card 2026-12-31 23:00-23:59 跨年倒数"]),
            new("today, only one still to come", false, ["yoga today at 6"], [], ["card 2026-12-25 18:00-19:00 yoga", "not You did not say"]));
        await All("changed and put down in the words students use: from hour to hour, the same one, time for a task, heard of, an end after midnight, the same again (12-27)",
            new("from ten to eleven", false, ["move the dentist at 10 to 11"], [], ["has 2026-12-28 11:00-11:30 Dentist"]),
            new("the same one", false, ["dentist on wed 30 dec at 11", "oh its the same dentist, just move it"], [], ["has 2026-12-30 11:00-11:30 Dentist", "cards 0"]),
            new("time for a task", false, ["Put lab report 3 for 3 to 4pm on monday"], [], ["card 2026-12-28 15:00-16:00 lab report 3", "due 2026-12-30 Lab report 3"]),
            new("heard of", false, ["I heard the group meeting moved to Saturday, please change it"], [], ["has 2026-12-29 15:00-16:00 Group meeting", "says To confirm"]),
            new("a new name and a new hour", false, ["rename the dentist to check-up and make it 11 am"], [], ["has 2026-12-28 11:00-11:30 check-up"]),
            new("an end after midnight", false, ["film night on sunday from 10pm", "make it end at 12.30am"], [], ["card 2026-12-27 22:00-23:59 film night", "says 00:30"]),
            new("an end after midnight, zh", true, ["加看电影，周日晚上十点", "看到零点半"], [], ["card 2026-12-27 22:00-23:59 看电影"]),
            new("the same again", false, ["add study on sunday from 10am to 12pm", "same again on monday"], [], ["card 2026-12-28 10:00-12:00 study", "cards 2"]),
            new("no table at eight", true, ["加跨年聚餐，12月31日晚上八点", "跨年聚餐订不到八点的位子，换九点吧"], [], ["card 2026-12-31 21:00-22:00 跨年聚餐", "cards 1"]),
            new("whose exam it is", true, ["小北周二要考试，会往后放两天行不行，改一下"], [], ["has 2027-01-08 09:00-11:00 ABC221 期末考试", "says 小组会"]),
            new("the next tuesday", true, ["记下下礼拜二下午三点理发"], [], ["card 2026-12-29 15:00-16:00 理发"]),
            new("asked along", true, ["石头喊我周日晚上八点打乒乓"], [], ["card 2026-12-27 20:00-21:00 和石头打乒乓"]),
            new("twice or not", true, ["小组会那条我是不是记重了"], [], ["says 只有一条"]),
            new("half handed in", true, ["实验三报告交了一半"], [], ["says 先不标完成", "due 2026-12-30 实验三报告"]),
            new("a holiday", false, ["Is 1 January a holiday?"], [], ["says New Year's Day"]),
            new("in time or not", false, ["what time is the group meeting, I finish class at 2:30, can I make it?"], [], ["says 15:00", "says 30 minutes", "cards 0"]),
            new("in time or not, zh", true, ["我两点半下课，赶得上小组会吗"], [], ["says 30 分钟", "cards 0"]),
            new("could it go to", false, ["could the group meeting go to Thursday?"], [], ["has 2026-12-31 15:00-16:00 Group meeting"]));
        await All("sums from the course plan: before the final, half of a part, the least, between two parts, which weeks, what the late rule does not say (12-27)",
            new("before the final", false, ["how much is everything before the final worth together"], [], ["says 50%"], Plan: true),
            new("half of a part", false, ["how many points is half of the assignment"], [], ["says 10 marks"], Plan: true),
            new("the least", false, ["which part is worth the least"], [], ["says 5%"], Plan: true),
            new("between two", false, ["how long is it between quiz 1 and the midterm"], [], ["says 3 weeks"], Plan: true),
            new("the same week", false, ["is quiz 1 in the same week as the midterm"], [], ["says No", "says week 5"], Plan: true),
            new("how much more", false, ["how much more is the final worth than the midterm"], [], ["says 30%"], Plan: true),
            new("weekends", false, ["do weekends count for the late penalty"], [], ["says does not say"], Plan: true),
            new("which weeks", false, ["which weeks have a quiz"], [], ["says 5", "says 14"], Plan: true),
            new("before the final, zh", true, ["期末之前一共占多少"], [], ["says 50%"], Plan: true),
            new("between two, zh", true, ["小测一和期中隔几周"], [], ["says 3 周"], Plan: true),
            new("the same week, zh", true, ["小测一和期中在同一周吗"], [], ["says 没有"], Plan: true),
            new("weekends, zh", true, ["迟交周末算不算"], [], ["says 没有写"], Plan: true));
        await All("several things in one sentence, each checked against its own part (12-26, 12-27)",
            new("asked and put down", false, ["whats on tuesday and add gym on wednesday at 6pm"], [("whats on tuesday and add gym on wednesday at 6pm", "mean:order||What is on Tuesday?//Add gym on Wednesday at 6pm.")], ["card 2026-12-30 18:00-19:00 gym", "cards 1", "says Group meeting"]),
            new("two questions", false, ["when is the dentist, and what do i have to hand in next week"], [("when is the dentist, and what do i have to hand in next week", "mean:ask||When is Dentist?//What is due next week?")], ["says 10:00", "says Lab report 3", "cards 0"]),
            new("two changes", true, ["看牙医改到周三十一点，小组会往后挪一个小时"], [("看牙医改到周三十一点，小组会往后挪一个小时", "mean:order||把看牙医改到周三上午十一点。//把小组会推迟一个小时。")], ["has 2026-12-30 11:00-11:30 看牙医", "has 2026-12-29 16:00-17:00 小组会"]),
            new("done and put down", true, ["书还了，周日下午三点约了理发"], [("书还了，周日下午三点约了理发", "mean:order||标记还图书馆的书完成。//加理发，周日下午三点。")], ["card 2026-12-27 15:00-16:00 理发"]));
        await Check("the book of solved examples: five stand in front of a sentence, the nearest last, and none at all when none is wanted", () =>
        {
            var en = ExampleBook.For(false, "push it back half an hour", null, []);
            var zh = ExampleBook.For(true, "推迟半小时吧", null, []);
            var none = ExampleBook.For(false, "push it back half an hour", null, [], 0);
            var fine = none.Length == 0 && en.Length is > 200 and < 6000 && zh.Length is > 100 and < 5000 && System.Text.RegularExpressions.Regex.Matches(en, "\"say\"").Count == 5 && System.Text.RegularExpressions.Regex.Matches(zh, "\"say\"").Count == 5
                && !en.Contains("Dentist", StringComparison.Ordinal) && !zh.Contains("看牙医", StringComparison.Ordinal);
            if (!fine) Console.WriteLine($"      {none.Length} | {en.Length} | {zh.Length} | {en.Replace("\n", " / ")}");
            return Task.FromResult(fine);
        });

        await All("words of every day for hours, lengths, days and reminders, read by the rules (12-27)",
            new("half an hour the other way", true, ["把小组会提前半个钟"], [], ["has 2026-12-29 14:30-15:30 小组会"]),
            new("an hour and a half", true, ["把看牙医延后个半钟"], [], ["has 2026-12-28 11:30-12:00 看牙医"]),
            new("two bells long", true, ["小组会要开两个钟"], [], ["has 2026-12-29 15:00-17:00 小组会"]),
            new("the weekday said another way", true, ["拜三晚上八点跟阿明吃饭"], [], ["card 2026-12-30 20:00-21:00 跟阿明吃饭"]),
            new("when, said another way", true, ["小组会几时开始？"], [], ["says 15:00"]),
            new("half four", false, ["move the group meeting to half four"], [], ["has 2026-12-29 16:30-17:30 Group meeting"]),
            new("half hr", false, ["move the group meeting half hr earlier"], [], ["has 2026-12-29 14:30-15:30 Group meeting"]),
            new("four figures behind the day", false, ["study group fri 1430"], [], ["card 2027-01-01 14:30-15:30 study group"]),
            new("four figures behind the day, moved", false, ["push the group meeting to tues 1630"], [], ["has 2026-12-29 16:30-17:30 Group meeting"]),
            new("a number of words is no hour", false, ["essay fri 1500 words"], [], ["cards 0"], Word: "OK."),
            new("the reminder earlier, not the meeting", true, ["小组会几点", "记得提早一个小时提醒我出发"], [], ["has 2026-12-29 15:00-16:00 小组会", "says 提前多久提醒"]),
            new("call me earlier, zh", true, ["小组会提早一小时叫我"], [], ["has 2026-12-29 15:00-16:00 小组会", "says 提前多久提醒"]),
            new("wake me earlier", false, ["wake me up an hour earlier for the dentist"], [], ["has 2026-12-28 10:00-10:30 Dentist", "says How early a reminder comes"]),
            new("call me before", false, ["when is the group meeting", "call me an hour before"], [], ["has 2026-12-29 15:00-16:00 Group meeting", "says How early a reminder comes"]),
            new("later, behind a card", false, ["movie with Tess on Sunday 7pm", "bit later lah, 8.30pm"], [], ["card 2026-12-27 20:30-21:30 movie with Tess", "cards 1"]));

        await All("marks of the course plan: late by the hour, without a part, with several marks given (12-27)",
            new("late, by the rule", false, ["how much do i lose if the assignment is 2 days late"], [], ["says 20%"], Plan: true),
            new("full marks said in words", false, ["what do i need in the final for 70 overall with full marks in everything else"], [("what do i need in the final for 70 overall with full marks in everything else", "mean:ask|ABC221|What do I need in the final exam to get 70 overall with full marks in the other parts?")], ["says 40"], Plan: true));

        await All("questions and additions in the model's own words, put into the words the program carries out (12-27)",
            new("two things, do they overlap", false, ["does the dentist clash with the group meeting"], [("does the dentist clash with the group meeting", "mean:ask||Does Dentist clash with Group meeting?")], ["says they don't overlap", "cards 0"]),
            new("two things, do they overlap, zh", true, ["看牙医跟小组会撞不撞"], [("看牙医跟小组会撞不撞", "mean:ask||看牙医跟小组会冲突吗？")], ["says 不撞", "cards 0"]),
            new("which of the exams is the last", false, ["which exam is last"], [("which exam is last", "mean:ask||Which exam is last?")], ["says ABC221 final exam", "cards 0"]),
            new("a whole day kept free", false, ["keep friday free for me"], [("keep friday free for me", "mean:order||Add keep free on Friday.")], ["card 2027-01-01 - keep free"]),
            new("somebody else does it, at an hour", false, ["i'm getting my resume checked on monday at 2, note it"], [("i'm getting my resume checked on monday at 2, note it", "mean:order||Add a task: get my resume checked, due Monday at 2.")], ["card 2026-12-28 14:00-15:00 get my resume checked"]),
            new("half a sentence is no name", true, ["考完周一就解放了想想都开心"], [("考完周一就解放了想想都开心", "mean:chat||")], ["cards 0", "not 几点"]),
            new("the hour in words", false, ["am i free on monday at ten"], [("am i free on monday at ten", "mean:ask||Am I free on Monday at ten?")], ["says Dentist"]));

        await All("a change as the model wrote it, put right by what was said and by the line of the thing (12-27)",
            new("both ends in one sentence", false, ["group meeting is from 4 till half five now"], [("group meeting is from 4 till half five now", "mean:order||Move Group meeting to 4.//Make Group meeting end at half five.")], ["has 2026-12-29 16:00-17:30 Group meeting"]),
            new("it still finishes the same time", false, ["the group meeting starts at half two but it still finishes the same time"], [("the group meeting starts at half two but it still finishes the same time", "mean:order||Move Group meeting to 2:30.//Make Group meeting end at 4 pm.")], ["has 2026-12-29 14:30-16:00 Group meeting"]),
            new("longer", false, ["make the group meeting an hour longer"], [("make the group meeting an hour longer", "mean:order||Make Group meeting an hour longer.")], ["has 2026-12-29 15:00-17:00 Group meeting"]),
            new("told once more, and no reminder", false, ["remind me again when the dentist is"], [("remind me again when the dentist is", "mean:order||Remind me again when Dentist is.")], ["says 10:00", "cards 0"]),
            new("own lateness moves nothing", true, ["小组会我会晚到半个小时"], [("小组会我会晚到半个小时", "mean:order||把小组会推迟半小时。")], ["has 2026-12-29 15:00-16:00 小组会", "cards 0"]),
            new("this hour, not that one", false, ["dentist is at 11 not 10"], [("dentist is at 11 not 10", "mean:order||Move Dentist to 11.")], ["has 2026-12-28 11:00-11:30 Dentist"]),
            new("the other way round", false, ["push the group meeting an hour later", "wait its an hour earlier not later, i read it wrong"], [("push the group meeting an hour later", "mean:order|Group meeting|Move Group meeting an hour later."), ("wait its an hour earlier not later, i read it wrong", "mean:order|Group meeting|Move Group meeting an hour earlier.")], ["has 2026-12-29 14:00-15:00 Group meeting"]),
            new("a name with a small word in it", false, ["add Flight to Kuching on sunday from 4.55 pm to 6.15 pm", "departs 5.55 now, lands 7.15"], [("departs 5.55 now, lands 7.15", "mean:order|Flight to Kuching|Move Flight to Kuching to 5.55.//Make Flight to Kuching end at 7.15.")], ["card 2026-12-27 17:55-19:15 Flight to Kuching", "cards 1"]),
            new("which one, in brackets", true, ["小组会地点换到图书馆"], [("小组会地点换到图书馆", "mean:order||小组会（12月29日 周二）的地点写图书馆。")], ["says 图书馆", "not 没有找到"]));

        await All("agreed to in the middle of a sentence, and in place of \"it\" (12-27)",
            new("the day once more, and do it", false, ["could the group meeting go on wednesday?", "wednesday right ok yeah do it"], [("could the group meeting go on wednesday?", "mean:order|Group meeting|Move Group meeting to Wednesday."), ("wednesday right ok yeah do it", "mean:chat|Group meeting|")], ["has 2026-12-30 15:00-16:00 Group meeting"]),
            new("ok move it", false, ["they said the group meeting could go on wednesday", "ok move it"], [("they said the group meeting could go on wednesday", "mean:order|Group meeting|Move Group meeting to Wednesday."), ("ok move it", "mean:chat|Group meeting|")], ["has 2026-12-30 15:00-16:00 Group meeting"]),
            new("another day is no agreement", false, ["could the group meeting go on wednesday?", "thursday right ok yeah do it"], [("could the group meeting go on wednesday?", "mean:order|Group meeting|Move Group meeting to Wednesday."), ("thursday right ok yeah do it", "mean:chat|Group meeting|")], ["has 2026-12-29 15:00-16:00 Group meeting"]));

        await All("one spelling for the short words of a chat, before any rule reads them (12-27)",
            new("wed, p.m. and pls", false, ["move the group meeting to wed 4 p.m. pls"], [("move the group meeting to wed 4 p.m. pls", "mean:order||Move Group meeting to wed 4 p.m.")], ["has 2026-12-30 16:00-17:00 Group meeting"]),
            new("half four, with a full stop", false, ["move the group meeting to half four."], [("move the group meeting to half four.", "mean:order||Move Group meeting to half four.")], ["has 2026-12-29 16:30-17:30 Group meeting"]),
            new("the third day, as it is said here", true, ["把小组会改到拜三下午四点钟。"], [("把小组会改到拜三下午四点钟。", "mean:order||把小组会改到拜三下午四点钟。")], ["has 2026-12-30 16:00-17:00 小组会"]),
            new("a name keeps its own spelling", false, ["add SAT prep on sunday at 4 pm"], [("add SAT prep on sunday at 4 pm", "mean:order||Add SAT prep on Sunday at 4 pm.")], ["card 2026-12-27 16:00-17:00 SAT prep"]));

        await All("looked at once more before it is written: the student's own words against the reading (12-27)",
            new("two lengths, and one of them heard", true, ["小组会那天组长说提前一小时集合收工也提前两小时"], [("小组会那天组长说提前一小时集合收工也提前两小时", "mean:order||把小组会提前两小时。")], ["has 2026-12-29 15:00-16:00 小组会"]),
            new("put in, and nothing moved", false, ["when is the dentist", "so saturday at ten then put it in"], [("so saturday at ten then put it in", "mean:order|Dentist|Move Dentist to Saturday at ten.")], ["has 2026-12-28 10:00-10:30 Dentist"]),
            new("somebody asks for it", false, ["my tutor's asking for the group meeting on wednesday instead"], [("my tutor's asking for the group meeting on wednesday instead", "mean:order||Move Group meeting to Wednesday.")], ["has 2026-12-29 15:00-16:00 Group meeting"]),
            new("not settled", true, ["小组会改周三还是周四啊"], [("小组会改周三还是周四啊", "mean:order||把小组会改到周四。")], ["has 2026-12-29 15:00-16:00 小组会"]),
            new("another thing with an hour", false, ["what time is the dentist", "bed at 9 that night instead"], [("bed at 9 that night instead", "mean:order|Dentist|Move Dentist to 9 pm.")], ["has 2026-12-28 10:00-10:30 Dentist"]),
            new("what it was and is no more", false, ["make the group meeting 30 min not an hour"], [("make the group meeting 30 min not an hour", "mean:order||Make Group meeting 30 minutes long.")], ["has 2026-12-29 15:00-15:30 Group meeting"]),
            new("taken back in the same breath", true, ["小组会别三点了，四点，哦不，四点半"], [("小组会别三点了，四点，哦不，四点半", "mean:order||把小组会改到四点半。")], ["has 2026-12-29 16:30-17:30 小组会"]),
            new("at noon, and not at night", true, ["小组会改中午了 十一点半"], [("小组会改中午了 十一点半", "mean:order||把小组会改到十一点半。")], ["has 2026-12-29 11:30-12:30 小组会"]),
            new("the end went along", false, ["push the group meeting an hour later", "end also later 1 hour"], [("push the group meeting an hour later", "mean:order||Move Group meeting an hour later."), ("end also later 1 hour", "mean:order|Group meeting|Make Group meeting 1 hour longer.")], ["has 2026-12-29 16:00-17:00 Group meeting"]),
            new("a question with 'too' moves nothing", false, ["move the group meeting to wednesday at 4pm", "is that ok for the dentist too"], [("is that ok for the dentist too", "mean:chat||")], ["has 2026-12-30 16:00-17:00 Group meeting", "has 2026-12-28 10:00-10:30 Dentist"]));

        await All("course plan: a test that is missed (12-27)",
            new("the midterm", false, ["what happens if i miss the midterm"], [("what happens if i miss the midterm", "mean:ask||What happens if I miss the midterm?")], ["says a sentence about missing the midterm", "says ask your lecturer"], Plan: true),
            new("the final, zh", true, ["期末缺考怎么办"], [("期末缺考怎么办", "mean:ask||期末缺考怎么办？")], ["says 写缺席期末的句子", "says 问老师"], Plan: true),
            new("handed in late is another rule", false, ["what if i miss the assignment deadline"], [("what if i miss the assignment deadline", "mean:ask||What happens if the assignment is late?")], ["says 10%"], Plan: true));

        await All("meaning: a start and an end that move each by itself, how long it was before, \"every\" in a name (12-27)",
            new("start and end, zh", true, ["小组会提前一小时开始，提前半小时结束"], [], ["has 2026-12-29 14:00-15:30 小组会"]),
            new("start and end", false, ["group meeting starts half an hour earlier and ends an hour later"], [], ["has 2026-12-29 14:30-17:00 Group meeting"]),
            new("instead of an hour", false, ["make the group meeting 45 minutes instead of an hour"], [], ["has 2026-12-29 15:00-15:45 Group meeting"]),
            new("no hour needed, zh", true, ["小组会开半个小时就行，不用一个小时"], [], ["has 2026-12-29 15:00-15:30 小组会"]),
            new("every window", false, ["add clean every window on tuesday at 6pm"], [], ["card 2026-12-29 18:00-19:00 clean every window"]),
            new("every thursday", false, ["add yoga every thursday at 7pm"], [], ["card 2026-12-31 19:00-20:00 yoga"]),
            new("a room with a dot", false, ["set the place of the group meeting to room 3.14"], [], ["says room 3.14", "not 3:14", "has 2026-12-29 15:00-16:00 Group meeting"]));

        await All("meaning: what the program works out beside a trained reader (12-27)",
            new("the alarm is of that day, zh", true, ["小组会几点", "那闹钟一点半"], [("那闹钟一点半", "mean:order|小组会|加闹钟，一点半。")], ["card 2026-12-29 13:30-14:30 闹钟"], Trained: true),
            new("the evening before", false, ["when is the dentist", "can you add take photos of every room the evening before at six"], [("can you add take photos of every room the evening before at six", "mean:order|Dentist|Add take photos of every room on Tue 29 Dec at 6 pm.")], ["card 2026-12-27 18:00-19:00 take photos of every room"], Trained: true),
            new("a room and no hour", false, ["group meeting is on tuesday yes? they change room, now 3.14"], [("group meeting is on tuesday yes? they change room, now 3.14", "mean:order||Move Group meeting to 3.14.")], ["says 3.14", "not 3:14", "has 2026-12-29 15:00-16:00 Group meeting"], Trained: true),
            new("online, zh", true, ["那个小组会改线上了"], [("那个小组会改线上了", "mean:order|小组会|小组会改线上。")], ["says 线上"], Trained: true),
            new("told and not asked, zh", true, ["前台说看牙医周二就行 还是那个时间去"], [("前台说看牙医周二就行 还是那个时间去", "mean:order||把看牙医改到周二。")], ["card 2026-12-29 10:00-10:30 看牙医", "has 2026-12-28 10:00-10:30 看牙医"], Trained: true),
            new("free after lunch then", false, ["so im free after lunch on tuesday then"], [("so im free after lunch on tuesday then", "mean:chat||")], ["says 15:00"], Trained: true),
            new("queued until twenty to nine, zh", true, ["小组会人太多我们组排到四点四十了你改改"], [("小组会人太多我们组排到四点四十了你改改", "mean:order||把小组会的结束时间改到四点四十。")], ["not 15:00–16:40"], Trained: true));

        await All("meaning: what somebody else said, an hour alone and \"as usual\" are shown and not written (12-27)",
            new("the landlord, zh", true, ["小组会几点", "房东讲他周二在外地，周三下午才回来"], [("房东讲他周二在外地，周三下午才回来", "mean:order|小组会|把小组会改到周三。")], ["has 2026-12-29 15:00-16:00 小组会"]),
            new("they ask, zh", true, ["牙医诊所问周二早上可以不"], [("牙医诊所问周二早上可以不", "mean:order||把看牙医改到周二。")], ["has 2026-12-28 10:00-10:30 看牙医"]),
            new("as usual", false, ["can the group meeting end at 4.30 pm instead", "and begin at the usual time"], [("and begin at the usual time", "mean:order|Group meeting|Move Group meeting to 4.30.")], ["has 2026-12-29 15:00-16:30 Group meeting"]),
            new("an hour alone", false, ["how long is the group meeting", "9.15"], [("9.15", "mean:order|Group meeting|Move Group meeting to 9.15.")], ["has 2026-12-29 15:00-16:00 Group meeting"]),
            new("an hour alone, and it was asked", false, ["move the group meeting to the evening", "7"], [("7", "mean:order|Group meeting|Move Group meeting to 7.")], ["has 2026-12-29 19:00-20:00 Group meeting"]),
            new("the teacher moves it", false, ["the lecturer said the group meeting is moved to wednesday"], [("the lecturer said the group meeting is moved to wednesday", "mean:order||Move Group meeting to Wednesday.")], ["has 2026-12-30 15:00-16:00 Group meeting"]));

        await All("meaning: two tasks without a last day, a weekend beside a holiday, parts added up, and what the third exam found (12-27)",
            new("two tasks", false, ["add a task to buy detergent", "also add buy bin bags", "skip the bin bags, we still have some", "sunday"],
                [("add a task to buy detergent", "mean:order||Add a task: buy detergent."), ("also add buy bin bags", "mean:order||Add a task: buy bin bags."), ("skip the bin bags, we still have some", "mean:order|buy bin bags|Delete buy bin bags."), ("sunday", "mean:order|buy detergent|Move the deadline of buy detergent to Sunday.")],
                ["cards 1", "card 2026-12-27 - buy detergent"], Trained: true),
            new("the first one is still asked about, zh", true, ["加个任务交论文", "再提醒我周一寄快递", "周三"],
                [("加个任务交论文", "mean:order||加个任务：交论文。"), ("再提醒我周一寄快递", "mean:order||加个任务：寄快递，周一截止。"), ("周三", "mean:order|交论文|把交论文的截止改到周三。")],
                ["cards 2", "card 2026-12-28 - 寄快递", "card 2026-12-30 - 交论文"], Trained: true),
            new("the second one is there already, zh", true, ["加个任务交论文", "再提醒我周一还书"], [("加个任务交论文", "mean:order||加个任务：交论文。"), ("再提醒我周一还书", "mean:order||加个任务：还书，周一截止。")], ["says 已经有这一条", "says 「交论文」什么时候截止", "cards 0"], Trained: true),
            new("two things and two days", false, ["photoshoot fri 1 jan 4pm n rehearsal thurs 6pm"], [("photoshoot fri 1 jan 4pm n rehearsal thurs 6pm", "mean:order||Add photoshoot on fri at 4pm.//Add rehearsal on thurs at 6pm.")],
                ["cards 2", "card 2027-01-01 16:00-17:00 photoshoot", "card 2026-12-31 18:00-19:00 rehearsal"], Trained: true),
            new("the weekend after it", false, ["whats happening the weekend after new year", "camping trip then, sat"], [("camping trip then, sat", "mean:order|Sat 2 Jan|Add camping trip on Saturday.")], ["says Sat 2 Jan"], Trained: true),
            new("the weekend after it, zh", true, ["元旦后的那个周末有什么"], [], ["says 1月2日", "says 1月3日", "not 1月4日"], Trained: true),
            new("added up", false, ["how much are the assignment and both quizzes worth together"], [], ["says 30% in all", "plain 0"], Plan: true, Trained: true),
            new("added up, zh", true, ["作业、两次小测和期中一共占多少"], [], ["says 一共 50%", "plain 0"], Plan: true, Trained: true),
            new("weeks between, zh", true, ["期中考完离小测二还有几周"], [("期中考完离小测二还有几周", "mean:ask||期中考试和小测二之间隔几周？")], ["says 隔 6 周"], Plan: true, Trained: true),
            new("it cannot stay, and an hour", false, ["the dentist cant do 10", "11"], [("the dentist cant do 10", "mean:chat|Dentist|"), ("11", "mean:order|Dentist|Move Dentist to 11.")], ["has 2026-12-28 11:00-11:30 Dentist"], Trained: true),
            new("the student decides, zh", true, ["牙医说十点满了", "那就十一点"], [("牙医说十点满了", "mean:chat|看牙医|"), ("那就十一点", "mean:order|看牙医|把看牙医改到十一点。")], ["has 2026-12-28 11:00-11:30 看牙医"], Trained: true),
            new("it told its own instruction", false, ["only one? leave it la"], [("only one? leave it la", "mean:chat||")], ["says leave it", "not per turn", "not language of your"], Word: "Okay, we can leave it as it is. I will proceed with only one action per turn. I will also ensure the response is in the language of your question."));

        // the reader says how sure it is that words are talk; where it is not, what else they may be is looked at, and only shown
        await All("meaning: talk the reader is not sure of, and a change that is agreed to (12-27)",
            new("an end that is told", true, ["小组会开完大概五点"], [("小组会开完大概五点", "mean:chat||~0.50~order|小组会|把小组会的结束时间改到五点。")], ["has 2026-12-29 15:00-16:00 小组会", "says 17:00", "says 确认"], Trained: true),
            new("the same place", false, ["Set the place of Group meeting to M3.", "same room huh"], [("same room huh", "mean:chat||~0.60~ask|Group meeting|Where is Group meeting?")], ["says M3"], Trained: true),
            new("called off, in other words", false, ["grounds frozen, no group meeting tuesday"], [("grounds frozen, no group meeting tuesday", "mean:chat||~0.93~order|Group meeting|Delete Group meeting.")], ["has 2026-12-29 15:00-16:00 Group meeting", "says Calendar"], Trained: true),
            new("sure enough that it is talk", true, ["小组会开完大概很晚"], [("小组会开完大概很晚", "mean:chat||~0.97~ask|小组会|小组会几点结束？")], ["has 2026-12-29 15:00-16:00 小组会", "cards 0"], Trained: true),
            new("an hour nobody said", false, ["the group meeting ends whenever"], [("the group meeting ends whenever", "mean:chat||~0.60~order|Group meeting|Make Group meeting end at 5 pm.")], ["has 2026-12-29 15:00-16:00 Group meeting", "cards 0", "not 17:00"], Trained: true),
            new("a note nobody asked for", true, ["小组会没有投影 只有白板"], [("小组会没有投影 只有白板", "mean:chat||~0.60~order|小组会|小组会的备注写只有白板。")], ["not 记在今天页", "cards 0"], Trained: true),
            new("yes, change it", false, ["dentist said come 15 mins before my slot", "so change it or not? yes change"], [("dentist said come 15 mins before my slot", "mean:order|Dentist|Move Dentist 15 minutes earlier."), ("so change it or not? yes change", "mean:order|Dentist|Move Dentist 15 minutes earlier.")], ["has 2026-12-28 09:45-10:30 Dentist", "cards 0"], Trained: true),
            new("yes, change it, zh", true, ["牙医说让我提前一刻钟到", "好那就改吧"], [("牙医说让我提前一刻钟到", "mean:order|看牙医|把看牙医提前15分钟。"), ("好那就改吧", "mean:order|看牙医|把看牙医提前15分钟。")], ["has 2026-12-28 09:45-10:30 看牙医", "cards 0"], Trained: true));   // to be there earlier: the end stays, and the card in front of it goes

        // hours and days that follow from the calendar are counted by the program; words that settle nothing change nothing (12-27)
        await All("meaning: what the program counts itself, words that are not settled, an undo of one thing (12-27)",
            new("straight after it", false, ["library straight after the dentist for 2 hours"], [("library straight after the dentist for 2 hours", "mean:order|Dentist|Add library on Monday for 2 hours.")], ["card 2026-12-28 10:30-12:30 library"], Trained: true),
            new("straight after it, zh", true, ["看完牙接着去图书馆两个钟"], [("看完牙接着去图书馆两个钟", "mean:order|看牙医|加图书馆，周一，两小时。")], ["card 2026-12-28 10:30-12:30 图书馆"], Trained: true),
            new("one end moves", false, ["group meeting starts half an hour later but finishes when it did"], [("group meeting starts half an hour later but finishes when it did", "mean:order|Group meeting|Move Group meeting half an hour later.//Make Group meeting end at 4 pm.")], ["has 2026-12-29 15:30-16:00 Group meeting"], Trained: true),
            new("the last day said", false, ["push the group meeting to wednesday, no thursday"], [("push the group meeting to wednesday, no thursday", "mean:order|Group meeting|Move Group meeting to Wednesday.")], ["has 2026-12-31 15:00-16:00 Group meeting"], Trained: true),
            new("the day it is not, zh", true, ["小组会改到周三，不是周四"], [("小组会改到周三，不是周四", "mean:order|小组会|把小组会改到周三。")], ["has 2026-12-30 15:00-16:00 小组会"], Trained: true),
            new("until after midnight", false, ["group meeting now runs til half past 1 in the morning"], [("group meeting now runs til half past 1 in the morning", "mean:order|Group meeting|Make Group meeting end at 1:30 am.")], ["says 23:59", "not 01:30"], Trained: true),
            new("one of two goes back", false, ["dentist to 11 and the group meeting to wednesday", "no put the dentist back"],
                [("dentist to 11 and the group meeting to wednesday", "mean:order||Move Dentist to 11 am.//Move Group meeting to Wednesday."), ("no put the dentist back", "mean:order|Dentist|Undo the change to Dentist.")],
                ["has 2026-12-28 10:00-10:30 Dentist", "has 2026-12-30 15:00-16:00 Group meeting"], Trained: true),
            new("hearsay and a plain order", false, ["bus strike on tuesday apparently. move our group meeting to thursday 3pm"], [("bus strike on tuesday apparently. move our group meeting to thursday 3pm", "mean:order|Group meeting|Move Group meeting to Thursday at 3 pm.")], ["has 2026-12-31 15:00-16:00 Group meeting"], Trained: true),
            new("nothing is settled", false, ["group meeting maybe thurs or next tue, they arent sure yet"], [("group meeting maybe thurs or next tue, they arent sure yet", "mean:chat|Group meeting|")], ["has 2026-12-29 15:00-16:00 Group meeting", "cards 0"], Trained: true),
            new("words for the others, zh", true, ["给组员写句话 小组会改十点了"], [("给组员写句话 小组会改十点了", "mean:text||给组员写一句话：小组会改到十点。")], ["has 2026-12-29 15:00-16:00 小组会", "cards 0"], Word: "大家好，小组会改到十点，请准时到。", Trained: true),
            new("the words of a message, zh", true, ["那两个字后面加周三"], [("那两个字后面加周三", "mean:order|小组会|把小组会改到周三。")], ["has 2026-12-29 15:00-16:00 小组会"], Trained: true),
            new("which days are free", false, ["which days are free between now and my final"], [("which days are free between now and my final", "mean:ask||Which days between now and ABC221 final are free?")], ["says Days with nothing on", "says Thu 7 Jan", "cards 0"], Trained: true),
            new("which days are free, zh", true, ["从今天到期末考试中间哪几天全空"], [("从今天到期末考试中间哪几天全空", "mean:ask||从今天到ABC221 期末考试中间哪几天有空？")], ["says 整天没有安排的有", "says 1月7日", "cards 0"], Trained: true),
            new("another thing first", false, ["add a task to buy detergent", "move the dentist to 11 am", "sunday"],
                [("add a task to buy detergent", "mean:order||Add a task: buy detergent."), ("move the dentist to 11 am", "mean:order|Dentist|Move Dentist to 11 am."), ("sunday", "mean:order|buy detergent|Move the deadline of buy detergent to Sunday.")],
                ["has 2026-12-28 11:00-11:30 Dentist", "card 2026-12-27 - buy detergent"], Trained: true),
            new("nothing to take back, zh", true, ["还是别删，小组会结束时间改四点半"], [("还是别删，小组会结束时间改四点半", "mean:order|小组会|撤销刚才的改动。//把小组会的结束时间改到四点半。")], ["has 2026-12-29 15:00-16:30 小组会"], Trained: true),
            new("the day before the name", false, ["finish tuesdays group meeting at half 4"], [("finish tuesdays group meeting at half 4", "mean:order|Group meeting|Make Tuesday's Group meeting end at 4:30 pm.")], ["has 2026-12-29 15:00-16:30 Group meeting", "cards 0"], Trained: true));

        await All("meaning: taken back, noon, which day is the fullest, a plan for one thing, what lies before and after (12-27)",
            new("back to its old day", false, ["move the group meeting to wednesday", "no leave it on tuesday"], [("move the group meeting to wednesday", "mean:order|Group meeting|Move Group meeting to Wednesday."), ("no leave it on tuesday", "mean:order|Group meeting|Move Group meeting to Tuesday.")], ["has 2026-12-29 15:00-16:00 Group meeting", "cards 0"], Trained: true),
            new("back to its old hour, zh", true, ["看牙医改到十一点", "还是十点吧"], [("看牙医改到十一点", "mean:order|看牙医|把看牙医改到十一点。"), ("还是十点吧", "mean:order|看牙医|把看牙医改到十点。")], ["has 2026-12-28 10:00-10:30 看牙医", "cards 0"], Trained: true),
            new("the end stays, zh", true, ["小组会三点半开始", "结束时间照旧"], [("小组会三点半开始", "mean:order|小组会|把小组会改到三点半。"), ("结束时间照旧", "mean:order|小组会|把小组会的结束时间改到四点。")], ["has 2026-12-29 15:30-16:00 小组会"], Trained: true),
            new("taken back while it waits", false, ["sam wants the group meeting on wednesday", "undo that"], [("sam wants the group meeting on wednesday", "mean:order|Group meeting|Move Group meeting to Wednesday."), ("undo that", "mean:order|Group meeting|Undo the last change.")], ["has 2026-12-29 15:00-16:00 Group meeting", "cards 0", "says stays as it was"], Trained: true),
            new("nothing to undo", false, ["when is the dentist", "undo that"], [("when is the dentist", "mean:ask|Dentist|When is Dentist?"), ("undo that", "mean:order|Dentist|Undo the last change.")], ["has 2026-12-28 10:00-10:30 Dentist", "says Nothing was changed in this chat"], Trained: true),
            new("noon is twelve, and said so", false, ["move the group meeting to wednesday lunchtime"], [("move the group meeting to wednesday lunchtime", "mean:order|Group meeting|Move Group meeting to Wednesday at lunchtime.")], ["has 2026-12-29 15:00-16:00 Group meeting", "says I took 12:00"], Trained: true),
            new("noon, and then twelve, zh", true, ["小组会挪到周三中午", "就十二点吧"], [("小组会挪到周三中午", "mean:order|小组会|把小组会改到周三中午。"), ("就十二点吧", "mean:order|小组会|把小组会改到周三中午十二点。")], ["has 2026-12-30 12:00-13:00 小组会", "cards 0"], Trained: true),
            new("the fullest day", false, ["what's my busiest day in the next 7 days"], [("what's my busiest day in the next 7 days", "mean:ask||Which day is the busiest in the next 7 days?")], ["says Mon 28 Dec", "says Return library book"], Trained: true),
            new("which is longer", false, ["which one takes longer, the dentist or the group meeting"], [("which one takes longer, the dentist or the group meeting", "mean:ask||Which is longer, Dentist or Group meeting?")], ["says Group meeting", "not Lab report"], Trained: true),
            new("a plan for the one named", false, ["make me a study plan for the lab report"], [("make me a study plan for the lab report", "mean:order|Lab report 3|Make a study plan for Lab report 3.")], ["says Lab report 3", "not Return library book"], Trained: true),
            new("no task of that name yet", false, ["can you make me a study plan for physics"], [("can you make me a study plan for physics", "mean:order||Make a study plan for physics.")], ["says is not one of your tasks yet"], Trained: true),
            new("before a thing", false, ["buy flowers before the dentist, at 9"], [("buy flowers before the dentist, at 9", "mean:order|Dentist|Add buy flowers on Monday at 9.")], ["card 2026-12-28 09:00-10:00 buy flowers", "not morning or the afternoon"], Trained: true),
            new("later, never sooner", false, ["lab report 3 won't be done by wednesday, put sunday"], [("lab report 3 won't be done by wednesday, put sunday", "mean:order|Lab report 3|Move the deadline of Lab report 3 to Sunday.")], ["due 2027-01-03 Lab report 3"], Trained: true),
            new("right after, for so long", false, ["move the dentist to 11", "and lunch with sam right after like forty five minutes"], [("move the dentist to 11", "mean:order|Dentist|Move Dentist to 11 am."), ("and lunch with sam right after like forty five minutes", "mean:order|Dentist|Add lunch with Sam on Monday from 11 am to 11:45 am.")], ["card 2026-12-28 11:30-12:15 lunch with Sam"], Trained: true),
            new("a thing to do by a day", false, ["sign the tenancy form, 7 jan"], [("sign the tenancy form, 7 jan", "mean:order||Add sign the tenancy form on 7 January.")], ["card 2027-01-07 - sign the tenancy form", "not What time"], Trained: true),
            new("an office is open by day", false, ["meet the financial aid office tuesday 9.30"], [("meet the financial aid office tuesday 9.30", "mean:order||Add meet the financial aid office on Tuesday at 9:30.")], ["card 2026-12-29 09:30-10:30 meet the financial aid office", "not morning or the afternoon"], Trained: true));

        await All("meaning: what leans on another thing, its hours counted from the calendar (12-27)",
            new("right after it, so long", false, ["lunch with sam right after the dentist, 45 min"], [("lunch with sam right after the dentist, 45 min", "mean:order|Dentist|Add lunch with Sam right after Dentist, 45 minutes long.")], ["card 2026-12-28 10:30-11:15 lunch with Sam", "cards 1"], Trained: true),
            new("right after it, zh", true, ["看完牙医去喝咖啡，半小时"], [("看完牙医去喝咖啡，半小时", "mean:order|看牙医|加喝咖啡，紧接在看牙医后面，30分钟。")], ["card 2026-12-28 10:30-11:00 喝咖啡", "cards 1"], Trained: true),
            new("just before it", false, ["coffee with amy for half an hour just before the group meeting"], [("coffee with amy for half an hour just before the group meeting", "mean:order|Group meeting|Add coffee with Amy right before Group meeting, 30 minutes long.")], ["card 2026-12-29 14:30-15:00 coffee with Amy", "cards 1"], Trained: true),
            new("so long before it", false, ["i have to leave home 40 minutes before the dentist"], [("i have to leave home 40 minutes before the dentist", "mean:order|Dentist|Add leave home 40 minutes before Dentist.")], ["says 09:20", "cards 1"], Trained: true),
            new("an hour and a length", false, ["swimming on wednesday at 4 pm for an hour and a half"], [("swimming on wednesday at 4 pm for an hour and a half", "mean:order||Add swimming on Wednesday at 4 pm, 90 minutes long.")], ["card 2026-12-30 16:00-17:30 swimming", "cards 1"], Trained: true),
            new("another day, same time", false, ["move the group meeting to wednesday, same time"], [("move the group meeting to wednesday, same time", "mean:order|Group meeting|Move Group meeting to Wednesday, same time.")], ["has 2026-12-30 15:00-16:00 Group meeting", "cards 0"], Trained: true),
            new("later, and the end stays", false, ["group meeting starts half an hour later but still ends at 4"], [("group meeting starts half an hour later but still ends at 4", "mean:order|Group meeting|Make Group meeting start 30 minutes later.")], ["has 2026-12-29 15:30-16:00 Group meeting"], Trained: true),
            new("a new start, zh", true, ["小组会三点一刻才开始，结束不变"], [("小组会三点一刻才开始，结束不变", "mean:order|小组会|把小组会的开始时间改到三点一刻。")], ["has 2026-12-29 15:15-16:00 小组会"], Trained: true),
            new("moved behind another", false, ["put the group meeting right after the dentist"], [("put the group meeting right after the dentist", "mean:order|Dentist|Move Group meeting right after Dentist.")], ["has 2026-12-28 10:30-11:30 Group meeting"], Trained: true),
            new("the same hours on another day", false, ["gym on wednesday, same time as the group meeting"], [("gym on wednesday, same time as the group meeting", "mean:order|Group meeting|Add gym on Wednesday, same time as Group meeting.")], ["card 2026-12-30 15:00-16:00 gym", "cards 1"], Trained: true),
            new("a length nobody said", false, ["start the group meeting a bit later"], [("start the group meeting a bit later", "mean:order|Group meeting|Make Group meeting start 45 minutes later.")], ["has 2026-12-29 15:00-16:00 Group meeting"], Trained: true));

        await All("meaning: a card is not let go unasked, the day that was typed, what is past its day (12-27)",
            new("a card is not let go by a guess", true, ["帮我加周三晚上七点复习概率", "啊周三宿舍停电"], [("帮我加周三晚上七点复习概率", "mean:order||加复习概率，周三晚上七点。"), ("啊周三宿舍停电", "mean:chat||~0.82~order|复习概率|不要复习概率这张卡片了。")], ["card 2026-12-30 19:00-20:00 复习概率", "cards 1"], Trained: true, Word: "停电的话可以去图书馆。"),
            new("the day that was typed", true, ["小组会 这个星期改礼拜四下午啦"], [("小组会 这个星期改礼拜四下午啦", "mean:order|小组会|把小组会改到这个星期下午。")], ["not 要改到什么时候", "says 周四"], Trained: true),
            new("when it was last", false, ["when was the dentist last time"], [("when was the dentist last time", "mean:ask|Dentist|When was Dentist last?")], ["says before today", "not (The model"], Trained: true),
            new("another thing in between, zh", true, ["加个任务买洗衣液", "看牙医改到十一点", "周日"], [("加个任务买洗衣液", "mean:order||加个任务：买洗衣液。"), ("看牙医改到十一点", "mean:order|看牙医|把看牙医改到十一点。"), ("周日", "mean:order|买洗衣液|把买洗衣液的截止日期改到周日。")], ["has 2026-12-28 11:00-11:30 看牙医", "says 买洗衣液"], Trained: true));

        await All("meaning: what had been written into the calendar wrongly in the evening of 12-27",
            new("what the others would like", false, ["the group meeting they wanna do wednesday instead"], [("the group meeting they wanna do wednesday instead", "mean:order||Move Group meeting to Wednesday.")], ["has 2026-12-29 15:00-16:00 Group meeting", "says To confirm"], Trained: true),
            new("what the dentist wants", false, ["dentist wants me to come at 9.45 instead"], [("dentist wants me to come at 9.45 instead", "mean:order||Move Dentist to 9.45.")], ["has 2026-12-28 09:45-10:15 Dentist"], Trained: true),
            new("not the day it is on", false, ["the group meeting this time is wednesday not tuesday"], [("the group meeting this time is wednesday not tuesday", "mean:order||Move Group meeting to Wednesday.")], ["has 2026-12-30 15:00-16:00 Group meeting"], Trained: true),
            new("later by an hour, and no hour long", false, ["they need the group meeting a bit later like an hour"], [("they need the group meeting a bit later like an hour", "mean:order||Make Group meeting an hour long.")], ["not is now on Tue 29 Dec, 15:00", "says 16:00–17:00"], Trained: true),
            new("a day early", false, ["want to hand in lab report 3 a day early, change it in my list"], [("want to hand in lab report 3 a day early, change it in my list", "mean:order||Move Lab report 3 a day earlier.")], ["due 2026-12-29 Lab report 3"], Trained: true),
            new("an end at the hour it begins", false, ["the dentist is moving to 3, the room is taken till then"], [("the dentist is moving to 3, the room is taken till then", "mean:order||Move Dentist to 3. // Make Dentist end at 3.")], ["not 03:00", "says 15:00–15:30"], Trained: true),
            new("after four is no hour", true, ["小组会挪到下午四点以后 具体没说"], [("小组会挪到下午四点以后 具体没说", "mean:order||把小组会改到下午四点以后。")], ["has 2026-12-29 15:00-16:00 小组会"], Trained: true),
            new("a day that was taken back stays out", false, ["push the group meeting to thursday, no friday, ugh no keep it tuesday", "but make it start at one and end at four"], [("push the group meeting to thursday, no friday, ugh no keep it tuesday", "mean:order||Move Group meeting to Friday."), ("but make it start at one and end at four", "mean:order|Group meeting|Move Group meeting to Thursday from 1 to 4.")], ["has 2026-12-29 13:00-16:00 Group meeting"], Trained: true),
            new("the Monday after next, for each of them", false, ["i need both the lab report and the library book moved to the monday after next please"], [("i need both the lab report and the library book moved to the monday after next please", "mean:order||Move Lab report 3 to Monday. // Move Return library book to Monday.")], ["says \"Lab report 3\" to Mon 4 Jan", "due 2027-01-04 Return library book"], Trained: true),
            new("both ends an hour earlier", true, ["各位注意 小组会提早一个钟 结束也提早"], [("各位注意 小组会提早一个钟 结束也提早", "mean:order||把小组会缩短一个小时。")], ["has 2026-12-29 14:00-15:00 小组会"], Trained: true),
            new("tomorrow morning is no earlier", true, ["周一早看牙医照旧 不过只看一刻钟"], [("周一早看牙医照旧 不过只看一刻钟", "mean:order||把看牙医改成一刻钟。")], ["has 2026-12-28 10:00-10:15 看牙医"], Trained: true),
            new("the task that was just told", true, ["加一条周三下午两点做义工，两个小时", "实验三报告什么时候截止", "那个推到四点半"], [("加一条周三下午两点做义工，两个小时", "mean:order||加做义工，周三下午两点到四点。"), ("实验三报告什么时候截止", "mean:ask|实验三报告|实验三报告什么时候截止？"), ("那个推到四点半", "mean:order|实验三报告|把实验三报告改到四点半。")], ["card 2026-12-30 14:00-16:00 做义工", "says 实验三报告"], Trained: true),
            new("two changes of one thing, told as one", false, ["group meeting moved to 4. half hour"], [("group meeting moved to 4. half hour", "mean:order||Make Group meeting 4 pm. // Make Group meeting 30 minutes long.")], ["has 2026-12-29 16:00-16:30 Group meeting", "says it was Tue 29 Dec, 15:00–16:00", "not 16:00–17:00"], Trained: true),
            new("after eleven only", false, ["what does my monday look like after 11"], [("what does my monday look like after 11", "mean:ask||What is on Monday after 11?")], ["not 10:00", "says after 11"], Trained: true));

        await All("meaning: what the words say beside the reading, heard by half or in other words (12-27)",
            new("the card is not wanted after all", false, ["movie saturday 7pm", "hmm maybe not, im broke"], [("movie saturday 7pm", "mean:order||Add movie on Saturday at 7 pm."), ("hmm maybe not, im broke", "mean:chat||")], ["cards 0"], Trained: true),
            new("the card is not wanted after all, zh", true, ["周六下午两点看电影", "嗯不看了"], [("周六下午两点看电影", "mean:order||加看电影，周六下午两点。"), ("嗯不看了", "mean:chat||")], ["cards 0"], Trained: true),
            new("it had not changed", true, ["小组会改到四点", "啊不对，会没变"], [("小组会改到四点", "mean:order||把小组会改到四点。"), ("啊不对，会没变", "mean:chat|小组会|")], ["has 2026-12-29 15:00-16:00 小组会"], Trained: true),
            new("a reminder of its own the night before", false, ["is the dentist on monday", "remind me about it the night before, 9pm"], [("is the dentist on monday", "mean:ask|Dentist|When is Dentist?"), ("remind me about it the night before, 9pm", "mean:order|Dentist|Move Dentist to Sunday at 9 pm.")], ["has 2026-12-28 10:00-10:30 Dentist", "card 2026-12-27 21:00-22:00 Dentist reminder"], Trained: true),
            new("whether anything clashes", false, ["am i double booked anywhere"], [("am i double booked anywhere", "mean:ask||Does Dentist clash with anything?")], ["says at the same time"], Trained: true),
            new("whether anything clashes this week", true, ["这周有冲突吗"], [("这周有冲突吗", "mean:ask||这周有冲突吗？")], ["says 没有撞的"], Trained: true),
            new("both of them", false, ["both the library book and the dentist can go to wednesday"], [("both the library book and the dentist can go to wednesday", "mean:order||Move Return library book to Wednesday.")], ["says \"Dentist\" to Wed 30 Dec", "says \"Return library book\" to Wed 30 Dec"], Trained: true),
            new("right after what has just been moved", false, ["move the group meeting to thursday and add study hall right after it for 2h"], [("move the group meeting to thursday and add study hall right after it for 2h", "mean:order||Move Group meeting to Thursday. // Add study hall on Thursday for 2 hours.")], ["has 2026-12-31 15:00-16:00 Group meeting", "card 2026-12-31 16:00-18:00 study hall"], Trained: true),
            new("at the airport before the flight", false, ["flight 11.40am on sunday, gotta be at the airport 9.30"], [("flight 11.40am on sunday, gotta be at the airport 9.30", "mean:order||Add flight on Sunday at 11:40 am. // Add be at the airport on Sunday at 9:30.")], ["says 09:30"], Trained: true),
            new("the day it is on, and nothing is moved", false, ["wait the group meeting is tuesday"], [("wait the group meeting is tuesday", "mean:order||Move Group meeting to Wednesday.")], ["has 2026-12-29 15:00-16:00 Group meeting"], Trained: true),
            new("there, at the same time as it was", false, ["is wednesday free", "ok put the group meeting there then, same time as tue"], [("is wednesday free", "mean:ask||Am I free on Wednesday?"), ("ok put the group meeting there then, same time as tue", "mean:order|Group meeting|Move Group meeting to Wednesday.")], ["says Wed 30 Dec, 15:00"], Trained: true),
            new("what I am reminded of has a name", false, ["remind me on saturday at around 10 to send mei the photos"], [("remind me on saturday at around 10 to send mei the photos", "mean:order||Add send Mei the photos on Saturday at 10.")], ["not reminder", "says send Mei the photos"], Trained: true),
            new("the message is changed, and not the calendar", false, ["write a msg to the group: meeting tuesday 3pm room 2, bring your slides", "and change room 2 to room 5"], [("write a msg to the group: meeting tuesday 3pm room 2, bring your slides", "mean:text||Write a message to the group: meeting Tuesday 3 pm room 2, bring your slides."), ("and change room 2 to room 5", "mean:order|Group meeting|Set the place of Group meeting to room 5.")], ["has 2026-12-29 15:00-16:00 Group meeting", "not Done", "not To confirm"], Trained: true),
            new("a message to the volunteers", true, ["写给组员们 小组会改在礼拜四晚上七点半"], [("写给组员们 小组会改在礼拜四晚上七点半", "mean:order||把小组会改到礼拜四晚上七点半。")], ["has 2026-12-29 15:00-16:00 小组会", "not 已改好", "not 待确认"], Trained: true),
            new("straight after the other one", false, ["can the dentist be straight after the group meeting on tuesday instead, same length"], [("can the dentist be straight after the group meeting on tuesday instead, same length", "mean:order||Move Dentist to Tuesday at 15:00.")], ["says Tue 29 Dec, 16:00"], Trained: true),
            new("kept, and not deleted", false, ["group meeting is thursday now", "no forget it keep tuesday"], [("group meeting is thursday now", "mean:order||Move Group meeting to Thursday."), ("no forget it keep tuesday", "mean:order|Group meeting|Delete Group meeting.")], ["has 2026-12-29 15:00-16:00 Group meeting"], Trained: true),
            new("the later one then", true, ["周六下午两点看电影", "电影没票了", "五点半那场有 就那场"], [("周六下午两点看电影", "mean:order||加看电影，周六下午两点。"), ("电影没票了", "mean:order|看电影|删掉看电影。"), ("五点半那场有 就那场", "mean:order|看电影|把看电影改到五点半。")], ["card 2026-12-26 17:30-18:30 看电影"], Trained: true),
            new("the ignored card waits again", false, ["light jog saturday 7am", "scrap the jog", "ok no keep it"], [("light jog saturday 7am", "mean:order||Add light jog on Saturday at 7 am."), ("scrap the jog", "mean:order|light jog|Drop the card light jog."), ("ok no keep it", "mean:chat|light jog|")], ["card 2026-12-26 07:00-08:00 light jog"], Trained: true),
            new("the place of the one that is named", false, ["light jog saturday 7am", "wheres the group meeting again? no place? put room 5"], [("light jog saturday 7am", "mean:order||Add light jog on Saturday at 7 am."), ("wheres the group meeting again? no place? put room 5", "mean:order|light jog|Set the place of light jog to room 5.")], ["says Group meeting", "not light jog"], Trained: true),
            new("an office is gone to by day", true, ["那礼拜三去交押金收据 十一点"], [("那礼拜三去交押金收据 十一点", "mean:order||加交押金收据，周三十一点。")], ["card 2026-12-30 11:00-12:00 交押金收据"], Trained: true),
            new("something new straight after it", false, ["group meeting is at 4 now", "and we pack up straight after, thirty minutes"], [("group meeting is at 4 now", "mean:order||Move Group meeting to 4."), ("and we pack up straight after, thirty minutes", "mean:order|Group meeting|Make Group meeting end at 5.")], ["has 2026-12-29 16:00-17:00 Group meeting", "card 2026-12-29 17:00-17:30 pack up"], Trained: true),
            new("something new before it, taken for talk", false, ["dentist is at 9:15 now", "and before that, take bus, 30 min"], [("dentist is at 9:15 now", "mean:order||Move Dentist to 9:15."), ("and before that, take bus, 30 min", "mean:chat|Dentist|")], ["card 2026-12-28 08:45-09:15 take bus"], Trained: true),
            new("asleep until noon", true, ["看牙医改到九点", "看完我接着补觉，睡到中午十二点，谁也别拦我。"], [("看牙医改到九点", "mean:order||把看牙医改到九点。"), ("看完我接着补觉，睡到中午十二点，谁也别拦我。", "mean:chat|看牙医|")], ["card 2026-12-28 09:30-12:00 补觉"], Trained: true),
            new("the same hour on the day they chose", false, ["group meeting, they said wed or next thu, not sure yet", "ok they choose thu, same hour"], [("group meeting, they said wed or next thu, not sure yet", "mean:chat|Group meeting|"), ("ok they choose thu, same hour", "mean:chat|Group meeting|")], ["says Thu 31 Dec, 15:00"], Trained: true),
            new("at the bank from two to six", false, ["so if i go to the bank tue 2 till 6 does that hit anything"], [("so if i go to the bank tue 2 till 6 does that hit anything", "mean:ask||Am I free on Tuesday from 2 to 6 at the bank?")], ["says Group meeting", "not 10:00"], Trained: true),
            new("no plan for a nap", false, ["k. nap plan needed"], [("k. nap plan needed", "mean:order||Make a study plan.")], ["cards 0"], Trained: true),
            new("time for it is a plan", false, ["plan me some time to do lab report 3, i wont otherwise"], [("plan me some time to do lab report 3, i wont otherwise", "mean:order|Lab report 3|Add work on Lab report 3 on Wednesday.")], ["says Planned", "says Lab report 3"], Trained: true));

        await All("meaning: heard by half, and put right by the words, the second part (12-27)",
            new("a quarter of an hour is a length", true, ["看牙只看一刻钟"], [("看牙只看一刻钟", "mean:order||把看牙医改成一刻钟。")], ["says 10:00–10:15"], Trained: true),
            new("called off is no undo", false, ["group meeting is thursday now", "the group meeting is called off"], [("group meeting is thursday now", "mean:order||Move Group meeting to Thursday."), ("the group meeting is called off", "mean:order||Delete Group meeting.")], ["has 2026-12-31 15:00-16:00 Group meeting"], Trained: true),
            new("half an hour earlier, heard as later", false, ["dentist half an hour earlier"], [("dentist half an hour earlier", "mean:order||Move Dentist 30 minutes later.")], ["has 2026-12-28 09:30-10:00 Dentist"], Trained: true),
            new("they can fit me in, and which one is not said", false, ["when is the dentist", "they can fit me in at quarter to three"], [("when is the dentist", "mean:ask||When is Dentist?"), ("they can fit me in at quarter to three", "mean:order|Dentist|Move Dentist to 2:45 pm.")], ["has 2026-12-28 10:00-10:30 Dentist"], Trained: true),
            new("ends whenever", false, ["when is the group meeting", "ends whenever"], [("when is the group meeting", "mean:ask||When is Group meeting?"), ("ends whenever", "mean:order|Group meeting|Make Group meeting end at 11 pm.")], ["has 2026-12-29 15:00-16:00 Group meeting", "not 23:00"], Trained: true),
            new("the evening before, counted by the program", true, ["小组会是几点", "前一晚八点把材料打印出来"], [("小组会是几点", "mean:ask||小组会是什么时候？"), ("前一晚八点把材料打印出来", "mean:order|小组会|加打印材料，周日晚上八点。")], ["says 12月28日", "says 20:00"], Trained: true),
            new("one more hour is an hour", true, ["小组会往后推一个点儿"], [("小组会往后推一个点儿", "mean:order||把小组会推迟一点。")], ["has 2026-12-29 16:00-17:00 小组会"], Trained: true),
            new("to arrive is the beginning", true, ["看牙医那边说我十点一刻到就行"], [("看牙医那边说我十点一刻到就行", "mean:order||把看牙医的结束时间改到十点一刻。")], ["says 10:15–10:45"], Trained: true),
            new("something else on that day", true, ["期末考试那天八点就要到场签到"], [("期末考试那天八点就要到场签到", "mean:order||把期末考试的开始时间改到八点。")], ["says 签到", "has 2027-01-08 09:00-11:00 ABC221 期末考试"], Trained: true),
            new("an alarm at that hour", true, ["看牙医是几点", "那闹钟八点半"], [("看牙医是几点", "mean:ask||看牙医是什么时候？"), ("那闹钟八点半", "mean:order|看牙医|看牙医提前1.5小时提醒我。")], ["says 闹钟", "says 08:30", "says 12月28日"], Trained: true),
            new("they changed the room", false, ["the group meeting is tuesday right? they change room, now 3.14"], [("the group meeting is tuesday right? they change room, now 3.14", "mean:ask||When is Group meeting?")], ["says 3.14", "has 2026-12-29 15:00-16:00 Group meeting"], Trained: true),
            new("the last thing next week", false, ["the last thing next week is what"], [("the last thing next week is what", "mean:ask||What is the last thing next week?")], ["says Group meeting"], Trained: true),
            new("from eleven to fourteen", false, ["cooking on sunday, 11 to 14"], [("cooking on sunday, 11 to 14", "mean:order||Add cooking on Sunday from 11 to 14.")], ["says 11:00–14:00"], Trained: true),
            new("it is done, in passing", false, ["is the library book still open", "i returned it already"], [("is the library book still open", "mean:ask|Return library book|Is Return library book done?"), ("i returned it already", "mean:chat|Return library book|")], ["cards 1", "says Return library book"], Trained: true),
            new("do not, right behind the change", false, ["move the group meeting to thursday", "hmm actually dont, im wrecked"], [("move the group meeting to thursday", "mean:order||Move Group meeting to Thursday."), ("hmm actually dont, im wrecked", "mean:chat|Group meeting|")], ["has 2026-12-29 15:00-16:00 Group meeting"], Trained: true),
            new("do not, right behind a new card", false, ["movie saturday 7pm", "no wait don't"], [("movie saturday 7pm", "mean:order||Add movie on Saturday at 7 pm."), ("no wait don't", "mean:chat||")], ["says Ignore this one"], Trained: true),
            new("only one of the two", false, ["both the group meeting and the dentist go to wednesday", "no only the dentist"], [("both the group meeting and the dentist go to wednesday", "mean:order||Move Group meeting to Wednesday. // Move Dentist to Wednesday."), ("no only the dentist", "mean:order|Group meeting|Drop the card Group meeting.")], ["has 2026-12-29 15:00-16:00 Group meeting", "card 2026-12-30 10:00-10:30 Dentist", "cards 1"], Trained: true),
            new("a card of its own the evening before", true, ["看牙前一天晚上八点提醒我别吃东西"], [("看牙前一天晚上八点提醒我别吃东西", "mean:order||看牙医前一天晚上八点提醒我。")], ["says 看牙医提醒", "says 12月27日", "says 20:00"], Trained: true));

        await All("meaning: put into the usual form (12-28)",
            new("over in twenty minutes", true, ["看牙大概二十分钟就完事"], [("看牙大概二十分钟就完事", "mean:order|看牙医|把看牙医的结束时间改到二十分钟后。")], ["says 10:00–10:20"], Trained: true),
            new("somebody comes along", true, ["周六上午八点爬山", "叫上小鱼"], [("周六上午八点爬山", "mean:order||加爬山，周六上午八点。"), ("叫上小鱼", "mean:order|爬山|把爬山的名字改成爬山，还有小鱼。")], ["says 小鱼", "says 爬山", "cards 1"], Trained: true),
            new("the later one is not at night", true, ["看牙医改成晚一点的十一点二十"], [("看牙医改成晚一点的十一点二十", "mean:order|看牙医|把看牙医改到晚上十一点二十。")], ["has 2026-12-28 11:20-11:50 看牙医"], Trained: true),
            new("the one on that day", true, ["周二那次小组会改线上"], [("周二那次小组会改线上", "mean:order|小组会|周二那次小组会的地点写线上。")], ["says 线上", "not 没有找到"], Trained: true),
            new("the night before", false, ["when is the dentist", "remind me about it the night before, 9pm"], [("when is the dentist", "mean:ask|Dentist|When is Dentist?"), ("remind me about it the night before, 9pm", "mean:order|Dentist|Add Dentist on Sunday at 9 pm.")], ["card 2026-12-27 21:00-22:00 Dentist reminder", "has 2026-12-28 10:00-10:30 Dentist"], Trained: true),
            new("by phone now, and not gone", false, ["the group meeting is a phone call now"], [("the group meeting is a phone call now", "mean:order|Group meeting|Delete Group meeting.")], ["says phone call", "not Deleting"], Trained: true),
            new("the day is no part of the name", false, ["whats after the dentist on monday"], [("whats after the dentist on monday", "mean:ask|Dentist|What comes after Dentist on monday?")], ["not is not in your calendar"], Trained: true),
            new("the last one of next week", true, ["下周最后一个安排是啥来着"], [("下周最后一个安排是啥来着", "mean:ask||下周最后一个安排是什么？")], ["says 小组会"], Trained: true),
            new("still so", false, ["thats fine, still doing it tonight"], [("thats fine, still doing it tonight", "mean:chat||~0.80~order|Lab report 3|Move Lab report 3 to tonight.")], ["cards 0", "due 2026-12-30 Lab report 3"], Trained: true),
            new("a last day for an answer", true, ["记一下要去退货", "最晚30号，不然退不了"], [("记一下要去退货", "mean:order||加退货。"), ("最晚30号，不然退不了", "mean:order|退货|把退货改到30号。")], ["card 2026-12-30 - 退货"], Trained: true),
            new("the open question goes", true, ["记一下要买垃圾袋", "垃圾袋算了，家里还有"], [("记一下要买垃圾袋", "mean:order||加个任务：买垃圾袋。"), ("垃圾袋算了，家里还有", "mean:order|买垃圾袋|删掉买垃圾袋。")], ["cards 0", "not 什么时候截止", "not 哪一天"], Trained: true),
            new("the lighter day", false, ["whats on mon and tue", "which one is lighter"], [("whats on mon and tue", "mean:ask||What is on Mon 28 Dec? // What is on Tue 29 Dec?"), ("which one is lighter", "mean:ask||Which is lighter, Dentist or Group meeting?")], ["not In the order of their days"], Trained: true),
            new("whether its time is free", false, ["eye test thursday at 3", "thats free right"], [("eye test thursday at 3", "mean:order||Add eye test on Thursday at 3 pm."), ("thats free right", "mean:ask|eye test|Is eye test free?")], ["says nothing else is at that time"], Trained: true),
            new("the words are of another thing", false, ["whens the group meeting", "wait no other way round, library is fri"], [("whens the group meeting", "mean:ask|Group meeting|When is Group meeting?"), ("wait no other way round, library is fri", "mean:order|Group meeting|Move Group meeting to Friday.")], ["has 2026-12-29 15:00-16:00 Group meeting"], Trained: true));

        await All("own questions (12-29): what the words leave open is asked by the program, and no reading settles it; nothing that was said is lost",
            new("a date with another weekday", true, ["1月7日周五下午两点小组讨论"], [("1月7日周五下午两点小组讨论", "mean:order||加小组讨论，1月7日周五下午两点。")], ["cards 0", "says 不是周五"], Trained: true),
            new("and the button", true, ["1月7日周五下午两点小组讨论", "!按 1月7日"], [("1月7日周五下午两点小组讨论", "mean:order||加小组讨论，1月7日周五下午两点。")], ["cards 1", "card 2027-01-07 14:00-15:00 小组讨论"], Trained: true),
            new("the same of a change", true, ["把看牙医改到1月7日周五"], [("把看牙医改到1月7日周五", "mean:order|看牙医|把看牙医改到1月7日周五。")], ["says 不是周五", "has 2026-12-28 10:00-10:30 看牙医", "cards 0"], Trained: true),
            new("in English", false, ["7 January, Friday 2pm discussion"], [("7 January, Friday 2pm discussion", "mean:order||Add discussion on Friday, 7 January at 2 pm.")], ["cards 0", "says not a Friday"], Trained: true),
            new("the right weekday", true, ["1月7日周四下午两点小组讨论"], [("1月7日周四下午两点小组讨论", "mean:order||加小组讨论，1月7日周四下午两点。")], ["cards 1", "card 2027-01-07 14:00-15:00 小组讨论"], Trained: true),
            new("one day or the other", true, ["周二或者周三下午两点开会，帮我加上"], [("周二或者周三下午两点开会，帮我加上", "mean:order||加开会，周二下午两点。//加开会，周三下午两点。")], ["cards 0", "says 按哪个加"], Trained: true),
            new("only the end", true, ["周三开会到五点"], [("周三开会到五点", "mean:order||把周三的会议改到五点。")], ["cards 0", "says 几点开始"], Trained: true),
            new("only the end, English", false, ["Meeting on Wednesday until 5pm"], [("Meeting on Wednesday until 5pm", "mean:order||Add meeting on Wednesday at 5 pm.")], ["cards 0", "says start"], Trained: true),
            new("an order and nothing more", true, ["帮我加个日程"], [("帮我加个日程", "mean:app|page:add-schedule|怎么加日程？")], ["cards 0", "says 叫什么"], Trained: true),
            new("how it is done is asked", true, ["怎么加日程？"], [("怎么加日程？", "mean:app|page:add-schedule|怎么加日程？")], ["cards 0", "not 叫什么"], Trained: true),
            new("asked politely, and an order", true, ["你能帮我把周三的会记下来吗"], [("你能帮我把周三的会记下来吗", "mean:app|page:add-schedule|怎么加日程？")], ["not 新增日程"], Trained: true),
            new("two lectures fit", true, ["周三上午十点 ABC123 讲座", "!确认", "周四上午十点 ABC221 讲座", "!确认", "周三和周四有什么", "把讲座改到下午四点"], [("周三上午十点 ABC123 讲座", "mean:order||加ABC123 讲座，周三上午十点。"), ("周四上午十点 ABC221 讲座", "mean:order||加ABC221 讲座，周四上午十点。"), ("周三和周四有什么", "mean:ask||12月30日和12月31日有什么？"), ("把讲座改到下午四点", "mean:order|ABC123 讲座|把ABC123 讲座改到下午四点。")], ["has 2026-12-30 10:00-11:00 ABC123 讲座", "has 2026-12-31 10:00-11:00 ABC221 讲座", "cards 0", "says 2 条"], Trained: true),
            new("the other one was spoken of", true, ["周三上午十点 ABC123 讲座", "周四上午十点 ABC221 讲座", "把讲座改到下午四点"], [("周三上午十点 ABC123 讲座", "mean:order||加ABC123 讲座，周三上午十点。"), ("周四上午十点 ABC221 讲座", "mean:order||加ABC221 讲座，周四上午十点。"), ("把讲座改到下午四点", "mean:order|ABC123 讲座|把ABC123 讲座改到下午四点。")], ["card 2026-12-30 10:00-11:00 ABC123 讲座", "card 2026-12-31 16:00-17:00 ABC221 讲座", "cards 2"], Trained: true),
            new("the one just spoken of", true, ["周三上午十点 ABC123 讲座", "周四上午十点 ABC221 讲座", "把讲座改到下午四点"], [("周三上午十点 ABC123 讲座", "mean:order||加ABC123 讲座，周三上午十点。"), ("周四上午十点 ABC221 讲座", "mean:order||加ABC221 讲座，周四上午十点。"), ("把讲座改到下午四点", "mean:order|ABC221 讲座|把ABC221 讲座改到下午四点。")], ["card 2026-12-30 10:00-11:00 ABC123 讲座", "card 2026-12-31 16:00-17:00 ABC221 讲座", "cards 2"], Trained: true),
            new("one more thing, without its hour", true, ["周三下午两点交流会，还有周四的讨论会"], [("周三下午两点交流会，还有周四的讨论会", "mean:order||加交流会，周三下午两点。//加讨论会，周四。")], ["card 2026-12-30 14:00-15:00 交流会", "says 讨论会", "says 几点"], Trained: true),
            new("a gathering is no task", true, ["周三交流会，周四下午两点讨论会"], [("周三交流会，周四下午两点讨论会", "mean:order||加交流会，周三。//加讨论会，周四下午两点。")], ["card 2026-12-31 14:00-15:00 讨论会", "cards 1", "not 任务"], Trained: true),
            new("four things, and three were read", true, ["周一上午九点上课，周二下午两点开会，周三晚上七点吃饭，周四上午十点讨论会"], [("周一上午九点上课，周二下午两点开会，周三晚上七点吃饭，周四上午十点讨论会", "mean:order||加上课，周一上午九点。//加开会，周二下午两点。//加吃饭，周三晚上七点。")], ["cards 0", "says 一到三件"], Trained: true),
            new("a stretch of days, English", false, ["Training Jan 5 to 7 at 2pm"], [("Training Jan 5 to 7 at 2pm", "mean:order||Add training on Jan 5 from 2pm to 4pm.")], ["cards 0", "says 3 days"], Trained: true),
            new("a stretch that has begun", true, ["20号到28号下午两点开会"], [("20号到28号下午两点开会", "mean:order||加开会，20号到28号下午两点。")], ["cards 0"], Trained: true),
            new("the day tells which one", true, ["周一看牙那个往后挪一个小时"], [("周一看牙那个往后挪一个小时", "mean:order|看牙医|把周一的看牙医推迟一个小时。")], ["has 2026-12-28 11:00-11:30 看牙医"], Trained: true),
            new("two numbers behind the day", true, ["12月31日 9-11 培训"], [("12月31日 9-11 培训", "mean:order||加培训，12月31日9到11。")], ["not 记成全天", "says 上午还是下午"], Trained: true));

        await All("meaning: a sigh with a question word in it is talk (12-28)",
            new("no idea", false, ["im so behind on everything", "idk where to start"], [("im so behind on everything", "mean:chat||"), ("idk where to start", "mean:chat||")], ["log chat | ", "says One small thing first.", "cards 0"], Trained: true, Word: "One small thing first."),
            new("it is asked", false, ["idk where to start with this app, where do i add a deadline?"], [("idk where to start with this app, where do i add a deadline?", "mean:chat||~0.80~chat||")], ["log not used: a question read as talk"], Trained: true));

        const string Quiz = "1. Which join keeps every row of the left table?\nA. inner\nB. left\n2. What does a join need?\nA. a shared column\nB. an index\n3. How many tables does one join take?\nA. one\nB. two\n\nAnswers:\n1. B\n2. A\n3. B";
        await All("written for the student: questions to practise with, their answers, and what a text is about before it is written",
            new("about what", false, ["quiz me"], [], ["asked 0", "plain 0", "says Which subject"]),
            new("about what, then", false, ["quiz me", "joins in sql"], [], ["asked 0", "plain 1", "says Answers:"], Word: Quiz),
            new("the answer to one", false, ["quiz me on joins in sql", "what's the answer to number 2"], [], ["asked 0", "plain 1", "says 2. A", "not left table"], Word: Quiz),
            new("marked", false, ["make 3 multiple choice questions on joins", "1 b, 2 b, 3 b"], [], ["asked 0", "plain 1", "says 2 of 3 right", "says No, it is A"], Word: Quiz),
            new("marked in a row", true, ["给我出三道关于连接的选择题", "B A B"], [], ["asked 0", "plain 1", "says 答对 3 道"], Word: Quiz.Replace("Answers:", "答案：").Replace("Which join keeps every row of the left table?", "哪种连接保留左表的每一行？").Replace("What does a join need?", "连接需要什么？").Replace("How many tables does one join take?", "一次连接用几张表？")),
            new("from the lecture", false, ["give me some practice questions"], [], ["asked 0", "plain 1", "says Answers:"], Word: Quiz, Lecture: true),
            new("letters behind questions without choices", false, ["ask me 2 questions on joins in sql", "1 b, 2 a"], [], ["asked 0", "plain 1", "says no choices A to D"], Word: "1. What is a join?\n2. What is a key?\n\nAnswers:\n1. rows of two tables put together\n2. it tells the rows apart"),
            new("two more", false, ["quiz me on joins in sql", "two more"], [], ["asked 0", "log a piece"], Word: Quiz),
            new("a title of what", false, ["i need a title for my report"], [], ["asked 0", "plain 0", "says What is it about"]),
            new("a title of what, then", false, ["i need a title for my report", "database indexes"], [], ["asked 0", "plain 1", "says Faster Queries"], Word: "1. Faster Queries\n2. An Index for Every Table\n3. How Rows Are Found"),
            new("another question instead", false, ["quiz me", "when is the dentist?"], [], ["says 10:00", "not Answers"], Word: Quiz),
            new("sport", false, ["i need more exercise"], [], ["asked 0", "cards 0", "not Answers"], Word: "Good idea."),
            new("a resolution is no task", true, ["我要多运动"], [], ["asked 0", "cards 0", "not 截止"], Word: "动起来心情也会好。"));

        await Check("written for the student: the answers stand behind the last question, no more than were asked for, a list has a line for each thing", () =>
        {
            const string Under = "1. What is a join?\nAnswer: rows of two tables put together\n2. What is a key?\nAnswer: it tells the rows apart";
            const string Behind = "1. What is a join?\n2. What is a key?\n\nAnswers:\n1. rows of two tables put together\n2. it tells the rows apart";
            (string Got, string Wants)[] cases =
            [
                (CogniCustosRuntime.AnswersLast(Under, "en"), Behind),
                (CogniCustosRuntime.AnswersLast(Behind, "en"), Behind),
                (CogniCustosRuntime.OnlySoMany(Behind, 1), "1. What is a join?\n\nAnswers:\n1. rows of two tables put together"),
                (CogniCustosRuntime.OnlySoMany(Behind, 5), Behind),
                (CogniCustosRuntime.InLines("书包、水杯、课本、钥匙。"), "- 书包\n- 水杯\n- 课本\n- 钥匙"),
                (CogniCustosRuntime.InLines("先洗手，再吃饭、睡觉。"), "先洗手，再吃饭、睡觉。"),
            ];
            var wrong = cases.Where(c => c.Got != c.Wants).ToList();
            foreach (var (got, wants) in wrong) Console.WriteLine($"      {got.Replace("\n", " / ")}, wanted {wants.Replace("\n", " / ")}");
            // the questions once more under "Answers" are no answers (12-29, the small model)
            var again = CogniCustosRuntime.AnswersRepeat("1. 总评 70 分需要哪些部分？\n2. 平均 90 分时期末要考多少？\n\n答案：\n1. 总评 70 分需要哪些部分？\n2. 平均 90 分时期末要考多少？") && !CogniCustosRuntime.AnswersRepeat(Behind) && !CogniCustosRuntime.AnswersRepeat("1. What is a join?");
            if (!again) Console.WriteLine("      answers that repeat the questions are not seen");
            return Task.FromResult(wrong.Count == 0 && again);
        });

        await Check("a study plan for an exam that stands only in the calendar: named, it is planned from today on, and nothing is written before it is confirmed", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "planx-" + Guid.NewGuid().ToString("N")[..6]);
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("en");
                var runtime = CogniCustosRuntime.Create(folder);
                var day = DateTime.Today.AddDays(12);
                await runtime.Schedule.AddAsync(day.ToString("yyyy-MM-dd"), "09:00", "11:00", "ABC221 final exam", null);
                var reply = await runtime.ChatReplyAsync("make me a study plan for the final");
                var now = (await runtime.Schedule.ListRangeAsync(DateTime.Today.ToString("yyyy-MM-dd"), DateTime.Today.AddDays(40).ToString("yyyy-MM-dd"))).Count;
                var staged = runtime.Gate.Pending().SelectMany(p => p.Changes).Count();
                var fine = reply.Answer.Contains("ABC221 final exam", StringComparison.Ordinal) && now == 1 && staged > 0;
                if (!fine) Console.WriteLine($"      {reply.Answer.Replace("\n", " / ")} | entries {now} | staged {staged}");
                return fine;
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
            }
        });

        await Check("a small sum is worked out by the program, and days, hours and numbers that are none are left alone", () =>
        {
            (string Said, string? Result)[] cases =
            [
                ("what is 100-35", "65"), ("20% of 50", "10"), ("50的20%是多少", "10"), ("5 + 5 + 20", "30"), ("100减35是多少", "65"), ("3-5pm", null), ("12/26-1/8", null), ("add gym at 5", null), ("9-11", null), ("call 555-1234", null), ("week 5", null),
            ];
            var wrong = cases.Select(c => (c, Got: SmallSum.Of(c.Said)?.Result)).Where(x => x.Got != x.c.Result).ToList();
            foreach (var (c, got) in wrong) Console.WriteLine($"      {c.Said} → {got ?? "none"}, wanted {c.Result ?? "none"}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("days written the English way: \"the 8th of january\", \"the 8th\", \"weds\"", () =>
        {
            var today = new DateTime(2026, 12, 25);
            (string Said, string Day)[] cases =
            [
                ("am i free on the 8th of january", "2027-01-08"), ("whats on january the 8th", "2027-01-08"), ("8th january is fine", "2027-01-08"), ("am i free on the 8th", "2027-01-08"), ("whats on weds", "2026-12-30"), ("dinner on thurs", "2026-12-31"), ("gym on tues", "2026-12-29"),
                ("the 5th floor", ""), ("my 2nd quiz", ""), ("the first one", ""),
            ];
            var wrong = cases.Select(c => (c, Got: string.Join(" ", ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(RelativeDates.SpelledOut(c.Said), today), today), today).Select(d => d.Date.ToString("yyyy-MM-dd"))))).Where(x => x.Got != x.c.Day).ToList();
            foreach (var (c, got) in wrong) Console.WriteLine($"      {c.Said} → {got}, wanted {c.Day}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("meaning: a topic tied to the wrong week loses the week, a right one keeps it", () =>
        {
            const string PlanEn = "Course plan ABC221: Final exam 50%; Week 5 SQL joins; Quiz 1; Week 8 Mid-term test; Week 14 Transactions; Quiz 2", PlanZh = "课程计划 ABC221：期末考试 50%; 第5周 SQL 连接；小测一; 第8周 期中考试; 第14周 事务；小测二";
            (string Said, string Facts, string Wants)[] cases =
            [
                ("Start with SQL joins from Week 14, then transactions.", PlanEn, "Start with SQL joins, then transactions."),
                ("Start with SQL joins from Week 5, then rest.", PlanEn, "Start with SQL joins from Week 5, then rest."),
                ("Week 14 covers SQL joins. Practise them daily.", PlanEn, "Practise them daily."),
                ("Finish the SQL joins before Week 14.", PlanEn, "Finish the SQL joins before Week 14."),
                ("比如第 14 周的事务和 SQL 连接。先看例题。", PlanZh, "比如事务和 SQL 连接。先看例题。"),
                ("第 5 周的 SQL 连接最重要。", PlanZh, "第 5 周的 SQL 连接最重要。"),
                ("第 14 周前把 SQL 连接看完。", PlanZh, "第 14 周前把 SQL 连接看完。"),
                ("第 5 周的连接和第 14 周的事务都要看。", PlanZh, "第 5 周的连接和第 14 周的事务都要看。"),
            ];
            var wrong = cases.Select(c => (c, Got: WeekTied.Without(c.Said, c.Facts))).Where(x => x.Got != x.c.Wants).ToList();
            foreach (var (c, got) in wrong) Console.WriteLine($"      {c.Said} → {got}, wanted {c.Wants}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("Malay of a model: the Indonesian words are put the way they are written in Malaysia; the student's own words and other languages stay", () =>
        {
            (string Text, string Said, string Wants)[] cases =
            [
                ("Bisakah kita bertemu pada hari Kamis jam 3 sore?", "tulis mesej", "Bolehkah kita bertemu pada hari Khamis pukul 3 petang?"),
                ("Saya tidak bisa datang karena sakit.", "tulis mesej", "Saya tidak boleh datang kerana sakit."),
                ("Ujian itu pada 4 Agustus, untuk anda.", "bila ujian", "Ujian itu pada 4 Ogos, untuk anda."),
                ("Saya akan jumpa Juli pada hari itu.", "saya jumpa Juli esok", "Saya akan jumpa Juli pada hari itu."),
                ("Meet Juli at the toko.", "write it", "Meet Juli at the toko."),
                ("Dua jam 30 minit sudah cukup untuk itu.", "cukup tak", "Dua jam 30 minit sudah cukup untuk itu."),
            ];
            var wrong = cases.Select(c => (c, Got: MalayText.Malaysian(c.Text, c.Said))).Where(x => x.Got != x.c.Wants).ToList();
            foreach (var (c, got) in wrong) Console.WriteLine($"      {c.Text} → {got}, wanted {c.Wants}");
            return Task.FromResult(wrong.Count == 0);
        });
    }
}
