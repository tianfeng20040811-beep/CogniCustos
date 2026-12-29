using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// F9 (real window, 12-24): "我生病了，帮我给老师发个邮件请假" was answered "tell me what it should say", though it had been said. A message to somebody that the
/// student wants sent or written, with what it is to say anywhere in the sentence: in front of the request, behind it, or in its purpose (请假, "to ask for an
/// extension"). Leave and a later hand-in have a letter the program writes itself, from the student's words alone: what was not said is a blank to fill in, never
/// made up. Everything else is written by the model, with <see cref="Plain"/> for when it does not manage.
/// </summary>
public static partial class MailDraft
{
    /// <summary>Nothing: what it is to say is still missing, so the program asks.</summary>
    public enum Kind { Nothing, Leave, Later, Other }

    /// <param name="Request">The clause that asks for it.</param>
    /// <param name="Says">What it is to say, in the student's words; for <see cref="Kind.Leave"/> and <see cref="Kind.Later"/> the reason, empty when none was given.</param>
    /// <param name="To">Whom it is for, as said; empty when nobody was named.</param>
    /// <param name="Mail">An e-mail or a letter, not a short message.</param>
    public sealed record Letter(Kind Kind, string Request, string Says, string To, bool Mail, string Whole)
    {
        /// <summary>Asked for in Chinese and wanted in English.</summary>
        public bool InEnglish { get; init; }
    }

    public const string Blank = "____";

    private const RegexOptions NoCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>
    /// Null when no message to somebody is asked for, when it goes into the plans, when it is asked for in another language, and when it is one
    /// <see cref="WorkNow.TextFor"/> reads and the model writes ("…给组员，说周五的讨论改到周六").
    /// </summary>
    public static Letter? Read(string? sentence)
    {
        if (sentence is null || sentence.Trim().Count(c => c == '\n') > 1) return null;
        var said = Regex.Replace(sentence.Trim(), @"\s+", " ");
        // "帮我用英文写一句话跟老师请假": one sentence is not a letter; a model writes it
        if (said.Length is 0 or > 300 || PutsDown.IsMatch(said) || OfCode.IsMatch(said) || OneLine.IsMatch(said)) return null;
        if (InWhich.IsMatch(said)) return InEnglishOf(said);
        var letter = Chinese(said) ? Zh(said) : En(said);
        return letter is { Kind: Kind.Other } && WorkNow.TextFor(said) is not null ? null : letter;
    }

    /// <summary>
    /// The answer to "what should it say?": the request before and these words as one sentence. Null when the words are something else: a question, a request of
    /// its own, or a remark that says neither leave, nor a later hand-in, nor "说…", "say …", nor whom it is for.
    /// </summary>
    public static string? GoesOn(string before, string? now)
    {
        var said = (now ?? string.Empty).Trim();
        if (said.Length is 0 or > 200 || AsksHow.IsMatch(said) || said[^1] is '?' or '？' || PutsDown.IsMatch(said) || Drops.IsMatch(said)) return null;
        var chinese = Chinese(before);
        var names = NamesWhom.IsMatch(said);
        var whole = Regex.Replace(before.Trim(), @"[\s\p{P}吧吗呗]+$", string.Empty) + (names ? chinese ? string.Empty : " " : chinese ? "，" : ". ") + said;
        if (Read(whole) is not { } letter) return SaysIt.IsMatch(said) && WorkNow.TextFor(whole) is not null ? whole : null;
        return letter.Kind switch { Kind.Nothing => names && letter.To.Length > 0, Kind.Other => names || SaysIt.IsMatch(said), _ => true } ? whole : null;
    }

    /// <summary>Said to the assistant in as many words ("帮我…", "can you …"); without them it may be the name of a thing the program has just asked for.</summary>
    public static bool AsksMe(string sentence) => ToMe.IsMatch(sentence);

    private static bool Chinese(string text) => text.Any(c => c is >= '\u3400' and <= '\u9fff');

    private static readonly Regex ToMe = new(@"[帮替]我|请你|麻烦|能不能|可不可以|\b(?:can|could|would|will)\s+you\b|\bplease\b|\bhelp\s+me\b", NoCase);
    private static readonly Regex NamesWhom = new(@"^(?:给|to\s+(?!say|tell|ask|let|inform))", NoCase);
    private static readonly Regex SaysIt = new(@"^(?:就|想)?(?:说|告诉|内容|写|问|请教|道歉|感谢|谢谢)|^(?:just\s+)?(?:say|tell|that|to|ask|it\s+should)\b", NoCase);
    private static readonly Regex Drops = new(@"^(?:算了|不用|不写|不发|没事|取消)|^(?:never\s*mind|forget\s+it|no\b|cancel)", NoCase);

    private static readonly Regex PutsDown = new(@"日历|日程|待办|任务|提醒|备忘|记(?:得|住|一下|一笔|个|到|着|上)|别忘|不要忘"
        + @"|\b(?:calendar|remind(?:er)?|remember|don['’]?t\s+(?:let\s+me\s+)?forget|to-?do)\b|\bschedule\b(?!\s+(?:clash|conflict))|\b(?:add|create|put|make|adding)\b[^.!?,]{0,20}\b(?:event|task|entry)\b", NoCase);
    private static readonly Regex OneLine = new(@"一句(?:话|英文|中文)|[写说来]一句(?!子)|一行字?|\b(?:one|a|1|single|short)\s+(?:sentence|line|one-?liner)\b|\bone-?liner\b", NoCase);
    private static readonly Regex OfCode = new(@"代码|函数|程序(?!设计)|脚本|python|java|\bc\+\+|\bsql\b|\b(?:function|(?<!\b(?:exam|answer|test|quiz|midterm|mid-term|final|marked|graded)\s)script|api|html)\b", NoCase);
    private static readonly Regex AsksHow = new(@"怎么(?!办)|怎样|如何|咋(?!办)|要不要|该不该|应不应该|是不是|会不会|有没有|\b(?:how|should\s+i|shall\s+i|do\s+i)\b", NoCase);
    // "帮我写封英文邮件给老师请假": the student's words have to be translated, which only a model does
    /// <summary>A text in the student's own Chinese though English or Malay was asked for: they are told (12-25).</summary>
    public static bool NotAsAsked(string request, string text) => Chinese(text) && InWhich.Match(request) is { Success: true } m && !m.Value.Contains('中');

    private static readonly Regex InWhich = new(@"用(?:英|马来|中)[文语]|(?:英|马来)[文语]的?(?:写|版|邮件|电邮|e-?mail|信(?!息)|消息|短信|留言|(?:请[^，,。\s]{0,3}|[病事])假|假条|延期)|[，,]\s*(?:要|得|需要|写)?是?(?:英|马来)[文语]的?\s*(?=$|[，,。！!])|[写译改]成(?:英|马来)[文语]|\bin\s+(?:english|malay|chinese|mandarin)\b", NoCase);

    // ---------- Chinese ----------

    private const string LeadZh = @"^(?<lead>(?:(?:那就?|就|所以|你|请|麻烦你?|劳驾|能不能|能否|可不可以|可以|能|帮忙|[帮替](?:一?下)?(?:我们?|个?忙)?|给我们?(?=写)|顺便|然后|直接|现在|想让你|想请你)\s*)*)",
        LetterZh = @"(?<mod>(?:正式的?)?(?:(?:(?:请(?:[病事]|[半一两二三\d]+天)?|[病事])假|(?:申请)?延期|道歉|感谢)的?|\S{0,4}?的)?)(?<what>邮件|电邮|邮箱|e-?mail|消息|信息(?!系统|技术|安全|科学|工程|学)|短信|微信|留言|(?<=留个?)言|(?<=假)(?:条|申请)|假条|信(?!息|用|号|封|心|任))(?!的|模板|格式|范文|标题|主题|地址|内容)",
        MeasureZh = @"(?<one>个|一?[封条份张]|一个)?",
        PersonZh = @"(?:我们?的?)?(?:[\u4e00-\u9fffA-Za-z0-9 ]{0,8}?)(?:老师|导师|教授|讲师|辅导员|班主任|助教|教练|组长|组员|班长|同学们?|室友|舍友|朋友|老板|经理|主管|房东|客服|面试官|教务处|学院|系里|公司|群里|组里|班里|小组|妈妈?|爸爸?|家里人?|大家|他们?|她们?)(?!的)";

