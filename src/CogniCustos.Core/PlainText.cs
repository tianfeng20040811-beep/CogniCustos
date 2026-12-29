using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-27, after the sixth pack: a small model hears a wished message rightly ("Write a message to Hana: I left my calculator in your bag, ask you to bring it on Tuesday.") and spoils it when it
/// writes it ("on Friday", 「U 盘我刚才还给你了」). What was heard is the message: the program puts a greeting before it and a thank-you behind it, turns "ask you to" into a question, "her" into
/// "you", and changes it by the plain wishes (shorter, more polite, one sentence more, this for that). Anything else is left to the model.
/// </summary>
internal static class PlainText
{
    /// <summary>A message as it stands: for whom, how stiff, and what it says, sentence by sentence.</summary>
    /// <param name="To">Empty: a notice, an announcement, a line for a slide; nobody is greeted.</param>
    /// <param name="Extra">Politer than polite: it was polite already and is wished more so.</param>
    /// <param name="Easy">The way one writes to a friend.</param>
    internal sealed record Letter(string To, bool Formal, bool Chinese, IReadOnlyList<string> Says, bool Warm = false, string Mark = "", bool Bare = false, bool Asks = false, bool Extra = false, bool Easy = false, string Tail = "");

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private const string KindEn = @"(?:messages?|texts?|notes?|emails?|e-mails?|mails?|sms|lines?|sentences?|repl(?:y|ies)|responses?|complaints?|letters?|cards?|notices?|announcements?|signs?)";
    private const string KindZh = "请假信|请假条|请假邮件|请假消息|消息|短信|信息|讯息|微信|话|邮件|信|留言条|留言|通知|便条|字条|纸条|回复|告示";
    private const string ManyZh = "(?:一)?(?:条|段|封|句|两句|几句|个|份|张|则)?";

