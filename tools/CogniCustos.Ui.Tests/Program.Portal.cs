using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// The school portal (plan section 十.3; part C of the portal work order): the settings card's states and its one
/// filled button, the read's progress, result and problems, the reload after a read and after a decision (F1),
/// the portal cards in To confirm, the download (F6), the sign-out (F7b) and the reading record (F8). Driven
/// through <see cref="RecordingSource"/> (every portal answer is set by the test) and through the demo portal.
/// Not covered here: the automatic read and the prompt card (F12, F15: not built in this round) and anything
/// that needs F3/F4/F9/F13/F14.
/// </summary>
internal static partial class Program
{
    private const string PortalSeed = "https://elearning.example.edu/my/";
    private const string PortalSuggested = "https://elearning.example.edu/my/?suggested";

    private static void PortalTests()
    {
        Test("portal_settings_card_reads_as_designed", (vm, w) =>
        {
            vm.OpenSettingsSection("Section.Portal");
            Pump();
            var section = PortalSection(w);
            Check(section.IsEffectivelyVisible && vm.Settings.ShowPortal, "the portal section is not on screen");
            Check(vm.Settings.SelectedTitle == "School portal", $"the section is not called School portal: {vm.Settings.SelectedTitle}");

            // the name shows once (the card title); the card starts with its lead
            var content = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "SettingsContent");
            var names = content.GetVisualDescendants().OfType<TextBlock>()
                .Count(t => t.IsEffectivelyVisible && t.Text == vm.Settings.SelectedTitle);
            Check(names == 1, $"the section's name shows {names} times");
            Check(Find<TextBlock>(w, "PortalLead").Text == Localizer.Get("Settings.Portal.Note"), "the lead is not the first line");

            // three steps, a dot each, joined by a line; the demo starts signed out with its address saved
            Check(StepDots(w) == "dnt", $"the dots should read done, now, to come: {StepDots(w)}");
            Check(Find<Border>(w, "PortalDot1").GetVisualDescendants().OfType<TextBlock>()
                    .Any(t => t.IsEffectivelyVisible && t.Text == Avalonia.Application.Current!.FindResource("GlyphCheck") as string),
                "a finished step does not show a tick");
            Check(section.GetVisualDescendants().OfType<Border>().Any(b => b.Classes.Contains("stepLine") && b.IsEffectivelyVisible),
                "the dots are not joined by a line");
            Check(section.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).All(t => t.FontSize >= 11),
                "the portal card has text under 11");

            // nothing on the card claims the sign-in lives in memory only (the sign-in window keeps a folder)
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                vm.SetLanguageCommand.Execute(language);
                Pump();
                var texts = VisibleTexts(PortalSection(w));
                Check(!texts.Any(t => t.Contains("memory", StringComparison.OrdinalIgnoreCase) || t.Contains("内存", StringComparison.Ordinal)),
                    $"{language}: the card still says the sign-in is in memory only");
                Check(!texts.Any(t => t == "门户站点" || t == "Portal site"), $"{language}: the old header is still there");
            }
        });

        Test("portal_settings_has_one_primary_button_in_each_state", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(seed: string.Empty, login: PortalLoginState.SignedOut) };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();

                void Expect(string state, string? name, string? label, string dots)
                {
                    var filled = PortalFilled(window);
                    if (name is null)
                    {
                        Check(filled.Count == 0, $"{state}: no button should be filled, got {Names(filled)}");
                    }
                    else
                    {
                        Check(filled.Count == 1 && filled[0].Name == name, $"{state}: only {name} should be filled, got {Names(filled)}");
                        Check(label is null || (filled[0].Content as string) == label, $"{state}: the filled button says {filled[0].Content}");
                    }

                    Check(StepDots(window) == dots, $"{state}: the dots read {StepDots(window)}, expected {dots}");
                }

                // no address: 保存; the box starts from the suggested address; sign-in and read wait for it
                Expect("no address", "PortalSave", Localizer.Get("Settings.Portal.SaveSeed"), "ntt");
                Check(shell.Settings.Portal.Seed == PortalSuggested, $"the box does not start from the suggested address: {shell.Settings.Portal.Seed}");
                Check(!Find<Button>(window, "PortalSignIn").IsEffectivelyEnabled && !Find<Button>(window, "PortalRead").IsEffectivelyEnabled,
                    "sign-in or read can be pressed before an address is saved");

                // signed out: 登录门户
                source.Portal = PortalStatusOf(login: PortalLoginState.SignedOut);
                shell.RefreshPortalStatus();
                Pump();
                Expect("signed out", "PortalSignIn", Localizer.Get("Portal.SignIn"), "dnt");
                Check(!Find<Button>(window, "PortalRead").IsEffectivelyEnabled, "read can be pressed while signed out");
                Check(Find<Border>(window, "PortalLoginChip").GetVisualDescendants().OfType<TextBlock>().Single().Text == Localizer.Get("Portal.State.SignedOut"),
                    "the chip does not say signed out");

                // signed in: 读取一次; 重新登录 is the outlined one
                source.Portal = PortalStatusOf(login: PortalLoginState.SignedIn);
                shell.RefreshPortalStatus();
                Pump();
                Expect("signed in", "PortalRead", Localizer.Get("Portal.ReadOnce"), "ddn");
                var signIn = Find<Button>(window, "PortalSignIn");
                Check(signIn.IsEffectivelyEnabled && (signIn.Content as string) == Localizer.Get("Portal.SignInAgain"),
                    "signed in, the sign-in button must be the outlined 重新登录");
                Check(Find<Border>(window, "PortalLoginChip").Classes.Contains("on"), "the signed-in chip is not green");
                Check(Find<Border>(window, "PortalLoginChip").GetVisualDescendants().OfType<TextBlock>().Single().Text ==
                      string.Format(Localizer.Get("Portal.State.SignedIn"), PortalText.When(DateTime.Today.AddHours(14).AddMinutes(2))),
                    "the chip does not say when the sign-in happened");

                // reading: nothing filled; 取消 is outlined beside the progress
                var gate = new TaskCompletionSource<PortalReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                source.ReadGate = gate;
                Find<Button>(window, "PortalRead").Command!.Execute(null);
                Pump();
                Expect("reading", null, null, "ddn");
                var cancel = Find<Button>(window, "PortalCancel");
                Check(cancel.IsEffectivelyVisible && cancel.IsEffectivelyEnabled && !cancel.Classes.Contains("filled"),
                    "取消 is not an outlined button beside the progress");
                Check(!Find<Button>(window, "PortalRead").IsEffectivelyVisible, "the read button stays while reading");
                Check(!Find<Button>(window, "PortalSignIn").IsEffectivelyEnabled, "a sign-in can start while reading");

                // done
                gate.SetResult(PortalRead(fresh: 2, changed: 1));
                PumpUntil(() => !shell.PortalReading && shell.Settings.Portal.Result is not null, "the read to end");
                Expect("done", "PortalRead", Localizer.Get("Portal.ReadOnce"), "ddn");

                // expired: the amber chip and 重新登录 filled; reading waits for it
                source.ReadGate = null;
                source.NextRead = PortalRead(problem: PortalProblem.Expired, next: PortalNextStep.SignIn);
                Find<Button>(window, "PortalRead").Command!.Execute(null);
                PumpUntil(() => !shell.PortalReading && shell.Settings.Portal.HasError, "the expired read to end");
                Expect("expired", "PortalSignIn", Localizer.Get("Portal.SignInAgain"), "dnt");
                Check(Find<Border>(window, "PortalLoginChip").Classes.Contains("expired"), "an expired sign-in is not amber");
                Check(Find<TextBlock>(window, "PortalError").Text == Localizer.Get("Portal.Error.Expired"), "the expiry is not said in one sentence");

                // offline: 再试一次 in the place of 读取一次
                source.Portal = PortalStatusOf(login: PortalLoginState.SignedIn);
                source.NextRead = PortalRead(problem: PortalProblem.Offline, next: PortalNextStep.Retry);
                Find<Button>(window, "PortalRead").Command!.Execute(null);
                PumpUntil(() => !shell.PortalReading && shell.Settings.Portal.HasError, "the offline read to end");
                Expect("offline", "PortalRead", Localizer.Get("Portal.Retry"), "ddn");
                Check(source.PortalReads == 3, $"expected 3 reads, the source saw {source.PortalReads}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_reading_shows_progress_and_cancel", (_, _) =>
        {
            var source = new RecordingSource
            {
                Portal = PortalStatusOf(login: PortalLoginState.SignedIn),
                ReadGate = new TaskCompletionSource<PortalReadResult>(TaskCreationOptions.RunContinuationsAsynchronously),
            };
            source.ProgressToReport.Add(new PortalReadProgress(5, 24));
            source.NextReadRows.Add(PortalCard("pc-late", PortalCardKind.NewDeadline, "Essay 9", due: InDays(3)));
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                var before = shell.Inbox.Count;
                Find<Button>(window, "PortalRead").Command!.Execute(null);
                Pump();
                Check(shell.PortalReading && Find<StackPanel>(window, "PortalProgress").IsEffectivelyVisible, "the progress does not show");
                Check(Find<TextBlock>(window, "PortalProgressText").Text == string.Format(Localizer.Get("Portal.Progress"), 5, 24),
                    $"the progress line is wrong: {Find<TextBlock>(window, "PortalProgressText").Text}");
                var fill = Find<Border>(window, "PortalProgressFill");
                // layout rounds to whole pixels
                Check(Math.Abs(fill.Bounds.Width - PortalViewModel.BarWidth * 5 / 24) < 1.5, $"the bar is {fill.Bounds.Width:0.#} wide for 5 of 24 pages");

                // one read at a time: the Inbox button says so and asks for nothing
                shell.Navigate(NavPage.Inbox);
                Pump();
                shell.ReadPortalCommand.Execute(null);
                Pump();
                Check(source.PortalReads == 1 && shell.Toast == Localizer.Get("Portal.Error.Busy"), $"a second read started or was not refused: {shell.Toast}");

                // 取消: the source's token is cancelled, nothing is staged, one sentence says so
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                Find<Button>(window, "PortalCancel").Command!.Execute(null);
                PumpUntil(() => !shell.PortalReading, "the cancelled read to end");
                Check(source.ReadCancelled, "the source's token was not cancelled");
                Check(shell.Settings.Portal.ErrorText == Localizer.Get("Portal.Error.Cancelled") && Find<TextBlock>(window, "PortalError").IsEffectivelyVisible,
                    $"the cancel is not said in one sentence: {shell.Settings.Portal.ErrorText}");
                Check(shell.Inbox.Count == before, "a cancelled read added cards");
                Check(!Find<StackPanel>(window, "PortalProgress").IsEffectivelyVisible && Find<Button>(window, "PortalRead").IsEffectivelyVisible,
                    "the progress stayed after the cancel");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_read_shows_new_cards_and_badge_without_another_action", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn), NextRead = PortalRead(fresh: 1, files: 1) };
            var (shell, window) = PortalShell(source);
            try
            {
                var inbox = shell.NavAi.Single(i => i.Page == NavPage.Inbox);
                var before = shell.Inbox.Count;
                Check(inbox.Badge == before, "the badge does not start from the pending entries");

                // the source stages two cards while it reads; the shell is told nothing else
                source.NextReadRows.Add(PortalCard("pc-1", PortalCardKind.NewDeadline, "Essay 1", due: InDays(4), dueTime: "23:59"));
                source.NextReadRows.Add(PortalCard("pc-2", PortalCardKind.File, "Course Planner.pdf"));
                var reads = source.PendingReads;
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the read to end");
                Check(source.PendingReads > reads, "the pending card was not read again after the read");
                Check(shell.Inbox.Count == before + 2 && shell.PendingCount == before + 2, $"the inbox has {shell.Inbox.Count} entries after the read, expected {before + 2}");
                Check(inbox.Badge == before + 2, $"the badge is {inbox.Badge} after the read, expected {before + 2}");
                Check(shell.Inbox.Take(2).All(e => e.IsPortal), "the new cards are not the portal's");

                // a read that throws still shows what was staged, and says one sentence
                source.NextRead = null;
                source.PortalRows.Insert(0, PortalCard("pc-3", PortalCardKind.Gone, "Reading Log 1"));
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the failed read to end");
                Check(shell.Inbox.Count == before + 3 && inbox.Badge == before + 3, "a failed read did not reload the inbox");
                Check(shell.Settings.Portal.ErrorText == Localizer.Get("Portal.Error.Failed") && shell.Settings.Portal.ReadLabel == Localizer.Get("Portal.Retry"),
                    $"a failed read should say one sentence and offer 再试一次: {shell.Settings.Portal.ErrorText}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_decision_reloads_instead_of_adding_to_today", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            source.PortalRows.Add(PortalCard("pc-new", PortalCardKind.NewDeadline, "Essay 1", due: InDays(4), dueTime: "23:59"));
            source.PortalRows.Add(PortalCard("pc-gone", PortalCardKind.Gone, "Reading Log 1"));
            source.PortalRows.Add(PortalCard("pc-quiz", PortalCardKind.NewDeadline, "Quiz 2", due: InDays(9)));
            var (shell, window) = PortalShell(source);
            try
            {
                var today = shell.Today.Items.Count;
                var calendar = shell.Cards[0].Items.Count;
                var reads = source.PendingReads;

                // confirm: written by the source, then everything is read again; nothing is made up on the today line
                shell.ConfirmIncomingCommand.Execute(shell.Inbox.Single(e => e.Head.Ref == "pc-new"));
                Pump();
                PumpConfirmation(shell);   // the confirmation runs off the UI thread (TW 3afe9fc)
                Check(source.Confirmed.Any(i => i.Ref == "pc-new"), "the confirmation did not reach the source");
                Check(source.PendingReads > reads, "the boards were not read again after the decision");
                Check(shell.Inbox.All(e => e.Head.Ref != "pc-new"), "the confirmed card is still listed");
                Check(shell.Today.Items.Count == today && shell.Today.Items.All(i => !i.Text.Contains("Essay 1", StringComparison.Ordinal)),
                    "the confirmed card was added to the today line by hand");
                Check(shell.Cards[0].Items.Count == calendar, "the confirmed card was added to the calendar card by hand");

                // archive (the gone card's filled button): the same path, no question
                reads = source.PendingReads;
                shell.ConfirmIncomingCommand.Execute(shell.Inbox.Single(e => e.Head.Ref == "pc-gone"));
                Pump();
                PumpConfirmation(shell);
                Check(!shell.Dialog.IsOpen && source.Confirmed.Any(i => i.Ref == "pc-gone") && source.PendingReads > reads,
                    "archiving did not go straight to the source and reload");
                Check(shell.Today.Items.All(i => !i.Text.Contains("Reading Log 1", StringComparison.Ordinal)), "an archived item reached the today line");

                // 不加入: no dialog (design 03, CS-4), one line in the status, the card leaves through a reload
                reads = source.PendingReads;
                shell.IgnoreIncomingCommand.Execute(shell.Inbox.Single(e => e.Head.Ref == "pc-quiz"));
                Pump();
                Check(!shell.Dialog.IsOpen && shell.Toast == Localizer.Get("Portal.Toast.SetAside"), $"setting a portal card aside asked or said nothing: {shell.Toast}");
                Check(source.Ignored.Any(i => i.Ref == "pc-quiz") && source.PendingReads > reads && shell.Inbox.All(e => e.Head.Ref != "pc-quiz"),
                    "the set-aside card did not leave through a reload");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_submitted_card_asks_whether_the_task_is_done", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
                source.PortalRows.Add(PortalCard("pc-in", PortalCardKind.Submitted, "Essay 1", due: InDays(4), dueTime: "23:59", submission: PortalSubmission.Submitted, activity: "assignment"));
                source.PortalRows.Add(PortalCard("pc-in2", PortalCardKind.Submitted, "Lab Report 3", "DEF204", due: InDays(1), submission: PortalSubmission.Submitted, activity: "assignment"));
                var (shell, window) = PortalShell(source);
                try
                {
                    shell.SetLanguageCommand.Execute(lang);
                    shell.Navigate(NavPage.Inbox);
                    Pump();
                    var card = shell.Inbox.Single(e => e.Head.Ref == "pc-in");
                    Check(card.PortalLine == Localizer.Get("Portal.Line.Submitted") && card.StatusText == Localizer.Get("Portal.Status.Submitted") && !card.HasTimeNote && !card.HasKindChip,
                        $"{lang}: the card says '{card.PortalLine}', '{card.StatusText}', '{card.TimeNote}', '{card.KindChip}'");
                    Check(card.PrimaryLabel == Localizer.Get("Portal.Button.Done") && card.SecondaryLabel == Localizer.Get("Portal.Button.NotDone") && card.SecondaryTip == Localizer.Get("Portal.Tip.NotDone"),
                        $"{lang}: the buttons say '{card.PrimaryLabel}' and '{card.SecondaryLabel}'");
                    var drawn = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && ReferenceEquals(b.DataContext, card)).Select(b => b.Content as string).ToList();
                    Check(drawn.Contains(card.PrimaryLabel) && drawn.Contains(card.SecondaryLabel), $"{lang}: drawn: {string.Join(" | ", drawn)}");

                    shell.IgnoreIncomingCommand.Execute(shell.Inbox.Single(e => e.Head.Ref == "pc-in2"));
                    Pump();
                    Check(!shell.Dialog.IsOpen && shell.Toast == Localizer.Get("Portal.Toast.NotDone") && source.Ignored.Any(i => i.Ref == "pc-in2") && shell.Inbox.All(e => e.Head.Ref != "pc-in2"),
                        $"{lang}: not yet said '{shell.Toast}'");
                    shell.ConfirmIncomingCommand.Execute(shell.Inbox.Single(e => e.Head.Ref == "pc-in"));
                    Pump();
                    PumpConfirmation(shell);
                    Check(source.Confirmed.Any(i => i.Ref == "pc-in") && shell.Inbox.All(e => e.Head.Ref != "pc-in"), $"{lang}: yes did not reach the source");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        Test("portal_result_counts_what_was_handed_in", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn), NextRead = PortalRead(fresh: 1) with { Submitted = 2 } };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the read to end");
                Check(CountBlocks(window) == "1 " + Localizer.Get("Portal.Count.New.One") + "|2 " + Localizer.Get("Portal.Count.Submitted"), $"the numbers read {CountBlocks(window)}");
                Check((Find<Button>(window, "PortalSeeInbox").Content as string) == string.Format(Localizer.Get("Portal.SeeInbox"), 3), "the link leaves them out");
                shell.CloseOverlays();
                shell.Navigate(NavPage.Today);
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the second read to end");
                Check(shell.HasPortalPrompt && shell.PortalPromptParts.Contains(string.Format(Localizer.Get("Portal.Prompt.Part.Submitted"), 2)), $"the prompt card says '{shell.PortalPromptParts}'");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_errors_are_one_sentence_and_at_most_one_button", (_, _) =>
        {
            var en = ReadLanguageFile("en");
            var zh = ReadLanguageFile("zh");
            foreach (var problem in Enum.GetValues<PortalProblem>().Where(p => p != PortalProblem.None))
            {
                var key = "Portal.Error." + problem;
                Check(en.ContainsKey(key) && zh.ContainsKey(key), $"{problem} has no sentence ({key})");
                foreach (var (language, text) in new[] { ("en", en[key]), ("zh", zh[key]) })
                {
                    Check(!text.Contains('\n') && (text.EndsWith('。') || text.EndsWith('.')), $"{language} {key} is not one finished line: {text}");
                    Check(!Regex.IsMatch(text, "HTTP|http|Exception|#\\d|cookie", RegexOptions.IgnoreCase), $"{language} {key} carries technical words: {text}");
                }
            }

            // what the bridge maps each read problem to (work order §2.9), and the one button it then offers
            var reads = new (PortalProblem Problem, PortalNextStep Next, string? Filled)[]
            {
                (PortalProblem.NoSeed, PortalNextStep.SaveSeed, "PortalSave"),
                (PortalProblem.NotSignedIn, PortalNextStep.SignIn, "PortalSignIn"),
                (PortalProblem.Expired, PortalNextStep.SignIn, "PortalSignIn"),
                (PortalProblem.Offline, PortalNextStep.Retry, "PortalRead"),
                (PortalProblem.NotAllowed, PortalNextStep.SignIn, "PortalSignIn"),
                (PortalProblem.PageNotRecognised, PortalNextStep.None, "PortalRead"),
                (PortalProblem.Busy, PortalNextStep.None, "PortalRead"),
                (PortalProblem.Cancelled, PortalNextStep.None, "PortalRead"),
                (PortalProblem.Failed, PortalNextStep.Retry, "PortalRead"),
                (PortalProblem.NotAvailable, PortalNextStep.None, "PortalRead"),
            };
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                foreach (var (problem, next, filled) in reads)
                {
                    source.Portal = PortalStatusOf(login: PortalLoginState.SignedIn);
                    shell.RefreshPortalStatus();
                    source.NextRead = PortalRead(problem: problem, next: next);
                    _ = shell.ReadPortalAsync();
                    PumpUntil(() => !shell.PortalReading, $"the {problem} read to end");
                    var error = Find<TextBlock>(window, "PortalError");
                    Check(error.IsEffectivelyVisible && error.Text == Localizer.Get("Portal.Error." + problem), $"{problem}: the card says '{error.Text}'");
                    var buttons = PortalFilled(window);
                    Check(buttons.Count == 1 && buttons[0].Name == filled, $"{problem}: expected {filled} as the one filled button, got {Names(buttons)}");
                    Check(!Find<WrapPanel>(window, "PortalResult").IsEffectivelyVisible && !Find<TextBlock>(window, "PortalNoChange").IsEffectivelyVisible,
                        $"{problem}: numbers or the no-change line show next to the problem");
                }

                // the PageNotRecognised sentence promises nothing about existing tasks (decision 7)
                Check(!zh["Portal.Error.PageNotRecognised"].Contains("不会改动", StringComparison.Ordinal), "the unrecognised sentence still promises no change");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        // design 25, T7: the counts that have a .One key read right in English for one and for two
        Test("english_counts_read_right_for_one", (_, _) =>
        {
            var was = Localizer.Current;
            Localizer.SetLanguage(Localizer.English);
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn), NextRead = PortalRead(fresh: 1, files: 2) };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.ApplyLanguage(Localizer.English);
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the read to end");
                Check(CountBlocks(window) == "1 new deadline|2 course files", $"one deadline, two files read {CountBlocks(window)}");

                source.NextRead = PortalRead(fresh: 2, files: 1);
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the second read to end");
                Check(CountBlocks(window) == "2 new deadlines|1 course file", $"two deadlines, one file read {CountBlocks(window)}");
            }
            finally
            {
                window.Close();
                Pump();
                Localizer.SetLanguage(was);
            }
        });

        Test("portal_result_shows_counts_or_the_no_change_sentence", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn), NextRead = PortalRead(fresh: 2, changed: 1, files: 1, gone: 1) };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the read to end");
                Check(CountBlocks(window) == "2 " + Localizer.Get("Portal.Count.New") + "|1 " + Localizer.Get("Portal.Count.Changed") + "|1 "
                      + Localizer.Get("Portal.Count.Files.One") + "|1 " + Localizer.Get("Portal.Count.Gone"), $"the numbers read {CountBlocks(window)}");
                var see = Find<Button>(window, "PortalSeeInbox");
                Check(see.IsEffectivelyVisible && (see.Content as string) == string.Format(Localizer.Get("Portal.SeeInbox"), 5), $"the link says {see.Content}");
                Check(window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("countBlock") && b.IsEffectivelyVisible)
                        .All(b => b.GetVisualDescendants().OfType<TextBlock>().First().FontWeight >= FontWeight.Bold),
                    "the numbers are not bold");
                Check(!Find<TextBlock>(window, "PortalNoChange").IsEffectivelyVisible && !Find<TextBlock>(window, "PortalError").IsEffectivelyVisible,
                    "a sentence shows beside the numbers");

                // zero numbers are left out
                source.NextRead = PortalRead(fresh: 1, gone: 1);
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the second read to end");
                Check(CountBlocks(window) == "1 " + Localizer.Get("Portal.Count.New.One") + "|1 " + Localizer.Get("Portal.Count.Gone"), $"zero numbers are shown: {CountBlocks(window)}");

                // part of the pages missing: the numbers and one more sentence
                source.NextRead = PortalRead(fresh: 1, problem: PortalProblem.Partial, missed: 2);
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the partial read to end");
                Check(Find<TextBlock>(window, "PortalPartial").IsEffectivelyVisible && Find<TextBlock>(window, "PortalPartial").Text == string.Format(Localizer.Get("Portal.Partial"), 2),
                    "a partial read does not say how many pages were missed");
                Check(CountBlocks(window).Length > 0, "a partial read hides its numbers");

                // nothing new: one sentence with the number of items the portal lists, no link
                source.NextRead = PortalRead(events: 6);
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the no-change read to end");
                Check(Find<TextBlock>(window, "PortalNoChange").IsEffectivelyVisible && Find<TextBlock>(window, "PortalNoChange").Text == string.Format(Localizer.Get("Portal.NoChange"), 6),
                    "nothing new is not said in one sentence");
                Check(CountBlocks(window).Length == 0 && !Find<Button>(window, "PortalSeeInbox").IsEffectivelyVisible, "numbers or the link show when nothing changed");

                // the link leads to To confirm
                source.NextRead = PortalRead(fresh: 1);
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the last read to end");
                Find<Button>(window, "PortalSeeInbox").Command!.Execute(null);
                Pump();
                Check(shell.IsInboxPage && !shell.SettingsOpen, "the link does not open To confirm");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_sign_in_and_address_are_said_in_one_sentence", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(seed: string.Empty, login: PortalLoginState.SignedOut) };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                var portal = shell.Settings.Portal;

                // a refused address: the source's sentence, nothing saved
                source.SeedRefusal = Localizer.Get("Portal.Error.BadAddress");
                portal.Seed = "elearning";
                Find<Button>(window, "PortalSave").Command!.Execute(null);
                Pump();
                Check(source.SavedSeeds.Count == 0 && Find<TextBlock>(window, "PortalSeedMessage").Text == Localizer.Get("Portal.Error.BadAddress"),
                    "a refused address is not said");
                Check(!Find<TextBlock>(window, "PortalSaved").IsEffectivelyVisible, "已保存 shows for a refused address");

                // saved: 已保存 while the box shows it; typing something else takes it away
                source.SeedRefusal = null;
                portal.Seed = PortalSeed;
                Find<Button>(window, "PortalSave").Command!.Execute(null);
                Pump();
                Check(source.SavedSeeds.SequenceEqual([PortalSeed]) && Find<TextBlock>(window, "PortalSaved").IsEffectivelyVisible, "a saved address is not marked 已保存");
                Check(StepDots(window) == "dnt" && PortalFilled(window).Single().Name == "PortalSignIn", "after saving, signing in is not the next step");
                portal.Seed = PortalSeed + "x";
                Pump();
                Check(!Find<TextBlock>(window, "PortalSaved").IsEffectivelyVisible, "已保存 stays while the box shows another address");
                portal.Seed = PortalSeed;

                // sign-in: closed before it finished, then done
                source.NextSignIn = new PortalSignInResult(PortalSignInOutcome.Closed);
                Find<Button>(window, "PortalSignIn").Command!.Execute(null);
                Pump();
                Check(Find<TextBlock>(window, "PortalActionMessage").Text == Localizer.Get("Portal.SignIn.Closed") && !portal.IsSignedIn,
                    "a closed sign-in window is not said");
                source.NextSignIn = new PortalSignInResult(PortalSignInOutcome.SignedIn, DateTime.Today.AddHours(9));
                Find<Button>(window, "PortalSignIn").Command!.Execute(null);
                Pump();
                Check(source.SignIns == 2 && portal.IsSignedIn && Find<TextBlock>(window, "PortalActionMessage").Text == Localizer.Get("Portal.SignIn.Ok"),
                    "a finished sign-in is not shown");
                Check(StepDots(window) == "ddn" && PortalFilled(window).Single().Name == "PortalRead", "after signing in, reading is not the next step");

                // an expired read asks for a sign-in; signing in again clears the sentence and reading is next
                source.NextRead = PortalRead(problem: PortalProblem.Expired, next: PortalNextStep.SignIn);
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the expired read to end");
                Check(PortalFilled(window).Single().Name == "PortalSignIn", "an expired read does not make 重新登录 the filled button");
                Find<Button>(window, "PortalSignIn").Command!.Execute(null);
                Pump();
                Check(!portal.HasError && PortalFilled(window).Single().Name == "PortalRead", "signing in again did not clear the expiry");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_sign_out_link_shows_with_browser_data_and_asks_once", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedOut) with { HasBrowserData = false } };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                var link = Find<Button>(window, "PortalSignOut");
                Check(!link.IsEffectivelyVisible, "the sign-out link shows with nothing to clear");

                // after a restart the session is gone but the browser folder is not: the link is there
                source.Portal = source.Portal with { HasBrowserData = true };
                shell.RefreshPortalStatus();
                Pump();
                Check(link.IsEffectivelyVisible, "the sign-out link is missing while the browser folder exists");

                source.Portal = PortalStatusOf(login: PortalLoginState.SignedIn);
                shell.RefreshPortalStatus();
                Pump();
                // since 12-06 (real portal check) an outlined red button, still never the filled one
                Check(link.IsEffectivelyVisible && link.Classes.Contains("dangerOutline") && !link.Classes.Contains("filled"), "signed in, sign out is not the outlined red button");

                // it asks once; cancel keeps everything
                link.Command!.Execute(null);
                Pump();
                Check(shell.Dialog.Kind == DialogKind.PortalSignOut && shell.Dialog.Title == Localizer.Get("Portal.SignOut.Title")
                      && shell.Dialog.Body == Localizer.Get("Portal.SignOut.Body") && shell.Dialog.ShowBody, "sign-out does not ask with its own words");
                Check(source.SignOuts == 0, "sign-out ran before the answer");
                var yes = shell.Dialog.Buttons.Single(b => b.Text == Localizer.Get("Portal.SignOut.Yes"));
                Check(yes.Danger && !yes.IsFilled, "deleting the sign-in data is not a red button");
                shell.Dialog.CancelCommand.Execute(null);
                Pump();
                Check(!shell.Dialog.IsOpen && source.SignOuts == 0, "cancel signed out");

                // yes: cleared, said in one sentence, the link goes with the data
                link.Command!.Execute(null);
                Pump();
                PortalPress(shell, "Portal.SignOut.Yes");
                Check(source.SignOuts == 1 && !shell.Dialog.IsOpen, "the second press did not sign out");
                Check(Find<TextBlock>(window, "PortalActionMessage").Text == Localizer.Get("Portal.SignOut.Done"), "the sign-out is not said");
                Check(!link.IsEffectivelyVisible && !shell.Settings.Portal.IsSignedIn, "the link stayed after the data was cleared");

                // the folder in use: deleted at the next start, and the link stays meanwhile
                source.Portal = PortalStatusOf(login: PortalLoginState.SignedIn);
                source.NextSignOut = new PortalSignOutResult(PortalSignOutOutcome.ClearedAfterRestart);
                shell.RefreshPortalStatus();
                Pump();
                link.Command!.Execute(null);
                Pump();
                PortalPress(shell, "Portal.SignOut.Yes");
                Check(Find<TextBlock>(window, "PortalActionMessage").Text == Localizer.Get("Portal.SignOut.Later") && link.IsEffectivelyVisible,
                    "a folder in use is not said, or the link went");

                // the sign-in window open: refused in one sentence
                source.NextSignOut = new PortalSignOutResult(PortalSignOutOutcome.WindowOpen);
                link.Command!.Execute(null);
                Pump();
                PortalPress(shell, "Portal.SignOut.Yes");
                Check(Find<TextBlock>(window, "PortalActionMessage").Text == Localizer.Get("Portal.Error.WindowOpen"), "an open sign-in window is not said");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("privacy_section_lists_portal_requests_below_the_outbound_record", (vm, w) =>
        {
            // the demo: its outbound record and yesterday's read of the made-up portal
            vm.OpenSettingsSection("Section.Privacy");
            Pump();
            var privacy = vm.Settings.Privacy;
            Check(privacy.HasPortalRecords && privacy.PortalRecords.Count == 11, $"expected the demo's 11 portal rows (Z1 added a refused one), got {privacy.PortalRecords.Count}");
            Check(privacy.PortalRecords.Select(r => r.Row.At).SequenceEqual(privacy.PortalRecords.Select(r => r.Row.At).OrderByDescending(t => t)),
                "the portal record is not newest first");
            var section = w.GetVisualDescendants().OfType<ScrollViewer>().First(v => v.Name == "PrivacySection");
            var outbound = Find<ItemsControl>(w, "PrivacyRecords");
            var block = Find<StackPanel>(w, "PortalAccessBlock");
            Check(block.TranslatePoint(new Avalonia.Point(0, 0), section)!.Value.Y >= outbound.TranslatePoint(new Avalonia.Point(0, outbound.Bounds.Height), section)!.Value.Y,
                "the portal record is not below the outbound record");
            var chips = block.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("accessChip")).ToList();
            Check(chips.Count == 11 && block.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Classes.Contains("accessWhere")) == 11,
                "every portal request is not one row with its result and where it went");
            Check(!block.GetVisualDescendants().OfType<Border>().Any(b => b.Classes.Contains("decisionChip")), "the portal rows borrow the outbound record's chips");
            var refused = privacy.PortalRecords.Single(r => r.Row.Result == "not-allowed");
            // the demo's refused read (design 39, Z1) is the second row that was not sent
            Check(refused.Failed && privacy.PortalRecords.Single(r => r.Row.Result == "refused-signed-out").Failed
                  && chips.Count(c => c.Classes.Contains("failed")) == 2, "a request that was not sent is not marked");
            Check(refused.ResultText == Localizer.Get("Privacy.Portal.Result.not-allowed") && refused.Where.StartsWith("accounts.example.com/", StringComparison.Ordinal),
                $"the refusal is not in words with its site: {refused.ResultText} {refused.Where}");

            // a recording source: words for each action, the file name of a download, newest 100, failures in one sentence
            var source = new RecordingSource();
            var now = DateTime.Now;
            source.AccessRows.Add(new PortalAccessRow(now.AddMinutes(-3), "read", "elearning.example.edu", "/my/", null, "ok"));
            source.AccessRows.Add(new PortalAccessRow(now.AddMinutes(-1), "download", "elearning.example.edu", "/pluginfile.php/…", "Course Planner.pdf", "ok"));
            source.AccessRows.Add(new PortalAccessRow(now.AddMinutes(-2), "read", "elearning.example.edu", "/mod/assign/view.php?id=…", null, "needs-login"));
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Privacy");
                Pump();
                var rows = shell.Settings.Privacy.PortalRecords;
                Check(rows.Count == 3 && rows[0].Row.Action == "download", "the newest row is not first");
                Check(rows[0].ActionText == string.Format(Localizer.Get("Privacy.Portal.Action.download"), "Course Planner.pdf"), $"a download does not name its file: {rows[0].ActionText}");
                Check(rows[1].ResultText == Localizer.Get("Privacy.Portal.Result.needs-login") && rows[1].Failed, "a sign-in page is not said or marked");
                Check(rows.All(r => r.ResultText != r.Row.Result), "a result shows its internal name");
                shell.SetLanguageCommand.Execute(Localizer.Chinese);
                Pump();
                Check(shell.Settings.Privacy.PortalRecords[2].ResultText == "成功", "the record did not follow the language");

                source.AccessRows.Clear();
                shell.Settings.Privacy.PortalRefreshCommand.Execute(null);
                Pump();
                Check(Find<TextBlock>(window, "PortalAccessEmpty").IsEffectivelyVisible, "an empty record does not say so");

                for (var i = 0; i < 150; i++)
                    source.AccessRows.Add(new PortalAccessRow(now.AddSeconds(-i), "read", "elearning.example.edu", "/my/", null, "ok"));
                shell.Settings.Privacy.PortalRefreshCommand.Execute(null);
                Pump();
                Check(shell.Settings.Privacy.PortalRecords.Count == PrivacyViewModel.PortalShown, $"the record shows {shell.Settings.Privacy.PortalRecords.Count} rows, not the newest 100");

                source.AccessFails = true;
                shell.Settings.Privacy.PortalRefreshCommand.Execute(null);
                Pump();
                Check(shell.Settings.Privacy.PortalMessage == Localizer.Get("Privacy.Portal.LoadFailed") && !shell.Settings.Privacy.PortalIsEmpty,
                    "a record that cannot be read is not said in one sentence");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_claims_are_the_six_decided_and_the_log_link_opens_privacy", (vm, w) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            vm.OpenSettingsSection("Section.Portal");
            Pump();
            string[] decided =
            [
                "在单独的窗口登录，程序看不到密码。",
                "只读：不会提交作业，也不会改门户上的内容（门户会像平时一样记下你看过哪些页面）。",
                "只读门户这一个网站，每次最多 96 页。",
                "只在你点「读一次」、在对话里明确说「重新读一下门户」，或你勾选了「每天自动读取一次」（每天 8:00 以后一次）时读。", // review B8 (12-07)
                "确认后才写进任务和日程。",
                "每次读取都记在「隐私设置 › 读取记录」里。",
                "登录信息保存在这台电脑上，直到你退出并清除。",
                "读到的页面内容存在这台电脑上。",
            ];
            var claims = Find<Grid>(w, "PortalClaims");
            var shown = claims.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible && !t.Classes.Contains("glyph")).Select(t => t.Text).ToList();
            Check(shown.SequenceEqual(decided), "the claims are not the eight decided ones: " + string.Join(" | ", shown));
            Check(claims.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Classes.Contains("tickGlyph") && t.IsEffectivelyVisible) == 8,
                "each claim does not carry its tick");

            // the names the claims use are the ones on screen
            Check(Localizer.Get("Portal.ReadOnce") == "读一次" && Localizer.Get("Section.Privacy") == "隐私设置" && Localizer.Get("Privacy.Portal.Title") == "读取记录",
                "a claim names a button or a place that is called otherwise");
            var links = PortalSection(w).GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("textLink") && b.Name != "PortalSignOut" && b.Name != "PortalSeeInbox"
                            // design 03, 5.4: the recycle bin and clearing sit under "what is kept", not beside the heading
                            && b.Name != "PortalBinLink" && b.Name != "PortalClear").ToList();
            Check(links.Count == 1 && links[0].Name == "PortalViewLog", $"expected one link beside the heading, got {Names(links)}");

            // the link: the privacy section, with the portal's record brought into view
            links[0].Command!.Execute(null);
            Pump();
            Pump();
            Check(vm.Settings.ShowPrivacy, "the link did not open the privacy section");
            var scroll = w.GetVisualDescendants().OfType<ScrollViewer>().First(v => v.Name == "PrivacySection");
            var block = Find<StackPanel>(w, "PortalAccessBlock");
            var top = block.TranslatePoint(new Avalonia.Point(0, 0), scroll)!.Value.Y;
            Check(scroll.Offset.Y > 0 && top >= -1 && top < scroll.Viewport.Height - 40, $"the record is not brought into view (top {top:0.#}, offset {scroll.Offset.Y:0.#})");
        });

        Test("inbox_read_portal_button_reads_or_opens_settings", (_, _) =>
        {
            var source = new RecordingSource();
            var (shell, window) = PortalShell(source);
            try
            {
                shell.Navigate(NavPage.Inbox);
                Pump();
                var button = Find<Button>(window, "InboxReadPortal");
                Check(button.IsEffectivelyVisible && button.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Localizer.Get("Inbox.ReadPortal")),
                    "the Inbox header has no 读取门户");

                // a source without a portal, then signed out: the button opens the portal settings, nothing is read
                button.Command!.Execute(null);
                Pump();
                Check(shell.SettingsOpen && shell.Settings.ShowPortal && source.PortalReads == 0, "without a portal the button did not open its settings");
                Check(Find<TextBlock>(window, "PortalNotAvailable").IsEffectivelyVisible, "the card does not say this build has no portal");
                Check(PortalFilled(window).Count == 0 && !Find<Button>(window, "PortalSignIn").IsEffectivelyEnabled, "buttons work without a portal");

                source.Portal = PortalStatusOf(login: PortalLoginState.SignedOut);
                shell.Navigate(NavPage.Inbox);
                Pump();
                button.Command!.Execute(null);
                Pump();
                Check(shell.SettingsOpen && shell.Settings.ShowPortal && source.PortalReads == 0, "signed out, the button did not open the portal settings");

                // signed in: it reads, says how far it got, then what it found
                source.Portal = PortalStatusOf(login: PortalLoginState.SignedIn);
                var gate = new TaskCompletionSource<PortalReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                source.ReadGate = gate;
                source.ProgressToReport.Add(new PortalReadProgress(3, 24));
                source.NextReadRows.Add(PortalCard("pc-1", PortalCardKind.NewDeadline, "Essay 1", due: InDays(4)));
                shell.Navigate(NavPage.Inbox);
                Pump();
                var before = shell.Inbox.Count;
                button.Command!.Execute(null);
                Pump();
                Check(source.PortalReads == 1 && shell.IsInboxPage && !shell.SettingsOpen, "signed in, the button did not read in place");
                Check(shell.Toast == string.Format(Localizer.Get("Inbox.ReadingPortal"), 3), $"the status line does not follow the read: {shell.Toast}");
                gate.SetResult(PortalRead(fresh: 1));
                PumpUntil(() => !shell.PortalReading, "the read to end");
                Check(shell.Toast == string.Format(Localizer.Get("Portal.Toast.News"), 1) && shell.Inbox.Count == before + 1,
                    $"the end of the read is not said, or its card is missing: {shell.Toast}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_cards_draw_blue_tags_course_chips_and_facts", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            source.PortalRows.AddRange(PortalFixture());
            var (shell, window) = PortalShell(source);
            try
            {
                shell.Navigate(NavPage.Inbox);
                Pump();
                var list = Find<ItemsControl>(window, "InboxList");
                var portal = shell.Inbox.Where(e => e.IsPortal).ToList();
                Check(portal.Count == 6, $"expected the 6 portal cards, got {portal.Count}");

                for (var i = 0; i < portal.Count; i++)
                {
                    var entry = portal[i];
                    var card = (Control)list.ContainerFromIndex(shell.Inbox.IndexOf(entry))!;
                    var tag = card.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("tagChip"));
                    Check(tag.Classes.Contains("portal") && tag.Background is ISolidColorBrush ground && ground.Color.B > ground.Color.R,
                        $"{entry.Title}: the portal tag is not blue");
                    Check(tag.GetVisualDescendants().OfType<TextBlock>().First().Foreground is ISolidColorBrush ink && ink.Color.B > ink.Color.R,
                        $"{entry.Title}: the portal tag's text is not blue");
                    var course = card.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("courseChip"));
                    Check(course.IsEffectivelyVisible && course.GetVisualDescendants().OfType<TextBlock>().First().Text == entry.Course, $"{entry.Title}: no course chip");
                    var decide = card.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("mini") && b.IsVisible).ToList();
                    Check(decide.Count == 2 && !entry.CanRevise, $"{entry.Title}: a portal card needs exactly its two buttons, got {decide.Count}");
                    Check((decide[0].Content as string) == entry.PrimaryLabel && (decide[1].Content as string) == entry.SecondaryLabel,
                        $"{entry.Title}: the buttons do not carry the card's labels");
                    Check(!entry.PlaceMissing && !VisibleTexts(card).Contains(Localizer.Get("Inbox.PlaceMissing")), $"{entry.Title}: says the place is not stated");
                    Check(!card.GetVisualDescendants().OfType<ItemsControl>().Any(c => c.ItemsSource == entry.Details && c.IsEffectivelyVisible),
                        $"{entry.Title}: the renderer lines show in the list");
                }

                InboxEntry Card(string reference) => portal.Single(e => e.Head.Ref == reference);
                Control View(string reference) => (Control)list.ContainerFromIndex(shell.Inbox.IndexOf(Card(reference)))!;

                // a new deadline: the portal's due time, the note that the task keeps the date only, the status chip, the line
                var essay = Card("pc-new");
                Check(essay.Time == string.Format(Localizer.Get("Portal.Due"), PortalDay(InDays(4)) + " 23:59"), $"the deadline reads '{essay.Time}'");
                Check(essay.TimeNote == Localizer.Get("Portal.DateOnly") && VisibleTexts(View("pc-new")).Contains(essay.TimeNote!), "the date-only note is missing");
                Check(View("pc-new").GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("statusChip")).Classes.Contains("warn"),
                    "not submitted is not amber");
                Check(essay.PortalLine == string.Format(Localizer.Get("Portal.Line.New"), Localizer.Get("Portal.Activity.Assignment")), $"the line reads '{essay.PortalLine}'");
                // the buttons say what they do (design 03, 5.1): 加入 / 不加入
                Check(!essay.HasKindChip && essay.PrimaryLabel == Localizer.Get("Portal.Button.Add") && essay.SecondaryLabel == Localizer.Get("Portal.Button.Skip"),
                    "a new deadline has a kind chip or other labels");

                // a time change: the old date struck through and faint, an arrow, the new one bold; amber kind chip; submitted is green
                var moved = View("pc-moved");
                var old = moved.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("factOld"));
                Check(old.IsEffectivelyVisible && old.Text == PortalDay(InDays(3)) && old.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Strikethrough) == true,
                    $"the old date is not struck through: '{old.Text}'");
                var fresh = moved.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("fact") && t.IsEffectivelyVisible);
                Check(fresh.Text == Card("pc-moved").Time && fresh.FontWeight >= FontWeight.SemiBold, "the new time is not bold after the old one");
                Check(moved.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Classes.Contains("factArrow") && t.IsEffectivelyVisible), "no arrow between old and new");
                Check(moved.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("kindChip") && b.IsEffectivelyVisible).Classes.Contains("warn"), "时间变了 is not amber");
                Check(moved.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("statusChip")).Classes.Contains("ok"), "submitted is not green");
                Check(Card("pc-moved").PortalLine == Localizer.Get("Portal.Line.Changed"), "the time change does not say what confirming does");

                // no time of day: the date alone and the line says so
                var quiz = Card("pc-notime");
                Check(quiz.Time == string.Format(Localizer.Get("Portal.Due"), PortalDay(InDays(10))) && !quiz.HasTimeNote, $"an untimed deadline reads '{quiz.Time}'");
                Check(quiz.PortalLine == string.Format(Localizer.Get("Portal.Line.NoTime"), Localizer.Get("Portal.Activity.Test")), "the missing time is not said");

                // a calendar entry: its start and end, and it goes to the calendar
                var lab = Card("pc-event");
                Check(lab.Time == PortalDay(InDays(2)) + " 15:00–17:00" && !lab.HasTimeNote, $"an event reads '{lab.Time}'");
                Check(lab.PortalLine == string.Format(Localizer.Get("Portal.Line.Event"), Localizer.Get("Portal.Activity.Class")), "the event's line is wrong");

                // a file and a gone item: grey kind chips, their own lines and labels
                var file = Card("pc-file");
                Check(file.KindChip == Localizer.Get("Portal.Kind.File") && !file.KindIsWarn && file.PortalLine == Localizer.Get("Portal.Line.File") && !file.HasTime,
                    "the file card is not drawn as a course file");
                Check(file.PrimaryLabel == Localizer.Get("Portal.Button.Download") && file.SecondaryLabel == Localizer.Get("Portal.Button.NoDownload"), "the file card's labels");
                var gone = Card("pc-gone");
                Check(gone.KindChip == Localizer.Get("Portal.Kind.Gone") && gone.PortalLine == Localizer.Get("Portal.Line.Gone"), "the gone card is not drawn as gone");
                Check(gone.PrimaryLabel == Localizer.Get("Portal.Button.Archive") && gone.SecondaryLabel == Localizer.Get("Portal.Button.Keep"), "the gone card's labels");

                // the details dialog: the same card, the renderer lines, the card's own labels, no 修改
                var row = source.PortalRows.Single(r => r.Ref == "pc-file");
                row.Command!.Execute(row);
                Pump();
                Check(shell.Dialog.Kind == DialogKind.IncomingDecision && shell.Dialog.Entry?.IsPortal == true, "the file card's details did not open");
                Check(shell.Dialog.Buttons.Select(b => b.Text).SequenceEqual([Localizer.Get("Portal.Button.Download"), Localizer.Get("Portal.Button.NoDownload")]),
                    "the dialog's buttons are not the card's (or offer 修改)");
                var dialog = Find<Border>(window, "DialogCard");
                Check(VisibleTexts(dialog).Contains(row.Title), "the dialog does not list what would be written");
                Check(dialog.GetVisualDescendants().OfType<Border>().Any(b => b.Classes.Contains("tagChip") && b.Classes.Contains("portal") && b.IsEffectivelyVisible)
                      && dialog.GetVisualDescendants().OfType<Border>().Any(b => b.Classes.Contains("courseChip") && b.IsEffectivelyVisible),
                    "the dialog does not draw the portal card's tag and course");
                shell.Dialog.CancelCommand.Execute(null);
                Pump();

                // the today page draws them the same way, with the same labels
                shell.Navigate(NavPage.Today);
                Pump();
                var preview = Find<ItemsControl>(window, "PendingPreviewList");
                Check(preview.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("tagChip") && b.Classes.Contains("portal") && b.IsEffectivelyVisible) == 2,
                    "the today page does not draw the portal tag blue");
                Check(!preview.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Classes.Contains("batchHeader") && t.IsEffectivelyVisible),
                    "the today page repeats the batch line");

                // no card anywhere says a change type is unknown, in either language
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                {
                    shell.SetLanguageCommand.Execute(language);
                    shell.Navigate(NavPage.Inbox);
                    Pump();
                    var texts = VisibleTexts(Find<ItemsControl>(window, "InboxList"));
                    Check(!texts.Any(t => t.Contains("未知变更类型", StringComparison.Ordinal) || t.Contains("Unknown change type", StringComparison.OrdinalIgnoreCase)),
                        $"{language}: a card says the change type is unknown");
                }
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_gone_card_archives_or_keeps_with_its_own_question", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            source.PortalRows.Add(PortalCard("pc-gone", PortalCardKind.Gone, "Reading Log 1"));
            var (shell, window) = PortalShell(source);
            try
            {
                // 保留: no question any more (CS-4), the task stays, one line says so
                var entry = shell.Inbox.Single(e => e.Head.Ref == "pc-gone");
                Check(entry.SecondaryLabel == Localizer.Get("Portal.Button.Keep") && entry.SecondaryTip == Localizer.Get("Portal.Tip.Keep"), "保留 has no note of what it does");
                shell.IgnoreIncomingCommand.Execute(entry);
                Pump();
                Check(!shell.Dialog.IsOpen && shell.Toast == Localizer.Get("Portal.Toast.Kept"), $"保留 asked, or said nothing: {shell.Toast}");
                Check(source.Ignored.Any(i => i.Ref == "pc-gone") && shell.Inbox.All(e => e.Head.Ref != "pc-gone"),
                    "保留 did not take the card out of To confirm");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_file_card_downloads_with_progress_and_says_failures_in_one_sentence", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            var row = PortalCard("pc-file", PortalCardKind.File, "Course Planner.pdf");
            source.PortalRows.Add(row);
            var download = new TaskCompletionSource<PortalDownloadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            source.DownloadGate = download;
            source.DownloadSteps.Add(new PortalDownloadProgress(PortalDownloadStage.Downloading, 423_000, 846_000, 0, 0));
            source.DownloadSteps.Add(new PortalDownloadProgress(PortalDownloadStage.Reading, 846_000, 846_000, 3, 12));
            var (shell, window) = PortalShell(source);
            try
            {
                shell.Navigate(NavPage.Inbox);
                Pump();
                var today = shell.Today.Items.Count;
                shell.ConfirmIncomingCommand.Execute(shell.Inbox.Single(e => e.Head.Ref == "pc-file"));
                Pump();
                var entry = shell.Inbox.Single(e => e.Head.Ref == "pc-file");
                Check(source.Downloads.Count == 1 && entry.IsDownloading, "下载并收录 did not start the download");
                Check(entry.Download!.StageText == string.Format(Localizer.Get("Portal.Download.Reading"), 3, 12)
                      && Math.Abs(entry.Download.Fraction - 0.25) < 0.001, $"the stage is not shown: {entry.Download.StageText}");
                var list = Find<ItemsControl>(window, "InboxList");
                var card = (Control)list.ContainerFromIndex(shell.Inbox.IndexOf(entry))!;
                Check(card.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "InboxDownload").IsEffectivelyVisible, "the card shows no progress");
                Check(card.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("mini") && b.IsVisible && b.Name != "InboxDownloadCancel")
                        .All(b => !b.IsEffectivelyEnabled),
                    "the card's buttons can be pressed while it downloads");
                Check(card.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "InboxDownloadCancel") is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true },
                    "the running download has no working 取消");
                shell.ConfirmIncomingCommand.Execute(entry);
                Pump();
                Check(source.Downloads.Count == 1, "a second press started a second download");

                // a failure: one sentence under the card, no button for this one; the card stays and can be tried again
                download.SetResult(new PortalDownloadResult(false, null, 0, PortalProblem.TooLarge));
                PumpUntil(() => !shell.Inbox.Single(e => e.Head.Ref == "pc-file").IsDownloading, "the download to end");
                entry = shell.Inbox.Single(e => e.Head.Ref == "pc-file");
                Check(entry.HasDownloadFailure && entry.Download!.Failure == Localizer.Get("Portal.Download.TooLarge") && !entry.Download.HasAction,
                    $"the failure is not one sentence under the card: {entry.Download?.Failure}");
                card = (Control)list.ContainerFromIndex(shell.Inbox.IndexOf(entry))!;
                Check(card.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "InboxDownloadFailure").IsEffectivelyVisible,
                    "the sentence is not drawn under the card");
                Check(entry.PrimaryEnabled && entry.CanDecide && source.PortalRows.Contains(row), "the card did not stay, ready to try again");

                // an expired sign-in: its sentence and 重新登录
                source.DownloadGate = null;
                source.NextDownload = new PortalDownloadResult(false, null, 0, PortalProblem.Expired);
                shell.ConfirmIncomingCommand.Execute(entry);
                PumpUntil(() => shell.Inbox.Single(e => e.Head.Ref == "pc-file") is { IsDownloading: false, HasDownloadFailure: true }, "the second download to end");
                entry = shell.Inbox.Single(e => e.Head.Ref == "pc-file");
                Check(entry.Download!.Failure == Localizer.Get("Portal.Download.Expired") && entry.Download.Action == PortalDownloadAction.SignIn
                      && entry.Download.ActionLabel == Localizer.Get("Portal.SignInAgain"), $"the expired sign-in is not said with 重新登录: {entry.Download.Failure}");

                // 取消 while it runs: the card says it was cancelled and stays
                var held = new TaskCompletionSource<PortalDownloadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                source.DownloadGate = held;
                shell.ConfirmIncomingCommand.Execute(entry);
                Pump();
                entry = shell.Inbox.Single(e => e.Head.Ref == "pc-file");
                Check(entry is { IsDownloading: true, HasDownloadFailure: false }, "a new attempt did not clear the old sentence");
                Check(entry.Download!.StageText.Length > 0, "no stage while the new attempt runs");
                shell.CancelPortalDownloadCommand.Execute(entry);
                PumpUntil(() => !shell.Inbox.Single(e => e.Head.Ref == "pc-file").IsDownloading, "the cancelled download to end");
                entry = shell.Inbox.Single(e => e.Head.Ref == "pc-file");
                Check(entry.Download!.Failure == Localizer.Get("Portal.Download.Cancelled") && source.PortalRows.Contains(row),
                    $"the cancel is not said, or the card left: {entry.Download.Failure}");

                // a file with no text names its type; the rest of the table
                Check(PortalText.DownloadProblem(new PortalDownloadResult(false, null, 0, PortalProblem.NoText) { Extension = ".pptx" }).Sentence
                      == string.Format(Localizer.Get("Portal.Download.NoText"), ".pptx")
                      && PortalText.DownloadProblem(new PortalDownloadResult(false, null, 0, PortalProblem.Offline)).Action == PortalDownloadAction.Retry
                      && PortalText.DownloadProblem(new PortalDownloadResult(false, null, 0, PortalProblem.NotAFile)) is { Action: PortalDownloadAction.None } notAFile
                      && notAFile.Sentence == Localizer.Get("Portal.Download.NotAFile"),
                    "the outcome table is not the designed one");

                // from the details dialog: the dialog closes and the card downloads; success takes it out, nothing on the today line
                source.DownloadGate = null;
                source.NextDownload = new PortalDownloadResult(true, "Course Planner.pdf", 12, PortalProblem.None);
                row.Command!.Execute(row);
                Pump();
                shell.Dialog.Buttons.First(b => b.Text == Localizer.Get("Portal.Button.Download")).Command.Execute(null);
                PumpUntil(() => shell.Inbox.All(e => e.Head.Ref != "pc-file"), "the downloaded card to leave");
                Check(!shell.Dialog.IsOpen && source.Downloads.Count == 4, "the dialog did not hand over to the download");
                Check(shell.Toast == string.Format(Localizer.Get("Portal.Download.Done"), "Course Planner.pdf", 12), $"the success is not said: {shell.Toast}");
                Check(shell.Today.Items.Count == today, "the download was added to the today line");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_batch_header_sits_above_the_first_card_of_a_read", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            var newer = DateTime.Today.AddHours(14).AddMinutes(5);
            var older = DateTime.Today.AddDays(-1).AddHours(9).AddMinutes(30);
            source.PortalRows.Add(PortalCard("pc-a", PortalCardKind.NewDeadline, "Essay 1", due: InDays(4), readId: "8", readAt: newer));
            source.PortalRows.Add(PortalCard("pc-b", PortalCardKind.File, "Course Planner.pdf", readId: "8", readAt: newer));
            source.PortalRows.Add(PortalCard("pc-c", PortalCardKind.Gone, "Reading Log 1", readId: "7", readAt: older));
            source.PortalRows.Add(PortalCard("pc-d", PortalCardKind.NewDeadline, "Quiz 2", due: InDays(9), readId: "7", readAt: older));
            var (shell, window) = PortalShell(source);
            try
            {
                shell.Navigate(NavPage.Inbox);
                Pump();
                var headers = shell.Inbox.Select(e => e.BatchHeader).ToList();
                Check(headers[0] == PortalText.Batch(newer, 2) && headers[1] is null && headers[2] == PortalText.Batch(older, 2) && headers[3] is null
                      && headers[4] is null, "the batch lines are not over the first card of each read: " + string.Join(" | ", headers));
                Check(headers[0] == string.Format(Localizer.Get("Portal.Batch"), string.Format(Localizer.Get("Portal.When.Today"), "14:05"), 2), $"the line reads '{headers[0]}'");
                var list = Find<ItemsControl>(window, "InboxList");
                var lines = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("batchHeader") && t.IsEffectivelyVisible).ToList();
                Check(lines.Count == 2, $"expected 2 batch lines on screen, got {lines.Count}");
                var decide = list.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("mini") && b.IsVisible).ToList();
                Check(decide.Count == shell.Inbox.Sum(e => e.CanRevise ? 3 : 2), "the batch lines changed the number of buttons");

                // one card of the newer read decided: its line counts what is left
                shell.ConfirmIncomingCommand.Execute(shell.Inbox.Single(e => e.Head.Ref == "pc-a"));
                Pump();
                PumpConfirmation(shell);
                Check(shell.Inbox[0].Head.Ref == "pc-b" && shell.Inbox[0].BatchHeader == PortalText.Batch(newer, 1), $"the line did not follow: {shell.Inbox[0].BatchHeader}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_blocked_card_cannot_be_confirmed_and_says_why", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            source.PortalRows.Add(PortalCard("pc-blocked", PortalCardKind.TimeChanged, "Lab Report 3", due: InDays(7), oldDue: InDays(3), canConfirm: false));
            var (shell, window) = PortalShell(source);
            try
            {
                shell.Navigate(NavPage.Inbox);
                Pump();
                var entry = shell.Inbox.Single(e => e.Head.Ref == "pc-blocked");
                Check(entry.IsBlocked && entry.PortalLine == Localizer.Get("Portal.Card.Blocked"), "a card that cannot be confirmed does not say why");
                var card = (Control)Find<ItemsControl>(window, "InboxList").ContainerFromIndex(shell.Inbox.IndexOf(entry))!;
                var buttons = card.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("mini") && b.IsVisible).ToList();
                Check(!buttons[0].IsEffectivelyEnabled && buttons[1].IsEffectivelyEnabled, "the blocked card's confirm can be pressed, or its ignore cannot");
                Check(card.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("portalLine") && t.IsEffectivelyVisible).Classes.Contains("blocked"), "the reason is not set apart");
                shell.ConfirmIncomingCommand.Execute(entry);
                Pump();
                Check(source.Confirmed.Count == 0, "a blocked card was confirmed");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_time_changed_card_says_earlier_or_later_and_an_earlier_one_this_week_is_red", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            source.PortalRows.Add(PortalCard("pc-earlier", PortalCardKind.TimeChanged, "Essay 1", due: InDays(3), oldDue: InDays(6)));
            source.PortalRows.Add(PortalCard("pc-later", PortalCardKind.TimeChanged, "Lab Report 3", due: InDays(9), oldDue: InDays(4)));
            source.PortalRows.Add(PortalCard("pc-far", PortalCardKind.TimeChanged, "Quiz 2", due: InDays(20), oldDue: InDays(25)));
            var (shell, window) = PortalShell(source);
            try
            {
                Localizer.SetLanguage(Localizer.Chinese);
                shell.Navigate(NavPage.Inbox);
                Pump();
                var earlier = shell.Inbox.Single(e => e.Head.Ref == "pc-earlier");
                var later = shell.Inbox.Single(e => e.Head.Ref == "pc-later");
                var far = shell.Inbox.Single(e => e.Head.Ref == "pc-far");
                Check(earlier.KindChip == "提前了" && earlier.KindIsUrgent && !earlier.KindIsWarn, $"an earlier date this week is not a red 提前了: {earlier.KindChip}");
                Check(later.KindChip == "推迟了" && later.KindIsWarn && !later.KindIsUrgent, $"a later date is not an amber 推迟了: {later.KindChip}");
                Check(far.KindChip == "提前了" && far.KindIsWarn && !far.KindIsUrgent, "an earlier date beyond 7 days is red");
                var card = (Control)Find<ItemsControl>(window, "InboxList").ContainerFromIndex(shell.Inbox.IndexOf(earlier))!;
                Check(card.GetVisualDescendants().OfType<Border>().Any(x => x.Classes.Contains("kindChip") && x.Classes.Contains("urgent") && x.IsEffectivelyVisible),
                    "the red chip is not drawn");
                Check(Localizer.Get("Portal.Line.Gone").Contains("不再提醒", StringComparison.Ordinal)
                      && !Localizer.Get("Portal.Line.Gone").Contains("不会删除", StringComparison.Ordinal), "the archive card does not say what archiving does");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.English);
                window.Close();
                Pump();
            }
        });

        Test("privacy_portal_record_clears_after_a_second_yes", (vm, w) =>
        {
            vm.OpenSettingsSection("Section.Privacy");
            Pump();
            var privacy = vm.Settings.Privacy;
            Check(privacy.HasPortalRecords, "the demo has no portal rows to clear");
            var clear = Find<Button>(w, "PortalAccessClear");
            Check(clear.IsEffectivelyVisible && clear.IsEffectivelyEnabled, "清空记录 is not there");
            clear.Command!.Execute(null);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.PortalLogClear, "清空记录 did not ask first");
            Check(privacy.HasPortalRecords, "the rows went before the second yes");
            vm.Dialog.Buttons.Single(b => b.Text == Localizer.Get("Dialog.Cancel")).Command.Execute(null);
            Pump();
            Check(!vm.Dialog.IsOpen && privacy.HasPortalRecords, "cancel cleared the record");
            clear.Command!.Execute(null);
            Pump();
            var yes = vm.Dialog.Buttons.Single(b => b.Danger);
            Check(yes.Text == Localizer.Get("Privacy.Portal.Clear.Yes"), "the second step is not the red 清空");
            yes.Command.Execute(null);
            Pump();
            Check(!vm.Dialog.IsOpen && !privacy.HasPortalRecords && privacy.PortalIsEmpty, "the record is not empty after the second yes");
            Check(vm.Toast == Localizer.Get("Privacy.Portal.Clear.Done"), $"clearing is not said: {vm.Toast}");
            Check(!clear.IsEffectivelyEnabled, "清空记录 still works on an empty record");
        });

        Test("privacy_read_text_clears_in_two_steps_with_counts", (vm, w) =>
        {
            // design 39, Z3: under the reading record; the second step names both counts; greyed once nothing is stored
            vm.OpenSettingsSection("Section.Privacy");
            Pump();
            var privacy = vm.Settings.Privacy;
            var clear = Find<Button>(w, "ReadTextClear");
            Check(clear.IsEffectivelyVisible && clear.IsEffectivelyEnabled && privacy.ReadText == new ReadTextInfo(3, 1),
                $"the row is not there with the demo's 3 mails and 1 page: {privacy.ReadText}");
            clear.Command!.Execute(null);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.ReadTextClear, "the clear did not ask first");
            Check(vm.Dialog.Body == string.Format(Localizer.Get("Privacy.ClearRead.Body"), 3, 1, string.Empty), $"the second step does not say the counts: {vm.Dialog.Body}");
            vm.Dialog.Buttons.Single(b => b.Text == Localizer.Get("Dialog.Cancel")).Command.Execute(null);
            Pump();
            Check(!vm.Dialog.IsOpen && privacy.HasReadText, "cancel cleared the text");
            clear.Command!.Execute(null);
            Pump();
            var yes = vm.Dialog.Buttons.Single(b => b.Danger);
            Check(yes.Text == Localizer.Get("Privacy.ClearRead.Yes"), "the second step is not the red 永久删除");
            yes.Command.Execute(null);
            Pump();
            Check(!vm.Dialog.IsOpen && !privacy.HasReadText, "texts are still counted after the second yes");
            Check(vm.Toast == string.Format(Localizer.Get("Privacy.ClearRead.Done"), 3, 1), $"clearing is not said with the counts: {vm.Toast}");
            Check(!clear.IsEffectivelyEnabled, "the button still works with nothing stored");
            Check(Find<TextBlock>(w, "ReadTextEmpty").IsEffectivelyVisible, "nothing says there is no text to clear");
            Check(privacy.PortalRecords.Any(r => r.Row.Action == "clear-read" && r.ActionText == string.Format(Localizer.Get("Privacy.Portal.Action.clear-read"), "4")),
                "the reading record has no line for the clear");
        });

        Test("portal_sign_in_check_outcomes_are_one_sentence_each", (_, _) =>
        {
            foreach (var outcome in new[] { PortalSignInOutcome.Rejected, PortalSignInOutcome.Offline, PortalSignInOutcome.NotConfirmed })
            {
                var key = PortalText.SignInKey(outcome);
                Check(key.StartsWith("Portal.SignIn.", StringComparison.Ordinal) && Localizer.HasKey(key), $"{outcome} has no sentence of its own");
            }

            Localizer.SetLanguage(Localizer.Chinese);
            try
            {
                Check(string.Format(Localizer.Get("Portal.State.SignedIn"), "今天 14:05") == "今天 14:05 确认登录有效", "the signed-in state does not say when it was confirmed");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.English);
            }
        });

        Test("portal_login_window_texts_exist_in_both_languages_and_english_has_no_chinese", (_, _) =>
        {
            var en = ReadLanguageFile("en");
            var zh = ReadLanguageFile("zh");
            foreach (var key in new[] { "Portal.Login.Title", "Portal.Login.Hint", "Portal.Login.Starting", "Portal.Login.Done", "Portal.Login.Cancel" })
            {
                Check(en.ContainsKey(key) && zh.ContainsKey(key), $"{key} is missing");
                Check(!Regex.IsMatch(en[key], @"\p{IsCJKUnifiedIdeographs}"), $"{key} has Chinese in English: {en[key]}");
                Check(Regex.IsMatch(zh[key], @"\p{IsCJKUnifiedIdeographs}"), $"{key} is not translated: {zh[key]}");
            }

            // every portal text in English is English
            var leaks = en.Where(p => (p.Key.StartsWith("Portal.", StringComparison.Ordinal) || p.Key.StartsWith("Privacy.Portal.", StringComparison.Ordinal)
                                       || p.Key.StartsWith("Inbox.ReadPortal", StringComparison.Ordinal) || p.Key.StartsWith("Inbox.ReadingPortal", StringComparison.Ordinal)
                                       || p.Key.StartsWith("Demo.Portal.", StringComparison.Ordinal))
                                      && Regex.IsMatch(p.Value, @"\p{IsCJKUnifiedIdeographs}"))
                .Select(p => p.Key).ToList();
            Check(leaks.Count == 0, "portal texts with Chinese in English: " + string.Join(", ", leaks));
        });

        Test("portal_settings_follow_the_language_switch", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn), NextRead = PortalRead(fresh: 2, files: 1) };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                _ = shell.ReadPortalAsync();
                PumpUntil(() => !shell.PortalReading, "the read to end");
                var before = CountBlocks(window);
                shell.SetLanguageCommand.Execute(Localizer.Chinese);
                Pump();
                var after = CountBlocks(window);
                Check(after == "2 新的截止|1 课件" && after != before, $"the numbers did not follow the language: {after}");
                Check(Find<Border>(window, "PortalLoginChip").GetVisualDescendants().OfType<TextBlock>().Single().Text!.EndsWith("确认登录有效", StringComparison.Ordinal),
                    "the sign-in chip did not follow the language");
                Check((Find<Button>(window, "PortalRead").Content as string) == "读一次" && Find<TextBlock>(window, "PortalLastRead").Text!.StartsWith("上次读取", StringComparison.Ordinal),
                    "the read step did not follow the language");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_demo_reads_stages_the_mockup_cards_once_and_downloads", (vm, w) =>
        {
            // the demo portal behind the screenshots: a read through the shell stages five cards, a second read none
            ShellScenarios.Apply(vm, "portal-done");
            Pump();
            var portal = vm.Settings.Portal;
            Check(portal.Result is { NewDeadlines: 2, TimeChanged: 1, Files: 1, Gone: 1 }, "the demo read did not stage the mockup's five cards");
            Check(vm.Inbox.Count(e => e.IsPortal) == 5 && vm.Inbox.Take(5).All(e => e.IsPortal), "the demo's portal cards are not first in To confirm");
            _ = vm.ReadPortalAsync();
            PumpUntil(() => !vm.PortalReading, "the second demo read to end");
            Check(portal.Result is { HasNews: false, AlreadyPending: 5 } && portal.ShowNoChange && portal.ShowSeeInbox,
                "a second read staged the same cards again or did not say they wait");

            // the file card downloads through its stages, then leaves; the read wrote its rows to the record
            var file = vm.Inbox.Single(e => e.Portal?.Kind == PortalCardKind.File);
            vm.ConfirmIncomingCommand.Execute(file);
            PumpUntil(() => vm.Inbox.All(e => e.Portal?.Kind != PortalCardKind.File), "the demo download to finish");
            Check(vm.Toast == string.Format(Localizer.Get("Portal.Download.Done"), "Course Planner.pdf", 12), $"the demo download did not say it finished: {vm.Toast}");
            vm.OpenSettingsSection("Section.Privacy");
            Pump();
            Check(vm.Settings.Privacy.PortalRecords.Any(r => r.Row.Action == "download" && r.Row.FileName == "Course Planner.pdf"), "the download is not in the record");

            // confirming the new deadline adds a task, the way the real gate writes one
            var essay = vm.Inbox.Single(e => e.Head.Ref == "demo-portal-1");
            vm.ConfirmIncomingCommand.Execute(essay);
            Pump();
            PumpConfirmation(vm);
            Check(vm.Tasks.Groups.SelectMany(g => g.Rows).Any(r => r.Title == "ABC101 · Essay 1"), "the confirmed deadline is not a task");
            Check(vm.Inbox.All(e => e.Head.Ref != "demo-portal-1"), "the confirmed card came back with the reload");
        });
    }

    // ---------- portal helpers ----------

    private static (ShellViewModel Shell, ShellWindow Window) PortalShell(RecordingSource source)
    {
        var shell = new ShellViewModel(source);
        var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
        window.Show();
        Pump();
        return (shell, window);
    }

    private static PortalStatusInfo PortalStatusOf(string seed = PortalSeed, PortalLoginState login = PortalLoginState.SignedIn) =>
        new(true, seed, PortalSuggested, login,
            login == PortalLoginState.SignedIn ? DateTime.Today.AddHours(14).AddMinutes(2) : null,
            login != PortalLoginState.SignedOut, DateTime.Today.AddDays(-1).AddHours(14).AddMinutes(5), 7, false);

    private static PortalReadResult PortalRead(int fresh = 0, int changed = 0, int files = 0, int gone = 0,
        PortalProblem problem = PortalProblem.None, PortalNextStep next = PortalNextStep.None, int events = 9, int missed = 0) =>
        new("41", DateTime.Now, 7, 24, missed, events, fresh, changed, files, gone,
            Math.Max(0, events - fresh - changed - files - gone), 0, problem, next);

    private static DateTime InDays(int days) => DateTime.Today.AddDays(days);

    /// <summary>"12月4日 周五" / "Fri 4 Dec", as the cards write a day (design 12, F16).</summary>
    private static string PortalDay(DateTime day) => WhenText.Date(day);

    /// <summary>A card as the bridge hands it over: the row's own text is what confirming would write.</summary>
    private static CardItem PortalCard(string reference, PortalCardKind kind, string title, string? course = "ABC101",
        DateTime? due = null, string? dueTime = null, string? endTime = null, DateTime? oldDue = null,
        PortalSubmission submission = PortalSubmission.Unknown, string? activity = null, string readId = "7",
        DateTime? readAt = null, bool canConfirm = true) =>
        new($"writes {course} · {title}", string.Empty, tag: Localizer.Get("Portal.Tag"))
        {
            Ref = reference,
            Heading = title,
            Portal = new PortalCardInfo(kind, title, course, activity, due, dueTime, endTime, oldDue, null, submission,
                readId, readAt ?? DateTime.Today.AddHours(14).AddMinutes(5), canConfirm),
        };

    private static List<CardItem> PortalFixture() =>
    [
        PortalCard("pc-new", PortalCardKind.NewDeadline, "Essay 1", due: InDays(4), dueTime: "23:59",
            submission: PortalSubmission.NotSubmitted, activity: "assignment"),
        PortalCard("pc-moved", PortalCardKind.TimeChanged, "Lab Report 3", "DEF204", due: InDays(7), dueTime: "17:00",
            oldDue: InDays(3), submission: PortalSubmission.Submitted, activity: "assignment"),
        PortalCard("pc-notime", PortalCardKind.NewDeadline, "Quiz 2", due: InDays(10), activity: "test"),
        PortalCard("pc-event", PortalCardKind.NewEvent, "Lab session", due: InDays(2), dueTime: "15:00", endTime: "17:00", activity: "class"),
        PortalCard("pc-file", PortalCardKind.File, "Course Planner.pdf"),
        PortalCard("pc-gone", PortalCardKind.Gone, "Reading Log 1", "DEF204"),
    ];

    private static ScrollViewer PortalSection(ShellWindow window) =>
        window.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Name == "PortalSection");

    /// <summary>The visible filled buttons of the portal card.</summary>
    private static List<Button> PortalFilled(ShellWindow window) =>
        PortalSection(window).GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("filled")).ToList();

    /// <summary>"d" done, "n" now, "t" still to come, for the three dots.</summary>
    private static string StepDots(ShellWindow window) => string.Concat(new[] { "PortalDot1", "PortalDot2", "PortalDot3" }
        .Select(name => Find<Border>(window, name))
        .Select(dot => dot.Classes.Contains("done") ? "d" : dot.Classes.Contains("now") ? "n" : "t"));

    /// <summary>"2 new deadlines|1 time changed" as the number blocks read.</summary>
    private static string CountBlocks(ShellWindow window) => string.Join("|",
        Find<ItemsControl>(window, "PortalCounts").GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("countBlock") && b.IsEffectivelyVisible)
            .Select(b => string.Join(" ", b.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))));

    private static List<string> VisibleTexts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty).ToList();

    private static string Names(IEnumerable<Button> buttons) =>
        "[" + string.Join(", ", buttons.Select(b => b.Name ?? b.Content as string ?? "?")) + "]";

    private static void PortalPress(ShellViewModel shell, string key)
    {
        shell.Dialog.Buttons.First(b => b.Text == Localizer.Get(key)).Command.Execute(null);
        Pump();
    }

    /// <summary>Pump until the condition holds: async ends come back through the dispatcher. Never blocks on a task.</summary>
    private static void PumpUntil(Func<bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!done())
        {
            if (DateTime.UtcNow > until) throw new InvalidOperationException("timed out waiting for " + what);
            Pump();
            Thread.Sleep(5);
        }

        Pump();
    }
}

