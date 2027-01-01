using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// C17 (design 22, step 17; design 40, section 10): a task typed in the chat goes through the program's flow, as an event does. The
/// title is the student's (title_text, without the words that only ask to record it), the due date is the student's words read by
/// the 22a date rules, asked for once when none was said ("什么时候截止？", 「不设截止」). One tasks.add proposal; the model writes
/// none of its values.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>22a S01: the sentence says it is a task, a hand-in or a deadline. A clock time makes it an event (the caller checks).</summary>
    private static readonly Regex TaskSaid = new(
        @"任务|待办|截止|到期|期限|提交|上交|交(?!流|通|往|际|换|谈|易|叉|朋友|代|接|互|集|错|界|点|手|锋|融|响|织)"
        + @"|\bddl\b|\bdeadlines?\b|\bdue\b(?!\s+to\b)|\bsubmit|\bhand(?:ing)?\s+in\b|\bhand(?:ing)?\s+(?:(?:the|my|our|this|that|a|an)\s+)(?:[\w-]+\s+){1,3}?(?:in|to|over)\b|\bturn(?:ing)?\s+in\b|\bto-?dos?\b|\btasks?\b"
        + @"|\btarikh\s+akhir\b|\bhantar\b|前[^，。,.\n]{0,4}?(?:发到|发给|发至|上传|传到|寄到|寄给)|前[^，。,.\n]{0,24}?(?:上传|传到|传上|(?<![A-Za-z])upload(?![A-Za-z]))|" + DoneByWords + "|" + WorkMovedWords,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// C17, Fable's ruling on open item 620: a sentence asking the assistant to write, draft or send a mail, a letter or a message
    /// goes on the old way even with 交 or 截止 in it ("帮我写封邮件跟老师说作业要晚点交", "write an email asking to submit my report
    /// late"). A sentence that itself asks to record a task ("记个任务：给老师发邮件") is still a task.
    /// </summary>
    private static readonly Regex WriteAsk = new(
        @"(?:写|起草|草拟|拟|发|回)[^，。,.!?！？；;\n]{0,10}?(?:邮件|电邮|信息|消息|短信|微信|私信|留言|信(?![号用心任念仰托誉赖箱]))"
        + @"|\b(?:write|draft|compose|send|reply\s+with)\b(?:\s+[\w'-]+){0,4}?\s+(?:e-?mails?|mails?|letters?|messages?|texts?)\b"
        + @"|\b(?:e-?mail|message|text)\s+(?:my|the|our|your|to|him|her|them|prof|professor|teacher|lecturer|tutor)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C17: whether a sentence the frame read as add/task is one the program's task flow takes (22a S01, item 620 (a)).</summary>
    private static bool TaskTurnSaid(string message) =>
        TaskSaid.IsMatch(message) && IntentFrame.AllTimes(message).Count == 0 && (!AsksToWrite(message) || TaskAsk.IsMatch(message));

    /// <summary>The assistant is to write it. "I need to email my CV to the lab by 5pm today" is the student's own thing to do (12-24).</summary>
    private static bool AsksToWrite(string message) => WriteAsk.IsMatch(message) && !OwnToWrite.IsMatch(message);

    private static readonly Regex OwnToWrite = new(
        @"^(?!.*\b(?:help\s+me|for\s+me|can\s+you|could\s+you|please)\b).*\b(?:i|we)(?:['’]ve|\s+have)?\s+(?:(?:also|still|really|just)\s+)?(?:need\s+to|have\s+to|got\s+to|gotta|must|should|am\s+supposed\s+to|are\s+supposed\s+to)\s+(?:write|send|e-?mail|message|text|reply)\b[^.?!\n]{1,60}?\b(?:by|before)\s"
        + @"|^(?!.*(?:帮我|替我|帮忙|麻烦|请你)).*前\s*(?:我|我们|咱们?)?(?:还|也|就)?(?:得|要|必须|需要|应该|记得)[^，。,.\n]{0,10}?(?:写|发|回)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 22a S01 (Fable 12-23 23:47, coordinator 12-24 00:02): one clock time with no end, in a sentence of a hand-in or a deadline ("实验报告 12月25日 23:59 交",
    /// "老师说周五下午两点交报告", "due 25 Dec, 5 pm"), is when the thing is due, as in a mail: a task due at that time, not an entry of an hour from then.
    /// Asked to be reminded ("明天晚上8点提醒我交作业"), it stays an entry before 23:00. The word stands beside the hour: "下午两点讲座，请提前交报名表" is a talk.
    /// </summary>
    private static bool DueAtHour(string message)
    {
        // "作业今晚12点前交", "submit it by midnight tonight": when the day ends, whatever the other readers make of the 12
        if (TaskSaid.IsMatch(message) && !RemindAsk.IsMatch(message) && Clause.Split(message).Any(c => HandIn.IsMatch(c) && SpokenTimes.NightTwelve(c) is { Time: "00:00" })) return true;
        if (!TaskSaid.IsMatch(message) || IntentFrame.AllTimes(message) is not [{ EndAssumed: true } only] || AsksToWrite(message) && !TaskAsk.IsMatch(message)) return false;
        if (string.CompareOrdinal(only.Start, "23:00") >= 0) return true;
        if (!HandIn.IsMatch(message) || RemindAsk.IsMatch(message) || GwGoesThere.IsMatch(message)) return false;   // 「三十号下午三点去学生事务处交住宿费」: one is there at three
        var beside = Clause.Split(message).FirstOrDefault(c => c.Contains(only.Text, StringComparison.Ordinal)) ?? message;
        return HandIn.IsMatch(beside) || !KindWord.IsMatch(message) || ContentOf(BareClock.Replace(IntentFrame.WithoutDatesAndTimes(beside), " ")).Length == 0;
    }

    /// <summary>
    /// Real window, 12-24: a hand-in with its hour that asks nothing ("今晚12点前交心理学论文，帮我记上") is a task to put down, whatever act a small model gave it:
    /// read as supply it was asked "morning or afternoon?". Read as talk, it says that it is to be put down (<paramref name="loose"/>: or it is nothing else).
    /// </summary>
    private bool HandInToPutDown(string message, string act, bool loose)
    {
        if (!DueAtHour(message) && !((act is "supply" or "pick" || loose) && DueOnDay(message))) return false;
        if (AsksByForm(message) || LeadRequest.IsMatch(message) || WorkNow.AsksForIt(message) || WorkNow.BringsText(message) || Moved.IsMatch(message)
            || AsksToDelete(message) || CallsOffOwnThing(message) || SaysCancelled(message)) return false;
        return act is "supply" or "pick" || WorkNow.SaysPutDown(message) || loose && Clause.Split(message).Count(c => c.Trim().Length > 0) == 1;
    }

    /// <summary>12-24: "I need to email my CV to the lab by 5pm today" beside a card that waits: it has a name of its own, so it is no answer to that card (it became an entry of 17:00–18:00).</summary>
    private static bool NamesItsOwnThing(string message, IReadOnlyList<string> waiting) =>
        NameFromSentence(message) is { Length: >= 3 } name && ContentOf(name).Length >= 3 && !ChangesStaged(message, waiting) && waiting.All(t => t.Length == 0 || NamedIn(message, t, strict: false) == 0);

    // "作业改到今晚12点前交", "今晚12点前交的论文不用交了" are about a thing that is there
    private static readonly Regex Moved = new(@"改[到成为在]|(?:不用|不必|不需要|不要|别|没|不)\s*(?:再)?(?:上?交|提交)|\b(?:no\s+longer|not|never|don'?t|doesn'?t|needn'?t)\b|挪|推迟|推到|延[到期后长迟]|提前到|顺延|\b(?:mov(?:e|ed|ing)|reschedul\w+|postpon\w+|push(?:ed)?|extend\w*|chang(?:e|ed|ing))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>12-24: moved, dropped or called off ("今晚12点前交的论文不用交了"): about a thing that is there, so nothing new comes out of it. "Don't forget …" is not one.</summary>
    private bool AboutAThingThere(string message) => Moved.IsMatch(DoneEarly.Replace(DontForget.Replace(message, " "), " ")) || AsksToDelete(message) || CallsOffOwnThing(message) || SaysCancelled(message);

    private static readonly Regex DontForget = new(@"\bdon['’]?t\s+(?:let\s+me\s+)?forget\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HandIn = new(
        @"截止|到期|提交|上交|上传(?!下载)|传到(?:系统|平台|网上|学习通)|(?<![A-Za-z])upload(?:ed|ing)?(?![A-Za-z])|交(?!流|通|往|际|换|谈|易|叉|朋友|代|接|互|集|错|界|点|手|锋|融|响|织|班)|\bddl\b|\bdeadlines?\b|\bdue\b(?!\s+to\b)|\bsubmit|\bhand(?:ing)?\s+in\b|\bhand(?:ing)?\s+(?:(?:the|my|our|this|that|a|an)\s+)(?:[\w-]+\s+){1,3}?(?:in|to|over)\b|\bturn(?:ing)?\s+in\b|" + DoneByWords + "|" + WorkMovedWords,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RemindAsk = new(@"提醒|叫我|闹钟|闹铃|\bremind|\balarm\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Clause = new(@"[，,。；;！!？?\n]+", RegexOptions.CultureInvariant);

    /// <summary>22a S01, 12-17: a hand-in or a deadline on a day, with no hour said: a task due that day, also where the model read an event.</summary>
    private bool DueOnDay(string message) =>
        TaskTurnSaid(message) && !JustTask.IsMatch(message) && ImageEvents.DatesIn(message, FrameClock().Date).Select(d => d.Date).Distinct().Count() is var days
        && (days == 1 || days == 0 && IntentFrame.DayOnly(message, FrameClock().Date) is not null);

    private static readonly Regex JustTask = new(@"^[^交提截到期限前]*(?:任务|待办)[^交提截到期限前]*$", RegexOptions.CultureInvariant);

    public static bool DueAtHourForTests(string message) => DueAtHour(message);

    /// <summary>For the self-test: <see cref="TaskTurnSaid"/>.</summary>
    public static bool TaskTurnSaidForTests(string message) => TaskTurnSaid(message);

    /// <summary>C17: the whole answer says there is no due date ("不设截止", "没有截止日期", "no deadline", "no due date").</summary>
    private static readonly Regex NoDueSaid = new(
        @"^\s*(?:先)?(?:不用|不要|不需要|不必|没有|没|无|不)\s*(?:设|定|设置|写)?\s*(?:截止|期限|deadline|ddl)(?:日期|时间)?\s*(?:了|吧|啦)?\s*[。.!！]?\s*$"
        + @"|^\s*(?:there(?:'s| is)\s+)?(?:no|without(?:\s+a)?)\s+(?:due(?:\s+date)?|deadline)\s*[.!]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C17: the words that only ask to record a task ("帮我记个任务：", "add a task:").</summary>
    private static readonly Regex TaskAsk = new(
        @"(?:帮我|请|麻烦你?)?(?:添加|增加|新增|新建|创建|记|加|添|建|写|列)(?:一)?(?:个|条|项)?(?:新的?)?(?:任务|待办)(?:吧|一下)?[：:，,]?"
        + @"|(?:任务|待办)\s*[：:]"
        + @"|\b(?:please\s+)?(?:add|make|create|note|put\s+down|set)\s+(?:me\s+)?(?:a\s+)?(?:new\s+)?(?:task|to-?do)\b(?:\s+for\s+me)?\s*[:,]?"
        + @"|\b(?:task|to-?do)\s*:",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The text with a mark where a day or an hour stood, the words that hang on it gone with it: "by 12 tonight", "by 5 pm", "今晚12点前", "周五之前". Without this
    /// "前交论文" and "Submit my essay by" were left as names (real window, 12-24).
    /// </summary>
    private static string WithoutWhen(string text, DateTime today)
    {
        const string mark = "\u0001";
        const string lead = @"(?:(?:\b(?:is|are)\s+(?:now\s+)?)?\bdue(?:\s+(?:on|at|by))?\s+|\b(?:by|before|until)\s+|(?:请|须|需|务必|最迟|最晚)?(?:在|于|请)\s*|(?<=[^\s，,。；;\u0001]{2})(?:就?是|就?定在|就?安排在|约在|改在)\s*)?";
        const string tail = @"\s*(?:(?:早上|上午|中午|下午|傍晚|晚上|晚|夜里)?\s*(?:之前|以前|前(?![往台端面言提后任景])))?";
        const RegexOptions how = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        var t = SpokenTimes.WithoutNightTwelve(text, mark);
        foreach (var (words, _) in ImageEvents.DatesIn(t, today)) t = Regex.Replace(t, lead + Regex.Escape(words) + tail, mark, how);
        foreach (var time in IntentFrame.AllTimes(t)) t = Regex.Replace(t, lead + Regex.Escape(time.Text) + tail, mark, how);
        // "hand in the essay by Sunday night": the part of the day goes with the day ("the Sunday night shift" keeps it)
        t = Regex.Replace(t, mark + @"\s*(?:in\s+the\s+)?(?:morning|afternoon|evening|night)\b(?=\s*(?:$|[\u0001,.;:!?]|(?:at|and|by|with|in|for|to|please)\b))", mark, how);
        t = Regex.Replace(t, mark + @"\s*(?:开始|举行|进行)(?=\s*(?:$|[，,。；;！!]))", mark, how);   // 「小组会是下周一上午十点开始」
        // the 12 of a night whose night the model left out, and an hour with no half of the day: with 前 on it, it is no part of a name
        return Regex.Replace(t, @"(?<![\d:.])(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点时](?:半|整|一刻|三刻|\d{1,2}\s*分?|" + SpokenTimes.MinuteWords + @")?\s*(?:之前|以前|前(?![往台端面言提后任景])|(?=截止|到期))", mark, how);
    }

    private static readonly char[] TitleEdge = [' ', '，', ',', '。', '.', '：', ':', '、', '；', ';'];

    /// <summary>
    /// C17: the task's name. The words that only ask to record it go, and so does every date the program reads with the "前" / "by"
    /// that hangs on it ("周五前交报告" → "交报告", "submit the report by Friday" → "submit the report"); a "前" of the name stays ("前端作业").
    /// </summary>
    internal static string TaskTitle(string title, DateTime today)
    {
        var t = MovedInName.Replace(WithoutWhen(Reported.Replace(TaskAsk.Replace(title ?? string.Empty, " "), string.Empty), today), string.Empty);
        // "Submit my essay by 12", "Hand in the report by": what a small model left of the time when it copied the name (real window, 12-24)
        t = Regex.Replace(t, @"(?<=\S)\s+(?:(?:is|are)\s+)?(?:by|before|until|at|due(?:\s+(?:at|by|on))?)(?:\s+(?:midnight|\d{1,2}(?:[:.]\d{2})?))?[\s\u0001.]*$", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        t = Regex.Replace(t, @"(?<=\S)\s*\u0001\s*(?:截止|到期)\s*$", string.Empty);
        t = Regex.Replace(t, $@"^\s*\u0001?\s*(?:{SpokenTimes.Period})\s*(?=(?:要|得|前|之前)*(?:交|上交|提交|发|写|做|还|完成|填|报名|买|打印|把)\S)", string.Empty);   // "周日晚上交读书笔记"
        // "初稿请在12月23日前发到群里" is 初稿发到群里; a space the student wrote stays
        t = Regex.Replace(t, @"(?<=\p{IsCJKUnifiedIdeographs})\s*\u0001\s*(?=\p{IsCJKUnifiedIdeographs})", string.Empty).Replace('\u0001', ' ');
        t = IntentFrame.WithoutDatesAndTimes(t);
        // "另外记个待办：下周三之前把统计第二章习题写完" left 「另外 之前把…」 (real window, 12-23)
        t = Regex.Replace(t, @"^\s*(?:(?:另外|对了|还有|然后)\s*[，,]?\s*)?(?:(?:之前|以前)\s*(?=\S{2}))?", string.Empty);
        t = Regex.Replace(t, @"^\s*前\s*(?=(?:[复温预]习|[看背写做交读学发填弄练]|完成|准备|整理|把|要|得|必须)\S)", string.Empty);   // 「12月30日前复习完微积分」
        t = Regex.Replace(t, @"^\s*(?:我们?|咱们?)(?:还)?(?:要|得|需要|必须|打算)\s*在?\s*(?=(?:交|上交|提交|写|做|完成|复习|预习|看|背|还|买|发|填|弄|练|准备)\S)", string.Empty);   // 「我要在28号前交实验报告」
        t = Regex.Replace(t, @"^\s*(?:(?:I|we)(?:['’]ve)?\s+)?(?:(?:also|still|really|just)\s+)?(?:(?:need|have|got|supposed)\s+to|gotta)\s+(?=[a-z]{2,}\b)", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);   // "need to hand in the form by Friday"
        return Regex.Replace(t, @"\s+", " ").Trim(TitleEdge);
    }

    /// <summary>「复习线代考试，12月30日截止」, "my essay, due on Friday" (12-25): the last day stands in a part of its own, so the name is the part before it. Read by its form the task was asked for its name.</summary>
    private static string? NamedBefore(string? said, DateTime today)
    {
        if (Regex.Match(TaskAsk.Replace(said ?? string.Empty, " "), @"^\s*(?<x>[^，,。；;\n]{2,60}?)\s*[，,；;]\s*(?<d>[^，,。；;\n]{2,30}?)[\s。.！!]*$") is not { Success: true } m) return null;
        var (name, day) = (m.Groups["x"].Value, m.Groups["d"].Value);
        if (ImageEvents.DatesIn(name, today).Count > 0 || HourSaid.IsMatch(name)
            || Regex.Replace(IntentFrame.WithoutDatesAndTimes(WithoutWhen(day, today)), @"截止(?:日期|时间)?|到期|期限|之前|以前|一?早上|上午|中午|下午|傍晚|晚上|今晚|凌晨|清早|[前是到交在要]|\b(?:morning|afternoon|evening|night|noon|midnight)\b|\b(?:is|it['’]?s|due|by|on|before|deadline|the|at)\b|[\s\p{P}\p{S}\u0001]", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Length > 0) return null;
        return TaskTitle(name, today) is { Length: > 1 } title ? title : null;
    }

    /// <summary>
    /// C17: the steps of a typed task, one question at a time: its name (T3); its due date when several were said (T11), when the
    /// written date and its weekday disagree (T10), when none was said ("什么时候截止？" with 「不设截止」); a date without a year that
    /// has passed (T30), a day that has passed (T9), a clock time said for it that is not clear (T20). Then one tasks.add proposal.
    /// </summary>
    private async Task<ChatReply> TaskStepAsync(OpenFrame f, string message, CancellationToken ct)
    {
        var step = await TaskStepOnceAsync(f, message, ct).ConfigureAwait(false);
        // the new one has its day and is put down, or is there already; the one before it is still asked about
        if (f.Source != "typed" || step.Answer.Length == 0 || CurrentFrame is { Waiting: not "none" } || _leftTask is not { } left || _turnNo - left.Turn is < 0 or > 1 || left.Title.Equals(f.Title, StringComparison.OrdinalIgnoreCase) || LeftTasks(f.Title) is not { Count: > 0 } open) return step;
        (_taskList, _leftTask) = ((open, _turnNo), null);
        return step with { Answer = step.Answer + "\n" + FrameMessages.T296(open) };
    }

    /// <summary>The tasks that were asked about just before and have no last day yet. "no, buy bin bags" puts one in the place of the other, and leaves none.</summary>
    private List<string> LeftTasks(string but) => TkInstead.IsMatch(_rawSaid ?? string.Empty) ? []
        : [.. (_taskList is { } list && list.Turn >= _turnNo - 1 && _leftTask is null ? list.Items : _leftTask is { } left && _turnNo - left.Turn is 0 or 1 ? [_leftTask.Value.Title] : []).Where(t => !t.Equals(but, StringComparison.OrdinalIgnoreCase))];

    private static readonly System.Text.RegularExpressions.Regex TkInstead = new(@"^\W*(?:no\b|not\b|nah\b|i\s+mean|sorry\b|wait\b|actually\b)|\binstead\b|\bnot\s+(?:that|the)\b|^\W*(?:不是|不对|错了|我是说|我说的是)|而是|改成|换成", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private async Task<ChatReply> TaskStepOnceAsync(OpenFrame f, string message, CancellationToken ct)
    {
        var today = FrameClock().Date;
        // "今晚12点前交" is no question of morning or afternoon and no end without a start
        if (f.Start is null && !f.NoDue && SpokenTimes.NightTwelve(f.Said) is { Time: "00:00" } night)
            (f.Start, f.TimeWords, f.EndWords, f.Waiting) = (night.Time, night.Text, null, f.Waiting == "ampm" ? "none" : f.Waiting);
        // "submit it before midnight", "晚上12点前交" with no day is this night's; the card shows the day
        if (f is { Source: "typed", Date: null, NoDue: false, Clash: null, DateOptions.Count: 0 } && SpokenTimes.NightTwelve(f.Said) is { Before: true, Time: "00:00" } tonight)
            (f.Date, f.DateWords) = (today, tonight.Text);
        if (f.Said == message && MtNoThing.IsMatch(f.Title)) f.Title = string.Empty;   // "add a task due 5 March" was called "task"
        // "add a todo print slides, no due date", "buy stamps sometime" (12-28): the student has said that there is none
        if (f is { Source: "typed", NoDue: false, Date: null, Start: null } && (_meant?.Typed ?? _rawSaid) is { Length: > 0 and <= 200 } typed9 && (FbNoDay.IsMatch(typed9) || NwReader && FwNoDate.IsMatch(_meant is { Read.Say.Count: > 1 } ? FbClause(typed9, f.Title) : typed9) || FbSomeDay.IsMatch(FbClause(typed9, f.Title))) && AkDaysOf(FbClause(typed9, f.Title)).Count == 0) f.NoDue = true;
        if (f.NoDue && f.Title.Length > 0 && FbSomeDay.Replace(FbNoDay.Replace(f.Title, " "), " ").Trim(' ', ',', '，', '.', '。') is { Length: > 1 } only9) f.Title = Regex.Replace(only9, @"[\s,，]+(?:with|and|but)$", string.Empty, RegexOptions.IgnoreCase);
        if (f.Title.Length == 0 && NamedBefore(f.Said, today) is { } named) f.Title = named;
        // "Add a task: buy bread, jam and eggs", 「加个任务：买面包、果酱」: a list is one name, all of it (12-28)
        if (f.Title.Length == 0 && NwReader && EvTaskBehind.Match(f.Said) is { Success: true } behind && !HourSaid.IsMatch(behind.Value) && !SaysDay(behind.Value) && Regex.IsMatch(behind.Groups["x"].Value, @"[,，、]") && !Regex.IsMatch(behind.Groups["x"].Value, @"[,，]\s*(?:no\b|not\b|when|some\s?(?:day|time)|any\s?time|asap\b|urgent|不急|没|不|有空|随时|尽快|什么时候|哪天)", RegexOptions.IgnoreCase) && TaskTitle(behind.Groups["x"].Value, today) is { Length: > 1 and <= 120 } listed) f.Title = listed;
        if (f.Title.Length == 0) return Wait(f, "title", FrameMessages.T3());
        if (!f.NoDue && f.DateOptions.Count > 1 && f.Date is null)
            return Wait(f, "conflict", DaysAsked(f), OptionActions(f, f.DateOptions.Select(o => o.Text).ToList(), "date:"));
        if (!f.NoDue && f.Date is null && (f.Clash ?? (RelativeDates.WeekdayMismatch(f.Said) ? MismatchOf(f.Said, today) : null)) is { } mm)
        {
            f.Clash = mm;
            return Wait(f, "mismatch", FrameMessages.T10(mm.Written, FrameMessages.WeekdayOf(mm.Date), mm.SaidDay),
                [new ChatAction(FrameMessages.UseDay(mm.Date), Act(f, "mm:date")), new ChatAction(FrameMessages.UseDay(mm.ByWeekday), Act(f, "mm:weekday"))]);
        }

        // "add a task to print my slides before the group meeting"
        if (f.Date is null && !f.NoDue && f.Waiting != "due" && f.Title is { Length: > 8 } long9 && TrTitleBefore.Match(long9) is { Success: true } cut && await TpDayAsync("before " + cut.Groups["x"].Value, ct).ConfigureAwait(false) is { } eve9)
            (f.Title, f.Date, f.DateWords) = (cut.Groups["t"].Value.Trim(), eve9, DayText(eve9, true));
        // "before the group meeting" to "when is it due?": the day before it
        if (f.Date is null && !f.NoDue && f.Waiting == "due" && message.Length is > 3 and <= 60 && TrBeforeOnly.IsMatch(message) && !AsksByForm(message) && await TpDayAsync(message, ct).ConfigureAwait(false) is { } eve) (f.Date, f.DateWords) = (eve, DayText(eve, !message.Any(SearchTerms.IsCjk)));
        if (f.Date is null && !f.NoDue && f.Source == "typed" && LeftTasks(f.Title) is { Count: > 0 } stillAsked)
        {
            _taskList = ([.. stillAsked, f.Title], _turnNo);
            _frame = null;
            return FrameReply(FrameMessages.T296(_taskList.Value.Items));
        }

        if (f.Date is null && NwReader && _arListAt == _sentenceFrom && _arListAt > 0) f.NoDue = true;   // one of a list of things to do (Around.cs)
        if (f.Date is null && !f.NoDue) return Wait(f, "due", FrameMessages.AskDue(), [new ChatAction(FrameMessages.NoDue(), Act(f, "nodue"))]);
        if (f.Date is { } day && !f.NoDue)
        {
            if (!f.YearAsked && IntentFrame.PassedNext(f.DateWords, day, today) is { } next)
                return Wait(f, "passed", FrameMessages.T30(f.DateWords!, next),
                    [new ChatAction(FrameMessages.Yes(), Act(f, "py:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
            if (day < today && !f.PastAccepted)
                return Wait(f, "past", FrameMessages.T9(day),
                    [new ChatAction(FrameMessages.AddAnyway(day), Act(f, "past:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
            if (f is { Waiting: "ampm", Start: null } && f.TimeWords is { } hourOnly && UsualHalf(f, hourOnly) is { } likely)
            {
                (f.Start, f.Waiting, f.HalfTaken) = (likely.Start, "none", likely.Taken);
                // "submit the form by friday 5", said on a Friday evening: the next one
                if (day == today && OnlyWeekday.IsMatch(f.DateWords ?? string.Empty) && string.CompareOrdinal(likely.Start, FrameClock().ToString("HH:mm", CultureInfo.InvariantCulture)) <= 0) f.Date = day.AddDays(7);
            }


            if (f.Waiting == "ampm" && f.Start is null && f.TimeWords is { } words)
                return Wait(f, "ampm", FrameMessages.T20(words),
                    [new ChatAction(FrameMessages.Morning(), Act(f, "ampm:am")), new ChatAction(FrameMessages.Afternoon(), Act(f, "ampm:pm"))]);
        }

        f.Waiting = "none";
        DateTime? dueDay = f.NoDue ? null : f.Date;
        var dueTime = dueDay is not null && f.Start is { Length: 5 } at ? at : null;
        // 12-24 ruling: "今晚12点交作业" is due when that day ends; a due text of 00:00 would read as the whole day before it
        if (dueTime == "00:00") (dueDay, dueTime) = DueAtMidnight(dueDay!.Value, f.TimeWords is { } w && SpokenTimes.NightTwelve(w) is not null ? w : f.Said);
        var due = dueDay is { } dd ? dd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (dueTime is null ? string.Empty : " " + dueTime) : null;
        // one task, one card: the same task already waiting is not staged again (whoever staged it)
        if (Gate.Pending().Any(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c]
                                    && Field(c.Payload, "title") == f.Title && Field(c.Payload, "due") == (due ?? string.Empty)))
            return FrameReply(FrameMessages.AlreadyStaged());

        // "add a todo print slides, no due date", "actually need it before the group meeting": the card gets its last day, and there is no second one (12-28)
        if (NwReader && dueDay is { } gets && Gate.Pending().FirstOrDefault(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c] && f.Title.Equals(Field(c.Payload, "title"), StringComparison.OrdinalIgnoreCase) && Field(c.Payload, "due").Length == 0) is { } undated)
        {
            _frame = null;
            return ReviseTaskCard(undated, new PendingRevision(f.Said, gets, dueTime, null, null, false, null));
        }

        // "I need to hand in lab report 3 by Wednesday" with that task there, due on that day: nothing is put down twice (12-25)
        if (await SameTaskAsync(f.Title, due, ct).ConfigureAwait(false) is { } same)
        {
            _frame = null;
            return Listed(message.Length > 0 ? message : f.Said, FrameMessages.T268(same), [same]);
        }

        var said = f.Said == message || message.Length == 0 ? f.Said : f.Said + " " + message;
        var payload = JsonSerializer.Serialize(new
        {
            title = f.Title, due, level = "short",
            from = new { kind = OriginKind(f), words = dueDay is null ? string.Empty : SbAsTyped(f.DateWords, f.Date) },   // design 40, section 10: the card's source
        });
        var code = PromptLanguage.Code;
        var shownDue = dueDay is { } sd
            ? AnswerDates.Day(sd, today, code) + (dueTime is null ? string.Empty : " " + dueTime)
            : PromptLanguage.L("（无）", "(none)");
        var stamp = AnswerDates.Stamp(DateTime.Now, code: code); // design 25, R11 (C11)
        var summary = PromptLanguage.L($"{Origin(OriginKind(f))}（{stamp}）", $"{Origin(OriginKind(f))} ({stamp})") + "\n"
                      + PromptLanguage.L("原文：", "Text: ") + MeetingLinks.MaskForDisplay(Typed(said), code == "en" ? "en" : "zh") + "\n"
                      + PromptLanguage.L("截止：", "Due: ") + shownDue;
        var proposal = ((ApprovalGate)Gate).Propose(PromptLanguage.L($"新增任务：{f.Title}", $"Add task: {f.Title}", $"Tambah tugas: {f.Title}"), summary,
            BuiltinTools.TargetTasksAdd, payload);
        await Sandbox.AppendThoughtAsync($"staged a task (typed) -> {proposal.Id}", ct).ConfigureAwait(false);
        // design 22a, S1: said only once the proposal reads back as waiting
        if (Gate.Get(proposal.Id)?.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.TaskNotStaged(f.Title));
        f.StagedIds.Add(proposal.Id);
        _changeWhen = new ChangeWhen(new ChangeTarget(proposal.Id, f.Title, dueDay ?? DateTime.MinValue, dueTime ?? string.Empty, string.Empty), FrameClock());   // "改成九点" is about it
        var halfSaid = f.HalfTaken is { } taken && dueTime is not null ? "\n" + HalfTakenSaid(taken, dueTime, f.TimeWords) : string.Empty;
        if (halfSaid.Length > 0) _halfGuess = (proposal.Id, dueTime!, null, _turnNo);
        f.HalfTaken = null;
        return FrameReply(StagedTruth.Staged(proposal) + halfSaid + await LikeItAsync(f.Title, due, ct).ConfigureAwait(false), ConfirmActions(f, 1));
    }

    /// <summary>
    /// A deadline at 00:00: "今晚12点" is the end of the day said, 23:59; "12月25日 0:00", "Friday 12:00 AM" is over when the day before ends
    /// (<see cref="TaskDue.BeforeMidnight"/>, as for the portal).
    /// </summary>
    private static (DateTime Day, string Time) DueAtMidnight(DateTime day, string words)
    {
        if (SpokenTimes.NightTwelve(words) is { } night) return SpokenTimes.OnNight(night, day, deadline: true);
        var (on, time) = TaskDue.BeforeMidnight(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "00:00");
        return (DateTime.ParseExact(on!, "yyyy-MM-dd", CultureInfo.InvariantCulture), time!);
    }

    private static string OriginKind(OpenFrame f) => f.Source is "image" or "text" ? f.Source : "typed";

    /// <summary>
    /// 12-24: a task under To confirm is changed as an entry is ("改成九点", "把交作业改到周六"): the same card with another due day or hour. C17 had left it
    /// out ("the next sentence is a thing of its own"), and a hand-in with an hour was an entry then.
    /// </summary>
    private ChatReply ReviseTaskCard(Proposal proposal, PendingRevision change)
    {
        var (title, was) = (Field(proposal.Payload, "title"), Field(proposal.Payload, "due"));
        if (DueMoved(was, change) is not { } to) return FrameReply(FrameMessages.T22());
        if (to.Due == was) return FrameReply(FrameMessages.AlreadyStaged());
        var changed = (JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(proposal.Payload) ?? []).ToDictionary(p => p.Key, p => (object?)p.Value);
        changed["due"] = to.Due;
        changed["from"] = new { kind = FromKind(proposal.Payload), words = string.Join(" ", new[] { change.DateWords ?? WordsOf(proposal.Payload), change.TimeWords }.Where(w => !string.IsNullOrEmpty(w))) };
        var when = FrameMessages.DueWhen(to.Day, to.At);
        var stamp = AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code);
        var note = PromptLanguage.L($"截止改成 {when}（{stamp}）：{change.Said}", $"Due changed to {when} ({stamp}): {change.Said}",
            $"Tarikh akhir diubah kepada {when} ({stamp}): {change.Said}");
        if (!((ApprovalGate)Gate).Revise(proposal.Id, [new Change(proposal.Target, JsonSerializer.Serialize(changed))], null, note).Ok) return FrameReply(FrameMessages.T22());
        var before = was.Split(' ', 2);
        if (DateTime.TryParseExact(before[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var wasDay))
            _lastRevised = (proposal.Id, title, FrameMessages.DueWhen(wasDay, before.Length > 1 ? before[1] : null), proposal.Payload, null, _turnNo);
        _changeWhen = new ChangeWhen(new ChangeTarget(proposal.Id, title, to.Day, to.At ?? string.Empty, string.Empty), FrameClock());
        return FrameReply(FrameMessages.T39Due(title, when));
    }

    private static string FromKind(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        return doc.RootElement.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object && from.TryGetProperty("kind", out var k) && k.GetString() is { Length: > 0 } kind ? kind : "typed";
    }

    /// <summary>The due day and hour after a change: what the sentence says, or how far it moves them; null when it says neither, or there is no day to go by.</summary>
    private (string Due, DateTime Day, string? At)? DueMoved(string? was, PendingRevision change)
    {
        var had = TaskDue.TryParse(was, out var dueDay, out var dueAt);
        change = WithDay(WithHour(change, had ? dueAt?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty : string.Empty),
            had ? dueDay.ToDateTime(TimeOnly.MinValue) : DateTime.MinValue);
        var shift = ShiftSaid(change.Said);
        var at = change.Start ?? (had ? dueAt?.ToString("HH:mm", CultureInfo.InvariantCulture) : null);
        if ((change.Date ?? (had ? dueDay.ToDateTime(TimeOnly.MinValue) : null)) is not { } day || change.Date is null && change.Start is null && shift is null) return null;
        if (shift is { } s)
        {
            day = day.AddDays(s.Days);
            if (change.Start is null && at is not null && s.Time != TimeSpan.Zero)
            {
                var moved = Clock(at) + s.Time;
                var days = (int)Math.Floor(moved.TotalDays);
                (day, at) = (day.AddDays(days), TimeOnly.FromTimeSpan(moved - TimeSpan.FromDays(days)).ToString("HH:mm", CultureInfo.InvariantCulture));
            }
        }

        if (at == "00:00") (day, at) = DueAtMidnight(day, change.Said);
        return (day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (at is null ? string.Empty : " " + at), day, at);
    }

    /// <summary>C17: 「确认加进任务」 or 「忽略这一条」 under a typed task; "added" is said only once the task list reads back with it (22a S1).</summary>
    private async Task<string> TaskChoiceAsync(string id, bool drop, CancellationToken ct)
    {
        var payload = Gate.Get(id)!.Payload;
        var (title, due) = (Field(payload, "title"), Field(payload, "due"));
        if (drop)
        {
            var gone = Gate.Reject(id);
            return gone.Ok ? FrameMessages.TaskDropped(title) : FrameMessages.NotWritten(title, gone.Content);
        }

        var done = Gate.Approve(id);
        var there = done.Ok && (await Tasks.ListAsync(ct).ConfigureAwait(false)).Any(t => !t.Done && t.Title == title && (t.Due ?? string.Empty) == due);
        if (!there)
            return FrameMessages.NotWritten(title, done.Ok ? PromptLanguage.A("加进去以后在任务里没有读到这一条", "the task was not found in your tasks afterwards") : done.Content);
        return TaskDue.TryParse(due, out var day, out var time)
            ? FrameMessages.TaskAdded(title, day.ToDateTime(TimeOnly.MinValue), time?.ToString("HH:mm", CultureInfo.InvariantCulture))
            : FrameMessages.TaskAdded(title, null, null);
    }
}