    private static readonly Regex[] AskZh =
    [
        new(LeadZh + @"(?:给|向|跟|对|和)(?<to>(?!我们?\s*(?:发|写|拟|回))[^，,。：:；;]{1,12}?)\s*(?:发|写|拟|回|留)(?:一?下)?\s*" + MeasureZh + @"\s*" + LetterZh + "(?<rest>.*)$", NoCase),
        new(LeadZh + @"(?:发|写|拟|编辑?|起草)\s*" + MeasureZh + @"\s*" + LetterZh + @"\s*(?:给|跟|向|告诉|通知|和|(?<asks>问|请教|咨询)(?:一?下)?)(?<to>" + PersonZh + ")(?<rest>.*)$", NoCase),
        // 「请问小组会改到周六了？」 asks nobody else: 请问 only opens a question (12-25)
        new(LeadZh + @"(?:告诉|通知|转告|回复|(?<asks>(?<!请)问问?|请教|咨询)(?:一?下)?)(?:一?[下声])?(?<to>" + PersonZh + ")(?:一?[下声])?(?<rest>.*)$", NoCase),
        new(LeadZh + @"(?:跟|向|和|给)(?<to>" + PersonZh + @")\s*(?<rest>(?:(?<one>说一[声下])|说(?!话)|讲(?!话)|请[^，,。]{0,4}假).*)$", NoCase),
        new(LeadZh + @"(?:发|写|拟|编辑?|起草)\s*" + MeasureZh + @"\s*给(?<to>[^，,。：:的]{1,10})的" + LetterZh + "(?<rest>.*)$", NoCase),
        // C29 (12-24): "帮我写两句话跟老师请假，说我发烧了" was turned down by the built-in 1.5B
        new(LeadZh + @"(?:写|拟|编|起草|想)\s*(?<one>[一两二三四几]句)话?\s*(?:给|跟|向|和)(?<to>" + PersonZh + @")\s*(?<rest>.*)$", NoCase),
        new(LeadZh + @"(?:发|写|拟|弄|编辑?|起草)\s*" + MeasureZh + @"\s*" + LetterZh + "(?<rest>(?:(?:请[^，,。]{0,5}假|申请).*)?)(?:吧|吗|呗|好吗|可以吗|行吗|好不好)?$", NoCase),
    ];

    private static readonly Regex NamedZh = new(@"[帮替请]|麻烦|劳驾|能|可以|让你", NoCase);
    private static readonly Regex FillerZh = new(@"^(?:你好|您好|嗨|嘿|[\u4e00-\u9fff]{0,3}(?:老师|教授|导师)(?:[你您]?好)?|谢谢你?|多谢|拜托(?:了|你了)?|麻烦(?:了|你了)?|好[吗吧]|行吗|可以吗|嗯|唉|哎|好的?|怎么办|咋办|我?该?怎么办)$", NoCase);
    private static readonly Regex OtherJobZh = new(@"^(?:你|再|然后|顺便|先)*(?:[帮替]我|请(?![^，]{0,4}假)|麻烦你?)|^(?:看看|查|找|总结|翻译)", NoCase);
    private static readonly Regex OpensZh = new(@"^(?:一?[下声])?\s*(?:就)?(?:说一?[下声]|说(?!明(?!天|早|晚|年))|讲|告诉[他她]们?|里面写|内容(?:是|就是|[：:])?)?\s*[，：:]?\s*", NoCase);
    // "理由你帮我想一个": no reason is made up, so it is a blank
    private static readonly Regex MakeUpZh = new(@"(?:理由|原因|借口|内容)[^，]{0,4}(?:你|帮我|随便|编)|你[^，]{0,4}(?:编|想)(?:一?个|理由|原因|借口)|随便(?:写|编|找)", NoCase);
    private static readonly Regex MakeUpEn = new(@"\b(?:make\s+up|come\s+up\s+with|think\s+of|invent|any)\b[^.]{0,14}\b(?:reason|excuse)\b", NoCase);
    // a meeting is no class, and "from Monday on I can't come" is no leave: what the student said about it is all there is to say
    private static readonly Regex MeetingZh = new("(?:组会|开会|会议|的会|见面|讨论|面谈|答辩)(?![^，]{0,4}课)|(?:开始|以后)(?:都|就)?不|不再", NoCase);
    private static readonly Regex MeetingEn = new(@"\b(?:meeting|appointment|consultation|discussion|presentation)\b", NoCase);
    private static readonly Regex TailZh = new(@"(?:好不好|行不行|好吗|可以吗|行吗|谢谢|[吧吗呗啊呀])+$", NoCase);

    private const string SickWordsZh = @"(?:生病|病了|阳了|确诊|发炎|中暑|腹泻|呕吐|吐了|发高?烧|感冒|流感|不(?:太)?舒服|拉肚子|[头肚胃牙]子?(?:很|好|特别)?[疼痛]|住院|食物中毒|受伤|骨折|水痘|新冠|去(?:看)?医院|看(?:病|医生))",
        LaterWordsZh = @"(?:延期|延后|延长|延到|宽限|迟交|晚[^，,。]{0,5}交|推迟[^，,。]{0,4}交|补交|缓交)",
        DayZh = @"(?:今天|明天|后天|大后天|今晚|明晚|(?:这|本|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}月\d{1,2}[号日]?|\d{1,2}[号日])",
        TimeZh = @"(?:早上|上午|中午|下午|晚上)?(?:[一二三四五六七八九十\d]{1,3}点半?)?",
        WorkZh = "(?:作业|实验报告|报告|论文|项目|练习)",
        // not "读不到作业", "上传不了", "上不了网"
        StayZh = @"(?:(?:来|去|到|参加|出席)不(?:了|成)|上不了(?!网|传)|(?<![能可])(?:不能|没法|没办法|无法)(?:去|来|到(?!达)|上(?!传|网|交)|参加|出席)|(?<=^|[我天午晚上就课会一二三四五六日])不(?:去|来|上(?!传|网|交)|参加|出席)|(?:赶不?|回)不(?:回来|回去|来|去|及)|赶不(?:回|上)来?|来不及(?:去|来|到|回来?|上课)|缺课|缺席)";

    private static readonly Regex LeaveAskZh = new(@"请[^，,。]{0,5}假|假条|[病事]假", NoCase);
    private static readonly Regex NotComingZh = new(StayZh, NoCase);
    private static readonly Regex SickZh = new(SickWordsZh, NoCase);
    private static readonly Regex OthersSickZh = new(@"(?:室友|舍友|同学|朋友|他|她|妈妈?|爸爸?|家人|奶奶|爷爷|外婆|外公|弟弟?|妹妹?|哥哥?|姐姐?|孩子|猫|狗)[^，]{0,5}" + SickWordsZh, NoCase);
    // it is over: something to explain, not to ask leave for
    private static readonly Regex PastZh = new(@"(?:昨[天晚]|前天|上个?(?:周|星期|礼拜)|上次|上节)[^，]{0,12}(?:没(?:有)?(?:去|来|上|到|参加)|缺课|缺席)|(?:没(?:有)?(?:去|来|上|到|参加)|缺课|缺席|生病|请假).{0,12}(?:落下|错过|漏了|补上|补课|讲了什么|讲到哪)", NoCase);
    private static readonly Regex LaterZh = new(LaterWordsZh, NoCase);
    // "我这章要晚两天交" says it and asks nothing: the student's words are the letter
    private static readonly Regex AsksLaterZh = new(WorkZh + "|延期|延后|延长|延到|宽限|缓交|补交|想晚|能晚|能不能|能否|可不可以|申请|请求|希望", NoCase);
    private static readonly Regex PartZh = new(@"^我?们?(?:的|负责的)?(?:这|那)?[^，了]{0,4}(?:部分|章|块|份)$", NoCase);
    private static readonly Regex PurposeZh = new(@"问|请教|咨询|打听|解释|说明(?!天|早|晚|年)|道歉|抱歉|对不起|感谢|谢谢|祝", NoCase);
    private static readonly Regex AfterZh = new("^" + DayZh + "?" + TimeZh + "$", NoCase);

