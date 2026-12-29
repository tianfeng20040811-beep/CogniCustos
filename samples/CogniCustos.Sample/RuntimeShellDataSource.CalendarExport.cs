using System.Globalization;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 49, 6.4 through the data source the window uses: reads the calendar and the tasks once; the rules (what goes in,
/// the format, the fixed UID) are Core's <see cref="IcsWriter"/>. The data folder's mark is made only for a real export, not
/// for the counts.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    public CalendarExport? ExportCalendar(DateOnly today, int? days, bool withLinks, bool countOnly = false)
    {
        var last = IcsWriter.LastDay(today, days);
        var blocks = _rt.Schedule.ListRangeAsync(today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).GetAwaiter().GetResult();
        var tasks = _rt.Tasks.ListAsync().GetAwaiter().GetResult();
        var items = CogniCustos.Core.CalendarItems.Build(tasks, blocks, today, last);
        var deadlines = items.Count(i => i.Kind == CalendarItem.Deadline);
        var english = !CogniCustos.Ui.Localization.Localizer.Current.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        var text = countOnly ? string.Empty
            : IcsWriter.Write(tasks, blocks, today, last, IcsWriter.FolderId(_rt.Root), DateTimeOffset.Now, TimeZoneInfo.Local, english, withLinks);
        return new CalendarExport(text, items.Count - deadlines, deadlines, IcsWriter.FileName(today));
    }
}
