using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>One part of a picture that stands on its own (a message, a notification, a numbered section, or all of it), and the day it counts from.</summary>
public sealed record PicturePart(string Text, DateTime Day)
{
    /// <summary>Design 48, 4-9: what the picture says about the days its messages were sent, and the line this part begins at; null for a pasted text.</summary>
    public MessageDays? Days { get; init; }

    public int Line { get; init; }

    /// <summary>An item of this part with its day settled, or with the question which day its message was sent; null when nothing is known of messages.</summary>
    public ImageEventCandidate? Settled(ImageEventCandidate c) => Days?.Settle(c, Line);
}

/// <summary>
/// 12-24, realistic pictures: what a picture's text needs before its dated items are looked for. A chat bubble, a mail on a phone and a sheet of
/// paper break a sentence wherever the line is full, so the thing, its day, its hour and its room stand on different lines; the clock of the phone,
/// of a bubble or of a notification is no hour of anything; what one message says is not the name of what another says; a later message corrects an
/// earlier one. Only for pictures: the lines of a pasted text are the writer's own.
/// </summary>
public static class PictureLines
{
    /// <summary>
    /// The parts of a picture's text, each with its sentences whole, one on a line, and without the clocks of the screen and of the messages. Which day a
    /// message counts from is decided in one place, <see cref="MessageDays"/> (design 48, 4-9); <paramref name="sent"/> is what the student said about it.
    /// </summary>
    public static IReadOnlyList<PicturePart> Parts(string? text, DateTime today, PictureDays? sent = null)
    {
        today = today.Date;
        var lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n').SelectMany(l => MarkAsAt.Replace(l, "\n").Split('\n')).Select(l => Mended(l.Trim())).Where(l => l.Length > 0).ToList();
        lines = WithoutQuotedMail(lines, today);
        // under the phone's own bar stands who the chat is with ("10:21 5G" / "小雨"): the name of nobody's event
        if (lines.Count > 2 && StatusBar.IsMatch(lines[0]) && Nameable(lines[1]) && Wide(lines[1]) <= 10) lines.RemoveAt(1);
        (lines, var shot) = WithoutScreenClocks(lines, today, MessageDays.Read(lines, today, sent, ChatOf(lines).Shown));
        if (shot is { } on) (today, sent) = (on, (sent ?? new PictureDays()) with { Shot = on });
        lines = PosterDates(lines, today).Where(l => !DayRow(l)).ToList();
        // a calendar's invitation names its parts without a colon ("When Thu Jan 7 …" / "What …" / "Where …")
        if (lines.Any(l => l.StartsWith("When ", StringComparison.Ordinal)) && lines.Any(l => Regex.IsMatch(l, @"^(?:Where|Who|What) ")))
            lines = lines.Select(l => Regex.Replace(l, @"^(?:When|What)\s+(?=\S)", string.Empty)).ToList();
        var days = MessageDays.Read(lines, today, sent, ChatOf(lines).Shown);
        var parts = (Messages(lines, days) ?? Sections(lines, today)?.Select(p => (p.Item1, 0)).ToList() ?? [(lines, 0)])
            .Select(p => (Lines: Whole(Paired(Headed(ImageEvents.WithoutLoneWeekdays(p.Item1, today)), today), today).Select(Labelled).ToList(), At: p.Item2)).ToList();
        Correct(parts.Select(p => p.Lines).ToList(), today);
        return parts.Where(p => p.Lines.Count > 0).Select(p => new PicturePart(string.Join("\n", p.Lines), days.BaseOf(p.At)) { Days = days, Line = p.At }).ToList();
    }

    // ---------- a pasted text ----------

    // "[10:11, 23/12/2026] Miro: …", "23/12/2026, 10:11 - Miro: …", "Miro, [23/12/2026 10:11]": a chat copied or exported with the day and the clock of each message
    private const string SentDay = @"(?<d>\d{1,2}[/.]\d{1,2}[/.](?:20)?\d{2}|20\d{2}[/.\-]\d{1,2}[/.\-]\d{1,2})";
    private const string SentClock = @"\d{1,2}[:：]\d{2}(?::\d{2})?(?:[\s\u202f]?[AaPp]\.?[Mm]\.?)?";
    private static readonly Regex Exported = new(
        $@"^(?:\[(?:{SentClock},?\s+{SentDay}|{SentDay},?\s+{SentClock})\]\s*[^:：\[\]]{{1,40}}[:：]\s*(?<rest>.*)|{SentDay},?\s+{SentClock}\s+[-–]\s+[^:：]{{1,40}}[:：]\s*(?<rest>.*)|[^\[\]]{{1,40}},\s*\[{SentDay},?\s+{SentClock}\]\s*(?<rest>))$",
        RegexOptions.CultureInvariant);