    // the part of a clause that is the request itself, not its reason: "…想请两天假", "…作业想晚两天交", "明天的数据库课"
    private static readonly Regex LeaveWishZh = new(@"(?:所以)?我?(?:" + DayZh + @"(?:和|、|到)?)*" + TimeZh + @"(?:的?[^，了有]{0,8}?(?:课|会))?(?:想|要|得|需要|打算|准备)?(?:跟|向)?(?:老师|他|她|您)?(?:申请)?(?:请[^，]{0,5}假|假条|[病事]假)[^，]*$", NoCase);
    private static readonly Regex LaterWishZh = new(@"(?:所以)?我?(?:想|希望|要|得|只能|需要)?(?:问一?下|问问?)?(?:老师|他|她|您)?(?:能不能|能否|可不可以|可以|能)?(?:申请|请求|要求|请|让)?把?(?:[^，了]{0,8}?" + WorkZh + ")?的?(?:想|要|得|能不能|可不可以|需要|申请)*" + LaterWordsZh + "[^，]*$", NoCase);
    private static readonly Regex WhichClassZh = new(@"^我?(?:" + DayZh + @"(?:和|、|到)?)*" + TimeZh + @"(?:的?[^，有去要了不]{0,8}(?:课|会))?$", NoCase);
    // "我明天去不了": that, and not why
    private static readonly Regex NoWhyZh = new(@"^我?(?:" + DayZh + "|" + TimeZh + @")*(?:的?[^，有]{0,8}?(?:课|会))?我?(?:就|可能|恐怕|应该)*" + StayZh + "[^，]{0,10}$", NoCase);

    private static readonly Regex ForQuestionsZh = new(@"^(?:大家|同学们?|各位)?(?:如果?|若|要是)?(?:还|仍)?有(?:任何|什么|其他|其它)?(?:问题|疑问|疑义|不明白|不清楚|不懂)(?:的|之处|的地方)?(?:的?话|的?同学)?$", NoCase);

    private static Letter? Zh(string said)
    {
        var clauses = Regex.Split(said, @"[，,。；;！!？?]+").Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        for (var i = 0; i < clauses.Count; i++)
        {
            // "帮我给老师发个邮件：我生病了"
            var clause = Regex.Replace(clauses[i], @"\s*[：:]\s*", "说");
            if (AsksHow.IsMatch(clause) || AskZh.Select(r => r.Match(clause)).FirstOrDefault(m => m.Success) is not { } ask) continue;
            if (i > 0 && ForQuestionsZh.IsMatch(clauses[i - 1])) return null;   // 「有疑问，请问助教」 closes a notice
            var others = clauses.Where((_, at) => at != i).Where(c => !FillerZh.IsMatch(c)).Select(c => Regex.Replace(c, @"我?该?(?:怎么办|咋办)$", string.Empty)).Where(c => c.Length > 0).ToList();
            var named = string.Join("，", others);
            others = [.. others.Where(c => !MakeUpZh.IsMatch(c))];
            if (others.Any(OtherJobZh.IsMatch) || others.Any(c => AsksHow.IsMatch(c) && !Regex.IsMatch(c, "^想?(?:问|请教|咨询)"))) return null;
            others = [.. others.Select(c => OpensZh.Replace(c, string.Empty, 1))];
            var rest = TailZh.Replace(OpensZh.Replace(ask.Groups["rest"].Value.Trim(), string.Empty, 1), string.Empty).Trim();
            if (Regex.IsMatch(rest, "^(?:问问|问一?下|说说)$")) rest = string.Empty;
            if (ask.Groups["asks"].Success && rest.Length > 0) rest = "问一下" + rest;
            if (rest.Length > 0 && others.Count == 0 && AfterZh.IsMatch(rest)) return null;   // "帮我给老师发个邮件明天下午": when, not what
            var (to, what, mod) = (ask.Groups["to"].Value.Trim(), ask.Groups["what"].Value, ask.Groups["mod"].Value);
            var mail = Regex.IsMatch(what, "^(?:邮|电邮|e-?mail|信$)", NoCase);
            var (all, other) = (string.Join("，", new[] { named, rest }.Append(mod + (what.EndsWith('条') ? "假条" : string.Empty))), Who(to) == Person.Other);
            var purpose = PurposeZh.IsMatch(rest);
            var kind = LeaveAskZh.IsMatch(all) && !purpose ? Kind.Leave
                : LaterZh.IsMatch(all) && !other && AsksLaterZh.IsMatch(all) ? Kind.Later
                : !other && !purpose && !PastZh.IsMatch(all) && (all.Contains('课') || !MeetingZh.IsMatch(all)) && (NotComingZh.IsMatch(all) || SickZh.IsMatch(all) && !OthersSickZh.IsMatch(all)) ? Kind.Leave
                : rest.Length > 0 || others.Count > 0 ? Kind.Other : Kind.Nothing;
            // "给老师发邮件" may be the name of a thing to do; "给老师发个邮件", "帮我…", and one with its reason are asked for
            if (!NamedZh.IsMatch(ask.Groups["lead"].Value) && !ask.Groups["one"].Success && !(others.Count > 0 && kind is Kind.Leave or Kind.Later)) continue;
            // "帮我写封道歉信": what for is said, and nothing the program could write
            if (kind == Kind.Nothing && Regex.IsMatch(mod, "道歉|感谢")) return null;
            if (to.Length == 0 && rest.Length > 0 && kind == Kind.Other) return null;
            var request = ask.Value[..(ask.Value.Length - ask.Groups["rest"].Length)].Trim();
            var says = others.Append(rest);
            if (kind is Kind.Leave or Kind.Later) says = says.Select(ReasonZh);
            return new Letter(kind, request, string.Join("，", says.Where(c => c.Length > 1).Distinct()), to, mail, said);
        }

        return null;
    }

    /// <summary>The reason alone: without 因为, and nothing when the words only ask for the leave itself ("我想请两天假").</summary>
    private static string ReasonZh(string clause)
    {
        var bare = Regex.Replace(clause, @"^(?:就是|是|因为|由于|所以)+", string.Empty).Trim();
        var left = LaterWishZh.Replace(LeaveWishZh.Replace(bare, string.Empty, 1), string.Empty, 1).Trim();
        return WhichClassZh.IsMatch(left) || left.Length < (left.Length == bare.Length ? 2 : 3) && !SickZh.IsMatch(left) ? string.Empty : left;
    }

    // ---------- English ----------

    private const string LeadEn = @"(?:^|(?<=[.!?;,\n]\s?)|\b(?:and|so)\s+)(?:(?:so|and|then|ok(?:ay)?|hi|hey|hello|just|now|also)[\s,]+)*(?<lead>(?:(?:can|could|would|will)\s+you\s+(?:(?:please|pls|also|just)\s+)?|(?:please|pls)\s+|i\s+(?:need|want)\s+you\s+to\s+)?(?:help\s+me\s+(?:to\s+)?)?)",
        LetterEn = @"(?:an?|the)\s+(?<mod>(?:(?!(?:about|of|an?|the|for|on|to|with)\s)[\w-]+\s+){0,3}?)(?<what>(?:e-?)?mail|message|text|note|letter)", ToEn = @"\s+(?:for\s+me\s+)?(?:to(?:\s+(?:tell|inform|notify|let|ask))?|for|telling|informing|asking)\s+",
        WhoEn = "(?:" + OutsideAsk.PersonEn + @"|(?:my|the|our)\s+(?:[\w-]+\s+){0,2}?(?:unit|registry|registrar|help\s*desk|hostel|warden|coordinator|examiner|counsell?or|mentor|coach|manager|committee|secretary|admin))(?:\s+(?:office|leader|members?|mates?|partner))?", RestEn = @"(?<rest>(?:[^.!?\n]|\.(?=\d))*)";

