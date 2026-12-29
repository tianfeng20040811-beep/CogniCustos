using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 45, 1-7 D: Settings › 快捷键, a read-only table that has to stay true to the keys.</summary>
internal static partial class Program
{
    /// <summary>The rows written by hand in <see cref="ShortcutTable"/>, after the shell's key bindings (待定 701).</summary>
    private static readonly string[] HandWrittenShortcutKeys = ["Esc", "Enter", "Shift+Enter", "1–9", "PgUp / PgDn", "F2"];

    private static void ShortcutTests()
    {
        // the table starts with the shell's own key bindings, each with a text (a new binding without one fails here), then the rows
        // written by hand; on screen, in both languages, and filled again when the language changes while the section is open
        Test("shortcuts_section_lists_every_key_binding_with_a_text_in_both_languages", (vm, w) =>
        {
            var shell = w.GetVisualDescendants().OfType<ShellView>().First();
            var bound = shell.KeyBindings.Where(b => b.Gesture is not null).ToList();
            Check(bound.Count > 0, "the shell has no key bindings");
            foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
            {
                vm.SetLanguageCommand.Execute(lang);
                vm.OpenSettingsSection("Section.Hotkeys");
                Pump();
                Check(vm.Settings.ShowShortcuts && !vm.Settings.ShowPlaceholder, $"{lang}: the section is not shown");
                Check(vm.Settings.SelectedTitle == (lang == Localizer.Chinese ? "快捷键" : "Keyboard shortcuts"), $"{lang}: the title is '{vm.Settings.SelectedTitle}'");
                var section = w.GetVisualDescendants().OfType<SettingsShortcuts>().First();
                Check(section.IsEffectivelyVisible, $"{lang}: the section is hidden");
                var rows = section.FindControl<ItemsControl>("ShortcutRows")?.ItemsSource as IReadOnlyList<ShortcutRow>;
                Check(rows is not null && rows.Count == bound.Count + HandWrittenShortcutKeys.Length, $"{lang}: {rows?.Count} rows for {bound.Count} key bindings");
                for (var i = 0; i < bound.Count; i++)
                {
                    var text = ShortcutTable.TextOf(bound[i], vm);
                    Check(text.Length > 0, $"{lang}: the key binding {bound[i].Gesture} has no text; give it one in ShortcutTable.TextOf");
                    Check(rows![i].Keys == ShortcutTable.KeysOf(bound[i].Gesture!) && rows[i].Text == text, $"{lang}: row {i} is '{rows[i].Keys}' '{rows[i].Text}'");
                }
                Check(rows![0].Keys == "Ctrl+1" && rows.Any(r => r.Keys == "Ctrl+F"), $"{lang}: the keys are printed as '{string.Join(", ", rows.Select(r => r.Keys))}'");
                Check(rows.Skip(bound.Count).Select(r => r.Keys).SequenceEqual(HandWrittenShortcutKeys), $"{lang}: the rows after the bindings are '{string.Join(", ", rows.Skip(bound.Count).Select(r => r.Keys))}'");
                Check(rows[0].Text == (lang == Localizer.Chinese ? "换到「今天」" : "Switch to the Today page"), $"{lang}: Ctrl+1 says '{rows[0].Text}'");
                Check(rows.All(r => r.Text.Length > 0) && rows.Select(r => r.Text).Distinct().Count() == rows.Count, $"{lang}: an empty or repeated text");
                var shown = section.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToHashSet();
                Check(rows.All(r => shown.Contains(r.Keys) && shown.Contains(r.Text)), $"{lang}: a row is not on screen");
                Check(shown.Contains(Localizer.Get("Shortcuts.Note")), $"{lang}: the line saying the keys cannot be changed is not shown");
            }
        });

        // Esc, Enter and Shift+Enter: each key pressed where its row says, and it does what the row says
        Test("shortcuts_esc_enter_and_shift_enter_do_what_their_rows_say", (vm, w) =>
        {
            vm.OpenSettingsSection("Section.Reader");
            Pump();
            vm.IsLanguageMenuOpen = true;
            Pump();
            w.Focus();
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!vm.IsLanguageMenuOpen && vm.SettingsOpen, "Esc did not close only the top layer (the language menu)");

            // a box being edited: Esc cancels the change and closes nothing else; Enter saves it
            var reader = vm.Settings.Reader;
            var before = reader.Rows.Count;
            reader.AddCommand.Execute(null);
            Pump();
            reader.EditName = "Esc test";
            reader.EditInstruction = "Explain it in one line.";
            NameBox(w).Focus();
            Pump();
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!reader.IsEditing && reader.Rows.Count == before && vm.SettingsOpen, $"Esc in the name box: editing {reader.IsEditing}, rows {reader.Rows.Count} of {before}, settings open {vm.SettingsOpen}");
            reader.AddCommand.Execute(null);
            Pump();
            reader.EditName = "Enter test";
            reader.EditInstruction = "Explain it in one line.";
            NameBox(w).Focus();
            Pump();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(!reader.IsEditing && reader.Rows.Count == before + 1 && reader.Rows.Any(r => r.Name == "Enter test"), $"Enter in the name box did not save it: editing {reader.IsEditing}, rows {reader.Rows.Count}");

            // the next Esc closes the next layer, here Settings itself
            w.Focus();
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!vm.SettingsOpen, "the second Esc did not close Settings");

