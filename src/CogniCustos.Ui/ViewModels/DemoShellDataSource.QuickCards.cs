using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>The sandbox's quick cards: made-up words of a made-up lecture, kept while the window is open.</summary>
public sealed partial class DemoShellDataSource
{
    private readonly List<(string Path, QuickCardInfo Card)> _quickCards = [];
    private long _nextQuickCard;

    /// <summary>The words, "front|page|line|quote|hint", with "other|page|quote" more for a comparison.</summary>
    private static List<string[]> DemoCards() => Localizer.Get("Demo.Cards").Split('\n').Select(l => l.Trim().Split('|')).Where(l => l.Length >= 5).ToList();

    public Task<(IQuickCardPlan? Plan, string? Failure)> QuickCardWordsAsync(string path, string title, CancellationToken ct) =>
        Task.FromResult<(IQuickCardPlan?, string?)>((new DemoCardPlan(this, path, title), null));

    public Task<IReadOnlyList<QuickCardInfo>> QuickCardsAsync(string path) =>
        Task.FromResult<IReadOnlyList<QuickCardInfo>>(_quickCards.Where(c => c.Path == path).Select(c => c.Card).OrderBy(c => c.Page).ToList());

    public IReadOnlyList<QuickCardInfo> AllQuickCards() => _quickCards.Select(c => c.Card).ToList();

    public string? QuickCardState(long id, string state) => ChangeCard(id, c => c with { State = state });

    public string? QuickCardEdit(long id, string line, string hint) => ChangeCard(id, c => c with { Line = line, Hint = hint, Edited = true });

    public string? QuickCardDelete(long id) => _quickCards.RemoveAll(c => c.Card.Id == id) > 0 ? null : Localizer.Get("Cards.Gone");

    private string? ChangeCard(long id, Func<QuickCardInfo, QuickCardInfo> change)
    {
        var at = _quickCards.FindIndex(c => c.Card.Id == id);
        if (at < 0) return Localizer.Get("Cards.Gone");
        _quickCards[at] = (_quickCards[at].Path, change(_quickCards[at].Card));
        return null;
    }

    private sealed class DemoCardPlan(DemoShellDataSource owner, string path, string title) : IQuickCardPlan
    {
        private readonly List<string[]> _words = DemoCards();

        public IReadOnlyList<QuickCardWord> Words => _words.Select((_, i) => Shown(i)).ToList();

        public int UnreadPages => 0;

        private static string Front(string[] w) => w.Length > 5 ? $"{w[0]} vs {w[5]}" : w[0];

        private QuickCardWord Shown(int i) => new(i, Front(_words[i]), int.Parse(_words[i][1]), _words[i].Length > 5 ? int.Parse(_words[i][6]) : 0, _words[i][3],
            owner._quickCards.Any(c => c.Path == path && QuickCardsViewModel.FrontOf(c.Card) == Front(_words[i])), i < 2);

        public QuickCardWord? Find(string term) => _words.FindIndex(w => w.Length == 5 && w[0].Equals(term.Trim(), StringComparison.OrdinalIgnoreCase)) is var i and >= 0 ? Shown(i) : null;

        public QuickCardWord? Compare(string term, string other)
        {
            var (a, b) = (Find(term), Find(other));
            if (a is null || b is null || a.Key == b.Key) return null;
            var (x, y) = (_words[a.Key], _words[b.Key]);
            _words.Add([x[0], x[1], string.Empty, x[3], string.Empty, y[0], y[1], y[3]]);
            return Shown(_words.Count - 1);
        }

        public Task<(QuickCardInfo? Card, string? Failure)> MakeAsync(int key, CancellationToken ct)
        {
            if (Shown(key).Have) return Task.FromResult<(QuickCardInfo?, string?)>((null, null));
            var w = _words[key];
            var card = new QuickCardInfo(++owner._nextQuickCard, title, w[0], int.Parse(w[1]), false, w[2], w[3], w[4],
                w.Length > 5 ? w[5] : null, w.Length > 5 ? int.Parse(w[6]) : 0, w.Length > 5 ? w[7] : string.Empty, "new", false, w[4].Length > 0);
            owner._quickCards.Add((path, card));
            return Task.FromResult<(QuickCardInfo?, string?)>((card, null));
        }
    }
}
