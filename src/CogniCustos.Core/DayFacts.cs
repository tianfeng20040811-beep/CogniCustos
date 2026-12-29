using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-28, after the first of three packs that nobody had seen: five of the fourteen wrong answers were questions about the calendar that had been understood, and were then answered with the bare list of a day.
// What can be worked out from the calendar is written down here in finished sentences: which comes first, how much time lies between, what fits where, when to leave, what is left. The words of the question say
// which of them are shown, a model names the one that answers, and it writes none of them (as for the course plans, PlanFacts.cs).
internal static class DayFacts
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>From which share of the model on its number is taken.</summary>
    internal const double SureSmall = 0.45, Sure = 0.5;

    /// <summary>An entry, a task with its last day, or a card that waits.</summary>
    internal sealed record Thing(string Name, DateTime Day, TimeOnly? Start, TimeOnly? End, bool Task, bool Waits)
    {
        public DateTime From => Day.Date + (Start ?? (Task ? new TimeOnly(23, 59) : TimeOnly.MinValue)).ToTimeSpan();
        public DateTime Till => End is { } e && (Start is not { } s0 || e > s0) ? Day.Date + e.ToTimeSpan() : Start is { } s ? Day.Date + s.ToTimeSpan() : From;
        public bool Timed => !Task && Start is not null;
    }

    /// <summary>
    /// What is asked: the student's words, all that is coming, the things that are named (or were spoken of), those told in the last answer, the days, a span of days, the lengths and hours that were said.
    /// <see cref="Before"/> is the question before this one, with the lengths that were said in it.
    /// </summary>
    internal sealed record Asked(string Words, IReadOnlyList<Thing> All, IReadOnlyList<Thing> Of, IReadOnlyList<Thing> Told, IReadOnlyList<DateTime> Days, (DateTime From, DateTime To)? Span, IReadOnlyList<int> Lengths, IReadOnlyList<TimeOnly> Hours,
        DateTime Now, bool Zh, int Ready = 0, string Before = "", IReadOnlyList<int>? LengthsBefore = null, bool Named = false, bool Leaned = false);

    /// <summary>One sentence; <see cref="Clear"/>: the words of the question ask for just this.</summary>
    internal sealed record Fact(string Kind, string Text, bool Clear = false);

    private static Regex R(string p) => new(p, Loose);

    // the kinds in the order in which they are shown
    private static readonly (string Kind, Regex Says)[] Wanted =
    [
        ("late", R(@"\b(?:wait|leave\s+it|put\s+it\s+off|still\s+ok|too\s+late|in\s+time|overdue|late)\b|能不能?晚|能晚|晚[一两二三四五\d]?天|拖到|再晚|来得及(?:交|还|弄)|过期|太晚|迟了")),
        ("leave", R(@"\b(?:leave|set\s+(?:off|out)|head\s+(?:out|off)|get\s+up|wake|up\s+by|be\s+up|alarm|sleep|bed|crash|lie\s+in|out\s+the\s+door)\b|出门|出发|动身|起床|几点起|[得要]起|早起|早走|几点走|睡到|睡懒觉|睡觉|够了")),
        ("reach", R(@"\b(?:make\s+it|on\s+time|in\s+time|reach|get\s+(?:there|home|back)|home\s+by|back\s+(?:by|in\s+time)|there\s+by|across|away|enough|tight|rush|risky|safe|safer)\b|赶得上|赶上|赶得及|来得及|赶到|赶过去|赶回|到得了|迟到|够|太紧|紧不紧|太险|稳")),
        ("pair", R(@"\b(?:between|gap|apart|before|after|first|sooner|earlier|later|urgent|close|back\s+to\s+back|straight|breathing|break|in\s+between)\b|隔|之间|中间|之前|之后|以前|以后|前还是|后还是|先|更急|急|哪个早|哪个晚|差几天|紧接|连着|离")),
        ("longer", R(@"\b(?:over|longer|runs?|pushed|push|delay\w*|drag\w*|late|later|extra|starts?\s+late)\b|拖|推迟|延|超时|晚[^，,。]{0,8}(?:开始|结束|完|散)|晚一?个?半?个?(?:小时|钟)|聊到|开到|要是改|改到")),
        ("fit", R(@"\b(?:fit|squeeze|good\s+time|best\s+time|time\s+for|time\s+to|room\s+for|slot|when\s+(?:can|could|should|do|would)\s+i|when['’]?s?\s+(?:a\s+|is\s+a\s+)?good|which\s+(?:day|evening|night|morning|afternoon)|find\s+me|get\s+\w+\s+(?:in|done)|does\s+\w+\s+(?:\w+\s+)?work|could\s+i|can\s+i)\b|适合|合适|抽|安排|挤出|塞|写得完|什么时候(?:能|可以|写|做|弄|改|去|复习)|啥时候(?:能|可以|写|做|弄|改|去|复习)|哪会儿|哪天|哪个?晚|哪几|能不能|有时间|行不|行吗|行吧|好不好|能先")),
        ("half", R(@"\b(?:evening|night|morning|afternoon)s?\b|晚上|上午|早上|下午|中午|[明今后]晚|[明今]早")),
        ("light", R(@"\b(?:light|lighter|lightest|less|least|busy|busier|busiest|packed|full|fuller|fullest|free|freer|freest|empty|emptier|emptiest|easier|quieter|better|worse|more)\b|轻松|松|忙|闲|空|满|事多|事少|哪天")),
        ("ends", R(@"\b(?:first|last|final|earliest|latest|start\s+of|finished|done|over|end|ends|finish|finishes|out|off|home)\b|最后|第一|最早|最晚|最迟|头一|完事|结束|散|下班|下课|能走|歇|收工|能完|做完")),
        ("next", R(@"\b(?:next|then\s+what|following|afterwards|the\s+one\s+after|after\s+that|and\s+then|else|coming\s+up)\b|下一|接下来|接着|然后|之后|后面|完了|最近一")),
        ("count", R(@"\b(?:how\s+many|number\s+of|how\s+much|only|times)\b|几[件个条样次项节堂趟]|多少[件个条样次项]|几样|一共|只有|只剩|就[^，,。]{1,8}了")),
        ("until", R(@"\b(?:how\s+(?:long|far|many\s+days|soon)|days|weeks|weekends|till|until|left)\b|多久|几天|多少天|几个周末|还有[^，,。]{0,6}天|还剩")),
        ("hour", R(@"")),
        ("besides", R(@"\b(?:else|other|others|anything|only|just|nothing|still|both|also)\b|别的|其他|另外|还有|只有|没事|没别的|就[^，,。]{1,8}[吧吗了]")),
        ("gone", R(@"\b(?:gone|done|over|left|remaining|remain|plate|miss|skip|by\s+(?:then|the\s+time|\w+day)|still)\b|过去了|耽误|错过|剩|没弄|落下|还没|算完")),
        ("long", R(@"\b(?:how\s+long|hours?|hrs?|add\s+up|total|altogether|together|takes?)\b|多长|多久|几个?小时|几个?钟|加起来|合起来|总共")),
        ("free", R(@"\b(?:free|empty|clear|nothing|open|available|off|totally|completely|stay|have\s+to|need\s+to|go\s+out|plans?)\b|空|没事|闲|有事|要出门|没有事|休息|补觉")),
        ("kind", R(@"\b(?:no|any|got|have|is\s+there|there['’]?s)\b[^.?!]{0,24}\b(?:class|classes|lecture|lesson|lessons|exam|exams|test|meeting|meetings|shift|appointments?)\b|[没有][^，,。]{0,6}(?:课|考试|会|班)")),
    ];

    // words that ask for one kind of answer and no other
    private static readonly Regex
        CLonger = R(@"\b(?:if|might|may|could|gonna|going\s+to|will|what\s+if|in\s+case|when)\b.*\b(?:over|late|later|longer|back|extra)\b|\bruns?\s+(?:an?\s+\w+\s+|\d+\s*\w*\s+)?(?:over|late|long|till|until|to)\b|\bpushed\s+(?:back|by|\d)|\bdelayed\b|(?:要是|如果|万一|假如|会|就算).{0,14}(?:拖|推迟|延|超时|晚)|拖(?:到|了|堂|一|个|半|两|俩|\d)|超时|(?:聊|开|吃|打|讲|练|玩)到"),
        CReach = R(@"\b(?:make\s+it|in\s+time|on\s+time|enough(?:\s+time)?|too\s+(?:tight|close|late|risky)|earliest\s+i\s+can|(?:get|be)\s+there)\b|赶得?[上及到]|来得及|来不及|够不够|够.{0,8}[吗不么？?]|迟到|太[紧险赶]|能吃上|到得了"),
        CSetsOut = R(@"\b(?:leave|leaving|set\s+(?:off|out)|head\s+(?:out|off))\b|出门|出发|动身"),
        CLeave = R(@"\b(?:what\s+time|when)\s+(?:do|should|must|shall)\s+(?:i|we)\s+(?:have\s+to\s+|need\s+to\s+)?(?:go|start\s+walking|get\s+going)\b(?!\s+(?:to\s+(?:the|my|bed|sleep)|and|there))|\b(?:what\s+time|when)\b.*\b(?:leave|get\s+up|wake|set\s+(?:off|out)|head\s+(?:out|off)|(?:be|gotta|to|i)\s+up)\b|\b(?:sleep|stay\s+in\s+bed|lie\s+in|in\s+bed)\s+(?:till|until)\b|几点(?:钟)?(?:得|要|该|就|我)*(?:出门|出发|动身|走|起)|睡到"),
        CSleep = R(@"\b(?:crash|sleep|bed)\b|睡"),
        CBeside = R(@"\b(?:the\s+)?(?:day|night|evening)\s+(?:before|after)\b(?!\s+(?:tomorrow|yesterday))|前一[天晚]|后一天|头一[天晚]|第二天|前后(?:两|一)天"),
        CWhat = R(@"\b(?:anything|what|free|busy|something|nothing|got|is|do|have)\b|空|有[事啥什]|啥|什么|安排|忙"),
        CTwo = R(@"\b(?:busy|busier|packed|light(?:er)?|freer?|full(?:er)?|quiet(?:er)?|easier|better|worse|less|more)\b|忙|松|闲|满|空|轻松|事[多少]|更好|合适|适合"),
        CWhich = R(@"\b(?:which|or|what)\b|哪|还是|更|比"),
        CMost = R(@"\b(?:busiest|fullest|most\s+(?:packed|busy|full|stuff|things))\b|最(?:忙|满|多事|累)|(?:事|安排)最多"),
        CLeast = R(@"\b(?:emptiest|freest|quietest|lightest|easiest|most\s+(?:free|empty)|least\s+(?:busy|packed|full|stuff))\b|最(?:空|闲|松|轻松|清闲|少)|(?:事|安排)最少"),
        CSlot = R(@"\b(?:fit|squeeze|find|slot|when|which|where|(?:time|room)\s+for|can\s+i|could\s+i|good\s+time|best|get)\b|能|什么时候|啥时候|哪|几点|塞|挤|抽|放得下|写得完|做得完"),
        CWhen = R(@"\b(?:when\s+(?:can|could|should|do|would)\s+i|when['’]?s?\s+(?:is\s+)?a\s+good|(?:good|best|right)\s+(?:time|day)|which\s+(?:day|evening|night|morning|afternoon)s?\b.*\b(?:for|to|work|suits?|best|good))\b|哪(?:天|个?晚上?|几天).{0,8}(?:适合|合适|方便|最?好|能|可以)|(?:什么时候|啥时候|哪会儿|几点)(?:能|可以|适合|方便|去|做|写|弄|复习|改)|适合.{0,8}(?:哪|什么时候)"),
        CMiss = R(@"\b(?:miss|missing|skip)\b|\b(?:hit|clash|conflict|affect|mess|in\s+the\s+way|matter)\b|错过|耽误|落下|影响|撞|冲突"),
        CAway = R(@"\b(?:sick|ill|away|flu|fever)\b|病|发烧|请假|躺|不在|出门|回家"),
        CGone = R(@"\b(?:done\s+and\s+gone|(?:over|finished|behind\s+me|out\s+of\s+the\s+way|done)\s+(?:with\s+)?by)\b|(?:到|等).{0,12}(?:过去|结束|搞定|完)了?"),
        CLate = R(@"\b(?:wait|late|leave\s+it|still\s+ok|in\s+time|safe|safer)\b|能晚|晚.{0,2}天|拖到|来得及|来不及|太晚|稳|行[不吗么]|可以[吗不]|赶得"),
        CCount = R(@"\bhow\s+many\b(?!\s+(?:more\s+)?(?:days|weeks|weekends|hours|hrs|minutes|mins|nights|sleeps|marks|points|percent|pages|chapters|topics|credits|months))|几[个件条样项节堂场](?!(?:小时|钟|月|星期|礼拜|周末))|多少[个件条样项节堂场](?!(?:小时|钟|月|星期|礼拜|周末))"),
        CWeekdayAsked = R(@"\b(?:what|which)\s+(?:day|weekday)(?:\s+of\s+the\s+week)?\s+(?:is|was|does|will)\s+(?:the\s+)?(?:\d|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec|christmas|new\s+year|boxing)|\b\d{1,2}(?:st|nd|rd|th)?\s+(?:is\s+)?(?:a\s+)?(?:what|which)\s+(?:day|weekday)\b|[号日]\s*(?:那天)?(?:是|在)?(?:星期|周|礼拜)几"),
        CSameSpan = R(@"\b(?:in|on)\s+the\s+same\s+(?<w>week|day|month)\b|\bsame\s+(?<w>week|day|month)\W*$|同一?(?<w>周|天|个?星期|个?礼拜|个?月)|在一(?<w>周|天)(?:吗|么)"),
        CLastBefore = R(@"\blast\s+(?:thing|entry|event|appointment|commitment|item)\b.*\bbefore\b|前的?最后(?:一)?(?:件|个|项|样)?(?:事|安排|日程)?|最后一(?:件|个|项).{0,8}前"),
        CIHave = R(@"^\W*(?:(?:so|and|ok(?:ay)?|wait|hey|but)\W+)*(?:i|we)(?:['’]?ve\s+got|['’]?ve|\s+have(?:\s+got)?|\s+got|\s+still\s+have)\b|^(?:那|所以|嗯|等等|[，,\s])*(?:(?:我|我们|咱们).{0,8}(?:要|有|得)|[^，,。？?]{1,8}(?:我|我们|咱们)(?:是)?(?:要|有|得))"),
        CRightAt = R(@"^(?!.*(?:\b(?:move|change|push|make|can|could|shall|should|let['’]?s|add|put|set|if)\b|改|换|挪|推|提前|可以|能不能|行[吗吧不]|要不|延)).*(?:\b(?:right|correct|yeah|no|innit)\W*$|(?:对吧|对吗|对不对|没错吧|没错|是吧|是不是|[点半分刻](?:钟|开始|结束|考|上课|开|到)?吧)\W*$)"),
        CMorning9 = R(@"\bmornings?\b|上午|早上|早晨"), CAfternoon9 = R(@"\bafternoons?\b|下午"), CEvening9 = R(@"\bevenings?\b|\bnights?\b|晚上|晚间"),
        CWeekendSaid = R(@"week|working|\bdays?\b|\b(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?s?\b|how\s+(?:long|many)|\p{IsCJKUnifiedIdeographs}"),
        CNoWeekend = R(@"\b(?:without|not\s+counting|excluding|exclude|minus|except|don['’]?t\s+count|week\s?days|working\s+days|how\s+many\s+weekends)\b|几个周末|工作日|去掉|扣掉|扣除|除去|不算|刨去"),
        CSum = R(@"\badd\b.*\bup\b|\b(?:total|altogether|in\s+all|combined)\b|加起来|合起来|一共|总共"),
        CHoursFree = R(@"\bhow\s+(?:many|much)\s+(?:free\s+)?(?:hours?|time)\b.{0,40}\bfree\b|\bhow\s+much\s+free\s+time\b|\bhow\s+many\s+free\s+hours\b|空(?:着|闲|出来|的)?(?:时间)?(?:有|还有|是)?(?:几|多少)个?(?:小时|钟头|钟)|(?:几|多少)个?(?:小时|钟头|钟)(?:是|有)?(?:空|闲)"),
        CHours = R(@"\b(?:hours?|hrs?|long|time)\b|小时|多久|多长|钟头|个钟"),
        CElse = R(@"\b(?:anything|something|what|nothing)\s+else\b|\bapart\s+from\b|\bother\s+than\b|别的|其他|其它|还剩[啥什]|还有[啥什]"),
        COverBy = R(@"\b(?:over|done|finished?|out|ended|through)\b[^,.?!]{0,14}\bby\b|\bby\s+(?:then|that\s+time)\b|完了?没|结束了?没|(?:完|结束|散)了?(?:吗|么)|(?:能|会|可以)(?:结束|完事|散|完|出来)(?:了)?(?:吗|么|不|吧)"),
        CArrive = R(@"会不会(?:晚|迟到|来不及|赶不上)|(?:会|要)(?:晚|迟到)(?:吗|么|不)|来得及|来不及|赶得?[上及到]|迟到|\b(?:will|would|am|be|being)\b.{0,8}\blate\b|\bmake\s+it\b|\b(?:on|in)\s+time\b"),
        CRuns = R(@"\bruns?\b|\bover\b(?!\s+by\b)|\blonger\b|\bdrags?\b|拖|超时|延|(?:聊|开|吃|打|讲|练|玩|做|上)到"),
        CBeforeDay = R(@"\bbefore\s+(?:(?:next|this|the|on)\s+)*(?:(?:mon|tues?|wed|thu|thurs?|fri|sat|sun)\b|\w+day\b|\d|tomorrow\b)|之前|以前|[日号天一二三四五六]前"),
        CEnds = R(@"\b(?:what\s+time|when)\s+(?:can|could|will|do|am|should)\s+i\s+(?:(?:be|get|go|head)\s+)*(?:home|back|out)\b|几点(?:钟)?(?:我|才|就|大概|能|可以)*(?:能|可以)(?:回家|回去|回宿舍|到家|走人|出来|撤|脱身)|\b(?:what\s+time|when)\b.*\b(?:finish|finishes|ends?|over|done|out|off)\b|\b(?:ends?|ending|finish(?:es)?|over)\s+(?:before|in\s+time)\b|几点(?:钟)?(?:我|能|可以|就|才|会)*.{0,3}(?:结束|散|完|能走|下课|下班|歇|收工|放学)|(?:结束|散场|下课|下班).{0,3}几点"),
        CEdge = R(@"\b(?:last|latest|final|first|earliest)\b|最[后晚早先迟]|第一[个件场]"),
        CLast = R(@"\b(?:last|latest)\b|\bfinal\s+(?:one|thing|entry|item|appointment|meeting|task)\b|最[后晚迟]"),   // "anything else before the final?" asks of an exam (12-28)
        CPair = R(@"\b(?:between|gap|apart|before\s+or\s+after|how\s+long\s+(?:after|before)|(?:straight|right)\s+after)\b|\bwhich\b.*\b(?:first|sooner|earlier|later|urgent)\b|隔|中间|之间|差几天|[前后]还是|还是.{0,14}[前后]|哪个.{0,4}[先急早晚前后]|先.{0,10}还是"),
        CLieIn = R(@"\b(?:sleep|lie)\s+in\b|\bstay\s+in\s+bed\b|睡懒觉|自然醒|晚点起"),
        CStill = R(@"\bstill\b|\bleft\b|剩(?!.{0,4}没[弄做交写完])|还有[啥什哪]"),
        CFromWhen = R(@"\bfrom\s+(?:what\s+time|when)\s+(?:am|are|can)\b|几点(?:开始|以后|之后|起)?(?:就|才)?(?:有空|没事|空)"),
        CFreeDay = R(@"(?:什么|一点|啥)?事(?:情)?也?都?没有|没有?(?:安排|事)|\b(?:stay|free|nothing|off|rest|empty|home|chill|relax|clear)\b|没事|空|休息|在家|宅|歇|补觉"),
        CWhichDay = R(@"\b(?:which|what|any)\s+(?:days?|one|mornings?|afternoons?|evenings?|nights?)\b|\b(?:my|the|all|both)\s+(?:mornings|afternoons|evenings|nights)\b|哪(?:几)?个?(?:早上|上午|下午|晚上)|哪几?天|哪个?早上|几天.{0,12}(?:没|空)"),
        CPick = R(@"\b(?:pick|choose)\s+(?:one|a\s+day|the\s+best)\b|挑一?[个天]|选一?[个天]"),
        CAfter = R(@"\bafter\s+(?:that|it|this|the)\b|\bafterwards\b|[打练吃开看做上考聊剪谈完](?:完|好|后)(?:了|以?后|之后)?.{0,8}(?:还能|能|可以|有空|有事|还有(?!几|多)|去|直接)|完了?(?:以?后|之后)?(?:还能|直接|马上|接着)"),
        CLeft = R(@"\bleaves?\s+me\b|\bhow\s+much\s+(?:free\s+)?time\b|多少(?:空|时间)|多大空"),
        CSuits = R(@"适合|合适|\bgood\s+for\b|\bsuits?\b"),
        CSqueeze = R(@"\bsqueeze\b|\bfit\b.*\bin\b|塞|挤|放得下|[写做弄看]得完"),
        CHalfLike = R(@"\b(?:what['’]?s|what\s+is|how['’]?s|how\s+is|hows)\s+(?:my|the)\s+(?:morning|afternoon|evening|night)\b|\b(?:morning|afternoon|evening|night)\s+(?:looks?|like)\b|(?:上午|早上|下午|晚上)(?:呢|怎么样|忙不忙|空不空|有[啥没什])"),
        CHandIn = R(@"\b(?:everything|all)\b.*\b(?:handed\s+in|done|finished|submitted)\b|\boverdue\b.*\bby\b|(?:都|全部?).{0,6}(?:交|弄|做|写)(?:完|得完|掉)"),
        CDueOf = R(@"\b(?:any|which|one)\s+of\b.*\b(?:deadline|due)\b|\bha(?:s|ve)\s+an?\s+deadline\b|哪[个些].{0,6}(?:截止|要交)|有没有.{0,6}(?:截止|要交)"),
        CRounds = R(@"(?<n>\d|[一二两三四五六])\s*(?:轮|遍)|\b(?<n>\d|two|three|four|five)\s+(?:rounds|times|passes)\b"),
        CEnough = R(@"\benough\b|够"),
        CCanBefore = R(@"\b(?:can|could|should)\s+i\b.*\b(?:before|first)\b|能.{0,10}(?:之前|以前|先)|先.{0,10}(?:行|能|来得及)"),
        CAsks = R(@"[?？]|\bfind\s+me\b|\bslot\b|\bright\W*$|\b(?:pick|choose|prefer)\b|是不是|有没有|(\p{L})不\1|挑|选一|只想|\b(?:what|when|which|how|where)['’]?s?\b|\b(?:is|are|do|does|did|can|could|will|would|should|any|anything|enough|if)\b|吗|么|呢|吧|不$|没$|哪|几|多|什么|啥|怎|能|够|会|要是"),
        CThatDay = R(@"\b(?:that|same)\s+day\b|那天|当天|同一天"),
        CFree = R(@"\b(?:free|ok(?:ay)?|safe|clash|hit|possible|work|fine|busy|anything|something|available|conflict)\b|撞|冲突|行[不吗吧么]|空|有事|可以|能|来得及"),
        CWhole = R(@"\b(?:totally|completely|whole|entirely|all)\b|整天|全天|完全|都空|一整天"),
        CWhether = R(@"^\W*(?:(?:so|and|ok(?:ay)?|cool|good|great|nice|hmm+|then|but|wait|well|oh|ugh|hey)[,\s]+)*(?:can|could|is|are|do|does|will|would|am)\b|能不能|可不可以|行不行|[吗么]\W*$|不\W*$"),
        CGoes = R(@"\b(?:prefer|rather|only|any|what\s+about|how\s+about|instead|other)\b|只想|只能|换|呢\W*$|还是|或者|别的|最好"),
        CSaysWhole = R(@"\bgap|between|apart\b|隔|中间|之间");

    /// <summary>What answers the question, at most twelve sentences; the last ones are what the older answers tell anyway (kind "list" and "when").</summary>
    internal static IReadOnlyList<Fact> Of(Asked q)
    {
        var (zh, now) = (q.Zh, q.Now);
        var facts = new List<Fact>();
        var clearly = false;
        void Add(string kind, string? text) { if (text is { Length: > 0 } && facts.All(f => f.Text != text)) facts.Add(new Fact(kind, text, clearly)); }
        var wanted = Wanted.Where(w => w.Kind == "hour" ? q.Hours.Count > 0 : w.Says.IsMatch(q.Words)).Select(w => w.Kind).ToList();
        var of = q.Of;
        var entries = q.All.Where(a => !a.Task && a.Till > now).OrderBy(a => a.From).ToList();
        var tasks = q.All.Where(a => a.Task && a.Day != DateTime.MaxValue.Date).OrderBy(a => a.From).ToList();
        var coming = entries.Concat(tasks).OrderBy(a => a.From).ToList();
        var days = q.Days.Count > 0 ? q.Days : of.Count > 0 ? of.Select(o => o.Day.Date).Distinct().ToList() : q.Told.Select(t => t.Day.Date).Distinct().Count() == 1 ? [q.Told[0].Day.Date] : [];
        var half = HalfOf(q.Words);
        var one = of.FirstOrDefault(o => o.Timed) ?? of.FirstOrDefault();
        // what a question about a day alone is about: the first thing of that day
        var ofDay = one ?? (days.Count == 1 ? entries.FirstOrDefault(a => a.Timed && a.Day.Date == days[0]) : entries.FirstOrDefault(a => a.Timed));
        var length = q.Lengths.Count > 0 ? q.Lengths[0] : 0;
        var way = Way.IsMatch(q.Words) || length is > 0 and <= 120 && wanted.Contains("leave");

        clearly = true;
        Clearly();
        clearly = false;

        foreach (var kind in wanted)
            switch (kind)
            {
                case "late":
                    foreach (var t in of.Where(o => o.Task && o.Day != DateTime.MaxValue.Date).Take(2))
                        foreach (var d in q.Days.Where(d => d != t.Day.Date).Concat(q.Days.Count == 0 && DaysLate(q.Words) is > 0 and var n ? [t.Day.Date.AddDays(n)] : []).Take(2))
                            Add(kind, d > t.Day.Date ? Say($"{Q(t)} is due {D(t.Day)}; {D(d)} would be {Days(d - t.Day.Date)} late.", $"{Q(t)}{D(t.Day)} 截止，{D(d)} 就晚了 {(d - t.Day.Date).Days} 天。")
                                : Say($"{Q(t)} is due {D(t.Day)}; {D(d)} is still in time.", $"{Q(t)}{D(t.Day)} 截止，{D(d)} 还来得及。"));
                    break;
                case "leave" when ofDay is { Timed: true } goes:
                    if (q.Lengths.Count > 0 || q.Ready > 0)
                    {
                        var ready = q.Ready;
                        var road = q.Lengths.Where(l => l != ready || q.Lengths.Count(x => x == l) > 1).DefaultIfEmpty(0).First();
                        if (road is > 0 and <= 300)
                        {
                            Add(kind, ready > 0 ? Say($"With {L(road)} of way and {L(ready)} to get ready, you get up at {T(goes.From.AddMinutes(-road - ready))} and leave at {T(goes.From.AddMinutes(-road))}: {Q(goes)} starts at {T(goes.From)} on {D(goes.Day)}.",
                                    $"路上 {L(road)}、收拾 {L(ready)}，{T(goes.From.AddMinutes(-road - ready))} 起，{T(goes.From.AddMinutes(-road))} 出门：{Q(goes)}{D(goes.Day)} {T(goes.From)} 开始。")
                                : Say($"With {L(road)} of way you leave at {T(goes.From.AddMinutes(-road))}: {Q(goes)} starts at {T(goes.From)} on {D(goes.Day)}.", $"路上 {L(road)}，{T(goes.From.AddMinutes(-road))} 出门：{Q(goes)}{D(goes.Day)} {T(goes.From)} 开始。"));
                            foreach (var h in q.Hours.Take(2)) if (goes.Day.Date + h.ToTimeSpan() is var up && up < goes.From && (goes.From.AddMinutes(-road) - up).TotalMinutes is var left && Math.Abs(left) < 600)
                                Add(kind, left >= 0 ? Say($"Yes: you leave at {T(goes.From.AddMinutes(-road))} for {Q(goes)} ({T(goes.From)}), {(left == 0 ? "exactly then" : L((int)left) + " after " + T(up))}.", $"可以：{Q(goes)} {T(goes.From)} 开始，{T(goes.From.AddMinutes(-road))} 出门就行，离 {T(up)} 还有 {L((int)left)}。")
                                    : Say($"No: for {Q(goes)} at {T(goes.From)} you leave at {T(goes.From.AddMinutes(-road))}, {L((int)-left)} before {T(up)}.", $"不行：{Q(goes)} {T(goes.From)} 开始，{T(goes.From.AddMinutes(-road))} 就要出门，比 {T(up)} 早 {L((int)-left)}。"));
                        }
                        else if (ready > 0) Add(kind, Say($"{L(ready)} before {Q(goes)} ({T(goes.From)} on {D(goes.Day)}) is {T(goes.From.AddMinutes(-ready))}.", $"{Q(goes)}{D(goes.Day)} {T(goes.From)} 开始，再往前 {L(ready)} 是 {T(goes.From.AddMinutes(-ready))}。"));
                    }
                    else
                    {
                        foreach (var h in q.Hours.Take(2)) if (goes.Day.Date + h.ToTimeSpan() is var at && at < goes.From && goes.From - at < TimeSpan.FromHours(10))
                            Add(kind, Say($"{T(at)} is {L((int)(goes.From - at).TotalMinutes)} before {Q(goes)} ({T(goes.From)}). How long the way takes is not in your calendar.", $"{T(at)} 是{Q(goes)}（{T(goes.From)}）开始前 {L((int)(goes.From - at).TotalMinutes)}。路上要多久，日历里没有写。"));
                        if (facts.All(f => f.Kind != kind)) Add(kind, Say($"The first thing on {D(goes.Day)} is {Q(FirstOn(goes.Day)!)} at {T(FirstOn(goes.Day)!.From)}. How long the way takes is not in your calendar.", $"{D(goes.Day)} 第一件是{Q(FirstOn(goes.Day)!)}，{T(FirstOn(goes.Day)!.From)} 开始。路上要多久，日历里没有写。"));
                    }

                    break;
                case "leave" when days.Count == 1 && entries.All(a => a.Day.Date != days[0]):
                    Add(kind, Say($"Nothing on {D(days[0])}: you can sleep as long as you like.", $"{D(days[0])} 没有安排，想睡到几点都行。"));
                    break;
                case "reach":
                case "pair":
                    foreach (var (a, b) in Pairs()) Add("pair", Pair(a, b));
                    if (kind == "reach" && one is { Timed: true } from9 && q.Lengths.Count > 0 && way)
                    {
                        var there = from9.Till.AddMinutes(length);
                        Add(kind, Say($"{Q(from9)} ends at {T(from9.Till)}; {L(length)} later it is {T(there)}.", $"{Q(from9)} {T(from9.Till)} 结束，再过 {L(length)}是 {T(there)}。") + (q.Hours.Select(h => from9.Day.Date + h.ToTimeSpan()).FirstOrDefault(h => h >= from9.From) is { Year: > 1 } by
                            ? there <= by ? Say($" So {T(by)} works, with {L((int)(by - there).TotalMinutes)} to spare.", $" {T(by)} 来得及，还多出 {L((int)(by - there).TotalMinutes)}。") : Say($" So {T(by)} is too early, by {L((int)(there - by).TotalMinutes)}.", $" {T(by)} 来不及，差 {L((int)(there - by).TotalMinutes)}。") : string.Empty));
                    }

                    break;
                case "longer" when one is { Timed: true } it:
                {
                    var starts = Regex.IsMatch(q.Words, @"\b(?:push\w*|moved?|starts?|later|delay\w*)\b|推迟|挪|改到|晚[^，,。]{0,8}开始", Loose) && !Regex.IsMatch(q.Words, @"\bruns?\b|\bover\b|\blonger\b|拖|聊到|开到|结束", Loose);
                    DateTime? newEnd = length > 0 ? it.Till.AddMinutes(length) : q.Hours.Select(h => it.Day.Date + h.ToTimeSpan()).FirstOrDefault(h => h > it.From) is { Year: > 1 } h9 ? h9 : null;
                    if (newEnd is not { } till) break;
                    var from = starts && length > 0 ? it.From.AddMinutes(length) : it.From;
                    var hit = entries.FirstOrDefault(a => a.Timed && !Same(a, it) && a.Day.Date == it.Day.Date && a.From < till && a.Till > from && !(a.Till <= it.From));
                    var then = entries.FirstOrDefault(a => a.Timed && !Same(a, it) && a.Day.Date == it.Day.Date && a.From >= till);
                    Add(kind, (starts && length > 0 ? Say($"{L(length)} later {Q(it)} would be {T(from)}–{T(till)}", $"晚 {L(length)}的话，{Q(it)}就是 {T(from)}–{T(till)}") : Say($"Then {Q(it)} would end at {T(till)} instead of {T(it.Till)}", $"那样{Q(it)}就到 {T(till)} 结束，原来是 {T(it.Till)}"))
                        + (hit is not null ? Say($"; that runs into {Q(hit)} ({T(hit.From)}–{T(hit.Till)}).", $"，会撞上{Q(hit)}（{T(hit.From)}–{T(hit.Till)}）。") : then is not null ? Say($"; {Q(then)} starts at {T(then.From)}, so {L((int)(then.From - till).TotalMinutes)} are left.", $"；{Q(then)} {T(then.From)} 才开始，中间还有 {L((int)(then.From - till).TotalMinutes)}。")
                            : Say("; nothing else that day is touched.", "，当天别的安排都不受影响。")));
                    break;
                }

                case "fit":
                case "half" when wanted.Contains("fit") || wanted.Contains("free") || wanted.Contains("light"):
                    if (facts.Any(f => f.Kind == "fit")) break;
                    var need = q.Lengths.Count > 0 && !way ? length : 0;
                    var (since, to) = Range();
                    foreach (var d in Between(since, to).Take(8).Where(_ => (to - since).Days <= 1)) Add("fit", FitOn(d, need, half));
                    if ((to - since).Days > 1) Add("fit", FitIn(since, to, need, half));
                    break;
                case "light" when q.Days.Count == 2:
                    if (facts.All(f => f.Kind != kind)) Add(kind, Lighter(q.Days[0], q.Days[1]));
                    break;
                case "ends":
                    if (one is { Timed: true } e1) Add(kind, Say($"{Q(e1)} ends at {T(e1.Till)} on {D(e1.Day)}.", $"{Q(e1)}{D(e1.Day)} {T(e1.Till)} 结束。") + After(e1));
                    foreach (var d in days.Take(1))
                    {
                        if (FirstOn(d) is { } f1 && Regex.IsMatch(q.Words, @"\b(?:first|earliest|start)\b|第一|最早|头一", Loose)) Add(kind, Say($"The first thing on {D(d)} is {Q(f1)}, {Hours(f1)}.", $"{D(d)} 第一件是{Q(f1)}，{Hours(f1)}。"));
                        if (LastOn(d) is { } l1) Add(kind, Say($"The last thing on {D(d)} is {Q(l1)}; it ends at {T(l1.Till)}.", $"{D(d)} 最后一件是{Q(l1)}，{T(l1.Till)} 结束。"));
                    }

                    if (Regex.IsMatch(q.Words, @"\b(?:first|last|final|earliest|latest)\b|最后|第一|最早|最晚|最迟|头一", Loose) && Set() is { Count: > 1 } set)
                    {
                        if (Regex.IsMatch(q.Words, @"\b(?:last|final|latest)\b|最后|最晚|最迟", Loose)) Add(kind, Say($"The last of them is {Q(set[^1])}, {When(set[^1])}.", $"最后一件是{Q(set[^1])}，{When(set[^1])}。"));
                        else Add(kind, Say($"The first of them is {Q(set[0])}, {When(set[0])}.", $"第一件是{Q(set[0])}，{When(set[0])}。"));
                    }

                    break;
                case "next" when q.Days.Count == 0 || !Regex.IsMatch(q.Words, @"\belse\b", Loose) || Regex.IsMatch(q.Words, @"\b(?:next|then|following|afterwards|after)\b", Loose):
                    if (one is not null && coming.FirstOrDefault(a => !Same(a, one) && a.From >= one.Till) is { } after) Add(kind, Say($"After {Q(one)} comes {Q(after)}: {When(after)}.", $"{Q(one)}之后是{Q(after)}：{When(after)}。"));
                    if (one is null && coming.Count > 0) Add(kind, Say($"The next one is {Q(coming[0])}: {When(coming[0])}.", $"接下来是{Q(coming[0])}：{When(coming[0])}。"));
                    break;
                case "count" when !Regex.IsMatch(q.Words, @"\bhow\s+(?:many|much)\s+(?:free\s+)?(?:hours?|time)\b|(?:多少|几)个?(?:小时|钟头)", Loose) && Range(true) is var (f9, t9):
                {
                    var its = coming.Where(a => a.Day.Date >= f9 && a.Day.Date <= t9 && !of.Any(o => Same(o, a))).ToList();
                    var (n1, n2) = (its.Count(a => !a.Task), its.Count(a => a.Task));
                    Add(kind, Say($"{SpanOf(f9, t9)}: {Count(n1, "entry", "entries")} and {Count(n2, "task", "tasks")} to hand in", $"{SpanOf(f9, t9)}：{n1} 个安排，{n2} 件要交的") + (its.Count is > 0 and <= 7 ? Say(": ", "：") + string.Join(Say(", ", "、"), its.Select(Q)) : string.Empty) + Say(".", "。"));
                    break;
                }

                case "until":
                    foreach (var u in of.Take(2)) Add(kind, Until(u));
                    if (of.Count == 0 && q.Told.Count == 1) Add(kind, Until(q.Told[0]));
                    break;
                case "hour" when days.Count > 0 || of.Count > 0:
                    foreach (var h in q.Hours.Take(2)) Add(kind, AtHour(days[0], h));
                    break;
                case "besides":
                    foreach (var d in days.Take(1)) if (of.Count > 0 || q.Told.Count > 0)
                    {
                        var known = of.Count > 0 ? of : q.Told;
                        var more = coming.Where(a => a.Day.Date == d && !known.Any(o => Same(o, a))).ToList();
                        var its = known.Where(o => o.Day.Date == d).ToList();
                        if (its.Count > 0) Add(kind, more.Count == 0 ? Say($"Apart from {List(its)} there is nothing on {D(d)}.", $"{D(d)} 除了{List(its)}没有别的了。") : Say($"Apart from {List(its)} there is also {List(more, true)} on {D(d)}.", $"{D(d)} 除了{List(its)}还有{List(more, true)}。"));
                    }

                    break;
                case "gone" when Range(true) is var (g1, g2):
                {
                    var (over, still) = (coming.Where(a => a.Day.Date >= g1 && a.Day.Date <= g2).ToList(), coming.Where(a => a.Day.Date > g2).ToList());
                    if (Regex.IsMatch(q.Words, @"\b(?:miss|skip|sick|ill)\b|耽误|错过|落下|病|发烧", Loose)) Add(kind, over.Count == 0 ? Say($"Nothing: {SpanOf(g1, g2)} is empty.", $"没有，{SpanOf(g1, g2)} 是空的。") : Say($"{SpanOf(g1, g2)}: {List(over, true, true)}.", $"{SpanOf(g1, g2)}：{List(over, true, true)}。"));
                    else
                    {
                        Add(kind, over.Count == 0 ? null : Say($"Over by the end of {D(g2)}: {List(over, true, true)}.", $"到 {D(g2)} 为止过去的：{List(over, true, true)}。"));
                        Add(kind, still.Count == 0 ? Say($"Nothing is left after {D(g2)}.", $"{D(g2)} 以后没有别的了。") : Say($"Still to come after {D(g2)}: {List(still.Take(6).ToList(), true, true)}.", $"{D(g2)} 以后还有：{List(still.Take(6).ToList(), true, true)}。"));
                    }

                    break;
                }

                case "long":
                    if (one is { Timed: true } l9 && l9.Till > l9.From) Add(kind, Say($"{Q(l9)} takes {L((int)(l9.Till - l9.From).TotalMinutes)} ({Hours(l9)}).", $"{Q(l9)}一共 {L((int)(l9.Till - l9.From).TotalMinutes)}（{Hours(l9)}）。"));
                    if (Regex.IsMatch(q.Words, @"\badd|total|altogether|together|gone|加起来|合起来|总共|一共", Loose) && Range(true) is var (s1, s2) && entries.Where(a => a.Timed && a.Day.Date >= s1 && a.Day.Date <= s2).ToList() is { Count: > 1 } sum)
                        Add(kind, Say($"{SpanOf(s1, s2)}: {L(sum.Sum(a => (int)(a.Till - a.From).TotalMinutes))} altogether: {string.Join(", ", sum.Select(a => $"{Q(a)} {L((int)(a.Till - a.From).TotalMinutes)}"))}.", $"{SpanOf(s1, s2)} 一共 {L(sum.Sum(a => (int)(a.Till - a.From).TotalMinutes))}：{string.Join("、", sum.Select(a => $"{Q(a)} {L((int)(a.Till - a.From).TotalMinutes)}"))}。"));
                    break;
                case "free":
                    foreach (var d in days.Take(2)) Add(kind, FreeOn(d, half) + HoursFree(d, half));
                    break;
                case "kind" when days.Count > 0 && Regex.Match(q.Words, @"\b(?<k>class|classes|lecture|lessons?|exams?|test|meetings?|shift|appointments?)\b|(?<k>课|考试|会(?!不|是|有|去)|班)", Loose) is { Success: true } noun:
                    var called = noun.Groups["k"].Value;
                    if (!coming.Any(a => days.Contains(a.Day.Date) && a.Name.Contains(called, StringComparison.OrdinalIgnoreCase)))
                        Add(kind, Say($"No {called} is in your calendar on {D(days[0])}", $"{D(days[0])}，日历里没有{called}") + (coming.Where(a => a.Day.Date == days[0]).ToList() is { Count: > 0 } there9 ? Say($"; that day there is {List(there9, true)}", $"；那天有{List(there9, true)}") : string.Empty) + Say(". It only knows what was put into it.", "。没记进来的它不知道。"));
                    break;
            }

        // what the older answers tell: when one of these is named, nothing changes
        var last = new List<Fact>();
        foreach (var o in of.Take(2)) last.Add(new Fact("when", Say($"{Q(o)} is {(o.Task ? string.Empty : "on ")}{When(o)}.", $"{Q(o)}是 {When(o)}。")));
        foreach (var d in days.Take(2)) last.Add(new Fact("list", coming.Where(a => a.Day.Date == d).ToList() is { Count: > 0 } on ? Say($"On {D(d)}: {List(on, true)}.", $"{D(d)}：{List(on, true)}。") : Say($"On {D(d)} nothing is in your calendar.", $"{D(d)}，日历里没有安排。")));
        if (days.Count == 0 && q.Span is { } sp) last.Add(new Fact("list", coming.Where(a => a.Day.Date >= sp.From && a.Day.Date <= sp.To).ToList() is { Count: > 0 } in9 ? Say($"{SpanOf(sp.From, sp.To)}: {List(in9.Take(8).ToList(), true)}.", $"{SpanOf(sp.From, sp.To)}：{List(in9.Take(8).ToList(), true)}。") : Say($"{SpanOf(sp.From, sp.To)}: nothing is in your calendar.", $"{SpanOf(sp.From, sp.To)}，日历里没有安排。")));
        return [.. facts.OrderBy(f => f.Clear ? 0 : 1).Take(12 - Math.Min(3, last.Count)), .. last.Where(l => facts.All(f => f.Text != l.Text)).Take(3)];

        // what the words ask for and nothing else: each of these answers the question by itself
        void Clearly()
        {
            var w = q.Words;
            var before = q.LengthsBefore ?? [];
            var needs = q.Lengths.Where(l => l is > 0 and < 720).ToList();
            bool Is(Regex r) => r.IsMatch(w);
            if (!Is(CAsks)) return;

            // "are my exam and the group meeting in the same week", 「考试和小组会是同一周吗」 (12-28)
            if (CSameSpan.Match(w) is { Success: true } span8 && of.Count == 2)
            {
                static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));
                var (a8, b8) = of[0].Day.Date <= of[1].Day.Date ? (of[0], of[1]) : (of[1], of[0]);
                var (byDay, byMonth) = (span8.Groups["w"].Value is "day" or "天", span8.Groups["w"].Value is "month" or "月" or "个月");
                var same8 = byDay ? a8.Day.Date == b8.Day.Date : byMonth ? (a8.Day.Year, a8.Day.Month) == (b8.Day.Year, b8.Day.Month) : Monday(a8.Day) == Monday(b8.Day);
                Add("same span", Say($"{(same8 ? "Yes" : "No")}: \"{a8.Name}\" is on {D(a8.Day)}, \"{b8.Name}\" on {D(b8.Day)}{(byDay || byMonth ? string.Empty : same8 ? ", in the same week" : ", in different weeks")}.",
                    $"{(same8 ? "是" : "不是")}：「{a8.Name}」在 {D(a8.Day)}，「{b8.Name}」在 {D(b8.Day)}{(byDay || byMonth ? string.Empty : same8 ? "，是同一周" : "，不是同一周")}。"));
                return;
            }

            // 「9号是星期几」, "what day is the 9th" (12-28)
            if (CWeekdayAsked.IsMatch(w) && of.Count == 0 && q.Days is [var its7]) { Add("weekday", Say($"{its7.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)} is a {its7.DayOfWeek}.", $"{its7.Month}月{its7.Day}日是星期{"日一二三四五六"[(int)its7.DayOfWeek]}。")); return; }
            // "whats the last thing i have before the exam", 「考试前最后一件事是什么」
            if (q.Named && CLastBefore.IsMatch(w) && of.Where(o => o.Timed).Take(2).ToList() is [var goal7])
            {
                var last7 = entries.Where(e => e.Timed && e.From < goal7.From && e.Till > now && e.Name != goal7.Name).OrderBy(e => e.From).LastOrDefault();
                var due7 = tasks.Where(t => t.Day.Date <= goal7.Day.Date && t.Day.Date >= now.Date && (last7 is null || t.Day.Date >= last7.Day.Date)).OrderBy(t => t.Day).LastOrDefault();
                Add("last before", last7 is null && due7 is null ? Say($"Nothing is on before {Q(goal7)} ({D(goal7.Day)}).", $"{Q(goal7)}（{D(goal7.Day)}）之前没有别的安排。")
                    : last7 is null ? Say($"Before {Q(goal7)} only {Q(due7!)} is left, due {D(due7!.Day)}.", $"{Q(goal7)}之前只剩{Q(due7!)}，{D(due7!.Day)} 截止。")
                    : Say($"The last thing before {Q(goal7)} is {Q(last7)}: {D(last7.Day)}, {T(last7.From)}–{T(last7.Till)}.{(due7 is null ? string.Empty : $" {Q(due7)} is due {D(due7.Day)}.")}", $"{Q(goal7)}之前最后一件是{Q(last7)}：{D(last7.Day)} {T(last7.From)}–{T(last7.Till)}。{(due7 is null ? string.Empty : $"要交的还有{Q(due7)}，{D(due7.Day)} 截止。")}"));
                return;
            }

            // "the last thing i have before new years"
            if (!q.Named && of.Count == 0 && CLastBefore.IsMatch(w) && q.Days is [var until7] && until7.Date > now.Date)
            {
                var last8 = entries.Where(e => e.Timed && e.Day.Date < until7.Date && e.Till > now).OrderBy(e => e.From).LastOrDefault();
                Add("last before", last8 is null ? Say($"Nothing is on before {D(until7)}.", $"{D(until7)} 之前没有别的安排。") : Say($"The last thing before {D(until7)} is {Q(last8)}: {D(last8.Day)}, {T(last8.From)}–{T(last8.Till)}.", $"{D(until7)} 之前最后一件是{Q(last8)}：{D(last8.Day)} {T(last8.From)}–{T(last8.Till)}。"));
                return;
            }

            // 「考试是九点对吧」, "exam is at 9 right": yes, or the hour it has
            if (q.Named && of.Where(o => o.Timed).Take(2).ToList() is [var at7] && of.All(o => !o.Task) && q.Hours is [var said7] && needs.Count == 0 && q.Days.All(d => d.Date == at7.Day.Date) && CRightAt.IsMatch(w) && !CLonger.IsMatch(w) && !Is(CReach) && !Is(COverBy) && !Is(CArrive))
            {
                var ends7 = R(@"\b(?:ends?|finish(?:es)?|over|done|until|till)\b|结束|完|散|下课").IsMatch(w);
                var its8 = ends7 ? at7.Till : at7.From;
                bool Same(TimeOnly h) => h.Minute == its8.Minute && h.Hour % 12 == its8.Hour % 12;
                Add("right", Same(said7) ? Say($"Yes: {Q(at7)} {(ends7 ? "ends" : "starts")} at {T(its8)} on {D(at7.Day)}.", $"对，{Q(at7)}{D(at7.Day)} {T(its8)} {(ends7 ? "结束" : "开始")}。")
                    : Say($"No: {Q(at7)} {(ends7 ? "ends" : "starts")} at {T(its8)} on {D(at7.Day)}.", $"不是，{Q(at7)}{D(at7.Day)} {T(its8)} {(ends7 ? "结束" : "开始")}。"));
                return;
            }

            // "i have a dentist appointment on monday right", 「周一我要看牙对吧」: yes, with its hours, or the day it has (12-28)
            if (q.Named && of is [var on8] && q.Hours.Count == 0 && q.Days is [var day8] && needs.Count == 0 && CRightAt.IsMatch(w) && CIHave.IsMatch(w) && !CLonger.IsMatch(w))
            {
                var line8 = on8.Timed ? Say($"{D(on8.Day)}, {T(on8.From)}–{T(on8.Till)} {on8.Name}", $"{D(on8.Day)} {T(on8.From)}–{T(on8.Till)} {on8.Name}") : on8.Task ? Say($"{D(on8.Day)}, due: {on8.Name}", $"{D(on8.Day)} 截止 {on8.Name}") : Say($"{D(on8.Day)}, all day: {on8.Name}", $"{D(on8.Day)} 全天 {on8.Name}");
                Add("right", day8.Date == on8.Day.Date ? Say($"Yes: {line8}.", $"对，{line8}。") : Say($"No. The calendar has: {line8}.", $"不对，日历里是：{line8}。"));
                return;
            }

            // "i have to leave at 5, is the thesis meeting over by then", 「车中午12点到，去看房会不会晚」: the end or the beginning of the thing against the hour that was said
            if (q.Named && of.Count(o => o.Timed) == 1 && of.First(o => o.Timed) is var by9 && q.Hours.Count == 1 && needs.Count == 0 && !Is(CRuns) && !Said(by9) && (Is(COverBy) || Is(CArrive)))
            {
                var ends9 = Is(COverBy) && !Is(CArrive);
                if (q.Days is [var other9] && other9.Date != by9.Day.Date) { Add("by", Say($"{Q(by9)} is not on {D(other9)}: it is {When(by9)}.", $"{Q(by9)}不在 {D(other9)}，是 {When(by9)}。")); return; }
                var near9 = ends9 ? by9.Till : by9.From;
                var said9 = by9.Day.Date + q.Hours[0].ToTimeSpan();
                if (q.Hours[0].Hour is > 0 and <= 12 && !Is(R(@"\b(?:0\d|1\d):[0-5]\d\b|\d\s*[ap]\.?m\b|上午|早上|下午|晚上|中午|凌晨|\bin\s+the\s+(?:morning|afternoon|evening)\b|\bnoon\b")) && said9.AddHours(said9.Hour < 12 ? 12 : -12) is var turned9 && turned9.Date == by9.Day.Date && Math.Abs((turned9 - near9).TotalMinutes) < Math.Abs((said9 - near9).TotalMinutes)) said9 = turned9;
                var apart9 = L((int)Math.Abs((said9 - near9).TotalMinutes));
                if (ends9) Add("by", said9 == by9.Till ? Say($"Just then: {Q(by9)} ends at {T(by9.Till)} on {D(by9.Day)}.", $"刚好：{Q(by9)}{D(by9.Day)} {T(by9.Till)} 结束。")
                    : said9 > by9.Till ? Say($"Yes: {Q(by9)} ends at {T(by9.Till)} on {D(by9.Day)}, {apart9} before {T(said9)}.", $"结束了：{Q(by9)}{D(by9.Day)} {T(by9.Till)} 结束，比 {T(said9)} 早 {apart9}。")
                    : Say($"No: {Q(by9)} runs until {T(by9.Till)} on {D(by9.Day)}, {apart9} after {T(said9)}.", $"还没有：{Q(by9)}{D(by9.Day)} {T(by9.Till)} 才结束，比 {T(said9)} 晚 {apart9}。"));
                else Add("by", said9 > by9.From ? Say($"Too late: {Q(by9)} starts at {T(by9.From)} on {D(by9.Day)}, and {T(said9)} is {apart9} after that.", $"会晚：{Q(by9)}{D(by9.Day)} {T(by9.From)} 开始，{T(said9)} 已经晚了 {apart9}。")
                    : said9 == by9.From ? Say($"Just at the start: {Q(by9)} begins at {T(by9.From)} on {D(by9.Day)}.", $"刚好踩点：{Q(by9)}{D(by9.Day)} {T(by9.From)} 开始。")
                    : Say($"From {T(said9)} it is {apart9} until {Q(by9)} starts at {T(by9.From)} on {D(by9.Day)}. How long the way takes is not in your calendar.", $"{T(said9)} 到{Q(by9)}{D(by9.Day)} {T(by9.From)} 开始，还有 {apart9}。路上要多久，日历里没有写。"));
                return;
            }

            // "physio is 40 min away, will i make it if lunch runs to 3.30"
            if (Is(CLonger) && Is(CReach) && needs.Count > 0 && way && (of.Count >= 2 ? of : q.Told).Where(o => o.Timed).OrderBy(o => o.From).ToList() is [var first9, var next9] && first9.Day.Date == next9.Day.Date
                && (q.Hours.Select(h => first9.Day.Date + h.ToTimeSpan()).FirstOrDefault(h => h > first9.From) is { Year: > 1 } end9 || (end9 = needs.Count > 1 ? first9.Till.AddMinutes(needs[1]) : default).Year > 1))
            {
                var there = end9.AddMinutes(needs[0]);
                var left = (int)(next9.From - there).TotalMinutes;
                Add("reach", left >= 0 ? Say($"Yes: {Q(first9)} until {T(end9)} and {L(needs[0])} of way make {T(there)}; {Q(next9)} starts at {T(next9.From)}{(left == 0 ? ", just in time" : $", {L(left)} later")}.", $"来得及：{Q(first9)}到 {T(end9)}，路上 {L(needs[0])}，{T(there)} 到；{Q(next9)} {T(next9.From)} 开始{(left == 0 ? "，刚好" : $"，还早 {L(left)}")}。")
                    : Say($"No: {Q(first9)} until {T(end9)} and {L(needs[0])} of way make {T(there)}; {Q(next9)} starts at {T(next9.From)}, you would be {L(-left)} late.", $"来不及：{Q(first9)}到 {T(end9)}，路上 {L(needs[0])}，{T(there)} 才到；{Q(next9)} {T(next9.From)} 开始，会晚 {L(-left)}。"));
                return;
            }

            // "if lunch runs to 3.30", 「会要是拖一小时，六点的饭还赶得上不」
            if (Is(CLonger) && one is { Timed: true } it && (length > 0 && !way || q.Hours.Any(h => it.Day.Date + h.ToTimeSpan() > it.From) && !way)) { Add("longer", Longer(it, length, w)); if (facts.Count > 0) return; }
            // 「十二点半的饭局还来得及吗」, behind "what if it runs an hour late"
            if (Is(CReach) && q.Hours.Count > 0 && needs.Count == 0 && before.Count > 0 && CLonger.IsMatch(q.Before) && one is { Timed: true } its1) { Add("longer", Longer(its1, before[0], q.Before)); if (facts.Count > 0) return; }
            // "if i need 8h and leave at 9.20, when do i have to be asleep"
            if (Is(CSleep) && q.Hours.Count > 0 && needs.FirstOrDefault(l => l >= 240) is > 0 and var rest)
            {
                var up = now.Date.AddDays(1) + q.Hours[0].ToTimeSpan();
                Add("sleep", Say($"{L(rest)} before {T(up)} is {T(up.AddMinutes(-rest))}: be asleep by then.", $"{T(up)} 往前 {L(rest)}是 {T(up.AddMinutes(-rest))}，最晚那时要睡着。"));
                return;
            }

            // "can i stay in bed till like 11", behind "monday anything at all"
            if (Is(CLeave) && of.Count == 0 && q.Days is [var bed] && q.Hours.Count > 0 && needs.Count == 0)
            {
                var (till, first) = (bed.Date + q.Hours[0].ToTimeSpan(), entries.FirstOrDefault(e => e.Timed && e.Day.Date == bed.Date));
                Add("lie in", first is null ? Say($"Yes: nothing is on that day, {D(bed)}.", $"可以，{D(bed)} 整天没有安排。") : first.From > till ? Say($"Yes: the first thing on {D(bed)} is {Q(first)} at {T(first.From)}, {L((int)(first.From - till).TotalMinutes)} later.", $"可以，{D(bed)} 第一件是 {T(first.From)} 的{Q(first)}，离 {T(till)} 还有 {L((int)(first.From - till).TotalMinutes)}。") : Say($"No: {Q(first)} starts at {T(first.From)} on {D(bed)}.", $"不行，{D(bed)} {T(first.From)} 就有{Q(first)}。"));
                return;
            }

            // 「那两点半出门够了吧」: how long it is until then; the way itself stands nowhere
            if (Is(CSetsOut) && needs.Count == 0 && q.Hours is [var at9] && ofDay is { Timed: true } goes8 && goes8.Day.Date + at9.ToTimeSpan() is var out8 && out8 < goes8.From && (goes8.From - out8).TotalHours < 8)
            {
                Add("leave", Say($"Leaving at {T(out8)}, you have {L((int)(goes8.From - out8).TotalMinutes)} until {Q(goes8)} starts at {T(goes8.From)}. How long the way takes is not in the calendar.", $"{T(out8)} 出门，离{Q(goes8)} {T(goes8.From)} 开始还有 {L((int)(goes8.From - out8).TotalMinutes)}。路上要多久，日历里没有写，你自己看够不够。"));
                return;
            }

            if (Is(CLeave) && ofDay is { Timed: true } goes && (needs.Count > 0 || q.Ready > 0 || q.LengthsBefore is [> 0 and <= 300] && Way.IsMatch(q.Before) || q.Hours.Count > 0 && (Is(CSleep) || Is(R(@"\bbed\b|\bup\b|起"))))) { Leave(goes); if (facts.Count > 0) return; }
            if (Is(CBeside) && of.Count <= 1 && Is(CWhat) && (one ?? (q.Told.Count > 0 ? q.Told[0] : null)) is { } beside && beside.Day != DateTime.MaxValue.Date)
            {
                var (bef, aft) = (Is(R(@"\bbefore\b|前")), Is(R(@"\bafter\b|后|第二天")));
                var text = string.Join(" ", new[] { bef ? OnDay(beside.Day.AddDays(-1), Say($"the day before {Q(beside)}", $"{Q(beside)}前一天")) : null, aft ? OnDay(beside.Day.AddDays(1), Say($"the day after {Q(beside)}", $"{Q(beside)}后一天")) : null }.OfType<string>());
                if (!(bef && aft && !Is(R(@"\bor\b|\band\b|前后")))) Add("beside", text);
                if (facts.Count > 0) return;
            }

            // two days, or the whole stretch
            if (q.Days.Count == 2 && Is(CTwo) && Is(CWhich)) { Add("light", Lighter(q.Days[0], q.Days[1])); return; }
            if ((Is(CMost) || Is(CLeast)) && !Is(R(@"\burgent|急|难|important|重要"))) { Add("extreme", Extreme(Is(CMost))); if (facts.Count > 0) return; }
            if (q.Days.Count == 1 && q.Span is null && (Is(CLieIn) || CLieIn.IsMatch(q.Before) && !q.Named)) { Add("lie in", LieInOn(q.Days[0])); return; }
            if (Is(CLieIn) && (Is(CWhichDay) || Is(R(@"\bwhen\b|什么时候|啥时候")))) { Add("lie in", LieIn()); if (facts.Count > 0) return; }
            if (Is(CPick) && (q.Before.Length > 0 && (CFreeDay.IsMatch(q.Before) || CWhichDay.IsMatch(q.Before)))) { Add("choose", Choose()); if (facts.Count > 0) return; }
            if (Is(CWhichDay) && Is(CFreeDay) && needs.Count == 0 && of.Count == 0) { Add("free days", FreeDays(w)); if (facts.Count > 0) return; }

            // 「够我复习三轮不」, behind "how long until the exam"
            if (CRounds.Match(w) is { Success: true } r9 && needs.Count == 0 && (one ?? (q.Told.Count == 1 ? q.Told[0] : null)) is { } goal && goal.Day != DateTime.MaxValue.Date && (goal.Day.Date - now.Date).Days is > 0 and var all9
                && (r9.Groups["n"].Value.ToLowerInvariant() switch { "一" => 1, "二" or "两" or "two" => 2, "三" or "three" => 3, "四" or "four" => 4, "五" or "five" => 5, "六" => 6, var x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0 }) is > 0 and var n9)
            {
                var each = all9 / n9;
                Add("rounds", each == 0 ? Say($"{Days(TimeSpan.FromDays(all9))} until {Q(goal)}: less than a day for each round.", $"离{Q(goal)}还有 {all9} 天，一轮不到一天。") : Say($"{Days(TimeSpan.FromDays(all9))} until {Q(goal)} ({When(goal)}): that is {(all9 % n9 == 0 ? string.Empty : "a little over ")}{Days(TimeSpan.FromDays(each))} for each of {n9} rounds.", $"离{Q(goal)}还有 {all9} 天（{When(goal)}），{n9} 轮的话每轮 {each} 天{(all9 % n9 == 0 ? string.Empty : "多一点")}。"));
                return;
            }

            // "enough to fix up my cv", behind "i got two hours before the movie?"
            if (Is(CEnough) && needs.Count == 0 && q.Hours.Count == 0 && q.Told is [{ Timed: true } soon] && soon.From > now && (soon.From - now).TotalHours < 24)
            {
                var due = of.FirstOrDefault(o => o.Task && o.Day != DateTime.MaxValue.Date);
                Add("soon", Say($"Until {Q(soon)} at {T(soon.From)} there are {L((int)(soon.From - now).TotalMinutes)}. How long it takes only you can say{(due is null ? string.Empty : $"; {Q(due)} is due {D(due.Day)}")}.", $"离{Q(soon)}（{T(soon.From)}）还有 {L((int)(soon.From - now).TotalMinutes)}。要做多久得你自己估{(due is null ? string.Empty : $"；{Q(due)}{D(due.Day)} 截止")}。"));
                return;
            }

            // two things, or one and an hour, with the time that is needed
            if (Is(CReach) || Is(CPair) || Is(CAfter) && needs.Count > 0 || Is(CCanBefore) && of.Count == 1 && of[0].Task && q.Told.Any(t => t.Timed))
            {
                var two = of.Count >= 2 ? (of[0], of[1]) : of.Count == 1 && q.Told.FirstOrDefault(t => !Same(t, of[0])) is { } other && (Is(CPair) || Is(CCanBefore) || needs.Count > 0 || Is(CReach) && q.Hours.Count == 0) ? (of[0], other) : of.Count == 0 && q.Told.Count == 2 ? (q.Told[0], q.Told[1]) : ((Thing A, Thing B)?)null;
                if (q.Hours.Count > 0 && needs.Count > 0 && (one ?? (q.Told.Count > 0 ? q.Told[0] : null)) is { Timed: true } from1 && !Said(from1)) { Add("reach", Reach(from1, needs)); if (facts.Count > 0) return; }
                if (q.Hours.Count == 0 && needs.Count == 0 && before.Count > 0 && Is(R(@"\bearliest\b|最早")) && one is { Timed: true } from2) { Add("reach", Reach(from2, [.. before])); if (facts.Count > 0) return; }
                if (two is var (a, b) && a is not null && (Is(CPair) || needs.Count > 0 || Is(CCanBefore) || a.Task || b.Task || a.Day.Date != b.Day.Date)) { Add("pair", Pair(a, b)); return; }
            }

            // back on that day, and what comes then
            if (q.Days.Count + (q.Span is null ? 0 : 1) > 0 && Is(R(@"\b(?:back|return\w*|home|coming)\b|赶回|回来|回学校|回校|回去")) && Is(CReach) && (one ?? coming.FirstOrDefault(c => c.Day.Date >= Range().To)) is { } waits && waits.Day.Date >= Range().To)
            {
                var on = q.Days.Count > 0 ? q.Days[^1] : q.Span!.Value.To;
                var apart = (waits.Day.Date - on.Date).Days;
                Add("back", apart == 0 ? Say($"{Q(waits)} is on that very day, {When(waits)}: you would have to be there before {(waits.Timed ? T(waits.From) : "it")}.", $"{Q(waits)}就在那天：{When(waits)}，{(waits.Timed ? $"要在 {T(waits.From)} 以前赶到" : "当天就要交")}。")
                    : Say($"Yes: back on {D(on)}, and {Q(waits)} is {(apart == 1 ? "the day after" : Days(TimeSpan.FromDays(apart)) + " later")}, {When(waits)}.", $"来得及：{D(on)} 回来，{Q(waits)}是{(apart == 1 ? "第二天" : $" {apart} 天以后")}，{When(waits)}。"));
                return;
            }

            // 「这周有冲突吗」 asks whether two things are at the same time: that is told elsewhere
            if (q.Span is var (s1, s2) && (s2 - s1).Days >= 1 && Is(CMiss) && !(Is(R(@"\b(?:clash\w*|conflict\w*)\b|撞|冲突")) && !Is(CAway)) && !q.Named || q.Days.Count == 1 && Is(CMiss) && Is(CAway) && !q.Named) { Add("miss", Missed()); return; }
            if (Is(CHandIn) && (q.Span is not null || q.Days.Count == 1 || one is { Task: false } && Is(R(@"\b(?:by|before)\b|前"))))
            {
                var by = q.Span?.To ?? (q.Days.Count == 1 ? q.Days[0] : one!.Day.Date);
                var (until9, later9) = (tasks.Where(t => t.Day.Date <= by).ToList(), tasks.Where(t => t.Day.Date > by).ToList());
                Add("handed in", until9.Count == 0 && later9.Count == 0 ? Say("No open task has a deadline.", "没有带截止日期的任务。") : (until9.Count > 0 ? Say($"Due by {D(by)}: {List(until9, true, true)}.", $"{D(by)} 以前截止的：{List(until9, true, true)}。") : Say($"Nothing is due by {D(by)}.", $"{D(by)} 以前没有要交的。")) + (later9.Count > 0 ? Say($" Due later: {List(later9, true, true)}.", $"之后才截止的：{List(later9, true, true)}。") : Say(" Nothing is due after that.", "之后没有要交的了。")));
                return;
            }

            if (Is(CDueOf) && !q.Named && q.Told.Count > 1)
            {
                var due = q.Told.Where(t => t.Task && t.Day != DateTime.MaxValue.Date).ToList();
                Add("due", due.Count == 0 ? Say("None of them has a deadline.", "都没有截止日期。") : Say($"Yes: {string.Join(", ", due.Select(t => $"{Q(t)} is due {D(t.Day)}"))}.", $"有：{string.Join("、", due.Select(t => $"{Q(t)}{D(t.Day)} 截止"))}。"));
                return;
            }

            // "and still on my plate?", behind "what will be done and gone by wednesday night"
            if (Is(CStill) && CGone.IsMatch(q.Before) && !Is(CGone) && q.Days.Count == 1) { Gone(true); if (facts.Count > 0) return; }
            if (Is(CGone) && q.Days.Count == 1) { Gone(); if (facts.Count > 0) return; }
            if (of.Concat(of.Count == 0 && q.Told is [{ Task: true } told1] ? [told1] : []).FirstOrDefault(o => o.Task && o.Day != DateTime.MaxValue.Date) is { } task9 && (Is(CLate) && (q.Days.Count is 1 or 2 || DaysLate(w) > 0) || q.Leaned && q.Days.Count > 0 && !Is(CSqueeze) && Is(R(@"\b(?:can|could|should)\s+i\b|能|可以|行"))) && needs.Count == 0)
            {
                var on = q.Days.Count > 0 ? q.Days : [task9.Day.Date.AddDays(DaysLate(w))];
                if (on.Any(d => d >= now.Date)) { Add("late", Late(task9, on)); return; }
            }

            // "except for the exam january is empty right" asks of no weekends (12-28)
            if (Is(CNoWeekend) && Is(CWeekendSaid) && (q.Named && of.Count == 1 && q.Told is [var upTo] && !Same(upTo, of[0]) ? upTo : one ?? (q.Told.Count == 1 ? q.Told[0] : null)) is { } u9 && u9.Day.Date > now.Date && u9.Day != DateTime.MaxValue.Date) { Add("until", Without(u9)); return; }
            // "how many hours am i free on monday after the dentist", 「周日一共空几个小时」
            if (needs.Count == 0 && q.Days.Count is 1 or 2 && Is(CHoursFree) && !(q.Of.Count == 0 && Is(R(@"\b(?:after|before)\b|以后|之后|之前|完"))))
            {
                foreach (var d in q.Days) Add("free", FreeOn(d, half) + HoursFree(d, half));
                if (facts.Count > 0) return;
            }

            if (Is(CSum) && Is(CHours)) { Add("sum", Sum()); if (facts.Count > 0) return; }
            if (Is(CCount) && needs.Count == 0 && !Is(R(@"没[弄做交写完]")) && (q.Span is not null || q.Days.Count > 0 || of.Count == 1)) { Add("count", Counted()); if (facts.Count > 0) return; }

            // "whats that leave me on tuesday afternoon", 「那周末还剩多少空」, "so whats my morning like now"
            var on1 = q.Days.Count is 1 or 2 ? q.Days : q.Span is var (p1, p2) && (p2 - p1).Days <= 2 ? [.. Between(p1, p2)] : [];
            if (needs.Count == 0 && on1.Count > 0 && (Is(CLeft) && !Is(R(@"until|before|离|距")) || Is(CFromWhen) && q.Hours.Count == 0 || q.Leaned && half is not null && q.Hours.Count == 0 && !q.Named && Is(CFree) && !Is(R(@"几点|\bwhat\s+time\b|\bwhen\b")) || Is(CHalfLike) && half is not null || on1 is [var again7] && again7 == now.Date.AddDays(7) && half is not null && !q.Named && !q.Leaned && q.Hours.Count == 0)) { Add("free", string.Join(" ", on1.Select(d => FreeOn(d, half) + HoursFree(d, half)))); return; }
            if (needs.Count == 0 && q.Days.Count == 1 && q.Hours.Count == 0 && (Is(CSuits) && !Is(CWhichDay) || Is(CSqueeze))) { Add("fit", FitOn(q.Days[0], 0, half)); return; }

            // a slot for something that takes as long as was said, or that is due
            var ask = Is(CSlot) || Is(CGoes);
            var slot = needs.Count > 0 && !way ? needs[0] : needs.Count == 0 && before.Count > 0 && Is(CGoes) && CSlot.IsMatch(q.Before) && !Way.IsMatch(q.Before) ? before.FirstOrDefault(l => l < 720) : 0;
            if (slot > 0 && ask && !Is(CReach) || slot == 0 && Is(CWhen) && !Is(CLeave) && !Is(CEnds) && (of.Any(o => o.Task) || q.Days.Count > 0 || q.Span is not null || half is not null))
            {
                var (since, to) = Range();
                // "find me an hour before thursday": the days up to it
                if (slot > 0 && q.Days is [var limit9] && Is(CBeforeDay)) (since, to) = (now.Date, limit9.Date > now.Date ? limit9.Date.AddDays(-1) : limit9.Date);
                if ((to - since).Days <= 0) Add("fit", FitOn(since, slot, half)); else Add("fit", FitIn(since, to, slot, half));
                return;
            }

            if (Is(CElse) && Is(CThatDay) && (of.Count > 0 ? of : q.Told) is [{ } known, ..] && known.Day != DateTime.MaxValue.Date) { Add("besides", Besides(known.Day.Date, of.Count > 0 ? of : [.. q.Told.Where(t => t.Day.Date == known.Day.Date)])); if (facts.Count > 0) return; }
            if (Is(CEdge) && !Is(CEnds) && !Is(CLeave) && Set() is { Count: > 0 } set)
            {
                if (of.Count == 1 && !of[0].Task && Is(CWhether) && set.Any(s => !s.Task)) set = [.. set.Where(s => !s.Task)];
                if (Is(R(@"安排|日程|\b(?:events?|entry|entries|appointments?|class(?:es)?)\b")) && set.Any(s => !s.Task)) set = [.. set.Where(s => !s.Task)];
                var edge = Is(CLast) ? set[^1] : set[0];
                // "the last thing next week" is a task that is due on Wednesday, or the meeting of the day before: both are told
                var withHour = edge.Task && of.Count == 0 ? (Is(CLast) ? set.LastOrDefault(s => !s.Task) : set.FirstOrDefault(s => !s.Task)) : null;
                var beside9 = withHour is null ? string.Empty : Is(CLast) ? Say($" The last one with an hour is {Q(withHour)}: {When(withHour)}.", $"有钟点的最后一件是{Q(withHour)}：{When(withHour)}。") : Say($" The first one with an hour is {Q(withHour)}: {When(withHour)}.", $"有钟点的最早一件是{Q(withHour)}：{When(withHour)}。");
                var asks = of.Count == 1 && Is(CWhether) ? of[0] : null;
                Add("edge", asks is null || !set.Any(s => Same(s, asks)) ? (Is(CLast) ? Say($"The last one is {Q(edge)}: {When(edge)}.", $"最后一件是{Q(edge)}：{When(edge)}。") : Say($"The first one is {Q(edge)}: {When(edge)}.", $"最早的是{Q(edge)}：{When(edge)}。")) + beside9
                    : Same(asks, edge) ? Say($"Yes, it is {Q(edge)}: {When(edge)}.", $"对，就是{Q(edge)}：{When(edge)}。") : Say($"No, that is {Q(edge)}: {When(edge)}.", $"不是，是{Q(edge)}：{When(edge)}。"));
                return;
            }

            if (Is(CEnds) && (one is { Timed: true } || days.Count == 1 && LastOn(days[0]) is not null))
            {
                var e = one is { Timed: true } named ? named : LastOn(days[0])!;
                Add("ends", (one is { Timed: true } ? Say($"{Q(e)} ends at {T(e.Till)} on {D(e.Day)}.", $"{Q(e)}{D(e.Day)} {T(e.Till)} 结束。") : Say($"The last thing on {D(e.Day)} is {Q(e)}; it ends at {T(e.Till)}.", $"{D(e.Day)} 最后一件是{Q(e)}，{T(e.Till)} 结束。")) + After(e) + (Is(R(@"\bbefore\b|sleep|drive|driving|睡|明早|第二天")) ? NextMorning(e) : string.Empty));
                return;
            }

            // an hour without a day, behind a thing on another day: "can i play at four then"
            if (q.Hours.Count == 1 && needs.Count == 0 && q.Leaned && q.Days is [var leaned9] && !q.Named && Is(CFree)) { Add("hour", AtHour(leaned9, q.Hours[0])); return; }
            if (q.Hours.Count == 1 && needs.Count == 0 && q.Days.Count == 0 && of.Count == 0 && q.Told.Select(t => t.Day.Date).Distinct().ToList() is [var on9] && on9 > now.Date && on9 != DateTime.MaxValue.Date && Is(CFree)) { Add("hour", AtHour(on9, q.Hours[0])); return; }
            if (Is(CAfter) && one is { Timed: true } after1 && q.Hours.Count == 0 && q.Lengths.Count == 0) Add("after", Say($"{Q(after1)} ends at {T(after1.Till)} on {D(after1.Day)}.", $"{Q(after1)}{D(after1.Day)} {T(after1.Till)} 结束。") + After(after1) + NextMorning(after1));
        }

        string NextMorning(Thing t) => FirstOn(t.Day.AddDays(1)) is { } morning && morning.From.Hour < 12 && LastOn(t.Day) is { } l2 && Same(l2, t) ? Say($" The next morning {Q(morning)} starts at {T(morning.From)}.", $" 第二天 {T(morning.From)} 有{Q(morning)}。") : string.Empty;

        string LieInOn(DateTime d)
        {
            var first = entries.FirstOrDefault(e => e.Timed && e.Day.Date == d.Date);
            return first is null ? Say($"Yes: nothing is on that day, {D(d)}.", $"可以，{D(d)} 整天没有安排。") : first.From.Hour >= 11 ? Say($"Yes: the first thing on {D(d)} is {Q(first)} at {T(first.From)}.", $"可以，{D(d)} 第一件是 {T(first.From)} 的{Q(first)}。") : Say($"No: {Q(first)} starts at {T(first.From)} on {D(d)}.", $"不行，{D(d)} {T(first.From)} 就有{Q(first)}。");
        }

        // the hour that was said is that of the thing itself
        bool Said(Thing t) => q.Hours.All(h => h == TimeOnly.FromDateTime(t.From) || h == TimeOnly.FromDateTime(t.Till));

        string Longer(Thing it, int by, string words)
        {
            var starts = Regex.IsMatch(words, @"\b(?:push\w*|moved?|starts?|later|delay\w*)\b|推迟|挪|改到|晚[^，,。]{0,8}开始", Loose) && !Regex.IsMatch(words, @"\bruns?\b|\bover\b|\blonger\b|拖|聊到|开到|结束", Loose);
            var hours = q.Hours.Select(h => it.Day.Date + h.ToTimeSpan()).Where(h => h > it.From).ToList();
            DateTime till = by > 0 ? it.Till.AddMinutes(by) : hours[0], from = starts && by > 0 ? it.From.AddMinutes(by) : it.From;
            var wish = by > 0 ? hours.FirstOrDefault(h => h != it.From && h != it.Till) : default;
            var hit = entries.FirstOrDefault(a => a.Timed && !Same(a, it) && a.Day.Date == it.Day.Date && a.From < till && a.Till > from && !(a.Till <= it.From));
            var then = entries.FirstOrDefault(a => a.Timed && !Same(a, it) && a.Day.Date == it.Day.Date && a.From >= till);
            return (starts && by > 0 ? Say($"{L(by)} later {Q(it)} would be {T(from)}–{T(till)}", $"晚 {L(by)}的话，{Q(it)}就是 {T(from)}–{T(till)}") : Say($"Then {Q(it)} would end at {T(till)} instead of {T(it.Till)}", $"那样{Q(it)}就到 {T(till)} 结束，原来是 {T(it.Till)}"))
                + (wish.Year > 1 ? wish >= till ? wish == till ? Say($", just at {T(wish)}", $"，正好 {T(wish)}") : Say($", {L((int)(wish - till).TotalMinutes)} before {T(wish)}", $"，离 {T(wish)} 还有 {L((int)(wish - till).TotalMinutes)}") : Say($", {L((int)(till - wish).TotalMinutes)} after {T(wish)}: too late for that", $"，{T(wish)} 就赶不上了，差 {L((int)(till - wish).TotalMinutes)}") : string.Empty)
                + (hit is not null ? Say($"; that runs into {Q(hit)} ({T(hit.From)}–{T(hit.Till)}).", $"，会撞上{Q(hit)}（{T(hit.From)}–{T(hit.Till)}）。") : then is not null ? Say($"; {Q(then)} starts at {T(then.From)}, so {L((int)(then.From - till).TotalMinutes)} are left.", $"；{Q(then)} {T(then.From)} 才开始，中间还有 {L((int)(then.From - till).TotalMinutes)}。")
                    : wish.Year > 1 ? Say(".", "。") : Say("; nothing else that day is touched.", "，当天别的安排都不受影响。"));
        }

        string Reach(Thing from, IReadOnlyList<int> needs)
        {
            var sum = needs.Sum() + (Regex.IsMatch(q.Words, @"来回|each\s+way|there\s+and\s+back|往返", Loose) ? needs.Min() : 0);
            var there = from.Till.AddMinutes(sum);
            var by = q.Hours.Select(h => from.Day.Date + h.ToTimeSpan()).FirstOrDefault(h => h >= from.From && h != from.Till);
            var says = Say($"{Q(from)} ends at {T(from.Till)}; {L(sum)} later it is {T(there)}", $"{Q(from)} {T(from.Till)} 结束，再过 {L(sum)}是 {T(there)}");
            return by.Year <= 1 ? says + Say(".", "。") : there == by ? Say($"Just: {says}, and that is the hour itself.", $"刚好：{says}，正好踩点。") : there < by ? Say($"Yes: {says}, {L((int)(by - there).TotalMinutes)} before {T(by)}.", $"来得及：{says}，离 {T(by)} 还有 {L((int)(by - there).TotalMinutes)}。")
                : Say($"No: {says}, {L((int)(there - by).TotalMinutes)} after {T(by)}.", $"来不及：{says}，比 {T(by)} 晚 {L((int)(there - by).TotalMinutes)}。");
        }

        void Leave(Thing goes)
        {
            var ready = q.Ready;
            var road = q.Lengths.Where(l => l != ready || q.Lengths.Count(x => x == l) > 1).DefaultIfEmpty(0).First();
            if (road == 0 && q.LengthsBefore is [var road0] && Way.IsMatch(q.Before)) road = road0;
            if (road is > 0 and <= 300)
            {
                var (up, out9) = (goes.From.AddMinutes(-road - ready), goes.From.AddMinutes(-road));
                if (q.Hours.Select(h => goes.Day.Date + h.ToTimeSpan()).FirstOrDefault(h => h < goes.From) is { Year: > 1 } wakes)
                    Add("leave", wakes <= up ? Say($"Yes: {Q(goes)} starts at {T(goes.From)}, with {L(road)} of way you leave at {T(out9)}, {L((int)(out9 - wakes).TotalMinutes)} after {T(wakes)}.", $"可以：{Q(goes)} {T(goes.From)} 开始，路上 {L(road)}，{T(out9)} 出门，离 {T(wakes)} 还有 {L((int)(out9 - wakes).TotalMinutes)}。")
                        : Say($"No: {Q(goes)} starts at {T(goes.From)}, with {L(road)} of way you leave at {T(out9)}{(ready > 0 ? $" and get up at {T(up)}" : string.Empty)}.", $"不行：{Q(goes)} {T(goes.From)} 开始，路上 {L(road)}，{T(out9)} 就要出门{(ready > 0 ? $"，{T(up)} 要起" : string.Empty)}。"));
                else Add("leave", ready > 0 ? Say($"Get up at {T(up)} and leave at {T(out9)}: {Q(goes)} starts at {T(goes.From)} on {D(goes.Day)}, with {L(road)} of way and {L(ready)} to get ready.", $"{T(up)} 起，{T(out9)} 出门：{Q(goes)}{D(goes.Day)} {T(goes.From)} 开始，路上 {L(road)}，收拾 {L(ready)}。")
                    : Say($"Leave at {T(out9)}: {Q(goes)} starts at {T(goes.From)} on {D(goes.Day)}, with {L(road)} of way.", $"{T(out9)} 出门：{Q(goes)}{D(goes.Day)} {T(goes.From)} 开始，路上 {L(road)}。"));
            }
            else if (ready > 0) Add("leave", Say($"{L(ready)} before {Q(goes)} ({T(goes.From)} on {D(goes.Day)}) is {T(goes.From.AddMinutes(-ready))}, without the way there.", $"{Q(goes)}{D(goes.Day)} {T(goes.From)} 开始，往前 {L(ready)}是 {T(goes.From.AddMinutes(-ready))}，还没算路上的时间。"));
            else if (q.Hours.Select(h => goes.Day.Date + h.ToTimeSpan()).FirstOrDefault(h => h < goes.From && goes.From - h < TimeSpan.FromHours(12)) is { Year: > 1 } till9)
                Add("leave", Say($"{Q(goes)} starts at {T(goes.From)}, {L((int)(goes.From - till9).TotalMinutes)} after {T(till9)}. How long the way takes is not in your calendar.", $"{Q(goes)} {T(goes.From)} 开始，离 {T(till9)} 还有 {L((int)(goes.From - till9).TotalMinutes)}。路上要多久，日历里没有写。"));
        }

        string OnDay(DateTime d, string? called = null)
        {
            var on = entries.Where(a => a.Day.Date == d.Date).ToList();
            var name = called is null ? D(d) : Say($"{D(d)}, {called}", $"{called}（{D(d)}）");
            return (on.Count == 0 ? Say($"{name}: nothing in your calendar.", $"{name}没有安排，是空的。") : Say($"{name}: {List(on, true)}.", $"{name}有{List(on, true)}。")) + DueOn(d);
        }

        string? Extreme(bool most)
        {
            var (a, b) = Range(true) is var r && (r.To - r.From).Days >= 2 ? r : (now.Date, now.Date.AddDays(6));
            var rows = Between(a, b).Select(d => (Day: d, On: entries.Where(x => x.Day.Date == d).ToList(), Due: tasks.Where(x => x.Day.Date == d).ToList())).Select(x => (x.Day, All: x.On.Concat(x.Due).ToList(), x.On, Minutes: x.On.Sum(e => (int)(e.Till - e.From).TotalMinutes))).ToList();
            if (rows.All(x => x.All.Count == 0)) return Say($"{SpanOf(a, b)}: every day is empty.", $"{SpanOf(a, b)}，每天都是空的。");
            if (most)
            {
                var top = rows.OrderByDescending(x => x.On.Count).ThenByDescending(x => x.Minutes).ThenByDescending(x => x.All.Count).First();
                return q.Days.Count == 1 && q.Days[0].Date != top.Day ? Say($"No: from {SpanOf(a, b)} the busiest day is {D(top.Day)}: {List(top.All, true)}.", $"不是，{SpanOf(a, b)}里最忙的是 {D(top.Day)}：{List(top.All, true)}。")
                    : Say($"{(q.Days.Count == 1 ? "Yes: " : string.Empty)}{D(top.Day)} is the busiest day of {SpanOf(a, b)}: {List(top.All, true)}.", $"{(q.Days.Count == 1 ? "对，" : string.Empty)}{SpanOf(a, b)}里最忙的是 {D(top.Day)}：{List(top.All, true)}。");
            }

            var clear9 = rows.Where(x => x.All.Count == 0).Select(x => x.Day).ToList();
            var open9 = rows.Where(x => x.On.Count == 0 && x.All.Count > 0).ToList();
            if (clear9.Count > 0) return Say($"Nothing at all is on: {string.Join(", ", clear9.Select(D))}.", $"完全没有安排的是：{string.Join("、", clear9.Select(D))}。");
            if (open9.Count > 0) return Say($"No entry is on {D(open9[0].Day)}; only {List(open9[0].All)} is due.", $"{D(open9[0].Day)} 没有安排，只有{List(open9[0].All)}当天截止。");
            var low = rows.OrderBy(x => x.All.Count).ThenBy(x => x.Minutes).First();
            return Say($"{D(low.Day)} is the lightest day: {List(low.All, true)}.", $"{D(low.Day)} 最松：{List(low.All, true)}。");
        }

        (DateTime From, DateTime To) Wide() => Range(true) is var r && (r.To - r.From).Days >= 1 ? r : (now.Date.AddDays(1), now.Date.AddDays(7));

        string? LieIn()
        {
            var (a, b) = Wide();
            var ok = Between(a, b).Where(d => d > now.Date && !entries.Any(e => e.Timed && e.Day.Date == d && e.From.Hour < 12)).ToList();
            return ok.Count == 0 ? Say($"{SpanOf(a, b)}: every morning has something in it.", $"{SpanOf(a, b)}，每天上午都有安排。") : Say($"Mornings with nothing on: {string.Join(", ", ok.Select(D))}.", $"上午没有安排的是：{string.Join("、", ok.Select(D))}。");
        }

        string? FreeDays(string w9)
        {
            var (a, b) = Wide();
            // "which mornings am i free", 「我哪天上午没事」: that part of each day (12-28)
            var parts9 = new[] { (Of: CMorning9, Lo: 6, Hi: 12, En: "Mornings", Zh: "上午"), (Of: CAfternoon9, Lo: 12, Hi: 18, En: "Afternoons", Zh: "下午"), (Of: CEvening9, Lo: 18, Hi: 24, En: "Evenings", Zh: "晚上") }.Where(p => p.Of.IsMatch(w9)).ToList();
            if (parts9 is [var part9])
            {
                var ok9 = Between(a, b).Where(d => (d > now.Date || d == now.Date && now.Hour < part9.Hi - 3) && !entries.Any(e => e.Day.Date == d && (!e.Timed || e.From < d.AddHours(part9.Hi) && (e.Till > e.From ? e.Till : e.From.AddMinutes(1)) > d.AddHours(part9.Lo)))).ToList();
                return ok9.Count == 0 ? Say($"{SpanOf(a, b)}: there is something every {part9.En[..^1].ToLowerInvariant()}.", $"{SpanOf(a, b)}，每天{part9.Zh}都有安排。") : Say($"{part9.En} with nothing on: {string.Join(", ", ok9.Select(D))}.", $"{part9.Zh}没有安排的是：{string.Join("、", ok9.Select(D))}。");
            }

            var open = Between(a, b).Where(d => d >= now.Date && !entries.Any(e => e.Day.Date == d)).ToList();
            return open.Count == 0 ? Say($"{SpanOf(a, b)}: there is something on every day.", $"{SpanOf(a, b)}，每天都有安排。")
                : Say($"Days with nothing on: {string.Join(", ", open.Select(d => D(d) + (tasks.Any(t => t.Day.Date == d) ? $" (but {List(tasks.Where(t => t.Day.Date == d).ToList())} is due)" : string.Empty)))}.", $"整天没有安排的是：{string.Join("、", open.Select(d => D(d) + (tasks.Any(t => t.Day.Date == d) ? $"（当天{List(tasks.Where(t => t.Day.Date == d).ToList())}截止）" : string.Empty)))}。");
        }

        string? Choose()
        {
            var (a, b) = Wide();
            var open = Between(a, b).Where(d => d > now.Date && !entries.Any(e => e.Day.Date == d)).OrderBy(d => tasks.Any(t => t.Day.Date == d) ? 1 : 0).ThenBy(d => d).ToList();
            return open.Count == 0 ? null : Say($"Take {D(open[0])}: nothing is on{(tasks.Any(t => t.Day.Date == open[0]) ? string.Empty : " and nothing is due")} that day.", $"那就 {D(open[0])}：那天没有安排{(tasks.Any(t => t.Day.Date == open[0]) ? string.Empty : "，也没有到期的")}。");
        }

        string Missed()
        {
            var (a, b) = q.Span ?? (q.Days[0], q.Days[^1]);
            var in9 = coming.Where(c => c.Day.Date >= a && c.Day.Date <= b).ToList();
            var next = coming.FirstOrDefault(c => c.Day.Date > b);
            return in9.Count > 0 ? Say($"{SpanOf(a, b)} there {(in9.Count == 1 ? "is" : "are")} {List(in9, true, a != b)}.", $"{SpanOf(a, b)}有{List(in9, true, a != b)}。")
                : Say($"Nothing: {SpanOf(a, b)} is empty.", $"没有，{SpanOf(a, b)}是空的。") + (next is not null ? Say($" The next one after that is {Q(next)}: {When(next)}.", $" 再往后是{Q(next)}：{When(next)}。") : string.Empty);
        }

        void Gone(bool left = false)
        {
            var to = q.Days[0];
            var (over, still) = (coming.Where(a => a.Day.Date <= to).ToList(), coming.Where(a => a.Day.Date > to).ToList());
            if (left || Regex.IsMatch(q.Words, @"\b(?:left|remaining|remain|still|plate)\b|剩|还有|没弄|没做", Loose)) Add("gone", still.Count == 0 ? Say($"Nothing is left after {D(to)}.", $"{D(to)} 以后没有别的了。") : Say($"Still to come after {D(to)}: {List(still.Take(6).ToList(), true, true)}.", $"{D(to)} 以后还有：{List(still.Take(6).ToList(), true, true)}。"));
            else Add("gone", over.Count == 0 ? Say($"Nothing is on until {D(to)}.", $"到 {D(to)} 为止没有安排。") : Say($"Over by the end of {D(to)}: {List(over, true, true)}.", $"到 {D(to)} 为止就过去的有：{List(over, true, true)}。"));
        }

        string Late(Thing t, IReadOnlyList<DateTime> on)
        {
            var due = t.Day.Date;
            string One(DateTime d) => d.Date > due ? Say($"{D(d)} would be {Days(d.Date - due)} late", $"{D(d)} 就晚了 {(d.Date - due).Days} 天") : d.Date == due ? Say($"{D(d)} is the last day", $"{D(d)} 是最后一天") : Say($"{D(d)} is in time, {Days(due - d.Date)} before", $"{D(d)} 来得及，早 {(due - d.Date).Days} 天");
            return Say($"{Q(t)} is due {D(due)}: {string.Join("; ", on.Select(One))}.", $"{Q(t)}{D(due)} 截止：{string.Join("；", on.Select(One))}。");
        }

        string Without(Thing t)
        {
            var n = (t.Day.Date - now.Date).Days;
            var free = Between(now.Date.AddDays(1), t.Day.Date).Count(d => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
            var off = q.Days.Concat(of.Where(o => !Same(o, t)).Select(o => o.Day.Date)).Distinct().Where(d => d > now.Date && d <= t.Day.Date).ToList();
            if (off.Count > 0 && !Regex.IsMatch(q.Words, @"weekend|周末", Loose)) return Say($"{Days(TimeSpan.FromDays(n))} until {Q(t)} ({When(t)}); without {string.Join(" and ", off.Select(D))} it is {n - off.Count}.", $"离{Q(t)}还有 {n} 天（{When(t)}），去掉{string.Join("、", off.Select(D))}是 {n - off.Count} 天。");
            if (Regex.IsMatch(q.Words, @"how\s+many\s+(?:more\s+)?weekends|几个(?:周末|礼拜天|星期天)", Loose))
            {
                var ends = Between(now.Date.AddDays(1), t.Day.Date).Where(d => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday).GroupBy(d => d.DayOfWeek == DayOfWeek.Sunday ? d.AddDays(-1) : d).Select(g => string.Join("–", g.Select(d => zh ? $"{d.Month}月{d.Day}日" : d.ToString("d MMM", CultureInfo.InvariantCulture)))).ToList();
                return Say($"{ends.Count} {(ends.Count == 1 ? "weekend" : "weekends")} before {Q(t)} ({When(t)}){(ends.Count > 0 ? ": " + string.Join(", ", ends) : string.Empty)}.", $"{Q(t)}（{When(t)}）前有 {ends.Count} 个周末{(ends.Count > 0 ? "：" + string.Join("、", ends) : string.Empty)}。");
            }

            return Say($"{n - free} {(n - free == 1 ? "day" : "days")} without the weekends ({Days(TimeSpan.FromDays(n))} in all, {(free + 1) / 2} {(free <= 2 ? "weekend" : "weekends")} in between) until {Q(t)}: {When(t)}.", $"去掉周末还有 {n - free} 天（一共 {n} 天，中间有 {(free + 1) / 2} 个周末）：{Q(t)}{When(t)}。");
        }

        string? Sum()
        {
            var (a, b) = Range(true);
            var its = of.Count(o => o.Timed) >= 2 ? of.Where(o => o.Timed).ToList() : of.Count == 1 && q.Told is [{ Timed: true } t1] && !Same(t1, of[0]) ? [t1, of[0]] : entries.Where(e => e.Timed && e.Day.Date >= a && e.Day.Date <= b).ToList();
            if (its.Count < 2) return null;
            return Say($"{L(its.Sum(e => (int)(e.Till - e.From).TotalMinutes))} altogether: {string.Join(", ", its.Select(e => $"{Q(e)} {L((int)(e.Till - e.From).TotalMinutes)}"))}.", $"一共 {L(its.Sum(e => (int)(e.Till - e.From).TotalMinutes))}：{string.Join("、", its.Select(e => $"{Q(e)} {L((int)(e.Till - e.From).TotalMinutes)}"))}。");
        }

        string? Counted()
        {
            var (a, b) = Range(true);
            if (of.Count == 1 && q.Span is null && q.Days.Count == 0) { if (!Regex.IsMatch(q.Words, @"\b(?:before|until|till|by)\b|前", Loose)) return null; (a, b) = (now.Date, of[0].Day.Date); }
            var noun = Regex.Match(q.Words, @"\bhow\s+many\s+(?:more\s+|other\s+)?(?<k>class|lecture|lesson|exam|test|quiz|meeting|shift|task|deadline|assignment|appointment|event|entr)\w*|几[节堂](?<k>课)|几[个场件样项次](?:\p{L}{0,2})?(?<k>考试|任务|会|作业)", Loose) is { Success: true } m ? m.Groups["k"].Value.ToLowerInvariant() : string.Empty;
            var its = coming.Where(c => c.Day.Date >= a && c.Day.Date <= b && !of.Any(o => Same(o, c)) && noun switch
            {
                "" or "event" or "entr" => true, "appointment" => !c.Task, "task" or "deadline" or "assignment" or "任务" or "作业" => c.Task,
                "class" or "lecture" or "lesson" or "课" => Regex.IsMatch(c.Name, @"class|lecture|lesson|tutorial|lab\b|课", Loose), "exam" or "test" or "quiz" or "考试" => Regex.IsMatch(c.Name, @"exam|test|quiz|midterm|final|考|测", Loose), var k => c.Name.Contains(k, StringComparison.OrdinalIgnoreCase),
            }).ToList();
            var (n1, n2) = (its.Count(c => !c.Task), its.Count(c => c.Task));
            var head = its.Count == 0 ? Say("None", "没有") : n2 == 0 || n1 == 0 ? $"{its.Count}" + Say(string.Empty, " 个") : Say($"{Count(n1, "entry", "entries")} and {Count(n2, "task", "tasks")} to hand in", $"{n1} 个安排，{n2} 件要交的");
            return Say($"{SpanOf(a, b)}: {head}", $"{SpanOf(a, b)}：{head}") + (its.Count is > 0 and <= 8 ? Say(": ", "：") + List(its, true, a != b) : string.Empty) + Say(".", "。");
        }

        static bool InHalf(Thing a, string part) => part switch { "m" => a.From.Hour < 12, "d" => a.From.Hour < 18, "a" => a.From.Hour < 18 && a.Till.Hour >= 12, _ => a.Till.Hour >= 18 || a.Till.Date > a.From.Date };

        string? Besides(DateTime d, IReadOnlyList<Thing> known)
        {
            var more = coming.Where(a => a.Day.Date == d && !known.Any(o => Same(o, a))).ToList();
            // 「那天晚上还有别的事没」: of that half only
            if (half is not null && Regex.IsMatch(q.Words, @"晚上|上午|早上|下午|中午|\b(?:morning|afternoon|evening|night)\b", Loose))
            {
                var there = more.Where(a => a.Timed && InHalf(a, half)).ToList();
                return there.Count == 0 ? Say($"Apart from {List(known)} there is nothing in the {PartName(half)} of {D(d)}.", $"{D(d)} {PartName(half)}除了{List(known)}没有别的了。") : Say($"Apart from {List(known)} there is also {List(there, true)} in the {PartName(half)} of {D(d)}.", $"{D(d)} {PartName(half)}除了{List(known)}还有{List(there, true)}。");
            }

            return more.Count == 0 ? Say($"Apart from {List(known)} there is nothing on {D(d)}.", $"{D(d)} 除了{List(known)}没有别的了。") : Say($"Apart from {List(known)} there is also {List(more, true)} on {D(d)}.", $"{D(d)} 除了{List(known)}还有{List(more, true)}。");
        }

        string Say(string en, string cn) => zh ? cn : en;
        string Q(Thing t) => zh ? $"「{t.Name}」" : $"\"{t.Name}\"";
        string D(DateTime d) => zh ? $"{d.Month}月{d.Day}日 周{"日一二三四五六"[(int)d.DayOfWeek]}" : d.ToString("ddd d MMM", CultureInfo.InvariantCulture);
        static string T(DateTime t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
        string L(int minutes)
        {
            minutes = Math.Abs(minutes);
            var (h, m) = (minutes / 60, minutes % 60);
            return zh ? (h > 0 ? $"{h} 小时" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 || h == 0 ? $"{m} 分钟" : string.Empty)
                : (h > 0 ? h == 1 ? "1 hour" : $"{h} hours" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 || h == 0 ? m == 1 ? "1 minute" : $"{m} minutes" : string.Empty);
        }

        string Days(TimeSpan t) => zh ? $"{t.Days} 天" : t.Days == 1 ? "1 day" : $"{t.Days} days";
        static string Count(int n, string of1, string many) => n == 0 ? "no " + many : n == 1 ? "1 " + of1 : $"{n} {many}";
        string Hours(Thing t) => !t.Timed ? Say("all day", "全天") : t.Till > t.From ? $"{T(t.From)}–{T(t.Till)}" : T(t.From);
        string When(Thing t) => t.Task ? Say("due " + D(t.Day), D(t.Day) + " 截止") : D(t.Day) + Say(", ", " ") + Hours(t);
        string SpanOf(DateTime a, DateTime b) => a.Date == b.Date ? D(a) : zh ? $"{D(a)}到{D(b)}" : $"{D(a)} to {D(b)}";
        string List(IReadOnlyList<Thing> its, bool hours = false, bool day = false) => day && its.Count == 1 ? $"{Q(its[0])} {(zh ? "（" : "(")}{When(its[0])}{(zh ? "）" : ")")}".Replace("」 （", "」（", StringComparison.Ordinal) : string.Join(Say(", ", "、"), its.Select(t => Q(t) + (!hours ? string.Empty : t.Task ? Say($" (due{(its.Select(i => i.Day.Date).Distinct().Count() > 1 ? " " + D(t.Day) : string.Empty)})", $"（{(its.Select(i => i.Day.Date).Distinct().Count() > 1 ? D(t.Day) + " " : string.Empty)}截止）") : $" {(its.Select(i => i.Day.Date).Distinct().Count() > 1 ? D(t.Day) + " " : string.Empty)}{Hours(t)}")));
        static bool Same(Thing a, Thing b) => a.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase) && a.Day.Date == b.Day.Date && a.Start == b.Start;
        Thing? FirstOn(DateTime d) => entries.FirstOrDefault(a => a.Timed && a.Day.Date == d.Date);
        Thing? LastOn(DateTime d) => entries.Where(a => a.Timed && a.Day.Date == d.Date).MaxBy(a => a.Till);
        static IEnumerable<DateTime> Between(DateTime a, DateTime b) => Enumerable.Range(0, Math.Max(1, (b.Date - a.Date).Days + 1)).Select(i => a.Date.AddDays(i));

        // the two that are held against each other: those that were named; else the one spoken of and what else is on its day
        IEnumerable<(Thing A, Thing B)> Pairs()
        {
            if (of.Count >= 2) { yield return (of[0], of[1]); if (of.Count > 2) { yield return (of[1], of[2]); yield return (of[0], of[2]); } yield break; }
            if (of.Count == 1)
            {
                foreach (var t in q.Told.Where(t => !Same(t, of[0])).Take(2)) yield return (of[0], t);
                foreach (var t in entries.Where(a => a.Timed && a.Day.Date == of[0].Day.Date && !Same(a, of[0]) && !q.Told.Any(x => Same(x, a))).Take(2)) yield return (of[0], t);
                yield break;
            }

            if (q.Told.Count == 2) { yield return (q.Told[0], q.Told[1]); yield break; }
            if (days.Count == 1 && entries.Where(a => a.Timed && a.Day.Date == days[0]).ToList() is { Count: 2 } two) yield return (two[0], two[1]);
        }

        string? Pair(Thing a, Thing b)
        {
            var (first, then) = a.From <= b.From ? (a, b) : (b, a);
            if (a.Task || b.Task || a.Day.Date != b.Day.Date)
            {
                var apart = then.Day.Date - first.Day.Date;
                if (a.Task && b.Task) return apart.Days == 0 ? Say($"{Q(a)} and {Q(b)} are both due on {D(a.Day)}.", $"{Q(a)}和{Q(b)}都是 {D(a.Day)} 截止。") : Say($"{Q(first)} is due first: {D(first.Day)}; {Q(then)} {Days(apart)} later: {D(then.Day)}.", $"{Q(first)}更急，{D(first.Day)} 截止；{Q(then)}晚 {Days(apart)}：{D(then.Day)} 截止。");
                if (apart.Days == 0)
                {
                    var (due9, timed9) = a.Task ? (a, b) : (b, a);
                    var free9 = Gaps(timed9.Day, null).Where(g => g.To <= timed9.From && (g.To - g.From).TotalMinutes >= 30).Select(g => $"{T(g.From)}–{T(g.To)}").ToList();
                    return Say($"Both are on {D(timed9.Day)}: {Q(due9)} is due that day, {Q(timed9)} is {Hours(timed9)}", $"都是 {D(timed9.Day)}：{Q(due9)}当天截止，{Q(timed9)} {Hours(timed9)}") + (free9.Count > 0 ? Say($"; before it you are free {string.Join(" and ", free9)}.", $"；在那之前 {string.Join("、", free9)} 有空。") : Say(".", "。"));
                }
                var hours9 = then.Timed && first.Timed && (then.From - first.Till).TotalHours is > 0 and < 24 and var h ? Say($" ({L((int)(h * 60))} from the end of the one to the start of the other)", $"（一个结束到另一个开始隔 {L((int)(h * 60))}）") : string.Empty;
                return Say($"{Q(a)} is {(a == first ? "before" : "after")} {Q(b)}, {Days(apart)} {(a == first ? "earlier" : "later")}: {When(a)}; {Q(b)} is {When(b)}{hours9}.", $"{Q(a)}在{Q(b)}{(a == first ? "之前，早" : "之后，晚")} {Days(apart)}：{When(a)}；{Q(b)}是 {When(b)}{hours9}。");
            }

            // "will I make it if lunch runs to 3.30": the end that was said takes the place of the one in the calendar
            var over = first.Till;
            var said = q.Hours.Select(h => first.Day.Date + h.ToTimeSpan()).FirstOrDefault(h => h > first.From && h <= then.From.AddHours(2) && Regex.IsMatch(q.Words, @"\b(?:runs?|goes|lasts?|till|until|ends?|over)\b|聊到|开到|拖到|吃到|打到|结束", Loose));
            if (said.Year > 1) over = said;
            var gap = (int)(then.From - over).TotalMinutes;
            if (gap < 0) return Say($"{Q(first)} ({T(first.From)}–{T(over)}) and {Q(then)} ({Hours(then)}) are at the same time on {D(a.Day)}.", $"{Q(first)}（{T(first.From)}–{T(over)}）和{Q(then)}（{Hours(then)}）在 {D(a.Day)} 撞在一起。");
            var needs = q.Lengths.Where(l => l < 720).ToList();
            var both = Regex.IsMatch(q.Words, @"来回|each\s+way|there\s+and\s+back|往返", Loose) && needs.Count > 0;
            var sum = needs.Sum() + (both ? needs.Min() : 0);
            var tail = gap == 0 ? Say(", so there is no time between them", "，中间没有空") : needs.Count > 0 && way ? gap >= sum ? Say($", so {L(gap)} lie between them; with {L(sum)} of way {L(gap - sum)} are left", $"，中间有 {L(gap)}；路上 {L(sum)}，还剩 {L(gap - sum)}") : Say($", so only {L(gap)} lie between them; with {L(sum)} of way you are {L(sum - gap)} late", $"，中间只有 {L(gap)}；路上要 {L(sum)}，会晚 {L(sum - gap)}")
                : needs.Count > 0 ? gap >= sum ? Say($", so {L(gap)} lie between them: {L(sum)} fit", $"，中间有 {L(gap)}，放得下 {L(sum)}") : Say($", so only {L(gap)} lie between them: {L(sum)} do not fit", $"，中间只有 {L(gap)}，放不下 {L(sum)}") : Say($", so {L(gap)} lie between them", $"，中间有 {L(gap)}");
            return Say($"{Q(a)} is {(a == first ? "before" : "after")} {Q(b)} on the same day ({D(a.Day)}): {Q(first)} ends at {T(over)}, {Q(then)} starts at {T(then.From)}{tail}.", $"{Q(a)}在{Q(b)}{(a == first ? "之前" : "之后")}，同一天（{D(a.Day)}）：{Q(first)} {T(over)} 结束，{Q(then)} {T(then.From)} 开始{tail}。");
        }

        string After(Thing t) => entries.FirstOrDefault(a => a.Timed && !Same(a, t) && a.Day.Date == t.Day.Date && a.From >= t.Till) is { } then ? Say($" After that comes {Q(then)} at {T(then.From)}.", $" 之后还有{Q(then)}，{T(then.From)}。") : Say(" Nothing else is on after that.", " 之后当天没有别的安排。") + (Regex.IsMatch(q.Words, @"\b(?:after|next)\b|之后|以后|后面|接下来|完了", Loose) && !Regex.IsMatch(q.Words, @"\bthat\s+day\b|当天|那天", Loose) && NextMorning(t).Length == 0 && entries.FirstOrDefault(a => a.From > t.Till) is { } next ? Say($" The next one is {Q(next)}: {When(next)}.", $"再往后是{Q(next)}：{When(next)}。") : string.Empty);

        // the parts of a day between 8:00 and 22:00 in which nothing is on; today from now on
        List<(DateTime From, DateTime To)> Gaps(DateTime d, string? part)
        {
            var (from, to) = part switch { "m" => (d.Date.AddHours(8), d.Date.AddHours(12)), "d" => (d.Date.AddHours(8), d.Date.AddHours(18)), "a" => (d.Date.AddHours(12), d.Date.AddHours(18)), "e" => (d.Date.AddHours(18), d.Date.AddHours(23)), _ => (d.Date.AddHours(8), d.Date.AddHours(22)) };
            if (d.Date == now.Date && now > from) from = now.AddMinutes((30 - now.Minute % 30) % 30).AddSeconds(-now.Second);
            var gaps = new List<(DateTime, DateTime)>();
            foreach (var a in entries.Where(a => a.Timed && a.Day.Date == d.Date).OrderBy(a => a.From))
            {
                if (a.Till <= from || a.From >= to) continue;
                if (a.From > from) gaps.Add((from, a.From));
                if (a.Till > from) from = a.Till;
            }

            if (from < to) gaps.Add((from, to));
            return gaps;
        }

        string DueOn(DateTime d) => tasks.Where(t => t.Day.Date == d.Date).ToList() is { Count: > 0 } due ? Say($" Due that day: {List(due)}.", $" 那天要交：{List(due)}。") : string.Empty;
        string PartName(string? part) => part switch { "m" => Say("morning", "上午"), "d" => Say("daytime", "白天"), "a" => Say("afternoon", "下午"), "e" => Say("evening", "晚上"), _ => Say("day", "整天") };

        string FreeOn(DateTime d, string? part)
        {
            var on = entries.Where(a => a.Timed && a.Day.Date == d.Date && (part switch { "m" => a.From.Hour < 12, "d" => a.From.Hour < 18, "a" => a.From.Hour < 18 && a.Till > d.Date.AddHours(12), "e" => a.Till > d.Date.AddHours(18), _ => true })).ToList();
            if (on.Count == 0) return (part is null ? Say($"{D(d)} is free the whole day.", $"{D(d)} 整天都空。") : Say($"The {PartName(part)} of {D(d)} is free.", $"{D(d)} {PartName(part)}是空的。")) + (part is null ? DueOn(d) : string.Empty);
            var gaps = Gaps(d, part).Where(g => (g.To - g.From).TotalMinutes >= 20).ToList();
            string Gap((DateTime From, DateTime To) g) => g.From <= d.Date.AddHours(8) ? Say($"before {T(g.To)}", $"{T(g.To)} 以前") : g.To >= d.Date.AddHours(22) ? Say($"from {T(g.From)} on", $"{T(g.From)} 以后") : Say($"{T(g.From)}–{T(g.To)}", $"{T(g.From)}–{T(g.To)}");
            return Say($"{(CWhole.IsMatch(q.Words) ? "Not all of it: on" : "On")} {D(d)} there is {List(on, true)}; free {string.Join(" and ", gaps.Select(Gap))}.", $"{D(d)} 有{List(on, true)}；空的是 {string.Join("、", gaps.Select(Gap))}。") + (part is null ? DueOn(d) : string.Empty);
        }

        // "how many hours free after work": counted, from the end of what is named on that day
        string HoursFree(DateTime d, string? part)
        {
            if (!Regex.IsMatch(q.Words, @"\bhow\s+(?:many|much)\s+(?:free\s+)?(?:hours?|time)\b|多少(?:个)?(?:小时|钟头|时间)|几个?(?:小时|钟头|钟)|多久", Loose)) return string.Empty;
            var after = q.Of.Where(o => o.Timed && o.Day.Date == d.Date).Select(o => o.Till).DefaultIfEmpty(d.Date).Max();
            var minutes = Gaps(d, part).Select(g => (From: g.From > after ? g.From : after, g.To)).Where(g => g.To > g.From).Sum(g => (int)(g.To - g.From).TotalMinutes);
            var until = part is "e" ? 23 : 22;
            return minutes < 1 ? string.Empty : after > d.Date ? Say($" That is {L(minutes)} after {T(after)}, counted until {until}:00.", $" {T(after)} 以后到 {until}:00 一共空 {L(minutes)}。") : Say($" That is {L(minutes)} in all, counted from 8:00 to {until}:00.", $" 从 8:00 到 {until}:00 一共空 {L(minutes)}。");
        }

        // a time of the day at which such a thing is usually done
        static DateTime Example((DateTime From, DateTime To) g, int minutes)
        {
            foreach (var at in new[] { 14, 10, 15, 19, 9, 16, 20 }) if (g.From.Date.AddHours(at) is var s && s >= g.From && s.AddMinutes(minutes) <= g.To) return s;
            return g.From.AddMinutes((30 - g.From.Minute % 30) % 30) is var r && r.AddMinutes(minutes) <= g.To ? r : g.From;
        }

        string FitOn(DateTime d, int minutes, string? part)
        {
            var want = minutes > 0 ? minutes : 60;
            var gaps = Gaps(d, part);
            var room = gaps.Where(g => (g.To - g.From).TotalMinutes >= want).ToList();
            if (room.Count == 0) return gaps.Count == 0 ? Say($"There is no time left on {D(d)}{(part is null ? string.Empty : " in the " + PartName(part))}.", $"{D(d)}{(part is null ? string.Empty : " " + PartName(part))}没有空了。")
                : gaps.MaxBy(g => g.To - g.From) is var most ? Say($"{L(want)} in one piece do not fit on {D(d)}{(part is null ? string.Empty : " in the " + PartName(part))}: the longest free time is {T(most.From)}–{T(most.To)}.", $"{D(d)}{(part is null ? string.Empty : " " + PartName(part))}放不下连续 {L(want)}，最长的空档是 {T(most.From)}–{T(most.To)}。") : string.Empty;
            // the time behind what is on that day before the time in front of it
            var best = room.OrderByDescending(g => g.To - g.From).First();
            var ex = Example(best, want);
            return Say($"{(CWhether.IsMatch(q.Words) ? "Yes, on" : "On")} {D(d)} you are free {string.Join(" and ", room.Select(g => $"{T(g.From)}–{T(g.To)}"))}", $"{D(d)} 有空：{string.Join("、", room.Select(g => $"{T(g.From)}–{T(g.To)}"))}") + (minutes > 0 ? Say($"; {L(minutes)} fit, for example {T(ex)}–{T(ex.AddMinutes(minutes))}.", $"；{L(minutes)}放得下，比如 {T(ex)}–{T(ex.AddMinutes(minutes))}。") : Say($", for example at {T(ex)}.", $"，比如 {T(ex)}。")) + DueOn(d);
        }

        string FitIn(DateTime since, DateTime to, int minutes, string? part)
        {
            var want = minutes > 0 ? minutes : part is null ? 120 : 60;
            var open = Between(since, to).Select(d => (Day: d, Room: Gaps(d, part).Where(g => (g.To - g.From).TotalMinutes >= want).ToList())).Where(d => d.Room.Count > 0).ToList();
            var due = of.FirstOrDefault(o => o.Task && o.Day.Date == to.Date);
            var until = due is not null ? Say($"{Q(due)} is due {D(due.Day)}. ", $"{Q(due)}{D(due.Day)} 截止。") : string.Empty;
            if (open.Count == 0) return until + Say($"{L(want)} in one piece are free on none of the days {SpanOf(since, to)}.", $"{SpanOf(since, to)}，没有哪天有连续 {L(want)}的空。");
            string Room((DateTime Day, List<(DateTime From, DateTime To)> Room) o) => D(o.Day) + (part is not null && o.Room is [var all] && all.From.Hour <= (part == "m" ? 8 : part == "a" ? 12 : 18) && all.To.Hour is 12 or 18 or 23 ? string.Empty : " " + string.Join(Say(" and ", "和"), o.Room.Take(2).Select(g => $"{T(g.From)}–{T(g.To)}")));
            return until + (minutes > 0 ? Say($"{L(minutes)} in one piece fit on: ", $"连续 {L(minutes)}放得下的有：") : part is not null ? Say($"Free {PartName(part)}s: ", $"空着的{PartName(part)}：") : Say("Free time: ", "空的时间：")) + string.Join(Say("; ", "；"), open.Take(5).Select(Room)) + Say(".", "。");
        }

        string Lighter(DateTime a, DateTime b)
        {
            (int N, int Minutes, string Text) Of1(DateTime d)
            {
                var (e, t) = (entries.Where(x => x.Day.Date == d.Date).ToList(), tasks.Where(x => x.Day.Date == d.Date).ToList());
                var m = e.Sum(x => (int)(x.Till - x.From).TotalMinutes);
                return (e.Count + t.Count, m, e.Count + t.Count == 0 ? Say("nothing", "没有安排") : List([.. e, .. t], true));
            }

            var (x9, y9) = (Of1(a), Of1(b));
            var less = x9.N != y9.N ? x9.N < y9.N : x9.Minutes <= y9.Minutes;
            var (l, lt, m9, mt) = less ? (a, x9, b, y9) : (b, y9, a, x9);
            if (x9.N == y9.N && x9.Minutes == y9.Minutes) return Say($"Both are alike: {D(a)}: {x9.Text}; {D(b)}: {y9.Text}.", $"两天差不多：{D(a)}：{x9.Text}；{D(b)}：{y9.Text}。");
            return Say($"{D(l)} is the lighter day, {D(m9)} the busier one. {D(l)}: {lt.Text}; {D(m9)}: {mt.Text}.", $"{D(l)} 松一些，{D(m9)} 更忙。{D(l)}：{lt.Text}；{D(m9)}：{mt.Text}。");
        }

        string Until(Thing t)
        {
            var n = (t.Day.Date - now.Date).Days;
            if (n == 0) return t.Timed && t.From > now ? Say($"{Q(t)} starts in {L((int)(t.From - now).TotalMinutes)}, at {T(t.From)} today.", $"离{Q(t)}还有 {L((int)(t.From - now).TotalMinutes)}，今天 {T(t.From)} 开始。") : Say($"{Q(t)} is {(t.Task ? "due " : string.Empty)}today.", $"{Q(t)}就在今天。");
            var free = Between(now.Date.AddDays(1), t.Day.Date).Count(d => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
            return Say($"{(n == 1 ? "1 day is" : $"{n} days are")} left until {Q(t)} ({When(t)})", $"离{Q(t)}还有 {n} 天（{When(t)}）") + (n > 5 && free > 0 ? Say($"; without the weekends {n - free}", $"，去掉周末是 {n - free} 天，中间有 {(free + 1) / 2} 个周末") : string.Empty) + Say(".", "。");
        }

        string AtHour(DateTime d, TimeOnly h)
        {
            var at = d.Date + h.ToTimeSpan();
            var on = entries.Where(a => a.Timed && a.Day.Date == d.Date && a.From <= at && a.Till > at).ToList();
            var (was, then) = (entries.Where(a => a.Timed && a.Day.Date == d.Date && a.Till <= at).MaxBy(a => a.Till), entries.FirstOrDefault(a => a.Timed && a.Day.Date == d.Date && a.From > at));
            if (on.Count > 0) return Say($"At {T(at)} on {D(d)} {List(on, true)} is on.", $"{D(d)} {T(at)} 有{List(on, true)}。");
            return Say($"At {T(at)} on {D(d)} nothing is on", $"{D(d)} {T(at)} 没有安排") + (was is not null ? Say($"; {Q(was)} is over at {T(was.Till)}", $"；{Q(was)} {T(was.Till)} 就结束了") : string.Empty) + (then is not null ? Say($"; {Q(then)} starts at {T(then.From)}", $"；{Q(then)} {T(then.From)} 才开始") : string.Empty) + Say(".", "。");
        }

        // from when to when something is looked for: the days that were said, a span, up to the last day of a task that is named, or a week from now
        (DateTime From, DateTime To) Range(bool all = false)
        {
            if (q.Span is { } s) return (Later(s.From, now.Date), s.To);
            if (all && q.Days.Count == 1) return Regex.IsMatch(q.Words, @"\b(?:by|before|until|till|up\s+to)\b|之前|以前|到[^，,。]{0,8}(?:为止|晚上|的时候)|截止", Loose) ? (now.Date, q.Days[0]) : (q.Days[0], q.Days[0]);
            if (q.Days.Count == 1 && of.Any(o => o.Task && o.Day.Date == q.Days[0].Date) && q.Days[0].Date > now.Date) return (now.Date, q.Days[0]);
            if (q.Days.Count > 0) return (q.Days.Min(), q.Days.Max());
            if (of.FirstOrDefault(o => o.Task && o.Day.Date >= now.Date && o.Day != DateTime.MaxValue.Date) is { } due) return (now.Date, due.Day.Date);
            if (of.FirstOrDefault(o => !o.Task) is { } ev && Regex.IsMatch(q.Words, @"\b(?:before|by|until|till)\b|前", Loose)) return (now.Date, ev.Day.Date);
            if (days.Count == 1) return (days[0], days[0]);
            return (now.Date, now.Date.AddDays(6));
        }

        List<Thing> Set() => q.Told.Count > 1 ? [.. q.Told.OrderBy(t => t.From)] : q.Span is not null || q.Days.Count > 0 ? Range(true) is var (a, b) ? [.. coming.Where(c => c.Day.Date >= a && c.Day.Date <= b)] : [] : [];
        static DateTime Later(DateTime a, DateTime b) => a > b ? a : b;
    }

    /// <summary>「最忙」, "the busiest day".</summary>
    internal static bool MostSaid(string words) => CMost.IsMatch(words);

    /// <summary>The one of two days on which less (or more) is on.</summary>
    internal static DateTime Lighter(IReadOnlyList<Thing> all, DateTime a, DateTime b, bool less)
    {
        (int, int) Of1(DateTime d) => all.Where(x => x.Day.Date == d.Date).ToList() is var on ? (on.Count, on.Where(x => x.Timed).Sum(x => (int)(x.Till - x.From).TotalMinutes)) : (0, 0);
        return Of1(a).CompareTo(Of1(b)) <= 0 == less ? a.Date : b.Date;
    }

    private static readonly Regex Way = R(@"\b(?:away|way|takes?|travel|drive|walk|bus|commute|across|to\s+(?:get\s+)?(?:there|work|home|school|campus)|get\s+there)\b|路上|过去|走|车程|开车|坐车|来回|往返|回家|赶过去|通勤");

    private static string? HalfOf(string s) => Regex.IsMatch(s, @"白天|\bday\s?time\b|\bduring\s+the\s+day\b", Loose) ? "d" : Regex.IsMatch(s, @"\b(?:evenings?|nights?|tonight)\b|晚", Loose) && !Regex.IsMatch(s, @"晚[一两二三四五半\d点]|太晚|能晚|更晚|最晚|晚于|晚[^上]{0,3}(?:小时|分钟|天)", Loose) ? "e" : Regex.IsMatch(s, @"\bmornings?\b|上午|早上|[明今]早", Loose) ? "m" : Regex.IsMatch(s, @"\bafternoons?\b|下午", Loose) ? "a" : null;

    /// <summary>「晚两天还」, "a day late".</summary>
    private static int DaysLate(string s) => Regex.Match(s, @"晚\s*(?<n>[一两二三四五\d])\s*天|\b(?<n>a|one|two|three|\d)\s+days?\s+late", Loose) is { Success: true } m ? m.Groups["n"].Value.ToLowerInvariant() switch { "一" or "a" or "one" => 1, "两" or "二" or "two" => 2, "三" or "three" => 3, "四" => 4, "五" => 5, var w => int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0 } : 0;
}
