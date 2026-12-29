using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 48, 4-9: what is known about the day a screenshot's messages were sent. <see cref="Pasted"/>: the picture came from the
/// clipboard, so with no time row in it its messages count as sent today. <see cref="Told"/>: the days the student gave (R3), by
/// <see cref="SentAsk.Key"/>; kept for as long as the picture is.
/// </summary>
public sealed record PictureDays(bool Pasted = false, IReadOnlyDictionary<int, SentDay>? Told = null)
{
    /// <summary>The day the student named with the picture ("昨天老师发的，帮我加进日历"): for every message without a date of its own.</summary>
    public DateTime? Said { get; init; }

    /// <summary>The day the picture came with a mail: its messages without a day of their own count from it, as the mail's own words do.</summary>
    public DateTime? Got { get; init; }

    /// <summary>The day the screen's own clock shows ("12:08 12月23日周三" on a lock screen): when the picture was taken, so 昨天 and 明天 count from it.</summary>
    public DateTime? Shot { get; init; }
}

/// <summary>The day the student gave for the messages under one time row; <see cref="Row"/> is that row as the picture writes it ("" for none).</summary>
public sealed record SentDay(DateTime Day, string Row);

/// <summary>
/// R3: an item's word ("明天", "Friday") is counted from the day its message was sent, and the picture does not say which day that is.
/// <see cref="Key"/> is the message's time row (its line), or <see cref="MessageDays.NoRow"/>; <see cref="Days"/> are the likeliest days.
/// </summary>
public sealed record SentAsk(int Key, string Row, IReadOnlyList<DateTime> Days)
{
    /// <summary>R4: the row's own date and weekday disagree.</summary>
    public bool RowClashes { get; init; }
}

/// <summary>
/// Design 48, 4-9, R1, R2: the time rows of a chat screenshot ("12月22日 14:30", "昨天 14:30", "Yesterday", "Tue, Dec 22 at 2:30 PM"), told
/// apart from an item's own day and hour by rules only, and the day each line's message was sent.
/// </summary>
public sealed class MessageDays
{
    public const int NoRow = -1;

    /// <summary>The picture holds a message's time: it is a screenshot of a chat.</summary>
    public bool Chat { get; private set; }

    /// <summary>A line that says when a message was sent, by its number in the picture: it is no part of a message.</summary>
    public bool IsRow(int line) => _of[line] is null;

    /// <summary>A line of a message, without the clock at the end of its bubble.</summary>
    public string TextOf(int line) => _text[line];

    /// <summary>The picture says so by a row such as 昨天 or a clock alone, not by a full date, which a mail or a notice has too.</summary>
    public bool OnlyChatsSay { get; private set; }

    private readonly List<Sent?> _of = [];
    private readonly List<string> _text = [];
    private DateTime _today;

    /// <summary>What is known about one line's message: its day and where that is from ("row", "told", "pasted"), or what to ask.</summary>
    private sealed record Sent(DateTime? Day, string Basis, SentAsk? Ask, Row? Row);

    private enum Kind { Dated, Yesterday, Today, Weekday, Clock }

    /// <summary>One line that is nothing but a day, a weekday and a clock time.</summary>
    private sealed record Row(int Line, string Text, Kind Kind, IReadOnlyList<DateTime> Days, DayOfWeek? Weekday, bool HasClock, bool Labelled, int Minute, bool Clashes = false)
    {
        public bool Used { get; set; }
    }

    /// <summary>The day line <paramref name="line"/>'s words are counted from: its message's, or today while that is not known.</summary>
    public DateTime BaseOf(int line) => _of[line]?.Day ?? _today;

    /// <param name="chat">Something else in the picture shows that it is a chat (names that come back, clocks in the corners of its bubbles).</param>
    public static MessageDays Read(IReadOnlyList<string> lines, DateTime today, PictureDays? known, bool chat = false)
    {
        var read = new MessageDays { _today = today.Date };
        read.Fill(lines, known ?? new PictureDays(), chat);
        return read;
    }

