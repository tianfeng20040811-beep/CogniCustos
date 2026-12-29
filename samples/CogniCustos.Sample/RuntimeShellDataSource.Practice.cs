using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 47, 3-1: practice rounds from the real file, kept in the database.</summary>
public sealed partial class RuntimeShellDataSource
{
    public async Task<(IPracticeRound? Round, string? Failure)> PracticeAsync(string path, string title, IReadOnlyList<int> pages, CancellationToken ct)
    {
        try
        {
            var (round, why) = await Task.Run(() => _rt.OpenPracticeAsync(path, title, pages, ct: ct), ct).ConfigureAwait(false);
            return (round is null ? null : new Round(round), why);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            return (null, ex.Message);
        }
    }

    public IReadOnlyList<PracticePageResult> PracticeResults(string path) =>
        _rt.PracticeResults(path).Select(l => new PracticePageResult(l.Page, l.OldVersion,
            l.Rounds.Select(r => Numbers(r)).ToList(), l.AfterReading is { } after ? Numbers(after) : null)).ToList();

    private static PracticeNumbers Numbers(PracticeScore r) => new(r.Right, r.Asked, r.Own, r.Seconds);

    internal sealed class Round(PracticeSession session) : IPracticeRound
    {
        public int Count => session.Count;

        public IReadOnlyList<int> ThinPages => session.ThinPages;

        public async Task<PracticeCard> CardAsync(int index, CancellationToken ct)
        {
            var q = await session.QuestionAsync(index, ct).ConfigureAwait(false);
            return new PracticeCard(q.Page, q.Question, q.Options, q.Kind == PracticeKinds.Choice);
        }

        public async Task<(PracticeOutcome? Outcome, string? Failure)> AnswerAsync(int index, string given, int seconds)
        {
            try
            {
                var item = await session.AnswerAsync(index, given, seconds).ConfigureAwait(false);
                return (new PracticeOutcome(item.Right, item.Answer, item.Quote), null);
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex)
            {
                return (null, ex.Message);
            }
        }

        public string? SetOwnCall(int index, bool own) => Kept(() => session.SetOwnCall(index, own)?.OwnCall == own);

        public string? SetBad(int index, bool bad) => Kept(() => session.SetBad(index, bad)?.Bad == bad);

        public void End()
        {
            try { session.Dispose(); }
            catch (Microsoft.Data.Sqlite.SqliteException) { /* the answers are stored; only the time the round ended is not */ }
        }

        private static string? Kept(Func<bool> change)
        {
            try { return change() ? null : Localizer.Get("Sandbox.History.Failed"); }
            catch (Microsoft.Data.Sqlite.SqliteException ex) { return ex.Message; }
        }
    }
}
