using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, after the user's rule that a change said in the chat is written at once: a sentence that only speaks of a move orders none. 「小组会别改到四点」 and "nobody said the
/// group meeting moved to 4" leave it where it is; 「小组会改到四点的话，我就赶不上羽毛球了」, "what if it moves to 4?", a wish and what somebody else was asked for are
/// moves that may come; what happened last time, or happens every time, is talk.
/// </summary>
public static class MoveSpoken
{
    /// <summary>None: it orders a move, or has none. Instead: the first time is refused and another one said (<c>Move</c> is that time). Again: said to be not done yet (<c>Move</c> is the order). Asks: whether it will be moved, which nobody here knows.
    /// IfOff: what would be if it were called off.</summary>
    private const string OffZh = @"(?:取消|删|去掉|划掉|作废)", OffEn = @"\b(?:cancel(?:l?ed|l?ing|s)?|call(?:ed|ing)?\s+off|delet(?:e[ds]?|ing)|scrap(?:ped)?|drop(?:ped)?)\b", ChangeZh = "(?:" + MoveZh + "|" + OffZh + ")", ChangeEn = "(?:" + MoveEn + "|" + OffEn + ")";

    public enum Kind { None, Stays, OnlyIf, Told, Instead, Again, Asks, IfOff, Late }

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private const string MoveZh = @"(?:改|挪|推(?!荐)|延|移|换|调|拖|提前|提早)",
        MoveEn = @"\b(?:mov(?:e[ds]?|ing)|push(?:e[ds]|ing)?|postpon(?:e[ds]?|ing)|delay(?:ed|s|ing)?|shift(?:ed|s|ing)?|reschedul(?:e[ds]?|ing)|bring(?:ing)?|brought|chang(?:e[ds]?|ing))\b",
        AmountEn = @"(?:\d{1,3}(?:\.\d)?|an?|one|two|three|four|five|six|ten|fifteen|twenty|thirty|forty-?five|half\s+an|a\s+few|a\s+couple\s+of)\s*(?:hours?|hrs?|minutes?|mins?|days?|weeks?)(?:\s+and\s+a\s+half)?",
        ClockEn = @"(?:\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b\.?|o['’]?clock)?|noon|midnight)",
        DayEn = @"(?:(?:this|next|the\s+following)\s+)?(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?\b|today|tomorrow|next\s+week|the\s+(?:next|following|previous)\s+day|the\s+day\s+(?:after|before)|\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)\w*",
        ToEn = @"(?:to|until|till|at|on|for)\s+(?:about\s+|around\s+)?(?:" + DayEn + @"|" + ClockEn + @")(?:\s*,?\s*(?:at\s+|on\s+)?(?:" + DayEn + @"|" + ClockEn + @"|morning|afternoon|evening|night))?",
        ByEn = @"(?:by\s+|back\s+|forward\s+|up\s+)*" + AmountEn + @"(?:\s+(?:later|earlier|back|forward|late|early))?";

    // who is asked to leave it: a word of refusing, and the move behind it in the same clause; 「别忘了把…改到」, 「要不改到…」 and 「三点不能来改到四点」 order it
    private static readonly Regex NotZh = new(
        @"(?:(?<!特|区|分|(?<!报)告|个)别(?!忘|急|等|管|的|人|说|处|致|扭|光|只|再等)|(?<!要)不要(?!忘|急|等|管|紧|光|只)|(?<!用)不用(?!管|等|说|急)|不必|没必要|用不着|甭|(?<!想)不想(?!去|来|等)|不打算|不希望|不愿意?|不同意|不赞成|不准备|不建议"
        + @"|(?<!能)不能(?!去|来|开|参|上|见|赶|出|到)|(?<!可)不可以|不许|不准|不让|(?<!该)不该|不应该)"
        + @"(?:[^，,。；;！!？?\n点\d]{0,8}?(?:把|将)[^，,。；;！!？?\n]{1,20}?|[^，,。；;！!？?\n点\d]{0,12}?)" + ChangeZh
        + @"|(?<!要)不(?=" + ChangeZh + @")"
        + @"|(?<![还你怎咋])没(?:有|能)?(?:再|往[后前]|把[^，,。；;！!？?\n]{1,12}?|给[^，,。；;！!？?\n]{0,6}?)?" + ChangeZh
        + @"|(?:没(?:有)?(?:人)?|谁)(?:说|讲|通知|定|决定|告诉[你我他她]?)(?!好|了)[^，,。；;！!？?\n]{0,14}?" + ChangeZh, RegexOptions.CultureInvariant);

    private static readonly Regex NotEn = new(
        @"(?<!\bwhy\s)(?<!\bor\s)\b(?:(?:do(?:es)?|did|should|must|need|will|would|can|could|is|are|was|were|has|have)(?:n['’]?t\b|\s+not\b)|cannot\b|wo\s*n['’]?t\b|don['’]?t\b|can['’]?t\b|never\b|no\s+need\s+to\b|rather\s+not\b|rather\s+(?:you|they)\s+didn['’]?t\b|not\s+to\b|not(?=\s+(?:mov|push|postpon|delay|shift|reschedul|bring|chang|cancel)\w*ing\b)|nobody\b|no\s+one\b|who\s+(?:says?|said|told\s+\w+)\b)"
        + @"(?!\s+(?:forget|mind|worry|wait|care|make|do|go|come|attend|you|we|i|have|got|get|at|on|in|free|available|possible|sure|until|reach|be(?!\s+(?:mov|push|postpon|delay|shift|reschedul|brought|chang|cancel|call|delet)))\b)"
        + @"(?:(?!\b(?:so|and|please|then|but|therefore|because|since|as|miss)\b)[^,;!?\n\d]){0,40}?" + ChangeEn, Loose);

