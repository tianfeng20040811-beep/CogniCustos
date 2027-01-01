using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-1: a course plan's rows, their days and their kinds, on three made-up plans (a table, sentences, week numbers only) and one rule at a time.</summary>
internal static partial class Program
{
    private static readonly DateTime PlanToday = new(2026, 9, 28);   // a Monday

    private static IReadOnlyList<PlanLine> PlanOf(string text) => text.Replace("\r\n", "\n").Split('\n').Select(l => new PlanLine(1, l.Replace(" | ", "\t"))).ToList();

    private static string PlanSaid(PlanRow r) => $"{(r.Date is { } d ? d.ToString("MM-dd") : "?")}{(r.Until is { } u ? "~" + u.ToString("MM-dd") : "")}{(r.Week is { } w ? " W" + w : "")}{(r.Start.Length > 0 ? " " + r.Start : "")} {r.Kind} {r.What}";

    /// <summary>A table: week, days, topic, what is due. 14 rows with a day.</summary>
    internal const string PlanTable = """
        ABC123 Introduction to Data Systems
        Course plan, Semester 1, 2026/2027
        Week | Date | Topic | Assessment
        1 | 5-9 Oct | Course outline; why databases | -
        2 | 12-16 Oct | Relational model | -
        3 | 19-23 Oct | SQL basics | Quiz 1 (5%)
        4 | 26-30 Oct | Joins and subqueries | -
        5 | 2-6 Nov | Normal forms | Assignment 1 due 6 Nov
        6 | 9-13 Nov | Midterm test (Chapters 1 to 5) | 20%
        7 | 16-20 Nov | Transactions | -
        8 | 23-27 Nov | Mid-semester break | -
        9 | 30 Nov - 4 Dec | Indexes | Quiz 2 (5%)
        10 | 7-11 Dec | Query plans | -
        11 | 14-18 Dec | NoSQL | Assignment 2 due 18 Dec
        12 | 21-25 Dec | Public holiday: Christmas Day | -
        13 | 28 Dec - 1 Jan | Project presentation | -
        14 | 4-8 Jan | Revision | Final report submission
        """;

    /// <summary>Sentences. 8 days.</summary>
    internal const string PlanProse = """
        XYZ201 软件工程 教学计划
        2026-2027学年第一学期
        10月8日 第一次课：课程介绍，分组。
        10月22日交需求说明书。
        11月5日随堂测验，占10%。
        10月1日至7日国庆节放假。
        11月19日讲设计模式。
        12月3日提交设计文档。
        12月17日项目答辩。
        1月14日上午9:00期末考试。
        """;

    /// <summary>Week numbers only. 8 rows.</summary>
    internal const string PlanWeeks = """
        CMT305 Computer Networks
        Teaching schedule
        Week 1: Introduction and layers
        Week 2: Physical layer
        Week 3: Data link layer, Lab 1
        Week 4: Test 1 in class
        Week 5-6: Network layer
        Week 7: Lab report submission
        Week 8: Mid-semester break
        Week 9: Transport layer
        """;

