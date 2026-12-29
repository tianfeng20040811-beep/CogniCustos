using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, from forty single sentences written by somebody who knows none of the rules here: a name with a weekday in it (「周日读书会」 on a Tuesday), the order at the end of the sentence
/// ("dance class Move It on Sat 10am pls add"), the order behind a reason (「膝盖疼打不了球，把羽毛球那条拿掉」), and what comes after a thing ("what's next after badminton").
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The name of this sentence that has a weekday in it, and the turn: the day is left out while the sentence is read, and the entry gets the whole name.</summary>
    private (string Whole, string Cut, int Turn)? _dayName;

    /// <summary>The name an entry gets when the sentence was read without a word of it.</summary>
    private string WholeName(string title) => _dayName is not var (whole, cut, turn) || turn != _turnNo || title.Contains(whole, StringComparison.OrdinalIgnoreCase) ? title
        : title.IndexOf(cut, StringComparison.OrdinalIgnoreCase) is >= 0 and var at ? title[..at] + whole + title[(at + cut.Length)..] : title.Length == 0 || DayFirst.IsMatch(whole) ? whole : title + " " + whole;

    // "dance class Move It", "add Swap Meet on Sunday": with a capital in the middle of a sentence that adds something, the word is a name and no order to move
    private static readonly Regex
        AddsFirstEn = new(@"^\s*(?:(?:please|pls|can\s+you|also|and|then)\s+)*(?:add|put|note|book|schedule|new|there['’]?s)\b", Loose),
        VerbInName = new(@"(?<=[A-Za-z,]\s+)(?<whole>(?:Move|Swap|Shift|Change|Push|Switch|Delay|Cancel|Drop|Bring)\s+(?<cut>(?!(?:The|My|Our|It\s+(?:To|From))\b)[A-Z][\w'’]*(?:\s+[A-Z][\w'’]*){0,2}))(?=\s|$)", RegexOptions.CultureInvariant);

    private const string NamedDayEn = "(?:Mon|Tues|Wednes|Thurs|Fri|Satur|Sun)day";

    private static readonly Regex
        QuotedDayZh = new(@"[「『“""《]\s*(?<whole>每?(?:周|星期|礼拜)[一二三四五六日天](?<cut>[^」』”""》\s]{2,16}))\s*[」』”""》]", RegexOptions.CultureInvariant),
        QuotedDayEn = new(@"[“""'‘]\s*(?<whole>" + NamedDayEn + @"\s+(?<cut>[^“”""'‘’]{3,40}?))\s*[”""'’]", Loose),
        // "Sunday Club is meeting next Tuesday": capital letters, then what it does; the capitals decide, so the case counts
        SubjectDayEn = new(@"^(?<lead>\s*(?:[a-z][\w']*[,\s]+){0,3})(?<whole>" + NamedDayEn + @"\s+(?<cut>[A-Z][\w'’&-]*(?:\s+[A-Z][\w'’&-]*){0,3}))(?=\s+(?:is|will|meets?|has|gets|this\s+time|starts?)\b)", RegexOptions.CultureInvariant),
        ThisTime = new(@"(?:这次|这回|这一次|本次|本周的?)(?:是)?(?:放|定|安排|改|挪)?(?:在|到)?|(?:举办|举行|进行|办)(?=\s*(?:[，,。！!]|$))|\bthis\s+time\b|^\s*(?:is|will)\s+(?:be\s+)?(?:meeting|on|held|happening|starting)\b|^\s*(?:is|meets?|starts?)\b", Loose);

    private string WithoutDayInName(string message, IReadOnlyList<string> known)
    {
        if (message.Length > 200 || message.Contains('\n')) return message;
        var today = FrameClock().Date;
        if (AddsFirstEn.IsMatch(message) && VerbInName.Match(message) is { Success: true } verb && SaysWhen(message[(verb.Index + verb.Length)..]) && !Regex.IsMatch(message[(verb.Index + verb.Length)..], @"^\s*(?:to|from)\b", Loose))
        {
            _dayName = (verb.Groups["whole"].Value, verb.Groups["cut"].Value, _turnNo);
            return message[..verb.Index] + verb.Groups["cut"].Value + message[(verb.Index + verb.Length)..];
        }

        foreach (var form in new[] { QuotedDayZh, QuotedDayEn, SubjectDayEn })
        {
            if (form.Match(message) is not { Success: true } m) continue;
            var behind = message[(m.Index + m.Length)..];
            if (ImageEvents.DatesIn(RelativeDates.SpelledOut(behind, today), today).Count == 0) continue;   // 「周日读书会」 with no other day: it is on Sunday
            _dayName = (m.Groups["whole"].Value.Trim(), m.Groups["cut"].Value.Trim(), _turnNo);
            return m.Groups["lead"].Value + (m.Groups["lead"].Success ? string.Empty : message[..m.Index]) + m.Groups["cut"].Value.Trim() + " " + Regex.Replace(ThisTime.Replace(behind, " "), @"\s{2,}", " ").Trim();
        }

        // one of the calendar, said whole: 「周日读书会几点」, "move Monday Club to Friday"
        foreach (var name in known.Where(n => DayFirst.IsMatch(n)).OrderByDescending(n => n.Length))
            if (message.IndexOf(name, StringComparison.OrdinalIgnoreCase) is >= 0 and var at) return message[..at] + DayFirst.Replace(name, string.Empty) + message[(at + name.Length)..];
        return message;
    }

    private static readonly Regex DayFirst = new(@"^\s*(?:每?(?:周|星期|礼拜)[一二三四五六日天](?=\S{2,})|" + NamedDayEn + @"\s+(?=\S{3,}))", Loose);

    private static readonly Regex
        AddTailEn = new(@"^(?<x>[^?\n]{6,}?)[,\s]+(?:(?:pls|please|plz)\s+add(?:\s+(?:it|this|that))?|add\s+(?:it|this|that)\s+(?:pls|please|plz)|add\s+pls)\s*[.!]*\s*$", Loose),
        OrderFirstEn = new(@"^\s*(?:(?:can|could)\s+(?:you|u)\s+|please\s+|pls\s+)*(?:add|put|note|move|change|push|shift|cancel|delete|remove|remind|schedule|book|make|set)\b", Loose),
        TaskTailZh = new(@"^(?<x>[^？?\n]{4,}?)[，,\s]+(?:帮我|麻烦|请)?(?:你)?(?:记|加|建|设|列)(?:成|为|作|上|下)?一?个?(?:任务|待办)(?:吧|哈|啊|哦|谢谢)*[。！!\s]*$", Loose),
        CanAtEnd = new(@"(?<=\w)[,\s]+(?:can(?:\s+(?:or\s+not|ah|not))?|possible(?:\s+ah)?)\s*[?.!]*\s*$", Loose),
        MovesFirstEn = new(@"^\s*(?:(?:eh|ok(?:ay)?|so|hey|hi)[,\s]+)*(?:move|push|shift|change|postpone|reschedule|bring|swap|swop|switch|make|delay|put|set)\b", Loose);

    /// <summary>The order that stands at the end of the sentence is put in front, where the other rules look for it.</summary>
    private static readonly Regex AsideAtEnd = new(@"[\s,]+(?:btw|by\s+the\s+way|fyi|just\s+(?:fyi|so\s+you\s+know)|lah|leh|lor|hor|sia|though|haha+|hehe+|lol)(?:[\s,]+(?:btw|haha+|lol|lah))*[.!~\s]*$", Loose);

    private string OrderInFront(string message)
    {
        if (message.Length > 160 || message.Contains('\n')) return message;
        // "the lecture was moved to 3pm btw": the word at the end was read as its place
        if (AsideAtEnd.Match(message) is { Success: true, Index: > 3 } aside) message = message[..aside.Index];
        if (AddTailEn.Match(message) is { Success: true } add && !OrderFirstEn.IsMatch(add.Groups["x"].Value) && SaysWhen(add.Groups["x"].Value)) return "add " + add.Groups["x"].Value.Trim(' ', ',');
        if (TaskTailZh.Match(message) is { Success: true } task && SaysDay(task.Groups["x"].Value) && !HourSaid.IsMatch(task.Groups["x"].Value)) return "加个任务：" + task.Groups["x"].Value.Trim(' ', '，', ',');
        // "swop badminton to Saturday, start at 6pm can"
        if (MovesFirstEn.IsMatch(message) && SaysWhen(message)) message = Regex.Replace(Regex.Replace(CanAtEnd.Replace(message, string.Empty), @"\bswop(?=s|ped|ping|\b)", "swap", Loose), @",\s*(?:and\s+)?(?:start(?:ing|s)?|from)\s+(?=(?:at\s+)?\d)", " ", Loose);
        return message;
    }

    private static readonly Regex
        DropsLastZh = new(@"^(?:(?:那|就|帮我|麻烦你?|请)\s*)*(?:把|将)(?<x>[^，,。；;]{1,20}?)(?:(?:那|这)(?:一)?[条个场次节项])?(?:给)?(?:拿掉|拿走|划掉|撤掉|撤了|去掉|删掉|删了|删除|取消|取消掉|抹掉|清掉)(?:吧|了|哈|啊)*\s*[。！!]*$", Loose),
        DropsLastEn = new(@"^(?:(?:so|and|then|please|pls|can\s+you|just)\s+)*(?:take\s+(?:the\s+|my\s+)?(?<x>[^,.;]{2,40}?)\s+(?:off|out)|(?:strike|cross)\s+(?:out|off)\s+(?:the\s+|my\s+)?(?<x>[^,.;]{2,40}?))(?:\s+(?:of\s+)?(?:my|the)\s+(?:calendar|list|schedule|week))?(?:\s+(?:please|pls|lah))*\s*[.!]*$", Loose);

    /// <summary>「膝盖疼打不了球，牙医照去，把羽毛球那条拿掉」: the reason and what stays say nothing to do; the last clause is the order, in the words the rule for deleting reads.</summary>
    private string LastClauseDrops(string message)
    {
        if (message.Length > 100 || message.Contains('\n') || AsksByForm(message)) return message;
        var parts = Regex.Split(message, @"[，,；;。]+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (parts.Count == 0 || Regex.IsMatch(message, "划掉|勾掉") && Regex.IsMatch(message, "任务|作业|报告|复习|论文|练习|[做写弄看]完|完成|搞定|交了")) return message;   // a task that is done is ticked off
        var english = !message.Any(SearchTerms.IsCjk);
        if ((english ? DropsLastEn : DropsLastZh).Match(parts[^1]) is not { Success: true } m || parts[..^1].Any(p => SaysWhen(p) || ChangeAsked.IsMatch(p) || PutDown.IsMatch(p) || AsksToDelete(p))) return message;
        if (parts.Count == 1 && !Regex.IsMatch(message, "拿掉|拿走|划掉|撤了|抹掉|清掉|\\b(?:take|strike|cross)\\b", Loose)) return message;   // read as before
        return english ? $"delete the {m.Groups["x"].Value.Trim()}" : $"把{m.Groups["x"].Value.Trim()}删掉";
    }

    private static readonly Regex
        NextAfterZh = new(@"^(?:那么?|请问|我)?\s*(?<x>[^，,。？?]{2,14}?)(?:打完|上完|开完|考完|看完|结束|完了|完)?(?:了)?(?:之后|以后|过后|后面|后)?[，,\s]*(?:我)?(?:的)?(?:下一?|接下来的?第?一?|紧接着的?|后面的?第一)[个件条项场节](?:日程|安排|事情?|活动)?(?:是|有)?(?:什么|啥|哪一?个)(?:呢|啊|呀)?[？?。\s]*$"
            + @"|^(?:那么?|请问|我)?\s*(?<x>[^，,。？?]{2,14}?)(?:打完|上完|开完|考完|看完|结束|完了|完)?(?:了)?(?:之后|以后|过后|后面|后)[，,\s]*(?:我)?(?:那天)?(?:还)?有(?:没有)?(?:别的|其他的?|什么)?(?:事情?|安排|活动|东西|日程|课)(?:要做)?(?:吗|么|没有?|呢|啊)?[？?。\s]*$"
            + @"|^(?:那么?|请问|我)?\s*(?:打完|上完|开完|考完|看完|见完|吃完)(?<x>[^，,。？?]{1,12}?)(?:之后|以后|过后|后)?[，,\s]*(?:我)?(?:接下来|下一?[个件条项场])(?:日程|安排|事情?|活动)?(?:还)?(?:是|有)(?:什么|啥|哪一?个)(?:安排|事情?)?(?:呢|啊|呀)?[？?。\s]*$", Loose),
        NextAfterEn = new(@"^(?:(?:so|and|hey|ok(?:ay)?)[,\s]+)*what(?:['’]?s|\s+is|\s+do\s+I\s+have|\s+have\s+I\s+got|\s+comes)?\s+(?:the\s+)?(?:(?:next|first)(?:\s+(?:thing|entry|event|item|one|class|appointment|plan))?|on|up)?\s*(?:(?:on|in)\s+(?:my|the)\s+(?:calendar|schedule|list|diary)\s+)?(?:right\s+|straight\s+|just\s+)?after\s+(?:the\s+|my\s+|our\s+)?(?<x>[^?]{3,40}?)(?:\s+(?:on\s+)?(?:in\s+)?(?:my|the)\s+(?:calendar|schedule))?\s*\??\s*$", Loose);

    private static readonly Regex StillThatDay = new(@"[之以过]?后[^，,。？?]{0,4}有[^，,。？?]{0,8}(?:吗|么|没有?)\s*[？?。]*\s*$", RegexOptions.CultureInvariant);

    /// <summary>"what's the next thing on my calendar after badminton", 「羽毛球之后下一个安排是什么」: the entry that comes after that one.</summary>
    private async Task<ChatReply?> NextAfterAsync(string message, CancellationToken ct)
    {
        if (message.Length > 90 || (message.Any(SearchTerms.IsCjk) ? NextAfterZh : NextAfterEn).Match(message) is not { Success: true } m) return null;
        if (await EntriesNamedAsync(m.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is not [var from, ..]) return null;
        var after = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task).Select(a => (a.Line, a.Day, At: FxClock(FxHours.Match(a.Line).Groups["a"]))).ToList();
        var (day, start) = (DateTime.Parse(from.Date, CultureInfo.InvariantCulture), TimeOnly.TryParse(from.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var s) ? s : TimeOnly.MinValue);
        var next = after.FirstOrDefault(a => a.Day.Date > day.Date || a.Day.Date == day.Date && a.At > start);
        // 「周二小组会之后还有事吗」 asks for the rest of that day; the final exam ten days later was told (12-25)
        if ((next.Line is null || next.Day.Date != day.Date) && StillThatDay.IsMatch(message)) return null;
        if (next.Line is null)
        {
            var none = FrameMessages.T248(PlannerTools.Shown(from));
            Remember(message, none, true, unsent: true);
            return FrameReply(none);
        }

        return Listed(message, FrameMessages.T88Line(next.Line), [next.Line]);
    }

    private static readonly Regex
        ToWhomEn = new(@"\b(?:(?:msg|message|text|email|e-mail|mail|note|reply|letter|whatsapp|dm|card)\s+(?:to|for)|(?:text|message|email|write(?:\s+to)?|reply\s+to|thank|tell))\s+(?:my\s+(?:friend|roommate|teammate|classmate|groupmate)\s+)?(?<who>[A-Z][a-z]{1,14})\b(?!['’]s)", RegexOptions.CultureInvariant),
        ToWhomZh = new(@"(?:给|跟|向|回复?)(?:我(?:的)?(?:朋友|室友|同学|组员))?(?<who>小\p{IsCJKUnifiedIdeographs}|阿\p{IsCJKUnifiedIdeographs}|[A-Z][a-z]{1,14})(?=[^，,。]{0,6}?(?:发|写|说|回|道谢|道歉))", RegexOptions.CultureInvariant),
        NoWho = new(@"^(?:My|The|Our|His|Her|Their|Professor|Prof|Dr|Mr|Mrs|Ms|Miss|Everyone|All|English|Chinese|Malay|Me|Him|Them|Us|You)$", Loose),
        HandsOver = new(@"^[^\n]{0,80}[:：]\s*\n+", RegexOptions.CultureInvariant);

    /// <summary>"write a short msg to Lena": the 3B left her name out of it. A message to somebody who is named greets them.</summary>
    private static ChatReply GreetsByName(string message, ChatReply reply)
    {
        if (reply.ByProgram || reply.Answer.StartsWith(PromptLanguage.L("现在没有能回答的模型", "Nothing can answer right now", "Tiada model yang dapat menjawab sekarang"), StringComparison.Ordinal) || reply.Sources.Count > 0 || message.Length > 240 || message.Contains('\n') || !WorkNow.WantsText(message) || reply.Answer.Length is < 20 or > 1500) return reply;
        var who = (ToWhomEn.Match(message) is { Success: true } en ? en : ToWhomZh.Match(message)).Groups["who"].Value;
        if (who.Length == 0 || NoWho.IsMatch(who) || reply.Answer.Contains(who, StringComparison.OrdinalIgnoreCase)) return reply;
        var lead = HandsOver.Match(reply.Answer) is { Success: true } hands ? hands.Value.TrimEnd() + "\n\n" : string.Empty;
        var body = reply.Answer[(lead.Length == 0 ? 0 : HandsOver.Match(reply.Answer).Length)..].TrimStart();
        if (Regex.IsMatch(body, @"^(?:hi|hey|hello|dear)\b|^(?:你好|嗨|嘿|亲爱的)", Loose)) return reply;
        return reply with { Answer = lead + (body.Any(SearchTerms.IsCjk) ? who + "，" : $"Hi {who},\n\n") + body };
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: the change that is said again waits under To confirm already.</summary>
    public static string T249(string title, string when) => PromptLanguage.A($"把「{title}」改到 {when} 已经在等你确认了，点卡片上的「确认」才会改。",
        $"Moving \"{title}\" to {when} is already waiting for you: it changes when you press \"Confirm\" on the card.", $"Perubahan \"{title}\" ke {when} sudah menunggu pengesahan anda: masanya berubah apabila anda menekan \"Sahkan\" pada kad itu.");

    /// <summary>12-25: 「在哪办还没说」 beside an entry.</summary>
    public static string T250() => PromptLanguage.A("好，地点先空着。知道了就告诉我，比如「地点在图书馆」。", "OK, the place stays empty for now. Tell me when you know it, for example \"the place is the library\".", "Baik, tempatnya dibiarkan kosong dahulu. Beritahu saya apabila anda sudah tahu, contohnya \"tempatnya di perpustakaan\".");

    /// <summary>12-25: "what's next after badminton" with nothing behind it.</summary>
    public static string T248(string title) => PromptLanguage.A($"「{title}」之后，日历里没有别的安排了。", $"There is nothing in your calendar after \"{title}\".", $"Tiada apa-apa dalam kalendar anda selepas \"{title}\".");
}
