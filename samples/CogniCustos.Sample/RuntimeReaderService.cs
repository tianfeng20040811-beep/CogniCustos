using CogniCustos.Core;
using CogniCustos.Documents;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// The reader, backed by the real thing: PDFium for the pages, PdfPig for the words, and the
/// runtime's models for the commentary.
///
/// This is the only place where "a file on disk" meets "a page on screen". It lives in the
/// sample (not in the UI) for the same reason the shell's data source does: the sandbox must
/// stay runnable without a PDF engine or a model.
/// </summary>
public sealed class RuntimeReaderService : IReaderService
{
    private readonly CogniCustosRuntime _runtime;
    private readonly DocLecture _lecture;
    private readonly CogniCustos.Contracts.IVisionModel? _vision;
    private readonly Action<string>? _log;

    private DocumentBook? _book;
    private string _title = string.Empty;

    /// <summary>12-07: pages of a file without a text layer, as the vision model read them for the outline (marked).</summary>
    /// Design 27, R52: filled page by page as they are read (off the UI thread), so a cancel keeps them.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> _pictureText = new();

    /// <summary>Design 27, R52: the file has no text layer at all (judged on the text layer only, once per file).</summary>
    private bool _noTextLayer;

    /// <summary>Design 27, R53: the local vision model answered when the file was opened.</summary>
    private volatile bool _canReadPictures;

    public bool CanReadPictures => _canReadPictures;

    public int PicturePagesRead => _pictureText.Count;

    // design 27, 10.8: the picture text kept on this computer, by the chosen file's SHA-256
    private string _originalPath = string.Empty;
    private Task<string?>? _ocrKey;