    /// <summary>「…后来没有」, "… but we said no": the move is taken back in the end, and nothing else is named there.</summary>
    private static readonly Regex TakenBack = new(
        @"[，,。；;]\s*(?:后来|结果|最后|但是?|可是?|不过|可惜)(?:又|还是|他们?|她|大家|组长|老师|我们|人家|都|就)*(?:没(?:有|成|改成?|推成?|动|同意|答应|定)?|不(?:改|推|动|同意|行|答应|肯|让|愿意))(?:了|成)?\W*$"
        + @"|\bbut\b[^,;!?\n]{0,25}?\b(?:said\s+no|no|refused|disagreed|did(?:n['’]?t|\s+not)|could(?:n['’]?t|\s+not)|fell\s+through)(?:\s+(?:happen|work\s+out|agree|want\s+(?:to|it)|do\s+it|move\s+it))?\W*$", Loose);

    // what another clause may do: order a move, settle on a time, or ask for something else
    private static readonly Regex MoveAny = new(ChangeZh + "|" + ChangeEn + @"|\bmake\s+it\b|\bbut\s+to\b|\binstead\b", Loose),
        Settles = new(@"(?:就|定在?|还是|那就|放在?|而是|是)\s*[^，,。]{0,6}?(?:[点\d]|周|星期|礼拜|明天|后天|[上下]午)|(?:[点半\d]|周[一二三四五六日天]|[一二三四五六日天]|号|上午|下午|晚上|\b[ap]m)\s*(?:吧|好了|就好|就行|比较好|更好|可以)\W*$", Loose),
        ElseAsked = new(@"加[一个上进到]|记一?下|记上|安排(?:一|个|上)|提醒我|几点|几号|什么时候|哪天|(?<![好行成以])吗|\b(?:add|put|schedule|remind|remove|book|when|what\s+time|how\s+many)\b", Loose);

    private static readonly Regex WhyNot = new(
        @"因为|不然|否则|有(?:点)?事|有课|有约|有(?:别的|其他|安排|考试)|没空|没时间|来不及|赶不上|赶不及|走不开|不行|不方便|不在|才(?:能|到|下课|放学|结束|有空)|要上[班课]|要赶|还是(?:原来|老)|原来|本来"
        + @"|\b(?:because|since|otherwise|something|busy|class(?:es)?|shift|other\s+plans|plans|can['’]?t|cannot|won['’]?t|not\s+free|only\s+free|already|still)\b", Loose);

    private static readonly Regex Cut = new(@"[，,。；;！!？?\n]+|\.(?!\d|m\b)|\s+but\s+(?=to\b)", Loose);

    // a move that may come
    private static readonly Regex
        IfZh = new(@"^(?<a>[^，,。；;！!？?\n]{0,14}?)(?:如果|要是|假如|假设|万一|倘若|若是)(?:说)?(?<c>[^，,。；;！!？?\n]{0,30}?(?:" + MoveZh + @"|晚|早)[^，,。；;！!？?\n]{1,16}?)(?:的话)?(?:[，,；;]\s*(?<r>.+)|(?<r>(?:就|会|还(?!是)|那|来得及|赶得上|怎么办|怎么样|行不行|好不好|可以吗|能(?!不能)|我)[^，,。；;]{0,30}[。？?！!]*))?$", RegexOptions.CultureInvariant),
        TheWayZh = new(@"^(?<c>[^，,。；;！!？?\n]{3,40}?)的话[，,]?\s*(?<r>.+)$", RegexOptions.CultureInvariant),
        ClashZh = new(@"^(?<c>(?!把|将|请|帮|麻烦)[^，,。；;！!？?\n]{2,30}?" + MoveZh + @"[^，,。；;！!？?\n]{1,12}?)(?<r>(?:还|就)?(?:会不会|会|能不能|是不是)(?:还)?(?:和|跟|与)?[^，,。；;！!？?\n]{0,12}?(?:冲突|撞|重叠)[^，,。]{0,4}|(?:还)?(?:来得及|赶得上|赶得及)[^，,。]{0,12}?[吗么嘛])[？?\s]*$", RegexOptions.CultureInvariant),
        WishZh = new(@"^(?:我们?|真|好|多么|特别|很)*(?:希望|但愿|巴不得|盼着|盼望)(?<c>[^，,。；;！!？?\n]{3,40})", RegexOptions.CultureInvariant),
        AskZh = new(@"^(?<c>[^，,。；;！!？?\n]{4,40})[，,。？?]\s*(?:我们?|等我|先|得|要|再|还得|还要|去|回头|待会儿?|晚点)+[^，,。]{0,4}?(?:问问|问一下|问下|问一问|问(?=组长|老师|他|她|大家)|商量|征求|确认一下|想想|考虑)", RegexOptions.CultureInvariant),
        OthersZh = new(@"^(?:我们?)(?:已经|刚刚?|刚才|今天|昨天|前天|之前)?(?:让|叫|请|求|问|建议|提议|申请)(?:了|过|一下)?(?!你)(?:[^，,。；;！!？?\n把将]{1,8}?(?=能不能|可不可以|要不要|是不是|可以|能|把|将|小|考|讲|辅|实))?(?:能不能|可不可以|是不是可以|要不要|可以|能)?(?<c>[^，,。；;！!？?\n]{3,40})", RegexOptions.CultureInvariant),
        TheyWantZh = new(@"^(?:那|听说|好像)?(?!我)(?<who>[^，,。；;！!？?\n我]{1,8}?)(?:都|也|其实|正|一直)*(?:想|打算|考虑|计划|有意|在想)(?:要)?(?<c>(?:把|将)[^，,。；;！!？?\n]{3,40})", RegexOptions.CultureInvariant);

