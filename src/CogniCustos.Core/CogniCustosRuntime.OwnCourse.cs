using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// F20 (real window, 12-24): "What did my lecturer say about the quiz?", with nothing on it in the materials, got "The quiz is scheduled for 2026-12-27 at
/// 09:00": the note above said it has no source, and a wrong exam day still costs the student the exam. What only the student's own course can know (what the
/// lecturer said, when, where, how much it counts) is never left to a model: the program lists what is there, or says that nothing is.
/// </summary>
public static class OwnCourse
{
    private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string TeacherZh = "(?:老师|教授|导师|讲师|助教)", TeacherEn = @"(?:lecturer|professor|prof|teacher|tutor|instructor|supervisor|ta)",
        TopicZh = "(?:考试|测验|小测|期中|期末|作业|报告|项目|演示|答辩|实验课?|讲座|上课|开会|组会|课(?![本件文题外])|考(?![虑勤古研察]))",
        TopicEn = @"(?:quiz(?:zes)?|exams?|examinations?|tests?|mid-?terms?|finals?|assignments?|homeworks?|coursework|reports?|projects?|class(?:es)?|lectures?|tutorials?|labs?|presentations?|viva|deadlines?)";

    private static readonly Regex Own = Words(@"我|咱|" + TeacherZh + @"|这门课|[这本]学期|\b(?:my|our|we|i|" + TeacherEn + @")\b"),
        // what a teacher said or gave: of that no model knows anything, whatever it was about
        Told = Words(TeacherZh + @"[^，,。；;？?]{0,14}?(?:说|讲|提|布置|留|通知|发|交代|公布|强调)(?:到|过)?了?(?:些|点)?(?:什么|啥|哪些)(?!是|叫)|" + TeacherZh + @"[^，,。；;？?]{0,10}?有没有(?:说|讲|提|布置|留|通知|公布|取消|改)|" + TeacherZh + @"[^，,。；;？?]{0,10}?有(?:说|讲过|提|布置|留|通知|公布|取消|改)[^，,。；;]{0,16}(?:吗|没有?|[?？])"
            + @"|\bwhat\s+(?:did|has|have|does)\s+(?:my|our|the)\s+(?:\w+\s+){0,2}?" + TeacherEn + @"\s+(?:just\s+)?(?:say|said|tell|told|mention|mentioned|announced?|assign|assigned|give|given|gave|post|posted|ask|asked)\b(?!\s+(?:\w+\s+){0,3}(?:is|are|means?)\b)"
            + @"|\b(?:did|has)\s+(?:my|our|the)\s+(?:\w+\s+){0,2}?" + TeacherEn + @"\s+(?:say|said|mention(?:ed)?|announced?|assign(?:ed)?|cancel(?:l?ed)?|changed?|moved?|post(?:ed)?|give|given)\b"),
        // when, where, how much, whether it is still on: of an exam, a class or a piece of work
        AsksZh = Words(TopicZh + @"(?!里)[^，,。；;？?]{0,10}?(?:什么时候|啥时候|几点|哪[一几]?天|几月几?[号日]?|几[号日]|周几|星期几|礼拜几|(?<!错|题出?|点|卡)在哪|哪个(?:教室|地方|考场|楼|课室)|哪间|什么地方|几楼|占(?:多少|几)|多少分|几分|多少[题页字]|几[道页章]|考(?:什么|啥|哪)|(?:范围|题型|日期|时间|地点|教室|成绩|分数|占比)(?:是|在|有)?(?:什么|啥|多少|哪)|取消了?(?:吗|没)|改(?:时间|期|地方|教室)了?(?:吗|没)|(?:成绩|分数)?(?:出来?|公布)了?(?:吗|没))"
            + @"|(?:什么时候|啥时候|几点|哪[一几]?天|几[号日]|周几|星期几|在?哪(?:里|儿|个教室|间)?)[^，,。；;？?]{0,6}?" + TopicZh + @"|(?:成绩|分数)[^，,。；;？?]{0,6}?(?:出|公布|多少|什么时候|几)|(?:多少|几)分|考(?:什么|啥|哪[几些]?章)"),
        AsksEn = Words(@"\b(?:when|where)\s+(?:my|our)\s+(?:\w+\s+){0,3}?" + TopicEn + @"\b|\b(?:when|where|what\s+(?:time|day|date|room))\s*(?:['’]s|is|are|was|will|do|does|did)\s+(?:(?:my|our|the|this|next|i|we)\s+){1,2}(?:\w+\s+){0,3}?" + TopicEn + @"\b"
            + @"|\b(?:which|what)\s+(?:room|hall|venue|week|chapters?|topics?)\b[^,;.?]{0,40}\b" + TopicEn + @"\b"
            + @"|\bhow\s+(?:many|much)\s+(?:marks?|points?|percent(?:age)?|questions?|pages?|words?|chapters?|of\s+(?:my|the|our)\s+(?:grade|mark)s?|is|are|does|do)\b[^,;.?]{0,40}\b" + TopicEn + @"\b"
            + @"|\bwhat(?:['’]s|\s+is|\s+are|\s+will\s+be|\s+was)\s+(?:(?:on|in|covered\s+(?:in|on|by))\s+)?(?:my|our|the)\s+(?:\w+\s+){0,3}?(?:(?:date|day|time|venue|room|place|deadline|due\s+date|format|scope|weight(?:age|ing)?|grade|mark|score|result)s?\b|" + TopicEn + @"\s*(?:about|worth|like)?\s*[?.]?\s*$)"
            + @"|\b(?:is|are|was|has|did|does)\s+(?:my|our|the)\s+(?:\w+\s+){0,3}?" + TopicEn + @"\s+(?:been\s+|still\s+|get\s+|got\s+)?(?:on|cancel(?:l?ed)?|postponed|moved|changed|released|out|graded|marked|open[\s-]?book|online|due|cover)\b"
            + @"|\b(?:what|which)\s+(?:grade|mark|score)s?\s+(?:did|do|have|will)\s+(?:i|we)\b|\bwhat\s+did\s+(?:i|we)\s+(?:get|score)\s+(?:for|on|in)\b[^,;.?]{0,30}\b" + TopicEn + @"\b|\bhow\s+(?:much\s+did\s+(?:i|we)\s+(?:get|score)|(?:well\s+)?did\s+(?:i|we)\s+(?:do|score))\s+(?:for|on|in)\b[^,;.?]{0,30}\b" + TopicEn + @"\b|\bdid\s+(?:i|we)\s+pass\b"),
        // nobody's name on it and still theirs: "when is the quiz", "测验什么时候", and nothing else in the sentence
        BareAsk = Words(@"^(?:请问|那么?)?\s*(?:这次|下一?次|本次|那个|这个|第[一二三四五六]次|[今明后]天|下?(?:周|星期)[一二三四五六日天])?的?(?:考试|测验|小测|期中(?:考试?)?|期末(?:考试?)?|作业|报告|实验课|辅导课)(?:是|在|要)?(?:什么时候|啥时候|几点|哪天|几[号日]|周几|星期几|在?哪(?:里|儿|个教室|间教室)?|考什么)(?:交|开始|考|上|截止)?(?:[，,]?\s*在哪(?:里|儿|个教室|间教室)?)?[呢啊呀]?\s*[?？。]?$"
            + @"|^(?:so\s+|and\s+|hey\s+)?(?:when|where|what\s+(?:time|day|date|room))\s*(?:['’]s|is|are|will)\s+the\s+(?:(?:next|first|second|third|last|final|mid-?term|group|online)\s+){0,2}(?:quiz|exam|test|mid-?term|final|assignment|homework|coursework|tutorial|lecture|presentation|viva)(?:\s+(?:due|be|held|on|in))?\s*[?.]?$"),
        // 「系统分析在哪儿上课」, "Where is the chemistry class held?" (12-24): where and when a course is held only the student's own plan knows. The 3B made up "online".
        Held = Words(@"^(?:请问|那么?)?\s*(?!.*(?:高考|中考|四六级|四级|六级|雅思|托福|考研|公务员|统考|资格证|驾照))[^，,。；;？?]{2,14}?(?:是|都|一般)?(?:在哪(?:里|儿|个教室|间教室|个地方|上)?|什么时候|啥时候|几点|周几|星期几|礼拜几|哪天|哪一天)(?:上课|开课|考试|期中考试?|期末考试?|交作业)(?:的|啊|呢|呀)?\s*[？?。]?\s*$"
            + @"|^(?:so\s+|and\s+)?(?:where|when|what\s+(?:time|day)|(?:in\s+)?which\s+room)\s*(?:['’]s|is|are|does)\s+(?:the\s+)?(?!(?:sat|act|gre|gmat|toefl|ielts|spm|stpm|muet)\b)(?:[\w&-]+\s+){1,4}(?:class|lecture|tutorial|lab|exam|mid-?term|quiz)(?:\s+(?:held|meet|take\s+place|taking\s+place|start|on))?\s*[?.]*\s*$"),
        // asked how, why or what something means: that a model may answer
        Subject = Words(@"怎么|如何|建议|推荐|应该|复习|备考|准备|为什么|为啥|是什么意思|什么是|区别|解释|讲解|举例|例子|写什么|选什么|用什么|一般|通常|历史上|比较好|最好|合适|适合|报错|出错|错在|难点|代码|循环"
            + @"|\bhow\s+(?:do|does|should|can|could|to|would)\b|\bshould\b|\bwhy\b|\badvice\b|\btips?\b|\bsuggest|\brecommend|\bprepare|\brevis\w*|\bstud(?:y|ying)\b|\bexplain|\bmeans?\b|\bmeaning\b|\bwhat\s+is\s+an?\b|\bexample|\bdifference|\bbest\b|\buse\b|\busually\b|\bgenerally\b|\btypical(?:ly)?\b|\berrors?\b|\bfail(?:s|ing)?\b|\bwrong\b|\bcode\b|\bdefined\b|\bdeclared\b");

