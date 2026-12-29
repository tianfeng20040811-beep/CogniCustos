using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 48, 4-4 R1–R3, shared with design 50 B (B8): which entry a change is about. The program scores, no model takes part; what it
/// cannot tell apart it asks about, as changing the wrong entry is far worse than adding one (4-4, decision 1).
/// R2: the same course code 3; the same kind of event (the words of <see cref="ImageEvents"/>, with the Chinese and English title words
/// of R25 on both sides) 2; the old day the change gives 3, and its old clock time as well 1 more; another word of the title 1. An entry
/// whose title has a course code while the change gives a different one is out, and so is "Quiz 2" for a change of "Quiz 1". R3: one entry with 5 or more, 2 ahead of the next.
/// </summary>
public static class ChangeMatch
{
    /// <summary>R3: the points the one entry needs.</summary>
    public const int Enough = 5;

    /// <summary>R3: how far ahead of the next entry the one entry must be.</summary>
    public const int Lead = 2;

    /// <summary>
    /// What a change says about the entry it changes: its words (a course code, a kind of event, other words; the caller leaves the days
    /// and clock times out) and, when it gives them, the old day and the old clock time ("HH:mm").
    /// </summary>
    public sealed record Clue(string Words, DateTime? OldDate = null, string? OldStart = null);

    /// <summary>R1: a calendar entry, an unfinished task or a card under To confirm. The key is the caller's; the start is "HH:mm" or empty.</summary>
    public sealed record Candidate(string Key, string Title, DateTime Date, string? Start = null);

    /// <summary>
    /// A candidate's R2 points. Named: its title shares a course code, a kind of event or a word with the change; a day alone names nothing.
    /// Firm: it shares the code or the kind; a word alone may be another thing (ruling 14, 待定 1128), so the student is asked first.
    /// </summary>
    public sealed record Scored(Candidate Candidate, int Points, bool Named, bool Firm = false);

    /// <summary>The entry settled on, or null; and the candidates the change says something about, most points first (as given among equals).</summary>
    public sealed record Result(Scored? Match, IReadOnlyList<Scored> Ranked);

    /// <summary>R2 for one candidate; null when it is out (its title has a course code or a number of its own and the change gives another).</summary>
    public static Scored? Score(Clue clue, Candidate candidate)
    {
        var words = clue.Words ?? string.Empty;
        var title = candidate.Title ?? string.Empty;
        var points = 0;
        var named = false;

        var saidCodes = Codes(words);
        var titleCodes = Codes(title);
        if (saidCodes.Count > 0 && titleCodes.Count > 0)
        {
            if (!saidCodes.Overlaps(titleCodes)) return null;
            points += 3;
            named = true;
        }

        // "Quiz 1" is not "Quiz 2", however much else they share
        var (saidNumbers, titleNumbers) = (Numbers(words), Numbers(title));
        if (saidNumbers.Any(s => titleNumbers.Any(t => t.Kind == s.Kind)) && !saidNumbers.Overlaps(titleNumbers)) return null;

        if (Kinds(words).Overlaps(Kinds(title)))
        {
            points += 2;
            named = true;
        }

        var firm = named;

        if (clue.OldDate is { } day && candidate.Date.Date == day.Date)
        {
            points += 3;
            if (Clock(clue.OldStart) is { } at && Clock(candidate.Start) == at) points += 1;
        }

        // the other words: what is left of both once the codes and the kinds of event are out, read as rule C1 reads a title
        if (CogniCustosRuntime.NamesTitle(Rest(words), Rest(title)))
        {
            points += 1;
            named = true;
        }

        return new Scored(candidate, points, named, firm);
    }

    /// <summary>
    /// R3, for a change the program reads (4-4: a notice, a pasted text, a picture): the one entry, or none. 4-4 R5 asks about those of
    /// <see cref="Result.Ranked"/> with 3 or more.
    /// </summary>
    public static Result Pick(Clue clue, IEnumerable<Candidate> candidates)
    {
        var ranked = Rank(clue, candidates);
        return new Result(Settled(ranked), ranked);
    }

