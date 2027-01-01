using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>One line of a course plan, a table's row with its cells kept apart by tabs, and the page it stands on (1-based).</summary>
public sealed record PlanLine(int Page, string Text);

/// <summary>
/// One dated or numbered row of a course plan (design 48, 4-1, R2). <see cref="Date"/> is null while only a week number is known; <see cref="Kind"/> is
/// "exam", "deadline", "holiday", "class" or "other"; <see cref="ByWeek"/>: the day was counted from the first week, the plan writes none.
/// </summary>
public sealed record PlanRow(int Page, string Source, DateTime? Date, DateTime? Until, int? Week, int? WeekUntil, string Start, string End, string What, string Kind)
{
    public bool ByWeek { get; init; }

    /// <summary>The day comes from a break the plan gives no number or date for, taken as one week after the row above it.</summary>
    public bool BreakAssumed { get; init; }

    /// <summary>The days are those of the table's row or of the week, not of the thing itself ("16-20 Nov | Midterm test").</summary>
    public bool OfWeek { get; init; }

    /// <summary>
    /// The thing is on one of the days from <see cref="Date"/> to <see cref="Until"/> and the plan does not say which: an exam or a hand-in of a week, a
    /// public holiday in a week. A break takes all of its days.
    /// </summary>
    public bool InSpan => Until is not null && !ByWeek && (Kind is "exam" or "deadline" || Kind == "holiday" && OfWeek && !CoursePlanReader.TakesTheWeek(What));
}

/// <summary>What a course plan says: its rows, its course, and what still has to be asked before days can be given.</summary>
public sealed record CoursePlan(IReadOnlyList<PlanRow> Rows, string? Course)
{
    /// <summary>R4: dates are written, but no year and nothing to work it out from. <see cref="YearGuess"/> is offered.</summary>
    public bool NeedsYear { get; init; }

    public int YearGuess { get; init; }

    /// <summary>R5: rows give a week number and no day, and no row gives both.</summary>
    public bool NeedsWeekOne { get; init; }

    /// <summary>More rows than are taken (R7).</summary>
    public bool Cut { get; init; }
}

/// <summary>
/// Design 48, 4-1: the dates of a course plan are found by the program; a model is only asked what a row is about. A pure function over the lines of the
/// document: no file, no clock, no model.
/// </summary>
public static class CoursePlanReader
{
    public const int MaxPages = 20;
    public const int MaxRows = 80;

    /// <summary>
    /// The rows of a page from its words and where they stand (a table's cells wrap: "Chapter 4: Normal" / "forms" is one cell). Words on one height are
    /// a line; lines closer to each other than the rows of the page are one row; a wide gap between two words is the edge of a cell. Where the table has
    /// borders (<paramref name="rules"/>), they say it: how a cell is set in its row and how it wraps does not matter then.
    /// </summary>
    public static IReadOnlyList<PlanLine> Rows(int page, IReadOnlyList<(string Text, double X0, double Y0, double X1, double Y1)> words,
        IReadOnlyList<(bool Flat, double At, double From, double To)>? rules = null)
    {
        if (words.Count == 0) return [];
        if (rules is { Count: > 6 } && Ruled(page, words, rules) is { } bordered) return bordered;
        var high = Median(words.Select(w => w.Y1 - w.Y0));
        var lines = Heights(words);
        // the columns: where a cell begins after a wide gap, in three lines or more
        var letter = Median(words.Where(w => w.Text.Length > 0).Select(w => (w.X1 - w.X0) / w.Text.Length));
        var starts = lines.SelectMany(l => l.Where((w, i) => i == 0 || w.X0 - l[i - 1].X1 > letter * 2.5).Select(w => w.X0)).Order().ToList();
        var columns = new List<double>();
        for (var i = 0; i < starts.Count;)
        {
            var j = i;
            while (j < starts.Count && starts[j] - starts[i] < letter * 1.5) j++;
            if (j - i >= 3) columns.Add(starts[i]);
            i = Math.Max(j, i + 1);
        }

        int Column(double x) => columns.FindLastIndex(c => x >= c - letter);
        var gaps = lines.Zip(lines.Skip(1)).Select(p => p.Second.Min(w => w.Y0) - p.First.Max(w => w.Y1)).ToList();
        // the rows of a table stand further apart than the lines of a cell; with one distance everywhere a line is a row
        var (near, far) = (gaps.Count == 0 ? 0 : gaps.Min(), gaps.Count == 0 ? 0 : Percentile(gaps, 0.75));
        var split = far - near > high * 0.25 ? (near + far) / 2 : double.NegativeInfinity;
        // a table without borders made with Word has no more room between two rows than between two lines of a cell. There a line with nothing in the first column goes on
        // with the row above when it is what did not fit any more: every cell it has words in was full
        var rights = Enumerable.Range(0, columns.Count).Select(k => k + 1 < columns.Count ? columns[k + 1] - letter * 0.8
            : lines.SelectMany(l => l.Where(w => Column(w.X0) == k)).Select(w => w.X1).DefaultIfEmpty(0).Max()).ToList();
        List<(int At, double Left, double Right, double First)> CellsOf(int line) => lines[line].GroupBy(w => Math.Max(0, Column(w.X0)))
            .Select(g => (g.Key, g.Min(w => w.X0), g.Max(w => w.X1), g.MinBy(w => w.X0) is var f && f.Text.Length > 1 && Wide(f.Text[0]) ? (f.X1 - f.X0) / f.Text.Length : f.X1 - f.X0)).ToList();
        bool GoesOn(int line)
        {
            var own = CellsOf(line);
            if (own.Any(c => c.At == 0)) return false;
            var above = CellsOf(line - 1);
            return own.All(c => above.FirstOrDefault(a => a.At == c.At) is { Right: > 0 } a && a.Right + c.First > rights[c.At] - letter);
        }

        // a cell above that wraps comes close to the row under it: where the week has its own number, "W3" and "W4" are two rows however near they stand (12-25)
        bool Numbered(int line) => RowNumber.IsMatch(Said(lines[line].Where(w => Column(w.X0) <= 0)).Trim());

        var made = new List<PlanLine>();
        for (var i = 0; i < lines.Count;)
        {
            var end = i + 1;
            while (end < lines.Count && columns.Count >= 2 && !(Numbered(end) && Enumerable.Range(i, end - i).Any(Numbered)) && (gaps[end - 1] < split || double.IsNegativeInfinity(split) && GoesOn(end))) end++;
            if (columns.Count < 2)
            {
                made.Add(new PlanLine(page, Said(lines[i])));
                i = end;
                continue;
            }

            var cells = lines.Skip(i).Take(end - i).SelectMany(l => l).GroupBy(w => Math.Max(0, Column(w.X0))).ToDictionary(g => g.Key, g => Said(g));
            made.Add(new PlanLine(page, string.Join('\t', Enumerable.Range(0, cells.Keys.Max() + 1).Select(k => cells.GetValueOrDefault(k, string.Empty)))));
            i = end;
        }

        return made;
    }

