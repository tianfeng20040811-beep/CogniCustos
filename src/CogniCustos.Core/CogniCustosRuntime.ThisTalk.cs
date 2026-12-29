using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// What the walk through the packed program showed on 12-25, in talks of ten and more turns: "move the first one to 12:30" after lunch and the dentist were put down one after the other,
/// 「周一那个」 after another question came in between, "push it back" after a day was told of, a week that is over told of as a plan, and something new said under 「已经过去了。还要加吗？」.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The things put down in this conversation, in the order they were said.</summary>
    private readonly List<(string Id, string Title, DateOnly Day, int Turn)> _madeAll = [];

    /// <summary>The buttons of the question which of several was meant: one or two other questions may be answered in between.</summary>
    private (IReadOnlyList<ChatAction> Actions, int Turn)? _whichActions;

    private void NoteMadeAll(IReadOnlyList<WaitingItem> made)
    {
        foreach (var item in made)
            // of several cards of one name on several days only the first was kept in mind, and "the sunday one" was not found (12-28)
            if (!_madeAll.Any(x => x.Id == item.ProposalId || x.Title == item.Title && x.Turn != _turnNo && !(NwReader && (x.Day != item.Day && Gate.Get(x.Id) is { Status: Contracts.ProposalStatus.Pending } || SeOfEntry(x.Id) && !SeOfEntry(item.ProposalId))))) _madeAll.Add((item.ProposalId, item.Title, item.Day, _turnNo));
    }

    private static readonly Regex TtMoves = new(@"改|换|挪|推|调|移|延|提前|删|取消|不要|\b(?:make|move|push|put|set|change|shift|bring|cancel|delete|drop|reschedule|postpone)\b", Loose);

    /// <summary>「第一个改到十二点半」, "move the first one to 12:30" when the two were put down in turns of their own: the name goes in.</summary>
    private string NthMade(string message, bool english)
    {
        if (message.Length > 60 || NthOne.Match(message) is not { Success: true } m || english && !m.Value.EndsWith("one", StringComparison.OrdinalIgnoreCase) || !TtMoves.IsMatch(message) || AsksByForm(message) && !AskedNicely.IsMatch(message)) return message;
        var made = _madeAll.Where(x => _turnNo - x.Turn <= 8).ToList();
        if (made.Count == 0 || _listedTurn > made[^1].Turn && _dayListed is { Count: > 1 }) return message;
        var at = NthOf(m) is var n && n < 0 ? made.Count + n : n;
        if (at < 0 || at >= made.Count) return message;
        var name = BareName(made[at].Title);
        var day = made[at].Day.ToDateTime(TimeOnly.MinValue);
        if (made.Count(x => x.Title == made[at].Title) > 1) name = english ? $"{name} on {DayText(day, true)}" : DayText(day, false) + "的" + name;
        return message.Remove(m.Index, m.Length).Insert(m.Index, english && m.Value.StartsWith("the", StringComparison.OrdinalIgnoreCase) ? "the " + name : name);
    }

    /// <summary>Which of two was asked, then a day was told of, and now "push it back by an hour": the line of that day is meant, and the question is over.</summary>
    private async Task<string?> SinceThenAsync(string message, OpenFrame open, bool english, CancellationToken ct)
    {
        if (_changeAsk is not { Targets.Count: > 1 } asked || asked.FrameId != open.Id || _listedTurn != _turnNo - 1 || message.Length > 80) return null;
        if (await FocusAsync(1, ct).ConfigureAwait(false) is not { Task: false } it || it.Turn != _listedTurn) return null;
        return OrderOfIt(message, await WithItsDayAsync(it, english, ct).ConfigureAwait(false), english)?.Message;
    }

    /// <summary>Two of one name: its day goes with it, as the list has it.</summary>
    private async Task<FocusThing> WithItsDayAsync(FocusThing it, bool english, CancellationToken ct) =>
        !it.Task && it.Card is null && (await EntriesNamedAsync(it.Name, ct).ConfigureAwait(false)).Count > 1 ? it with { Name = english ? $"{it.Name} on {DayText(it.Day, true)}" : DayText(it.Day, false) + "的" + it.Name } : it;

    private static readonly Regex
        TtNicely = new(@"^\s*(?:(?:那么?|ok(?:ay)?|so|and|hey|then)[，,\s]+)*(?:(?:你|我们?|咱们?)?(?:能不能|可不可以|能|可以|方便)(?:帮我|给我)?|(?:can|could|would|will)\s+(?:you|we|i)\s+(?:(?:please|pls|just|maybe|also)\s+)*)(?=\S)", Loose),
        TtAskTail = new(@"\s*(?:吗|么|嘛|吧|呢|\bplease\b|\bfor\s+me\b)*\s*[?？。.!！]*\s*$", Loose),
        TtPastZh = new(@"(?:昨[天晚]|前[天晚]|大前天|上周|上个?(?:星期|礼拜|月|学期)|去年)[^\n]*(?:[去上做打吃看见玩考开学练跑写交来过完到聊买参加])(?:(?:羽毛|篮|足|网|排|乒乓)?球|瑜伽|课|饭|电影|会|试|步|书|歌|街|山|剧|展|火锅|咖啡)?了(?:一[次场节个趟]|两[次场节个趟])?(?:瑜伽|球|课|饭|电影|会)?(?:[啊呀呢哦]|[。！!~～\s])*$", Loose),
        TtPlansZh = new(@"记得|记一?下|记上|提醒|加[进到上个一]|安排|下周|下个?(?:星期|礼拜|月)|明[天晚早]|后天|今[天晚]|改|推|挪|调|延|取消|不用|别|要(?!是)|得(?=[去交上考])|需要|打算|准备|再约|[吗么？?]", Loose),
        TtPastEn = new(@"^\W*(?:(?:so|and|btw|oh|well|hey)[,\s]+)*(?:last\s+(?:week|month|night|year|semester|(?:mon|tues|wednes|thurs|fri|satur|sun)day)|yesterday|(?:\w+\s+){1,2}(?:days?|weeks?)\s+ago)(?:[,\s]+(?:morning|afternoon|evening|night|(?:at\s+|around\s+)?(?:noon|midnight|\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?)))*[,\s]+(?:I|we|he|she|they)\s+(?:only\s+|also\s+|already\s+)?(?:had|was|were|did|went|took|missed|played|met|saw|finished|attended|studied)\b"
            + @"|^\W*(?:(?:so|and|btw|oh|well|hey)[,\s]+)*(?:I|we)\s+(?:only\s+|also\s+|already\s+)?(?:had|went|did|took|played|met|saw|attended|studied|finished)\b[^?]*\b(?:yesterday|last\s+(?:week|month|night|year|semester|(?:mon|tues|wednes|thurs|fri|satur|sun)day))\b", Loose),
        TtPlansEn = new(@"\?|\b(?:need|want|add|put|schedule|remind|move|moved|change[ds]?|due|next|tomorrow|tonight|today|again|must|should|have\s+to|going\s+to|will|cancel\w*|postpone\w*|note|log|record)\b", Loose),
        TtLittle = new(@"就|吧|应该|不对|对|是|改|换|行|好|那|嗯|哦|\b(?:ok(?:ay)?|then|so|make|it|no|yes|actually|sorry|let['’]?s|go|with|try)\b", Loose);

    /// <summary>「上周一晚上七点我去做瑜伽了，周四六点又去了」, "last week I had yoga Monday 7pm and Thursday 6pm": told, nothing to put down or to ask about.</summary>
    private static bool ToldOfPast(string message) => message.Length <= 160 && !message.Contains('\n')
        && (message.Any(SearchTerms.IsCjk) ? TtPastZh.IsMatch(message) && !TtPlansZh.IsMatch(message) : TtPastEn.IsMatch(message) && !TtPlansEn.IsMatch(message));

    private const string TtManyEn = @"(?:two|three|four|five|half|some|most|one|a\s+few|several|many)\s+(?:of\s+(?:us|them|the\s+\w+(?:\s+\w+)?|my\s+\w+(?:\s+\w+)?)|people|members|persons)",
        TtManyZh = @"(?:大家|多数人?|大多数人?|大部分人?|一半的?人|(?:我们|组里|他们|班上)?(?:有)?(?:[两三四五六几]|好几|一)个(?:人|组员|同学)|有人|别人|他们|她们|组员们?|同学们)";

    private static readonly Regex
        TtOthersEn = new(@"\b(?:doesn['’]?t|does\s+not|won['’]?t|don['’]?t|didn['’]?t)\s+(?:really\s+)?(?:work|suit)\b|\b(?:nobody|no\s+one|" + TtManyEn + @"|(?:he|she|they|[a-z]{2,14}))\s+(?:(?:said|says)\s+(?:that\s+)?(?:they|he|she)\s+)?(?:can['’]?t|cannot|can\s+not|can)\s+(?:make\s+it|make\s+\w+day|come\s+on)\b"
            + @"|\b(?:is|are|would\s+be)\s+(?:a\s+)?(?:bad|better|best|good|fine|not\s+(?:so\s+)?(?:good|great|possible|ideal))\s+(?:day\s+|time\s+)?for\s+(?:me|us|him|her|them|every\w+|most|all|some|the\s+others|" + TtManyEn + @"|[a-z]{2,14})\s*[.!]*\s*$"
            + @"|^\W*(?:(?:but|and|so|also|because|since)\s+)?" + TtManyEn + @"\s+(?:already\s+)?(?:have|has|are|is|will\s+be|need|must|got)\b|\b(?:room|hall|court|lab|library|classroom|venue|place|slot)\s+(?:is|are|was|will\s+be)\s+(?:already\s+|fully\s+)*(?:taken|occupied|full|closed|not\s+(?:free|available|open)|unavailable|(?<=(?:already|fully)\s+)booked)\b"
            + @"|\b(?!(?:I|we)\b)[a-z]{2,14}\s+(?:prefers|would\s+(?:prefer|rather|like))\b[^.!?]*\w+day\b", Loose),
        TtOthersZh = new(TtManyZh + @"[^，,。；;！!？?\n]{0,16}?(?:要?上课|有课|有事|要?打工|要?考试|要?回家|方便|合适|有空|没空|没时间|不行|不在|来不了|去不了|到不了|开不了|参加不了|走不开|更好|好一点|可以来?)(?:一点|一些|的)?(?:[啊呀呢吧哦]|[。.！!~\s])*$"
            + @"|(?:教室|场地|房间|会议室|球场|实验室|场馆|位[子置]|图书馆|体育馆)[^，,。；;！!？?\n]{0,8}?(?:被(?:人)?(?:占|订|约|借)|订满|约满|满了|不开|关门|关了|停用|占用|用不了|不能用)[^，,。；;！!？?\n]{0,4}$|(?:都说|说)[^，,。；;！!？?\n]{0,8}?(?:不行|不方便|来不了|开不了|没空|有事)(?:[啊呀呢哦]|[。.！!\s])*$", Loose),
        TtDeedZh = new(@"记|加[进到上个一]|提醒|安排(?!了)|改|推|挪|调|延|取消|帮我|给我|订|约[^满]", Loose), TtDeedEn = new(@"\b(?:add|put|schedule|remind|book(?!ed)|move|change|cancel|postpone|push|shift|instead|then|so\s+let|let['’]?s)\b|\?", Loose);

    private static readonly Regex TtPutTo = new(@"(?<=[\p{IsCJKUnifiedIdeographs}A-Za-z\d)）]\s*)(?:(?:放|排|定|安排|约)到|放在(?=[^，,。；;！!？?\n]*吧[。.！!\s]*$)|(?<=^[^，,。；;！!？?\n]{0,10}[把将][^，,。；;！!？?\n]{2,12})放在)(?=\s*(?:(?:下+个?|这个?|本)?(?:周|星期|礼拜)[一二三四五六日天末\d]|今[天晚]|明[天晚早]|大?后天|\d{1,2}\s*[月号日点:：]|[一二两三四五六七八九十]{1,3}(?:点|月|号)|上午|下午|早上|晚上|中午|傍晚|元旦|圣诞)[^，,。；;！!？?\n再做写去看的里]{0,12}(?:吧|好了|就行|就好|行|可以)?[。.！!\s]*$)", Loose),
        TtPutWho = new(@"^[^，,。；;！!？?\n我把将]{1,6}?(?:都|也)?(?:想|打算|考虑|建议|希望)(?:要)?(?=[把将])", Loose),
        TtPutLead = new(@"把|将|那[场次个]?|这[场次个]?|我们?|咱们?|你|的|就|也|都|不如|要不|干脆|还是|可以|能不能|想|请|帮我|麻烦|好[的吧]?|行|[\s\p{P}]", Loose);

    /// <summary>「小组会放到四点吧」, 「把小组会排到周三」 (12-25): said of a thing that is there it is moved; 到四点 was read as the hour at which it ends. Of any other thing it is a plan to put down.</summary>
    private async Task<string> PutToAsync(string message, CancellationToken ct) =>
        message.Length <= 60 && !message.Contains('\n') && TtPutTo.Match(message) is { Success: true } put && SaidWhole(message[..put.Index], await NamesThereAsync(ct).ConfigureAwait(false)).MaxBy(n => n.Length) is { } name
        // 「小组会的材料放到周三的文件夹里」 is about something else
        && TtPutLead.Replace(IntentFrame.WithoutDatesAndTimes(TtPutWho.Replace(message[..put.Index], string.Empty).Replace(BareName(name), " ", StringComparison.OrdinalIgnoreCase)), string.Empty).Length == 0 ? TtPutTo.Replace(message, "改到", 1) : message;

    /// <summary>"two of us have class on Tuesday at 3", 「周三大家都方便一点」, 「周二三点那个教室被占了」 (12-25): whom a day suits. No plan of the student's, so nothing is put down and no hour is asked for.</summary>
    private bool OthersTime(string message) => message.Length <= 90 && !message.Contains('\n') && (message.Any(SearchTerms.IsCjk) ? TtOthersZh.IsMatch(message) && !TtDeedZh.IsMatch(message) : TtOthersEn.IsMatch(message) && !TtDeedEn.IsMatch(message))
        && ImageEvents.DatesIn(message, FrameClock().Date).Select(d => d.Date.Date).Distinct().Count() <= 1;

    /// <summary>A sentence with a name, a day and an hour of its own under a question about another thing: 「家教周六下午两点到四点」 is no answer to 「12月20日已经过去了。还要加吗？」.</summary>
    private bool SomethingElse(string message, string title) => message.Length <= 160 && !message.Contains('\n') && SaysDay(message) && HourSaid.IsMatch(message) && !ChangeAsked.IsMatch(message) && !AsksByForm(message)
        && NamedIn(message, title, strict: false) == 0 && NameFromSentence(message) is { } name && TtLittle.Replace(PointWord.Replace(ContentOf(name), string.Empty), string.Empty).Trim().Length >= 2;
}
