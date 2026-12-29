using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Display-only wording for portal cards and the access log (pure functions). Stored titles and keys are
/// never changed here: they drive matching (<see cref="PortalDiff"/>), which stays as it is.
/// </summary>
public static partial class PortalDisplay
{
    /// <summary>What a masked query value is replaced by.</summary>
    public const string Masked = "…";

    /// <summary>The card title without Moodle's words: drops a trailing "is due", "closes", "opens", "due" or "close" and a leading course code.</summary>
    public static string CleanTitle(string title, string? course)
    {
        var original = (title ?? string.Empty).Trim();
        var text = WithoutCourse(original, course);
        text = TrailingEventWord().Replace(text, string.Empty).Trim();
        return text.Length == 0 ? original : text;
    }

    /// <summary>A document title without Moodle's trailing type word (File, Folder, URL, Page).</summary>
    public static string CleanDocumentTitle(string title)
    {
        var original = (title ?? string.Empty).Trim();
        var text = TrailingTypeWord().Replace(original, string.Empty).Trim();
        return text.Length == 0 ? original : text;
    }

    /// <summary>
    /// The files in the knowledge base, by a name that can be held against the portal's: a file is kept without the type word Moodle adds
    /// to its title, one taken before 12-29 may still have it.
    /// </summary>
    internal static HashSet<string> KeptFiles(IKnowledgeBase knowledge) =>
        knowledge.Documents().Select(d => CleanDocumentTitle(d.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>"submitted", "not-submitted" or null, from Moodle's status words ("due"/"close" are event types, not statuses).</summary>
    public static string? StatusCode(string? moodleStatus)
    {
        if (string.IsNullOrWhiteSpace(moodleStatus)) return null;
        var status = moodleStatus.Trim().ToLowerInvariant();

        if (status.Contains("no submission", StringComparison.Ordinal)
            || status.Contains("not submitted", StringComparison.Ordinal)
            || status.Contains("nothing submitted", StringComparison.Ordinal)
            || status.Contains("nothing has been submitted", StringComparison.Ordinal) // a group assignment's words (12-29)
            || status.Contains("no attempt", StringComparison.Ordinal)
            || status.Equals("reopened", StringComparison.Ordinal)) // returned to be handed in again (design 48, 4-7, R2)
            return "not-submitted";

        if (status.Contains("submitted for grading", StringComparison.Ordinal)
            || status.Equals("submitted", StringComparison.Ordinal))
            return "submitted";

        return null;
    }

    /// <summary>The path and the query names, every query value masked except view= ("/mod/assign/view.php?id=…").</summary>
    public static string MaskedPath(Uri url)
    {
        if (url is null || !url.IsAbsoluteUri) return string.Empty;

        var path = Uri.UnescapeDataString(url.AbsolutePath);
        var query = url.Query;
        if (query.Length <= 1) return path;

        var parts = new List<string>();
        foreach (var part in query[1..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = part.IndexOf('=');
            if (equals <= 0)
            {
                // a bare token may itself be a value; it is masked like one
                parts.Add(Masked);
                continue;
            }

            var name = part[..equals];
            parts.Add(name.Equals("view", StringComparison.OrdinalIgnoreCase)
                ? name + "=" + part[(equals + 1)..]
                : name + "=" + Masked);
        }

        return parts.Count == 0 ? path : path + "?" + string.Join("&", parts);
    }

    /// <summary>The facts a staged card is drawn from, cleaned for display.</summary>
    public static PortalCardFacts Facts(PortalStagedCard staged, long readId, DateTimeOffset at)
    {
        var course = (staged.Course ?? string.Empty).Trim();
        var title = staged.Kind == PortalStagedKind.File
            ? CleanDocumentTitle(WithoutCourse(staged.Title, course))
            : CleanTitle(staged.Title, course);

        return new PortalCardFacts(
            staged.Card.Id, readId, staged.Kind, course, title,
            staged.Kind == PortalStagedKind.File ? null : staged.Activity,
            staged.Due, staged.DueTime, staged.EndTime, staged.OldDue, staged.OldTime,
            StatusCode(staged.Status), staged.SourceUrl, at)
        {
            EventId = staged.EventId,
            Note = staged.Note,
            MineDue = staged.MineDue,
            MineTime = staged.MineTime,
        };
    }

    /// <summary>"CMT221W · Lab 5" → "Lab 5" when the course is CMT221W; a code that only starts the same word stays.</summary>
    private static string WithoutCourse(string title, string? course)
    {
        var text = (title ?? string.Empty).Trim();
        var code = (course ?? string.Empty).Trim();
        if (code.Length == 0 || !text.StartsWith(code, StringComparison.OrdinalIgnoreCase)) return text;

        var rest = text[code.Length..];
        if (rest.Length > 0 && char.IsLetterOrDigit(rest[0])) return text;

        var trimmed = rest.TrimStart(' ', '·', '•', '-', '–', '—', ':', '：', '|', '/', '　').Trim();
        return trimmed.Length == 0 ? text : trimmed;
    }

    [GeneratedRegex(@"\s+(is\s+due|closes|opens|due|close)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingEventWord();

    [GeneratedRegex(@"\s+(File|Folder|URL|Page)$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingTypeWord();
}