    private const string WouldEn = @"(?:" + ToEn + "|" + ByEn + ")", OrderedEn = @"[^,;!?\n]{4,60}?\b" + WouldEn;

    private static readonly Regex
        IfEn = new(@"(?<!\b(?:know|sure|certain|wonder|wondering|check|see|tell\s+me|let\s+me\s+know|remind\s+me|warn\s+me|ask|asked)\s)\b(?:what\s+if|if\s+only|even\s+if|if|suppose|supposing|in\s+case)\s+(?!possible\b|you\s+(?:can|could|don)|that['’]?s\b|it['’]?s\s+(?:ok|fine|possible))(?<c>" + OrderedEn + @")", Loose),
        WishEn = new(@"\b(?:I|we)\s+(?:really\s+|do\s+|just\s+)*(?:wish|hope)\s+(?:that\s+)?(?!you\b)(?<c>" + OrderedEn + @")|\bit\s+would\s+be\s+(?:nice|better|great|good|best)\s+(?:if|to)\s+(?<c>" + OrderedEn + @")|\bhopefully\s+(?<c>" + OrderedEn + @")", Loose),
        // "Miro wants to move the group meeting to Thursday" (12-25)
        OthersEn = new(@"\b(?:I|we)(?:['’]ve|\s+have|\s+already|\s+just)*\s+(?:asked|begged|requested|e-?mailed|texted|messaged)\s+(?!you\b)[^,;!?\n]{0,30}?\b(?:to|if|whether|for)\s+(?:(?:we|they|he|she)\s+(?:can|could)\s+)?(?<c>" + OrderedEn + @")|\b(?:I|we)\s+(?:suggested|proposed)\s+(?:to\s+)?(?<c>" + OrderedEn
            + @")|\b(?!I\b|we\b)(?:they|he|she|(?:the|my|our)\s+\w+(?:\s+\w+)?|some\s+of\s+us|everyone|others|(?-i:(?!(?:Please|Can|Could|Would|If|When|Then|So|And|But|Also|Maybe|Now|Nobody)\b)[A-Z][\w'’-]+\.?(?:\s+[A-Z][\w'’-]+){0,2}))\s+(?:want(?:s|ed)?|would\s+(?:like|prefer)|plan(?:s|ned)?|(?:is|are|was|were)\s+(?:thinking|planning|hoping|considering))\s+(?:(?:to|of|on)\s+)?(?<c>" + OrderedEn + @")", Loose);

    // what was, and what is so every time
    private static readonly Regex
        HabitZh = new(@"(?:每次|每回|总是|老是|老(?=[推拖改延])|总(?=[要得会推拖改延晚])|一直|经常|常常|往往|动不动|次次)(?!把)[^，,。；;！!？?\n]{0,10}?(?:" + MoveZh + @"|晚|早)", RegexOptions.CultureInvariant),
        FromNow = new(@"以后|今后|从现在|从下|往后每|\bfrom\s+(?:now|next)\b", Loose),
        LastZh = new(@"^[^，,。；;！!？?\n把将]{0,6}?(?:(?:上次|上回|上一次|上一回|前几次|之前那次|上个?(?:周|星期|礼拜)[一二三四五六日天]?|上个?月)(?!说|讲|通知|定)[^，,。；;！!？?\n把将]{0,12}?" + MoveZh + @"[^，,。；;！!？?\n]{0,10}?(?:了|才|过)"
            + @"|(?:昨天|前天|大前天|昨晚|今早)[^，,。；;！!？?\n把将]{0,12}?" + MoveZh + @"[^，,。；;！!？?\n]{0,8}?(?:才(?:开始|开|来|到)|开始了|结束了))", RegexOptions.CultureInvariant),
        Relayed = new(@"说|讲|通知|告诉|群里|邮件|宣布|决定|商量|\b(?:said|says|told|announced|e-?mailed|wrote|posted|heard|agreed|decided)\b", Loose),
        HabitEn = new(@"^(?!\s*(?:please\s+)?(?:always|move|push|shift|make|start))[^,;!?\n]*?\b(?:always|usually|often|every\s+time|each\s+time|normally|tends?\s+to|keeps?)\b[^,;!?\n]{0,30}?(?:" + MoveEn + @"|\b(?:late|later|early|earlier|over)\b)", Loose),
        LastEn = new(@"\b(?:last\s+(?:time|week|month|semester|(?:mon|tues|wednes|thurs|fri|satur|sun)day)|yesterday|the\s+other\s+day)(?:['’]s)?\b[^;!?\n]{0,60}?\b(?:ran|was|were|got|started|began|ended|finished)\b[^;!?\n]{0,30}?\b(?:late|later|early|earlier|back|forward|over)\b"
            + @"|\b(?:ran|was|were|got|started|began|ended|finished)\b[^;!?\n]{0,30}?\b(?:late|later|early|earlier|back|forward|over)\b[^;!?\n]{0,20}?\b(?:last\s+(?:time|week|month|semester|(?:mon|tues|wednes|thurs|fri|satur|sun)day)|yesterday|the\s+other\s+day)\b", Loose);

