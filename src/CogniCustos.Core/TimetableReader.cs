using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// A piece of text of a picture and where it stands, in pixels. <see cref="Top"/> and <see cref="Bottom"/>: the edges of the cell or the coloured block
/// around it when they could be seen, else those of the text itself.
/// </summary>
public sealed record PlacedText(string Text, double X0, double Y0, double X1, double Y1)
{
    public double Left { get; init; } = X0;
    public double Right { get; init; } = X1;
    public double Top { get; init; } = Y0;
    public double Bottom { get; init; } = Y1;
    public double MidX => (X0 + X1) / 2;
    public double MidY => (Y0 + Y1) / 2;
}

/// <summary>One class of a week. <see cref="Unsure"/>: its hours were not read, or its cell says it is not held in the week shown.</summary>
public sealed record TimetableClass(DayOfWeek Day, string Start, string End, string Title, string? Place, string Source)
{
    public bool Unsure { get; init; }

    /// <summary>"1-16周", "单周", "Weeks 1-7": what the cell says about its weeks, as written; the student sees it beside the class.</summary>
    public string? Weeks { get; init; }
}

/// <summary>What a picture of a timetable gave. <see cref="Problem"/>: "" when it was read, "none" for a picture that is no timetable, "header" when the weekdays were not found whole, "times" when no hour was.</summary>
public sealed record Timetable(IReadOnlyList<TimetableClass> Classes, string Problem);

/// <summary>One day and hour of a class once the weeks are laid out (design 48, 4-2, D2: every week its own entry, no rule that repeats).</summary>
public sealed record TimetableDay(DateTime Date, TimetableClass Class);

/// <summary>
/// Design 48, 4-2: a week's timetable is a grid; what a word belongs to is where it stands. The weekdays are found first, then the hours along the other
/// side, then each cell goes to the nearest of both. No model, no picture: a pure function over the words and their places. A header not found whole gives
/// no guess: a class on the wrong day would be written fourteen times.
/// </summary>
public static class TimetableReader
{
    public const int MaxDays = 300;

