using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>12-24, realistic pictures: the items of a picture, found part by part (<see cref="PictureLines"/>), with a name and a place a student would write.</summary>
public static partial class ImageEvents
{
    /// <summary>
    /// The dated items of a text. <paramref name="kind"/>: "image" for a picture's words, which are first put into whole sentences and taken message by
    /// message; "text" for a pasted or typed one, read as it stands. Design 48, 4-9: 明天, 周五, 下周三 in a message of a picture are counted from the day
    /// that message was sent; <paramref name="sent"/> is what is known about it.
    /// </summary>
    public static ImageEventScan Find(string imageText, DateTime today, string kind = "image", PictureDays? sent = null)
    {
        var lines = (imageText ?? string.Empty).Replace("\r\n", "\n").Split('\n');
        var clocked = lines.Select(ClockOfNight).ToArray();
        if (lines.SequenceEqual(clocked)) return FindParts(imageText ?? string.Empty, today, kind, sent);
        // the readers of clocks know 12:00; the card quotes the line as it was written
        ImageEventCandidate Quoted(ImageEventCandidate c) => c with
        {
            SourceLine = Enumerable.Range(0, lines.Length).Where(i => lines[i] != clocked[i]).Aggregate(c.SourceLine, (s, i) => s.Replace(clocked[i].Trim(), lines[i].Trim(), StringComparison.Ordinal)),
        };
        var scan = FindParts(string.Join('\n', clocked), today, kind, sent);
        var all = scan.All.Select(Quoted).ToList();
        return scan with { First = all.FirstOrDefault(), Futures = all, Past = scan.Past is { } past ? Quoted(past) : null, Undated = scan.Undated.Select(Quoted).ToList() };
    }

    /// <summary>"今晚12点" as "今晚12:00", "tonight at 12" as "tonight at 12:00 am"; any other line as it is.</summary>
    private static string ClockOfNight(string line) => SpokenTimes.NightTwelve(line) is not { } night ? line
        : Regex.Replace(Regex.Replace(line, @"(?:12|十二)\s*[点时]\s*(?:整|半|一刻|三刻|[0-5]?\d\s*分?)?", "12:" + night.Time[3..]),
            @"(?<=\btonight\s*,?\s+(?:(?:at|by|before)\s+)?)(?:12(?:[:.]\d{2})?(?:\s*(?:a\.?m\b\.?|midnight\b))?|midnight\b)|\b(?:12(?:[:.]\d{2})?(?:\s*(?:a\.?m\b\.?|midnight\b))?|midnight)(?=\s+tonight\b)", $"12:{night.Time[3..]} am", RegexOptions.IgnoreCase);