    // "班长:" alone on a line, as WeChat copies a chat; not a label or a heading ("本周安排：")
    private static readonly Regex Speaker = new(@"^[^\s:：]{1,16}(?:\s[^\s:：]{1,12})?[:：]$", RegexOptions.CultureInvariant);
    private static readonly Regex NoSpeaker = new(@"作业|任务|要求|课程|安排|通知|公告|日程|计划|时间|日期|地点|地址|提醒|注意|备注|内容|事项|如下|[上下]午|晚上|中午|早上|[周週][一二三四五六日天末]|星期|礼拜|\d|\b(?:mon(?:day)?|tue(?:s(?:day)?)?|wed(?:nesday)?|thu(?:r?s(?:day)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?|morning|afternoon|evening|night|today|tomorrow|homework|deadlines?|tasks?|to ?do|time|date|venue|place|note|notes|schedule|agenda|details|dear|programme?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The parts of a pasted text: the messages of a copied chat, each from its own day and without its clock and its writer; the lines a PDF or a mail broke
    /// at its width put together; and a line of several dated sentences cut into them. Null when it is none of these: then its lines are read as they stand.
    /// </summary>
    public static IReadOnlyList<PicturePart>? PastedParts(string? text, DateTime today)
    {
        today = today.Date;
        var lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n').Select(l => l.Trim(' ', '\t', '\u200e', '\u200f')).Where(l => l.Length > 0).ToList();
        var parts = Copied(lines, today);
        var whole = (parts ?? [(lines, today)]).Select(p => (Lines: Whole(ImageEvents.WithoutLoneWeekdays(p.Item1, today), today, 44).SelectMany(l => Dated(l, today)).ToList(), Day: p.Item2)).ToList();
        if (parts is null && whole[0].Lines.SequenceEqual(lines)) return null;
        if (parts is not null) Correct(whole.Select(p => p.Lines).ToList(), today);
        return whole.Where(p => p.Lines.Count > 0).Select(p => new PicturePart(string.Join("\n", p.Lines), p.Day)).ToList();
    }

    private static List<(List<string>, DateTime)>? Copied(List<string> lines, DateTime today)
    {
        var sent = lines.Select(l => Exported.Match(l)).ToList();
        var chat = sent.Any(m => m.Success);
        bool Says(int i) => chat ? sent[i].Success : Speaker.IsMatch(lines[i]) && !NoSpeaker.IsMatch(lines[i]) && !ImageEvents.NamesEvent(lines[i]);
        if (!chat && Enumerable.Range(0, lines.Count).Count(Says) < 2) return null;
        var parts = new List<(List<string>, DateTime)> { ([], today) };
        for (var i = 0; i < lines.Count; i++)
        {
            if (!Says(i)) { parts[^1].Item1.Add(lines[i]); continue; }
            var day = chat && DateTime.TryParseExact(sent[i].Groups["d"].Value.Replace('.', '/').Replace('-', '/'), ["d/M/yyyy", "d/M/yy", "yyyy/M/d"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var on) && on <= today ? on : today;
            parts.Add((chat && sent[i].Groups["rest"].Value.Trim() is { Length: > 0 } rest ? [rest] : [], day));
        }

        return parts;
    }

    /// <summary>"The class on 24 December is cancelled. The replacement is on 29 December.": sentences with a day each are items of their own.</summary>
    private static IEnumerable<string> Dated(string line, DateTime today)
    {
        var said = Sentences(line).ToList();
        return said.Count(s => ImageEvents.DatesIn(s, today).Count > 0) >= 2 ? said : [line];
    }

    // ---------- what the reader mixes up ----------

    // "12月300（周三）", "1月12口 周二": the character 日 read as a nought or a box, before a weekday or an hour
    private static readonly Regex DayAsNought = new(@"(?<m>\d{1,2})\s*月\s*(?:(?<d>[12]\d|3[01]|0?[1-9])[口曰目Oo]|(?<d>[12]\d|3[01])0|(?<d>[4-9])0)(?=\s*[（(]?\s*(?:周|星期|礼拜|\d{1,2}\s*[:：点]))", RegexOptions.CultureInvariant);

    // "7.30m PM", "7.30m till late PM": the small PM of a poster stands in the box of the number too
    private static readonly Regex SplitHalf = new(@"(?<t>\d{1,2}[.:]\d{2})\s*m\b(?<between>[^\n\d]{0,14}?)\s*\b(?<h>[AP]M)\b", RegexOptions.CultureInvariant);

    // "8:30—17:00": the long dash of a printed notice (read as 一 at times) between two clocks
    private static readonly Regex LongDash = new(@"(?<=\d{1,2}[:：.]\d{2})\s*[—―─一]{1,2}\s*(?=\d{1,2}[:：.]\d{2})", RegexOptions.CultureInvariant);

    // a round mark in front of a thing's name on a course site, read as @: "… Data Systems @Quiz 3 closes."
    private static readonly Regex MarkAsAt = new(@"(?<=\S)\s+@(?=(?:Quiz|Test|Assignment|Exam|Lab report)\b)", RegexOptions.CultureInvariant);

    private static string Mended(string line) =>
        LongDash.Replace(SplitHalf.Replace(DayAsNought.Replace(line, "${m}月${d}日"), "${t} ${h}${between}"), "-");

    private static readonly Regex PlaceLabel = new(
        @"^(?:地点|地址)\s*[:：]?\s*(?!改|变|调|待|另|不|未|在|为|有)(?=\S)|^(?:(?:tempat|venue|place|location)(?:\s*/\s*(?:tempat|venue|place|location))?|where)\s*[:：]?\s+(?-i:(?=[A-Z0-9]))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Tempat / Venue Dewan Kuliah A", "地点艺术楼B107": a label the reader read without its colon gets it.</summary>
    private static string Labelled(string line) =>
        PlaceLabel.Match(line) is { Success: true } m ? (line[0] >= 0x2E80 ? "地点：" : "Venue: ") + line[m.Length..] : line;

    private static readonly Regex MonthAlone = new(@"^(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex BigWord = new(@"^[A-Z][A-Z'&!]{1,9}$", RegexOptions.CultureInvariant);

    /// <summary>The big letters of a poster, a word on a line ("CAMPUS" / "BAND" / "NITE"), are its name: one line, at the top. A calendar's small sheet ("Jan" / "7 …") is none.</summary>
    // "12月30日（周三）5pm前 takes": a line that is a day and an hour, with at most a stray word
    private static bool OnlyWhen(string line, DateTime today) => line.Length <= 40 && ImageEvents.DatesIn(line, today).Any(d => d.Text.Any(char.IsDigit)) && ImageEvents.TimeOf(line) is not null
        && !NamesWork.IsMatch(line) && ImageEvents.WithoutWhen(line).Trim(' ', '前', '（', '）', '(', ')', ',', '，', '-', '–') is { Length: <= 8 } left && !left.Any(SearchTerms.IsCjk) && !left.Any(char.IsDigit);

    private static readonly Regex NamesWork = new(@"\b(?:reports?|demo|quiz|tests?|exams?|assignments?|proposal|presentation|submission|viva|tutorial|lab\s+\d)\b|作业|报告|考试|测验|小测|答辩|汇报|讲座|班会|例会|体测|面试", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // what a drawing beside it leaves at the end of a line ("… 5pm前 takes", "Lab 2 m"), and an "@" read as "a"
    private static readonly Regex StrayEnd = new(@"(?<=[\d前)）])\s+(?!(?:am|pm|a\.m|p\.m|mon|tue|wed|thu|fri|sat|sun))[A-Za-z]{1,12}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AtLab = new(@"(?<=\S\s+)(?:a|@)\s+(?=(?:Lab|Room|Hall)\s+\d)", RegexOptions.CultureInvariant);
    private static readonly Regex Headline = new(@"(?:安排|时间表|时向表|通知|公告|活动|计划|日程|一览|schedule|timetable|plan|list)\s*[:：]?$|[:：]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24: two or more lines that are a day and an hour only, with one line between them: a whiteboard writes each thing above its day ("交 report" /
    /// "12月30日 5pm前" / "Demo @ Lab 2" / "1月12日 10:00"), a programme under it ("本周活动" / "12月28日 14:00" / "摄影讲座" / …). A heading or nothing over the
    /// first day: the names stand under; a name of work over the first and none under the last: they stand above. Else the lines stay as they are.
    /// </summary>
    private static List<string> Paired(List<string> lines, DateTime today)
    {
        var days = Enumerable.Range(0, lines.Count).Where(i => OnlyWhen(lines[i], today)).ToList();
        if (days.Count < 2 || days.Zip(days.Skip(1)).Any(p => p.Second - p.First != 2)) return lines;
        bool Named(int i) => i >= 0 && i < lines.Count && !Headline.IsMatch(lines[i]) && !ImageEvents.DatesIn(lines[i], today).Any(x => x.Text.Any(char.IsDigit));
        var under = (days[0] == 0 || Headline.IsMatch(lines[days[0] - 1])) && Named(days[^1] + 1);
        var above = !under && Named(days[0] - 1) && NamesWork.IsMatch(lines[days[0] - 1]) && !(Named(days[^1] + 1) && NamesWork.IsMatch(lines[days[^1] + 1]));
        if (!under && !above) return lines;
        var made = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            var (name, day) = under ? (i + 1, i) : (i, i + 1);
            if (!days.Contains(day)) { made.Add(lines[i]); continue; }
            made.Add(StrayEnd.Replace(AtLab.Replace(lines[name], "at "), string.Empty) + "，" + StrayEnd.Replace(lines[day], string.Empty));
            i++;
        }

        return made;
    }

    private static List<string> Headed(List<string> lines)
    {
        var made = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (MonthAlone.IsMatch(lines[i]) && i + 1 < lines.Count && Regex.IsMatch(lines[i + 1], @"^\d{1,2}(?:\s+\D|$)"))
            {
                lines[i + 1] = Regex.Replace(lines[i + 1], @"^\d{1,2}\s*", string.Empty);
                continue;
            }

            var end = i;
            while (end < lines.Count && BigWord.IsMatch(lines[end]) && !DayName.IsMatch(lines[end])) end++;
            if (end - i >= 2)
            {
                made.Insert(0, string.Join(' ', lines.Skip(i).Take(end - i)));
                i = end - 1;
            }
            else if (lines[i].Length > 0) made.Add(lines[i]);
        }

        return made;
    }

    private static readonly Regex DotDate = new(@"(?<![\d.])(?<d>\d{1,2})[.](?<m>\d{1,2})(?![\d.])(?!\s*(?:[ap]\.?m|点))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex YearAlone = new(@"^(?<y>20\d{2})$", RegexOptions.CultureInvariant);
    private static readonly Regex DayName = new(@"(?<![A-Za-z])(?<e>mon|tue|wed|thu|fri|sat|sun)(?:[a-z]*day|s|rs?)?(?![A-Za-z])|(?:周|星期|礼拜)(?<z>[一二三四五六日天])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A poster's "SAT / 16.01 / 2027": a day and a month with a dot, taken as a date only when a weekday within two lines is the weekday of that date.</summary>
    private static List<string> PosterDates(List<string> lines, DateTime today)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            foreach (Match m in DotDate.Matches(lines[i]))
            {
                var (d, month) = (int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture));
                if (month is < 1 or > 12 || d is < 1 or > 31) continue;
                var near = Enumerable.Range(Math.Max(0, i - 2), Math.Min(lines.Count, i + 3) - Math.Max(0, i - 2)).ToList();
                var named = near.SelectMany(k => DayName.Matches(lines[k])).Select(DayOf).ToHashSet();
                var year = near.Select(k => YearAlone.Match(lines[k])).Where(y => y.Success).Select(y => (int?)int.Parse(y.Groups["y"].Value, CultureInfo.InvariantCulture)).FirstOrDefault();
                var years = year is { } said ? [said] : new[] { today.Year, today.Year + 1 };
                var date = years.Where(y => d <= DateTime.DaysInMonth(y, month)).Select(y => new DateTime(y, month, d))
                    .Where(x => named.Contains(x.DayOfWeek) && (year is not null || x >= today)).Select(x => (DateTime?)x).FirstOrDefault();
                if (date is not { } on) continue;
                lines[i] = lines[i].Remove(m.Index, m.Length).Insert(m.Index, on.ToString("d MMMM yyyy", CultureInfo.InvariantCulture));
                // the weekday beside it has said what it had to say
                foreach (var k in near.Where(k => k != i)) lines[k] = YearAlone.IsMatch(lines[k]) ? string.Empty : Regex.Replace(lines[k], @"^(?:MON|TUE|WED|THU|FRI|SAT|SUN)(?:\s+|$)", string.Empty);
                break;
            }
        }

        return lines.Where(l => l.Length > 0).ToList();
    }

    private static DayOfWeek DayOf(Match m) => m.Groups["z"].Success
        ? (DayOfWeek)"日一二三四五六".IndexOf(m.Groups["z"].Value == "天" ? "日" : m.Groups["z"].Value, StringComparison.Ordinal)
        : (DayOfWeek)Array.IndexOf(["sun", "mon", "tue", "wed", "thu", "fri", "sat"], m.Groups["e"].Value.ToLowerInvariant());

    /// <summary>The head of a week's table ("12月 周一 周二 周三 周四 周五"): three weekdays or more and no hour. It is the day of nothing below it.</summary>
    internal static bool DayRow(string line) =>
        DayName.Matches(line).Select(DayOf).Distinct().Count() >= 3 && ImageEvents.TimeOf(line) is null;

    /// <summary>The picture is a week's timetable: a row of weekdays, and three clocks or more under it.</summary>
    internal static bool WeekTable(string text)
    {
        var lines = WorkNow.Lines(text);
        var head = lines.ToList().FindIndex(DayRow);
        return head >= 0 && lines.Skip(head + 1).Sum(l => Regex.Matches(l, @"(?<!\d)\d{1,2}[:：]\d{2}(?!\d)").Count) >= 3;
    }

    // ---------- the screen's own clocks ----------

    private static readonly Regex StatusBar = new(@"^\d{1,2}:\d{2}(?!\d|\s*(?:-|–|~|至|到)).*(?:[345]G|LTE|KB/s|WLAN|Wi-?Fi)", RegexOptions.CultureInvariant);
    private static readonly Regex Signal = new(@"(?<![A-Za-z])(?:[345]G|LTE|WLAN|KB/s)(?![A-Za-z])", RegexOptions.CultureInvariant);

    /// <summary>The last clock of a line is at a minute nobody sets a class to.</summary>
    private static bool OddMinute(string line) => Regex.Matches(line, @"\d{1,2}[:：](\d{2})(?!\d)") is { Count: > 0 } m && m[^1].Groups[1].Value[1] is not ('0' or '5');

    private static readonly Regex OnlyClock = new(@"^(?<c>\d{1,2}:\d{2}(?:\s?(?:AM|PM|PG|PTG|TGH|ML))?)(?:\s?[Vv✓√/]{1,3})?$", RegexOptions.CultureInvariant);
    private static readonly Regex ClockFirst = new(@"^\d{1,2}[:：]\d{2}(?!\d|\s*(?:-|–|—|~|至|到))", RegexOptions.CultureInvariant);
    private static readonly Regex Taskbar = new(@"^(?:20\d{2}[/.\-]\d{1,2}[/.\-]\d{1,2}|\d{1,2}/\d{1,2}/20\d{2})$", RegexOptions.CultureInvariant);
    private static readonly Regex Stamp = new(@"(?:^|\s)(?:\d{4}[/.\-]\d{1,2}[/.\-]\d{1,2}|\d{1,2}/\d{1,2}/\d{4})\s+\d{1,2}:\d{2}(?::\d{2})?\s?(?:[AP]M)?$", RegexOptions.CultureInvariant);
    private static readonly Regex Quoted = new(@"^On\s.{0,10}\d{1,2}.{0,60}|^-{2,}\s*(?:Original Message|原始邮件)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The mail an answer quotes below itself ("On Mon, 14 Dec 2026 at 9:02 AM, Dr Quill wrote:") says what held before.</summary>
    private static List<string> WithoutQuotedMail(List<string> lines, DateTime today)
    {
        for (var at = 2; at < lines.Count; at++)
            if (Quoted.IsMatch(lines[at]) && (lines[at][0] == '-' || Regex.IsMatch(lines[at] + " " + (at + 1 < lines.Count ? lines[at + 1] : ""), @"\bwrote\s*:", RegexOptions.IgnoreCase))
                && lines.Take(at).Any(l => ImageEvents.DatesIn(l, today).Count > 0))
                return lines.Take(at).ToList();
        return lines;
    }

    /// <summary>
    /// The lines without the clock of the status bar, of a lock screen (with the day beside it), of the taskbar and of a camera's stamp, and the day the
    /// screen shows (null when it shows none). A screenshot is often a day or two old (real window 12-24: "12:08 12月23日周三" was offered as an item the day after): what its
    /// notifications say of 今晚 or 明天 counts from the day on the screen.
    /// </summary>
    private static (List<string> Lines, DateTime? Shown) WithoutScreenClocks(List<string> lines, DateTime today, MessageDays days)
    {
        // a day gone by is the screen's when it is written as a phone does, the clock first and no year; "12月20日 14:33" and "22 December 2026" are
        // the rows of a chat, which say when the messages under them were sent
        DateTime? Earlier(string l) => l.Any(char.IsDigit) && !Regex.IsMatch(l, @"20\d{2}") && ImageEvents.OnlyWhen(l)
            && ImageEvents.DatesIn(l, today) is [var (words, on)] && on < today && words.Any(char.IsDigit) ? on : null;
        DateTime? shown = null;
        bool Today(string l) => l.Any(char.IsDigit) && ImageEvents.OnlyWhen(l) && ImageEvents.DatesIn(l, today) is { Count: > 0 } d && d.All(x => x.Date == today && x.Text.Any(char.IsDigit));
        // "12月23日 15:00" at the top of a cut-out notice is an item of today's; a screen's clock is at any minute, or stands under the signal and the network
        bool Screens(string l) => OddMinute(l) || lines.Take(3).Any(x => Signal.IsMatch(x));
        var drop = new HashSet<int>();
        for (var i = 0; i < lines.Count && i < 4; i++)
        {
            if (StatusBar.IsMatch(lines[i])) drop.Add(i);
            else if (Earlier(lines[i]) is { } gone)
            {
                if (ClockFirst.IsMatch(lines[i]) && Screens(lines[i])) (_, shown) = (drop.Add(i), gone);
                else if (!Regex.IsMatch(lines[i], @"\d[:：]\d"))
                    foreach (var k in new[] { i - 1, i + 1 })
                        if (k >= 0 && k < lines.Count && OnlyClock.IsMatch(lines[k]) && Screens(lines[k])) { drop.UnionWith([i, k]); shown = gone; }
            }
            else if (Today(lines[i]) && ImageEvents.TimeOf(lines[i]) is not null && Screens(lines[i]))
            {
                drop.Add(i);
                if (ClockFirst.IsMatch(lines[i])) shown = today;   // taken today: its 明天 needs no question
            }
            else if (Today(lines[i]))
                foreach (var k in new[] { i - 1, i + 1 })
                    if (k >= 0 && k < lines.Count && OnlyClock.IsMatch(lines[k]) && Screens(lines[k])) { drop.UnionWith([i, k]); shown = today; }
        }

        for (var i = Math.Max(4, lines.Count - 2); i < lines.Count; i++)
        {
            if (Stamp.IsMatch(lines[i]) && OddMinute(lines[i]) && ImageEvents.DatesIn(lines[i], today).All(x => x.Date <= today)) drop.Add(i);
            else if (i > 0 && Today(lines[i]) && OnlyClock.IsMatch(lines[i - 1]) && OddMinute(lines[i - 1])) drop.UnionWith([i - 1, i]);
        }

        // the taskbar of a computer, the last line of all: "15:24" / "2026/12/22"
        if (lines.Count > 5 && OnlyClock.IsMatch(lines[^2]) && OddMinute(lines[^2]) && Taskbar.IsMatch(lines[^1]) && ImageEvents.DatesIn(lines[^1], today) is [var (_, at)] && at < today)
        {
            drop.UnionWith([lines.Count - 2, lines.Count - 1]);
            shown = at;
        }

        // a row of a chat may look like a screen's clock ("12月23日 21:14" on that very day): it stays, its messages count from it
        return (lines.Where((_, i) => !drop.Contains(i) || days.Chat && days.IsRow(i)).ToList(), shown);
    }

    // ---------- messages and notifications ----------

    // a number may stand before it: smiling faces are read as digits ("esok 60 8:20 PG"); another clock or a dash may not
    private static readonly Regex CornerClock = new(@"(?<=\S)\s*(?<!\d)(?<![:.–—~-]\s*)(?<!\d[:.]\d{2}\s*)(?<!(?:at|by|from|to|until|till|before|after|pukul|jam)\s*)(?<c>\d{1,2}:\d{2}(?:\s?(?:AM|PM|PG|PTG|TGH|ML))?)(?:\s?[Vv✓√/]{1,3})?$", RegexOptions.CultureInvariant);

    private static readonly Regex DayAndClock = new(
        @"^(?:(?<rel>今天|昨天|前天|today|yesterday|hari\s+ini|semalam)[,，]?|(?:周|星期)[一二三四五六日天])\s*(?:(?:凌晨|早上|上午|中午|下午|晚上)?\s*(?<h>\d{1,2})[:：](?<m>\d{2})(?:\s?[AP]M)?)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AppAndClock = new(
        @"^.{0,24}[·•]\s*(?:\d+\s*(?:秒|分钟|小时|天)前|刚刚|昨天|(?:上午|下午|早上|晚上|凌晨|中午)?\s*\d{1,2}[:：]\d{2})$", RegexOptions.CultureInvariant);

    private static readonly Regex Ago = new(@"\s*\b(?:\d{1,2}\s?(?:s|m|min|h|hr|d)\s+ago|now)$", RegexOptions.CultureInvariant);
    private static readonly Regex AppThenClock = new(@"^(?<a>[A-Z][\w&' ]{1,24}?)\s\d{1,2}:\d{2}(?:\s?[AP]M)?$", RegexOptions.CultureInvariant);

    private static int HourMinute(string clock) => Regex.Match(clock, @"(\d+):(\d+)") is var m
        ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) % 12 * 60 + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;

    /// <summary>
    /// What shows that a picture is a chat: the clocks in the corners of its bubbles (three or more, most at an odd minute, none earlier than the one
    /// above), a day and a clock alone on a line ("昨天22:17"), or two names that come back.
    /// </summary>
    private static (bool Shown, bool Bubbles, Dictionary<int, Match> Corner, HashSet<string> Names) ChatOf(List<string> lines)
    {
        var corner = lines.Select((l, i) => (I: i, M: OnlyClock.Match(l) is { Success: true } o ? o : CornerClock.Match(l))).Where(x => x.M.Success).ToList();
        // a clock at a round minute counts only between two that are not ("明天小组讨论 14:00" beside bubbles of 11:4x keeps its hour)
        var sure = corner.Select(x => (x.I, At: HourMinute(x.M.Groups["c"].Value))).Where(x => x.At % 5 != 0).ToList();
        corner = corner.Where(x => HourMinute(x.M.Groups["c"].Value) is var at && (at % 5 != 0
            || (sure.LastOrDefault(s => s.I < x.I) is { At: > 0 } a ? at >= a.At && at - a.At <= 180 : sure.Count > 0) && (sure.FirstOrDefault(s => s.I > x.I) is { At: > 0 } b ? at <= b.At && b.At - at <= 180 : sure.Count > 0))).ToList();
        var minutes = corner.Select(x => HourMinute(x.M.Groups["c"].Value)).ToList();
        var bubbles = corner.Count >= 3 && sure.Count * 2 >= corner.Count && minutes.Zip(minutes.Skip(1)).Count(p => p.Second < p.First) <= 1;
        var names = lines.Where(Nameable).GroupBy(l => l.TrimStart('~', ' ')).Where(g => g.Count() >= 2).Select(g => g.Key).ToHashSet();
        var shown = bubbles || names.Count >= 2 || lines.Select(l => DayAndClock.Match(l)).Any(d => d.Success && d.Groups["rel"].Success && d.Groups["m"].Success && !d.Groups["m"].Value.EndsWith('0') && !d.Groups["m"].Value.EndsWith('5'));
        return (shown, bubbles, corner.ToDictionary(x => x.I, x => x.M), names);
    }

    /// <summary>
    /// The messages of a chat or the notifications of a lock screen, each a part of its own with the line it begins at; null for a picture that is neither.
    /// Which day a message was sent is for <paramref name="days"/> to say, here it is only cut.
    /// </summary>
    private static List<(List<string>, int)>? Messages(List<string> lines, MessageDays days)
    {
        var headers = lines.Select(l => AppAndClock.IsMatch(l) || Ago.IsMatch(l)).ToList();
        if (headers.Count(h => h) >= 2)
        {
            var notes = new List<(List<string>, int)> { ([], 0) };
            for (var i = 0; i < lines.Count; i++)
            {
                if (days.IsRow(i)) { notes.Add(([], i + 1)); continue; }
                if (!headers[i] && !AppThenClock.IsMatch(lines[i])) { notes[^1].Item1.Add(lines[i]); continue; }
                var name = AppAndClock.IsMatch(lines[i]) ? string.Empty : headers[i] ? Ago.Replace(lines[i], string.Empty) : AppThenClock.Match(lines[i]).Groups["a"].Value;
                notes.Add((name.Length > 0 ? [name] : [], i));
            }

            return notes;
        }

        var (shown, bubbles, corner, names) = ChatOf(lines);
        if (!shown && !days.Chat) return null;

        var parts = new List<(List<string>, int)> { ([], 0) };
        void Next(int at) { if (parts[^1].Item1.Count > 0) parts.Add(([], at)); else parts[^1] = ([], at); }
        for (var i = 0; i < lines.Count; i++)
        {
            if (days.IsRow(i) || OnlyClock.IsMatch(lines[i]))
            {
                Next(i + 1);
                continue;
            }

            // who wrote it; under a full date alone (a mail and a notice have one too) only the line right below it
            var named = Nameable(lines[i]) && Wide(lines[i]) <= 10 && (i == 0 || !Full(lines, i - 1));
            if (names.Contains(lines[i].TrimStart('~', ' ')) || lines[i].StartsWith('~') || named && (shown || days.OnlyChatsSay || i > 0 && days.IsRow(i - 1)))
            {
                Next(i + 1);
                continue;
            }

            var clock = bubbles ? corner.GetValueOrDefault(i) : null;
            if (parts[^1].Item1.Count == 0) parts[^1] = ([], i);
            parts[^1].Item1.Add(clock is null ? days.TextOf(i) : lines[i][..clock.Index].Trim());
            if (clock is not null) Next(i + 1);
        }

        return parts;
    }

    private static bool Nameable(string line) =>
        Wide(line) <= 20 && !line.Any(char.IsDigit) && Regex.IsMatch(line, @"^~?\s*[\p{L}][\p{L}\p{M}.'_ \-]*$") && !ImageEvents.NamesEvent(line);

    private static readonly Regex SectionHead = new(@"^(?:0(?<n>\d)[.、)）]?|(?<n>\d{1,2})[.、)）](?!\d))\s*(?=[^\d\s])", RegexOptions.CultureInvariant);

    /// <summary>"01 桌游之夜 … 时间12月19日 …", "02 草坪电影 …": what stands under a numbered heading belongs to it. Null without two such headings, each with a day below it.</summary>
    private static List<(List<string>, DateTime)>? Sections(List<string> lines, DateTime today)
    {
        var heads = new List<int>();
        for (var i = 0; i < lines.Count; i++)
            if (SectionHead.Match(lines[i]) is { Success: true } m && int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) == heads.Count + 1 && ImageEvents.DatesIn(lines[i], today).Count == 0)
                heads.Add(i);
        if (heads.Count < 2) return null;
        var ends = heads.Skip(1).Append(lines.Count).ToList();
        if (heads.Zip(ends).Count(p => lines.Skip(p.First + 1).Take(p.Second - p.First - 1).Any(l => ImageEvents.DatesIn(l, today).Count > 0)) < 2) return null;
        return [(lines.Take(heads[0]).ToList(), today),
            .. heads.Zip(ends).Select(p => (lines.Skip(p.First).Take(p.Second - p.First).Select((l, k) => k == 0 ? SectionHead.Replace(l, string.Empty) : l).ToList(), today))];
    }

    // ---------- whole sentences ----------

    private static int Wide(string line) => line.Sum(ch => ch >= 0x2E80 ? 2 : 1);

    private static readonly Regex Open = new(
        @"[,，、\-–—(（]$|(?<![A-Za-z])(?:to|on|at|from|in|the|of|and|or|for|with|by|an?|is|are|be|will|has|have|been|not|your|our|this|that|before|after|until|pada|di|ke|dan|atau|yang|untuk|adalah|dari|hingga)$|(?:在|于|到|至|的|和|与|及|或|由|为|将|请|从|把|被|向|对)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Closed = new(@"[。.!！?？;；:：…]$", RegexOptions.CultureInvariant);
    private static readonly Regex HalfFirst = new(@"^[AP]\.?M\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex EndsWithWhen = new(@"(?:\d{1,2}[:：.]\d{2}(?:\s*[ap]\.?m\.?)?|\d\s*[ap]\.?m\.?|(?<!\d)20\d{2}|\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|ma[rcy]|apr|mei|ju[nl]|aug|ogos|sep|o[ck]t|nov|d[ei][cs])[a-z]*|[日号点半]|[)）])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex BareClock = new(@"(?<![\d:])\d{1,2}[:.]\d{2}$", RegexOptions.CultureInvariant);

    // what begins a line of its own: a mark or a number of a list, a label, a name in a chat
    private static readonly Regex Starts = new(
        @"^(?:[-•*·●○▪■◆>~@【\[]|[①-⑳]|\d{1,2}\s*[.、)）](?!\d)|0\d\s|[（(]\s*\d{1,2}\s*[)）])"
        + @"|^[^\s:：，,。]{1,12}(?:\s[^\s:：，,。]{1,12}){0,2}\s*[:：](?!\d{2})|^(?:时间|日期|地点|地址|集合|返回|报名|备注|费用|主讲|对象|date|time|venue|place|when|where|what|who|note|tarikh|masa|tempat)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What the others answer in a chat, and what to bring ("记得带U盘"), is no end of the sentence above it.</summary>
    private static readonly Regex Reply = new(@"^(?:记得|别忘)|^(?:收到|好[的滴呀啊]?|可以|行|嗯+|哦+|明白|了解|知道了|没问题|谢谢[\u4e00-\u9fff]{0,2}|辛苦了|ok(?:ay)?|sure|noted|will\s+do|got\s+it|thank(?:s|\s+you)(?:\s+\w+)?|see\s+you|baik|terima\s+kasih)[\s!！。.~～👌👍🙏]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The lines of one sentence put together, and a paragraph cut into its sentences.</summary>
    private static List<string> Whole(List<string> lines, DateTime today, int full = 20)
    {
        var made = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            var (whole, joined) = (lines[i], false);
            while (i + 1 < lines.Count && whole.Length < 400 && GoesOn(lines, i, whole, today, full))
            {
                i++;
                var tight = whole[^1] >= 0x2E80 && lines[i][0] >= 0x2E80 || whole.EndsWith('-') && char.IsLetter(lines[i][0]);
                whole = whole.EndsWith('-') && char.IsLower(lines[i][0]) ? whole[..^1] + lines[i] : whole + (tight ? string.Empty : " ") + lines[i];
                joined = true;
            }

            made.AddRange(joined ? Sentences(whole) : [whole]);
        }

        return made;
    }

    /// <summary>Line <paramref name="i"/>, the last of <paramref name="whole"/>, was broken because it was full, not because the sentence ended.</summary>
    private static bool GoesOn(List<string> lines, int i, string whole, DateTime today, int full)
    {
        var (line, next) = (lines[i], lines[i + 1]);
        if (BareClock.IsMatch(line) && HalfFirst.IsMatch(next)) return true;
        // "15 December 2026 10:00-11:00" over "Group presentation": a line that ends with its hour or its day is whole, unless the sentence goes on in small letters
        if (EndsWithWhen.IsMatch(line) && (next[0] >= 0x2E80 || char.IsUpper(next[0]) && !HalfFirst.IsMatch(next))) return false;
        if (Closed.IsMatch(line) || Greeting.IsMatch(line) || Starts.IsMatch(next) || Reply.IsMatch(next)) return false;
        // "CAT304W Group Innovation Project" over "Week 9 online class": the course by its name is a heading, and what is on stands under it
        if (CourseHeading.IsMatch(line) && (next[0] >= 0x2E80 || char.IsUpper(next[0]))) return false;
        // two items under each other, each with its own day and hour, are two items
        var (here, there) = (ImageEvents.DatesIn(line, today).Count > 0, ImageEvents.DatesIn(next, today).Count > 0);
        var (hour, nextHour) = (ImageEvents.TimeOf(whole) is not null, ImageEvents.TimeOf(next) is not null);
        if (full > 20 && !Full(lines, i, full)) return false;   // a pasted text: only what a full line broke
        if (Open.IsMatch(line)) return !(here && hour && there && nextHour) || Regex.IsMatch(line, @"(?:to|from|and|or|到|至|从|和)$", RegexOptions.IgnoreCase);
        if (here && there || hour && nextHour) return false;
        return Full(lines, i, full) && Wide(next) <= Wide(line) * 1.25;
    }

    private static readonly Regex CourseHeading = new(@"^[A-Z]{2,5}\s?\d{3,4}[A-Z]?\s*[:：–-]?(?:\s+(?:[A-Z][\w&'()-]*|of|and|the|for|to|in|on|with|&))+$", RegexOptions.CultureInvariant);

    /// <summary>As long as the longest line close by, long enough to have been full, and not ended by the writer.</summary>
    private static bool Full(List<string> lines, int i, int full = 20)
    {
        var near = Enumerable.Range(Math.Max(0, i - 3), Math.Min(lines.Count, i + 4) - Math.Max(0, i - 3)).Max(k => Wide(lines[k]));
        return Wide(lines[i]) >= full && Wide(lines[i]) >= near * 0.82 && !Closed.IsMatch(lines[i]);
    }

    private static readonly Regex Greeting = new(@"^(?:dear|hi|hello|hey|salam|assalamualaikum)\b.{0,40}[,，]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SentenceEnd = new(
        @"(?<=[。！？])\s*(?=\S)|(?<=[A-Za-z0-9)\]][.!?])(?<!(?:^|[\s(])(?:Dr|Mr|Mrs|Ms|Prof|En|Pn|No|St|vs|Rm|Ts|Assoc|approx|[A-Z])\.)\s+(?=[A-Z0-9])",
        RegexOptions.CultureInvariant);

    private static IEnumerable<string> Sentences(string whole) => SentenceEnd.Split(whole).Select(s => s.Trim()).Where(s => s.Length > 0);

    // ---------- a correction ----------

    private const string ClockEn = @"\d{1,2}(?:[.:]\d{2})?\s*(?:[ap]\.?m\.?)?";
    private const string ClockZh = @"(?:(?:凌晨|早上|上午|中午|下午|晚上)\s*)?(?:\d{1,2}[:：]\d{2}|(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*点(?:半|一刻|三刻|\d{1,2}分?)?)";

    private static readonly Regex NowNotWas = new(
        $@"(?<![\d.:])(?<now>{ClockEn})\s*[,，]?\s*(?:and\s+)?not\s+(?:at\s+)?(?<was>{ClockEn})(?![\d:])|(?<now>{ClockZh})\s*[,，]?\s*(?:而)?不是\s*(?<was>{ClockZh})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WasThenNow = new(
        $@"(?<!是)不是\s*(?<was>{ClockZh})\s*[,，]?\s*(?:而?是|改成|改到)\s*(?<now>{ClockZh})|\bnot\s+(?<was>{ClockEn})\s*[,，]?\s*(?:but|it'?s|its)\s+(?<now>{ClockEn})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Sorry, it's 3.30pm, not 2.30": what the messages above it have at that hour is at the new one (the message itself and one that quotes it).</summary>
    private static void Correct(List<List<string>> parts, DateTime today)
    {
        var at = parts.SelectMany((p, i) => p.Select((_, k) => (Part: i, Line: k))).ToList();
        foreach (var (here, n) in at.Select((x, n) => (x, n)))
        {
            var line = parts[here.Part][here.Line];
            if ((NowNotWas.Match(line) is { Success: true } a ? a : WasThenNow.Match(line)) is not { Success: true } m) continue;
            if (Read(m.Groups["now"].Value) is not { } now || Read(m.Groups["was"].Value) is not { } was) continue;
            DateTime? of = null;
            foreach (var (i, k) in at.Take(n).Reverse())
            {
                var above = parts[i][k];
                if (ImageEvents.TimeOf(above) is not { } old || !SameHour(old.Start, was)) continue;
                var days = ImageEvents.DatesIn(above, today);
                if (days.Count == 0 && k > 0) days = ImageEvents.DatesIn(parts[i][k - 1], today);
                if (days.Count == 0 || of is { } first && first != days[0].Date) continue;
                of = days[0].Date;
                // the half of the day the new hour does not say is the old one's
                var said = now.Sure ? now.Hhmm : string.CompareOrdinal(old.Start, "12:00") >= 0 && string.CompareOrdinal(now.Hhmm, "12:00") < 0 ? Later(now.Hhmm) : now.Hhmm;
                parts[i][k] = above.Replace(old.Text, " " + said + (old.EndAssumed ? string.Empty : "-" + Moved(old.End, old.Start, said)) + " ", StringComparison.Ordinal).Trim();
            }
        }
    }

    private static (string Hhmm, bool Sure)? Read(string clock)
    {
        var c = clock.Trim().TrimEnd('.');
        var sure = Regex.IsMatch(c, @"[ap]\.?m|凌晨|早上|上午|中午|下午|晚上", RegexOptions.IgnoreCase);
        // "三点" alone is no clock to the readers of times: read as an afternoon's, then the half is taken off again
        if (!sure && c.Contains('点') && ImageEvents.TimeOf("下午" + c) is { } half && int.Parse(half.Start[..2], CultureInfo.InvariantCulture) is var h12 and >= 12)
            return ($"{h12 - 12:00}{half.Start[2..]}", false);
        if (ImageEvents.TimeOf(c) is { } t) return (t.Start, sure);
        return Regex.Match(c, @"^(\d{1,2})(?:[.:](\d{2}))?$") is { Success: true } m && int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) is var h and < 24
            ? ($"{h:00}:{(m.Groups[2].Success ? m.Groups[2].Value : "00")}", h > 12) : null;
    }

    private static bool SameHour(string start, (string Hhmm, bool Sure)? was) =>
        was is { } w && (start == w.Hhmm || !w.Sure && Later(w.Hhmm) == start);

    private static string Later(string hhmm) => $"{(int.Parse(hhmm[..2], CultureInfo.InvariantCulture) + 12) % 24:00}{hhmm[2..]}";

    private static string Moved(string end, string start, string to)
    {
        static int Min(string t) => int.Parse(t[..2], CultureInfo.InvariantCulture) * 60 + int.Parse(t[3..5], CultureInfo.InvariantCulture);
        var at = Math.Min(23 * 60 + 59, Min(to) + Math.Max(0, Min(end) - Min(start)));
        return $"{at / 60:00}:{at % 60:00}";
    }
}
