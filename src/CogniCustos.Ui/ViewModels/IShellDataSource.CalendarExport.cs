namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 49, 6.4: what one export of the calendar holds.</summary>
/// <param name="Text">The .ics text, lines ending in CRLF; empty when only the counts were asked for.</param>
/// <param name="Events">Calendar entries in it (confirmed ones only: what waits in To confirm is not on the calendar).</param>
/// <param name="Deadlines">Due days of tasks that are not done yet.</param>
/// <param name="FileName">The name the save box suggests: "cognicustos-2026-12-19.ics".</param>
public sealed record CalendarExport(string Text, int Events, int Deadlines, string FileName)
{
    public int Count => Events + Deadlines;
}

public partial interface IShellDataSource
{
    /// <summary>
    /// Design 49, 6.4 (R1 to R5): the calendar from <paramref name="today"/> for <paramref name="days"/> days, today counting
    /// (every day ahead when null), as the text of an .ics file for a phone. Class links go in only when
    /// <paramref name="withLinks"/>. With <paramref name="countOnly"/> the text is left empty. Null when this source cannot
    /// export; throws when the calendar cannot be read.
    /// </summary>
    CalendarExport? ExportCalendar(DateOnly today, int? days, bool withLinks, bool countOnly = false) => null;
}
