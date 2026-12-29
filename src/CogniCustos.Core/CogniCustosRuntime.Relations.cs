using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// The relation sentences of the trained reader (12-27): "Add Supper right after Volunteer briefing, 45 minutes long.", 「把发传单的开始时间推迟1小时。」,
/// "Move Lab meeting to Friday, same time." The reader copies the hours and days the student said and names the thing the sentence leans on;
/// the hours nobody said are counted here, from the lines as they stand (with what waits, and with what the same answer has changed before),
/// and the sentence is handed on in the form the program has always read. Where the thing is not known, or two things fit, nothing is counted
/// and the sentence stays as it is. (Three writers, 12 packs: 127 of 669 orders need hours nobody said; the reader summed them wrong three times as often.)
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private sealed class RelThing(string name, DateTime day, int start, int end, bool ended)
    {
        public string Name = name;
        public DateTime Day = day;
        public int Start = start, End = end;   // minutes from the midnight the day begins with; the end may lie past the next one
        public bool Ended = ended;
    }

    private const RegexOptions RelOpt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string RelNEn = @"(?<len>\d+(?:\.\d+)?\s*(?:minutes?|mins?|hours?|hrs?))", RelNZh = @"(?<len>\d+(?:\.\d+)?\s*(?:分钟|个?小时))",
        RelClk = @"(?:\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\.?)?|noon|midnight)";
    private static readonly Regex
        RelAfterEn = new(@"^add\s+(?<n>.+?)\s+right\s+after\s+(?<x>[^,]+?)(?:,\s*until\s+(?<t>[^,]+?)|,\s*(?<len>[^,]+?)\s+long)?(?:,\s*(?<tail>(?:at|in)\s+[^,]+?))?\s*\.?\s*$", RelOpt),
        RelAfterZh = new(@"^加(?<n>[^，]+)，(?:(?<d>[^，]+)，)?紧接在(?<x>[^，]+?)后面(?:，到(?<t>[^，。]+)|，(?<len>(?!在)[^，。]+))?(?:，(?<tail>在[^，。]+))?。?\s*$"),
        RelBeforeEn = new(@"^add\s+(?<n>.+?)\s+right\s+before\s+(?<x>[^,]+?),\s*(?<len>[^,]+?)\s+long(?:,\s*(?<tail>(?:at|in)\s+[^,]+?))?\s*\.?\s*$", RelOpt),
        RelBeforeZh = new(@"^加(?<n>[^，]+)，(?:(?<d>[^，]+)，)?紧挨在(?<x>[^，]+?)前面，(?<len>(?!在)[^，。]+)(?:，(?<tail>在[^，。]+))?。?\s*$"),
        RelGapEn = new(@"^add\s+(?<n>.+?)\s+" + RelNEn + @"\s+before\s+(?<x>[^,]+?)(?:,\s*(?<tail>(?:at|in)\s+[^,]+?))?\s*\.?\s*$", RelOpt),
        RelGapZh = new(@"^加(?<n>[^，]+)，(?:(?<d>[^，]+)，)?在(?<x>[^，]+?)之前" + RelNZh + @"(?:，(?<tail>在[^，。]+))?。?\s*$"),
        RelSameAsEn = new(@"^add\s+(?<n>.+)\s+on\s+(?<d>[^,]+?),\s*same\s+time\s+as\s+(?<x>[^,]+?)(?:,\s*(?<tail>(?:at|in)\s+[^,]+?))?\s*\.?\s*$", RelOpt),
        RelSameAsZh = new(@"^加(?<n>[^，]+)，(?<d>[^，]+)，和(?<x>[^，]+?)同一时间(?:，(?<tail>在[^，。]+))?。?\s*$"),
        RelStartEn = new(@"^(?<head>add\s+(?<n>.+))\s+at\s+(?<t>[^,]+?),\s*" + RelNEn + @"\s+long(?:,\s*(?<tail>(?:at|in)\s+[^,]+?))?\s*\.?\s*$", RelOpt),
        RelStartZh = new(@"^(?<head>加(?<n>[^，]+)，)(?<dt>[^，]+)，" + RelNZh + @"(?:，(?<tail>在[^，。]+))?。?\s*$"),
        RelSameEn = new(@"^move\s+(?<x>[^,]+?)\s+to\s+(?<d>[^,]+?),\s*same\s+time\s*\.?\s*$", RelOpt),
        RelStartAtEn = new(@"^make\s+(?<x>[^,]+?)\s+start\s+at\s+(?<t>[^,]+?)\s*\.?\s*$", RelOpt),
        RelStartAtZh = new(@"^把(?<x>[^，]+?)的?开始时间改(?:到|成|为)(?<t>[^，。]+)。?\s*$"),
        RelStartByEn = new(@"^make\s+(?<x>[^,]+?)\s+start\s+" + RelNEn + @"\s+(?<w>earlier|later)\s*\.?\s*$", RelOpt),
        RelStartByZh = new(@"^把(?<x>[^，]+?)的?开始时间(?<w>提前|推迟)" + RelNZh + @"。?\s*$"),
        RelMoveAfterEn = new(@"^move\s+(?<x>[^,]+?)\s+(?:to\s+)?right\s+after\s+(?<o>[^,]+?)\s*\.?\s*$", RelOpt),
        RelMoveAfterZh = new(@"^把(?<x>[^，]+?)(?:改|挪|移|换)到紧接在(?<o>[^，]+?)后面。?\s*$"),
        // what a plain sentence of the same answer leaves behind for the one that leans on it
        RelLongEn = new(@"^make\s+(?<x>[^,]+?)\s+(?<len>(?:\d|an?\s|half\s|one\s|two\s|three\s|four\s|five\s|six\s)[^,]*?)\s+(?<w>long|longer|shorter)\s*\.?\s*$", RelOpt),
        RelLongZh = new(@"^把(?<x>[^，]+?)(?<w>改成|延长|缩短)(?<len>[^，。]+)。?\s*$"),
        RelEndEn = new(@"^make\s+(?<x>[^,]+?)\s+end\s+at\s+(?<t>[^,]+?)\s*\.?\s*$", RelOpt),
        RelEndZh = new(@"^把(?<x>[^，]+?)的结束时间改到(?<t>[^，。]+)。?\s*$"),
        RelShiftEn = new(@"^move\s+(?<x>[^,]+?)\s+(?<len>(?:\d|an?\s|half\s|one\s|two\s|three\s)[^,]*?)\s+(?<w>earlier|later)\s*\.?\s*$", RelOpt),
        RelShiftZh = new(@"^把(?<x>[^，]+?)(?<w>提前|推迟)(?<len>[^，。]+)。?\s*$"),
        RelMoveEn = new(@"^move\s+(?<x>[^,]+?)\s+to\s+(?<r>.+?)\s*\.?\s*$", RelOpt),
        RelMoveZh = new(@"^把(?<x>[^，]+?)(?:改|挪|移|换)到(?<r>[^。]+)。?\s*$"),
        RelHoursEn = new(@"(?:^|\b(?:at|from)\s+)(?<a>" + RelClk + @")(?:\s+to\s+(?<b>" + RelClk + @"))?\s*$", RelOpt),
        RelDayEnd = new(@"^(?<n>.+?)\s+(?:on\s+)?(?<d>(?:(?:this|next)\s+)?(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*|today|tomorrow|tonight|\d{1,2}(?:st|nd|rd|th)?\s+[a-z]{3,9}|[a-z]{3,9}\s+\d{1,2}(?:st|nd|rd|th)?)$", RelOpt),
        RelAfterSaid = new(@"\b(?:after|once|when|then|following|as\s+soon\s+as)\b|[完后]|结束|接着|然后|散了", RelOpt);

    // what this file has counted for the reading at hand; WorkedOut starts its own lists afresh, so they are handed over after it (RelKept)
    private HashSet<string> _relHours = [];
    private HashSet<DateTime> _relDays = [];

    /// <summary>The hours and days counted here are known, though nobody said them.</summary>
    private Meaning RelKept(Meaning read)
    {
        _workedHours.UnionWith(_relHours);
        _countedDays.UnionWith(_relDays);
        return read;
    }

    /// <summary>The reading with its relation sentences worked out into sentences with hours.</summary>
    private Meaning Related(Meaning read, string said, List<MeaningLine> lines)
    {
        (_relHours, _relDays) = ([], []);
        // 「周六十二点」: the day and the hour are two words, else the twelve is read as sixty-two
        if (NwReader && read.Kind != MeaningReader.Text && read.Say.Any(x => Simplified.Of(x) != x)) read = read with { Say = [.. read.Say.Select(x => Simplified.Of(x, lines.Select(l => l.Name)))], Lean = Simplified.Of(read.Lean ?? string.Empty, lines.Select(l => l.Name)) };
        if (NwReader && read.Say.Any(x => FwDayHour.IsMatch(x) || FwQuarter.IsMatch(x) || GwQuarterHour.IsMatch(x)) && read.Kind == MeaningReader.Order) 
        {
            var quarters = read.Say.Any(x => GwQuarterHour.IsMatch(x));
            read = read with { Say = [.. read.Say.Select(x => FwClockDigits(FwDayHour.Replace(x, " "))).Select(x => quarters ? FwQuarters(x) : x)] };
        }
        read = FwRead(read, said, lines);   // FromWords.cs
        if (read.Kind != MeaningReader.Order || read.Say.Count == 0) return read;
        read = FbDays(read, said, lines);   // FromBefore.cs
        var things = NtLines(lines).Where(l => l.Day is not null && l.Start is not null && !l.Due)
            .Select(l => new RelThing(l.Name, l.Day!.Value.Date, RelMin(l.Start!.Value), l.End is { } e ? RelMin(e) + (e <= l.Start.Value ? 1440 : 0) : RelMin(l.Start.Value), l.End is not null)).ToList();
        var lengths = SaidInFull.LengthsOf(said).ToHashSet();
        var say = new List<string>();
        var any = false;
        for (var i = 0; i < read.Say.Count; i++)
        {
            var one = read.Say[i].Trim();
            List<string>? made = null;
            try
            {
                if (i + 1 < read.Say.Count && RelJoined(one, read.Say[i + 1].Trim(), lengths) is { } joined)
                {
                    RelApply(joined, things);
                    (made, i) = ([joined], i + 1);
                }
                else
                {
                    made = RelOne(one, read.Lean ?? string.Empty, said, things, lengths);
                    if (made is null) RelApply(one, things);
                }
            }
            catch (Exception e) when (e is FormatException or ArgumentOutOfRangeException or InvalidOperationException or OverflowException) { made = null; }
            any |= made is not null;
            say.AddRange(made ?? [read.Say[i]]);
        }
        return any ? read with { Say = say } : read;
    }

    /// <summary>「把滑雪改到明天下午一点。」 and 「把滑雪改成3小时。」 are one change, from one to four: said as two, it is answered twice.</summary>
    private string? RelJoined(string first, string second, HashSet<int> lengths)
    {
        var zh = first.StartsWith('把');
        if ((zh ? RelMoveZh : RelMoveEn).Match(first) is not { Success: true } move || (zh ? RelLongZh : RelLongEn).Match(second) is not { Success: true } makes) return null;
        var thing = move.Groups["x"].Value.Trim();
        if (!thing.Equals(makes.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) || makes.Groups["w"].Value.ToLowerInvariant() is not ("long" or "改成") || RelLength(makes.Groups["len"].Value) is not { } length || !lengths.Contains(length)) return null;   // a length nobody said is not joined in: the old check drops it
        var rest = move.Groups["r"].Value.Trim();
        string dayWords;
        (int Min, bool Clear)? hour;
        if (zh)
        {
            var hours = NtHoursZh.Matches(rest);
            if (hours.Count != 1 || hours[0].Index + hours[0].Length != rest.Length) return null;
            (dayWords, hour) = (rest[..hours[0].Index], RelClock(hours[0].Value));
        }
        else
        {
            if (RelHoursEn.Match(rest) is not { Success: true, Index: > 0 } h || h.Groups["b"].Success) return null;
            (dayWords, hour) = (rest[..h.Index].Trim(), RelClock(h.Groups["a"].Value));
        }
        if (hour is not { } at || dayWords.Length == 0 && !zh) return null;
        var end = at.Min + length;
        foreach (var v in at.Clear ? new[] { end } : new[] { end, end + 720 }) _relHours.Add(RelTime(v).ToString("HH:mm", CultureInfo.InvariantCulture));
        string a0 = at.Clear ? NtClock(RelTime(at.Min), zh) : RelBare(at.Min, zh), b0 = at.Clear ? NtClock(RelTime(end), zh) : RelBare(end, zh);
        return zh ? $"把{thing}改到{dayWords}{a0}到{b0}。" : $"Move {thing} to {dayWords} from {a0} to {b0}.";
    }

    private static int RelMin(TimeOnly t) => t.Hour * 60 + t.Minute;
    private static int RelWrap(int minutes) => ((minutes % 1440) + 1440) % 1440;
    private static TimeOnly RelTime(int minutes) => new(RelWrap(minutes) / 60, RelWrap(minutes) % 60);
    private static DateTime RelDay(DateTime day, int minutes) => day.Date.AddDays(Math.Floor(minutes / 1440.0));

    private void RelCounted(DateTime day, params int[] minutes)
    {
        foreach (var m in minutes) _relHours.Add(RelTime(m).ToString("HH:mm", CultureInfo.InvariantCulture));
        _relDays.Add(day.Date);
    }

    /// <summary>One relation sentence as the sentences the program has always read; null when it is none, or cannot be counted.</summary>
    private List<string>? RelOne(string one, string lean, string said, List<RelThing> things, HashSet<int> lengths)
    {
        var zh = one.StartsWith('加') || one.StartsWith('把');
        var m = Match.Empty;
        string Hour(int minutes) => NtClock(RelTime(minutes), zh);
        // the hours count as known only where the length they were counted with is one the student said
        string Add(string name, DateTime day, int begin, int? till, bool known = true)
        {
            var d = RelDay(day, begin);
            if (known) RelCounted(d, till is { } t0 ? new[] { begin, t0 } : new[] { begin }); else _relDays.Add(d);
            things.Add(new RelThing(name, d, RelWrap(begin), RelWrap(begin) + ((till ?? begin) - begin), till is not null));
            var hours = till is { } t1 ? (zh ? Hour(begin) + "到" + Hour(t1) : "from " + Hour(begin) + " to " + Hour(t1)) : zh ? Hour(begin) : "at " + Hour(begin);
            var where = m.Groups["tail"].Value.Trim();
            return zh ? $"加{name}，{DayText(d, false)}{hours}{(where.Length > 0 ? "，" + where : string.Empty)}。" : $"Add {name} on {DayText(d, true)} {hours}{(where.Length > 0 ? " " + where : string.Empty)}.";
        }

        // "Add Supper right after Volunteer briefing, 45 minutes long." — ", until 9 pm." — or nothing more: then only where it begins is known
        if ((m = (zh ? RelAfterZh : RelAfterEn).Match(one)).Success && RelNamed(m.Groups["x"].Value, RelName(m).Day, lean, things, said) is { Ended: true } after)
        {
            int? end = null;
            bool said0 = true, counted = true;
            if (m.Groups["len"].Success) { if (RelLength(m.Groups["len"].Value) is { } la) (end, said0) = (after.End + la, lengths.Contains(la)); else counted = false; }
            else if (m.Groups["t"].Success) { if (RelClock(m.Groups["t"].Value) is { } until) end = RelNext(until, after.End); else counted = false; }
            if (counted) return [Add(RelName(m).Name, after.Day, after.End, end, said0)];
        }
        // "Add Warm-up right before Football practice, 20 minutes long."
        if ((m = (zh ? RelBeforeZh : RelBeforeEn).Match(one)).Success && RelNamed(m.Groups["x"].Value, RelName(m).Day, lean, things, said) is { } before && RelLength(m.Groups["len"].Value) is { } lb)
            return [Add(RelName(m).Name, before.Day, before.Start - lb, before.Start, lengths.Contains(lb))];
        // "Add Meet at the gate 2 hours before Flight to Penang.": a point, not a block
        if ((m = (zh ? RelGapZh : RelGapEn).Match(one)).Success && RelNamed(m.Groups["x"].Value, RelName(m).Day, lean, things, said) is { } ahead && RelLength(m.Groups["len"].Value) is { } lg)
            return [Add(RelName(m).Name, ahead.Day, ahead.Start - lg, null, lengths.Contains(lg))];
        // the thing it leans on is not known, has no end, or where it stands is still asked ("at 9: in the morning or in the evening?"):
        // what is left is the new thing by its name, and the program asks when — the words of the relation must not end up in a name
        if (new[] { zh ? RelAfterZh : RelAfterEn, zh ? RelBeforeZh : RelBeforeEn, zh ? RelGapZh : RelGapEn }.Select(r => r.Match(one)).FirstOrDefault(x => x.Success) is { } open)
        {
            var (name, day) = RelName(open);
            return [zh ? $"加{name}{(day.Length > 0 ? "，" + day : string.Empty)}。"
                : $"Add {name}{(day.Length == 0 ? string.Empty : Regex.IsMatch(day, @"^(?:today|tomorrow|tonight|this|next)\b", RelOpt) ? " " + day : " on " + day)}."];
        }
        // "Add Revision on Thursday, same time as Tutorial."
        if ((m = (zh ? RelSameAsZh : RelSameAsEn).Match(one)).Success && RelNamed(m.Groups["x"].Value, null, lean, things) is { } like && AkDaysOf(m.Groups["d"].Value) is [var on])
            return [Add(m.Groups["n"].Value.Trim(), on, like.Start, like.Ended ? like.End : null)];
        // "Add Gym tomorrow at 7, 1 hour long.": the hour is the student's, the end is counted; an hour without morning or evening stays so
        if ((m = (zh ? RelStartZh : RelStartEn).Match(one)).Success && RelLength(m.Groups["len"].Value) is { } ls)
        {
            var (thing, dayWords) = RelName(m);
            var clock = m.Groups["t"].Value.Trim();
            if (zh)
            {
                var dt = m.Groups["dt"].Value.Trim();
                if (NtHoursZh.Matches(dt).LastOrDefault() is not { } hz || hz.Index + hz.Length != dt.Length) return null;
                (clock, dayWords) = (hz.Value, dt[..hz.Index]);
            }
            if (RelClock(clock) is not { } at) return null;
            var end = at.Min + ls;
            if (at.Clear && AkDaysOf(dayWords) is [var sd]) things.Add(new RelThing(thing, sd, at.Min, end, true));
            if (lengths.Contains(ls)) foreach (var v in at.Clear ? new[] { end } : new[] { end, end + 720 }) _relHours.Add(RelTime(v).ToString("HH:mm", CultureInfo.InvariantCulture));
            string a0 = at.Clear ? Hour(at.Min) : RelBare(at.Min, zh), b0 = at.Clear ? Hour(end) : RelBare(end, zh), place = m.Groups["tail"].Value.Trim();
            return [zh ? $"{m.Groups["head"].Value}{dayWords}{a0}到{b0}{(place.Length > 0 ? "，" + place : string.Empty)}。" : $"{m.Groups["head"].Value} from {a0} to {b0}{(place.Length > 0 ? " " + place : string.Empty)}."];
        }
        // "Move Lab meeting to Friday, same time.": a move to a day keeps the hours (the Chinese sentence is read as it is)
        if (!zh && (m = RelSameEn.Match(one)).Success)
        {
            if (RelNamed(m.Groups["x"].Value, null, lean, things) is { } moved && AkDaysOf(m.Groups["d"].Value) is [var toDay]) moved.Day = toDay;
            return [$"Move {m.Groups["x"].Value.Trim()} to {m.Groups["d"].Value.Trim()}."];
        }
        // "Make Tuition with Aiman start at 4:30 pm.": the end it has stays
        if ((m = (zh ? RelStartAtZh : RelStartAtEn).Match(one)).Success && RelNamed(m.Groups["x"].Value, null, lean, things, said) is { Ended: true } st && RelClock(m.Groups["t"].Value) is { } begins)
        {
            var a = begins.Clear ? begins.Min : new[] { begins.Min, begins.Min + 720 }.Where(v => v < st.End).OrderBy(v => Math.Abs(v - st.Start)).DefaultIfEmpty(-1).First();
            if (a < 0 || a >= st.End) return null;
            RelCounted(st.Day, st.End);
            st.Start = a;
            return [zh ? $"把{st.Name}改到{DayText(st.Day, false)}{Hour(a)}到{Hour(st.End)}。" : $"Move {st.Name} to {DayText(st.Day, true)} from {Hour(a)} to {Hour(st.End)}."];
        }
        // "Make Flyer shift start 1 hour later.": counted from the start it has; the length must be one the student said, or the hour is nobody's
        if ((m = (zh ? RelStartByZh : RelStartByEn).Match(one)).Success && RelNamed(m.Groups["x"].Value, null, lean, things, said) is { Ended: true } sb && RelLength(m.Groups["len"].Value) is { } by)
        {
            var a = sb.Start + (m.Groups["w"].Value.ToLowerInvariant() is "earlier" or "提前" ? -by : by);
            if (a < 0 || a >= sb.End) return null;
            if (lengths.Contains(by)) RelCounted(sb.Day, a, sb.End); else RelCounted(sb.Day, sb.End);
            sb.Start = a;
            return [zh ? $"把{sb.Name}改到{DayText(sb.Day, false)}{Hour(a)}到{Hour(sb.End)}。" : $"Move {sb.Name} to {DayText(sb.Day, true)} from {Hour(a)} to {Hour(sb.End)}."];
        }
        // "Move Lunch right after Lab meeting.": as long as it was
        if ((m = (zh ? RelMoveAfterZh : RelMoveAfterEn).Match(one)).Success && RelNamed(m.Groups["x"].Value, null, lean, things) is { } mv && RelNamed(m.Groups["o"].Value, null, lean, things) is { Ended: true } other && !ReferenceEquals(mv, other))
        {
            var d = RelDay(other.Day, other.End);
            int a = RelWrap(other.End), b = a + (mv.Ended ? mv.End - mv.Start : 0);
            if (RelAfterSaid.IsMatch(said)) RelCounted(d, mv.Ended ? new[] { a, b } : new[] { a }); else _relDays.Add(d);
            (mv.Day, mv.Start, mv.End) = (d, a, b);
            var span = mv.Ended ? (zh ? Hour(a) + "到" + Hour(b) : "from " + Hour(a) + " to " + Hour(b)) : zh ? Hour(a) : "at " + Hour(a);
            return [zh ? $"把{mv.Name}改到{DayText(d, false)}{span}。" : $"Move {mv.Name} to {DayText(d, true)} {span}."];
        }
        return null;
    }

    /// <summary>What a plain sentence does to the things, as far as it is plain: the next sentence of the same answer may lean on it.</summary>
    private void RelApply(string one, List<RelThing> things)
    {
        var zh = one.StartsWith('加') || one.StartsWith('把');
        RelThing? Of(Match of) => RelNamed(of.Groups["x"].Value, null, string.Empty, things);
        Match m;
        if ((m = (zh ? RelLongZh : RelLongEn).Match(one)).Success)
        {
            if (Of(m) is not { } t || RelLength(m.Groups["len"].Value) is not { } n) return;
            var w = m.Groups["w"].Value.ToLowerInvariant();
            (t.End, t.Ended) = (w is "longer" or "延长" ? t.End + n : w is "shorter" or "缩短" ? Math.Max(t.Start, t.End - n) : t.Start + n, true);
        }
        else if ((m = (zh ? RelEndZh : RelEndEn).Match(one)).Success)
        {
            if (Of(m) is { } t && RelClock(m.Groups["t"].Value) is { } until) (t.End, t.Ended) = (RelNext(until, t.Start), true);
        }
        else if ((m = (zh ? RelShiftZh : RelShiftEn).Match(one)).Success)
        {
            if (Of(m) is not { } t || RelLength(m.Groups["len"].Value) is not { } n) return;
            var by = m.Groups["w"].Value.ToLowerInvariant() is "earlier" or "提前" ? -n : n;
            (t.Start, t.End) = (t.Start + by, t.End + by);
        }
        else if ((m = (zh ? RelMoveZh : RelMoveEn).Match(one)).Success && Of(m) is { } t)
        {
            var rest = Regex.Replace(m.Groups["r"].Value, "，时间不变.*$", string.Empty).Trim();
            int length = t.End - t.Start, start = t.Start;
            (int Min, bool Clear)? a = null, b = null;
            if (zh)
            {
                var hours = NtHoursZh.Matches(rest);
                if (hours.Count > 0) { a = RelClock(hours[0].Value); if (hours.Count > 1) b = RelClock(hours[1].Value); rest = rest[..hours[0].Index]; }
            }
            else if (RelHoursEn.Match(rest) is { Success: true } h) { a = RelClock(h.Groups["a"].Value); if (h.Groups["b"].Success) b = RelClock(h.Groups["b"].Value); rest = rest[..h.Index]; }
            if (AkDaysOf(rest) is [var day]) t.Day = day;
            if (a is { } fromHour) start = fromHour.Clear ? fromHour.Min : new[] { fromHour.Min, fromHour.Min + 720 }.OrderBy(v => Math.Abs(v - t.Start)).First();
            (t.Start, t.End) = (start, b is { } toHour ? RelNext(toHour, start) : start + length);
            if (b is not null) t.Ended = true;
        }
    }

    /// <summary>The one thing with hours that carries this name; with several of one name, the one on the day that was written.</summary>
    private RelThing? RelNamed(string name, string? dayWords, string lean, List<RelThing> things, string? told = null)
    {
        static string Bare(string t) => Regex.Replace(t.Trim(), @"^the\s+", string.Empty, RelOpt).Trim();
        var want = Bare(name);
        var fit = things.Where(t => Bare(t.Name).Equals(want, StringComparison.OrdinalIgnoreCase)).ToList();
        if (fit.Count == 0 && want.Length >= (want.Any(SearchTerms.IsCjk) ? 2 : 4))
            fit = [.. things.Where(t => t.Name.Contains(want, StringComparison.OrdinalIgnoreCase) || want.Contains(Bare(t.Name), StringComparison.OrdinalIgnoreCase))];
        if (fit.Count == 0 && lean.Trim().Length > 1 && Regex.IsMatch(want, "^(?:it|that|this|that one|它|那个|这个)$", RelOpt))
            fit = [.. things.Where(t => Bare(t.Name).Equals(Bare(lean), StringComparison.OrdinalIgnoreCase))];
        if (fit.Count > 1 && dayWords is { Length: > 0 } && AkDaysOf(dayWords) is { Count: > 0 } days) fit = [.. fit.Where(t => days.Contains(t.Day))];
        // 「兼职站长让我周六早来俩钟头」: with nothing written beside the name, the day the student named says which
        if (fit.Count > 1 && told is { Length: > 0 } && AkDaysOf(told) is { Count: > 0 } named) fit = [.. fit.Where(t => named.Contains(t.Day))];
        return fit.Count == 1 ? fit[0] : null;
    }

    /// <summary>The new thing's name, and the day that was written beside it: "Add Ice bath on Tuesday right after …", 「加冰敷，周二，紧接在…」.</summary>
    private (string Name, string Day) RelName(Match m)
    {
        var name = m.Groups["n"].Value.Trim();
        if (m.Groups["d"].Success) return (name, m.Groups["d"].Value.Trim());
        return RelDayEnd.Match(name) is { Success: true } on && AkDaysOf(on.Groups["d"].Value).Count > 0 ? (on.Groups["n"].Value.Trim(), on.Groups["d"].Value) : (name, string.Empty);
    }

    /// <summary>A length in minutes: "45 minutes", "1.5 hours", 「30分钟」; what the old words say too ("an hour and a half").</summary>
    private static int? RelLength(string words)
    {
        if (Regex.Match(words, @"^\s*(?<n>\d+(?:\.\d+)?)\s*(?<u>minutes?|mins?|hours?|hrs?|分钟|个?小时)\s*$", RelOpt) is { Success: true } m && double.TryParse(m.Groups["n"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
            return (int)Math.Round(n * (m.Groups["u"].Value.StartsWith("m", StringComparison.OrdinalIgnoreCase) || m.Groups["u"].Value == "分钟" ? 1 : 60)) is > 0 and < 1440 and var v ? v : null;
        var said = SaidInFull.LengthsOf(words).ToList();
        return said is [> 0 and < 1440 and var one] ? one : null;
    }

    /// <summary>An hour as it was written, in minutes, and whether it says morning or evening: "7:30 pm", "10", 「晚上七点半」, 「十点」.</summary>
    private static (int Min, bool Clear)? RelClock(string words)
    {
        var w = Regex.Replace(words.Trim().TrimEnd('.', '。'), @"^(?:at|to|by|from|until)\s+", string.Empty, RelOpt).Trim();
        if (Regex.IsMatch(w, "^(?:noon|midday|中午|正午)$", RelOpt)) return (720, true);
        if (Regex.IsMatch(w, "^(?:midnight|半夜|午夜)$", RelOpt)) return (0, true);
        if (Regex.Match(w, @"^(?<h>\d{1,2})(?:[:.：](?<m>\d{2}))?\s*(?:(?<p>[ap])\.?\s*m\.?)?$", RelOpt) is { Success: true } en)
        {
            int h = int.Parse(en.Groups["h"].Value, CultureInfo.InvariantCulture), mi = en.Groups["m"].Success ? int.Parse(en.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
            if (h > 23 || mi > 59) return null;
            if (!en.Groups["p"].Success) return (h * 60 + mi, h is 0 or >= 13);
            return h is >= 1 and <= 12 ? ((h % 12 + (en.Groups["p"].Value.Equals("p", StringComparison.OrdinalIgnoreCase) ? 12 : 0)) * 60 + mi, true) : null;
        }
        if (Regex.Match(w, @"^(?<p>凌晨|早上|上午|早晨|中午|下午|傍晚|晚上|夜里|今晚)?的?(?:(?<h>\d{1,2})[:：](?<m>\d{2})|(?<h>\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点时]钟?(?:(?<half>半)|(?<q>[一三])刻|(?<m>\d{1,2}|[一二三四五六七八九十]{1,3})分?)?)$") is not { Success: true } zh) return null;
        int Number(string t) => int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) ? d : SpokenTimes.NumberIn(t) ?? -1;
        int hour = Number(zh.Groups["h"].Value), minute = zh.Groups["half"].Success ? 30 : zh.Groups["q"].Success ? (zh.Groups["q"].Value == "一" ? 15 : 45) : zh.Groups["m"].Success ? Number(zh.Groups["m"].Value) : 0;
        if (hour is < 0 or > 23 || minute is < 0 or > 59) return null;
        var clear = hour is 0 or >= 13;
        switch (zh.Groups["p"].Value)
        {
            case "凌晨": hour %= 12; clear = true; break;
            case "早上" or "上午" or "早晨": clear = true; break;
            case "中午": hour = hour < 11 ? hour + 12 : hour; clear = true; break;
            case "下午" or "傍晚": hour = hour < 12 ? hour + 12 : hour; clear = true; break;
            case "晚上" or "夜里" or "今晚": hour = hour < 12 ? hour + 12 : 0; clear = true; break;
        }
        return hour <= 23 ? (hour * 60 + minute, clear) : null;
    }

    /// <summary>The first time this hour comes after that point.</summary>
    private static int RelNext((int Min, bool Clear) hour, int after)
    {
        var best = int.MaxValue;
        foreach (var c in hour.Clear ? new[] { hour.Min } : new[] { hour.Min, hour.Min + 720 })
        {
            var v = c;
            while (v <= after) v += 1440;
            best = Math.Min(best, v);
        }
        return best;
    }

    /// <summary>An hour that says neither morning nor evening, as the student left it.</summary>
    private static string RelBare(int minutes, bool chinese)
    {
        int h = RelWrap(minutes) / 60 % 12 == 0 ? 12 : RelWrap(minutes) / 60 % 12, mi = RelWrap(minutes) % 60;
        return chinese ? $"{h}点" + (mi == 0 ? string.Empty : mi == 30 ? "半" : $"{mi}分") : mi == 0 ? h.ToString(CultureInfo.InvariantCulture) : $"{h}:{mi:00}";
    }
}