    /// <summary>The rows of the tables with borders, and between them the other lines of the page; null when no table has borders.</summary>
    private static List<PlanLine>? Ruled(int page, IReadOnlyList<(string Text, double X0, double Y0, double X1, double Y1)> words, IReadOnlyList<(bool Flat, double At, double From, double To)> rules)
    {
        const double Near = 0.004;
        var flat = rules.Where(r => r.Flat).ToList();
        var upright = rules.Where(r => !r.Flat).ToList();
        static double? Best(IEnumerable<(bool Flat, double At, double From, double To)> of, double across, Func<double, bool> side, bool most)
        {
            var at = of.Where(r => r.From - Near <= across && across <= r.To + Near && side(r.At)).Select(r => (double?)r.At).ToList();
            return at.Count == 0 ? null : most ? at.Max() : at.Min();
        }

        var cells = new List<(double Top, double Bottom, double Left, double Right, List<(string Text, double X0, double Y0, double X1, double Y1)> Words)>();
        var free = new List<(string Text, double X0, double Y0, double X1, double Y1)>();
        foreach (var w in words)
        {
            var (x, y) = ((w.X0 + w.X1) / 2, (w.Y0 + w.Y1) / 2);
            var (from, to) = (Best(upright, y, a => a <= x, true), Best(upright, y, a => a > x, false));
            if (Best(flat, x, a => a <= y, true) is { } top && Best(flat, x, a => a > y, false) is { } bottom && (from is not null || to is not null))
            {
                // no border at the outer side of a table: it ends where its lines end
                var line = flat.Where(r => Math.Abs(r.At - top) < Near).ToList();
                var (left, right) = (from ?? line.Min(r => r.From), to ?? line.Max(r => r.To));
                var at = cells.FindIndex(c => Math.Abs(c.Top - top) < Near && Math.Abs(c.Bottom - bottom) < Near && Math.Abs(c.Left - left) < Near && Math.Abs(c.Right - right) < Near);
                if (at < 0) cells.Add((top, bottom, left, right, [w]));
                else cells[at].Words.Add(w);
            }
            else free.Add(w);
        }

        static List<double> Steps(IEnumerable<double> of)
        {
            var made = new List<double>();
            foreach (var v in of.Order()) if (made.Count == 0 || v - made[^1] >= Near) made.Add(v);
            return made;
        }

        var lefts = Steps(cells.Select(c => c.Left));
        var tops = Steps(cells.Select(c => c.Top));
        // a frame around the page or a box around a paragraph is no table
        if (lefts.Count < 2 || tops.Count < 3) return null;
        var rows = new List<(double At, PlanLine Line)>();
        foreach (var top in tops)
        {
            // a week or a day over several rows (one week with two classes) counts in each of them, so do the first two columns
            // what is due or done is no part of the next week's row again
            var on = cells.Where(c => Math.Abs(c.Top - top) < Near || c.Top < top && c.Bottom > top + Near && lefts.Count(l => l < c.Left - Near) < 2).ToList();
            var text = lefts.Select(l => string.Join(' ', on.Where(c => Math.Abs(c.Left - l) < Near).OrderBy(c => c.Top).Select(c => Said(c.Words)))).ToList();
            while (text.Count > 0 && text[^1].Length == 0) text.RemoveAt(text.Count - 1);
            if (text.Count > 0) rows.Add((top, new PlanLine(page, string.Join('\t', text))));
        }

        // what stands outside: headings, notes, a list under the table
        if (free.Count > 0)
            foreach (var line in Heights(free)) rows.Add((line.Average(w => (w.Y0 + w.Y1) / 2), new PlanLine(page, Said(line))));
        return rows.OrderBy(r => r.At).Select(r => r.Line).ToList();
    }

    /// <summary>The words by the height they stand on, each line from left to right.</summary>
    private static List<List<(string Text, double X0, double Y0, double X1, double Y1)>> Heights(IEnumerable<(string Text, double X0, double Y0, double X1, double Y1)> words)
    {
        var all = words.OrderBy(w => (w.Y0 + w.Y1) / 2).ThenBy(w => w.X0).ToList();
        var high = Median(all.Select(w => w.Y1 - w.Y0));
        var lines = new List<List<(string Text, double X0, double Y0, double X1, double Y1)>>();
        foreach (var w in all)
            if (lines.Count > 0 && Math.Abs(lines[^1].Average(x => (x.Y0 + x.Y1) / 2) - (w.Y0 + w.Y1) / 2) < high * 0.5) lines[^1].Add(w);
            else lines.Add([w]);
        foreach (var l in lines) l.Sort((a, b) => a.X0.CompareTo(b.X0));
        return lines;
    }

    /// <summary>Words of one cell or one line as text. Chinese has no space between words, and the small gap Word sets beside a number is none either.</summary>
    private static string Said(IEnumerable<(string Text, double X0, double Y0, double X1, double Y1)> words)
    {
        var text = new StringBuilder();
        foreach (var line in Heights(words))
        {
            double? right = null;
            foreach (var w in line)
            {
                var letter = (w.X1 - w.X0) / Math.Max(1, w.Text.Length);
                var wide = text.Length > 0 && w.Text.Length > 0 && (Wide(text[^1]) || Wide(w.Text[0]));
                var broken = right is null && text.Length > 1 && text[^1] == '-' && char.IsLower(text[^2]) && w.Text.Length > 0 && char.IsLower(w.Text[0]);   // a word cut at the end of its line
                if (text.Length > 0 && !broken && !(wide && (right is not { } r || w.X0 - r < letter * 0.7))) text.Append(' ');
                text.Append(w.Text);
                right = w.X1;
            }
        }

        return text.ToString();
    }

    private static bool Wide(char c) => c >= '\u2E80' || c is '—' or '…' or '“' or '”';

    private static double Median(IEnumerable<double> of) => Percentile(of.ToList(), 0.5);

    private static double Percentile(List<double> of, double share)
    {
        if (of.Count == 0) return 0;
        of = [.. of.Order()];
        return of[Math.Min(of.Count - 1, (int)(of.Count * share))];
    }

    // ---------- weeks ----------

    private const string ZhNumber = "[一二三四五六七八九十]{1,3}";

