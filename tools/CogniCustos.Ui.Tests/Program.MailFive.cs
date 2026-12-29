using Avalonia.Controls;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 48, 4-6: the five things about mail.</summary>
internal static partial class Program
{
    private static void MailFiveTests()
    {
        Test("mail_read_says_which_mail_of_how_many", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                var hold = new TaskCompletionSource();
                var source = new RecordingSource
                {
                    MailReadGate = hold,
                    MailStatusAnswer = MailStatusInfo.NotWired with { Available = true, FolderPath = @"C:\made-up", FolderName = "made-up", FolderFiles = 3 },
                };
                var shell = new ShellViewModel(source);
                shell.SetLanguageCommand.Execute(lang);
                shell.CheckMailCommand.Execute(null);
                Pump();
                Check(shell.MailStatusText == Localizer.Get("Mail.Status.Reading"), $"{lang}: before the first mail it says '{shell.MailStatusText}'");
                source.MailProgress!.Report((2, 7));
                Pump();
                Check(shell.MailStatusText == string.Format(Localizer.Get("Mail.Status.ReadingAt"), 2, 7), $"{lang}: the status line is '{shell.MailStatusText}'");
                Check(shell.Settings.EmailRetrieval.LastReadText == string.Format(Localizer.Get("Mail.ReadingAt"), 2, 7), $"{lang}: the settings line is '{shell.Settings.EmailRetrieval.LastReadText}'");
                hold.SetResult();
                Pump();
                source.MailProgress!.Report((7, 7)); // posted late
                Pump();
                Check(!shell.MailReading && shell.MailStatusText == MailText.LastRead(source.MailReadAnswer, DateTime.Now), $"{lang}: after the read it says '{shell.MailStatusText}'");
                Check(shell.Settings.EmailRetrieval.LastReadText != string.Format(Localizer.Get("Mail.ReadingAt"), 7, 7), $"{lang}: after the read the settings line is '{shell.Settings.EmailRetrieval.LastReadText}'");
            }
        });

        Test("to_confirm_shows_one_source_and_counts_all", (vm, w) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                vm.SetLanguageCommand.Execute(lang);
                ShellScenarios.Apply(vm, "inbox-portal");
                Pump();
                var all = vm.Inbox.Count;
                var keys = vm.InboxSources.Select(s => s.Key).ToList();
                Check(all > 2 && vm.InboxShown.SequenceEqual(vm.Inbox) && keys.Count > 2 && keys[0] == "" && vm.InboxSources[0].IsChosen, $"{lang}: {all} cards, choices {string.Join(",", keys)}");
                Check(vm.InboxSources[0].Label == string.Format(Localizer.Get("Inbox.Source.All"), all), $"{lang}: the first choice says '{vm.InboxSources[0].Label}'");
                Check(Find<Border>(w, "InboxSources").IsEffectivelyVisible && Buttons(w, "InboxSources") == keys.Count, $"{lang}: the choices are not drawn");
                foreach (var key in keys.Skip(1))
                {
                    vm.ChooseInboxSourceCommand.Execute(key);
                    Pump();
                    var option = vm.InboxSources.Single(s => s.Key == key);
                    var shown = vm.InboxShown.Count;
                    Check(shown > 0 && vm.InboxShown.All(e => e.SourceKey == key) && shown == vm.Inbox.Count(e => e.SourceKey == key) && option.IsChosen
                          && option.Label == string.Format(Localizer.Get("Inbox.Source." + key), shown), $"{lang}: {key} shows {shown}, says '{option.Label}'");
                    Check(vm.Inbox.Count == all && vm.PendingCount == all, $"{lang}: choosing {key} changed the number of cards waiting");
                    Check(Find<ItemsControl>(w, "InboxList").ItemCount == shown, $"{lang}: the page draws {Find<ItemsControl>(w, "InboxList").ItemCount} cards for {key}");
                }

                // brought to a card of another source: every card shows again
                vm.ChooseInboxSourceCommand.Execute("mail");
                Check(vm.RevealPending(vm.Inbox.First(e => e.SourceKey == "portal").Head.Ref!) && vm.InboxShown.Count == all, $"{lang}: a portal card is hidden when jumped to");
                // left and come back: the number beside the page's name and the page agree
                vm.ChooseInboxSourceCommand.Execute("mail");
                vm.Navigate(NavPage.Today);
                vm.Navigate(NavPage.Inbox);
                Check(vm.InboxShown.Count == all, $"{lang}: coming back shows {vm.InboxShown.Count} of {all}");
            }
        });

        Test("to_confirm_source_left_empty_says_so", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "inbox-portal");
            Pump();
            vm.ChooseInboxSourceCommand.Execute("mail");
            Pump();
            for (var i = 0; i < 20 && vm.InboxShown.Count > 0; i++)
            {
                vm.IgnoreIncomingCommand.Execute(vm.InboxShown[0]);
                Pump();
                if (vm.Dialog.IsOpen) vm.Dialog.Buttons.First(b => b.Primary).Command.Execute(null);
                Pump();
            }

            Check(vm.InboxShown.Count == 0 && vm.Inbox.Count > 0 && vm.InboxSourceIsEmpty, $"{vm.InboxShown.Count} mail cards are left of {vm.Inbox.Count}");
            Check(Find<TextBlock>(w, "InboxSourceEmpty").IsEffectivelyVisible && Find<Border>(w, "InboxSources").IsEffectivelyVisible, "the page is blank and does not say why");
            Check(vm.InboxSources.Any(s => s is { Key: "mail", IsChosen: true }), "the chosen source went away while it is chosen");
            vm.ChooseInboxSourceCommand.Execute("");
            Pump();
            Check(vm.InboxShown.Count == vm.Inbox.Count && !vm.InboxSourceIsEmpty && vm.InboxSources.All(s => s.Key != "mail"), "all does not show the rest");
        });

        NotReadTests();
        MailWatchTests();
        MailDoubtTests();
    }

    private static void MailDoubtTests()
    {
        Test("mail_tag_shows_on_the_card_and_the_report_and_goes_with_it_is_not", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "inbox-mail-doubt"); // once: a second read of the demo finds nothing new
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                vm.SetLanguageCommand.Execute(lang);
                Pump();
                var cards = vm.Inbox.Where(e => e.HasDoubt).ToList();
                var rows = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Find<ItemsControl>(w, "InboxList")).OfType<WrapPanel>().Where(p => p.Name == "InboxMailDoubt" && p.IsEffectivelyVisible).ToList();
                Check(cards.Count == 2 && rows.Count == 2, $"{lang}: {cards.Count} cards have a tag, {rows.Count} are drawn");
                var careful = cards.Single(c => c.DoubtIsCareful);
                Check(careful.DoubtText == Localizer.Get("Mail.Doubt.Suspicious") && careful.DoubtWhy == Localizer.Get("Mail.Doubt.SuspiciousWhy")
                      && cards.Single(c => !c.DoubtIsCareful).DoubtText == Localizer.Get("Mail.Doubt.Ad"), $"{lang}: the tags say {string.Join(" / ", cards.Select(c => c.DoubtText))}");
                var address = careful.Mail!.SenderAddress;
                var waiting = vm.Inbox.Count;
                vm.NotDoubtCommand.Execute(careful);
                Pump();
                Check(vm.Toast == string.Format(Localizer.Get("Mail.Doubt.Trusted"), address) && vm.Inbox.Count == waiting && vm.Inbox.Count(e => e.HasDoubt) == 1, $"{lang}: it said '{vm.Toast}', {vm.Inbox.Count(e => e.HasDoubt)} tags are left");

                // the report of the read: the tag under the row, and 「不是」 there
                vm.OpenMailReportCommand.Execute(null);
                Pump();
                var row = vm.MailReport.Rows.Single(r => r.HasDoubt);
                Check(row.DoubtText == Localizer.Get("Mail.Doubt.Ad") && vm.MailReport.AdRows.All(r => !r.HasDoubt), $"{lang}: the row says '{row.DoubtText}'");
                row.NotDoubtCommand!.Execute(null);
                Pump();
                Check(vm.MailReport.IsOpen && vm.MailReport.Rows.All(r => !r.HasDoubt) && vm.Inbox.All(e => !e.HasDoubt), $"{lang}: the tag is still there");
                vm.MailReport.Close();

                // taken off the list in Settings, the tags are back
                var trusted = vm.Settings.EmailRetrieval.Rules.Trusted;
                Check(trusted.Entries.Count == 2 && trusted.Entries.Any(e => e.Entry == address), $"{lang}: the list has {trusted.Entries.Count}");
                foreach (var entry in trusted.Entries.ToList()) entry.RemoveCommand.Execute(null);
                vm.Navigate(NavPage.Inbox);
                Pump();
                Check(vm.Inbox.Count(e => e.HasDoubt) == 2, $"{lang}: the tags are not back");
            }
        });
    }

    private static void MailWatchTests()
    {
        Test("mail_that_arrived_is_read_by_itself_and_only_counted_in_the_notification", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var (shell, source) = NotifyShell();
                source.MailStatusAnswer = new MailStatusInfo(true, "D:\\made-up", "made-up", 3, MailProblem.None, false, 0, 0, false, null, 0);
                void Tick()
                {
                    shell.TickMailWatch(DateTime.Today.AddHours(9));
                    Pump();
                    Check(shell.MailWatchTask is null or { IsCompleted: true }, "the look has not ended");
                }

                Tick();
                Check(source.ArrivedReads == 0 && source.SystemNotices.Count == 0, $"{lang}: it read with nothing new ({source.ArrivedReads})");

                // while a question is answered, mail waits
                source.MailHasArrived = true;
                var waiting = new ChatMessage(ChatRole.Assistant, "…", isPending: true);
                shell.Chat.Add(waiting);
                Tick();
                Check(source.ArrivedReads == 0, $"{lang}: it read while a question was being answered");
                waiting.IsPending = false;

                source.ArrivedCards = 2;
                Tick();
                Check(source.ArrivedReads == 1 && source.SystemNotices.Count == 1, $"{lang}: {source.ArrivedReads} reads, {source.SystemNotices.Count} notifications");
                Check(source.SystemNotices[0] == (string.Format(Localizer.Get("Mail.Watch.Notice"), 2), Localizer.Get("Mail.Watch.NoticeWhere")), $"{lang}: it said '{source.SystemNotices[0]}'");
                shell.Navigate(NavPage.Calendar);
                shell.SystemNoticeClicked();
                Check(shell.IsInboxPage, $"{lang}: a click does not open To confirm");

                // nothing with a date; notifications off; the window in front; a read that could not start: nothing goes out and nothing is said
                shell.Navigate(NavPage.Calendar);
                source.ArrivedCards = 0;
                Tick();
                source.ArrivedCards = 1;
                shell.SendWindowsNotifications = false;
                Tick();
                shell.SendWindowsNotifications = true;
                shell.WindowInFront = true;
                Tick();
                source.ArrivedProblem = MailProblem.Busy;
                shell.WindowInFront = false;
                Tick();
                Check(source.ArrivedReads == 5 && source.SystemNotices.Count == 1 && shell.Toast is null or "", $"{lang}: {source.ArrivedReads} reads, {source.SystemNotices.Count} notifications, it says '{shell.Toast}'");
                shell.SystemNoticeClicked();
                Check(shell.IsCalendarPage, $"{lang}: a click with nothing new moved the page");
            }
        });

        Test("mail_watch_is_off_until_ticked_in_settings", (vm, w) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                vm.SetLanguageCommand.Execute(lang);
                vm.OpenSettingsSection("Section.EmailRetrieval");
                Pump();
                var box = Find<CheckBox>(w, "MailWatchBox");
                Check(box.IsEffectivelyVisible && box.IsChecked == false && Find<TextBlock>(w, "MailWatchNote").Text == Localizer.Get("Mail.Watch.Note"), $"{lang}: the box is {box.IsChecked}");
                box.IsChecked = true;
                Pump();
                Check(vm.Settings.EmailRetrieval.WatchOn, $"{lang}: ticking it kept nothing");
                box.IsChecked = false;
                Pump();
                Check(!vm.Settings.EmailRetrieval.WatchOn, $"{lang}: it cannot be turned off");
            }
        });
    }

    private static void NotReadTests()
    {
        Test("mail_card_stops_reading_its_sender_and_settings_lists_it", (vm, w) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                vm.SetLanguageCommand.Execute(lang);
                ShellScenarios.Apply(vm, "inbox-portal");
                Pump();
                var card = vm.Inbox.First(e => e.IsMail);
                var address = card.Mail!.SenderAddress;
                var buttons = StopButtons(w);
                Check(card.CanStopReading && buttons.Any(b => ReferenceEquals(b.DataContext, card)) && buttons.All(b => ((InboxEntry)b.DataContext!).IsMail), $"{lang}: the mail card does not offer it, or another card does ({buttons.Count})");
                var waiting = vm.Inbox.Count;
                vm.StopReadingSenderCommand.Execute(card);
                Pump();
                Check(vm.Toast == string.Format(Localizer.Get("Mail.NotRead.Stopped"), address) && vm.Inbox.Count == waiting, $"{lang}: it said '{vm.Toast}', {vm.Inbox.Count} of {waiting} cards are left");
                Check(vm.Inbox.Where(e => e.Mail?.SenderAddress == address).All(e => !e.CanStopReading) && StopButtons(w).All(b => ((InboxEntry)b.DataContext!).Mail!.SenderAddress != address), $"{lang}: the card still offers it");

                vm.OpenSettingsSection("Section.EmailRetrieval");
                Pump();
                var rules = vm.Settings.EmailRetrieval.Rules;
                var fold = Find<FoldSection>(w, "MailRulesFold");
                Check(fold.IsEffectivelyVisible && !fold.IsExpanded && fold.Summary == string.Format(Localizer.Get("Mail.Rules.Summary"), 1, 0), $"{lang}: the card in Settings is open or says '{fold.Summary}'");
                fold.IsExpanded = true;
                Pump();
                Check(rules.NotRead.Entries.Single().Entry == address && rules.NotRead.CountText == "1 / 20", $"{lang}: the list has {string.Join(",", rules.NotRead.Entries.Select(e => e.Entry))}");

                // a name is refused with the reason and stays in the box; of several, only what was not added stays
                rules.NotRead.Input = "Shop News";
                rules.NotRead.AddCommand.Execute(null);
                Check(rules.NotRead is { ErrorText: var bad, Input: "Shop News" } && bad == Localizer.Get("Mail.NotRead.Err.Bad"), $"{lang}: a name gave '{rules.NotRead.ErrorText}'");
                rules.NotRead.Input = "@shop.example\nOne Two; b@made-up.example";
                rules.NotRead.AddCommand.Execute(null);
                Pump();
                Check(rules.NotRead.Entries.Count == 3 && rules.NotRead.Input == "One Two" && rules.NotRead.ErrorText.Contains("One Two"), $"{lang}: several: {rules.NotRead.Entries.Count}, left '{rules.NotRead.Input}', '{rules.NotRead.ErrorText}'");
                Check(vm.Settings.EmailRetrieval.Important.Add(address) == ImportantAddResult.NotRead && vm.Settings.EmailRetrieval.Important.ErrorText == Localizer.Get("Mail.Imp.Err.NotRead"), $"{lang}: it can be on both lists");

                // removed, put back, removed for good: the card offers it again
                rules.NotRead.Input = string.Empty;
                rules.NotRead.Entries.First(e => e.Entry == address).RemoveCommand.Execute(null);
                Check(rules.NotRead.HasRemoved && rules.NotRead.Entries.Count == 2 && rules.NotRead.RemovedText.Contains(address), $"{lang}: removing gave '{rules.NotRead.RemovedText}'");
                rules.NotRead.PutBackCommand.Execute(null);
                Check(!rules.NotRead.HasRemoved && rules.NotRead.Entries.Count == 3, $"{lang}: it was not put back");
                foreach (var row in rules.NotRead.Entries.ToList()) row.RemoveCommand.Execute(null);
                vm.Navigate(NavPage.Inbox);
                Pump();
                Check(vm.Inbox.First(e => e.Mail?.SenderAddress == address).CanStopReading, $"{lang}: the card does not offer it again");
                fold.IsExpanded = false;
            }
        });

        Test("mail_own_words_for_ads_are_kept_and_named_in_the_report", (vm, w) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                vm.SetLanguageCommand.Execute(lang);
                vm.OpenSettingsSection("Section.EmailRetrieval");
                Pump();
                Find<FoldSection>(w, "MailRulesFold").IsExpanded = true;
                Pump();
                var words = vm.Settings.EmailRetrieval.Rules.AdWords;
                var boxes = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Find<ItemsControl>(w, "MailRuleLists")).OfType<TextBox>().Where(b => b.IsEffectivelyVisible).ToList();
                Check(boxes.Count == 3 && boxes[1].PlaceholderText == Localizer.Get("Mail.AdWords.Placeholder"), $"{lang}: {boxes.Count} boxes are drawn");
                boxes[1].Text = "促销, sale\nx";
                words.AddCommand.Execute(null);
                Pump();
                Check(words.Entries.Select(e => e.Entry).SequenceEqual(["促销", "sale"]) && words.Input == "x" && words.ErrorText.Contains(Localizer.Get("Mail.AdWords.Err.Bad")), $"{lang}: kept {string.Join("|", words.Entries.Select(e => e.Entry))}, left '{words.Input}', '{words.ErrorText}'");
                Check(vm.Settings.EmailRetrieval.Rules.Summary == string.Format(Localizer.Get("Mail.Rules.Summary"), 0, 2), $"{lang}: the heading says '{vm.Settings.EmailRetrieval.Rules.Summary}'");
                foreach (var row in words.Entries.ToList()) row.RemoveCommand.Execute(null);
                words.Input = string.Empty;
                var item = new MailReadItem("k", "Weekend sale", "Shop", "news@shop.example", null, MailVerdict.Promo, 0);
                var line = new MailReportRow(item with { AdWord = "sale" }, _ => { }).FromLine;
                Check(line.EndsWith(string.Format(Localizer.Get("Mail.AdWords.Because"), "sale")) && !new MailReportRow(item, _ => { }).FromLine.Contains(string.Format(Localizer.Get("Mail.AdWords.Because"), "sale")), $"{lang}: the row says '{line}'");
                Find<FoldSection>(w, "MailRulesFold").IsExpanded = false;
            }
        });

        Test("mail_status_line_counts_the_mails_passed_over", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var read = new MailReadResult("m1", DateTime.Now, false, 0, 4, 0, 0, 0, 0, 0, false, MailProblem.None, MailProblem.None, MailNextStep.None);
                Check(MailText.LastRead(read with { NotRead = 3 }, DateTime.Now).EndsWith(string.Format(Localizer.Get("Mail.Status.NotRead"), 3)), $"{lang}: it says '{MailText.LastRead(read with { NotRead = 3 }, DateTime.Now)}'");
                Check(!MailText.LastRead(read, DateTime.Now).Contains(Localizer.Get("Mail.Status.NotRead")[..4]), $"{lang}: it says so with none passed over");
            }
        });
    }

    private static List<Button> StopButtons(ShellWindow w) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Find<ItemsControl>(w, "InboxList")).OfType<Button>()
            .Where(b => b.Name == "InboxMailStopSender" && b.IsEffectivelyVisible).ToList();

    private static int Buttons(ShellWindow w, string name) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Find<Border>(w, name)).OfType<Button>().Count();
}

/// <summary>Design 48, 4-6 a: mail that arrived, for the tests.</summary>
internal sealed partial class RecordingSource
{
    public bool MailHasArrived;
    public int ArrivedReads, ArrivedCards;
    public MailProblem ArrivedProblem = MailProblem.None;

    public Task<bool> MailArrivedAsync(DateTime now, CancellationToken ct = default) => Task.FromResult(MailHasArrived);

    public Task<MailReadResult> MailReadArrivedAsync(IProgress<(int Done, int Total)> progress, CancellationToken ct = default)
    {
        ArrivedReads++;
        return Task.FromResult(new MailReadResult("m9", DateTime.Now, true, ArrivedCards, 0, ArrivedCards, 0, 0, 0, 0, false, ArrivedProblem, MailProblem.None, MailNextStep.None));
    }
}
