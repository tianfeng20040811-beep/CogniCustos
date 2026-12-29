using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 「小组会的时间」, 「实验报告的截止日期是哪天」, "what's the venue for the group meeting" (12-25): of 40 such questions 25 went to a model, because only 「小组会是什么时候」 and "when is the
/// group meeting" were read. What the calendar holds is told by the program, so the thing asked for is put in the words that it reads.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string AoLeadZh = @"^\s*(?:(?:那么?|请问|对了|帮我|请|麻烦|告诉我|跟我说(?:一下)?|说一?下|看一?下|查一?下|我想(?:知道|问|看)(?:一下)?|你?知道|给我(?:看看)?)[，,\s]*)*",
        AoLeadEn = @"^\W*(?:(?:so|and|ok(?:ay)?|hey|please|btw|then)[,\s]+)*(?:(?:can|could)\s+you\s+(?:please\s+)?)?",
        AoAskZh = @"(?:什么时候|什么时间|什么|啥时候|啥|哪[一几]?天|哪里|哪儿|哪|几点(?:到几点)?|几月几[号日]|几[号日]|周几|星期几|多少)?(?:来着|呢|啊|呀|吗|吧)*\s*[?？。.]*\s*$";

    private static readonly Regex
        AoZh = new(AoLeadZh + @"(?:[我咱]们?的?)?(?<t>(?:(?!什么|几点|几[号日]|哪[天里儿]|多[长久少])[^，,。；;：:？?\n]){2,20}?)\s*的?\s*(?:具体|详细|准确|确切)?的?\s*(?:(?<both>(?:时间|日期)(?:和|跟|、|与|及)(?:地点|位置|地方|教室)|(?:地点|位置|地方|教室)(?:和|跟|、|与|及)(?:时间|日期))|(?<due>截止(?:日期|时间|日)?|死线|最后期限|(?:deadline|ddl|due\s*date))"
            + @"|(?<both>地点|位置|地址|地方|教室|考场)|(?<when>详情|细节|具体信息|信息|安排|时间|日期))\s*(?:都)?(?:是|定?在)?\s*" + AoAskZh, Loose),
        // 「我和牙医约的是几点」
        AoMetZh = new(AoLeadZh + @"(?:[我咱]们?)?(?:和|跟|与)(?<t>[^，,。；;：:？?\n]{1,12}?)(?:约|说|定)(?:好|了|定)*的?(?:那个|时间|日子)?(?:是|在)?\s*(?=什么时候|几|哪|周几|星期几)" + AoAskZh, Loose),
        // 「小组会是周一还是周二」, "is the group meeting on Monday or Tuesday"
        AoEitherZh = new(AoLeadZh + @"(?:[我咱]们?的?)?(?<t>[^，,。；;：:？?\n]{2,20}?)(?:到底|究竟)?(?:是|在|定在|约的是)\s*(?<a>[^，,。；;：:？?\n是在]{1,10}?)\s*还是\s*(?:是|在)?\s*(?<b>[^，,。；;：:？?\n]{1,10}?)(?:来着|的|呢|啊|呀)*\s*[?？]*\s*$", Loose),
        AoEitherEn = new(@"^\s*(?:(?:so|and|wait|hey|ok(?:ay)?)[,\s]+)*(?:is|are|does)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^,.;:?!\n]{2,50}?)\s+(?:start\s+)?(?:on|at)\s+(?<a>[\w:.]+(?:\s?[ap]m)?)\s+or\s+(?:on\s+|at\s+)?(?<b>[\w:.]+(?:\s?[ap]m)?)\s*\?*\s*$", Loose),
        AoEn = new(AoLeadEn + @"(?:(?:tell|give|show|remind)\s+me\s+(?:of\s+)?|what(?:['’]?s|\s+is|\s+are|\s+was)\s+|(?:do\s+you\s+)?know\s+|check\s+)?(?:again\s+)?(?:the\s+|my\s+|our\s+)?(?:exact\s+|full\s+)?(?:(?<both>(?:time|date|day)s?\s*(?:and|&|/)\s*(?:the\s+)?(?:place|location|venue|room)|(?:place|location|venue|room)\s*(?:and|&|/)\s*(?:the\s+)?(?:time|date|day))"
            + @"|(?<due>deadline|due\s+date|submission\s+date|closing\s+date)|(?<both>location|place|venue|room|address)|(?<when>details?|info(?:rmation)?|(?:date\s+and\s+time|time\s+and\s+date|start(?:ing)?\s+time|time|date|day|hour)))\s+(?:of|for|on|about)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^,.;:?!\n]{2,50}?)(?:\s+(?:please|again|pls))*\s*[?.!]*\s*$", Loose),
        AoEndEn = new(AoLeadEn + @"(?:(?:the|my|our)\s+)?(?<t>[^,.;:?!\n]{2,50}?)\s+(?:(?<due>deadline|due\s+date)|(?<both>location|venue|room|place|address)|(?<when>details?|date|time|start(?:ing)?\s+time))\s*(?:(?:pls|please)\s*)?\?+\s*$", Loose);

    /// <summary>The question about an entry or a task in the words that are read; every other sentence as it is.</summary>
    private async Task<string> AskedOfAsync(string message, CancellationToken ct)
    {
        if (message.Length > 90 || message.Contains('\n')) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        if ((english ? AoEitherEn : AoEitherZh).Match(message) is { Success: true } either && Whens(either.Groups["a"].Value) && Whens(either.Groups["b"].Value) && !ChangesSomething(message)
            && (await AheadAsync(ct).ConfigureAwait(false)).Any(a => SaidWhole(either.Groups["t"].Value, PlannerTools.SplitPlace(a.Title).Title.Trim())))
            return english ? $"when is my {either.Groups["t"].Value.Trim()}" : $"{either.Groups["t"].Value.Trim()}是什么时候";
        var met = !english && AoMetZh.Match(message) is { Success: true } with ? with : null;
        if ((met ?? (english ? AoEn.Match(message) is { Success: true } of ? of : AoEndEn.Match(message) : AoZh.Match(message))) is not { Success: true } m) return message;
        var t = m.Groups["t"].Value.Trim();
        if (t.Length == 0 || SaysDay(t) && english || ChangesSomething(message)) return message;
        // 「图书馆的位置」 is not about 「图书馆讲座」, "the exam" is about "ABC123 Midterm Exam"
        var ahead = (await AheadAsync(ct).ConfigureAwait(false)).Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).ToList();
        if (!ahead.Any(title => SaidWhole(t, title) || (met is not null ? title.Contains(t, StringComparison.OrdinalIgnoreCase) : title.EndsWith(t, StringComparison.OrdinalIgnoreCase)))) return message;
        if (english && ahead.FirstOrDefault(title => SaidWhole(t, title)) is { } its) t = its;   // "the dentist appointment" of the entry "dentist"
        if (met is not null) return $"{t}那个{(Regex.IsMatch(message, "哪里|哪儿|在哪(?!天)") ? "在哪" : "是什么时候")}";
        return m.Groups["due"].Success ? english ? $"when is my {t} due" : $"{t}什么时候截止"
            : m.Groups["both"].Success ? english ? $"where is my {t}" : $"{t}在哪"
            : english ? $"when is my {t}" : $"{t}是什么时候";
    }

    /// <summary>A day or an hour and nothing else.</summary>
    private bool Whens(string words) => ImageEvents.DatesIn(words, FrameClock().Date).Count > 0 || HourSaid.IsMatch(words) || Regex.IsMatch(words, @"^\s*(?:\d{1,2}|(?:早上|上午|中午|下午|晚上|morning|noon|afternoon|evening|night))\s*$", Loose);
}
