namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One block on the calendar as the UI sees it. Times are local "HH:mm", the same format
/// the schedule store uses, so nothing is converted on the way in or out.
/// </summary>
/// <param name="Link">Design 26: the class link, worked out by the data source; null without one.</param>
public sealed record CalendarEntry(string Id, DateTime Date, string Start, string End, string Title, LinkView? Link = null);