    /// <summary>
    /// The item with its day settled: a day word counted from the message's day says so (<see cref="ImageEventCandidate.Basis"/>), and one
    /// whose message day is not known carries the question (<see cref="ImageEventCandidate.Sent"/>). R4: "明天（周五）" in a pasted picture that is
    /// no Friday when counted from today was not sent today, so its day is asked about too, the days that make it a Friday first.
    /// </summary>
    public ImageEventCandidate Settle(ImageEventCandidate c, int line)
    {
        if (!Counted(c.Words) || _of[line] is not { } sent) return c;
        var named = WeekdayBeside(c.SourceLine, c.Words);
        if (sent.Day is { } day)
        {
            if (sent.Basis != "pasted" || named is null || named.Value.Day == c.Date.DayOfWeek) return c with { Basis = sent.Basis, Anchor = day };
            return c with { Sent = new SentAsk(sent.Row?.Line ?? NoRow, sent.Row?.Text ?? string.Empty, Fitting(sent.Row, c.Words, named.Value.Day)) };
        }

        return sent.Ask is not { } ask ? c : c with { Sent = named is null ? ask : ask with { Days = Fitting(sent.Row, c.Words, named.Value.Day) } };
    }

    /// <summary>
    /// R4: "明天（周五）" that is no Friday when counted from the day its message was sent (the picture's own date for it, or the student's answer): the
    /// two days, for the question T10 asks. Null when they agree, or when the day is not counted from a message.
    /// </summary>
    public static DateClash? ClashOf(ImageEventCandidate c)
    {
        if (c.Sent is not null || c.Basis is not ("row" or "told") || !Counted(c.Words) || WeekdayBeside(c.SourceLine, c.Words) is not { } named || named.Day == c.Date.DayOfWeek) return null;
        var by = Enumerable.Range(0, 7).Select(n => c.Anchor.AddDays(n)).First(d => d.DayOfWeek == named.Day);
        var day = AnswerDates.Date(c.Date, TurnClock.Today, PromptLanguage.AnswerCode);
        return new DateClash(PromptLanguage.A($"「{c.Words}」（{day}）", $"\"{c.Words}\" ({day})"), c.Date, named.Text, by);
    }

    /// <summary>R2, R5: a word that is counted from a day: no digit of a date in it ("明天", "下周三", "next Friday").</summary>
    public static bool Counted(string words) => !Regex.IsMatch(Regex.Replace(words, @"(?:周|星期|礼拜)[1-7]", string.Empty), @"\d");

    /// <summary>The item once the day of its message is known (R3).</summary>
    public static ImageEventCandidate From(ImageEventCandidate c, DateTime day) =>
        RelativeDates.FindAll(c.Words, day) is [var (_, date), ..] ? ImageEvents.AtNight(c with { Date = date, Basis = "told", Anchor = day.Date, Sent = null }) : c with { Sent = null };

    /// <summary>Whether the day of the item is past; one whose day is still asked about is not said to be.</summary>
    public static bool Passed(ImageEventCandidate c, DateTime today) => c.Sent is null && c.Date < today.Date;

    private void Fill(IReadOnlyList<string> lines, PictureDays known, bool chat)
    {
        var rows = new Row?[lines.Count];
        for (var i = 0; i < lines.Count; i++) rows[i] = RowOf(lines[i], i, _today);
        Decide(lines, rows, chat);
        Chat = rows.Any(r => r is { Used: true });
        OnlyChatsSay = rows.Any(r => r is { Used: true, Labelled: false } && r.Kind != Kind.Dated);
        var stamped = Stamped(lines, rows);

        // R3 asks once: a day given for 「昨天 14:30」 says when the screenshot was taken, and with it every other row like it
        DateTime? taken = known.Shot;
        foreach (var told in known.Told?.Values ?? [])
            taken ??= Regex.IsMatch(told.Row, @"前天|kelmarin", RegexOptions.IgnoreCase) ? told.Day.AddDays(2)
                : rows.FirstOrDefault(r => r is { Used: true } && r.Text == told.Row)?.Kind switch
                {
                    Kind.Yesterday => told.Day.AddDays(1), Kind.Today or Kind.Clock => told.Day, _ => (DateTime?)null,
                };

        Row? above = null;
        for (var i = 0; i < lines.Count; i++)
        {
            if (rows[i] is { Used: true } row)
            {
                // a clock alone under a row with a clock of its own ("昨天 14:30" … "09:12") is a later message, of the day of the screenshot; under a
                // day with no clock ("Yesterday", then a clock in each bubble) it is that day's
                if (row.Kind != Kind.Clock || above is null || above.HasClock) above = row;
                _of.Add(null);
                _text.Add(lines[i]);
                continue;
            }

            _text.Add(stamped.GetValueOrDefault(i, lines[i]));
            _of.Add(Of(above, i, rows, known, taken));
        }
    }

