using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One question and the answer the lecture gave, kept in the reader's log. The answer can be
/// kept on the review sheet; the button under it says whether it already is.
/// </summary>
public sealed partial class ReaderExchange : ObservableObject
{
    private bool _isSaving;
    private bool _inReview;

    public ReaderExchange(int page, string question, string answer, string excerpt = "")
    {
        Page = page;
        Question = string.IsNullOrWhiteSpace(question) ? Localizer.Get("Reader.DefaultQuestion") : question;
        Answer = answer;
        Excerpt = excerpt ?? string.Empty;
    }

    public int Page { get; }
    public string Question { get; }
    /// <summary>Design 23, R19 (S10): a translation takes its place.</summary>
    public string Answer { get; private set; }

    /// <summary>The text that was boxed when the question was asked (empty for a whole-page question).</summary>
    public string Excerpt { get; }

    public string PageTag => string.Format(Localizer.Get("Reader.PageTag"), Page);

    /// <summary>A key point is being written and the item saved.</summary>
    public bool IsSaving
    {
        get => _isSaving;
        set
        {
            if (!Set(ref _isSaving, value)) return;
            OnPropertyChanged(nameof(ReviewButtonText));
            OnPropertyChanged(nameof(ReviewButtonEnabled));
        }
    }

    /// <summary>This explanation is on the review sheet.</summary>
    public bool InReview
    {
        get => _inReview;
        set
        {
            if (!Set(ref _inReview, value)) return;
            OnPropertyChanged(nameof(CanAddToReview));
        }
    }

    public bool CanAddToReview => !_inReview;

    public bool ReviewButtonEnabled => !_isSaving;

    public string ReviewButtonText => Localizer.Get(_isSaving ? "Reader.AddingToReview" : "Reader.AddToReview");

    public string InReviewText => Localizer.Get("Reader.InReview");

    /// <summary>Set by the reader that created this exchange.</summary>
    public RelayCommand? AddToReviewCommand { get; internal set; }
}

/// <summary>A page-index row: the model's title for a page, plus the jump it performs.</summary>
public sealed class ReaderSectionRow
{
    public ReaderSectionRow(int page, string title, RelayCommand open)
    {
        Page = page;
        Title = title;
        Open = open;
    }

    public int Page { get; }
    public string Title { get; }
    public RelayCommand Open { get; }

    /// <summary>User test 12-06 (#9): what the index shows; the whole title is the tooltip.</summary>
    public string ShortTitle => Shorten(Title, Localizer.Current == Localizer.Chinese);

