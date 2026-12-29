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

/// <summary>
/// One entry of the review sheet: an explanation from the point-read window the user chose to
/// keep, shown as a single key point. <see cref="Excerpt"/> and <see cref="Answer"/> stay with
/// it for when the key point is not enough.
/// </summary>
/// <param name="Id">The data source's key for this item.</param>
/// <param name="KeyPointKind">Who wrote the key point: see <see cref="ReviewKinds"/>.</param>
public sealed record ReviewItem(
    string Id,
    string Path,
    string DocumentTitle,
    int Page,
    string Question,
    string KeyPoint,
    string KeyPointKind,
    string Excerpt,
    string Answer,
    DateTime CreatedAt,
    int? WasPage = null,
    bool NotFound = false);

/// <summary>What the reader hands over when the user presses "add to review sheet".</summary>
public sealed record ReviewDraft(
    string Path,
    string DocumentTitle,
    int Page,
    string Question,
    string KeyPoint,
    string KeyPointKind,
    string Excerpt,
    string Answer);

/// <summary>Who wrote a key point. The same words the database stores.</summary>
public static class ReviewKinds
{
    /// <summary>A model condensed the explanation.</summary>
    public const string Model = "model";

    /// <summary>No model answered: a sentence was cut from the explanation (shown with a tag).</summary>
    public const string Fallback = "fallback";

    /// <summary>The user rewrote it.</summary>
    public const string User = "user";

    /// <summary>A sentence of the material itself: a practice question answered wrong (design 47, 3-1 R15).</summary>
    public const string Source = "source";
}

/// <summary>The key point that needs no model: one sentence cut from the explanation.</summary>
public static class ReviewText
{
    public const int FallbackMaxChars = 60;

    private static readonly System.Text.RegularExpressions.Regex ListMarker =
        new(@"^(?:[-*•·>#]+\s*|\d+(?:[、)]|\.\s)\s*)+");

    /// <summary>
    /// The first real sentence of the explanation: an opener on its own line ("Sure — here is
    /// how I would read that part:") is skipped, list markers are dropped, and the sentence is
    /// cut at its end mark or at <see cref="FallbackMaxChars"/>. Empty when there is no text.
    /// </summary>
    public static string Fallback(string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer)) return string.Empty;

        foreach (var raw in answer.Replace("\r", string.Empty).Split('\n'))
        {
            var line = ListMarker.Replace(raw.Trim(), string.Empty).Trim();
            if (line.Length == 0 || line.EndsWith(':') || line.EndsWith('：')) continue;

            var end = FirstSentenceEnd(line);
            if (end >= 8 && end < line.Length) line = line[..end];
            return line.Length <= FallbackMaxChars ? line : line[..FallbackMaxChars].TrimEnd() + "…";
        }

        var whole = answer.Trim();
        return whole.Length <= FallbackMaxChars ? whole : whole[..FallbackMaxChars].TrimEnd() + "…";
    }

    /// <summary>Index just after the first sentence end mark, or -1.</summary>
    private static int FirstSentenceEnd(string line)
    {
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c is '。' or '！' or '？' or '!' or '?') return i + 1;
            if (c == '.' && (i + 1 == line.Length || line[i + 1] == ' ')) return i + 1;
        }

        return -1;
    }
}
