using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 50, C16: a date a model wrote and the weekday it wrote for it do not go together ("本周五，也就是2026-12-22"). The model's
/// words stay; one true line is added after them.
/// </summary>
public static class AnswerDateCheck
{
    // the sentences of an answer: after 。！？!?, a new line, or a full stop followed by a space or the end
    private static readonly Regex Sentence = new(@"(?<=[。！？!?\n])|(?<=\.)(?=\s|$)", RegexOptions.CultureInvariant);

    private static readonly Regex YearFirst = new(@"(?<!\d)(?<y>20\d{2})\s*[/.]\s*(?<m>\d{1,2})\s*[/.]\s*(?<d>\d{1,2})(?!\d)", RegexOptions.CultureInvariant);

    /// <summary>
    /// The dates written out in a text, with where they stand: year, month and day, or month and day ("2026-12-22", "12月22日",
    /// "22 December"). "3/4" is left out: it may be a mark or a fraction. Without a year it is this year's, or next year's when that
    /// is more than a week past, as everywhere else.
    /// </summary>
    public static IReadOnlyList<(int Index, int Length, DateTime Date)> Written(string text, DateTime today)
    {
        // "2026/12/22" is written the other way round first; the length stays, so the places do
        var plain = YearFirst.Replace(text, m => m.Value.Replace('/', '-').Replace('.', '-'));
        var found = new List<(int Index, int Length, DateTime Date)>();
        var from = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (words, date) in RelativeDates.FindAll(plain, today).Concat(ImageEvents.WrittenDates(plain, today)))
        {
            if (!words.Any(char.IsAsciiDigit) || Regex.IsMatch(words, @"\A\d{1,2}/\d{1,2}\z")) continue;
            if (Regex.IsMatch(words, @"(?:周|星期|礼拜)\d\z")) continue; // "周5" is a weekday
            var at = plain.IndexOf(words, from.GetValueOrDefault(words), StringComparison.Ordinal);
            if (at < 0) continue;
            from[words] = at + words.Length;
            if (found.Any(f => f.Index < at + words.Length && at < f.Index + f.Length)) continue; // read by both
            found.Add((at, words.Length, date.Date));
        }

        return found.OrderBy(f => f.Index).ToList();
    }

    // ---------- C16: a date and a weekday that do not go together ----------

    // what may stand between a date and the weekday that is said of it: nothing but marks, small words, a time of day …
    private static readonly Regex Clock = new(
        @"(?:上午|早上|早晨|中午|下午|傍晚|晚上|凌晨)?\s*(?:\d{1,2}[:：]\d{2}|\d{1,2}\s*[点时]半?|[一二两三四五六七八九十]{1,3}\s*[点时]半?)(?:\s*[ap]\.?m\.?)?|上午|早上|中午|下午|傍晚|晚上|\bmorning\b|\bafternoon\b|\bevening\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Link = new(
        @"也就是说|也就是|正好是|刚好是|正是|就是|即是|那天是|这天是|当天是|那一天|这一天|那天|这天|当天|即|是|为|在|的|本|这个|这|下个|下|the|of|on|is|was|falls|fall|which|that|this|next|coming|i\.e\.|namely|a|an|day",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // … or "周五的考试在12月22日": the thing the weekday or the date is said of, then 在 or a bracket
    private static readonly Regex OfThing = new(@"\A\s*的[^，。；、,;:：\n]{1,14}?(?:是在|定在|安排在|在|是)\s*\z", RegexOptions.CultureInvariant);

    // moved, from … on, every week, before or after: the two are then different days, both right
    private static readonly Regex TwoDays = new(@"改|挪|移|推迟|提前|延|调|换|原定|到|至|从|起|前|后|以及|和|或|move|postpone|reschedul|change|from|until|before|after|since|every|each|and|or",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex EveryWeek = new(@"(?:每(?:个|逢)?|逢|隔)\s*\z|\b(?:every|each|other)\s+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// C16: the first date in the answer whose own weekday is not the one written for it, with the weekday written; null when there is
    /// none. Only a sentence with one date and one weekday is looked at, and only when the weekday is said of that date.
    /// </summary>
    public static (DateTime Date, DayOfWeek Said)? WrongWeekday(string? answer, DateTime today)
    {
        foreach (var sentence in Sentence.Split(answer ?? string.Empty))
        {
            if (RelativeDates.WeekdaysIn(sentence, joined: true) is not [var said]) continue;
            var dates = Written(sentence, today);
            if (dates.Select(d => d.Date).Distinct().Count() != 1 || dates[0].Date.DayOfWeek == said) continue;
            if (RelativeDates.WeekdaySpans(sentence).Any(w => dates.Any(d => SaidOf(sentence, d.Index, d.Length, w.Index, w.Length)))) return (dates[0].Date, said);
        }

        return null;
    }

    private static bool SaidOf(string sentence, int date, int dateLength, int weekday, int weekdayLength)
    {
        if (EveryWeek.IsMatch(sentence[..weekday])) return false;
        var between = date < weekday ? sentence[(date + dateLength)..weekday] : sentence[(weekday + weekdayLength)..date];
        // "12月22日之前的周五", "周五之后，12月22日": a word of time right behind either one is about another day
        if (OfThing.IsMatch(between)) return !TwoDays.IsMatch(between);
        var rest = Clock.Replace(between, " ");
        if (Regex.IsMatch(rest, @"[^\s\p{P}\p{S}]") && TwoDays.IsMatch(Link.Replace(rest, " "))) return false;
        rest = Link.Replace(rest, " ");
        return !Regex.IsMatch(rest, @"[^\s\p{P}\p{S}]");
    }

    /// <summary>Design 50's T61: "上面的 12月22日 是周二，不是周五，请照原来的通知核对。"</summary>
    public static string T140(DateTime date, DayOfWeek said, DateTime today) => PromptLanguage.A(
        $"上面的 {Name(date, today, "zh")} 是{RelativeDates.ZhWeekdays[(int)date.DayOfWeek]}，不是{RelativeDates.ZhWeekdays[(int)said]}，请照原来的通知核对。",
        $"{Name(date, today, "en")} is a {date.DayOfWeek}, not a {said}. Please check it against the original notice.",
        $"{MalayDates.Date(date, AnswerDates.NeedsYear(date, today))} ialah hari {MalayDates.Weekday(date.DayOfWeek)}, bukan {MalayDates.Weekday(said)}. Semak dengan notis asal.");

    /// <summary>"12月22日" / "22 December", with the year when <see cref="AnswerDates.NeedsYear"/> asks for it.</summary>
    private static string Name(DateTime day, DateTime today, string code) => code == "en"
        ? day.ToString(AnswerDates.NeedsYear(day, today) ? "d MMMM yyyy" : "d MMMM", CultureInfo.InvariantCulture)
        : AnswerDates.Date(day, today, "zh");
}
