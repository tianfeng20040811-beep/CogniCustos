using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-24 (real window): which waiting mails are named beside an answer.</summary>
internal static partial class Program
{
    private static async Task JudgeChecks()
    {
        static RawArtifact Mail(int id, string title, string summary) => new(id.ToString(), "h" + id, "mail", "mail", title, summary, "fallback", null, 0, DateTimeOffset.Now, "kept", "R1");
        List<RawArtifact> mails =
        [
            Mail(1, "Semester 2 course registration", "Dear student, Course registration for Semester 2 opens next month. The exact dates will be announced on the student portal. No action is needed today."),
            Mail(2, "ABC101 Midterm Exam: venue and time", "Dear all, the midterm exam is on 14 December at 9:00 am in Hall B. Bring your student card."),
            Mail(3, "ABC123 Quiz 2", "Quiz 2 covers chapters 3 and 4 and is held in the usual class."),
            Mail(4, "调课通知", "同学们，本周四的课改到周五下午两点，时间和地点见附件，会另外发通知。"),
            Mail(5, "Thanks for yesterday", "It was good to see you all. The photos are in the shared folder."),
        ];

        await Check("judge 12-24: a question about a lecture names no mail about something else", () =>
        {
            string[] asked =
            [
                "what is a stack used for", "what happens if the time slice is too small", "时间片太大会怎样", "进程调度里时间片太大或太小各会怎样", "what is a unit test",
                "java 里 class 和 interface 有什么区别", "How does a queue differ from a stack?", "哈希表什么时候要扩容", "用中文讲讲时间片轮转", "is this for real", "栈为什么是后进先出",
                "when should I use a hash table", "ABC123 的栈是怎么实现的", "where is the top of a stack",
            ];
            var wrong = asked.SelectMany(q => new KeywordJudge().Find(q, mails).Where(v => v.Relevant).Select(v => q + " -> " + v.Title)).ToList();
            if (wrong.Count > 0) Console.WriteLine("    " + string.Join(" | ", wrong));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("judge 12-24: a question about an arrangement still names the mail that has it, in either language", () =>
        {
            (string Asked, string Title)[] cases =
            [
                ("ABC101 期中考试在哪里考", "ABC101 Midterm Exam: venue and time"), ("when is the ABC123 quiz", "ABC123 Quiz 2"), ("选课什么时候开始", "Semester 2 course registration"),
                ("周四的课改到什么时候", "调课通知"), ("what time is the midterm", "ABC101 Midterm Exam: venue and time"), ("course registration", "Semester 2 course registration"),
            ];
            var missed = cases.Where(c => !new KeywordJudge().Find(c.Asked, mails).Any(v => v.Relevant && v.Title == c.Title)).Select(c => c.Asked).ToList();
            if (missed.Count > 0) Console.WriteLine("    " + string.Join(" | ", missed));
            var other = new KeywordJudge().Find("when is the ABC205 quiz", mails).Any(v => v.Relevant);
            return Task.FromResult(missed.Count == 0 && !other);
        });
    }
}
