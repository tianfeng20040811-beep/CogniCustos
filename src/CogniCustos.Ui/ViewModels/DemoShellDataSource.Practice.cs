using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>The sandbox's practice round: three made-up questions, judged by the letters; the rounds are kept while the window is open.</summary>
public sealed partial class DemoShellDataSource
{
    private readonly List<(string Path, int Page, PracticeNumbers Numbers)> _practised = [];

    public Task<(IPracticeRound? Round, string? Failure)> PracticeAsync(string path, string title, IReadOnlyList<int> pages, CancellationToken ct) =>
        Task.FromResult<(IPracticeRound?, string?)>((new DemoRound(pages, numbers => _practised.AddRange(numbers.Select(n => (path, n.Page, n.Numbers)))), null));

    public IReadOnlyList<PracticePageResult> PracticeResults(string path) =>
        _practised.Where(p => p.Path == path).GroupBy(p => p.Page).OrderBy(g => g.Key)
            .Select(g => new PracticePageResult(g.Key, false, g.Select(p => p.Numbers).ToList())).ToList();

    private sealed class DemoRound(IReadOnlyList<int> pages, Action<IReadOnlyList<(int Page, PracticeNumbers Numbers)>> ended) : IPracticeRound
    {
        private readonly Dictionary<int, (bool Right, bool Own, bool Bad, int Seconds)> _given = [];
        private bool _over;

        public int Count => 3;

        public IReadOnlyList<int> ThinPages => [];

        private int PageOf(int index) => pages[index % pages.Count];

        private static string Sentence(int index) => Localizer.Get(index switch { 0 => "Demo.Practice.S1", 1 => "Demo.Practice.S2", _ => "Demo.Practice.S3" });

        private static string Answer(int index) => Localizer.Get(index switch { 0 => "Demo.Practice.A1", 1 => "Demo.Practice.A2", _ => "Demo.Practice.A3" });

        public Task<PracticeCard> CardAsync(int index, CancellationToken ct) => Task.FromResult(index == 1
            ? new PracticeCard(PageOf(index), Localizer.Get("Demo.Practice.Q2"), [.. Localizer.Get("Demo.Practice.O2").Split('|'), Answer(index)], true)
            : new PracticeCard(PageOf(index), Sentence(index).Replace(Answer(index), "____"), [], false));

        public Task<(PracticeOutcome? Outcome, string? Failure)> AnswerAsync(int index, string given, int seconds)
        {
            var right = string.Equals(given.Trim(), Answer(index), StringComparison.OrdinalIgnoreCase);
            _given[index] = (right, false, false, seconds);
            return Task.FromResult<(PracticeOutcome?, string?)>((new PracticeOutcome(right, Answer(index), Sentence(index)), null));
        }

        public string? SetOwnCall(int index, bool own)
        {
            _given[index] = _given[index] with { Own = own };
            return null;
        }

        public string? SetBad(int index, bool bad)
        {
            _given[index] = _given[index] with { Bad = bad };
            return null;
        }

        public void End()
        {
            if (_over) return;
            _over = true;
            ended(_given.Where(g => !g.Value.Bad).GroupBy(g => PageOf(g.Key)).Select(g => (g.Key, new PracticeNumbers(
                g.Count(x => x.Value.Right || x.Value.Own), g.Count(), g.Count(x => x.Value.Own), g.Sum(x => x.Value.Seconds)))).ToList());
        }
    }
}
