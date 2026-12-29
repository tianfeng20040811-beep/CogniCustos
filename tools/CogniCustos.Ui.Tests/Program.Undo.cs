using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 48, 4-3 R7: 「撤销」 beside what was confirmed, on a card in the conversation and in the list under To confirm. Sample data only.</summary>
internal static partial class Program
{
    private static (ShellViewModel Shell, ShellWindow Window, DemoShellDataSource Source) UndoShell(string language)
    {
        var source = new DemoShellDataSource();
        var shell = new ShellViewModel(source);
        shell.SetLanguageCommand.Execute(language);
        var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
        window.Show();
        Pump();
        return (shell, window, source);
    }

    /// <summary>What a named control shows now, "" when it is not on screen.</summary>
    private static string Drawn(Window window, string name) => string.Join("|", window.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name && c.IsEffectivelyVisible)
        .Select(c => c switch { TextBlock t => t.Text, Button b => b.Content as string, _ => c.Name }));

    private static void UndoTests()
    {
        Test("undo_a_group_that_moved_something_says_it_goes_back_as_it_was_in_both_languages", (_, _) =>
        {
            try
            {
                foreach (var (lang, moved, both, stays, was, wereBoth, left) in new[]
                         {
                             (Localizer.Chinese, "会把 1 条改回原来的样子。", "会撤掉 3 条。其中 1 条是改回原来的样子。", "会把 1 条改回原来的样子，1 条你后来改过，留下。",
                                 "已把 1 条改回原来的样子。", "已撤掉 3 条。其中 1 条是改回原来的样子。", "已把 1 条改回原来的样子，留下 1 条。"),
                             (Localizer.English, "This will put 1 item back as it was.", "This will undo 3 items. Put back as before: 1 of them.", "This will put 1 item back as it was; 1 you changed later will stay.",
                                 "1 item put back as it was.", "3 items undone. Put back as before: 1 of them.", "1 item put back as it was, 1 left in place."),
                         })
                {
                    Localizer.SetLanguage(lang);
                    var later = new UndoChanged(7, "ABC123 Lab", DateTime.Today, "16:00", "17:00", Done: false, Restores: true);
                    foreach (var (facts, asks, says, stayed) in new[]
                             {
                                 (new UndoFacts(true, 1, [], 1), moved, was, 0),
                                 (new UndoFacts(true, 3, [], 1), both, wereBoth, 0),
                                 (new UndoFacts(true, 1, [later], 1), stays, left, 1),
                             })
                    {
                        var line = new UndoGroupViewModel(new ConfirmedGroup("g", "ABC123 Lab", facts.Undoes + stayed, DateTime.Now, CanUndo: true), _ => facts,
                            (l, _) => { l.End(new UndoEnded(true, facts.Undoes, stayed)); return Task.CompletedTask; });
                        line.AskCommand.Execute(null);
                        Check(line.Question == asks, $"{lang}: asks '{line.Question}'");
                        line.SureCommand.Execute(null);
                        Check(line.Outcome == says, $"{lang}: says '{line.Outcome}'");
                    }

                    // ticking the moved one that was changed later counts it with those that go back
                    var ticks = new UndoGroupViewModel(new ConfirmedGroup("g", "ABC123 Lab", 2, DateTime.Now, CanUndo: true), _ => new UndoFacts(true, 1, [later], 1), (_, _) => Task.CompletedTask);
                    ticks.AskCommand.Execute(null);
                    ticks.Changed[0].Chosen = true;
                    Check(ticks.Question == StudyPlanText.Counted("Undo.WillAll.Back", 2, 2), $"{lang}: ticked: '{ticks.Question}'");
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("undo_the_line_after_confirming_takes_it_back_with_two_presses_and_goes_when_the_page_is_left_in_both_languages", (_, _) =>
        {
            foreach (var (lang, ask, will, keep, done, just) in new[]
                     {
                         (Localizer.Chinese, "撤销", "会撤掉 1 条。", "不撤了", "已撤掉 1 条。", "已确认："),
                         (Localizer.English, "Undo", "This will undo 1 item.", "Don't undo", "1 item undone.", "Confirmed: "),
                     })
            {
                var (shell, window, source) = UndoShell(lang);
                try
                {
                    foreach (var page in new[] { NavPage.Inbox, NavPage.Today })
                    {
                        shell.Navigate(page);
                        Pump();
                        Check(!shell.HasJustConfirmed && Drawn(window, "JustConfirmedText").Length == 0, $"{lang} {page}: a line before anything was confirmed");
                        var entry = shell.Inbox.First(e => e.Head.Ref is "demo-1" or "demo-2");
                        var before = source.CalendarEntries(DateTime.Today.AddDays(-60), DateTime.Today.AddDays(90)).Count;
                        shell.ConfirmIncomingCommand.Execute(entry);
                        PumpUntil(() => shell.HasJustConfirmed, "the line");
                        Pump();
                        int Count() => source.CalendarEntries(DateTime.Today.AddDays(-60), DateTime.Today.AddDays(90)).Count;
                        Check(Count() == before + 1, $"{lang} {page}: not written");
                        // 「已写进日历：…」 with 「去日历」 stays a while; "it is being written" does not
                        Check(shell.Toast != Localizer.Get("Confirm.Working"), $"{lang} {page}: still says '{shell.Toast}' when it is done");
                        Check(Drawn(window, "JustConfirmedText").StartsWith(just, StringComparison.Ordinal) && Drawn(window, "JustConfirmedUndo") == ask,
                            $"{lang} {page}: the line reads '{Drawn(window, "JustConfirmedText")}' [{Drawn(window, "JustConfirmedUndo")}]");
                        Stage4Shot(window, $"undo-line-{page}-{lang}");

                        var line = shell.JustConfirmed!;
                        line.AskCommand.Execute(null);
                        Pump();
                        Check(Drawn(window, "UndoQuestionText") == will && Drawn(window, "UndoKeep") == keep && Drawn(window, "JustConfirmedUndo").Length == 0 && Count() == before + 1,
                            $"{lang} {page}: one press: '{Drawn(window, "UndoQuestionText")}', {Count() - before} written");
                        Stage4Shot(window, $"undo-ask-{page}-{lang}");
                        line.KeepCommand.Execute(null);
                        Pump();
                        Check(Drawn(window, "UndoQuestionText").Length == 0 && Drawn(window, "JustConfirmedUndo") == ask && Count() == before + 1, $"{lang} {page}: keeping it");

                        // a refusal says that nothing was changed, and the button is there again
                        source.UndoFails = true;
                        line.AskCommand.Execute(null);
                        line.SureCommand.Execute(null);
                        PumpUntil(() => line.HasOutcome, "the refusal");
                        Pump();
                        Check(Drawn(window, "UndoOutcome") == Localizer.Get("Undo.Failed") && Drawn(window, "JustConfirmedUndo") == ask && Count() == before + 1, $"{lang} {page}: a refusal: '{Drawn(window, "UndoOutcome")}'");
                        source.UndoFails = false;

                        line.AskCommand.Execute(null);
                        Check(!line.HasOutcome, $"{lang} {page}: the old outcome stays beside the question");
                        line.SureCommand.Execute(null);
                        PumpUntil(() => line.HasOutcome, "the end");
                        Pump();
                        Check(!shell.HasToast, $"{lang} {page}: taken back, and it still says '{shell.Toast}'");
                        Check(Count() == before && Drawn(window, "UndoOutcome") == done && Drawn(window, "JustConfirmedUndo").Length == 0, $"{lang} {page}: undone: '{Drawn(window, "UndoOutcome")}', {Count() - before} left");
                        Stage4Shot(window, $"undo-done-{page}-{lang}");
                        shell.Navigate(NavPage.Tasks);
                        Check(!shell.HasJustConfirmed, $"{lang} {page}: the line stayed after the page was left");
                    }

                    // the settings cover the page: that is leaving it too
                    shell.Navigate(NavPage.Inbox);
                    if (shell.Inbox.FirstOrDefault(e => e.Head.Ref is "demo-1" or "demo-2") is { } more)
                    {
                        shell.ConfirmIncomingCommand.Execute(more);
                        PumpUntil(() => shell.HasJustConfirmed, "the line again");
                        shell.OpenSettingsSection("Section.General");
                        Check(!shell.HasJustConfirmed, $"{lang}: the line stayed behind the settings");
                    }
                }
                finally
                {
                    window.Close();
                    Localizer.SetLanguage(Localizer.Chinese);
                }
            }
        });

        Test("undo_a_study_plan_leaves_what_was_changed_unless_it_is_ticked_and_the_list_says_what_happened", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
            {
                var (shell, window, source) = UndoShell(lang);
                try
                {
                    List<CalendarEntry> All() => source.CalendarEntries(DateTime.Today.AddDays(-60), DateTime.Today.AddDays(90)).ToList();
                    var old = All().Select(e => e.Id).ToHashSet();
                    shell.PlanStudyCommand.Execute(null);
                    PumpUntil(() => shell.StudyPlan is { IsOpen: true, CanConfirm: true }, "the plan");
                    shell.StudyPlan.ConfirmCommand.Execute(null);
                    PumpUntil(() => shell.HasJustConfirmed, "the line on the calendar");
                    Pump();
                    var wrote = All().Where(e => !old.Contains(e.Id)).OrderBy(e => e.Date).ThenBy(e => e.Start).ToList();
                    Check(Drawn(window, "CalendarForm").Length > 0, $"{lang}: no form before anything was asked");
                    Check(shell.CurrentPage == NavPage.Calendar && wrote.Count > 2, $"{lang}: {wrote.Count} written, on {shell.CurrentPage}");
                    Check(Drawn(window, "JustConfirmedText").Contains(wrote.Count.ToString(), StringComparison.Ordinal), $"{lang}: the line does not count them: '{Drawn(window, "JustConfirmedText")}'");
                    Stage4Shot(window, "undo-plan-line-" + lang);

                    // one moved by the student since
                    var moved = wrote[1];
                    source.UpdateCalendarEntry(moved.Id, moved.Date, "07:00", "07:30", moved.Title);
                    var line = shell.JustConfirmed!;
                    line.AskCommand.Execute(null);
                    Pump();
                    var n = wrote.Count;
                    Check(line.Question == StudyPlanText.Counted("Undo.Will", n - 1, n - 1, 1) && line.Changed.Count == 1 && line.Changed[0].Text.Contains("07:00–07:30", StringComparison.Ordinal),
                        $"{lang}: the question: '{line.Question}' {string.Join("; ", line.Changed.Select(c => c.Text))}");
                    Stage4Shot(window, "undo-plan-ask-" + lang);
                    // the question takes the form's place; its buttons are inside the window
                    var sure = Shown<Button>(window, "UndoSure").Single();
                    Check(Drawn(window, "CalendarForm").Length == 0 && sure.TranslatePoint(new Avalonia.Point(0, sure.Bounds.Height), window) is { } foot && foot.Y < window.Height - 90,
                        $"{lang}: the buttons are at {sure.TranslatePoint(new Avalonia.Point(0, 0), window)}");
                    line.Changed[0].Chosen = true;
                    Check(line.Question == StudyPlanText.Counted("Undo.WillAll", n, n), $"{lang}: ticked: '{line.Question}'");
                    line.Changed[0].Chosen = false;

                    // another moved while the question stands: the new numbers first, nothing done yet
                    source.UpdateCalendarEntry(wrote[0].Id, wrote[0].Date, "06:00", "06:30", wrote[0].Title);
                    line.SureCommand.Execute(null);
                    Pump();
                    Check(All().Count(e => !old.Contains(e.Id)) == n && line.Question == StudyPlanText.Counted("Undo.Will", n - 2, n - 2, 2), $"{lang}: changed while asked: '{line.Question}'");
                    line.SureCommand.Execute(null);
                    PumpUntil(() => line.HasOutcome, "the end");
                    Pump();
                    var left = All().Where(e => !old.Contains(e.Id)).Select(e => e.Id).ToHashSet();
                    Check(Drawn(window, "CalendarForm").Length > 0, $"{lang}: the form did not come back");
                    Check(!shell.Calendar.HasMessage, $"{lang}: it still says '{shell.Calendar.Message}'");
                    Check(left.SetEquals([wrote[0].Id, wrote[1].Id]) && line.Outcome == StudyPlanText.Counted("Undo.DoneLeft", n - 2, n - 2, 2), $"{lang}: '{line.Outcome}', {left.Count} left");

                    // the list under To confirm: this group, partly undone, no button
                    shell.Navigate(NavPage.Inbox);
                    shell.ConfirmedOpen = true;
                    Pump();
                    Check(shell.ConfirmedGroups is [{ ShowAsk: false }] && Drawn(window, "ConfirmedTitle").StartsWith(Localizer.Get("Plan.Inbox.Tag"), StringComparison.Ordinal)
                          && Drawn(window, "ConfirmedWhen").Contains(Localizer.Get("Undo.UndoneAt.Some").Replace("{0}", string.Empty).Trim(), StringComparison.Ordinal) && Drawn(window, "ConfirmedUndo").Length == 0,
                        $"{lang}: the list: '{Drawn(window, "ConfirmedTitle")}' '{Drawn(window, "ConfirmedWhen")}' [{Drawn(window, "ConfirmedUndo")}]");
                }
                finally
                {
                    window.Close();
                    Localizer.SetLanguage(Localizer.Chinese);
                }
            }
        });

        Test("undo_the_list_under_to_confirm_is_there_after_a_restart", (_, _) =>
        {
            // the program has just started: nothing was confirmed or read yet
            var shell = new ShellViewModel(new RecordingSource { WrittenGroups = { "confirmed yesterday" } }, () => DateTime.Today.AddHours(9));
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.Navigate(NavPage.Inbox);
                Pump();
                Check(shell.ConfirmedGroups is [{ Reference: "confirmed yesterday" }] && Find<Button>(window, "ConfirmedToggle").IsEffectivelyVisible, "what was confirmed before the restart cannot be undone");
            }
            finally
            {
                window.Close();
            }
        });

        Test("undo_the_list_under_to_confirm_is_folded_undoes_a_group_and_follows_the_language", (_, _) =>
        {
            var (shell, window, source) = UndoShell(Localizer.Chinese);
            try
            {
                shell.Navigate(NavPage.Inbox);
                Check(!shell.HasConfirmedGroups && !window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "ConfirmedToggle" && b.IsEffectivelyVisible), "a list with nothing in it");
                foreach (var reference in new[] { "demo-1", "demo-2" })
                {
                    shell.ConfirmIncomingCommand.Execute(shell.Inbox.First(e => e.Head.Ref == reference));
                    PumpUntil(() => shell.JustConfirmed?.Reference == reference, "the line for " + reference);
                }

                Pump();
                Check(shell.ConfirmedGroups.Select(g => g.Reference).SequenceEqual(["demo-2", "demo-1"]) && Drawn(window, "ConfirmedList").Length == 0, "not folded, or not newest first");
                shell.ToggleConfirmedCommand.Execute(null);
                Pump();
                Check(Drawn(window, "ConfirmedUndo") == "撤销这一组|撤销这一组", $"the buttons: {Drawn(window, "ConfirmedUndo")}");
                Stage4Shot(window, "undo-list-zh");
                shell.SetLanguageCommand.Execute(Localizer.English);
                Pump();
                Check(shell.ConfirmedHeader == "Recently confirmed: 2" && Drawn(window, "ConfirmedUndo") == "Undo this group|Undo this group" && Drawn(window, "ConfirmedWhen").StartsWith("Confirmed ", StringComparison.Ordinal)
                      && Drawn(window, "JustConfirmedText").StartsWith("Confirmed: ", StringComparison.Ordinal), $"in English: '{shell.ConfirmedHeader}' '{Drawn(window, "ConfirmedWhen")}' '{Drawn(window, "JustConfirmedText")}'");
                Stage4Shot(window, "undo-list-en");

                // undone from the list: the line above for the same group has no button either
                var row = shell.ConfirmedGroups[0];
                row.AskCommand.Execute(null);
                row.SureCommand.Execute(null);
                PumpUntil(() => row.HasOutcome, "the end");
                Pump();
                Check(ReferenceEquals(shell.ConfirmedGroups[0], row) && !row.ShowAsk && row.When.Contains("Undone ", StringComparison.Ordinal) && row.Outcome == "1 item undone.", $"the row: '{row.When}' '{row.Outcome}'");
                Check(shell.JustConfirmed is not { ShowAsk: true }, "the line above still offers to undo it");
                Check(shell.ConfirmedGroups[1].ShowAsk, "the other group lost its button");

                // what it wrote deleted by hand: nothing to undo, said when asked, and no button once read again
                var other = shell.ConfirmedGroups[1];
                foreach (var e in source.CalendarEntries(DateTime.Today.AddDays(-60), DateTime.Today.AddDays(90)).ToList()) source.DeleteCalendarEntry(e.Id);
                other.AskCommand.Execute(null);
                Check(!other.Asking && other.Outcome == Localizer.Get("Undo.Nothing"), $"with nothing left: '{other.Outcome}'");
                shell.ReloadBoards();
                Check(!other.ShowAsk, "it still offers to undo what is not there");
            }
            finally
            {
                window.Close();
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("undo_on_a_card_in_the_conversation_turns_it_to_undone_in_every_answer", (_, _) =>
        {
            try
            {
                foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
                {
                    Localizer.SetLanguage(lang);
                    var source = new RecordingSource { Undoable = true };
                    source.ExtraRows.Add(ChatRow("c1", "ABC123 小组讨论", $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–15:00"));
                    source.NextReply = new AssistantReply("ok", []) { Cards = ["c1"] };
                    var (shell, window) = OpenChat(source);
                    try
                    {
                        AskAndWait(shell, "one");
                        AskAndWait(shell, "two"); // the same card under a second answer
                        var cards = shell.Chat.SelectMany(m => m.Cards).ToList();
                        Check(cards.Count == 2 && cards.All(c => !c.HasUndo) && Shown<Button>(window, "ChatCardUndo").Count == 0, $"{lang}: an undo before it was confirmed");
                        cards[1].ConfirmCommand.Execute(null);
                        PumpUntil(() => cards.All(c => c is { IsWritten: true, HasUndo: true }), "written, with the button");
                        Pump();
                        Check(!shell.HasJustConfirmed, $"{lang}: the page repeats what the card says");
                        Check(Shown<Button>(window, "ChatCardUndo") is { Count: > 0 } shown && shown.All(b => b.Content as string == Localizer.Get("Undo.Ask")), $"{lang}: no button on the card");
                        Stage4Shot(window, "undo-card-" + lang);
                        cards[1].Undo!.AskCommand.Execute(null);
                        Pump();
                        Check(Drawn(window, "UndoQuestionText") == StudyPlanText.Counted("Undo.WillAll", 1, 1), $"{lang}: '{Drawn(window, "UndoQuestionText")}'");
                        Stage4Shot(window, "undo-card-ask-" + lang);
                        cards[1].Undo!.SureCommand.Execute(null);
                        PumpUntil(() => cards.All(c => c.IsUndone), "both cards undone");
                        Pump();
                        Check(source.Undone.SequenceEqual(["c1"]) && cards.All(c => !c.HasUndo) && Shown<TextBlock>(window, "ChatCardUndone").All(t => t.Text == Localizer.Get("Chat.Card.Undone"))
                              && Shown<TextBlock>(window, "ChatCardUndone").Count > 0 && Shown<Button>(window, "ChatCardGoCalendar").Count == 0, $"{lang}: after it: {string.Join(",", source.Undone)}");
                        // a card that holds more than one entry, taken back in part: it is still written, and says what stayed
                        source.ExtraRows.Add(ChatRow("c2", "ABC123 Lab", $"{WhenText.Date(DateTime.Today.AddDays(3))} 14:00–15:00"));
                        source.NextReply = new AssistantReply("ok", []) { Cards = ["c2"] };
                        source.KeptOf["c2"] = 1;
                        var partly = AskAndWait(shell, "three").Cards.Single();
                        partly.ConfirmCommand.Execute(null);
                        PumpUntil(() => partly is { IsWritten: true, HasUndo: true }, "the third, with the button");
                        partly.Undo!.AskCommand.Execute(null);
                        partly.Undo.SureCommand.Execute(null);
                        PumpUntil(() => partly.Undo is { HasOutcome: true, ShowAsk: false }, "what stayed");
                        Pump();
                        Check(partly.IsWritten && Drawn(window, "UndoOutcome") == StudyPlanText.Counted("Undo.DoneLeft", 1, 1, 1) && Shown<Button>(window, "ChatCardUndo").Count == 0,
                            $"{lang}: in part: '{Drawn(window, "UndoOutcome")}'");
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("undo_on_a_task_card_in_the_conversation_stands_beside_go_to_tasks", (_, _) =>
        {
            try
            {
                foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
                {
                    Localizer.SetLanguage(lang);
                    var source = new RecordingSource { Undoable = true, Draft = new PendingDraft("CST334 essay", null, "", "", "", DateTime.Today.AddDays(4), HasEvent: false, HasTask: true) };
                    source.ExtraRows.Add(new CardItem("CST334 essay", string.Empty, "From the chat") { Ref = "t1", Heading = "CST334 essay" });
                    source.NextReply = new AssistantReply("ok", []) { Cards = ["t1"] };
                    var (shell, window) = OpenChat(source);
                    try
                    {
                        var card = AskAndWait(shell, "add the CST334 essay").Cards.Single();
                        card.ConfirmCommand.Execute(null);
                        PumpUntil(() => card is { IsTaskWritten: true, HasUndo: true }, "written, with the button");
                        Pump();
                        Check(Shown<Button>(window, "ChatCardTaskUndo") is [{ } undo] && undo.Content as string == Localizer.Get("Undo.Ask") && Shown<Button>(window, "ChatCardGoTasks").Count == 1
                              && Shown<Button>(window, "ChatCardUndo").Count == 0, $"{lang}: no button to take the task back");
                        Stage4Shot(window, "undo-task-card-" + lang);
                        card.Undo!.AskCommand.Execute(null);
                        card.Undo.SureCommand.Execute(null);
                        PumpUntil(() => card.IsUndone, "the task card undone");
                        Pump();
                        Check(source.Undone.SequenceEqual(["t1"]) && Shown<Button>(window, "ChatCardGoTasks").Count == 0 && Shown<TextBlock>(window, "ChatCardUndone").Count == 1, $"{lang}: after it");
                    }
                    finally
                    {
                        window.Close();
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

/// <summary>4-3: a card in the conversation that was confirmed here can be undone.</summary>
internal sealed partial class RecordingSource
{
    public bool Undoable { get; set; }

    public List<string> Undone { get; } = [];

    /// <summary>How many of a card's entries an undo leaves in place.</summary>
    public Dictionary<string, int> KeptOf { get; } = [];

    public UndoFacts UndoFactsOf(string reference) => Undone.Contains(reference) ? UndoFacts.None : new UndoFacts(true, 1, []);

    public UndoEnded UndoGroup(string reference, IReadOnlyCollection<int> also)
    {
        Undone.Add(reference);
        return new UndoEnded(true, 1, KeptOf.GetValueOrDefault(reference));
    }

    /// <summary>12-24: groups written from a panel of their own (a course plan, a timetable), not from a card.</summary>
    public List<string> WrittenGroups { get; } = [];

    public IReadOnlyList<ConfirmedGroup> ConfirmedGroups() =>
        WrittenGroups.Concat(Undoable ? Confirmed.Select(c => c.Ref!) : []).Distinct()
            .Select(id => new ConfirmedGroup(id, id, 1, DateTime.Now, !Undone.Contains(id), Undone.Contains(id) ? DateTime.Now : null, KeptOf.ContainsKey(id) && Undone.Contains(id))).ToList();
}