    // 「小组会会不会推迟」, 「不知道会不会改到四点」, "will the group meeting be moved?"
    private static readonly Regex
        WillItZh = new(@"^(?:我?也?不(?:知道|清楚|确定|晓得)|你?知道|知不知道|请问|那|也不知)*\s*[^，,。；;！!？?\n]{2,20}?(?:会不会|是不是会|是否会|有没有可能|(?:(?<=会)会|(?<![组班例开大晚聚约社机早年集商学宴讨论员乐动谈长览享聘流明新面布生书])会)(?=[^，,。；;]*(?<!了)吗))(?:再|又|被|要)*(?:(?:把|将)[^，,。；;]{1,12}?)?(?:往[后前])?" + ChangeZh + @"[^，,。；;]{0,14}?[吗呢]?\W*$", RegexOptions.CultureInvariant),
        WillItEn = new(@"^\W*(?:(?:so|and|hey|hi)[,\s]+)*(?:will|might|is|are)\s+[^,?!\n]{2,40}?\s(?:be|get|going\s+to\s+(?:be|get))\s+(?:moved|pushed|postponed|delayed|shifted|rescheduled|changed|cancell?ed|called\s+off)\b[^,!\n]*\?"
            + @"|^\W*(?:(?:so|and|hey|hi|eh)[,\s]+)*(?!(?:please|if)\b)[^,?!\n]{2,40}?\s(?:will|would|might|may)\s+(?:be|get)\s+(?:moved|pushed|postponed|delayed|shifted|rescheduled|changed|cancell?ed|called\s+off)\b[^,!?\n]*(?:\?|,\s*right\W*$|\b(?:ah|ar|arh|meh|hor|huh|right|kan)\W*$)"
            + @"|\b(?:know|not\s+sure|no\s+idea|any\s+idea|wonder(?:ing)?)\s+(?:if|whether)\s+(?:(?!\b(?:but|so|please)\b)[^,?!\n]){2,60}?" + ChangeEn, Loose),
        // 「为什么小组会要往后推」: got the guide page on reminders
        WhyIt = new(@"(?:为什么|为啥|凭什么|干嘛)[^，,。；;！!？?\n]{0,20}?" + ChangeZh + @"|\bwhy\s+(?:is|was|are|were|did|does|has|have)\s+[^,?!\n]{2,50}?" + ChangeEn, Loose),
        // 「小组会还开吗」, "is the group meeting still on?"
        StillOnZh = new(@"^(?:请问|那|对了)?[，,\s]*[^，,。；;！!？?\n把将]{2,20}?(?:(?:还(?:会|能|要|是)?|到底|究竟)(?:开|上|办|打|举行|进行|搞|聚)(?:不(?:开|上|办|打|搞|聚))?|(?:照常|照旧|如期|正常)(?:开|上|举行|进行|办)?|(?:开不开|上不上|办不办|打不打))(?:的|了)?(?:吗|么|嘛|呢|啊)?[？?\s]*$", RegexOptions.CultureInvariant),
        StillOnEn = new(@"^\W*(?:(?:so|and|hey|hi)[,\s]+)*(?:is|are)\s+[^,?!\n]{2,40}?\s(?:still\s+(?:on|happening|going\s+ahead)|going\s+ahead|taking\s+place|on\s+as\s+planned)\b[^,?!\n]{0,24}\?*\s*$", Loose),
        // 「上次小组会取消了，这次还开吗」
        LastOffZh = new(@"(?:上次|上回|上一次|上一回|上个?(?:周|星期|礼拜))[^，,。；;！!？?\n把将]{0,12}?(?:取消|没开|没上|停)[^，,。；;！!？?\n]{0,4}[，,；;。\s]\s*[^，,。\n]{0,8}?(?:还(?:会|能)?[开上有]|照常|照旧|会不会)[^，,。\n]{0,6}[吗呢么？?]\W*$", RegexOptions.CultureInvariant),
        // 「小组会取消的话，我就去打球」, "I wish the group meeting was cancelled": it is still there
        IfOffZh = new(@"(?:如果|要是|假如|假设|万一|若是?|希望|但愿|巴不得|盼着)[^，,。；;！!？?\n]{0,20}?(?:取消|不开|不上|不办|停课|作废)|(?:取消|不开|不上|不办|停课|作废)(?:掉|了)?(?:的话|就好了|多好)", RegexOptions.CultureInvariant),
        IfOffEn = new(@"\b(?:if|in\s+case|unless|wish(?:ed)?|hop(?:e|ing)|hopefully|suppose|supposing)\b[^,.;!?\n]{2,50}?\b(?:is|was|were|are|gets?|got|be|been)\s+(?:cancell?ed|called\s+off|off(?!\s+(?:the|my|our)\b)|scrapped)\b", Loose);

