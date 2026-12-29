using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 「小组会我会晚半个小时到」, "I have to leave the group meeting 20 minutes early": when somebody comes or goes, not when the thing is. The entry stays, and the program says
/// so and how the entry itself would be changed (12-25: it was moved at once).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string ClAmount = @"(?:(?:半个?|(?:\d{1,3}|[一两二三四五六七八九十]{1,3})\s*个?半?)\s*(?:小时|钟头|分钟|刻钟)(?:左右|多)?|一?点儿?|一?会儿?|一下|十?几分钟)",
        ClAmountEn = @"(?:(?:about|around|maybe|at\s+least)\s+)?(?:\d{1,3}(?:\.\d)?|an?|one|two|half\s+an|a\s+few|a\s+couple\s+of|five|ten|fifteen|twenty|thirty|forty-?five|a\s+quarter\s+of\s+an)\s*(?:hours?|hrs?|minutes?|mins?|bit|little)(?:\s+and\s+a\s+half)?",
        ClNotNight = "(?<![今明昨前当每天傍夜周一二三四五六日])";

    private static readonly Regex ClZh = new(@"(?:(?<late>迟到|" + ClNotNight + @"晚到)|早退|(?<![最清])早到)(?!\s*(?:周|星期|礼拜|\d|[一二两三四五六七八九十]+\s*[点號号日月]|下周|明|后天|今天))(?:\s*" + ClAmount + ")?"
            + @"|(?:(?<late>" + ClNotNight + @"晚|迟)|(?<![今明昨每清大最])早|提前|提早)了?\s*" + ClAmount + @"\s*(?:就|才)?(?:能|会|要|可以)?\s*(?:到(?!\s*(?:周|星期|礼拜|\d|[一二两三四五六七八九十]|下|明|后天|今|上午|下午|晚上|早上|中午|凌晨))|来(?!得?不?及)|过去|过来|走|离开|离场|进场|入场|进去|赶到|溜|撤(?!销))", Loose),
        ClEn = new(@"(?<![A-Za-z])(?:I|he|she|they|(?<who>(?-i:[A-Z][a-z]+))|my\s+\w+|the\s+(?:lecturer|tutor|leader|others?))(?:['’](?:ll|m|d|re|s|ve))?\s+(?:(?:will|may|might|could|am|is|are|have|has|had|need|needs|want|wants|would|like|should|can|must|going|to|probably|only|also|gonna|think|plan)\s+){0,5}"
            + @"(?:(?:be|running|run)\s+(?:(?:probably|a\s+bit|a\s+little|" + ClAmountEn + @")\s+)?(?:(?<late>late)|early)\b|(?:arrive|come|get|join|show\s+up|turn\s+up|reach|leave)\b[^.?!;,]{0,50}?\b(?:(?<late>late)|early|" + ClAmountEn + @"\s+(?:(?<late>later?)|earlier|early))\b)", Loose),
        // 「我四点才能到小组会」, "I can only get to the group meeting at 4": only for a thing that is named
        ClAtZh = new(@"我(?:们)?(?:可能|大概|估计|应该|要|得|会|只能|才能|能|最早|最晚|差不多|大约)*\s*" + SomeHourZh + @"(?:左右|半)?\s*(?:(?<late>才)|就)?(?:能|会|要|得|可以)?\s*(?:到(?!\s*(?:周|星期|礼拜|\d|[一二两三四五六七八九十]|下|明|后天|今|上午|下午|晚上|早上|中午|凌晨))|来(?!得?不?及)|过去|过来|走(?!去|到|路)|离开|离场|进去|赶到|溜)(?<obj>[^，,。；;！!？?\n]{0,24})", Loose),
        ClAtEn = new(@"(?<![A-Za-z])(?:I|he|she|they)(?:['’](?:ll|m|d|re))?\s+(?:(?:will|may|might|could|am|is|are|have|has|need|needs|want|wants|would|like|should|can|must|going|to|probably|only|also|gonna)\s+){0,5}(?:arrive|come|get\s+(?:to|there)|join|show\s+up|turn\s+up|reach|leave(?!\s+for\b))\b(?<obj>[^.?!;,]{0,50}?)\b(?:at|by|around|before|until)\s+(?:about\s+|around\s+)?\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\b\.?)?", Loose),
        ClOrder = new(@"[把将]|吧\s*[。！!]*\s*$|帮我|提醒|\b(?:remind|please|can\s+you|could\s+you|let['’]?s)\b", Loose);

    /// <summary>"can we do the group meeting an hour later": the thing itself.</summary>
    // "can the group meeting on Wednesday be pushed back an hour": the same as "can the group meeting be an hour later"
    private static readonly Regex ClCanBe = new(@"^\W*(?:(?:ok(?:ay)?|so|and|hey|hi|then)[,\s]+)*(?:can|could)\s+(?<c>(?!(?:it|this|that|you|we|I|they|he|she)\b)[^?,;.!\n]{2,60}?\s+be\s+(?:moved|pushed|postponed|delayed|shifted|rescheduled|brought|changed)\s+[^?,;.!\n]{1,40}?)(?:\s+please)?\s*\?*\s*$", Loose);

    private static readonly Regex ClCanWe = new(@"^\W*(?:(?:ok(?:ay)?|so|and|hey|hi)[,\s]+)*(?:can|could|shall|should)\s+we\s+(?:please\s+)?(?:do|have|hold|start|run)\s+(?<x>(?!(?:it|this|that)\b)[^?,;.!\n]{2,50}?)\s+(?<amt>" + ClAmountEn + @")\s+(?:(?<back>later)|earlier)(?:\s+please)?\s*\?*\s*$", Loose);

    private async Task<ChatReply?> ComesLateAsync(string message, CancellationToken ct)
    {
        if (message.Length > 90 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || ClOrder.IsMatch(message) || WorkNow.WantsText(message) || WorkNow.BringsText(message)) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        var (comes, atHour) = ((english ? ClEn : ClZh).Match(message), false);
        if (!comes.Success) (comes, atHour) = ((english ? ClAtEn : ClAtZh).Match(message), true);
        if (!comes.Success) return null;
        if (NwReader && EvEarlyBy.IsMatch(message) && !AsksByForm(message)) return null;   // 「牙医让我早到一刻钟」: a card in front of it (EverydayMore.cs)
        var rest = message.Remove(comes.Index, comes.Length);
        if (ChangesSomething(rest)) return null;
        var ahead = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task).ToList();
        if (comes.Groups["who"] is { Success: true } who && ahead.Any(a => a.Title.Contains(who.Value, StringComparison.OrdinalIgnoreCase))) return null;   // "Badminton will be half an hour late"
        var whole = SaidWhole(message, ahead.Select(a => a.Title).ToList());
        var named = (whole.Count > 0 ? ahead.Where(a => whole.Contains(a.Title)) : ahead.Where(a => NamedIn(rest, a.Title, strict: false) > 0)).ToList();
        var today = FrameClock().Date;
        var days = ImageEvents.DatesIn(RelativeDates.SpelledOut(rest, today), today).Select(d => d.Date.Date).Distinct().ToList();
        var hour = ImageEvents.TimeOf(rest)?.Start;
        // 「明天下午三点小组会，我会晚半个小时到」: another one than the one that is there, a new entry
        bool Fits(string line, DateTime? day) => (days.Count == 0 || day is { } on && days.Contains(on.Date)) && (hour is null || line.Contains(hour));
        (string Name, string Line)? it = named.Where(a => Fits(a.Line, a.Day)).Select(a => ((string, string)?)(FrameMessages.Bare(a.Title), a.Line)).FirstOrDefault();
        if (it is null && !atHour && named.Count == 0 && await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false } spoken && Fits(spoken.Line, spoken.Day)) it = (spoken.Name, spoken.Line);
        if (it is not var (name, line)) return null;
        // 「我两点到图书馆，三点开小组会」: another place, and so another thing
        if (atHour && Regex.Replace(comes.Groups["obj"].Value, @"[\s\p{P}]|现场|会场|场|那边|那里|那儿|这边|了|的|吧|啊|就行|左右|\b(?:the|my|our|there|here|only|just|this|that|it)\b", string.Empty, Loose) is { Length: > 0 } where_
            && !ahead.Any(a => a.Line == line && NamedIn(comes.Groups["obj"].Value, a.Title, strict: false) > 0) && !line.Contains(where_, StringComparison.OrdinalIgnoreCase)) return null;
        Log?.Invoke("only spoken of: comes or goes");
        return Listed(message, FrameMessages.T256(line, name, comes.Groups["late"].Success || atHour && !Regex.IsMatch(comes.Value, @"走|离|溜|\bleave\b", Loose), AsksByForm(message)), [line]);
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: somebody comes later or leaves earlier; the entry is as it was.</summary>
    public static string T256(string line, string title, bool late, bool asks) => PromptLanguage.A(
        (asks ? "行不行，要问一起去的人，我这里看不出来。" : "知道了。") + $"日程本身没有改，还是：{line}。要改的是日程，就说「把{title}{(late ? "推迟" : "提前")}半个小时」。",
        (asks ? "Whether that is fine is up to the others; I can't see that here. " : "OK. ") + $"The entry itself is not changed. It is still: {line}. If the entry is to change, say \"move {title} {(late ? "back" : "forward")} by half an hour\".",
        (asks ? "Hal ini perlu ditanya kepada orang yang terlibat; saya tidak dapat mengetahuinya di sini. " : "Baik. ") + $"Entri itu sendiri tidak diubah. Masih: {line}. Jika entri itu yang perlu diubah, taip \"alihkan {title} ke\" dan masa baharunya.");
}
