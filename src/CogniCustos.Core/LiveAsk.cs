using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, the walk through the packed program: "will it rain tomorrow", 「昨天的球赛谁赢了」, 「图书馆几点关门」. The built-in model made the answers up ("it will not rain", "Beijing won", "closes at
/// 10 am") and the 3B told of the weather in Vancouver. What changes from hour to hour is in none of the student's files, and the program does not search the web, so it says so. The hour of the clock it knows.
/// </summary>
public static class LiveAsk
{
    public enum Topic { None, Clock, Weather, Hours, News, Rate, Transport, Price, Score, Person, Parcel, Thing, Crowd, Menu, Nearby, State, Out, Place, Contact }

    private const RegexOptions NoCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private const string LeadZh = @"^\s*(?:(?:那么?|请问|对了|嘿|喂|哎|你好|你知道|知道|帮我(?:查|看)一?下|查一?下|看一?下|告诉我|我想(?:知道|问)(?:一下)?)[，,\s]*)*",
        LeadEn = @"^\W*(?:(?:so|and|hey|hi|hello|ok(?:ay)?|btw|please|then|do\s+you\s+know|can\s+you\s+(?:tell\s+me|check)|could\s+you\s+(?:tell\s+me|check)|tell\s+me)[,\s]+)*",
        DayZh = @"(?:今天|明天|后天|大后天|今晚|明晚|今早|明早|现在|这会儿?|外面|这周末?|下周末?|周末|(?:这个?|下个?)?(?:周|星期|礼拜)[一二三四五六日天]|早上|上午|中午|下午|晚上|\d{1,2}[号日])",
        PlaceZh = @"(?:图书馆|食堂|饭堂|超市|便利店|银行|邮局|打印店|文印店|书店|咖啡[店馆厅]|奶茶店|餐厅|饭店|饭馆|健身房|体育馆|体育场|游泳馆|游泳池|泳池|自习室|教务处|学生处|学生事务处|校医院|校医室|医务室|诊所|医院|药店|商场|博物馆|美术馆|电影院|影院|理发店|停车场|球场|羽毛球馆|小卖部|快递站|菜鸟驿站)",
        PlaceEn = @"(?:library|cafeteria|canteen|caf[eé]|coffee\s+shop|supermarket|shop|store|bank|post\s+office|clinic|hospital|pharmacy|gym|(?:swimming\s+)?pool|sports?\s+(?:hall|centre|center|complex)|bookstore|bookshop|mall|restaurant|museum|cinema|registry|registrar(?:['’]s\s+office)?|print(?:ing)?\s+shop|parcel\s+(?:centre|center|room)|car\s+park)s?",
        WhenEn = @"(?:today|tomorrow|tonight|now|right\s+now|outside|later|this\s+(?:morning|afternoon|evening|week|weekend)|next\s+week|(?:on|next|this)\s+\w+day|\w+day)";

    private static readonly Regex
        // what a word means, how something works, a text about it: not what it is like now
        NotNow = new(@"什么意思|是什么$|什么是|怎么(?:算|来|做|形成|产生|写|说|办|去)|为什么|为何|原理|区别|影响|英文|英语|翻译|定义|作文|适合|如果|要是|\b(?:mean(?:s|ing)?|why|explain|calculated?|defin\w+|formed?|affects?|difference|essay|write|translate|if)\b", NoCase),
        // 「几点」 alone is asked about what was spoken of last, 「几点了」 is the clock
        ClockZh = new(LeadZh + @"(?:(?:现在|这会儿?|目前|此刻)\s*(?:是|到)?\s*(?:几点(?:钟)?(?:了|啦)?|(?:是)?(?:什么|啥)(?:时间|时候)(?:了)?)|(?:是|到)?几点(?:钟)?(?:了|啦))\s*(?:啊|呀|呢)?\s*[？?。]*\s*$", NoCase),
        ClockEn = new(LeadEn + @"(?:what(?:['’]?s|\s+is)\s+the\s+(?:current\s+)?time|what\s+time\s+is\s+it|(?<=(?:know|tell\s+me|check)\s+)(?:the\s+time|what\s+time\s+it\s+is))(?:\s+(?:right\s+)?now)?\s*[?.]*\s*$", NoCase),
        WeatherZh = new(@"天气(?:预报)?(?:会|是|要)?(?:怎么样|怎样|如何|咋样|好不好|好吗|冷吗|热吗|冷不冷|热不热|说(?:什么|会不会))|^\W*(?:" + DayZh + @"|的|是)*天气(?:预报)?\s*[？?]*\s*$|(?:会不会|会|要|有没有|有|在|还在)?(?:下|打)(?:大|小|暴)?(?:雨|雪|雷)(?:吗|不|没有?|么)\s*[？?]*\s*$|会不会下(?:大|小|暴)?[雨雪]|下不下[雨雪]|(?:要不要|用不用|需不需要|该不该)带(?:把)?(?:雨)?伞\s*[？?]*\s*$|(?:需要|要|用|得|该)带(?:把)?(?:雨)?伞(?:\s*[？?]+|(?:吗|不|么)\s*[？?]*)\s*$"
                + @"|(?:" + DayZh + @"|气温)[^，,。\n]{0,6}?(?:多少度|几度|冷不冷|热不热|冷吗|热吗|降温吗|刮风吗|出太阳吗)", NoCase),
        WeatherEn = new(@"\b(?:what(?:['’]?s|\s+is|\s+will)|how(?:['’]?s|\s+is|\s+will))\s+(?:the\s+)?(?:(?:weather|forecast)\b(?!\s+(?:balloon|station|map|app|model))|temperature(?=\s+(?:like|now|today|tomorrow|tonight|outside|in\s+[a-z]+\s*\?*\s*$)|\s*\?*\s*$))|" + LeadEn + @"(?:any\s+)?(?:weather|forecast)(?:\s+(?:forecast|for))*(?:\s+" + WhenEn + @")*\s*\?*\s*$"
                + @"|\b(?:will|is|does)\s+it\s+(?:going\s+to\s+|gonna\s+|be\s+|still\s+)*(?:rain(?:ing|y)?|snow(?:ing|y)?|sunny|cloudy|windy|storm(?:y|ing)?|hot|cold|warm)\b(?=(?:\s+in\s+[a-z]+(?:\s+[a-z]+)?)?(?:\s+" + WhenEn + @")*(?:\s+in\s+[a-z]+)?\s*\?*\s*$)|\bhow\s+(?:hot|cold|warm)\s+(?:is|will)\s+it\b|\bany\s+(?:rain|snow)\s+" + WhenEn + @"|\b(?:do|should|must|will)\s+(?:I|we)\s+(?:have\s+to\s+|need\s+(?:to\s+)?)?(?:need|bring|take|carry)?\s*(?:an?\s+|my\s+)?(?:umbrella|raincoat)\b[^.!\n]{0,24}\?*\s*$", NoCase),
        AirZh = new(@"(?:空气(?:质量)?|雾霾|霾|湿度|紫外线|能见度)[^，,。\n]{0,8}?(?:怎么样|多少|严重|高不高|高吗|好不好|好吗|大不大|大吗|差不差|差吗)|(?:有没有|有)(?:雾霾|霾|雾)(?:吗|么)?\s*[？?]*\s*$|(?:几点|什么时候)(?:日出|日落|天黑|天亮)|(?:日出|日落|天黑|天亮)(?:是|在)?(?:几点|什么时候)", NoCase),
        AirEn = new(@"\b(?:is|how(?:['’]?s|\s+is|\s+bad\s+is|\s+good\s+is)|what(?:['’]?s|\s+is))\s+(?:the\s+)?(?:today['’]?s\s+|current\s+)?(?:air(?:\s+quality)?|haze|humidity|uv(?:\s+index)?|api\s+reading)\b(?=(?:\s+(?:index|level|reading))?(?:\s+(?:like|very|so|too|bad|good|high|low|unhealthy|okay|ok|now|today|tomorrow|outside|right\s+now))*\s*\?*\s*$)|\b(?:when|what\s+time)(?:['’]?s|\s+is|\s+does)?\s+(?:the\s+)?(?:sun\s?set|sun\s?rise|sun\s+(?:set|rise|go\s+down|come\s+up))\b|\bis\s+(?:it|there)\s+(?:hazy|foggy|(?:any\s+)?(?:haze|fog))\b", NoCase),
        HoursZh = new(@"(?:几点|什么时候|啥时候|多晚|多早)[^，,。\n]{0,6}?(?:开门|关门|打烊|营业|闭馆|开馆)|" + PlaceZh + @"[^，,。\n]{0,8}?(?:开|营业|开放)到(?:几点|什么时候|多晚)|" + PlaceZh + @"[^，,。\n]{0,8}?(?:几点|什么时候)(?:开放|开(?!始|会|课|考|题|学|幕|场|讲|完)|关|闭(?!幕)|下班|上班)|" + PlaceZh + @"的?(?:开放|营业|开门|关门)时间|(?<![在去到])" + PlaceZh + @"[^，,。\n]{0,8}?(?:开门|开着|营业|开放|关门|上班|下班|开|关)(?:了)?(?:吗|没有?|不|么)\s*[？?]*\s*$", NoCase),
        HoursEn = new(@"\b(?:what\s+time|when|how\s+late|until\s+when|till\s+when)\s+(?:does|do|is|are|will|did)\s+(?:the\s+|my\s+|our\s+)?(?:[\w-]+\s+){0,2}?" + PlaceEn + @"\b[^.!\n]{0,30}?\b(?:open|close|closed|closing|opening|shut)\b|\b(?:opening|closing)\s+(?:hours?|times?)\s+(?:of|for|at)\s+(?:the\s+)?(?:[\w-]+\s+){0,2}?" + PlaceEn + @"|\b" + PlaceEn + @"(?:['’]s)?\s+(?:opening|closing)\s+(?:hours?|times?)|\b(?:is|are)\s+(?:the\s+|my\s+|our\s+)?(?:[\w-]+\s+){0,2}?" + PlaceEn + @"\s+(?:(?:still|even|also|actually|really)\s+)*(?:open|closed)\b(?=(?:\s+(?:" + WhenEn + @"|then|that\s+day|late|on\s+(?:the\s+)?(?:christmas|new\s+year['’]?s|chinese\s+new\s+year|public\s+holidays?|holidays?)(?:\s+(?:day|eve))?|on\s+weekends?|at\s+\d\S*(?:\s*[ap]m)?))*\s*\?*\s*$)", NoCase),
        NewsZh = new(@"(?:今天|最近|最新|这两天|现在)(?:有)?(?:什么|啥|哪些)?(?:的)?(?:大|重要的?)?新闻(?:吗|没有)?\s*[？?]*\s*$|有(?:什么|啥|哪些)(?:大|最新的?)?新闻|热搜|头条(?:是|有)?(?:什么|啥)", NoCase),
        TopSearch = new(@"热搜(?:第[一二三四五六七八九十\d]+|榜首|榜上|上)[^，,。\n]{0,6}?(?:是|有)?(?:什么|啥|谁|哪)", NoCase),
        NewsEn = new(@"\bwhat(?:['’]?s|\s+is)\s+(?:in|on)\s+the\s+news\b|\b(?:latest|today['’]?s)\s+news\b(?!\s+(?:from|about\s+(?:my|the|our)))|\bany\s+news\s+today\b|\bwhat\s+happened\s+in\s+the\s+world\b|\bwhat(?:['’]?s|\s+is)\s+trending\b", NoCase),
        RateZh = new(@"(?:汇率|股价|金价|油价)[^，,。\n]{0,8}?(?:多少|怎么样|涨|跌)|(?:美元|人民币|马币|令吉|欧元|日元|英镑|新币|港币|比特币)[^，,。\n]{0,8}?(?:等于|换|兑换?|是|值|合)[^，,。\n]{0,4}?多少", NoCase),
        RateEn = new(@"\b(?:what(?:['’]?s|\s+is)|how\s+much\s+is|check)\s+(?:the\s+)?(?:[\w-]+\s+){0,4}?(?:exchange|conversion)\s+rate\b(?=[^.!\n]{0,40}?\b(?:today|now|ringgit|myr|dollars?|usd|yuan|rmb|euros?|yen|pounds?)\b)|\b(?:today['’]?s|current|latest)\s+(?:exchange|conversion)\s+rate\b|\b(?:dollars?|usd|ringgit|myr|euros?|eur|yuan|rmb|cny|pounds?|gbp|yen|sgd|bitcoin)\s+(?:to|in|into|vs|against)\s+(?:the\s+)?(?:us\s+)?(?:dollars?|usd|ringgit|rm|myr|euros?|eur|yuan|rmb|cny|pounds?|gbp|yen|sgd)\b|\b(?:stock|share|gold|oil|bitcoin)\s+price\b", NoCase),
        TransportZh = new(@"(?:巴士|公交|公车|地铁|轻轨|火车|高铁|飞机|航班|校车|班车|大巴|轮渡|渡轮|LRT|MRT|KTM|ETS)(?!票|站|卡)[^，,。\n]{0,8}?(?:几点|什么时候|啥时候|多久一[班趟]|多久来|还有吗|几分钟[一后])|(?:末班|首班|下一[班趟])车?[^，,。\n]{0,8}?(?:几点|什么时候|啥时候)|(?:几点|什么时候)(?:有|来)[^，,。\n]{0,8}?(?:巴士|公交|公车|地铁|火车|高铁|校车|班车)"
                + @"|(?:巴士|公交车?|公车|地铁|轻轨|火车|高铁|飞机|航班|校车|班车|大巴|轮渡|渡轮|LRT|MRT|KTM|ETS)(?!票|站|卡)[^，,。\n]{0,8}?(?:准不准[点时]|准[点时](?:吗|么)|晚点|误点|延误|停运|停开|开不开|挤不挤|(?:来|到|开|走|取消)了?(?:吗|么|没有?))|堵不堵|塞不塞车?|(?:堵|塞)车?(?:吗|么|没有?)\s*[？?]*\s*$|路况", NoCase),
        TransportEn = new(@"\b(?:when|what\s+time)(?:['’]s|\s+(?:is|are|does|do|will))\s+(?:the\s+)?(?:next|last|first|earliest|latest)\s+(?:[\w-]+\s+)?(?:bus(?:es)?|train|flight|shuttle|ferry|tram|lrt|mrt|metro|subway)\b|\b(?:when|what\s+time)\s+(?:does|do|is|will)\s+(?:the\s+)?(?:bus|train|shuttle|ferry|lrt|mrt)\s+(?:to|from|come|leave|arrive|go|run|here|there)\b|\b(?:bus|train|shuttle|ferry)\s+(?:schedule|timetable|times)\b(?=\s*(?:to|from|for|today|tomorrow|\?|$))"
                + @"|\b(?:is|are|will|has|have)\s+(?:the|my|our|this|that|today['’]?s)\s+(?:[\w-]+\s+){0,2}?(?:bus(?:es)?|trains?|flights?|shuttles?|ferry|lrt|mrt|ktm|metro|subway|tram|plane)\s+(?:to\s+\w+\s+)?(?:be\s+|been\s+|still\s+|already\s+)*(?:on\s+time|late|delayed|running|cancell?ed|coming|here|full|packed|crowded|gone|left|arrived|early)\b"
                + @"|\b(?:how|what)(?:['’]?s|\s+is)\s+(?:the\s+)?traffic\b|\bis\s+there\s+(?:a\s+|any\s+|much\s+|heavy\s+|bad\s+)*(?:traffic(?:\s+jam)?|jam)\b", NoCase),
        PriceZh = new(@"(?:现在|今天|最新|目前|一[张台部个])[^，,。\n]{0,8}?(?:多少钱|什么价|啥价)|(?:iphone|苹果手机|手机|电脑|平板|ipad|macbook|机票|车票|电影票|显卡|房租)[^，,。\n]{0,8}?(?:多少钱|什么价|啥价|贵不贵)", NoCase),
        PriceEn = new(@"\bhow\s+much\s+(?:is|are|does|do)\s+(?:an?\s+|the\s+)?(?:(?:new|latest|cheapest|used|return)\s+)*(?:iphones?|ipads?|macbooks?|laptops?|(?:movie|cinema|train|bus|plane|flight)\s+tickets?|flights?|phones?|playstation|graphics\s+cards?)\b", NoCase),
        ScoreZh = new(@"(?:昨天|昨晚|今天|今晚|上周|周[一二三四五六日天]|刚才|世界杯|欧冠|英超|中超|NBA|奥运)[^，,。\n]{0,8}?(?:球赛|比赛|决赛|半决赛|足球|篮球|世界杯|欧冠|英超|中超|NBA|总决赛)?[^，,。\n]{0,6}?(?:谁赢|哪[队个]队?赢|比分|几比几)|谁赢了(?:昨天|昨晚|今天|今晚|世界杯|欧冠|英超)", NoCase),
        ScoreEn = new(@"\bwho\s+(?:won|is\s+winning)\s+(?:the\s+)?(?:[\w-]+\s+){0,3}?(?:match|game|final|semi-?final|race|cup|derby|grand\s+prix)\b|\bwhat(?:['’]?s|\s+is|\s+was)\s+the\s+(?:final\s+)?score\s+(?:of|in|last|yesterday|today|now)\b", NoCase),
        FromOwn = new(@"我的|我们?的|老师|导师|学校(?:有|发)|邮件|邮箱|通知|课程?(?:群|网)|资料|讲义|课件|日历|\b(?:my\s+(?:lecturer|supervisor|teacher|calendar|mail|notes|slides)|e-?mails?|inbox|lecture|notes|slides|notice|calendar|materials?)\b", NoCase);

    // 12-25: what only somebody else can know. The built-in said "the parcel has arrived", "Sam is free on Monday", "your phone is in your pocket".
    // 「圣诞节有空吗」, 「考完有空吗」 are about the student: only a word that begins like a name is one
    private const string SurnameZh = "[王李张刘陈杨黄赵吴徐孙朱胡郭何高林罗郑梁谢宋唐许韩冯邓曹彭曾肖田董袁潘蒋蔡余杜叶程苏魏吕丁任沈姚卢姜崔钟谭陆汪范廖贾夏韦付邹孟熊秦邱江尹薛闫段雷侯龙史陶黎贺顾毛郝龚邵钱严覃戴莫孔汤温康施樊葛邢齐易乔伍庞颜倪庄聂章鲁岳]",
        NoNameEn = @"(?:it|this|that|there|the|a|an|my|our|your|i|we|you|every\w*|any\w*|some\w*|no\w*|\w+day|today|tomorrow|tonight|now|class|group|all|christmas|easter|new|year|jan\w*|feb\w*|march|april|may|june|july|aug\w*|sept\w*|oct\w*|nov\w*|dec\w*|next|last|parking|entry|lunch|dinner|breakfast|brunch|wi-?fi|internet|food|help|printing|coffee|admission|registration|delivery|shipping|transport|software|version"
            + @"|morning|afternoon|evening|night|noon|weekend|week|time|work|school|campus|parcel|rain|snow|winter|summer|spring|autumn|semester|badminton|football|basketball|yoga|gym)";

    private const string DayOrHourZh = @"(?:" + DayZh + @"|(?:早上|上午|中午|下午|晚上)?[\d一二三四五六七八九十两]{1,3}点半?(?:以后|之后|以前|之前)?|的|都|到底|是不是|到时候|应该|[，,\s])*",
        WhoZh = @"(?<who>(?!我们?(?!的?[\u4e00-\u9fff]{0,3}(?:老师|教授|导师|同学|室友|舍友|朋友|组长|组员|妈|爸|哥|姐|弟|妹))|咱|你|您|自己|大家|那|这|有|还|会|都|是|问|给|跟|和|约|请|让|叫|帮|替|写|周[一二三四五六日天末]|今[天晚早]|明[天晚早]|后天|下[周个午]|上[周个午]|星期|礼拜|早上|晚上|中午|现在|几|什么|哪|教室|房间|时间|日历|安排)(?:我们?的?)?"
            + @"(?:[\u4e00-\u9fff]{0,3}(?:老师|教授|导师|讲师|助教|同学|学长|学姐|师兄|师姐|室友|舍友|朋友|组长|组员|队友|妈妈?|爸爸?|哥哥?|姐姐?|弟弟?|妹妹?|老板|医生|教练)|他们?|她们?|谁|[小老阿][\u4e00-\u9fff]|[A-Za-z]{2,12}|" + SurnameZh + @"(?:(?![天晚早午周点号月日哪几排课会室馆场店楼院赛考])[\u4e00-\u9fff]){1,2})\s*)",
        ThingZh = @"(?:手机|身份证|学生证|校园卡|饭卡|银行卡|护照|车?钥匙|钱包|雨?伞|耳机|充电(?:器|线|宝)|书包|水杯|水壶|眼镜|[Uu优]盘|(?:笔记本)?电脑|平板|手表|外套|帽子)",
        ThingEn = @"(?:phone|(?:id|ic|student|matric|bank)\s+card|passport|keys?|wallet|purse|umbrella|earphones?|headphones?|airpods|charger|bag|backpack|(?:water\s+)?bottle|glasses|laptop|tablet|usb(?:\s+(?:stick|drive))?|watch|jacket|cap|hat)s?",
        WhoEn = @"(?<who>(?:my|our|the)\s+(?:\w+\s+)?(?:lecturer|professor|prof|teacher|tutor|supervisor|ta|friends?|room\s?mates?|house\s?mates?|class\s?mates?|team\s?mates?|group\s?(?:mates?|members?)|leader|mum|mom|dad|mother|father|brother|sister|boss|doctor|coach)|(?:dr|prof|mr|ms|mrs|miss)\.?\s+\w+|he|she|they|(?!" + NoNameEn + @"\b)[a-z]{2,14})";

    private static readonly Regex
        PersonZh = new(@"^(?!\s*(?:那么?|这)[天晚早个周])" + LeadZh + WhoZh + DayOrHourZh + @"(?:(?:有没有(?:空(?!位|调|格|白)|时间)|在不在(?:家|学校|办公室|宿舍)?|忙不忙|来不来)\s*[？?。]*\s*$|(?:有空(?!位|调|格|白)|有时间|得空|在(?:家|学校|办公室|宿舍)?|(?:会|要)?来)(?:吗|么|嘛|没有?|不)(?:啊|呀|呢)?\s*[？?。]*\s*$)|" + LeadZh + @"谁" + DayOrHourZh + @"(?:有空|有时间|在)\s*[？?]*\s*$", NoCase),
        PersonEn = new(LeadEn + @"(?:is|are|will)\s+" + WhoEn + @"\s+(?:be\s+|also\s+|still\s+)*(?:free|available|busy|around|coming|in\s+(?:the|his|her|their)\s+office|in(?=\s+(?:" + WhenEn + @")|\s*\?*\s*$)|at\s+(?:home|work)|on\s+campus)(?:\s+(?:" + WhenEn + @"|(?:at|after|before)\s+\d{1,2}(?::\d{2})?\s*(?:am|pm)?|morning|afternoon|evening))*\s*\?*\s*$|" + LeadEn + @"who(?:['’]?s|\s+is)\s+(?:free|available)\b(?:\s+" + WhenEn + @")*\s*\?*\s*$", NoCase),
        ParcelZh = new(@"(?:快递|包裹|外卖)[^，,。\n]{0,8}?(?:到(?:了)?(?:吗|没|哪)|在哪|什么时候(?:能)?(?:到|来|送)|几点(?:能)?(?:到|来|送)|来了(?:吗|没)|发货了(?:吗|没)|还没到)", NoCase),
        ParcelEn = new(@"\b(?:has|is|did|when\s+(?:will|does|is)|where(?:['’]?s|\s+is))\s+(?:my|the|our)\s+(?:\w+\s+)?(?:parcel|package|delivery|food\s+order)s?\b[^.!\n]{0,30}\s*$", NoCase),
        LostZh = new(LeadZh + @"(?:你(?:有没有)?(?:看[到见])了?)?(?:我们?|咱)?的?" + ThingZh + @"[^，,。\n]{0,4}?(?:放|丢|落|忘|掉|搁)?在?(?:哪|什么地方)(?:里|儿|了|呢|啊|吗)*\s*[？?]*\s*$|谁(?:把|拿|用|借|动)[^，,。\n]{0,4}我的?" + ThingZh + @"|你(?:有没有)?看[到见]了?我的?" + ThingZh, NoCase),
        LostEn = new(@"\bwhere(?:['’]?s|\s+is|\s+are|\s+did\s+i\s+(?:put|leave)|\s+have\s+i\s+(?:put|left))\s+my\s+(?:\w+\s+)?" + ThingEn + @"\s*\?*\s*$|\bwho\s+(?:took|has|borrowed|used|stole)\s+my\s+(?:\w+\s+)?" + ThingEn + @"|\bhave\s+you\s+seen\s+my\s+(?:\w+\s+)?" + ThingEn, NoCase),
        CrowdZh = new(PlaceZh + @"[^，,。\n]{0,8}?(?:多少(?:个)?人|几个人|人多(?:不多|吗|么)|人少吗|挤(?:不挤|吗)|(?:还)?有(?:没有)?(?:空)?[位座](?:子|置)?(?:了)?(?:吗|没有?|么|\s*[？?])|满了(?:吗|没)|(?:要|用)(?:不要|不用)?排队(?:吗|么|\s*[？?]))", NoCase),
        CrowdEn = new(@"\b(?:is|are|will)\s+the\s+(?:\w+\s+)?" + PlaceEn + @"\s+(?:be\s+|very\s+|still\s+|too\s+|so\s+)*(?:crowded|busy|packed|full|empty|quiet)\b|\b(?:any|are\s+there(?:\s+any)?|is\s+there\s+(?:any|a))\s+(?:free\s+|empty\s+)?(?:seats?|spaces?|tables?)\s+(?:left\s+|free\s+)?(?:in|at)\s+the\s+(?:\w+\s+)?" + PlaceEn
                + @"|\bhow\s+many\s+people\s+(?:are|is)\s+(?:there\s+)?(?:in|at|inside)\s+the\s+(?:\w+\s+)?" + PlaceEn + @"|\b(?:is\s+there\s+(?:a\s+|any\s+|much\s+of\s+a\s+)?(?:long\s+|big\s+)?(?:queue|line|wait)|how\s+long\s+is\s+the\s+(?:queue|line|wait))\s+(?:at|in|for)\s+the\s+(?:\w+\s+)?" + PlaceEn, NoCase),
        MenuZh = new(@"(?:食堂|饭堂|餐厅|咖啡[店馆厅]|奶茶店)[^，,。\n]{0,6}?(?:吃什么|有(?:什么|啥)(?:菜|吃的?|好吃的?|喝的?)?|卖(?:什么|啥)|(?:的)?菜单(?:是什么)?)\s*[？?]*\s*$", NoCase),
        MenuEn = new(@"\bwhat(?:['’]?s|\s+is|\s+are\s+they\s+serving|\s+do(?:es)?\s+(?:they|it)\s+(?:have|serve))\b[^.!\n]{0,20}?\b(?:for\s+(?:lunch|dinner|breakfast)|on\s+the\s+menu|to\s+eat)\b[^.!\n]{0,20}?\b(?:at|in)\s+the\s+(?:\w+\s+)?" + PlaceEn + @"|\bwhat(?:['’]?s|\s+is)\s+the\s+(?:cafeteria|canteen|caf[eé])\s+(?:serving|menu)\b", NoCase),
        NearbyZh = new(@"(?:附近|周边|周围|学校旁边|离我最近)[^，,。\n]{0,10}?(?:有什么|有啥|有没有|有哪些|哪里有|哪儿有|哪有|在哪)[^，,。\n]{0,10}\s*[？?]*\s*$|最近的(?:" + PlaceZh + @"|厕所|洗手间|提款机|取款机|ATM|车站|地铁站)[^，,。\n]{0,4}?(?:在哪|怎么走)|哪(?:里|儿)?有(?:好吃的|提款机|取款机|ATM|" + PlaceZh + @")\s*[？?]*\s*$", NoCase),
        // 「图书馆在几楼」 was told the task 「还图书馆的书」 (12-25)
        WhereZh = new(LeadZh + @"(?:(?:我们?)?(?:学校|校园|大学)的?)?(?:" + PlaceZh + @"|(?:[A-Za-z]{0,2}-?\d{2,4}|第?[一二三四五六七八九十\d]{1,2}号?)(?:教室|实验室|会议室|讲堂|教学楼|楼)|(?:教学|行政|实验|宿舍)楼|宿舍)(?:是)?(?:在)?(?:几楼|第?几层|哪一?层|哪一?[栋座幢](?:楼)?|哪个(?:校区|楼|地方|位置)|哪里|哪儿|哪|什么(?:地方|位置)|怎么(?:走|去))(?:啊|呀|呢)?\s*[？?]*\s*$", NoCase),
        WhereEn = new(LeadEn + @"(?:(?:which|what)\s+(?:floor|building|level|block|campus)\s+is|where(?:['’]?s|\s+is)|how\s+do\s+(?:i|we)\s+(?:get|go)\s+to)\s+(?:the\s+|our\s+)?(?:(?:campus|university|main|school)\s+)?(?:" + PlaceEn + @"|(?:room|lab|block|building|hall|lecture\s+hall)\s+[a-z]?-?\d{1,4}[a-z]?|[a-z]\d{3})(?:\s+(?:on|in|at))?\s*\?*\s*$", NoCase),
        NearbyEn = new(@"^\W*(?:any|is\s+there|are\s+there|where|what|which|do\s+you\s+know)\b[^.!\n]{0,50}?\b(?:near\s?by|near\s+(?:here|me|us|campus)|around\s+(?:here|campus)|close\s+to\s+(?:here|me|campus))\s*\?*\s*$|\bnearest\s+(?:\w+\s+)?(?:" + PlaceEn + @"|atm|toilet|restroom|bus\s+stop|station)\b", NoCase),
        // 「没有网能用吗」, 「断网了还能用吗」 ask about the program, not whether the network somewhere works (walk of 029887b1, 12-25)
        StateZh = new(@"(?:(?:学校|宿舍|校园|图书馆|教室|这里)的?)?(?<!没有?|[断无离]|不[联连用]|没[联连])(?:校园网|网络?|wi-?fi|门户网?站?|官网|电梯|空调|打印机|复印机|投影仪?|洗衣机|烘干机|饮水机|售货机|热水器?|停车场|大门|后门|厕所)[^，,。\n]{0,6}?(?:(?:修好|坏|断|停|通|恢复|好)了?(?:没有?|吗|么)|(?:是不是|有没有)(?:又)?(?:坏|断|停|修好|恢复|开)了?|能用(?:吗|么|了没)|能不能用|开着(?:吗|么)|卡不卡|卡吗)|(?:学校|宿舍|楼里|今天)[^，,。\n]{0,4}?(?:停[水电](?:了)?(?:吗|么|没)|(?:来|有)[水电]了?(?:吗|么|没))", NoCase),
        StateEn = new(LeadEn + @"(?:is|are|has|have)\s+(?:the|my|our)\s+(?:[\w-]+\s+){0,2}?(?:wi-?fi|internet|network|portal|website|web\s?site|e-?learning|moodle|lift|elevator|escalator|air-?con(?:ditioning|ditioner)?|printer|copier|projector|power|electricity|water|hot\s+water|toilet|washing\s+machine|dryer|vending\s+machine|door|gate|road|car\s?park|atm|lights?)s?\b[^.!,\n]{0,24}?\b(?:down|up|working|broken|fixed|repaired|back|out|on|off|open|closed|slow|available|blocked|flooded|cut|locked)\b(?:\s+(?:again|yet|now|already|today|tonight|on\s+campus|in\s+(?:the\s+|my\s+|our\s+)?\w+(?:\s+\w+)?))*\s*\?*\s*$", NoCase),
        // whether something of the school is out, up or marked: 「成绩出来了吗」, "did the lecturer upload the slides"
        OutZh = new(@"(?:成绩|分数|绩点|考试(?:时间)?(?:表|安排)|时间表|课表|考场|座位表|课件|讲义|PPT|录播|答案|作业|报告|论文|考卷|试卷|卷子|题目|名单|反馈|评语)[^，,。\n]{0,4}?(?:出来?|公布|发布|发(?:下来|出来|布)?|上传|放(?:出来|上来|上去)|贴出来?|批改?|(?<!能|可以|可不可以|想|要|需要)改(?!时间|期|到|成|日|个|一)|更新|打分)(?:好|完|出来|下来|上去)?了?(?:吗|没有?|么)\s*[？?。]*\s*$"
                + @"|(?:老师|教授|导师|讲师|助教|学校|教务处?|学院|系里)[^，,。\n]{0,8}?(?:上传|发(?:布|下来)?|放|批改?|改(?!时间|期|到|成)|更新|贴)(?:好|完)?了?[^，,。\n]{0,10}?(?:课件|讲义|PPT|录播|答案|作业|报告|卷子|试卷|资料|成绩|分数)?[^，,。\n]{0,4}?(?:吗|没有?|么)\s*[？?。]*\s*$", NoCase),
        OutEn = new(LeadEn + @"(?:is|are|was|were|has|have|did|do|does)\s+(?:(?:my|our|the|any|your)\s+)?(?:[\w-]+\s+){0,3}?(?:results?|grades?|marks?|scores?|timetables?|slides?|notes|recordings?|solutions?|answers?(?:\s+keys?)?|feedback|assignments?|homework|exams?|quiz(?:zes)?|tests?|mid-?terms?|finals?|reports?|rubrics?|papers?|scripts?|seating\s+plans?|name\s+lists?)(?:\s+\d{1,2})?\s+(?:been\s+|come\s+|get\s+|got\s+|already\s+|still\s+|now\s+|all\s+)*(?:out|released|published|posted|uploaded|announced|up|graded|marked|returned|given\s+back)\b(?:\s+(?:yet|already|now|today|again|on\s+(?:the\s+)?\w+))*\s*\?*\s*$"
                + @"|" + LeadEn + @"(?:has|have|did)\s+(?:the|my|our|dr|prof|mr|ms|mrs)\.?\s+(?:\w+\s+){0,2}?(?:already\s+)?(?:upload|post|release|publish|share|put\s+up|grade|mark|return|give\s+back)(?:ed|d|en)?\b[^.!,\n]{0,40}\?*\s*$", NoCase),
        NotFiles = new(@"邮件|邮箱|日历|\b(?:e-?mails?|inbox|calendar)\b", NoCase),
        OutWord = new(@"公布|发布|出来|上传|出分|\b(?:released?|published?|announced?|uploaded?|posted|available|out)\b", NoCase),
        InFiles = new(@"邮件|邮箱|通知|课程?(?:群|网)|资料|讲义|课件|日历|\b(?:e-?mails?|inbox|notes|slides|notice|calendar|materials?)\b", NoCase);

    private static readonly string[] SameThing = ["成绩|分数|绩点|results?|grades?|marks?|scores?", "考试(?:时间)?(?:表|安排)|时间表|课表|timetables?", "课件|讲义|PPT|slides?|notes", "答案|solutions?|answers?", "作业|assignments?|homework", "报告|论文|reports?|papers?", "考卷|试卷|卷子|scripts?"];

    /// <summary>What of the school's is asked about, in both languages: 「成绩」 and "results".</summary>
    public static Regex? Asked(string sentence) => SameThing.FirstOrDefault(t => Regex.IsMatch(sentence, t, NoCase)) is { } thing ? new Regex(thing, NoCase) : null;

    /// <summary>A text says that this thing comes out, or that it is out.</summary>
    public static bool TellsOf(Regex thing, string text) => thing.IsMatch(text) && OutWord.IsMatch(text);

    private static readonly string[] SamePlace = ["图书馆|library", "食堂|饭堂|cafeteria|canteen", "健身房|gym", "校医院|校医室|医务室|诊所|clinic", "游泳馆|游泳池|泳池|pool", "打印店|文印店|print(?:ing)? shop", "体育馆|sports? (?:hall|centre|center|complex)", "银行|bank", "教务处|registry|registrar"];

    /// <summary>The place that was asked about, in both languages: the mails of a university are often in English when the question is not.</summary>
    public static Regex? Place(string sentence) => Regex.Match(sentence, sentence.Any(SearchTerms.IsCjk) ? PlaceZh : PlaceEn, NoCase) is { Success: true } m
        ? new Regex(SamePlace.FirstOrDefault(p => Regex.IsMatch(m.Value, "^(?:" + p + ")", NoCase)) ?? Regex.Escape(m.Value), NoCase) : null;

    /// <summary>Whose time was asked for: 「小林」, "Sam".</summary>
    public static string Who(string sentence) => (sentence.Any(SearchTerms.IsCjk) ? PersonZh : PersonEn).Match(sentence) is { Success: true } m ? Regex.Replace(m.Groups["who"].Value.Trim(), @"^(?:我们?的?|my\s+|our\s+|the\s+)", string.Empty, NoCase) : string.Empty;

    /// <summary>What the sentence asks to be looked up now; None for everything a file, a mail, the calendar or a model can answer.</summary>
    public static Topic Read(string? sentence)
    {
        var said = (sentence ?? string.Empty).Trim();
        if (said.Length is < 2 or > 80 || said.Contains('\n')) return Topic.None;
        if (ClockZh.IsMatch(said) || ClockEn.IsMatch(said)) return Topic.Clock;
        if (TopSearch.IsMatch(said)) return Topic.News;   // "…是什么" is no definition here
        if (NotNow.IsMatch(said) || InFiles.IsMatch(said)) return Topic.None;
        var ofOthers = PersonZh.IsMatch(said) || PersonEn.IsMatch(said) ? Topic.Person : ParcelZh.IsMatch(said) || ParcelEn.IsMatch(said) ? Topic.Parcel : LostZh.IsMatch(said) || LostEn.IsMatch(said) ? Topic.Thing
            : CrowdZh.IsMatch(said) || CrowdEn.IsMatch(said) ? Topic.Crowd : MenuZh.IsMatch(said) || MenuEn.IsMatch(said) ? Topic.Menu : NearbyZh.IsMatch(said) || NearbyEn.IsMatch(said) ? Topic.Nearby : WhereZh.IsMatch(said) || WhereEn.IsMatch(said) ? Topic.Place : StateZh.IsMatch(said) || StateEn.IsMatch(said) ? Topic.State : Topic.None;
        if (ofOthers != Topic.None) return ofOthers;
        if (FromOwn.IsMatch(said)) return Topic.None;
        return WeatherZh.IsMatch(said) || WeatherEn.IsMatch(said) || AirZh.IsMatch(said) || AirEn.IsMatch(said) || ShortOf(said) == Topic.Weather ? Topic.Weather
            : HoursZh.IsMatch(said) || HoursEn.IsMatch(said) ? Topic.Hours
            : NewsZh.IsMatch(said) || NewsEn.IsMatch(said) ? Topic.News
            : RateZh.IsMatch(said) || RateEn.IsMatch(said) ? Topic.Rate
            : TransportZh.IsMatch(said) || TransportEn.IsMatch(said) ? Topic.Transport
            : ScoreZh.IsMatch(said) || ScoreEn.IsMatch(said) ? Topic.Score
            : PriceZh.IsMatch(said) || PriceEn.IsMatch(said) ? Topic.Price : Topic.None;
    }

    /// <summary>「成绩出来了吗」, "are the slides up": asked after everything else, and not of what the rules for the student's own course take.</summary>
    public static bool AsksWhetherOut(string sentence)
    {
        var said = sentence.Trim();
        return said.Length is >= 4 and <= 80 && !said.Contains('\n') && !NotNow.IsMatch(said) && !NotFiles.IsMatch(said) && !OwnCourse.Asks(said) && (OutZh.IsMatch(said) || OutEn.IsMatch(said) || SeeZh.IsMatch(said) || SeeEn.IsMatch(said));
    }

    // 「成绩在哪看」, "where do i check my results": the school's own pages have them (12-26: it was told how the course is graded)
    private static readonly Regex SeeZh = new(@"^(?:我|请问|那么?|[，,\s])*(?:的)?(?:期末|期中|考试|小测|这学期|上学期)?(?:的)?(?:成绩|分数|绩点|成绩单)(?:要|可以|能)?(?:在|去|到|上)?(?:哪里?|哪儿|什么地方)(?:能|可以)?(?:看|查|找)(?:到|得到)?(?:呢|啊|呀)?\s*[？?。]*$|^(?:我|请问|那么?|[，,\s])*(?:怎么|如何)(?:看|查)(?:到)?(?:我的)?(?:期末|期中|考试)?(?:的)?(?:成绩|分数|绩点)\s*[？?。]*$", NoCase),
        SeeEn = new(LeadEn + @"where\s+(?:can|do|should|could)\s+(?:i|we)\s+(?:see|check|find|get|view|look\s+up)\s+(?:my|our|the)\s+(?:exam\s+|final\s+|quiz\s+|test\s+)?(?:results?|grades?|marks?|scores?|transcript|gpa|cgpa)\s*\?*\s*$", NoCase);

    private static readonly Regex ShortZh = new(@"^\s*(?:那么?|还有)?\s*(?:" + DayZh + @"的?)?(?<n>天气|气温|公交车?|巴士|公车|地铁|火车|高铁|校车|航班|" + PlaceZh + @"|新闻|汇率|快递|包裹|外卖)\s*(?:呢|怎么样)\s*[？?]*\s*$", NoCase),
        ShortEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then)[,\s]+)*(?:(?:what|how)\s+about\s+)?(?:the\s+|my\s+)?(?<n>weather|temperature|bus|train|flight|shuttle|lrt|mrt|traffic|" + PlaceEn + @"|news|exchange\s+rate|parcel|package)(?:\s+" + WhenEn + @")*\s*\?*\s*$", NoCase),
        OfWeather = new(@"天气|气温|weather|temperature", NoCase), OfTravel = new(@"公交|巴士|公车|地铁|火车|高铁|校车|航班|\b(?:bus|train|flight|shuttle|lrt|mrt|traffic)\b", NoCase), OfNews = new(@"新闻|\bnews\b", NoCase),
        OfRate = new(@"汇率|\brate\b", NoCase), OfParcel = new(@"快递|包裹|外卖|\b(?:parcel|package)\b", NoCase);

    /// <summary>"and the bus?", 「那公交呢」 right after a question of this kind: what it is about. The weather is asked that way at any time.</summary>
    public static Topic ShortOf(string sentence)
    {
        if (sentence.Length > 40 || (ShortZh.Match(sentence) is { Success: true } zh ? zh : ShortEn.Match(sentence)) is not { Success: true } m) return Topic.None;
        var n = m.Groups["n"].Value;
        return OfWeather.IsMatch(n) ? Topic.Weather : OfTravel.IsMatch(n) ? Topic.Transport : OfNews.IsMatch(n) ? Topic.News : OfRate.IsMatch(n) ? Topic.Rate : OfParcel.IsMatch(n) ? Topic.Parcel : Topic.Hours;
    }

    private static readonly Regex AnotherDay = new(@"^\s*(?:那么?)?\s*" + DayZh + @"\s*(?:呢)?\s*[？?]*\s*$|^\W*(?:and\s+|what\s+about\s+|how\s+about\s+)+(?:the\s+)?" + WhenEn + @"\s*\?*\s*$", NoCase);

    /// <summary>「那明天呢」 right after a question on the weather.</summary>
    public static bool OnlyAnotherDay(string sentence) => sentence.Length <= 30 && AnotherDay.IsMatch(sentence);
}