    /// <summary>"中文 / English" keeps the interface language's half; Chinese over 16 characters, English over 32, ends in "…".</summary>
    public static string Shorten(string title, bool chinese)
    {
        var t = (title ?? string.Empty).Trim();
        var halves = t.Split([" / ", "／", " | "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (halves.Length == 2)
        {
            var han = halves.FirstOrDefault(h => h.Any(c => c >= 0x4E00 && c <= 0x9FFF));
            var latin = halves.FirstOrDefault(h => !h.Any(c => c >= 0x4E00 && c <= 0x9FFF));
            t = (chinese ? han ?? latin : latin ?? han) ?? t;
        }

        var isHan = t.Any(c => c >= 0x4E00 && c <= 0x9FFF);
        var max = isHan ? 16 : 32;
        return t.Length <= max ? t : t[..max].TrimEnd() + "…";
    }
}

/// <summary>
/// The point-read window: a page on screen, a box the user drags over a region, and an
/// answer about exactly that region.
///
/// The whole view-model talks to <see cref="IReaderService"/> only, so the sandbox runs it
/// against a drawn demo document and the sample runs it against PDFium plus the models.
/// Rendering and the outline call are slow, so they never block the UI thread.
/// </summary>
public sealed partial class ReaderViewModel : ObservableObject, ILocalizedViewModel
{
    private readonly Func<IReaderService> _factory;

    private IReaderService? _service;
    private bool _isOpen;
    private bool _isReading;
    private bool _isAsking;
    private int _currentPage = 1;
    private int _pageCount;
    private Bitmap? _pageBitmap;
    private string _title = string.Empty;
    private string _summary = string.Empty;
    private string _status = string.Empty;
    private string _question = string.Empty;
    private string _selectionText = string.Empty;
    private bool _hasSelection;
    private (double X0, double Y0, double X1, double Y1) _selection;
    private CancellationTokenSource? _outlineCts;

    public ReaderViewModel(Func<IReaderService> factory)
    {
        _factory = factory;
        Exchanges.CollectionChanged += OnExchangesChanged; // design 27, R61 and R62
        WireMapLanguage(); // design 27, R80
        WireHighlights(); // design 27, R72
        WireQuizzes(); // design 47, 3-2 R5
        Exchanges.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowLogEmpty));
        // design 33, N1: a node card asks the open file's service; 「看原文」 goes to the page as 27's source lines do
        MapView.NodeLanguage = () => CardLanguage;
        MapView.NodeRunner = (request, limit, ct) => _service is { } service
            ? service.NodePointsAsync(request, limit, ct)
            : Task.FromResult<ReaderNodeResult?>(null);
        MapView.ShowSource = JumpToSource;

        CloseCommand = new RelayCommand(Close);
        NextPageCommand = new RelayCommand(() => GoToPage(_currentPage + 1), () => _currentPage < _pageCount);
        PreviousPageCommand = new RelayCommand(() => GoToPage(_currentPage - 1), () => _currentPage > 1);
        JumpCommand = new RelayCommand(parameter =>
        {
            if (parameter is ReaderPageRow pageRow) GoToPage(pageRow.Page);
            else if (parameter is ReaderSectionRow row) GoToPage(row.Page);
            else if (parameter is ReaderSection section) GoToPage(section.Page);
            else if (parameter is int page) GoToPage(page);
        });
        AskCommand = new RelayCommand(() => _ = AskAsync(), () => !_isAsking);
        ClearSelectionCommand = new RelayCommand(ClearSelection, () => _hasSelection);
    }

    // ---------- state ----------

    public bool IsOpen
    {
        get => _isOpen;
        private set
        {
            if (!Set(ref _isOpen, value)) return;
            QuickStateChanged();
        }
    }

    // ---------- what the shell records for the study page ----------
    // The reader never touches a data source; it says what happened and the shell records it.

    /// <summary>The file that is open (empty when the reader is closed).</summary>
    public string DocumentPath { get; private set; } = string.Empty;

    /// <summary>A file opened and its first page is on screen.</summary>
    public event EventHandler? DocumentOpened;

    /// <summary>The user moved to another page of the open file.</summary>
    public event EventHandler<int>? PageShown;

    /// <summary>A question was answered (raised after it is added to <see cref="Exchanges"/>).</summary>
    public event EventHandler<ReaderExchange>? QuestionAnswered;

    /// <summary>
    /// Set by the shell: keeps an explanation on the review sheet; returns null, or why it could
    /// not. The reader itself never writes anywhere: pressing the button is the user's consent,
    /// and the shell carries it to the data source.
    /// </summary>
    public Func<ReviewDraft, string?>? SaveToReview { get; set; }

