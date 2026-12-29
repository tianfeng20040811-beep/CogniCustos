using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 06 (8.2, P1 part): the knowledge base tab, importing with a preview, and sources under an answer.</summary>
internal static partial class Program
{
    private static void KnowledgeTests()
    {
        // user test 12-06 (#1): the knowledge base is its own navigation item; Study keeps two tabs
        Test("study_tabs_switch_between_three_views", (vm, w) =>
        {
            vm.Navigate(NavPage.Knowledge);
            Pump();
            Check(vm.Study.ShowKnowledge && !vm.Study.ShowReview && !vm.Study.ShowDocuments && vm.IsKnowledgePage, "the knowledge item does not show the knowledge base");
            Check(vm.NavLearning.Single(i => i.Page == NavPage.Knowledge).IsActive && !vm.NavLearning.Single(i => i.Page == NavPage.Study).IsActive,
                "the knowledge item is not the marked one");
            Check(w.GetVisualDescendants().OfType<Button>().All(b => b.Name != "StudyTabKnowledge"), "Study still has a knowledge tab");
            vm.Navigate(NavPage.Study);
            Pump();
            Check(vm.Study.ShowDocuments && !vm.Study.ShowKnowledge, "Study did not go back to its documents");
            vm.Study.ShowReviewCommand.Execute(null);
            Check(vm.Study.ShowReview && !vm.Study.ShowKnowledge, "the review tab did not take over");
            // the reader open: the item still goes straight to the knowledge base
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            vm.Navigate(NavPage.Knowledge);
            Pump();
            Check(!vm.Reader.IsOpen && vm.Study.ShowKnowledge && vm.IsKnowledgePage, "with the reader open the item did not reach the knowledge base");
        });

        Test("knowledge_tab_lists_materials_newest_first", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowKnowledgeCommand.Execute(null);
            Pump();
            var rows = vm.Study.Knowledge.Rows;
            Check(rows.Count == 6 && rows.Zip(rows.Skip(1)).All(p => p.First.Info.AddedAt >= p.Second.Info.AddedAt), "the list is not newest first");
            Check(rows[0].IsSelected, "the first material is not selected");
            Check(vm.Study.HeaderSummary == vm.Study.Knowledge.Summary, "the page summary is not the knowledge base's");
            var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "KnowledgeListCard");
            Check(card.IsEffectivelyVisible, "the list card is not on screen");
            var import = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "KnowledgeImport");
            Check(import.IsEffectivelyVisible && import.Bounds.Height >= 36, "「Import」 is missing or under 36 high");
            var missing = rows.First(r => r.Info.FileMissing);
            Check(missing.HasWarning && missing.Warning == Localizer.Get("Knowledge.Row.FileMissing") && !missing.CanOpen,
                "a material whose file is gone must say so and offer no 「Open」");
        });

        Test("knowledge_empty_says_how_to_fill_it", (_, _) =>
        {
            var shell = new ShellViewModel(new RecordingSource());
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.Navigate(NavPage.Study);
                shell.Study.ShowKnowledgeCommand.Execute(null);
                Pump();
                var empty = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "KnowledgeEmpty");
                var button = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "KnowledgeEmptyImport");
                Check(shell.Study.ShowKnowledgeEmpty && empty.IsEffectivelyVisible && button.IsEffectivelyVisible, "the empty card is not shown");
                Check(!window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "KnowledgeImport").IsEffectivelyVisible,
                    "the header button shows with nothing stored");
            }
            finally
            {
                window.Close();
            }
        });

        Test("knowledge_import_reads_previews_and_adds_only_on_confirm", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowKnowledgeCommand.Execute(null);
            _ = vm.ImportMaterialsAsync([@"D:\made-up\SAD week 6.pdf"]);
            PumpUntil(() => vm.Import?.IsPreview == true);
            var import = vm.Import!;
            var row = import.Rows.Single();
            Check(row.State == string.Format(Localizer.Get("Import.Row.Ready"), 12, 41)
                  && row.Notes.Contains(string.Format(Localizer.Get("Import.Row.EmptyPages"), "7")), $"the preview reads '{row.State}' / '{row.Notes}'");
            Check(vm.Study.Knowledge.Rows.Count == 6, "something was added before the confirmation");
            var overlay = w.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "ImportOverlay");
            Check(overlay.IsEffectivelyVisible && import.CanConfirm && import.ConfirmText == Localizer.Get("Import.Confirm.One"), "the confirm button is not ready");
            import.ConfirmCommand.Execute(null);
            PumpUntil(() => vm.Import is null);
            Check(vm.Study.Knowledge.Rows.Count == 7 && vm.Study.Knowledge.Selected?.Name == "SAD week 6.pdf", "the material was not added and selected");
            Check(vm.Study.Knowledge.Notice == string.Format(Localizer.Get("Knowledge.Imported.One"), "SAD week 6.pdf", 12, 41), vm.Study.Knowledge.Notice);
        });

        Test("knowledge_import_cancel_adds_nothing", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowKnowledgeCommand.Execute(null);
            _ = vm.ImportMaterialsAsync([@"D:\made-up\notes.md"]);
            PumpUntil(() => vm.Import?.IsPreview == true);
            vm.Import!.CancelCommand.Execute(null);
            Pump();
            Check(vm.Import is null && vm.Study.Knowledge.Rows.Count == 6, "cancelling added something or left the dialog open");
            Check(vm.Study.Knowledge.Notice == Localizer.Get("Import.Cancelled"), "the cancel was not said");
        });

        Test("knowledge_import_can_be_put_aside_while_it_reads", (_, _) =>
        {
            var source = new RecordingSource { ImportGate = new TaskCompletionSource(), NextImport = new KnowledgeImportResult([], [], null) };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            try
            {
                shell.Navigate(NavPage.Knowledge);
                _ = shell.ImportMaterialsAsync([@"D:\made-up\week 3.pdf"]);
                Pump();
                Check(shell.ImportOpen && shell.Import!.IsReading && Find<Button>(window, "ImportPutAside").IsEffectivelyVisible, "no way to put it aside while it reads");
                shell.PutImportAsideCommand.Execute(null);
                Pump();
                Check(!shell.ImportOpen && shell.ImportAside && shell.Import!.IsReading && Find<StackPanel>(window, "ImportAside").IsEffectivelyVisible, "putting it aside stopped it, or it is not on the page");

                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Pump();
                Check(shell.Import is { IsReading: true }, "Esc on another page cancelled the reading");
                _ = shell.ImportMaterialsAsync([@"D:\made-up\week 4.pdf"]);
                Check(shell.ImportOpen && shell.Import!.Rows.Single().Name == "week 3.pdf", "a second import dropped the first");

                shell.PutImportAsideCommand.Execute(null);
                shell.Navigate(NavPage.Calendar);
                source.ImportGate!.SetResult();
                PumpUntil(() => shell.Import?.IsPreview == true);
                Check(shell.IsCalendarPage && !shell.ImportOpen && shell.Toast == Localizer.Get("Import.Aside.Notice"), $"the notice reads '{shell.Toast}'");
                shell.ShowImportCommand.Execute(null);
                Check(shell.ImportOpen && !shell.ImportAside && !shell.PutImportAsideCommand.CanExecute(null), "Show did not bring the preview");
                shell.Import!.CancelCommand.Execute(null);
                Check(shell.Import is null && !shell.ImportAside, "cancel left something");

                // a scan with nothing to read must not be announced as read
                source.NextImport = null;
                source.ImportGate = new TaskCompletionSource();
                _ = shell.ImportMaterialsAsync([@"D:\made-up\scan week 2.pdf"]);
                Pump();
                shell.PutImportAsideCommand.Execute(null);
                source.ImportGate.SetResult();
                PumpUntil(() => shell.Import?.IsPreview == true);
                Check(shell.Toast == Localizer.Get("Import.Aside.FailedNotice") && shell.ImportAsideText == Localizer.Get("Import.Aside.Failed"),
                    $"an import with nothing to add says '{shell.Toast}' and '{shell.ImportAsideText}'");
                shell.Import!.CancelCommand.Execute(null);
            }
            finally { window.Close(); }
        });

        Test("knowledge_import_refuses_a_scan_with_a_reason", (vm, w) =>
        {
            _ = vm.ImportMaterialsAsync([@"D:\made-up\scan week 2.pdf"]);
            PumpUntil(() => vm.Import?.IsPreview == true);
            var row = vm.Import!.Rows.Single();
            Check(row.Failed && row.FailureText == Localizer.Get("Import.Problem.NoText"), $"the reason reads '{row.FailureText}'");
            Check(!vm.Import.CanConfirm, "a scan with no text can be confirmed");
            vm.Import.CancelCommand.Execute(null);
        });

        Test("knowledge_remove_takes_two_presses", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowKnowledgeCommand.Execute(null);
            Pump();
            var knowledge = vm.Study.Knowledge;
            var row = knowledge.Rows.First(r => r.Info.Origin == KnowledgeOrigin.AiSummary);
            Check(row.RemoveTip == Localizer.Get("Knowledge.Delete.TipNoFile"), "a summary must warn it cannot be brought back");
            row.RemoveCommand.Execute(null);
            Check(row.Armed && knowledge.Rows.Count == 6, "one press must only arm the row");
            row.RemoveCommand.Execute(null);
            Check(knowledge.Rows.Count == 5 && knowledge.Rows.All(r => r.Info.Id != row.Info.Id), "the second press did not remove it");
            Check(knowledge.Notice == string.Format(Localizer.Get("Knowledge.Deleted"), row.Name), knowledge.Notice);
        });

        // 12-17, the coordinator's second knowledge fix: a mail put into the knowledge base is shown as a mail and says where it was
        // read; removing it says its text stays on this computer and where that is cleared. A portal page is cleared on the portal's
        // page; one whose text is gone (it names no source) keeps the old warning.
        Test("knowledge_a_mail_put_in_says_where_it_came_from_and_where_its_text_goes", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowKnowledgeCommand.Execute(null);
            Pump();
            var knowledge = vm.Study.Knowledge;
            var row = knowledge.Rows.First(r => r.Info.Origin == KnowledgeOrigin.Mail);
            row.SelectCommand.Execute(null);
            Pump();
            var portalPage = new KnowledgeRow(row.Info with { Origin = KnowledgeOrigin.PortalPage, From = "https://portal.abc-uni.example/ABC123" },
                knowledge);
            var gone = new KnowledgeRow(row.Info with { From = null }, knowledge);
            // line E's 2-3 filters: a portal page's text is an original from the portal, as it was before it had its own origin
            Check(portalPage.TypeKey == "originals" && portalPage.SourceKey == "portal", $"a portal page filters as '{portalPage.TypeKey}', '{portalPage.SourceKey}'");
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                Check(row.OriginText == Localizer.Get("Knowledge.Origin.Mail"), $"{language}: the tag reads '{row.OriginText}'");
                Check(row.Info.From is { Length: > 0 } && knowledge.PreviewFrom == string.Format(Localizer.Get("Knowledge.Preview.From.Mail"), row.Info.From),
                    $"{language}: the preview says '{knowledge.PreviewFrom}'");
                var privacy = string.Format(Localizer.Get("Knowledge.Delete.TipRead"), Localizer.Get("Section.Privacy"), Localizer.Get("Privacy.ClearRead.Link"));
                Check(row.RemoveTip == privacy, $"{language}: the tip reads '{row.RemoveTip}'");
                Check(portalPage.OriginText == Localizer.Get("Knowledge.Origin.PortalPage"), $"{language}: a portal page's tag reads '{portalPage.OriginText}'");
                var portal = string.Format(Localizer.Get("Knowledge.Delete.TipRead"), Localizer.Get("Section.Portal"), Localizer.Get("Portal.Clear.Link"));
                Check(portalPage.RemoveTip == portal, $"{language}: a portal page's tip reads '{portalPage.RemoveTip}'");
                Check(gone.RemoveTip == Localizer.Get("Knowledge.Delete.TipNoFile"), $"{language}: a text that is gone reads '{gone.RemoveTip}'");
            }

            row.RemoveCommand.Execute(null);
            row.RemoveCommand.Execute(null);
            Check(knowledge.Rows.All(r => r.Info.Id != row.Info.Id), "the second press did not remove the mail");
            Check(knowledge.Notice == string.Format(Localizer.Get("Knowledge.DeletedRead"), row.Name, Localizer.Get("Section.Privacy"),
                Localizer.Get("Privacy.ClearRead.Link")), knowledge.Notice);
        });

        Test("knowledge_review_rows_cannot_be_removed_and_lead_to_the_sheet", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowKnowledgeCommand.Execute(null);
            Pump();
            var row = vm.Study.Knowledge.Rows.First(r => r.Info.Origin == KnowledgeOrigin.ReviewSheet);
            Check(!row.CanRemove && row.IsReview, "a review-sheet row offers removal");
            row.ReviewCommand.Execute(null);
            Check(vm.Study.ShowReview, "「Go to the review sheet」 did not switch tabs");
        });

        Test("answer_sources_show_as_tags_under_the_answer", (_, _) =>
        {
            var sources = new List<AnswerSourceInfo>
            {
                new("1", "SAD lecture 3.pdf", KnowledgeOrigin.Local, 2, "11", false),
                new("2", "use case notes.md", KnowledgeOrigin.Local, null, "12", false),
            };
            var source = new RecordingSource { NextReply = new AssistantReply("Actors are outside the system.", []) { Sources = sources } };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.AskSuggestionCommand.Execute("What is an actor?");
                PumpUntil(() => shell.Chat.Any(m => m.IsAssistant && !m.IsPending));
                Pump();
                var answer = shell.Chat.Last(m => m.IsAssistant);
                Check(answer.HasSources && answer.Sources.Count == 2, "the sources did not reach the message");
                Check(answer.Sources[0].PageText == "· " + string.Format(Localizer.Get("Source.Page"), 2) && !answer.Sources[1].HasPage,
                    "the page shows on the wrong tag");
                var chips = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("sourceChip") && b.IsEffectivelyVisible).ToList();
                Check(chips.Count == 2 && chips.All(c => c.Bounds.Height >= 32), "the tags are not on screen, or under 32 high");
                Check(answer.Note is null, "the sources were also written as a note");
            }
            finally
            {
                window.Close();
            }
        });

        Test("answer_sources_beyond_four_are_folded", (_, _) =>
        {
            var message = new ChatMessage(ChatRole.Assistant, "answer");
            message.SetSources(Enumerable.Range(1, 6).Select(i => new AnswerSourceInfo(i.ToString(), $"doc {i}.pdf", KnowledgeOrigin.Local, i, null, false)).ToList(),
                _ => Task.CompletedTask);
            Check(message.ShownSources.Count() == 4 && message.HasMoreSources
                  && message.MoreSourcesText == string.Format(Localizer.Get("Source.More"), 2), "more than four are not folded");
            message.ShowAllSourcesCommand.Execute(null);
            Check(message.ShownSources.Count() == 6 && !message.HasMoreSources, "「N more」 did not show the rest");
        });

        Test("answer_source_opens_the_reader_at_its_page", (vm, w) =>
        {
            _ = vm.OpenKnowledgeAsync("1", 2);
            PumpUntil(() => vm.Reader.IsOpen);
            Check(vm.Reader.IsOpen && vm.Reader.CurrentPage == 2 && vm.Reader.DocumentPath == DemoShellDataSource.DemoSadPath,
                $"the reader is on page {vm.Reader.CurrentPage} of '{vm.Reader.DocumentPath}'");
            _ = vm.OpenKnowledgeAsync("1", 3);
            Pump();
            Check(vm.Reader.CurrentPage == 3, "the same file open again only turns the page");
        });

        Test("answer_source_without_a_file_opens_the_knowledge_tab", (vm, w) =>
        {
            _ = vm.OpenKnowledgeAsync("3", null);
            Pump();
            Check(vm.IsStudyPage && vm.Study.ShowKnowledge && vm.Study.Knowledge.Selected?.Info.Id == "3",
                "a summary did not open the knowledge tab with it selected");
            _ = vm.OpenKnowledgeAsync("5", 4);
            Pump();
            Check(vm.Study.Knowledge.Selected?.Info.Id == "5" && vm.Study.Knowledge.Notice == Localizer.Get("Source.FileMissing"),
                "a moved file must say so on the knowledge tab");
        });

        Test("answer_source_of_a_removed_material_says_so", (vm, w) =>
        {
            var chip = new SourceChip(new AnswerSourceInfo("999", "gone.pdf", KnowledgeOrigin.Local, 1, null, false), false, _ => Task.CompletedTask);
            _ = vm.OpenKnowledgeAsync("999", 1, chip);
            Pump();
            Check(chip.IsGone && !chip.OpenCommand.CanExecute(null) && chip.Tip == Localizer.Get("Source.Gone"), "a removed material's tag is still live");
        });
    }
}
