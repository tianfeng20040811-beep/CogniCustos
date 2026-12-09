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
