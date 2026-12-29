using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27, talks written by two people who know none of the rules: the model had understood them, and its plain sentence went through the older ways once more. Their word lists tripped over the
// name of the thing itself (「拍毕业照」 holds 毕业, "respondent 3" a number, "Cat sitter in" an "in"). A plain question about one thing that is there, and a plain change of its length, its end,
// its place or its note, is answered from the thing at once: its whole name is taken out first, and what is left is one of a few known forms.
public sealed partial class CogniCustosRuntime
{
    /// <summary>What a plain sentence wants of one thing that is there, read before anything is done.</summary>
    private sealed record Straight(string What, string Name, List<PaThing> Its, string Said, DateTime? Day, NewEnd? Ends, string? Text)
    {
        public PendingRevision? Change { get; init; }
        public QdDays? Days { get; init; }
    }

    private const string DxX = @"(?:(?:the|my|our)\s+)?\u0001",
        DxOn = @"(?:,?\s+(?:on\s+)?(?<d>[^?\u0001]{2,30}?))?",
        DxOnLast = @"(?:,?\s+(?:on\s+)?(?<d>[^?\u0001]{2,30}?))??",   // "an hour and a half long": no day in it
        DxEndEn = @"\s*[?.!]*$",
        DxD = @"(?:(?<d>[^\u0001，,？?]{1,14}?)的?\s*)?",
        DxEndZh = @"(?:的|呢|啊|呀)*\s*[？?。！!]*$",
        DxWeekday = @"(?:mon|tues|wednes|thurs|fri|satur|sun)day",
        DxDay1 = @"(?:\s+on\s+(?<d1>" + DxWeekday + "))?", DxDay2 = @"(?:\s+on\s+(?<d2>" + DxWeekday + "))?", DxDayBoth = @"(?:\s+on\s+(?<d0>" + DxWeekday + "))?";

    private static readonly (string What, Regex Form)[] DxAsks =
    [
        ("ends", new(@"^(?:when|(?:at\s+)?what\s+time)\s+(?:does|do|is|will)\s+" + DxX + @"\s+(?:end|finish|be\s+over|over|done)" + DxOn + DxEndEn, Loose)),
        ("ends", new("^" + DxD + @"\u0001(?:是|要|会|到|开到|上到)*(?:几点钟?|什么时候|啥时候|几时)(?:能|会|可以|才|就)*(?:结束|完|散|下课|下班|散会|散场|收工)" + DxEndZh + "|^" + DxD + @"\u0001的?结束时间是?(?:几点钟?|什么时候)" + DxEndZh + "|^" + DxD + @"\u0001(?:开|上|打|做|拍|搞|忙)?到几点(?:结束)?" + DxEndZh, Loose)),
        ("long", new(@"^how\s+long\s+(?:is|are|does|do|will)\s+" + DxX + @"(?:\s+(?:take|last|be|go\s+on|run))*" + DxOn + DxEndEn, Loose)),
        ("long", new("^" + DxD + @"\u0001(?:一共|总共|大概|大约)*(?:要|有|得|需要|开|上|是|用|花)*(?:多久|多长(?:时间)?|几个?(?:小时|钟头?)|多少个?(?:分钟|小时|钟头))" + DxEndZh, Loose)),
        ("where", new(@"^(?:where|(?:in\s+|at\s+)?(?:which|what)\s+(?:room|place|hall|venue|building))(?:['’]s|\s+(?:is|are|does|do|will))\s+" + DxX + @"(?:\s+(?:at|in|held|be|take\s+place|happening))*" + DxOn + DxEndEn, Loose)),
        ("where", new("^" + DxD + @"\u0001(?:是|要|会)*在?(?:哪里?|哪儿|什么地方|哪个?(?:教室|房间|地方|楼|校区))(?:开|上|考|举行|见面?|集合|进行)*" + DxEndZh + "|^" + DxD + @"\u0001的?(?:地点|地方|位置|教室)(?:是|在)*(?:哪里?|哪儿|什么(?:地方)?|哪个?教室)" + DxEndZh, Loose)),
        // "Who is coming to Drama club?", 「统计学大课有谁来？」: that is not kept, and its line is told
        ("who", new(@"^who\s+(?:else\s+)?(?:(?:is|are|will\s+be|comes|goes)\s+)?(?:(?:coming|going|there|in|at|with\s+me)\s+)*(?:to|at|in|for|on)?\s*" + DxX + DxOn + DxEndEn + @"|^who\s+is\s+" + DxX + @"\s+with" + DxOn + DxEndEn, Loose)),
        ("who", new("^" + DxD + @"\u0001(?:都|还|是|会|要)*(?:有|和|跟|与)?(?:谁|哪些人|什么人|几个人)(?:一起|一块儿?|会|要|都)*(?:来|去|参加|在)?" + DxEndZh, Loose)),
        ("until", new(@"^how\s+(?:many\s+(?:more\s+)?days|long)\s+(?:(?:is\s+it|are\s+there|are\s+left|left|to\s+go|still)\s+)*(?:until|till|to|before)\s+" + DxX + @"(?:\s+(?:is\s+due|starts?|begins?))?" + DxEndEn, Loose)),
        ("until", new(@"^(?:离|距离?|到)\u0001(?:开始|截止|开考)?(?:还有|还剩|有|还要)(?:(?:几|多少)天|多久|多长时间)" + DxEndZh + @"|^\u0001(?:开始|截止|开考)?(?:还有|还剩)(?:(?:几|多少)天|多久|多长时间)" + DxEndZh, Loose)),
        ("n before", new(@"^what\s+time\s+is\s+(?<n>[^\u0001]{2,24}?)\s+before\s+" + DxX + DxOn + DxEndEn, Loose)),
        ("n before", new("^" + DxD + @"\u0001(?:开始)?(?:之前|以前|前|提前)(?<n>[^\u0001]{1,10}?)是(?:几点钟?|什么时候)" + DxEndZh, Loose)),
        ("there", new(@"^(?:do\s+i\s+have|have\s+i\s+got|is\s+there)\s+(?:an?\s+)?" + DxX + @"\s+(?:on\s+)?(?<d>[^?\u0001]{2,30}?)" + DxEndEn, Loose)),
        ("there", new(@"^(?<d>[^\u0001，,？?]{1,14}?)(?:还)?有(?:没有)?\u0001(?:吗|么|没有)?" + DxEndZh, Loose)),
        ("done?", new(@"^(?:is|are)\s+" + DxX + @"\s+(?:done|finished|completed|ticked(?:\s+off)?)(?:\s+yet)?" + DxEndEn + @"|^did\s+i\s+(?:already\s+)?(?:finish|do|complete|tick(?:\s+off)?)\s+" + DxX + DxEndEn, Loose)),
        ("done?", new(@"^\u0001(?:是不是|有没有)?(?:已经)?(?:做完|完成|弄完|弄好|搞定|交|打勾|标成?完成)了?(?:吗|没有?|么)(?:了|没)?" + DxEndZh, Loose)),
        ("when", new(@"^(?:when|(?:on\s+)?(?:which|what)\s+(?:day|date|time|weekday)|at\s+what\s+time)(?:['’]s|\s+(?:is|are|was|does|do|will))\s+" + DxX + @"(?:\s+(?<due>due)|\s+(?:on|at|starts?|begins?|take\s+place|be|happening))*" + DxOn + DxEndEn, Loose)),
        // "Read Lab report 3 to me.": its line (12-27, a question the trained model wrote in its own words)
        ("when", new(@"^(?:read|show|tell)\s+(?:me\s+)?(?:about\s+)?(?:out\s+)?" + DxX + @"(?:\s+to\s+me)?(?:\s+again)?" + DxEndEn, Loose)),
        ("when", new("^" + DxD + @"\u0001(?:这个|那个|这次|那次)?(?:是|要|在|会|定在|安排在|的(?:时间|日期)是)*(?:什么时候|啥时候|几时|何时|什么时间|哪一?天|几月几[号日]|几[号日]|周几|星期几|礼拜几|几点钟?)(?<due>截止|交|到期|要交)?(?:开始|开|来着|举行|考试?|上|到)*" + DxEndZh + "|^" + DxD + @"\u0001的?(?<due>截止)(?:日期|时间)?(?:是|在)*(?:什么时候|哪一?天|几[号日]|几点|周几|星期几)" + DxEndZh, Loose)),
    ];

