using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>User test 12-07 in the real window.</summary>
internal static partial class Program
{
    private static void UserTest1207Tests()
    {
        // the blue box around the ask box's text while typing is gone: the pill is the frame. All three boxes of that kind: the
        // pill under the page, the assistant panel's box (the user's second report) and a dialog's message box
        Test("user_test_1207_the_ask_box_has_no_box_around_the_text_while_typing", (vm, w) =>
        {
            void NoBox(string name)
            {
                Pump();
                var input = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == name && t.IsEffectivelyVisible);
                input.Focus();
                Pump();
                Check(input.IsFocused, $"{name} did not take focus");
                var border = input.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
                var edge = border.BorderBrush as ISolidColorBrush;
                Check(border.BorderThickness == default || edge is null || edge.Color.A == 0,
                    $"the focused {name} has a border: {border.BorderThickness} {edge?.Color}");
                var fill = border.Background as ISolidColorBrush;
                Check(fill is null || fill.Color.A == 0, $"the focused {name} has a filled box: {fill?.Color}");
            }

            NoBox("InputBox");
            vm.AssistantOpen = true;
            NoBox("PanelInputBox");
            vm.Dialog.Open(DialogKind.Composer, "t", "b", [], composer: true);
            NoBox("DialogComposerBox");
            vm.Dialog.CancelCommand.Execute(null);
            vm.AssistantOpen = false;
            Pump();
        });

