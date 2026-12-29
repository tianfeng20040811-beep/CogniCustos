using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 「看牙医要带两张照片」, "Quiz 2 covers chapters 3 to 5": something is told about a thing that is there, and nothing is to be done in the calendar. The small models read
/// such a sentence as an entry to add, and the program asked 「「看牙医」是哪一天？」 or put down a card with the hour of a number in it (12-25).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string RmNum = @"(?:\d+(?:\.\d+)?|[一二两三四五六七八九十百千万几半]+|(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|fifteen|twenty|thirty|forty|fifty|a\s+hundred)\b)";

    private static readonly Regex
        // what is only counted: it holds no hour and no day
        RmCounted = new(@"(?:第\s*)?" + RmNum + @"\s*(?:(?:到|至|、|-|~|–|和)\s*(?:第\s*)?" + RmNum + @"\s*)?(?:章|页|节课|单元|个(?:同学|组员|人)|人|位|道|题|块|元|令吉|分(?!钟)|%|％|号楼|楼|层|张|本|份|组|遍|局|盘|岁|公里|米|个字|字|项)"
                + @"|百分之" + RmNum
                // 「看牙医要提前三天预约」: how early something has to be done
                + @"|(?:要|得|需要|必须)?(?:至少|最少)?提前" + RmNum + @"个?\s*(?:天|周|星期|礼拜|月|小时|钟头|分钟)(?:就)?(?:要|得)?(?:预约|订|报名|到|准备|通知|说|买|出门|出发|挂号|申请|登记|开始准备)"
                + @"|\b(?:chapters?|pages?|units?|sections?|parts?|levels?|questions?|slides?|rooms?|lectures?)\s+" + RmNum + @"(?:\s*(?:to|-|–|and|until|through)\s*" + RmNum + ")?"
                + @"|(?<![A-Za-z\d:.])" + RmNum + @"(?:\s*(?:to|-|–|or|and)\s*" + RmNum + @")?\s*(?:%|(?:percent|marks?|points?|people|persons?|students?|members?|friends?|questions?|pages?|slides?|courts?|rooms?|tables?|ringgit|dollars?|rm|words?|chapters?|topics?|parts?|rounds?|sets?|groups?|teams?|photos?|copies|km|(?:st|nd|rd|th)\s+floor)\b)(?:\s+(?:in|within)\s+" + RelativeDates.LongEn + ")?"
                + @"|\brm\s*\d+", Loose),
        // an order, or a word another rule answers to
        RmOrder = new(@"提醒|叫我|闹钟|帮我|给我|请|麻烦|记得|别忘|记一?下|记上|加[上个进到]|新增|安排|(?<!要.{0,8})预约|约[个了]|订[个了]|报名|定[在到个]|放[进到]|写进|排[进到上]|完了|好了|做了|考完|上完|打完|开完|取消|删|[不没]去|不[来开上考打]|没了|黄了|叫做|改名|名字|全天|整天|每[周天个]|地点|地址|链接|交(?!流|通|往|换|叉)|把|将(?!近)|砍|划掉|去掉|拿掉|撤|作废|算了|不[要用]|免了|省了|不如|要不|干脆"
                + @"|\b(?:remind\w*|alarm|please|add|book|put|schedul\w+|plan|set|note|remember|don['’]?t\s+forget|sign\s+up|register|done|finished|submit\w*|due|hand\w*\s+in|over|off|cancel\w*|delete\w*|remove\w*|drop\w*|skip\w*|rename\w*|called|all\s+day|every|each\s+(?:week|day)|weekly|daily|place|location|link|can['’]?t\s+(?:make|go|come|attend|do)|not\s+(?:going|doing|having|happening)|let['’]?s|shall|how\s+about|what\s+about|get\s+rid|take\s+out|clear|scrap\w*|forget|no\s+more)\b", Loose),
        // what may stand in front of a name without being an order
        RmFront = new(@"\b(?:the|my|our|this|that|a|an|your|ok(?:ay)?|so|and|well|hey|hi|oh|but|also|then|now|btw|by\s+the\s+way|for|at|in|on|during|about|is|are|was|were|does|do|did|has|have|had|I|we|you|it|today|tonight|tomorrow|next|last|(?:mon|tues|wednes|thurs|fri|satur|sun)day|morning|afternoon|evening|night|week)(?:['’]s)?\b|[\p{P}\d]", Loose),
        // the day or the hour in it is no new one for the thing
        RmUnsure = new(@"的话|如果|要是|万一|希望|但愿|不行|不方便|没空|没时间|不合适|太[早晚久长短]|因为|\b(?:if|hope|hopefully|wish|unless|because|too\s+(?:early|late|long|short)|(?:doesn|don|won|isn|aren)['’]?t|not\s+free|no\s+good)\b", Loose),
        // something to do, or something that comes before or after the thing: not about the thing
        RmBeside = new(@"之前|以前|之后|以后|过后|(?:结束|完|会|课|试|球|医|讲)(?:了)?后(?!天)|前(?:去|先|要|得|再|就|把|[，,]|\s*(?:半|\d|[一两二三四五六七八九十]))|\b(?:before|after|afterwards|then)\b", Loose),
        RmDoZh = new(@"^(?:我们?)?(?:得|要|需要|想|还|先|去|来|再|也|顺便|打算)*(?:准备|打印|复印|买|带|拿|取|借|还|写|做|画|整理|背|练|查|找|问|交|发|联系|通知|约|陪|送|接|洗|收拾|下载|安装|订|学|读|改|补|上传|录|排练|预习|填|给)|给[^，,。]{2,16}(?:买|做|写|准备|打印|带|订|找|画|整理)", Loose),
        RmDoEn = new(@"^\W*(?:(?:I|we|need|have|got|gotta|want|should|must|also|then|and|to|['’]ll|['’]ve|will|am|are|['’]m|['’]re|going|['’]d|like|let['’]?s|remember)[\s]*)*\b(?:prepare|print|buy|make|write|finish|pick|call|e-?mail|bring|pack|ask|meet|practi[sc]e|study|read|check|send|return|collect|clean|wash|cook|draft|copy|draw|design|build|create|edit|order|rehearse|review|talk|tell|invite|fetch|grab|borrow|book|find|look|dinner|lunch|breakfast|coffee|go(?=\s+(?:buy|to\s+the\s+(?:bank|shop|library|gym|store|supermarket))))\b", Loose),
        RmDoubts = new(@"(?:会不会|是不是|有点|有些)太|\b(?:isn['’]?t|aren['’]?t|is|are)\b[^.!\n]{0,40}\btoo\s+(?:early|late|long|short|soon|much)\b", Loose),
        RmStudy = new(@"[看听]不懂|没[看听]?懂|不懂|不会(?![撞冲来去])|不明白|搞不清|分不清|复习|解释|总结|概括|练习|考点|重点|讲(?:讲|一下|解)|教我|\b(?:understand|confus\w+|explain|summar\w+|revis\w+|review|study\w*|learn\w*|practi[sc]e|quiz\s+me|teach)\b", Loose),
        RmNeeds = new(@"要[带穿准付打印]|需要|得带|\b(?:bring|need|needs|cost|costs|covers?|worth|takes?|took|practi[sc]ed)\b", Loose),
        RmSmall = new(@"[\s\p{P}\p{S}]|我们?|你|的|了|呢|啊|吧|是|在|有|那|这|个|次|场|节|也|都|就|还|会|要|\b(?:the|my|our|a|an|is|are|was|be|will|it|its|that|this|at|on|in|for|of|to|and|has|have|so|then|ok(?:ay)?)\b", Loose);

    /// <summary>The entry the turn's sentence tells something about; for the note at the end of a model's answer.</summary>
    private (string Line, int Turn)? _remark;

    /// <summary>What a sentence that only tells something about a thing that is there speaks of; null when it orders something, asks something, or says a new day or hour for it.</summary>
    private async Task<(string Line, bool Study, bool Fact)?> RemarkOnAsync(string message, CancellationToken ct)
    {
        var said = _typed ?? message;   // "in 2 hours" is a clock time by now
        var orders = RmCounted.Replace(said, " ");
        if (said.Length > 90 || said.Contains('\n') || AsksByForm(said) && !RmDoubts.IsMatch(said) || ChangesSomething(orders) || ChangesSomething(RmCounted.Replace(message, " ")) || AsksToDelete(said) || CallsOffOwnThing(said) || SaysCancelled(said) || WorkNow.SaysPutDown(said) || WorkNow.KeepsInMind(said)
            || RmOrder.IsMatch(orders) || RmBeside.IsMatch(said) || RmDoZh.IsMatch(said) || RmDoEn.IsMatch(said) || WorkNow.WantsText(said) || WorkNow.BringsText(said)) return null;
        var ahead = await AheadAsync(ct).ConfigureAwait(false);
        var whole = SaidWhole(said, ahead.Select(a => a.Title).ToList());
        if (whole.Count == 0) return null;
        // "Ditch badminton on Friday": a word of its own right in front of the name is an order, whichever it is
        if (!said.Any(SearchTerms.IsCjk) && whole.Select(t => said.IndexOf(BareName(t), StringComparison.OrdinalIgnoreCase)).Where(i => i > 0).DefaultIfEmpty(0).Min() is > 0 and var at
            && Regex.IsMatch(RmFront.Replace(said[..at], " ").Trim(), "^[a-z]{3,}$", Loose)) return null;
        var its = ahead.Where(a => whole.Contains(a.Title)).ToList();
        var plain = whole.OrderByDescending(t => t.Length).Aggregate(said, (s, t) => Regex.Replace(s, Regex.Escape(BareName(t)), " ", Loose));
        var counted = RmCounted.IsMatch(plain);
        plain = RmCounted.Replace(plain, " ");
        var (today, unsure) = (FrameClock().Date, RmUnsure.IsMatch(said));
        if (!unsure)
        {
            if (ImageEvents.DatesIn(RelativeDates.SpelledOut(plain, today), today).Select(d => d.Date.Date).ToList() is { Count: > 0 } days && !days.All(d => its.Any(a => a.Day.Date == d))) return null;
            if (Regex.IsMatch(plain, @"小时后|分钟后|钟头后|\b(?:in|within)\s+" + RelativeDates.LongEn, Loose)) return null;
            if ((ImageEvents.TimeOf(plain)?.Start ?? (BareHourIn(plain) is not null || HourSaid.IsMatch(plain) ? "?" : null)) is { } hour && !its.Any(a => a.Line.Contains(hour, StringComparison.Ordinal))) return null;
        }

        var long_ = RelativeDates.LongIn(plain) > 0;
        // 「明天下午三点到四点在 DK2 小组会」 with the meeting there in DK1: a day and an hour of its own make it an entry, not a remark on one
        if (!counted && !unsure && !RmNeeds.IsMatch(said) && ImageEvents.DatesIn(plain, today).Count > 0 && (ImageEvents.TimeOf(plain) is not null || HourSaid.IsMatch(plain))) return null;
        if (!counted && !long_ && RmSmall.Replace(IntentFrame.WithoutDatesAndTimes(plain), string.Empty).Length == 0) return null;   // 「小组会周一」, "group meeting at 3": the thing itself
        return (its[0].Line, RmStudy.IsMatch(said), counted || long_ || unsure || RmNeeds.IsMatch(said) || RmDoubts.IsMatch(said));
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: "last week I had yoga Monday 7pm and Thursday 6pm": the built-in model made up lines of a calendar for an answer.</summary>
    public static string T261() => PromptLanguage.A("知道了。这是已经过去的事，日历没有动。要补记进日历，就说「加进日历」，带上日期和钟点。",
        "OK. That is over already, so nothing was put into your calendar. To have it there all the same, say \"add it to my calendar\" with the day and the time.",
        "Baik. Perkara itu sudah lepas, jadi tiada apa-apa dimasukkan ke dalam kalendar. Jika anda mahu mencatatnya juga, taip \"tambah ke kalendar\" bersama-sama hari dan masanya.");

    /// <summary>12-25: something was told about an entry, and nothing is changed by it.</summary>
    public static string T258(string line) => PromptLanguage.A($"知道了，日历没有动。这条还是：{line}。要改它，或者要加别的，就说哪天、几点。",
        $"OK. Nothing was changed. It is still: {line}. To change it, or to add something, say the day and the time.",
        $"Baik. Tiada apa-apa diubah. Masih: {line}. Untuk mengubahnya, atau menambah perkara lain, nyatakan hari dan masanya.");
}
