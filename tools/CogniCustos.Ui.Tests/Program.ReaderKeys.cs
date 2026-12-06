using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 14, R6 (P3) and design 08, F-A5.</summary>
internal static partial class Program
{
    private static void ReaderKeyTests()
    {
        Test("number_keys_run_quick_actions_only_with_a_selection_and_no_text_focus", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            w.Focus();
            w.KeyPress(Key.D2, RawInputModifiers.None, PhysicalKey.Digit2, "2");
            Pump();
            Check(vm.Reader.Exchanges.Count == 0, "a key ran an action without a box");
            vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
            var question = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "ReaderQuestion");
            question.Focus();
            Pump();
            w.KeyPress(Key.D2, RawInputModifiers.None, PhysicalKey.Digit2, "2");
            Pump();
            Check(vm.Reader.Exchanges.Count == 0, "a key in the question box ran an action");
            w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderClear").Focus();
            Pump();
            // Ctrl+2 already switches pages; a modifier means "not a quick action"
            w.KeyPress(Key.D2, RawInputModifiers.Shift, PhysicalKey.Digit2, "@");
            Pump();
            Check(vm.Reader.Exchanges.Count == 0, "Shift+2 ran an action");
            w.KeyPress(Key.D2, RawInputModifiers.None, PhysicalKey.Digit2, "2");
            PumpUntil(() => vm.Reader.Exchanges.Count == 1, "the action of key 2");
            Check(vm.Reader.Exchanges[0].ActionId == vm.Reader.QuickButtons[1].Id, "key 2 ran another action");
            Check(vm.Reader.QuickButtons[1].Tip.Contains('2'), "the tip does not name the key");
            vm.Reader.Close();
        });

        Test("settings_shows_the_product_name_and_version", (vm, w) =>
        {
            vm.ToggleSettingsCommand.Execute(null);
            Pump();
            var product = w.GetVisualDescendants().OfType<StackPanel>().First(s => s.Name == "SettingsProduct");
            Check(product.IsEffectivelyVisible && product.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "CogniCustos"), "no product line");
            vm.Settings.Storage.SetCurrent(@"C:\data", "1.0.14");
            Check(vm.Settings.Storage.ProductVersion == "v1.0.14", vm.Settings.Storage.ProductVersion);
            vm.Settings.Storage.SetCurrent(@"C:\data", "");
            Check(!vm.Settings.Storage.HasProductVersion, "an empty version is shown");
        });
    }
}
