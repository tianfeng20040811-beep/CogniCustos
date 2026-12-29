using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 48, 4-3, through the data source the window uses (real runtime, real SQLite): what is confirmed from the chat and from the
/// study plan is in the list of confirmed groups, what was changed since is named and stays, the card in the conversation turns to
/// undone, and a second undo says that it did nothing.
/// </summary>
internal static partial class SelfCheck
{
    private static bool UndoGroupChecks(string root)
    {
        try
        {
            var problems = new List<string>();
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "undo"));
            var source = new RuntimeShellDataSource(runtime);
            string Day(int offset) => DateTime.Today.AddDays(offset).ToString("yyyy-MM-dd");
            if (source.ConfirmedGroups().Count != 0) problems.Add("a new data folder has confirmed groups");

            Change Block(int day, string title) => new(PlannerTools.TargetScheduleAdd, $$"""{"date":"{{Day(day)}}","start":"14:00","end":"15:00","title":"{{title}}"}""");
            var set = runtime.Gate.ProposeSet("Two", "made up", [Block(1, "ABC123 Lab"), Block(2, "ABC123 Tutorial")]);
            if (source.UndoFactsOf(set.Id).CanUndo || source.UndoFactsOf("p-not-there").CanUndo) problems.Add("an undo before it was confirmed");
            foreach (var row in source.PendingCard().Items.Where(i => i.Ref == set.Id).Take(1).ToList())
                if (source.IncomingConfirmed(row) is { } refused) problems.Add("not confirmed: " + refused);
            if (source.UndoFactsOf(set.Id) is not { CanUndo: true, Undoes: 2, Changed.Count: 0 }) problems.Add("the facts right after confirming");
            if (source.ConfirmedGroups() is not [{ Title: "ABC123 Lab", Count: 2, CanUndo: true, UndoneAt: null, OwnName: false, ConfirmedAt: not null }]) problems.Add("the list: " + string.Join("; ", source.ConfirmedGroups()));

            var lab = source.CalendarEntries(DateTime.Today.AddDays(1), DateTime.Today.AddDays(1)).Single(e => e.Title == "ABC123 Lab");
            source.UpdateCalendarEntry(lab.Id, lab.Date, "16:00", "17:00", lab.Title);
            if (source.UndoFactsOf(set.Id) is not { Undoes: 1, Changed: [{ Title: "ABC123 Lab", Start: "16:00", Done: false } changed] }) return Say(["one moved: " + source.UndoFactsOf(set.Id)]);
            var part = source.UndoGroup(set.Id, []);
            var left = source.CalendarEntries(DateTime.Today, DateTime.Today.AddDays(7)).Where(e => e.Title.StartsWith("ABC123", StringComparison.Ordinal)).ToList();
            if (part is not { Ok: true, Undone: 1, Left: 1 } || left is not [{ Title: "ABC123 Lab", Start: "16:00" }]) problems.Add($"undone: {part}, {left.Count} left");
            if (source.ConfirmedGroups() is not [{ CanUndo: false, UndoneAt: not null, SomeLeft: true }] || source.ChatCardStateOf(set.Id) != ChatCardState.Written) problems.Add("partly undone: " + source.ChatCardStateOf(set.Id));
            if (source.UndoGroup(set.Id, [changed.Key]).Ok) problems.Add("a second undo did something");

            var whole = runtime.Gate.ProposeSet("One", "made up", [Block(3, "ABC123 Quiz")]);
            runtime.Gate.Approve(whole.Id);
            if (!source.UndoGroup(whole.Id, []).Ok || source.ChatCardStateOf(whole.Id) != ChatCardState.Undone) problems.Add("undone whole: " + source.ChatCardStateOf(whole.Id));
            if (source.ConfirmedGroups().FirstOrDefault() is not { SomeLeft: false, UndoneAt: not null } first || first.Reference != whole.Id) problems.Add("the newest is not first");

            // a group that moved one entry and added another: one goes back as it was, one is taken away
            var kept = source.CalendarEntries(DateTime.Today.AddDays(1), DateTime.Today.AddDays(1)).Single(e => e.Title == "ABC123 Lab");
            var mixed = runtime.Gate.ProposeSet("Mixed", "made up", [new(PlannerTools.TargetScheduleUpdate, $$"""{"id":{{kept.Id}},"date":"{{Day(1)}}","start":"18:00","end":"19:00","title":"ABC123 Lab"}"""), Block(4, "ABC123 Talk")]);
            runtime.Gate.Approve(mixed.Id);
            if (source.UndoFactsOf(mixed.Id) is not { Undoes: 2, Restores: 1 } facts) problems.Add("moved one, added one: " + source.UndoFactsOf(mixed.Id));
            if (source.UndoGroup(mixed.Id, []) is not { Ok: true, Undone: 2 } || source.CalendarEntries(DateTime.Today, DateTime.Today.AddDays(7)).Where(e => e.Title.StartsWith("ABC123", StringComparison.Ordinal)).ToList() is not [{ Title: "ABC123 Lab", Start: "16:00" }])
                problems.Add("moved one, added one: not back as before");

            // a study plan goes by its own name
            runtime.Tasks.AddPlannedAsync("SDLC quiz", Day(5), "short", null).GetAwaiter().GetResult();
            var draft = source.PlanStudy().Plan;
            var wrote = draft is null ? 0 : source.ConfirmStudyPlanBlocks(draft.Blocks.Select(b => b.Key).ToList()).Written.Count;
            var plan = source.ConfirmedGroups().FirstOrDefault(g => g.Reference == draft?.Reference);
            if (plan is not { OwnName: true, CanUndo: true } || plan.Count != wrote || plan.Title != Localizer.Get("Plan.Inbox.Tag")) problems.Add($"the study plan: {plan}, wrote {wrote}");
            if (plan is not null && (source.UndoGroup(plan.Reference, []) is not { Ok: true, Left: 0 } gone || gone.Undone != wrote)) problems.Add("the study plan was not taken back");
            return Say(problems, $"groups {source.ConfirmedGroups().Count}, plan blocks {wrote}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"undo     : failed ({ex.GetType().Name}: {ex.Message})");
            return false;
        }

        static bool Say(IReadOnlyList<string> problems, string? facts = null)
        {
            Console.WriteLine($"undo     : {facts ?? "-"}, ok {problems.Count == 0}" + (problems.Count == 0 ? string.Empty : " | " + string.Join(" | ", problems)));
            return problems.Count == 0;
        }
    }
}
