using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// Words about a card or about a change just made (12-28): "looks good, save it", 「进去了没」, "just the ticket one", 「时间别动」, "no sorry only half an hour extra".
// 403 practice turns of two new writers showed them: a model said "saved" while the card was waiting, and took a change back where only its hour was to stay. What is there answers them, no model does.

public static partial class FrameMessages
{
    /// <summary>"ok save it", and nothing waits: the student's own change was written when it was said.</summary>
    public static string T444(string line) => PromptLanguage.A($"已经写进去了，不用再确认：{line}。", $"It is written already, there is nothing to confirm: {line}.", $"Sudah ditulis, tiada apa yang perlu disahkan: {line}.");

    /// <summary>"did it go through", and the card still waits.</summary>
    public static string T445(string line) => PromptLanguage.A($"还没有，要点卡片上的「{InterfaceNames.Confirm}」才会写进去：{line}。", $"Not yet, it is written once you click \"{InterfaceNames.Confirm}\" on the card: {line}.", $"Belum, ia ditulis setelah anda klik \"{InterfaceNames.Confirm}\" pada kad: {line}.");

    /// <summary>"just the ticket one", behind two things: the other is dropped.</summary>
    public static string T446(string kept, string dropped) => PromptLanguage.A($"只留「{Shown(kept)}」，{dropped}不加了。", $"Only \"{Shown(kept)}\" is kept, {dropped} is dropped.", $"Hanya \"{Shown(kept)}\" disimpan, {dropped} digugurkan.");

    /// <summary>"no hour yet", of a card that has none.</summary>
    public static string T447(string line) => PromptLanguage.A($"这条本来就没有钟点：{line}。", $"It has no hour as it stands: {line}.", $"Tiada waktu ditetapkan padanya: {line}.");
}

