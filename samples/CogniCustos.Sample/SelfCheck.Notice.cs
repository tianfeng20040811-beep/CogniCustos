using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 48, 4-4, as it is accepted: a made-up notice moves a class, and once confirmed the calendar has the new time only; one that calls it off
/// takes it out of the calendar into the archive. Both go back to how it was with one undo (4-3), and a notice about something else finds nothing.
/// </summary>
internal static partial class SelfCheck
{
    private static bool NoticeChecks(string root)
    {
        try
        {
            var problems = new List<string>();
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "notice"));
            var source = new RuntimeShellDataSource(runtime);
            string Said(int offset) => DateTime.Today.AddDays(offset).ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            string Shown() => string.Join("; ", source.CalendarEntries(DateTime.Today, DateTime.Today.AddDays(9)).Where(e => e.Title.StartsWith("ABC123", StringComparison.Ordinal))
                .Select(e => $"{(e.Date.Date - DateTime.Today).Days} {e.Start}-{e.End} {e.Title}"));
            runtime.Schedule.AddAsync(DateTime.Today.AddDays(2).ToString("yyyy-MM-dd"), "10:00", "12:00", "ABC123 Lecture", null).GetAwaiter().GetResult();
            const string before = "2 10:00-12:00 ABC123 Lecture";
            if (Shown() != before) return Say(["set up: " + Shown()]);

            void Told(string what, string subject, string text, string after)
            {
                if (ChangeNotice.Read(subject, text, DateTime.Today) is not { } notice) { problems.Add(what + ": reads as no change"); return; }
                var found = runtime.Notices.FindAsync(notice, DateTime.Today).GetAwaiter().GetResult();
                if (found is not { Fit: NoticeChanges.Fit.One, Targets: [var entry] }) { problems.Add($"{what}: {found.Fit}, {found.Targets.Count}"); return; }
                var card = runtime.Gate.ProposeSet(what, "made up", runtime.Notices.PlanFor(notice, entry).Changes);
                if (Shown() != before) problems.Add($"{what}, not confirmed yet: {Shown()}");
                if (source.PendingCard().Items.FirstOrDefault(i => i.Ref == card.Id) is not { } row) { problems.Add(what + ": not under To confirm"); return; }
                if (source.IncomingConfirmed(row) is { } refused) problems.Add($"{what}: {refused}");
                if (Shown() != after) problems.Add($"{what}, confirmed: \"{Shown()}\", not \"{after}\"");
                if (!source.UndoGroup(card.Id, []).Ok || Shown() != before) problems.Add($"{what}, undone: {Shown()}");
            }

            Told("moved", "ABC123 lecture moved", $"Dear all,\n\nThe ABC123 lecture on {Said(2)}, 10 am has been moved to {Said(4)}, 3 pm.\n\nRegards,\nThe course team", "4 15:00-17:00 ABC123 Lecture");
            Told("called off", "ABC123 lecture cancelled", $"Dear all, the ABC123 lecture on {Said(2)} is cancelled.", string.Empty);

            if (ChangeNotice.Read("XYZ100 tutorial moved", $"The XYZ100 tutorial on {Said(3)}, 9 am has been moved to {Said(5)}, 9 am.", DateTime.Today) is { } other
                && runtime.Notices.FindAsync(other, DateTime.Today).GetAwaiter().GetResult().Fit != NoticeChanges.Fit.None) problems.Add("another course's notice found an entry");
            return Say(problems);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"notice   : failed ({ex.GetType().Name}: {ex.Message})");
            return false;
        }

        static bool Say(IReadOnlyList<string> problems)
        {
            Console.WriteLine($"notice   : moved and called off, confirmed and undone, ok {problems.Count == 0}" + (problems.Count == 0 ? string.Empty : " | " + string.Join(" | ", problems)));
            return problems.Count == 0;
        }
    }
}