    /// <summary>
    /// "Add to review sheet": ask the model for a one-line key point; if none comes back, cut
    /// the first sentence from the explanation and say so (kind "fallback"); then save.
    /// </summary>
    public async Task AddToReviewAsync(ReaderExchange exchange)
    {
        if (exchange.InReview || exchange.IsSaving) return;
        if (SaveToReview is null)
        {
            Status = Localizer.Get("Reader.ReviewFailed") + " " + Localizer.Get("Review.Error.Unsupported");
            return;
        }

        // the reader may be closed while the key point is being written: keep what we need
        var path = DocumentPath;
        var title = Title;
        var service = _service;

        exchange.IsSaving = true;
        var point = string.Empty;
        try
        {
            // design 14, R40b: a mind map's key point is its topic and second level, without another model call
            if (exchange.Map is { } map) point = MindMapOutline.KeyPoint(map);
            else if (service is not null)
                point = (await service.KeyPointAsync(exchange.Question, ReaderHighlights.Strip(exchange.Answer)).ConfigureAwait(true))?.Trim() ?? string.Empty;
        }
        catch (Exception)
        {
            // a failed condensation is not a failed save: fall back below
            point = string.Empty;
        }

        var kind = ReviewKinds.Model;
        if (point.Length == 0)
        {
            point = ReviewText.Fallback(ReaderHighlights.Strip(exchange.Answer));
            kind = ReviewKinds.Fallback;
        }

        string? failure;
        if (point.Length == 0)
        {
            failure = Localizer.Get("Review.Error.EmptyPoint");
        }
        else
        {
            try
            {
                failure = SaveToReview(new ReviewDraft(path, title, exchange.Page, exchange.Question, point, kind,
                    exchange.Excerpt, ReaderHighlights.Strip(exchange.Answer))); // design 27, R71: the review sheet has no marks
            }
            catch (Exception ex)
            {
                failure = Localizer.Reason(ex);
            }
        }

        exchange.IsSaving = false;
        if (failure is null) exchange.InReview = true;
        else Status = Localizer.Get("Reader.ReviewFailed") + " " + failure;
    }

    public string Title
    {
        get => _title;
        private set => Set(ref _title, value);
    }

    public int PageCount
    {
        get => _pageCount;
        private set
        {
            if (!Set(ref _pageCount, value)) return;
            OnPropertyChanged(nameof(PageLabel));
            NextPageCommand.RaiseCanExecuteChanged();
            PreviousPageCommand.RaiseCanExecuteChanged();
        }
    }

    public int CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (!Set(ref _currentPage, value)) return;
            OnPropertyChanged(nameof(PageLabel));
            OnPropertyChanged(nameof(CanRereadPage)); // design 27, 10.8
            PageRowsFollow(value); // design 27, R1 and R6
            NextPageCommand.RaiseCanExecuteChanged();
            PreviousPageCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Page counter, e.g. "3 / 8".</summary>
    public string PageLabel => _pageCount == 0 ? "–" : $"{_currentPage} / {_pageCount}";

    public Bitmap? PageBitmap
    {
        get => _pageBitmap;
        private set
        {
            var old = _pageBitmap;
            if (!Set(ref _pageBitmap, value)) return;
            old?.Dispose();
            OnPropertyChanged(nameof(HasPage));
        }
    }

    public bool HasPage => _pageBitmap is not null;

    /// <summary>True while the whole file is being read for the summary and page index.</summary>
    public bool IsReading
    {
        get => _isReading;
        private set
        {
            if (!Set(ref _isReading, value)) return;
            OnPropertyChanged(nameof(OutlineHint));
            OnPropertyChanged(nameof(SummaryMissing));
            OnPropertyChanged(nameof(SummaryLanguageDiffers));
        }
    }

    public bool IsAsking
    {
        get => _isAsking;
        private set
        {
            if (!Set(ref _isAsking, value)) return;
            AskCommand.RaiseCanExecuteChanged();
            OnPropertyChanged(nameof(AskLabel));
            QuickStateChanged();
            OnPropertyChanged(nameof(CanSwitchMapLanguage)); // design 27, R81
            StopStateChanged();
        }
    }

    public string AskLabel => Localizer.Get(_isAsking ? "Reader.Thinking" : "Reader.Ask");

    /// <summary>One line for errors and progress ("正在打开…", "转换失败：…").</summary>
    public string Status
    {
        get => _status;
        private set
        {
            if (!Set(ref _status, value)) return;
            OnPropertyChanged(nameof(HasStatus));
        }
    }

    public bool HasStatus => !string.IsNullOrWhiteSpace(_status);

    public string Summary
    {
        get => _summary;
        private set
        {
            if (!Set(ref _summary, value)) return;
            OnPropertyChanged(nameof(HasSummary));
            OnPropertyChanged(nameof(SummaryMissing));
            OnPropertyChanged(nameof(SummaryLanguageDiffers));
            OnPropertyChanged(nameof(SummaryLanguageText));
        }
    }

