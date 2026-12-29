using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// What stands right behind or right before another thing: "straight after it add a mic check, one hour", 「收完马上量服装尺寸 半个钟」, "half an hour directly before we begin", 「打工前一个钟」.
/// The reader gets such a sentence right in kind and name and often wrong in the sum (12-27: with three new writers a third of what was wrong), so the hours are counted here, from the thing it follows and
/// the length that was said. Nothing is counted where an hour was said, where the thing is not known, or where two things fit.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const RegexOptions NtLoose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string NtThing = @"(?:(?:the|my|our|that|this|his|her|their)\s+)?(?!(?:i|we|it|that|this|add|put|go|get|have|need|for|with|and|then|an?|one|half|on|grab|pop|pick|do|make|ring|call|meet|take|buy|rest|all|tomorrow|today|like|about|around|roughly|maybe|say|two|three|five|ten|fifteen|twenty|thirty|forty|fifty|\d+)\b)[\w'’&-]+(?:\s+(?!(?:i|we|add|put|go|get|have|need|for|with|and|then|an?|one|half|on)\b)[\w'’&-]+){0,3}";

    private static readonly Regex
        NtAfterEn = new(@"\b(?:right|straight|directly|immediately)\s+after(?:wards?)?\b(?:\s+(?<x>" + NtThing + @"))?|\bjust\s+after\b(?:\s+(?<x>" + NtThing + @"))?|\b(?:straight|right|directly)\s+(?:on\s+)?from\s+(?<x>" + NtThing + @")"
            + @"|\bfollows?\s+(?:directly\s+|straight\s+|right\s+)?(?:on\s+)?(?:from|after)\s+(?<x>" + NtThing + @")|\b(?:as\s+soon\s+as|once)\s+(?:i|we|it|that|the)\b(?<x>[^,.;!?]{0,40})|\bafterwards\b|\bafter\s+(?<x>" + NtThing + ")", NtLoose),
        NtBeforeEn = new(@"(?<!\b(?:day|night|evening|morning|week|afternoon)\s)\b(?:right|straight|directly|immediately)\s+before\b(?:\s+(?<x>" + NtThing + @"))?|\bbefore\s+(?<x>it|that|this)\b|\b(?:hours?|minutes?|mins?)\s+before\b(?:\s+(?<x>" + NtThing + @"))?|\bbefore\s+(?:i|we)\s+(?<x>[^,.;!?]{2,30})", NtLoose),
        NtAfterZh = new(@"(?<x>[\u4e00-\u9fffA-Za-z0-9]{0,8}?)完(?:了|事|步|班|课|试|饭|会|球|车|澡|牙|病|琴|针|头发|电影|医生)?(?!.{0,6}[那当同]天)(?=就|接着|紧接着|马上|直接|顺路|顺道|顺便|立刻|立马|再|去|后|以后|之后|回来|过去|咱|我|写|做|吃|买|洗|睡|补|留|花|腾|[，,\s])|(?<x>[\u4e00-\u9fffA-Za-z0-9]{0,8}?)(?:结束|散场|下课|下班|收工|散会|放学|下了课|下了班|散了会|放了学)(?:以后|之后|后|了)?(?=就|接着|紧接着|马上|直接|顺路|顺道|顺便|立刻|立马|再|去|[，,\s])"
            + @"|(?:就在|紧接在|紧跟)(?:它|那|这)?(?:个)?(?:的)?(?:后面|之后)|(?:它|那个?|这个?)?后面(?:接着|紧接着|再接|接)|(?<x>[\u4e00-\u9fffA-Za-z0-9]{0,8}?)(?:之后|以后)(?=直接|马上|就|接着|立刻|立马|顺)|紧接着|接着|紧挨着|紧跟着", NtLoose),
        NtBeforeZh = new(@"(?<x>[\u4e00-\u9fffA-Za-z0-9]{0,8}?)(?<!提)(?:之前|以前|前面|前头|前)(?:的)?(?:先|得|要|再)?(?:留|空出?)?(?:出)?(?=\s*(?:半个?|[一两二三俩仨]个?半?|\d+(?:\.\d)?个?|[一二三四五六七八九十]{1,3})(?:小时|钟头|钟|分钟|刻钟))|就在(?:它|那|这)?(?:个)?(?:的)?(?:之前|前面)", NtLoose),
        NtPronoun = new(@"^\s*(?:it|that|this|then|them|which|one|的|我|咱|都|就|它|那个?|这个?)?(?:(?<=\w)\s+(?:we|i|you|they|he|she|let['’]?s|lets|gotta|gonna)\b.*)?\s*$", NtLoose),
        NtHoursEn = new(@"\s*\b(?:from|at|between|around|about)\s+\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?(?![a-z])|o['’ ]?clock)?(?:\s*(?:to|till|until|and|-|–)\s*\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?(?![a-z])|o['’ ]?clock)?)?|\s*\bfor\s+(?:\d+(?:\.\d+)?|an?|one|two|three|half|fifteen|twenty|thirty|forty)\b[\w\s-]{0,20}?(?:hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+half)?|\s*\b(?:in\s+the\s+)?(?:morning|afternoon|evening)\b|\s*\bat\s+(?:noon|night|midday)\b", NtLoose),
        NtHoursZh = new(@"(?:凌晨|早上|上午|早晨|中午|下午|傍晚|晚上|夜里|今晚)?的?(?:\d{1,2}[:：]\d{2}|(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:钟|半|一刻|三刻|\d{1,2}分?|[一二三四五]?十[一二三四五六七八九]?分?)?)(?:\s*(?:到|至|-|–|~)\s*(?:凌晨|早上|上午|中午|下午|傍晚|晚上|夜里)?(?:\d{1,2}[:：]\d{2}|(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:钟|半|一刻|三刻|\d{1,2}分?|[一二三四五]?十[一二三四五六七八九]?分?)?))?|(?:凌晨|早上|上午|早晨|中午|下午|傍晚|晚上|夜里)(?:到[^，,。]{0,8})?|[，,]\s*(?:半个?|[一两二三俩仨]个?半?|\d+(?:\.\d)?个?|[一二三四五六七八九十]{1,3})(?:小时|钟头|钟|分钟|刻钟)", NtLoose),
        NtShifts = new(@"\b(?:earl(?:y|ier)|later?|delay\w*|push\w*|bring|extend\w*|longer|shorter|ago|in\s+(?:an?|\d+|half|two)\s+(?:hours?|minutes?|mins?))\b|提前|推迟|延|晚\s*(?:半|[一两二三俩仨\d])|早\s*(?:半|[一两二三俩仨\d])|多久|(?:小时|分钟|钟头)(?:以?后|之后|前)|车程|坐.{0,6}(?:小时|钟头)", NtLoose),
        NtGoesWork = new("班|兼职|打工|值|实习|勤工|工作|shift|work|job", NtLoose),
        NtToBefore = new(@"^move\s+(?<n>.+?)\s+to\s+(?<d>[^,]+?)\s+before\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?)\s*[.]?$|^把(?<n>.+?)(?:改|挪|推|移|换)到(?<d>[^，,]+?)(?<h>(?:\d{1,2}[:：]\d{2}|[一二两三四五六七八九十\d]{1,3}点(?:半|一刻|三刻|\d{1,2}分?)?))(?:之前|以前|前)[。]?\s*$", NtLoose),
        NtOnlyDay = new(@"^(?:move\s+(?<n>.+?)\s+to\s+(?<d>[^,]+?)|把(?<n>.+?)(?:改|挪|推|移|换)到(?<d>[^，,]+?))(?:\s+(?:and\s+)?keep.*|，时间不变.*)?[.。]?\s*$", NtLoose);

    // the hours this file has counted for the reading at hand: they are known, though nobody said them
    private HashSet<string> _workedHours = [];
    private HashSet<DateTime> _countedDays = [];   // ... and the days counted from a thing: "the night before the clinic", 「去马六甲那天」

    private static string NtClock(TimeOnly t, bool chinese) => chinese
        ? (t.Hour < 12 ? "上午" : t.Hour == 12 ? "中午" : t.Hour < 18 ? "下午" : "晚上") + (t.Hour % 12 == 0 ? 12 : t.Hour % 12).ToString(CultureInfo.InvariantCulture) + ":" + t.Minute.ToString("00", CultureInfo.InvariantCulture)
        : $"{(t.Hour % 12 == 0 ? 12 : t.Hour % 12)}{(t.Minute == 0 ? string.Empty : ":" + t.Minute.ToString("00", CultureInfo.InvariantCulture))} {(t.Hour < 12 ? "am" : "pm")}";

    /// <summary>The plain sentence with these hours, and with this day when there is one: they stand where the ones of the reading stood.</summary>
    private static string NtWith(string say, DateTime? day, TimeOnly start, TimeOnly? end, bool chinese)
    {
        var body = say.Trim().TrimEnd('.', '。');
        var head = chinese ? Math.Max(body.IndexOf('，'), 1) : Math.Min(4, body.Length);
        // 「周五一点半」: the five belongs to the day
        var days = WoAnyDay.Matches(body, Math.Min(head, body.Length)).Select(m => (m.Index, m.Length)).ToList();
        var undated = days.OrderByDescending(d => d.Index).Aggregate(body, (t, d) => t.Remove(d.Index, d.Length).Insert(d.Index, new string('\u0002', d.Length)));
        var cuts = (chinese ? NtHoursZh : NtHoursEn).Matches(undated, Math.Min(head, body.Length)).Select(m => (m.Index, m.Length)).ToList();
        if (day is not null) cuts.AddRange(days);
        var at = cuts.Count == 0 ? body.Length : cuts.Min(c => c.Index);
        foreach (var (from, length) in cuts.OrderByDescending(c => c.Index)) body = body.Remove(from, length);
        var hours = chinese ? NtClock(start, true) + (end is { } e1 ? "到" + NtClock(e1, true) : string.Empty) : end is { } e2 ? $"from {NtClock(start, false)} to {NtClock(e2, false)}" : "at " + NtClock(start, false);
        var put = day is { } d9 ? chinese ? DayText(d9, false) + hours : $"on {DayText(d9, true)} {hours}" : hours;
        at = Math.Min(at, body.Length);
        body = chinese ? body[..at].TrimEnd('，', ' ') + (day is null && days.Any(d => d.Index + d.Length == body[..at].TrimEnd('，', ' ').Length) ? string.Empty : "，") + put + (body[at..].Trim('，', ' ') is { Length: > 0 } rest ? "，" + rest : string.Empty) + "。" : Regex.Replace(body[..at].TrimEnd() + " " + put + " " + body[at..].TrimStart() + ".", @"\s{2,}|\s+(?=\.)", m => m.Value.Length > 1 && m.Index + m.Length < body.Length + put.Length ? " " : string.Empty);
        return body;
    }

    private static bool NtHasHour(string words, DateTime today) => HourSaid.IsMatch(words) || BareHourIn(words) is not null || IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(words, today), today)).Any();

    /// <summary>The hours of a thing as they stand, or as the change that waits would have them.</summary>
    private List<MeaningLine> NtLines(List<MeaningLine> lines)
    {
        var stand = lines.Where(l => l.Start is not null && l.Day is not null && l.Name.Length > 1).GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase).SelectMany(g => g.Count(l => l.Card) == 1 && g.Count() == 2 ? g.Where(l => l.Card) : g).ToList();
        foreach (var change in Gate.Pending().SelectMany(p => p.Changes))
        {
            if (Field(change.Payload, "title") is not { Length: > 1 } title || !DateTime.TryParse(Field(change.Payload, "date"), CultureInfo.InvariantCulture, out var day) || !TimeOnly.TryParse(Field(change.Payload, "start"), CultureInfo.InvariantCulture, out var from)) continue;
            var name = PlannerTools.SplitPlace(title).Title.Trim();
            var same = stand.Select((l, i) => (Line: l, At: i)).Where(x => x.Line.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            var at = same.Count == 1 ? same[0].At : same.Where(x => x.Line.Day!.Value.Date == day.Date).ToList() is [var onIt] ? onIt.At : -1;
            if (at >= 0) stand[at] = stand[at] with { Day = day.Date, Start = from, End = TimeOnly.TryParse(Field(change.Payload, "end"), CultureInfo.InvariantCulture, out var until) ? until : null };
        }

        // "Faculty office meeting at 9: in the morning or in the evening?": where that one stands is still asked
        if (_talkSoFar.LastOrDefault() is { Answer: { Length: > 0 } lastTold } && Regex.IsMatch(lastTold, @"in the morning or in the (?:afternoon|evening)|上午还是(?:下午|晚上)|早上还是|pagi atau", NtLoose)) stand.RemoveAll(l => l.Name.Length > 1 && lastTold.Contains(l.Name, StringComparison.OrdinalIgnoreCase) && !(l.Start is { } own9 && lastTold.Contains(own9.ToString("HH:mm", CultureInfo.InvariantCulture), StringComparison.Ordinal)));
        if (CurrentFrame is { Waiting: not "none", Title: { Length: > 1 } open }) stand.RemoveAll(l => l.Name.Equals(open, StringComparison.OrdinalIgnoreCase));
        return stand;
    }

    /// <summary>The new names that still wait for 「确认」, with the names the calendar has.</summary>
    private List<(string Now, string Was)> _nowCalled = [];

    /// <summary>
    /// A new name nobody called a name: "the matric card" after "bring my card", "w jo", 「4号琴房被占了 我换去2号」, 「改看日落行不行」. Every new word of it was said, and it keeps something of the old name or the words change
    /// something. "(25)", 「每人35，我带两个朋友」, 「五个问题」 behind a name are no part of it, and 「讲座就写进去吧」 puts something down (12-27).
    /// </summary>
    private static bool NtRenameFits(string plain, string said)
    {
        if (NtRenamed.Match(plain.Trim()) is not { Success: true } m) return false;
        var (was, now) = (m.Groups["a"].Value.Trim(), m.Groups["b"].Value.Trim());
        if (was.Length == 0 || now.Length < 2 || NtPutsIn.IsMatch(said) || now.Length > was.Length + 24) return false;
        if (NtCount.IsMatch(now) && !NtCount.IsMatch(was)) return false;
        var (olds, news) = (NtNameWords(was), NtNameWords(now));
        var added = news.Where(w => !olds.Contains(w)).ToList();
        if (added.Count == 0 || added.Count > 4) return false;
        var words = NtNameWords(said);
        return added.All(words.Contains) && (news.Any(olds.Contains) || NtSwaps.IsMatch(said));
    }

    private static HashSet<string> NtNameWords(string text) =>
        [.. Regex.Matches(text.ToLowerInvariant(), @"[a-z]+|\d+|[\u4e00-\u9fff]", NtLoose).Select(w => w.Value).Where(w => !NtSmall.IsMatch(w))];

    private static readonly Regex
        NtRenamed = new(@"^(?:rename|call)\s+(?<a>.+?)\s+to\s+(?<b>.+?)\s*[.!]*$|^把(?<a>.+?)(?:的名字)?(?:改成|改名为|改名叫|改名成|改名|改叫|叫)(?<b>.+?)\s*[。]*$", NtLoose),
        NtPutsIn = new(@"(?:写|加|记|放|排)(?:进去?|上去?|入|下来)|\b(?:add|put)\b[^,.]{0,30}\bin\b", NtLoose),
        NtCount = new(@"\d|[一二两三四五六七八九十百]+\s*(?:个|人|位|份|张|次|组)", NtLoose),
        NtSwaps = new(@"\b(?:instead|change[ds]?|swap(?:ped)?|rather)\b|改|换", NtLoose),
        NtSmall = new(@"^(?:with|w|the|a|an|my|our|and|n|of|for|to|at|in|on|s|和|跟|与|的)$", NtLoose);

    /// <summary>The things these few words name: "seen my supervisor", 「导修」, 「剪」 of 「剪完」, 「值」 of 「值完班」.</summary>
    private static List<MeaningLine> NtNamed(string x, string follows, List<MeaningLine> lines)
    {
        var words = x.Trim();
        // 「练完球」, 「跑完步」, 「考完试」: 练球, 跑步, 考试
        if (Regex.Match(follows, "完(?<o>步|班|课|试|会|球|车|牙|病|琴|针|头发|电影)", NtLoose) is { Success: true } split && words.Length > 0 && lines.Where(l => OtherTongue.Names(words[^1] + split.Groups["o"].Value, [l.Name])).ToList() is { Count: > 0 } ofBoth) return ofBoth;
        if (Regex.IsMatch(follows, "下班|下了班|收工|完班", NtLoose) && lines.Where(l => NtGoesWork.IsMatch(l.Name)).ToList() is { Count: > 0 } work) return work;
        if (Regex.IsMatch(follows, "下课|下了课|完课|放学|放了学", NtLoose) && words.Length > 1 && Enumerable.Range(2, Math.Max(0, Math.Min(6, words.Length) - 1)).Reverse().Select(take => lines.Where(l => l.Name.Contains(words[^take..], StringComparison.OrdinalIgnoreCase)).ToList()).FirstOrDefault(f => f.Count > 0) is { } ofName) return ofName;   // 「物理下了课」
        if (Regex.IsMatch(follows, "下课|下了课|完课|放学|放了学", NtLoose) && lines.Where(l => Regex.IsMatch(l.Name, "课|导修|lecture|class|tutorial|lab|seminar", NtLoose)).ToList() is { Count: > 0 } classes) return classes;
        if (NtPronoun.IsMatch(words)) return [];
        if (words.Any(SearchTerms.IsCjk))
        {
            for (var take = Math.Min(8, words.Length); take >= 1; take--)
                if (lines.Where(l => l.Name.Contains(words[^take..], StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } found) return found;
            for (var take = Math.Min(8, words.Length); take >= 2; take--)
                if (lines.Where(l => OtherTongue.Names(words[^take..], [l.Name])).ToList() is { Count: > 0 } other) return other;
            return [];
        }

        var said = Regex.Matches(words.ToLowerInvariant(), "[a-z0-9]{3,}").Select(m => m.Value).Where(w => w is not ("the" or "and" or "our" or "that" or "this" or "with" or "for" or "them" or "have" or "has" or "had" or "seen" or "done" or "finished" or "finish" or "over" or "back" or "get" or "got" or "home" or "his" or "her" or "their" or "was" or "from" or "goes" or "ends" or "end" or "going")).ToList();
        if (said.Count == 0) return [];
        int Shares(string name) => Regex.Matches(name.ToLowerInvariant(), "[a-z0-9]{3,}").Select(m => m.Value).Distinct().Count(n => said.Any(w => w == n || n.Length > 3 && w.Length > 3 && (n.StartsWith(w, StringComparison.Ordinal) || w.StartsWith(n, StringComparison.Ordinal))));
        var best = lines.Select(l => Shares(l.Name)).DefaultIfEmpty(0).Max();
        if (best > 0) return lines.Where(l => Shares(l.Name) == best).ToList();
        return lines.Where(l => l.Name.Any(SearchTerms.IsCjk) && OtherTongue.Names(words, [l.Name])).ToList();
    }

    // "both make 1 hr longer", 「两次都改八点」, 「今天明天都让我早半小时到」
    private static readonly Regex
        NtBoth = new(@"\bboth\b|\ball\s+(?:of\s+(?:them|those|these)|two|three)\b|\beach\b|两(?:个|次|场|节|天|班|条|件|趟)|都|(?:这|那)(?:俩|几[个次场节])", NtLoose),
        NtMakeLong = new(@"^make\s+(?<n>.+?)\s+(?<l>(?:\d+|an?|one|two|three|half|fifteen|twenty|thirty|forty|ninety)\b[\w\s-]{0,24}?(?:hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+(?:half|quarter))?)\s+long\s*[.!]*$|^把(?<n>.+?)(?:改成|改为|定为)(?<l>(?:半个?|[一两二三四五六七八九十俩仨]{1,3}个?半?|\d+(?:\.\d)?个?)(?:小时|钟头|钟|分钟|刻钟))\s*[。！!]*$", NtLoose),
        NtSubject = new(@"^(?:move|make|set\s+the\s+place\s+of|mark|delete|drop\s+the\s+(?:card|change)\s+(?:of\s+)?|rename|add\s+a\s+note\s+to|undo\s+the\s+change\s+to)\s+(?:the\s+|my\s+)?(?:(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:['’]s)?\s+)?(?<n>.+?)(?=\s+(?:to|end|start|longer|shorter|\d|an?\s+hour|half|one|as\s+done|on\s+(?:mon|tue|wed|thu|fri|sat|sun|\d))\b|:|\s*[.!]*$)"
            + @"|^(?:把|删掉|取消)(?:(?<d>(?:这|本|下)?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天)的)?(?<n>.+?)(?=的(?:结束时间|开始时间|地点|名字|备注)|改|挪|推|移|换|提前|延|标|[。！!]*$)|^(?:(?<d>(?:这|本|下)?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天)的)?(?<n>[^，,。]+?)(?=的(?:地点|备注|结束时间)|备注)", NtLoose),
        NtNoteZh = new(@"^(?<n>.{2,24}?)(?:的)?备注(?!写)(?:是|为|加上|加|：|:)?\s*(?<t>[^。]{1,60})[。]?$", NtLoose),
        NtPlaceTo = new(@"^move\s+(?<n>.+?)\s+to\s+(?:the\s+)?(?<p>(?:room|lab|hall|workshop|studio|building|block|level|floor|office|gym|library|cafe|café|canteen|lobby|court|field|theatre|theater)\b[\w\s'’-]{0,24}?|[A-Za-z][\w'’-]*\s+(?:room|lab|hall|building|block|cafe|café|library|canteen|office|centre|center|lobby|court|field|studio))\s*[.!]*$", NtLoose),
        NtHalfSaid = new(@"\b(?:(?<am>morning)|(?<pm>afternoon|evening|tonight|night))\b", NtLoose),
        NtBareEn = new(@"\b(?:at|to|from)\s+(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?(?!\s*(?:[ap]\.?m\b|[\d:]|o['’ ]?clock|(?:\w+\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)|hours?|minutes?|mins?|%))(?=\s*(?:[.,!]|$|on\b|at\b|to\b|until\b|for\b|due\b))", NtLoose);

    /// <summary>The plain sentences in the names of the calendar, each about one thing, before anything is worked out of them.</summary>
    private List<string> NtTidy(List<string> say, string said, List<MeaningLine> lines)
    {
        var today = FrameClock().Date;
        var names = lines.Select(l => l.Name).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> tidy = [];
        // "Make graduation helper training from 1 to 4.": its two ends
        say = [.. say.SelectMany(s => NtFromTo.Match(s.Trim()) is { Success: true } two ? new[] { $"Move {two.Groups["n"].Value} to {two.Groups["a"].Value}.", $"Make {two.Groups["n"].Value} end at {two.Groups["b"].Value}." } : [s])];
        foreach (var raw in say)
        {
            var one = raw.Trim();
            // 「宣纸采购备注3刀。」
            if (NtNoteZh.Match(one) is { Success: true } note && names.FirstOrDefault(n => n.Equals(note.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } noted) one = $"{noted}的备注写{note.Groups["t"].Value.Trim()}。";
            // "Move Robotics club build night to workshop 3."
            if (NtPlaceTo.Match(one) is { Success: true } placed && names.FirstOrDefault(n => n.Equals(placed.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } moved && SaidIn(said, placed.Groups["p"].Value.Trim())) one = $"Set the place of {moved} to {placed.Groups["p"].Value.Trim()}.";
            // "Make Tuesday's Futsal training end at 5:30 pm.", "Make the Sunday Festival first aid 1 hour shorter.": the day behind the name, as the program reads it (12-27)
            if (NtDayAhead.Match(one) is { Success: true } ahead && names.Where(n => ahead.Groups["r"].Value.StartsWith(n, StringComparison.OrdinalIgnoreCase)).OrderByDescending(n => n.Length).FirstOrDefault() is { } onIts)
                one = $"{ahead.Groups["v"].Value} {onIts} {(Regex.IsMatch(ahead.Groups["d"].Value, "^(?:today|tomorrow|tonight|this|next)", NtLoose) ? string.Empty : "on ")}{ahead.Groups["d"].Value}{ahead.Groups["r"].Value[onIts.Length..]}";
            one = NtKnown(one, names, lines);
            // "thurs late now runs til half 1 in the morning": one entry covers one day, so it ends at 23:59, and the answer says so (12-27)
            if (NtEndsAt.Match(one) is { Success: true } stop && lines.Where(l => l.Start is not null && l.Name.Equals(stop.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [{ Start: { Hour: >= 12 } } evening]
                && (stop.Groups["am"].Success || Regex.IsMatch(stop.Value, "凌晨|半夜", NtLoose)) && int.TryParse(stop.Groups["h"].Value, out var night) && (night is >= 1 and <= 6 or 12))
            {
                var until9 = $"{(night == 12 ? 0 : night)}:{(stop.Groups["m"].Success ? stop.Groups["m"].Value : "00")}";
                _putAway = (said.Any(SearchTerms.IsCjk) ? $"原话到第二天 {until9}；日历一天一条，先记到 23:59。" : _typedMalay is not null ? $"Anda menyebut hingga {until9} pada keesokan harinya; satu entri hanya meliputi satu hari, jadi entri ini tamat pada pukul 23:59." : $"You said until {until9} the next day; one entry covers one day, so it ends at 23:59.", _turnNo);
                _workedHours.Add("23:59");
                one = one.Any(SearchTerms.IsCjk) && one.StartsWith('把') ? $"把{evening.Name}的结束时间改到23:59。" : $"Make {evening.Name} end at 23:59.";
            }

            // "Add pop to the post office on Friday at 08:30." and "Make pop to the post office 20 minutes long.": one thing
            if (tidy.Count > 0 && NtMakeLong.Match(one) is { Success: true } lasts && DxNewOf(tidy[^1]) is { Length: > 1 } newest && newest.Equals(lasts.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && !names.Contains(newest, StringComparer.OrdinalIgnoreCase))
            {
                if (IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(tidy[^1], today), today)) is [{ EndAssumed: false, End: { Length: > 0 } }]) continue;
                tidy[^1] = newest.Any(SearchTerms.IsCjk) ? tidy[^1].Trim().TrimEnd('。', '.') + "，" + lasts.Groups["l"].Value + "。" : tidy[^1].Trim().TrimEnd('.') + " for " + lasts.Groups["l"].Value + ".";
                continue;
            }

            // "put down: sign tenancy form, 7 jan": something to be done by a day, and no hour is missing (12-27)
            if (NtDeedOn.Match(one) is { Success: true } deed && !HourSaid.IsMatch(said) && BareHourIn(said) is null && LengthsNone(said) && !HourSaid.IsMatch(one) && !NtHalfSaid.IsMatch(deed.Groups["d"].Value) && !Regex.IsMatch(deed.Groups["d"].Value, "中午|\\b(?:noon|lunch)", NtLoose) && AkDaysOf(one) is [var dueOn] && !names.Contains(deed.Groups["n"].Value.Trim(), StringComparer.OrdinalIgnoreCase))
                one = one.Any(SearchTerms.IsCjk) && !one.StartsWith("Add", StringComparison.OrdinalIgnoreCase) ? $"加个任务：{deed.Groups["n"].Value.Trim()}，{DayText(dueOn, false)}截止。" : $"Add a task: {deed.Groups["n"].Value.Trim()}, due {DayText(dueOn, true)}.";
            tidy.Add(NtHalf(one, said, names));
        }

        // 「还是别删，我露个脸就走，结束时间改六点」, read as an undo and a new end: nothing was changed before, so there is nothing to take back, and the rest stands
        if (tidy.Count > 1 && _lastAtOnce is null && !Gate.Pending().Any(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate or BuiltinTools.TargetTasksUpdate }]) && tidy.Where(s => VerbOf(s.TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) != "undo").ToList() is { Count: > 0 } others) tidy = others;
        return NtDays(NtShifted(NtStartOnly(NtLater(NtLastSaid(NtSides(NtEach(tidy, said, lines), said, lines), said, lines), said, lines), said, lines), said, lines), said, lines);
    }

    /// <summary>One of several things of the same name, known by its day.</summary>
    private string NtOfDay(string name, DateTime day, bool zh)
    {
        var near = Math.Abs((day.Date - FrameClock().Date).Days) < 7;
        return zh ? $"{(near ? "周" + "日一二三四五六"[(int)day.DayOfWeek] : DayText(day, false))}的{name}" : near ? $"{day.DayOfWeek}'s {name}" : $"{name} on {DayText(day, true)}";
    }

    private string NtPutDay(string one, DateTime day)
    {
        if (WoAnyDay.Matches(one).LastOrDefault() is not { } had) return one;
        var zh = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^(?:add|move)", NtLoose);
        var lead = Regex.Match(had.Value, @"^\s*(?:(?:on|by|due|before)\s+)?", NtLoose).Value;
        return one.Remove(had.Index, had.Length).Insert(had.Index, lead + DayText(day, !zh));
    }

    private const string NtSpanEn = @"(?<n>(?:\d+(?:\.\d+)?|an?|half\s+an|one|two|three|ten|fifteen|twenty|thirty|forty(?:[\s-]five)?)\s*(?:hours?|hrs?|h|minutes?|mins?)\b(?:\s+and\s+a\s+half)?)";
    private const string NtSpanZh = @"(?<n>(?:半个?|[一两二三四五六七八九十俩仨\d]{1,3}(?:\.\d)?个?半?)\s*(?:小时|钟头|钟|分钟|刻钟|刻))";
    /// <summary>「从今天到期末考试哪几天有空」: up to the day that thing is on. "Am I free on Tuesday from 2 to 6?": in a question bare hours are those of the afternoon, and "9 to 5" is a working day (12-27).</summary>
    private string NtAskPlain(string ask, List<MeaningLine> lines)
    {
        var one = ask.Trim();
        if (NtFreeUntil.Match(one) is { Success: true } free && (free.Groups["x"].Value.Trim() is var x && lines.Where(l => l.Day is not null && l.Name.Length > 1 && (l.Name.Equals(x, StringComparison.OrdinalIgnoreCase) || x.Length > 1 && (l.Name.Contains(x, StringComparison.OrdinalIgnoreCase) || x.Contains(l.Name, StringComparison.OrdinalIgnoreCase)))).DistinctBy(l => l.Day).ToList() is [{ Day: { } until }]))
        {
            _workedDay = until.Date.AddDays(-1);
            _countedDays.UnionWith([FrameClock().Date, FrameClock().Date.AddDays(1), until.Date.AddDays(-1)]);
            return one.Any(SearchTerms.IsCjk) ? $"{(free.Groups["a"].Value == "明天" ? FrameClock().Date.AddDays(1) : FrameClock().Date):M月d日}到{until.Date.AddDays(-1):M月d日}哪几天有空？" : $"Which days are free from {FrameClock().Date.ToString("d MMMM", CultureInfo.InvariantCulture)} to {until.Date.AddDays(-1).ToString("d MMMM", CultureInfo.InvariantCulture)}?";
        }

        // 「再后面那个」, behind "the next deadline is …": the deadline behind it, and not what comes next in the calendar (12-27)
        if (NtBehindIt.Match(one) is { Success: true } behind && lines.FirstOrDefault(l => l.Due && l.Name.Length > 1 && behind.Groups["n"].Value.Trim().Equals(l.Name, StringComparison.OrdinalIgnoreCase)) is { Day: { } dueDay }
            && _talkSoFar.LastOrDefault() is { Answer.Length: > 0 } told9 && Regex.IsMatch(told9.Answer, @"截止|\bdue\b|deadline", NtLoose) && lines.Where(l => l.Due && l.Day > dueDay).OrderBy(l => l.Day).FirstOrDefault() is { } next9)
            return one.Any(SearchTerms.IsCjk) ? $"{next9.Name}什么时候截止？" : $"When is {next9.Name} due?";
        // "What is on Monday after 11?": the hours behind it, and not the whole day (12-27)
        if (NtOnAfter.Match(one) is { Success: true } after) return $"anything {after.Groups["w"].Value.ToLowerInvariant()} {after.Groups["h"].Value.Trim()} on {after.Groups["d"].Value.Trim()}?";
        return NtHoursAsked(one);
    }

    private static readonly Regex NtTillSaid = new(@"(?:[\u4e00-\u9fff]?到|至)(?:早上|上午|中午|下午|晚上)?(?:[一二三四五六七八九十两\d]{1,3}点(?:半|一刻|三刻|[一二三四五\d]{1,3}分?)?|\d{1,2}[:：]\d{2})|\b(?:till|until|til|to)\s+\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b)?", NtLoose);
    private static readonly Regex NtRangeIn = new(@"\bfrom\s+(?<a>\d[\d:.]*\s*(?:[ap]\.?m\.?)?)\s+(?:to|until|till)\s+(?<b>\d[\d:.]*\s*(?:[ap]\.?m\b\.?)?)|(?<a>(?:早上|上午|中午|下午|晚上|凌晨)[^，,。到]{1,6}点[^，,。到]{0,3})到(?<b>(?:早上|上午|中午|下午|晚上|凌晨)?[^，,。]{1,6}点(?:半|[一二三四五六七八九十\d]{1,3}分?|一刻|三刻)?)", NtLoose);
    private static readonly Regex NtOnAfter = new(@"^what\s+(?:is|do\s+i\s+have)\s+on\s+(?<d>(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?(?:\s+(?:of\s+)?[a-z]{3,9})?|[a-z]{3,9}\s+\d{1,2})\s+(?<w>after|before)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?|noon|lunch)\s*\?*$", NtLoose);

    private static readonly Regex NtBehindIt = new(@"^(?<n>.{2,40}?)(?:的)?(?:后面|之后|以后|下一个)(?:的)?(?:那个)?(?:是|有)?(?:什么|哪个|哪一个)[？?]?$|^what\s+(?:is|comes)\s+(?:next\s+)?after\s+(?:the\s+)?(?<n>.{2,50}?)\s*\?*$", NtLoose);

    private static bool LengthsNone(string said) => !SaidInFull.LengthsOf(OneSpelling.Of(said)).Any();

    private static readonly Regex NtDeedOn = new(@"^Add\s+(?<n>(?:sign|submit|send|buy|pay|return|renew|print|e-?mail|finish|complete|hand\s+in|fill\s+(?:in|out)|register|apply|order|collect|pick\s+up|drop\s+off|wash|clean|water|charge|fix|repair|cancel|upload|download|reply|post|top\s+up|confirm|return)\b[^,.]{1,50}?)\s+on\s+(?<d>[^,.]{2,30})\.?$|^加(?:一个|个)?(?<n>(?:签|交(?!流|响|谊|接|友|班)|买|还|寄|付|缴|打印|复印|领|退|充|订|报名|注册|申请|填|回复|续|补交|提交|上传)[^，,。]{1,20})[，,](?<d>[^，,。]{2,14})。?$", NtLoose);

    private static string NtHoursAsked(string one)
    {
        if (NtFreeFrom.Match(one) is { Success: true } hours && int.TryParse(hours.Groups["a"].Value, out var a) && int.TryParse(hours.Groups["b"].Value, out var b) && a is >= 1 and <= 12 && b is >= 1 and <= 12)
        {
            var (from, to) = a >= 8 && a <= 11 ? ("am", b > a || b == 12 && a < 12 && b != 12 ? "am" : "pm") : ("pm", "pm");
            if (b == 12) to = "pm";
            return $"{one[..hours.Groups["a"].Index]}{a}{hours.Groups["am"].Value} {from} to {b}{hours.Groups["bm"].Value} {to}{one[(hours.Index + hours.Length)..]}";
        }

        return one;
    }

    private static readonly Regex
        NtFreeUntil = new(@"^从(?<a>今天|明天|现在)(?:开始)?到(?<x>.{2,30}?)(?:之前|以前|前|那天)?(?:中间|之间|这段时间|期间)?(?:，)?(?:有)?哪(?:几|些)天(?:是)?(?:全|都|完全)?(?:有空|空(?:着|闲)?|没(?:有)?(?:安排|事)|空闲)(?:的)?[？?]?$|^which\s+days\s+(?:are\s+(?:completely\s+)?free\s+)?(?:between|from)\s+(?<a>now|today)\s+(?:and|to|until)\s+(?<x>.{2,40}?)(?:\s+are\s+(?:completely\s+)?free)?\s*\?*$", NtLoose),
        NtFreeFrom = new(@"(?<=^am\s+i\s+free\b.{0,40}\bfrom\s)(?<a>\d{1,2})(?<am>:\d{2})?\s+(?:to|till?|until)\s+(?<b>\d{1,2})(?<bm>:\d{2})?(?=\s*\?*$)", NtLoose);

    /// <summary>Every hour of this plain sentence was counted by the program.</summary>
    private bool NtCounted(string plain) => _workedHours.Count > 0 && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(plain, FrameClock().Date), FrameClock().Date)) is { Count: > 0 } times && times.All(t => _workedHours.Contains(t.Start));

    /// <summary>"coach wants the thursday session half an hour earlier", written as a move to 5:30 of what begins at five: how far it goes was said, so where it goes is counted (12-27).</summary>
    private List<string> NtShifted(List<string> say, string said, List<MeaningLine> lines)
    {
        if (say.Count is 0 or > 4 || ShiftSaid(said) is not { Days: 0 } by || by.Time == TimeSpan.Zero || ChWrongWay.IsMatch(said)) return say;
        var today = FrameClock().Date;
        var words = lines.Where(l => l.Name.Length > 1).Aggregate(said, (t, l) => t.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase));
        var (known, hours) = (NtLines(lines), NumbersIn(words));
        return [.. say.Select(raw =>
        {
            var one = raw.Trim();
            var zh = one.StartsWith('把') || !Regex.IsMatch(one, "^[a-z]", NtLoose);
            if (VerbOf(one.TrimEnd('.', '。'), zh) is not "move" || NtCounted(one) || MeantShift.IsMatch(one) || Regex.IsMatch(one, @"\b(?:ends?|until|till|finish\w*)\b|结束", NtLoose) || NtSubject.Match(one) is not { Success: true } subject) return raw;
            var name = subject.Groups["n"].Value.Trim();
            var rest = one.Replace(name, " ", StringComparison.OrdinalIgnoreCase);
            if (IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(rest, today), today)) is not [var to] || !to.EndAssumed && to.End is { Length: > 0 } || !TimeOnly.TryParse(to.Start, CultureInfo.InvariantCulture, out var at)) return raw;
            if (hours.Any(h => h % 12 == at.Hour % 12) || NtHasHour(words, today)) return raw;   // the hour itself was said
            var on = AkDaysOf(one);
            var its = known.Where(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && l.Start is not null).ToList();
            if (its.Count > 1) its = its.Where(l => (on.Count > 0 ? on : AkDaysOf(said)).Contains(l.Day!.Value.Date)).ToList();
            if (its is not [{ Start: { } own, Day: { } day }] || on.Any(d => d != day.Date)) return raw;
            var minutes = own.ToTimeSpan().TotalMinutes + by.Time.TotalMinutes;
            if (minutes is < 0 or >= 1440 || SameClock(to.Start, new TimeOnly((int)minutes / 60, (int)minutes % 60).ToString("HH:mm", CultureInfo.InvariantCulture))) return raw;
            var counted = new TimeOnly((int)minutes / 60, (int)minutes % 60);
            _workedHours.Add(counted.ToString("HH:mm", CultureInfo.InvariantCulture));
            _countedDays.Add(day.Date);
            NoteMeant($"how far it goes was said: {own:HH\\:mm} becomes {counted:HH\\:mm}");
            return zh ? $"把{(known.Count(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) > 1 ? NtOfDay(name, day.Date, true) : name)}改到{DayText(day.Date, false)}{NtClock(counted, true)}。" : $"Move {(known.Count(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) > 1 ? NtOfDay(name, day.Date, false) : name)} to {DayText(day.Date, true)} at {NtClock(counted, false)}.";
        })];
    }

    /// <summary>"marathon starts at 7", of what the student has put down "from 6 to 11pm": its end was said, so only the start moves (12-27: it ran on until midnight).</summary>
    private List<string> NtStartOnly(List<string> say, string said, List<MeaningLine> lines)
    {
        if (say.Count > 1) return [.. say.SelectMany(x => NtEndKept.IsMatch(x) ? NtStartOnly([x], said, lines) : [x])];
        if (say is not [{ } only]) return say;
        // 「把招新日改到下午1点开始，结束时间不变」: the reader wrote that its end stays (12-27: it moved along all the same)
        var keeps = NtEndKept.Match(only);
        if (!keeps.Success && (!NtStarts.IsMatch(said) || NtEndWord.IsMatch(said)) || keeps.Success && SaidInFull.LengthsOf(only).Any()) return say;
        var one = (keeps.Success ? only[..keeps.Index] : only).Trim();
        var zh = one.StartsWith('把') || !Regex.IsMatch(one, "^[a-z]", NtLoose);
        if (VerbOf(one.TrimEnd('.', '。'), zh) is not "move" || Regex.IsMatch(one, @"\bend\s+at\b|结束", NtLoose) || NtLines(lines).Where(l => l.Name.Length > 1 && l.Start is not null && l.End is not null && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).ToList() is not [{ Start: { } from, End: { } until, Day: { } day } its]) return say;
        var today = FrameClock().Date;
        var rest = one.Replace(its.Name, " ", StringComparison.OrdinalIgnoreCase);
        if (AkDaysOf(rest) is { Count: > 0 } on && on.Any(d => d != day.Date) || BareHourIn(OneSpelling.Of(rest)) is not { } bare && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(rest, today), today)) is not [{ EndAssumed: true }]) return say;
        // the end is the student's own only where both ends were said
        var untilSaid = keeps.Success || _talkSoFar.Any(t => IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(OneSpelling.Of(t.Said), today), today)).Any(x => !x.EndAssumed && x.End is { } e && SameClock(e, until.ToString("HH:mm", CultureInfo.InvariantCulture))));
        if (!untilSaid) return say;
        var hour = IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(rest, today), today)) is [{ Start: { } typed }] && TimeOnly.TryParse(typed, CultureInfo.InvariantCulture, out var at0) ? at0 : (TimeOnly?)null;
        if (hour is not { } at) return say;
        // the half of the day that is nearest to where it was
        if (Math.Abs((at.ToTimeSpan() - from.ToTimeSpan()).TotalHours) > 6) at = at.AddHours(12);
        if (at >= until) return say;
        if (!keeps.Success && NwReader && ((until - at).TotalMinutes < 45 || (until - at).TotalMinutes * 2 < (until - from).TotalMinutes) && (until - from).TotalMinutes > (until - at).TotalMinutes) return say;   // 「半点开始吧」 of a lunch from twelve to one: hardly anything would be left, and all of it moves (12-28)
        foreach (var h in new[] { at, until }) _workedHours.Add(h.ToString("HH:mm", CultureInfo.InvariantCulture));
        _countedDays.Add(day.Date);
        var plain = zh ? $"把{its.Name}改到{DayText(day.Date, false)}{NtClock(at, true)}到{NtClock(until, true)}。" : $"Move {its.Name} to {DayText(day.Date, true)} from {NtClock(at, false)} to {NtClock(until, false)}.";
        NoteMeant("its end was said, so only the start moves: " + plain);
        return [plain];
    }

    private static readonly Regex NtEndKept = new(@"[，,]\s*(?:结束(?:的)?(?:时间)?|几点结束)(?:还是|都)?(?:不[变动改]|照旧)\s*[。.]?$|,?\s+(?:and\s+)?(?:keep\s+the\s+end(?:\s+time)?|the\s+end\s+stays(?:\s+the\s+same)?|same\s+end)\s*\.?$", NtLoose);

    private static readonly Regex
        NtStarts = new(@"\b(?:starts?|begins?|starting|beginning|kicks?\s+off)\b|开始|开场|开演|开播", NtLoose),
        NtEndWord = new(@"\b(?:ends?|ending|finish\w*|until|till?|over|long|hours?|mins?|minutes?|earlier|later)\b|结束|到.{1,6}(?:为止|结束)|小时|分钟|提前|推迟|早|晚(?!上)", NtLoose);

    /// <summary>
    /// "lab report 3 wont be done by wed, put sunday", written as a move to Sunday: what cannot be ready by its day goes to a day behind it, and never to one before it (12-27: it was
    /// written four days earlier). The same the other way round for "bring it forward to monday". Only for a day that was said as a weekday; a date stands as it was said.
    /// </summary>
    private List<string> NtLater(List<string> say, string said, List<MeaningLine> lines)
    {
        var (later, sooner) = (NtNeedsMore.IsMatch(said), NtSooner.IsMatch(said));
        if (say.Count is 0 or > 4 || later == sooner || !NtWeekdaySaid.IsMatch(said) || NtDateSaid.IsMatch(said)) return say;
        // a task has a last day and no hour (12-27: "lab report 3 won't be done by wednesday, put sunday" went to the Sunday before that Wednesday)
        List<MeaningLine> known = [.. NtLines(lines), .. lines.Where(l => l.Start is null && l.Day is not null && l.Name.Length > 1).GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.LastOrDefault(l => l.TaskCard) ?? g.First())];
        return [.. say.Select(raw =>
        {
            var one = raw.Trim();
            var zh = one.StartsWith('把') || !Regex.IsMatch(one, "^[a-z]", NtLoose);
            if (VerbOf(one.TrimEnd('.', '。'), zh) is not "move" || known.Where(l => l.Day is not null && l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).OrderByDescending(l => l.Name.Length).ToList() is not [{ Day: { } was } its, ..] all
                || all.Count(l => l.Name.Length == its.Name.Length) > 1 || AkDaysOf(one.Replace(its.Name, " ", StringComparison.OrdinalIgnoreCase)) is not [var goes]) return raw;
            // 「桌游局往后推一周，还有把普拉提挪到周六中午12点」: the word of more time is of the other thing (12-27)
            if (say.Count > 1 && NtParts.Split(said).Where(c => SharedWith(c, its.Name, its.Name.Any(SearchTerms.IsCjk)).Length > (its.Name.Any(SearchTerms.IsCjk) ? 1 : 3)).ToList() is { Count: > 0 } ofIt && !ofIt.Any(c => (later ? NtNeedsMore : NtSooner).IsMatch(c))) return raw;
            var day = goes;
            // 「周五那个往后挪一个小时」: the day tells which one it is, and not where it goes (12-29: "on the 18th there is no lecture")
            if (NwReader && later && day == was.Date && ShiftSaid(one) is not null) return raw;
            // 「下午三点能不能改到四点半 因为那天早上我要上班来不及」: later on the same day is late enough (12-28)
            if (NwReader && later && day == was.Date && its.Start is { } from0 && HourSaid.Matches(one.Replace(its.Name, " ", StringComparison.OrdinalIgnoreCase)) is [var hour0, ..] && FbHourIn(hour0.Value.Trim(), from0) is { } goesTo && goesTo > from0) return raw;
            while (later && day <= was.Date) day = day.AddDays(7);
            while (sooner && day >= was.Date && day.AddDays(-7) >= FrameClock().Date) day = day.AddDays(-7);
            if (day == goes) return raw;
            _workedDay = day;
            _countedDays.Add(day);
            NoteMeant($"{(later ? "it needs more time" : "it is to be sooner")}: {goes:yyyy-MM-dd} becomes {day:yyyy-MM-dd}");
            return NtPutDay(one, day);
        })];
    }

    private static readonly Regex NtParts = new(@"[，,；;。!！]|\.(?!\d)|\band\b|\balso\b|还有|另外|顺便|然后", NtLoose);

    private static readonly Regex
        NtNeedsMore = new(@"\b(?:won['’]?t|can['’]?t|cannot|couldn['’]?t|not\s+going\s+to|never\s+gonna|not\s+gonna|no\s+way)\b[^.!?]{0,40}\b(?:done|ready|finish\w*|make\s+it|complete\w*|in\s+time)\b|\b(?:more\s+(?:time|days)|extension|extend\w*|postpone\w*|(?:push|put|move)\w*\s+(?:it\s+|that\s+)?back|delay\w*)\b|(?:做|写|交|赶|弄|搞|看|复习|完成)不(?:完|了|及|出来)|来不及|赶不(?:上|及|完)|多给|宽限|延(?:期|后|长|到)|推迟|往后|拖(?:到|几天|两天)", NtLoose),
        NtSooner = new(@"\bbring\w*\s+(?:it\s+|that\s+|the\s+\w+\s+)?(?:forward|up)\b|\bsooner\b|提前到|提早到|往前(?:挪|移|提|放)?到", NtLoose),
        NtDateSaid = new(@"\b\d{1,2}(?:st|nd|rd|th)\b|\b\d{1,2}\s*[/.-]\s*\d{1,2}\b(?!\s*[ap]\.?m)|\b\d{1,2}\s+(?:of\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b|\b(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d{1,2}\b|(?:\d{1,2}|[一二三四五六七八九十]{1,3})\s*[号日]", NtLoose),
        NtWeekdaySaid = new(@"\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|(?:周|星期|礼拜)[一二三四五六日天]", NtLoose);

    /// <summary>"push it to thursday, no friday, ugh no keep it wednesday": of the days said one after the other the last one counts (12-27).</summary>
    private List<string> NtLastSaid(List<string> say, string said, List<MeaningLine> lines)
    {
        // "no keep it wednesday", and then "make it start at one and end at four", read with the Thursday that was taken back (12-27)
        if (say is [{ } again] && _daysDropped is { } dropped && _turnNo - dropped.Turn <= 2 && _turnNo != dropped.Turn && AkDaysOf(said).Count == 0 && NtSubject.Match(again) is { Success: true } whose && whose.Groups["n"].Value.Trim().Equals(dropped.Name, StringComparison.OrdinalIgnoreCase)
            && AkDaysOf(again.Replace(dropped.Name, " ", StringComparison.OrdinalIgnoreCase)) is [var goesTo] && goesTo != dropped.Kept && dropped.Days.Contains(goesTo))
        {
            _countedDays.Add(dropped.Kept);
            var stays = NtPutDay(again.Trim(), dropped.Kept);
            NoteMeant("that day was taken back before: " + stays);
            return [stays];
        }

        if (say is not [{ } only] || NtNo.Matches(said) is not { Count: > 0 } turns) return say;
        var one = only.Trim();
        var zh = one.StartsWith('把') || !Regex.IsMatch(one, "^[a-z]", NtLoose);
        if (VerbOf(one.TrimEnd('.', '。'), zh) is not "move" || NtSubject.Match(one) is not { Success: true } subject) return say;
        var name = subject.Groups["n"].Value.Trim();
        var last = turns[^1];
        // 「下周五，不是今天」, "no, not friday": the day behind it is the one it is not
        if (NtNegates.IsMatch(said[(last.Index + last.Length)..])) return say;
        if (AkDaysOf(one.Replace(name, " ", StringComparison.OrdinalIgnoreCase)) is not [var goes] || AkDaysOf(said[(last.Index + last.Length)..]) is not [var end] || end == goes || !AkDaysOf(said[..last.Index]).Contains(goes)) return say;
        var written = NtPutDay(one, end);
        NoteMeant("the last day said counts: " + written);
        _daysDropped = ([.. AkDaysOf(said[..last.Index])], end, name, _turnNo);
        return [written];
    }

    private (HashSet<DateTime> Days, DateTime Kept, string Name, int Turn)? _daysDropped;

    private static readonly Regex
        NtNo = new(@"(?<![\w'’])(?:no|nope|wait|actually|sorry|scratch\s+that)(?![\w'’])|不对|不不|算了|还是|哦不|错了", NtLoose),
        NtNegates = new(@"^\W*(?:not|isn['’]?t|is\s+not|不是|不要|不在|别)", NtLoose),
        NtDayAhead = new(@"^(?<v>Move|Make|Rename|Delete|Cancel|Mark|Set\s+the\s+(?:place|note)\s+of)\s+(?:the\s+)?(?<d>(?:this\s+|next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|tonight)(?:['’]s)?\s+(?<r>\S.*)$", NtLoose),
        NtBareSpan = new(@"(?<![\d:：.])(?<!上午|下午|晚上|早上|中午|凌晨|傍晚)(?<a>[一二两三四五六七八九十\d]{1,3}点(?:半|一刻|三刻)?)(?:到|至)(?<b>[一二两三四五六七八九十\d]{1,3}点(?:半|一刻|三刻)?)(?!\d)|\bfrom\s+(?<a>\d{1,2}(?:[:.]\d{2})?)\s+to\s+(?<b>\d{1,2}(?:[:.]\d{2})?)(?!\s*[ap]\.?m\b|\d)", NtLoose),
        NtEndsAt = new(@"^make\s+(?<n>.+?)\s+end\s+at\s+(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?\s*(?<am>a\.?m\.?|in\s+the\s+morning)?\s*[.!]*$|^把(?<n>.+?)的结束时间改到(?:凌晨|半夜)(?<h>\d{1,2})[:：点](?<m>\d{2})?分?\s*[。]?$", NtLoose),
        NtFromTo = new(@"^make\s+(?<n>.+?)\s+from\s+(?<a>\d[\w:. ]{0,8}?)\s+to\s+(?<b>\d[\w:. ]{0,8}?)\s*[.!]*$", NtLoose),
        // a show, a class or a meeting that "starts" earlier moves as a whole; one that has to be there earlier does not
        NtStartBy = new(@"\b(?:come|be\s+there|be\s+in|arrive|show\s+up|turn\s+up|get\s+there|go\s+in|get\s+in)\b[^,.;]{0,24}?" + NtSpanEn + @"\s+(?<d>earl(?:y|ier)|later?)\b"
            + "|(?<d>早|提前|提早|晚|推迟|迟)" + NtSpanZh + @"\s*(?:到|来|去|过去|上班|到岗|开工|进场|报到)|(?<d>早|晚|迟)(?:来|到|去)(?:个)?" + NtSpanZh, NtLoose),
        NtBeginBy = new(@"\b(?:start(?:s|ing)?|begin(?:s|ning)?)\b[^,.;]{0,24}?" + NtSpanEn + @"\s+(?<d>earl(?:y|ier)|later?)\b|(?<d>早|提前|提早|晚|推迟|迟)" + NtSpanZh + @"\s*(?:开始|开场|开门|开)|(?<d>早|晚|迟)开始(?:个)?" + NtSpanZh, NtLoose),
        NtEndGoesToo = new(@"(?<d>提[早前]|早|推[迟后]|延后|晚|迟)(?:开始)?(?:个)?" + NtSpanZh + @"[^。]{0,6}?(?:结束|散场|下课|完)(?:时间)?(?:也|都)(?:是|跟着|一起|一样|同样)*(?:提[早前]|早|推[迟后]|延后|晚|迟|往[前后])|\b(?:start(?:s|ing)?|begin(?:s|ning)?)\b[^,.;]{0,16}?" + NtSpanEn + @"\s+(?<d>earlier|later)\b[^.;]{0,12}?\b(?:ends?|ending|finish(?:es|ing)?)\b[^.;]{0,16}?\b(?:too|as\s+well|the\s+same|also)\b", NtLoose),
        NtEndBy = new(@"\b(?:finish(?:es|ed)?|ends?|leaves?|gets?\s+(?:off|out)|knocks?\s+off|over|done)\b[^,.;]{0,16}?" + NtSpanEn + @"\s+(?<d>earl(?:y|ier)|later?)\b|" + NtSpanEn + @"\s+(?<d>earlier|later|early)\s+(?:finish|end)\b"
            + "|(?<d>早|提前|提早|晚|推迟|延后|延迟|迟)" + NtSpanZh + @"\s*(?:走|下班|收工|结束|散|放学|下课|收摊|回)|(?<d>早|晚|迟)(?:走|下班|结束|收工|散)(?:个)?" + NtSpanZh + "|(?:走的点儿?|走的时间|结束(?:的)?(?:时间)?|下班|收工)(?:也|都)?(?<d>早|晚|提前|推迟)" + NtSpanZh, NtLoose);

    /// <summary>"bank shift now finishes 2 hrs early", 「早一个小时到，走的时间不变」, 「晚一个小时去 五点那个结束不变」: one end moves, or each by its own, and where they stand then is counted here. Read as "an hour later" the whole of it moved, and that was written at once (12-27).</summary>
    private List<string> NtSides(List<string> say, string said, List<MeaningLine> lines)
    {
        if (say.Count is 0 or > 4) return say;
        var words = lines.Where(l => l.Name.Length > 1).Aggregate(said, (t, l) => t.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase));
        var (s, e) = (NtStartBy.Match(words), NtEndBy.Match(words));
        if (!s.Success && (e.Success || ChEndStays.IsMatch(said))) s = NtBeginBy.Match(words);
        // 「复习会提早一个钟 结束也提早」: the whole of it, by as much (12-27: read as one hour shorter)
        if (!s.Success && !e.Success && NtEndGoesToo.Match(words) is { Success: true } whole9)
        {
            s = whole9;
            e = whole9;
        }

        static bool Sooner(Match m) => Regex.IsMatch(m.Groups["d"].Value, "^(?:早|提)|^earl", NtLoose);
        static int By(Match m) => m.Success && SaidInFull.LengthsOf(Regex.Replace(m.Groups["n"].Value, "刻(?!钟)", "刻钟")).ToList() is [> 0 and var minutes] ? Sooner(m) ? -minutes : minutes : 0;
        // later, and nothing said of its end: the whole of it goes along
        if (s.Success && !e.Success && !Sooner(s) && !ChEndStays.IsMatch(said) || !s.Success && !e.Success) return say;
        var (byStart, byEnd) = (By(s), By(e));
        if (byStart == 0 && byEnd == 0 || s.Success && byStart == 0 || e.Success && byEnd == 0) return say;
        var known = NtLines(lines);
        List<(string Name, DateTime Day)> done = [];
        List<string> each = [];
        foreach (var raw in say)
        {
            var one = raw.Trim();
            var zh = one.StartsWith('把') || !Regex.IsMatch(one, "^[a-z]", NtLoose);
            if (VerbOf(one.TrimEnd('.', '。'), zh) is not "move" || NtSubject.Match(one) is not { Success: true } subject) return say;
            var name = subject.Groups["n"].Value.Trim();
            var on = AkDaysOf(one);
            var its = known.Where(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (its.Count > 1) its = its.Where(l => (on.Count > 0 ? on : AkDaysOf(said)).Contains(l.Day!.Value.Date)).ToList();
            if (its is not [{ Start: { } a, End: { } b, Day: { } day }] || on.Any(d => d != day.Date)) return say;
            if (done.Contains((name, day.Date))) continue;
            done.Add((name, day.Date));
            var (from, until) = (a.ToTimeSpan().TotalMinutes + byStart, b.ToTimeSpan().TotalMinutes + byEnd);
            if (from < 0 || until >= 24 * 60 || until <= from) return say;
            var (a2, b2) = (new TimeOnly((int)from / 60, (int)from % 60), new TimeOnly((int)until / 60, (int)until % 60));
            _workedHours.Add(a2.ToString("HH:mm", CultureInfo.InvariantCulture));
            _workedHours.Add(b2.ToString("HH:mm", CultureInfo.InvariantCulture));
            _countedDays.Add(day.Date);
            var called = known.Count(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) > 1 ? NtOfDay(name, day.Date, zh) : name;
            each.Add(zh ? $"把{called}改到{DayText(day.Date, false)}{NtClock(a2, true)}到{NtClock(b2, true)}。" : $"Move {called} to {DayText(day.Date, true)} from {NtClock(a2, false)} to {NtClock(b2, false)}.");
        }

        NoteMeant("where its ends stand then: " + string.Join(" // ", each));
        return each;
    }

    private static readonly Regex
        NtOtherName = new(@"改成|改为|改作|换成|不是|写错|打错|错别?字|应该是|其实是|叫|\b(?:should\s+(?:be|say)|not|typo|spel(?:t|led|ling)|wrong|change|actually)\b", NtLoose),
        NtWeekNumber = new(@"\bweek\s+(?:\d{1,2}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen)\b|第[一二三四五六七八九十\d]{1,3}周", NtLoose),
        NtWhenIs = new(@"^when\s+is\s+(?<x>[^?]{2,60}?)\s*\?*$|^(?<x>[^？?]{2,40}?)(?:是|在)?(?:什么时候|哪一?天)[？?]*$", NtLoose),
        NtDayOfZh = new(@"(?<x>[\u4e00-\u9fffA-Za-z0-9 ]{0,12}?)(?:的)?(?:(?<b>(?:前|头)一?(?:天|晚|夜|日))|(?<s>(?:那|当|同一?)(?:天|晚|日)))", NtLoose),
        NtDayOfEn = new(@"(?<!\b(?:same|that|this)\s+)\b(?:(?<b>(?:day|night|evening|morning)\s+before)|(?<s>(?:day|morning|evening|night)\s+of))\s+(?<x>" + NtThing + @")|(?<!\b(?:same|that|this)\s+)\b(?<b>(?:day|night|evening)\s+before)\b", NtLoose);

    /// <summary>「补考前一天晚上」 written with the day of the 补考, "the night before the heats": the day is counted from the thing that is named beside it. It was thrown away as a day nobody had said, and asked for (12-27).</summary>
    private List<string> NtDays(List<string> say, string said, List<MeaningLine> lines)
    {
        var chinese = said.Any(SearchTerms.IsCjk);
        var marks = (chinese ? NtDayOfZh : NtDayOfEn).Matches(said).ToList();
        // "ok its seven pm", after "night before the meet uh bus leaves at i think six or seven": the day was said in the sentence before
        if (marks.Count == 0 && _talkSoFar.LastOrDefault() is { Said: { Length: > 0 } ahead0 } && AkDaysOf(said).Count == 0 && NtHasHour(said, FrameClock().Date) && (chinese ? NtDayOfZh : NtDayOfEn).IsMatch(ahead0))
        {
            foreach (var on in say.Where(s => DxNewOf(s) is not null).SelectMany(s => AkDaysOf(s)))
                if (lines.Any(l => l.Day?.Date == on || l.Day?.Date == on.AddDays(1))) _countedDays.Add(on);
            return say;
        }

        if (marks.Count == 0) return say;
        var known = lines.Where(l => l.Day is not null && l.Name.Length > 1).ToList();
        List<string> counted = [];
        foreach (var raw in say)
        {
            var one = raw;
            if (VerbOf(one.Trim().TrimEnd('.', '。'), one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^(?:add|move)", NtLoose)) is not ("add" or "task") || AkDaysOf(one) is not [var read]) { counted.Add(one); continue; }
            var own = DxNewOf(one) ?? string.Empty;
            var others = known.Where(l => !l.Name.Equals(own, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var mark in marks)
            {
                var ahead = mark.Groups["b"].Success;
                var fits = NtNamed(mark.Groups["x"].Value, string.Empty, others);
                if (fits.Count == 0 && NtPronoun.IsMatch(mark.Groups["x"].Value)) fits = others.Where(l => SharedWith(said, l.Name, chinese) is { } shared && shared.Length > (chinese ? 1 : 3)).ToList();
                if (fits.Select(l => l.Day!.Value.Date).Distinct().ToList() is not [var its])
                {
                    // the reader knows which it is: something stands on that day, or on the one behind it
                    if (known.Any(l => l.Day!.Value.Date == (ahead ? read.AddDays(1) : read))) _countedDays.Add(read);
                    continue;
                }

                if (ahead && read == its && marks.Count == 1 && its > FrameClock().Date) { one = NtPutDay(one, its.AddDays(-1)); _countedDays.Add(its.AddDays(-1)); NoteMeant("the day before it: " + one); }
                else if (read == (ahead ? its.AddDays(-1) : its)) _countedDays.Add(read);
            }

            counted.Add(one);
        }

        return counted;
    }

    private static string? DxNewOf(string say) => (say.Any(SearchTerms.IsCjk) && !say.StartsWith("Add", StringComparison.OrdinalIgnoreCase) ? DxNewZh : DxNewEn).Match(say.Trim()) is { Success: true } n ? n.Groups["x"].Value.Trim() : null;

    /// <summary>A name that is written a little otherwise than it stands: 「火锅店的兼职」, 「古汉语」 of 「古代汉语」, "drop off Nursery fees form" of "drop off the fees form".</summary>
    private static string NtKnown(string one, List<string> names, List<MeaningLine> lines)
    {
        // "quiet revision" of the card "revision": the whole name of a card that waits stands in it, with one word more (12-27)
        if (NtSubject.Match(one) is { Success: true } wider && wider.Groups["n"].Value.Trim() is { Length: > 5 } wide && !wide.Any(SearchTerms.IsCjk) && !names.Contains(wide, StringComparer.OrdinalIgnoreCase)
            && lines.Where(l => l.Card && l.Name.Length > 4 && Regex.IsMatch(wide, $@"^(?:\w+\s+{Regex.Escape(l.Name)}|{Regex.Escape(l.Name)}\s+\w+)$", NtLoose)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var within]) return one.Remove(wider.Groups["n"].Index, wider.Groups["n"].Length).Insert(wider.Groups["n"].Index, within);
        if (names.Count == 0 || names.Any(n => one.Contains(n, StringComparison.OrdinalIgnoreCase)) || NtSubject.Match(one) is not { Success: true } subject || subject.Groups["n"].Value.Trim() is not { Length: > 2 } x) return one;
        var chinese = x.Any(SearchTerms.IsCjk);
        var hours = Regex.IsMatch(one, @"\bplace\b|\bend\s+at\b|\b(?:longer|shorter)\b|地点|结束时间", NtLoose);
        var stand = names.Where(n => !hours || lines.Any(l => l.Start is not null && l.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
        List<string> fits;
        if (chinese)
        {
            var bare = x.Replace("的", string.Empty, StringComparison.Ordinal);
            fits = stand.Where(n => n.Replace("的", string.Empty, StringComparison.Ordinal).Equals(bare, StringComparison.OrdinalIgnoreCase)).ToList();
            static bool Within(string small, string big) { var i = 0; foreach (var c in big) if (i < small.Length && char.ToLowerInvariant(small[i]) == char.ToLowerInvariant(c)) i++; return i == small.Length; }
            // 「吃顿好的庆祝」 of 「庆祝吃顿好」: the same characters in another order
            static bool Turned(string a, string b) => a.Distinct().Intersect(b.Distinct()).Count() * 5 >= 4 * Math.Max(a.Distinct().Count(), b.Distinct().Count());
            if (fits.Count == 0 && bare.Length >= 4) fits = stand.Where(n => n.Length >= 4 && n.Any(SearchTerms.IsCjk) && Turned(bare, n)).ToList();
            if (fits.Count == 0 && bare.Length >= 3) fits = stand.Where(n => n.Any(SearchTerms.IsCjk) && (Within(bare, n) && bare.Length * 2 >= n.Length || Within(n, bare) && n.Length * 2 >= bare.Length)).ToList();
        }
        else
        {
            static HashSet<string> Words(string s) => [.. Regex.Matches(s.ToLowerInvariant(), "[a-z0-9]{2,}").Select(m => m.Value).Where(w => w is not ("the" or "my" or "for" or "of" or "to" or "at" or "in" or "on" or "and" or "with"))];
            var mine = Words(x);
            var shares = stand.Select(n => (Name: n, Words: Words(n))).Where(n => n.Words.Count > 0 && mine.Count > 0).Select(n => (n.Name, Share: (double)n.Words.Intersect(mine).Count() / Math.Max(n.Words.Count, mine.Count))).Where(n => n.Share >= 0.6).OrderByDescending(n => n.Share).ToList();
            fits = shares.Count > 0 ? shares.Where(n => n.Share > shares[0].Share - 0.01).Select(n => n.Name).ToList() : [];
            // "quiet revision" of the card "revision": a waiting card whose whole name stands in it, and only one (12-27)
            if (fits.Count == 0) fits = stand.Where(n => lines.Any(l => l.Card && l.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) && Words(n) is { Count: > 0 } whole && whole.IsSubsetOf(mine) && mine.Count - whole.Count == 1 && whole.Any(w => w.Length > 4)).ToList();
        }

        return fits is [var only] ? one.Remove(subject.Groups["n"].Index, subject.Groups["n"].Length).Insert(subject.Groups["n"].Index, only) : one;
    }

    /// <summary>"doctor say only morning free, 9:15", read as "to 9:15"; "ill do it the night before … 8 oclock", read as "at 8": the half of the day stands in the sentence.</summary>
    private static string NtHalf(string one, string said, List<string> names)
    {
        if (one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^(?:add|move|make)\\b", NtLoose) || !Regex.IsMatch(one, "^(?:add|move|make)\\b", NtLoose) || NtBareEn.Matches(one) is not [{ } bare]) return one;
        if (Regex.IsMatch(one, @"\d\s*[ap]\.?m\b|\b(?:morning|afternoon|evening|noon|night|midnight)\b", NtLoose) || bare.Groups["h"].Value.StartsWith('0')) return one;
        var words = names.OrderByDescending(n => n.Length).Aggregate(said, (t, n) => t.Replace(n, " ", StringComparison.OrdinalIgnoreCase));
        if (Regex.IsMatch(words, @"\bnot\b|\binstead\s+of\b|\d\s*[ap]\.?m\b", NtLoose)) return one;
        var halves = NtHalfSaid.Matches(words);
        var (am, pm) = (halves.Any(h => h.Groups["am"].Success), halves.Any(h => h.Groups["pm"].Success));
        if (am == pm || int.Parse(bare.Groups["h"].Value, CultureInfo.InvariantCulture) is not (>= 1 and <= 12 and var h9) || am && h9 is 12 or < 5 || pm && h9 == 12) return one;
        return one.Insert(bare.Index + bare.Length, am ? " am" : " pm");
    }

    /// <summary>One plain sentence for two things of the same name, when the words mean both.</summary>
    private List<string> NtEach(List<string> say, string said, List<MeaningLine> lines)
    {
        if (say.Count > 3 || !NtBoth.IsMatch(said)) return say;
        var known = NtLines(lines);
        List<string> each = [];
        for (var i = 0; i < say.Count; i++)
        {
            var one = say[i];
            var its = NtSubject.Match(one) is { Success: true } subject && !subject.Groups["d"].Success ? known.Where(l => l.Name.Equals(subject.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).GroupBy(l => l.Day!.Value.Date).Select(g => g.First()).OrderBy(l => l.Day).ToList() : [];
            var saidDays = AkDaysOf(said);
            // "both make 1 hr longer", of the two parts of the lab report that were just put under To confirm: the reading has a name nobody has ("STA201 lab report work", 12-27)
            if (its.Count == 0 && NtSubject.Match(one) is { Success: true } noOne && !lines.Any(l => l.Name.Equals(noOne.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) && VerbOf(one.Trim().TrimEnd('.', '。'), one.Any(SearchTerms.IsCjk)) is "move" or "place" && _madeAll.Where(m => _turnNo - m.Turn <= 4 && Gate.Get(m.Id) is { Status: Contracts.ProposalStatus.Pending }).ToList() is { Count: 2 } put
                && put[0].Title != put[1].Title && put.All(p => SharedWith(noOne.Groups["n"].Value, p.Title, p.Title.Any(SearchTerms.IsCjk)).Length > 1))
            {
                var onIt = say.Count == 2 ? put.Where(p => AkDaysOf(one).Contains(p.Day.ToDateTime(TimeOnly.MinValue))).ToList() : [];
                if (say.Count == 2 && onIt.Count != 1) { each.Add(one); continue; }
                var bare = say.Count == 2 ? Regex.Replace(one, @"\s+on\s+(?:mon|tues|wednes|thurs|fri|satur|sun)day\b", string.Empty, NtLoose) : one;
                foreach (var p in say.Count == 2 ? onIt : put) if (NtSubject.Match(bare) is { Success: true } whose) each.Add(bare.Remove(whose.Groups["n"].Index, whose.Groups["n"].Length).Insert(whose.Groups["n"].Index, BareName(p.Title)));
                NoteMeant("the two just put down: " + string.Join(" // ", each));
                continue;
            }

            if (its.Count < 2 || AkDaysOf(one).Count > 0 && Regex.IsMatch(one, @"^make\b|\bon\s+(?:mon|tue|wed|thu|fri|sat|sun)", NtLoose) && its.Any(l => AkDaysOf(one).Contains(l.Day!.Value.Date))) { each.Add(one); continue; }
            if (saidDays.Count > 1 && its.Where(l => saidDays.Contains(l.Day!.Value.Date)).ToList() is { Count: > 1 } onThem) its = onThem;
            else if (its.Count != 2) { each.Add(one); continue; }
            // the one another sentence of the reading is about already
            var taken = say.Where((x, j) => j != i && x.Contains(its[0].Name, StringComparison.OrdinalIgnoreCase)).SelectMany(x => AkDaysOf(x)).ToHashSet();
            var left = its.Where(l => !taken.Contains(l.Day!.Value.Date)).ToList();
            if (left.Count == 0) { each.Add(one); continue; }
            var at = NtSubject.Match(one).Groups["n"];
            foreach (var l in left) each.Add(one.Remove(at.Index, at.Length).Insert(at.Index, NtOfDay(l.Name, l.Day!.Value.Date, one.StartsWith('把') || !Regex.IsMatch(one, "^[a-z]", NtLoose))));
        }

        if (each.Count != say.Count) NoteMeant("each of them: " + string.Join(" // ", each));
        return each;
    }

    /// <summary>The plain sentences of a reading with the hours that are counted from another thing, and with the length that was said.</summary>
    private List<string> NextTo(List<string> say, string lean, string said, List<MeaningLine> lines)
    {
        if (say.Count is 0 or > 4 || said.Length > 260) return say;
        var today = FrameClock().Date;
        var chinese = said.Any(SearchTerms.IsCjk);
        var after = (chinese ? NtAfterZh : NtAfterEn).Matches(said).LastOrDefault();
        if (after is not null && (chinese ? FbAfterZh : FbAfterEn).IsMatch(said)) after = null;   // "the day after the final": not right behind it (FromBefore.cs)
        var before = after is null ? (chinese ? NtBeforeZh : NtBeforeEn).Matches(said).FirstOrDefault() : null;
        var known = NtLines(lines);
        for (var i = 0; i < say.Count; i++)
        {
            var one = say[i];
            var zh = one.Any(SearchTerms.IsCjk) && !one.StartsWith("Add", StringComparison.OrdinalIgnoreCase) && !one.StartsWith("Move", StringComparison.OrdinalIgnoreCase);
            var verb = VerbOf(one.Trim().TrimEnd('.', '。'), zh);
            if ((after ?? before) is { } mark && (verb == "add" ? NtNew(one, i) : verb == "move" && !(FtSubject(one, lines) is { } mover9 && (mover9.Due || mover9.TaskCard)) ? NtUntil(one) ?? (after is not null ? NtMoved(one, after) : null) : null) is { } counted)
            {
                NoteMeant("counted from the thing beside it: " + counted);
                say = [.. say[..i], counted, .. say[(i + 1)..]];
            }
            else if (verb == "add" && NtByLength(one, say.Count == 1 || TailOf(said, one).Length == 0 && say.Count(x => VerbOf(x.Trim().TrimEnd('.', '。'), zh) is "add" or "move") == 1 ? said : TailOf(said, one)) is { } long9)
            {
                NoteMeant("as long as it was said to be: " + long9);
                say = [.. say[..i], long9, .. say[(i + 1)..]];
            }

            string? NtNew(string add, int index)
            {
                if (index < say.Count - 1 && say.Skip(index + 1).Any(x => VerbOf(x.Trim().TrimEnd('.', '。'), zh) == "add")) return null;   // the words lean on the first, and it is the last that follows
                if (index > 0 && Regex.IsMatch(add, @"^\s*(?:Add\s+a\s+task\b|加个任务)", NtLoose)) return null;   // "put pharmacy run after physio and also buy stamps sometime" (12-28)
                var from = said.LastIndexOfAny([',', '，', '。', '.', ';', '；', '!', '！', '?', '？'], Math.Max(0, mark.Index - 1)) + 1;
                if (chinese && said.LastIndexOf(' ', Math.Max(0, mark.Index - 1)) is >= 0 and var gap && gap + 1 > from) from = gap + 1;
                var tail = said[from..];
                // 「练完球写 写到九点半」: the hour that is said is the end of it
                var untilSaid = after is not null && NtTillSaid.Match(tail) is { Success: true } till9 ? till9 : null;
                if (lines.Where(l => l.Name.Length > 1).Aggregate(untilSaid is null ? tail : tail.Replace(untilSaid.Value, " ", StringComparison.Ordinal), (t, l) => t.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase)) is var bare && NtHasHour(bare, today) || MeantDayBefore.IsMatch(tail)) return null;
                if (NtShifts.IsMatch(tail)) return null;
                var lengths = SaidInFull.LengthsOf(tail).Distinct().ToList();
                if (lengths.Count > 1 || before is not null && lengths.Count == 0) return null;
                var own = (zh ? DxNewZh : DxNewEn).Match(add.Trim()) is { Success: true } n ? n.Groups["x"].Value.Trim() : string.Empty;
                (DateTime Day, TimeOnly Start, TimeOnly? End)? anchor = null;
                var x = mark.Groups["x"].Value;
                var readDays = AkDaysOf(add);
                var saidDays = AkDaysOf(tail);
                var others = known.Where(l => own.Length < 2 || !l.Name.Equals(own, StringComparison.OrdinalIgnoreCase)).ToList();
                var fits = NtNamed(x, mark.Value, others);
                if (fits.Count > 1 && fits.Where(l => (saidDays.Count > 0 ? saidDays : readDays).Contains(l.Day!.Value.Date)).ToList() is { Count: > 0 } onIt) fits = onIt;
                if (fits.Count > 1 && fits.Where(l => l.Name.Equals(lean, StringComparison.OrdinalIgnoreCase)).ToList() is [var leant]) fits = [leant];
                if (fits.Count == 0 && index > 0 && from > 0 && VerbOf(say[index - 1].Trim().TrimEnd('.', '。'), zh) == "add")
                {
                    // 「三点剪头发一小时 剪完接着去超市半小时」: the one that is put down in the same sentence. Morning or afternoon is settled for it later on, and the second is written the same way
                    if (AkDaysOf(say[index - 1]) is [var day8] && NtBareSpan.Match(say[index - 1]) is { Success: true } bare8 && SaidClock(bare8.Groups["b"].Value) is var (h8, m8))
                    {
                        if (after is null || lengths is not [var l8]) return null;
                        var (from8, until8) = (new TimeOnly(h8 % 12, m8), new TimeOnly(h8 % 12, m8).AddMinutes(l8));
                        foreach (var t8 in new[] { from8, until8, from8.AddHours(12), until8.AddHours(12) }) _workedHours.Add(t8.ToString("HH:mm", CultureInfo.InvariantCulture));
                        _countedDays.Add(day8);
                        string Bare(TimeOnly t) => zh ? $"{(t.Hour % 12 == 0 ? 12 : t.Hour % 12)}点{(t.Minute == 0 ? string.Empty : t.Minute == 30 ? "半" : t.Minute.ToString("00", CultureInfo.InvariantCulture) + "分")}" : $"{(t.Hour % 12 == 0 ? 12 : t.Hour % 12)}{(t.Minute == 0 ? string.Empty : ":" + t.Minute.ToString("00", CultureInfo.InvariantCulture))}";
                        return zh ? $"加{own}，{DayText(day8, false)}{Bare(from8)}到{Bare(until8)}。" : $"Add {own} on {DayText(day8, true)} from {Bare(from8)} to {Bare(until8)}.";
                    }

                    if (AkDaysOf(say[index - 1]) is [var prevDay] && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(say[index - 1], today), today)) is [{ End: { Length: > 0 } stops } prev] && !prev.EndAssumed && TimeOnly.TryParse(prev.Start, CultureInfo.InvariantCulture, out var p1) && TimeOnly.TryParse(stops, CultureInfo.InvariantCulture, out var p2)) anchor = (prevDay, p1, p2);
                    else return null;
                }
                else if (fits.Count == 0 && NtPronoun.IsMatch(x) | x.Trim().Length <= (chinese ? 2 : 0) && lean.Length > 0)
                {
                    fits = others.Where(l => l.Name.Equals(lean, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (fits.Count > 1 && fits.Where(l => (saidDays.Count > 0 ? saidDays : readDays).Contains(l.Day!.Value.Date)).ToList() is { Count: > 0 } onDay) fits = onDay;
                }

                // "move tues meeting to thurs and add study hall right after it for 2h": the thing that has just been moved, on its new day (12-27)
                if (anchor is null && fits.Count == 0 && index > 0 && NtPronoun.IsMatch(x) && VerbOf(say[index - 1].Trim().TrimEnd('.', '。'), zh) == "move" && known.Where(l => say[index - 1].Contains(l.Name, StringComparison.OrdinalIgnoreCase)).ToList() is [{ Start: { } m1, Day: { } m0 } moved9])
                {
                    var goes9 = say[index - 1].Replace(moved9.Name, " ", StringComparison.OrdinalIgnoreCase);
                    var on9 = AkDaysOf(goes9) is [var d9] ? d9.Date : m0.Date;
                    if (IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(goes9, today), today)) is { Count: > 0 } at9)
                    {
                        if (at9 is not [{ AmPmUnclear: false } only9] || !TimeOnly.TryParse(only9.Start, CultureInfo.InvariantCulture, out var from9b)) return null;
                        anchor = (on9, from9b, only9 is { EndAssumed: false, End.Length: > 0 } && TimeOnly.TryParse(only9.End, CultureInfo.InvariantCulture, out var to9b) ? to9b : moved9.End is { } was9 && was9 > m1 ? from9b.Add(was9 - m1) : null);
                    }
                    else if (NtShifts.IsMatch(goes9)) return null;
                    else anchor = (on9, m1, moved9.End);
                }

                if (anchor is null)
                {
                    // nothing is known by its name, and the hours of the reading begin where one thing of that day ends (「驾照考完马上回来补觉」): the reader has counted it
                    if (fits.Count == 0 && after is not null && x.Trim().Length > 0 && readDays is [var readOn] && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(add, today), today)) is [var hours8]
                        && others.Where(l => l.Day!.Value.Date == readOn && l.End is { } stops8 && SameClock(hours8.Start, stops8.ToString("HH:mm", CultureInfo.InvariantCulture))).ToList() is [var behind8]) fits = [behind8];
                    // 「练完球」, and the calendar has it as "Basketball practice": the one thing with hours of that day (12-27)
                    if (fits.Count == 0 && after is not null && chinese && Regex.IsMatch(after.Value, "完|结束|下课|散场|下班") && readDays is [var onlyOn] && others.Where(l => l.Day!.Value.Date == onlyOn && l.End is not null).ToList() is [var single9] && !single9.Name.Any(SearchTerms.IsCjk)) fits = [single9];
                    if (fits is not [{ Start: { } a1, Day: { } a0 } it]) return null;
                    anchor = (a0.Date, a1, it.End);
                    // what an earlier sentence of the same reading makes of it
                    foreach (var earlier in say.Take(index).Where(e => e.Contains(it.Name, StringComparison.OrdinalIgnoreCase)))
                    {
                        if (VerbOf(earlier.Trim().TrimEnd('.', '。'), zh) == "add") return null;
                        if (Regex.IsMatch(earlier, @"\blong\b|改成|改为", NtLoose) && SaidInFull.LengthsOf(earlier).ToList() is [var lasts]) anchor = (a0.Date, a1, a1.AddMinutes(lasts));
                        else if (Regex.IsMatch(earlier, @"\bend\s+at\b|结束时间", NtLoose) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(earlier, today), today)) is [var stop0] && TimeOnly.TryParse(stop0.Start, CultureInfo.InvariantCulture, out var ends)) anchor = (a0.Date, a1, ends);
                        else if (!Regex.IsMatch(earlier, @"\bplace\b|地点|备注|\bnote\b", NtLoose)) return null;
                    }
                }

                var (day, start, end) = anchor.Value;
                // "sis asked if i can do school run friday too", "and that day straight after pop to the post office": the Friday, at the hours of the one that is there (12-27)
                if (saidDays.Count == 0 && MeantThatDay.IsMatch(tail) && readDays is [var that9] && that9 != day && _talkSoFar.LastOrDefault() is { Said: { Length: > 0 } ahead9 } && AkDaysOf(ahead9).Contains(that9)) day = that9;
                if (saidDays.Count > 0 && !saidDays.Contains(day) || day < today) return null;
                TimeOnly s9; TimeOnly? e9;
                if (after is not null)
                {
                    if (end is not { } from9 || from9 <= start) return null;
                    s9 = from9;
                    var minutes = lengths is [var l9] ? l9 : IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(add, today), today)) is [{ End: { Length: > 0 } own2, EndAssumed: false } own1] && TimeOnly.TryParse(own1.Start, CultureInfo.InvariantCulture, out var o1) && TimeOnly.TryParse(own2, CultureInfo.InvariantCulture, out var o2) && o2 > o1 ? (int)(o2 - o1).TotalMinutes : 0;
                    e9 = minutes > 0 && s9.ToTimeSpan().TotalMinutes + minutes < 24 * 60 ? s9.AddMinutes(minutes) : null;
                    if (untilSaid is not null && lengths.Count == 0 && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(add, today), today)) is [{ EndAssumed: false, End.Length: > 0 } ownEnd] && TimeOnly.TryParse(ownEnd.End, CultureInfo.InvariantCulture, out var stops9) && stops9 > s9) e9 = stops9;
                    // the reading lost it: 「写到九点半」, of what begins at seven in the evening
                    else if (untilSaid is not null && lengths.Count == 0 && SaidClock(Regex.Replace(untilSaid.Value, @"^.*?(?:到|至)(?:早上|上午|中午|下午|晚上)?|^\W*(?:till|until|til|to)\s+", string.Empty, NtLoose).Trim()) is var (h5, m5) && h5 is >= 0 and <= 24
                        && new[] { h5 % 12, h5 % 12 + 12 }.Select(h => new TimeOnly(h, m5)).Where(t => t > s9).OrderBy(t => t).ToList() is [var first5, ..]) e9 = first5;
                }
                else
                {
                    if (start.ToTimeSpan().TotalMinutes < lengths[0]) return null;
                    (s9, e9) = (start.AddMinutes(-lengths[0]), start);
                }

                var plain = NtWith(add, day, s9, e9, zh);
                _workedDay = day;
                _workedHours.Add(s9.ToString("HH:mm", CultureInfo.InvariantCulture));
                if (e9 is { } e8) _workedHours.Add(e8.ToString("HH:mm", CultureInfo.InvariantCulture));
                return plain;
            }

            // "she can only do before the lecture. same length, right before", read as "to Wednesday before 13:00": it ends then
            string? NtUntil(string move)
            {
                if (before is null || NtToBefore.Match(move.Trim()) is not { Success: true } to) return null;
                var clock = Regex.Replace(to.Groups["h"].Value, @"\s*[ap]\.?m\.?$", string.Empty, NtLoose).Trim();
                if ((TimeOnly.TryParseExact(clock.Replace('：', ':'), "H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var sharp) ? (sharp.Hour, sharp.Minute) : SaidClock(clock)) is not var (h, m)) return null;
                var name = to.Groups["n"].Value.Trim();
                if (known.Where(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList() is not [{ Start: { } a, End: { } b }] || b <= a) return null;
                if (Regex.IsMatch(to.Groups["h"].Value, @"p\.?m", NtLoose) && h < 12) h += 12;
                var stops = known.Where(l => AkDaysOf(to.Groups["d"].Value).Contains(l.Day!.Value.Date) && l.Start!.Value.Hour % 12 == h % 12 && l.Start.Value.Minute == m).Select(l => l.Start!.Value).DefaultIfEmpty(new TimeOnly(h % 24, m)).First();
                var from = stops.Add(a - b);
                if (from >= stops) return null;
                _workedHours.Add(from.ToString("HH:mm", CultureInfo.InvariantCulture));
                return zh ? $"把{name}改到{to.Groups["d"].Value.Trim()}{NtClock(from, true)}。" : $"Move {name} to {to.Groups["d"].Value.Trim()} at {NtClock(from, false)}.";
            }

            // 「那就礼拜三 导修完过去」, read as "to Wednesday": the hour is the end of that thing on the Wednesday
            string? NtMoved(string move, Match behind)
            {
                // "can the coach talk on friday be straight after the lecture on wednesday instead": where that lecture ends, on its day
                if (NtSubject.Match(move.Trim()) is { Success: true } moved1 && known.Where(l => l.Name.Equals(moved1.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [{ Day: { } was1 } mine1] && AkDaysOf(said) is { Count: > 0 } saidOn
                    && !NtHasHour(lines.Where(l => l.Name.Length > 1).Aggregate(said, (t, l) => t.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase)), today) && !NtShifts.IsMatch(said) && !MeantDayBefore.IsMatch(said) && Regex.IsMatch(behind.Value, @"\b(?:right|straight|directly|immediately)\b|完|结束|散场|紧", NtLoose)
                    && NtNamed(behind.Groups["x"].Value, behind.Value, known.Where(l => l != mine1 && saidOn.Contains(l.Day!.Value.Date)).ToList()) is [{ End: { } ends1, Day: { } goes1 }] && (goes1.Date != was1.Date || mine1.Start != ends1))
                {
                    _workedHours.Add(ends1.ToString("HH:mm", CultureInfo.InvariantCulture));
                    _countedDays.Add(goes1.Date);
                    return zh ? $"把{mine1.Name}改到{DayText(goes1.Date, false)}{NtClock(ends1, true)}。" : $"Move {mine1.Name} to {DayText(goes1.Date, true)} at {NtClock(ends1, false)}.";
                }

                // "straight after the lecture on wednesday", written with the hour at which the lecture begins: its end is meant, on its day (12-27)
                if (NtSubject.Match(move.Trim()) is { Success: true } moved2 && known.Where(l => l.Name.Equals(moved2.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [{ Day: { } was2 } mine2] && AkDaysOf(said).Where(d => d.Date != was2.Date).ToList() is [var saidOn2]
                    && Regex.IsMatch(behind.Value, @"\b(?:right|straight|directly|immediately)\b|完|结束|散场|紧", NtLoose) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(move, today), today)) is [var hour2]
                    && known.Where(l => l != mine2 && l.Day!.Value.Date == saidOn2.Date && l.End is not null && l.Start is { } s2 && SameClock(hour2.Start, s2.ToString("HH:mm", CultureInfo.InvariantCulture))).ToList() is [{ End: { } ends2 }])
                {
                    _workedHours.Add(ends2.ToString("HH:mm", CultureInfo.InvariantCulture));
                    _countedDays.Add(saidOn2.Date);
                    return zh ? $"把{mine2.Name}改到{DayText(saidOn2.Date, false)}{NtClock(ends2, true)}。" : $"Move {mine2.Name} to {DayText(saidOn2.Date, true)} at {NtClock(ends2, false)}.";
                }

                // the thing it follows has another name than the words give it, and the hours of the reading begin where one thing of that day ends: the reader has counted
                if (AkDaysOf(move) is [var onDay2] && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(move, today), today)) is [var hours2] && known.Where(l => l.Day!.Value.Date == onDay2 && l.End is { } stops2 && SameClock(hours2.Start, stops2.ToString("HH:mm", CultureInfo.InvariantCulture)) && !move.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).ToList() is [_])
                {
                    _workedHours.Add(hours2.Start);
                    if (hours2.End is { Length: 5 } until2) _workedHours.Add(until2);
                    _countedDays.Add(onDay2);
                    return null;
                }

                if (NtOnlyDay.Match(move.Trim()) is not { Success: true } only || AkDaysOf(only.Groups["d"].Value) is not [var to]) return null;
                if (NtHasHour(lines.Where(l => l.Name.Length > 1).Aggregate(said, (t, l) => t.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase)), today) || NtShifts.IsMatch(said) || MeantDayBefore.IsMatch(said)) return null;
                var name = only.Groups["n"].Value.Trim();
                if (NtNamed(behind.Groups["x"].Value, behind.Value, known.Where(l => l.Day!.Value.Date == to && !l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList()) is not [{ End: { } ends }]) return null;
                // "debate shifted to thurs, after my driving": at its own hour it is after the driving as well, so it keeps it
                if (!Regex.IsMatch(behind.Value, @"\b(?:right|straight|directly|immediately|once|as\s+soon)\b|完|结束|散场|紧|接着|马上", NtLoose) && known.Where(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList() is [{ Start: { } own3 }] && own3 >= ends) return null;
                _workedHours.Add(ends.ToString("HH:mm", CultureInfo.InvariantCulture));
                // "make that tuesday after the meeting", heard as "Move buy toothpaste to Tuesday after Group meeting.": the day alone is written, and no second name; the meeting was moved for it (12-28)
                var onlyDay = known.Any(l => only.Groups["d"].Value.Contains(l.Name, StringComparison.OrdinalIgnoreCase)) || Regex.IsMatch(only.Groups["d"].Value, @"\b(?:after|behind)\b|之后|以后|后面|完", NtLoose) ? DayText(to.Date, !zh) : only.Groups["d"].Value.Trim();
                return zh ? $"把{name}改到{onlyDay}{NtClock(ends, true)}。" : $"Move {name} to {onlyDay} at {NtClock(ends, false)}.";
            }
        }

        return say;

        // 「九点开始写仨钟头」, written from nine to eleven: the start stands, and the end is counted
        string? NtByLength(string add, string words)
        {
            var masked = lines.Where(l => l.Name.Length > 1).Aggregate(words, (t, l) => t.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase));
            masked = Regex.Replace(masked, @"(?<=[占弄睡练搞留做来排写看跑走坐聊开上花用])个半(?=小时|钟头|钟)", "半个", RegexOptions.None, TimeSpan.FromSeconds(1));   // 「占个半小时」 (12-28)
            if (Regex.IsMatch(words, "[占弄睡练搞留做来排写看跑走坐聊开上花用]个半(?:小时|钟)", RegexOptions.None, TimeSpan.FromSeconds(1)) && SaidLength(add)?.TotalMinutes == 30) return null;
            if (NtShifts.IsMatch(masked) || SaidInFull.LengthsOf(masked).Distinct().ToList() is not [var minutes] || minutes is < 5 or > 720) return null;
            // "from 10 am to 9:30 am", of ninety minutes from ten on: a small model does no sums, and an end before the start is none (12-27)
            var inZh = add.Any(SearchTerms.IsCjk) && !add.StartsWith("Add", StringComparison.OrdinalIgnoreCase);
            TimeOnly? Sharp(string part) => IntentFrame.AllTimes(inZh ? part : "at " + part) is [{ AmPmUnclear: false } x5] && TimeOnly.TryParse(x5.Start, CultureInfo.InvariantCulture, out var t5) ? t5 : null;
            if (NtRangeIn.Match(add) is { Success: true } range && Sharp(range.Groups["a"].Value) is { } a5 && Sharp(range.Groups["b"].Value) is { } b5 && b5 < a5 && a5.ToTimeSpan().TotalMinutes + minutes < 24 * 60)
            {
                var until = a5.AddMinutes(minutes);
                _workedHours.Add(a5.ToString("HH:mm", CultureInfo.InvariantCulture));
                _workedHours.Add(until.ToString("HH:mm", CultureInfo.InvariantCulture));
                return add.Remove(range.Index, range.Length).Insert(range.Index, inZh ? $"{NtClock(a5, true)}到{NtClock(until, true)}" : $"from {NtClock(a5, false)} to {NtClock(until, false)}");
            }

            if (IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(add, today), today)) is not [{ End: { Length: > 0 } stops, EndAssumed: false } own] || !TimeOnly.TryParse(own.Start, CultureInfo.InvariantCulture, out var a) || !TimeOnly.TryParse(stops, CultureInfo.InvariantCulture, out var b)) return null;
            if ((int)(b - a).TotalMinutes == minutes || IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(masked, today), today)).Any(t => !t.EndAssumed && t.End is { Length: > 0 } && !(TimeOnly.TryParse(t.Start, CultureInfo.InvariantCulture, out var s5) && TimeOnly.TryParse(t.End, CultureInfo.InvariantCulture, out var e5) && (int)(e5 - s5).TotalMinutes == minutes))) return null;
            if (a.ToTimeSpan().TotalMinutes + minutes >= 24 * 60) return null;
            var end = a.AddMinutes(minutes);
            // the hour that was said keeps its half open: only a start that is sure is written out
            if (own.AmPmUnclear && !_workedHours.Contains(own.Start)) return null;
            _workedHours.Add(a.ToString("HH:mm", CultureInfo.InvariantCulture));
            _workedHours.Add(end.ToString("HH:mm", CultureInfo.InvariantCulture));
            return NtWith(add, null, a, end, add.Any(SearchTerms.IsCjk) && !add.StartsWith("Add", StringComparison.OrdinalIgnoreCase));
        }

        static string TailOf(string whole, string add) => (add.Any(SearchTerms.IsCjk) ? DxNewZh : DxNewEn).Match(add.Trim()) is { Success: true } n && whole.IndexOf(n.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) is >= 0 and var at ? whole[(whole.LastIndexOfAny([',', '，', '。', '.', ';', ' '], Math.Max(0, at - 1)) + 1)..] : string.Empty;
    }
}