    /// <summary>10.8: the cache's key, worked out once per file off the UI thread; its pages fill in what is not read yet.</summary>
    private async Task<string?> OcrKeyAsync()
    {
        if (_book is null || _originalPath.Length == 0) return null;
        var key = await (_ocrKey ??= Task.Run(() =>
        {
            try
            {
                return (string?)ReaderOcrStore.KeyOf(_originalPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        })).ConfigureAwait(false);
        if (key is null || _book is not { } book) return key;
        foreach (var (page, kept) in ReaderOcrStore.Load(_runtime.Root, key))
            if (page <= book.PageCount && string.IsNullOrWhiteSpace(book.Text(page))) _pictureText.TryAdd(page, kept.Text);
        return key;
    }

    /// <summary>10.8: a page as it is read: in memory, and kept for the next time the file opens, with the reader that read it.</summary>
    private void Keep(string? key, int page, string text, string model)
    {
        _pictureText[page] = text;
        if (key is null) return;
        try
        {
            ReaderOcrStore.Save(_runtime.Root, key, page, text, model);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.Invoke("reader: picture text not kept: " + ex.Message);
        }
    }

    /// <summary>10.8: a page without a text layer (the 「重新认这一页」 button shows on it).</summary>
    public bool IsPicturePage(int page) => _book is { } book && page >= 1 && page <= book.PageCount && string.IsNullOrWhiteSpace(book.Text(page));

    /// <summary>10.8: 「重新认这一页」: the kept text goes and the picture is read again. True when new text came.</summary>
    public async Task<bool> RereadPictureAsync(int page, CancellationToken ct = default)
    {
        if (_book is not { } book || !IsPicturePage(page)) return false;
        var key = await OcrKeyAsync().ConfigureAwait(false);
        var png = book.Render(page).ToPng();
        var reading = await _runtime.ReadPagePictureAsync(png, ct).ConfigureAwait(false);
        if (reading.Outcome != ImageReadOutcome.Read || string.IsNullOrWhiteSpace(reading.Text)) return false;
        Keep(key, page, ImagePageText.Mark + " " + reading.Text.Trim(), reading.Model);
        return true;
    }

    /// <summary>Design 27, R10: names from the page text (a picture page's read text); the student's own names never go in.</summary>
    public async Task<IReadOnlyList<(int Page, string Name)>?> SuggestPageNamesAsync(IReadOnlyList<int> pages, CancellationToken ct = default)
    {
        if (_book is null) return [];
        var texts = pages.Where(p => p >= 1 && p <= _book.PageCount).Select(p => (p, ImagePageText.Unmarked(PageTextOf(p)))).ToList();
        var names = await _lecture.NamePagesAsync(_title, texts, ct).ConfigureAwait(false);
        return names?.Select(n => (n.Page, n.Title)).ToList();
    }

    /// <summary>Design 27, 10.2: picture pages not read yet that "read every page" would still read (up to the limit).</summary>
    public int PicturePagesLeft => !_noTextLayer || _book is null
        ? 0
        : Math.Min(ImagePageText.MaxPages - _pictureText.Count,
            Enumerable.Range(1, _book.PageCount).Count(p => !_pictureText.ContainsKey(p) && string.IsNullOrWhiteSpace(_book.Text(p))));

    /// <summary>Design 27, 10.2: "把整份都认出来": the rest of the pages, up to ImagePageText.MaxPages in all, with progress.</summary>
    public async Task ReadAllPicturesAsync(IProgress<(int Done, int Total)>? progress, CancellationToken ct = default)
    {
        if (_book is null || !_noTextLayer) return;
        var key = await OcrKeyAsync().ConfigureAwait(false); // 10.8
        var texts = Enumerable.Range(1, _book.PageCount).Select(p => _pictureText.GetValueOrDefault(p, _book.Text(p))).ToList();
        var model = string.Empty;
        var read = await ImagePageText.FillAsync(_book.Path, _runtime.Root, texts, (png, c) => ReadPageAsync(png, m => model = m, c),
            progress, ct, alreadyRead: _pictureText.Count, pageRead: (page, text) => Keep(key, page, text, model)).ConfigureAwait(false);
        _log?.Invoke($"reader: read every page: {read.ImagePages.Count} more pages, {_pictureText.Count} in all");
    }

    /// <summary>A page's text: its text layer, else what was read from its picture.</summary>
    private string PageTextOf(int page)
    {
        var text = _book?.Text(page) ?? string.Empty;
        return string.IsNullOrWhiteSpace(text) ? _pictureText.GetValueOrDefault(page, string.Empty) : text;
    }

    /// <summary>12-07: the text in a box without a text layer, read from its picture (marked); empty when nothing was read.</summary>
    private async Task<string> BoxFromPictureAsync(int page, double x0, double y0, double x1, double y1, CancellationToken ct)
    {
        if (_book is null || _runtime.ProbePagePictures() != CogniCustos.Contracts.VisionAvailability.Ready) return string.Empty;
        var reading = await _runtime.ReadPagePictureAsync(ImagePageText.BoxPicture(_book, page, x0, y0, x1, y1), ct).ConfigureAwait(false);
        _log?.Invoke($"reader: box on page {page} read from its picture: {reading.Outcome}, {reading.Text.Length} chars");
        return reading.Ok ? ImagePageText.Mark + " " + reading.Text.Trim() : string.Empty;
    }

    /// <summary>A page for <see cref="ImagePageText.FillAsync"/>: read as a page (not as a chat picture), telling which reader read it.</summary>
    private async Task<ImageReading> ReadPageAsync(byte[] png, Action<string> readBy, CancellationToken ct)
    {
        var reading = await _runtime.ReadPagePictureAsync(png, ct).ConfigureAwait(false);
        readBy(reading.Model);
        return reading;
    }

    public RuntimeReaderService(CogniCustosRuntime runtime, CogniCustos.Contracts.IVisionModel? vision = null,
        Action<string>? log = null)
    {
        _runtime = runtime;
        _vision = vision;
        _log = log;
        _lecture = new DocLecture(runtime.Models, vision, log);
        // design 14, R22: quick actions carry the AI-notes guidance box; typed questions do not read it
        _lecture.Guidance = () => (runtime.Sandbox as SandboxStore)?.Latest(SandboxStore.GuidanceSection)?.Text ?? string.Empty;
    }

    public string Title => _title;

    public int PageCount => _book?.PageCount ?? 0;

    public string? Open(string path)
    {
        Close();

        var opened = DocumentOpener.TryOpen(path, _runtime.Root, out var message, _log);
        if (opened is null) return message;

        _book = opened.Book;
        _originalPath = opened.OriginalPath; // 10.8: the cache's key is the chosen file's
        _ocrKey = null;
        // show the name the user picked, not the converted PDF's name
        _title = Path.GetFileName(opened.OriginalPath);
        // design 27, R53: asked once per file, off the UI thread (the probe may wait up to 2 seconds for Ollama)
        var book = _book;
        _ = Task.Run(() =>
        {
            var ready = _runtime.ProbePagePictures() == CogniCustos.Contracts.VisionAvailability.Ready;
            if (ReferenceEquals(book, _book)) _canReadPictures = ready;
        });
        return null;
    }

    public ReaderPageImage? Render(int page, int targetWidth)
    {
        if (_book is null) return null;
        var rendered = _book.Render(page, targetWidth);
        return new ReaderPageImage(rendered.Bgra, rendered.Width, rendered.Height);
    }

    public string PageText(int page) => PageTextOf(page);

    /// <summary>Design 27, R2: the first meaningful line of a page, at most 80 characters (picture text without its mark).</summary>
    public string PageHead(int page)
    {
        var line = DocLecture.FirstMeaningfulLine(ImagePageText.Unmarked(PageTextOf(page)));
        return line.Length > 80 ? line[..80] + "…" : line;
    }

    public string TextIn(int page, double x0, double y0, double x1, double y1) =>
        _book?.TextIn(page, x0, y0, x1, y1) ?? string.Empty;

    public Task<ReaderOutline> OutlineAsync(CancellationToken ct = default) => OutlineAsync(null, ct);

    public async Task<ReaderOutline> OutlineAsync(IProgress<(int Done, int Total)>? pictures, CancellationToken ct = default)
    {
        if (_book is null) return new ReaderOutline(string.Empty, []);

        // one pass over the text layer; no model sees more than a few hundred chars per page
        var texts = new List<string>(_book.PageCount);
        for (var page = 1; page <= _book.PageCount; page++)
        {
            ct.ThrowIfCancellationRequested();
            texts.Add(_book.Text(page));
        }

        // 12-07: a file without any text layer (a scan, screenshots saved as PDF): the summary and contents come from its
        // pictures, read by the local vision model (at most ImagePageText.MaxPages pages)
        _noTextLayer = texts.All(string.IsNullOrWhiteSpace);
        // design 27, 10.8: pages read on an earlier opening come from the kept file, even without the vision model now
        var key = _noTextLayer ? await OcrKeyAsync().ConfigureAwait(false) : null;
        // 12-16 ruling: the built-in text reader counts as well as the vision model in Ollama (asked once: Ollama may take 2 s)
        var canRead = _noTextLayer && _runtime.ProbePagePictures() == CogniCustos.Contracts.VisionAvailability.Ready;
        if (_noTextLayer && _pictureText.Count > 0 && !canRead)
            texts = texts.Select((text, i) => ImagePageText.Unmarked(_pictureText.GetValueOrDefault(i + 1, text))).ToList();
        if (canRead)
        {
            // design 27, R52: "regenerate" after a cancel starts where it stopped: the pages read before come in filled
            // and count against the limit; 10.2: opening reads only the first ImagePageText.OpeningPages pages
            var known = texts.Select((text, i) => _pictureText.GetValueOrDefault(i + 1, text)).ToList();
            var model = string.Empty;
            var read = await ImagePageText.FillAsync(_book.Path, _runtime.Root, known, (png, c) => ReadPageAsync(png, m => model = m, c),
                    pictures, ct, alreadyRead: _pictureText.Count, pageRead: (page, text) => Keep(key, page, text, model),
                    limit: Math.Max(ImagePageText.OpeningPages, _pictureText.Count))
                .ConfigureAwait(false);
            // the contents take a page's first line as its title: no mark there (the reader labels an excerpt anyway)
            texts = read.Pages.Select(ImagePageText.Unmarked).ToList();
            _log?.Invoke($"reader: {read.ImagePages.Count} pages read from pictures for the outline, {read.Skipped} over the limit");
        }

        // design 27, R9: the summary only; the contents are page numbers the student names
        var outline = await _lecture.OutlineAsync(_title, texts, withSections: false, ct).ConfigureAwait(false);
        return new ReaderOutline(outline.Summary,
            outline.Sections.Select(s => new ReaderSection(s.Page, s.Title)).ToList(), Excerpt: outline.Source == "fallback");
    }

    public async Task<string> AskAsync(int page, double x0, double y0, double x1, double y1,
        string question, CancellationToken ct = default)
    {
        if (_book is null) return string.Empty;

        var regionText = _book.TextIn(page, x0, y0, x1, y1);

        // A box smaller than this is a stray click, not a question about a picture. Sending a
        // one-pixel crop to the vision model used to produce a confident answer about nothing.
        var area = Math.Abs(x1 - x0) * Math.Abs(y1 - y0);
        var hasBox = area >= 0.0025;   // a quarter of a percent of the page

        // No words under a real box means it is a picture (a chart, a scanned slide). Render the
        // page once at reading resolution and hand the cropped pixels to the vision model.
        byte[]? regionPng = null;
        // 12-16 ruling: the built-in text reader reads the box too, so this no longer waits for Ollama; a box it finds no words
        // in (a chart) still goes as a picture only to the vision model
        if (hasBox && string.IsNullOrWhiteSpace(regionText) && _runtime.ProbePagePictures() == CogniCustos.Contracts.VisionAvailability.Ready)
        {
            // 12-07: first read the words in the picture and ask with them; only a picture without words (a chart) goes as a picture
            regionText = await BoxFromPictureAsync(page, x0, y0, x1, y1, ct).ConfigureAwait(false);
            if (regionText.Length == 0 && _vision is { IsAvailable: true })
            {
                var full = _book.Render(page, 1600);
                regionPng = full.Crop(x0, y0, x1, y1).ToPng();
            }
        }

        LastAskTrace = new AskTrace(page, regionText.Length, hasBox, regionPng?.Length ?? 0);

        var ask = new DocQuestion(_title, page, PageTextOf(page), regionText, question, hasBox);
        return await _lecture.AskAsync(ask, regionPng, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Design 14, 6.9: one quick action on the boxed text. The action, its form and the reading preferences are read
    /// from the settings file here; the reader hands over only the id.
    /// </summary>
    public Task<ReaderActionResult> RunActionAsync(int page, double x0, double y0, double x1, double y1,
        string actionId, CancellationToken ct = default) =>
        RunActionAsync(page, x0, y0, x1, y1, actionId, null, ct);

    /// <summary>
    /// Design 27, R80–R82: a map in the language chosen on its canvas (null: the stored choice, else the answer-language
    /// rule). A Chinese or English map that comes back in the other language is asked for once more; still wrong, it is
    /// kept with a note.
    /// </summary>
    public async Task<ReaderActionResult> RunActionAsync(int page, double x0, double y0, double x1, double y1,
        string actionId, string? mapLanguage, CancellationToken ct = default)
    {
        if (_book is null)
            return new ReaderActionResult(ReaderActionStatus.Failed, string.Empty,
                PromptLanguage.L("没有打开的文件。", "No file is open."), string.Empty, 0, 0);
        var settings = SettingsStore.Load(_runtime.SettingsPath).Reader;
        if (ReaderActionRules.Find(settings, actionId) is not { } action)
            return new ReaderActionResult(ReaderActionStatus.Missing, string.Empty, string.Empty, string.Empty, 0, 0);

        var region = _book.TextIn(page, x0, y0, x1, y1);
        // 12-07: a box on a picture-only page: its words read from the picture
        if (string.IsNullOrWhiteSpace(region) && Math.Abs(x1 - x0) * Math.Abs(y1 - y0) >= 0.0025)
            region = await BoxFromPictureAsync(page, x0, y0, x1, y1, ct).ConfigureAwait(false);
        var pageText = PageTextOf(page);
        var language = action.Form == ReaderActionCatalog.FormMap
            ? ReadingPrefs.MapLanguageOf(mapLanguage) ?? ReadingPrefs.MapLanguageOf(settings?.MapLanguage)
            : null;
        var request = new DocActionRequest(_title, page, pageText, region, action.Id, action.CustomInstruction, action.Form,
            ReadingPrefs.From(settings), language);
        var started = DateTimeOffset.Now;
        var result = await _lecture.RunActionAsync(request, ct).ConfigureAwait(false);
        // 12-10 ruling: "both" is checked too (its nodes are Chinese with the English term in brackets); Chinese or both
        // still wrong after the retry offers the translate button besides M3's note
        if (language is not null && result.Status == DocActionStatus.Ok
            && ReaderPromptRules.MostlyChinese(result.Text) != (language != ReadingPrefs.English))
        {
            var again = await _lecture.RunActionAsync(request, ct).ConfigureAwait(false);
            if (again.Status == DocActionStatus.Ok) result = again;
            if (ReaderPromptRules.MostlyChinese(result.Text) != (language != ReadingPrefs.English))
            {
                var wrong = PromptLanguage.L("模型没有按选的语言写。", "The model did not write in the chosen language.");
                result = result with
                {
                    Note = result.Note.Length > 0 ? result.Note + " " + wrong : wrong,
                    TranslateTo = language == ReadingPrefs.English ? null : language == ReadingPrefs.Both ? "both" : "zh",
                };
            }
        }
        var withPage = action.Form != ReaderActionCatalog.FormMap
                       && (ReaderActionCatalog.Find(action.Id)?.PageContext ?? true)
                       && region.Trim().Length < DocLecture.ActionPageContextBelow;
        LastActionTrace = new ActionTrace(page, result.SelectionChars, result.UsedChars, withPage ? Math.Min(pageText.Length, DocLecture.ActionPageChars) : 0,
            action.Form, result.ModelId, (long)(DateTimeOffset.Now - started).TotalMilliseconds);
        var status = result.Status switch
        {
            DocActionStatus.Ok => ReaderActionStatus.Ok,
            DocActionStatus.Empty => ReaderActionStatus.Empty,
            DocActionStatus.NoModel => ReaderActionStatus.NoModel,
            DocActionStatus.Refused => ReaderActionStatus.Refused,
            DocActionStatus.TooShort => ReaderActionStatus.TooShort,
            DocActionStatus.NoText => ReaderActionStatus.NoText,
            _ => ReaderActionStatus.Failed,
        };
        var served = _runtime.Models.All.FirstOrDefault(m => m.Id == result.ModelId);
        return new ReaderActionResult(status, result.Text, result.Message, result.Note, result.SelectionChars, result.UsedChars,
            Cloud: served is not null && !OnDevice.Is(served), ModelId: result.ModelId ?? string.Empty, TranslateTo: result.TranslateTo ?? string.Empty,
            HiddenNumbers: result.HiddenNumbers);
    }

    /// <summary>
    /// Design 27, R29: a local reasoning model, the one that answered first; a result that came from a cloud model is looked
    /// up with that model through the usual checks. R23: the box and this page's text (a picture page's read text).
    /// </summary>
    public async Task<ReaderEvidenceResult?> EvidenceAsync(int page, double x0, double y0, double x1, double y1,
        IReadOnlyList<string> points, string modelId, bool cloud, TimeSpan limit, CancellationToken ct = default)
    {
        if (_book is null) return null;
        var local = _runtime.Models.All.Where(m => m.IsAvailable && m.Role == CogniCustos.Contracts.ModelRole.Reasoning && OnDevice.Is(m)).ToList();
        var provider = cloud
            ? _runtime.Models.All.FirstOrDefault(m => m.Id == modelId)
            : local.FirstOrDefault(m => m.Id == modelId) ?? local.FirstOrDefault();
        var box = _book.TextIn(page, x0, y0, x1, y1);
        var pageText = ImagePageText.Unmarked(PageTextOf(page));
        var run = await _lecture.EvidenceAsync(page, points, pageText, box, provider, limit, ct).ConfigureAwait(false);
        return new ReaderEvidenceResult(
            run.Points.Select(p => new ReaderEvidencePoint(p.Index, p.Text, p.State switch
            {
                EvidenceState.Found => ReaderEvidenceStates.Found,
                EvidenceState.NotFound => ReaderEvidenceStates.NotFound,
                EvidenceState.Repeated => ReaderEvidenceStates.Repeated,
                _ => ReaderEvidenceStates.NotAsked,
            }, p.Quote)).ToList(),
            run.Outcome switch
            {
                EvidenceOutcome.Checked => ReaderEvidenceOutcomes.Checked,
                EvidenceOutcome.Partial => ReaderEvidenceOutcomes.Partial,
                _ => ReaderEvidenceOutcomes.NotChecked,
            },
            run.Extra, run.TimedOut, _pictureText.ContainsKey(page), NoModel: provider is null or StandbyModelProvider);
    }

    /// <summary>
    /// Design 33, R13–R18: the node's points, from the box (or the page) with the model that answered when it is local,
    /// else the first local one; a cloud result's model goes through the usual checks (27 R29).
    /// </summary>
    public async Task<ReaderNodeResult?> NodePointsAsync(ReaderNodeRequest request, TimeSpan limit, CancellationToken ct = default)
    {
        if (_book is null) return null;
        var local = _runtime.Models.All.Where(m => m.IsAvailable && m.Role == CogniCustos.Contracts.ModelRole.Reasoning && OnDevice.Is(m)).ToList();
        var provider = request.Cloud
            ? _runtime.Models.All.FirstOrDefault(m => m.Id == request.ModelId)
            : local.FirstOrDefault(m => m.Id == request.ModelId) ?? local.FirstOrDefault();
        var pageText = ImagePageText.Unmarked(PageTextOf(request.Page));
        var run = await _lecture.NodePointsAsync(Title, request.Page, request.Path, pageText, request.Excerpt, provider, limit, ct).ConfigureAwait(false);
        LastNodeCalls = run.Calls;
        return new ReaderNodeResult(run.Status switch
            {
                NodePointsStatus.Ok => ReaderNodeStatuses.Ok,
                NodePointsStatus.Empty => ReaderNodeStatuses.Empty,
                NodePointsStatus.TimedOut => ReaderNodeStatuses.TimedOut,
                _ => ReaderNodeStatuses.Failed,
            },
            run.Points.Select(p => new ReaderNodePoint(p.Text, p.Quote, p.Found)).ToList(), run.Message, run.LanguageOff);
    }

    /// <summary>Model calls of the last node card, for the command line.</summary>
    public int LastNodeCalls { get; private set; }

    /// <summary>The last quick action, for the command line.</summary>
    public ActionTrace? LastActionTrace { get; private set; }

    public sealed record ActionTrace(int Page, int SelectionChars, int UsedChars, int PageChars, string Form, string ModelId, long Milliseconds);

    /// <summary>One review key point from the explanation, or null when no model can write one.</summary>
    public Task<string?> KeyPointAsync(string question, string answer, CancellationToken ct = default) =>
        _lecture.KeyPointAsync(question, answer, ct);

    /// <summary>What the last question looked like, for the diagnostics and the test-run sheet.</summary>
    public AskTrace LastAskTrace { get; private set; } = new(0, 0, false, 0);

    public sealed record AskTrace(int Page, int RegionChars, bool HadBox, int RegionPngBytes);

    /// <summary>See the exact prompt a question sends (system, user).</summary>
    public void TracePrompts(Action<string, string> trace) => _lecture.PromptTrace = trace;

    public void Close()
    {
        _book?.Dispose();
        _book = null;
        _title = string.Empty;
        _pictureText.Clear();
        _originalPath = string.Empty;
        _ocrKey = null;
        _noTextLayer = false;
        _canReadPictures = false;
    }
}
