using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>12-24, what the walk through the packed program found on the pages: the keyboard under a covered page, words cut in half, a line that
/// stayed on another page, and controls a screen reader has no name for.</summary>
internal static partial class Program
{
    /// <summary>What the search box, opened from the magnifier, covers only in part: a strip of a button under it is what the student sees.</summary>
    private static List<string> HalfCovered(ShellWindow w)
    {
        var search = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "SearchBox");
        var frame = Rect(search, w);
        return w.GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button or TextBox or ToggleSwitch && c.IsEffectivelyVisible && c.FindAncestorOfType<TextBox>() is null
                && !c.GetVisualAncestors().OfType<Control>().Any(a => a.Name is "SearchLayer" or "AssistantPanel"))
            .Where(c => c.GetVisualAncestors().OfType<Control>().Any(a => a.Name == "PageArea"))
            .Where(c => Rect(c, w) is var r && r.Intersects(frame) && !frame.Contains(r))
            .Select(c => $"{c.GetType().Name} {c.Name} {Rect(c, w)} under {frame}").ToList();
    }

    private static readonly string[] Sections = ["Section.Appearance", "Section.ChatRetrieval", "Section.Database", "Section.EmailRetrieval", "Section.General", "Section.Hotkeys", "Section.KnowledgeBase", "Section.Model", "Section.Notifications", "Section.Offline", "Section.Portal", "Section.Privacy", "Section.Prompt", "Section.Reader", "Section.Sandbox", "Section.Software", "Section.Storage", "Section.StudentNetwork", "Section.WebsiteBrowsing"];

    private static void PagesWalkTests()
    {
        // 12-24: what no walk opens is read from the sources: a button that starts with a symbol is announced as that symbol, a box without a name as nothing
        Test("pages_no_button_or_box_in_the_sources_is_without_a_name", (_, _) =>
        {
            var bad = new List<string>();
            var folder = Path.GetDirectoryName(FindSourceFile("src/CogniCustos.Ui/Views/ShellView.axaml"))!;
            var files = Directory.GetFiles(folder, "*.axaml").Where(f => Path.GetFileName(f) != "CalendarWindow.axaml").ToList();   // the floating calendar is not used
            var seen = 0;
            foreach (var file in files)
                foreach (var e in System.Xml.Linq.XDocument.Load(file).Descendants())
                {
                    var kind = e.Name.LocalName;
                    if (kind is not ("Button" or "ToggleButton" or "RepeatButton" or "TextBox" or "ComboBox" or "CheckBox" or "RadioButton" or "ToggleSwitch" or "Slider" or "NumericUpDown" or "CalendarDatePicker" or "AutoCompleteBox")) continue;
                    seen++;
                    string? Of(string name) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;
                    if (Of("AutomationProperties.Name") is not null) continue;
                    if (kind == "TextBox" && (Of("PlaceholderText") ?? Of("Watermark")) is not null) continue;   // Controls.axaml gives it the grey words
                    if (kind is not ("TextBox" or "ComboBox" or "Slider" or "NumericUpDown" or "CalendarDatePicker" or "AutoCompleteBox"))
                    {
                        if (Of("Content") is not null) continue;
                        var first = e.Descendants().FirstOrDefault(d => d.Name.LocalName is "TextBlock" or "AccessText");
                        var text = first?.Attribute("Text")?.Value ?? "";
                        if (first is not null && !(first.Attribute("Classes")?.Value ?? "").Split(' ').Contains("glyph") && !text.Any(c => c is >= '\uE000' and <= '\uF8FF')) continue;
                    }

                    bad.Add($"{Path.GetFileName(file)}: {kind} {Of("Name")} {Of("Command") ?? Of("Text") ?? Of("Click")}");
                }

            Console.WriteLine($"      {seen} controls in {files.Count} files");
            Check(seen > 200, $"only {seen} controls were read");
            Check(bad.Count == 0, $"{bad.Count} without a name:" + Environment.NewLine + string.Join(Environment.NewLine, bad));
        });

        Test("pages_the_calendars_pencil_and_bin_say_which_entry", (vm, w) =>
        {
            vm.NavigateCommand.Execute(NavPage.Calendar);
            Pump();
            var rows = w.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("entryRow") && b.IsEffectivelyVisible && b.DataContext is CalendarEntryRow).ToList();
            Check(rows.Count > 0, "no entry on the day");
            foreach (var row in rows)
            {
                var title = ((CalendarEntryRow)row.DataContext!).Title;
                var names = row.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("icon"))
                    .Select(b => Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(b).GetName()).ToList();
                Check(names.Count == 2 && names.All(n => n!.EndsWith(": " + title, StringComparison.Ordinal)), $"'{title}': {string.Join(" | ", names)}");
            }
        });

        // 12-24, real window: with the assistant open the magnifier's box lay over "3 reminders" and left its lower edge in sight
        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
            Test($"pages_the_search_box_opened_from_the_magnifier_covers_no_button_by_half_{width}x{height}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, "reminder-zh");
                vm.AssistantOpen = true;
                Pump();
                var pill = Find<Button>(w, "ReminderPill");
                Check(pill.IsEffectivelyVisible, "there is no reminders button to begin with");
                var bad = new List<string>();
                foreach (var page in new[] { NavPage.Today, NavPage.Calendar, NavPage.Tasks, NavPage.Study, NavPage.Knowledge, NavPage.Inbox, NavPage.Sandbox })
                {
                    vm.NavigateCommand.Execute(page);
                    vm.Search.GlassCommand.Execute(null);
                    Pump();
                    Check(vm.Search.ShowBox, "the magnifier did not open the box");
                    if (page == NavPage.Today) { SaveShot(w, $"n1_search_{width}"); Check(!pill.IsEffectivelyVisible, "the reminders button still stands under the search box"); }
                    bad.AddRange(HalfCovered(w).Select(b => page + ": " + b));
                    vm.Search.Escape();
                    vm.Search.Escape();
                    Pump();
                    Check(vm.Search.ShowGlassOnly, "Esc did not fold the box back");
                    if (page == NavPage.Today) Check(pill.IsEffectivelyVisible, "the reminders button did not come back");
                }

                Check(bad.Count == 0, string.Join(Environment.NewLine, bad));
            }, width, height);

        // 12-24, real window at its smallest: half of the word under the count, and half a row of the day's list
        foreach (var (language, width, height) in new[] { ("zh", 884, 510), ("en", 884, 510), ("zh", 1280, 672), ("en", 1280, 672) })
            Test($"pages_calendar_cuts_nothing_in_a_low_window_{language}_{width}x{height}", (_, _) =>
            {
                var (shell, window, source) = ClashShell(language == "zh" ? Localizer.Chinese : Localizer.English);
                try
                {
                    (window.Width, window.Height) = (width, height);
                    var day = DateTime.Today.AddDays(2);
                    source.AddCalendarEntry(day, "10:00", "12:00", "ABC123 Lecture");
                    source.AddCalendarEntry(day, "11:00", "12:30", "Group meeting");
                    source.AddCalendarEntry(day, "15:00", "16:00", "Club");
                    shell.Navigate(NavPage.Calendar);
                    shell.Calendar.Reload();
                    shell.Calendar.SelectDay(day);
                    Pump();
                    Settle(window);
                    foreach (var open in new[] { false, true })
                    {
                        shell.AssistantOpen = open;
                        Pump();
                        Settle(window);
                        SaveShot(window, $"n1_calendar_{language}_{width}_{(open ? "open" : "shut")}");
                        foreach (var text in window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name is "DayCount" or "DayNarrowMark" or "DayWaiting" && t.IsEffectivelyVisible))
                        {
                            var cell = text.GetVisualAncestors().OfType<Button>().First(b => b.Classes.Contains("dayCell"));
                            var bottom = text.TranslatePoint(new Point(0, text.Bounds.Height), cell)!.Value.Y;
                            Check(bottom <= cell.Bounds.Height + 0.5, $"assistant {(open ? "open" : "shut")}: '{text.Text}' ends at {bottom:0.#} in a cell {cell.Bounds.Height:0.#} high");
                        }

                        Check(window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name is "DayCount" or "DayNarrowMark" && t.IsEffectivelyVisible && t.Classes.Contains("clash") && t.FontWeight == Avalonia.Media.FontWeight.Bold)
                              || window.GetVisualDescendants().OfType<Border>().Any(b => b.Classes.Contains("dayChip") && b.Classes.Contains("clash") && b.IsEffectivelyVisible), "nothing in the month says that two things overlap");
                        var list = Find<ScrollViewer>(window, "DayEntriesScroll");
                        var column = Find<ScrollViewer>(window, "DayPanelScroll");
                        var row = window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("entryRow") && b.IsEffectivelyVisible);
                        Console.WriteLine($"      {language} {width}x{height} {(open ? "open" : "shut")}: list {list.Bounds.Height:0} high, a row {row.Bounds.Height:0}, column {column.Extent.Height:0} in {column.Viewport.Height:0}");
                        Check(list.Bounds.Height >= row.Bounds.Height * 1.5, $"assistant {(open ? "open" : "shut")}: the day's list is {list.Bounds.Height:0} high, one row is {row.Bounds.Height:0}");
                        if (height == 672) Check(column.Extent.Height <= column.Viewport.Height + 0.5, $"assistant {(open ? "open" : "shut")}: the whole column scrolls on an ordinary laptop: {column.Extent.Height:0} in {column.Viewport.Height:0}");
                        column.Offset = new Vector(0, 10000);
                        Pump();
                        var save = Find<Button>(window, "EntrySave");
                        var saveAt = Rect(save, window);
                        Check(Rect(column, window).Inflate(0.5).Contains(saveAt), $"assistant {(open ? "open" : "shut")}: Save cannot be reached: {saveAt} in {Rect(column, window)}");
                        column.Offset = default;
                    }
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            });

        // 12-24, real window: "added to the knowledge base" stood on the study page minutes later
        Test("pages_what_the_knowledge_base_said_goes_with_the_page", (vm, w) =>
        {
            var notice = Find<TextBlock>(w, "KnowledgeNotice");
            foreach (var to in new[] { NavPage.Study, NavPage.Today, NavPage.Tasks })
            {
                vm.Navigate(NavPage.Study);
                vm.Study.OpenKnowledge(string.Empty, null);   // as an import ends: the page first, then the line
                vm.Study.Knowledge.Notice = "added";
                Pump();
                Check(vm.CurrentPage == NavPage.Knowledge && notice.IsEffectivelyVisible, "the line is not shown on the knowledge base page");
                vm.NavigateCommand.Execute(NavPage.Knowledge);
                Pump();
                Check(notice.IsEffectivelyVisible, "the line went without a change of page");
                vm.NavigateCommand.Execute(to);
                Pump();
                vm.NavigateCommand.Execute(NavPage.Study);
                Pump();
                Check(!notice.IsEffectivelyVisible && vm.Study.Knowledge.Notice.Length == 0, $"after {to} the line still stands on the study page");
            }

            // an import given up on the study page says so there
            vm.Study.Knowledge.Notice = "given up";
            vm.NavigateCommand.Execute(NavPage.Study);
            Pump();
            Check(notice.IsEffectivelyVisible, "the line went without a change of page");
            vm.NavigateCommand.Execute(NavPage.Today);
            vm.NavigateCommand.Execute(NavPage.Study);
            Pump();
            Check(!notice.IsEffectivelyVisible, "the given-up line still stands");
            vm.Study.OpenKnowledge(string.Empty, "the file has moved");
            Pump();
            Check(vm.CurrentPage == NavPage.Knowledge && notice.IsEffectivelyVisible && notice.Text == "the file has moved", "a line set on the way to the knowledge base was lost");
        });

        foreach (var reader in new[] { false, true })
            Test($"pages_tab_never_goes_under_{(reader ? "the_reader" : "settings")}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, "reminder-zh");
                vm.NavigateCommand.Execute(NavPage.Inbox);
                vm.AssistantOpen = true;
                Pump();
                var page = Find<Grid>(w, "PageArea");
                var panel = Find<Border>(w, "AssistantPanel");
                Visual? Now() => w.FocusManager?.GetFocusedElement() as Visual;
                string Where() => Now() is { } n ? $"{n.GetType().Name} '{(n as Button)?.Content ?? n.Name}'" : "nothing";
                bool Under() => Now() is { } n && (page.IsVisualAncestorOf(n) || panel.IsVisualAncestorOf(n));
                void Tab(RawInputModifiers with = RawInputModifiers.None)
                {
                    w.KeyPress(Key.Tab, with, PhysicalKey.Tab, null);
                    w.KeyRelease(Key.Tab, with, PhysicalKey.Tab, null);
                    Pump();
                }

                var confirm = page.GetVisualDescendants().OfType<Button>().First(b => b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
                confirm.Focus();
                Pump();
                Check(Now() == confirm, $"the page's button could not take the keyboard: {Where()}");
                var waiting = vm.PendingCount;
                Control cover = reader ? w.GetVisualDescendants().OfType<ReaderPage>().First() : w.GetVisualDescendants().OfType<SettingsPage>().First();
                if (reader) vm.Reader.OpenPreview("demo.pdf");
                else vm.ToggleSettingsCommand.Execute(null);
                Pump();
                Pump();
                Check(cover.IsEffectivelyVisible && !Under(), $"covered, and the keyboard is still on {Where()}");
                Check(Now() == cover, $"the keyboard did not go to the cover: {Where()}");
                Check(!confirm.IsEffectivelyEnabled, "a button nobody can see is still in use");
                w.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                w.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                Pump();
                Check(cover.IsEffectivelyVisible && vm.PendingCount == waiting, "Space pressed something");
                Tab();
                Check(Now() is { } first && cover.IsVisualAncestorOf(first), $"the first Tab went to {Where()}");
                Check(!cover.Focusable, "a press on the cover's empty part would take the keyboard from a box");

                // from the navigation, both ways round
                foreach (var with in new[] { RawInputModifiers.None, RawInputModifiers.Shift })
                {
                    var rail = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "AvatarButton");
                    rail.Focus();
                    Pump();
                    var inCover = 0;
                    for (var i = 0; i < 90; i++)
                    {
                        Tab(with);
                        Check(!Under(), $"Tab {i + 1} ({with}) went under the cover: {Where()}");
                        if (Now() is { } at && cover.IsVisualAncestorOf(at)) inCover++;
                    }

                    Check(inCover > 5, $"Tab ({with}) reached {inCover} controls of the page on top");
                }

                // gone: the page is in use again, and the keyboard is back where it was when nothing else has it
                w.FocusManager?.GetFocusedElement();
                (cover.GetVisualDescendants().OfType<Button>().First(b => b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, Focusable: true })).Focus();
                Pump();
                if (reader) vm.Reader.Close();
                else vm.ToggleSettingsCommand.Execute(null);
                Pump();
                Pump();
                Check(page.IsEnabled && panel.IsEnabled && confirm.IsEffectivelyEnabled, "the page is not in use again");
                Check(Now() == confirm, $"afterwards the keyboard is on {Where()}");
            });

        foreach (var language in new[] { "zh", "en" })
            Test($"pages_every_control_has_a_name_for_a_screen_reader_{language}", (vm, w) =>
            {
                Localizer.SetLanguage(language);
                ShellScenarios.Apply(vm, "reminder-zh");
                var missing = new List<string>();
                void Look(string where)
                {
                    Pump();
                    Pump();
                    foreach (var c in w.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox or ComboBox or ListBoxItem
                                 && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.TemplatedParent is null))
                    {
                        var name = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(c).GetName() ?? string.Empty;
                        // no name at all, the class of what is inside, or only a picture letter of the icon font
                        if (name.Any(ch => char.IsLetterOrDigit(ch) && ch is not (>= '\uE000' and <= '\uF8FF')) && !name.StartsWith("Avalonia.", StringComparison.Ordinal)
                            && !name.StartsWith("CogniCustos.", StringComparison.Ordinal) && name[0] is not (>= '\uE000' and <= '\uF8FF')) continue;
                        var words = string.Join(" ", c.GetVisualDescendants().OfType<TextBlock>().Where(x => x.IsEffectivelyVisible).Select(x => x.Text));
                        missing.Add($"{where}: {c.GetType().Name} {c.Name} name '{name}' shows '{(words.Length > 60 ? words[..60] : words)}'");
                    }
                }

                foreach (var page in Enum.GetValues<NavPage>())
                {
                    vm.NavigateCommand.Execute(page);
                    Look(page.ToString());
                }

                // what opens on the pages: a note being changed, a task being changed, the list of reminders, the words found, the assistant
                vm.NavigateCommand.Execute(NavPage.Sandbox);
                vm.Sandbox.EditGuidanceCommand.Execute(null);
                Pump();
                foreach (var edit in w.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content is string text && text == Localizer.Get("Sandbox.Edit")).ToList())
                    edit.Command?.Execute(edit.CommandParameter);
                Look("Sandbox, changing");
                vm.NavigateCommand.Execute(NavPage.Tasks);
                vm.Tasks.Groups.SelectMany(g => g.Rows).First().EditCommand.Execute(null);
                Look("Tasks, changing");
                vm.NavigateCommand.Execute(NavPage.Today);
                vm.Today.ToggleListCommand.Execute(null);
                Look("Today, the list");
                vm.Today.CloseList();
                vm.Search.Focused = true;
                vm.Search.Query = "SDLC";
                _ = vm.Search.RunAsync();
                PumpUntil(() => vm.Search.ShowResults, "the search");
                Look("Search");
                vm.Search.Query = string.Empty;
                vm.Search.Focused = false;
                vm.AssistantOpen = true;
                Look("Assistant");
                vm.AssistantOpen = false;
                foreach (var section in Sections)
                {
                    vm.OpenSettingsSection(section);
                    Look(section);
                }

                vm.ToggleSettingsCommand.Execute(null);
                vm.Reader.OpenPreview("demo.pdf");
                Look("Reader");

                Check(missing.Count == 0, $"{missing.Distinct().Count()} without a name:\n" + string.Join("\n", missing.Distinct()));
            }, 1366, 768);
    }
}