    private static async Task CoursePlanChecksAsync()
    {
        await Check("course plan: a table with days, every row its day, its week and its kind", () =>
        {
            var plan = CoursePlanReader.Read(PlanOf(PlanTable), PlanToday);
            foreach (var r in plan.Rows) Console.WriteLine("      " + PlanSaid(r));
            var kinds = plan.Rows.Select(r => r.Kind).ToList();
            return Task.FromResult(plan.Course == "ABC123" && !plan.NeedsYear && !plan.NeedsWeekOne && plan.Rows.Count >= 14
                && plan.Rows.First(r => r.Week == 1).Date == new DateTime(2026, 10, 5) && plan.Rows.First(r => r.Week == 9) is { } nine && nine.Date == new DateTime(2026, 11, 30) && nine.Until == new DateTime(2026, 12, 4)
                && plan.Rows.First(r => r.Week == 14).Date == new DateTime(2027, 1, 4) && plan.Rows.All(r => !r.ByWeek)
                && new[] { (3, "exam", "Quiz 1"), (5, "deadline", "Assignment 1"), (6, "exam", "Midterm test"), (8, "holiday", "Mid-semester break"), (9, "exam", "Quiz 2"), (11, "deadline", "Assignment 2"), (12, "holiday", "Christmas Day"), (14, "deadline", "Final report") }
                    .All(w => plan.Rows.Any(r => r.Week == w.Item1 && r.Kind == w.Item2 && r.What.Contains(w.Item3)))
                // a hand-in with its own day keeps it, one of the week's is said to have none; the topic beside it is still there
                && plan.Rows.Single(r => r.What.Contains("Assignment 1")) is { InSpan: false, Until: null } a1 && a1.Date == new DateTime(2026, 11, 6)
                && plan.Rows.Single(r => r.What.Contains("Midterm")) is { InSpan: true } mid && mid.Date == new DateTime(2026, 11, 9) && mid.Until == new DateTime(2026, 11, 13)
                && !plan.Rows.Single(r => r.What.Contains("break")).InSpan && plan.Rows.Single(r => r.What.Contains("Christmas")).InSpan
                && plan.Rows.Any(r => r.Week == 5 && r.Kind == "class" && r.What == "Normal forms")
                && kinds.Count(k => k == "class") >= 6);
        });
        await Check("course plan: sentences in Chinese, the year from the session, a term exam in January in the next one", () =>
        {
            var plan = CoursePlanReader.Read(PlanOf(PlanProse), PlanToday);
            foreach (var r in plan.Rows) Console.WriteLine("      " + PlanSaid(r));
            (string Day, string Kind)[] want = [("2026-10-08", "class"), ("2026-10-22", "deadline"), ("2026-11-05", "exam"), ("2026-10-01", "holiday"), ("2026-11-19", "class"), ("2026-12-03", "deadline"), ("2026-12-17", "exam"), ("2027-01-14", "exam")];
            return Task.FromResult(!plan.NeedsYear && plan.Rows.Count == 8 && want.All(w => plan.Rows.Any(r => r.Date?.ToString("yyyy-MM-dd") == w.Day && r.Kind == w.Kind))
                && plan.Rows.First(r => r.Kind == "holiday").Until == new DateTime(2026, 10, 7) && plan.Rows[^1].Start == "09:00");
        });
        await Check("course plan: week numbers only, no day is made up until the first week is known, then the weeks are counted from it", () =>
        {
            var before = CoursePlanReader.Read(PlanOf(PlanWeeks), PlanToday);
            var plan = CoursePlanReader.Read(PlanOf(PlanWeeks), PlanToday, weekOne: new DateTime(2026, 10, 7));   // a Wednesday: its week begins on the 5th
            foreach (var r in plan.Rows) Console.WriteLine("      " + PlanSaid(r));
            return Task.FromResult(before.NeedsWeekOne && !before.NeedsYear && before.Rows.All(r => r.Date is null) && before.Rows.Count == 8
                && !plan.NeedsWeekOne && plan.Rows.All(r => r.ByWeek) && plan.Rows[0].Date == new DateTime(2026, 10, 5) && plan.Rows[4] is { } five && five.Date == new DateTime(2026, 11, 2) && five.Until == new DateTime(2026, 11, 15)
                && plan.Rows.Single(r => r.Kind == "exam").Date == new DateTime(2026, 10, 26) && plan.Rows.Single(r => r.Kind == "deadline").Date == new DateTime(2026, 11, 16) && plan.Rows[^1].Date == new DateTime(2026, 11, 30));
        });

        foreach (var (name, text, want) in new[]
        {
            ("a year written with one date gives the others theirs", "Lectures begin 5 October\nQuiz 1 on 2 November\nFinal exam 20 January 2027", "2026-10-05 class; 2026-11-02 exam; 2027-01-20 exam"),
            ("no year anywhere: it is asked, not guessed in silence", "Quiz 1 on 2 November\nReport due 4 December", "asks 2026"),
            ("the weekdays give the year", "Quiz 1: Mon 2 November\nReport due Fri 4 December\nExam: Tue 12 January", "2026-11-02 exam; 2026-12-04 deadline; 2027-01-12 exam"),
            ("the ways a plan writes a date", "2026/11/02 quiz\n04-12-2026 report due\n7-Dec-2026 test 2\n2026.12.18 lecture", "2026-11-02 exam; 2026-12-04 deadline; 2026-12-07 exam; 2026-12-18 class"),
            ("two days on one line are two items", "Semester 1 2026/2027\nLab 1 report due 16 October, Lab 2 report due 30 October", "2026-10-16 deadline; 2026-10-30 deadline"),
            ("第五周 and W6 are weeks, week 40% is not", "2026年10月5日 第一周 开课\n第五周 随堂测验\nW6 Project submission\nAttendance per week 40%", "2026-10-05 class; 2026-11-02 exam; 2026-11-09 deadline"),
            ("what stands in an empty cell belongs to the row above", "Week | Date | Topic\n5 | 2 Nov 2026 | Normal forms\n | | Quiz 1 in class\n6 | 9 Nov 2026 | Indexes", "2026-11-02 class; 2026-11-02 exam; 2026-11-09 class"),
            ("a hand-in inside a week keeps its own day", "Week 5 (2-6 Nov 2026): Normal forms, Assignment 1 due 6 Nov 2026\nWeek 6 (9-13 Nov 2026): Indexes", "2026-11-06 deadline; 2026-11-09 class"),
            ("a break with no number takes a week", "Week 7 (16 Nov 2026) Transactions\nMid-semester break\nWeek 8 Indexes\nWeek 9 Quiz 2", "2026-11-16 class; 2026-11-23 holiday; 2026-11-30 class; 2026-12-07 exam"),
            ("percentages, page numbers and room numbers are no dates", "Assignments 40%, exam 60%\nTextbook pages 12-16\nRoom 5.12, office hours by appointment", ""),
        })
            await Check("course plan: " + name, () =>
            {
                var plan = CoursePlanReader.Read(PlanOf(text), PlanToday);
                var got = plan.NeedsYear ? "asks " + plan.YearGuess : string.Join("; ", plan.Rows.Select(r => $"{r.Date:yyyy-MM-dd} {r.Kind}"));
                if (got != want) Console.WriteLine($"      got  {got}\n      want {want}\n      {string.Join(" | ", plan.Rows.Select(PlanSaid))}");
                return Task.FromResult(got == want);
            });

        foreach (var (name, text, want) in new[]
        {
            // a Chinese table as Word lays it out: days and hours beside their exam, one more in brackets, two days for one thing, a day still open
            ("the days a Chinese table writes beside the week's own", """
                XYZ305 操作系统 课程进度表
                2026—2027学年第一学期
                周次 | 日期 | 教学内容 | 作业与考核
                3 | 9月21日—9月25日 | 进程同步（中秋节9月25日放假） |
                4 | 9月28日—9月30日 | 死锁 | 作业1截止：9月30日 23:59
                6 | 10月8日—10月16日 | 内存管理 | 随堂测验（10月14日）
                8 | 10月26日—10月30日 | 期中复习 | 期中考试 10月28日 19:00-21:00 三教101
                9 | 11月2日—11月6日 | 文件系统 | 提交作业2（11月6日前）
                11 | 11月16日—11月20日 | 课程设计答辩 | 11月18日、11月20日分组进行
                12 | 待定 | 期末考试 | 时间另行通知
                """, "09-25 holiday 中秋节 放假; 09-21 class 进程同步; 09-30 deadline 23:59 作业1截止; 09-28 class 死锁; 10-14 exam 随堂测验; 10-08 class 内存管理; 10-28 exam 19:00 期中考试 三教101; 10-26 class 期中复习; 11-06 deadline 提交作业2; 11-02 class 文件系统; "
                    + "11-18 exam 课程设计答辩; 11-20 exam 课程设计答辩; 11-23 exam 期末考试"),
            // 12-24: no "due", no "截止": the column says that it is handed in; what is only given out that week is not
            ("the column of the homework names work without a word like due", """
                2026—2027学年第一学期
                周次 | 日期 | 教学内容 | 作业与考核
                2 | 9月14日—9月18日 | 进程与线程 | 布置作业1
                10 | 11月9日—11月13日 | 磁盘调度 | 实验报告
                11 | 11月16日—11月20日 | 实验报告讲评 | —
                """, "09-14 class 进程与线程; 11-09 deadline 实验报告; 11-09 class 磁盘调度; 11-16 class 实验报告讲评"),
            ("the same in English, with a date that column writes itself", """
                Semester 1, 2026/2027
                Week | Dates | Topic | Assessment
                3 | 19 - 23 Oct 2026 | Project scope | Assignment 1 released
                4 | 26 - 30 Oct 2026 | Design | Project consultation
                5 | 2 - 6 Nov 2026 | Testing | Lab report 2
                6 | 9 - 13 Nov 2026 | Review of the lab report | Essay, 12 Nov
                """, "10-19 class Project scope; 10-26 class Design; 11-02 deadline Lab report 2; 11-02 class Testing; 11-12 deadline Essay; 11-09 class Review of the lab report"),
            ("a Malay table: a hand-in and a presentation have their Malay words, the part of the day is no name", """
                Rancangan Pengajaran, Semester 1, Sidang Akademik 2026/2027
                Minggu | Tarikh | Topik | Penilaian
                5 | 9/11 - 13/11/2026 | Reka bentuk terperinci | Penghantaran Tugasan 1: 13/11/2026 (Jumaat) 5.00 pm
                6 | 16/11 - 20/11/2026 | Pengujian perisian | Ujian 1 (15%) 18/11/2026 8.30 malam DK 2
                 | 23/11 - 29/11/2026 | Cuti Pertengahan Semester |
                7 | 30/11 - 4/12/2026 | Penyelenggaraan | Pembentangan kumpulan
                """, "11-13 deadline 17:00 Penghantaran Tugasan 1; 11-09 class Reka bentuk terperinci; 11-18 exam 20:30 Ujian 1 (15%) DK 2; 11-16 class Pengujian perisian; 11-23 holiday Cuti Pertengahan Semester; 11-30 exam Pembentangan kumpulan; 11-30 class Penyelenggaraan"),
            ("a syllabus in English: when the paper was made is no day of the course, the month stands once before two days", """
                MNO101 Introduction to Statistics: Syllabus, Fall 2026
                Last updated: August 30, 2026
                Lectures: Mondays and Wednesdays, 10:00-11:15 am, Hall B. Office hours: Tuesdays 2-4 pm.
                HW1 due Friday, Sept 25 by 11:59 pm
                Last day to drop the course: October 9
                Midterm exam: Wednesday, October 21, in class
                Nov 25-27: Thanksgiving break, no classes
                Final exam: December 18, 2:00-5:00 pm, Hall B
                """, "09-25 deadline 23:59 HW1 due; 10-09 deadline Last day to drop the course; 10-21 exam Midterm exam, in class; 11-25 holiday Thanksgiving break, no classes; 12-18 exam 14:00 Final exam, Hall B"),
            // 12-24: what four real plans from the web showed (the texts here are made up)
            ("an American plan: 9/16 has one reading, so 9/02 is September too; under Assignments everything is one, but not what is to be read", """
                CS222 Computing for Everyone, Fall 2026
                Class | Date | Topic | Assignments
                1 | 8/31 | What a program is | Robot walk
                 | 9/02 | No class - College is closed |
                2 | 9/09 | Lists | Chapter 2
                3 | 9/16 | Functions | Drawing notes
                12 | 12/9 | Final presentations |
                """, "08-31 deadline Robot walk; 08-31 class What a program is; 09-02 holiday No class - College is closed; 09-09 class Lists; 09-16 deadline Drawing notes; 09-16 class Functions; 12-09 exam Final presentations"),
            ("the same with the year behind it, and a mark that looks like a day", "Date | Topic\n9/02/2026 | Lists\n9/16/2026 | Quiz 1 (5/20 marks)\n10/07/2026 | Trees", "09-02 class Lists; 09-16 exam Quiz 1 (5/20 marks); 10-07 class Trees"),
            ("day first when one of its days says so", "Date | Topic\n9/10/2026 | Lists\n16/10/2026 | Quiz 1\n5/11/2026 | Trees", "10-09 class Lists; 10-16 exam Quiz 1; 11-05 class Trees"),
            ("a list in one cell, its marks no letters of the name; an hour with a point; a month alone is no name", """
                CS300 Languages, Fall 2026
                Week | Date | Topics
                5 | 28 Sept - 2 Oct 2026 | • Data types • Midterm exam
                6 | 5 Oct 2026 | 10月
                15 | 10 Dec 2026 | • Scripts • Final exam (10 December 2026, 10.15 AM - 12.15 PM)
                """, "09-28 exam Midterm exam; 09-28 class Data types; 12-10 exam 10:15 Final exam; 12-10 class Scripts"),
            ("a day with th, and the number of a quiz before a month", """
                MNO110 Physics, 2026 Fall
                Class dates | Topic | Assessments
                2-6 Nov | Waves | Quiz 9 Nov 10
                7-11 Dec | Review | Homework 14 is due on the 16th of Dec
                """, "11-10 exam Quiz 9; 11-02 class Waves; 12-16 deadline Homework 14 is due; 12-07 class Review"),
            ("the weeks an exam covers are not when it is; one sentence about week 1 asks nothing; the number of a class is no name; where it is held is no topic", """
                MNO120 Biology, Fall 2026
                Read the booklet in week 1
                Lecture | Date | Note
                # 1 | 7 Sept 2026 |
                # 2 | 9 Sept 2026 | Cells
                Test 1 | 20 | October 2, in-class (50 mins)
                Test 2 | 20 | October 23, in-class (50 mins)
                Holiday (No classes) | | October 12
                Nov 2 | Genes |
                Nov 4 | Tissue |
                Nov 6 | Organs |

                The test covers the material of weeks 1-7.
                """, "09-09 class Cells; 10-02 exam Test 1; 10-23 exam Test 2; 10-12 holiday Holiday (No classes); 11-02 class Genes; 11-04 class Tissue; 11-06 class Organs"),
            ("several days for one thing, in a table and in a sentence; the hour of a bracket cut in two is left out; the head of a part is no exam", """
                Fall 2026
                Work | Share | Due Date
                Participation | 5% | Ongoing
                Online quizzes | 15% | September 23 Nov 4 November 11
                Term Test | 30% | October 21 (during class)

                Lab tests are held on 5 Oct, 12 Oct and 19 Oct.
                The practical exam is on 10 December, it will be necessary 8 p.m.).
                Tests and Quizzes
                """, "09-23 exam Online quizzes; 11-04 exam Online quizzes; 11-11 exam Online quizzes; 10-21 exam Term Test; 10-05 exam Lab tests are held; 10-12 exam Lab tests are held; 10-19 exam Lab tests are held; 12-10 exam The practical exam is on, it will be necessary"),
            ("graded work named after 'Assessment:', and a year in brackets behind a day", """
                Date | Topic
                9 Nov 2026 | Assessment: group discussion (15%)
                16 Nov 2026 | Cuti Hari Pekerja (16 Nov ‘26)
                """, "11-09 exam Assessment: group discussion (15%); 11-16 holiday Cuti Hari Pekerja"),
            ("work that is given out is not due, and testing as a topic is no exam (12-25)", """
                Week | Dates | Topic | Assessment
                3 | 28 Sept - 2 Oct 2026 | Mapping to tables | Assignment 1 given
                4 | 5-9 Oct 2026 | 软件测试 | Assignment 1 due
                5 | 12-16 Oct 2026 | Normal forms | Test 1
                """, "09-28 class Mapping to tables; 10-05 deadline Assignment 1 due; 10-05 class 软件测试; 10-12 exam Test 1; 10-12 class Normal forms"),
            ("the weeks a test is about are not an exam of six weeks (12-25)", """
                Week | Dates | Topic | Assessment
                7 | 26-30 Oct 2026 | Revision | Mid-semester test
                Item | Share
                Mid-semester test (Weeks 1-6) | 25%
                Test 2, covers Weeks 7-11 | 20%
                Essay due Week 8 10%
                Test 3 in Week 9, covers Weeks 1-7 20%
                Test 4 | in Week 10, covers Weeks 8-9 | 20%
                Final exam all topics 40%
                """, "10-26 exam Mid-semester test; 10-26 class Revision; 11-02 deadline Essay due 10%; 11-09 exam Test 3; 11-16 exam Test 4"),   // 01-01: the week a test is in stands before those it covers; the exam without a week has none
            ("weeks written with the month first", "2026-2027学年第一学期\n周次 | 日期 | 内容 | 考核\n1 | 9/7-9/11 | 绪论 |\n2 | 9/14-9/18 | 进程 | 9/16 测验\n3 | 9.21-9.25 | 死锁 |", "09-07 class 绪论; 09-16 exam 测验; 09-14 class 进程; 09-21 class 死锁"),
        })
            await Check("course plan: " + name, () =>
            {
                var plan = CoursePlanReader.Read(PlanOf(string.Join('\n', text.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd().EndsWith(" |", StringComparison.Ordinal) ? l.TrimEnd() + " " : l))), new DateTime(2026, 9, 8));
                var got = plan.NeedsYear ? "asks" : string.Join("; ", plan.Rows.Select(r => $"{r.Date:MM-dd} {r.Kind}{(r.Start.Length > 0 ? " " + r.Start : "")} {r.What}"));
                if (got != want) Console.WriteLine($"      got  {got}\n      want {want}");
                return Task.FromResult(got == want);
            });

