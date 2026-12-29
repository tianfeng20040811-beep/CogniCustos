using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The one way a time is written (design 12, R12 and the table in 3.5): 24-hour clock, "15:00–17:00", 全天 / All day,
/// today / tomorrow / yesterday, else the tasks page's day format. Data sources hand over records; the sentences are made here.
/// </summary>
public static class WhenText
{
    /// <summary>今天 / 明天 / 昨天, or "12月14日 周一" / "Mon 14 Dec".</summary>
    public static string Day(DateTime day, DateTime today)
    {
        var d = day.Date;
        var t = today.Date;
        if (d == t) return Localizer.Get("Reminder.Today");
        if (d == t.AddDays(1)) return Localizer.Get("Reminder.Tomorrow");
        if (d == t.AddDays(-1)) return Localizer.Get("Reminder.Yesterday");
        return d.ToString(Localizer.Get("Tasks.DateFormat"), CultureInfo.GetCultureInfo(Localizer.Current));
    }

    /// <summary>Design 12, F16: a date on its own, the tasks page's way: "12月9日 周三" / "Wed 9 Dec".</summary>
    public static string Date(DateTime day) =>
        // without the language files (the command-line checks) the key is missing: a plain "12/9 Wed"
        Localizer.HasKey("Tasks.DateFormat")
            ? day.Date.ToString(Localizer.Get("Tasks.DateFormat"), CultureInfo.GetCultureInfo(Localizer.Current))
            : day.Date.ToString("M/d ddd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Design 25, S4 (R11): when something happened, in a list (mail time, read time, added, recorded), without a weekday:
    /// "12月18日" / "18 Dec"; a day not this year and not within the next 180 days with its year: "2027年1月5日" / "5 Jan 2027".
    /// </summary>
    public static string StampDay(DateTime day, DateTime today) =>
        day.ToString(Format(WithYear(day, today) ? "When.StampYear" : "When.StampDay"), Months);

    /// <summary>Design 25, S4 (R11): "12月18日 14:05" / "18 Dec, 14:05"; with its year "2027年8月1日 14:05" / "1 Aug 2027, 14:05".</summary>
    public static string Stamp(DateTime at, DateTime today) => WithYear(at, today)
        ? StampDay(at, today) + (Localizer.Current == Localizer.Chinese ? " " : ", ") + at.ToString("HH:mm", CultureInfo.InvariantCulture)
        : at.ToString(Format("When.Stamp"), Months);

    /// <summary>Design 25, S9 (C11): a day of the month with its month and no year: "1月1日" / "1 Jan" (the study plan's grid).</summary>
    public static string MonthDay(DateTime day) => day.ToString(Format("When.StampDay"), Months);

    /// <summary>R10 (C11): a day and a clock time the tasks page's way: "12月18日 周五 15:00" / "Fri 18 Dec, 15:00"; the day alone without one.</summary>
    public static string DateAndTime(DateTime day, string? clock) => string.IsNullOrWhiteSpace(clock)
        ? Date(day)
        : Localizer.HasKey("Reminder.When.Block") ? string.Format(Localizer.Get("Reminder.When.Block"), Date(day), clock.Trim()) : Date(day) + " " + clock.Trim();

    /// <summary>R10 (C11): a block on its own: "12月18日 周五 19:00–20:00" / "Fri 18 Dec, 19:00–20:00"; 全天 / All day without times.</summary>
    public static string Block(DateTime day, string? start, string? end)
    {
        if (string.IsNullOrWhiteSpace(start) && string.IsNullOrWhiteSpace(end))
            return DateAndTime(day, Localizer.HasKey("Calendar.AllDay") ? Localizer.Get("Calendar.AllDay") : null);
        var range = TimeSpan.TryParse(start, CultureInfo.InvariantCulture, out var s) && TimeSpan.TryParse(end, CultureInfo.InvariantCulture, out var e)
            ? StudyPlanText.TimeRange(s, e)
            : $"{start}–{end}".Trim('–');
        return DateAndTime(day, range);
    }

    // design 49, 5-2 R5: month names in Malay ("Dis", "Ogos"); the other two languages keep the plain forms they had
    private static CultureInfo Months => Localizer.Current == Localizer.Malay ? CultureInfo.GetCultureInfo("ms-MY") : CultureInfo.InvariantCulture;

    // R11: the year is written when the day is not this year and not within the next 180 days
    private static bool WithYear(DateTime day, DateTime today) =>
        day.Year != today.Year && !(day.Date > today.Date && day.Date <= today.Date.AddDays(180));

    // design 25, section 5 (C11): When.Stamp, When.StampDay, When.StampYear; without the language files (the command-line
    // checks) the same forms are written here
    private static string Format(string key) => Localizer.HasKey(key) ? Localizer.Get(key)
        : Localizer.Current == Localizer.Chinese
            ? key switch { "When.Stamp" => "M月d日 HH:mm", "When.StampYear" => "yyyy年M月d日", _ => "M月d日" }
            : key switch { "When.Stamp" => "d MMM, HH:mm", "When.StampYear" => "d MMM yyyy", _ => "d MMM" };

    /// <summary>"15:00–17:00", "15:00" without a usable end, 全天, or the stored text when it cannot be read.</summary>
    public static string Range(TimeSpan? start, TimeSpan? end, bool allDay, string rawTime = "")
    {
        if (allDay) return Localizer.Get("Calendar.AllDay");
        if (start is not { } s) return rawTime;
        return end is { } e ? StudyPlanText.TimeRange(s, e) : StudyPlanText.Clock(s);
    }

    /// <summary>Under a day already (the calendar's day list): "15:00–17:00", 全天, 截止, 截止 23:59.</summary>
    public static string InDay(CalendarItemView item) =>
        item.IsDeadline ? Due(item.Start) : Range(item.Start, item.End, item.AllDay, item.RawTime);

    /// <summary>The 7-day strip: "15:00", 全天, 截止, 截止 23:59.</summary>
    public static string Short(CalendarItemView item) =>
        item.IsDeadline ? Due(item.Start)
        : item.AllDay ? Localizer.Get("Calendar.AllDay")
        : item.Start is { } s ? StudyPlanText.Clock(s) : item.RawTime;

    private static string Due(TimeSpan? at) =>
        at is { } t ? string.Format(Localizer.Get("When.Due.Time"), StudyPlanText.Clock(t)) : Localizer.Get("When.Due");

    /// <summary>On its own (a card, the reminder list): "今天 15:00–17:00", "今天 · 全天", "截止：明天 23:59", "截止：12月7日 周一 · 逾期 3 天".</summary>
    public static string Standalone(ReminderNotice notice, DateTime today)
    {
        var day = Day(notice.At.Date, today);
        var timed = notice.Timed ?? notice.At.TimeOfDay != TimeSpan.Zero;
        if (notice.Kind == ReminderCard.TaskKind)
        {
            var at = timed ? day + " " + StudyPlanText.Clock(notice.At.TimeOfDay) : day;
            var line = string.Format(Localizer.Get("Reminder.When.Task"), at);
            var overdue = notice.OverdueDays > 0 ? notice.OverdueDays : 0;
            return overdue >= 2 ? string.Format(Localizer.Get("Reminder.When.Overdue"), line, overdue) : line;
        }

        if (notice.Phase == "allday-today" || notice.Timed == false)
            return string.Format(Localizer.Get("Reminder.When.AllDay"), day, Localizer.Get("Calendar.AllDay"));
        var span = notice.End is { } end
            ? StudyPlanText.TimeRange(notice.At.TimeOfDay, end.TimeOfDay)
            : StudyPlanText.Clock(notice.At.TimeOfDay);
        return string.Format(Localizer.Get("Reminder.When.Block"), day, span);
    }
}