        // a press on a sent picture shows it whole and large, like the profile picture; the dark layer or Escape closes it
        Test("user_test_1207_a_sent_picture_opens_large_and_closes_on_the_dark_layer_or_escape", (vm, w) =>
        {
            var png = Picture(800, 400);
            var thumb = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(png));
            var message = new ChatMessage(ChatRole.User, "看这张图") { Picture = thumb, PictureBytes = png };
            vm.ToggleAssistantCommand.Execute(null);
            vm.Chat.Add(message);
            Pump();
            var layer = w.GetVisualDescendants().OfType<PictureLightbox>().Single();
            Check(!layer.IsVisible && !vm.IsPictureViewOpen, "the large picture shows before it was asked for");
            var small = w.GetVisualDescendants().OfType<Image>().First(i => i.Name == "QuestionPicture");
            var at = Rect(small, w).Center;
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check(vm.IsPictureViewOpen && layer.IsVisible, "a press on the sent picture did not open it large");
            var frame = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PictureLightboxFrame");
            var expected = PictureLightbox.FitFor(w.ClientSize, new PixelSize(800, 400), TopLevel.GetTopLevel(w)?.RenderScaling ?? 1);
            Check(Math.Abs(frame.Bounds.Width - expected.Width) < 0.5 && Math.Abs(frame.Bounds.Height - expected.Height) < 0.5
                  && Math.Abs(expected.Width / expected.Height - 2) < 0.01,
                $"the large picture is {frame.Bounds.Size}, expected the whole 2:1 picture at {expected}");
            var centre = Rect(frame, w).Center;
            w.MouseDown(centre, MouseButton.Left);
            w.MouseUp(centre, MouseButton.Left);
            Pump();
            Check(vm.IsPictureViewOpen, "a press on the large picture closed it");
            w.MouseDown(new Point(10, 10), MouseButton.Left);
            w.MouseUp(new Point(10, 10), MouseButton.Left);
            Pump();
            Check(!vm.IsPictureViewOpen && !layer.IsVisible, "a press on the empty dark layer did not close it");
            vm.OpenPicture(message);
            Pump();
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!vm.IsPictureViewOpen, "Escape did not close the large picture");
            Check(PictureLightbox.FitFor(new Size(1000, 700), new PixelSize(300, 200), 1) == new Size(600, 400),
                "a small picture is not shown at twice its pixels");
            Check(PictureLightbox.FitFor(new Size(1000, 700), new PixelSize(1600, 900), 1) == new Size(900, 506),
                $"a wide picture does not fit 90 % of the width: {PictureLightbox.FitFor(new Size(1000, 700), new PixelSize(1600, 900), 1)}");
        });

        // a model row in the settings took typing only after the pencil and a second press, with a blue box inside the row;
        // now one press anywhere on the row puts the caret at the end, and the row is the only frame
        Test("user_test_1207_a_model_row_takes_typing_on_one_press_with_no_box_inside", (_, _) =>
        {
            // design 45, 1-4: a source with accounts has their form instead; the three rows are for one without
            var vm = new ShellViewModel(new RecordingSource());
            var w = new ShellWindow(vm) { Width = 1280, Height = 720 };
            w.Show();
            using var closing = new Closing(w);
            vm.OpenSettingsSection("Section.Model");
            Pump();
            var model = vm.Settings.Model;
            Border Row(ModelField f) => w.GetVisualDescendants().OfType<Border>().First(b => ReferenceEquals(b.DataContext, f) && b.Height == 36);
            TextBox Box(ModelField f) => Row(f).GetVisualDescendants().OfType<TextBox>().Single();
            void Press(Control target, double across)
            {
                target.BringIntoView();
                Pump();
                var r = Rect(target, w);
                var at = new Point(r.X + r.Width * across, r.Center.Y);
                w.MouseDown(at, MouseButton.Left);
                w.MouseUp(at, MouseButton.Left);
                Pump();
                Pump();
            }

            model.ModelName.SetValue("qwen2.5:7b");
            Pump();
            Press(Row(model.ModelName), 0.3);
            var nameBox = Box(model.ModelName);
            Check(model.ModelName.IsEditing && nameBox.IsFocused, "one press on the model name row did not start typing in it");
            Check(nameBox.CaretIndex == (nameBox.Text?.Length ?? 0), $"the caret is not at the end: {nameBox.CaretIndex} of {nameBox.Text?.Length}");
            var edge = nameBox.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
            Check(edge.BorderThickness == default || (edge.BorderBrush as ISolidColorBrush)?.Color.A is null or 0,
                $"the box inside the row has a frame: {edge.BorderThickness} {(edge.BorderBrush as ISolidColorBrush)?.Color}");
            Check((edge.Background as ISolidColorBrush)?.Color.A is null or 0, $"the box inside the row has its own fill: {(edge.Background as ISolidColorBrush)?.Color}");
            Press(Row(model.Url), 0.3);
            Check(!model.ModelName.IsEditing && model.Url.IsEditing && Box(model.Url).IsFocused,
                $"a press on the next row did not move the typing there: name editing {model.ModelName.IsEditing}, url editing {model.Url.IsEditing}, "
                + $"url box focused {model.Url.IsEditing && Box(model.Url).IsFocused}, focus on {TopLevel.GetTopLevel(w)?.FocusManager?.GetFocusedElement()?.GetType().Name}");
            var pencil = Row(model.ApiKey).GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("fieldPencil"));
            Press(pencil, 0.5);
            Check(model.ApiKey.IsEditing && Box(model.ApiKey).IsFocused && !model.Url.IsEditing, "the pencil did not put the caret in the box");
        });

        // a pending item's dialog had to be answered with one of its buttons; a press on the dark layer now closes it, deciding
        // nothing, as Esc does; a dialog the student is typing in stays open
        Test("user_test_1207_a_press_on_the_dark_layer_closes_a_dialog_but_not_one_being_typed_in", (vm, w) =>
        {
            var row = vm.Inbox.First(entry => entry.HasTag && entry.HasPlace);
            var before = vm.Inbox.Count;
            row.Command!.Execute(row.Head);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.IncomingDecision, "the pending item's dialog did not open");
            var card = Rect(w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "DialogCard"), w);
            var inside = new Point(card.X + 20, card.Y + 12);
            w.MouseDown(inside, MouseButton.Left);
            w.MouseUp(inside, MouseButton.Left);
            Pump();
            Check(vm.Dialog.IsOpen, "a press inside the dialog closed it");
            w.MouseDown(new Point(10, 10), MouseButton.Left);
            w.MouseUp(new Point(10, 10), MouseButton.Left);
            Pump();
            Check(!vm.Dialog.IsOpen && vm.Inbox.Count == before,
                $"a press on the dark layer did not just close the dialog: open {vm.Dialog.IsOpen}, items {before} -> {vm.Inbox.Count}");
            vm.Dialog.Open(DialogKind.Composer, "t", "b", [], composer: true);
            Pump();
            w.MouseDown(new Point(10, 10), MouseButton.Left);
            w.MouseUp(new Point(10, 10), MouseButton.Left);
            Pump();
            Check(vm.Dialog.IsOpen, "a press on the dark layer closed a dialog the student was typing in");
            vm.Dialog.CancelCommand.Execute(null);
            Pump();
        });

        // pre-push review 12-07: editing a saved key starts from an empty box, not from the dots, so a pasted key is not saved
        // behind them; committing nothing keeps the saved key; a plain row still starts from its value
        Test("pre_push_1207_editing_a_saved_key_starts_empty_and_an_empty_commit_keeps_it", (_, _) =>
        {
            var key = new ModelField("Settings.Model.ApiKey", "test-key-0001", secret: true);
            key.BeginEdit();
            var start = key.EditText;
            key.Commit();
            var kept = key.Value;
            key.BeginEdit();
            key.EditText = "\u2022\u2022\u2022\u2022\u2022\u2022new-key-0002";
            key.Commit();
            var pasted = key.Value;
            var url = new ModelField("Settings.Model.Url", "http://localhost:11434");
            url.BeginEdit();
            Check(start.Length == 0 && kept == "test-key-0001" && pasted == "new-key-0002" && url.EditText == "http://localhost:11434",
                $"key edit starts '{start}', an empty commit leaves '{kept}', a key typed after dots leaves '{pasted}', the url edit starts '{url.EditText}'");
        });

        // pre-push review 12-07: the second press of a double-click lands on the dark layer of the dialog the first press opened;
        // it no longer closes that dialog at once, and a right press does not either; a later single press still does
        Test("pre_push_1207_the_second_press_of_a_double_click_does_not_close_the_dialog_it_opened", (vm, w) =>
        {
            var row = vm.Inbox.First(entry => entry.HasTag && entry.HasPlace);
            row.Command!.Execute(row.Head);
            Pump();
            var card = Rect(w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "DialogCard"), w);
            var inside = new Point(card.X + 20, card.Y + 12);
            var spot = new Point(10, 10);
            var other = new Point(10, 60);
            void Press(Point at, MouseButton button)
            {
                w.MouseDown(at, button);
                w.MouseUp(at, button);
                Pump();
            }
            Press(inside, MouseButton.Left);
            Press(spot, MouseButton.Left);
            var single = vm.Dialog.IsOpen;
            row.Command!.Execute(row.Head);
            Pump();
            Press(spot, MouseButton.Left);
            var second = vm.Dialog.IsOpen;
            Press(other, MouseButton.Right);
            var right = vm.Dialog.IsOpen;
            Press(other, MouseButton.Left);
            var later = vm.Dialog.IsOpen;
            Check(!single && second && right && !later,
                $"open after a single press {single}, after the double-click's second press {second}, after a right press {right}, after a later press {later}");
        });

        // pre-push review 12-07: the start-up notice is said once; a press outside it (the click that brings the window
        // forward) does not close it, only its button or Esc; an ordinary notice still closes
        Test("pre_push_1207_the_start_up_notice_does_not_close_on_a_press_outside_it", (_, _) =>
        {
            var shell = new ShellViewModel(new RecordingSource { StartupNotice = "made-up start-up sentence" });
            Pump();
            var notice = shell.Dialog.IsOpen && shell.Dialog.Kind == DialogKind.Info && !shell.Dialog.ClosesOnBackdrop;
            shell.Dialog.CancelCommand.Execute(null);
            Pump();
            var closed = !shell.Dialog.IsOpen;
            shell.Dialog.Open(DialogKind.Info, "t", "b", []);
            var plain = shell.Dialog.ClosesOnBackdrop;
            shell.Dialog.CancelCommand.Execute(null);
            Check(notice && closed && plain, $"the start-up notice stays on a press outside {notice}, Esc closes it {closed}, an ordinary notice closes {plain}");
        });

        // design 08, U16 and U17: the date picker's calendar icon is grey like the other icons (it was near black), and the thin line
        // of a scrollbar at rest is the plain grey edge colour (it was dark grey)
        Test("design08_u16_u17_the_calendar_icon_and_a_resting_scrollbar_are_grey", (vm, w) =>
        {
            Color Res(string key) => w.TryFindResource(key, w.ActualThemeVariant, out var v) ? v switch { ISolidColorBrush b => b.Color, Color c => c, _ => default } : default;
            var grey = Res("Text2");
            var line = Res("HairlineStrong");
            Check(grey.A > 0 && line.A > 0, "the grey icon colour or the grey edge colour is missing");
            vm.NavigateCommand.Execute("Tasks");
            Pump();
            var picker = w.GetVisualDescendants().OfType<CalendarDatePicker>().First(p => p.Name == "NewTaskDue");
            var icon = picker.GetVisualDescendants().OfType<Button>().First(b => b.Name == "PART_Button");
            var inks = icon.GetVisualDescendants()
                .Select(v => v switch { TextBlock t => t.Foreground, Avalonia.Controls.Shapes.Shape s => s.Fill, Border b => b.BorderBrush, _ => null })
                .OfType<ISolidColorBrush>().Select(b => b.Color).Where(c => c.A > 0).Distinct().ToList();
            Check(inks.Count > 0 && inks.All(c => c == grey), $"the calendar icon is drawn in {string.Join(", ", inks)}, not the grey {grey}");
            vm.NavigateCommand.Execute("Settings");
            Pump();
            var bar = w.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
                .First(b => b.IsEffectivelyVisible && b.Orientation == Avalonia.Layout.Orientation.Vertical);
            var thumb = bar.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>().First();
            Check(!bar.IsExpanded && (thumb.Background as ISolidColorBrush)?.Color == line,
                $"a resting scrollbar's line is {(thumb.Background as ISolidColorBrush)?.Color} (expanded {bar.IsExpanded}), not the plain grey {line}");
        });

        // design 12, F16 (the part left over): the sample pending items are dated from today and written the one way, as the
        // real ones ("12月10日 周四 09:00–11:00"), not "12/10 09:00–11:00"
        Test("design12_f16_sample_pending_items_are_dated_from_today_the_one_way", (_, _) =>
        {
            var rows = new DemoShellDataSource().PendingCard().Items.Where(i => i.Ref == "demo-2").ToList();
            var want = $"{WhenText.Date(DateTime.Today.AddDays(3))} 09:00–11:00";
            Check(rows is [{ } row] && row.When == want, $"the sample pending item reads '{rows.FirstOrDefault()?.When}', not '{want}'");
        });

        // no blue box while typing anywhere else either: a field and a date picker look as they do under the pointer
        Test("user_test_1207_a_typed_in_field_or_date_box_shows_no_blue_box", (vm, w) =>
        {
            vm.NavigateCommand.Execute("Tasks");
            Pump();
            Color Res(string key) => w.TryFindResource(key, w.ActualThemeVariant, out var v) ? v switch { ISolidColorBrush b => b.Color, Color c => c, _ => default } : default;
            var grey = Res("HairlineStrong");
            Check(grey.A > 0, "the plain grey edge colour is missing");
            var title = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "NewTaskBox");
            title.Focus();
            Pump();
            var edge = title.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
            Check(title.IsFocused && (edge.BorderBrush as ISolidColorBrush)?.Color == grey,
                $"the focused task field is edged in {(edge.BorderBrush as ISolidColorBrush)?.Color}, not the plain grey {grey}");
            var picker = w.GetVisualDescendants().OfType<CalendarDatePicker>().First(p => p.Name == "NewTaskDue");
            var dateBox = picker.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "PART_TextBox");
            dateBox.Focus();
            Pump();
            var frame = picker.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Background");
            var inner = dateBox.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
            Check(dateBox.IsFocused && (frame.BorderBrush as ISolidColorBrush)?.Color == grey,
                $"the focused date picker is edged in {(frame.BorderBrush as ISolidColorBrush)?.Color}, not the plain grey {grey}");
            Check(inner.BorderThickness == default || (inner.BorderBrush as ISolidColorBrush)?.Color.A is null or 0,
                $"the date box inside the picker has a frame of its own: {inner.BorderThickness} {(inner.BorderBrush as ISolidColorBrush)?.Color}");
        });
    }
}
