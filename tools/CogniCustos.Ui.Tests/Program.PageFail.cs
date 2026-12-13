using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 21, Y7: a page that cannot be drawn says one sentence; the other pages still show.</summary>
internal static partial class Program
{
    private static void PageFailTests()
    {
        Test("reader_page_that_cannot_be_drawn_says_one_sentence", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var expected = lang == Localizer.Chinese
                    ? "这一页画不出来。可以翻到别的页，或者换一个文件。"
                    : "This page could not be drawn. Try another page, or open a different file.";
                var stub = new QuickReader
                {
                    RenderHook = page => page switch
                    {
                        2 => null,
                        3 => throw new InvalidOperationException("FPDF_ERR_FORMAT"),
                        _ => new ReaderPageImage(new byte[40 * 40 * 4], 40, 40),
                    },
                };
                var vm = QuickReaderVm(stub);
                Check(vm.PageBitmap is not null && vm.Status.Length == 0, $"{lang}: page 1 did not show");

                vm.GoToPage(2);
                Check(vm.PageBitmap is null && vm.Status == expected, $"{lang}: page 2 says '{vm.Status}'");
                vm.GoToPage(3);
                Check(vm.PageBitmap is null && vm.Status == expected && !vm.Status.Contains("FPDF"), $"{lang}: page 3 says '{vm.Status}'");
                vm.GoToPage(4);
                Check(vm.PageBitmap is not null && vm.Status.Length == 0, $"{lang}: another page did not show after a failed one");
            }

            Localizer.SetLanguage(Localizer.Chinese);
        });
    }
}
