using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// C19 step 3, design 31 R11 (section 7, the interface tests for the forms): what a time overlaps, under the calendar form's two
/// times (FormClash) and in the edit form of a waiting item (ReviseClash), as the cards say it.
/// </summary>
internal static partial class Program
{
    /// <summary>The demo shell in a window, in <paramref name="language"/>.</summary>
    private static (ShellViewModel Shell, ShellWindow Window, DemoShellDataSource Source) ClashShell(string language)
    {
        var source = new DemoShellDataSource();
        var shell = new ShellViewModel(source, () => DateTime.Today.AddHours(8));
        shell.SetLanguageCommand.Execute(language);
        var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
        window.Show();
        Pump();
        return (shell, window, source);
    }

    /// <summary>The lines a form's overlap hint shows on screen, in order.</summary>
    private static List<string> HintShown(Visual root, string name) =>
        [.. Shown<ItemsControl>(root, name).SelectMany(c => c.GetVisualDescendants().OfType<TextBlock>())
            .Where(b => b.IsEffectivelyVisible).Select(b => b.Text ?? string.Empty)];

    private static void FormClashTests()
    {
        Test("clash_calendar_form_says_what_its_times_overlap_once_in_use_and_still_saves", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    var (shell, window, source) = ClashShell(language);
                    try
                    {
                        string Said() => $"{language}: '{string.Join(" | ", HintShown(window, "FormClash"))}'";
                        // the sample calendar on today + 5: 09:00–10:00, 13:00–14:00 and 23:00–23:59
                        var day = DateTime.Today.AddDays(5);
                        var morning = ClashText.Lines([new ClashInfo(Localizer.Get("Demo.Strip2"), "09:00–10:00", false)]);
                        var noonEntry = new ClashInfo(Localizer.Get("Demo.Strip1"), "13:00–14:00", false);
                        var noon = ClashText.Lines([noonEntry]);
                        var cal = shell.Calendar;
                        shell.Navigate(NavPage.Calendar);
                        cal.SelectDay(day);
                        Pump();

                        // the add form starts filled with 09:00–10:00: untouched, it says nothing; a title typed, it says the overlap
                        Check(cal is { FormStart: "09:00", FormEnd: "10:00", HasFormClash: false } && HintShown(window, "FormClash").Count == 0,
                            "the untouched form: " + Said());
                        cal.FormTitle = "ABC123 Tutorial";
                        Pump();
                        Check(HintShown(window, "FormClash").SequenceEqual(morning), "a title typed: " + Said());

                        // R3: starting when it ends is not an overlap; R11: a start alone, or an end not after the start, says nothing
                        // (13:30 is inside 13:00–14:00: read as one minute, as on the cards, either would show the hint)
                        cal.FormStart = "10:00";
                        cal.FormEnd = "11:00";
                        Pump();
                        Check(!cal.HasFormClash && HintShown(window, "FormClash").Count == 0, "10:00–11:00: " + Said());
                        cal.FormStart = "13:30";
                        cal.FormEnd = string.Empty;
                        Pump();
                        Check(!cal.HasFormClash, "a start alone: " + Said());
                        cal.FormEnd = "13:00";
                        Pump();
                        Check(!cal.HasFormClash, "an end before the start: " + Said());
                        cal.FormStart = "12:30";
                        cal.FormEnd = "13:30";
                        Pump();
                        Check(HintShown(window, "FormClash").SequenceEqual(noon), "12:30–13:30: " + Said());

                        // the hint never holds saving back
                        cal.SaveCommand.Execute(null);
                        Pump();
                        var saved = cal.DayEntries.SingleOrDefault(r => r.Entry.Title == "ABC123 Tutorial");
                        Check(saved is not null && cal.ShowDoneMessage && !cal.HasFormClash, $"{language}: saving with the hint: '{cal.Message}'");

                        // changing it: the entry itself is left out (R5); the day read again asks again with the same values
                        saved!.EditCommand.Execute(null);
                        Pump();
                        Check(cal.IsEditing && HintShown(window, "FormClash").SequenceEqual(noon), "changing the saved entry: " + Said());
                        Check(source.AddCalendarEntry(day, "12:00", "12:45", "XYZ110 Lab") is null, "the second entry was not saved");
                        cal.Reload();
                        Pump();
                        var both = ClashText.Lines([new ClashInfo("XYZ110 Lab", "12:00–12:45", false), noonEntry]);
                        Check(HintShown(window, "FormClash").SequenceEqual(both), "after the day was read again: " + Said());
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

        Test("clash_edit_form_follows_its_date_and_times_leaves_its_own_item_out_and_says_it_again_after_a_read_or_a_language_switch", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    var (shell, window, source) = ClashShell(language);
                    try
                    {
                        string Said() => $"{language}: '{string.Join(" | ", HintShown(window, "ReviseClash"))}'";
                        // the sample item (demo-2) waits on today + 3, 09:00–11:00, alone on that day: asked without leaving it out, it is there
                        Check(source.Clashes(DateTime.Today.AddDays(3), TimeSpan.FromHours(9), TimeSpan.FromHours(11)) is [{ Waiting: true }],
                            "the sample item is not found at its own time, so the next check would prove nothing");
                        shell.Navigate(NavPage.Inbox);
                        shell.ReviseIncomingCommand.Execute(shell.Inbox.First(e => e.Head.Ref == "demo-2"));
                        Pump();
                        var form = shell.Dialog.Form!;
                        Check(shell.Dialog.Kind == DialogKind.PendingEdit && !form.HasClash && HintShown(window, "ReviseClash").Count == 0,
                            "the form counts its own item: " + Said());

                        form.Date = DateTime.Today.AddDays(5);
                        Pump();
                        Check(HintShown(window, "ReviseClash").SequenceEqual(ClashText.Lines([new ClashInfo(Localizer.Get("Demo.Strip2"), "09:00–10:00", false)])),
                            "moved to today + 5: " + Said());
                        form.Start = "10:00";
                        form.End = "11:00";
                        Pump();
                        Check(!form.HasClash && HintShown(window, "ReviseClash").Count == 0, "10:00–11:00: " + Said());

                        // the sample exam (demo-1) still waits on today + 6, 09:00–11:00: an end before the start says nothing (09:30
                        // alone is inside it); the full-width colon is read as saving reads it
                        var exam = source.PendingDraftOf(new CardItem(string.Empty) { Ref = "demo-1" })!.Title;
                        form.Date = DateTime.Today.AddDays(6);
                        form.Start = "09:30";
                        form.End = "09:00";
                        Pump();
                        Check(!form.HasClash, "an end before the start: " + Said());
                        form.Start = "09：30";
                        form.End = "10：30";
                        Pump();
                        Check(HintShown(window, "ReviseClash").SequenceEqual(ClashText.Lines([new ClashInfo(exam, "09:00–11:00", true)])),
                            "moved onto the waiting exam: " + Said());
                        form.Start = "09:30";
                        form.End = "10:30";

                        // the calendar read again with the same values: asked again
                        Check(source.AddCalendarEntry(DateTime.Today.AddDays(6), "10:00", "10:15", "XYZ110 Lab") is null, "the entry was not saved");
                        shell.RefreshTimeViews();
                        Pump();
                        List<ClashInfo> two = [new("XYZ110 Lab", "10:00–10:15", false), new(exam, "09:00–11:00", true)];
                        var said = ClashText.Lines(two);
                        Check(HintShown(window, "ReviseClash").SequenceEqual(said), "after the calendar was read again: " + Said());

                        // the language switched with the form open: the same overlaps, said in the other language
                        shell.SetLanguageCommand.Execute(language == Localizer.Chinese ? Localizer.English : Localizer.Chinese);
                        Pump();
                        var other = ClashText.Lines(two);
                        Check(!other.SequenceEqual(said) && HintShown(window, "ReviseClash").SequenceEqual(other), "after the language switch: " + Said());

                        // the hint never holds saving back
                        shell.Dialog.Buttons.First(b => b.Primary).Command.Execute(null);
                        Pump();
                        Check(shell.Dialog.Kind == DialogKind.IncomingDecision
                              && source.PendingDraftOf(new CardItem(string.Empty) { Ref = "demo-2" }) is { Start: "09:30", End: "10:30" } kept
                              && kept.Date == DateTime.Today.AddDays(6), $"{language}: saving with the hint left {shell.Dialog.Kind}");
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

        Test("clash_form_states_of_the_cut_off_check_show_the_longest_sentence_in_both_languages", (_, _) =>
        {
            // the cut-off check (Program.CutOff.cs) looks at calendar-clash and revise-clash: it proves something only if the hint is there
            var exam = new DemoShellDataSource().PendingDraftOf(new CardItem(string.Empty) { Ref = "demo-1" })!.Title;
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                foreach (var (state, name) in new[] { ("calendar-clash", "FormClash"), ("revise-clash", "ReviseClash") })
                {
                    var vm = new ShellViewModel();
                    vm.ApplyLanguage(language);
                    var window = new ShellWindow(vm) { Width = 1280, Height = 720 };
                    window.Show();
                    Pump();
                    try
                    {
                        ShellScenarios.Apply(vm, state);
                        Pump();
                        var expected = ClashText.Lines([new ClashInfo(exam, "09:00–11:00", true)]);
                        Check(HintShown(window, name).SequenceEqual(expected), $"{language} {state}: '{string.Join(" | ", HintShown(window, name))}'");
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

        Test("clash_forms_ask_once_per_set_of_values_leave_out_what_is_being_changed_and_read_a_failing_source_as_none", (_, _) =>
        {
            var lecture = new ClashInfo("ABC123 Lecture", "14:00–15:30", false);
            var source = new RecordingSource { ClashesFor = (_, _, _, _) => [lecture] };
            var day = DateTime.Today.AddDays(2);

            // the calendar form: the same values (a second letter of the title, 9:00 for 09:00) are not asked twice; a read asks again
            var shell = new ShellViewModel(source);
            var cal = shell.Calendar;
            cal.SelectDay(day);
            source.ClashAsks.Clear();
            cal.FormTitle = "A";
            cal.FormTitle = "AB";
            cal.FormStart = "9:00";
            Check(source.ClashAsks is [(var askedDay, var askedStart, var askedEnd, null)] && askedDay == day
                  && askedStart == TimeSpan.FromHours(9) && askedEnd == TimeSpan.FromHours(10)
                  && cal.FormClashLines.SequenceEqual(ClashText.Lines([lecture])), $"{source.ClashAsks.Count} asks for one set of values");
            cal.Reload();
            Check(source.ClashAsks.Count == 2, "the day read again did not ask again");

            // a failing source reads as no overlap (R11)
            source.ClashesFail = true;
            cal.FormEnd = "11:00";
            Check(!cal.HasFormClash && source.ClashAsks.Count == 3, "a failing source left a hint");
            source.ClashesFail = false;

            // changing an entry leaves the entry out
            source.Entries.Add(new CalendarEntry("41", day, "14:00", "15:00", "ABC123 Lecture"));
            cal.Reload();
            cal.DayEntries.Single(r => r.Entry.Id == "41").EditCommand.Execute(null);
            Check(source.ClashAsks[^1].Except == "entry:41", $"changing entry 41 asked leaving out '{source.ClashAsks[^1].Except}'");

            // the edit form of a waiting item, from To confirm and from its card in the conversation, leaves that item out
            shell.Navigate(NavPage.Inbox);
            shell.ReviseIncomingCommand.Execute(shell.Inbox.First(e => e.Head.Ref == "p1"));
            Pump();
            Check(shell.Dialog.Form is { HasClash: true } && source.ClashAsks[^1].Except == "waiting:p1",
                $"To confirm's form: hint {shell.Dialog.Form?.HasClash}, leaving out '{source.ClashAsks[^1].Except}'");
            shell.Dialog.Buttons.Last().Command.Execute(null); // 返回
            Pump();

            // the form on its own: a language switch says the same overlaps in the other words and asks nothing again
            // (in the window the shell reads the calendar after the switch, and that read asks once)
            var asks = 0;
            Localizer.SetLanguage(Localizer.Chinese);
            var lone = new PendingEditViewModel(new PendingDraft("ABC123 Tutorial", day, "14:00", "15:00", "", null, true, false),
                (_, _, _) => { asks++; return [lecture]; });
            try
            {
                Localizer.SetLanguage(Localizer.English);
                lone.RefreshText();
                Check(asks == 1 && lone.ClashLines.SequenceEqual(ClashText.Lines([lecture])) && lone.ClashLines[0].StartsWith("Overlaps", StringComparison.Ordinal),
                    $"the form's language switched: {asks} asks, '{string.Join(" | ", lone.ClashLines)}'");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }

            var chat = new RecordingSource { ClashesFor = (_, _, _, _) => [lecture] };
            chat.ExtraRows.Add(ChatRow("c1", "ABC123 小组讨论", $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–15:00"));
            chat.NextReply = new AssistantReply("已放进待确认：ABC123 小组讨论。", []) { Cards = ["c1"] };
            var (talk, window) = OpenChat(chat);
            try
            {
                AskAndWait(talk, "后天下午2点ABC123小组讨论");
                Shown<Button>(window, "ChatCardRevise").Single().Command!.Execute(null);
                Pump();
                Check(talk.Dialog.Form is { HasClash: true } && chat.ClashAsks[^1].Except == "waiting:c1"
                      && HintShown(window, "ReviseClash").SequenceEqual(ClashText.Lines([lecture])),
                    $"the card's 修改: hint {talk.Dialog.Form?.HasClash}, leaving out '{(chat.ClashAsks.Count > 0 ? chat.ClashAsks[^1].Except : "-")}'");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });
    }
}

/// <summary>Design 31, R11: what the forms ask the data source, and what it answers.</summary>
internal sealed partial class RecordingSource
{
    public Func<DateTime, TimeSpan, TimeSpan, string?, IReadOnlyList<ClashInfo>>? ClashesFor { get; set; }

    public List<(DateTime Day, TimeSpan Start, TimeSpan End, string? Except)> ClashAsks { get; } = [];

    public bool ClashesFail { get; set; }

    public IReadOnlyList<ClashInfo> Clashes(DateTime day, TimeSpan start, TimeSpan end, string? exceptRef = null)
    {
        ClashAsks.Add((day, start, end, exceptRef));
        if (ClashesFail) throw new InvalidOperationException("the calendar cannot be read");
        return ClashesFor?.Invoke(day, start, end, exceptRef) ?? [];
    }
}
