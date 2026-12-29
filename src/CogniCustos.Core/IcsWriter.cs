using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 49, 6.4 (R1 to R5): the calendar as an iCalendar file (RFC 5545) the student carries to a phone's own calendar.
/// What goes in is what the calendar shows (<see cref="CalendarItems.Build"/>): confirmed blocks and the due days of open
/// tasks, a block and its task once. Pure apart from <see cref="FolderId"/>: the caller reads the stores, picks the range
/// (R1), saves the text as UTF-8 without a byte order mark under <see cref="FileName"/> and shows R6's sentence.
/// </summary>
public static class IcsWriter
{
    /// <summary>R1: the range chosen when the student changes nothing, in days (today counts).</summary>
    public const int DefaultDays = 90;

    /// <summary>R1: "cognicustos-2026-12-17.ics".</summary>
    public static string FileName(DateOnly today) => $"cognicustos-{today:yyyy-MM-dd}.ics";

    /// <summary>R1: the last day of "the next <paramref name="days"/> days", today counting; every day ahead when null.</summary>
    public static DateOnly LastDay(DateOnly today, int? days) => days is { } n ? today.AddDays(Math.Max(n, 1) - 1) : DateOnly.MaxValue;

    /// <summary>
    /// The file's text, lines ending in CRLF. <paramref name="folderId"/> comes from <see cref="FolderId"/>;
    /// <paramref name="now"/> is the export time (DTSTAMP); <paramref name="zone"/> is the zone the stored clock times are in
    /// (the computer's own). Times are written in UTC with no time zone table (R3). A block that ends before it starts runs
    /// past midnight and ends the next day; a block whose times cannot be read is written as all day, with the times as
    /// written in its description. No alarms (R5): the phone sets its own.
    /// </summary>
    public static string Write(IEnumerable<TaskItem> tasks, IEnumerable<ScheduleBlock> blocks, DateOnly from, DateOnly to,
        string folderId, DateTimeOffset now, TimeZoneInfo zone, bool english, bool withLinks = false)
    {
        var blockList = blocks.ToList();
        var byId = new Dictionary<int, ScheduleBlock>();
        foreach (var block in blockList) byId.TryAdd(block.Id, block);

        var text = new StringBuilder();
        void Line(string line) => Fold(text, line);

        Line("BEGIN:VCALENDAR");
        Line("VERSION:2.0");
        Line("PRODID:-//CogniCustos//Calendar export//" + (english ? "EN" : "ZH"));
        Line("CALSCALE:GREGORIAN");
        Line("METHOD:PUBLISH");
        Line("X-WR-CALNAME:CogniCustos");
        var stamp = Utc(now.UtcDateTime);
        foreach (var item in CalendarItems.Build(tasks, blockList, from, to))
        {
            // design 48, 4-10: an entry's place has its own field; a title that still ends with one is read as before
            var (title, place) = PlannerTools.SplitPlace(item.Title);
            place = item.Place ?? place;
            var summary = item.Kind == CalendarItem.Deadline ? (english ? PromptLanguage.Malay ? $"Tarikh akhir: {title}" : $"Due: {title}" : $"截止：{title}") : title;
            var notes = new List<string>();

            Line("BEGIN:VEVENT");
            Line($"UID:{item.Kind}-{item.Id}@{folderId}.cognicustos");   // R4: the same entry keeps its UID
            Line("DTSTAMP:" + stamp);
            if (item.Clock == CalendarItem.Timed && item.Start is { } start)
            {
                Line("DTSTART:" + Utc(item.Day, start, zone));
                if (item.End is { } end) Line("DTEND:" + Utc(item.Day, end, zone));
                else if (item.Kind == CalendarItem.Entry && byId.TryGetValue(item.Id, out var block)
                         && CalendarItems.ReadClock(block.End) is { } next && next < start
                         && TimeSpan.FromDays(1) - (start - next) <= MaxPastMidnight)
                    Line("DTEND:" + Utc(item.Day.AddDays(1), next, zone));
                // a deadline, a block with no end, or one whose end reads as a slip ("15:00–14:00" would be 23 hours):
                // DTSTART alone, an instant (RFC 5545, 3.6.1)
            }
            else
            {
                Line("DTSTART;VALUE=DATE:" + Day(item.Day));
                Line("DTEND;VALUE=DATE:" + Day(item.Day.AddDays(1)));   // R3: an all-day entry ends on the next day
                if (item.Clock == CalendarItem.Unclear && item.RawTime.Length > 0)
                    notes.Add((english ? PromptLanguage.Malay ? "Masa seperti yang ditulis: " : "Time as written: " : "写的时间：") + item.RawTime);
            }
            Line("SUMMARY:" + Text(summary));
            if (place is not null) Line("LOCATION:" + Text(place));
            if (withLinks && MeetingLinks.Valid(item.Link) is { } link)   // R5: only when the student ticks it
            {
                notes.Add(link.AbsoluteUri);
                Line("URL:" + link.AbsoluteUri);
            }
            if (notes.Count > 0) Line("DESCRIPTION:" + Text(string.Join("\n", notes)));
            Line("END:VEVENT");
        }
        Line("END:VCALENDAR");
        return text.ToString();
    }

    /// <summary>
    /// R4: the data folder's own random mark (16 hex digits), made once in <c>state\calendar-export-id.txt</c>. It holds no
    /// path and no name, and it moves with the folder, so an entry exported again keeps its UID.
    /// </summary>
    public static string FolderId(string dataRoot)
    {
        var file = Path.Combine(dataRoot, "state", "calendar-export-id.txt");
        try
        {
            if (File.Exists(file) && File.ReadAllText(file).Trim() is var kept && IdShape.IsMatch(kept)) return kept;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, id);
        return id;
    }

    /// <summary>
    /// R3: a TEXT value escapes the backslash, semicolon, comma and line breaks. Other control characters (a bell from a
    /// pasted notice, say) are not allowed in TEXT at all and are dropped; a tab stays.
    /// </summary>
    public static string Text(string value) => Control.Replace((value ?? "")
        .Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,")
        .Replace("\r\n", "\\n").Replace("\n", "\\n").Replace("\r", "\\n"), "");

    /// <summary>
    /// R3: a line is at most 75 bytes of UTF-8, the CRLF not counted. The rest goes on lines that start with one space, and
    /// no character is cut (a Chinese character is 3 bytes, an emoji 4).
    /// </summary>
    private static void Fold(StringBuilder text, string line)
    {
        var used = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            var size = rune.Utf8SequenceLength;
            if (used + size > 75)
            {
                text.Append("\r\n ");
                used = 1;
            }
            text.Append(rune.ToString());
            used += size;
        }
        text.Append("\r\n");
    }

    private static string Utc(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(time, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local)) local = local.AddHours(1);   // a clock change skipped this hour
        return Utc(TimeZoneInfo.ConvertTimeToUtc(local, zone));
    }

    private static string Utc(DateTime utc) => utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static string Day(DateOnly day) => day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private static readonly Regex IdShape = new("^[0-9a-f]{16}$", RegexOptions.CultureInvariant);
    private static readonly Regex Control = new(@"[\x00-\x08\x0A-\x1F\x7F]", RegexOptions.CultureInvariant);

    /// <summary>A block that ends before it starts runs past midnight only when that makes it at most this long.</summary>
    private static readonly TimeSpan MaxPastMidnight = TimeSpan.FromHours(12);
}
