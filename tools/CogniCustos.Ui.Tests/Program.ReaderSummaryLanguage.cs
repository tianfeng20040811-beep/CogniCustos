using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>G01: a made-up file whose summary pass is counted; it gives a summary, or only an excerpt.</summary>
internal sealed class SummaryCountingReader(bool excerpt) : IReaderService
{
    public int OutlineCalls;
    public string Title => "ABC123_L3.pdf";
    public int PageCount => 2;

    public string? Open(string path) => null;
    public ReaderPageImage Render(int page, int targetWidth) => new(new byte[40 * 40 * 4], 40, 40);
    public string PageText(int page) => $"Use case modelling part {page}";
    public string TextIn(int page, double x0, double y0, double x1, double y1) => string.Empty;

    public Task<ReaderOutline> OutlineAsync(CancellationToken ct = default)
    {
        OutlineCalls++;
        return Task.FromResult(new ReaderOutline($"made-up summary {OutlineCalls}", [], excerpt));
    }

    public Task<string> AskAsync(int page, double x0, double y0, double x1, double y1, string question, CancellationToken ct = default) =>
        Task.FromResult("answer");

    public void Close()
    {
    }
}

internal static partial class Program
{
    /// <summary>G01 (K5; design 27 §10 item 7): the summary's language against the interface's, with "regenerate" beside it.</summary>
    private static void ReaderSummaryLanguageTests()
    {
        Test("reader_summary_language_line_shows_when_the_interface_language_changes", (_, _) =>
        {
            try
            {
                Localizer.SetLanguage(Localizer.Chinese);
                var service = new SummaryCountingReader(excerpt: false);
                var vm = new ReaderViewModel(() => service) { LoadQuickActions = () => ReaderActionDefaults.Set().Actions };
                vm.OpenPreview("ABC123_L3.pdf");
                Pump();

                // ① same language: nothing shown
                Check(vm.HasSummary && !vm.SummaryLanguageDiffers, $"same language shows the line ({vm.Summary})");
                var summary = vm.Summary;
                var calls = service.OutlineCalls;

                // ② the interface becomes English: the line, filled from the English file; the summary and the count unchanged
                Localizer.SetLanguage(Localizer.English);
                vm.RefreshText();
                Check(vm.SummaryLanguageDiffers, "after switching to English the line is hidden");
                Check(vm.SummaryLanguageText == "The summary was written in Chinese.", $"the line is '{vm.SummaryLanguageText}'");
                Check(vm.Summary == summary && service.OutlineCalls == calls, "switching the language regenerated the summary");

                // switching back hides it
                Localizer.SetLanguage(Localizer.Chinese);
                vm.RefreshText();
                Check(!vm.SummaryLanguageDiffers, "switching back still shows the line");

                // Chinese interface over an English summary names the language from the Chinese file
                Localizer.SetLanguage(Localizer.English);
                vm.RefreshText();
                var regenerate = vm.RegenerateOutlineAsync();
                PumpUntil(() => regenerate.IsCompleted);
                Localizer.SetLanguage(Localizer.Chinese);
                vm.RefreshText();
                Check(vm.SummaryLanguageText == "概要是用英文写的。", $"the Chinese line is '{vm.SummaryLanguageText}'");

                // ③ regenerate: one more pass, written in the language now, so the line goes away
                calls = service.OutlineCalls;
                vm.RegenerateOutlineCommand.Execute(null);
                PumpUntil(() => service.OutlineCalls == calls + 1 && !vm.IsReading);
                Check(service.OutlineCalls == calls + 1, $"regenerate made {service.OutlineCalls - calls} passes");
                Check(!vm.SummaryLanguageDiffers && vm.Summary != summary, "after regenerating the line still shows");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("reader_summary_language_line_never_shows_for_an_excerpt", (_, _) =>
        {
            try
            {
                // ④ only an excerpt of the file (no model summary): it has no language to speak of
                Localizer.SetLanguage(Localizer.Chinese);
                var vm = new ReaderViewModel(() => new SummaryCountingReader(excerpt: true)) { LoadQuickActions = () => ReaderActionDefaults.Set().Actions };
                vm.OpenPreview("ABC123_L3.pdf");
                Pump();
                Localizer.SetLanguage(Localizer.English);
                vm.RefreshText();
                Check(vm.HasSummary && vm.SummaryMissing && !vm.SummaryLanguageDiffers, "an excerpt shows the summary-language line");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        // requirement 2: the shell's language switch reaches the page; the line and its button show and go in the window
        Test("reader_summary_language_line_follows_the_switch_in_the_window", (vm, w) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            var block = w.GetVisualDescendants().OfType<StackPanel>().First(p => p.Name == "ReaderSummaryLanguage");
            var button = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderSummaryLanguageRegenerate");
            var summary = vm.Reader.Summary;
            Check(vm.Reader.HasSummary && !block.IsEffectivelyVisible, "the line shows in the language the summary was written in");

            vm.SetLanguageCommand.Execute(Localizer.English);
            Pump();
            Check(block.IsEffectivelyVisible && button.IsEffectivelyVisible && button.IsEnabled,
                "after switching to English the line or its button is not shown");
            Check(block.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "The summary was written in Chinese."),
                "the window does not say 'The summary was written in Chinese.'");
            Check(Equals(button.Content, Localizer.Get("Reader.Regenerate")), $"the button reads '{button.Content}'");
            Check(vm.Reader.Summary == summary, "switching the language changed the summary by itself");

            button.Command!.Execute(button.CommandParameter);
            PumpUntil(() => !vm.Reader.IsReading && vm.Reader.Summary != summary);
            Pump();
            Check(!block.IsEffectivelyVisible, "after regenerating the line still shows");
            vm.Reader.Close();
        });
    }
}
