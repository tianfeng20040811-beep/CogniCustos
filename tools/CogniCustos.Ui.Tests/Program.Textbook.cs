using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 46, 2-4: 「这是教材」 at the import, and what the student's textbook says about a boxed word in Close reading.</summary>
internal static partial class Program
{
    private static ReaderBookTerm GlossaryTerm(string said = "") =>
        new(7, "12", "Software Engineering.pdf", "Baseline", "A version of the documents that has been agreed and is changed only on request.", 312, ReaderTermSource.Glossary,
            said.Length > 0 ? "基线" : "", said, CanSay: true);

    private static void NothingIsCut(Control root, string where)
    {
        foreach (var t in root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0))
            Check(t.TextLayout.TextLines.All(l => l.WidthIncludingTrailingWhitespace <= t.Bounds.Width + 1) && t.TextLayout.Height <= t.Bounds.Height + 1, $"{where}: '{t.Text}' is cut");
    }

    private static void TextbookTests()
    {
        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"textbook_the_import_asks_and_hands_the_tick_on_{lang}_{width}x{height}", (_, _) =>
            {
                Localizer.SetLanguage(lang);
                var source = new RecordingSource
                {
                    ImportItems = [
                        new KnowledgeImportItem(@"C:\made-up\Lecture 2.pdf", "Lecture 2.pdf", KnowledgeImportProblem.None, 20, 30, [], false, false),
                        new KnowledgeImportItem(@"C:\made-up\Software Engineering.pdf", "Software Engineering.pdf", KnowledgeImportProblem.None, 420, 900, [], false, false),
                        new KnowledgeImportItem(@"C:\made-up\Old book.pdf", "Old book.pdf", KnowledgeImportProblem.None, 90, 200, [], true, false, WasTextbook: true),
                        new KnowledgeImportItem(@"C:\made-up\scan.pdf", "scan.pdf", KnowledgeImportProblem.NoText, 300, 0, [], false, false)],
                    NextImport = new KnowledgeImportResult([new KnowledgeImported("9", "Software Engineering.pdf", 420, 900, 0, 0, 214)], [], null),
                };
                var shell = new ShellViewModel(source);
                var window = new ShellWindow(shell) { Width = width, Height = height };
                window.Show();
                try
                {
                    shell.Navigate(NavPage.Knowledge);
                    _ = shell.ImportMaterialsAsync(source.ImportItems.Select(i => i.Path).ToList());
                    PumpUntil(() => shell.Import?.IsPreview == true);
                    Pump();
                    var rows = shell.Import!.Rows.ToList();
                    // never ticked for the student: a long file only says that it may be one; a book read again starts ticked; a file that cannot be read is not asked about
                    Check(rows.Select(r => (r.ShowsTextbook, r.IsTextbook)).SequenceEqual([(true, false), (true, false), (true, true), (false, false)]), "ticks: " + string.Join(", ", rows.Select(r => $"{r.ShowsTextbook}/{r.IsTextbook}")));
                    Check(rows[0].TextbookNote == "" && rows[1].TextbookNote == string.Format(Localizer.Get("Import.Textbook.Long"), 420) && rows[2].TextbookNote == Localizer.Get("Import.Textbook.Note") && rows[3].TextbookNote == "",
                        "notes: " + string.Join(" / ", rows.Select(r => r.TextbookNote)));
                    var overlay = window.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "ImportOverlay");
                    var boxes = overlay.GetVisualDescendants().OfType<CheckBox>().Where(c => c.Classes.Contains("textbook") && c.IsEffectivelyVisible).ToList();
                    Check(boxes.Count == 3, $"{boxes.Count} boxes on screen");
                    NothingIsCut(overlay, $"{lang} {width}");
                    boxes[1].IsChecked = true;
                    Pump();
                    Check(rows[1].IsTextbook && rows[1].TextbookNote == Localizer.Get("Import.Textbook.Note"), "the box does not reach the row");
                    shell.Import.ConfirmCommand.Execute(null);
                    PumpUntil(() => shell.Import is null);
                    Check(source.ImportedTextbooks is { } given && given.Order().SequenceEqual([@"C:\made-up\Old book.pdf", @"C:\made-up\Software Engineering.pdf"]), "handed on: " + string.Join(", ", source.ImportedTextbooks ?? new HashSet<string>()));
                    Check(shell.Study.Knowledge.Notice.Contains(string.Format(Localizer.Get("Knowledge.Imported.Terms"), 214), StringComparison.Ordinal), $"the notice: '{shell.Study.Knowledge.Notice}'");
                }
                finally { window.Close(); Pump(); }
            });

        Test("textbook_a_book_without_terms_says_so_and_a_plain_file_says_nothing", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.English);
            string Notice(int terms)
            {
                var source = new RecordingSource { NextImport = new KnowledgeImportResult([new KnowledgeImported("9", "Notes.pdf", 12, 40, 0, 0, terms)], [], null) };
                var shell = new ShellViewModel(source);
                _ = shell.ImportMaterialsAsync([@"C:\made-up\Notes.pdf"]);
                PumpUntil(() => shell.Import?.IsPreview == true);
                shell.Import!.ConfirmCommand.Execute(null);
                PumpUntil(() => shell.Import is null);
                return shell.Study.Knowledge.Notice;
            }

            Check(Notice(0).Contains(Localizer.Get("Knowledge.Imported.NoTerms"), StringComparison.Ordinal), "no word about a book without terms");
            Check(Notice(-1) == string.Format(Localizer.Get("Knowledge.Imported.One"), "Notes.pdf", 12, 40), "a plain file: " + Notice(-1));
        });

        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"textbook_the_books_meaning_is_there_before_the_model_and_stands_above_its_answer_{lang}", (_, _) =>
            {
                Localizer.SetLanguage(lang);
                var stub = new QuickReader { Selected = "baseline", Books = w => w == "baseline" ? [GlossaryTerm()] : [], Hold = new TaskCompletionSource() };
                var source = new RecordingSource { ReaderOverride = stub };
                var shell = new ShellViewModel(source);
                var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                window.Show();
                try
                {
                    var reader = shell.Reader;
                    reader.OpenPreview("stub.pdf");
                    Pump();
                    reader.SelectRectangle(0.1, 0.1, 0.5, 0.5);
                    var run = reader.RunQuickAsync(reader.QuickButtons.First(b => b.Id == ReaderActionIds.Translate));
                    Pump();
                    var now = window.GetVisualDescendants().OfType<StackPanel>().First(p => p.Name == "ReaderBookTermsNow");
                    Check(!run.IsCompleted && reader.HasBookTerms && now.IsEffectivelyVisible, "the book's meaning waits for the model");
                    var row = reader.BookTerms.Single();
                    Check(row.Meaning.StartsWith("A version of the documents", StringComparison.Ordinal) && row.Where.Contains("Software Engineering.pdf", StringComparison.Ordinal) && row.Where.Contains("312", StringComparison.Ordinal)
                          && row.Where.Contains(Localizer.Get("Reader.Term.Source.Glossary"), StringComparison.Ordinal), $"'{row.Where}'");
                    NothingIsCut(now, lang);

                    stub.Hold.SetResult();
                    PumpUntil(() => run.IsCompleted);
                    Pump();
                    var ex = reader.Exchanges.Last();
                    Check(!reader.HasBookTerms && !now.IsEffectivelyVisible && ex.HasBookTerms && ex.BookTerms.Single() == row, "it did not move to the answer");
                    var cell = window.GetVisualDescendants().OfType<StackPanel>().First(p => p.Name == "ReaderBookTerms" && p.IsEffectivelyVisible);
                    var answer = window.GetVisualDescendants().OfType<SelectableTextBlock>().First(t => t.Name == "ReaderAnswerText" && t.IsEffectivelyVisible);
                    var (top, under) = (cell.TranslatePoint(default, window)!.Value.Y, answer.TranslatePoint(default, window)!.Value.Y);
                    Check(top + cell.Bounds.Height <= under + 0.5, $"the book stands at {top}, the answer at {under}");
                    Check(cell.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Localizer.Get("Reader.Term.Title")) && cell.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Localizer.Get("Reader.Term.Model")), "no headings");

                    (string Id, int? Page)? opened = null;
                    reader.OpenMaterial = (id, page) => opened = (id, page);
                    cell.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderTermOpen").Command!.Execute(null);
                    Check(opened is ("12", 312), $"opened {opened}");

                    // the translation: asked for with a click, shown under the book's words, which stay
                    var say = cell.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderTermSay");
                    Check(say.IsEffectivelyVisible, "no button for the translation");
                    stub.Say = _ => null;
                    say.Command!.Execute(null);
                    Pump();
                    Check(row.Failed && row.ShowSay && !row.HasSaid && row.CanSay, "a failed translation is not said, or cannot be tried again");
                    stub.Say = _ => GlossaryTerm("大家同意过、要申请才能改的那一版文档。");
                    say.Command!.Execute(null);
                    Pump();
                    Check(row is { HasSaid: true, ShowSay: false, Failed: false } && row.Said.Contains("大家同意过", StringComparison.Ordinal) && row.Meaning.StartsWith("A version", StringComparison.Ordinal), $"'{row.Said}'");
                    NothingIsCut(cell, lang);
                }
                finally { window.Close(); Pump(); }
            });

        Test("textbook_only_for_a_word_or_a_failed_answer_keeps_it_and_the_next_action_clears_it", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.English);
            var stub = new QuickReader { Selected = "baseline", Books = w => w == "baseline" ? [GlossaryTerm()] : [] };
            var vm = QuickReaderVm(stub);
            ReaderExchange? Run(string id)
            {
                var before = vm.Exchanges.Count;
                vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
                var run = vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == id));
                PumpUntil(() => run.IsCompleted);
                return vm.Exchanges.Count > before ? vm.Exchanges.Last() : null;
            }

            Check(Run(ReaderActionIds.Explain) is { HasBookTerms: true }, "讲明白 does not show the book");
            Check(Run(ReaderActionIds.Quiz) is { HasBookTerms: false } && !vm.HasBookTerms, "a quiz shows the book");
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.NoModel, "", "no model", "", 0, 0));
            Check(Run(ReaderActionIds.Translate) is null && vm.HasBookTerms && vm.Status.Length > 0, "with no model the book's meaning went away");
            stub.Selected = "A whole sentence of the page.";
            Check(Run(ReaderActionIds.Translate) is { HasBookTerms: false } && !vm.HasBookTerms, "the old word's meaning is still there");
            stub.Selected = "baseline";
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.NoModel, "", "no model", "", 0, 0));
            Run(ReaderActionIds.Translate);
            vm.OpenPreview("other.pdf");
            Check(!vm.HasBookTerms, "the meaning stayed over another file");
            stub.Books = _ => throw new InvalidOperationException("the store is locked");
            Check(Run(ReaderActionIds.Translate) is { HasBookTerms: false }, "a failed look-up stopped the answer");
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 46, 2-4: the files of the next import as they were read; null: one made from each path.</summary>
    public List<KnowledgeImportItem>? ImportItems { get; set; }

    /// <summary>The paths ticked as textbooks at the last import.</summary>
    public IReadOnlySet<string>? ImportedTextbooks { get; private set; }

    public Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, bool? cloudForMail, IReadOnlySet<string> textbooks, CancellationToken ct = default)
    {
        ImportedTextbooks = textbooks;
        return cloudForMail is { } cloud ? ((IShellDataSource)this).KnowledgeImportAsync(previewId, cloud, ct) : KnowledgeImportAsync(previewId, ct);
    }
}
