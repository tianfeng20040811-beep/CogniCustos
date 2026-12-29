using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27: a question the model wrote in its own words, put into the words the program surely answers. The model hears "count my deadlines for me" rightly and writes "How many deadlines are due this week?";
// the program knew "What is still to do?" only, and the right reading was lost (42 of 94 questions of six packs went another way than with the reading in the usual words).
public sealed partial class CogniCustosRuntime
{
    private const string AkMonth = "jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?";
    private const string AkSpan = @"(?:(?:this|next|the\s+(?:coming|next|rest\s+of\s+the|whole))\s+(?:week(?:end)?|month|few\s+days|\d+\s+days)|today|tonight|tomorrow(?:\s+(?:morning|afternoon|evening|night))?|(?:on\s+)?(?:this\s+|next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day(?:\s+(?:morning|afternoon|evening|night))?|(?:on\s+)?\d{1,2}(?:st|nd|rd|th)?\s+(?:" + AkMonth + @")(?:\s+\d{4})?|(?:in\s+)?(?:" + AkMonth + "))";
    private const string AkZhSpan = "(?:今天|明天|后天|大后天|今晚|明晚|明早|(?:这|下|本|下下)?个?(?:周|星期|礼拜)[一二三四五六日天](?:[早晚上中下][上午]?)?|(?:这|下|本)个?(?:周末|周|星期|礼拜|月)|\\d{1,2}[号日]|\\d{1,2}月\\d{1,2}[号日]|元旦|圣诞节?|除夕|跨年夜?)";