    public bool HasSummary => !string.IsNullOrWhiteSpace(_summary);

    private bool _outlineRead;

    /// <summary>
    /// User test 12-06 (#12): the pass finished without a summary: say so, with "regenerate", never a blank.
    /// Round 2: the same when what shows is only cut from the file (no model gave a summary), said plainly.
    /// </summary>
    public bool SummaryMissing => _outlineRead && !IsReading && (!HasSummary || _excerpt);

    public string SummaryMissingText => _picturesStopped
        ? PicturesStoppedText
        : Localizer.Get(_excerpt && HasSummary ? "Reader.SummaryExcerpt" : "Reader.SummaryMissing");

    private bool _excerpt;

    /// <summary>
    /// G01 (K5; design 27 §10 item 7): the interface language the summary was asked for in (DocLecture's OutlineLanguageLine
    /// follows it), taken when the request went out. Null when there is no summary or only an excerpt. Kept in memory only:
    /// the summary itself is not stored (it is made each time a file is opened).
    /// </summary>
    private string? _summaryLanguage;

    private static string Family(string language) => language.Split('-')[0].ToLowerInvariant();

    /// <summary>G01: the summary is in another language than the interface now; said under it, with "regenerate". Never regenerated by itself.</summary>
    public bool SummaryLanguageDiffers => _summaryLanguage is { } written && HasSummary && !_excerpt && !IsReading
                                          && Family(written) != Family(Localizer.Current);

    /// <summary>G01: "The summary was written in Chinese." The language's name comes from the interface's own file.</summary>
    public string SummaryLanguageText => _summaryLanguage is { } written
        ? string.Format(Localizer.Get("Reader.SummaryLanguage"),
            Localizer.Get(Family(written) switch { "zh" => "Reader.SummaryLanguage.Zh", "ms" => "Reader.SummaryLanguage.Ms", _ => "Reader.SummaryLanguage.En" }))
        : string.Empty;

    public RelayCommand RegenerateOutlineCommand => _regenerate ??= new RelayCommand(() => _ = RegenerateOutlineAsync());

    /// <summary>
    /// Review B7 (12-07): an excerpt never shows without its label. While the pass runs it is taken away (the
    /// "reading" hint shows); if the pass gives nothing, the excerpt comes back with its label and the button.
    /// </summary>
    public async Task RegenerateOutlineAsync()
    {
        var session = _session;
        var keptSummary = Summary;
        var keptExcerpt = _excerpt;
        var keptLanguage = _summaryLanguage;
        var keptStopped = _picturesStopped;
        _picturesStopped = false;
        _outlineRead = false;
        if (_excerpt) Summary = string.Empty;
        OnPropertyChanged(nameof(SummaryMissing));
        await ReadOutlineAsync().ConfigureAwait(true);
        if (session != _session || _outlineRead || IsReading) return;
        _picturesStopped = keptStopped;
        _excerpt = keptExcerpt;
        _summaryLanguage = keptLanguage;
        Summary = keptSummary;
        _outlineRead = true;
        OnPropertyChanged(nameof(SummaryMissing));
        OnPropertyChanged(nameof(SummaryMissingText));
        OnPropertyChanged(nameof(SummaryLanguageDiffers));
        OnPropertyChanged(nameof(SummaryLanguageText));
    }

    private RelayCommand? _regenerate;

    public string OutlineHint => IsReadingPictures ? PicturesReadingText : Localizer.Get(_isReading ? "Reader.Reading" : "Reader.Contents");


    public ObservableCollection<ReaderExchange> Exchanges { get; } = [];

    public bool HasExchanges => Exchanges.Count > 0;

    public string Question
    {
        get => _question;
        set
        {
            // #14: never more than the study log keeps (dictated text too)
            var v = value ?? string.Empty;
            if (v.Length > QuestionLimit) v = v[..QuestionLimit];
            if (!Set(ref _question, v)) return;
            OnPropertyChanged(nameof(QuestionCountText));
            OnPropertyChanged(nameof(ShowQuestionCount));
        }
    }

    // ---------- selection ----------

