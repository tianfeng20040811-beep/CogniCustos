using System.Net;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>One activity row on a course page (an assignment, a file, a folder, a quiz).</summary>
public sealed record PortalActivity(string Kind, string Title, Uri Url, string Id);

/// <summary>One month calendar page this read understood: its span, and how many events it showed (GN-3).</summary>
public sealed record PortalMonthGrid(string Url, bool Found, DateOnly? First, DateOnly? Last, int Events);

/// <summary>A course page as the extractor read it.</summary>
public sealed record PortalCourse(string Title, string ShortName, IReadOnlyList<PortalActivity> Activities);

/// <summary>
/// The Moodle-shaped extractors (plan task S4). Written against the real markup captured on
/// 2026-11-29 from elearning.usm.my/sidang2627/ — not against a guess:
/// <list type="bullet">
/// <item>month calendar: a day anchor carries <c>data-year/month/day</c>; the events that follow it
/// belong to that day, and each one names its component (<c>mod_assign</c>, <c>mod_quiz</c>, …)
/// and event type (<c>due</c>, …);</item>
/// <item>course page: the title is "Course: … | elearn2627", and every activity is an <c>a</c> whose
/// <c>href</c> is <c>/mod/&lt;kind&gt;/view.php?id=…</c> with the name in <c>span.instancename</c>.</item>
/// </list>
/// Anything the shape does not match is skipped silently here and reported by the caller: a parser
/// that invents an event is worse than one that reports "this page looked different".
/// </summary>
public static partial class Moodle
{
    private static readonly string[] PlannerWords =
        ["planner", "schedule", "timetable", "teaching plan", "course plan", "syllabus", "timeline"];