    private static readonly (Regex Of, string Means)[] AkEn =
    [
        // how many there are, without a kind of test: what is still to do, or what is due then
        (new(@"^(?:how\s+many|count(?:\s+my)?|list(?:\s+(?:all|my))*)\s+(?:of\s+my\s+)?(?:deadlines?|tasks?|to-?dos?|things\s+to\s+do|hand-?ins?|open\s+tasks?)(?:\s+(?:are\s+there|do\s+i\s+have|have\s+i\s+got|are\s+(?:left|open|due|still\s+(?:open|due|left))|left))*(?:\s+(?<d>" + AkSpan + @"))?$", Loose), "due"),
        (new(@"^(?:what|which)\s+(?:deadlines?|tasks?)\s+(?:are\s+(?:there|left|open|due|coming(?:\s+up)?)|do\s+i\s+(?:still\s+)?have)(?:\s+(?<d>" + AkSpan + @"))?$", Loose), "due"),
        (new(@"^(?:what|which)\s+(?:is|are|do\s+i\s+have|have\s+i\s+got)\s+(?:still\s+|there\s+)*(?:on\s+|due\s+)?in\s+(?<d>" + AkMonth + ")$", Loose), "What is on in ${d}?"),
        (new(@"^what\s+(?:is|comes)\s+next$", Loose), "What is the next thing in my calendar?"),
        (new(@"^(?:what|which)(?:\s+one)?\s+(?:is|comes|do\s+i\s+have)\s+(?:due\s+)?(?<w>first|next|earliest|soonest)$", Loose), "What is due first?"),
        (new(@"^(?:what|which)(?:\s+(?:one|deadline|task))?\s+is\s+(?:the\s+)?(?:earliest|nearest|soonest|next|first)(?:\s+(?:one|deadline|task|due))?$", Loose), "What is due first?"),
        (new(@"^what\s+(?:is|are)\s+(?:my\s+|the\s+)?(?:very\s+)?(?:earliest|first)\s+(?:thing|event|entry|appointment|item|one)s?\s+(?:i\s+have\s+)?(?:(?:on|in|of|for)\s+)?(?<d>" + AkSpan + ")$", Loose), "What comes first ${d}?"),
        (new(@"^what\s+is\s+(?:the\s+)?(?:next\s+)?(?:due|deadline)\s+(?:next\s+|first\s+|right\s+)?after\s+(?:the\s+|my\s+)?(?<x>(?!that\b|this\b|it\b|" + AkSpan + @").{3,60})$", Loose), "What comes after ${x}?"),
        // the day itself
        (new(@"^(?:which|what)\s+day\s+(?:(?:of\s+)?(?<d>" + AkSpan + @")\s+)?(?:is|looks|am\s+i|has|do\s+i\s+have)\s+(?:the\s+)?(?:busiest|fullest|most\s+(?:packed|full|crowded|busy|on|things)|busy|packed)(?:\s+(?:on|things))?(?:\s+(?:in\s+|of\s+)?(?<d>" + AkSpan + @"))?$", Loose), "Which day ${d} is the busiest?"),
        (new(@"^why\s+(?:is|are|does|do)\s+(?:the\s+|my\s+)?(?<x>.{2,50}?)\s+(?:still\s+)*(?:in|on|show(?:ing|s)?(?:\s+up)?|there|listed|appear(?:ing|s)?)(?:\s+(?:in|on)?\s*(?:my|the)\s+(?:calendar|list|tasks?))?$", Loose), "When is ${x}?"),
        // two days to choose from
        (new(@"^(?:is|would|should|shall|could|can|does)\s+(?:i\s+|it\s+)?.{0,50}?\b(?:on\s+)?(?<a>" + AkSpan + @")\s+or\s+(?:on\s+)?(?<b>" + AkSpan + @")(?:\s+(?:better|be\s+better|work|suit|fit)(?:\s+.{1,20})?)?$", Loose), "What is on ${a}? // What is on ${b}?"),
        (new(@"^(?:which|what)\s+(?:day\s+)?(?:is|would\s+be|works|suits|fits)\s+(?:better|best)(?:\s+for\s+.{2,40}?)?[,:]?\s+(?<a>" + AkSpan + @")\s+or\s+(?<b>" + AkSpan + ")$", Loose), "What is on ${a}? // What is on ${b}?"),
        // the plan of a course
        (new(@"^(?:what|which)\s+(?:is|comes|happens|stands|do\s+we\s+have)\s+(?:in\s+the\s+(?:weeks?|time)\s+)?(?:in\s+)?between\s+(?<x>.{2,40}?)\s+and\s+(?<y>.{2,40})$", Loose), "What is between ${x} and ${y}?"),
        (new(@"^(?:which|what)\s+(?:part|component|assessment|item|piece)(?:\s+of\s+.{2,40}?)?\s+(?:is\s+worth|counts?(?:\s+for)?|weighs|has|is)\s+(?:the\s+)?(?<w>least|most|smallest|biggest|lowest|highest|lightest|heaviest)(?:\s+(?:share|marks?|weight|percentage))?$", Loose), "least"),
        (new(@"^what\s+is\s+(?:the\s+)?(?<w>smallest|biggest|lowest|highest|lightest|heaviest|largest)\s+(?:part|component|share|assessment|item|weight)(?:\s+of\s+.{2,40})?$", Loose), "least"),
        (new(@"^(?:is|are|will|do|does|did)\s+(?:we\s+|the\s+course\s+)?(?:cover|do|learn|have|teach|finish)?\s*(?<x>.{2,40}?)\s+(?:be\s+)?(?:taught|covered|done|finished)?\s*(?:before|by)\s+week\s+\d{1,2}$", Loose), "Which week is ${x}?"),
        (new(@"^what(?:['’]s|\s+is)\s+due\s+for\s+(?:the\s+|my\s+)?(?<x>(?![A-Z]{2,4}\s?\d{3}\b).{3,40})$", Loose), "When is ${x}?"),
        (new(@"^(?:is|are|will)\s+(?<x>(?!it\b|that\b|there\b|this\b)(?:(?!\bto\s+(?:get|pass|score|reach|have|do)\b).){2,40}?)\s+(?:be\s+)?(?:tested\s+|asked\s+|covered\s+)?(?:in|on)\s+(?:the\s+)?(?<y>mid-?\s?term(?:\s+(?:test|exam))?|final(?:\s+exam)?|quiz\s*\d?|test\s*\d?)$", Loose), "Does the ${y} cover ${x}?"),
        (new(@"^what\s+(?:else\s+)?is\s+(?:still\s+|else\s+)+(?:due|to\s+be\s+handed\s+in)\s+(?<d>" + AkSpan + ")$", Loose), "What is due ${d}?"),
        (new(@"^what\s+(?:else\s+)?is\s+(?:still\s+|else\s+)+(?:on|planned)\s+(?<d>" + AkSpan + ")$", Loose), "What is on ${d}?"),
        (new(@"^when\s+is\s+(?:the\s+)?(?<x>.{3,40}?)\s+(?:in|according\s+to)\s+the\s+(?:course\s+)?(?:plan|outline|syllabus)\s+(?:of|for)\s+(?<c>[A-Z]{2,4}\s?\d{3,4})$", Loose), "Which week is ${x} in ${c}?"),
        // a day that lost its small word
        (new(@"^what\s+is\s+(?<d>" + AkSpan + ")$", Loose), "What is on ${d}?"),
    ];

