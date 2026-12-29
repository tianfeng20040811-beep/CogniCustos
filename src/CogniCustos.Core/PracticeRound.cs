namespace CogniCustos.Core;

/// <summary>One question a round will ask: from which page and sentence, and of which kind (<see cref="PracticeKinds"/>).</summary>
/// <param name="Again">Answered wrong in the last round (R10).</param>
public sealed record PracticeSlot(int Page, PracticeSource Source, string Kind, bool Again);

/// <param name="ThinPages">Chosen pages with too few usable sentences (R4): this round has nothing from them.</param>
public sealed record PracticePlan(IReadOnlyList<PracticeSlot> Slots, IReadOnlyList<int> ThinPages);

/// <summary>Design 47, 3-1 R9, R10 and R15: what a round asks, and what the rounds came to.</summary>
public static class PracticeRound
{
    public const int Questions = 5, MaxChoice = 3, MaxAgain = 3;

    /// <summary>
    /// R9, R10: up to five questions, spread evenly over the chosen pages. First what the last round on these pages got wrong (at most
    /// three), then sentences never asked, then, when those run out, asked ones in the other kind, the longest ago first. A sentence
    /// whose question was marked wrong is never asked again (R14).
    /// </summary>
    /// <param name="pages">The chosen pages with their text, the weakest first.</param>
    /// <param name="canChoose">A model that may write multiple choice is there; without one every question is fill-in.</param>
    public static PracticePlan Plan(IReadOnlyList<(int Page, string Text)> pages, IReadOnlyList<PracticeRoundRecord> past, bool canChoose, Random random,
        IReadOnlyCollection<string>? terms = null)
    {
        static string Key(string quote) => ReaderEvidence.Normalize(quote);
        var asked = past.SelectMany(r => r.Items).ToList();
        var bad = asked.Where(i => i.Bad).Select(i => Key(i.Quote)).ToHashSet(StringComparer.Ordinal);
        // by sentence, not by page: a new version of the file may have moved it
        var last = asked.GroupBy(i => Key(i.Quote)).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);

        var thin = new List<int>();
        var left = new List<(int Page, List<PracticeSource> Sources)>();
        foreach (var (page, text) in pages.DistinctBy(p => p.Page))
        {
            var sources = PracticeMaker.Sources(text, terms, s => bad.Contains(Key(s))).ToList();
            if (sources.Count < PracticeMaker.PageMin) thin.Add(page);
            else left.Add((page, sources));
        }

        var slots = new List<PracticeSlot>();
        string KindFor(PracticeSource source)
        {
            if (!canChoose || slots.Count(s => s.Kind == PracticeKinds.Choice) >= MaxChoice) return PracticeKinds.FillIn;
            if (last.TryGetValue(Key(source.Quote), out var before)) return before.Kind == PracticeKinds.Choice ? PracticeKinds.FillIn : PracticeKinds.Choice;
            // a new sentence: the kinds take turns
            return slots.Count == 0 || slots[^1].Kind == PracticeKinds.FillIn ? PracticeKinds.Choice : PracticeKinds.FillIn;
        }

        void Take(int page, PracticeSource source, bool again)
        {
            slots.Add(new PracticeSlot(page, source, KindFor(source), again));
            left.First(p => p.Page == page).Sources.Remove(source);
        }

        var on = left.Select(p => p.Page).ToHashSet();
        // the last round, and what was asked after an explanation since (3-2, R5: not a round); a sentence answered right since then is done
        var since = past.LastOrDefault(r => !r.AfterReading && r.Items.Any(i => on.Contains(i.Page)))?.Id ?? 0;
        foreach (var item in past.Where(r => r.Id >= since).SelectMany(r => r.Items).Where(i => i.StillWrong && last[Key(i.Quote)].Id == i.Id))
        {
            if (slots.Count >= MaxAgain) break;
            foreach (var (page, sources) in left)
                if (sources.FirstOrDefault(s => Key(s.Quote) == Key(item.Quote)) is { } source)
                {
                    Take(page, source, again: true);
                    break;
                }
        }

        // new sentences: always from the page with the fewest questions so far
        while (slots.Count < Questions && Next(s => !last.ContainsKey(Key(s.Quote))) is var (page, source)) Take(page, source, again: false);
        // then asked ones, the longest ago first
        while (slots.Count < Questions && left.SelectMany(p => p.Sources.Select(s => (p.Page, Source: s)))
                   .OrderBy(x => last.TryGetValue(Key(x.Source.Quote), out var item) ? item.Id : 0).Cast<(int Page, PracticeSource Source)?>().FirstOrDefault() is var (page, source))
            Take(page, source, again: false);
        // the first new question needs no model, so the round starts at once and the model writes the next one meanwhile
        if (slots.Count > 0 && slots[0] is { Again: false, Kind: PracticeKinds.Choice } && slots.FindIndex(s => s is { Again: false, Kind: PracticeKinds.FillIn }) is > 0 and var fill)
            (slots[0], slots[fill]) = (slots[fill], slots[0]);
        return new PracticePlan(slots, thin);

        (int Page, PracticeSource Source)? Next(Func<PracticeSource, bool> fits)
        {
            var page = left.Where(p => p.Sources.Any(fits)).OrderBy(p => slots.Count(s => s.Page == p.Page)).Select(p => (int?)p.Page).FirstOrDefault();
            if (page is not { } number) return null;
            var choices = left.First(p => p.Page == number).Sources.Where(fits).ToList();
            return (number, choices[random.Next(choices.Count)]);
        }
    }

    /// <summary>
    /// R15: each page's rounds in numbers. Rounds on another version of the file keep lines of their own (「旧版第 5 页」) and are not joined to
    /// the new version's. A page whose questions were all marked wrong has no line for that round. What was asked after an explanation is not
    /// a round (3-2, R5): its numbers are added up beside the rounds.
    /// </summary>
    /// <param name="sha256">The file as it is now; empty when it cannot be read: then nothing is called old.</param>
    public static IReadOnlyList<PracticePageLine> Lines(IReadOnlyList<PracticeRoundRecord> rounds, string sha256) =>
        rounds.SelectMany(r => r.Items.Where(i => i.Counts).GroupBy(i => i.Page).Select(g => (Round: r, Page: g.Key,
                Old: sha256.Length > 0 && r.Sha256.Length > 0 && r.Sha256 != sha256,
                Score: new PracticeScore(g.Count(i => i.CountsRight), g.Count(), g.Count(i => i.OwnCall), g.Sum(i => i.Seconds)))))
            .GroupBy(x => (x.Page, x.Old, Version: x.Old ? x.Round.Sha256 : string.Empty))
            .OrderBy(g => g.Key.Old).ThenBy(g => g.Key.Page)
            .Select(g => new PracticePageLine(g.Key.Page, g.Key.Old, g.Where(x => !x.Round.AfterReading).OrderBy(x => x.Round.Id).Select(x => x.Score).ToList(),
                Sum(g.Where(x => x.Round.AfterReading).Select(x => x.Score).ToList()))).ToList();

    private static PracticeScore? Sum(IReadOnlyList<PracticeScore> scores) =>
        scores.Count == 0 ? null : new PracticeScore(scores.Sum(s => s.Right), scores.Sum(s => s.Asked), scores.Sum(s => s.Own), scores.Sum(s => s.Seconds));
}
