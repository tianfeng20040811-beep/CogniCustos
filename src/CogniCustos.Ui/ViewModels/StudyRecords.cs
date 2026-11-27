namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One document the user has opened in the point-read window, as the study page lists it.
/// </summary>
/// <param name="Path">The file on disk; it is also the key the records are kept under.</param>
/// <param name="Title">What the reader called it (usually the file name).</param>
/// <param name="PageCount">Pages in the file, as the reader counted them when it was last opened.</param>
/// <param name="LastPage">The page the user was on when they last left it (1-based).</param>
/// <param name="OpenedAt">When it was last opened.</param>
/// <param name="QuestionCount">How many questions were asked in it, over all its pages.</param>
public sealed record StudyDocument(
    string Path,
    string Title,
    int PageCount,
    int LastPage,
    DateTime OpenedAt,
    int QuestionCount);

/// <summary>
/// One question the user asked in the point-read window. Only the question is kept, not the
/// AI's answer: an answer is AI output and is saved only when the user chooses to (plan D6).
/// </summary>
/// <param name="Page">The page the question was asked on (1-based).</param>
/// <param name="Question">The user's own words; empty when they only asked for an explanation.</param>
/// <param name="AskedAt">When it was asked.</param>
public sealed record StudyQuestion(int Page, string Question, DateTime AskedAt);
