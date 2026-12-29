using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 55, R17 (「认日程」): in a taken file's 「…」 menu, and beside a card's line about several dated items (M16); the chat
/// gets the student's line and the program's list, a picture is shown and read first. Made-up files only.
/// </summary>
internal static partial class Program
{
    private static MenuItem FindDatesItem(Visual w, MailFileRowViewModel row)
    {
        var more = w.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MailFileMore" && ReferenceEquals(b.DataContext, row));
        var menu = (MenuFlyout)more.Flyout!;
        menu.ShowAt(more);
        Pump();
        var item = menu.Items.OfType<MenuItem>().Single(i => i.Name == "MailFileFindDates");
        return item;
    }

    private static void HideMenus(Visual w)
    {
        foreach (var more in w.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "MailFileMore"))
            more.Flyout?.Hide();
        Pump();
    }

    private static void MailFindDatesTests()
    {
        // the coordinator's list 1113, 4 (Fable): a cancel notice has one button, 「知道了」; it goes, and nothing is written
        foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_card_called_off_has_only_got_it_and_writes_nothing_{language}", (_, _) => WithMailFiles(language, (source, shell, w, _) =>
            {
                var got = language == Localizer.Chinese ? "知道了" : "Got it";
                source.ExamDateFrom = new MailDateFromInfo(MailDateFromKind.InviteCancelled, "invite.ics");
                shell.RefreshText();
                shell.Navigate(NavPage.Inbox);
                Pump();
                var entry = shell.Inbox.Single(e => e.IsNotice);
                string Buttons() => string.Join(" | ", w.GetVisualDescendants().OfType<Button>()
                    .Where(b => ReferenceEquals(b.DataContext, entry) && b.IsEffectivelyVisible && b.Classes.Contains("mini")).Select(b => b.Content as string));
                var inbox = Buttons();
                shell.AssistantOpen = true;
                Pump();
                var narrow = Buttons();
                shell.AssistantOpen = false;
                shell.Navigate(NavPage.Today);
                Pump();
                var today = Buttons();
                Check(inbox == got && narrow == got && today == got, $"buttons: inbox '{inbox}', beside the assistant '{narrow}', today '{today}'");

                shell.Navigate(NavPage.Inbox);
                Pump();
                OpenMailDetails(shell);
                var dialog = string.Join(" | ", shell.Dialog.Buttons.Select(b => b.Text));
                Check(dialog.StartsWith(got, StringComparison.Ordinal) && !dialog.Contains(Localizer.Get("Dialog.Ignore"), StringComparison.Ordinal)
                      && !dialog.Contains(Localizer.Get("Dialog.Confirm"), StringComparison.Ordinal), $"the dialog offers '{dialog}'");
                shell.Dialog.CancelCommand.Execute(null);
                Pump();
                int Entries() => source.CalendarEntries(DateTime.Today.AddYears(-1), DateTime.Today.AddYears(1)).Count;
                var before = Entries();
                shell.ConfirmIncomingCommand.Execute(entry);
                Pump();
                Check(!shell.Dialog.IsOpen && shell.Inbox.All(e => !e.IsNotice) && Entries() == before, $"after '{got}': asked {shell.Dialog.IsOpen}, still there {shell.Inbox.Any(e => e.IsNotice)}, entries {before} -> {Entries()}");
            }));

        foreach (var language in new[] { Localizer.Chinese, Localizer.English })
        {
            var zh = language == Localizer.Chinese;
            Test($"mail_file_find_dates_in_the_menu_sends_the_file_to_the_chat_{language}", (_, _) => WithMailFiles(language, (source, shell, w, folder) =>
            {
                source.MailFiles[ExamKey] =
                [
                    FileRow(1, "ABC101_seat_plan.pdf", MailFileRowKind.Pdf, 9_000, MailFileRowState.Taken, path: Real(folder, "ABC101_seat_plan.pdf")),
                    FileRow(2, "notes.docx", MailFileRowKind.Word, 9_000, MailFileRowState.Taken, path: Real(folder, "notes.docx", "PK"u8.ToArray())),
                    FileRow(3, "slides.pptx", MailFileRowKind.Slides, 9_000, MailFileRowState.Taken, path: Real(folder, "slides.pptx", "PK"u8.ToArray())),
                    FileRow(4, "old.doc", MailFileRowKind.Word, 9_000, MailFileRowState.Taken, path: Real(folder, "old.doc", [0xD0, 0xCF])),
                    FileRow(5, "invite.ics", MailFileRowKind.Calendar, 900, MailFileRowState.Taken, path: Real(folder, "invite.ics", "BEGIN:VCALENDAR"u8.ToArray())),
                    FileRow(6, "plan.txt", MailFileRowKind.Text, 900, MailFileRowState.Listed),
                    FileRow(7, "forwarded.eml", MailFileRowKind.Mail, 900, MailFileRowState.Taken, path: Real(folder, "forwarded.eml", "From: x"u8.ToArray())),
                    FileRow(8, "poster.png", MailFileRowKind.Picture, 900, MailFileRowState.Taken, path: Real(folder, "poster.png", TinyPng)),
                    FileRow(9, "marks.xlsx", MailFileRowKind.Sheet, 900, MailFileRowState.Taken, path: Real(folder, "marks.xlsx", "PK"u8.ToArray())),
                ];
                OpenMailDetails(shell);
                var rows = shell.DialogFiles.Rows;
                var want = new Dictionary<string, bool>
                {
                    ["ABC101_seat_plan.pdf"] = true, ["notes.docx"] = true, ["slides.pptx"] = false, ["old.doc"] = false, ["invite.ics"] = true,
                    ["plan.txt"] = false, ["forwarded.eml"] = true, ["poster.png"] = true, ["marks.xlsx"] = false,
                };
                var wrong = rows.Where(r => r.CanFindDates != want[r.Name]).Select(r => $"{r.Name}={r.CanFindDates}").ToList();
                Check(wrong.Count == 0, "认日程 is offered on the wrong files: " + string.Join(", ", wrong));

                // the menu itself: the item between 收进知识库 and 在文件夹里看, in the language, shown only where it reads dates
                var pdf = rows.First(r => r.Name == "ABC101_seat_plan.pdf");
                var slides = FindDatesItem(w, rows.First(r => r.Name == "slides.pptx"));
                Check(!slides.IsVisible, "slides show 认日程");
                HideMenus(w);
                var item = FindDatesItem(w, pdf);
                Check(item.IsVisible && item.Header as string == (zh ? "认日程" : "Find dates"), $"the menu item reads '{item.Header}', shown {item.IsVisible}");
                var menu = (MenuFlyout)w.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MailFileMore" && ReferenceEquals(b.DataContext, pdf)).Flyout!;
                var names = menu.Items.OfType<MenuItem>().Select(i => i.Name).ToList();
                Check(names.IndexOf("MailFileAddToKnowledge") + 1 == names.IndexOf("MailFileFindDates")
                      && names.IndexOf("MailFileFindDates") + 1 == names.IndexOf("MailFileShowInFolder"), "the item is not between 收进知识库 and 在文件夹里看: " + string.Join(", ", names));

                // pressed while the menu is open (its command comes from the row it was opened on): the dialog closes, the chat
                // opens with the student's line and the program's list with its buttons
                Check(item.Command is not null, "the open menu's item has no command");
                item.Command!.Execute(item.CommandParameter);
                HideMenus(w);
                Pump();
                var said = zh ? "把「ABC101_seat_plan.pdf」里的安排加进日历" : "Add the dated items in \"ABC101_seat_plan.pdf\" to my calendar";
                Check(!shell.Dialog.IsOpen && shell.AssistantOpen, $"the dialog open {shell.Dialog.IsOpen}, the chat open {shell.AssistantOpen}");
                Check(source.FindDatesCalls is [{ Ids: [1L], Picture: false } call] && call.Said == said && call.Language == (zh ? "zh" : "en"),
                    "the press did not send the file: " + string.Join(" | ", source.FindDatesCalls.Select(c => $"{string.Join(",", c.Ids)} '{c.Said}' {c.Language}")));
                var asked = shell.Chat.LastOrDefault(m => m.Role == ChatRole.User);
                var answer = shell.Chat.Last();
                Check(asked?.Text == said, $"the student's line reads '{asked?.Text}'");
                Check(!answer.IsPending && answer.Role == ChatRole.Assistant && answer.Text.StartsWith(zh ? "认出 2 条安排" : "2 items found", StringComparison.Ordinal)
                      && answer.Choices.Count == 3 && answer.Choices[2].Label == (zh ? "都加（2）" : "Add all (2)"),
                    $"the answer reads '{answer.Text}' with {answer.Choices.Count} buttons");

                // window pass 12-17: a long choice wraps inside its button; none is cut at the bubble's edge
                var choices = w.GetVisualDescendants().OfType<ItemsControl>().LastOrDefault(i => i.Name == "AnswerChoices" && ReferenceEquals(i.DataContext, answer));
                var pressable = choices?.GetVisualDescendants().OfType<Button>().ToList() ?? [];
                // cut: the label needs more room than it was given (a button is laid out at the width it gets), or the button runs
                // past the answer's bubble (MaxWidth 300)
                var bubble = choices?.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.MaxWidth <= 300);
                var cut = pressable.Where(b => bubble is null
                        || b.TranslatePoint(new Avalonia.Point(b.Bounds.Width, 0), bubble)!.Value.X > bubble.Bounds.Width + 0.5
                        || b.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault() is not { } label
                        || label.TextLayout.Width > label.Bounds.Width + 0.5)
                    .Select(b => b.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text).ToList();
                Check(pressable.Count == 3 && cut.Count == 0 && pressable[0].Bounds.Height > pressable[2].Bounds.Height + 6,
                    $"choices shown: {pressable.Count}, cut at the edge: {string.Join(" | ", cut)}; the long one {pressable.FirstOrDefault()?.Bounds.Height:0} high");
            }));

            Test($"mail_file_find_dates_on_a_picture_shows_it_and_its_words_{language}", (_, _) => WithMailFiles(language, (source, shell, w, folder) =>
            {
                source.MailFiles[ExamKey] =
                [
                    FileRow(1, "poster.png", MailFileRowKind.Picture, 900, MailFileRowState.Taken, path: Real(folder, "poster.png", TinyPng)),
                    FileRow(2, "broken.png", MailFileRowKind.Picture, 900, MailFileRowState.Taken, path: Real(folder, "broken.png", "not a picture"u8.ToArray())),
                    FileRow(3, "logo.png", MailFileRowKind.Picture, 900, MailFileRowState.Taken, path: Real(folder, "logo.png", TinyPng), inText: true),
                ];
                OpenMailDetails(shell);
                var rows = shell.DialogFiles.Rows;
                Check(rows.All(r => r.CanFindDates), "a picture, or one in the mail's text, has no 认日程");
                var chatBefore = shell.Chat.Count;
                rows.First(r => r.Name == "broken.png").FindDatesCommand.Execute(null);
                Pump();
                Check(shell.Toast == Localizer.Get("Composer.Image.NotImage") && shell.Chat.Count == chatBefore && source.FindDatesCalls.Count == 0,
                    $"a file that is not a picture: toast '{shell.Toast}', chat {shell.Chat.Count - chatBefore} new, calls {source.FindDatesCalls.Count}");

                OpenMailDetails(shell);
                shell.DialogFiles.Rows.First(r => r.Name == "poster.png").FindDatesCommand.Execute(null);
                Pump();
                var asked = shell.Chat.LastOrDefault(m => m.Role == ChatRole.User);
                var answer = shell.Chat.Last();
                Check(asked is { HasPicture: true, CanViewPicture: true } && asked.Text == (zh ? "把「poster.png」里的安排加进日历" : "Add the dated items in \"poster.png\" to my calendar"),
                    $"the picture is not shown with the line: '{asked?.Text}', picture {asked?.HasPicture}");
                Check(asked!.PictureText == "Quiz 2: 2026-12-22 10:00", $"what was read is not under the picture: '{asked.PictureText}'");
                Check(source.FindDatesCalls is [{ Ids: [1L], Picture: true }] && !answer.IsPending && !answer.CanCancelImage && !shell.IsReadingImage
                      && answer.Text.StartsWith(zh ? "认出 2 条安排" : "2 items found", StringComparison.Ordinal),
                    $"the answer reads '{answer.Text}', pending {answer.IsPending}, reading {shell.IsReadingImage}");
            }));

            Test($"mail_card_find_dates_beside_the_several_items_line_{language}", (_, _) => WithMailFiles(language, (source, shell, w, folder) =>
            {
                source.MailFiles[ExamKey] =
                [
                    FileRow(1, "ABC101_seat_plan.pdf", MailFileRowKind.Pdf, 9_000, MailFileRowState.Taken, path: Real(folder, "ABC101_seat_plan.pdf")),
                    FileRow(2, "plan.pdf", MailFileRowKind.Pdf, 9_000, MailFileRowState.Taken, path: Real(folder, "plan.pdf")),
                    FileRow(3, "dates.txt", MailFileRowKind.Text, 900, MailFileRowState.Taken, path: Real(folder, "dates.txt", "Quiz"u8.ToArray())),
                    FileRow(4, "image001.png", MailFileRowKind.Picture, 900, MailFileRowState.Taken, path: Real(folder, "image001.png", TinyPng), inText: true),
                    FileRow(5, "later.pdf", MailFileRowKind.Pdf, 9_000, MailFileRowState.Listed),
                    FileRow(6, "invite.ics", MailFileRowKind.Calendar, 900, MailFileRowState.Taken, path: Real(folder, "invite.ics", "BEGIN:VCALENDAR"u8.ToArray())),
                ];
                source.ExamDateFrom = new MailDateFromInfo(MailDateFromKind.FileMany, "plan.pdf", 14, Files: 3);
                shell.RefreshText();
                shell.Navigate(NavPage.Inbox);
                Pump();
                var button = Shown<Button>(w, "InboxMailFindDates").SingleOrDefault();
                var line = Shown<TextBlock>(w, "InboxMailCaution").FirstOrDefault();
                Check(button is not null && button.Content as string == (zh ? "认日程" : "Find dates") && button.Bounds.Height >= 32,
                    $"the card has no 认日程 beside its line: {button?.Content}, {button?.Bounds.Height}");
                Check(line is not null && line.Text == (zh ? "3 个附件里有 14 条带日期的安排。" : "Dated items in 3 attachments: 14.")
                      && line.TranslatePoint(new Avalonia.Point(line.Bounds.Width, 0), w)!.Value.X <= button!.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value.X + 0.5,
                    $"the line '{line?.Text}' runs under the button");
                // window pass 12-17: the button follows the line's end on the same row, not at the card's far right
                var gap = button!.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value.X - line!.TranslatePoint(new Avalonia.Point(line.Bounds.Width, 0), w)!.Value.X;
                var middle = button.TranslatePoint(new Avalonia.Point(0, button.Bounds.Height / 2), w)!.Value.Y - line.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value.Y;
                Check(gap <= 16 && middle >= 0 && middle <= line.Bounds.Height, $"认日程 is {gap:0} after the line's end, its middle at {middle:0} of {line.Bounds.Height:0}");
                button!.Command!.Execute(button.CommandParameter);
                Pump();
                Check(source.FindDatesCalls is [{ Picture: false } call] && call.Ids.SequenceEqual([1L, 2L, 3L])
                      && call.Said == (zh ? "把这封邮件附件里的安排加进日历" : "Add the dated items in this mail's attachments to my calendar"),
                    "the card's press sent: " + string.Join(" | ", source.FindDatesCalls.Select(c => $"{string.Join(",", c.Ids)} '{c.Said}'")));
                Check(shell.AssistantOpen && shell.Chat.Last().Choices.Count == 3, "the chat did not open with the list");

                // an invitation's several events: only the invitation goes
                source.ExamDateFrom = new MailDateFromInfo(MailDateFromKind.InviteMany, "invite.ics", 3);
                shell.RefreshText();
                Pump();
                Shown<Button>(w, "InboxMailFindDates").Single().Command!.Execute(Shown<Button>(w, "InboxMailFindDates").Single().CommandParameter);
                Pump();
                Check(source.FindDatesCalls.Count == 2 && source.FindDatesCalls[1].Ids.SequenceEqual([6L])
                      && source.FindDatesCalls[1].Said == (zh ? "把「invite.ics」里的安排加进日历" : "Add the dated items in \"invite.ics\" to my calendar"),
                    "the invitation's press sent: " + string.Join(",", source.FindDatesCalls.Last().Ids));

                // in the dialog too
                OpenMailDetails(shell);
                Check(Shown<Button>(w, "DialogMailFindDates").SingleOrDefault() is { } inDialog && inDialog.Content as string == (zh ? "认日程" : "Find dates"),
                    "the dialog's line has no 认日程");
                Shown<Button>(w, "DialogMailFindDates").Single().Command!.Execute(Shown<Button>(w, "DialogMailFindDates").Single().CommandParameter);
                Pump();
                Check(!shell.Dialog.IsOpen && source.FindDatesCalls.Count == 3, "the dialog's press did not close it and send");

                // the files are no longer here: said, nothing sent
                foreach (var k in new[] { 0, 1, 2, 5 }) source.MailFiles[ExamKey][k] = source.MailFiles[ExamKey][k] with { State = MailFileRowState.Listed };
                source.ExamDateFrom = new MailDateFromInfo(MailDateFromKind.FileMany, "plan.pdf", 14, Files: 3);
                shell.RefreshText();
                Pump();
                Shown<Button>(w, "InboxMailFindDates").Single().Command!.Execute(Shown<Button>(w, "InboxMailFindDates").Single().CommandParameter);
                Pump();
                Check(source.FindDatesCalls.Count == 3 && shell.Toast == Localizer.Get("MailFiles.FindDates.NoFiles"), $"no files: toast '{shell.Toast}'");

                // one date filled from a file, a date the student changed, a card without files' dates: no button
                var mail = shell.Inbox.First(e => e.IsMail).Mail!;
                InboxEntry Entry(MailDateFromInfo? given, bool edited = false) => new([new CardItem("t") { Mail = mail with { DateFrom = given, Edited = edited } }]);
                Check(!Entry(new(MailDateFromKind.File, "brief.pdf", Page: 2)).CanFindDates && !Entry(new(MailDateFromKind.FileMany, "plan.pdf", 14), true).CanFindDates
                      && !Entry(null).CanFindDates && Entry(new(MailDateFromKind.InviteMany, "invite.ics", 2)).CanFindDates,
                    "认日程 shows beside the wrong lines");

                // window pass 12-17: a card from a mail's file, changed by the student, says it came from an attachment
                var fromFile = new CardOrigin("2027-01-12 10:00", "written", DateTime.Today, DateTime.Today, "10:00", false, false, false, false, true)
                    { Kind = "text", FileName = "invite.ics" };
                Check(ImageCautions.Of(fromFile).SequenceEqual([Localizer.Get("Inbox.Caution.Edited.File")])
                      && ImageCautions.Of(fromFile with { FileName = "" }).SequenceEqual([Localizer.Get("Inbox.Caution.Edited.Text")]),
                    "an edited card from a file says: " + string.Join(" / ", ImageCautions.Of(fromFile)));
            }));
        }
    }
}
