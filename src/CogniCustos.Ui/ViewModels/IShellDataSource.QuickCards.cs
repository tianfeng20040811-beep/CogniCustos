using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-3: a stored quick card as the page shows it.</summary>
/// <param name="Other">The second word of a comparison, with its own page and sentence; null for a plain card.</param>
/// <param name="State">"new", "known" or "again": the student's last answer in the covered test.</param>
/// <param name="ByModel">A model wrote the line; false: it is cut from the sentence.</param>
public sealed record QuickCardInfo(long Id, string DocumentTitle, string Term, int Page, bool OldVersion, string Line, string Quote, string Hint,
    string? Other, int OtherPage, string OtherQuote, string State, bool Edited, bool ByModel);

/// <summary>A word a card can be made of. <paramref name="Have"/>: the document has a card of it already.
/// <paramref name="Sure"/>: a word of the student's textbook, ticked from the start; the program guessed the others.</summary>
public sealed record QuickCardWord(int Key, string Front, int Page, int OtherPage, string Quote, bool Have, bool Sure = false);

/// <summary>A document read for its words; the student picks, then the cards are made one by one.</summary>
public interface IQuickCardPlan
{
    IReadOnlyList<QuickCardWord> Words { get; }

    /// <summary>Pages that are pictures nobody has read yet: no word comes from them.</summary>
    int UnreadPages { get; }

    /// <summary>A word of the student's own; null when no sentence of the document has it (R2).</summary>
    QuickCardWord? Find(string term);

    /// <summary>Two words to compare; null when one of them is in no sentence.</summary>
    QuickCardWord? Compare(string term, string other);

    /// <summary>Writes and keeps one card. No card and no failure: there was one already.</summary>
    Task<(QuickCardInfo? Card, string? Failure)> MakeAsync(int key, CancellationToken ct);
}

public partial interface IShellDataSource
{
    /// <summary>Reads the whole document. Slow: awaited, off the UI thread. No plan: why not.</summary>
    Task<(IQuickCardPlan? Plan, string? Failure)> QuickCardWordsAsync(string path, string title, CancellationToken ct) =>
        Task.FromResult<(IQuickCardPlan?, string?)>((null, Localizer.Get("Study.Error.Unsupported")));

    /// <summary>The document's cards in page order. Reads the whole file once, to know whether they are of this version of it.</summary>
    Task<IReadOnlyList<QuickCardInfo>> QuickCardsAsync(string path) => Task.FromResult<IReadOnlyList<QuickCardInfo>>([]);

    /// <summary>Every document's cards, for the review sheet's export.</summary>
    IReadOnlyList<QuickCardInfo> AllQuickCards() => [];

    /// <summary>Each: null when stored, else why not.</summary>
    string? QuickCardState(long id, string state) => Localizer.Get("Study.Error.Unsupported");

    string? QuickCardEdit(long id, string line, string hint) => Localizer.Get("Study.Error.Unsupported");

    string? QuickCardDelete(long id) => Localizer.Get("Study.Error.Unsupported");
}
