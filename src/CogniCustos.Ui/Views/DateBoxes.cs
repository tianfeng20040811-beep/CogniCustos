using Avalonia.Controls;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>The date boxes of the timetable's and the course plan's panel take what the calendar's take ("28/12", "12月28日", "28 Dec"); what is no date leaves the box as it was.</summary>
internal static class DateBoxes
{
    internal static void Read(object? sender, CalendarDatePickerDateValidationErrorEventArgs e)
    {
        if (sender is CalendarDatePicker box && DateWords.Read(e.Text, DateTime.Today) is { } day) box.SelectedDate = day;
    }
}