        await Check("course plan: a break written with its first and last day keeps no piece of them in its name", () =>
        {
            var said = new[] { "Mid-semester break, 15 to 21 February 2027", "Mid-semester break 15-21 February 2027", "Mid-semester break (15th to 21st February 2027)", "期中放假 2月15日至21日", "Cuti pertengahan semester, 15 hingga 21 Februari 2027" }
                .Select(t => CoursePlanReader.Read(PlanOf("2027\n" + t), PlanToday).Rows.First(r => r.Kind == "holiday").What).ToList();
            // a number that is the thing's own stays
            var own = CoursePlanReader.Read(PlanOf("2026\nQuiz 1 - 5 Nov 2026\nLab 3 to 6 Nov 2026"), PlanToday).Rows.Select(r => r.What).ToList();
            Console.WriteLine("      " + string.Join(" | ", said) + " || " + string.Join(" | ", own));
            return Task.FromResult(said.All(s => !s.Any(c => char.IsDigit(c) || c is '(' or ')') && !s.EndsWith(" to", StringComparison.Ordinal) && s.Length > 3) && own[0] == "Quiz 1");
        });
        await Check("course plan: a cell that wraps comes near the next row of a PDF without borders, and W3 and W4 stay two rows (12-25)", () =>
        {
            // the real page: rows 26 points apart, the second line of a cell 11 under the first
            var words = new List<(string Text, double X0, double Y0, double X1, double Y1)>();
            void Put(double x, double y, string text) { foreach (var w in text.Split(' ')) { words.Add((w, x, y, x + w.Length * 5, y + 12.4)); x += w.Length * 5 + 3; } }
            string[][] rows = [["Week", "Topic", "Tutorial", "Due"], ["W1", "Computer systems overview", "T1"], ["W2", "Data representation", "T2"], ["W3", "Boolean algebra and", "T3", "Lab report 1"], ["W4", "Instruction sets", "T4"], ["W5", "Assembly language", "T5", "Quiz 1"], ["W6", "Pipelining", "T6"]];
            double[] at = [50, 110, 300, 400];
            for (var r = 0; r < rows.Length; r++)
                for (var c = 0; c < rows[r].Length; c++) Put(at[c], 114.3 + 26 * r, rows[r][c]);
            Put(at[1], 114.3 + 26 * 3 + 11, "logic gates");
            var lines = CoursePlanReader.Rows(1, words).Select(l => l.Text).ToList();
            Console.WriteLine("      " + string.Join(" / ", lines));
            return Task.FromResult(lines.Count == 7 && lines[3].StartsWith("W3\tBoolean algebra and logic gates\tT3", StringComparison.Ordinal) && lines[4].StartsWith("W4\tInstruction sets", StringComparison.Ordinal));
        });
        await Check("course plan: 'open 24/7' is no 24 July and asks for no year; with other days in July it is one", () =>
        {
            var desk = CoursePlanReader.Read(PlanOf("XYZ115 Computing\nThe help desk answers 24/7\nWeek 1: Lists\nWeek 2: Quiz 1"), new DateTime(2026, 9, 8));
            var july = CoursePlanReader.Read(PlanOf("XYZ115 Computing, 2027\n17/7 Lists\n24/7 Quiz 1"), new DateTime(2027, 6, 8), 2027);
            Console.WriteLine($"      year {desk.NeedsYear}, week {desk.NeedsWeekOne}; {string.Join("; ", july.Rows.Select(PlanSaid))}");
            return Task.FromResult(!desk.NeedsYear && desk.NeedsWeekOne && desk.Rows.Count == 2 && july.Rows.Select(r => r.Date).SequenceEqual([new DateTime(2027, 7, 17), new DateTime(2027, 7, 24)]));
        });
        await Check("course plan: the course is the one beside 'Course code', what must be passed before it is not; NEU*2000 is a code too", () =>
        {
            string? Of(string text) => CoursePlanReader.Read(PlanOf(text), new DateTime(2026, 9, 8)).Course;
            var (said, most, only) = (Of("Pre-requisite: ABC112\nCourse code: ABC 212\n9/10/2026 Quiz 1"), Of("NEU*2000 Biology\nRoom HALL102\n9/10/2026 Quiz 1"), Of("XYZ115 Computing\n9/10/2026 Quiz 1"));
            Console.WriteLine($"      {said}, {most}, {only}");
            return Task.FromResult(said == "ABC212" && most == "NEU2000" && only == "XYZ115");
        });
        await Check("course plan: the midterm of one day, named three ways in the table and the text, is one line with its hour", () =>
        {
            var plan = CoursePlanReader.Read(PlanOf("Date | Topic\n23/10/2026 | Senses; midterm examination\n23/10/2026 1:00 pm | Midterm Exam\n23/10/2026 | Mid-term exam (in the hall)\n23/10/2026 | Quiz 3\n23/10/2026 | Online quiz 3 (10%)"), new DateTime(2026, 9, 8));
            var list = CoursePlanEntries.Of(plan, new DateTime(2026, 9, 8), []);
            Console.WriteLine("      " + string.Join("; ", list.Select(EntrySaid)));
            return Task.FromResult(list.Count(e => e.Group == PlanGroup.Due) == 2 && list.Any(e => e.Title == "Midterm Exam" && e.Row.Start == "13:00"));
        });
        await Check("course plan: one exam under two spellings is listed once", () =>
        {
            var plan = CoursePlanReader.Read(PlanOf("Date | Topic\n9/10/2026 | Midterm exam\n9/10/2026 | Mid-term Exam\n16/10/2026 | Quiz 1"), new DateTime(2026, 9, 8));
            return Task.FromResult(plan.Rows.Count == 3 && CoursePlanEntries.Of(plan, new DateTime(2026, 9, 8), []).Count == 2);
        });
        await Check("course plan: a table with borders: a wrapped day, a cell in the middle of its row, a week with two rows", () =>
        {
            var words = new List<(string, double, double, double, double)>();
            var rules = new List<(bool, double, double, double)>();
            void Put(double x, double y, string text) { foreach (var w in text.Split(' ')) { var wide = w.Any(c => c > '\u2E80') ? 0.018 : 0.009; words.Add((w, x, y, x + w.Length * wide, y + 0.012)); x += w.Length * wide + 0.004; } }
            void Flat(double y, double from = 0.1) => rules.Add((true, y, from, 0.9));
            foreach (var x in new[] { 0.1, 0.2, 0.4, 0.65, 0.9 }) rules.Add((false, x, 0.1, 0.245));
            foreach (var y in new[] { 0.1, 0.13, 0.175, 0.245 }) Flat(y);
            Flat(0.21, 0.2);   // week 9 has two rows
            Put(0.11, 0.06, "XYZ305 操作系统");
            Put(0.11, 0.105, "周次"); Put(0.21, 0.105, "日期"); Put(0.41, 0.105, "内容"); Put(0.66, 0.105, "考核");
            Put(0.13, 0.146, "8"); Put(0.21, 0.139, "10 月 26 日—"); Put(0.21, 0.153, "10 月 30 日"); Put(0.41, 0.146, "复习"); Put(0.66, 0.139, "期中考试 10 月"); Put(0.66, 0.153, "28 日 19:00");
            Put(0.13, 0.20, "9"); Put(0.21, 0.185, "11 月 3 日"); Put(0.41, 0.185, "文件"); Put(0.21, 0.22, "11 月 5 日"); Put(0.41, 0.22, "磁盘"); Put(0.66, 0.22, "实验报告截止");
            Put(0.11, 0.30, "2026-2027 学年");
            var rows = CoursePlanReader.Rows(1, words, rules);
            foreach (var r in rows) Console.WriteLine("      " + r.Text.Replace("\t", " | "));
            var said = string.Join("; ", CoursePlanReader.Read(rows, new DateTime(2026, 9, 8)).Rows.Select(r => $"{r.Date:MM-dd} W{r.Week} {r.Kind} {r.What}"));
            if (said != "10-28 W8 exam 期中考试; 10-26 W8 class 复习; 11-03 W9 class 文件; 11-05 W9 deadline 实验报告截止; 11-05 W9 class 磁盘") Console.WriteLine("      " + said);
            return Task.FromResult(rows.Count == 6 && rows[2].Text == "8\t10月26日—10月30日\t复习\t期中考试10月28日19:00" && said == "10-28 W8 exam 期中考试; 10-26 W8 class 复习; 11-03 W9 class 文件; 11-05 W9 deadline 实验报告截止; 11-05 W9 class 磁盘");
        });

