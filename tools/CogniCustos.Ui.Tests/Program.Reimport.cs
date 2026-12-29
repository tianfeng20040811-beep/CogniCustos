using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 46, 2-3: materials whose file changed after import (Program.Reimport.cs).</summary>
internal static partial class Program
{
    private static void ReimportTests()
    {
        // window pass 12-17: the look ran only when Study switched to the knowledge base, not when the student came back to it
        Test("reimport_the_look_runs_on_every_arrival_at_the_knowledge_base", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.English);
            var source = new RecordingSource();
            var at = DateTime.Today.AddDays(-3);
            source.KnowledgeRows.Add(new KnowledgeDocumentInfo("1", "Lecture 2.pdf", KnowledgeOrigin.Local, @"C:\made-up\Lecture 2.pdf",
                @"C:\made-up\Lecture 2.pdf", true, false, false, 12, [], 30, -1, at, true, false));
            var shell = new ShellViewModel(source);
            shell.Navigate(NavPage.Knowledge);
            Pump();
            Check(shell.Study.Knowledge.Rows.Single() is { Changed: false }, "an unchanged file says it changed");
            shell.Navigate(NavPage.Today);
            Pump();
            source.ChangedFiles.Add("1"); // the file changed while the student was on another page
            shell.Navigate(NavPage.Knowledge);
            Pump();
            Check(shell.Study.Knowledge.Rows.Single() is { Changed: true, CanReimport: true },
                "coming back to the knowledge base did not look at the files again");

            // a material added while away is listed when the student comes back, and the course filter chosen before stays
            shell.Study.Knowledge.CourseFilter = shell.Study.Knowledge.CourseOptions.Last();
            var course = shell.Study.Knowledge.CourseFilter?.Key;
            source.KnowledgeRows.Add(new KnowledgeDocumentInfo("2", "Lecture 3.pdf", KnowledgeOrigin.Local, @"C:\made-up\Lecture 3.pdf",
                @"C:\made-up\Lecture 3.pdf", true, false, false, 14, [], 33, -1, at.AddDays(1), true, false));
            shell.Navigate(NavPage.Calendar);
            Pump();
            shell.Navigate(NavPage.Knowledge);
            Pump();
            Check(shell.Study.Knowledge.Rows.Count == 2 && shell.Study.Knowledge.Rows.Single(r => r.Info.Id == "1").Changed,
                $"after coming back: {shell.Study.Knowledge.Rows.Count} rows");
            Check(course is not null && shell.Study.Knowledge.CourseFilter?.Key == course, $"the course filter went from '{course}' to '{shell.Study.Knowledge.CourseFilter?.Key}'");
        });

        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
        foreach (var lang in new[] { "zh", "en" })
            Test($"reimport_a_changed_file_says_so_once_the_look_is_done_{lang}_{width}x{height}", (_, _) =>
            {
                Localizer.SetLanguage(lang == "zh" ? Localizer.Chinese : Localizer.English);
                var source = new RecordingSource();
                var at = DateTime.Today.AddDays(-3);
                source.KnowledgeRows.AddRange([
                    new KnowledgeDocumentInfo("1", "Lecture 2.pdf", KnowledgeOrigin.Local, @"C:\made-up\Lecture 2.pdf", @"C:\made-up\Lecture 2.pdf",
                        true, false, false, 12, [], 30, -1, at, true, false),
                    new KnowledgeDocumentInfo("2", "Lecture 1.pdf", KnowledgeOrigin.Local, @"C:\made-up\Lecture 1.pdf", @"C:\made-up\Lecture 1.pdf",
                        false, true, false, 10, [], 25, -1, at.AddDays(-1), true, false),
                    new KnowledgeDocumentInfo("3", "Lecture 3.pdf", KnowledgeOrigin.Local, @"C:\made-up\Lecture 3.pdf", @"C:\made-up\Lecture 3.pdf",
                        true, false, false, 14, [], 33, -1, at.AddDays(-2), true, false),
                ]);
                source.ChangedFiles.AddRange(["1", "2"]);
                var shell = new ShellViewModel(source);
                var window = new ShellWindow(shell) { Width = width, Height = height };
                window.Show();
                Pump();
                try
                {
                    shell.Navigate(NavPage.Knowledge);
                    Pump();
                    var rows = shell.Study.Knowledge.Rows;
                    Check(rows.Count == 3, $"{rows.Count} rows");
                    var changed = rows.Single(r => r.Info.Id == "1");
                    var missing = rows.Single(r => r.Info.Id == "2");
                    var same = rows.Single(r => r.Info.Id == "3");
                    Check(changed.Changed && changed.Warning == Localizer.Get("Knowledge.Row.FileChanged"),
                        $"the changed file says '{changed.Warning}'");
                    Check(missing.Warning == Localizer.Get("Knowledge.Row.FileMissing"), "a file that is gone must still say it is gone");
                    Check(!same.HasWarning, $"an unchanged file says '{same.Warning}'");
                    var shown = window.GetVisualDescendants().OfType<TextBlock>()
                        .Where(t => t.Name == "KnowledgeRowWarning" && t.IsEffectivelyVisible).Select(t => t.Text).ToList();
                    Check(shown.Contains(Localizer.Get("Knowledge.Row.FileChanged")) && shown.Count == 2,
                        $"on screen: {string.Join(" | ", shown)}");

                    // R3: only the changed row offers 「重新导入」, and it opens the same import dialog with that file
                    var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "KnowledgeReimport" && b.IsEffectivelyVisible).ToList();
                    Check(buttons.Count == 1 && buttons[0].DataContext == changed && buttons[0].Content as string == Localizer.Get("Knowledge.Reimport"),
                        $"{buttons.Count} 「重新导入」 shown");
                    Check(!missing.CanReimport && !same.CanReimport, "a gone or unchanged file offers 「重新导入」");
                    // the row still fits: both buttons inside it, side by side, and the warning's lines inside the warning
                    var reimport = Rect(buttons[0], window);
                    var open = Rect(window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "KnowledgeOpen" && b.DataContext == changed), window);
                    var rowBox = Rect(buttons[0].GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("kbRow")), window);
                    Check(reimport.Right <= open.Left && reimport.Left >= rowBox.Left && open.Right <= rowBox.Right + 0.5,
                        $"buttons {reimport.Left:0}-{reimport.Right:0} and {open.Left:0}-{open.Right:0} in a row {rowBox.Left:0}-{rowBox.Right:0}");
                    var warning = window.GetVisualDescendants().OfType<TextBlock>()
                        .First(t => t.Name == "KnowledgeRowWarning" && t.DataContext == changed);
                    Check(warning.TextLayout.TextLines.All(l => l.WidthIncludingTrailingWhitespace <= warning.Bounds.Width + 1)
                          && Rect(warning, window).Right <= reimport.Left, "the warning runs under the buttons");
                    changed.ReimportCommand.Execute(null);
                    Pump();
                    Check(shell.Import is { } import && import.Rows.Single().Path == changed.Info.Path, "the import dialog did not open with that file");
                    Check(changed.IsSelected, "the row is not the selected one");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            });

        // R4, R5: after the import the notice says what followed the file; the review sheet shows the marks
        foreach (var lang in new[] { "zh", "en" })
            Test($"reimport_says_what_followed_and_the_review_sheet_marks_moved_points_{lang}", (_, _) =>
            {
                Localizer.SetLanguage(lang == "zh" ? Localizer.Chinese : Localizer.English);
                var source = new RecordingSource();
                const string lecture = @"C:\made-up\Lecture 4.pdf";
                foreach (var page in new[] { 2, 4, 6 })
                    source.ReviewAdd(new ReviewDraft(lecture, "Lecture 4", page, $"Question on page {page}", $"Point {page}", "model", "an excerpt", "an answer"));
                var shell = new ShellViewModel(source);
                var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                window.Show();
                Pump();
                try
                {
                    // the review sheet was read before the import; the import moves one point and loses another
                    source.ReviewMarks["1"] = (null, true);
                    source.ReviewMarks["2"] = (3, false);
                    source.NextImport = new KnowledgeImportResult([new KnowledgeImported("7", "Lecture 4.pdf", 6, 18, 2, 2)], [], null);
                    Await(shell.ImportMaterialsAsync([lecture]));
                    Pump();
                    Check(shell.Import is { IsPreview: true }, "the preview did not come up");
                    shell.Import!.ConfirmCommand.Execute(null);
                    for (var i = 0; i < 20 && shell.Import is not null; i++) Pump();
                    var notice = shell.Study.Knowledge.Notice;
                    var gap = lang == "zh" ? string.Empty : " ";
                    var said = string.Format(Localizer.Get("Knowledge.Imported.One"), "Lecture 4.pdf", 6, 18)
                               + (lang == "zh" ? "。" : ".")
                               + gap + string.Format(Localizer.Get("Knowledge.Reimport.Marks"), 2)
                               + gap + string.Format(Localizer.Get("Knowledge.Reimport.Review"), 2);
                    Check(notice == said, $"the notice says '{notice}', expected '{said}'");

                    shell.Study.ShowReviewCommand.Execute(null);
                    Pump();
                    var rows = shell.Study.Review.Groups.SelectMany(g => g.Rows).ToList();
                    var lost = rows.Single(r => r.Id == "1");
                    var moved = rows.Single(r => r.Id == "2");
                    var plain = rows.Single(r => r.Id == "3");
                    Check(lost.VersionNote == Localizer.Get("Review.NotInNewVersion"), $"the lost point says '{lost.VersionNote}'");
                    Check(moved.VersionNote == string.Format(Localizer.Get("Review.WasOnPage"), 3), $"the moved point says '{moved.VersionNote}'");
                    Check(!plain.HasVersionNote, $"an untouched point says '{plain.VersionNote}'");
                    var shown = window.GetVisualDescendants().OfType<TextBlock>()
                        .Where(t => t.Name == "ReviewRowVersion" && t.IsEffectivelyVisible).ToList();
                    Check(shown.Count == 2, $"{shown.Count} marks on screen");
                    foreach (var t in shown)
                        Check(t.TextLayout.TextLines.All(l => l.WidthIncludingTrailingWhitespace <= t.Bounds.Width + 1), $"'{t.Text}' runs past its box");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            });
    }
}

