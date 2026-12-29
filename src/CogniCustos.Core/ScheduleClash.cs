using System.Globalization;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 31, R1: one timed entry that shares at least one minute with the time being checked.</summary>
/// <param name="Ref">"entry:12" for the calendar, "waiting:{proposal id}" for To confirm.</param>
/// <param name="Title">The title without its place (R6); empty stays empty, <see cref="ScheduleClash.Name"/> writes it.</param>
/// <param name="End">Null when the entry has no end later than its start (R4).</param>
/// <param name="Waiting">True for a change still waiting in To confirm.</param>
public sealed record ClashHit(string Ref, string Title, TimeOnly Start, TimeOnly? End, bool Waiting);

/// <summary>
/// Design 31 part A (R1–R7): which timed entries on the same day overlap a time. It only says so: nothing here
/// stops, moves or writes anything, nothing is stored, and no model is asked. The sentences match the interface's
/// <c>Clash.*</c> texts word for word (design 31, section 4).
/// </summary>
public static class ScheduleClash
{
    /// <summary>The longest list a card or a reply names; the rest is one <see cref="More"/> sentence (R8).</summary>
    public const int Shown = 2;

    /// <summary>
    /// R1–R6. <paramref name="items"/> is <see cref="CalendarItems.Build"/> for the day and <paramref name="waiting"/>
    /// <see cref="CalendarWaiting.Items"/> for it, the study-plan draft already left out by the caller. An entry whose
    /// <paramref name="exceptRef"/> is its own ref ("entry:12", "waiting:{id}") is not counted. No start: nothing.
    /// </summary>
    public static IReadOnlyList<ClashHit> Find(DateOnly day, TimeOnly? start, TimeOnly? end,
        IEnumerable<CalendarItem> items, IEnumerable<WaitingItem> waiting, string? exceptRef = null)
    {
        if (start is not { } from) return [];
        var span = Span(from, end);
        var calendar = new List<ClashHit>();
        foreach (var item in items)
        {
            // R2: timed entries only; all-day ones, unreadable clock times, deadlines (with or without a time) and tasks do not count
            if (item.Day != day || item.Kind != CalendarItem.Entry || item.Clock != CalendarItem.Timed || item.Start is not { } s) continue;
            if (string.Equals(item.Ref, exceptRef, StringComparison.Ordinal)) continue;
            if (Overlap(span, Span(s, item.End))) calendar.Add(new ClashHit(item.Ref, Bare(item.Title), s, Usable(s, item.End), false));
        }

        var held = new List<ClashHit>();
        foreach (var w in waiting)
        {
            // a waiting task is a deadline, not a time taken up
            if (w.Day != day || w.Kind != "block" || w.Start is not { } s) continue;
            var reference = $"{CalendarWaiting.Kind}:{w.ProposalId}";
            if (string.Equals(reference, exceptRef, StringComparison.Ordinal)) continue;
            if (Overlap(span, Span(s, w.End))) held.Add(new ClashHit(reference, Bare(w.Title), s, Usable(s, w.End), true));
        }

        // R6: the calendar's first, then the waiting ones; each by start, title, ref
        return [.. Ordered(calendar), .. Ordered(held)];
    }

    /// <summary>
    /// R9: the days the calendar is read for, once: the earliest to the latest waiting entry that has a start; null when none has.
    /// </summary>
    public static (DateOnly From, DateOnly To)? Days(IEnumerable<WaitingItem> waiting)
    {
        var days = waiting.Where(Timed).Select(w => w.Day).ToList();
        return days.Count == 0 ? null : (days.Min(), days.Max());
    }