    /// <summary>The question asks for something only the student's own course can know.</summary>
    public static bool Asks(string? message)
    {
        var said = (message ?? string.Empty).Trim();
        if (said.Length is 0 or > 120 || said.Contains('\n') || Subject.IsMatch(said)) return false;
        return BareAsk.IsMatch(said) || Held.IsMatch(said) || Told.IsMatch(said) || Own.IsMatch(said) && (AsksZh.IsMatch(said) || AsksEn.IsMatch(said));
    }

    /// <summary>What it is about, to look for in titles: exams, classes or work; null when it names none.</summary>
    internal static Regex? Kind(string said) => Kinds.Where(k => k.IsMatch(said)).ToList() is [var one, ..] ? one : null;

    private static readonly Regex[] Kinds =
    [
        Words(@"考(?![虑勤古研察])|测验|小测|期中|期末|\b(?:exams?|examinations?|tests?|quiz(?:zes)?|mid-?terms?|finals?|viva)\b"),
        Words(@"作业|报告|项目|交(?=的|什么|$)|截止|\b(?:assignments?|homeworks?|coursework|reports?|projects?|deadlines?|due|submissions?)\b"),
        Words(@"课(?![本件文题外])|讲座|\b(?:class(?:es)?|lectures?|tutorials?|labs?)\b"),
    ];