public sealed partial class CogniCustosRuntime
{
    /// <summary>What was asked last that would have to be looked up now; 「那明天呢」 leans on it.</summary>
    private (LiveAsk.Topic Topic, int Turn)? _liveAsked;

    /// <summary>The weather, the news, when a place closes: said to be out of reach, unless something of the student's own names it. Null for every other sentence.</summary>
    private async Task<ChatReply?> LiveAsync(string message, CancellationToken ct)
    {
        var topic = LiveAsk.Read(message);
        if (topic == LiveAsk.Topic.None && _liveAsked is (LiveAsk.Topic.Weather, var turn) && _turnNo - turn == 1 && LiveAsk.OnlyAnotherDay(message)) topic = LiveAsk.Topic.Weather;
        if (topic == LiveAsk.Topic.None && _liveAsked is var (_, at) && _turnNo - at == 1) topic = LiveAsk.ShortOf(message.Trim());
        if (topic == LiveAsk.Topic.None && LiveAsk.AsksWhetherOut(message) && !PortalTools.IsPortalQuestion(message)) topic = LiveAsk.Topic.Out;
        if (topic == LiveAsk.Topic.None) return null;
        List<string> withThem = [];
        List<(string Line, string Source)> inFiles = [];
        var mails = 0;
        if (topic == LiveAsk.Topic.Out)
        {
            if (LiveAsk.Asked(message) is { } thing)
            {
                // a notice that was imported may say when: its line is quoted
                var noun = thing.Match(message).Value;
                List<KnowledgeHit> hits = [];
                foreach (var word in message.Any(SearchTerms.IsCjk) ? new[] { "公布", "发布", "出来" } : ["released", "announced", "published", "posted"])
                    if (hits.Count < 8) hits.AddRange(await Knowledge.SearchAsync(noun + " " + word, 3, ct).ConfigureAwait(false));
                foreach (var hit in hits)
                    if (inFiles.Count < 2 && Regex.Split(hit.Text ?? hit.Snippet, @"\n|(?<=[。！？])|(?<=[.!?])\s+(?=[A-Z])").Select(l => l.Trim()).FirstOrDefault(l => l.Length is > 6 and < 220 && LiveAsk.TellsOf(thing, l)) is { } quoted && !inFiles.Any(f => f.Line == quoted))
                        inFiles.Add((quoted, hit.Source));
                withThem = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => LiveAsk.TellsOf(thing, a.Title)).Select(a => a.Line).Take(3).ToList();
                mails = Mail.Recent(FrameClock().Date.AddDays(-30), FrameClock().Date, 300).Count(m => LiveAsk.TellsOf(thing, m.Subject + "\n" + m.Preview + "\n" + m.Evidence));
            }
        }
        else if (topic is not (LiveAsk.Topic.Clock or LiveAsk.Topic.Weather))
        {
            var ahead = await AheadAsync(ct).ConfigureAwait(false);
            // 「去机场的巴士几点」 with 「坐巴士去机场」 in the calendar; a task like 「买火车票」 has no train in it
            if (topic == LiveAsk.Topic.Transport ? ahead.Any(a => !a.Task && NamedIn(message, a.Title, strict: false) > 0) : SaidWhole(message, ahead.Select(a => a.Title).ToList()).Count > 0) return null;
            // a mail that was read may say when the library closes, when the lecturer is in, or that the parcel is there: it is pointed to, no model reads it out
            var about = topic == LiveAsk.Topic.Parcel ? LaParcel : topic == LiveAsk.Topic.Person ? LaOffice : LiveAsk.Place(message);
            if (about is not null) mails = Mail.Recent(FrameClock().Date.AddDays(-30), FrameClock().Date, 300).Count(m => about.IsMatch(m.Subject + "\n" + m.Preview + "\n" + m.Evidence));
            if (await InMaterialsAsync(message, ct).ConfigureAwait(false)) return null;
            if (topic == LiveAsk.Topic.Person && LiveAsk.Who(message) is { Length: > 1 } who)
                withThem = ahead.Where(a => a.Title.Contains(who, StringComparison.OrdinalIgnoreCase)).Select(a => a.Line).Take(3).ToList();
        }