    // 「能晚两天交吗」, "can I hand it in two days late?": the 3B answered yes and promised to move the deadline (12-25)
    private static readonly Regex
        LateZh = new(@"^[^，,。；;！!？?\n]{0,20}?(?:能不能|可不可以|可以|能)(?:再|稍微)?(?:晚|迟|拖|延后?|宽限)(?:个|上)?(?:(?:[一二两三四五六七几\d]+|半)(?:个)?(?:天|星期|礼拜|周|小时)|一?点)(?:再)?(?:交|提交|上交|给)?(?:的|了)?(?:吗|么|嘛|呢)?[？?\s]*$|^[^，,。；;！!？?\n]{0,20}?(?:晚|迟)(?:[一二两三四五六七几\d]+(?:天|周))?交(?:行不行|行吗|可以吗|可不可以|会(?:怎么样|扣分)吗?)[？?\s]*$"
            + @"|^[^，,。；;！!？?\n]{0,20}?(?:能不能|可不可以|可以|能)(?:再)?(?:多给|多|宽限|申请)(?:我)?(?:个)?(?:[一二两三四五六七几\d]+(?:天|周|个?(?:星期|礼拜|小时))|一?点时间|延期|延迟)(?:时间)?(?:交|写|做)?(?:吗|么|呢|嘛)?[？?\s]*$", RegexOptions.CultureInvariant),
        LateEn = new(@"^\W*(?:(?:so|and|hey|hi|ok)[,\s]+)*(?:can|could|may)\s+(?:I|we)\s+(?:still\s+)?(?:hand|turn|submit|send|give)\b[^,;?!\n]{0,50}?\b(?:late|later|after\s+the\s+(?:deadline|due\s+date))\b[^,;?!\n]{0,20}\?*\s*$"
            + @"|^\W*(?:(?:so|and|hey|hi|ok(?:ay)?|but)[,\s]+)*(?:(?:can|could|may)\s+(?:I|we)\s+(?:please\s+)?(?:get|have|ask\s+for)|(?:is\s+there\s+)?(?:any\s+)?chance\s+(?:of|for|to\s+get)|is\s+it\s+possible\s+to\s+(?:get|have))\s+(?:(?:an?|one|two|three|\d+|a\s+few|some|a\s+couple(?:\s+of)?)\s+(?:more|extra|additional)\s+(?:days?|weeks?|hours?|time)|more\s+time|an?\s+(?:(?:\w+[- ])?day\s+|short\s+)?extension)\b[^,;?!\n]{0,40}\?*\s*$", Loose);

    /// <summary>「如果要把小组会改到四点，该怎么做」 asks for the way, not what would be.</summary>
    private static readonly Regex AsksTheWay = new(@"怎么(?:做|操作|弄|改|点|设|调)|在哪|哪里|点哪|步骤|\bhow\s+(?:do|can|to|would)\b|\bwhere\b", Loose);

    /// <summary>What a sentence with a move in it does, and for a move that may come the move itself, said as an order.</summary>
    /// <param name="alone">Only this part of a longer sentence is read: what else it asks for is no matter.</param>
    public static (Kind Kind, string Move) Read(string said, bool alone = false)
    {
        said = (said ?? string.Empty).Trim();
        if (said.Length is < 4 or > 160) return default;
        if (Reproach.Match(said) is { Success: true } late)
            return MoveAny.IsMatch(said) && !said.Contains('?') && !said.Contains('？') && !said.Contains('吗') ? (Kind.Again, Regex.Replace(late.Groups["en"].Success ? Order(said[(late.Index + late.Length)..].Trim()) : said[..late.Index] + said[(late.Index + late.Length)..], @"(?:\s+yet|呢|啊|呀)?\W*$", string.Empty, Loose)) : default;
        var clauses = Cut.Split(said).Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        if (WillItZh.IsMatch(said) || WillItEn.IsMatch(said) || LastOffZh.IsMatch(said) || WhyIt.IsMatch(said) || StillOnZh.IsMatch(said) || StillOnEn.IsMatch(said)) return (Kind.Asks, string.Empty);
        var can = CanItZh.Match(said) is { Success: true } asked ? asked.Groups["x"].Value.Trim() + asked.Groups["v"].Value.Trim() : string.Empty;
        if (LateZh.IsMatch(said) || LateEn.IsMatch(said)) return (Kind.Late, can);
        if (PossibleZh.Match(said) is { Success: true } maybe || (maybe = PossibleEn.Match(said)).Success) return MoveAny.IsMatch(maybe.Groups["c"].Value) ? (Kind.OnlyIf, maybe.Groups["en"].Success ? Order(maybe.Groups["c"].Value.Trim()) : maybe.Groups["c"].Value.Trim()) : default;
        if (can.Length > 0) return (Kind.OnlyIf, can);   // 「小组会能推迟一个小时吗」: how it would be, and a button
        if (WasBefore.IsMatch(said)) return (Kind.Told, string.Empty);
        if (TakenBack.IsMatch(said)) return (Kind.Stays, string.Empty);
        if (clauses.FindIndex(Refuses) is >= 0 and var no)
        {
            var others = clauses.Where((c, i) => i != no && !Refuses(c)).ToList();
            if (others is [var one] && WhenOnly(one) is { } when) return (Kind.Instead, when);
            if (others.Any(c => MoveAny.IsMatch(c) || Settles.IsMatch(c) || IntentFrame.WithoutDatesAndTimes(c).Trim(' ', '吧', '了', '呢') is { Length: 0 } || !alone && (ElseAsked.IsMatch(c) || PutsElse(c)))) return default;
            return (Kind.Stays, string.Empty);
        }

        if (May(said) is var (may, rest) && !AsksTheWay.IsMatch(said)) return AsksOfElse.IsMatch(rest) ? (Kind.Told, string.Empty) : (Kind.OnlyIf, may);
        if (IfOffZh.IsMatch(said) || IfOffEn.IsMatch(said)) return (Kind.IfOff, string.Empty);
        if (!FromNow.IsMatch(said) && (HabitZh.IsMatch(said) || HabitEn.IsMatch(said) || !Relayed.IsMatch(said) && (LastZh.IsMatch(said) || LastEn.IsMatch(said)))) return (Kind.Told, string.Empty);
        return default;

        // 「小组会别改，明天上午十点图书馆自习」: a second thing, with a day or an hour of its own; 「别往后推，我五点半有事」 says why
        static bool PutsElse(string clause) => !WhyNot.IsMatch(clause) && (ImageEvents.TimeOf(clause) is not null || ImageEvents.DatesIn(clause, TurnClock.Today).Count > 0);
        static bool Refuses(string clause) => NotZh.IsMatch(clause) || NotEn.IsMatch(clause);
    }

