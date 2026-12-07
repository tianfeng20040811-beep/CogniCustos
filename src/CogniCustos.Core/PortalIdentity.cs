using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>The numbers of design 03 in one place.</summary>
public static class PortalRules
{
    /// <summary>Work past its deadline by more than this is not offered as new (FL-2); the plan uses the same number.</summary>
    public const int LateDays = Deadlines.LateDays;

    public const int SetAsideDays = 7, PageDays = 7, BinAskDays = 30, ForgetDays = 30;

    /// <summary>Fewer days than this left in the month: the next month's calendar is read too (GN-1).</summary>
    public const int NextMonthDays = 14;
}

/// <summary>
/// Who a portal event is (design 03, ID-1 to ID-5): the activity number with its event type when the link is a
/// Moodle activity, else the calendar's own event number, else a title key (course, kind, title). The course name is
/// never in a numbered key, so a course page that was not read, or a renamed activity, keeps the same identity.
/// </summary>
public static class PortalIdentity
{
    private static readonly Regex ActivityLink = new(@"/mod/[a-z]+/view\.php\?(?:[^#]*&)?id=(?<id>\d+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string KeyOf(PortalEvent e)
    {
        if (ActivityIdOf(e.Url) is { } id)
            return $"a:{id}:{(string.IsNullOrWhiteSpace(e.EventType) ? "x" : e.EventType.Trim().ToLowerInvariant())}";
        if (!string.IsNullOrWhiteSpace(e.EventId)) return "c:" + e.EventId.Trim();
        return LegacyKey(e.Course, e.Kind, e.Title);
    }

    /// <summary>A course document's row: "f:{activity}".</summary>
    public static string FileKey(PortalActivity document) => "f:" + document.Id;

    /// <summary>The title key, the way keys were written before (with the "t:" prefix the migration gave them).</summary>
    public static string LegacyKey(string? course, PortalEventKind kind, string title) =>
        "t:" + PortalDiff.Normalize(course) + "|" + kind.ToString().ToLowerInvariant() + "|" + PortalDiff.Normalize(title);

    /// <summary>The activity number of a Moodle activity link ("/mod/assign/view.php?id=42" → "42"); null for any other link.</summary>
    public static string? ActivityIdOf(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var m = ActivityLink.Match(url);
        return m.Success ? m.Groups["id"].Value : null;
    }
}
