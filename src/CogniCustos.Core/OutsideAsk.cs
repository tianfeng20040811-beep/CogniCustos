using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Real window, 12-24 (W2): "帮我把报告发给老师" was answered "好的，我将把你的线性代数复习报告发给老师。". What happens outside this program, sending, handing in, printing,
/// phoning, booking or buying, it cannot do, so it says so whatever a model would answer. Only what is asked of the assistant: a plan of the student's
/// own ("明天把报告发给老师"), a question about how ("怎么把报告发给老师") and an entry to be put down ("帮我记一下打电话给导师") are not.
/// </summary>
public static class OutsideAsk
{
    public enum Deed { Send, HandIn, Print, Phone, Book, Meet }

    private const RegexOptions NoCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>
    /// What is asked for, and whether the program answers alone. With a day in it, or with something a model can do in the same sentence ("总结一下，再发给老师"),
    /// the turn goes on, and the program adds that this part is left to the student.
    /// </summary>
    /// <param name="naming">The program has just asked what the thing is called: "把报告发给老师" is then its name, not an order.</param>
    private static readonly Regex BareAt = new(@"\bat\s+(?:(?:about|around|roughly|like|maybe)\s+)?\d{1,2}(?::\d{2})?\b|\d\s*点|[一二两三四五六七八九十]点", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static (Deed Deed, bool Alone)? Read(string? sentence, DateTime today, bool naming = false)
    {
        var said = (sentence ?? string.Empty).Trim();
        if (said.Length is 0 or > 200 || said.Contains('\n') || PutsDown.IsMatch(SentThing.Replace(said, "file")) || AsksHow.IsMatch(said) || OfCode.IsMatch(said) || ToYou.IsMatch(said)) return null;
        // what the message is to say comes after 说, 告诉 or "saying": its days are the message's
        var asked = Says.Match(said) is { Success: true } says ? said[..says.Index] : said;
        if (TextBehind.Match(said) is { Success: true } colon) (said, asked) = (said[..colon.Index], asked.Length > colon.Index ? asked[..colon.Index] : asked);
        var named = false;   // "帮我" said once holds for the clauses behind it: "帮我总结一下，再发给老师"
        foreach (var clause in Regex.Split(said, @"[，,。.；;！!？?]+").Select(c => c.Trim()).Where(c => c.Length > 0))
        {
            var chinese = clause.Any(c => c >= 0x3400);
            named |= (chinese ? NamedZh : NamedEn).IsMatch(clause);
            if (!named && (naming || !(chinese ? OrderZh : OrderEn).IsMatch(clause)) || (chinese ? Mine : MineEn).IsMatch(clause) || LooksAt.IsMatch(clause)) continue;
            if (DeedIn(clause, chinese) is not { } deed) continue;
            var day = ImageEvents.DatesIn(asked, today).Count > 0 || ImageEvents.TimeOf(asked) is { Text.Length: > 0 } || IntentFrame.DayOnly(asked, today) is not null
                || IntentFrame.AllTimes(asked).Count > 0 || BareAt.IsMatch(asked) || SpokenTimes.NightTwelve(asked) is not null || NoonOrNight.IsMatch(asked);
            if (!named && day) return null;   // "明天把报告发给老师", "book a room on Friday": the student's own plan
            return (deed, !Makes.IsMatch(said) && !(day && deed != Deed.Book));
        }

        return null;
    }

    /// <summary>"submit my essay before midnight" has its hour in a word.</summary>
    private static readonly Regex NoonOrNight = new(@"\b(?:noon|midnight|tonight)\b", NoCase);

    private static Deed? DeedIn(string clause, bool chinese)
    {
        foreach (var (deed, zh, en) in Deeds)
            if ((chinese ? zh : en).IsMatch(clause)) return deed;
        return null;
    }

    internal const string Work = "(?:作业|功课|报告|论文|申请表?|表格|材料|实验报告|项目|文件|答卷|assignment|report)", WorkEn = "(?:assignments?|homework|reports?|essays?|forms?|applications?|projects?|papers?|labs?|files?|documents?|coursework|it|this|that)",
        PersonEn = "(?:him|her|them|everyone|(?:my|the|our)\\s+(?:[\\w-]+\\s+){0,2}?(?:lecturer|teacher|tutor|professor|prof|supervisor|advisor|group|team|teammates?|class|classmates?|friends?|room-?mates?|boss|mum|mom|dad|parents|brother|sister|dentist|doctor|clinic|office|library|hospital|restaurant|shop|bank|hotel|school|faculty|department|landlord)|(?:dr|mr|ms|mrs|prof|professor)\\.?\\s+\\w+)",
        // not "我的", "这里": somebody or somewhere else; "发给我看看" asks to be shown
        ToOthers = "(?:给|到|去|至|往|在)(?!我(?!们?的?(?:老师|导师|组|同学|朋友|室友|妈|爸|家)))";

    private static readonly Regex MeetZh = new(@"(?<![大条预节制特契公简合违爽履签邀])约(?!束|定俗|等于|数|分|在一起|会对象)(?:一?下|个)?(?=[^，,。]{0,20}(?:见|面|会|聊|谈|讨论|时间|老师|导师|教授|同学|组员|学长|学姐|吃|辅导))", NoCase);
    private static readonly Regex MeetEn = new(@"\b(?:arrange|set\s+up)\s+(?:an?\s+|the\s+|my\s+)?(?:[\w-]+\s+){0,3}?(?:meeting|appointment|consultation|call|session)\b", NoCase);

    /// <summary>12-24: "帮我约周四下午两点的导师见面": to be put down as a plan, with a word that the arranging is left to the student.</summary>
    public static bool ArrangesMeeting(string? sentence) => sentence is { Length: > 0 and <= 200 } said && (MeetZh.IsMatch(said) || MeetEn.IsMatch(said));

    // 「把课表截图发给你行不行」, "can i send you a photo of it": given to the program, and nothing is to be sent for the student (12-27)
    private static readonly Regex ToYou = new(@"(?:发|传|给|丢|贴)(?:给)?你(?!们|的|那|家)|\bsend\s+(?:(?:it|this|that|them|a|the|my)\s+(?:\w+\s+){0,3}?)?(?:to\s+)?(?:you|u)\b", NoCase);

    private static readonly (Deed Deed, Regex Zh, Regex En)[] Deeds =
    [
        (Deed.Phone, new Regex(@"打(?:个|一?通|一个)?\s*电话|致电|拨(?:打|号|通)", NoCase),
            new Regex(@"\b(?:call|phone|ring)\s+(?:up\s+)?" + PersonEn + @"\b|\b(?:make|give)\s+(?:\w+\s+){0,3}?(?:phone\s+)?call\b", NoCase)),
        (Deed.Print, new Regex(@"打印(?!机|店|的|出来的)|复印(?!机|店|件)|印(?:出来|[一两二三四五六七八九十\d]+份)", NoCase),
            new Regex(@"\b(?:print|photocopy)\s+(?:out\s+)?(?:it|this|that|these|them|(?:my|the|our)\s+(?:[\w-]+\s+){0,3}?(?:reports?|files?|notes?|pdfs?|documents?|slides?|assignments?|timetables?|forms?|essays?|tickets?|posters?|pages?)|(?:\d+|two|three|a\s+few|some)\s+copies|a\s+copy)\b", NoCase)),
        (Deed.Book, new Regex(@"(?:预订|预定|预约|订|定|租|借)(?!阅|书|好了|完)[^，,。]{0,14}?(?:房间?|会议室|讨论室|自习室|教室|场地|球场|座位?|位子?|酒店|宾馆|民宿|餐厅|饭店|饭馆|包厢|桌|外卖|机票|车票|票|牙医|医生|挂号)|(?:买|抢|订)[^，,。]{0,10}?(?:票|外卖|奶茶|咖啡)|(?:(?<![一二两三四五六七八九十半\d])点|叫)(?:个|一?份|一?杯|一?辆)?[^，,。]{0,6}?(?:外卖|奶茶|咖啡|车(?!行|站|间|库|床)|滴滴)", NoCase),
            new Regex(@"\b(?:book|reserve|order|buy|rent)\s+(?:(?:me|us)\s+)?(?:an?|the|some|two|three|four|\d+|my|our)?\s*(?:[\w-]+\s+){0,4}?(?:rooms?|tables?|seats?|tickets?|hotels?|flights?|courts?|taxi|cab|grab|food|pizzas?|lunch|dinner|coffee|restaurant|venue|hall|slot|appointment|dentist|doctor)\b", NoCase)),
        (Deed.Meet, MeetZh,
            MeetEn),
        (Deed.Book, new Regex(@"(?:选|抢|退)(?:一?下)?(?:[^，,。]{0,8}?的)?课(?!表|时|堂|本|件|题|间|代表)|把[^，,。]{0,10}?课[^，,。]{0,4}?(?:选|抢|退)(?:一下|了|上|掉|好)", NoCase),
            new Regex(@"\b(?:enrol+|register|sign)\s+me\s+(?:up\s+)?(?:in|for|to|on)\b|\b(?:choose|pick|select|drop)\s+(?:my|the)\s+(?:courses?|modules?|classes|electives?|subjects?)\b", NoCase)),
        (Deed.HandIn, new Regex(@"(?:提交|上交|递交|上传|交)(?!流|通|代|给我|替|接)[^，,。]{0,10}?" + Work + "|" + Work + @"[^，,。]{0,8}?(?:提交|上交|递交|上传|交(?:一下|上去|了|掉|到|给(?!我(?!们?的?(?:老师|导师|组))))|交$)", NoCase),
            new Regex(@"\b(?:submit|upload|hand\s+in|turn\s+in)\s+(?:(?:my|the|our)\s+(?:[\w-]+\s+){0,3}?)?" + WorkEn + @"\b|\b(?:hand|turn)\s+(?:it|this|that|them|(?:my|the|our)\s+(?:[\w-]+\s+){0,3}?\w+)\s+in\b", NoCase)),
        (Deed.Send, new Regex(@"(?:发送?|转发|传|寄|转)(?:一?[下份个封条])?" + ToOthers + @"|发(?:出去|过去)|转发|寄(?:出|走)|(?<!收到.{0,6})发(?:送)?(?:个|一?[封条份])?\s*(?:邮件|消息|短信|微信|信息|email|e-mail)|转告|(?:告诉|通知)(?:一下)?(?:老师|导师|他|她|大家|同学|组员|组里|群里|班上|[\u4e00-\u9fff]{1,3}老师)", NoCase),
            new Regex(@"\b(?:send|forward|share|post|mail)\s+(?!me\b|us\b)(?:it|this|that|these|them|him|her|everyone|an?\b|the\b|my\b|our\b|dr\b|prof)|\b(?:e-?mail|text|message|dm|whatsapp|tell|notify|inform)\s+" + PersonEn + @"\b|\blet\s+" + PersonEn + @"\s+know\b", NoCase)),
    ];

    /// <summary>A colon with words behind it: what is to be sent or checked, which asks for nothing itself ("发给老师：我明天要交了作业").</summary>
    private static readonly Regex TextBehind = new(@"[：:](?!\d)(?=\s*\S)", RegexOptions.CultureInvariant);

    /// <summary>It is asked of the assistant in as many words.</summary>
    private static readonly Regex NamedZh = new(@"[帮替](?:我们?|咱们?|个?忙)|[帮给为替][^，,。？?！!\s我你他她了]{1,10}?(?=(?:预?订|预约|租)(?!了|过|好|完|的)一?[个间张份])|给我(?=打|订|定|买|点|叫|约|发(?:给|到|出)|把)|麻烦你?|劳驾|请你|^请(?!假|客|教|问)|你(?:能不能|能|可以|可不可以|可否|去|来|直接)(?!.{0,4}看到)", NoCase);
    private static readonly Regex NamedEn = new(@"\b(?:can|could|would|will)\s+you\b|\b(?:need|want|like)\s+you\s+to\b|\bhelp\s+me\b|\bfor\s+(?:me|us)\b|\bplease\b|\bpls\b|\bgo\s+ahead\s+and\b", NoCase);

    /// <summary>Said as an order, with nobody named: "把报告发给老师", "那就发出去吧", "print this", "then send it to my lecturer".
    /// A bare "打电话给妈妈" or "打印讲义" may as well be the name of a thing to do, so it takes 把, a word like 那就 before it or 吧, 一下, 出去 behind it.</summary>
    private static readonly Regex OrderZh = new(@"^(?=.*(?:把|将|吧|一下|出去|出来)|(?:那|就|直接|再|顺便|然后|现在|马上))(?:(?:好的?|行|嗯|那就?|就|直接|再|顺便|然后|也|现在|马上|你)\s*)*(?:(?:把|将)|发(?:出去|给|到|送)|转发|打印|打(?:个|一个)?电话|提交|上交|[订买]一?[个张份])(?!.*[了过](?:吗|没|$))(?!.*[吗呢]$)", NoCase);
    private static readonly Regex OrderEn = new(@"^(?:(?:ok(?:ay)?|then|so|great|good|now|and|also|just|yes)[\s]+)*(?:send|forward|share|post|e-?mail|text|message|print|photocopy|submit|upload|hand|turn|call|phone|ring|book|reserve|order|buy|tell|notify|let)\b", NoCase);

    /// <summary>The student tells what they or somebody else did or has to do.</summary>
    private static readonly Regex Mine = new(@"^(?:我|我们|他|她|他们|老师|同学|组长|组员|学校)(?!.{0,6}(?:帮我|替我|你))|(?:老师|导师|学校|同学|组长|妈妈?|爸爸?)(?:叫|让|要|要求|提醒|通知)我|我(?:已经|刚|昨天|要|得|会|想|该|还没|没|不)(?!.{0,4}[请让]你)", NoCase);
    private static readonly Regex MineEn = new(@"^(?:i|we|he|she|they|my\s+\w+|the\s+\w+)\b(?!.*\byou\b)", NoCase);

    /// <summary>To be put down as an entry or a task, or kept in mind; or an entry named so is moved, ticked or dropped ("帮我把交报告推迟两周").</summary>
    private static readonly Regex PutsDown = new(@"日历|日程|待办|任务|提醒|备忘|记(?:一|下|个|到|进|着|上|得|住|笔)|别忘|不要忘|加(?:一|个|到|进|上|入)|添加|安排|排(?:上|进|到|个)|计划|清单|推迟|提前|延[期后迟]|改[到期]|[挪移]到|往[前后]|取消|删|完成|做完|勾|标[成记]"
        + @"|\b(?:calendar|remind(?:er)?|remember|forget|to-?do|task|schedule|note\s+(?:down|that)|add|put|plan|checklist|postpone|delay|reschedule|push(?:ed)?\s+back|bring\s+forward|move|cancel|delete|remove|tick|mark|done|finished)\b", NoCase);

    /// <summary>12-24 (real 3B, "send the seating plan to Ming" - "I have prepared the seating plan and am ready to send it"): a plan, a list or a timetable
    /// that is to be sent is the thing sent, not something to put down.</summary>
    private static readonly Regex SentThing = new(@"(?<=(?:把|将)(?:我们?的?|这个|这份|那份)?)[^，,。！？!?]{0,10}?(?:计划|清单|日程|安排|任务|待办)(?:表|单|书)?(?=(?:都|也|直接|再)?(?:发送?|转发|传|寄|转)(?:一?[下份个封条])?" + ToOthers + ")"
        + @"|(?<=\b(?:send|forward|share|post|e-?mail|mail)\s+(?:the|my|our|this|that)\s+)(?:[\w'-]+\s+){0,3}?(?:plans?|schedules?|checklists?|calendar|(?:to-?do|task)s?(?:\s+list)?|notes?)(?=\s+(?:to|with|over|out)\b)", NoCase);

    /// <summary>Something is to be looked at, looked up or explained: "帮我看一下报告交了没", "帮我讲讲交作业的流程".</summary>
    private static readonly Regex LooksAt = new(@"看看|看一?下|查一?下|查查|查询|找一?下|找找|确认一下|问一?下|算|讲讲|讲解|讲一?下|解释|介绍|了没|\b(?:look\s+(?:at|up|for)|find|check|see\s+(?:if|whether)|explain|calculate|work\s+out)\b", NoCase);

    private static readonly Regex AsksHow = new(@"怎么|怎样|如何|咋|什么|哪|为何|多少|几点|要不要|该不该|应不应该|是不是|会不会|有没有|需不需要|能否看|之前|的时候"
        + @"|\b(?:how|what|when|where|why|which|who|should|shall|do\s+i|did|have\s+you|is\s+it|before\s+i|after\s+i)\b", NoCase);

    private static readonly Regex OfCode = new(@"代码|函数|程序(?!设计)|语句|循环|数组|变量|python|java|\bc\+\+|\bsql\b|\b(?:code|function|method|loop|array|variable|script|console|program|api)\b", NoCase);

    /// <summary>Something in the same sentence that a model can do: write, translate, shorten, sum up.</summary>
    private static readonly Regex Makes = new(@"写|拟|编|起草|翻译|译成|改(?:成|写|得|一下)|润色|总结|概括|整理|缩短|检查|列(?:个|出|一)|解释|算|看看|看一?下"
        + @"|\b(?:write|draft|compose|translat\w*|rewrite|rephrase|polish|shorten|summari[sz]e|proofread|check|explain|make\s+(?:it|this)|turn\s+(?:it|this)\s+into)\b", NoCase);

    private static readonly Regex Says = new(@"说(?!明书|法)|告诉|通知|转告|\b(?:saying|that\s+says|to\s+say|tell(?:ing)?|let\s+.{2,30}\s+know|that\s+(?:i|we|the))\b", NoCase);

    /// <summary>The model says that it will do it, or is about to: "好的，我将把报告发给老师", "I'll send it to your lecturer".</summary>
    public static bool Promises(string piece) => Promised.IsMatch(piece) && !Advises.IsMatch(piece);

    private static readonly Regex Promised = new(
        @"(?:我(?:们)?(?:现在|马上|这就|立刻|稍后|待会儿?)?(?:就)?(?:将|会|这就|马上|来|去|可以|现在就|立刻|正在)|^\s*(?:好的?|没问题|当然可?以?)[，,！!。\s]*(?:这就|马上|现在就)?(?=帮|为|替|给))[^。！!？?\n]{0,40}?"
        + @"(?:发(?:送|给|到|出|过去)|转发|寄(?:给|出|到)|提交|上交|交给|上传|打印|复印|打(?:个|一个|一通)?电话|致电|拨打|预订|预定|预约|订(?:好|个|一|到|下)|转告|通知)"
        + @"|\b(?:I(?:['’]ll|\s+will|\s+can|\s+am\s+going\s+to|['’]m\s+going\s+to|['’]m|\s+am)|let\s+me)\s+(?:(?:now|just|go\s+ahead\s+and|gladly|happily|also|then)\s+)*(?:send|sending|forward|forwarding|e-?mail|e-?mailing|submit|submitting|upload|uploading|hand\s+(?:it|this|in)|print|printing|call|calling|phone|book|booking|reserve|reserving|order|ordering|notify|inform|share)\b"
        + @"|\bI(?:['’]m|\b[^.!?\n]{0,60}?\bam)\s+(?:now\s+)?ready\s+to\s+(?:send|forward|e-?mail|submit|upload|print|call|book|share)\b", NoCase);

    private static readonly Regex Advises = new(@"不(?:能|会|可以)|无法|没法|没办法|建议|写(?:好|一)|草稿|步骤|\b(?:can(?:no|['’])t|unable|won['’]t|not\s+able|draft|suggest|recommend)\b", NoCase);
}