    private static readonly (Regex Of, string Means)[] AkZh =
    [
        (new("^(?:我)?(?:一共|总共|现在|还)*(?:有|剩)(?:下)?(?:几|多少)个?(?:截止|任务|待办|作业要交|要交的)(?:的)?(?:东西)?$|^(?:数|列)(?:一下|一数)?(?:我的?)?(?:截止|任务|待办)$", Loose), "还有什么没做？"),
        (new("^(?<d>(?:后面|接下来|未来|往后|之后)的?(?:这)?(?:一|1|七|7)?(?:个)?(?:礼拜|星期|周|天)|" + AkZhSpan + ")?(?:里面?|内|中)?(?:的)?(?:哪天|哪一天|哪日)(?:的)?(?:最|比较)?(?<w>挤|满|忙|紧|赶|多事|事最?多|安排最?多|事情最?多|累)(?:的)?$", Loose), "busy"),
        (new("^(?<d>(?:后面|接下来|未来|往后|之后)的?(?:这)?(?:一|1|七|7)?(?:个)?(?:礼拜|星期|周|天)|" + AkZhSpan + ")?(?:里面?|内|中)?(?:的)?(?:哪天|哪一天|哪日)(?:的)?(?:最|比较)?(?<w>空|闲|松|没事|事最?少|安排最?少)(?:的)?$", Loose), "empty"),
        (new("^(?:(?<x>.{1,16}?)(?:放|排|定|约|安排|选|上|去)?(?:在|到)?)?(?<a>" + AkZhSpan + ")(?:还是|或者?|和|跟|，|、)(?<b>" + AkZhSpan + ")(?:哪天|哪个|哪一天)?(?:比较|更)?(?:好|合适|方便|行|空)(?:一?点|些)?$", Loose), "${a}有什么安排？ // ${b}有什么安排？"),
        (new("^(?<d>" + AkZhSpan + ")(?:一共|总共)?(?:有(?:几|多少)(?:件|个|条|项)?(?:的)?(?:安排|事情?|日程|东西)?|(?:的)?(?:所有|全部)(?:的)?(?:安排|日程|事情?)(?:的)?(?:时间|列表|清单)?|(?:的)?(?:安排|日程)(?:的)?(?:时间|列表|清单)?)$", Loose), "${d}有什么安排？"),
        (new("^(?<x>.{2,24}?)(?:后面|之后|以后)(?:的)?(?:最先|最早|最近|紧接着|接着|下一个)?(?:到期|截止|要交)的(?:是)?(?:什么|哪个|啥)$", Loose), "${x}后面是什么？"),
        (new("^第?(?:\\d{1,2}|[一二三四五六七八九十]{1,3})周(?:之|以)?前(?:会|能|要)?(?:讲|教|学|上)(?:得?完|到|过)?(?<x>.{2,24}?)(?:吗|么)$", Loose), "${x}是哪一周？"),
        (new("^(?<x>.{2,24}?)(?:会|要)?(?:考|出)?在(?<y>期中|期末|小测[一二三四]?)(?:考试)?(?:里面?|中)?(?:考|出)?(?:吗|么)$", Loose), "${y}考试考${x}吗？"),
        (new("^(?:为什么|怎么|咋)(?<x>.{2,20}?)(?:还|仍然?|依然)(?:在|显示|挂|留)(?:着|在)?(?:日历|任务|待确认|那|那儿|这里?|上面?|里面?)*$|^(?<x>.{2,20}?)(?:为什么|怎么|咋)(?:还|仍然?|依然)(?:在|显示|挂|留)(?:着|在)?(?:日历|任务|待确认|那|那儿|这里?|上面?|里面?)*$", Loose), "${x}是什么时候？"),
    ];

