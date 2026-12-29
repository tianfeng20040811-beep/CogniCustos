using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-24 (ruling 2 of the calendar questions: what the calendar holds is told by the program, never by the model): "组会是什么时候", "when is my exam",
/// "离考试还有几天". The entry or the task of that name is looked up; with none of that name the question goes on as before.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const int MostFound = 5;

    private static readonly Regex WhenAsked = new(
        @"^(?:请问|那么?|所以)?\s*(?:帮我(?:看看|查一?下|看一?下))?\s*(?:[我咱]们?的?)?(?<next>下一?[次场节个]|最近的?一?[次场节个])?的?(?<t>[^，,。；;：:?？\n]{1,24}?)(?<due>交|截止|到期)?都?(?:是|在|要|会|定在?)?\s*(?:什么时候|啥时候|哪[一几]?天|几月几[号日]|几[号日]|周几|星期几|礼拜几|几点)(?<due>交|截止|到期)?(?:开始|开|考|上|举行|进行)?(?:的|来着)?[呢啊呀]?\s*[?？。]?$"
        + @"|^(?:so\s+|and\s+|hey\s+)?(?:when|what\s+(?:day|time|date))(?:['’]?s|\s+is|\s+are)\s+(?:my|the|our)\s+(?<next>next\s+|first\s+|upcoming\s+)?(?<t>[^,;:?\n]{2,40}?)(?<due>\s+due)?\s*[?.]?$"
        // W19: asked with the doing in front: "我什么时候要交那个复习", "when do I have to hand in the report", "when does my exam start"
        + @"|^(?:请问|那么?|所以)?\s*[我咱]们?(?:是)?(?:什么时候|啥时候|哪[一几]?天|几[号日]|周几|星期几|几点)(?:需?要|得|该|会)?(?:去)?(?<due>提?交)?(?:考|开|上|见|做|参加|有)?(?:那|这)?[个份场节次]?(?<t>[^，,。；;：:?？\n]{2,24}?)[呢啊呀]?\s*[?？。]?$"
        + @"|^(?:so\s+|and\s+|hey\s+)?(?:when|what\s+(?:day|time|date))\s+(?:do|does|will|must|should)\s+(?:i\s+(?:have\s+to\s+|need\s+to\s+)?(?:(?<due>hand\s+in|submit|turn\s+in|finish)|have|take|sit|go\s+to|attend|meet|start)\s+)?(?:my|the|our|that|this)\s+(?<next>next\s+)?(?<t>[^,;:?\n]{2,40}?)(?:\s+(?:start|begin|end|finish|take\s+place|happen))?\s*[?.]?$"
        // somebody they see: "when am I seeing Miro", "what day do I meet the tutor"
        + @"|^(?:so\s+|and\s+|hey\s+)?(?:when|what\s+(?:day|time|date))\s+(?:am|do|will)\s+(?:i|we)\s+(?:be\s+)?(?<next>next\s+)?(?:see(?:ing)?|meet(?:ing)?(?:\s+with)?|visit(?:ing)?|hav(?:e|ing)\s+(?:lunch|dinner|coffee)\s+with)\s+(?:my\s+|the\s+|our\s+)?(?<t>[^,;:?\n]{2,40}?)(?:\s+next)?\s*[?.]?$", Loose),
        HowManyDays = new(@"(?:还有|还剩|还差|剩下?|离|距).{0,24}(?:多少|几)天|\bhow\s+many\s+(?:more\s+)?days\b", Loose),
        DaysLeft = new(
        @"^(?:请问|那么?)?\s*(?:距离|离|距)?\s*(?:[我咱]们?的?)?(?<next>下一?[次场节个])?(?<t>[^，,。；;：:?？\n]{1,24}?)(?:开始|来临|截止)?\s*(?:还有|还剩|还差|剩)下?\s*(?:多少天|几天|多久|多长时间)[了呢啊呀]?\s*[?？。]?$"
        + @"|^(?:请问|那么?)?\s*(?:还有|还剩|还差)\s*(?:多少天|几天|多久)\s*(?:就|才|到|是)?要?(?:[我咱]们?的?)?(?<t>[^，,。；;：:?？\n]{1,24}?)[了呢啊呀]?\s*[?？。]?$"
        + @"|^how\s+(?:many\s+(?:more\s+)?days|long|much\s+time)(?:\s+(?:are\s+(?:there|left)|is\s+(?:it|there|left)|do\s+i\s+have|have\s+i\s+got|left|more|remain(?:ing)?))*\s+(?:until|till|til|to|before)\s+(?:my|the|our)?\s*(?<next>next\s+)?(?<t>[^,;:?\n]{2,40}?)\s*[?.]?$"
        // "how many days left for assignment 2" (12-25: the built-in model counted three of five)
        + @"|^(?:(?:so|and)\s+)?how\s+many\s+(?:more\s+)?days\s+(?:(?:are\s+there|do\s+i\s+(?:still\s+)?have|have\s+i\s+got|is\s+there|is\s+it)\s+)?(?:left\s+|more\s+|remaining\s+)?(?:for|on)\s+(?:my\s+|the\s+|our\s+)?(?<t>[^,;:?\n]{2,40}?)(?:\s+left)?\s*[?.]?$"
        // "how long do I have for the essay", "how much time is left for the lab report"
        + @"|^(?:(?:so|and)\s+)?how\s+(?:long|much\s+(?:more\s+)?time)\s+(?:do\s+(?:i|we)\s+(?:still\s+)?have|have\s+(?:i|we)\s+(?:still\s+)?got|is\s+(?:there|left))(?:\s+left)?\s+(?:for|on|to\s+(?:do|finish|write|complete|submit|hand\s+in))\s+(?:my\s+|the\s+|our\s+)?(?<t>[^,;:?\n]{2,40}?)(?:\s+left)?\s*[?.]?$"
        // "how long until the essay is due"
        + @"|^(?:(?:so|and)\s+)?how\s+(?:long|many\s+(?:more\s+)?days)\s+(?:is\s+(?:it|there)\s+)?(?:until|till|til|before)\s+(?:my\s+|the\s+|our\s+)?(?<t>[^,;:?\n]{2,40}?)\s+(?:is|are)\s+(?:due|over|on)\s*[?.]?$", Loose),
        KindExam = new(@"^(?:考试?|测验|小测|exams?|tests?|quiz(?:zes)?)$", Loose), KindMeet = new(@"^(?:会议?|开会|meetings?|(?<own>小?组会|(?:小组|组内)?(?:讨论|开会)|(?:group|team|project)\s*(?:meetings?|discussions?)|discussions?))$", Loose), KindClass = new(@"^(?:上?课|class(?:es)?|lectures?)$", Loose),
        TitleExam = new(@"考|测|\b(?:exams?|tests?|quiz(?:zes)?|midterms?|finals?)\b", Loose), TitleMeet = new(@"会(?!计|员|话)|讨论|\b(?:meetings?|discussions?)\b", Loose), TitleClass = new(@"课|讲座|\b(?:class|lecture|tutorial|lab)\b", Loose),
        // 几点开始, 在哪: about the one line the program has just listed
        // and 「在哪考」, "which room is it in"
        DetailAlone = new(@"^(?:那|是)?\s*(?:几点(?:开始|结束|开?考)?|什么时候(?:开始)?|在?(?:哪里?|哪儿|什么地方|哪个(?:教室|考场|地方|房间))(?:考试?|上课?|开会?|见面?|举行|集合)?)[呢啊呀的]?\s*[?？。]?$|^(?:and\s+)?(?:where|when|what\s+time|(?:in\s+)?(?:which|what)\s+(?:room|hall|venue))(?:(?:['’]?s|\s+is)\s+(?:it|that)(?:\s+(?:held|in|at))?)?\s*[?.]?$", Loose),
        // 「那我还剩几天复习」, "how many days do I have to revise": said right after the day of one thing was told
        LeftAlone = new(@"^(?:那么?|所以|这样)?\s*(?:[我咱]们?)?\s*(?:还有|还剩|还差|剩)下?\s*(?:多少天|几天|多久|多长时间)\s*的?(?:时间)?(?:可以|能|来|去)?(?:复习|准备|看书|刷题)?[了呢啊呀]?\s*[?？。]?$"
            + @"|^(?:(?:so|and|ok(?:ay)?)[,\s]+)*how\s+(?:many\s+(?:more\s+)?days|long|much\s+time)(?:\s+(?:do\s+(?:i|we)\s+(?:still\s+)?have|have\s+(?:i|we)\s+got|is\s+(?:that|it|there)|are\s+(?:there|left)|left|to\s+go|until\s+(?:then|that|it)|from\s+now))*(?:\s+(?:to|for)\s+(?:revise|study|prepare|revision))?\s*[?.]?$", Loose),
        // 「作业2呢，啥时候交」 is 「作业2啥时候交」
        NamedThenAsked = new(@"^(?<n>[^，,。？?\n]{2,40}?)\s*呢[，,\s]+(?=(?:是|要|在|得)?(?:什么时候|啥时候|哪[一几]?天|几[点号日]|周几|星期几))", Loose);

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>A picture or a notice came with one of the last turns: "考试是哪天" with no day in it is about that.</summary>
    private bool JustPasted()
    {
        // 12-29: a picture anywhere before in the talk switched the calendar's own answers off for all that followed
        lock (_turns) return _lastImage is not null && _onPicture || Told().TakeLast(3).Any(t => t.Question.Contains('\n'));
    }

    /// <summary>The name of the one thing the question asks the day of, when it is the student's own: not "我什么时候有空", "我的下一个截止日期是哪天".</summary>
    private string? NamedAsked(string message)
    {
        var said = AskedPlain(message);
        if (said.Length is 0 or > 60 || JustPasted() || ImageEvents.DatesIn(said, FrameClock().Date).Count > 0 || DayAsked.IsOther(said)) return null;
        var asked = DaysLeft.Match(said) is { Success: true } left ? left : WhenAsked.Match(said);
        var name = asked.Success ? ThingAsked(asked, said) : string.Empty;
        var kind = KindExam.IsMatch(name) || KindMeet.IsMatch(name) || KindClass.IsMatch(name);
        return asked.Success && name.Length > 0 && (kind || DayAsked.SaysOwn(said) || OtherTongue.IsActivity(name)) && !NoName.IsMatch(name) ? name : null;
    }

    private static string AskedPlain(string message) => WhenFirst(PlainAsked(message));

    /// <summary>「小组会几点」 (window, 12-25) is 小组会|几点, not 小组|会几点: three entries with 小组 in the name were listed. 「考试会在哪天」 keeps its 会.</summary>
    private static string ThingAsked(Match asked, string said)
    {
        var (t, name) = (asked.Groups["t"], asked.Groups["t"].Value.Trim());
        return said[(t.Index + t.Length)..].TrimStart().StartsWith('会') && MeetsBefore.IsMatch(name) ? name + "会" : name;
    }

    /// <summary>
    /// Whole check, 12-24: "What time is Quiz 1 and where?" was answered "not available in the stored documents" with the quiz in the calendar. The line that is told has the
    /// place in it, so only the asking for the time is left; with no place noted, T179 says so.
    /// </summary>
    private static string WhenFirst(string said)
    {
        if (WhenAndWhere.Match(said) is { Success: true } both) return both.Groups["w"].Value + " " + said[(both.Index + both.Length)..];
        return WhereToo.Match(said) is { Success: true, Index: > 0 } tail && JustWhen.IsMatch(said[..tail.Index]) ? said[..tail.Index].TrimEnd(' ', ',', '，', '、') : said;
    }

    private const string RoomZh = "(?:教室|课室|房间|考场|礼堂|楼|地方|地点|校区)",
        WhereZh = "(?:在?(?:哪里?|哪儿|什么地方|哪[个间栋]?" + RoomZh + "|几号楼|几楼|几号教室))",
        WhereEn = @"(?:where|(?:in\s+|at\s+)?(?:which|what)\s+(?:room|hall|venue|building|place))";

    private static readonly Regex WhenAndWhere = new(@"^(?:(?:so|and|hey|ok(?:ay)?)[,\s]+)*(?:(?<w>when|what\s+(?:time|day|date))\s*(?:,|and|&)\s*where|where\s*(?:,|and|&)\s*(?<w>when|(?:at\s+)?what\s+(?:time|day|date)))\b\s*", Loose),
        WhereToo = new(@"[\s，,、]*(?:还有|以及|而且|和|又|并且)?\s*(?:(?:地点|位置)\s*)?是?" + WhereZh + @"(?:考|上课?|开会?|见面?|举行|集合)?[呢啊呀]?\s*[?？。]?\s*$"
            + @"|\s*,?\s+(?:and|&)\s+(?:also\s+)?" + WhereEn + @"(?:\s+(?:is|are|will)\s+(?:it|that|they)(?:\s+(?:be|held|in|at)){0,2}|\s+at)?\s*[?.]?\s*$", Loose),
        JustWhen = new(@"什么时候|啥时候|什么时间|几点|哪[一几]?[天日]|几月几[号日]|几[号日]|周几|星期几|礼拜几|\b(?:when|what\s+(?:time|day|date))\b", Loose);

    /// <summary>A name and its number as one word, 一 as 1: "Quiz 1" is not "Quiz 2", 「测验1」 is 「测验一」, and "quiz" alone may be either.</summary>
    internal static string Numbered(string words) =>
        KindNumberZh.Replace(KindNumberEn.Replace(words, "$1$2"), m => m.Groups["k"].Value + (int.TryParse(m.Groups["n"].Value, out var n) ? n : ZhNumber(m.Groups["n"].Value)).ToString(CultureInfo.InvariantCulture));

    private static int ZhNumber(string n)
    {
        const string digits = "一二三四五六七八九";
        var ten = n.IndexOf('十');
        return ten < 0 ? digits.IndexOf(n[0]) + 1 : (ten == 0 ? 1 : digits.IndexOf(n[0]) + 1) * 10 + (ten == n.Length - 1 ? 0 : digits.IndexOf(n[^1]) + 1);
    }

    private const string KindsEn = "quiz|test|exam|midterm|lab|lecture|tutorial|assignment|homework|hw|project|chapter|week|part|unit|module|topic|report|practical|presentation|essay|session|group|team|section|kuiz|ujian|makmal|tugasan";

    private static readonly Regex KindNumberEn = new(@"\b(" + KindsEn + @")\s*(?:no\.?\s*|#\s*)?(\d{1,2})\b(?!\s*(?:[ap]\.?m\b|[:：.]\d|点|o['’]?clock))", Loose),
        KindNumberZh = new(@"(?<k>测验|小测|考试|作业|实验|报告|项目|练习|单元|讲座|第)\s*(?<n>\d{1,2}|十[一二三四五六七八九]?|[一二三四五六七八九](?:十[一二三四五六七八九]?)?)(?![\d:：.]|\s*[点號号日月年]|[共起下般定直样些边旦个場场门份天周])", Loose);

    private static string PlainAsked(string message) =>
        MovedWhere(Regex.Replace(Regex.Replace(NamedThenAsked.Replace(message.Trim(), "${n}"), @"(?:\s+again|来着)(?=\s*[?？.。]?$)", string.Empty, Loose), @"^(?:can|could|would)\s+you\s+(?:please\s+)?(?:(?:tell|remind)\s+me|let\s+me\s+know)\s+|^(?:please\s+|pls\s+)?(?:(?:tell|remind)\s+me|let\s+me\s+know)\s+(?=when|what)", string.Empty, Loose));

    /// <summary>"let me know when the meeting is": the question in its plain order.</summary>
    private static readonly Regex WhenXIs = new(@"^\s*(?:please\s+|pls\s+)?(?:(?:tell|remind)\s+me|let\s+me\s+know)\s+when\s+(?<x>(?:the|my|our)\s+(?:meeting|class|exam|test|lecture|tutorial))\s+is\s*[.?!]*\s*$", Loose);

    /// <summary>
    /// 12-24, on the real models: "小组会改到什么时候了", "what day was the group meeting moved to" and "when is it now" ask when it is. The 3B read a change and put a
    /// second card under To confirm; the other two said there was no such thing while its card was waiting.
    /// </summary>
    private static string MovedWhere(string said)
    {
        if (MovedWhereZh.Match(said) is { Success: true } zh)
        {
            var (thing, rest) = (zh.Groups["t"].Value.Trim(), said[(zh.Groups["t"].Index + zh.Groups["t"].Length)..].TrimStart());
            // 小组会|改到, not 小组|会改到; 考试|会改到 stays
            if (rest.StartsWith('会') && MeetsBefore.IsMatch(thing)) thing += "会";
            // "帮我把小组会改到哪天", "该把它改到几点": to do, not to tell
            return Regex.IsMatch(thing, "[把帮请该想能可打]|要不|不知") ? said : (thing.Length == 0 ? "那个" : thing) + "是什么时候";
        }

        if (MovedWhereEn.Match(said) is { Success: true } en) return "when is " + en.Groups["t"].Value.Trim();
        said = NowAtEnd.Replace(said, string.Empty);
        // 小组会现在是几点, not 现在是几点
        return said.IndexOf("现在", StringComparison.Ordinal) is var at and >= 2 && !AskLead.IsMatch(said[..at]) && NowThenWhen.IsMatch(said[(at + 2)..]) ? said.Remove(at, 2) : said;
    }

    /// <summary>「小组会改成哪天了」 asks for a day; 改成 is no request to change a text there.</summary>
    private static bool AsksWhereMoved(string message) => message.Length <= 60 && MovedWhere(message.Trim()) != message.Trim();

    private const string WhenZh = @"(?:什么时候|啥时候|什么时间|哪[一几]?[天日]|几月几[号日]|几[号日]|周几|星期几|礼拜几|几点钟?)";

    private static readonly Regex MovedWhereZh = new(
            @"^(?:请问|那么?|所以|对了)?[，,\s]*(?:(?:[我你]们?|咱们?|老师|组长)?(?:刚才|刚刚|刚|之前|上次|昨天|今天|后来|最后)?\s*把)?(?<t>[^，,。；;：:?？\n]{0,24}?)(?:现在|最后|后来|到底|具体|刚才|刚刚|又)?(?:是|被|给|已经|要|会)*"
            + @"(?:改期?|挪|移|调整?|换|推迟|延后|延期|推后|顺延|提前)(?:到|成|在|至)了?\s*" + WhenZh + @"(?:开始|开|考|上|交)?(?:去了?|来着|啦|的|了)*[呢啊呀]?\s*[?？。]?$", Loose),
        MovedWhereEn = new(
            @"^(?:(?:so|and|ok(?:ay)?|sorry)[,\s]+)*(?:to\s+)?(?:when|what\s+(?:day|time|date)|which\s+day|where)\s+(?:(?:did|have|had|has)\s+(?:i|you|we|they|he|she|the\s+(?:lecturer|tutor|teacher))\s+(?:just\s+)?" + MovedVerb
            + @"\s+(?<t>(?:my|the|our)\s+[^,;:?\n]{2,40}?|it|that)(?:\s+to)?|(?:was|is|has|have|had|did)\s+(?<t>(?:my|the|our)\s+[^,;:?\n]{2,40}?|it|that)\s+(?:been\s+|get\s+|got\s+|just\s+)*" + MovedVerb
            + @"(?:\s+(?:back|forward|on))?\s+to)(?:\s+(?:now|exactly))*\s*[?.]?$", Loose),
        NowAtEnd = new(@"(?:\s+now|\s+currently|\s+at\s+the\s+moment)(?=\s*[?.]?\s*$)", Loose),
        AskLead = new(@"^(?:请问|那么?|所以|对了|我想问|想问一?下|问一?下)?[，,\s]*$", Loose),
        NowThenWhen = new(@"^(?:是|在|定在?|安排在?)?\s*" + WhenZh, Loose),
        MeetsBefore = new(@"(?:组|班|例|晨|早|晚|周|年|大|开|社|团|部门|项目|讨论|碰头|家长|读书|分享|汇报|动员|说明|见面|同学|聚|音乐|运动|茶话|座谈|研讨|交流|总结|评审|答辩|委员|学生|迎新|招聘|宣讲|演唱|展览|博览|生日|联欢|校友|舞|宴)$", Loose);

    private const string MovedVerb = @"(?:moved?|changed?|shift(?:ed)?|reschedul(?:e|ed)|push(?:ed)?|postponed?)";

    /// <summary>The mark in front of the entries a new home comes with.</summary>
    private static readonly Regex SampleMark = new(@"^\s*(?:示例|Sample|Contoh)\s*[:：]\s*", Loose);

    /// <summary>Hours or work in general, or half a sentence: no name of one thing.</summary>
    private static readonly Regex NoName = new(@"^(?:能|可以|会|有|没|要|得|才|该|去?哪|最|还|第)|空|闲|忙|没(?:有|什么|啥)?事|休息|歇|截止|日期|最近|接下来|^(?:一个|个)?(?:任务|作业|事情?|安排|日程|东西|报告)$|结束|开始|毕业|放假|时间|几"
        + @"|\b(?:free|busy|off|break|rest|days?|weeks?|weekend|morning|afternoon|evening|night|deadlines?|things?|schedule|calendar|timetable|plans?|time)\b|^(?:tasks?|assignments?|homework|work|turn)$", Loose);

    /// <param name="missing">The materials had nothing on it either (or there are none): with none of that name, that is said (T176). A model was asked before
    /// and gave a day (real window, 12-24: "10:00 AM on December 27").</param>
    private async Task<ChatReply?> WhenIsAsync(string message, bool missing, CancellationToken ct, string? typed = null, DateTime? notOn = null)
    {
        var said = AskedPlain(message);
        if (said.Length is 0 or > 60 || CurrentFrame is { Waiting: not "none" } || IsChangeRequest(message) && !AsksWhereMoved(message) || PortalTools.IsPortalQuestion(message)) return null;
        var today = FrameClock().Date;
        var left = DaysLeft.Match(said);
        var asked = left.Success ? left : WhenAsked.Match(said);
        if (!asked.Success || JustPasted() || ImageEvents.DatesIn(said, today).Count > 0) return null;
        var thing = ThingAsked(asked, said);
        var name = Bare(thing);
        if (name.Length == 0) return null;

        static string Bare(string t) => Regex.Replace(Numbered(Regex.Replace(t, @"\s+(?:is|are)\s+(?:due|over|on)$", string.Empty, Loose)), @"\s+|的$", string.Empty).ToLowerInvariant();
        var kind = KindExam.IsMatch(name) ? TitleExam : KindMeet.IsMatch(name) ? TitleMeet : KindClass.IsMatch(name) ? TitleClass : null;
        // 考试 and exam are every exam; 组会 is the entry of that name, and only with none of it any meeting
        var every = kind is not null && !KindMeet.Match(name).Groups["own"].Success;
        // "group meeting" is "Group project meeting": every word of an English name, in any place
        var words = thing.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } several && several.All(w => w.All(char.IsAsciiLetterOrDigit)) ? several : null;
        bool Whole(string title) => name.Length >= 2 && Bare(title) is var its && its.IndexOf(name, StringComparison.Ordinal) is >= 0 and var at
            && !(char.IsAsciiDigit(name[^1]) && at + name.Length < its.Length && char.IsAsciiDigit(its[at + name.Length]));   // "quiz 1" is not "Quiz 12"
        var whole = false;   // an entry of just that name goes before one that only has its words
        var just = false;    // and one that is called just that, before one that has the name in it: 小组会 beside 小组会准备
        bool Just(string title) => Bare(SampleMark.Replace(PlannerTools.SplitPlace(title).Title, string.Empty)) == name;
        bool Named(string title) => just ? Just(title) : Whole(title) || OtherTongue.Alike(thing, title) || !whole && words is not null && title.ToLowerInvariant().Split([' ', ':', ',', '-', '(', ')'], StringSplitOptions.RemoveEmptyEntries).ToHashSet() is var inTitle && words.All(inTitle.Contains);
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var now = FrameClock().ToString("HH:mm", CultureInfo.InvariantCulture);
        var ahead = (await Schedule.ListRangeAsync(Iso(today), Iso(today.AddDays(366)), ct).ConfigureAwait(false))
            .Where(b => b.Date != Iso(today) || string.IsNullOrEmpty(b.End) || string.CompareOrdinal(b.End, now) > 0)
            .OrderBy(b => b.Date, StringComparer.Ordinal).ThenBy(b => b.Start, StringComparer.Ordinal).ToList();
        var tasks = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && TaskDue.TryParse(t.Due, out var on, out _) && on >= DateOnly.FromDateTime(today)).ToList();
        // W19: what is still under To confirm is looked through as well ("when is my group discussion")
        var cards = CalendarWaiting.Items(Gate.Pending(), DateOnly.FromDateTime(today), DateOnly.FromDateTime(today.AddDays(366)));
        var titles = (asked.Groups["due"].Success ? [] : ahead.Select(b => b.Title)).Concat(tasks.Select(t => t.Title)).Concat(cards.Select(w => w.Title)).ToList();
        (whole, just) = (titles.Any(Whole), !every && titles.Any(Just));
        var found = asked.Groups["due"].Success ? [] : ahead.Where(b => Named(b.Title) || every && kind!.IsMatch(b.Title)).ToList();
        var toDo = tasks.Where(t => Named(t.Title)).ToList();
        var waits = cards.Where(w => (w.Kind == "task" || !asked.Groups["due"].Success) && (Named(w.Title) || every && w.Kind == "block" && kind!.IsMatch(w.Title))).ToList();
        (found, toDo) = ToldOnce(found, toDo, today);
        if (found.Count + toDo.Count + waits.Count == 0 && kind is not null)
            (found, waits) = (ahead.Where(b => kind.IsMatch(b.Title)).ToList(), cards.Where(w => w.Kind == "block" && kind.IsMatch(w.Title)).ToList());
        if (found.Count + toDo.Count + waits.Count == 0)
        {
            // said only of what is theirs: "我的…", "my …", or a class, a meeting, an exam. "二战是什么时候" is a question for the model
            if (!missing || NamedAsked(message) is null) return null;
            var none = DayMessages.T176(thing, Knowledge.Documents().Count > 0);
            Remember(message, none, true, unsent: true);
            return FrameReply(none);
        }

        var lines = found.Select(b => (Day: DateTime.Parse(b.Date, CultureInfo.InvariantCulture), Line: FrameMessages.DayLine(DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, PlannerTools.Told(b)) + MoveNote(b)))
            .Concat(toDo.Select(t => (Day: DateTime.Parse(t.Due!, CultureInfo.InvariantCulture).Date, Line: DayMessages.DueLine(t) + MoveNote(t))))
            .Concat(waits.Select(w => (Day: w.Day.ToDateTime(TimeOnly.MinValue), Line: WaitingLine(w)))).OrderBy(l => l.Day).ToList();
        string answer;
        if (left.Success || lines.Count == 1 && HowManyDays.IsMatch(message))
        {
            answer = DayMessages.T172((lines[0].Day - today).Days, lines[0].Line);
            if (lines[0].Day.Date == today && FxClock(FxHours.Match(lines[0].Line).Groups["a"]) is { } begins && (int)Math.Round((begins.ToTimeSpan() - FrameClock().TimeOfDay).TotalMinutes) is > 0 and var minutes) answer += FrameMessages.T381(minutes);
        }
        else if (lines.Count == 1 || asked.Groups["next"].Success) answer = FrameMessages.T88Line(lines[0].Line);
        else answer = DayMessages.T171(lines.Count, MostFound) + "\n" + string.Join("\n", lines.Take(MostFound).Select(l => "- " + l.Line));
        if (!left.Success) answer += NoPlaceNoted(message, lines.Select(l => l.Line).ToList());
        if (notOn is { } other && lines.All(l => l.Day.Date != other)) answer = DayMessages.T242(other) + answer;
        if (CurrentFrame is { } idle) idle.Idle++;
        _dayListed = (left.Success || asked.Groups["next"].Success ? lines.Take(1) : lines.Take(MostFound)).Select(l => l.Line).ToList();
        Remember(typed ?? message, answer, true, unsent: true);
        return FrameReply(answer, _dayListed.Count == 1 && toDo.Count + waits.Count == 0 ? [new ChatAction(FrameMessages.OpenThisDay(), CalendarDayAction + Iso(lines[0].Day))] : null);
    }
}

