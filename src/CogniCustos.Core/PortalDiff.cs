using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>What kind of dated thing the portal reported.</summary>
public enum PortalEventKind
{
    /// <summary>Something to hand in (an assignment, a lab, an essay).</summary>
    Assignment,

    /// <summary>A test, quiz or exam.</summary>
    Test,

    /// <summary>A class, tutorial or presentation slot.</summary>
    Class,

    /// <summary>A course material worth offering (planner, slides).</summary>
    Resource,

    /// <summary>Anything important that has no date of its own.</summary>
    Notice
}

/// <summary>What the comparison with the main database says about one event.</summary>
public enum PortalChange
{
    /// <summary>The database has nothing like it.</summary>
    New,

    /// <summary>It exists, but the date or time moved: the card offers an update, not an add.</summary>
    TimeChanged,

    /// <summary>It exists with the same time: nothing to ask.</summary>
    Unchanged,

    /// <summary>It was in the database and is no longer in the portal.</summary>
    Gone
}

/// <summary>
/// One normalised event from the portal — the "formatted data" cut out of the raw page. The defaults
/// keep construction honest: a task-like event (`due`) and a calendar-like event (`date`+`start`).
/// </summary>
public sealed record PortalEvent(
    string Course,
    PortalEventKind Kind,
    string Title,
    string? Due = null,
    string? Date = null,
    string? Start = null,
    string? End = null,
    string? Place = null,
    string? Status = null,
    string? Url = null,
    string? SourceRef = null,
    string? DueTime = null)
{
    /// <summary>
    /// The title the database should carry: the course prefix makes a portal deadline readable in
    /// the task list ("CMT221W · Tutorial 2 Submission"), and a stated place rides along at the end;
    /// the write takes it off again into the entry's own place (design 48, 4-10 R2), so diff matching
    /// compares a block without the place.
    /// </summary>
    public string StoredTitle
    {
        get
        {
            var title = Title.Trim();
            if (!string.IsNullOrWhiteSpace(Course) && !title.StartsWith(Course, StringComparison.OrdinalIgnoreCase))
                title = Course.Trim() + " · " + title;
            // 12-19 (English cards): the place is worded as every other entry's is, in the interface language
            return PlannerTools.TitleWithPlace(title, Place);
        }
    }

    /// <summary>Moodle's event type ("due", "close"); it no longer rides in <see cref="Status"/>.</summary>
    public string? EventType { get; init; }

    /// <summary>The calendar's own event number (<c>data-event-id</c>), when the page gives one.</summary>
    public string? EventId { get; init; }

    /// <summary>The title as the page wrote it, before cleaning (an old title key is tried with both).</summary>
    public string? RawTitle { get; init; }

    /// <summary>The course page's id this activity was listed on, when that page was read.</summary>
    public string? CourseRef { get; init; }

    /// <summary>Known only from its assignment page (not in the calendar this time): it can move a known event, never start one (GN-5b).</summary>
    public bool PageOnly { get; init; }

    /// <summary>Identity (ID-1): the activity number and event type, else the calendar's event number, else a title key.</summary>
    public string Key => PortalIdentity.KeyOf(this);

    /// <summary>A calendar block rather than a task: it has a date and a start time.</summary>
    public bool IsTimed => !string.IsNullOrWhiteSpace(Date) && !string.IsNullOrWhiteSpace(Start);

    /// <summary>There is a date to put on a card (a deadline, or a dated block).</summary>
    public bool HasWhen => !string.IsNullOrWhiteSpace(Due) || !string.IsNullOrWhiteSpace(Date);

    public string When =>
        IsTimed
            ? $"{Date} {Start}-{End}".TrimEnd('-')
            : string.IsNullOrWhiteSpace(Due)
                ? PromptLanguage.L("（无时间）", "(no time)")
                : Due + (string.IsNullOrWhiteSpace(DueTime) ? "" : " " + DueTime);

    private string MalayKind => Kind switch
    {
        PortalEventKind.Assignment => "tugasan", PortalEventKind.Test => "ujian", PortalEventKind.Class => "kelas", PortalEventKind.Resource => "bahan", _ => "notis"
    };

    public string Describe()
    {
        var when = When;
        var status = string.IsNullOrWhiteSpace(Status) ? string.Empty : "（" + StatusLabel(Status) + "）";
        return PromptLanguage.L(
            $"{Kind.ToString().ToLowerInvariant()}「{Title}」· {when}{status}" + (string.IsNullOrWhiteSpace(Course) ? "" : $" · {Course}"),
            $"{Kind.ToString().ToLowerInvariant()} \"{Title}\" · {when}{status}" + (string.IsNullOrWhiteSpace(Course) ? "" : $" · {Course}"),
            $"{MalayKind} \"{Title}\" · {when}{status}" + (string.IsNullOrWhiteSpace(Course) ? "" : $" · {Course}"));
    }

    /// <summary>The two statuses Moodle prints, in the person's language; anything else verbatim.</summary>
    public static string StatusLabel(string status) =>
        status.Contains("No submissions", StringComparison.OrdinalIgnoreCase) ? PromptLanguage.L("未提交", "not submitted")
        : status.Contains("Submitted for grading", StringComparison.OrdinalIgnoreCase) ? PromptLanguage.L("已提交", "submitted")
        : status;
}