    private static readonly (string What, Regex Form)[] DxOrders =
    [
        ("end", new(@"^(?:make|let|have)\s+" + DxX + DxOn + @"\s+end\s+at\s+(?<h>.+?)\s*[.!]*$|^end\s+" + DxX + @"\s+at\s+(?<h>.+?)\s*[.!]*$", Loose)),
        ("end", new("^把" + DxD + @"\u0001的?结束时间(?:改|调|挪|提前|延长|推迟|换|定)*(?:到|成|为|在)(?<h>.+?)\s*[。！!]*$", Loose)),
        ("length", new(@"^make\s+" + DxX + DxOnLast + @"\s+(?<n>(?:\d|an?\b|half|one|two|three|four|five|six|ninety|sixty|forty|thirty|twenty)[^\u0001]{0,24}?)\s+long\s*[.!]*$", Loose)),
        ("length", new("^把" + DxD + @"\u0001(?:的?时长|的?时间)?(?:改成|改为|改到|缩短到|缩短成|缩短为|延长到|延长为|定为|设为|变成)(?<n>[^，,\u0001]*?(?:小时|分钟|钟头|刻钟|小时半|钟))\s*[。！!]*$", Loose)),
        ("longer", new(@"^make\s+" + DxX + DxOnLast + @"\s+(?<n>(?:\d|an?\b|half|one|two|three|four|five|six|ten|fifteen|twenty|thirty|forty|sixty|ninety)[^\u0001]{0,24}?)\s+(?:(?<less>shorter)|longer)\s*[.!]*$", Loose)),
        ("longer", new("^把" + DxD + @"\u0001(?:的?时间|的?时长)?(?:延长|加长|(?<less>缩短|减少))(?<n>[^到成为，,\u0001]*?(?:小时|分钟|钟头|刻钟|小时半|个?钟|分))\s*[。！!]*$", Loose)),
        ("note", new(@"^(?:add|put|leave|write)\s+a\s+note\s+(?:to|on|for)\s+" + DxX + DxOn + @"\s*[:：]\s*(?<t>.+?)\s*\.?$", Loose)),
        ("note", new("^(?:给|在)?" + DxD + @"\u0001的?备注(?:里|上)?写上?\s*[：:，,]?\s*(?<t>.+?)\s*。?$", Loose)),
        ("place", new(@"^set\s+the\s+place\s+of\s+" + DxX + DxOn + @"\s+to\s+(?<t>.+?)\s*\.?$", Loose)),
        ("place", new("^把" + DxD + @"\u0001的(?:地点|地方|位置|教室)(?:改|定|换|设|写)?(?:到|成|为|在|是)(?<t>.+?)\s*。?$", Loose)),
        ("rename", new(@"^rename\s+" + DxX + DxOn + @"\s+to\s+(?<t>[^\u0001]{2,60}?)\s*\.?$", Loose)),
        ("rename", new("^把" + DxD + @"\u0001的?(?:名字|名称|标题)(?:改|换)(?:成|为|叫|到)(?<t>[^\u0001]{1,40}?)\s*。?$|^把" + DxD + @"\u0001改(?:名|名字|名为|名叫|名成|叫)(?:为|叫|成)?(?<t>[^\u0001]{1,40}?)\s*。?$", Loose)),
        ("keep", new(@"^(?:keep|leave)\s+" + DxX + @"(?:\s+(?:as\s+(?:it\s+)?is|unchanged|where\s+it\s+is))?" + DxOn + DxEndEn, Loose)),
        ("keep", new("^" + DxD + @"\u0001(?:的?时间)?(?:不变|不改|不动|照旧|保持不变|保留)" + DxEndZh + "|^保留" + DxD + @"\u0001\s*。?$", Loose)),
        // of a card: "no wait, make it the whole day" (12-28)
        ("all day", new(@"^(?:make|move|change)\s+" + DxX + DxOn + @"\s+(?:to\s+|for\s+)?(?:an?\s+|the\s+)?(?:all[\s-]day|whole\s+day)(?:\s+(?:entry|event|thing|card|long))?\s*[.!]*$", Loose)),
        ("all day", new("^把?" + DxD + @"\u0001(?:改|换|设|变|定|弄|标)(?:成|为|到|作)?(?:全天|一?整天)(?:的)?\s*[。！!]*$", Loose)),
        ("no due", new(@"^remove\s+the\s+deadline\s+of\s+" + DxX + @"\s*[.!]*$", Loose)),
        ("no due", new(@"^\u0001不设截止\s*[。！!]*$", Loose)),
        ("repeat", new(@"^make\s+" + DxX + @"\s+(?:repeat\s+)?(?<t>every\s+(?:month|day|year|other\s+week|two\s+weeks)|monthly|daily|yearly)" + DxEndEn, Loose)),
        ("repeat", new(@"^(?:把)?\u0001(?:改成|变成|设成|以后)?(?<t>每(?:个)?(?:月|天|日|年)|每两周|每隔一?周)(?:都|也)?(?:有|加|放|重复)?(?:一次|一遍)?" + DxEndZh, Loose)),
        ("either", new(@"^move\s+" + DxX + DxOn + @"\s+to\s+(?<a>.+?)\s*,?\s*\b(?:or|and)\s+(?:to\s+)?(?<b>.+?)\s*[.!]*$", Loose)),
        ("either", new("^把" + DxD + @"\u0001(?:改|挪|调|换|移|推迟|提前)(?:到|至|成)(?<a>.+?)(?:或者?|还是)(?<b>.+?)\s*[。！!]*$", Loose)),
        // "Delete Return the drill.", of a task and of nothing else: the page of the tasks deletes it. Read once more by the older ways, the calendar was looked through first, and an entry
        // that shares a word with it was listed in its place ("Fire drill")
        ("delete", new(@"^(?:delete|remove)\s+" + DxX + DxEndEn, Loose)),
        ("delete", new(@"^(?:删掉|删除|删了|取消|去掉)\u0001" + DxEndZh, Loose)),
        ("move", new(@"^move\s+" + DxX + DxOn + @"\s+to\s+(?<h>.+?)\s*[.!]*$", Loose)),
        ("move", new("^把" + DxD + @"\u0001(?:改|挪|调|换|移|推迟|提前)(?:到|至|成)(?<h>.+?)\s*[。！!]*$", Loose)),
        ("to when", new(@"^(?:move|postpone|reschedule|delay|change|shift|push)\s+" + DxX + @"(?:\s+(?:back|later|earlier|forward))?" + DxEndEn, Loose)),
        ("to when", new("^把" + DxD + @"\u0001(?:往后|往前|向后|向前)?(?:推迟|延后|提前|推后|推|挪|延|改|换|移|调)(?:一推|一下|一挪)?(?:时间)?\s*。?$", Loose)),
    ];

