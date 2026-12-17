using System.Globalization;

namespace CogniCustos.Core;

/// <summary>
/// The program's sentences about a study plan (design 02, 5.5), one method per outcome, all pure. The
/// assistant's bubble, the AI notes' request record and the conversation memory use the same sentence.
/// Each is one line and never starts with "-" or "#" (the bubble is drawn as Markdown). The ones marked
/// "same key" in the design match the interface's Lang texts word for word.
/// </summary>
public static class PlanSentences
{
    private static bool Zh => PromptLanguage.A("zh", "en") == "zh"; // design 25, S5: the language of the question

    private static string L(string zh, string en) => PromptLanguage.A(zh, en);

    /// <summary>"12/5–12/11": the plan window, today and the six days after it (R7).</summary>
    public static string Range(DateOnly from, int days = StudyPlanner.PlanDays) =>
        $"{from.Month}/{from.Day}–{from.AddDays(days - 1).Month}/{from.AddDays(days - 1).Day}";

    /// <summary>"11.5" or "10": hours with at most one decimal.</summary>
    public static string Hours(int minutes) =>
        Math.Round(minutes / 60.0, 1).ToString("0.#", CultureInfo.InvariantCulture);

    public static string TaskCount(int n) => L($"{n} 项任务", n == 1 ? "1 task" : $"{n} tasks");

    private static string Blocks(int n) => n == 1 ? "1 block" : $"{n} blocks";

    /// <summary>"A、B、C、D 等 6 项" / "A; B; C; D and 2 more": at most four names.</summary>
    public static string Names(IReadOnlyList<string> names)
    {
        var sep = L("、", "; ");
        if (names.Count <= 4) return string.Join(sep, names);
        var head = string.Join(sep, names.Take(4));
        return L($"{head} 等 {names.Count} 项", $"{head} and {names.Count - 4} more");
    }

    /// <summary>Drafted (same key Plan.Reply): "排了 12/5–12/11，4 项任务：…；8 个时间段，共 11.5 小时。"</summary>
    public static string Drafted(DateOnly from, IReadOnlyList<string> names, int blocks, int minutes) =>
        L($"排了 {Range(from)}，{TaskCount(names.Count)}：{Names(names)}；{blocks} 个时间段，共 {Hours(minutes)} 小时。",
          $"Planned {Range(from)}, {TaskCount(names.Count)}: {Names(names)}; {Blocks(blocks)}, {Hours(minutes)} h in all.");

    /// <summary>Reopened (same key Plan.Reply.Waiting).</summary>
    public static string Reopened(DateOnly from, int blocks, int minutes) =>
        L($"今天已经排过一份学习计划草稿，还在“待确认”里：{Range(from)}，{blocks} 个时间段，共 {Hours(minutes)} 小时。要按现在的任务和指导重新排，可以在计划页上重排。",
          $"A study plan was already drafted today and is still waiting under To confirm: {Range(from)}, {Blocks(blocks)}, {Hours(minutes)} h in all. To plan again from your tasks and guidance as they are now, do it on the plan page.");

    public static string ToppedUp(DateOnly drafted, DateOnly from, int blocks, int minutes) =>
        L($"之前那份草稿是 {Day(drafted)} 排的，已按今天补排：{Range(from)}，{blocks} 个时间段，共 {Hours(minutes)} 小时，还在“待确认”里。",
          $"The earlier draft was made on {Day(drafted)}; it has been brought up to date from today: {Range(from)}, {Blocks(blocks)}, {Hours(minutes)} h in all, still waiting under To confirm.");

    /// <summary>
    /// Design 31, step 12 (same keys Plan.Material.Reply and .One): after a drafted, reopened or topped-up sentence, when the
    /// plan page has material suggestions; empty at 0.
    /// </summary>
    public static string Materials(int count) =>
        count <= 0
            ? string.Empty
            : L($"按课程代码找到 {count} 条资料建议，在计划页上。",
                count == 1 ? "1 material suggestion, matched by course code, is on the plan page."
                    : $"{count} material suggestions, matched by course code, are on the plan page.");

