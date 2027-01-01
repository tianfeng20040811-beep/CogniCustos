using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One thing the calendar shows on a day, as the UI sees it (design 12, 6.3): a calendar entry or an open
/// task's deadline. The UI does not reference Core, so this is its own record.
/// </summary>
/// <param name="Ref">"entry:12" or "deadline:7".</param>
/// <param name="Start">An entry's start, or a deadline's clock time; null without one.</param>
/// <param name="End">An entry's end when it reads and is later than the start.</param>
/// <param name="RawTime">An entry whose time cannot be read: the stored "start–end".</param>
/// <param name="PairedRef">A timed entry that is one thing with a task of the same name: that task's Ref.</param>
/// <param name="Place">Design 48, 4-10: an entry's place, in its own field; null without one.</param>
/// <param name="Category">Design 48, 4-4 R9: "exam", "class", "deadline", "study"; null when not said.</param>
public sealed record CalendarItemView(
    string Ref, string Kind, DateTime Day, TimeSpan? Start, TimeSpan? End, string Title,
    bool AllDay = false, string RawTime = "", string? PairedRef = null, bool Waiting = false, string? ProposalId = null,
    LinkView? Link = null, string? Place = null, string? Category = null)
{
    public const string Entry = "entry", Deadline = "deadline";

    public bool IsDeadline => Kind == Deadline;

    /// <summary>An exam, a test or a quiz, by its kind or by its name: the source says so, for the line of the week.</summary>
    public bool IsExam { get; init; }

    /// <summary>The number after the colon: the entry's or the task's id.</summary>
    public string Id => Ref[(Ref.IndexOf(':') + 1)..];

    /// <summary>
    /// Design 31, R13: what this entry overlaps on its day (a timed entry, or one waiting in To confirm); empty for everything else
    /// and when the source does not say.
    /// </summary>
    public IReadOnlyList<ClashInfo> Clashes { get; init; } = [];

    /// <summary>Design 58: it is marked. A deadline never is, whatever the source says.</summary>
    public bool HasClash => !IsDeadline && Clashes.Count > 0;

    /// <summary>An entry from a source that only knows entries; its times are read like 6.2 step 1.</summary>
    public static CalendarItemView FromEntry(CalendarEntry entry)
    {
        var allDay = string.IsNullOrWhiteSpace(entry.Start) && string.IsNullOrWhiteSpace(entry.End);
        var start = ReadClock(entry.Start);
        var end = ReadClock(entry.End);
        if (allDay) return new CalendarItemView(Entry + ":" + entry.Id, Entry, entry.Date.Date, null, null, entry.Title, AllDay: true, Link: entry.Link,
            Place: entry.Place, Category: entry.Category);
        if (start is null)
            return new CalendarItemView(Entry + ":" + entry.Id, Entry, entry.Date.Date, null, null, entry.Title, RawTime: $"{entry.Start}–{entry.End}",
                Link: entry.Link, Place: entry.Place, Category: entry.Category);
        return new CalendarItemView(Entry + ":" + entry.Id, Entry, entry.Date.Date, start, end is { } e && e > start ? e : null, entry.Title,
            Link: entry.Link, Place: entry.Place, Category: entry.Category);
    }

    /// <summary>"9:00" or "09:00", below 24:00.</summary>
    public static TimeSpan? ReadClock(string? text) =>
        // a Chinese keyboard types "１５：００" (12-23): the wide digits and colon are the same time
        TimeSpan.TryParseExact(text?.Normalize(System.Text.NormalizationForm.FormKC).Trim(), [@"h\:mm", @"hh\:mm"], CultureInfo.InvariantCulture, out var t) && t < TimeSpan.FromHours(24) ? t : null;

    /// <summary>R4: deadlines (date only first, then by time), all-day entries, timed entries, unclear entries.</summary>
    public static IReadOnlyList<CalendarItemView> Ordered(IEnumerable<CalendarItemView> items) =>
        items.OrderBy(i => i.Day).ThenBy(Rank).ThenBy(i => i.Start ?? TimeSpan.Zero)
            .ThenBy(i => i.Title, StringComparer.Ordinal).ThenBy(i => i.Ref, StringComparer.Ordinal).ToList();

    private static int Rank(CalendarItemView i) =>
        i.IsDeadline ? (i.Start is null ? 0 : 1) : i.AllDay ? 2 : i.Start is not null ? 3 : 4;
}

/// <summary>A small strip in a month cell: an entry, or a deadline drawn red.</summary>
public sealed record DayChip(string Title, bool IsDeadline, bool IsWaiting)
{
    /// <summary>Design 58: the entry shares its time with another (amber and bold); its hover then says the time and with what.</summary>
    public bool IsClash => ClashTip is not null;

    public string? ClashTip { get; init; }

    /// <summary>The hover text: the name, or "截止 · 名字" for a deadline.</summary>
    public string Tip => ClashTip is { } clash ? clash : IsWaiting ? string.Format(Localizer.Get("Calendar.Chip.Waiting"), Title)
        : IsDeadline ? string.Format(Localizer.Get("Calendar.Chip.Deadline"), Title) : Title;

    /// <summary>Design 12, F13: a waiting chip says so on its face too ("待确认 · 名字").</summary>
    public string Shown => IsWaiting ? string.Format(Localizer.Get("Calendar.Chip.Waiting"), Title) : Title;
}