    private static readonly Regex[] AskEn =
    [
        new(LeadEn + @"(?<verb>(?:e-?)?mail|text|message|dm|whatsapp|(?:write|reply)\s+to)\s+(?<to>" + WhoEn + @")\b(?!['’]s)" + RestEn, NoCase),
        new(LeadEn + @"(?:send|write|draft|compose|word|phrase)\s+(?:(?:me|us)\s+)?" + LetterEn + ToEn + "(?<to>" + WhoEn + @")\b(?!['’]s)" + RestEn, NoCase),
        new(LeadEn + @"(?:send|write|drop|shoot)\s+(?<to>" + WhoEn + @")\s+" + LetterEn + @"\b" + RestEn, NoCase),
        new(LeadEn + @"(?<verb>tell|notify|inform|ask)\s+(?<to>" + WhoEn + @")\b(?!['’]s)" + RestEn, NoCase),
        new(LeadEn + @"(?<verb>let)\s+(?<to>" + OutsideAsk.PersonEn + @")\s+know\b" + RestEn, NoCase),
        new(LeadEn + @"(?:send|(?:write|draft|compose|word|phrase)(?:\s+(?:me|us))?)\s+" + LetterEn + @"(?<rest>(?:\s+for\s+me)?(?:\s+(?:requesting|asking|to\s+(?:ask|request|apply))\b(?:[^.!?\n]|\.(?=\d))*)?)\s*(?=[.!?,;]|$)", NoCase),
    ];

    private const string SickWordsEn = @"(?:sick(?!\s+of)|ill|unwell|fever|flu|a\s+(?:bad\s+)?cold|covid|food\s+poisoning|migraine|headache|stomach\s*-?ache|(?:not|n['’]t)\s+(?:be\s+)?feeling\s+(?:very\s+|too\s+|so\s+)?(?:well|good)|feeling\s+(?:bad|terrible|awful)|in\s+(?:the\s+)?hospital|injured|see(?:ing)?\s+(?:a|the)\s+doctor)";
    private const string AbsenceEn = @"(?:(?:sick|medical|emergency)\s+leave|leave\s+of\s+absence|(?:for|a|some|take|few|\d+|two|three|four|five)\s+(?:leave|days?\s+off|time\s+off)|(?:ask|apply|request)\w*\s+(?:for\s+)?(?:an?\s+)?(?:\w+\s+)?leave)";

    private static readonly Regex FillerEn = new(@"^(?:please|pls|thanks?(?:\s+you)?(?:\s+(?:so|very)\s+much)?|hi|hello|hey|ok(?:ay)?|so|and|for\s+me|is\s+that\s+ok(?:ay)?|what\s+(?:should|do)\s+i\s+do)$", NoCase);
    private static readonly Regex OtherJobEn = new(@"^(?:(?:and|then|also|first)\s+)*(?:(?:can|could|would|will)\s+you|please|help\s+me|look\s+up|find|check|summari[sz]e|translate|explain|show|list)\b", NoCase);
    private static readonly Regex LeaveAskEn = new(@"\b" + AbsenceEn + @"\b", NoCase);
    private static readonly Regex NotComingEn = new(@"\b(?:absent|absence|about\s+missing|(?:can(?:no|['’])t|cannot|won['’]t|unable\s+to|not\s+(?:be\s+)?able\s+to|not\s+going\s+to|will\s+not)\s+(?:be\s+)?(?:able\s+to\s+)?(?:come|attend|make\s+it|go\s+to|join|there|in\s+class|at)|(?:going\s+to|will|have\s+to|['’]ll)\s+miss)\b", NoCase);
    private static readonly Regex SickEn = new(@"\b" + SickWordsEn + @"\b", NoCase);
    private static readonly Regex OthersSickEn = new(@"\b(?:my\s+(?!stomach|head|throat|back|leg|arm|fever|flu|cold)\w+|he|she|they|his\s+\w+|her\s+\w+)\b[^.,]{0,20}?\b" + SickWordsEn + @"\b", NoCase);
    private static readonly Regex PastEn = new(@"\b(?:was\s+(?:absent|sick|ill|unwell|in\s+(?:the\s+)?hospital)|missed|did(?:n['’]t|\s+not)\s+(?:come|attend|go|make))\b", NoCase);
    private static readonly Regex LaterEn = new(@"\b(?:extension|extend\w*|more\s+(?:time|days?)|late\s+submission|(?:hand|turn|submit|send)\w*\b[^.!?,]{0,40}\blate)\b", NoCase);
    // "my part will be a day late": it stays in the letter, with a blank for why
    private static readonly Regex SaysLateEn = new(@"^(?:i|my|we|our|the)\b(?!.*\b(?:extension|extend\w*|more|need|want|would\s+like)\b).*\blate\b", NoCase);
    private static readonly Regex AsksEn = new(@"^(?:to\s+ask|asking|and\s+ask|to\s+find\s+out|to\s+check|to\s+see)\s+(?<q>.+)$", NoCase);
    private static readonly Regex OpensEn = new(@"^(?:(?:(?:to|and|just)\s+)*(?:say|tell\s+(?:him|her|them))|saying|telling\s+(?:him|her|them)|which\s+says|that\s+says|(?:to\s+)?explain(?:ing)?(?:\s+to\s+(?:him|her|them))?)\b[\s:]*(?:that\s+)?|^that\s+", NoCase);
    // "email him the notes", "send an e-mail to my lecturer with my report": a thing to be sent, not words
    private static readonly Regex ThingEn = new(@"^with\s|^(?:it|them|this|that)$|^(?:the|my|our|this|these|those|an?|some|all)\b(?!.*(?:\b(?:is|are|am|was|were|has|have|had|will|would|can|could|cannot|did|does|do|got|broke|ran|crashed|died|needs?|moved|failed|stopped)\b|n['’]t\b|['’](?:s|ll|re|ve|m|d)\b))", NoCase);
    private static readonly Regex WhenEn = new(@"^(?:(?:on|at|by|before|next|this|in|every|after)\s[\w:\s]*|tomorrow[\w:\s]*|today|tonight|later)$", NoCase);
    private static readonly Regex NowEn = new(@"^(?:right\s+)?(?:now|away|back|again|asap|immediately|today)$", NoCase);

    /// <summary>What a notice says before whom its readers may turn to: "Any questions, ask …", "If you are not sure, e-mail …", "For details, …".</summary>
    private static readonly Regex ForQuestions = new(@"\b(?:any|further|if|for|in\s+case)\b(?:(?!\b(?:my|me|i)\b)[^.!?\n])*\b(?:questions?|doubts?|queries|enquiries|inquiries|issues|problems?|details|info(?:rmation)?|(?:un)?sure|unclear)\s*[,:?]?\s*$", NoCase);