    private static readonly Regex DayWord = new(
        @"(?:周|星期|礼拜)(?<z>[一二三四五六日天])|(?<![A-Za-z])(?<e>mon|tue|wed|thu|fri|sat|sun)(?:day|s|sday|nesday|rs?|rsday|urday)?(?![A-Za-z])|(?<![A-Za-z])(?<m>isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OneDay = new(@"^[一二三四五六日]$", RegexOptions.CultureInvariant);

    private static DayOfWeek DayOf(Match m) =>
        m.Groups["z"].Success ? Chinese(m.Groups["z"].Value)
        : m.Groups["e"].Success ? (DayOfWeek)Array.IndexOf(["sun", "mon", "tue", "wed", "thu", "fri", "sat"], m.Groups["e"].Value.ToLowerInvariant())
        : (DayOfWeek)Array.IndexOf(["ahad", "isnin", "selasa", "rabu", "khamis", "jumaat", "sabtu"], m.Groups["m"].Value.ToLowerInvariant());

    private static DayOfWeek Chinese(string one) => (DayOfWeek)"日一二三四五六".IndexOf(one == "天" ? "日" : one, StringComparison.Ordinal);

    private sealed record Mark(DayOfWeek Day, double X, double Y, PlacedText Of);

    /// <param name="Open">The label says only when it begins ("18:30-"): its end is what the others are long.</param>
    private sealed record Slot(int Start, int End, double From, double To, bool Open = false);

    public static Timetable Read(IReadOnlyList<PlacedText> texts)
    {
        // "ABc205", "Ro0m 12": letters of small print
        texts = texts.Where(t => t.Text.Trim().Length > 0).Select(t => t with { Text = RoomWord.Replace(CodeCase.Replace(t.Text, m => m.Value.ToUpperInvariant()), "oo") }).ToList();
        if (texts.Count < 6) return new Timetable([], "none");
        var high = texts.Select(t => t.Y1 - t.Y0).Order().ElementAt(texts.Count / 2);
        // every weekday where it stands: a header read as one piece ("周一 周二 周三") is shared out by its letters
        var marks = new List<Mark>();
        foreach (var t in texts)
        {
            foreach (Match m in DayWord.Matches(t.Text))
                marks.Add(new Mark(DayOf(m), t.X0 + (t.X1 - t.X0) * (m.Index + m.Length / 2.0) / t.Text.Length, t.MidY, t));
            if (OneDay.IsMatch(t.Text.Trim())) marks.Add(new Mark(Chinese(t.Text.Trim()), t.MidX, t.MidY, t));
        }

        if (Listed(texts, marks, high) is { } listed) return new Timetable(Sorted(listed), listed.Count > 0 ? "" : "none");
        var across = Line(marks, m => m.Y, m => m.X, high * 0.9);
        var down = Line(marks, m => m.X, m => m.Y, high * 3);
        if (across is null && down is null) return new Timetable([], marks.Where(m => DayWord.Replace(m.Of.Text, string.Empty).Count(char.IsLetter) <= 3).Select(m => m.Day).Distinct().Count() >= 2 && texts.Count(t => Clocks(t.Text).Count > 0) >= 2 ? "header" : "none");
        var sideways = across is null || down is not null && down.Count > across.Count;
        // "注：1.本学期…" under a school's table, from its left edge, and what stands below it: no class of any day
        var (edge, under) = sideways ? (down!.Min(m => m.Of.X1), down!.Max(m => m.Y)) : (across!.Min(m => m.X), across!.Max(m => m.Y));
        if (texts.Where(t => t.X0 < edge && t.Y0 > under && Note.IsMatch(t.Text.Trim())).MinBy(t => t.Y0) is { } note) texts = texts.Where(t => t.MidY < note.Y0).ToList();
        // the days run down the side: the grid is read with its two directions changed over
        if (sideways) texts = texts.Select(t => new PlacedText(t.Text, t.Y0, t.X0, t.Y1, t.X1) { Left = t.Top, Right = t.Bottom, Top = t.Left, Bottom = t.Right }).ToList();
        var days = (sideways ? down!.Select(m => (m.Day, X: m.Y, Y: m.X)) : across!.Select(m => (m.Day, m.X, m.Y))).OrderBy(d => d.X).ToList();
        var step = days.Zip(days.Skip(1)).Select(p => (p.Second.X - p.First.X) / Math.Max(1, Between(p.First.Day, p.Second.Day))).Order().ElementAt((days.Count - 1) / 2);
        var headerY = days.Average(d => d.Y);
        // "一" and "二" alone are thin strokes a reader takes for lines; the dates under the days ("5日 6日 7日") and the even steps between them still say which day
        // stands there. A column with neither is asked about: its classes would be left out without a word
        days = Filled(days, step, texts.Where(t => IsDayNumber(t.Text) && Math.Abs(t.MidY - headerY) < high * 3).ToList());
        if (Missing(days.Select(d => d.Day).ToList())) return new Timetable([], "header");
        // a school's page gives a day with four classes at one hour more room than a day with one: where the cells of the names were seen, they say where a day ends
        var bands = Bands(sideways ? down! : across!, days.Count, sideways);
        var firstEdge = bands is null ? days[0].X - step / 2 : bands[0].From;
        int? DayAt(double x)
        {
            if (bands is not null) return bands.FindIndex(b => x >= b.From && x < b.To) is >= 0 and var at ? at : null;
            var i = days.Select((d, k) => (k, Off: Math.Abs(d.X - x))).MinBy(p => p.Off);
            return i.Off <= step * 0.6 ? i.k : null;
        }

        var side = texts.Where(t => (t.Left + t.Right) / 2 < firstEdge + (bands is null ? step * 0.1 : 1) && t.MidY > headerY && !DayWord.IsMatch(t.Text)).ToList();
        var slots = Slots(side);
        // words that stand over more than one line, left of the first day that was read and right of the hours: a day whose name was lost
        if (days[0].Day != DayOfWeek.Monday && days[0].Day != DayOfWeek.Sunday && side.Any(t => t.MidX > firstEdge - step && t.MidX > side.Where(s => Clocks(s.Text).Count > 0).Select(s => s.X1).DefaultIfEmpty(t.MidX).Max()
            && t.Text.Count(char.IsLetter) >= 2)) return new Timetable([], "header");
        // what stands under the last hour is none of the week: a phone's own row of buttons, a legend
        if (slots.Count < 2) slots = [];   // one hour is no row of hours
        if (slots.Count >= 3) texts = texts.Where(t => (t.Top + t.Bottom) / 2 <= slots[^1].To && t.MidY <= slots[^1].To).ToList();
        var cells = new List<(int Day, double Top, double Bottom, List<PlacedText> Texts, bool Edged, double Left, double Right)>();
        // two classes at the same hour of one day, each in its own box beside the other (a school's timetable, the two halves of a class): not one
        static bool Beside(double left, double right, PlacedText t) => t.MidX < left || t.MidX > right;
        foreach (var t in texts.Where(t => !side.Contains(t) && t.MidY > headerY + high * 0.6 && !(t.MidY < headerY + high * 4 && IsDayNumber(t.Text))).OrderBy(t => t.Top).ThenBy(t => sideways ? t.X0 : t.Y0))
        {
            if (DayAt(t.MidX) is not { } day) continue;
            var seen = t.Top < t.Y0 - 1 || t.Bottom > t.Y1 + 1;
            // a line whose own edges were not seen, inside a cell whose edges were: it is that cell's
            var at = cells.FindIndex(c => c.Day == day && !(c.Edged && Beside(c.Left, c.Right, t)) && (!seen && c.Edged ? t.MidY > c.Top && t.MidY < c.Bottom : seen
                ? Math.Min(c.Bottom, t.Bottom) - Math.Max(c.Top, t.Top) > 0.6 * Math.Min(c.Bottom - c.Top, t.Bottom - t.Top)
                : !StartsCell(t.Text) && t.Y0 - c.Bottom < (t.Y1 - t.Y0) * 0.9 && t.Y0 >= c.Top - 1));
            if (at < 0) cells.Add((day, t.Top, t.Bottom, [t], seen, t.Left, t.Right));
            else
            {
                cells[at].Texts.Add(t);
                cells[at] = cells[at] with { Top = Math.Min(cells[at].Top, t.Top), Bottom = Math.Max(cells[at].Bottom, t.Bottom) };
            }
        }

        if (slots.Count == 0 && !cells.Any(c => Span(string.Join(' ', c.Texts.Select(t => t.Text))) is not null)) return new Timetable([], "times");
        var classes = new List<TimetableClass>();
        foreach (var c in cells)
            // a day with no class that is written over its column is none ("元旦放假")
            if (!DayOff.IsMatch(string.Concat(c.Texts.Select(t => t.Text.Trim()))) && ClassOf(days[c.Day].Day, c.Texts.OrderBy(t => sideways ? t.X0 : t.Y0).ThenBy(t => sideways ? t.Y0 : t.X0).Select(t => t.Text.Trim()).ToList(), c.Top, c.Bottom, slots) is { } made) classes.Add(made);
        return new Timetable(Sorted(classes), "");
    }

    /// <summary>From where to where each day goes, by the cells its names stand in: up to the next one's. Null when one was not seen, or a name was put in by its date.</summary>
    private static List<(double From, double To)>? Bands(List<Mark> names, int days, bool sideways)
    {
        if (names.Count != days) return null;
        var cells = names.Select(m => sideways ? (From: m.Of.Top, To: m.Of.Bottom, A: m.Of.Y0, B: m.Of.Y1) : (From: m.Of.Left, To: m.Of.Right, A: m.Of.X0, B: m.Of.X1)).OrderBy(c => c.A).ToList();
        if (cells.Any(c => c.From > c.A - 1 && c.To < c.B + 1) || cells.Zip(cells.Skip(1)).Any(p => p.Second.From < p.First.To - 3)) return null;
        // a name stands in the middle of its day; a small button around it with space on both sides is no cell
        if (cells.Zip(cells.Skip(1)).Any(p => Math.Abs((p.First.A + p.First.B) / 2 - (p.First.From + p.Second.From) / 2) > (p.Second.From - p.First.From) * 0.12 + (sideways ? (p.First.B - p.First.A) / 2 : 0))) return null;
        // the last row of the last day may be of another colour
        return cells.Select((c, i) => (c.From, i + 1 < cells.Count ? cells[i + 1].From : Math.Max(c.To, c.A + c.B - c.From) + 1)).ToList();
    }

    private static List<TimetableClass> Sorted(IEnumerable<TimetableClass> classes) => classes.OrderBy(c => ((int)c.Day + 6) % 7).ThenBy(c => c.Start, StringComparer.Ordinal).ToList();

    /// <summary>
    /// No grid but a list, one class a line: "ABC123 | Data Systems | Monday | 09:00 - 11:00 | DK 4". Every line with hours has its weekday, in the line itself
    /// or in a cell over several lines; else null. Read as a grid, the lines of a list would be days at the wrong heights. Empty when the lines have their own
    /// dates: a list of exams is no week.
    /// </summary>
    private static List<TimetableClass>? Listed(IReadOnlyList<PlacedText> texts, List<Mark> marks, double high)
    {
        // the year of a date is no hour ("14 Dec 2026" has none, though 2026 could be 20:26)
        static int Hours(PlacedText t) => Clocks(TwoYears.Replace(Dated.Replace(t.Text, " "), " ")).Count;
        var rows = new List<List<PlacedText>>();
        foreach (var t in texts.Where(t => Hours(t) is 1 or 2).OrderBy(t => t.MidY))
            if (rows.Count > 0 && Math.Abs(rows[^1][0].MidY - t.MidY) < high * 0.7) rows[^1].Add(t);
            else rows.Add([t]);
        if (rows.Count < 3) return null;
        // the hours of a line are one from-to, whole or in two cells; two classes side by side are a grid's
        var hours = rows.Select(r => r.Count == 1 ? Span(r[0].Text) : r.Count == 2 && r.All(t => Hours(t) == 1) ? Span(string.Join(" - ", r.OrderBy(t => t.X0).Select(t => t.Text))) : null).ToList();
        if (hours.Any(h => h is null)) return null;
        if (rows.Count(r => texts.Any(t => Math.Abs(t.MidY - r[0].MidY) < high * 0.9 && Dated.IsMatch(t.Text))) * 2 > rows.Count) return [];
        var made = new List<TimetableClass>();
        for (var i = 0; i < rows.Count; i++)
        {
            var mid = rows[i][0].MidY;
            var (top, bottom) = (rows[i].Min(t => t.Top), rows[i].Max(t => t.Bottom));
            if (bottom - top <= high * 1.6) (top, bottom) = (i > 0 ? Math.Max((rows[i - 1][0].MidY + mid) / 2, mid - high * 1.6) : mid - high * 0.8, i + 1 < rows.Count ? Math.Min((rows[i + 1][0].MidY + mid) / 2, mid + high * 1.6) : mid + high * 1.6);
            var on = marks.Where(m => m.Y > top && m.Y < bottom || m.Of.Top < mid && m.Of.Bottom > mid).ToList();
            if (on.Count == 0 || on.Select(m => m.Of).Distinct().Count() > 1) return null;
            // what is beside it, without the day, a number of its own (a row's number, the credits) and a teacher
            var beside = new List<List<PlacedText>>();
            foreach (var t in texts.Where(t => t.MidY > top && t.MidY < bottom).OrderBy(t => t.X0).ThenBy(t => t.Y0))
                if (beside.Find(c => Math.Min(c[0].X1, t.X1) - Math.Max(c[0].X0, t.X0) > 0) is { } cell) cell.Add(t);
                else beside.Add([t]);
            var lines = beside.Select(c => Joined(c.OrderBy(t => t.Y0).Select(t => t.Text.Trim()))).Select(t => (OneDay.IsMatch(t.Trim()) ? string.Empty : DayWord.Replace(t, " ")).Trim(' ', ',', '，', '&', '/'))
                .Where(t => Clock.Replace(t, " ").Any(char.IsLetter) && !(t.Length == 1 && char.IsAsciiLetter(t[0]))).ToList();
            foreach (var day in on.Select(m => m.Day).Distinct())
                if (ClassOf(day, lines, top, bottom, [], apart: true) is { } one)
                    made.Add(one with { Start = Hm(hours[i]!.Value.Start), End = Hm(hours[i]!.Value.End), Unsure = false });
        }

        // days standing in one row are the head of a grid whose cells say their hours
        return made.Count >= 3 && Line(marks, m => m.Y, m => m.X, high * 0.9) is null ? made : null;
    }

    private static readonly Regex Dated = new(@"(?:20\d{2}\s*年\s*)?\d{1,2}\s*月\s*\d{1,2}|\d{1,2}(?:st|nd|rd|th)?\s*(?:jan|feb|mar|mac|apr|may|mei|jun|jul|julai|aug|ogos|sep|oct|okt|nov|dec|dis)(?:uary|ruary|ch|il|e|y|ust|t|tember|ober|ember)?\b(?:,?\s*20\d{2})?|\b(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)(?:uary|ruary|ch|il|e|y|ust|t|tember|ober|ember)?\.?\s*\d{1,2}\b(?:,?\s*20\d{2})?|\d{1,2}[/.\-]\d{1,2}[/.\-]\d{2,4}|\d{4}[/.\-]\d{1,2}[/.\-]\d{1,2}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TwoYears = new(@"20\d{2}\s*[/\-–—]\s*(?:20)?\d{2}|(?<!\d)20\d{2}(?=\s*(?:年|[./]\s*\d))", RegexOptions.CultureInvariant);
    private static readonly Regex Note = new(@"^[*＊]?\s*(?:(?:注|备注|说明|附注)\s*(?:[:：\d]|$)|(?:Notes?|Remarks?|Nota|Catatan)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CodeCase = new(@"(?<![A-Za-z])(?=[a-z]?[A-Z]{1,3}[a-z]?\d)[A-Za-z]{3,4}(?=\d{3}(?!\d))", RegexOptions.CultureInvariant);
    private static readonly Regex RoomWord = new(@"(?<=\b[Rr])(?:o0|0o|00)(?=m\b)", RegexOptions.CultureInvariant);
    private static readonly Regex DayOff = new(@"^.{0,8}(?:放假|停课)$|^(?:public\s*holiday|cuti\s*umum|holiday|cuti)\b.{0,30}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Three weekdays or more in one line, in their order; the longest such line, null when there is none.</summary>
    private static List<Mark>? Line(List<Mark> marks, Func<Mark, double> across, Func<Mark, double> along, double near)
    {
        List<Mark>? best = null;
        foreach (var m in marks)
        {
            var line = marks.Where(o => Math.Abs(across(o) - across(m)) <= near).OrderBy(along).ToList();
            var kept = new List<Mark>();
            foreach (var o in line)
                if (kept.Count == 0 || Between(kept[^1].Day, o.Day) is > 0 and < 7 && !kept.Any(k => k.Day == o.Day)) kept.Add(o);
            if (kept.Count >= 3 && kept.Zip(kept.Skip(1)).Sum(p => Between(p.First.Day, p.Second.Day)) <= 6 && (best is null || kept.Count > best.Count)) best = kept;
        }

        return best;
    }

    /// <summary>The days whose names were not read, put where the even steps of the head have a date on that day: "5日" two steps before the Wednesday of "7日" is Monday.</summary>
    private static List<(DayOfWeek Day, double X, double Y)> Filled(List<(DayOfWeek Day, double X, double Y)> days, double step, List<PlacedText> dates)
    {
        static int Number(PlacedText t) => int.Parse(Regex.Match(t.Text.Trim(), @"\d{1,2}(?=日?$)").Value is { Length: > 0 } n ? n : "0", CultureInfo.InvariantCulture);
        int? DateAt(double x) => dates.Where(t => Math.Abs(t.MidX - x) < step * 0.35).Select(Number).FirstOrDefault(n => n > 0) is > 0 and var n ? n : null;
        if (step <= 0) return days;
        var made = new List<(DayOfWeek Day, double X, double Y)>(days);
        for (var k = 1; k <= 6; k++)
            foreach (var side in new[] { -1, 1 })
            {
                var from = side < 0 ? days[0] : days[^1];
                // left of Monday stand the hours: the "1" of the first period is no Sunday the 1st
                if (side < 0 && k > ((int)from.Day + 6) % 7) continue;
                var day = (DayOfWeek)(((int)from.Day + side * k + 7) % 7);
                var x = from.X + side * k * step;
                if (made.Any(d => d.Day == day)) continue;
                // the date of a new month begins at 1 again: then it only has to be there
                if (DateAt(x) is { } at && DateAt(from.X) is { } own && (at == own + side * k || side > 0 && at < own && at <= k || side < 0 && at > own && own <= k)) made.Add((day, x, from.Y));
            }

        for (var i = 0; i + 1 < days.Count; i++)
            for (var k = 1; k < Between(days[i].Day, days[i + 1].Day); k++)
            {
                var x = days[i].X + (days[i + 1].X - days[i].X) * k / Between(days[i].Day, days[i + 1].Day);
                if (DateAt(x) is { } at && DateAt(days[i].X) is { } own && (at == own + k || at < own && at <= k)) made.Add(((DayOfWeek)(((int)days[i].Day + k) % 7), x, days[i].Y));
            }

        return made.OrderBy(d => d.X).ToList();
    }

    private static int Between(DayOfWeek a, DayOfWeek b) => ((int)b - (int)a + 7) % 7;

    /// <summary>A weekday between two that were read is not there: a word was lost, and what stands under it would go to its neighbour.</summary>
    private static bool Missing(List<DayOfWeek> days) => days.Zip(days.Skip(1)).Any(p => Between(p.First, p.Second) != 1 && !(p.First is DayOfWeek.Friday && p.Second is DayOfWeek.Sunday));

    private static bool IsDayNumber(string text) => Regex.IsMatch(text.Trim(), @"^(?:\d{1,2}|\d{1,2}[/.]\d{1,2}|\d{1,2}月(?:\d{1,2}日)?|\d{1,2}日)$");

    private static bool StartsCell(string text) => CourseCodes.Pattern.Match(text) is { Success: true, Index: 0 };

    // ---------- hours ----------

    private static readonly Regex Clock = new(@"(?<!\d)(?<h>\d{1,2})\s*(?:[:：.](?<m>[0-5]\d))\s*(?<a>[ap]\.?m\.?)?(?!\d)|(?<!\d)(?<h>\d{1,2})\s*(?<a>[ap]\.?m\.?)(?![A-Za-z])|(?<!\d)(?<h>[01]\d|2[0-3])(?<m>[0-5]\d)(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"08:00-08: 45", as a wide typeface is read.</summary>
    private static readonly Regex OpenClock = new(@"(?<![\d:：.])(?<h>\d{1,2})\s*[:：]\s*(?<m>[0-5]\d)(?![\d:：])", RegexOptions.CultureInvariant);
    private static readonly Regex Begins = new(@"\d\s*(?:[ap]\.?m\.?)?\s*(?:-|–|—|~|～|起|至|到)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LostZero = new(@"(?<![\d.:：])(?<h>\d{1,2})\s*[.:：]\s*0{1,2}\s*(?=[ap]?\.?\s?m\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static List<int> Clocks(string text)
    {
        var found = Clock.Matches(text).Select(m => (H: int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture), M: m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : 0, A: m.Groups["a"].Value.ToLowerInvariant())).Where(c => c.H < 24).ToList();
        // "10:00 - 12:00pm": the half said once is that of the last; the ones before it follow the order of the day
        var made = new List<int>();
        for (var i = 0; i < found.Count; i++)
        {
            var (h, m, a) = found[i];
            if (a.StartsWith('p') && h < 12) h += 12;
            if (a.StartsWith('a') && h == 12) h = 0;
            made.Add(h * 60 + m);
        }

        return made;
    }

    private static (int Start, int End)? Span(string text) =>
        Clocks(text) is { Count: >= 2 } c && Regex.IsMatch(text, @"\d\s*(?:[ap]\.?m\.?)?\s*(?:-|–|—|~|～|to|至|到)\s*\d", RegexOptions.IgnoreCase) && c[1] is var end && (end > c[0] ? end : end + 720) is var e && e > c[0] && e - c[0] <= 360 ? (c[0], e) : null;

    /// <summary>
    /// The rows of hours along the side: "08:00-08:45", or a start over an end, or only starts. Hours that go back ("11", "12", "1", "2") are an afternoon's.
    /// </summary>
    private static List<Slot> Slots(List<PlacedText> side)
    {
        // "8.0 am", "5. 00 pm": a zero the reader lost, a space it put in. And a title or a note with a year in it ("Session 2024/2025" is no 20:25) is no label
        side = side.Select(t => t with { Text = LostZero.Replace(OpenClock.Replace(t.Text, "${h}:${m}"), "${h}:00 ") }).Where(t => Regex.Replace(Clock.Replace(TwoYears.Replace(t.Text, "a year is no hour"), " "), @"[^\p{L}]", string.Empty).Length <= 10).ToList();
        // and they stand in one line, or nearly in a photo askew: the clock of a phone's status bar is far from it
        if (side.Where(t => Clocks(t.Text).Count > 0).ToList() is { Count: >= 3 } said && said.Select(t => t.MidX).Order().ElementAt(said.Count / 2) is var line && said.Select(t => t.X1 - t.X0).Order().ElementAt(said.Count / 2) is var wide)
            side = side.Where(t => Math.Abs(t.MidX - line) <= Math.Max(2 * wide, 4 * Math.Min(t.X1 - t.X0, t.Y1 - t.Y0))).ToList();
        // each label is a row of its own when most say from when to when ("09:00-10:00", "10:00-11:00": the end of one is the start of the next)
        var clocked = side.Where(t => Clocks(t.Text).Count > 0).OrderBy(t => t.MidY).ToList();
        var whole = clocked.Where(t => Span(t.Text) is not null).ToList();
        if (whole.Count >= 2 && whole.Count * 2 > clocked.Count)
        {
            // the evening of a school's page has no end ("18:30-"); without a row of its own a class there would be left out
            var usualLength = whole.Select(t => Span(t.Text)!.Value is var p ? p.End - p.Start : 0).Order().ElementAt(whole.Count / 2);
            whole = clocked.Where(t => whole.Contains(t) || Clocks(t.Text).Count == 1 && Begins.IsMatch(t.Text)).ToList();
            var spans = new List<(int Start, int End, double Mid)>();
            foreach (var t in whole)
            {
                var (s, e) = Span(t.Text) ?? (Clocks(t.Text)[0], Clocks(t.Text)[0] + usualLength);
                while (spans.Count > 0 && s < spans[^1].Start && s + 720 < 1440) (s, e) = (s + 720, e + 720);
                spans.Add((s, e, t.MidY));
            }

            return Edged(spans, whole).Select((s, i) => s with { Open = Span(whole[i].Text) is null }).ToList();
        }

        var all = side.SelectMany(t => Clocks(t.Text).Select((c, i) => (At: c, Of: t, Of2: i))).OrderBy(x => x.Of.MidY).ThenBy(x => x.Of2).ToList();
        if (all.Count == 0) return [];
        for (var i = 1; i < all.Count; i++)
            while (all[i].At < all[i - 1].At && all[i].At + 720 < 1440) all[i] = (all[i].At + 720, all[i].Of, all[i].Of2);
        all = all.Where((x, i) => i == 0 || x.At > all[i - 1].At).ToList();
        var steps = all.Zip(all.Skip(1)).Select(p => p.Second.At - p.First.At).ToList();
        var pairs = all.Count % 2 == 0 && all.Count >= 2 && Enumerable.Range(0, all.Count / 2).Select(i => all[2 * i + 1].At - all[2 * i].At).ToList() is var long1
            && long1.Max() - long1.Min() <= 15 && (all.Count == 2 || steps.Where((_, i) => i % 2 == 1).Average() < long1.Average() * 0.9);
        var rows = new List<(int Start, int End, double Mid)>();
        if (pairs)
            for (var i = 0; i < all.Count; i += 2)
                rows.Add((all[i].At, all[i + 1].At, (all[i].Of.MidY + all[i + 1].Of.MidY) / 2));
        else
        {
            var usual = steps.Count == 0 ? 60 : steps.Order().ElementAt(steps.Count / 2);
            for (var i = 0; i < all.Count; i++)
                rows.Add((all[i].At, i + 1 < all.Count ? Math.Min(all[i + 1].At, all[i].At + usual) : all[i].At + usual, all[i].Of.MidY));
        }

        return Edged(rows, pairs ? [] : all.Select(x => x.Of).ToList());
    }

    /// <summary>Where a row begins and ends: at the edges of the cell its hours stand in when every one was seen, else halfway to the next one.</summary>
    private static List<Slot> Edged(List<(int Start, int End, double Mid)> rows, List<PlacedText> labels)
    {
        var made = new List<Slot>();
        if (labels.Count == rows.Count && rows.Count > 1 && labels.All(t => t.Top < t.Y0 - 1 || t.Bottom > t.Y1 + 1) && labels.Zip(labels.Skip(1)).All(p => p.Second.Top >= p.First.Bottom - (p.First.Bottom - p.First.Top) * 0.2))
            return rows.Select((r, i) => new Slot(r.Start, r.End, labels[i].Top, labels[i].Bottom)).ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            var up = i > 0 ? (rows[i - 1].Mid + rows[i].Mid) / 2 : rows.Count > 1 ? rows[0].Mid - (rows[1].Mid - rows[0].Mid) / 2 : double.MinValue;
            var low = i + 1 < rows.Count ? (rows[i].Mid + rows[i + 1].Mid) / 2 : rows.Count > 1 ? rows[i].Mid + (rows[i].Mid - rows[i - 1].Mid) / 2 : double.MaxValue;
            made.Add(new Slot(rows[i].Start, rows[i].End, up, low));
        }

        return made;
    }

    // ---------- a cell ----------

    private static readonly Regex WeeksOf = new(@"[（(\[]?\s*(?:第\s*)?\d{1,2}\s*[-–~,，]\s*\d{1,2}(?:\s*[,，]\s*\d{1,2}(?:\s*[-–]\s*\d{1,2})?)*\s*周\s*[)）\]]?|[（(\[]?\s*[单双]周\s*[)）\]]?|[（(]\s*[单双]\s*[)）]|\b(?:weeks?|minggu)\s*\d{1,2}(?:\s*[-–,]\s*\d{1,2})*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Periods = new(@"[（(]?\s*(?:第\s*)?\d{1,2}(?:\s*[-–~,，]\s*\d{1,2})*\s*节\s*[)）]?", RegexOptions.CultureInvariant);
    private static readonly Regex Teacher = new(@"^(?:[\u4e00-\u9fff]{1,4}(?:老师|教授|副教授|讲师|助教)|(?:(?:Assoc|Asst)\.?\s*)?(?:Prof|Dr|Mr|Mrs|Ms|Mdm|Ts|Encik|Puan)\b\.?\s.{2,40})$", RegexOptions.CultureInvariant);
    private static readonly Regex NotThisWeek = new(@"[\[【(（]?\s*非本周\s*[\]】)）]?", RegexOptions.CultureInvariant);
    private static readonly Regex AtPlace = new(@"[@＠]\s*(?<p>[^\s@,，;；]{2,20}(?:\s\d{1,4})?)", RegexOptions.CultureInvariant);
    private static readonly Regex OnlyRoom = new(@"^(?:(?:[东西南北中]|第[一二三])?(?:田径场|运动场|操场|体育[馆场]|[篮足排羽网]球[馆场]|游泳馆|(?:大)?礼堂|图书馆|报告厅|机房|实验室|线上|网课)|DK\s?[A-Z0-9]{1,2}|[A-Z]{1,3}\s?\d{1,3}(?:[.\-]\d{1,3})?[A-Z]?|[A-Z]?\d{3,4}[A-Z]?|[\u4e00-\u9fff]{1,6}\s?[A-Za-z]?\d{1,2}?-?\d{2,4}|[一二三四五六七八九十]教\s?\d{3}|(?:[A-Z][a-z]+\s+)?(?:Hall|Room|Theatre|Lab|Studio|Dewan|Bilik|Makmal)\s+(?:[A-Z]|\d{1,3}[A-Z]?))$", RegexOptions.CultureInvariant);

    /// <summary>The lines of one cell as one text: a word or a room that was broken at the edge is whole again.</summary>
    private static string Joined(IEnumerable<string> lines) =>
        lines.Aggregate(string.Empty, (a, b) => a.Length == 0 ? b : a + (a[^1] >= 0x2E80 && b[0] >= 0x2E80 || a.EndsWith('-') || b[0] == '-'
            || b.Length <= 4 && Regex.IsMatch(b, @"^[A-Z]?\d{1,4}$") && a.LastIndexOf('@') is >= 0 and var from && !a[from..].Contains(' ') && (a[^1] >= 0x2E80 || char.IsAsciiDigit(a[^1])) ? string.Empty : " ") + b);

    private static TimetableClass? ClassOf(DayOfWeek day, List<string> lines, double top, double bottom, List<Slot> slots, bool apart = false)
    {
        var source = string.Join(' ', lines);
        // who teaches it is no part of the name
        if (lines.Where(l => !Teacher.IsMatch(l)).ToList() is { Count: > 0 } without) lines = without;
        // a narrow block breaks a name or a room anywhere: "数据结" / "构", "@东2-30" / "5", "@外语楼" / "402"
        var text = apart ? string.Join(' ', lines) : Joined(lines);
        if (!text.Any(char.IsLetter)) return null;
        var other = NotThisWeek.IsMatch(text);
        text = NotThisWeek.Replace(text, " ");
        // "1-16周(单周)" says two things about its weeks
        var weeks = string.Join(' ', WeeksOf.Matches(text).Select(w => w.Value.Trim(' ', '(', ')', '（', '）', '[', ']'))) is { Length: > 0 } some ? some : null;
        text = Periods.Replace(WeeksOf.Replace(text, " "), " ");
        // two classes that take turns in one cell ("1-9周 … 10-17周"), or two codes: listed as one, so the student has to look
        var two = Regex.Matches(weeks ?? string.Empty, @"\d\s*(?:周|(?=$))").Count > 1;
        var said = Span(text);
        if (said is not null) text = Regex.Replace(Clock.Replace(text, " "), @"\s(?:-|–|—|~|～|to|至|到)\s", " ");
        string? place = null;
        if (AtPlace.Match(text) is { Success: true } at) (place, text) = (at.Groups["p"].Value.Trim(), text.Remove(at.Index, at.Length));
        else if (lines.Skip(1).LastOrDefault(l => OnlyRoom.IsMatch(l) || ImageEvents.RoomIn(l) is { } r && r.Length >= l.Trim().Length - 2) is { } room && text.LastIndexOf(room, StringComparison.Ordinal) is >= 0 and var i) (place, text) = (room.Trim(), text.Remove(i, room.Length));
        else if (ImageEvents.RoomIn(text) is { } inside && text.IndexOf(inside, StringComparison.Ordinal) is > 0 and var k) (place, text) = (inside, text.Remove(k, inside.Length));
        // the reader drops the space after a code ("ABC123Data Systems"); a stroke at the end is the cell's own border ("Data Systems!")
        var title = Regex.Replace(Regex.Replace(text, @"\b([A-Z]{2,4}\d{3}[A-Z]?)(?=[A-Z][a-z])", "$1 "), @"\s+", " ").Trim(' ', ',', '，', '-', '–', '/', '|', ';', '!', '！');
        title = title.Replace("()", string.Empty, StringComparison.Ordinal).Trim();
        if (title.Length < 2) return null;
        two |= CourseCodes.Pattern.Matches(title).Select(m => m.Value.Replace(" ", string.Empty, StringComparison.Ordinal)).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1 && !Regex.IsMatch(title, @"\d[A-Z]?\s*[&/＆]\s*[A-Z]{2}");
        var (start, end) = (said?.Start ?? -1, said?.End ?? -1);
        var guess = false;
        if (said is null && slots.Count > 0)
        {
            // by the edges of the cell: the first row it covers for a good part, and the last
            var covered = slots.Where(s => Math.Min(bottom, s.To) - Math.Max(top, s.From) > Math.Min(bottom - top, s.To - s.From) * 0.4).ToList();
            if (covered.Count == 0 && slots.MinBy(s => Math.Abs((s.From + s.To) / 2 - (top + bottom) / 2)) is { } near && (top + bottom) / 2 is var mid && mid >= near.From && mid <= near.To) covered = [near];
            if (covered.Count > 0) (start, end, guess) = (covered[0].Start, covered[^1].End, covered[^1].Open);
        }

        return new TimetableClass(day, Hm(start), Hm(end), title, place, source) { Unsure = other || guess || two || start < 0, Weeks = weeks };
    }

    private static string Hm(int t) => t < 0 ? string.Empty : $"{Math.Min(t, 1439) / 60:00}:{Math.Min(t, 1439) % 60:00}";

    /// <summary>
    /// The weeks a class is on, as a timetable or the student writes them: "1-8周", "(1-8,10-16周)", "单周", "week 2-14", "odd"; every week when nothing is
    /// written. Null: it cannot be read.
    /// </summary>
    public static Func<int, bool>? WeeksOn(string? written)
    {
        var text = (written ?? string.Empty).Trim();
        if (text.Length == 0) return _ => true;
        var odd = Regex.IsMatch(text, @"单|\bodd\b", RegexOptions.IgnoreCase);
        var even = Regex.IsMatch(text, @"双|\beven\b", RegexOptions.IgnoreCase);
        var parts = Regex.Matches(text, @"(?<a>\d{1,2})(?:\s*(?:-|–|~|～|至|到|to)\s*(?<b>\d{1,2}))?").Select(m => (From: int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture),
            To: int.Parse(m.Groups["b"].Success ? m.Groups["b"].Value : m.Groups["a"].Value, CultureInfo.InvariantCulture))).ToList();
        if (parts.Count == 0 && !odd && !even || parts.Any(p => p.From < 1 || p.To < p.From) || Regex.IsMatch(Regex.Replace(text, @"周|单|双|第|至|到|weeks?|wks?|minggu|odd|even|to|only|and", " ", RegexOptions.IgnoreCase), @"\p{L}")) return null;
        return week => (parts.Count == 0 || parts.Any(p => week >= p.From && week <= p.To)) && (odd == even || (week % 2 == 1) == odd);
    }

    /// <summary>D2, R4, R5: each class on its day of every week it is on (<see cref="WeeksOn"/>, week 1 is that of <paramref name="from"/>) from <paramref name="from"/> to <paramref name="to"/>, but not on the days off; <see cref="MaxDays"/> and one more when there are more.</summary>
    public static IReadOnlyList<TimetableDay> Days(IReadOnlyList<TimetableClass> classes, DateTime from, DateTime to, IReadOnlyList<(DateTime From, DateTime To)> off)
    {
        var made = new List<TimetableDay>();
        var monday = from.Date.AddDays(-(((int)from.DayOfWeek + 6) % 7));
        var on = classes.Select(c => WeeksOn(c.Weeks)).ToList();
        for (var d = from.Date; d <= to.Date && made.Count <= MaxDays; d = d.AddDays(1))
            if (!off.Any(o => d >= o.From.Date && d <= o.To.Date))
                made.AddRange(classes.Where((c, i) => c.Day == d.DayOfWeek && c.Start.Length > 0 && on[i]?.Invoke((int)(d - monday).TotalDays / 7 + 1) == true).Select(c => new TimetableDay(d, c)));
        return made.Take(MaxDays + 1).ToList();   // one more says that there are more
    }
}