/// <summary>One comparison result: the event, the verdict, and the row it matched.</summary>
public sealed record PortalMatch(
    PortalEvent Event,
    PortalChange Change,
    TaskItem? Task = null,
    ScheduleBlock? Block = null,
    string? OldWhen = null)
{
    /// <summary>Only New / TimeChanged / Gone are worth a confirmation card.</summary>
    public bool NeedsConfirmation => Change is PortalChange.New or PortalChange.TimeChanged or PortalChange.Gone;

    public string CardTitle =>
        Change switch
        {
            PortalChange.New => PromptLanguage.L($"新增：{Event.Describe()}", $"New: {Event.Describe()}", $"Baharu: {Event.Describe()}"),
            PortalChange.TimeChanged => PromptLanguage.L($"时间有变化：{Event.Title}", $"Time changed: {Event.Title}", $"Masa berubah: {Event.Title}"),
            PortalChange.Gone => PromptLanguage.L($"门户上找不到了：{Event.Title}", $"Gone from the portal: {Event.Title}", $"Tiada lagi di portal: {Event.Title}"),
            _ => Event.Describe()
        };

    public string CardSummary =>
        Change switch
        {
            PortalChange.TimeChanged => PromptLanguage.L(
                $"原：{OldWhen ?? "（无）"} → 新：{Event.When}。确认后写入新时间，旧的归档，不删除。",
                $"was: {OldWhen ?? "(none)"} → now: {Event.When}. Confirming writes the new time and archives the old row.",
                $"asalnya: {OldWhen ?? "(tiada)"} → kini: {Event.When}. Selepas disahkan, masa baharu ditulis dan entri lama diarkibkan."),
            PortalChange.Gone => PromptLanguage.L(
                "上次在门户上见过，这次没有找到。确认后归档（不删除）。",
                "It was seen in an earlier scan and is missing now. Confirming archives it (it is not deleted)."),
            _ => Event.Describe()
        };
}

/// <summary>
/// The comparison the confirmation cards come from: the portal's events against what the main
/// database already has. Deliberately pure (no database, no gate) so the rules can be read and
/// tested on their own; the caller feeds it whatever the stores currently hold.
/// </summary>
public static class PortalDiff
{
    public static IReadOnlyList<PortalMatch> Compare(
        IReadOnlyList<PortalEvent> events,
        IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<ScheduleBlock> blocks)
    {
        var results = new List<PortalMatch>();
        foreach (var e in events)
        {
            if (e.IsTimed)
            {
                var sameTitle = blocks.FirstOrDefault(b => PlannerTools.SplitPlace(b.Title).Title is var bare
                    && (SameTitle(bare, PlannerTools.SplitPlace(e.StoredTitle).Title) || SameTitle(bare, e.Title)));
                if (sameTitle is null)
                {
                    results.Add(new PortalMatch(e, PortalChange.New));
                    continue;
                }

                var sameTime = string.Equals(sameTitle.Date, e.Date, StringComparison.Ordinal)
                               && string.Equals(sameTitle.Start, e.Start, StringComparison.Ordinal)
                               && string.Equals(sameTitle.End ?? string.Empty, e.End ?? string.Empty, StringComparison.Ordinal);

                results.Add(sameTime
                    ? new PortalMatch(e, PortalChange.Unchanged, Block: sameTitle)
                    : new PortalMatch(e, PortalChange.TimeChanged, Block: sameTitle,
                        OldWhen: $"{sameTitle.Date} {sameTitle.Start}-{sameTitle.End}"));
                continue;
            }

            var same = tasks.FirstOrDefault(t => SameTitle(t.Title, e.StoredTitle) || SameTitle(t.Title, e.Title));
            if (same is null)
            {
                results.Add(new PortalMatch(e, PortalChange.New));
                continue;
            }

            var dueSame = string.Equals(same.Due ?? string.Empty, e.Due ?? string.Empty, StringComparison.Ordinal);
            results.Add(dueSame
                ? new PortalMatch(e, PortalChange.Unchanged, Task: same)
                : new PortalMatch(e, PortalChange.TimeChanged, Task: same, OldWhen: same.Due ?? PromptLanguage.L("（无）", "(none)")));
        }

        return results;
    }

    /// <summary>
    /// Events the database still lists but the portal did not report this time. Used for the
    /// "gone from the portal" card; an event with no link is not reported (never proposed).
    /// </summary>
    public static IReadOnlyList<PortalMatch> Gone(
        IReadOnlyList<PortalEvent> reported, IReadOnlyList<PortalEvent> previouslyKnown)
    {
        var seen = reported.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        return previouslyKnown
            .Where(e => !seen.Contains(e.Key))
            .Select(e => new PortalMatch(e, PortalChange.Gone))
            .ToList();
    }

    /// <summary>
    /// Identity for matching: case, punctuation and spacing do not matter; "Lab 5 Submission" and
    /// "lab 5 submission" are the same thing, while "Lab 5" and "Lab 6" are not.
    /// </summary>
    public static string Normalize(string? text)
    {
        var spaced = Regex.Replace(text ?? string.Empty, @"[\s\u3000]+", " ");
        var cleaned = Regex.Replace(spaced, @"[^\p{L}\p{Nd}]+", " ");
        return Regex.Replace(cleaned, @"\s+", " ").Trim().ToLowerInvariant();
    }

    private static bool SameTitle(string? a, string? b) =>
        Normalize(a).Length > 0 && Normalize(a) == Normalize(b);
}