    /// <summary>What the model wrote, in the words the program answers from its own tables; the same sentence when it is of no such kind.</summary>
    private static readonly Regex AkMonthIn = new(@"\b(?:in|of|for|on)\s+(?<m>jan|feb|mar|apr|jun|jul|aug|sept?|oct|nov|dec)\b\.?", Loose),
        AkFirstOf = new(@"^(?:which|what)\s+(?:one\s+)?(?:is|comes)\s+(?:first|earlier|sooner),?\s+(?:the\s+)?(?<x>.{2,40}?)\s+or\s+(?:the\s+)?(?<y>.{2,40})$", Loose),
        AkFirstZh = new("^(?<x>.{2,20}?)(?:和|跟|与|还是|、)(?<y>.{2,20}?)(?:哪个|哪一个|谁)(?:更|比较)?(?:先|早)(?:到期|截止|要交|交|来|考|到|开始)$", Loose),
        AkReadMe = new(@"^(?:please\s+)?(?:read|show|tell|give|list)\s+(?:me\s+)?(?:(?:about|the|my)\s+)*(?<x>.{2,60}?)(?:\s+(?:to\s+me|out|again|please|details?))*$", Loose);
    private static readonly Regex AkAfterThing = new(@"^what\s+(?:is|do\s+i\s+have)\s+(?:on\s+)?(?:(?:" + AkSpan + @")\s+)?after\s+(?:the\s+|my\s+)?(?<x>.{3,60})$", Loose),
        AkHourWord = new(@"(?<=\b(?:at|from|until|till|before|after|by)\s)(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)\b(?!\s+(?:of|hours?|days?|weeks?|minutes?|months?|times?|more|things?|tasks?|exams?)\b)", Loose);
    private static readonly string[] AkMonths = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    internal static string InUsualForm(string said, IReadOnlyCollection<string>? names = null)
    {
        said = AkMonthIn.Replace(said, m => m.Value[..(m.Groups["m"].Index - m.Index)] + AkMonths["janfebmaraprmayjunjulaugsepoctnovdec".IndexOf(m.Groups["m"].Value[..3].ToLowerInvariant(), StringComparison.Ordinal) / 3]);
        var plain = said.Trim().TrimEnd('?', '？', '.', '。', '!', '！', ' ');
        // "Which comes first, the assignment or the mid-term test?": parts of the course plan, and no entries of the calendar
        if (names is not null && AkFirstOf.Match(plain) is { Success: true } whichOne && !names.Any(n => n.Contains(whichOne.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) || n.Contains(whichOne.Groups["y"].Value.Trim(), StringComparison.OrdinalIgnoreCase)))
            return $"Which is first, {whichOne.Groups["x"].Value.Trim()} or {whichOne.Groups["y"].Value.Trim()}?";
        if (names is not null && AkFirstOf.Match(plain) is { Success: true } first && !names.Any(n => n.Contains(first.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) || n.Contains(first.Groups["y"].Value.Trim(), StringComparison.OrdinalIgnoreCase)))
            return $"Which week is the {first.Groups["x"].Value.Trim()}? // Which week is the {first.Groups["y"].Value.Trim()}?";
        // 「作业和期中考试哪个先到期？」: parts of the course plan
        if (names is not null && AkFirstZh.Match(plain) is { Success: true } firstZh && !names.Any(n => n.Contains(firstZh.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) || n.Contains(firstZh.Groups["y"].Value.Trim(), StringComparison.OrdinalIgnoreCase)))
            return $"{firstZh.Groups["x"].Value.Trim()}和{firstZh.Groups["y"].Value.Trim()}哪个先？";
        // "Read Lab report 3 to me."
        if (names is not null && AkReadMe.Match(plain) is { Success: true } reads && names.FirstOrDefault(n => n.Trim().Equals(reads.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } its) return $"When is {its}?";
        // "What is on tomorrow after Eye check?": what comes behind that thing
        if (names is not null && AkAfterThing.Match(plain) is { Success: true } behind && names.FirstOrDefault(n => n.Trim().Equals(behind.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } afterIt) return $"What comes after {afterIt}?";
        if (plain.Length is < 4 or > 120) return said;
        // "Am I free on Friday at ten?"
        plain = AkHourWord.Replace(plain, m => (Array.IndexOf(ChNumber.Split('|'), m.Value.ToLowerInvariant()) + 1).ToString(CultureInfo.InvariantCulture));
        if (AkHourWord.IsMatch(said)) said = plain + "?";
        var chinese = plain.Any(SearchTerms.IsCjk);
        foreach (var (of, means) in chinese ? AkZh : AkEn)
        {
            if (of.Match(plain) is not { Success: true } m) continue;
            var day = m.Groups["d"].Success ? m.Groups["d"].Value.Trim() : string.Empty;
            return means switch
            {
                "due" => day.Length > 0 ? $"What is due {day}?" : "What is still to do?",
                "least" => $"Which part is worth the {(Regex.IsMatch(m.Groups["w"].Value, "least|small|low|light", Loose) ? "least" : "most")}?",
                "busy" => (Regex.IsMatch(day, "^(?:后面|接下来|未来|往后|之后)") ? "接下来一个礼拜" : day.Length > 0 ? day : "这周") + "哪天事最多？",
                "empty" => (Regex.IsMatch(day, "^(?:后面|接下来|未来|往后|之后)") ? "接下来一个礼拜" : day.Length > 0 ? day : "这周") + "哪天最空？",
                _ => Regex.Replace(m.Result(means), @"\s{2,}", " "),
            };
        }

        return said;
    }

    /// <summary>The whole reading with its questions so.</summary>
    private Meaning InUsualForm(Meaning read, string said, IReadOnlyCollection<string> names, string told)
    {
        // "Would breakfast on Friday at 10 clash with anything?", and there is no breakfast yet: whether that hour is free
        if (read.Kind == MeaningReader.Ask && read.Say is [var would9] && would9.Trim().TrimEnd('?', '？', '.', '。', ' ') is var bare9 && !QdOverlapZh.IsMatch(said) && ((AkWouldEn.Match(bare9) is { Success: true } w9 ? w9 : AkWouldZh.Match(bare9)) is { Success: true } wish)
            && !names.Any(n => n.Length > 1 && (bare9.Contains(n, StringComparison.OrdinalIgnoreCase) || n.Contains(wish.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase))) && AkOnlyWhen(wish.Groups["w"].Value))
            read = read with { Say = [bare9.Any(SearchTerms.IsCjk) ? $"{wish.Groups["w"].Value.Trim()}有空吗？" : $"Am I free {wish.Groups["w"].Value.Trim()}?"] };
        if (read.Kind == MeaningReader.Ask && read.Say is [var fits9] && QdWouldFit(fits9, said, names) is { } free9) read = read with { Say = [free9] };
        if (read.Kind is not (MeaningReader.Ask or MeaningReader.Know or MeaningReader.Outside) || read.Say.Count == 0) return read;
        // "How many deadlines are due this week?" of "count my deadlines for me": a stretch of days nobody spoke of
        var asked = read.Say.Select(s => AkWeekIn.IsMatch(s) && !AkAnySpan.IsMatch(said) && !AkAnySpan.IsMatch(told) ? AkWeekIn.Replace(s, string.Empty) : s);
        var say = asked.Select(s => InUsualForm(s, names)).SelectMany(s => s.Split(" // ")).Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return say.SequenceEqual(read.Say) ? read : read with { Kind = MeaningReader.Ask, Say = say };
    }

    private static readonly Regex AkWeekIn = new(@"\s+(?:in\s+|for\s+)?this\s+week\b|^这(?:个)?(?:周|星期|礼拜)(?=还?有(?:几|多少)个?(?:截止|任务|待办))", Loose),
        AkAnySpan = new(@"\bweeks?\b|\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|周|星期|礼拜", Loose);

    // ---------- a question that would be thrown away ----------

    // the plain questions about a day the program answers from the calendar; what is left beside them is a day and hours
    private static readonly Regex[] AkDay =
    [
        new(@"^what\s+is\s+(?:on|due|first|next|planned|left|happening)\b\s*(?<d>.*)$", Loose),
        new(@"^what\s+do\s+i\s+(?:have|need\s+to\s+do)\b\s*(?:on|due)?\s*(?<d>.+)$", Loose),
        new(@"^(?:am|will|would)\s+i\s+(?:be\s+)?(?:still\s+)?(?:free|busy)\b\s*(?<d>.+)$", Loose),
        new(@"^do\s+i\s+have\s+(?:anything|something)\b(?:\s+(?:else|on|due|planned))*\s*(?<d>.*)$", Loose),
        new(@"^is\s+(?:there\s+)?anything\b(?:\s+(?:else|on|due|planned))*\s*(?<d>.*)$", Loose),
        new(@"^(?<d>.{1,20}?)(?:我)?(?:还|都|会|一共)?有(?:没有)?(?:什么|啥|哪些|几个|几件|别的|其他)(?:别的|其他)?(?:安排|事情?|日程|课|截止|要交的|任务|活动)(?:吗|么)?$", Loose),
        new(@"^(?<d>.{1,24}?)(?:我)?(?:还|都|会|是)?(?:有空|有时间|空着?的?|没事|没安排)(?:吗|么)$", Loose),
    ];

    private static readonly (string What, Regex Form)[] AkOfTwo =
    [
        ("clash", new(@"^(?:does|do|will|would|is)\s+" + DxX + @"(?:\s+(?:on\s+)?(?<d>[^?\u0001\u0002]{3,24}?))?\s+(?:be\s+)?(?:clash|overlap|conflict|collid)\w*\s+with\s+(?:(?:the|my)\s+)?\u0002(?:\s+(?:on\s+)?(?<d>[^?\u0001\u0002]{3,24}?))?" + DxEndEn, Loose)),
        ("clash", new(@"^" + DxD + @"\u0001(?:会不会|是不是|会|是否)?(?:跟|和|与)\u0002(?:会不会|会|是不是|是否)?(?:有没有|有|时间)?(?:冲不冲突|冲突|相撞|撞上|撞车|撞不撞|撞|重叠|打架)(?:了)?(?:吗|么|不)?" + DxEndZh, Loose)),
        ("ends", new(@"^which\s+(?:one\s+)?(?:ends|finishes|is\s+over)\s+(?:later|last|latest|earlier|first|sooner)(?:\s+(?:on\s+)?(?<d>[^?,\u0001\u0002]{3,24}?))?,?\s+" + DxX + @"\s+or\s+(?:(?:the|my)\s+)?\u0002" + DxEndEn, Loose)),
        ("ends", new(@"^\u0001(?:和|跟|与|还是)\u0002(?:哪个|哪一?个|谁)(?:更|会)?(?:晚|早|先|后)(?:一?点|些)?(?:结束|完|散|下课)" + DxEndZh, Loose)),
    ];

    // "Would breakfast on Friday at 10 clash with anything?": of something that is not there it asks whether the hour is free
    private static readonly Regex AkWouldEn = new(@"^(?:would|will|does|do)\s+(?<x>.{2,60}?)\s+(?<w>(?:on\s+|at\s+|from\s+|tomorrow\b|today\b|tonight\b).+?)\s+(?:clash|overlap|conflict)\s+with\s+(?:anything|something)(?:\s+else)?$", Loose),
        AkWouldZh = new(@"^(?<w>.{2,24}?)(?:的)?(?<x>[^\d点:：]{1,16}?)(?:会不会|会|是不是)?(?:跟|和)?(?:别的(?:事|安排)?|其他(?:的)?(?:事|安排)?|什么)?(?:有)?(?:冲突|撞|撞上|重叠)(?:吗|么)$", Loose);

    /// <summary>Only a day and hours.</summary>
    private bool AkOnlyWhen(string words) =>
        ContentOf(Regex.Replace(IntentFrame.WithoutDatesAndTimes(HourSaid.Replace(RelativeDates.SpelledOut(words, FrameClock().Date), " ")), @"\b(?:morning|afternoon|evening|night|week(?:end)?|month|this|next|the|coming|before|after|until|between|and|to|from|at|on|in|by|rest|of|days?|now|yet|then)\b|上午|下午|早上|晚上|中午|傍晚|白天|凌晨|之[前后]|以[前后]|前|后|周末|这|下|本|周|月|内|里|到|至|的|点|半|从|还|那天", " ", Loose)).Length == 0;

    private List<DateTime> AkDaysOf(string words) => [.. ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(words, FrameClock().Date), FrameClock().Date), FrameClock().Date).Select(d => d.Date.Date).Distinct()];

