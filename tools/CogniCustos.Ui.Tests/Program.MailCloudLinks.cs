using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 55, step 7 (R26): a mail's cloud-drive links after its files, in the dialog of a pending mail, in the mail's text and
/// under a row of the report; a press asks in the row (line E's ruling ㊱ of 12-17), Enter answers 「先不开」, a trusted site
/// opens at once; never in the list of files from mail (ruling ㊲). The demo source only writes down what would have opened.
/// </summary>
internal static partial class Program
{
    private const string DemoDriveUrl = "https://1drv.ms/f/s!ABC101-past-papers-demo";

    private static MailCloudLinkInfo CloudRow(string url, string host, string drive, string? name) => new(url, host, drive, name, LinkView.First);

    private static void MailCloudLinkTests()
    {
        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_cloud_links_follow_the_files_in_the_dialog_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, _) =>
            {
                OpenMailDetails(shell);
                var part = Fold(w, "DialogMailFiles");
                Check(part.IsEffectivelyVisible && (string?)part.Header == string.Format(Localizer.Get("MailFiles.Heading.Both"), 1, 1), $"the head reads {part.Header}");
                var file = Shown<TextBlock>(w, "MailFileName").Single();
                var name = Shown<TextBlock>(w, "MailCloudLinkName").Single();
                var drive = Shown<TextBlock>(w, "MailCloudLinkDrive").Single();
                var state = Shown<TextBlock>(w, "MailCloudLinkState").Single();
                var open = Shown<Button>(w, "MailCloudLinkOpen").Single();
                Check(name.Text == "ABC101 past papers" && drive.Text == "OneDrive" && state.Text == Localizer.Get("MailFiles.Cloud.State"),
                    $"the row reads {name.Text} / {drive.Text} / {state.Text}");
                Check(open.Content as string == Localizer.Get("MailFiles.Cloud.Open") && open.Bounds.Height >= 32, "the button is not 打开链接, or under 32 high");
                Check(ToolTip.GetTip(name) as string == DemoDriveUrl && ToolTip.GetTip(open) as string == DemoDriveUrl, "the whole address is not in the tooltips");
                Check(TopOf(file, w) < TopOf(name, w) && TopOf(name, w) < TopOf(state, w), "the link is not after the file, or its line is not under it");
                Check(Inside(open, part, w) && Inside(state, part, w) && name.Bounds.Width >= 100, $"the row runs out of the part, or its name has {name.Bounds.Width:0} px");
                Check(!Shown<Border>(w, "MailCloudLinkAsk").Any() && source.OpenedLinks.Count == 0, "it asked or opened by itself");
                Check(part.Summary == "ABC101_seat_plan.pdf" + (lang == Localizer.Chinese ? "、" : ", ") + "ABC101 past papers", $"the folded line reads {part.Summary}");
            }));

        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_cloud_links_ask_in_the_row_enter_says_not_now_and_the_dialog_stays_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, _) =>
            {
                OpenMailDetails(shell);
                var entry = shell.Dialog.Entry;
                var row = shell.DialogFiles.Links.Single();
                Shown<Button>(w, "MailCloudLinkOpen").Single().Command!.Execute(null);
                Pump();
                var ask = Shown<Border>(w, "MailCloudLinkAsk").SingleOrDefault();
                Check(ask is not null && row.Asking && source.OpenedLinks.Count == 0, "the link opened without asking");
                Check(shell.Dialog.IsOpen && ReferenceEquals(shell.Dialog.Entry, entry), "asking closed the pending mail's dialog");
                Check(ask!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == string.Format(Localizer.Get("MailFiles.Cloud.Ask"), "1drv.ms")),
                    "the question does not name the site");
                var answers = ask.GetVisualDescendants().OfType<Button>().Where(b => b is not CheckBox).ToList(); // a CheckBox is a Button too
                var remember = ask.GetVisualDescendants().OfType<CheckBox>().Single();
                Check(answers.Select(b => b.Content as string).SequenceEqual([Localizer.Get("Link.Ask.Open"), Localizer.Get("MailFiles.NotNow")]) && answers[1].IsFocused,
                    $"the answers are {string.Join(" / ", answers.Select(b => b.Content))}, focus on 先不开 {answers.LastOrDefault()?.IsFocused}");
                Check(remember.Content as string == Localizer.Get("Link.Ask.Remember") && remember.IsChecked == false, "no unticked 'don't ask again for this site'");
                w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump();
                Check(!row.Asking && source.OpenedLinks.Count == 0 && !Shown<Border>(w, "MailCloudLinkAsk").Any(), "Enter opened the link or left the question");

                row.OpenCommand.Execute(null);
                Pump();
                Shown<Button>(w, "MailCloudLinkAskOpen").Single().Command!.Execute(null);
                Pump();
                Check(source.OpenedLinks.SequenceEqual([DemoDriveUrl]) && source.TrustedLinkHosts.Count == 0 && !row.Asking,
                    $"agreeing opened [{string.Join(", ", source.OpenedLinks)}], kept [{string.Join(", ", source.TrustedLinkHosts)}]");
                Check(shell.Dialog.IsOpen && ReferenceEquals(shell.Dialog.Entry, entry), "opening the link closed the dialog");
            }));

        Test("mail_cloud_links_a_trusted_site_opens_at_once_here_and_in_the_mails_text", (_, _) => WithMailFiles(Localizer.Chinese, (source, shell, w, _) =>
        {
            OpenMailDetails(shell);
            var row = shell.DialogFiles.Links.Single();
            row.OpenCommand.Execute(null);
            Pump();
            Shown<CheckBox>(w, "MailCloudLinkRemember").Single().IsChecked = true;
            Pump();
            Shown<Button>(w, "MailCloudLinkAskOpen").Single().Command!.Execute(null);
            Pump();
            Check(source.TrustedLinkHosts.SetEquals(["1drv.ms"]) && source.OpenedLinks.Count == 1, "the site was not kept, or the link not opened");
            row.OpenCommand.Execute(null);
            Pump();
            Check(!row.Asking && source.OpenedLinks.Count == 2 && !Shown<Border>(w, "MailCloudLinkAsk").Any(), "a trusted site still asked");
            // the question opens with the box unticked each time
            source.TrustedLinkHosts.Clear();
            shell.CloseTopmost();
            Pump();
            OpenMailDetails(shell);
            var again = shell.DialogFiles.Links.Single();
            again.OpenCommand.Execute(null);
            Pump();
            Check(again.Asking && Shown<CheckBox>(w, "MailCloudLinkRemember").Single().IsChecked == false, "the box was still ticked");
            again.CancelCommand.Execute(null);
            source.TrustedLinkHosts.Add("1drv.ms");
            shell.CloseTopmost();
            Pump();
            shell.OpenMailOriginalCommand.Execute(ExamKey);
            Pump();
            var viewerRow = shell.ViewerFiles.Links.Single();
            viewerRow.OpenCommand.Execute(null);
            Pump();
            Check(viewerRow.Link.Ask == LinkView.No && !viewerRow.Asking && source.OpenedLinks.Count == 3, "the mail's text asks for a trusted site");
        }));

        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"mail_cloud_links_show_above_the_mails_text_and_its_note_says_so_{lang}", (_, _) => WithMailFiles(lang, (source, shell, w, _) =>
            {
                shell.OpenMailOriginalCommand.Execute(ExamKey);
                Pump();
                var files = w.GetVisualDescendants().OfType<StackPanel>().First(p => p.Name == "MailViewerFiles");
                Check(files.IsEffectivelyVisible && shell.ViewerFiles.Heading == string.Format(Localizer.Get("MailFiles.Heading.Both"), 1, 1),
                    $"the files part reads {shell.ViewerFiles.Heading}");
                var name = files.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Name == "MailCloudLinkName" && t.IsEffectivelyVisible);
                Check(name?.Text == "ABC101 past papers", "the link is not above the mail's text");
                Check(shell.MailViewer.Notes.Contains(Localizer.Get("Mail.View.Note.Cloud")) && !shell.MailViewer.Notes.Contains(Localizer.Get("Mail.View.Note")),
                    "the note still says that no links came over");
                shell.CloseTopmost();
                Pump();
                shell.OpenMailOriginalCommand.Execute("mail:demo-02");
                Pump();
                Check(shell.MailViewer.Notes.Contains(Localizer.Get("Mail.View.Note")) && !shell.ViewerFiles.HasLinks, "a mail without links lost its note");
            }));

        Test("mail_cloud_links_alone_head_the_section_and_a_long_name_is_cut_not_the_button", (_, _) => WithMailFiles(Localizer.English, (source, shell, w, _) =>
        {
            source.MailFiles.Remove(ExamKey);
            const string share = "https://abc-my.sharepoint.com/:p:/g/personal/lecturer_abc_example/EfGh?e=y2";
            const string longName = "Week 5 slides with a name long enough that the row has to cut it short somewhere before its button";
            source.CloudLinks[ExamKey] =
            [
                CloudRow(share, "abc-my.sharepoint.com", "SharePoint", null),
                CloudRow("https://drive.google.com/file/d/1AbC-made-up/view", "drive.google.com", "Google Drive", longName),
            ];
            OpenMailDetails(shell);
            var part = Fold(w, "DialogMailFiles");
            Check(part.IsEffectivelyVisible && (string?)part.Header == string.Format(Localizer.Get("MailFiles.Cloud.Heading"), 2), $"the head reads {part.Header}");
            Check(!Shown<TextBlock>(w, "MailFileName").Any(), "a file row for a mail without files");
            var names = Shown<TextBlock>(w, "MailCloudLinkName").ToList();
            Check(names.Select(t => t.Text).SequenceEqual([LinkView.Short(share), longName]), $"the names read {string.Join(" / ", names.Select(t => t.Text))}");
            var buttons = Shown<Button>(w, "MailCloudLinkOpen").ToList();
            Check(buttons.Count == 2 && buttons.All(b => Inside(b, part, w) && b.Bounds.Width >= 40) && names.All(n => n.Bounds.Width >= 100),
                $"a button left the row or a name was squeezed: {string.Join(", ", names.Select(n => $"{n.Bounds.Width:0}"))} px");
            Check(part.Summary == LinkView.Short(share) + ", " + longName, $"the folded line reads {part.Summary}");
        }, width: 884, height: 510));

        Test("mail_cloud_links_report_rows_with_links_and_no_files_have_the_part", (_, _) => WithMailFiles(Localizer.Chinese, (source, shell, w, _) =>
        {
            source.CloudLinks["mail:demo-03"] = [CloudRow("https://drive.google.com/file/d/Guide-made-up/view", "drive.google.com", "Google Drive", "Registration guide")];
            source.CloudLinks["mail:demo-05"] = [CloudRow("https://www.dropbox.com/s/abc123/catalogue.pdf?dl=0", "www.dropbox.com", "Dropbox", "Catalogue")];
            ReadDemoMail(shell);
            shell.OpenMailReportCommand.Execute(null);
            Pump();
            var registration = shell.MailReport.Rows.Single(r => r.Item.Key == "mail:demo-03");
            Check(registration.HasFiles && registration.Files!.Heading == string.Format(Localizer.Get("MailFiles.Cloud.Heading"), 1)
                  && registration.Files.Summary == "Registration guide", $"the registration row's part reads {registration.Files?.Heading} / {registration.Files?.Summary}");
            Check(shell.MailReport.Rows.Where(r => r.Item.Key is "mail:demo-06").All(r => !r.HasFiles), "a row with neither has the part");
            Check(shell.MailReport.AdRows.All(r => !r.HasFiles), "the advert shows its link");
            var fold = w.GetVisualDescendants().OfType<Views.FoldSection>().Single(f => f.Name == "MailReportFiles" && f.IsEffectivelyVisible);
            Check((string?)fold.Header == registration.Files.Heading && !fold.IsExpanded, $"the part's head reads {fold.Header}, open {fold.IsExpanded}");
            Head(fold).IsChecked = true;
            Pump();
            var shown = fold.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => $"{t.Name}={t.Text}").ToList();
            Check(fold.IsExpanded && Shown<TextBlock>(fold, "MailCloudLinkName").Select(t => t.Text).SequenceEqual(["Registration guide"]),
                $"the opened part shows [{string.Join(" | ", shown)}]");
        }));

        Test("mail_cloud_links_are_not_in_the_list_of_files_from_mail", (_, _) => WithMailFiles(Localizer.Chinese, (source, shell, w, folder) =>
        {
            ListedFiles(source, folder);
            shell.Navigate(NavPage.Knowledge);
            Pump();
            Shown<Button>(w, "KnowledgeMailFiles").Single().Command!.Execute(null);
            Pump();
            Check(shell.MailFilesList.IsOpen && shell.MailFilesList.Files.Rows.Count > 0, "the list did not open");
            Check(!shell.MailFilesList.Files.HasLinks && !Shown<TextBlock>(w, "MailCloudLinkName").Any(), "the list shows cloud-drive links");
        }));
    }
}
