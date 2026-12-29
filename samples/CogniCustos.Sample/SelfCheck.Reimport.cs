using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 46, 2-3, the acceptance: page 2 of a made-up lecture is changed and imported again. The new text answers and
/// the old does not; page 5's name and flag stay; the review point on page 2 is marked; cancelling halfway leaves the
/// old version searchable.
/// </summary>
internal static partial class SelfCheck
{
    private static bool ReimportChecks(string root)
    {
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "reimport"));
            runtime.ClassifyByModel = false;
            runtime.AddModel(new ScriptModel((_, _) => """{"action":"answer","text":"A timer can start a use case."}"""));
            var source = new RuntimeShellDataSource(runtime);
            var store = runtime.KnowledgeStore!;
            var file = Path.Combine(root, "Lecture 4.md");
            string[] pages =
            [
                "Week 4: use case modelling.",
                "Actors stand outside the system boundary; a customer is an actor.",
                "Include means one use case always runs another.",
                "Extend adds behaviour only under a condition.",
                "Generalisation lets a child use case reuse the parent's behaviour.",
                "Summary and reading for next week.",
            ];
            File.WriteAllText(file, string.Join("\f", pages));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-10));
            var first = source.KnowledgeImportAsync(source.KnowledgeReadAsync([file]).GetAwaiter().GetResult().Id).GetAwaiter().GetResult();
            var firstId = first.Imported.Single().DocumentId;

            var before = source.ReaderMarks(file, pages.Length)!;
            var named = source.SaveReaderMarks(before with { Names = new Dictionary<int, string> { [5] = "Generalisation" }, Flags = [5] }) is null;
            var (point, _) = source.ReviewAdd(new ReviewDraft(file, "Lecture 4", 2, "Who is an actor?", "Someone outside the system.",
                KeyPointKinds.Model, "a customer is an actor", "An actor is outside the system boundary."));

            // page 2 rewritten and saved later
            pages[1] = "Boundary objects sit between actors and the system; a timer can trigger a use case.";
            File.WriteAllText(file, string.Join("\f", pages));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
            var seen = source.KnowledgeChangedFilesAsync().GetAwaiter().GetResult().Contains(firstId)
                       && source.KnowledgeDocuments().Single(d => d.Id == firstId).FileChanged;

            bool Finds(string words) => store.SearchAsync(words, 5).GetAwaiter().GetResult()
                .Any(h => h.Page == 2 && (h.Text ?? h.Snippet).Contains(words, StringComparison.OrdinalIgnoreCase));

            // read again, then cancel on the preview: nothing changes
            var cancelled = source.KnowledgeReadAsync([file]).GetAwaiter().GetResult();
            source.KnowledgeDiscard(cancelled.Id);
            var keptOld = Finds("a customer is an actor") && !Finds("a timer can trigger");

            // read again and confirm
            var again = source.KnowledgeImportAsync(source.KnowledgeReadAsync([file]).GetAwaiter().GetResult().Id).GetAwaiter().GetResult();
            var swapped = again.Imported.SingleOrDefault();
            var newAnswers = Finds("a timer can trigger") && !Finds("a customer is an actor");
            var asked = source.AskReplyAsync("What can trigger a use case?", new AskProgress()).GetAwaiter().GetResult();
            // a Markdown material's sources carry no page (only originals do): the cited passage itself must be the new page 2
            var cited = asked?.Sources.Any(c => c.Name == "Lecture 4.md" && c.PassageId is { } at
                && source.KnowledgePassages(c.DocumentId, 2).Passages.Any(x => x.Id == at && x.Text.Contains("a timer can trigger", StringComparison.Ordinal))) == true;
            var marks = source.ReaderMarks(file, pages.Length);
            var nameKept = marks is { } m && m.FileKey != before.FileKey && m.Names.GetValueOrDefault(5) == "Generalisation" && m.Flags.Contains(5);
            var marked = source.ReviewItems().SingleOrDefault(r => r.Id == point?.Id) is { Page: 2, NotFound: true };
            var clean = swapped is { } s && !source.KnowledgeChangedFilesAsync().GetAwaiter().GetResult().Contains(s.DocumentId)
                        && source.KnowledgeDocuments().Count(d => d.Origin == KnowledgeOrigin.Local) == 1;

            var ok = named && point is not null && seen && keptOld && swapped is { MarksCarried: 1, ReviewMarked: 1 } && newAnswers && cited
                     && nameKept && marked && clean;
            Console.WriteLine($"reimport : seen {seen}, cancel kept old {keptOld}, new answers {newAnswers}, cited p2 {cited}, " +
                              $"page 5 name kept {nameKept} (carried {swapped?.MarksCarried}), review marked {marked} ({swapped?.ReviewMarked}), " +
                              $"one material and not changed {clean}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"reimport : failed: {ex.Message}");
            return false;
        }
    }
}
