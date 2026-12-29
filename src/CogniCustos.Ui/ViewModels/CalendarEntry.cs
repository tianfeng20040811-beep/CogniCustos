namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One block on the calendar as the UI sees it. Times are local "HH:mm", the same format
/// the schedule store uses, so nothing is converted on the way in or out.
/// </summary>
/// <param name="Link">Design 26: the class link, worked out by the data source; null without one.</param>
/// <param name="Place">Design 48, 4-10: where it is, in its own field; null without one.</param>
/// <param name="Category">Design 48, 4-4 R9: "exam", "class", "deadline", "study"; null when not said.</param>
public sealed record CalendarEntry(string Id, DateTime Date, string Start, string End, string Title, LinkView? Link = null, string? Place = null,
    string? Category = null);