public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        CwSave = new(@"^\W*(?:(?:ya+h?|yea+h?|yes|yep|yup|ok(?:ay)?|kk?|alright|good|great|nice|perfect|cool|fine|sure|correct|right|all\s+good|(?:that|thats|that['’]s|it|its|it['’]s)\s*(?:is\s+)?(?:looks?\s+|all\s+)?(?:right|good|fine|it|correct|perfect|great|ok(?:ay)?)|looks?\s+(?:good|right|fine|great|ok(?:ay)?|correct)|please|pls|just|can\s+(?:yo)?u|(?:yo)?u\s+can|then|now|so|and|also)[,.!\s]+)*"
            + @"(?:save|lock)(?:\s+(?:it|that|this|them|all|both|everything|in))*(?:\s+(?:for\s+me|please|pls|then|now|thx|thanks|thank\s+(?:yo)?u|ty))*[\s.!]*$"
            + @"|^\W*(?:(?:好了|好啦|好吧|好的?|行|可以|对的?|嗯+|ok|okay|没问题|没错|看着不错|就这样|就这个|就它|那么?|就|你|请|帮我|给我|替我|都|麻烦)[，,。！!\s]*)*(?:保存|存|记下|记上|加上|写上|存起来|存进去|存上|确认|记下来?|写进去|加进去|放进去)(?:一下|掉|吧|了|啦|它|这个|那个|两个|全部)*[\s。！!]*$", Loose),
        CwDidIt = new(@"^\W*(?:(?:so|and|ok(?:ay)?|wait|hey|then|but|um+|hmm+|actually)[,\s]+)*(?:did\s+(?:it|that|this|they|those)\s+(?:all\s+|really\s+|actually\s+)?(?:save|go\s+(?:thru|through|in)|work|get\s+(?:saved|added|in)|stick)|(?:is|are)\s+(?:it|that|this|they)\s+(?:all\s+)?(?:saved|in|added|confirmed|written)(?:\s+(?:now|yet|already|in\s+(?:my|the)\s+calendar|there))*|(?:is|are)\s+(?:it|that|this|they)\s+in\s+(?:my|the)\s+calendar(?:\s+(?:now|yet|already))?|(?:has|have)\s+(?:it|that|they)\s+(?:been\s+)?(?:saved|added|gone\s+in|changed)|saved|(?:it|that)['’]?s\s+(?:saved|in|added)(?:\s+now)?,?\s+right)(?:[,.\s]+(?:i\s+(?:just\s+)?(?:want|need|wanna)\s+(?:to\s+)?(?:make|be)\s+sure|just\s+(?:checking|making\s+sure|to\s+be\s+sure)))?\W*$"
            + @"|^\W*(?:(?:那|所以|现在|它|这个|那个|这条|那条|刚才(?:那个|那条|的)?|刚刚(?:那个)?|都|是|好了|咦|诶|哎|欸)[，,\s]*)*(?:已经)?(?:存|保存|改|加|记|写|放|弄|设|进|放进|写进|加进|存进|进到|打?勾|标)(?:好|进|上|成|去|日历|到日历|里|任务)*(?:了|好了)?(?:吗|没有?|没|么|是吧|对吧|(?<=了)吧)\W*$|^\W*(?:好了|成了|搞定了|弄好了|加好了|进去了|进日历了)(?:没有?|吗|没)(?:进去|加上|存上)?\W*$|^\W*好了没有?进去\W*$", Loose),
        CwCloses = new(@"^\W*(?:(?:ok(?:ay)?|good|great|nice|cool|yes|yeah|yep|alright|no|nah|perfect|then|and|so)[,.!\s]+)*(?:that(?:['’]?s|\s+is|s)\s+(?:all|it|everything|right|correct|better)(?:\s+(?:for\s+)?(?:now|today|then))?|nothing\s+(?:else|more)|all\s+(?:good|done|set)|done\s+(?:then|now|for\s+now)|(?:no|nope)\s+more)(?:[,\s]+(?:nothing\s+else|thanks?|thx|ty|for\s+now|bye))*\W*$"
            + @"|^\W*(?:(?:好了?|嗯+|行|那|哦|ok|okay|可以|对)[，,。\s]*)*(?:没别的(?:事|了|要改)*|没有?别的(?:事|了)*|没(?:其他|其它|什么)(?:的|事|了)*|就(?:这些|这样|酱|这么多)|先这样|这下(?:就)?对了?|这样(?:就)?对了|完事了?|ok|okay|行|好|可以)(?:了|的|吧|啦|哈|哦)*\W*$", Loose),
        CwPlaceIs = new(@"^\W*(?:(?:对了|哦|那|还有|嗯)[，,\s]*)*(?:地点|地方|位置)(?:就|先)?(?:写|是|在|填|放|设成|改成|定在|[:：])+(?<p>[^，,。？?！!\n]{2,20}?)(?:吧|哈|就行|好了)?\W*$|^\W*(?:(?:and|oh|also|ok(?:ay)?)[,\s]+)*(?:the\s+)?(?:place|location|venue)(?:\s+is|['’]?s|\s*[:=])\s*(?<p>[^,.?!\n]{2,40}?)\W*$", Loose),
        CwWhatChanged = new(@"^\W*(?:(?:wait|so|ok(?:ay)?|hey|and|hmm+|um+|sorry)[,\s]+)*what\s+(?:did|have|had)\s+(?:yo)?u\s+(?:just\s+)?(?:change|do|move|edit|changed|done|moved)(?:\s+(?:there|now|exactly|again|just\s+now))*\W*$|^\W*(?:(?:等等|那|所以|诶|哎|咦)[，,\s]*)*(?:你)?(?:刚刚?|刚才|到底)?(?:改|动|挪|做|干)(?:了|的)?(?:什么|啥|哪里|哪儿)(?:了|啊|呢|呀)?\W*$", Loose),
        CwOnly = new(@"^\W*(?:(?:ok(?:ay)?|no|nah|actually|wait|hmm+|oh|sorry|then|so)[,\s]+)*(?:just|only)\s+(?:(?:keep|add|the|do|put|save|want)\s+)*(?<x>[^,.?!\n]{2,40}?)(?:\s+(?:one|thing|part|is\s+enough|is\s+fine|will\s+do))?(?:\s+(?:please|pls|thanks|thx))*\W*$|^\W*(?:(?:算了|不|不用|那|就|还是|先|哦|嗯)[，,\s]*)*(?:只要|只留|只加|只记|就要|就加|留)(?<x>[^，,。？?！!\n]{1,14}?)(?:的?那个|那条|这个|的|就行|就好|就可以|吧|了)*\W*$", Loose),
        CwNoHour = new(@"^\W*(?:(?:hmm+|um+|uh+|idk|dunno|ok(?:ay)?|oh|well|just|there['’]?s|i\s+have|i['’]ve\s+got|got|it['’]?s|its|sorry|actually)[,\s]+)*(?:no\s+(?:(?:fixed|set|specific|exact|particular|real)\s+)?(?:time|hour)(?:\s+(?:yet|really))?|not\s+(?:sure|decided|set|fixed)(?:\s+(?:of|about|on)\s+(?:the\s+)?time)?(?:\s+yet)?|time(?:['’]?s|\s+is)?\s+not\s+(?:set|fixed|decided)(?:\s+yet)?|(?:i\s+)?(?:don['’]?t|dont)\s+know\s+(?:(?:the\s+time|when)\s+)?yet|(?:the\s+)?(?:whole|all|entire)\s*day(?:\s+(?:is\s+)?(?:fine|ok(?:ay)?|good|works))?|any\s*time(?:\s+(?:is\s+)?(?:fine|ok(?:ay)?))?|(?:save|put|leave|keep)\s+it\s+(?:(?:as|for)\s+)?(?:all\s*day|the\s+(?:whole\s+)?day|without\s+(?:a\s+)?time)|undecided|tb[dca])(?:[,\s]+(?:the\s+)?(?:whole|all)\s*day(?:\s+(?:is\s+)?(?:fine|ok(?:ay)?|good))?)?\W*$"
            + @"|^\W*(?:(?:还|嗯|呃|那|我|暂时|现在|就|先)[，,\s]*)*(?:没想好(?:几点|时间)?|没定(?:几点|时间|呢)?|不确定(?:几点|时间)?|不知道几点|没有?(?:具体|固定|确切|准确)?(?:的)?(?:时间|钟点)|时间(?:还)?(?:没定|没想好|不确定|待定|随便)|几点(?:都行|都可以|随便|还没定|没想好|不知道)|随便几点|待定|(?:不写|不填|不定)(?:时间|几点)|整天都?(?:行|可以)?|记?成?全天)(?:呢|吧|啊|的|都行|就行|好了|了)*\W*$", Loose),
        CwHourStays = new(@"^\W*(?:(?:但是?|不过|那|就|然后|哦|对了)[，,\s]*)*(?:时间|钟点|几点)(?:不变|别动|不用动|不要动|别改|不改|不用改|照旧|不动|一样|还是(?:原来的|那个|一样)|保持)(?:了|就行|吧|啊|的)*\W*$|^\W*(?:(?:but|and|ok(?:ay)?|oh|just)[,\s]+)*(?:same\s+(?:time|hour)|(?:keep|leave)\s+the\s+(?:time|hour)(?:\s+(?:the\s+same|as\s+(?:it\s+)?(?:is|was)|alone))?|(?:the\s+)?time\s+stays(?:\s+(?:the\s+same|put))?|(?:don['’]?t|do\s+not)\s+(?:touch|change)\s+the\s+(?:time|hour))\W*$", Loose),
        // an amount that puts right the one just said
        CwAmountAgain = new(@"^\W*(?:(?:oh|um+|hmm+|ok(?:ay)?)[,\s]+)*(?:no|nah|nope|sorry|oops|wait|actually|i\s+mean|i\s+meant|my\s+bad)\b|\b(?:only|just)\s+(?:by\s+)?(?:half|an?\b|\d+|one|two|three|fifteen|thirty|twenty)|^\W*(?:哎呀?|啊|哦|诶|等等|等下|[，,\s])*(?:不对|不是|错了|说错了?|搞错了?|不不|其实|应该是)|(?:只|就)(?:要|用|需要|需)?(?:推|提|延|晚|早|多|加|再)?(?:后|前|长)?\s*(?:半|一|两|\d)", Loose),
        CwOnceMore = new(@"\b(?:another|more|further|again|on\s+top)\b|再|又|还要", Loose),
        CwAfterMidnight = new(@"(?:一直)?(?:到|至|开到|玩到|弄到)\s*(?:第二天|次日)?(?<h>十二点半?|12[:：点](?:半|\d\d)?|[一两1-3]点半?|1[:：]\d\d)\W*$|\b(?:till|til|until|to|ends?(?:\s+at)?)\s+(?:like\s+|about\s+)?(?<h>12[:.]\d\d|12\s*am|midnight|half\s+(?:past\s+)?(?:twelve|12)|[1-3](?:[:.]\d\d)?\s*(?:am)?)\W*$", Loose),
        // what no remark may say of itself
        CwClaims = new(@"\bgot\s+it\b|\b(?:shifted|rescheduled|(?:is|are)\s+now\s+set|now\s+set\s+to|moved\s+it|it['’]?s\s+moved)\b|^\W*(?:sure|ok(?:ay)?|alright|done|right|yes)?[,.!\s]*(?:an?|half|one|two|\d+)\s+(?:an\s+|and\s+a\s+half\s+)?(?:hours?|minutes?|mins?)\b|\bI['’]?ll\s+(?:remind|add|put|change|move|note|set|save|book|block)\b|^\W*block\s+the\b|我(?:会|来|就)?(?:提醒|记下?|帮你(?:记|加|改|放|写))|(?:确认|加上|改好|定)了|^好[，,]\s*(?:\d+|[一二三四五六七八九十]+)(?:号|点|月)|\bsaved(?:\s+(?:it|that))?\b|\bwent\s+through\b|\b(?:it['’]?s|is)\s+(?:in\s+there|in\s+now|all\s+set)\b|\b(?:added|noted\s+down|locked\s+in|confirmed)\b|(?:保存|存)(?:好|下来|上|进去)?了|已存|已保存|记成?(?:了)?全天|(?:加|改|写|记|放|弄)(?:好|上|进去)了|进去了", Loose);

    /// <summary>The sentence is about a card, or about what was just written: no model reads it.</summary>
    private static readonly Regex CwOrNot = new(@"\b(?:move|push|change|shift|make|put|set|cancel|add)\b.*(?:\bor\s+not\b|\bactually\s+no\b|\bnah\b|\bno\s+wait\b)[,.\s]*(?:(?:just\s+)?(?:leave|keep)\s+(?:it|that|everything)(?:\s+(?:as\s+(?:it\s+)?is|there|then))?|never\s*mind|forget\s+(?:it|that))\W*$|(?:改|挪|推|移|加|换|取消).*[，,。\s](?:还是)?(?:算了|不用了|别改了|不改了|别动了?)\W*$", Loose | RegexOptions.Singleline);

    private bool CwSays(string said)
    {
        var s = said.Trim();
        if (NwReader && s.Length is > 5 and <= 120 && !s.Contains('\n') && ((GwNotDelete.IsMatch(s) || GwMaybeOff.IsMatch(s) && !AsksByForm(s) && !GwOtherWish.IsMatch(s)) && !ChangeAsked.IsMatch(s) || GwNotDownSaid(s))) return true;   // GivenWords.cs
        if (SeDropsAsked(said)) return true;   // Series.cs
        if (NwReader && (EvPutsIn(s) || EvWhatAdded.IsMatch(s))) return true;   // EverydayMore.cs
        if (NwReader && (EvKeptIt.IsMatch(s) || EvKeptLate.IsMatch(s)) && _talkSoFar is [.., { Answer: { } led9 }] && FrameMessages.LedToDelete(led9)) return true;   // Everyday.cs
        if (s.Length is < 2 or > 70 || s.Contains('\n') || Pressed(said) is not null) return false;
        var fresh = _lastAtOnce is { } last && _turnNo + 1 - last.Turn <= 3;
        var made = _madeAll.Any(m => _turnNo + 1 - m.Turn <= 4);
        if (NwReader && (ArAdded.IsMatch(s) && (made || Gate.Pending().Count > 0) || (ArDoesIt.IsMatch(s) || ArTakeIt.IsMatch(s)) && _lastAtOnce is { } just9 && just9.Turn == _turnNo && _cardShown is null && CurrentFrame is not { Waiting: not "none" } || ArLeaves.IsMatch(s) && !ChangeAsked.IsMatch(ArLeaves.Replace(s, " ")) && CurrentFrame is not { Waiting: not "none" })) return true;   // Around.cs
        return (CwSave.IsMatch(s) || CwDidIt.IsMatch(s)) && (fresh || made) || CwWhatChanged.IsMatch(s) && (fresh || made) || CwNoHour.IsMatch(s) && (made || CurrentFrame is { Waiting: "time" }) || CwOnlyOf(s) is not null
            || (MeantConfirm.IsMatch(s) || CwCloses.IsMatch(s)) && (fresh || made) || NwReader && TcTellMe.IsMatch(s) && Gate.Pending().Count > 0 || NwReader && (MeantConfirm.IsMatch(s) && Gate.Pending().Count == 0 && CurrentFrame is not { Waiting: not "none" } || GwHalfDone(s) && GwTicked() is not null) || CwPlaceIs.IsMatch(s) && CurrentFrame is { Waiting: not "none", IsTask: false, Title.Length: > 1 }
            || FwDropsAsked(s) || NwReader && (FwStillOn.IsMatch(s) || GwIsBefore.IsMatch(s)) || FbNoDayOf(s) is not null || FbNothing(s) || AfOf(s) is not null || CwOrNot.IsMatch(s) || FtTaskOf(s) is not null || FtStillThere(s) is not null || CurrentFrame is not { Waiting: not "none" } && FtIfThenNot(s) is not null;
    }

    /// <summary>"no hour yet", asked what time it is: for the whole day.</summary>
    private string CwAllDay(string said) => CurrentFrame is { Waiting: "time" } && (CwNoHour.IsMatch(said.Trim()) || CwSave.IsMatch(said.Trim()) || CwCloses.IsMatch(said.Trim())) && said.Length <= 60 ? said.Any(SearchTerms.IsCjk) ? "全天" : "all day" : said;

    /// <summary>The things of this talk that wait on a card, the newest first.</summary>
    private List<(string Id, string Name, WaitingItem Item)> CwCards(int turns)
    {
        var ids = _madeAll.Where(m => _turnNo - m.Turn <= turns).OrderByDescending(m => m.Turn).Select(m => m.Id).ToList();
        return [.. Planned(Gate.Pending().Where(p => ids.Contains(p.Id))).OrderBy(i => ids.IndexOf(i.ProposalId)).Select(i => (i.ProposalId, i.Title, i))];
    }

    private static string CwLine(WaitingItem i) =>
        PromptLanguage.A($"「{FrameMessages.Shown(i.Title)}」{FrameMessages.When(i.Day.ToDateTime(TimeOnly.MinValue), Clock(i.Start), Clock(i.End), i.Start is null)}", $"\"{FrameMessages.Shown(i.Title)}\", {FrameMessages.When(i.Day.ToDateTime(TimeOnly.MinValue), Clock(i.Start), Clock(i.End), i.Start is null)}",
            $"\"{FrameMessages.Shown(i.Title)}\", {FrameMessages.When(i.Day.ToDateTime(TimeOnly.MinValue), Clock(i.Start), Clock(i.End), i.Start is null)}");

    private static string CwLine(string title, string now) => PromptLanguage.A($"「{FrameMessages.Shown(title)}」{now}", $"\"{FrameMessages.Shown(title)}\", {now}", $"\"{FrameMessages.Shown(title)}\", {now}");

    /// <summary>Of two things put down or asked about just before, the one that is meant to stay.</summary>
    private (string Keep, List<(string Id, string Name)> Gone, bool AskedGoes)? CwOnlyOf(string said)
    {
        if (CwOnly.Match(said) is not { Success: true } m) return null;
        var cards = CwCards(3).Select(c => (c.Id, c.Name)).ToList();
        var asked = CurrentFrame is { Waiting: not "none", StagedIds.Count: 0, Title.Length: > 1 } open ? open.Title.Trim() : null;
        var names = cards.Select(c => c.Name).Concat(asked is null ? [] : [asked]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count < 2) return null;
        return DpNamed(m.Groups["x"].Value, [.. names.Select(n => new DayFacts.Thing(n, DateTime.MaxValue.Date, null, null, true, true))], true) is [var one]
            ? (one.Name, cards.Where(c => c.Name != one.Name).ToList(), asked is not null && asked != one.Name) : null;
    }

    private async Task<ChatReply?> CardWordsAsync(string message, CancellationToken ct)
    {
        if (_ftNoteOff == _sentenceFrom) { _dpAt = _turnNo; return Program(message, FrameReply(FrameMessages.T457()), "card-words"); }   // "take the note off" (FromTalk.cs)
        var text = (_rawSaid ?? message).Trim();
        if (_meant is null && NwReader && GwNotDownSaid(text)) { _dpAt = _turnNo; return Program(message, FrameReply(FrameMessages.T466()), "card-words"); }
        if (_meant is null && NwReader && text.Length is > 70 and <= 120 && await GwNotDeletedAsync(message, text, ct).ConfigureAwait(false) is { } uncancelled) { _dpAt = _turnNo; return uncancelled; }
        if (_meant is null && SeDrop(text) is { } gone8) { _dpAt = _turnNo; return Program(message, FrameReply(gone8), "card-words"); }   // Series.cs
        if (_meant is not null || text.Length is < 2 or > 70) return null;
        ChatReply Told(string answer) { _dpAt = _turnNo; return Program(message, FrameReply(answer), "card-words"); }
        // 「那发简历的事别让我忘了」, of something that is there: when it is reminded of (12-28)
        if (_forgetOf is { } kept9)
        {
            _forgetOf = null;
            if (await ItsReminderAsync(message, kept9, text, ct).ConfigureAwait(false) is { } reminds) { _dpAt = _turnNo; return reminds; }
        }

        // "hm actually keep it to be safe", behind "deleting is done on the Calendar page": nothing was deleted, and nothing is (12-28)
        if (NwReader && (EvKeptIt.IsMatch(text) || EvKeptLate.IsMatch(text)) && _talkSoFar is [.., { Answer: { } led9 }] && FrameMessages.LedToDelete(led9)) return Told(FrameMessages.T449());
        // 「加完跟我说一声」: it is added by the click, and nobody is told later
        if (NwReader && TcTellMe.IsMatch(text) && Planned(Gate.Pending()) is { Count: > 0 } toClick) return Told(toClick.Count == 1 ? FrameMessages.T19(toClick[0].Kind != "block") : FrameMessages.T19Many(toClick.Count));
        // "oh wait it is half done, i didnt finish the last page", behind "marked done after you confirm": that card goes
        if (NwReader && GwHalfDone(text) && GwTicked() is { } half9 && (GwNotFinished.IsMatch(text) || !(await PaAllAsync(ct).ConfigureAwait(false)).Any(a => a.Task && !TbTicked(half9).Contains(a.Name, StringComparison.OrdinalIgnoreCase) && (GwNames(text, a.Name) || FbNames(text, a.Name)))) && Gate.Reject(half9.Id).Ok)
        {
            var open9 = TbTicked(half9);
            var its9 = (await PaAllAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => a.Task && open9.Contains(a.Name, StringComparison.OrdinalIgnoreCase));
            return Told(FrameMessages.T435(its9?.Name ?? open9, its9 is null ? null : WhenShown(its9.At)));
        }

        if (NwReader && MeantConfirm.IsMatch(text) && Gate.Pending().Count == 0 && _lastAtOnce is null && _madeAll.Count == 0) return Told(FrameMessages.T468());
        if (FbNoDayOf(text) is { } undated) { _dpAt = _turnNo; return Program(message, FbWithoutDay(undated), "card-words"); }
        // 「算了，早上挺好的」, to "to what hour of the afternoon?": nothing is changed, and nothing more is asked
        if (FwDropsAsked(text)) { _changeWhen = null; return Told(FrameMessages.T449()); }
        if (NwReader && (await FwStillOnAsync(message, text, ct).ConfigureAwait(false) ?? await GwIsBeforeAsync(message, text, ct).ConfigureAwait(false) ?? await GwNotDeletedAsync(message, text, ct).ConfigureAwait(false)) is { } stillOn) { _dpAt = _turnNo; return stillOn; }
        if (FbNothing(text) || CwOrNot.IsMatch(text)) return Told(FrameMessages.T449());   // "move badminton to 4 if it rains, or not, leave it" (12-28)
        if (FtStillThere(text) is { } ofTask9) return Told(FrameMessages.T463(ofTask9));
        if (CurrentFrame is not { Waiting: not "none" } && FtIfThenNot(text) is var (title9, waits9)) return Told(FrameMessages.T462(title9, waits9));
        if (AfOf(text) is { } fact) return AfReply(message, fact);   // AppFacts.cs
        if (FtNoLastDay(text) is { } dateless) { _dpAt = _turnNo; return Program(message, dateless, "card-words"); }   // FromTalk.cs
        if (CwOnlyOf(text) is var (keep, gone, askedGoes))
        {
            var names = gone.Where(g => Gate.Reject(g.Id).Ok).Select(g => g.Name).ToList();
            var open = CurrentFrame is { Waiting: not "none" } ? _talkSoFar.LastOrDefault().Answer?.Split('\n').LastOrDefault(l => l.Contains('?') || l.Contains('？')) : null;
            if (askedGoes) { names.Add(_frame!.Title.Trim()); _frame = null; open = null; }
            if (names.Count == 0) return null;
            var stays = CwCards(4).FirstOrDefault(c => c.Name == keep);
            return Told(FrameMessages.T446(keep, string.Join(PromptLanguage.A("、", ", ", ", "), names.Select(n => PromptLanguage.A($"「{FrameMessages.Shown(n)}」", $"\"{FrameMessages.Shown(n)}\"", $"\"{FrameMessages.Shown(n)}\""))))
                + (open is { Length: > 0 } ? "\n" + open.Trim() : stays.Id is not null ? "\n" + FrameMessages.T19(stays.Item.Kind != "block") : string.Empty));
        }

        // 「地点写南门那家」, while the hour is asked
        if (CwPlaceIs.Match(text) is { Success: true } where && CurrentFrame is { Waiting: not "none", IsTask: false, Title.Length: > 1 } asking)
        {
            asking.Place = where.Groups["p"].Value.Trim();
            var again = _talkSoFar.LastOrDefault().Answer?.Split('\n').LastOrDefault(l => l.Contains('?') || l.Contains('？'))?.Trim();
            return Told(PromptLanguage.A($"地点记下了：{asking.Place}。", $"The place is noted: {asking.Place}.", $"Tempat dicatat: {asking.Place}.") + (again is { Length: > 0 } ? "\n" + again : string.Empty));
        }

        if (NwReader && ArAdded.IsMatch(text) && ArJustAdded() is { } added9) return Told(added9);
        // "what did i add today", 「我今天都加了什么」: what this talk has put down, or that it has put down nothing (12-28)
        if (NwReader && EvWhatAdded.IsMatch(text)) return Told(FrameMessages.T476(EvAdded()));
        if (NwReader && (ArDoesIt.IsMatch(text) || ArTakeIt.IsMatch(text)) && _lastAtOnce is { } just && just.Turn == _turnNo - 1 && _cardShown is null) return Told(FrameMessages.T475(just.Title, just.Now));
        if (NwReader && ArLeaves.IsMatch(text)) return Told(FrameMessages.T449());
        if (CwWhatChanged.IsMatch(text))
        {
            if (_lastAtOnce is { } did && _turnNo - did.Turn <= 4) return Told(FrameMessages.T237(did.Title, did.Was, did.Now));
            return CwCards(4) is { Count: > 0 } put ? Told(string.Join("\n", put.Take(3).Select(c => FrameMessages.T445(CwLine(c.Item))))) : null;
        }

        // "which date do i click", behind "deleting is done on the Calendar page"
        if (CwWhichToClick.IsMatch(text) && _talkSoFar is [.., { } listed9] && listed9.Answer.Split('\n').Where(l => l.StartsWith("- ", StringComparison.Ordinal)).Select(l => l[2..].Trim()).ToList() is [{ Length: > 4 } only9]) return Told(FrameMessages.T88Line(only9));
        var (save, didIt, closes) = (CwSave.IsMatch(text) || MeantConfirm.IsMatch(text) || NwReader && EvPutsIn(text), CwDidIt.IsMatch(text), CwCloses.IsMatch(text));
        if (closes)
        {
            // the end of it, with a card that still waits: it is said once, and nothing is asked
            var left = CurrentFrame is { Waiting: not "none" } ? [] : CwCards(4);
            return left.Count == 0 ? null : Told(left.Count == 1 ? FrameMessages.T19(left[0].Item.Kind != "block") : FrameMessages.T19Many(left.Count));
        }

        if (!save && !didIt)
        {
            // "no time, whole day is fine", of the card that has no hour
            return CwNoHour.IsMatch(text) && CurrentFrame is not { Waiting: not "none" } && CwCards(2) is [{ Item.Start: null } bare, ..] ? Told(FrameMessages.T447(CwLine(bare.Item)) + "\n" + FrameMessages.T19(bare.Item.Kind != "block")) : null;
        }

        var waits = CwCards(save ? 6 : 4);
        if (waits.Count > 0 && !(_lastAtOnce is { } newer && newer.Turn > _madeAll.Where(m => waits.Any(w => w.Id == m.Id)).Max(m => m.Turn)))
            return Told(save ? waits.Count == 1 ? FrameMessages.T19(waits[0].Item.Kind != "block") : FrameMessages.T19Many(waits.Count) : string.Join("\n", waits.Take(3).Select(c => FrameMessages.T445(CwLine(c.Item)))));
        if (_lastAtOnce is { } done && _turnNo - done.Turn <= 4 && Gate.Get(done.Id) is { Status: ProposalStatus.Approved, UndoneAt: null }) return Told(FrameMessages.T444(CwLine(done.Title, done.Now)));
        // confirmed by its button since
        if (_madeAll.LastOrDefault(m => _turnNo - m.Turn <= 5 && Gate.Get(m.Id) is { Status: ProposalStatus.Approved, UndoneAt: null }) is { Id: not null } sure && Planned([Gate.Get(sure.Id)!]) is [var there]) return Told(FrameMessages.T444(CwLine(there)));
        await Task.CompletedTask.ConfigureAwait(false);
        return null;
    }

    // ---- what the reader wrote of a correction, put right

    /// <summary>The first hours in "Sat 26 Dec, 14:00–16:00".</summary>
    private static (TimeOnly? From, TimeOnly? To) CwHours(string when)
    {
        var at = Regex.Matches(when, @"\d{1,2}:\d{2}").Select(m => TimeOnly.TryParse(m.Value, CultureInfo.InvariantCulture, out var t) ? t : (TimeOnly?)null).Where(t => t is not null).ToList();
        return (at.Count > 0 ? at[0] : null, at.Count > 1 ? at[1] : null);
    }

    private string? _cwOver;

    /// <summary>The amount of this sentence was put right by the program: it is counted from what stood there first.</summary>
    private bool _cwRight;

    private static readonly Regex
        CwRename = new(@"^(?:把|将)(?<n>.+?)的?(?:名字|标题|名称)改(?:成|为)(?<to>.+?)[。.]?$|^Rename\s+(?<n>.+?)\s+to\s+(?<to>.+?)\.?$", Loose),
        CwIntoName = new(@"(?:标题|名字|名称|题目)(?:里面?|上面?|后面?|前面?|那里)?(?:也|再|顺便)?(?:写上|加上|带上|补上|注上|加个?|补个?|添上?)|\b(?:add|put|include|write|stick)\b.*\b(?:in|to|into|on|behind|after)\s+(?:the\s+|its\s+)?(?:title|name)\b", Loose),
        CwWhichToClick = new(@"^\W*(?:(?:so|and|ok(?:ay)?|wait)[,\s]+)*(?:which|what)\s+(?:date|day|one|entry)\s+(?:do|should|must)\s+i\s+(?:click|press|tap|open|choose|pick|go\s+to)(?:\s+on)?\W*$|^\W*(?:那|是|要|我|该|得|去)*(?:点|按|开|选)(?:开|击)?(?:哪|那)(?:一?[天条个]|里)\W*$", Loose),
        CwEnough = new(@"^\W*(?:(?:so|and|is|would|will|be|that|it|ok(?:ay)?)\s+)*enough\s+(?:time\s+)?(?:to|for)\b|^\W*(?:那|这|时间)*够不够|^\W*(?:那|这|时间)*够[^，,。]{1,14}[吗不么嘛]\W*$", Loose),
        CwDayWord = new(@"[天日号周]|星期|礼拜|\b(?:day|week|date|weekend|same|after|before)\b|\d\s*(?:st|nd|rd|th)\b", Loose),
        CwWeekNumber = new(@"\b(?<w>mon|tue|wed|thu|fri|sat|sun)[a-z]*\.?\s+(?<the>the\s+)?(?<n>\d{1,2})(?<th>st|nd|rd|th)?\b(?![:.]\d|\s*(?:am|pm|[ap]\.m|hours?|hrs?|h\b|mins?|minutes?|days?|weeks?|%|people|of\b|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec|-|–|to\s+\d|till|until))", Loose),
        CwBookMe = new(@"\b(?<v>book|schedule|add|arrange|slot)\s+me\s+(?=an?\s|some\s)(?!(?:an?|some)\s(?:\w+\s){0,2}?(?:tables?|rooms?|seats?|tickets?|flights?|hotels?|hostels?|cabs?|taxis?|grab|uber|rides?|trains?|bus(?:es)?|courts?|lift)\b)", Loose),
        CwHalfBehind = new(@"^\s*(?:in\s+the\s+(?:early\s+)?(?:morning|afternoon|evening)|at\s+night|tonight|o['’]?\s*clock|sharp|ish)\b", Loose),
        CwOtherHour = new(@"\b\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)\b|\b(?:at|from)\s+\d|\bnoon\b|\d[:.]\d\d|\b\d{1,2}\s*(?:-|–|to|till|until)\s*\d", Loose);

    /// <summary>"wed 30 from 10 to 12": the thirtieth, when it is a Wednesday. "mon 4" may be four o'clock, unless an hour is said besides.</summary>
    internal static string CwDated(string said, DateTime today)
    {
        if (said.Length > 320 || said.Contains('\n')) return said;
        said = OneSpelling.DaysInWords(said);
        if (!GwWhichFeast.IsMatch(said)) said = FwFeast.Replace(said, said.Any(SearchTerms.IsCjk) ? "1月1号" : "on 1 January");
        said = FwClockDigits(said);
        said = CwBookMe.Replace(said, "${v} ");
        return CwWeekNumber.Replace(said, m =>
        {
            var n = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            if (n is < 1 or > 31 || n <= 12 && !m.Groups["th"].Success && !m.Groups["the"].Success && !CwOtherHour.IsMatch(said.Remove(m.Index, m.Length))) return m.Value;
            // "physics tutorial on friday 11 in the morning, call with my mum at 9": the eleven is an hour, although a Friday four weeks on is the eleventh (12-28)
            if (!m.Groups["th"].Success && !m.Groups["the"].Success && CwHalfBehind.IsMatch(said[(m.Index + m.Length)..])) return m.Value;
            var day = Enumerable.Range(0, 60).Select(i => today.AddDays(i)).FirstOrDefault(d => d.Day == n && d.DayOfWeek.ToString().StartsWith(m.Groups["w"].Value, StringComparison.OrdinalIgnoreCase));
            if (n <= 12 && !m.Groups["th"].Success && !m.Groups["the"].Success && day > today.AddDays(21) && !Regex.IsMatch(said[(m.Index + m.Length)..], @"^\s*,?\s*(?:(?:at|from|@)\s*\d|\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)\b)", Loose)) return m.Value;
            return day == default ? m.Value : $"{m.Value.TrimEnd()} {day.ToString("MMM", CultureInfo.InvariantCulture)}";
        });
    }

    /// <summary>An amount that puts the last one right counts from what stood there before; 「时间别动」 leaves the change and keeps the hour; 「一直到十二点半」 of a thing at eleven at night is after midnight.</summary>
    private Meaning CwPutRight(Meaning read, string said)
    {
        if (read.Kind is not (MeaningReader.Order or MeaningReader.Chat) || said.Length > 70) return read;
        var zh = said.Any(SearchTerms.IsCjk);
        // 「羽毛球的地是体育馆二号场」 for 「地点是」 (4B); "on wed 30 at 2 pm"
        var says = read.Say.Select(s => CwDated(zh ? s.Replace("的地是", "的地点是", StringComparison.Ordinal) : s, FrameClock().Date)).ToList();
        if (!says.SequenceEqual(read.Say)) read = read with { Say = says };
        // 「标题里写上店名，点点心」: it is added to the name, and does not take its place (12-28)
        if (read is { Kind: MeaningReader.Order, Say: [{ } renames] } && CwIntoName.IsMatch(said) && CwRename.Match(renames.Trim()) is { Success: true } name9 && name9.Groups["n"].Value.Trim() is { Length: > 0 } was9 && name9.Groups["to"].Value.Trim(' ', '.', '。', '"', '「', '」') is { Length: > 0 } more9 && !more9.Contains(was9, StringComparison.OrdinalIgnoreCase))
        {
            NoteMeant("it is added to the name");
            return read with { Say = [zh ? $"把{was9}的名字改成{was9} {more9}。" : $"Rename {was9} to {was9} {more9}."] };
        }

        if (_lastAtOnce is { } last && _turnNo - last.Turn is >= 0 and <= 2)
        {
            var ((a1, a2), (b1, b2)) = (CwHours(last.Was), CwHours(last.Now));
            var day = AkDaysOf(last.Now) is [var on, ..] ? on : (DateTime?)null;
            string To(string hours) => zh ? $"把{last.Title}改到{(day is { } d ? DayText(d, false) : string.Empty)}{hours}。" : $"Move {last.Title} to {(day is { } e ? e.ToString("d MMMM", CultureInfo.InvariantCulture) + " " : string.Empty)}{hours}.";
            if (CwHourStays.IsMatch(said) && a1 is { } h1 && b1 is not null)
            {
                NoteMeant("the hour stays, the rest of the change too");
                return new Meaning(MeaningReader.Order, last.Title, [To(h1.ToString("HH:mm", CultureInfo.InvariantCulture) + (a2 is { } h2 ? "-" + h2.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty))]);
            }

            if (read.Kind == MeaningReader.Order && CwAmountAgain.IsMatch(said) && !CwOnceMore.IsMatch(said) && !SaysDay(said) && !HourSaid.IsMatch(said) && SaidInFull.LengthsOf(OneSpelling.Of(said, [last.Title])).Distinct().ToList() is [var by] && by is > 0 and < 720 && a1 is { } was1 && b1 is { } now1 && AkDaysOf(last.Was) is [var d1, ..] && day == d1
                && _talkSoFar.Count > 0 && SaidInFull.LengthsOf(OneSpelling.Of(_talkSoFar[^1].Said, [last.Title])).Any(l => l is > 0 and < 720))
            {
                var (was2, now2) = (a2 ?? was1.AddHours(1), b2 ?? now1.AddHours(1));
                bool Says(string p) => Regex.IsMatch(said, p, Loose);
                var how = Says(@"\b(?:earlier|sooner|forward)\b|提前|提早|往前|早") ? "earlier" : Says(@"\b(?:later|back)\b|推后|推迟|延后|往后|晚") ? "later" : Says(@"\b(?:shorter|less)\b|缩短|少|短") ? "shorter" : Says(@"\b(?:longer|extra)\b|延长|加长|多|长") ? "longer"
                    : now1 == was1 ? now2 > was2 ? "longer" : "shorter" : now1 > was1 ? "later" : "earlier";
                var (from, till) = how switch { "earlier" => (was1.AddMinutes(-by), was2.AddMinutes(-by)), "later" => (was1.AddMinutes(by), was2.AddMinutes(by)), "shorter" => (was1, was2.AddMinutes(-by)), _ => (was1, was2.AddMinutes(by)) };
                if (till > from)
                {
                    NoteMeant($"the amount is put right: {how}, from what stood there before");
                    _cwRight = true;
                    return new Meaning(MeaningReader.Order, last.Title, [To($"{from:HH:mm}-{till:HH:mm}")]);
                }
            }
        }

        // "enough to fix up my cv", behind "how long until the movie": no new task (2B, 12-28)
        if (read.Kind == MeaningReader.Order && CwEnough.IsMatch(said)) { NoteMeant("whether there is time enough is asked"); return new Meaning(MeaningReader.Ask, read.Lean, [said.TrimEnd('?', '？') + (zh ? "？" : "?")]); }
        if (read is { Kind: MeaningReader.Order, Say.Count: 1 } && CwAfterMidnight.Match(said) is { Success: true } night && !Regex.IsMatch(said, @"中午|下午|\b(?:noon|pm)\b", Loose) && !(Regex.IsMatch(said, @"早上|上午", Loose)))
        {
            var (name, start) = CwCards(2) is [{ Item.Start: { } s1 } card, ..] ? (card.Name, s1) : _lastAtOnce is { } l && _turnNo - l.Turn <= 2 && CwHours(l.Now).From is { } s2 ? (l.Title, s2) : (string.Empty, default);
            if (name.Length > 1 && start.Hour >= 18 && (read.Say[0].Contains(name, StringComparison.OrdinalIgnoreCase) || !read.Say[0].Any(char.IsLetter)))
            {
                var h = night.Groups["h"].Value.ToLowerInvariant();
                var half = h.Contains('半') || h.Contains("half", StringComparison.Ordinal) || h.Contains("30", StringComparison.Ordinal);
                var hour = h.StartsWith("12", StringComparison.Ordinal) || h.StartsWith("十二", StringComparison.Ordinal) || h.Contains("twelve", StringComparison.Ordinal) || h == "midnight" ? 0 : h[0] switch { '1' or '一' => 1, '2' or '两' => 2, _ => 3 };
                NoteMeant("it ends after midnight");
                _cwOver = $"{hour:00}:{(half ? 30 : 0):00}";
                return read with { Say = [zh ? $"把{name}的结束时间改到23:59。" : $"Make {name} end at 23:59."] };
            }
        }

        return read;
    }
}
