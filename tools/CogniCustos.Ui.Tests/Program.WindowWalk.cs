using Avalonia.Threading;
using CogniCustos.Ui.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// 12-23, the walk through the real window (a3d1489): times typed on a Chinese keyboard, an old error that stayed, an entry that could
/// not be moved to another day, long choices cut off in the assistant, and a question that could not be stopped.
/// </summary>
internal static partial class Program
{
    private static void WindowWalkTests()
    {
        Test("calendar_form_reads_wide_times_and_an_old_error_goes_with_the_next_change", (_, _) =>
        {
            var shell = new ShellViewModel(new DemoShellDataSource());
            Pump();
            var cal = shell.Calendar;
            cal.OpenForAdd(DateTime.Today.AddDays(200));
            var before = cal.DayEntries.Count;
            cal.FormTitle = "Group meeting";
            cal.FormStart = "１５：００";
            cal.FormEnd = "14：00";
            cal.SaveCommand.Execute(null);
            Check(cal.ShowErrorMessage && cal.Message == Localizer.Get("Calendar.Error.Order"), $"15:00 to 14:00, typed with wide signs: '{cal.Message}'");
            cal.FormEnd = "17：30";
            Check(!cal.HasMessage, $"the end is after the start now and it still says '{cal.Message}'");
            cal.SaveCommand.Execute(null);
            Check(cal.DayEntries.Count == before + 1 && cal.DayEntries.Any(e => e.Title == "Group meeting" && e.TimeText == "15:00–17:30"),
                $"not saved as 15:00–17:30: '{cal.Message}', {string.Join(", ", cal.DayEntries.Select(e => e.TimeText))}");
            Check(cal.ShowDoneMessage, "the done line is missing");

            // every box of the form takes the error away, the title and the link too
            foreach (var (wrong, right) in new (Action, Action)[]
                     {
                         (() => cal.FormTitle = " ", () => cal.FormTitle = "x"),
                         (() => cal.FormStart = "9.5", () => cal.FormStart = "09:00"),
                         (() => cal.FormLink = "javascript:alert(1)", () => cal.FormLink = string.Empty),
                     })
            {
                cal.OpenForAdd(DateTime.Today.AddDays(200));
                cal.FormTitle = "x";
                wrong();
                cal.SaveCommand.Execute(null);
                Check(cal.ShowErrorMessage, "a wrong form was saved");
                right();
                Check(!cal.HasMessage, $"put right, and it still says '{cal.Message}'");
            }
        });

        Test("time_boxes_read_the_ways_a_student_writes_one_time_and_refuse_what_can_be_two", (_, _) =>
        {
            foreach (var (typed, time) in new (string, string?)[]
                     {
                         ("1500", "15:00"), ("930", "09:30"), ("0830", "08:30"), ("0150", "01:50"), ("15", "15:00"), ("9", "09:00"), ("15.30", "15:30"), ("9:05", "09:05"),
                         ("3pm", "15:00"), ("3 PM", "15:00"), ("3.30 p.m.", "15:30"), ("330pm", "15:30"), ("12am", "00:00"), ("12pm", "12:00"), ("9:15 am", "09:15"),
                         ("下午3点", "15:00"), ("下午三点半", "15:30"), ("下午3：30", "15:30"), ("晚上8点", "20:00"), ("晚上八点一刻", "20:15"), ("15点", "15:00"), ("十五点三十", "15:30"),
                         ("二十点零五分", "20:05"), ("中午12点", "12:00"), ("中午一点", "13:00"), ("上午9:30", "09:30"), ("凌晨两点", "02:00"), ("零点", "00:00"), ("9点半", "09:30"),
                         ("１５：００", "15:00"), ("１５００", "15:00"),
                         ("3", null), ("3点", null), ("330", null), ("三点半", null), ("晚上12点", null), ("上午12点", null), ("2500", null), ("1575", null), ("13pm", null), ("0am", null),
                         ("9.5", null), ("下午", null), ("十十点", null), ("15001", null), ("-3", null), ("abc", null), ("", null), (" ", null),
                     })
            {
                var read = ClockWords.Read(typed) is { } t ? $"{t.Hours:00}:{t.Minutes:00}" : null;
                Check(read == time, $"'{typed}' reads as {read ?? "nothing"}, not {time ?? "nothing"}");
            }

            var shell = new ShellViewModel(new DemoShellDataSource());
            Pump();
            var cal = shell.Calendar;
            cal.OpenForAdd(DateTime.Today.AddDays(200));
            (cal.FormTitle, cal.FormStart, cal.FormEnd) = ("Lab report", "3", "1630");
            cal.SaveCommand.Execute(null);
            Check(cal.ShowErrorMessage && cal.Message == Localizer.Get("Calendar.Error.Time"), $"'3' was taken: '{cal.Message}'");
            cal.FormStart = "下午3点";
            cal.SaveCommand.Execute(null);
            Check(cal.DayEntries.Any(e => e.Title == "Lab report" && e.TimeText == "15:00–16:30"), $"'{cal.Message}', {string.Join(", ", cal.DayEntries.Select(e => e.TimeText))}");

            // the form that corrects a waiting card hands over plain times; what is no time stays as typed, so that the check can say so
            var form = new PendingEditViewModel(new PendingDraft("ABC123 Tutorial", DateTime.Today.AddDays(200), "14:00", "15:00", "", null, true, false)) { Start = "3pm", End = "1630" };
            Check(form.ToDraft() is { Start: "15:00", End: "16:30" }, $"the draft says {form.ToDraft().Start}–{form.ToDraft().End}");
            form.End = " later ";
            Check(form.ToDraft().End == "later", $"'later' became '{form.ToDraft().End}'");
            form.Start = form.End = "";
            Check(form.ToDraft() is { Start: "", End: "" }, "an all-day entry got times");
        });

        Test("calendar_entry_moves_to_another_day_and_says_where", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            Pump();
            var cal = shell.Calendar;
            var from = DateTime.Today.AddDays(200);
            var to = from.AddDays(40); // another month
            Check(source.AddCalendarEntry(from, "15:00", "16:00", "Library") is null, "the entry was not added");
            cal.ShowDay(from, string.Empty);
            cal.DayEntries.Single(e => e.Title == "Library").EditCommand.Execute(null);
            Check(cal.IsEditing && cal.FormDate == from, $"the form opens on {cal.FormDate:d}, not on the entry's day");
            cal.FormDate = to;
            cal.FormTitle = "Library, floor 2";
            cal.SaveCommand.Execute(null);
            Pump();
            Check(cal.SelectedDate == to && cal.DayEntries.Any(e => e.Title == "Library, floor 2") && !source.CalendarEntries(from, from).Any(e => e.Title.StartsWith("Library", StringComparison.Ordinal)),
                $"shown {cal.SelectedDate:d}, {string.Join(", ", cal.DayEntries.Select(e => e.Title))}");
            Check(cal.ShowDoneMessage && cal.Message == string.Format(Localizer.Get("Calendar.Done.Moved"), WhenText.Date(to)), $"it says '{cal.Message}'");
            Check(!cal.IsEditing, "the form stayed in edit mode");

            // a press on a day of the month picks that day and keeps what was typed; nothing moves before 保存
            cal.DayEntries.Single(e => e.Title == "Library, floor 2").EditCommand.Execute(null);
            cal.FormEnd = "16:45";
            var cell = cal.Weeks.SelectMany(w => w.Days).First(d => d.InMonth && d.Date != to);
            cell.SelectCommand!.Execute(null);
            Check(cal.IsEditing && cal.FormDate == cell.Date && cal.FormEnd == "16:45" && cal.SelectedDate == cell.Date && cell.IsSelected,
                $"after a press on {cell.Date:d}: editing {cal.IsEditing}, date {cal.FormDate:d}, end {cal.FormEnd}");
            Check(source.CalendarEntries(to, to).Any(e => e.Title == "Library, floor 2"), "the press alone moved the entry");
            cal.CancelEditCommand.Execute(null);
            Check(!cal.IsEditing && source.CalendarEntries(to, to).Any(e => e.Title == "Library, floor 2" && e.End == "16:00"), "取消 changed the entry");
            cell.SelectCommand.Execute(null);
            cal.FormTitle = "New one";
            var other = cal.Weeks.SelectMany(w => w.Days).First(d => d.InMonth && d.Date != cell.Date);
            other.SelectCommand!.Execute(null);
            Check(!cal.IsEditing && cal.SelectedDate == other.Date && cal.FormTitle == "New one", $"a press on another day while a new entry is written: {cal.SelectedDate:d}, the title '{cal.FormTitle}'");
            cal.SaveCommand.Execute(null);
            Check(source.CalendarEntries(other.Date, other.Date).Any(e => e.Title == "New one"), "the new entry did not go on the day chosen last");

            // no date, and a date that could not be read
            cal.ShowDay(to, string.Empty);
            cal.DayEntries.Single(e => e.Title == "Library, floor 2").EditCommand.Execute(null);
            cal.GoTodayCommand.Execute(null); // to look at this month, not to choose the entry's new day
            Check(cal.IsEditing && cal.FormDate == to && cal.Weeks.SelectMany(w => w.Days).Any(d => d.InMonth && d.Date == DateTime.Today), $"今天 while an entry is changed: the form says {cal.FormDate:d}");
            cal.FormDate = null;
            cal.SaveCommand.Execute(null);
            Check(cal.ShowErrorMessage && cal.Message == Localizer.Get("Calendar.Error.Date") && cal.IsEditing, $"without a date: '{cal.Message}'");
            cal.FormDate = to;
            Check(!cal.HasMessage, "a date was picked and the error stayed");
            cal.ReportBadDate("32/13");
            Check(cal.ShowErrorMessage && cal.Message.Contains("32/13"), $"a date nobody can read: '{cal.Message}'");
            cal.SaveCommand.Execute(null);
            Check(cal.IsEditing && cal.ShowErrorMessage, "the first save after an unread date went through");
            cal.SaveCommand.Execute(null);
            Check(!cal.IsEditing && cal.Message == Localizer.Get("Calendar.Done.Edit"), $"the second save with the date shown: '{cal.Message}'");
        });

