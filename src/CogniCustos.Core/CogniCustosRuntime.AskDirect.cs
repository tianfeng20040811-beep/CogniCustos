using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-27, after 1,368 practice sentences had been read one by one: which days are free, which is the fullest, which of two things is longer, comes first or is due first, whether two things are on
// one day, what time it is an hour before one of them. Such a question was understood, and then answered with the bare list of the days, or left to a model. It is told here from the calendar itself.
public sealed partial class CogniCustosRuntime
{
    private const RegexOptions QdLoose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private const string QdDayEn = @"(?:today|tonight|tomorrow|(?:this\s+|next\s+|coming\s+)?(?:mon|tue|tues|wed|weds|thu|thur|thurs|fri|sat|sun)(?:day|nesday|sday|rsday|urday)?|\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?[a-z]{3,9}|[a-z]{3,9}\s+\d{1,2}(?:st|nd|rd|th)?)",
        QdDayZh = @"(?:今天|今|明天|明|后天|大后天|(?:这|本|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}月\d{1,2}[日号])",
        QdPartZh = "(?:早上|上午|中午|下午|傍晚|晚上|晚|白天)?";

    private static readonly Regex
        QdFreeEn = new(@"^\W*(?:(?:so|and|ok|then)[,\s]+)*(?:(?:which|what)\s+(?:days?|evenings?|nights?|mornings?|afternoons?|dates?)\b.*\b(?:free|empty|clear|open|nothing|available)\b|when\s+am\s+i\s+(?:completely\s+|totally\s+)?free\b(?=.*\b(?:week|weekend|days?|month)\b)|(?:are\s+there\s+|do\s+i\s+have\s+)?any\s+(?:days?|evenings?|nights?|mornings?|afternoons?)\b.*\b(?:free|empty|clear|nothing)\b)", QdLoose),
        QdMostEn = new(@"^\W*(?:(?:so|and|ok|then)[,\s]+)*(?:which|what)(?:['’]s)?\s+(?:is\s+)?(?:my\s+|the\s+)?(?:(?:busiest|fullest|worst|heaviest)\s+day|days?\b.*\b(?<w>busiest|fullest|most\s+(?:busy|packed|full|crowded)|worst|heaviest|the\s+most))\b", QdLoose),
        QdLeastEn = new(@"^\W*(?:(?:so|and|ok|then)[,\s]+)*(?:which|what)(?:['’]s)?\s+(?:is\s+)?(?:my\s+|the\s+)?(?:(?:freest|emptiest|quietest|lightest|least\s+busy)\s+day|days?\b.*\b(?:freest|emptiest|quietest|lightest|least(?:\s+busy)?))\b", QdLoose),
        QdFreeZh = new(@"(?:哪(?:几|些|一|两)?个?(?:天|晚上?|早上|上午|下午|日子))(?:的)?(?:早上|上午|中午|下午|晚上|白天)?(?:我)?(?:是|会|都|还)?(?:完全|全天|整天|一整天)?(?:都)?(?:有空|没有?(?:什么)?安排|没有?(?:什么)?事|空着|空闲|有闲|闲着|是?空的|是?闲的|空(?=\W*$)|闲(?=\W*$)|什么(?:都|也)没有)", QdLoose),
        QdMostZh = new(@"哪一?天(?:的)?(?:我)?(?:的)?(?:安排|事情?|活动|日程|课)?(?:最忙|最满|最多|最挤|排得最满|最累|最紧|最惨|最难熬)", QdLoose),
        QdLeastZh = new(@"哪一?天(?:的)?(?:我)?(?:的)?(?:安排|事情?|活动|日程|课)?(?:最空|最闲|最不忙|最少|最轻松|最清闲)", QdLoose),
        QdEvesZh = new("^(?<a>" + QdDayZh + ")(?<h>晚上|早上|上午|下午)(?:到|至)(?<b>" + QdDayZh + ")(?:晚上|早上|上午|下午)?(?:都)?(?:有空|有没有空|有安排)(?:吗|么)?", QdLoose),
        QdFromEn = new(@"\b(?:from\s+|between\s+)?(?<a>" + QdDayEn + @")\s+(?:to|till|until|through|and|-|–)\s+(?<b>" + QdDayEn + @")\b", QdLoose),
        QdFromZh = new("(?<a>" + QdDayZh + ")" + QdPartZh + "(?:到|至|-|–)(?<b>" + QdDayZh + ")", QdLoose),
        QdNextDays = new(@"\b(?:next|coming|following)\s+(?<n>\d{1,2}|two|three|four|five|six|seven|ten|few)\s+days\b|(?:接下来|未来|往后|之后|后面)的?(?<n>\d{1,2}|两|三|四|五|六|七|十|几)天|这几天|这两天", QdLoose);