/// <summary>The school portal as a recording source answers it: every answer is set by the test.</summary>
internal sealed partial class RecordingSource
{
    /// <summary>What PortalStatus answers; a source without a portal until a test sets one.</summary>
    public PortalStatusInfo Portal { get; set; } = PortalStatusInfo.NotWired;

    /// <summary>The portal's staged cards: PendingCard lists them first; a decision removes one.</summary>
    public List<CardItem> PortalRows { get; } = [];

    /// <summary>What the next read returns (null: it throws), unless <see cref="ReadGate"/> holds it.</summary>
    public PortalReadResult? NextRead { get; set; }

    /// <summary>When set, a read waits for it; cancelling the read's token ends the read as cancelled.</summary>
    public TaskCompletionSource<PortalReadResult>? ReadGate { get; set; }

    /// <summary>Cards a read stages (moved into <see cref="PortalRows"/> unless the read is cancelled).</summary>
    public List<CardItem> NextReadRows { get; } = [];

    public List<PortalReadProgress> ProgressToReport { get; } = [];

    public int PortalReads { get; private set; }

    public bool ReadCancelled { get; private set; }

    public List<string> SavedSeeds { get; } = [];

    public string? SeedRefusal { get; set; }

    public PortalSignInResult NextSignIn { get; set; } = new(PortalSignInOutcome.SignedIn, DateTime.Today.AddHours(14).AddMinutes(2));