    private static readonly Regex
        NewEn = new($@"^\W*(?:write|send|draft)\s+(?:an?\s+|the\s+|one\s+|some\s+)?(?<a>(?:(?:short|quick|polite|friendly|formal|casual|nice|simple|small|kind|little|brief)(?:,)?\s+)*){KindEn}\s+(?:to|for)\s+(?<to>[^:]{{1,60}}?)\s*(?::\s*(?<c>\S[^\n]{{2,400}})|\s+(?<c>(?:asking|saying|telling|letting)\s+[^\n]{{3,300}}))$", Loose),
        NewOpenEn = new($@"^\W*(?:write|send|draft)\s+(?:an?\s+|the\s+|one\s+|some\s+)?(?<a>(?:(?:short|quick|polite|friendly|formal|casual|nice|simple|small|kind|little|brief)(?:,)?\s+)*)(?<k>{KindEn})\s*(?::\s*(?<c>\S[^\n]{{2,400}})|\s+(?<c>(?:asking|saying)\s+[^\n]{{3,300}}))$", Loose),
        ThanksEn = new($@"^\W*(?:write|send|draft)\s+(?:an?\s+|the\s+|some\s+)?(?:(?:short|quick|warm|nice|small|little|kind|polite)(?:,)?\s+)*thank(?:s|[\s-]+you)[\s-]+{KindEn}\s+(?:to|for)\s+(?<to>[^:]{{1,60}}?)(?:\s*:\s*(?<c>[^\n]{{3,200}})|\s+(?<w>for|because|as)\s+(?<c>[^\n]{{3,200}}))?$", Loose),
        NewZh = new($@"^\W*(?:帮我)?(?:给(?<to>[^：:，,]{{1,20}}?)(?:写|发|回){ManyZh}(?<k>{KindZh})?|(?:写|发|回){ManyZh}给(?<to>[^：:，,]{{1,20}}?)的(?<k>{KindZh})|(?:写|发|回){ManyZh}(?<k>{KindZh})?(?:给|发给|发到|发在|贴在|贴到|放在|挂在)(?<to>[^：:，,]{{1,20}}?))(?<tone>[，,][^：:，,]{{2,16}})?\s*[：:]\s*(?<c>\S[^\n]{{1,300}})$", Loose),
        ChangeEn = new(@"^\W*change\s+(?:the|my)\s+(?:[^:]{1,80}?)\s*:\s*(?<w>\S[^\n]{1,300})$", Loose),
        ChangeZh = new($@"^\W*(?:再)?(?:改一下|修改|改|把)(?<of>[^：:]{{0,30}}?)(?:(?:再)?(?:改得?|写得?|说得?|讲得?|弄得?)(?<w>[^：:成]{{1,80}})|[：:]\s*(?<w>\S[^\n]{{1,300}}))$", Loose),
        // 「把给小鱼的消息改成：十分钟后到。」, 「把给教练的消息里的10分钟改成15分钟。」, 「把给队友的消息加一句：记得带护踝。」, 「把给义工的消息里写上地点艺术中心。」
        WholeZh = new($@"^\W*把(?:给|回)[^：:]{{1,20}}?的(?:那)?(?:条|段|封|句)?(?:{KindZh})(?:改成|换成|改为)[：:]\s*(?<c>\S[^\n]{{1,200}})$", Loose),
        InsideZh = new($@"^\W*把(?:给|回)[^：:]{{1,20}}?的(?:那)?(?:条|段|封|句)?(?:{KindZh})(?:里|中)?(?:面)?(?<w>(?:的.{{1,40}}(?:改成|换成|改为).{{1,60}}|(?:加|补|写|添)(?:上|一句|一下)?.{{1,120}}))$", Loose),
        Official = new(@"\b(?:dr|prof(?:essor)?|mr|mrs|ms|madam|sir|lecturer|teacher|tutor|supervisor|advis[oe]r|professor|dean|office|manager|boss|landlord|landlady|company|committee|council|clinic|doctor|coach|department|library|housing|bank|embassy|faculty|university|school|registry|warden|head|registrar|organi[sz]ers?|hr)\b\.?|老师|教授|导师|讲师|主任|院长|经理|老板|店长|房东|教练|主管|办公室|公司|医生|前辈|学长|学姐|客服|负责人|图书馆|学校|银行|辅导员|宿管|医院|诊所|教务|顾客|客人|客户|家长|健身房|餐厅|酒店|旅馆|前台|中心|部门|物业|快递|超市|书店|打印店|咖啡店", Loose),
        Offices = new(@"\b(?:office|company|committee|council|clinic|department|library|housing|bank|embassy|faculty|university|school|registry|hr|organi[sz]ers?|landlord\s+association|customer\s+service|support)\b", Loose),
        Many = new(@"\b(?:groupmates?|group|team(?:mates?)?|class(?:mates)?|everyone|everybody|all|flatmates|roommates|housemates|members|club|chat|cast|crew|friends|guys|students|tutees|neighbou?rs|volunteers|players|parents|colleagues|guests|committee\s+members|squad|band|choir)\b|组员|小组|全组|群|大家|队(?!长)|同学们|室友们|成员|义工|团(?!长)|全班|班上|志愿者|^(?:我们|咱们)?(?:项目)?组里(?:的?人)?$|^班里$", Loose),
        // the last word tells who it is: "my night class lecturer" is one
        OnlyOne = new(@"\b(?:lecturer|teacher|tutor|supervisor|advis[oe]r|professor|prof|leader|head|coach|captain|organi[sz]er|manager|boss|rep|owner|mate|buddy|partner|friend|mum|mom|dad|mother|father|sister|brother|cousin|aunt(?:ie|y)?|uncle|classmate|roommate|flatmate|housemate|groupmate|teammate|neighbou?r|landlord|landlady|president|secretary|treasurer|conductor|director|editor|driver|warden|host|parent|student|ta)\s*$|(?:长|(?<!的)人|老师|教练|妈妈|爸爸|阿姨|叔叔|同学|朋友|室友|导师|经理)$", Loose),
        Things = new(@"\b(?:slides?|poster|fridge|door|windscreen|windshield|website|web\s*page|report|programme|program|app|picture|photo|notice\s*board|noticeboard|wall|sign|menu|shop\s+window|story|status|page|flyer)\b|海报|冰箱|门上|幻灯片|报告|网页|公告栏|朋友圈", Loose),
        Peer = new(@"室友|同学|同事|朋友|邻居|师妹|师弟|组员|队友|\b(?:room|flat|house|class|group|team)mates?\b|\bfriends?\b", Loose),
        Tone = new(@"^(?:语气|口气)?(?:再|更|稍微|尽量|要|写得|说得|讲得|写|说)*(?:委婉|客气|礼貌|正式|有礼貌|诚恳|直接|简短|简单|短|随意|随便|自然|温柔|轻松|软|和气|婉转|平实|平淡|普通|朴素)(?:一?点儿?|一些|些)?(?:的)?$|^(?:语气|口气)?(?:写得?|说得?|讲得?)?(?:别|不要|不用)(?:那么|这么|太|过于)?(?:冲|凶|硬|随便|正式|严肃|生硬|肉麻|啰嗦|客气|官方|急|长)(?:了)?$"
            + @"|^(?:(?:please\s+)?(?:make|keep)\s+it\s+|be\s+|sound\s+)?(?:but\s+)?(?:a\s+(?:bit|little)\s+)?(?:more\s+|less\s+|not\s+(?:too|so)\s+)?(?:polite(?:ly)?|formal(?:ly)?|nice(?:ly)?|friendly|short|brief|casual(?:ly)?|direct(?:ly)?|gentle|gently|kind(?:ly)?|angry|harsh|rude|pushy|stiff|bossy|strict|cold|long|soft|simple|cringe|soppy|cheesy|cheesier|dramatic|plain|serious)(?:er)?(?:\s+(?:please|pls|tone))?$", Loose),
        Softer = new(@"(?:别|不要)(?:那么|这么|太|过于)?(?:冲|凶|硬|急)|软|和气|婉转|\bnot\s+(?:too|so)\s+(?:angry|harsh|rude|pushy|cold)\b|\bless\s+(?:angry|harsh|rude|pushy|bossy|strict)\b|\b(?:soft(?:er)?|gentle|gentler)\b", Loose),
        Stiffer = new(@"正式|客气|礼貌|委婉|诚恳|\b(?:polite|politer|politely|formal|formally|respectful|professional|nicer|nicely)\b", Loose),
        Looser = new(@"(?<!(?:别|不要|不用|不能|别太|不要太|不能太|别那么|不要那么|别这么|不要这么|别过于))(?:随意|随便)|自然|轻松|(?:别|不要|不用)(?:那么|这么|太|过于)?(?:正式|客气|官方|严肃|生硬|肉麻)|不那么正式|口语|哥们|平实|平淡|\b(?:casual|casually|less\s+(?:formal|stiff|polite|official)|not\s+(?:so|too)\s+(?:formal|stiff|polite)|informal|relaxed|chill|less\s+(?:cringe|soppy|cheesy|dramatic|serious)|not\s+(?:so|too)\s+(?:cringe|soppy|cheesy|dramatic|serious)|like\s+a\s+(?:normal\s+)?(?:friend|human|person))\b", Loose),
        Warmer = new(@"温柔|温暖|亲切|热情|友好|\b(?:warm(?:er)?|friendl(?:y|ier)|kinder)\b", Loose),
        Shorter = new(@"短|简洁|精简|简单|啰嗦|(?:只要|只写|就|缩成|变成|最多)[一两12]句|^[一两12]句话?(?:就行|就好|以内|就够)?$|\b(?:short(?:er)?|brief(?:er)?|concise|one\s+sentence|(?:only\s+|max\s+)?(?:1|2|one|two)\s+(?:sentences?|lines?)|cut\s+it\s+down)\b", Loose),
        Blunter = new(@"(?<!别太?)直接|干脆|强硬|\b(?:direct|blunt|firm(?:er)?|straight)\b", Loose),
        Sooner = new(@"急(?:一?点|一些)|更急|着急|尽快|催|\b(?:urgent|asap|as\s+soon\s+as\s+possible|hurry)\b", Loose),
        Smile = new(@"笑脸|表情|emoji|smil(?:e|ey)|:\)", Loose),
        AddsEn = new(@"^(?:also\s+)?(?:at\s+the\s+(?<f>start|beginning|top)|at\s+the\s+end)?,?\s*(?:add|mention|say|include|put\s+in|write|tell\s+(?:him|her|them|everyone)|remind\s+(?:him|her|them|everyone|people)|let\s+(?:him|her|them|everyone)\s+know)\s+(?:also\s+)?(?:that\s+|in\s+)?(?<c>\S.{1,200})$|^(?:also\s+)?(?<c>(?:ask|thank|offer)\b.{2,200})$|^(?<c>(?:the|it|we|i|they|he|she|there)(?:['’]s|['’]ll|\s)[^:]{3,160})$", Loose),
        AddsThanks = new(@"^(?:最后|结尾|末尾|后面)?(?:再|也|顺便)*(?:加|补|加上|补上|添)(?:上|一?个|一句|一?点)*(?:感谢|道谢|谢意)(?:的话|语)?(?:吧)?[。！!\s]*$|^(?:and\s+|also\s+)*(?:add|put|end\s+with)\s+(?:in\s+)?(?:a\s+|some\s+)?(?:thank\s*(?:you|s)|thanks)(?:\s+note|\s+line)?\s+(?:at|in)\s+the\s+end\W*$", Loose),
        AddsZh = new(@"^(?:在)?(?<f>前面|开头|最前面)?(?:后面|最后|结尾|末尾|中间)?(?:再|还|也|顺便|最好)*(?:加|补|加上|补上|添|提到|提(?!醒)|写上|写|注明|说明|说一下|说|讲)(?:上|一句|一下|一条|到|明)*[：:，,]?\s*(?<c>\S.{0,120})$|^(?:还|也|再|顺便)*(?<c>(?:问|谢谢|祝|提醒|让|叫|请|告诉).{1,120})$", Loose),
        ThisForZh = new(@"^的?(?:把)?(?:里面?的?|其中的?|原因|理由|时间|地点)?(?:从|由)?(?<x>.{1,40}?)(?:改成|换成|改为|换为)(?<y>.{1,80})$", Loose),
        ThisForEn = new(@"^(?:do\s+not|don['’]?t)\s+(?:say|write|mention|put|call\s+it|tell\s+(?:him|her|them))\s+(?:that\s+)?(?<x>\S.{0,60}?)[,;.]?\s+(?:but\s+|just\s+|and\s+)?(?:say|write|put|call\s+it|tell\s+(?:him|her|them))\s+(?:that\s+)?(?<y>\S.{0,80})$|^(?:say|write|make\s+it|change\s+it\s+to|put|it\s+is|it['’]s)?\s*(?:that\s+)?(?<y>\S.{0,80}?),?\s+(?:instead\s+of|rather\s+than|and\s+not|not)\s+(?<x>\S.{0,80})$|^(?:change|replace|swap)\s+(?<x>\S.{0,60}?)\s+(?:to|with|for|by)\s+(?<y>\S.{0,80})$", Loose),
        NumberFor = new(@"^(?:say|make\s+it|change\s+it\s+to|put)?\s*(?:that\s+)?(?:i['’]?(?:ll|\s+will)\s+be\s+)?(?<y>\d+\s*(?<u>minutes?|mins?|hours?|days?|people|persons?|pax))\b(?<r>.{0,30})$", Loose),
        Cut = new(@"^(?:don['’]?t\s+(?:mention|say|write)|leave\s+out|take\s+out|remove|drop|without)\s+(?<x>.{2,80}?)(?:,\s*(?:just\s+)?(?:say|write|mention)\s+(?:that\s+)?(?<y>.{2,120}))?$|^(?:别|不要|不用)(?:说|写|提|讲)(?:到)?(?<x>[^，,]{1,40})(?:[，,](?:就)?(?:说|写|讲|改成|换成)(?:我)?(?<y>.{1,80}))?$|^(?:去掉|删掉|删了|删去)(?<x>.{1,40}?)(?:那句|那句话|这句|这句话)?$", Loose),
        Gap = new(@"留(?:一?个)?(?:写)?(?<x>.{1,12}?)的?(?:空格?|空白|位置)|\bleave\s+(?:a\s+)?(?:blank|space|gap|blank\s+space|empty\s+space)\s+for\s+(?:the\s+|my\s+)?(?<x>[a-z ]{2,30})", Loose),
        // the content, clause by clause
        SplitEn = new(@"(?<=[.!?])\s+|\s*;\s*|,\s+(?:and\s+|so\s+)?(?=(?:(?:can|could|would|will)\s+(?:you|i|we|someone|anyone|my)|please|pls|ask(?:ing)?\s+(?:you|him|her|them|if|whether|for|to|who|what|when|where)|(?:do|does|did|is|are|was|has|have)\s+(?:you|anyone|anybody|someone|it|that|there|he|she|they|we|i|the)\b|what|when\s+(?:is|are|can|do|does|will|should)|where|how|which|who\s+(?:is|can|will|wants)|thank(?:s|\s+(?:you|him|her|them))|sorry)\b)|\s+and\s+(?=(?:can|could|would|please|ask(?:ing)?\s+(?:you|him|her|them|if|whether))\b)", Loose),
        TailTone = new(@",\s*(?:but\s+)?(?:(?:and\s+)?(?:keep|make)\s+it\s+(?:short|brief|polite|casual|nice|friendly|formal|simple)|not\s+(?:too|so)\s+[a-z]+|casual(?:ly)?|polite(?:ly)?|friendly|formal(?:ly)?|short|nicely|in\s+a\s+(?:nice|polite|friendly)\s+way)$", Loose),
        AskTo = new(@"^(?:and\s+)?ask(?:ing)?\s+(?:(?:you|him|her|them)|(?<w>everyone|everybody|people|who))\s+(?<not>not\s+)?to\s+(?<r>.+)$", Loose),
        AskMe = new(@"^(?:and\s+)?ask(?:ing)?\s+to\s+(?<r>.+)$", Loose),
        AskIf = new(@"^(?:and\s+)?ask(?:ing)?\s+(?:(?:you|him|her|them)\s+)?(?:if|whether)\s+(?<s>i|you|we|they|it|he|she|there|that|anyone|someone|(?:the|my|your|our|this)\s+[a-z0-9]+(?:\s+[a-z0-9]+)?|[a-z]+)\s+(?<v>can|could|is|are|will|would|may|might|should|has|have|was|were|wants?|needs?|likes?|knows?|minds?|still\s+(?:wants?|needs?|has|have))\b\s*(?<r>.*)$", Loose),
        AskHow = new(@"^(?:and\s+)?ask(?:ing)?\s+(?:(?:you|him|her|them)\s+)?(?<w>what(?:\s+(?:time|day|room))?|when|where|which(?:\s+[a-z]+)?|who|how(?:\s+(?:much|many|long|far))?|why)\s+(?<s>i|you|we|they|it|he|she|someone|somebody|anyone|anybody|people|(?:the|my|your|our|this)\s+[a-z0-9]+(?:\s+[a-z0-9]+)?)\s+(?<v>can|could|is|are|will|would|should|was|were|has|have)\b\s*(?<r>.*)$", Loose),
        AskWho = new(@"^(?:and\s+)?ask(?:ing)?\s+(?:(?:you|him|her|them)\s+)?(?<r>(?:who|what|which(?:\s+[a-z]+)?)\s+(?:else\s+)?(?:still\s+)?(?:will|can|is|are|has|wants?|needs?|brings?|comes?|would)\b.*)$", Loose),
        AskFor = new(@"^(?:and\s+)?ask(?:ing)?\s+(?:(?:you|him|her|them)\s+)?for\s+(?<r>.+)$", Loose),
        AskLeft = new(@"^(?:and\s+)?(?:ask(?:ing)?|tell(?:ing)?|let(?:ting)?|remind)\b", Loose),
        Saying = new(@"^(?:and\s+)?(?:say(?:ing)?|tell(?:ing)?\s+(?:him|her|them|you)|let(?:ting)?\s+(?:him|her|them|you)\s+know)\s+(?:that\s+)?(?<r>.+)$", Loose),
        Question = new(@"^(?:can|could|would|will|shall|may|do|does|did|is|are|was|were|has|have|what|when|where|which|who|how|why)\b(?!\s+(?:i|we|you|he|she|they|it)\s+(?:am|is|are|was|were|will|can|have|get|got)\b.*,)", Loose),
        Wishes = new(@"\b(?:please|pls|can\s+you|could\s+you|would\s+you|could\s+i|can\s+i|may\s+i|can\s+we|could\s+we)\b|麻烦|帮我|能不能|可不可以|可以吗|好吗|行吗|行不行|还给我", Loose),
        Lost = new(@"\b(?:lost\s+(?:on|in|with)|stuck\s+(?:on|with)|confused\s+(?:about|by)|don['’]?t\s+(?:understand|get)|do\s+not\s+(?:understand|get)|struggling\s+with)\b", Loose),
        Sorry = new(@"^(?:that\s+)?(?:i['’]?\s*a?m\s+)?(?:very\s+|really\s+|so\s+)?sorry(?:\s+(?:for|about)\s+(?:that|it))?$|^(?:an?\s+)?apolog(?:y|ise|ize)$|^(?:不好意思|对不起|抱歉)$", Loose),
        Wished = new(@"^(?:happy\s+(?:birthday|new\s+year|holidays?|anniversary)|merry\s+christmas|congrat(?:s|ulations)|good\s+luck|get\s+well|well\s+done|all\s+the\s+best|best\s+wishes)\b|^(?:生日快乐|新年快乐|新婚快乐|毕业快乐|恭喜|祝你|祝您|加油|早日康复|节日快乐|中秋快乐|圣诞快乐)", Loose),
        ZhTreats = new(@"^(?<b>.{0,6}?)请(?:他|她|你|您|大家|他们)?(?<r>(?:喝|吃|看电影|唱).*)$", RegexOptions.CultureInvariant),
        ZhOff = new(@"^(?:想)?请(?<r>(?:个|一|半|两|几|\d)?(?:天|个|节课|堂课)?(?:的)?假)$", RegexOptions.CultureInvariant),
        ZhMeets = new(@"^约(?:他|她|你|您|大家|他们)?(?<r>.+)$", RegexOptions.CultureInvariant),
        ZhRequest = new(@"^(?:请|让|叫|麻烦|拜托|催|提醒)(?<who>他们|她们|大家|他|她|你们|你|您|对方)?(?:一下)?(?<r>.+)$", RegexOptions.CultureInvariant),
        ZhAsk = new(@"^(?:想|请)?(?:问|问问|问一下|请问|想知道)(?:一下)?(?:他们|他|她|你|您|大家)?(?<r>.+)$", RegexOptions.CultureInvariant),
        ZhQuestion = new(@"吗$|呢$|行不行|能不能|可不可以|是不是|有没有|要不要|好不好|方不方便|(?:几点|什么时候|在哪(?:里|儿)?|多少钱?|哪(?:天|里|个)|怎么办|怎么样)$|(?<v>[\u4e00-\u9fff])不\k<v>", RegexOptions.CultureInvariant),
        ZhOther = new(@"我(?:弟|哥|姐|妹|妈|爸|爷|奶|外|朋友|室友|同学|老师|导师|女朋友|男朋友|儿子|女儿|同事|家人)|其他|他人|(?:他|她)们", RegexOptions.CultureInvariant),
        EnOther = new(@"\b(?:my|our|a|the)\s+(?:brother|sister|friend|mum|mom|dad|mother|father|son|daughter|roommate|flatmate|cousin|girlfriend|boyfriend|wife|husband|kid|baby|cat|dog|grandma|grandpa|mother|aunt|uncle|child|driver|speaker|guest)\b", Loose),
        NotPlain = new(@"\b(?:excuse|reasons?|joke|poem|caption|speech|introduc\w*|invit\w*|funn(?:y|ier)|hype|refus\w*|declin\w*|turn\s+(?:him|her|them|it)\s+down|listing|questions?\s+for)\b|借口|理由|笑话|诗|自我介绍|文案|笑|幽默|搞笑|邀请|检讨|开头，|稿|想个|换个说法|伤和气|人情", Loose);