    private static Letter? En(string said)
    {
        foreach (var form in AskEn)
        {
            if (form.Match(said) is not { Success: true } ask) continue;
            var before = said[..ask.Index];
            if (ForQuestions.IsMatch(before)) return null;   // "Any questions, ask the tutor." closes a notice
            if (AsksHow.IsMatch(before) || Regex.IsMatch(before, @"\b(?:to|will|i['’]ll|going\s+to)\s*$", NoCase)) return null;
            static IEnumerable<string> Split(string text) => Regex.Split(text, @"\s*(?:[!?;\n]|\.(?!\d))+\s*|\s*,\s*(?=(?:i|my|we|please|thanks?|can|could|the|there)\b)", NoCase)
                .Select(c => Regex.Replace(c.Trim(' ', ',', ':'), @"^(?:hi|hey|hello)[\s,]+|[\s,]+(?:so|and)$", string.Empty, NoCase).Trim()).Where(c => c.Length > 1 && !FillerEn.IsMatch(c));
            var tail = Regex.Replace(ask.Groups["rest"].Value.Trim(' ', ',', ':'), @"^for\s+me\b\s*|\s*,?\s*(?:please|pls|for\s+me|thanks?(?:\s+you)?)$", string.Empty, NoCase).Trim(' ', ',');
            if (NowEn.IsMatch(tail)) tail = string.Empty;
            if (ask.Groups["verb"].Value.Equals("ask", StringComparison.OrdinalIgnoreCase) && tail.Length > 0) tail = (Regex.IsMatch(tail, @"^to\s", NoCase) ? "asking you " : "asking ") + tail;
            tail = Regex.Replace(tail, @"^(?<a>to\s+ask|asking|and\s+ask)\s+(?:him|her|them)\b", "${a} you", NoCase);
            var after = Split(said[(ask.Index + ask.Length)..]).ToList();
            // "email my lecturer, I have a fever": a reason behind the request
            if (Regex.Match(tail, @"^(?<a>(?:(?!\b(?:that|say|saying)\b)[^,])*),\s*(?<b>(?:i|my|we)\b.*)$", NoCase) is { Success: true } two)
            {
                tail = two.Groups["a"].Value.Trim();
                after.Insert(0, two.Groups["b"].Value);
            }

            var others = Split(before).Concat(after.Select(c => OpensEn.Replace(c, string.Empty, 1).Trim())).Where(c => c.Length > 1 && !MakeUpEn.IsMatch(c)).ToList();
            if (others.Any(OtherJobEn.IsMatch) || others.Any(AsksHow.IsMatch) || ThingEn.IsMatch(tail)) return null;
            if (WhenEn.IsMatch(tail)) return null;   // "email my lecturer tomorrow": when, not what
            var asks = AsksEn.Match(tail);
            var content = (asks.Success ? asks.Groups["q"].Value : OpensEn.Replace(tail, string.Empty, 1)).Trim();
            var to = ask.Groups["to"].Value.Trim();
            var mail = Regex.IsMatch(ask.Groups["what"].Value + ask.Groups["verb"].Value, @"^(?:(?:e-?)?mail|letter|(?:write|reply)\s+to)$", NoCase);
            var (all, other) = (string.Join(". ", others.Append(tail).Append(ask.Groups["mod"].Value)), Who(to) == Person.Other);
            // "I'm sick, email my lecturer to ask what I missed": the question is what it is about
            var question = asks.Success && !LeaveAskEn.IsMatch(tail) && !LaterEn.IsMatch(tail);
            var kind = LeaveAskEn.IsMatch(all) && !question ? Kind.Leave
                : LaterEn.IsMatch(all) && !other && !question ? Kind.Later
                : !other && !question && !PastEn.IsMatch(all) && (Regex.IsMatch(all, @"\b(?:class|lecture|tutorial|lab|course|school)\b", NoCase) || !MeetingEn.IsMatch(all)) && (NotComingEn.IsMatch(all) || SickEn.IsMatch(all) && !OthersSickEn.IsMatch(all)) ? Kind.Leave
                : content.Length > 0 || others.Count > 0 ? Kind.Other : Kind.Nothing;
            if (to.Length == 0 && content.Length > 0 && kind == Kind.Other || kind == Kind.Nothing && Regex.IsMatch(ask.Groups["mod"].Value, @"\b(?:apology|thank|farewell|birthday|cover|love)", NoCase)) return null;
            var request = ask.Value[..(ask.Value.Length - ask.Groups["rest"].Length)].Trim(' ', ',');
            var says = others.Append(content);
            if (kind is Kind.Leave or Kind.Later) says = says.Select(ReasonEn);
            else if (asks.Success) request = $"{request} {tail}";
            return new Letter(kind, request, string.Join(". ", says.Where(c => c.Length > 1).Distinct()), to, mail, said);
        }

        return null;
    }

    /// <summary>The reason alone; nothing when the words only ask for the leave or the extension.</summary>
    private static string ReasonEn(string clause)
    {
        var bare = Regex.Replace(clause.Trim(' ', ','), @"^(?:because|since|as|that|so)\s+", string.Empty, NoCase);
        var wish = new Func<string, bool>(s => LeaveAskEn.IsMatch(s) || LaterEn.IsMatch(s) || Regex.IsMatch(s, @"^(?:for|about)\s", NoCase));
        // "to ask for leave because I have a fever"; "I have a fever so I need a day off"
        if (Regex.Match(bare, @"\b(?:because|since|as)\s+(?<why>(?:i|my|we|the|there)\b.+)$", NoCase) is { Success: true } why && wish(bare[..why.Index])) return why.Groups["why"].Value.Trim();
        if (Regex.Match(bare, @"^(?<why>.{4,}?)[\s,]+(?:so|and)\s+(?:i\s+)?(?:need|want|would|have\s+to|am|must|will)\b(?<wish>.*)$", NoCase) is { Success: true } first && wish(first.Groups["wish"].Value)) return first.Groups["why"].Value.Trim();
        return wish(bare) && !SaysLateEn.IsMatch(bare) ? string.Empty : bare;
    }

    // ---------- the letter ----------