/// <summary>12-24: the sentences of the calendar questions that T66 and T88 have no words for (numbers T171–T175, line N).</summary>
public static class DayMessages
{
    public static string T170() => PromptLanguage.A("上面的回答没有查过你的安排。查到的是：", "The answer above did not look at your plans. They say:");

    /// <summary>12-25: a thing asked about on a day it is not on; the line that tells when it is stands behind this.</summary>
    public static string T242(DateTime day) => PromptLanguage.A($"不在{AnswerDates.Day(day)}。", $"Not on {AnswerDates.Day(day)}. ", $"Bukan pada {AnswerDates.Day(day)}. ");

    public static string T171(int found, int shown) => found > shown
        ? PromptLanguage.A($"对得上的有 {found} 条，先列最近的 {shown} 条：", $"{found} entries match. The next {shown}:",
            $"{found} entri sepadan. {shown} yang terdekat:")
        : PromptLanguage.A($"对得上的有 {found} 条：", $"{found} entries match:",
            $"{found} entri sepadan:");

    public static string T172(int days, string line) => days == 0
        ? PromptLanguage.A($"就是今天：{line}。", $"It is today: {line}.",
            $"Hari ini: {line}.")
        : PromptLanguage.A($"还有 {days} 天：{line}。", $"{(days == 1 ? "1 day" : days + " days")} to go: {line}.",
            $"{days} hari lagi: {line}.");