    /// <summary>
    /// R8, R9: the hits of each of <paramref name="asked"/> that the calendar reads as an entry with a start (one entry, or a mail's
    /// task with its entry), each against the calendar and the other waiting entries of its day, never itself. <paramref name="all"/>
    /// is everything waiting but the study-plan draft; <paramref name="tasks"/> and <paramref name="blocks"/> are read once by the
    /// caller for <see cref="Days"/>. A waiting task, or an entry without a start, has no entry here.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<ClashHit>> ForWaiting(IEnumerable<WaitingItem> asked, IReadOnlyList<WaitingItem> all,
        IEnumerable<TaskItem> tasks, IEnumerable<ScheduleBlock> blocks)
    {
        var result = new Dictionary<string, IReadOnlyList<ClashHit>>(StringComparer.Ordinal);
        var timed = asked.Where(Timed).ToList();
        if (Days(timed) is not { } days) return result;
        var items = CalendarItems.Build(tasks, blocks, days.From, days.To);
        foreach (var w in timed)
            result[w.ProposalId] = Find(w.Day, w.Start, w.End, items.Where(i => i.Day == w.Day), all.Where(x => x.Day == w.Day),
                $"{CalendarWaiting.Kind}:{w.ProposalId}");
        return result;
    }

    /// <summary>
    /// R13: what each timed calendar entry and each waiting entry with a start overlaps on its own day, never itself, by its ref
    /// ("entry:12", "waiting:{proposal id}"); only the ones that overlap something are in it. Deadlines, all-day entries, clock
    /// times that cannot be read and waiting tasks never are (R2). <paramref name="items"/> and <paramref name="waiting"/> may
    /// cover several days, as the calendar reads a month; <paramref name="waiting"/> is without the study plan's draft (R1).
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<ClashHit>> ForDays(IReadOnlyList<CalendarItem> items, IReadOnlyList<WaitingItem> waiting)
    {
        var result = new Dictionary<string, IReadOnlyList<ClashHit>>(StringComparer.Ordinal);
        var itemsOf = items.ToLookup(i => i.Day);
        var waitingOf = waiting.ToLookup(w => w.Day);
        foreach (var item in items)
        {
            if (item.Kind != CalendarItem.Entry || item.Clock != CalendarItem.Timed || item.Start is not { } start) continue;
            if (Find(item.Day, start, item.End, itemsOf[item.Day], waitingOf[item.Day], item.Ref) is { Count: > 0 } hits) result[item.Ref] = hits;
        }

        foreach (var w in waiting.Where(Timed))
        {
            var reference = $"{CalendarWaiting.Kind}:{w.ProposalId}";
            if (Find(w.Day, w.Start, w.End, itemsOf[w.Day], waitingOf[w.Day], reference) is { Count: > 0 } hits) result[reference] = hits;
        }

        return result;
    }

    /// <summary>R7: "14:00–15:30", or "14:00" without an end.</summary>
    public static string Time(ClashHit hit) =>
        hit.End is { } end ? $"{Clock(hit.Start)}–{Clock(end)}" : Clock(hit.Start);

    /// <summary>
    /// R6: the title, or <c>Clash.Untitled</c> when it is empty. Fable 12-19 (pending list line 1294): the program's words around
    /// a stored title in the language of this line.
    /// </summary>
    public static string Name(ClashHit hit) =>
        hit.Title.Trim().Length > 0 ? StoredTitles.Show(hit.Title.Trim(), PromptLanguage.AnswerCode == "en") : PromptLanguage.A("（没有标题）", "(untitled)");

    /// <summary><c>Clash.Line</c> or <c>Clash.Line.Waiting</c> for one hit.</summary>
    public static string Line(ClashHit hit) => hit.Waiting
        ? PromptLanguage.A($"和待确认里的「{Name(hit)}」（{Time(hit)}）时间重叠。",
            $"Overlaps with \"{Name(hit)}\" ({Time(hit)}), which is still waiting to be confirmed.",
            $"Bertindih dengan \"{Name(hit)}\" ({Time(hit)}), yang masih menunggu untuk disahkan.")
        : PromptLanguage.A($"和「{Name(hit)}」（{Time(hit)}）时间重叠。", $"Overlaps with \"{Name(hit)}\" ({Time(hit)}).", $"Bertindih dengan \"{Name(hit)}\" ({Time(hit)}).");

    /// <summary><c>Clash.More</c>.</summary>
    public static string More(int n) => PromptLanguage.A($"另有 {n} 条。", $"And {n} more.", $"Dan {n} lagi.");

    /// <summary>R8: the first two hits, then one <see cref="More"/> sentence for the rest; nothing when there is no hit.</summary>
    public static IReadOnlyList<string> Lines(IReadOnlyList<ClashHit> hits)
    {
        var lines = hits.Take(Shown).Select(Line).ToList();
        if (hits.Count > Shown) lines.Add(More(hits.Count - Shown));
        return lines;
    }

    /// <summary>
    /// R12 (ruling 2 in section 11): the one line a reply carries after the program's sentence about what it staged.
    /// One proposal staged: the same words as its card. Several: <c>Clash.Reply.Several</c> with how many of them
    /// overlap something. Null when none does.
    /// </summary>
    public static string? ReplyLine(IReadOnlyList<IReadOnlyList<ClashHit>> perProposal)
    {
        var overlapping = perProposal.Where(h => h.Count > 0).ToList();
        if (overlapping.Count == 0) return null;
        if (perProposal.Count == 1) return string.Join(PromptLanguage.A("", " "), Lines(overlapping[0]));
        return PromptLanguage.A($"其中 {overlapping.Count} 条和别的安排时间重叠，卡片上写了是哪一条。",
            $"Time overlaps were found for {overlapping.Count} of them; each card says which.",
            $"Pertindihan masa ditemui pada {overlapping.Count} daripadanya; setiap kad menyatakan entri yang bertindih.");
    }

    // R3, R4: minutes of the day as whole numbers (adding a minute to a TimeOnly would wrap to midnight); no usable end is one minute
    private static (int From, int To) Span(TimeOnly start, TimeOnly? end)
    {
        var from = Minute(start);
        return (from, end is { } e && Minute(e) > from ? Minute(e) : from + 1);
    }

    private static bool Overlap((int From, int To) a, (int From, int To) b) => a.From < b.To && b.From < a.To;

    private static bool Timed(WaitingItem w) => w.Kind == "block" && w.Start is not null;

    private static int Minute(TimeOnly t) => t.Hour * 60 + t.Minute;

    private static TimeOnly? Usable(TimeOnly start, TimeOnly? end) => end is { } e && Minute(e) > Minute(start) ? e : null;

    private static string Bare(string title) => PlannerTools.SplitPlace(title).Title.Trim();

    private static string Clock(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static IEnumerable<ClashHit> Ordered(IEnumerable<ClashHit> hits) =>
        hits.OrderBy(h => Minute(h.Start)).ThenBy(h => h.Title, StringComparer.Ordinal).ThenBy(h => h.Ref, StringComparer.Ordinal);
}
