using System.Collections.Concurrent;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 47, 3-2: what the open file itself says about being examined. Only models on this computer are asked.</summary>
public sealed partial class RuntimeReaderService
{
    /// <summary>One page's hints, kept while its words stay the same: the next explanation on that page asks nothing again.</summary>
    private readonly ConcurrentDictionary<int, (string Text, IReadOnlyList<ExamHint> Hints)> _pageHints = new();

    private IModelProvider? HintModel()
    {
        var resolved = _runtime.Models.Resolve(ModelRole.Reasoning);
        if (ExamHints.Judge(resolved) is { } judge) return judge;
        return _runtime.Models.All.FirstOrDefault(m => m.IsAvailable && m.Role == ModelRole.Reasoning && ExamHints.Judge(m) is not null);
    }

    public async Task<ReaderExamHints?> PageHintsAsync(int page, bool askModel, CancellationToken ct = default)
    {
        if (_book is null) return null;
        var text = ImagePageText.Unmarked(PageTextOf(page));
        if (string.IsNullOrWhiteSpace(text)) return new ReaderExamHints([], 0, 1);
        if (!_pageHints.TryGetValue(page, out var kept) || kept.Text != text)
        {
            kept = (text, await _lecture.ExamHintsAsync([(page, text)], askModel ? HintModel() : null, ct: ct).ConfigureAwait(false));
            if (askModel) _pageHints[page] = kept;
        }

        // under an explanation nobody asked for them, so a sentence nobody judged shows only when it says it plainly
        return new ReaderExamHints(kept.Hints.Where(h => h.Sure || h.Kind == ExamHintKind.Plain).Select(Shown).ToList());
    }

    public async Task<ReaderExamHints?> FileHintsAsync(IProgress<int>? progress, CancellationToken ct = default)
    {
        if (_book is not { } book) return null;
        var pages = new List<(int Page, string Text)>();
        int empty = 0, left = 0;
        for (var page = 1; page <= book.PageCount; page++)
        {
            ct.ThrowIfCancellationRequested();
            var text = SourceTextOf(page, string.Empty); // a line at the foot of every page says nothing about this one
            if (string.IsNullOrWhiteSpace(text)) empty++;
            else if (pages.Count >= ExamHints.MaxPages) left++;
            else pages.Add((page, text));
        }

        var hints = await _lecture.ExamHintsAsync(pages, HintModel(), progress, ct).ConfigureAwait(false);
        _log?.Invoke($"reader: exam hints in {pages.Count} pages: {hints.Count(h => h.Sure)} read by a model, {hints.Count(h => !h.Sure)} for the student to look at");
        return new ReaderExamHints(hints.Select(Shown).ToList(), pages.Count, empty, left);
    }

    public int QuizCount(int page, IReadOnlyList<string> quotes) =>
        !CogniCustosRuntime.ReadingQuizOffered || _book is null || _recordedPath.Length == 0 ? 0 : CogniCustosRuntime.ReadingQuizSources(SourceTextOf(page, string.Empty), quotes).Count;

    public Task<(IPracticeRound? Round, string? Failure)> QuizAsync(int page, IReadOnlyList<string> quotes, CancellationToken ct = default)
    {
        var (path, title, text) = (_recordedPath, _title, SourceTextOf(page, string.Empty));
        return Task.Run<(IPracticeRound?, string?)>(() =>
        {
            try
            {
                return (_runtime.OpenReadingQuiz(path, ReaderOcrStore.KeyOf(path), title, page, text, quotes) is { } session ? new RuntimeShellDataSource.Round(session) : null, null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
            {
                return (null, ex.Message);
            }
        }, ct);
    }

    private static ReaderExamHint Shown(ExamHint hint) => new(hint.Page, hint.Quote, hint.Sure);
}
