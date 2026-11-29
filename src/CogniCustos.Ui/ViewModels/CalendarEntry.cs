namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One block on the calendar as the UI sees it. Times are local "HH:mm", the same format
/// the schedule store uses, so nothing is converted on the way in or out.
/// </summary>
public sealed record CalendarEntry(string Id, DateTime Date, string Start, string End, string Title);