    private static readonly Regex DayLabel = new(@"^(?:date|day|when|tarikh|hari|日期|星期|时间)\s*[:：]\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24: "Thursday" on a line of its own beside a written date ("17 December 2026" above or under it, or with only the hour between) says that day once
    /// more: the written date counts and the weekday's line goes. Left there, it was joined to a long title above it as the rest of a sentence, and the
    /// notice gave two items, one of them a week early. A weekday that is not that date's goes onto the date's line, where the two are asked about.
    /// </summary>
    internal static List<string> WithoutLoneWeekdays(List<string> lines, DateTime today)
    {
        DayOfWeek? Lone(string line) => RelativeDates.WeekdayNamed(DayLabel.Replace(line, string.Empty).Trim(' ', ',', '，', '.', '。', '(', ')', '（', '）', '-', '–', '|', '/'));
        if (!lines.Any(l => l.Length <= 24 && Lone(l) is not null)) return lines;
        var made = new List<string>(lines);
        // a line that is a written date, with or without its hour, and nothing else
        DateTime? Written(int k)
        {
            if (k < 0 || k >= made.Count || made[k].Length > 60) return null;
            var line = DayLabel.Replace(made[k], string.Empty);
            return DatesIn(line, today).Where(d => d.Text.Any(char.IsDigit)).ToList() is [var one] && !WithoutWhen(line.Replace(one.Text, " ", StringComparison.Ordinal)).Any(char.IsLetter) ? one.Date : null;
        }

        bool OnlyHour(int k) => k >= 0 && k < made.Count && TimeOf(made[k]) is not null && !WithoutWhen(DayLabel.Replace(made[k], string.Empty)).Any(char.IsLetter);
        for (var i = made.Count - 1; i >= 0; i--)
        {
            if (made[i].Length > 24 || Lone(made[i]) is not { } day) continue;
            var (above, under) = (Written(i - 1), Written(i + 1));
            bool Hour(int k) => k < made.Count && TimeOf(made[k]) is not null;
            if (above?.DayOfWeek == day || under?.DayOfWeek == day) made.RemoveAt(i);
            // "12月17日 / 下午5点半到7点 / 星期四"; with an hour after it, it begins something new
            else if (above is null && OnlyHour(i - 1) && !Hour(i + 1) && Written(i - 2)?.DayOfWeek == day) made.RemoveAt(i);
            // "Thursday / 5.30pm to 7pm / 17 December 2026": the date stands where the weekday did, over its hour
            else if (under is null && OnlyHour(i + 1) && !Hour(i + 3) && Written(i + 2)?.DayOfWeek == day) { made[i] = made[i + 2]; made.RemoveAt(i + 2); }
            else if (under is not null && RelativeDates.WeekdayOnLine(made[i + 1]) is null) { made[i + 1] = made[i] + " " + made[i + 1]; made.RemoveAt(i); }
            else if (above is not null && RelativeDates.WeekdayOnLine(made[i - 1]) is null) { made[i - 1] += " " + made[i]; made.RemoveAt(i); }
        }

        return made;
    }

    private static ImageEventScan FindParts(string imageText, DateTime today, string kind, PictureDays? sent)
    {
        today = today.Date;
        var parts = kind == "image" ? PictureLines.Parts(imageText, today, sent) : PictureLines.PastedParts(imageText, today)
            ?? (kind == "text" && (imageText.Contains('\n') || Greeted.IsMatch(imageText) || SpokenTimes.NightTwelve(imageText) is not null) ? [new PicturePart(imageText, today)] : []);
        if (parts.Count == 0) return AtNight(FindIn(imageText, today, kind), today);
        var all = string.Join("\n", parts.Select(p => p.Text));
        // an English date with no year takes it from the nearest one written with a year, in whatever part that stands
        var whole = parts.Count > 1 ? Everything(FindIn(all, today, kind)) : [];
        var (futures, pasts, undated) = (new List<ImageEventCandidate>(), new List<ImageEventCandidate>(), new List<ImageEventCandidate>());
        DateTime? dateOnly = null;
        ImageEventCandidate? undatedPast = null;
        var dayLines = new List<(DateTime Date, string Line)>();
        // the course a chat or a list is about stands at its head ("ABC123 Class Group") and is meant in every message, unless another is named somewhere
        var course = parts.Count > 1 && CourseCodes.All(all) is [var only] && CourseCode.IsMatch(parts[0].Text) ? only : null;
        var onlyCourse = CourseCodes.All(all) is [var one] ? one : null;
        foreach (var part in parts)
        {
            var scan = FindIn(part.Text, part.Day, kind);
            // a poster gives its day in one corner and its hour in another: one of each, and no other
            if (Everything(scan).All(c => c.Start.Length == 0) && scan.Undated is [var day] && OneHour(part.Text) is { } hour)
                scan = FindIn(part.Text.Replace(day.SourceLine, day.SourceLine + " " + hour, StringComparison.Ordinal), part.Day, kind);
            dateOnly ??= scan.DateOnly;
            dayLines.AddRange(scan.DateOnlyLines);
            // a room named like an event ("Meeting Room 3", "Exam Hall B") is no name for what happens there: the names come from the text without the rooms
            var items = Everything(scan);
            var named = Everything(FindIn(Somewhere.Replace(part.Text, m => NoRoom.IsMatch(m.Groups["p"].Value) ? m.Value : m.Groups["seat"].Value.Length > 0 ? " " + m.Groups["seat"].Value : " "), part.Day, kind));
            for (var i = 0; i < items.Count; i++)
                if ((named.Count == items.Count ? named[i] : named.FirstOrDefault(n => n.Words == items[i].Words && n.Start == items[i].Start)) is { } n
                    && n.Words == items[i].Words && n.Start == items[i].Start && !IsFallback(n.Title)) items[i] = items[i] with { Title = n.Title };
            foreach (var c in WithOwnPlaces(items, part.Text).Select(c => Dressed(c, part.Text)))
            {
                if (c.Date <= today && Told.IsMatch(c.SourceLine)) continue;
                // only a written date takes its year from elsewhere; "tonight" with no hour keeps the day of its message
                var known = c.YearAssumed && c.Words.Any(char.IsDigit) ? whole.FirstOrDefault(w => w.Words == c.Words && w.Start == c.Start) : null;
                var made = known is null ? c : c with { Date = known.Date, YearInImage = known.YearInImage };
                // the address of an online class often comes in the message after it
                if (course is not null && !ReferenceEquals(part, parts[0]) && !CourseCode.IsMatch(made.Title) && !IsFallback(made.Title)) made = made with { Title = Cut(course + " " + made.Title) };
                if (parts.Count > 1 && made is { Link: null, LinkChoices.Count: 0 }) made = WithLink(made, all);
                // counted from that message's own day; in a picture that does not say which day, the question goes with it (design 48, 4-9)
                made = part.Settled(made) ?? (part.Day != today && made.Basis == "today" ? made with { Basis = "row" } : made);
                made = AtNight(Named(made, part.Text.Split('\n'), onlyCourse));
                // 4-9: "本周三" of a message whose day is asked about may be past or not; "昨天" is, whichever day it was sent
                var gone = made.Date < today && (made.Sent is null || Before.IsMatch(made.Words));
                // a message's 明天 that has passed since is said to have (T9), not "no dated item"
                if (gone && made.Start.Length == 0 && part.Days is { Chat: true }) undatedPast ??= made;
                if (!gone || made.Start.Length > 0) (made.Start.Length == 0 ? undated : gone ? pasts : futures).Add(made);
            }
        }

        // a week's timetable ("周一 9:00 …", "周三 …", "周五 …") is no message: its days are counted from today, as before
        if (kind == "image" && !parts.Any(p => p.Days is { Chat: true })
            && futures.Concat(undated).Where(c => c.Sent is not null && WeekdayName.IsMatch(c.Words)).Select(c => c.Date.DayOfWeek).Distinct().Count() >= 3)
            foreach (var of in new[] { futures, undated })
                for (var k = 0; k < of.Count; k++) of[k] = of[k] with { Sent = null };

        // a class that is off is nothing to add, as long as the picture has something else
        if (futures.Any(c => !CalledOff(c.SourceLine))) futures.RemoveAll(c => CalledOff(c.SourceLine));
        var merged = Merge(futures);
        undated.RemoveAll(c => c.Date < today && c.Sent is null || CalledOff(c.SourceLine));
        return new ImageEventScan(merged.FirstOrDefault(), merged.Count, merged.Count == 0 ? dateOnly : null,
            Merge(pasts).FirstOrDefault() ?? (merged.Count == 0 && undated.Count == 0 ? undatedPast : null), merged) { Undated = undated, DateOnlyLines = dayLines };
    }

    private static readonly Regex Before = new(@"^(?:昨|前天|上)|yesterday|^last\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // 今晚12点前交, "due tonight at 12"; not 交流会
    private static readonly Regex HandedIn = new(@"交(?!流|通|换|友|往|响|谊)|截止|截至|\bdue\b|\bdeadline\b|\bsubmi(?:t|ssion)|\bhand\s+in\b|\bcloses?\b|\bhantar\b|\btarikh\s+akhir\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Ruling of 12-24, the same function as for typed words: "今晚12点" in a picture or a pasted notice is the end of that day. What is to be handed in is
    /// due that day at 23:59, anything else begins at 00:00 of the next one (<see cref="NightOf"/> says it).
    /// </summary>
    internal static ImageEventCandidate AtNight(ImageEventCandidate c)
    {
        if (SpokenTimes.NightTwelve(c.SourceLine) is not { } night || c.Start.Length > 0 && (c.Start[..2] is not ("12" or "00") || c.Start[3..] != night.Time[3..])) return c;
        var (day, time) = SpokenTimes.OnNight(night, c.Date, night.Before || HandedIn.IsMatch(c.SourceLine));
        return c with { Date = day, Start = time, End = IntentFrame.HourOn(time), EndAssumed = true, AmPmUnclear = false };
    }

    private static ImageEventScan AtNight(ImageEventScan scan, DateTime today)
    {
        var (items, moved) = (Everything(scan), Everything(scan).Select(AtNight).ToList());
        if (items.SequenceEqual(moved)) return scan;
        var futures = moved.Where(c => c.Start.Length > 0 && c.Date >= today).OrderBy(c => c.Date).ThenBy(c => c.Start, StringComparer.Ordinal).ToList();
        return new ImageEventScan(futures.FirstOrDefault(), futures.Count, futures.Count == 0 ? scan.DateOnly : null, moved.LastOrDefault(c => c.Start.Length > 0 && c.Date < today), futures) { Undated = moved.Where(c => c.Start.Length == 0).ToList() };
    }

    /// <summary>The words "今晚12点" an item stands on when they put it on the day after the one written; null for any other item.</summary>
    internal static string? NightOf(ImageEventCandidate c) => SpokenTimes.NightTwelve(c.SourceLine) is { } night && c.Start == night.Time ? night.Text : null;

    /// <summary>The line says when something was written, not when it takes place ("by Dr Quill Monday, 21 December 2026, 5:45 PM", "2026年12月15日20:26发表于学校").</summary>
    private static readonly Regex Told = new(@"发表于|发布于|发布者|发布时间|\bposted\b|\bpublished\b|\bby\s+(?:Dr|Prof|Mr|Mrs|Ms)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A place on a line of its own between two items is that of the one above it, not of what comes after.</summary>
    private static List<ImageEventCandidate> WithOwnPlaces(List<ImageEventCandidate> items, string part)
    {
        var lines = part.Split('\n');
        var labels = Enumerable.Range(0, lines.Length).Where(k => Place.IsMatch(lines[k])).ToList();
        if (items.Count < 2 || labels is not [var label] || Place.Match(lines[label]).Groups["p"].Value.Trim() is not { Length: > 0 } where) return items;
        int At(ImageEventCandidate c) => Array.FindIndex(lines, l => l.Length > 0 && c.SourceLine.StartsWith(l, StringComparison.Ordinal));
        return items.Any(c => At(c) is >= 0 and var k && k < label) ? items.Select(c => At(c) > label && c.Place == where ? c with { Place = null } : c).ToList() : items;
    }

    private static List<ImageEventCandidate> Everything(ImageEventScan scan) =>
        [.. scan.All, .. scan.Past is { } past ? new[] { past } : [], .. scan.Undated];

    private static readonly Regex Off = new(@"(?<=课|考|考试|测验|会|会议|讲座|活动|班|已|被|临时|全部|均|都|宣布)\s*取消|取消(?=\s*(?:了|[。，,！!；;]|$))|停课|不上课|\bcancell?ed\b|\b(?:di)?batal(?:kan)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex NotOff = new(@"(?:不|没有?|未|别)(?:会|被)?取消|(?:如|若|如需|要是|想)[^，,。]{0,8}取消|\bcancell?ed\s+(?:if|unless)\b|\bif\b[^.]*\bcancell?ed|\bnot\s+(?:been\s+)?cancell?ed|\btidak\s+(?:di)?batal", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The line says that what it names does not take place; one that also says when it is held instead is a move, not this.</summary>
    internal static bool CalledOff(string line) => (Off.IsMatch(line) || NotHeld.IsMatch(line)) && !NotOff.IsMatch(line) && !MovedTo.IsMatch(line) && !MakeUpOn.IsMatch(line);

    /// <summary>The line holds a day or an hour and nothing else.</summary>
    internal static bool OnlyWhen(string line) => !WithoutWhen(line).Any(char.IsLetterOrDigit);

    private static readonly Regex Poster = new(@"^[A-Z][A-Z'&!]*(?: [A-Z][A-Z'&!]*)+$", RegexOptions.CultureInvariant);

    private static string? OneHour(string text)
    {
        var lines = text.Split('\n');
        if (!Poster.IsMatch(lines[0])) return null;
        var hours = lines.Select(TimeOf).Where(t => t is not null).Select(t => t!.Value.Text.Trim()).Distinct().ToList();
        return hours.Count == 1 ? hours[0] : null;
    }

    private const string RoomKind = "(?:Computer|Lecture|Exam|Examination|Main|Meeting|Seminar|Discussion|Tutorial|Function|Multipurpose|Study)";
    private const string RoomNo = @"(?:[A-Z]{0,2}\d{1,3}(?:[.\-]\d{1,3})?[A-Z]?|[A-Z])(?![A-Za-z0-9])";

    // "12:00在操场", "10点在第二教学楼305": the place begins after 在
    private static readonly Regex Somewhere = new(
        $@"(?<![A-Za-z])(?<p>(?:{RoomKind}\s+)*(?:Room|Hall|Theatre|Studio|Auditorium|Block)\s+{RoomNo}(?:\s*\((?:level|aras|floor)\s*\d+\))?|{RoomKind}\s+Lab\s+{RoomNo}|(?<=\b(?:in|at)\s+)Lab\s+{RoomNo}"
        + $@"|(?:Dewan|Bilik|Makmal)\s+(?:(?:Kuliah|Tutorial|Seminar|Mesyuarat|Komputer)\s+)?{RoomNo}(?:,\s*Aras\s+\d+)?)(?<seat>(?:.{{0,60}}?\bSeat\s+\d{{1,4}})?)"
        + @"|(?<=^|[，,、；;:：\s在到于日点分\d)）])(?![点时分日号]?[在于到])(?<p>[一二三四五六七八九十\d]{1,2}教\s*[A-Za-z]?\d{2,4}|[\u4e00-\u9fff]{0,6}?(?:操场|体育馆|体育场|草坪|广场|报告厅|机房|教室|教学楼|艺术楼|活动中心|图书馆|食堂|实验室|会议室|[东南西北]门|校门)(?:主席台|看台|门口)?前?\s*(?:[A-Za-z]?\d{2,4}\s*室?)?)(?=\s*(?:集合|集中|开(?!放)|上课|举行|见|[，,。；;?？]|$))",
        RegexOptions.CultureInvariant);

    private static readonly Regex Greeted = new(@"^(?:@\s*(?:所有人|全体成员|all|everyone)\s*[,，]?\s*|(?:各位)?(?:同学|老师|家长)们?(?:你好|您好|好)?\s*[,，！!：:]\s*|大家好?\s*[,，！!：:]\s*|那就?\s+|(?:updated\s+)?invitation\s*[:：]\s*|(?:hi|hello|dear)\s+(?:all|everyone|class)\s*[,，]?\s*)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SetTail = new(@"\s*(?:(?:安排|定|设|放)[在于]|将?于|将?在|时间为?|见)\s*$|\s*[:：\-–]\s*(?:change\s+of|new\s+(?:date|time|venue)|rescheduled|postponed|改期|调课|(?:时间|地点)(?:变更|调整)).*$", RegexOptions.CultureInvariant);
    private static readonly Regex NoRoom = new(@"^(?:请|各|不得|不要|别|勿)|打扫|清洁|参观|进入|参加|打开|关闭|借用|归还|离开", RegexOptions.CultureInvariant);
    private static readonly Regex AtThe = new(@"\b(?:at|in)\s+(?:the\s+)?(?<p>(?:(?:main|law|science|campus|student|sports|computer|chemistry|physics|\d(?:st|nd|rd|th)\s+floor\s+of\s+the)\s+)?(?:library|gym|gymnasium|caf[eé]|cafeteria|canteen|stadium|courtyard|lobby|auditorium|foyer|student\s+cent(?:re|er)|sports\s+cent(?:re|er)))\b(?<seat>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex HeadLeft = new(@"^(?:在|于|前|之前|以前)\s+(?=\S)", RegexOptions.CultureInvariant);

    // "Please be informed that the final examination for …"
    private static readonly Regex Informed = new(
        @"^(?<c>[A-Z]{2,4}\s?\d{3}[A-Z]?\s+)?(?:(?:please|kindly)\s+(?:be\s+(?:informed|advised|reminded)|take\s+note|note)\s+(?:that\s+)?|(?:this|it)\s+is\s+to\s+inform\s+(?:\w+\s+){0,2}that\s+|we\s+(?:would\s+like\s+to|wish\s+to|are\s+pleased\s+to)\s+(?:inform|announce)\s+(?:you\s+)?(?:that\s+)?)(?:the\s+|your\s+)?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The words that stand before the day and the hour of a Chinese sentence, when they are the name of something: three characters to twenty, no mark in them, nobody addressed.</summary>
    private static string? NamedBefore(ImageEventCandidate c)
    {
        var at = c.Words.Length > 0 ? c.SourceLine.IndexOf(c.Words, StringComparison.Ordinal) : -1;
        if (at < 3) return null;
        var head = c.SourceLine[..at].Trim();
        return head.Length is >= 3 and <= 20 && head.Count(SearchTerms.IsCjk) >= 3 && !NotName.IsMatch(head) && !NoticeOnly.IsMatch(head) && DatesIn(head, c.Anchor).Count == 0 && TimeOf(head) is null ? head : null;
    }

    private static readonly Regex NotName = new(
        @"[，,。；;：:！!？?【】\[\]\n]|^(?:我|你|他|她|它|咱|大家|各位|请|让|小组(?!展示|讨论|汇报|作业|报告|项目|会|答辩|演讲)|全班|班长|同学|老师|学校|学院|因|由于|为|如|若|经|根据|兹|现|将|本|该|在|从|到|第)|(?:在|于|是|到|为|将|定|改|请|和|与|跟|的|了|就|都|要|会在|安排)$",
        RegexOptions.CultureInvariant);

    private static readonly Regex NewRoom = new(@"^\s*(?:to|→|->|改[到为至]|换[到成]|调[到至])\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // what is left of a building's number: "停水通知 5"
    private static readonly Regex LoneDigit = new(@"(?<=[\u4e00-\u9fff]{3})\s+\d$", RegexOptions.CultureInvariant);

    /// <summary>The lines of a pasted notice as its items were read from: a copied chat without the clocks of its messages, each dated sentence on its own.</summary>
    internal static IReadOnlyList<string> NoticeLines(string notice, DateTime today) =>
        PictureLines.PastedParts(notice, today)?.SelectMany(p => p.Text.Split('\n')).ToList() ?? WorkNow.Lines(notice);

    private static readonly Regex SeatNo = new(@"\bSeat\s+\d{1,4}\b", RegexOptions.CultureInvariant);

    // the mark in front of a line, read as a letter ("m Room booking confirmed", "手 手机也能拍大片")
    private static readonly Regex IconLetter = new(@"^(?:[a-z]\s+(?=[A-Z])|([\u4e00-\u9fff])\s+(?=\1))", RegexOptions.CultureInvariant);

    // "project demo has been set for", "form must reach the office by": the name stands before the verb
    private static readonly Regex VerbTail = new(@"(?<=\S{3}.*)\s+(?:(?:has|have|had)\s+been|(?:is|are|will|must|should|hendaklah|perlu|mesti|akan)\b(?=\s+\w)).*$|\s+(?:by|on|at|in|for|from|to)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ToReader = new(@"^(?:请|记得|不要|别|务必|迟到|提前|准时|携带|带[上好齐]|有事|都要|不得|逾期|过时)", RegexOptions.CultureInvariant);
    private static readonly Regex WhName = new(@"^(?:what|how|why|who|where|when|which)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HalfLeft = new(@"[\s,，]+(?:pagi|petang|malam|tengah\s?hari|online|dalam\s+talian)\s*(?=$|[,，])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The place a line names, where the rules for a pasted notice found none or only a part of it, and the name without it and without the words around it.</summary>
    private static ImageEventCandidate Dressed(ImageEventCandidate c, string part)
    {
        var lines = part.Split('\n');
        var own = Array.IndexOf(lines, c.SourceLine);
        var seen = Somewhere.Match(c.SourceLine);
        // "moved from Exam Hall B to Exam Hall C": the last one holds
        if (seen.Success && seen.NextMatch() is { Success: true } then && NewRoom.IsMatch(c.SourceLine[(seen.Groups["p"].Index + seen.Groups["p"].Length)..then.Groups["p"].Index])) seen = then;
        if (seen.Success && NoRoom.IsMatch(seen.Groups["p"].Value)) seen = Match.Empty;
        // under it: in the next line, or alone on the one after
        for (var k = own + 1; !seen.Success && string.IsNullOrWhiteSpace(c.Place) && own >= 0 && k <= own + 2 && k < lines.Length && DatesIn(lines[k], c.Anchor).Count == 0; k++)
            if (Somewhere.Match(lines[k]) is { Success: true } next && !NoRoom.IsMatch(next.Groups["p"].Value) && (k == own + 1 || next.Length >= lines[k].Trim(' ', '.', '。').Length)) seen = next;
        // "at the library", and the whole of a place of which the label's rule kept a part ("Tempat: Dewan Kuliah A, Aras 1")
        if (!seen.Success && string.IsNullOrWhiteSpace(c.Place)) seen = AtThe.Match(c.SourceLine);
        if (!seen.Success && c.Place is { Length: >= 2 } part0) seen = lines.Select(l => Somewhere.Match(l)).FirstOrDefault(m => m.Success && m.Groups["p"].Value.StartsWith(part0, StringComparison.OrdinalIgnoreCase)) ?? seen;
        var room = seen.Success ? seen.Groups["p"].Value.Trim() : null;
        var place = room is not null && (string.IsNullOrWhiteSpace(c.Place) || room.Contains(c.Place, StringComparison.OrdinalIgnoreCase)) ? room : c.Place;
        if (place == room && room is not null && Regex.Match(seen.Groups["seat"].Value, @"Seat\s+\d+") is { Success: true } seat) place += ", " + seat.Value;

        var title = c.Title;
        // a line with a day and no hour is a sentence more often than a heading: its own words name it ("Form LI-01 must reach the office not later than 15 January")
        if (c.Start.Length == 0 && !c.SourceLine.Contains(title.Split(' ')[^1], StringComparison.OrdinalIgnoreCase)
            && Tidy(VerbTail.Replace(ShortWeekday.Replace(WithoutWhen(c.SourceLine), " "), string.Empty)) is { Length: >= 2 and <= 60 } mine && !NoticeOnly.IsMatch(mine) && !Narrative.IsMatch(mine)) title = mine;
        // 「明天小组讨论」: the word its day was read from has its own field
        if (!c.Words.Any(char.IsDigit) && title.StartsWith(c.Words, StringComparison.OrdinalIgnoreCase) && title.Length > c.Words.Length + 1) title = title[c.Words.Length..].TrimStart(' ', ',', '，', '的');
        // a course code that first comes well below the item is another item's
        if (CourseCode.Match(title) is { Success: true, Index: 0 } code && own >= 0 && !CourseCode.IsMatch(c.SourceLine)
            && !lines.Take(own + 2).Any(l => CourseCode.IsMatch(l)) && title[code.Length..].Trim() is { Length: >= 2 } bare) title = bare;
        // a table's row: the item's own code, and a name that stands nowhere in the row: the row's other words, else those of the line under it
        if (own >= 0 || lines.Any(l => l.Length > 0 && c.SourceLine.StartsWith(l, StringComparison.Ordinal)))
            if (CourseCode.Match(c.SourceLine) is { Success: true } row)
            {
                static string Left(string l) => Tidy(SeatNo.Replace(ShortWeekday.Replace(CourseCode.Replace(Somewhere.Replace(WithoutWhen(l), " "), " "), " "), " "));
                var said = CourseCode.Replace(title, " ").Trim();
                if (said.Length < 2 || !c.SourceLine.Contains(said.Split(' ')[0], StringComparison.OrdinalIgnoreCase))
                {
                    var words = Left(c.SourceLine);
                    if (words.Length < 2 && own >= 0 && own + 1 < lines.Length && !CourseCode.IsMatch(lines[own + 1]) && DatesIn(lines[own + 1], c.Anchor).All(d => !d.Text.Any(char.IsDigit)) && TimeOf(lines[own + 1]) is null) words = Left(lines[own + 1]);
                    if (words.Length >= 2) title = Regex.Replace(row.Value, @"\s+", string.Empty) + " " + words;
                }
            }

        if (room is not null) title = Regex.Replace(title, @"(?:在|\bthe\s+)?\s*" + Regex.Escape(room), " ", RegexOptions.IgnoreCase);
        title = SeatNo.Replace(title, " ");
        // the name stands before the day ("跨年直播今晚12点在操场，大家早点来占位", "数据结构作业今晚12点前交到 Moodle"), and what is left of the rest of the sentence is none
        if (!NamesEvent(title) && NamedBefore(c) is { } first && (title.Contains(' ') || !title.Contains(first, StringComparison.Ordinal)))
            title = CourseCode.Match(title) is { Success: true, Index: 0 } its && !CourseCode.IsMatch(first) ? its.Value + " " + first : first;
        // no rule named it: its own words, without the day, the hour and the room
        else if (IsFallback(title) && Tidy(Somewhere.Replace(WithoutWhen(c.SourceLine), " ")) is { Length: >= 2 and <= 30 } plain && !NoticeOnly.IsMatch(plain) && !Narrative.IsMatch(plain) && !DateWords.IsMatch(plain)) title = plain;
        else if (SpokenTimes.FindAll(title) is { Count: > 0 } hours && title.StartsWith(hours[0].Item1.Trim(), StringComparison.Ordinal) && WithoutWhen(title) is { Length: >= 2 } timeless) title = timeless;
        title = Informed.Replace(title, "${c}");
        title = Greeted.Replace(Tidy(title), string.Empty);
        if (title.Any(SearchTerms.IsCjk) && title.Split([',', '，', '；', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 1 } clauses
            && (title.Length > 16 || clauses.Any(k => k.Length <= 2 || SetTail.IsMatch(k) || ToReader.IsMatch(k))))
            title = clauses.FirstOrDefault(k => k.Length >= 2 && EventWord.IsMatch(k)) ?? clauses.FirstOrDefault(k => k.Length >= 2) ?? title;
        if (!title.Any(SearchTerms.IsCjk) && !WhName.IsMatch(title)) title = VerbTail.Replace(Tidy(VerbTail.Replace(title, string.Empty)), string.Empty);   // "… Systems on | has been moved"
        title = Tidy(HalfLeft.Replace(SetTail.Replace(title.Trim('?', '？', ' '), string.Empty), string.Empty)).Trim('?', '？', ' ');
        title = LoneDigit.Replace(IconLetter.Replace(HeadLeft.Replace(title, string.Empty), string.Empty), string.Empty);
        if (place is not null) place = Regex.Replace(place, @"(?<=[）)楼层号室])\s+\d$", string.Empty);
        return c with { Place = place, Title = title.Length >= 2 ? title : c.Title };
    }
}