    // "would it be possible to move the group meeting to 4", 「有没有可能把小组会挪到四点」
    private static readonly Regex
        PossibleZh = new(@"^(?:(?:那|请问|对了|哎)[，,\s]*)*(?:有没有可能|可不可能|有可能|方不方便|行不行)(?<c>[^，,。；;！!？?\n]{4,40}?)(?:吗|么|嘛|呢)?[？?\s]*$", RegexOptions.CultureInvariant),
        PossibleEn = new(@"^\W*(?:(?:ok(?:ay)?|so|and|hey|hi|then)[,\s]+)*(?:(?:is|would)\s+it\s+(?:be\s+)?possible\s+(?:(?:for\s+(?:you|us|me)\s+)?to|that\s+(?:we|you|I)(?:\s+could)?)|(?:is\s+there\s+)?any\s+chance\s+(?:that\s+)?(?:(?:we|you|I)\s+(?:can|could)|to|of))\s+(?<c>(?<en>)[^?,;.!\n]{6,60}?)(?:\s+please)?\s*\?*\s*$", Loose);

    /// <summary>「小组会能推迟一个小时吗」: asked for, though as a question.</summary>
    public static bool CanIt(string said) => CanItZh.IsMatch((said ?? string.Empty).Trim());

    /// <summary>「小组会推迟过一次了」, "it was postponed twice already": how often it was, and no order.</summary>
    private static readonly Regex WasBefore = new(@"(?:改|推迟|延期?|挪|提前|取消|换)过(?:了)?(?:(?:好?几|一|两|[二三四五六\d]+)(?:次|回)|的?)(?:了)?[。！!\s]*$|\b(?:was|were|has\s+been|have\s+been|got)\s+(?:already\s+)?(?:moved|postponed|pushed\s+back|delayed|rescheduled|changed|cancelled)\s+(?:already\s+)?(?:once|twice|(?:two|three|four|several|many|\d+)\s+times)\b", Loose);

    private static readonly Regex CanItZh = new(@"^(?:(?:那|请问|你说|你看|哎|对了)[，,\s]*)*(?<x>[^，,。；;！!？?\n把将帮]{2,20}?)(?<![你我他她们])(?:能不能|可不可以|可以|能)(?<v>(?:再|稍微)?(?:(?:改|挪|推|移|换|调)到|推迟|推后|延后|提前|提早|往[后前](?:推|挪|移)|晚|早)[^，,。；;！!？?\n]{1,16}?)(?:吗|么|嘛|呢|不)?[？?\s]*$", RegexOptions.CultureInvariant);

    /// <summary>"you haven't moved it yet" orders it a second time.</summary>
    private static readonly Regex Reproach = new(@"(?<en>\byou\s+(?:still\s+)?(?:have|did|has)(?:n['’]?t|\s+not)\b)|(?:你(?:还|怎么)?|怎么还?|还)没(?:有)?(?!说|讲|通知|定|决定|告诉|人)(?=[^，,。]{0,14}?" + MoveZh + @"(?:到|成|后|前|迟))", Loose);

    private static readonly Regex LeadsWhen = new(@"^(?:(?:就|那就|那|还是|而是|应该是|定在?|改成|改到|换成|换到|挪到|推到|放在?|要|是|吧)+|(?:(?:make\s+it|move\s+it|change\s+it|but|to|at|on|it\s+should\s+be|let['’]?s\s+(?:do|say|make\s+it)|rather|keep\s+it|put\s+it)\s+)+)", Loose),
        TailsWhen = new(@"(?:吧|好了|就好|就行|比较好|更好|可以|呢|了|\s+(?:instead|please|is\s+(?:better|fine)))+$", Loose);