    // of two things: \u0001 the first that is named, \u0002 the other
    private static readonly (string What, Regex Form)[] DxOfTwo =
    [
        ("between", new(@"^how\s+(?:much\s+time|long|many\s+(?:days|hours|minutes))\s+(?:is|are)\s+(?:it\s+|there\s+)?between\s+(?:(?:the|my)\s+)?\u0001\s+and\s+(?:(?:the|my)\s+)?\u0002" + DxEndEn, Loose)),
        ("between", new(@"^\u0001(?:和|跟|与|到)\u0002(?:之间|中间)?(?:一共|总共)?(?:相?隔了?|相?差|有|是)*(?:多久|多长(?:时间)?|(?:几|多少)天|几个?小时|多少(?:分钟|小时|时间))" + DxEndZh, Loose)),
        ("first", new(@"^which\s+(?:one\s+)?(?:is|comes)\s+(?:due\s+)?(?:first|earlier|sooner),?\s+(?:(?:the|my)\s+)?\u0001\s+or\s+(?:(?:the|my)\s+)?\u0002" + DxEndEn, Loose)),
        ("first", new(@"^\u0001(?:和|跟|与|还是)\u0002[，, ]?(?:哪个|哪一?个|谁)(?:更|比较)?(?:先|早|在前)(?:到期|截止|交|考|开始|到|做)?" + DxEndZh, Loose)),
        // 12-27: which of two takes longer, and whether they are on one day (AskDirect.cs)
        ("which longer", new(@"^which\s+(?:one\s+)?(?:is|takes|lasts|goes)\s+(?:the\s+|on\s+)?(?<w>longer|longest|shorter|shortest),?\s+(?:(?:the|my)\s+)?\u0001\s+or\s+(?:(?:the|my)\s+)?\u0002" + DxEndEn, Loose)),
        ("which longer", new(@"^\u0001(?:和|跟|与|还是)\u0002[，, ]?(?:哪个|哪一?个|谁)(?:的)?(?:花的?|用的?|占的?|要)?(?:时间|时长)?(?:更|比较|会|要)?(?<w>长|久|短)(?:一点|一些|些)?" + DxEndZh, Loose)),
        ("same day", new(@"^(?:are|is)\s+(?:(?:the|my)\s+)?\u0001\s+and\s+(?:(?:the|my)\s+)?\u0002\s+(?:both\s+|due\s+)*(?:on\s+)?the\s+same\s+day" + DxEndEn, Loose)),
        ("same day", new(@"^\u0001(?:和|跟|与)\u0002(?:都)?(?:是不是|是|在)?(?:同一天|同一日|一天)(?:的)?(?:截止|到期|交|考)?(?:吗|么|吧)?" + DxEndZh, Loose)),
        // 12-27: of two things that are named, whether their hours overlap, which ends later, whether the one is before the other: said from their hours. A model was left to answer
        // "Does Hep B jab clash with NUR204 skills check?", and "Which ends later, A or B?" was answered with the two lines and no word about which
        ("clash", new(@"^(?:does|do|will|would|is|are)\s+(?:(?:the|my)\s+)?\u0001" + DxDay1 + @"\s+(?:going\s+to\s+)?(?:clash(?:ing)?|overlap(?:ping)?|collide|conflict(?:ing)?|run\s+into)(?:\s+with)?\s+(?:(?:the|my)\s+)?\u0002" + DxDay2 + DxEndEn, Loose)),
        ("clash", new(@"^\u0001(?:会不会|是不是|会|有没有)?(?:和|跟|与|同)\u0002(?:会不会|是不是|会|有没有)?(?:相?撞|冲突|重叠|打架|撞车)(?:了|上)?(?:吗|么|没有?|不|呢)?" + DxEndZh, Loose)),
        ("later", new(@"^which\s+(?:one\s+)?(?:ends|finishes|is\s+over|is\s+done)\s+(?<w>later|last|latest|first|earlier|sooner|earliest)" + DxDayBoth + @",?\s+(?:(?:the|my)\s+)?\u0001\s+or\s+(?:(?:the|my)\s+)?\u0002" + DxEndEn, Loose)),
        ("later", new(@"^\u0001(?:和|跟|与|还是)\u0002(?:哪个|哪一?个|谁)(?:更)?(?<w>先|早|晚|后)(?:结束|完|散|下课|下班)" + DxEndZh, Loose)),
        ("order", new(@"^(?:is|does)\s+(?:(?:the|my)\s+)?\u0001" + DxDay1 + @"\s+(?:come\s+|happen\s+)?(?<w>before|after)\s+(?:(?:the|my)\s+)?\u0002" + DxDay2 + DxEndEn, Loose)),
    ];

    // "Which tasks are overdue?", 「哪些任务过期了？」: asked in many ways ("did i miss any deadline", 「有没有漏交的」), and no form of the program knew it (12-27)
    private static readonly Regex DxOverdue = new(@"^(?:which|what)\s+(?:of\s+my\s+)?(?:(?:tasks?|assignments?|deadlines?|things?|work|homework)\s+)?(?:is|are|have\s+i)\s+(?:already\s+)?(?:over\s?due|late|missed|past\s+(?:(?:their|the|its)\s+)?(?:due(?:\s+date)?|deadline))" + DxEndEn
        + @"|^(?:do\s+i\s+have|have\s+i\s+got|is\s+there|are\s+there|is|are)\s+any(?:thing)?\s*(?:tasks?|assignments?|deadlines?|work|homework)?\s*(?:already\s+)?(?:over\s?due|late|past\s+(?:due|(?:its|their)\s+deadline))(?:\s+(?:tasks?|assignments?|deadlines?|work))?" + DxEndEn
        + @"|^(?:我)?(?:现在)?(?:还)?(?:有没有|有)?(?:哪些|什么|几个|多少)?(?:个)?(?:任务|作业|东西|事情?|截止)?(?:是|有|都|已经)*(?:过期|逾期|超期|漏交|过了截止(?:日期?)?)(?:了|的|没交)*(?:任务|作业|东西)?(?:没有?|吗|么|有哪些)?" + DxEndZh, Loose);

    private static readonly Regex DxToDo = new(@"^what\s+(?:is|do\s+i)\s+still\s+(?:have\s+)?(?:left\s+)?to\s+do(?:\s+(?:this\s+week|today|now|next\s+week))?" + DxEndEn, Loose);

    /// <summary>Two things by their whole names, in the order they are named.</summary>
    private static (string First, string Other, string Bare)? DxTwo(string said, IReadOnlyCollection<string> names)
    {
        if (DxMasked(said, names, one: false) is not (var a, var once) || DxMasked(once, names, one: false) is not (var b, var twice)) return null;
        if (DxMasked(twice, names, one: false) is not null || twice.Count(ch => ch == '\u0001') != 2) return null;
        var firstIsA = once.IndexOf('\u0001') is var at && twice.IndexOf('\u0001') == at;
        var last = twice.LastIndexOf('\u0001');
        return (firstIsA ? a : b, firstIsA ? b : a, twice[..last] + "\u0002" + twice[(last + 1)..]);
    }

    /// <summary>The sentence with the whole name of one thing taken out of it; null when none stands in it, or two do.</summary>
    private static (string Name, string Bare)? DxMasked(string said, IEnumerable<string> names, bool one = true)
    {
        string? found = null;
        foreach (var n in names.Select(n => n.Trim()).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length))
        {
            var at = -1;
            do at = said.IndexOf(n, at + 1, StringComparison.OrdinalIgnoreCase);
            while (at >= 0 && (char.IsAsciiLetterOrDigit(n[0]) && at > 0 && char.IsAsciiLetterOrDigit(said[at - 1]) || char.IsAsciiLetterOrDigit(n[^1]) && at + n.Length < said.Length && char.IsAsciiLetterOrDigit(said[at + n.Length])));
            if (at < 0) continue;
            if (!one) return (n, said[..at] + "\u0001" + said[(at + n.Length)..]);
            if (found is not null) return null;
            found = n;
            said = said[..at] + "\u0001" + said[(at + n.Length)..];
        }

