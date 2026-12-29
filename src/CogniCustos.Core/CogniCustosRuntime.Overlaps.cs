using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-25: "下周有没有冲突" got the whole week with not a word on what overlaps; with a card waiting the 3B took it for a new entry, and once it made one up.
public sealed partial class CogniCustosRuntime
{
    private const string OverlapZh = @"(?:冲突|撞(?:车|期|上|到|在一起)?|重叠|打架)";
    private const string OverlapEn = @"(?:clash(?:es|ing)?|overlap(?:s|ping)?|conflict(?:s|ing)?|collid(?:es?|ing)|double[-\s]?book\w*)";

    private static readonly Regex
        AsksOverlapZh = new(@"^\s*(?:(?:请|麻烦|那么?|再|你|也|顺便)\s*)*(?:(?:帮我|给我|替我)\s*)?(?:(?:看看|看一?下|查一?下|查查|检查(?:一下|下)?|瞧瞧|告诉我|确认(?:一下)?)\s*)?(?:我\s*)?(?<when>[^，,。？?\s]{0,12}?)\s*(?:的|里)?\s*(?<what>我的?|日历|日程|安排|行程|计划|时间|课表|事情?|活动|哪些|哪几[个条件]|哪天|什么|两[个件条]|几[个件条])*\s*(?:上|里)?\s*"
            + @"(?:有没有|会不会|是不是|是否|有无|没有?|有|会)?\s*(?:(?:什么|哪些|哪几[个条件]|任何|互相|相互|时间|事情?|安排|日程|东西|两[个件条]|几[个件条]|是|会|有)\s*)*" + OverlapZh + @"\s*(?:的(?:地方|安排|日程|事情?|时间|东西)?|了)?\s*(?:吗|呢|啊|没有?|不)?\s*[？?。]*\s*$", RegexOptions.CultureInvariant),
        AsksOverlapEn = new(@"^\s*(?:(?:ok(?:ay)?|and|so|also|please|hey)[,\s]+)*(?:(?:can|could|would)\s+you\s+(?:please\s+)?)?(?:(?:check|see|look|tell\s+me|show\s+me|let\s+me\s+know|find)\s+(?:(?:if|whether|for|out\s+if)\s+)?)?(?:(?:is|are|do|does|did|will|have)\s+)?"
            + @"(?:(?:i|there(?:['’]s)?|it|is|are|got|have|be|been|any|anything|something|some|two|of|my|the|entries|entry|things?|events?|plans?|classes|exams|what|which|time|schedule|calendar|timetable|gonna|going\s+to|being)\s+)*" + OverlapEn
            + @"(?:\s+(?:each\s+other|with\s+(?:each\s+other|one\s+another|anything)|in\s+(?:my|the)\s+(?:calendar|schedule|timetable)|entries|plans?|events?|things?|times?))*(?<when>(?:\s+(?!with\b|to\b|between\b|resolution\b)[\w'’]+){0,5})\s*[?.!]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>「看看下周有没有冲突」, "any clashes next week?", "does anything overlap on Monday": the pairs that overlap, or that there are none. About the thing just moved: <see cref="ClashAskedAsync"/>.</summary>
    private async Task<ChatReply?> OverlapsAsync(string message, CancellationToken ct)
    {
        if (message.Length > 80 || message.Contains('\n') || PortalTools.IsPortalQuestion(message) || WorkNow.WantsText(message)) return null;
        var zh = message.Any(SearchTerms.IsCjk);
        if ((zh ? AsksOverlapZh : AsksOverlapEn).Match(message) is not { Success: true } m) return null;
        var today = FrameClock().Date;
        var said = m.Groups["when"].Value.Trim();
        List<DateTime> days;
        if (said.Length == 0)
        {
            // "进程调度会不会冲突" is no question about the calendar; with no day a word of one's own plans is needed
            if (!DayAsked.SaysOwn(message) && !Regex.IsMatch(message, @"日历|日程|安排|行程|计划|课表|事|哪天|\b(?:calendar|schedule|timetable|entries|events?|plans?|anything|any|things?)\b", Loose)) return null;
            days = Enumerable.Range(0, 14).Select(i => today.AddDays(i)).ToList();
        }
        else if (OwnAsked(zh ? said + "有什么安排" : "what do I have " + said, null) is { Days.Count: > 0 } asked) days = [.. asked.Days.Select(d => d.Date).Where(d => d >= today)];
        else return null;
        if (days.Count == 0) return null;

        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var on = days.Select(Iso).ToHashSet(StringComparer.Ordinal);
        var there = (await Schedule.ListRangeAsync(Iso(days.Min()), Iso(days.Max()), ct).ConfigureAwait(false)).Where(b => on.Contains(b.Date) && b.Start is { Length: 5 })
            .Select(b => (b.Date, Start: b.Start!, End: b.End is { Length: 5 } e ? e : b.Start!, Title: PlannerTools.Told(b), Waits: false))
            .Concat(CalendarWaiting.Items(Gate.Pending(), DateOnly.FromDateTime(days.Min()), DateOnly.FromDateTime(days.Max())).Where(w => w is { Kind: "block", Start: not null })
                .Select(w => (Date: w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Start: Clock(w.Start)!, End: Clock(w.End) ?? Clock(w.Start)!, w.Title, Waits: true)))
            .Where(b => on.Contains(b.Date)).OrderBy(b => b.Date, StringComparer.Ordinal).ThenBy(b => b.Start, StringComparer.Ordinal).ToList();
        var pairs = new List<string>();
        for (var i = 0; i < there.Count; i++)
            for (var j = i + 1; j < there.Count && there[j].Date == there[i].Date; j++)
            {
                var (a, b) = (there[i], there[j]);
                // an end before the start goes past midnight
                var ends = string.CompareOrdinal(a.End, a.Start) < 0 ? "24:00" : a.End;
                if (string.CompareOrdinal(b.Start, ends) >= 0 && b.Start != a.Start) continue;
                string Hours(string s, string e, string title, bool waits) => s + (e != s ? "–" + e : string.Empty) + " " + FrameMessages.Shown(title) + (waits ? DayMessages.T177() : string.Empty);
                pairs.Add(FrameMessages.Day(DateTime.Parse(a.Date, CultureInfo.InvariantCulture)) + PromptLanguage.A(" ", ", ", ", ") + Hours(a.Start, a.End, a.Title, a.Waits) + PromptLanguage.A(" 和 ", " and ", " dan ") + Hours(b.Start, b.End, b.Title, b.Waits));
            }

        Log?.Invoke($"asked what overlaps: {days.Count} days, {there.Count} entries, {pairs.Count} pairs");
        var answer = FrameMessages.T243(days.Min(), days.Max(), pairs, MostFound);
        if (CurrentFrame is { } idle) idle.Idle++;
        Remember(message, answer, true, unsent: true);
        return FrameReply(answer);
    }

    private static readonly Regex DotHour = new(@"(?<to>(?:改|挪|调整?|移|推迟?|延迟?|延后|提前|提早|换|变)(?:到|成|至|为))\s*(?<h>\d{1,2})[.．](?<m>\d{2})(?![\d.．月号日])", RegexOptions.CultureInvariant);

    /// <summary>
    /// 「把导师见面改到5.30」 (12-25): the hour, unless 30 May is near. As an hour it is written the plain way; when either may be meant the student is asked,
    /// and what they say next is taken for it.
    /// </summary>
    private async Task<(string Message, ChatReply? Asks)> DotHourAsync(string message, CancellationToken ct)
    {
        if (message.Length > 80 || message.Contains('\n') || DotHour.Match(message) is not { Success: true } m || !int.TryParse(m.Groups["h"].Value, out var h) || !int.TryParse(m.Groups["m"].Value, out var min)) return (message, null);
        var today = FrameClock().Date;
        var clock = h is >= 1 and <= 23 && min is >= 0 and <= 59 && min % 5 == 0;
        DateTime? day = h is >= 1 and <= 12 && min >= 1 && min <= DateTime.DaysInMonth(today.Year + 1, h) ? new DateTime(today.Year, h, Math.Min(min, DateTime.DaysInMonth(today.Year, h))) : null;
        if (day < today) day = new DateTime(today.Year + 1, h, min);
        var typed = $"{h}:{min:00}";
        if (clock && (day is not { } on || (on - today).Days > 45)) return (message[..m.Index] + m.Groups["to"].Value + typed + message[(m.Index + m.Length)..], null);
        if (day is not { } date) return (message, null);
        var asDay = $"{date.Month}月{date.Day}日";
        if (!clock) return (message[..m.Index] + m.Groups["to"].Value + asDay + message[(m.Index + m.Length)..], null);
        if (await EntriesNamedAsync(message[..m.Index], ct).ConfigureAwait(false) is not { Count: > 0 } named) return (message, null);
        _askedMove = (named[0].Title, _turnNo);
        return (message, FrameReply(FrameMessages.T244(m.Groups["h"].Value + "." + m.Groups["m"].Value, asDay, typed)));
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: what overlaps on the days asked about.</summary>
    public static string T243(DateTime from, DateTime to, IReadOnlyList<string> pairs, int most)
    {
        var (zh, en, ms) = from.Date == to.Date ? (Day(from), "On " + Day(from), "Pada " + Day(from)) : ($"{Day(from)}到{Day(to)}", $"From {Day(from)} to {Day(to)}", $"Dari {Day(from)} hingga {Day(to)}");
        if (pairs.Count == 0) return PromptLanguage.A($"{zh}，日历里没有时间重叠的。", $"{en}, nothing in your calendar overlaps.", $"{ms}, tiada entri yang bertindih dalam kalendar anda.");
        var lines = string.Join("\n", pairs.Take(most).Select(p => "- " + p)) + (pairs.Count > most ? "\n- …" : string.Empty);
        return PromptLanguage.A($"{zh}，日历里有 {pairs.Count} 处时间重叠：", $"{en}, {(pairs.Count == 1 ? "two entries overlap" : $"there are {pairs.Count} overlaps")}:", $"{ms}, ada {pairs.Count} pertindihan:") + "\n" + lines;
    }

    /// <summary>12-25: 「改到5.30」 with 30 May near.</summary>
    public static string T244(string said, string day, string hour) => PromptLanguage.A($"「{said}」是{day}，还是 {hour}？说一声「{day}」或者「下午 {hour}」，马上改。现在没有改。",
        $"Is \"{said}\" the day or the hour {hour}? Say which, and it is moved at once. Nothing was changed yet.", $"Adakah \"{said}\" itu tarikh atau pukul {hour}? Beritahu saya yang mana satu, dan masanya akan diubah serta-merta. Belum ada apa-apa yang diubah.");
}