        Test("calendar_entry_with_a_task_of_its_name_says_the_task_stays", (_, _) =>
        {
            var source = new RecordingSource();
            var day = DateTime.Today.AddDays(2);
            source.Entries.Add(new CalendarEntry("5", day, "14:00", "16:00", "SDLC quiz"));
            source.Items.Add(new CalendarItemView("entry:5", CalendarItemView.Entry, day, TimeSpan.FromHours(14), TimeSpan.FromHours(16), "SDLC quiz", PairedRef: "deadline:7"));
            var shell = new ShellViewModel(source, () => DateTime.Today.AddHours(9));
            var cal = shell.Calendar;
            cal.SelectDay(day);
            cal.DayEntries.Single().EditCommand.Execute(null);
            cal.FormEnd = "17:00";
            cal.SaveCommand.Execute(null);
            Check(cal.Message == Localizer.Get("Calendar.Done.Edit"), $"same day, only the hour: '{cal.Message}'");
            cal.DayEntries.Single().EditCommand.Execute(null);
            cal.FormDate = day.AddDays(1);
            cal.SaveCommand.Execute(null);
            Check(source.Entries.Single().Date == day.AddDays(1), "the entry was not moved");
            Check(cal.Message == string.Format(Localizer.Get("Calendar.Done.Moved.Task"), WhenText.Date(day.AddDays(1)), WhenText.Date(day)), $"it says '{cal.Message}'");
        });