    /// <summary>The message a reading asks for, or the one before it as it is wished now; null when a model has to write it.</summary>
    internal static Letter? Of(string reading, Letter? stands)
    {
        var say = reading.Trim();
        if (NotPlain.IsMatch(say) && !Smile.IsMatch(say)) return null;
        if (ThanksEn.Match(say) is { Success: true } gives) return Thanks(gives.Groups["to"].Value.Trim(), gives.Groups["w"].Value, gives.Groups["c"].Value.Trim().TrimEnd('.'));
        if (NewEn.Match(say) is { Success: true } en) return English(en.Groups["to"].Value.Trim(), en.Groups["c"].Value.Trim(), en.Groups["a"].Value);
        if (NewOpenEn.Match(say) is { Success: true } open) return English(open.Groups["c"].Value.StartsWith("ask", StringComparison.OrdinalIgnoreCase) ? "the office" : string.Empty, open.Groups["c"].Value.Trim(), open.Groups["a"].Value);
        if (NewZh.Match(say) is { Success: true } zh) return Chinese(zh.Groups["to"].Value.Trim(), zh.Groups["c"].Value.Trim(), zh.Groups["k"].Value, zh.Groups["tone"].Value);
        if (stands is null) return null;
        if (stands.Chinese && WholeZh.Match(say) is { Success: true } whole) return Chinese(stands.To, whole.Groups["c"].Value, string.Empty, string.Empty) is { } other ? stands with { Says = other.Says, Asks = other.Asks } : null;
        var wish = ChangeEn.Match(say) is { Success: true } a ? a.Groups["w"].Value : InsideZh.Match(say.TrimEnd('。')) is { Success: true } i ? i.Groups["w"].Value : ChangeZh.Match(say) is { Success: true } b ? b.Groups["w"].Value : string.Empty;
        return wish.Trim().TrimEnd('.', '。', '!', '！') is { Length: > 0 } w ? Wanted(stands, stands.Chinese ? w : Typed(w)) : null;
    }