    /// <summary>Asked where, and no place stands behind the name.</summary>
    public static string T179(int found) => PromptLanguage.A("没有记地点。", found == 1 ? "No place is noted for it." : "No place is noted for them.", "Tiada tempat yang dicatat.");

    /// <summary>Asked what is due, and nothing is: where was looked is said, and that the materials were not.</summary>
    public static string T173(DayAsked asked, bool materials)
    {
        var (first, last) = (asked.Days[0], asked.Days[^1]);
        var zh = FrameMessages.Day(first) + (first == last ? string.Empty : "到" + FrameMessages.Day(last));
        var en = FrameMessages.Day(first) + (first == last ? string.Empty : " to " + FrameMessages.Day(last));
        return PromptLanguage.A($"{zh}，任务里没有要交的。" + (materials ? "资料里写没写，这次没有查。" : string.Empty),
            $"{en}: no tasks are due." + (materials ? " Your materials were not searched." : string.Empty),
            $"{en.Replace(" to ", " hingga ")}: tiada tugas dengan tarikh akhir." + (materials ? " Carian dalam bahan anda tidak dibuat." : string.Empty));
    }

    /// <summary>Asked what is due: what still waits, a task or an entry, is none of either yet.</summary>
    public static string T174(IEnumerable<string> cards) => PromptLanguage.A("待确认里还有，确认以后才算：" + string.Join("、", cards), "Still under To confirm, not counted yet: " + string.Join("; ", cards),
        "Masih di Pengesahan, belum dikira: " + string.Join("; ", cards));