    /// <summary>Why a replan, a move or a top-up placed nothing (R9).</summary>
    public enum KeptReason { NoTasks, Covered, NoTime }

    public static string Reason(KeptReason reason) => reason switch
    {
        KeptReason.NoTasks => L("现在没有要排的任务", "nothing needs planning now"),
        KeptReason.Covered => L("这几项已经排够学习时间了", "these already have enough study time"),
        _ => L("没有空的时间", "there is no free time"),
    };

    public static string KeptReplan(KeptReason reason) =>
        L($"这次没有排出新的时间段（{Reason(reason)}），原来的草稿没有动。", $"No new blocks came out this time ({Reason(reason)}); the draft is unchanged.");

    public static string KeptMove(KeptReason reason) =>
        L($"取消的那几段没有换到别的时间（{Reason(reason)}），草稿没有动。",
          $"The blocks you removed could not be moved to another time ({Reason(reason)}); the draft is unchanged.");

    public static string KeptTopUp(DateOnly drafted, KeptReason reason) =>
        L($"之前那份草稿是 {Day(drafted)} 排的；按今天补排没有排出新的时间段（{Reason(reason)}），草稿没有动。",
          $"The earlier draft was made on {Day(drafted)}; bringing it up to date produced no new blocks ({Reason(reason)}), so it is unchanged.");

    /// <summary>Covered (same keys Plan.Covered, Plan.Covered.Coming, Plan.Covered.End); the middle sentence only when a block is still to come.</summary>
    public static string Covered(IReadOnlyList<string> names, int coming, DateTime? next)
    {
        var first = L($"这几项在日历里已经排够学习时间了：{Names(names)}。", $"These already have enough study time in your calendar: {Names(names)}.");
        var middle = coming > 0 && next is { } at
            ? L($"还有 {coming} 段没到，下一段 {When(at)}。",
                coming == 1 ? $"1 block is still to come: {When(at)}." : $"{coming} blocks are still to come; the next is {When(at)}.")
            : string.Empty;
        var end = L("所以没有再排；想多排就在日历里自己加。", "So nothing more was planned; add more in the calendar if you want it.");
        return Join(first, middle, end);
    }

    /// <summary>NothingFits (same key Plan.Reply.NoneFit): "一段都排不下：A 还差 4.5 小时、B 还差 3 小时。…"</summary>
    public static string NothingFits(IReadOnlyList<UnplacedWork> unplaced)
    {
        var items = string.Join(L("、", "; "), unplaced.Select(u =>
            L($"{u.Title}还差 {Hours(u.MinutesLeft)} 小时", $"{u.Title} is {Hours(u.MinutesLeft)} h short")));
        return L($"一段都排不下：{items}。可以在日历里空出时间，或放宽 AI 笔记里的指导，再排一次。",
                 $"Not one block fits: {items}. Free some time in the calendar or loosen the guidance in AI notes, then ask again.");
    }

    /// <summary>NoTasks (same key Plan.Reply.NoTasks).</summary>
    public static string NoTasks() =>
        L("接下来两周没有带截止日期的任务，所以没有排。给任务加上截止日期就能排。",
          "No task has a deadline in the next two weeks, so nothing was planned. Give a task a deadline and ask again.");

    /// <summary>Same key Plan.PastExams.</summary>
    public static string PastExams(IReadOnlyList<string> names) =>
        L($"这些考试已经过了，没有排：{Names(names)}。可以在任务页标完成。",
          $"These exams are over and were not planned: {Names(names)}. You can tick them off on the tasks page.");

    /// <summary>Same key Plan.TooLate.</summary>
    public static string TooLate(int n) =>
        L($"有 {n} 项过期超过 {Deadlines.LateDays} 天、还没勾完成的任务没有排。",
          n == 1 ? $"1 unfinished task is more than {Deadlines.LateDays} days overdue and was not planned."
                 : $"{n} unfinished tasks are more than {Deadlines.LateDays} days overdue and were not planned.");