        _liveAsked = (topic, _turnNo);
        var told = FrameMessages.T259(topic, FrameClock());
        // "which day is the dentist", then "what time is it?": the clock, and the one thing just told of once more
        if (topic == LiveAsk.Topic.Clock && _turnNo - _listedTurn <= 1 && _dayListed is [var line] && DetailAlone.IsMatch(message.Trim()))
            told += "\n" + PromptLanguage.A($"刚才说的那条：{line}。", $"The one from just now: {line}.", $"Yang tadi: {line}.");
        if (withThem.Count > 0) told += "\n" + PromptLanguage.A("你的日历里提到的有：", topic == LiveAsk.Topic.Out ? "In your calendar about it: " : "In your calendar with that name: ", topic == LiveAsk.Topic.Out ? "Dalam kalendar anda tentang perkara itu: " : "Dalam kalendar anda dengan nama itu: ") + string.Join(PromptLanguage.A("；", "; ", "; "), withThem) + PromptLanguage.A("。", ".", ".");
        foreach (var (said, source) in inFiles)
            told += "\n" + PromptLanguage.A($"你的资料《{source}》里写着：{said}", $"Your material \"{source}\" says: {said}", $"Bahan anda \"{source}\" menyatakan: {said}");
        if (mails > 0) told += "\n" + DayMessages.T127(mails);
        return new ChatReply(told, []) { ByProgram = true };
    }

    private static readonly Regex LaParcel = new(@"快递|包裹|取件|\b(?:parcel|package|delivery)\b", Loose), LaOffice = new(@"办公室|答疑|面谈|不在校|出差|\b(?:in\s+(?:the|my)\s+office|consultation|office\s+hours?|on\s+leave|out\s+of\s+(?:the\s+)?office)\b", Loose);
}