    private Sent Of(Row? row, int line, Row?[] rows, PictureDays known, DateTime? taken)
    {
        var key = row?.Line ?? NoRow;
        if (known.Told?.TryGetValue(key, out var told) == true) return new Sent(told.Day, "told", null, row);
        if (known.Said is { } said && row is not { Kind: Kind.Dated, Clashes: false }) return new Sent(said, "told", null, row);
        if (known.Got is { } got && row is null or { Kind: Kind.Today or Kind.Clock }) return new Sent(got.Date, "today", null, row);
        if (row is null && known.Shot is { } on) return new Sent(on, "row", null, null);
        if (row is null)
        {
            // R3: nothing above it. With a day further down the message is no later than that; else a pasted picture counts from today
            var under = rows.Skip(line).FirstOrDefault(r => r is { Used: true } && r.Kind != Kind.Clock);
            if (under is null) return known.Pasted ? new Sent(_today, "pasted", null, null) : Ask(_today, _today.AddDays(-1));
            var first = DaysOf(under, taken)[0];
            return Ask(first, first.AddDays(-1));
        }

        if (row.Kind == Kind.Dated && row.Days.Count == 1 && !row.Clashes) return new Sent(row.Days[0], "row", null, row);
        if (row.Kind != Kind.Dated && taken is { } shot) return new Sent(DaysOf(row, shot)[0], known.Shot is null ? "told" : "row", null, row);
        if (row.Kind is Kind.Today or Kind.Clock && known.Pasted) return new Sent(_today, "pasted", null, row);
        return Ask([.. DaysOf(row, taken).Take(2)]);

        Sent Ask(params DateTime[] days) => new(null, "today", new SentAsk(key, row?.Text ?? string.Empty, days) { RowClashes = row?.Clashes == true }, row);
    }

    /// <summary>The days a row can stand for, the likeliest first, when the picture was taken on <paramref name="taken"/> (today when not known).</summary>
    private List<DateTime> DaysOf(Row row, DateTime? taken)
    {
        var shot = (taken ?? _today).Date;
        if (row.Kind == Kind.Dated) return [.. row.Days];
        if (row.Kind == Kind.Yesterday)
        {
            var back = Regex.IsMatch(row.Text, @"前天|kelmarin", RegexOptions.IgnoreCase) ? 2 : 1;
            return [shot.AddDays(-back), shot.AddDays(-back - 1)];
        }

        if (row.Kind == Kind.Weekday)
        {
            // a chat names the day by its weekday only for the week before; that weekday today would be 今天
            var back = ((int)shot.DayOfWeek - (int)row.Weekday!.Value + 7) % 7;
            var last = shot.AddDays(back == 0 ? -7 : -back);
            return [last, last.AddDays(-7)];
        }

        return [shot, shot.AddDays(-1)];
    }

    /// <summary>R4: the last two days, no later than today, on which the word means a <paramref name="named"/>, and which the row's own weekday allows.</summary>
    private List<DateTime> Fitting(Row? row, string words, DayOfWeek named)
    {
        var days = Enumerable.Range(0, 60).Select(n => _today.AddDays(-n))
            .Where(d => RelativeDates.FindAll(words, d) is [var (_, date), ..] && date.DayOfWeek == named && (row?.Kind != Kind.Weekday || d.DayOfWeek == row.Weekday))
            .Take(2).ToList();
        return days.Count > 0 ? days : row is null ? [_today, _today.AddDays(-1)] : [.. DaysOf(row, null).Take(2)];
    }

    // ---- which rows are a message's time ----

