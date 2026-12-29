using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Documents;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// 12-07 (user test round 3): a PDF whose pages are only pictures. Import reads them with the local vision model, marks
/// them, cites the page; without a vision model the import says so; the reader's outline and a box use the same reading.
/// The PDF is drawn here from blocks of colour (made-up content); the "vision model" answers by script.
/// </summary>
internal static partial class SelfCheck
{
    private const string PictureWords = "期中模拟考 第一题：用例图里的参与者是什么？参与者是系统外部的角色。";

    /// <summary>A PDF of <paramref name="pages"/> pages, each one picture and no text layer.</summary>
    internal static void BuildPicturePdf(string path, int pages)
    {
        const int w = 120, h = 160;
        var bgra = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            var dark = (i / w) % 20 < 6 && i % w is > 10 and < 110;
            bgra[i * 4] = bgra[i * 4 + 1] = bgra[i * 4 + 2] = dark ? (byte)30 : (byte)245;
            bgra[i * 4 + 3] = 255;
        }

        var png = PngEncoder.FromBgra(w, h, bgra);
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        for (var p = 0; p < pages; p++)
            builder.AddPage(595, 842).AddPng(png, new UglyToad.PdfPig.Core.PdfRectangle(40, 40, 555, 802));
        File.WriteAllBytes(path, builder.Build());
    }

    /// <summary>Design 27, R52: a vision model that lets the check act while a page is read.</summary>
    private sealed class CountingVision(Action reading) : IVisionModel
    {
        public string Id => "check-vision";
        public bool IsAvailable => true;
        public VisionAvailability Probe() => VisionAvailability.Ready;
        public string ActiveModel => "qwen3-vl:2b";

        public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default)
        {
            reading();
            return Task.FromResult(PictureWords);
        }
    }

    /// <summary>
    /// Where a stored passage comes out: with the English interface each place has the English mark and no Chinese one, with the
    /// Chinese interface the mark as it is stored.
    /// </summary>
    private static List<(string Where, bool English, bool Chinese)> MarkAsShown(RuntimeShellDataSource source, string document, string question)
    {
        var was = PromptLanguage.Code;
        List<(string Where, string Text)> Read(string language)
        {
            PromptLanguage.Set(language);
            var asked = source.AskReplyAsync(question, new AskProgress()).GetAwaiter().GetResult();
            return
            [
                ("passages", string.Join("\n", source.KnowledgePassages(document).Passages.Select(p => p.Text))),
                ("search in the knowledge base", string.Join("\n", source.KnowledgeSearchAsync("参与者").GetAwaiter().GetResult().Select(r => r.Snippet))),
                ("search box", string.Join("\n", source.Search("系统外部").Where(r => r.Kind == SearchGroupKind.Material).Select(r => r.Detail))),
                ("answer", asked?.Answer ?? string.Empty),
                ("request record", string.Join("\n", source.SandboxRequests(1).SelectMany(r => r.Retrieved.Append(r.Answer)))),
                ("/search", source.AskReplyAsync("/search 参与者", new AskProgress()).GetAwaiter().GetResult()?.Answer ?? string.Empty),
            ];
        }

        try
        {
            var (english, chinese) = (Read("en-US"), Read("zh-CN"));
            return english.Zip(chinese, (e, c) => (e.Where,
                e.Text.Contains(ImagePageText.EnglishMark, StringComparison.Ordinal) && !e.Text.Contains(ImagePageText.Mark, StringComparison.Ordinal),
                c.Text.Contains(ImagePageText.Mark, StringComparison.Ordinal) && !c.Text.Contains(ImagePageText.EnglishMark, StringComparison.Ordinal))).ToList();
        }
        finally { PromptLanguage.Set(was); }
    }

    private static bool PicturePdfChecks(string root)
    {
        try
        {
            var folder = Path.Combine(root, "picture-pdf");
            Directory.CreateDirectory(folder);
            var pdf = Path.Combine(folder, "mock-exam-pictures.pdf");
            BuildPicturePdf(pdf, 3);
            var layer = MaterialReader.Read(pdf, folder);

            // with a vision model: read, marked, cited
            var runtime = CogniCustosRuntime.Create(Path.Combine(folder, "with"));
            runtime.ClassifyByModel = false;
            var said = "参与者是系统外部的角色。";
            runtime.AddModel(new ScriptModel((_, _) => "{\"action\":\"answer\",\"text\":\"" + said + "\"}"));
            runtime.Vision = new MadeUpVision(PictureWords);
            var source = new RuntimeShellDataSource(runtime);
            var steps = new List<KnowledgeReadProgress>();
            var preview = source.KnowledgeReadAsync([pdf], new DirectProgress<KnowledgeReadProgress>(steps.Add)).GetAwaiter().GetResult();
            var item = preview.Items.Single();
            var imported = source.KnowledgeImportAsync(preview.Id).GetAwaiter().GetResult();
            var id = long.Parse(imported.Imported.Single().DocumentId, System.Globalization.CultureInfo.InvariantCulture);
            var passages = runtime.KnowledgeStore!.PassagesOf(id).Passages;
            var marked = passages.Count > 0 && passages.All(p => ImagePageText.IsMarked(p.Text) || !p.Text.Contains("参与者"))
                         && passages.Any(p => ImagePageText.IsMarked(p.Text));
            var asked = source.AskReplyAsync("用例图里的参与者是什么？", new AskProgress()).GetAwaiter().GetResult();
            var cited = asked?.Sources.Any(s => s.Name == "mock-exam-pictures.pdf" && s.Page is >= 1 and <= 3) == true;
            // 12-24: the stored mark is Chinese; outside the Chinese interface the student reads it in English, everywhere it comes out
            said = ImagePageText.Mark + " 参与者是系统外部的角色。"; // a model copies the mark now and then
            var words = MarkAsShown(source, imported.Imported.Single().DocumentId, "用例图里的参与者是什么？");
            var markShown = words.Count == 6 && words.All(w => w.English && w.Chinese);
            if (!markShown) Console.WriteLine("  pictures problem: the mark, English / Chinese interface: " + string.Join(", ", words.Select(w => $"{w.Where} {w.English}/{w.Chinese}")));
            var progressed = steps.Any(s => s.FromPictures && s.Pages == 3);

            // without a vision model: not added, and it says a vision model would read it
            var bare = CogniCustosRuntime.Create(Path.Combine(folder, "without"));
            var noVision = new RuntimeShellDataSource(bare).KnowledgeReadAsync([pdf]).GetAwaiter().GetResult().Items.Single();

            // more picture pages than the limit: the first ones are read, the rest said
            var many = Path.Combine(folder, "many-pictures.pdf");
            BuildPicturePdf(many, ImagePageText.MaxPages + 2);
            var over = source.KnowledgeReadAsync([many]).GetAwaiter().GetResult().Items.Single();

            // the reader: the outline reads the pictures; a box without words is read from its picture first
            var reader = new RuntimeReaderService(runtime, runtime.Vision);
            var opened = reader.Open(pdf) is null;
            _ = reader.OutlineAsync().GetAwaiter().GetResult();
            var pageRead = ImagePageText.IsMarked(reader.PageText(2));
            _ = reader.AskTextAsync(1, 0.1, 0.1, 0.8, 0.5, "这一题问什么？").GetAwaiter().GetResult();
            var boxRead = reader.LastAskTrace is { RegionChars: > 0, RegionPngBytes: 0 };
            reader.Close();

            // design 27, R51-R53: progress page by page; a cancel keeps the pages read; "regenerate" reads only the rest
            var six = Path.Combine(folder, "six-pictures.pdf");
            BuildPicturePdf(six, 6);
            var calls = 0;
            using var stop = new CancellationTokenSource();
            runtime.Vision = new CountingVision(() =>
            {
                if (++calls == 2) stop.Cancel(); // the student presses 取消 while the second page is read
            });
            var again = new RuntimeReaderService(runtime, runtime.Vision);
            again.Open(six);
            var reports = new List<(int Done, int Total)>();
            var stopped = false;
            try { again.OutlineAsync(new DirectProgress<(int, int)>(reports.Add), stop.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { stopped = true; }
            var kept = again.PicturePagesRead;
            calls = 100;
            reports.Clear();
            _ = again.OutlineAsync(new DirectProgress<(int, int)>(reports.Add)).GetAwaiter().GetResult();
            var resumed = stopped && kept is 1 or 2 && again.PicturePagesRead == 6 && reports.Count > 0 && reports[0].Total == 6 - kept;
            var probed = SpinWait.SpinUntil(() => again.CanReadPictures, 3000);
            again.Close();

            // design 27, 10.2: opening reads the first 8 pages only; "read every page" reads the rest
            var twelve = Path.Combine(folder, "twelve-pictures.pdf");
            BuildPicturePdf(twelve, 12);
            calls = 100;
            var partial = new RuntimeReaderService(runtime, runtime.Vision);
            partial.Open(twelve);
            _ = partial.OutlineAsync().GetAwaiter().GetResult();
            var opening = (partial.PicturePagesRead, partial.PicturePagesLeft);
            partial.ReadAllPicturesAsync(null).GetAwaiter().GetResult();
            var everyPage = opening == (8, 4) && partial.PicturePagesRead == 12 && partial.PicturePagesLeft == 0;
            partial.Close();

            var ok = layer.Problem == MaterialProblem.NoText && layer.Pages.Count == 3
                     && item.Problem == KnowledgeImportProblem.None && item.ImagePages == "1–3" && item.ImageSkipped == 0 && item.EmptyPages.Count == 0
                     && marked && cited && markShown && progressed
                     && noVision is { Problem: KnowledgeImportProblem.NoText, NoVision: true }
                     && over.Problem == KnowledgeImportProblem.None && over.ImageSkipped == 2 && over.ImagePages == $"1–{ImagePageText.MaxPages}"
                     && opened && pageRead && boxRead && resumed && probed && everyPage;
            Console.WriteLine($"pictures : text layer {layer.Problem}/{layer.Pages.Count} pages, preview {item.Problem} pages '{item.ImagePages}', marked {marked}, cited {cited}, mark reads in the interface language {markShown}, progress {progressed}, "
                              + $"no vision {noVision.Problem}/{noVision.NoVision}, over the limit '{over.ImagePages}' skipped {over.ImageSkipped}, reader page {pageRead} box {boxRead}, cancel kept {kept} and regenerate went on {resumed}, can read boxes {probed}, opening read {opening.Item1} left {opening.Item2} then every page {everyPage}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"pictures : failed: {ex.Message}");
            return false;
        }
    }
}
