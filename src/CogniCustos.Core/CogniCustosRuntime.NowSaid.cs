using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 22a C1, sixty sentences nobody had tried (line C, 12-24): five told of a change to a thing that is there, and none of the three models got one right: 「组长说对进度那个
/// 改成三点了」, 「实验二报告老师给延到30号了」 (it went to 网络实验课, which shares 实验), "the dentist moved me to 3pm", "Speech draft is due on Monday now" (a second task of the
/// same name), "make badminton half an hour shorter" ("I can't assist with that"). The student's own words are held against the names in the calendar, the tasks and
/// To confirm first: one that fits is changed by a card, of several the student picks. This part reads the everyday ways of saying it;
/// <see cref="ChangeMissingAsync"/> finds the thing.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string ZhWhen = @"(?:(?:下+|这|本)?个?(?:周|星期|礼拜)[一二三四五六日天末]|[今明后]天|大后天|下个?月|(?:\d{4}年)?\d{1,2}\s*(?:月|号|日|点|[:：]\d)|[一二两三四五六七八九十]{1,3}\s*(?:月|号|日|点)|[上下中]午|早上|晚上|傍晚|凌晨|今晚|明晚|月[初底末])";

    private const string EnWhen = @"(?:(?:on|at|to|for|by|from|around|about|this|next|the)\s+)*(?:(?:(?:half|quarter|twenty|ten)\s+(?:past|to)\s+)?\d{1,2}(?:[:.]\d{2}|st|nd|rd|th)?\s*(?:[ap]\.?m\b|o'?clock\b|(?![\w%]))|(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?\b|today\b|tonight\b|tomorrow\b|noon\b|midnight\b"
        + @"|(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*\.?\s+\d|\d{1,2}\s+(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)|morning\b|afternoon\b|evening\b)";

    private const string EnThing = @"(?:(?!(?:to|till|until|by|and|then|if|when|so|because|but|me|us|it|them|that|this|him|her|you|sure)\b)[^\s.?!,;]+\s+){1,7}?";

    /// <summary>
    /// Everyday ways of saying that a thing there is at another time now, each in front of the new day or hour. "now" and "actually" make a change of "is due on Monday";
    /// "moved me to 3pm" is about who moved it, "moved the lab to 3pm" about the lab.
    /// </summary>
    private static readonly Regex AlsoMoved = new(
        @"(?:给|被|又|已经?|临时)*(?:变[成到]|(?:[推拖延调移挪搬续宽]|延长|顺延|宽限|续借|提早|[改换])[到成至去在])了?\s*(?=" + ZhWhen + @")|现在(?:是|变成?|定在?|在|要)?\s*(?=" + ZhWhen + @")"
        // "定在周五了", "把牙医约到周五": also said of something new, so only with 了 behind it or 把 in front
        + @"|(?:[定约排放转提](?:[到在成])(?=\s*" + ZhWhen + @"[^，,。！!？?\n]{0,12}了)|(?<=[把将][^，,。！!？?\n]{2,20})[定约排放转提][到在成](?=\s*" + ZhWhen + @"))\s*"
        + @"|(?=" + ZhWhen + @"[^，,。！!？?\n]{0,8}?(?:(?:就要?|就得|得|要)(?:上?交|提交|截止|到期)了|(?:就|才)(?:开始|开场)))"
        + @"|\b(?:mov(?:e|ed|ing)|push(?:ed|ing)?|shift(?:ed|ing)?|bump(?:ed|ing)?|switch(?:ed|ing)?|chang(?:e|ed|ing)|reschedul(?:e|ed|ing)|swap(?:ped|ping)?|slip(?:s|ped)?|slides?|slid|put|renew(?:ed)?|delay(?:ed)?|postpon(?:e|ed|ing)|drag(?:ged)?|brought|knocked|carried|rolled)\s+(?:(?:me|us)\s+|(?<thing>" + EnThing + @"))?(?:back\s+|forward\s+|up\s+|off\s+|over\s+|down\s+)?(?:to|till|until|onto)\s+(?=" + EnWhen + @")"
        + @"|\bmake\s+(?<thing>" + EnThing + @")(?=" + EnWhen + @")"
        + @"|(?=(?<!\b(?:on|at|to|for|by|from|around|about|this|next|the)\s)(?<=\s)" + EnWhen + @"(?:\s+" + EnWhen + @")?\s+instead\b(?!\s+of\b))"
        + @"|\bextend(?:ed)?\s+(?<thing>" + EnThing + @")(?:to|till|until)\s+(?=" + EnWhen + @")"
        + @"|\bextension\s+(?:on|for|of)\s+(?<thing>" + EnThing + @")(?:to|till|until)\s+(?=" + EnWhen + @")"
        + @"|(?:\b(?:is|are|starts?|begins?)|(?<=\w)['’]s)\s+(?=(?:(?:now|actually|due|back|in|by|on|at)\s+)*" + EnWhen + @")(?=[^.?!,;\n]{0,60}(?<!\b(?:right|by|until|till|from|for|just)\s)\b(?:(?:now(?!\s+that\b)|actually|instead|rather\s+than)\b|not\s+(?:on\s+|at\s+)?(?:\d|(?:mon|tues|wednes|thurs|fri|satur|sun)day)))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Who said it, in front of what was said: "组长说", "老师通知我们", "my supervisor said (that)". Not 说明会, 讲座, 演讲 or 小说.</summary>
    private static readonly Regex Teller = new(
        @"^\s*[^，,。；;！!？?\n]{1,8}?(?:(?<![小传学解评])说(?![明话课唱书法服谎])|(?<![演主宣听试邀开])讲(?![座课义师稿话演述])|通知(?!书|单)|告诉)(?:了|过|我们?|大家|是)*[，,：:\s]*(?=\S{2})"
        + @"|^\s*(?:(?!(?:move|push|make|change)\b)[\w'’.-]+\s+){1,5}?(?:says?|said|told\s+(?:me|us|everyone)|tells\s+(?:me|us)|emailed|texted|messaged|announced)(?:\s+(?:that|me|us))?[,:]?\s+(?=\S)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string Amount = @"(?:(?:\d{1,3}(?:\.\d)?|[一两二三四五六七八九十]{1,3})?\s*个?\s*半?\s*个?\s*(?:小时|钟头)|(?:\d{1,3}|[一两二三四五六七八九十]{1,3})\s*分钟)";

    private const string EnAmount = @"(?:half\s+an\s+hour|(?:\d{1,3}(?:\.\d)?|an?|one|two|three|four|five|ten|fifteen|twenty|thirty|forty|forty-?\s?five|ninety)\s*(?:hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+half)?)";

    /// <summary>The end moves and the start stays: shorter, longer, "一共改成一个小时", "结束改到九点", "extend it to 9:30pm", "finishes at 8 now".</summary>
    private static readonly Regex EndMoves = new(
        @"(?<less>缩短|压缩|减少?|(?<![\d一二两三四五六七八九十几个不])[短少](?=\S{0,2}?" + Amount + @"))(?:了|个|一下|上|打|学|开|练|睡|坐|待)*\s*(?<by>" + Amount + @")"
        + @"|(?<more>延长|拉长|加长|(?<![\d一二两三四五六七八九十几个不差很])[长多](?=\S{0,2}?" + Amount + @"))(?:了|个|一下|上|打|学|开|练|睡|坐|待)*\s*(?<by>" + Amount + @")"
        + @"|(?:(?<less>提前|早)|(?<more>推迟|延后|晚))\s*(?<by>" + Amount + @")\s*(?:就|才)?(?:结束|下课|散(?![步文心伙打发])|完事|收工)"
        + @"|(?:改成|改为|变成|缩短?到|缩短?成|压缩?到|延长到|延长成)了?\s*(?:只有|只要|只)?\s*(?<whole>" + Amount + @")(?!\s*(?:之?后|以后|前))"
        + @"|(?:延长|拉长|缩短)到\s*(?<to>" + ZhWhen + @"[^，,。！!？?\n到至]{0,10})"
        + @"|(?:结束|下课|散场)(?:的?时间)?\s*(?:改|挪|推迟|延后|提前|延长|变)?[到成为在]\s*(?<to>" + ZhWhen + @"[^，,。！!？?\n到至]{0,10})"
        + @"|(?:改[到成为]|变成|提前到|推迟到|延后到)\s*(?<to>" + ZhWhen + @"[^，,。！!？?\n到至\-–~～]{0,8}?)\s*(?:就|才)?(?:结束|下课|散场|散(?=[了吧。]|$))"
        + @"|(?<=\S)(?<to>" + ZhWhen + @"[^，,。！!？?\n到至\-–~～]{0,6}?)\s*(?:就|才)(?:要|能|会)?(?:结束|下课|散场)"
        + @"|\b(?:(?<less>cut|shortened|trimmed)|(?<more>extended|lengthened))\s+(?:(?:short|down|out)\s+)?by\s+(?<by>" + EnAmount + @")"
        + @"|\b(?:cut|shortened|trimmed|extended|lengthened)\s+(?:short\s+|down\s+)?to\s+(?:just\s+|only\s+)?(?<whole>" + EnAmount + @")"
        + @"|\bmake\s+(?<thing>" + EnThing + @")(?<by>" + EnAmount + @")\s+(?:(?<less>shorter)|(?<more>longer))\b"
        + @"|\b(?:(?<less>shorten(?:ing)?|cut(?:ting)?|trim(?:ming)?)|(?<more>extend(?:ing)?|lengthen(?:ing)?))\s+(?<thing>" + EnThing + @")(?:(?:short|down|out)\s+)?by\s+(?<by>" + EnAmount + @")"
        + @"|\b(?<less>end|stop)\s+(?<thing>" + EnThing + @")(?<by>" + EnAmount + @")\s+(?:early|earlier|sooner)\b"
        + @"|(?:\b(?:is|are|will\s+be|be|go|goes|lasts?|runs?|will\s+run)|(?<=\w)['’]s)\s+(?:on\s+)?(?:now\s+|for\s+|going\s+to\s+(?:be|run)\s+)?(?<by>" + EnAmount + @")\s+(?:(?<less>shorter)|(?<more>longer))\b"
        + @"|\b(?:ends?|finish(?:es)?|will\s+(?:end|finish))\s+(?:now\s+)?(?<by>" + EnAmount + @")\s+(?:(?<less>early|earlier|sooner)|(?<more>later?))\b"
        + @"|\b(?:cut(?:ting)?|shorten(?:ing)?|trim(?:ming)?|mak(?:e|ing)|extend(?:ing)?|lengthen(?:ing)?)\s+(?<thing>" + EnThing + @")(?:down\s+)?(?:to\s+)?(?:just\s+|only\s+)?(?<whole>" + EnAmount + @")(?:\s+long)?(?=\s*(?:now|instead|please)?\s*[.!?]?\s*$)"
        + @"|\b(?:extend|lengthen|shorten|cut)\s+(?<thing>" + EnThing + @")(?:to|till|until)\s+(?<to>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b\.?)?)(?!\s*(?:hours?|hrs?|min|st\b|nd\b|rd\b|th\b|jan|feb|mar|apr|may|ju|aug|sep|oct|nov|dec|\d|[:/-]))"
        + @"|\b(?:end|finish|stop|wrap\s+up)\s+(?<thing>" + EnThing + @")(?:at|by)\s+(?<to>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b\.?)?)(?=\s*(?:now|instead)\b)"
        + @"|\b(?:ends?|finish(?:es)?|will\s+(?:end|finish))\s+(?:now\s+)?(?:at|by)\s+(?<to>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b\.?)?)(?=\s*(?:now|instead)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A new end for a thing whose start stays: by how much, a whole length, or the clock time it ends at now. <paramref name="At"/> is where the words of it begin.</summary>
    public sealed record NewEnd(int At, string Thing, TimeSpan? By, TimeSpan? Whole, string? To, string Words);

    internal static NewEnd? EndSaid(string? said)
    {
        if (said is not { Length: > 0 } || EndMoves.Match(said) is not { Success: true } m) return null;
        var thing = m.Groups["thing"].Success ? m.Groups["thing"].Value : string.Empty;
        if (m.Groups["to"] is { Success: true } to) return new NewEnd(m.Index, thing, null, null, to.Value.Trim(), m.Value);
        if (m.Groups["whole"] is { Success: true } whole) return SaidLength(whole.Value) is { } all ? new NewEnd(m.Index, thing, null, all, null, m.Value) : null;
        return SaidLength(m.Groups["by"].Value) is { } by ? new NewEnd(m.Index, thing, m.Groups["less"].Success ? -by : by, null, null, m.Value) : null;
    }

    /// <summary>The end a thing gets that begins at <paramref name="start"/> and ended at <paramref name="end"/>; null when nothing would be left of it, or it has no hours to go by.</summary>
    private static (string End, string? Over)? EndNow(NewEnd ends, string start, string end)
    {
        if (start.Length == 0) return null;
        if (ends.To is { } words)
        {
            var english = !words.Any(SearchTerms.IsCjk);
            var clock = IntentFrame.EndAfter(words, start, english) ?? (ImageEvents.TimeOf(words)?.Start is { } said && string.CompareOrdinal(said, start) > 0 ? said : null);
            // "back at 8 same as before", of 06:30 to 20:30: the eight that is nearest to the end it had, and not the one in the morning (it was written at once, 12-27)
            if (clock is not null && end.Length == 5 && string.CompareOrdinal(clock, "12:00") < 0 && !HalfWords.IsMatch(words) && !Regex.IsMatch(words, @"\d\s*[ap]\.?m\b|\b0\d:", Loose)
                && (Clock(clock) + TimeSpan.FromHours(12) - Clock(end)).Duration() < (Clock(clock) - Clock(end)).Duration()) clock = TimeOnly.FromTimeSpan(Clock(clock) + TimeSpan.FromHours(12)).ToString("HH:mm", CultureInfo.InvariantCulture);
            // 「结束时间改成凌晨十二点半」, "until midnight", of a dinner at six: the calendar has one line a day (12-28)
            if (clock is null && string.CompareOrdinal(start, "17:00") >= 0 && !Regex.IsMatch(words, @"\bnoon\b|中午|正午|下午|晚上|\d\s*p\.?m\b", Loose) && (Regex.IsMatch(words, @"\bmidnight\b|半夜|午夜|零点|零时", Loose) ? new TimeOnly(0, 0) : FbHourIn(words, new TimeOnly(0, 0))) is { } night && night.Hour is < 5 or 12)
                return ("23:59", new TimeOnly(night.Hour % 12, night.Minute).ToString("HH:mm", CultureInfo.InvariantCulture));
            return clock is null ? null : (clock, null);
        }

        var length = ends.Whole ?? (end.Length == 0 ? null : (Clock(end) < Clock(start) && Clock(end) <= TimeSpan.FromHours(6) ? TimeSpan.FromHours(24) : TimeSpan.Zero) + Clock(end) - Clock(start) + ends.By);
        if (length is not { } left || left < TimeSpan.FromMinutes(5)) return null;
        var (at, _, over) = Ending(start, left);
        return (at, over);
    }

    /// <summary>The words that name a thing in front of the word of the change, with their spaces: without who said it, the days, the hours and what points.</summary>
    private static string ThingWords(string words)
    {
        // 「羽毛球教练说延长半小时」: nothing is left behind 说, so the name stands in front of who said it
        if (Teller.Match(words) is { Success: true } told && Named(words[told.Length..]) is var behind) return behind.Length > 1 ? behind : Named(Regex.Replace(told.Value, @"(?:说|讲|通知|告诉)\S*\s*$", string.Empty));
        // 「刚接到电话，牙医那边让我改到…」: the name stands in the clause the change is in
        if (words.TrimEnd(' ', ',', '，').LastIndexOfAny([',', '，']) is > 0 and var comma && Named(words[(comma + 1)..]) is { Length: > 1 } last) return last;
        return Named(words);
    }

    private static string Named(string words)
    {
        // 「牙医把我移到周五」: what stands behind 把 is the student, so the name is in front of it
        var t = MovesMe.Match(words) is { Success: true } me ? me.Groups["who"].Value : Regex.Replace(words, @"^.*?(?:把|(?<!即)将)(?=\S)", " ");
        t = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(t), " ");
        t = Regex.Replace(t, @"(?<=\S{2})(?:[那这]个会|[那这]节课)?(?:我们|咱们|大家|让我们?|叫我们?)?\s*$", string.Empty);   // 「对进度那个会我们约到30号了」
        t = Regex.Replace(NoThing.Replace(ObjectGlue.Replace(SubjectTail.Replace(t, " "), " "), " "), @"^\s*['’]s\b|['’]s(?=\s|$)|[\p{P}\p{S}-[-'’&]]", " ");
        t = Fillers.Replace(Agent.Replace(t, " "), " ");
        t = Regex.Replace(t, @"\s+", " ").Trim();
        return t.Any(SearchTerms.IsCjk) ? Regex.Replace(t, @"(?<=\p{IsCJKUnifiedIdeographs})\s+|\s+(?=\p{IsCJKUnifiedIdeographs})", string.Empty) : t;
    }

    private static readonly Regex MovesMe = new(@"^(?<who>.{2,}?)(?:把|(?<!即)将)(?:我们?|咱们?|我的)?(?:的?(?:时间|预约|号))?\s*$", RegexOptions.CultureInvariant);

    private static readonly Regex Fillers = new(@"\b(?:got|gotten|have|had|just|finally|also|let['’]?s|let|do|can|push|move|shift|bring|put|make|change|deadline|due|we|we['’]re|i|i['’]m|they|he|she|wants?|needs?|asked|me|us|please)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Who moved it, said behind the name: 「实验二报告老师给延到30号了」.</summary>
    private static readonly Regex Agent = new(@"(?<=\S{2})(?:老师|教授|导师|讲师|助教|组长|班长|队长|教练|学校|学院|系里|对方|他们?|她们?)(?:那边)?(?:又|已经?|刚刚?|临时|同意|决定|说)*(?:给|帮(?:我们?|忙)?)?\s*$|(?<=\S{2})(?:那边|这边|那儿|那里)?(?:又|临时)?[给被让叫]?\s*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// 「老师多给了两天」, "got an extra two days", "two more days for the essay": the day a thing is due is that much later, said as <see cref="ShiftBy"/> reads it. An
    /// entry of the calendar gets no days this way, so only a task is meant (<see cref="ChangeMissingAsync"/>).
    /// </summary>
    private static string WithExtraDays(string said)
    {
        var t = ExtraDaysZh.Replace(said, "推迟${n}");
        return ExtraDaysEn.Replace(t, m => (m.Groups["n"].Success ? m.Groups["n"].Value : "one") + " " + m.Groups["u"].Value + " later");
    }

    private static readonly Regex ExtraDaysZh = new(@"(?:多给|多宽限|宽限|再给|延长|多了)(?:了|我们?|出)*\s*(?<n>(?:\d{1,2}|[一两二三四五六七十])\s*(?:天|日|周|个?星期|个?礼拜))", RegexOptions.CultureInvariant);

    private static readonly Regex ExtraDaysEn = new(
        @"\b(?:an?\s+)?(?:extra|additional)\s+(?:(?<n>\d{1,2}|two|three|four|five|six|seven|ten)\s+)?(?<u>days?|weeks?)\b|\b(?<n>\d{1,2}|one|two|three|four|five|six|seven|ten)\s+(?:more|extra|additional)\s+(?<u>days?|weeks?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool GivesDays(string said) => ExtraDaysZh.IsMatch(said) || ExtraDaysEn.IsMatch(said);

    /// <summary>The names in the calendar, the tasks and To confirm that stand whole in the sentence, the longest ones only: 「实验二报告」 and not also 「实验」.</summary>
    private static HashSet<string> SaidWhole(string said, IReadOnlyList<string> titles)
    {
        var words = IntentFrame.WithoutDatesAndTimes(said);
        var there = titles.Where(t => SaidWhole(words, t)).ToList();
        return there.Where(t => !there.Any(o => o.Length > t.Length && SaidWhole(o, t))).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The names in the calendar, of the tasks not done yet and of what waits to be added, each once.</summary>
    private async Task<IReadOnlyList<string>> NamesThereAsync(CancellationToken ct)
    {
        var today = FrameClock().Date;
        return (await Schedule.ListRangeAsync(today.AddDays(-7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), today.AddDays(120).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false))
            .Select(b => PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title)
            .Concat((await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).Select(t => t.Title))
            .Concat(Gate.Pending().SelectMany(p => p.Changes).Where(c => c.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd).Select(c => Field(c.Payload, "title")))
            .Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>The whole name stands in the words: every letter of a Chinese one in a row ("实验2报告" is 实验二报告), every word of an English one.</summary>
    internal static bool SaidWhole(string words, string title)
    {
        title = OtherTongue.Core(SampleMark.Replace(title, string.Empty));
        var (said, name) = (Figures(words), Figures(title));
        if (!name.Any(SearchTerms.IsCjk))
        {
            var tokens = Regex.Matches(name, "[a-z0-9]+").Select(m => m.Value).Where(w => !TitleStop.Contains(w) && !StopWords.Contains(w)).Distinct().ToList();
            var there = Regex.Matches(said, "[a-z0-9]+").Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
            return tokens.Any(w => w.Length > 1) && tokens.All(there.Contains);
        }

        var bare = Bare(name);
        return bare.Length > 1 && Bare(said).Contains(bare, StringComparison.Ordinal);
        static string Bare(string s) => Regex.Replace(Unsplit(s), @"[\s\p{P}\p{S}的]", string.Empty);
        static string Figures(string s) => Regex.Replace(s.ToLowerInvariant(), "[一二三四五六七八九]", m => ("一二三四五六七八九".IndexOf(m.Value[0], StringComparison.Ordinal) + 1).ToString(CultureInfo.InvariantCulture));
    }

    public static string EndSaidForTests(string said) => EndSaid(said) is not { } e ? string.Empty
        : (e.By is { } by ? $"{by.TotalMinutes:+0;-0}" : e.Whole is { } w ? $"={w.TotalMinutes:0}" : "to " + e.To) + (e.Thing.Trim().Length > 0 ? "|" + ThingWords(e.Thing) : string.Empty);

    public static string AlsoMovedForTests(string said) => AlsoMoved.Match(said) is { Success: true } m
        ? (m.Groups["thing"].Success ? ThingWords(m.Groups["thing"].Value) : ThingWords(said[..m.Index])) + "|" + said[m.Index..] : string.Empty;

    /// <summary>
    /// A title says whose thing it is ("Meeting with Miro", 「和组长对进度」) and the sentence names someone else who moved theirs ("my advisor moved our meeting"): not surely the same.
    /// </summary>
    private static bool OfSomeoneElse(string said, string title) =>
        (WithWhom.Match(title) is { Success: true } en ? en.Groups["who"].Value : null) is { Length: > 1 } who
        && !said.Contains(who, StringComparison.OrdinalIgnoreCase) && Mover.IsMatch(said);

    private static readonly Regex WithWhom = new(@"\bwith\s+(?:(?:the|my|our)\s+)?(?<who>[\w'’-]+)|(?:^|\s)[和跟与约见找](?<who>\p{IsCJKUnifiedIdeographs}{2})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Mover = new(
        @"老师|教授|导师|讲师|助教|组长|班长|队长|教练|\b(?:advisor|adviser|supervisor|lecturer|professor|prof|teacher|tutor|coach|manager|boss|doctor|dentist|teammate|friend|he|she)\b|\bmy\s+\w+\s+(?:moved|pushed|shifted|bumped|switched|changed|rescheduled|swapped|put|said|says)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// What is left of a sentence once the thing, the words of the change, the new and the old time and small words are out. Nothing: the sentence says only this change, so the
    /// program can do it before any model reads it ("make badminton half an hour shorter" took the built-in model ten seconds, and it refused).
    /// </summary>
    internal static string LeftOver(string said, string thing, IEnumerable<string> titles)
    {
        var t = Teller.Replace(said, " ");
        // before the name goes: "make … half an hour shorter" is not read any more without it, and the built-in model was asked, and refused (12-24)
        if (EndSaid(t) is { } ends) t = t.Replace(ends.Words, " " + ends.Thing + " ", StringComparison.Ordinal);
        var names = titles.Append(thing).Where(n => n.Length > 0).OrderByDescending(n => n.Length).ToList();
        foreach (var n in names.Where(n => n.Any(SearchTerms.IsCjk))) t = Regex.Replace(t, string.Join(@"\s*的?\s*", Regex.Replace(n, @"[\s的]", string.Empty).Select(c => Regex.Escape(c.ToString()))), " ", RegexOptions.IgnoreCase);
        foreach (var w in names.SelectMany(n => Regex.Matches(n, "[A-Za-z0-9]{2,}").Select(m => m.Value))) t = Regex.Replace(t, $@"(?<![A-Za-z0-9]){Regex.Escape(w)}(?:['’]s)?(?![A-Za-z0-9])", " ", RegexOptions.IgnoreCase);
        t = LengthSaid.Replace(ShiftBy.Replace(WithExtraDays(t), " "), " ");
        t = DayBeside.Replace(BareHourSaid.Replace(BareClock.Replace(IntentFrame.WithoutDatesAndTimes(t), " "), " "), " ");
        if (ImageEvents.RoomIn(t) is { Length: > 0 } room) t = t.Replace(room, " ", StringComparison.OrdinalIgnoreCase);
        t = Regex.Replace(t, @"(?:^|\s)再?(?:开始|开|举行|进行|上课|上|考|办)(?=[\s\p{P}]*(?:吧|了)?[\s\p{P}]*$)", " ");   // 「小组会晚两天开」
        return Regex.Replace(ChangeGlue.Replace(t, " "), @"[\s\p{P}\p{S}]", string.Empty);
    }

    // "on 30 December to Friday": beside a date with its month the name of a day is not read as one
    private static readonly Regex DayBeside = new(@"\b(?:(?:this|next|the\s+following)\s+)?(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ChangeGlue = new(
        @"(?:[那这][个条件场节次堂]|那边|这边|那儿|那里|一下|现在|已经|刚刚|刚才|临时|同一个?时间|一样的?时间|原来的时间|时间(?:不变|照旧|一样)|时间|日期|截止|到期|开始|结束|下课|安排|日程|老师|教授|导师|讲师|助教|组长|班长|队长|教练|学校|学院|系里|对方|我们?|你们?|他们?|她们?|麻烦|帮忙?|通知|决定|可以|能不能|能|不能|推迟|推后|提前|提早|延后|延期|延长|缩短|往后|往前|向后|向前|顺延|宽限|上午|下午|早上|晚上|中午|傍晚)"
        + @"|[把将被给让叫请的了吧啦哦呢啊吗又再也就才在从到至成为是要得改换挪调推延拖移变定交上提去搬续约排放转还]"
        + @"|\b(?:please|pls|can|could|you|for|me|us|i|we|he|she|they|the|my|our|your|a|an|to|on|at|by|from|till|until|of|in|is|are|was|has|have|had|been|be|got|gotten|get|it|its|that|this|one|now|actually|just|will|needs?|wants?|asked|let|lets|do|we're|so|and|ok|okay|hey|hi|thanks|instead|same|time|date|day"
        + @"|move|moved|push|pushed|shift|shifted|bump|bumped|switch|switched|swap|swapped|change|changed|reschedule|rescheduled|postpone|postponed|delay|delayed|bring|brought|slip|slipped|slid|slide|put|renew|renewed|dragged|knocked|carried|rolled|over|not|rather|than|given|gave|give|make|made|start|starts|begin|begins|end|ends|finish|finishes|due|extend|extended|extending|extension|cutting|shortening|making|down|back|forward|up"
        + @"|earlier|later|early|late|shorter|longer|appointment|slot|booking|deadline|morning|afternoon|evening|noon|advisor|adviser|supervisor|lecturer|professor|prof|teacher|tutor|coach)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The sentence only tells of a change, and what it changes is there under that name: done before any model reads it. Null for every other sentence, which goes on as before.
    /// </summary>
    private async Task<ChatReply?> SaidMovedAsync(string message, CancellationToken ct)
    {
        if (message.Length > 100 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return null;
        var plain = AskedPolitely.Replace(message, string.Empty);
        if (AsksByForm(plain) || Unsure.IsMatch(message) || RequestClassifier.AsksHowTo(message) || PartOfText.IsMatch(message) || AsksToDelete(message) || SaysCancelled(message)
            || WorkNow.WantsText(plain) || WorkNow.BringsText(message) || WorkNow.AsksForIt(plain) || SendsWord.IsMatch(message) || RemindAsk.IsMatch(message)) return null;
        return await ChangeMissingAsync(message, CurrentFrame, ct, first: true).ConfigureAwait(false);
    }

    /// <summary>What may be, what was not done, and what is only thought about, is no change to make.</summary>
    private static readonly Regex Unsure = new(
        @"希望|想要|需要|申请|如果|要是|假如|万一|可能|也许|说不定|想不想|要不要|会不会|[没别]\s*(?:有\s*)?(?:改|换|挪|推|延|调|动)|不(?:用|要|想|能|会|该)?\s*(?:改|换|挪|推|延|调)|昨[天晚]|前[天晚]|今早|刚才|上周|上个?星期|\bI\s+(?:need|want|hope)\b|\bask(?:ed|ing)?\s+for\b|\bhoping\b|\b(?:if|unless|whether|might|may|maybe|perhaps|wish|suppose|would|should|did|didn['’]?t|don['’]?t|won['’]?t|can['’]?t|not|never|yesterday|last\s+(?:week|month))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