    /// <summary>
    /// A question that was read and then thrown away, because the student did not say the name that stands in it ("一教哪个教室" of the maths exam, "what's that one due" in another language than the entry): telling something
    /// about a thing of the calendar changes nothing and its name stands in the answer, so the reading is trusted when it is one of the plain questions the program answers from its own tables (12-27).
    /// </summary>
    private Meaning? AskedOutright(Meaning read, Meaning? kept, string said, string asTyped, IReadOnlyList<MeaningLine> lines, IReadOnlyList<(string Said, string Answer)> before)
    {
        if (read.Kind != MeaningReader.Ask || read.Say.Count is 0 or > 3 || RkRhetoric.IsMatch(said)) return null;
        // it stands as the model wrote it, or it was taken for something else for a good reason
        if (kept is not null && (kept.Kind != MeaningReader.Ask || !kept.Say.All(s => s.Trim() == said.Trim() || s.Trim() == asTyped.Trim()) || read.Say.All(s => s.Trim() == said.Trim()))) return null;
        var names = lines.Select(l => l.Name).Where(n => n.Trim().Length > 1).Distinct().ToList();
        var typedDays = AkDaysOf(said);
        var told = AkDaysOf(string.Join("\n", before.Select(b => b.Said + "\n" + b.Answer)));
        var plain = new List<string>();
        foreach (var one0 in read.Say)
        {
            var one = one0.Trim();
            var bare = one.TrimEnd('?', '？', '.', '。', ' ');
            var named = DxMasked(one, names, one: false);
            if (named is null && (AkWouldEn.Match(bare) is { Success: true } would || (would = AkWouldZh.Match(bare)).Success) && AkOnlyWhen(would.Groups["w"].Value))
                (one, bare) = bare.Any(SearchTerms.IsCjk) ? ($"{would.Groups["w"].Value.Trim()}有空吗？", $"{would.Groups["w"].Value.Trim()}有空吗") : ($"Am I free {would.Groups["w"].Value.Trim()}?", $"Am I free {would.Groups["w"].Value.Trim()}");
            var known = named is (_, var once) ? DxAsks.Any(a => a.Form.IsMatch(once)) || DxTwo(one, names) is (_, _, var twice) && DxOfTwo.Concat(AkOfTwo).Any(a => a.Form.IsMatch(twice)) || AkAnything.IsMatch(once)
                : DxToDo.IsMatch(one) || AkDay.Any(f => f.Match(bare) is { Success: true } m && AkOnlyWhen(m.Groups["d"].Value));
            if (!known) return null;
            // the day in it was said, was told just before, or is the day of one of the things
            var days = AkDaysOf(named is (_, var rest) ? rest : bare);
            if (days.Count > 0 && !days.All(d => typedDays.Contains(d) || typedDays.Count == 0 && (told.Contains(d) || d == FrameClock().Date || lines.Any(l => l.Day?.Date == d)))) return null;
            if (named is null && days.Count == 0 && typedDays.Count > 0) return null;
            plain.Add(one);
        }

        NoteMeant("a plain question, asked as it was read: " + string.Join(" // ", plain));
        return read with { Say = plain };
    }