    /// <summary>The letter for leave and for a later hand-in; for anything else <see cref="Plain"/>.</summary>
    /// <param name="told">A reason the program has no English words for, put into English by the model; for an English letter asked for in Chinese.</param>
    public static string Write(Letter letter, DateTime today, string? told = null)
    {
        var chinese = !letter.InEnglish && Chinese(letter.Whole);
        var teacher = Who(letter.To) == Person.Teacher;
        var (days, course) = (DaysIn(letter, today, chinese), CourseIn(letter));
        if (letter.InEnglish) return WriteEnglish(letter, today, days, course, teacher, told);
        return letter.Kind switch
        {
            Kind.Leave => chinese ? LeaveInZh() : LeaveInEn(),
            Kind.Later => chinese ? LaterInZh() : LaterInEn(),
            _ => Plain(letter.Request, letter.Says, letter.To, letter.Mail)
        };

        string LeaveInZh()
        {
            var why = letter.Says.Length == 0 ? $"因为 {Blank}（原因）" : letter.Says.Split('，').All(c => NoWhyZh.IsMatch(c)) ? $"{letter.Says}，因为 {Blank}（原因）" : letter.Says;
            var day = days.Length > 0 ? days : $"{Blank}（日期）";
            var ask = Regex.Match(letter.Whole, "[病事]假").Value is { Length: > 0 } named ? "请" + named : "请假";
            var length = Regex.Match(letter.Whole, @"请(?:个)?(?<n>[半一两二三四五六七八九十\d]+个?(?:天|周|星期))的?(?<k>[病事]?)假");
            var name = course is null ? $" {Blank}（课号或课名）" : Spaced(course);
            var body = length.Success && Regex.IsMatch(length.Groups["n"].Value, "^(?:半|一|1)个?天$") && days.Length > 0 && !teacher ? $"{why}，{day}想请{length.Groups["n"].Value}{length.Groups["k"].Value}假。"
                : length.Success ? $"{why}，想从 {day}起请{length.Groups["n"].Value}{length.Groups["k"].Value}假" + (teacher ? $"，缺的课是{name.TrimEnd()}。" : "。")
                : teacher ? $"{why}，{day}的{name}课想{ask}。" : $"{why}，{day}想{ask}。";
            return Compose(letter.Mail ? $"请假：{(teacher ? name.Trim() : day)}" : null, body, letter.To, true, signed: true);
        }

        string LaterInZh()
        {
            var part = letter.Says.Split('，').FirstOrDefault(PartZh.IsMatch);   // "我这部分想晚两天交"
            var reason = string.Join("，", letter.Says.Split('，').Where(c => c != part));
            var why = reason.Length > 0 ? reason : $"因为 {Blank}（原因）";
            var thing = part ?? (Regex.Match(letter.Whole, WorkZh).Value is { Length: > 0 } named ? named : $" {Blank}（作业名称）");
            var until = Regex.Matches(letter.Whole, @"(?:延(?:期|后|长)?到|推迟到|晚(?:点)?到|宽限到)(?<d>[^，,。交]{1,12})").Select(m => One(m.Groups["d"].Value, today)).FirstOrDefault(d => d is not null);
            var length = Regex.Match(letter.Whole, @"(?:晚交?|迟交?|延期|延后|延长|推迟|宽限)(?<n>[一两二三四五六七八九十几\d]+个?(?:天|周|星期|小时))");
            var wish = until is { } day ? $"想申请延期到 {Day(day, today, true, null)}" : length.Success ? $"想晚{length.Groups["n"].Value}交" : $"想申请延期到 {Blank}（日期）";
            var name = course is null ? $" {Blank}（课号或课名）" : Spaced(course);
            return Compose(letter.Mail ? $"申请延期：{name.Trim()}" : null, $"{why}，{name.TrimStart()}{(part is null ? "的" : "里")}{thing}{wish}，不知道可不可以？", letter.To, true, signed: true);
        }

        string LeaveInEn()
        {
            var day = days.Length == 0 ? $"on {Blank} (date)" : days.StartsWith("from ", StringComparison.Ordinal) ? days : "on " + days;
            var name = course ?? $"{Blank} (course code)";
            var length = Regex.Match(letter.Whole, @"\b(?<n>(?:a\s+)?few|two|three|four|five|\d+)[\s-]+days?\s+(?:off|(?:of\s+)?(?:\w+\s+)?leave)\b", NoCase);
            var ask = length.Success && days.Length == 0 ? $"I would like to ask for {(length.Groups["n"].Value.EndsWith("few", StringComparison.OrdinalIgnoreCase) ? "a few" : length.Groups["n"].Value.ToLowerInvariant())} days of leave, starting {day}"
                : $"I would like to ask for leave{(teacher ? $" from the {name} class" : string.Empty)} {day}";
            var why = letter.Says.Length > 0 && !Regex.IsMatch(letter.Says, @"\b(?:because|since|as)\b", NoCase) && letter.Says.Split(". ").All(c => NotComingEn.IsMatch(c) && !SickEn.IsMatch(c) && !Regex.IsMatch(c, @"\b(?:so|and|due)\b", NoCase))
                ? $"{letter.Says} because {Blank} (reason)" : letter.Says;
            return Compose(letter.Mail ? $"Absence{(teacher ? $" from {name}" : string.Empty)} {day}" : null,
                why.Length > 0 ? $"{Sentences(why)} {ask}." : $"{ask} because {Blank} (reason).", letter.To, false, signed: true);
        }

        string LaterInEn()
        {
            var thing = Regex.Match(letter.Whole, @"\b(?:lab\s+report|report|essay|assignment|project|homework|paper|chapter|section|part)\b", NoCase).Value.ToLowerInvariant() is { Length: > 0 } named ? named : $"{Blank} (name of the work)";
            var until = Regex.Matches(letter.Whole, @"\b(?:until|till|to|by)\s+(?<d>(?:next\s+)?[A-Za-z]+(?:\s+\d{1,2})?|\d{1,2}(?:st|nd|rd|th)?\s+[A-Za-z]+)", NoCase).Select(m => One(m.Groups["d"].Value, today)).FirstOrDefault(d => d is not null);
            // "a two-day extension", "two days late", "three more days"; not "I have been sick for two days"
            var longer = Regex.Match(letter.Whole, @"\b(?<n>a\s+few|an?|one|two|three|four|five|\d+)[\s-]+(?:(?<u>day|week|hour)s?[\s-]+(?:extension|late|more)|(?:more|extra)\s+(?<u>day|week|hour)s?)\b", NoCase);
            var what = $"the {course ?? $"{Blank} (course code)"} {thing}";
            var ask = until is null && longer.Success
                ? $"I would like to ask for an extension of {longer.Groups["n"].Value.ToLowerInvariant()} {longer.Groups["u"].Value.ToLowerInvariant()}{(Regex.IsMatch(longer.Groups["n"].Value, "^(?:an?|one|1)$", NoCase) ? string.Empty : "s")} for {what}."
                : $"I would like to ask for an extension for {what} until {(until is { } day ? Day(day, today, false, null) : $"{Blank} (date)")}.";
            return Compose(letter.Mail ? $"Extension for {course ?? $"{Blank} (course code)"}" : null,
                letter.Says.Length > 0 ? $"{Sentences(letter.Says.Split(". ").All(c => SaysLateEn.IsMatch(c) && !Regex.IsMatch(c, @"\b(?:because|since|as|so|due)\b", NoCase)) ? $"{letter.Says} because {Blank} (reason)" : letter.Says)} {ask}" : $"{ask} The reason is {Blank} (reason).", letter.To, false, signed: true);
        }
    }

    /// <summary>Whom a request to write names, for <see cref="Plain"/>: "帮我发一条通知给组员"; empty when nobody.</summary>
    public static string Recipient(string request) =>
        Regex.Match(request, "(?:给|跟|向|对|告诉|通知)(?<to>" + PersonZh + ")", NoCase) is { Success: true } zh ? zh.Groups["to"].Value.Trim()
        : Regex.Match(request, @"(?:给|跟|向|对|告诉|通知)\s*(?<to>(?:dr|mr|ms|mrs|prof|professor)\.?\s+[a-z]+)", NoCase) is { Success: true } titled ? titled.Groups["to"].Value.Trim()   // 「写一封英文邮件给 Dr Lim」
        : Regex.Match(request, @"\b(?:to|e-?mail|text|message|tell|telling|let|inform|notify)\s+(?<to>" + OutsideAsk.PersonEn + @")\b", NoCase).Groups["to"].Value.Trim();

    /// <summary>What the student said, with a greeting, a thank-you and a place for the name: when no model writes it, or none manages to.</summary>
    public static string Plain(string request, string says, string to, bool mail)
    {
        var chinese = Chinese(request + says);
        var body = says.Trim().TrimEnd('。', '.', '！', '!', '？', '?', '，', ',');
        if (chinese)
            body = string.Join("，", body.Split('，').Select(c =>
                Regex.Match(c, @"^我?(?:想)?(?:请问|问|请教|咨询|打听)(?:一?下|问)?(?:他|她|老师|他们|大家)?(?<q>.{2,})$") is { Success: true } asked ? "想请问一下" + asked.Groups["q"].Value
                : Regex.IsMatch(c, @"^(?:想)?(?:跟|向)?(?:他|她|老师)?(?:道个?歉|说声?(?:对不起|抱歉))$") ? "很抱歉"
                : Regex.IsMatch(c, @"^(?:解释|说明)(?:一?下)?(?:情况|原因)?$") ? "跟您说明一下情况"
                : Regex.IsMatch(c, "^(?:约|预约|申请|请求|借)") ? "想" + c : c)) is var said && WithSorry(request, said) is { } sorry && sorry != said ? sorry : said + "。";
        else if (Regex.Match(request, @"\b(?:to\s+ask|asking|and\s+ask|to\s+find\s+out|to\s+check|to\s+see)\b.+$", NoCase) is { Success: true } tail && AsksEn.Match(tail.Value) is { Success: true } asks)
        {
            var question = asks.Groups["q"].Value.Trim().TrimEnd('.', '?');
            // "asking the lecturer" + "how much quiz 2 is worth": whom is asked is no question, what they said is (12-25: "How much quiz 2 is worth. I would like to ask the lecturer.")
            var whom = Regex.IsMatch(question, "^" + OutsideAsk.PersonEn + "$", NoCase);
            if (whom && Regex.IsMatch(body, @"^(?:how|what|when|where|which|who|why|if|whether|about|for)\b", NoCase)) return to.Length == 0 && !mail ? $"I would like to ask {body}." : Compose(null, $"I would like to ask {Regex.Replace(body, @"^(if|whether)\s+(?:he|she|they)\b", "$1 you", NoCase)}.", to, chinese, signed: mail);
            var rest = Regex.Replace(body, @"[.\s]*" + Regex.Escape(question) + "$", string.Empty);
            body = (rest.Length > 0 ? Sentences(rest) + " " : string.Empty) + $"I would like to ask {question}.";
        }
        else body = Sentences(Regex.IsMatch(body, @"^for\s", NoCase) && Regex.IsMatch(request, @"\bthank", NoCase) ? "thank you " + body
            : Regex.IsMatch(request, @"\bapolog", NoCase) && !Regex.IsMatch(body, @"\b(?:sorry|apolog)", NoCase) ? "I'm sorry. " + Regex.Replace(body, @"^(?:because|for|as)\s+", string.Empty, NoCase)
            : Regex.IsMatch(body, @"^to\s", NoCase) ? "I would like " + body : Regex.Replace(body, @"(?<=^|\. )about\s", "this is about ", NoCase));
        // "I can't come on tuesday", 「周二来不了」 (12-25): a day with its capital, and who cannot come
        body = chinese ? WhoComes.IsMatch(body) ? "我" + body : body : DayNames.Replace(body, m => char.ToUpperInvariant(m.Value[0]) + m.Value[1..]);
        return to.Length == 0 && !mail ? body : Compose(null, body, to, chinese, signed: mail);
    }