    /// <summary>What is asked about the days of a span: "free", "most", "least", with the part of the day it is about.</summary>
    private sealed record QdDays(string What, DateTime From, DateTime To, string? Half);

    private QdDays? QdDaysOf(string ask, string? typed = null)
    {
        ask = ask.Trim();
        if (ask.Length is < 5 or > 140 || ask.Contains('\n')) return null;
        var zh = ask.Any(SearchTerms.IsCjk);
        var eves = zh ? QdEvesZh.Match(ask) : Match.Empty;
        // "am I double booked?", 「有没有撞的？」: the whole calendar from today on, or the days that were said (12-27)
        if (!HourSaid.IsMatch(ask) && (zh ? QdOverlapZh : QdOverlapEn).IsMatch(ask))
        {
            var (f7, t7) = QdSpan(ask, zh) ?? (typed is null ? null : QdSpan(typed, typed.Any(SearchTerms.IsCjk))) ?? (AkDaysOf(ask) is [var oneDay] ? (oneDay.Date, oneDay.Date) : (FrameClock().Date, FrameClock().Date.AddDays(60)));
            return new QdDays("overlap", f7, t7, null);
        }

        var what = zh ? QdLeastZh.IsMatch(ask) ? "least" : QdMostZh.IsMatch(ask) ? "most" : QdFreeZh.IsMatch(ask) || eves.Success ? "free" : null
            : QdLeastEn.IsMatch(ask) ? "least" : QdMostEn.IsMatch(ask) ? "most" : QdFreeEn.IsMatch(ask) ? "free" : null;
        if (what is null || HourSaid.IsMatch(ask) || Regex.IsMatch(ask, @"\b(?:which|what)\s+(?:week|month)s?\b|哪一?周|哪个月|\b(?:slot|time)s?\b", QdLoose)) return null;
        if ((QdSpan(ask, zh) ?? (typed is null ? null : QdSpan(typed, typed.Any(SearchTerms.IsCjk)))) is not var (from, to)) return null;
        var half = Regex.Match(Regex.Replace(ask, @"\b(?:this\s+(?:evening|morning|afternoon)|tonight)\b", " ", QdLoose), @"\b(?<e>evenings?|nights?)\b|\b(?<m>mornings?)\b|\b(?<a>afternoons?)\b|(?<e>晚)|(?<m>早上|上午)|(?<a>下午)", QdLoose);
        return new QdDays(what, from, to, !half.Success ? null : half.Groups["e"].Success ? "e" : half.Groups["m"].Success ? "m" : "a");
    }

    private (DateTime From, DateTime To)? QdSpan(string words, bool zh)
    {
        var today = FrameClock().Date;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        DateTime? One(string day, DateTime? after)
        {
            day = day.Trim();
            if (zh && day is "今" or "明") day += "天";
            if (OneDay(day) is not { } on) return null;
            // "from monday to friday": the Friday behind that Monday
            if (after is { } first && on < first && Regex.IsMatch(day, "(?:周|星期|礼拜)[一二三四五六日天]|(?:mon|tue|wed|thu|fri|sat|sun)", QdLoose)) on = first.AddDays(((int)on.DayOfWeek - (int)first.DayOfWeek + 7) % 7);
            return on;
        }

        if ((zh ? QdFromZh : QdFromEn).Match(words) is { Success: true } span && One(span.Groups["a"].Value, null) is { } a && One(span.Groups["b"].Value, a) is { } b && b >= a && (b - a).TotalDays <= 45) return (a, b);
        if (QdNextDays.Match(words) is { Success: true } next)
        {
            var n = next.Groups["n"].Value.ToLowerInvariant() switch { "two" or "两" => 2, "three" or "三" => 3, "four" or "四" => 4, "five" or "五" => 5, "six" or "六" => 6, "seven" or "七" => 7, "ten" or "十" => 10, var w when int.TryParse(w, out var d) && d is > 0 and < 46 => d, _ => 5 };
            return (today, today.AddDays(n - 1 < 1 ? 1 : n - 1));
        }

        if (Regex.IsMatch(words, @"\bnext\s+weekend\b|下(?:个?周|个?星期|个?礼拜)末", QdLoose)) return (monday.AddDays(12), monday.AddDays(13));
        if (Regex.IsMatch(words, @"\bweekend\b|周末", QdLoose)) return (Later(monday.AddDays(5), today), monday.AddDays(6));
        if (Regex.IsMatch(words, @"\bnext\s+week\b|下个?(?:周|星期|礼拜)(?![一二三四五六日天末])", QdLoose)) return (monday.AddDays(7), monday.AddDays(13));
        if (Regex.IsMatch(words, @"\b(?:this|the)\s+week\b|(?:这|本)个?(?:周|星期|礼拜)(?![一二三四五六日天末])", QdLoose)) return (today, monday.AddDays(6));
        if (Regex.IsMatch(words, @"\b(?:coming|following)\s+week\b|未来一?个?(?:周|星期|礼拜)|接下来(?:的)?一?个?(?:周|星期|礼拜)", QdLoose)) return (today, today.AddDays(6));
        return null;
        static DateTime Later(DateTime x, DateTime y) => x > y ? x : y;
    }