    /// <summary>Tasks past their day and not ticked off.</summary>
    public static string T175(int found, IEnumerable<string> shown)
    {
        var some = shown.ToList();
        return PromptLanguage.A($"已经过了日子、还没勾完成的有 {found} 条：{string.Join("、", some)}" + (found > some.Count ? " 等" : string.Empty),
            $"Past their day and not ticked off ({found}): {string.Join("; ", some)}" + (found > some.Count ? "; …" : string.Empty),
            $"Sudah melepasi tarikh akhir dan belum ditandakan selesai ({found}): {string.Join("; ", some)}" + (found > some.Count ? "; …" : string.Empty));
    }

    /// <summary>12-24: asked for the tasks with no day said: those due after the seven days that were read.</summary>
    public static string T180(int found, IEnumerable<string> shown) => Some($"再往后要交的有 {found} 条：", $"Due after that ({found}): ", $"Tarikh akhir selepas itu ({found}): ", found, shown);

    /// <summary>... and those that have no due date at all.</summary>
    public static string T181(int found, IEnumerable<string> shown) => Some($"没写截止日期的有 {found} 条：", $"With no due date ({found}): ", $"Tanpa tarikh akhir ({found}): ", found, shown);

    private static string Some(string zh, string en, string ms, int found, IEnumerable<string> shown)
    {
        var some = shown.ToList();
        return PromptLanguage.A(zh + string.Join("、", some) + (found > some.Count ? " 等" : string.Empty), en + string.Join("; ", some) + (found > some.Count ? "; …" : string.Empty),
            ms + string.Join("; ", some) + (found > some.Count ? "; …" : string.Empty));
    }

