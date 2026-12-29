using CogniCustos.Contracts;
using CogniCustos.Documents;

namespace CogniCustos.Core;

/// <summary>Design 47, 3-3: a file read for its words, before the student picks the ones to make cards of.</summary>
/// <param name="Unread">Pages that are a picture and have not been read yet: no word comes from them.</param>
public sealed record CardPlan(string Path, string Sha256, string Title, IReadOnlyList<(int Page, string Text)> Pages, IReadOnlyList<CardWord> Words, int Unread);

/// <summary>Design 47, 3-3: quick cards from a file.</summary>
public sealed partial class CogniCustosRuntime
{
    private CardStore? _cards;

    public CardStore QuickCards => _cards ??= new CardStore(Study.DbPath);

    /// <summary>How long the model may take over one card before the sentence's own words stand in for it.</summary>
    public TimeSpan CardLimit { get; set; } = TimeSpan.FromSeconds(40);

    /// <summary>
    /// From this size on (billions of parameters; the built-in model counts as 1.5) a local model writes the line, and the line of a
    /// comparison. Null: none does; the line is cut from the sentence. Null until the trial of 3-3 finds the sizes that pass
    /// (1.5B 8 of 10 lines right, 3B and 7B 9 of 10).
    /// </summary>
    public double? CardLineFrom { get; set; }

    public double? CardPairFrom { get; set; }

    /// <summary>R4: a way to remember, from the same models but never from the 1.5B.</summary>
    public const double CardHintFrom = 3.0;

    /// <summary>
    /// Reads the text of the whole file (text layer, or what was read from its pictures before) and finds the words. Slow the first time for
    /// Word and PowerPoint: call it off the UI thread. <paramref name="why"/> in the answer says why there is none.
    /// </summary>
    public (CardPlan? Plan, string? Why) ReadCardWords(string path, string title, CancellationToken ct = default)
    {
        if (DocumentOpener.TryOpen(path, Root, out var message, Log) is not { } opened) return (null, message);
        var pages = new List<(int Page, string Text)>();
        var unread = 0;
        string sha;
        using (opened.Book)
        {
            sha = ReaderOcrStore.KeyOf(path);
            var kept = ReaderOcrStore.Load(Root, sha);
            for (var page = 1; page <= opened.Book.PageCount; page++)
            {
                ct.ThrowIfCancellationRequested();
                var text = opened.Book.Text(page);
                if (string.IsNullOrWhiteSpace(text)) text = kept.TryGetValue(page, out var before) ? before.Text : string.Empty;
                if (string.IsNullOrWhiteSpace(text)) unread++;
                pages.Add((page, text));
            }
        }

        pages = [.. CardMaker.Readable(pages)];
        // the words of the student's textbooks that these pages use (design 46, 2-4), those of the same course first
        var course = KnowledgeFiles.CourseOf(title, path);
        var terms = KnowledgeStore is { } store ? pages.SelectMany(p => store.TermsIn(p.Text, course)).Select(t => t.Word).Distinct().ToList() : [];
        ct.ThrowIfCancellationRequested();
        return (new CardPlan(path, sha, title, pages, CardMaker.Words(pages, terms), unread), null);
    }

    /// <summary>Writes one card and keeps it. Null: the document has a card of that word already.</summary>
    public async Task<StudyCard?> MakeCardAsync(CardPlan plan, CardWord word, CancellationToken ct = default)
    {
        var from = word.Other is null ? CardLineFrom : CardPairFrom;
        var model = from is { } size && OnDevice.Reasoning(Models) is IConstrainedModelProvider local && !OnDevice.IsUnder(local, size) ? local : null;
        var line = await CardMaker.CardAsync(word, model, model is not null && !OnDevice.IsUnder(model, CardHintFrom), CardLimit, ct, Log).ConfigureAwait(false);
        return QuickCards.Add(plan.Path, plan.Sha256, plan.Title, word, line);
    }

    /// <summary>The file's cards, and which of them were made from another version of it.</summary>
    public IReadOnlyList<(StudyCard Card, bool OldVersion)> CardsOf(string path)
    {
        var sha = string.Empty;
        try { if (File.Exists(path)) sha = ReaderOcrStore.KeyOf(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return QuickCards.List(path, sha).Select(c => (c, sha.Length > 0 && c.Sha256.Length > 0 && c.Sha256 != sha)).ToList();
    }
}