    /// <summary>
    /// R1: a row counts as a message's time when it can be nothing else (昨天, "Yesterday", "发送时间：…"), when a line under it counts from its day
    /// ("明天下午三点补课"), when a line under a past day and hour names a day of its own ("12月18日下午3点补课"), or when the picture holds such a row
    /// already. A day still to come is an item's, never a message's.
    /// </summary>
    private void Decide(IReadOnlyList<string> lines, Row?[] rows, bool shown)
    {
        for (var i = 0; i < rows.Length; i++)
        {
            if (rows[i] is not { } row || row.Kind == Kind.Clock) continue;
            // "12月9日 14:32": no event starts at such a minute
            row.Used = row.Labelled || row.Kind == Kind.Yesterday || row.Kind == Kind.Dated && row.HasClock && row.Minute % 5 != 0
                || CountedUnder(i, row.Kind == Kind.Weekday && !row.HasClock, row.Kind == Kind.Dated && row.HasClock);
        }

        // a bubble's clock is of any minute; an event's is of a full five ("14:32"). The first line's may be the phone's own
        var chat = shown || rows.Any(r => r is { Used: true }) || rows.Any(r => r is { Kind: Kind.Clock, Line: > 0 } c && c.Minute % 5 != 0)
            || Enumerable.Range(0, lines.Count).Count(k => rows[k] is null && Stamp(lines[k]) is { Odd: true }) >= 2;   // one is a mail's too ("to me · 5:18 PM")
        // or the clocks stand above the words as well as under them ("14:30" / "明天交作业" / "14:35" / "收到")
        var dated = Enumerable.Range(0, lines.Count).Where(k => rows[k] is null && RelativeDates.FindAll(lines[k], _today).Count > 0).Select(k => (int?)k).FirstOrDefault();
        chat = chat || dated is { } at && rows.Take(at).Any(r => r is { Kind: Kind.Clock }) && rows.Skip(at).Any(r => r is { Kind: Kind.Clock })
            && !DayAlone(lines[at]);
        if (!chat) return;
        for (var i = 0; i < rows.Length; i++)
        {
            if (rows[i] is not { } row) continue;
            // "明天" on a line of its own and "15:00" under it are one item
            if (row.Kind == Kind.Clock) row.Used = i == 0 || !DayAlone(lines[i - 1]) || rows[i - 1] is not null;
            else row.Used = true;
        }

        bool CountedUnder(int row, bool dayWordOnly, bool ownDay)
        {
            for (var k = row + 1; k < lines.Count; k++)
            {
                if (rows[k] is { Kind: not Kind.Clock }) return false;
                if (ownDay && rows[k] is null && ImageEvents.DatesIn(lines[k], _today).Count > 0 && Says(lines[k])) return true;
                if (rows[k] is null && RelativeDates.FindAll(lines[k], _today).Any(d => Counted(d.Text) && (!dayWordOnly || !NamesWeekday.IsMatch(d.Text))) && !DayAlone(lines[k])) return true;
            }

            return false;
        }
    }

    /// <summary>The line says something besides a day and an hour.</summary>
    private bool Says(string line)
    {
        var rest = line;
        foreach (var (text, _) in ImageEvents.DatesIn(line, _today)) rest = rest.Replace(text, " ", StringComparison.Ordinal);
        if (ImageEvents.TimeOf(rest) is { } time) rest = rest.Replace(time.Text, " ", StringComparison.Ordinal);
        return Regex.Replace(NamesWeekday.Replace(rest, " "), @"[\s\p{P}\d]", string.Empty).Length >= 2;
    }

    /// <summary>The line is a day and nothing more ("明天", "周五："): a heading, not a message.</summary>
    private static bool DayAlone(string line)
    {
        var rest = line;
        foreach (var (text, _) in RelativeDates.FindAll(line, DateTime.Today)) rest = rest.Replace(text, " ", StringComparison.Ordinal);
        return rest.Length != line.Length && Regex.Replace(rest, @"[\s\p{P}]", string.Empty).Length < 2 || Regex.Replace(rest, @"[\s\p{P}]", string.Empty).Length == 0;
    }

    /// <summary>
    /// The clock a chat writes at the end of a bubble's last line ("Submit the report tomorrow 2:31 PM") is no time of what the bubble says.
    /// It is taken off where the picture is a chat of that kind (a day row with no clock in it), or where its minute is one no event starts at.
    /// </summary>
    private static Dictionary<int, string> Stamped(IReadOnlyList<string> lines, Row?[] rows)
    {
        var bare = new Dictionary<int, string>();
        var pills = rows.Any(r => r is { Used: true, HasClock: false } && r.Kind != Kind.Clock);
        for (var i = 0; i < lines.Count; i++)
        {
            // one of a full five may be the event's, when the bubble's own stands under it
            if (rows[i] is not null || Stamp(lines[i]) is not { } stamp) continue;
            if (stamp.Odd || pills && !(i + 1 < lines.Count && rows[i + 1] is { Kind: Kind.Clock })) bare[i] = stamp.Before;
        }

        return bare;
    }