    private async Task<ChatReply?> QdDaysAsync(QdDays asked, string said, CancellationToken ct)
    {
        var all = await PaAllAsync(ct).ConfigureAwait(false);
        var days = Enumerable.Range(0, (int)(asked.To - asked.From).TotalDays + 1).Select(i => asked.From.AddDays(i)).ToList();
        // an entry that is to move counts on its new day
        var entries = all.Where(a => !a.Task && NowOf(a).Day is var on && on >= asked.From && on <= asked.To && InHalf(a)).ToList();
        bool InHalf(PaThing a)
        {
            if (asked.Half is null) return true;
            if (!TimeOnly.TryParse(NowOf(a).Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var s)) return true;   // all day
            var e = TimeOnly.TryParse(NowOf(a).End, CultureInfo.InvariantCulture, DateTimeStyles.None, out var u) && u > s ? u : s.AddMinutes(1);
            return asked.Half switch { "m" => s < new TimeOnly(12, 0), "a" => s < new TimeOnly(18, 0) && e > new TimeOnly(12, 0), _ => e > new TimeOnly(18, 0) || e < s };
        }

        if (asked.What == "overlap")
        {
            var timed = entries.Select(a => (Of: a, On: NowOf(a).Day, S: TimeOnly.TryParse(NowOf(a).Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var s) ? s : (TimeOnly?)null, E: TimeOnly.TryParse(NowOf(a).End, CultureInfo.InvariantCulture, DateTimeStyles.None, out var e) ? e : (TimeOnly?)null))
                .Where(a => a.S is not null).OrderBy(a => a.On).ThenBy(a => a.S).ToList();
            var both = new List<(string A, string B)>();
            for (var i = 0; i < timed.Count; i++)
                for (var j = i + 1; j < timed.Count && timed[j].On == timed[i].On; j++)
                    if (timed[j].S < (timed[i].E is { } stops && stops > timed[i].S ? stops : timed[i].S!.Value.AddMinutes(1))) both.Add((timed[i].Of.Line, timed[j].Of.Line));
            return Program(said, Listed(said, FrameMessages.T437(asked.From, asked.To, both.Count) + string.Concat(both.Take(6).Select(b => $"\n- {b.A}\n- {b.B}" + (both.Count > 1 ? "\n" : string.Empty))).TrimEnd(), [.. both.Take(6).SelectMany(b => new[] { b.A, b.B })]), "frame-ask");
        }

        var of = days.Select(d => (Day: d, Its: entries.Where(a => NowOf(a).Day == d).ToList())).ToList();
        int Minutes(PaThing a) => MinutesFrom(HoursOf(a)) ?? 0;
        if (asked.What == "most")
        {
            // 「后面一个礼拜哪天最挤」: what is due on a day is on it as well (12-27)
            if (asked.Half is null && all.Where(a => a.Task && !a.Waits).ToList() is { Count: > 0 } due) of = days.Select(d => (Day: d, Its: entries.Where(a => NowOf(a).Day == d).Concat(due.Where(a => a.At.Date.Date == d)).ToList())).ToList();
            if (of.All(d => d.Its.Count == 0)) return Program(said, FrameReply(FrameMessages.T423Free(days, asked.From, asked.To, asked.Half)), "frame-ask");
            var top = of.Max(d => d.Its.Count);
            var best = of.Where(d => d.Its.Count == top).ToList();
            // as many on two days: the one with more hours
            if (best.Count > 1 && best.Max(d => d.Its.Sum(Minutes)) is var most && best.Where(d => d.Its.Sum(Minutes) == most).ToList() is { Count: 1 } longest) best = longest;
            var lines = best.SelectMany(d => d.Its).Select(a => a.Line).Take(12).ToList();
            var alike = of.Count(d => d.Its.Count == top);
            return Program(said, Listed(said, FrameMessages.T423Most([.. best.Select(d => d.Day)], asked.From, asked.To, top, alike > best.Count ? alike : 0, best[0].Its.Sum(Minutes)) + "\n" + string.Join("\n", lines.Select(l => "- " + l)), lines), "frame-ask");
        }

        var open = of.Where(d => d.Its.Count == 0).Select(d => d.Day).ToList();
        var taken = entries.OrderBy(a => NowOf(a).Day).ThenBy(a => NowOf(a).Start, StringComparer.Ordinal).Select(a => a.Line).Take(12).ToList();
        // 「哪天最空」: a day with nothing on it, and something has to be handed in that day: said beside it (12-27)
        var last9 = asked.Half is null ? open.Select(d => (Day: d, Names: all.Where(a => a.Task && !a.Waits && a.At.Date.Date == d).Select(a => a.Name).Distinct().Take(2).ToList())).Where(d => d.Names.Count > 0).ToDictionary(d => d.Day, d => string.Join(PromptLanguage.A("、", ", "), d.Names.Select(FrameMessages.Shown))) : null;
        if (open.Count > 0) return Program(said, Listed(said, FrameMessages.T423Free(open, asked.From, asked.To, asked.Half, last9) + (taken.Count > 0 ? "\n" + FrameMessages.T423Taken() + "\n" + string.Join("\n", taken.Select(l => "- " + l)) : string.Empty), taken), "frame-ask");
        // none of them is empty: the one with the least
        var least = of.OrderBy(d => d.Its.Count).ThenBy(d => d.Its.Sum(Minutes)).First();
        var its = least.Its.Select(a => a.Line).ToList();
        return Program(said, Listed(said, FrameMessages.T423Least(least.Day, asked.From, asked.To, asked.Half) + "\n" + string.Join("\n", its.Select(l => "- " + l)), its), "frame-ask");
    }

