using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Global search (三层规划 十.2): the runtime's local search, worded for the panel.</summary>
public sealed partial class RuntimeShellDataSource
{
    public IReadOnlyList<SearchResult> Search(string query)
    {
        var hits = _rt.Search.SearchAsync(query).GetAwaiter().GetResult();
        var cards = hits.Any(h => h.Kind == SearchKind.Pending) ? WaitingCards() : new Dictionary<string, InboxEntry>();
        // 12-24: a waiting task says when it is due, as a waiting entry says its time
        var dues = cards.Count == 0 ? [] : CalendarWaiting.Items(_rt.Gate.Pending(), DateOnly.MinValue, DateOnly.MaxValue).Where(i => i.Kind == "task").ToDictionary(i => i.ProposalId, i => i.Day);
        // Fable 12-19 (pending list line 1294): a task, calendar entry or waiting item shows the program's words around its title
        // in the interface language; a material, review item or note is the student's or the file's own text and stays as it is
        return hits.Where(h => h.Kind != SearchKind.MailFile || StillHere(h.Ref)) // design 55, R28: a file deleted outside is not found
            .Select(h => new SearchResult((SearchGroupKind)(int)h.Kind,
                h.Kind switch
                {
                    SearchKind.Pending => cards.TryGetValue(h.Ref, out var card) ? card.DisplayTitle : StoredTitles.ShowCard(h.Title),
                    SearchKind.Task or SearchKind.Calendar => StoredTitles.Show(h.Title),
                    SearchKind.Notes => ImagePageText.ShownWithin(h.Title), // an answer kept there can quote a passage
                    _ => h.Title,
                },
                h.Kind != SearchKind.Pending ? ImagePageText.Shown(h.Detail) : cards.TryGetValue(h.Ref, out var waiting) ? WaitingDetail(waiting) : string.Empty,
                h.Ref, (h.Kind == SearchKind.Pending && dues.TryGetValue(h.Ref, out var due) ? due : h.Date)?.ToDateTime(TimeOnly.MinValue), h.Start, h.End, h.Page, h.Done, h.Recording, h.PassageId))
            .ToList();
    }

    /// <summary>
    /// 12-23: a waiting item in the results reads as its card under To confirm does now. The stored title and summary are the
    /// program's words in the language of the day the card was made ("来自对话（12月23日 22:11） 原文：…" on an English screen).
    /// </summary>
    private Dictionary<string, InboxEntry> WaitingCards()
    {
        try
        {
            return InboxEntry.Group(PendingCard().Items).Where(e => e.Head.Ref is { Length: > 0 })
                .GroupBy(e => e.Head.Ref!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        }
        catch (Exception)
        {
            return []; // the results still come, with the stored titles
        }
    }

    /// <summary>The card's time and place; a study plan's days; empty when the card has neither.</summary>
    private static string WaitingDetail(InboxEntry card) =>
        card.IsPlan ? card.PlanFacts : string.Join(" · ", new[] { card.Time, card.Place }.Where(t => !string.IsNullOrWhiteSpace(t) && t != card.Title));

    private bool StillHere(string reference) =>
        long.TryParse(reference, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)
        && _rt.MailFiles.Get(id) is { State: MailFileState.Taken };

    public IReadOnlyList<string> RecentSearches() => _rt.Search.Recent();

    public void RememberSearch(string term) => _rt.Search.Remember(term);

    public void ForgetSearch(string? term) => _rt.Search.Forget(term);
}
