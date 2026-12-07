using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 12, F13 and O7: what waits in To confirm on the calendar, and its reminder window.</summary>
internal static partial class Program
{
    private static async Task WaitingChecksAsync()
    {
        static Proposal P(string id, params Change[] changes) =>
            new(id, "t", "s", changes, ProposalStatus.Pending, DateTimeOffset.Now);

        await Check("waiting: single entries and tasks show with their day; plan drafts and other changes do not", () =>
        {
            var pending = new[]
            {
                P("p1", new Change(PlannerTools.TargetScheduleAdd, """{"date":"2026-12-10","start":"15:00","end":"17:00","title":"Group meeting"}""")),
                P("p2", new Change(BuiltinTools.TargetTasksAdd, """{"title":"Essay 1","due":"2026-12-11 23:59","level":"mid"}"""),
                    new Change(PlannerTools.TargetScheduleAdd, """{"date":"2026-12-11","start":"09:00","end":"11:00","title":"Essay 1"}""")),
                P("p3", Enumerable.Range(0, 5).Select(i => new Change(PlannerTools.TargetScheduleAdd, $$"""{"date":"2026-12-1{{i}}","start":"10:00","end":"11:00","title":"Revise"}""")).ToArray()),
                P("p4", new Change(BuiltinTools.TargetTasksAdd, """{"title":"No date","due":null}""")),
                P("p5", new Change("tasks.complete", """{"id":3}""")),
            };
            var items = CalendarWaiting.Items(pending, new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 15));
            Console.WriteLine("      " + string.Join(" | ", items.Select(i => $"{i.ProposalId} {i.Kind} {i.Day:MM-dd} {i.Start}")));
            return Task.FromResult(items.Count == 2 && items[0] is { ProposalId: "p1", Kind: "block" } && items[1] is { ProposalId: "p2", Kind: "block" });
        });

        await Check("waiting: 'not confirmed yet' from the day before until its time; dismissed stays dismissed", () =>
        {
            var pending = new[] { P("p1", new Change(PlannerTools.TargetScheduleAdd, """{"date":"2026-12-10","start":"15:00","end":"17:00","title":"Group meeting"}""")) };
            var early = CalendarWaiting.Attention(pending, new DateTime(2026, 12, 8, 23, 0, 0));
            var dayBefore = CalendarWaiting.Attention(pending, new DateTime(2026, 12, 9, 8, 0, 0));
            var started = CalendarWaiting.Attention(pending, new DateTime(2026, 12, 10, 15, 0, 0));
            var dismissed = CalendarWaiting.Attention(pending, new DateTime(2026, 12, 10, 9, 0, 0), new HashSet<string> { "waiting:p1:2026-12-10" });
            Console.WriteLine($"      before {early.Count}, day before {dayBefore.Count} ({dayBefore.FirstOrDefault()?.Key}), at its time {started.Count}, dismissed reminding {dismissed.Single().Reminding}");
            return Task.FromResult(early.Count == 0 && dayBefore.Single() is { Kind: "waiting", Reminding: true, Key: "waiting:p1:2026-12-10" }
                                   && started.Count == 0 && !dismissed.Single().Reminding);
        });
    }
}
