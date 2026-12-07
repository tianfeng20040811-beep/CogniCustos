using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 06, F10: a card made from a read piece offers to add that text to the knowledge base.</summary>
internal static partial class Program
{
    private static void CardRawTests()
    {
        Test("card_details_offer_to_add_the_read_text_to_the_knowledge_base", (vm, _) =>
        {
            var row = vm.Cards[1].Items[0];
            row.RawId = null;
            row.Command?.Execute(row);
            Check(vm.Dialog.IsOpen && vm.Dialog.Buttons.All(b => b.Text != Localizer.Get("Raw.FromCard")), "a card without a kept text offers it");
            vm.Dialog.CancelCommand.Execute(null);
            row.RawId = "raw-1";
            row.Command?.Execute(row);
            Check(vm.Dialog.Buttons.Any(b => b.Text == Localizer.Get("Raw.FromCard")), "the card does not offer its text");
            vm.Dialog.Buttons.First(b => b.Text == Localizer.Get("Raw.FromCard")).Command.Execute(null);
            Check(!vm.Dialog.IsOpen || vm.Dialog.Kind == DialogKind.RawMaterial || vm.Toast == Localizer.Get("Raw.Gone"),
                "the button did not open the text or say it is gone");
        });
    }
}
