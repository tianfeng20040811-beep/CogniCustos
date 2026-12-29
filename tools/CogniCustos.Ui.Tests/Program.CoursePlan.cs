using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 48, 4-1: 资料精读 › 更多 › 把这份计划写进日历: the list, the two questions, what is written and what is not.</summary>
internal static partial class Program
{
    private static CoursePlanLine PlanLine(int id, string group, string kind, DateTime? day, string title, int page = 1, bool ticked = true, bool already = false, DateTime? was = null, string time = "") =>
        new(id, group, kind, day, time, title, page, ticked, already, was);

    private static readonly CoursePlanLine[] PlanLines =
    [
        PlanLine(0, "due", "exam", new DateTime(2026, 11, 9), "ABC123 Midterm test (between 9 November and 13 November, no day given)"),
        PlanLine(1, "due", "deadline", new DateTime(2026, 11, 6), "ABC123 Assignment 1 due", page: 2, was: new DateTime(2026, 11, 5)),
        PlanLine(2, "due", "exam", new DateTime(2026, 11, 20), "ABC123 Quiz 1", ticked: false, already: true),
        PlanLine(3, "holiday", "holiday", new DateTime(2026, 11, 23), "ABC123 Mid-semester break (until 27 November)"),
        PlanLine(4, "weekly", "class", new DateTime(2026, 10, 5), "ABC123 Course outline", ticked: false),
        PlanLine(5, "weekly", "class", new DateTime(2026, 10, 12), "ABC123 Relational model", ticked: false),
    ];

    private static CoursePlanPanel OpenPlan(ShellViewModel vm, ShellWindow w)
    {
        if (!vm.Reader.IsOpen) { _ = vm.Reader.OpenAsync("plan.pdf"); PumpUntil(() => vm.Reader.IsOpen, "the reader"); }
        var menu = (MenuFlyout)Find<Button>(w, "ReaderMore").Flyout!;
        menu.ShowAt(Find<Button>(w, "ReaderMore"));
        Pump();
        var item = menu.Items.OfType<MenuItem>().Single();
        Check(item.Header as string == Localizer.Get("CoursePlan.Menu") && item.Command is not null, $"更多 holds '{item.Header}'");
        // a closed menu's item has no view model any more
        var open = item.Command!;
        menu.Hide();
        open.Execute(null);
        PumpUntil(() => vm.CoursePlan is { IsOpen: true, IsReading: false }, "the course plan");
        Pump();
        return Find<CoursePlanPanel>(w, "ReaderCoursePlan");
    }

    private static void WithPlanWindow(RecordingSource source, Action<ShellViewModel, ShellWindow> body)
    {
        var shell = new ShellViewModel(source, () => new DateTime(2026, 9, 28, 9, 0, 0));
        var window = new ShellWindow(shell) { Width = 1280, Height = 800 };
        window.Show();
        Pump();
        try { body(shell, window); }
        finally { window.Close(); Pump(); }
    }