    /// <summary>「五点吧」, 「改到周日」, "make it 5", "to 5": the time alone; null when the words say more.</summary>
    private static string? WhenOnly(string clause)
    {
        var when = TailsWhen.Replace(LeadsWhen.Replace(clause.Trim(), string.Empty), string.Empty).Trim();
        return when.Length > 0 && Regex.IsMatch(when, @"\d|[点号]|周|星期|礼拜|明天|后天|(?:day|noon|midnight|tomorrow)\b", Loose)
            && Regex.Replace(IntentFrame.WithoutDatesAndTimes(when), @"^\W*(?:\d{1,2}(?:[:.]\d{2})?|(?:\d{1,2}|[一两二三四五六七八九十]{1,3})\s*[点點](?:半|一刻|三刻|钟|整|[一二三四五六七八九十\d]{1,3}分?)?)\W*$|\s+", string.Empty).Length == 0 ? when : null;
    }

    private const string ToldEn = @"(?:said|says|told\s+\w+|announced|e-?mailed(?:\s+(?:us|me))?|wrote|posted|messaged)", PastEn = @"(?:yesterday|last\s+night|this\s+morning|just\s+now|earlier(?:\s+today)?)";

    // the day it was told on is not the day the entry stands on; what is only politeness says nothing about when; "I can't do 3" is why
    private static readonly Regex
        ToldOnZh = new(@"(?:昨天|前天|大前天|昨晚|今早|刚才|刚刚|上周[一二三四五六日天]?)(?=[^，,。；;\d点]{0,8}?(?:说|通知|告诉|讲|发(?:了|来|信|消息|邮件)|宣布)[^。\n]*" + MoveZh + ")", RegexOptions.CultureInvariant),
        ToldOnEn = new(@"(?<=\b" + ToldEn + @"\s)" + PastEn + @"\s*,?\s*(?=.*" + MoveEn + @")|^" + PastEn + @"\s*,?\s+(?=[^,.;]{1,30}?\b" + ToldEn + @"\b.*" + MoveEn + ")", Loose),
        PoliteEnd = new(@"\s*[,，]?\s*(?:if\s+(?:possible|you\s+(?:can|could|don['’]?t\s+mind)|(?:that|it)(?:['’]?s|\s+is)\s+(?:ok(?:ay)?|fine|possible|alright))|when(?:ever)?\s+you\s+(?:can|have\s+(?:a\s+)?time)|thanks(?:\s+a\s+lot)?|thank\s+you|cheers)\s*[.!]*$|[，,]?\s*(?:如果|要是)?(?:可以|方便|行|能行)的话[。！!]*$|[，,]\s*(?:谢谢你?|谢啦|多谢|麻烦了|麻烦你了|拜托了?|辛苦了)[。！!～~]*$", Loose),
        CantAt = new(@"^\s*(?:(?:sorry|hey|ok(?:ay)?|so)[,\s]+)*(?:I|we)\s+(?:can['’]?t|cannot|won['’]?t\s+be\s+able\s+to)\s+(?:do|make|come|be\s+there|meet)\s+(?:it\s+)?(?:at\s+)?(?:" + ClockEn + @"|then)(?:\s+any\s*more)?\s*[,;.]\s*(?:so\s+|but\s+)?(?=(?:(?:please|can\s+you|could\s+you|let['’]?s)\s+)*" + MoveEn + ")", Loose);

    /// <summary>A sentence with a move in it, without the words that only stand around it.</summary>
    public static string Plainly(string said)
    {
        if (said.Length is < 8 or > 160 || !MoveAny.IsMatch(said)) return said;
        var plain = CantAt.Replace(PoliteEnd.Replace(ToldOnEn.Replace(ToldOnZh.Replace(said, string.Empty), string.Empty), string.Empty), string.Empty).Trim();
        return plain.Length >= 6 && MoveAny.IsMatch(plain) ? plain : said;
    }

    /// <summary>「如果考试改到周五，我先复习哪一门」: what is asked is not whether the hours go together.</summary>
    private static readonly Regex AsksOfElse = new(@"先(?:复习|做|写|看)|哪一?[门科个份]|复习什么|怎么(?:复习|准备|安排)|\b(?:which|what\s+should|how\s+should|study|revise)\b", Loose);

    private static readonly Regex Later = new(@"晚|早|\b(?:late|later|early|earlier)\b", Loose);