    private static readonly Regex AkAnything = new(@"^(?:does|do|will|would|is)\s+" + DxX + @"\s+(?:clash|overlap|conflict)\w*\s+with\s+(?:anything|something)(?:\s+else)?" + DxEndEn + @"|^\u0001(?:会不会|会|是不是)?(?:跟|和|与)?(?:别的(?:事|安排)?|其他(?:的)?(?:事|安排)?|什么)?(?:有)?(?:冲突|撞|撞上|重叠)(?:吗|么)" + DxEndZh, Loose);

    /// <summary>The trained reader heard a question about the student's own things: no page of the guide is the answer ("will i still make the 9 o clock" got the one on reminders, 12-27).</summary>
    private bool OfOwnThings(string message) => TrainedReader && _meant is { Read.Kind: MeaningReader.Ask } && !RequestClassifier.AsksHowTo(message) && Manual.AskedFor(message) is null;

    private static readonly Regex
        AkKindEn = new(@"^(?:which|what|when)\s+(?:(?:is|are)\s+)?(?:(?:of\s+)?(?:my|the)\s+)?(?:(?<w>first|last|next|earliest|latest)\s+)?(?:final\s+)?(?<k>exams?|tests?|quiz(?:zes)?|papers?|finals?|class(?:es)?|lectures?|meetings?)(?:\s+(?:is|comes|do\s+i\s+have)\s+(?:the\s+)?(?<w>first|last|next|earliest|latest))?$", Loose),
        AkKindZh = new(@"^(?:我的?)?(?:(?<w>最后|第一|最早|最近|下)(?:的)?(?:一)?(?:个|门|场|科|节|次)?|哪(?:一)?(?:个|门|场|科|节|次))(?<k>考试|考|测验|小测|课|会议|会)(?:在)?(?:最)?(?<w>先|早|后|晚)?(?:考|到|来|上|开)?(?:是)?(?:哪(?:天|一天|个|门|场|科|节)|什么时候|几时)?$", Loose);