    /// <summary>User test 12-06 (#14): what the study log keeps of a question (StudyLog.MaxQuestionChars).</summary>
    public const int QuestionLimit = 2000;

    /// <summary>"已输入 1850 / 2000", shown from 1800 characters on; at the limit it says nothing more fits.</summary>
    public string QuestionCountText => (Question?.Length ?? 0) >= QuestionLimit
        ? string.Format(Localizer.Get("Reader.Question.Full"), QuestionLimit)
        : string.Format(Localizer.Get("Reader.Question.Count"), Question?.Length ?? 0, QuestionLimit);

    public bool ShowQuestionCount => (Question?.Length ?? 0) > 1800;

    public bool HasSelection
    {
        get => _hasSelection;
        private set
        {
            if (!Set(ref _hasSelection, value)) return;
            if (value) QuickHint = string.Empty; // 12-10 walk-through ruling: the hint goes once something is boxed
            ClearSelectionCommand.RaiseCanExecuteChanged();
            OnPropertyChanged(nameof(SelectionLabel));
            QuickStateChanged();
            ShowKeyNumbers(); // user test 12-06 (#16)
        }
    }

    public (double X0, double Y0, double X1, double Y1) Selection => _selection;

    public string SelectionText
    {
        get => _selectionText;
        private set
        {
            if (!Set(ref _selectionText, value)) return;
            QuickStateChanged();
        }
    }

    /// <summary>What the box currently covers, in words, for the row above the button.</summary>
    public string SelectionLabel
    {
        get
        {
            if (!_hasSelection) return Localizer.Get("Reader.NoSelection");
            return string.IsNullOrWhiteSpace(_selectionText)
                ? PictureSelectionLabel
                : SelectionIsHint ? SelectionHintText : SelectionWords;
        }
    }

    // ---------- commands ----------

    public RelayCommand CloseCommand { get; }
    public RelayCommand NextPageCommand { get; }
    public RelayCommand PreviousPageCommand { get; }
    public RelayCommand JumpCommand { get; }
    public RelayCommand AskCommand { get; }
    public RelayCommand ClearSelectionCommand { get; }

    // ---------- opening ----------

    /// <summary>
    /// Open a file and show its first page. Returns null on success, or the reason the file
    /// could not be opened (the caller shows it; the window stays closed).
    /// </summary>
    /// <param name="startPage">The page to show first; the study page passes the page the user left off on.</param>
    /// <param name="beforeShown">Called once, right before the reader appears (review 12-23, item 21: the panels over it close then,
    /// not when the summary is done).</param>
    public async Task<string?> OpenAsync(string path, int startPage = 1, Action? beforeShown = null)
    {
        var (stop, reason) = await ConvertFirstAsync(path).ConfigureAwait(true); // 12-24: a Word or PowerPoint file, ReaderViewModel.Convert.cs
        if (stop) return reason;
        if (OpenCore(path, startPage, beforeShown) is { } failure) return failure;
        await ReadOutlineAsync().ConfigureAwait(true);
        return null;
    }

    /// <summary>The file a kept question was typed for (see <see cref="Close"/>).</summary>
    private string _questionFor = string.Empty;

