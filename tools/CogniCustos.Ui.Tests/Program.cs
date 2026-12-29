using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;
using Avalonia.Media;
using Avalonia.LogicalTree;
using System.Text.RegularExpressions;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Headless regression suite. Every assertion here exists because it once broke
/// or because a reviewer would reasonably expect it to hold.
/// </summary>
internal static partial class Program
{
    private const string XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static int _failures;

    [STAThread]
    public static int Main()
    {
        AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia()
            .WithInterFont()
            .SetupWithoutStarting();

        // ---- language resources ----
        Test("language_files_have_identical_non_empty_keys", (_, _) =>
        {
            var en = ReadLanguageFile("en");
            var zh = ReadLanguageFile("zh");

            Check(en.Count > 0, "english resource file is empty");
            Check(en.Keys.OrderBy(k => k).SequenceEqual(zh.Keys.OrderBy(k => k)),
                $"key sets differ: only-en=[{string.Join(", ", en.Keys.Except(zh.Keys))}] " +
                $"only-zh=[{string.Join(", ", zh.Keys.Except(en.Keys))}]");

            foreach (var (key, value) in en.Concat(zh))
            {
                Check(!string.IsNullOrWhiteSpace(value), $"empty value for key '{key}'");
            }
        });

        Test("settings_sections_all_have_resources", (_, _) =>
        {
            var en = ReadLanguageFile("en");
            foreach (var key in SettingsViewModel.Keys)
            {
                Check(en.ContainsKey(key), $"missing settings resource '{key}'");
            }

            // 17 from the sketch + "门户" (the portal section added with the WebView2 sign-in work)
            Check(SettingsViewModel.Keys.Count == 19, $"expected 19 sections, got {SettingsViewModel.Keys.Count}");
        });

        Test("every_key_resolves_in_both_languages", (_, _) =>
        {
            var keys = ReadLanguageFile("en").Keys.ToList();
            foreach (var language in Localizer.Languages)
            {
                Localizer.SetLanguage(language);
                foreach (var key in keys)
                {
                    var text = Localizer.Get(key);
                    Check(text != $"!{key}!" && text.Length > 0, $"key '{key}' missing in '{language}'");
                }
            }
        });

        // ---- input box ----
        // re-layout v2 (A8): the input box belongs to the assistant panel. Before v2 the text
        // (and the answer) were added to today's reminder line; now they go into the chat.
        Test("enter_sends_to_the_assistant_and_clears_input", (vm, w) =>
        {
            var input = InputBox(w);
            var remindersBefore = vm.Today.Items.Count;
            input.Focus();
            input.Text = "typed question";
            Pump();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(vm.Chat.Count == 2, $"expected the question and its answer line, got {vm.Chat.Count} lines");
            Check(vm.Chat[0].IsUser && vm.Chat[0].Text == "typed question", "the question is not the first chat line");
            Check(vm.Chat[1].IsAssistant && !vm.Chat[1].IsPending, "the answer line did not settle");
            Check(vm.InputText.Length == 0, "input was not cleared");
            Check(vm.Today.Items.Count == remindersBefore, "a question must not become a reminder");
            Check(vm.Cards[0].Items.All(item => item.Title != "typed question"),
                "the calendar card must not receive chat text");
        });

        Test("shift_enter_starts_a_new_line_and_enter_still_sends", (vm, w) =>
        {
            var input = InputBox(w);
            input.Focus();
            input.Text = "第一行";
            input.CaretIndex = input.Text.Length;
            Pump();
            w.KeyPress(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, null);
            Pump();
            Check(vm.Chat.Count == 0, "Shift+Enter sent the question");
            Check(vm.InputText.StartsWith("第一行", StringComparison.Ordinal) && vm.InputText.Contains('\n'),
                $"Shift+Enter did not start a new line: '{vm.InputText}'");
            input.Text += "第二行";
            input.CaretIndex = input.Text.Length;
            Pump();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(vm.Chat.Count == 2 && vm.Chat[0].IsUser, $"Enter did not send, chat lines: {vm.Chat.Count}");
            var sent = vm.Chat[0].Text;
            Check(sent.Contains("第一行") && sent.Contains("第二行") && sent.Contains('\n'),
                $"the question lost its lines: '{sent}'");
            Check(vm.InputText.Length == 0, "input was not cleared");
        });

        Test("the_ask_box_grows_to_show_several_lines_then_scrolls", (vm, w) =>
        {
            var pill = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AskPill");
            var input = InputBox(w);
            input.Text = "一行";
            Pump();
            var oneLine = input.Bounds.Height;
            var pillOneLine = pill.Bounds.Height;
            input.Text = string.Join(Environment.NewLine, "第一行", "第二行", "第三行");
            Pump();
            var threeLines = input.Bounds.Height;
            Check(threeLines >= oneLine * 2.5, $"three lines should show as three: {oneLine:0.#} for one, {threeLines:0.#} for three");
            Check(pill.Bounds.Height > pillOneLine + 20, $"the ask pill did not grow: {pillOneLine:0.#} -> {pill.Bounds.Height:0.#}");
            var bottom = pill.TranslatePoint(new Point(0, pill.Bounds.Height), w)!.Value.Y;
            Check(Math.Abs(bottom - (w.Bounds.Height - 20)) < 1, $"the pill should grow upwards from the bottom, ends at {bottom:0.#}");
            input.Text = string.Join(Environment.NewLine, Enumerable.Range(1, 12).Select(i => $"第{i}行"));
            Pump();
            Check(input.Bounds.Height <= 110.5, $"the box should stop growing at 110 and scroll, got {input.Bounds.Height:0.#}");
            input.Text = string.Empty;
            Pump();
            Check(Math.Abs(pill.Bounds.Height - 48) < 0.5, $"an empty box should go back to 48, got {pill.Bounds.Height:0.#} (text box {input.Bounds.Height:0.#})");
        });

        Test("the_panel_input_takes_new_lines_too", (vm, w) =>
        {
            vm.ToggleAssistantCommand.Execute(null);
            Pump();
            var panelInput = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "PanelInputBox");
            panelInput.Focus();
            panelInput.Text = "上一行";
            panelInput.CaretIndex = panelInput.Text.Length;
            Pump();
            w.KeyPress(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, null);
            Pump();
            Check(vm.Chat.Count == 0 && vm.InputText.Contains('\n'), "Shift+Enter in the panel did not start a new line");
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(vm.Chat.Count == 2 && vm.Chat[0].Text == "上一行", $"Enter in the panel did not send the trimmed question: '{(vm.Chat.Count > 0 ? vm.Chat[0].Text : "")}'");
        });

