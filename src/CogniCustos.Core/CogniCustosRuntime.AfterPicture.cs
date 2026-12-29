using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-29, the walk through the demo and 301 used sentences with a picture sent before each talk: a picture earlier in the talk took sentences that had nothing to do with it. "When is Test 1 of ABC123?" was told
// "That one is already under To confirm", because an item of the picture was a "Lab test"; "What does it cover?" was asked of the picture; and with 「要加哪条？」 open, every sentence was told 「没听出是哪一条」,
// 38 of 99 in one set. Now the talk is on the picture only while it is spoken of, and an open list is answered by a pick, an "all", a "none" or words that point at an item; whatever else is said puts it aside.
public sealed partial class CogniCustosRuntime
{
    /// <summary>The last thing typed came with the picture or asked on about it; a word of thanks in between, and a button, change nothing.</summary>
    private bool _onPicture, _usedPicture;

    private static readonly Regex
        // "what time is it now", "is it going to rain", "its raining so hard": this "it" is no thing
        ApNoThing = new(@"\bwhat(?:['’]?s|\s+is)?\s+(?:the\s+)?(?:time|day|date)\s+(?:is\s+)?it\b(?!\s+(?:on|at|start|end|begin|due))|\b(?:is\s+it|it['’]?s|it\s+(?:is|was|looks|feels|got))\s+(?:(?:gonna|going\s+to|so|really|very|too|already|still|kinda|pretty|super)\s+)*(?:rain|snow|pour|hot|cold|warm|sunny|windy|dark|late|early|noisy|loud|quiet)(?:y|ing)?\b|\bhow(?:['’]?s|\s+is)\s+it\s+going\b", Loose),
        // what a sentence that asks something of a picture begins with, or holds
        ApOrders = new(@"^\W*(?:(?:and|ok(?:ay)?|so|then|please|pls|can\s+you|could\s+you|now|also)[,\s]+)*(?:explain|translate|read|tell|show|summari[sz]e|describe|check|look|list|give|add|put|save|make|find|say|repeat|compare|what|which|when|where|who|why|how|is|are|was|were|do|does|did|can|could|will|would|should|and|about)\b|[?？]", Loose),
        ApCjk = new(@"[\u3400-\u9fff]"),
        // "can i add my class timetable from a screenshot?", 「能用截图加课表吗」: any picture at all, and what is asked is how the program works
        ApAnyPicture = new(@"^(?!.*\b(?:this|that|the|these|those|last|my)\s+(?:\w+\s+)?(?:image|picture|screenshot|photo)s?\b)\W*(?:(?:so|and|ok(?:ay)?|hey|hi|btw|also|then|what\s+if)[,\s]+)*(?:can|could|how|do|does|is|are|will|would|should|what|if|may)\b.*\b(?:(?:an?|any|some|another)\s+(?:\w+\s+)?(?:image|picture|screenshot|photo)|(?:images|pictures|screenshots|photos)\b)"
            + @"|^(?!.*(?:[这那上]一?张|刚才?|图里|图中|图片里|图片上|照片里|照片上|截图里|截图上|(?:帮|给|替)我?(?:看|读|认|识别|翻)|看(?:一?下|看)))[^，,。]*(?:能不能|可不可以|能|可以|怎么|如何|支持)[^，,。]{0,10}(?:用|从|拿|靠|发|传|拍|贴|导入|识别|读|看|认)[^，,。]{0,6}(?:图片|截图|照片)"
            // 「我妈刚发了一桌子菜的照片过来」, "my roommate posted a photo of the snow": another photo, and nothing is asked
            + @"|^(?!.*(?:[这那上]一?张|图里|图上|图中|图片里|图片上|照片里|照片上|截图里|截图上|[?？]))[^，,。]{0,8}(?:[妈爸姐哥弟妹他她]|奶奶|爷爷|外婆|外公|家里|家人|室友|舍友|朋友|同学|队友|对象|男友|女友|群里|有人|学长|学姐|学弟|学妹|老师|我)[^，,。]{0,6}(?:发|传|寄|晒|分享|拍|洗|修)(?:了|给|来|过来|的)[^，,。]{0,16}(?:图片|截图|照片)"
            + @"|^(?!.*(?:\b(?:this|that|the|these|those)\s+(?:\w+\s+)?(?:image|picture|pic|screenshot|photo)s?\b|\?))\W*(?:\w+\s+){0,3}?(?:mom|mum|mother|dad|father|sister|brother|roommate|housemate|flatmate|friends?|cousin|gf|bf|girlfriend|boyfriend|someone|somebody|everyone|grandma|grandpa|aunt|uncle|classmate|senior|she|he|they|i)\s+(?:\w+\s+){0,3}?(?:sent|posted|shared|showed|took|texted)\b.*\b(?:image|picture|pic|screenshot|photo)s?\b", Loose),
        // 「明天就是周六了耶」, "its already friday": a remark about the day, and no item of that day is picked
        ApDayRemark = new(@"(?:就|都|又|已经|终于|快)(?:是|到|要到)?(?:周|星期|礼拜)[一二三四五六日天末]了|^\W*(?:今天|明天|后天|明儿|今儿)(?:是|到)?(?:周|星期|礼拜)[一二三四五六日天末](?:了|啦|咯)[耶啊呀哈诶欸哎啦哦噢呢诶\p{P}\s]*$|\b(?:it['’]?s|its|it\s+is|is|tomorrow['’]?s)\s+(?:already|finally|almost|nearly)\s+(?:the\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun|week)(?:day|end)\b", Loose),
        // "waiting for the email", 「等老师邮件呢」: told, and no mail is asked for
        ApWaitsMail = new(@"\b(?:wait(?:ing|s)?|hoping)\s+(?:for|on)\s+(?:(?:the|an?|their|his|her|my|that|some)\s+)?(?:\w+\s+)?(?:e-?mails?|mails?)\b|(?:在等|还在等|等着|等)[^，,。？?]{0,8}(?:邮件|来信|回信)", Loose),
        // 「还书那个延两天吧」: no item of a picture is put off before it is in
        ApLater = new(@"延(?:后|迟|期|长|[一两二三四五六七八九十几\d])|推(?:迟|后|到)|往[后前](?:推|挪|移)|提前|拖(?:到|几|一|两)|续(?:借|约|订)|\b(?:postpone|delay|push\s+(?:it\s+)?back|extend|renew)\b", Loose),
        ApClockNow = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey|btw|oh|hm+|wait)[,\s]+)*what(?:['’]?s|\s+is)?\s+(?:the\s+)?time\s*(?:is\s+it)?\s+(?:right\s+)?now\W*$|^\W*(?:那|对了|诶|欸|哎|请问)?现在(?:是)?(?:几点|什么时间|什么时候)(?:钟)?(?:了|啦)?\W*$", Loose),
        ApDateNow = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey|btw|oh|hm+|wait)[,\s]+)*what(?:['’]?s|\s+is)?\s+(?:the\s+|today['’]?s\s+)?(?:day|date)(?:\s+(?:is\s+it|today|now|is\s+today|is\s+it\s+today))*\W*$|^\W*(?:那|对了|请问)?(?:今天|现在)(?:是)?(?:几号|几月几号|星期几|周几|礼拜几)(?:了|啦)?\W*$", Loose),
        // 「我再想想」, "let me think about it": nothing is picked, and the list need not come again at once
        ApThinks = new(@"想想|想一想|想一下|考虑|再说|再看|不急|晚点(?:再|吧)|回头|\b(?:think|not\s+sure|dunno|don['’]?t\s+know|decide|maybe\s+later|later\s+maybe|get\s+back\s+to\s+you|give\s+me\s+a\s+(?:sec|min\w*))\b", Loose),
        // 「第14周干嘛」, 「周三有啥」: the week or the day is asked about, and no item is picked
        ApDoing = new(@"干嘛|干啥|干什么|做什么|做啥|有啥|有什么|讲什么|讲啥|上什么|上啥|\bwhat(?:['’]?s|\s+is)?\s+(?:on|up|happening|going\s+on|there)\b", Loose),
        // 「组长说可能改到周四开 还没定呢」: this 呢 asks nothing
        ApStillZh = new(@"(?:还没|还不|还在|正在?|才|可|都|着|得很|忙|早着)[^？?]*呢[。！!~～\s]*$", Loose),
        ApThanks = new(@"^\W*(?:(?:ok(?:ay)?|great|nice|cool|good|perfect|thanks?|thank\s+you|thx|ty|got\s+it|alright|sure|so\s+much|a\s+lot|嗯+|好的?|行|对的?|谢谢你?|多谢|知道了|明白了?|收到|terima\s+kasih|baik(?:lah)?|[你了啦吧啊呀哈])[\s\p{P}]*)+$", Loose),
        // 「参加」, 「加班」 and "what's on my schedule" put nothing in
        ApPuts = new(@"(?<![参增更外])加(?!班|油|起来|倍|速|分|快|强)|添|(?:记|写|排|放|存|录|塞)(?:进|到|上|下|入)|安排上|(?:也|都|全)要|要(?=第|那|这|[。！!，,\s]*$)|\b(?:add|put|save|include|take|want|stage)\b", Loose),
        ApAsksWhich = new(@"什么|哪|几点|几号|几天|多久|多少|怎么|为什么|谁|^\W*(?:(?:so|and|ok(?:ay)?|hey|wait|btw|but)[,\s]+)*(?:what|when|where|which|who|why|how)\b|\b(?:did|do|does|have|had|was|were)\s+(?:i|we|you|it|that|the)\b", Loose),
        ApPoints = new(@"[这那][个条场节次项份]|[这那][几些两俩]|它们?|\b(?:the|that|this)\s+(?:\w+\s+){0,2}ones?\b|\b(?:those|these|them)\b", Loose),
        ApSmall = new(@"[的地得那这嗯好啊吧呢呀哦哈了要我就是想只先再给让也还和跟与个条项场节次份几两行对吗嘛按照算不用别没下午上午早上晚上中午前后早晚新旧边头]|另一|另外|其他|"
            + @"\b(?:ok(?:ay)?|yes|yeah|yep|no|nah|nope|nvm|never|mind|just|also|too|and|a|an|of|about|as|well|then|only|with|i|i['’]?d|i['’]?ll|we|like|need|choose|pick|go|let['’]?s|think|guess|maybe|there|is|are|was|be|would|please|both|either|other|another|others|the|these|those|them|they|instead|sorry|hmm+|um+|so|but|not|don['’]?t|do|morning|afternoon|evening|night|early|earlier|later|latest|earliest|am|pm|from|picture|photo|image|screenshot|first|last|at|for|by|it['’]?s)\b|[\s\p{P}\p{S}]", Loose);

    /// <summary>A question by its words or its form. 「那几个我都想去」 asks nothing, though 「几个」 does.</summary>
    private static bool ApAsks(string words) => ApThoseFew.Replace(words, "那些") is var plain && (AQuestion.IsMatch(plain) || AsksByForm(plain));

    private static readonly Regex ApThoseFew = new(@"[这那]几[个条场节次项份位]?", RegexOptions.CultureInvariant);

    /// <summary>"can you write an email to the internship company thanking them for the invite": the "them" stands in the sentence itself, and nothing in it points at the picture.</summary>
    private static bool ApWrites(string message) => !AboutPicture.IsMatch(message) && (MeantWritesMail.IsMatch(message) || WorkNow.WantsText(message)) && !ApItself.IsMatch(message);

    /// <summary>
    /// The cards that wait came out of a picture, and the talk went on to something else: "yes add it" behind "you are free at 4:30" is that session, and no card of the picture; "does it keep
    /// updating itself after that" asks about the page just told (12-29).
    /// </summary>
    private bool ApLeftBehind => !_onPicture && CurrentFrame is { Waiting: "none", Source: "image", Candidates.Count: > 0 } && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1;

    /// <summary>「群里发的考试通知截图 能直接加进日历吗」: the reader names the page on pictures, and no word points at the one that was sent.</summary>
    private bool ApPageNamed => _meant is { Read: { Kind: MeaningReader.App, Lean: { Length: > 5 } page }, Typed: { Length: > 0 } typed } && page.StartsWith("page:", StringComparison.Ordinal) && page != "page:none" && !ApThisPicture.IsMatch(typed);

    private static readonly Regex
        ApThisPicture = new(@"[这那上刚]一?[张个幅]|刚才|(?:图|图片|照片|截图)(?:里|上|中)|\b(?:this|that|the|these|those)\s+(?:\w+\s+)?(?:image|picture|pic|screenshot|photo)s?\b", Loose),
        // "can it read a webpage if i give it the link", 「那能读网页吗」: what the program can do
        ApOfProgram = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey|btw|also|but|then)[,\s]+)*(?:can|does|will|could|would|is)\s+it\s+(?:(?:also|even|actually|automatically|still|be\s+able\s+to|able\s+to)\s+)*(?:read|open|work|sync|send|remind|handle|understand|support|save|export|import|delete|speak|recogni[sz]e|scan|run|update|keep|notify|connect|access|use|search|translate|learn|remember|write|talk|listen|hear|back\s+up)\b"
            + @"|^(?:那|它|还有|然后|也|还|[，,\s])*(?:能不能|可不可以|能|可以|会|支持|要).{0,8}(?:网页|网址|语音|手机|微信|联网|断网|离线|备份|同步|更新).{0,6}(?:吗|么|不|呢)", Loose);

    private static readonly Regex ApItself = new(@"\b(?:it|its|this|that|these|those)\b|[这那][个张些条场次封份]|它", Loose);

    /// <summary>The words ask to put something in: "add the second one too", 「第二个也加上可以吗」; not 「我什么时候加的」, "when did I add the test".</summary>
    private static bool PutsItIn(string words) => ApPuts.IsMatch(words) && !ApAsksWhich.IsMatch(words);

    /// <summary>"its raining so hard here", "nah ill just hide them next time": there is an "it" or a "them" in it, and nothing is asked of a picture.</summary>
    private static bool ApOnlySays(string message)
    {
        if (ApNoThing.IsMatch(message)) return true;
        if (!ApCjk.IsMatch(message)) return !ApOrders.IsMatch(message);
        // 「也帮我加上吧」 is about what the picture held
        if (ApPoints.IsMatch(message) || AQuestion.IsMatch(message) || PutsItIn(message) || !ApStillZh.IsMatch(message) && (message.TrimEnd('？', '?', ' ', '。').EndsWith('呢') || AsksByForm(message))) return false;
        return ApSmall.Replace(IntentFrame.WithoutDatesAndTimes(message), string.Empty).Length >= 3;   // 「那就先这样吧」 is short; 「那我先去图书馆占座了」 says something of its own
    }

    /// <summary>The one item of a picture that was just told of: 「加上吧」 right behind it is that one.</summary>
    private (OpenFrame Frame, int At, int Turn)? _apTold;

    /// <summary>The turn whose sentence is taken as it stands, for it answers the picture's list, picks an item or asks of one; and the turn in which that was done, which no second look puts aside.</summary>
    private int _apSure = -1, _apTook = -1;

    private bool _apAsked, _apAdds;

    /// <summary>The turn a picture came with.</summary>
    private int _imageTurn = -9;

    private static readonly Regex
        // what is asked of an item: its day, its hour, its place, or which items there are
        ApAskedOf = new(@"几点钟?|(?:什么|啥)时候|哪[一几]?天|几[号月日]|周几|星期几|礼拜几|多久|时间|日期|在?(?:哪里?|哪儿)|哪个(?:教室|地方|房间|考场)|地点|地方|教室|考场|房间|有?(?:什么|啥)(?:安排|活动|事情?|日程)?|有?哪些|有?几[个条项]|别的|其他|开始|结束|写|说|考|开|办|举行|"
            + @"\b(?:what|when|where|which|time|times|date|dates|day|days|room|rooms|venue|place|hall|start|starts|end|ends|begin|begins|held|happening|how|long|say|says|said|again|details?|info|exactly|going|happen|many|else|anything|something|other)\b", Loose),
        // 「那小测呢」, "what about the presentation", "and the quiz?"
        ApWeekday = new(@"^(?:[这下本]个?)?(?:周|星期|礼拜)[一二三四五六日天]$|^(?:(?:this|next|on)\s+)?(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?$", Loose),
        ApThatDay = new(@"(?:的)?[那这当]一?天|当日|\b(?:that|the\s+same)\s+day\b|\bthe\s+day\s+of\b", Loose),
        ApWorth = new(@"占(?:了)?(?:多少|几)|多少分|几分(?!钟)|几成|比重|权重|百分之几|\b(?:worth|weigh(?:t|ts|ting|tage)?|percent(?:age)?|how\s+many\s+marks|count(?:s)?\s+(?:for|toward))\b", Loose),
        ApHasWorth = new(@"[%％]|百分之|\d\s*分(?!钟)|\b(?:percent|marks?|weight(?:ing|age)?)\b", Loose),
        ApGoesOn = new(@"呢\W*$|\b(?:what|how)\s+about\b|^\W*and\s+(?:the|my)\b[^?]*\?\W*$", Loose),
        ApItsPicture = new(@"(?:刚才?|刚刚|上面|前面)?(?:发的|发给你的)?[这那]?[张幅个条份]?(?:图片?|截图|照片|海报|通知|公告|消息)(?:里面?|上面?|中)?|里面|上面|活动|安排|日程|事情?|内容|"
            + @"\b(?:in|on|from|at|for|my|does|do|did|it|its|it['’]?s|can|could|you|have|has|there|picture|image|screenshot|photo|pic|notice|poster|announcement|message|sent|just|earlier)\b", Loose),
        ApTellMe = new(@"^\W*(?:(?:你|请|麻烦|帮我|能不能|可以)[，,\s]*)*(?:(?:用|看|根据|按照?|从|照着?|对着)[，,\s]*)?(?:(?:这|那)?[张幅个条份]?(?:图片?|照片|截图|通知|海报)(?:里面?|上面?|中)?)[，,\s]*(?:(?:(?:帮我)?(?:告诉|跟|和)我(?:说(?:一下|说)?|讲(?:一下|讲)?)?|帮我(?:看|查)(?:一下|看|下)?|看看|查查|说说|回答我?)[，,：:\s]*)+"
            + @"|^\W*(?:(?:please|can\s+you|could\s+you)\s+)*(?:(?:use|look\s+at|read|check)\s+(?:this|the|that)\s+(?:picture|image|photo|screenshot|notice|poster)\s+(?:and|to)\s+)?tell\s+me(?:\s+(?:from|using|with|by)\s+(?:this|the|that)\s+(?:picture|image|photo|screenshot|notice|poster))?[,:\s]+", Loose),
        ApOtherOne = new(@"另外?(?:那)?[一1]?[个条项场]|另一|还有(?:那)?[一1]?[个条项场]|剩下(?:的|那)|\b(?:the\s+)?other(?:\s+one|\s+thing|\s+event)?\b", Loose),
        // 「看一下这张通知」, "what is this": nothing more than to look at it
        ApLooks = new(@"^\W*(?:(?:你|帮我|给我|麻烦|请|来)[，,\s]*)*(?:看(?:一?下|一?看|看看)?|瞧(?:一?下|一?瞧)|读(?:一?下|一?读)|认(?:一?下))(?:这|那)?(?:一)?[张个条幅份]?(?:图片?|照片|截图|通知|公告|海报|消息)?(?:里面?|上面?)?(?:都)?(?:写了?|说了?|是|有)?(?:些)?(?:什么|啥)?(?:吧|呗|哈|呢)?\W*$"
            + @"|^\W*这(?:一)?[张个条幅份]?(?:图片?|照片|截图|通知|公告|海报|消息)?(?:里面?|上面?)?(?:都)?(?:写了?|说了?|讲了?|是|有)(?:的是)?(?:些)?(?:什么|啥)(?:安排|内容|意思|东西|事)?(?:呀|啊|呢)?\W*$"
            + @"|^\W*(?:这|那)?(?:张|个)?(?:图片?|照片|截图|通知)(?:里面?|上面?)?(?:都)?(?:写了?|说了?|讲了?|有)(?:的是)?(?:些)?(?:什么|啥)(?:安排|内容|活动|事)?(?:呀|啊|呢)?\W*$"
            + @"|^\W*(?:(?:hey|hi|ok(?:ay)?|so|please|pls)[,\s]+)*what(?:['’]?s|\s+is)\s+(?:written\s+)?(?:in|on)\s+(?:this|the|that)\s+(?:picture|image|notice|poster|photo|screenshot|pic|announcement)\W*$"
            + @"|^\W*(?:(?:hey|hi|ok(?:ay)?|can\s+you|could\s+you|please|pls)[,\s]+)*(?:what(?:['’]?s|\s+is|\s+does)\s+(?:this|it)(?:\s+(?:say|about|picture|image|notice))*|(?:look|have\s+a\s+look|take\s+a\s+look)\s+at\s+(?:this|it)(?:\s+(?:picture|image|notice|poster|photo|screenshot|pic))?|(?:check|read|see)\s+(?:this|it)(?:\s+(?:picture|image|notice|poster|photo|screenshot|pic))?(?:\s+out)?(?:\s+for\s+me)?|(?:here(?:['’]?s|\s+is)|this\s+is)\s+(?:the|a|my|our)\s+(?:picture|image|notice|poster|photo|screenshot|announcement))\W*$", Loose);

    /// <summary>
    /// "What time is the quiz in the picture", "what about the other one", 「图里那个小测是几点」: told by the program from what it read in the picture. A model was asked, and the 2B gave the presentation the
    /// room of the quiz; the 4B offered to "create a task in the database" (12-29). Null: something else is asked, or the picture holds no item.
    /// </summary>
    private async Task<ChatReply?> ApItemsToldAsync(string typed, IReadOnlyList<ImageEventCandidate> items, bool look, CancellationToken ct)
    {
        // 「用这张图告诉我考试在哪里」: the question is what stands behind it
        if (ApTellMe.Match(typed) is { Success: true, Length: > 0 } tellMe && typed.Length - tellMe.Length >= 3) typed = typed[tellMe.Length..].Trim();
        if (items.Count == 0 || items.Any(c => c.Sent is not null) || typed.Length > 80 || PutsItIn(typed) && !ApAsksWhich.IsMatch(typed) || LeavesOut(typed) || MoveWords.IsMatch(typed) || AsksToDelete(typed)) return null;
        var today = FrameClock().Date;
        var frame = CurrentFrame is { Source: "image" } there && there.Candidates.Count == items.Count && there.Candidates.Select(c => c.Title).SequenceEqual(items.Select(c => c.Title), StringComparer.Ordinal) ? there : null;
        IReadOnlyList<ImageEventCandidate>? told = null;
        if (look) told = items;
        else
        {
            var other = ApOtherOne.IsMatch(typed);
            if (!ApAskedOf.IsMatch(typed) && !ApGoesOn.IsMatch(typed) || ApThatDay.IsMatch(typed)) return null;
            var words = ApItsPicture.Replace(ApAskedOf.Replace(ApOtherOne.Replace(typed, " "), " "), " ");
            told = ProgramPick(items, ApItsPicture.Replace(typed, " "), today);
            // "the other one": the one that was not told of, or that is not put away yet
            if (told is null && other)
            {
                var known = new List<ImageEventCandidate>();
                for (var i = 0; i < items.Count; i++)
                    if (_apTold is var (f0, at0, _) && ReferenceEquals(f0, frame) && at0 == i || await StateAsync(items[i]).ConfigureAwait(false) is "waits" or "in") known.Add(items[i]);
                told = items.Except(known).ToList() is { Count: > 0 and <= 5 } others && known.Count > 0 ? others : null;
            }

            // "where is it held", 「几点开始」: the one just told of
            if (told is null && _apTold is var (f1, at1, turn1) && ReferenceEquals(f1, frame) && _turnNo - turn1 <= 2 && !AboutPicture.IsMatch(typed) && ApLeft(words, items).Length <= 1) told = [items[at1]];

            // none is named: the one there is, or each with its day and its hour
            told ??= Regex.IsMatch(words, @"\p{L}{2,}") && ApLeft(words, items).Length > 1 ? null : items;
            if (told is null || ApLeft(words, told).Length > 1) return null;
            // 「那明天下午两点的是什么」: a day that none of these is on
            if (ImageEvents.DatesIn(typed, today) is { Count: > 0 } days && !told.Any(c => days.Any(d => d.Date.Date == c.Date.Date || ApWeekday.IsMatch(d.Text) && d.Date.DayOfWeek == c.Date.DayOfWeek))) return null;
        }

        var lines = new List<string>();
        var open = new List<int>();
        foreach (var c in told.Take(6))
        {
            var state = await StateAsync(c).ConfigureAwait(false);
            if (state == "out") open.Add(items.ToList().IndexOf(c));
            // a card that was changed since is told as it stands now, beside what the picture says
            var now = state == "waits" && Waits(c) is { } card && WhenOf(card.Changes[0].Payload) is var stands && stands != FrameMessages.WhenOf(c, today: today) && stands != FrameMessages.WhenOf(c) ? stands : null;
            lines.Add(FrameMessages.T479Line(c.Title + ": " + FrameMessages.WhenOf(c, saidEnd: true, today) + (string.IsNullOrWhiteSpace(c.Place) ? string.Empty : ", " + c.Place.Trim()), state, now));
        }

        if (frame is null)
        {
            frame = NewFrame("image", typed);
            frame.Candidates.AddRange(items);
        }

        if (frame.Waiting is "which") frame.Waiting = "none";
        frame.Aside = true;   // "the second one", typed later, still picks from it
        frame.ToldTurn = _turnNo;
        _apTold = told.Count == 1 ? (frame, items.ToList().IndexOf(told[0]), _turnNo) : null;
        if (told.Count > 1) _manyListed = (told.Select(CandidateLine).ToList(), null, _turnNo);
        var add = CandidateActions(frame, leave: false);
        var offered = add.Where(a => open.Any(i => a.Id.EndsWith(":pick:" + (i + 1), StringComparison.Ordinal)) || open.Count == items.Count && a.Id.EndsWith(":all", StringComparison.Ordinal)).ToList();
        NoteMeant("told from what was read in the picture");
        return FrameReply(FrameMessages.T479(lines), offered);

        Proposal? Waits(ImageEventCandidate c) => Gate.Pending().FirstOrDefault(p => p.Changes is [{ Target: PlannerTools.TargetScheduleAdd } one] && PlannerTools.SplitPlace(Field(one.Payload, "title")).Title.Trim().Equals(c.Title.Trim(), StringComparison.OrdinalIgnoreCase));

        async Task<string> StateAsync(ImageEventCandidate c)
        {
            if (Waits(c) is not null) return "waits";
            var day = c.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if ((await Schedule.ListRangeAsync(day, day, ct).ConfigureAwait(false)).Any(b => (c.Start.Length == 0 || b.Start == c.Start) && PlannerTools.SplitPlace(b.Title ?? string.Empty).Title.Contains(c.Title, StringComparison.OrdinalIgnoreCase))) return "in";
            return MessageDays.Passed(c, today) ? "past" : "out";
        }
    }

    /// <summary>
    /// "when is the presentation", 「展示在哪个教室」, behind a picture that says so and before anything of it is put down: nothing in the calendar has that name, and the 2B was given a page of the guide,
    /// or another entry (12-29). An item of the picture is asked of by a word of its own, or the one just told of by "it" or by nothing at all.
    /// </summary>
    private async Task<bool> ApAsksItemAsync(string said, OpenFrame f, CancellationToken ct)
    {
        if (!ApAskedOf.IsMatch(said) && !ApGoesOn.IsMatch(said) || PutsItIn(said) || LeavesOut(said) || MoveWords.IsMatch(said) || ApThatDay.IsMatch(said) || ApNoThing.IsMatch(said) || ApClockNow.IsMatch(said) || ApDateNow.IsMatch(said)) return false;
        var words = ApItsPicture.Replace(ApAskedOf.Replace(ApGoesOn.Replace(said, " "), " "), " ");
        var chinese = said.Any(SearchTerms.IsCjk);
        var named = NamedByTitle(IntentFrame.WithoutDatesAndTimes(said), f.Candidates);
        if (named.Count == 0) return _apTold is var (its, _, turn) && ReferenceEquals(its, f) && _turnNo - turn <= 1 && ApLeft(words, []).Length <= 1;
        if (ApLeft(words, named).Length > 1) return false;
        var most = named.Max(c => SharedWith(said, c.Title, chinese).Length);
        return !(await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => SharedWith(said, n, chinese).Length is > 0 and var shared && shared >= most);
    }

    /// <summary>「展示那天我还有别的事吗」, "am i free on the day of the presentation": the day of that item of the picture is put in its place, for only the picture has it.</summary>
    private string ApDayOfItem(string typed)
    {
        if (typed.Length > 80 || !ApThatDay.IsMatch(typed) || CurrentFrame is not { Waiting: "none", Source: "image", Candidates.Count: > 0 } f) return typed;
        var chinese = typed.Any(SearchTerms.IsCjk);
        var m = chinese ? Regex.Match(typed, @"(?<x>[^，,。？?！!\s]{2,14}?)(?:的)?[那这当]一?天", Loose) : Regex.Match(typed, @"\b(?:on\s+)?the\s+(?:same\s+)?day\s+(?:of|as)\s+(?:the\s+|my\s+)?(?<x>[^,.?!]{3,40}?)(?=\W*$|\s+(?:am|do|is|are|can|what|will)\b)", Loose);
        if (!m.Success || NamedByTitle(m.Groups["x"].Value, f.Candidates) is not [var one] || ApLeft(m.Groups["x"].Value, [one]).Length > 1) return typed;
        var put = typed[..m.Index] + (chinese ? $"{one.Date.Month}月{one.Date.Day}日" : "on " + one.Date.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)) + typed[(m.Index + m.Length)..];
        NoteMeant("the day of an item of the picture: " + put);
        return put;
    }

    /// <summary>What <see cref="ApLeaveListAsync"/> found the sentence to be is done at once: the item is told of, or picked.</summary>
    private async Task<ChatReply?> ApDirectAsync(string message, CancellationToken ct)
    {
        if (_apAdds && _apSure == _sentenceFrom && !_secondLook)
        {
            _apTook = _sentenceFrom;
            return await FollowUpOnPictureAsync(message, ct).ConfigureAwait(false);
        }

        if (_apSure != _sentenceFrom || _secondLook || CurrentFrame is not { Source: "image" or "text", Candidates.Count: > 0 } f) return null;
        if (_apAsked && await ApItemsToldAsync(message, f.Candidates, look: false, ct).ConfigureAwait(false) is { } told)
        {
            _apTook = _sentenceFrom;
            return Program(message, told, "picture");
        }

        if (await AnswerWhichAsync(message, ct).ConfigureAwait(false) is not { } which) return null;
        _apTook = _sentenceFrom;
        RecordRequest(message, new Trace { Model = "program:item" }, which.Answer, null);
        return which;
    }

    /// <summary>「加上吧」 right behind the one item that was told of; 「加 12/18 那个」 after another of the picture's items was put away: the words are taken as they stand (12-29).</summary>
    private bool ApPicksNow(string said)
    {
        if (said.Length > 40 || LeavesOut(said) || MoveWords.IsMatch(said) || AsksToDelete(said) || CurrentFrame is not { Waiting: "none", Source: "image" } f) return false;
        var also = AlsoWords.IsMatch(said);
        // "both", 「两个都要」, behind the items that were told
        if ((f.Aside || f.StagedPicks.Count > 0) && _turnNo - f.ToldTurn <= 1 && SaysAll(said, f.Candidates.Count, f.Candidates.Count(c => !MessageDays.Passed(c, FrameClock().Date)))) return true;
        // "and the other one too", 「还有第一个」
        if ((also || PutsItIn(said)) && (f.Aside || f.StagedPicks.Count > 0) && ApOtherOne.IsMatch(said) && !ApAsks(said) && ApLeft(ApOtherOne.Replace(said, " "), f.Candidates).Length <= 1) return true;
        if (also && (f.Aside || f.StagedPicks.Count > 0) && Ordinal.IsMatch(said) && !ApAsks(said) && ApLeft(said, []).Length <= 1) return true;
        // 「第三个」, "the first one", alone, after an item of the list was put down or after a remark in between: read as "move it to the third", and as small talk (12-29)
        if ((f.Aside || f.StagedPicks.Count > 0) && _turnNo - Math.Max(f.ToldTurn, _imageTurn) <= 5 && Ordinal.IsMatch(said) && !ApAsks(said) && ApLeft(Ordinal.Replace(said, " "), []).Length <= 1) return true;
        if (!PutsItIn(said)) return false;
        // "Add these to my calendar", right behind the picture, whatever was answered about it
        if (_turnNo - _imageTurn <= 1 && f.StagedPicks.Count == 0 && (NamesNothing(said) || Ordinal.IsMatch(said) && ApLeft(Ordinal.Replace(said, " "), []).Length <= 1 || SaysAll(said, f.Candidates.Count, f.Candidates.Count(c => !MessageDays.Passed(c, FrameClock().Date))))) return true;
        if (_apTold is var (its, _, turn) && ReferenceEquals(its, f) && _turnNo - turn <= 1 && NamesNothing(said)) return true;
        if (f.StagedPicks.Count == 0) return false;
        if (NamesNothing(said)) return also;
        return ProgramPick(f.Candidates, said, FrameClock().Date) is [var one] && !f.StagedPicks.Contains(f.Candidates.IndexOf(one)) && ApLeft(said, [one]).Length <= 1;
    }

    private static readonly Regex ApUpTo = new(@"\s(?:to|until|till|after|before)\s.*$|(?:改|挪|移|调|换|推|放|提前|延)(?:到|成|至).*$", Loose);

    /// <summary>
    /// "group meeting moved to 4" while a card "CPT214 Group presentation" waits, "move Lab report 3 to Monday" beside a "CPT214 Lab test": more of the name of something in the calendar, or of a task, was
    /// said than of any card's, so that one is meant and the cards stay as they are. It had changed the card, for the one word they share.
    /// </summary>
    private async Task<bool> NamedBetterThereAsync(string message, OpenFrame? open, CancellationToken ct)
    {
        if (open is not { StagedIds.Count: > 0, Waiting: "none" }) return false;
        var said = IntentFrame.WithoutDatesAndTimes(LeadRequest.Replace(message, " "));
        var chinese = said.Any(SearchTerms.IsCjk);
        int Shared(string words, string name) => SharedWith(words, BareName(name), chinese).Length;
        var cards = StagedTitles(open).Where(t => t.Length > 0).ToList();
        // what stands before the "to": "move the lab test to after the group meeting"
        if (ApUpTo.Replace(said, string.Empty) is { Length: > 3 } front && cards.Count > 0 && cards.Max(t => Shared(front, t)) > 0) said = front;
        if (cards.Count == 0 || cards.Max(t => Shared(said, t)) is not (> 0 and var most)) return false;
        return (await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => !cards.Contains(n) && Shared(said, n) > most + (chinese ? 0 : 2));
    }

    /// <summary>What is left of the words when all that can belong to a pick is taken out: days and hours, "the second one", "add", "please", and the words of the items themselves.</summary>
    private static string ApLeft(string words, IEnumerable<ImageEventCandidate> items)
    {
        var rest = IntentFrame.WithoutDatesAndTimes(words);
        foreach (var cut in new[] { Weekday, Ordinal, RestWords, NewWords, OldWords, AllWords, CountWords, AlsoWords, Acknowledgement }) rest = cut.Replace(rest, " ");
        foreach (var token in items.SelectMany(c => TitleToken.Matches(WithTitleEquivalents((c.Title + " " + c.Place).ToLowerInvariant())).Select(m => m.Value)).Distinct().OrderByDescending(v => v.Length))
        {
            if (token[0] < 0x3400) { rest = Regex.Replace(rest, $@"(?<![A-Za-z\d]){Regex.Escape(token)}s?(?![A-Za-z\d])", " ", Loose); continue; }
            for (var n = token.Length; n >= 2; n--)
                for (var k = 0; k + n <= token.Length; k++) rest = rest.Replace(token.Substring(k, n), " ", StringComparison.Ordinal);
        }

        return ApSmall.Replace(NotAdding.Replace(AddWords.Replace(rest, " "), " "), string.Empty);
    }

    /// <summary>The item is called by all of its name: "put the lab test in as well, I can make it".</summary>
    private static bool ApWhole(string words, IReadOnlyList<ImageEventCandidate> picked)
    {
        var said = WithTitleEquivalents(words.ToLowerInvariant());
        return picked.All(c => TitleToken.Matches(CourseCode.Replace(c.Title, " ").ToLowerInvariant()).Select(m => m.Value).ToList() is { Count: > 0 } its && (its.Count > 1 || its[0].Length > 3) && its.All(v => said.Contains(v, StringComparison.Ordinal)));
    }

    /// <summary>With the list of a picture open ("which one?"), a sentence about something else puts it aside before anything reads the sentence: it is then answered as in any other talk.</summary>
    private async Task ApLeaveListAsync(string typed, CancellationToken ct)
    {
        (_apSure, _apAsked, _apAdds) = (-1, false, false);
        // "Add these to my calendar", behind an answer a model gave about the picture: no list stands open yet (12-29: a page of the guide, and "What should I call it?")
        if ((_onPicture || _turnNo - _imageTurn <= 1) && _lastImage is not null && typed.Length <= 60 && CurrentFrame is not { Waiting: not "none" } and not { Source: "image", Candidates.Count: > 0 } && Pressed(typed) is null && PutsItIn(typed) && !LeavesOut(typed) && (NamesNothing(typed) || SaysAll(typed, 2, 2)))
        {
            (_apSure, _apAdds) = (_sentenceFrom, true);
            return;
        }

        if (_whichChoice is not null || CurrentFrame is not { Waiting: "which" or "none", Source: "image" or "text", Candidates.Count: > 0 } f || SplitAttached(typed) is not null || IsChoiceLabel(typed) || Pressed(typed) is not null) return;
        var said = (LocalMalay.Everyday(typed) ?? typed).Trim();
        if (f is { Waiting: "none", Source: "image" } && ApPicksNow(said)) _apSure = _sentenceFrom;
        else if (said.Length is > 0 and <= 70 && _lastImage is not null && f.Source == "image" && await ApAsksItemAsync(said, f, ct).ConfigureAwait(false)) (_apSure, _apAsked) = (_sentenceFrom, true);
        else if (f.Waiting == "none") return;
        else if (await ApAnswersListAsync(f, typed, ct).ConfigureAwait(false)) _apSure = _sentenceFrom;   // 「第二个」 was taken for small talk by the 4B (12-29)
        else
        {
            (f.Waiting, f.Aside, f.Guess) = ("none", true, null);
            Log?.Invoke("the picture's list is put aside: the sentence is about something else");
        }
    }

    private async Task<bool> ApAnswersListAsync(OpenFrame f, string typed, CancellationToken ct)
    {
        var words = (LocalMalay.Everyday(typed) ?? typed).Trim();
        if (words.Length == 0 || SplitAttached(typed) is not null || IsChoiceLabel(words) || Pressed(typed) is not null || NamesNothing(words) || Declines(words) || RefusesOnly(words)) return true;
        if (ApDoing.IsMatch(words) || (ApThinks.IsMatch(words) || ApDayRemark.IsMatch(words)) && !Ordinal.IsMatch(words) && !PutsItIn(words)) return false;
        var left = ApLeft(words, f.Candidates);
        if (left.Length <= 1) return true;
        var chinese = left.Any(SearchTerms.IsCjk);
        var few = chinese ? left.Length <= 6 : left.Length <= 18;
        var known = (await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => n.Length > 1 && !f.Candidates.Any(c => c.Title.Contains(n, StringComparison.OrdinalIgnoreCase)) && (SaidIn(words, n) || SharedWith(words, n, words.Any(SearchTerms.IsCjk)).Length > (chinese ? 1 : 3)));
        var numbered = Ordinal.IsMatch(words) || SaysAll(words, f.Candidates.Count, f.Candidates.Count(c => !MessageDays.Passed(c, FrameClock().Date)));
        var points = ApPoints.IsMatch(words) || AboutPicture.IsMatch(words);
        if (ApAsks(words) && !PutsItIn(words)) return !known && few && (numbered || points);
        if (ShiftSaid(words) is not null || ApLater.IsMatch(words) || MoveWords.IsMatch(words) || ChangeAsked.IsMatch(words) || AsksToDelete(words) || ImageEvents.TimeOf(words) is { } own && f.Candidates.All(c => c.Start != own.Start)) return false;
        // "add the second one, I can make it"; 「要上台讲的那个」, "the one in the library": which one, in other words than the list has
        return numbered && (few || PutsItIn(words)) || PutsItIn(words) && ApWhole(words, [f.Candidates.MaxBy(c => TitleToken.Matches(c.Title.ToLowerInvariant()).Count(m => words.Contains(m.Value, StringComparison.OrdinalIgnoreCase)))!]) || points && few && !known;
    }
}