    private static readonly Regex DayNames = new(@"\b(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday|january|february|april|june|july|august|september|october|november|december)\b|\bmarch\b(?=\s+\d)|(?<=\d\s)march\b|\bmay\b(?=\s+\d)|(?<=\d\s)may\b", RegexOptions.CultureInvariant),
        WhoComes = new(@"^(?:(?:今[天晚]|明[天晚早]|后天|大后天|(?:下下?|这|本)?个?(?:周|星期|礼拜)[一二三四五六日天末]?|\d{1,2}月\d{1,2}[日号]|\d{1,2}[日号]|早上|上午|中午|下午|晚上|这次|到时候)[的\s]*)+(?:可能|应该|大概|恐怕|实在)?(?:来不了|去不了|到不了|赶不上|赶不过|来不及|不能[来去到参]|没法[来去到参]|不来|不去|没空|没时间|有事|有课|要?(?:会)?(?:迟到|晚到)|(?:想|要)?请假|不舒服|生病)", RegexOptions.CultureInvariant);

    /// <summary>A letter of apology that does not say sorry yet.</summary>
    public static string WithSorry(string request, string says) => request.Contains("道歉", StringComparison.Ordinal) && !Regex.IsMatch(says, "抱歉|对不起|道歉") ? says.Trim().TrimEnd('。', '.', '！', '!', '，', ',') + "，很抱歉。" : says;

    /// <summary>
    /// E30 (12-24): "an email to Dr Quill saying my part will be a day late" came back as that one sentence, with nobody's name in it (3B, 7B). A mail or a letter
    /// that a model wrote without a greeting gets the program's, and its ending when it has none; one that greets somebody stays as it is. So does a message, unless
    /// it is no more than what the student said (「帮我写几句话给组长，说我这部分明天才能交」, built-in 1.5B).
    /// </summary>
    /// <param name="says">What the text was to say, in the student's words.</param>
    public static string Greeted(string text, string request, string says)
    {
        var body = text.Trim();
        var lines = body.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var mail = WorkNow.IsLetter(request);
        if (lines.Count == 0 || !mail && !WorkNow.Unchanged((request, says), body) || Recipient(request) is not { Length: > 0 } to || lines.Take(3).Any(WorkNow.Greets)) return text;
        var chinese = Chinese(body);
        if (body.Contains(to, StringComparison.OrdinalIgnoreCase))
        {
            var opens = Regex.Match(body, @"^[^\p{L}\n]*" + Regex.Escape(to) + (chinese ? string.Empty : @"\s*(?:[,:]\s*|\n\s*)"), NoCase);
            if (!mail || chinese && opens.Success) return text;
            // "I … would appreciate it if Ms Tan could inform me" (7B, 12-24): the mail speaks about the one it goes to
            if (!chinese && !opens.Success) return says.Length > 1 ? Plain(request, says, to, mail) : text;
            // "( ) Ms Tan," (built-in 1.5B), "Ms Tan, I hope …" (3B): the bare name opens a chat, not a mail
            if (!chinese && opens.Length < body.Length) body = char.ToUpperInvariant(body[opens.Length]) + body[(opens.Length + 1)..];
        }

        if (lines.Count == 1 && !Regex.IsMatch(body, @"[\p{P}\p{S}]$")) body += chinese ? "。" : ".";
        // a chat message to somebody who is no teacher is one line, not a letter
        if (!mail && Who(to) == Person.Other && Compose(null, body, to, chinese, signed: false) is var line)
            return line[..^body.Length].TrimEnd('\n', '：', ',').Replace("，你好", "你好") + (chinese ? "，" : "! ") + body;

        var whole = Compose(null, body, to, chinese, signed: mail);
        return lines.TakeLast(3).Any(l => EndsLetter.IsMatch(l)) ? whole[..(whole.IndexOf(body, StringComparison.Ordinal) + body.Length)] : whole;
    }

    /// <summary>
    /// 12-24: 「给小组群写一条消息，提醒大家今晚把自己那部分发给我」 came back as 「提醒大家今晚把自己那部分发给我。」 from all three models: what was asked for, not what the group is to read.
    /// </summary>
    public static string ToThem(string text)
    {
        if (ToAllZh.Match(text) is { Success: true } zh)
        {
            var (rest, all) = (zh.Groups["rest"].Value, zh.Groups["all"].Success);
            return (all ? "大家好，" : string.Empty) + (AsksThemZh.IsMatch(rest) ? all ? "请" : "记得" : string.Empty) + rest;
        }

        if (ToAllEn.Match(text) is not { Success: true } en) return text;
        var (told, hi, one) = (en.Groups["rest"].Value, en.Groups["hi"].Value, en.Groups["one"].Success);
        if (en.Groups["do"].Success)
        {
            foreach (var (they, you) in one ? HimYou : ThemYou) told = Regex.Replace(told, $@"\b(?:{they})\b", you, NoCase);
            told = "please " + told;
        }

        if (hi.Length == 0 && !one) hi = "Hi everyone, ";
        return hi.TrimEnd().EndsWith(',') || told.Length == 0 ? hi + told : hi + char.ToUpperInvariant(told[0]) + told[1..];
    }

    private static readonly (string They, string You)[] ThemYou = [("their", "your"), ("theirs", "yours"), ("they|them", "you"), ("themselves", "yourselves")],
        HimYou = [("his|her", "your"), ("hers", "yours"), ("he|she|him", "you"), ("himself|herself", "yourself")];

