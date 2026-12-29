using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 55, R14: one event of a calendar file or a meeting invitation, in this computer's time.</summary>
/// <param name="End">Null when the file says neither an end nor a length. An all-day event ends on its last day (the file writes the day after).</param>
public sealed record IcsEvent(string Title, DateTime Start, DateTime? End, bool AllDay, string Place, string Uid)
{
    public bool Cancelled { get; init; }

    /// <summary>The repeat rule as written ("FREQ=WEEKLY;COUNT=14"); null for a single event.</summary>
    public string? Repeats { get; init; }

    /// <summary>Some times of the repeat are left out or moved (EXDATE, RDATE, or a changed time of its own): the next one cannot be worked out.</summary>
    public bool Exceptions { get; init; }

    /// <summary>The start as the file writes it, its zone and this computer's, when they differ: a repeat goes by the clock and the weekdays
    /// of its own zone (a Monday night there is a Tuesday here, and an hour moves with their summer time). Null: the start is as written.</summary>
    internal (DateTime At, TimeZoneInfo There, TimeZoneInfo Here)? Written { get; init; }

    /// <summary>
    /// Review 12-23: the first time of a repeat on or after <paramref name="today"/>, for a repeat every so many days or weeks (on
    /// named weekdays or the first one's); null when it has ended, or is written in a way this does not work out (monthly, yearly,
    /// with times left out). The start itself when that is today or later.
    /// </summary>
    public DateTime? NextFrom(DateTime today)
    {
        if (Start.Date >= today.Date) return Start;
        if (Repeats is null || Exceptions) return null;
        var parts = Repeats.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
            .GroupBy(p => p[0].ToUpperInvariant(), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First()[1].Trim().ToUpperInvariant(), StringComparer.Ordinal);
        if (parts.Keys.Any(k => k is not ("FREQ" or "INTERVAL" or "COUNT" or "UNTIL" or "BYDAY" or "WKST"))) return null;
        var step = 1;
        if (parts.TryGetValue("INTERVAL", out var every) && (!int.TryParse(every, NumberStyles.None, CultureInfo.InvariantCulture, out step) || step is < 1 or > 366)) return null;
        var left = int.MaxValue;
        if (parts.TryGetValue("COUNT", out var times) && !int.TryParse(times, NumberStyles.None, CultureInfo.InvariantCulture, out left)) return null;
        var began = Written?.At ?? Start;
        // the last day, or, written in world time, the last moment
        var until = DateTime.MaxValue.Date;
        DateTime? untilUtc = null;
        if (parts.TryGetValue("UNTIL", out var last))
        {
            if (last.Length < 8 || !DateTime.TryParseExact(last[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out until)) return null;
            if (last.EndsWith('Z'))
            {
                if (!DateTime.TryParseExact(last, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment)) return null;
                (untilUtc, until) = (moment, DateTime.MaxValue.Date);
            }
        }

        string[] names = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];
        var days = new HashSet<DayOfWeek> { began.DayOfWeek };
        if (parts.TryGetValue("BYDAY", out var by))
        {
            days = [];
            foreach (var one in by.Split(','))
            {
                if (Array.IndexOf(names, one.Trim()) is not (>= 0 and var day)) return null;
                days.Add((DayOfWeek)day);
            }
        }

        var weekly = parts.GetValueOrDefault("FREQ") == "WEEKLY";
        if (!weekly && (parts.GetValueOrDefault("FREQ") != "DAILY" || parts.ContainsKey("BYDAY"))) return null;
        // weeks are counted from the week of the first time, which starts on Monday unless the rule says Sunday
        var first = parts.GetValueOrDefault("WKST") == "SU" ? 0 : 1;
        DateTime WeekOf(DateTime d) => d.AddDays(-(((int)d.DayOfWeek - first + 7) % 7));
        for (var d = began.Date; d <= until && left > 0 && d <= today.Date.AddYears(2); d = d.AddDays(1))
        {
            var on = weekly
                ? days.Contains(d.DayOfWeek) && (WeekOf(d) - WeekOf(began.Date)).Days / 7 % step == 0
                : (d - began.Date).Days % step == 0;
            if (!on) continue;
            left--;
            var at = d + began.TimeOfDay;
            var (there, here) = Written is { } w ? (w.There, w.Here) : (TimeZoneInfo.Local, TimeZoneInfo.Local);
            if (there.IsInvalidTime(at)) continue;
            if (untilUtc is { } end && TimeZoneInfo.ConvertTimeToUtc(at, there) > end) return null;
            var local = Written is null ? at : TimeZoneInfo.ConvertTime(at, there, here);
            if (local.Date >= today.Date) return local;
        }

        return null;
    }

    /// <summary>The file names a time zone this computer does not know: the clock time is taken as written and the card says so.</summary>
    public bool ZoneUnknown { get; init; }
}

/// <summary>Reads the events of an .ics text (RFC 5545). Anything it does not understand is left out, never guessed.</summary>
public static class IcsReader
{
    public const int MaxEvents = 200;

