using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The named UI states the screenshot tool and the settings "interface" gallery render.
/// It lives outside the shell on purpose: the shell keeps its production surface, and
/// this file is the only place that knows about fixture states.
/// </summary>
public static class ShellScenarios
{
    /// <summary>Design 08, U20: the states that are another state with the assistant open.</summary>
    private static readonly HashSet<string> WithAssistant = new(StringComparer.Ordinal)
    {
        "tasks-assistant", "inbox-assistant-zh", "sandbox-assistant-zh", "study-assistant-zh", "calendar-assistant-zh",
        "home-plan-assistant-zh", "home-portal-assistant",
    };

    public static void Apply(ShellViewModel vm, string state)
    {
        // Every state starts from home with no status line.
        vm.GoHomeCommand.Execute(null);

        // design 08, U20 (G1): each page with the assistant open, built from the page's own state
        if (WithAssistant.Contains(state))
        {
            Apply(vm, state.Replace("-assistant", string.Empty, StringComparison.Ordinal));
            if (!vm.AssistantOpen) vm.ToggleAssistantCommand.Execute(null);
            return;
        }

        switch (state)
        {
            case "settings-email-zh":
                Apply(vm, "settings-email");
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                return;
            case "settings-email-off-zh":
                Apply(vm, "settings-email");
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                if (vm.Settings.EmailRetrieval.UseThunderbird) vm.Settings.EmailRetrieval.ToggleThunderbirdCommand.Execute(null);
                return;
            case "settings-privacy":
                vm.ToggleSettingsCommand.Execute(null);
                Select(vm, "Section.Privacy");
                return;
            case "notice-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.ShowNotice(Localizer.Get("Mail.Toast.On"));
                return;
            case "notice-settings-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.ToggleSettingsCommand.Execute(null);
                vm.ShowNotice(Localizer.Get("Calendar.Done.Task"));
                return;
        }

        // the school portal's states have their own setup (they share the demo portal's hooks)
        if (ApplyPortal(vm, state)) return;
        if (ApplyMail(vm, state)) return;

        switch (state)
        {
            case "home":
                break;
            case "home-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                break;
            case "assistant":
                vm.ToggleAssistantCommand.Execute(null);
                break;
            case "calendar-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Calendar);
                break;
            case "calendar-assistant":
                vm.Navigate(NavPage.Calendar);
                vm.ToggleAssistantCommand.Execute(null);
                break;
            case "inbox-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Inbox);
                break;
            case "assistant-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.ToggleAssistantCommand.Execute(null);
                break;
            case "appearance":
                vm.ToggleSettingsCommand.Execute(null);
                Select(vm, "Section.Appearance");
                break;
            case "drawer":
                vm.ToggleDrawerCommand.Execute(null);
                break;
            case "expanded":
                vm.ToggleDrawerCommand.Execute(null);
                vm.ExpandDrawerCommand.Execute(null);
                break;
            case "settings":
                vm.ToggleSettingsCommand.Execute(null);
                break;
            case "settings-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.ToggleSettingsCommand.Execute(null);
                break;
            case "settings-deep":
                vm.ToggleSettingsCommand.Execute(null);
                vm.Settings.Selected = vm.Settings.Sections[^1]; // the deepest listed section
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                break;
            case "settings-model":
                OpenModelSection(vm);
                break;
            case "advanced":
                OpenModelSection(vm);
                vm.Settings.Model.ToggleAdvancedCommand.Execute(null);
                break;
            case "settings-email":
                OpenSettingsAt(vm, "Section.EmailRetrieval");
                break;
            case "settings-web":
                OpenSettingsAt(vm, "Section.WebsiteBrowsing");
                break;
            case "settings-ollama":
                OpenModelSection(vm);
                vm.Settings.Model.OpenOllamaCommand.Execute(null);
                break;
            case "settings-model-zh":
                OpenModelSection(vm);
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                break;
            case "help":
                vm.ToggleHelpCommand.Execute(null);
                break;
            case "cards-full":
                for (var i = 0; i < 12; i++) vm.Cards[2].AddCommand.Execute(null);
                break;
            case "today-list":
                vm.Today.ToggleList();
                break;
            case "today-list-long":
                // twelve made-up tasks due today: the list comes from the sample's own data (design 12, F12)
                (vm.Source as DemoShellDataSource)?.AddSampleTasksDueToday(12, Localizer.Get("Demo.Task.2"));
                vm.ReloadBoards();
                vm.Today.ToggleList();
                break;
            case "today-list-en":
                vm.Today.ToggleList();
                break;
            case "language-menu":
                vm.IsLanguageMenuOpen = true;
                break;
            case "calendar":
                // v2: the calendar is a page
                vm.Navigate(NavPage.Calendar);
                break;
            case "inbox":
                vm.Navigate(NavPage.Inbox);
                break;
            case "study":
                vm.Navigate(NavPage.Study);
                break;
            case "study-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Study);
                break;
            // design 06, F7: the knowledge tab with a material's passages, and a search with its marked words
            case "knowledge-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Study);
                vm.Study.ShowKnowledgeCommand.Execute(null);
                break;
            case "knowledge-search-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Study);
                vm.Study.ShowKnowledgeCommand.Execute(null);
                vm.Study.Knowledge.Query = "用例";
                break;
            // design 36, 5.3: the other language of a pair for the report's screenshot list
            case "knowledge-en":
                vm.Navigate(NavPage.Study);
                vm.Study.ShowKnowledgeCommand.Execute(null);
                break;
            case "settings-web-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                OpenSettingsAt(vm, "Section.WebsiteBrowsing");
                break;
            case "reader-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                OpenReader(vm);
                break;
            // design 36, 5.3: the page index; a proposal confirmed inside the chat
            case "reader-contents":
            case "reader-contents-zh":
            {
                var zhContents = state.EndsWith("-zh", StringComparison.Ordinal);
                if (zhContents) vm.SetLanguageCommand.Execute(Localizer.Chinese);
                // the page marks load after the reader opens, so a named, flagged row cannot be set up here yet
                OpenReader(vm);
                break;
            }
            case "chat-confirm":
            case "chat-confirm-zh":
            {
                var zhChat = state.EndsWith("-zh", StringComparison.Ordinal);
                if (zhChat) vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.InputText = zhChat ? "周五下午三点到五点 ABC123 小组讨论，周日晚上八点复习第 5 章" : "ABC123 group discussion Friday 3-5 pm, and revise chapter 5 on Sunday at 8 pm";
                vm.SubmitInputCommand.Execute(null);
                var asked = vm.Chat[^1];
                asked.Text = zhChat
                    ? "我准备了两条，确认后写进日历：" + Environment.NewLine + "1. 周五 15:00–17:00 ABC123 小组讨论" + Environment.NewLine + "2. 周日 20:00 复习第 5 章"
                    : "I have two entries ready; they go into the calendar once you confirm:" + Environment.NewLine
                      + "1. Friday 15:00–17:00 ABC123 group discussion" + Environment.NewLine + "2. Sunday 20:00 Revise chapter 5";
                asked.IsPending = false;
                asked.SetChoices(zhChat ? ["全部确认写进日历（2）", "都不要"] : ["Confirm all (2)", "Drop them all"], _ => { });
                break;
            }
            case "study-assistant":
                vm.Navigate(NavPage.Study);
                vm.ToggleAssistantCommand.Execute(null);
                break;
            case "review-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Study);
                vm.Study.ShowReview = true;
                break;
            case "review-cover-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Study);
                vm.Study.ShowReview = true;
                vm.Study.Review.Cover = true;
                vm.Study.Review.AllRows().First().IsRevealed = true;
                break;
            case "review-open":
                vm.Navigate(NavPage.Study);
                vm.Study.ShowReview = true;
                vm.Study.Review.AllRows().First().IsExpanded = true;
                break;
            case "reader-review-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                OpenReader(vm);
                vm.Reader.Question = Localizer.Get("Reader.DefaultQuestion");
                vm.Reader.AskAsync().GetAwaiter().GetResult();
                vm.Reader.AddToReviewAsync(vm.Reader.Exchanges[0]).GetAwaiter().GetResult();
                break;
            case "privacy-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                _ = vm.Outbound.AskAsync(new OutboundPrompt("https://api.example-cloud.com/v1",
                [
                    new OutboundSpot("student_id", "…这一页是我的作业，我的学号是 98765432，帮我看看这一段…",
                        "…这一页是我的作业，我的学号是 [STUDENT_ID]，帮我看看这一段…"),
                    new OutboundSpot("email", "…有问题请联系 ali@student.example.edu 或者…",
                        "…有问题请联系 [EMAIL] 或者…"),
                ], "这一页是我的作业，我的学号是 98765432，帮我看看这一段。有问题请联系 ali@student.example.edu 或者组长。",
                "这一页是我的作业，我的学号是 [STUDENT_ID]，帮我看看这一段。有问题请联系 [EMAIL] 或者组长。"));
                break;
            case "study-empty":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Study);
                foreach (var row in vm.Study.Documents.ToList())
                {
                    row.ForgetCommand.Execute(null); // arms
                    row.ForgetCommand.Execute(null); // removes
                }

                break;
            case "ask-multiline-zh":
                // A3: three lines in the ask box, the second and third started with Shift+Enter
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.InputText = "帮我安排下周的复习：" + Environment.NewLine + "周三下午两点到四点复习组织行为学"
                               + Environment.NewLine + "周五前读完第三到五章";
                break;
            case "tasks-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Tasks);
                break;
            case "tasks-edit-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Tasks);
                vm.Tasks.Groups[1].Rows[0].EditCommand.Execute(null);
                break;
            case "tasks-delete-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Tasks);
                vm.Tasks.Groups[1].Rows[0].DeleteCommand.Execute(null);
                break;
            case "tasks-assistant-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Tasks);
                vm.ToggleAssistantCommand.Execute(null);
                break;
            case "tasks":
                vm.Navigate(NavPage.Tasks);
                break;
            case "chat-markdown-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.InputText = "include 和 extend 有什么区别？";
                vm.SubmitInputCommand.Execute(null);
                vm.Chat[^1].Text = string.Join(Environment.NewLine,
                    "## 两者的区别", "- **include**：子流程一定执行", "- **extend**：满足条件才插入",
                    "1. 画图时箭头方向相反", "例如 `登录` 是常见的 include。");
                vm.Chat[^1].Note = "出处：SAD notes week 3.pdf 第 2 页";
                vm.Chat[^1].IsPending = false;
                break;
            case "chat-note-zh":
                // 11-29: the whole answer in the panel, the note about which model answered on its own line
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.InputText = "第三章怎么复习比较好？";
                vm.SubmitInputCommand.Execute(null); // asking opens the panel and clears its suggestions
                var noted = vm.Chat[^1];
                noted.Text = "可以分三步：" + Environment.NewLine
                             + "1. 先把第三章的例题重新做一遍，只看题目，不看答案。" + Environment.NewLine
                             + "2. 对照讲义第 12 到 15 页，把做错的地方标出来。" + Environment.NewLine
                             + "3. 最后做课后练习一到五，做完再看答案。";
                noted.Note = "（云端连不上，这次由本机模型 qwen2.5:3b 回答。）";
                noted.IsPending = false;
                break;
            case "chat":
                vm.InputText = "帮我把 SDLC 复习排进下周";
                vm.SubmitInputCommand.Execute(null);
                break;
            case "chat-picture":
                // a picture sent with no words: the sample answer (design 07, F12) and the text read from it
                vm.AttachImage(new ImageAttachment("notice.png", 900, 360, [0x89, 0x50, 0x4E, 0x47, 1, 2, 3]));
                vm.SubmitInputCommand.Execute(null);
                break;
            case "calendar-marks" or "calendar-marks-zh" or "calendar-marks-assistant-zh" or "home-marks" or "home-marks-zh" or "home-marks-assistant-zh" or "plan-marks-zh":
                // design 58: the day after tomorrow has two pairs at the same time and is full; tomorrow's pair is not among its chips
                if (state.EndsWith("-zh", StringComparison.Ordinal)) vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Calendar);
                AddSample(vm, 1, ("08:00", "09:00", "ABC123 Tutorial"), ("09:00", "10:00", "XYZ200 Lab"), ("15:00", "16:00", "ABC123 Lecture"), ("15:30", "16:30", "Group meeting"));
                AddSample(vm, 2, ("10:00", "12:00", "ABC123 Lecture"), ("11:00", "12:30", "Group meeting for the project report"), ("14:00", "17:00", "XYZ200 Lab"),
                    ("17:00", "18:00", "ABC123 Tutorial"), ("19:00", "21:30", "Club night"));
                vm.Calendar.SelectDay(DateTime.Today.AddDays(2));
                if (state.StartsWith("home", StringComparison.Ordinal)) vm.Navigate(NavPage.Today);
                if (state.StartsWith("plan", StringComparison.Ordinal)) vm.PlanStudyCommand.Execute(null);
                if (state.Contains("assistant", StringComparison.Ordinal)) vm.ToggleAssistantCommand.Execute(null);
                break;
            case "calendar-clash":
                // design 31, R11: the add form in use on the day of the sample exam, which is still waiting (the longest sentence)
                vm.Navigate(NavPage.Calendar);
                vm.Calendar.SelectDay(DateTime.Today.AddDays(6));
                vm.Calendar.FormTitle = "ABC123 Tutorial";
                vm.Calendar.FormStart = "09:30";
                vm.Calendar.FormEnd = "10:30";
                break;
            case "calendar-day-clash":
                // design 31, R13: a lab saved over the sample's 13:00–14:00 class five days on: both rows carry the mark
                vm.Navigate(NavPage.Calendar);
                vm.Calendar.SelectDay(DateTime.Today.AddDays(5));
                vm.Calendar.FormTitle = "XYZ110 Lab";
                vm.Calendar.FormStart = "13:30";
                vm.Calendar.FormEnd = "14:30";
                vm.Calendar.SaveCommand.Execute(null);
                break;
            case "revise-clash":
                // design 31, R11: the sample item's edit form moved onto the sample exam, which is still waiting
                vm.Navigate(NavPage.Inbox);
                if (vm.Inbox.FirstOrDefault(e => e.Head.Ref == "demo-2") is { } entry) vm.ReviseIncomingCommand.Execute(entry);
                if (vm.Dialog.Form is { } form)
                {
                    form.Date = DateTime.Today.AddDays(6);
                    form.Start = "09:30";
                    form.End = "10:30";
                }

                break;
            case "settings-privacy-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.ToggleSettingsCommand.Execute(null);
                Select(vm, "Section.Privacy");
                break;
            case "help-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.ToggleHelpCommand.Execute(null);
                break;
            case "reminder-zh":
                // what the student sees at 14:50 with a test at 15:00 and a draft due tomorrow
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                PinReminders(vm, 2);
                break;
            case "reminder":
                PinReminders(vm, 2);
                break;
            case "reminder-fixed-zh":
                // 12-10: the same today page in the old fixed 1280x720 layout, to compare window sizes
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.IsFixedLayout = true;
                PinReminders(vm, 2);
                break;
            case "reminder-more-zh":
                // five reminders: three cards and "还有 2 条提醒" (design 12, R9)
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                PinReminders(vm, 5);
                break;
            case "calendar-deadline-zh":
                // a reminder brought the student to today: the deadline row first, marked (design 12, R8)
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Calendar);
                vm.Calendar.Reveal(DateTime.Today, "deadline:t2");
                break;
            case "sandbox":
                vm.Navigate(NavPage.Sandbox);
                break;
            case "sandbox-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Sandbox);
                break;
            case "sandbox-edit-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.Navigate(NavPage.Sandbox);
                vm.Sandbox.Sections[0].EditCommand.Execute(null);
                break;
            case "dialog-incoming":
                OpenFirstRow(vm.Cards[1]);
                break;
            case "dialog-note":
                OpenFirstRow(vm.Cards[2]);
                break;
            case "dialog-compose":
                OpenFirstRow(vm.Cards[2]);
                Click(vm, primary: false, Localizer.Get("Dialog.AiHandle"));
                break;
            case "dialog-revise-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                OpenFirstRow(vm.Cards[1]);
                Click(vm, primary: false, Localizer.Get("Dialog.Revise"));
                break;
            case "reader":
                OpenReader(vm);
                break;
            // 12-10 walk-through ruling: reminders over the close-reading page, just popped up and folded
            case "reader-reminder-zh":
            case "reader-reminder-folded-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                OpenReader(vm);
                PinReminders(vm, 2);
                if (state == "reader-reminder-folded-zh") vm.FoldReminders();
                break;
            // design 08, U20: the profile picture and its menu
            case "search-zh":
            case "search-recent-zh":
            case "search-none-zh":
            case "search-assistant-zh":
            {
                // global search (三层规划 十.2): the panel in its four states
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                if (state == "search-assistant-zh") vm.AssistantOpen = true;
                vm.Search.Focused = true;
                if (state == "search-assistant-zh") vm.Search.RequestFocus();
                vm.Search.Query = state switch { "search-recent-zh" => string.Empty, "search-none-zh" => "斑马", _ => "SDLC" };
                if (vm.Search.HasText) vm.Search.RunAsync().Wait(2000);
                break;
            }
            case "avatar-menu-zh":
            case "avatar-set-zh":
            case "avatar-set-menu":
                if (state.EndsWith("-zh", StringComparison.Ordinal)) vm.SetLanguageCommand.Execute(Localizer.Chinese);
                if (state.StartsWith("avatar-set", StringComparison.Ordinal) && vm.Source is DemoShellDataSource avatarDemo)
                {
                    avatarDemo.UseDemoAvatar();
                    vm.Avatar.Reload();
                }

                if (state.EndsWith("menu", StringComparison.Ordinal) || state == "avatar-menu-zh") vm.Avatar.IsMenuOpen = true;
                break;
            // design 14, 5.7: the quick bar and Settings › Point read
            case "reader-quick":
            case "reader-quick-zh":
            case "reader-map-zh":
            case "reader-map":
                if (state.EndsWith("-zh", StringComparison.Ordinal)) vm.SetLanguageCommand.Execute(Localizer.Chinese);
                OpenReader(vm);
                vm.Reader.SelectRectangle(0.10, 0.18, 0.78, 0.36);
                vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == (state.StartsWith("reader-map", StringComparison.Ordinal) ?ReaderActionIds.MindMap : ReaderActionIds.Explain)))
                    .GetAwaiter().GetResult();
                break;
            case "reader-mapview-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                OpenReader(vm);
                vm.Reader.SelectRectangle(0.10, 0.18, 0.78, 0.36);
                vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
                vm.Reader.OpenMapCommand.Execute(vm.Reader.Exchanges.LastOrDefault());
                break;
            // design 24, 4.1: 通用, after the sample check
            case "settings-general":
            case "settings-general-zh":
                if (state.EndsWith("-zh", StringComparison.Ordinal)) vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.OpenSettingsSection("Section.General");
                vm.Settings.EnvCheck.Begin();
                vm.Settings.EnvCheck.End(EnvCheckSample.Lines());
                break;
            case "settings-reader-zh":
            case "settings-reader-edit-zh":
            case "settings-reader":
                if (state.EndsWith("-zh", StringComparison.Ordinal)) vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.OpenSettingsSection("Section.Reader");
                vm.Settings.Reader.AddCommand.Execute(null);
                vm.Settings.Reader.EditName = Localizer.Get("Demo.Reader.Quick.Custom.Name");
                vm.Settings.Reader.EditInstruction = Localizer.Get("Demo.Reader.Quick.Custom.Instruction");
                vm.Settings.Reader.SaveEditCommand.Execute(null);
                if (state == "settings-reader-edit-zh") vm.Settings.Reader.Rows[0].EditCommand.Execute(null);
                break;
            case "reader-ask":
                OpenReader(vm);
                vm.Reader.SelectRectangle(0.10, 0.18, 0.78, 0.36);
                vm.Reader.Question = Localizer.Get("Reader.DefaultQuestion");
                vm.Reader.AskAsync().GetAwaiter().GetResult();
                break;
            case "toast":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.InputText = Localizer.Get("Demo.Note1");
                vm.SubmitInputCommand.Execute(null);
                break;

            // ---- study plan (proposal UC09; plan section 十.1) ----
            case "plan":
                vm.PlanStudyCommand.Execute(null);
                break;
            case "plan-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                break;
            case "plan-assistant-zh":
                // asked in the assistant, then "view plan"; one block left out (the mockup's second frame)
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.InputText = Localizer.Get("Demo.Plan.Ask");
                vm.SubmitInputCommand.Execute(null);
                vm.OpenStudyPlanCommand.Execute(null);
                LeaveOutLast(vm);
                break;
            case "plan-deselected-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                LeaveOutLast(vm);
                break;
            case "plan-unplaced-zh":
                // an exam tomorrow needs more time than today has left
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                (vm.Source as DemoShellDataSource)?.AddPlanTask("p0", "Demo.PlanTask.Exam", 1, 3, 90);
                vm.PlanStudyCommand.Execute(null);
                break;
            case "plan-conflict-zh":
                // something was added to the calendar after the draft was made
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                if (vm.StudyPlan.Plan?.Blocks.FirstOrDefault(b => b.Date.Date > DateTime.Today) is { } clash)
                {
                    vm.Source.AddCalendarEntry(clash.Date, StudyPlanText.Clock(clash.Start),
                        StudyPlanText.Clock(clash.Start + TimeSpan.FromHours(1)), Localizer.Get("Demo.Plan.Club"));
                    vm.StudyPlan.Open();
                }

                break;
            case "plan-stale-zh":
                // a draft made two days ago, three of its blocks over by now
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                (vm.Source as DemoShellDataSource)?.AgePlanDraft(2, 3);
                vm.StudyPlan.Open();
                break;
            case "plan-covered-zh":
                // every block written, then asked again: the week already has its study time
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                if (vm.StudyPlan.Plan is { } drafted) vm.Source.ConfirmStudyPlanBlocks(drafted.LiveBlocks.Select(b => b.Key).ToList());
                vm.StudyPlan.Close();
                vm.PlanStudyCommand.Execute(null);
                break;
            case "plan-late-zh":
                // a report two days late, a quiz yesterday, a task long overdue
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                (vm.Source as DemoShellDataSource)?.AddPlanTask("p5", "Demo.PlanTask.Late", -2, 2, 90);
                (vm.Source as DemoShellDataSource)?.AddPlanTask("p6", "Demo.PlanTask.OldQuiz", -1, 3, 90);
                (vm.Source as DemoShellDataSource)?.AddPlanTask("p7", "Demo.PlanTask.Late", -10, 2, 90);
                vm.PlanStudyCommand.Execute(null);
                break;
            case "plan-empty-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                (vm.Source as DemoShellDataSource)?.ClearPlanTasks();
                vm.PlanStudyCommand.Execute(null);
                break;
            case "inbox-plan-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                vm.Navigate(NavPage.Inbox);
                break;
            case "home-plan-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                vm.Navigate(NavPage.Today);
                break;
            case "plan-color-zh":
                // the colour panel of the first task, as a click on its chip opens it
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                vm.StudyPlan.Legend.FirstOrDefault()?.PickColorCommand.Execute(null);
                break;
            case "plan-look-zh":
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                vm.StudyPlan.OpenLooksCommand.Execute(null);
                break;
            case "plan-navy-zh":
                // calendar entries drawn navy (picked in the look panel)
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                vm.StudyPlan.OpenLooksCommand.Execute(null);
                vm.StudyPlan.Looks.Options.FirstOrDefault(o => o.Key == "navy")?.PickCommand.Execute(null);
                vm.StudyPlan.Looks.Close();
                break;
            case "calendar-plan-zh":
                // back to the month with the draft still waiting: the banner above the month
                vm.SetLanguageCommand.Execute(Localizer.Chinese);
                vm.PlanStudyCommand.Execute(null);
                vm.StudyPlan.BackCommand.Execute(null);
                break;
        }
    }

    // ---- the school portal (plan section 十.3) ----

    /// <summary>
    /// The school portal's states. Each is shown in Chinese with "-zh", in English with "-en" or no suffix.
    /// The settings card: no address, signed out, signed in, reading, the results and the problems, the
    /// sign-out question; the portal cards in To confirm, a download under way, the details dialog of a
    /// file card, the keep question, the today page; and the reading record in the privacy section.
    /// </summary>
    public static IReadOnlyList<string> PortalStates { get; } =
    [
        "portal-noseed", "portal-signedout", "portal-signedin", "portal-reading", "portal-done", "portal-nochange",
        "portal-partial", "portal-expired", "portal-offline", "portal-unrecognised", "portal-signout",
        "inbox-portal", "inbox-portal-download", "dialog-portal-file", "dialog-portal-keep", "home-portal",
        "privacy-portal-log",
    ];

    /// <summary>Mail reading (design 11, 6.7): "-zh" Chinese, "-en" English.</summary>
    public static IReadOnlyList<string> MailStates { get; } =
        ["inbox-mail", "inbox-mail-reading", "inbox-mail-nothing", "inbox-mail-failed", "dialog-mail", "mail-original", "mail-original-html",
         "settings-mail", "settings-mail-notset"];

    private static bool ApplyMail(ShellViewModel vm, string state)
    {
        var name = state;
        string? language = null;
        if (state.EndsWith("-zh", StringComparison.Ordinal)) { name = state[..^3]; language = Localizer.Chinese; }
        else if (state.EndsWith("-en", StringComparison.Ordinal)) { name = state[..^3]; language = Localizer.English; }
        if (!MailStates.Contains(name) || vm.Source is not DemoShellDataSource demo) return false;
        if (language is not null) vm.SetLanguageCommand.Execute(language);
        if (vm.Dialog.IsOpen) vm.Dialog.CancelCommand.Execute(null);

        void Read(DemoShellDataSource.MailDemoRead? next = null)
        {
            demo.MailNextRead = next;
            var read = vm.ReadMailCoreAsync();
            for (var i = 0; i < 50 && !read.IsCompleted; i++) System.Threading.Thread.Sleep(10);
        }

        InboxEntry Mail(string start) => vm.Inbox.First(e => e.IsMail && e.Mail!.Subject.StartsWith(start, StringComparison.Ordinal));

        switch (name)
        {
            case "inbox-mail":
                vm.Navigate(NavPage.Inbox);
                Read();
                break;
            case "inbox-mail-reading":
                vm.Navigate(NavPage.Inbox);
                demo.MailHoldRead = new TaskCompletionSource();
                _ = vm.ReadMailCoreAsync();
                break;
            case "inbox-mail-nothing":
                vm.Navigate(NavPage.Inbox);
                Read();
                Read();
                break;
            case "inbox-mail-failed":
                vm.Navigate(NavPage.Inbox);
                Read(DemoShellDataSource.MailDemoRead.FolderMissing);
                break;
            case "dialog-mail":
                vm.Navigate(NavPage.Inbox);
                Read();
                var exam = Mail("ABC101");
                exam.Command?.Execute(exam.Head);
                break;
            case "mail-original":
            case "mail-original-html":
                vm.Navigate(NavPage.Inbox);
                Read();
                var mail = Mail(name == "mail-original" ? "ABC101" : "Urgent");
                mail.Command?.Execute(mail.Head);
                vm.OpenMailOriginalCommand.Execute(mail);
                break;
            case "settings-mail":
                vm.OpenSettingsSection("Section.EmailRetrieval");
                break;
            case "settings-mail-notset":
                demo.MailDemoFresh();
                vm.RefreshMailStatus();
                vm.OpenSettingsSection("Section.EmailRetrieval");
                break;
        }

        return true;
    }

    private static bool ApplyPortal(ShellViewModel vm, string state)
    {
        var name = state;
        string? language = null;
        if (state.EndsWith("-zh", StringComparison.Ordinal))
        {
            name = state[..^3];
            language = Localizer.Chinese;
        }
        else if (state.EndsWith("-en", StringComparison.Ordinal))
        {
            name = state[..^3];
            language = Localizer.English;
        }

        if (!PortalStates.Contains(name)) return false;

        if (language is not null) vm.SetLanguageCommand.Execute(language);
        if (vm.Dialog.IsOpen) vm.Dialog.CancelCommand.Execute(null);

        // the demo portal starts each state from the same place: made-up site, read yesterday, at once
        var demo = vm.Source as DemoShellDataSource;
        switch (name)
        {
            case "portal-noseed":
                demo?.PortalDemoFresh();
                break;
            case "portal-signedout":
                demo?.PortalDemoReturning();
                break;
            default:
                demo?.PortalDemoSignedIn();
                break;
        }

        vm.ResetPortal();
        vm.ReloadBoards(); // the cards of an earlier state leave with the demo's list

        switch (name)
        {
            case "portal-noseed":
            case "portal-signedout":
            case "portal-signedin":
                OpenSettingsAt(vm, "Section.Portal");
                break;
            case "portal-reading":
                // a read that waits after its fifth page: the bar, "已读 5 页（最多 24 页）" and 取消
                if (demo is not null) demo.PortalHoldAtPage = 5;
                OpenSettingsAt(vm, "Section.Portal");
                _ = vm.ReadPortalAsync();
                break;
            case "portal-done":
            case "portal-nochange":
            case "portal-partial":
            case "portal-expired":
            case "portal-offline":
            case "portal-unrecognised":
                if (demo is not null)
                {
                    demo.PortalNextRead = name switch
                    {
                        "portal-nochange" => DemoShellDataSource.PortalDemoRead.NoChange,
                        "portal-partial" => DemoShellDataSource.PortalDemoRead.Partial,
                        "portal-expired" => DemoShellDataSource.PortalDemoRead.Expired,
                        "portal-offline" => DemoShellDataSource.PortalDemoRead.Offline,
                        "portal-unrecognised" => DemoShellDataSource.PortalDemoRead.NotRecognised,
                        _ => DemoShellDataSource.PortalDemoRead.News,
                    };
                }

                OpenSettingsAt(vm, "Section.Portal");
                _ = vm.ReadPortalAsync();
                break;
            case "portal-signout":
                OpenSettingsAt(vm, "Section.Portal");
                vm.Settings.Portal.SignOutCommand.Execute(null);
                break;
            case "inbox-portal":
                _ = vm.ReadPortalAsync();
                vm.Navigate(NavPage.Inbox);
                break;
            case "inbox-portal-download":
                // "下载并收录" pressed on the file card; the download waits on its fourth page
                _ = vm.ReadPortalAsync();
                if (demo is not null) demo.PortalHoldDownload = true;
                vm.Navigate(NavPage.Inbox);
                if (vm.Inbox.FirstOrDefault(e => e.Portal?.Kind == PortalCardKind.File) is { } file)
                    vm.ConfirmIncomingCommand.Execute(file);
                break;
            case "dialog-portal-file":
                _ = vm.ReadPortalAsync();
                vm.Navigate(NavPage.Inbox);
                OpenPortalRow(vm, PortalCardKind.File);
                break;
            case "dialog-portal-keep":
                _ = vm.ReadPortalAsync();
                vm.Navigate(NavPage.Inbox);
                if (vm.Inbox.FirstOrDefault(e => e.Portal?.Kind == PortalCardKind.Gone) is { } gone)
                    vm.IgnoreIncomingCommand.Execute(gone);
                break;
            case "home-portal":
                _ = vm.ReadPortalAsync();
                break;
            case "privacy-portal-log":
                // after a read, "查看读取记录 ›" from the portal card
                _ = vm.ReadPortalAsync();
                OpenSettingsAt(vm, "Section.Portal");
                vm.Settings.Portal.ViewLogCommand.Execute(null);
                break;
        }

        return true;
    }

    /// <summary>Click the portal card of this kind, as the student would, to open its details.</summary>
    private static void OpenPortalRow(ShellViewModel vm, PortalCardKind kind)
    {
        var item = vm.Cards[1].Items.FirstOrDefault(i => i.Portal?.Kind == kind);
        item?.Command?.Execute(item);
    }

    /// <summary>Click the last suggested block, as the student would, to leave it out.</summary>
    private static void LeaveOutLast(ShellViewModel vm)
    {
        var last = vm.StudyPlan.Days.SelectMany(d => d.Blocks).LastOrDefault();
        last?.ToggleCommand.Execute(null);
    }

    private static void OpenSettingsAt(ShellViewModel vm, string key)
    {
        vm.ToggleSettingsCommand.Execute(null);
        Select(vm, key);
    }

    /// <summary>Open the point-read window on the demo document, box and all.</summary>
    private static void OpenReader(ShellViewModel vm)
    {
        vm.ClosePanels();
        vm.Reader.OpenPreview("demo-lecture.pdf");
        vm.Reader.SelectRectangle(0.10, 0.18, 0.78, 0.36);
    }

    private static void OpenModelSection(ShellViewModel vm)
    {
        vm.ToggleSettingsCommand.Execute(null);
        Select(vm, "Section.Model");
    }

    private static void Select(ShellViewModel vm, string key)
    {
        var section = vm.Settings.Sections.FirstOrDefault(s => s.Key == key);
        if (section is not null) vm.Settings.Selected = section;
    }

    /// <summary>A row click is what the user does, so the fixture does exactly that.</summary>
    private static void OpenFirstRow(CardViewModel card)
    {
        if (card.Items.Count == 0) return;
        var item = card.Items[0];
        item.Command?.Execute(item);
    }

    private static void Click(ShellViewModel vm, bool primary, string? text = null)
    {
        var button = vm.Dialog.Buttons.FirstOrDefault(b =>
            b.Primary == primary && (text is null || b.Text == text));
        button?.Command.Execute(null);
    }

    /// <summary>
    /// Reminders that match the sample calendar: the entry today 15:00–17:00 (as at 14:50) and the sample task due today;
    /// more than two adds made-up ones so the "还有 N 条" line shows.
    /// </summary>
    private static void PinReminders(ShellViewModel vm, int count)
    {
        if (vm.Source is not DemoShellDataSource demo) return;
        var today = DateTime.Today;
        var all = new List<ReminderNotice>
        {
            new("entry:1:demo", ReminderCard.BlockKind, Localizer.Get("Demo.Plan1.Title"), today.AddHours(15), today.AddHours(17),
                ReminderNotice.Soon, "entry:1", Priority: 10),
            new("deadline:t2:demo", ReminderCard.TaskKind, Localizer.Get("Demo.Task.2"), today, null,
                ReminderNotice.DueToday, "deadline:t2", Timed: false, Priority: 20),
            new("deadline:t1:demo", ReminderCard.TaskKind, Localizer.Get("Demo.Task.1"), today.AddDays(-1), null,
                ReminderNotice.Overdue, "deadline:t1", Timed: false, Priority: 30, OverdueDays: 1),
            new("entry:2:demo", ReminderCard.BlockKind, Localizer.Get("Demo.Strip1"), today.AddDays(1).AddHours(10), today.AddDays(1).AddHours(12),
                ReminderNotice.Before, "entry:2", Priority: 50),
            new("deadline:t3:demo", ReminderCard.TaskKind, Localizer.Get("Demo.Task.3"), today.AddDays(3), null,
                ReminderNotice.DueTomorrow, "deadline:t3", Timed: false, Priority: 60),
        };
        demo.Pinned.Clear();
        demo.Pinned.AddRange(all.Take(count));
        vm.CheckReminders(DateTime.Now);
    }

    /// <summary>Design 58: sample entries saved through the calendar's own form, so the marks are the program's.</summary>
    private static void AddSample(ShellViewModel vm, int days, params (string Start, string End, string Title)[] entries)
    {
        foreach (var (start, end, title) in entries)
        {
            vm.Calendar.SelectDay(DateTime.Today.AddDays(days));
            vm.Calendar.FormTitle = title;
            vm.Calendar.FormStart = start;
            vm.Calendar.FormEnd = end;
            vm.Calendar.SaveCommand.Execute(null);
        }
    }
}
