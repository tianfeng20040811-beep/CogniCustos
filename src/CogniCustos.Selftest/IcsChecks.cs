using System.Text;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 49, 6.4: the calendar as an .ics file for a phone (made-up entries and a made-up course only).</summary>
internal static partial class Program
{
    private const string IcsLink = "https://abc-uni.webex.com/meet/ics123";

    private static async Task IcsChecksAsync()
    {
        await Check("ics (49 6.4 R2-R5): lines of at most 75 bytes cut between characters, escaping, UTC times, all day, past midnight, deadlines, links only when ticked, the same UID each time", () =>
        {
            var problems = new List<string>();
            var zone = TimeZoneInfo.CreateCustomTimeZone("ics-test+8", TimeSpan.FromHours(8), "ics-test+8", "ics-test+8");
            var now = new DateTimeOffset(2026, 12, 17, 0, 30, 0, TimeSpan.Zero);
            var from = new DateOnly(2026, 12, 17);
            var to = IcsWriter.LastDay(from, 30);
            const string longTitle = "期末复习, 第一章到第三章\n记得带计算器、草稿纸和学生证; 考场在三楼东侧的大教室";
            var books = string.Concat(Enumerable.Repeat("📚", 30));
            var tasks = new List<TaskItem>
            {
                new(1, "Essay draft, part 1", "2026-12-20", false),
                new(2, "Lab report", "2026-12-21 17:00", false),
                new(3, "Old quiz", "2026-12-20", true),
                new(4, "Far essay", "2027-03-01", false),
            };
            var blocks = new List<ScheduleBlock>
            {
                new(11, "2026-12-18", "09:00", "10:30", "CAT304 组会（地点：DK 讲堂 A）", null, IcsLink),
                new(12, "2026-12-18", "14:00", "15:00", longTitle, null),
                new(13, "2026-12-19", "22:00", "01:00", "Night shift", null),
                new(14, "2026-12-22", "", "", "Public holiday; no class", null),
                new(15, "2026-12-23", "morning", "", "Club fair", null),
                new(16, "2026-12-24", "15:00", "14:00", "Typo block", null),
                new(17, "2026-12-25", "10:00", "11:00", books, null),
                new(18, "2026-12-26", "10:00", "11:00", "Backup C:\\notes\u0007", null, "javascript:alert(1)"),
                new(19, "2027-02-01", "10:00", "11:00", "Too far", null),
            };

            var zh = IcsWriter.Write(tasks, blocks, from, to, "0123456789abcdef", now, zone, english: false);
            var en = IcsWriter.Write(tasks, blocks, from, to, "0123456789abcdef", now, zone, english: true, withLinks: true);

            foreach (var (name, text) in new[] { ("zh", zh), ("en", en) })
            {
                if (!text.EndsWith("\r\n", StringComparison.Ordinal) || text.Replace("\r\n", "").IndexOfAny(['\r', '\n']) >= 0)
                    problems.Add(name + ": a line break that is not CRLF");
                var strict = new UTF8Encoding(false, true);
                foreach (var line in IcsLines(Encoding.UTF8.GetBytes(text)))
                {
                    if (line.Length > 75) problems.Add($"{name}: a line of {line.Length} bytes");
                    try { strict.GetString(line); }
                    catch (DecoderFallbackException) { problems.Add($"{name}: a line cut inside a character"); }
                }
            }

            var events = IcsEvents(zh);
            if (events.Count != 10) problems.Add($"{events.Count} events, want 10 (8 blocks and 2 open deadlines in range)");
            foreach (var (uid, e) in events)
                foreach (var need in new[] { "DTSTAMP", "SUMMARY" })
                    if (!e.ContainsKey(need)) problems.Add($"{uid}: no {need}");
            void Want(string uid, string key, string? value)
            {
                var full = uid + "@0123456789abcdef.cognicustos";
                if (!events.TryGetValue(full, out var e)) { problems.Add("missing " + uid); return; }
                var got = e.GetValueOrDefault(key);
                if (got != value) problems.Add($"{uid} {key}: {got ?? "(none)"}, want {value ?? "(none)"}");
            }
            Want("entry-11", "DTSTART", "20261218T010000Z");
            Want("entry-11", "DTEND", "20261218T023000Z");
            Want("entry-11", "SUMMARY", "CAT304 组会");
            Want("entry-11", "LOCATION", "DK 讲堂 A");
            Want("entry-11", "URL", null);
            Want("entry-11", "DESCRIPTION", null);
            Want("entry-11", "DTSTAMP", "20261217T003000Z");
            Want("entry-12", "DTSTART", "20261218T060000Z");
            Want("entry-12", "SUMMARY", @"期末复习\, 第一章到第三章\n记得带计算器、草稿纸和学生证\; 考场在三楼东侧的大教室");
            Want("entry-13", "DTSTART", "20261219T140000Z");
            Want("entry-13", "DTEND", "20261219T170000Z");
            Want("entry-14", "DTSTART;VALUE=DATE", "20261222");
            Want("entry-14", "DTEND;VALUE=DATE", "20261223");
            Want("entry-14", "SUMMARY", @"Public holiday\; no class");
            Want("entry-15", "DTSTART;VALUE=DATE", "20261223");
            Want("entry-15", "DESCRIPTION", "写的时间：morning–");
            Want("entry-16", "DTSTART", "20261224T070000Z");
            Want("entry-16", "DTEND", null);
            Want("entry-17", "SUMMARY", books);
            Want("entry-18", "SUMMARY", @"Backup C:\\notes");
            Want("deadline-1", "DTSTART;VALUE=DATE", "20261220");
            Want("deadline-1", "DTEND;VALUE=DATE", "20261221");
            Want("deadline-1", "SUMMARY", @"截止：Essay draft\, part 1");
            Want("deadline-2", "DTSTART", "20261221T090000Z");
            Want("deadline-2", "DTEND", null);
            Want("deadline-2", "SUMMARY", "截止：Lab report");

            events = IcsEvents(en);
            Want("deadline-1", "SUMMARY", @"Due: Essay draft\, part 1");
            Want("entry-15", "DESCRIPTION", "Time as written: morning–");
            Want("entry-11", "URL", IcsLink);
            Want("entry-11", "DESCRIPTION", IcsLink);
            Want("entry-18", "URL", null);
            if (zh.Contains(IcsLink, StringComparison.Ordinal)) problems.Add("the class link is in the file without the tick");

            if (IcsWriter.Write(tasks, blocks, from, to, "0123456789abcdef", now, zone, english: false) != zh)
                problems.Add("the same calendar written twice differs");
            var empty = IcsWriter.Write([], [], from, to, "0123456789abcdef", now, zone, english: false);
            if (!empty.StartsWith("BEGIN:VCALENDAR\r\n", StringComparison.Ordinal) || !empty.EndsWith("END:VCALENDAR\r\n", StringComparison.Ordinal)
                || empty.Contains("BEGIN:VEVENT", StringComparison.Ordinal))
                problems.Add("no entries: not an empty calendar");

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("ics (49 6.4 R1, R4): the file name, the range, and the folder's own id made once, kept, and remade when broken", () =>
        {
            var problems = new List<string>();
            var day = new DateOnly(2026, 12, 17);
            if (IcsWriter.FileName(day) != "cognicustos-2026-12-17.ics") problems.Add("file name " + IcsWriter.FileName(day));
            if (IcsWriter.LastDay(day, IcsWriter.DefaultDays) != new DateOnly(2027, 3, 16)) problems.Add("90 days end " + IcsWriter.LastDay(day, 90));
            if (IcsWriter.LastDay(day, 30) != new DateOnly(2027, 1, 15)) problems.Add("30 days end " + IcsWriter.LastDay(day, 30));
            if (IcsWriter.LastDay(day, null) != DateOnly.MaxValue) problems.Add("every day ahead has an end");

            var root = Path.Combine(AppContext.BaseDirectory, "ics-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var first = IcsWriter.FolderId(root);
                if (!Regex.IsMatch(first, "^[0-9a-f]{16}$")) problems.Add("id " + first);
                if (IcsWriter.FolderId(root) != first) problems.Add("a second export gave another id");
                File.WriteAllText(Path.Combine(root, "state", "calendar-export-id.txt"), "not an id");
                var remade = IcsWriter.FolderId(root);
                if (remade == first || !Regex.IsMatch(remade, "^[0-9a-f]{16}$")) problems.Add("a broken id kept: " + remade);
                if (IcsWriter.FolderId(Path.Combine(root, "other")) == remade) problems.Add("two folders have one id");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (IOException) { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("ics (49 6.4 step 4): how-to questions about the phone's calendar find phone-calendar in both languages", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "ics-guide-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                string Top(string q) => rt.Manual.SearchGuide(q).FirstOrDefault()?.Id ?? "none";
                var asked = new[]
                {
                    "怎么把日程导到手机日历", "日历能同步到手机吗", "怎么导出 ics 文件",
                    "How do I export my calendar to my phone?", "Can the calendar sync to my phone?", "How do I get my events onto my phone?",
                };
                var misses = asked.Where(q => Top(q) != "phone-calendar").Select(q => $"{q} -> {Top(q)}").ToList();
                if (misses.Count > 0) Console.WriteLine("      " + string.Join(" | ", misses));
                return Task.FromResult(misses.Count == 0);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        });
    }

    /// <summary>The file's lines as bytes, split at each CRLF (the last, empty piece left out).</summary>
    private static IEnumerable<byte[]> IcsLines(byte[] bytes)
    {
        var start = 0;
        for (var i = 0; i + 1 < bytes.Length; i++)
        {
            if (bytes[i] != '\r' || bytes[i + 1] != '\n') continue;
            yield return bytes[start..i];
            start = i + 2;
            i++;
        }
        if (start < bytes.Length) yield return bytes[start..];
    }

    /// <summary>Each VEVENT's properties ("DTSTART;VALUE=DATE" → "20261222"), by UID, after unfolding.</summary>
    private static Dictionary<string, Dictionary<string, string>> IcsEvents(string text)
    {
        var events = new Dictionary<string, Dictionary<string, string>>();
        Dictionary<string, string>? current = null;
        foreach (var line in text.Replace("\r\n ", "").Split("\r\n"))
        {
            if (line == "BEGIN:VEVENT") { current = new Dictionary<string, string>(); continue; }
            if (line == "END:VEVENT")
            {
                if (current is not null) events[current.GetValueOrDefault("UID") ?? "(no UID " + events.Count + ")"] = current;
                current = null;
                continue;
            }
            var colon = line.IndexOf(':');
            if (current is not null && colon > 0) current[line[..colon]] = line[(colon + 1)..];
        }
        return events;
    }
}