    /// <summary>"Which final exam is last?", 「最后一场考试是哪天？」: of the things of one kind the first or the last that is still to come.</summary>
    private async Task<ChatReply?> OfAKindAsync(string message, CancellationToken ct)
    {
        if (_meant is not { Read.Kind: MeaningReader.Ask } || message.Length is < 5 or > 80) return null;
        var bare = message.Trim().TrimEnd('?', '？', '.', '。', '!', '！', ' ');
        if ((AkKindEn.Match(bare) is { Success: true } en ? en : AkKindZh.Match(bare)) is not { Success: true } m || m.Groups["w"].Captures.Count != 1) return null;
        var kind = Regex.IsMatch(m.Groups["k"].Value, "考|测|exam|test|quiz|paper|final", Loose) ? TitleExam : Regex.IsMatch(m.Groups["k"].Value, "会|meeting", Loose) ? TitleMeet : TitleClass;
        var now = FrameClock();
        var all = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && a.At.Date.Date >= now.Date && a.At.Date.Date != DateTime.MaxValue.Date && kind.IsMatch(a.Name) && !(a.At.Date.Date == now.Date && a.At.End.Length > 0 && string.CompareOrdinal(a.At.End, now.ToString("HH:mm", CultureInfo.InvariantCulture)) <= 0))
            .OrderBy(a => NowOf(a).Day).ThenBy(a => NowOf(a).Start, StringComparer.Ordinal).ToList();
        if (all.Count == 0) return null;
        var last = Regex.IsMatch(m.Groups["w"].Value, "last|latest|最后|后|晚", Loose);
        var it = last ? all[^1] : all[0];
        return Program(message, Listed(message, FrameMessages.T415(last, it.Line, all.Count), [it.Line]), "frame-ask");
    }

    /// <summary>"Does the choir clash with the library shift?", "Which ends later, the quiz or the drinks?": told from the two things, with the new day and hours of a change that waits.</summary>
    private async Task<ChatReply?> OfTwoAskedAsync(string message, CancellationToken ct)
    {
        // as it was typed as well, when the two names stand in it whole
        if (_meant is not (null or { Read.Kind: MeaningReader.Ask }) || message.Length is < 8 or > 180 || message.Contains('\n')) return null;
        var all = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && a.At.Date.Date != DateTime.MaxValue.Date).ToList();
        var names = all.SelectMany(a => new[] { a.Name, a.At.Title }).ToList();
        if (DxTwo(message.Trim(), names) is not (var first, var other, var bare)) return null;
        foreach (var (what, form) in AkOfTwo)
        {
            if (form.Match(bare) is not { Success: true } m) continue;
            var day = m.Groups["d"] is { Success: true, Length: > 0 } d ? AkDaysOf(d.Value) : [];
            List<PaThing> Of(string n) => [.. all.Where(a => (a.Name.Equals(n, StringComparison.OrdinalIgnoreCase) || a.At.Title.Trim().Equals(n, StringComparison.OrdinalIgnoreCase)) && HoursOf(a).Start.Length > 0)];
            var (ones, others) = (Of(first), Of(other));
            if (ones.Count == 0 || others.Count == 0) return null;
            // of several with one name: the one of the day that was said, else a pair of one day, else the next one
            if (day.Count > 0) (ones, others) = (ones.Where(a => day.Contains(NowOf(a).Day)).DefaultIfEmpty(ones[0]).ToList(), others.Where(a => day.Contains(NowOf(a).Day)).DefaultIfEmpty(others[0]).ToList());
            var pair = ones.SelectMany(_ => others, (a, b) => (A: a, B: b)).Where(p => p.A.At != p.B.At).OrderBy(p => NowOf(p.A).Day == NowOf(p.B).Day ? 0 : 1).ThenBy(p => NowOf(p.A).Day).FirstOrDefault();
            if (pair.A is null) return null;
            string LineOf(PaThing a) => NowOf(a) is var (d1, s1, e1) && (d1 != a.At.Date.Date || s1 != a.At.Start || e1 != a.At.End) ? FrameMessages.DayLine(d1, s1, e1, a.At.Title) : a.Line;
            var two = new[] { pair.A, pair.B }.OrderBy(a => NowOf(a).Day).ThenBy(a => what == "ends" ? NowOf(a).End : NowOf(a).Start, StringComparer.Ordinal).ToList();
            var lines = two.Select(LineOf).ToList();
            _twoTold = (two[0].Line, two[1].Line, _turnNo);
            if (what == "ends") return Program(message, Listed(message, FrameMessages.T414(two[1].Name, NowOf(two[1]).End, two[0].Name, NowOf(two[0]).End, lines), lines), "frame-ask");
            var clash = NowOf(two[0]).Day == NowOf(two[1]).Day && string.CompareOrdinal(NowOf(two[1]).Start, NowOf(two[0]).End is { Length: > 0 } e ? e : NowOf(two[0]).Start) < 0;
            int? gap = clash || NowOf(two[0]).Day != NowOf(two[1]).Day ? null : MinutesFrom((NowOf(two[0]).End is { Length: > 0 } over ? over : NowOf(two[0]).Start, NowOf(two[1]).Start)) ?? 0;
            return Program(message, Listed(message, FrameMessages.T413(clash, lines, gap), lines), "frame-ask");
        }

        return null;
    }
}

