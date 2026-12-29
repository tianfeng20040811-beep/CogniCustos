using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>C58 and C56 of the second sixty sentences (12-24): the place, the lecturer, the share of the mark and the week, out of the plan of the course that was asked about.</summary>
    private static async Task PlanFactChecksAsync()
    {
        await Check("plan fact (C58): the place, the lecturer and the share are read as such questions in both languages; the student's own things, an exam's room and other talk are none", () =>
        {
            (string Said, string? Is)[] cases =
            [
                ("系统分析在哪儿上课", "Place|系统分析|"), ("系统分析这门课在哪个教室？", "Place|系统分析|"), ("数据库原理的上课地点是哪里", "Place|数据库原理|"), ("ABC221 在哪上课", "Place|ABC221|"),
                ("where is the systems analysis class held?", "Place|systems analysis|"), ("which room is the database lecture in", "Place|database|"), ("What's the venue for ABC221?", "Place|ABC221|"), ("Where is ABC221 held?", "Place|ABC221|"),
                ("系统分析是谁教的", "Teacher|系统分析|"), ("谁教数据库原理", "Teacher|数据库原理|"), ("数据库原理的讲师是谁", "Teacher|数据库原理|"),
                ("who teaches the systems analysis course?", "Teacher|systems analysis|"), ("who is the lecturer for ABC221", "Teacher|ABC221|"), ("who's our database lecturer", "Teacher|database|"),
                ("数据库原理的小组汇报占多少分", "Share|数据库原理|小组汇报"), ("期末考试占百分之几", "Share||期末考试"), ("how much is the group presentation worth", "Share||group presentation"),
                ("what percentage is Test 1", "Share||Test 1"), ("how much is Test 1 of ABC221 worth", "Share|ABC221|Test 1"), ("how much does the group presentation in the database course count for", "Share|database|group presentation"),
                ("我的作业在哪儿", null), ("明天在哪儿上课", null), ("下午的课在哪上", null), ("where is my homework", null), ("where is my next class", null), ("where is the exam held", null), ("考试在哪儿考", null),
                ("线性代数考试在哪个教室", null), ("who is my supervisor", null), ("图书馆在哪儿", null), ("系统分析什么时候上课", null), ("这门课在哪儿上", null), ("把小组会改到B2教室", null),
            ];
            static string? Of(string said) => PlanFact.Of(said) is { } q ? $"{q.Kind}|{q.Course}|{q.Thing}" : null;
            var wrong = cases.Where(c => Of(c.Said) != c.Is).ToList();
            foreach (var (said, want) in wrong) Console.WriteLine($"      {said}: {Of(said) ?? "none"}, not {want ?? "none"}");
            return Task.FromResult(wrong.Count == 0);
        });

        const string zh = "XYZ110 数据库原理 课程安排。讲师：讲师甲。地点：三号楼二层。第 1\n周：绪论。第 2 周：关系模型。第 3 周：范式。\n\n考核方式。作业一占 10%，第 5 周交。期中小测在第 8 周，占 20%。小组汇报在第\n12 周，占 10%。期末考试占 60%。";
        const string en = "Course Plan ABC221 Systems Analysis. Lecturer: Dr. Example Name. Venue: Hall B2.\nWeek 1: Introduction. Week 2: Requirements elicitation.\n\nAssessment. Assignment 1 (20%) is due in week 6. Test 1 (15%) is in week 9.\nGroup presentation (15%) is in week 13. Final exam: 50%.";
        await Check("plan fact (C58): what the plan says is read out with its words; two rooms, a thing it has no share for, or no such line give nothing", () =>
        {
            (string Text, PlanFact.Kind Kind, string Thing, string? Value)[] cases =
            [
                (en, PlanFact.Kind.Place, "", "Hall B2"), (zh, PlanFact.Kind.Place, "", "三号楼二层"), (en, PlanFact.Kind.Teacher, "", "Dr. Example Name"), (zh, PlanFact.Kind.Teacher, "", "讲师甲"),
                (zh, PlanFact.Kind.Share, "作业一", "10%"), (zh, PlanFact.Kind.Share, "小测", "20%"), (zh, PlanFact.Kind.Share, "小组汇报", "10%"), (zh, PlanFact.Kind.Share, "期末考试", "60%"), (zh, PlanFact.Kind.Share, "实验", null),
                (en, PlanFact.Kind.Share, "Test 1", "15%"), (en, PlanFact.Kind.Share, "assignment 1", "20%"), (en, PlanFact.Kind.Share, "final exam", "50%"), (en, PlanFact.Kind.Share, "group presentation", "15%"), (en, PlanFact.Kind.Share, "Test 10", null),
                ("Venue: Hall B2. Tutorial room: C1.\nVenue: DK1.", PlanFact.Kind.Place, "", null), ("Week 1: Rooms and doors.", PlanFact.Kind.Place, "", null),
                ("平时成绩 40%（作业一 10%，作业二 20%，出勤 10%）", PlanFact.Kind.Share, "作业二", "20%"), ("Assignment 1 | 20%\nTest 1 | 30%\nFinal exam | 50%", PlanFact.Kind.Share, "Test 1", "30%"),
            ];
            static string? Of(string text, PlanFact.Kind kind, string thing) => PlanFact.Find(new PlanFact.Question(kind, null, thing), [new KnowledgeHit("plan.pdf", text, 1, 1, 1, text)])?.Value;
            var wrong = cases.Where(c => Of(c.Text, c.Kind, c.Thing) != c.Value).ToList();
            foreach (var (text, kind, thing, value) in wrong) Console.WriteLine($"      {kind} {thing}: {Of(text, kind, thing) ?? "none"}, not {value ?? "none"} | {text[..Math.Min(40, text.Length)]}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("plan fact (E58): what a week has in it is read as such a question, and the plan's own row or sentence is the answer; another question, or a week the plan has not, gives nothing", () =>
        {
            (string Said, int? Week)[] asked =
            [
                ("数据库原理第二周讲什么", 2), ("第 2 周上什么内容", 2), ("请问第十二周有什么", 12), ("第5周的内容是什么", 5), ("ABC221 第三周学啥", 3), ("第八周考什么", 8),
                ("What do we cover in week 2 of the database course?", 2), ("what is week 3 about", 3), ("Which topics are in week 5?", 5), ("what's due in week 6 of ABC221", 6),
                ("关系模型是第几周讲的", null), ("which week covers joins", null), ("what do I have in week 2", null), ("第二周周三交作业一", null), ("这周讲什么", null), ("what week is it", null), ("第二周的小组会改到第三周", null),
            ];
            (string Text, int Week, string Lines)[] of =
            [
                (zh, 2, "第 2 周：关系模型"), (zh, 1, "第 1 周：绪论"), (zh, 8, "期中小测在第 8 周，占 20%"), (zh, 12, "小组汇报在第 12 周，占 10%"), (zh, 7, ""), (en, 2, "Week 2: Requirements elicitation."), (en, 13, "Group presentation (15%) is in week 13."),
                ("Week 1\n14 Sep\nIntroduction\nWeek 2-3\n21 Sep\nRelational model", 3, "Week 2-3 21 Sep Relational model"),
            ];
            var on = new (string Before, string Said, string? Whole)[]
            {
                ("系统分析第二周讲什么", "那第三周呢？", "系统分析第3周讲什么"), ("系统分析第二周讲什么", "第三周讲什么", "系统分析第3周讲什么"), ("What do we cover in week 2 of the database course?", "and week 3?", "What do we cover in week 3 of the database course?"),
                ("What do we cover in week 2 of the database course?", "what about week 5", "What do we cover in week 5 of the database course?"), ("系统分析第二周讲什么", "数据库原理第三周讲什么", null), ("系统分析第二周讲什么", "第三周有测验吗", null),
                ("系统分析在哪儿上课", "那第三周呢？", null), ("系统分析第二周讲什么", "谢谢", null), ("系统分析第二周讲什么", "第三周我请假", null),
            };
            static string Of(string text, int week) => string.Join(" / ", WeekAsked.In(week, [new KnowledgeHit("plan.pdf", text, 1, 1, 1, text)]).Select(l => l.Text));
            var wrong = asked.Where(a => WeekAsked.WeekOf(a.Said) != a.Week).Select(a => $"{a.Said}: {WeekAsked.WeekOf(a.Said)?.ToString() ?? "none"}")
                .Concat(of.Where(o => Of(o.Text, o.Week) != o.Lines).Select(o => $"week {o.Week}: {Of(o.Text, o.Week)}, not {o.Lines}"))
                .Concat(on.Where(o => WeekAsked.GoesOn(o.Before, o.Said) != o.Whole).Select(o => $"{o.Before} / {o.Said}: {WeekAsked.GoesOn(o.Before, o.Said) ?? "none"}")).ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("plan fact (C56, C58): asked in the chat, the program answers from the plan of that course, the quiz's week too when it stands in another passage; of a course with no plan nothing is taken from another one", async () =>
        {
            var (folder, was) = (Path.Combine(AppContext.BaseDirectory, "planfact-" + Guid.NewGuid().ToString("N")[..6]), PromptLanguage.Code);
            var wrong = new List<string>();
            try
            {
                foreach (var (code, said, has, not) in new[]
                         {
                             ("zh", "数据库原理的小测是哪一周", "第 8 周", "第 2 周"), ("zh", "系统分析在哪儿上课", "Hall B2", "三号楼"), ("zh", "数据库原理在哪个教室上课", "三号楼二层", "Hall"), ("zh", "ABC221 的老师是谁", "Dr. Example Name", "讲师甲"),
                             ("zh", "数据库原理的小组汇报占多少分", "10%", "15%"), ("en", "Where is the systems analysis class held?", "Hall B2", "三号楼"), ("en", "Who teaches the database course?", "讲师甲", "Example"),
                             ("en", "How much is Test 1 of ABC221 worth?", "15%", "20%"), ("en", "What do we cover in week 2 of the database course?", "第 2 周：关系模型", "Requirements"), ("zh", "系统分析第二周讲什么", "Requirements elicitation", "关系模型"), ("zh", "线性代数在哪儿上课", "", "Hall B2"), ("en", "Where is the linear algebra class held?", "", "Hall B2"),
                         })
                {
                    PromptLanguage.Set(code);
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
                    // each paragraph is a passage of its own, as the PDF's were
                    await rt.Knowledge.IndexAsync("XYZ110_课程安排.txt", zh);
                    await rt.Knowledge.IndexAsync("ABC221_course_plan.txt", en);
                    rt.AddModel(new ReadingModel("ask"));
                    var log = new List<string>();
                    rt.Log += log.Add;
                    var reply = await rt.ChatReplyAsync(said);
                    if (has.Length > 0 && (!reply.ByProgram || !reply.Answer.Contains(has, StringComparison.Ordinal)) || reply.Answer.Contains(not, StringComparison.Ordinal)) wrong.Add($"{said}: {reply.Answer} [{reply.Route?.Kind} {reply.Route?.Basis}] {reply.Retrieval} | {string.Join(" / ", log)}");
                }

                // 12-24: the next question names the week alone, and the course is still the one before
                foreach (var (code, first, then, has) in new[] { ("zh", "系统分析第二周讲什么", "那第一周呢？", "Introduction"), ("en", "What do we cover in week 2 of the database course?", "and week 3?", "第 3 周：范式") })
                {
                    PromptLanguage.Set(code);
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
                    await rt.Knowledge.IndexAsync("XYZ110_课程安排.txt", zh);
                    await rt.Knowledge.IndexAsync("ABC221_course_plan.txt", en);
                    rt.AddModel(new ReadingModel("ask"));
                    await rt.ChatReplyAsync(first);
                    var reply = await rt.ChatReplyAsync(then);
                    if (!reply.ByProgram || !reply.Answer.Contains(has, StringComparison.Ordinal)) wrong.Add($"{first} / {then}: {reply.Answer} [{reply.Route?.Kind} {reply.Route?.Basis}] {reply.Retrieval}");
                }
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
            }

            foreach (var line in wrong) Console.WriteLine("      " + line);
            return wrong.Count == 0;
        });
    }
}