    /// <summary>A question the calendar answers by itself, whatever list the older rules have made of it: about the days of a span, or about two things that are named in full.</summary>
    private bool QdKnows(string ask, string? typed, IEnumerable<string> names) => QdDaysOf(ask, typed) is not null || DxTwo(ask.Trim(), names.ToList()) is (_, _, var two) && DxOfTwo.Any(f => f.Form.IsMatch(two));

    private static readonly Regex
        QdMoreZh = new(@"^(?<a>.{2,24}?)(?:和|跟|与|还是|、)(?<b>.{2,24}?)[，, ]?(?:哪个|哪一?个|哪门|哪项|谁)(?:的)?(?:占(?:得|的)?(?:分数?|比例|比重)?|分数?|比例|比重|值(?:得)?(?:分)?)(?:更|比较)?(?:多|高|大|重)", QdLoose),
        QdMoreEn = new(@"^which\s+(?:one\s+)?(?:is|counts?|weighs?|carries)\s+(?:worth\s+)?(?:for\s+)?(?:more|heavier|higher|bigger)(?:\s+marks?)?,?\s+(?:the\s+)?(?<a>.{2,40}?)\s+or\s+(?:the\s+)?(?<b>.{2,40}?)\s*\?*$", QdLoose),
        QdWhenIs = new(@"^when\s+is\s+(?:the\s+|my\s+)?(?<x>.+?)\s*\?*$|^(?<x>.+?)(?:是)?(?:什么时候|哪一?天)(?:截止|考)?\s*[？?]*$", QdLoose),
        QdNowOnly = new(@"^\W*(?:(?:so|and|ok|then|what['’]?s\s+the|what\s+are\s+the|when\s+(?:is|are)\s+(?:it|they|both|those))[,\s]*)*(?:new\s+(?:times?|dates?|days?|deadlines?)|now)?(?:\s+(?:now|then|again))?\W*$|^\W*(?:那|所以|它们?|这两个|两个|[，,\s])*(?:现在|改完|改了)?(?:都|各|分别)?(?:是|在)?(?:哪一?天|几点|什么时候|几号|啥时候)(?:交|了|到期|截止|开始|呢|啊)*\W*$", QdLoose),
        QdTold = new("(?:已改好：|改到|把)?「(?<n>[^」]{2,40})」(?:的截止)?(?:现在是|改到)|(?:Done: |move )\"(?<n>[^\"]{2,60})\"(?:\\s+is\\s+now|\\s+to)|^\"(?<n>[^\"]{2,60})\"\\s+is\\s+now", QdLoose | RegexOptions.Multiline),
        QdAsksFirst = new(@"\b(?:first|sooner|earlier)\b|先|哪个(?:更|比较)?早", QdLoose);