    private static readonly Regex ToAllZh = new(@"^\s*(?:提醒|告诉|通知|告知)(?:一下)?(?:(?<all>大家|各位(?:同学|组员)?|同学们|组员们?|全组|所有人|全班(?:同学)?)|他们?|她们?|对方)(?:一下)?\s*[，,：:]?\s*(?<rest>[^，,：:\s].+)$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex AsksThemZh = new(@"^(?:(?:[今明后][天晚早]|今明两天|(?:这|本|下)?个?(?:周|星期|礼拜)[一二三四五六日天末]|\d{1,2}月\d{1,2}[日号]|\d{1,2}[日号]|早上|上午|中午|下午|晚上|傍晚|[一二三四五六七八九十两\d]{1,3}(?:点半?|[:：]\d{2}))\s*)*(?:之前|以前|前)?\s*(?:都)?(?:把|将|带|交|发|准备|完成|记得|不要|别|来|到场|看|填|回复|参加|提前|提交|确认|检查|各自|签)", RegexOptions.CultureInvariant);
    private const string AllEn = @"(?:(?<one>him|her)|everyone|everybody|them|all(?:\s+members)?|(?:the|my|our)\s+(?:whole\s+)?(?:group|team|class|members|teammates|group\s*mates))";
    private static readonly Regex ToAllEn = new(@"^\s*(?<hi>(?:hi|hello|hey|dear)\b[^\n,.!:]{0,30}[,.!:]?\s+)?(?:(?:remind|ask|tell)(?:ing)?\s+" + AllEn + @"\s+(?:(?<do>to)\s+|that\s+)|let(?:ting)?\s+" + AllEn + @"\s+know\s+(?:that\s+)?)(?<rest>\S.+)$", NoCase | RegexOptions.Singleline);

    private static readonly Regex EndsLetter = new(@"谢谢|感谢|此致|敬礼|祝好|^(?:学生|姓名)[：:]|\b(?:thanks?|thank\s+you|regards|sincerely|yours|cheers)\b", NoCase);

    /// <summary>It goes to somebody by name or kind who is no teacher and no office: a roommate, a friend, the group.</summary>
    public static bool IsToAFriend(string request) => Recipient(request) is { Length: > 0 } to && Who(to) == Person.Other;

    private enum Person { Teacher, Senior, Other }

    private static Person Who(string to) =>
        Regex.IsMatch(to, @"导师|辅导员|班主任|老板|经理|主管|教练|房东|客服|面试官|教务处|学院|系里|公司|\b(?:supervisor|advisor|boss|manager|coach|faculty|department|office|school|landlord|clinic|bank)\b", NoCase) ? Person.Senior
        : Regex.IsMatch(to, @"老师|教授|讲师|助教|\b(?:lecturer|teacher|tutor|prof(?:essor)?|dr|mrs?|ms)\b", NoCase) || to.Length == 0 ? Person.Teacher : Person.Other;

    private static string Compose(string? subject, string body, string to, bool chinese, bool signed)
    {
        var (who, text) = (Who(to), new StringBuilder());
        var atWork = Regex.IsMatch(to, @"老板|经理|主管|房东|客服|面试官|公司|\b(?:boss|manager|landlord|bank|clinic)\b", NoCase);
        if (subject is not null) text.Append(chinese ? "主题：" : "Subject: ").Append(subject).Append("\n\n");
        if (chinese)
        {
            var name = Regex.Replace(to, "^我们?的?", string.Empty);
            text.Append(who == Person.Other
                ? Regex.IsMatch(name, "群|组里|班里|小组|大家|组员|们$") ? "大家好" : name.Length == 0 || name is "他" or "她" ? "你好" : name + "，你好"
                : Regex.IsMatch(name, @"^(?:欧阳|司徒|上官|[\u4e00-\u9fff])(?:老师|教授|导师|经理)$") && !Regex.IsMatch(name, "^[他你她课班各]") ? name + "您好"
                : Regex.Match(name, "辅导员|班主任|教授|经理|老板|教练").Value is { Length: > 0 } title ? title + "您好" : atWork ? "您好" : "老师您好").Append("：\n\n");
        }
        else
            text.Append(Regex.Match(to, @"\b(?:dr|mr|ms|mrs|prof|professor)\.?\s+(?!who\b|for\b|that\b|and\b|to\b)[a-z]+", NoCase) is { Success: true } named ? "Dear " + Titled(named.Value)
                : who == Person.Other ? "Hi" : $"Dear {Blank} ({(who == Person.Teacher ? "lecturer's name" : "name")})").Append(",\n\n");
        text.Append(body);
        if (who != Person.Other || signed) text.Append("\n\n").Append(chinese ? who == Person.Other ? "谢谢。" : "麻烦您了，谢谢。" : "Thank you.");
        if (signed && who != Person.Other)
            text.Append(chinese ? atWork ? $"\n\n{Blank}（姓名）" : $"\n\n学生：{Blank}（姓名、学号）" : $"\n\nRegards,\n{Blank} ({(atWork ? "your name" : "your name and student ID")})");
        return text.ToString();
    }

    private static string Titled(string name) => string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));

    /// <summary>Each clause a sentence with a capital: "i'm sick" is "I'm sick."</summary>
    private static string Sentences(string says) => string.Join(' ', says.Split(". ", StringSplitOptions.RemoveEmptyEntries).Select(s => Regex.Replace(s.Trim().TrimEnd('.'), @"\bi\b", "I")).Where(s => s.Length > 0)
        .Select(s => char.ToUpperInvariant(s[0]) + s[1..] + "."));

    private static string Spaced(string course) => char.IsAscii(course[0]) ? $" {course} " : course;

    /// <summary>The days of the leave that were said, today or later: not since when somebody is ill, nor what is due that day.</summary>
    private static string DaysIn(Letter letter, DateTime today, bool chinese)
    {
        var said = Regex.Replace(RelativeDates.SpelledOut(letter.Whole, today), @"(?:从|自)[^，,。]{1,8}?(?:开始|起|就)|上个?(?:周|星期|礼拜)[一二三四五六日天]?|前几天|昨[天晚]|前天|[^，,。]{0,8}(?:截止|要交)[^，,。]*|\b(?:since|last|due)\s+(?:on\s+)?(?:last\s+)?\w+|\byesterday\b", " ", NoCase);
        var days = ImageEvents.DatesIn(said, today).Select(d => d.Date.Date).Where(d => d >= today.Date).Distinct().Order().ToList();
        if (days.Count == 0 && Regex.IsMatch(said, @"今[天晚]|\b(?:today|tonight)\b", NoCase)) days.Add(today.Date);
        if (days.Count is 0 or > 3) return string.Empty;
        // "周一到周三", "from Monday to Wednesday"
        if (days.Count == 2 && Regex.IsMatch(letter.Whole, DayZh + "(?:到|至|[-–~])" + DayZh + @"|\b\w+day\s*(?:to|until|till|through|[-–])\s*\w+day\b", NoCase))
            return chinese ? $"{Day(days[0], today, true, null)}到{Day(days[1], today, true, null)}" : $"from {Day(days[0], today, false, null)} to {Day(days[1], today, false, null)}";
        var part = days.Count > 1 ? null : Regex.Match(said, @"上午|下午|晚上|\b(?:morning|afternoon|evening)\b", NoCase).Value.ToLowerInvariant();
        return string.Join(chinese ? "、" : " and ", days.Select(d => Day(d, today, chinese, part)));
    }

    private static DateTime? One(string words, DateTime today) => ImageEvents.DatesIn(RelativeDates.SpelledOut(words, today), today).Select(d => (DateTime?)d.Date.Date).FirstOrDefault(d => d >= today.Date);

    private static string Day(DateTime day, DateTime today, bool chinese, string? part)
    {
        if (chinese) return $"{AnswerDates.Date(day, today, "zh")}（{RelativeDates.ZhWeekdays[(int)day.DayOfWeek]}）{part}";
        part = part switch { "上午" => "morning", "下午" => "afternoon", "晚上" => "evening", _ => part };   // an English letter asked for in Chinese
        var date = day.ToString(day.Year == today.Year ? "d MMMM" : "d MMMM yyyy", CultureInfo.InvariantCulture);
        return string.IsNullOrEmpty(part) ? $"{day.DayOfWeek}, {date}" : $"{day.DayOfWeek} {part}, {date}";
    }

    private static readonly Regex KnownCourse = new("(?:数据库|数学|高数|微积分|线性代数|线代|概率论|概率|统计学?|物理|化学|生物|英语|马来语|编程|程序设计|数据结构|操作系统|计算机网络|软件工程|人工智能|机器学习|算法|经济学|会计|管理学|历史|哲学|心理学)"
        + @"(?=的?(?:课|作业|实验|报告|论文|项目|小测|考试|老师))|\b(?:database|maths?|calculus|linear\s+algebra|statistics|physics|chemistry|biology|english|programming|operating\s+systems?|networks?|software\s+engineering|machine\s+learning|algorithms|economics|accounting|history|psychology)"
        + @"(?=\s+(?:class|lecture|tutorial|lab|assignment|report|essay|project|homework|paper)\b)", NoCase);

    /// <summary>The course as said: a code, "数据库作业", "高数老师", "my maths lecturer"; null when none was.</summary>
    private static string? CourseIn(Letter letter)
    {
        if (Regex.Match(letter.Whole, @"(?<![A-Za-z0-9])[A-Z]{2,5} ?\d{3,4}[A-Z]?(?![A-Za-z0-9])") is { Success: true } code) return code.Value;
        if (KnownCourse.Match(letter.Whole) is { Success: true } known) return known.Value;
        return Regex.Match(letter.To, @"^(?:my|our|the)\s+(?<c>[\w-]+)\s+(?:lecturer|teacher|tutor|professor|prof)$", NoCase) is { Success: true } en
            && !Regex.IsMatch(en.Groups["c"].Value, "^(?:new|old|class|course|favou?rite|other|main|current|university|school|head|lab)$", NoCase) ? en.Groups["c"].Value : null;
    }
}
