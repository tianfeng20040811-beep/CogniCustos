using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 31, section 5: the sample's overlaps, worked out from its own calendar and its two waiting items by R2–R6.</summary>
public sealed partial class DemoShellDataSource
{
    public IReadOnlyList<ClashInfo> Clashes(DateTime day, TimeSpan start, TimeSpan end, string? exceptRef = null)
    {
        static int? Minute(string? clock) => CalendarItemView.ReadClock(clock) is { } t ? (int)t.TotalMinutes : null;
        var from = (int)start.TotalMinutes;
        var to = end > start ? (int)end.TotalMinutes : from + 1; // R4: no usable end, one minute
        bool Over(int s, int? e) => s < to && from < (e is { } x && x > s ? x : s + 1);

        var calendar = new List<(int Start, string Ref, ClashInfo Info)>();
        foreach (var entry in CalendarEntriesKept(day, day))
        {
            // R2: timed entries only (an all-day entry or a clock that cannot be read is not counted)
            var reference = $"{CalendarItemView.Entry}:{entry.Id}";
            if (reference == exceptRef || Minute(entry.Start) is not { } s || !Over(s, Minute(entry.End))) continue;
            calendar.Add((s, reference, new ClashInfo(entry.Title, Time(entry.Start, Minute(entry.End) > s ? entry.End : null), false)));
        }

        var held = new List<(int Start, string Ref, ClashInfo Info)>();
        foreach (var id in new[] { "demo-1", "demo-2" })
        {
            var reference = $"waiting:{id}";
            if (reference == exceptRef || _demoDecided.Contains(id) || PendingDraftOf(new CardItem(string.Empty) { Ref = id }) is not { Date: { } date } draft
                || date.Date != day.Date || Minute(draft.Start) is not { } s || !Over(s, Minute(draft.End))) continue;
            held.Add((s, reference, new ClashInfo(draft.Title, Time(draft.Start, Minute(draft.End) > s ? draft.End : null), true)));
        }

        // R6: the calendar's first, then the waiting ones; each by start, title, reference
        IEnumerable<ClashInfo> Ordered(List<(int Start, string Ref, ClashInfo Info)> list) => list
            .OrderBy(c => c.Start).ThenBy(c => c.Info.Title, StringComparer.Ordinal).ThenBy(c => c.Ref, StringComparer.Ordinal).Select(c => c.Info);
        return [.. Ordered(calendar), .. Ordered(held)];
    }

    /// <summary>R7: "14:00–15:30", or "14:00" with no end.</summary>
    private static string Time(string start, string? end)
    {
        static string Clock(string text) => CalendarItemView.ReadClock(text) is { } t ? $"{t.Hours:00}:{t.Minutes:00}" : text;
        return end is null ? Clock(start) : $"{Clock(start)}–{Clock(end)}";
    }

    /// <summary>
    /// Section 5: the assistant's sample item (demo-2) shows one overlap line, fixed, for the interface tests; once it is changed,
    /// what it overlaps is worked out from the sample calendar like any card (R9).
    /// </summary>
    private IReadOnlyList<ClashInfo> SampleClashes(CardItem item, PendingDraft draft) =>
        !_demoEdits.ContainsKey(item.Ref!) ? item.Ref == "demo-2" ? [new ClashInfo(Localizer.Get("Demo.Strip2"), "10:00–11:00", false)] : []
        : draft.Date is { } day && CalendarItemView.ReadClock(draft.Start) is { } start
            ? Clashes(day, start, CalendarItemView.ReadClock(draft.End) ?? start, $"waiting:{item.Ref}")
            : [];
}
