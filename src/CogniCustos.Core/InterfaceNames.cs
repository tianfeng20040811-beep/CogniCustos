namespace CogniCustos.Core;

/// <summary>
/// Design 41, R7: a thing on the screen is named in a sentence by the interface's own words, from its language key, never by a copy.
/// The window's data source sets <see cref="Lookup"/>; without a window (the command line, the self-test) the words written here
/// are used, in the interface language.
/// </summary>
public static class InterfaceNames
{
    /// <summary>The interface's text for a language key; null, empty or "!key!" when it has none.</summary>
    public static Func<string, string?>? Lookup { get; set; }

    /// <summary>The button beside the box that takes a picture (Composer.Image).</summary>
    public static string AddPicture => Of("Composer.Image", "添加图片（只在本机识别）", "Add a picture (read on this computer only)", "Tambah gambar (dibaca dalam komputer ini sahaja)");

    /// <summary>The mail report's title (Mail.Report.Title).</summary>
    public static string MailReport => Of("Mail.Report.Title", "这次读到的邮件", "Mail read this time", "E-mel yang dibaca kali ini");

    /// <summary>Two sections of Settings, by the names on the screen.</summary>
    public static string MailSettings => Of("Section.EmailRetrieval", "邮件读取", "Mail reading", "Pembacaan e-mel");

    public static string PortalSettings => Of("Section.Portal", "学校门户", "School portal", "Portal universiti");

    public static string ReminderSettings => Of("Section.Notifications", "提醒设置", "Reminder settings", "Tetapan peringatan");

    /// <summary>The label over the four times a reminder can come before an entry.</summary>
    public static string ReminderLead => Of("Settings.Notify.Lead", "提前多久提醒日程", "Remind me before an event", "Ingatkan saya sebelum entri bermula");

    /// <summary>The buttons on the row of a file from mail (MailFiles.AddToKnowledge, MailFiles.Take).</summary>
    public static string AddToKnowledge => Of("MailFiles.AddToKnowledge", "收进知识库", "Add to knowledge base", "Tambah ke pangkalan pengetahuan");

    public static string TakeFile => Of("MailFiles.Take", "取出", "Get file", "Ambil fail");

    // the buttons and pages a sentence sends the student to (12-23): the sentence is in the question's language, the name as it is on the screen
    public static string ToConfirm => Of("Nav.Inbox", "待确认", "To confirm", "Pengesahan");
    public static string CheckMail => Of("Inbox.CheckMail", "检查邮件", "Check mail", "Semak e-mel");
    public static string Calendar => Of("Nav.Calendar", "日历", "Calendar", "Kalendar");
    public static string CalendarMore => Of("Calendar.More", "更多", "More", "Lagi");
    public static string CalendarTimetable => Of("Timetable.Menu", "从课表图片加每周的课…", "Add weekly classes from a timetable picture…", "Tambah kelas mingguan daripada gambar jadual waktu…");
    public static string AddEntry => Of("Calendar.Form.Save.Add", "添加", "Add", "Tambah");
    public static string Confirm => Of("Dialog.Confirm", "确认", "Confirm", "Sahkan");
    public static string Ignore => Of("Dialog.Ignore", "忽略", "Ignore", "Abaikan");
    public static string TodayPage => Of("Nav.Today", "今天", "Today", "Hari ini");
    public static string StudyPage => Of("Nav.Study", "学习", "Study", "Belajar");
    public static string KnowledgePage => Of("Nav.Knowledge", "知识库", "Knowledge", "Rujukan");
    public static string HelpPage => Of("Nav.Help", "帮助", "Help", "Bantuan");
    public static string SettingsPage => Of("Nav.Settings", "设置", "Settings", "Tetapan");
    public static string TasksPage => Of("Nav.Tasks", "任务", "Tasks", "Tugas");
    public static string MarkOpen => Of("Tasks.MarkOpen", "标为未完成", "Mark as not done", "Tandakan belum selesai");
    public static string DoneTasks => Of("Tasks.Done", "已完成 {0}", "Completed {0}", "Selesai {0}").Replace("{0}", string.Empty).Trim();
    public static string DeleteTask => Of("Tasks.Delete", "删除", "Delete", "Padam");
    public static string DeleteEntry => Of("Calendar.Row.Delete", "删除", "Delete", "Padam");
    public static string DeleteEntryConfirm => Of("Calendar.Row.ConfirmDelete", "确认删除", "Yes, delete", "Ya, padam");
    public static string MarkDone => Of("Tasks.MarkDone", "标为完成", "Mark as done", "Tandakan selesai");

    public static string UndoOne => Of("Undo.Ask", "撤销", "Undo", "Buat asal");

    public static string UndoGroup => Of("Undo.AskGroup", "撤销这一组", "Undo this group", "Buat asal kumpulan ini");

    /// <summary>The button under one waiting item in the chat; the buttons of an answer are made here, not in the interface.</summary>
    public static string IgnoreOne => PromptLanguage.L("忽略这一条", "Ignore this one");

    private static string Of(string key, string zh, string en, string ms) =>
        Lookup?.Invoke(key) is { Length: > 0 } text && !text.StartsWith('!') ? text : PromptLanguage.L(zh, en, ms);
}