    /// <summary>
    /// Everything that must happen before the window appears: open, first page, clear the
    /// previous document's state. Shared by the async path and the fixture path.
    /// </summary>
    private string? OpenCore(string path, int startPage = 1, Action? beforeShown = null)
    {
        _service ??= _factory();

        string? failure;
        try
        {
            failure = _service.Open(path);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is not null)
        {
            Status = Localizer.Get("Reader.OpenFailed") + " " + failure;
            return failure;
        }

        _session++;
        ClearBookTerms(); // design 46, 2-4
        StopEvidence(); // design 27, R28
        PutAway(); // design 53, rows 10 and 14
        // review U12: a quick action still running for the old file and its map panel go, as on Close
        MapView.Close();
        _actionCts?.Cancel();
        _actionCts?.Dispose();
        _actionCts = null;
        IsAsking = false;
        BusyText = string.Empty;
        foreach (var button in QuickButtons) button.IsRunning = false;
        // review U9: words dictated for the old file do not carry over; review 12-23, item 23: what was typed for this very file does
        if (!string.Equals(_questionFor, path, StringComparison.OrdinalIgnoreCase)) Question = string.Empty;
        _questionFor = string.Empty;
        VoiceHint = string.Empty;
        ManageArmed = false;
        Notice = string.Empty;
        Title = _service.Title;
        PageCount = _service.PageCount;
        var first = Math.Clamp(startPage, 1, Math.Max(1, PageCount));
        CurrentPage = first;
        _summaryLanguage = null;
        Summary = string.Empty;
        _outlineRead = false;
        ResetPictures();
        Status = string.Empty;
        Exchanges.Clear();
        OnPropertyChanged(nameof(HasExchanges));
        TakeBack(path);
        BuildPageRows(path); // design 27, R1: a row per page; names and flags come from the store
        ClearSelection();
        if (!string.Equals(DocumentPath, path, StringComparison.OrdinalIgnoreCase)) ResetZoom(); // #4: another file starts from "fit"
        DocumentPath = path;
        beforeShown?.Invoke();
        IsOpen = true;

        ShowPage(first);
        ReloadQuickActions();
        LoadHighlightPreferences(); // design 27, R73
        DocumentOpened?.Invoke(this, EventArgs.Empty);
        return null;
    }

    /// <summary>
    /// Fixture path for the screenshot tool and the tests: opens and fills the outline
    /// synchronously. Only safe with a service whose outline completes without awaiting
    /// (the demo one does); the real service must go through <see cref="OpenAsync"/>.
    /// </summary>
    public void OpenPreview(string path)
    {
        if (OpenCore(path) is not null) return;
        try
        {
            var language = Localizer.Current;
            ApplyOutline(_service!.OutlineAsync().GetAwaiter().GetResult(), language);
        }
        catch
        {
            // a fixture that cannot read the outline still shows the page
        }
    }

    /// <summary>The whole-file pass: summary and page index, off the UI thread.</summary>
    public async Task ReadOutlineAsync()
    {
        if (_service is null || PageCount == 0) return;

        _outlineCts?.Cancel();
        _outlineCts = new CancellationTokenSource();
        var ct = _outlineCts.Token;

        IsReading = true;
        var cancelled = false;
        var service = _service;
        var pictures = PicturesProgress();
        var language = Localizer.Current;   // G01: the language the summary is asked for
        try
        {
            var outline = await Task.Run(() => service.OutlineAsync(pictures, ct), ct).ConfigureAwait(true);
            if (ct.IsCancellationRequested) return;
            ApplyOutline(outline, language);
        }
        catch (OperationCanceledException)
        {
            // closing the reader cancels the pass; design 27, R52: so does 取消 while pages are read from pictures
            cancelled = true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[reader] outline: " + ex.Message);
            Status = Localizer.Get("Reader.OutlineFailed") + " " + Localizer.Reason(ex);
        }
        finally
        {
            if (!ct.IsCancellationRequested) IsReading = false;
            if (service == _service) EndReadingPictures(cancelled);
        }
    }

    private void ApplyOutline(ReaderOutline outline, string language)
    {
        _excerpt = outline.Excerpt;
        // G01: an excerpt or no summary has no language to speak of
        _summaryLanguage = outline.Excerpt || string.IsNullOrWhiteSpace(outline.Summary) ? null : language;
        Summary = outline.Summary;
        _outlineRead = true;
        OnPropertyChanged(nameof(SummaryMissing));
        OnPropertyChanged(nameof(SummaryMissingText));
        OnPropertyChanged(nameof(SummaryLanguageDiffers));
        OnPropertyChanged(nameof(SummaryLanguageText));
        // design 27, R9: the contents are the pages (ReaderViewModel.Contents.cs); outline sections are not shown
    }

    // ---------- paging ----------

    public void GoToPage(int page)
    {
        if (_service is null || _pageCount == 0) return;
        var target = Math.Clamp(page, 1, _pageCount);
        if (target == _currentPage && _pageBitmap is not null) return;

        CurrentPage = target;
        ManageArmed = false;
        ClearSelection();
        ShowPage(target);
        PageShown?.Invoke(this, target);
    }