    public static string View(DateOnly from, int blocks, int minutes) =>
        L($"你的学习计划草稿在“待确认”里：{Range(from)}，{blocks} 个时间段，共 {Hours(minutes)} 小时。",
          $"Your study plan draft is waiting under To confirm: {Range(from)}, {Blocks(blocks)}, {Hours(minutes)} h in all.");

    public static string Cancel() =>
        L("学习计划草稿还在“待确认”里，没有动。要撤掉它，在计划页点“放弃”。",
          "The study plan draft is still waiting under To confirm; nothing was changed. To drop it, use “Discard” on the plan page.");

    public static string NoDraft() =>
        L("现在没有等你确认的学习计划草稿。确认过的学习时段在日历里，可以在那里看或者逐条删；要新排一份，点“排学习计划”。",
          "No study plan draft is waiting for you. Study blocks you confirmed are in the calendar, where you can view or delete them; to plan anew, use “Plan my study”.");

    /// <summary>The notice when a draft whose blocks are all over is withdrawn (R11).</summary>
    public static string Expired(DateOnly drafted) =>
        L($"之前的学习计划草稿（{Day(drafted)} 排的）里的时间段都已经过去，已经撤掉。",
          $"The earlier study plan draft (made on {Day(drafted)}) had only blocks that are already over, so it was withdrawn.");

    public static string Late(int blocks) =>
        L($"其中 {blocks} 段是给已过截止的任务。",
          blocks == 1 ? "1 of them is for a task past its deadline." : $"{blocks} of them are for tasks past their deadline.");

    /// <summary>Same key Plan.Reply.Short.</summary>
    public static string Short(int tasks) =>
        L($"有 {tasks} 项排不下，计划页上写着还差多少。",
          tasks == 1 ? "1 task does not fit; the plan page shows how much is missing." : $"{tasks} tasks do not fit; the plan page shows how much is missing.");

    /// <summary>Same key Plan.Reply.Unread.</summary>
    public static string Unread() =>
        L("有指导没看懂，没有照做，计划页上写着是哪一句。", "Some guidance was not understood and was not followed; the plan page shows which.");

    public static string OtherPeriod(string said) =>
        L($"学习计划从今天排 7 天，没有单独按“{said}”排。", $"The plan covers 7 days from today; it was not made for “{said}” alone.");

    public static string TimeAsks(IReadOnlyList<string> said)
    {
        var quoted = string.Join(L("、", "; "), said.Take(2));
        return L($"“{quoted}”这次没有照做：排时间只按 AI 笔记里的指导。每周都这样就写进指导；只是这一次，就在计划页把那几段点掉。",
                 $"“{quoted}” was not applied this time: times follow only the guidance in AI notes. If it holds every week, write it into the guidance; if it is just this once, leave those blocks out on the plan page.");
    }

    /// <summary>The small note above the answer (same key Plan.Reply.Note).</summary>
    public static string Note() =>
        L("还没有写入：这份计划在“待确认”里，确认后才生效。", "Nothing is written yet: the plan waits under To confirm until you confirm it.");

    /// <summary>"12/2 周三 19:00" / "Wed 12/2 19:00" (same key Plan.When).</summary>
    public static string When(DateTime at)
    {
        var date = $"{at.Month}/{at.Day}";
        var time = at.ToString("HH:mm", CultureInfo.InvariantCulture);
        return Zh ? $"{date} 周{"日一二三四五六"[(int)at.DayOfWeek]} {time}"
                  : $"{at.ToString("ddd", CultureInfo.InvariantCulture)} {date} {time}";
    }

    private static string Day(DateOnly day) => $"{day.Month}/{day.Day}";

    /// <summary>Sentences one after another: nothing between them in Chinese, a space in English.</summary>
    public static string Join(params string[] parts) =>
        string.Join(Zh ? string.Empty : " ", parts.Where(p => !string.IsNullOrEmpty(p)));
}