    /// <summary>The words of the question that name no thing of their own.</summary>
    internal static readonly Regex Common = Words(TopicZh + "|" + TeacherZh + @"|什么|哪些|说|讲|提|布置|通知|公布|关于|有没有|成绩|分数|时间|地点|教室|多少|范围|\b(?:" + TopicEn + "|" + TeacherEn
        + @"|what|did|does|has|say|said|tell|told|about|mention(?:ed)?|announced?|which|room|venue|many|much|marks?|grades?|next|first|last|group|our|with|from)\b");

    /// <summary>
    /// A sentence of an answer that has no source gives a day of these weeks (60 days back, 400 ahead) that is in nothing the model was given: a date with
    /// a number in it, or a weekday, today or tomorrow with a time of day. "1969年7月20日" is history, and "exams are often on a Friday" gives none.
    /// </summary>
    /// <param name="dayAsked">The question names a day of these weeks: an hour that is nowhere is then made up as well ("Badminton finishes at 16:00 on Friday").</param>
    internal static bool MadeUpDay(string piece, string seen, DateTime today, bool dayAsked = false)
    {
        var times = IntentFrame.AllTimes(piece);
        var clock = times.Count > 0;
        var heard = clock ? IntentFrame.AllTimes(seen).SelectMany(t => new[] { t.Start, t.End }).ToHashSet(StringComparer.Ordinal) : [];
        if (dayAsked && times.Any(t => !heard.Contains(t.Start) && !seen.Contains(t.Start, StringComparison.Ordinal))) return true;
        var years = Year.Matches(piece).Select(m => int.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        foreach (var (text, on) in ImageEvents.DatesIn(piece, today).Select(d => (d.Text, d.Date.Date)))
        {
            if (on < today.AddDays(-60) || on > today.AddDays(400) || years.Count > 0 && !years.Contains(on.Year)) continue;   // "July 20, 1969" is read as the next 20 July
            if (!clock && (!text.Any(char.IsDigit) && !NumberDay.IsMatch(text) || on == today)) continue;
            if (on == today && NowSaid.IsMatch(piece) || CogniCustosRuntime.DayStands(on, seen, today)) continue;
            return true;
        }

        return false;
    }

    private static readonly Regex Year = new(@"(?<!\d)(?:1\d|20)\d{2}(?!\d)", RegexOptions.CultureInvariant), NumberDay = Words("[一二三四五六七八九十]+[月号日]"), NowSaid = Words(@"现在|目前|\bnow\b|\bcurrent(?:ly)?\b");

    /// <summary>A text to be translated, worded or written: the days in it are the text's, not what the program says is so (12-24: a translated "Monday at 10am" was taken out).</summary>
    internal static bool AsksForWording(string message) => WorkNow.WantsText(message) || Wording.IsMatch(message);

    private static readonly Regex Wording = Words(@"翻译|译[成为]|润色|改写|\b(?:translat(?:e|ion)|rewrite|rephrase|reword|proofread|polish)\b");

    /// <summary>Advice may name a day and an hour: they are a proposal, not something that is on.</summary>
    internal static readonly Regex Advice = Words(@"怎么(?!样)|如何|建议|推荐|应该|复习|备考|\bhow\s+(?:should|can|could|do|to)\b|\bshould\b|\badvice\b|\btips?\b|\bsuggest|\brecommend|\bbest\b|\bideas?\b");

    /// <summary>Days everybody has: asked about one of them, the model's own answer may stand under its note.</summary>
    internal static readonly Regex PublicDay = Words(@"节(?![课省约目点奏])|元旦|除夕|新年|放假|假期|历史|\b(?:holidays?|festivals?|christmas|new\s+year|easter|ramadan|hari\s+raya|deepavali|diwali|thanksgiving|halloween)\b");
}

public sealed partial class CogniCustosRuntime
{
    /// <summary>What the model was given in the turn it answered from nothing of the student's (no passage, no tool, no picture); null in any other turn.</summary>
    private (string Said, string Seen)? _noSource;