    private static readonly Regex WeekWord = new(
        $@"\b(?:weeks?|wks?|minggu(?:\s+ke)?)\s*[-.:]?\s*(?<a>\d{{1,2}})(?:\s*(?:-|–|to|&|and|hingga)\s*(?:(?:week|wk|minggu)\s*)?(?<b>\d{{1,2}}))?(?![\d%]|\s*(?:marks?|hours?))"
        + $@"|(?<![A-Za-z0-9])W(?<a>\d{{1,2}})(?:\s*[-–]\s*W?(?<b>\d{{1,2}}))?(?![\dA-Za-z])"
        + $@"|第\s*(?<a>\d{{1,2}}|{ZhNumber})\s*(?:(?:-|–|—|~|到|至|、)\s*(?:第\s*)?(?<b>\d{{1,2}}|{ZhNumber})\s*)?(?:教学)?周",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WeekHead = new(@"^(?:week(?:\s*(?:no\.?|number|#))?|wk|minggu(?:\s*ke)?|周次|教学周|周)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex RowNumber = new(@"^(?:(?:w|wks?\.?|weeks?|minggu)\s*)?\d{1,2}$|^第\s*[\d一二三四五六七八九十]{1,3}\s*周$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex NumberAlone = new(@"^(?<a>\d{1,2})(?:\s*(?:-|–|&|,)\s*(?<b>\d{1,2}))?$", RegexOptions.CultureInvariant);

    private static int Number(string said) => int.TryParse(said, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : ChineseNumber(said);

    private static int ChineseNumber(string said)
    {
        const string digits = "一二三四五六七八九";
        var ten = said.IndexOf('十');
        if (ten < 0) return digits.IndexOf(said[0]) + 1;
        return (ten == 0 ? 1 : digits.IndexOf(said[0]) + 1) * 10 + (ten + 1 < said.Length ? digits.IndexOf(said[ten + 1]) + 1 : 0);
    }

    // ---------- dates ----------

    /// <summary>The dates a plan writes that no other reader of the program takes: "2026/12/18", "18-12-2026", "3-Dec", "2026.12.18".</summary>
    private static string Plain(string line)
    {
        var t = Regex.Replace(line, @"(?<!\d)(?<y>20\d{2})[/.](?<m>\d{1,2})[/.](?<d>\d{1,2})(?!\d)", "${y}-${m}-${d}");
        t = Regex.Replace(t, @"(?<!\d)(?<d>\d{1,2})[-.](?<m>\d{1,2})[-.](?<y>20\d{2})(?!\d)", "${d}/${m}/${y}");
        // "Nov 25-27": the month once, before two days
        t = Regex.Replace(t, @"\b(?<m>Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?\s+(?<a>\d{1,2})\s*[-–]\s*(?<b>\d{1,2})(?!\d|[:.]\d|\s*(?:am|pm)\b)(?:,?\s*(?<y>20\d{2}))?",
            m => $"{m.Groups["a"].Value} {m.Groups["m"].Value} {m.Groups["y"].Value}".TrimEnd() + " - " + $"{m.Groups["b"].Value} {m.Groups["m"].Value} {m.Groups["y"].Value}".TrimEnd(), RegexOptions.IgnoreCase);
        return Regex.Replace(t, @"(?<!\d)(?<d>\d{1,2})-(?<m>Jan|Feb|Mac|Mar|Apr|Mei|May|Jun|Jul|Julai|Ogos|Aug|Sep|Sept|Okt|Oct|Nov|Dis|Dec)[a-z]*(?:-(?<y>(?:20)?\d{2}))?(?![A-Za-z\d])",
            m => $"{m.Groups["d"].Value} {m.Groups["m"].Value}" + (m.Groups["y"] is { Success: true } y ? " " + (y.Length == 2 ? "20" + y.Value : y.Value) : string.Empty),
            RegexOptions.IgnoreCase);
    }

    private static readonly Regex YearIn = new(@"20\d{2}", RegexOptions.CultureInvariant);

    /// <summary>The days a line writes with digits, counted from <paramref name="from"/> when it names no year; a weekday alone is no date of a plan.</summary>
    private static List<(string Text, DateTime Date)> Days(string line, DateTime from)
    {
        var t = Plain(line);
        if (RelativeDates.WeekdayMismatch(t)) t = RelativeDates.WithoutWeekdays(t);
        return ImageEvents.DatesIn(t, from, []).Where(d => d.Text.Any(char.IsDigit)).ToList();
    }

    // ---------- the year ----------

    private static readonly Regex TwoYears = new(@"(?<!\d)(?<a>20\d{2})\s*[/\-–—]\s*(?<b>20\d{2}|\d{2})(?![\d/\-])", RegexOptions.CultureInvariant);

    private static readonly Regex TermYear = new(@"\b(?:semester|sem|term|trimester|spring|fall|autumn|summer|winter)\s*(?:[1-3]|I{1,3})?\s*[,/(\-–]?\s*(?<y>20\d{2})(?!\s*[/\-–]\s*\d)|(?<y>20\d{2})\s*(?:年)?\s*(?:[春秋夏冬]|(?:spring|fall|autumn|summer|winter)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R4: the day the dates with no year are counted from. In order: a date written with its year (the first of the others is within 300 days of it and
    /// on the side of it where it stands), the years of the session ("2026/2027": from July on the first), the year of the semester, the weekdays that
    /// stand beside the dates. Null when nothing says it; no line has such a date: today's year will do.
    /// </summary>
    private static DateTime? From(IReadOnlyList<PlanLine> lines, DateTime today, out bool dated)
    {
        var year = today.Year;
        var start = new DateTime(year, 1, 1);
        // the first date with no year, as a month and a day
        var firstAt = -1;
        (int Month, int Day)? first = null;
        var written = new List<(int At, DateTime Date)>();
        for (var i = 0; i < lines.Count; i++)
        {
            foreach (var d in Days(lines[i].Text, start.AddDays(RelativeDates.YearRollDays)))
                if (YearIn.IsMatch(d.Text)) written.Add((i, d.Date));
                else if (first is null) (first, firstAt) = ((d.Date.Month, d.Date.Day), i);
        }

        dated = first is not null || written.Count > 0;
        if (first is not { } f) return start;
        DateTime? On(int y) => f.Day <= DateTime.DaysInMonth(y, f.Month) ? new DateTime(y, f.Month, f.Day) : null;
        if (written.Count > 0)
        {
            var near = written.MinBy(w => Math.Abs(w.At - firstAt));
            var fits = Enumerable.Range(near.Date.Year - 1, 3).Select(On).OfType<DateTime>()
                .Where(d => near.At >= firstAt ? d <= near.Date.AddDays(7) && near.Date - d < TimeSpan.FromDays(300) : d >= near.Date.AddDays(-7) && d - near.Date < TimeSpan.FromDays(300)).ToList();
            if (fits.Count == 1) return fits[0].AddDays(-60);
        }

        var text = string.Join('\n', lines.Select(l => l.Text));
        if (TwoYears.Match(text) is { Success: true } two && int.Parse(two.Groups["a"].Value, CultureInfo.InvariantCulture) is var a
            && int.Parse(two.Groups["b"].Value, CultureInfo.InvariantCulture) % 100 == (a + 1) % 100 && On(f.Month >= 7 ? a : a + 1) is { } session)
            return session.AddDays(-60);
        if (TermYear.Match(text) is { Success: true } term && On(int.Parse(term.Groups["y"].Value, CultureInfo.InvariantCulture)) is { } inTerm) return inTerm.AddDays(-60);

        // the weekdays beside the dates fit one year only
        var score = Enumerable.Range(year - 1, 3).Select(y => (Year: y, Hits: lines.Sum(l => WeekdayFits(l.Text, y)))).OrderByDescending(s => s.Hits).ToList();
        if (score[0].Hits >= 2 && score[0].Hits > score[1].Hits && On(score[0].Year) is { } fitting) return fitting.AddDays(-60);
        return null;
    }

    private static int WeekdayFits(string line, int year)
    {
        var t = Plain(line);
        if (RelativeDates.WeekdayOnLine(t) is not { } said) return 0;
        var days = ImageEvents.DatesIn(RelativeDates.WithoutWeekdays(t), new DateTime(year, 1, 1).AddDays(RelativeDates.YearRollDays), []).Where(d => d.Text.Any(char.IsDigit) && !YearIn.IsMatch(d.Text)).ToList();
        return days.Count == 1 && days[0].Date.Year == year && days[0].Date.DayOfWeek == said.Day ? 1 : 0;
    }

    // ---------- what a row is ----------

    private static readonly Regex Exam = new(@"\bassessment\s*\d{0,2}\s*[:：]\s*\p{L}|\b(?:exam(?:ination)?s?|test|quiz(?:zes)?|(?:lab|class|term|online|module)\s+tests|mid-?\s?term|viva|(?:project|group|final|oral|individual)\s+(?:presentations?|demos?)|peperiksaan|ujian|kuiz|pembentangan)\b(?!\s+(?:techniques?|tips|review|preparation))|考试|测验|小测|期中考|期末考|(?<!软件|单元|集成|系统|性能|压力|回归|功能|自动化|[黑白]盒)测试(?!用例|方法|技术)|答辩",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Deadline = new(@"\b(?:due|submit|submission|submissions|deadline|hand[- ]?in|hantar|penghantaran|serahan|tarikh\s+akhir|last\s+day\s+to)\b|截止|提交|上交|[交缴](?:作业|报告|论文|稿|初稿|终稿)|(?:^|[日号前周\s，,；;：:）)])[交缴](?!流|叉|互|通|换|易|大|接|融|友|际|响|界|情|班|替|织|付|费)|(?:作业|报告|论文)[一二三四五六七八九十\d]*\s*(?:交|截止)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Holiday = new(@"\b(?:holidays?|(?:mid-?\s?)?(?:semester|term|session)\s+break|break\s+week|spring\s+break|reading\s+week|study\s+week|revision\s+week|no\s+(?:class(?:es)?|lectures?)|cuti|minggu\s+ulang\s?kaji|thanksgiving|public\s+holiday)\b|放假|假期|停课|休息周|复习周|国庆节|中秋节|元旦|春节",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The kind by the words of the row alone: the floor under the model's answer (marking one too many is no fault, missing one is).</summary>
    public static string KindOf(string text) =>
        Exam.IsMatch(text) ? "exam" : Deadline.IsMatch(text) ? "deadline" : Holiday.IsMatch(text) ? "holiday" : "class";

    // the column of what is handed in, and what stands in it: a piece of work, not one that is only given out that week ("布置作业1", "Assignment 2 released")
    private static readonly Regex WorkHead = new(@"^(?:.{0,6}(?:作业|考核|考查|提交物|成果)(?:\s*[与和、/及]?\s*(?:作业|考核|要求|安排|测验|考试|提交))?|(?:assessments?|assignments?|deliverables?|coursework|homework|due|deadlines?|hand-?\s?ins?)(?:\s*(?:/|&|and|,)?\s*(?:assessments?|assignments?|deadlines?|tests?|quizzes|dates?|due))*|tugasan|penilaian|pentaksiran)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex WorkSaid = new(@"\b(?:assignment|homework|hw|report|essay|worksheet|problem\s+set|pset|project|proposal|draft|portfolio|tugasan|laporan|esei|kertas\s+kerja)\b|(?:作业|报告|论文|习题|练习|大作业|小结|综述|方案|设计书|说明书)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OnlyWork = new(@"^(?:assignments?|homework|deliverables?|hand-?\s?ins?|(?:课后|平时)?作业|提交物|tugasan)(?:\s+due)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ToRead = new(@"^(?:read(?:ings?)?|chapters?|ch\.?|sections?|sec\.?|parts?\s+of|pp?\.|textbook|none|no\s|see\s|第.{1,4}[章节]|阅读|预习|教材|无|暂无)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex HandedOut = new(@"\b(?:released?|handed\s+out|hand-?\s?out|given|distributed|announced|posted|available|issued|assigned|out|briefing|consultations?|discussions?|meetings?|feedback|begins?|starts?|diberi(?:kan)?|edaran)\b|布置|下发|发布|发放|开始|选题|讲解|讲评|答疑|咨询|讨论|反馈", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // ---------- the reading ----------

    /// <summary>
    /// R2, R4, R5. <paramref name="year"/>: the student's answer to "which year"; <paramref name="weekOne"/>: the day week 1 begins, as the student said.
    /// </summary>
    public static CoursePlan Read(IReadOnlyList<PlanLine> lines, DateTime today, int? year = null, DateTime? weekOne = null)
    {
        today = today.Date;
        lines = Months(Plainly(lines.Where(l => l.Text.Trim().Length > 0).ToList()));
        var course = CourseOf(lines);
        var from = From(lines, today, out var dated);
        var needsYear = from is null && dated && year is null;
        var start = from ?? new DateTime(year ?? today.Year, 1, 1);
        if (from is null && year is { } y0) start = FirstOf(lines, y0) ?? start;
        var rows = new List<PlanRow>();
        var weekColumn = false;
        var work = (At: -1, Of: 0, Only: false);
        PlanRow? above = null;
        var aboveLine = string.Empty;
        var under = 0;
        foreach (var line in lines)
        {
            if (OfTheFile.IsMatch(line.Text.Trim())) continue;
            var cells = line.Text.Split('\t', StringSplitOptions.TrimEntries);
            if (cells.Length > 1 && cells.Any(c => WorkHead.IsMatch(c)) && cells.All(c => c.Length <= 40 && !c.Any(char.IsDigit))) work = (Array.FindIndex(cells, c => WorkHead.IsMatch(c)), cells.Length, cells.First(c => WorkHead.IsMatch(c)) is var head && OnlyWork.IsMatch(head));
            if (cells.Length > 1 && WeekHead.IsMatch(cells[0])) { weekColumn = true; above = null; continue; }
            var text = Regex.Replace(line.Text.Replace("\t", "  ").Trim(), @"[^\S ]+", " ");
            var days = Days(line.Text.Replace('\t', ' '), start.AddDays(RelativeDates.YearRollDays));
            (int A, int? B)? week = null;
            // "Mid-semester test (Weeks 1-6)" in the table of the marks says what the test is about: it was an exam that lasted six weeks (12-25)
            var itself = WeekAsked.Itself(line.Text);
            // "Test 1 in Week 9, covers Weeks 1-7": the week that stands before what it covers is its own. The whole line was left out, test and all (01-01)
            var opens = cells.Length > 1 && (WeekWord.IsMatch(cells[0]) || NumberAlone.IsMatch(cells[0]));
            var inItsOwn = !opens && days.Count == 0 && InItsOwn(text);
            if (WeekWord.Match(itself) is { Success: true } w) week = (Number(w.Groups["a"].Value), w.Groups["b"].Success ? Number(w.Groups["b"].Value) : null);
            else if (weekColumn && cells.Length > 1 && NumberAlone.Match(cells[0]) is { Success: true } n) week = (Number(n.Groups["a"].Value), n.Groups["b"].Success ? Number(n.Groups["b"].Value) : null);
            if (week is { A: < 1 or > 30 } or { B: > 30 } || !inItsOwn && !opens && OfWeeks.IsMatch(text)) week = null;
            if (days.Count == 0 && week is null)
            {
                if (cells.Length == 1 && OfWeeks.IsMatch(text) || WeekWord.IsMatch(line.Text) && !WeekWord.IsMatch(itself)) { above = null; continue; }
                // a break on a line of its own between two weeks, with neither number nor day: a week that has no number (Counted sees whether there is room for one)
                if (cells.Length == 1 && text.Length <= 80 && KindOf(text) == "holiday" && TakesTheWeek(text) && rows.Count > 0 && rows[^1].Week is not null)
                {
                    rows.Add(new PlanRow(line.Page, Clip(text), null, null, null, null, string.Empty, string.Empty, WhatOf(line.Text, "holiday"), "holiday"));
                    above = null;
                    continue;
                }

                // "Final exam all topics 40%" under "Assignment 2 group project due Week 12 25%": a list of what is marked, each line with its week behind its name. This one
                // names none, and the week of the line above is not its own: no day is better than a wrong one (01-01)
                var listed = cells.Length == 1 && above is { Kind: "exam" or "deadline" } && (KindOf(text) == "exam" || KindOf(text) == "deadline" && Share.IsMatch(text)) && NamedFirst(aboveLine, start);
                // nothing of its own: it belongs to the row above it (a table's cell that is empty, or the next line of the same entry)
                var follows = !listed && above is not null && line.Page - above.Page <= 1 && (cells.Length > 1 && cells[0].Length == 0 || cells.Length == 1 && under < 1 && !Regex.IsMatch(text, @"^[A-Z][A-Z \-&]{3,}$|[:：]$|^\d+[.、)]"));
                if (follows && above is not null)
                {
                    under++;
                    var kind = KindOf(text);
                    if (kind != "class") rows.Add(above with { Page = line.Page, Source = Clip(text), What = WhatOf(line.Text, kind), Kind = kind, Start = TimeIn(text).Start, End = TimeIn(text).End });
                    else if (above.What.Length + text.Length < 120 && rows.Count > 0 && ReferenceEquals(rows[^1], above) && above.Kind == "class" && cells.Length > 1)
                        rows[^1] = above = above with { Source = Clip(above.Source + " " + text), What = Join(above.What, WhatOf(line.Text, "class")) };
                    continue;
                }

                // a break between two weeks that has neither number nor day of its own
                if (KindOf(text) == "holiday" && text.Length <= 80 && rows.Count > 0 && rows[^1].Week is not null)
                    rows.Add(new PlanRow(line.Page, Clip(text), null, null, null, null, string.Empty, string.Empty, WhatOf(line.Text, "holiday"), "holiday"));
                above = null;
                continue;
            }

            under = 0;
            if (cells.Length > 1)
            {
                // "实验报告" in the column of the homework: it has no word like "due", but there it is handed in that week
                // under "Assignments" or 「作业」 everything is one, whatever it is called ("Picobot program"), but not what is to be read; under "Assessment" only what is named so
                var owed = work.At >= 0 && cells.Length == work.Of && (WorkSaid.IsMatch(cells[work.At]) || work.Only && cells[work.At].Count(char.IsLetter) >= 3 && !ToRead.IsMatch(cells[work.At]))
                    && !HandedOut.IsMatch(cells[work.At]) && KindOf(cells[work.At]) == "class" ? cells[work.At] : null;
                if (inItsOwn) cells = [.. cells.Select(ByItself)];
                var row = OfCells(line, cells, week, start, owed);
                rows.AddRange(row);
                (above, aboveLine) = (row[^1], text);
                continue;
            }

            var span = SpanOf(text, start);
            var name = inItsOwn ? ByItself(text) : text;
            // "due on 12 Oct (extended from 5 Oct)", "Lab 1: 5 Oct, Lab 2: 19 Oct" on one line of prose: an item for each day, cut before the next one
            var parts = span.Until is null && days.Count > 1 ? Pieces(text, days) : [(text, span.From)];
            foreach (var (piece, day) in parts)
            {
                var kind = KindOf(piece);
                var (s, e) = TimeIn(piece);
                // "Week 5 (2-6 Nov): normal forms, assignment 1 due 6 Nov": the hand-in has its own day beside those of the week
                var own = kind != "class" && span.Beside is { } beside ? beside : (DateTime?)null;
                rows.Add(new PlanRow(line.Page, Clip(piece), own ?? day, own is null ? span.Until : null, week?.A, week?.B, s, e, WhatOf(piece == text && KindOf(name) == kind && kind != "class" ? name : piece, kind), kind) { OfWeek = week is not null && own is null });
            }

            (above, aboveLine) = (rows[^1], text);
        }

        rows.RemoveAll(r => Section.IsMatch(r.What));
        rows = Counted(rows, weekOne, out var needsWeekOne);
        rows.RemoveAll(r => r.Kind == "class" && !Joining.Replace(r.What, string.Empty).Any(char.IsLetter));   // a day with nothing beside it, or only the number of the class ("# 12")
        // the days are written; one sentence that says "week 1" is not worth a question
        if (needsWeekOne && rows.Where(r => r.Date is null && r.Week is not null).ToList() is var bare && bare.All(r => r.Kind == "class") && bare.Count * 4 < rows.Count)
        {
            needsWeekOne = false;
            rows.RemoveAll(bare.Contains);
        }

        var cut = rows.Count > MaxRows;
        return new CoursePlan(rows.Take(MaxRows).ToList(), course)
        {
            NeedsYear = needsYear, YearGuess = needsYear ? Guess(lines, today) : 0, NeedsWeekOne = needsWeekOne, Cut = cut,
        };
    }

    private static readonly Regex CodeLine = new(@"\bcourse\s*(?:code|no\.?|number|id)\b|\bkod\s+kursus\b|\bsubject\s+code\b|课程(?:代码|编号|代号|号)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The code of the course: the one beside "Course code" (what must be passed first may stand above it), else the first at the top.</summary>
    private static string? CourseOf(IReadOnlyList<PlanLine> lines)
    {
        static IEnumerable<string> Codes(string text) => CourseCodes.Pattern.Matches(text).Select(m => Regex.Replace(m.Value, @"\s+", string.Empty).ToUpperInvariant());
        return lines.Take(60).Where(l => CodeLine.IsMatch(l.Text)).SelectMany(l => Codes(l.Text[CodeLine.Match(l.Text).Index..])).FirstOrDefault() ?? lines.Take(40).SelectMany(l => Codes(l.Text)).FirstOrDefault();
    }

    private static DateTime? FirstOf(IReadOnlyList<PlanLine> lines, int year) =>
        lines.SelectMany(l => Days(l.Text, new DateTime(year, 1, 1).AddDays(RelativeDates.YearRollDays))).Where(d => !YearIn.IsMatch(d.Text)).Select(d => (DateTime?)new DateTime(year, d.Date.Month, Math.Min(d.Date.Day, DateTime.DaysInMonth(year, d.Date.Month))).AddDays(-60)).FirstOrDefault();

    /// <summary>The year that puts the plan's first day closest to today.</summary>
    private static int Guess(IReadOnlyList<PlanLine> lines, DateTime today) =>
        Enumerable.Range(today.Year - 1, 3).OrderBy(y => FirstOf(lines, y) is { } f ? Math.Abs((f.AddDays(60) - today).TotalDays) : double.MaxValue).First();

    /// <summary>R5: the Monday of a week from the rows that give both (the nearest one before it, else after it), else from the first week the student named.</summary>
    private static List<PlanRow> Counted(List<PlanRow> rows, DateTime? weekOne, out bool ask)
    {
        static DateTime Monday(DateTime d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
        ask = false;
        // the breaks with no number and no day push the weeks after them on by one
        var pushed = new List<int>();
        for (var i = 0; i < rows.Count; i++)
            if (rows[i] is { Date: null, Week: null } && !NoRoom(i)) pushed.Add(i);
        // the dates on both sides follow each other with no week between them: the break is in the week it stands under
        bool NoRoom(int i)
        {
            var before = rows.Take(i).LastOrDefault(r => r is { Date: not null, Week: not null });
            var after = rows.Skip(i + 1).FirstOrDefault(r => r is { Date: not null, Week: not null });
            return before is not null && after is not null && (Monday(after.Date!.Value) - Monday(before.Date!.Value)).Days == 7 * (after.Week!.Value - before.Week!.Value);
        }

        int Pushes(int from, int to) => from <= to ? pushed.Count(p => p > from && p < to) : -pushed.Count(p => p > to && p < from);
        var known = Enumerable.Range(0, rows.Count).Where(i => rows[i] is { Date: not null, Week: not null }).Select(i => (At: i, Week: rows[i].Week!.Value, Monday: Monday(rows[i].Date!.Value))).ToList();
        var made = new List<PlanRow>();
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (r.Date is not null) { made.Add(r); continue; }
            var (at, week) = r.Week is { } own ? (i, own) : (i - 1, rows.Take(i).LastOrDefault(x => x.Week is not null)?.Week ?? 0);
            DateTime? monday = null;
            if (week > 0 && known.Count > 0)
            {
                var near = known.Where(k => k.At <= at).Select(k => ((int, int, DateTime)?)k).LastOrDefault() ?? known[0];
                monday = near.Item3.AddDays(7 * (week - near.Item2 + Pushes(near.Item1, at)));
            }
            else if (week > 0 && weekOne is { } first) monday = Monday(first).AddDays(7 * (week - 1 + pushed.Count(p => p < at)));
            else if (week > 0) ask |= r.Kind != "class" || r.What.Length > 0;
            if (monday is { } m && r.Week is null && pushed.Contains(i)) monday = m.AddDays(7);   // the break itself: the week after the row above it
            made.Add(monday is not { } on ? r : r with
            {
                Date = on, Until = on.AddDays(7 * ((r.WeekUntil ?? r.Week ?? 0) - (r.Week ?? 0)) + 6), ByWeek = true, BreakAssumed = r.Week is null || pushed.Any(p => p < i),
            });
        }

        return made;
    }

    private static readonly Regex RangeText = new(
        @"(?:\d{1,2}\s*月\s*\d{1,2}\s*[日号]?|[A-Za-z]{3,9}\.?\s*\d{1,2}|\d{1,2}(?:\s*[A-Za-z]{3,9}\.?|/\d{1,2})?)(?:\s*20\d{2})?\s*(?:-|–|—|~|至|到|\bto\b|\bhingga\b)\s*(?:\d{1,2}\s*月\s*)?\d{1,2}(?:\s*[日号]|\s*[A-Za-z]{3,9}|/\d{1,2})?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The day of a text or the first and last of a stretch of days; <c>Beside</c>: another day written outside that stretch.</summary>
    private static (DateTime? From, DateTime? Until, DateTime? Beside) SpanOf(string text, DateTime start)
    {
        var count = start.AddDays(RelativeDates.YearRollDays);
        if (ImageEvents.MonthDayRange(Plain(text), count) is [var (_, first), var (_, last)])
            return (first, last, Days(RangeText.Replace(Plain(text), " ", 1), start) is [var (_, other), ..] ? other : null);
        var days = Days(text, start);
        // "30 Nov - 4 Dec", "28 Dec 2026 to 1 Jan 2027": two whole dates with only a dash between them
        if (days is [var a, var b, .. var more] && b.Date > a.Date && b.Date - a.Date <= TimeSpan.FromDays(60)
            && Regex.IsMatch(Plain(text), Regex.Escape(a.Text) + @"\s*(?:-|–|—|~|至|到|\bto\b|\bhingga\b)\s*" + Regex.Escape(b.Text), RegexOptions.IgnoreCase))
            return (a.Date, b.Date, more.Count > 0 ? more[0].Date : null);
        return days is [var (_, day), ..] ? (day, null, null) : (null, null, null);
    }

    /// <summary>
    /// The rows of one row of a table: a cell with an exam, a hand-in or a day off is an item of its own, with its own day when it writes one ("Assignment 1
    /// due 6 Nov" beside "2-6 Nov"), else the row's; what is taught is the last one. One at least.
    /// </summary>
    private static List<PlanRow> OfCells(PlanLine line, string[] cells, (int A, int? B)? week, DateTime start, string? owed)
    {
        // the week's own number is no topic ("5-6"), and a remark that only goes on ("to be handed in at the lab") is none either
        // "进程同步（中秋节9月25日放假）", "Normal forms (Quiz 1)": what is taught, and in brackets something of its own
        // the lines of a list in one cell: an exam or a hand-in among them is an item of its own, the rest stays together
        cells = [.. cells.SelectMany(Listed)];
        cells = [.. cells.SelectMany(c => InBrackets.Match(c) is { Success: true } two && KindOf(two.Groups["a"].Value) == "class" && KindOf(two.Groups["b"].Value) != "class" && Deadline.Replace(Bare(two.Groups["b"].Value), string.Empty).Count(char.IsLetter) >= 2 ? new[] { two.Groups["a"].Value.Trim(), two.Groups["b"].Value.Trim() } : [c])];
        var seen = cells.Where((c, i) => c.Length > 0 && !(i == 0 && week is not null && NumberAlone.IsMatch(c)) && !Remark.IsMatch(c)).Select(c => (Text: c, Kind: c == owed ? "deadline" : KindOf(c), When: SpanOf(c, start), Bare: Bare(c))).ToList();
        var dated = seen.Where(c => c.When.From is not null).OrderBy(c => c.Kind == "class" ? 0 : 1).ToList();
        var (from, until) = dated.Count > 0 ? (dated[0].When.From, dated[0].When.Until) : (null, null);
        // the first and the last day in two columns
        if (until is null && dated.Count > 1 && dated[1] is { Kind: "class", Bare.Length: <= 1 } && dated[1].When.From is { } to && to > from && to - from <= TimeSpan.FromDays(21)) until = to;
        var time = seen.Where(c => c.Kind == "class" && (c.Bare.Length <= 1 || c.When.From is not null)).Select(c => TimeIn(c.Text)).FirstOrDefault(t => t.Start.Length > 0);
        (string Start, string End) At(string cell) => TimeIn(cell) is { Start.Length: > 0 } own ? own : (time.Start ?? string.Empty, time.End ?? string.Empty);
        PlanRow Row(string source, string what, string kind, DateTime? first, DateTime? last, bool ofRow) =>
            new(line.Page, Clip(source), first, last, week?.A, week?.B, At(source).Start, At(source).End, what, kind) { OfWeek = ofRow };

        var made = new List<PlanRow>();
        for (var at = 0; at < seen.Count; at++)
        {
            var c = seen[at];
            if (c.Kind == "class") continue;
            var days = c.When.Until is null ? Days(c.Text, start) : [];
            // "课程设计答辩" with its days in the next cell ("11月18日、11月20日分组进行")
            // or behind its share of the marks, several of them ("Quizzes | 15% | 23 Sept, 4 Nov, 11 Nov")
            var to2 = at + 1;
            while (to2 < seen.Count && seen[to2] is { Kind: "class", When.From: null } gap && gap.Bare.Count(char.IsLetter) < 2) to2++;
            if (c.When.From is null && to2 < seen.Count && seen[to2] is { Kind: "class", When: { From: not null, Until: null } } next && Days(next.Text, start) is { Count: > 0 } beside && (beside.Count > 1 || to2 == at + 1 && next.When.From != from))
            {
                made.AddRange(beside.Select(d => Row(c.Text + " " + next.Text, WhatOf(c.Text, c.Kind), c.Kind, d.Date, null, false)));
                seen[to2] = next with { Bare = string.Empty };
                continue;
            }

            foreach (var (piece, day) in days.Count > 1 ? Pieces(c.Text, days) : [(c.Text, c.When.From)])
                if ((c.Text == owed ? "deadline" : KindOf(piece)) is var kind && kind != "class")
                    made.Add(day is null ? Row(piece, WhatOf(piece, kind), kind, from, until, true) : Row(piece, WhatOf(piece, kind), kind, day, c.When.Until, false));
        }

        var taught = seen.Where(c => c.Kind == "class" && c.Bare.Length > 1 && !Empty.IsMatch(c.Bare) && !Where.IsMatch(c.Bare)).ToList();
        if (taught.Count > 0 || made.Count == 0)
            made.Add(Row(string.Join("  ", taught.Select(c => c.Text)), taught.Count > 0 ? WhatOf(taught[0].Text, "class") : string.Empty, "class", from, until, true));
        return made;
    }

    private static readonly char[] Bullets = ['•', '●', '▪', '■', '□', '◦', '‣', '➢', '➤', '►', '◆', '❖', '\uF0B7', '\uF0A7', '\uF0D8', '\uF0FC'];

    private static IEnumerable<string> Listed(string cell)
    {
        if (cell.IndexOfAny(Bullets) < 0) return [cell];
        var items = cell.Split(Bullets, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToLookup(i => KindOf(i) == "class");
        return items[false].Append(string.Join("; ", items[true]));
    }

    // when the paper itself was made
    private static readonly Regex OfTheFile = new(@"^(?:(?:last\s+)?(?:updated|modified|revised|printed)\b|version\b|copyright\b|©|(?:最后|最近)?(?:更新|修订|编制|制表|打印)(?:日期|时间|于|[:：]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DottedHour = new(@"(?<![\d.])(?<h>\d{1,2})\.(?<m>[0-5]\d)(?=\s*(?:[ap]\.?m\b))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AllDay = new(@"(?<![\d/])24/7(?![\d/])", RegexOptions.CultureInvariant);
    private static readonly Regex Marks = new(@"(?<![\d/])(?<a>\d{1,3})/(?<b>\d{1,3})(?=\s*(?:marks?\b|points?\b|pts\b|分(?!钟)))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Ordinal = new(@"(?<=(?<!\d)\d{1,2})\s*(?:st|nd|rd|th)\s+(?:of\s+)?(?=(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OwnNumber = new(@"(?<=\b(?:quiz|test|exam|midterm|hw|homework|assignment|asg|lab|project|problem\s+set|pset|ps|essay|report|lecture|module|chapter|unit|topic|tutorial|kuiz|ujian|tugasan|makmal)\s*#?\s*\d{1,2})\s+(?=(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\.?\s*\d{1,2}(?!\d))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex StarCode = new(@"\b(?<a>[A-Z]{2,4})\*(?<b>\d{3,4})\b", RegexOptions.CultureInvariant);
    private const char NoDay = '\u2044';   // the stroke of a fraction: nothing reads a day in "5⁄20"; a name gets the plain one back
    private static readonly Regex InJuly = new(@"(?<![\d/])(?!24/)(?:[12]?\d|3[01])/0?7(?![\d%])|\b(?:July?|Julai)\b|7\s*月", RegexOptions.CultureInvariant);

    /// <summary>12-24, real plans: "10.15 AM" is an hour; "24/7" (a help desk that is always there) is no 24 July, unless the plan has other days in July; "5/20 marks" is no 20 May;
    /// "16th of Dec" is the 16th, and in "Quiz 9 Nov 10" the nine is the quiz's.</summary>
    private static List<PlanLine> Plainly(List<PlanLine> lines)
    {
        var july = lines.Any(l => InJuly.IsMatch(l.Text));
        return lines.Select(l => Marks.Replace(DottedHour.Replace(OwnNumber.Replace(Ordinal.Replace(StarCode.Replace(l.Text, "${a}${b}"), " "), ", "), "${h}:${m}"), $"${{a}}{NoDay}${{b}}") is var t && (july ? t : AllDay.Replace(t, $"24{NoDay}7")) is var text && text != l.Text ? l with { Text = text } : l).ToList();
    }

    private static readonly Regex DotDays = new(@"^(?<m>\d{1,2})\.(?<d>\d{1,2})\s*[-–—~至到]+\s*(?<n>\d{1,2})\.(?<e>\d{1,2})$", RegexOptions.CultureInvariant);
    private static readonly Regex SlashDays = new(@"(?<![\d/])(?<m>\d{1,2})/(?<d>\d{1,2})\s*[-–—~至到]+\s*(?<n>\d{1,2})/(?<e>\d{1,2})(?![\d/])", RegexOptions.CultureInvariant);
    private static readonly Regex SlashDay = new(@"(?<![\d/])(?<m>\d{1,2})/(?<d>\d{1,2})(?:/(?<y>20\d{2}|\d{2}))?(?![\d/%])", RegexOptions.CultureInvariant);

    /// <summary>
    /// "9.7-9.11" alone in a cell, and "9/7-9/11": a week, with the month first. Where the stretches of a plan are weeks only when the month is read first,
    /// all its dates with a stroke are read so; so too when a day such as "9/16" has no other reading and none says the opposite ("16/9"), as plans from the
    /// United States have it (12-24, a real one: its 9/02 had become 9 February). Else the day comes first, as everywhere in this program.
    /// </summary>
    private static List<PlanLine> Months(List<PlanLine> lines)
    {
        static bool Week(Match m, bool monthFirst)
        {
            int G(string g) => int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
            var (a, b, c, d) = monthFirst ? (G("m"), G("d"), G("n"), G("e")) : (G("d"), G("m"), G("e"), G("n"));
            if (a is < 1 or > 12 || c is < 1 or > 12 || b < 1 || d < 1 || b > DateTime.DaysInMonth(2028, a) || d > DateTime.DaysInMonth(2028, c)) return false;
            var days = (new DateTime(c < a ? 2029 : 2028, c, Math.Min(d, DateTime.DaysInMonth(c < a ? 2029 : 2028, c))) - new DateTime(2028, a, b)).TotalDays;
            return days is >= 0 and <= 14;
        }

        static string Day(string month, string day) => day + " " + CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(int.Parse(month, CultureInfo.InvariantCulture));
        var spans = lines.SelectMany(l => SlashDays.Matches(l.Text)).ToList();
        var (asMonth, asDay) = (spans.Count(m => Week(m, true) && !Week(m, false)), spans.Count(m => Week(m, false) && !Week(m, true)));
        if (asMonth == 0 && asDay == 0)
            foreach (var m in lines.SelectMany(l => SlashDay.Matches(l.Text)))
            {
                var (a, b) = (int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture));
                if (a is >= 1 and <= 12 && b is > 12 and <= 31) asMonth++;
                else if (b is >= 1 and <= 12 && a is > 12 and <= 31) asDay++;
            }

        var monthFirst = asMonth > asDay && (spans.Count > 0 || asDay == 0);
        return lines.Select(l => l with
        {
            Text = string.Join('\t', l.Text.Split('\t').Select(c =>
            {
                if (DotDays.Match(c.Trim()) is { Success: true } dots && Week(dots, true)) return Day(dots.Groups["m"].Value, dots.Groups["d"].Value) + " - " + Day(dots.Groups["n"].Value, dots.Groups["e"].Value);
                return monthFirst ? SlashDay.Replace(c, m => int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) is >= 1 and <= 12 && int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture) is >= 1 and <= 31
                    ? Day(m.Groups["m"].Value, m.Groups["d"].Value) + (m.Groups["y"] is { Success: true } y ? " " + (y.Length == 2 ? "20" + y.Value : y.Value) : string.Empty) : m.Value) : c;
            })),
        }).ToList();
    }

    // "the midterm covers the material of weeks 1 to 7": those weeks are not when it is
    private static readonly Regex OfWeeks = new(@"\b(?:covers?|covering|material|contents?|topics|based\s+on|taught\s+in)\b[^.;]{0,60}\bweeks?\s*\d|周(?:的|所学|讲授)?(?:全部)?内容|(?:范围|覆盖|包括)[^。；]{0,12}第.{1,6}周", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // the week of a thing with the word before it: "in Week 9"; "hand in week 9" keeps its "in"
    private static readonly Regex BeforeWeek = new(@"(?:^|(?<!\b(?:hand(?:s|ed|ing)?|turn(?:s|ed|ing)?))\s+)(?:in|during|di|dalam|pada)\s+(?=" + WeekWord + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Test 1 in Week 9, covers Weeks 1-7": its own week stands before the weeks it is about.</summary>
    private static bool InItsOwn(string said) => OfWeeks.Match(said) is { Success: true } about && WeekWord.Match(said) is { Success: true } its && its.Index + its.Length <= about.Index;

    /// <summary>"Test 1 in Week 9" of "Test 1 in Week 9, covers Weeks 1-7", 「第9周测验」 of 「第9周测验（考第1-7周内容）」: what stands before the weeks it is about.</summary>
    private static string ByItself(string said)
    {
        if (!InItsOwn(said)) return said;
        var at = OfWeeks.Match(said).Index;
        if (WeekWord.Matches(said).FirstOrDefault(w => w.Index < at && w.Index + w.Length > at) is { } about) at = about.Index;   // 「第1-7周内容」: the words begin inside the weeks
        return Regex.Replace(said[..at], @"[\s,，;；(（]*考?\s*$", string.Empty).Trim();
    }

    // how much a thing counts
    private static readonly Regex Share = new(@"(?<!\d)\d{1,3}(?:\.\d)?\s*(?:%|％|(?:marks?|points?|markah)\b|分(?!钟))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The line names an exam or a piece of work first and its week or its day after it ("Assignment 2 group project due Week 12").</summary>
    private static bool NamedFirst(string source, DateTime start)
    {
        var plain = Plain(source);
        var at = WeekWord.Match(plain) is { Success: true } week ? week.Index : Days(source, start) is [var (said, _), ..] ? plain.IndexOf(said, StringComparison.Ordinal) : -1;
        return at > 0 && (KindOf(plain[..at]) != "class" || WorkSaid.IsMatch(plain[..at]));
    }

    // the head of a part of the paper, no exam: "Tests and Quizzes", "Exams"
    private static readonly Regex Section = new(@"^(?:tests|quizzes|exams|examinations|assignments|homeworks?|projects|assessments?)(?:\s*(?:,|&|/|and)\s*(?:tests|quizzes|exams|examinations|assignments|homeworks?|projects))+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Joining = new(@"\b(?:and|or|on|dan|pada)\b|[和及与、]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // where or how long it is, no topic
    private static readonly Regex Where = new(@"^\W*(?:(?:held\s+)?(?:in[- ]class|during\s+(?:regular\s+)?class(?:\s+hours)?|in[- ]person|online)|随堂|课上)\b?[^\p{L}]*(?:min(?:ute)?s?|分钟)?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Remark = new(@"^(?:to\s+be\s|via\s|bring\s|submit\s+(?:via|on|through|to)\s|see\s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex InBrackets = new(@"^(?<a>[^（(]{2,})[（(](?<b>[^）)]{2,})[）)]$", RegexOptions.CultureInvariant);

    private static readonly Regex WholeWeek = new(@"\b(?:break|cuti\s+(?:pertengahan|semester)|minggu\s+ulang\s?kaji|(?:study|reading|revision)\s+week|holidays)\b|假期|放假|停课|复习周|寒假|暑假|黄金周", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A break or a revision week takes all of its days; "public holiday: Christmas Day" in a week's row is one of them.</summary>
    internal static bool TakesTheWeek(string what) => WholeWeek.IsMatch(what);

    internal static string WithoutDays(string text) => Bare(ByItself(text));

    // "8 p.m.)" with no bracket before it is the end of "(7 to 8 p.m.)" whose start stands on another line: no hour is better than that one
    private static readonly Regex HalfHour = new(@"^[^(（]*?\b\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?\s?m\b\.?)?\s*[)）]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static (string Start, string End) TimeIn(string text) => !HalfHour.IsMatch(text) && ImageEvents.TimeOf(text) is { } t ? (t.Start, t.EndAssumed ? string.Empty : t.End) : (string.Empty, string.Empty);

    private static string Clip(string s) => (s.Length <= 200 ? s : s[..200]).Replace(NoDay, '/');

    private static string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 || a.Contains(b, StringComparison.OrdinalIgnoreCase) ? a : a + " " + b;

    /// <summary>A line of prose with several days, cut so that each day keeps the words that go with it (before it, up to the day before).</summary>
    private static List<(string, DateTime?)> Pieces(string text, List<(string Text, DateTime Date)> days)
    {
        var plain = Plain(text);
        var at = days.Select(d => plain.IndexOf(d.Text, StringComparison.Ordinal)).ToList();
        if (at.Any(p => p < 0) || at.Zip(at.Skip(1)).Any(p => p.Second <= p.First)) return [(text, days[0].Date)];
        // the words stand before their day ("Lab 1: 5 Oct, Lab 2: 19 Oct") or after it ("5 Oct Lab 1; 19 Oct Lab 2")
        var before = Regex.IsMatch(plain[..at[0]], @"[\p{L}]{2,}");
        var made = new List<(string, DateTime?)>();
        for (var i = 0; i < days.Count; i++)
        {
            var from = before ? i == 0 ? 0 : at[i - 1] + days[i - 1].Text.Length : at[i];
            var to = before ? i == days.Count - 1 ? plain.Length : at[i] + days[i].Text.Length : i == days.Count - 1 ? plain.Length : at[i + 1];
            made.Add((plain[from..to].Trim(' ', ',', '，', ';', '；', '、', '.'), days[i].Date));
        }

        // "Quizzes on 5 Oct, 12 Oct and 19 Oct": the later days have no words of their own, they are the same thing again
        if (before && KindOf(made[0].Item1) is "exam" or "deadline")
            for (var i = 1; i < made.Count && Joining.Replace(Bare(made[i].Item1), string.Empty).Count(char.IsLetter) < 2; i++) made[i] = (plain[..at[0]].Trim() + " " + days[i].Text, days[i].Date);
        return made;
    }

    // what is no part of what a row is about: a mark, a page, a chapter's readings
    private static readonly Regex Empty = new(@"^(?:[-–—*•·✓√xX/]|n/?a|nil|tba|tbc|待定|未定|待通知|(?:时间|日期|地点)*另行(?:通知|安排)|\d{1,3}%?|#?\s*\d[\d\s]*|(?:20\d{2}\s*年\s*)?\d{1,2}\s*月|\(?\d{1,3}\s*(?:%|marks?)\)?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What the row is about, by the program: the cell with the word that gave its kind, else the first cell with words, without the days and the weeks.</summary>
    internal static string WhatOf(string line, string kind)
    {
        var cells = line.Split('\t', StringSplitOptions.TrimEntries).Where(c => !Empty.IsMatch(c)).Select(Bare).Where(c => c.Length > 1 && !Empty.IsMatch(c)).ToList();
        if (cells.Count == 0) return string.Empty;
        var by = kind switch { "exam" => Exam, "deadline" => Deadline, "holiday" => Holiday, _ => null };
        var cell = by is null ? cells[0] : cells.FirstOrDefault(c => by.IsMatch(c)) ?? cells[0];
        // a cell that says two things keeps the one with the word ("Normal forms; Quiz 1 (5%)")
        if (by is not null && (cell.Length > 40 || cell.IndexOfAny(Bullets) >= 0) && Regex.Split(cell, @"[;；。•●▪■□◦‣➢➤►◆❖\uF0B7\uF0A7\uF0D8\uF0FC]|(?<=[a-z)])\.\s+").Select(p => p.Trim()).FirstOrDefault(p => p.Length > 1 && by.IsMatch(p)) is { } piece) cell = piece;
        cell = cell.Replace(NoDay, '/').TrimStart(' ', ':', '：', '*');
        if (cell.Count(c => c is ')' or '）') > cell.Count(c => c is '(' or '（')) cell = cell.TrimEnd(')', '）', ' ');
        cell = cell.TrimEnd('*', ' ');
        return cell.Length <= 80 ? cell : cell[..80].TrimEnd();
    }

    /// <summary>The first day of a stretch whose month stands behind the last one. "Quiz 1 - 5 Nov" is Quiz 1 on one day.</summary>
    private static readonly Regex FirstOfSpan = new(
        @"(?<![\d/.:])(?<!\b(?:quiz|test|exam|midterm|hw|homework|assignment|asg|lab|project|set|pset|ps|essay|report|lecture|module|chapter|unit|topic|tutorial|week|wk|part|no|section|kuiz|ujian|tugasan|makmal|minggu)\.?\s*#?\s*)\d{1,2}(?:st|nd|rd|th)?\s*(?:[-–—~]|\bto\b|\buntil\b|\bhingga\b)\s*(?=\d{1,2}(?:st|nd|rd|th)?\s*(?:Jan|Feb|Mac|Mar|Apr|Mei|May|Jun|Jul|Ogos|Aug|Sep|Okt|Oct|Nov|Dis|Dec)[a-z]*\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string Bare(string cell)
    {
        var t = Regex.Replace(WeekWord.Replace(BeforeWeek.Replace(Plain(cell), " "), " "), @"[,，;；]\s*[^,，;；]*另行(?:通知|安排)[。.]?$", " ");   // "停课一次，补课时间另行通知"
        t = Regex.Replace(t, @"^[\s•]*weeks?\b(?!\s*of\b)[\s•]*(?:\d{1,2}\s*(?:[-–]\s*\d{1,2})?(?![\d\w]))?[\s•]*", string.Empty, RegexOptions.IgnoreCase);   // the word was left alone, its number stands elsewhere in the row
        t = Regex.Replace(t, @"(?<=\d\s*[日号])\s*(?:之前|以前|前)(?!端)", " ");   // "提交作业2（11月6日前）"
        t = FirstOfSpan.Replace(t, " ");   // "15" of "15-21 February 2027", or it stays behind as if it were the thing's own number
        t = ImageEvents.WithoutWhen(t);
        t = Regex.Replace(t, @"[\s,，:：]+\d{1,2}(?:st|nd|rd|th)?\s*(?:[-–—~至到]|to|until|hingga)\s*$", " ", RegexOptions.IgnoreCase);   // "Mid-semester break, 15 to 21 February 2027"
        t = Regex.Replace(t, @"\b(?:pagi|petang|malam|tengah\s?hari)\b", " ", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"[(（][\s,，;；:：–-]*(?:\d{1,2}\s*[–-]\s*)?[‘’'`´]\d{2}\s*[)）]", " ");   // "(3 – 14 Feb ‘25)"
        t = Regex.Replace(t, @"[(（][\s,，;；:：–-]*(?:(?:Mon|Tues?|Wednes|Thurs?|Fri|Satur|Sun)day)?\s*(?:schedule)?\s*[)）]", " ", RegexOptions.IgnoreCase);   // what stood in the brackets was the day, "(Monday schedule)" too
        t = Regex.Replace(t.TrimEnd(' ', ',', ':', '-', '–'), @"[\s,:]+(?:by|before|on|at|from|until|till|pada|sebelum|pukul)(?:\s+the)?$", string.Empty, RegexOptions.IgnoreCase);   // "HW1 due Friday, Sept 25 by 11:59 pm"
        t = Regex.Replace(t, @"\s{2,}", " ");
        t = t.Trim(Bullets).Trim();
        if (t.Count(c => c is ')' or '）') > t.Count(c => c is '(' or '（')) t = t.TrimEnd(')', '）', ' ');
        return Regex.Replace(t, @"^(?:[(（]\s*[)）]|[\s:：,，.。;；|\-–—()（）])+|(?:[\s:：,，;；|\-–—(（]|[(（]\s*[)）])+$|[(（]\s*[)）]", string.Empty).Trim();
    }
}
