using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 07, F12 (R19-R21): the lines a pending entry from a picture shows about its date (<see cref="CardOrigin"/>).</summary>
public static class ImageCautions
{
    private static string Day(DateTime day) =>
        day.ToString("M/d", CultureInfo.InvariantCulture) + " " + StudyPlanText.Weekday(day);

    /// <summary>The caution lines in their order (6.4): the basis or "you changed it", the year, month/day, the end time, am/pm.</summary>
    public static IReadOnlyList<string> Of(CardOrigin? origin)
    {
        if (origin is null) return [];
        var lines = new List<string>();
        if (origin.Edited)
        {
            lines.Add(Localizer.Get("Inbox.Caution.Edited"));
            return lines;
        }

        lines.Add(origin.Basis == "today"
            ? string.Format(Localizer.Get("Inbox.Caution.Today"), origin.Words, Day(origin.Anchor), Day(origin.Date))
            : string.Format(Localizer.Get("Inbox.Caution.Written"), origin.Words));
        if (origin.YearAssumed) lines.Add(string.Format(Localizer.Get("Inbox.Caution.Year"), origin.Date.Year));
        if (origin.SlashAmbiguous) lines.Add(string.Format(Localizer.Get("Inbox.Caution.MonthDay"), origin.Words));
        if (origin.EndAssumed) lines.Add(Localizer.Get("Inbox.Caution.EndAssumed"));
        if (origin.AmPmUnclear) lines.Add(string.Format(Localizer.Get("Inbox.Caution.AmPm"), origin.Words, origin.Start));
        return lines;
    }
}