    /// <summary>"add that theres 4 of us": the student's own words go into the message when the reading has none, and there they are written properly.</summary>
    private static string Typed(string s)
    {
        foreach (var (was, now) in ((string, string)[])[("theres", "there's"), ("thats", "that's"), ("whats", "what's"), ("im", "I'm"), ("ive", "I've"), ("i", "I"), ("cant", "can't"), ("dont", "don't"), ("doesnt", "doesn't"), ("didnt", "didn't"), ("isnt", "isn't"), ("wont", "won't"), ("couldnt", "couldn't"), ("havent", "haven't"), ("tmr", "tomorrow"), ("tmrw", "tomorrow"), ("pls", "please"), ("u", "you"), ("ur", "your"), ("bc", "because"), ("cuz", "because")])
            s = Regex.Replace(s, $@"(?<![\w'’]){was}(?![\w'’])", now, was == "im" || was == "i" ? RegexOptions.CultureInvariant : Loose);
        return s;
    }

    /// <summary>One wish or several ("shorter, and add that I will be early"), each on what the one before made of it; null when one of them is not understood or nothing changes.</summary>
    private static Letter? Wanted(Letter stands, string wish)
    {
        var parts = Regex.Split(wish, @"\s*[，,；;]\s*|\s+and\s+(?=(?:say|add|mention|ask|make|keep|less|more|only|not|one|two|shorter|tell|leave|remove)\b)", Loose).Where(p => p.Length > 0).ToList();
        // 「语气更急一点，提到今天要洗澡」 is two wishes; 「别说家里有事，说嗓子发炎」 is one
        if (!(parts.Count is > 1 and < 5 && parts.Any(p => Tone.IsMatch(p) || p.Length <= 14 && (Shorter.IsMatch(p) || Sooner.IsMatch(p) || Looser.IsMatch(p) || Stiffer.IsMatch(p)))) && Changed(stands, wish) is { } once) return once;
        if (parts.Count is < 2 or > 4) return null;
        var now = stands;
        foreach (var part in parts)
        {
            var one = Regex.IsMatch(part, @"^(?:less|more|only|not|one|two|shorter)\b", Loose) ? "make it " + part : part;
            if (Changed(now, one) is { } next) now = next;
            else if (!Tone.IsMatch(one) && !Regex.IsMatch(part, @"^(?:only\s+)?(?:one|two)\s+(?:lines?|sentences?)$", Loose)) return null;
        }

        return now == stands ? null : now;
    }

    private static Letter? Thanks(string to, string word, string content)
    {
        if (content.Length > 0 && word.Length == 0) return English(to, content, string.Empty) is { } plain ? plain with { Says = ["Thank you!", .. plain.Says] } : null;
        List<string> says = word.Equals("for", StringComparison.OrdinalIgnoreCase) ? [$"Thank you so much for {Toward(content, to)}."] : content.Length > 0 && Clause(content, to) is { } why ? ["Thank you so much for everything.", why] : ["Thank you so much for your help."];
        return new Letter(to, Official.IsMatch(to), false, says, Tail: "none");
    }

    private static Letter? English(string to, string content, string manner)
    {
        var (stiff, warm, easy, bare) = (Stiffer.IsMatch(manner), Warmer.IsMatch(manner), Looser.IsMatch(manner), false);
        var says = new List<string>();
        var asks = false;
        content = content.TrimEnd('.', ' ');
        while (TailTone.Match(content) is { Success: true } tail)
        {
            Take(tail.Value);
            content = content[..tail.Index].TrimEnd();
        }

        // "can you feed the cat tonight, I'm stuck on campus"
        foreach (var part in SplitEn.Split(content).SelectMany(p => Regex.Match(p, @"^(?<q>(?:can|could|would|will|do|does|is|are|may)\b[^,]+),\s+(?<s>(?:i|we|it|my|the)(?:['’]\w+)?\s+.+)$", Loose) is { Success: true } both ? new[] { both.Groups["q"].Value, both.Groups["s"].Value } : [p]).Select(p => p.Trim().TrimEnd(',', '.')).Where(p => p.Length > 0))
        {
            if (Tone.IsMatch(part)) { Take(part); continue; }
            if (Clause(part, to) is not { } one) return null;
            asks |= one.EndsWith('?') || Wishes.IsMatch(one);
            says.Add(one);
        }

        if (Things.IsMatch(to) && !Many.IsMatch(to)) to = string.Empty;
        return says.Count is 0 or > 6 ? null : new Letter(to, !easy && (stiff || Official.IsMatch(to)), false, says, warm, Asks: asks, Easy: easy, Bare: bare);

        void Take(string tone)
        {
            if (Looser.IsMatch(tone)) (easy, stiff) = (true, false);
            else if (Softer.IsMatch(tone)) asks = true;
            else if (Stiffer.IsMatch(tone)) stiff = true;
            warm |= Warmer.IsMatch(tone);
        }
    }

