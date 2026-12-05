using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One row of the reminder list on the Today page (design 12, R10): the name, and the same time sentence as
/// its card. <see cref="Urgent"/> rows (overdue) are drawn in dark red.
/// </summary>
public sealed record ReminderItem(string Text, bool Urgent = false)
{
    public string When { get; init; } = string.Empty;

    public ReminderNotice? Notice { get; init; }

    /// <summary>Opens its day on the calendar; it does not count as "got it".</summary>
    public RelayCommand? OpenCommand { get; init; }

    public bool HasWhen => When.Length > 0;
}
