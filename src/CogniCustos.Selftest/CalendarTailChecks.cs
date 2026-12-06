using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 12, F16–F18: one date format in the confirm lines, unreadable deadlines counted, done study time stops reminding.</summary>
internal static partial class Program
{
    private static Task CalendarTailChecksAsync() =>
        Check("calendar (F16-F18): confirm lines use the one date format; unreadable deadlines are counted; a done task's study block stops reminding", () =>
        {
            var before = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var zh = ChangeRenderer.Describe(new Change(PlannerTools.TargetScheduleAdd,
                    "{\"date\":\"2026-12-09\",\"start\":\"14:00\",\"end\":\"16:00\",\"title\":\"SAD 讲座\"}")).Line;
                PromptLanguage.Set("en");
                var en = ChangeRenderer.Describe(new Change(PlannerTools.TargetScheduleAdd,
                    "{\"date\":\"2026-12-09\",\"start\":\"14:00\",\"end\":\"16:00\",\"title\":\"SAD talk\"}")).Line;
                PromptLanguage.Set(before);

                var tasks = new[]
                {
                    new TaskItem(1, "Essay", "2026-12-09", false),
                    new TaskItem(2, "Broken", "next Friday-ish", false),
                    new TaskItem(3, "Old broken", "??", true),
                    new TaskItem(4, "Quiz", "2026-12-08", true),
                };
                var unreadable = CalendarItems.Unreadable(tasks);

                var now = new DateTime(2026, 12, 8, 9, 50, 0);
                var blocks = new[]
                {
                    new ScheduleBlock(10, "2026-12-08", "10:00", "11:00", "复习：Quiz", 4),
                    new ScheduleBlock(11, "2026-12-08", "10:00", "11:00", "复习：Essay", 1),
                };
                var reminding = ReminderRules.Attention(tasks, blocks, now).Where(a => a.Reminding).Select(a => a.ItemRef).ToList();
                Console.WriteLine($"      zh: {zh}");
                Console.WriteLine($"      en: {en}");
                Console.WriteLine($"      unreadable {unreadable}; reminding: {string.Join(",", reminding)}");
                return Task.FromResult(zh.Contains("12月9日 周三") && en.Contains("Wed 9 Dec") && unreadable == 1
                    && reminding.Contains("entry:11") && !reminding.Contains("entry:10"));
            }
            finally
            {
                PromptLanguage.Set(before);
            }
        });
}
