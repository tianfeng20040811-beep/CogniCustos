using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 58: how full one day is, worked out from the rows the calendar shows for it, so its number is the number of rows the
/// student can count. It only says so: nothing is stopped, moved or suggested, and nothing is stored.
/// </summary>
/// <param name="Things">Every row: entries, whole-day entries and deadlines.</param>
/// <param name="Minutes">The time the entries with a start and an end take; a minute two of them share counts once.</param>
public sealed record DayLoad(int Things, int Minutes)
{
    /// <summary>Design 58, R6: full from this many rows, or from this much time. The two numbers are only here.</summary>
    public const int FullThings = 6, FullMinutes = 8 * 60;

    public bool ManyThings => Things >= FullThings;

    public bool LongHours => Minutes >= FullMinutes;

    public bool Full => ManyThings || LongHours;

    /// <param name="rows">One day's rows.</param>
    /// <param name="start">One more entry that is not in <paramref name="rows"/> yet (the form's): its start and end.</param>
    public static DayLoad Of(IEnumerable<CalendarItemView> rows, TimeSpan? start = null, TimeSpan? end = null)
    {
        var all = rows.ToList();
        var times = all.Where(r => !r.IsDeadline && r.Start is not null && r.End > r.Start)
            .Select(r => (From: (int)r.Start!.Value.TotalMinutes, To: (int)r.End!.Value.TotalMinutes)).ToList();
        if (start is { } s && end is { } e && e > s) times.Add(((int)s.TotalMinutes, (int)e.TotalMinutes));

        int minutes = 0, reached = 0;
        foreach (var (from, to) in times.OrderBy(t => t.From))
        {
            if (to <= reached) continue;
            minutes += to - Math.Max(from, reached);
            reached = to;
        }

        return new DayLoad(all.Count + (start is null ? 0 : 1), minutes);
    }

    /// <summary>"排得较满：7 件，共 8 小时 30 分。", naming only what makes it full; null when it is not.</summary>
    public string? Sentence(string key = "Day.Full")
    {
        if (!Full) return null;
        var why = new List<string>();
        if (ManyThings) why.Add(string.Format(CultureInfo.InvariantCulture, Localizer.Get("Day.Full.Things"), Things));
        if (LongHours)
            why.Add(Minutes % 60 == 0
                ? string.Format(CultureInfo.InvariantCulture, Localizer.Get("Day.Full.Hours"), Minutes / 60)
                : string.Format(CultureInfo.InvariantCulture, Localizer.Get("Day.Full.HoursMinutes"), Minutes / 60, Minutes % 60));
        return string.Format(Localizer.Get(key), string.Join(Localizer.Get("Day.Full.Join"), why));
    }
}

/// <summary>
/// Design 58: what a day of the calendar says about itself. An overlap belongs to the entries that share the time and is drawn on
/// them; a full day belongs to the day and is drawn beside its date. A day that is over says neither.
/// </summary>
public sealed class DayMarks
{
    /// <summary>The hover names this many overlapping entries; the rest is one "另有 N 条。".</summary>
    private const int Named = 4;

    private readonly IReadOnlyList<CalendarItemView> _over;
    private readonly DayLoad _load;

    /// <param name="rows">Every row of the day, waiting ones included.</param>
    /// <param name="shown">How many of them the cell draws, from the first.</param>
    public DayMarks(DateTime day, IReadOnlyList<CalendarItemView> rows, DateTime today, int shown = int.MaxValue)
    {
        var live = day.Date >= today.Date;
        _over = live ? rows.Where(r => r.HasClash).ToList() : [];
        _load = live ? DayLoad.Of(rows.Where(r => !r.Waiting)) : new DayLoad(0, 0);
        Hidden = live && rows.Skip(shown).Any(r => r.HasClash) && !rows.Take(shown).Any(r => r.HasClash);
    }

    public bool HasClash => _over.Count > 0;

    /// <summary>There is an overlap and none of the entries drawn in the cell carries it.</summary>
    public bool Hidden { get; }

    /// <summary>One word at most beside the date: the overlap no chip shows, or else that the day is full.</summary>
    public string Word => WordWhen(Hidden);

    /// <summary>The same in a narrow month, where no entry is drawn: any overlap.</summary>
    public string NarrowWord => WordWhen(HasClash);

    private string WordWhen(bool clash) =>
        clash ? Localizer.Get("Day.Mark.Clash") : _load.Full ? Localizer.Get("Day.Mark.Full") : string.Empty;

    /// <summary>The line at the top of the day's list: "有 2 件时间重叠。排得较满：共 9 小时。".</summary>
    public string Note => string.Join(Localizer.Current == Localizer.Chinese ? "" : " ", Sentences());

    /// <summary>The hover on the day: the overlapping entries by time, then that the day is full; null when there is nothing to say.</summary>
    public string? Tip
    {
        get
        {
            var lines = new List<string>();
            if (_over.Count > 0)
            {
                lines.Add(string.Format(Localizer.Get("Day.Clash"), _over.Count));
                lines.AddRange(_over.OrderBy(r => r.Start).Take(Named).Select(Line));
                if (_over.Count > Named) lines.Add(string.Format(Localizer.Get("Clash.More"), _over.Count - Named));
            }

            if (_load.Sentence() is { } full) lines.Add(full);
            return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>The hover on one entry: its time and name, then what it overlaps in the cards' words (two named, then how many more).</summary>
    public static string TipOf(CalendarItemView row) =>
        string.Join(Environment.NewLine, ClashText.Lines(row.Clashes).Prepend(Line(row)));

    private static string Line(CalendarItemView row) =>
        WhenText.InDay(row) + "  " + (row.Waiting ? string.Format(Localizer.Get("Calendar.Chip.Waiting"), row.Title) : row.Title);

    private IEnumerable<string> Sentences()
    {
        if (_over.Count > 0) yield return string.Format(Localizer.Get("Day.Clash"), _over.Count);
        if (_load.Sentence() is { } full) yield return full;
    }
}
