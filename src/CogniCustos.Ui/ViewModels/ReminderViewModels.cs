using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Something that should remind the student now (plan B5, proposal case T9): a calendar block
/// about to start, or a task due soon.
/// </summary>
/// <param name="Key">The same key for the same item at the same time, so one reminder is shown once.</param>
/// <param name="Kind"><see cref="ReminderCard.BlockKind"/> or <see cref="ReminderCard.TaskKind"/>.</param>
/// <param name="At">When the block starts, or when the task is due (local time).</param>
/// <param name="End">When the block ends; null for a task or a block without an end.</param>
public sealed record ReminderNotice(string Key, string Kind, string Title, DateTime At, DateTime? End);

/// <summary>
/// One reminder on screen. It stays until the student dismisses it or opens it: a reminder that
/// went away by itself after a few seconds, like a toast, could be missed.
/// </summary>
public sealed class ReminderCard : ObservableObject
{
    public const string BlockKind = "block";
    public const string TaskKind = "task";

    public ReminderCard(ReminderNotice notice, Action<ReminderCard> dismiss, Action<ReminderCard> open)
    {
        Notice = notice;
        DismissCommand = new RelayCommand(() => dismiss(this));
        OpenCommand = new RelayCommand(() => open(this));
        RefreshText();
    }

    public ReminderNotice Notice { get; }

    public bool IsBlock => Notice.Kind == BlockKind;

    /// <summary>"Starting soon" or "Due soon".</summary>
    public string Heading { get; private set; } = string.Empty;

    /// <summary>"Today 15:00–17:00" for a block, "Due tomorrow" for a task.</summary>
    public string When { get; private set; } = string.Empty;

    /// <summary>Where the card leads: the calendar for a block, Today for a task.</summary>
    public string OpenLabel { get; private set; } = string.Empty;

    public RelayCommand DismissCommand { get; }

    public RelayCommand OpenCommand { get; }

    /// <summary>Worded in the current language; called again after a language switch.</summary>
    public void RefreshText()
    {
        Heading = Localizer.Get(IsBlock ? "Reminder.Block" : "Reminder.Task");
        When = Describe(Notice, DateTime.Today);
        OpenLabel = Localizer.Get(IsBlock ? "Reminder.OpenCalendar" : "Reminder.OpenToday");
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(When));
        OnPropertyChanged(nameof(OpenLabel));
    }

    /// <summary>The day in words (today, tomorrow, yesterday, else MM-dd) with the time.</summary>
    public static string Describe(ReminderNotice notice, DateTime today)
    {
        var day = DayWord(notice.At.Date, today.Date);
        var time = notice.At.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (notice.Kind == BlockKind)
        {
            var span = notice.End is { } end ? time + "–" + end.ToString("HH:mm", CultureInfo.InvariantCulture) : time;
            return string.Format(Localizer.Get("Reminder.When.Block"), day, span);
        }

        // a task due on a date without a time (midnight) shows the day alone
        var at = notice.At.TimeOfDay == TimeSpan.Zero ? day : day + " " + time;
        return string.Format(Localizer.Get("Reminder.When.Task"), at);
    }

    private static string DayWord(DateTime date, DateTime today) =>
        date == today ? Localizer.Get("Reminder.Today")
        : date == today.AddDays(1) ? Localizer.Get("Reminder.Tomorrow")
        : date == today.AddDays(-1) ? Localizer.Get("Reminder.Yesterday")
        : date.ToString("MM-dd", CultureInfo.InvariantCulture);
}