    private static void CoursePlanTests()
    {
        Test("course_plan_lists_three_groups_and_writes_only_what_is_ticked_with_the_changes_made", (_, _) =>
        {
            var source = new RecordingSource { ReaderOverride = new PagesReader(5), CoursePlanReads = { new CoursePlanRead(PlanLines, Pages: 25, Read: 20, Unread: 1, ByProgram: true) } };
            WithPlanWindow(source, (vm, w) =>
            {
                var panel = OpenPlan(vm, w);
                var plan = vm.CoursePlan;
                Check(panel.IsEffectivelyVisible && plan.ShowsList && plan.Groups.Select(g => g.Key).SequenceEqual(["due", "holiday", "weekly"]), "the list is not there in its three groups");
                Check(panel.GetVisualDescendants().OfType<CheckBox>().Count(c => c.IsChecked == true) == 3, "not the three lines to hand in, examined or off are ticked");
                Check(plan.FoundText.Contains("6") && plan.FoundText.Contains("20") && plan.FoundText.Contains("25") && plan.FoundText.Split('\n').Length == 4, $"what was not read is not said: {plan.FoundText}");
                Check(plan.WriteText == string.Format(Localizer.Get("CoursePlan.Write"), 3) && plan.CanWrite, plan.WriteText);
                Check(panel.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("filled") && b.IsEffectivelyVisible) == 1, "more than one filled button");
                var rows = plan.Groups.SelectMany(g => g.Rows).ToList();
                Check(rows[1].NoteText == string.Format(Localizer.Get("CoursePlan.Moves"), WhenText.Date(new DateTime(2026, 11, 5))) && rows[2].NoteText == Localizer.Get("CoursePlan.Already") && !rows[0].HasNote, "a line that is there or moves does not say so");

                // the page a line stands on is shown beside the list, which stays
                rows[1].PageCommand.Execute(null);
                Pump();
                Check(vm.Reader.CurrentPage == 2 && plan.ShowsList, $"第 2 页 showed page {vm.Reader.CurrentPage}");

                // a title and a day are changed, one line is unticked, a weekly one is ticked
                rows[1].EditCommand.Execute(null);
                Pump();
                Check(panel.GetVisualDescendants().OfType<TextBox>().Count(t => t.IsEffectivelyVisible && t.FindAncestorOfType<CalendarDatePicker>() is null) == 1 && panel.GetVisualDescendants().OfType<CalendarDatePicker>().Count(t => t.IsEffectivelyVisible) == 1, "改 does not open one name and one date");
                rows[1].Title = "Assignment 1 (group)";
                rows[1].Day = new DateTime(2026, 11, 7);
                rows[1].EditCommand.Execute(null);
                rows[0].Ticked = false;
                rows[4].Ticked = true;
                rows[4].Title = "  ";
                Check(!plan.CanWrite && plan.WhyNot == Localizer.Get("CoursePlan.Lacks"), "a ticked line without a name can be written");
                rows[4].Title = "Outline";
                Check(plan.CanWrite && !plan.HasWhyNot, "the button stays off");
                Check(source.CoursePlanWrites.Count == 0, "something was written before the button");
                Find<Button>(w, "CoursePlanWrite").Command!.Execute(null);
                Pump();
                Check(source.CoursePlanWrites.Count == 1 && source.CoursePlanWrites[0].Select(l => (l.Id, l.Title, l.Day)).SequenceEqual([(1, "Assignment 1 (group)", new DateTime(2026, 11, 7)), (3, PlanLines[3].Title, PlanLines[3].Day!.Value), (4, "Outline", PlanLines[4].Day!.Value)]), "not the ticked lines as changed were written");
                Check(plan.IsDone && plan.Message == string.Format(Localizer.Get("CoursePlan.Done"), 2, 1) && !Find<Button>(w, "CoursePlanWrite").IsEffectivelyVisible, $"after writing it says '{plan.Message}'");

                Check(vm.ConfirmedGroups is [{ Reference: "course-plan" }], "the group just written is not under To confirm, so nothing there takes it back");
                Find<Button>(w, "CoursePlanCalendar").Command!.Execute(null);
                Pump();
                Check(!vm.Reader.IsOpen && !plan.IsOpen && vm.CurrentPage == NavPage.Calendar, "看日历 did not show the calendar");
            });
        });

        Test("course_plan_all_and_none_per_group_and_nothing_ticked_says_so", (_, _) =>
        {
            var source = new RecordingSource { ReaderOverride = new PagesReader(5), CoursePlanReads = { new CoursePlanRead(PlanLines) } };
            WithPlanWindow(source, (vm, w) =>
            {
                OpenPlan(vm, w);
                var plan = vm.CoursePlan;
                plan.Groups[2].AllCommand.Execute(null);
                Check(plan.Groups[2].Rows.All(r => r.Ticked) && plan.Groups[2].AllText == Localizer.Get("CoursePlan.None") && plan.WriteText.Contains('5'), $"全选 on the weeks: {plan.WriteText}");
                foreach (var g in plan.Groups) { if (g.AllText != Localizer.Get("CoursePlan.None")) g.AllCommand.Execute(null); g.AllCommand.Execute(null); }
                Check(!plan.CanWrite && plan.WhyNot == Localizer.Get("CoursePlan.NoneTicked"), $"nothing ticked says '{plan.WhyNot}'");
            });
        });