    /// <summary>
    /// "Which is worth more, the report or the final?", 「田野报告和期末闭卷哪个占得多？」: the share of each is told, one under the other. 「先考的是马原吧还是管理学来着」, read as two questions for the day of
    /// each: which comes first was asked.
    /// </summary>
    private Meaning QdSplit(Meaning read, string said)
    {
        if (read.Kind != MeaningReader.Ask) return read;
        if (read.Say is [{ } one] && (one.Any(SearchTerms.IsCjk) ? QdMoreZh : QdMoreEn).Match(one.Trim()) is { Success: true } more && !Regex.IsMatch(one, @"\btogether\b|加起来|合起来", QdLoose))
        {
            string Of(string x) => one.Any(SearchTerms.IsCjk) ? $"{x.Trim()}占多少？" : $"How much is {x.Trim()} worth?";
            NoteMeant("the share of each of the two");
            _shareOfTwo = (more.Groups["a"].Value.Trim(), more.Groups["b"].Value.Trim(), _turnNo);
            return read with { Say = [Of(more.Groups["a"].Value), Of(more.Groups["b"].Value)] };
        }

        if (read.Say is [{ } share1, { } share2] && AdShare.Match(share1.Trim()) is { Success: true } of1 && AdShare.Match(share2.Trim()) is { Success: true } of2 && Regex.IsMatch(said, @"\b(?:more|compare|which|rather|better|heavier|bigger)\b|哪个|哪门|哪项|比", QdLoose))
            _shareOfTwo = (of1.Groups["x"].Value.Trim(), of2.Groups["x"].Value.Trim(), _turnNo);
        // "new times?", 「现在哪天交」, right after one sentence moved two things: of both (12-27)
        if (read.Say is [{ } now1] && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && QdNowOnly.IsMatch(said) && QdWhenIs.Match(now1.Trim()) is { Success: true } of9)
        {
            var askedOf = Regex.Replace(of9.Groups["x"].Value.Trim(), @"\s+(?:due|now)$", string.Empty, QdLoose);
            var moved = QdTold.Matches(_talkSoFar[^1].Answer).Select(m => m.Groups["n"].Value.Trim()).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (moved.Count is 2 or 3 && moved.Any(n => n.Equals(askedOf, StringComparison.OrdinalIgnoreCase)))
                return read with { Say = [.. moved.Select(n => now1.Any(SearchTerms.IsCjk) && !now1.StartsWith("When", StringComparison.OrdinalIgnoreCase) ? $"{n}是什么时候？" : $"When is {n}?")] };
        }

        if (read.Say is [{ } first, { } other] && QdAsksFirst.IsMatch(said) && QdWhenIs.Match(first.Trim()) is { Success: true } x1 && QdWhenIs.Match(other.Trim()) is { Success: true } x2)
            return read with { Say = [first.Any(SearchTerms.IsCjk) && !first.StartsWith("When", StringComparison.OrdinalIgnoreCase) ? $"{x1.Groups["x"].Value.Trim()}和{x2.Groups["x"].Value.Trim()}哪个先？" : $"Which is first, {x1.Groups["x"].Value.Trim()} or {x2.Groups["x"].Value.Trim()}?"] };
        return read;
    }

    /// <summary>The two parts of a course whose shares are held against each other.</summary>
    private (string A, string B, int Turn)? _shareOfTwo;

    private static readonly Regex QdPercent = new(@"^\W*(?<p>\d{1,3}(?:\.\d+)?)\s*[%％]", QdLoose);

