using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-26: two things in one sentence ("signed the lab contract, and add massage on july 8", 「小测不要了，换成收拾行李，周三十二点」). Where the rules could not part it they read it as one, and then
/// the day of the one thing went to the other: of 742 pairs written by somebody who did not know the rules, most of the wrong answers and all wrong changes were of this kind ("move the dentist to 11 and
/// the group meeting to 4 pm" gave a dentist from eleven to four). So a model that understands parts such a sentence first, and each part is carried out by itself; and a change that was read from a
/// sentence nobody has parted is shown and not written.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        SpCutEn = new(@"(?<!\b(?:dr|mr|mrs|ms|prof|st|vs|no|[ap]\.m))\.\s+|[;!?\n]+\s*|,\s+|\s+(?:and|n|&|also|oh|plus|btw)(?=\s)[,\s]*", Loose),
        SpCutZh = new(@"[，,。；;！!？?\n]+\s*|(?<=[\u4e00-\u9fff])(?<!(?:周|星期|礼拜)[一二三四五六日天])\s+(?=[\u4e00-\u9fff])|另外|还有(?![啥什没几多])|顺便|对了|再就是|然后", RegexOptions.CultureInvariant),
        // the words that name no thing: orders, days and hours, small words
        SpIdleEn = new(@"\b(?:add|put|set|move[ds]?|moving|push(?:ed)?|pull|shifted|change[ds]?|reschedule[ds]?|postpone[ds]?|delay(?:ed)?|bring|make|start(?:s|ing|ed)?|call(?:ed)?|rename|mark|tick|cross|delete|remove|cancel(?:led|ed)?|drop|scrap|clear|book|note|remind|schedule|plan|block|keep|give|take|takes|get|got|gotta|gonna|have|has|had|having|need|needs|want|wanna|would|will|shall|can|cant|could|should|must|may|might|is|are|was|were|be|been|being|am|do|does|did|done|dont|im|ive|its|it|that|this|these|those|there|here|the|an|a|my|our|your|his|her|their|i|we|you|he|she|they|me|us|him|them|to|at|on|in|of|for|from|by|with|until|till|before|after|about|around|between|into|onto|off|out|up|down|over|back|and|or|but|so|then|also|too|as|if|when|what|whats|where|which|who|how|why|not|no|yes|yeah|ok|okay|please|pls|thanks|thx|just|only|really|actually|maybe|instead|rather|now|again|still|already|finally|first|next|last|later|earlier|sooner|early|late|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|more|another|other|else|all|every|each|any|anything|something|everything|nothing|thing|things|time|times|day|days|week|weeks|weekend|month|today|tomorrow|tmrw?|tonight|morning|afternoon|evening|night|noon|midday|midnight|hour|hours|hr|hrs|minute|minutes|min|mins|half|quarter|past|oclock|am|pm|(?:mon|tues|wednes|thurs|fri|satur|sun)day|mon|tue|tues|weds?|thu|thur|thurs|fri|sat|sun|january|february|march|april|june|july|august|september|october|november|december|jan|feb|mar|apr|jun|jul|aug|sept?|oct|nov|dec|free|busy|long|longer|short|shorter|due|deadline|said|says|say|tell|let|lets|know|see|go|going|goes|come|comes|coming|right|good|fine|great|better|best|sure|sorry|wait|well|hey|hi|hello|oh|um|yo|like|works?|both|same|there['’]s|end|ends|finish(?:es)?)\b|\b\d+(?:st|nd|rd|th|am|pm|h|min)?\b|[^A-Za-z ]", Loose),
        SpIdleZh = new(@"[一二两三四五六七八九十\d]{1,3}点(?:[一三]刻|半|[一二三四五六七八九十\d]{1,3}分?)?|[\d:：/.\-]+|[点周星期礼拜下上这本][一二三四五六日天]|大?后天|今[天晚]|明[天早晚]|昨[天晚]|[早晚]上|上午|中午|下午|傍晚|凌晨|时候|时间|日子|日程|任务|截止|提醒|安排|加[个上到]?|记[得住下上一]?|改[成到为在]?|换[成到]?|挪到?|移到?|推[迟后到]?|提前|延[后期]?|删[掉除]?|取消|去掉|不要|做完|弄完|写完|搞定|完成|办好|交[了上]?|帮我?|请|麻烦|谢谢?|什么|怎么|哪[里儿天个]?|几[点号个]?|多少|多久|还有|有空|没有|没事|可以|能不能|行不行|好不好|对不对|应该|可能|大概|左右|开始|结束|小时|分钟|刻钟|钟头|别的|其他|我们?|你们?|他们?|她们?|它们?|自己|[一二两三四五六七八九十百半零几个点号日月年天周次把给跟和与在到从去来要想得会能就都也还再又先那这的地了着过吧啊呢吗嘛哦嗯呀哈哎诶是有不没很太真好行对上下里前后中间完说叫让才只最更最]|[^\p{IsCJKUnifiedIdeographs}A-Za-z]", RegexOptions.CultureInvariant),
        SpActs = new(@"\bdropped\b|\bon\s+(?:my|the)\s+(?:to-?do\s+)?list\b|\b(?:is|are)\s+(?:now\s+)?(?:on|in|at)\s+(?:zoom|teams|online|campus|room|lab|hall|block|the\s+(?:lab|library|hall|gym|office|cafe|canteen))\b|\b(?:add|put|move[ds]?|push(?:ed)?|shift(?:ed)?|change[ds]?|reschedule[ds]?|postpone[ds]?|delay(?:ed)?|make|rename|mark|tick|cross|delete|remove|cancel(?:led|ed)?|drop|scrap|remind|finished|submitted|handed|turned|sent|signed|returned|paid|gave|renewed|done|bought|booked|called|named|fell\s+through|fell\s+out|(?:is|was)\s+off|not\s+happening|(?:don['’]?t|do\s+not|no\s+longer)\s+need|goes|lasts|ends?|wrong)\b|用不着|不用|不需要|没有了|黄了|泡汤|不办|写错|记错|说错|搞错|弄错|不对|才对|叫|设成|加|改|换|挪|推[迟后到]|提前|延[后期]|删|取消|去掉|不要了|不去了|没了|提醒|记[得下上一]|交了|交上|[做写弄看读填背]完了?|还了|搞定|完成|办好|解决了", Loose),
        SpAsks = new(@"\b(?:what|whats|when|where|which|how|who)\b|\b(?:check|see|tell\s+me|find\s+out|let\s+me\s+know)\s+(?:if|whether)\b|(?:看看|查一?下|确认一?下|告诉我)[^，,。]{0,12}(?:是不是|有没有|会不会|放不放|撞不撞)|\bam\s+i\s+free\b|\bany(?:thing|\s+\w+)\b|\bdo\s+i\s+have\b|什么|啥|哪|几|多少|多久|有空|有没有|有事|有课", Loose);

    // what is said of the thing in front: a change with no thing of its own
    private static readonly Regex
        SpGoesOnZh = new("^(?:所以|就|那就|现在|那|这次|能不能|可不可以|能否|可以|时间|我们?|[，,\\s])*(?:(?:改|换|挪|移|推|调|搬)(?:到|成|在|至|去|(?=(?:早上|上午|中午|下午|晚上)?[一二两三四五六七八九十\\d]{1,3}[点:：]))|(?:晚|早|提前|推迟|延后|往后|往前|少|多|缩短|延长|压缩)[^，,。]{0,6}(?:小时|钟头|分钟|刻钟|天))", RegexOptions.CultureInvariant),
        SpGoesOnEn = new(@"^(?:so\s+|and\s+|now\s+)*(?:(?:it['’]?s|its|it\s+is|it\s+was)\s+)?(?:now\s+)?(?:moved|changed|pushed|switched|shifted)\s+to\b|^(?:so\s+)?(?:it['’]?s|its|it\s+is)\s+(?:now\s+)?(?:in|at|on)\b", Loose);

    /// <summary>The pieces of a sentence and where each begins; a piece has matter when it says something by itself: a thing with its day, its hour or what is to be done with it, or a question.</summary>
    // the weather, a day off, a full day: why something is moved, and nothing by itself ("it's going to rain on Monday, move badminton to Tuesday")
    private static readonly Regex
        SpWhyEn = new(@"^\W*(?:(?:so|and|oh|ugh|btw|since|as|because|cos|cause|looks\s+like|i\s+(?:heard|think)|apparently)[,\s]+)*(?:(?:it['’]?s|its|it\s+is|it\s+will|it['’]?ll|there['’]?s|there\s+is|there\s+will\s+be)\s+(?:(?:going\s+to|gonna|supposed\s+to|meant\s+to|a|an|be|some|heavy|so|too|really|very|pretty|quite)\s+)*(?:rain(?:ing|y)?|snow(?:ing|y)?|storm(?:y|s)?|thunder\w*|flood\w*|haz[ey]|hot|cold|wind(?:y)?|(?:public\s+)?holiday|strike|power\s+cut|crazy|packed|hectic)\b|(?:mon|tues|wednes|thurs|fri|satur|sun)day\s+(?:is|looks|will\s+be)\s+(?:(?:a|an|too|so|really|way|very|pretty|already)\s+)*(?:(?:public\s+)?holiday|packed|full|crazy|hectic|busy|bad|tight|rainy|stormy))", Loose),
        SpWhyZh = new(@"^(?:因为|听说|好像|据说|看样子|[，,\s])*(?:(?:下?周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|大后天|那天|今晚|明晚|\d{1,2}[号日])?(?:早上|上午|中午|下午|晚上)?(?:好像|可能|应该|据说)?(?:要|会|有|是|又|还)*(?:下(?:大|暴|小)?[雨雪]|暴雨|台风|刮风|打雷|停电|停水|放假|公共假期|太[满挤忙热冷]了?|(?:排|安排)得?(?:很|太|好)?满了?)(?:了|啊|呢)?$", RegexOptions.CultureInvariant);

    private static List<(int At, string Text, bool Matter)> PiecesOf(string said)
    {
        var chinese = said.Any(SearchTerms.IsCjk);
        var pieces = new List<(int, string, bool)>();
        var from = 0;
        foreach (var (at, length) in (chinese ? SpCutZh : SpCutEn).Matches(said).Select(m => (m.Index, m.Length)).Append((said.Length, 0)))
        {
            if (at < from) continue;
            var piece = said[from..at];
            if (piece.Trim().Length > 1 || piece.Any(char.IsDigit)) pieces.Add((from, piece.Trim(), Matter(piece.Trim()) && !(chinese ? SpWhyZh : SpWhyEn).IsMatch(piece)));
            from = at + length;
        }

        // 「统计作业那天写错了，周日」, "quiz 3 | 取消了": a thing, and what is said of it in the piece behind it
        var parts = new List<(int At, string Text, bool Matter)>();
        (int At, string Text, bool Matter)? now = null, next = null;
        foreach (var p in pieces.Select(x => (At: x.Item1, Text: x.Item2, Matter: x.Item3)))
        {
            if (now is not { } cur) { now = p; continue; }
            if (next is { } begun)
            {
                var both = said[begun.At..(p.At + p.Text.Length)];
                if (p.Matter && Names(p.Text)) { now = (cur.At, said[cur.At..(begun.At + begun.Text.Length)], cur.Matter); next = null; cur = now.Value; }
                else if (p.Matter || Matter(both)) { parts.Add(cur); now = (begun.At, both, true); next = null; continue; }
                else { next = (begun.At, both, false); continue; }
            }

            if (p.Matter && cur.Matter && (chinese ? SpGoesOnZh : SpGoesOnEn).IsMatch(p.Text)) now = (cur.At, said[cur.At..(p.At + p.Text.Length)], true);
            else if (p.Matter && cur.Matter) { parts.Add(cur); now = p; }
            else if (cur.Matter && !p.Matter && Names(p.Text) && !SpTalk.IsMatch(p.Text)) next = p;
            else now = (cur.At, said[cur.At..(p.At + p.Text.Length)], cur.Matter || p.Matter || Matter(said[cur.At..(p.At + p.Text.Length)]));
        }

        if (now is { } last) parts.Add(last);
        return parts;

        bool Names(string piece)
        {
            var thing = (chinese ? SpIdleZh : SpIdleEn).Replace(piece, " ");
            return chinese ? thing.Count(SearchTerms.IsCjk) >= 2 || Regex.IsMatch(thing, "[A-Za-z]{3}") : Regex.IsMatch(thing, "[A-Za-z]{3}") && !Regex.IsMatch(piece, @"^(?:at|in|with|because|cos|since|so|but)\b", Loose);
        }

        bool Matter(string piece)
        {
            if (SpTalk.IsMatch(piece) || SpOnlyAsks.IsMatch(piece)) return false;
            var when = HourSaid.IsMatch(piece) || (chinese ? SpWhenZh : SpWhenEn).IsMatch(piece);
            var asks = AsksByForm(piece) || piece.EndsWith('?') || piece.EndsWith('？') || SpAsksHead.IsMatch(piece);
            when = when || SpLong.IsMatch(piece);   // 「西班牙语课得留一个半小时」
            if (SpAlone.IsMatch(piece) && said.Replace(piece, " ", StringComparison.Ordinal) is var others && Names(others) && (HourSaid.IsMatch(others) || (chinese ? SpWhenZh : SpWhenEn).IsMatch(others))) return true;
            return asks && piece.Length >= (chinese ? 4 : 9) || Names(piece) && (when || SpActs.IsMatch(piece) || SpOver.IsMatch(piece));
        }
    }

    // 「书顺手还掉了哈」
    private static readonly Regex SpOver = new(@"(?:还|交|写|做|弄|洗|寄|付|办|缴|背|买)(?:掉|完|好)?了[哈啊啦呀嘿]?\s*$", RegexOptions.CultureInvariant);

    private static readonly Regex
        // "if the group meeting moves to 10am, will i still make the dentist?" is one question
        SpIf = new(@"^\W*(?:(?:so|and|but|ok(?:ay)?|hey)[,\s]+)*(?:if|what\s+if|suppose|supposing|assuming)\b|^(?:那|不过|对了|[，,\s])*(?:如果|要是|假如|假设|万一|假使)", Loose),
        SpAsksHead = new(@"^\W*(?:(?:so|and|but|oh|also|then|please|pls|can\s+you|could\s+you)\s+)*(?:(?:check|see|tell\s+me|find\s+out|let\s+me\s+know)\s+(?:if|whether)|what|whats|what['’]s|when|whens|where|wheres|which|how|who|am\s+i|are\s+we|do\s+i|do\s+we|does\s+(?:it|that|this|the|my)|is\s+(?:it|that|there|the|my)|any(?:thing|\s+\w+)|can\s+i|will\s+i)\b|^(?:那|还|也|我|[，,\s])*(?:有没有|有什么|有啥|什么时候|几点|哪天|哪里|多少)|(?:有空|有事|有课|冲突|撞)(?:吗|么|没|不)?[？?\s]*$", Loose),
        SpLong = new(@"\b(?:\d+(?:\.\d+)?|an?|one|two|three|four|half\s+an)\s*(?:hours?|hrs?|minutes?|mins?|days?|weeks?)\b|(?:[\d.一两二三四五六七八九十半]+\s*个?\s*半?\s*(?:小时|钟头|分钟|刻钟))", Loose),
        // what somebody did or said, how a day was: no part of what is asked for
        SpTalk = new(@"^(?:今天|昨天|刚刚?|我|他|她|他们|我们|跟|和|与|[，,\s])*[^，,。]{0,6}(?:聊了|聊过|谈了|谈过|见了面|见过|吵了|说好了|说了一声|答应了?|同意了?)(?:一?下|一会儿?)?[啊呢吧了]*$|^(?:今天|真的?|太|好|我|[，,\s])*(?:够了|累死?了?|烦死?了?|忙死?了?|爽|开心|难过|倒霉|糟糕|气死我?了?|服了|完蛋了?|崩溃)[啊呢吧了]*$|^\W*(?:oh\s+|so\s+|ok(?:ay)?\s+|well\s+)*(?:i|we|she|he|they)\s+(?:just\s+)?(?:talked|spoke|chatted|met|saw|ran\s+into|said\s+yes|agreed)\b(?!.*\b\d)[^,]*$|^\W*what\s+an?\s+\w+(?:\s+\w+){0,3}$|^\W*(?:i\s+am|i['’]?m|im)\s+(?:so\s+|really\s+|very\s+)?(?:tired|sick|done|happy|sad|stressed|exhausted|bored|late)\b[^,]{0,20}$", Loose),
        // "ok?", 「可以吗」: whether it may be done, and nothing new
        SpOnlyAsks = new(@"^\W*(?:(?:is\s+that|that['’]?s|would\s+that\s+be|does\s+that)\s+)?(?:ok(?:ay)?|right|yeah|please|pls|fine|alright|work|good|cool|sounds\s+good|(?:can|could|will|would)\s+you(?:\s+(?:please|do\s+(?:that|it|this)))*|you\s+know|got\s+it|deal)(?:\s+(?:for\s+you|with\s+you))?\W*$|^\W*(?:这样|你看|那|都)?(?:好吗|行吗|可以吗|对吗|对吧|是吧|是吗|行不行|好不好|可不可以|能不能|怎么样|ok吗?|没问题吧?|知道吗|懂吗|成吗|好|行|可以)\W*$", Loose),
        SpWhenZh = new(@"[周星期礼拜][一二三四五六日天]|今[天晚]|明[天早晚]|后天|\d+[号日月]|[一二三四五六七八九十]+[号月]|[早晚]上|[上下]午", RegexOptions.CultureInvariant),
        SpWhenEn = new(@"\b(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|mon|tues?|weds?|thu(?:rs?)?|fri|sat|sun|today|tomorrow|tmrw?|tonight|next\s+week|noon|\d{1,2}(?:st|nd|rd|th)|\d{1,2}\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d{1,2})\b|\bat\s+\d", Loose),
        SpTail = new(@"(?:[\s,，;；。.!！、]*(?:\b(?:and|also|oh|then|plus|btw)\b|另外|还有|再|然后|顺便|对了)?)+$", Loose);

    /// <summary>Two things or more are said in it.</summary>
    internal static bool SeveralParts(string said) => said.Length is > 7 and <= 260 && (said.Length > 11 || said.Any(SearchTerms.IsCjk)) && !said.Contains('\n') && PiecesOf(said).Count(p => p.Matter) > 1;

    /// <summary>More than one of the things has a day, an hour or a number of its own, so that the one may be taken for the other ("the notes are done, move badminton to Saturday" has only one).</summary>
    private bool SeveralSayWhen(string said) => SegmentsOf(said).Count(s => SaysWhen(s) || BareHourIn(s) is not null || s.Any(char.IsDigit) || MinutesSaid(s) is not null || ShiftSaid(s) is not null) > 1;

    /// <summary>Each thing with all the words that belong to it: from where it begins to where the next one begins.</summary>
    internal static List<string> SegmentsOf(string said)
    {
        var starts = PiecesOf(said).Where(p => p.Matter).Select(p => p.At).ToList();
        if (starts.Count < 2) return [said];
        starts[0] = 0;
        return [.. starts.Select((at, i) => SpTail.Replace(said[at..(i + 1 < starts.Count ? starts[i + 1] : said.Length)], string.Empty).Trim()).Where(s => s.Length > 1)];
    }

    // the whole sentence, while one of its plain sentences is checked against its own part: a day or an hour may stand in the part before it ("on the 23rd at 2 job fair, then at 9 game night")
    private string? _ofWhole;

    // the day of the part before the one that is checked, and that of this one for the next
    private DateTime? _dayOfPart, _dayOfNext;

    // which of the plain sentences are shown and not written
    private readonly HashSet<int> _shownAt = [];

    private static readonly Regex SpVerb = new(@"\b(?:move|push|shift|change|reschedule|bring|put)\b", Loose), SpAnd = new(@"^\W*(?:(?:and|also|then|plus)[,\s]+)+", Loose);

    // the turn whose sentence says one thing for all its parts, as a model read it: "i have class until 4, so move gym to 5"
    private int _oneThing = -9;
    private (Meaning Read, int Turn)? _oneRead;   // what the model read in it
    private (string Raw, string Typed, int Turn)? _oneRaw;   // and as it wrote it: the same sentence is not asked for twice

    /// <summary>「攀岩那个在学生活动中心，例会往后一刻钟」, "mentor call at the old gym and phone repair 45 minutes later": two clauses that each name one thing of the calendar, and not the same one.</summary>
    private async Task<List<string>?> TwoNamedAsync(string said, CancellationToken ct)
    {
        if (said.Length is < 12 or > 160 || AsksByForm(said)) return null;
        var english = !said.Any(SearchTerms.IsCjk);
        var pieces = (english ? SpCutEn : SpCutZh).Split(said).Select(p => p.Trim()).Where(p => p.Length > 2).ToList();
        if (pieces.Count != 2) return null;
        var names = await NamesThereAsync(ct).ConfigureAwait(false);
        var each = pieces.Select(p => SaidWhole(p, names).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } called ? called : names.Where(n => n.Length > 1 && SaidIn(p, n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } whole ? whole
            : names.Where(n => n.Length > 3 && n.All(SearchTerms.IsCjk) && p.Contains(n[^2..], StringComparison.Ordinal) && names.Count(o => o.EndsWith(n[^2..], StringComparison.Ordinal)) == 1).ToList()).ToList();
        return each[0] is [var first] && each[1] is [var second] && !first.Equals(second, StringComparison.OrdinalIgnoreCase) && Says(pieces[0], first) && Says(pieces[1], second) ? pieces : null;

        // more than the name and small words
        bool Says(string piece, string name) => english ? Regex.Matches(piece, "[A-Za-z]{2,}|\\d+").Count(w => !name.Contains(w.Value, StringComparison.OrdinalIgnoreCase) && w.Value.ToLowerInvariant() is not ("the" or "my" or "our" or "and" or "with" or "for")) > 1
            : piece.Where(SearchTerms.IsCjk).Count(ch => !name.Contains(ch)) > 1;
    }

    // "make it 30 min", 「改两小时」, beside something else that has a name and a time of its own
    private static readonly Regex SpAlone = new(@"^\W*(?:(?:ok(?:ay)?|so|and|then|pls|please|just)[,\s]+)*(?:make|push|move|change|cut|extend|shorten)\s+(?:it|that|this)\b.*\d|^(?:那|就|[，,\s])*(?:把它)?(?:改|挪|推|提前|推迟|延长|缩短|换)(?:成|到|为)?(?:[\d一两二三四五六七八九十半]|周|星期|明|后|下)", Loose);

    /// <summary>A sentence of several things, parted by the model and each carried out by itself; null when it says one thing, when the reading does not hold, or when there is no such model.</summary>
    private async Task<ChatReply?> SeveralFirstAsync(string typed, ChatTurn? turn, CancellationToken ct)
    {
        if (!CanUnderstand || !LooksTwice || !ClassifyByModel || CurrentFrame is { Waiting: not "none" } || _letterAsked is not null || typed.Contains('\n') || WorkNow.WantsText(typed) || WorkNow.BringsText(typed) && (typed.Length > 160 || OneLineNotice(typed) is not null || WorkNow.NamesRewrite(typed))) return null;   // 「翻译成英文：老师，我明天要去医院，能不能请假一天」 is one thing
        var asShown = InItsWeek(PlainTimes(typed, FrameClock()).Trim());   // the lines the model is shown are chosen by the words as they were typed
        var said = await AsReadAsync(typed, ct).ConfigureAwait(false);
        var twoNamed = SeveralParts(said) ? null : await TwoNamedAsync(said, ct).ConfigureAwait(false);
        if (twoNamed is null && !SeveralParts(said) && !(NwReader && said.Length is > 11 and <= 260 && NwTwoSaid.IsMatch(said)) || SpIf.IsMatch(said)) return null;
        // several hand-ins with their days, two plain questions about a course plan: the rules know these forms, and nothing has to be waited for
        if (DuesInARow(said, !said.Any(SearchTerms.IsCjk)) is not null || (said.Any(SearchTerms.IsCjk) ? WkCanMakeZh : WkCanMakeEn).IsMatch(said)) return null;
        // "the assignment is 2 days late, i would have got 80, what do i get": three parts of one question, in a form the program knows as a whole
        if (PlainMoreSaid(said, !said.Any(SearchTerms.IsCjk)) is { } oneForm && oneForm != said && !SeveralParts(oneForm)) return null;
        var (talked0, noCourse0) = (_planTalk, _noCourse);
        var halves0 = await PlanHalvesAsync(said, ct).ConfigureAwait(false) is not null;
        (_planTalk, _noCourse) = (talked0, noCourse0);
        if (halves0) return null;
        var segments = twoNamed ?? SegmentsOf(said);
        if (segments.All(s => (s.Any(SearchTerms.IsCjk) ? PmoDueItemZh : PmoDueItemEn).IsMatch(s) && Regex.IsMatch(s, @"\bdue\b|交|截止", Loose))) return null;   // "essay due monday, slides due wednesday, survey due friday"
        _shownAt.Clear();
        var stood = StandsAt();
        MeantTurn? meant = null;
        var one = false;
        Meaning? onlyRead = null;
        string? asWritten = null;
        _turnNo++;
        try
        {
            var chinese = said.Any(SearchTerms.IsCjk);
            var before = _talkSoFar.Where(t => _turnNo - t.Turn <= 4 && FrameClock() - t.At <= TimeSpan.FromMinutes(10)).TakeLast(2).Select(t => (t.Said, t.Answer)).ToList();
            var lines = await MeaningLinesAsync(asShown, chinese, before, ct).ConfigureAwait(false);
            _meantNames = [.. lines.Select(l => l.Name).Distinct()];
            _onlyShown = false;
            var raw = await SmallAsync("meaning", MeaningSystem(chinese), MeaningReader.User(chinese, FrameClock(), lines.Select(l => l.Text).ToList(), before, typed, MeaningExamples(chinese, typed, before.LastOrDefault().Answer)), MeaningForm, ct, MeaningLimit, meaning: true).ConfigureAwait(false);
            asWritten = raw;
            if (MeaningReader.Parse(raw) is not { } read) return null;
            if (NwReader) read = OqHours(read, said);   // OwnQuestions.cs
            if (NwReader && OqLost(read, said) is { } lost9) { NoteMeant("not used: " + lost9); return null; }
            read = ArRemindTask(RelKept(WorkedOut(Related(await SpelledAsync(read, ct).ConfigureAwait(false), said, lines), said, lines, before)), said);   // Relations.cs, WorkedOut.cs
            NoteLeaning(read, lines);
            read = ByItsForms(read, said);   // a question and an order under "ask": the order is carried out as one
            // "departs 4.55 now lands 6.15": the start and the end of one thing are one change (12-27)
            read = OrdersInUsualForm(ChangesInUsualForm(InUsualForm(read, said, _meantNames, string.Join("\n", before.Select(b => b.Said))), said, lines), said, lines);
            one = read.Say.Count == 1;
            onlyRead = read;
            // "am i free on 1 september, and if yes when is bus to the airport": two questions, each answered by itself (12-27)
            var onlyAsks = read.Kind == MeaningReader.Ask;
            if (read.Kind != MeaningReader.Order && !onlyAsks || read.Say.Count < 2 || !onlyAsks && OrdersNothing(said)) return null;
            var told = string.Join("\n", before.Select(b => b.Said + "\n" + b.Answer));
            // 「今天跟孙老师聊了，组会定在下周五四点。把我的电影院上班删了」: three pieces and two things; each plain sentence belongs to the piece that shares most with it
            List<string>? wider = null;
            if (read.Say.Count != segments.Count)
            {
                var ofEach = read.Say.Select(s => segments.Select((g, i) => (i, By: Shares(s, g))).OrderByDescending(x => x.By).First()).ToList();
                if (ofEach.All(x => x.By > 0) && ofEach.Select(x => x.i).Distinct().Count() == ofEach.Count)
                {
                    // 「面试定下来了，下周四下午两点，…，还有睡个午觉…」: what stands alone in front of a piece may hold its name
                    wider = [.. ofEach.Select((x, k) => string.Join("，", segments.Skip(k == 0 ? 0 : ofEach[k - 1].i + 1).Take(x.i - (k == 0 ? -1 : ofEach[k - 1].i))))];
                    segments = [.. ofEach.Select(x => segments[x.i])];
                }
                else if (read.Say.Count < segments.Count && ofEach.Count(x => x.By == 0) == 1 && ofEach.Where(x => x.By > 0).Select(x => x.i).ToList() is var taken && taken.Distinct().Count() == taken.Count && taken.SequenceEqual(taken.Order()))
                {
                    // "im at the clinic for the 28th one, they squeezed me in. so mark that done? also add follow up 11 jan 9am"
                    var lostAt = ofEach.FindIndex(x => x.By == 0);
                    var (from1, until1) = (lostAt == 0 ? 0 : ofEach[lostAt - 1].i + 1, lostAt == ofEach.Count - 1 ? segments.Count : ofEach[lostAt + 1].i);
                    if (until1 <= from1) return null;
                    var free = string.Join(chinese ? "，" : ", ", segments.Skip(from1).Take(until1 - from1));
                    segments = [.. ofEach.Select((x, k) => k == lostAt ? free : segments[x.i])];
                }
                else if (read.Say.Count < segments.Count) return null;
            }

            // "laundry at 6 and shift at the cinema on the 13th 5.30-6.30", read with the shift first: each plain sentence to the part it shares its words with
            // (12-27: "flight home 9 jan 11.40am, and need to be at the airport 9.30", read with the airport first: both share the day with both parts, so the order that shares most in all is taken)
            if (wider is null && read.Say.Count == segments.Count
                && segments.Select(g => read.Say.Select((s, i) => (i, By: Shares(s, g))).OrderByDescending(x => x.By).First()).ToList() is var turned && turned.All(x => x.By > 0) && turned.Select(x => x.i).Distinct().Count() == turned.Count && segments.Select((g, k) => Shares(read.Say[k], g)).Sum() < turned.Sum(x => x.By))
                read = read with { Say = [.. turned.Select(x => read.Say[x.i])] };

            if (read.Say.Count == segments.Count)
            {
                var plain = new List<string>();
                _ofWhole = said;
                (_dayOfPart, _dayOfNext) = (null, null);
                (_sayCount, _saysAll, _partSays) = (1, [], read.Say);
                for (var i = 0; i < segments.Count; i++)
                {
                    // each plain sentence against its own part: the day of the one thing is no day of the other
                    var (say, mine, asks) = (read.Say[i], segments[i], onlyAsks || AsksPlainly(read.Say[i]));
                    // "move the dentist to 11 and the group meeting to 4 pm": one verb for both
                    if (i > 0 && !asks && !chinese && !ChangeAsked.IsMatch(mine) && MeantThingTo.IsMatch(mine) && SpVerb.Match(segments[i - 1]) is { Success: true } verb) mine = verb.Value + " " + SpAnd.Replace(mine, string.Empty);
                    (_onlyShown, _onlyTold, _intoText, _asSaid, _noOrder) = (false, false, false, false, false);
                    var kept1 = CheckedSentence(say, read.Lean, !asks, mine, told, before, chinese, lines);
                    var sure = kept1 is not null && !_onlyShown && !SaysAnother(mine) && !MeantOthersWish.IsMatch(mine) && !MoveAsked.Doubtful(mine)
                        && (OrdersItself(mine) || MeantFactNow.IsMatch(said) && OrdersChange(mine) && (SaysWhen(mine) || OneDay(mine) is not null) && !MeantOthers.IsMatch(mine) || i > 0 && OrdersChange(mine) && MeantThingTo.IsMatch(mine) && ChangeAsked.IsMatch(segments[i - 1]));
                    if (kept1 is null)
                    {
                        _soft = true;
                        try { kept1 = CheckedSentence(say, read.Lean, !asks, mine, told, before, chinese, lines); }
                        finally { _soft = false; }
                    }

                    if (kept1 is null && wider is not null && i < wider.Count && wider[i] != mine)
                    {
                        kept1 = CheckedSentence(say, read.Lean, !asks, wider[i], told, before, chinese, lines);
                        if (kept1 is not null) mine = wider[i];
                    }

                    // 「我周五考试几点，还有前一天晚上…」: the day of what was asked about
                    if (asks && _dayOfNext is null | (chinese ? "前|头" : "before") is var beside1 && Regex.IsMatch(string.Join(" ", segments.Skip(i + 1)), beside1, RegexOptions.IgnoreCase) && lines.FirstOrDefault(l => l.Day is not null && l.Name.Length > 1 && (kept1 ?? say).Contains(l.Name, StringComparison.OrdinalIgnoreCase)) is { } askedOf) _dayOfNext = askedOf.Day;
                    _dayOfPart = _dayOfNext ?? _dayOfPart;
                    // 「例会挪到明天了 演示一结束就开」: the second piece says when, and names nothing
                    if (kept1 is null && Regex.IsMatch(mine, "[一完束后]\\S{0,3}就(?:开|走|去|来|回|出发|开始|散)[了吧啊]?[。！!\\s]*$", RegexOptions.CultureInvariant)) { NoteMeant("only told: " + mine); if (plain.Count > 0) _shownAt.Add(plain.Count - 1); continue; }
                    // its own part was the wrong one, or holds only half of it: "this tuesday? job fair at 11.30, almost forgot, and reply to the housing office asap, today if possible" (12-27)
                    if (kept1 is null && NwReader)
                    {
                        (_onlyShown, _onlyTold, _intoText, _asSaid, _noOrder) = (false, false, false, false, false);
                        (_sayCount, _saysAll) = (read.Say.Count, read.Say);
                        try { kept1 = CheckedSentence(say, read.Lean, !asks, said, told, before, chinese, lines); }
                        finally { (_sayCount, _saysAll) = (1, []); }
                        if (kept1 is null && OwnWords(mine, chinese).Length < (chinese ? 2 : 4)) { NoteMeant("left out, it says nothing by itself: " + mine); continue; }
                    }

                    if (kept1 is null) NoteMeant("as it was typed: " + mine);
                    plain.Add(kept1 ?? mine);
                    if (!sure) _shownAt.Add(plain.Count - 1);
                }

                meant = new MeantTurn(read with { Say = plain }, typed, true);
            }
            else
            {
                meant = CheckedMeaning(read, said, chinese, lines, before) is { Kind: MeaningReader.Order or MeaningReader.Ask, Say.Count: > 1 } kept
                    ? new MeantTurn(kept, typed, kept.Kind == MeaningReader.Order && !_onlyShown && !SaysAnother(said) && !MeantOthersWish.IsMatch(said) && !segments.Any(p => MoveAsked.Doubtful(p) || !AsksByForm(p) && !OrdersChange(p) && !(NwReader && SaysWhatChanges(p) && Against(p) is null)))
                    : await SoftReadingAsync(typed, read, ct).ConfigureAwait(false);
                if (meant is not { Read: { Kind: MeaningReader.Order or MeaningReader.Ask, Say.Count: > 1 } }) meant = null;
            }
        }
        finally
        {
            _turnNo--;
            (_ofWhole, _dayOfPart) = (null, null);
            if (meant is null)
            {
                BackTo(stood);
                if (one) (_oneThing, _oneRead) = (_turnNo + 1, (onlyRead!, _turnNo + 1));
                if (asWritten is not null) _oneRaw = (asWritten, typed, _turnNo + 1);
            }
        }

        if (meant is null) return null;
        NoteMeant("several things, each by itself");
        // 「简历周日到期，今天明天哪会儿能改」, heard as two orders with a share of 0.63, moved the last day (2B, 12-28): the share counts for each of them
        if (asWritten is not null) _kindSure = MeaningReader.Forked(asWritten).Sure;
        return await CarryOutAsync(meant, typed, turn, ct).ConfigureAwait(false);

        static int Shares(string say, string part)
        {
            if (say.Any(SearchTerms.IsCjk))
            {
                var there = part.Where(c => SearchTerms.IsCjk(c) || char.IsAsciiDigit(c)).ToHashSet();
                // 「前一晚要装车 九点」 and 「把School outreach visit改到早上七点」, whose name stands there in the other language: the same hour
                var hours = Regex.Matches(say, "[一二两三四五六七八九十]{1,3}点").Count(m => Regex.IsMatch(part, $"(?<![一二两三四五六七八九十]){m.Value}"));
                return hours + SpIdleZh.Replace(say, " ").Where(SearchTerms.IsCjk).Distinct().Count(there.Contains) * 2 + Regex.Matches(say, @"\d+").Count(m => Regex.IsMatch(part, $@"(?<!\d){m.Value}(?!\d)"));
            }

            return Regex.Matches(SpIdleEn.Replace(say, " "), "[A-Za-z]{3,}").Select(m => m.Value.ToLowerInvariant()).Distinct().Count(w => Regex.IsMatch(part, $@"\b{Regex.Escape(w[..Math.Min(w.Length, 5)])}", RegexOptions.IgnoreCase)) * 2
                + Regex.Matches(say, @"\d+").Count(m => Regex.IsMatch(part, $@"(?<!\d){m.Value}(?!\d)"));
        }
    }
}