    /// <summary>One clause as a sentence to the one who gets it: "ask you to bring it" is "Could you bring it?".</summary>
    private static string? Clause(string part, string to)
    {
        static string Whole(string s, char end) => char.ToUpperInvariant(s[0]) + s[1..].TrimEnd('.', '?', '!') + end;
        part = Regex.Replace(part.Trim(), @"^(?:and|that|so)\s+", string.Empty, Loose);
        if (part.Length < 2) return null;
        if (Saying.Match(part) is { Success: true } says) part = says.Groups["r"].Value;
        if (Regex.IsMatch(part, @"^thank\s+(?:him|her|them|you)\b", Loose)) return Whole(Toward(Regex.Replace(part, @"^thank\s+(?:him|her|them)\b", "thank you", Loose), to), '.');
        if (Regex.Match(part, @"^(?:the\s+)?(?<k>time|date|day|place|room|address|venue)\s*[,:]?\s+(?!is\b|was\b|has\b|will\b|changed?\b)(?<v>\S.*)$", Loose) is { Success: true } fact) return $"The {fact.Groups["k"].Value.ToLowerInvariant()} is {fact.Groups["v"].Value}.";
        if (AskTo.Match(part) is { Success: true } you)
            return you.Groups["w"].Success || Many.IsMatch(to) && !OnlyOne.IsMatch(to) ? Whole($"please {(you.Groups["not"].Success ? "do not " : string.Empty)}{Toward(you.Groups["r"].Value, to)}", '.')
                : Whole($"could you please {(you.Groups["not"].Success ? "not " : string.Empty)}{Toward(you.Groups["r"].Value, to)}", '?');
        if (AskIf.Match(part) is { Success: true } whether)
        {
            var (s, v, r) = (whether.Groups["s"].Value, whether.Groups["v"].Value.ToLowerInvariant(), Toward(whether.Groups["r"].Value, to));
            if (Regex.IsMatch(s, "^(?:he|she|they)$", Loose)) (s, v) = ("you", v switch { "is" => "are", "was" => "were", "has" => "have", _ => v });
            if (s.Equals("i", StringComparison.OrdinalIgnoreCase)) s = "I";
            if (Regex.Match(v, @"^(?<l>still\s+)?(?<b>want|need|like|know|mind|has|have)s?$") is { Success: true } does)
                return Whole($"{(s is "you" or "I" or "we" or "they" ? "do" : "does")} {s} {does.Groups["l"].Value}{(does.Groups["b"].Value == "has" ? "have" : does.Groups["b"].Value)} {r}".Trim(), '?');
            return Whole($"{v} {s} {r}".Trim(), '?');
        }

        if (AskHow.Match(part) is { Success: true } how)
        {
            var (s, v) = (how.Groups["s"].Value, how.Groups["v"].Value.ToLowerInvariant());
            if (Regex.IsMatch(s, "^(?:he|she|they)$", Loose)) (s, v) = ("you", v switch { "is" => "are", "was" => "were", "has" => "have", _ => v });
            return Whole($"{how.Groups["w"].Value} {v} {(s.Equals("i", StringComparison.OrdinalIgnoreCase) ? "I" : s)} {Toward(how.Groups["r"].Value, to)}".Trim(), '?');
        }

        if (AskWho.Match(part) is { Success: true } who) return Whole(Toward(who.Groups["r"].Value, to), '?');
        if (AskFor.Match(part) is { Success: true } thing) return Whole("could I have " + Toward(thing.Groups["r"].Value, to), '?');
        if (AskMe.Match(part) is { Success: true } may) return Whole("could I " + Toward(may.Groups["r"].Value, to), '?');
        if (Regex.Match(part, @"^offer(?:ing)?\s+to\s+(?<r>.+)$", Loose) is { Success: true } offers) return Whole("I can " + Toward(offers.Groups["r"].Value, to), '.');
        if (AskLeft.IsMatch(part)) return null;
        part = Regex.Replace(part, @"\bi\b(?!\.)", "I");
        part = Regex.Replace(part, @"^pls\b", "please", Loose);
        // to a group: "they should bring a jacket"
        if (Regex.Match(part, @"^(?:they|everyone|everybody|people)\s+(?:should|need\s+to|have\s+to|must|has\s+to|needs\s+to)\s+(?<r>.+)$", Loose) is { Success: true } should && (Many.IsMatch(to) && !OnlyOne.IsMatch(to) || to.Length == 0))
            return Whole("please " + Regex.Replace(should.Groups["r"].Value, @"\btheir\b", "your", Loose), '.');
        part = Toward(part, to);
        return Wished.IsMatch(part) ? Whole(part, '!') : Question.IsMatch(part) ? Whole(part, '?') : Whole(part, part.EndsWith('!') ? '!' : '.');
    }

    /// <summary>"The chapter will reach her on Thursday", to her: "reach you". Only when the message goes to one person and nobody else is spoken of.</summary>
    private static string Toward(string s, string to)
    {
        if (Many.IsMatch(to) && !OnlyOne.IsMatch(to) || EnOther.IsMatch(s) || !Regex.IsMatch(s, @"\b(?:he|she|him|her|his|they\s+took)\b", Loose)) return s;
        s = Regex.Replace(s, @"^they\s+(?=took\b)", "you ", Loose);
        s = Regex.Replace(s, @"\b(?:he|she)\s+(?<v>is|was|has|does|isn['’]t|doesn['’]t|hasn['’]t)\b", m => "you " + m.Groups["v"].Value.ToLowerInvariant() switch { "is" => "are", "was" => "were", "has" => "have", "does" => "do", "isn't" or "isn’t" => "aren't", "doesn't" or "doesn’t" => "don't", _ => "haven't" }, Loose);
        s = Regex.Replace(s, @"\b(?:he|she)\s+(?<v>want|need|like|know|come|get|think|live|work|look|feel|turn|say|bring|take|arrive|leave)s\b", "you ${v}", Loose);
        s = Regex.Replace(s, @"\b(?:he|she)\b", "you", Loose);
        s = Regex.Replace(s, @"\bhim\b", "you", Loose);
        s = Regex.Replace(s, @"\bher\b(?=\s*(?:$|[.,?!;])|\s+(?:to|at|on|in|for|with|and|that|if|when|by|from|about|the|a|an|my|some|one|again|back|today|tomorrow|tonight|later|soon|now|what|how|i|we|this|before|after|as|so|until|over|out|up)\b)", "you", Loose);
        return Regex.Replace(s, @"\b(?:her|his)\b", "your", Loose);
    }

    private static Letter? Chinese(string to, string content, string kind, string tone)
    {
        var (stiff, warm, easy, soft, asks) = (Stiffer.IsMatch(tone) && !Looser.IsMatch(tone), Warmer.IsMatch(tone), Looser.IsMatch(tone), Softer.IsMatch(tone), false);
        var says = new List<string>();
        foreach (var part in Regex.Split(content.TrimEnd('。', '.', ' '), @"[。；;！!]\s*|[，,]\s*").Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            if (Tone.IsMatch(part))
            {
                (easy, soft) = (easy || Looser.IsMatch(part), soft || Softer.IsMatch(part));
                (stiff, warm) = (stiff || Stiffer.IsMatch(part) && !Looser.IsMatch(part), warm || Warmer.IsMatch(part));
                continue;
            }

            if (Regex.IsMatch(part, "^.{0,6}(?:您好|你好|好)$") && part.Length <= 8 && Regex.IsMatch(part, "老师|您|你|大家|教授")) continue;   // a greeting stands there already
            if (OneZh(part.TrimEnd('？', '?'), to) is not { } one) return null;
            asks |= one.EndsWith('？') || Wishes.IsMatch(one);
            says.Add(one);
        }

        if (kind.StartsWith("请假", StringComparison.Ordinal) && !says.Any(s => s.Contains('请') && s.Contains('假'))) says.Add("想请个假");
        // 「半夜别打游戏了，语气别太冲」
        if (soft && says.FindIndex(s => Regex.IsMatch(s, "别|不要")) is >= 0 and var at && !says[at].EndsWith('？')) (says[at], asks) = (new Regex("别|不要").Replace(says[at], "能不能别", 1).TrimEnd('了') + "了？", true);
        if (Things.IsMatch(to)) to = string.Empty;
        return says.Count is 0 or > 7 ? null : new Letter(to, !easy && (stiff || Official.IsMatch(to)), true, says, warm, Asks: asks || says.Any(s => s.Contains("请") && s.EndsWith('假')), Easy: easy);
    }