    /// <summary>The move of a condition, a wish, or of what somebody else was asked for or wants; null when there is none.</summary>
    private static (string Move, string Beside)? May(string said)
    {
        if (said.Any(SearchTerms.IsCjk))
        {
            var (m, move) = (Match.Empty, string.Empty);
            if ((m = IfZh.Match(said)).Success) move = m.Groups["a"].Value + m.Groups["c"].Value;
            if (!Moves(move) && (m = TheWayZh.Match(said)).Success) move = m.Groups["c"].Value;
            if (!Moves(move) && (m = ClashZh.Match(said)).Success) move = m.Groups["c"].Value;
            if (!Moves(move) && (m = WishZh.Match(said)).Success && !m.Groups["c"].Value.Contains('把')) move = m.Groups["c"].Value;
            if (!Moves(move) && (m = AskZh.Match(said)).Success) move = m.Groups["c"].Value;
            if (!Moves(move) && (m = OthersZh.Match(said)).Success) move = m.Groups["c"].Value;
            if (!Moves(move) && (m = TheyWantZh.Match(said)).Success) move = m.Groups["c"].Value;
            if (!Moves(move)) return null;
            var left = Regex.Replace(said[..m.Index] + " " + said[Math.Min(said.Length, m.Groups["c"].Index + m.Groups["c"].Length)..], @"^\s*的话", string.Empty).Trim();
            move = Regex.Replace(move, @"^(?:那|所以|我们?|你|大家|真的?|也|就|再|说|真)*(?:能不能|可不可以|要不要|能够|能|可以|要|想)?(?=把|将)|(?:能不能|可不可以|要不要|会不会|能够|可以|真的?|能|(?<=会)会|要)(?=(?:再)?(?:往[后前]|改|挪|推|延|移|换|调|拖|提前|提早|晚|早))", string.Empty);
            return (Regex.Replace(move, @"^(?:那|所以|真的?)+|(?:了|呢|吧)+$", string.Empty).Trim(), left);
        }

        var e = WishEn.Match(said);
        if (!e.Success) e = OthersEn.Match(said);
        if (!e.Success) e = IfEn.Match(said);
        if (!e.Success || !MoveAny.IsMatch(e.Groups["c"].Value) && !Later.IsMatch(e.Groups["c"].Value) && !(IsAt.IsMatch(e.Groups["c"].Value) && Wished.IsMatch(e.Value))) return null;
        var c = e.Groups["c"];
        return (Order(c.Value.Trim()), said[..e.Index] + " " + said[(c.Index + c.Length)..]);

        static bool Moves(string words) => words.Length > 2 && (Regex.IsMatch(words, MoveZh + @"[^，,。]*(?:[点\d周号月天半]|小时|钟头|分钟|星期|礼拜|早上|上午|中午|下午|晚上)|(?:晚|早)\s*(?:一|两|二|三|半|\d)") );
    }

    /// <summary>"if the quiz is on Friday" tells of the quiz; "what if it was on Friday" thinks of moving it.</summary>
    private static readonly Regex Wished = new(@"^(?:what\s+if|if\s+only|it\s+would|I\s+|we\s+)", Loose);

    private static readonly Regex IsAt = new(@"^(?<thing>.+?)\s+(?:is|are|was|were|starts?|begins?|goes)\s+(?<to>(?:to|at|on)\s+.+)$", Loose),
        Passive = new(@"^(?<thing>.+?)\s+(?:(?:will|would|could|might|may|can|has|have|had|to)\s+)*(?:gets?|got|is|are|was|were|be|been|being)\s+(?<verb>moved|pushed|postponed|delayed|shifted|rescheduled|brought|changed)\s+(?<rest>.+)$", Loose),
        Moving = new(@"^(?<thing>(?!move|push|shift|postpone|delay|reschedule|bring|change).+?)\s+(?:(?:will|would|could|might|may|can)\s+)?(?:moves?|shifts?|goes|switches|moved|shifted)\s+(?<rest>.+)$", Loose),
        Doer = new(@"^(?:I|we|you|they|he|she|someone|somebody|the\s+(?:lecturer|others|group|team|leader|teacher))\s+(?:(?:will|would|could|might|may|can|do|did|have|had|to|decide\s+to|want\s+to|don['’]?t)\s+)*(?=(?:move|push|postpone|delay|shift|reschedul|bring|brought|change))", Loose);

    /// <summary>"the group meeting gets pushed back an hour" → "push the group meeting back an hour", "we moved it to 4" → "move it to 4", "the lab is at 4" → "move the lab to 4".</summary>
    public static string Order(string move)
    {
        move = Doer.Replace(move, string.Empty);
        static string Verb(string v) => Regex.Replace(v.ToLowerInvariant(), @"^(?:(mov|postpon|reschedul|chang)(?:ed|es|ing|e)?|(push|delay|shift)(?:e?d|e?s|ing)?|br(?:ought|inging|ing))$", m => m.Groups[1].Success ? m.Groups[1].Value + "e" : m.Groups[2].Success ? m.Groups[2].Value : "bring");
        if (Regex.Match(move, @"^(?<verb>\w+)\b(?<rest>.*)$", Loose) is { Success: true } first && Verb(first.Groups["verb"].Value) is "move" or "postpone" or "reschedule" or "change" or "push" or "delay" or "shift" or "bring" && Verb(first.Groups["verb"].Value) is var verb)
            return verb + first.Groups["rest"].Value;
        if (Passive.Match(move) is { Success: true } p) return $"{Verb(p.Groups["verb"].Value)} {p.Groups["thing"].Value} {p.Groups["rest"].Value}";
        if (!Later.IsMatch(move) && Moving.Match(move) is { Success: true } g) return $"move {g.Groups["thing"].Value} {g.Groups["rest"].Value}";
        if (!Later.IsMatch(move) && IsAt.Match(move) is { Success: true } at) return $"move {at.Groups["thing"].Value} {Regex.Replace(at.Groups["to"].Value, @"^(?:at|on)\b", "to", Loose)}";
        return Regex.Replace(move, @"\bwere\b", "is", Loose);
    }
}
