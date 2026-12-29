using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// A sentence that puts the last change right says what it should have been from the start (12-28): "no sorry same day but 11", 「算了四点半就好」 behind "until five", "hmm no just keep the shift, move badminton to
// sunday afternoon" behind a swap. What it leaves unsaid is as it was BEFORE that change, not as the change left it, so the sentence is written out in full at the head of the turn: the day, the beginning and the end.
// And days that are counted from a thing that is named: "the day after the final", 「面试前一天晚上」, "before the stats exam" of a task, "pushed to the next day", "next tuesday" of a thing that is on this one.

public static partial class FrameMessages
{
    /// <summary>"no deadline", of a task that waits.</summary>
    public static string T448(string title) => PromptLanguage.A($"「{Shown(title)}」不设截止了，还在待确认里。", $"\"{Shown(title)}\" has no deadline now; still waiting to be confirmed.", $"\"{Shown(title)}\" kini tiada tarikh akhir; masih menunggu pengesahan.");

    /// <summary>"move the choir... actually never mind".</summary>
    public static string T449() => PromptLanguage.A("好，什么都没有改。", "Okay, nothing was changed.", "Baik, tiada apa-apa yang diubah.");
}

public sealed partial class CogniCustosRuntime
{
    /// <summary>The first turn of the sentence before this one.</summary>
    private int _sentenceBefore = -9;

    private const string FbNumberEn = @"(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)";

    private static readonly Regex
        FbNo = new(@"^\W*(?:(?:h+m+|uh+|um+|er+|oh|ah|ok(?:ay)?|so|well|ugh|lol|hey|and|but)\b[,.\s]*)*(?:(?:no+|nah|nope|wait|sorry|oops|scratch\s+that|my\s+bad|actually|i\s+mean|i\s+meant)\b[,.!\s]*)+"
            + @"|^\W*(?:(?:诶|哎呀?|啊|哦|噢|嗯|呃|额|那个|等等|等下|等一下|好吧)[,，\s]*)*(?:(?:不对|不是|不不+|错了|说错了?|搞错了?|弄错了?|记错了?|算了|不好意思|抱歉|还是)[,，。！!\s]*)+", Loose),
        FbOnly = new(@"\b(?:just|only)\b|只", Loose),
        FbKeeps = new(@"\b(?:keep|leave|stays?|as\s+(?:it\s+)?(?:is|was))\b|别动|不动|不变|照旧|不用动|不用改|不改|别改|留着", Loose),
        FbEnough = new(@"\b(?:just|only|till?|until|til|enough|will\s+do|is\s+fine|is\s+ok(?:ay)?)\b|只|就好|就行|就够|就可以", Loose),
        FbHourOnly = new(@"^(?:(?:just|only|make\s+it|it['’]?s|its|till?|until|til|to|at|by|end(?:s|ing)?(?:\s+it)?|then|go\s+with)\s+)*(?<h>(?:half\s+(?:past\s+)?|quarter\s+(?:to|past)\s+)?(?:\d{1,2}(?:[:.]\d{2})?|" + FbNumberEn + @"(?:\s+thirty)?)(?:\s*(?:am|pm))?|noon|midnight)(?:\s+(?:is|fine|enough|ok(?:ay)?|good|will|do|instead|then|pls|please|tho(?:ugh)?))*\W*$"
            + @"|^(?:只|就|到|改成|改到|弄到|定在|写|是|还是|那|用)*\s*(?<h>(?:早上|上午|中午|下午|傍晚|晚上|今晚)?(?:\d{1,2}[:：]\d{2}|(?:\d{1,2}|十[一二]?|[一二两三四五六七八九])点(?:半|一刻|三刻|[一二三四五]?十?[一二三四五六七八九]?分?|\d{1,2}分?)?))(?:钟)?(?:就好了?|就行了?|就够了?|就可以了?|结束|为止|吧|好了|行了|也行|差不多|了)*\W*$", Loose),
        FbEndOnly = new(@"\b(?:only|just)\s+(?:(?:change|move|make|it['’]?s|its|mean|meant)\s+)*the\s+end(?:ing)?(?:\s+time)?\b|\bthe\s+end\s+(?:only|not\s+the\s+start)\b|\bi\s+mean[t]?\s+the\s+end\b|\bend\s+time\s+only\b"
            + @"|(?:只|就)(?:是|有|要|改|动|把|能|想)*(?:它的?|那个的?)?(?:结束|散场|下课|收尾)|是(?:指|说)?结束(?:时间)?|结束(?:时间)?(?:改|动)?就(?:行|好)", Loose),
        FbSameDay = new(@"\bsame\s+day\b|同一[天日]|当天|(?:还是)?(?:那|原来那?)天|(?:日子|日期)不(?:变|动|改)", Loose),
        FbBack = new(@"还是|原来|\b(?:back|after\s+all|as\s+it\s+was|stay|keep)\b", Loose),
        FbHalf = new(@"(?<am>早上|上午|\bmorning\b)|(?<pm>下午|\bafternoon\b)|(?<eve>晚上|傍晚|\b(?:evening|night|tonight)\b)", Loose),
        FbExtend = new(@"^\W*(?:(?:pls|please|can\s+(?:yo)?u|could\s+(?:yo)?u)\s+)*(?:extend\s+(?<x>.{3,40}?)|(?<x>.{3,40}?)\s+(?:(?:is|was|gets?|got|will\s+be|to\s+be)\s+)?extend(?:ed|s)?(?:\s+it)?)\s+(?:till?|until|til|to)\s+(?<h>\S.{0,14}?)\s*(?:pls|please|thanks|thx)?[.!]*\s*$", Loose),
        FbNoDay = new(@"\b(?:no|without\s+an?y?|remove\s+the|drop\s+the|doesn['’]?t\s+(?:have|need)\s+an?y?)\s+(?:due\s+dates?|deadlines?|last\s+day)\b|不(?:用|要|需要)?设(?:置)?(?:任何)?(?:截止|期限)(?:日期|时间)?|(?:没有?|不用|不要|不需要|取消|去掉)(?:截止|期限|最后期限|deadline|ddl)(?:日期|时间|日)?|(?:哪天|什么时候|几时|随时)(?:做|弄|买|交)?都(?:行|可以)", Loose),
        FbSomeDay = new(@"\b(?:some\s*time|some\s?day|whenever|no\s+rush|no\s+hurry|when\s+i\s+(?:can|have\s+time))\b|不急|没那么急|有空(?:再|就|的?时候)|哪天都行|随便哪天|随时都行|什么时候都行", Loose),
        FbNever = new(@"^(?<a>.{3,60}?)[\s,，.。…]+(?:(?:oh|no|wait|hmm+|actually|you\s+know\s+what|哦|不|啊|唉|哎|还是|等等)[\s,，.。…]*)*(?:never\s*mind|nvm|nm|forget\s+(?:it|that)|scratch\s+that|算了(?:不(?:改|动|用|要|加)了?)?|当我没说|不(?:改|动|用|加)了)\W*$", Loose),
        FbAfterEn = new(@"\b(?:day|morning|afternoon|evening|night)\s+after\s+(?<x>" + NtThing + ")", Loose),
        FbAfterZh = new(@"(?<x>[\u4e00-\u9fffA-Za-z0-9 ]{1,12}?)(?:考完|结束|搞定|完)?(?:了|之后|以后|后)?的?(?:第二天|次日|后一天|隔天|转天)", Loose),
        FbNextDay = new(@"\b(?:the\s+)?(?:next|following)\s+day\b|\bthe\s+day\s+after\b(?!\s+(?:tomorrow|the|my|our|that|this|\w+day))|第二天|次日|隔天|(?<!大)后一天", Loose),
        FbNextWeekday = new(@"\bnext\s+(?:week\s+)?(?:mon|tue|wed|thu|fri|sat|sun)|下个?(?:周|星期|礼拜)[一二三四五六日天]", Loose),
        FbBeforeIt = new(@"^(?<a>.+?)[,，]?\s*(?:due\s+)?(?:right\s+)?before\s+(?<x>[^,]{2,60}?)\W*$|^(?<a>.+?)[,，]?\s*(?:在)?(?<x>[^,，]{2,40}?)(?:之前|以前|前)(?:截止|完成|做完|交)?\W*$", Loose),
        FbTillEn = new(@"\b(?:finish(?:es|ed|ing)?|ends?|ending|ended|wraps?\s+up|(?:is|be|are)\s+(?:over|done)|(?:till?|until|til)(?!\s+(?:later|late|then|now|next|further)\b)|extend(?:ed|s)?|cut\s+short)\b", Loose),
        FbTillZh = new(@"结束|散场|下课|收工|延长|拉长|加长|拖长|(?:开|上|打|练|弄|做|玩|排|吃|聊|忙)到", Loose),
        FbFromEn = new(@"\b(?:start(?:s|ing|ed)?|begin(?:s|ning)?|from|move|moved|shift(?:ed)?\s+to|push(?:ed)?)\b|开始|改到|挪到|推到|换到|从", Loose),
        FbReminder = new(@"\b(?:my|the|a|own|that|its)\s+(?:own\s+)?(?:reminders?|alert|notification)\b|提醒", Loose),
        FbHalfDone = new(@"\bhalf\b|\bpart(?:ly|ially|\s+of)?\b|\bnot\s+(?:all|fully|yet|done|finished)\b|\balmost\b|\bnearly\b|一半|部分|还没|没(?:做|写|弄|交)完|快(?:做|写|弄)?(?:完|好)了|差(?:一)?点", Loose),
        FbBecause = new(@"^\W*(?:因为|because|cuz|coz|cos|since)\b?", Loose),
        FbAdds = new(@"\b(?:add|put\s+in|put\s+down|schedule|book\s+in)\s+(?:an?\s+|the\s+|my\s+)?(?<x>[A-Za-z][A-Za-z'’ ]{2,30}?)\s+(?:(?:on|for|this|next)\s+)*(?=(?:mon|tue|wed|thu|fri|sat|sun|today|tomorrow|tonight|at\b|\d))", Loose),
        FbTakesAlong = new(@"^\W*(?:(?:记得|要|还|也|再|对了|哦|嗯|那|得)[，,\s]*)*带(?:上|着|好|个|点|一个)?(?<x>[^，,。？?！!\n]{1,10}?)(?:哦|啊|吧|哈|去)?\W*$|^\W*(?:(?:and|also|oh|ok(?:ay)?|remember\s+to|need\s+to)[,\s]+)*bring\s+(?:(?:the|my|a|an|some|along)\s+)*(?<x>[^,.?!\n]{2,30}?)\W*$", Loose),
        FbPerson = new(@"[他她你我]|妈|爸|哥|姐|弟|妹|爷|奶|公|婆|舅|姨|叔|伯|姑|朋友|同学|室友|舍友|同事|老师|队友|组员|组长|孩子|小孩|儿子|女儿|老婆|老公|男友|女友|对象|狗|猫|^[小阿老][\u4e00-\u9fff]$|大家|\b(?:mum|mom|dad|brother|sister|friends?|roommate|housemate|flatmate|cousin|aunt|uncle|grand\w+|kids?|son|daughter|wife|husband|girlfriend|boyfriend|partner|him|her|them|dog|cat|team|classmates?)\b|^[A-Z][a-z]+$", RegexOptions.CultureInvariant),
        FbAgain = new(@"(?:再|重新?|另)(?:约|来|排|定|订)|同一(?:个)?时间|时间(?:也|都|就|还是)?(?:一样|照旧|不变|相同)|一样的?时间|\b(?:rebook|book\s+(?:it\s+)?again|same\s+time)\b", Loose),
        FbQuarters = new(@"\b(?:half|quarter)\s+(?:past|to|after)\s+(?:\d{1,2}|" + FbNumberEn + @")\b", Loose),
        FbHourWord = new(@"(?<b>\b(?:at|till?|until|til|to|by|from|but|only|just|it)\s+)(?<h>" + FbNumberEn + @")\b(?!\s+(?:hours?|hrs?|minutes?|mins?|days?|weeks?|more|of|people|ppl|times?|thirty))", Loose),
        FbClock = new(@"(?:(?<![\d./:-]|\b(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)\w*\.?\s+)|(?<![\d./:-])(?=\d{1,2}(?:[:.]\d{2})?\s*[ap]\.?m\b))(?<h>\d{1,2})(?:[:.：](?<m>\d{2}))?(?!\d|[/:-]\d|[点點月日号个天周小分]|\s*(?:hours?|hrs?|h|minutes?|mins?|days?|weeks?|%|st|nd|rd|th|people|ppl|times?|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)\w*)\b)"
            + @"|(?<h>\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点點](?!心|名|击|评|开(?!始|会|课|考|门|场|车|工|饭|幕|学|赛|演|拍|打)|菜|赞|外卖)(?:钟|整)?(?:(?<half>半)|(?<q>[一三])刻|(?<m>\d{2}|[一二三四五]?十[一二三四五六七八九]?|零[一二三四五六七八九])\s*分?)?", Loose),
        FbNewTask = new(@"^\s*(?:Add\s+a\s+task\s*[:：]|加个任务\s*[:：])\s*\S", Loose),   // a sentence of a reading that puts down another thing
        FbMoves = new(@"\b(?:move|moved|push|pushed|shift|shifted|reschedule|change|postpone|swap)\b|改|挪|移|推|换", Loose);