    /// <summary>Which of the two is more, before the share of each.</summary>
    private ChatReply? QdVerdict(ChatReply? whole)
    {
        if (whole is null || _shareOfTwo is not { } two) return whole;
        if (_turnNo - two.Turn > 4) { _shareOfTwo = null; return whole; }
        var parts = Regex.Split(whole.Answer, @"\n\s*\n").Where(p => p.Trim().Length > 0).ToList();
        if (parts.Count != 2 || QdPercent.Match(parts[0]) is not { Success: true } a || QdPercent.Match(parts[1]) is not { Success: true } b) return whole;
        _shareOfTwo = null;
        // the two answers came out of their own scope of the language: the line above them is told in the same one (12-27)
        using var inTheirs = Regex.IsMatch(parts[0], "资料里|计划里", QdLoose) ? PromptLanguage.AnswerIn("zh") : Regex.IsMatch(parts[0], @"\bThe\s+(?:material|plan)\s+says\b", QdLoose) ? PromptLanguage.AnswerIn("en") : null;
        var (x, y) = (double.Parse(a.Groups["p"].Value, CultureInfo.InvariantCulture), double.Parse(b.Groups["p"].Value, CultureInfo.InvariantCulture));
        return whole with { Answer = FrameMessages.T428(x >= y ? two.A : two.B, x == y) + "\n" + string.Join("\n", parts.Select(p => p.Trim())) };
    }

    /// <summary>
    /// "Suppose I were to renew the passport on Monday from half past eleven until half past twelve. Would I be in difficulties?", read as "Would Passport renewal on Monday clash with anything?": the hours that were
    /// said go into the question (12-27).
    /// </summary>
    private string? QdWouldFit(string ask, string said, IReadOnlyCollection<string> names)
    {
        if (!QdClashAny.IsMatch(ask) || !QdIf.IsMatch(said) || names.Any(n => n.Length > 1 && ask.Contains(n, StringComparison.OrdinalIgnoreCase)) || NtHasHour(ask, FrameClock().Date)) return null;
        var today = FrameClock().Date;
        var plain = OneSpelling.Of(said, names);
        if (AkDaysOf(plain) is not [var day] || IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(plain, today), today)) is not [var at]) return null;
        var zh = ask.Any(SearchTerms.IsCjk);
        if (!TimeOnly.TryParse(at.Start, CultureInfo.InvariantCulture, out var from)) return null;
        var until = at.End is { Length: > 0 } && !at.EndAssumed && TimeOnly.TryParse(at.End, CultureInfo.InvariantCulture, out var u) ? u : (TimeOnly?)null;
        return zh ? $"{DayText(day, false)}{NtClock(from, true)}{(until is { } b ? "到" + NtClock(b, true) : string.Empty)}有空吗？" : $"Am I free on {DayText(day, true)} {(until is { } e ? $"from {NtClock(from, false)} to {NtClock(e, false)}" : $"at {NtClock(from, false)}")}?";
    }

    private static readonly Regex
        QdOverlapEn = new(@"^\W*(?:(?:so|and|ok|then)[,\s]+)*(?:(?:am\s+i|are\s+we|is\s+(?:anything|something))\s+double[\s-]*booked\b|(?:do|does|are|is)\s+(?:any(?:thing|\s+(?:of\s+)?(?:my\s+)?(?:two\s+)?(?:things|entries|events|plans|classes|appointments))?|(?:there\s+)?any\s*\w*)\s+(?:in\s+my\s+calendar\s+)?(?:clash|overlap|conflict)\w*|(?:is|are)\s+there\s+(?:an?y?\s+)?(?:clash|overlap|conflict)\w*|do\s+i\s+have\s+(?:an?y?\s+)?(?:clash|overlap|conflict)\w*|what\s+(?:clashes|overlaps)\b(?!\s+with))", QdLoose),
        QdOverlapZh = new("^(?:那|所以|我的?|(?:这|下|本)个?(?:周末|周|星期|礼拜|月)|今天|明天|后天|(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|最近|接下来|[，,\\s])*(?:日历里?|日历上|安排|日程)?(?:里面?)?(?:有没有|有什么|有)(?:哪些|什么)?(?:时间上?)?(?:的)?(?:安排|事情?|日程|东西)?(?:互相|会|是)?(?:时间)?(?:冲突|撞(?:在一起|上)?|重叠)(?:的)?(?:安排|事情?|日程|地方|时间)?(?:吗|么|没有?)?[？?\\s]*$|^(?:我的?)?(?:安排|日程)(?:里面?)?(?:有没有|有)(?:互相)?撞的?", QdLoose),
        QdClashAny = new(@"\b(?:clash|overlap|conflict)\w*\s+with\s+(?:anything|something)|(?:跟|和)?(?:别的|其他|什么).{0,3}(?:冲突|撞|重叠)", QdLoose),
        QdIf = new(@"\b(?:if|suppose|supposing|say|what\s+if|were\s+to)\b|如果|要是|假如|万一|假设", QdLoose);
}

