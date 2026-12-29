using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>User test 12-06, first round: the reader's index (#8, #9) and the keys after a box (#16).</summary>
internal static partial class Program
{
    private static void UserTest1Tests()
    {
        Test("reader_index_row_jumps_to_its_page_the_way_the_view_runs_it", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            PumpUntil(() => vm.Reader.Contents.Count > 1, "the page index");
            // design 27, R1 and R2: a row per page; its tip is the page's first line
            var row = (ReaderPageRow)vm.Reader.Contents.Last();
            var button = w.GetVisualDescendants().OfType<Button>().First(b => b.DataContext == row && b.Command == row.OpenCommand);
            button.Command!.Execute(button.CommandParameter);
            Pump();
            Check(vm.Reader.CurrentPage == row.Page && row.IsCurrent, $"the index row did not jump: page {vm.Reader.CurrentPage}, row {row.Page}");
            Check(Equals(ToolTip.GetTip(button), row.Tip) && row.Tip.Length > 0, $"the tip is '{ToolTip.GetTip(button)}'");
            vm.Reader.Close();
        });

        Test("reader_index_titles_are_short_and_in_the_interface_language", (_, _) =>
        {
            Check(ReaderSectionRow.Shorten("软件开发生命周期 / Software Development Life Cycle", true) == "软件开发生命周期", "the Chinese half was not kept");
            Check(ReaderSectionRow.Shorten("软件开发生命周期 / Software Development Life Cycle", false) == "Software Development Life Cycle", "the English half was not kept");
            Check(ReaderSectionRow.Shorten("本部分介绍需求分析阶段的主要活动和产出文档清单", true).EndsWith('…')
                  && ReaderSectionRow.Shorten("本部分介绍需求分析阶段的主要活动和产出文档清单", true).Length == 17, "a long Chinese title is not cut at 16");
            Check(ReaderSectionRow.Shorten("An overview of the main activities of requirements analysis", false).Length == 33, "a long English title is not cut at 32");
        });