    public static IReadOnlyList<IcsEvent> Read(string? text, TimeZoneInfo? here = null)
    {
        here ??= TimeZoneInfo.Local;
        var events = new List<IcsEvent>();
        // a line that starts with a space or a tab goes on from the one before it
        var lines = Regex.Replace((text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n'), @"\n[ \t]", string.Empty).Split('\n');
        var cancelAll = false;
        Dictionary<string, (string Params, string Value)>? now = null;
        var inside = new Stack<string>();
        foreach (var line in lines)
        {
            var colon = ValueAt(line);
            if (colon <= 0) continue;
            var value = line[(colon + 1)..].Trim();
            var head = line[..colon];
            var semi = head.IndexOf(';');
            var name = (semi < 0 ? head : head[..semi]).Trim().ToUpperInvariant();
            if (name == "BEGIN")
            {
                inside.Push(value.ToUpperInvariant());
                if (value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase)) now = new(StringComparer.Ordinal);
                continue;
            }

            if (name == "END")
            {
                if (inside.Count > 0) inside.Pop();
                if (value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase) && now is not null)
                {
                    if (Event(now, here, cancelAll) is { } one) events.Add(one);
                    now = null;
                    if (events.Count >= MaxEvents) break;
                }

                continue;
            }

            if (name == "METHOD") cancelAll = value.Equals("CANCEL", StringComparison.OrdinalIgnoreCase);
            // not the lines of an alarm inside the event, nor a time zone's own DTSTART
            if (now is not null && inside.Count > 0 && inside.Peek() == "VEVENT") now.TryAdd(name, (semi < 0 ? string.Empty : head[(semi + 1)..], value));
        }

        return events;
    }

    /// <summary>The ':' that ends the name and its parameters (one inside quotes is part of a parameter).</summary>
    private static int ValueAt(string line)
    {
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == ':' && !quoted) return i;
        }

        return -1;
    }

    private static IcsEvent? Event(Dictionary<string, (string Params, string Value)> f, TimeZoneInfo here, bool cancelled)
    {
        if (!f.TryGetValue("DTSTART", out var from) || Time(from, here) is not { } start) return null;
        DateTime? end = null;
        if (f.TryGetValue("DTEND", out var to) && Time(to, here) is { } until) end = start.AllDay && until.At > start.At ? until.At.AddDays(-1) : until.At;
        else if (f.TryGetValue("DURATION", out var length) && Length(length.Value) is { } span) end = start.AllDay ? start.At + span - TimeSpan.FromDays(1) : start.At + span;
        if (end < start.At) end = null;
        string Text(string key) => f.TryGetValue(key, out var v) ? Plain(v.Value) : string.Empty;
        return new IcsEvent(Text("SUMMARY"), start.At, end, start.AllDay, Text("LOCATION"), f.TryGetValue("UID", out var uid) ? uid.Value : string.Empty)
        {
            Cancelled = cancelled || Text("STATUS").Equals("CANCELLED", StringComparison.OrdinalIgnoreCase),
            Repeats = f.TryGetValue("RRULE", out var rule) && rule.Value.Length > 0 ? rule.Value : null,
            ZoneUnknown = start.ZoneUnknown,
            Written = start.There is { } there ? (start.Written, there, here) : null,
            Exceptions = f.ContainsKey("EXDATE") || f.ContainsKey("RDATE") || f.ContainsKey("RECURRENCE-ID"),
        };
    }

    private static (DateTime At, bool AllDay, bool ZoneUnknown, DateTime Written, TimeZoneInfo? There)? Time((string Params, string Value) p, TimeZoneInfo here)
    {
        var any = CultureInfo.InvariantCulture;
        var value = p.Value.Trim();
        if (DateTime.TryParseExact(value, "yyyyMMdd", any, DateTimeStyles.None, out var day)) return (day, true, false, day, null);
        var utc = value.EndsWith('Z');
        if (!DateTime.TryParseExact(value.TrimEnd('Z'), ["yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm"], any, DateTimeStyles.None, out var at)) return null;
        if (utc) return (TimeZoneInfo.ConvertTimeFromUtc(at, here), false, false, at, TimeZoneInfo.Utc);
        var zone = Regex.Match(p.Params, @"(?:^|;)TZID=(?:""(?<z>[^""]+)""|(?<z>[^;]+))", RegexOptions.IgnoreCase);
        if (!zone.Success) return (at, false, false, at, null); // a floating time: the same clock everywhere
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zone.Groups["z"].Value.Trim(), out var there)) return (at, false, true, at, null);
        return there.IsInvalidTime(at) ? (at, false, true, at, null) : (TimeZoneInfo.ConvertTime(at, there, here), false, false, at, there);
    }

    private static TimeSpan? Length(string text)
    {
        var m = Regex.Match(text.Trim(), @"^\+?P(?:(?<w>\d+)W)?(?:(?<d>\d+)D)?(?:T(?:(?<h>\d+)H)?(?:(?<m>\d+)M)?(?:(?<s>\d+)S)?)?$", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        int N(string g) => m.Groups[g].Success && int.TryParse(m.Groups[g].Value, out var n) ? Math.Min(n, 10000) : 0;
        var span = new TimeSpan(N("w") * 7 + N("d"), N("h"), N("m"), N("s"));
        return span > TimeSpan.Zero ? span : null;
    }

    private static string Plain(string value) =>
        Regex.Replace(MailMessageParser.Tidy(Regex.Replace(value, @"\\(.)", m => m.Groups[1].Value is "n" or "N" ? "\n" : m.Groups[1].Value)), @"\s+", " ").Trim();
}