        Test("course_plan_asks_the_year_or_the_first_week_first_and_a_new_file_closes_it", (_, _) =>
        {
            var source = new RecordingSource
            {
                ReaderOverride = new PagesReader(5),
                CoursePlanReads = { new CoursePlanRead([], "year", 2026), new CoursePlanRead([], "week"), new CoursePlanRead(PlanLines, WeekOne: new DateTime(2026, 10, 5)) },
            };
            WithPlanWindow(source, (vm, w) =>
            {
                OpenPlan(vm, w);
                var plan = vm.CoursePlan;
                Check(plan.AsksYear && !plan.AsksWeek && plan.YearText == "2026" && plan.CanAnswer && Find<TextBox>(w, "CoursePlanYear").IsEffectivelyVisible, "the year is not asked with a year in the box");
                plan.YearText = "20";
                Check(!plan.CanAnswer, "20 is taken as a year");
                plan.YearText = "2025";
                plan.AnswerCommand.Execute(null);
                PumpUntil(() => plan.AsksWeek, "the week question");
                Check(!plan.CanAnswer && source.CoursePlanCalls[1] == (2025, null), "the year was not passed on");
                plan.WeekPick = new DateTime(2026, 10, 5);
                plan.AnswerCommand.Execute(null);
                PumpUntil(() => plan.ShowsList, "the list");
                Check(source.CoursePlanCalls[2] == (2025, new DateTime(2026, 10, 5)) && plan.FoundText.Contains(WhenText.Date(new DateTime(2026, 10, 5))), "the first week is not said over the list");
                _ = vm.Reader.OpenAsync("other.pdf");
                PumpUntil(() => !plan.IsOpen, "the list to close");
                Check(source.CoursePlanWrites.Count == 0, "opening another file wrote something");
            });
        });

        Test("course_plan_failures_say_what_happened_and_esc_closes", (_, _) =>
        {
            var source = new RecordingSource { ReaderOverride = new PagesReader(5), CoursePlanReads = { new CoursePlanRead([], Failure: "CoursePlan.CannotOpen"), new CoursePlanRead([], Pages: 3, Read: 3, Unread: 3), new CoursePlanRead([]), new CoursePlanRead(PlanLines) }, CoursePlanWriteFailure = "CoursePlan.WriteFailed" };
            WithPlanWindow(source, (vm, w) =>
            {
                var panel = OpenPlan(vm, w);
                var plan = vm.CoursePlan;
                Check(plan.Message == Localizer.Get("CoursePlan.CannotOpen") && plan.MessageIsError && Find<Button>(w, "CoursePlanAgain").IsEffectivelyVisible, $"a failure says '{plan.Message}'");
                Localizer.SetLanguage("zh");
                Pump();
                Check(plan.Message == Localizer.Get("CoursePlan.CannotOpen") && plan.Message.Any(c => c > '\u4e00'), $"after a change of language the failure still says '{plan.Message}'");
                Localizer.SetLanguage("en");
                Pump();
                foreach (var key in new[] { "CoursePlan.AllPictures", "CoursePlan.Nothing" })
                {
                    plan.AgainCommand.Execute(null);
                    PumpUntil(() => plan.Message == Localizer.Get(key), key);
                }

                plan.AgainCommand.Execute(null);
                PumpUntil(() => plan.ShowsList, "the list");
                plan.WriteCommand.Execute(null);
                Pump();
                Check(plan.ShowsList && plan.Message == Localizer.Get("CoursePlan.WriteFailed") && plan.CanWrite, "a write that failed closed the list or said nothing");
                panel.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = panel });
                Pump();
                Check(!plan.IsOpen && !panel.IsEffectivelyVisible && vm.Reader.IsOpen, "Esc did not close the list alone");
            });
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 48, 4-1: what each reading of the plan answers, in order; the last one again after that.</summary>
    public List<CoursePlanRead> CoursePlanReads { get; } = [];

    public List<(int? Year, DateTime? WeekOne)> CoursePlanCalls { get; } = [];

    public List<IReadOnlyList<(int Id, string Title, DateTime Day)>> CoursePlanWrites { get; } = [];

    public string? CoursePlanWriteFailure { get; set; }

    public Task<CoursePlanRead?> ReadCoursePlanAsync(string path, int? year, DateTime? weekOne, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
    {
        CoursePlanCalls.Add((year, weekOne));
        return Task.FromResult<CoursePlanRead?>(CoursePlanReads.Count == 0 ? null : CoursePlanReads[Math.Min(CoursePlanCalls.Count, CoursePlanReads.Count) - 1]);
    }

    public (int Entries, int Tasks, string? Failure) WriteCoursePlan(string path, IReadOnlyList<(int Id, string Title, DateTime Day)> lines)
    {
        if (CoursePlanWriteFailure is { } why) return (0, 0, why);
        CoursePlanWrites.Add(lines);
        WrittenGroups.Insert(0, "course-plan");
        return (lines.Count - 1, 1, null);
    }
}
