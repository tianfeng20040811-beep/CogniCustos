using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25: a second thing said to go the same way ("move the group meeting to Thursday and the lab report too", 「把小组会改到周四，实验报告也一样」) was left out without
/// a word; and everyday ways of saying where a thing that is there goes ("bring the group meeting to Thursday", "set the group meeting for Thursday").
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex SmTooEn = new(@"^(?<lead>(?:(?:please|can\s+you|could\s+you|also|then)\s+)*)(?<v>move|push|shift|change|reschedule|postpone|bump)\s+(?<a>[^,.;]+?)\s+(?<to>(?:to|until|till)\s+[^,.;]+?)\s*(?:,\s*(?:and\s+)?|\s+and\s+)"
            + @"(?:(?:do\s+)?the\s+same\s+(?:for|with|to)\s+(?<b>[^,.;]+?)|(?<b>(?:(?:the|my|our)\s+)?[^,.;]+?)\s+(?<to2>(?:to|until|till)\s+[^,.;]+?)?\s*(?:,?\s*(?:too|as\s+well|also))|(?<b>[^,.;]+?)\s+(?<to2>(?:to|until|till)\s+[^,.;]+?))\s*[.!?]*$", Loose),
        SmTooZh = new(@"^(?<a>[^，,。；;]{2,30}?)(?<to>(?:改|挪|推|移|调|拖|延|推迟|顺延)(?:到|至|成)[^，,。；;]{1,16})[，,、；;]\s*(?<b>[^，,。；;]{2,20}?)(?:也是|也一样|也(?:这样|同样|照样|跟着)(?:改|办)?|同样|同上)[吧。.！!\s]*$", Loose),
        SmPutEn = new(@"^(?<lead>(?:(?:please|can\s+you|could\s+you|let['’]?s|I['’]d\s+like\s+to|I\s+want\s+to|also|then|and)\s+)*)(?:(?:put|set|bring|take|drag|slide|rebook|reset|place|carry)\s+(?<x>(?:the|my|our)\s+[^,.;]+?)|let\s+(?<x>(?:the|my|our)\s+[^,.;]+?)\s+be)\s+(?:to|for|on|at)\s+(?<when>[^,.;]+?)\s*[.!?]*$", Loose),
        SmGoesEn = new(@"^(?:(?:ok(?:ay)?|so|then|well|and)[,\s]+)*(?<x>(?:the|my|our)\s+[^,.;]+?)\s+(?:goes|has\s+to\s+go|should\s+go|can\s+go|is\s+going)\s+(?:to|on)\s+(?<when>[^,.;]+?)\s*[.!]*$", Loose),
        SmWhenLeft = new(@"[\s\p{P}]|\b(?:the|this|next|at|on|in|of|afternoon|morning|evening|night|noon|instead|please|then|now)\b", Loose),
        SmThe = new(@"^(?:the|my|our)\s+", Loose);

    /// <summary>「告诉我小组会改到周四没有」, "let me know if the group meeting is on Thursday", 「帮我看看小组会在哪」, 「小组会是不是周三」: a question about a thing that is there, asked straight.</summary>
    private async Task<string> TellMeIfAsync(string message, CancellationToken ct)
    {
        if (message.Length > 100 || message.Contains('\n')) return message;
        if (SmTellZh.Match(message) is { Success: true } zh) return zh.Groups["s"].Value + "了吗";
        if (SmTellEn.Match(message) is { Success: true } en) return $"{en.Groups["v"].Value} {en.Groups["x"].Value} {en.Groups["r"].Value}?";
        var said = SmLeadZh.Replace(message, string.Empty).Trim();   // the name is 小组会 and not 「告诉我小组」 (12-25)
        if (said.Length < 4 || !SmAsksZh.IsMatch(said) || SaidWhole(said, await NamesThereAsync(ct).ConfigureAwait(false)).Count == 0) return message;
        return SmIsItZh.Match(said) is { Success: true } yes && (SaysDay(yes.Groups["y"].Value) || HourSaid.IsMatch(yes.Groups["y"].Value)) ? $"{yes.Groups["x"].Value}是{yes.Groups["y"].Value}吗？" : said;
    }

    private static readonly Regex SmLeadZh = new(@"^\s*(?:请问?|帮我|麻烦你?|你)*(?:告诉我|跟我说(?:一下|一声)?|看看|看一?下|查一?下|查查|确认一?下)[，,\s]*", Loose),
        SmAsksZh = new("几点|哪一?天|哪儿|哪里|在哪|什么时候|几号|周几|星期几|多久|多长|是不是", Loose),
        SmIsItZh = new(@"^(?<x>[^，,。？?]{2,24}?)是不是(?<y>[^，,。？?]{1,20}?)[？?。.！!\s]*$", Loose);

    private static readonly Regex SmTellZh = new(@"^\s*(?:请|帮我|麻烦你?)*(?:告诉我|跟我说(?:一下|一声)?|看看|看一下|查一下|查查)[，,\s]*(?<s>[^，,。？?]{3,30}?)(?:了没有?|没有|没)[。.？?！!\s]*$", Loose),
        SmTellEn = new(@"^\s*(?:(?:please|can\s+you|could\s+you)\s+)*(?:let\s+me\s+know|tell\s+me|check)\s+(?:if|whether)\s+(?<x>(?:the|my|our)\s+[\w'’ -]+?|\w+)\s+(?<v>is|are|was|has|will)\s+(?<r>[^,.?!]{2,40}?)[.?!\s]*$", Loose);

    private async Task<string> SameTooAsync(string message, CancellationToken ct)
    {
        if (message.Length > 140 || message.Contains('\n') || AsksByForm(AskedPolitely.Replace(message, string.Empty))) return message;
        var zh = message.Any(SearchTerms.IsCjk);
        if (!zh && !SmTooEn.IsMatch(message) && !SmPutEn.IsMatch(message) && !SmGoesEn.IsMatch(message) || zh && !SmTooZh.IsMatch(message) && !SmSoLate.IsMatch(message)) return message;
        var names = (await NamesThereAsync(ct).ConfigureAwait(false)).Select(BareName).ToList();
        string? There(string words) => OneCalled(words, names) ?? (zh && SaidWhole(words, names).Count > 0 ? words : null);
        bool Exactly(string words) => names.Any(n => n.Equals(SmThe.Replace(words.Trim(), string.Empty), StringComparison.OrdinalIgnoreCase));
        bool OnlyWhen(string words) => (SaysDay(words) || ImageEvents.TimeOf(words) is not null) && SmWhenLeft.Replace(IntentFrame.WithoutDatesAndTimes(words), string.Empty).Length == 0;
        if (zh)
        {
            if (SmTooZh.Match(message) is { Success: true } also && There(also.Groups["a"].Value) is not null && There(also.Groups["b"].Value) is not null) return $"{also.Groups["a"].Value}{also.Groups["to"].Value}，{also.Groups["b"].Value}也{also.Groups["to"].Value}";
            // 「小组会延到四点」 of one that ends at four already: its start is meant
            return SmSoLate.Match(message) is { Success: true } late && names.FirstOrDefault(n => late.Groups["x"].Value.EndsWith(n, StringComparison.OrdinalIgnoreCase)) is { } name
                && await EntriesNamedAsync(name, ct).ConfigureAwait(false) is [{ End: { } end }] && new[] { string.Empty, "上午", "下午" }.Any(h => ImageEvents.TimeOf(h + late.Groups["when"].Value)?.Start == end) ? $"{late.Groups["x"].Value}推迟到{late.Groups["when"].Value}" : message;
        }

        if (SmTooEn.Match(message) is { Success: true } too && There(too.Groups["a"].Value) is { } a && There(too.Groups["b"].Value) is { } b && OnlyWhen(too.Groups["to"].Value[2..]))
            return $"{too.Groups["lead"].Value}{too.Groups["v"].Value} {a} {too.Groups["to"].Value}, and {too.Groups["v"].Value} {b} {(too.Groups["to2"].Success ? too.Groups["to2"].Value : too.Groups["to"].Value)}";
        return SmPutEn.Match(message) is { Success: true } put && Exactly(put.Groups["x"].Value) && OnlyWhen(put.Groups["when"].Value) ? $"{put.Groups["lead"].Value}move {put.Groups["x"].Value} to {put.Groups["when"].Value}"
            : SmGoesEn.Match(message) is { Success: true } goes && Exactly(goes.Groups["x"].Value) && OnlyWhen(goes.Groups["when"].Value) ? $"move {goes.Groups["x"].Value} to {goes.Groups["when"].Value}" : message;
    }

    private static readonly Regex SmSoLate = new(@"^(?<x>[^，,。；;]{2,24}?)(?:延|拖|推)到\s*(?<when>[^，,。；;到至\-–~～]{1,10}?)[吧了。.！!\s]*$", Loose);
}