    /// <summary>W19: asked when something is, and nothing of that name is there: where was looked is said, and no day is guessed.</summary>
    public static string T176(string name, bool materials) => PromptLanguage.A(
        $"日历、任务和待确认里都没有叫「{name}」的，所以我说不出是哪一天。" + (materials ? "资料里也许写了，可以点名问那份资料。" : string.Empty),
        $"Nothing called \"{name}\" is in your calendar, your tasks or To confirm, so I can't say when it is." + (materials ? " Your materials may say; ask about one by its name." : string.Empty),
            $"Tiada apa-apa bernama \"{name}\" dalam kalendar, tugas atau di Pengesahan, jadi saya tidak dapat menyatakan bila." + (materials ? " Bahan anda mungkin ada menyatakannya; tanya tentang bahan itu dengan menyebut namanya." : string.Empty));

    /// <summary>Behind a line that is still a card: it is not in the calendar or the tasks yet.</summary>
    public static string T177() => PromptLanguage.A("（还在待确认里，确认后才算）", " (still under To confirm, not saved yet)");

    /// <summary>Asked about a class or an exam that is in none of the three, with materials there that may name it.</summary>
    public static string T178() => PromptLanguage.A("资料里也许写了课或考试的时间，可以点名问那份资料。", "Your materials may give the times of classes or exams; ask about one by its name.");

