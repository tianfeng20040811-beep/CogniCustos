using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 03 (8.2, F13 and F14): "Not taken", the recycle bin, what is kept, and the three dialogs.</summary>
internal static partial class Program
{
    private static void PortalBinTests()
    {
        Test("set_aside_fold_lists_what_was_not_taken_and_puts_it_back", (vm, w) =>
        {
            vm.Navigate(NavPage.Inbox);
            vm.ReloadBoards();
            Pump();
            var fold = w.GetVisualDescendants().OfType<StackPanel>().First(s => s.Name == "InboxSetAside");
            var list = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "InboxSetAsideList");
            Check(fold.IsEffectivelyVisible && !list.IsEffectivelyVisible, "the fold is not shown folded");
            Check(vm.PortalBin.SetAsideHeader == string.Format(Localizer.Get("Inbox.SetAside.Header"), 2), $"header: {vm.PortalBin.SetAsideHeader}");
            vm.PortalBin.ToggleSetAsideCommand.Execute(null);
            Pump();
            Check(list.IsEffectivelyVisible, "the fold did not open");
            var buttons = list.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "SetAsidePutBack").ToList();
            Check(buttons.Count == 2 && buttons.Count(b => b.IsEnabled) == 1, $"{buttons.Count} put-back buttons, {buttons.Count(b => b.IsEnabled)} enabled");
            var late = vm.PortalBin.SetAside.First(i => !i.CanPutBack);
            Check(late.WhyNot == Localizer.Get("Portal.Error.TooLate") && late.Line.Contains(Localizer.Get("Inbox.SetAside.Reason.Overdue")), $"late row: {late.Line} / {late.WhyNot}");
            var ok = vm.PortalBin.SetAside.First(i => i.CanPutBack);
            Check(ok.Line.Contains("ABC101") && ok.Line.Contains(string.Format(Localizer.Get("Inbox.SetAside.Left"), 5)), $"row: {ok.Line}");
            ok.PutBackCommand.Execute(null);
            Pump();
            Check(vm.Toast == Localizer.Get("Portal.Toast.PutBack") && vm.PortalBin.SetAside.Count == 1, "put back did not say so or did not leave the list");
        });

        Test("portal_settings_show_what_is_kept_and_the_bin", (vm, w) =>
        {
            vm.OpenSettingsSection("Section.Portal");
            vm.ReloadBoards();
            Pump();
            var stored = w.GetVisualDescendants().OfType<StackPanel>().First(s => s.Name == "PortalStored");
            Check(stored.IsEffectivelyVisible, "what is kept is not shown");
            Check(vm.PortalBin.StoredPages == string.Format(Localizer.Get("Portal.Stored.Pages"), 14)
                  && vm.PortalBin.StoredCards == string.Format(Localizer.Get("Portal.Stored.Cards"), 2, 2), "the counts are wrong");
            Check(vm.PortalBin.BinLink == string.Format(Localizer.Get("Portal.Bin.Link"), 2), $"link: {vm.PortalBin.BinLink}");
            vm.PortalBin.ToggleBinCommand.Execute(null);
            Pump();
            var rows = vm.PortalBin.Bin.ToList();
            Check(rows.Count == 2 && rows.Count(r => r.IsCard) == 1, "the bin rows are wrong");
            Check(rows.First(r => !r.IsCard).Title == string.Format(Localizer.Get("Portal.Bin.PagesTitle"),
                WhenText.Stamp(rows.First(r => !r.IsCard).Row.ReadAt!.Value, DateTime.Today), 6), "the pages row is not worded");   // R11 (C11)

            // 立即删除 asks once, then deletes that one entry
            rows.First(r => !r.IsCard).DeleteCommand.Execute(null);
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.PortalBinDelete && vm.Dialog.Buttons.Count == 2, "立即删除 did not ask");
            vm.Dialog.Buttons[0].Command.Execute(null);
            Pump();
            Check(!vm.Dialog.IsOpen && vm.PortalBin.Bin.Count == 1 && vm.Toast == string.Format(Localizer.Get("Portal.Bin.Done"), 1), "the entry was not deleted");

            // 恢复 puts the card back
            vm.PortalBin.Bin[0].RestoreCommand.Execute(null);
            Pump();
            Check(vm.PortalBin.Bin.Count == 0 && vm.Toast == Localizer.Get("Portal.Toast.PutBack"), "restore did not put it back");
            Check(w.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "PortalBinEmpty").IsEffectivelyVisible, "the empty bin says nothing");
        });

        Test("bin_question_has_three_answers_and_any_answer_counts", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            shell.ReloadBoards();
            source.DemoBinAsk = new PortalBinAsk(2, DateTime.Today.AddDays(-31), ["c:demo-bin-1", "p:7"]);
            shell.TickPortal(DateTime.Now);
            Check(shell.Dialog.IsOpen && shell.Dialog.Kind == DialogKind.PortalBinAsk && shell.Dialog.Buttons.Count == 3, "the 30-day question did not open with three buttons");
            Check(source.DemoBinAnswers == 1, "opening the question did not count as answered");
            shell.CloseTopmost();   // Escape = not now
            Check(!shell.Dialog.IsOpen && source.PortalBin().Count == 2, "Escape deleted something or did not close");

            source.DemoBinAsk = new PortalBinAsk(2, DateTime.Today.AddDays(-31), ["c:demo-bin-1", "p:7"]);
            shell.TickPortal(DateTime.Now);
            shell.Dialog.Buttons[2].Command.Execute(null);   // show me
            Check(shell.SettingsOpen && shell.PortalBin.BinOpen, "show me did not open the bin");

            shell.CloseOverlays();
            source.DemoBinAsk = new PortalBinAsk(2, DateTime.Today.AddDays(-31), ["c:demo-bin-1", "p:7"]);
            shell.TickPortal(DateTime.Now);
            shell.Dialog.Buttons[0].Command.Execute(null);   // empty it
            Check(source.PortalBin().Count == 0 && shell.Toast == string.Format(Localizer.Get("Portal.Bin.Done"), 2), "empty it did not delete the two entries");
        });

        // 12-24: 「今天 22:10 读过」 stayed on the page after midnight
        Test("day_words_are_built_again_after_midnight", (_, _) =>
        {
            var shell = new ShellViewModel(new DemoShellDataSource());
            shell.ReloadBoards();
            var now = DateTime.Now;
            shell.TickPortal(now);
            int line = 0, portal = 0, study = 0;
            shell.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ShellViewModel.MailStatusText)) line++; };
            shell.Settings.Portal.PropertyChanged += (_, e) => { if (e.PropertyName is null or "" or "LastReadText") portal++; };
            shell.Study.Documents.CollectionChanged += (_, _) => study++;
            var first = shell.Inbox.FirstOrDefault();
            Check(first is not null && shell.Study.Documents.Count > 0, "the sample has no card or no document");
            shell.TickPortal(now.AddSeconds(30));
            Check(line == 0 && portal == 0 && study == 0 && ReferenceEquals(shell.Inbox.FirstOrDefault(), first), "a tick on the same day built the pages again");
            shell.TickPortal(now.AddDays(1));
            Check(line > 0, "the mail line under To confirm keeps yesterday's words");
            Check(portal > 0, "the portal's last read keeps yesterday's words");
            Check(study > 0, "the document list keeps yesterday's words");
            Check(shell.Inbox.Count > 0 && !ReferenceEquals(shell.Inbox[0], first), "the cards keep yesterday's words");
        });

        Test("empty_the_bin_and_clear_what_was_read_each_ask_first", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            shell.ReloadBoards();
            shell.PortalBin.PurgeAllCommand.Execute(null);
            Check(shell.Dialog.Kind == DialogKind.PortalBinAsk && shell.Dialog.Buttons.Count == 2, "全部清理 should ask with two buttons");
            Check(source.DemoBinAnswers == 0, "全部清理 counted as answering the 30-day question");
            shell.Dialog.CancelCommand.Execute(null);
            shell.PortalBin.ClearCommand.Execute(null);
            Check(shell.Dialog.Kind == DialogKind.PortalClear && shell.Dialog.Body == string.Format(Localizer.Get("Portal.Clear.Body"), 2, 2, 2, 14),
                $"the clear dialog: {shell.Dialog.Body}");
            shell.Dialog.Buttons[0].Command.Execute(null);
            Check(shell.Toast == Localizer.Get("Portal.Clear.Done") && shell.PortalBin.SetAside.Count == 0 && shell.PortalBin.Bin.Count == 0, "clearing did not clear");
        });
    }
}
