using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 27, R51–R53: a file without a text layer, read page by page from pictures until the test lets go.</summary>
internal sealed class PictureReader : IReaderService
{
    public bool Vision { get; set; } = true;
    public int Read { get; private set; }
    public int Passes { get; private set; }
    public TaskCompletionSource Release { get; set; } = new();
    public List<string> Ran { get; } = [];

    public string Title => "ABC123_L3.pdf";
    public int PageCount => 6;
    public bool CanReadPictures => Vision;
    public int PicturePagesRead => Read;
    public int Left { get; set; }
    public int PicturePagesLeft => Left;

    public Task ReadAllPicturesAsync(IProgress<(int Done, int Total)>? progress, CancellationToken ct = default)
    {
        progress?.Report((0, Left));
        Read += Left;
        Left = 0;
        return Task.CompletedTask;
    }
    public string? Open(string path) => null;
    public ReaderPageImage Render(int page, int targetWidth) => new(new byte[40 * 40 * 4], 40, 40);
    public string PageText(int page) => string.Empty;
    public string TextIn(int page, double x0, double y0, double x1, double y1) => string.Empty;
    public Task<ReaderOutline> OutlineAsync(CancellationToken ct = default) => Task.FromResult(new ReaderOutline("", [])); // OpenPreview

    public async Task<ReaderOutline> OutlineAsync(IProgress<(int Done, int Total)>? pictures, CancellationToken ct = default)
    {
        Passes++;
        var total = PageCount - Read;
        pictures?.Report((0, total));
        Read += 2; // two pages read, then it waits on the third
        pictures?.Report((2, total));
        await Release.Task.WaitAsync(ct);
        Read = PageCount;
        return new ReaderOutline("A made-up summary of the scanned lecture.", []);
    }

    public Task<string> AskAsync(int page, double x0, double y0, double x1, double y1, string question, CancellationToken ct = default) =>
        Task.FromResult("answer");

    public Task<ReaderActionResult> RunActionAsync(int page, double x0, double y0, double x1, double y1, string actionId, CancellationToken ct = default)
    {
        Ran.Add(actionId);
        return Task.FromResult(new ReaderActionResult(ReaderActionStatus.Ok, "result", "", "", 0, 0));
    }

    public void Close()
    {
    }
}