    private void ShowPage(int page)
    {
        if (_service is null) return;
        try
        {
            // user test 12-06 (#4): sharper when zoomed. Review U3: the service takes the page's long edge, so a portrait
            // page asks for width × height/width
            var ratio = PageBitmap is { } shown && shown.PixelSize.Width > 0 ? Math.Max(1.0, (double)shown.PixelSize.Height / shown.PixelSize.Width) : 1.0;
            var image = _service.Render(page, (int)Math.Ceiling(_renderWidth * ratio));
            PageBitmap = image is null ? null : ToBitmap(image);
            Status = image is null ? Localizer.Get("Reader.PageFailed") : string.Empty;
        }
        catch (Exception)
        {
            // design 21, Y7: the file opened but this page could not be drawn; one sentence, the cause is not shown
            PageBitmap = null;
            Status = Localizer.Get("Reader.PageFailed");
        }
    }

    // ---------- selection + asking ----------

    /// <summary>Called by the view when the rubber band is released (normalised coordinates).</summary>
    public void SelectRectangle(double x0, double y0, double x1, double y1)
    {
        var left = Math.Clamp(Math.Min(x0, x1), 0, 1);
        var right = Math.Clamp(Math.Max(x0, x1), 0, 1);
        var top = Math.Clamp(Math.Min(y0, y1), 0, 1);
        var bottom = Math.Clamp(Math.Max(y0, y1), 0, 1);

        // a stray click is not a selection
        if ((right - left) < 0.01 || (bottom - top) < 0.01)
        {
            ClearSelection();
            return;
        }

        SourceAreas = [];
        _selection = (left, top, right, bottom);
        ManageArmed = false;
        HasSelection = true;

        try
        {
            SelectionText = _service?.TextIn(_currentPage, left, top, right, bottom) ?? string.Empty;
        }
        catch
        {
            SelectionText = string.Empty;
        }

        OnPropertyChanged(nameof(SelectionLabel));
        SelectionHintChanged(); // design 27, R60 and R61
    }

    public void ClearSelection()
    {
        SourceAreas = [];
        _selection = default;
        SelectionText = string.Empty;
        HasSelection = false;
        SelectionHintChanged();
    }

    public async Task AskAsync()
    {
        if (_service is null || !IsOpen || IsAsking) return;

        ManageArmed = false;
        Status = string.Empty;
        Notice = string.Empty;
        IsAsking = true;
        BusyText = Localizer.Get("Reader.Thinking");
        var page = _currentPage;
        var question = Question.Trim();
        var (x0, y0, x1, y1) = _selection;
        var excerpt = SelectionText;
        // review B3 (12-07): the file this question was asked in; another file opened meanwhile drops the answer
        var session = _session;
        _hintCts?.Cancel(); // design 47, 3-2: the question goes first

        try
        {
            var service = _service;
            // review 12-23, item 22: closing the reader, or opening another file, stops the model as it does for a quick action
            var answered = await UntilStoppedAsync(ct => service.AskCheckedAsync(page, x0, y0, x1, y1, question, ct)).ConfigureAwait(true);
            var answer = answered.Text;
            if (session != _session) return;
            // design 27, 10.3: like a custom instruction: labelled 「AI 归纳，还没对照原文」 with 对照原文, never looked up by itself
            var exchange = new ReaderExchange(page, question, answer, excerpt)
            {
                Typed = true,
                DocumentTitle = Title,
                Box = (x0, y0, x1, y1),
                Points = ReaderItems.Split(answer, string.Empty, ReaderActionForms.Text),
                // design 23, S10: T4 and the translate button, as under a quick action's result
                InitialNotes = answered.Note.Length > 0 ? [answered.Note] : [],
                TranslateToInit = answered.TranslateTo.Length > 0 ? answered.TranslateTo : null,
                ModelId = answered.ModelId,
                Cloud = answered.Cloud,
            };
            WireTranslate(exchange);
            exchange.AddToReviewCommand = new RelayCommand(() => _ = AddToReviewAsync(exchange));
            Exchanges.Add(exchange);
            WireEvidence(exchange);
            WireNote(exchange);   // review 12-23, item 19: the button is there, so it must work
            OnPropertyChanged(nameof(HasExchanges));
            if (Question.Trim() == question) Question = string.Empty; // 12-23: the next question, typed while this one was answered, stays
            ExchangeAdded?.Invoke(this, exchange);   // item 18: its first line comes into view
            QuestionAnswered?.Invoke(this, exchange);
        }
        catch (OperationCanceledException) when (session != _session || _stopping)
        {
            SayStopped(session);
        }
        catch (ReaderAskFailedException ex)
        {
            // nothing is added and nothing counted; the question stays in its box
            if (session == _session)
                Status = Localizer.Get("Reader.AskFailed") + " " + (ex.Message.Length > 0 ? ex.Message : Localizer.Get("Reader.Quick.Status." + ex.Status));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[reader] question: " + ex.Message);   // the cause is for the log
            if (session == _session) Status = Localizer.Get("Reader.AskFailed") + " " + WhyNot(ex);
        }
        finally
        {
            if (session == _session)
            {
                IsAsking = false;
                BusyText = string.Empty;
            }
        }
    }