    public int SignIns { get; private set; }

    public PortalSignOutResult NextSignOut { get; set; } = new(PortalSignOutOutcome.Cleared);

    public int SignOuts { get; private set; }

    public List<PortalAccessRow> AccessRows { get; } = [];

    public bool AccessFails { get; set; }

    public PortalDownloadResult NextDownload { get; set; } = new(true, "Course Planner.pdf", 12, PortalProblem.None);

    public TaskCompletionSource<PortalDownloadResult>? DownloadGate { get; set; }

    public List<PortalDownloadProgress> DownloadSteps { get; } = [];

    public List<CardItem> Downloads { get; } = [];

    public PortalStatusInfo PortalStatus() => Portal;

    public string PortalSeedUrl() => Portal.SeedSaved ? Portal.SavedSeed : Portal.SuggestedSeed;

    public string? SetPortalSeedUrl(string url)
    {
        if (SeedRefusal is not null) return SeedRefusal;
        SavedSeeds.Add(url);
        Portal = Portal with { SavedSeed = url };
        return null;
    }

    /// <summary>What <see cref="PortalFiles"/> says, and the look for the courses after a sign-in (12-29).</summary>
    public PortalFilesInfo Files { get; set; } = PortalFilesInfo.NotAvailable;

    public TaskCompletionSource<IReadOnlyList<string>?>? FindGate { get; set; }