        Test("the_whole_answer_is_shown_and_its_note_apart", (_, _) =>
        {
            var source = new RecordingSource();
            var answer = "第一点：先看第三章的例题。\n第二点：再做课后练习一到五。\n" + new string('长', 150);
            source.NextReply = new AssistantReply(answer, ["（云端连不上，这次由本机模型 qwen2.5:3b 回答。）"]);
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.InputText = "这一章怎么复习";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                var reply = shell.Chat.Last();
                Check(reply.IsAssistant && !reply.IsPending, "the answer did not arrive");
                Check(reply.Text == answer, $"the answer was cut or changed: {reply.Text.Length} of {answer.Length} characters");
                Check(reply.HasNote && reply.Note!.Contains("qwen2.5:3b"), "the note did not reach the message");
                var note = window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "AnswerNote" && t.IsEffectivelyVisible);
                Check(note is not null && (note.Text ?? "").Contains("qwen2.5:3b"), "the note is not shown as its own label");
                var shown = window.GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.IsEffectivelyVisible).Select(Shown).ToList();
                Check(shown.Any(t => t == answer), "the whole answer is not on screen");
                Check(shown.All(t => !t.Contains("qwen2.5:3b")), "the note is mixed into the answer text");
            }
            finally
            {
                window.Close();
            }
        });

        Test("an_answer_in_markdown_is_shown_formatted_not_as_symbols", (_, _) =>
        {
            const string answer = "## 区别\n- **include**：一定执行\n- `extend`：按条件插入\n2*3=6\n```\nfor x in y:\n```";
            var shell = new ShellViewModel(new RecordingSource { NextReply = new AssistantReply(answer, []) });
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.InputText = "区别";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                var block = window.GetVisualDescendants().OfType<SelectableTextBlock>().First(t => t.Name == "AnswerText" && t.IsEffectivelyVisible);
                Check(Shown(block) == "区别\n• include：一定执行\n• extend：按条件插入\n2*3=6\nfor x in y:", "shown as: " + Shown(block));
                var bold = block.Inlines!.OfType<Avalonia.Controls.Documents.Run>().First(r => r.Text == "include");
                Check(bold.FontWeight == FontWeight.SemiBold, "bold text is not bold");
                Check(shell.Chat.Last().Text == answer, "the stored answer must stay as the model wrote it");
            }
            finally
            {
                window.Close();
            }
        });

        Test("new_conversation_clears_the_panel_and_tells_the_source", (_, _) =>
        {
            var source = new RecordingSource { NextReply = new AssistantReply("好的。", []) };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                if (!shell.AssistantOpen) shell.ToggleAssistantCommand.Execute(null);
                Pump();
                var button = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "NewChatButton");
                Check(!button.IsVisible, "an empty conversation offers to start over");
                shell.InputText = "你好";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Check(button.IsEffectivelyVisible, "no new-conversation button");
                button.Command!.Execute(null);
                Pump();
                Check(shell.Chat.Count == 0 && shell.ChatIsEmpty && source.NewConversations == 1, "the conversation was not cleared");
            }
            finally
            {
                window.Close();
            }
        });

        Test("an_answer_without_notes_shows_no_note_label", (_, _) =>
        {
            var source = new RecordingSource { NextReply = new AssistantReply("好的，已经记下了。", []) };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.InputText = "记一下";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                var reply = shell.Chat.Last();
                Check(reply.Text == "好的，已经记下了。" && !reply.HasNote, "an answer without notes got a note");
                Check(window.GetVisualDescendants().OfType<TextBlock>().All(t => t.Name != "AnswerNote" || !t.IsEffectivelyVisible),
                    "an empty note label is on screen");
            }
            finally
            {
                window.Close();
            }
        });

        Test("a_long_answer_is_shown_from_its_first_line", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                for (var i = 0; i < 4; i++) // earlier turns, so the panel already scrolls
                {
                    shell.Chat.Add(new ChatMessage(ChatRole.User, $"早上的问题 {i}"));
                    shell.Chat.Add(new ChatMessage(ChatRole.Assistant, "好的，记下了。\n还有别的吗？"));
                }

                source.NextReply = new AssistantReply(
                    string.Join("\n", Enumerable.Range(1, 60).Select(i => $"第 {i} 步：看讲义第 {i} 页。")),
                    ["（云端连不上，这次由本机模型 qwen2.5:3b 回答。）"]);
                shell.InputText = "整本书怎么复习";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Pump();
                var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().First(v => v.Name == "ChatScroll");
                var note = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "AnswerNote" && t.IsEffectivelyVisible);
                var block = window.GetVisualDescendants().OfType<SelectableTextBlock>()
                    .First(t => t.IsEffectivelyVisible && Shown(t).StartsWith("第 1 步", StringComparison.Ordinal));
                Check(block.Bounds.Height > scroll.Viewport.Height,
                    $"the fixture is not taller than the panel ({block.Bounds.Height:0} <= {scroll.Viewport.Height:0})");
                var noteTop = note.TranslatePoint(new Point(0, 0), scroll)!.Value.Y;
                Check(noteTop >= -1 && noteTop < scroll.Viewport.Height,
                    $"the start of the answer is out of view (its note is at {noteTop:0} in a {scroll.Viewport.Height:0} panel)");

                // a short answer after it is followed to the end, as before
                source.NextReply = new AssistantReply("好的。", []);
                shell.InputText = "谢谢";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Pump();
                var end = scroll.Extent.Height - scroll.Viewport.Height;
                Check(Math.Abs(scroll.Offset.Y - end) < 1.5, $"a short answer was not followed to the end ({scroll.Offset.Y:0} of {end:0})");
            }
            finally
            {
                window.Close();
            }
        });

        Test("empty_enter_does_nothing", (vm, w) =>
        {
            var before = vm.Today.Items.Count;
            var input = InputBox(w);
            input.Focus();
            input.Text = "   ";
            Pump();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(vm.Today.Items.Count == before, "blank submit added a reminder");
        });

        // ---- semantic model: today lives at the top, the first card is a calendar ----
        Test("calendar_card_is_not_today", (vm, _) =>
        {
            var calendar = vm.Cards[0];
            Check(calendar.Kind == CardKind.Calendar, "first card must be the calendar card");
            Check(calendar.Items.All(item => item.HasWhen),
                "the calendar card holds plan entries with a date/time line, not today's reminders");
            Check(calendar.CanAdd, "the calendar card's + opens the calendar on today for a new entry");
            Check(vm.Today.Items.Count > 0, "today's reminders must live in the top line");
        });

        Test("pending_card_has_no_add_button", (vm, _) =>
        {
            Check(!vm.Cards[1].ShowAdd, "the sketch has no + on the pending card");
            Check(vm.Cards[2].ShowAdd && vm.Cards[2].CanAdd, "the note card keeps its +");
        });

        // ---- calendar: the user's own entries (B1–B3) ----
        Test("calendar_add_edit_delete_roundtrip", (_, _) =>
        {
            var shell = new ShellViewModel(new DemoShellDataSource());
            Pump();
            var cal = shell.Calendar;
            var day = DateTime.Today.AddDays(2);

            shell.Cards[0].AddCommand.Execute(null);
            Check(cal.IsOpen && cal.SelectedDate == DateTime.Today, "the card's + did not open the calendar on today");

            cal.OpenForAdd(day);
            cal.FormTitle = "Group meeting";
            cal.FormStart = "9:30";
            cal.FormEnd = "10:45";
            cal.SaveCommand.Execute(null);
            Pump();
            Check(!cal.ShowErrorMessage, $"a valid entry was refused: {cal.Message}");
            Check(cal.DayEntries.Count == 1 && cal.DayEntries[0].TimeText == "09:30–10:45",
                "the entry is not listed with normalised times");
            var cell = cal.Weeks.SelectMany(w => w.Days).First(d => d.Date.Date == day.Date);
            Check(cell.EntryCount == 1 && cell.HasEntries, "the day cell does not count the entry");
            Check(shell.Cards[0].Items.Any(i => i.Title == "Group meeting"), "the home card did not pick up the entry");

            cal.DayEntries[0].EditCommand.Execute(null);
            Check(cal.IsEditing && cal.FormTitle == "Group meeting", "edit did not load the entry into the form");
            cal.FormTitle = "Group meeting (room 2)";
            cal.SaveCommand.Execute(null);
            Pump();
            Check(cal.DayEntries.Count == 1 && cal.DayEntries[0].Title == "Group meeting (room 2)",
                "saving an edit did not replace the entry");
            Check(!cal.IsEditing, "the form stayed in edit mode after saving");

            var row = cal.DayEntries[0];
            row.DeleteCommand.Execute(null);
            Check(cal.DayEntries.Count == 1 && row.DeleteArmed, "the first delete press must only arm");
            row.DeleteCommand.Execute(null);
            Pump();
            Check(cal.DayEntries.Count == 0, "the second press did not delete");
            Check(shell.Cards[0].Items.All(i => !i.Title.StartsWith("Group meeting")),
                "the home card still shows the deleted entry");
        });

        Test("calendar_form_refuses_bad_input", (_, _) =>
        {
            var shell = new ShellViewModel(new DemoShellDataSource());
            Pump();
            var cal = shell.Calendar;
            cal.OpenForAdd(DateTime.Today);
            var before = cal.DayEntries.Count;

            cal.FormTitle = "   ";
            cal.SaveCommand.Execute(null);
            Check(cal.ShowErrorMessage, "an empty title was accepted");

            cal.FormTitle = "x";
            cal.FormStart = "25:00";
            cal.SaveCommand.Execute(null);
            Check(cal.ShowErrorMessage, "an impossible time was accepted");

            cal.FormStart = "10:00";
            cal.FormEnd = "09:00";
            cal.SaveCommand.Execute(null);
            Check(cal.ShowErrorMessage, "an end before the start was accepted");

            Check(cal.DayEntries.Count == before, "a refused form still wrote an entry");
        });

        Test("calendar_without_editing_support_says_so", (_, _) =>
        {
            var shell = new ShellViewModel(new RecordingSource());
            Pump();
            var cal = shell.Calendar;
            cal.OpenForAdd(DateTime.Today);
            cal.FormTitle = "x";
            cal.SaveCommand.Execute(null);
            Check(cal.ShowErrorMessage && cal.Message == Localizer.Get("Calendar.Error.Unsupported"),
                "a source without calendar editing must refuse with a message, not silently");
        });

        Test("today_list_toggles", (vm, w) =>
        {
            Check(!vm.Today.IsListOpen, "list starts closed");
            Check(vm.Today.ListChevron == "\uE70D", "closed chevron points down");
            vm.Today.ToggleListCommand.Execute(null);
            Pump();
            Check(vm.Today.IsListOpen, "list did not open");
            Check(vm.Today.ListChevron == "\uE70E", "open chevron points up");
            Check(vm.IsBackdropVisible, "the list needs a click-outside catcher");
            var backdrop = w.GetVisualDescendants().OfType<Border>()
                .First(b => b.Name == "OverlayBackdrop");
            Check(backdrop.IsVisible, "the click-outside catcher did not become visible");
            vm.CloseOverlays();
            Pump();
            Check(!vm.Today.IsListOpen, "close did not close the list");
        });

        // ---- cards ----
        Test("reminder_drawer_virtualises_and_caps_its_height", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "today-list-long");
            Pump();

            var drawer = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ReminderDrawer");
            var list = w.GetVisualDescendants().OfType<ListBox>().First(l => l.Name == "ReminderList");

            Check(Math.Abs(drawer.MaxHeight - 274) < 0.1, $"drawer cap should be 274, got {drawer.MaxHeight}");
            Check(drawer.Bounds.Height <= 274.5, $"drawer taller than its cap: {drawer.Bounds.Height}");
            Check(list.ItemsPanelRoot is VirtualizingStackPanel, "the reminder list must virtualise");
            // the list is the sample's own list now (design 12, R10): the twelve tasks and what else is due
            Check(vm.Today.Items.Count >= 12, "the long fixture should have at least 12 rows");
            // Virtualised: the panel must be the virtualising one (how many rows are
            // realised depends on when the scroll host measures, so that is not asserted).
            var realised = list.GetVisualDescendants().OfType<ListBoxItem>().Count();
            Check(realised > 0, "no reminder rows were realised at all");
        });

        Test("clicking_outside_the_drawer_closes_it", (vm, w) =>
        {
            vm.Today.ToggleListCommand.Execute(null);
            Pump();
            Check(vm.Today.IsListOpen, "drawer did not open");

            // a click on the card area lands on the backdrop and closes the drawer
            w.MouseDown(new Point(300, 560), MouseButton.Left);
            w.MouseUp(new Point(300, 560), MouseButton.Left);
            Pump();
            Check(!vm.Today.IsListOpen, "clicking outside the drawer did not close it");
        });

        Test("notes_scroll_inside_their_card", (vm, w) =>
        {
            // cards do not collapse, and the paging arrows are gone: a long list scrolls
            Check(typeof(CardViewModel).GetProperty("IsCollapsed") is null, "cards can still collapse");

            var card = vm.Cards[2];
            for (var i = 0; i < 14; i++) WriteNewNote(vm, $"note {i + 1}");
            Check(card.Items.Count == 15, $"{card.Items.Count} notes after writing 14 more");
            Pump();
            for (var i = 0; i < 8; i++)
            {
                Dispatcher.UIThread.RunJobs();
                System.Threading.Thread.Sleep(16);
            }

            var scroll = w.GetVisualDescendants().OfType<ScrollViewer>()
                .First(sv => sv.Name == "NotesScroll");
            Check(scroll.Extent.Height > scroll.Viewport.Height,
                $"the fixture did not overflow ({scroll.Extent.Height} <= {scroll.Viewport.Height})");

            // however many notes there are, the card must stay clear of the ask pill
            var pill = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AskPill");
            var scrollBottom = scroll.TranslatePoint(new Point(0, scroll.Bounds.Height), w)!.Value.Y;
            var pillTop = pill.TranslatePoint(new Point(0, 0), w)!.Value.Y;
            Check(scrollBottom < pillTop, $"the notes ({scrollBottom:F0}) run under the ask pill ({pillTop:F0})");
        });

        // ---- today page (visual unification): week strip, summary, inline decisions, assistant ----
        Test("week_strip_shows_seven_days_from_today", (vm, w) =>
        {
            Check(vm.Strip.Count == 7, $"the strip should hold 7 days, got {vm.Strip.Count}");
            Check(vm.Strip[0].IsToday && vm.Strip.Skip(1).All(d => !d.IsToday), "only the first column is today");
            for (var i = 0; i < 7; i++)
            {
                Check(vm.Strip[i].Date == DateTime.Today.AddDays(i), $"column {i} is not today+{i}");
            }

            // the demo data: today 1, tomorrow 2, a free day, and one day with more than fits
            Check(vm.Strip[0].EntryCount == 1 && vm.Strip[1].Count == 2 && vm.Strip[2].Count == 0, // entries only: today also has a deadline (design 12, R4)
                
                "the strip does not show the demo entries on their days");
            var busy = vm.Strip[5];
            Check(busy.Count == 3 && busy.Entries.Count == StripDay.MaxShown && busy.HasMore && busy.MoreText == string.Format(Localizer.Get("Today.Strip.More"), 1),
                "a day with more entries than fit must show the first ones and how many more there are");

            var columns = w.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("dayColumn")).ToList();
            Check(columns.Count == 7, $"expected 7 day columns on screen, got {columns.Count}");
            Check(columns.All(c => c.Bounds.Height >= 36 && c.Bounds.Width >= 36), "a day column is too small to click");
            Check(columns.Count(c => c.Classes.Contains("today")) == 1, "exactly one column is marked as today");
        });

        Test("week_strip_and_summary_follow_the_calendar", (vm, _) =>
        {
            var summaryBefore = vm.TodaySummary;
            var cal = vm.Calendar;

            cal.OpenForAdd(DateTime.Today.AddDays(2));
            cal.FormTitle = "Lab report";
            cal.FormStart = "8:00";
            cal.FormEnd = "9:00";
            cal.SaveCommand.Execute(null);
            Pump();
            Check(vm.Strip[2].Count == 1 && vm.Strip[2].Entries[0].Title == "Lab report",
                "an entry added in the calendar did not reach the strip");
            Check(vm.TodaySummary == summaryBefore, "an entry on another day changed today's summary");

            cal.OpenForAdd(DateTime.Today);
            cal.FormTitle = "Quiz";
            cal.FormStart = "20:00";
            cal.FormEnd = "21:00";
            cal.SaveCommand.Execute(null);
            Pump();
            Check(vm.Strip[0].EntryCount == 2, "today's column did not count the new entry");
            Check(vm.TodaySummary != summaryBefore, "today's summary did not follow the new entry");
        });

        Test("strip_add_button_opens_the_form_on_today", (vm, w) =>
        {
            var add = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "StripAdd");
            add.Command!.Execute(add.CommandParameter);
            Pump();
            Check(vm.IsCalendarPage && vm.Calendar.SelectedDate == DateTime.Today,
                "the strip's add button did not open the calendar on today");
        });

        Test("pending_is_decided_on_the_today_page", (vm, w) =>
        {
            var pending = vm.Cards[1];
            Check(vm.PendingPreview.Count == Math.Min(pending.Items.Count, ShellViewModel.PendingPreviewCount),
                "the today page shows the wrong number of pending items");
            Check(!vm.PendingIsEmpty, "the demo starts with pending items");

            var list = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "PendingPreviewList");
            // the narrow layout (assistant open, design 08 U5) is in the template too, hidden: count what is shown
            var buttons = list.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
            Check(buttons.Count == vm.PendingPreview.Sum(e => e.CanRevise ? 3 : 2), "every pending row needs confirm and ignore, and edit when it can be edited");
            Check(buttons.All(b => b.Bounds.Height >= 36), "an inline decision button is under 36 high");

            // confirm, pressed on the row itself: the item leaves pending and lands in the calendar card
            var first = vm.PendingPreview[0].Head;
            var countBefore = pending.Items.Count;
            buttons[0].Command!.Execute(buttons[0].CommandParameter);
            Pump();
            PumpConfirmation(vm);
            Check(pending.Items.Count == countBefore - 1 && !pending.Items.Contains(first),
                "confirm did not take the item out of pending");
            Check(vm.Cards[0].Items.Any(i => i.Title == (first.Heading ?? first.Title)), "the confirmed item did not reach the calendar card");
            Check(vm.PendingPreview.All(e => e.Head != first), "the today page still lists the confirmed item");
            Check(vm.PendingCount == countBefore - 1, "the count next to the title did not follow");

            // ignore cannot be undone, so it still asks once
            var second = vm.PendingPreview[0].Head;
            vm.IgnoreIncomingCommand.Execute(vm.PendingPreview[0]);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.IgnoreConfirm, "ignore must ask before it removes");
            Check(pending.Items.Contains(second), "ignore removed the item before the user agreed");
        });

        Test("assistant_stays_closed_until_asked", (vm, w) =>
        {
            var pill = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AskPill");
            Border Panel() => w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AssistantPanel");

            Check(!vm.AssistantOpen && pill.IsVisible, "the app must start with the assistant closed and the ask pill shown");
            Check(!Panel().IsVisible, "the assistant panel is visible while closed");
            Check(Math.Abs(pill.Bounds.Width - 560) < 0.5 && Math.Abs(pill.Bounds.Height - 48) < 0.5,
                $"the ask pill should be 560x48, got {pill.Bounds.Width}x{pill.Bounds.Height}");

            var input = InputBox(w);
            input.Focus();
            input.Text = "what is due this week";
            Pump();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(vm.AssistantOpen, "asking did not open the assistant panel");
            Check(Panel().IsVisible && Math.Abs(Panel().Bounds.Width - 360) < 0.5, "the open panel should be 360 wide");
            Check(!pill.IsVisible, "the ask pill must make way for the panel's own input");
            Check(vm.Chat.Any(m => m.IsUser && m.Text == "what is due this week"), "the question is not in the conversation");

            vm.ToggleAssistantCommand.Execute(null);
            Pump();
            Check(!vm.AssistantOpen && pill.IsVisible, "collapse did not bring the ask pill back");
            Check(vm.Chat.Count > 0, "collapsing must not clear the conversation");
        });

        Test("assistant_suggestions_ask_for_the_user", (vm, _) =>
        {
            Check(vm.Suggestions.Count == 3 && vm.Suggestions.All(s => s.Length > 0), "three suggestions are offered");
            var text = vm.Suggestions[0];
            vm.AskSuggestionCommand.Execute(text);
            Pump();
            Check(vm.AssistantOpen, "a suggestion did not open the assistant");
            Check(vm.Chat.Any(m => m.IsUser && m.Text == text), "the suggestion was not asked");
        });

        Test("reminders_button_counts_and_opens_the_list", (vm, w) =>
        {
            var pill = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReminderPill");
            Check(vm.RemindersText.Contains(vm.Today.Items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                "the reminders button does not show the count");
            Check(pill.Bounds.Height >= 36, "the reminders button is under 36 high");
            // the list is the data's list (design 12, R10): a made-up task due today adds a row, and the count follows
            var before = vm.Today.Items.Count;
            vm.Tasks.NewTitle = "one more";
            vm.Tasks.NewDue = DateTime.Today;
            vm.Tasks.AddCommand.Execute(null);
            Pump();
            Check(vm.Today.Items.Count == before + 1
                  && vm.RemindersText.Contains(vm.Today.Items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                "the count did not follow the list");
            pill.Command!.Execute(pill.CommandParameter);
            Pump();
            Check(vm.Today.IsListOpen, "the reminders button did not open the list");
        });

        Test("added_notes_keep_their_words_when_the_language_changes", (vm, _) =>
        {
            var card = vm.Cards[2];
            WriteNewNote(vm, "Bring the lab coat");
            Check(card.Items.Count == 2 && card.Items[^1].Title == "Bring the lab coat", $"after writing one: {string.Join(" | ", card.Items.Select(i => i.Title))}");

            vm.ToggleLanguageCommand.Execute(null);
            Pump();
            Check(card.Items.Count == 2, $"row count changed on language switch: {card.Items.Count}");
            Check(card.Items[^1].Title == "Bring the lab coat", "what the student wrote must not be retranslated");
        });

        // ---- regression A: settings selection ----
        Test("language_switch_keeps_settings_selection", (vm, _) =>
        {
            vm.ToggleSettingsCommand.Execute(null);
            Pump();
            vm.Settings.Selected = vm.Settings.Sections.First(section => section.Key == "Section.EmailRetrieval");
            Pump();
            Check(vm.Settings.SelectedTitle == Localizer.Get("Section.EmailRetrieval"),
                "precondition: selection not applied");

            vm.ToggleLanguageCommand.Execute(null);
            Pump();
            Check(vm.Settings.Selected?.Key == "Section.EmailRetrieval", "selection was reset by the language switch");
            Check(vm.Settings.SelectedTitle == Localizer.Get("Section.EmailRetrieval"), "selection title went stale");
            Check(vm.Settings.SelectedTitle == "邮件读取", $"unexpected title: {vm.Settings.SelectedTitle}"); // renamed by design 11, 5.6
        });

        // ---- regression C: user rows ----
        Test("language_switch_keeps_user_rows", (vm, w) =>
        {
            // a conversation line must survive the switch (the reminder list is the data's, read again: design 12)
            var input = InputBox(w);
            input.Focus();
            input.Text = "kept question";
            Pump();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            var before = vm.Today.Items.Count;
            var chatBefore = vm.Chat.Count;

            vm.ToggleLanguageCommand.Execute(null);
            Pump();
            Check(vm.Today.Items.Count == before, $"rows lost: {before} -> {vm.Today.Items.Count}");
            Check(vm.Chat.Count == chatBefore && vm.Chat.Any(m => m.Text == "kept question"),
                "the conversation was lost on a language switch");
        });

        // ---- DynamicResource plumbing ----
        Test("dynamic_resource_text_updates_on_language_switch", (vm, w) =>
        {
            // v2: the "Home" link is gone; the Help label in the navigation is a DynamicResource
            var helpLabel = w.GetVisualDescendants().OfType<TextBlock>()
                .First(t => t.Classes.Contains("navLabel") && t.Text == "Help");
            Check(helpLabel.Text == "Help", $"expected Help, got {helpLabel.Text}");

            vm.ToggleLanguageCommand.Execute(null);
            Pump();
            Check(helpLabel.Text == "帮助", $"dynamic resource did not refresh: {helpLabel.Text}");
            Check(vm.NavLearning[0].Label == "今天", $"navigation labels did not refresh: {vm.NavLearning[0].Label}");
            Check(vm.Cards[1].Title == Localizer.Get("Card.Pending"), $"card title did not refresh: {vm.Cards[1].Title}");
            Check(vm.Cards[1].Title == "待确认", $"unexpected pending title: {vm.Cards[1].Title}");
        });

        // ---- language picker: the button always shows the language the UI is in ----
        Test("language_picker_shows_current_language", (vm, w) =>
        {
            var picker = w.GetVisualDescendants().OfType<LanguagePicker>().First();
            var label = picker.GetVisualDescendants().OfType<TextBlock>()
                .FirstOrDefault(t => t.Text is "EN" or "中");
            Check(label is not null, "picker label not found");
            Check(label!.Text == "EN", $"expected EN, got {label.Text}");

            vm.SetLanguageCommand.Execute("zh");
            Pump();
            Check(label.Text == "中", $"picker did not follow the UI language: {label.Text}");
            Check(vm.CurrentLanguageCode == "中", $"view-model code stale: {vm.CurrentLanguageCode}");
        });

        Test("language_menu_lists_every_language_and_switches", (vm, w) =>
        {
            vm.ToggleLanguageMenuCommand.Execute(null);
            Pump();
            Check(vm.IsLanguageMenuOpen, "menu did not open");

            var picker = w.GetVisualDescendants().OfType<LanguagePicker>().First();
            var items = picker.GetLogicalDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("menuItem")).ToList();
            Check(items.Count == 3, $"expected 3 language menu items, got {items.Count}");

            var options = items.Select(b => b.DataContext).OfType<LanguageOption>().ToList();
            Check(options.Count == 3, "menu items are not bound to language options");
            Check(options[0].Code == "en" && options[1].Code == "zh" && options[2].Code == "ms", "menu order is wrong");
            Check(options[0].IsActive && !options[1].IsActive, "the active marker is wrong for English");

            options[1].SelectCommand.Execute(null);
            Pump();
            Check(Localizer.Current == Localizer.Chinese, "menu item did not switch the language");
            Check(!vm.IsLanguageMenuOpen, "menu stayed open after a pick");
            Check(vm.Languages.First(o => o.Code == "zh").IsActive, "active marker did not refresh");
        });

        Test("window_title_follows_language", (vm, w) =>
        {
            Check(w.Title == Localizer.Get("Window.Main.Title"), $"title not applied on open: {w.Title}");
            vm.SetLanguageCommand.Execute("zh");
            Pump();
            Check(w.Title == "CogniCustos 学习助手", $"title did not follow the language: {w.Title}"); // design 25: no "UI 沙箱" in the title
        });

        // ---- every resource key bound in XAML must exist, and exist in both catalogs ----
        Test("xaml_binds_only_existing_resource_keys", (_, _) =>
        {
            var en = ReadLanguageFile("en");
            var tokens = ReadResourceKeys("src/CogniCustos.Ui/Styles/Tokens.axaml").Concat(ReadResourceKeys("src/CogniCustos.Ui/Styles/Themes/Light.axaml")).ToHashSet();
            var root = Path.GetDirectoryName(FindSourceFile("src/CogniCustos.Ui/Styles/Tokens.axaml"))!;
            var uiRoot = Path.GetFullPath(Path.Combine(root, ".."));

            var used = new HashSet<string>();
            foreach (var file in Directory.EnumerateFiles(uiRoot, "*.axaml", SearchOption.AllDirectories))
            {
                foreach (Match match in Regex.Matches(File.ReadAllText(file), @"\{DynamicResource\s+([A-Za-z0-9_.]+)\s*\}"))
                {
                    used.Add(match.Groups[1].Value);
                }
            }

            Check(used.Count > 20, $"suspiciously few DynamicResource keys found: {used.Count}");
            foreach (var key in used)
            {
                var inTokens = tokens.Contains(key);
                var inEn = en.ContainsKey(key);
                Check(inTokens || inEn, $"'{key}' is bound in XAML but defined nowhere");
                if (inEn) Check(Localizer.HasKey(key), $"'{key}' is bound but missing in the current catalog");
            }
        });

        // ---- regression B: escape without inner focus ----
        Test("escape_closes_drawer_without_inner_focus", (vm, w) =>
        {
            vm.ToggleDrawerCommand.Execute(null);
            Pump();
            Check(vm.IsMenuActive, "drawer did not open");

            w.Focus();
            Pump();
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!vm.IsMenuActive, "escape did nothing when nothing was focused");
        });

        Test("escape_closes_settings_with_inner_focus", (vm, w) =>
        {
            vm.ToggleSettingsCommand.Execute(null);
            Pump();
            InputBox(w).Focus();
            Pump();
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!vm.SettingsOpen, "escape did not close the settings page");
        });

        // ---- panel rules ----
        Test("drawer_and_settings_are_mutually_exclusive", (vm, _) =>
        {
            vm.ToggleDrawerCommand.Execute(null);
            Pump();
            vm.ToggleSettingsCommand.Execute(null);
            Pump();
            Check(!vm.MenuOpen && vm.SettingsOpen, "settings did not replace the drawer");
            Check(!vm.IsScrimVisible, "the scrim must be hidden when settings is open");
        });

        Test("drawer_stack_dims_home", (vm, _) =>
        {
            Check(Math.Abs(vm.HomeBlurRadius) < 0.01, "home must be sharp with nothing open");
            vm.ToggleDrawerCommand.Execute(null);
            Pump();
            Check(vm.IsScrimVisible, "the scrim did not appear");
            Check(vm.HomeDimOpacity > 0, "home was not dimmed");
            Check(Math.Abs(vm.HomeBlurRadius - ShellViewModel.BlurWhenDrawerOpen) < 0.01,
                "the rendered blur must follow the configured value");
            Check(!vm.IsBackdropVisible, "the reminder backdrop must not double up");
        });

        // ---- re-layout v2 (A8): the drawer and its rail button are gone; navigation replaces them ----
        Test("nav_switches_pages_and_marks_one_active_item", (vm, w) =>
        {
            Check(vm.IsTodayPage, "the app must start on today");
            var all = vm.NavLearning.Concat(vm.NavAi).ToList();
            Check(all.Count(i => i.IsActive) == 1 && all.Single(i => i.IsActive).Page == NavPage.Today,
                "exactly one item, today, must be active at start");

            foreach (var page in new[] { NavPage.Calendar, NavPage.Study, NavPage.Inbox, NavPage.Today })
            {
                var item = all.Single(i => i.Page == page);
                item.Command.Execute(null);
                Pump();
                Check(vm.CurrentPage == page, $"clicking {page} did not switch the page");
                Check(all.Count(i => i.IsActive) == 1 && item.IsActive, $"{page}: exactly one item must be active");
            }

            // the keyboard shortcut path (Ctrl+1..4) uses the page name
            vm.NavigateCommand.Execute("Inbox");
            Pump();
            Check(vm.IsInboxPage, "NavigateCommand with a page name did not switch the page");

            // settings is an overlay; choosing a page closes it
            vm.ToggleSettingsCommand.Execute(null);
            Pump();
            Check(vm.SettingsOpen, "the settings button did not open settings");
            vm.Navigate(NavPage.Today);
            Pump();
            Check(!vm.SettingsOpen && vm.IsTodayPage, "choosing a page must close settings");

            // every navigation button carries a name a screen reader can read
            var navButtons = w.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("nav")).ToList();
            Check(navButtons.Count >= 6, $"expected 4 page buttons plus help and settings, got {navButtons.Count}");
            Check(navButtons.All(b => !string.IsNullOrWhiteSpace(Avalonia.Automation.AutomationProperties.GetName(b))),
                "a navigation button has no accessible name");
        });

        Test("inbox_badge_follows_the_pending_items", (vm, _) =>
        {
            var inbox = vm.NavAi.Single(i => i.Page == NavPage.Inbox);
            var count = vm.Cards[1].Items.Count;
            Check(count > 0, "the demo source should start with pending items");
            Check(inbox.Badge == count && inbox.HasBadge, $"badge {inbox.Badge} does not match {count} pending items");

            vm.Cards[1].Remove(vm.Cards[1].Items[0]);
            Pump();
            Check(inbox.Badge == count - 1, $"badge did not follow a resolved item: {inbox.Badge}");

            inbox.Command.Execute(null);
            Pump();
            Check(vm.IsInboxPage, "the inbox item did not open the inbox page");
        });

        // ---- settings: the Model Configuration form ----
        Test("model_section_shows_the_form_instead_of_the_placeholder", (vm, _) =>
        {
            vm.Settings.Selected = vm.Settings.Sections.First(section => section.Key == "Section.Model");
            Pump();
            Check(vm.Settings.ShowModelConfiguration, "the model form is not shown");
            Check(!vm.Settings.ShowPlaceholder, "the placeholder still shows over the form");
            Check(!vm.Settings.ShowPreviewGallery, "the appearance gallery shows on the model section");

            vm.Settings.Selected = vm.Settings.Sections.First(section => section.Key == "Section.Privacy");
            Pump();
            Check(!vm.Settings.ShowModelConfiguration, "the model form leaked into the privacy section");
            Check(vm.Settings.ShowPrivacy && !vm.Settings.ShowPlaceholder, "the privacy section does not show its content");
        });

        // ---- plan A1: no entry that does nothing when pressed ----
        Test("settings_lists_only_sections_that_do_something", (vm, _) =>
        {
            var listed = vm.Settings.Sections.Select(section => section.Key).ToList();
            Check(listed.SequenceEqual(new[] { "Section.General", "Section.Appearance", "Section.Model", "Section.Reader", "Section.EmailRetrieval", "Section.WebsiteBrowsing", "Section.Portal", "Section.Hotkeys", "Section.Privacy", "Section.Storage", "Section.Software", "Section.Notifications", "Section.Offline" }),
                $"unexpected sections: {string.Join(", ", listed)}");
            Check(vm.Settings.Selected?.Key == "Section.Model", "settings must open on a section with content");
            foreach (var section in vm.Settings.Sections)
            {
                vm.Settings.Selected = section;
                Pump();
                Check(!vm.Settings.ShowPlaceholder, $"{section.Key} only shows the 'not implemented' placeholder");
            }

            // the real app (not the demo data) does not get the developer gallery: its buttons put made-up states on screen
            var real = new ShellViewModel(new RecordingSource());
            real.Settings.Selected = real.Settings.Sections.First(section => section.Key == "Section.Appearance"); // design 49, 5-1: the colours are for everyone
            Check(real.Settings.ShowAppearance && !real.Settings.ShowPreviewGallery, "the developer gallery shows outside the demo");
            real = new ShellViewModel(new RecordingSource());
            Check(real.Settings.Selected?.Key == "Section.Model", "the real app's settings do not open on the model section");
        });

        Test("settings_gallery_has_no_buttons_for_removed_screens", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "appearance");
            Pump();
            var buttons = w.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("preview")).ToList();
            var states = buttons.Select(b => b.CommandParameter as string).ToList();
            Check(!states.Contains("drawer") && !states.Contains("expanded"), "the gallery still opens the removed drawer");
            Check(buttons.Count == 6, $"expected 6 gallery buttons, got {buttons.Count}");
        });

        Test("privacy_section_shows_the_outbound_record_in_words", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "settings");
            vm.Settings.Selected = vm.Settings.Sections.First(section => section.Key == "Section.Privacy");
            Pump();
            var records = vm.Settings.Privacy.Records;
            Check(records.Count == 5 && vm.Settings.Privacy.HasRecords, $"expected the 5 demo records, got {records.Count}");
            Check(records.Select(r => r.Row.At).SequenceEqual(records.Select(r => r.Row.At).OrderByDescending(t => t)),
                "the record must be newest first");
            var redacted = records.Single(r => r.Row.Decision == "sent-redacted");
            Check(redacted.Decision == Localizer.Get("Privacy.Decision.sent-redacted") && redacted.WasSentAfterCheck && !redacted.WasRefused,
                "a redacted send is not described as such");
            Check(redacted.Where == "api.example-cloud.com" && redacted.Detail.Contains("******32"), "the record must show where it went and what was found");
            Check(redacted.Detail.Contains(Localizer.Get("Privacy.Kind.student_id") + " ******32") && !redacted.Detail.Contains("student_id"),
                $"the kind of finding must be in words, not the internal name: {redacted.Detail}");
            var failed = records.Single(r => r.Row.Decision == "send-failed");
            Check(failed.Detail == string.Format(Localizer.Get("Privacy.Log.Failed"), string.Format(Localizer.Get("Privacy.Log.Clean"), 291),
                    Localizer.Get("Privacy.Attempt.sent"), "connection refused"),
                $"a failed send must say what was attempted and the error, not list them as findings: {failed.Detail}");
            Check(Localizer.Get("Privacy.Log.Sep") == "; ", "the English separator lost its space");
            var several = new OutboundLogItem(new OutboundLogRow(DateTime.Now, "refused-by-user", "stub://check", 10,
                ["student_id: ******32", "email: ***du", "a reason in another form"]));
            Check(several.Detail == string.Format(Localizer.Get("Privacy.Log.Found"), 10, "Student ID ******32; Email ***du; a reason in another form"),
                $"several findings are not listed in words: {several.Detail}");
            Check(records.Single(r => r.Row.Decision == "refused-by-user").WasRefused, "a refusal is not marked as such");
            Check(records.Single(r => r.Row.Decision == "send-failed").Failed, "a failed send is not marked as such");
            Check(records.Single(r => r.Row.Decision == "sent").Detail == string.Format(Localizer.Get("Privacy.Log.Clean"), 538),
                "a clean send must say nothing was found");
            Check(new OutboundLogItem(new OutboundLogRow(DateTime.Now, "something-new", "x", 1, [])).Decision == "something-new",
                "an unknown decision must show as it is");

            var section = w.GetVisualDescendants().OfType<ScrollViewer>().First(v => v.Name == "PrivacySection");
            Check(section.IsEffectivelyVisible, "the privacy section is not on screen");
            var chips = section.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("decisionChip")).ToList();
            Check(chips.Count == 5 && chips.Count(c => c.Classes.Contains("refused")) == 2, "the decisions are not shown as chips");
            var hosts = section.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("logWhere")).ToList();
            var lefts = hosts.Select(t => t.TranslatePoint(new Point(0, 0), section)?.X ?? -1).ToList();
            Check(hosts.Count == 5 && lefts.Max() - lefts.Min() < 0.5, $"the host column does not line up: {string.Join(", ", lefts)}");

            var empty = new ShellViewModel(new RecordingSource());
            empty.Settings.Selected = empty.Settings.Sections.First(s => s.Key == "Section.Privacy");
            Check(empty.Settings.Privacy.IsEmpty, "a source without records must show the empty line");
        });

        Test("privacy_records_follow_the_language_switch", (vm, _) =>
        {
            ShellScenarios.Apply(vm, "settings");
            vm.Settings.Selected = vm.Settings.Sections.First(section => section.Key == "Section.Privacy");
            Pump();
            var before = vm.Settings.Privacy.Records.Single(r => r.Row.Decision == "sent-redacted").Decision;
            vm.ToggleLanguageCommand.Execute(null);
            Pump();
            var after = vm.Settings.Privacy.Records.Single(r => r.Row.Decision == "sent-redacted");
            Check(after.Decision == Localizer.Get("Privacy.Decision.sent-redacted") && after.Decision != before,
                $"the record stayed in the old language: {after.Decision}");
            Check(after.Detail.Contains(Localizer.Get("Privacy.Kind.student_id")) && after.Detail.Contains("******32"),
                $"the finding stayed in the old language: {after.Detail}");
        });

        // ---- plan A1: every button on every screen does something ----
        Test("every_visible_button_does_something", (vm, w) =>
        {
            // Buttons wired in code-behind (file pickers, export) are named in the XAML; every other one needs a command.
            var views = Path.GetDirectoryName(FindSourceFile("src/CogniCustos.Ui/Views/ShellView.axaml"))!;
            var files = Directory.GetFiles(views, "*.axaml").Append(FindSourceFile("src/CogniCustos.Ui/ShellWindow.axaml"));
            var clickNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in files)
            {
                foreach (var element in XDocument.Load(file).Descendants().Where(e => e.Attribute("Click") is not null))
                {
                    var name = element.Attribute("Name")?.Value ?? element.Attribute(XName.Get("Name", XamlNs))?.Value;
                    Check(name is not null, $"{Path.GetFileName(file)}: a button with a Click handler has no Name, so this test cannot recognise it");
                    clickNames.Add(name!);
                }
            }

            var steps = new (string State, Action Apply)[]
            {
                ("home", () => ShellScenarios.Apply(vm, "home")),
                ("assistant", () => ShellScenarios.Apply(vm, "assistant")),
                ("today-list", () => ShellScenarios.Apply(vm, "today-list")),
                ("language-menu", () => ShellScenarios.Apply(vm, "language-menu")),
                ("help", () => ShellScenarios.Apply(vm, "help")),
                ("calendar", () => ShellScenarios.Apply(vm, "calendar")),
                ("tasks", () => ShellScenarios.Apply(vm, "tasks")),
                ("tasks-edit", () =>
                {
                    ShellScenarios.Apply(vm, "tasks");
                    vm.Tasks.Groups[0].Rows[0].EditCommand.Execute(null);
                }),
                ("calendar-add", () => { ShellScenarios.Apply(vm, "calendar"); vm.Calendar.OpenForAdd(DateTime.Today); }),
                ("calendar-assistant", () => ShellScenarios.Apply(vm, "calendar-assistant")),
                ("inbox", () => ShellScenarios.Apply(vm, "inbox")),
                ("study", () => ShellScenarios.Apply(vm, "study")),
                ("review-open", () => ShellScenarios.Apply(vm, "review-open")),
                ("review-cover-zh", () => ShellScenarios.Apply(vm, "review-cover-zh")),
                ("sandbox", () => ShellScenarios.Apply(vm, "sandbox")),
                ("sandbox-edit-zh", () => ShellScenarios.Apply(vm, "sandbox-edit-zh")),
                ("appearance", () => ShellScenarios.Apply(vm, "appearance")),
                ("settings-model", () => ShellScenarios.Apply(vm, "settings-model")),
                ("advanced", () => ShellScenarios.Apply(vm, "advanced")),
                ("settings-ollama", () => ShellScenarios.Apply(vm, "settings-ollama")),
                ("settings-email", () => ShellScenarios.Apply(vm, "settings-email")),
                ("settings-web", () => ShellScenarios.Apply(vm, "settings-web")),
                ("settings-privacy-zh", () => ShellScenarios.Apply(vm, "settings-privacy-zh")),
                ("reader-quick", () => ShellScenarios.Apply(vm, "reader-quick")),
                ("reader-map-zh", () => ShellScenarios.Apply(vm, "reader-map-zh")),
                ("settings-reader-zh", () => ShellScenarios.Apply(vm, "settings-reader-zh")),
                ("settings-reader-edit-zh", () => ShellScenarios.Apply(vm, "settings-reader-edit-zh")),
                ("avatar-menu-zh", () => ShellScenarios.Apply(vm, "avatar-menu-zh")),
                ("reader-mapview-zh", () => ShellScenarios.Apply(vm, "reader-mapview-zh")),
                ("avatar-set-menu", () => ShellScenarios.Apply(vm, "avatar-set-menu")),
                ("dialog-incoming", () => ShellScenarios.Apply(vm, "dialog-incoming")),
                ("dialog-note", () => ShellScenarios.Apply(vm, "dialog-note")),
                ("dialog-compose", () => ShellScenarios.Apply(vm, "dialog-compose")),
                ("dialog-revise-zh", () => ShellScenarios.Apply(vm, "dialog-revise-zh")),
                ("reader-ask", () => ShellScenarios.Apply(vm, "reader-ask")),
                ("reader-review-zh", () => ShellScenarios.Apply(vm, "reader-review-zh")),
                ("reminder-zh", () => ShellScenarios.Apply(vm, "reminder-zh")),
                ("privacy-zh", () => ShellScenarios.Apply(vm, "privacy-zh")),
            };
            // the school portal's screens (plan section 十.3), in Chinese
            steps = steps.Concat(ShellScenarios.PortalStates.Select(s => (s + "-zh", (Action)(() => ShellScenarios.Apply(vm, s + "-zh")))))
                .ToArray();

            var looked = 0;
            var dead = new List<string>();
            foreach (var (state, apply) in steps)
            {
                apply();
                Pump();
                // an open popup (the language menu) has its own visual root
                var roots = new List<Visual> { w };
                roots.AddRange(w.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Popup>()
                    .Where(p => p.IsOpen && p.Child is not null).Select(p => (Visual)p.Child!));
                foreach (var button in roots.SelectMany(r => r.GetVisualDescendants()).OfType<Button>().Distinct())
                {
                    if (!button.IsEffectivelyVisible || !button.IsEffectivelyEnabled) continue;
                    if (button.TemplatedParent is not null) continue; // parts of a control's own template: scroll bars, pickers
                    looked++;
                    if (button.Command is not null || button.Flyout is not null) continue;
                    // a check box acts through the value its IsChecked is bound to
                    if (button is Avalonia.Controls.Primitives.ToggleButton toggle
                        && Avalonia.Data.BindingOperations.GetBindingExpressionBase(toggle, Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty) is not null) continue;
                    if (button.Name is { } name && clickNames.Contains(name)) continue;
                    var label = button.Name ?? (button.Content as string) ?? (ToolTip.GetTip(button) as string) ?? string.Join(".", button.Classes);
                    dead.Add($"{state}: {label}");
                }
            }

            Console.WriteLine($"      looked at {looked} buttons on {steps.Length} screens; {clickNames.Count} are wired in code-behind");
            Check(looked > 100, $"only {looked} buttons were looked at; the walk did not reach the screens");
            Check(dead.Count == 0, "buttons that do nothing: " + string.Join(" | ", dead.Distinct()));
        });

        // ---- restyle: the old dialog uses the same card, type and buttons as the pages ----
        Test("incoming_details_dialog_shows_the_rows_tag_time_place_and_source", (vm, w) =>
        {
            var row = vm.Inbox.First(entry => entry.HasTag && entry.HasPlace);
            row.Command!.Execute(row.Head);
            Pump();
            Check(vm.Dialog.Kind == DialogKind.IncomingDecision && vm.Dialog.HasEntry, "the details dialog has no item");
            Check(vm.Dialog.Entry!.Title == row.Title && vm.Dialog.Entry.Place == row.Place && vm.Dialog.Entry.Tag == row.Tag,
                "the dialog does not show the row's own tag, title and place");
            Check(!vm.Dialog.ShowBody, "the one-line summary is shown next to the item as well");
            var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "DialogCard");
            var texts = card.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty).ToList();
            Check(texts.Contains(row.Title) && texts.Contains(row.Place) && row.Details.All(texts.Contains),
                "the title, place and source lines are not on screen");
            Check(card.GetVisualDescendants().OfType<Border>().Any(b => b.Classes.Contains("tagChip")), "the tag is not shown as a chip");
            var buttons = card.GetVisualDescendants().OfType<ItemsControl>().First(i => i.Name == "DialogButtons")
                .GetVisualDescendants().OfType<Button>().ToList();
            Check(buttons.Count(b => b.Classes.Contains("filled")) == 1 && buttons.All(b => b.Classes.Contains("mini")),
                "the dialog buttons are not the page buttons with one main action");

            // Ignore asks once more, about the same item, with a red button
            buttons.First(b => (b.Content as string) == Localizer.Get("Dialog.Ignore")).Command!.Execute(null);
            Pump();
            Check(vm.Dialog.Kind == DialogKind.IgnoreConfirm && vm.Dialog.Entry?.Title == row.Title, "the ignore question lost the item");
            var yes = card.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string) == Localizer.Get("Dialog.IgnoreYes"));
            Check(yes.Classes.Contains("danger") && !yes.Classes.Contains("filled"), "ignoring cannot be undone, so its button must be red");

            vm.Dialog.CancelCommand.Execute(null);
            Pump();
            Check(!vm.Dialog.IsOpen && !vm.Dialog.HasEntry, "closing the dialog kept the item");
        });

        Test("composer_microphone_fills_the_composer_not_the_input_box", (_, _) =>
        {
            var source = new RecordingSource { VoiceText = "改到下周三" };
            var shell = new ShellViewModel(source);
            Pump();
            shell.Dialog.Open(DialogKind.Composer, "t", "b", [], composer: true);
            shell.MicCommand.Execute(null);
            Pump();
            Pump();
            Check(shell.Dialog.ComposerText == "改到下周三", $"the words did not reach the composer: '{shell.Dialog.ComposerText}'");
            Check(shell.InputText.Length == 0, "the words went to the bottom box behind the dialog");
            shell.Dialog.Close();
            shell.MicCommand.Execute(null);
            Pump();
            Pump();
            Check(shell.InputText == "改到下周三", "with the dialog closed the microphone must fill the bottom box again");
        });

        // ---- restyle step 2: the reader is a page beside the navigation ----
        Test("reader_keeps_the_navigation_and_is_left_through_it", (vm, w) =>
        {
            vm.Navigate(NavPage.Today);
            vm.Reader.OpenPreview("demo-lecture.pdf");
            Pump();
            var page = w.GetVisualDescendants().OfType<ReaderPage>().First();
            Check(page.IsEffectivelyVisible && Grid.GetColumn(page) == 1, "the reader covers the navigation");
            Check(vm.NavLearning.Concat(vm.NavAi).Single(i => i.IsActive).Page == NavPage.Study,
                "the navigation must mark Study while the reader is open");

            vm.Navigate(NavPage.Calendar);
            Pump();
            Check(!vm.Reader.IsOpen && vm.IsCalendarPage, "a page in the navigation did not replace the reader");

            vm.Reader.OpenPreview("demo-lecture.pdf");
            Pump();
            vm.ToggleSettingsCommand.Execute(null);
            Pump();
            Check(!vm.Reader.IsOpen && vm.SettingsOpen, "settings opened under the reader");
            Check(vm.NavLearning.Concat(vm.NavAi).All(i => !i.IsActive) && vm.IsSettingsActive,
                "with settings open, only the settings button may be marked");
            vm.ToggleSettingsCommand.Execute(null);
            Pump();

            vm.Reader.OpenPreview("demo-lecture.pdf");
            Pump();
            vm.ToggleHelpCommand.Execute(null);
            Pump();
            var help = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "HelpPanel");
            Check(vm.Reader.IsOpen && help.IsEffectivelyVisible && help.ZIndex > page.ZIndex,
                "help must open over the reader without closing it");
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!vm.HelpOpen && vm.Reader.IsOpen, "Escape must close the help panel first, not the reader under it");
            vm.ToggleHelpCommand.Execute(null);
            Pump();
            vm.CloseFloating(); // what a click beside the panel does
            Pump();
            Check(!vm.HelpOpen && vm.Reader.IsOpen, "a click beside the help panel closed the reader as well");
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!vm.Reader.IsOpen, "Escape with nothing above the reader must close it");
        });

        Test("reader_uses_the_page_cards_and_buttons", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "reader-ask");
            Pump();
            var page = w.GetVisualDescendants().OfType<ReaderPage>().First();
            Border Card(string name) => page.GetVisualDescendants().OfType<Border>().First(b => b.Name == name);
            Check(new[] { "ReaderSummaryCard", "ReaderAskRow", "ReaderLogCard" }.All(n => Card(n).Classes.Contains("surface")),
                "the reader's panels are not the page cards");
            Button ButtonNamed(string name) => page.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
            Check(ButtonNamed("ReaderAsk").Classes.Contains("mini") && ButtonNamed("ReaderAsk").Classes.Contains("filled"),
                "asking is the page's one main action");
            Check(new[] { "ReaderOpenFile" }.All(n => ButtonNamed(n).Classes.Contains("mini") && !ButtonNamed(n).Classes.Contains("filled")),
                "the other reader buttons are not the outlined page buttons");
            Check(page.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ReaderQuestion").Classes.Contains("field"),
                "the question box is not the page text box");
            var small = page.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("icon"))
                .Where(b => b.Bounds.Height < 36).ToList();
            Check(small.Count == 0, "an icon button in the reader is under 36 high");

            // the empty commentary column says what to do; it goes once there is an answer. Another file: the one asked about
            // above comes back with its results (design 53, row 10)
            vm.Reader.OpenPreview("demo-tutorial.pdf");
            Pump();
            var empty = page.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ReaderLogEmpty");
            Check(!vm.Reader.HasExchanges && empty.IsEffectivelyVisible, "an empty commentary column gives no hint");
            vm.Reader.Question = Localizer.Get("Reader.DefaultQuestion");
            vm.Reader.AskAsync().GetAwaiter().GetResult();
            Pump();
            Check(vm.Reader.HasExchanges && !empty.IsEffectivelyVisible, "the hint stays next to an answer");
        });

        // ---- restyle step 3: settings is a page beside the navigation, with the page styles ----
        Test("settings_is_a_page_with_the_page_cards_buttons_and_text_boxes", (vm, w) =>
        {
            vm.ToggleSettingsCommand.Execute(null);
            Pump();
            var page = w.GetVisualDescendants().OfType<SettingsPage>().First();
            Check(page.IsEffectivelyVisible && Grid.GetColumn(page) == 1, "the settings page covers the navigation");
            Check(vm.NavLearning.Concat(vm.NavAi).All(i => !i.IsActive) && vm.IsSettingsActive,
                "with settings open, only the settings button may be marked");
            Check(page.GetVisualDescendants().OfType<Border>().First(b => b.Name == "SettingsContent").Classes.Contains("surface"),
                "the settings content is not the page card");
            Check(!page.GetVisualDescendants().OfType<LanguagePicker>().Any(), "the settings page repeats the language picker of the navigation");

            var old = new[] { "dialog", "chip", "wideAction", "roundClose" };
            foreach (var section in vm.Settings.Sections)
            {
                vm.Settings.Selected = section;
                Pump();
                var buttons = page.GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible && b.TemplatedParent is null).ToList();
                var stale = buttons.Where(b => old.Any(b.Classes.Contains) || (b.Classes.Contains("danger") && !b.Classes.Contains("mini")))
                    .Select(b => b.Name ?? (b.Content as string) ?? string.Join(".", b.Classes)).ToList();
                Check(stale.Count == 0, $"{section.Key} still has old buttons: {string.Join(" | ", stale)}");
                var boxes = page.GetVisualDescendants().OfType<TextBox>()
                    .Where(t => t.IsEffectivelyVisible && t.TemplatedParent is null && !t.Classes.Contains("field"))
                    .Where(t => t.Background is not ISolidColorBrush { Color.A: 0 }).ToList();
                Check(boxes.Count == 0, $"{section.Key} has a text box that is not the page text box");
                var tiny = page.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.IsEffectivelyVisible && !t.Classes.Contains("glyph") && t.FontSize < 11).ToList();
                Check(tiny.Count == 0, $"{section.Key} has text under 11: {string.Join(" | ", tiny.Select(t => t.Text))}");
            }
        });

        Test("restyled_pages_use_the_colour_tokens_not_old_literals", (_, _) =>
        {
            // the colours left on purpose: the dims, the locked / unsaved / overridden badges, the selection box
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "#40000000", "#FF2E6B5A", "#FF8A5A1E", "#FFDDEBE6", "#FFF4E7D6", "#2E4C5FD5", "#CC4C5FD5",
            };
            foreach (var file in new[] { "SettingsPage.axaml", "ReaderPage.axaml" })
            {
                var text = File.ReadAllText(FindSourceFile("src/CogniCustos.Ui/Views/" + file));
                var literals = Regex.Matches(text, "\"(#[0-9A-Fa-f]{6,8})\"").Select(m => m.Groups[1].Value)
                    .Where(c => !allowed.Contains(c)).Distinct().ToList();
                Check(literals.Count == 0, $"{file} hard-codes colours again: {string.Join(", ", literals)}");
                var oldTokens = Regex.Matches(text, "StaticResource (Ink|InkSoft|InkFaint|AppBg|Surface)\\}").Select(m => m.Groups[1].Value)
                    .Distinct().ToList();
                Check(oldTokens.Count == 0, $"{file} uses the old tokens: {string.Join(", ", oldTokens)}");
            }
        });

        // plan defect 31 (11-29): a reminder card used to cover the assistant panel, an answer's note included
        Test("a_reminder_card_does_not_cover_the_assistant_panel", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                // W23: opening the panel folds the cards that were out; one that comes up while it is open is what may not cover it
                if (!shell.AssistantOpen) shell.ToggleAssistantCommand.Execute(null);
                source.Due.Add(new ReminderNotice("task:9:z", ReminderCard.TaskKind, "Submit the draft", DateTime.Today.AddDays(1), null));
                shell.CheckReminders(DateTime.Now);
                Pump();
                var stack = window.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "ReminderStack");
                var panel = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AssistantPanel");
                Check(shell.DueReminders.Count == 1 && stack.IsEffectivelyVisible && panel.IsEffectivelyVisible,
                    "the reminder or the panel is not on screen");
                var stackRight = stack.TranslatePoint(new Point(stack.Bounds.Width, 0), window)!.Value.X;
                var panelLeft = panel.TranslatePoint(new Point(0, 0), window)!.Value.X;
                Check(stackRight <= panelLeft + 0.5, $"the reminder (right edge {stackRight:0}) covers the panel (from {panelLeft:0})");
            }
            finally
            {
                window.Close();
            }
        });

        // ---- proposal UC06: tasks and deadlines ----
        static (ShellViewModel Shell, ShellWindow Window, RecordingSource Source) TasksShell()
        {
            var source = new RecordingSource();
            source.TaskList.Add(new TaskEntry("a", "Overdue one", DateTime.Today.AddDays(-2), false, "short"));
            source.TaskList.Add(new TaskEntry("b", "Due today", DateTime.Today, false, "mid"));
            source.TaskList.Add(new TaskEntry("c", "This week", DateTime.Today.AddDays(3), false, "short"));
            source.TaskList.Add(new TaskEntry("d", "Far away", DateTime.Today.AddDays(30), false, "long"));
            source.TaskList.Add(new TaskEntry("e", "Someday", null, false, "short"));
            source.TaskList.Add(new TaskEntry("f", "Done already", DateTime.Today.AddDays(-1), true, "short"));
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            shell.Navigate(NavPage.Tasks);
            Pump();
            return (shell, window, source);
        }

        Test("tasks_page_groups_open_tasks_by_deadline", (_, _) =>
        {
            var (shell, window, _) = TasksShell();
            try
            {
                var groups = shell.Tasks.Groups.Select(g => $"{g.Rows.Count}:{string.Join("|", g.Rows.Select(r => r.Title))}").ToList();
                Check(groups.SequenceEqual(["1:Overdue one", "1:Due today", "1:This week", "1:Far away", "1:Someday"]),
                    "the groups are wrong: " + string.Join(", ", groups));
                Check(shell.Tasks.Groups[0].IsOverdue && shell.Tasks.Groups.Skip(1).All(g => !g.IsOverdue), "only the first group is overdue");
                Check(shell.Tasks.DoneRows.Count == 1 && !shell.Tasks.ShowDone, "finished tasks are folded away");
                Check(window.GetVisualDescendants().OfType<CogniCustos.Ui.Views.TasksPage>().Single().IsEffectivelyVisible,
                    "the tasks page is not on screen");
                var shown = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
                Check(shown.Contains("Overdue one") && !shown.Contains("Done already"), "the rows are not the ones on screen");
            }
            finally
            {
                window.Close();
            }
        });

        Test("tasks_add_with_enter_and_refuse_an_empty_title", (_, _) =>
        {
            var (shell, window, source) = TasksShell();
            try
            {
                var box = window.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "NewTaskBox");
                box.Focus();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump();
                Check(shell.Tasks.HasError && source.TaskList.Count == 6, "an empty title must be refused with a reason");
                box.Text = "Write the test report";
                shell.Tasks.NewDue = DateTime.Today.AddDays(1);
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump();
                var added = source.TaskList.Last();
                Check(added.Title == "Write the test report" && added.Due == DateTime.Today.AddDays(1), "the task was not added with its date");
                Check(shell.Tasks.NewTitle.Length == 0 && shell.Tasks.NewDue is null && !shell.Tasks.HasError, "the form was not cleared");
            }
            finally
            {
                window.Close();
            }
        });

        Test("tasks_tick_moves_to_completed_and_back", (_, _) =>
        {
            var (shell, window, source) = TasksShell();
            try
            {
                shell.Tasks.Groups[0].Rows[0].ToggleDoneCommand.Execute(null);
                Pump();
                Check(source.TaskList.Single(t => t.Id == "a").Done, "ticking did not finish the task");
                Check(shell.Tasks.OverdueCount == 0 && shell.Tasks.DoneRows.Count == 2, "a finished task still counts as overdue");
                shell.Tasks.DoneRows.Single(r => r.Id == "a").ToggleDoneCommand.Execute(null);
                Pump();
                Check(!source.TaskList.Single(t => t.Id == "a").Done && shell.Tasks.OverdueCount == 1, "unticking did not bring it back");
            }
            finally
            {
                window.Close();
            }
        });

        Test("tasks_edit_saves_and_delete_takes_two_presses", (_, _) =>
        {
            var (shell, window, source) = TasksShell();
            try
            {
                shell.Tasks.Groups[1].Rows[0].EditCommand.Execute(null);
                Pump();
                var row = shell.Tasks.Groups.SelectMany(g => g.Rows).Single(r => r.Id == "b");
                Check(row.IsEditing, "the row did not open its editor");
                row.EditTitle = "Due today, renamed";
                row.EditDue = DateTime.Today.AddDays(2);
                row.EditLevelIndex = 2;
                row.SaveCommand.Execute(null);
                Pump();
                var saved = source.TaskList.Single(t => t.Id == "b");
                Check(saved.Title == "Due today, renamed" && saved.Due == DateTime.Today.AddDays(2) && saved.Level == "long", "the edit was not saved");
                var target = shell.Tasks.Groups.SelectMany(g => g.Rows).Single(r => r.Id == "e");
                target.DeleteCommand.Execute(null);
                Pump();
                var armed = shell.Tasks.Groups.SelectMany(g => g.Rows).Single(r => r.Id == "e");
                Check(armed.DeleteArmed && source.TaskList.Any(t => t.Id == "e"), "one press must only ask again");
                armed.DeleteCommand.Execute(null);
                Pump();
                Check(source.TaskList.All(t => t.Id != "e"), "the second press did not delete");
            }
            finally
            {
                window.Close();
            }
        });

        // ---- tasks page after the interface review (11-29) ----
        static TaskRow RowOf(ShellViewModel shell, string id) =>
            shell.Tasks.Groups.SelectMany(g => g.Rows).Concat(shell.Tasks.DoneRows).Single(r => r.Id == id);

        static Control? Visible(ShellWindow window, string name, string id) =>
            window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c =>
                c.Name == name && c.DataContext is TaskRow row && row.Id == id && c.IsEffectivelyVisible);

        Test("tasks_armed_delete_can_be_cancelled_and_a_double_click_cancels", (_, _) =>
        {
            var (shell, window, source) = TasksShell();
            try
            {
                var trash = Visible(window, "TaskDeleteButton", "c")!;
                var spot = trash.TranslatePoint(new Point(trash.Bounds.Width / 2, trash.Bounds.Height / 2), window)!.Value;
                RowOf(shell, "c").DeleteCommand.Execute(null);
                Pump();
                var cancel = Visible(window, "TaskCancelDelete", "c");
                Check(cancel is not null, "an armed delete offers no way back");
                var topLeft = cancel!.TranslatePoint(new Point(0, 0), window)!.Value;
                Check(new Rect(topLeft, cancel.Bounds.Size).Contains(spot), "a second click where the trash was does not land on Cancel");
                Check(cancel.IsFocused, "the keyboard did not go to the safe choice");
                RowOf(shell, "c").CancelDeleteCommand.Execute(null);
                Pump();
                Check(!RowOf(shell, "c").DeleteArmed && source.TaskList.Any(t => t.Id == "c"), "cancel did not disarm");

                RowOf(shell, "c").DeleteCommand.Execute(null);
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Pump();
                Check(!RowOf(shell, "c").DeleteArmed && shell.IsTasksPage, "Esc did not disarm the delete");

                RowOf(shell, "c").DeleteCommand.Execute(null);
                RowOf(shell, "e").ToggleDoneCommand.Execute(null);
                Pump();
                Check(!RowOf(shell, "c").DeleteArmed, "ticking another task left the delete armed");
                RowOf(shell, "c").DeleteCommand.Execute(null);
                shell.Navigate(NavPage.Today);
                shell.Navigate(NavPage.Tasks);
                Pump();
                Check(!RowOf(shell, "c").DeleteArmed, "the delete stayed armed across pages");
            }
            finally
            {
                window.Close();
            }
        });

        Test("tasks_editor_keeps_typing_shows_its_own_errors_and_takes_the_keyboard", (_, _) =>
        {
            var (shell, window, source) = TasksShell();
            try
            {
                RowOf(shell, "b").EditCommand.Execute(null);
                Pump();
                var box = Visible(window, "TaskEditTitle", "b") as TextBox;
                Check(box is { IsFocused: true }, "the editor did not take the keyboard");

                box!.Text = "Half typed";
                RowOf(shell, "c").ToggleDoneCommand.Execute(null);
                Pump();
                Check(RowOf(shell, "b").EditTitle == "Half typed", "ticking another task threw away what was typed");

                RowOf(shell, "b").EditTitle = "   ";
                RowOf(shell, "b").SaveCommand.Execute(null);
                Pump();
                Check(RowOf(shell, "b").HasEditError && !shell.Tasks.HasError, "the error must be on the row, not on the add box");
                Check(source.TaskList.Single(t => t.Id == "b").Title == "Due today", "an empty title was saved");

                source.RefuseUpdates = "the store said no";
                RowOf(shell, "b").EditTitle = "Refused title";
                RowOf(shell, "b").SaveCommand.Execute(null);
                Pump();
                Check(RowOf(shell, "b") is { IsEditing: true, EditTitle: "Refused title", EditError: "the store said no" },
                    "a refused save must keep the editor open with what was typed");

                (Visible(window, "TaskEditTitle", "b") as TextBox)!.Focus();
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Pump();
                Check(!RowOf(shell, "b").IsEditing && shell.IsTasksPage, "Esc did not close the editor");

                source.RefuseUpdates = null;
                RowOf(shell, "b").EditCommand.Execute(null);
                Pump();
                (Visible(window, "TaskEditTitle", "b") as TextBox)!.Text = "Saved with Enter";
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump();
                Check(source.TaskList.Single(t => t.Id == "b").Title == "Saved with Enter", "Enter did not save");
            }
            finally
            {
                window.Close();
            }
        });

        Test("tasks_a_new_task_comes_into_view_and_an_unread_date_is_not_dropped_silently", (_, _) =>
        {
            var (shell, window, source) = TasksShell();
            try
            {
                for (var i = 0; i < 12; i++) source.TaskList.Add(new TaskEntry($"x{i}", $"Later {i}", DateTime.Today.AddDays(40 + i), false, "short"));
                shell.Tasks.Refresh();
                Pump();
                shell.Tasks.NewTitle = "Brand new, no date";
                shell.Tasks.AddCommand.Execute(null);
                Pump();
                var added = source.TaskList.Last().Id;
                var row = Visible(window, "TaskRowRoot", added)!;
                var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Name == "TasksScroll");
                var top = row.TranslatePoint(new Point(0, 0), scroll)!.Value.Y;
                Check(top >= -0.5 && top + row.Bounds.Height <= scroll.Bounds.Height + 0.5, $"the new task is off screen (y={top:0})");

                var picker = window.GetVisualDescendants().OfType<CalendarDatePicker>().First(p => p.Name == "NewTaskDue");
                var text = picker.GetVisualDescendants().OfType<TextBox>().First();
                picker.Focus();
                text.Focus();
                text.Text = "not a date";
                shell.Tasks.NewTitle = "With a typo date";
                window.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "NewTaskBox").Focus();
                Pump();
                var count = source.TaskList.Count;
                shell.Tasks.AddCommand.Execute(null);
                Pump();
                Check(source.TaskList.Count == count && shell.Tasks.Error.Contains("not a date"), "a date that was not read must stop the add once and say so");
                shell.Tasks.AddCommand.Execute(null);
                Pump();
                Check(source.TaskList.Count == count + 1, "pressing again must add");
            }
            finally
            {
                window.Close();
            }
        });

        Test("tasks_overview_moves_to_the_new_day", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();
            source.TaskList.Add(new TaskEntry("late", "Added behind the shell's back", DateTime.Today.AddDays(-1), false, "short"));
            shell.CheckReminders(DateTime.Now);
            Check(shell.Tasks.OverdueCount == 0, "the same day must not re-read on every tick");
            shell.CheckReminders(DateTime.Now.AddDays(1));
            Check(shell.Tasks.OverdueCount == 1, "a new day did not re-read the tasks");
        });

        Test("overdue_tasks_show_on_the_navigation_and_today", (_, _) =>
        {
            var (shell, window, _) = TasksShell();
            try
            {
                var nav = shell.NavLearning.Single(i => i.Page == NavPage.Tasks);
                Check(nav.Badge == 1, $"the badge shows {nav.Badge}, expected the one overdue task");
                Check(shell.TodaySummary.Contains(string.Format(Localizer.Get("Today.Summary.Tasks"), 2), StringComparison.Ordinal),
                    "today's line does not count the overdue task and the one due today: " + shell.TodaySummary);
            }
            finally
            {
                window.Close();
            }
        });

        // ---- plan B5: a reminder at its time, shown until dismissed ----
        Test("reminders_due_now_show_once_and_stay_until_dismissed", (_, _) =>
        {
            var source = new RecordingSource();
            var now = DateTime.Today.AddHours(14).AddMinutes(50);
            var shell = new ShellViewModel(source, () => now);
            source.Due.Add(new ReminderNotice("entry:1:x", ReminderCard.BlockKind, "Exam (Dewan Kuliah A)",
                DateTime.Today.AddHours(15), DateTime.Today.AddHours(17), ReminderNotice.Soon, "entry:1", Priority: 10));
            shell.CheckReminders(now);
            Check(shell.DueReminders.Count == 1 && shell.HasDueReminders, "a due reminder was not shown");
            var card = shell.DueReminders[0];
            Check(card.Heading == Localizer.Get("Reminder.Block")
                  && card.When == string.Format(Localizer.Get("Reminder.When.Block"), Localizer.Get("Reminder.Today"), "15:00–17:00"),
                $"the block reminder reads wrong: {card.When}");
            shell.CheckReminders(now.AddSeconds(30));
            Check(shell.DueReminders.Count == 1, "the same reminder was shown twice");
            card.DismissCommand.Execute(null);
            Check(shell.DueReminders.Count == 0 && !shell.HasDueReminders, "dismissing did not remove the card");
            Check(source.Dismissed.Contains("entry:1:x"), "the dismissal was not recorded (R6)");
            shell.CheckReminders(now.AddMinutes(1));
            Check(shell.DueReminders.Count == 0, "a dismissed reminder came back");

            // a task reminder also opens the calendar on its day (R8)
            source.Due.Add(new ReminderNotice("deadline:2:d:before", ReminderCard.TaskKind, "Submit the draft", DateTime.Today.AddDays(1), null,
                ReminderNotice.DueTomorrow, "deadline:2", Timed: false, Priority: 60));
            shell.CheckReminders(now.AddMinutes(2));
            var task = shell.DueReminders.Single();
            Check(task.When == string.Format(Localizer.Get("Reminder.When.Task"), Localizer.Get("Reminder.Tomorrow")),
                $"a task due tomorrow reads wrong: {task.When}");
            shell.Navigate(NavPage.Study);
            task.OpenCommand.Execute(null);
            Check(shell.DueReminders.Count == 0 && shell.IsCalendarPage && shell.Calendar.SelectedDate == DateTime.Today.AddDays(1),
                "opening a task reminder must lead to its day on the calendar");

            // the most urgent first, at most three (R9)
            for (var i = 0; i < 5; i++)
                source.Due.Add(new ReminderNotice($"deadline:{10 + i}:x", ReminderCard.TaskKind, $"t{i}", DateTime.Today.AddDays(1), null,
                    ReminderNotice.DueTomorrow, $"deadline:{10 + i}", Timed: false, Priority: 60 - i));
            shell.CheckReminders(now.AddMinutes(3));
            Check(shell.DueReminders.Count == ShellViewModel.RemindersShown && shell.DueReminders[0].Title == "t4" && shell.ReminderOverflow == 2,
                "the most urgent reminders must be on top, at most three on screen");

            // something already due when the app starts is shown at once, not after the first tick
            var early = new RecordingSource();
            early.Due.Add(new ReminderNotice("entry:9:z", ReminderCard.BlockKind, "Lecture", DateTime.Now.AddMinutes(10), null, ReminderNotice.Soon, "entry:9"));
            Check(new ShellViewModel(early).DueReminders.Count == 1, "a reminder due at start-up waits for the timer");

            source.DueFails = true;
            shell.CheckReminders(now.AddMinutes(4)); // must not throw
            Check(shell.DueReminders.Count == ShellViewModel.RemindersShown, "a failing source changed what is on screen");
        });

        Test("reminder_cards_show_over_every_page_and_follow_the_language", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "reminder-zh");
            Pump();
            var stack = w.GetVisualDescendants().OfType<ItemsControl>().First(i => i.Name == "ReminderStack");
            var reader = w.GetVisualDescendants().OfType<ReaderPage>().First();
            var settings = w.GetVisualDescendants().OfType<SettingsPage>().First();
            Check(stack.IsEffectivelyVisible && stack.ZIndex > reader.ZIndex && stack.ZIndex > settings.ZIndex && stack.ZIndex < 40,
                "reminders must be above every page, the reader and settings, and below the dialogs");
            Check(vm.DueReminders.Count == 2 && vm.DueReminders[0].IsBlock, "the test that starts soon must be on top");
            var texts = stack.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty).ToList();
            Check(texts.Contains(Localizer.Get("Reminder.Block")) && texts.Contains(vm.DueReminders[0].When)
                  && texts.Contains(Localizer.Get("Demo.Plan1.Title")), "the reminder is not on screen in words");

            vm.ToggleLanguageCommand.Execute(null);
            Pump();
            Check(vm.DueReminders[0].Heading == Localizer.Get("Reminder.Block") && vm.DueReminders[0].When.StartsWith(Localizer.Get("Reminder.Today")),
                $"the card stayed in the old language: {vm.DueReminders[0].Heading}");

            vm.DueReminders[0].OpenCommand.Execute(null);
            Pump();
            Check(vm.IsCalendarPage && vm.DueReminders.Count == 1, "opening the block reminder did not lead to the calendar");
        });

        // ---- plan A4: in English, nothing the program writes is Chinese ----
        Test("english_screens_show_no_chinese_the_program_wrote", (vm, w) =>
        {
            // user content is left out: what a text box holds, and the prompt text the advanced panel shows as it is sent
            var allowed = new HashSet<string>(StringComparer.Ordinal) { Localizer.Get("Lang.Code.Zh"), Localizer.Get("Lang.Chinese") };
            var steps = new (string State, Action Apply)[]
            {
                ("home", () => ShellScenarios.Apply(vm, "home")),
                ("assistant", () => ShellScenarios.Apply(vm, "assistant")),
                ("today-list", () => ShellScenarios.Apply(vm, "today-list")),
                ("language-menu", () => ShellScenarios.Apply(vm, "language-menu")),
                ("help", () => ShellScenarios.Apply(vm, "help")),
                ("calendar", () => ShellScenarios.Apply(vm, "calendar")),
                ("tasks", () => ShellScenarios.Apply(vm, "tasks")),
                ("tasks-edit", () =>
                {
                    ShellScenarios.Apply(vm, "tasks");
                    vm.Tasks.Groups[0].Rows[0].EditCommand.Execute(null);
                }),
                ("calendar-add", () => { ShellScenarios.Apply(vm, "calendar"); vm.Calendar.OpenForAdd(DateTime.Today); }),
                ("inbox", () => ShellScenarios.Apply(vm, "inbox")),
                ("study", () => ShellScenarios.Apply(vm, "study")),
                ("review-open", () => ShellScenarios.Apply(vm, "review-open")),
                ("sandbox", () => ShellScenarios.Apply(vm, "sandbox")),
                ("appearance", () => ShellScenarios.Apply(vm, "appearance")),
                ("settings-model", () => ShellScenarios.Apply(vm, "settings-model")),
                ("advanced", () => ShellScenarios.Apply(vm, "advanced")),
                ("settings-ollama", () => ShellScenarios.Apply(vm, "settings-ollama")),
                ("settings-email", () => ShellScenarios.Apply(vm, "settings-email")),
                ("settings-web", () => ShellScenarios.Apply(vm, "settings-web")),
                ("settings-privacy", () => { ShellScenarios.Apply(vm, "settings"); vm.Settings.Selected = vm.Settings.Sections.First(x => x.Key == "Section.Privacy"); }),
                ("reader-quick", () => ShellScenarios.Apply(vm, "reader-quick")),
                ("settings-reader", () => ShellScenarios.Apply(vm, "settings-reader")),
                ("avatar-set-menu", () => ShellScenarios.Apply(vm, "avatar-set-menu")),
                ("dialog-incoming", () => ShellScenarios.Apply(vm, "dialog-incoming")),
                ("dialog-note", () => ShellScenarios.Apply(vm, "dialog-note")),
                ("dialog-compose", () => ShellScenarios.Apply(vm, "dialog-compose")),
                ("dialog-revise", () =>
                {
                    ShellScenarios.Apply(vm, "dialog-incoming");
                    vm.Dialog.Buttons.First(b => b.Text == Localizer.Get("Dialog.Revise")).Command.Execute(null);
                }),
                ("reader-ask", () => ShellScenarios.Apply(vm, "reader-ask")),
                ("reminder", () => ShellScenarios.Apply(vm, "reminder")),
            };
            // the school portal's screens (plan section 十.3): the settings card in every state, the cards, the record
            steps = steps.Concat(ShellScenarios.PortalStates.Select(s => (s, (Action)(() => ShellScenarios.Apply(vm, s))))).ToArray(); // and the mail screens (design 11, 8.2)
            steps = steps.Concat(ShellScenarios.MailStates.Where(s => s != "inbox-mail-reading").Select(s => (s, (Action)(() => ShellScenarios.Apply(vm, s))))).ToArray();

            var leaks = new List<string>();
            foreach (var (state, apply) in steps)
            {
                apply();
                Pump();
                var roots = new List<Visual> { w };
                roots.AddRange(w.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Popup>()
                    .Where(p => p.IsOpen && p.Child is not null).Select(p => (Visual)p.Child!));
                foreach (var text in roots.SelectMany(r => r.GetVisualDescendants()).OfType<TextBlock>()
                             .Where(t => t.IsEffectivelyVisible && t is not SelectableTextBlock && t.FindAncestorOfType<TextBox>() is null)
                             .Select(t => t.Text ?? string.Empty).Distinct())
                {
                    if (!allowed.Contains(text) && text.Any(c => c >= '\u4e00' && c <= '\u9fff')) leaks.Add($"{state}: {text}");
                }
            }

            Check(leaks.Count == 0, "Chinese on the English screens: " + string.Join(" | ", leaks.Distinct().Take(12)));
        });

        Test("help_panel_explains_the_app_instead_of_a_placeholder", (vm, w) =>
        {
            vm.ToggleHelpCommand.Execute(null);
            Pump();
            var panel = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "HelpPanel");
            Check(panel.IsEffectivelyVisible, "the help panel did not open");
            var texts = panel.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty).ToList();
            Check(!texts.Contains(Localizer.Get("Help.Placeholder")), "the help panel still shows the placeholder");
            // design 05: the demo carries a guide, so the panel lists its topics (the page notes are the fallback)
            Check(texts.Contains(Localizer.Get("Demo.Guide.T1.Title")) && texts.Contains(Localizer.Get("Help.Keys")), "the help panel does not list the guide");
            var close = panel.GetVisualDescendants().OfType<Button>().First();
            Check(close.Bounds.Height >= 36, "the close button is under 36 high");
            close.Command!.Execute(null);
            Pump();
            Check(!vm.HelpOpen, "the close button did not close the help panel");
        });

        Test("model_field_edits_by_double_click_and_commits", (vm, _) =>
        {
            var field = vm.Settings.Model.ModelName;
            Check(field.IsReadOnly, "the field must start read-only");

            field.BeginEdit();
            Pump();
            Check(field.IsEditing, "double-click did not enter edit mode");
            Check(field.EditText == "deepseek-flash", "the editor did not start from the current value");

            field.EditText = "deepseek-reasoner";
            field.Commit();
            Pump();
            Check(!field.IsEditing, "the field stayed in edit mode");
            Check(field.Value == "deepseek-reasoner", "the new value was not committed");
            Check(field.DisplayValue == "deepseek-reasoner", "the row does not show the new value");
        });

        Test("a_saved_cloud_model_is_removed_in_two_presses", (_, _) =>
        {
            var source = new RecordingSource();
            source.SaveCloud("demo-cloud", "http://127.0.0.1:9/v1", "demo-key");
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var model = shell.Settings.Model;
                Check(model.HasSavedCloud, "a saved cloud model is not offered for removal");
                model.RemoveCloudCommand.Execute(null);
                Pump();
                Check(model.RemoveArmed && source.CloudModel == "demo-cloud", "one press must only ask again");
                model.RemoveCloudCommand.Execute(null);
                Pump();
                Check(source.CloudModel is null && source.CloudKey is null, "the second press did not remove it");
                Check(!model.HasSavedCloud && !model.RemoveArmed, "the button stayed after removal");
                Check(model.ModelName.Value.Length == 0 && model.Url.Value.Length == 0 && model.ApiKey.DisplayValue.Length == 0,
                    "the removed values are still in the form");
                Check(!shell.ModelIsCloud, "the assistant badge still says cloud");
            }
            finally
            {
                window.Close();
            }
        });

        Test("an_unconfigured_cloud_form_is_empty_and_has_nothing_to_remove", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var model = shell.Settings.Model;
                Check(!model.HasSavedCloud, "nothing is saved, yet removal is offered");
                Check(model.ModelName.Value.Length == 0 && model.Url.Value.Length == 0, "made-up values are shown as if saved");
                Check(model.ApiKey.DisplayValue.Length == 0 && model.ApiKey.IsBlank, "an empty key is shown as a saved one");
            }
            finally
            {
                window.Close();
            }
        });

        Test("model_field_escape_restores_the_old_value", (vm, _) =>
        {
            var field = vm.Settings.Model.ModelName;
            field.BeginEdit();
            field.EditText = "thrown away";
            field.Cancel();
            Pump();
            Check(!field.IsEditing, "the field stayed in edit mode");
            Check(field.Value == "deepseek-flash", "cancel changed the value");
            Check(field.EditText == "deepseek-flash", "the editor kept the abandoned text");
        });

        Test("model_api_is_masked_and_never_shown", (vm, _) =>
        {
            var api = vm.Settings.Model.ApiKey;
            Check(api.DisplayValue != api.Value, "the API key is shown in clear text");
            Check(api.DisplayValue.All(c => c == '\u2022'), "the API row is not a run of dots");
        });

        Test("model_actions_open_dialogs", (vm, _) =>
        {
            // "Advanced settings" now opens a real panel instead of a placeholder dialog.
            vm.Settings.Model.ToggleAdvancedCommand.Execute(null);
            Pump();
            Check(vm.Advanced.IsOpen, "advanced settings did not open the panel");
            Check(!vm.Dialog.IsOpen, "advanced settings must not open a dialog any more");
            vm.Advanced.CloseCommand.Execute(null);
            Pump();

            vm.Settings.Model.DeleteCommand.Execute(null);
            Pump();
            Check(vm.Dialog.Kind == DialogKind.LocalModelDelete, "delete did not ask for confirmation");

            vm.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
            Pump();
            PumpConfirmation(vm);
            Check(!vm.Dialog.IsOpen, "the dialog stayed open after deleting");
            Check(vm.Settings.Model.LocalStatus.Length > 0, "the row lost its status after deleting");
            Check(vm.Toast.Length > 0, "deleting did not report anything");
        });

        Test("model_form_labels_follow_the_language", (vm, _) =>
        {
            var englishLabel = vm.Settings.Model.ModelName.Label;

            vm.ToggleLanguageCommand.Execute(null);
            Pump();

            Check(vm.Settings.Model.ModelName.Label != englishLabel, "field labels did not switch language");
            Check(vm.Settings.Model.PrimaryHeader.Length > 0, "the section header went blank");
        });

        // ---- settings: the Ollama switch ----
        Test("ollama_window_carries_the_model_name_to_the_store", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.Model.OpenOllamaCommand.Execute(null);
            Pump();
            Check(shell.Settings.Model.IsOllamaWindowOpen, "the Ollama window did not open");
            Check(shell.Settings.Model.OllamaAddress == "http://127.0.0.1:11434",
                "the address must be fixed");
            Check(shell.Settings.Model.OllamaModelText.Length > 0, "the model name box started empty");

            shell.Settings.Model.OllamaModelText = "llama3.1:8b";
            shell.Settings.Model.EnableOllamaCommand.Execute(null);
            Pump();

            Check(source.OllamaSwitches.Count == 1 && source.OllamaSwitches[0] == "llama3.1:8b",
                "the model name did not reach the store");
            Check(!shell.Settings.Model.IsOllamaWindowOpen, "the window stayed open after switching");
            Check(shell.Settings.Model.LocalStatus.Contains("qwen2.5:7b"),
                $"the row does not show the new status: '{shell.Settings.Model.LocalStatus}'");
        });

        Test("ollama_switch_failure_keeps_the_window_open", (_, _) =>
        {
            var source = new RefusingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.Model.OpenOllamaCommand.Execute(null);
            Pump();
            shell.Settings.Model.OllamaModelText = "nope";
            shell.Settings.Model.EnableOllamaCommand.Execute(null);
            Pump();

            Check(shell.Settings.Model.IsOllamaWindowOpen, "a refused switch closed the window");
            Check(shell.Toast.Contains("refused"), $"the refusal was not shown: '{shell.Toast}'");
        });

        Test("check_downloads_the_model_and_updates_the_row", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.Model.CheckCommand.Execute(null);
            Pump();
            Check(shell.Settings.Model.IsModelPickerOpen, "Check did not open the model picker");

            // choosing a model asks first (design 39, Z13c R1); "Download" is what starts it
            shell.Settings.Model.PickModelCommand.Execute(
                new LocalModelOption("rec-0.5b", "Qwen2.5 0.5B", "0.4 GB", true, false, SizeGb: 0.4));
            Check(shell.Settings.Model.IsDownloadAskOpen, "choosing a model did not ask first");
            Check(source.InstallCalls == 0, "the download started before the answer");
            shell.Settings.Model.ConfirmDownloadCommand.Execute(null);
            for (var i = 0; i < 12; i++)
            {
                Dispatcher.UIThread.RunJobs();
                System.Threading.Thread.Sleep(16);
            }

            Check(!shell.Settings.Model.IsModelPickerOpen, "the picker stayed open after choosing");
            Check(source.InstallCalls == 1, $"choosing a model did not ask the store to install (calls={source.InstallCalls})");
            Check(!shell.Settings.Model.IsBusy, "the row stayed busy after installing");
            Check(!shell.Settings.Model.HasInstallNote,
                $"progress text was left behind: '{shell.Settings.Model.InstallNote}'");
            Check(shell.Settings.Model.LocalStatus.Contains("qwen2.5:7b"),
                $"the row does not show the installed model: '{shell.Settings.Model.LocalStatus}'");
        });

        Test("gpu_toggle_reaches_the_store_and_updates_the_row", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            Check(!shell.Settings.Model.GpuOn, "hardware acceleration started enabled");

            shell.Settings.Model.ToggleGpuCommand.Execute(null);
            Pump();

            Check(source.Gpu, "the switch did not reach the store");
            Check(shell.Settings.Model.GpuOn, "the row did not follow the store");
            Check(shell.Settings.Model.GpuStateLabel.Length > 0, "the row lost its state label");
        });

        Test("committing_a_primary_field_saves_the_model", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.Model.ModelName.BeginEditCommand.Execute(null);
            Pump();
            shell.Settings.Model.ModelName.EditText = "qwen3-max";
            shell.Settings.Model.ModelName.Commit();
            Pump();

            // editing is not saving: the form says so, and nothing reaches the store yet
            Check(shell.Settings.Model.HasUnsavedChanges, "editing did not mark the form as unsaved");
            Check(source.CloudModel != "qwen3-max", "the edit was written before Save was pressed");
            Check(shell.Settings.Model.SaveCommand.CanExecute(null), "Save is not available for a changed form");

            shell.Settings.Model.SaveCommand.Execute(null);
            Pump();

            Check(source.CloudModel == "qwen3-max", $"Save did not reach the store: '{source.CloudModel}'");
            Check(!shell.Settings.Model.HasUnsavedChanges, "the form still claims unsaved changes after saving");
            Check(shell.Settings.Model.SaveStatus.Contains("qwen3-max"), "the inline save line is empty");
            Check(shell.Settings.Model.CloudStatus.Length > 0, "the status line stayed empty");
        });

        Test("email_account_add_and_remove_reach_the_store", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.EmailRetrieval.Address = "me@usm.my";
            shell.Settings.EmailRetrieval.Host = "imap.usm.my";
            shell.Settings.EmailRetrieval.Port = "993";
            shell.Settings.EmailRetrieval.Secret = "app-password";
            shell.Settings.EmailRetrieval.AddCommand.Execute(null);
            Pump();

            Check(source.Mail.Count == 1, $"the account did not reach the store ({source.Mail.Count})");
            Check(shell.Settings.EmailRetrieval.Accounts.Count == 1, "the list did not refresh");
            Check(shell.Settings.EmailRetrieval.Secret.Length == 0, "the password box was not cleared");

            shell.Settings.EmailRetrieval.Accounts[0].DeleteCommand.Execute(null);
            Pump();
            Check(source.Mail.Count == 1 && shell.Dialog is { IsOpen: true, Kind: DialogKind.MailAccountRemove } && shell.Dialog.Body.Contains("me@usm.my"), $"the account was removed without asking ({source.Mail.Count} left)");
            shell.Dialog.CancelCommand.Execute(null);
            Pump();
            Check(source.Mail.Count == 1 && shell.Settings.EmailRetrieval.Accounts.Count == 1 && !shell.Dialog.IsOpen, "cancel did not keep the account");
            shell.Settings.EmailRetrieval.Accounts[0].DeleteCommand.Execute(null);
            shell.Dialog.Buttons.First(b => b.Primary).Command.Execute(null);
            Pump();
            Check(source.Mail.Count == 0 && shell.Settings.EmailRetrieval.Accounts.Count == 0 && !shell.Dialog.IsOpen, "removing the account did not reach the store");
        });

        Test("email_account_provider_test_and_states", (_, _) =>
        {
            // design 44, R9-R12: the provider follows the address, the test waits without holding the window, and a row says what is wrong with it
            var source = new RecordingSource { MailNote = true };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow { DataContext = shell, Width = 1280, Height = 900 };
            window.Show();
            try
            {
                foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
                {
                    shell.SetLanguageCommand.Execute(lang);
                    shell.OpenSettingsSection("Section.EmailRetrieval");
                    Pump();
                    var mail = shell.Settings.EmailRetrieval;
                    Check(!Find<Control>(window, "MailAccountAdd").IsEffectivelyVisible && !Find<Control>(window, "MailAccounts").IsEffectivelyVisible, $"{lang}: the block is not folded");
                    Check(Find<Control>(window, "MailAccountsNote").IsEffectivelyVisible == mail.ShowAccountsNote, $"{lang}: the first-use note is not drawn as it should");
                    Find<Button>(window, "MailAccountsFold").Command!.Execute(null);
                    Pump();
                    Check(Find<Control>(window, "MailAccountAdd").IsEffectivelyVisible && Find<TextBlock>(window, "MailAccountsEmpty").IsEffectivelyVisible, $"{lang}: the block did not open");
                    Check(Find<TextBlock>(window, "MailAccountSecretHint").Text == Localizer.Get("Settings.Email.Secret.Hint"), $"{lang}: no hint which password");
                    Check(Find<Control>(window, "MailAccountHost").IsEffectivelyVisible, $"{lang}: with no provider known the server has to be typed");

                    mail.Address = "me@gmail.com";
                    Pump();
                    Check(mail is { Host: "imap.gmail.com", Port: "993", OwnServer: false } && !Find<Control>(window, "MailAccountHost").IsEffectivelyVisible, $"{lang}: a Gmail address got '{mail.Host}'");
                    mail.Address = "me@qq.com";
                    Pump();
                    Check(mail.Host == "imap.qq.com" && mail.Provider?.Name == "QQ Mail", $"{lang}: a QQ address got '{mail.Host}'");
                    // an address of nobody known: the server of the last provider must not get its password
                    mail.Address = "me@student.example.edu";
                    Pump();
                    Check(mail is { Host: "", OwnServer: true }, $"{lang}: an unknown address kept the server '{mail.Host}'");
                    mail.Host = "imap.example.edu";
                    mail.Secret = "made-up";
                    mail.AddCommand.Execute(null);
                    Pump();
                    Check(source.Mail is [{ Host: "imap.example.edu", UnreadOnly: false }], $"{lang}: added as {source.Mail.FirstOrDefault()}");
                    Check(mail.Secret.Length == 0, $"{lang}: the password stayed in the box");
                    mail.Provider = mail.Providers[0]; // the student's own choice (a school address kept at Gmail) stays while the address is typed
                    mail.Address = "me@another.example.edu";
                    Check(mail.Host == "imap.gmail.com", $"{lang}: a provider picked by hand was undone");
                    mail.Provider = mail.Providers[^1];

                    var row = mail.Accounts[0];
                    Check(!row.HasStatus, $"{lang}: a fine account says '{row.Status}'");
                    var waits = new TaskCompletionSource<MailAccountTest>();
                    source.MailTestWaits = waits.Task;
                    row.TestCommand.Execute(null);
                    Pump();
                    Check(row.Status == Localizer.Get("Settings.Email.Testing") && !row.CanTest, $"{lang}: while signing in the row says '{row.Status}'");
                    waits.SetResult(new MailAccountTest(MailProblem.None, 12));
                    PumpUntil(() => row.CanTest);
                    Check(row.Status == string.Format(Localizer.Get("Settings.Email.TestOk"), 12), $"{lang}: after it the row says '{row.Status}'");
                    foreach (var problem in new[] { MailProblem.SignInFailed, MailProblem.ServerUnreachable, MailProblem.CertificateBad, MailProblem.PasswordMissing })
                    {
                        source.MailTestWaits = Task.FromResult(new MailAccountTest(problem));
                        row.TestCommand.Execute(null);
                        PumpUntil(() => row.CanTest);
                        Check(row.Status == string.Format(Localizer.Get("Mail.Error." + problem), "me@student.example.edu"), $"{lang}: {problem} reads '{row.Status}'");
                    }

                    source.Mail[0] = source.Mail[0] with { SignInFailed = true };
                    source.Mail.Add(new EmailAccountInfo("old@outlook.com", "outlook.office365.com", 993, 7, false) { Microsoft = true });
                    shell.OpenSettingsSection("Section.General");
                    shell.OpenSettingsSection("Section.EmailRetrieval");
                    shell.RefreshMailStatus();
                    Pump();
                    Check(mail.Accounts[0].Status.EndsWith(Localizer.Get("Settings.Email.NotToday"), StringComparison.Ordinal) && mail.Accounts[1].Status == Localizer.Get("Settings.Email.Microsoft")
                          && !mail.Accounts[1].CanTest && mail.Accounts[0].CanTest, $"{lang}: '{mail.Accounts[0].Status}' / '{mail.Accounts[1].Status}'");
                    source.Mail.Clear();
                    shell.RefreshMailStatus();
                    mail.ToggleAdvancedCommand.Execute(null);
                    if (mail.ShowAccountsNote) Find<Button>(window, "MailAccountsNoteClose").Command!.Execute(null);
                    Pump();
                    Check(!source.MailNote && !Find<Control>(window, "MailAccountsNote").IsEffectivelyVisible, $"{lang}: the note was closed and is still there");
                }
            }
            finally
            {
                window.Close();
            }
        });

        Test("email_account_add_shows_what_happened_to_the_password", (_, _) =>
        {
            // 12-14 review of the post-push fixes: the page showed only "Added" and lost the note (made-up note and address)
            var source = new RecordingSource { NextMailNote = "made-up note: the password was not saved" };
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.EmailRetrieval.Address = "me@usm.my";
            shell.Settings.EmailRetrieval.Host = "imap.usm.my";
            shell.Settings.EmailRetrieval.Port = "993";
            shell.Settings.EmailRetrieval.Secret = "app-password";
            shell.Settings.EmailRetrieval.AddCommand.Execute(null);
            Pump();
            var withNote = shell.Settings.EmailRetrieval.AddStatus;

            source.NextMailNote = null;
            shell.Settings.EmailRetrieval.Address = "you@usm.my";
            shell.Settings.EmailRetrieval.Host = "imap.usm.my";
            shell.Settings.EmailRetrieval.Port = "993";
            shell.Settings.EmailRetrieval.Secret = "app-password";
            shell.Settings.EmailRetrieval.AddCommand.Execute(null);
            Pump();
            var plain = shell.Settings.EmailRetrieval.AddStatus;

            Check(withNote.Contains("me@usm.my") && withNote.Contains("made-up note"), $"the note was not shown: '{withNote}'");
            Check(plain.Contains("you@usm.my") && !plain.Contains("made-up note"), $"a plain add showed a note: '{plain}'");
        });

        Test("web_source_add_and_remove_reach_the_store", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.WebBrowsing.NewUrl = "https://elearning.usm.my/notices";
            shell.Settings.WebBrowsing.AddCommand.Execute(null);
            Pump();

            Check(source.Pages.Count == 1, $"the page did not reach the store ({source.Pages.Count})");
            Check(shell.Settings.WebBrowsing.Sources.Count == 1, "the list did not refresh");

            shell.Settings.WebBrowsing.Sources[0].DeleteCommand.Execute(null);
            Pump();
            Check(source.Pages.Count == 0, "removing the page did not reach the store");
        });

        Test("thunderbird_card_status_and_rescan_reach_the_store", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            Check(shell.Settings.EmailRetrieval.ThunderbirdStatus.Length > 0, "the status line is empty");
            Check(shell.Settings.EmailRetrieval.UseThunderbird, "Thunderbird started disabled");

            shell.Settings.EmailRetrieval.RescanCommand.Execute(null);
            Pump();
            Check(source.Rescans >= 2, "rescan did not ask the store");

            shell.Settings.EmailRetrieval.ToggleThunderbirdCommand.Execute(null);
            Pump();
            Check(!source.ThunderbirdEnabled, "the toggle did not reach the store");
            Check(!shell.Settings.EmailRetrieval.UseThunderbird, "the card did not follow the store");
        });

        Test("mail_folder_switch_reaches_the_store", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            Check(shell.Settings.EmailRetrieval.MailFolders.Count == 2, "the folder list did not load");

            var gmail = shell.Settings.EmailRetrieval.MailFolders[1];
            Check(gmail.Enabled, "the folder started off");

            gmail.Enabled = false;
            Pump();

            Check(source.Folders[1].Enabled == false, "the switch did not reach the store");
            Check(!shell.Settings.EmailRetrieval.MailFolders[1].Enabled, "the row came back on");
        });

        Test("only_one_mailbox_keeps_it_and_drops_the_rest", (_, _) =>
        {
            var source = new RecordingSource();
            source.Folders.Add(new("imap.gmail-1.com", "INBOX", "study.one@example.com", "imap.gmail.com", 107.6, true));

            var shell = new ShellViewModel(source);
            Pump();

            Check(shell.Settings.EmailRetrieval.Mailboxes.Count == 2, "the mailbox groups did not build");

            var target = shell.Settings.EmailRetrieval.Mailboxes.First(m => m.Mailbox == "student@student.example.edu");
            target.OnlyCommand.Execute(null);
            Pump();

            Check(source.OnlyMailbox == "student@student.example.edu", $"only-mailbox did not reach the store: '{source.OnlyMailbox}'");
            Check(shell.Settings.EmailRetrieval.Mailboxes.Count(m => m.Enabled) == 1,
                "more than one mailbox stayed on");
        });

        Test("drawer_mail_button_reads_and_relists", (_, _) =>
        {
            var source = new RecordingSource { MailStatusAnswer = MailStatusInfo.NotWired with { Available = true, FolderPath = @"C:\mail", FolderName = "mail", FolderFiles = 3 } };
            var shell = new ShellViewModel(source);
            Pump();

            shell.CheckMailCommand.Execute(null);
            for (var i = 0; i < 10; i++)
            {
                Dispatcher.UIThread.RunJobs();
                System.Threading.Thread.Sleep(16);
            }

            // design 11 (R4, R28): the button reads mail only, through MailReadAsync, and the status line tells the result
            Check(source.MailReadCalls == 1 && source.FetchCalls == 0, $"the mail button did not read mail once (calls={source.MailReadCalls})");
            Check(shell.MailStatusText == MailText.LastRead(source.MailReadAnswer, DateTime.Now), $"the status line is '{shell.MailStatusText}'");
        });

        // ---- reasoning record list and thought trace (two independent entries) ----
        // ---- the AI notes page: the sandbox made visible (plan C1); it replaced the demo reasoning panels ----
        Test("ai_notes_page_shows_what_the_ai_wrote_and_did", (vm, w) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var sandbox = vm.Sandbox;

            Check(vm.IsSandboxPage && vm.NavAi.Any(n => n.Page == NavPage.Sandbox && n.IsActive), "the AI notes page is not the active page");
            Check(sandbox.Sections.Select(r => r.Key).SequenceEqual(SandboxViewModel.SectionKeys), "the sections are missing or out of order");
            var brief = sandbox.Sections[0];
            Check(brief.Text == Localizer.Get("Demo.Sandbox.Brief") && !brief.EditedByUser && brief.Stamp.Contains(Localizer.Get("Sandbox.ByAi")),
                "the brief must show the AI's text and say the AI wrote it");
            var output = sandbox.Sections.Single(r => r.Key == "output");
            Check(output.IsEmpty && output.ShowEmpty && !output.HasStamp, "an empty section must say it is empty");

            Check(sandbox.HasRequests && sandbox.Requests.Count == 2, "the request record is missing");
            var latest = sandbox.Requests[0];
            Check(latest.Question == Localizer.Get("Demo.Sandbox.Q1") && latest.Unchecked && latest.ModelLine.Contains("qwen"),
                "the newest request must come first, marked unchecked, with the model");
            var planned = sandbox.Requests[1];
            Check(planned.HasRetrieved && planned.HasProposals && planned.ProposalText.Contains(Localizer.Get("Demo.Sandbox.T1")),
                "what was looked up and proposed is not shown");
            Check(brief.Unchecked && output.Unchecked == false, "the AI's unchecked text must be marked, an empty section not");
            Check(sandbox.Guidance == Localizer.Get("Demo.Sandbox.Guidance") && sandbox.ShowGuidance, "the guidance is not shown");

            var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "SandboxSectionsCard");
            Check(card.IsEffectivelyVisible, "the sections card is not on screen");
            // the card scrolls, so its scroll bar has buttons too: count the section buttons only (design 47's history apart)
            var buttons = card.GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("mini") && b.Name is not ("SandboxSectionHistory" or "SandboxGuidanceHistory")).ToList();
            var checks = buttons.Count(b => b.Classes.Contains("check"));
            Check(buttons.Count - checks == 5 && checks == 2 && buttons.All(b => b.Bounds.Height >= 36),
                $"guidance and each section need an edit button, the two AI texts a check button (found {buttons.Count}, {checks} check)");
            var pill = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AskPill");
            var bottom = card.TranslatePoint(new Point(0, card.Bounds.Height), w)!.Value.Y;
            Check(bottom < pill.TranslatePoint(new Point(0, 0), w)!.Value.Y, "the AI notes page runs under the ask pill");
        });

        Test("ai_notes_are_checked_and_guidance_saved", (vm, _) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var brief = vm.Sandbox.Sections[0];
            brief.CheckCommand.Execute(null);
            Pump();
            Check(!vm.Sandbox.Sections[0].Unchecked, "a checked section still says unchecked");
            vm.Sandbox.Requests[0].CheckCommand.Execute(null);
            Pump();
            Check(vm.Sandbox.Requests[0].Checked, "a checked answer still says unchecked");

            vm.Sandbox.EditGuidanceCommand.Execute(null);
            Check(vm.Sandbox.IsEditingGuidance && vm.Sandbox.GuidanceDraft == vm.Sandbox.Guidance, "guidance edit did not open");
            vm.Sandbox.GuidanceDraft = "  Short answers.  ";
            vm.Sandbox.SaveGuidanceCommand.Execute(null);
            Pump();
            Check(!vm.Sandbox.IsEditingGuidance && vm.Sandbox.Guidance == "Short answers.", "the guidance was not saved trimmed");
        });

        Test("ai_notes_a_newer_text_is_shown_not_silently_replaced", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            shell.Navigate(NavPage.Sandbox);
            Pump();
            var brief = shell.Sandbox.Sections[0];
            brief.EditCommand.Execute(null);
            brief.EditText = "mine";
            source.SandboxEdit("brief", "newer text");
            shell.Sandbox.Refresh();
            var later = shell.Sandbox.Sections[0];
            Check(later.IsEditing && later.ChangedMeanwhile && later.ShowText && later.Text == "newer text" && later.EditText == "mine",
                "a newer text was hidden behind the open edit");

            // an editor nobody typed in closes, so the newer text shows
            later.CancelCommand.Execute(null);
            later.EditCommand.Execute(null);
            source.SandboxEdit("brief", "newest text");
            shell.Sandbox.Refresh();
            Check(!shell.Sandbox.Sections[0].IsEditing && shell.Sandbox.Sections[0].Text == "newest text", "an untouched editor stayed open");
        });

        Test("ai_notes_marking_keeps_an_open_draft", (vm, _) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var brief = vm.Sandbox.Sections[0];
            brief.EditCommand.Execute(null);
            brief.EditText = "my long rewrite, not saved yet";
            vm.Sandbox.Requests[0].CheckCommand.Execute(null);
            Pump();
            var now = vm.Sandbox.Sections[0];
            Check(now.IsEditing && now.EditText == "my long rewrite, not saved yet", "marking a record threw the open edit away");
        });

        Test("ai_notes_edit_is_saved_and_marked_as_yours", (vm, _) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var brief = vm.Sandbox.Sections[0];

            brief.EditCommand.Execute(null);
            Check(brief.IsEditing && brief.EditText == brief.Text && !brief.ShowText, "edit did not open with the current text");
            brief.EditText = "  Friday afternoon is for the test, not for revision.  ";
            brief.SaveCommand.Execute(null);
            Pump();

            var saved = vm.Sandbox.Sections[0];
            Check(saved.Text == "Friday afternoon is for the test, not for revision." && saved.EditedByUser,
                "the edit was not saved, trimmed and marked as the user's");
            Check(saved.Stamp.Contains(Localizer.Get("Sandbox.ByUser")), "the stamp does not say the user edited it");
        });

        Test("ai_notes_and_the_today_notes_card_are_one_text", (vm, _) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var notes = vm.Sandbox.Sections.Single(r => r.Key == "notes");
            Check(notes.Text == vm.Cards[2].Items.Single().Title, "the notes section and the notes card differ");

            notes.EditCommand.Execute(null);
            notes.EditText = "First note.\n\nSecond note.";
            notes.SaveCommand.Execute(null);
            Pump();
            Check(vm.Cards[2].Items.Select(i => i.Title).SequenceEqual(new[] { "First note.", "Second note." }),
                "an edit on the AI notes page did not reach the today page's notes card");
        });

        Test("assistant_link_opens_the_ai_notes_page", (vm, w) =>
        {
            vm.ToggleAssistantCommand.Execute(null);
            Pump();
            var link = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "AssistantNotesLink");
            Check((string?)link.Content == Localizer.Get("Assistant.Reasoning"), "the link text is wrong");
            link.Command!.Execute(link.CommandParameter);
            Pump();
            Check(vm.IsSandboxPage, "the link did not open the AI notes page");
            Check(!w.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "ReasoningScrim"), "the old demo panels are still there");
        });

        Test("scenarios_drive_the_shell_from_the_outside", (vm, _) =>
        {
            ShellScenarios.Apply(vm, "expanded");
            Pump();
            Check(vm.MenuOpen && vm.FutureOpen, "the expanded drawer fixture did not apply");

            ShellScenarios.Apply(vm, "sandbox");
            Pump();
            Check(vm.IsSandboxPage, "the AI notes fixture did not apply");
            Check(!vm.MenuOpen, "the previous fixture was not reset");

            ShellScenarios.Apply(vm, "settings-model");
            Pump();
            Check(vm.SettingsOpen, "the settings fixture did not open the page");
            Check(vm.Settings.ShowModelConfiguration, "the settings fixture did not select the model section");

            ShellScenarios.Apply(vm, "dialog-incoming");
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.IncomingDecision,
                "the dialog fixture did not open the decision dialog");
        });

        Test("dialog_origin_decides_what_confirm_means", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            // from a note: "let AI handle it" asks the assistant; it neither confirms nor rewrites the note
            var note = shell.Cards[2].Items[0];
            note.Command!.Execute(note);
            Pump();
            shell.Dialog.Buttons.First(button => button.Text == Localizer.Get("Dialog.AiHandle"))
                .Command.Execute(null);
            Pump();
            shell.Dialog.ComposerText = "turn this into a plan";
            shell.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
            Pump();
            PumpConfirmation(shell);

            Check(source.Confirmed.Count == 0, "a note flow was reported as an incoming confirmation");
            Check(source.Edited.Count == 0 && shell.Cards[2].Items[0].Title == "A note", "asking the AI must leave the note as it is");
            Check(!shell.Dialog.IsOpen, "the dialog stayed open");
            Check(shell.AssistantOpen && shell.Chat.Any(m => m.Role == ChatRole.User
                && m.Text.Contains("turn this into a plan", StringComparison.Ordinal) && m.Text.Contains("A note", StringComparison.Ordinal)),
                "the instruction and the note did not reach the assistant");

            // and cancelling leaves the source untouched
            var incoming = shell.Cards[1].Items[0];
            incoming.Command!.Execute(incoming);
            Pump();
            shell.Dialog.CancelCommand.Execute(null);
            Pump();
            Check(!shell.Dialog.IsOpen, "cancel did not close the dialog");
            Check(source.Confirmed.Count == 0 && source.Ignored.Count == 0,
                "cancel reported a decision to the data source");
        });

        Test("a_refused_confirmation_leaves_the_board_untouched", (_, _) =>
        {
            var source = new RefusingSource();
            var shell = new ShellViewModel(source);
            Pump();

            var planBefore = shell.Cards[0].Items.Count;
            var lineBefore = shell.Today.Items.Count;
            var pending = shell.Cards[1].Items[0];

            pending.Command!.Execute(pending);
            Pump();
            shell.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
            Pump();
            PumpConfirmation(shell);

            Check(!shell.Dialog.IsOpen, "the dialog stayed open after a refused write");
            Check(shell.Cards[0].Items.Count == planBefore, "a refused write still created a plan row");
            Check(shell.Today.Items.Count == lineBefore, "a refused write still added a reminder");
            Check(shell.Cards[1].Items.Count == 1, "a refused write removed the incoming item");
            Check(shell.Toast.Contains("refused"), $"the refusal was not surfaced: '{shell.Toast}'");
        });

        // ---- the data-source seam (what the runnable sample plugs into) ----
        Test("shell_actions_reach_the_data_source", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            Check(shell.Cards[1].Items.Count == 1, "the pending card did not come from the source");
            var item = shell.Cards[1].Items[0];

            item.Command!.Execute(item);
            Pump();
            shell.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
            Pump();
            PumpConfirmation(shell);
            Check(source.Confirmed.Count == 1, "confirm did not reach the data source");
            Check(source.Confirmed[0].Ref == "p1", "the wrong item was confirmed");

            var note = shell.Cards[2].Items[0];
            note.Command!.Execute(note);
            Pump();
            shell.Dialog.Buttons.First(button => button.Text == Localizer.Get("Dialog.Edit"))
                .Command.Execute(null);
            Pump();
            shell.Dialog.EditorText = "edited";
            shell.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
            Pump();
            PumpConfirmation(shell);
            Check(source.Edited.Count == 1 && source.Edited[0].Text == "edited",
                "editing did not reach the data source");
        });

        // ---- reminder line: normal vs urgent ----
        Test("reminder_line_marks_todays_urgent_items", (vm, _) =>
        {
            Check(vm.Today.Items.Any(item => item.Urgent), "no urgent reminder in the seeds");
            Check(vm.Today.Items.Any(item => !item.Urgent), "no ordinary reminder in the seeds");
        });

        // ---- incoming item flow: confirm / ignore / more options ----
        Test("incoming_item_confirm_moves_it_into_the_plan_and_the_line", (vm, _) =>
        {
            var pending = vm.Cards[1];
            var item = pending.Items[0];
            var planBefore = vm.Cards[0].Items.Count;
            var lineBefore = vm.Today.Items.Count;

            item.Command!.Execute(item);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.IncomingDecision,
                "clicking an incoming item did not open the decision dialog");

            var confirm = vm.Dialog.Buttons.First(button => button.Primary);
            confirm.Command.Execute(null);
            Pump();
            PumpConfirmation(vm);

            Check(!vm.Dialog.IsOpen, "the dialog stayed open after confirming");
            Check(!pending.Items.Contains(item), "the confirmed item stayed in the pending card");
            // design 12 (F9, F12): nothing is added by hand; the sample calendar has it on its day (today + 3),
            // read again; the reminder list changes only for today or tomorrow, so not here
            Check(vm.Cards[0].Items.Count == planBefore + 1 && vm.Cards[0].Items.Any(i => i.Title == (item.Heading ?? item.Title)),
                "the plan card does not show the confirmed item from the data");
            // the first sample card is mail 01: its exam on today + 6 (design 11, 6.7)
            vm.Calendar.ShowDay(DateTime.Today.AddDays(6), string.Empty);
            Check(vm.Calendar.DayRows.Any(r => r.Title == (item.Heading ?? item.Title)), "the confirmed item is not on its calendar day");
            Check(vm.Today.Items.Count == lineBefore, "the reminder list grew by a row made up by hand");
        });

        Test("incoming_item_ignore_asks_first", (vm, _) =>
        {
            var pending = vm.Cards[1];
            var item = pending.Items[0];

            item.Command!.Execute(item);
            Pump();
            var ignore = vm.Dialog.Buttons.First(button => !button.Primary
                && button.Text == Localizer.Get("Dialog.Ignore"));
            ignore.Command.Execute(null);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.IgnoreConfirm,
                "ignore must ask for confirmation first");
            Check(pending.Items.Contains(item), "the item was removed before the confirmation");

            var yes = vm.Dialog.Buttons.First(button => button.Primary);
            yes.Command.Execute(null);
            Pump();
            Check(!vm.Dialog.IsOpen, "the dialog stayed open after ignoring");
            Check(!pending.Items.Contains(item), "the ignored item is still in the pending card");
        });

        // ---- proposal UC10: confirm, edit or reject a pending item ----
        static (ShellViewModel Shell, ShellWindow Window) PendingShell(RecordingSource source)
        {
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            var item = shell.Cards[1].Items[0];
            item.Command!.Execute(item);
            Pump();
            return (shell, window);
        }

        static void Press(ShellViewModel shell, string key)
        {
            shell.Dialog.Buttons.First(b => b.Text == Localizer.Get(key)).Command.Execute(null);
            Pump();
        }

        Test("pending_item_edit_changes_what_will_be_written", (_, _) =>
        {
            var source = new RecordingSource();
            var (shell, window) = PendingShell(source);
            try
            {
                Press(shell, "Dialog.Revise");
                Check(shell.Dialog.Kind == DialogKind.PendingEdit && shell.Dialog.Form is { SharesDate: true, ShowEvent: true, ShowDue: false },
                    "the edit form did not open with one date for the event and its deadline");
                var title = window.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ReviseTitle");
                Check(title.IsEffectivelyVisible && title.Text == "Incoming item", "the form does not start from the item");
                title.Text = "Moved test";
                var date = window.GetVisualDescendants().OfType<CalendarDatePicker>().First(d => d.Name == "ReviseDate");
                date.SelectedDate = DateTime.Today.AddDays(5);
                window.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ReviseStart").Text = "14:00";
                Press(shell, "Revise.Save");

                var saved = source.Revisions.Single();
                Check(saved is { Title: "Moved test", Start: "14:00", End: "17:00" } && saved.Date == DateTime.Today.AddDays(5)
                    && saved.Due == DateTime.Today.AddDays(5), "the typed values did not reach the source");
                Check(source.Confirmed.Count == 0, "saving the edit must not confirm");
                Check(shell.Dialog.Kind == DialogKind.IncomingDecision && shell.Cards[1].Items[0].Title == "Moved test",
                    "the decision is not shown again with the corrected values");
                Press(shell, "Dialog.Confirm");
                PumpConfirmation(shell);
                Check(source.Confirmed.Count == 1 && !shell.Dialog.IsOpen, "confirm after the edit did not go through");
            }
            finally
            {
                window.Close();
            }
        });

        Test("pending_row_edit_button_opens_the_form_for_that_row", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var button = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "RowRevise" && b.IsEffectivelyVisible);
                Check(button is not null, "the pending row has no edit button");
                button!.Command!.Execute(button.CommandParameter);
                Pump();
                Check(shell.Dialog.Kind == DialogKind.PendingEdit && shell.Dialog.Form?.Title == "Incoming item",
                    "the row's edit button did not open its form");
                Press(shell, "Revise.Back");
                Check(shell.Dialog.Kind == DialogKind.IncomingDecision, "back must show the decision");
            }
            finally
            {
                window.Close();
            }
        });

        Test("a_row_with_nothing_to_edit_shows_no_edit_button", (_, _) =>
        {
            var shell = new ShellViewModel(new RecordingSource { Draft = null });
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                Check(!window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "RowRevise" && b.IsEffectivelyVisible),
                    "a row that cannot be edited offers editing");
            }
            finally
            {
                window.Close();
            }
        });

        Test("pending_item_edit_refused_or_cancelled_writes_nothing", (_, _) =>
        {
            var source = new RecordingSource { RefuseRevision = "the end must be later" };
            var (shell, window) = PendingShell(source);
            try
            {
                Press(shell, "Dialog.Revise");
                Press(shell, "Revise.Save");
                Check(shell.Dialog.Kind == DialogKind.PendingEdit && shell.Dialog.Form!.Error == "the end must be later",
                    "a refused edit must stay open with the reason");
                var shown = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ReviseError");
                Check(shown.IsEffectivelyVisible, "the reason is not on screen");
                Press(shell, "Revise.Back");
                Check(shell.Dialog.Kind == DialogKind.IncomingDecision && source.Revisions.Count == 0 && source.Confirmed.Count == 0,
                    "back must return to the decision without writing");
                Press(shell, "Dialog.Revise");
                shell.Dialog.CancelCommand.Execute(null);
                Pump();
                Check(!shell.Dialog.IsOpen && source.Revisions.Count == 0 && source.Confirmed.Count == 0, "Esc must close without writing");
            }
            finally
            {
                window.Close();
            }
        });

        Test("an_item_with_nothing_to_edit_has_no_edit_button", (_, _) =>
        {
            var source = new RecordingSource { Draft = null };
            var (shell, window) = PendingShell(source);
            try
            {
                Check(shell.Dialog.Buttons.Select(b => b.Text).SequenceEqual([Localizer.Get("Dialog.Confirm"), Localizer.Get("Dialog.Ignore")]),
                    "an item without editable fields must only be confirmed or ignored");
            }
            finally
            {
                window.Close();
            }
        });

        // ---- note flow: edit or let AI handle it ----
        Test("note_click_offers_edit_or_ai", (vm, _) =>
        {
            var note = vm.Cards[2];
            var item = note.Items[0];

            item.Command!.Execute(item);
            Pump();
            Check(vm.Dialog.Kind == DialogKind.NoteChoice, "clicking the note did not open the choice dialog");
            Check(vm.Dialog.Buttons.Any(button => button.Text == Localizer.Get("Dialog.Edit")), "no edit button");
            Check(vm.Dialog.Buttons.Any(button => button.Text == Localizer.Get("Dialog.AiHandle")), "no AI button");
        });

        Test("note_edit_saves_the_new_text", (vm, _) =>
        {
            var note = vm.Cards[2];
            var item = note.Items[0];

            item.Command!.Execute(item);
            Pump();
            vm.Dialog.Buttons.First(button => button.Text == Localizer.Get("Dialog.Edit"))
                .Command.Execute(null);
            Pump();
            Check(vm.Dialog.Kind == DialogKind.NoteEdit, "edit did not open the editor");
            Check(vm.Dialog.ShowEditor, "the editor is not visible");

            vm.Dialog.EditorText = "rewritten note";
            vm.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
            Pump();
            PumpConfirmation(vm);
            Check(!vm.Dialog.IsOpen, "the editor stayed open after saving");
            Check(item.Title == "rewritten note", "the note text was not updated");
        });

        Test("note_ai_handle_opens_the_composer", (vm, _) =>
        {
            var item = vm.Cards[2].Items[0];
            item.Command!.Execute(item);
            Pump();
            vm.Dialog.Buttons.First(button => button.Text == Localizer.Get("Dialog.AiHandle"))
                .Command.Execute(null);
            Pump();
            Check(vm.Dialog.Kind == DialogKind.Composer, "AI handle did not open the composer");
            Check(vm.Dialog.ComposerText == item.Title, "the composer should start from the note text");
        });

        // ---- calendar window ----
        Test("calendar_opens_from_the_week_strip", (vm, w) =>
        {
            // v2: the calendar is a page; a day column of the strip switches to it
            Check(!vm.IsCalendarPage, "the app must not start on the calendar page");

            var dateButton = w.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.Classes.Contains("dayColumn"));
            Check(dateButton is not null, "the week strip has no clickable day");

            dateButton!.Command!.Execute(dateButton.CommandParameter);
            Pump();
            Check(vm.IsCalendarPage && vm.Calendar.IsOpen, "the date did not open the calendar page");
            Check(!vm.Calendar.IsVisible, "the floating window must stay hidden when the calendar is a page");

            var today = DateTime.Today;
            Check(vm.Calendar.Year == today.Year && vm.Calendar.Month == today.Month,
                $"the calendar opened on {vm.Calendar.Year}-{vm.Calendar.Month}, expected {today.Year}-{today.Month}");
            Check(vm.Calendar.Weeks.Count == 6, $"expected 6 week rows, got {vm.Calendar.Weeks.Count}");
            Check(vm.Calendar.Weeks.All(week => week.Days.Count == 7), "every week row must hold 7 cells");
            Check(vm.Calendar.Weeks.SelectMany(week => week.Days).Any(day => day.IsToday),
                "today must be marked in the grid");
            Check(vm.Calendar.Weeks.SelectMany(week => week.Days).Count(day => day.InMonth) is >= 28 and <= 31,
                "the shown month must contribute 28..31 days");
        });

        Test("calendar_minimise_restore_and_close", (vm, _) =>
        {
            vm.Calendar.Open();
            Pump();
            var expanded = vm.Calendar.WindowHeight;
            Check(expanded > 200, $"expanded height looks wrong: {expanded}");
            Check(vm.Calendar.BodyVisible, "the body should be visible when open");

            vm.Calendar.ToggleMinimizeCommand.Execute(null);
            Pump();
            Check(vm.Calendar.IsMinimized && !vm.Calendar.BodyVisible, "minimise did not hide the body");
            Check(vm.Calendar.WindowHeight < expanded, "the minimised window must be shorter");

            vm.Calendar.ToggleMinimizeCommand.Execute(null);
            Pump();
            Check(!vm.Calendar.IsMinimized && vm.Calendar.BodyVisible, "restore did not bring the body back");

            vm.Calendar.CloseCommand.Execute(null);
            Pump();
            Check(!vm.Calendar.IsVisible, "close did not hide the window");
        });

        Test("calendar_month_and_year_navigation", (vm, _) =>
        {
            vm.Calendar.Open();
            Pump();
            var year = vm.Calendar.Year;
            var month = vm.Calendar.Month;

            vm.Calendar.NextMonthCommand.Execute(null);
            Pump();
            Check(vm.Calendar.Month == (month == 12 ? 1 : month + 1), "next month is wrong");
            Check(vm.Calendar.Year == (month == 12 ? year + 1 : year), "the year must roll over in December");

            vm.Calendar.PreviousMonthCommand.Execute(null);
            Pump();
            Check(vm.Calendar.Year == year && vm.Calendar.Month == month, "previous month did not come back");

            vm.Calendar.NextYearCommand.Execute(null);
            Pump();
            Check(vm.Calendar.Year == year + 1, "next year is wrong");
            vm.Calendar.PreviousYearCommand.Execute(null);
            Pump();
            Check(vm.Calendar.Year == year, "previous year did not come back");

            // the grid follows the month: the first in-month cell is day 1
            var firstInMonth = vm.Calendar.Weeks.SelectMany(week => week.Days).First(day => day.InMonth);
            Check(firstInMonth.Number == "1", $"first in-month cell should be 1, got {firstInMonth.Number}");
        });

        // v2: the calendar is a page and does not move; the floating mode keeps its clamping
        Test("calendar_page_has_no_window_chrome_and_floating_mode_still_clamps", (vm, w) =>
        {
            vm.Navigate(NavPage.Calendar);
            Pump();

            // the page is not a window: nothing to drag, minimise or close
            Check(!vm.Calendar.IsVisible, "the floating window is showing behind the calendar page");
            Check(!w.GetVisualDescendants().OfType<Grid>()
                    .Any(g => g.Name == "CalendarTitleBar" && g.IsEffectivelyVisible),
                "the calendar page still shows a window title bar");
            Check(w.GetVisualDescendants().OfType<Grid>().Any(g => g.Name == "CalendarRoot" && g.IsEffectivelyVisible),
                "the calendar page is not on screen");

            // floating mode: it cannot leave the canvas
            vm.Calendar.SetEmbedded(false);
            vm.Calendar.MoveTo(-500, -500);
            Pump();
            Check(Math.Abs(vm.Calendar.X) < 0.01 && Math.Abs(vm.Calendar.Y) < 0.01, "the window escaped the top-left corner");
            vm.Calendar.MoveTo(5000, 5000);
            Pump();
            Check(vm.Calendar.X <= 1280 - vm.Calendar.WindowWidth + 0.01, "the window escaped the right edge");
            vm.Calendar.SetEmbedded(true);
        });

        // ---- calendar page (visual unification): a month that reads like a calendar ----
        Test("calendar_page_shows_entry_titles_in_the_month", (vm, w) =>
        {
            vm.Navigate(NavPage.Calendar);
            Pump();
            var cal = vm.Calendar;
            var days = cal.Weeks.SelectMany(week => week.Days).ToList();

            var today = days.First(d => d.IsToday);
            // today has the sample entry and the sample task due today: the deadline first (design 12, R4)
            Check(today.Chips.Count == 2 && today.EntryCount == 2 && today.Chips[0].IsDeadline, "today's cell does not show its entry and deadline");
            var busy = days.First(d => d.Date.Date == DateTime.Today.AddDays(5));
            Check(busy.EntryCount == 3 && busy.Chips.Count == CalendarDay.MaxChips && busy.HasMore && busy.MoreText == "+1",
                "a day with more entries than fit must show the first titles and a +N");
            var free = days.First(d => d.Date.Date == DateTime.Today.AddDays(2));
            Check(free.Chips.Count == 0 && !free.HasMore && !free.HasEntries, "a free day must stay empty");

            var cells = w.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("dayCell") && b.IsEffectivelyVisible).ToList();
            Check(cells.Count == 42, $"expected 42 day cells on screen, got {cells.Count}");
            Check(cells.All(c => c.Bounds.Width >= 36 && c.Bounds.Height >= 36), "a day cell is too small to click");
            Check(cells.Count(c => c.Classes.Contains("selected")) == 1, "exactly one day is selected");
            var heights = cells.Select(c => Math.Round(c.Bounds.Height)).Distinct().ToList();
            Check(heights.Count == 1, "the week rows are not the same height");

            var heading = w.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "CalendarHeading");
            Check(heading.Text == cal.HeaderTitle
                  && cal.HeaderTitle.Contains(DateTime.Today.Year.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                $"the heading should name the month and year, got '{heading.Text}'");

            // nothing of the page may sit under the ask pill
            var pill = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AskPill");
            var month = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "MonthCard");
            var monthBottom = month.TranslatePoint(new Point(0, month.Bounds.Height), w)!.Value.Y;
            var pillTop = pill.TranslatePoint(new Point(0, 0), w)!.Value.Y;
            Check(monthBottom < pillTop, $"the month ({monthBottom:F0}) runs under the ask pill ({pillTop:F0})");
        });

        Test("calendar_page_moves_by_month_and_comes_back_to_today", (vm, w) =>
        {
            vm.Navigate(NavPage.Calendar);
            Pump();
            var cal = vm.Calendar;
            var before = cal.HeaderTitle;

            var next = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "CalendarNext");
            next.Command!.Execute(next.CommandParameter);
            next.Command!.Execute(next.CommandParameter);
            Pump();
            var expected = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(2);
            Check(cal.Year == expected.Year && cal.Month == expected.Month, "next did not move two months ahead");
            Check(cal.HeaderTitle != before, "the heading did not follow the month");

            cal.SelectDay(expected.AddDays(9));
            var back = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "CalendarToday");
            back.Command!.Execute(back.CommandParameter);
            Pump();
            Check(cal.Year == DateTime.Today.Year && cal.Month == DateTime.Today.Month, "today did not return to this month");
            Check(cal.SelectedDate == DateTime.Today, "today did not select today");
            Check(cal.Weeks.SelectMany(week => week.Days).Single(d => d.IsSelected).IsToday, "the selected cell is not today");
            Check(cal.HeaderTitle == before, "the heading did not come back");
        });

        Test("calendar_page_adds_from_the_day_panel", (vm, w) =>
        {
            vm.Navigate(NavPage.Calendar);
            Pump();
            var cal = vm.Calendar;
            var day = DateTime.Today.AddDays(2);
            cal.SelectDay(day);
            Pump();

            var title = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "EntryTitleBox");
            title.Text = "Tutorial";
            Pump();
            var save = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "EntrySave");
            Check(save.Bounds.Height >= 36, "the save button is under 36 high");
            save.Command!.Execute(save.CommandParameter);
            Pump();

            Check(cal.DayEntries.Count == 1 && cal.DayEntries[0].Title == "Tutorial", "the form did not add the entry");
            var cell = cal.Weeks.SelectMany(week => week.Days).First(d => d.Date.Date == day);
            Check(cell.Chips.Count == 1 && cell.Chips[0].Title == "Tutorial", "the month cell does not show the new entry");
            Check(vm.Strip[2].Count == 1, "the today page's strip did not follow");

            // delete: the first press arms and says so in words, the second deletes
            var row = cal.DayEntries[0];
            row.DeleteCommand.Execute(null);
            Pump();
            var list = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "DayEntriesList");
            var danger = list.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.Classes.Contains("danger") && b.IsEffectivelyVisible);
            Check(danger is not null && (string?)danger!.Content == row.DeleteText, "the armed delete is not shown as a worded button");
            danger!.Command!.Execute(danger.CommandParameter);
            Pump();
            Check(cal.DayEntries.Count == 0, "the second press did not delete");
        });

        Test("calendar_page_goes_compact_beside_the_assistant", (vm, w) =>
        {
            vm.Navigate(NavPage.Calendar);
            Pump();
            Grid Root() => w.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "CalendarRoot");
            Check(!Root().Classes.Contains("compact"), "the month should show titles at full width");

            vm.ToggleAssistantCommand.Execute(null);
            Pump();
            Pump();
            Check(Root().Classes.Contains("compact"), "a narrow month must switch to counts");
            var cells = w.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("dayCell") && b.IsEffectivelyVisible).ToList();
            Check(cells.Count == 42 && cells.All(c => c.Bounds.Width >= 36), "compact day cells are too small to click");

            vm.ToggleAssistantCommand.Execute(null);
            Pump();
            Pump();
            Check(!Root().Classes.Contains("compact"), "the month did not go back to titles");
        });

        // ---- study page: recent documents and the weak-point map (plan, "学习页方案") ----
        Test("study_lists_recent_documents_newest_first", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            var study = vm.Study;

            Check(study.HasDocuments && !study.IsEmpty, "the demo has a reading record");
            Check(study.Documents.Count == 3, $"expected 3 documents, got {study.Documents.Count}");
            Check(study.Documents[0].Path == DemoShellDataSource.DemoSadPath
                  && study.Documents[1].Path == DemoShellDataSource.DemoPlanPath
                  && study.Documents[2].Path == DemoShellDataSource.DemoObPath,
                "documents must be listed by when they were last opened, newest first");
            Check(study.Summary == string.Format(Localizer.Get("Study.Summary"), 3, 9), $"wrong summary '{study.Summary}'");

            var first = study.Documents[0];
            // the demo's newest document is "now - 40 minutes": just after midnight that is yesterday
            var detailToday = string.Format(Localizer.Get("Study.Doc.Detail"), 24, 12, Localizer.Get("Study.Today"), 7);
            var detailYesterday = string.Format(Localizer.Get("Study.Doc.Detail"), 24, 12, Localizer.Get("Study.Yesterday"), 7);
            Check(first.Detail == detailToday || first.Detail == detailYesterday,
                $"wrong detail line '{first.Detail}'");
            Check(first.IsSelected && study.Selected == first, "the newest document is selected at first");

            var list = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "StudyDocList");
            var rows = list.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("docRow")).ToList();
            Check(rows.Count == 3 && rows.Count(r => r.Classes.Contains("selected")) == 1, "one row per document, one selected");
            var buttons = list.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
            Check(buttons.All(b => b.Bounds.Height >= 36), "a button in the document list is under 36 high");
            Check(w.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "StudyEmpty").IsVisible == false,
                "the empty state shows although there are documents");
        });

        Test("study_map_has_a_square_per_page_in_three_shades", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            var study = vm.Study;

            Check(study.Cells.Count == 24, $"one square per page: expected 24, got {study.Cells.Count}");
            StudyPageCell Cell(int page) => study.Cells[page - 1];
            Check(!Cell(1).IsAsked && !Cell(1).IsHot, "page 1 was never asked about");
            Check(Cell(3).IsAsked && !Cell(3).IsHot, "page 3 was asked about once");
            Check(Cell(12).IsHot && Cell(18).IsHot, "pages asked about twice or more are dark");

            var map = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "StudyMap");
            var squares = map.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("pageCell")).ToList();
            Check(squares.Count == 24, $"expected 24 squares on screen, got {squares.Count}");
            Check(squares.All(b => b.Bounds.Width >= 40 && b.Bounds.Height >= 40), "a page square is under 40");
            Check(squares.Count(b => b.Classes.Contains("hot")) == 2 && squares.Count(b => b.Classes.Contains("asked")) == 2,
                "the shades on screen do not match the counts");

            Avalonia.Media.Color Fill(Button b) =>
                ((Avalonia.Media.ISolidColorBrush)b.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>()
                    .First(p => p.Name == "PART_ContentPresenter").Background!).Color;
            var hot = Fill(squares[11]);
            var asked = Fill(squares[2]);
            var none = Fill(squares[0]);
            Check(hot != asked && asked != none && hot != none, "the three shades are not three colours");

            // most-asked pages under the map: most first, then the latest
            Check(study.HotPages.Select(h => h.Page).SequenceEqual(new[] { 12, 18, 13 }),
                $"wrong most-asked pages: {string.Join(",", study.HotPages.Select(h => h.Page))}");
            Check(study.HotPages[0].LastQuestion == string.Format(Localizer.Get("Study.Hot.Last"), Localizer.Get("Demo.Study.Q1")),
                "the most-asked page must show the latest question asked there");
            Check(study.MapCaption.Contains(study.Selected!.Title), "the caption does not name the document");
        });

        Test("study_selecting_a_document_switches_the_map", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            var study = vm.Study;

            study.Documents[1].SelectCommand.Execute(null);
            Pump();
            Check(study.Selected?.Path == DemoShellDataSource.DemoPlanPath, "selecting did not switch the document");
            Check(study.Documents.Count(d => d.IsSelected) == 1 && study.Documents[1].IsSelected, "the row highlight did not follow");
            Check(study.Cells.Count == DemoReaderService.DefaultPages && study.HotPages.Single().Page == 6,
                "the map does not show the second document");

            study.Documents[2].SelectCommand.Execute(null);
            Pump();
            Check(study.Cells.Count == 18 && study.HotPages.Count == 0 && study.SelectedHasNoQuestions,
                "a document without questions must show its pages and the no-questions line");
            var empty = w.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "StudyMapEmpty");
            Check(empty.IsEffectivelyVisible, "the no-questions line is not shown");
        });

        Test("study_square_opens_the_reader_at_that_page", (vm, _) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();

            vm.Study.Cells[17].OpenCommand.Execute(null);
            Pump();
            Check(vm.Reader.IsOpen, "the square did not open the reader");
            Check(vm.Reader.CurrentPage == 18, $"the reader opened on page {vm.Reader.CurrentPage}, expected 18");
            Check(vm.Reader.PageCount == 24 && vm.Reader.Title == Localizer.Get("Demo.Study.Doc1"),
                "the reader opened another document");
            Check(vm.Reader.DocumentPath == DemoShellDataSource.DemoSadPath, "the reader does not know which file is open");
        });

        Test("study_continue_returns_to_the_last_page_and_remembers_the_next", (vm, _) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();

            vm.Study.Documents[1].ContinueCommand.Execute(null);
            Pump();
            Check(vm.Reader.IsOpen && vm.Reader.CurrentPage == 3, $"continue opened page {vm.Reader.CurrentPage}, expected 3");

            vm.Reader.NextPageCommand.Execute(null);
            vm.Reader.NextPageCommand.Execute(null);
            Pump();
            vm.Reader.CloseCommand.Execute(null);
            Pump();

            var plan = vm.Study.Documents.First(d => d.Path == DemoShellDataSource.DemoPlanPath);
            Check(plan.Document.LastPage == 5, $"the last page was not remembered: {plan.Document.LastPage}");
            Check(vm.Study.Documents[0] == plan, "the document just read must move to the top");
            Check(vm.Study.Selected == plan, "the document just read must be the one shown on the map");
            Check(plan.Detail.Contains(Localizer.Get("Study.Today")), "the detail line does not say it was read today");
        });

        Test("study_counts_a_question_asked_in_the_reader", (vm, _) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            Check(!vm.Study.Cells[4].IsAsked, "page 5 starts without questions");

            vm.Study.Cells[4].OpenCommand.Execute(null);
            Pump();
            vm.Reader.SelectRectangle(0.10, 0.18, 0.78, 0.36);
            vm.Reader.Question = "What is a stakeholder?";
            vm.Reader.AskAsync().GetAwaiter().GetResult();
            Pump();

            Check(vm.Study.Summary == string.Format(Localizer.Get("Study.Summary"), 3, 10), $"the count did not go up: '{vm.Study.Summary}'");
            var cell = vm.Study.Cells[4];
            Check(cell.Count == 1 && cell.IsAsked, "page 5 is not marked as asked about");
            Check(vm.Study.HotPages.All(h => h.Page != 5) || vm.Study.HotPages.Any(h => h.LastQuestion.Contains("stakeholder")),
                "a listed page shows another question");

            // the record keeps the question, never the answer
            var data = (IShellDataSource)typeof(ShellViewModel)
                .GetField("_source", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .GetValue(vm)!;
            var stored = data.StudyQuestions(DemoShellDataSource.DemoSadPath).Last();
            Check(stored.Page == 5 && stored.Question == "What is a stakeholder?", "the question was not stored with its page");
            Check(!stored.Question.Contains(Localizer.Get("Demo.Reader.Answer")[..10]), "the AI's answer was stored");
        });

        Test("study_records_a_document_opened_from_the_file_picker", (vm, _) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            vm.Reader.OpenPreview("my-notes.pdf");
            Pump();
            vm.Reader.CloseCommand.Execute(null);
            Pump();

            Check(vm.Study.Documents.Count == 4, $"the new document was not recorded ({vm.Study.Documents.Count})");
            var added = vm.Study.Documents[0];
            Check(added.Path == "my-notes.pdf" && added.Document.PageCount == DemoReaderService.DefaultPages && added.Document.LastPage == 1,
                "the new document has the wrong page count or last page");
            Check(vm.Study.Selected == added && vm.Study.SelectedHasNoQuestions, "the new document should be shown, without questions");
        });

        Test("study_remove_takes_two_presses_and_drops_the_questions", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            var row = vm.Study.Documents[0];

            row.ForgetCommand.Execute(null);
            Pump();
            Check(vm.Study.Documents.Count == 3 && row.ForgetArmed, "the first press must only arm");
            var armed = w.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.Classes.Contains("danger") && b.IsEffectivelyVisible);
            Check(armed is not null && (string?)armed.Content == Localizer.Get("Study.Forget.Confirm"),
                "the armed remove is not shown as a worded button");

            row.ForgetCommand.Execute(null);
            Pump();
            Check(vm.Study.Documents.Count == 2 && vm.Study.Documents.All(d => d.Path != DemoShellDataSource.DemoSadPath),
                "the second press did not remove the document");
            Check(vm.Study.Summary == string.Format(Localizer.Get("Study.Summary"), 2, 2), $"its questions were not dropped: '{vm.Study.Summary}'");
            Check(vm.Study.Selected?.Path == DemoShellDataSource.DemoPlanPath, "the next document should be shown");
        });

        Test("study_without_a_record_shows_how_to_start", (_, _) =>
        {
            var shell = new ShellViewModel(new RecordingSource());
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            try
            {
                shell.Navigate(NavPage.Study);
                Pump();

                Check(shell.Study.IsEmpty && shell.Study.Documents.Count == 0, "a source without a record must be empty");
                var empty = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "StudyEmpty");
                Check(empty.IsEffectivelyVisible, "the empty state is not shown");
                var open = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "StudyEmptyOpen");
                Check(open.IsEffectivelyVisible && open.Bounds.Height >= 36, "the empty state has no usable open button");
                Check(!window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "StudyDocsCard").IsEffectivelyVisible,
                    "the document list shows although there is nothing in it");
                Check(!window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "StudySummary").IsEffectivelyVisible,
                    "a summary of nothing is shown");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("study_says_when_a_document_cannot_be_opened", (_, _) =>
        {
            var source = new RecordingSource();
            source.StudyDocs.Add(new StudyDocument("moved.pdf", "Moved away", 10, 4, DateTime.Now, 0));
            source.Reader.OpenFailure = "the file is not there";
            var shell = new ShellViewModel(source);
            Pump();

            shell.Study.Documents[0].ContinueCommand.Execute(null);
            Pump();
            Check(!shell.Reader.IsOpen, "a failed open must not show the reader");
            Check(shell.Study.HasMessage && shell.Study.Message.Contains("the file is not there"),
                $"the failure was not said on the study page: '{shell.Study.Message}'");
        });

        Test("study_page_stays_clear_of_the_ask_pill", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            var pill = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AskPill");
            var pillTop = pill.TranslatePoint(new Point(0, 0), w)!.Value.Y;
            foreach (var name in new[] { "StudyDocsCard", "StudyMapCard" })
            {
                var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == name);
                var bottom = card.TranslatePoint(new Point(0, card.Bounds.Height), w)!.Value.Y;
                Check(bottom < pillTop, $"{name} ({bottom:F0}) runs under the ask pill ({pillTop:F0})");
            }

            var hot = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "StudyHotList")
                .GetVisualDescendants().OfType<Button>().ToList();
            // 「练这一页」 (design 47, 3-1) is not offered for now: its button is in the row and not to be seen
            Check(hot.Count == 6 && hot.Where(b => b.IsEffectivelyVisible).ToList() is { Count: 3 } rows && rows.All(b => b.Name != "StudyPractisePage" && b.Bounds.Height >= 36),
                "the most-asked pages are not three usable rows");
        });

        // ---- before flagged text goes to the cloud (plan C2/C3/C10) ----
        Test("outbound_dialog_shows_each_place_before_and_after_and_returns_the_answer", (vm, w) =>
        {
            var prompt = new OutboundPrompt("https://api.example-cloud.com/v1",
            [
                new OutboundSpot("student_id", "…my id is 98765432, please…", "…my id is [STUDENT_ID], please…"),
                new OutboundSpot("email", "…write to ali@student.example.edu…", "…write to [EMAIL]…"),
            ], "my id is 98765432, please check. write to ali@student.example.edu", "my id is [STUDENT_ID], please check. write to [EMAIL]");

            var answer = vm.Outbound.AskAsync(prompt);
            Pump();
            var overlay = w.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "OutboundOverlay");
            Check(vm.Outbound.IsOpen && overlay.IsEffectivelyVisible, "the question is not on screen");
            Check(vm.Outbound.Summary.Contains("api.example-cloud.com") && vm.Outbound.Summary.Contains("2"),
                $"the summary must name where it goes and how many places: '{vm.Outbound.Summary}'");
            Check(vm.Outbound.Spots.Count == 2 && vm.Outbound.Spots[0].KindLabel == Localizer.Get("Privacy.Kind.student_id"),
                "each place needs its kind in words");

            var list = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "OutboundSpots");
            var texts = list.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Check(texts.Contains("…my id is 98765432, please…") && texts.Contains("…my id is [STUDENT_ID], please…"),
                "the place is not shown both as written and redacted");

            Button Named(string name) => w.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
            var buttons = new[] { Named("OutboundCancel"), Named("OutboundOriginal"), Named("OutboundRedacted") };
            Check(buttons.All(b => b.IsEffectivelyVisible && b.Bounds.Height >= 36), "an answer button is missing or under 36 high");
            Check(Named("OutboundRedacted").Classes.Contains("filled"), "sending the redacted version must be the main action");

            // the redacted version is the default answer, not the original
            Named("OutboundRedacted").Command!.Execute(null);
            Pump();
            Check(answer.IsCompleted && answer.Result == OutboundAnswer.SendRedacted && !vm.Outbound.IsOpen,
                "send redacted did not answer and close");

            var second = vm.Outbound.AskAsync(prompt);
            Named("OutboundOriginal").Command!.Execute(null);
            var third = vm.Outbound.AskAsync(prompt);
            Named("OutboundCancel").Command!.Execute(null);
            Pump();
            Check(second.Result == OutboundAnswer.SendOriginal && third.Result == OutboundAnswer.Cancel, "the other two answers are wrong");
        });

        Test("outbound_dialog_can_show_everything_and_follows_the_language", (vm, w) =>
        {
            var prompt = new OutboundPrompt("stub://cloud",
                Enumerable.Range(1, 8).Select(i => new OutboundSpot("phone", $"call 01{i}-555 0000", "call [PHONE]")).ToList(),
                "the whole text as written", "the whole text redacted");
            _ = vm.Outbound.AskAsync(prompt);
            Pump();

            Check(vm.Outbound.Spots.Count == OutboundConsentViewModel.MaxSpotsShown && vm.Outbound.HasMore,
                "a long list must be cut and say how many more");
            Check(vm.Outbound.MoreText == string.Format(Localizer.Get("Privacy.More"), 2), $"wrong 'more' line: {vm.Outbound.MoreText}");

            vm.Outbound.ToggleFullCommand.Execute(null);
            Pump();
            var full = w.GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Check(full.Contains("the whole text as written") && full.Contains("the whole text redacted"), "the full texts are not shown side by side");
            Check(vm.Outbound.FullToggleText == Localizer.Get("Privacy.HideAll"), "the toggle does not say how to hide");

            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            Pump();
            Check(vm.Outbound.Spots[0].KindLabel == "电话" && vm.Outbound.FullToggleText == Localizer.Get("Privacy.HideAll")
                  && vm.Outbound.Summary.Contains("可能敏感"), "the open question did not follow the language");
            Check(new OutboundSpotRow(new OutboundSpot("made_up_kind", "a", "b")).KindLabel == "made_up_kind",
                "an unknown kind must fall back to its own name");
            vm.Outbound.CancelCommand.Execute(null);
        });

        Test("shell_hands_the_question_to_the_data_source", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Check(source.Consent is not null, "the shell did not hand over how to ask before sending");

            var pending = source.Consent!(new OutboundPrompt("stub://cloud", [new OutboundSpot("email", "a@b.cd", "[EMAIL]")], "a@b.cd", "[EMAIL]"));
            Pump();
            Check(shell.Outbound.IsOpen && !pending.IsCompleted, "asking must open the dialog and wait for the user");
            shell.Outbound.SendRedactedCommand.Execute(null);
            Pump();
            Check(pending.IsCompleted && pending.Result == OutboundAnswer.SendRedacted, "the user's answer did not reach the data source");
        });

        // ---- review sheet: kept explanations, one key point each ----
        Test("review_sheet_groups_by_document_in_page_order", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowReviewCommand.Execute(null);
            Pump();
            var review = vm.Study.Review;

            Check(review.Count == 5 && review.Groups.Count == 2, $"expected 5 items in 2 documents, got {review.Count}/{review.Groups.Count}");
            Check(review.Groups[0].Title == Localizer.Get("Demo.Study.Doc1"), "the document with the newest item comes first");
            Check(review.Groups[0].Rows.Select(r => r.Item.Page).SequenceEqual(new[] { 3, 12, 12, 18 }),
                "inside a document the lines must be in page order");
            Check(review.Groups[1].Rows.Single().Item.Page == 6, "the second document has its one line");
            Check(vm.Study.ReviewTabText == string.Format(Localizer.Get("Study.Tab.Review"), 5), "the tab does not show the count");
            Check(vm.Study.HeaderSummary == review.Summary, "the line under the title must describe the review sheet");

            Check(review.AllRows().All(r => r.ShowKeyPoint && !r.ShowCover && !r.IsExpanded),
                "lines start with the key point showing and the explanation folded away");
            Check(review.AllRows().Count(r => r.IsFallback) == 1 && review.AllRows().Single(r => r.IsFallback).Item.Page == 18,
                "only the cut-out point carries the fallback tag");

            Border Named(string name) => w.GetVisualDescendants().OfType<Border>().First(b => b.Name == name);
            Check(Named("ReviewCard").IsEffectivelyVisible && !Named("StudyDocsCard").IsEffectivelyVisible,
                "the review sheet must replace the documents view");
            var card = Named("ReviewCard");
            var rows = card.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("reviewRow")).ToList();
            Check(rows.Count == 5, $"expected 5 lines on screen, got {rows.Count}");
            var tags = card.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("fallbackTag") && b.IsEffectivelyVisible).ToList();
            Check(tags.Count == 1, $"expected one visible fallback tag, got {tags.Count}");
            var answers = card.GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
            Check(answers.Count == 0, "full explanations must stay folded away");
            var buttons = card.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
            Check(buttons.All(b => b.Bounds.Height >= 36), "a button on the review sheet is under 36 high");

            Button Btn(string name) => w.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
            Check(Btn("ReviewCover").IsEffectivelyVisible && Btn("ReviewExport").IsEffectivelyVisible && !Btn("ReadFileTile").IsEffectivelyVisible,
                "the header must offer cover and export on the review sheet, not open");

            var pill = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "AskPill");
            var bottom = card.TranslatePoint(new Point(0, card.Bounds.Height), w)!.Value.Y;
            Check(bottom < pill.TranslatePoint(new Point(0, 0), w)!.Value.Y, "the review sheet runs under the ask pill");
        });

        Test("review_cover_hides_points_until_each_is_shown", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowReviewCommand.Execute(null);
            Pump();
            var review = vm.Study.Review;
            var rows = review.AllRows().ToList();

            review.ToggleCoverCommand.Execute(null);
            Pump();
            Check(review.Cover && review.CoverText == Localizer.Get("Review.Uncover"), "cover did not switch on");
            Check(rows.All(r => !r.ShowKeyPoint && r.ShowCover), "a key point is still showing while covered");
            var points = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("keyPoint") && t.IsEffectivelyVisible).ToList();
            Check(points.Count == 0, "a key point is visible on screen while covered");

            rows[1].RevealCommand.Execute(null);
            Pump();
            Check(rows[1].ShowKeyPoint && rows.Where((_, i) => i != 1).All(r => !r.ShowKeyPoint), "showing one point uncovered others");

            review.ToggleCoverCommand.Execute(null);
            Pump();
            Check(rows.All(r => r.ShowKeyPoint && !r.IsRevealed), "switching cover off must show every point and forget the reveals");
            review.ToggleCoverCommand.Execute(null);
            Pump();
            Check(!rows[1].ShowKeyPoint, "covering again must cover the point shown before");
        });

        Test("review_line_unfolds_to_the_full_explanation", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowReviewCommand.Execute(null);
            Pump();
            var row = vm.Study.Review.AllRows().First();

            row.ToggleExpandCommand.Execute(null);
            Pump();
            Check(row.IsExpanded && row.ExpandGlyph == "\uE70E", "the line did not unfold");
            var answer = w.GetVisualDescendants().OfType<SelectableTextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible);
            Check(answer is not null && answer.Text == Localizer.Get("Demo.Review.Answer"), "the full explanation is not shown");
            var quote = w.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("quote") && b.IsEffectivelyVisible);
            Check(quote.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Localizer.Get("Demo.Review.Excerpt")),
                "the boxed text is not shown");
        });

        Test("review_rewrite_makes_the_point_the_users", (vm, _) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowReviewCommand.Execute(null);
            Pump();
            var review = vm.Study.Review;
            var cut = review.AllRows().Single(r => r.IsFallback);
            var id = cut.Id;

            cut.EditCommand.Execute(null);
            Check(cut.IsEditing && cut.EditText == cut.KeyPoint && !cut.ShowKeyPoint, "edit did not open with the current point");

            cut.EditText = "   ";
            cut.SaveEditCommand.Execute(null);
            Check(review.HasError && review.Message == Localizer.Get("Review.Error.EmptyPoint"), "an empty point was not refused");
            Check(review.AllRows().Single(r => r.Id == id).KeyPoint == cut.KeyPoint, "a refused edit changed the point");

            cut.EditText = "  RTM: requirement → design → code → test  ";
            cut.SaveEditCommand.Execute(null);
            Pump();
            var saved = review.AllRows().Single(r => r.Id == id);
            Check(saved.KeyPoint == "RTM: requirement → design → code → test", $"the point was not saved trimmed: '{saved.KeyPoint}'");
            Check(saved.Item.KeyPointKind == ReviewKinds.User && !saved.IsFallback, "a rewritten point must count as the user's");
            Check(!review.HasError, "the error stayed after a good save");
        });

        Test("review_a_half_typed_point_survives_a_language_switch", (vm, _) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowReviewCommand.Execute(null);
            Pump();
            var row = vm.Study.Review.AllRows().First();
            row.IsExpanded = true;
            row.EditCommand.Execute(null);
            row.EditText = "half a sentence";
            vm.SetLanguageCommand.Execute(Localizer.English);
            Pump();
            var after = vm.Study.Review.AllRows().Single(r => r.Id == row.Id);
            Check(after != row && after.IsEditing && after.EditText == "half a sentence" && after.IsExpanded, $"editing {after.IsEditing}, '{after.EditText}'");
            after.SaveEditCommand.Execute(null);
            Pump();
            after = vm.Study.Review.AllRows().Single(r => r.Id == row.Id);
            Check(!after.IsEditing && after.KeyPoint == "half a sentence", "saving did not close the box");
        });

        Test("review_remove_takes_two_presses", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowReviewCommand.Execute(null);
            Pump();
            var review = vm.Study.Review;
            var row = review.AllRows().First();

            row.DeleteCommand.Execute(null);
            Pump();
            Check(review.Count == 5 && row.DeleteArmed, "the first press must only arm");
            var armed = w.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("danger") && b.IsEffectivelyVisible);
            Check(armed is not null && (string?)armed.Content == Localizer.Get("Review.Delete.Confirm"), "the armed remove is not a worded button");

            row.DeleteCommand.Execute(null);
            Pump();
            Check(review.Count == 4 && review.AllRows().All(r => r.Id != row.Id), "the second press did not remove the line");
            Check(vm.Study.ReviewTabText == string.Format(Localizer.Get("Study.Tab.Review"), 4), "the tab count did not follow");
        });

        Test("review_line_opens_its_page", (vm, _) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowReviewCommand.Execute(null);
            Pump();
            var row = vm.Study.Review.AllRows().First(r => r.Item.Page == 18);

            row.OpenCommand.Execute(null);
            Pump();
            Check(vm.Reader.IsOpen && vm.Reader.CurrentPage == 18 && vm.Reader.DocumentPath == DemoShellDataSource.DemoSadPath,
                $"the line opened page {vm.Reader.CurrentPage} of '{vm.Reader.DocumentPath}'");
        });

        Test("reader_adds_an_explanation_to_the_review_sheet", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            vm.Study.Cells[4].OpenCommand.Execute(null);
            Pump();
            vm.Reader.SelectRectangle(0.10, 0.18, 0.78, 0.36);
            vm.Reader.Question = "What is a stakeholder?";
            vm.Reader.AskAsync().GetAwaiter().GetResult();
            Pump();

            var exchange = vm.Reader.Exchanges.Single();
            Check(exchange.CanAddToReview && !exchange.InReview, "a new explanation must offer the review sheet");
            var add = w.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Command == exchange.AddToReviewCommand && b.IsEffectivelyVisible);
            Check(add is not null && add.Bounds.Height >= 36, "the add button is missing under the explanation or too small");

            add!.Command!.Execute(null);
            Pump();
            Check(exchange.InReview && !exchange.CanAddToReview, "the explanation was not marked as kept");
            var kept = w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == Localizer.Get("Reader.InReview"));
            Check(kept, "the reader does not say the explanation is on the review sheet");

            var review = vm.Study.Review;
            Check(review.Count == 6, $"the review sheet did not grow: {review.Count}");
            var item = review.AllRows().Select(r => r.Item).Single(i => i.Page == 5);
            Check(item.KeyPoint == Localizer.Get("Demo.Reader.KeyPoint") && item.KeyPointKind == ReviewKinds.Model,
                "the key point must come from the model when one answers");
            Check(item.Question == "What is a stakeholder?" && item.Excerpt == Localizer.Get("Demo.Reader.SelectionText")
                  && item.Answer == Localizer.Get("Demo.Reader.Answer") && item.Path == DemoShellDataSource.DemoSadPath,
                "the item does not carry the question, the boxed text, the explanation and the file");

            // the same explanation again is one item
            var again = vm.Reader.SaveToReview!(new ReviewDraft(item.Path, item.DocumentTitle, item.Page, item.Question,
                "another point", ReviewKinds.Fallback, item.Excerpt, item.Answer));
            Check(again is null && review.Count == 6, "the same explanation was kept twice");
        });

        Test("reader_cuts_a_point_when_no_model_writes_one", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            shell.Reader.OpenPreview("lecture.pdf");
            Pump();
            shell.Reader.SelectRectangle(0.1, 0.1, 0.6, 0.4);
            shell.Reader.Question = "why?";
            shell.Reader.AskAsync().GetAwaiter().GetResult();
            var exchange = shell.Reader.Exchanges.Single();

            shell.Reader.AddToReviewAsync(exchange).GetAwaiter().GetResult();
            Check(source.Drafts.Count == 1 && exchange.InReview, "the explanation was not kept");
            var draft = source.Drafts[0];
            Check(draft.KeyPointKind == ReviewKinds.Fallback && draft.KeyPoint == ReviewText.Fallback(exchange.Answer) && draft.KeyPoint.Length > 0,
                $"without a model the point must be cut from the explanation and marked: '{draft.KeyPoint}' ({draft.KeyPointKind})");
            Check(draft.Path == "lecture.pdf" && draft.Page == 1 && draft.Excerpt == "selected words", "the draft lost where it came from");

            // a source that cannot keep a review sheet says so instead of pretending
            var refusing = new ShellViewModel(new RefusingSource());
            refusing.Reader.OpenPreview("x.pdf");
            refusing.Reader.Question = "q";
            refusing.Reader.AskAsync().GetAwaiter().GetResult();
            var other = refusing.Reader.Exchanges.Single();
            refusing.Reader.AddToReviewAsync(other).GetAwaiter().GetResult();
            Check(!other.InReview && refusing.Reader.Status.Contains(Localizer.Get("Review.Error.Unsupported")),
                $"a refused save must say why: '{refusing.Reader.Status}'");
        });

        Test("review_fallback_cuts_one_sentence", (_, _) =>
        {
            Check(ReviewText.Fallback("") == string.Empty && ReviewText.Fallback(null) == string.Empty, "no text, no point");
            Check(ReviewText.Fallback("Sure — here is how I would read that part:\n\nFirst comes the rule itself. Then the example.")
                  == "First comes the rule itself.", "an opener line must be skipped and the first sentence kept");
            Check(ReviewText.Fallback("可以，我这样读这一段：\n\n先看定义，再看例子。例子才是考点。") == "先看定义，再看例子。",
                "a Chinese opener must be skipped and the first sentence kept");
            Check(ReviewText.Fallback("- 1. Short.") == "- 1. Short.".Replace("- 1. ", ""), "list markers must go");
            var longText = ReviewText.Fallback(new string('长', 200));
            Check(longText.Length == ReviewText.FallbackMaxChars + 1 && longText.EndsWith('…'), "a long point must be clipped");
            Check(ReviewText.Fallback("2.5 times the original value, roughly") == "2.5 times the original value, roughly",
                "a decimal number is not a list marker or a sentence end");
        });

        Test("review_export_is_the_short_version", (vm, _) =>
        {
            vm.Study.Review.Refresh();
            var text = vm.Study.Review.BuildExport(new DateTime(2026, 11, 27));
            var lines = text.Replace("\r", string.Empty).Split('\n');

            Check(lines[0] == "# " + string.Format(Localizer.Get("Review.Export.Title"), "2026-11-27"), $"wrong title line '{lines[0]}'");
            var sad = Array.IndexOf(lines, "## " + Localizer.Get("Demo.Study.Doc1"));
            var plan = Array.IndexOf(lines, "## " + Localizer.Get("Demo.Reader.Title"));
            Check(sad > 0 && plan > sad, "each document is a heading, newest first");
            var page3 = string.Format(Localizer.Get("Review.Export.Row"), string.Format(Localizer.Get("Review.Page"), 3), Localizer.Get("Demo.Study.Q3"));
            Check(lines.Contains(page3), $"missing the page 3 line '{page3}'");
            Check(lines.Contains(string.Format(Localizer.Get("Review.Export.Point"), Localizer.Get("Demo.Review.P3"))), "missing the key point under it");
            Check(!text.Contains(Localizer.Get("Demo.Review.Answer")) && !text.Contains(Localizer.Get("Demo.Review.Excerpt")),
                "the export must leave the full explanations out");
            Check(lines.Count(l => l.StartsWith("- ")) == 5, "one line per item");
        });

        Test("review_empty_says_how_to_fill_it", (_, _) =>
        {
            var shell = new ShellViewModel(new RecordingSource());
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            try
            {
                shell.Navigate(NavPage.Study);
                shell.Study.ShowReviewCommand.Execute(null);
                Pump();
                Border Named(string name) => window.GetVisualDescendants().OfType<Border>().First(b => b.Name == name);
                Check(shell.Study.Review.IsEmpty && Named("ReviewEmpty").IsEffectivelyVisible && !Named("ReviewCard").IsEffectivelyVisible,
                    "an empty review sheet must explain how it fills up");
                Check(!Named("StudyEmpty").IsEffectivelyVisible, "the documents' empty state shows on the review view");
                Check(!window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReviewExport").IsEffectivelyVisible,
                    "there is nothing to export");
                Check(shell.Study.ReviewTabText == string.Format(Localizer.Get("Study.Tab.Review"), 0), "the tab must say 0");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("study_tabs_switch_between_documents_and_review", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            Button Tab(string name) => w.GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
            Border Named(string name) => w.GetVisualDescendants().OfType<Border>().First(b => b.Name == name);

            Check(Tab("StudyTabDocuments").Classes.Contains("active") && !Tab("StudyTabReview").Classes.Contains("active"),
                "the page starts on documents");
            Check(Tab("StudyTabDocuments").Bounds.Height >= 36 && Tab("StudyTabReview").Bounds.Height >= 36, "a tab is under 36 high");

            Tab("StudyTabReview").Command!.Execute(null);
            Pump();
            Check(vm.Study.ShowReview && Tab("StudyTabReview").Classes.Contains("active"), "the review tab did not switch");
            Check(Named("ReviewCard").IsEffectivelyVisible && !Named("StudyDocsCard").IsEffectivelyVisible, "the view did not change");

            Tab("StudyTabDocuments").Command!.Execute(null);
            Pump();
            Check(!vm.Study.ShowReview && Named("StudyDocsCard").IsEffectivelyVisible && !Named("ReviewCard").IsEffectivelyVisible,
                "the documents tab did not come back");
            Check(vm.Study.HeaderSummary == vm.Study.Summary, "the line under the title did not follow the view");
        });

        Test("inbox_marks_the_tag_red_and_sets_time_and_place_apart", (vm, w) =>
        {
            vm.Navigate(NavPage.Inbox);
            Pump();

            var exam = vm.Inbox[0];
            Check(exam.HasTag && exam.Tag == Localizer.Get("Card.Tag.Mail"), "the exam item lost its tag");
            Check(exam.HasTime && exam.HasPlace && !exam.PlaceMissing, "the exam item must carry a time and a place");
            Check(exam.Place == "DK A", $"unexpected place '{exam.Place}'");
            var group = vm.Inbox[1];
            Check(group.HasTime && !group.HasPlace && group.PlaceMissing,
                "an item with a time but no place must say that the place is not stated");

            var list = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "InboxList");
            var chip = list.GetVisualDescendants().OfType<Border>()
                .First(b => b.Classes.Contains("tagChip") && b.IsEffectivelyVisible);
            var chipText = chip.GetVisualDescendants().OfType<TextBlock>().First();
            Check(chip.Background is Avalonia.Media.ISolidColorBrush soft && soft.Color.R > soft.Color.B,
                "the tag chip is not on a red ground");
            Check(chipText.Foreground is Avalonia.Media.ISolidColorBrush ink && ink.Color.R > 150 && ink.Color.B < 100,
                "the tag text is not red");

            var strips = list.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Classes.Contains("factStrip") && b.IsEffectivelyVisible).ToList();
            Check(strips.Count == 2, $"each entry with a time needs a time-and-place strip, got {strips.Count}");
            var facts = strips[0].GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.Classes.Contains("fact") && t.IsEffectivelyVisible).ToList();
            Check(facts.Any(t => t.Text == exam.Time) && facts.Any(t => t.Text == exam.Place),
                "the strip does not show both the time and the place");
            Check(facts.All(t => t.FontWeight >= Avalonia.Media.FontWeight.SemiBold), "time and place are not emphasised");
            var missing = strips[1].GetVisualDescendants().OfType<TextBlock>()
                .Any(t => t.IsEffectivelyVisible && t.Text == Localizer.Get("Inbox.PlaceMissing"));
            Check(missing, "the second entry does not say that the place is not stated");
        });

        Test("inbox_shows_one_entry_per_proposal", (vm, w) =>
        {
            // a data source may describe one proposal as several rows (one per place it writes to)
            var pending = vm.Cards[1];
            var before = vm.Inbox.Count;
            var head = new CardItem("task line", "proposal title", "task", "ok") { Ref = "p-77" };
            head.Heading = "Midterm";
            head.EventTime = "12/15 15:00–17:00";
            head.Place = "Hall B";
            head.Command = pending.Items[0].Command;
            pending.Items.Add(head);
            pending.Items.Add(new CardItem("schedule line", "", "schedule") { Ref = "p-77" });
            Pump();

            Check(vm.Inbox.Count == before + 1, "two rows of one proposal must be one inbox entry");
            Check(vm.PendingCount == before + 1, "the badge must count proposals, not rows");
            var entry = vm.Inbox[^1];
            Check(entry.Rows.Count == 2 && entry.Title == "Midterm" && entry.Time == "12/15 15:00–17:00" && entry.Place == "Hall B",
                "the entry does not carry the proposal's name, time and place");
            Check(entry.Details.Contains("task line") && entry.Details.Contains("schedule line"),
                "the entry must list every line that would be written");

            vm.Navigate(NavPage.Inbox);
            Pump();
            var list = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "InboxList");
            var decide = list.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("mini") && b.IsVisible).ToList();
            Check(decide.Count == vm.Inbox.Sum(e => e.CanRevise ? 3 : 2), "one proposal must get exactly one set of buttons");

            // deciding it removes all of its rows
            vm.ConfirmIncomingCommand.Execute(entry);
            Pump();
            Check(pending.Items.All(i => i.Ref != "p-77"), "a decided proposal left a row behind");
            Check(vm.Inbox.Count == before, "the decided entry is still listed");
        });

        Test("calendar_page_hands_an_entry_to_the_assistant", (vm, w) =>
        {
            vm.Navigate(NavPage.Calendar);
            Pump();
            var day = DateTime.Today.AddDays(3);
            vm.Calendar.SelectDay(day);
            Pump();

            var ask = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "AskAiEntry");
            Check(ask.IsEffectivelyVisible && ask.Bounds.Height >= 32, "the ask-the-assistant button is missing or too small");
            ask.Command!.Execute(ask.CommandParameter);
            Pump();
            Pump();

            Check(vm.AssistantOpen, "asking from the calendar did not open the assistant");
            Check(vm.InputText.Contains(day.ToString("yyyy-MM-dd")), $"the sentence does not start from the selected day: '{vm.InputText}'");
            Check(vm.Chat.Count == 0, "nothing may be sent before the user finishes the sentence");
            var box = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "PanelInputBox");
            Check(box.IsFocused, "the assistant's input did not take the keyboard");
            Check(box.CaretIndex == (box.Text?.Length ?? 0), "the caret is not after the started sentence");
        });

        Test("inbox_rows_are_decided_in_place", (vm, w) =>
        {
            vm.Navigate(NavPage.Inbox);
            Pump();
            var pending = vm.Cards[1];
            var list = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "InboxList");
            var decide = list.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("mini") && b.IsVisible).ToList();
            Check(decide.Count == vm.Inbox.Sum(e => e.CanRevise ? 3 : 2) && vm.Inbox.Count == pending.Items.Count, "every inbox row needs confirm and ignore, and edit when it can be edited");
            Check(decide.All(b => b.Bounds.Height >= 36), "an inbox decision button is under 36 high");

            // the row itself still opens the details
            var first = pending.Items[0];
            first.Command!.Execute(first);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.IncomingDecision, "the row did not open the details");
            vm.Dialog.CancelCommand.Execute(null);
            Pump();
            Check(!vm.Dialog.IsOpen, "cancel did not close the details");

            var countBefore = pending.Items.Count;
            decide[0].Command!.Execute(decide[0].CommandParameter);
            Pump();
            PumpConfirmation(vm);
            Check(pending.Items.Count == countBefore - 1 && !pending.Items.Contains(first),
                "confirm on the row did not take the item out of the inbox");
        });

        Test("settings_has_an_appearance_gallery", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "appearance");
            Pump();
            Check(vm.Settings.Selected?.Key == "Section.Appearance", "the appearance section was not selected");
            Check(vm.Settings.ShowPreviewGallery, "the gallery did not replace the placeholder");

            // the two drawer buttons were removed with the drawer (re-layout v2): they did nothing on screen
            var buttons = w.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("preview")).ToList();
            Check(buttons.Count >= 6, $"expected the gallery buttons, got {buttons.Count}");

            var helpButton = buttons.First(b => (string?)b.CommandParameter == "help");
            helpButton.Command!.Execute(helpButton.CommandParameter);
            Pump();
            Check(vm.HelpOpen, "a gallery button did not open its interface piece");
            Check(!vm.SettingsOpen, "the gallery should leave the settings page");
        });

        // ---- proportional scaling ----
        Test("canvas_scales_uniformly_at_1024x576", (vm, w) => { vm.IsFixedLayout = true; Pump(); AssertScale(w, 0.8); }, 1024, 576);
        Test("canvas_scales_uniformly_at_1280x720", (vm, w) => { vm.IsFixedLayout = true; Pump(); AssertScale(w, 1.0); }, 1280, 720);
        Test("canvas_scales_uniformly_at_1600x900", (vm, w) => { vm.IsFixedLayout = true; Pump(); AssertScale(w, 1.25); }, 1600, 900);
        Test("canvas_scales_uniformly_at_1920x1080", (vm, w) => { vm.IsFixedLayout = true; Pump(); AssertScale(w, 1.5); }, 1920, 1080);
        Test("canvas_scales_uniformly_at_2560x1440", (vm, w) => { vm.IsFixedLayout = true; Pump(); AssertScale(w, 2.0); }, 2560, 1440);
        Test("canvas_letterboxes_at_4x3", (vm, w) => { vm.IsFixedLayout = true; Pump(); AssertScale(w, 0.8); }, 1024, 768);

        // ---- point read ----
        Test("reader_opens_and_fills_summary_and_page_index", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Reader.OpenPreview("lecture.pdf");
            Pump();

            Check(shell.Reader.IsOpen, "the reader did not open");
            Check(shell.Reader.Title == "stub.pdf", $"wrong title '{shell.Reader.Title}'");
            Check(shell.Reader.PageCount == 5, $"wrong page count {shell.Reader.PageCount}");
            Check(shell.Reader.HasPage, "the first page was not rendered");
            Check(shell.Reader.Summary == "summary text", "the summary did not arrive");
            // design 27, R1: the contents are one row per page
            Check(shell.Reader.Contents.Count == 5 && shell.Reader.PageRows.Count == 5, $"wrong index length {shell.Reader.Contents.Count}");
            Check(shell.Reader.PageRows[2].Page == 3 && shell.Reader.PageRows[2].Display == string.Format(Localizer.Get("Reader.Page.Default"), 3),
                $"the third row says '{shell.Reader.PageRows[2].Display}'");
        });

        Test("reader_selection_is_ordered_and_cleared_by_a_page_turn", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Reader.OpenPreview("lecture.pdf");
            Pump();

            // dragged bottom-right to top-left: the box must still be a box
            shell.Reader.SelectRectangle(0.7, 0.6, 0.2, 0.1);
            Pump();

            Check(shell.Reader.HasSelection, "the box did not stick");
            var (x0, y0, x1, y1) = shell.Reader.Selection;
            Check(Math.Abs(x0 - 0.2) < 1e-9 && Math.Abs(y0 - 0.1) < 1e-9
                  && Math.Abs(x1 - 0.7) < 1e-9 && Math.Abs(y1 - 0.6) < 1e-9,
                $"the box was not normalised: {x0},{y0},{x1},{y1}");
            Check(source.Reader.Selections.Count == 1, "the service was not asked for the words");
            Check(!string.IsNullOrWhiteSpace(shell.Reader.SelectionText), "no words under the box");

            shell.Reader.GoToPage(2);
            Pump();
            Check(!shell.Reader.HasSelection, "a page turn must drop the box");
            Check(shell.Reader.CurrentPage == 2, "the page did not change");
        });

        Test("reader_ask_logs_an_exchange_and_clears_the_input", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Reader.OpenPreview("lecture.pdf");
            Pump();
            shell.Reader.SelectRectangle(0.1, 0.1, 0.5, 0.3);
            shell.Reader.Question = "why does this matter?";
            shell.Reader.AskAsync().GetAwaiter().GetResult();
            Pump();

            Check(shell.Reader.Exchanges.Count == 1, "the answer was not logged");
            Check(shell.Reader.Exchanges[0].Question == "why does this matter?", "the question was lost");
            Check(shell.Reader.Exchanges[0].Answer == "answer for page 1", "wrong answer text");
            Check(shell.Reader.Exchanges[0].PageTag == "Page 1", "the log lost the page tag");
            Check(shell.Reader.Question.Length == 0, "the input box was not cleared");
            Check(source.Reader.Asked.Count == 1 && source.Reader.Asked[0].Page == 1,
                "the service was not asked about this page");
        });

        Test("reader_close_resets_and_releases_the_document", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Reader.OpenPreview("lecture.pdf");
            Pump();
            shell.Reader.Close();
            Pump();

            Check(!shell.Reader.IsOpen, "the reader stayed open");
            Check(source.Reader.Closed, "the document was not released");
            Check(shell.Reader.PageBitmap is null, "the page bitmap was kept");
            Check(!shell.Reader.HasSelection, "the box survived the close");
            Check(shell.Reader.Title.Length == 0, "the title survived the close");
        });

        Test("reader_open_failure_keeps_the_window_closed", (_, _) =>
        {
            var source = new RecordingSource();
            source.Reader.OpenFailure = "cannot read that file";
            var shell = new ShellViewModel(source);
            Pump();

            var failure = shell.Reader.OpenAsync("broken.pdf").GetAwaiter().GetResult();
            Pump();

            Check(failure == "cannot read that file", $"wrong failure '{failure}'");
            Check(!shell.Reader.IsOpen, "a failed open must not show the window");
        });

        Test("drawer_has_one_extra_row_for_the_reader", (_, w) =>
        {
            var tile = w.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.Name == "ReadFileTile");
            Check(tile is not null, "the reader tile is missing from the drawer");
        });

        // The page is letterboxed inside its host, so pointer coordinates must be mapped
        // against the *drawn page*, not against the host. Getting this wrong shifts every
        // selection to the left and makes the right edge unreachable (reported from a real
        // run: "the box jumps left and the right side cannot be selected").
        Test("reader_selection_uses_the_page_rect_not_the_host", (vm, w) =>
        {
            vm.ClosePanels();
            vm.Reader.OpenPreview("demo.pdf");
            Pump();

            var host = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PageHost");
            var image = w.GetVisualDescendants().OfType<Image>().First(i => i.Name == "PageImage");
            var hostOrigin = host.TranslatePoint(new Point(0, 0), w)!.Value;
            var pageOrigin = image.TranslatePoint(new Point(0, 0), host)!.Value;
            var page = new Rect(new Point(hostOrigin.X + pageOrigin.X, hostOrigin.Y + pageOrigin.Y),
                image.Bounds.Size);

            Check(page.Width < host.Bounds.Width - 20,
                "the page is not letterboxed here, so this test would not catch the bug it covers");

            var from = new Point(page.X + page.Width * 0.25, page.Y + page.Height * 0.30);
            var to = new Point(page.X + page.Width * 0.95, page.Y + page.Height * 0.80);

            w.MouseDown(from, MouseButton.Left);
            w.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
            w.MouseMove(to);
            w.MouseUp(to, MouseButton.Left);
            Pump();

            Check(vm.Reader.HasSelection, "the drag produced no selection");

            var (x0, y0, x1, y1) = vm.Reader.Selection;
            Check(Math.Abs(x0 - 0.25) < 0.02, $"left edge mapped to {x0:F3}, expected 0.250");
            Check(Math.Abs(y0 - 0.30) < 0.02, $"top edge mapped to {y0:F3}, expected 0.300");
            Check(Math.Abs(x1 - 0.95) < 0.02, $"right edge mapped to {x1:F3}, expected 0.950 — the far right must be reachable");
            Check(Math.Abs(y1 - 0.80) < 0.02, $"bottom edge mapped to {y1:F3}, expected 0.800");

            // the box has to be drawn where the page is, not somewhere to the left
            var band = w.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>().First(r => r.Name == "SelectionBand");
            var drawnLeft = Canvas.GetLeft(band) + hostOrigin.X;
            var expectedLeft = page.X + page.Width * 0.25;
            Check(Math.Abs(drawnLeft - expectedLeft) < 1.5,
                $"the box was drawn at x={drawnLeft:F1}, expected {expectedLeft:F1}");
        });

        // ---- advanced settings: prompts and parameters, read-only in P0 ----
        Test("advanced_panel_lists_prompts_and_marks_the_locked_parts", (_, _) =>
        {
            // the panel renders whatever the backing store reports, so drive it with the stub
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            Check(!shell.Advanced.IsOpen, "the panel must start closed");

            shell.Settings.Model.ToggleAdvancedCommand.Execute(null);
            Pump();

            Check(shell.Advanced.IsOpen, "the advanced panel did not open");
            Check(shell.Advanced.Items.Count >= 3, $"only {shell.Advanced.Items.Count} entries");
            Check(shell.Advanced.Selected is not null, "nothing selected after opening");

            var chat = shell.Advanced.Items.First(i => i.Title == "Main chat system prompt");
            Check(chat.Rows.Count >= 2, "the chat prompt lost its segments");
            Check(chat.Rows.Any(r => r.Locked), "the protocol segment must be marked locked");
            Check(chat.Rows.Any(r => !r.Locked), "the persona segment must stay tunable");
            Check(chat.CallSite.Length > 0, "the call site is not shown");
            Check(chat.Rows.Any(r => r.Text.Contains("{\"action\":\"tool\"")),
                "the panel is not showing the text the source reports");
        });

        Test("advanced_panel_closes_and_puts_the_chevron_back", (vm, _) =>
        {
            vm.Settings.Model.ToggleAdvancedCommand.Execute(null);
            Pump();
            Check(vm.Advanced.IsOpen, "the advanced panel did not open");

            vm.Advanced.CloseCommand.Execute(null);
            Pump();

            Check(!vm.Advanced.IsOpen, "the panel did not close");
            Check(vm.Settings.Model.AdvancedChevron == "\uE70D", "the chevron stayed open");
        });

        Test("advanced_panel_edits_a_segment_and_restores_the_default", (_, _) =>
        {
            // the demo source owns a small in-memory store, so the edit flow is real
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.Model.ToggleAdvancedCommand.Execute(null);
            Pump();

            var item = shell.Advanced.Items.First(i => i.Title == "Intensive reading: persona");
            var row = item.Rows.First();
            Check(row.Editable, "the persona segment must be editable");
            Check(!row.Overridden, "a fresh build must not report an override");

            row.EditText = "你是一位耐心的助教，回答问题前先复述对方的疑问。";
            row.SaveCommand.Execute(null);
            Pump();

            Check(row.Status.Length > 0, "saving reported nothing");
            Check(row.Text.Contains("耐心的助教"), "the text in force did not change");
            Check(row.Overridden, "the row does not show that it was edited");

            row.ResetCommand.Execute(null);
            Pump();

            Check(!row.Overridden, "reset did not clear the override badge");
            Check(!row.Text.Contains("耐心的助教"), "reset did not bring the default back");
        });

        Test("advanced_panel_refuses_editing_a_locked_segment", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.Model.ToggleAdvancedCommand.Execute(null);
            Pump();

            var chat = shell.Advanced.Items.First(i => i.Title == "Main chat system prompt");
            var protocol = chat.Rows.First(r => r.Locked);

            Check(!protocol.Editable, "a locked segment must not offer an edit box");

            // even if a caller asks anyway, the store refuses and says why
            var result = source.SavePromptOverride(protocol.PromptKey, protocol.SegmentId, "改一下");
            Check(result.Failure is not null, "the store accepted an edit to a locked segment");
        });

        Test("cloud_save_shows_the_reason_inline_instead_of_only_a_toast", (_, _) =>
        {
            // RefusingSource fails every save; the reason must end up next to the fields
            var shell = new ShellViewModel(new RefusingSource());
            Pump();

            shell.Settings.Model.ModelName.SetValue("qwen3-max");
            shell.Settings.Model.SaveCommand.Execute(null);
            Pump();

            Check(shell.Settings.Model.HasSaveStatus, "the save failure was not shown inline");
            Check(shell.Settings.Model.SaveStatus.Contains("refused"),
                $"the inline line hides the reason: {shell.Settings.Model.SaveStatus}");
            Check(shell.Settings.Model.SaveStatusBrush == "UrgentInk", "a failure is not drawn as a failure");
        });

        Test("cloud_test_button_reports_the_round_trip", (vm, _) =>
        {
            var model = vm.Settings.Model;
            model.Url.SetValue("https://api.example.com");
            model.ModelName.SetValue("gpt-test");

            string? sent = null;
            model.CloudTestRequested += (m, u, k) => sent = m + " | " + u;

            model.TestCommand.Execute(null);

            Check(sent is not null && sent.Contains("gpt-test"), "the form values did not reach the seam");
            Check(model.IsTesting, "the row does not show that a test is running");
            Check(!model.TestCommand.CanExecute(null), "the button stays clickable while testing");

            // the host answers later; the line must show success and timing
            model.ShowTestResult(new CloudTestResult(true, "connected deepseek", 42));
            Check(!model.IsTesting, "the row is still marked as testing");
            Check(model.HasTestStatus, "no result line");
            Check(model.TestStatus.Contains("42 ms"), $"the line lost the timing: {model.TestStatus}");
            Check(model.TestStatus.Contains("connected deepseek"), "the line lost the endpoint's words");

            // and a failure must show the provider's own error, not a generic message
            model.BeginTest();
            model.ShowTestResult(new CloudTestResult(false, "云端 HTTP 401：invalid api key", 12));
            Check(model.TestStatus.Contains("401"), $"the failure line hides the reason: {model.TestStatus}");
        });

        Test("switching_language_tells_the_host_so_prompts_follow", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            var first = Localizer.Current;
            shell.ToggleLanguageCommand.Execute(null);
            Pump();
            Check(source.Languages.Count == 1, "the host was not told about the language change");
            Check(source.Languages[0] != first, "the host was told the language did not change");

            shell.ToggleLanguageCommand.Execute(null);
            Pump();
            Check(source.Languages.Count == 2 && source.Languages[1] == first,
                "the second change did not reach the host");

            // and the mail section must re-render, not keep the labels of the old language
            Check(shell.Settings.EmailRetrieval.AdvancedLabel.Length > 0,
                "the mail section lost its label after the switch");
        });

        Test("microphone_puts_the_spoken_words_in_the_input_box", (_, _) =>
        {
            var source = new RecordingSource { VoiceText = "明天下午三点开会" };
            var shell = new ShellViewModel(source);
            Pump();

            Check(shell.InputText.Length == 0, "the box was not empty to begin with");
            shell.MicCommand.Execute(null);
            Pump();
            Pump();

            Check(shell.InputText == "明天下午三点开会", $"the words did not land: '{shell.InputText}'");
            Check(!shell.HasVoiceHint, "a quiet stop after speech should say nothing (user test 12-06, #17); the words in the box are the trace");
            Check(!shell.IsListening, "the button is still capturing after the result arrived");
        });

        Test("microphone_explains_itself_when_there_is_no_device", (_, _) =>
        {
            var source = new RecordingSource { VoiceOk = false };
            var shell = new ShellViewModel(source);
            Pump();

            shell.MicCommand.Execute(null);
            Pump();

            Check(!shell.IsListening, "it claims to be listening without a recogniser");
            Check(shell.HasVoiceHint, "no reason was given");
            Check(shell.VoiceHint.Contains("麦克风"), $"the reason is not the device: {shell.VoiceHint}");
            Check(shell.InputText.Length == 0, "the box changed although nothing was heard");
        });

        Test("microphone_is_a_toggle_and_the_second_press_stops_it", (_, _) =>
        {
            var source = new RecordingSource { VoiceBlocks = true, VoiceText = "半句话" };
            var shell = new ShellViewModel(source);
            Pump();

            // first press: capture starts and the button says so
            shell.MicCommand.Execute(null);
            Pump();
            Check(shell.IsListening, "the first press did not start listening");
            Check(shell.MicGlyph == "\uE71A", "the button does not look like a stop button");
            Check(shell.MicBackground == "MicOnBg", "the button did not change colour");
            Check(shell.MicCommand.CanExecute(null), "a listening button must stay clickable to stop");
            Check(SaysStop(shell.VoiceHint), $"the hint does not say how to stop: {shell.VoiceHint}");

            // second press: capture stops, and the recogniser is really cancelled
            shell.MicCommand.Execute(null);
            Thread.Sleep(120);
            Pump();

            Check(!shell.IsListening, "the second press did not stop listening");
            Check(source.VoiceCancelled, "the recogniser was never cancelled");
            Check(shell.MicGlyph == "\uE720", "the button did not go back to the microphone");
            Check(shell.MicBackground == "NoFill", "the colour did not go back");
            Check(!shell.HasVoiceHint, $"stopping by hand should say nothing (user test 12-06, #17): {shell.VoiceHint}");
            Check(shell.InputText.Length == 0, "a stopped capture added text anyway");
        });

        Test("web_section_approves_a_domain_and_reads_once", (_, _) =>
        {
            var source = new RecordingSource();
            source.Pages.Add("https://elearning.usm.my/notices");
            var shell = new ShellViewModel(source);
            Pump();

            var row = shell.Settings.WebBrowsing.Sources.First();
            Check(!row.Approved, "a new page must start unapproved");
            Check(row.ApprovedLabel.Length > 0, "the row does not say whether it is allowed");

            // approving reaches the store and flips the row
            row.AllowCommand.Execute(null);
            Pump();
            Check(source.WebDomains.Contains("elearning.usm.my"),
                $"the approval did not reach the store: {string.Join(",", source.WebDomains)}");
            Check(shell.Settings.WebBrowsing.Sources.First().Approved, "the row still says not allowed");

            // reading once puts the verdict on the row
            row = shell.Settings.WebBrowsing.Sources.First();
            row.ReadOnceCommand.Execute(null);
            Pump();
            Pump();
            Check(row.HasVerdict, "reading once left no verdict");
            Check(row.Verdict.Contains("12"), $"the verdict lost the result: {row.Verdict}");
        });

        Test("web_cookie_is_held_for_the_run_and_cleared_on_demand", (_, _) =>
        {
            var source = new RecordingSource();
            source.Pages.Add("https://elearning.usm.my/notices");
            var shell = new ShellViewModel(source);
            Pump();

            shell.Settings.WebBrowsing.Sources.First().AllowCommand.Execute(null);
            Pump();

            // approving rebuilds the rows; work with the live instance from here on
            var row = shell.Settings.WebBrowsing.Sources.First();
            Check(!row.HasCookie, "a fresh domain claims to hold a cookie");

            row.CookieText = "MoodleSession=abc123";
            row.SaveCookieCommand.Execute(null);
            Pump();

            Check(source.CookieHosts.Contains("elearning.usm.my"), "the cookie did not reach the host");
            Check(shell.Settings.WebBrowsing.Sources.First().HasCookie, "the row does not show a cookie");
            Check(shell.Settings.WebBrowsing.Sources.First().CookieText.Length == 0,
                "the credential stayed on screen after saving");

            shell.Settings.WebBrowsing.Sources.First().ClearCookieCommand.Execute(null);
            Pump();
            Check(!shell.Settings.WebBrowsing.Sources.First().HasCookie, "clearing did not take effect");
            Check(!source.CookieHosts.Contains("elearning.usm.my"), "the host still holds the cookie");
        });
        Test("drawer_web_tile_fetches_and_reports_like_check_mail", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();

            shell.ToggleDrawerCommand.Execute(null);
            Pump();
            Check(shell.MenuOpen, "the drawer did not open");

            shell.CheckWebCommand.Execute(null);
            Thread.Sleep(80);
            Pump();
            Pump();

            Check(source.WebFetches == 1, $"the tile fetched {source.WebFetches} times");
            Check(!shell.MenuOpen, "the drawer stayed open over the fetch");
            Check(shell.Toast.Contains("read 2 pages"), $"the result was not reported: {shell.Toast}");
            Check(!shell.SettingsOpen, "the tile opened the settings page instead of fetching");
        });
        // ---- study plan (proposal UC09; plan section 十.1): the calendar in plan mode ----
        Test("plan_entry_buttons_open_the_plan_page_and_stage_one_draft", (vm, w) =>
        {
            var entriesBefore = CountEntries(vm);
            var waitingBefore = vm.PendingCount;
            Check(!vm.StudyPlanWaiting, "a draft waits before anything asked for one");

            // today page: the button left of "new entry"
            var strip = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "StripPlan");
            Check(strip.IsEffectivelyVisible, "the today page has no plan button");
            strip.Command!.Execute(null);
            Pump();
            Check(vm.ShowStudyPlan && !vm.ShowCalendarMonth, "the plan button did not open the plan page");
            Check(vm.NavLearning.First(n => n.Page == NavPage.Calendar).IsActive, "plan mode must keep the calendar highlighted");
            var page = w.GetVisualDescendants().OfType<StudyPlanPage>().First();
            Check(page.IsEffectivelyVisible, "the plan page is not on screen");
            Check(!w.GetVisualDescendants().OfType<CalendarPage>().First().IsEffectivelyVisible, "the month still shows under the plan");
            Check(vm.StudyPlanWaiting && vm.PendingCount == waitingBefore + 1, "drafting did not put one proposal in the inbox");
            Check(CountEntries(vm) == entriesBefore, "drafting wrote into the calendar");

            // the tasks page button opens the same draft instead of a second one
            vm.Navigate(NavPage.Tasks);
            Pump();
            var tasksButton = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "TasksPlan");
            Check(tasksButton.IsEffectivelyVisible, "the tasks page has no plan button");
            var firstBlocks = vm.StudyPlan.Plan!.Blocks.Select(b => b.Key).ToList();
            tasksButton.Command!.Execute(null);
            Pump();
            Check(vm.ShowStudyPlan, "the tasks page button did not open the plan page");
            Check(vm.PendingCount == waitingBefore + 1, "asking again staged a second draft");
            Check(vm.StudyPlan.Plan!.Blocks.Select(b => b.Key).SequenceEqual(firstBlocks), "asking again did not reopen the waiting draft");
        });

        Test("plan_grid_shows_seven_days_free_time_only_and_fills_the_card", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            Pump();
            var plan = vm.StudyPlan.Plan!;
            Check(vm.StudyPlan.Days.Count == 7 && vm.StudyPlan.Days[0].Date == DateTime.Today && vm.StudyPlan.Days[0].IsToday,
                "the grid does not start today with seven days");
            Check(vm.StudyPlan.Days.Skip(1).All(d => !d.IsToday), "more than one column is today");
            Check(plan.Blocks.Count > 0, "the demo plan has no blocks");

            // every block: in free time, before its deadline, inside the planned hours, not in a kept-free gap
            foreach (var block in plan.Blocks)
            {
                var task = plan.TaskOf(block.TaskKey)!;
                Check(block.Date < task.Due.Date, $"a block of {task.Title} is not before its deadline");
                Check(block.Start >= plan.Earliest && block.End <= plan.Latest, $"a block lies outside the planned hours: {block.Start}");
                Check(!plan.Busy.Any(b => b.Date == block.Date && b.Start < block.End && block.Start < b.End),
                    $"a block lies on top of the calendar on {block.Date:MM-dd} {block.Start}");
                Check(!plan.Excluded.Any(x => x.Date == block.Date && x.From < block.End && block.Start < x.To),
                    "a block lies in time the guidance keeps free");
                if (block.Date == DateTime.Today) Check(block.Start >= plan.Now.TimeOfDay, "a block was put in the past");
            }

            // today: the time already gone is grey from the first hour to now, and the now line is drawn
            var today = vm.StudyPlan.Days[0];
            Check(today.HasNow && today.NowAt == plan.Now.TimeOfDay, "today has no now line");
            Check(today.Washes.Any(x => x.Start == TimeSpan.FromHours(vm.StudyPlan.FirstHour) && x.End == plan.Now.TimeOfDay),
                "the time already past today is not greyed");
            Check(vm.StudyPlan.Days.Skip(1).All(d => !d.HasNow), "a later day has a now line");

            // what is in the calendar shows grey, one box per entry
            var busyBoxes = w.GetVisualDescendants().OfType<Border>().Count(b => b.Name == "PlanBusy" && b.IsEffectivelyVisible);
            Check(busyBoxes == plan.Busy.Count, $"{plan.Busy.Count} calendar entries but {busyBoxes} grey boxes");

            // on screen: each block sits in its own day's column, at its time
            var columns = w.GetVisualDescendants().OfType<Panel>().Where(p => p.Name == "PlanDay").ToList();
            Check(columns.Count == 7, $"expected 7 day columns, got {columns.Count}");
            foreach (var button in PlanBlocks(w))
            {
                var item = (PlanBlockItem)button.DataContext!;
                var column = columns[(item.Date - DateTime.Today).Days];
                var b = Rect(button, w);
                var c = Rect(column, w);
                Check(b.X >= c.X - 0.5 && b.Right <= c.Right + 0.5, $"{item.Title} spills out of its day column");
                var expectedTop = (item.Start.TotalHours - vm.StudyPlan.FirstHour) * vm.StudyPlan.HourHeight;
                Check(Math.Abs(b.Y - c.Y - expectedTop) < 2.5, $"{item.Title} is not drawn at {item.TimeText}");
                Check(b.Height >= 20, $"{item.Title} is too small to click ({b.Height:F0})");
            }

            // the hours fill the card and the card stays clear of the ask pill
            Check(vm.StudyPlan.HourHeight >= StudyPlanViewModel.MinHourHeight, "an hour is drawn smaller than 26");
            var card = Find<Border>(w, "PlanGridCard");
            var pill = Find<Border>(w, "AskPill");
            Check(Rect(card, w).Bottom <= Rect(pill, w).Y, "the grid runs under the ask pill");
            Check(vm.StudyPlan.FirstHour <= 9 && vm.StudyPlan.LastHour >= 21, "the grid shows less than 09-21");
        });

        Test("plan_click_leaves_a_block_out_and_everything_counts_again", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var total = vm.StudyPlan.Plan!.Blocks.Count;
            var allText = vm.StudyPlan.TotalText;
            var button = PlanBlocks(w).Last();
            var item = (PlanBlockItem)button.DataContext!;
            button.Command!.Execute(null);
            Pump();
            Check(item.IsRemoved && button.Classes.Contains("removed"), "the clicked block did not turn into a removed one");
            Check(!item.ShowCheck && !item.ShowBar, "a removed block still shows its tick or colour bar");
            Check(vm.StudyPlan.TotalText != allText && vm.StudyPlan.TotalText.Contains($"{total - 1} of {total}"),
                $"the total did not follow: {vm.StudyPlan.TotalText}");
            Check(vm.StudyPlan.ReplanText == Localizer.Get("Plan.MoveRemoved"), "the replan button does not offer to move the removed one");
            var card = vm.Inbox.First(e => e.IsPlan);
            Check(card.DisplayTitle.StartsWith($"{total - 1} ", StringComparison.Ordinal), $"the inbox card still counts the removed block: {card.DisplayTitle}");

            button.Command!.Execute(null);
            Pump();
            Check(!item.IsRemoved && vm.StudyPlan.TotalText == allText, "a second click did not take the block back");
            Check(vm.StudyPlan.ReplanText == Localizer.Get("Plan.Replan"), "the replan button kept the move wording");
        });

        Test("plan_keyboard_reaches_a_block_and_space_toggles_it", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var button = PlanBlocks(w).First();
            var item = (PlanBlockItem)button.DataContext!;
            Check(button.Focusable && button.IsTabStop, "a block cannot take the keyboard");
            Check(!string.IsNullOrWhiteSpace(Avalonia.Automation.AutomationProperties.GetName(button)), "a block has no screen-reader name");
            button.Focus();
            Pump();
            w.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            w.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            Pump();
            Check(item.IsRemoved, "Space on a focused block did not leave it out");
        });

        Test("plan_confirm_writes_only_the_chosen_blocks_and_shows_the_month", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var plan = vm.StudyPlan.Plan!;
            var before = CountEntries(vm);
            var removed = PlanBlocks(w).Last();
            var removedItem = (PlanBlockItem)removed.DataContext!;
            removed.Command!.Execute(null);
            Pump();
            var confirm = Find<Button>(w, "PlanConfirm");
            Check(confirm.IsEffectivelyEnabled, "confirm is not available with chosen blocks and no conflict");
            confirm.Command!.Execute(null);
            Pump();

            var chosen = plan.Blocks.Count - 1;
            Check(CountEntries(vm) == before + chosen, $"expected {chosen} new calendar entries, got {CountEntries(vm) - before}");
            var removedWhen = WhenText.Block(removedItem.Date, StudyPlanText.Clock(removedItem.Start), StudyPlanText.Clock(removedItem.End));   // the card's form (C11)
            Check(!vm.Cards[0].Items.Any(e => e.When == removedWhen && e.Title.Contains(removedItem.Title)), "the removed block was written anyway");
            Check(vm.ShowCalendarMonth && !vm.ShowStudyPlan, "confirming did not go back to the month");
            Check(vm.Calendar.SelectedDate == plan.Blocks.Min(b => b.Date), "the month does not show the first written day");
            Check(vm.Calendar.ShowDoneMessage && vm.Calendar.Message.Contains(chosen.ToString()), $"no note of what was written: {vm.Calendar.Message}");
            Check(!vm.StudyPlanWaiting && vm.Inbox.All(e => !e.IsPlan), "the written draft is still waiting in the inbox");
        });

        Test("plan_discard_asks_twice_and_drops_the_draft", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var discard = Find<Button>(w, "PlanDiscard");
            Check(discard.Classes.Contains("dangerOutline") && !discard.Classes.Contains("danger"), "discard is not the outlined first step (design 24, 3.3)");
            discard.Command!.Execute(null);
            Pump();
            Check(vm.StudyPlan.DiscardArmed && discard.Classes.Contains("danger") && vm.StudyPlanWaiting,
                "the first press must only arm discarding");
            Check(Equals(discard.Content, Localizer.Get("Plan.DiscardArmed")), "the armed button does not say what the next press does");
            discard.Command!.Execute(null);
            Pump();
            Check(!vm.StudyPlanWaiting && !vm.ShowStudyPlan && vm.Inbox.All(e => !e.IsPlan), "the second press did not drop the draft");
        });

        Test("plan_back_and_escape_keep_the_draft_and_the_banner_reopens_it", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            PlanBlocks(w).Last().Command!.Execute(null); // one left out
            Pump();
            var keys = vm.StudyPlan.Plan!.Blocks.Select(b => b.Key).ToList();
            Find<Button>(w, "PlanBack").Command!.Execute(null);
            Pump();
            Check(vm.ShowCalendarMonth && vm.StudyPlanWaiting, "back did not keep the draft");
            var banner = Find<Border>(w, "PlanWaitingBanner");
            Check(banner.IsEffectivelyVisible, "the month does not say a draft is waiting");

            Find<Button>(w, "PlanWaitingView").Command!.Execute(null);
            Pump();
            Check(vm.ShowStudyPlan && vm.StudyPlan.Plan!.Blocks.Select(b => b.Key).SequenceEqual(keys), "the banner did not reopen the same draft");
            Check(vm.StudyPlan.HasRemoved, "the block left out was forgotten on the way back");

            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(vm.ShowCalendarMonth && vm.StudyPlanWaiting, "Escape did not go back to the month with the draft kept");

            // another page in between: the calendar comes back on its month, the draft still waiting
            vm.OpenStudyPlanCommand.Execute(null);
            vm.Navigate(NavPage.Today);
            vm.Navigate(NavPage.Calendar);
            Pump();
            Check(vm.ShowCalendarMonth && !vm.ShowStudyPlan && vm.StudyPlanWaiting, "leaving the calendar did not end plan mode");
        });

        Test("plan_entry_added_later_is_a_conflict_that_blocks_confirming", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var target = vm.StudyPlan.Plan!.Blocks.First(b => b.Date > DateTime.Today);
            var before = CountEntries(vm);

            // the student adds something at that time in the calendar, the ordinary way
            vm.StudyPlan.BackCommand.Execute(null);
            vm.Calendar.OpenForAdd(target.Date);
            vm.Calendar.FormTitle = "Club";
            vm.Calendar.FormStart = StudyPlanText.Clock(target.Start);
            vm.Calendar.FormEnd = StudyPlanText.Clock(target.Start + TimeSpan.FromHours(1));
            vm.Calendar.SaveCommand.Execute(null);
            Pump();

            vm.OpenStudyPlanCommand.Execute(null);
            Pump();
            var item = vm.StudyPlan.Days.SelectMany(d => d.Blocks).First(b => b.Key == target.Key);
            Check(item.IsConflict && item.SecondLine.Contains("Club"), "the overlapping block is not marked with what it overlaps");
            Check(Find<Border>(w, "PlanConflicts").IsEffectivelyVisible, "no strip says that blocks overlap");
            Check(!vm.StudyPlan.ConfirmCommand.CanExecute(null) && !Find<Button>(w, "PlanConfirm").IsEffectivelyEnabled,
                "confirm stays available over a conflict");

            // from the inbox: nothing written, the page opens on the problem
            vm.Navigate(NavPage.Inbox);
            Pump();
            vm.ConfirmIncomingCommand.Execute(vm.Inbox.First(e => e.IsPlan));
            Pump();
            Check(CountEntries(vm) == before + 1, "confirming from the inbox wrote over the conflict");
            Check(vm.ShowStudyPlan, "confirming from the inbox did not open the plan on the conflict");

            // leaving the block out settles it
            vm.StudyPlan.Days.SelectMany(d => d.Blocks).First(b => b.Key == target.Key).ToggleCommand.Execute(null);
            Pump();
            Check(vm.StudyPlan.ConfirmCommand.CanExecute(null) && !vm.StudyPlan.HasConflicts, "leaving the block out did not clear the conflict");
        });

        Test("plan_move_the_removed_keeps_the_chosen_and_finds_other_time", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var plan = vm.StudyPlan.Plan!;
            var removed = plan.Blocks.Last();
            vm.StudyPlan.Days.SelectMany(d => d.Blocks).First(b => b.Key == removed.Key).ToggleCommand.Execute(null);
            Pump();
            var kept = plan.Blocks.Where(b => b.Key != removed.Key).Select(b => (b.Date, b.Start, b.TaskKey)).ToHashSet();
            Find<Button>(w, "PlanReplan").Command!.Execute(null);
            Pump();
            var again = vm.StudyPlan.Plan!;
            Check(kept.All(k => again.Blocks.Any(b => (b.Date, b.Start, b.TaskKey) == k)), "a chosen block moved");
            Check(!again.Blocks.Any(b => b.Date == removed.Date && b.Start < removed.End && removed.Start < b.End),
                "the removed block's time was used again");
            Check(again.Blocks.Count(b => b.TaskKey == removed.TaskKey) == plan.Blocks.Count(b => b.TaskKey == removed.TaskKey),
                "the removed block did not get another time");
            Check(!vm.StudyPlan.HasRemoved && vm.StudyPlanWaiting, "the new draft is not the one waiting");
        });

        Test("plan_inbox_card_shows_the_week_and_confirms_in_one_press", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            vm.Navigate(NavPage.Inbox);
            Pump();
            var entry = vm.Inbox.First();
            Check(entry.IsPlan && entry.Tag == Localizer.Get("Plan.Inbox.Tag"), "the plan is not the first, tagged card");
            Check(entry.PlanThumb is { Days.Count: 7 } thumb && thumb.Days[0].IsToday, "the card's small week is not seven days from today");
            Check(entry.PlanThumb!.Days.All(d => d.Bars.Count <= PlanThumb.MaxBars), "a day shows more bars than fit");
            var plan = entry.Head.Plan!;
            for (var i = 0; i < 7; i++)
                Check(entry.PlanThumb.Days[i].HasDeadline == plan.Tasks.Any(t => t.Due.Date == DateTime.Today.AddDays(i)),
                    $"the deadline dot of day {i} is wrong");
            Check(!entry.CanRevise, "a plan offers the edit form");
            var thumbs = w.GetVisualDescendants().OfType<ContentControl>().Where(c => c.Name == "InboxPlanThumb" && c.IsEffectivelyVisible).ToList();
            Check(thumbs.Count == 1, $"expected one small week in the inbox, got {thumbs.Count}");
            Check(w.GetVisualDescendants().OfType<Button>().Count(b => b.Name == "RowPlanView" && b.IsEffectivelyVisible) == 1,
                "the plan card has no 'view plan'");

            var before = CountEntries(vm);
            vm.ConfirmIncomingCommand.Execute(entry);
            Pump();
            Check(CountEntries(vm) == before + plan.Blocks.Count, "confirming the card did not write the plan");
            Check(vm.IsInboxPage && vm.Toast.Contains(plan.Blocks.Count.ToString()), $"no note of what was written: {vm.Toast}");
            Check(vm.Inbox.All(e => !e.IsPlan), "the card stayed after confirming");
        });

        Test("plan_assistant_request_is_answered_by_the_program_with_the_week", (vm, w) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            var before = CountEntries(vm);
            vm.InputText = "帮我安排这周的复习";
            vm.SubmitInputCommand.Execute(null);
            Pump();
            var answer = vm.Chat[^1];
            // the program's sentence (5.5): the window, how many tasks and which, how many blocks and hours
            Check(!answer.IsPending && answer.Text.StartsWith("排了 ", StringComparison.Ordinal) && answer.Text.Contains("项任务：", StringComparison.Ordinal)
                  && answer.Text.Contains($"{StudyPlanText.ShortDate(DateTime.Today)}–{StudyPlanText.ShortDate(DateTime.Today.AddDays(6))}", StringComparison.Ordinal),
                $"unexpected answer: {answer.Text}");
            Check(answer.HasNote && answer.Note!.Contains("还没有写入"), "the answer does not say that nothing is written yet");
            Check(answer.HasPlan && answer.Plan!.OnGrey, "the answer has no small week (on the grey bubble)");
            Check(CountEntries(vm) == before && vm.StudyPlanWaiting, "the request wrote into the calendar or staged nothing");
            var view = w.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "AnswerPlanView" && b.IsEffectivelyVisible);
            Check(view is not null, "the answer has no 'view plan'");
            view!.Command!.Execute(null);
            Pump();
            Check(vm.ShowStudyPlan, "'view plan' in the answer did not open the page");

            // a request with a stated day and time is not a plan request: it goes to the model as before
            vm.InputText = "12 月 3 日安排两小时复习";
            vm.SubmitInputCommand.Execute(null);
            Pump();
            Check(!vm.Chat[^1].HasPlan, "a request with a stated time was taken for a plan request");
        });

        Test("plan_with_the_assistant_open_is_compact_and_fits", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            vm.ToggleAssistantCommand.Execute(null);
            for (var i = 0; i < 4; i++) Pump();
            Check(vm.StudyPlan.IsCompact, "the narrow page did not switch the blocks to compact");
            Check(PlanBlocks(w).All(b => !((PlanBlockItem)b.DataContext!).ShowCheck), "a narrow block still shows its tick");
            var legend = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "PlanLegend");
            var panel = (StackPanel)legend.ItemsPanelRoot!;
            var shownChips = panel.Children.Where(c => c.DesiredSize.Width > 0).ToList();
            var needed = shownChips.Sum(c => c.DesiredSize.Width) + (shownChips.Count - 1) * panel.Spacing;
            Check(needed <= legend.Bounds.Width + 0.5, $"the legend does not fit: {needed:F0} > {legend.Bounds.Width:F0}");
            Check(vm.StudyPlan.Legend.Count(c => c.IsShown) >= 2, "the legend fits only by folding almost every task away");
            var panelLeft = Rect(Find<Border>(w, "AssistantPanel"), w).X;
            Check(Rect(Find<Button>(w, "PlanConfirm"), w).Right <= panelLeft, "the confirm button runs under the assistant panel");
            Check(Rect(Find<Border>(w, "PlanGridCard"), w).Right <= panelLeft, "the grid runs under the assistant panel");

            vm.ToggleAssistantCommand.Execute(null);
            for (var i = 0; i < 4; i++) Pump();
            Check(!vm.StudyPlan.IsCompact && vm.StudyPlan.LegendLevel < StudyPlanViewModel.TightestLegend,
                "closing the assistant did not give the page its room back");
        });

        Test("plan_in_english_has_no_chinese_left", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            for (var i = 0; i < 3; i++) Pump();
            var page = w.GetVisualDescendants().OfType<StudyPlanPage>().First();
            var texts = page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)
                .Select(t => t.Text ?? string.Empty).Where(t => t.Length > 0).ToList();
            Check(texts.Count > 20, "the page shows hardly any text");
            var chinese = texts.Where(t => t.Any(c => c >= 0x4E00 && c <= 0x9FFF)).ToList();
            Check(chinese.Count == 0, $"Chinese left in the English plan: {string.Join(" | ", chinese.Take(5))}");

            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            Pump();
            Check(vm.ShowStudyPlan && vm.StudyPlan.TotalText.Contains("小时"), "the plan did not follow the language switch");
        });

        Test("plan_pointer_rest_shows_whole_names", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            vm.ToggleAssistantCommand.Execute(null); // narrow columns: names are cut on screen
            for (var i = 0; i < 4; i++) Pump();
            foreach (var button in PlanBlocks(w))
            {
                var item = (PlanBlockItem)button.DataContext!;
                Check(ToolTip.GetTip(button) is Control, $"{item.Title} has no pointer-rest note");
                Check(item.TipTitle.Contains(item.Title) && item.TipTitle.Contains(item.TimeText), $"the note does not name the whole block: {item.TipTitle}");
            }

            foreach (var busy in w.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "PlanBusy"))
                Check(ToolTip.GetTip(busy) is string tip && tip.Contains(((PlanBusyBox)busy.DataContext!).Title), "a grey entry has no whole-name note");

            // the month and the 7-day strip cut long titles too (the month shows titles with the assistant closed)
            vm.ToggleAssistantCommand.Execute(null);
            vm.StudyPlan.BackCommand.Execute(null);
            Pump();
            Pump();
            var chips = w.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("dayChip") && b.IsEffectivelyVisible).ToList();
            Check(chips.Count > 0 && chips.All(c => ToolTip.GetTip(c) is string { Length: > 0 }), "a month chip has no whole-name note");
            vm.Navigate(NavPage.Today);
            Pump();
            var stripChips = w.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("stripEntry") && b.IsEffectivelyVisible).ToList();
            Check(stripChips.Count > 0 && stripChips.All(c => ToolTip.GetTip(c) is Control && ((StripEntry)c.DataContext!).FullTip.Contains(((StripEntry)c.DataContext!).Title)), "a strip entry has no whole-name note");
        });

        Test("plan_guidance_chip_and_friday_afternoon", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var plan = vm.StudyPlan.Plan!;
            Check(plan.Guidance.Count == 1 && vm.StudyPlan.GuidanceTip.Contains(plan.Guidance[0]) && vm.StudyPlan.GuidanceText.Length > 0,
                $"the chip does not carry the guidance: {vm.StudyPlan.GuidanceText} / {vm.StudyPlan.GuidanceTip}");
            var friday = vm.StudyPlan.Days.First(d => d.Date.DayOfWeek == DayOfWeek.Friday);
            Check(friday.Washes.Any(x => x.HasLabel && x.Start == TimeSpan.FromHours(12) && x.End == TimeSpan.FromHours(18)),
                "Friday afternoon is not greyed with 'no study'");
            Check(!friday.Blocks.Any(b => b.Start < TimeSpan.FromHours(18) && b.End > TimeSpan.FromHours(12)), "a block lies in Friday afternoon");

            Find<Button>(w, "PlanGuidance").Command!.Execute(null);
            Pump();
            Check(vm.IsSandboxPage && vm.Sandbox.IsEditingGuidance, "the chip did not open the guidance on the AI notes page");
        });

        Test("plan_states_with_nothing_to_plan_and_too_little_room", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "plan-empty-zh");
            Pump();
            Check(vm.ShowStudyPlan && vm.StudyPlan.IsEmpty && Find<Border>(w, "PlanEmpty").IsEffectivelyVisible, "no empty state without tasks");
            Check(!vm.StudyPlanWaiting && !Find<Border>(w, "PlanGridCard").IsEffectivelyVisible, "an empty plan was staged or drawn");
            Find<Button>(w, "PlanGoTasks").Command!.Execute(null);
            Pump();
            Check(vm.IsTasksPage, "'go to tasks' did not go to the tasks page");
        });

        Test("plan_short_of_time_says_what_did_not_fit", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "plan-unplaced-zh");
            Pump();
            Check(vm.StudyPlan.HasUnplaced && Find<Border>(w, "PlanUnplaced").IsEffectivelyVisible, "no strip says what did not fit");
            Check(vm.StudyPlan.UnplacedText.Contains("期末考试") && vm.StudyPlan.UnplacedText.Contains("1.5"),
                $"the strip does not name the task and the hours: {vm.StudyPlan.UnplacedText}");
            Check(vm.StudyPlan.Legend.Any(c => c.IsShort), "the legend does not mark the task that did not fit");
            Check(vm.Inbox.First(e => e.IsPlan).PlanIsShort, "the inbox card does not say something did not fit");

            // the strip takes room from the grid: an hour stays 26 high and the hours scroll
            Pump();
            var scroll = Find<ScrollViewer>(w, "PlanScroll");
            Check(vm.StudyPlan.HourHeight >= StudyPlanViewModel.MinHourHeight, $"an hour is drawn {vm.StudyPlan.HourHeight:F1} high");
            Check(vm.StudyPlan.GridHeight > scroll.Bounds.Height, "the hours were squeezed instead of scrolling");
        });

        Test("plan_left_out_blocks_are_kept_with_the_draft_and_the_inbox_confirm_respects_them", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var plan = vm.StudyPlan.Plan!;
            var left = plan.Blocks.Last();
            vm.StudyPlan.Days.SelectMany(d => d.Blocks).First(b => b.Key == left.Key).ToggleCommand.Execute(null);
            Pump();

            // the choice lives with the draft: reading the draft again (as after a restart) still has it
            vm.StudyPlan.BackCommand.Execute(null);
            vm.Navigate(NavPage.Inbox);
            Pump();
            var card = vm.Inbox.First(e => e.IsPlan);
            Check(card.Head.Plan!.Blocks.Single(b => b.Key == left.Key).Chosen == false, "the source forgot the block left out");
            Check(card.DisplayTitle.StartsWith($"{plan.Blocks.Count - 1} ", StringComparison.Ordinal), $"the card counts the block left out: {card.DisplayTitle}");
            Check(card.PlanThumb!.Days.Sum(d => d.Bars.Count) <= plan.Blocks.Count - 1, "the card's small week still draws the block left out");

            // confirming from the inbox writes the chosen ones only
            var before = CountEntries(vm);
            vm.ConfirmIncomingCommand.Execute(card);
            Pump();
            Check(CountEntries(vm) == before + plan.Blocks.Count - 1, $"the inbox confirm wrote {CountEntries(vm) - before} of {plan.Blocks.Count - 1}");
            var leftWhen = WhenText.Block(left.Date, StudyPlanText.Clock(left.Start), StudyPlanText.Clock(left.End));   // the card's form (C11)
            Check(vm.Cards[0].Items.All(e => e.When != leftWhen || !e.Title.Contains(plan.TaskOf(left.TaskKey)!.Title)),
                "the block left out was written from the inbox");
        });

        Test("plan_ignored_from_the_inbox_shows_the_plan_and_leaves_nothing_behind", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            vm.Navigate(NavPage.Inbox);
            Pump();
            var card = vm.Inbox.First(e => e.IsPlan);
            Check(!card.HasTimeOrPlace && !card.PlaceMissing, "a plan card says it has no place");
            vm.IgnoreIncomingCommand.Execute(card);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Entry is { IsPlan: true } shown && shown.DisplayTitle == card.DisplayTitle,
                "the ignore dialog does not show the plan as its card does");
            // design 02, R34: its own question and one sentence about the blocks, never the plan repeated as a line
            Check(vm.Dialog.Title == Localizer.Get("Plan.DiscardTitle") && vm.Dialog.ShowBody
                  && vm.Dialog.Body == string.Format(Localizer.Get("Plan.DiscardBody"), card.Head.Plan!.Blocks.Count(b => b.Chosen)),
                $"the discard question is not worded as R34: {vm.Dialog.Title} / {vm.Dialog.Body}");
            Check(vm.Dialog.Buttons.Count == 2 && vm.Dialog.Buttons[0].Text == Localizer.Get("Plan.Discard") && vm.Dialog.Buttons[0].Danger,
                "the discard question does not offer a red 放弃 and 取消");
            Check(card.SecondaryLabel == Localizer.Get("Plan.Discard"), "the plan card's second button is not 放弃");
            var yes = vm.Dialog.Buttons.First(b => b.Primary);
            yes.Command.Execute(null);
            Pump();
            Check(!vm.StudyPlanWaiting && vm.StudyPlan.Plan is null, "the ignored plan is still kept somewhere");
            vm.OpenStudyPlanCommand.Execute(null);
            Pump();
            Check(!vm.ShowStudyPlan && vm.Calendar.ShowErrorMessage, "the ignored plan could still be opened");
        });

        Test("plan_third_overlapping_entry_is_folded_into_the_box_that_covers_it", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var freeDay = vm.StudyPlan.Days.FirstOrDefault(d => d.Blocks.Count == 0 && d.Busy.Count == 0);
            Check(freeDay is not null, "the demo week has no free day to test on");
            var free = freeDay!.Date;
            vm.StudyPlan.BackCommand.Execute(null);
            foreach (var (title, start, end) in new[] { ("A", "10:00", "12:00"), ("B", "10:00", "11:00"), ("C", "10:30", "14:00") })
            {
                vm.Calendar.OpenForAdd(free);
                vm.Calendar.FormTitle = title;
                vm.Calendar.FormStart = start;
                vm.Calendar.FormEnd = end;
                vm.Calendar.SaveCommand.Execute(null);
            }

            vm.OpenStudyPlanCommand.Execute(null);
            Pump();
            var day = vm.StudyPlan.Days.First(d => d.Date == free);
            Check(day.Busy.Count == 2, $"expected two boxes side by side, got {day.Busy.Count}");
            var folded = day.Busy.Single(b => b.Text.EndsWith("+1", StringComparison.Ordinal));
            Check(folded.End == TimeSpan.FromHours(14), $"the folded entry's time is not covered: the box ends {folded.End}");
            Check(folded.Tip.Contains('C') && folded.Tip.Contains("14:00"), $"the folded entry is not named on the box: {folded.Tip}");
        });

        Test("plan_an_early_entry_stretches_the_hours_but_the_page_opens_on_the_day", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var freeDay = vm.StudyPlan.Days.FirstOrDefault(d => d.Blocks.Count == 0 && d.Busy.Count == 0);
            Check(freeDay is not null, "the demo week has no free day to test on");
            var free = freeDay!.Date;
            vm.StudyPlan.BackCommand.Execute(null);
            vm.Calendar.OpenForAdd(free);
            vm.Calendar.FormTitle = "Early flight";
            vm.Calendar.FormStart = "0:00";
            vm.Calendar.FormEnd = "1:00";
            vm.Calendar.SaveCommand.Execute(null);
            vm.OpenStudyPlanCommand.Execute(null);
            for (var i = 0; i < 4; i++) Pump();
            Check(vm.StudyPlan.FirstHour == 0, $"the hours do not reach the early entry: from {vm.StudyPlan.FirstHour}");
            var scroll = Find<ScrollViewer>(w, "PlanScroll");
            Check(vm.StudyPlan.ScrollTargetY > 0 && Math.Abs(scroll.Offset.Y - Math.Min(vm.StudyPlan.ScrollTargetY,
                    scroll.Extent.Height - scroll.Viewport.Height)) < 2,
                $"the page did not open on the planned hours: offset {scroll.Offset.Y:F0}, target {vm.StudyPlan.ScrollTargetY:F0}");
        });

        Test("plan_a_subject_keeps_the_colour_the_student_chose", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var chip = vm.StudyPlan.Legend[0];
            var task = chip.TaskKey;
            chip.PickColorCommand.Execute(null);
            Pump();
            var panel = vm.StudyPlan.Colors;
            Check(panel.IsOpen && Find<Border>(w, "PlanColorPanel").IsEffectivelyVisible, "the chip did not open the colour panel");
            Check(panel.Subject == "SAD", $"the subject was not guessed from the name: '{panel.Subject}'");
            Check(panel.IsAuto && panel.Swatches.Count == PlanColors.Count, "the panel does not start on automatic with every colour");

            panel.Swatches.First(s => s.Hue == 6).PickCommand.Execute(null);
            Pump();
            Check(vm.StudyPlan.Legend.First(c => c.TaskKey == task).Hue == "PlanHue6", "the chip did not take the chosen colour");
            var blocks = vm.StudyPlan.Days.SelectMany(d => d.Blocks).Where(b => b.Title == chip.FullTitle).ToList();
            Check(blocks.Count > 0 && blocks.All(b => b.Hue == "PlanHue6" && b.Tint == "PlanTint6"), "the task's blocks did not take the colour");
            Check(panel.Swatches.Single(s => s.IsSelected).Hue == 6 && !panel.IsAuto, "the panel does not mark the chosen colour");
            var card = vm.Inbox.First(e => e.IsPlan);
            Check(card.PlanThumb!.Days.SelectMany(d => d.Bars).Contains("PlanHue6"), "the inbox card's small week kept the old colour");
            Check(vm.StudyPlan.Legend.Where(c => c.TaskKey != task).All(c => c.Hue != "PlanHue6"), "another task got the same colour automatically");

            // a word that is not in the name cannot be the subject
            panel.Subject = "Software";
            panel.Swatches.First(s => s.Hue == 7).PickCommand.Execute(null);
            Check(panel.HasMessage && vm.StudyPlan.Legend.First(c => c.TaskKey == task).Hue == "PlanHue6", "a subject that is not in the name was accepted");
            panel.Subject = "SAD";

            // kept for later plans: a new draft still draws the subject in that colour
            Find<Button>(w, "PlanReplan").Command!.Execute(null);
            Pump();
            Check(vm.StudyPlan.Legend.First(c => c.FullTitle == chip.FullTitle).Hue == "PlanHue6", "a new plan forgot the subject's colour");

            // Escape closes the panel first, then the page
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!panel.IsOpen && vm.ShowStudyPlan, "Escape did not close the colour panel first");

            // automatic again
            vm.StudyPlan.Legend.First(c => c.FullTitle == chip.FullTitle).PickColorCommand.Execute(null);
            panel.AutoCommand.Execute(null);
            Pump();
            Check(panel.IsAuto && vm.StudyPlan.Legend.First(c => c.FullTitle == chip.FullTitle).Hue != "PlanHue6",
                "automatic did not take the colour back");
        });

        Test("plan_subject_guesses", (_, _) =>
        {
            var cases = new (string Title, string Subject)[]
            {
                ("读 SAD 第 5 讲", "SAD"), ("交 SDLC 小组报告", "SDLC"), ("交SDLC小组报告", "SDLC"), ("组织行为学测验", "组织行为学"),
                ("数据库大作业", "数据库"), ("AKP202w 组织行为学 测试一", "AKP202w"), ("期末考试", "期末考试"),
                ("Read SAD lecture 5", "SAD"), ("Org behaviour quiz", "Org behaviour"), ("Database project", "Database"),
            };
            foreach (var (title, subject) in cases)
                Check(PlanColors.GuessSubject(title) == subject, $"'{title}' guessed as '{PlanColors.GuessSubject(title)}', expected '{subject}'");

            // the longest matching subject wins, and automatic colours avoid the chosen ones
            var tasks = new List<PlanTask> { new("a", "SAD quiz", DateTime.Today), new("b", "SAD lab report", DateTime.Today), new("c", "Maths", DateTime.Today) };
            var hues = PlanColors.Assign(tasks, [new SubjectColor("SAD", 3), new SubjectColor("SAD lab", 5)]);
            Check(hues["a"] == 3 && hues["b"] == 5, "the longest subject did not win");
            Check(hues["c"] != 3 && hues["c"] != 5, "an automatic colour took a chosen one");

            // more subjects than colours: every colour is used before any repeats, then they repeat evenly
            var many = Enumerable.Range(1, PlanColors.Count + 3).Select(i => new PlanTask($"k{i}", $"Subject {i}", DateTime.Today)).ToList();
            var spread = PlanColors.Assign(many, []);
            Check(spread.Values.All(h => h >= 1 && h <= PlanColors.Count), "a colour outside the palette was handed out");
            Check(many.Take(PlanColors.Count).Select(t => spread[t.Key]).Distinct().Count() == PlanColors.Count,
                "a colour repeated before every colour was used");
            Check(spread.Values.GroupBy(h => h).Max(g => g.Count()) == 2, "the colours do not repeat evenly");
        });

        Test("plan_follows_a_language_switch_with_the_draft_read_again", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            Check(!vm.StudyPlan.Legend[0].Name.Any(c => c >= 0x4E00 && c <= 0x9FFF), "the English plan starts with a Chinese name");
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            Pump();
            Check(vm.StudyPlan.Legend[0].Name.Any(c => c >= 0x4E00 && c <= 0x9FFF), $"the legend stayed English: {vm.StudyPlan.Legend[0].Name}");
            Check(vm.StudyPlan.Days.SelectMany(d => d.Blocks).All(b => b.Title.Any(c => c >= 0x4E00 && c <= 0x9FFF)), "a block title stayed English");
        });

        Test("plan_answers_when_nothing_fits_and_when_a_draft_is_waiting", (vm, w) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            vm.Navigate(NavPage.Sandbox);
            vm.Sandbox.EditGuidanceCommand.Execute(null);
            vm.Sandbox.GuidanceDraft = "每天最多 0.5 小时";
            vm.Sandbox.SaveGuidanceCommand.Execute(null);
            Pump();

            vm.InputText = "帮我安排这周的复习";
            vm.SubmitInputCommand.Execute(null);
            Pump();
            var none = vm.Chat[^1];
            Check(none.HasPlanStart && !none.HasPlanOpen && !vm.StudyPlanWaiting, "a plan where nothing fits still staged or has no way to the page");
            var start = w.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "AnswerPlanStart" && b.IsEffectivelyVisible);
            Check(start is not null, "the answer has no 'view plan' when nothing fitted");
            start!.Command!.Execute(null);
            Pump();
            Check(vm.ShowStudyPlan && vm.StudyPlan.ShowRetry && vm.StudyPlan.HasUnplaced, "the page does not show what did not fit");

            // with room again, the first request drafts; the second reopens and says so
            vm.Navigate(NavPage.Sandbox);
            vm.Sandbox.EditGuidanceCommand.Execute(null);
            vm.Sandbox.GuidanceDraft = "周五下午不排复习。";
            vm.Sandbox.SaveGuidanceCommand.Execute(null);
            vm.InputText = "帮我安排这周的复习";
            vm.SubmitInputCommand.Execute(null);
            Pump();
            Check(vm.Chat[^1].Text.StartsWith("排了 ", StringComparison.Ordinal), $"unexpected first answer: {vm.Chat[^1].Text}");
            vm.InputText = "帮我安排这周的复习";
            vm.SubmitInputCommand.Execute(null);
            Pump();
            Check(vm.Chat[^1].Text.StartsWith("今天已经排过一份学习计划草稿", StringComparison.Ordinal), $"asking again did not say the draft was waiting: {vm.Chat[^1].Text}");
            Check(!vm.Chat[^1].Text.Contains("。 "), "the Chinese answer puts a space between sentences");
        });

        Test("plan_disabled_confirm_looks_disabled_and_one_line_names_are_cut_at_the_end", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "plan-conflict-zh");
            for (var i = 0; i < 3; i++) Pump();
            var confirm = Find<Button>(w, "PlanConfirm");
            Check(!confirm.IsEffectivelyEnabled, "confirm is available over a conflict");
            var presenter = confirm.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
            Check(presenter.Background is ISolidColorBrush { Color: var c } && c == Color.Parse("#FFEEF0F7"),   // design 08, G2: the one disabled look (ButtonOffBg)
                $"the unavailable confirm is drawn like an available one: {presenter.Background}");

            // a one-line block name is cut where the line is full, not at the last space
            foreach (var title in w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("blockTitle")))
            {
                var item = (PlanBlockItem)title.DataContext!;
                if (item.TitleLines == 1) Check(title.TextWrapping == TextWrapping.NoWrap, $"'{item.Title}' wraps on one line");
            }
        });

        Test("plan_calendar_entries_can_be_drawn_another_way", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            Check(vm.StudyPlan.Days.SelectMany(d => d.Busy).All(b => b.Fill == "PlanBusyGreyFill" && b.HasBar),
                "calendar entries do not start grey with a side bar");
            Find<Button>(w, "PlanBusyChip").Command!.Execute(null);
            Pump();
            Check(vm.StudyPlan.Looks.IsOpen && Find<Border>(w, "PlanLookPanel").IsEffectivelyVisible && !vm.StudyPlan.Colors.IsOpen,
                "the calendar chip did not open the look panel");
            vm.StudyPlan.Looks.Options.Single(o => o.Key == "navy").PickCommand.Execute(null);
            Pump();
            Check(vm.StudyPlan.Days.SelectMany(d => d.Busy).All(b => b.Fill == "PlanBusyNavyFill" && !b.HasBar && b.Ink == "PlanBusyNavyInk"),
                "the entries did not turn navy");
            Check(vm.StudyPlan.Looks.Options.Single(o => o.IsSelected).Key == "navy", "the panel does not mark navy");

            // kept: the page opened again still draws navy, and opens without the panel
            vm.StudyPlan.BackCommand.Execute(null);
            vm.OpenStudyPlanCommand.Execute(null);
            Pump();
            Check(vm.StudyPlan.BusyLook.Key == "navy" && !vm.StudyPlan.Looks.IsOpen, "the look was not kept, or the panel stayed open");

            // Escape closes the panel before the page; the two panels never show together
            vm.StudyPlan.OpenLooksCommand.Execute(null);
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!vm.StudyPlan.Looks.IsOpen && vm.ShowStudyPlan, "Escape did not close the look panel first");
            vm.StudyPlan.OpenLooksCommand.Execute(null);
            vm.StudyPlan.Legend[0].PickColorCommand.Execute(null);
            Check(vm.StudyPlan.Colors.IsOpen && !vm.StudyPlan.Looks.IsOpen, "both panels are open at once");
        });
        Test("data_folder_copy_runs_with_progress_and_says_restart_only_after_it_worked", (_, _) =>
        {
            var gate = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var source = new RecordingSource { DataRootGate = gate };
            var shell = new ShellViewModel(source);
            Pump();
            var storage = shell.Settings.Storage;
            storage.DataRootText = "D:\\made-up-data";
            storage.ApplyDataRootCommand.Execute(null);
            PumpUntil(() => storage.HasStatus && source.DataRootsAsked.Count == 1, "the copy to start"); // the folder is looked at first (design 49, 5-4)
            Pump();
            Check(storage.IsCopying && !storage.ApplyDataRootCommand.CanExecute(null), "the copy does not show it runs, or the button can be pressed again");
            Check(storage.Status == string.Format(Localizer.Get("Settings.Storage.Copying"), 45), $"the copy's progress is not shown: {storage.Status}");
            storage.ApplyDataRootCommand.Execute(null);
            Pump();
            Check(source.DataRootsAsked.Count == 1, "a second press started a second copy");

            // a failure: its sentence, and the button works again (nothing was saved)
            gate.SetResult("made-up failure sentence");
            PumpUntil(() => !storage.IsCopying, "the copy to end");
            Check(storage.Status == "made-up failure sentence" && storage.ApplyDataRootCommand.CanExecute(null), "the failure is not said, or the button stays off");

            // success: the restart sentence
            source.DataRootGate = null;
            storage.ApplyDataRootCommand.Execute(null);
            PumpUntil(() => !storage.IsCopying, "the second copy to end");
            Check(storage.Status == Localizer.Get("Settings.Storage.Restart"), $"success does not ask for a restart: {storage.Status}");
        });

        Test("startup_notice_is_said_once_in_a_dialog", (_, _) =>
        {
            var quiet = new ShellViewModel(new RecordingSource());
            Pump();
            Check(!quiet.Dialog.IsOpen, "a dialog opened with nothing to say");
            var shell = new ShellViewModel(new RecordingSource { StartupNotice = "made-up start-up sentence" });
            Pump();
            Check(shell.Dialog.IsOpen && shell.Dialog.Kind == DialogKind.Info && shell.Dialog.Body == "made-up start-up sentence"
                  && shell.Dialog.Title == Localizer.Get("Startup.NoticeTitle"), "the start-up notice is not shown");
        });

        Test("confirm_that_finishes_later_removes_the_card_it_confirmed", (_, _) =>
        {
            using var hold = new ManualResetEventSlim(false);
            var source = new RecordingSource { HoldConfirm = hold };
            source.ExtraRows.Add(new CardItem("Second item", "11/29 9am – 10am", "From example.org") { Ref = "p2" });
            var shell = new ShellViewModel(source);
            Pump();
            var pending = shell.Cards[1];
            var first = pending.Items.First(i => i.Ref == "p1");
            var second = pending.Items.First(i => i.Ref == "p2");

            shell.ConfirmIncomingCommand.Execute(first);
            Pump();
            // the card being written says so and its buttons are off at once; the other card is untouched
            var writing = shell.Inbox.FirstOrDefault(e => e.Rows.Contains(first));
            Check(writing is { IsConfirming: true, PrimaryEnabled: false, CanDecide: false },
                "the confirmed card's buttons did not go grey while it was written");
            Check(shell.Inbox.FirstOrDefault(e => e.Rows.Contains(second)) is { IsConfirming: false, CanDecide: true },
                "the other card was greyed out too");
            // while the first is still being written, the student ignores the second
            shell.IgnoreIncomingCommand.Execute(second);
            Pump();
            Check(shell.Dialog.Kind == DialogKind.IgnoreConfirm, "the ignore question did not open during a confirmation");
            shell.Dialog.Buttons.First(b => b.Primary).Command.Execute(null);
            Pump();
            // a second confirm while one runs only says so
            shell.ConfirmIncomingCommand.Execute(first);
            Pump();
            hold.Set();
            PumpConfirmation(shell);

            var left = pending.Items.Select(i => i.Ref).ToList();
            Check(source.Confirmed.Count == 1 && source.Confirmed[0] == first, $"confirmed {source.Confirmed.Count} time(s)");
            Check(source.Ignored.Contains(second), "the second card was not ignored");
            Check(!left.Contains("p1") && !left.Contains("p2"), $"cards still pending: {string.Join(",", left)}");
        });

        Test("plan_numbers_count_only_blocks_still_chosen_and_not_over", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            try
            {
                var plan = PlanSnapshot(
                [
                    new("over", "t1", DateTime.Today, TimeSpan.FromHours(9), TimeSpan.FromHours(10)),
                    new("left", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5), Chosen: false),
                    new("a", "t1", DateTime.Today.AddDays(2), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5)),
                    new("b", "t2", DateTime.Today.AddDays(3), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5)),
                ]);
                Check(plan.LiveBlocks.Select(b => b.Key).SequenceEqual(["a", "b"]), "live blocks are not the chosen ones still to come");
                Check(StudyPlanText.InboxTitle(plan) == "2 个时间段 · 共 3 小时", $"the card counts more than the live blocks: {StudyPlanText.InboxTitle(plan)}");
                var range = $"{StudyPlanText.ShortDate(DateTime.Today)}–{StudyPlanText.ShortDate(DateTime.Today.AddDays(6))}";
                Check(StudyPlanText.InboxFacts(plan) == $"{range} · 2 项任务 · 都排在截止之前", $"the facts are not the window and the tasks: {StudyPlanText.InboxFacts(plan)}");
                Check(PlanThumb.From(plan, onGrey: false).Days.Sum(d => d.Bars.Count) == 2, "the small week draws blocks that are left out or over");
                Check(StudyPlanText.Reply(plan).StartsWith($"排了 {range}，2 项任务：", StringComparison.Ordinal), $"the answer counts otherwise: {StudyPlanText.Reply(plan)}");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.English);
            }
        });

        Test("plan_older_draft_says_when_it_was_made", (_, _) =>
        {
            var source = new RecordingSource
            {
                PlanDraft = PlanSnapshot([new("a", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5))]) with
                {
                    DraftedOn = DateTime.Today.AddDays(-2), Passed = 3,
                },
            };
            var (shell, window) = PlanShell(source);
            try
            {
                Localizer.SetLanguage(Localizer.Chinese);
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                var expected = $"这份草稿是 {StudyPlanText.ShortDate(DateTime.Today.AddDays(-2))} 排的，其中 3 段已经过去。";
                Check(shell.StudyPlan.StaleText == expected && Find<TextBlock>(window, "PlanStale").IsEffectivelyVisible,
                    $"an older draft does not say when it was made: {shell.StudyPlan.StaleText}");
                Check(Find<TextBlock>(window, "PlanRange").Text!.Contains("1 项任务", StringComparison.Ordinal), "the range line does not count the tasks");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.English);
                window.Close();
                Pump();
            }
        });

        Test("plan_past_exams_and_late_tasks_are_listed", (_, _) =>
        {
            var source = new RecordingSource
            {
                PlanDraft = PlanSnapshot([new("a", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5))],
                    late: true) with { PastExams = ["Quiz 1"], TooLate = 2 },
            };
            var (shell, window) = PlanShell(source);
            try
            {
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                var plan = shell.StudyPlan;
                Check(plan.HasPastExams && plan.PastExamsText.Contains("Quiz 1", StringComparison.Ordinal), "a past exam is not named");
                Check(plan.HasTooLate && plan.TooLateText.StartsWith("2 unfinished tasks", StringComparison.Ordinal), $"work too late is not counted: {plan.TooLateText}");
                Check(Find<Button>(window, "PlanTooLateGo").IsEffectivelyVisible, "the too-late strip has no way to the tasks page");
                Check(StudyPlanText.InboxFacts(plan.Plan!).Contains("1 block is for a task past its deadline", StringComparison.Ordinal),
                    $"the facts still say all before their deadlines: {StudyPlanText.InboxFacts(plan.Plan!)}");
                var chip = plan.Legend.Single(c => c.TaskKey == "t2");
                Check(chip.DueText == "2 d late" && chip.IsSoon, $"a late task's chip does not say how late in red: {chip.DueText}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("plan_already_covered_leads_to_the_calendar", (_, _) =>
        {
            var next = DateTime.Today.AddDays(2).AddHours(19);
            var covered = PlanSnapshot([]) with { Reference = null, Covered = new PlanCovered(["Essay"], 2, next) };
            var source = new RecordingSource { PlanDraft = covered };
            var (shell, window) = PlanShell(source);
            try
            {
                shell.PlanStudyCommand.Execute(null);
                Pump();
                var plan = shell.StudyPlan;
                Check(plan.IsCovered && !plan.ShowGrid && !plan.ShowRetry && Find<Border>(window, "PlanCovered").IsEffectivelyVisible,
                    "an already-planned week does not show its card");
                Check(plan.CoveredText.StartsWith("These already have enough study time in your calendar: Essay.", StringComparison.Ordinal)
                      && plan.CoveredText.Contains("2 blocks are still to come", StringComparison.Ordinal), $"the card's words: {plan.CoveredText}");
                Find<Button>(window, "PlanGoCalendar").Command!.Execute(null);
                Pump();
                Check(!shell.ShowStudyPlan && shell.Calendar.SelectedDate.Date == next.Date, "去日历 does not open the day of the next entry");

                // the assistant: the same card offers 去日历 instead of 查看计划
                source.NextReply = new AssistantReply("These already have enough study time in your calendar: Essay.", [], covered);
                shell.InputText = "plan my revision";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Check(shell.Chat[^1] is { HasPlanCalendar: true, HasPlanOpen: false, HasPlanStart: false }, "the answer does not lead to the calendar");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("plan_replan_that_places_nothing_keeps_the_draft_and_says_so", (_, _) =>
        {
            var draft = PlanSnapshot([new("a", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5))]);
            var source = new RecordingSource { PlanDraft = draft, ReplanResult = draft with { Notice = "No new blocks came out this time (there is no free time); the draft is unchanged." } };
            var (shell, window) = PlanShell(source);
            try
            {
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                shell.StudyPlan.ReplanCommand.Execute(null);
                Pump();
                Check(shell.StudyPlan.IsStaged && shell.StudyPlan.Message.StartsWith("No new blocks", StringComparison.Ordinal)
                      && shell.StudyPlan.MessageIsNotice, "a kept draft does not say so in the notice colour");
                Check(shell.StudyPlan.Plan!.Blocks.Count == 1, "the draft changed");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("plan_answer_uses_the_sources_sentence_and_offers_to_plan", (_, _) =>
        {
            var draft = PlanSnapshot([new("a", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5))]);
            var source = new RecordingSource { NextReply = new AssistantReply("Planned the week (the program's own words).", ["Nothing is written yet."], draft) };
            var (shell, window) = PlanShell(source);
            try
            {
                shell.InputText = "plan my revision";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Check(shell.Chat[^1].Text == "Planned the week (the program's own words)." && shell.Chat[^1].Note == "Nothing is written yet."
                      && shell.Chat[^1].HasPlanOpen, $"the bubble does not use the source's sentence and note: {shell.Chat[^1].Text}");

                source.NextReply = new AssistantReply("No study plan draft is waiting for you.", [], null, OfferPlan: true);
                shell.InputText = "cancel my study plan";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Check(shell.Chat[^1] is { HasPlanOffer: true, HasPlan: false }, "a view or cancel with no draft does not offer to plan");
                var offer = window.GetVisualDescendants().OfType<Button>().LastOrDefault(b => b.Name == "AnswerPlanOffer" && b.IsEffectivelyVisible);
                Check(offer is not null && offer.Content as string == Localizer.Get("Plan.Entry"), "the offer is not the 排学习计划 button");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("plan_expired_draft_notice_is_shown_once", (_, _) =>
        {
            var source = new RecordingSource { PlanNotice = "The earlier study plan draft (made on 12/1) had only blocks that are already over, so it was withdrawn." };
            var shell = new ShellViewModel(source);
            Pump();
            shell.ReloadBoards();
            Check(shell.Toast.StartsWith("The earlier study plan draft", StringComparison.Ordinal), $"the withdrawn draft is not said: {shell.Toast}");
            shell.ReloadBoards();
            Check(source.PlanNotice is null, "the notice was not taken");
        });

        Test("plan_done_toast_counts_what_was_written", (_, _) =>
        {
            var draft = PlanSnapshot(
            [
                new("a", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5)),
                new("b", "t1", DateTime.Today.AddDays(2), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5)),
                new("c", "t2", DateTime.Today.AddDays(3), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5)),
            ]);
            var source = new RecordingSource { PlanDraft = draft, PlanWrites = ["b"] };
            var (shell, window) = PlanShell(source);
            try
            {
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                shell.StudyPlan.ConfirmCommand.Execute(null);
                Pump();
                Check(shell.Toast == StudyPlanText.Counted("Plan.Done", 1, 1), $"the toast counts what was asked, not what was written: {shell.Toast}");
                Check(shell.Calendar.SelectedDate.Date == DateTime.Today.AddDays(2), "the calendar does not go to the first day written");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("plan_legend_says_the_estimate_and_how_late", (_, _) =>
        {
            var source = new RecordingSource { PlanDraft = PlanSnapshot([new("a", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5))], late: true) };
            var (shell, window) = PlanShell(source);
            try
            {
                Localizer.SetLanguage(Localizer.Chinese);
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                var exam = shell.StudyPlan.Legend.Single(c => c.TaskKey == "t1");
                var late = shell.StudyPlan.Legend.Single(c => c.TaskKey == "t2");
                Check(exam.Tip.Contains("按考试类估计：共 4.5 小时（3 段 × 1.5 小时）", StringComparison.Ordinal), $"the estimate is not said: {exam.Tip}");
                Check(late.DueText == "已过 2 天" && late.Tip.Contains("已过截止 2 天", StringComparison.Ordinal), $"how late is not said: {late.DueText} / {late.Tip}");
                Check(StudyPlanText.Due(DateTime.Today.AddDays(8), DateTime.Today) == WhenText.Date(DateTime.Today.AddDays(8))
                      && !StudyPlanText.Due(DateTime.Today.AddDays(8), DateTime.Today).Contains("下", StringComparison.Ordinal),
                    "a deadline a week away is still said as \"next Mon\"");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.English);
                window.Close();
                Pump();
            }
        });

        Test("plan_guards_a_snapshot_that_breaks_the_rules", (_, _) =>
        {
            var today = DateTime.Today;
            var tasks = new List<PlanTask> { new("t", "Essay", today.AddDays(3)) };
            var blocks = new List<PlanBlock>
            {
                new("old", "t", today.AddDays(-1), TimeSpan.FromHours(10), TimeSpan.FromHours(11)),
                new("gone", "t", today, TimeSpan.FromHours(9), TimeSpan.FromHours(10)),
                // a calendar entry at exactly the same time: a real conflict now (R16), never taken for the block itself
                new("clash", "t", today.AddDays(1), TimeSpan.FromHours(14), TimeSpan.FromHours(15), ConflictWith: "Essay"),
                new("ok", "t", today.AddDays(2), TimeSpan.FromHours(14), TimeSpan.FromHours(15)),
            };
            var busy = new List<PlanBusy> { new(today.AddDays(1), TimeSpan.FromHours(14), TimeSpan.FromHours(15), "Essay") };
            var source = new RecordingSource
            {
                // starts yesterday, the clock at 11:00
                PlanDraft = new StudyPlanSnapshot(today.AddDays(-1), 7, today.AddHours(11), TimeSpan.FromHours(9), TimeSpan.FromHours(22),
                    tasks, blocks, busy, [], [], [], [], "r1"),
            };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                var plan = shell.StudyPlan;
                Check(shell.ShowStudyPlan, "the crafted draft did not open");
                Check(plan.Days[0].Washes.Any(x => x.Start == TimeSpan.FromHours(plan.FirstHour) && x.End == TimeSpan.FromHours(plan.LastHour)),
                    "a day already gone is not greyed out");
                var items = plan.Days.SelectMany(d => d.Blocks).ToList();
                Check(items.Single(b => b.Key == "old").IsOver && items.Single(b => b.Key == "gone").IsOver && !items.Single(b => b.Key == "ok").IsOver,
                    "blocks already over are not marked");
                Check(!items.Single(b => b.Key == "old").ToggleCommand.CanExecute(null), "a block already over can be chosen");
                Check(plan.Days.SelectMany(d => d.Busy).Any(b => b.Title == "Essay"), "the calendar entry at the block's own time is hidden");
                Check(items.Single(b => b.Key == "clash").IsConflict && plan.HasConflicts, "the entry at the same time is not a conflict");
                Check(!plan.CanConfirm && !plan.ConfirmCommand.CanExecute(null), "confirm can be pressed over a conflict");
                plan.ConfirmCommand.Execute(null);
                Pump();
                Check(source.PlanConfirmed.Count == 0, $"confirm asked for {string.Join(",", source.PlanConfirmed.SelectMany(c => c))}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });
        // ---- the school portal (plan section 十.3): Program.Portal.cs ----
        PortalTests();
        // ---- mail reading (design 11): Program.Mail.cs ----
        MailTests();
        // ---- the calendar and the reminders from one list (design 12): Program.Calendar.cs ----
        CalendarTests();
        // ---- models (design 04): Program.Models.cs ----
        ModelTests();
        CloudAccountTests(); // design 45, 1-4: Program.CloudAccounts.cs
        // ---- request routes, the guide, the AI notes' records (design 05): Program.Routes.cs ----
        RouteTests();
        GuideChipTests();
        DeleteListTests(); // C13
        ChipTests(); // [C09] design 22, R20
        MailTodayTests();
        ImportantSenderTests();
        IconTests();
        MailReportTests();
        MailWebTests(); // review 12-24
        ReminderDoneTests();
        LinkTests();
        PlaceTests(); // design 48, 4-10: Program.Place.cs
        PortalChatTests(); // design 48, 4-8: Program.PortalChat.cs
        UpgradeCopyTests(); // 12-19, pending line 1565: Program.UpgradeCopy.cs
        UndoTests(); // design 48, 4-3: Program.Undo.cs
        NoticeTests(); // design 48, 4-4: Program.Notices.cs
        ReaderQuickTests();
        ExamHintTests(); // design 47, 3-2
        AvatarTests();
        ReaderKeyTests();
        WaitingTests();
        MapViewTests();
        NodeCardTests(); // design 33, N1
        DocxTests(); // design 33, N3
        FlowTests(); // design 33, N2
        TodayRoomTests(); // 12-10 window-size rulings
        ReminderFoldTests(); // 12-10 walk-through ruling
        ReminderStayTests(); // user, 12-24: an important card waits
        ReminderCoverTests(); // line C, 12-19: the reminder list under the cards, the folded button over To confirm's title
        WindowWalkTests(); // 12-23, what the walk through the real window found
        WalkTests(); // 12-24, the walk through the course version: Program.Walk.cs
        PagesWalkTests(); // 12-24, the walk through the packed program: Program.PagesWalk.cs
        LanguageLeftTests(); // 12-24, what was said before the language changed: Program.LanguageLeft.cs
        InterfaceShellTests(); // 12-24, line J: the look of the shell's pages
        KeptWordsTests(); // 12-23, what the review found: words that were lost, buttons that meant something else
        ReaderSmallTests(); // 12-10 walk-through ruling, intensive reading
        PlanIssueTests();
        CardRawTests();
        McpTests();
        GuidanceLabelTests();
        PlanMaterialTests(); // design 31, part B (C20): Program.PlanMaterials.cs
        ClashTests(); // C19, design 31 part A: Program.Clash.cs
        FormClashTests(); // C19 step 3, design 31 R11: Program.FormClash.cs
        DayClashTests(); // C19 step 6, design 31 R13: Program.DayClash.cs
        MoveClashTests(); // C19 step 6b, design 31 R8b: Program.MoveClash.cs
        DayMarkTests(); // design 58: Program.DayMarks.cs
        StripTitleTests(); // open item 606: Program.StripTitle.cs
        StripEditTests(); // user 12-24, design 62: Program.StripEdit.cs
        ChatCardTests(); // C12, design 22 4.1 and 7.2, design 40 section 3: Program.ChatCard.cs
        ConversationTests(); // design 32
        SearchTests();
        RevealTests(); // design 46, 2-2: Program.Reveal.cs
        DecisionButtonTests(); // user 12-17: Program.DecisionButtons.cs
        SearchListOverRemindersTests(); // 12-17 real-window check: Program.SearchOverReminders.cs
        ReimportTests(); // design 46, 2-3: Program.Reimport.cs
        LectureTests(); // design 47, 3-7: Program.Lectures.cs
        KnowledgeFilterTests(); // design 46, 2-3 R6: Program.KnowledgeFilters.cs
        CanvasTests();
        CalendarTailTests();
        CalendarExportTests(); // design 49, 6.4
        CoursePlanTests(); // design 48, 4-1
        TimetableTests(); // design 48, 4-2
        LegendHeldTests();
        UserTest1Tests();
        ReaderColumnsTests();
        ReviewFix1207Tests();
        ReviewFix1223Tests();
        TranslateTests();
        A2Tests(); // design 23, 7.2: Program.Translate.cs
        UserTest1207Tests();
        PicturePdfTests();
        ContentsTests(); // design 27, R1-R7
        ReaderSummaryLanguageTests(); // G01 (K5; design 27 §10 item 7)
        HintTests(); // design 27, R60-R62
        NamingTests(); // design 27, R10-R13
        EvidenceTests(); // design 27, R20-R31
        EvidenceCrossTests(); // design 43
        TextbookTests(); // design 46, 2-4
        NotesExportTests(); // design 27, R40-R47
        ReaderLanguageTests(); // design 23, S10
        ModelListTests(); // design 39, Z13c and Z7 R6
        OldDataTests(); // design 50, C9
        QuitTests(); // design 21, Y4, Y5
        NoteTests(); // the notes card and its editor: Program.Notes.cs
        UpdateTests(); // line Q, 12-23: Program.Updates.cs
        DataFolderTests();
        FoldTests(); // design 54
        MailFileTests(); // design 55, step 4
        MailFilesListTests(); // design 55, step 5
        MailDateTests(); // design 55, step 6
        MailFindDatesTests(); // design 55, step 6b (R17)
        MailMarksTests(); // design 55, step 6c (R18, R19)
        MailFiveTests(); // design 48, 4-6: Program.MailFive.cs
        MailCloudLinkTests(); // design 55, step 7 (R26)
        MailFileAnswerTests(); // design 61, R3
        NotifyTests(); // design 45, 1-3
        ShortcutTests(); // design 45, 1-7 D
        SoftwareTests(); // design 45, 1-7 B
        OfflineTests(); // design 45, 1-7 C
        StorageTests(); // design 45, 1-7 A
        DataMoveTests(); // design 49, 5-4
        SecondPressTests(); // 53 #11 for the whole window (Fable 12-17 06:20)
        AvatarRotateTests(); // design 21, Y6
        PageFailTests(); // design 21, Y7
        ButtonRoleTests(); // design 24, 3.3
        WideTests(); // design 24, R2f2
        MapLanguageTests(); // design 27, P2-b
        MapTranslateTests(); // 12-10 ruling on P2-b
        LangKeyCountTests(); MalayTests(); // 12-10, merge check
        HighlightTests(); // design 27, P2-a
        TypedCompareTests(); // design 27, 10.3
        RereadTests(); // design 27, 10.8
        SettingsKeptTests();
        // ---- the knowledge base, import and sources (design 06): Program.Knowledge.cs ----
        KnowledgeTests();
        // ---- portal course files, the download window, sign-out (real portal check 12-06): Program.PortalFiles.cs ----
        PortalFileTests();
        // ---- a picture in the chat (design 07): Program.Image.cs ----
        ImageTests();
        ImageUprightTests(); // a phone photo turned upright by its JPEG orientation (open questions 694–695)
        NavKeyTests(); // Ctrl+1 to Ctrl+7 follow the navigation icons (open question 743)
        PolishTests();
        PortalBinTests();
        PortalDailyTests();
        KnowledgeFullTests();
        ImageCardTests();
        PolishP2Tests();
        StudyKnowledgeTests();
        RawMaterialTests();
        SmoothTests(); // 12-23, a first-time student's walk: Program.Smooth.cs
        PortalReadLinesTests();
        SpeechUiTests(); // design 29: Program.Speech.cs
        ReaderConvertTests(); // 12-24: Word and PowerPoint files, Program.ReaderConvert.cs
        DownloadUiTests(); // design 60, section 7 items 6 and 7: Program.Downloads.cs
        CutOffTests(); // design 25, T6
        KnowledgeRowFitTests(); // design 25, S7: the knowledge row (line B)
        NoteVersionTests(); // design 47, 3-5: Program.NoteVersions.cs
        PlanWeekTests(); // design 47, 3-4: Program.PlanWeeks.cs
        ReadingQuizTests(); // design 47, 3-2 R5
        PracticeTests(); // design 47, 3-1: Program.Practice.cs
        QuickCardTests(); // design 47, 3-3: Program.QuickCards.cs

        Console.WriteLine($"RAN {_ran} OF {_seen}");
        Console.WriteLine(_failures == 0 ? "ALL PASS" : $"{_failures} FAILURE(S)");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>A made-up draft for the plan tests: an exam due in 4 days, and (with <paramref name="late"/>) coursework 2 days late.</summary>
    private static StudyPlanSnapshot PlanSnapshot(IReadOnlyList<PlanBlock> blocks, bool late = false)
    {
        var today = DateTime.Today;
        var tasks = new List<PlanTask> { new("t1", "SDLC Quiz", today.AddDays(4), "exam", 3, 90) };
        tasks.Add(late ? new PlanTask("t2", "Lab Report", today.AddDays(-2), "work", 2, 90, 2) : new PlanTask("t2", "Essay", today.AddDays(5), "work", 2, 90));
        var all = late ? blocks.Append(new PlanBlock("late", "t2", today.AddDays(2), TimeSpan.FromHours(14), TimeSpan.FromHours(15.5))).ToList() : blocks.ToList();
        return new StudyPlanSnapshot(today, 7, today.AddHours(10.5), TimeSpan.FromHours(9), TimeSpan.FromHours(22),
            tasks, all, [], [], [], [], [], "r1") { DraftedOn = today };
    }

    private static (ShellViewModel Shell, ShellWindow Window) PlanShell(RecordingSource source)
    {
        var shell = new ShellViewModel(source);
        var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
        window.Show();
        Pump();
        return (shell, window);
    }

    // ---------- assertions ----------

    /// <summary>With the fixed layout the shell lays out on the 1280x720 canvas and is scaled by the Viewbox.</summary>
    private static void AssertScale(ShellWindow window, double expected)
    {
        var view = window.GetVisualDescendants().OfType<ShellView>().First();
        Check(Math.Abs(view.Bounds.Width - 1280) < 0.5, $"canvas width changed: {view.Bounds.Width}");
        Check(Math.Abs(view.Bounds.Height - 720) < 0.5, $"canvas height changed: {view.Bounds.Height}");

        var matrix = view.TransformToVisual(window);
        Check(matrix is not null, "no transform to the window");
        var m = matrix!.Value;
        Check(Math.Abs(m.M11 - expected) < 0.002, $"scale should be {expected}, got {m.M11:F4}");
        Check(Math.Abs(m.M22 - expected) < 0.002, $"vertical scale should be {expected}, got {m.M22:F4}");
    }

    // ---------- plumbing ----------

    /// <summary>Run only the tests whose names start with this (for the deliberate-breakage runs).</summary>
    private static readonly string? Only = Environment.GetEnvironmentVariable("CC_UI_TESTS_ONLY");

    /// <summary>Run one part of the tests, as in "2/6". Every test is in exactly one part, so the parts can run side by side.</summary>
    private static readonly int[]? Part = Environment.GetEnvironmentVariable("CC_UI_TESTS_PART") is { Length: > 0 } part ? part.Split('/').Select(int.Parse).ToArray() : null;
    private static int _seen, _ran;

    private static void Test(string name, Action<ShellViewModel, ShellWindow> body,
        int width = 1280, int height = 720)
    {
        if (!string.IsNullOrEmpty(Only) && !Only.Split(',').Any(o => name.StartsWith(o.Trim(), StringComparison.Ordinal))) return;
        if (_seen++ % (Part?[1] ?? 1) != (Part?[0] ?? 1) - 1) return;
        _ran++;

        // a double click whose second press came too late on a busy computer is made again, in a fresh window (SlowDoubleClick)
        for (var tries = 1; !RunOnce(name, body, width, height, tries < 6); tries++) Console.WriteLine($"again {name}: the second press came too late to be a double click");
    }

    /// <summary>One run of a test; false when it has to be run again (only while <paramref name="mayRepeat"/>).</summary>
    private static bool RunOnce(string name, Action<ShellViewModel, ShellWindow> body, int width, int height, bool mayRepeat)
    {
        // Every test starts from English so the order of tests cannot matter.
        Localizer.SetLanguage(Localizer.English);

        SlowDoubleClick = false;
        var vm = new ShellViewModel();
        var window = new ShellWindow(vm) { Width = width, Height = height };
        WatchLayout(window);
        window.Show();
        Pump();

        try
        {
            body(vm, window);
            Console.WriteLine($"PASS {name}");
        }
        catch (Exception ex)
        {
            if (SlowDoubleClick && mayRepeat) return false;
            _failures++;
            Console.WriteLine($"FAIL {name}: {ex.Message}" + (ex.InnerException is { } inner ? " <- " + inner : string.Empty) + (Environment.GetEnvironmentVariable("CC_TEST_STACK") is null ? string.Empty : Environment.NewLine + ex.StackTrace));
        }
        finally
        {
            window.Close();
            Pump();
        }

        return true;
    }

    /// <summary>Keys declared in any resource dictionary file (x:Key).</summary>
    private static HashSet<string> ReadResourceKeys(string relativePath)
    {
        var text = File.ReadAllText(FindSourceFile(relativePath));
        return Regex.Matches(text, "x:Key=\"([^\"]+)\"")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static Dictionary<string, string> ReadLanguageFile(string culture)
    {
        // This is a source-level parity check, so it reads the file on disk:
        // compiled Avalonia XAML is not exposed through AssetLoader as raw text.
        var path = FindSourceFile($"src/CogniCustos.Ui/Resources/Lang.{culture}.axaml");
        var document = XDocument.Load(path);
        var key = XName.Get("Key", XamlNs);

        return document.Descendants()
            .Select(element => (Key: element.Attribute(key)?.Value, Value: element.Value))
            .Where(pair => pair.Key is not null)
            .ToDictionary(pair => pair.Key!, pair => pair.Value);
    }

    private static string FindSourceFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException($"could not locate {relativePath} above {AppContext.BaseDirectory}");
    }

    private static string Shown(SelectableTextBlock block) =>
        block.Inlines is { Count: > 0 } inlines
            ? string.Concat(inlines.Select(i => i is Avalonia.Controls.Documents.Run run ? run.Text : i is Avalonia.Controls.Documents.LineBreak ? "\n" : ""))
            : block.Text ?? "";

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    /// <summary>Waits for a confirmation that is running in the background (a portal download).</summary>
    private static void PumpConfirmation(ShellViewModel vm)
    {
        for (var i = 0; i < 600; i++)
        {
            Dispatcher.UIThread.RunJobs();
            if (vm.ConfirmationInFlight is not { IsCompleted: false }) { Dispatcher.UIThread.RunJobs(); return; }
            Thread.Sleep(5);
        }
    }

    // ---------- study plan helpers ----------

    /// <summary>Calendar entries from today to two weeks on: the today card re-reads them after every write.</summary>
    private static int CountEntries(ShellViewModel vm) => vm.Cards[0].Items.Count;

    private static List<Button> PlanBlocks(ShellWindow window) =>
        window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "PlanBlock" && b.IsEffectivelyVisible).ToList();

    private static T Find<T>(ShellWindow window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    /// <summary>
    /// Where a control is on the window (or under another visual), and how big: both corners go through the transforms, so
    /// it holds under the canvas scale too. Not under that visual: NaN corners, which no comparison passes. The one helper
    /// for all the UI tests (it replaced WindowRect, BoundsIn and Bounds).
    /// </summary>
    private static Rect Rect(Visual visual, Visual root) =>
        visual.TransformToVisual(root) is { } m
            ? new Rect(visual.Bounds.Size).TransformToAABB(m)
            : new Rect(new Point(double.NaN, double.NaN), visual.Bounds.Size);

    /// <summary>The hint is localised; assert on the meaning, not one language.</summary>
    private static bool SaysStop(string text) =>
        text.Contains("停止", StringComparison.Ordinal) ||
        text.Contains("stop", StringComparison.OrdinalIgnoreCase);
    private static TextBox InputBox(ShellWindow window)
        => window.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "InputBox");

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

/// <summary>Records what the shell asks for, so the seam can be asserted without a runtime.</summary>
internal sealed partial class RecordingSource : IShellDataSource
{
    // ---- the data folder: a copy the test holds open, and a start-up notice ----

    public TaskCompletionSource<string?>? DataRootGate { get; set; }

    public List<string> DataRootsAsked { get; } = [];

    public string? StartupNotice { get; set; }

    public async Task<string?> ChangeDataRootAsync(string path, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        DataRootsAsked.Add(path);
        progress?.Report(0.45);
        return DataRootGate is { } gate ? await gate.Task : null;
    }

    // ---- a study plan draft handed in by the test, to check how the page treats it ----

    public StudyPlanSnapshot? PlanDraft { get; set; }

    public List<IReadOnlyCollection<string>> PlanConfirmed { get; } = [];

    public StudyPlanSnapshot? StudyPlanDraft() => PlanDraft;

    public (StudyPlanSnapshot? Plan, string? Failure) PlanStudy() => (PlanDraft, PlanDraft is null ? "no draft" : null);

    public string? SetStudyPlanChoice(string reference, string blockKey, bool chosen)
    {
        if (PlanDraft is null) return "no draft";
        PlanDraft = PlanDraft with { Blocks = PlanDraft.Blocks.Select(b => b.Key == blockKey ? b with { Chosen = chosen } : b).ToList() };
        return null;
    }

    public string? ConfirmStudyPlan(IReadOnlyCollection<string> chosen)
    {
        PlanConfirmed.Add(chosen.ToList());
        PlanDraft = null;
        return null;
    }

    /// <summary>Set: the source writes only these of the chosen keys (the done toast must count what was written).</summary>
    public IReadOnlyCollection<string>? PlanWrites { get; set; }

    public (IReadOnlyList<string> Written, string? Failure) ConfirmStudyPlanBlocks(IReadOnlyCollection<string> chosen)
    {
        PlanConfirmed.Add(chosen.ToList());
        PlanDraft = null;
        return (PlanWrites is { } only ? chosen.Where(only.Contains).ToList() : chosen.ToList(), null);
    }

    /// <summary>The one-time notice the shell takes once (a withdrawn draft).</summary>
    public string? PlanNotice { get; set; }

    public string? TakeStudyPlanNotice()
    {
        var notice = PlanNotice;
        PlanNotice = null;
        return notice;
    }

    /// <summary>Set: what 重新排 / 给取消的换个时间 hands back (e.g. the same draft with a notice).</summary>
    public StudyPlanSnapshot? ReplanResult { get; set; }

    public (StudyPlanSnapshot? Plan, string? Failure) ReplanStudy(IReadOnlyCollection<string>? keep) =>
        (ReplanResult ?? PlanDraft, ReplanResult is null && PlanDraft is null ? "no draft" : null);

    public int NewConversations { get; private set; }

    public void NewConversation()
    {
        NewConversations++;
        Talks?.NewConversation();
    }

    public List<TaskEntry> TaskList { get; } = [];

    public IReadOnlyList<TaskEntry> Tasks() => TaskList.ToList();

    public string? AddTask(string title, DateTime? due)
    {
        TaskList.Add(new TaskEntry($"r{TaskList.Count + 1}", title, due, false, "short"));
        return null;
    }

    /// <summary>Set to refuse the next updates with this reason.</summary>
    public string? RefuseUpdates { get; set; }

    public string? UpdateTask(string id, string title, DateTime? due, string level) =>
        RefuseUpdates ?? Change(id, t => t with { Title = title, Due = due, Level = level });

    public string? SetTaskDone(string id, bool done) => Change(id, t => t with { Done = done });

    public string? DeleteTask(string id) => TaskList.RemoveAll(t => t.Id == id) > 0 ? null : "gone";

    private string? Change(string id, Func<TaskEntry, TaskEntry> change)
    {
        var at = TaskList.FindIndex(t => t.Id == id);
        if (at < 0) return "gone";
        TaskList[at] = change(TaskList[at]);
        return null;
    }

    /// <summary>What the next question gets back, notes included; null answers like a source without a model.</summary>
    public AssistantReply? NextReply { get; set; }

    public Task<AssistantReply?> AskReplyAsync(string instruction) => Task.FromResult(NextReply);

    // ---------- models (design 04): the question's progress, the roles table ----------

    public AskProgress? LastProgress { get; private set; }

    /// <summary>Holds the answer until set, so the waiting bubble can be looked at.</summary>
    public TaskCompletionSource<AssistantReply?>? AskGate { get; set; }

    public bool SwitchedToLocal { get; private set; }

    public Task<AssistantReply?> AskReplyAsync(string instruction, AskProgress progress)
    {
        LastProgress = progress;
        progress.SwitchToLocal = () => SwitchedToLocal = true;
        return AskGate?.Task ?? Task.FromResult(NextReply);
    }

    public List<ModelRoleRow> RolesAnswer { get; } = [];

    public List<(string Role, string Key)> ChoicesMade { get; } = [];

    public string? ChoiceRefusal { get; set; }

    public Task<IReadOnlyList<ModelRoleRow>> ModelRolesAsync(bool probe = true) =>
        RolesGate?.Task ?? Task.FromResult<IReadOnlyList<ModelRoleRow>>(RolesAnswer.ToList());

    public Task<string?> SetModelChoiceAsync(string role, string key)
    {
        ChoicesMade.Add((role, key));
        return Task.FromResult(ChoiceRefusal);
    }

    /// <summary>What Attention answers, whatever the time; DueFails makes it throw. A dismissed key comes back not reminding.</summary>
    public List<ReminderNotice> Due { get; } = [];

    public bool DueFails { get; set; }

    /// <summary>The keys DismissReminder was given (design 12, R6).</summary>
    public List<string> Dismissed { get; } = [];

    public IReadOnlyList<ReminderNotice> Attention(DateTime now)
    {
        if (DueFails) throw new InvalidOperationException("the store went away");
        // without set rows, the open tasks due today or before are the list (like a real source, not reminding)
        var rows = Due.Count > 0 ? Due.ToList()
            : TaskList.Where(t => !t.Done && t.Due is { } d && d.Date <= now.Date).OrderBy(t => t.Due)
                .Select(t => new ReminderNotice($"deadline:{t.Id}", ReminderCard.TaskKind, t.Title, t.Due!.Value, null,
                    t.Due.Value.Date < now.Date ? ReminderNotice.Overdue : ReminderNotice.DueToday, $"deadline:{t.Id}", Reminding: false, Timed: false))
                .ToList();
        return rows.Select(n => Dismissed.Contains(n.Key) ? n with { Reminding = false } : n).ToList();
    }

    public string? DismissReminder(string key, DateTime now)
    {
        Dismissed.Add(key);
        return null;
    }

    /// <summary>What CalendarItems answers (the days in range); empty: what the calendar entries give.</summary>
    public List<CalendarItemView> Items { get; } = [];

    public IReadOnlyList<CalendarItemView> CalendarItems(DateTime from, DateTime to) =>
        CalendarFails ? throw new IOException("disk busy") :
        CalendarItemView.Ordered(Items
            .Where(i => i.Day.Date >= from.Date && i.Day.Date <= to.Date)
            .Where(i => !(i.IsDeadline && TaskList.Any(t => t.Id == i.Id && t.Done)))
            .Concat(((IShellDataSource)this).CalendarEntries(from, to).Select(CalendarItemView.FromEntry).Where(e => Items.All(i => i.Ref != e.Ref))));
    public List<CardItem> Confirmed { get; } = [];

    private bool Decided(string? reference) =>
        reference is not null && Confirmed.Concat(Ignored).Any(c => c.Ref == reference);
    public List<CardItem> Ignored { get; } = [];
    public List<(CardItem? Item, string Text)> Edited { get; } = [];

    public IReadOnlyList<ReminderItem> Today() => [new("ordinary", false), new("urgent", true)];

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) CalendarCard() =>
        ("plan", "", [new CardItem("Planned item", "11/27 3pm – 5pm")]);

    /// <summary>How often the pending card was read (a reload reads it again).</summary>
    public int PendingReads { get; private set; }

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) PendingCard()
    {
        PendingReads++;
        // the school portal's staged cards (Program.Portal.cs) come first, as the newest proposals
        return ("Incoming", "",
        [
            .. PortalRows,
            // a decided card leaves the source's list, as in the real one (the shell reads it again after a decision)
            .. new[] { new CardItem(Revisions.Count > 0 ? Revisions[^1].Title : "Incoming item", "11/28 3pm – 5pm", "From example.org") { Ref = "p1" } }
                .Concat(ExtraRows).Where(r => !Decided(r.Ref)),
        ]);
    }

    /// <summary>What the edit form starts from; null: nothing in the item can be edited.</summary>
    public PendingDraft? Draft { get; set; } = new("Incoming item", DateTime.Today.AddDays(2), "15:00", "17:00", "Hall A",
        DateTime.Today.AddDays(2), HasEvent: true, HasTask: true);

    public List<PendingDraft> Revisions { get; } = [];

    public string? RefuseRevision { get; set; }

    public PendingDraft? PendingDraftOf(CardItem item) => Draft;

    public string? RevisePending(CardItem item, PendingDraft draft)
    {
        if (RefuseRevision is not null) return RefuseRevision;
        Revisions.Add(draft);
        Draft = draft;
        return null;
    }

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) NoteCard() =>
        ("Notes", "", [new CardItem("A note")]);

    /// <summary>Set by a test to hold a confirmation open until the test releases it.</summary>
    public ManualResetEventSlim? HoldConfirm { get; set; }

    /// <summary>More ordinary pending rows after the first one.</summary>
    public List<CardItem> ExtraRows { get; } = [];

    public string? IncomingConfirmed(CardItem item)
    {
        HoldConfirm?.Wait(TimeSpan.FromSeconds(10));
        if (RefuseConfirm is { } refused) return refused; // [C12] the store refuses the write: nothing changes
        Confirmed.Add(item);
        PortalRows.Remove(item); // a decided portal card is no longer pending
        ExtraRows.Remove(item);
        return null;
    }

    public string? IncomingIgnored(CardItem item)
    {
        if (IgnoreThrows is not null) throw IgnoreThrows;
        Ignored.Add(item);
        PortalRows.Remove(item);
        ExtraRows.Remove(item);
        return null;
    }

    /// <summary>What saving a note answers: null when it is stored.</summary>
    public string? NoteFailure { get; set; }

    public string? NoteEdited(CardItem? item, string text)
    {
        if (NoteFailure is null) Edited.Add((item, text));
        return NoteFailure;
    }

    /// <summary>Set: ignoring fails the way an unwritable database does.</summary>
    public Exception? IgnoreThrows { get; set; }

    public Task<string?> AskAsync(string instruction) => Task.FromResult<string?>(null);

    public string LocalModelStatus() => "qwen2.5:7b（内置）";

    public int InstallCalls { get; private set; }

    /// <summary>Design 50, C6: a download that reports this much and then waits until it is cancelled (null: it finishes at once).</summary>
    public double? HeldAt { get; set; }

    /// <summary>What the store says when 「取消下载」 stopped it.</summary>
    public const string StoppedByStudent = "stub: cancelled";

    public string? InstallBuiltIn(IProgress<double> progress)
    {
        InstallCalls++;
        progress.Report(0.5);
        return null;
    }

    public string? DeleteBuiltIn(out string message)
    {
        message = "已删除";
        return null;
    }

    public string? SwitchToBuiltIn() => null;

    public bool Gpu { get; private set; }

    public (string Model, string Url, bool Configured) CloudSettings() =>
        CurrentAccount is { } account ? (account.Model, account.Url, true) : (CloudModel ?? string.Empty, CloudUrl ?? string.Empty, CloudModel is not null);

    public string? CloudModel { get; private set; }
    public string? CloudUrl { get; private set; }
    public string? CloudKey { get; private set; }

    public string? SaveCloud(string model, string url, string apiKey)
    {
        CloudModel = model;
        CloudUrl = url;
        CloudKey = apiKey;
        return null;
    }

    public string? RemoveCloud()
    {
        CloudModel = CloudUrl = CloudKey = null;
        return null;
    }

    public List<EmailAccountInfo> Mail { get; } = [];

    public (string Status, bool Available, bool Enabled) ThunderbirdMail()
    {
        Rescans++;
        return ($"{Rescans} 个文件夹", true, ThunderbirdEnabled);
    }

    public int Rescans { get; private set; }
    public bool ThunderbirdEnabled { get; private set; } = true;

    public bool SetUseThunderbird(bool enabled)
    {
        ThunderbirdEnabled = enabled;
        return true;
    }

    public List<MailFolderInfo> Folders { get; } =
    [
        new("outlook.office365.com", "INBOX", "student@student.example.edu", "outlook.office365.com", 282.3, true),
        new("imap.gmail-1.com", "INBOX", "study.one@example.com", "imap.gmail.com", 107.6, true),
    ];

    public IReadOnlyList<MailFolderInfo> MailFolders() => Folders;

    public bool SetMailFolderEnabled(string account, string folder, bool enabled)
    {
        var index = Folders.FindIndex(f => f.Account == account && f.Folder == folder);
        if (index >= 0) Folders[index] = Folders[index] with { Enabled = enabled };
        return true;
    }

    public int FetchCalls { get; private set; }

    // ---------- mail (design 11): every answer set by the test ----------

    public MailStatusInfo MailStatusAnswer { get; set; } = MailStatusInfo.NotWired with { Available = true };

    public MailReadResult MailReadAnswer { get; set; } = new("m1", DateTime.Now, false, 3, 0, 1, 1, 1, 0, 0, false,
        MailProblem.None, MailProblem.None, MailNextStep.None);

    public int MailReadCalls { get; private set; }

    /// <summary>A read that breaks before anything is recorded.</summary>
    public Exception? MailReadThrows { get; set; }

    /// <summary>Holds a read until it is set.</summary>
    public TaskCompletionSource? MailReadGate { get; set; }

    public MailProblem MailFolderAnswer { get; set; } = MailProblem.None;

    public List<string?> MailFoldersSaved { get; } = [];

    public MailOriginal? MailOriginalAnswer { get; set; }

    public MailStatusInfo MailStatus() => MailStatusAnswer;

    /// <summary>Design 48, 4-6 e: the running read's progress, for the test to report on.</summary>
    public IProgress<(int Done, int Total)>? MailProgress;

    public Task<MailReadResult> MailReadAsync(bool recheck, IProgress<(int Done, int Total)> progress, CancellationToken ct = default)
    {
        MailProgress = progress;
        return MailReadAsync(ct);
    }

    public async Task<MailReadResult> MailReadAsync(CancellationToken ct = default)
    {
        MailReadCalls++;
        if (MailReadGate is { } gate) await gate.Task;
        if (MailReadThrows is { } broken) throw broken;
        MailStatusAnswer = MailStatusAnswer with { LastRead = MailReadAnswer };
        return MailReadAnswer;
    }

    public MailProblem SetMailFolder(string? path)
    {
        MailFoldersSaved.Add(path);
        return MailFolderAnswer;
    }

    public MailOriginal? MailOriginalOf(string key) => MailOriginalAnswer;

    public string FetchNow()
    {
        FetchCalls++;
        return "fetched 1, proposed 1";
    }

    public string? OnlyMailbox { get; private set; }

    public bool SetOnlyMailbox(string mailbox)
    {
        OnlyMailbox = mailbox;
        for (var i = 0; i < Folders.Count; i++)
        {
            Folders[i] = Folders[i] with { Enabled = Folders[i].Mailbox == mailbox };
        }

        return true;
    }

    public void RescanMail()
    {
    }

    public IReadOnlyList<EmailAccountInfo> EmailAccounts() => Mail;

    public string? AddEmailAccount(string address, string host, int port, string secret, int lookbackDays,
        bool unreadOnly)
    {
        Mail.Add(new EmailAccountInfo(address, host, port, lookbackDays, unreadOnly));
        return null;
    }

    /// <summary>12-14 review: what the next added account's password note is (null: nothing to say).</summary>
    public string? NextMailNote;

    public (string? Failure, string? Note) AddEmailAccountWithNote(string address, string host, int port, string secret,
        int lookbackDays, bool unreadOnly) => (AddEmailAccount(address, host, port, secret, lookbackDays, unreadOnly), NextMailNote);

    public bool RemoveEmailAccount(string address)
    {
        Mail.RemoveAll(a => a.Address == address);
        return true;
    }

    /// <summary>Design 44: what the next test of a mail account comes to.</summary>
    public MailAccountTest MailTest = new(MailProblem.None, 12);

    public Task<MailAccountTest>? MailTestWaits;

    public Task<MailAccountTest> TestEmailAccountAsync(string address) => MailTestWaits ?? Task.FromResult(MailTest);

    public IReadOnlyList<MailProviderInfo> MailProviders() => [new("Gmail", "imap.gmail.com", 993, "gmail.com"), new("QQ Mail", "imap.qq.com", 993, "qq.com")];

    public bool MailNote;

    public bool MailAccountsNote() => MailNote;

    public void DismissMailAccountsNote() => MailNote = false;

    public string ImportEmailAccounts() => "imported 1";

    public List<string> Pages { get; } = [];

    public IReadOnlyList<string> WebSources() => Pages;

    public string? AddWebSource(string url)
    {
        Pages.Add(url);
        return null;
    }

    public bool RemoveWebSource(string url)
    {
        Pages.Remove(url);
        return true;
    }

    public bool GpuEnabled() => Gpu;

    public bool Preparing { get; set; }

    public bool GpuPreparing() => Preparing;

    public string? SetGpu(bool enabled)
    {
        Gpu = enabled;
        return null;
    }

    public List<string> OllamaSwitches { get; } = [];

    public string? EnableOllama(string model)
    {
        OllamaSwitches.Add(model);
        return null;
    }

    public IReaderService CreateReader() => ReaderOverride ?? Reader;

    public PromptEditResult SavePromptOverride(string promptKey, string segmentId, string text) =>
        new(null, text, true);

    public PromptEditResult ResetPromptOverride(string promptKey, string segmentId) =>
        new(null, "default text", false);

    public List<string> Languages { get; } = [];

    /// <summary>Set: the choice cannot be stored.</summary>
    public Exception? LanguageThrows { get; set; }

    public void LanguageChanged(string culture)
    {
        if (LanguageThrows is not null) throw LanguageThrows;
        Languages.Add(culture);
    }
    public IReadOnlyList<string> WebAllowedDomains() => WebDomains;

    public int WebFetches { get; private set; }

    /// <summary>Holds the read of the web pages until it is set.</summary>
    public ManualResetEventSlim? WebFetchHold { get; set; }

    public string FetchWebNow() { WebFetches++; WebFetchHold?.Wait(TimeSpan.FromSeconds(20)); return "read 2 pages, 1 pending"; }
    public List<string> WebDomains { get; } = [];
    public string? AllowWebDomain(string domain) { WebDomains.Add(domain); return null; }
    public string? RevokeWebDomain(string domain) { WebDomains.Remove(domain); return null; }
    public Task<string> ReadWebOnceAsync(string url) => Task.FromResult("read 12 chars");

    public HashSet<string> CookieHosts { get; } = [];
    public string? SetWebCookie(string host, string cookieHeader) { CookieHosts.Add(host); return null; }
    public string? ClearWebCookie(string host) { CookieHosts.Remove(host); return null; }
    public bool WebCookieSet(string host) => CookieHosts.Contains(host);

    public VoiceInfo SpeechStatus() => new(VoiceOk, "system", VoiceOk ? "ok" : "没有可用的麦克风");

    public bool VoiceOk { get; set; } = true;
    public string VoiceText { get; set; } = "recorded words";

    /// <summary>When set, listening only ends when the caller cancels — as a real microphone does.</summary>
    public bool VoiceBlocks { get; set; }
    public bool VoiceCancelled { get; private set; }

    public Task<VoiceResult> ListenAsync(CancellationToken ct = default)
    {
        if (!VoiceBlocks) return Task.FromResult(new VoiceResult(true, VoiceText, "", 8, "system"));

        return BlockAsync(ct);
    }

    private async Task<VoiceResult> BlockAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
        catch (OperationCanceledException)
        {
            VoiceCancelled = true;
            throw;
        }

        return new VoiceResult(true, VoiceText, "", 8, "system");
    }

    public string? UseModelSpeech(bool useModel) => null;

    public Task<CloudTestResult> TestCloudAsync(string model, string url, string apiKey) =>
        Task.FromResult(string.IsNullOrWhiteSpace(url)
            ? new CloudTestResult(false, "no url", 1)
            : new CloudTestResult(true, "connected " + model, 7));
    public Task<PromptTryResult> TryPromptAsync(string promptKey) =>
        Task.FromResult(new PromptTryResult(true, "prompt text", "reply text", 5, string.Empty));
    public AdvancedSnapshot AdvancedSnapshot() => new(
    [
        new AdvancedItemData("prompt", "Prompt.Chat.Title", "Prompt.Chat.Purpose", "test",
            [
                new AdvancedRowData("Prompt.Chat.Persona", "", "persona text", false),
                new AdvancedRowData("Prompt.Chat.Protocol", "", "{\"action\":\"tool\"}", true),
            ]),
        new AdvancedItemData("parameter", "Advanced.Llama.Title", "Advanced.Llama.Purpose", "test",
            [new AdvancedRowData(null, "contextSize", "2048", false)]),
        new AdvancedItemData("prompt", "Prompt.LecturePersona.Title", "Prompt.LecturePersona.Purpose", "test",
            [new AdvancedRowData("Prompt.LecturePersona.Persona", "", "senior voice", false)]),
    ]);

    /// <summary>The stub the reader tests drive; the shell keeps the same instance.</summary>
    public StubReader Reader { get; } = new();

    /// <summary>The study record this source reports (empty unless a test fills it).</summary>
    public List<StudyDocument> StudyDocs { get; } = [];

    public IReadOnlyList<StudyDocument> StudyDocuments() => StudyDocs;

    /// <summary>How the shell asks before flagged text goes to the cloud (set by the shell).</summary>
    public Func<OutboundPrompt, Task<OutboundAnswer>>? Consent { get; private set; }

    public void SetOutboundConsent(Func<OutboundPrompt, Task<OutboundAnswer>> ask) => Consent = ask;

    /// <summary>What the reader asked to keep on the review sheet.</summary>
    public List<ReviewDraft> Drafts { get; } = [];

    public (ReviewItem? Item, string? Failure) ReviewAdd(ReviewDraft draft)
    {
        Drafts.Add(draft);
        return (ToItem(Drafts.Count - 1), null);
    }

    public IReadOnlyList<ReviewItem> ReviewItems() => Drafts.Select((_, i) => Marked(ToItem(i))).ToList(); // Marked: Program.Reimport.cs

    private ReviewItem ToItem(int i)
    {
        var d = Drafts[i];
        return new ReviewItem((i + 1).ToString(), d.Path, d.DocumentTitle, d.Page, d.Question, d.KeyPoint,
            d.KeyPointKind, d.Excerpt, d.Answer, DateTime.Now);
    }
}

/// <summary>Refuses every decision, so the "write failed" path can be asserted.</summary>
internal sealed class RefusingSource : IShellDataSource
{
    public IReadOnlyList<ReminderItem> Today() => [new("ordinary", false)];

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) CalendarCard() =>
        ("plan", "", [new CardItem("Planned item", "11/27 3pm – 5pm")]);

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) PendingCard() =>
        ("Incoming", "", [new CardItem("Incoming item", "11/28 3pm – 5pm") { Ref = "p1" }]);

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) NoteCard() =>
        ("Notes", "", [new CardItem("A note")]);

    public string? IncomingConfirmed(CardItem item) => "refused by the store";

    public string? IncomingIgnored(CardItem item) => "refused by the store";

    public string? NoteEdited(CardItem? item, string text) => "refused by the store";

    public Task<string?> AskAsync(string instruction) => Task.FromResult<string?>(null);

    public string LocalModelStatus() => "还没装本机模型";

    public string? EnableOllama(string model) => "refused by the store";

    public string? InstallBuiltIn(IProgress<double> progress) => "download refused";

    public string? DeleteBuiltIn(out string message)
    {
        message = string.Empty;
        return "delete refused";
    }

    public string? SwitchToBuiltIn() => "switch refused";

    public bool GpuEnabled() => false;

    public string? SetGpu(bool enabled) => "gpu refused";

    public (string Model, string Url, bool Configured) CloudSettings() => ("", "", false);

    public string? SaveCloud(string model, string url, string apiKey) => "cloud refused";

    public (string Status, bool Available, bool Enabled) ThunderbirdMail() => ("", false, false);

    public bool SetUseThunderbird(bool enabled) => false;

    public IReadOnlyList<MailFolderInfo> MailFolders() => [];

    public bool SetMailFolderEnabled(string account, string folder, bool enabled) => false;

    public bool SetOnlyMailbox(string mailbox) => false;

    public string FetchNow() => "fetch refused";

    public void RescanMail()
    {
    }

    public IReadOnlyList<EmailAccountInfo> EmailAccounts() => [];

    public string? AddEmailAccount(string address, string host, int port, string secret, int lookbackDays,
        bool unreadOnly) => "mail refused";

    public bool RemoveEmailAccount(string address) => false;

    public Task<MailAccountTest> TestEmailAccountAsync(string address) => Task.FromResult(new MailAccountTest(MailProblem.ServerUnreachable));

    public string ImportEmailAccounts() => "refused";

    public IReadOnlyList<string> WebSources() => [];

    public string? AddWebSource(string url) => "page refused";

    public bool RemoveWebSource(string url) => false;

    public IReaderService CreateReader() => new StubReader();

    public PromptEditResult SavePromptOverride(string promptKey, string segmentId, string text) =>
        new(null, text, true);

    public PromptEditResult ResetPromptOverride(string promptKey, string segmentId) =>
        new(null, "default text", false);

    public List<string> Languages { get; } = [];

    public void LanguageChanged(string culture) => Languages.Add(culture);
    public IReadOnlyList<string> WebAllowedDomains() => WebDomains;

    public int WebFetches { get; private set; }

    public string FetchWebNow() { WebFetches++; return "read 2 pages, 1 pending"; }
    public List<string> WebDomains { get; } = [];
    public string? AllowWebDomain(string domain) { WebDomains.Add(domain); return null; }
    public string? RevokeWebDomain(string domain) { WebDomains.Remove(domain); return null; }
    public Task<string> ReadWebOnceAsync(string url) => Task.FromResult("read 12 chars");

    public HashSet<string> CookieHosts { get; } = [];
    public string? SetWebCookie(string host, string cookieHeader) { CookieHosts.Add(host); return null; }
    public string? ClearWebCookie(string host) { CookieHosts.Remove(host); return null; }
    public bool WebCookieSet(string host) => CookieHosts.Contains(host);

    public VoiceInfo SpeechStatus() => new(VoiceOk, "system", VoiceOk ? "ok" : "没有可用的麦克风");

    public bool VoiceOk { get; set; } = true;
    public string VoiceText { get; set; } = "recorded words";

    /// <summary>When set, listening only ends when the caller cancels — as a real microphone does.</summary>
    public bool VoiceBlocks { get; set; }
    public bool VoiceCancelled { get; private set; }

    public Task<VoiceResult> ListenAsync(CancellationToken ct = default)
    {
        if (!VoiceBlocks) return Task.FromResult(new VoiceResult(true, VoiceText, "", 8, "system"));

        return BlockAsync(ct);
    }

    private async Task<VoiceResult> BlockAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
        catch (OperationCanceledException)
        {
            VoiceCancelled = true;
            throw;
        }

        return new VoiceResult(true, VoiceText, "", 8, "system");
    }

    public string? UseModelSpeech(bool useModel) => null;

    public Task<CloudTestResult> TestCloudAsync(string model, string url, string apiKey) =>
        Task.FromResult(string.IsNullOrWhiteSpace(url)
            ? new CloudTestResult(false, "no url", 1)
            : new CloudTestResult(true, "connected " + model, 7));
    public Task<PromptTryResult> TryPromptAsync(string promptKey) =>
        Task.FromResult(new PromptTryResult(true, "prompt text", "reply text", 5, string.Empty));
    public AdvancedSnapshot AdvancedSnapshot() => new(
    [
        new AdvancedItemData("prompt", "Prompt.Chat.Title", "Prompt.Chat.Purpose", "test",
            [
                new AdvancedRowData("Prompt.Chat.Persona", "", "persona text", false),
                new AdvancedRowData("Prompt.Chat.Protocol", "", "{\"action\":\"tool\"}", true),
            ]),
        new AdvancedItemData("parameter", "Advanced.Llama.Title", "Advanced.Llama.Purpose", "test",
            [new AdvancedRowData(null, "contextSize", "2048", false)]),
        new AdvancedItemData("prompt", "Prompt.LecturePersona.Title", "Prompt.LecturePersona.Purpose", "test",
            [new AdvancedRowData("Prompt.LecturePersona.Persona", "", "senior voice", false)]),
    ]);
}

/// <summary>
/// A reader that fills the seam without a document, so the window's own behaviour (open,
/// page, selection, ask, close) can be asserted without a PDF engine or a model.
/// </summary>
internal sealed class StubReader : IReaderService
{
    public string? OpenFailure { get; set; }

    public List<(int Page, string Question)> Asked { get; } = [];

    public List<(double X0, double Y0, double X1, double Y1)> Selections { get; } = [];

    public bool Closed { get; private set; }

    public string Title => "stub.pdf";

    public int PageCount => 5;

    public string? Open(string path)
    {
        Opened.Add(path);
        return OpenFailure;
    }

    public List<string> Opened { get; } = [];

    /// <summary>12-24: files that Word or PowerPoint turns into a PDF first. The turning waits for the gate and gives this result.</summary>
    public Func<string, string?>? ConvertsWithProgram { get; set; }

    public ManualResetEventSlim ConvertGate { get; } = new(false);

    public string? ConvertFailure { get; set; }

    public int ConvertThread { get; private set; }

    public string? ConvertsWith(string path) => ConvertsWithProgram?.Invoke(path);

    public string? Convert(string path)
    {
        ConvertThread = Environment.CurrentManagedThreadId;
        ConvertGate.Wait(TimeSpan.FromSeconds(20));
        return ConvertFailure;
    }

    public ReaderPageImage Render(int page, int targetWidth) => new(new byte[40 * 40 * 4], 40, 40);

    public string PageText(int page) => "page " + page;

    public string TextIn(int page, double x0, double y0, double x1, double y1)
    {
        Selections.Add((x0, y0, x1, y1));
        return "selected words";
    }

    public Task<ReaderOutline> OutlineAsync(CancellationToken ct = default) =>
        Task.FromResult(new ReaderOutline("summary text",
            [new ReaderSection(1, "first"), new ReaderSection(3, "third")]));

    public Task<string> AskAsync(int page, double x0, double y0, double x1, double y1,
        string question, CancellationToken ct = default)
    {
        Asked.Add((page, question));
        return Task.FromResult("answer for page " + page);
    }

    public void Close() => Closed = true;
}
