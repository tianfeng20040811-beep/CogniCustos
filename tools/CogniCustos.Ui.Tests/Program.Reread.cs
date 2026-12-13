using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 27, 10.8: 「重新认这一页」 shows on picture pages only, and says how it went.</summary>
internal static partial class Program
{
    private static void RereadTests()
    {
        Test("reread_page_shows_on_picture_pages_and_says_how_it_went", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var stub = new QuickReader { Pictures = true };
            stub.PicturePages.Add(2);
            var vm = QuickReaderVm(stub);
            Check(!vm.CanRereadPage, "a page with a text layer offers 重新认这一页");
            vm.GoToPage(2);
            Check(vm.CanRereadPage && vm.RereadPageText == "重新认这一页", "the picture page does not offer it");
            vm.RereadPageAsync().GetAwaiter().GetResult();
            Check(stub.Reread.SequenceEqual([2]) && vm.Notice == Localizer.Get("Reader.Ocr.Done"), $"notice '{vm.Notice}'");
            stub.RereadWorks = false;
            vm.RereadPageAsync().GetAwaiter().GetResult();
            Check(vm.Status == Localizer.Get("Reader.Ocr.Failed") && vm.CanRereadPage, $"status '{vm.Status}'");
            stub.Pictures = false;
            vm.GoToPage(3);
            vm.GoToPage(2);
            Check(!vm.CanRereadPage, "offered without a vision model");
        });
    }
}
