using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 02, F3-2 (R29–R31): guidance is read exactly or reported, never widened.</summary>
internal static partial class Program
{
    private static Task GuidanceExactChecksAsync() =>
        Check("plan: guidance is read exactly or reported, never widened", () =>
        {
            var ok = true;
            void Expect(string text, Func<PlanPreferences, bool> test, string what)
            {
                var p = StudyPlanner.ReadPreferences(text);
                var good = test(p);
                ok &= good;
                var ex = string.Join(" ", p.Excluded.GroupBy(x => (x.From, x.To)).Select(g => $"{string.Join("", g.Select(x => x.Day.ToString()[..2]))}{g.Key.From:hh\\:mm}-{g.Key.To:hh\\:mm}"));
                Console.WriteLine($"      {(good ? "ok " : "BAD")} {text} -> {p.Earliest:hh\\:mm}-{p.Latest:hh\\:mm} ex[{ex}] unread {p.Unread.Count} oneday {p.OneDay.Count} ({what})");
            }

            static bool Every(PlanPreferences p, TimeSpan from, TimeSpan to) =>
                Enum.GetValues<DayOfWeek>().All(d => p.Excluded.Any(x => x.Day == d && x.From == from && x.To == to)) && p.Excluded.Count == 7;
            var h = (int n) => TimeSpan.FromHours(n);

            Expect("下午 2 点到 4 点不排", p => Every(p, h(14), h(16)) && p.Unread.Count == 0, "only 14-16 each day");
            Expect("2 点到 4 点不排", p => p.Excluded.Count == 0 && p.Unread.Count == 1, "morning or afternoon: not read");
            Expect("只排在晚上 11 点以后", p => p.Earliest == h(23) && p.Latest == h(24), "23:00-24:00");
            Expect("晚上 8 点以后不排", p => p.Latest == h(20) && p.Excluded.Count == 0, "latest 20:00");
            Expect("周五晚上 8 点以后不排", p => p.Latest == h(22) && p.Excluded.Count == 1 && p.Excluded[0] is { Day: DayOfWeek.Friday } f && f.From == h(20), "Friday only");
            Expect("晚上不要超过 11 点", p => p.Latest == h(23), "the part of day decides 11 -> 23:00");
            Expect("复习排在晚上 8 点到 10 点", p => p.Earliest == h(20) && p.Latest == h(22), "only 20-22");
            Expect("明天下午不排", p => p.Excluded.Count == 0 && p.Unread.Count == 0 && p.OneDay.Count == 1, "one day, not weekly");
            Expect("周五下午不排", p => p.Excluded.Count == 1 && p.OneDay.Count == 0, "plain Friday is weekly");
            Expect("周五只排晚上", p => p.Excluded.All(x => x.Day == DayOfWeek.Friday) && p.Excluded.Any(x => x.From == TimeSpan.Zero && x.To == h(18)), "Friday changes, the rest keep their hours");
            Expect("只排周五晚上", p => p.Excluded.Any(x => x.Day == DayOfWeek.Monday && x.From == TimeSpan.Zero && x.To == h(24)) && p.Excluded.Any(x => x.Day == DayOfWeek.Friday && x.To == h(18)), "other days out");
            Expect("On Fridays, only evenings", p => p.Excluded.Count > 0 && p.Excluded.All(x => x.Day == DayOfWeek.Friday), "= 周五只排晚上");
            Expect("Fridays only", p => p.Excluded.Count(x => x.From == TimeSpan.Zero && x.To == h(24)) == 6, "only Friday");
            Expect("只排在晚上 8 点以后。晚上 7 点以后不排", p => p.Earliest == h(20) && p.Latest == h(22) && p.Unread.Count == 1, "contradiction: the later sentence is not used");
            return Task.FromResult(ok);
        });
}