    public PortalFilesInfo PortalFiles() => Files;

    public Task<IReadOnlyList<string>?> PortalFindCoursesAsync() => FindGate?.Task ?? Task.FromResult<IReadOnlyList<string>?>(null);

    public Task<PortalSignInResult> PortalSignInAsync(CancellationToken ct)
    {
        SignIns++;
        if (SignInGate is not null) return SignInGate.Task;
        if (NextSignIn.Outcome == PortalSignInOutcome.SignedIn)
            Portal = Portal with { Login = PortalLoginState.SignedIn, SignedInAt = NextSignIn.At, HasBrowserData = true };
        return Task.FromResult(NextSignIn);
    }

    public Task<PortalSignOutResult> PortalSignOutAsync()
    {
        SignOuts++;
        if (NextSignOut.Outcome is PortalSignOutOutcome.Cleared or PortalSignOutOutcome.ClearedAfterRestart)
        {
            Portal = Portal with
            {
                Login = PortalLoginState.SignedOut,
                SignedInAt = null,
                HasBrowserData = NextSignOut.Outcome == PortalSignOutOutcome.ClearedAfterRestart,
            };
        }

        return Task.FromResult(NextSignOut);
    }

    public async Task<PortalReadResult> PortalReadAsync(IProgress<PortalReadProgress>? progress = null, CancellationToken ct = default)
    {
        PortalReads++;
        ReadCancelled = false;
        foreach (var step in ProgressToReport) progress?.Report(step);

        PortalReadResult result;
        if (ReadGate is { } gate)
        {
            using var registration = ct.Register(() =>
            {
                ReadCancelled = true;
                gate.TrySetResult(new PortalReadResult("41", DateTime.Now, 0, 24, 0, 0, 0, 0, 0, 0, 0, 0,
                    PortalProblem.Cancelled, PortalNextStep.None));
            });
            result = await gate.Task;
        }
        else
        {
            result = NextRead ?? throw new InvalidOperationException("the bridge fell over");
        }

        if (!ReadCancelled)
        {
            PortalRows.InsertRange(0, NextReadRows);
            NextReadRows.Clear();
        }

        if (result.Problem == PortalProblem.Expired) Portal = Portal with { Login = PortalLoginState.Expired, SignedInAt = null };
        return result;
    }

    public async Task<PortalDownloadResult> PortalDownloadAsync(CardItem item, IProgress<PortalDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        Downloads.Add(item);
        foreach (var step in DownloadSteps) progress?.Report(step);
        var result = DownloadGate is { } gate ? await gate.Task.WaitAsync(ct) : NextDownload;
        if (result.Ok) PortalRows.Remove(item);
        return result;
    }

    public IReadOnlyList<PortalAccessRow> PortalAccessLog(int count) =>
        AccessFails ? throw new InvalidOperationException("SQLite Error 14: unable to open database file") : AccessRows.Take(count).ToList();
}