    /// <summary>The change of the sentence before this one, written or only shown.</summary>
    private (string Title, string Was, string Now, bool Task)? FbLast()
    {
        (string Title, string Was, string Now, bool Task, int Turn)? done = _lastAtOnce is { } a && a.Turn >= _sentenceBefore && Gate.Get(a.Id) is { Status: ProposalStatus.Approved, UndoneAt: null } p ? (a.Title, a.Was, a.Now, p.Target == BuiltinTools.TargetTasksUpdate, a.Turn) : null;
        (string Title, string Was, string Now, bool Task, int Turn)? shown = _cardShown is { } s && s.Turn >= _sentenceBefore && Gate.Get(s.Id) is { Status: ProposalStatus.Pending } ? (s.Title, s.Was, s.Now, s.Task, s.Turn) : null;
        return (done, shown) switch
        {
            ({ } d, { } w) => d.Turn >= w.Turn ? (d.Title, d.Was, d.Now, d.Task) : (w.Title, w.Was, w.Now, w.Task),
            ({ } d, null) => (d.Title, d.Was, d.Now, d.Task),
            (null, { } w) => (w.Title, w.Was, w.Now, w.Task),
            _ => null,
        };
    }

    /// <summary>The hour these words say; a bare one is taken in the half that lies nearest to the hour it is compared with.</summary>
    private static TimeOnly? FbHourIn(string words, TimeOnly near, TimeOnly? after = null)
    {
        var plain = FbQuarters.Replace(OneSpelling.Of(words), m => RelativeDates.SpelledOut(m.Value, DateTime.Today));
        plain = FbHourWord.Replace(plain, m => m.Groups["b"].Value + (Array.IndexOf(ChNumber.Split('|'), m.Groups["h"].Value.ToLowerInvariant()) is >= 0 and var word ? (word + 1).ToString(CultureInfo.InvariantCulture) : m.Groups["h"].Value));
        if (Regex.IsMatch(plain, @"\bnoon\b|正午", Loose)) return new TimeOnly(12, 0);
        var all = FbClock.Matches(plain);
        if (all.Count == 0) return null;
        var hit = after is null ? all[0] : all[^1];
        int? Number(Group g) => !g.Success ? null : int.TryParse(g.Value, out var n) ? n : SpokenTimes.NumberIn(g.Value.TrimStart('零'));
        if (Number(hit.Groups["h"]) is not (>= 0 and <= 24 and var hour)) return null;
        var minute = hit.Groups["half"].Success ? 30 : hit.Groups["q"].Success ? hit.Groups["q"].Value == "三" ? 45 : 15 : Number(hit.Groups["m"]) ?? 0;
        if (minute > 59) return null;
        if (hour is 0 or > 12) return new TimeOnly(hour % 24, minute);
        var said = plain[Math.Max(0, hit.Index - 6)..Math.Min(plain.Length, hit.Index + hit.Length + 4)];
        var morning = new TimeOnly(hour % 12, minute);
        if (Regex.IsMatch(said, @"\d\s*a\.?m\b", Loose) || FbHalf.Match(words) is { Success: true } half && half.Groups["am"].Success) return morning;
        if (Regex.IsMatch(said, @"\d\s*p\.?m\b", Loose) || FbHalf.IsMatch(words)) return morning.AddHours(12);
        if (words.Contains("中午", StringComparison.Ordinal)) return hour is 11 ? morning : morning.AddHours(12);
        List<TimeOnly> fits = [.. new[] { morning, morning.AddHours(12) }.Where(t => after is not { } a || t > a)];
        return fits.Count == 0 ? null : fits.MinBy(t => Math.Abs((t - near).TotalMinutes > 720 ? 1440 - (t - near).TotalMinutes : (t - near).TotalMinutes));
    }