        return found is null ? null : (found, said);
    }

    /// <summary>The one thing of the calendar a plain sentence of the model's names in full; its own name, as it is written there.</summary>
    private async Task<string?> WholeNameInAsync(string said, CancellationToken ct) =>
        DxMasked(said, (await PaAllAsync(ct).ConfigureAwait(false)).SelectMany(a => new[] { a.Name, a.At.Title })) is (var name, _) ? name : null;

    private static bool DxKnows(string sentence, IEnumerable<string> names) =>
        DxMasked(sentence.Trim(), names) is (_, var bare) && (DxOrders.Any(o => o.Form.IsMatch(bare)) || DxLead(bare));

    /// <summary>What is asked of two things that are both named in full: "clash", "later", "order", "between", "first"; null when the sentence is no such question.</summary>
    private static string? DxOfTwoAsked(string sentence, IEnumerable<string> names) =>
        DxTwo(sentence.Trim(), names.ToList()) is (_, _, var two) ? DxOfTwo.FirstOrDefault(f => f.Form.IsMatch(two)).What : null;

    /// <summary>A question about one thing or two that are named in full, in one of the forms that are answered here from the calendar.</summary>
    private static bool DxAsksOf(string sentence, IEnumerable<string> names)
    {
        var (said, all) = (sentence.Trim(), names.ToList());
        return DxTwo(said, all) is (_, _, var two) && DxOfTwo.Any(f => f.Form.IsMatch(two)) || DxMasked(said, all) is (_, var bare) && DxAsks.Any(a => a.Form.IsMatch(bare));
    }

    // 「X提前两小时提醒我」, "Remind me an hour before X.": nothing else is left of the sentence
    private static bool DxLead(string bare) => LeadRequest.IsMatch(bare) && Regex.Replace(LeadRequest.Replace(bare, " "), @"\u0001(?:\s+on\s+(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?(?:\s+[a-z]{3,9})?))?|\b(?:the|my|of|to|for|please|starts?|begins?)\b|开始|一下|一声|[我帮请\s\p{P}]", string.Empty, Loose).Length == 0;

    /// <summary>A plain sentence of the reading that is about one thing by its whole name, in one of the known forms; null: it goes the way it always went.</summary>
    private async Task<Straight?> StraightAsync(string said, CancellationToken ct)
    {
        return CurrentFrame is { Waiting: not "none" } ? null : await StraightOnceAsync(said, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// "Which day is \"haircut\"?", and then "the group meeting ends at 6pm", "cancel the group meeting", "and i need to buy milk by saturday": the plain sentences are about something else than what is asked
    /// about. That is seen to, and the question stays open (12-27: with an open question nearly every plain order went to the thing that was asked about).
    /// </summary>
    private bool AboutAnother(Meaning read, string? words = null)
    {
        if (CurrentFrame is not { Waiting: not ("none" or "title"), StagedIds.Count: 0, Title: { } asked } open9 || !(ReadsBeside ?? TrainedReader) || read.Kind is not (MeaningReader.Order or MeaningReader.Ask) || read.Say.Count == 0) return false;
        // "Change that one as you said, or add another?" has no name of its own: only something new is surely about another thing
        if (asked.Length < 2 && open9.Waiting != "which") return false;
        var bare = asked.Length < 2 ? string.Empty : PlannerTools.SplitPlace(asked).Title.Trim();
        return read.Say.All(s =>
        {
            var chinese = s.Any(SearchTerms.IsCjk);
            if (bare.Length > 0 && (SaidIn(s, bare) || SharedWith(s, bare, chinese).Length > (chinese ? 0 : 2))) return false;
            if (read.Kind == MeaningReader.Ask || VerbOf(s.Trim().TrimEnd('.', '。'), chinese) is not ("add" or "task")) return bare.Length > 0 && _meantNames.Any(n => n.Length > 1 && s.Contains(n, StringComparison.OrdinalIgnoreCase));
            return (chinese ? DxNewZh : DxNewEn).Match(s.Trim()) is { Success: true } named && SaidIn(words ?? _saidNow?.Words ?? string.Empty, named.Groups["x"].Value.Trim());
        });
    }

    private static readonly Regex
        DxNewEn = new(@"^add\s+(?:the\s+task\s+|a\s+|an\s+|the\s+)?(?<x>[^,.]{2,60}?)(?=,|\s+(?:due|on|at|from|for|by|today|tomorrow|tonight|next|this)\b|\.?$)", Loose),
        DxNewZh = new(@"^加(?:个任务|一个|个)?[：:]?\s*(?<x>[^，,。]{1,40})", Loose);

    private async Task<Straight?> StraightOnceAsync(string said, CancellationToken ct)
    {
        if (!ClassifyByModel || _meant is null || said.Length is < 4 or > 160 || said.Contains('\n')) return null;
        said = said.Trim();
        var all = await PaAllAsync(ct).ConfigureAwait(false);
        if (NwReader && _meant.Read.Kind == MeaningReader.Order) all.AddRange(ArUndated());   // Around.cs: a task that waits without a last day
        if (DxToDo.IsMatch(said)) return new Straight("to do", string.Empty, [], said, null, null, null);
        if (_meant.Read.Kind == MeaningReader.Ask && DxOverdue.IsMatch(said)) return new Straight("overdue", string.Empty, [], said, null, null, null);
        if (_meant.Read.Kind == MeaningReader.Ask && QdDaysOf(said, _meant.Typed) is { } ofDays) return new Straight("days", string.Empty, [], said, null, null, null) { Days = ofDays };
        var names = all.SelectMany(a => new[] { a.Name, a.At.Title }).ToList();
        if (DxTwo(said, names) is (var first1, var other1, var bare2) && DxOfTwo.Select(f => (f.What, Is: f.Form.Match(bare2))).FirstOrDefault(f => f.Is.Success) is { What: { } ofTwo, Is: { } how })
        {
            List<PaThing> Of(string n) => all.Where(a => (a.Name.Equals(n, StringComparison.OrdinalIgnoreCase) || a.At.Title.Trim().Equals(n, StringComparison.OrdinalIgnoreCase)) && a.At.Date.Date != DateTime.MaxValue.Date).ToList();
            if (ofTwo is "clash" or "later" or "order")
            {
                // two of one name ("Library shift" on Friday and on Saturday, a dentist that is there and one that waits as a card): the day that was said tells which, and where it is
                // not told the older ways list them all, as they did
                List<PaThing> On(List<PaThing> of, Group own) => (own.Success ? own : how.Groups["d0"]) is { Success: true } day && of.Where(a => NowOf(a).Day.DayOfWeek.ToString().StartsWith(day.Value[..3], StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } onIt ? onIt : of;
                return On(Of(first1), how.Groups["d1"]) is [var a2] && On(Of(other1), how.Groups["d2"]) is [var b2] ? new Straight(ofTwo, first1, [a2, b2], said, null, null, how.Groups["w"].Success ? how.Groups["w"].Value : null) : null;
            }

            // of several of one name the first that is still to come
            if (ofTwo == "which longer") return Of(first1).FirstOrDefault(a => !a.Task && MinutesFrom(HoursOf(a)) is not null) is { } l1 && Of(other1).FirstOrDefault(a => !a.Task && MinutesFrom(HoursOf(a)) is not null) is { } l2 ? new Straight(ofTwo, first1, [l1, l2], said, null, null, how.Groups["w"].Value) : null;
            return Of(first1) is [var a1, ..] && Of(other1) is [var b1, ..] ? new Straight(ofTwo, first1, [.. new[] { a1, b1 }.OrderBy(x => x.From)], said, null, null, how.Groups["w"].Success ? how.Groups["w"].Value : null) : null;
        }


        if (DxMasked(said, names) is not (var name, var bare)) return null;
        var its = all.Where(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || a.At.Title.Trim().Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        var now = FrameClock();
        bool Over(PaThing a) => a.At.Block is not null && a.At.Date.Date == now.Date && a.At.End.Length > 0 && string.CompareOrdinal(a.At.End, now.ToString("HH:mm", CultureInfo.InvariantCulture)) <= 0;
        if (its.Any(a => !Over(a))) its = its.Where(a => !Over(a)).ToList();
        if (DxLead(bare)) return new Straight("lead", name, AkDaysOf(said) is [var ledDay] && its.Where(a => a.At.Date.Date == ledDay.Date).ToList() is { Count: > 0 } ofLed ? ofLed : its, said, null, null, null);
        foreach (var (what, form) in DxAsks.Concat(DxOrders))
        {
            if (form.Match(bare) is not { Success: true } m) continue;
            // "Move X to 2 pm or 4:30 pm.", "to 5 and 6 Jan": two times, and neither is chosen
            if (what == "either" && !(OnlyAWhen(m.Groups["a"].Value) && OnlyAWhen(m.Groups["b"].Value))) continue;

            DateTime? day = null;
            if (m.Groups["d"] is { Success: true, Length: > 0 } d)
            {
                // 「下礼拜有radio 录音吗？」: what of it is in that week
                if (what == "there" && DxWeek.IsMatch(d.Value.Trim()) && now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7) + (Regex.IsMatch(d.Value, "下|next", Loose) ? 7 : Regex.IsMatch(d.Value, "上|last", Loose) ? -7 : 0)) is var monday9)
                    return its.Where(a => a.At.Date.Date >= monday9 && a.At.Date.Date < monday9.AddDays(7)).ToList() is { Count: > 0 } inWeek ? new Straight("when", name, inWeek, said, null, null, null) : null;
                if (OneDay(d.Value) is not { } on || ContentOf(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(d.Value, now.Date))).Length > 0) return null;
                day = on;
            }

            // 「那到几点？」, of 「周六的讲解」 that was just spoken of, and there is one on Wednesday as well
            if (what is "ends" or "long" or "where" or "n before" && day is null && its.Where(a => !a.Task).Select(a => a.At.Date.Date).Distinct().Count() > 1 && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1
                && AkDaysOf(_talkSoFar[^1].Answer).Concat(AkDaysOf(_talkSoFar[^1].Said)).Select(d => d.Date).ToHashSet() is { Count: > 0 } toldOn && its.Where(a => !a.Task && toldOn.Contains(NowOf(a).Day)).ToList() is { Count: 1 } spokenOf) its = spokenOf;
            if (what == "n before")
                return its.Where(a => !a.Task && NowOf(a).Start.Length > 0).Take(1).ToList() is { Count: 1 } ofIt && (SaidLength(m.Groups["n"].Value) ?? MinutesSaid(m.Groups["n"].Value)) is { } ahead && ahead > TimeSpan.Zero ? new Straight(what, name, ofIt, said, day, null, ((int)ahead.TotalMinutes).ToString(CultureInfo.InvariantCulture)) : null;
            if (what is "ends" or "long" or "where" or "until" or "there" or "when" or "who")
            {
                if (m.Groups["due"].Success && its.Any(a => a.Task)) its = its.Where(a => a.Task).ToList();
                if (what is "ends" or "long") its = its.Where(a => !a.Task).ToList();
                if (its.Count == 0 || what == "until" && its[0].At.Date.Date == DateTime.MaxValue.Date) return null;
                if (what == "long" && (its.Count > 1 && its.Select(HoursOf).Distinct().Count() > 1 && day is null || MinutesFrom(HoursOf(its[0])) is null)) return null;
                return new Straight(what, name, its, said, day, null, null);
            }

            if (what is "done?") return its.Where(a => a.At.Task is not null).ToList() is { Count: > 0 } tasks1 ? new Straight(what, name, tasks1, said, null, null, null) : null;
            if (what is "no due") return its.Where(a => a.At.Task is not null).ToList() is [var dated9] ? new Straight(what, name, [dated9], said, null, null, null) : null;   // Around.cs
            if (what is "all day" && its.Where(a => a.At.ProposalId is not null && !a.Task && (day is null || a.At.Date.Date == day.Value.Date)).ToList() is not [_]) return null;
            if (what is "all day") return new Straight(what, name, its.Where(a => a.At.ProposalId is not null && !a.Task && (day is null || a.At.Date.Date == day.Value.Date)).ToList(), said, day, null, null);
            if (what is "repeat") return its.Count > 0 ? new Straight(what, name, its, said, null, null, m.Groups["t"].Value.Trim()) : null;
            if (what is "delete" && _arTimed == _sentenceFrom && _arTimed > 0 && its.Any(a => a.At.Block is not null)) its = [.. its.Where(a => a.At.Block is not null)];   // Around.cs
            if (what is "delete") return its.Count > 0 && (its.All(a => a.At.Task is not null) || its.All(a => a.At.Block is not null) && its.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1) ? new Straight(what, name, its, said, null, null, null) : null;
            if (what is "keep") return new Straight(what, name, its, said, day, null, null);
            if (what is "note" or "rename") return new Straight(what, name, its, said, day, null, m.Groups["t"].Value.Trim());
            // a change is of one thing: with several of that name, the day says which
            // a task that waits is changed as an entry is, when it is the only one called so: 「把交房租提醒改到早上九点」 changed 「交房租」 by the older ways (12-28)
            var one = its.Where(a => what == "to when" || !a.Task || NwReader && what is "move" && its.Count == 1 && (a is { Waits: true, At.ProposalId: not null } || a.At.Task is not null && a.Name.Length > 1 && char.IsAsciiDigit(a.Name[^1]))).ToList();   // "Lab report 3 to 12:00pm" was read as from three to twelve
            if (day is { } its1) one = one.Where(a => a.At.Date.Date == its1.Date).ToList();
            if (one.Count > 1 && _seIds.TryGetValue(SeKey(said), out var ofSet9) && one.Where(a => ofSet9 == "entry" || SeOfEntry(ofSet9) ? a.At.ProposalId is null : a.At.ProposalId == ofSet9).ToList() is [var meant9]) one = [meant9];   // Series.cs
            if (one.Count > 1 && day is null)
            {
                // "end an hr earlier too", right after tomorrow's was moved; "manager ask me stay until 10 tonight": of two of that name the one that was just changed, else the one of the day that was said
                var changed9 = one.Where(a => a.At.Block is { } b && (NowOf(a) is var (d9, s9, e9) && (d9 != a.At.Date.Date || s9 != a.At.Start || e9 != a.At.End) || _lastAtOnce is { } last9 && _turnNo - last9.Turn <= 2 && Gate.Get(last9.Id)?.Changes is [var c9, ..] && IdOf(c9.Payload) == b.Id)).ToList();
                // "but start at 3 this time", behind one more of a thing that is there already: the one that was just put down
                if (changed9.Count == 0 && NwReader && one.Where(a => a.Waits && a.At.Block is null && a.At.Task is null && _madeAll.Any(x => _turnNo - x.Turn <= 2 && x.Day.ToDateTime(TimeOnly.MinValue).Date == a.At.Date.Date && BareName(x.Title).Equals(a.Name, StringComparison.OrdinalIgnoreCase))).ToList() is [var fresh9]) one = [fresh9];
                else if (changed9.Count == 1) one = changed9;
                else if (what is not ("move" or "to when") && AkDaysOf(_meant?.Typed ?? said) is { Count: > 0 } saidOn && one.Where(a => saidOn.Any(x => x.Date == a.At.Date.Date)).ToList() is { Count: 1 } ofDay9) one = ofDay9;
            }

            if (one.Count != 1) return null;
            if (what == "either") return new Straight(what, name, one, said, day, null, m.Groups["a"].Value.Trim() + "\u0001" + m.Groups["b"].Value.Trim());
            if (what == "move")
            {
                // the whole name stands in the sentence, and the rest of it is the new day and hour: carried out as it stands. Read once more by the older ways, 「把主持彩排改到上午十点」 changed
                // 「正式的彩排」, and a name that holds a day or a number (「访谈二号受访者」) gave its 二号 for the day (12-27)
                if (ToWhat(m.Groups["h"].Value.Trim(), said) is not { } to) return null;
                // 「啊元旦人家放假，那下个周一」 of a thing that stands on Monday the 28th: the Monday behind the day that was just spoken of
                if (to.Date is { } nextOne && to.Start is null && to.TimeWords is null && NowOf(one[0]).Day == nextOne.Date && Regex.IsMatch(m.Groups["h"].Value, @"下个?(?:周|星期|礼拜)|\bnext\b", Loose)
                    && _talkSoFar.Count > 0 && AkDaysOf(_talkSoFar[^1].Answer).Any(x => x > nextOne.Date && x < nextOne.Date.AddDays(7)))
                    to = to with { Date = nextOne.Date.AddDays(7), DateWords = DayText(nextOne.Date.AddDays(7), !said.Any(SearchTerms.IsCjk)) };
                // 「还是一点二十」 of a change to Saturday at 13:20 that waits: a clock without its half is the one it has
                var openHalf = !Regex.IsMatch(m.Groups["h"].Value, @"\d\s*[ap]\.?m\b|上午|下午|早|晚|中午|凌晨|\b(?:morning|afternoon|evening|night)\b|(?<!\d)(?:0\d|1[3-9]|2[0-3]):\d{2}", Loose);
                // it stands there already, on that day and at that hour ("friday as in new years day" of a card on Friday the first, "and begin at the usual time"): its line is told and
                // nothing is written. Read once more by the older ways, the second of these wrote a change that was only waiting to be confirmed (12-27)
                if (NowOf(one[0]) is var (dayNow, fromNow, untilNow) && (to.Date is null || to.Date.Value.Date == dayNow) && (to.Start is null || to.Start == fromNow || openHalf && SameClock(to.Start, fromNow)) && (to.End is null || to.EndAssumed || to.End == untilNow || openHalf && SameClock(to.End, untilNow))
                    && (to.Date is not null || to.Start is not null) && (to.TimeWords is null) == (to.Start is null)
                    // "wednesday right ok yeah do it", of a change to Wednesday that waits: now it is wanted
                    && !((dayNow != one[0].At.Date.Date || fromNow != one[0].At.Start) && _meant is { Orders: true, Typed: { } agreed } && (DxDoIt.IsMatch(agreed) || ChangeAsked.IsMatch(agreed) || LeanChanges.IsMatch(agreed) || DxDecides.IsMatch(agreed) && (HourSaid.IsMatch(agreed) || BareHourIn(agreed) is not null || SaysDay(agreed)))))   // "book it then, move my service there" (12-27)
                    return new Straight("when", name, one, said, day, null, null);
                return new Straight(what, name, one, said, day, null, m.Groups["h"].Value.Trim()) { Change = to };
            }

            if (what == "to when") return new Straight(what, name, one, said, day, null, null);
            if (what == "place") return new Straight(what, name, one, said, day, null, m.Groups["t"].Value.Trim());
            var ends = what == "end" ? new NewEnd(0, name, null, null, m.Groups["h"].Value.Trim(), m.Groups["h"].Value.Trim()) : what == "longer" ? (SaidLength(m.Groups["n"].Value) ?? MinutesSaid(m.Groups["n"].Value)) is { } more && more > TimeSpan.Zero ? new NewEnd(0, name, m.Groups["less"].Success ? -more : more, null, null, m.Groups["n"].Value) : null : SaidLength(m.Groups["n"].Value) is { } all1 || (MinutesSaid(m.Groups["n"].Value) is { } all2 && (all1 = all2) > TimeSpan.Zero) ? new NewEnd(0, name, null, all1, null, m.Groups["n"].Value) : null;

            if (ends is null || HoursOf(one[0]) is not ({ Length: > 0 } from, var until) || EndNow(ends, from, until) is null) return null;
            return new Straight(what, name, one, said, day, ends, null);
        }

        return null;
    }

    private bool OnlyAWhen(string words) => words.Trim() is { Length: > 0 } w && (AkOnlyWhen(w) || AkOnlyWhen("at " + w)) && (SaysDay(w) || HourSaid.IsMatch(w) || HourSaid.IsMatch("at " + w) || BareHourIn(w) is not null || Regex.IsMatch(w, @"^\d{1,2}(?:st|nd|rd|th)?(?:\s|$)", Loose));

    private static readonly Regex DxWeek = new(@"^(?:下|这|本|上)?(?:一?个)?(?:周|星期|礼拜)$|^(?:next|this)\s+week$", Loose);

    /// <summary>"so pick him up at 8", 「那就八点接」, of a change to eight that waits: decided. "still at 8" and 「还是一点二十」 only say how it stands.</summary>
    private static readonly Regex DxDecides = new(@"^\W*(?:so|ok(?:ay)?|then|well|alright|fine)\b(?!.*(?:\b(?:still|same|usual|huh|as\s+before)\b|\?))|^\W*(?:那就?|就|好|行)(?!.*(?:还是|照旧|一样|不变|照常|吗|么|呢|[？?]))|^(?!.*(?:还是|不变|吗|么|呢|[？?])).{2,30}(?:行|可以|没问题|定了|就这样?|就那天)[\s，,。.!！]*(?:就这样?|定了)?\W*$", Loose);

    private static readonly Regex DxDoIt = new(@"\b(?:do\s+(?:it|that)|go\s+ahead|yes|yeah|yep|yup|sure|ok(?:ay)?|confirm(?:ed)?|please|pls)\b|就这么|就这样|确认|改吧|^[行好对]|可以|没错", Loose);

    /// <summary>"to Thursday at 5", 「五点」: the new day and hour, as the sentence says them; null when anything else is in it.</summary>
    private PendingRevision? ToWhat(string words, string said)
    {
        var today = FrameClock().Date;
        if (Regex.IsMatch(words, @"^\d{1,2}(?:[.:]\d{2})?$")) words = "at " + words.Replace('.', ':');   // "Move X to 2.", "to 10.30"
        var spelled = IntentFrame.WithMonth(RelativeDates.SpelledOut(words, today), today);
        var days = ImageEvents.DatesIn(spelled, today);
        var time = ImageEvents.TimeOf(spelled);
        var hour = time?.Text ?? BareHourIn(words) ?? (Regex.IsMatch(words, @"^\d{1,2}$") ? "at " + words : null);
        if (days.Count > 1 || days.Count == 0 && hour is null || ContentOf(Regex.Replace(IntentFrame.WithoutDatesAndTimes(HourSaid.Replace(spelled, " ")), @"\b(?:at|on|from|by|around|about|to|till?|until)\b|[到至]", " ", Loose)).Length > 0) return null;
        return new PendingRevision(said, days.Count == 1 ? days[0].Date : null, days.Count == 1 ? days[0].Text : null, time?.Start, time?.End, time?.EndAssumed ?? false, hour);
    }

    /// <summary>The day and the hours a thing has now; those of its change, when one waits for it.</summary>
    private (DateTime Day, string Start, string End) NowOf(PaThing a) =>
        a.At.Block is { } b && Gate.Pending().FirstOrDefault(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate } c] && IdOf(c.Payload) == b.Id)?.Changes[0].Payload is { } w && Field(w, "start") is { Length: > 0 } s && Field(w, "end") is { Length: > 0 } e
            && DateTime.TryParse(Field(w, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? (day.Date, s, e) : (a.At.Date.Date, a.At.Start, a.At.End);

    private (string Start, string End) HoursOf(PaThing a) => (NowOf(a).Start, NowOf(a).End);

    private static int? MinutesFrom((string Start, string End) hours) =>
        TimeOnly.TryParse(hours.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) && TimeOnly.TryParse(hours.End, CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) && to > from ? (int)(to.ToTimeSpan() - from.ToTimeSpan()).TotalMinutes : null;

    private async Task<ChatReply?> DoStraightAsync(Straight s, CancellationToken ct)
    {
        // the words that are carried out here, for the checks of what is written at once (SaidInFull.cs). The rules set them for their own turn; this one comes in front of the rules, and
        // until 12-27 the checks found no words and let every change through that was made here
        var typedBefore = _typed;
        _typed = s.Said;
        try { return await DoStraightNowAsync(s, ct).ConfigureAwait(false); }
        finally { _typed = typedBefore; }
    }

    private async Task<ChatReply?> DoStraightNowAsync(Straight s, CancellationToken ct)
    {
        NoteMeant($"told from the thing itself: {s.What} | {s.Name}");
        var today = FrameClock().Date;
        // the lines once more: they are written in the language of the answer, and that is known only now
        var fresh = await PaAllAsync(ct).ConfigureAwait(false);
        if (NwReader) fresh.AddRange(ArUndated());
        s = s with { Its = s.Its.Select(i => fresh.FirstOrDefault(a => a.At.ProposalId == i.At.ProposalId && a.At.Block?.Id == i.At.Block?.Id && a.At.Task?.Id == i.At.Task?.Id && a.At.Date == i.At.Date) ?? i).ToList() };
        switch (s.What)
        {
            case "to do": return await PaToDoAsync(s.Said, ct).ConfigureAwait(false);
            case "overdue":
                var past = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => a.At.Task is not null && a.At.Date.Date < today).OrderBy(a => a.At.Date).Select(a => a.Line).Distinct().ToList();
                _dayListed = past;
                return Program(s.Said, Listed(s.Said, FrameMessages.T436(past), past), "frame-ask");
            case "who":
                var ofWho = (OnDay() is { Count: > 0 } thatDay9 ? thatDay9 : s.Its)[0];
                _whoOf = (ofWho.Name, _turnNo);
                return Program(s.Said, Listed(s.Said, FrameMessages.T283(ofWho.Line), [ofWho.Line]), "frame-ask");
            case "either": return s.Text!.Split('\u0001') is [var or1, var or2] ? await ChoiceOfTimesAsync(s.Name, or1, or2, !s.Said.Any(SearchTerms.IsCjk), ct).ConfigureAwait(false) : null;
            case "first":
                var inOrder = s.Its.OrderBy(a => NowOf(a).Day).ThenBy(a => NowOf(a).Start.Length == 0 && !a.Task ? "00:00" : NowOf(a).Start, StringComparer.Ordinal).ToList();
                _twoTold = (inOrder[0].Line, inOrder[1].Line, _turnNo);
                return Program(s.Said, Listed(s.Said, FrameMessages.T425(inOrder[0].Name, inOrder[1].Name, NowOf(inOrder[0]).Day == NowOf(inOrder[1]).Day && NowOf(inOrder[0]).Start == NowOf(inOrder[1]).Start) + "\n" + string.Join("\n", inOrder.Select(a => "- " + a.Line)), inOrder.Select(a => a.Line).ToList()), "frame-ask");
            case "days": return await QdDaysAsync(s.Days!, s.Said, ct).ConfigureAwait(false);
            case "same day":
                var (day8, day9) = (NowOf(s.Its[0]).Day, NowOf(s.Its[1]).Day);
                var lines8 = s.Its.Select(a => a.Line).ToList();
                _twoTold = (lines8[0], lines8[1], _turnNo);
                return Program(s.Said, Listed(s.Said, FrameMessages.T426(s.Its[0].Name, s.Its[1].Name, day8 == day9) + "\n" + string.Join("\n", lines8.Select(l => "- " + l)), lines8), "frame-ask");
            case "which longer":
                if (s.Its.Any(a => a.Task) || MinutesFrom(HoursOf(s.Its[0])) is not { } long0 || MinutesFrom(HoursOf(s.Its[1])) is not { } long1) return null;
                var (longer9, other9) = long0 >= long1 ? (s.Its[0], s.Its[1]) : (s.Its[1], s.Its[0]);
                var lines9 = new[] { longer9.Line, other9.Line };
                _twoTold = (lines9[0], lines9[1], _turnNo);
                return Program(s.Said, Listed(s.Said, FrameMessages.T424(longer9.Name, Math.Max(long0, long1), other9.Name, Math.Min(long0, long1), Regex.IsMatch(s.Text ?? string.Empty, "short|短", Loose)) + "\n" + string.Join("\n", lines9.Select(l => "- " + l)), lines9), "frame-ask");
            case "n before":
                if (!TimeOnly.TryParse(NowOf(s.Its[0]).Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var starts9)) return null;
                return Program(s.Said, Listed(s.Said, FrameMessages.T427(NowOf(s.Its[0]).Day.Add(starts9.ToTimeSpan()).AddMinutes(-int.Parse(s.Text!, CultureInfo.InvariantCulture)), int.Parse(s.Text!, CultureInfo.InvariantCulture), s.Name) + "\n" + FrameMessages.T88Line(s.Its[0].Line), [s.Its[0].Line]), "frame-ask");
            case "between":
                var (early, late) = (s.Its[0], s.Its[1]);
                // right behind a change that was only shown, the new day and hour count
                if (string.CompareOrdinal($"{NowOf(late).Day:yyyyMMdd}{NowOf(late).Start}", $"{NowOf(early).Day:yyyyMMdd}{NowOf(early).Start}") < 0) (early, late) = (late, early);
                string LineOf(PaThing a) => NowOf(a) is var (d1, s1, e1) && (d1 != a.At.Date.Date || s1 != a.At.Start) ? FrameMessages.DayLine(d1, s1, e1, a.At.Title) : a.Line;
                if (NowOf(early).Day != NowOf(late).Day) return Program(s.Said, Listed(s.Said, FrameMessages.T274Apart((int)(NowOf(late).Day - NowOf(early).Day).TotalDays, [LineOf(early), LineOf(late)]), [LineOf(early), LineOf(late)]), "frame-ask");
                if (early.Task || late.Task || !TimeOnly.TryParse(HoursOf(early).End is { Length: > 0 } e0 ? e0 : HoursOf(early).Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var over) || !TimeOnly.TryParse(HoursOf(late).Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var starts)) return null;
                _twoTold = (early.Line, late.Line, _turnNo);
                return Program(s.Said, Listed(s.Said, FrameMessages.T385(early.Name, over, late.Name, starts, (int)(starts.ToTimeSpan() - over.ToTimeSpan()).TotalMinutes, NowOf(early).Day), [LineOf(early), LineOf(late)]), "frame-ask");
            case "clash" or "later" or "order":
                var (one, two) = (s.Its[0], s.Its[1]);
                if (one.Task || two.Task) return null;
                var ((day1, from1, until1), (day2, from2, until2)) = (NowOf(one), NowOf(two));
                if (!TimeOnly.TryParse(from1, CultureInfo.InvariantCulture, DateTimeStyles.None, out var a) || !TimeOnly.TryParse(until1.Length > 0 ? until1 : from1, CultureInfo.InvariantCulture, DateTimeStyles.None, out var aEnds)
                    || !TimeOnly.TryParse(from2, CultureInfo.InvariantCulture, DateTimeStyles.None, out var b) || !TimeOnly.TryParse(until2.Length > 0 ? until2 : from2, CultureInfo.InvariantCulture, DateTimeStyles.None, out var bEnds)) return null;
                // an hour without an end is a moment: two of them at the same minute are at the same time
                if (aEnds <= a) aEnds = a.AddMinutes(1);
                if (bEnds <= b) bEnds = b.AddMinutes(1);
                var both = (day1 != day2 ? day1 < day2 : a <= b) ? new[] { one, two } : [two, one];
                string head;
                if (s.What == "clash")
                {
                    // whether they overlap, and how much time is between them on one day (Asks.cs, T413)
                    var overlap = day1 == day2 && a < bEnds && b < aEnds;
                    int? between = overlap || day1 != day2 ? null : (int)Math.Max(0, (a <= b ? b.ToTimeSpan() - aEnds.ToTimeSpan() : a.ToTimeSpan() - bEnds.ToTimeSpan()).TotalMinutes);
                    var lines3 = both.Select(x => x.Line).ToList();
                    _twoTold = (lines3[0], lines3[1], _turnNo);
                    return Program(s.Said, Listed(s.Said, FrameMessages.T413(overlap, lines3, between), lines3), "frame-ask");
                }

                if (s.What == "later")
                {
                    var later = Regex.IsMatch(s.Text ?? string.Empty, "later|last|latest|晚|后", Loose);
                    var whichEnds = day1 != day2 ? day1.CompareTo(day2) : aEnds.CompareTo(bEnds);
                    if (later && day1 == day2 && whichEnds != 0 && until1.Length > 0 && until2.Length > 0)
                    {
                        var lines4 = both.Select(x => x.Line).ToList();
                        _twoTold = (lines4[0], lines4[1], _turnNo);
                        return Program(s.Said, Listed(s.Said, whichEnds > 0 ? FrameMessages.T414(one.Name, until1, two.Name, until2, lines4) : FrameMessages.T414(two.Name, until2, one.Name, until1, lines4), lines4), "frame-ask");
                    }

                    head = whichEnds == 0 ? FrameMessages.T417Same() : FrameMessages.T417((whichEnds > 0 == later ? one : two).Name, later);
                }
                else
                {
                    // the one that was named first is s.Its[0]
                    var isBefore = ReferenceEquals(one, both[0]) && !(day1 == day2 && a == b);
                    head = isBefore == Regex.IsMatch(s.Text ?? string.Empty, "before", Loose) ? PromptLanguage.A("是的。", "Yes. ", "Ya. ") : PromptLanguage.A("不是。", "No. ", "Tidak. ");
                }

                // their own lines, with what waits for them under To confirm: the yes or no is of the hours they will have
                var lines2 = both.Select(x => x.Line).ToList();
                _twoTold = (lines2[0], lines2[1], _turnNo);
                return Program(s.Said, Listed(s.Said, head + FrameMessages.T211() + "\n" + string.Join("\n", lines2.Select(l => "- " + l)), lines2), "frame-ask");
            case "done?":
                var its1 = s.Its.Take(MostFound).Select(a => a.Line + (a.At.Task is { } t1 && DoneWaits(t1) ? FrameMessages.T274DoneWaits() : string.Empty)).ToList();
                return Program(s.Said, Listed(s.Said, FrameMessages.T389(string.Join("\n- ", its1)), its1), "frame-ask");
            case "repeat": return Program(s.Said, Listed(s.Said, FrameMessages.T410(s.Text!, s.Its[0].Line), [s.Its[0].Line]), "frame-ask");
            case "move":
                // 「改到早上几点？」 was asked of this very thing: the hour that comes now is of that half of the day, and on the day that was said with it (12-27: 「帮我记五点半」 went to 17:30)
                if (s.Text is { Length: > 0 } toWords && _changeWhen is { } open1 && (open1.Half is not null || open1.With is not null) && _turnNo - _changeWhenAt <= 2 && open1.Target.Title.Trim().Equals(s.Its[0].At.Title.Trim(), StringComparison.OrdinalIgnoreCase)
                    && (!IntentFrame.SaysHalfOfDay(toWords) ? toWords : _meant is { Typed: { } raw9 } && !IntentFrame.SaysHalfOfDay(raw9) && !SaysDay(raw9) && (HourAlone.IsMatch(raw9) || BareHourIn(raw9) is not null) ? raw9 : null) is { } toNow && await ChangeWhenAsync(open1, toNow, ct).ConfigureAwait(false) is { } answered) return Program(s.Said, answered, "frame-change");
                return Program(s.Said, await ChangeTargetAsync(s.Its[0].At, s.Change!, s.Name, s.Said, ct).ConfigureAwait(false), "frame-change");
            case "lead": return await LeadAskedAsync(s.Said, ct).ConfigureAwait(false);
            // the student deletes an entry on the Calendar page; which one is meant is told
            case "delete" when s.Its[0].At.Block is not null:
                return await DeleteAskedAsync(new IntentFrameValue("cancel", "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty) with { TitleText = s.Name }, s.Said, null, ct).ConfigureAwait(false) is { } listed9 ? Program(s.Said, listed9, "frame-cancel") : null;
            case "delete": return Program(s.Said, AsListed(s.Said, FrameReply(FrameMessages.DeleteTask([.. s.Its.Select(a => a.At.Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)]))), "frame-cancel");
            case "note":
                var english = !Regex.IsMatch(s.Said.Replace(s.Name, string.Empty, StringComparison.OrdinalIgnoreCase), "备注");
                return await NoteAskedAsync(english ? $"take a note: {s.Name}: {s.Text}" : $"记一条笔记：{s.Name}：{s.Text}", ct, surely: NwReader).ConfigureAwait(false);
            // 「把Night market with roommates的名字改成看电影」 was asked for a new day or hour (12-27)
            case "rename": return await RenameAsync(s.Said.Any(SearchTerms.IsCjk) && !Regex.IsMatch(s.Said, @"^\s*rename\s", RegexOptions.IgnoreCase) ? $"把{s.Name}改名叫{s.Text}" : $"rename {s.Name} to {s.Text}", Regex.IsMatch(s.Said, @"^\s*rename\s", RegexOptions.IgnoreCase), ct).ConfigureAwait(false) is { } renamed ? Program(s.Said, renamed, "frame-change") : null;
            case "to when": return Program(s.Said, AskWhen(s.Its[0].At), "frame-change");
            case "no due": return await ArNoDueAsync(s.Its[0].At.Task!, s.Said, ct).ConfigureAwait(false) is { } without ? Program(s.Said, without, "frame-change") : null;
            case "all day": return s.Its[0].At.ProposalId is { } wholeId && Gate.Get(wholeId) is { Status: Contracts.ProposalStatus.Pending, Changes: [{ Target: PlannerTools.TargetScheduleAdd }] } whole9
                ? Program(s.Said, Revise(wholeId, whole9, s.Its[0].At.Date.Date, null, null, false, WordsOf(whole9.Payload) ?? s.Said, _meant?.Typed ?? s.Said, Field(whole9.Payload, "title"), null), "frame-change") : null;
            case "keep": return Program(s.Said, Listed(s.Said, FrameMessages.T224(OnDay().Take(MostFound).Select(a => a.Line).ToList()), OnDay().Take(MostFound).Select(a => a.Line).ToList()), "frame-ask");
            // "end also later 1 hour", right behind the whole of it an hour later: the end went along, and it is so already (it was counted twice and written, 12-27)
            case "longer" when s.Ends is { By: { } by } && _meant is { Typed: { Length: > 0 } alsoSaid } && ChEndsToo.IsMatch(alsoSaid) && (EndWentAlong(s.Its[0].At.Title, by, _lastAtOnce?.Title, _lastAtOnce?.Was, _lastAtOnce?.Now, _lastAtOnce?.Turn) || EndWentAlong(s.Its[0].At.Title, by, _cardShown?.Title, _cardShown?.Was, _cardShown?.Now, _cardShown?.Turn)):
                var (dayNow, startNow, endNow) = NowOf(s.Its[0]);
                return Program(s.Said, FrameReply(dayNow != s.Its[0].At.Date.Date || startNow != s.Its[0].At.Start || endNow != s.Its[0].At.End ? FrameMessages.T249(s.Its[0].At.Title, FrameMessages.When(dayNow, startNow, endNow, false)) : FrameMessages.T54(s.Its[0].At.Title, FrameMessages.When(dayNow, startNow, endNow, false))), "frame-change");
            case "end" or "length" or "longer" or "place":
                // "still an hour", of a change that was only shown: it is so already, and it goes on waiting
                if (s.Ends is { } ends && NowOf(s.Its[0]) is var (day0, from0, until0) && (day0 != s.Its[0].At.Date.Date || from0 != s.Its[0].At.Start || until0 != s.Its[0].At.End) && EndNow(ends, from0, until0) is (var same, _) && same == until0)
                    return Program(s.Said, FrameReply(FrameMessages.T249(s.Its[0].At.Title, FrameMessages.When(day0, from0, until0, false))), "frame-change");
                var change = new PendingRevision(s.Said, null, null, null, null, false, null, Place: s.What == "place" ? s.Text : null) { Ends = s.Ends };
                return Program(s.Said, await ChangeTargetAsync(s.Its[0].At, change, s.Name, s.Said, ct).ConfigureAwait(false), "frame-change");
        }

        var its = OnDay();
        var notOn = s.Day is { } on && its.Count == 0 ? on : (DateTime?)null;
        if (its.Count == 0) its = s.Its;
        var lines = its.Take(MostFound).Select(a => a.Line).ToList();
        if (CurrentFrame is { } idle) idle.Idle++;
        string answer;
        if (s.What == "until")
        {
            lines = [lines[0]];
            answer = DayMessages.T172((its[0].At.Date.Date - today).Days, lines[0]);
            if (its[0].At.Date.Date == today && (int)Math.Round((its[0].From - FrameClock()).TotalMinutes) is > 0 and var minutes) answer += FrameMessages.T381(minutes);
        }
        else if (s.What == "long") (lines, answer) = ([lines[0]], (notOn is { } other ? DayMessages.T242(other) : string.Empty) + FrameMessages.T267(MinutesFrom(HoursOf(its[0])) ?? 0, lines[0]));
        else
        {
            answer = (notOn is { } day ? DayMessages.T242(day) : string.Empty) + (its.Count == 1 ? FrameMessages.T88Line(lines[0]) : DayMessages.T171(its.Count, MostFound) + "\n" + string.Join("\n", lines.Select(l => "- " + l)));
            if (s.What == "where" && !lines.Any(l => l.Contains("地点：", StringComparison.Ordinal) || l.Contains("place:", StringComparison.Ordinal) || l.Contains(" @ ", StringComparison.Ordinal))) answer += (lines.Count > 1 ? "\n" : PromptLanguage.A("", " ")) + DayMessages.T179(lines.Count);
        }

        _dayListed = lines;
        Remember(s.Said, answer, true, unsent: true);
        return Program(s.Said, FrameReply(answer, its is [{ At.Block: not null }] ? [new ChatAction(FrameMessages.OpenThisDay(), CalendarDayAction + its[0].At.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))] : null), "frame-ask");

        List<PaThing> OnDay() => s.Day is { } d ? s.Its.Where(a => a.At.Date.Date == d.Date).ToList() is { Count: > 0 } there ? there : s.What == "keep" ? s.Its : [] : s.Its;
    }
    private bool EndWentAlong(string title, TimeSpan by, string? moved, string? was, string? now, int? turn) => moved is not null && was is not null && now is not null && turn is { } at && _turnNo - at <= 2 && moved.Equals(title, StringComparison.OrdinalIgnoreCase)
        && SaidInFull.Minutes(was) is [var s0, var e0, ..] && SaidInFull.Minutes(now) is [var s1, var e1, ..] && s1 - s0 == (int)by.TotalMinutes && e1 - e0 == s1 - s0;
}

public static partial class FrameMessages
{
    /// <summary>12-27: of two things that are named, the one that ends later, or first.</summary>
    /// <summary>The tasks whose last day is over and that are not ticked off.</summary>
    public static string T436(IReadOnlyList<string> lines) => lines.Count == 0
        ? PromptLanguage.A("没有过期的任务：没做完的那些，截止日都还没过。", "No task is overdue: none of the open ones is past its date.", "Tiada tugas yang lewat: tarikh akhir tugas yang belum siap masih belum berlalu.")
        : PromptLanguage.A($"过了截止日还没勾完成的有 {lines.Count} 个：", $"Past the date and not ticked off yet ({lines.Count}):", $"Sudah lepas tarikhnya dan belum ditanda siap ({lines.Count}):") + "\n" + string.Join("\n", lines.Select(l => "- " + l));

    public static string T417(string name, bool later) => PromptLanguage.A($"「{name}」{(later ? "结束得晚" : "先结束")}。", $"\"{name}\" ends {(later ? "later" : "first")}. ", $"\"{name}\" tamat {(later ? "lebih lewat" : "dahulu")}. ");

    public static string T417Same() => PromptLanguage.A("两个同时结束。", "They end at the same time. ", "Kedua-duanya tamat pada masa yang sama. ");

    /// <summary>12-27: monthly, daily and the like: what is there, and that it does not repeat.</summary>
    public static string T410(string how, string line)
    {
        var zh = Regex.IsMatch(how, "天|日|daily|day", RegexOptions.IgnoreCase) ? "每天" : Regex.IsMatch(how, "年|year", RegexOptions.IgnoreCase) ? "每年" : Regex.IsMatch(how, "周|week", RegexOptions.IgnoreCase) ? "每两周" : "每月";
        var (en, ms) = zh switch { "每天" => ("Daily", "harian"), "每年" => ("Yearly", "tahunan"), "每两周" => ("Fortnightly", "dua mingguan"), _ => ("Monthly", "bulanan") };
        return PromptLanguage.A($"{zh}重复现在还做不了，现在只有这一次：{line}。下一次到时候再说一声。", $"{en} repeats are not possible yet. There is only this one: {line}. Say so again for the next one.", $"Pengulangan {ms} belum boleh dibuat. Hanya ada yang ini: {line}. Beritahu saya sekali lagi untuk yang seterusnya.");
    }
}