    /// <summary>One clause to the one who gets it: 「让他带伞」 is 「麻烦你带伞」, 「请他喝奶茶」 「我请你喝奶茶」, 「会赔她一个新的」 「我会赔你一个新的」.</summary>
    private static string? OneZh(string part, string to)
    {
        var many = Many.IsMatch(to) && !OnlyOne.IsMatch(to);
        if (part.Length > 1 && Regex.Match(part, "^(?<k>时间|地点|日期|地址)(?:是|为|在|：|:)?(?<v>(?![不改还待另照没定换都也])[^，]+)$") is { Success: true } fact) return $"{fact.Groups["k"].Value}{(fact.Groups["k"].Value is "地点" or "地址" ? "在" : "是")}{fact.Groups["v"].Value}";
        if (ZhOff.Match(part) is { Success: true } off) return "想请" + (off.Groups["r"].Value == "假" ? "个假" : off.Groups["r"].Value);
        if (ZhTreats.Match(part) is { Success: true } treats) return $"{treats.Groups["b"].Value.TrimEnd('我')}我请{(many ? "大家" : "你")}{treats.Groups["r"].Value}";
        if (ZhMeets.Match(part) is { Success: true } meets) return $"想约{(many ? "大家" : "你")}{meets.Groups["r"].Value}";
        if (Regex.Match(part, "^(?:婉拒|拒绝)(?:他|她)?(?:的)?(?<r>.+)$") is { Success: true } no) return $"不好意思，{ToYou(no.Groups["r"].Value, to)}这件事我帮不上忙";
        if (Regex.IsMatch(part, "^谢谢(?:他|她|他们|大家)?$")) return "谢谢" + (many ? "大家" : "你");
        if (ZhAsk.Match(part) is { Success: true } ask) return "想问一下，" + ToYou(ask.Groups["r"].Value, to) + "？";
        if (ZhRequest.Match(part) is { Success: true } wish)
        {
            var who = wish.Groups["who"].Value;
            if (many || who == "大家") return "请大家" + wish.Groups["r"].Value;
            return who is "他们" or "她们" ? "麻烦让" + who + wish.Groups["r"].Value : "麻烦你" + ToYou(wish.Groups["r"].Value, to);
        }

        if (Regex.Match(part, @"^(?:把)?(?<x>[^，,]{1,16}?)?(?:还|还给)我(?<y>[^，,]{0,12})$") is { Success: true } back) return "麻烦你把" + (back.Groups["x"].Value.Length > 0 ? back.Groups["x"].Value : back.Groups["y"].Value) + "还给我";
        if (part.StartsWith("帮我", StringComparison.Ordinal)) return "麻烦你" + part;
        if (Regex.IsMatch(part, "^(?:借|发|传|带|留|教|替)我.")) return "能不能" + ToYou(part, to) + "？";
        var one = ToYou(part, to);
        if (Regex.IsMatch(one, "^(?:会(?![议场员长展计馆所])|要(?![求是点闻不])|想(?![象法不])|可以(?!的$)|不想|不能|不会|没法)")) one = "我" + one;
        return ZhQuestion.IsMatch(one) ? one + "？" : one;
    }

    private static string ToYou(string s, string to)
    {
        if (to.Length > 1 && !Many.IsMatch(to) && s.Contains(Titled(to), StringComparison.Ordinal) && Titled(to).Length > 1) s = s.Replace(Titled(to), "你", StringComparison.Ordinal);
        return ZhOther.IsMatch(s) || Many.IsMatch(to) && !OnlyOne.IsMatch(to) ? s : Regex.Replace(s, "[他她](?!们)", "你");
    }

    /// <summary>「吉他老师」, 「学车教练」 are greeted as 老师, 教练; 「陈老师」 keeps the name.</summary>
    private static string Titled(string to) =>
        Regex.Match(to, "^(?<p>.*?)(?<t>老师|教练|教授|经理|主任|医生|师傅|老板|店长|导师|讲师|辅导员|阿姨|叔叔|房东)$") is { Success: true } m && m.Groups["p"].Value.Length >= 2 && m.Groups["p"].Value is not ("欧阳" or "上官" or "司马" or "诸葛") ? m.Groups["t"].Value : to;

    /// <summary>The message before, as it is wished now.</summary>
    private static Letter? Changed(Letter was, string wish)
    {
        if (Smile.IsMatch(wish)) return was with { Mark = " 😊" };
        if (Regex.IsMatch(wish, @"\bin(?:to)?\s+(?:simple\s+|plain\s+)?(?:chinese|english|malay|mandarin|bahasa)\b|\btranslat|英文|中文|华文|马来|翻译", Loose)) return null;
        if (Gap.Match(wish) is { Success: true } gap && gap.Groups["x"].Value.Trim() is { Length: > 0 } what) return was with { Tail = was.Chinese ? $"{what}：____" : $"{char.ToUpperInvariant(what[0])}{what[1..]}: ____" };
        // 「最后加个感谢」, "add thanks at the end" (12-28)
        if (wish.Length <= 40 && AddsThanks.IsMatch(wish) && !was.Says.Any(s => Regex.IsMatch(s, @"谢|\bthank", RegexOptions.IgnoreCase))) return was with { Says = [.. was.Says, !was.Chinese ? "Thank you." : was.Formal ? "谢谢您" : "谢谢"] };
        var adds = (was.Chinese ? AddsZh : AddsEn).Match(wish);
        if (wish.Length <= 40 && (Tone.IsMatch(wish) || !adds.Success && (Shorter.IsMatch(wish) || Stiffer.IsMatch(wish) || Looser.IsMatch(wish) || Blunter.IsMatch(wish) || Warmer.IsMatch(wish) || Softer.IsMatch(wish) || Sooner.IsMatch(wish))))
        {
            if (Looser.IsMatch(wish)) return was.Easy ? null : was with { Formal = false, Bare = false, Extra = false, Warm = false, Easy = true };
            if (Shorter.IsMatch(wish)) return was.Bare ? null : was with { Bare = true, Formal = false, Extra = false, Warm = false };
            if (Sooner.IsMatch(wish)) return was with { Says = [.. was.Says, was.Chinese ? "麻烦你尽快处理" : "Please do it as soon as you can."], Asks = true };
            if (Blunter.IsMatch(wish)) return was.Bare && !was.Formal ? null : was with { Bare = true, Formal = false, Extra = false, Warm = false };
            if (Softer.IsMatch(wish) && !was.Formal || Peer.IsMatch(was.To)) return was.Extra ? null : was with { Extra = true, Bare = false, Easy = false };
            if (Warmer.IsMatch(wish)) return was.Warm ? null : was with { Warm = true, Bare = false };
            return was.Formal && !was.Bare ? was.Extra ? null : was with { Extra = true } : was with { Formal = true, Bare = false, Easy = false };
        }

        if ((was.Chinese ? ThisForZh : ThisForEn).Match(wish) is { Success: true } swap)
        {
            if (Swapped(was, swap.Groups["x"].Value.Trim(), swap.Groups["y"].Value.Trim()) is { } other) return other;
            // "chapter 2, not chapter 3", and nothing of a chapter 3 stands there
            if (swap.Groups["y"].Value.Split(' ').Length <= 4) return null;
        }

        // "say room 241", and room 214 stands there
        if (!was.Chinese && Regex.Match(wish, @"^(?:say|write|make\s+it|it\s+is|it['’]s)?\s*(?<k>room|chapter|slide|page|line|table|gate|hall|studio|block|level|floor|group|week|lab)\s+(?<n>[a-z]?\d[\w.]*)$", Loose) is { Success: true } place && was.Says.ToList().FindIndex(s => Regex.IsMatch(s, $@"\b{place.Groups["k"].Value}\s+[a-z]?\d", Loose)) is >= 0 and var there)
            return was with { Says = [.. was.Says.Select((s, i) => i == there ? new Regex($@"\b({place.Groups["k"].Value})\s+[a-z]?\d[\w.]*(?<![.])", Loose).Replace(s, m => $"{m.Groups[1].Value} {place.Groups["n"].Value}", 1) : s)] };
        if (!was.Chinese && NumberFor.Match(wish) is { Success: true } number)
        {
            var unit = number.Groups["u"].Value.TrimEnd('s').ToLowerInvariant();
            var at = was.Says.ToList().FindIndex(s => Regex.IsMatch(s, $@"\b\d+\s*{unit}", Loose));
            if (at >= 0) return was with { Says = [.. was.Says.Select((s, i) => i == at ? new Regex($@"\b\d+\s*{unit}s?\b", Loose).Replace(s, number.Groups["y"].Value, 1) : s)] };
        }

        if (Cut.Match(wish) is { Success: true } cut)
        {
            var (x, y) = (cut.Groups["x"].Value.Trim(), cut.Groups["y"].Value.Trim());
            var at = was.Says.ToList().FindIndex(s => s.Contains(x, StringComparison.OrdinalIgnoreCase) || Shared(s, x) >= Math.Max(2, x.Length * 2 / 3));
            if (at < 0) return null;
            var says = was.Says.ToList();
            if (y.Length == 0 && says.Count == 1) return null;
            if (y.Length > 0 && was.Chinese && says[at].Contains(x, StringComparison.Ordinal) && Swapped(was, x, y) is { } put) return put;
            if (y.Length == 0) says.RemoveAt(at);
            else says[at] = was.Chinese ? says[at].Contains(x, StringComparison.Ordinal) ? says[at].Replace(x, y, StringComparison.Ordinal) : y : Clause(y, was.To) ?? says[at];
            return was with { Says = says };
        }

        if (!adds.Success || adds.Groups["c"].Value.Trim() is not { Length: > 1 } more || more.Any(SearchTerms.IsCjk) != was.Chinese) return null;
        // "say sorry": before what it is for
        if (Sorry.IsMatch(more)) return was.Says.Any(s => Regex.IsMatch(s, "sorry|不好意思|对不起|抱歉", Loose)) ? null
            : was with { Says = was.Chinese ? ["不好意思", .. was.Says] : [$"Sorry, {(Regex.IsMatch(was.Says[0], @"^(?:I\b|[A-Z]{2})") ? was.Says[0] : char.ToLowerInvariant(was.Says[0][0]) + was.Says[0][1..])}", .. was.Says.Skip(1)] };
        // "add slide 7": what is only a name belongs into a sentence, and the program does not know into which
        if (!was.Chinese && !Regex.IsMatch(more, @"^(?:i|we|he|she|they|you|it|there)\b|\b(?:is|are|was|were|am|will|can|could|should|have|has|had|do|does|did|need|want|come|bring|go|get|meet|pay|send|start|ask|thank|please|not|must|might|may|would|sorry|let|make|take|keep|leave|call|wait|see|buy|clean|help|join|move|sit|speak|the\s+(?:time|date|day|place|room|address))\b|['’](?:s|m|re|ll|ve|d)\b|[a-z]{3,}(?:ed|s)\b.+", Loose)) return null;
        if ((was.Chinese ? Chinese(was.To, more, string.Empty, string.Empty) : English(was.To, more, string.Empty)) is not { } next) return null;
        return was with { Says = adds.Groups["f"].Success ? [.. next.Says, .. was.Says] : [.. was.Says, .. next.Says], Asks = was.Asks || next.Asks, Bare = false };
    }

