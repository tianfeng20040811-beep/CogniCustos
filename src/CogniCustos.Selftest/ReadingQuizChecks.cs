using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 47, 3-2 R5: questions right after an explanation, from the sentences that support it.</summary>
internal static partial class Program
{
    private static async Task ReadingQuizChecks()
    {
        await Check("reading quiz 47 3-2: not offered to students until the questions make sense on real lectures (ruled 12-24)", () =>
            Task.FromResult(!CogniCustosRuntime.ReadingQuizOffered));

        await Check("reading quiz 47 3-2 R5: only the sentences the look-up found, whole although it quoted a part or the page breaks the line; three at most", () =>
        {
            var part = CogniCustosRuntime.ReadingQuizSources(PracticePageEn, ["Coupling is defined as the degree to which one module depends on", "removing duplicate data is called normalisation"]);
            var none = CogniCustosRuntime.ReadingQuizSources(PracticePageEn, ["Read this at home."]);
            var all = CogniCustosRuntime.ReadingQuizSources(PracticePageEn, PracticeMaker.Usable(PracticePageEn).ToList());
            var zh = CogniCustosRuntime.ReadingQuizSources(PracticePageZh, ["把重复的数据去掉的过程称为规范化。"]);
            var ok = part.Count == 2 && part[0].Quote.EndsWith("keeps it low.", StringComparison.Ordinal) && part[1].Answer == "normalisation" && none.Count == 0
                     && all.Count == CogniCustosRuntime.ReadingQuizMax && zh is [{ Answer: "规范化" }];
            if (!ok) Console.WriteLine($"      {part.Count} [{string.Join(" | ", part.Select(p => p.Answer + ": " + p.Quote))}], {none.Count}, {all.Count}, {string.Join(",", zh.Select(z => z.Answer))}");
            return Task.FromResult(ok);
        });

        await Check("reading quiz 47 3-2 R5: kept with the page as after reading, not a round; a sentence marked wrong is not asked again, an asked one comes last", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "reading-quiz-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                var file = Path.Combine(folder, "lecture.pdf");
                string[] quotes = ["Cohesion refers to how closely the parts of one module belong together.", "The process of removing duplicate data is called normalisation."];
                PracticeSession Open() => runtime.OpenReadingQuiz(file, "sha-1", "Lecture 3", 4, PracticePageEn, quotes)!;
                using (var first = Open())
                {
                    if (first.Count != 2) return false;
                    var q = await first.QuestionAsync(0);
                    await first.AnswerAsync(0, q.Answer, 9);
                    await first.AnswerAsync(1, "something else", 5);
                }

                var line = PracticeRound.Lines(runtime.Practice.Rounds(file, "sha-1"), "sha-1").Single();
                var kept = line is { Page: 4, Rounds.Count: 0, AfterReading: { Right: 1, Asked: 2 } };
                using (var second = Open())
                {
                    await second.AnswerAsync(0, "x", 1);
                    second.SetBad(0, true);
                }

                using var third = Open();
                return kept && third.Count == 1 && runtime.OpenReadingQuiz(file, "sha-1", "Lecture 3", 4, PracticePageEn, ["Read this at home."]) is null;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
