using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// [C12] Design 22, 4.1 and 7.2, design 40, section 3: the confirm cards under an answer: their lines and buttons, a decision made
/// on the card or anywhere else, the edit form, a refused write, five at most, the sample answer with a card, both languages.
/// </summary>
internal static partial class Program
{
    private static CardItem ChatRow(string reference, string heading, string when, string? place = null, CardSaid? said = null) =>
        new(heading, string.Empty, "From the chat") { Ref = reference, Heading = heading, EventTime = when, Place = place, Said = said };

    private static (ShellViewModel Shell, ShellWindow Window) OpenChat(IShellDataSource source)
    {
        var shell = new ShellViewModel(source);
        var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
        window.Show();
        Pump();
        if (!shell.AssistantOpen) shell.ToggleAssistantCommand.Execute(null);
        Pump();
        return (shell, window);
    }

    private static ChatMessage AskAndWait(ShellViewModel shell, string words)
    {
        shell.InputText = words;
        shell.SubmitInputCommand.Execute(null);
        PumpUntil(() => shell.Chat.LastOrDefault() is { IsAssistant: true, IsPending: false });
        Pump();
        return shell.Chat.Last();
    }

    private static List<T> Shown<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Where(c => c.Name == name && c.IsEffectivelyVisible).ToList();