public static partial class FrameMessages
{
    /// <summary>12-25: what would have to be looked up now is not made up.</summary>
    public static string T259(LiveAsk.Topic topic, DateTime now)
    {
        if (topic == LiveAsk.Topic.Clock)
            return PromptLanguage.A($"现在是 {now:HH:mm}，{Day(now)}。", $"It is {now:HH:mm}, {Day(now)}.", $"Sekarang pukul {now:HH:mm}, {Day(now)}.");
        var (zh, en, ms) = topic switch
        {
            LiveAsk.Topic.Weather => ("天气我查不到", "I can't look up the weather", "Saya tidak dapat menyemak cuaca"),
            LiveAsk.Topic.Hours => ("那里几点开门、几点关门，我查不到", "I can't look up when that place opens or closes", "Saya tidak dapat menyemak waktu buka dan tutup tempat itu"),
            LiveAsk.Topic.News => ("新闻我查不到", "I can't look up the news", "Saya tidak dapat menyemak berita"),
            LiveAsk.Topic.Rate => ("现在的汇率和行情我查不到", "I can't look up today's rates", "Saya tidak dapat menyemak kadar semasa"),
            LiveAsk.Topic.Transport => ("车次和时刻我查不到", "I can't look up bus, train or flight times", "Saya tidak dapat menyemak waktu bas, kereta api atau penerbangan"),
            LiveAsk.Topic.Person => ("别人有没有空、来不来、在不在，我查不到", "I can't tell whether somebody else is free, coming or there", "Saya tidak dapat mengetahui sama ada orang lain lapang, akan datang atau berada di situ"),
            LiveAsk.Topic.Parcel => ("快递和外卖到哪了，我查不到", "I can't look up where a parcel or a food order is", "Saya tidak dapat menyemak kedudukan bungkusan atau pesanan makanan"),
            LiveAsk.Topic.Thing => ("东西放在哪，我看不到", "I can't see where your things are", "Saya tidak dapat melihat di mana barang anda"),
            LiveAsk.Topic.Crowd => ("那里现在人多不多、有没有位子，我查不到", "I can't tell how busy that place is", "Saya tidak dapat mengetahui betapa sesaknya tempat itu"),
            LiveAsk.Topic.Menu => ("那里今天有什么吃的，我查不到", "I can't look up what they serve today", "Saya tidak dapat menyemak menu hari ini di tempat itu"),
            LiveAsk.Topic.Out => ("学校那边出没出来、改没改完，我看不到", "I can't see whether that is out or done yet", "Saya tidak dapat melihat sama ada perkara itu sudah keluar atau selesai"),
            LiveAsk.Topic.State => ("那里现在是什么情况，我看不到", "I can't see how things are there now", "Saya tidak dapat melihat keadaan di sana sekarang"),
            LiveAsk.Topic.Nearby => ("附近有什么，我查不到", "I can't look up what is near you", "Saya tidak dapat menyemak tempat yang berdekatan dengan anda"),
            LiveAsk.Topic.Place => ("哪个地方在哪栋楼、哪一层，我查不到", "I can't look up where a building or a room is", "Saya tidak dapat menyemak lokasi bangunan atau bilik"),
            LiveAsk.Topic.Contact => ("别人的邮箱和电话我查不到", "I can't look up somebody's e-mail address or phone number", "Saya tidak dapat menyemak alamat e-mel atau nombor telefon seseorang"),
            LiveAsk.Topic.Score => ("比赛结果我查不到", "I can't look up the result of a match", "Saya tidak dapat menyemak keputusan perlawanan"),
            _ => ("现在的价格我查不到", "I can't look up what it costs now", "Saya tidak dapat menyemak harga semasa")
        };
        var (zh2, en2, ms2) = topic switch
        {
            LiveAsk.Topic.Weather => ("看手机上的天气预报最准。", "The weather app on your phone will tell you.", "Lihat aplikasi cuaca pada telefon anda."),
            LiveAsk.Topic.Hours => ("看门口的告示，或者它自己的网页。", "See the notice at the door or its own web page.", "Lihat notis di pintu atau laman webnya."),
            LiveAsk.Topic.Person => ("直接问对方最准。", "Please ask them.", "Sila tanya mereka."),
            LiveAsk.Topic.Parcel => ("看快递软件或者取件短信。", "See the delivery app or the message it sent you.", "Lihat aplikasi penghantaran atau mesej yang dihantar kepada anda."),
            LiveAsk.Topic.Thing => ("想一想最后一次用它是在哪里。", "Think of where you used it last.", "Cuba ingat kali terakhir anda menggunakannya, dan di mana."),
            LiveAsk.Topic.Crowd => ("去看一眼，或者问问在那边的同学。", "Please look yourself or ask somebody there.", "Sila lihat sendiri atau tanya orang di sana."),
            LiveAsk.Topic.Menu => ("看那里的菜单。", "See the menu there.", "Lihat menu di sana."),
            LiveAsk.Topic.Out => ($"看学校门户，或者点「{InterfaceNames.CheckMail}」看有没有通知。", $"See the portal, or click \"{InterfaceNames.CheckMail}\" to look for a notice.", $"Lihat portal, atau klik \"{InterfaceNames.CheckMail}\" untuk mencari notis."),
            LiveAsk.Topic.State => ("问管这个的办公室，或者在那边的同学。", "Ask the office in charge or somebody who is there.", "Sila tanya pejabat yang bertanggungjawab atau orang di sana."),
            LiveAsk.Topic.Place => ("看学校的地图，或者问那边的人。", "See the campus map or ask somebody there.", "Lihat peta kampus atau tanya orang di sana."),
            LiveAsk.Topic.Contact => ("看课程计划、学习门户，或者那个人发来的邮件。", "See the course plan, the portal, or a mail that person sent you.", "Lihat pelan kursus, portal, atau e-mel yang dihantar oleh orang itu."),
            LiveAsk.Topic.Nearby => ("看手机地图。", "A map app on your phone will show it.", "Lihat aplikasi peta pada telefon anda."),
            LiveAsk.Topic.Transport => ("看车站或者订票软件。", "See the station or the ticket app.", "Semak di stesen atau dalam aplikasi tiket."),
            _ => ("要在网上看。", "Please look it up online.", "Sila semak dalam talian.")
        };
        return PromptLanguage.A($"{zh}：我只看得到你放进来的资料、读到的邮件和你的日历，不会上网去搜。{zh2}",
            $"{en}: I only see the files you added, the mails I have read and your calendar, and I don't search the web. {en2}",
            $"{ms}: saya hanya dapat melihat fail yang anda tambah, e-mel yang telah saya baca dan kalendar anda, dan saya tidak membuat carian di web. {ms2}");
    }
}