    /// <summary>
    /// Design 50, B8: a change the student types. Only the entries its words name count, and when it gives the old day only that day's
    /// (as rule C1 looks). One: that one. Several: the one R3 settles on among them; otherwise none, and the student picks (T41).
    /// </summary>
    public static Result PickSaid(Clue clue, IEnumerable<Candidate> candidates)
    {
        var named = Rank(clue, candidates)
            .Where(s => s.Named && (clue.OldDate is not { } day || s.Candidate.Date.Date == day.Date))
            .ToList();
        return new Result(named.Count == 1 ? named[0] : Settled(named), named);
    }

    /// <summary>The candidates the change says something about, most points first; LINQ's order keeps equals as given.</summary>
    private static List<Scored> Rank(Clue clue, IEnumerable<Candidate> candidates) =>
        candidates.Select(c => Score(clue, c)).OfType<Scored>().Where(s => s.Points > 0)
            .GroupBy(s => s.Candidate.Key).Select(same => same.MaxBy(s => s.Points)!)   // an entry whose change waits is given twice, by its old and its new time
            .OrderByDescending(s => s.Points).ToList();

    private static Scored? Settled(IReadOnlyList<Scored> ranked) =>
        ranked.Count > 0 && ranked[0].Points >= Enough && (ranked.Count == 1 || ranked[0].Points - ranked[1].Points >= Lead) ? ranked[0] : null;

    /// <summary>Every course code, without its space and in capitals ("ABC 123" and "abc123" are "ABC123").</summary>
    private static HashSet<string> Codes(string text) =>
        CourseCodes.Pattern.Matches(text).Select(m => Regex.Replace(m.Value, @"\s+", "").ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// 12-24 (line A): an event's word inside another word is no event. 实验 and "lab" are a pair, so "实验室安全培训" counted as a lab, and a notice that
    /// 实验课 moves changed the safety training on that day; "Meet my lecturer" and "Read the lecture notes" are no lecture either.
    /// </summary>
    private static readonly Regex NoEvent = new(
        @"实验室|会议室|讨论室|活动室|课室|课本|课题|课件|课表|功课|\blecturers?\b|\bclass(?:rooms?|mates?|ics?|ical|if\w+)\b"
        + @"|\b(?:lecture|tutorial|lab|meeting|seminar|exam|test|training)\s+(?:halls?|theat(?:re|er)s?|rooms?|notes?|slides?|centres?|centers?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The kinds of event a text names, with the R25 equivalents ("讲座" is also "lecture", "lab" also "实验").</summary>
    private static HashSet<string> Kinds(string text) =>
        ImageEvents.EventWord.Matches(CogniCustosRuntime.WithTitleEquivalents(NoEvent.Replace(text, " ").ToLowerInvariant()))
            .Select(m => m.Value.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);

    /// <summary>The number that stands after a kind of event: "Quiz 1", "测验2"; one that is a clock time is none.</summary>
    private static HashSet<(string Kind, int Number)> Numbers(string text) =>
        ImageEvents.EventWord.Matches(text)
            .Select(m => (m, n: Regex.Match(text[(m.Index + m.Length)..], @"^\s*(\d{1,2})(?![\d:.：]|\s*(?:[ap]\.?m\b|[点时]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            .Where(x => x.n.Success)
            .Select(x => (x.m.Value.ToLowerInvariant(), int.Parse(x.n.Groups[1].Value, CultureInfo.InvariantCulture))).ToHashSet();

    private static string Rest(string text) => ImageEvents.EventWord.Replace(CourseCodes.Pattern.Replace(text, " "), " ");

    private static TimeSpan? Clock(string? text) =>
        TimeSpan.TryParseExact(text?.Trim() ?? string.Empty, [@"h\:mm", @"hh\:mm"], CultureInfo.InvariantCulture, out var at) ? at : null;
}