    // ---------- lifecycle ----------

    public void Close()
    {
        StopEvidence(); // design 27, R28
        PutAway(); // design 53, rows 10 and 14
        _outlineCts?.Cancel();
        _outlineCts?.Dispose();
        _outlineCts = null;

        // design 14, R3: closing gives up a quick action in progress; its result is dropped
        MapView.Close();
        _session++;
        ClearBookTerms();
        _actionCts?.Cancel();
        _actionCts?.Dispose();
        _actionCts = null;
        BusyText = string.Empty;
        Notice = string.Empty;
        ManageArmed = false;
        foreach (var button in QuickButtons) button.IsRunning = false;

        _service?.Close();
        _service = null;

        if (_isOpen) _questionFor = Question.Length > 0 ? DocumentPath : string.Empty;
        DocumentPath = string.Empty;
        IsOpen = false;
        Title = string.Empty;
        _summaryLanguage = null;
        Summary = string.Empty;
        _outlineRead = false;
        ResetPictures();
        ClearPageRows();
        Exchanges.Clear();
        OnPropertyChanged(nameof(HasExchanges));
        PageBitmap = null;
        PageCount = 0;
        CurrentPage = 1;
        Status = string.Empty;
        // review 12-23, item 23: a half-typed question comes back when the same file is opened again
        IsReading = false;
        IsAsking = false;
        ClearSelection();
    }

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        Status = string.Empty;
        Notice = string.Empty;
        QuickHint = string.Empty;
        VoiceHint = string.Empty;
        MapView.ForgetSaid();
    }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(AskLabel));
        RefreshLayoutText();
        OnPropertyChanged(nameof(SelectionLabel));
        OnPropertyChanged(nameof(OutlineHint));
        RefreshContentsText(); // design 27
        if (_isOpen) ReloadQuickActions(); // built-in names follow the language
        MapView.RefreshText();
        FillHints(); // design 47, 3-2
        foreach (var exchange in Exchanges) exchange.RefreshText();
        OnAllPropertiesChanged();
    }

    // ---------- pixels ----------

    /// <summary>BGRA32 from the service → an Avalonia bitmap (no encoder, no SkiaSharp of our own).</summary>
    private static Bitmap ToBitmap(ReaderPageImage image)
    {
        var bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Unpremul);

        using (var frame = bitmap.Lock())
        {
            var rowBytes = image.Width * 4;
            for (var y = 0; y < image.Height; y++)
            {
                Marshal.Copy(image.Bgra, y * rowBytes,
                    IntPtr.Add(frame.Address, y * frame.RowBytes), rowBytes);
            }
        }

        return bitmap;
    }

    private static string Clip(string text, int max) =>
        text.Length <= max ? text : text[..max] + "…";
}