        foreach (var (width, height) in new[] { (1280, 720), (1024, 768), (884, 510) })
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                Test($"calendar_edit_form_shows_its_date_and_its_buttons_{width}x{height}_{language[..2]}", (_, _) =>
                {
                    Localizer.SetLanguage(language);
                    var source = new DemoShellDataSource();
                    var day = DateTime.Today.AddDays(200);
                    Check(source.AddCalendarEntry(day, "15:00", "16:00", "Library") is null, "the entry was not added");
                    var shell = new ShellViewModel(source);
                    shell.ApplyLanguage(language);
                    shell.Navigate(NavPage.Calendar);
                    var w = new ShellWindow(shell) { Width = width, Height = height };
                    w.Show();
                    try
                    {
                        foreach (var open in new[] { false, true })
                        {
                            if (open && width < 1280) continue; // the panel lies over the day card there (R2d)
                            shell.AssistantOpen = open;
                            shell.Calendar.ShowDay(day, string.Empty);
                            SettleWindow();
                            Check(!Find<Grid>(w, "EntryDateRow").IsEffectivelyVisible, "a new entry shows the date row of an edit");
                            shell.Calendar.DayEntries.Single(e => e.Title == "Library").EditCommand.Execute(null);
                            SettleWindow();
                            SaveShot(w, $"edit_{width}_{language[..2]}_{(open ? "open" : "closed")}");
                            var card = Rect(Find<Border>(w, "DayPanel"), w);
                            foreach (var name in new[] { "EntryDate", "EntrySave" })
                            {
                                var c = Shown<Control>(w, name).Single();
                                var box = Rect(c, w);
                                Check(card.Contains(box) && c.Bounds.Height >= c.DesiredSize.Height - c.Margin.Top - c.Margin.Bottom - 1,
                                    $"panel {(open ? "open" : "closed")}: {name} {box} is not whole in the card {card}");
                            }

                            // a date typed the way the program writes one
                            var date = Find<CalendarDatePicker>(w, "EntryDate");
                            var input = date.GetVisualDescendants().OfType<TextBox>().First();
                            var typed = DateTime.Today.AddDays(9);
                            input.Focus();
                            input.Text = language == Localizer.Chinese ? typed.ToString("M月d日") : typed.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture);
                            Find<Button>(w, "EntrySave").Focus();
                            Pump();
                            Check(shell.Calendar.FormDate == typed && !shell.Calendar.MessageIsError, $"the typed date gives {shell.Calendar.FormDate:d}, '{shell.Calendar.Message}'");

                            shell.Calendar.CancelEditCommand.Execute(null);
                        }
                    }
                    finally
                    {
                        w.Close();
                        Pump();
                    }
                }, width, height);

        Test("answer_choices_wrap_and_keep_the_date_and_the_hour", (_, _) =>
        {
            const string Long = "要跟组员碰个头（地点：三楼休息区） 12月25日 周五 16:30–17:30";
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(language);
                var (shell, window) = OpenChat(new RecordingSource { NextReply = new AssistantReply("要改它吗？", []) { Choices = [Long, "新加一条", "不用"] } });
                try
                {
                    AskAndWait(shell, "把周五跟组员碰头改到下午五点半");
                    SettleWindow();
                    var list = Shown<ItemsControl>(window, "AnswerChoices").Single();
                    var buttons = list.GetVisualDescendants().OfType<Button>().ToList();
                    Check(buttons.Count == 3, $"{buttons.Count} buttons");
                    SaveShot(window, $"choices_{language[..2]}");
                    foreach (var b in buttons)
                    {
                        var words = b.GetVisualDescendants().OfType<TextBlock>().Single();
                        var box = Rect(b, window);
                        var text = Rect(words, window);
                        Check(Rect(list, window).Inflate(0.5).Contains(box), $"'{words.Text}': the button {box} runs out of the answer {Rect(list, window)}");
                        Check(box.Contains(text) && words.TextLayout.Width <= words.Bounds.Width + 0.5 && words.TextLayout.Height <= words.Bounds.Height + 0.5
                              && words.TextLayout.TextLines.All(l => !l.HasCollapsed), $"'{words.Text}' does not fit in {box}");
                        Check(words.Text == (string?)b.Content, "the words were changed");
                    }

                    Check(buttons[0].GetVisualDescendants().OfType<TextBlock>().Single().TextLayout.TextLines.Count > 1, "the long one is on one line: this test no longer tests wrapping");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        Test("answer_can_be_stopped_and_says_so", (_, _) =>
        {
            var source = new RecordingSource { AskGate = new TaskCompletionSource<AssistantReply?>() };
            var (shell, window) = OpenChat(source);
            try
            {
                ChatMessage Slow(string words)
                {
                    source.AskGate = new TaskCompletionSource<AssistantReply?>();
                    shell.InputText = words;
                    shell.SubmitInputCommand.Execute(null);
                    Pump();
                    return shell.Chat.Last();
                }

                // nothing for an answer that comes at once; the button after two seconds
                var pending = Slow("what should I do first");
                shell.TickWaiting(pending.AskedAt.AddSeconds(1));
                SettleWindow();
                Check(!pending.CanStop && Shown<Button>(window, "AnswerStop").Count == 0, "停下 shows before two seconds");
                shell.TickWaiting(pending.AskedAt.AddSeconds(3));
                SettleWindow();
                SaveShot(window, "stop");
                var button = Shown<Button>(window, "AnswerStop").Single();
                Check((string?)button.Content == Localizer.Get("Assistant.Wait.Stop"), $"the button reads '{button.Content}'");
                button.Command!.Execute(null);
                shell.TickWaiting(pending.AskedAt.AddSeconds(15));
                Check(source.LastProgress!.Stop.IsCancellationRequested, "the source was not told to stop");
                Check(pending is { IsPending: true, CanStop: false, HasWaitText: false } && pending.Text == Localizer.Get("Assistant.Wait.Stopping"), $"while it stops: '{pending.Text}', '{pending.WaitText}'");
                source.AskGate!.SetCanceled();
                PumpUntil(() => !pending.IsPending);
                Check(pending.Text == Localizer.Get("Assistant.Stopped") && pending is { CanStop: false, InboxLink: false }, $"stopped: '{pending.Text}'");

                // half a sentence of the model is not an answer; what the program did is
                pending = Slow("another one");
                pending.StopCommand!.Execute(null);
                source.AskGate!.SetResult(new AssistantReply("The first thing you", []) { Stamp = new AnswerStamp("builtin", "Qwen2.5 1.5B", false) });
                PumpUntil(() => !pending.IsPending);
                Check(pending.Text == Localizer.Get("Assistant.Stopped"), $"half an answer is shown: '{pending.Text}'");
                pending = Slow("ignore the second one");
                pending.StopCommand!.Execute(null);
                source.AskGate!.SetResult(new AssistantReply("Ignored: Group meeting.", []) { Stamp = new AnswerStamp("program", string.Empty, false) });
                PumpUntil(() => !pending.IsPending);
                Check(pending.Text == "Ignored: Group meeting.", $"what the program did is hidden: '{pending.Text}'");

                // an ordinary failure is still told as one, and an answer nobody stopped still comes
                pending = Slow("fails");
                source.AskGate!.SetException(new InvalidOperationException("the model file is gone"));
                PumpUntil(() => !pending.IsPending);
                Check(pending.Text == "the model file is gone", $"a failure reads '{pending.Text}'");
                pending = Slow("answers");
                source.AskGate!.SetResult(new AssistantReply("Start with the report.", []));
                PumpUntil(() => !pending.IsPending);
                Check(pending.Text == "Start with the report." && !pending.CanStop && pending.StopCommand is null, $"'{pending.Text}'");

                // the line follows the question's language, as every line of the program in the chat (design 25, R13)
                pending = Slow("明天先做什么");
                pending.StopCommand!.Execute(null);
                source.AskGate!.SetCanceled();
                PumpUntil(() => !pending.IsPending);
                Check(pending.Text == Localizer.GetIn(Localizer.Chinese, "Assistant.Stopped"), $"a Chinese question: '{pending.Text}'");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("answer_stopped_after_it_put_something_under_to_confirm_says_that_too", (_, _) =>
        {
            var source = new RecordingSource { AskGate = new TaskCompletionSource<AssistantReply?>() };
            var shell = new ShellViewModel(source);
            shell.InputText = "add the seminar and tell me about it";
            shell.SubmitInputCommand.Execute(null);
            Pump();
            var pending = shell.Chat.Last();
            pending.StopCommand!.Execute(null);
            source.ExtraRows.Add(new CardItem("Seminar", "Fri 25 Dec 14:00–16:00") { Ref = "p1" });
            source.AskGate.SetCanceled();
            PumpUntil(() => !pending.IsPending);
            Check(pending.Text == Localizer.Get("Assistant.Stopped.Waiting") && pending.InboxLink, $"'{pending.Text}', a way there: {pending.InboxLink}");
        });

        Test("answer_to_a_picture_can_be_stopped_after_the_reading", (_, _) =>
        {
            var source = new RecordingSource { PictureGate = new TaskCompletionSource<AssistantReply?>() };
            var (shell, window) = OpenChat(source);
            try
            {
                shell.AttachImage(MadeUpPicture());
                shell.InputText = "what is this about";
                shell.SubmitInputCommand.Execute(null);
                PumpUntil(() => source.PictureProgress is not null);
                var pending = shell.Chat.Last();
                Check(pending.CanCancelImage && pending.StopCommand is null, "while it is read, 取消识别 is the button");
                source.PictureProgress!.Report(new ImageAskProgress(ImageAskStage.Read, "Seminar on Friday", false));
                PumpUntil(() => !pending.CanCancelImage);
                shell.TickWaiting(pending.AskedAt.AddSeconds(3));
                SettleWindow();
                Check(pending.CanStop && Shown<Button>(window, "AnswerStop").Count == 1 && Shown<Button>(window, "ImageCancel").Count == 0, "read, and there is no way to stop the answer");
                pending.StopCommand!.Execute(null);
                Check(source.PictureStop.IsCancellationRequested, "the source was not told to stop");
                source.PictureGate.SetCanceled();
                PumpUntil(() => !pending.IsPending);
                Check(pending.Text == Localizer.Get("Assistant.Stopped") && !shell.IsReadingImage, $"'{pending.Text}', still reading {shell.IsReadingImage}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("confirming_says_what_was_written_and_leads_there", (_, _) =>
        {
            foreach (var (lang, width, height, open) in new[] { ("zh", 1280, 720, true), ("en", 1280, 720, false), ("zh", 884, 510, false), ("en", 1024, 768, true) })
            {
                Localizer.SetLanguage(lang == "zh" ? Localizer.Chinese : Localizer.English);
                var source = new RecordingSource();
                var day = DateTime.Today.AddDays(2);
                var shell = new ShellViewModel(source) { AssistantOpen = open };
                shell.ApplyLanguage(lang == "zh" ? Localizer.Chinese : Localizer.English);
                shell.Navigate(NavPage.Inbox);
                var window = new ShellWindow(shell) { Width = width, Height = height };
                window.Show();
                Pump();
                var where = $"{width}x{height} {lang}, panel {open}";
                try
                {
                    shell.ConfirmIncomingCommand.Execute(shell.Inbox[0]);
                    PumpUntil(() => shell.HasToastLink || !shell.HasToast);
                    SettleWindow();
                    SaveShot(window, $"written_{width}_{lang}");
                    var said = string.Format(Localizer.Get("Confirm.Done.Both"), $"{WhenText.Date(day)} 15:00–17:00", "Incoming item");
                    Check(shell.Toast == said, $"{where}: it says '{shell.Toast}', not '{said}'");
                    var link = Shown<Button>(window, "InboxNoticeLink").Single();
                    Check(new Rect(window.Bounds.Size).Contains(Rect(link, window)), $"{where}: the link {Rect(link, window)} is outside the window");
                    Check(Shown<Button>(window, "NoticeBarLink").Count == 0, $"{where}: the bar says it too");
                    Check(Shown<Button>(window, "PanelNoticeLink").Count == (open && width < 1280 ? 1 : 0), $"{where}: the panel says it {Shown<Button>(window, "PanelNoticeLink").Count} times");
                    link.Command!.Execute(null);
                    Pump();
                    Check(shell.CurrentPage == NavPage.Calendar && shell.Calendar.SelectedDate == day && !shell.HasToast && !shell.HasToastLink,
                        $"{where}: the link opened {shell.CurrentPage}, {shell.Calendar.SelectedDate:d}, the notice '{shell.Toast}'");

                    // the next notice has no link left over from this one
                    shell.Notify("made-up notice");
                    Check(!shell.HasToastLink, $"{where}: a notice of something else kept the link");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        Test("confirming_a_task_a_portal_item_or_another_change_says_the_right_place", (_, _) =>
        {
            string After(PendingDraft? draft, PortalCardInfo? portal = null)
            {
                var source = new RecordingSource { Draft = draft };
                if (portal is not null) source.PortalRows.Add(new CardItem("DEF204 Quiz", string.Empty) { Ref = "portal-1", Heading = "DEF204 Quiz", Portal = portal });
                var shell = new ShellViewModel(source);
                shell.Navigate(NavPage.Inbox);
                Pump();
                shell.ConfirmIncomingCommand.Execute(portal is null ? shell.Inbox[0] : shell.Inbox.First(e => e.Head.Portal == portal));
                PumpUntil(() => shell.Toast != Localizer.Get("Confirm.Working"));
                Pump();
                return shell.Toast + "|" + shell.ToastLinkText;
            }

            var due = DateTime.Today.AddDays(3);
            var tasks = Localizer.Get("Reminder.OpenTasks");
            var calendar = Localizer.Get("Chat.Card.GoCalendar");
            var got = After(new("Report", null, "", "", "", due, HasEvent: false, HasTask: true));
            Check(got == string.Format(Localizer.Get("Confirm.Done.Task"), "Report") + "|" + tasks, $"a task: {got}");
            got = After(new("Fair", due, "", "", "", null, HasEvent: true, HasTask: false));
            Check(got == string.Format(Localizer.Get("Confirm.Done.Calendar"), WhenText.Date(due), "Fair") + "|" + calendar, $"an all-day entry: {got}");
            got = After(null);
            Check(got == string.Format(Localizer.Get("Confirm.Done.Other"), "Incoming item") + "|", $"a change with no form: {got}");

            PortalCardInfo Portal(PortalCardKind kind, string? time, string? end) =>
                new(kind, "DEF204 Quiz", "DEF204", null, due, time, end, null, null, PortalSubmission.Unknown, "r1", DateTime.Now);
            got = After(null, Portal(PortalCardKind.NewDeadline, "23:59", null));
            Check(got == string.Format(Localizer.Get("Confirm.Done.Task"), "DEF204 Quiz") + "|" + tasks, $"a deadline of the portal: {got}");
            got = After(null, Portal(PortalCardKind.NewEvent, "10:00", "11:00"));
            Check(got == string.Format(Localizer.Get("Confirm.Done.Calendar"), WhenText.Date(due) + " 10:00–11:00", "DEF204 Quiz") + "|" + calendar, $"an event of the portal: {got}");
            got = After(null, Portal(PortalCardKind.Gone, "23:59", null));
            Check(got == string.Format(Localizer.Get("Confirm.Done.Archived"), "DEF204 Quiz") + "|", $"gone from the portal: {got}");
        });

        Test("ignoring_does_not_show_what_confirming_would_write", (_, _) =>
        {
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(language);
                var source = new RecordingSource();
                foreach (var id in new[] { "c1", "c2" })
                    source.ExtraRows.Add(new CardItem($"Create event: Class meeting {id} on 26 Dec 19:00–20:00", string.Empty, "From the chat") { Ref = id, Heading = $"Class meeting {id}", EventTime = "26 Dec 19:00–20:00" });
                var shell = new ShellViewModel(source);
                shell.ApplyLanguage(language);
                shell.Navigate(NavPage.Inbox);
                var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                window.Show();
                Pump();
                try
                {
                    var entry = shell.Inbox.First(e => e.Head.Ref == "c1");
                    Check(entry.HasWrites, "the made-up item writes nothing: this tests nothing");
                    shell.IgnoreIncomingCommand.Execute(entry);
                    SettleWindow();
                    SaveShot(window, $"ignore_{language[..2]}");
                    Check(shell.Dialog.Kind == DialogKind.IgnoreConfirm && shell.Dialog.Entry!.Title == entry.Title, "the dialog does not show the item");
                    Check(Shown<Control>(window, "DialogWrites").Count == 0, "it still says what confirming would write");
                    foreach (var line in entry.Details)
                        Check(!Find<Control>(window, "DialogCard").GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == line), $"the dialog shows '{line}'");
                    Check(shell.Dialog is { ShowBody: true } && shell.Dialog.Body == Localizer.Get("Dialog.IgnoreBody"), $"the dialog says '{shell.Dialog.Body}'");
                    var before = shell.Inbox.Count;
                    shell.Dialog.Buttons.First(b => b.Danger).Command.Execute(null);
                    Pump();
                    Check(shell.Inbox.Count == before - 1 && shell.Toast == string.Format(Localizer.Get("Confirm.Done.Ignored"), entry.Title), $"after ignoring: '{shell.Toast}'");
                    // opened to decide, the same kind of item still shows it
                    var next = shell.Inbox.First(e => e.Head.Ref == "c2");
                    next.Command!.Execute(next.Head);
                    Pump();
                    Check(shell.Dialog.Entry!.HasWrites, "the decision dialog no longer says what would be written");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                Test($"to_confirm_empty_says_what_comes_here_and_has_one_next_step_{width}x{height}_{language[..2]}", (_, _) =>
                {
                    Localizer.SetLanguage(language);
                    var source = new RecordingSource();
                    var shell = new ShellViewModel(source);
                    shell.ApplyLanguage(language);
                    shell.Navigate(NavPage.Inbox);
                    var window = new ShellWindow(shell) { Width = width, Height = height };
                    window.Show();
                    try
                    {
                        Pump();
                        Check(Shown<Control>(window, "InboxEmpty").Count == 0, "the empty card shows although something waits");
                        shell.ConfirmIncomingCommand.Execute(shell.Inbox[0]);
                        PumpUntil(() => shell.Inbox.Count == 0);
                        SettleWindow();
                        SaveShot(window, $"empty_{width}_{language[..2]}");
                        var card = Shown<Control>(window, "InboxEmpty").Single();
                        Check(card.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Localizer.Get("Inbox.Empty.What")), "it does not say what will be here");
                        var steps = card.GetVisualDescendants().OfType<Button>().ToList();
                        Check(steps.Count == 1 && Rect(card, window).Contains(Rect(steps[0], window)), $"{steps.Count} next steps");
                        steps[0].Command!.Execute(null);
                        PumpUntil(() => shell.AssistantOpen && Find<TextBox>(window, "PanelInputBox").IsFocused);
                        Check(Find<TextBox>(window, "PanelInputBox").IsFocused, "the assistant's box does not have the cursor");
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                });

        Test("chat_stays_at_the_newest_when_an_older_answer_changes", (_, _) =>
        {
            var source = new RecordingSource();
            var (shell, window) = OpenChat(source);
            try
            {
                source.NextReply = new AssistantReply(string.Join("\n", Enumerable.Range(1, 30).Select(i => $"Line {i} of an answer that is taller than the panel.")), []) { Choices = ["The first", "The second"] };
                AskAndWait(shell, "read this notice");
                SettleWindow();
                var older = shell.Chat.Last();
                var scroll = Find<ScrollViewer>(window, "ChatScroll");
                Check(scroll.Extent.Height > scroll.Viewport.Height + 100, "the answer fits: this tests nothing");
                source.NextReply = new AssistantReply("Waiting under To confirm.", []);
                older.Choices[0].Command.Execute(null);
                PumpUntil(() => shell.Chat.Count == 4 && !shell.Chat.Last().IsPending);
                SettleWindow();
                Check(!older.HasChoices, "the older answer kept its buttons: nothing in it changed");
                Check(scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 1, $"the panel is at {scroll.Offset.Y}, its end at {scroll.Extent.Height - scroll.Viewport.Height}");
                older.Note = "changed later";
                SettleWindow();
                Check(scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 40, $"a change in an older answer moved the panel to {scroll.Offset.Y}");
                // the newest one is followed as before, a long one from its first line
                source.NextReply = new AssistantReply(string.Join("\n", Enumerable.Range(1, 30).Select(i => $"Long line {i}.")), []);
                AskAndWait(shell, "tell me more");
                SettleWindow();
                var top = Find<ItemsControl>(window, "ChatList").ContainerFromItem(shell.Chat.Last())!.TranslatePoint(default, scroll)!.Value.Y;
                Check(top is > -2 and < 60, $"a long answer is shown from {top}, not from its first line");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("month_cell_counts_what_waits_among_the_ones_not_drawn", (_, _) =>
        {
            var source = new RecordingSource();
            var day = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 15);
            source.Items.Add(new CalendarItemView("entry:1", CalendarItemView.Entry, day, TimeSpan.FromHours(15), TimeSpan.FromHours(16), "ABC123 quiz"));
            source.Items.Add(new CalendarItemView("entry:2", CalendarItemView.Entry, day, TimeSpan.FromHours(16), TimeSpan.FromHours(17), "Tutorial"));
            CalendarDay Cell() { var shell = new ShellViewModel(source); shell.Calendar.ShowDay(day, string.Empty); return shell.Calendar.Weeks.SelectMany(w => w.Days).Single(d => d.Date == day); }
            Check(!Cell().HasMore, "two of two shown, and it says there are more");
            source.Items.Add(new CalendarItemView("waiting:p9", CalendarItemView.Entry, day, TimeSpan.FromHours(19), TimeSpan.FromHours(20), "Class meeting", Waiting: true, ProposalId: "p9"));
            var cell = Cell();
            Check(cell.Chips.Count == 2 && cell.HasMore && cell.MoreText == "+1", $"{cell.Chips.Count} shown, more {cell.HasMore} {cell.MoreText}");
            Check(cell.EntryCount == 2, $"the count of what is in the calendar is {cell.EntryCount}");
        });

        foreach (var (width, height) in new[] { (1280, 720), (1024, 768), (884, 510) })
            Test($"today_ask_pill_never_lies_over_a_card_{width}x{height}", (vm, w) =>
            {
                foreach (var scenario in new[] { "home-zh", "reminder-zh" })
                {
                    ShellScenarios.Apply(vm, scenario);
                    vm.AssistantOpen = false;
                    SettleWindow();
                    var pill = Rect(Find<Control>(w, "AskPill"), w);
                    var scroll = Find<ScrollViewer>(w, "TodayScroll");
                    for (var y = 0.0; ; y += 60)
                    {
                        scroll.Offset = new Vector(0, y);
                        SettleWindow();
                        var area = Rect(scroll, w);
                        Check(area.Bottom <= pill.Top + 0.5, $"{scenario}: the page scrolls down to {area.Bottom}, under the pill at {pill.Top}");
                        foreach (var b in Find<Control>(w, "PendingCard").GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible))
                            Check(!Rect(b, w).Intersect(area).Intersects(pill), $"{scenario}, scrolled {y}: a button is under the pill");
                        if (y >= scroll.Extent.Height - scroll.Viewport.Height) break;
                    }

                    var last = Find<Control>(w, "PendingCard").GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).MaxBy(b => Rect(b, w).Bottom)!;
                    Check(Rect(last, w).Bottom <= Rect(scroll, w).Bottom + 0.5, $"{scenario}: at the end of the page the last button {Rect(last, w)} is still cut");
                    if (scenario == "home-zh") SaveShot(w, $"today_{width}");
                }
            }, width, height);

        foreach (var (width, height) in new[] { (1280, 720), (1024, 768), (884, 510) })
            Test($"today_the_pin_and_the_search_box_never_lie_over_what_is_scrolled_up_{width}x{height}", (vm, w) =>
            {
                foreach (var open in new[] { false, true })
                {
                    ShellScenarios.Apply(vm, "reminder-zh");
                    vm.AssistantOpen = open;
                    SettleWindow();
                    var scroll = Find<ScrollViewer>(w, "TodayScroll");
                    var over = new[] { Find<StackPanel>(w, "SearchLayer"), (Control)Find<Button>(w, "ReminderFolded") };
                    var most = scroll.Extent.Height - scroll.Viewport.Height;
                    Check(most > 40 || height > 510, $"nothing to scroll at {width}x{height}: {most}");
                    for (var y = 0.0; ; y += 40)
                    {
                        scroll.Offset = new Vector(0, y);
                        SettleWindow();
                        foreach (var top in over.SelectMany(o => o.GetVisualDescendants().Prepend(o)).OfType<Control>().Where(c => c is Button or TextBox && c.IsEffectivelyVisible))
                            foreach (var c in scroll.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBlock && c.IsEffectivelyVisible && c.Bounds.Width > 1))
                                Check(!(c is TextBlock t ? Ink(t, w) : Rect(c, w)).Intersect(Rect(scroll, w)).Deflate(1).Intersects(Rect(top, w)), $"panel {open}, scrolled {y}: {top.Name} {Rect(top, w)} lies over {c.Name ?? (c as TextBlock)?.Text} {Rect(c, w)}");
                        if (y == 80) SaveShot(w, $"today_scrolled_{width}_{(open ? "open" : "closed")}");
                        if (y >= most) break;
                    }

                    vm.FocusSearchCommand.Execute(null);
                    SettleWindow();
                    if (!open) Check(scroll.Offset.Y == 0 && Rect(Find<TextBox>(w, "SearchBox"), w).Y >= 0, $"Ctrl+F leaves the box scrolled away at {scroll.Offset.Y}");
                    vm.Search.PanelOpen = false;
                    vm.Navigate(NavPage.Calendar);
                    SettleWindow();
                    Check(Rect(over[0], w).Y >= 0, "on the next page the box is not back");
                    vm.Navigate(NavPage.Today);
                }
            }, width, height);

        Test("reminders_folded_button_is_not_drawn_at_the_last_pages_place", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "reminder-zh");
            vm.ImportantFoldIn10 = true; // these are about cards that fold by themselves; the ones that wait are in Program.ReminderStay.cs
            vm.Navigate(NavPage.Today);
            vm.AssistantOpen = true;
            SettleWindow();
            var pill = Find<Button>(w, "ReminderFolded");
            foreach (var page in new[] { NavPage.Inbox, NavPage.Calendar, NavPage.Tasks, NavPage.Inbox })
            {
                vm.Navigate(page);
                if (pill.IsVisible) Check(pill.Opacity == 0, $"{page}: the button is drawn where the last page had it");
                SettleWindow();
                Check(pill.IsEffectivelyVisible && pill.Opacity == 1, $"{page}: the button did not come back (visible {pill.IsEffectivelyVisible}, {pill.Opacity})");
            }

            vm.AssistantOpen = false;
            SettleWindow();
            Check(!pill.IsVisible || pill.Opacity == 1, "closing the panel left the button undrawn");

            // a window that is not laid out any more (closed, minimised): a page change must not keep the program busy for good.
            // A job of the test's own goes round with the others; when something is still waiting after 300 rounds, it never ends.
            vm.AssistantOpen = true;
            SettleWindow();
            w.Hide();
            Pump();
            vm.Navigate(NavPage.Calendar);
            w.GetVisualDescendants().OfType<ShellView>().First().InvalidateMeasure();
            var rounds = 0;
            void Round()
            {
                if (!Dispatcher.UIThread.HasJobsWithPriority(DispatcherPriority.Render)) return;
                if (++rounds > 300) throw new InvalidOperationException("a page change in a hidden window keeps the program busy for good");
                Dispatcher.UIThread.Post(Round, DispatcherPriority.Render);
            }

            Dispatcher.UIThread.Post(Round, DispatcherPriority.Render);
            Pump();
        });

        Test("picture_wait_line_changes_after_half_a_minute_and_after_the_first", (_, _) =>
        {
            var source = new RecordingSource { PictureGate = new TaskCompletionSource<AssistantReply?>() };
            var shell = new ShellViewModel(source);
            Check(shell.ImageWaitNote(3).Length == 0 && shell.ImageWaitNote(12).Trim() == Localizer.Get("Assistant.Image.FirstLoad")
                  && shell.ImageWaitNote(73).Trim() == Localizer.Get("Assistant.Image.StillReading"), "the first picture");
            shell.AttachImage(MadeUpPicture());
            shell.InputText = "what is this about";
            shell.SubmitInputCommand.Execute(null);
            PumpUntil(() => source.PictureProgress is not null);
            source.PictureProgress!.Report(new ImageAskProgress(ImageAskStage.Read, "Seminar on Friday", false));
            PumpUntil(() => shell.ImageWaitNote(12).Length == 0);
            Check(shell.ImageWaitNote(12).Length == 0 && shell.ImageWaitNote(73).Trim() == Localizer.Get("Assistant.Image.StillReading"), "the second picture still says it is the first");
            source.PictureGate!.SetCanceled();
            PumpUntil(() => !shell.IsReadingImage);
        });

        Test("date_boxes_read_the_programs_own_way_of_writing_a_date", (vm, w) =>
        {
            var today = new DateTime(2026, 12, 23);
            foreach (var (words, day) in new (string, DateTime?)[]
                     {
                         ("12月25日", new(2026, 12, 25)), ("12月25日 周五", new(2026, 12, 25)), ("１２月２５号", new(2026, 12, 25)), ("1月5日", new(2027, 1, 5)), ("12月20日", new(2026, 12, 20)),
                         ("2027年3月1日", new(2027, 3, 1)), ("25 Dec", new(2026, 12, 25)), ("Fri 25 Dec", new(2026, 12, 25)), ("Dec 25, 2026", new(2026, 12, 25)), ("5 January", new(2027, 1, 5)),
                         ("12月25日 周一", null), ("Mon 25 Dec", null), ("2月30日", null), ("25", null), ("", null), ("12月", null),
                         // 12-24: what a student types in a hurry
                         ("28/12", new(2026, 12, 28)), ("12/28", new(2026, 12, 28)), ("12-28", new(2026, 12, 28)), ("28.12.2026", new(2026, 12, 28)), ("12/12", new(2026, 12, 12)),
                         ("15/1", new(2027, 1, 15)), ("15/1/27", new(2027, 1, 15)), ("2027/1/5", new(2027, 1, 5)), ("２８／１２", new(2026, 12, 28)), ("28/12 周一", new(2026, 12, 28)),
                         ("28号", new(2026, 12, 28)), ("23日", new(2026, 12, 23)), ("5号", new(2027, 1, 5)), ("28th", new(2026, 12, 28)),
                         ("今天", new(2026, 12, 23)), ("明天", new(2026, 12, 24)), ("后天", new(2026, 12, 25)), ("Tomorrow", new(2026, 12, 24)),
                         ("5/6", null), ("28/15", null), ("30/2", null), ("28/12 周五", null), ("0号", null), ("32号", null), ("1/2/3/4", null), ("下周", null),
                     })
                Check(DateWords.Read(words, today) == day, $"'{words}' is read as {DateWords.Read(words, today):d}");

            vm.Navigate(NavPage.Tasks);
            Pump();
            var box = Find<CalendarDatePicker>(w, "NewTaskDue");
            var text = box.GetVisualDescendants().OfType<TextBox>().First();
            var due = DateTime.Today.AddDays(9);
            foreach (var typed in new[] { due.ToString("M月d日"), due.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture), $"{due.Year}/{due.Month}/{due.Day}" })
            {
                box.SelectedDate = null;
                text.Focus();
                text.Text = typed;
                Find<TextBox>(w, "NewTaskBox").Focus();
                Pump();
                Check(box.SelectedDate == due, $"'{typed}' in the box gives {box.SelectedDate:d}");
            }

            // the edit form of an item under To confirm has the same box
            var shell = new ShellViewModel(new RecordingSource());
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var item = shell.Cards[1].Items[0];
                item.Command!.Execute(item);
                Pump();
                shell.Dialog.Buttons.First(b => b.Text == Localizer.Get("Dialog.Revise")).Command.Execute(null);
                Pump();
                var revise = Find<CalendarDatePicker>(window, "ReviseDate");
                var input = revise.GetVisualDescendants().OfType<TextBox>().First();
                input.Focus();
                input.Text = due.ToString("M月d日");
                Find<TextBox>(window, "ReviseTitle").Focus();
                Pump();
                Check(revise.SelectedDate == due, $"a date typed in the edit form gives {revise.SelectedDate:d}, '{shell.Dialog.Form?.Error}'");
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Layout, the work posted after it, and a drawn frame.</summary>
    private static void SettleWindow()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < 0.3)
        {
            Pump();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(20);
        }

        Pump();
    }

    /// <summary>With CC_TEST_SHOTS set to a folder, the window as it is now goes there as a PNG (to look at; nothing is compared).</summary>
    private static void SaveShot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("CC_TEST_SHOTS") is { Length: > 0 } dir)
            Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)?.Save(System.IO.Path.Combine(dir, name + ".png"));
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>The entry form's save (a move to another day too); the day's items keep what the test put in.</summary>
    public string? UpdateCalendarEntry(string id, DateTime date, string start, string end, string title, string? link = null, string? place = null, string? category = null)
    {
        var at = Entries.FindIndex(e => e.Id == id);
        if (at < 0) return "gone";
        Entries[at] = Entries[at] with { Date = date.Date, Start = start, End = end, Title = title };
        return null;
    }

    /// <summary>Holds the answer to a picture until set; without it this source takes no pictures, as before.</summary>
    public TaskCompletionSource<AssistantReply?>? PictureGate { get; set; }

    public IProgress<ImageAskProgress>? PictureProgress { get; private set; }

    public CancellationToken PictureStop { get; private set; }

    public Task<ImageInputInfo> ImageInputStatusAsync() =>
        Task.FromResult(PictureGate is null ? ImageInputInfo.Unsupported : new ImageInputInfo(ImageInputState.Ready, "qwen2.5vl:3b"));

    public Task<AssistantReply?> AskWithImageAsync(string instruction, byte[] png, IProgress<ImageAskProgress>? progress = null, CancellationToken ct = default, string? pictureName = null, bool pasted = false)
    {
        PictureProgress = progress;
        PictureStop = ct;
        return PictureGate?.Task ?? Task.FromResult<AssistantReply?>(null);
    }
}