public static partial class FrameMessages
{
    private static string QdSpanOf(DateTime from, DateTime to) => from == to ? Day(from) : PromptLanguage.A($"{Day(from)}到{Day(to)}", $"{Day(from)} to {Day(to)}", $"{Day(from)} hingga {Day(to)}");

    private static string FreeDay(DateTime day, IReadOnlyDictionary<DateTime, string>? due) => Day(day) + (due is not null && due.TryGetValue(day, out var what) ? PromptLanguage.A($"（当天要交{what}）", $" (but {what} is due)", $" (tetapi {what} perlu disiapkan)") : string.Empty);

    public static string T423Free(IReadOnlyList<DateTime> days, DateTime from, DateTime to, string? half, IReadOnlyDictionary<DateTime, string>? due = null) => PromptLanguage.A(
        $"{QdSpanOf(from, to)}，{half switch { "e" => "晚上", "m" => "上午", "a" => "下午", _ => "整天" }}没有安排的有 {days.Count} 天：{string.Join("、", days.Select(d => FreeDay(d, due)))}。",
        $"{QdSpanOf(from, to)}: {(days.Count == 1 ? "one day" : days.Count + " days")} with nothing on{half switch { "e" => " in the evening", "m" => " in the morning", "a" => " in the afternoon", _ => string.Empty }}: {string.Join(", ", days.Select(d => FreeDay(d, due)))}.",
        $"{QdSpanOf(from, to)}: {days.Count} hari tanpa apa-apa acara{half switch { "e" => " pada waktu malam", "m" => " pada waktu pagi", "a" => " pada waktu petang", _ => string.Empty }}: {string.Join(", ", days.Select(d => FreeDay(d, due)))}.");

    public static string T437(DateTime from, DateTime to, int pairs) => pairs == 0
        ? PromptLanguage.A($"没有撞的。{QdSpanOf(from, to)}，日历里没有两件事在同一时间。", $"No. {QdSpanOf(from, to)}: no two things in your calendar are at the same time.", $"Tidak. {QdSpanOf(from, to)}: tiada dua perkara dalam kalendar anda pada masa yang sama.")
        : PromptLanguage.A(pairs == 1 ? "有，这两件撞在一起：" : $"有 {pairs} 处撞在一起：", pairs == 1 ? "Yes, these two are at the same time:" : $"Yes, {pairs} times two things are at the same time:", pairs == 1 ? "Ya, dua perkara ini pada masa yang sama:" : $"Ya, {pairs} kali dua perkara jatuh pada masa yang sama:");

    public static string T423Taken() => PromptLanguage.A("有安排的：", "What is on:", "Yang ada acara:");

    public static string T423Most(IReadOnlyList<DateTime> days, DateTime from, DateTime to, int count, int alike, int minutes) => PromptLanguage.A(
        $"{QdSpanOf(from, to)}，" + (alike > 0 ? $"有 {alike} 天都是 {count} 件，占时间最多的是 {Day(days[0])}，{Long(minutes, "zh")}：" : days.Count == 1 ? $"最忙的是 {Day(days[0])}，有 {count} 件：" : $"{string.Join("、", days.Select(Day))}一样多，每天 {count} 件："),
        $"{QdSpanOf(from, to)}: " + (alike > 0 ? $"{alike} days have {count} each, and the longest is {Day(days[0])}, with {Long(minutes, "en")}:" : days.Count == 1 ? $"the busiest day is {Day(days[0])}, with {count}:" : $"{string.Join(", ", days.Select(Day))} are equally full, with {count} each:"),
        $"{QdSpanOf(from, to)}: " + (alike > 0 ? $"{alike} hari ada {count} perkara setiap satu, dan yang paling lama ialah {Day(days[0])}, {Long(minutes, "ms")}:" : days.Count == 1 ? $"hari paling sibuk ialah {Day(days[0])}, dengan {count} perkara:" : $"{string.Join(", ", days.Select(Day))} sama sibuk, {count} perkara setiap hari:"));