public static partial class FrameMessages
{
    /// <summary>12-27: whether two things that are named overlap.</summary>
    public static string T413(bool clash, IReadOnlyList<string> lines, int? gap)
    {
        var list = "\n- " + string.Join("\n- ", lines);
        var (h, m) = ((gap ?? 0) / 60, (gap ?? 0) % 60);
        var between = gap is null ? string.Empty : gap == 0 ? PromptLanguage.A("\n中间没有空档，一个完了另一个就开始。", "\nThere is no gap: one starts when the other ends.", "\nTiada selang: satu bermula apabila yang lain tamat.")
            : PromptLanguage.A("\n中间有 " + (h > 0 ? $"{h} 小时" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} 分钟" : string.Empty) + "。",
                "\nThe gap is " + (h > 0 ? h == 1 ? "1 hour" : $"{h} hours" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minutes" : string.Empty) + ".",
                "\nAda " + (h > 0 ? $"{h} jam" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minit" : string.Empty) + " antara keduanya.");
        return (clash ? PromptLanguage.A("会撞上：", "Yes, they overlap:", "Ya, bertindih:") : PromptLanguage.A("不撞：", "No, they don't overlap:", "Tidak, tidak bertindih:")) + list + between;
    }

    /// <summary>12-27: the first or the last of one kind of thing.</summary>
    public static string T415(bool last, string line, int count) => (last ? PromptLanguage.A("最后的是：", "The last one is: ", "Yang terakhir ialah: ") : PromptLanguage.A("最先的是：", "The first one is: ", "Yang pertama ialah: ")) + line
        + (count > 1 ? PromptLanguage.A($"（这一类还有 {count - 1} 个）", $" ({count - 1} more of that kind)", $" ({count - 1} lagi jenis itu)") : string.Empty);

    /// <summary>12-27: which of two things ends later.</summary>
    public static string T414(string later, string at, string sooner, string before, IReadOnlyList<string> lines) =>
        PromptLanguage.A($"「{later}」结束得晚：{at}，「{sooner}」是 {before}。", $"\"{later}\" ends later: at {at}; \"{sooner}\" ends at {before}.", $"\"{later}\" tamat lebih lewat: pada {at}; \"{sooner}\" tamat pada {before}.") + "\n- " + string.Join("\n- ", lines);
}