    /// <summary>F20: the student's own course matter, in none of the places the program can look.</summary>
    /// <param name="mailToo">Some mail read may have it, so mail is not named among the places without it.</param>
    public static string T125(bool mailToo) => PromptLanguage.A(
        $"你的资料、日历、任务{(mailToo ? "和" : "、")}「{InterfaceNames.ToConfirm}」{(mailToo ? "" : "和读过的邮件")}里都没有这件事，我不猜。要是老师用邮件说的，点「{InterfaceNames.CheckMail}」；要是在文件或网页里，先导入再问一次。",
        $"This is not in your materials, your calendar, your tasks{(mailToo ? " or" : ",")} \"{InterfaceNames.ToConfirm}\"{(mailToo ? "" : " or the mail read so far")}, so I will not guess. If your lecturer wrote it in a mail, click \"{InterfaceNames.CheckMail}\". If it is in a file or on a web page, import it and ask again.",
        $"Perkara ini tiada dalam bahan, kalendar{(mailToo ? " dan" : ",")} tugas anda{(mailToo ? "" : " dan e-mel yang telah dibaca")}, dan tiada juga di \"{InterfaceNames.ToConfirm}\", jadi saya tidak akan meneka. Jika pensyarah anda memberitahunya melalui e-mel, klik \"{InterfaceNames.CheckMail}\". Jika maklumat itu ada dalam fail atau laman web, import dahulu dan tanya sekali lagi.");

