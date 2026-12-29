using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>C27 (line C's sixty sentences, 12-24): the real 1.5B read the week of the line below out of a course plan.</summary>
    private static async Task WeekAskedChecksAsync()
    {
        await Check("week asked (C27): what the week is asked of is read in both languages; this week, a clock time or another question is none", () =>
        {
            (string Said, string? Topic)[] cases =
            [
                ("关系模型是第几周讲的", "关系模型"), ("关系模型是第几周讲的？", "关系模型"), ("第几周讲关系模型", "关系模型"), ("XYZ110 的关系模型在第几周", "关系模型"), ("请问范式是哪一周上的", "范式"), ("作业一第几周交", "作业一"),
                ("Test 1 在第几周", "Test 1"), ("期中小测是第几周考", "期中小测"), ("哪周开始讲哈希表呢", "哈希表"), ("我们第几周讲到范式", "范式"), ("第几个星期学 SQL", "SQL"),
                ("which week covers normal forms", "normal forms"), ("In which week do we cover joins?", "joins"), ("what week is Test 1 in?", "Test 1"), ("Which week is the group presentation?", "group presentation"),
                ("use case modelling is in which week", "use case modelling"), ("what week will the lecturer teach use cases", "use cases"), ("what week is assignment 1 due", "assignment 1"),
                ("这周是第几周", null), ("今天是第几周", null), ("现在第几周了", null), ("what week is it", null), ("which week is this", null), ("第几周", null), ("哪天讲关系模型", null), ("关系模型是什么", null),
                ("把小组会改到第三周", null), ("第二周周三交作业一", null), ("which week suits you for a call with the four of us about the lab and the report and the slides and the demo we still have to do", null),
            ];
            var wrong = cases.Where(c => WeekAsked.Topic(c.Said) != c.Topic).ToList();
            foreach (var (said, topic) in wrong) Console.WriteLine($"      {said}: {WeekAsked.Topic(said) ?? "none"}, not {topic ?? "none"}");
            return Task.FromResult(wrong.Count == 0);
        });

        // the passages as the knowledge base keeps them, line breaks of the PDF included
        const string zh = "XYZ110 数据库原理 课程安排。讲师：讲师甲。地点：三号楼二层。第 1\n周：绪论。第 2 周：关系模型。第 3 周：范式。";
        const string zhMarks = "考核方式。作业一占 10%，第 5 周交。期中小测在第 8 周，占 20%。小组汇报在第\n12 周，占 10%。期末考试占 60%。";
        const string en = "Course Plan ABC221 Systems Analysis. Lecturer: Dr Example. Venue: Hall B2.\nWeek 1: Introduction to systems analysis. Week 2: Requirements elicitation. Week\n3: Use case modelling.";
        const string enMarks = "Assessment. Assignment 1 (20%) is due in week 6. Test 1 (15%) is in week 9.\nGroup presentation (15%) is in week 13. Final exam: 50%. Test 10 is in week 14.";
        const string table = "Week Date Topic\nWeek 1\n14 Sep\nIntroduction\nWeek 2\n21 Sep\nRelational model\nWeek 3-4\n28 Sep\nNormal forms and joins";
        const string cn = "第一周 绪论\n第二周 栈和队列\n第十一周 哈希表\n第十二周至第十三周 图";
        static KnowledgeHit Hit(string text, string file = "plan.pdf", long id = 1) => new(file, text, 1, 1, id, text);
        await Check("week asked (C27): the plan's own line gives the week, whatever the line breaks, the table or the numerals; the line below is never taken", () =>
        {
            (string Text, string Topic, string Weeks)[] cases =
            [
                (zh, "关系模型", "2"), (zh, "绪论", "1"), (zh, "范式", "3"), (zhMarks, "作业一", "5"), (zhMarks, "期中小测", "8"), (zhMarks, "小组汇报", "12"), (zhMarks, "期末考试", ""), (zh, "死锁", ""),
                (en, "requirements elicitation", "2"), (en, "use case modelling", "3"), (en, "introduction", "1"), (enMarks, "Test 1", "9"), (enMarks, "assignment 1", "6"), (enMarks, "group presentation", "13"), (enMarks, "final exam", ""),
                (table, "relational model", "2"), (table, "Introduction", "1"), (table, "joins", "3-4"), (table, "join", "3-4"), (table, "topic", ""),
                (cn, "栈和队列", "2"), (cn, "哈希表", "11"), (cn, "图", "12-13"), (string.Empty, "栈", ""), ("第 2 周：栈。第 3 周：栈。第 4 周：栈。第 5 周：栈。", "栈", ""),
            ];
            static string Of(string text, string topic) => string.Join(",", WeekAsked.Find(topic, [Hit(text)]).Select(l => l.Until is { } u ? $"{l.Week}-{u}" : $"{l.Week}"));
            var wrong = cases.Where(c => Of(c.Text, c.Topic) != c.Weeks).ToList();
            foreach (var (text, topic, weeks) in wrong) Console.WriteLine($"      {topic}: {Of(text, topic)}, not {weeks} | {string.Join(" / ", WeekAsked.Pieces(text))}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("week asked (C27): the answer gives the week and the plan's line in the language of the question; two courses are both listed with their files", () =>
        {
            string Said(string language, string topic, params KnowledgeHit[] hits)
            {
                using var asked = PromptLanguage.AnswerIn(language);
                return WeekAsked.Answer(topic, WeekAsked.Find(topic, hits), h => h.Source);
            }

            var one = Said("zh", "关系模型", Hit(zh));
            var other = Said("en", "关系模型", Hit(zh));
            var both = Said("en", "Test 1", Hit(enMarks), Hit("Week 7: Test 1.", "other.pdf", 2));
            var good = one == "第 2 周。资料里写的是「第 2 周：关系模型」。" && other == "Week 2. The material says: \"第 2 周：关系模型\"."
                       && both.StartsWith("\"Test 1\" stands in 2 places", StringComparison.Ordinal) && both.Contains("- Week 9: \"Test 1 (15%) is in week 9.\" (plan.pdf)", StringComparison.Ordinal) && both.Contains("- Week 7:", StringComparison.Ordinal);
            if (!good) Console.WriteLine($"      {one}\n      {other}\n      {both}");
            return Task.FromResult(good);
        });
    }
}
