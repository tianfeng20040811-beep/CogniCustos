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
        + @"|\bddl\b|\bdeadlines?\b|\bdue\b|\bsubmit|\bhand(?:ing)?\s+in\b|\bturn(?:ing)?\s+in\b|\bto-?dos?\b|\btasks?\b",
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
        TaskSaid.IsMatch(message) && IntentFrame.AllTimes(message).Count == 0 && (!WriteAsk.IsMatch(message) || TaskAsk.IsMatch(message));

    /// <summary>For the self-test: <see cref="TaskTurnSaid"/>.</summary>
    public static bool TaskTurnSaidForTests(string message) => TaskTurnSaid(message);

    /// <summary>C17: the whole answer says there is no due date ("不设截止", "没有截止日期", "no deadline", "no due date").</summary>
    private static readonly Regex NoDueSaid = new(
        @"^\s*(?:先)?(?:不用|不要|不需要|不必|没有|没|无|不)\s*(?:设|定|设置|写)?\s*(?:截止|期限|deadline|ddl)(?:日期|时间)?\s*(?:了|吧|啦)?\s*[。.!！]?\s*$"
        + @"|^\s*(?:there(?:'s| is)\s+)?(?:no|without(?:\s+a)?)\s+(?:due(?:\s+date)?|deadline)\s*[.!]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C17: the words that only ask to record a task ("帮我记个任务：", "add a task:").</summary>
    private static readonly Regex TaskAsk = new(
        @"(?:帮我|请|麻烦你?)?(?:记|加|添|建|新建|创建|写|列)(?:一)?(?:个|条|项)?(?:新的?)?(?:任务|待办)(?:吧|一下)?[：:，,]?"
        + @"|(?:任务|待办)\s*[：:]"
        + @"|\b(?:please\s+)?(?:add|make|create|note|put\s+down|set)\s+(?:me\s+)?(?:a\s+)?(?:new\s+)?(?:task|to-?do)\b(?:\s+for\s+me)?\s*[:,]?"
        + @"|\b(?:task|to-?do)\s*:",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly char[] TitleEdge = [' ', '，', ',', '。', '.', '：', ':', '、', '；', ';'];

    /// <summary>
    /// C17: the task's name. The words that only ask to record it go, and so does every date the program reads with the "前" / "by"
    /// that hangs on it ("周五前交报告" → "交报告", "submit the report by Friday" → "submit the report"); a "前" of the name stays ("前端作业").
    /// </summary>
    internal static string TaskTitle(string title, DateTime today)
    {
        var t = TaskAsk.Replace(title ?? string.Empty, " ");
        foreach (var (words, _) in ImageEvents.DatesIn(t, today))
            t = Regex.Replace(t, @"(?:\b(?:by|before|until|due(?:\s+on)?)\s+)?" + Regex.Escape(words) + @"\s*(?:之前|以前|前)?", " ",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        t = IntentFrame.WithoutDatesAndTimes(t);
        return Regex.Replace(t, @"\s+", " ").Trim(TitleEdge);
    }

    /// <summary>
    /// C17: the steps of a typed task, one question at a time: its name (T3); its due date when several were said (T11), when the
    /// written date and its weekday disagree (T10), when none was said ("什么时候截止？" with 「不设截止」); a date without a year that
    /// has passed (T30), a day that has passed (T9), a clock time said for it that is not clear (T20). Then one tasks.add proposal.
    /// </summary>
    private async Task<ChatReply> TaskStepAsync(OpenFrame f, string message, CancellationToken ct)
    {
        var today = FrameClock().Date;
        if (f.Title.Length == 0) return Wait(f, "title", FrameMessages.T3());
        if (!f.NoDue && f.DateOptions.Count > 1 && f.Date is null)
            return Wait(f, "conflict", FrameMessages.T11(days: true), OptionActions(f, f.DateOptions.Select(o => o.Text).ToList(), "date:"));
        if (!f.NoDue && f.Date is null && (f.Clash ?? (RelativeDates.WeekdayMismatch(f.Said) ? MismatchOf(f.Said, today) : null)) is { } mm)
        {
            f.Clash = mm;
            return Wait(f, "mismatch", FrameMessages.T10(mm.Written, FrameMessages.WeekdayOf(mm.Date), mm.SaidDay),
                [new ChatAction(FrameMessages.UseDay(mm.Date), Act(f, "mm:date")), new ChatAction(FrameMessages.UseDay(mm.ByWeekday), Act(f, "mm:weekday"))]);
        }

        if (f.Date is null && !f.NoDue) return Wait(f, "due", FrameMessages.AskDue(), [new ChatAction(FrameMessages.NoDue(), Act(f, "nodue"))]);
        if (f.Date is { } day && !f.NoDue)
        {
            if (!f.YearAsked && IntentFrame.PassedNext(f.DateWords, day, today) is { } next)
                return Wait(f, "passed", FrameMessages.T30(f.DateWords!, next),
                    [new ChatAction(FrameMessages.Yes(), Act(f, "py:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
            if (day < today && !f.PastAccepted)
                return Wait(f, "past", FrameMessages.T9(day),
                    [new ChatAction(FrameMessages.AddAnyway(day), Act(f, "past:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
            if (f.Waiting == "ampm" && f.Start is null && f.TimeWords is { } words)
                return Wait(f, "ampm", FrameMessages.T20(words),
                    [new ChatAction(FrameMessages.Morning(), Act(f, "ampm:am")), new ChatAction(FrameMessages.Afternoon(), Act(f, "ampm:pm"))]);
        }

        f.Waiting = "none";
        DateTime? dueDay = f.NoDue ? null : f.Date;
        var dueTime = dueDay is not null && f.Start is { Length: 5 } at ? at : null;
        var due = dueDay is { } dd ? dd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (dueTime is null ? string.Empty : " " + dueTime) : null;
        // one task, one card: the same task already waiting is not staged again (whoever staged it)
        if (Gate.Pending().Any(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c]
                                    && Field(c.Payload, "title") == f.Title && Field(c.Payload, "due") == (due ?? string.Empty)))
            return FrameReply(FrameMessages.AlreadyStaged());

        var said = f.Said == message || message.Length == 0 ? f.Said : f.Said + " " + message;
        var payload = JsonSerializer.Serialize(new
        {
            title = f.Title, due, level = "short",
            from = new { kind = "typed", words = dueDay is null ? string.Empty : f.DateWords ?? string.Empty },   // design 40, section 10: the card's source
        });
        var code = PromptLanguage.Code;
        var shownDue = dueDay is { } sd
            ? AnswerDates.Day(sd, today, code) + (dueTime is null ? string.Empty : " " + dueTime)
            : PromptLanguage.L("（无）", "(none)");
        var summary = $"{PromptLanguage.L("来自对话", "From the chat")}（{AnswerDates.Stamp(DateTime.Now, code: code)}）\n" // design 25, R11 (C11)
                      + PromptLanguage.L("原文：", "Text: ") + MeetingLinks.MaskForDisplay(said, code == "en" ? "en" : "zh") + "\n"
                      + PromptLanguage.L("截止：", "Due: ") + shownDue;
        var proposal = ((ApprovalGate)Gate).Propose(PromptLanguage.L($"新增任务：{f.Title}", $"Add task: {f.Title}"), summary,
            BuiltinTools.TargetTasksAdd, payload);
        await Sandbox.AppendThoughtAsync($"staged a task (typed) -> {proposal.Id}", ct).ConfigureAwait(false);
        // design 22a, S1: said only once the proposal reads back as waiting
        if (Gate.Get(proposal.Id)?.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.TaskNotStaged(f.Title));
        f.StagedIds.Add(proposal.Id);
        return FrameReply(StagedTruth.Staged(proposal), ConfirmActions(f, 1));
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