    public static string T428(string more, bool same) => same ? PromptLanguage.A("两个占得一样多。", "They are worth the same.", "Kedua-duanya sama nilainya.") : PromptLanguage.A($"「{Shown(more)}」占得多。", $"\"{Shown(more)}\" is worth more.", $"\"{Shown(more)}\" lebih tinggi nilainya.");

    public static string T423Least(DateTime day, DateTime from, DateTime to, string? half) => PromptLanguage.A(
        $"{QdSpanOf(from, to)}，没有哪天{half switch { "e" => "晚上", "m" => "上午", "a" => "下午", _ => "" }}是全空的。安排最少的是 {Day(day)}：",
        $"{QdSpanOf(from, to)}: no day is empty{half switch { "e" => " in the evening", "m" => " in the morning", "a" => " in the afternoon", _ => string.Empty }}. The one with the least is {Day(day)}:",
        $"{QdSpanOf(from, to)}: tiada hari yang kosong{half switch { "e" => " pada waktu malam", "m" => " pada waktu pagi", "a" => " pada waktu petang", _ => string.Empty }}. Yang paling sedikit ialah {Day(day)}:");

    /// <summary>Which of two is longer: their lengths are told.</summary>
    public static string T424(string longer, int minutes, string other, int less, bool shorter) => minutes == less
        ? PromptLanguage.A($"两个一样长，都是 {Long(minutes, "zh")}。", $"They are equally long: {Long(minutes, "en")} each.", $"Kedua-duanya sama lama: {Long(minutes, "ms")}.")
        : PromptLanguage.A(shorter ? $"「{Shown(other)}」短一些：{Long(less, "zh")}；「{Shown(longer)}」{Long(minutes, "zh")}。" : $"「{Shown(longer)}」长一些：{Long(minutes, "zh")}；「{Shown(other)}」{Long(less, "zh")}。",
            shorter ? $"\"{Shown(other)}\" is shorter: {Long(less, "en")}; \"{Shown(longer)}\" takes {Long(minutes, "en")}." : $"\"{Shown(longer)}\" is longer: {Long(minutes, "en")}; \"{Shown(other)}\" takes {Long(less, "en")}.",
            shorter ? $"\"{Shown(other)}\" lebih pendek: {Long(less, "ms")}; \"{Shown(longer)}\" mengambil {Long(minutes, "ms")}." : $"\"{Shown(longer)}\" lebih lama: {Long(minutes, "ms")}; \"{Shown(other)}\" mengambil {Long(less, "ms")}.");

    private static string Long(int minutes, string tongue)
    {
        var (h, m) = (minutes / 60, minutes % 60);
        return tongue switch
        {
            "zh" => (h > 0 ? $"{h} 小时" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 || h == 0 ? $"{m} 分钟" : string.Empty),
            "ms" => (h > 0 ? $"{h} jam" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 || h == 0 ? $"{m} minit" : string.Empty),
            _ => (h > 0 ? $"{h} hour{(h == 1 ? string.Empty : "s")}" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 || h == 0 ? $"{m} minutes" : string.Empty),
        };
    }

    public static string T425(string first, string then, bool same) => same
        ? PromptLanguage.A($"「{Shown(first)}」和「{Shown(then)}」是同一时间。", $"\"{Shown(first)}\" and \"{Shown(then)}\" are at the same time.", $"\"{Shown(first)}\" dan \"{Shown(then)}\" pada masa yang sama.")
        : PromptLanguage.A($"「{Shown(first)}」在先，「{Shown(then)}」在后。", $"\"{Shown(first)}\" comes first, then \"{Shown(then)}\".", $"\"{Shown(first)}\" dahulu, kemudian \"{Shown(then)}\".");

    public static string T427(DateTime at, int minutes, string name) => PromptLanguage.A($"「{Shown(name)}」开始前 {Long(minutes, "zh")}是 {Day(at)} {at:HH:mm}。", $"{Long(minutes, "en")} before \"{Shown(name)}\" is {at:HH:mm} on {Day(at)}.".Replace("1 hour", "One hour", StringComparison.Ordinal), $"{Long(minutes, "ms")} sebelum \"{Shown(name)}\" ialah {at:HH:mm}, {Day(at)}.");

    public static string T426(string a, string b, bool same) => PromptLanguage.A(same ? $"是同一天。" : "不是同一天。", same ? "Yes, on the same day." : "No, on different days.", same ? "Ya, pada hari yang sama." : "Tidak, pada hari yang berlainan.");
}
