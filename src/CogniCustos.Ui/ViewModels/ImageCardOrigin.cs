using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 07, F12 (R19-R21): the lines a pending entry from a picture shows about its date (<see cref="CardOrigin"/>).</summary>
public static class ImageCautions
{
    private static string Day(DateTime day) => WhenText.Date(day); // design 12, F16

    /// <summary>The caution lines in their order (6.4): the basis or "you changed it", the year, month/day, the end time, am/pm.</summary>
    public static IReadOnlyList<string> Of(CardOrigin? origin)
    {
        if (origin is null) return [];
        // C17 (design 40, section 10): a task typed in the chat: where its due date came from, when it has one; nothing else
        if (origin.Kind == "typed") return origin.Words.Length > 0 ? [string.Format(Localizer.Get("Inbox.Caution.Said"), origin.Words)] : [];
        var lines = new List<string>();
        if (origin.Edited)
        {
            // review T9: pasted text is not a picture
            // design 55, R17: an item from a mail's file was not pasted (window pass 12-17)
            lines.Add(Localizer.Get(origin.FileName.Length > 0 ? "Inbox.Caution.Edited.File"
                : origin.Kind == "text" ? "Inbox.Caution.Edited.Text" : "Inbox.Caution.Edited"));
            return lines;
        }

        // #19: pasted text has its own words; "as you said" names the student's date
        var k = origin.Kind == "text" ? ".Text" : string.Empty;
        lines.Add(origin.Basis switch
        {
            "said" => string.Format(Localizer.Get("Inbox.Caution.Said"), origin.Words),
            "today" => string.Format(Localizer.Get("Inbox.Caution.Today" + k), origin.Words, Day(origin.Anchor), Day(origin.Date)),
            // design 48, 4-9: a word counted from the day its message was sent: the message's own date, the student's answer, or today for a pasted picture
            "row" => string.Format(Localizer.Get("Inbox.Caution.SentRow"), origin.Words, Day(origin.Anchor), Day(origin.Date)),
            "told" => string.Format(Localizer.Get("Inbox.Caution.SentTold"), origin.Words, Day(origin.Anchor), Day(origin.Date)),
            "pasted" => string.Format(Localizer.Get("Inbox.Caution.SentPasted"), origin.Words, Day(origin.Anchor), Day(origin.Date)),
            _ => string.Format(Localizer.Get("Inbox.Caution.Written" + k), origin.Words),
        });
        // real window 12-10: "按图里写的 2026 年算" when the year is written elsewhere in it; "没写年份" only when it is nowhere
        if (origin.YearAssumed) lines.Add(string.Format(Localizer.Get((origin.YearInImage ? "Inbox.Caution.YearShown" : "Inbox.Caution.Year") + k), origin.Date.Year));
        if (origin.SlashAmbiguous) lines.Add(string.Format(Localizer.Get("Inbox.Caution.MonthDay"), origin.Words));
        if (origin.EndAssumed) lines.Add(Localizer.Get("Inbox.Caution.EndAssumed" + k));
        // design 40, R11 (C03): the end said on the next day; the calendar keeps one day per entry, so the card ends at 23:59
        if (origin.EndNextDay is { Length: > 0 } nextDay) lines.Add(string.Format(Localizer.Get("Inbox.Caution.NextDay"), nextDay));
        // C06 ruling 4 (Fable 12-17): 都加 takes a 1:00 to 6:59 with no am or pm as afternoon; the card says so, not "literally"
        if (origin.AmPmUnclear)
            lines.Add(string.Format(Localizer.Get((string.CompareOrdinal(origin.Start, "12:00") >= 0 ? "Inbox.Caution.AmPmAfternoon" : "Inbox.Caution.AmPm") + k),
                origin.Words, origin.Start));
        return lines;
    }
}