internal sealed partial class RecordingSource
{
    public List<KnowledgeDocumentInfo> KnowledgeRows { get; } = [];

    /// <summary>Design 46, 2-3 R2: what the look in the background reports as changed.</summary>
    public List<string> ChangedFiles { get; } = [];

    public IReadOnlyList<KnowledgeDocumentInfo> KnowledgeDocuments() => KnowledgeRows;

    public KnowledgeDocumentInfo? KnowledgeDocument(string documentId) => KnowledgeRows.FirstOrDefault(r => r.Id == documentId);

    public Task<IReadOnlyList<string>> KnowledgeChangedFilesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(ChangedFiles.ToList());

    /// <summary>2-3 R4: review points the last import moved (the page they were on) or did not find, by id.</summary>
    public Dictionary<string, (int? WasPage, bool NotFound)> ReviewMarks { get; } = [];

    /// <summary>What confirming the next import gives back; null: the default (nothing can be imported).</summary>
    public KnowledgeImportResult? NextImport { get; set; }

    private ReviewItem Marked(ReviewItem item) =>
        ReviewMarks.TryGetValue(item.Id, out var mark) ? item with { WasPage = mark.WasPage, NotFound = mark.NotFound } : item;

    /// <summary>Reading waits for this when a test sets it.</summary>
    public TaskCompletionSource? ImportGate { get; set; }

    public async Task<KnowledgeImportPreview> KnowledgeReadAsync(IReadOnlyList<string> paths,
        IProgress<KnowledgeReadProgress>? progress = null, CancellationToken ct = default)
    {
        if (ImportGate is { } gate) await gate.Task.WaitAsync(ct);
        return NextImport is null
            ? KnowledgeImportPreview.NotAvailable
            : new KnowledgeImportPreview("p1", ImportItems ?? paths.Select(p => new KnowledgeImportItem(p, Path.GetFileName(p), KnowledgeImportProblem.None,
                6, 18, [], true, false)).ToList(), false);
    }

    public Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, CancellationToken ct = default) =>
        Task.FromResult(NextImport ?? new KnowledgeImportResult([], [], Localizer.Get("Knowledge.Error.Unsupported")));
}
