using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 55, step 5: 「邮件里的文件」 — every file taken out of mail in one list; 收进知识库 with 「云端模型也可以看」 (R22); 删掉 (R4,
/// R28); found by the search (R24); the 500 MB line in the mail settings (M7); clearing the read text takes the files too (R29).
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// Four contents in five rows: the exam mail's seat plan (ABC101, yesterday), week 9 notes (XYZ202, a week ago), a room map that
    /// two mails carried (ABC101, 12 and 16 days ago) and a club poster (no course, 27 days ago). Real files in the test folder.
    /// </summary>
    private static void ListedFiles(DemoShellDataSource source, string folder)
    {
        var today = DateTime.Today;
        var map = Real(folder, "map.png", TinyPng);
        source.MailFilesRoot = folder;
        source.MailFiles.Clear();
        source.MailFiles[ExamKey] = [FileRow(1, "ABC101_seat_plan.pdf", MailFileRowKind.Pdf, 421_888, MailFileRowState.Taken, path: Real(folder, "seat.pdf"))];
        source.MailFiles["mail:t1"] = [FileRow(11, "week9_notes.pdf", MailFileRowKind.Pdf, 2_000_000, MailFileRowState.Taken, path: Real(folder, "w9.pdf"), key: "mail:t1")];
        source.MailFiles["mail:t2"] = [FileRow(12, "room_map.png", MailFileRowKind.Picture, 5_000, MailFileRowState.Taken, path: map, key: "mail:t2")];
        source.MailFiles["mail:t3"] = [FileRow(13, "room_map.png", MailFileRowKind.Picture, 5_000, MailFileRowState.Taken, path: map, key: "mail:t3")];
        source.MailFiles["mail:t4"] = [FileRow(14, "club_poster.pdf", MailFileRowKind.Pdf, 900_000, MailFileRowState.Taken, path: Real(folder, "poster.pdf"), key: "mail:t4")];
        source.MailFileMails[ExamKey] = ("ABC101 Midterm Exam", "ABC101 Office", today.AddDays(-1).AddHours(9));
        source.MailFileMails["mail:t1"] = ("XYZ202 Week 9 notes", "XYZ202 Lecturer", today.AddDays(-7).AddHours(9));
        source.MailFileMails["mail:t2"] = ("ABC101 Room change", "ABC101 Office", today.AddDays(-16).AddHours(9));
        source.MailFileMails["mail:t3"] = ("ABC101 Room change again", "ABC101 Office", today.AddDays(-12).AddHours(9));
        source.MailFileMails["mail:t4"] = ("Club fair", "Student Club", today.AddDays(-27).AddHours(9));
    }

    private static string Names(MailFilesViewModel files) => string.Join(" | ", files.Rows.Select(r => r.Name));

    private static string Labels(IEnumerable<KnowledgeFilterOption> options) => string.Join(" | ", options.Select(o => o.Label));

    private static MailFileRowViewModel ListRow(ShellViewModel shell, string name) => shell.MailFilesList.Files.Rows.First(r => r.Name == name);

    private static bool InWindow(Visual control, Visual w)
    {
        var at = control.TranslatePoint(new Point(0, 0), w)!.Value;
        return at.X >= -0.5 && at.Y >= -0.5 && at.X + control.Bounds.Width <= w.Bounds.Width + 0.5 && at.Y + control.Bounds.Height <= w.Bounds.Height + 0.5;
    }

    private static void MailFilesListTests()
    {
        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_files_list_opens_from_the_knowledge_page_with_each_file_once_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, folder) =>
            {
                ListedFiles(source, folder);
                shell.Navigate(NavPage.Knowledge);
                Pump();
                var button = Shown<Button>(w, "KnowledgeMailFiles").SingleOrDefault();
                Check(button is not null && shell.MailFilesButtonText == string.Format(Localizer.Get("MailFiles.List.Title"), 4),
                    $"the knowledge page has no 「邮件里的文件（4）」: '{shell.MailFilesButtonText}'");
                button!.Command!.Execute(null);
                Pump();
                var list = shell.MailFilesList;
                Check(list.IsOpen && Shown<Border>(w, "MailFilesCard").Any(), "the list did not open");
                Check(list.Title == string.Format(Localizer.Get("MailFiles.List.Title"), 4)
                      && list.SizeLine == string.Format(Localizer.Get("MailFiles.List.Size"), 4, "3.2 MB"), $"title '{list.Title}', size '{list.SizeLine}'");
                Check(Names(list.Files) == "ABC101_seat_plan.pdf | week9_notes.pdf | room_map.png | club_poster.pdf", "not newest first, each once: " + Names(list.Files));
                var map = ListRow(shell, "room_map.png");
                var expected = "ABC101 Room change again · ABC101 Office · " + WhenText.Date(DateTime.Today.AddDays(-12).AddHours(9));
                Check(map.MailLine == expected && map.OthersLine == Localizer.Get("MailFiles.List.OtherMails.One"),
                    $"the mail line is '{map.MailLine}', not '{expected}'; the count '{map.OthersLine}'");
                Check(Shown<TextBlock>(w, "MailFileMailLine").Count() == 4, "a row does not say which mail it came in");
                Check(Shown<TextBlock>(w, "MailFileOthersLine").SingleOrDefault()?.Text == map.OthersLine, "the count of other mails is not on its own line");
                Check(list.Files.Rows.All(r => r.ShowsRemove) && ListRow(shell, "week9_notes.pdf").CanAddToKnowledge && !map.CanAddToKnowledge,
                    "删掉 is not on every row, or 收进知识库 is offered for a picture");
                Check(list.ShowsCourses && Labels(list.CourseOptions) == string.Join(" | ", Localizer.Get("Knowledge.Filter.Course.All"), "ABC101", "XYZ202",
                    Localizer.Get("Knowledge.Filter.Course.None")), "courses: " + Labels(list.CourseOptions));
                list.CloseCommand.Execute(null);
                Pump();
                Check(!list.IsOpen && !Shown<Border>(w, "MailFilesCard").Any(), "the list did not close");

                // nothing taken out: no button
                foreach (var key in source.MailFiles.Keys.ToList())
                    source.MailFiles[key] = source.MailFiles[key].Select(f => f with { State = MailFileRowState.Listed, Path = null }).ToList();
                shell.RefreshMailStatus();
                Pump();
                Check(!Shown<Button>(w, "KnowledgeMailFiles").Any(), "the button shows with no file taken out");
            }));

        Test("mail_files_list_finds_by_name_filters_by_course_and_orders_by_size", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            ListedFiles(source, folder);
            Check(shell.OpenMailFiles(), "the list did not open");
            Pump();
            var list = shell.MailFilesList;
            list.Query = "room";
            Pump();
            Check(Names(list.Files) == "room_map.png" && list.IsFiltered && list.FilterCountText == "Showing 1 of 4"
                  && Shown<Button>(w, "MailFilesClearFilters").Any(), $"by name: {Names(list.Files)}, '{list.FilterCountText}'");
            list.Query = "seat  PLAN";
            Check(Names(list.Files) == "ABC101_seat_plan.pdf", "two words, case aside: " + Names(list.Files));
            list.Query = "zebra";
            Pump();
            Check(list.NoneMatch && Shown<TextBlock>(w, "MailFilesNoneMatch").Any() && !list.CanSaveAll, "no match is not said");
            list.ClearFiltersCommand.Execute(null);
            Pump();
            Check(list.Files.Rows.Count == 4 && !list.IsFiltered && list.Query.Length == 0, "clearing did not bring them back");
            list.CourseFilter = list.CourseOptions.Single(o => o.Label == "ABC101");
            Check(Names(list.Files) == "ABC101_seat_plan.pdf | room_map.png", "ABC101: " + Names(list.Files));
            list.CourseFilter = list.CourseOptions.Single(o => o.Label == Localizer.Get("Knowledge.Filter.Course.None"));
            Check(Names(list.Files) == "club_poster.pdf", "no course: " + Names(list.Files));
            list.ClearFiltersCommand.Execute(null);
            list.Sort = list.SortOptions.Single(o => o.Key == "largest");
            Check(Names(list.Files) == "week9_notes.pdf | club_poster.pdf | ABC101_seat_plan.pdf | room_map.png", "largest first: " + Names(list.Files));
            list.Close();
            // checklist 53, row 17 (12-23): what was chosen and sorted is still there; to clean up, the list starts afresh
            Check(shell.OpenMailFiles() && list.Sort?.Key == "largest" && Names(list.Files).StartsWith("week9_notes.pdf", StringComparison.Ordinal),
                "opened again, the list lost the order it was left in: " + Names(list.Files));
            list.Query = "room";
            list.Sort = list.SortOptions.Single(o => o.Key == "newest");
            list.Close();
            Check(shell.OpenMailFiles() && list.Query == "room" && Names(list.Files) == "room_map.png", "opened again, the search is gone: " + Names(list.Files));
            list.Close();
            Check(shell.OpenMailFiles(bySize: true) && list.Query.Length == 0 && list.Sort?.Key == "largest" && list.Files.Rows.Count == 4,
                "opened to clean up, the list still hides files: " + Names(list.Files));
        }));

        // 12-17 window pass: the files of the exam mail showed backwards, its mail line lost 「另有 1 封邮件也带着它」 to the ellipsis, and
        // the card, centred, jumped each time a filter changed its height
        Test("mail_files_list_keeps_each_mail_s_files_in_order_gives_the_count_its_own_line_and_holds_still", (_, _) => WithMailFiles(Localizer.Chinese, (source, shell, w, folder) =>
        {
            var today = DateTime.Today;
            source.MailFilesRoot = folder;
            source.MailFiles.Clear();
            var seat = Real(folder, "x1.pdf");
            source.MailFiles["mail:w"] = [FileRow(21, "seat_plan.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: seat, key: "mail:w")];
            source.MailFiles["mail:x"] =
            [
                FileRow(31, "seat_plan.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: seat, key: "mail:x"),
                FileRow(32, "room_map.png", MailFileRowKind.Picture, 2_000, MailFileRowState.Taken, path: Real(folder, "x2.png", TinyPng), key: "mail:x"),
                FileRow(33, "exam_rules.txt", MailFileRowKind.Text, 3_000, MailFileRowState.Taken, path: Real(folder, "x3.txt"), key: "mail:x"),
            ];
            source.MailFiles["mail:p"] =
            [
                FileRow(41, "p_first.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: Real(folder, "p1.pdf"), key: "mail:p"),
                FileRow(42, "p_second.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: Real(folder, "p2.pdf"), key: "mail:p"),
            ];
            source.MailFiles["mail:q"] =
            [
                FileRow(51, "q_first.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: Real(folder, "q1.pdf"), key: "mail:q"),
                FileRow(52, "q_second.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: Real(folder, "q2.pdf"), key: "mail:q"),
            ];
            source.MailFiles["mail:y"] = [FileRow(61, "newest.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: Real(folder, "y.pdf"), key: "mail:y")];
            source.MailFiles["mail:z"] = [FileRow(71, "mail_not_kept.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: Real(folder, "z.pdf"), key: "mail:z")];
            source.MailFileMails["mail:x"] = ("ABC101 Midterm Exam: venue, time, seat plan, the rules of the hall and what to bring on the day, all of it", "ABC101 Lecturer",
                today.AddDays(-1).AddHours(9));
            source.MailFileMails["mail:w"] = ("ABC101 Seat plan", "ABC101 Lecturer", today.AddDays(-2).AddHours(9));
            source.MailFileMails["mail:p"] = ("Tutorial one", "Tutor", today.AddDays(-3).AddHours(9));
            source.MailFileMails["mail:q"] = ("Tutorial two", "Tutor", today.AddDays(-3).AddHours(9));
            source.MailFileMails["mail:y"] = ("Today", "Tutor", today.AddHours(8));
            Check(shell.OpenMailFiles(), "the list did not open");
            Pump();
            var list = shell.MailFilesList;
            // newest mail first; a mail's files in their order in it; two mails sent at once: the one taken out last first; no date: last
            Check(Names(list.Files) == "newest.pdf | seat_plan.pdf | room_map.png | exam_rules.txt | q_first.pdf | q_second.pdf | p_first.pdf | p_second.pdf | mail_not_kept.pdf",
                "the order: " + Names(list.Files));

            // the mail line keeps to one line however long the subject; how many others carry the file has a line of its own
            var seatRow = ListRow(shell, "seat_plan.pdf");
            var lines = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "MailFileMailLine" && t.IsEffectivelyVisible).ToList();
            var longLine = lines.Single(t => ReferenceEquals(t.DataContext, seatRow));
            var shortLine = lines.Single(t => ReferenceEquals(t.DataContext, ListRow(shell, "newest.pdf")));
            var others = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "MailFileOthersLine" && t.IsEffectivelyVisible).ToList();
            Check(seatRow.OthersLine == "另有 1 封邮件也带着它" && !seatRow.MailLine.Contains("另有", StringComparison.Ordinal)
                  && others.Count == 1 && ReferenceEquals(others[0].DataContext, seatRow) && others[0].Text == seatRow.OthersLine,
                $"the count is not on a line of its own: '{seatRow.MailLine}' / '{seatRow.OthersLine}'");
            Check(longLine.Bounds.Height <= shortLine.Bounds.Height + 0.5 && others[0].Bounds.Height <= shortLine.Bounds.Height + 0.5,
                $"the mail line is {longLine.Bounds.Height:0} high and the count {others[0].Bounds.Height:0}, a line being {shortLine.Bounds.Height:0}");

            var card = Shown<Border>(w, "MailFilesCard").Single();
            var top = card.TranslatePoint(new Point(0, 0), w)!.Value.Y;
            var tall = card.Bounds.Height;
            list.Query = "newest";
            Pump();
            var after = card.TranslatePoint(new Point(0, 0), w)!.Value.Y;
            Check(list.Files.Rows.Count == 1 && card.Bounds.Height < tall - 50 && Math.Abs(after - top) < 0.5,
                $"the card moved from {top:0} to {after:0} as its rows changed (height {tall:0} to {card.Bounds.Height:0})");
            list.Sort = list.SortOptions.Single(o => o.Key == "largest");
            list.ClearFiltersCommand.Execute(null);
            Pump();
            Check(Names(list.Files) == "exam_rules.txt | room_map.png | newest.pdf | seat_plan.pdf | q_first.pdf | q_second.pdf | p_first.pdf | p_second.pdf | mail_not_kept.pdf",
                "largest first, then newest, then the order in the mail: " + Names(list.Files));
        }));

        Test("mail_files_list_saves_what_is_shown_into_one_folder_with_free_names", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            source.MailFilesRoot = folder;
            source.MailFiles.Clear();
            source.MailFiles["mail:a"] = [FileRow(21, "notes.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: Real(folder, "n1.pdf"), key: "mail:a")];
            source.MailFiles["mail:b"] = [FileRow(22, "notes.pdf", MailFileRowKind.Pdf, 2_000, MailFileRowState.Taken, path: Real(folder, "n2.pdf"), key: "mail:b")];
            source.MailFiles["mail:c"] = [FileRow(23, "other.pdf", MailFileRowKind.Pdf, 3_000, MailFileRowState.Taken, path: Real(folder, "o.pdf"), key: "mail:c")];
            var target = Directory.CreateDirectory(Path.Combine(folder, "out")).FullName;
            File.WriteAllText(Path.Combine(target, "notes.pdf"), "already here");
            shell.OpenMailFiles();
            Pump();
            var list = shell.MailFilesList;
            list.SaveAllTo(target);
            Pump();
            var went = source.SavedMailFiles.Select(s => Path.GetFileName(s.Destination)).ToList();
            // shown newest first (the last taken first, none of these mails being kept): other, then the two notes
            Check(went.SequenceEqual(["other.pdf", "notes (2).pdf", "notes (3).pdf"]) && source.SavedMailFiles.All(s => Path.GetDirectoryName(s.Destination) == target),
                "R21: " + string.Join(", ", went));
            Check(list.Files.Notice == $"Saved to {target}. Files: 3." && list.Files.HasNoticeFolder && Shown<Button>(w, "MailFilesOpenFolder").Any(),
                $"it says '{list.Files.Notice}'");
            source.SavedMailFiles.Clear();
            list.Query = "other";
            list.SaveAllTo(target);
            Check(source.SavedMailFiles.Select(s => Path.GetFileName(s.Destination)).SequenceEqual(["other.pdf"]), "not only what is shown was saved");
            list.ClearFiltersCommand.Execute(null);
            list.SaveAllTo(@"C:\readonly\out");
            Pump();
            Check(list.Files.Notice == Localizer.Get("MailFiles.SavedAll.None") && list.Files.Rows.All(r => r.Note == Localizer.Get("MailFiles.SaveFailed")),
                $"a folder that refuses: '{list.Files.Notice}'");
        }));

        // Fable 12-17 ③: the number on the button counts what is shown; saving asks nothing more; the files not saved are named
        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_files_list_save_all_counts_on_the_button_and_names_what_was_not_saved_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, folder) =>
            {
                var zh = lang == Localizer.Chinese;
                source.MailFilesRoot = folder;
                source.MailFiles.Clear();
                source.MailFiles["mail:a"] = [FileRow(31, "notes.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: Real(folder, "n1.pdf"), key: "mail:a")];
                source.MailFiles["mail:b"] = [FileRow(32, "readonly_plan.pdf", MailFileRowKind.Pdf, 2_000, MailFileRowState.Taken, path: Real(folder, "p.pdf"), key: "mail:b")];
                source.MailFiles["mail:c"] = [FileRow(33, "readonly_map.png", MailFileRowKind.Picture, 3_000, MailFileRowState.Taken, path: Real(folder, "m.png"), key: "mail:c")];
                var target = Directory.CreateDirectory(Path.Combine(folder, "out")).FullName;
                shell.OpenMailFiles();
                Pump();
                var list = shell.MailFilesList;
                string ButtonText() => Shown<Button>(w, "MailFilesSaveAll").Single().Content as string ?? string.Empty;
                Check(ButtonText() == (zh ? "全部另存为…（3）" : "Save all as… (3)"), $"the button says '{ButtonText()}'");
                list.Query = "notes";
                Pump();
                Check(ButtonText() == (zh ? "全部另存为…（1）" : "Save all as… (1)"), $"filtered, the button says '{ButtonText()}'");
                list.ClearFiltersCommand.Execute(null);
                Pump();
                list.SaveAllTo(target);
                Pump();
                // shown newest first: the map, the plan, the notes; the two the folder refused are named in that order
                var expected = zh
                    ? $"1 个文件已存到 {target}。没存上：readonly_map.png、readonly_plan.pdf。原因写在列表里。"
                    : $"Saved to {target}. Files: 1. Not saved: readonly_map.png, readonly_plan.pdf. The list shows why.";
                Check(list.Files.Notice == expected && list.Files.HasNoticeFolder && Shown<Button>(w, "MailFilesOpenFolder").Any(), $"it says '{list.Files.Notice}'");
                Check(source.SavedMailFiles.Count == 3, $"{source.SavedMailFiles.Count} saves for 3 files");

                // more than five not saved: five names and how many more
                list.Close();
                Pump();
                source.MailFiles.Clear();
                source.SavedMailFiles.Clear();
                source.MailFiles["mail:a"] = [FileRow(41, "notes.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken, path: Real(folder, "n41.pdf"), key: "mail:a")];
                for (var i = 1; i <= 7; i++)
                    source.MailFiles[$"mail:r{i}"] = [FileRow(41 + i, $"readonly_{i}.pdf", MailFileRowKind.Pdf, 1_000, MailFileRowState.Taken,
                        path: Real(folder, $"r{i}.pdf"), key: $"mail:r{i}")];
                shell.OpenMailFiles();
                Pump();
                Check(ButtonText() == (zh ? "全部另存为…（8）" : "Save all as… (8)"), $"eight files, the button says '{ButtonText()}'");
                list.SaveAllTo(target);
                Pump();
                expected = zh
                    ? $"1 个文件已存到 {target}。没存上：readonly_7.pdf、readonly_6.pdf、readonly_5.pdf、readonly_4.pdf、readonly_3.pdf，还有 2 个。原因写在列表里。"
                    : $"Saved to {target}. Files: 1. Not saved: readonly_7.pdf, readonly_6.pdf, readonly_5.pdf, readonly_4.pdf, readonly_3.pdf and 2 more. The list shows why.";
                Check(list.Files.Notice == expected, $"seven not saved: '{list.Files.Notice}'");
            }));

        Test("mail_files_list_delete_asks_in_the_row_and_the_mail_lists_the_file_again", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            ListedFiles(source, folder);
            OpenMailDetails(shell);
            var inDialog = shell.DialogFiles.Rows[0];
            Check(!inDialog.ShowsRemove && inDialog.CanAddToKnowledge, "the dialog offers 删掉, or not 收进知识库");
            shell.Dialog.CancelCommand.Execute(null);
            Pump();

            shell.OpenMailFiles();
            Pump();
            var list = shell.MailFilesList;
            var seat = ListRow(shell, "ABC101_seat_plan.pdf");
            seat.RemoveCommand.Execute(null);
            Pump();
            Check(seat.AskingRemove && Shown<Border>(w, "MailFileRemoveAsk").Count() == 1 && source.RemovedMailFiles.Count == 0, "删掉 did not ask first");
            Check(Shown<Button>(w, "MailFileRemoveNo").Single().IsFocused, "the focus is not on cancel");
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(!seat.AskingRemove && !Shown<Border>(w, "MailFileRemoveAsk").Any() && list.Files.Rows.Count == 4, "Enter removed it");
            // 12-17 window pass: 删掉 is chosen in the … menu, which gives the focus back to its button as it closes; it goes on to the
            // safe answer, while a Tab back to the button is the student's own
            seat.RemoveCommand.Execute(null);
            Pump();
            var more = w.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MailFileMore" && ReferenceEquals(b.DataContext, seat));
            more.Focus();
            Pump();
            Check(Shown<Button>(w, "MailFileRemoveNo").Single().IsFocused, "the menu's button kept the focus the menu gave it back");
            more.Focus(NavigationMethod.Tab);
            Pump();
            Check(more.IsFocused, "a Tab back to the menu's button was taken away");
            seat.CancelRemoveCommand.Execute(null);
            Pump();
            seat.RemoveCommand.Execute(null);
            seat.ConfirmRemoveCommand.Execute(null);
            Pump();
            Check(source.RemovedMailFiles.SequenceEqual([1L]) && list.Files.Rows.Count == 3 && list.Title == string.Format(Localizer.Get("MailFiles.List.Title"), 3),
                $"not removed: {Names(list.Files)}");
            Check(list.Files.Notice == string.Format(Localizer.Get("MailFiles.Removed"), "ABC101_seat_plan.pdf"), $"it says '{list.Files.Notice}'");
            Check(shell.MailFilesButtonText == string.Format(Localizer.Get("MailFiles.List.Title"), 3), "the count elsewhere did not follow");
            Check(source.MailFiles[ExamKey][0].State == MailFileRowState.Listed, "R28: the mail does not list the file again");

            source.MailFileRemoveFails.Add(11);
            var notes = ListRow(shell, "week9_notes.pdf");
            notes.RemoveCommand.Execute(null);
            notes.ConfirmRemoveCommand.Execute(null);
            Pump();
            Check(notes.Note == Localizer.Get("MailFiles.RemoveFailed") && list.Files.Rows.Count == 3, $"a file open elsewhere: '{notes.Note}'");

            list.Close();
            OpenMailDetails(shell);
            Check(shell.DialogFiles.Rows[0].ShowsTake, "the exam mail does not offer 取出 again");
        }));

        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_files_add_to_knowledge_asks_about_the_cloud_and_keeps_it_here_unless_ticked_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, folder) =>
            {
                ListedFiles(source, folder);
                var before = shell.Study.Knowledge.Count;
                shell.OpenMailFiles();
                Pump();
                var list = shell.MailFilesList;
                ListRow(shell, "week9_notes.pdf").AddToKnowledgeCommand.Execute(null);
                PumpUntil(() => shell.Import?.IsPreview == true);
                var import = shell.Import!;
                Check(import.ShowsCloud && !import.CloudAllowed && Shown<CheckBox>(w, "ImportCloud").Any()
                      && Shown<TextBlock>(w, "ImportCloudNote").Single().Text == Localizer.Get("Import.Cloud.Note"), "R22: the import does not ask about the cloud, off");
                // 12-17 window pass: the general line said the passages go to the cloud, right above a switch that keeps them here
                Check(Shown<TextBlock>(w, "ImportNote").Single().Text == Localizer.Get("Import.Note.Mail"), "the line above the switch: " + import.Note);
                shell.CloseTopmost();
                Pump();
                Check(!shell.ImportOpen && list.IsOpen && source.ImportCloudChoices.Count == 0, "Esc did not cancel the import alone");

                ListRow(shell, "week9_notes.pdf").AddToKnowledgeCommand.Execute(null);
                PumpUntil(() => shell.Import?.IsPreview == true);
                shell.Import!.ConfirmCommand.Execute(null);
                PumpUntil(() => !shell.ImportOpen);
                Check(source.ImportCloudChoices.SequenceEqual([false]) && list.IsOpen, "the choice did not go with the file, or the list closed");
                var added = shell.Study.Knowledge.Rows.Single(r => r.Info.Name == "week9_notes.pdf");
                Check(added.Info is { Origin: KnowledgeOrigin.MailFile, Cloud: false } && added.SourceKey == "mail" && added.TypeKey == "material"
                      && added.Detail.EndsWith(" · " + Localizer.Get("Knowledge.Row.LocalOnly"), StringComparison.Ordinal),
                    $"the material: {added.Info.Origin}, cloud {added.Info.Cloud}, '{added.Detail}'");
                Check(shell.Study.Knowledge.Count == before + 1, "the knowledge base did not count it");
                Check(list.Files.Notice == string.Format(Localizer.Get("MailFiles.AddedToKnowledge.Here"), "week9_notes.pdf") && Shown<Button>(w, "MailFilesGoToKnowledge").Any(),
                    $"it says '{list.Files.Notice}'");

                // deleting the copy the knowledge base was read from says what stays; another file asks as before
                var used = ListRow(shell, "week9_notes.pdf");
                used.RemoveCommand.Execute(null);
                Pump();
                Check(used.AskingRemove && Shown<Border>(w, "MailFileRemoveAsk").Single().GetVisualDescendants().OfType<TextBlock>()
                          .Any(t => t.Text == Localizer.Get("MailFiles.Remove.Ask.Knowledge")), "the ask does not say the knowledge base uses it");
                used.CancelRemoveCommand.Execute(null);
                var plain = ListRow(shell, "room_map.png");
                plain.RemoveCommand.Execute(null);
                Pump();
                Check(plain.RemoveAskText == Localizer.Get("MailFiles.Remove.Ask"), "a file outside the knowledge base asks about the knowledge base");
                plain.CancelRemoveCommand.Execute(null);
                Pump();

                ListRow(shell, "club_poster.pdf").AddToKnowledgeCommand.Execute(null);
                PumpUntil(() => shell.Import?.IsPreview == true);
                shell.Import!.CloudAllowed = true;
                shell.Import!.ConfirmCommand.Execute(null);
                PumpUntil(() => !shell.ImportOpen);
                var poster = shell.Study.Knowledge.Rows.Single(r => r.Info.Name == "club_poster.pdf");
                Check(source.ImportCloudChoices.SequenceEqual([false, true]) && poster.Info.Cloud
                      && !poster.Detail.Contains(Localizer.Get("Knowledge.Row.LocalOnly"), StringComparison.Ordinal), "ticked, it is still kept here");
                Check(list.Files.Notice == string.Format(Localizer.Get("MailFiles.AddedToKnowledge"), "club_poster.pdf"), $"it says '{list.Files.Notice}'");

                Shown<Button>(w, "MailFilesGoToKnowledge").Single().Command!.Execute(null);
                Pump();
                Check(!list.IsOpen && shell.IsKnowledgePage && shell.Study.Knowledge.Selected?.Info.Name == "club_poster.pdf",
                    "去知识库 did not close the list on the material");

                // Fable 12-17 ⑥: added again, a file starts with the answer it had and the switch stays in sight; turned off, the new
                // version is kept here. The notes, kept here, start off.
                shell.OpenMailFiles();
                Pump();
                ListRow(shell, "club_poster.pdf").AddToKnowledgeCommand.Execute(null);
                PumpUntil(() => shell.Import?.IsPreview == true);
                Check(shell.Import!.CloudAllowed && Shown<CheckBox>(w, "ImportCloud").Single().IsChecked == true, "the poster's yes was not kept");
                shell.Import!.CloudAllowed = false;
                shell.Import!.ConfirmCommand.Execute(null);
                PumpUntil(() => !shell.ImportOpen);
                Check(source.ImportCloudChoices.SequenceEqual([false, true, false])
                      && shell.Study.Knowledge.Rows.Single(r => r.Info.Name == "club_poster.pdf").Info.Cloud == false, "turned off, a cloud model may still read the poster");
                ListRow(shell, "week9_notes.pdf").AddToKnowledgeCommand.Execute(null);
                PumpUntil(() => shell.Import?.IsPreview == true);
                Check(shell.Import!.ShowsCloud && !shell.Import!.CloudAllowed && Shown<CheckBox>(w, "ImportCloud").Single().IsChecked == false,
                    "the notes, kept here, start with the switch on");
                shell.CloseTopmost();
                Pump();
            }));

        Test("mail_files_a_file_imported_from_elsewhere_has_no_cloud_question", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            source.MailFilesRoot = Path.Combine(folder, "mail-files");
            _ = shell.ImportMaterialsAsync([Real(folder, "own_notes.pdf")]);
            PumpUntil(() => shell.Import?.IsPreview == true);
            Check(!shell.Import!.ShowsCloud && !Shown<CheckBox>(w, "ImportCloud").Any(), "a file of the student's own asks about the cloud");
            Check(Shown<TextBlock>(w, "ImportNote").Single().Text == Localizer.Get("Import.Note"), "the student's own file lost the general line");
            shell.Import!.ConfirmCommand.Execute(null);
            PumpUntil(() => !shell.ImportOpen);
            Check(source.ImportCloudChoices.Count == 0 && shell.Study.Knowledge.Rows.Single(r => r.Info.Name == "own_notes.pdf").Info is { Origin: KnowledgeOrigin.Local, Cloud: true },
                "the student's own file is not as before");

            // one of each: the general line stays for the student's own file, and the switch speaks for the one from mail
            var fromMail = Real(Directory.CreateDirectory(Path.Combine(folder, "mail-files", "ABC101")).FullName, "seat.pdf");
            _ = shell.ImportMaterialsAsync([Real(folder, "more_notes.pdf"), fromMail]);
            PumpUntil(() => shell.Import?.IsPreview == true);
            Check(shell.Import!.ShowsCloud && Shown<TextBlock>(w, "ImportNote").Single().Text == Localizer.Get("Import.Note"), "one of each: " + shell.Import.Note);
            shell.CloseTopmost();
            Pump();
        }));

        Test("mail_files_search_finds_a_file_by_name_and_opens_the_list_on_it", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            ListedFiles(source, folder);
            var s = shell.Search;
            s.Focused = true;
            s.Query = "room";
            Await(s.RunAsync());
            Pump();
            var group = s.Groups.SingleOrDefault(g => g.Kind == SearchGroupKind.MailFile);
            Check(group is not null && group.Header == string.Format(Localizer.Get("Search.Group"), Localizer.Get("Search.Kind.MailFile"), 1), "no group for files from mail");
            var row = group!.Rows.Single();
            var second = string.Format(Localizer.Get("Search.MailFile.From"), "ABC101 Room change again") + " · " + WhenText.Date(DateTime.Today.AddDays(-12));
            Check(row.Title == "room_map.png" && row.Glyph == "\uE723" && row.SecondLine == second, $"the row says '{row.SecondLine}'");
            s.Open(row);
            Pump();
            var list = shell.MailFilesList;
            Check(list.IsOpen && ListRow(shell, "room_map.png").IsHighlighted && list.Files.Rows.Count(r => r.IsHighlighted) == 1, "the list did not open on the file");
            Check(w.GetVisualDescendants().OfType<Border>().Count(b => b.Name == "MailFileRowMark" && b.Classes.Contains("marked") && b.IsEffectivelyVisible) == 1,
                "the file is not marked");
            // 12-17 window pass: the class was there but a Background set on the Border itself hid the colour
            var soft = w.FindResource(w.ActualThemeVariant, "AccentSoft") as Avalonia.Media.ISolidColorBrush;
            var marks = w.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "MailFileRowMark" && b.IsEffectivelyVisible).ToList();
            Check(soft is not null && marks.Single(b => b.Classes.Contains("marked")).Background is Avalonia.Media.ISolidColorBrush { } marked && marked.Color == soft.Color,
                "the marked row has no colour");
            Check(marks.Where(b => !b.Classes.Contains("marked")).All(b => b.Background is null or Avalonia.Media.ISolidColorBrush { Color.A: 0 }),
                "a row the search did not lead to is coloured");
            list.Close();
            s.Open(new SearchRow(new SearchResult(SearchGroupKind.MailFile, "gone.pdf", string.Empty, "999"), string.Empty, false));
            Pump();
            Check(shell.Toast == Localizer.Get("Search.Gone") && list.IsOpen && list.Files.Rows.All(r => !r.IsHighlighted), $"a file gone since: '{shell.Toast}'");
        }));

        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_files_full_line_in_the_mail_settings_opens_the_list_largest_first_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, folder) =>
            {
                ListedFiles(source, folder);
                shell.OpenSettingsSection("Section.EmailRetrieval");
                Pump();
                Check(!Shown<Grid>(w, "MailFilesFullRow").Any(), "M7 shows below the limit");
                source.MailFilesFull = true;
                shell.RefreshMailStatus();
                Pump();
                Check(Shown<TextBlock>(w, "MailFilesFullText").SingleOrDefault()?.Text == Localizer.Get("MailFiles.Full"), "R4: M7 is not in the mail settings");
                var clean = Shown<Button>(w, "MailFilesClean").Single();
                Check(clean.Content as string == Localizer.Get("MailFiles.Clean"), "no 清理…");
                clean.Command!.Execute(null);
                Pump();
                var list = shell.MailFilesList;
                Check(list.IsOpen && list.Sort?.Key == "largest" && Names(list.Files).StartsWith("week9_notes.pdf", StringComparison.Ordinal), "清理… did not open largest first");
                shell.CloseTopmost();
                Pump();
                Check(!list.IsOpen && shell.SettingsOpen, "Esc did not close the list alone");
                Check(source.RemovedMailFiles.Count == 0, "the program deleted something by itself");
            }));

        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_files_clearing_read_text_says_the_files_and_what_stays_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, _) =>
            {
                source.StoredReadText = new ReadTextInfo(3, 1, 2, 1_258_291, 1);
                shell.OpenSettingsSection("Section.Privacy");
                Pump();
                Find<Button>(w, "ReadTextClear").Command!.Execute(null);
                Pump();
                var gap = lang == Localizer.Chinese ? string.Empty : " ";
                var files = string.Format(Localizer.Get("Privacy.ClearRead.Files"), 2, "1.2 MB") + gap + Localizer.Get("Privacy.ClearRead.Kept.One") + gap;
                Check(shell.Dialog.Body == string.Format(Localizer.Get("Privacy.ClearRead.Body"), 3, 1, files), $"R29: the ask says '{shell.Dialog.Body}'");
                shell.Dialog.Buttons.Single(b => b.Danger).Command.Execute(null);
                Pump();
                var done = string.Format(Localizer.Get("Privacy.ClearRead.Done"), 3, 1) + gap + string.Format(Localizer.Get("Privacy.ClearRead.Done.Files"), 2)
                           + gap + Localizer.Get("Privacy.ClearRead.Kept.One");
                Check(shell.Toast == done, $"the clear says '{shell.Toast}'");
                Check(!shell.Settings.Privacy.HasReadText, "kept files still count as text to clear");
            }));

        foreach (var (width, height) in new[] { (1280, 720), (1024, 640) })
        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_files_list_fits_{lang}_{width}x{height}", (_, _) => WithMailFiles(lang, (source, shell, w, folder) =>
            {
                ListedFiles(source, folder);
                source.MailFiles["mail:t1"][0] = source.MailFiles["mail:t1"][0] with { Name = "XYZ202 week 9 lecture notes and the reading list for the mid-semester break.pdf" };
                source.MailFileMails["mail:t1"] = ("XYZ202 Week 9: lecture notes, the reading list and what to prepare before the mid-semester break", "XYZ202 Lecturer",
                    DateTime.Today.AddDays(-7));
                shell.Navigate(NavPage.Knowledge);
                Pump();
                foreach (var name in new[] { "KnowledgeMailFiles", "KnowledgeImport" })
                    Check(Shown<Button>(w, name).All(b => InWindow(b, w)), $"{name} runs past the window");
                shell.OpenMailFiles();
                Pump();
                var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "MailFilesCard");
                Check(InWindow(card, w), "the list runs past the window");
                foreach (var control in w.GetVisualDescendants().OfType<Control>()
                             .Where(c => c.IsEffectivelyVisible && c.Name is "MailFilesFind" or "MailFilesCourse" or "MailFilesSort" or "MailFilesSaveAll" or "MailFilesClose"
                                 or "MailFileOpen" or "MailFileSaveAs" or "MailFileMore" or "MailFileKind" or "MailFileMailLine" or "MailFileOthersLine"))
                    Check(Inside(control, card, w), $"{control.Name} runs past the list");
                Check(Shown<TextBlock>(w, "MailFileName").All(n => n.Bounds.Width >= 80), "a name has less than 80 px");
                var find = Shown<TextBox>(w, "MailFilesFind").Single();
                Check(find.Bounds.Width >= 120, $"the name box has {find.Bounds.Width} px");
            }, width, height));

        // 12-17 window pass: switched to English while the list was closed, its name box and 「全部另存为…」 stayed Chinese
        Test("mail_files_list_words_follow_a_language_changed_while_it_was_closed", (_, _) => WithMailFiles(Localizer.Chinese, (source, shell, w, folder) =>
        {
            ListedFiles(source, folder);
            Check(shell.OpenMailFiles(), "the list did not open");
            Pump();
            // the window was made before the test's language was set: the closed list has already had to follow one change
            var findZh = Shown<TextBox>(w, "MailFilesFind").Single();
            Check(findZh.Watermark == "按名字找" && Shown<Button>(w, "MailFilesSaveAll").Single().Content as string
                      == $"全部另存为…（{shell.MailFilesList.SaveAllCount}）",
                $"the words did not follow the first change: '{findZh.Watermark}'");
            // a save leaves its line and 「打开文件夹」 under the rows
            var target = Directory.CreateDirectory(Path.Combine(folder, "out")).FullName;
            shell.MailFilesList.SaveAllTo(target);
            Pump();
            Check(Shown<Button>(w, "MailFilesOpenFolder").Single().Content as string == "打开文件夹", "no 打开文件夹 after the save");
            shell.MailFilesList.Close();
            Pump();
            Localizer.SetLanguage(Localizer.English);
            Pump();
            Check(shell.OpenMailFiles(), "the list did not open again");
            Pump();
            var find = Shown<TextBox>(w, "MailFilesFind").Single();
            var saveAll = Shown<Button>(w, "MailFilesSaveAll").Single();
            var close = Shown<Button>(w, "MailFilesClose").Single();
            Check(find.Watermark == "Find by name" && Avalonia.Automation.AutomationProperties.GetName(find) == "Find by name"
                  && saveAll.Content as string == $"Save all as… ({shell.MailFilesList.SaveAllCount})" && ToolTip.GetTip(close) as string == Localizer.Get("MailFiles.List.Close"),
                $"the words stayed: '{find.Watermark}', '{saveAll.Content}', '{ToolTip.GetTip(close)}'");
            // 12-17 window pass: the next save's line came in English, its 「打开文件夹」 stayed Chinese (the other way round in the window)
            shell.MailFilesList.SaveAllTo(target);
            Pump();
            var open = Shown<Button>(w, "MailFilesOpenFolder").Single();
            Check(open.Content as string == "Open folder" && shell.MailFilesList.Files.Notice.StartsWith("Saved to ", StringComparison.Ordinal),
                $"after the switch: '{shell.MailFilesList.Files.Notice}' with '{open.Content}'");
        }));

        Test("mail_files_list_follows_the_language_and_opens_files_above_it", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            ListedFiles(source, folder);
            source.MailFiles["mail:t4"].Add(FileRow(15, "rules.txt", MailFileRowKind.Text, 900, MailFileRowState.Taken, path: Real(folder, "rules.txt", "No phones."u8.ToArray()), key: "mail:t4"));
            source.MailFileTexts[15] = new MailFileText("No phones.", false);
            shell.OpenMailFiles();
            Pump();
            var list = shell.MailFilesList;
            Localizer.SetLanguage(Localizer.Chinese);
            Pump();
            Check(list.Title == "邮件里的文件（5）" && list.SizeLine.StartsWith("共 5 个，", StringComparison.Ordinal)
                  && Labels(list.SortOptions) == "最新的在前 | 最大的在前" && ListRow(shell, "room_map.png").OthersLine == "另有 1 封邮件也带着它",
                $"the list did not follow the language: '{list.Title}', '{list.SizeLine}'");

            ListRow(shell, "rules.txt").OpenCommand.Execute(null);
            Pump();
            Check(shell.MailViewer.IsOpen && list.IsOpen, "a text file did not open above the list");
            shell.CloseTopmost();
            Pump();
            Check(!shell.MailViewer.IsOpen && list.IsOpen, "Esc did not close the text first");
            ListRow(shell, "week9_notes.pdf").OpenCommand.Execute(null);
            Pump();
            Check(!list.IsOpen, "the reader opened under the list");
        }));
    }
}