/// <summary>12-07 (user test round 3): picture-only PDFs in the import preview.</summary>
internal static partial class Program
{
    private static void PicturePdfTests()
    {
        Test("picture_pdf_preview_says_pages_read_from_pictures_and_the_limit", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var row = new KnowledgeImportRow(@"C:\made-up\mock.pdf")
                {
                    Item = new KnowledgeImportItem(@"C:\made-up\mock.pdf", "mock.pdf", KnowledgeImportProblem.None, 32, 40, [], false, false,
                        ImagePages: "1–30", ImageSkipped: 2),
                };
                Check(row.HasNotes && row.Notes.Contains("1–30") && row.Notes.Contains(lang == Localizer.Chinese ? "识图" : "read from pictures") && row.Notes.Contains("2"), $"{lang}: the notes are '{row.Notes}'");
                Check(!row.Failed, $"{lang}: a file read from pictures shows as failed");
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("picture_pdf_without_a_vision_model_says_one_would_read_it", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var item = new KnowledgeImportItem(@"C:\made-up\mock.pdf", "mock.pdf", KnowledgeImportProblem.NoText, 0, 0, [], false, false);
                var plain = new KnowledgeImportRow(item.Path) { Item = item };
                var missing = new KnowledgeImportRow(item.Path) { Item = item with { NoVision = true } };
                Check(plain.FailureText == Localizer.Get("Import.Problem.NoText"), $"{lang}: a text file without text got '{plain.FailureText}'");
                Check(missing.FailureText.StartsWith(Localizer.Get("Import.Problem.NoText"), StringComparison.Ordinal)
                      && missing.FailureText.EndsWith(Localizer.Get("Import.Problem.NoVision"), StringComparison.Ordinal),
                    $"{lang}: without a vision model it says '{missing.FailureText}'");
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("picture_pdf_reading_progress_names_pictures_and_cancel", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var text = string.Format(Localizer.Get("Import.Reading.Picture"), 2, 3);
            Check(text.Contains("图片") && text.Contains("2 / 3") && text.Contains("取消"), $"the progress says '{text}'");
            Localizer.SetLanguage(Localizer.English);
        });

        Test("picture_reader_shows_progress_cancel_keeps_pages_and_regenerate_goes_on", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var stub = new PictureReader();
                var vm = new ReaderViewModel(() => stub) { LoadQuickActions = () => ReaderActionDefaults.Set().Actions };
                vm.OpenPreview("ABC123_L3.pdf");
                var pass = vm.ReadOutlineAsync();
                PumpUntil(() => vm.IsReadingPictures && vm.PicturesReadingText.Contains("3"));
                Check(vm.IsReadingPictures, $"{lang}: no progress while pages are read from pictures");
                Check(vm.OutlineHint == string.Format(Localizer.Get("Reader.Pictures.Reading"), 3, 6), $"{lang}: the title says '{vm.OutlineHint}'");
                Check(vm.CancelReadingCommand.CanExecute(null), $"{lang}: 取消 cannot be pressed");

                vm.CancelReadingCommand.Execute(null);
                PumpUntil(() => pass.IsCompleted);
                Pump();
                Check(!vm.IsReading && !vm.IsReadingPictures, $"{lang}: still reading after 取消");
                Check(vm.SummaryMissing && vm.SummaryMissingText == string.Format(Localizer.Get("Reader.Pictures.Stopped"), 2),
                    $"{lang}: after 取消 the summary place says '{vm.SummaryMissingText}' (shown {vm.SummaryMissing})");
                Check(vm.OutlineHint == Localizer.Get("Reader.Contents"), $"{lang}: the title after 取消 is '{vm.OutlineHint}'");

                stub.Release.SetResult();
                var again = vm.RegenerateOutlineAsync();
                PumpUntil(() => again.IsCompleted);
                Pump();
                Check(stub.Passes == 2 && vm.HasSummary && !vm.SummaryMissing, $"{lang}: regenerate gave passes {stub.Passes}, summary '{vm.Summary}'");
                vm.Close();
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("picture_reader_says_the_summary_saw_the_first_pages_and_reads_every_page_on_request", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var stub = new PictureReader { Left = 4 };
                stub.Release.SetResult();
                var vm = new ReaderViewModel(() => stub) { LoadQuickActions = () => ReaderActionDefaults.Set().Actions };
                vm.OpenPreview("ABC123_L3.pdf");
                var pass = vm.ReadOutlineAsync();
                PumpUntil(() => pass.IsCompleted);
                Pump();
                Check(vm.ShowPicturesPartial && vm.PicturesPartialText == string.Format(Localizer.Get("Reader.Pictures.Partial"), stub.Read),
                    $"{lang}: the note shows {vm.ShowPicturesPartial}, says '{vm.PicturesPartialText}'");
                var all = vm.ReadAllPicturesAsync();
                PumpUntil(() => all.IsCompleted);
                Pump();
                Check(!vm.ShowPicturesPartial && stub.Left == 0 && vm.HasSummary, $"{lang}: after reading every page the note still shows ({stub.Left} left)");
                vm.Close();
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("picture_box_runs_a_quick_action_when_the_vision_model_can_read_it", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var stub = new PictureReader { Release = new TaskCompletionSource() };
                stub.Release.SetResult();
                var vm = new ReaderViewModel(() => stub) { LoadQuickActions = () => ReaderActionDefaults.Set().Actions };
                vm.OpenPreview("ABC123_L3.pdf");

                vm.SelectRectangle(0.1, 0.1, 0.5, 0.4);
                Check(vm.CanRunQuick && vm.CanReadBoxPicture, $"{lang}: a picture box cannot run a quick action");
                Check(vm.SelectionLabel == Localizer.Get("Reader.SelectionPictureRead"), $"{lang}: the row says '{vm.SelectionLabel}'");

                vm.SelectRectangle(0.1, 0.1, 0.12, 0.12); // 0.04% of the page
                Check(!vm.CanRunQuick && vm.SelectionLabel == Localizer.Get("Reader.SelectionPicture"),
                    $"{lang}: a tiny picture box can run ({vm.CanRunQuick}) or says '{vm.SelectionLabel}'");

                stub.Vision = false;
                vm.SelectRectangle(0.1, 0.1, 0.5, 0.4);
                Check(!vm.CanRunQuick && vm.SelectionLabel.EndsWith(Localizer.Get("Import.Problem.NoVision"), StringComparison.Ordinal),
                    $"{lang}: without a vision model the row says '{vm.SelectionLabel}'");
                vm.Close();
            }

            Localizer.SetLanguage(Localizer.English);
        });
    }
}
