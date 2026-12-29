using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-1: one question as the page shows it.</summary>
/// <param name="Options">Empty: a word is to be typed in the gap.</param>
/// <param name="ByModel">A model wrote the question and the wrong options; the answer is the material's in every case.</param>
public sealed record PracticeCard(int Page, string Question, IReadOnlyList<string> Options, bool ByModel);

/// <summary>What the program found, the answer, and the sentence of the page it stands in.</summary>
public sealed record PracticeOutcome(bool Right, string Answer, string Quote);

/// <summary>One round's numbers on one page. <paramref name="Own"/>: how many of the right ones the student called right.</summary>
public sealed record PracticeNumbers(int Right, int Asked, int Own, int Seconds);

/// <summary>One page and its rounds, oldest first; <paramref name="OldVersion"/>: practised when the file was another version.</summary>
/// <param name="AfterReading">Every answer given right after an explanation of this page (3-2, R5), or null; not a round.</param>
public sealed record PracticePageResult(int Page, bool OldVersion, IReadOnlyList<PracticeNumbers> Rounds, PracticeNumbers? AfterReading = null);

/// <summary>A round being answered. Every answer is stored before it is shown.</summary>
public interface IPracticeRound
{
    int Count { get; }

    /// <summary>R4: chosen pages with too few usable sentences: this round has nothing from them.</summary>
    IReadOnlyList<int> ThinPages { get; }

    Task<PracticeCard> CardAsync(int index, CancellationToken ct);

    /// <summary>Null outcome: it could not be stored, and why; the same answer may be given again.</summary>
    Task<(PracticeOutcome? Outcome, string? Failure)> AnswerAsync(int index, string given, int seconds);

    /// <summary>「算我对」 and 「题目有错」, on or off. Null when stored, else why not.</summary>
    string? SetOwnCall(int index, bool own);

    string? SetBad(int index, bool bad);

    void End();
}

public partial interface IShellDataSource
{
    /// <summary>Reads the pages and plans a round. Slow (opens the file): awaited, off the UI thread. No round: why not.</summary>
    Task<(IPracticeRound? Round, string? Failure)> PracticeAsync(string path, string title, IReadOnlyList<int> pages, CancellationToken ct) =>
        Task.FromResult<(IPracticeRound?, string?)>((null, Localizer.Get("Study.Error.Unsupported")));

    /// <summary>R15: the numbers of all the document's rounds, page by page. Reads the whole file once: off the UI thread.</summary>
    IReadOnlyList<PracticePageResult> PracticeResults(string path) => [];
}
