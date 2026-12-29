using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 08 (8.2, the polish part): page margins, disabled buttons, the accent, mailbox cards, today rows, notices, Escape.</summary>
internal static partial class Program
{
    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255d;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        var (l1, l2) = (Luminance(a), Luminance(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    /// <summary>The colour a pixel behind a control shows: the first solid background up the tree.</summary>
    private static Color BackdropOf(Visual control)
    {
        for (var v = control.GetVisualParent(); v is not null; v = v.GetVisualParent())
        {
            var brush = v switch
            {
                Border b => b.Background,
                Panel p => p.Background,
                ContentPresenter cp => cp.Background,
                Avalonia.Controls.Primitives.TemplatedControl t => t.Background,
                _ => null,
            };
            if (brush is ISolidColorBrush { Color.A: 255 } solid) return solid.Color;
        }

        return Colors.White;
    }

    private static void PolishTests()
    {
        Test("pages_use_the_room_of_the_ask_pill_when_the_assistant_opens", (vm, w) =>
        {
            foreach (var page in new[] { NavPage.Calendar, NavPage.Tasks, NavPage.Study, NavPage.Inbox, NavPage.Sandbox })
            {
                vm.Navigate(page);
                foreach (var open in new[] { false, true })
                {
                    vm.AssistantOpen = open;
                    Pump();
                    var bottoms = w.GetVisualDescendants().OfType<Control>()
                        .Where(c => c.IsEffectivelyVisible && c.Margin is { Left: 40, Top: 28, Right: 40 } && c.GetVisualParent()?.Name == "PageArea")
                        .Select(c => c.Margin.Bottom).Distinct().ToList();
                    Check(bottoms.Count == 1 && bottoms[0] == (open ? 24 : 84), $"{page} open={open}: bottom margins {string.Join(",", bottoms)}");
                }
            }
        });

        Test("every_disabled_button_is_readable", (vm, w) =>
        {
            var checkedCount = 0;
            void Look(string state)
            {
                Pump();
                foreach (var button in w.GetVisualDescendants().OfType<Button>().Where(b => !b.IsEnabled && b.IsEffectivelyVisible))
                {
                    var presenter = button.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault(p => p.Name == "PART_ContentPresenter");
                    if (presenter is null) continue;
                    var ink = (presenter.Foreground as ISolidColorBrush)?.Color ?? (button.Foreground as ISolidColorBrush)?.Color ?? Colors.Black;
                    var back = presenter.Background is ISolidColorBrush { Color.A: 255 } bg ? bg.Color : BackdropOf(button);
                    var iconOnly = button.Content is not string && button.GetVisualDescendants().OfType<TextBlock>().All(t => t.Classes.Contains("glyph"));
                    var need = iconOnly ? 3.0 : 4.5;
                    var ratio = Contrast(ink, back);
                    Check(ratio >= need, $"{state}: '{button.Name ?? button.Content?.ToString()}' ({string.Join(".", button.Classes)}) contrast {ratio:0.00}");
                    checkedCount++;
                }
            }

            Look("today");
            vm.OpenSettingsSection("Section.Model");
            Look("model settings");
            vm.OpenSettingsSection("Section.Portal");
            Look("portal settings");
            vm.OpenSettingsSection("Section.EmailRetrieval");
            Look("mail settings");
            vm.CloseOverlays();
            vm.Navigate(NavPage.Inbox);
            Look("to confirm");
            Check(checkedCount > 0, "no disabled button was found to check");
        });

        Test("accent_controls_use_the_theme_colour", (_, w) =>
        {
            var found = w.TryFindResource("SystemAccentColor", ThemeVariant.Light, out var value);
            Check(found && value is Color c && c == Color.Parse("#FF4C5FD5"), $"SystemAccentColor is {value}");
        });

        Test("mailbox_cards_say_what_is_read", (_, _) =>
        {
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                var mail = new EmailRetrievalViewModel();
                mail.SetThunderbirdStatus("found", true, true);
                mail.SetMailFolders(
                [
                    new MailFolderInfo("a", "INBOX", "one@made-up.example", "outlook.office365.com", 282.3, true, "2026-12-04"),
                    new MailFolderInfo("b", "INBOX", "two@made-up.example", "imap.gmail.com", 76.6, false),
                    new MailFolderInfo("c", "INBOX", "three@made-up.example", "imap.163.com", 0.4, true),
                    new MailFolderInfo("c", "Sent", "three@made-up.example", "imap.163.com", 3, false),
                    new MailFolderInfo("c", "Drafts", "three@made-up.example", "imap.163.com", 1.5, false),
                ]);
                mail.BuildMailboxes();
                var one = mail.Mailboxes.First(m => m.Mailbox.StartsWith("one"));
                var two = mail.Mailboxes.First(m => m.Mailbox.StartsWith("two"));
                var three = mail.Mailboxes.First(m => m.Mailbox.StartsWith("three"));
                Check(one.SummaryLine == "INBOX · 282.3 MB · outlook.office365.com · " + string.Format(Localizer.Get("Settings.Email.Changed"), "2026-12-04"), $"one: {one.SummaryLine}");
                Check(two.SummaryLine == Localizer.Get("Settings.Email.NotRead") + " · INBOX · 76.6 MB · imap.gmail.com", $"two: {two.SummaryLine}");
                Check(three.SummaryLine == string.Format(Localizer.Get("Settings.Email.Line.Some"), 1, 3, "imap.163.com"), $"three: {three.SummaryLine}");
                // the tick means "at least one folder is read" (G6)
                Check(one.Enabled && !two.Enabled && three.Enabled, "a mailbox reading some of its folders is not ticked");
                Check(!one.ShowFolders && three.ShowFolders && three.Folders[0].SizeText == Localizer.Get("Settings.Email.UnderOneMb"), "folder rows or the small size are wrong");
                Check(mail.StatusLine == string.Format(Localizer.Get("Settings.Email.Totals"), 3, 5, "282.3 MB"), $"status: {mail.StatusLine}");
                Check(!mail.StatusLine.Contains("folder(s)") && mail.Mailboxes.All(m => !m.SummaryLine.Contains("folder(s)")), "folder(s) is still shown");

                // clearing the tick asks for none of its folders; ticking asks for all
                var asked = new List<(string, bool)>();
                mail.MailboxToggleRequested += (box, on) => asked.Add((box, on));
                three.Enabled = false;
                two.Enabled = true;
                Check(asked.SequenceEqual([("three@made-up.example", false), ("two@made-up.example", true)]), "the mailbox tick did not ask for all or none");

                // a folder tick changes the line at once, worked out from the folders
                three.Folders[1].Enabled = true;
                Check(three.SummaryLine == string.Format(Localizer.Get("Settings.Email.Line.Some"), 2, 3, "imap.163.com"), $"after a folder tick: {three.SummaryLine}");

                mail.SetThunderbirdStatus("found", true, false);
                Check(mail.StatusLine == Localizer.Get("Settings.Email.Off") && !mail.ShowMailboxList, "off still lists mailboxes");
            }
        });

        Test("today_rows_keep_title_and_time_whole_with_the_assistant_open", (vm, w) =>
        {
            vm.AssistantOpen = true;
            Pump();
            // 12-10 ruling: a card too narrow for the buttons beside the facts uses the stacked row instead
            var titles = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name is "NarrowTitle" or "StackedTitle" && t.IsEffectivelyVisible).ToList();
            Check(titles.Count > 0, "no narrow pending row is shown with the assistant open");
            Check(titles.All(t => t.Bounds.Width >= 200 || t.DesiredSize.Width < 200), $"a title has only {titles.Min(t => t.Bounds.Width):0} px");
            var facts = w.GetVisualDescendants().OfType<ContentControl>().Where(c => c.Name is "NarrowTimePlace" or "StackedTimePlace" && c.IsEffectivelyVisible)
                .SelectMany(c => c.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("fact") && t.IsEffectivelyVisible)).ToList();
            foreach (var fact in facts)
            {
                var whole = fact.TextLayout.Width;
                Check(whole <= fact.Bounds.Width + 0.5, $"'{fact.Text}' is cut: needs {whole:0.0}, has {fact.Bounds.Width:0.0}");
            }

            var revise = w.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RowReviseIcon" && b.IsEffectivelyVisible).ToList();
            Check(revise.All(b => Avalonia.Automation.AutomationProperties.GetName(b) == Localizer.Get("Dialog.Revise") && b.Bounds.Width >= 36),
                "the pencil button has no reader name or is too small");
            vm.AssistantOpen = false;
            Pump();
            Check(!w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name is "NarrowTitle" or "StackedTitle" && t.IsEffectivelyVisible), "the narrow row shows with the assistant closed");
        });

        Test("a_notice_shows_on_every_page_and_only_once", (vm, w) =>
        {
            Button Bar() => w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "NoticeBar");
            foreach (var page in new[] { NavPage.Today, NavPage.Calendar, NavPage.Tasks, NavPage.Study, NavPage.Sandbox })
            {
                vm.Navigate(page);
                vm.AssistantOpen = false;
                vm.Notify("made-up notice");
                Pump();
                Check(Bar().IsEffectivelyVisible, $"{page}: the notice bar is not shown");
                vm.AssistantOpen = true;
                Pump();
                Check(!Bar().IsEffectivelyVisible, $"{page}: the bar shows while the assistant panel shows the notice");
            }

            vm.AssistantOpen = false;
            vm.Navigate(NavPage.Inbox);
            vm.Notify("made-up notice");
            Pump();
            Check(!Bar().IsEffectivelyVisible, "the bar shows on To confirm, which has its own line");
            vm.OpenSettingsSection("Section.Model");
            Pump();
            Check(Bar().IsEffectivelyVisible, "the bar is not shown over Settings");
            Bar().Command!.Execute(null);
            Pump();
            Check(!vm.HasToast && !Bar().IsEffectivelyVisible, "a click did not close the notice");
            Check(ShellViewModel.NoticeDuration("short") == TimeSpan.FromSeconds(6)
                  && ShellViewModel.NoticeDuration(new string('x', 49)) == TimeSpan.FromSeconds(8)
                  && ShellViewModel.NoticeDuration(new string('x', 500)) == TimeSpan.FromSeconds(12), "the notice duration does not follow its length");
        });

        Test("escape_closes_the_topmost_layer", (vm, _) =>
        {
            vm.ToggleLanguageMenuCommand.Execute(null);
            vm.ToggleHelpCommand.Execute(null);
            vm.Reader.OpenPreview("demo-lecture.pdf");
            vm.Dialog.Open(DialogKind.Info, "made-up", "made-up", [new DialogButton("OK", new Mvvm.RelayCommand(() => { }))]);
            Pump();
            vm.CloseTopmost();
            Check(!vm.IsLanguageMenuOpen && vm.Dialog.IsOpen, "the language menu did not close first");
            vm.CloseTopmost();
            Check(!vm.Dialog.IsOpen && vm.HelpOpen, "the dialog did not close next");
            vm.CloseTopmost();
            Check(!vm.HelpOpen && vm.Reader.IsOpen, "the help panel did not close next");
            vm.CloseTopmost();
            Check(!vm.Reader.IsOpen, "the reader did not close last");
        });

        Test("the_real_window_routes_escape_and_shows_no_path_in_its_title", (_, _) =>
        {
            var code = File.ReadAllText(FindSourceFile("samples/CogniCustos.Sample/SampleWindow.axaml.cs"));
            var xaml = File.ReadAllText(FindSourceFile("samples/CogniCustos.Sample/SampleWindow.axaml"));
            Check(code.Contains("CloseTopmost") && !code.Contains("DataRoot}"), "the real window does not route Escape or still puts the folder in its title");
            Check(xaml.Contains("Icon=") && !xaml.Contains("Sample\""), "the real window has no icon or still says Sample");
        });
    }
}