    /// <summary>The course page's own identity, or null when this is not a course page.</summary>
    public static PortalCourse? Course(string html, string url)
    {
        var title = WebUtility.HtmlDecode(Title(html));
        if (!title.StartsWith("Course:", StringComparison.OrdinalIgnoreCase)) return null;

        var name = title["Course:".Length..].Trim();
        var pipe = name.LastIndexOf('|');
        if (pipe > 0) name = name[..pipe].Trim();
        if (name.Length == 0) return null;

        var shortName = name.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries)[0];
        return new PortalCourse(name, shortName, Activities(html, url));
    }

    /// <summary>
    /// The month calendar's day grid is there (at least one day anchor). A calendar page without it is a page
    /// this reader no longer understands; one with it and no events is simply an empty month.
    /// </summary>
    public static bool HasDayGrid(string html) => !string.IsNullOrEmpty(html) && DayAnchor.IsMatch(html);


    private static readonly Regex DayTimestamp = new(@"data-day-timestamp=""(?<t>\d+)""", RegexOptions.Compiled);

    /// <summary>
    /// The span a month calendar page shows (GN-3, GN-10): 28 or more day timestamps give the first and last day;
    /// else the day anchors give the whole month of the first one; else the page has no grid this reader knows.
    /// Whether the real site writes these marks this way is not checked yet: it is decided here only.
    /// </summary>
    public static PortalMonthGrid MonthGrid(string html, string url, int events)
    {
        var stamps = DayTimestamp.Matches(html ?? string.Empty)
            .Select(m => long.TryParse(m.Groups["t"].Value, out var s) ? s : (long?)null)
            .Where(s => s is not null).Select(s => s!.Value).Distinct().ToList();
        if (stamps.Count >= 28)
        {
            DateOnly Day(long s) => DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(s).LocalDateTime);
            return new PortalMonthGrid(url, true, Day(stamps.Min()), Day(stamps.Max()), events);
        }

        var anchor = DayAnchor.Match(html ?? string.Empty);
        if (!anchor.Success) return new PortalMonthGrid(url, false, null, null, events);
        var first = new DateOnly(int.Parse(anchor.Groups["y"].Value), int.Parse(anchor.Groups["m"].Value), 1);
        return new PortalMonthGrid(url, true, first, first.AddMonths(1).AddDays(-1), events);
    }

    /// <summary>
    /// The month calendar as dated events. The date comes from the day anchor that precedes the
    /// event, the type from <c>data-event-component</c>/<c>data-event-eventtype</c>.
    /// </summary>
    public static IReadOnlyList<PortalEvent> CalendarMonth(string html, string url)
    {
        var events = new List<PortalEvent>();
        var days = DayAnchor.Matches(html);
        if (days.Count == 0) return events;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i];
            var year = day.Groups["y"].Value;
            var month = int.Parse(day.Groups["m"].Value);
            var dayOfMonth = int.Parse(day.Groups["d"].Value);
            var date = $"{year}-{month:00}-{dayOfMonth:00}";

            var start = day.Index + day.Length;
            var end = i + 1 < days.Count ? days[i + 1].Index : html.Length;
            if (end <= start) continue;

            foreach (Match item in EventItem.Matches(html[start..end]))
            {
                var attrs = item.Groups["attrs"].Value;
                var body = item.Groups["body"].Value;
                var component = Attr(attrs, "data-event-component");
                var eventType = Attr(attrs, "data-event-eventtype");
                var href = Attr(body, "href");
                var title = Clean(EventTitle(body));
                if (title.Length == 0 || IsMenuNoise(title)) continue;

                var kind = ComponentKind(component, eventType);
                if (kind is null) continue; // attendance points ("点到") and menu rows are not deadlines

                var e = new PortalEvent(
                    Course: string.Empty,
                    Kind: kind.Value,
                    Title: CleanTitle(title),
                    Due: kind == PortalEventKind.Class ? null : date,
                    Date: date,
                    Start: null,
                    End: null,
                    Status: null,
                    Url: href,
                    SourceRef: url)
                {
                    EventType = NullIfEmpty(eventType?.ToLowerInvariant()),
                    EventId = NullIfEmpty(Attr(attrs, "data-event-id")) ?? NullIfEmpty(Attr(body, "data-event-id")),
                    RawTitle = title,
                };
                // one event per identity (ID-2): two courses' same-named work on one day stays two
                if (!seen.Add(e.Key)) continue;
                events.Add(e);
            }
        }

        return events;
    }

    /// <summary>
    /// The upcoming view: same event items, but each one carries its own date/time text, so this is
    /// the source that has times (the month view only has days).
    /// </summary>
    public static IReadOnlyList<PortalEvent> CalendarUpcoming(string html, string url)
    {
        var events = new List<PortalEvent>();
        foreach (Match item in EventItem.Matches(html))
        {
            var attrs = item.Groups["attrs"].Value;
            var body = item.Groups["body"].Value;
            var component = Attr(attrs, "data-event-component");
            var eventType = Attr(attrs, "data-event-eventtype");
            var kind = ComponentKind(component, eventType);
            if (kind is null) continue;

            var title = CleanTitle(Clean(EventTitle(body)));
            if (title.Length == 0 || IsMenuNoise(title)) continue;

            // "Monday, 2 November 2026, 11:59 PM" or "2 December 2026, 9:00 AM"
            var when = WhenText(item.Value);
            var (date, start, end) = ParseWhen(when);

            events.Add(new PortalEvent(
                Course: string.Empty,
                Kind: kind.Value,
                Title: title,
                Due: date,
                Date: date,
                Start: start,
                End: end,
                Status: null,
                Url: Attr(body, "href"),
                SourceRef: url)
            {
                EventType = NullIfEmpty(eventType?.ToLowerInvariant()),
                EventId = NullIfEmpty(Attr(attrs, "data-event-id")) ?? NullIfEmpty(Attr(body, "data-event-id")),
                RawTitle = Clean(EventTitle(body)),
            });
        }

        return events;
    }

    /// <summary>Every activity row on a course page.</summary>
    public static IReadOnlyList<PortalActivity> Activities(string html, string url)
    {
        var list = new List<PortalActivity>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Activity.Matches(html))
        {
            var kind = match.Groups["kind"].Value.ToLowerInvariant();
            var id = match.Groups["id"].Value;
            var title = Clean(match.Groups["title"].Value);
            if (title.Length == 0) continue;

            // a theme may print the href relative to the page, so resolve it against the page URL
            if (!Uri.TryCreate(match.Groups["url"].Value, UriKind.Absolute, out var activityUrl))
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var pageUrl) ||
                    !Uri.TryCreate(pageUrl, match.Groups["url"].Value, out activityUrl))
                    continue;
            }

            if (!seen.Add(kind + ":" + id)) continue;

            list.Add(new PortalActivity(kind, title, activityUrl, id));
        }

        return list;
    }

    /// <summary>Activities on a course page that look like the material the person wants kept.</summary>
    public static IReadOnlyList<PortalActivity> PlannerDocuments(PortalCourse course) =>
        course.Activities
            .Where(a => a.Kind is "resource" or "folder" or "url")
            .Where(a => PlannerWords.Any(w => a.Title.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .ToList();

    /// <summary>
    /// An assignment page (captured separately): the due date with its time, and the submission
    /// status. Moodle prints them in a "submissionstatustable" as label/value rows.
    /// </summary>
    public static (string? Date, string? Time, string? Status) AssignmentStatus(string html)
    {
        var dueText = LabelValue(html, "Due date") ?? LabelValue(html, "Tarikh akhir");
        var (date, time, _) = ParseWhen(dueText ?? string.Empty);

        if (date is null)
        {
            // Moodle 4's activity dates: "<strong>Due:</strong> Friday, 12 December 2026, 11:59 PM" (a tag between the
            // label and the date, the weekday first); matched on the page text (real portal check, 12-06)
            var fallback = Regex.Match(Clean(html),
                @"\bDue\s*:?\s*(?:[a-z]+day,?\s+)?(?<d>\d{1,2}\s+(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?\s+\d{4}(?:,?\s+\d{1,2}[:.]\d{2}\s*(?:AM|PM)?)?)",
                RegexOptions.IgnoreCase);
            if (fallback.Success)
            {
                var parsed = ParseWhen(fallback.Groups["d"].Value);
                date = parsed.Date;
                time = parsed.Start;
            }
        }

        var status = LabelValue(html, "Submission status") ?? LabelValue(html, "Status penghantaran");
        if (status is null)
        {
            if (Regex.IsMatch(html, @"No submissions have been made yet", RegexOptions.IgnoreCase))
                status = "No submissions have been made yet";
            else if (Regex.IsMatch(html, @"Submitted for grading", RegexOptions.IgnoreCase))
                status = "Submitted for grading";
        }

        return (date, time, Clean(status ?? string.Empty).NullIfEmpty());
    }

    /// <summary>
    /// The page of an assignment or a quiz names its course and itself: "CPT316-261-000: Assignment 2 | site" (12-29). Null when it does not.
    /// </summary>
    public static (string Course, string Title)? ActivityPage(string html)
    {
        var title = Title(html);
        var pipe = title.LastIndexOf('|');
        if (pipe > 0) title = title[..pipe].Trim();
        var colon = title.IndexOf(':');
        return colon is > 0 and <= 60 && colon < title.Length - 1 ? (title[..colon].Trim(), title[(colon + 1)..].Trim()) : null;
    }

    /// <summary>
    /// User test 12-06 (#21): a quiz page: when it closes (Moodle 4 activity dates "Closes:" or "Due:"; "Opens:"/"Opened:" is not a
    /// deadline) and whether an attempt is finished. Older themes print "This quiz will close on …".
    /// </summary>
    public static (string? Date, string? Time, string? Status) QuizStatus(string html)
    {
        var text = Clean(html);
        var when = Regex.Match(text,
            @"\b(?:Closes|Closed|Due|This quiz (?:will close|closed) on)\s*:?\s*(?:[a-z]+day,?\s+)?(?<d>\d{1,2}\s+(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?\s+\d{4}(?:,?\s+\d{1,2}[:.]\d{2}\s*(?:AM|PM)?)?)",
            RegexOptions.IgnoreCase);
        string? date = null, time = null;
        if (when.Success)
        {
            var parsed = ParseWhen(when.Groups["d"].Value);
            date = parsed.Date;
            time = parsed.Start;
        }

        // a finished attempt counts as handed in; "No attempts have been made yet" as not
        // review C10: only the attempts summary counts ("State Finished", "Submitted Thursday, ..."), case-sensitive, and
        // "No attempts" first, so a lecturer's "finished" in the description does not mark an untried quiz as handed in
        string? status = Regex.IsMatch(text, @"No attempts", RegexOptions.IgnoreCase) ? "No attempts have been made yet"
            : Regex.IsMatch(text, @"\bState\s+Finished\b|\bFinished\s+Submitted\s+[A-Z][a-z]+day\b|\bSubmitted\s+[A-Z][a-z]+day,", RegexOptions.CultureInvariant) ? "submitted"
            : null;
        return (date, time, status);
    }

    // ---------- pieces ----------

    private static readonly Regex DayAnchor = new(
        @"data-year=""(?<y>\d{4})""\s+data-month=""(?<m>\d{1,2})""\s+data-day=""(?<d>\d{1,2})""",
        RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>The event <c>li</c> with its attributes normalised, so the title can be pulled separately.</summary>
    private static Regex EventItem { get; } = new(
        @"<li\b(?<attrs>[^>]*)>(?<body>[\s\S]*?)</li>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>One attribute value from an opening tag, or empty ("href", "data-event-component", …).</summary>
    private static string Attr(string html, string name)
    {
        var match = Regex.Match(html, Regex.Escape(name) + @"\s*=\s*""(?<v>[^""]*)""", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups["v"].Value : string.Empty;
    }

    /// <summary>The event name inside <c>span.eventname</c> (the <c>title</c> attribute carries the same text).</summary>
    private static string EventTitle(string body)
    {
        var match = Regex.Match(body, @"class=""eventname[^""]*""[^>]*>(?<t>[\s\S]*?)</span>", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups["t"].Value : string.Empty;
    }

    /// <summary>
    /// The name ends with its own span. Moodle prints the type behind it in a span of its own ("Essay 1 <span>Assignment</span>"), but
    /// not when the name has that word already ("Assignment 2"): such a row took the next one's name along, and the next row was lost
    /// with its course and its deadline (second check on the real portal, 12-29).
    /// </summary>
    private static readonly Regex Activity = new(
        @"<a\b[^>]*href=""(?<url>[^""]*/mod/(?<kind>[a-z]+)/view\.php\?id=(?<id>\d+))""[^>]*>(?:(?!<a\b)[\s\S]){0,400}?class=""instancename""[^>]*>(?<title>(?:(?!</?span\b)[\s\S])*(?:<span\b[^>]*>(?:(?!</?span\b)[\s\S])*</span>(?:(?!</?span\b)[\s\S])*)*)</span>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// What a calendar event is worth. Deadlines only: attendance points ("点到") and the filter
    /// menu's "Hide …" rows would bury the real dates in the confirmation list — the person's own
    /// summary says exactly that ("其余条目大多是 Attendance，不是新的作业或考试").
    /// </summary>
    private static PortalEventKind? ComponentKind(string component, string eventType)
    {
        var kind = component.ToLowerInvariant() switch
        {
            "mod_assign" => PortalEventKind.Assignment,
            "mod_quiz" => PortalEventKind.Test,
            "mod_lesson" or "mod_workshop" or "mod_choice" or "mod_feedback" => PortalEventKind.Assignment,
            _ => (PortalEventKind?)null
        };

        if (kind is null) return null;

        // "opens" is informational; "due" / "close" is the date that matters
        return eventType.Equals("open", StringComparison.OrdinalIgnoreCase) ? null : kind;
    }

    private static bool IsMenuNoise(string title) =>
        title.StartsWith("Hide ", StringComparison.OrdinalIgnoreCase);

    public static string CleanTitle(string title)
    {
        var text = title.Trim();
        text = Regex.Replace(text, @"\s+is due\.?$", string.Empty, RegexOptions.IgnoreCase);
        return text.Trim();
    }

    private static string Title(string html)
    {
        var match = Regex.Match(html, @"<title[^>]*>(?<t>[\s\S]*?)</title>", RegexOptions.IgnoreCase);
        return match.Success ? Clean(match.Groups["t"].Value) : string.Empty;
    }

    private static string Clean(string html)
    {
        var text = Regex.Replace(html, @"<[^>]+>", " ");
        return Regex.Replace(WebUtility.HtmlDecode(text), @"\s+", " ").Trim();
    }

    /// <summary>"Monday, 2 November 2026, 11:59 PM" → date + time, using an explicit month table.</summary>
    public static (string? Date, string? Start, string? End) ParseWhen(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return (null, null, null);
        var cleaned = Regex.Replace(text, @"\b(Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday),?\s*", string.Empty,
            RegexOptions.IgnoreCase).Trim();

        var match = Regex.Match(cleaned,
            @"(?<d>\d{1,2})\s+(?<mon>Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:t(?:ember)?)?|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)\.?\s+(?<y>\d{4})(?:,?\s+(?<t>\d{1,2}[:.]\d{2}\s*(?:AM|PM)?))?",
            RegexOptions.IgnoreCase);
        if (!match.Success) return (null, null, null);

        var month = MonthNumber(match.Groups["mon"].Value);
        if (month == 0) return (null, null, null);
        var date = $"{match.Groups["y"].Value}-{month:00}-{int.Parse(match.Groups["d"].Value):00}";

        var time = match.Groups["t"].Success ? NormalizeTime(match.Groups["t"].Value) : null;
        return (date, time, null);
    }

    private static string? NormalizeTime(string raw)
    {
        var match = Regex.Match(raw, @"(?<h>\d{1,2})[:.](?<m>\d{2})\s*(?<ap>AM|PM)?", RegexOptions.IgnoreCase);
        if (!match.Success) return null;

        var hour = int.Parse(match.Groups["h"].Value);
        var minute = match.Groups["m"].Value;
        var ap = match.Groups["ap"].Value.ToUpperInvariant();
        if (ap == "PM" && hour < 12) hour += 12;
        if (ap == "AM" && hour == 12) hour = 0;
        return $"{hour:00}:{minute}";
    }

    private static int MonthNumber(string name) =>
        name.Length < 3 ? 0 : name[..3].ToLowerInvariant() switch
        {
            "jan" => 1, "feb" => 2, "mar" => 3, "apr" => 4, "may" => 5, "jun" => 6,
            "jul" => 7, "aug" => 8, "sep" => 9, "oct" => 10, "nov" => 11, "dec" => 12,
            _ => 0
        };

    private static string WhenText(string li)
    {
        // the upcoming view prints the date inside the item, usually in a span with "date" in its class
        var match = Regex.Match(li, @"class=""[^""]*date[^""]*""[^>]*>(?<t>[\s\S]{0,120}?)</span>", RegexOptions.IgnoreCase);
        if (match.Success) return Clean(match.Groups["t"].Value);
        return string.Empty;
    }

    private static string? LabelValue(string html, string label)
    {
        // <td ...>Due date</td><td ...>…value…</td> (Moodle's submission status table)
        var match = Regex.Match(html,
            @"<t[dh][^>]*>\s*" + Regex.Escape(label) + @"\s*</t[dh]>\s*<t[dh][^>]*>(?<v>[\s\S]{0,300}?)</t[dh]>",
            RegexOptions.IgnoreCase);
        return match.Success ? Clean(match.Groups["v"].Value) : null;
    }

    private static string? NullIfEmpty(this string text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