    /// <summary>F20: the materials do not say, and these entries, tasks or cards have to do with it.</summary>
    public static string T126(IReadOnlyList<string> lines, int shown) => PromptLanguage.A(
        $"你的资料里没有写这件事，我不猜。日历、任务和待确认里和它有关的有 {lines.Count} 条{(lines.Count > shown ? $"，先列最近的 {shown} 条" : "")}：",
        $"Your materials do not say, so I will not guess. Related entries in your calendar, your tasks and To confirm ({(lines.Count > shown ? $"the next {shown} of {lines.Count}" : lines.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))}):",
        $"Bahan anda tidak menyatakannya, jadi saya tidak akan meneka. Entri yang berkaitan dalam kalendar, tugas dan Pengesahan ({(lines.Count > shown ? $"{shown} yang terdekat daripada {lines.Count}" : lines.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))}):")
        + "\n" + string.Join("\n", lines.Take(shown).Select(l => "- " + l));

    /// <summary>F20: mails read in the last 60 days that name the kind of thing asked about; how many, and how to see them.</summary>
    public static string T127(int count) => PromptLanguage.A($"读过的邮件里有 {count} 封提到这类事，可以问「最近的邮件说了什么」。",
        $"{(count == 1 ? "1 email" : count + " emails")} read so far may be about it. Ask \"what do my recent emails say\" to see {(count == 1 ? "it" : "them")}.",
        $"{count} e-mel yang telah dibaca mungkin berkaitan dengan perkara ini. Tanya \"what do my recent emails say\" untuk melihatnya.");