    /// <summary>The words before a clock that ends the line and does not belong to them; <c>Odd</c>: its minute is one no event starts at.</summary>
    private static (string Before, bool Odd)? Stamp(string line)
    {
        if (BubbleClock.Match(line) is not { Success: true } m) return null;
        var before = line[..m.Index].TrimEnd();
        return before.Length == 0 || Leads.IsMatch(before) ? null : (before, int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) % 5 != 0);
    }

    private const string HalfOfDay = "凌晨|清晨|早上|早晨|上午|中午|下午|傍晚|晚上";

    private static readonly Regex BubbleClock = new(@"\s(?:(?:" + HalfOfDay + @")\s*)?(?<h>\d{1,2})[:：](?<m>[0-5]\d)(?:\s*[aApP]\.?[mM]\.?)?\s*[✓✔√]{0,2}\s*$", RegexOptions.CultureInvariant);

    /// <summary>What stands before a clock that belongs to the sentence ("at 14:30", "14:00 - 15:00", "时间：14:30").</summary>
    private static readonly Regex Leads = new(@"(?:\b(?:at|from|to|by|until|till|before|after|pukul|jam)|[@\-–—~:：到至从在,，])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NamesWeekday = new(@"周|星期|礼拜|(?:mon|tues|wednes|thurs|fri|satur|sun)day", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // ---- reading one row ----

    private const string Months = "jan(?:uary|uari)?|feb(?:ruary|ruari)?|mar(?:ch)?|mac|apr(?:il)?|may|mei|june?|july?|julai|aug(?:ust)?|ogos?|sep(?:t(?:ember)?)?|oct(?:ober)?|okt(?:ober)?|nov(?:ember)?|dec(?:ember)?|dis(?:ember)?";

    private static readonly Regex Label = new(@"^(?:发布时间|发布日期|发布于|发送时间|发件时间|发表于|时间戳|sent|posted|published|dihantar)\s*(?:on)?\s*[:：]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Part = new(
        @"\G(?:"
        + @"(?<gap>[\s,，.。·•|()（）\[\]\-–—~]+|(?:at|on|pada|pukul|jam)(?![A-Za-z]))"
        + @"|(?<date>(?:(?<y>\d{4})\s*年\s*)?(?<m>\d{1,2})\s*月\s*(?<d>\d{1,2})\s*[日号]?"
        + @"|(?<y>\d{4})[-/.](?<m>\d{1,2})[-/.](?<d>\d{1,2})(?!\d)"
        + @"|(?<a>\d{1,2})(?<sep>[-/])(?<b>\d{1,2})(?:\k<sep>(?<y>\d{4}|\d{2}))?(?![\d:：])|(?<a>\d{1,2})\.(?<b>\d{1,2})\.(?<y>\d{4}|\d{2})(?![\d:：])"
        + @"|(?<d>\d{1,2})(?:st|nd|rd|th)?\s*(?<mon>" + Months + @")(?![A-Za-z])\.?(?:,?\s*(?<y>\d{4})(?![\d:：]))?"
        + @"|(?<mon>" + Months + @")(?![A-Za-z])\.?\s*(?<d>\d{1,2})(?:st|nd|rd|th)?(?![\d:：])(?:,?\s*(?<y>\d{4})(?![\d:：]))?)"
        + @"|(?<clock>(?:(?:" + HalfOfDay + @")\s*)?\d{1,2}[:：.](?<min>[0-5]\d)(?:[:：][0-5]\d)?(?!\d)\s*(?:(?:[ap]\.?m\.?|ptg|pg)(?![A-Za-z]))?)"
        + @"|(?<rel>昨天|昨日|昨晚|前天|今天|今日|(?:yesterday|today|semalam|kelmarin|hari\s+ini)(?![A-Za-z]))"
        + @"|(?<wd>(?:星期|周|礼拜)[一二三四五六日天]|(?:mon(?:day)?|tue(?:s(?:day)?)?|wed(?:nesday)?|thu(?:r(?:s(?:day)?)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?|isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)(?![A-Za-z]))"
        + @")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The name before the day and the clock of a message ("Dr Lim  Yesterday 2:30 PM"): only with a word for a day that is past.</summary>
    private static readonly Regex NamedRow = new(@"^(?<who>[^\d:：，,。.!！?？]{1,30}?)[\s·•|\-–—]+(?=(?:昨天|昨日|昨晚|前天|yesterday|semalam)(?![A-Za-z]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Row? RowOf(string text, int line, DateTime today)
    {
        var said = text.Trim();
        if (said.Length is 0 or > 80) return null;
        var labelled = Label.Match(said) is { Success: true, Length: > 0 } label && (said = said[label.Length..]).Length > 0;
        if (Parse(said) is not { } p)
        {
            if (NamedRow.Match(said) is not { Success: true } named || Parse(said[named.Length..]) is not { HasClock: true } own) return null;
            (said, p) = (said[named.Length..].Trim(), own);
        }

        if (p.Date is { } date)
        {
            var (days, clashes) = Sane(date, p.Weekday, today);
            // a day and a month in numbers alone ("1/2", "10-11") is a page or an hour as well: only with a clock, a weekday or a year
            if (days.Count == 0 || date.Groups["a"].Success && !date.Groups["y"].Success && !p.HasClock && p.Weekday is null) return null;
            return new Row(line, said, Kind.Dated, days, p.Weekday, p.HasClock, labelled, p.Minute, clashes);
        }

        if (p.Rel is { } rel)
            return new Row(line, said, Regex.IsMatch(rel, "今|today|ini", RegexOptions.IgnoreCase) ? Kind.Today : Kind.Yesterday, [], p.Weekday, p.HasClock, labelled, p.Minute);
        if (p.Weekday is { } weekday) return new Row(line, said, Kind.Weekday, [], weekday, p.HasClock, labelled, p.Minute);
        return p.HasClock ? new Row(line, said, Kind.Clock, [], null, true, labelled, p.Minute) : null;
    }

    private static (Match? Date, string? Rel, DayOfWeek? Weekday, bool HasClock, int Minute)? Parse(string text)
    {
        Match? date = null;
        string? rel = null;
        DayOfWeek? weekday = null;
        var minute = -1;
        for (var at = 0; at < text.Length;)
        {
            var m = Part.Match(text, at);
            if (!m.Success || m.Length == 0) return null;
            at += m.Length;
            if (m.Groups["gap"].Success) continue;
            if (m.Groups["date"].Success)
            {
                if (date is not null) return null;   // two days: a range
                date = m;
            }
            else if (m.Groups["clock"].Success)
            {
                if (minute >= 0) return null;   // two clocks: from … to …
                minute = int.Parse(m.Groups["min"].Value, CultureInfo.InvariantCulture);
            }
            else if (m.Groups["rel"].Success)
            {
                if (rel is not null) return null;
                rel = m.Groups["rel"].Value;
            }
            else
            {
                if (weekday is not null) return null;
                weekday = RelativeDates.WeekdayNamed(m.Groups["wd"].Value);
            }
        }

        return date is null && rel is null && weekday is null && minute < 0 ? null : (date, rel, weekday, minute >= 0, minute);
    }

    /// <summary>
    /// The days a written date can be, none after <paramref name="today"/> (a message has been sent): without a year the last such day, unless it is more
    /// than half a year back; day or month first where both can be, the one its weekday fits when there is one. R4: a weekday that fits none of
    /// them clashes, and the day it names nearest to the date is offered too.
    /// </summary>
    private static (List<DateTime> Days, bool Clashes) Sane(Match date, DayOfWeek? weekday, DateTime today)
    {
        int N(string name) => int.Parse(date.Groups[name].Value, CultureInfo.InvariantCulture);
        int? year = date.Groups["y"].Success ? N("y") is var y && y < 100 ? 2000 + y : y : null;
        var found = new List<DateTime>();
        if (date.Groups["a"].Success)
        {
            Add(N("b"), N("a"));
            Add(N("a"), N("b"));
        }
        else Add(date.Groups["mon"].Success ? MonthOf(date.Groups["mon"].Value) : N("m"), N("d"));

        var days = found.Distinct().ToList();
        if (days.Count == 2 && weekday is null)
        {
            // one of the two is of these two months, the other long gone: the recent one
            var recent = days.Where(d => (today - d).TotalDays <= 60).ToList();
            if (recent.Count == 1) days = recent;
        }

        if (weekday is not { } named || days.Count == 0) return (days, false);
        if (days.Where(d => d.DayOfWeek == named).ToList() is { Count: > 0 } fits) return (fits, false);
        var near = Enumerable.Range(-3, 7).Select(n => days[0].AddDays(n)).First(d => d.DayOfWeek == named);
        return (near <= today ? [days[0], near] : [days[0], near.AddDays(-7)], true);

        void Add(int month, int day)
        {
            if (month is < 1 or > 12 || day < 1) return;
            var y0 = year ?? today.Year;
            if (day > DateTime.DaysInMonth(y0, month)) return;
            var d = new DateTime(y0, month, day);
            if (year is null && d > today) d = day <= DateTime.DaysInMonth(y0 - 1, month) ? new DateTime(y0 - 1, month, day) : d;
            if (d <= today && (year is not null || (today - d).TotalDays <= 183)) found.Add(d);
        }
    }

    private static int MonthOf(string name) => name.ToLowerInvariant()[..3] switch
    {
        "jan" => 1, "feb" => 2, "mar" or "mac" => 3, "apr" => 4, "may" or "mei" => 5, "jun" => 6, "jul" => 7,
        "aug" or "ogo" => 8, "sep" => 9, "oct" or "okt" => 10, "nov" => 11, _ => 12,
    };

    /// <summary>R4: the weekday written right beside a day word ("明天（周五）", "tomorrow, Friday"); null when there is none, or the word is itself a weekday.</summary>
    private static (DayOfWeek Day, string Text)? WeekdayBeside(string line, string words)
    {
        if (NamesWeekday.IsMatch(words)) return null;
        var at = line.IndexOf(words, StringComparison.Ordinal);
        if (at < 0) return null;
        var after = Regex.Match(line[(at + words.Length)..], @"^\s*[（(,，]?\s*(?:is\s+)?(?<w>(?:周|星期|礼拜)[一二三四五六日天]|[A-Za-z]{3,9})(?![A-Za-z])");
        var before = Regex.Match(line[..at], @"(?<![A-Za-z上下本这])(?<w>(?:周|星期|礼拜)[一二三四五六日天]|[A-Za-z]{3,9})\s*[（(,，]?\s*$");
        foreach (var m in new[] { after, before })
            if (m.Success && RelativeDates.WeekdayNamed(m.Groups["w"].Value) is { } day) return (day, m.Groups["w"].Value);
        return null;
    }

    // ---- the student's answer ----

    /// <summary>
    /// R3, typed: the day the student says the message was sent ("昨天", "上周五", "12月18日", "三天前", "last Friday"), with nothing else said but the words
    /// such an answer has. A weekday alone is the last one. Null when the words are not that answer.
    /// </summary>
    public static (DateTime Day, string Words)? DayAnswer(string? said, DateTime today)
    {
        today = today.Date;
        var text = (said ?? string.Empty).Trim();
        if (text.Length is 0 or > 40) return null;
        (DateTime Day, string Words)? day = null;
        if (Ago.Match(text) is { Success: true } ago)
        {
            var n = ago.Groups["n"].Value;
            var count = int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var digits) ? digits : "一两三四五六七".IndexOf(n, StringComparison.Ordinal) is var k and >= 0 ? k + 1
                : Array.IndexOf(["a", "two", "three", "four", "five", "six", "seven"], n.ToLowerInvariant()) + 1;
            if (count > 0) day = (today.AddDays(-count * (Regex.IsMatch(ago.Groups["u"].Value, "周|星期|week", RegexOptions.IgnoreCase) ? 7 : 1)), ago.Value);
        }

        if (day is null && Regex.Match(text, "大前天") is { Success: true } three) day = (today.AddDays(-3), three.Value);
        if (day is null && ImageEvents.DatesIn(text, today) is [var (words, date), ..])
        {
            // "周五", "Friday", "这周五": the last one; the readers of dates take the next
            if (NamesWeekday.IsMatch(words) && date > today && !Regex.IsMatch(words, @"下|next", RegexOptions.IgnoreCase)) date = date.AddDays(-7);
            // a day and month without a year: the readers take next year's once it is more than a week past
            if (Regex.IsMatch(words, @"\d") && !Regex.IsMatch(words, @"\d{4}|/\d{1,2}/") && date > today && date.AddYears(-1) is var last && (today - last).TotalDays <= 183
                && (date - today).TotalDays > 183) date = last;
            day = (date, words);
        }

        if (day is null && Regex.Match(text, @"(?<!\d)(?<d>[12]?\d|3[01])\s*[号日](?!\d)|\bthe\s+(?<d>[12]?\d|3[01])(?:st|nd|rd|th)\b", RegexOptions.IgnoreCase) is { Success: true } only)
        {
            var d = int.Parse(only.Groups["d"].Value, CultureInfo.InvariantCulture);
            var month = d <= today.Day ? today : today.AddMonths(-1);
            if (d >= 1 && d <= DateTime.DaysInMonth(month.Year, month.Month)) day = (new DateTime(month.Year, month.Month, d), only.Value);
        }

        if (day is not { } found) return null;
        var rest = AnswerWords.Replace(text.Replace(found.Words, " ", StringComparison.Ordinal), " ");
        foreach (var (extra, _) in RelativeDates.FindAll(rest, today)) rest = rest.Replace(extra, " ", StringComparison.Ordinal);
        rest = Regex.Replace(rest, @"\d{1,2}[:：]\d{2}|" + HalfOfDay, " ");
        return Regex.Replace(rest, @"[\s\p{P}]", string.Empty).Length == 0 ? found : null;
    }

    /// <summary>
    /// The student says with the picture when its message was sent: "昨天老师发的，帮我加进日历", "this was sent on Monday, add it". The words that
    /// say so are given back, so that they are not taken for the day of the item. Null when nothing says it, or the day is to come.
    /// </summary>
    public static (DateTime Day, string Words)? SentSaid(string? typed, DateTime today)
    {
        foreach (var m in SentPhrase.Matches(typed ?? string.Empty).Concat(SentPhraseEn.Matches(typed ?? string.Empty)))
            if (DayAnswer(m.Groups["when"].Value, today) is { } day && day.Day <= today.Date) return (day.Day, m.Value);
        return null;
    }

    private const string PastDay = "大前天|前天|昨天|昨日|昨晚|今天|今早|[一两三四五六七\\d]{1,2}\\s*天(?:以前|之前|前)|(?:上个?|这个?|本)?(?:周|星期|礼拜)[一二三四五六日天]|(?:\\d{1,2}\\s*月\\s*)?\\d{1,2}\\s*[日号]|\\d{1,2}/\\d{1,2}";

    private static readonly Regex SentPhrase = new(@"(?:(?:这|那)(?:条|个|张)?(?:消息|通知|截图|图)?\s*(?:是|在)?\s*)?(?<when>" + PastDay
        + @")\s*(?:[^，,。；;！!？?\n\d明后]{0,8}?(?:发(?:布|出)?(?:来|给我|过来)?的?(?!现|言|生|表|布?会)|收到的?|截的图?|的?(?:消息|截图|聊天记录)))(?:的?(?:消息|通知|截图|图))?", RegexOptions.CultureInvariant);

    private static readonly Regex SentPhraseEn = new(@"\b(?:(?:this|it|that)(?:\s+(?:message|picture|screenshot|chat))?\s+(?:was|is)\s+)?(?:sent|posted|received|got\s+(?:it|this)|from(?=\s+(?:yesterday|last)\b))\s+(?:to\s+(?:me|us)\s+)?(?:on\s+)?"
        + @"(?<when>yesterday|today|last\s+\w+day|(?:mon|tues|wednes|thurs|fri|satur|sun)day|\d{1,2}\s+[A-Z][a-z]{2,8}|[A-Z][a-z]{2,8}\s+\d{1,2}|(?:\d{1,2}|two|three|four|five|six|seven)\s+days?\s+ago)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Ago = new(@"(?<n>\d{1,2}|[一两三四五六七])\s*(?:个)?(?<u>天|日|周|星期)(?:以前|之前|前)|\b(?<n>\d{1,2}|a|two|three|four|five|six|seven)\s+(?<u>days?|weeks?)\s+ago\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AnswerWords = new(
        @"那条|这条|消息|截图|图片|图里|图|老师|群里|应该|大概|好像|可能|就是|是|在|的|发|那天|当天|吧|呀|啊|哦|嗯|了|对|它|星期[一二三四五六日天]|周[一二三四五六日天]"
        + @"|\b(?:it|that|this|was|is|the|message|msg|screenshot|picture|sent|on|think|i|probably|maybe|around|about|one|came)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
