using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 31, part B (C20): the study plan's material suggestions, matched by course code (R14–R21), worked out each time and
/// never stored (R22, R25), and the plan's answer saying how many there are (step 12). The checks that go through the window's
/// data source (R17 on real files, the plan's picture, the calendar day) are in the sample's --check.
/// </summary>
internal static partial class Program
{
    private static async Task StudyMaterialChecksAsync()
    {
        // made-up paths: nothing below reads them, except where a file is written on purpose
        var folder = Path.Combine(Path.GetTempPath(), "cc-materials", "notes");
        string In(params string[] parts) => Path.Combine([folder, .. parts]);
        var at = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        MaterialFile Material(long id, string name, string file, int pages = 10, int hoursLater = 0, string? stored = null, string kind = "material") =>
            new(new KnowledgeDocument(id, name, kind, stored ?? file, pages, [], 1, at.AddHours(hoursLater)), file);
        static string Ids(IEnumerable<MaterialSuggestion> found) => string.Join(",", found.Select(f => f.DocumentId));

        await Check("materials (design 31, R14): every course code in a text, without its space and in capitals; lower case with a space is not one", () =>
        {
            var spaced = CourseCodes.All("ABC 123");
            var lower = CourseCodes.All("abc123");
            var chinese = CourseCodes.All("ABC123的小测");
            var none = CourseCodes.All("abc 123");
            var two = CourseCodes.All("ABC123 and XYZ200, again abc123");
            Console.WriteLine($"      'ABC 123' {string.Join("|", spaced)}, 'abc123' {string.Join("|", lower)}, 'ABC123的' {string.Join("|", chinese)}, 'abc 123' {none.Count}, two {string.Join("|", two)}");
            return Task.FromResult(spaced is ["ABC123"] && lower is ["ABC123"] && chinese is ["ABC123"] && none.Count == 0 && two is ["ABC123", "XYZ200"]);
        });

        await Check("materials (design 31, R15–R18): a task's code meets a material's name or its folder's name; one letter more at the end matches, another letter does not", () =>
        {
            var lecture = Material(1, "ABC123 Lecture 5.pdf", In("ABC123 Lecture 5.pdf"));
            var inFolder = Material(2, "Lecture 4.pdf", In("ABC123 Made-up Course", "Lecture 4.pdf"));
            var other = Material(3, "XYZ200 Notes.pdf", In("XYZ200 Notes.pdf"));
            var cat = Material(4, "CAT304 Notes.pdf", In("CAT304 Notes.pdf"));
            var catE = Material(5, "CAT304E Notes.pdf", In("CAT304E Notes.pdf"));
            List<MaterialFile> all = [lecture, inFolder, other, cat, catE];
            var abc = StudyMaterials.For("ABC123 · Test 1", all, []);
            var quiz = StudyMaterials.For("CAT304W · Quiz", all, []);
            var letters = StudyMaterials.Match("CAT304W", "CAT304") && StudyMaterials.Match("CAT304", "CAT304W")
                          && !StudyMaterials.Match("CAT304W", "CAT304E") && !StudyMaterials.Match("ABC1234", "ABC123");
            Console.WriteLine($"      ABC123 task -> {Ids(abc)}, CAT304W task -> {Ids(quiz)}, letters {letters}");
            return Task.FromResult(abc.Select(a => a.DocumentId).Order().SequenceEqual([1L, 2L]) && quiz is [{ DocumentId: 4 }] && letters
                                   && abc.All(a => a is { Page: null, Asked: 0 }));
        });

        await Check("materials (design 31, R19): the page asked about most (the lower one on a tie), pages outside the material left out, questions under the stored path and under the file found added up", () =>
        {
            var file = In("ABC123 Lecture 5.pdf");
            var lecture = Material(1, "ABC123 Lecture 5.pdf", file);
            var most = StudyMaterials.For("ABC123 Test", [lecture], [new(file, 3, 3), new(file, 7, 1)]);
            var tie = StudyMaterials.For("ABC123 Test", [lecture], [new(file, 5, 2), new(file, 3, 2)]);
            var outside = StudyMaterials.For("ABC123 Test", [lecture], [new(file, 99, 5), new(file, 0, 4), new(file, 2, 1)]);
            var noLimit = StudyMaterials.For("ABC123 Test", [Material(1, "ABC123 Lecture 5.pdf", file, pages: 0)], [new(file, 99, 2)]);

            // asked when the file was elsewhere (the stored path), and again where it is found now; the case of the path does not matter
            var stored = Path.Combine(Path.GetTempPath(), "cc-materials", "old place", "ABC123 Lecture 5.pdf");
            var moved = Material(1, "ABC123 Lecture 5.pdf", file, stored: stored);
            var both = StudyMaterials.For("ABC123 Test", [moved], [new(stored, 4, 2), new(file.ToUpperInvariant(), 4, 1), new(file, 6, 2)]);
            Console.WriteLine($"      most p{most[0].Page}x{most[0].Asked}, tie p{tie[0].Page}, outside p{outside[0].Page}x{outside[0].Asked}, no limit p{noLimit[0].Page}, stored+found p{both[0].Page}x{both[0].Asked}");
            return Task.FromResult(most is [{ Page: 3, Asked: 3 }] && tie is [{ Page: 3, Asked: 2 }] && outside is [{ Page: 2, Asked: 1 }]
                                   && noLimit is [{ Page: 99, Asked: 2 }] && both is [{ Page: 4, Asked: 3 }]);
        });

        await Check("materials (design 31, R20): two at most per task, the ones asked about first (most first), then the newest, then name and id; one material once", () =>
        {
            var newest = Material(1, "ABC123 Week 9.pdf", In("ABC123 Week 9.pdf"), hoursLater: 9);
            var once = Material(2, "ABC123 Week 2.pdf", In("ABC123 Week 2.pdf"), hoursLater: 1);
            var thrice = Material(3, "ABC123 Week 1.pdf", In("ABC123 Week 1.pdf"), hoursLater: 0);
            List<AskedPage> asked = [new(In("ABC123 Week 2.pdf"), 1, 1), new(In("ABC123 Week 1.pdf"), 2, 3)];
            var asked2 = StudyMaterials.For("ABC123 · Test 1", [newest, once, thrice], asked);
            var none = StudyMaterials.For("ABC123 · Test 1", [once, thrice, newest], []);
            var sameTime = StudyMaterials.For("ABC123", [Material(8, "ABC123 b.pdf", In("b.pdf")), Material(7, "ABC123 a.pdf", In("a.pdf")), Material(6, "ABC123 a.pdf", In("a2.pdf"))], []);
            var twice = StudyMaterials.For("ABC123", [newest, newest], []);
            Console.WriteLine($"      asked {Ids(asked2)}, none asked {Ids(none)}, same time {Ids(sameTime)}, the same one twice {Ids(twice)}");
            return Task.FromResult(Ids(asked2) == "3,2" && Ids(none) == "1,2" && Ids(sameTime) == "6,7" && Ids(twice) == "1");
        });

        await Check("materials (design 31, R17–R18): no code in the task, an empty knowledge base, only summaries, review points and web pages, or the file gone: nothing", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mat-r17-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(own);
            try
            {
                var pdf = Path.Combine(own, "ABC123 Lecture 5.pdf");
                var gone = Path.Combine(own, "ABC123 Lecture 6.pdf");
                var notes = Path.Combine(own, "ABC123 notes.xyz");
                File.WriteAllBytes(pdf, [0x25, 0x50, 0x44, 0x46]);
                File.WriteAllBytes(notes, [1, 2, 3]);
                KnowledgeDocument Doc(long id, string name, string kind, string? path) => new(id, name, kind, path, 3, [], 1, at);
                List<KnowledgeDocument> documents =
                [
                    Doc(1, "ABC123 Lecture 5.pdf", "material", pdf),
                    Doc(2, "ABC123 summary", "summary", null),
                    Doc(3, "ABC123 Lecture 5 (review)", "review", pdf),
                    Doc(4, "ABC123 course page", "web", null),
                    Doc(5, "ABC123 Lecture 6.pdf", "material", gone),
                    Doc(6, "ABC123 notes.xyz", "material", notes),
                ];
                var candidates = StudyMaterials.Candidates(documents, own);
                var essay = StudyMaterials.For("Essay 1", candidates, []);
                var empty = StudyMaterials.For("ABC123 · Test 1", [], []);
                var others = StudyMaterials.For("ABC123 · Test 1", StudyMaterials.Candidates(documents.Where(d => d.Kind != "material"), own), []);
                File.Delete(pdf);
                var deleted = StudyMaterials.For("ABC123 · Test 1", StudyMaterials.Candidates(documents, own), []);
                Console.WriteLine($"      candidates {string.Join(",", candidates.Select(c => c.Document.Id))}, essay {essay.Count}, empty {empty.Count}, others {others.Count}, file deleted {deleted.Count}");
                return Task.FromResult(candidates is [{ Document.Id: 1 }] && essay.Count == 0 && empty.Count == 0 && others.Count == 0 && deleted.Count == 0);
            }
            finally
            {
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("materials (design 31, R22, R25, step 12): the plan places the same blocks and stages the same payload with or without materials; only its answer adds how many suggestions there are", async () =>
        {
            var withOwn = Path.Combine(AppContext.BaseDirectory, "mat-plan-a-" + Guid.NewGuid().ToString("N")[..6]);
            var withoutOwn = Path.Combine(AppContext.BaseDirectory, "mat-plan-b-" + Guid.NewGuid().ToString("N")[..6]);
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var mon = PlanMonday();
                var now = mon.AddHours(10);
                async Task<CogniCustosRuntime> Made(string own)
                {
                    var rt = CogniCustosRuntime.Create(own);
                    rt.ClassifyByModel = false;
                    await rt.Tasks.AddPlannedAsync("ABC123 · Test 1", Day(mon, 4), "short", null);
                    await rt.Tasks.AddPlannedAsync("Essay 1", Day(mon, 5), "short", null);
                    return rt;
                }

                var with = await Made(withOwn);
                var without = await Made(withoutOwn);
                var file = Path.Combine(withOwn, "files", "ABC123 Lecture 5.pdf");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, [0x25, 0x50, 0x44, 0x46]);
                var stored = with.KnowledgeStore!.Import(new MaterialImport("ABC123 Lecture 5.pdf", "material", file,
                    Enumerable.Range(1, 10).Select(p => $"ABC123 lecture five, page {p}: use cases and their actors.").ToList()));
                with.Study.Asked(stored.Path!, 3, "what is an actor?");
                with.Study.Asked(stored.Path!, 3, "and a use case?");

                var a = await with.PlanStudyAsync(now);
                var b = await without.PlanStudyAsync(now);
                var line = PlanSentences.Materials(1);
                var samePayload = a.ProposalId is { } ia && b.ProposalId is { } ib
                                  && with.Gate.Get(ia)!.Changes.Select(c => c.Payload).SequenceEqual(without.Gate.Get(ib)!.Changes.Select(c => c.Payload))
                                  && with.Gate.Get(ia)!.Summary == without.Gate.Get(ib)!.Summary;
                var sameBlocks = a.Draft is { } da && b.Draft is { } db && da.Blocks.SequenceEqual(db.Blocks) && da.Blocks.Count > 0;
                var said = line.Length > 0 && a.Sentence.Contains(line, StringComparison.Ordinal) && !b.Sentence.Contains("资料建议", StringComparison.Ordinal)
                           && a.Sentence.Replace(line, "", StringComparison.Ordinal) == b.Sentence;

                // asked again while the draft waits: the reopened answer says it too
                var again = await with.PlanStudyAsync(now);
                var reopened = again.Outcome == PlanOutcome.Reopened && again.Sentence.Contains(line, StringComparison.Ordinal);

                // the material removed: the next answer says nothing about materials (nothing was kept)
                with.KnowledgeStore!.Delete(stored.Id);
                var replanned = await with.ReplanStudyAsync(a.ProposalId!, now, moveRemoved: false);
                var gone = !replanned.Sentence.Contains("资料建议", StringComparison.Ordinal);

                // the sentence in both languages, one and several
                PromptLanguage.Set("en");
                var english = PlanSentences.Materials(1) == "1 material suggestion, matched by course code, is on the plan page."
                              && PlanSentences.Materials(2) == "2 material suggestions, matched by course code, are on the plan page."
                              && PlanSentences.Materials(0) == string.Empty;
                PromptLanguage.Set("zh");
                var chinese = PlanSentences.Materials(2) == "按课程代码找到 2 条资料建议，在计划页上。";
                Console.WriteLine($"      same payload {samePayload}, same blocks {sameBlocks}, said {said}, reopened {reopened}, after removal {gone}, english {english}, chinese {chinese}");
                return samePayload && sameBlocks && said && reopened && gone && english && chinese;
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(withOwn, true); } catch { /* left for the next clean */ }
                try { Directory.Delete(withoutOwn, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