        // #10: no "clear box" button; a click on the page, Esc and the × clear the box; 提问 is on the right
        Test("reader_box_clears_by_click_esc_and_the_cross", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            Check(w.GetVisualDescendants().OfType<Button>().All(b => b.Name != "ReaderClear"), "the clear button is still there");
            var question = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ReaderQuestion");
            var ask = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderAsk");
            Check((ask.TranslatePoint(new Point(0, 0), w)?.X ?? 0) > (question.TranslatePoint(new Point(0, 0), w)?.X ?? 0), "提问 is not right of the box");
            var host = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PageHost");
            var at = (host.TranslatePoint(new Point(0, 0), w) ?? default) + new Point(host.Bounds.Width / 2, host.Bounds.Height / 2);
            vm.Reader.SelectRectangle(0.1, 0.2, 0.6, 0.4);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check(!vm.Reader.HasSelection, "a click on the page did not clear the box");
            vm.Reader.SelectRectangle(0.1, 0.2, 0.6, 0.4);
            vm.CloseTopmost();
            Check(!vm.Reader.HasSelection && vm.Reader.IsOpen, "Esc did not clear the box first");
            vm.Reader.SelectRectangle(0.1, 0.2, 0.6, 0.4);
            Pump();
            var cross = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderSelectionClear");
            Check(cross.IsEffectivelyVisible, "no × on the box line");
            cross.Command!.Execute(null);
            Check(!vm.Reader.HasSelection, "the × did not clear the box");
            vm.Reader.Close();
        });

        // #14: the question box grows, Shift+Enter breaks the line, Enter asks, 2000 at most
        Test("reader_question_is_multiline_enter_asks_shift_enter_breaks", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            var question = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ReaderQuestion");
            Check(question.AcceptsReturn && question.TextWrapping == Avalonia.Media.TextWrapping.Wrap && question.MaxLength == 2000, "the box is not a wrapping box of 2000");
            question.Focus();
            vm.Reader.Question = "第一行";
            question.CaretIndex = 3;
            w.KeyPress(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, null);
            Pump();
            Check(vm.Reader.Exchanges.Count == 0, "Shift+Enter asked");
            vm.Reader.Question = new string('长', 1900);
            Check(vm.Reader.ShowQuestionCount && vm.Reader.QuestionCountText.Contains("1900"), "the count does not show past 1800");
            vm.Reader.Question = new string('长', 2100);
            Check(vm.Reader.Question.Length == 2000, "more than 2000 characters were kept");
            vm.Reader.Question = "这一页讲什么？";
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            PumpUntil(() => vm.Reader.Exchanges.Count == 1, "the question asked with Enter");
            vm.Reader.Close();
        });

        // #2 and #15: the chosen tab is coloured; selected text is the light token, not the theme's dark blue
        Test("chosen_tab_is_coloured_and_selected_text_is_light", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            var tab = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "StudyTabDocuments");
            var presenter = tab.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
            var accentSoft = (Avalonia.Media.ISolidColorBrush)Application.Current!.FindResource(Application.Current.ActualThemeVariant, "AccentSoft")!;
            Check(presenter.Background is Avalonia.Media.ISolidColorBrush bg && bg.Color == accentSoft.Color, "the chosen tab is not AccentSoft");
            var selection = (Avalonia.Media.ISolidColorBrush)Application.Current!.FindResource(Application.Current.ActualThemeVariant, "SelectionBg")!;
            var box = w.GetVisualDescendants().OfType<TextBox>().First();
            Check(box.SelectionBrush is Avalonia.Media.ISolidColorBrush s && s.Color == selection.Color, "a text box keeps the theme's selection colour");
            var probe = new SelectableTextBlock { Text = "x" };
            ((Panel)w.GetVisualDescendants().OfType<Panel>().First(p => p.Name == "SearchLayer")).Children.Add(probe);
            Pump();
            Check(probe.SelectionBrush is Avalonia.Media.ISolidColorBrush t && t.Color == selection.Color, "selectable text keeps the theme's selection colour");
        });

        // #5: a mind map opens as the picture; closing it leaves the outline and 看导图 in the log
        Test("reader_mind_map_opens_the_picture_first", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
            vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
            Pump();
            Check(vm.Reader.MapView.IsOpen, "the map did not open as a picture");
            vm.CloseTopmost();
            Pump();
            Check(!vm.Reader.MapView.IsOpen && vm.Reader.Exchanges.Single().IsMap
                  && w.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "ReaderMapOpen" && b.IsEffectivelyVisible), "the outline or 看导图 went away");
            vm.Reader.Close();
        });

        // #6: more room between the boxes
        Test("mind_map_gaps_are_wider", (_, _) =>
        {
            Check(MindMapLayout.ColumnGap == 64 && MindMapLayout.SiblingGap == 14 && MindMapLayout.GroupGap == 28, "the gaps are the old ones");
        });

        // #20: nothing a student sees says 点读 or Point read
        Test("no_point_read_words_left_in_either_language", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var keys = new[] { "Reader.Title", "Section.Reader", "Settings.Subtitle", "Tile.ReadFile", "Help.Keys", "Settings.Reader.Shown" };
                var words = string.Join(" ", keys.Select(Localizer.Get));
                Check(!words.Contains("点读") && !words.Contains("Point read", StringComparison.OrdinalIgnoreCase)
                      && !words.Contains("Close reading", StringComparison.OrdinalIgnoreCase), $"{lang}: {words}");
            }
            Check(Localizer.Get("Reader.Title") == "Intensive reading", Localizer.Get("Reader.Title"));
            Localizer.SetLanguage(Localizer.Chinese);
            Check(Localizer.Get("Reader.Title") == "资料精读", Localizer.Get("Reader.Title"));
            Localizer.SetLanguage(Localizer.English);
        });

        // #3: the avatar menu offers the picture at its own pixels, with its size
        Test("avatar_view_shows_the_picture_at_its_pixels", (_, _) =>
        {
            var demo = new DemoShellDataSource();
            demo.UseDemoAvatar();
            var avatar = new AvatarViewModel(demo, _ => { });
            avatar.Reload();
            avatar.IsMenuOpen = true;
            Check(avatar.HasImage, "the demo has no picture");
            avatar.ViewCommand.Execute(null);
            Check(avatar.IsViewOpen && !avatar.IsMenuOpen && avatar.ViewSizeText.Contains("256"), $"the view did not open with its size: {avatar.ViewSizeText}");
        });

        // #4: zoom keeps the box on the same content; paging keeps the zoom; another file goes back to fit
        Test("reader_zoom_keeps_the_box_and_survives_paging", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            var image = w.GetVisualDescendants().OfType<Image>().First(i => i.Name == "PageImage");
            var host = w.GetVisualDescendants().OfType<Control>().First(c => c.Name == "PageHost");
            var band = w.GetVisualDescendants().OfType<Control>().First(c => c.Name == "SelectionBand");

            // review U1 (low, 12-06): what the view shows, not the numbers the test passed in. The band, read back as a
            // fraction of the drawn page, must stay on the same part of the page through zoom and scroll.
            (double, double, double, double) BandOnPage()
            {
                var origin = image.TranslatePoint(new Avalonia.Point(0, 0), host)!.Value;
                var size = image.Bounds.Size;
                var left = (Avalonia.Controls.Canvas.GetLeft(band) - origin.X) / size.Width;
                var top = (Avalonia.Controls.Canvas.GetTop(band) - origin.Y) / size.Height;
                return (Math.Round(left, 2), Math.Round(top, 2), Math.Round(left + band.Width / size.Width, 2), Math.Round(top + band.Height / size.Height, 2));
            }

            vm.Reader.SelectRectangle(0.2, 0.2, 0.6, 0.4);
            Pump();
            var before = BandOnPage();
            var fitWidth = image.Bounds.Width;
            var text = vm.Reader.SelectionText;
            Check(band.IsVisible && before == (0.2, 0.2, 0.6, 0.4), $"the band at fit is {before}");

            vm.Reader.PageZoomInCommand.Execute(null);
            vm.Reader.PageZoomInCommand.Execute(null);
            Pump();
            Check(vm.Reader.IsZoomed && vm.Reader.PageZoom == 1.5 && vm.Reader.PageZoomText == "150%", $"zoom is {vm.Reader.PageZoom}");
            Check(image.Bounds.Width > fitWidth * 1.3 && !double.IsNaN(image.Width), $"the page was not sized for the zoom: {fitWidth} -> {image.Bounds.Width}");
            Check(vm.Reader.Selection == (0.2, 0.2, 0.6, 0.4) && band.IsVisible && BandOnPage() == before,
                $"the zoom moved the box: {BandOnPage()} instead of {before}");

            if (w.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(sv => sv.Name == "PageScroll") is { } scroll)
            {
                scroll.Offset = new Avalonia.Vector(40, 60);
                Pump();
                Check(BandOnPage() == before, $"scrolling moved the box off its content: {BandOnPage()}");
            }

            Check(vm.Reader.SelectionText == text, "the zoom changed the text under the box");
            vm.Reader.RunQuickAsync(vm.Reader.QuickButtons[0]).GetAwaiter().GetResult();
            Check(vm.Reader.Exchanges.Count == 1 && vm.Reader.Exchanges[0].Excerpt == text,
                $"the quick action did not run on the text under the box: '{vm.Reader.Exchanges.FirstOrDefault()?.Excerpt}' vs '{text}'");
            vm.Reader.NextPageCommand.Execute(null);
            Pump();
            Check(vm.Reader.PageZoom == 1.5 && vm.Reader.IsZoomed, "paging lost the zoom");
            vm.Reader.PageFitCommand.Execute(null);
            Check(vm.Reader.PageFit && vm.Reader.PageZoomText == Localizer.Get("Reader.Page.Zoom.Fit"), "the ratio did not go back to fit");
            for (var i = 0; i < 30; i++) vm.Reader.PageZoomInCommand.Execute(null);
            Check(vm.Reader.PageZoom == 4.0, $"zoom in stopped at {vm.Reader.PageZoom}");
            for (var i = 0; i < 30; i++) vm.Reader.PageZoomOutCommand.Execute(null);
            Check(vm.Reader.PageZoom == 0.5, $"zoom out stopped at {vm.Reader.PageZoom}");
            vm.Reader.Close();
            vm.Reader.OpenPreview("other.pdf");
            Check(vm.Reader.PageFit, "another file did not start from fit");
            vm.Reader.Close();
        });

        // #11: one notch turns one page; fast notches turn one; touchpad steps add up
        Test("reader_wheel_turns_one_page_per_notch_with_a_pause", (vm, _) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            var start = vm.Reader.CurrentPage;
            var now = new DateTime(2026, 12, 6, 20, 0, 0);
            vm.Reader.WheelTurn(-1, now);
            Check(vm.Reader.CurrentPage == start + 1, "one notch did not turn one page");
            vm.Reader.WheelTurn(-1, now.AddMilliseconds(50));
            vm.Reader.WheelTurn(-1, now.AddMilliseconds(100));
            Check(vm.Reader.CurrentPage == start + 1, "fast notches turned more than one page");
            vm.Reader.WheelTurn(-0.4, now.AddMilliseconds(400));
            vm.Reader.WheelTurn(-0.4, now.AddMilliseconds(420));
            Check(vm.Reader.CurrentPage == start + 1, "small steps turned a page before a notch's worth");
            vm.Reader.WheelTurn(-0.4, now.AddMilliseconds(440));
            Check(vm.Reader.CurrentPage == start + 2, "small steps never added up to a page");
            vm.Reader.WheelTurn(1, now.AddMilliseconds(900));
            Check(vm.Reader.CurrentPage == start + 1, "the wheel up did not go back");
            vm.Reader.Close();
        });

        Test("reader_box_moves_the_keys_to_the_page_so_digits_run_actions", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            var question = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ReaderQuestion");
            question.Focus();
            Pump();
            var host = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PageHost");
            var origin = host.TranslatePoint(new Point(0, 0), w) ?? default;
            var a = origin + new Point(host.Bounds.Width * 0.3, host.Bounds.Height * 0.3);
            var b = origin + new Point(host.Bounds.Width * 0.6, host.Bounds.Height * 0.45);
            w.MouseDown(a, MouseButton.Left);
            w.MouseMove(b);
            w.MouseUp(b, MouseButton.Left);
            Pump();
            Check(vm.Reader.HasSelection && host.IsFocused, "the box did not move the keyboard to the page");
            Check(vm.Reader.QuickButtons[0].ShowNumber, "the quick buttons do not show their numbers");
            w.KeyPress(Key.D1, RawInputModifiers.None, PhysicalKey.Digit1, "1");
            PumpUntil(() => vm.Reader.Exchanges.Count == 1, "the action of key 1");
            Check(string.IsNullOrEmpty(question.Text), $"the digit went into the question box: '{question.Text}'");
            question.Focus();
            Pump();
            Check(!vm.Reader.QuickButtons[0].ShowNumber, "the numbers stay while the question box has the keys");
            w.KeyTextInput("1");
            Pump();
            Check(question.Text == "1", $"typing in the question box did not type: '{question.Text}'");
            vm.Reader.Close();
        });
    }
}
