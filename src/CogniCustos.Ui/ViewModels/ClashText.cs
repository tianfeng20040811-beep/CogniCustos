using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 31, section 5: one thing a time overlaps, as a card or a form shows it: its title with the place taken off (R6),
/// its time (R7: "14:00–15:30", or "14:00" with no end) and whether it is still waiting in To confirm.
/// </summary>
public sealed record ClashInfo(string Title, string Time, bool Waiting);

/// <summary>Design 31, section 4: the overlap sentences in the window's language, the first two and then how many more (R8).</summary>
public static class ClashText
{
    /// <summary>R8: at most two are named.</summary>
    public const int Shown = 2;

    public static IReadOnlyList<string> Lines(IReadOnlyList<ClashInfo> clashes)
    {
        var lines = new List<string>();
        foreach (var clash in clashes.Take(Shown))
            lines.Add(string.Format(Localizer.Get(clash.Waiting ? "Clash.Line.Waiting" : "Clash.Line"),
                clash.Title.Length > 0 ? clash.Title : Localizer.Get("Clash.Untitled"), clash.Time));
        if (clashes.Count > Shown) lines.Add(string.Format(Localizer.Get("Clash.More"), clashes.Count - Shown));
        return lines;
    }
}
