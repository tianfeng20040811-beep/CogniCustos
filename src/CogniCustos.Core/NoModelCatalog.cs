namespace CogniCustos.Core;

/// <summary>
/// Design 04, G17 (coordinator's ruling 12-17): what still works when no model can answer, the list the standby answer ends
/// with. Each line names the page or button as the interface shows it (so it follows the interface language, as the standby's
/// first sentence does) and has a page of the user guide that tells how; the self-test checks that the page is there and says
/// the words. What needs a model (summaries, explanations, translation, looking at pictures) is not on it.
/// </summary>
public static class NoModelCatalog
{
    /// <summary>One thing that works with no model: its line in both languages, its guide page, and the words that page says.</summary>
    public sealed record Item(string Page, string Zh, string En, string[] ZhWords, string[] EnWords);

    public static IReadOnlyList<Item> Items { get; } =
    [
        new("add-schedule", "日历：在「日历」页自己加、改、删日程。",
            "Calendar: add, change and delete entries yourself on the Calendar page.",
            ["「日历」", "「修改」", "「删除」"], ["**Calendar**", "**Edit**", "**Delete**"]),
        new("tasks", "任务：在「任务」页自己加任务、设截止、标为完成。",
            "Tasks: add tasks, set deadlines and mark them done on the Tasks page.",
            ["「任务」", "截止", "「标为完成」"], ["**Tasks**", "Deadline", "**Mark as done**"]),
        new("confirm", "待确认：在「待确认」页确认、修改或忽略已有的提议。",
            "To confirm: confirm, edit or ignore the proposals already there.",
            ["「待确认」", "「确认」", "「修改」", "「忽略」"], ["**To confirm**", "**Confirm**", "**Edit**", "**Ignore**"]),
        new("ask-materials", "资料：在「知识库」页导入资料，按关键词搜索，点结果看那一页。",
            "Materials: import files on the Knowledge page, search them by keyword, and open a result's page.",
            ["「知识库」", "「导入资料」", "关键词"], ["**Knowledge**", "**Import**", "keywords"]),
        new("reader", "资料精读：在「学习」页打开资料看原文，扫描版的 PDF 照样认字。",
            "Intensive reading: open a document on the Study page to read it; a scanned PDF is still read from its pictures.",
            ["「学习」", "「打开资料」", "扫描版"], ["Study page", "Open a document", "scanned PDF"]),
        new("reminders", "提醒：日历和任务到点照常提醒。",
            "Reminders: your calendar and tasks remind you as usual.",
            ["提醒"], ["reminders"]),
        new("ask-assistant", "怎么用：问这个程序怎么用，直接给出使用说明的原文。",
            "How to use: ask how to use this app, and the guide text itself is shown.",
            ["说明原文"], ["the guide text itself is shown"]),
    ];

    /// <summary>The list as the standby answer shows it, in the interface language.</summary>
    public static string Text() => string.Join("\n", Items.Select(i => "- " + PromptLanguage.L(i.Zh, i.En)));
}