    /// <summary>The sentence as it was typed, or what it comes to, counted from what stood there before the last change.</summary>
    private async Task<string> FbTypedAsync(string said, CancellationToken ct)
    {
        _forgetOf = null;
        var s = said.Trim();
        if (s.Length is < 2 or > 110 || s.Contains('\n') || Pressed(said) is not null || _textBefore is not null && !(NwReader && (EvSameDueZh.IsMatch(s) || EvSameDueEn.IsMatch(s)))) return said;
        var zh = s.Any(SearchTerms.IsCjk);
        if (GwHead(s, zh) is { } given)   // GivenWords.cs
        {
            // 「把看牙换成打电话，时间不变」: the one entry these words name, called by its own name (Everyday.cs)
            if (zh && NwReader && _ownHead is null && EvReplacesZh.Match(given) is { Success: true } other9 && other9.Groups["x"].Value is { } typed9 && (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && GwNames(typed9, a.Name)).Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var its9])
                given = _ownHead = $"把{its9}的名字改成{other9.Groups["y"].Value}";
            NoteMeant("by the talk before it, in full: " + given);
            return given;
        }

        if (NwReader && await ElNamedAsync(s, zh, ct).ConfigureAwait(false) is { } named9) { NoteMeant("by the talk before it, in full: " + named9); return named9; }   // EverydayLast.cs
        if (NwReader && CurrentFrame is { Title.Length: > 1 } asks9 && s.Length <= 60 && !s.Contains('?') && !s.Contains('？') && AkDaysOf(OneSpelling.Of(s)).Count == 0 && !HourSaid.IsMatch(s) && BareHourIn(s) is null)
        {
            // 「没有截止日期，想起来就去」, "no rush, whenever", to "when is it due?"
            if (asks9 is { IsTask: true, Waiting: "due" } && (FwNoDate.IsMatch(s) || FwNoDayNow.IsMatch(s) || FwKeepSo.IsMatch(s))) return zh ? "没有截止日期" : "no due date";
            // 「那就这样记着」, to "which day is it?": something to do without a last day
            if (asks9 is { IsTask: false, Waiting: "date" } && (FwNoDate.IsMatch(s) || FwKeepSo.IsMatch(s)))
            {
                var called9 = asks9.Title.Trim();
                _frame = null;
                return zh ? $"加个任务：{called9}，没有截止日期" : $"add a task: {called9}, no due date";
            }
        }

