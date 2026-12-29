using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 50, C16: a date and the weekday written for it.</summary>
internal static partial class Program
{
    private static async Task AnswerDateChecks()
    {
        var today = new DateTime(2026, 12, 17); // a Thursday
        await Check("50 C16: a date written with another day's weekday is said once; two dates, a day it moved to, every week, or the right weekday are left alone", () =>
        {
            (string Answer, string? Line)[] cases =
            [
                ("期中考试是在本周五，也就是2026-12-22。", "上面的 12月22日 是周二，不是周五，请照原来的通知核对。"), // 3B, 12-17
                ("好的。考试将在2026-12-22（周六）上午09:00在实验室3举行，请携带学生证。", "上面的 12月22日 是周二，不是周六，请照原来的通知核对。"),
                ("这个通知说的是考试将在12月22日星期一上午9点在实验室3举行。", "上面的 12月22日 是周二，不是周一，请照原来的通知核对。"),
                ("周五的期末考试在 2026/12/22。", "上面的 12月22日 是周二，不是周五，请照原来的通知核对。"),
                ("The midterm is this Friday, 22 December.", "上面的 12月22日 是周二，不是周五，请照原来的通知核对。"),
                ("你1月8日（周四）有一门补考。", "上面的 1月8日 是周五，不是周四，请照原来的通知核对。"),
                ("期中考试是在2026-12-22（周二）。", null),
                ("考试在12月22日，也就是下周二上午9点。", null),
                ("今天是2026年12月17日，距离我们下周五的见面会还有8天。", null), // 7B, 12-17: two different days, both right
                ("12月22日有期末考试，周五还有小组会。", null),
                ("12月22日的课改到周五。", null),
                ("The lecture on 22 December moved to Friday.", null),
                ("从12月22日开始，每周五上课。", null),
                ("每周五（12月22日起）上课。", null),
                ("There is a lab every Friday (22 December is the last one).", null),
                ("Classes run every Friday from 22 December.", null),
                ("12月22日之前的周五交初稿。", null),
                ("12月22日（周五）和12月23日（周三）都有课。", null), // more than one date in the sentence: not looked at
                ("成绩占 3/4，周五公布。", null),
                ("周六日都可以，12月22日除外。", null),
                ("12月27日 周六，日历里没有安排。", "上面的 12月27日 是周日，不是周六，请照原来的通知核对。"), ("12月27日 周日，日历里没有安排。", null),
                ("12月27日 周六，一点有小组会。", "上面的 12月27日 是周日，不是周六，请照原来的通知核对。"), ("周一、三、五都有课，12月23日也有。", null),
            ];
            var wrong = new List<string>();
            foreach (var (answer, line) in cases)
            {
                var got = AnswerDateCheck.WrongWeekday(answer, today) is { } w ? AnswerDateCheck.T140(w.Date, w.Said, today) : null;
                if (PromptLanguage.Code == "en" && got is not null) got = line; // the words are checked below
                if (got != line) wrong.Add($"'{answer}' -> '{got}'");
            }

            string en;
            using (PromptLanguage.AnswerIn("en")) en = AnswerDateCheck.T140(new DateTime(2026, 12, 22), DayOfWeek.Friday, today) + " | " + AnswerDateCheck.T140(new DateTime(2027, 8, 2), DayOfWeek.Friday, today);
            foreach (var line in wrong) Console.WriteLine("      " + line);
            Console.WriteLine("      " + en);
            return Task.FromResult(wrong.Count == 0 && en == "22 December is a Tuesday, not a Friday. Please check it against the original notice. | "
                + "2 August 2027 is a Monday, not a Friday. Please check it against the original notice.");
        });

        await Check("50 C16: the line stands under a model's answer in a real turn; an answer whose weekday is right gets none", async () =>
        {
            var own = Stage2Folder("c16");
            var rt = CogniCustosRuntime.Create(own);
            try
            {
                var clock = new DateTime(2026, 12, 17, 9, 0, 0);
                rt.FrameClock = () => clock;
                rt.ClassifyByModel = false;
                async Task<string> Ask(string question, params string[] replies)
                {
                    var model = new ScriptedChatProvider(replies);
                    ((ModelRouter)rt.Models).AddFirst(model);
                    rt.ResetConversation();
                    var reply = await rt.ChatReplyAsync(question);
                    Console.WriteLine($"      {question} -> {reply.Answer.Replace("\n", " / ")}");
                    return reply.Answer;
                }

                // when the exam is, the program says itself (F20, 12-24): the model is asked how to revise, with the day in the question
                var wrong = await Ask("12月22日的期中考试怎么复习", "期中考试是在本周五，也就是2026-12-22。");
                var right = await Ask("12月22日的期中考试怎么复习", "期中考试是在下周二，也就是2026-12-22。");
                return wrong == "期中考试是在本周五，也就是2026-12-22。\n上面的 12月22日 是周二，不是周五，请照原来的通知核对。" && right == "期中考试是在下周二，也就是2026-12-22。";
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                Stage2Drop(own);
            }
        });
    }
}