/// <summary>Design 08 (8.2, P2 polish U9-U12, U14) and design 06 F8.</summary>
internal static partial class Program
{
    private static void PolishP2Tests()
    {
        Test("polish_p2_full_text_on_hover_named_mics_day_count_and_a_growing_dialog_box", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            var cut = w.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible && t.TextTrimming == TextTrimming.CharacterEllipsis && t.FindAncestorOfType<ItemsControl>()?.Name is "StudyDocList" or "StudyHotList")
                .ToList();
            Check(cut.Count > 0 && cut.All(t => ToolTip.GetTip(t) is string tip && tip == t.Text), "a cut study line has no full text on hover");
            vm.Navigate(NavPage.Today);
            vm.AssistantOpen = true;
            Pump();
            var mics = w.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Command == vm.MicCommand).ToList();
            Check(mics.Count >= 1 && mics.All(b => !string.IsNullOrWhiteSpace(Avalonia.Automation.AutomationProperties.GetName(b))), "a microphone button has no name");
            var box = w.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.Name == "DialogComposerBox");
            Check(box is { AcceptsReturn: true, TextWrapping: TextWrapping.Wrap }, "the dialog's message box does not grow");
            var source = File.ReadAllText(FindSourceFile("src/CogniCustos.Ui/Styles/Controls.axaml"));
            Check(System.Text.RegularExpressions.Regex.IsMatch(source, @"TextBlock\.dayCount"">\s*<Setter Property=""FontSize"" Value=""12"""), "the day count is not 12 px");
            Check(!ReadLanguageFile("zh")["Settings.Model.LocalModelNote"].Contains("Check"), "the Chinese note still names the English button");
            var picker = File.ReadAllText(FindSourceFile("src/CogniCustos.Ui/Views/DocumentPicker.cs"));
            Check(picker.Contains("PickMaterialsAsync") && picker.Contains("AllowMultiple = true"), "materials are still chosen one at a time");
            // design 07, F10: paste and drop are wired on both ask boxes and both drop targets (a headless run cannot fake a clipboard picture)
            var view = File.ReadAllText(FindSourceFile("src/CogniCustos.Ui/Views/ShellView.axaml.cs"));
            Check(view.Contains("PastingFromClipboardEvent") && view.Contains("TryGetBitmapAsync") && view.Contains("DragDrop.DropEvent")
                  && view.Contains("AskPill") && view.Contains("box.Paste()"), "paste or drop of a picture is not wired");
            // design 48, 4-9, R3: only the picture itself from the clipboard counts as a screenshot just taken; a file, chosen, dropped or copied, does not
            Check(System.Text.RegularExpressions.Regex.Matches(view, @"pasted: true").Count == 1
                  && System.Text.RegularExpressions.Regex.IsMatch(view, @"using \(bitmap\) vm\.AttachImage\(ImagePicker\.FromBitmap\([^;]*pasted: true\)\);"), "a pasted picture is not sent as pasted");
        });
    }
}