    /// <summary>12-24: after the line of an entry or a task that waits to be moved. The calendar marks the day it would move to as well, so the answer says it.</summary>
    public static string T205(string when) => PromptLanguage.A($"（待确认里有一条要把它改到 {when}，确认后才改）", $" (under To confirm there is a change to {when}; it moves only after you confirm)",
        $" (di Pengesahan ada perubahan ke {when}; masanya hanya diubah selepas anda mengesahkannya)");

    /// <summary>... and among what waits on a day: this one is no new entry, it would move there.</summary>
    public static string T206(string title, string when) => PromptLanguage.A($"{title} 改到 {when}", $"{title}, to move to {when}", $"{title}, akan dialihkan ke {when}");

    public static string DueLine(TaskItem task)
    {
        TaskDue.TryParse(task.Due, out var day, out var at);
        return DueLine(day, at, task.Title);
    }

    public static string DueLine(DateOnly day, TimeOnly? at, string title)
    {
        var when = FrameMessages.Day(day.ToDateTime(TimeOnly.MinValue)) + (at is { } hour ? " " + hour.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty);
        return PromptLanguage.A($"{when} 截止 {FrameMessages.Shown(title)}", $"{when}, due: {FrameMessages.Shown(title)}",
            $"{when}, tarikh akhir: {FrameMessages.Shown(title)}");
    }
}
