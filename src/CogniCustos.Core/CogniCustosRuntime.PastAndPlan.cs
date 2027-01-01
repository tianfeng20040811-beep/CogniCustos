using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, night: days that are over ("what did I have yesterday", 「上周一有什么事」), the next one of a kind ("what's my next exam"), the last time ("when was my last dentist"), and what is said of a study plan that was just
/// drafted ("only in the evenings", 「一共几个小时」). All of it stands in the calendar or in the draft, and none of it was answered without a model.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private int _pastAskedAt = -9;

    private void ForgetPast() => _pastAskedAt = -9;

    private const string PpDayEnd = @"(?:mon|tues|wednes|thurs|fri|satur|sun)day", PpNum = @"(?:a|one|two|three|four|five|six|seven|ten|\d{1,2})",
        PpMonth = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)",
        PpZhNum = "(?:一|两|二|三|四|五|六|七|八|九|十|\\d{1,2})", PpWk = "(?:周|星期|礼拜)", PpHalfZh = "(?:一?大?早上?|上午|中午|下午|傍晚|晚上)";

    private static readonly Regex
        // days that are over whatever the verb says
        PpOverEn = new(@"(?:\b(?:on|for|in|from|of|during|over)\s+)?\b(?:(?<d2>the\s+day\s+before\s+yesterday)|(?<d1>yesterday)(?<h>\s+(?:morning|afternoon|evening|night))?|(?<d1>last)\s+(?<h>night|evening)|last\s+(?<w>week)(?!end)|last\s+(?<we>weekend)|last\s+(?<m>month)|(?:last|this\s+past)\s+(?<day>" + PpDayEnd + @")(?<h>\s+(?:morning|afternoon|evening|night))?"
            + @"|(?:the\s+)?(?:last|past)\s+(?<n>few|couple\s+of|" + PpNum + @")\s+days|(?<ago>" + PpNum + @")\s+(?<u>days?|weeks?)\s+ago)\b(?:['’]s)?", Loose),
        // and with "did" or "was" also a weekday, a date and this week
        PpWasEn = new(@"(?:\b(?:on|for|in|during)\s+)?\b(?:(?:this\s+)?(?<day>" + PpDayEnd + @")(?<h>\s+(?:morning|afternoon|evening|night))?|(?:earlier\s+)?this\s+(?<tw>week)|(?:the\s+)?(?<date>\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?" + PpMonth + "|" + PpMonth + @"\s+\d{1,2}(?:st|nd|rd|th)?|\d{1,2}(?:st|nd|rd|th))|(?<d0>today)(?:\s+so\s+far)?)\b", Loose),
        PpAskedEn = new(@"^\s*(?:(?:so|and|hey|ok(?:ay)?|wait|hmm+|well|tell\s+me|(?:can|could)\s+you\s+(?:tell|show)\s+me|do\s+you\s+know|show\s+me)[,\s]+)*(?:what\s+(?:else\s+)?did\s+(?:i|we)\s+(?:have|do|get\s+done|get\s+up\s+to|plan)(?:\s+(?:on|planned|scheduled|to\s+do|there|(?:in|on)\s+my\s+(?:calendar|schedule)))*|what\s+(?:was|were|happened)"
            + @"|what\s+(?:was|were)\s+(?:i|we)\s+(?:doing|up\s+to|busy\s+with)|what(?:\s+all)?\s+(?:was|were)(?:\s+(?:there|on|planned|scheduled|happening|going\s+on))+(?:\s+(?:(?:in|on)\s+)?(?:my|the)\s+(?:calendar|schedule))?|what\s+(?:was|were)\s+(?:in|on)\s+(?:my|the)\s+(?:calendar|schedule)|what\s+(?:was|were)\s+my\s+(?:schedule|calendar|plans?|day|week|appointments?)(?:\s+like)?"
            + @"|did\s+(?:i|we)\s+(?:have|do|miss|forget)\s+(?:anything|something|any\s+(?:plans|class(?:es)?|meetings?|events?|exams?|appointments?)|an?\s+(?:class|meeting|exam|test|lecture|lab))(?:\s+(?:on|planned|scheduled))?|was\s+(?:i\s+(?:free|busy)|there\s+(?:anything|something)(?:\s+(?:on|planned))?|anything\s+on)|how\s+busy\s+was\s+(?:i|it)|how\s+(?:was|did)\s+my\s+(?:day|week|schedule|calendar)(?:\s+look)?)"
            + @"(?:\s+(?:on|for|in|of|during|from|over))?\s*[?.]*\s*$", Loose),
        PpPlainEn = new(@"^\s*(?:(?:so|and|ok(?:ay)?|show\s+me|what['’]?s|what\s+is|open|check)[,\s]+)*(?:my\s+|the\s+)?(?:schedule|calendar|agenda|plans?)(?:\s+(?:on|for|of|from|in))?\s*[?.]*\s*$", Loose),
        PpAlsoEn = new(@"^\s*(?:(?:and|or|so|ok(?:ay)?)[,\s]+)*(?:(?:what|how)\s+about(?:\s+(?:on|for))?|on|for)?\s*[?.]*\s*$", Loose),
        PpOverZh = new(@"(?:(?<d3>大前[天日])|(?<d2>前[天日])|(?<d1>昨[天日儿])(?<h>" + PpHalfZh + @")?|(?<d1>昨)(?<h>晚)上?|(?<ll>上上)个?" + PpWk + @"(?<day>[一二三四五六日天])?|上个?" + PpWk + @"(?<we>末)|(?<lw>上)个?" + PpWk + @"(?<day>[一二三四五六日天])?(?<h>" + PpHalfZh + @")?|(?<m>上个?月)|(?:前|过去|之前)(?:的)?(?<n>几|" + PpZhNum + @")天|(?<ago>" + PpZhNum + @")(?<u>天|周|个?星期|个?礼拜)(?:以前|之前|前))", RegexOptions.CultureInvariant),
        PpThisZh = new(@"[这本]个?" + PpWk + @"(?<day>[一二三四五六日天])(?<h>" + PpHalfZh + @")?|(?<date>\d{1,2}\s*月\s*\d{1,2}\s*[日号]?)(?<h>" + PpHalfZh + ")?", RegexOptions.CultureInvariant),
        PpAskedZh = new(@"^(?:那么?|请问|对了|帮我|给我|看看|看一下|查一?下|查查|说说|我们?|咱们?|的|都|是|在|日历(?:里|上)?|到底|一共|[，,\s])*(?:有(?:些|点)?(?:什么|啥|哪些|几个|多少)(?:安排|事情?儿?|日程|课|会|考试|活动|行程)?|有(?:没有)?(?:安排|事情?儿?|日程|课|会|考试|活动|行程|约)(?:吗|没有|没|么|嘛)?|(?:都)?(?:干|做|忙|弄|参加)(?:了|过)?(?:些|点)?(?:什么|啥|哪些)(?:事情?儿?)?"
            + @"|(?:的)?(?:安排|日程|行程|课表|日历)(?:是什么|是啥|有哪些|呢|给我看看)?|忙(?:不忙|吗|么)|(?:有没有空|有空(?:吗|么|没有))|(?:有没有|是不是)?(?:错过|漏掉?)(?:了)?(?:什么|啥))(?:来着|了|的|啊|呢|呀|吗)*[？?。\s]*$", RegexOptions.CultureInvariant),
        PpAlsoZh = new(@"^(?:那么?|还有|[，,\s])*呢?[？?。\s]*$", RegexOptions.CultureInvariant);

    /// <summary>The days that are over which the words name, as far as today; empty when they name none.</summary>
    private static List<DateTime> PastDays(Match m, DateTime today, bool english)
    {
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        List<DateTime> From(DateTime first, int count) => Enumerable.Range(0, count).Select(i => first.AddDays(i)).Where(d => d <= today).ToList();
        int Number(string said) => said.Trim().ToLowerInvariant() is var n && int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var digits) ? digits
            : n switch { "a" or "one" or "一" => 1, "two" or "couple of" or "二" or "两" => 2, "three" or "few" or "三" or "几" => 3, "four" or "四" => 4, "five" or "五" => 5, "six" or "六" => 6, "seven" or "七" => 7, "八" => 8, "九" => 9, "ten" or "十" => 10, _ => 0 };
        int Weekday(string said) => english ? Array.FindIndex(["mon", "tue", "wed", "thu", "fri", "sat", "sun"], d => said.StartsWith(d, StringComparison.OrdinalIgnoreCase)) : said is "天" ? 6 : "一二三四五六日".IndexOf(said, StringComparison.Ordinal);
        if (m.Groups["d0"].Success) return [today];
        if (m.Groups["d1"].Success) return [today.AddDays(-1)];
        if (m.Groups["d2"].Success) return [today.AddDays(-2)];
        if (m.Groups["d3"].Success) return [today.AddDays(-3)];
        if (m.Groups["we"].Success) return From(monday.AddDays(-2), 2);
        if (m.Groups["m"].Success) return From(new DateTime(today.Year, today.Month, 1).AddMonths(-1), DateTime.DaysInMonth(today.AddMonths(-1).Year, today.AddMonths(-1).Month));
        if (m.Groups["n"].Success && Number(m.Groups["n"].Value) is > 0 and <= 31 and var few) return From(today.AddDays(-few), few);
        if (m.Groups["ago"].Success && Number(m.Groups["ago"].Value) is > 0 and var ago) return [today.AddDays(-ago * (Regex.IsMatch(m.Groups["u"].Value, "week|周|星期|礼拜", Loose) ? 7 : 1))];
        if (m.Groups["tw"].Success) return From(monday, 7);
        var day = m.Groups["day"].Success ? Weekday(m.Groups["day"].Value) : -1;
        if (m.Groups["ll"].Success) return day < 0 ? From(monday.AddDays(-14), 7) : [monday.AddDays(-14 + day)];
        if (m.Groups["lw"].Success || m.Groups["w"].Success) return day < 0 ? From(monday.AddDays(-7), 7) : [monday.AddDays(-7 + day)];
        if (day >= 0)
        {
            // 「这周一」 is the one of this week; "last Friday", "did I have anything on Monday": the last such day before today
            var on = english ? today.AddDays(-(((int)today.DayOfWeek + 6) % 7 - day + 7) % 7) : monday.AddDays(day);
            if (english && on == today) on = on.AddDays(-7);
            return on < today ? [on] : [];
        }

        if (m.Groups["date"].Success && ImageEvents.DatesIn(english ? Regex.Replace(m.Groups["date"].Value, @"\s+of\s+", " ", Loose) : m.Groups["date"].Value, today) is [var said0, ..])
        {
            var on = said0.Date.Date;
            if (on > today && on.AddYears(-1) is var before && (today - before).TotalDays <= 60) on = before;
            if (Regex.IsMatch(m.Groups["date"].Value, @"^\d{1,2}(?:st|nd|rd|th)$", Loose) && on > today) on = on.AddMonths(-1);
            return on < today ? [on] : [];
        }

        return [];
    }

    /// <summary>"what did I have yesterday", 「上周一有什么事」: read from the calendar, as every other day is.</summary>
    private async Task<ChatReply?> PastAskedAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 70 || CurrentFrame is { Waiting: not "none" }) return null;
        var today = FrameClock().Date;
        var follows = _turnNo - _pastAskedAt == 1;
        foreach (var (words, sure) in english ? new[] { (PpOverEn, true), (PpWasEn, false) } : [(PpOverZh, true), (PpThisZh, true)])
        {
            if (words.Match(message) is not { Success: true } m) continue;
            var rest = message.Remove(m.Index, m.Length).Insert(m.Index, " ");
            if (!(english ? PpAskedEn.IsMatch(rest) || sure && PpPlainEn.IsMatch(rest) : PpAskedZh.IsMatch(rest)) && !(follows && (english ? PpAlsoEn : PpAlsoZh).IsMatch(rest))) continue;
            if (PastDays(m, today, english) is not { Count: > 0 } days) continue;
            var half = m.Groups["h"].Value;
            var asked = new DayAsked(days, half.Length > 0 && days.Count == 1 ? DayAsked.PartNamed(half) : null, false, string.Empty) { NotInMaterials = true };
            if (await DayLinesAsync(asked, null, ct).ConfigureAwait(false) is not var (lines, entries)) return null;
            _pastAskedAt = _turnNo;
            return Listed(message, string.Join("\n", lines), entries.Select(b => FrameMessages.DayLine(DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, PlannerTools.Told(b))).ToList());
        }

        return null;
    }

    // the next one and the last one -------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex
        PpNextEn = new(@"^\s*(?:(?:so|and|hey|ok(?:ay)?|hi|then)[,\s]+)*(?:what|when|where|which)(?:['’]?s|\s+is|\s+are|\s+will\s+be)?\s+(?:my|the|our)\s+(?:very\s+)?next\s+(?<k>(?:group\s+|project\s+|team\s+)?meetings?|class(?:es)?|lectures?|labs?|tutorials?|events?|things?|appointments?|entry|activity|plans?|commitment|exams?|tests?|quiz(?:zes)?)(?:\s+(?:on|in\s+my\s+calendar|i\s+have|at|held|about))*\s*[?.]*\s*$", Loose),
        PpNextZh = new(@"^(?:那么?|请问|对了|帮我看看|看看|[，,\s])*(?:我们?|咱们?)?(?:的)?下一?(?:个|场|节|次|件|堂|项|门)(?:的)?(?:(?<k>小?组会|会议?|考试|考|测验|小测|课|安排|日程|事情?儿?|活动|约会?|行程)?(?:是|有|在|叫|排在|定在)*(?<q>什么|啥|哪个|哪一个|哪里|哪儿|哪(?=(?:开|考|上|举行|见|集合)?[？?。\s]*$)|几点|什么时候|啥时候|哪一?天|几号|周几|什么地方)(?:开始|开|考|上|事|课|会|安排|举行|见|集合)?(?:来着|啊|呢|呀)?|(?<k>小?组会|会议?|考试|测验|小测|课|安排|日程|活动)呢?)[？?。\s]*$", RegexOptions.CultureInvariant),
        PpLastEn = new(@"^\s*(?:(?:so|and|hey|ok(?:ay)?)[,\s]+)*(?:(?:when|what\s+(?:day|date|time))\s+(?:was|were)\s+(?:my|the|our)\s+(?:last|previous|most\s+recent|latest)\s+(?<x>(?!time\b)[^,?\n]{2,40}?)|when\s+was\s+(?:the|my)\s+last\s+time\s+(?:that\s+)?(?:i|we)\s+(?:saw|went\s+to|had|did|played|met|visited|attended|took|was\s+at)\s+(?:the\s+|my\s+|our\s+|an?\s+)?(?<x>[^,?\n]{2,40}?)|(?:when|what\s+(?:day|date))\s+did\s+(?:i|we)\s+last\s+(?:go\s+to|have|see|do|play|meet|visit|attend|take)\s+(?:the\s+|my\s+|our\s+|an?\s+)?(?<x>[^,?\n]{2,40}?)|(?:when|what\s+(?:day|date))\s+was\s+(?:(?:my|the|our)\s+)?(?<x>(?!last\b|it\b|that\b|this\b|there\b)[^,?\n]{2,40}?)\s+last(?:\s+time)?|how\s+long\s+ago\s+was\s+(?:my|the|our)\s+(?:last\s+)?(?<x>[^,?\n]{2,40}?))\s*[?.]*\s*$", Loose),
        PpLastZh = new(@"^(?:那么?|请问|对了|[，,\s])*(?:我们?|咱们?)?(?:的)?(?:上一?次|上一?回|最近一次|前一?次)(?:的)?(?:去|做|开|打)?(?<x>[^，,。？?！!\n]{2,12}?)(?:是|在)*(?:什么时候|啥时候|哪一?天|几号|周几|几点|多久(?:以)?前)(?:去|做|开|打|见)?(?:来着|的|了|啊|呢)*[？?。\s]*$", RegexOptions.CultureInvariant),
        PpWasWhen = new(@"^\s*(?:(?:so|and|hey|ok(?:ay)?)[,\s]+)*when\s+(?:was|were)\s+(?<x>(?:my|the|our)\s+(?!(?:(?:last|first|other|new)\s+)?one\b|[^,?\n]{0,20}\b(?:i|we|you)\s+(?:just\s+)?(?:added|put|made|created|moved|changed|said|told)\b)[^,?\n]{2,40}?)(?:\s+(?:again|on|held))*\s*[?.]*\s*$", Loose),
        PpWhatNext = new(@"^\s*(?:(?:so|and|hey|ok(?:ay)?|great|cool|thanks)[,\s]+)*(?:what(?:['’]?s|\s+is|\s+do\s+i\s+have|\s+have\s+i\s+got|\s+comes)\s+(?:coming\s+)?(?:up\s+|on\s+)?next(?:\s+(?:on|in)\s+my\s+(?:calendar|schedule|list))?|what\s+do\s+i\s+have\s+(?:coming\s+)?up)\s*[?.]*\s*$|^(?:那么?|好的?|[，,\s])*(?:我)?(?:(?:接下来|后面)(?:是|有|还有|的)?(?:什么|啥)?(?:安排|事情?|日程)?(?:呢|啊|吗)?|下一个(?:是(?:什么|啥)|呢|有什么))[？?。\s]*$", Loose);

    private static bool LastExamAsked(string message) => (message.Any(SearchTerms.IsCjk) ? PpLastZh : PpLastEn).Match(message) is { Success: true } last && Regex.IsMatch(last.Groups["x"].Value.Trim(), "^(?:my\\s+)?(?:exam|test)s?$|^(?:考试|测验)$", Loose);

    /// <summary>The next one of a kind, and the last time a thing was on. None there is said, with the next entry whatever it is.</summary>
    private async Task<ChatReply?> NextOrLastAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 70 || CurrentFrame is { Waiting: not "none" }) return null;
        if ((english ? PpNextEn : PpNextZh).Match(message) is { Success: true } next && (english || next.Groups["k"].Success || message.Contains("安排", StringComparison.Ordinal)))
        {
            var kind = next.Groups["k"].Value.ToLowerInvariant();
            var of = Regex.IsMatch(kind, "exam|test|quiz|考|测", Loose) ? TitleExam : Regex.IsMatch(kind, "meeting|会", Loose) && !kind.Contains("约会", StringComparison.Ordinal) ? TitleMeet : Regex.IsMatch(kind, "class|lecture|lab|tutorial|课", Loose) ? TitleClass : null;
            var ahead = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task).ToList();
            var found = ahead.FirstOrDefault(a => of is null || of.IsMatch(a.Title));
            if (found.Line is { Length: > 0 } line) return Found(message, [line]);
            // an exam that stands in no calendar may stand in the plan of a course
            if (of == TitleExam && Knowledge.Documents().Count > 0) return null;
            var after = ahead.FirstOrDefault().Line;
            return Listed(message, FrameMessages.T286(of == TitleExam ? "exam" : of == TitleMeet ? "meet" : of == TitleClass ? "class" : string.Empty, after) + (of == TitleClass && Knowledge.Documents().Count > 0 ? "\n" + DayMessages.T178() : string.Empty), after is null ? [] : [after]);
        }

        // "what's next" with nothing more today: the next one there is
        if (PpWhatNext.IsMatch(message) && !_afterModel && !(_dayListed is { Count: > 1 } && _turnNo - _listedTurn <= 2))
        {
            // a task whose "done" card waits is not the next thing to do
            var doneSaid = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && DoneWaits(t)).Select(t => t.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ahead = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task || !doneSaid.Contains(a.Title)).ToList();
            var today = FrameClock().Date;
            if (ahead.Count > 0 && ahead.All(a => a.Day.Date != today)) return Listed(message, FrameMessages.T271(false, [ahead[0].Line]), [ahead[0].Line]);
        }

        var last = (english ? PpLastEn : PpLastZh).Match(message);
        var was = english && !last.Success ? PpWasWhen.Match(message) : Match.Empty;
        if (!last.Success && !was.Success) return null;
        // the rule of the morning of 12-25 first: it keeps the hour of that last time for "book another one, same time as last time"
        if (last.Success && await LastTimeAskedAsync(message, english, ct).ConfigureAwait(false) is { } lastTime) return lastTime;
        var x = Regex.Replace((last.Success ? last : was).Groups["x"].Value.Trim(), @"^(?:the|my|our)\s+", string.Empty, Loose).Trim();
        if (x.Length < 2 || PlanTable.IsKind(x) && !TitleExam.IsMatch(x)) return null;
        var to = FrameClock().Date;
        var entries = await Schedule.ListRangeAsync(to.AddDays(-400).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false);
        var now = FrameClock().ToString("HH:mm", CultureInfo.InvariantCulture);
        var over = entries.Where(b => string.CompareOrdinal(b.Date, to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0 || !string.IsNullOrEmpty(b.Start) && string.CompareOrdinal(b.Start, now) < 0)
            .Where(b => PlannerTools.SplitPlace(b.Title).Title.Trim() is var name && (name.Contains(x, StringComparison.OrdinalIgnoreCase) || NamedIn(x, name, strict: false) > 0 || LooselyCalled(x, [name]) is not null || OtherTongue.Alike(x, name)))
            .OrderByDescending(b => b.Date, StringComparer.Ordinal).ThenByDescending(b => b.Start, StringComparer.Ordinal).FirstOrDefault();
        var there = await SaidThingAsync(x, ct).ConfigureAwait(false);
        // "when was the group meeting (again)?" of one that is still to come
        if (was.Success && there.Count > 0) return Found(message, [there[0].Line]);
        if (over is not null)
        {
            var day = DateTime.Parse(over.Date, CultureInfo.InvariantCulture);
            var line = FrameMessages.DayLine(day, over.Start, over.End, PlannerTools.Told(over));
            var (reply, hours) = (Found(message, [line]), FxHours.Match($"{over.Start}-{over.End}"));
            _lastTime = new FocusThing(PlannerTools.SplitPlace(over.Title).Title.Trim(), day, FxClock(hours.Groups["a"]), FxClock(hours.Groups["b"]), false, null, _turnNo, line);
            return reply;
        }

        return Listed(message, FrameMessages.T287(x, there.Count > 0 ? there[0].Line : null), there.Count > 0 ? [there[0].Line] : []);
    }

    // a study plan that was just drafted --------------------------------------------------------------------------------------------------------------------------------------------------

    private const string PpWhenEn = @"(?:evenings?|mornings?|afternoons?|nights?|weekends?|weekdays?|lunch\s*time|" + PpDayEnd + @"s?|tomorrow|today|next\s+week|christmas(?:\s+day)?|new\s+year['’]?s?(?:\s+day)?|(?:before|after|at|from|until)?\s*\d{1,2}(?:[:.]\d{2})?\s*[ap]\.?m\.?)",
        PpWhenZh = @"(?:工作日|周末|早上|早晨|上午|中午|下午|傍晚|晚上|夜里|白天|今天|明天|后天|今晚|明晚|元旦|圣诞节?|(?:这|下)?(?:周|星期|礼拜)[一二三四五六日天](?:(?:和|跟|、)(?:周|星期|礼拜)?[一二三四五六日天])?(?:早上|上午|中午|下午|晚上)?|" + PpZhNum + @"点(?:半)?(?:以前|之前|以后|之后|前|后))";

    private static readonly Regex
        PpTimesEn = new(@"^\s*(?:(?:ok(?:ay)?|but|and|also|please|pls|no|wait|actually|hmm+|can\s+you|could\s+you|can\s+(?:it|we)|i\s+(?:want|would\s+like|prefer|need)(?:\s+(?:it|them|to\s+study))?|make\s+sure)[,\s]+)*(?:(?:be\s+)?(?:only|just)\s+(?:(?:study\s+)?(?:in|on|at|during|after|before)\s+)?(?:the\s+)?" + PpWhenEn + @"(?:\s+(?:and|or)\s+(?:the\s+)?" + PpWhenEn + @")?"
            + @"|(?:not|no(?:thing)?|never|skip|avoid|except|without|don['’]?t\s+(?:put|plan|schedule|use|include)|do\s+not\s+(?:put|plan|schedule|use))\s+(?:(?:anything|it|them|studying|study|work|working|blocks?|any(?:thing)?)\s+)*(?:(?:on|in|during|at|for)\s+)?(?:the\s+)?" + PpWhenEn + @"(?:\s+(?:and|or)\s+(?:the\s+)?" + PpWhenEn + @")?"
            + @"|(?:(?:at\s+most|max(?:imum)?(?:\s+of)?|no\s+more\s+than|not\s+more\s+than|up\s+to|only|just|less\s+than|under)\s+)?(?:\d{1,2}(?:\.5)?|an?|one|two|three|four|five|half\s+an)\s*(?:hours?|hrs?|h)\s+(?:a|per|each|every)\s+day(?:\s+(?:at\s+(?:the\s+)?most|max(?:imum)?|only|tops|is\s+enough))?"
            + @"|(?:start(?:ing|s)?|begin(?:ning|s)?)\s+(?:it\s+)?(?:(?:on|from|at)\s+)?" + PpWhenEn + @"|(?:keep|leave|have)\s+(?:my\s+|the\s+)?" + PpWhenEn + @"\s+(?:free|empty|open|out|off)"
            + @"|(?:move|put|make|do|have|schedule|plan|shift)\s+(?:it|them|everything|all(?:\s+of\s+(?:it|them))?|the\s+(?:plan|blocks?|sessions?)|this|that)\s+(?:all\s+)?(?:(?:to|in|into|on|for|at)\s+)?(?:the\s+)?" + PpWhenEn + @"|(?:" + PpWhenEn + @")\s+(?:only|instead)|i\s+(?:can['’]?t|cannot|don['’]?t\s+(?:want\s+to|like\s+to|have\s+time\s+to))\s+(?:study|work|do\s+(?:it|this|anything))?\s*(?:(?:on|in|at|during)\s+)?(?:the\s+)?" + PpWhenEn
            + @")(?:\s+(?:please|pls|instead|though|if\s+possible|then|only))*\s*[?.!]*\s*$", Loose),
        PpTimesZh = new(@"^(?:(?:好的?|但是?|不过|那么?|还有|对了|请|帮我|麻烦你?|能不能|可不可以|可以|能|我(?:想|要|希望)?|最好|尽量)[，,\s]*)*(?:(?:都)?(?:只|就)(?:要|排|在|想|能|学|放|用)*" + PpWhenZh + @"(?:和" + PpWhenZh + @")?|(?:都|全部|全)?(?:改|挪|换|放|排|移)(?:到|在|成)" + PpWhenZh + @"|" + PpWhenZh + @"(?:都|我)*(?:别|不要|不想|不能|不用|不|没空|没时间)(?:排|安排|学习?|放|要|复习)?|(?:别|不要|不)(?:排|安排|放|用|在)(?:在)?" + PpWhenZh + @"(?:排|学习?)?"
            + @"|(?:把)?" + PpWhenZh + @"(?:空出来|留空|空着|留出来|休息)|(?:每天|一天|每日|一日)(?:最多|不超过|别超过|不要超过|只(?:要|排|学|想)?|控制在)*(?:学|排|复习)?" + NxLongZh + @"(?:以内|就行|就够了?|左右|就好)?|(?:从|就从)?" + PpWhenZh + @"(?:再|才|就)?(?:开始|起)(?:排|学)?)(?:吧|就行|就好|好吗|行吗|可以吗|了|啊|哦)*[。！!？?\s]*$", RegexOptions.CultureInvariant),
        PpTotalEn = new(@"^\s*(?:(?:so|and|ok(?:ay)?)[,\s]+)*(?:how\s+(?:many\s+hours|long|much\s+time|many\s+(?:blocks|sessions))(?:\s+(?:is|are|will|does|do)\s+(?:that|it|there|this|they|i)(?:\s+(?:take|be|need|have|study))?)?|what(?:['’]?s|\s+is)\s+the\s+total)(?:\s+(?:in\s+total|altogether|in\s+all|for\s+the\s+(?:whole\s+)?(?:plan|week)))*\s*[?.]*\s*$", Loose),
        PpTotalZh = new(@"^(?:那么?|所以|这样|[，,\s])*(?:计划)?(?:一共|总共|加起来|合起来|全部)*(?:要|是|有|得|花|学)*(?:多少个?|几个?)(?:小时|钟头|时间|段|个时间段)(?:啊|呢|呀)?[？?。\s]*$|^(?:那么?|所以|[，,\s])*(?:一共|总共|加起来)(?:要|是|有|得|花|学)*(?:多久|多长时间)(?:啊|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PpBlocksEn = new(@"^\s*(?:(?:so|and|ok(?:ay)?|can\s+you|could\s+you|please)[,\s]+)*(?:when\s+(?:is|are|do(?:es)?)\s+(?:the\s+)?(?:(?<w>first|last|next)\s+(?:block|session|one|slot|part)|(?:(?:study\s+)?(?:blocks?|sessions?|slots?)|they|it|that|i\s+(?:start|begin|study))(?:\s+(?:start|begin))?)|(?:on\s+)?(?:which|what)\s+days?(?:\s+(?:is|are|do|will)\s+(?:it|they|that|i)(?:\s+(?:on|study))?)?|(?:show|tell|list|give|read)\s+(?:me\s+)?(?:the\s+|my\s+)?(?:(?:study\s+)?(?:plan|blocks?|sessions?|details?)|it|them)(?:\s+(?:out|again))?|what(?:['’]?s|\s+is|\s+are)\s+(?:in\s+)?(?:it|the\s+(?:plan|blocks?|sessions?)|that)|what\s+does\s+(?:it|the\s+plan)\s+look\s+like|what\s+do\s+i\s+(?:study|do)\s+(?<w>first|when))\s*[?.]*\s*$", Loose),
        PpBlocksZh = new(@"^(?:那么?|所以|请|帮我|给我|[，,\s])*(?:(?:第(?<w>一)|(?<w>最后)一|(?<w>下)一)(?:段|个|次|块|节)(?:时间)?(?:是|在|从)*(?:什么时候|几点|哪一?天|几号|周几)(?:开始)?|(?:都)?(?:是|排|安排|放)?(?:在|了)?(?:哪几?天|什么时候|几点|哪些(?:天|时间|时候))(?:学|复习)?|(?:看看|看一下|列(?:一下|出来)|念(?:一下|一遍)?|说说|说一下)(?:计划|时间段?|内容)?|(?:计划|里面?)(?:里)?(?:都)?(?:有|是|排了)(?:什么|哪些|啥)|(?:具体)(?:是|的)?(?:怎么)?(?:排|安排|什么时候|时间)(?:的|呢)?|(?:先|最先)(?:学|复习|做)(?:什么|哪个))(?:啊|呢|呀|的)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PpWhyEn = new(@"^\s*(?:(?:but|and|so|hey|wait)[,\s]+)*why\s+(?:is|are|did|do|does|not|only|have|would)\b[^?\n]{0,60}\s*[?.]*\s*$|^\s*(?:how\s+did\s+you\s+(?:choose|pick|decide|come\s+up\s+with)\b[^?\n]{0,40}|what\s+is\s+(?:it|this|the\s+plan)\s+based\s+on)\s*[?.]*\s*$", Loose),
        PpWhyZh = new(@"^(?:那么?|但是?|[，,\s])*(?:为什么|为啥|怎么(?:会|还|只|没)?)(?:要|会|有|排|把|只|没有?|还)[^，,。？?！!\n]{0,20}[？?。\s]*$|^(?:计划)?(?:是)?(?:根据|按)什么(?:排|来)的?[？?。\s]*$", RegexOptions.CultureInvariant),
        PpOutEn = new(@"^\s*(?:(?:ok(?:ay)?|no|but|then|please|pls|just|can\s+you|could\s+you|and)[,\s]+)*(?:(?:take|leave)\s+(?<x>[^,.?!\n]{2,40}?)\s+out(?:\s+of\s+(?:it|the\s+plan))?|(?:remove|drop|skip|delete|exclude)\s+(?<x>[^,.?!\n]{2,40}?)(?:\s+from\s+(?:it|the\s+plan))|(?:without|not|no)\s+(?<x>(?:the\s+|my\s+)[^,.?!\n]{2,40}?)|i\s+don['’]?t\s+need\s+(?:to\s+(?:study|plan)\s+(?:for\s+)?|time\s+for\s+)?(?<x>[^,.?!\n]{2,40}?))(?:\s+(?:please|pls|then|though))*\s*[?.!]*\s*$", Loose),
        PpOutZh = new(@"^(?:好的?|不|但是?|那么?|请|帮我|能不能|可以|[，,\s])*(?:(?:把|将)(?<x>[^，,。？?！!\n]{1,16}?)(?:从(?:计划|里面)(?:里)?)?(?:去掉|拿掉|删掉|删了|排除|去了|不要了)|(?:不要|不用|别|去掉|拿掉|不需要)(?:排|安排|放)?(?<x>[^，,。？?！!\n]{2,16}?)(?:的)?(?:时间)?|(?<x>[^，,。？?！!\n]{2,16}?)(?:不用|不需要|不要|就不用|别)(?:排|安排|放进去|放)?(?:了)?)(?:吧|好了|吗)?[。！!？?\s]*$", RegexOptions.CultureInvariant),
        PpOkEn = new(@"^\s*(?:(?:ok(?:ay)?|great|good|cool|yes|yeah|alright|perfect|fine|looks\s+good|sounds\s+good|nice)[,.!\s]+)*(?:confirm(?:\s+(?:it|the\s+plan|that))?|save\s+(?:it|the\s+plan)|put\s+(?:it|them)\s+in(?:to)?(?:\s+(?:my|the)\s+calendar)?|use\s+(?:it|this)|go\s+ahead|do\s+it|looks\s+good|sounds\s+good|that\s+works|i\s+like\s+it)(?:\s+(?:then|please|now))*\s*[.!]*\s*$", Loose),
        PpOkZh = new(@"^(?:(?:好的?|行|可以|不错|很好|嗯|太好了|挺好的?)[，,。！!\s]*)*(?:确认(?:吧|了|一下)?|就这样(?:吧|定了)?|放进日历(?:吧)?|写进日历(?:吧)?|就按这个(?:来)?(?:吧)?|用这个(?:吧)?|没问题)[。！!\s]*$", RegexOptions.CultureInvariant),
        PpMoreEn = new(@"^\s*(?:(?:ok(?:ay)?|and|but|please|pls|can\s+(?:you|we)|could\s+you|i\s+(?:want|would\s+like)\s+to)[,\s]+)*(?:plan|give|keep|put|schedule|set\s+aside|make|find|leave|add)\s+(?:me\s+|in\s+)?(?:some\s+|a\s+(?:bit|little)\s+)?(?:more|extra|enough|some)\s+time\s+(?:for|on|to\s+(?:do|write|finish|work\s+on))\s+(?<x>[^,.?!\n]{2,40}?)(?:\s+(?:please|pls))?\s*[?.!]*\s*$", Loose),
        PpMoreZh = new(@"^(?:好的?|那么?|请|帮我|能不能|可以|再|我想|我要|[，,\s])*(?:给|为)(?<x>[^，,。？?！!\n]{2,14}?)(?:多|再多)?(?:留|排|安排|空|划|放)(?:出)?(?:多)?(?:一?点儿?|一?些)?(?:时间)(?:吧|吗)?[。！!？?\s]*$", RegexOptions.CultureInvariant);

    /// <summary>What is said of the draft right after it was made. The times it uses come from the guidance in the AI notes and the page of the plan, and the program says so.</summary>
    private async Task<ChatReply?> OfThePlanDraftAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 80 || CurrentFrame is { Waiting: not "none" }) return null;
        // 「给实验三报告多排点时间」, "can you plan more time for the lab report"
        if ((english ? PpMoreEn : PpMoreZh).Match(message) is { Success: true } more && !SaysDay(message) && await SaidThingAsync(more.Groups["x"].Value, ct).ConfigureAwait(false) is [{ Task: true } work])
            return Listed(message, FrameMessages.T285(work.Line, PlannerTools.SplitPlace(work.Title).Title.Trim()), [work.Line]);

        if (await KeepTimeAsync(message, english, ct).ConfigureAwait(false) is { } keeps) return keeps;
        if (_turnNo - _planMadeAt is not (>= 1 and <= 5) || PendingStudyPlan() is null) return null;
        // another thing was talked of since
        if (_listedTurn > _planMadeAt || _lastMade is var (_, put) && put > _planMadeAt || _lastAtOnce?.Turn > _planMadeAt) return null;
        var said = message.Trim(' ', '.', '。', '!', '！', '?', '？');
        if ((english ? PpTimesEn : PpTimesZh).IsMatch(message)) return FrameReply(PlanSentences.TimeAsks([said]));
        if ((english ? PwEachEn : PwEachZh).IsMatch(message)) return FrameReply(PlanSentences.TimeAsks([said]));   // 「每天晚上八点到九点吧」
        if ((english ? PwSkipEn : PwSkipZh).Match(message) is { Success: true } skip && (!skip.Groups["d"].Success || SaysDay(skip.Groups["d"].Value) || Holidays.DayOf(skip.Groups["d"].Value.Trim(), FrameClock().Date) is not null || Regex.IsMatch(skip.Groups["d"].Value, "跨年", Loose))) return FrameReply(PlanSentences.TimeAsks([said]));
        if ((english ? PpOkEn : PpOkZh).IsMatch(message)) return FrameReply(FrameMessages.T283Plan());
        var (total, blocks, why, outOf) = ((english ? PpTotalEn : PpTotalZh).IsMatch(message), (english ? PpBlocksEn : PpBlocksZh).Match(message), (english ? PpWhyEn : PpWhyZh).IsMatch(message), (english ? PpOutEn : PpOutZh).Match(message));
        if (!total && !blocks.Success && !why && !outOf.Success) return null;
        if (await ReviewStudyPlanAsync(DateTime.Now, ct).ConfigureAwait(false) is not { } review || review.Live.OrderBy(b => b.Block.Date).ThenBy(b => b.Block.Start).ToList() is not { Count: > 0 } live) return null;
        string Line(ReviewedBlock b) => FrameMessages.DayLine(b.Block.Date.ToDateTime(TimeOnly.MinValue), b.Block.Start.ToString(@"hh\:mm", CultureInfo.InvariantCulture), b.Block.End.ToString(@"hh\:mm", CultureInfo.InvariantCulture), b.Block.Title);
        if (total) return FrameReply(FrameMessages.T288Total(live.Count, Minutes(live)));
        if (blocks.Success)
        {
            var which = blocks.Groups["w"].Value.ToLowerInvariant();
            var told = which is "last" or "最后" ? live.TakeLast(1) : which.Length > 0 && which != "when" ? live.Take(1) : live.Take(12);
            return FrameReply(FrameMessages.T288(told.Select(Line).ToList()));
        }

        if (why) return FrameReply(FrameMessages.T288Why(review.Work.Where(w => live.Any(b => b.Block.TaskId == w.Task.Id)).Select(w => $"{FrameMessages.Shown(w.Task.Title)} ({FrameMessages.Day(w.Day.ToDateTime(TimeOnly.MinValue))})").Distinct().ToList()));
        var x = Regex.Replace(outOf.Groups["x"].Value.Trim(), @"^(?:the|my)\s+", string.Empty, Loose);
        var of = NxItself.IsMatch(x) ? null : live.Select(b => b.Block.Title).Distinct().ToList() is var titles ? OneCalled(x, titles) ?? LooselyCalled(x, titles) ?? titles.FirstOrDefault(t => ShortFor(x, t)) : null;
        return NxItself.IsMatch(x) || of is not null ? FrameReply(FrameMessages.T288Out(of)) : null;
    }

    // time to be kept for a thing ---------------------------------------------------------------------------------------------------------------------------------------------------------

    private const string PpLongEn = @"(?:an?|one|two|three|four|five|six|half\s+an|\d{1,2}(?:\.5)?)\s+(?:and\s+a\s+half\s+)?(?:hours?|hrs?|minutes?|mins?)";

    private static readonly Regex
        PpKeepEn = new(NxLeadEn + @"(?:(?:i\s+(?:need|want|have|would\s+like)(?:\s+to)?|(?:can|could)\s+(?:you|we)|let['’]?s|please)\s+)*(?:(?<v>put|keep|block(?:\s+out)?|reserve|set\s+aside|save|leave|book|allocate|spend|add|schedule|plan|find|give|get)\s+)?(?:me\s+|in\s+)?(?<n>" + PpLongEn + @")\s+(?:for|on|of|to\s+(?:do|finish|write|work\s+on|study\s+for))\s+(?<x>[^,.?!\n]{3,40}?)(?<c>\s+(?:in|into|to|on)\s+(?:my|the)\s+(?:calendar|schedule))?(?:\s+(?:before|by)\s+(?:the\s+)?[^,.?!\n]{3,24}?|\s+(?:this|next)\s+week(?:end)?)?(?:\s+(?:please|pls))?\s*[.!]*\s*$"
            + "|" + NxLeadEn + @"(?<v>add|put|schedule|plan)\s+(?<x>[^,.?!\n]{3,40}?)(?<c>\s+(?:in|into|to|on)\s+(?:my|the)\s+(?:calendar|schedule))?\s+for\s+(?<n>" + PpLongEn + @")(?<c>\s+(?:in|into|to|on)\s+(?:my|the)\s+(?:calendar|schedule))?\s*[.!]*\s*$", Loose),
        PpKeepZh = new(@"^(?:那么?|好的?|请|帮我|给我|麻烦你?|我们?先|先|[，,\s])*(?:(?:在)?[^，,。？?！!\n]{1,10}?(?:之前|以前|前)[，,]?|(?:这|下)?(?:个)?周末[，,]?|这周|下周)?(?:我)?(?:要|想|得|需要|打算|准备)*(?:(?:留|空|抽|花|用|腾)(?:出)?(?<n>" + NxLongZh + @")(?:的时间)?(?:来|去)?(?<do>写|做|弄|准备|复习|看|搞|给|读|练|背|学|打|跑|洗|买|收拾|整理|健|运|休)(?<x>[^，,。？?！!\n]{1,14}?)|(?:给|为)(?<x>[^，,。？?！!\n留]{2,14}?)(?:留|空|抽|腾|安排|排)(?:出)?(?<n>" + NxLongZh + @")(?:的时间)?)(?:吧|用)?[。！!\s]*$", RegexOptions.CultureInvariant);

    /// <summary>"I need 3 hours for the lab report before Wednesday", 「周末留两个小时写实验报告」: how long is known, and the day is asked.</summary>
    private async Task<ChatReply?> KeepTimeAsync(string message, bool english, CancellationToken ct)
    {
        if ((english ? PpKeepEn : PpKeepZh).Match(message) is not { Success: true } m || _changeWhen is not null || _changeAsk is not null) return null;
        var (x, minutes) = (Regex.Replace(m.Groups["x"].Value.Trim(), @"^(?:the|my|our)\s+", string.Empty, Loose), RelativeDates.LongIn(m.Groups["n"].Value));
        var doing = m.Groups["do"].Value;
        if (minutes is < 5 or > 720 || doing.Length + x.Length < 2 || SaysDay(x) || HourSaid.IsMatch(x) || BareHourIn(x) is not null || NxItself.IsMatch(x) || MaNoThing.IsMatch(x)) return null;
        // a day of its own is read by the rules for whole entries; one behind "before" is only the last day for it
        var before = Regex.Match(message, english ? @"\s(?:before|by)\s[^,.?!\n]+$" : "^[^，,。]{1,12}?(?:之前|以前|前)", Loose);
        var rest = before.Success ? message.Remove(before.Index, before.Length) : message;
        if (SaysDay(rest) || HourSaid.IsMatch(rest.Replace(m.Groups["n"].Value, " ", StringComparison.Ordinal))) return null;
        var there = await SaidThingAsync(x, ct).ConfigureAwait(false);
        if (there.Select(t => PlannerTools.SplitPlace(t.Title).Title.Trim()).Distinct(StringComparer.Ordinal).ToList() is not [var name])
        {
            // 「先给期中留两个小时」: a test or a piece of work of the course plan that stands in no calendar
            if (there.Count == 0 && doing.Length == 0 && x.Length <= 24 && PlanTable.IsCourseWork(x))
            {
                var study = NewFrame("typed", message);
                (study.Title, study.Takes) = (english ? "revise for the " + x : "复习" + x, minutes);
                return Wait(study, "date", FrameMessages.T1(study.Title));
            }

            // a thing that is nowhere yet needs a word that puts it down; 「留一个小时看书」: what is done is the name
            if (there.Count > 0 || !(doing.Length > 0 && doing != "给" && Regex.IsMatch(message, "留|空|抽|腾") || m.Groups["c"].Success || Regex.IsMatch(m.Groups["v"].Value, @"^(?:block|reserve|set|schedule|book|allocate)", Loose))) return null;
            name = doing + x;
        }

        var f = NewFrame("typed", message);
        (f.Title, f.Takes) = (name, minutes);
        return Wait(f, "date", FrameMessages.T1(name));
    }

    // words that are put into plain ones before anything else reads them -----------------------------------------------------------------------------------------------------------------

    private const string PpHourZh = @"(?:1[0-2]|[1-9]|十[一二]?|[一二两三四五六七八九])";

    private static readonly Regex
        // 「差五分三点」, 「五点差一刻」
        PpToHourZh = new(@"差\s*(?<m>一刻|两分|五分|十分|十五分|二十分|\d{1,2}\s*分)钟?\s*(?<h>" + PpHourZh + @")\s*点(?!半|\d|[一二三四五]?十)|(?<h>" + PpHourZh + @")\s*点\s*差\s*(?<m>一刻|两分|五分|十分|十五分|二十分|\d{1,2}\s*分)钟?", RegexOptions.CultureInvariant),
        PpNightEnd = new(@"(?<=(?:点|点半|点钟|[:：]\d\d)\s*(?:一直)?(?:到|至|-|~)\s*)(?:半夜|午夜|夜里|凌晨|深夜)(?:\s*(?:十二|12|零|0)\s*点)?(?!\s*(?:\d|[一二两三四五六七八九十]|点))|(?<=(?:点|点半|点钟|[:：]\d\d)\s*(?:一直)?(?:到|至|-|~)\s*)(?:零点|0点|午夜|(?:24|二十四)\s*点|24[:：]00)", RegexOptions.CultureInvariant),
        PpHourSpan = new(@"(?<=(?:早上|上午|中午|下午|傍晚|晚上|[今明]早|[今明]晚)\s*)(?<a>1[0-2]|[1-9])\s*[-–~]\s*(?<b>1[0-2]|[1-9])\s*点(?!半|\d)", RegexOptions.CultureInvariant),
        PpDayAbbr = new(@"\b(?<d>thurs?|tues|weds)\b|(?<=\b(?:on|to|by|until|till|this|next|before|from|for)\s+)(?<d>mon|tue|wed|thu|fri)\b|(?<=\b(?:on|to|by|until|till|this|next|before|from|for)\s+)(?<d>sat|sun)(?=\s*(?:$|[,.;:!?)]|(?:at|instead|please|pls|then|and|or|thanks|thx|too|also|now|ok|because|cos|if|with|i|im|we|my|the|there)\b))|\b(?<d>mon|tues?|weds?|thu(?:rs?)?|fri|sat|sun)(?=\s+(?:(?:at|from)\s+)?\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b|-|–|to\b|$|[,.!])|\s+(?:morning|afternoon|evening|night|noon)\b)", Loose),
        PpPraiseFirst = new(@"^\s*(?:great|perfect|nice|cool|awesome|lovely|brilliant|excellent)\s*[,.!]+\s*(?=\S)", Loose),
        PpThisTimeTold = new(@"\b(?:i|we|he|she|they|you|it|everyone)(?:['’](?:ll|m|re|s|d)|\s+(?:will|am|are|is|was|were|should|might|would|want|hope|can|could))\b|我(?:们)?(?:会|已经|应该|可能|大概|都|正|就)*(?:在|到|是|还)", Loose),
        PpWeekZh = new(@"(?<![一二三四五六七八九十\d])(?<a>[上下])一(?:个)?(?<w>周|星期|礼拜)(?![次一二三四五六日天])", RegexOptions.CultureInvariant),
        PpEveryIsEn = new(@"^(?<e>(?:every|each)\s+[^,\n]{3,40}?)\s*,?\s+(?:is|there['’]?s|there\s+is|i['’]?ve\s+got)\s+(?:an?\s+|the\s+|my\s+|our\s+)?(?<x>[a-z][^,.?!\n\d]{1,40}?)\s*[.!]*$", Loose),
        // 「那一点去吧」, 「一点吧」: one o'clock, when it is the whole answer
        PpOneAlone = new(@"^(?<a>(?:那么?|就|好的?|行|可以|嗯|还是|[，,\s])*(?:下午|中午)?)一点(?:钟)?(?<v>(?:去|来|见|开始|洗|剪|考|开|吃|打|学|看|出发|走)?(?:吧|就行|就好|好了|可以)+[。！!\s]*)$", RegexOptions.CultureInvariant),
        PpWeMeetEn = new(@"^\s*(?:we|i)\s+(?<v>meet|train|practi[cs]e|run|swim|jog|exercise|work\s+out|play\s+[a-z]+)\s+(?=(?:every|each)\b)", Loose),
        PpFortnightZh = new(@"^(?<a>[^\n]*?)[，,\s]*每(?:两|二|2)个?(?:周|星期|礼拜)(?:的)?(?:一次|一回)?(?<b>[^\n]*)$", RegexOptions.CultureInvariant),
        PpAWeekdayZh = new(@"(?<![每下上这一二两三\d])(?:周|星期|礼拜)[一二三四五六日天]", RegexOptions.CultureInvariant),
        PpLaterEndZh = new(@"(?<s>(?:早上|上午|中午|下午|傍晚|晚上)?\s*(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*点(?:半|\d{1,2}分?)?)(?<v>(?:(?![改挪换推移调延搬从到至点])[\u4e00-\u9fffA-Za-z]){2,10}?)[，,]?\s*(?:一直)?[上开打学看考睡玩写做忙待聊练弄]?(?:到|至)\s*(?<e>(?:早上|上午|中午|下午|傍晚|晚上)?\s*(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*点(?:半|\d{1,2}分?)?)\s*(?:结束|为止|散会|下课|左右)?(?=\s*(?:$|[，,。！!]))", RegexOptions.CultureInvariant),
        PpDaySpan = new(@"(?<=\b(?:(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?|today|tomorrow|tmr|tonight)\s+(?:at\s+|from\s+)?)(?<a>1[0-2]|[1-9])\s*[-–]\s*(?<b>1[0-2]|[1-9])(?=\s*(?:[,.!?]|$|(?:at|in|on|for|with|to)\b))", Loose),
        PpThisTimeEn = new(@"\b(?:(?:at|around|about|for)\s+)*this\s+time\s+(?<d>tomorrow|next\s+week|(?:on\s+)?(?:next\s+)?" + PpDayEnd + @")\b|\b(?<d>tomorrow|next\s+week)\s+(?:(?:at|around|about)\s+)*this\s+time\b", Loose),
        PpThisTimeZh = new(@"(?<d>明天|后天|大后天|(?:下|这)?个?(?:周|星期|礼拜)(?:[一二三四五六日天])?)(?:的)?(?:这个?时候|这会儿?|此时|现在这个(?:时候|时间|点))", RegexOptions.CultureInvariant),
        PpEveryEn = new(@"\b(?:every|each|weekly|(?:mon|tues|wednes|thurs|fri|satur|sun)days)\b", Loose),
        PpEveryZh = new(@"每个?(?:周|星期|礼拜|天|日|晚|早)|隔一?(?:周|天|日|个?星期|个?礼拜)|每(?:隔)?(?:两|二|三|\d)个?(?:天|周|星期)", RegexOptions.CultureInvariant),
        PpUntilEn = new(@"\s*,?\s*\b(?:(?:all\s+the\s+way\s+)?(?:until|till|til|through|up\s+to)\s+(?:the\s+)?(?:end\s+of\s+(?:the\s+)?(?:month|year|semester|term|" + PpMonth + @")|(?:finals?|exams?|semester\s+ends?|next\s+(?:month|year))|(?:\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?)?" + PpMonth + @"(?:\s+\d{1,2}(?:st|nd|rd|th)?)?)|for\s+(?:the\s+(?:next|rest\s+of\s+the|whole)\s+)?(?:(?:\d{1,2}|two|three|four|five|six|eight|ten|twelve|few)\s+(?:weeks|months|days)|semester|term|month|year))\b", Loose),
        PpUntilZh = new(@"[，,\s]*(?:一直|持续|直)?(?:到|至)(?:学期末|学期结束|期末|月底|年底|放假|考试|(?:1[0-2]|[1-9]|十[一二]?|[一二三四五六七八九])月(?:底|份|初|中旬?|\d{1,2}[日号])?|下个?月(?:底)?)(?:为止|结束)?(?!考)|[，,\s]*(?:一共|连续|连着|上|持续)?(?:上)?(?:\d{1,2}|[两二三四五六七八九十]{1,2})(?:周|个星期|个礼拜)(?!的|后|前|之|以|[一二三四五六日天])|[，,\s]*(?:整个?|这个?|本)学期(?:都)?", RegexOptions.CultureInvariant),
        PpOtherDayEn = new(@"\bevery\s+(?:other|second|two|2|third|three|3)\s+days?\b", Loose), PpOtherWeekEn = new(@"\bevery\s+(?:other|second|two|2)\s+(?<d>weeks?|" + PpDayEnd + @")\b", Loose),
        PpOtherDayZh = new(@"每?隔(?:一)?(?:天|日)|每(?:两|二|三|\d)(?:天|日)", RegexOptions.CultureInvariant), PpOtherWeekZh = new(@"(?:每?隔(?:一)?个?(?:周|星期|礼拜)|每(?:两|二)个?(?:周|星期|礼拜))的?(?<d>(?:周|星期|礼拜)?[一二三四五六日天])", RegexOptions.CultureInvariant),
        PpIDoEn = new(@"^(?<e>(?:every|each)\s+[^,\n]{3,40}?)\s*,?\s+(?:i|we)\s+(?:(?:have|go|do|get|attend)\s+(?:to\s+|an?\s+|the\s+|my\s+)*)?(?<x>(?![^,.?!\n]*\band\b)[a-z][^,.?!\n\d]{1,40}?)\s*[.!]*$", Loose);

    private static readonly Regex
        PpBeforeDayEn = new(@"(?<=\bbefore\s+)(?:this\s+|coming\s+)?(?<d>(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?)\b(?!\s+(?:morning|afternoon|evening|night|at|\d))", Loose),
        PpBeforeDayZh = new(@"(?<![上下])(?:这个?)?(?:周|星期|礼拜)(?<d>[一二三四五六日天])(?=(?:之|以)?前)", RegexOptions.CultureInvariant);

    private const string PpAnyDay = @"(?:mon|tues?|weds?|wednes|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?s?";

    private static readonly Regex
        PpDayRow = new(@"(?<![a-z])" + PpAnyDay + @"(?:(?:\s*[,/&]\s*(?:and\s+)?|\s+and\s+|\s+)" + PpAnyDay + @"(?![a-z])){1,5}", Loose),
        PpDayRowZh = new(@"(?<![一二三四五六日天\d第周初十点月号])(?:(?:周|星期|礼拜)(?<d>[一二三四五六日]{2,5})|(?<=^|就|每|排|在|，|,|\s)(?<d>[一二三四五六日]{3,5}))(?=(?:的)?(?:早上|上午|中午|下午|傍晚|晚上|早|晚)\s*(?:\d|[一二三四五六七八九十两])|(?:都|各|每))", RegexOptions.CultureInvariant);

    private static readonly Regex
        PpHeyFirst = new(@"^\W*(?:hey|hi|hello|yo|hiya|heya)(?:\s+there)?[,!.\s]+(?=(?:(?:can|could|would)\s+(?:you|u)\s+|pls\s+|please\s+|just\s+)*(?:add|put|set|move|push|make|delete|remove|cancel|remind|change|shift|note|write|rename|mark)\b)", Loose),
        PpWithShort = new(@"(?<=[a-z]\s)w/?\s+(?=(?!\d)[a-z])", Loose),
        PpDayThenHour = new(@"\b(?<d>tomorrow|tmrw|tmr|today|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\s+(?<h>1[0-2]|[1-9])(?=\s*(?:$|[,.;!?](?!\d)|(?:with|for|and|in|at)\b))", Loose),
        PpHalfHour = new(@"(?<on>\b(?:\d{1,2}(?:st|nd|rd|th)|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*(?:\s+\d{1,2})?|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\s*,\s*)(?:in\s+the\s+)?(?<p>morning|afternoon|evening|night)\s+(?:at\s+|around\s+|about\s+)?(?<h>\d{1,2}(?:[:.]\d{2})?)\b(?!\s*(?:am|pm|/|-|–|to\b|hours?|hrs?|people|min|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))", Loose),
        PpHalfComma = new(@"(?<h>[今明后]晚|[今明后]天(?:早上|上午|中午|下午|晚上)|[周星期礼拜][一二三四五六日天](?:早上|上午|中午|下午|晚上)|[日号](?:早上|上午|中午|下午|晚上))[，,]\s*(?=(?:[\d]{1,2}|[一二两三四五六七八九十]{1,3})(?:点|[:：]\d{2}))", RegexOptions.CultureInvariant),
        PpAboutHour = new(@"\b(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)\s*-?ish\b", Loose),
        PpStartEndEn = new(@"\bstart(?:s|ing)?\s+(?:at\s+|from\s+|around\s+|about\s+)?(?<a>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon)\s*(?:,|and|then|&)?\s*(?:it\s+)?(?:end(?:s|ing)?|finish(?:es|ing)?|till?|until|done)\s+(?:at\s+|around\s+|about\s+|by\s+)*(?<b>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|midnight|noon)\b", Loose),
        PpStartEndZh = new(@"(?<a>(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:点(?:半|\d{1,2}分?|[一二三四五]十五?分?)?|:\d{2}))开始[，,、\s]*(?:大概|差不多|估计|应该)?(?:到)?(?<b>(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:点(?:半|\d{1,2}分?|[一二三四五]十五?分?)?|:\d{2}))(?:左右)?(?:结束|完|下课|散)", RegexOptions.CultureInvariant),
        PpHourInHalf = new(@"\b(?<h>\d{1,2}(?:[:.]\d{2})?)\s+(?:o['’]?clock\s+)?(?:in\s+the\s+(?<p>morning|afternoon|evening)|at\s+(?<p>night))\b", Loose),
        PpHalfLike = new(@"(?<b>\b(?:to|in|on|for)\s+)(?:the\s+)?(?<p>morning|afternoon|evening|night)\s*,\s*(?:like|say|maybe|around|about|at|so)\s+(?<h>\d{1,2}(?:[:.]\d{2})?)\b(?!\s*(?:am|pm|hours?|hrs?|people|min))", Loose);
    private static readonly Dictionary<string, string> Apostrophes = new()
    {
        ["im"] = "i'm", ["ive"] = "i've", ["dont"] = "don't", ["doesnt"] = "doesn't", ["didnt"] = "didn't", ["cant"] = "can't", ["couldnt"] = "couldn't", ["wouldnt"] = "wouldn't", ["shouldnt"] = "shouldn't", ["wont"] = "won't", ["isnt"] = "isn't", ["arent"] = "aren't",
        ["wasnt"] = "wasn't", ["werent"] = "weren't", ["havent"] = "haven't", ["hasnt"] = "hasn't", ["thats"] = "that's", ["theres"] = "there's", ["theyre"] = "they're", ["youre"] = "you're", ["whos"] = "who's", ["wheres"] = "where's", ["whens"] = "when's", ["hows"] = "how's",
    };

    private static readonly Regex
        PpNoApostrophe = new(@"\b(?:im|ive|dont|doesnt|didnt|cant|couldnt|wouldnt|shouldnt|wont|isnt|arent|wasnt|werent|havent|hasnt|thats|theres|theyre|youre|whos|wheres|whens|hows)\b", Loose),
        PpMay = new(@"\bmay(?=\s+(?:[1-9]|[12]\d|3[01])(?:st|nd|rd|th)?\b(?!\s*(?:%|people|of\b|more|hours?|days?|minutes?|pages?)))", Loose),
        PpMayBehind = new(@"\b(?<d>(?:[1-9]|[12]\d|3[01])(?:st|nd|rd|th)?)\s+may\b(?!\s+(?:be|not|have|need|also|i|we|you|work|come)\b)", Loose),
        PpDotSpan = new(@"(?<![\d.$])(?<h>1\d|2[0-3]|[1-9])\.(?<m>[0-5]\d)(?=\s*(?:to|-|–|till?|until)\s*\d{1,2}(?:[:.][0-5]\d)?\b(?!\s*(?:%|marks?|km|kg)))|(?<=(?<![\d.$])(?:1\d|2[0-3]|[1-9])(?::\d{2})?\s*(?:to|-|–|till?|until)\s*)(?<h>1\d|2[0-3]|[1-9])\.(?<m>[0-5]\d)(?!\d|\s*(?:%|marks?|km|kg|rm|ringgit|dollars?|usd|bucks))", Loose),
        PpSpanZh = new(@"(?<=[\d一二两三四五六七八九十]点(?:半|钟|[\d一二三四五六七八九十]{1,3}分?)?|\d[:：]\d{2})\s*至\s*(?=(?:早上|上午|中午|下午|傍晚|晚上)?[\d一二两三四五六七八九十])", RegexOptions.CultureInvariant),
        PpWithAny = new(@"\b(?<v>clash(?:es)?|conflicts?|overlaps?)\s+(?=(?:anything|something|any\s+other)\b)", Loose),
        PpTimeIs = new(@"(?<=[,;]\s*|^)(?:the\s+)?time(?:\s+is|\s*[:=])?\s+(?=\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?\s*(?:[,;.]|$))", Loose),
        PpDateIs = new(@"(?<=[,;]\s*|^)(?:the\s+)?date(?:\s+is|\s*[:=])?\s+(?:the\s+)?(?=\d{1,2}(?:st|nd|rd|th)\b)", Loose),
        PpDayNext = new(@"\b(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)\s+next\b(?!\s+(?:week|month|to))", Loose),
        PpRoomAhead = new(@"\b(?:place|room|venue|location|lab|hall|building|block)\b[^.!?\n]{0,60}$", Loose),
        PpDotHour = new(@"(?<=\b(?:at|to|till?|until|from|by|around|about|before|after|for|@)\s+|\b(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*\s+|\b\d{1,2}(?:st|nd|rd|th)\s+|\b(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?\s+|\b(?:tomorrow|today|tonight|tmrw?|morning|afternoon|evening)\s+)(?<h>1\d|2[0-3]|[1-9])\.(?<m>[0-5]\d)(?![\d%]|\s*(?:%|marks?|rm|hours?|hrs?|km|kg|points?|dollars?))", Loose),
        PpShortHours = new(@"(?<![\w.:])(?<n>\d{1,2}(?:\.5)?)\s?h\b(?!\s*\d)", Loose),
        PpTillHalf = new(@"(?<![\d:.])(?<!\b(?:from|between)\s+)\b(?<a>\d{1,2}(?:[:.][0-5]\d)?(?:\s*[ap]\.?m)?)\s*(?:till?|until)\s*(?<b>\d{1,2}(?:[:.][0-5]\d)?)\s*(?<p>[ap]\.?m)\b", Loose),
        PpActually = new(@"\bact(?:ally|aully|ualy|uallly|ully|aly|ly)\b", Loose),
        PpIsNot = new(@"^(?:(?:i\s+(?:got|had|wrote|put|said|told\s+you)\s+(?:it|that)\s+wrong|sorry|oh|wait|no|oops|my\s+(?:bad|mistake)|correction|actually|hey|so)[,.:;\s]+)*(?<x>[^,;?]{3,40}?)\s+(?:is|starts|begins)\s+(?:at\s+)?(?<h>\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m)?)\s*,?\s*(?:and\s+)?not\s+(?:at\s+)?\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m)?\s*[.!]*$", Loose),
        PpNotHour = new(@"\s*[,;]?\s*(?:and\s+|so\s+)?\bnot\s+(?:at\s+)?\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m)?(?:\s+anymore)?\s*[.!]*$", Loose),
        PpNotHourZh = new(@"[，,；;]\s*(?:而)?不是(?:上午|下午|早上|晚上|中午|傍晚)?(?:\d{1,2}[:：][0-5]\d|(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|\d{1,2}分?)?)(?:了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        PpBlankZh = new(@"(?<=[了吧上好])\s+(?=[\u4e00-\u9fff]{2})|(?<=[\u4e00-\u9fff])\s+(?=(?:再|那|还有|后面|然后|另外|顺便|帮我|接下来|接着|看看)[\u4e00-\u9fff])", RegexOptions.CultureInvariant),
        PpPutDownZh = new(@"(?<=[\u4e00-\u9fff]{3})(?:帮我)?记(?:一下|下来|上|下|着)(?=\s*(?:[，,。！!]|$))", RegexOptions.CultureInvariant),
        PpNoon = new(@"(?<=\b(?:to|till?|until|it|by|around|about|for)\s+)noon\b", Loose),
        PpMoveIt = new(@"(?<=^|[,;.!]\s*|\b(?:so|then|and|can\s+(?:we|you)|could\s+(?:we|you)|let['’]?s|please|pls|just|ok(?:ay)?)\s+)(?<v>push|move|shift|change|switch|bump)\s+to\s+(?=(?:about\s+)?\d|noon\b|(?:next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|next\s+week)", Loose),
        PpItUntil = new(@"\b(?<q>how\s+(?:long|many\s+(?:days|weeks|hours)))\s+is\s+it\s+(?:until|till|to|before)\s+", Loose),
        PpHalfEn = new(@"\bhalf\s+(?<n>\d{1,2})\b(?!\s*(?:hours?|hrs?|minutes?|mins?|of|%|[:.]\d))", Loose),
        PpAboutHourEn = new(@"\b(?<w>till?|until|to|from|at|by)\s+(?:about|around|roughly|maybe|like)\s+(?=\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?\b(?!\s*(?:hours?|hrs?|minutes?|mins?|people|days?)))", Loose),
        PpHalfThenSpan = new(@"\b(?<p>morning|afternoon|evening|night)\s*,\s*(?=\d{1,2}(?:[:.]\d{2})?\s*(?:to|till?|until|-|–)\s*\d)", Loose),
        PpGotSet = new(@"\s+(?:(?:got|gets?|is|was|are|were|has\s+been|have\s+been)\s+)(?:set|scheduled|fixed|planned|arranged)\s+(?:for|on|at)\s+(?:(?<w>on|at)\s+)?(?=(?:the\s+)?(?:\d{1,2}(?:st|nd|rd|th)|mon|tue|wed|thu|fri|sat|sun|next|tomorrow))", Loose),
        PpDaySuits = new(@"\b(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)|tomorrow)\s+(?:sounds|looks|works|is|seems)\s+(?:good|great|fine|ok(?:ay)?|perfect|best|nice)(?:\s+(?:for|to)\s+me)?\s*(?:,|\.|so|then|:)\s*(?=\S{3})", Loose),
        PpThenEn = new(@"(?<=\b[a-z]{2,}\s+[a-z]{2,})\s+then\s*,\s*(?=(?:at\s+|from\s+)?\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]m\b|to\b|till?\b|until\b|[-–]))", Loose),
        PpHalfBeforeEn = new(@"(?<a>\b[^,.?!]{3,60}?\b(?<p>morning|afternoon|evening|night)\b[^,.?!\d]{0,20}),\s*(?<v>[a-z][a-z ]{1,24}\s)?(?:at|around|about|by)\s+(?<h>\d{1,2}(?:[:.]\d{2})?)\b(?!\s*(?:am|pm|a\.m|p\.m|[:.]\d|hours?|people))", Loose);

    private static readonly Regex
        PpDayHourZh = new(@"(?<d>(?:周|星期|礼拜)[一二三四五六日天])(?=(?:十[一二]?|[一二两三四五六七八九])(?:点(?!儿)|[:：]))", RegexOptions.CultureInvariant),
        PpLongZh = new(@"(?<![一二三四五六七八九十百第点])(?<n>[二三四五六]十[一二三四五六七八九]?|十[一二三四五六七八九])(?=分钟)", RegexOptions.CultureInvariant),
        PpHalfBeforeZh = new(@"(?<a>(?<p>早上|上午|下午|傍晚|晚上)(?![^，,]*(?:有事|没空|不行|不在|没时间|有课|上课|来不及|去不了))(?:我|想|要|得|早点|去|有|先)[^，,。！!？?\d]{1,12})[，,]\s*(?<h>(?:大概|大约|差不多)?(?:十[一二]?|[一二两三四五六七八九]|\d{1,2})(?:点(?!儿)|[:：]\d{2}))", RegexOptions.CultureInvariant);
    private static readonly Regex PpHalfFirst = new(@"\b(?<p>morning|afternoon|evening|night)\s+(?<h>\d{1,2})(?![\d:./-]|\s*(?:–|(?:to|till?|until)\s+\d)|\s*(?:a\.?m|p\.?m|th|st|nd|rd|hours?|hrs?|min|people|of\s|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec|\w*\s*(?:days?|weeks?|times?|pages?))\b)", Loose);

    /// <summary>Ways of saying an hour, an end or a repeat that the reading of dates does not know, in the words it does: 「差五分三点」 is 2:55, 「到半夜」 is until twelve at night, "this time tomorrow" has the hour of now, and how long a weekly thing goes on is no part of its name.</summary>
    /// <summary>"quick one: …", "… thanks :)", 「那个，……谢谢」: what says nothing of the thing, in front and behind.</summary>
    private static readonly Regex
        PpWriteNext = new(@"(?<=[记写])下下(?=个?(?:周|礼拜|星期))", RegexOptions.CultureInvariant),   // 「顺便记下下礼拜二和小林唱K」
        PpFillers = new(@"^(?:呃|嗯|额|那个|就是|[，,…\s])*(?:呃|嗯|额|那个|就是)(?=[，,…\s]*(?:帮|加|记|把|安排|明|后|下|周|星期|礼拜|今))|(?<=^[^，,。]{0,6}(?:帮我|请|麻烦你?))(?:那个|呃|嗯|额|就是)+(?=加|记|把|安排)", RegexOptions.CultureInvariant);

    internal static string Undecorated(string message)
    {
        var said = PpCalledZh.Replace(PpTalkEn.Replace(PpTalkZh.Replace(message, string.Empty), string.Empty), string.Empty);
        if (said.Trim().Length < 4) said = message;
        said = PpManyMarks.Replace(said, "$1");   // 「行不行??」 was two questions
        said = PpWriteNext.Replace(said, "下");
        said = PpFillers.Replace(said, string.Empty);
        if (PpLead.Match(said) is { Success: true } lead && said[lead.Length..].Trim() is { Length: > 3 } rest) said = rest;
        if (PpTail.Match(said) is { Success: true, Index: > 4 } tail) said = said[..tail.Index].TrimEnd(' ', ',', '，');
        return said;
    }

    private static readonly Regex SaysWhenZh = new(@"[周星期礼拜][一二三四五六日天]|今天|明天|后天|今晚|明晚|\d[日号月点]|[一二两三四五六七八九十]点", RegexOptions.CultureInvariant);

    private static readonly Regex
        PpOnThisWeek = new(@"\bwhat(?:['’]?s|\s+is)\s+on\s+(?=this\s+(?:week|month)\b)", Loose),
        PpAsksFreeEn = new(@"\banywhere\b|\b(?:can|could|may)\s+i\s+(?:meet|see|go|come|fit|squeeze|still\s+go)\b|\b(?:free|busy|available|gaps?)\b|\b(?:do\s+i\s+have|have\s+i\s+got|i\s+have\s+got|what(?:['’]?s|\s+is)\s+on)\b|\b(?:any\s*thing|something)\s+(?:on|after|before|planned|at|from|this|next|tomorrow|today|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b|\bwhat\s+(?:do|have)\s+i\s+(?:have|got)\b", Loose),
        PpNoonBeforeZh = new("中午(?:之前|以前|前)(?=[^，,。]*(?:有空|有事|有课|空吗|忙|安排|什么|啥|有没有))", RegexOptions.CultureInvariant),
        PpHalfAnyEn = new(@"\b(?:morning|afternoon|evening|night|noon|tonight|midday|breakfast|early|dawn)\b|\d\s*[ap]\.?m\b", Loose),
        PpFreeHourEn = new(@"\b(?<w>after|from|before|until|till|by|at|around)\s+(?<h>[1-8])(?::[0-5]\d)?(?:\s*o['’]?\s*clock)?(?=\s*(?:$|[?.,!]|(?:on|this|next|tomorrow|today|then|onwards?|the\s+\d{1,2}(?:st|nd|rd|th)|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b))", Loose),
        PpAsksFreeZh = new("(?:有空|空吗|没空|空不空|空着|有事|没事|有(?:什么|啥|没有)|还有|安排|闲|得空|忙).{0,8}?(?:[吗么呢？?]|没有|没|吧)?$|(?:什么|啥)(?:事|安排|活动)", RegexOptions.CultureInvariant),
        PpHalfAnyZh = new("上午|早上|早晨|清晨|凌晨|中午|下午|傍晚|晚上|今晚|明晚|夜里|晚间|早", RegexOptions.CultureInvariant),
        PpFreeHourZh = new("(?<![\\d第几一二两三四五六七八九十])(?<h>[1-8]|[一二两三四五六七八])点(?:半|一刻|三刻|钟|整)?(?<w>以后|之后|过后|后|以前|之前|前)(?!天)", RegexOptions.CultureInvariant),
        PpManyMarks = new(@"([?？!！])\s*[?？!！]+", RegexOptions.CultureInvariant),
        // 「今天真是够了。对了明天下午四点家长会」, "what a day. anyway, dentist on the 4th at 9 am"
        PpTalkZh = new(@"^(?![^。！!~～]*(?:[周星期礼拜][一二三四五六日天]|明天|后天|\d|[点会课考]))[^。！!~～？?]{2,16}[。！!~～]+\s*(?:对了|话说|那个|哦对?|顺便)[，,\s]*(?=\S{4})", RegexOptions.CultureInvariant),
        PpTalkEn = new(@"^(?=[^.!]{4,40}[.!])(?:what\s+an?\b|(?:i\s+am|i['’]?m|im)\s+(?:so\s+|really\s+)?(?:tired|done|exhausted|stressed|bored|hungry|late|sick)\b|such\s+an?\b|(?:long|crazy|busy|rough)\s+day\b|ugh\b|omg\b|phew\b)[^.!\d]{0,36}[.!]+\s*(?:(?:so\s+)?anyways?|btw|by\s+the\s+way|oh\s+and|so|ok(?:ay)?)?[,\s]*(?=\S{3})", Loose),
        PpCalledZh = new(@"^(?:他们|她|他|那边|对方|店里|客服|工作人员|有人|[，,\s])*(?:刚才|刚刚?)?(?:来电话?|打电话(?:过?来)?|打来电话|来消息|发(?:来)?(?:消息|短信)|通知)(?:过来|来)?(?:了)?[，,]?说(?=.{4})", RegexOptions.CultureInvariant),
        // "wednesday 6 until 7", "for three hours starting 12", "what im up to next fri", "barbecue. 2h. this monday 6:15 pm"
        PpDayTillEn = new(@"(?<=\b(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|mon|tue|wed|thu|fri|sat|sun|tomorrow|today|\d(?:st|nd|rd|th))\s+)(?<a>\d{1,2}(?:[:.]\d{2})?)\s*(?:until|till?)\s*(?<b>\d{1,2}(?:[:.]\d{2})?)\b(?!\s*(?:st|nd|rd|th|/))", Loose),
        PpStartingEn = new(@"\b(?:starting|beginning)\s+(?:at\s+)?(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m)?)(?=\s*(?:$|[,.;!]|on\b|this\b|next\b|tomorrow\b|today\b|every\b))", Loose),
        PpUpToEn = new(@"\b(?:(?:tell|show)\s+me\s+)?what\s+(?:i['’]?m|am\s+i|we['’]?re|are\s+we|i\s+am)\s+up\s+to\b(?=\s+(?:on\s+|next|this|tomorrow|today|tonight|mon|tue|wed|thu|fri|sat|sun|the))", Loose),
        PpLongAloneEn = new(@"^(?<x>[^\n]{3,60}?)\s*[.,;]\s*(?<n>\d(?:\.5)?)\s*(?:h|hrs?|hours?)\s*[.,;]\s*(?<w>[^\n]{3,40})$", Loose),
        PpLead = new(@"^\W*(?:(?:(?:quick|short|small)\s+(?:one|q|question|thing)|question|q|fyi|heads\s+up|calendar|hmm+)\s*[:\-,]\s*|(?:ok(?:ay)?[,\s]+)?(?:adulting|planning|admin)\s+time\s*:\s*|yo[,!\s]+(?=[a-z])|hmm+[,.\s]+(?=\S))+|^(?:(?:那个|对了|问一?下|请问一?下|请问|话说|哎呀|哎|诶|哦对?|嗯+|额|呃|嘿|喂|哈喽|你好|您好)[，,、。！!\s]+)+", Loose),
        PpTail = new(@"(?:[\s,.!]*(?:(?<=[\s,.!])(?:(?:just\s+)?to\s+be\s+(?:safe|sure|on\s+the\s+safe\s+side)|just\s+in\s+case|please|pls|plz|thanks(?:\s+(?:a\s+lot|so\s+much|in\s+advance))?|thank\s+(?:you|u)(?:\s+so\s+much)?|thx|tq|tysm|ty|cheers|lol|haha+|lah|btw)\b|:-?[)D]|;-?\)|\^_?\^|(?<=\s)xx?\b))+[\s.!~]*$|(?:[，,\s]*(?:(?:保险|稳妥|安全)起见|以防万一|谢谢(?:你|您|啦|了|哈)?|谢了|谢啦|多谢|麻烦(?:你|您)?(?:了|啦)|辛苦(?:了|啦)?|拜托(?:了|啦)?|哈哈+|嘿嘿+|呵呵+|\^_?\^))+[。！!～~\s]*$|(?<=[\u4e00-\u9fff\d：:]{4})(?:[哦哟噢喔]|哈(?!哈)|～+|~+)[。！!\s]*$", Loose);

    private static readonly string[] PpNths = "third fourth fifth sixth seventh eighth ninth tenth eleventh twelfth thirteenth fourteenth fifteenth sixteenth seventeenth eighteenth nineteenth twentieth".Split(' ')
        .Concat("first second third fourth fifth sixth seventh eighth ninth".Split(' ').Select(x => "twenty " + x)).Concat(["thirtieth", "thirty first"]).ToArray();

    /// <summary>A text to translate, to word anew or to write for somebody: "before Friday" in it stays as it is. Said on a Friday, the date of the next one had been put there, and the translation said "before January 8th" (01-01).</summary>
    private static bool PpKeepsWords(string said) => WorkNow.Parts(said) is { } given && WorkNow.NamesRewrite(given.Request) || PpToTranslate.IsMatch(said) || WorkNow.WantsText(said) || WorkNow.TextFor(said) is not null;

    private static readonly Regex PpToTranslate = new(@"^\W*(?:(?:请|麻烦|帮我|你|能不能|可以)\s*|(?:please|pls|can\s+you|could\s+you|tolong)\s+)*(?:翻译|翻成|translate\b|terjemah)|成(?:英文|英语|中文|汉语|华语|华文|马来文|马来语|国语)", Loose);

    internal static string PlainTimes(string message, DateTime now) => InARow(PlainTimesOf(HourBehind(Thirds(AsUsual(message, now), now)), now));

    private static readonly Regex
        // "that will be the tenth then", "push it to the twenty first"
        PpNth = new(@"(?<=\b(?:on|to|by|until|till|be|is|its|it['’]s|for|from)\s+the\s+)(?<n>third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|eleventh|twelfth|thirteenth|fourteenth|fifteenth|sixteenth|seventeenth|eighteenth|nineteenth|twentieth|twenty[-\s]first|twenty[-\s]second|twenty[-\s]third|twenty[-\s]fourth|twenty[-\s]fifth|twenty[-\s]sixth|twenty[-\s]seventh|twenty[-\s]eighth|twenty[-\s]ninth|thirtieth|thirty[-\s]first)\b(?=\s*(?:$|[,.!?;]|of\b|at\b|then\b|instead\b|now\b|please\b|pls\b|from\b|if\b|and\b|or\b))", Loose),
        // "is from 4pm till 5:30pm now": the end was lost in a change, where "to" was read (12-27)
        PpTillHour = new(@"(?<![\d:.\-/]|\b(?:room|rm|level|block|week|wk|chapter|ch|quiz|lab|test|lecture|unit|part|phase|group|section|assignment|hall|bus|gate|platform|no\.?|number)\s{0,2})(?<a>(?:1\d|2[0-3]|0?[1-9])(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\b\.?)?)\s*\b(?:till?|until)\s*(?<b>(?:1\d|2[0-3]|0?[1-9])(?:[:.][0-5]\d)?(?![\d:/]))(?!\s*(?:st|nd|rd|th|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)\b)", Loose),
        // "from 4 till half five", "half eight to half four": both hours in figures (the end was lost, 12-27)
        PpHalfSpan = new(@"(?<![\d:.\-/]|\bone\s|\band\s+a\s)\b(?<a>(?<ah>half\s+(?:past\s+)?)?(?:" + PpHourName + @")(?<am>[:.][0-5]\d)?)(?<t>\s*(?:-|–|\bto\b|\btill?\b|\buntil\b)\s*)(?<b>(?<bh>half\s+(?:past\s+)?)?(?:" + PpHourName + @")(?<bm>[:.][0-5]\d)?)(?![\d:.\-/]|[a-z]|\s*(?:min|hour|hr|h\b|day|week|month|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec|people|of\b|%|marks?|points?|pages?|chapters?))", Loose),
        PpMixedSpan = new(@"(?<![\d:.\-/])(?<b>1[0-2]|[1-9])(?<t>\s*(?:-|–|to|till?|until)\s*)(?<c>(?:1[0-2]|[1-9])[:.][0-5]\d)(?!\d)|(?<![\d:.\-/])(?<d>(?:1[0-2]|[1-9])[:.][0-5]\d)(?<t>\s*(?:-|–|to|till?|until)\s*)(?<e>1[0-2]|[1-9])(?![\d:.\-/]|\s*(?:min|hour|hr|h\b|day|week|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec|people|of\b))", Loose),
        PpFromTo = new(@"从(?=(?:下午|晚上|早上|上午|中午|凌晨)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|[二三四五]?十[一二三四五六七八九]?分?|\d{2}分?)?到(?:下午|晚上|早上|上午|中午|凌晨)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点)", RegexOptions.CultureInvariant),
        PpDoneTo = new(@"(?<a>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|[二三四五]?十[一二三四五六七八九]?分?|\d{2}分?)?)(?:一直)?(?<v>[写画弄练看学忙睡玩跑读背搞聊谈排录拍考站值守吃待呆干做打]{1,2}|复习|上课|上班|加班|开会|自习)(?<e>到(?:下午|晚上|早上|上午|中午|凌晨)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|[二三四五]?十[一二三四五六七八九]?分?|\d{2}分?)?)", RegexOptions.CultureInvariant),
        PpBell = new(@"(?<n>半|[一二两三四五六七八九十]{1,3}|\d{1,2})\s*个(?<h>半)?钟(?![头点表楼])", RegexOptions.CultureInvariant),
        PpBellHalf = new(@"(?<![\d一二两三四五六七八九十半])个半(?:钟(?![头点表楼])|(?<![有来约开弄搞睡排做占留练写看跑走坐聊]个半)小时)", RegexOptions.CultureInvariant),   // 「有个半小时的面试」 is half an hour
        PpWhenIs = new(@"几时(?!代)", RegexOptions.CultureInvariant),
        // 「记得提早一个小时提醒我出发」 moved the meeting an hour (12-27): the reminder is to come earlier, not the thing
        PpCallsMe = new(@"(?:那天|当天)?(?:提前|提早|早)\s*(?<n>[\d一二两三四五六七八九十半]+\s*个?\s*半?\s*(?:分钟|小时|钟头))(?:[^。！？，,；\n]{0,6}?)(?:提醒|通知|叫醒|叫|喊醒|喊|闹醒|吵醒)(?:一下|一声)?(?:我|咱)(?:一下|一声|起来|起床|起身|出发|出门|动身)?", RegexOptions.CultureInvariant),
        PpCallsMeEn = new(@"\b(?:call|wake|ping|buzz|nudge|alert|notify|poke|warn)\s+me(?:\s+up)?\s+(?<n>(?:about\s+|around\s+)?(?:an?|one|two|three|half\s+an|\d{1,3}(?:\.\d)?)\s*(?:and\s+a\s+half\s+)?(?:hours?|hrs?|minutes?|mins?))\s+(?:before(?:hand)?|earlier|early|ahead(?:\s+of\s+time)?|in\s+advance|prior)\b", Loose),
        PpBaiDay = new(@"(?<![礼朝崇参膜跪结祭])拜(?=[一二三四五六日](?!拜|把|下(?!午)))", RegexOptions.CultureInvariant),
        PpHalfOf = new(@"(?<=(?:\b(?:at|to|till|until|from|by|around|about|for|now|is|its|it['’]s|starts?|ends?|finish(?:es)?|then|actually|" + PpDayWord + @")|['’]s|^)[\s,]+|^)half\s+(?<h>one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|1[0-2]|[1-9])\b(?!\s*(?:hours?|hrs?|of|days?|dozen|marks?|points?|pages?|price|term|[-–/]))", Loose),
        // "tmrw 1230", "fri 1430", "at 930": four or three figures right behind the day, no year
        PpRun = new(@"(?<!\b\d{3,4}\s*(?:to|till|until)\s+)(?<=\b(?:at|to|till|until|from|by|around|about|tmrw|tmrow|tmw|" + PpDayWord + @")\s+(?:at\s+)?)(?!202[3-9]\b)(?<h>[7-9]|1\d|2[0-3]|[1-6](?=[0-5][05]\b))(?<m>[0-5][05])\b(?!\s*(?:[ap]\.?m\b|pages?|words?|marks?|points?|people|rm|ringgit|dollars?|[-–/:.]\d))", Loose),
        PpSharp = new(@"(?:\bat\s+)?(?<![\d:.])(?<h>1[0-2]|[1-9])(?<m>[:.][0-5]\d)?\s*(?<ap>[ap]\.?m\.?)?\s*(?:o['’]?\s?clock\s+)?(?:sharp|on\s+the\s+dot)\b", Loose),
        PpHalfHr = new(@"(?<!\bone\s+)\bhalf\s+(?:h|hr|hour)\b(?!\s*-?\s*long\b)|\bhalf-(?:hr|hour)\b(?=\s+(?:earlier|later|early|late|before|after|back|forward))", Loose);

    private const string PpDayWord = "mon(?:day)?|tue(?:s(?:day)?)?|wed(?:s|nesday)?|thu(?:rs?(?:day)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?|today|tomorrow|tmr|tonight";

    /// <summary>「提前半个钟」, 「几时开始」, 「拜三」, "at half four", "half hr earlier": the words of every day for what the rules know in other words (12-27).</summary>
    internal static string AsUsual(string message, DateTime now)
    {
        if (message.Length > 300) return message;
        message = RelativeDates.WeekendsSaid(message, now.Date);
        if (!message.Any(SearchTerms.IsCjk)) message = PpNth.Replace(message, m => Array.IndexOf(PpNths, Regex.Replace(m.Groups["n"].Value.ToLowerInvariant(), @"[-\s]+", " ")) + 3 is var n && n % 10 is 1 or 2 or 3 && n is not (11 or 12 or 13) ? n + (n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : "rd") : n + "th");
        // "30 min not an hour", 「开半小时，不是一小时」: how long it was is said as well, and only the new length counts (12-27)
        message = PpNotSoLong.Replace(message, m => m.Groups["a"].Success ? m.Groups["a"].Value : string.Empty);
        if (!message.Any(SearchTerms.IsCjk)) message = PpTillHour.Replace(message, m => m.Groups["a"].Value.TrimEnd() + " to " + m.Groups["b"].Value);
        if (!message.Any(SearchTerms.IsCjk)) message = PpHalfSpan.Replace(message, m => m.Groups["ah"].Success || m.Groups["bh"].Success ? PpInFigures(m.Groups["a"].Value) + m.Groups["t"].Value + PpInFigures(m.Groups["b"].Value) : m.Value);
        // "tomorrow 2-3:30", "to 1:30 to 5": both hours with their minutes (the first of them was lost, 12-27)
        if (!message.Any(SearchTerms.IsCjk)) message = PpMixedSpan.Replace(message, m => m.Groups["b"].Success ? $"{m.Groups["b"].Value}:00{m.Groups["t"].Value}{m.Groups["c"].Value}" : $"{m.Groups["d"].Value}{m.Groups["t"].Value}{m.Groups["e"].Value}:00");
        if (!message.Any(SearchTerms.IsCjk))
            return PpCallsMeEn.Replace(PpRun.Replace(PpHalfHr.Replace(PpHalfOf.Replace((WorkNow.WantsText(message) ? message : PpSharp.Replace(message, m => "at " + m.Groups["h"].Value + m.Groups["m"].Value + m.Groups["ap"].Value)), m => "half past " + m.Groups["h"].Value), "half an hour"), m => m.Groups["h"].Value + ":" + m.Groups["m"].Value).Replace("half an half an hour", "half an hour", StringComparison.OrdinalIgnoreCase), m => "remind me " + m.Groups["n"].Value + " before");
        // 「从五点半画到七点」, 「下午五点半写到七点」: from the one to the other (it was read as five to half past seven, 12-27)
        // 「从五点半到七点」 left 「从到」 in the name
        var said = PpFromTo.Replace(PpDoneTo.Replace(PpBell.Replace(message, m => m.Groups["n"].Value + "个" + m.Groups["h"].Value + "小时"), m => m.Groups["a"].Value + m.Groups["e"].Value + (m.Groups["v"].Value is "复习" or "上课" or "上班" or "加班" or "开会" or "自习" or "考试" ? m.Groups["v"].Value : string.Empty)), string.Empty);
        said = PpBellHalf.Replace(said, "一个半小时");
        said = PpCallsMe.Replace(said, m => LeadRequest.Match(m.Value) is { Success: true } known && known.Length == m.Length ? m.Value : "提前" + m.Groups["n"].Value + "提醒我");
        return PpDayHour.Replace(PpBaiDay.Replace(PpWhenIs.Replace(said, "什么时候"), "周"), " ");
    }

    private const string PpLenEn = @"(?:(?:an?|one|two|three|four|\d+(?:\.\d+)?)\s*(?:-\s*)?(?:hours?|hrs?|h|minutes?|mins?)(?:\s+and\s+a\s+half)?|half\s+an?\s+hour)", PpLenZh = @"(?:(?:半|[一两二三四五六]|\d+(?:\.\d+)?)个?半?(?:小时|钟头)|(?:\d+|[一二三四五十]{1,3})分钟)";

    private static readonly Regex PpNotSoLong = new(@"(?<a>\b" + PpLenEn + @")\s*,?\s+(?:not|instead\s+of|rather\s+than)\s+(?:just\s+|only\s+)?(?:" + PpLenEn + @"|(?:one|two|three|four|\d)(?=\s*[.!]*$))(?![a-z])|\bnot\s+" + PpLenEn + @"\s*(?:,|but)\s*(?:but\s+)?(?=(?:just\s+|only\s+)?" + PpLenEn + @")"
        + "|(?<a>" + PpLenZh + ")(?:就行|就够了?|吧|了)?\\s*[，,]?\\s*(?:而)?(?:不是|不用|别|不要)(?:开|搞|做|要)?" + PpLenZh + "(?:了|啊|那么久|这么久)?(?=[，,。！!\\s]|$)|(?:不是|不用)(?:开|搞|做|要)?" + PpLenZh + "(?:了)?\\s*[，,]\\s*(?:而?是|只要|就)?(?=" + PpLenZh + ")", Loose);

    private const string PpHourName = "one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|1[0-2]|[1-9]";

    // "half five" is 5:30, "four" 4:00, "4.15" stays
    private static string PpInFigures(string hour)
    {
        var half = Regex.IsMatch(hour, @"^half\b", Loose);
        var name = Regex.Replace(hour, @"^half\s+(?:past\s+)?", string.Empty, Loose).Trim().ToLowerInvariant();
        if (Regex.IsMatch(name, @"[:.]\d\d$")) return name;
        var at = Array.IndexOf(["one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"], name) + 1;
        return $"{(at > 0 ? at.ToString(CultureInfo.InvariantCulture) : name)}:{(half ? "30" : "00")}";
    }

    // 「礼拜六六点半」, 「周五十点」: where the day ends and the hour begins
    private static readonly Regex PpDayHour = new(@"(?<=(?:礼拜|星期|周)[一二三四五六])(?=(?:[一二两三四五六七八九]|十[一二]?)点)", RegexOptions.CultureInvariant);

    private static readonly Regex PpThird = new(@"(?:(?<next>下个?月)|(?<this>这个?月|本月)|(?<m>1[0-2]|[1-9]|十[一二]?|[一二三四五六七八九])月)的?(?<t>[上中下])旬", RegexOptions.CultureInvariant);

    /// <summary>「下个月上旬」: from the first to the tenth, written out (12-27).</summary>
    private static string Thirds(string message, DateTime now) => !message.Contains('旬', StringComparison.Ordinal) ? message : PpThird.Replace(message, m =>
    {
        var month = m.Groups["next"].Success ? now.AddMonths(1).Month : m.Groups["this"].Success ? now.Month : int.TryParse(m.Groups["m"].Value, out var n) ? n : SpokenTimes.NumberIn(m.Groups["m"].Value) ?? now.Month;
        var last = DateTime.DaysInMonth(month < now.Month ? now.Year + 1 : now.Year, month);
        var (from, to) = m.Groups["t"].Value switch { "上" => (1, 10), "中" => (11, 20), _ => (21, last) };
        return $"{month}月{from}号到{month}月{to}号";
    });

    private const string PpMon = "(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)";

    private static readonly Regex
        // "wednesday, 5pm to 8pm already", "thursday, 8:30 to 10:00 ill work on it": no part of the name, and the hour is not of a second thing
        PpAfterHourEn = new(@"(?<=\d(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?|\b(?:noon|midnight))[\s,.]+(?:already|for\s+sure|as\s+(?:usual|always)|i\s+(?:think|guess|believe)|(?:i|we)(?:['’]?(?:ll|m|re|d)|\s+(?:will|am|are|can|should|plan\s+to|want\s+to|have\s+to|need\s+to))?\s+(?:go(?:ing)?|be\s+there|attend(?:ing)?|join(?:ing)?|work(?:ing)?\s+on\s+(?:it|that)|do(?:ing)?\s+(?:it|that))(?:\s+(?:then|too))?)[\s.!~]*$", Loose),
        PpAfterHourZh = new(@"(?<=\d[:：]\d{2}|[点分半刻](?:钟)?)[，,\s]*(?:我(?:会|要|得|就)?(?:去|参加|到)(?:的|了|哦)?|已经定了|定了|定好了)[。！!\s]*$", RegexOptions.CultureInvariant),
        // "…, then welcome party 9", "parents' evening for january 28th 6"
        PpThenBare = new(@"(?<=\d.*,\s*(?:and\s+)?(?:then|followed\s+by)\s+[a-z][a-z' ]{2,30}\s)(?<h>1[0-2]|[1-9])(?=[\s.!]*$)", Loose),
        PpDateBare = new(@"(?<=\b(?:" + PpMon + @"[a-z]*\.?\s+\d{1,2}(?:st|nd|rd|th)?|\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?" + PpMon + @"[a-z]*)\s+)(?<h>1[0-2]|[1-9])(?=[\s.!]*$)", Loose),
        // 「明五点带猫看病，哦，是上午」, "dentist tomorrow at 5, morning that is"
        PpHalfBehindZh = new(@"^(?<a>[^\n]*?)(?<h>(?:[一二两三四五六七八九十]{1,3}|\d{1,2})点(?:半|一刻|三刻|\d{1,2}分?)?)(?<b>[^，,\n]*)[，,\s]+(?:(?:哦|啊|对了|嗯|是说|我是说|说的是)[，,\s]*)*(?:是|指)?(?<p>早上|上午|中午|下午|傍晚|晚上)(?:的|哦|啊|那个)?[。！!\s]*$", RegexOptions.CultureInvariant),
        PpHalfBehindEn = new(@"^(?<a>[^\n]*?\bat\s+)(?<h>1[0-2]|[1-9])(?<m>[:.][0-5]\d)?(?!\s*(?:[ap]\.?m|\d|[:.]\d))(?<b>[^,\n]*?)\s*,\s*(?:(?:oh|i\s+mean|that['’]?s|it['’]?s|meaning)[,\s]+)*(?:in\s+the\s+)?(?<p>morning|afternoon|evening)(?:\s+(?:that\s+is|i\s+mean))?[\s.!]*$", Loose),
        PpHalfWordZh = new("早|上午|中午|下午|傍晚|晚|凌晨", RegexOptions.CultureInvariant),
        // "add squash on tomorrow at 7", "is 50 the max i can lose in the final or what", 「爬山的备注写带水」 (12-27)
        PpOnTomorrow = new(@"(?<=^\W*(?:(?:please|pls|can\s+you|could\s+you|and|then)\s+)*(?:add|schedule|book)\s[^.?!]{2,60}\s)on\s+(?=(?:today|tomorrow|tonight|tmr\w?)\b)", Loose),
        PpOrWhat = new(@"\s+or\s+(?:what|something|sth|smth)\s*(?<q>\?*)\s*$", Loose),
        PpNoteZh = new(@"的备注写(?![：:，,上])", RegexOptions.CultureInvariant),
        PpColonAsked = new(@"(?<!\d)(?<h>[01]?\d|2[0-3])[:：](?<m>[0-5]\d)(?=[^，,。\d]{0,2}(?:行不行|行吗|可以吗|可不可以|好不好|好吗|成吗|合适吗|方便吗)[？?\s]*$)", RegexOptions.CultureInvariant),
        PpTomorrowZh = new(@"(?<![\u4e00-\u9fff])明(?=(?:[一二两三四五六七八九十]{1,3}|\d{1,2})点)", RegexOptions.CultureInvariant),
        PpFineZh = new(@"(?<=[\u4e00-\u9fff])(?:行|好|成|可以)吧[。！!\s]*$", RegexOptions.CultureInvariant),
        PpPriorEn = new(@"\b(?:the|a)\s+day\s+prior(?:\s+to)?\b", Loose), PpPriorToEn = new(@"\bprior\s+to\b", Loose), PpBeforehand = new(@"(?<=\b(?:minutes?|mins?|hours?|hrs?|days?)\s+)beforehand\b", Loose);

    /// <summary>What stands behind an hour and says nothing more, and an hour whose word or half of the day comes late (12-26, the reworded sentences).</summary>
    private static string HourBehind(string message)
    {
        if (message.Length > 160 || message.Contains('\n')) return message;
        if (!message.Any(SearchTerms.IsCjk))
        {
            message = PpOnTomorrow.Replace(PpOrWhat.Replace(message, "${q}"), string.Empty);
            message = PpBeforehand.Replace(PpPriorToEn.Replace(PpPriorEn.Replace(message, "the day before"), "before"), "before");
            message = PpDateBare.Replace(PpThenBare.Replace(PpAfterHourEn.Replace(message, string.Empty), "at ${h}"), "at ${h}");
            message = PpHourToDo.Replace(message, "${h}:00");   // "remind me tomorrow at 10 to start": ten o'clock, and no "ten to"
            return PpHalfBehindEn.Match(message) is { Success: true } late ? $"{late.Groups["a"].Value}{late.Groups["h"].Value}{late.Groups["m"].Value} {(late.Groups["p"].Value.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? "am" : "pm")}{late.Groups["b"].Value}" : message;
        }

        message = PpNoteZh.Replace(PpTomorrowZh.Replace(message, "明天"), "的备注写：");
        message = PpColonAsked.Replace(message, m => m.Groups["m"].Value is "00" ? m.Groups["h"].Value + "点" : $"{m.Groups["h"].Value}点{m.Groups["m"].Value}分");   // 「改到16:30行吗」
        message = PpAfterHourZh.Replace(message, string.Empty) is { Length: > 5 } cut ? cut : message;
        if (PpHalfBehindZh.Match(message) is { Success: true } behind && !PpHalfWordZh.IsMatch(behind.Groups["a"].Value + behind.Groups["b"].Value)) message = $"{behind.Groups["a"].Value}{behind.Groups["p"].Value}{behind.Groups["h"].Value}{behind.Groups["b"].Value}";
        // 「大后天早上十点陪小林行吧」: no part of the name; asked of a change it stays a question
        return SaysWhenZh.IsMatch(message) && !ChangeAsked.IsMatch(message) && !AsksByForm(message) ? PpFineZh.Replace(message, string.Empty) : message;
    }

    private static readonly Regex
        PpHourToDo = new(@"(?<=\bat\s)(?<h>\d{1,2})(?=\s+to\s+(?!(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|noon|midnight|half|quarter|late|about|around|like|maybe|the|my|our|mon|tue|wed|thu|fri|sat|sun|\w+day)\b)[a-z]{2,})", Loose),
        PpRow = new(@"\bthen\b|\bafter\s+that\b|\bafterwards?\b|\bfollowed\s+by\b|然后|接着|之后|再", Loose),
        PpRowDay = new(@"\b(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*\b|\btomorrow\b|\b(?:next|following)\s+(?:day|week)\b|(?:周|星期|礼拜)[一二三四五六日天]|明天|后天|第二天|\d[号日]", Loose);

    private const string PpNumberZh = @"\d{1,2}|[一二两三四五六七八九十]{1,3}", PpPartZh = @"半|一刻|三刻|[\d一二三四五十]{1,3}分?";

    private static readonly Regex
        PpBareEn = new(@"(?:(?:\b(?:at|from|around|about|by)|\b(?:mon|tues|wednes|thurs|fri|satur|sun)day|\b(?:tomorrow|today|tonight|tmr|tmrw))\s+(?<a>\d{1,2})(?<am>[:.]\d{2})?(?:\s*(?:to|till?|until|-|–)\s*(?<b>\d{1,2})(?<bm>[:.]\d{2})?)?|(?<![\d:./-])(?<a>\d{1,2})(?<am>[:.]\d{2})?\s*(?:to|till?|until|-|–)\s*(?<b>\d{1,2})(?<bm>[:.]\d{2})?)(?!\s*(?:am\b|pm\b|a\.m|p\.m|[:.]?\d|st\b|nd\b|rd\b|th\b|%|/|hours?|hrs?|minutes?|mins?|people|weeks?|days?|jan|feb|mar|apr|may|june?|july?|aug|sep|oct|nov|dec))", Loose),
        PpKnownEn = new(@"(?<![\d:.])(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?\s*(?<p>am|pm)\b|\b(?<noon>noon)\b", Loose),
        PpBareZh = new($@"(?<![早上中下午晚傍凌晨\d一二两三四五六七八九十第])(?<a>{PpNumberZh})点(?<am>{PpPartZh})?(?:(?:到|至|-|~)(?<b>{PpNumberZh})点(?<bm>{PpPartZh})?)?(?!钟?(?:意见|事))", RegexOptions.CultureInvariant),
        PpKnownZh = new($@"(?<p>早上|上午|中午|下午|傍晚|晚上|今晚|明晚)(?<h>{PpNumberZh})点(?<m>半|一刻|三刻)?", RegexOptions.CultureInvariant);

    /// <summary>"church on sunday 9 to 10:30 then lunch at 12pm", 「九点到十点半做礼拜，然后中午十二点吃饭」: what comes first on a day is the earlier one, so its bare hour is in the morning when the evening would be too late.</summary>
    private static string InARow(string said)
    {
        if (said.Length > 160 || !PpRow.IsMatch(said)) return said;
        var zh = said.Any(SearchTerms.IsCjk);
        static int Number(string w) => int.TryParse(w, out var n) ? n : SpokenTimes.NumberIn(w) ?? 0;
        static int Part(string w) => w.TrimStart(':', '.') switch { "" => 0, "半" => 30, "一刻" => 15, "三刻" => 45, var p => Number(p.TrimEnd('分')) };
        int Clock(Match k) => k.Groups["noon"].Success ? 720 : Number(k.Groups["h"].Value) is var h && (k.Groups["p"].Value.ToLowerInvariant() is "am" or "早上" or "上午" || k.Groups["p"].Value == "中午" && h > 10) ? h * 60 + Part(k.Groups["m"].Value) : (h % 12 + 12) * 60 + Part(k.Groups["m"].Value);
        for (var round = 0; round < 3; round++)
        {
            var known = (zh ? PpKnownZh : PpKnownEn).Matches(said).Reverse().ToList();
            var bare = (zh ? PpBareZh : PpBareEn).Matches(said);
            var pair = known.Select(k => (Known: k, Bare: bare.LastOrDefault(x => x.Index + x.Length <= k.Index && said[(x.Index + x.Length)..k.Index] is var between && PpRow.Match(between) is { Success: true } row && !PpRowDay.IsMatch(between[row.Index..]))))
                .FirstOrDefault(p => p.Bare is not null && Number(p.Bare.Groups["a"].Value) is >= 1 and <= 11 and var h && (h >= 7 || h >= 4 && HalfByThing.EarlyStart(said)) && h * 60 + Part(p.Bare.Groups["am"].Value) is var early && early < Clock(p.Known) && early + 720 >= Clock(p.Known));
            if (pair.Bare is not { } m) break;
            if (zh) { said = said.Insert(m.Groups["a"].Index, "上午"); continue; }
            static int End(Match m, string hour, string part) => m.Groups[part].Success ? m.Groups[part].Index + m.Groups[part].Length : m.Groups[hour].Index + m.Groups[hour].Length;
            if (m.Groups["b"].Success) said = said.Insert(End(m, "b", "bm"), Number(m.Groups["b"].Value) is var to && (to == 12 || to < Number(m.Groups["a"].Value)) ? "pm" : "am");
            said = said.Insert(End(m, "a", "am"), "am");
        }

        return said;
    }

    private static string PlainTimesOf(string message, DateTime now)
    {
        if (message.Length > 160 || message.Contains('\n') || WorkNow.WantsText(message)) return message;
        var said = Undecorated(message);
        if (said.Any(SearchTerms.IsCjk))
        {
            said = PpToHourZh.Replace(said, m =>
            {
                var hour = int.TryParse(m.Groups["h"].Value, out var h) ? h : SpokenTimes.NumberIn(m.Groups["h"].Value) ?? 0;
                var less = Regex.Match(m.Groups["m"].Value, @"\d+") is { Success: true } digits ? int.Parse(digits.Value, CultureInfo.InvariantCulture) : m.Groups["m"].Value switch { "一刻" or "十五分" => 15, "两分" => 2, "五分" => 5, "十分" => 10, _ => 20 };
                return hour is < 1 or > 12 || less is < 1 or > 45 ? m.Value : $"{(hour == 1 ? 12 : hour - 1)}点{60 - less}分";
            });
            said = PpBlankZh.Replace(said, "，");   // 「和小方开会记上 再看看那天还有什么」
            if (SaysWhenZh.IsMatch(said) && HourSaid.IsMatch(said)) said = PpPutDownZh.Replace(said, string.Empty);
            if (HourSaid.IsMatch(PpNotHourZh.Replace(said, string.Empty))) said = PpNotHourZh.Replace(said, string.Empty);   // 「说下午五点半，不是12:45」
            said = PpDayHourZh.Replace(said, "${d} ");   // 「周六十点」 is ten on Saturday and no sixty, 「周三五点」 no Wednesday and Friday
            said = PpLongZh.Replace(said, m => (SpokenTimes.NumberIn(m.Groups["n"].Value) ?? 0) is > 0 and var minutes ? minutes.ToString(CultureInfo.InvariantCulture) : m.Value);   // 「四十五分钟」
            if (!HourSaid.IsMatch(PpHalfBeforeZh.Match(said).Groups["a"].Value)) said = PpHalfBeforeZh.Replace(said, "${a}，${p}${h}", 1);   // 「周二早上我得早点起，六点叫我」
            // 「周二六点以后有空吗」: in the evening
            said = PpNoonBeforeZh.Replace(said, "上午");
            if (PpAsksFreeZh.IsMatch(said) && !PpHalfAnyZh.IsMatch(said)) said = PpFreeHourZh.Replace(said, m => (SpokenTimes.NumberIn(m.Groups["h"].Value) ?? 0) is var from && (from is < 1 or > 8 || from > 6 && !m.Groups["w"].Value.Contains('后')) ? m.Value : (from > 5 ? "晚上" : "下午") + m.Value);
            said = PpNightEnd.Replace(said, "晚上12点");
            said = PpHalfComma.Replace(said, "${h}");   // 「明晚，八点到十点」
            said = PpStartEndZh.Replace(said, "${a}到${b}");   // 「九点开始，十一点半结束」
            said = SlEitherHourZh.Replace(said, "${p}${a}${o}${p}${b}");   // 「下午两点或者三点」: the afternoon is said of both
            said = PpHourSpan.Replace(said, m => $"{m.Groups["a"].Value}点到{m.Groups["b"].Value}点");
            said = PpWeekZh.Replace(said, "${a}${w}");
            if (!PpKeepsWords(said) && PpBeforeDayZh.Match(said) is { Success: true } beforeZh && "日一二三四五六天".IndexOf(beforeZh.Groups["d"].Value[0]) % 7 == (int)now.DayOfWeek) said = said.Remove(beforeZh.Index, beforeZh.Length).Insert(beforeZh.Index, $"{now.AddDays(7).Month}月{now.AddDays(7).Day}日");
            said = PpDayRowZh.Replace(said, m => m.Groups["d"].Value is var row && row.Zip(row.Skip(1)).All(p => "一二三四五六日".IndexOf(p.First) < "一二三四五六日".IndexOf(p.Second)) ? string.Join("和", row.Select(d => "周" + d)) : m.Value);   // 「那就一三五晚上七点」
            said = PpOneAlone.Replace(said, "${a}1点${v}");
            said = SlDayNow.Replace(said, string.Empty);
            if (!Regex.IsMatch(said, "[吗么呢？?]")) said = PpLaterEndZh.Replace(said, "${s}到${e}${v}", 1);   // 「下午三点开会到五点」
            if (!PpThisTimeTold.IsMatch(said)) said = PpThisTimeZh.Replace(said, m => (Regex.IsMatch(m.Groups["d"].Value, "^下个?(?:周|星期|礼拜)$") ? $"{now.AddDays(7).Month}月{now.AddDays(7).Day}日" : m.Groups["d"].Value) + Rounded(now).ToString("HH:mm", CultureInfo.InvariantCulture));
            if (PpEveryZh.IsMatch(said) && !Regex.IsMatch(said, "[吗么呢？?]"))
            {
                if (PpFortnightZh.Match(said) is { Success: true } fortnight && PpAWeekdayZh.IsMatch(fortnight.Groups["a"].Value + fortnight.Groups["b"].Value))
                    said = PpAWeekdayZh.Replace((fortnight.Groups["a"].Value + fortnight.Groups["b"].Value).Trim('，', ',', ' '), "每$0", 1);
                said = PpOtherWeekZh.Replace(said, m => "每" + (m.Groups["d"].Value.Length == 1 ? "周" : string.Empty) + m.Groups["d"].Value);
                said = PpOtherDayZh.Replace(said, "每天");
                said = PpUntilZh.Replace(said, string.Empty).Trim('，', ',', ' ');
            }

            return said.Length > 0 ? said : message;
        }

        // "im away", "dont put anything on saturday": the rules know them with their apostrophes
        said = PpNoApostrophe.Replace(said, m => m.Value.Length > 0 && char.IsUpper(m.Value[0]) ? char.ToUpperInvariant(m.Value[0]) + Apostrophes[m.Value.ToLowerInvariant()][1..] : Apostrophes[m.Value.ToLowerInvariant()]);
        said = PpUpToEn.Replace(said, "what is on");
        said = PpThenEn.Replace(said, ", ");
        said = PpDayTillEn.Replace(said, "from ${a} to ${b}");
        said = PpStartingEn.Replace(said, "at ${h}");
        if (PpLongAloneEn.Match(said) is { Success: true } alone && (HourSaid.IsMatch(alone.Groups["w"].Value) || IntentFrame.AllTimes(alone.Groups["w"].Value).Count > 0)) said = $"{alone.Groups["x"].Value.Trim()} {alone.Groups["w"].Value.Trim().TrimEnd('.', '!')} for {alone.Groups["n"].Value} hour{(alone.Groups["n"].Value == "1" ? string.Empty : "s")}";
        said = PpMay.Replace(said, m => "May" + m.Value[3..]);   // "on may 8", "8 may"
        said = PpMayBehind.Replace(said, "${d} May");
        // "date 11th, time 3", "by Sunday next" (12-27)
        said = PpDayNext.Replace(PpTimeIs.Replace(PpDateIs.Replace(said, "on the "), "at "), m => "next " + m.Groups["d"].Value);
        said = PpDotSpan.Replace(PpDotSpan.Replace(said, "${h}:${m}"), "${h}:${m}");   // "next Monday, 3.30 to 6.30", "5.30-6.30"
        said = PpSpanZh.Replace(said, "到");   // 「一点至三点」
        said = PpWithAny.Replace(said, "${v} with ");   // "does it overlap anything now"
        said = PpDotHour.Replace(said, m => PpRoomAhead.IsMatch(said[..m.Index]) ? m.Value : $"{m.Groups["h"].Value}:{m.Groups["m"].Value}");   // "may 8 at 8.30", "3 june 9.30"; not "the room … to 3.14"
        said = PpShortHours.Replace(said, m => m.Groups["n"].Value + (m.Groups["n"].Value == "1" ? " hour" : " hours"));   // "it only takes 2h"
        said = PpTillHalf.Replace(said, "from ${a} to ${b}${p}");   // "8 till 9am"
        said = PpActually.Replace(said, "actually");
        said = PpIsNot.Replace(said, "move ${x} to ${h}");   // "the dentist is at 2pm, not 10am"
        if (IntentFrame.AllTimes(PpNotHour.Replace(said, string.Empty)).Count > 0 || HourSaid.IsMatch(PpNotHour.Replace(said, string.Empty))) said = PpNotHour.Replace(said, string.Empty);   // "it is at half past five, not 12:45"
        said = PpOnThisWeek.Replace(said, "what do i have ");
        if (PpAsksFreeEn.IsMatch(said) && !PpHalfAnyEn.IsMatch(said)) said = PpFreeHourEn.Replace(said, m => m.Groups["w"].Value.ToLowerInvariant() is not ("after" or "from") && m.Groups["h"].Value is "7" or "8" ? m.Value : Regex.Replace(m.Value, @"\s*o['’]?\s*clock", string.Empty, Loose) + "pm");
        said = PpNoon.Replace(said, "12:00pm");   // "move lunch to noon"
        said = PpMoveIt.Replace(said, "${v} it to ");   // "drummer is late, push to 5:30"
        said = PpItUntil.Replace(said, "${q} until ");   // "how long is it until yoga": the "it" stands for nothing
        said = PpHalfEn.Replace(said, "${n}:30");   // "9 till about half 11"
        said = PpAboutHourEn.Replace(said, "${w} ");
        said = PpHalfThenSpan.Replace(said, "${p} ");   // "sat night, 9 till 11:30"
        said = PpGotSet.Replace(said, m => $" {(m.Groups["w"].Success ? m.Groups["w"].Value : "on")} ");   // "book club got set for the 20th 7pm"
        said = PpDaySuits.Replace(said, "${d}, ");   // "saturday sounds good, 10am hike"
        said = PpHalfBeforeEn.Replace(said, m => HourSaid.IsMatch(m.Groups["a"].Value) || Regex.IsMatch(m.Groups["a"].Value, @"\d") ? m.Value : $"{m.Groups["a"].Value}, {m.Groups["v"].Value}at {m.Groups["h"].Value} {(m.Groups["p"].Value.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? "am" : "pm")}");   // "i need to get up early on tuesday morning, wake me at 6"
        said = PpDayAbbr.Replace(said, m => m.Value[..2].ToLowerInvariant() switch { "mo" => "monday", "tu" => "tuesday", "we" => "wednesday", "th" => "thursday", "fr" => "friday", "sa" => "saturday", _ => "sunday" });
        if (!PpKeepsWords(said) && PpBeforeDayEn.Match(said) is { Success: true } beforeEn && beforeEn.Groups["d"].Value.StartsWith(now.DayOfWeek.ToString()[..3], StringComparison.OrdinalIgnoreCase)) said = said.Remove(beforeEn.Groups["d"].Index, beforeEn.Groups["d"].Length).Insert(beforeEn.Groups["d"].Index, now.AddDays(7).ToString("d MMMM", CultureInfo.InvariantCulture));
        // "gym mon wed fri at 7pm": was the Friday alone, and "mon wed" went into the name (12-26)
        said = PpDayRow.Replace(said, m =>
        {
            var days = Regex.Matches(m.Value, @"[a-z]+", Loose).Select(d => d.Value).Where(d => !d.Equals("and", StringComparison.OrdinalIgnoreCase)).Select(d => d[..2].ToLowerInvariant() switch { "mo" => "monday", "tu" => "tuesday", "we" => "wednesday", "th" => "thursday", "fr" => "friday", "sa" => "saturday", _ => "sunday" }).ToList();
            return days.Count < 2 || !Regex.IsMatch(m.Value, @"[a-z]\s*[/&]\s*[a-z]|[a-z]\s+(?!and\b)[a-z]", Loose) ? m.Value : string.Join(", ", days.Take(days.Count - 1)) + " and " + days[^1];
        });
        said = PpDaySpan.Replace(said, "from ${a} to ${b}");
        if (HourSaid.IsMatch(said)) said = PpPraiseFirst.Replace(said, "ok, ");   // "great, 3pm then"
        said = PpHeyFirst.Replace(said, string.Empty);   // "hey add mums birthday on the 3rd": the greeting went into the name
        said = PpWithShort.Replace(said, "with ");   // "shopping w dan"
        said = PpDayThenHour.Replace(said, "${d} at ${h}");   // "tmrw 11"
        said = Regex.Replace(said, @"(?<!\b(?:at|to|from|until|till|by|around|about|like|before|after|for|-|–)\s*)\b(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)\s*-?ish\b", "at ${h}", Loose);
        said = PpAboutHour.Replace(said, "${h}");   // "7ish"
        said = PpHalfHour.Replace(said, m => $"{(m.Groups["on"].Success ? m.Groups["on"].Value.TrimEnd(' ', ',') + " " : string.Empty)}at {m.Groups["h"].Value} {(m.Groups["p"].Value.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? "am" : "pm")}");   // "on the 4th, evening 7"
        said = PpStartEndEn.Replace(said, m => $"from {m.Groups["a"].Value.Trim()} to {m.Groups["b"].Value.Trim()}");   // "start 9pm ends around 11.30"
        said = PpHourInHalf.Replace(said, m => m.Groups["p"].Value.StartsWith("n", StringComparison.OrdinalIgnoreCase) && m.Groups["h"].Value is "12" ? m.Value : $"{m.Groups["h"].Value} {(m.Groups["p"].Value.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? "am" : "pm")}");   // "8 in the evening"
        said = PpHalfLike.Replace(said, m => $"{m.Groups["b"].Value}{m.Groups["h"].Value} {(m.Groups["p"].Value.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? "am" : "pm")}");   // "to the evening, like 8"
        said = PpHalfFirst.Replace(said, "${p} at ${h}");   // "tomorrow morning 9"
        said = SlEitherHourEn.Replace(said, m => $"{m.Groups["a"].Value}{(m.Groups["p"].Success ? m.Groups["p"].Value : m.Groups["q"].Value)} or {m.Groups["b"].Value}{(m.Groups["q"].Success ? m.Groups["q"].Value : m.Groups["p"].Value)}");
        if (!PpThisTimeTold.IsMatch(said)) said = PpThisTimeEn.Replace(said, m => $"{(Regex.IsMatch(m.Groups["d"].Value, @"^next\s+week$", Loose) ? "on " + now.AddDays(7).ToString("d MMMM", CultureInfo.InvariantCulture) : m.Groups["d"].Value)} at {Plainly(TimeOnly.FromDateTime(Rounded(now)), true)}");
        if (PpEveryEn.IsMatch(said) && !said.Contains('?') && !Regex.IsMatch(said, @"^\s*(?:do|does|did|can|could|is|are|what|when|how|why|who|where)\b", Loose))
        {
            said = PpOtherDayEn.Replace(said, "every day");
            said = PpWeMeetEn.Replace(said, "add ${v} ");
            said = PpOtherWeekEn.Replace(said, m => m.Groups["d"].Value.StartsWith("week", StringComparison.OrdinalIgnoreCase) ? "every week" : "every " + m.Groups["d"].Value);
            said = PpUntilEn.Replace(said, string.Empty);
            if (PpEveryIsEn.Match(said) is { Success: true } isOn) said = $"add {isOn.Groups["x"].Value.Trim()} {isOn.Groups["e"].Value.Trim()}";
            else if (PpIDoEn.Match(said) is { Success: true } doing) said = $"add {doing.Groups["x"].Value.Trim()} {doing.Groups["e"].Value.Trim()}";
        }

        return said.Trim().Length > 0 ? said : message;

        static DateTime Rounded(DateTime t) => t.AddMinutes(-(t.Minute % 5));
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: "what's my next meeting" with none ahead; <paramref name="line"/> is the next entry, whatever it is.</summary>
    public static string T286(string kind, string? line)
    {
        var (zh, en, ms) = kind switch { "exam" => ("考试", "exam", "peperiksaan"), "meet" => ("会议", "meeting", "mesyuarat"), "class" => ("课", "class", "kelas"), _ => ("安排", "entry", "catatan") };
        return PromptLanguage.A($"日历里后面没有{zh}了。{(line is null ? string.Empty : $"最近的一条是：{line}。")}", $"No {en} is ahead in your calendar.{(line is null ? string.Empty : $" The next thing there is: {line}.")}", $"Tiada {ms} akan datang dalam kalendar anda.{(line is null ? string.Empty : $" Perkara seterusnya: {line}.")}");
    }

    /// <summary>"when was my last dentist": nothing of that name is over; <paramref name="ahead"/> is one that is still to come.</summary>
    public static string T287(string name, string? ahead) => PromptLanguage.A($"今天以前，日历里没有「{name}」。{(ahead is null ? string.Empty : $"后面有这一条：{ahead}。")}", $"There is no \"{name}\" in your calendar before today.{(ahead is null ? string.Empty : $" This one is ahead: {ahead}.")}", $"Tiada \"{name}\" yang sudah lepas dalam kalendar anda.{(ahead is null ? string.Empty : $" Yang ini akan datang: {ahead}.")}");

    /// <summary>"remind me about all of them", 「都提醒我」: what reminds, and when; nothing has to be set one by one.</summary>
    public static string T289(int minutes) => PromptLanguage.A($"每条日程开始前 {(minutes == 60 ? "1 小时" : $"{minutes} 分钟")}提醒，每个任务在截止的前一天和当天提醒，不用一条条设。",
        $"Every entry reminds you {(minutes == 60 ? "1 hour" : $"{minutes} minutes")} before it starts, and every task on the day before it is due and on the day itself. Nothing has to be set one by one.",
        $"Anda diingatkan {(minutes == 60 ? "1 jam" : $"{minutes} minit")} sebelum setiap entri bermula. Bagi setiap tugas, anda diingatkan sehari sebelum tarikh akhir dan pada hari itu sendiri. Peringatan tidak perlu ditetapkan satu demi satu.");

    /// <summary>The blocks of the study plan that waits.</summary>
    public static string T288(IReadOnlyList<string> lines) => PromptLanguage.A("计划里排的是（还没确认）：", "The plan holds (not confirmed yet):", "Pelan itu mengandungi (belum disahkan):") + "\n" + string.Join("\n", lines.Select(l => "- " + l));

    public static string T288Total(int blocks, int minutes) => PromptLanguage.A($"一共 {blocks} 段，{PlanHours(minutes, "小时")}。", $"{(blocks == 1 ? "1 block" : $"{blocks} blocks")}, {PlanHours(minutes, minutes == 60 ? "hour" : "hours")} in all.", $"{blocks} blok, {PlanHours(minutes, "jam")} semuanya.");

    private static string PlanHours(int minutes, string unit) => $"{(minutes / 60.0).ToString("0.##", CultureInfo.InvariantCulture)} {unit}";

    public static string T288Why(IReadOnlyList<string> tasks) => PromptLanguage.A($"计划是按还没做完、有截止日期的任务排的：{string.Join("；", tasks)}。不想要的那几段，在计划页点掉再确认就行。",
        $"The plan is made from your open tasks with a deadline: {string.Join("; ", tasks)}. Blocks you don't want can be left out on the plan page before you confirm.",
        $"Pelan ini dibuat daripada tugas anda yang belum selesai dan mempunyai tarikh akhir: {string.Join("; ", tasks)}. Blok yang anda tidak mahu boleh dikeluarkan pada halaman pelan sebelum anda mengesahkannya.");

    public static string T288Out(string? name) => PromptLanguage.A($"{(name is null ? "不想要的" : $"「{name}」的")}那几段，在计划页点掉再确认，就不会写进日历。现在没有改。",
        $"Leave {(name is null ? "the blocks you don't want" : $"the blocks for \"{name}\"")} out on the plan page before you confirm, and they will not go into your calendar. Nothing is changed yet.",
        $"Keluarkan {(name is null ? "blok yang anda tidak mahu" : $"blok untuk \"{name}\"")} pada halaman pelan sebelum anda mengesahkannya, dan blok itu tidak akan dimasukkan ke dalam kalendar. Belum ada apa-apa yang diubah.");
}