        await Check("course plan: a table with no border at its sides, a hand-in over two weeks is listed once", () =>
        {
            var words = new List<(string, double, double, double, double)>();
            var rules = new List<(bool, double, double, double)>();
            void Put(double x, double y, string text) { foreach (var w in text.Split(' ')) { words.Add((w, x, y, x + w.Length * 0.009, y + 0.012)); x += w.Length * 0.009 + 0.004; } }
            foreach (var x in new[] { 0.2, 0.4, 0.65 }) rules.Add((false, x, 0.1, 0.22));
            foreach (var y in new[] { 0.1, 0.13, 0.16, 0.22 }) rules.Add((true, y, 0.1, 0.9));
            rules.Add((true, 0.19, 0.1, 0.65));   // the last cell of the last two weeks is one
            Put(0.11, 0.105, "Week"); Put(0.21, 0.105, "Dates"); Put(0.41, 0.105, "Topic"); Put(0.66, 0.105, "Assessment");
            Put(0.11, 0.137, "3"); Put(0.21, 0.137, "19-23 Oct 2026"); Put(0.41, 0.137, "Sets"); Put(0.66, 0.137, "Quiz 1");
            Put(0.11, 0.167, "4"); Put(0.21, 0.167, "26-30 Oct 2026"); Put(0.41, 0.167, "Graphs"); Put(0.66, 0.183, "Assignment 1 due 6 Nov 2026");
            Put(0.11, 0.197, "5"); Put(0.21, 0.197, "2-6 Nov 2026"); Put(0.41, 0.197, "Trees");
            var rows = CoursePlanReader.Rows(1, words, rules);
            foreach (var r in rows) Console.WriteLine("      " + r.Text.Replace("\t", " | "));
            var said = string.Join("; ", CoursePlanReader.Read(rows, new DateTime(2026, 9, 8)).Rows.Select(r => $"{r.Date:MM-dd} W{r.Week} {r.Kind} {r.What}"));
            if (said != "10-19 W3 exam Quiz 1; 10-19 W3 class Sets; 11-06 W4 deadline Assignment 1 due; 10-26 W4 class Graphs; 11-02 W5 class Trees") Console.WriteLine("      " + said);
            return Task.FromResult(rows.Count == 4 && rows[1].Text == "3\t19-23 Oct 2026\tSets\tQuiz 1" && said.StartsWith("10-19 W3 exam Quiz 1; 10-19 W3 class Sets; 11-06 ", StringComparison.Ordinal)
                && said.EndsWith("10-26 W4 class Graphs; 11-02 W5 class Trees", StringComparison.Ordinal) && said.Split("Assignment 1").Length == 2);
        });