    /// <summary>"Thursday instead of Friday", 「把三十块改成四十块」: the one for the other where it stands.</summary>
    /// <summary>「别写去医院，写身体不舒服」: one thing in the place of another. The bigger model put it in and spoilt the sentence as well (「因周一下午需身体不舒服」), so it is done by the program for both (12-28).</summary>
    internal static bool IsSwap(string said) => said.Length <= 80 && (ThisForZh.IsMatch(said) || ThisForEn.IsMatch(said) || Cut.Match(said) is { Success: true } cut && cut.Groups["y"].Length > 0);

    private static Letter? Swapped(Letter was, string x, string y)
    {
        static string Bare(string s) => Regex.Replace(s, @"^(?:the|a|an|my)\s+|[.!。]$", string.Empty, Loose);
        (x, y) = (Bare(x), y.TrimEnd('.', '。', '!'));
        var says = was.Says.ToList();
        var at = says.FindIndex(s => s.Contains(x, StringComparison.OrdinalIgnoreCase));
        if (at < 0 || x.Length < 1) return null;
        const string Day = @"(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|tonight";
        if (!was.Chinese)
        {
            // "I will pay on Thursday instead of Friday": only the day changes, not the sentence
            var kind = Regex.IsMatch(x, $"^(?:{Day})$", Loose) ? $@"\b(?:{Day})\b" : Regex.IsMatch(x, @"^\d{1,2}(?::\d\d|\.\d\d)?\s*(?:am|pm)?$", Loose) ? @"\b\d{1,2}(?:[:.]\d\d)?\s*(?:am|pm)?\b" : null;
            if (kind is not null)
            {
                if (Regex.Match(y, kind, Loose) is not { Success: true } its) return null;
                says[at] = new Regex($@"(?<![\d:.]){Regex.Escape(x)}\b", Loose).Replace(says[at], its.Value.Trim(), 1);
                return was with { Says = says };
            }

            // "say I'm sick, not moving house", of "I can't come in on Saturday, I'm moving house.": the whole piece goes
            if (Regex.IsMatch(y, @"^(?:i|i['’](?:m|ve|ll)|im|it|it['’]s|we|we['’]re|my|the|there|he|she|they)\b", Loose) && says[at].LastIndexOf(", ", says[at].IndexOf(x, StringComparison.OrdinalIgnoreCase), StringComparison.Ordinal) is > 0 and var comma)
            {
                says[at] = $"{says[at][..comma]}, {(y.StartsWith('I') ? y : char.ToLowerInvariant(y[0]) + y[1..])}.";
                return was with { Says = says };
            }

            // "say it is a personal matter instead of the immigration office"
            if (Regex.Match(says[at], @"^(?<a>.+?)\s+(?<b>because(?:\s+of)?)\s+(?<c>.+)$", Loose) is { Success: true } why && why.Groups["c"].Value.Contains(x, StringComparison.OrdinalIgnoreCase))
                says[at] = $"{why.Groups["a"].Value} because {(Regex.IsMatch(y, @"^(?:it|i|we|my|there)\b", Loose) ? string.Empty : "of ")}{(y.StartsWith("I ", StringComparison.Ordinal) ? y : char.ToLowerInvariant(y[0]) + y[1..])}.";
            else says[at] = new Regex(Regex.Escape(x), Loose).Replace(says[at], y, 1);
            return was with { Says = says };
        }

        // 「因周一下午需去医院」, and 身体不舒服 in its place: 需 goes with what it stood before
        if (Regex.IsMatch(y, "^(?:身体|人|肚子|头|胃|嗓子)?(?:有点|不太?|很)?(?:舒服|难受|疼|痛|晕)|^(?:身体|人|肚子|头)?不|^(?:生病|发烧|感冒|有事|家里)", RegexOptions.CultureInvariant)) says[at] = Regex.Replace(says[at], "(?:需要?|必须|得|要)?去?(?=" + Regex.Escape(x) + ")", string.Empty, RegexOptions.CultureInvariant);
        says[at] = says[at].Replace(x + (y.EndsWith('了') || !says[at].Contains(x + "了", StringComparison.Ordinal) || Regex.IsMatch(x, @"\d|[一二三四五六七八九十]") ? string.Empty : "了"), y, StringComparison.Ordinal);
        return was with { Says = says };
    }

