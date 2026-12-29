using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 55, step 6c (R18, R19): what the sender marked sits at the top of the mail's text under 「发件人标出来的」; the sender's
/// own mark is a small tag after the category, or a line in 邮件信息 on a card that says 重要邮件; those mails come first in
/// the report; the advert shows neither (line E's rulings ㉗–㉚ of 12-17). The demo's made-up mails only.
/// </summary>
internal static partial class Program
{
    private static InboxEntry MailEntry(ShellViewModel vm, string start) =>
        vm.Inbox.First(e => e.IsMail && e.Mail!.Subject.StartsWith(start, StringComparison.Ordinal));

    /// <summary>The sender's-mark tags drawn inside <paramref name="within"/> (for <paramref name="entry"/> when given).</summary>
    private static List<Border> FlagChips(Visual within, object? entry = null) =>
        within.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("flagChip") && b.IsEffectivelyVisible
                        && (entry is null || ReferenceEquals(b.DataContext, entry))
                        && b.Child is TextBlock { Text: var t } && t == Localizer.Get("Mail.Flag"))
            .ToList();

    /// <summary>The heading and the passages of a highlights box.</summary>
    private static (string? Heading, List<string?> Lines) MarkedBox(Border box) =>
        (box.GetVisualDescendants().OfType<TextBlock>().First(t => t is not SelectableTextBlock).Text,
         box.GetVisualDescendants().OfType<SelectableTextBlock>().Select(t => t.Text).ToList());

    private static void ReadDemoMail(ShellViewModel shell)
    {
        _ = shell.ReadMailCoreAsync();
        PumpUntil(() => !shell.MailReading, "the read");
    }

    /// <summary>
    /// Ruling ㉝: each tags-then-title row shown in <paramref name="within"/> shows its title whole, or gives it at least 140 px,
    /// or puts it on a line of its own at the row's full width; and the title never runs past the row. What is wrong, listed.
    /// </summary>
    private static List<string> SqueezedTitles(Visual within)
    {
        const double Floor = 140;
        var found = new List<string>();
        foreach (var row in within.GetVisualDescendants().OfType<Views.ChipsThenTitle>().Where(r => r.IsEffectivelyVisible))
        {
            var title = row.Children[^1];
            if (!title.IsVisible) continue;
            var has = title.Bounds.Width;
            var fine = row.TitleWholeWidth <= has + 0.5 || has >= Floor - 0.5 || row.TitleOnOwnLine && has >= row.Bounds.Width - 0.5;
            if (!fine || title.Bounds.Right > row.Bounds.Width + 0.5)
            {
                var words = title as TextBlock ?? title.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
                found.Add($"'{words?.Text}' has {has:0} px at {title.Bounds.X:0} of {row.TitleWholeWidth:0} needed (row {row.Bounds.Width:0} px)");
            }
        }
        return found;
    }

    private static void MailMarksTests()
    {
        foreach (var language in new[] { Localizer.Chinese, Localizer.English })
        {
            var zh = language == Localizer.Chinese;
            var other = zh ? Localizer.English : Localizer.Chinese;

            Test($"mail_marks_cards_show_the_senders_mark_once_after_the_category_{language}", (_, _) => WithMailFiles(language, (source, shell, w, _) =>
            {
                ReadDemoMail(shell);
                shell.Navigate(NavPage.Inbox);
                Pump();
                var exam = MailEntry(shell, "ABC101");
                var admin = MailEntry(shell, "Semester");
                var work = MailEntry(shell, "DEF204");
                Check(exam is { HasFlagChip: false, HasFlagLine: true } && admin is { HasFlagChip: true, HasFlagLine: false }
                      && work is { HasFlagChip: false, HasFlagLine: false },
                    $"{language}: chip/line exam {exam.HasFlagChip}/{exam.HasFlagLine}, admin {admin.HasFlagChip}/{admin.HasFlagLine}, work {work.HasFlagChip}/{work.HasFlagLine}");
                var chips = FlagChips(w, admin);
                Check(chips.Count == 1 && FlagChips(w, exam).Count == 0 && FlagChips(w, work).Count == 0, $"{language}: the inbox page draws the tag {chips.Count} times on 03, or on 01/02");
                // its own class (flagChip, so a card keeps one kind chip) in the amber of a changed time
                var amber = (ISolidColorBrush)w.FindResource(w.ActualThemeVariant, "CloudBadge")!;
                var amberInk = (ISolidColorBrush)w.FindResource(w.ActualThemeVariant, "CloudBadgeInk")!;
                Check(chips[0].Background is ISolidColorBrush ground && ground.Color == amber.Color
                      && (chips[0].Child as TextBlock)?.Foreground is ISolidColorBrush ink && ink.Color == amberInk.Color && !chips[0].Classes.Contains("kindChip"),
                    $"{language}: the tag is not the amber flagChip");

                // right after the category chip, on its line
                var category = w.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("kindChip") && !b.Classes.Contains("warn")
                    && ReferenceEquals(b.DataContext, admin) && b.IsEffectivelyVisible);
                var c = category.TranslatePoint(new Point(0, 0), w)!.Value;
                var f = chips[0].TranslatePoint(new Point(0, 0), w)!.Value;
                var gap = f.X - (c.X + category.Bounds.Width);
                Check(gap >= 0 && gap <= 12 && Math.Abs(f.Y + chips[0].Bounds.Height / 2 - (c.Y + category.Bounds.Height / 2)) <= 1,
                    $"{language}: the tag is not right after the category ({gap:0.#} px, {f.Y:0.#} vs {c.Y:0.#})");
                var title = w.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == admin.DisplayTitle && ReferenceEquals(t.DataContext, admin) && t.IsEffectivelyVisible);
                Check(title.Bounds.Width >= 120, $"{language}: the title is left {title.Bounds.Width:0} px");

                // a language switch rewords it
                Localizer.SetLanguage(other);
                Pump();
                var again = FlagChips(w, MailEntry(shell, "Semester"));
                Check(again.Count == 1 && (again[0].Child as TextBlock)?.Text == (zh ? "Marked important by the sender" : "发件人标了重要"),
                    $"{language}: after the switch the tag says '{(again.FirstOrDefault()?.Child as TextBlock)?.Text}'");
                Localizer.SetLanguage(language);
                Pump();

                // 重要发件人 is another tag: with @example.edu listed, 01 gets the small tag too, on the today page as well
                source.AddImportantSender("@example.edu");
                shell.ReloadBoards();
                shell.Navigate(NavPage.Today);
                Pump();
                var listedExam = MailEntry(shell, "ABC101");
                Check(listedExam is { HasFlagChip: true, HasFlagLine: false } && shell.PendingPreview.Contains(listedExam) && FlagChips(w, listedExam).Count == 1,
                    $"{language}: a listed sender's card: chip {listedExam.HasFlagChip}, on the today page {FlagChips(w, listedExam).Count}");
            }));

            Test($"mail_marks_dialog_puts_the_highlights_first_and_the_mark_in_the_details_{language}", (_, _) => WithMailFiles(language, (source, shell, w, _) =>
            {
                shell.SetPartOpen("mail.details", true);
                OpenMailDetails(shell);
                var box = Shown<Border>(w, "DialogMailMarked").SingleOrDefault();
                Check(box is not null, $"{language}: no highlights in 邮件内容");
                var (heading, lines) = MarkedBox(box!);
                Check(heading == (zh ? "发件人标出来的" : "Highlighted by the sender") && lines.SequenceEqual(["Venue: DK A", "Please bring your student card."]),
                    $"{language}: the box says '{heading}': [{string.Join(" | ", lines)}]");
                var preview = Shown<Border>(w, "DialogMailPreview").Single();
                Check(TopOf(box!, w) < TopOf(preview, w), $"{language}: the highlights are not above the text");
                var dialog = w.GetVisualDescendants().OfType<ContentControl>().First(c => c.Name == "DialogEntry");
                var line = Shown<SelectableTextBlock>(w, "DialogMailFlagLine").SingleOrDefault();
                Check(FlagChips(dialog).Count == 0 && line?.Text == (zh ? "发件人标了重要" : "Marked important by the sender"),
                    $"{language}: 重要邮件 card: tags {FlagChips(dialog).Count}, line '{line?.Text}'");
                shell.CloseTopmost();
                Pump();

                // 03 has no 重要邮件 tag: the small tag in the dialog's head, no line; 02 has neither, and no box
                ReadDemoMail(shell);
                var admin = MailEntry(shell, "Semester");
                admin.Command!.Execute(admin.Head);
                Pump();
                dialog = w.GetVisualDescendants().OfType<ContentControl>().First(c => c.Name == "DialogEntry");
                var adminBox = Shown<Border>(w, "DialogMailMarked").SingleOrDefault();
                Check(FlagChips(dialog).Count == 1 && !Shown<SelectableTextBlock>(w, "DialogMailFlagLine").Any()
                      && adminBox is not null && MarkedBox(adminBox).Lines.SequenceEqual(["No action is needed today."]),
                    $"{language}: 03's dialog: tags {FlagChips(dialog).Count}, box {adminBox is not null}");
                shell.CloseTopmost();
                Pump();
                var work = MailEntry(shell, "DEF204");
                work.Command!.Execute(work.Head);
                Pump();
                dialog = w.GetVisualDescendants().OfType<ContentControl>().First(c => c.Name == "DialogEntry");
                Check(FlagChips(dialog).Count == 0 && !Shown<SelectableTextBlock>(w, "DialogMailFlagLine").Any() && !Shown<Border>(w, "DialogMailMarked").Any(),
                    $"{language}: 02's dialog shows a mark or highlights it does not have");
            }));

            Test($"mail_marks_original_shows_the_mark_and_the_highlights_above_the_text_and_the_advert_neither_{language}", (_, _) => WithMailFiles(language, (_, shell, w, _) =>
            {
                shell.OpenMailOriginalCommand.Execute("mail:demo-01");
                Pump();
                var flag = Shown<Border>(w, "MailViewerFlag").SingleOrDefault();
                var box = Shown<Border>(w, "MailViewerMarked").SingleOrDefault();
                var body = Shown<SelectableTextBlock>(w, "MailViewerBody").Single();
                Check(shell.MailViewer.IsOpen && (flag?.Child as TextBlock)?.Text == (zh ? "发件人标了重要" : "Marked important by the sender") && box is not null
                      && MarkedBox(box).Lines.SequenceEqual(["Venue: DK A", "Please bring your student card."]) && TopOf(box, w) < TopOf(body, w),
                    $"{language}: the original: tag '{(flag?.Child as TextBlock)?.Text}', box {box is not null}");
                shell.CloseTopmost();
                Pump();
                shell.OpenMailOriginalCommand.Execute("mail:demo-05");
                Pump();
                Check(shell.MailViewer.IsOpen && !Shown<Border>(w, "MailViewerFlag").Any() && !Shown<Border>(w, "MailViewerMarked").Any(),
                    $"{language}: the advert's original shows the sender's mark or highlights");
            }));
        }

        Test("mail_marks_report_puts_the_senders_marked_first_and_leaves_the_advert_alone", (_, _) => WithMailFiles(Localizer.Chinese, (source, shell, w, _) =>
        {
            ReadDemoMail(shell);
            shell.OpenMailReportCommand.Execute(null);
            Pump();
            var report = shell.MailReport;
            var rows = report.Rows.ToList();
            var rest = rows.Skip(1).Select(r => r.Item.SentAt ?? DateTime.MinValue).ToList();
            Check(rows.Count == 4 && rows[0].Item.Subject.StartsWith("Semester", StringComparison.Ordinal) && rows[0].IsFlagged
                  && rows.Skip(1).All(r => !r.IsFlagged) && rest.SequenceEqual(rest.OrderByDescending(s => s)),
                $"the rows: {string.Join(", ", rows.Select(r => r.Item.Subject[..Math.Min(10, r.Item.Subject.Length)] + (r.IsFlagged ? "*" : "")))}");
            Check(report.AdRows.Count == 1 && report.AdRows[0].Item.Subject.StartsWith("Bookstore", StringComparison.Ordinal) && !report.AdRows[0].IsFlagged,
                $"the advert: {report.AdRows.FirstOrDefault()?.Item.Subject}");
            var list = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "MailReportList");
            Check(FlagChips(list).Count == 1 && FlagChips(list, rows[0]).Count == 1, $"the report draws {FlagChips(list).Count} tags");

            // under 按发件人, 01 and 03 come first under @example.edu (newest first between them), then 02
            source.AddImportantSender("@example.edu");
            shell.CloseTopmost();
            shell.OpenMailReportCommand.Execute(null);
            Pump();
            report.BySenderTabCommand.Execute(null);
            Pump();
            var group = report.Groups.FirstOrDefault(g => g.Group.Entry == "@example.edu");
            var mails = group?.Mails.Select(m => m.Subject[..Math.Min(8, m.Subject.Length)] + (m.IsFlagged ? "*" : "")).ToList() ?? [];
            Check(group is not null && mails.SequenceEqual(["ABC101 M*", "Semester*", "DEF204 A"]), $"by sender: {string.Join(", ", mails)}");
            group!.Expanded = true;
            Pump();
            var view = w.GetVisualDescendants().OfType<Views.MailBySenderView>().First();
            Check(FlagChips(view).Count == 2, $"by sender draws {FlagChips(view).Count} tags");
        }));

        // ruling ㉝ (12-17 real-window pass): in English 重要发件人, 考试 and the sender's mark left the title nothing on the today
        // card, one word a line in the dialog's head, and the report's subject ran under its status
        Test("chips_then_title_keeps_a_title_beside_short_tags_and_moves_it_below_long_ones", (_, _) =>
        {
            const string Long = "A made-up subject that is far too long for this small row of four hundred pixels";
            static Border Tag(double width, bool shown = true) => new() { Width = width, Height = 20, IsVisible = shown };
            static TextBlock Title(string text) => new() { Text = text, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
            var row = new Views.ChipsThenTitle { MinTitleWidth = 160, LineSpacing = 6 };
            var stack = new StackPanel { Children = { row } };
            var window = new Window { Width = 400, Height = 300, Content = stack };
            window.Show();
            TextBlock Fill(string words, params Border[] tags)
            {
                row.Children.Clear();
                row.Children.AddRange(tags);
                var title = Title(words);
                row.Children.Add(title);
                Pump();
                return title;
            }

            try
            {
                // 330 px of tags leave 70: the long title starts a line of its own at the full width
                var t = Fill(Long, Tag(110), Tag(110), Tag(110));
                Check(row.TitleOnOwnLine && t.Bounds.X == 0 && Math.Abs(t.Bounds.Width - 400) < 0.5 && Math.Abs(t.Bounds.Y - 26) < 0.5
                      && Math.Abs(row.Bounds.Height - (26 + t.Bounds.Height)) < 0.5,
                    $"long tags: own line {row.TitleOnOwnLine}, title at ({t.Bounds.X:0},{t.Bounds.Y:0}) {t.Bounds.Width:0} px, row {row.Bounds.Height:0} high");

                // 120 px of tags leave 280: the title stays beside them and is trimmed at the row's edge
                t = Fill(Long, Tag(40), Tag(40), Tag(40));
                Check(!row.TitleOnOwnLine && Math.Abs(t.Bounds.X - 120) < 0.5 && Math.Abs(t.Bounds.Right - 400) < 0.5 && t.Bounds.Y < 20,
                    $"short tags: own line {row.TitleOnOwnLine}, title at ({t.Bounds.X:0},{t.Bounds.Y:0}) {t.Bounds.Width:0} px");

                // 40 px left is less than the minimum, but a short title fits there whole
                t = Fill("Q1", Tag(120), Tag(120), Tag(120));
                Check(!row.TitleOnOwnLine && Math.Abs(t.Bounds.X - 360) < 0.5 && row.TitleWholeWidth <= 40,
                    $"a short title: own line {row.TitleOnOwnLine}, at {t.Bounds.X:0}, needs {row.TitleWholeWidth:0}");

                // tags wider than the row wrap among themselves; the title joins their last line when there is room, else goes below
                var tags = new[] { Tag(110), Tag(110), Tag(110), Tag(110), Tag(110) };
                t = Fill(Long, tags);
                var mid = tags[3].Bounds.Y + tags[3].Bounds.Height / 2;
                Check(tags[3].Bounds.X == 0 && tags[3].Bounds.Y >= 26 - 0.5 && tags[3].Bounds.Y <= 28 && !row.TitleOnOwnLine && Math.Abs(t.Bounds.X - 220) < 0.5
                      && Math.Abs(t.Bounds.Y + t.Bounds.Height / 2 - mid) <= 1, // centred on the tags' line, give or take the layout's rounding
                    $"five tags: the fourth at ({tags[3].Bounds.X:0.##},{tags[3].Bounds.Y:0.##}) h {tags[3].Bounds.Height:0.##}, the title at ({t.Bounds.X:0.##},{t.Bounds.Y:0.##}) h {t.Bounds.Height:0.##}, own line {row.TitleOnOwnLine}");
                t = Fill(Long, Tag(110), Tag(110), Tag(110), Tag(110), Tag(110), Tag(110));
                Check(row.TitleOnOwnLine && t.Bounds.X == 0 && t.Bounds.Y >= 52 - 0.5 && t.Bounds.Y <= 54, $"six tags: the title at ({t.Bounds.X:0},{t.Bounds.Y:0})");

                // hidden tags take no room
                t = Fill(Long, Tag(110, false), Tag(110, false), Tag(40));
                Check(!row.TitleOnOwnLine && Math.Abs(t.Bounds.X - 40) < 0.5, $"hidden tags: the title at {t.Bounds.X:0}");

                // with no limit to the width (a row laid sideways) everything stays on one line
                stack.Children.Remove(row);
                var sideways = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { row } };
                window.Content = sideways;
                t = Fill(Long, Tag(110), Tag(110), Tag(110));
                Check(!row.TitleOnOwnLine && Math.Abs(t.Bounds.X - 330) < 0.5 && Math.Abs(t.Bounds.Width - row.TitleWholeWidth) < 0.5,
                    $"no limit: own line {row.TitleOnOwnLine}, the title at {t.Bounds.X:0}, {t.Bounds.Width:0} of {row.TitleWholeWidth:0} px");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
        foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            Test($"mail_marks_tags_never_squeeze_the_title_{language}_{width}x{height}", (_, _) => WithMailFiles(language, (source, shell, w, _) =>
            {
                // 01 from a listed sender: 重要发件人, 考试 and the sender's mark side by side, the widest tags a card has
                source.AddImportantSender("@example.edu");
                ReadDemoMail(shell);
                var found = new List<string>();
                void Look(string where, Func<Visual> within)
                {
                    Pump();
                    var place = within();
                    found.AddRange(SqueezedTitles(place).Select(f => $"{where}: {f}"));
                    if (!place.GetVisualDescendants().OfType<Views.ChipsThenTitle>().Any(r => r.IsEffectivelyVisible && FlagChips(r).Count > 0))
                        found.Add($"{where}: no row with the sender's mark was shown");
                }

                shell.Navigate(NavPage.Today);
                Look("today", () => w);
                shell.AssistantOpen = true;
                Look("today with the assistant open", () => w);
                shell.AssistantOpen = false;
                shell.Navigate(NavPage.Inbox);
                Look("to confirm", () => w);
                var exam = MailEntry(shell, "ABC101");
                exam.Command!.Execute(exam.Head);
                Look("the dialog", () => w.GetVisualDescendants().OfType<ContentControl>().First(c => c.Name == "DialogEntry"));
                shell.CloseTopmost();
                shell.OpenMailReportCommand.Execute(null);
                Look("the report", () => w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "MailReportList"));
                shell.MailReport.BySenderTabCommand.Execute(null);
                Pump();
                foreach (var group in shell.MailReport.Groups) group.Expanded = true;
                Look("by sender", () => w.GetVisualDescendants().OfType<Views.MailBySenderView>().First());
                foreach (var f in found) Console.WriteLine("      " + f);
                Check(found.Count == 0, $"{found.Count} problem(s) listed above");
            }, width, height));
    }
}
