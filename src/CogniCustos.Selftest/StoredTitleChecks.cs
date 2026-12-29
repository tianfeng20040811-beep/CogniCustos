using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Fable 12-19 (pending list line 1294): the program's fixed words around a stored title are shown in the interface language;
/// the stored title and what the student, a mail or a model wrote are not changed.
/// </summary>
internal static partial class Program
{
    private static async Task StoredTitleChecks()
    {
        // each case: stored in Chinese, stored in English; both must show as the Chinese one in Chinese and the English one in English
        static bool Both(string zh, string en, List<string> wrong)
        {
            foreach (var stored in new[] { zh, en })
            {
                var inZh = StoredTitles.Show(stored, english: false);
                var inEn = StoredTitles.Show(stored, english: true);
                if (inZh != zh) wrong.Add($"{stored} in Chinese -> {inZh}");
                if (inEn != en) wrong.Add($"{stored} in English -> {inEn}");
            }
            return wrong.Count == 0;
        }

        await Check("stored titles (Fable 12-19, line 1294): a mail's category at the start shows in the interface language, both ways", () =>
        {
            var wrong = new List<string>();
            Both("考试：ABC123 Quiz 2", "Exam: ABC123 Quiz 2", wrong);
            Both("行政：Fee payment", "Admin: Fee payment", wrong);
            Both("活动：讲座 · AI 伦理", "Event: 讲座 · AI 伦理", wrong);
            Both("作业：Lab 5 report", "Assignment: Lab 5 report", wrong);
            Both("通知：图书馆闭馆", "Notice: 图书馆闭馆", wrong);
            // the subject's own "Notice: " after the category is the mail's text: only the category follows the language
            Both("通知：Notice: library closed", "Notice: Notice: library closed", wrong);
            // the label as InfoPoller builds it, in each language
            using (new LanguageScope("en-US")) Both("考试：x", new InfoKeywords().Headline("x", "exam"), wrong);
            Console.WriteLine("      " + (wrong.Count == 0 ? "all five categories, both ways" : string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("stored titles (line 1294): a study block's 复习：/做：/Revise: /Work on: at the start shows in the interface language, both ways", () =>
        {
            var wrong = new List<string>();
            Both("复习：ABC123 第 3 章", "Revise: ABC123 第 3 章", wrong);
            Both("做：Lab 5 report", "Work on: Lab 5 report", wrong);
            // a block for a task a mail made: two starts, both follow
            Both("做：作业：Lab 5 report", "Work on: Assignment: Lab 5 report", wrong);
            Console.WriteLine("      " + (wrong.Count == 0 ? "both prefixes and a block for a mail's task, both ways" : string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("stored titles (line 1294): the place at the end, （地点：X） and (place: X), shows in the interface language, both ways", () =>
        {
            var wrong = new List<string>();
            Both("ABC123 lab（地点：DK1）", "ABC123 lab (place: DK1)", wrong);
            Both("小组讨论（地点：图书馆讨论室 2）", "小组讨论 (place: 图书馆讨论室 2)", wrong);
            // the same text as TitleWithPlace writes in each language
            if (PlannerTools.TitleWithPlace("Seminar", "DK2", english: true) != "Seminar (place: DK2)"
                || PlannerTools.TitleWithPlace("Seminar", "DK2", english: false) != "Seminar（地点：DK2）")
                wrong.Add("TitleWithPlace");
            // a category and a place together
            Both("考试：Quiz 2（地点：DK B）", "Exam: Quiz 2 (place: DK B)", wrong);
            Console.WriteLine("      " + (wrong.Count == 0 ? "both forms, and with a category in front" : string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("stored titles (line 1294): a proposal's 来自图片的安排：/来自对话的安排：/来自粘贴的原文的安排：/新增任务： shows in the interface language, both ways", () =>
        {
            var wrong = new List<string>();
            Both("来自图片的安排：12-20 10:00-11:00 Quiz", "From a picture: 12-20 10:00-11:00 Quiz", wrong);
            Both("来自对话的安排：12-20 14:00-16:00 ABC123 lab", "From the chat: 12-20 14:00-16:00 ABC123 lab", wrong);
            Both("来自粘贴的原文的安排：12-21 09:00-10:00 Talk", "From pasted text: 12-21 09:00-10:00 Talk", wrong);
            Both("新增任务：Hand in the essay", "Add task: Hand in the essay", wrong);
            Console.WriteLine("      " + (wrong.Count == 0 ? "all four, both ways" : string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("stored titles (line 1294): a title in none of the four formats comes back as it was stored, in either language", () =>
        {
            string[] plain =
            [
                "复习线性代数", "Read chapter 4", "考试安排已公布", "Exam 2 prep", "Notice board: tidy up", "学习：第三章", "From the chat",
                "ABC123 lab（地点：）", "（地点：DK1）", "DK1（地点：A）后再说", "Revise:no space", "示例：小组项目讨论", "Sample: ABC123 Test 1", "",
            ];
            var changed = plain.SelectMany(t => new[] { (t, StoredTitles.Show(t, english: true)), (t, StoredTitles.Show(t, english: false)) })
                .Where(x => x.Item1 != x.Item2).Select(x => $"{x.Item1} -> {x.Item2}").ToList();
            Console.WriteLine("      " + (changed.Count == 0 ? $"{plain.Length} titles unchanged both ways" : string.Join(" | ", changed)));
            return Task.FromResult(changed.Count == 0 && StoredTitles.Show(null, english: true) == string.Empty);
        });

        await Check("stored titles (line 1294, the known edge): a student's own 「作业：第三章」 shows as Assignment: 第三章 in English; what is stored does not change", () =>
        {
            // a calendar entry keeps no record of where its title came from, so the student's own one follows the language too
            var stored = "作业：第三章";
            var inEn = StoredTitles.Show(stored, english: true);
            var back = StoredTitles.Show(inEn, english: false);
            string kept;
            using (new LanguageScope("en-US")) kept = StoredTitles.Saved(inEn, stored);   // the box was filled in English
            Console.WriteLine($"      English '{inEn}', back in Chinese '{back}', saved untouched '{kept}'");
            return Task.FromResult(inEn == "Assignment: 第三章" && back == stored && kept == stored);
        });

        await Check("stored titles (line 1294): saving a title left as the box showed it keeps the stored text; a changed one is saved as typed", () =>
        {
            var wrong = new List<string>();
            using (new LanguageScope("en-US"))
            {
                // the box shows Show(stored); left as it is, the stored text stays (compared with what was shown, not with what is stored)
                foreach (var stored in new[] { "考试：Quiz 2", "复习：ABC123（地点：DK1）", "Read chapter 4", "新增任务：Hand in the essay" })
                    if (StoredTitles.Saved(StoredTitles.Show(stored), stored) != stored) wrong.Add("untouched " + stored);
                // spaces the box trims do not count as a change
                if (StoredTitles.Saved(" Exam: Quiz 2 ", "考试：Quiz 2") != "考试：Quiz 2") wrong.Add("trimmed");
                if (StoredTitles.Saved("Exam: Quiz 3", "考试：Quiz 2") != "Exam: Quiz 3") wrong.Add("changed");
            }

            using (new LanguageScope("zh-CN"))
                if (StoredTitles.Saved(StoredTitles.Show("Exam: Quiz 2"), "Exam: Quiz 2") != "Exam: Quiz 2") wrong.Add("untouched in Chinese");
            Console.WriteLine("      " + (wrong.Count == 0 ? "untouched kept, trimmed kept, changed saved" : string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("stored titles (line 1294): a card's line shows the stored title in the card's language; the answer's line in the answer's", () =>
        {
            var change = new Change(PlannerTools.TargetScheduleAdd,
                """{"date":"2026-12-25","start":"10:00","end":"12:00","title":"考试：ABC123 Quiz 2","place":"DK B"}""");
            string card, answer, chineseCard;
            using (new LanguageScope("en-US"))
            {
                card = ChangeRenderer.Describe(change).Line;
                using (PromptLanguage.AnswerIn("zh")) answer = ChangeRenderer.DescribeInAnswer(change).Line;
            }

            using (new LanguageScope("zh-CN")) chineseCard = ChangeRenderer.Describe(change).Line;
            Console.WriteLine($"      card '{card}' | Chinese answer '{answer}' | Chinese card '{chineseCard}'");
            return Task.FromResult(card.Contains("\"Exam: ABC123 Quiz 2\"", StringComparison.Ordinal)
                                   && answer.Contains("「考试：ABC123 Quiz 2」", StringComparison.Ordinal)
                                   && chineseCard.Contains("「考试：ABC123 Quiz 2」", StringComparison.Ordinal));
        });

        await Check("stored titles (line 1294): an overlap line names the other entry as the line's language shows it", () =>
        {
            var hit = new ClashHit("entry:7", "考试：ABC123 Quiz 2（地点：DK B）", new TimeOnly(10, 0), new TimeOnly(12, 0), false);
            string english;
            using (new LanguageScope("en-US")) english = ScheduleClash.Line(hit);
            Console.WriteLine($"      '{english}'");
            return Task.FromResult(english == "Overlaps with \"Exam: ABC123 Quiz 2 (place: DK B)\" (10:00–12:00).");
        });

        await Check("stored titles (line 1294): a day's line and an entry's label in an answer show the stored title in the answer's language", () =>
        {
            string day, label, back;
            using (new LanguageScope("zh-CN"))
            {
                using (PromptLanguage.AnswerIn("en"))
                {
                    day = FrameMessages.DayLine(null, "10:00", "12:00", "考试：ABC123 Quiz 2（地点：DK B）");
                    label = FrameMessages.CardLabel("复习：ABC123 第 3 章", "Fri 25 Dec");
                }

                using (PromptLanguage.AnswerIn("zh")) back = FrameMessages.DayLine(null, null, null, "Exam: ABC123 Quiz 2 (place: DK B)");
            }

            Console.WriteLine($"      '{day}' | '{label}' | '{back}'");
            return Task.FromResult(day == "10:00–12:00 Exam: ABC123 Quiz 2 (place: DK B)"
                                   && label == "Revise: ABC123 第 3 章 Fri 25 Dec"
                                   && back == "全天 考试：ABC123 Quiz 2（地点：DK B）");
        });
    }

    /// <summary>12-23 (the user: no Chinese may be left on an English screen): the starts a card's own title and a reply task have, and the samples' names inside them.</summary>
    private static async Task StoredTitleSweepChecks()
    {
        await Check("stored titles (12-23): a task made from a mail that wants a reply, 回复：/Reply: , follows the interface language, alone and in its study block", () =>
        {
            var wrong = new List<string>();
            foreach (var (zh, en) in new[] { ("回复：Lab 5 report", "Reply: Lab 5 report"), ("做：回复：Lab 5 report", "Work on: Reply: Lab 5 report"),
                         // the mail's own "Exam: " after the start is the mail's text
                         ("回复：Exam: seat plan", "Reply: Exam: seat plan") })
                foreach (var stored in new[] { zh, en })
                {
                    if (StoredTitles.Show(stored, english: false) is var a && a != zh) wrong.Add($"{stored} in Chinese -> {a}");
                    if (StoredTitles.Show(stored, english: true) is var b && b != en) wrong.Add($"{stored} in English -> {b}");
                }

            Console.WriteLine("      " + (wrong.Count == 0 ? "three titles, both ways" : string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("stored titles (12-23): a card's own title follows the interface language; the same words at the start of a task do not", () =>
        {
            (string Zh, string En)[] cards =
            [
                ("完成任务 #5：Quiz 1", "Complete task #5: Quiz 1"), ("完成任务 #5：考试：Quiz 1", "Complete task #5: Exam: Quiz 1"),
                ("新增计划：Term project", "Plan: Term project"), ("收进知识库：Lecture notes", "Add to the knowledge base: Lecture notes"),
                ("下载课件：ABC101 · Slides", "Download material: ABC101 · Slides"), ("门户上找不到了：ABC101 · Essay 1", "Gone from the portal: ABC101 · Essay 1"),
                ("时间有变化：ABC101 · Essay 1", "Time changed: ABC101 · Essay 1"), ("时间对不上：ABC101 · Essay 1", "Dates differ: ABC101 · Essay 1"),
                ("新增：ABC101 · Quiz 2", "New: ABC101 · Quiz 2"), ("考试：Quiz 2（地点：DK B）", "Exam: Quiz 2 (place: DK B)"), ("Read chapter 4", "Read chapter 4"),
            ];
            var wrong = new List<string>();
            foreach (var (language, english) in new[] { ("zh-CN", false), ("en-US", true) })
                using (new LanguageScope(language))
                    foreach (var card in cards)
                        foreach (var stored in new[] { card.Zh, card.En })
                            if (StoredTitles.ShowCard(stored) is var shown && shown != (english ? card.En : card.Zh)) wrong.Add($"{language} {stored} -> {shown}");
            // a task or an entry of the student's own that begins like a card's title is left alone
            foreach (var own in new[] { "Plan: trip to Penang", "New: laptop", "新增：两页笔记", "下载课件：第 3 章", "Complete task #5: Quiz 1" })
                if (StoredTitles.Show(own, english: true) != own || StoredTitles.Show(own, english: false) != own) wrong.Add("own title changed: " + own);
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cards.Length} card titles, both ways; five titles of the student's own unchanged" : string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("stored titles (12-23): the tag a mail's or a web page's card is stored with follows the interface language", () =>
        {
            var wrong = new List<string>();
            foreach (var (zh, en) in new[] { ("重要通知", "Important notice"), ("重要发件人", "Important sender"), ("重要邮件", "Important mail"), ("study-plan", "study-plan") })
                foreach (var stored in new[] { zh, en })
                {
                    using (new LanguageScope("zh-CN")) if (StoredTitles.Tag(stored) != zh) wrong.Add(stored + " in Chinese");
                    using (new LanguageScope("en-US")) if (StoredTitles.Tag(stored) != en) wrong.Add(stored + " in English");
                }

            Console.WriteLine("      " + (wrong.Count == 0 ? "three tags, both ways; another tag as it is" : string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0 && StoredTitles.Tag(null) is null);
        });

        await Check("stored titles (12-23): a sample's name inside a study block or a card is renamed whole; a name with anything more in it is the student's", () =>
        {
            var names = new Dictionary<string, string> { ["示例：写提纲"] = "Sample: Draft the outline" };
            (string Stored, string Want)[] cases =
            [
                ("示例：写提纲", "Sample: Draft the outline"), ("做：示例：写提纲", "做：Sample: Draft the outline"),
                ("Work on: 示例：写提纲", "Work on: Sample: Draft the outline"), ("完成任务 #1：示例：写提纲", "完成任务 #1：Sample: Draft the outline"),
                ("做：示例：写提纲 第二稿", "做：示例：写提纲 第二稿"), ("看 示例：写提纲", "看 示例：写提纲"), ("做：写提纲", "做：写提纲"), ("", ""),
            ];
            var wrong = cases.Select(c => (c.Stored, c.Want, Got: StoredTitles.Renamed(c.Stored, names))).Where(c => c.Got != c.Want)
                .Select(c => $"{c.Stored} -> {c.Got}").ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? "four renamed, four left alone" : string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("stored titles (12-23): the note of a card typed in English has no full-width marks", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "note-marks-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                using (new LanguageScope("en-US"))
                {
                    var runtime = CogniCustosRuntime.Create(own);
                    runtime.AddModel(new FrameModel(J("add", date: "tomorrow", time: "14:00-16:00", title: "ABC123 lab", place: "DK1"),
                        J("add", kind: "task", date: "Friday", title: "Hand in the essay")));
                    await runtime.ChatReplyAsync("Add ABC123 lab tomorrow 14:00-16:00 in DK1");
                    await runtime.ChatReplyAsync("Remind me to hand in the essay by Friday");
                    var notes = runtime.Gate.Pending().Select(p => p.Summary).ToList();
                    var bad = notes.Where(n => n.IndexOfAny(['（', '）', '：', '，', '。']) >= 0).ToList();
                    Console.WriteLine($"      {notes.Count} notes; first '{notes.FirstOrDefault()?.Split('\n')[0]}'; with full-width marks {bad.Count}");
                    return notes.Count == 2 && bad.Count == 0;
                }
            }
            finally
            {
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }

    /// <summary>The interface language for one block of a check, put back after it.</summary>
    private sealed class LanguageScope : IDisposable
    {
        private readonly string _before = PromptLanguage.Code;

        public LanguageScope(string culture) => PromptLanguage.Set(culture);

        public void Dispose() => PromptLanguage.Set(_before == "en" ? "en-US" : "zh-CN");
    }
}