    /// <summary>A message a model wrote, taken apart: the greeting, the sentences, the thanks. Null when it is not of that plain form.</summary>
    internal static Letter? Taken(string text)
    {
        var whole = Regex.Replace(text.Replace("\r", string.Empty, StringComparison.Ordinal).Trim(), @"\s*\n+\s*", " ");
        if (whole.Length is < 6 or > 500) return null;
        if (whole.Any(SearchTerms.IsCjk))
        {
            var greets = Regex.Match(whole, "^(?<to>[^，,：:。]{1,10}?)(?<g>您好|你好|好)?[，,：:！!]\\s*");
            if (!greets.Success) return null;
            var thanks = Regex.Match(whole, "(?:谢谢(?:您|你|老师|大家)?|麻烦(?:您|你)了|多谢)[！!。～~]*$");
            var says = whole[greets.Length..(thanks.Success ? thanks.Index : whole.Length)].Trim().TrimEnd('。', '，');
            return says.Length < 2 ? null : new Letter(greets.Groups["to"].Value, greets.Groups["g"].Value == "您好", true, [says], Asks: thanks.Success);
        }

        var hi = Regex.Match(whole, @"^(?<g>hi|hey|hello|dear)\s+(?<to>[^,!.]{1,40})[,!.]\s*", Loose);
        if (!hi.Success) return null;
        var bye = Regex.Match(whole, @"\s*(?:thanks|thank\s+you|many\s+thanks|best(?:\s+regards)?|kind\s+regards|regards)[^.!?]{0,40}[.!,]*$", Loose);
        var said = whole[hi.Length..(bye.Success ? bye.Index : whole.Length)].Trim();
        return said.Length < 3 ? null : new Letter(hi.Groups["to"].Value, hi.Groups["g"].Value.Equals("dear", StringComparison.OrdinalIgnoreCase), false, [.. Regex.Split(said, @"(?<=[.!?])\s+").Where(s => s.Length > 0)], Asks: bye.Success);
    }

    private static int Shared(string a, string b) => b.Where(char.IsLetter).Distinct().Count(a.Contains);

    /// <summary>The message in full.</summary>
    internal static string Written(Letter of)
    {
        if (of.Chinese)
        {
            var name = Titled(Regex.Replace(of.To, "^我?的?", string.Empty));
            var senior = !Peer.IsMatch(of.To) && Official.IsMatch(of.To);
            var greets = of.To.Length == 0 ? string.Empty : Many.IsMatch(name) && !OnlyOne.IsMatch(name) ? of.Easy ? "大家，" : "大家好，"
                : of.Formal ? name.Length <= 6 && !Regex.IsMatch(name, "办公室|公司|客服|的|顾客|客人|客户|图书馆|学校|银行|医院|诊所|教务|家长|健身房|餐厅|酒店|旅馆|前台|中心|部门|物业|快递|超市|店$") ? name + "您好，" : "您好，"
                : of.Easy ? Regex.IsMatch(name, "的|室友|同学|同事|朋友|邻居") || name.Length > 5 ? "嗨，" : senior ? name + "好，" : name + "，"
                : name.Length is > 0 and <= 5 && !Regex.IsMatch(name, "的|室友|同学|同事|朋友|邻居") ? name + "，" : Regex.IsMatch(name, "妈妈|爸爸|阿姨|叔叔|家长") ? "您好，" : "你好，";
            var body = string.Join("，", of.Says).Replace("？，", "？", StringComparison.Ordinal);
            if (of.Extra) body = (of.Formal ? "不好意思打扰您了。" : "不好意思打扰一下，") + body;
            if (of.Formal || senior) body = body.Replace("你", "您", StringComparison.Ordinal);
            else if (of.Easy && !of.Asks && body.Length > 0 && !Regex.IsMatch(body, "[了吧哈啊呢吗哦～！？。]$")) body += "哈";
            body = body.TrimEnd('，', '。') is var b && (b.EndsWith('？') || b.EndsWith('！')) ? b : b + "。";
            var said = body.Contains("谢谢", StringComparison.Ordinal);
            var thanks = of.Bare || said || of.To.Length == 0 ? string.Empty : of.Extra && of.Formal ? "麻烦您了，谢谢您！" : of.Formal ? "谢谢您！" : of.Easy && !senior ? of.Asks ? "谢啦！" : string.Empty : of.Asks || of.Extra ? "谢谢！" : string.Empty;
            return greets + (of.Warm ? "最近还好吗？" : string.Empty) + body + thanks + of.Mark + (of.Tail is { Length: > 0 } and not "none" ? "\n" + of.Tail : string.Empty);
        }

        var to = Regex.Replace(of.To, @"^(?:my|our|the)\s+", string.Empty, Loose);
        var titled = Regex.IsMatch(of.To, @"^(?:dr|prof(?:essor)?|mr|mrs|ms|madam|sir)\b\.?\s+\S", Loose);
        var named = of.To == to && to.Length > 0 && char.IsUpper(to[0]);
        var family = Regex.Match(to, @"^(?:mum|mom|dad|mama|papa|grandma|grandpa|granny|nana|aunt(?:ie|y)|uncle|sis|bro)$", Loose).Success;
        var hello = of.To.Length == 0 ? string.Empty : Many.IsMatch(of.To) && !OnlyOne.IsMatch(of.To) ? of.Easy ? "Hey everyone," : "Hi everyone,"
            : of.Formal ? titled || named ? $"Dear {of.To}," : Offices.IsMatch(of.To) ? "Dear Sir or Madam," : Regex.IsMatch(to, @"^(?:professor|landlord|landlady|coach|tutor|teacher)$", Loose) ? $"Dear {to.ToLowerInvariant()}," : "Hello,"
            : $"{(of.Easy ? "Hey" : "Hi")}{(family ? $" {char.ToUpperInvariant(to[0])}{to[1..].ToLowerInvariant()}" : named || titled ? " " + to : string.Empty)},";
        var says = of.Says.ToList();
        if (!of.Bare && of.To.Length > 0 && says.Any(s => Lost.IsMatch(s)) && !says.Any(s => s.EndsWith('?'))) says.Add("Could you help me with it?");
        if (of.Formal) says = [.. says.Select(s => Regex.Replace(Regex.Replace(s, "^Can (?=I|you|we|my)", "Could "), @"^Pls\b", "Please"))];
        if (of.Easy) says = [.. says.Select(s => s.Replace("Thank you so much", "Thanks", StringComparison.Ordinal)).Select(s => Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(s, @"\bI am\b", "I'm"), @"\bI will\b", "I'll"), @"\b(?:can ?not)\b", "can't"), @"\b(?<a>is|are|was|do|does|did|have|has) not\b", "${a}n't"))];
        var middle = (of.Extra ? "Sorry to bother you. " : string.Empty) + (of.Warm ? "I hope you are well. " : string.Empty) + string.Join(" ", says);
        var asks = of.Asks || says.Count > of.Says.Count;
        var tail = of.Tail is { Length: > 0 } and not "none" ? "\n" + of.Tail : string.Empty;
        var thanked = of.Tail == "none" || Regex.IsMatch(middle, @"\bthank(?:s|\s+you)\b", Loose);
        if (of.To.Length == 0) return middle + of.Mark + tail;
        // "Hi Haziq, my slides are about 80% done.": on one line with the greeting the first word is small, unless it is a name or "I"
        if (!(of.Formal && !of.Bare) && Regex.IsMatch(middle, @"^(?:My|We|You|The|This|That|There|They|He|She|It|Our|Your|Could|Can|Would|Will|Do|Does|Did|Are|Is|Please|Happy|Thanks|Thank|Sorry|What|When|Where|Who|How|Just|Not|No|Yes|If|In|On|At|A|An|One|Some|Something|Good|See|Let|Have|Has|Hope)(?=['’\s])", RegexOptions.CultureInvariant) && !middle.StartsWith("I", StringComparison.Ordinal))
            middle = char.ToLowerInvariant(middle[0]) + middle[1..];
        return of.Formal && !of.Bare ? $"{hello}\n\n{middle}{tail}{(thanked ? string.Empty : of.Extra ? "\n\nThank you very much." : "\n\nThank you.")}{of.Mark}" : $"{hello} {middle}{(!of.Bare && asks && !thanked ? " Thanks!" : string.Empty)}{of.Mark}{tail}";
    }
}
