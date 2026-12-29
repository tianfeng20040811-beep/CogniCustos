using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 61, R3: the file a question names is shown under the answer, with the mail dialog's own rows; demo data only.</summary>
internal static partial class Program
{
    /// <summary>Each file's name is drawn whole, or with 160 or more of its width; the rest of the row stays inside the view and off the name.</summary>
    private static void NamesShow(MailFilesView view, string where)
    {
        var rows = view.GetVisualDescendants().OfType<NameThenRest>().Where(p => p.Name == "MailFileRow" && p.IsEffectivelyVisible).ToList();
        Check(rows.Count > 0, $"{where}: no row drawn");
        foreach (var row in rows)
        {
            Rect At(Visual v) => new(v.TranslatePoint(default, view)!.Value, v.Bounds.Size);
            var name = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "MailFileName");
            var whole = !name.TextLayout.TextLines.Any(l => l.HasCollapsed);
            Check(name.Bounds.Width > 0 && (whole || name.Bounds.Width >= 160), $"{where}: '{name.Text}' has {name.Bounds.Width:0}, whole {whole}, of {view.Bounds.Width:0}");
            var box = new Rect(At(name).Position, new Size(Math.Min(name.Bounds.Width, name.TextLayout.Width), name.TextLayout.Height));
            // the words of the first button stand level with the kind beside them
            var kind = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "MailFileKind");
            var words = row.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "MailFileOpen" && b.IsEffectivelyVisible)?.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
            if (words is not null && kind.IsEffectivelyVisible && Math.Abs(At(words).Top - At(kind).Top) < 15)
                Check(Math.Abs(At(words).Center.Y - At(kind).Center.Y) <= 1.5, $"{where}: 'Open' stands at {At(words).Center.Y:0.0}, the kind at {At(kind).Center.Y:0.0}");
            var more = row.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => b.Name == "MailFileMore" && b.IsEffectivelyVisible);
            Check(more is null || row.GetVisualDescendants().OfType<Button>().Any(b => b != more && b.IsEffectivelyVisible && Math.Abs(At(b).Top - At(more).Top) < 8),
                $"{where}: the three dots of '{name.Text}' stand alone on a line");
            foreach (var part in row.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is Button or TextBlock { Name: "MailFileKind" or "MailFileAddedOnRow" }))
            {
                var at = At(part);
                Check(at.Right <= view.Bounds.Width + 0.5 && at.Bottom <= view.Bounds.Height + 0.5, $"{where}: {part.Name} of '{name.Text}' ends at {at.Right:0},{at.Bottom:0} of {view.Bounds.Width:0},{view.Bounds.Height:0}");
                Check(!at.Intersects(box), $"{where}: {part.Name} lies on '{name.Text}' ({at} on {box})");
            }
        }
    }

    private static void MailFileAnswerTests()
    {
        Test("mail_file_answer_shows_the_named_file_under_the_answer_open_with_its_rows_in_both_languages", (_, _) =>
        {
            try
            {
                foreach (var (language, question) in new[] { (Localizer.Chinese, "老师发的座位表在哪"), (Localizer.English, "where is the seat plan") })
                {
                    Localizer.SetLanguage(language);
                    var (shell, window) = OpenChat(new DemoShellDataSource());
                    try
                    {
                        var answer = AskAndWait(shell, question);
                        Check(answer.HasMailFiles && answer.MailFileGroups.Count == 1, $"{language}: {answer.MailFileGroups.Count} group(s)");
                        var group = answer.MailFileGroups[0];
                        Check(group.IsOpen && !group.HasMore && group.Files.Links.Count == 0
                              && group.Files.Rows.Select(r => r.Name).SequenceEqual(["ABC101_seat_plan.pdf"]), $"{language}: rows [{string.Join(",", group.Files.Rows.Select(r => r.Name))}], open {group.IsOpen}");
                        var folds = Shown<FoldSection>(window, "ChatMailFilesFold");
                        var names = folds.SelectMany(f => f.GetVisualDescendants().OfType<TextBlock>()).Where(t => t.Name == "MailFileName" && t.IsEffectivelyVisible)
                            .Select(t => t.Text).ToList();
                        Check(folds.Count == 1 && names.SequenceEqual(["ABC101_seat_plan.pdf"]) && Shown<Button>(window, "ChatMailFilesMore").Count == 0,
                            $"{language}: drawn {folds.Count} fold(s), names [{string.Join(",", names)}]");
                        var buttons = folds[0].GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Name).ToList();
                        Check(buttons.Contains("MailFileOpen"), $"{language}: the row's buttons [{string.Join(",", buttons)}]");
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

        // the coordinator's real-window pass, 12-24: beside the page the row said 「Word · 1 KB 打开 另存为… ⋯」 and not one letter of the file's name
        foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_file_answer_shows_the_files_name_where_the_answer_is_narrow_{language}", (_, _) =>
            {
                var folder = Path.Combine(AppContext.BaseDirectory, "cc-ui-mailnarrow-" + Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(folder);
                Localizer.SetLanguage(language);
                var source = new DemoShellDataSource();
                const string longName = "ABC101_Midterm_Examination_Seating_Plan_Final_Version_2026.docx";
                source.MailFiles[ExamKey] =
                [
                    FileRow(1, "座位表.docx", MailFileRowKind.Word, 1_024, MailFileRowState.Taken, path: Real(folder, "a.docx")),
                    FileRow(2, longName, MailFileRowKind.Word, 12_258_291, MailFileRowState.Taken, path: Real(folder, "b.docx")),
                    FileRow(3, "slides.pptx", MailFileRowKind.Slides, 1_258_291, MailFileRowState.Listed),
                    FileRow(4, "recording.pdf", MailFileRowKind.Pdf, 90_000_000, MailFileRowState.Refused, "too_large"),
                    FileRow(5, "old_notes.pdf", MailFileRowKind.Pdf, 0, MailFileRowState.Gone),
                ];
                var (shell, window) = OpenChat(source);
                try
                {
                    var answer = AskAndWait(shell, "老师发的座位表在哪");
                    foreach (var add in new[] { false, true })
                    {
                        answer.SetMailFiles([new MailFileGroupInfo(ExamKey, "ABC101 Lecturer · ABC101 Midterm Exam", [1, 2, 3, 4, 5], 0, null, AddShown: add)], source, shell);
                        Pump();
                        // where the student sees it: the answer beside the page
                        var inChat = Shown<MailFilesView>(window, "ChatMailFilesView").Single();
                        NamesShow(inChat, $"{language}, in the answer, add {add}");
                        inChat.BringIntoView();
                        Pump();
                        SaveShot(window, $"mailfiles_chat_{language}_{(add ? "add" : "usual")}");
                        foreach (var width in new[] { 300, 330, 420, 560, 900 })
                        {
                            var host = new Window { Width = width, Height = 600, Content = new MailFilesView { DataContext = answer.MailFileGroups.Single().Files } };
                            host.Show();
                            Pump();
                            try
                            {
                                var view = (MailFilesView)host.Content!;
                                NamesShow(view, $"{language}, {width} wide, add {add}");
                                // a short name may stand whole beside the buttons at 330 (Chinese); the long one never can
                                var drawn = view.GetVisualDescendants().OfType<NameThenRest>().Where(p => p.Name == "MailFileRow").ToList();
                                if (width == 330) Check(drawn[1].NameOnOwnLine, $"{language}: at 330 the long name is still beside the buttons");
                                if (width == 900) Check(drawn.All(r => !r.NameOnOwnLine && r.Bounds.Height <= 40), $"{language}: at 900 the rows are {string.Join(",", drawn.Select(r => r.Bounds.Height.ToString("0")))} high");
                                SaveShot(host, $"mailfiles_{width}_{language}_{(add ? "add" : "usual")}");
                            }
                            finally
                            {
                                host.Close();
                            }
                        }
                    }

                    // the dialog of a pending mail has the same rows
                    OpenMailDetails(shell);
                    Pump();
                    NamesShow(DialogFilesView(window), $"{language}, the dialog");
                    SaveShot(window, $"mailfiles_dialog_{language}");
                }
                finally
                {
                    window.Close();
                    Localizer.SetLanguage(Localizer.Chinese);
                    try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
                }
            });

        Test("mail_file_answer_counts_the_mails_other_files_and_shows_them_when_pressed_in_both_languages", (_, _) =>
        {
            try
            {
                foreach (var (language, question, more) in new[]
                         {
                             (Localizer.Chinese, "座位表呢", "这封还有 1 个附件"), (Localizer.English, "seat plan?", "1 more attachment in this email"),
                         })
                {
                    Localizer.SetLanguage(language);
                    var source = new DemoShellDataSource();
                    source.MailFiles["mail:demo-01"].Add(new MailFileInfo(90, "mail:demo-01", "ABC101_exam_rules.docx", MailFileRowKind.Word, 20_480, false,
                        MailFileRowState.Listed, null, null));
                    var (shell, window) = OpenChat(source);
                    try
                    {
                        var answer = AskAndWait(shell, question);
                        var group = answer.MailFileGroups.Single();
                        var button = Shown<Button>(window, "ChatMailFilesMore");
                        Check(group.HasMore && group.Files.Rows.Count == 1 && button.Count == 1 && button[0].Content as string == more,
                            $"{language}: more {group.HasMore}, rows {group.Files.Rows.Count}, button '{button.FirstOrDefault()?.Content}'");
                        button[0].Command!.Execute(null);
                        Pump();
                        Check(!group.HasMore && group.Files.Rows.Select(r => r.Name).SequenceEqual(["ABC101_seat_plan.pdf", "ABC101_exam_rules.docx"])
                              && Shown<Button>(window, "ChatMailFilesMore").Count == 0, $"{language}: after the press, rows [{string.Join(",", group.Files.Rows.Select(r => r.Name))}]");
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

        Test("mail_file_answer_puts_add_to_knowledge_on_the_row_when_the_answer_says_the_file_is_not_imported", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var (shell, window) = OpenChat(source);
            try
            {
                var answer = AskAndWait(shell, "老师发的座位表在哪");
                var usual = answer.MailFileGroups.Single().Files.Rows.Single();
                Check(!usual.ShowsAddOnRow && usual.ShowsAddInMenu && Shown<Button>(window, "MailFileAddOnRow").Count == 0,
                    $"the file answer: on the row {usual.ShowsAddOnRow}, in the menu {usual.ShowsAddInMenu}");
                answer.SetMailFiles([new MailFileGroupInfo("mail:demo-01", "ABC101 Lecturer · ABC101 Midterm Exam: venue and time", [1], 0, null, AddShown: true)],
                    source, shell);
                Pump();
                var row = answer.MailFileGroups.Single().Files.Rows.Single();
                var onRow = Shown<Button>(window, "MailFileAddOnRow");
                Check(row.ShowsAddOnRow && !row.ShowsAddInMenu && onRow.Count == 1 && onRow[0].Content as string == row.AddToKnowledgeText,
                    $"R4: on the row {row.ShowsAddOnRow}, in the menu {row.ShowsAddInMenu}, drawn {onRow.Count} '{onRow.FirstOrDefault()?.Content}'");
            }
            finally
            {
                window.Close();
            }
        });

        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_file_answer_row_says_the_file_is_in_the_knowledge_base_once_added_{lang}", (_, _) =>
            {
                var folder = Path.Combine(AppContext.BaseDirectory, "cc-ui-mailanswer-" + Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(folder);
                Localizer.SetLanguage(lang);
                var source = new DemoShellDataSource();
                ListedFiles(source, folder);
                var (shell, window) = OpenChat(source);
                try
                {
                    var answer = AskAndWait(shell, "老师发的座位表在哪");
                    answer.SetMailFiles([new MailFileGroupInfo("mail:t1", "XYZ202 Lecturer · XYZ202 Week 9 notes", [11], 0, null, AddShown: true)], source, shell);
                    Pump();
                    MailFileRowViewModel Row() => answer.MailFileGroups.Single().Files.Rows.Single();
                    Check(Row().ShowsAddOnRow && !Row().ShowsAddedOnRow && Shown<TextBlock>(window, "MailFileAddedOnRow").Count == 0, "before: the row says it was added");

                    // cancelled: nothing changes
                    Row().AddToKnowledgeCommand.Execute(null);
                    PumpUntil(() => shell.Import?.IsPreview == true);
                    shell.CloseTopmost();
                    Pump();
                    Check(Row().ShowsAddOnRow && !Row().ShowsAddedOnRow, "cancelled: the row changed");

                    Row().AddToKnowledgeCommand.Execute(null);
                    PumpUntil(() => shell.Import?.IsPreview == true);
                    shell.Import!.ConfirmCommand.Execute(null);
                    PumpUntil(() => !shell.ImportOpen);
                    Pump();
                    var said = Shown<TextBlock>(window, "MailFileAddedOnRow");
                    Check(!Row().ShowsAddOnRow && !Row().ShowsAddInMenu && Shown<Button>(window, "MailFileAddOnRow").Count == 0 && said.Count == 1
                          && said[0].Text == (lang == Localizer.Chinese ? "已收进知识库" : "In knowledge base"),
                        $"after: button {Row().ShowsAddOnRow}, drawn {said.Count} '{said.FirstOrDefault()?.Text}'");
                    Check(answer.MailFileGroups.Single().Files.Notice == string.Format(Localizer.Get("MailFiles.AddedToKnowledge.Here"), "week9_notes.pdf"),
                        "the line under the row: " + answer.MailFileGroups.Single().Files.Notice);
                }
                finally
                {
                    window.Close();
                    Localizer.SetLanguage(Localizer.Chinese);
                    try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
                }
            });

        Test("mail_file_answer_opens_the_same_named_material_in_close_reading_by_its_own_link_in_both_languages", (_, _) =>
        {
            try
            {
                foreach (var (language, text) in new[]
                         {
                             (Localizer.Chinese, "在资料精读里打开《ABC101_seat_plan.pdf》"), (Localizer.English, "Open \"ABC101_seat_plan.pdf\" in Intensive reading"),
                         })
                {
                    Localizer.SetLanguage(language);
                    var (shell, window) = OpenChat(new DemoShellDataSource());
                    try
                    {
                        var answer = AskAndWait(shell, "老师发的座位表在哪");
                        var opened = new List<string>();
                        answer.SetMailFileMaterials([new AnswerSourceInfo("7", "ABC101_seat_plan.pdf", KnowledgeOrigin.Local, null, null, false)],
                            id => { opened.Add(id); return Task.CompletedTask; });
                        Pump();
                        var links = Shown<Button>(window, "ChatMailFileMaterialOpen");
                        Check(links.Count == 1 && links[0].Content as string == text && answer.Sources.Count == 0,
                            $"{language}: links {links.Count} '{links.FirstOrDefault()?.Content}', sources {answer.Sources.Count}");
                        links[0].Command!.Execute(null);
                        Check(opened.SequenceEqual(["7"]), $"{language}: opened [{string.Join(",", opened)}]");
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