        if (NwReader && CurrentFrame is not { Waiting: not "none" })
        {
            // "what's next on the list", 「最急的是哪件」: the nearest deadline
            if (s.Length <= 40 && FwUrgent.IsMatch(s) && !Regex.IsMatch(s, @"\b(?:not|n['’]t|add|make|mark|move|pick|choose|two|three|top|questions?|chapters?|topics?)\b|不|加|改|挑|选|[两三四五几\d]\s*[个件条]|问题|章|知识点|考点", Loose)) return zh ? "最近的截止是哪个？" : "What is my next deadline?";
            // 「下周末有时间吗」, then 「那周日早上十点加个朋友见面」: the Sunday that was just looked at
            if (zh && Regex.IsMatch(s, "^那(?=周|星期|礼拜)")) s = "那，" + s[1..];
            if (InItsWeek(s) is var inWeek9 && inWeek9 != s) { NoteMeant("of the days that were just looked at: " + inWeek9); (said, s) = (inWeek9, inWeek9.Trim()); }
            // "do i have time to go to the shop before the movie on sat?", of a movie on the Saturday after the next one
            if ((FwBesideDay.Match(s) is { Success: true } besideA ? besideA : GwExceptDay.Match(s)) is { Success: true } beside9 && FtWeekday.Match(OneSpelling.Of(beside9.Groups["d"].Value)) is { Success: true } wd9 && FtWeekdayOf(wd9) is var day9 && FrameClock().Date is var now9
                && (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Waits && FbNames(beside9.Groups["x"].Value, a.Name)).DistinctBy(a => (a.Name.ToLowerInvariant(), a.At.Date.Date)).ToList() is [var its9] && its9.At.Date.Date is var on9 && on9.DayOfWeek == day9 && on9 > now9.AddDays(((int)day9 - (int)now9.DayOfWeek + 7) % 7) && on9 <= now9.AddDays(21))
            {
                s = s.Remove(beside9.Groups["d"].Index, beside9.Groups["d"].Length).Insert(beside9.Groups["d"].Index, zh ? DayText(on9, false) : "on " + on9.ToString("d MMMM", CultureInfo.InvariantCulture));
                NoteMeant("the day of the thing that is named: " + s);
                said = s;
            }
            // 「到一点吧」, of an evening that begins at eight and waits: one in the night
            if (FwTill.Match(s) is { Success: true } till9 && CwCards(1) is [{ Item: { Kind: "block", Start: { Hour: >= 17 } from9 } card9 }] && till9.Groups["h"].Value is var hour9 && FbHourIn(hour9.Any(SearchTerms.IsCjk) ? hour9 : "at " + hour9, from9, from9) is null && Regex.IsMatch(hour9, @"\d|[一二两三四五六七八九十]|mid|half", Loose))
            {
                var night = FwNight(card9.Title, hour9, zh, FbHourIn(hour9.Any(SearchTerms.IsCjk) ? hour9 : "at " + hour9, new TimeOnly(1, 0)));
                NoteMeant("into the night: " + night);
                return night;
            }
        }
        // 「统计学考试提醒提前两天」: the reminder, and not the exam
        if (zh && Regex.Match(s, @"^(?<x>[^，,。？?]{2,16}?)的?提醒(?:也|再|就|要)?(?:提前|提早|早)(?<n>[\d一二两三四五六七八九十半]+个?半?(?:分钟|小时|钟头|钟|天))\W*$", Loose) is { Success: true } lead) return $"{lead.Groups["x"].Value}提前{lead.Groups["n"].Value}提醒我";
        if (Regex.Match(s, @"^(?:(?:pls|please|can\s+(?:yo)?u|and|ok(?:ay)?)\s+)*(?:put|set|make|move|give)\s+(?:my\s+|the\s+)?(?<x>[^,.?!]{3,30}?)\s+reminder\s+(?<n>(?:\d+|an?|half\s+an|one|two|three)\s*(?:hours?|minutes?|mins?|days?))\s+(?:before|early|earlier|ahead)\W*$", Loose) is { Success: true } leadEn) return $"remind me {leadEn.Groups["n"].Value} before {leadEn.Groups["x"].Value}";
        if (await EvWeekOfAsync(s, zh, ct).ConfigureAwait(false) is { } week9) { NoteMeant("the week it is in: " + week9); return week9; }   // EverydayPlus.cs
        if (await EvOnThingDayAsync(s, zh, ct).ConfigureAwait(false) is { } onDay9) { NoteMeant("the day it is on: " + onDay9); (s, said) = (onDay9, onDay9); }
        if (await FbEveAsync(s, zh, ct).ConfigureAwait(false) is { } eve) return eve;
        // "and is anything on saturday or can i be a vegetable": what is asked of the day stands in front
        if (Regex.Match(s, @"^(?:and\s+|so\s+|ok\s+)*(?<q>(?:is\s+(?:there\s+)?(?:any(?:thing)?|something)|do\s+i\s+have\s+(?:anything|something)|have\s+i\s+got\s+(?:anything|something))\b[^,.?!]{2,40}?)[,\s]+or\s+(?:can|could|am|may|should|is\s+it)\s+(?:i\b|we\b|ok|fine)[^.?!]{2,50}[?!.]*$", Loose) is { Success: true } before8 && SaysDay(before8.Groups["q"].Value)) return before8.Groups["q"].Value.Trim() + "?";
        // 「那发简历的事别让我忘了」, of something that is there: it was told "never mind, I have it in mind" (12-28)
        if (FbForget.Match(s) is { Success: true } keep && keep.Groups["x"].Value.Trim() is { Length: > 1 } of9 && (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => FbNames(of9, a.Name)).DistinctBy(a => (a.Name.ToLowerInvariant(), a.At.Date.Date)).ToList() is [var known8]) { _forgetOf = known8.Name; return said; }
        // "part time shift extend till 1": the end
        if (FbExtend.Match(s) is { Success: true } longer && !Regex.IsMatch(longer.Groups["x"].Value, @"\b(?:it|deadline|due)\b", Loose) && FbHourOnly.IsMatch(longer.Groups["h"].Value)
            && (await PaAllAsync(ct).ConfigureAwait(false)).Where(x => FbNames(longer.Groups["x"].Value, x.Name)).ToList() is [{ Task: false } its0] && NowOf(its0) is var (on0, s0, e0) && TimeOnly.TryParse(s0, CultureInfo.InvariantCulture, out var begins) && TimeOnly.TryParse(e0, CultureInfo.InvariantCulture, out var ends) && FbHourIn(longer.Groups["h"].Value, ends, begins) is { } until)
        {
            var whole = $"Move {its0.Name} to {on0.ToString("d MMMM", CultureInfo.InvariantCulture)} {begins:HH:mm}-{until:HH:mm}.";
            NoteMeant("its end only: " + whole);
            return whole;
        }
        if (DpAsks.IsMatch(DpPolite.Replace(s, string.Empty)) || FbLast() is not { Task: false } last || CwHours(last.Was) is not ({ } a1, { } a2) || CwHours(last.Now) is not ({ } b1, { } b2) || AkDaysOf(last.Was) is not [var dw, ..] || AkDaysOf(last.Now) is not [var dn, ..]) return said;
        var no = FbNo.Match(s);
        var rest = (no.Success ? s[no.Length..] : s).Trim();
        if (rest.Length == 0) return said;
        string Whole(string title, DateTime day, TimeOnly from, TimeOnly till) => zh ? $"把{title}改到{DayText(day, false)} {from:HH:mm}-{till:HH:mm}。" : $"Move {title} to {day.ToString("d MMMM", CultureInfo.InvariantCulture)} {from:HH:mm}-{till:HH:mm}.";
        string Told(string whole) { NoteMeant("put right, counted from what stood there before: " + whole); return whole; }
        var others = _withLast.Where(w => _lastAtOnce is { } l && l.Title == last.Title && w.Title != last.Title && Gate.Get(w.Id) is { Status: ProposalStatus.Approved, UndoneAt: null }).ToList();
        // two were changed (a swap), and only one of them is to be: the other goes back
        if (others.Count == 1 && l0(last.Title) is var n1 && l0(others[0].Title) is var n2 && (n1 || n2) && (FbOnly.IsMatch(s) || FbKeeps.IsMatch(s)))
        {
            List<string> made = [];
            var (gone, moved, backFirst) = (false, false, true);
            foreach (var (title, was, named) in new[] { (others[0].Title, others[0].Was, n2), (last.Title, last.Was, n1) })
            {
                if (CwHours(was) is not ({ } w1, { } w2) || AkDaysOf(was) is not [var day0, ..]) return said;
                var clause = Regex.Split(rest, @"[,，;；。.]|\s+(?:and|but)\s+", Loose).FirstOrDefault(c => FbNames(c, title)) ?? string.Empty;
                var days = AkDaysOf(OneSpelling.Of(clause));
                var hour = named ? FbHourIn(clause, w1) : null;
                if (!named || FbKeeps.IsMatch(clause) && days.Count == 0 && hour is null) { made.Add(Whole(title, day0, w1, w2)); (gone, backFirst) = (true, !moved); continue; }
                if (days.Count > 1 || days.Count == 0 && hour is null) return said;
                var at = hour ?? w1;
                if (hour is null && FbHalf.Match(clause) is { Success: true } half && !(half.Groups["am"].Success ? w1.Hour < 12 : half.Groups["pm"].Success ? w1.Hour is >= 12 and < 18 : w1.Hour >= 17)) return said;
                made.Add(Whole(title, days is [var d] ? d : day0, at, at.Add(w2 - w1)));
                moved = true;
            }

            if (gone && moved) return Told(string.Join(zh ? string.Empty : " ", backFirst ? made : made.AsEnumerable().Reverse()));
        }

        if (others.Count > 0) return said;
        if (dw == dn && GwOnlyBy(s, a1, a2, b1, b2) is var (by1, by2)) return Told(Whole(last.Title, dw, by1, by2));
        var onlyEnd = dw == dn && a1 == b1 && a2 != b2;
        // 「算了四点半就好」 behind "until five": the end again
        if (onlyEnd && FbHourOnly.Match(rest) is { Success: true } hourOnly && (no.Success || FbEnough.IsMatch(rest))) return Told(zh ? $"把{last.Title}的结束时间改到{hourOnly.Groups["h"].Value}。" : $"Make {last.Title} end at {hourOnly.Groups["h"].Value}.");
        // "only the end pls", 「是只有结束时间提早到十一点」 behind a change of the whole
        if (FbEndOnly.IsMatch(rest) && FbNames(rest, last.Title) | !Regex.IsMatch(rest, @"[""「]", Loose))
        {
            if (FbHourIn(rest, a2, a1) is { } till && till > a1) return Told(Whole(last.Title, dw, a1, till));
            if (a1 != b1 && b1 > a1) return Told(Whole(last.Title, dw, a1, b1));
            if (onlyEnd) return Told(Whole(last.Title, dw, a1, b2));
        }

