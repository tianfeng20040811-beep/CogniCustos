using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// User, 12-24, and design 62: the next seven days on the Today page. The box holds the time and the name, the hover says everything, a press opens the entry to
/// change, delete or finish it; free days are narrow. The numbers in the names are those of the design's section 5.
/// </summary>
internal static partial class Program
{
    private static CalendarItemView StripItem(string id, DateTime day, double? start, double? end, string title, string? category = null, bool due = false,
        string? paired = null) =>
        new((due ? "deadline:" : "entry:") + id, due ? CalendarItemView.Deadline : CalendarItemView.Entry, day,
            start is { } s ? TimeSpan.FromHours(s) : null, end is { } e ? TimeSpan.FromHours(e) : null, title, PairedRef: paired, Category: category);

    private static List<Button> StripButtons(Visual root, string kind) =>
        [.. root.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains(kind) && b.IsEffectivelyVisible)];

    private static Button StripButton(Visual root, string title) =>
        StripButtons(root, "stripEntry").FirstOrDefault(b => b.DataContext is StripEntry e && e.Title == title) ?? throw new InvalidOperationException($"'{title}' is not on the seven days");

    private static void Wait(double seconds)
    {
        var until = Environment.TickCount64 + (long)(seconds * 1000);
        while (Environment.TickCount64 < until)
        {
            Thread.Sleep(20);
            Pump();
        }
    }

    private static void StripEditTests()
    {
        Test("strip_2_the_busy_days_share_the_width_and_the_free_ones_are_narrow", (_, _) =>
        {
            static string Said(double width, params bool[] busy) => string.Join(" ", StripWidths.Of(width, busy).Select(w => w.ToString("0.##", CultureInfo.InvariantCulture)));
            bool[] none = [false, false, false, false, false, false, false], all = [true, true, true, true, true, true, true];
            Check(Said(980, none) == "140 140 140 140 140 140 140" && Said(980, all) == "140 140 140 140 140 140 140", Said(980, none) + " | " + Said(980, all));
            Check(Said(980, false, true, false, false, false, false, false) == "126 224 126 126 126 126 126", Said(980, false, true, false, false, false, false, false));
            Check(Said(980, true, true, false, false, false, true, true) == "185 185 80 80 80 185 185", Said(980, true, true, false, false, false, true, true));
            Check(Said(1820, true, false, false, true, false, false, false) == "260 260 260 260 260 260 260", Said(1820, true, false, false, true, false, false, false));
            foreach (var width in new[] { 714.0, 738.4, 980.7, 1300, 1804.3 })
                for (var mask = 0; mask < 128; mask++)
                {
                    var busy = Enumerable.Range(0, 7).Select(i => (mask >> i & 1) == 1).ToList();
                    var got = StripWidths.Of(width, busy);
                    Check(Math.Abs(got.Sum() - width) < 0.01 && got.All(w => w >= 79.9), $"{width} {mask}: {string.Join(" ", got)}");
                    Check(busy.Zip(got).Where(p => p.First).All(p => p.Second >= 101.9), $"{width} {mask}: a day with entries is narrower than 102: {string.Join(" ", got)}");
                }
        });

        Test("strip_3_an_exam_and_a_deadline_come_first_and_the_rest_is_behind_a_line", (_, _) =>
        {
            var day = DateTime.Today.AddDays(2);
            List<CalendarItemView> items =
            [
                StripItem("1", day, 8, 9, "Lecture one", "class"), StripItem("2", day, 10, 11, "Lecture two", "class"), StripItem("3", day, 14, 15, "ABC123 Test", "exam"),
                StripItem("4", day, 23.9833, null, "Report", due: true), StripItem("5", day, 16, 17, "Review A", "study"), StripItem("6", day, 18, 19, "Review B", "study"),
            ];
            var shown = new StripDay(day, "Fri", CalendarItemView.Ordered(items), new RelayCommandStub().Command, DateTime.Now);
            Check(shown.Entries.Select(e => e.Title).SequenceEqual(["ABC123 Test", "Report"]), string.Join(", ", shown.Entries.Select(e => e.Title)));
            Check(shown.Entries[0].Time == "14:00 · " + Localizer.Get("Calendar.Category.Exam"), shown.Entries[0].Time);
            Check(shown.MoreText == string.Format(Localizer.Get("Today.Strip.More"), 4) && shown.MoreTip!.Split(Environment.NewLine) is { Length: 4 } rest
                  && rest[0].Contains("Lecture one") && rest[1].Contains("Lecture two") && rest[2].Contains("Review A") && rest[3].Contains("Review B"), shown.MoreText + " / " + shown.MoreTip);
            Check(shown.MoreName.Contains("Lecture one", StringComparison.Ordinal), "a screen reader is not told what is behind the line");

            // more than six behind it: six lines, and how many more
            var many = Enumerable.Range(0, 11).Select(i => StripItem("m" + i, day, 8 + i, 8.5 + i, "Item " + i)).ToList();
            var crowded = new StripDay(day, "Fri", many, new RelayCommandStub().Command, DateTime.Now);
            Check(crowded.MoreTip!.Split(Environment.NewLine) is { Length: 7 } lines && lines[6] == string.Format(Localizer.Get("Clash.More"), 3), crowded.MoreTip ?? "");

            // a whole day stands first, a deadline without an hour last
            var mixed = new StripDay(day, "Fri", [StripItem("a", day, null, null, "Essay", due: true), StripItem("b", day, 9, 10, "Lab")], new RelayCommandStub().Command, DateTime.Now);
            Check(mixed.Entries.Select(e => e.Title).SequenceEqual(["Lab", "Essay"]) && mixed.Entries[1].Time == Localizer.Get("When.Due"), string.Join(", ", mixed.Entries.Select(e => e.Time + " " + e.Title)));
        });

        Test("strip_4_what_is_over_gives_up_its_place_and_is_pale_where_there_is_room", (_, _) =>
        {
            var today = DateTime.Today;
            List<CalendarItemView> items = [StripItem("1", today, 9, 10, "Morning"), StripItem("2", today, 14, 16, "Afternoon"), StripItem("3", today, 19, 20, "Evening")];
            StripDay At(double hour, List<CalendarItemView>? of = null) => new(today, "Thu", of ?? items, new RelayCommandStub().Command, today.AddHours(hour));
            Check(At(8).Entries.Select(e => e.Title).SequenceEqual(["Morning", "Afternoon"]), "before nine: " + string.Join(", ", At(8).Entries.Select(e => e.Title)));
            Check(At(15) is var three && three.Entries.Select(e => e.Title).SequenceEqual(["Afternoon", "Evening"]) && three.Entries.All(e => !e.IsOver), "at three the place of the morning was not given on");
            var night = At(21);
            Check(night.Entries.Select(e => e.Title).SequenceEqual(["Afternoon", "Evening"]) && night.Entries.All(e => e.IsOver) && night.IsBusy, "at nine in the evening: " + string.Join(", ", night.Entries.Select(e => e.Title)));
            Check(At(11, [items[0]]).Entries.Single().IsOver, "one that is over and has room is not shown, or not pale");
            // a deadline and a whole day are not over
            var rest = At(23.5, [StripItem("4", today, 9, null, "Hand in", due: true), StripItem("5", today, null, null, "Holiday")]);
            Check(rest.Entries.Count == 2 && rest.Entries.All(e => !e.IsOver), "a deadline or a whole day counts as over");

            // the open program: the window left open sees its entry end
            var source = new RecordingSource();
            var now = today.AddHours(9.5);
            source.Items.AddRange(items);
            var shell = new ShellViewModel(source, () => now);
            Check(shell.Strip[0].Entries[0].Title == "Morning", "the strip starts with " + shell.Strip[0].Entries[0].Title);
            now = today.AddHours(10).AddMinutes(1);
            shell.TickStrip(now);
            Check(shell.Strip[0].Entries.Select(e => e.Title).SequenceEqual(["Afternoon", "Evening"]), "the entry that ended kept its place");
        });

        Test("strip_5_the_word_for_an_overlap_goes_by_what_is_drawn", (_, _) =>
        {
            var day = DateTime.Today.AddDays(2);
            var hit = new ClashInfo("Other", "08:00–09:00", false);
            List<CalendarItemView> items =
            [
                StripItem("1", day, 8, 9, "One") with { Clashes = [hit] }, StripItem("2", day, 8, 9, "Two") with { Clashes = [hit] },
                StripItem("3", day, 14, 15, "Exam A", "exam"), StripItem("4", day, 16, 17, "Exam B", "exam"),
            ];
            var word = Localizer.Get("Day.Mark.Clash");
            var hidden = new StripDay(day, "Fri", items, new RelayCommandStub().Command, DateTime.Now, items);
            Check(hidden.Mark == word && hidden.Entries.All(e => !e.IsClash), $"neither of the two is drawn, and the day says '{hidden.Mark}'");
            var drawn = new StripDay(day, "Fri", items.Take(3).ToList(), new RelayCommandStub().Command, DateTime.Now, items.Take(3).ToList());
            Check(drawn.Mark != word && drawn.Entries.Any(e => e.IsClash), $"one of them is drawn, and the day says '{drawn.Mark}'");
        });

        // user, 12-24: a day without entries says so; what waits for a yes on it is not called nothing
        Test("strip_a_free_day_says_that_nothing_is_on_or_what_waits", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var day = DateTime.Today.AddDays(2);
            StripDay Day(params CalendarItemView[] items) => new(day, "Fri", items.Where(i => !i.Waiting).ToList(), new RelayCommandStub().Command, DateTime.Now, items);
            var waits = StripItem("w", day, 9, 10, "Mid-term") with { Waiting = true };
            Check(Day().FreeText == "没有安排" && Day(waits).FreeText == "待确认 1 条" && Day(StripItem("a", day, 9, 10, "Lab"), waits).FreeText is null, $"{Day().FreeText} | {Day(waits).FreeText}");
            var (zh, en) = (StripEntry.Of(StripItem("a", day, 9, 10, "AKP202w 组织行为学测验"), false, null), StripEntry.Of(StripItem("b", day, 9, 10, "Organisational Behaviour Test 1"), false, null));
            Check(zh.TitleSize == 14 && en.TitleSize == 13, "a name in Latin letters is not laid out on its own");
        });

        foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            Test($"strip_1_the_week_fits_and_its_days_are_as_wide_as_the_rule_says_{language}", (vm, w) =>
            {
                vm.SetLanguageCommand.Execute(language);
                Pump();
                foreach (var open in new[] { true, false })
                {
                    vm.AssistantOpen = open;
                    Pump();
                    Pump();
                    var scroll = Find<ScrollViewer>(w, "WeekStripScroll");
                    var days = StripButtons(w, "dayColumn");
                    Check(days.Count == 7 && Math.Abs(days.Sum(d => d.Bounds.Width + 2) - scroll.Viewport.Width) < 1,
                        $"{open}: {days.Count} days, {days.Sum(d => d.Bounds.Width + 2):0.#} wide together in {scroll.Viewport.Width:0.#}");
                    var free = days.Where(d => ((StripDay)d.DataContext!).IsQuiet).ToList();
                    Check(free.Count > 0 && free.Count == vm.Strip.Count(d => !d.IsBusy) && free.All(d => d.Bounds.Width is >= 77.5 and <= 130), $"{open}: the free days: {string.Join(" ", free.Select(d => d.Bounds.Width))}");
                    Check(days.Except(free).All(d => d.Bounds.Width > free.Max(f => f.Bounds.Width)), $"{open}: a day with entries is not wider than a free one");
                    SaveShot(w, $"strip_{language}_{(open ? "assistant" : "alone")}");

                    // user, 12-24: every one of the seven days can be seen to be there: the weekday beside the number, and a word where the entries would be
                    var said = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "StripFree" && t.IsEffectivelyVisible).ToList();
                    Check(said.Count == free.Count && said.All(t => t.Text is { Length: > 0 } && Rect(t, scroll).Right <= scroll.Viewport.Width + 0.6), $"{open}: {said.Count} of {free.Count} free days say so");
                    foreach (var head in StripButtons(w, "stripHead"))
                    {
                        var (day, weekday) = ((StripDay)head.DataContext!, head.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList());
                        var (number, name) = (weekday.First(t => t.Text == day.DayNumber), weekday.First(t => t.Text == day.Weekday));
                        Check(Rect(name, head).Left >= Rect(number, head).Right && Math.Abs(Rect(name, head).Center.Y - Rect(number, head).Center.Y) < 4, $"{open}: '{day.Weekday}' does not stand beside {day.DayNumber}");
                    }

                    // the weekday fits its narrow day; the box shows the time in full, and the name as far as two lines go
                    foreach (var head in StripButtons(w, "stripHead"))
                        foreach (var text in head.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible))
                            Check(text.TextLayout.WidthIncludingTrailingWhitespace <= text.Bounds.Width + 0.6 && Rect(text, head).Left >= -0.6 && Rect(text, head).Right <= head.Bounds.Width + 0.6,
                                $"{open}: '{text.Text}' needs {text.TextLayout.WidthIncludingTrailingWhitespace:0.#} and has {text.Bounds.Width:0.#} in a head of {head.Bounds.Width:0.#}");
                    foreach (var time in w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("stripTime") && t.IsEffectivelyVisible))
                        Check(!time.TextLayout.TextLines.Any(l => l.HasCollapsed), $"{open}: the time '{time.Text}' is cut in {time.Bounds.Width:0}");
                }
            });

        Test("strip_the_hover_says_everything_an_entry_has", (_, _) =>
        {
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                var (shell, window, source) = ClashShell(language);
                try
                {
                    var day = DateTime.Today.AddDays(2);
                    Check(source.AddCalendarEntry(day, "15:00", "17:00", "Group work on the long report", "https://meet.example.com/a", "Library, room 204", "class") is null, "not added");
                    shell.RefreshTimeViews();
                    Pump();
                    var button = StripButton(window, "Group work on the long report");
                    var entry = (StripEntry)button.DataContext!;
                    Check(ToolTip.GetTip(button) is Control, $"{language}: the entry has no hover");
                    foreach (var word in new[]
                             {
                                 entry.Title, WhenText.Date(day), "15:00–17:00", string.Format(Localizer.Get("Calendar.Entry.Place"), "Library, room 204"),
                                 string.Format(Localizer.Get("Link.Card.Host"), "https://meet.example.com/a"), string.Format(Localizer.Get("Today.Strip.Tip.Type"), Localizer.Get("Calendar.Category.Class")),
                             })
                        Check(entry.FullTip.Contains(word, StringComparison.Ordinal), $"{language}: the hover leaves out '{word}': {entry.FullTip}");
                    Check(Avalonia.Automation.AutomationProperties.GetName(button) == entry.FullTip, "a screen reader hears less than the hover shows");

                    ToolTip.SetIsOpen(button, true);
                    Pump();
                    var tip = (Control)ToolTip.GetTip(button)!;
                    var lines = tip.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
                    Check(lines.Count == 5 && lines.All(l => !l.TextLayout.TextLines.Any(x => x.HasCollapsed)) && tip.Bounds.Width <= 345, $"{language}: {lines.Count} lines, {tip.Bounds.Width:0} wide: " + string.Join(" | ", lines.Select(l => l.Text)));
                    ToolTip.SetIsOpen(button, false);
                    Pump();
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        Test("strip_6_a_press_opens_the_entry_and_a_new_day_is_said_with_the_way_there", (_, _) =>
        {
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                var (shell, window, source) = ClashShell(language);
                try
                {
                    var day = DateTime.Today.AddDays(2);
                    Check(source.AddCalendarEntry(day, "15:00", "17:00", "Group work", "https://meet.example.com/a", "Room 204", "class") is null, "not added");
                    shell.RefreshTimeViews();
                    Pump();
                    ClickAt(window, StripButton(window, "Group work"));
                    Check(shell.Dialog is { IsOpen: true, Kind: DialogKind.EntryEdit } && !shell.IsCalendarPage, $"{language}: the press opened {shell.Dialog.Kind}");
                    Check(shell.Dialog.Title == Localizer.Get("Calendar.Form.Edit") && !shell.Dialog.ClosesOnBackdrop, "the form's name, or a press beside it closes it");
                    SaveShot(window, $"strip_form_{language}");

                    TextBox Box(string name) => Shown<TextBox>(window, name).Single();
                    Check(Box("ReviseTitle").Text == "Group work" && Box("ReviseStart").Text == "15:00" && Box("ReviseEnd").Text == "17:00" && Box("RevisePlace").Text == "Room 204"
                          && Box("ReviseLink").Text == "https://meet.example.com/a", $"{language}: not every box is filled");
                    var type = Shown<ComboBox>(window, "ReviseCategory").Single();
                    Check(Equals(type.SelectedItem, Localizer.Get("Calendar.Category.Class")), $"{language}: the type says '{type.SelectedItem}'");
                    Check(Shown<CalendarDatePicker>(window, "ReviseDate").Single().SelectedDate == day && Shown<CalendarDatePicker>(window, "ReviseDue").Count == 0, "the date box");

                    // saved with nothing changed: it closes, and says nothing
                    Press(StripSave(window), "Save");
                    Check(!shell.Dialog.IsOpen && !shell.HasToast, $"{language}: unchanged: open {shell.Dialog.IsOpen}, '{shell.Toast}'");

                    // a time that cannot be read, or the wrong way round, is said and nothing is stored
                    ClickAt(window, StripButton(window, "Group work"));
                    Box("ReviseEnd").Text = "14:00";
                    Press(StripSave(window), "Save");
                    Check(shell.Dialog.IsOpen && shell.Dialog.Form!.Error == Localizer.Get("Calendar.Error.Order"), $"{language}: '{shell.Dialog.Form?.Error}'");
                    Box("ReviseEnd").Text = "soon";
                    Press(StripSave(window), "Save");
                    Check(shell.Dialog.Form!.Error == Localizer.Get("Calendar.Error.Time") && source.CalendarEntries(day, day).Single().End == "17:00", $"{language}: '{shell.Dialog.Form.Error}'");

                    // the full-width colon is read, another day is said, and the link leads there
                    var next = DateTime.Today.AddDays(9);
                    Box("ReviseStart").Text = "20：30";
                    Box("ReviseEnd").Text = "21：30";
                    Box("RevisePlace").Text = "";
                    Shown<ComboBox>(window, "ReviseCategory").Single().SelectedIndex = 1;
                    Shown<CalendarDatePicker>(window, "ReviseDate").Single().SelectedDate = next;
                    Pump();
                    Press(StripSave(window), "Save");
                    var now = source.CalendarEntries(next, next).Single();
                    Check(!shell.Dialog.IsOpen && now is { Start: "20:30", End: "21:30", Title: "Group work", Category: "exam" } && string.IsNullOrEmpty(now.Place) && now.Link?.Url == "https://meet.example.com/a",
                        $"{language}: stored {now}");
                    Check(shell.Toast == string.Format(Localizer.Get("Calendar.Done.Moved"), WhenText.Block(next, "20:30", "21:30")) && shell.ToastLinkText == Localizer.Get("Chat.Card.GoCalendar"), $"{language}: '{shell.Toast}' [{shell.ToastLinkText}]");
                    Check(StripButtons(window, "stripEntry").All(b => ((StripEntry)b.DataContext!).Title != "Group work"), "it is still on the seven days");
                    shell.ToastLinkCommand.Execute(null);
                    Pump();
                    Check(shell.IsCalendarPage && shell.Calendar.SelectedDate == next, $"{language}: the link led to {shell.Calendar.SelectedDate:d}");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        Test("strip_7_delete_asks_once_and_goes_back_to_delete_by_itself", (_, _) =>
        {
            var (shell, window, source) = ClashShell(Localizer.Chinese);
            var time = ShellViewModel.StripArmedTime;
            try
            {
                var day = DateTime.Today.AddDays(2);
                Check(source.AddCalendarEntry(day, "15:00", "17:00", "小组作业") is null, "not added");
                shell.RefreshTimeViews();
                Pump();
                ClickAt(window, StripButton(window, "小组作业"));
                var delete = Shown<Button>(window, "StripDelete").Single();
                var card = Find<Border>(window, "DialogCard");
                var others = Shown<ItemsControl>(window, "DialogButtons").Single().GetVisualDescendants().OfType<Button>().ToList();
                Check(others.Count == 2 && Equals(others[0].Content, Localizer.Get("Tasks.Save")) && Equals(others[1].Content, Localizer.Get("Dialog.Cancel")), "the buttons on the right: " + string.Join(", ", others.Select(b => b.Content)));
                Check(Rect(delete, window).Left < Rect(card, window).Left + 40 && Rect(delete, window).Right < Rect(others[0], window).Left - 60 && Shown<Button>(window, "StripDone").Count == 0, "Delete is not on its own at the left");

                var before = Rect(delete, window);
                ClickAt(window, delete);
                var after = Rect(delete, window);
                Check(Equals(delete.Content, Localizer.Get("Tasks.DeleteConfirm")) && delete.Classes.Contains("danger") && source.CalendarEntries(day, day).Count == 1, "the first press");
                Check(Math.Abs(after.Left - before.Left) < 0.6 && after.Right > before.Right && after.Contains(before.Center), $"the button moved from under the pointer: {before} {after}");
                SaveShot(window, "strip_delete_armed");
                Find<TextBox>(window, "ReviseTitle").Focus();
                Pump();
                Check(Equals(delete.Content, Localizer.Get("Tasks.Delete")) && !delete.Classes.Contains("danger"), "the keyboard left it, and it still deletes at one press");

                ShellViewModel.StripArmedTime = TimeSpan.FromMilliseconds(120);
                ClickAt(window, delete);
                Check(shell.StripDeleteArmed, "not armed");
                using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1)))
                    Avalonia.Threading.Dispatcher.UIThread.MainLoop(limit.Token);   // timers run in the loop only, not in Pump
                Pump();

                Check(!shell.StripDeleteArmed && Equals(delete.Content, Localizer.Get("Tasks.Delete")), "it waits for ever");
                ShellViewModel.StripArmedTime = time;
                Wait(0.6);
                ClickAt(window, delete);
                Wait(0.6);
                ClickAt(window, delete);
                Check(source.CalendarEntries(day, day).Count == 0 && !shell.Dialog.IsOpen && shell.Toast == Localizer.Get("Calendar.Done.Delete"), $"left {source.CalendarEntries(day, day).Count}, '{shell.Toast}'");
            }
            finally
            {
                ShellViewModel.StripArmedTime = time;
                window.Close();
                Pump();
            }
        });

        Test("strip_7_a_task_of_the_same_name_is_asked_about_after_the_entry_is_deleted", (_, _) =>
        {
            foreach (var also in new[] { true, false })
            {
                var source = new RecordingSource();
                var now = DateTime.Today.AddHours(9);
                var day = DateTime.Today.AddDays(1);
                source.Entries.Add(new CalendarEntry("6", day, "14:00", "15:00", "Lab report"));
                source.Items.Add(StripItem("6", day, 14, 15, "Lab report", paired: "deadline:13"));
                source.TaskList.Add(new TaskEntry("13", "Lab report", day, false, "normal"));
                var shell = new ShellViewModel(source, () => now);
                shell.Strip[1].Entries.Single().OpenCommand!.Execute(null);
                Check(shell.Dialog.Kind == DialogKind.EntryEdit, $"opened {shell.Dialog.Kind} '{shell.Toast}'");
                shell.StripDeleteCommand.Execute(null);
                Check(source.Entries.Count == 1, "the first press deleted");
                shell.StripDeleteCommand.Execute(null);
                Check(source.Entries.Count == 0 && source.TaskList.Count == 1, "the second press did not delete the entry alone");
                Check(shell.Dialog is { IsOpen: true, Kind: DialogKind.EntryPairedTask, ClosesOnBackdrop: false } && shell.Dialog.Body == string.Format(Localizer.Get("Calendar.Paired.Ask"), "Lab report")
                      && !shell.ShowStripDelete, $"{shell.Dialog.Kind} '{shell.Dialog.Body}'");
                Check(shell.Dialog.Buttons[0] is { Danger: true, IsFilled: false }, "the button that deletes is the main one");
                shell.Dialog.Buttons[also ? 0 : 1].Command.Execute(null);
                Check(!shell.Dialog.IsOpen && source.TaskList.Count == (also ? 0 : 1), $"{also}: {source.TaskList.Count} task(s) left");
                if (also) Check(shell.Toast == Localizer.Get("Calendar.Paired.Deleted"), shell.Toast);
            }
        });

        Test("strip_8_a_deadline_opens_its_task_and_can_be_marked_as_done", (_, _) =>
        {
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                var (shell, window, source) = ClashShell(language);
                try
                {
                    var day = DateTime.Today.AddDays(2);
                    Check(source.AddTask("SDLC report", day.AddHours(18.5)) is null, "not added");
                    shell.RefreshTimeViews();
                    Pump();
                    string Id() => source.Tasks().Single(t => t.Title.StartsWith("SDLC", StringComparison.Ordinal)).Id;
                    ClickAt(window, StripButton(window, "SDLC report"));
                    Check(shell.Dialog.Title == Localizer.Get("Today.Strip.Edit.Task") && Shown<TextBox>(window, "ReviseStart").Count == 0 && Shown<ComboBox>(window, "ReviseCategory").Count == 0, "the task's form");
                    Check(Shown<TextBlock>(window, "ReviseDueClock").Single().Text == "18:30", "the hour of the deadline is not shown");
                    SaveShot(window, $"strip_task_{language}");
                    Shown<TextBox>(window, "ReviseTitle").Single().Text = "SDLC report, final";
                    Shown<CalendarDatePicker>(window, "ReviseDue").Single().SelectedDate = day.AddDays(1);
                    Pump();
                    Press(StripSave(window), "Save");
                    var task = source.Tasks().Single(t => t.Id == Id());
                    Check(task.Title == "SDLC report, final" && task.Due == day.AddDays(1).AddHours(18.5), $"stored {task}");
                    Check(StripButton(window, "SDLC report, final").DataContext is StripEntry { IsDeadline: true }, "not on its new day");
                    Check(shell.Toast == string.Format(Localizer.Get("Calendar.Done.Moved"), WhenText.Date(day.AddDays(1))) && shell.ToastLinkText == Localizer.Get("Chat.Card.GoCalendar"), $"{language}: '{shell.Toast}' [{shell.ToastLinkText}]");

                    ClickAt(window, StripButton(window, "SDLC report, final"));
                    var done = Shown<Button>(window, "StripDone").Single();
                    Check(Rect(done, window).Left > Rect(Shown<Button>(window, "StripDelete").Single(), window).Right && Equals(done.Content, Localizer.Get("Tasks.MarkDone")), "Mark as done is not beside Delete");
                    ClickAt(window, done);
                    Check(source.Tasks().Single(t => t.Id == Id()).Done && !shell.Dialog.IsOpen && shell.Toast == Localizer.Get("Calendar.Done.Task"), $"'{shell.Toast}'");
                    Check(StripButtons(window, "stripEntry").All(b => !((StripEntry)b.DataContext!).Title.StartsWith("SDLC", StringComparison.Ordinal)), "it is still on the seven days");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        Test("strip_9_what_went_meanwhile_is_said_and_not_written_again", (_, _) =>
        {
            var (shell, window, source) = ClashShell(Localizer.English);
            try
            {
                var day = DateTime.Today.AddDays(2);
                Check(source.AddCalendarEntry(day, "15:00", "17:00", "Group work") is null && source.AddTask("Essay", day) is null, "not added");
                shell.RefreshTimeViews();
                Pump();
                ClickAt(window, StripButton(window, "Group work"));
                Check(source.DeleteCalendarEntry(source.CalendarEntries(day, day).Single().Id) is null, "not deleted");
                Shown<TextBox>(window, "ReviseTitle").Single().Text = "Group work, part two";
                Press(StripSave(window), "Save");
                Check(!shell.Dialog.IsOpen && shell.Toast == Localizer.Get("Calendar.Gone") && source.CalendarEntries(day, day).Count == 0, $"'{shell.Toast}'");

                Wait(0.6);   // "Essay" has come under the pointer, and the second press of a double click is not for it
                ClickAt(window, StripButton(window, "Essay"));
                Check(source.SetTaskDone(source.Tasks().Single(t => t.Title == "Essay").Id, true) is null, "not done");
                Shown<TextBox>(window, "ReviseTitle").Single().Text = "Essay two";
                Press(StripSave(window), "Save");
                Check(!shell.Dialog.IsOpen && shell.Toast == Localizer.Get("Calendar.Gone") && source.Tasks().All(t => t.Title != "Essay two"), $"the task: '{shell.Toast}'");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("strip_9_the_keyboard_reaches_every_entry_and_comes_back_to_it", (_, _) =>
        {
            var (shell, window, source) = ClashShell(Localizer.English);
            try
            {
                var day = DateTime.Today.AddDays(5);
                var order = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && (b.Classes.Contains("stripHead") || b.Classes.Contains("stripEntry") || b.Classes.Contains("stripMore"))).ToList();
                Check(order.Count(b => b.Classes.Contains("stripHead")) == 7 && order.Count(b => b.Classes.Contains("stripMore")) == 1, $"{order.Count} stops on the seven days");
                order[0].Focus(NavigationMethod.Tab);
                Pump();
                for (var i = 1; i < order.Count; i++)
                {
                    Hit(window, Key.Tab, PhysicalKey.Tab);
                    Check(ReferenceEquals(window.FocusManager?.GetFocusedElement(), order[i]), $"stop {i} is {window.FocusManager?.GetFocusedElement()} and not {order[i].DataContext}");
                }

                Check(StripButtons(window, "dayColumn").All(b => !b.Focusable), "the free part of a day is a stop of its own");
                Check(StripButtons(window, "stripHead").Select(b => Avalonia.Automation.AutomationProperties.GetName(b)).SequenceEqual(shell.Strip.Select(d => d.AccessibleName)), "the names of the days");
                Check(shell.Strip.All(d => d.AccessibleName.Contains(d.DayNumber.ToString(), StringComparison.Ordinal) && !d.AccessibleName.Contains('!')), $"a name with a key in it: {shell.Strip[0].AccessibleName}");

                // Enter opens it, Escape closes it, and the keyboard is back on it
                var entry = order.Last(b => b.Classes.Contains("stripEntry"));
                var title = ((StripEntry)entry.DataContext!).Title;
                entry.Focus(NavigationMethod.Tab);
                Hit(window, Key.Enter, PhysicalKey.Enter);
                Check(shell.Dialog.Kind == DialogKind.EntryEdit && window.FocusManager?.GetFocusedElement() is TextBox { Name: "ReviseTitle" }, $"Enter: {shell.Dialog.Kind}, {window.FocusManager?.GetFocusedElement()}");
                Hit(window, Key.Escape, PhysicalKey.Escape);
                Check(!shell.Dialog.IsOpen && window.FocusManager?.GetFocusedElement() is Button { DataContext: StripEntry back } && back.Title == title, $"Escape: the keyboard is on {window.FocusManager?.GetFocusedElement()}");

                // saved: the strip is drawn anew, and the keyboard is on the same entry; deleted: on its day
                var from = source.CalendarEntries(day, day).Count;
                Hit(window, Key.Enter, PhysicalKey.Enter);
                Shown<TextBox>(window, "RevisePlace").Single().Text = "Hall B";
                Press(StripSave(window), "Save");
                Check(window.FocusManager?.GetFocusedElement() is Button { DataContext: StripEntry same } && same.Title == title, $"saved: the keyboard is on {window.FocusManager?.GetFocusedElement()}");
                Hit(window, Key.Enter, PhysicalKey.Enter);
                shell.StripDeleteCommand.Execute(null);
                shell.StripDeleteCommand.Execute(null);
                Pump();
                Check(source.CalendarEntries(day, day).Count == from - 1 && window.FocusManager?.GetFocusedElement() is Button { DataContext: StripDay at } head && at.Date == day && head.Classes.Contains("stripHead"),
                    $"deleted: the keyboard is on {window.FocusManager?.GetFocusedElement()}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("strip_the_free_part_of_a_day_its_head_and_the_line_open_the_calendar", (vm, w) =>
        {
            for (var way = 0; way < 3; way++)
            {
                vm.Navigate(NavPage.Today);
                Pump();
                var column = StripButtons(w, "dayColumn")[5];
                var day = ((StripDay)column.DataContext!).Date;
                if (way == 0)
                {
                    var place = Rect(column, w);
                    var at = new Point(place.Center.X, place.Bottom - 5);
                    w.MouseMove(at);
                    w.MouseDown(at, MouseButton.Left);
                    w.MouseUp(at, MouseButton.Left);
                    Pump();
                }
                else ClickAt(w, StripButtons(w, way == 1 ? "stripHead" : "stripMore").Single(b => ((StripDay)b.DataContext!).Date == day));
                Check(vm.IsCalendarPage && vm.Calendar.SelectedDate == day && !vm.Dialog.IsOpen, $"way {way}: calendar {vm.IsCalendarPage}, {vm.Calendar.SelectedDate:d}, dialog {vm.Dialog.Kind}");
                Thread.Sleep(550); // not the second half of a double click
            }
        });

        static Button StripSave(ShellWindow window) => Shown<ItemsControl>(window, "DialogButtons").Single().GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, Localizer.Get("Tasks.Save")));
    }

    private sealed class RelayCommandStub
    {
        public CogniCustos.Ui.Mvvm.RelayCommand Command { get; } = new(() => { });
    }
}