        await Check("course plan: words with their places become rows, a cell that wraps stays one cell", () =>
        {
            var words = new List<(string, double, double, double, double)>();
            void Put(double x, double y, string text)
            {
                foreach (var w in text.Split(' ')) { words.Add((w, x, y, x + w.Length * 0.008, y + 0.012)); x += (w.Length + 1) * 0.008; }
            }

            Put(0.1, 0.10, "Week"); Put(0.2, 0.10, "Date"); Put(0.4, 0.10, "Topic"); Put(0.7, 0.10, "Assessment");
            Put(0.1, 0.14, "5"); Put(0.2, 0.14, "2-6 Nov 2026"); Put(0.4, 0.14, "Normal forms and"); Put(0.4, 0.155, "dependencies"); Put(0.7, 0.14, "Quiz 1");
            Put(0.4, 0.195, "Transactions and"); Put(0.1, 0.2025, "6"); Put(0.2, 0.2025, "9-13 Nov 2026"); Put(0.4, 0.21, "recovery");
            Put(0.1, 0.25, "7"); Put(0.2, 0.25, "16-20 Nov 2026"); Put(0.4, 0.25, "Indexes"); Put(0.7, 0.25, "Report 1 due");
            var rows = CoursePlanReader.Rows(3, words);
            foreach (var r in rows) Console.WriteLine("      " + r.Text.Replace("\t", " | "));
            var plan = CoursePlanReader.Read(rows, PlanToday);
            return Task.FromResult(rows.Count == 4 && rows[1].Text == "5\t2-6 Nov 2026\tNormal forms and dependencies\tQuiz 1" && rows[2].Text == "6\t9-13 Nov 2026\tTransactions and recovery"
                && plan.Rows.Select(r => (r.Week, r.Kind, r.Page)).SequenceEqual([(5, "exam", 3), (5, "class", 3), (6, "class", 3), (7, "deadline", 3), (7, "class", 3)]));
        });
    }
}
