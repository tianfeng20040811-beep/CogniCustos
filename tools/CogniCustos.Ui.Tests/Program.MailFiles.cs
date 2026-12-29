using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 55, step 4: the files of a mail in the dialog of a pending mail and in the mail's text.</summary>
internal static partial class Program
{
    private const string ExamKey = "mail:demo-01";

    /// <summary>A 1×1 PNG.</summary>
    private static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    /// <summary>Its own demo source and window, in a language, at a size; a folder for real files, gone afterwards.</summary>
    private static void WithMailFiles(string language, Action<DemoShellDataSource, ShellViewModel, ShellWindow, string> body,
        int width = 1280, int height = 720)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "cc-ui-mailfiles-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        var source = new DemoShellDataSource();
        var shell = new ShellViewModel(source);
        var window = new ShellWindow(shell) { Width = width, Height = height };
        window.Show();
        Pump();
        Localizer.SetLanguage(language);
        Pump();
        try
        {
            body(source, shell, window, folder);
        }
        finally
        {
            window.Close();
            Pump();
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
                // a picture still held open is cleared with the temp folder later
            }
        }
    }

    private static MailFileInfo FileRow(long id, string name, MailFileRowKind kind, long bytes, MailFileRowState state, string? reason = null,
        string? path = null, bool inText = false, string key = ExamKey) => new(id, key, name, kind, bytes, inText, state, reason, path);

    private static string Real(string folder, string name, byte[]? bytes = null)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes ?? "%PDF-1.4\n"u8.ToArray());
        return path;
    }

    // Shown<T>(window, name) is the chat cards' (Program.ChatCard.cs): the same lookup, as a list

    private static MailFilesView DialogFilesView(Visual w) => w.GetVisualDescendants().OfType<MailFilesView>().First(v => v.Name == "DialogMailFilesView");

    private static bool Inside(Visual inner, Visual outer, Visual w)
    {
        var a = inner.TranslatePoint(new Point(0, 0), w)!.Value;
        var b = outer.TranslatePoint(new Point(0, 0), w)!.Value;
        return a.X >= b.X - 0.5 && a.X + inner.Bounds.Width <= b.X + outer.Bounds.Width + 0.5;
    }

    private static void MailFileTests()
    {
        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_files_dialog_has_a_part_with_the_seat_plan_and_the_facts_drop_the_names_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, folder) =>
            {
                source.MailFiles[ExamKey][0] = source.MailFiles[ExamKey][0] with { Path = Real(folder, "ABC101_seat_plan.pdf") };
                OpenMailDetails(shell);
                var part = Fold(w, "DialogMailFiles");
                Check(part.IsEffectivelyVisible && part.IsExpanded, "the files part is missing or folded");
                Check(part.GetVisualDescendants().OfType<Border>().First().BorderThickness.Top == 1, "the dialog's files part lost the rule above it");
                // step 7: the demo's exam mail has a OneDrive link after its file (R26)
                Check((string?)part.Header == string.Format(Localizer.Get("MailFiles.Heading.Both"), 1, 1), $"the head reads {part.Header}");
                Check(TopOf(Fold(w, "DialogMailText"), w) < TopOf(part, w) && TopOf(part, w) < TopOf(Fold(w, "DialogWrites"), w),
                    "the files part is not between the mail's text and what confirming writes");
                var name = Shown<TextBlock>(w, "MailFileName").Single();
                var kind = Shown<TextBlock>(w, "MailFileKind").Single();
                Check(name.Text == "ABC101_seat_plan.pdf" && kind.Text == "PDF · 412 KB", $"the row reads {name.Text} / {kind.Text}");
                foreach (var button in new[] { "MailFileOpen", "MailFileSaveAs", "MailFileMore" })
                    Check(Shown<Button>(w, button).Single().Bounds.Height >= 32, $"{button} is missing or under 32 high");
                Check(!Shown<Button>(w, "MailFileTake").Any(), "a file on this computer offers 取出");
                Check(Shown<Button>(w, "MailFileOpen").Single().Content as string == Localizer.Get("MailFiles.Open")
                      && Shown<Button>(w, "MailFileSaveAs").Single().Content as string == Localizer.Get("MailFiles.SaveAs"), "the buttons are not 打开 and 另存为…");
                Head(Fold(w, "DialogMailDetails")).IsChecked = true;
                Pump();
                Check(!w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == Localizer.Get("Mail.Detail.Attachments")),
                    "the facts still list the names next to the files part");
                Check(!w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible
                                                                             && ((t.Text ?? "").Contains("not downloaded", StringComparison.Ordinal)
                                                                                 || (t.Text ?? "").Contains("没有下载", StringComparison.Ordinal))), "the old note is still there");
            }));

        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_files_each_row_says_what_it_is_and_a_refused_one_why_without_buttons_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, folder) =>
            {
                source.MailFiles[ExamKey] =
                [
                    FileRow(1, "week9_notes.docx", MailFileRowKind.Word, 1_258_291, MailFileRowState.Listed),
                    FileRow(2, "image001.png", MailFileRowKind.Picture, 190_464, MailFileRowState.Taken, path: Real(folder, "image001.png", TinyPng), inText: true),
                    FileRow(3, "notice.pdf.exe", MailFileRowKind.Other, 52_000, MailFileRowState.Refused, "program"),
                    FileRow(4, "marks.xlsm", MailFileRowKind.Other, 40_000, MailFileRowState.Refused, "macros"),
                    FileRow(5, "lecture.pdf", MailFileRowKind.Pdf, 31_457_280, MailFileRowState.Refused, "too_large"),
                    FileRow(6, "notice.pdf", MailFileRowKind.Pdf, 9_000, MailFileRowState.Refused, "mismatch"),
                    FileRow(7, "winmail.dat", MailFileRowKind.Other, 70_000, MailFileRowState.Gone, "packed"),
                    FileRow(8, "song.mp3", MailFileRowKind.Other, 3_000_000, MailFileRowState.Refused, "unknown"),
                ];
                OpenMailDetails(shell);
                var rows = shell.DialogFiles.Rows;
                Check(rows.Count == 8 && Fold(w, "DialogMailFiles").Header as string == string.Format(Localizer.Get("MailFiles.Heading.Both"), 8, 1), "not eight rows");
                Check(rows[0].KindLine == string.Format(Localizer.Get("MailFiles.StillInMail"), "1.2 MB") && rows[0].ShowsTake && !rows[0].ShowsOpen,
                    $"the listed row reads {rows[0].KindLine}");
                Check(rows[1].KindLine == Localizer.Get("MailFiles.InText") + " · 186 KB", $"the picture in the text reads {rows[1].KindLine}");
                var reasons = new[]
                {
                    Localizer.Get("MailFiles.Reason.Program"), Localizer.Get("MailFiles.Reason.Macros"),
                    string.Format(Localizer.Get("MailFiles.Reason.TooLarge"), "30.0 MB"), string.Format(Localizer.Get("MailFiles.Reason.Mismatch"), "PDF"),
                    Localizer.Get("MailFiles.Reason.Gone"), Localizer.Get("MailFiles.Reason.Unknown"),
                };
                for (var i = 0; i < reasons.Length; i++)
                {
                    var row = rows[i + 2];
                    Check(row.Note == reasons[i] && !row.ShowsOpen && !row.ShowsTake && !row.HasKindLine, $"{row.Name}: '{row.Note}'");
                }

                var notes = Shown<TextBlock>(w, "MailFileNote").Select(t => t.Text).ToList();
                Check(notes.Count == 6 && notes.SequenceEqual(reasons), "a reason is not on the screen");
                Check(Shown<Button>(w, "MailFileTake").Count() == 1 && Shown<Button>(w, "MailFileOpen").Count() == 1, "buttons on rows that have none");
                Check(Fold(w, "DialogMailFiles").Summary!.StartsWith("week9_notes.docx" + (lang == Localizer.Chinese ? "、" : ", ") + "image001.png", StringComparison.Ordinal),
                    $"the folded line reads {Fold(w, "DialogMailFiles").Summary}");
            }));

        Test("mail_files_get_file_turns_the_row_into_one_that_opens_and_a_failure_keeps_get_file", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            source.MailFiles[ExamKey] =
            [
                FileRow(1, "week9_notes.docx", MailFileRowKind.Word, 1_258_291, MailFileRowState.Listed, path: Real(folder, "week9_notes.docx")),
                FileRow(2, "slides.pdf", MailFileRowKind.Pdf, 300_000, MailFileRowState.Listed),
                FileRow(3, "plan.pdf", MailFileRowKind.Pdf, 300_000, MailFileRowState.Listed),
            ];
            source.MailFileGets[2] = MailFileGetResult.MailMissing;
            source.MailFileGets[3] = MailFileGetResult.Failed;
            OpenMailDetails(shell);
            var rows = shell.DialogFiles.Rows;
            var started = DateTime.UtcNow;
            rows[0].TakeCommand.Execute(null);
            PumpUntil(() => !rows[0].IsBusy);
            Check(source.GotMailFiles.SequenceEqual([1L]) && rows[0].IsTaken && rows[0].ShowsOpen && !rows[0].ShowsTake, "the row did not become a file here");
            Check(rows[0].KindLine == "Word · 1.2 MB" && DateTime.UtcNow - started < TimeSpan.FromSeconds(1), $"it reads {rows[0].KindLine}");
            Pump();
            Check(Shown<Button>(w, "MailFileOpen").Count() == 1, "the row on the screen did not change");
            rows[1].TakeCommand.Execute(null);
            PumpUntil(() => !rows[1].IsBusy);
            Check(rows[1].Note == Localizer.Get("MailFiles.MailMissing") && rows[1].ShowsTake, $"a mail that moved away: '{rows[1].Note}'");
            rows[2].TakeCommand.Execute(null);
            PumpUntil(() => !rows[2].IsBusy);
            Check(rows[2].Note == Localizer.Get("MailFiles.TakeFailed") && rows[2].ShowsTake && rows[2].TakeCommand.CanExecute(null), $"a full disk: '{rows[2].Note}'");
        }));

        // review 12-23: a picture of 18 KB may hold 144 million pixels, half a gigabyte once decoded
        Test("mail_files_a_very_large_picture_is_shown_smaller_or_left_to_another_program", (_, _) => WithMailFiles(Localizer.English, (_, shell, _, folder) =>
        {
            byte[] Blank(int width, int height)
            {
                using var file = new MemoryStream();
                file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
                void Part(string name, byte[] body)
                {
                    byte[] named = [.. System.Text.Encoding.ASCII.GetBytes(name), .. body];
                    var four = new byte[4];
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(four, body.Length);
                    file.Write(four);
                    file.Write(named);
                    var crc = 0xFFFFFFFFu;
                    foreach (var b in named)
                    {
                        crc ^= b;
                        for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
                    }

                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(four, ~crc);
                    file.Write(four);
                }

                var size = new byte[13];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(size, width);
                System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(size.AsSpan(4), height);
                size[8] = 1; // one bit a pixel, grey
                Part("IHDR", size);
                using var packed = new MemoryStream();
                using (var zip = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Fastest, true))
                    zip.Write(new byte[(width / 8 + 1) * height]);
                Part("IDAT", packed.ToArray());
                Part("IEND", []);
                return file.ToArray();
            }

            var host = (IMailFileHost)shell;
            var large = Real(folder, "large.png", Blank(8000, 4000));
            var huge = Real(folder, "huge.png", Blank(12000, 12000));
            var shown = host.OpenMailPicture(large) && shell.ViewedPicture is Avalonia.Media.Imaging.Bitmap { PixelSize.Width: 3000 };
            var left = !host.OpenMailPicture(huge) && MailPictureLoad.Load(huge, "huge.png") is null;
            Check(shown && left && MailPictureLoad.Load(large, "large.png") is not null,
                $"32 million pixels shown at 3000 wide: {shown} ({(shell.ViewedPicture as Avalonia.Media.Imaging.Bitmap)?.PixelSize}); 144 million not decoded: {left}; file {new FileInfo(huge).Length} bytes");
        }));

        Test("mail_files_each_kind_opens_where_it_is_read", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            source.MailFiles[ExamKey] =
            [
                FileRow(1, "ABC101_seat_plan.pdf", MailFileRowKind.Pdf, 421_888, MailFileRowState.Taken, path: Real(folder, "ABC101_seat_plan.pdf")),
                FileRow(2, "timetable.png", MailFileRowKind.Picture, 70, MailFileRowState.Taken, path: Real(folder, "timetable.png", TinyPng)),
                FileRow(3, "readme.txt", MailFileRowKind.Text, 40, MailFileRowState.Taken, path: Real(folder, "readme.txt", "Bring a pencil."u8.ToArray())),
                FileRow(4, "marks.xlsx", MailFileRowKind.Sheet, 30_000, MailFileRowState.Taken, path: Real(folder, "marks.xlsx", "PK"u8.ToArray())),
            ];
            source.MailFileTexts[3] = new MailFileText("Bring a pencil.", false);
            OpenMailDetails(shell);
            var rows = shell.DialogFiles.Rows;

            rows[1].OpenCommand.Execute(null);
            Pump();
            Check(shell.IsPictureViewOpen && shell.Dialog.IsOpen, "the picture did not open large over the dialog");
            shell.CloseTopmost();
            Pump();
            Check(!shell.IsPictureViewOpen && shell.Dialog.IsOpen, "Esc did not close the picture first");

            rows[2].OpenCommand.Execute(null);
            Pump();
            Check(shell.MailViewer is { IsOpen: true, IsFile: true, Subject: "readme.txt", Body: "Bring a pencil." }, "the text file is not shown");
            Check(shell.MailViewer.SenderText == string.Format(Localizer.Get("MailFiles.View.From"), "ABC101 Midterm Exam: venue and time")
                  && shell.MailViewer.Title == Localizer.Get("MailFiles.View.Title") && shell.MailViewer.Notes.Count == 0, $"it says {shell.MailViewer.SenderText}");
            shell.CloseTopmost();
            Pump();
            Check(!shell.MailViewer.IsOpen && shell.Dialog.IsOpen, "closing the file did not go back to the dialog");

            rows[3].OpenCommand.Execute(null);
            Pump();
            var ask = Shown<Border>(w, "MailFileAsk").SingleOrDefault();
            Check(ask is not null && rows[3].Asking && source.OpenedOutside.Count == 0, "a spreadsheet opened without asking");
            Check(ask!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Localizer.Get("MailFiles.AskOutside")), "the question is not M17");
            // Fable 12-17 on step 4: 「打开」 and 「先不开」, and Enter does not open it
            var answers = ask.GetVisualDescendants().OfType<Button>().ToList();
            Check(answers.Select(b => b.Content as string).SequenceEqual([Localizer.Get("MailFiles.Open"), Localizer.Get("MailFiles.NotNow")]) && answers[1].IsFocused,
                $"the answers are {string.Join(" / ", answers.Select(b => b.Content))}, focus on 先不开 {answers.LastOrDefault()?.IsFocused}");
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(!rows[3].Asking && source.OpenedOutside.Count == 0 && !Shown<Border>(w, "MailFileAsk").Any(), "Enter opened it or left the question");
            rows[3].OpenCommand.Execute(null);
            rows[3].OpenOutsideCommand.Execute(null);
            Pump();
            Check(source.OpenedOutside.SequenceEqual([4L]) && !rows[3].Asking, "agreeing did not open it outside");

            rows[0].OpenCommand.Execute(null);
            PumpUntil(() => shell.Reader.IsOpen);
            Check(shell.Reader.IsOpen && !shell.Dialog.IsOpen && shell.Inbox.Any(e => e.Mail?.Key == ExamKey), "the PDF did not open in the reader, or the card went");
        }));

        Test("mail_files_a_file_from_the_mails_text_goes_back_to_the_mail", (_, _) => WithMailFiles(Localizer.Chinese, (source, shell, w, folder) =>
        {
            source.MailFiles[ExamKey] = [FileRow(3, "readme.txt", MailFileRowKind.Text, 40, MailFileRowState.Taken, path: Real(folder, "readme.txt", "x"u8.ToArray()))];
            source.MailFileTexts[3] = new MailFileText(new string('字', 20), true);
            shell.OpenMailOriginalCommand.Execute(ExamKey);
            Pump();
            Check(shell.MailViewer.ShowsMail && shell.ViewerFiles.Rows.Count == 1 && Shown<StackPanel>(w, "MailViewerFiles").Any(), "the mail's text has no files");
            Check(!Shown<TextBlock>(w, "MailViewerAttachments").Any(), "the names line shows next to the files");
            Check(!shell.MailViewer.Notes.Any(n => n.Contains("附件", StringComparison.Ordinal)), "the note still says attachments are not here");
            shell.ViewerFiles.Rows[0].OpenCommand.Execute(null);
            Pump();
            Check(shell.MailViewer.IsFile && !Shown<StackPanel>(w, "MailViewerFiles").Any(), "the file is not shown, or its mail's files still are");
            Check(shell.MailViewer.Notes.SequenceEqual([string.Format(Localizer.Get("MailFiles.View.Cut"), MailViewerViewModel.FileChars)]), "a cut file does not say so");
            shell.MailViewer.CloseCommand.Execute(null);
            Pump();
            Check(shell.MailViewer is { IsOpen: true, ShowsMail: true, Subject: "ABC101 Midterm Exam: venue and time" }, "closing the file did not go back to the mail");
            shell.MailViewer.CloseCommand.Execute(null);
            Pump();
            Check(!shell.MailViewer.IsOpen, "the second close did not close");
        }));

        Test("mail_files_save_as_says_where_it_went_and_opens_that_folder", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            var own = Real(folder, "ABC101_seat_plan.pdf");
            source.MailFiles[ExamKey][0] = source.MailFiles[ExamKey][0] with { Path = own };
            OpenMailDetails(shell);
            var row = shell.DialogFiles.Rows[0];
            row.SaveTo(@"C:\made-up\Downloads\ABC101_seat_plan.pdf");
            Pump();
            Check(source.SavedMailFiles.SequenceEqual([(1L, @"C:\made-up\Downloads\ABC101_seat_plan.pdf")]), "it was not saved there");
            Check(shell.DialogFiles.Notice == @"Saved to C:\made-up\Downloads\ABC101_seat_plan.pdf." && Shown<WrapPanel>(w, "MailFilesNotice").Any(),
                $"it says '{shell.DialogFiles.Notice}'");
            Shown<Button>(w, "MailFilesOpenFolder").Single().Command!.Execute(null);
            Check(source.OpenedFolders.LastOrDefault() == (@"C:\made-up\Downloads", @"C:\made-up\Downloads\ABC101_seat_plan.pdf"), "the folder did not open on the file");
            row.SaveTo(@"C:\readonly\ABC101_seat_plan.pdf");
            Pump();
            Check(row.Note == Localizer.Get("MailFiles.SaveFailed") && row.IsTaken && File.Exists(own), $"a folder that refuses: '{row.Note}'");
            row.ShowInFolderCommand.Execute(null);
            Check(source.OpenedFolders.LastOrDefault() == (folder, own), "在文件夹里看 did not show the app's own copy");
            Localizer.SetLanguage(Localizer.Chinese);
            Pump();
            Check(shell.DialogFiles.Notice == @"已存到 C:\made-up\Downloads\ABC101_seat_plan.pdf。" && row.OpenText == "打开" && row.Note == Localizer.Get("MailFiles.SaveFailed"),
                "the lines did not follow the language");
        }));

        Test("mail_files_a_file_deleted_outside_is_listed_again_to_get_once_more", (_, _) => WithMailFiles(Localizer.English, (source, shell, _, folder) =>
        {
            var own = Real(folder, "ABC101_seat_plan.pdf");
            source.CheckMailFilesOnDisk = true;
            source.MailFiles[ExamKey][0] = source.MailFiles[ExamKey][0] with { Path = own };
            OpenMailDetails(shell);
            File.Delete(own);
            shell.DialogFiles.Rows[0].OpenCommand.Execute(null);
            Pump();
            var row = shell.DialogFiles.Rows[0];
            Check(row.ShowsTake && row.Note == Localizer.Get("MailFiles.NotHere") && !shell.Reader.IsOpen, $"R28: '{row.Note}', take {row.ShowsTake}");
        }));

        Test("mail_files_part_folds_says_the_names_and_stays_folded", (_, _) => WithMailFiles(Localizer.English, (_, shell, w, _) =>
        {
            OpenMailDetails(shell);
            Head(Fold(w, "DialogMailFiles")).IsChecked = false;
            Pump();
            var line = Fold(w, "DialogMailFiles").GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "FoldSummary");
            // step 7: the demo's exam mail also shares a OneDrive folder; the folded line names the file, then the link (ruling ㊲)
            Check(line.IsEffectivelyVisible && line.Text == "ABC101_seat_plan.pdf, ABC101 past papers", $"folded, the head says {line.Text}");
            shell.Dialog.CancelCommand.Execute(null);
            Pump();
            OpenMailDetails(shell);
            Check(!Fold(w, "DialogMailFiles").IsExpanded && shell.PartOpen("mail.files") == false, "the files part opened again");
        }));

        Test("mail_files_a_mail_read_before_lists_its_names_without_the_old_note", (_, _) => WithMailFiles(Localizer.Chinese, (source, shell, w, _) =>
        {
            source.MailFiles.Remove(ExamKey);
            source.CloudLinks.Remove(ExamKey); // read before the files were listed, so before step 7's links too
            OpenMailDetails(shell);
            var exam = shell.Dialog.Entry!;
            Check(!Fold(w, "DialogMailFiles").IsEffectivelyVisible && exam.ShowsAttachmentNames && exam.AttachmentsFull == "ABC101_seat_plan.pdf",
                $"names: '{exam.AttachmentsFull}'");
            shell.OpenMailOriginalCommand.Execute(ExamKey);
            Pump();
            Check(shell.MailViewer.AttachmentsLine == "附件：ABC101_seat_plan.pdf" && Shown<TextBlock>(w, "MailViewerAttachments").Any()
                  && !Shown<StackPanel>(w, "MailViewerFiles").Any(), $"the mail's text says '{shell.MailViewer.AttachmentsLine}'");
        }));

        Test("mail_files_a_report_row_folds_its_files_and_opens_them_above_the_list", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            source.MailFiles[ExamKey] =
            [
                FileRow(1, "ABC101_seat_plan.pdf", MailFileRowKind.Pdf, 421_888, MailFileRowState.Taken, path: Real(folder, "ABC101_seat_plan.pdf")),
                FileRow(3, "readme.txt", MailFileRowKind.Text, 40, MailFileRowState.Taken, path: Real(folder, "readme.txt", "x"u8.ToArray())),
            ];
            source.MailFileTexts[3] = new MailFileText("Bring a pencil.", false);
            source.CloudLinks.Remove(ExamKey); // the files alone; a report row's links: mail_cloud_links_report_rows…
            shell.RefreshMailStatus();
            shell.OpenMailReportCommand.Execute(null);
            Pump();
            var row = shell.MailReport.Rows.Single();
            FoldSection ReportFold() => w.GetVisualDescendants().OfType<FoldSection>().Single(f => f.Name == "MailReportFiles" && f.IsEffectivelyVisible);
            var fold = ReportFold();
            Check(row.HasFiles && !fold.IsExpanded && (string?)fold.Header == "Attachments (2)" && fold.Summary == "ABC101_seat_plan.pdf, readme.txt",
                $"the row's files read {fold.Header} / {fold.Summary}, open {fold.IsExpanded}");
            Check(!row.FromLine.Contains(string.Format(Localizer.Get("Mail.Report.Attach"), 1), StringComparison.Ordinal)
                  && !row.FromLine.Contains("Attach", StringComparison.OrdinalIgnoreCase), $"the line above counts them again: {row.FromLine}");
            Check(fold.GetVisualDescendants().OfType<Border>().First().BorderThickness == default, "a rule cuts the files off from their mail");
            Check(!Shown<TextBlock>(w, "MailFileName").Any(), "the files show before the row's part is opened");
            Head(fold).IsChecked = true;
            Pump();
            Check(Shown<TextBlock>(w, "MailFileName").Select(t => t.Text).SequenceEqual(["ABC101_seat_plan.pdf", "readme.txt"]), "the opened part does not list the two files");

            row.Files!.Rows[1].OpenCommand.Execute(null);
            Pump();
            Check(shell.MailViewer is { IsOpen: true, IsFile: true } && shell.MailReport.IsOpen
                  && shell.MailViewer.SenderText == string.Format(Localizer.Get("MailFiles.View.From"), row.Subject), $"the text file: {shell.MailViewer.SenderText}");
            shell.CloseTopmost();
            Pump();
            Check(!shell.MailViewer.IsOpen && shell.MailReport.IsOpen, "closing the file did not go back to the list");

            shell.ApplyLanguage(Localizer.Chinese);
            Pump();
            fold = ReportFold();
            Check(fold.IsExpanded && (string?)fold.Header == "附件（2）" && Shown<TextBlock>(w, "MailFileKind").First().Text == "PDF · 412 KB",
                $"after the switch: {fold.Header}, open {fold.IsExpanded}");

            shell.MailReport.Rows[0].Files!.Rows[0].OpenCommand.Execute(null);
            PumpUntil(() => shell.Reader.IsOpen);
            Check(shell.Reader.IsOpen && !shell.MailReport.IsOpen, "the PDF did not close the list and open the reader");
        }));

        Test("mail_files_a_question_or_a_save_below_the_scrolled_list_comes_into_sight", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, folder) =>
        {
            var many = Enumerable.Range(1, 9).Select(i => FileRow(i, $"week{i}_notes.pdf", MailFileRowKind.Pdf, 300_000, MailFileRowState.Taken, path: Real(folder, $"w{i}.pdf"))).ToList();
            many.Add(FileRow(10, "marks.xlsx", MailFileRowKind.Sheet, 30_000, MailFileRowState.Taken, path: Real(folder, "marks.xlsx", "PK"u8.ToArray())));
            source.MailFiles[ExamKey] = many;
            shell.RefreshMailStatus();
            shell.OpenMailReportCommand.Execute(null);
            Pump();
            var fold = w.GetVisualDescendants().OfType<FoldSection>().Single(f => f.Name == "MailReportFiles" && f.IsEffectivelyVisible);
            Head(fold).IsChecked = true;
            Pump();
            var view = w.GetVisualDescendants().OfType<MailFilesView>().Single(v => v.Name == "MailReportFilesView");
            var scroll = view.GetVisualAncestors().OfType<ScrollViewer>().First();
            scroll.Offset = default;
            Pump();
            bool InSight(Control c)
            {
                var top = scroll.TranslatePoint(default, w)!.Value.Y;
                var y = c.TranslatePoint(default, w)!.Value.Y;
                return c.IsEffectivelyVisible && y >= top - 0.5 && y + c.Bounds.Height <= top + scroll.Bounds.Height + 0.5;
            }

            var files = shell.MailReport.Rows[0].Files!;
            files.Rows[9].OpenCommand.Execute(null);
            PumpUntil(() => scroll.Offset.Y > 0);
            var ask = w.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "MailFileAsk" && b.IsEffectivelyVisible);
            Check(InSight(ask), $"the question for the last file is out of sight (offset {scroll.Offset.Y})");

            files.Rows[9].CancelOutsideCommand.Execute(null);
            scroll.Offset = default;
            Pump();
            files.Rows[0].SaveTo(@"C:\made-up\Downloads\week1_notes.pdf");
            PumpUntil(() => scroll.Offset.Y > 0);
            Check(InSight(w.GetVisualDescendants().OfType<WrapPanel>().Single(p => p.Name == "MailFilesNotice" && p.IsEffectivelyVisible)),
                "the line saying where the copy went is out of sight");
        }, 1024, 640));

        Test("mail_files_a_report_row_without_listed_files_has_no_part", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, _) =>
        {
            source.MailFiles.Remove(ExamKey);
            source.CloudLinks.Remove(ExamKey); // read before the files were listed, so before step 7's links too
            shell.RefreshMailStatus();
            shell.OpenMailReportCommand.Execute(null);
            Pump();
            Check(shell.MailReport.Rows.Single() is { HasFiles: false } && !w.GetVisualDescendants().OfType<FoldSection>().Any(f => f.Name == "MailReportFiles" && f.IsEffectivelyVisible)
                  && shell.MailReport.Rows[0].FromLine.EndsWith(string.Format(Localizer.Get("Mail.Report.Attach"), 1), StringComparison.Ordinal),
                "a mail read before files were listed shows a part, or lost its count");
        }));

        foreach (var (width, height) in new[] { (1280, 720), (1024, 640) })
        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_files_rows_fit_the_dialog_{lang}_{width}x{height}", (_, _) => WithMailFiles(lang, (source, shell, w, folder) =>
            {
                source.MailFiles[ExamKey] =
                [
                    FileRow(1, "ABC101 Midterm seat plan for all tutorial groups, final version (2).pdf", MailFileRowKind.Pdf, 421_888, MailFileRowState.Taken,
                        path: Real(folder, "a.pdf")),
                    FileRow(2, "Week 9 lecture notes and the reading list for the mid-semester break.docx", MailFileRowKind.Word, 1_258_291, MailFileRowState.Listed),
                    FileRow(3, "notice.pdf.exe", MailFileRowKind.Other, 52_000, MailFileRowState.Refused, "program"),
                ];
                OpenMailDetails(shell);
                var view = DialogFilesView(w);
                var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "DialogCard");
                Check(Inside(view, card, w), "the files part runs past the dialog");
                foreach (var control in w.GetVisualDescendants().OfType<Control>()
                             .Where(c => c.IsEffectivelyVisible && c.Name is "MailFileOpen" or "MailFileSaveAs" or "MailFileMore" or "MailFileTake" or "MailFileKind" or "MailFileNote"))
                    Check(Inside(control, view, w), $"{control.Name} runs past the dialog");
                var name = Shown<TextBlock>(w, "MailFileName").First();
                Check(name.Bounds.Width >= 80, $"the name has {name.Bounds.Width} px");
            }, width, height));
    }
}
