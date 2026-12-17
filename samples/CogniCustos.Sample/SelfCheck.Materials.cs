using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 31, part B (C20) through the data source the window uses: which materials can be suggested (R17, real files), the
/// plan's picture with each task's suggestions (R22), the same payload with or without materials, and the calendar day
/// after the plan is written (R23).
/// </summary>
internal static partial class SelfCheck
{
    private static bool MaterialChecks(string root)
    {
        try
        {
            var folder = Path.Combine(root, "materials");
            var files = Path.Combine(folder, "files");
            Directory.CreateDirectory(files);
            var withRt = CogniCustosRuntime.Create(Path.Combine(folder, "with"));
            var withoutRt = CogniCustosRuntime.Create(Path.Combine(folder, "without"));
            withRt.ClassifyByModel = false;
            withoutRt.ClassifyByModel = false;
            var source = new RuntimeShellDataSource(withRt);
            var plain = new RuntimeShellDataSource(withoutRt);
            var due = DateTime.Today.AddDays(5).ToString("yyyy-MM-dd");
            foreach (var rt in new[] { withRt, withoutRt })
            {
                rt.Tasks.AddPlannedAsync("ABC123 · Test 1", due, "short", null).GetAwaiter().GetResult();
                rt.Tasks.AddPlannedAsync("Essay 1", due, "short", null).GetAwaiter().GetResult();
                // the runtime's own sample task is not this check's
                foreach (var other in rt.Tasks.ListAsync().GetAwaiter().GetResult().Where(t => t.Title is not ("ABC123 · Test 1" or "Essay 1") && !t.Done))
                    rt.Tasks.CompleteAsync(other.Id).GetAwaiter().GetResult();
            }

            // R17: a material whose file is there; one whose file is gone; a summary and a web page with the code in their names
            string File(string name)
            {
                var path = Path.Combine(files, name);
                System.IO.File.WriteAllBytes(path, [0x25, 0x50, 0x44, 0x46]);
                return path;
            }

            IReadOnlyList<string> Pages(string what) => Enumerable.Range(1, 10).Select(p => $"{what}, page {p}: use cases and their actors.").ToList();
            var store = withRt.KnowledgeStore!;
            var lecture = store.Import(new MaterialImport("ABC123 Lecture 5.pdf", "material", File("ABC123 Lecture 5.pdf"), Pages("ABC123 lecture five")));
            var gonePath = File("ABC123 Lecture 6.pdf");
            store.Import(new MaterialImport("ABC123 Lecture 6.pdf", "material", gonePath, Pages("ABC123 lecture six")));
            System.IO.File.Delete(gonePath);
            store.Import(new MaterialImport("ABC123 summary", "summary", null, Pages("ABC123 summary")));
            store.Import(new MaterialImport("ABC123 course page", "web", null, Pages("ABC123 course page")));

            var (draft, failure) = source.PlanStudy();
            var (plainDraft, _) = plain.PlanStudy();
            PlanTask? Abc(StudyPlanSnapshot? plan) => plan?.Tasks.FirstOrDefault(t => t.Title == "ABC123 · Test 1");
            var lectureId = lecture.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var filtered = failure is null && draft is { IsStaged: true } && Abc(draft)?.Materials is [{ Page: null, Asked: 0 } only] && only.DocumentId == lectureId
                           && draft.Tasks.Where(t => t.Title != "ABC123 · Test 1").All(t => t.Materials.Count == 0);

            // asked twice on page 3 in Close reading: the next picture names that page
            source.StudyAsked(lecture.Path!, 3, "what is an actor?");
            source.StudyAsked(lecture.Path!, 3, "and a use case?");
            var asked = Abc(source.StudyPlanDraft())?.Materials is [{ Page: 3, Asked: 2 } a] && a.DocumentId == lectureId;

            // the payload is the same, word for word, as on a computer with no materials (planned at once, the same clock slot)
            var samePayload = draft?.Reference is { } withId && plainDraft?.Reference is { } plainId
                              && withRt.Gate.Get(withId)?.Payload is { Length: > 0 } p1 && p1 == withoutRt.Gate.Get(plainId)?.Payload;

            // written into the calendar: that day's study block shows the same suggestion; an ordinary entry that day does not
            var keys = draft?.Blocks.Select(b => b.Key).ToList() ?? [];
            var (written, confirmFailure) = source.ConfirmStudyPlanBlocks(keys);
            var abcBlock = draft?.Blocks.FirstOrDefault(b => written.Contains(b.Key) && draft.TaskOf(b.TaskKey)?.Title == "ABC123 · Test 1");
            var day = abcBlock?.Date.Date ?? DateTime.Today;
            source.AddCalendarEntry(day, "07:00", "07:30", "ABC123 Lecture");
            var entries = source.CalendarEntries(day, day);
            var studyEntry = entries.FirstOrDefault(e => StudyPlanner.IsStudyTitle(e.Title) && e.Title.Contains("ABC123", StringComparison.Ordinal));
            var lectureEntry = entries.FirstOrDefault(e => e.Title == "ABC123 Lecture");
            var onDay = source.StudyMaterialsFor(day);
            var calendarOk = confirmFailure is null && studyEntry is not null && lectureEntry is not null
                             && onDay.TryGetValue($"{CalendarItemView.Entry}:{studyEntry.Id}", out var shown) && shown is [{ Page: 3, Asked: 2 }]
                             && !onDay.ContainsKey($"{CalendarItemView.Entry}:{lectureEntry.Id}");
            var otherDay = source.StudyMaterialsFor(DateTime.Today.AddDays(30)).Count == 0;

            // removed from the knowledge base: the next look has nothing (nothing was kept)
            var removed = source.KnowledgeDelete(lectureId) is null;
            var afterDay = source.StudyMaterialsFor(day).Count == 0;
            var (again, _) = source.PlanStudy();
            var afterPlan = again is null || again.Tasks.All(t => t.Materials.Count == 0);

            var ok = filtered && asked && samePayload && calendarOk && otherDay && removed && afterDay && afterPlan;
            Console.WriteLine($"materials: picture {filtered}, asked page {asked}, same payload {samePayload}, calendar day {calendarOk}, other day empty {otherDay}, removed {removed} (day {afterDay}, plan {afterPlan}), ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"materials: failed ({ex.GetType().Name}: {ex.Message})");
            return false;
        }
    }
}
