using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Sample;

/// <summary>Design 47, 3-3: quick cards from the real file, kept in the database.</summary>
public sealed partial class RuntimeShellDataSource
{
    public async Task<(IQuickCardPlan? Plan, string? Failure)> QuickCardWordsAsync(string path, string title, CancellationToken ct)
    {
        try
        {
            var (plan, why) = await Task.Run(() => _rt.ReadCardWords(path, title, ct), ct).ConfigureAwait(false);
            return plan is null ? (null, why) : (new QuickCardPlan(_rt, plan), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
        {
            return (null, ex.Message);
        }
    }

    public Task<IReadOnlyList<QuickCardInfo>> QuickCardsAsync(string path) =>
        Task.Run<IReadOnlyList<QuickCardInfo>>(() => _rt.CardsOf(path).Select(c => Shown(c.Card, c.OldVersion)).ToList());

    public IReadOnlyList<QuickCardInfo> AllQuickCards() => _rt.QuickCards.All().Select(c => Shown(c, false)).ToList();

    public string? QuickCardState(long id, string state) => KeptCard(() => _rt.QuickCards.SetState(id, state));

    public string? QuickCardEdit(long id, string line, string hint) => KeptCard(() => _rt.QuickCards.Edit(id, line, hint));

    public string? QuickCardDelete(long id) => KeptCard(() => _rt.QuickCards.Delete(id));

    private static string? KeptCard(Func<bool> change)
    {
        try { return change() ? null : Localizer.Get("Cards.Gone"); }
        catch (SqliteException ex) { return ex.Message; }
    }

    private static QuickCardInfo Shown(StudyCard c, bool old) => new(c.Id, c.Title, c.Term, c.Page, old, c.Line, c.Quote, c.Hint, c.PairOf, c.PairPage, c.PairQuote,
        c.State, c.Edited, c.MadeBy != CardMaker.Program);

    private sealed class QuickCardPlan : IQuickCardPlan
    {
        private readonly CogniCustosRuntime _rt;
        private readonly CardPlan _plan;
        private readonly IReadOnlyList<StudyCard> _have;
        private readonly List<CardWord> _words;

        public QuickCardPlan(CogniCustosRuntime rt, CardPlan plan)
        {
            (_rt, _plan) = (rt, plan);
            _have = rt.QuickCards.List(plan.Path, plan.Sha256);
            _words = [.. plan.Words];
            Words = _words.Select((w, i) => Shown(i, w)).ToList();
        }

        public IReadOnlyList<QuickCardWord> Words { get; }

        public int UnreadPages => _plan.Unread;

        public QuickCardWord? Find(string term) => Added(CardMaker.Find(term, _plan.Pages));

        public QuickCardWord? Compare(string term, string other) => Added(CardMaker.Pair(term, other, _plan.Pages));

        private QuickCardWord? Added(CardWord? word)
        {
            if (word is null) return null;
            var at = _words.FindIndex(w => CardStore.Same(w, word));
            if (at < 0)
            {
                _words.Add(word);
                at = _words.Count - 1;
            }

            return Shown(at, _words[at]);
        }

        private QuickCardWord Shown(int key, CardWord w) => new(key, w.Front, w.Page, w.OtherPage, w.Quote, _have.Any(c => CardStore.Same(c.Word, w)), w.Sure);

        public async Task<(QuickCardInfo? Card, string? Failure)> MakeAsync(int key, CancellationToken ct)
        {
            try
            {
                var card = await Task.Run(() => _rt.MakeCardAsync(_plan, _words[key], ct), ct).ConfigureAwait(false);
                return (card is null ? null : RuntimeShellDataSource.Shown(card, false), null);
            }
            catch (SqliteException ex)
            {
                return (null, ex.Message);
            }
        }
    }
}
