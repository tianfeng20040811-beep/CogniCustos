using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// 12-17 ruling (待定 item 4): <c>--ask --today</c> reads its date and optional time and takes them out of the turns' words, and the
/// day it fixes is the day a turn counts from ("明天" is the day after it), through the data source the window uses.
/// </summary>
internal static partial class SelfCheck
{
    private static bool AskTodayChecks(string root)
    {
        try
        {
            var (rest, today, problem) = AskToday.Take(["明天下午3点开会", "--today", "2026-12-14"]);
            var (restTimed, timed, _) = AskToday.Take(["明天下午3点开会", "--then", "好", "--today", "2026-12-14", "15:30"]);
            var (_, _, bad) = AskToday.Take(["明天下午3点开会", "--today", "14/12"]);
            var (plain, none, _) = AskToday.Take(["明天下午3点开会"]);
            var parsed = rest.SequenceEqual(["明天下午3点开会"]) && today == new DateTime(2026, 12, 14, 9, 0, 0) && problem is null
                         && restTimed.SequenceEqual(["明天下午3点开会", "--then", "好"]) && timed == new DateTime(2026, 12, 14, 15, 30, 0)
                         && bad is not null && plain.SequenceEqual(["明天下午3点开会"]) && none is null;

            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "today"));
            runtime.AddModel(new ScriptModel((system, _) => system.Contains("意图表")
                ? CogniCustos.Testing.CalendarCases.FrameJson("add date=明天 time=下午3点 title=开会")
                : """{"action":"answer","text":"好的。"}"""));
            var clockBefore = runtime.FrameClock;
            AskToday.Use(runtime, null);
            var untouched = ReferenceEquals(clockBefore, runtime.FrameClock);
            AskToday.Use(runtime, new DateTime(2026, 12, 14, 9, 0, 0));
            var source = new RuntimeShellDataSource(runtime);
            source.AskReplyAsync("明天下午3点开会", new AskProgress()).GetAwaiter().GetResult();
            var staged = runtime.Gate.Pending().Where(p => p.Target == PlannerTools.TargetScheduleAdd
                                                           && p.Payload.Contains("\"title\":\"开会\"", StringComparison.Ordinal)).ToList();
            var dayOk = staged.Count == 1 && staged[0].Payload.Contains("\"date\":\"2026-12-15\"", StringComparison.Ordinal)
                        && staged[0].Payload.Contains("\"start\":\"15:00\"", StringComparison.Ordinal);
            Console.WriteLine($"asktoday : parsed {parsed}, no --today leaves the clock {untouched}, 明天 from 2026-12-14 staged {staged.Count} card(s) on 2026-12-15 15:00 {dayOk}, ok {parsed && untouched && dayOk}");
            return parsed && untouched && dayOk;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"asktoday : failed ({ex.GetType().Name}: {ex.Message})");
            return false;
        }
    }
}
