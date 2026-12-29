namespace CogniCustos.Core;

/// <summary>Design 47, 3-2 R5: a few questions right after an explanation, made of the sentences that support it.</summary>
public sealed partial class CogniCustosRuntime
{
    public const int ReadingQuizMax = 3;

    /// <summary>
    /// Not offered to students (ruled 12-24): of 12 questions made from 120 pages of real lectures 7 made no sense, as in 3-1, whose
    /// rules make them. The code and its checks stay for a better way to make questions.
    /// </summary>
    public static bool ReadingQuizOffered => false;

    /// <summary>
    /// The page's sentences among <paramref name="quotes"/> a question can be made of. A quote may be part of a sentence, or a sentence the page
    /// breaks over lines. Sentences whose question was marked wrong are left out (3-1, R14); those never asked come first.
    /// </summary>
    public static IReadOnlyList<PracticeSource> ReadingQuizSources(string pageText, IReadOnlyList<string> quotes, IReadOnlyList<PracticeRoundRecord>? past = null)
    {
        var wanted = quotes.Select(ReaderEvidence.Normalize).Where(q => q.Length > 0).ToList();
        var asked = (past ?? []).SelectMany(r => r.Items).ToList();
        var bad = asked.Where(i => i.Bad).Select(i => ReaderEvidence.Normalize(i.Quote)).ToHashSet(StringComparer.Ordinal);
        var before = asked.Select(i => ReaderEvidence.Normalize(i.Quote)).ToHashSet(StringComparer.Ordinal);
        bool Skip(string sentence)
        {
            var s = ReaderEvidence.Normalize(sentence);
            return bad.Contains(s) || !wanted.Any(q => s.Contains(q, StringComparison.Ordinal) || q.Contains(s, StringComparison.Ordinal));
        }

        return PracticeMaker.Sources(pageText, skip: Skip).OrderBy(s => before.Contains(ReaderEvidence.Normalize(s.Quote))).Take(ReadingQuizMax).ToList();
    }

    /// <summary>The questions, or null when none can be made. Answers are kept with the page as 「讲完后」, not as a round.</summary>
    public PracticeSession? OpenReadingQuiz(string path, string sha256, string title, int page, string pageText, IReadOnlyList<string> quotes, Random? random = null)
    {
        var sources = ReadingQuizSources(pageText, quotes, Practice.Rounds(path, sha256));
        if (sources.Count == 0) return null;
        var plan = new PracticePlan(sources.Select(s => new PracticeSlot(page, s, PracticeKinds.FillIn, false)).ToList(), []);
        return new PracticeSession(Practice, path, sha256, title, plan, null, random ?? Random.Shared, PracticeChoiceLimit, Log, afterReading: true);
    }
}
