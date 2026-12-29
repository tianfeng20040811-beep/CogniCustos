using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 47, 3-2: the sentences of the material about what is examined, with a made-up model.</summary>
internal static partial class Program
{
    private static async Task ExamHintChecks()
    {
        await Check("exam hints 47 3-2: how plainly a sentence says it, in Chinese, English and Malay", () =>
        {
            (string Text, ExamHintKind Want)[] cases =
            [
                ("This part is likely to be tested.", ExamHintKind.Plain), ("Recursion comes up in every final.", ExamHintKind.Plain),
                ("Questions on this are often asked in the midterm.", ExamHintKind.Plain), ("You need to know the three normal forms.", ExamHintKind.Plain),
                ("Key point: a stack is LIFO.", ExamHintKind.Plain), ("Remember that arrays start at 0.", ExamHintKind.Word),
                ("★ 栈和队列的区别", ExamHintKind.Plain), ("这一节每年都考，至少两道题。", ExamHintKind.Plain), ("请大家记住这个公式。", ExamHintKind.Plain),
                ("本章重点是二叉树的遍历。", ExamHintKind.Plain), ("必须熟练掌握冒泡排序。", ExamHintKind.Plain),
                ("Topik ini akan keluar dalam peperiksaan.", ExamHintKind.Plain), ("Pelajar mesti tahu tiga sebab ini.", ExamHintKind.Plain),
                // speaks of an exam without saying it plainly: for the model, or for the student
                ("Many lost marks here in the final, so practise it.", ExamHintKind.Mention), ("小测里有一道类似的。", ExamHintKind.Mention),
                // a word that may mean it
                ("Three important people in history shaped this policy.", ExamHintKind.Word), ("It is likely that the harbour was built before 1800.", ExamHintKind.Word),
                ("Note that n is positive.", ExamHintKind.Word), ("这是一个重要的里程碑。", ExamHintKind.Word),
                // an exam's date, time, place, length or share of the marks is not a hint
                ("The final exam is on 12 January at 9:00 am in the main hall.", ExamHintKind.None), ("The quiz is worth 10% of your grade.", ExamHintKind.None),
                ("期末考试占总成绩的 40%，时长两小时。", ExamHintKind.None), ("测验在第 7 周，地点另行通知。", ExamHintKind.None),
                ("Peperiksaan akhir pada pukul 9 pagi di dewan utama.", ExamHintKind.None), ("Remember: the exam starts at 9:00 am.", ExamHintKind.None),
                // and these are not about an exam at all
                ("Test the function with an empty stack and print the final value.", ExamHintKind.None), ("抽样时要考虑样本量，参考附录的表。", ExamHintKind.None),
                ("The test data has five rows.", ExamHintKind.None), ("重点大学的学生单独算一组。", ExamHintKind.None), ("A stack gives back the newest item first.", ExamHintKind.None),
                ("The t-test compares two means.", ExamHintKind.None), ("Unit tests and integration tests check different things.", ExamHintKind.None),
                ("One regression finals question asks for the slope.", ExamHintKind.Mention), ("Your test covers recursion and stacks.", ExamHintKind.Mention), ("他在考古现场思考了很久。", ExamHintKind.None),
            ];
            var wrong = cases.Select(c => (c.Text, c.Want, Got: ExamHints.Of(c.Text))).Where(c => c.Got != c.Want).ToList();
            foreach (var (text, want, got) in wrong) Console.WriteLine($"      {want} but {got}: {text}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("exam hints 47 3-2: twelve sentences another line wrote before it saw these rules: no hint is lost, none of the others is said to be one", () =>
        {
            string[] hints =
            [
                "You will be asked to draw a control flow graph in the final, so practise at least three of them.",
                "★ Must know: verification asks whether we built the product right, validation asks whether we built the right product.",
                "这三个范式每年都考，做题的时候要写出判断的过程。", "重点掌握：事务的四个特性，要能各举一个例子。",
                "Penting: anda mesti tahu beza antara TCP dan UDP untuk peperiksaan akhir.",
                "Soalan tentang subnet selalu keluar dalam ujian, jadi buat latihan di halaman 14.",
            ];
            string[] others =
            [
                "The midterm is on Tuesday of week 7 at 10 am in Hall B.", "Regression tests run every night on the build server and take about forty minutes.",
                "期中考试安排在第 8 周周三上午，地点在三号楼 201。", "索引对查询速度很重要，但是会让写入变慢。",
                "Ujian pertengahan semester menyumbang 20% daripada markah keseluruhan.", "Many important people in the history of the Internet worked at universities.",
            ];
            var lost = hints.Where(h => ExamHints.Of(h) is not (ExamHintKind.Plain or ExamHintKind.Mention)).ToList();
            var said = others.Where(o => ExamHints.Of(o) is ExamHintKind.Plain or ExamHintKind.Mention).ToList();
            foreach (var h in lost) Console.WriteLine($"      lost ({ExamHints.Of(h)}): {h}");
            foreach (var o in said) Console.WriteLine($"      said ({ExamHints.Of(o)}): {o}");
            return Task.FromResult(lost.Count == 0 && said.Count == 0);
        });

        await Check("exam hints 47 3-2: words that only look like an exam in real lectures (49 of them, 12-24) are none, and the ways to name a test still count", () =>
        {
            string[] none =
            [
                "This is a test picture with 40 grey levels.", "Litmus test: can you say it in one sentence?", "cause a script at the server to run, for example http://example.org/cgi/test",
                "Child: read msg:test", "测试并设置（Test-and-Set）是一条指令", "在线程的生命周期中，何时会", "这门课安排在学期末总结", "关于中断的思考", "number of test cases per module",
                "The controls are moved to their final position in the form.", "Lazy caching is not the final answer.", "Server 2 must know to ask server 1 for the latest copy.",
                "You need to know about indexes if you want to be happy!", "Remember the table from yesterday:", "Remember I showed this last time:", "浏览器会记住密码，下次不用再输。", "进程必须记住返回地址。",
                "The midterm exam was cancelled because of the storm.", "期中考试取消了。", "Make sure you can connect to the server.",
            ];
            string[] some =
            [
                "This was in the test last year.", "Your test covers chapters 1 to 3.", "Know these for the final.", "Practise it before the test.", "Expect one proof on every final.", "One of the test questions is about joins.",
                "去年期中就问过这一题。", "期末也会问。", "这一页老师说考到了。", "Make sure you can derive this formula.", "Remember this formula.", "同学们要把这张表背下来。",
                "这几个端口号必须记住。", "下面三条都要记住：",
            ];
            var said = none.Where(s => ExamHints.Of(s) >= ExamHintKind.Mention).ToList();
            var lost = some.Where(s => ExamHints.Of(s) < ExamHintKind.Mention).ToList();
            foreach (var s in said) Console.WriteLine($"      said ({ExamHints.Of(s)}): {s}");
            foreach (var s in lost) Console.WriteLine($"      lost ({ExamHints.Of(s)}): {s}");
            return Task.FromResult(said.Count == 0 && lost.Count == 0);
        });

        await Check("exam hints 47 3-2: a label takes the line under it, the same sentence on several pages counts once, the page's own words are kept", () =>
        {
            var found = ExamHints.Candidates([(1, "考试重点\n二叉树的三种遍历\nA stack is LIFO."), (2, "Important: see the\nweekly notes.\nPlain words."), (3, "Important: see the weekly notes.")]);
            var ok = found.Count == 2 && found[0] is { Page: 1, Quote: "考试重点\n二叉树的三种遍历" } && found[1].Page == 2 && found[1].Quote == "Important: see the\nweekly notes."
                     && found.All(f => ReaderEvidence.Verify(f.Quote, "考试重点\n二叉树的三种遍历\nA stack is LIFO.\nImportant: see the\nweekly notes.", string.Empty));
            if (!ok) Console.WriteLine("      " + string.Join(" | ", found.Select(f => $"p{f.Page} {f.Kind} {f.Quote.Replace("\n", "\\n")}")));
            return Task.FromResult(ok);
        });

        await Check("exam hints 47 3-2: no such sentence: no model is asked; a model that has not passed is not asked, the sentences are for the student to look at", async () =>
        {
            var lecture = new DocLecture(new ModelRouter());
            var model = new NumberModel("ollama:qwen2.5:7b", "{\"s\": [1]}");
            var nothing = await lecture.ExamHintsAsync([(1, "A stack gives back the newest item first."), (2, "The exam is on 12 January at 9:00 am.")], model);
            var list = await lecture.ExamHintsAsync([(1, "This is likely to be tested. Many lost marks here in the final, so practise it. Three important people shaped it.")], model);
            var judged = ExamHints.PassedFrom <= 7;
            return nothing.Count == 0 && ExamHints.Judge(null) is null && ExamHints.Judge(new NumberModel("cloud:gpt", "")) is null
                   && (judged ? model.Asked.Count == 1 && list.All(h => h.Sure) : model.Asked.Count == 0 && list.Count == 2 && list.All(h => !h.Sure));
        });

        await Check("exam hints 47 3-2: a judge's numbers, with what the material says plainly kept; an empty list, and an answer out of shape", async () =>
        {
            var lecture = new DocLecture(new ModelRouter());
            var list = ExamHints.Candidates([(3, "This is likely to be tested. Many lost marks here in the final, so practise it. Three important people shaped it.")]);
            async Task<IReadOnlySet<int>?> Pick(string answer) => await lecture.PickHintsAsync(list, new NumberModel("ollama:qwen2.5:7b", answer));
            var two = await Pick("{\"s\": [2]}");
            var none = await Pick("{\"s\": []}");
            var broken = await Pick("I think the first");
            var model = new NumberModel("ollama:qwen2.5:7b", "{\"s\": [2, 9]}");
            await lecture.PickHintsAsync(list, model);
            var asked = model.Asked.Single();
            var kept = ExamHints.Judged(list, two!).Select(h => h.Quote).ToList();
            return list.Count == 3 && two is { Count: 1 } && none is { Count: 0 } && broken is null
                   && kept.Count == 2 && kept[0].StartsWith("This is likely", StringComparison.Ordinal) && ExamHints.Judged(list, two!).All(h => h is { Sure: true, Page: 3 })
                   && ExamHints.Judged(list, none!).Count() == 1 && ExamHints.Unjudged(list).Count() == 2
                   && asked.User.Contains("[3] Three important people", StringComparison.Ordinal) && asked.User.Contains("empty list", StringComparison.Ordinal)
                   && asked.Shape.Gbnf.Contains("{0,2})?", StringComparison.Ordinal) && ExamHints.Prompt([new(1, "这一节每年都考。", ExamHintKind.Plain)]).User.Contains("资料里的句子", StringComparison.Ordinal);
        });
    }
}