    /// <summary>F20: the question is the student's own course matter, and nothing in this conversation has told of it.</summary>
    private bool AsksOwnCourse(string message)
    {
        if (!OwnCourse.Asks(message) || IsChangeRequest(message) || IsWorkNow(message) || JustPasted() || PortalTools.IsPortalQuestion(message)) return false;
        // "my quiz is on Friday at 3, in DK2" was said a moment ago: the model has it in front of it
        var kind = OwnCourse.Kind(message);
        lock (_turns) return !_turns.Any(t => (kind is null || kind.IsMatch(t.Question)) && !OwnCourse.Asks(t.Question) && (ImageEvents.DatesIn(t.Question, FrameClock().Date).Count > 0 || TeacherSaid.IsMatch(t.Question)));
    }

    private static readonly Regex TeacherSaid = new(@"(?:老师|教授|导师|助教)[^，,。]{0,6}说|\b(?:lecturer|professor|prof|teacher|tutor)\s+(?:said|told|says)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>F20, first layer: nothing in the materials. What the calendar, the tasks and To confirm have on it is listed; with nothing there, that is said.</summary>
    private async Task<string> OwnCourseAnswerAsync(string message, CancellationToken ct)
    {
        var rest = OwnCourse.Common.Replace(ThingGlue.Replace(message, " "), " ");
        var kind = OwnCourse.Kind(message);
        var ahead = await AheadAsync(ct).ConfigureAwait(false);
        var named = ahead.Where(a => InCommon(a.Title, rest).Shared >= 2).ToList();
        if (kind is not null && named.Where(a => kind.IsMatch(a.Title)).ToList() is { Count: > 0 } both) named = both;   // "数据库测验", and not 数据库报告 beside it
        // one of that name, if there is one; else whatever is of the kind asked about
        // 「系统分析在哪儿上课」 (12-24): the class of another course has nothing to do with it
        var (courses, code) = (StudyGlossary.CoursesNamed(message), CodeIn(message));
        bool Its(string title) => courses.Count == 0 && code.Length == 0 || courses.Count > 0 && StudyGlossary.NamesOne(courses, title) || code.Length > 0 && CodeIn(title) == code;
        var lines = (named.Count > 0 ? named : ahead.Where(a => kind?.IsMatch(a.Title) == true && Its(a.Title))).Select(a => a.Line).ToList();
        var mails = kind is null ? 0 : Mail.Recent(FrameClock().Date.AddDays(-60), FrameClock().Date, 300).Count(m => kind.IsMatch(m.Subject + "\n" + m.Preview + "\n" + m.Evidence));
        var mailSays = mails > 0 || UnconfirmedHits(message).Count > 0;
        var answer = lines.Count > 0 ? DayMessages.T126(lines, MostFound) : DayMessages.T125(mailSays);
        return mails > 0 ? answer + "\n" + DayMessages.T127(mails) : answer;
    }

    /// <summary>
    /// F20, second layer: an answer with no source gives a day of these weeks that nothing it was given says and none of the student's plans has. That
    /// sentence is not shown; the program says in its place that it is nowhere.
    /// </summary>
    private async Task<ChatReply> WithoutMadeUpDayAsync(string message, ChatReply reply, Ledger before, Ledger read, int remembered, CancellationToken ct)
    {
        if (_noSource is not var (said, seen) || said != message || reply.ByProgram || reply.Sources.Count > 0 || IsWorkNow(message) && !ThingWhen.IsMatch(message)
            || (LeavesItOpen.IsMatch(message) || OwnCourse.Advice.IsMatch(message) || OwnCourse.AsksForWording(message)) && !OwnCourse.Asks(message)
            || OwnCourse.PublicDay.IsMatch(message)) return reply;
        // asked to put down or move something, and nothing was: Settle takes the whole made-up arrangement away, not only the line with its hour
        if (WantsCalendar(message, reply) && Same(before, read) && MadeUpWhen(reply.Answer, message, read)) return reply;
        var today = FrameClock().Date;
        // only an entry about the same thing vouches for a day or an hour: the group meeting at 14:00 says nothing of badminton (the 1.5B and the 7B, 12-24)
        var about = message + " " + reply.Answer;
        var kind = OwnCourse.Kind(about);
        var known = seen + "\n" + string.Join("\n", (await AheadAsync(ct).ConfigureAwait(false)).Where(a => kind?.IsMatch(a.Title) == true || InCommon(a.Title, about).Shared >= 2)
            .Select(a => a.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + " " + a.Line));
        var dayAsked = ImageEvents.DatesIn(message, today).Any(d => d.Date.Date >= today && d.Date.Date <= today.AddDays(400));
        var left = StagedTruth.Strip(reply.Answer, piece => OwnCourse.MadeUpDay(piece, known, today, dayAsked));
        if (left.Trim() == StagedTruth.Strip(reply.Answer, _ => false).Trim()) return reply;
        Log?.Invoke("an answer with no source gave a day that is nowhere; the program left that sentence out");
        var none = DayMessages.T125(false);
        var whole = OwnCourse.Asks(message) || FillerOnly.IsMatch(left) || CanUnderstand && AsksByForm(message);   // "is it before or after the group thing": the rest of it was made up as well (12-26)
        var answer = whole ? none : left.TrimEnd() + "\n\n" + none;
        lock (_turns)
            if (_remembered > remembered && _turns.Count > 0) _turns[^1] = _turns[^1] with { Answer = answer };
        // nothing of the model's is left: no note says that what follows is its own
        return reply with { Answer = answer, Notes = whole ? reply.Notes.Where(n => n != NothingFound()).ToList() : reply.Notes };
    }
}
