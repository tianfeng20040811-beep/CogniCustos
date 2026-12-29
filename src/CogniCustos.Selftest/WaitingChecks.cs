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

        await Check("waiting (user, 12-24): a move shows on the day it goes to, with what it moves; a new entry, a plan and a change without a day are none", () =>
        {
            var pending = new[]
            {
                P("m1", new Change(PlannerTools.TargetScheduleUpdate, """{"id":12,"title":"Group meeting","date":"2026-12-12","start":"15:00","end":"17:00"}""")),
                P("m2", new Change(BuiltinTools.TargetTasksUpdate, """{"id":7,"title":"Essay 1","due":"2026-12-13 23:59"}""")),
                P("m3", new Change(BuiltinTools.TargetTasksUpdate, """{"id":8,"title":"Essay 2"}""")),
                P("m4", new Change(PlannerTools.TargetScheduleAdd, """{"date":"2026-12-10","start":"15:00","end":"17:00","title":"New"}""")),
                P("m5", new Change(PlannerTools.TargetScheduleUpdate, """{"id":13,"title":"Far away","date":"2027-03-12","start":"15:00","end":"17:00"}""")),
            };
            var moves = CalendarWaiting.Moves(pending, new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 15));
            return Task.FromResult(moves.Count == 2 && moves[0] is { Ref: "entry:12", Item: { ProposalId: "m1", Kind: "block", Start: { Hour: 15 } } }
                && moves[1] is { Ref: "deadline:7", Item: { ProposalId: "m2", Kind: "task", Day: { Day: 13 } } }
                && CalendarWaiting.Items(pending, new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 15)).Count == 1);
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

        await Check("waiting (12-24, W22): what was put under To confirm a moment ago does not remind yet, unless it starts within half an hour", () =>
        {
            var now = new DateTime(2026, 12, 24, 9, 0, 0);
            Proposal At(string id, int minutesAgo, string payload) => new(id, "t", "s", [new Change(PlannerTools.TargetScheduleAdd, payload)], ProposalStatus.Pending, new DateTimeOffset(now.AddMinutes(-minutesAgo)));
            const string tomorrow = """{"date":"2026-12-25","start":"15:00","end":"16:00","title":"Interview"}""", soon = """{"date":"2026-12-24","start":"09:20","end":"10:00","title":"Call"}""",
                later = """{"date":"2026-12-24","start":"09:30","end":"10:00","title":"Lab"}""", allDay = """{"date":"2026-12-24","title":"Hand in the form"}""";
            var rows = CalendarWaiting.Attention([At("new", 1, tomorrow), At("nine", 9, tomorrow), At("ten", 10, tomorrow), At("soon", 1, soon), At("half", 1, later), At("day", 1, allDay), At("dayOld", 11, allDay)], now)
                .ToDictionary(r => r.Key.Split(':')[1], r => r.Reminding);
            Console.WriteLine("      " + string.Join(", ", rows.Select(r => $"{r.Key} {(r.Value ? "reminds" : "waits")}")));
            return Task.FromResult(rows.Count == 7 && !rows["new"] && !rows["nine"] && rows["ten"] && rows["soon"] && !rows["half"] && !rows["day"] && rows["dayOld"]);
        });
    }
}
