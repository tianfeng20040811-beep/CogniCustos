using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 49, 6.4 through the real data source and the page's view model, on a made-up data folder: the counts of the three
/// choices, a confirmed entry with its place and an open task's deadline in the file, a done task not, the class link only when
/// ticked, the same UIDs each time, the folder's mark made by an export and not by the counts, and the file written whole or
/// not at all.
/// </summary>
internal static partial class SelfCheck
{
    private static bool CalendarExportChecks(string root)
    {
        var problems = new List<string>();
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "ics-export"));
            var source = new RuntimeShellDataSource(runtime);
            var today = DateTime.Today;
            var day = DateOnly.FromDateTime(today);
            int[] Counts() => [.. new int?[] { 30, 90, null }.Select(d => source.ExportCalendar(day, d, false, countOnly: true)?.Count ?? -1)];
            var before = Counts(); // a new data folder starts with a few entries of its own
            source.AddCalendarEntry(today.AddDays(3), "09:00", "10:30", "ABC123 组会（地点：DK 讲堂 A）", "https://abc-uni.webex.com/meet/ics123");
            source.AddCalendarEntry(today.AddDays(60), "14:00", "15:00", "Lab, part 2");
            source.AddCalendarEntry(today.AddDays(200), "", "", "Club fair");
            source.AddTask("Essay draft", today.AddDays(5));
            source.AddTask("Old quiz", today.AddDays(6));
            if (source.Tasks().FirstOrDefault(t => t.Title == "Old quiz") is { } old) source.SetTaskDone(old.Id, true);

            var mark = Path.Combine(runtime.Root, "state", "calendar-export-id.txt");
            var added = Counts().Zip(before, (after, was) => after - was).ToList();
            if (!added.SequenceEqual([2, 3, 4])) problems.Add("counts added " + string.Join("/", added));
            if (File.Exists(mark)) problems.Add("the counts made the folder's mark");

            var plain = source.ExportCalendar(day, 90, false) ?? throw new InvalidOperationException("no export");
            var text = plain.Text.Replace("\r\n ", "");
            var due = Localizer.Current.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "SUMMARY:截止：Essay draft" : "SUMMARY:Due: Essay draft";
            foreach (var want in new[] { "SUMMARY:ABC123 组会\r\n", "LOCATION:DK 讲堂 A\r\n", @"SUMMARY:Lab\, part 2", due })
                if (!text.Contains(want, StringComparison.Ordinal)) problems.Add("missing " + want.Trim());
            foreach (var not in new[] { "webex", "Old quiz", "Club fair" })
                if (text.Contains(not, StringComparison.Ordinal)) problems.Add("should not hold " + not);
            if (plain.FileName != $"cognicustos-{today:yyyy-MM-dd}.ics") problems.Add("file name " + plain.FileName);
            if (!File.Exists(mark)) problems.Add("an export made no mark");

            var linked = source.ExportCalendar(day, 90, true) ?? throw new InvalidOperationException("no export");
            if (!linked.Text.Replace("\r\n ", "").Contains("URL:https://abc-uni.webex.com/meet/ics123", StringComparison.Ordinal)) problems.Add("the ticked link is missing");
            static IEnumerable<string> Uids(string t) => t.Split("\r\n").Where(l => l.StartsWith("UID:", StringComparison.Ordinal));
            if (!Uids(plain.Text).SequenceEqual(Uids(linked.Text))) problems.Add("the UIDs changed between two exports");

            // the page's view model: 90 days by default, written whole, said; a place that cannot be written leaves nothing
            var page = new CalendarExportViewModel(() => source, () => today);
            page.Prepare();
            if (!page.Days90 || !page.CanExport || page.Days90Text != string.Format(Localizer.Get("Calendar.Export.Days90"), before[1] + 3)) problems.Add($"panel: 90 days {page.Days90}, can export {page.CanExport}, '{page.Days90Text}'");
            var file = Path.Combine(root, "ics-export", "out.ics");
            if (page.Begin() is not { } export || !page.SaveTo(file, export)) problems.Add("not saved: " + page.Note);
            else
            {
                var bytes = File.ReadAllBytes(file);
                if (bytes.Length < 3 || bytes[0] == 0xEF || !File.ReadAllText(file).StartsWith("BEGIN:VCALENDAR\r\n", StringComparison.Ordinal))
                    problems.Add("the file does not start with BEGIN:VCALENDAR and no byte order mark");
                if (!page.Note.Contains("out.ics", StringComparison.Ordinal) || !page.ShowsInFolder || !page.ShowsSnapshot) problems.Add("after saving: " + page.Note);
            }
            var nowhere = Path.Combine(root, "ics-export", "no-such-folder", "out.ics");
            if (page.Begin() is { } again && page.SaveTo(nowhere, again)) problems.Add("saved into a folder that does not exist");
            if (!page.NoteIsError || !page.ShowsRetry || File.Exists(nowhere + ".part") || page.ShowsInFolder) problems.Add("a failed save: " + page.Note);
        }
        catch (Exception ex)
        {
            problems.Add(ex.GetType().Name + ": " + ex.Message);
        }

        var ok = problems.Count == 0;
        Console.WriteLine($"ics      : {(ok ? "counts, place, deadline, links when ticked, same UIDs, mark, file whole or none" : string.Join("; ", problems))}, ok {ok}");
        return ok;
    }
}
