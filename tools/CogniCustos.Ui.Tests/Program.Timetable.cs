using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 48, 4-2: 日历 › 更多 › 从课表图片加每周的课: the week can be put right line by line, and nothing is written before the button.</summary>
internal static partial class Program
{
    private static readonly TimetableLine[] WeekLines =
    [
        new(DayOfWeek.Monday, "09:00", "10:00", "ABC123 Databases", "DK1", ""),
        new(DayOfWeek.Wednesday, "10:00", "11:00", "CMT221 Networks", "", "1-2", Unsure: true),
    ];

    private static void WithWeek(RecordingSource source, Action<ShellViewModel, ShellWindow, TimetablePanel> body, byte[]? picture = null) => WithCalendar(source, (shell, w) =>
    {
        _ = shell.Timetable.OpenAsync(picture ?? [1, 2, 3]);
        PumpUntil(() => shell.Timetable is { IsOpen: true, IsReading: false }, "the timetable");
        Pump();
        body(shell, w, Find<TimetablePanel>(w, "CalendarTimetable"));
    });

    private static void TimetableTests()
    {
        // pictures of 12-24: after a change of language the closed type box in the calendar was blank until it was opened
        Test("choice_boxes_keep_their_choice_when_the_language_changes", (_, _) =>
        {
            var source = new RecordingSource { Week = new TimetableRead(WeekLines) };
            WithWeek(source, (shell, w, panel) =>
            {
                shell.Calendar.FormCategoryIndex = 2;
                Pump();
                var days = shell.Timetable.Rows.Select(r => r.DayIndex).ToList();
                foreach (var language in new[] { Localizer.Chinese, Localizer.English, Localizer.Malay, Localizer.Chinese, Localizer.English })
                {
                    shell.ApplyLanguage(language);
                    Pump();
                    var type = w.GetVisualDescendants().OfType<ComboBox>().First(b => b.Name == "EntryCategoryBox");
                    Check(type.SelectedIndex == 2 && type.SelectionBoxItem as string == Localizer.Get("Calendar.Category.Class") && shell.Calendar.FormCategoryIndex == 2,
                        $"{language}: the type box shows '{type.SelectionBoxItem}'");
                    var boxes = panel.GetVisualDescendants().OfType<ComboBox>().ToList();
                    for (var i = 0; i < boxes.Count; i++)
                        Check(boxes[i].SelectedIndex == days[i] && boxes[i].SelectionBoxItem as string == shell.Timetable.Rows[i].Days[days[i]], $"{language}: day box {i} shows '{boxes[i].SelectionBoxItem}'");
                    Check(boxes.Count == 2 && shell.Timetable.Rows.Select(r => r.DayIndex).SequenceEqual(days), $"{language}: {boxes.Count} day boxes");
                }
            });
        });

        Test("timetable_lists_the_week_wants_the_days_and_writes_what_was_put_right", (_, _) =>
        {
            var source = new RecordingSource { Week = new TimetableRead(WeekLines) };
            WithWeek(source, (shell, w, panel) =>
            {
                var menu = (MenuFlyout)Find<Button>(w, "CalendarMore").Flyout!;
                menu.ShowAt(Find<Button>(w, "CalendarMore"));
                Pump();
                Check(menu.Items.OfType<MenuItem>().Any(m => m.Name == "CalendarTimetableMenu" && m.Header as string == Localizer.Get("Timetable.Menu")), "更多 has no timetable item");
                menu.Hide();
                Pump();
                var week = shell.Timetable;
                Check(panel.IsEffectivelyVisible && week.Rows.Count == 2 && panel.GetVisualDescendants().OfType<ComboBox>().Count() == 2, "the two classes are not listed");
                Check(week.Rows[1].NoteText == Localizer.Get("Timetable.Unsure") && week.Rows[1].NoteIsProblem, "the unclear class is not marked");
                Check(!week.CanWrite && week.WhyNot == Localizer.Get("Timetable.NeedDays") && source.WeekWrites.Count == 0, $"without days it says '{week.WhyNot}'");
                week.From = new DateTime(2026, 10, 5);
                week.To = new DateTime(2026, 10, 4);
                Check(week.WhyNot == Localizer.Get("Timetable.DaysOrder"), "the last day before the first is taken");
                week.To = new DateTime(2026, 11, 8);
                Check(week.CanWrite && week.WriteText == string.Format(Localizer.Get("Timetable.Write"), 7) && week.Rows[0].NoteText.Contains("Dentist"), $"{week.WriteText} / {week.Rows[0].NoteText}");

                week.Rows[0].Start = "9.30";
                week.Rows[0].End = "0900";
                Check(!week.CanWrite && week.Rows[0].NoteText == Localizer.Get("Timetable.Need.Order") && week.WhyNot == Localizer.Get("Timetable.Lacks"), "an end before the start is taken");
                week.Rows[0].End = "11 am";
                Check(week.CanWrite && week.Rows[0].Line(_ => true) is { Start: "09:30", End: "11:00" }, $"'9.30' to '11 am' reads {week.Rows[0].Line(_ => true)?.Start}-{week.Rows[0].Line(_ => true)?.End}");
                // a date typed as the calendar's own box takes it
                var (last, typed) = (week.To, Find<CalendarDatePicker>(w, "TimetableTo").GetVisualDescendants().OfType<TextBox>().First());
                week.To = null;
                typed.Focus();
                typed.Text = $"{last:yyyy年M月d日}";
                Find<CalendarDatePicker>(w, "TimetableFrom").GetVisualDescendants().OfType<TextBox>().First().Focus();   // the button to write is off while a day is missing
                Pump();
                Check(week.To == last, $"the last day typed in words gives {week.To:d}, not {last:d}");
                week.Rows[1].Weeks = "soon";
                Check(!week.CanWrite && week.Rows[1].NoteText == Localizer.Get("Timetable.Need.Weeks"), "weeks that cannot be read are taken");
                week.Rows[1].Weeks = "单周";
                week.AddRowCommand.Execute(null);
                Pump();
                Check(!week.CanWrite && week.Rows.Count == 3, "an empty class is taken");
                week.Rows[2].RemoveCommand.Execute(null);
                week.AddOffCommand.Execute(null);
                week.Off[0].To = new DateTime(2026, 11, 1);
                Check(week.WhyNot == Localizer.Get("Timetable.OffLacks"), "half a stretch of days off is taken");
                week.Off[0].From = new DateTime(2026, 10, 26);
                Check(week.CanWrite, week.WhyNot);
                Find<Button>(w, "TimetableWrite").Command!.Execute(null);
                Pump();
                Check(source.WeekWrites is [var sent] && sent.Lines.SequenceEqual([WeekLines[0] with { Start = "09:30", End = "11:00" }, WeekLines[1] with { Weeks = "单周", Unsure = false }])
                      && sent.Off.SequenceEqual([(new DateTime(2026, 10, 26), new DateTime(2026, 11, 1))]) && sent.From == new DateTime(2026, 10, 5), "not what was put right was written");
                Check(week.IsDone && week.Message == string.Format(Localizer.Get("Timetable.DoneSome"), 5, 1), week.Message);
                Check(shell.ConfirmedGroups is [{ Reference: "timetable" }], "the classes just written are not under To confirm, so nothing there takes them back");
                Find<Button>(w, "TimetableCalendar").Command!.Execute(null);
                Pump();
                Check(!week.IsOpen && !panel.IsEffectivelyVisible && shell.CurrentPage == NavPage.Calendar, "看日历 did not go back to the calendar");
            });
        });

        Test("timetable_says_what_it_could_not_read_offers_another_picture_and_closes_on_esc", (_, _) =>
        {
            foreach (var problem in new[] { "header", "times", "none", "reader" })
                WithWeek(new RecordingSource { Week = new TimetableRead([], problem) }, (shell, w, panel) =>
                {
                    Check(shell.Timetable.Message == Localizer.Get("Timetable.Problem." + problem) && Find<Button>(w, "TimetablePick").IsEffectivelyVisible && !shell.Timetable.ShowsList, $"{problem}: '{shell.Timetable.Message}'");
                    panel.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = panel });
                    Pump();
                    Check(!shell.Timetable.IsOpen, "Esc did not close it");
                });
        });

        Test("timetable_shows_the_picture_over_the_list_when_asked_and_lets_go_of_it_on_closing", (_, _) =>
        {
            // bytes that are no picture: the list stands without the button
            WithWeek(new RecordingSource { Week = new TimetableRead(WeekLines) }, (shell, w, panel) =>
                Check(!shell.Timetable.HasPicture && !Find<Button>(w, "TimetablePicture").IsEffectivelyVisible && shell.Timetable.Rows.Count == 2, "a picture that cannot be shown has a button"));
            WithWeek(new RecordingSource { Week = new TimetableRead(WeekLines) }, (shell, w, panel) =>
            {
                var (button, frame, week) = (Find<Button>(w, "TimetablePicture"), Find<ScrollViewer>(w, "TimetablePictureScroll"), shell.Timetable);
                Check(button.IsEffectivelyVisible && !frame.IsEffectivelyVisible && week.PictureText == Localizer.Get("Timetable.Picture.Show"), "the picture is not offered");
                button.Command!.Execute(null);
                Pump();
                var image = Find<Image>(w, "TimetableImage");
                Check(image.IsEffectivelyVisible && image.Bounds.Width > 200 && frame.Bounds.Height is > 60 and <= 420 && week.PictureText == Localizer.Get("Timetable.Picture.Hide"), $"看这张图 shows {image.Bounds}");
                Check(Find<ScrollViewer>(w, "TimetableScroll").Bounds.Height > 80, "the picture leaves no room for the list");
                button.Command!.Execute(null);
                Pump();
                Check(!frame.IsEffectivelyVisible, "收起图片 leaves it there");
                week.CloseCommand.Execute(null);
                Pump();
                Check(week.Picture is null && !week.HasPicture, "the picture is kept after closing");
            }, Picture(1200, 900));
        });

        Test("timetable_and_course_plan_ask_once_before_changes_are_dropped_and_not_when_nothing_was_changed", (_, _) =>
        {
            void Esc(Control panel)
            {
                panel.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = panel });
                Pump();
            }

            foreach (var (what, change) in new (string, Action<TimetableViewModel>)[]
                     { ("a name", t => t.Rows[0].Title = "ABC123"), ("a class taken out", t => t.Rows[1].RemoveCommand.Execute(null)), ("a new line", t => t.AddRowCommand.Execute(null)), ("the first day", t => t.From = new DateTime(2026, 10, 5)) })
                WithWeek(new RecordingSource { Week = new TimetableRead(WeekLines) }, (shell, w, panel) =>
                {
                    var (week, said) = (shell.Timetable, Find<TextBlock>(w, "TimetableLeave"));
                    change(week);
                    Pump();
                    Check(!said.IsEffectivelyVisible, "it warns before anything is closed");
                    Esc(panel);
                    Check(week.IsOpen && said.IsEffectivelyVisible && said.Text == Localizer.Get("CoursePlan.Leave"), $"{what} is dropped without a word");
                    week.Rows[0].Place = "DK2";
                    Pump();
                    Check(!said.IsEffectivelyVisible, "the warning stays while the student goes on");
                    Esc(panel);
                    Check(week.IsOpen, "after more changes the next Esc closes it");
                    Find<Button>(w, "TimetableCancel").Command!.Execute(null);
                    Pump();
                    Check(!week.IsOpen, "the second time it does not close");
                });
            WithWeek(new RecordingSource { Week = new TimetableRead(WeekLines) }, (shell, w, panel) =>
            {
                Esc(panel);
                Check(!shell.Timetable.IsOpen, "with nothing changed it asks");
            });

            foreach (var (what, change) in new (string, Action<CoursePlanViewModel>)[]
                     { ("a tick", p => p.Groups[0].Rows[0].Ticked = false), ("a name", p => p.Groups[0].Rows[0].Title = "Midterm"), ("全选", p => p.Groups[2].AllCommand.Execute(null)), ("", _ => { }) })
                WithPlanWindow(new RecordingSource { ReaderOverride = new PagesReader(5), CoursePlanReads = { new CoursePlanRead(PlanLines) } }, (vm, w) =>
                {
                    var panel = OpenPlan(vm, w);
                    change(vm.CoursePlan);
                    Pump();
                    if (what.Length == 0)
                    {
                        Check(vm.Reader.ReadyToLeave(), "with nothing changed the reader asks");
                        Esc(panel);
                        Check(!vm.CoursePlan.IsOpen, "with nothing changed it asks");
                        return;
                    }

                    // the reader's own way out asks as well: the list would go with the page
                    Check(!vm.Reader.ReadyToLeave(), $"{what}: the reader goes and the list with it");
                    Pump();
                    Check(Find<TextBlock>(w, "CoursePlanLeave").IsEffectivelyVisible && vm.Reader.ReadyToLeave(), $"{what}: it does not say so, or asks for ever");
                    Esc(panel);
                    Check(!vm.CoursePlan.IsOpen && vm.Reader.IsOpen, "the second time it does not close");
                });
        });

        Test("timetable_says_how_far_it_is_while_it_reads_and_esc_stops_it", (_, _) =>
        {
            var source = new RecordingSource { Week = new TimetableRead(WeekLines), WeekWait = new TaskCompletionSource<TimetableRead?>() };
            WithCalendar(source, (shell, w) =>
            {
                _ = shell.Timetable.OpenAsync([1, 2, 3]);
                Pump();
                var said = Find<TextBlock>(w, "TimetableReading");
                Check(shell.Timetable.IsReading && said.IsEffectivelyVisible && said.Text == Localizer.Get("Timetable.Reading"), $"it says '{said.Text}'");
                source.WeekProgress!.Report((12, 46));
                PumpUntil(() => said.Text == string.Format(Localizer.Get("Timetable.ReadingOf"), 12, 46), "how many lines are read");
                w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Pump();
                Check(!shell.Timetable.IsOpen && source.WeekStop.IsCancellationRequested, "Esc does not stop the reading");
                source.WeekWait.SetResult(source.Week);
                Pump();
                Check(!shell.Timetable.IsOpen && shell.Timetable.Rows.Count == 0, "a reading that was stopped opens the panel again");
            });
        });

        Test("timetable_and_course_plan_take_the_keyboard_when_they_open_and_esc_closes_them_before_the_page", (_, _) =>
        {
            void Press(ShellWindow w, Key key, PhysicalKey at)
            {
                w.KeyPress(key, RawInputModifiers.None, at, null);
                Pump();
            }

            bool Inside(ShellWindow w, Control panel) => w.FocusManager?.GetFocusedElement() is Avalonia.Visual v && (v == panel || panel.IsVisualAncestorOf(v));

            WithWeek(new RecordingSource { Week = new TimetableRead(WeekLines) }, (shell, w, panel) =>
            {
                Check(Inside(w, panel) && w.FocusManager!.GetFocusedElement() is not Button, "the keyboard is not in the week's panel, or on a button");
                Press(w, Key.Tab, PhysicalKey.Tab);
                Check(Inside(w, panel) && w.FocusManager!.GetFocusedElement() != panel, "Tab leaves the panel at once");
                // the button that had the keyboard is gone with the class it stood on
                var gone = panel.GetVisualDescendants().OfType<Button>().First(b => b.Command == shell.Timetable.Rows[1].RemoveCommand);
                gone.Focus();
                gone.Command!.Execute(null);
                Pump();
                Check(Inside(w, panel), "after 去掉 the keyboard is nowhere");
                // from the page beside it as well: the panel goes, the page stays
                Find<Button>(w, "CalendarMore").Focus();
                Press(w, Key.Escape, PhysicalKey.Escape);
                Check(shell.Timetable.IsOpen && shell.Timetable.HasLeaveText, "Esc from the page does not reach the panel");
                Press(w, Key.Escape, PhysicalKey.Escape);
                Check(!shell.Timetable.IsOpen && shell.CurrentPage == NavPage.Calendar && w.FocusManager!.GetFocusedElement() == Find<Button>(w, "CalendarMore"), "Esc did not close the panel, or the keyboard is not back on 更多");
            });

            var source = new RecordingSource { ReaderOverride = new PagesReader(5), CoursePlanReads = { new CoursePlanRead([], "year", 2026), new CoursePlanRead(PlanLines) } };
            WithPlanWindow(source, (vm, w) =>
            {
                var panel = OpenPlan(vm, w);
                Check(w.FocusManager!.GetFocusedElement() == Find<TextBox>(w, "CoursePlanYear"), "the year cannot be typed at once");
                w.KeyTextInput("2025");
                Pump();
                Check(vm.CoursePlan.YearText == "2025", $"typing over the year offered gives '{vm.CoursePlan.YearText}'");
                Press(w, Key.Enter, PhysicalKey.Enter);
                PumpUntil(() => vm.CoursePlan.ShowsList, "the list");
                Pump();
                Check(source.CoursePlanCalls[^1].Year == 2025 && Inside(w, panel), "Enter does not go on, or the keyboard is nowhere after it");
                Find<Button>(w, "ReaderMore").Focus();
                Press(w, Key.Escape, PhysicalKey.Escape);
                Check(!vm.CoursePlan.IsOpen && vm.Reader.IsOpen, "Esc from the page shut the document, not the list");
                Press(w, Key.Escape, PhysicalKey.Escape);
                Check(!vm.Reader.IsOpen, "the next Esc does not close the document");
            });
        });

        Test("timetable_and_course_plan_open_with_no_assistant_over_them_in_a_narrow_window", (_, _) =>
        {
            void Opens(ShellViewModel shell, ShellWindow w, Action open, Action change)
            {
                foreach (var (wide, narrow) in new[] { (1280, false), (1024, true) })
                {
                    (w.Width, w.Height) = (wide, 768);
                    shell.AssistantOpen = true;
                    Pump();
                    Check(shell.IsCompact == narrow, $"compact is {shell.IsCompact} at {wide}");
                    open();
                    Check(shell.AssistantOpen == !narrow, narrow ? "the assistant lies over the ✕ and the buttons" : "in a wide window the assistant is shut for nothing");
                    shell.AssistantOpen = true;
                    change();
                    Pump();
                    Check(shell.AssistantOpen, "the assistant is shut again while the list is open");
                    if (shell.Timetable.IsOpen) shell.Timetable.CloseCommand.Execute(null);
                    if (shell.Timetable.IsOpen) shell.Timetable.CloseCommand.Execute(null);
                    if (shell.CoursePlan.IsOpen) shell.CoursePlan.Close();
                    Pump();
                }
            }

            WithCalendar(new RecordingSource { Week = new TimetableRead(WeekLines) }, (shell, w) => Opens(shell, w, () =>
            {
                _ = shell.Timetable.OpenAsync([1, 2, 3]);
                PumpUntil(() => shell.Timetable is { IsOpen: true, IsReading: false }, "the timetable");
                Pump();
            }, () => shell.Timetable.Rows[0].Title = "ABC123"));
            WithPlanWindow(new RecordingSource { ReaderOverride = new PagesReader(5), CoursePlanReads = { new CoursePlanRead(PlanLines) } },
                (vm, w) => Opens(vm, w, () => OpenPlan(vm, w), () => vm.CoursePlan.Groups[0].Rows[0].Title = "Midterm"));
        });

        Test("timetable_and_course_plan_start_at_the_top_each_time_they_open", (_, _) =>
        {
            void Again(ShellWindow w, string name, Action open, Action close)
            {
                open();
                var list = Find<ScrollViewer>(w, name);
                list.ScrollToEnd();
                Pump();
                Check(list.Offset.Y > 100, $"{name} has nothing to scroll: {list.Offset.Y:0}");
                close();
                Pump();
                open();
                Check(Find<ScrollViewer>(w, name).Offset.Y < 1, $"{name} opens {Find<ScrollViewer>(w, name).Offset.Y:0} down, where the last list was left");
            }

            var many = Enumerable.Range(0, 30).ToList();
            WithCalendar(new RecordingSource { Week = new TimetableRead(many.Select(i => WeekLines[0] with { Title = $"ABC{100 + i} Class" }).ToList()) }, (shell, w) => Again(w, "TimetableScroll", () =>
            {
                _ = shell.Timetable.OpenAsync([1, 2, 3]);
                PumpUntil(() => shell.Timetable is { IsOpen: true, IsReading: false }, "the timetable");
                Pump();
            }, () => shell.Timetable.CloseCommand.Execute(null)));
            WithPlanWindow(new RecordingSource { ReaderOverride = new PagesReader(5), CoursePlanReads = { new CoursePlanRead(many.Select(i => PlanLine(i, "due", "exam", new DateTime(2026, 11, 1 + i % 28), $"ABC{100 + i} Quiz")).ToList()) } },
                (vm, w) => Again(w, "CoursePlanScroll", () => OpenPlan(vm, w), () => vm.CoursePlan.CloseCommand.Execute(null)));
        });

        Test("timetable_and_course_plan_panels_cut_no_text_in_any_language_or_a_small_window", (_, _) =>
        {
            var was = Localizer.Current;
            var cut = new List<string>();
            // CC_UI_SHOTS=<folder> keeps a picture of each, for the eye
            var folder = Environment.GetEnvironmentVariable("CC_UI_SHOTS");
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            void Look(ShellWindow w, Control panel, string name)
            {
                Pump();
                foreach (var tb in panel.GetVisualDescendants().OfType<TextBlock>())
                    if (tb.IsEffectivelyVisible && tb.TextWrapping == Avalonia.Media.TextWrapping.NoWrap && tb.TextTrimming == Avalonia.Media.TextTrimming.None && !string.IsNullOrWhiteSpace(tb.Text)
                        && CutOffProblem(tb, w) is { } problem) cut.Add($"{name}: {problem}");
                // what can be pressed is not under something else: the search box lay over the ✕ of the week's panel. Asked of the picture last drawn, so drawn first
                using (w.CaptureRenderedFrame()) { }
                foreach (var b in panel.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Name is { Length: > 0 } && b.FindAncestorOfType<ScrollViewer>() is null))
                    if (Avalonia.VisualExtensions.TranslatePoint(b, new Avalonia.Point(b.Bounds.Width / 2, b.Bounds.Height / 2), w) is { } at && w.InputHitTest(at) is Avalonia.Visual hit && hit != b && !b.IsVisualAncestorOf(hit))
                        cut.Add($"{name}: {b.Name} lies under {hit.GetType().Name} {(hit as Control)?.Name}");
                if (folder is not { Length: > 0 }) return;
                using var frame = w.CaptureRenderedFrame();
                frame?.Save(Path.Combine(folder, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            try
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese, Localizer.Malay })
                    foreach (var (wide, high) in new[] { (1280, 720), (900, 600) })
                    {
                        Localizer.SetLanguage(language);
                        var at = $"{language}-{wide}";
                        WithWeek(new RecordingSource { Week = new TimetableRead(WeekLines) }, (shell, w, panel) =>
                        {
                            shell.ApplyLanguage(language);
                            (w.Width, w.Height) = (wide, high);
                            shell.Timetable.From = new DateTime(2026, 10, 5);
                            shell.Timetable.To = new DateTime(2026, 11, 8);
                            shell.Timetable.AddOffCommand.Execute(null);
                            Look(w, panel, "timetable-" + at);
                            shell.Timetable.PictureCommand.Execute(null);
                            Look(w, panel, "timetable-picture-" + at);
                        }, Picture(1200, 900));
                        WithPlanWindow(new RecordingSource { ReaderOverride = new PagesReader(5), CoursePlanReads = { new CoursePlanRead(PlanLines, Pages: 25, Read: 20, Unread: 1, ByProgram: true) } }, (vm, w) =>
                        {
                            vm.ApplyLanguage(language);
                            (w.Width, w.Height) = (wide, high);
                            Look(w, OpenPlan(vm, w), "plan-" + at);
                        });
                    }
            }
            finally { Localizer.SetLanguage(was); }

            Check(cut.Count == 0, string.Join("\n      ", cut));
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 48, 4-2: the week a picture gives.</summary>
    public TimetableRead? Week { get; set; }

    public List<(IReadOnlyList<TimetableLine> Lines, DateTime From, DateTime To, IReadOnlyList<(DateTime From, DateTime To)> Off)> WeekWrites { get; } = [];

    /// <summary>When set, the picture is being read until this says so.</summary>
    public TaskCompletionSource<TimetableRead?>? WeekWait { get; set; }

    public IProgress<(int Done, int Total)>? WeekProgress { get; private set; }

    public CancellationToken WeekStop { get; private set; }

    public Task<TimetableRead?> ReadTimetableAsync(byte[] picture, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
    {
        (WeekProgress, WeekStop) = (progress, ct);
        return WeekWait?.Task ?? Task.FromResult(Week);
    }

    public bool WeeksReadable(string weeks) => weeks != "soon";

    public (IReadOnlyList<TimetableCount> Counts, bool Cut)? CountTimetable(IReadOnlyList<TimetableLine> lines, DateTime from, DateTime to, IReadOnlyList<(DateTime From, DateTime To)> off) =>
        (lines.Select((_, i) => i == 0 ? new TimetableCount(5, 0, 1, new DateTime(2026, 10, 12), "Dentist") : new TimetableCount(2, 0, 0, null, "")).ToList(), false);

    public (int Written, int Already, string? Failure) WriteTimetable(IReadOnlyList<TimetableLine> lines, DateTime from, DateTime to, IReadOnlyList<(DateTime From, DateTime To)> off)
    {
        WeekWrites.Add((lines, from, to, off));
        WrittenGroups.Insert(0, "timetable");
        return (5, 1, null);
    }
}