            // a question box: Shift+Enter starts a new line, Enter sends
            var input = InputBox(w);
            input.Focus();
            input.Text = "第一行";
            input.CaretIndex = input.Text.Length;
            Pump();
            w.KeyPress(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, null);
            Pump();
            Check(vm.Chat.Count == 0 && vm.InputText.Contains('\n'), $"Shift+Enter: {vm.Chat.Count} chat lines, '{vm.InputText}'");
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(vm.Chat.Count == 2 && vm.Chat[0].IsUser && vm.InputText.Length == 0, $"Enter did not send: {vm.Chat.Count} chat lines");
        });

        // the reader's rows: the page keys turn the page, F2 in the contents renames the current page, a number key runs that action
        Test("shortcuts_reader_page_keys_f2_and_number_keys_do_what_their_rows_say", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            PumpUntil(() => vm.Reader.HasPage && vm.Reader.MarksReady, "the demo page and its marks");
            Check(vm.Reader.PageCount > 1, $"the demo file has {vm.Reader.PageCount} page(s); the page keys need two");
            var page = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PageHost");
            page.Focus();
            Pump();
            foreach (var (key, physical, to) in new[] { (Key.PageDown, PhysicalKey.PageDown, 2), (Key.PageUp, PhysicalKey.PageUp, 1), (Key.Right, PhysicalKey.ArrowRight, 2), (Key.Left, PhysicalKey.ArrowLeft, 1) })
            {
                w.KeyPress(key, RawInputModifiers.None, physical, null);
                Pump();
                Check(vm.Reader.CurrentPage == to, $"{key} went to page {vm.Reader.CurrentPage}, not {to}");
            }

            var contents = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "ReaderContents");
            var rowButton = contents.GetVisualDescendants().OfType<Button>().First(b => b.DataContext is ReaderPageRow && b.IsEffectivelyVisible);
            rowButton.Focus();
            Pump();
            w.KeyPress(Key.F2, RawInputModifiers.None, PhysicalKey.F2, null);
            Pump();
            var current = vm.Reader.PageRows.Single(r => r.IsCurrent);
            Check(current.IsEditing, "F2 in the contents did not start renaming the current page");
            var box = contents.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ReaderPageNameBox" && t.DataContext == current);
            box.Focus();
            current.EditText = "not kept";
            Pump();
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!current.IsEditing && current.Name is null && vm.Reader.IsOpen, $"Esc in the page name: editing {current.IsEditing}, name '{current.Name}', reader open {vm.Reader.IsOpen}");

            vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
            w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderAsk").Focus();
            Pump();
            w.KeyPress(Key.D1, RawInputModifiers.None, PhysicalKey.Digit1, "1");
            PumpUntil(() => vm.Reader.Exchanges.Count == 1, "the action of key 1");
            Check(vm.Reader.Exchanges[0].ActionId == vm.Reader.QuickButtons[0].Id, "key 1 ran another action");
            vm.Reader.Close();
        });
    }

    private static TextBox NameBox(ShellWindow w) => w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ReaderActionName" && t.IsEffectivelyVisible);
}