        if (!no.Success) return said;
        // "no sorry same day but 11", behind a change of the day
        if (dw != dn && FbSameDay.IsMatch(rest))
        {
            var from = FbHourIn(rest, b1) ?? (a1 != b1 ? b1 : a1);
            return Told(Whole(last.Title, dw, from, from.Add(a2 - a1)));
        }

        // 「不对 后天要兼职 还是明天」: back on the day it was
        if (dw != dn && AkDaysOf(OneSpelling.Of(rest)) is { Count: > 0 } back && back[^1] == dw && (back.Count == 1 || FbBack.IsMatch(said)) && FbHourIn(rest, b1) is null && !FbKeeps.IsMatch(rest)) {
            // behind a swap its new hour was the other one's: it stands again as it did
            var newHour = a1 != b1 && back.Count == 1 && !FbBack.IsMatch(said) && !(_talkSoFar is [.., { } swapped8] && FtSwap.IsMatch(swapped8.Said));
            return Told(Whole(last.Title, dw, newHour ? b1 : a1, newHour ? b2 : a2));
        }

        return said;

        bool l0(string title) => FbNames(rest, title);
    }

    /// <summary>The part of the sentence that speaks of that thing; all of it when it is not found.</summary>
    private static string FbClause(string said, string title) => title.Length < 2 ? said : Regex.Split(said, @"[,，;；。.\n]|\s+(?:and|also|then|plus)\s+|还有|另外|顺便|然后", Loose).FirstOrDefault(c => SharedWith(c, title, title.Any(SearchTerms.IsCjk)).Length > (title.Any(SearchTerms.IsCjk) ? 1 : 3)) ?? said;

    /// <summary>These words name that thing, in part or in the other language.</summary>
    private static bool FbNames(string words, string title) => NamedIn(words, title, strict: false) > 0 || SharedWith(words, title, title.Any(SearchTerms.IsCjk)).Length > (title.Any(SearchTerms.IsCjk) ? 1 : 3) || OtherTongue.Names(words, [title]);

    /// <summary>The thing that is there and is not to be forgotten; asked for in this very sentence.</summary>
    private string? _forgetOf;

    private static readonly Regex
        FbForget = new(@"^\W*(?:(?:那|对了|还有|哦|嗯|so|and|also|ok(?:ay)?|oh)[,，\s]*)*(?:(?<x>[^，,。]{2,20}?)(?:的?(?:这件|那件)?事)?(?:可)?(?:别|不要|千万别|不能|不许)让我(?:给)?忘(?:了|掉|记)?|(?:do\s*n['’]?t|dont|do\s+not|never)\s+let\s+me\s+forget\s+(?:about\s+)?(?<x>[^,.]{3,40}?))(?:\s*(?:please|pls|啊|哈|哦|好吗|吧))?\W*$", Loose),
        FbEveBefore = new(@"^(?<x>.{0,20}?)\W*(?:的)?(?:前|头)(?:一)?(?:晚上?|[天日](?:的)?(?:晚上|傍晚))(?:能不能|能|可以|可不可以|也|再|就|帮我|要)*提醒(?:一下|我|我一下|一声)*(?:吗|么|嘛|不|吧|可以吗|行吗|好吗)?\W*$"
            + @"|^\W*(?:(?:and|also|ok(?:ay)?|so|then|pls|please|can\s+(?:yo)?u|could\s+(?:yo)?u)\s+)*(?:remind\s+me|give\s+me\s+a\s+reminder|i\s+(?:want|need)\s+a\s+reminder)(?:\s+(?:about|of)\s+(?:it|that|this|(?<x>.{3,30}?)))?\s+(?:on\s+)?the\s+(?<e>night|evening)\s+before(?:\s+(?<x>(?!that|it\b)\S.{2,30}?))?\s*(?:too|as\s+well|please|pls)?\W*$"
            // "ok add a reminder the day before", 「前一天加个提醒」: no part of the day was said, so the hour is asked
            + @"|^\W*(?:(?:and|also|ok(?:ay)?|so|then|pls|please|can\s+(?:yo)?u|could\s+(?:yo)?u)\s+)*(?:add|set|put|make|create|pop)\s+(?:in\s+)?(?:me\s+)?a\s+reminder(?:\s+(?:for|about|of)\s+(?:it|that|this|(?<x>.{3,30}?)))?\s+(?:on\s+|for\s+)?the\s+(?<e>day|night|evening|morning)\s+before(?:\s+(?<x>(?!that|it\b)\S.{2,30}?))?\s*(?:too|as\s+well|please|pls)?\W*$"
            + @"|^(?<x>.{0,20}?)\W*(?:的)?(?:前|头)一?(?<e>天)(?:帮我|给我|再|也)*(?:加|设|放|弄)(?:一?个|一?条)?提醒(?:吧|一下)?\W*$", Loose);

    /// <summary>"and remind me the night before", behind a thing or with its name: "&lt;thing&gt; reminder" on the day before it, as a sentence that says all; the hour is asked. Null when it is not so.</summary>
    private async Task<string?> FbEveAsync(string said, bool zh, CancellationToken ct)
    {
        // "remind me two days before", 「提前两天提醒我」: a reminder of its own on that day (Around.cs)
        var ahead9 = ArDaysAhead.Match(said);
        if ((ahead9.Success ? ahead9 : FbEveBefore.Match(said)) is not { Success: true } m || CurrentFrame is { Waiting: not "none" } && !ahead9.Success) return null;
        var all = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => a.At.Date.Date > FrameClock().Date && a.At.Date.Year < 9999).ToList();
        var x = m.Groups["x"].Success ? Regex.Replace(m.Groups["x"].Value, @"^(?:的?那个|这个|那个|它)$|的?那个$|^(?:我的?|my|the)\s*", string.Empty, Loose).Trim() : string.Empty;
        var its = x.Length > 1 ? all.Where(a => FbNames(x, a.Name)).ToList() : _talkSoFar.Count > 0 ? all.Where(a => _talkSoFar[^1].Answer.Contains(FrameMessages.Shown(a.Name), StringComparison.OrdinalIgnoreCase)).ToList() : [];
        if (its.DistinctBy(a => (a.Name.ToLowerInvariant(), a.At.Date.Date)).ToList() is not [var one]) return null;
        var many9 = ahead9.Success ? ArCount(m.Groups["n"].Value) * (Regex.IsMatch(m.Groups["u"].Value, "周|星期|礼拜|week", Loose) ? 7 : 1) : 1;
        if (many9 is < 1 or > 60) return null;
        var day = one.At.Date.Date.AddDays(-many9);
        if (day < FrameClock().Date || one.Name.Contains("提醒", StringComparison.Ordinal) || one.Name.Contains("reminder", StringComparison.OrdinalIgnoreCase)) return null;
        var half = (ahead9.Success ? "day" : m.Groups["e"].Value.ToLowerInvariant()) switch { "day" or "天" => string.Empty, "morning" => zh ? "早上" : " morning", _ => zh ? "晚上" : " evening" };
        if (ahead9.Success) half = zh ? "全天" : ", all day";
        var whole = zh ? $"加{one.Name}提醒，{DayText(day, false)}{half}。" : $"Add {one.Name} reminder on {day.ToString("d MMMM", CultureInfo.InvariantCulture)}{half}.";
        if (ahead9.Success) _ownHead = whole;
        NoteMeant($"a reminder of its own, {(many9 == 1 ? "the day" : many9 + " days")} before: " + whole);
        return whole;
    }

    /// <summary>"make it brunch", of a coffee at half past ten: it is at that hour already, so only the name is meant.</summary>
    private static bool FbMealHour(string meal, TimeOnly at) => meal.ToLowerInvariant() switch
    {
        "breakfast" or "早饭" or "早餐" => at.Hour is >= 6 and < 11,
        "brunch" => at.Hour is >= 9 and < 13,
        "lunch" or "午饭" or "午餐" => at.Hour is >= 11 and < 15,
        "dinner" or "supper" or "晚饭" or "晚餐" => at.Hour is >= 17 and < 22,
        _ => false,
    };

    /// <summary>"move the choir... actually never mind": what was begun is not done.</summary>
    private bool FbNothing(string said) => said.Length <= 90 && !said.Contains('\n') && CurrentFrame is not { Waiting: not "none" } && FbNever.Match(said.Trim()) is { Success: true } never && !AsksByForm(never.Groups["a"].Value)
        && !Regex.IsMatch(never.Groups["a"].Value, @"^\W*(?:no+|nah|ok(?:ay)?|hmm+|oh|不|好|嗯|哦|那)\W*$", Loose) && (FbMoves.IsMatch(never.Groups["a"].Value) || Regex.IsMatch(never.Groups["a"].Value, @"\b(?:add|put|remind|delete|cancel|set|book)\b|加|删|取消|提醒|排", Loose));

    /// <summary>「不设截止了」, "stamps no deadline": the task that waits and is meant.</summary>
    private Proposal? FbNoDayOf(string said)
    {
        if (said.Length > 50 || said.Contains('\n') || !FbNoDay.IsMatch(said) || CurrentFrame is { Waiting: not "none" }) return null;
        var waits = Gate.Pending().Where(p => p.Target == BuiltinTools.TargetTasksAdd && Field(p.Payload, "title") is { Length: > 1 } its && (FbNames(said, its) || _talkSoFar.TakeLast(3).Any(t => t.Answer.Contains(FrameMessages.Shown(its), StringComparison.OrdinalIgnoreCase)))).Reverse().ToList();
        return waits.FirstOrDefault(p => FbNames(said, Field(p.Payload, "title"))) ?? (FbNoDay.Replace(said, " ") is var left && !Regex.IsMatch(left, @"\b(?:add|new|also|and|another)\b|加|再|另|新", Loose) && ContentOf(left).Length < 4 && waits.Count > 0 ? waits[0] : null);
    }

    private ChatReply FbWithoutDay(Proposal card)
    {
        var title = Field(card.Payload, "title");
        if (Field(card.Payload, "due").Length == 0) return FrameReply(FrameMessages.T448(title));
        var changed = (System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(card.Payload) ?? []).ToDictionary(p => p.Key, p => (object?)p.Value);
        changed["due"] = null;
        var note = PromptLanguage.L($"不设截止了（{AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code)}）", $"No deadline now ({AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code)})", $"Tiada tarikh akhir kini ({AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code)})");
        return ((ApprovalGate)Gate).Revise(card.Id, [new Change(card.Target, System.Text.Json.JsonSerializer.Serialize(changed))], null, note).Ok ? FrameReply(FrameMessages.T448(title)) : FrameReply(FrameMessages.T22());
    }

    /// <summary>The days a reading has are put right where the words count them from a thing that is named.</summary>
    private Meaning FbDays(Meaning read, string said, List<MeaningLine> lines)
    {
        read = FtDays(read, said, lines);   // FromTalk.cs
        if (read.Kind != MeaningReader.Order || read.Say.Count is 0 or > 4 || said.Length > 220) return read;
        var zh = said.Any(SearchTerms.IsCjk);
        var known = lines.Where(l => l.Day is not null && l.Name.Length > 1).ToList();
        var typed = AkDaysOf(said);
        List<string> say = [.. read.Say.Select(x => x.Trim())];
        string? Verb(string x) => Regex.IsMatch(x, @"^Add\s+a\s+task\b", Loose) ? "task" : VerbOf(x.TrimEnd('.', '。'), x.Any(SearchTerms.IsCjk) && !Regex.IsMatch(x, "^(?:add|move|make|set)", Loose));
        var news = say.Count(x => Verb(x) is "add" or "task");
        for (var i = 0; i < say.Count; i++)
        {
            var one = say[i];
            var verb = Verb(one);
            var its = verb == "move" && NtSubject.Match(one) is { Success: true } subject ? known.Where(l => l.Name.Equals(subject.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList() : [];
            var own = DxNewOf(one) ?? string.Empty;
            var beside = known.Where(l => !l.Name.Equals(own, StringComparison.OrdinalIgnoreCase)).ToList();
            DateTime? day = null;
            var why = string.Empty;
            DateTime? DayOf(string x) => NtNamed(x, string.Empty, beside).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var on] ? on : null;
            if (verb == "add" && news == 1 && own.Length > 1 && FbNextWeekday.IsMatch(said) && AkDaysOf(one) is [var same9] && typed.Contains(same9) && known.Any(l => l.Name.Equals(own, StringComparison.OrdinalIgnoreCase) && l.Day!.Value.Date == same9)) (day, why) = (same9.AddDays(7), "the week after, for it is on that day already");
            else if (verb == "add" && Regex.Match(one, @"\b(?:right\s+)?after\s+(?<x>[^,.]{2,40}?)\W*$|紧接在(?<x>[^，,。]{1,20}?)后面", Loose) is { Success: true } behind && say.Where((x, j) => j != i).FirstOrDefault(x => Verb(x) == "add" && DxNewOf(x) is { Length: > 1 } first && first.Equals(behind.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } ahead9 && AkDaysOf(ahead9) is [var its9] && !NtHasHour(ahead9, FrameClock().Date)) (day, why) = (its9, "the day of the one before it");
            else if (verb is "add" or "task" && news == 1)
            {
                if ((zh ? FbAfterZh : FbAfterEn).Matches(said) is [{ } after] && DayOf(after.Groups["x"].Value) is { } d1) (day, why) = (d1.AddDays(1), "the day after it");
                else if ((zh ? NtDayOfZh : NtDayOfEn).Matches(said) is [{ } mark] && mark.Groups["b"].Success && mark.Groups["x"].Value.Trim().Length > 1 && DayOf(mark.Groups["x"].Value) is { } d2) (day, why) = (d2.AddDays(-1), "the day before it");
                else if (verb == "task" && FbBeforeIt.Match(one) is { Success: true } due && !WoAnyDay.IsMatch(due.Groups["x"].Value) && DayOf(due.Groups["x"].Value) is { } d3)
                {
                    var on = d3.AddDays(-1) >= FrameClock().Date ? d3.AddDays(-1) : d3;
                    say[i] = zh && !one.StartsWith("Add", StringComparison.OrdinalIgnoreCase) ? $"{due.Groups["a"].Value.TrimEnd('，', ',')}，{DayText(on, false)}截止。" : $"{due.Groups["a"].Value.TrimEnd(',', ' ')}, due {on.ToString("d MMMM", CultureInfo.InvariantCulture)}.";
                    _countedDays.Add(on);
                    _relDays.Add(on);
                    NoteMeant("the last day is the one before it: " + say[i]);
                    continue;
                }
                else if (verb == "task" && Regex.Match(said, zh ? @"(?<x>[\u4e00-\u9fffA-Za-z0-9]{2,12}?)(?:之前|以前|前)(?!一?[天晚])" : @"\bbefore\s+(?<x>" + NtThing + ")", Loose) is { Success: true } ahead && AkDaysOf(one) is [var read3] && DayOf(ahead.Groups["x"].Value) is { } d4 && read3 != d4 && read3 != d4.AddDays(-1) && read3.DayOfWeek == d4.DayOfWeek && !typed.Contains(read3)) (day, why) = (d4.AddDays(-1) >= FrameClock().Date ? d4.AddDays(-1) : d4, "the last day is the one before it");
            }
            else if (verb == "move" && its is [var stands])
            {
                if (typed.Count == 0 && FbNextDay.IsMatch(said) && AkDaysOf(one).Count > 0 && !((zh ? FbAfterZh : FbAfterEn).Match(said) is { Success: true } of && DayOf(of.Groups["x"].Value) is { } d5 && d5 != stands)) (day, why) = (stands.AddDays(1), "the day after the one it is on");
                // "the poster review: next Tuesday at 2:45" of one that is on that very Tuesday at four: the hour is what changes, the day stays (12-28)
                else if (AkDaysOf(one) is [var on] && on == stands && FbNextWeekday.IsMatch(said) && typed.Contains(on)
                         && !(NtHasHour(one, FrameClock().Date) && known.FirstOrDefault(l => l.Name.Equals(NtSubject.Match(one).Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && l.Day!.Value.Date == on)?.Start is { } was9 && FbHourIn(one, was9) is { } now9 && now9 != was9))
                    (day, why) = (on.AddDays(7), "the week after, for it is on that day already");
                // "Move Send CV to today, before Film night."
                else if (AkDaysOf(one).Count == 1 && Regex.Match(one, @"^(?<a>move\s+.+?),\s*(?:right\s+)?before\s+[^,]+\.?$|^(?<a>把.+?)，(?:在)?[^，]+(?:之前|前)。?$", Loose) is { Success: true } tail) say[i] = tail.Groups["a"].Value + (zh ? "。" : ".");
            }

            if (day is not { } to || AkDaysOf(one) is [var had] && had == to && !Regex.IsMatch(one, @"\bafter\b|后面|第二天", Loose)) { if (day is { } same) { _countedDays.Add(same); _relDays.Add(same); } continue; }
            var bare = Regex.Replace(one, @",?\s*(?:right\s+|straight\s+)?after\s+[^,]+?(?=\s+(?:on|at|from)\b|\s*[,.]|\s*$)|[，,]?\s*(?:紧接)?在[^，,。]+?(?:后面|之后|前面|之前)|第二天|的?前一天", string.Empty, Loose).Trim();
            while (WoAnyDay.Matches(bare) is { Count: > 1 } twice) bare = Regex.Replace(bare.Remove(twice[^1].Index, twice[^1].Length), @"[，,]\s*(?=[，,。.]|$)", string.Empty, Loose).Trim();
            var put = WoAnyDay.IsMatch(bare) ? NtPutDay(bare, to) : bare.Any(SearchTerms.IsCjk) && !bare.StartsWith("Add", StringComparison.OrdinalIgnoreCase) ? $"{bare.TrimEnd('。', '.')}，{DayText(to, false)}。" : $"{bare.TrimEnd('.')} on {to.ToString("d MMMM", CultureInfo.InvariantCulture)}.";
            _countedDays.Add(to);
            _relDays.Add(to);
            NoteMeant($"{why}: {put}");
            say[i] = put;
        }

        // the half of an hour that was taken from the thing named beside it: "stats lecture cancelled so put a nap there", read as "at 8:30"
        for (var i = 0; i < say.Count; i++)
            if (Verb(say[i]) == "add" && !zh && NtBareEn.Matches(say[i]) is [{ } hour] && !Regex.IsMatch(say[i], @"\d\s*[ap]\.?m\b|\b(?:morning|afternoon|evening|noon|night)\b", Loose) && !HourSaid.IsMatch(said) && BareHourIn(said) is null
                && AkDaysOf(say[i]) is [var there] && FbHourIn(hour.Value, new TimeOnly(12, 0)) is { } h1 && known.Where(l => l.Day!.Value.Date == there && l.Start is { } st && st.Hour % 12 == h1.Hour % 12 && st.Minute == h1.Minute && FbNames(said, l.Name)).Select(l => l.Start!.Value).Distinct().ToList() is [var from])
                say[i] = say[i].Insert(hour.Index + hour.Length, from.Hour < 12 ? " am" : " pm");
        return say.SequenceEqual(read.Say) ? read : read with { Say = say };
    }

    private static readonly Regex FbStays = new(@"不变|照旧|还是|一样|不动|\b(?:same|still|stays?|as\s+(?:before|planned|it\s+(?:is|was)))\b", Loose);

    /// <summary>The hour that was read is the one that stands with the word for an end: "choir finishes early this week, 8.30"; not "my son naps until three. Let us say four."</summary>
    private static bool FbEndHour(string said, string hour, bool zh)
    {
        var noon = new TimeOnly(12, 0);
        if (FbHourIn(hour, noon) is not { } read) return false;
        var parts = Regex.Split(said, zh ? @"[，,。；;!！?？\s]+" : @"(?:[,;!?]|\.(?!\d))+\s*").Where(p => p.Trim().Length > 0).ToList();
        for (var i = 0; i < parts.Count; i++)
        {
            if (!(zh ? FbTillZh : FbTillEn).IsMatch(parts[i]) || FbStays.IsMatch(parts[i])) continue;
            var its = FbHourIn(parts[i], noon) ?? (i + 1 < parts.Count ? FbHourIn(parts[i + 1], noon) : null);
            if (its is { } h && h.Hour % 12 == read.Hour % 12 && h.Minute == read.Minute) return true;
        }

        return false;
    }

    /// <summary>What one order was read as, against a word of the sentence that cannot mean it.</summary>
    private Meaning FbRead(Meaning read, string said, List<MeaningLine> lines)
    {
        if (read.Kind != MeaningReader.Order || said.Length > 160) return read;
        var zh = said.Any(SearchTerms.IsCjk);
        if (read.Say is [{ } only])
        {
            var one = only.Trim();
            var verb = VerbOf(one.TrimEnd('.', '。'), one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^(?:add|move|make|set)", Loose));
            var name = NtSubject.Match(one) is { Success: true } subject ? subject.Groups["n"].Value.Trim() : string.Empty;
            // 「期末考提前到8点半开始了 结束时间没变」, read as its beginning alone, or with an end nobody said (12-28): from the hour that was said to the end it has
            if (verb == "move" && ChEndStays.IsMatch(said) && !ChNotTill.IsMatch(said) && !FwEndsAt.IsMatch(OneSpelling.Of(said)) && (name.Length > 1 ? name : read.Lean ?? string.Empty) is { Length: > 1 } called8 && Regex.Replace(called8, "的?(?:开始|结束)时间$", string.Empty, Loose) is var called9
                && known().Where(l => l is { Start: not null, End: not null, Due: false } && l.Name.Equals(called9, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => (l.Day, l.Start)).ToList() is [{ Start: { } s8, End: { } e8 } line8]
                && SaidInFull.LengthsOf(said).Count() == 0 && FbClock.Matches(OneSpelling.Of(said).Replace(line8.Name, " ", StringComparison.OrdinalIgnoreCase)).Count == 1 && FbHourIn(said, s8) is { } typed8 && typed8 != e8 && typed8 < e8)
            {
                var onDay8 = AkDaysOf(OneSpelling.Of(said)) is [var other8] ? other8 : (DateTime?)null;
                var whole8 = zh ? $"把{line8.Name}改到{(onDay8 is { } d8 ? DayText(d8, false) + " " : string.Empty)}{typed8:HH:mm}到{e8:HH:mm}。" : $"Move {line8.Name} to {(onDay8 is { } d9 ? d9.ToString("d MMMM", CultureInfo.InvariantCulture) + " " : string.Empty)}{typed8:HH:mm}-{e8:HH:mm}.";
                NoteMeant("the end stays where it is: " + whole8);
                _workedHours.UnionWith([typed8.ToString("HH:mm", CultureInfo.InvariantCulture), e8.ToString("HH:mm", CultureInfo.InvariantCulture)]);
                return read with { Say = [whole8] };
            }

            // a reason, behind a change just made: 「因为场地三点被订走了」
            if (verb == "move" && FbBecause.IsMatch(said) && _lastAtOnce is { } done && _turnNo - done.Turn <= 1 && !FbMoves.IsMatch(said)) { NoteMeant("a reason, and no order"); return new Meaning(MeaningReader.Chat, read.Lean, []); }
            // "i paid half" is not done
            if (verb == "done" && FbHalfDone.IsMatch(said) && !Regex.IsMatch(one, @"\bpart\s+(?:\d+|one|two|three|a|b)\b|第[一二三四五\d]+部分", Loose) && !Regex.IsMatch(said, @"\b(?:other|second)\s+half\b|另一半", Loose)) { NoteMeant("not all of it is done"); return new Meaning(MeaningReader.Chat, name.Length > 1 ? name : read.Lean, []); }
            // "push my own reminder to tue night": the reminder, and not the last day
            if (verb == "move" && name.Length > 1 && FbReminder.IsMatch(said) && !FbReminder.IsMatch(name) && !Regex.IsMatch(name, @"\breminder\b|提醒", Loose) && !Regex.IsMatch(said, @"\bremind\s+me\b|提醒我", Loose) && !one.Contains("reminder", StringComparison.OrdinalIgnoreCase) && !one.Contains("提醒", StringComparison.Ordinal))
            {
                NoteMeant("the reminder is meant, and not the thing");
                return read with { Say = [zh ? one.Replace("把" + name, $"把{name}的提醒", StringComparison.Ordinal) : Regex.Replace(one, @"^(?<v>move|make)\s+", "${v} the reminder for ", Loose)] };
            }

            // "choir finishes early this week, 8.30", read as "Move Choir to 8.30"
            if (verb == "move" && name.Length > 1 && (zh ? FbTillZh : FbTillEn).IsMatch(said) && !(NwReader && ShiftSaid(said) is not null) && !FbFromEn.IsMatch(said) && AkDaysOf(said).Count == 0 && Regex.Match(one, @"^move\s+.+?\s+to\s+(?:at\s+)?(?<h>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\.?)?|noon|half\s+\w+)\.?$|^把.+?改到(?<h>[^月日号周，,]{2,10}?)。?$", Loose) is { Success: true } hour
                && !Regex.IsMatch(hour.Groups["h"].Value, "到|至|[-–—~]") && FbEndHour(said, hour.Groups["h"].Value, zh) && IntentFrame.AllTimes(OneSpelling.Of(said)).Count <= 1 && known().Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && l.Start is not null))
            {
                NoteMeant("the end is meant");
                return read with { Say = [zh ? $"把{name}的结束时间改到{hour.Groups["h"].Value}。" : $"Make {name} end at {hour.Groups["h"].Value.TrimEnd('.')}."] };
            }

            // "when i get back from it straight after go to the pharmacy 20 minutes", read "from 7:00 to 7:20": no hour was typed, it is where another thing ends, and has its half
            if (verb == "add" && FbHourIn(said, new TimeOnly(12, 0)) is null && Regex.Match(one, @"(?<![\d:])(?<a>\d{1,2}):(?<am>\d{2})(?!\s*[ap]\.?m|\d)(?:(?<w>\s*(?:to|till|until|[-–—]|到)\s*)(?<b>\d{1,2}):(?<bm>\d{2})(?!\s*[ap]\.?m|\d))?", Loose) is { Success: true } from9 && int.Parse(from9.Groups["a"].Value, CultureInfo.InvariantCulture) is > 0 and < 12 and var ah && from9.Groups["a"].Length == 1
                && lines.Select(l => l.End).OfType<TimeOnly>().Concat(lines.Select(l => l.Start).OfType<TimeOnly>()).Where(t => t.Hour % 12 == ah && t.Minute == int.Parse(from9.Groups["am"].Value, CultureInfo.InvariantCulture)).Distinct().ToList() is [var known9])
            {
                var till9 = from9.Groups["b"].Success ? new TimeOnly(int.Parse(from9.Groups["b"].Value, CultureInfo.InvariantCulture) % 12 + (known9.Hour >= 12 ? 12 : 0), int.Parse(from9.Groups["bm"].Value, CultureInfo.InvariantCulture)) : (TimeOnly?)null;
                NoteMeant($"the hour is that of a thing in the calendar: {known9:HH\\:mm}");
                return read with { Say = [one[..from9.Index] + known9.ToString("HH:mm", CultureInfo.InvariantCulture) + (till9 is { } t9 ? from9.Groups["w"].Value + t9.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty) + one[(from9.Index + from9.Length)..]] };
            }

            // "just add group study wed 4pm", read as a move of the group meeting
            if (verb == "move" && !zh && FbAdds.Match(said) is { Success: true } adds && !FbMoves.IsMatch(said[adds.Index..]) && adds.Groups["x"].Value.Trim() is var thing && name.Length > 1 && !thing.Equals(name, StringComparison.OrdinalIgnoreCase) && !known().Any(l => l.Name.Equals(thing, StringComparison.OrdinalIgnoreCase)) && Regex.Match(one, @"\s+to\s+(?<w>.+?)\.?$", Loose) is { Success: true } when9
                // "add yoga sat morning, like 8.30", and the class is on that day at half past eight: it is there already
                && !(NwReader && known().FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Start: { } stands9, Day: { } on9 } && FbHourIn("at " + when9.Groups["w"].Value, stands9) == stands9 && AkDaysOf(OneSpelling.Of(said)).All(d => d.Date == on9.Date)))
            {
                NoteMeant("the sentence adds one: " + thing);
                return read with { Say = [$"Add {thing} on {when9.Groups["w"].Value}."] };
            }
        }

        // "make it brunch and one hour longer": first as it is called now, then the new name
        if (read.Say is [{ } renames, { } then] && CwRename.Match(renames.Trim()) is { Success: true } both && both.Groups["n"].Value.Trim() is { Length: > 0 } old && both.Groups["to"].Value.Trim(' ', '.', '。', '"', '「', '」') is { Length: > 1 } called && !old.Equals(called, StringComparison.OrdinalIgnoreCase) && then.Contains(called, StringComparison.OrdinalIgnoreCase) && !then.Contains(old, StringComparison.OrdinalIgnoreCase))
        {
            NoteMeant("called by the new name already: " + called);
            return read with { Say = [Regex.Replace(then, Regex.Escape(called), old.Replace("$", "$$", StringComparison.Ordinal), Loose), renames] };
        }

        // and the same with the old name in the second one
        if (read.Say is [{ } renames2, { } then2] && CwRename.Match(renames2.Trim()) is { Success: true } both2 && both2.Groups["n"].Value.Trim() is { Length: > 1 } old2 && then2.Contains(old2, StringComparison.OrdinalIgnoreCase) && !CwRename.IsMatch(then2.Trim()))
            return read with { Say = [then2, renames2] };

        return read;

        List<MeaningLine> known() => lines.Where(l => l.Name.Length > 1).ToList();
    }
}
