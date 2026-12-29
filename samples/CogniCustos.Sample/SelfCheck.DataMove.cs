using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 49, 5-4 through the real data source, on two made-up "computers" (two settings folders): a PDF read and asked about on
/// one, the data moved out, the PDF and the first folder taken away, the copy chosen on the other. There the calendar, the tasks,
/// the AI notes and the material are the same, the material opens at the page last read, and its questions are under it.
/// </summary>
internal static partial class SelfCheck
{
    private static bool DataMoveChecks(string root)
    {
        var problems = new List<string>();
        try
        {
            var home = Path.Combine(root, "data-move");
            var (first, courses) = (Path.Combine(home, "first"), Path.Combine(home, "courses"));
            var lecture = DemoFiles.WriteAll(courses, DateTime.Today)[1]; // the lecture notes: several pages with text
            var old = new RuntimeShellDataSource(CogniCustosRuntime.Create(first));
            old.AddCalendarEntry(DateTime.Today.AddDays(3), "09:00", "10:00", "Made-up lab");
            old.AddTask("Made-up essay", DateTime.Today.AddDays(5));
            var preview = old.KnowledgeReadAsync([lecture]).GetAwaiter().GetResult();
            var added = old.KnowledgeImportAsync(preview.Id).GetAwaiter().GetResult();
            var document = old.KnowledgeDocuments().FirstOrDefault(d => d.Path == lecture);
            if (document is not { CanOpen: true }) problems.Add("the material was not added on the first computer: " + added);
            old.StudyOpened(lecture, Path.GetFileName(lecture), 2);
            old.StudyAsked(lecture, 2, "What does this page say?");
            old.StudyPageSeen(lecture, 2);
            var (events, tasks) = (old.CalendarEntries(DateTime.Today, DateTime.Today.AddYears(1)).Count, old.Tasks().Count);

            var stick = Path.Combine(home, "stick");
            Directory.CreateDirectory(stick);
            var plan = old.PlanDataMove(stick);
            if (plan is not { Problem: null, Materials: 1, Missing.Count: 0 }) problems.Add($"plan {plan.Problem}, {plan.Materials} files, {plan.Missing.Count} missing");
            var moved = old.MoveDataOut(withMaterials: true);
            if (moved is not { Problem: null, Folder: { } folder, Copied: { } copied }) throw new InvalidOperationException("not moved: " + moved.Problem);
            if (copied.Materials != old.KnowledgeDocuments().Count) problems.Add($"{copied.Materials} materials counted");
            if (old.PlanDataMove(Path.Combine(old.DataRootPath(), "inside")).Problem != "DataMove.Problem.Inside") problems.Add("a place inside the data folder was taken");

            // the other computer: neither the first data folder nor the PDF is there
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Move(courses, courses + "-gone");
            Directory.Move(first, first + "-gone");
            var second = Path.Combine(home, "second");
            var fresh = new RuntimeShellDataSource(CogniCustosRuntime.Create(second));
            var look = fresh.LookAtDataFolder(folder);
            if (look.Kind != DataFolderKind.HasData || look.Events != copied.Events || look.Tasks != copied.Tasks) problems.Add("looked at as " + look);
            if (fresh.UseDataFolder(folder) is { } refused) problems.Add("not used: " + refused);
            var (runtime, _) = AppRuntime.Build(second, borrowLocalModel: false);
            if (!string.Equals(runtime.Root, folder, StringComparison.OrdinalIgnoreCase)) problems.Add("opened on another data folder");
            var there = new RuntimeShellDataSource(runtime);
            if (there.CalendarEntries(DateTime.Today, DateTime.Today.AddYears(1)).Count != events || there.Tasks().Count != tasks)
                problems.Add("the calendar or the tasks are not the same");
            var found = there.KnowledgeDocuments().FirstOrDefault(d => d.Path == lecture);
            if (found is not { CanOpen: true, FileMissing: false }) problems.Add("the material cannot be opened there");
            var studied = there.StudyDocuments().FirstOrDefault(d => d.Path == lecture);
            if (studied is not { LastPage: 2 } || there.StudyQuestions(lecture).Count != 1) problems.Add($"last page {studied?.LastPage}, {there.StudyQuestions(lecture).Count} questions");
            var reader = new RuntimeReaderService(runtime);
            var refusedToOpen = reader.Open(lecture);
            if (refusedToOpen is not null || reader.PageCount < 2 || reader.PageText(2).Trim().Length == 0 || reader.Title != Path.GetFileName(lecture))
                problems.Add($"close reading: {refusedToOpen}, {reader.PageCount} pages, '{reader.Title}'");
            // design 27, R26 (P10): a sentence of the page has its place there, words that are not on it have none
            var sentence = reader.PageText(2).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length is >= 20 and <= 160) ?? string.Empty;
            var place = ((IReaderService)reader).PlaceOf(2, sentence);
            if (place.Count == 0 || place.Any(p => p.X1 <= p.X0 || p.Y1 <= p.Y0) || ((IReaderService)reader).PlaceOf(2, "none of these words are on that page").Count != 0)
                problems.Add($"the place of '{sentence}': {place.Count}");
            reader.Close();
            // added again from where the records know it: the same row, not a second one
            var before = there.KnowledgeDocuments().Count;
            var again = there.KnowledgeReadAsync([lecture]).GetAwaiter().GetResult();
            if (again.Items is not [{ Problem: KnowledgeImportProblem.None }]) problems.Add("the moved file cannot be read again: " + again.Items.FirstOrDefault()?.Problem);
            there.KnowledgeImportAsync(again.Id).GetAwaiter().GetResult();
            if (there.KnowledgeDocuments().Count != before || there.KnowledgeDocuments().All(d => d.Path != lecture)) problems.Add("read again, it became another material");
            Console.WriteLine($"  data move: {copied.Events} events, {copied.Tasks} tasks, {copied.Materials} materials; '{string.Format(Localizer.Get("DataMove.Done"), "", "", "", "")[..12]}…'");
        }
        catch (Exception ex)
        {
            problems.Add(ex.GetType().Name + ": " + ex.Message);
        }

        var ok = problems.Count == 0;
        Console.WriteLine($"data move (49 5-4): ok {ok}{(ok ? string.Empty : ": " + string.Join("; ", problems))}");
        return ok;
    }
}