    private static void ChatCardTests()
    {
        Test("chat_card_shows_its_lines_and_three_buttons_and_leaves_out_the_chats_own_two_in_both_languages", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    Localizer.SetLanguage(language);
                    var when = $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–15:00";
                    var source = new RecordingSource();
                    source.ExtraRows.Add(ChatRow("c1", "ABC123 小组讨论", when, "DK A", new CardSaid("后天下午2点", true)));
                    source.NextReply = new AssistantReply("已放进待确认：ABC123 小组讨论。确认后才会写进日历。", [])
                    {
                        Cards = ["c1"], Choices = ["确认写进日历", "忽略这一条", "换一种方式重读"], ChoiceIds = ["f1:ok", "f1:drop", "f1:reread"],
                    };
                    var (shell, window) = OpenChat(source);
                    try
                    {
                        var answer = AskAndWait(shell, "后天下午2点ABC123小组讨论，在DK A");
                        Check(answer.Cards.Count == 1 && answer.HasCards && !answer.HasMoreCards, $"{language}: {answer.Cards.Count} card(s)");
                        var card = answer.Cards[0];
                        var lines = new[] { string.Format(Localizer.Get("Chat.Card.Said"), "后天下午2点"), Localizer.Get("Chat.Card.EndAssumed") };
                        Check(card.Title == "ABC123 小组讨论" && card.When == when && card.Place == "DK A" && card.Lines.SequenceEqual(lines)
                              && card.IsWaiting && card.CanRevise && card.CanPress, $"{language}: the card: {card.Title} | {card.When} | {card.Place} | {string.Join(" / ", card.Lines)}");
                        string Text(string name) => string.Join("|", Shown<TextBlock>(window, name).Select(t => t.Text));
                        Check(Shown<Border>(window, "ChatCard").Count == 1 && Text("ChatCardTitle") == card.Title && Text("ChatCardWhen") == when
                              && Text("ChatCardPlace") == "DK A", $"{language}: drawn: '{Text("ChatCardTitle")}' '{Text("ChatCardWhen")}' '{Text("ChatCardPlace")}'");
                        var drawnLines = Shown<ItemsControl>(window, "ChatCardLines").SelectMany(c => c.GetVisualDescendants().OfType<TextBlock>()).Select(t => t.Text).ToList();
                        Check(drawnLines.SequenceEqual(lines), $"{language}: lines drawn: {string.Join(" / ", drawnLines)}");
                        var buttons = new[] { ("ChatCardConfirm", "Dialog.Confirm"), ("ChatCardRevise", "Dialog.Revise"), ("ChatCardIgnore", "Dialog.Ignore") };
                        foreach (var (name, key) in buttons)
                            Check(Shown<Button>(window, name) is [{ IsEnabled: true } b] && b.Content as string == Localizer.Get(key), $"{language}: {name} is not '{Localizer.Get(key)}'");
                        // design 40, 3-2: beside one card the chat's own 确认 / 忽略 are left out; another button stays
                        Check(answer.Choices.Select(c => c.Label).SequenceEqual(["换一种方式重读"]), $"{language}: the chat's buttons: {string.Join(", ", answer.Choices.Select(c => c.Label))}");
                        Check(Shown<TextBlock>(window, "ChatCardWorking").Count == 0 && Shown<TextBlock>(window, "ChatCardFailure").Count == 0
                              && Shown<WrapPanel>(window, "ChatCardWritten").Count == 0 && Shown<TextBlock>(window, "ChatCardIgnored").Count == 0
                              && Shown<TextBlock>(window, "ChatCardGone").Count == 0, $"{language}: a decided or busy line shows on a waiting card");
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("chat_card_of_a_task_shows_its_due_date_and_once_written_offers_the_tasks_page", (_, _) =>
        {
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            foreach (var due in new DateTime?[] { DateTime.Today.AddDays(4), null })
            {
                Localizer.SetLanguage(language);
                var source = new RecordingSource { Draft = new PendingDraft("CST334 essay", null, "", "", "", due, HasEvent: false, HasTask: true) };
                source.ExtraRows.Add(new CardItem("CST334 essay", string.Empty, "From the chat") { Ref = "t1", Heading = "CST334 essay" });
                source.NextReply = new AssistantReply("ok", []) { Cards = ["t1"] };
                var (shell, window) = OpenChat(source);
                try
                {
                    var card = AskAndWait(shell, "add the CST334 essay").Cards.Single();
                    var when = due is { } d ? string.Format(Localizer.Get("Reminder.When.Task"), WhenText.Date(d)) : Localizer.Get("Tasks.Group.NoDate");
                    Check(card.IsTask && card.When == when && Shown<TextBlock>(window, "ChatCardWhen") is [{ Text: var drawn }] && drawn == when, $"{language}: when '{card.When}'");
                    Check(Shown<Button>(window, "ChatCardConfirm").Count == 1 && Shown<Button>(window, "ChatCardRevise").Count == 1 && Shown<Button>(window, "ChatCardIgnore").Count == 1,
                        $"{language}: not the three buttons");
                    Shown<Button>(window, "ChatCardConfirm").Single().Command!.Execute(null);
                    PumpConfirmation(shell);
                    Pump();
                    Check(Shown<WrapPanel>(window, "ChatCardWritten").Count == 0 && Shown<WrapPanel>(window, "ChatCardTaskWritten") is [var written]
                          && written.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == (language == Localizer.English ? "Added to Tasks" : "已记进任务")), $"{language}: a written task says it is in the calendar, or nothing");
                    var go = Shown<Button>(window, "ChatCardGoTasks").Single();
                    Check(go.Content as string == (language == Localizer.English ? "Go to Tasks" : "去任务"), $"{language}: '{go.Content}'");
                    go.Command!.Execute(null);
                    Pump();
                    Check(shell.CurrentPage == NavPage.Tasks, $"{language}: 去任务 went to {shell.CurrentPage}");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }

            Localizer.SetLanguage(Localizer.Chinese);
        });

        Test("chat_card_without_a_place_or_basis_draws_no_empty_line_and_a_whole_day_says_so", (_, _) =>
        {
            var allDay = $"{WhenText.Date(DateTime.Today.AddDays(3))} {Localizer.Get("Calendar.AllDay")}";
            var source = new RecordingSource();
            source.ExtraRows.Add(ChatRow("c1", "XYZ110 交报告", allDay));
            source.NextReply = new AssistantReply("已放进待确认：XYZ110 交报告。", []) { Cards = ["c1"] };
            var (shell, window) = OpenChat(source);
            try
            {
                var card = AskAndWait(shell, "大后天交 XYZ110 报告，加进日历").Cards.Single();
                Check(card.When == allDay && card.When.EndsWith(Localizer.Get("Calendar.AllDay"), StringComparison.Ordinal), $"when: '{card.When}'");
                Check(!card.HasPlace && !card.HasLines && Shown<TextBlock>(window, "ChatCardPlace").Count == 0 && Shown<ItemsControl>(window, "ChatCardLines").Count == 0,
                    "an empty place or basis line is drawn");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("chat_card_confirm_writes_once_without_the_decision_dialog_and_offers_the_calendar", (_, _) =>
        {
            var source = new RecordingSource();
            source.ExtraRows.Add(ChatRow("c1", "ABC123 小组讨论", $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–15:00", "DK A"));
            source.NextReply = new AssistantReply("已放进待确认：ABC123 小组讨论。", []) { Cards = ["c1"] };
            var (shell, window) = OpenChat(source);
            try
            {
                var card = AskAndWait(shell, "后天下午2点ABC123小组讨论").Cards.Single();
                var waitingBefore = shell.PendingCount;
                var opened = new List<DialogKind>();
                shell.Dialog.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DialogViewModel.Kind) && shell.Dialog.IsOpen) opened.Add(shell.Dialog.Kind); };
                Shown<Button>(window, "ChatCardConfirm").Single().Command!.Execute(null);
                PumpConfirmation(shell);
                Pump();
                Check(source.Confirmed.Count(c => c.Ref == "c1") == 1 && source.Ignored.Count == 0, $"written {source.Confirmed.Count} time(s)");
                Check(opened.Count == 0 && !shell.Dialog.IsOpen, $"a dialog opened: {string.Join(", ", opened)}");
                Check(card.IsWritten && shell.PendingCount == waitingBefore - 1, $"after confirming: state {card.State}, To confirm {waitingBefore} -> {shell.PendingCount}");
                var written = Shown<WrapPanel>(window, "ChatCardWritten");
                Check(written.Count == 1 && written[0].GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Localizer.Get("Chat.Card.Written"))
                      && Shown<Button>(window, "ChatCardConfirm").Count == 0 && Shown<Button>(window, "ChatCardGoCalendar") is [{ Content: string go }]
                      && go == Localizer.Get("Chat.Card.GoCalendar"), "「已写进日历」 and 「去日历」 are not drawn in place of the buttons");
                Shown<Button>(window, "ChatCardGoCalendar").Single().Command!.Execute(null);
                Pump();
                Check(shell.CurrentPage == NavPage.Calendar && card.Day is { } day && shell.Calendar.SelectedDate == day.Date,
                    $"去日历: page {shell.CurrentPage}, day {shell.Calendar.SelectedDate:yyyy-MM-dd}, card day {card.Day:yyyy-MM-dd}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        // design 50, B5: an entry changed in the chat has a card like a new one; it says when the entry was, and 去日历 goes to the new day
        Test("chat_card_of_a_change_says_when_it_was_and_goes_to_the_new_day", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                {
                    Localizer.SetLanguage(language);
                    var to = DateTime.Today.AddDays(4);
                    var was = $"{WhenText.Date(DateTime.Today.AddDays(1))} 19:00–20:30";
                    var row = ChatRow("c1", "ABC123", $"{WhenText.Date(to)} 19:00–20:30");
                    (row.Was, row.ChangedTo) = (was, to);
                    var source = new RecordingSource();
                    source.ExtraRows.Add(row);
                    source.NextReply = new AssistantReply("OK.", []) { Cards = ["c1"] };
                    var (shell, window) = OpenChat(source);
                    try
                    {
                        var card = AskAndWait(shell, "move it").Cards.Single();
                        Check(card.Lines.SequenceEqual([string.Format(Localizer.Get("Chat.Card.Was"), was)]) && card.When == row.EventTime && card.Day == to,
                            $"{language}: {card.When} | {string.Join(" / ", card.Lines)} | {card.Day:yyyy-MM-dd}");
                        card.GoCalendarCommand.Execute(null);
                        Pump();
                        Check(shell.CurrentPage == NavPage.Calendar && shell.Calendar.SelectedDate == to, $"{language}: {shell.CurrentPage} {shell.Calendar.SelectedDate:yyyy-MM-dd}");
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        // the user's rule of 12-24: what the student moves is written at once, so its card never stood under To confirm
        Test("chat_card_of_a_change_written_at_once_says_when_it_was_and_takes_it_back", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                foreach (var task in new[] { false, true })
                {
                    Localizer.SetLanguage(language);
                    var to = DateTime.Today.AddDays(4);
                    var (was, now) = ($"{WhenText.Date(DateTime.Today.AddDays(1))} 19:00–20:30", $"{WhenText.Date(to)} 19:00–20:30");
                    var source = new RecordingSource();
                    source.WrittenGroups.Add("w1");
                    source.CardStates["w1"] = ChatCardState.Written;
                    source.WrittenCards["w1"] = new ChatCardFacts("ABC123", now, task ? null : "DK A", was, to, task);
                    source.NextReply = new AssistantReply("OK.", []) { Cards = ["w1"] };
                    var (shell, window) = OpenChat(source);
                    try
                    {
                        var card = AskAndWait(shell, "move it").Cards.Single();
                        Pump();
                        string Text(string name) => string.Join("|", Shown<TextBlock>(window, name).Select(t => t.Text));
                        var lines = Shown<ItemsControl>(window, "ChatCardLines").SelectMany(i => i.GetVisualDescendants().OfType<TextBlock>()).Select(t => t.Text).ToList();
                        Check(card.State == ChatCardState.Written && Text("ChatCardTitle") == "ABC123" && Text("ChatCardWhen") == now && Text("ChatCardPlace") == (task ? "" : "DK A")
                              && lines.SequenceEqual([string.Format(Localizer.Get("Chat.Card.Was"), was)]), $"{language}: '{Text("ChatCardTitle")}' '{Text("ChatCardWhen")}' '{Text("ChatCardPlace")}' {string.Join(" / ", lines)}");
                        Check(Shown<Button>(window, "ChatCardConfirm").Count == 0 && Shown<Button>(window, "ChatCardIgnore").Count == 0 && Shown<Button>(window, task ? "ChatCardGoTasks" : "ChatCardGoCalendar").Count == 1,
                            $"{language}: the buttons of a written card");
                        var undo = Shown<Button>(window, task ? "ChatCardTaskUndo" : "ChatCardUndo");
                        Check(undo is [{ Content: string said }] && said == Localizer.Get("Undo.Ask"), $"{language}: {undo.Count} button(s) that take it back");
                        (task ? card.GoTasksCommand : card.GoCalendarCommand).Execute(null);
                        Pump();
                        Check(task ? shell.CurrentPage == NavPage.Tasks : shell.CurrentPage == NavPage.Calendar && shell.Calendar.SelectedDate == to, $"{language}: {shell.CurrentPage} {shell.Calendar.SelectedDate:yyyy-MM-dd}");
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("chat_card_ignore_asks_nothing_and_leaves_the_calendar_alone", (_, _) =>
        {
            var source = new RecordingSource();
            source.ExtraRows.Add(ChatRow("c1", "ABC123 小组讨论", $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–15:00"));
            source.NextReply = new AssistantReply("已放进待确认：ABC123 小组讨论。", []) { Cards = ["c1"] };
            var (shell, window) = OpenChat(source);
            try
            {
                var card = AskAndWait(shell, "后天下午2点ABC123小组讨论").Cards.Single();
                Shown<Button>(window, "ChatCardIgnore").Single().Command!.Execute(null);
                Pump();
                Check(source.Ignored.Count(c => c.Ref == "c1") == 1 && source.Confirmed.Count == 0 && !shell.Dialog.IsOpen,
                    $"ignored {source.Ignored.Count}, written {source.Confirmed.Count}, dialog {shell.Dialog.Kind}");
                Check(card.IsIgnored && Shown<TextBlock>(window, "ChatCardIgnored") is [{ Text: var text }] && text == Localizer.Get("Chat.Card.Ignored")
                      && Shown<Button>(window, "ChatCardIgnore").Count == 0, $"after ignoring: {card.State}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("chat_card_follows_its_proposal_by_id_in_every_answer_whichever_way_it_was_decided", (_, _) =>
        {
            var source = new RecordingSource();
            var row = ChatRow("c1", "ABC123 小组讨论", $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–15:00");
            source.ExtraRows.Add(row);
            source.ExtraRows.Add(ChatRow("c2", "XYZ110 Lab", $"{WhenText.Date(DateTime.Today.AddDays(4))} 09:00–10:00"));
            var (shell, window) = OpenChat(source);
            try
            {
                source.NextReply = new AssistantReply("已放进待确认：ABC123 小组讨论。", []) { Cards = ["c1"] };
                var first = AskAndWait(shell, "后天下午2点ABC123小组讨论").Cards.Single();
                source.NextReply = new AssistantReply("已放进待确认 2 条。", []) { Cards = ["c1", "c2"] };
                var later = AskAndWait(shell, "再加一个周一早上9点的 XYZ110 Lab").Cards.ToList();
                Check(later.Count == 2 && later[0].Reference == "c1" && later.All(c => c.IsWaiting), $"the second answer: {later.Count} card(s)");

                // 确认 on To confirm: both cards with that id say it is written (40, 3-3; 22 7.2's third test, by 40)
                shell.ConfirmIncomingCommand.Execute(shell.Inbox.First(e => e.Head.Ref == "c1"));
                PumpConfirmation(shell);
                Pump();
                Check(first.IsWritten && later[0].IsWritten && later[1].IsWaiting, $"after To confirm: {first.State}, {later[0].State}, {later[1].State}");

                // decided elsewhere and gone from To confirm: 「已在待确认页处理」
                source.ExtraRows.RemoveAll(r => r.Ref == "c2");
                shell.ReloadBoards();
                Pump();
                Check(later[1].IsGone && Shown<TextBlock>(window, "ChatCardGone") is [{ Text: var gone }] && gone == Localizer.Get("Chat.Card.Gone"),
                    $"gone: {later[1].State}");
                Check(Shown<WrapPanel>(window, "ChatCardWritten").Count == 2, $"written lines drawn: {Shown<WrapPanel>(window, "ChatCardWritten").Count}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("chat_card_note_that_nothing_is_written_goes_once_every_card_is_decided", (_, _) =>
        {
            var source = new RecordingSource();
            foreach (var (id, title) in new[] { ("c1", "ABC123 小组讨论"), ("c2", "XYZ110 Lab") })
                source.ExtraRows.Add(ChatRow(id, title, $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–15:00"));
            const string waits = "还没有写入：2 条提议在「待确认」里，确认后才生效。", other = "图里有一行没看清。";
            source.NextReply = new AssistantReply("已放进待确认 2 条。", [other, waits]) { Cards = ["c1", "c2"], WaitingNote = waits };
            var (shell, window) = OpenChat(source);
            try
            {
                var answer = AskAndWait(shell, "把这两件加进日历");
                Check(answer.Note == other + "\n" + waits, $"at first: {answer.Note}");
                Shown<Button>(window, "ChatCardConfirm")[0].Command!.Execute(null);
                PumpConfirmation(shell);
                Pump();
                Check(answer.Cards[0].IsWritten && answer.Note == other + "\n" + waits, $"one still waits: {answer.Cards[0].State}, {answer.Note}");
                Shown<Button>(window, "ChatCardIgnore").Single().Command!.Execute(null);
                Pump();
                Check(answer.Cards[1].IsIgnored && answer.Note == other, $"all decided: {answer.Cards[1].State}, {answer.Note}");

                // it was the only note: the line goes and leaves no empty one
                source.ExtraRows.Add(ChatRow("c3", "DEF204 quiz", $"{WhenText.Date(DateTime.Today.AddDays(3))} 10:00–11:00"));
                source.NextReply = new AssistantReply("已放进待确认。", [waits]) { Cards = ["c3"], WaitingNote = waits };
                var alone = AskAndWait(shell, "再加一个 DEF204 quiz");
                Shown<Button>(window, "ChatCardIgnore").Single().Command!.Execute(null);
                Pump();
                Check(!alone.HasNote, $"the only note stays: {alone.Note}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("chat_card_edit_opens_the_form_and_saving_or_going_back_returns_to_the_conversation", (_, _) =>
        {
            var source = new RecordingSource();
            source.ExtraRows.Add(ChatRow("c1", "ABC123 小组讨论", $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–15:00"));
            source.NextReply = new AssistantReply("已放进待确认：ABC123 小组讨论。", []) { Cards = ["c1"] };
            var (shell, window) = OpenChat(source);
            try
            {
                var card = AskAndWait(shell, "后天下午2点ABC123小组讨论").Cards.Single();
                Shown<Button>(window, "ChatCardRevise").Single().Command!.Execute(null);
                Pump();
                Check(shell.Dialog.IsOpen && shell.Dialog.Kind == DialogKind.PendingEdit && shell.Dialog.Form is { } form0 && form0.Title == source.Draft!.Title,
                    $"修改 opened {shell.Dialog.Kind}");
                shell.Dialog.Buttons.Last().Command.Execute(null); // 返回
                Pump();
                Check(!shell.Dialog.IsOpen && source.Revisions.Count == 0, $"返回 left {shell.Dialog.Kind} open");

                Shown<Button>(window, "ChatCardRevise").Single().Command!.Execute(null);
                Pump();
                shell.Dialog.Form!.Start = "16:00";
                shell.Dialog.Form.End = "17:00";
                shell.Dialog.Buttons.First(b => b.Primary).Command.Execute(null); // 保存修改
                Pump();
                Check(!shell.Dialog.IsOpen && source.Revisions is [{ Start: "16:00", End: "17:00" }] && shell.Toast == Localizer.Get("Revise.Saved") && card.IsWaiting,
                    $"after saving: dialog {shell.Dialog.Kind}, revisions {source.Revisions.Count}, toast '{shell.Toast}', card {card.State}");

                // the To confirm page's own 修改 still goes back to its decision dialog
                shell.Navigate(NavPage.Inbox);
                shell.ReviseIncomingCommand.Execute(shell.Inbox.First(e => e.Head.Ref == "c1"));
                Pump();
                shell.Dialog.Buttons.First(b => b.Primary).Command.Execute(null);
                Pump();
                Check(shell.Dialog.IsOpen && shell.Dialog.Kind == DialogKind.IncomingDecision, $"To confirm's 修改 then save: {shell.Dialog.Kind}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("chat_card_refused_write_says_why_and_keeps_its_buttons", (_, _) =>
        {
            var source = new RecordingSource { RefuseConfirm = "refused by the store" };
            source.ExtraRows.Add(ChatRow("c1", "ABC123 小组讨论", $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–15:00"));
            source.NextReply = new AssistantReply("已放进待确认：ABC123 小组讨论。", []) { Cards = ["c1"] };
            var (shell, window) = OpenChat(source);
            try
            {
                var card = AskAndWait(shell, "后天下午2点ABC123小组讨论").Cards.Single();
                Shown<Button>(window, "ChatCardConfirm").Single().Command!.Execute(null);
                PumpConfirmation(shell);
                Pump();
                Check(card.IsWaiting && card.Failure == "refused by the store" && Shown<TextBlock>(window, "ChatCardFailure") is [{ Text: "refused by the store" }]
                      && Shown<Button>(window, "ChatCardConfirm") is [{ IsEnabled: true }] && source.Confirmed.Count == 0,
                    $"after a refusal: {card.State}, '{card.Failure}'");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("chat_card_six_proposals_show_five_and_say_the_rest_are_under_to_confirm", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    Localizer.SetLanguage(language);
                    var source = new RecordingSource();
                    var ids = Enumerable.Range(1, 6).Select(i => $"c{i}").ToList();
                    foreach (var (id, i) in ids.Select((id, i) => (id, i)))
                        source.ExtraRows.Add(ChatRow(id, $"ABC123 Quiz {i + 1}", $"{WhenText.Date(DateTime.Today.AddDays(i + 1))} 10:00–11:00"));
                    source.NextReply = new AssistantReply("已放进待确认 6 条。", [])
                    {
                        Cards = ids, Choices = ["全部确认写进日历（6）", "全部忽略"], ChoiceIds = ["f1:ok", "f1:drop"],
                    };
                    var (shell, window) = OpenChat(source);
                    try
                    {
                        var answer = AskAndWait(shell, "把这六次测验都加进日历");
                        var more = string.Format(Localizer.Get("Chat.Card.More.One"), 1);
                        Check(answer.Cards.Select(c => c.Reference).SequenceEqual(ids.Take(5)) && answer.MoreCardsText == more
                              && Shown<TextBlock>(window, "AnswerCardsMore") is [{ Text: var drawn }] && drawn == more, $"{language}: {answer.Cards.Count} card(s), '{answer.MoreCardsText}'");
                        Check(Shown<Border>(window, "ChatCard").Count == 5, $"{language}: {Shown<Border>(window, "ChatCard").Count} card(s) drawn");
                        // 40, 3-2: with several cards the chat's 全部确认 / 全部忽略 stay, under the last card
                        Check(answer.Choices.Select(c => c.Label).SequenceEqual(["全部确认写进日历（6）", "全部忽略"]), $"{language}: the chat's buttons: {answer.Choices.Count}");
                        var last = Shown<Border>(window, "ChatCard").Last();
                        var choices = Shown<ItemsControl>(window, "AnswerChoices").Single();
                        var lastBottom = last.TranslatePoint(new Point(0, last.Bounds.Height), window)!.Value.Y;
                        var choicesTop = choices.TranslatePoint(new Point(0, 0), window)!.Value.Y;
                        Check(choicesTop >= lastBottom, $"{language}: the chat's buttons at {choicesTop:0}, the last card ends at {lastBottom:0}");
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("chat_card_sample_picture_answer_carries_a_card_that_edits_confirms_and_stays_written", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var (shell, window) = OpenChat(source);
            try
            {
                shell.AttachImage(MadeUpPicture());
                shell.SubmitInputCommand.Execute(null);
                PumpUntil(() => shell.Chat.LastOrDefault() is { IsAssistant: true, IsPending: false });
                Pump();
                var answer = shell.Chat.Last();
                Check(answer.Cards.Count == 1, $"{answer.Cards.Count} card(s) under the sample picture's answer");
                var card = answer.Cards[0];
                var entry = shell.Inbox.First(e => e.Head.Ref == card.Reference);
                Check(card.IsWaiting && card.Title == Localizer.Get("Demo.Image.CardTitle") && card.When.EndsWith("14:00–15:00", StringComparison.Ordinal)
                      && card.Place == "DK A" && card.Lines.Count == 2 && card.Lines.SequenceEqual(entry.Cautions.Take(2)) && card.CanRevise,
                    $"the card: {card.Title} | {card.When} | {card.Place} | {string.Join(" / ", card.Lines)}");

                // 修改: the whole day; the card's date line follows, and its basis gives way to 「改过」
                Shown<Button>(window, "ChatCardRevise").Single().Command!.Execute(null);
                Pump();
                shell.Dialog.Form!.Start = string.Empty;
                shell.Dialog.Form.End = string.Empty;
                shell.Dialog.Buttons.First(b => b.Primary).Command.Execute(null);
                Pump();
                Check(!shell.Dialog.IsOpen && card.When.EndsWith(Localizer.Get("Calendar.AllDay"), StringComparison.Ordinal)
                      && card.Lines.SequenceEqual([Localizer.Get("Inbox.Caution.Edited")]), $"after the edit: {card.When} | {string.Join(" / ", card.Lines)}");

                // 确认: one more entry on that day's calendar, one fewer under To confirm, and the card says so
                var day = card.Day!.Value;
                var entriesBefore = source.CalendarEntries(day, day).Count;
                var waitingBefore = shell.PendingCount;
                Shown<Button>(window, "ChatCardConfirm").Single().Command!.Execute(null);
                PumpConfirmation(shell);
                Pump();
                Check(source.CalendarEntries(day, day).Count == entriesBefore + 1 && shell.PendingCount == waitingBefore - 1 && card.IsWritten,
                    $"after 确认: calendar {entriesBefore} -> {source.CalendarEntries(day, day).Count}, To confirm {waitingBefore} -> {shell.PendingCount}, card {card.State}");
                shell.ReloadBoards();
                Pump();
                Check(shell.Inbox.All(e => e.Head.Ref != card.Reference) && card.IsWritten, "the written entry came back under To confirm after reading it again");

                // another picture puts a new entry there under its own id; the first card stays written
                shell.AttachImage(MadeUpPicture());
                shell.SubmitInputCommand.Execute(null);
                PumpUntil(() => shell.Chat.LastOrDefault() is { IsAssistant: true, IsPending: false } last && last != answer);
                Pump();
                var next = shell.Chat.Last().Cards.SingleOrDefault();
                Check(next is { IsWaiting: true } && next.Reference != card.Reference && card.IsWritten, $"the second picture: {next?.Reference} {next?.State}, the first {card.State}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("chat_card_picture_state_of_the_cut_off_check_draws_the_card_in_both_languages", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                {
                    // as the cut-off check opens it (Program.CutOff.cs, CutOffIn): the language first, then the state, a few pumps
                    Localizer.SetLanguage(Localizer.English);
                    var vm = new ShellViewModel();
                    vm.ApplyLanguage(language);
                    var window = new ShellWindow(vm) { Width = 884, Height = 510 };
                    window.Show();
                    try
                    {
                        for (var i = 0; i < 12; i++)
                        {
                            Pump();
                            Thread.Sleep(10);
                        }

                        ShellScenarios.Apply(vm, "chat-picture");
                        for (var i = 0; i < 12; i++)
                        {
                            Pump();
                            Thread.Sleep(10);
                        }

                        Check(Shown<Border>(window, "ChatCard").Count == 1 && Shown<Button>(window, "ChatCardConfirm").Count == 1
                              && Shown<Button>(window, "ChatCardRevise").Count == 1 && Shown<Button>(window, "ChatCardIgnore").Count == 1,
                            $"{language}: the state shows {Shown<Border>(window, "ChatCard").Count} card(s)");
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>[C12] Set by a test: the store refuses the write with this sentence.</summary>
    public string? RefuseConfirm { get; set; }

    /// <summary>The user's rule of 12-24: the cards of changes that were written at once.</summary>
    public Dictionary<string, ChatCardFacts> WrittenCards { get; } = new(StringComparer.Ordinal);

    public ChatCardFacts? WrittenCardOf(string reference) => WrittenCards.GetValueOrDefault(reference);

    /// <summary>[C12] Design 40, 3-3: asked by id (not counted as a read of To confirm).</summary>
    public ChatCardState ChatCardStateOf(string reference)
    {
        if (Undone.Contains(reference) && !KeptOf.ContainsKey(reference)) return ChatCardState.Undone; // 4-3: Program.Undo.cs
        if (CardStates.TryGetValue(reference, out var told)) return told; // design 32, R16
        if (Confirmed.Any(c => c.Ref == reference)) return ChatCardState.Written;
        if (Ignored.Any(c => c.Ref == reference)) return ChatCardState.Ignored;
        return reference == "p1" || PortalRows.Concat(ExtraRows).Any(r => r.Ref == reference) ? ChatCardState.Waiting : ChatCardState.Gone;
    }
}
