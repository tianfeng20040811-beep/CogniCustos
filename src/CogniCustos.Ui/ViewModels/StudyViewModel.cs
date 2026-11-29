using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One row of "recent documents": name, where the user left off, continue, remove.</summary>
public sealed class StudyDocumentRow : ObservableObject
{
    private bool _isSelected;
    private bool _forgetArmed;

    public StudyDocumentRow(StudyDocument document, Action<StudyDocumentRow> select,
        Action<StudyDocumentRow> open, Action<StudyDocumentRow> forget)
    {
        Document = document;
        SelectCommand = new RelayCommand(() => select(this));
        ContinueCommand = new RelayCommand(() => open(this));

        // removing also deletes the questions, so the first press only arms (like calendar delete)
        ForgetCommand = new RelayCommand(() =>
        {
            if (!ForgetArmed)
            {
                ForgetArmed = true;
                return;
            }

            forget(this);
        });
    }

    public StudyDocument Document { get; }

    public string Path => Document.Path;

    public string Title => Document.Title;

    /// <summary>"24 pages · last on page 12 · today · 7 questions".</summary>
    public string Detail => string.Format(Localizer.Get("Study.Doc.Detail"),
        Document.PageCount, Math.Max(1, Document.LastPage), StudyViewModel.DayText(Document.OpenedAt),
        Document.QuestionCount);

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public bool ForgetArmed
    {
        get => _forgetArmed;
        private set
        {
            if (!Set(ref _forgetArmed, value)) return;
            OnPropertyChanged(nameof(ForgetIdle));
        }
    }

    public bool ForgetIdle => !_forgetArmed;

    public string ForgetText => Localizer.Get("Study.Forget.Confirm");

    public string ForgetTip => Localizer.Get("Study.Forget.Tip");

    public RelayCommand SelectCommand { get; }

    public RelayCommand ContinueCommand { get; }

    public RelayCommand ForgetCommand { get; }
}

/// <summary>One page square of the weak-point map.</summary>
public sealed class StudyPageCell
{
    public StudyPageCell(int page, int count, Action open)
    {
        Page = page;
        Count = count;
        OpenCommand = new RelayCommand(open);
    }

    public int Page { get; }

    /// <summary>Questions asked on this page.</summary>
    public int Count { get; }

    public string Number => Page.ToString(CultureInfo.InvariantCulture);

    /// <summary>Asked about exactly once (the middle shade).</summary>
    public bool IsAsked => Count > 0 && Count < StudyViewModel.HotFrom;

    /// <summary>Asked about often enough to count as a weak point (the dark shade).</summary>
    public bool IsHot => Count >= StudyViewModel.HotFrom;

    /// <summary>Tooltip and screen-reader name: "Page 12 · questions: 3".</summary>
    public string Tip => string.Format(Localizer.Get("Study.Page.Count"), Page, Count);

    public RelayCommand OpenCommand { get; }
}

/// <summary>One of the pages asked about most, with the latest question asked there.</summary>
public sealed class StudyHotPage
{
    public StudyHotPage(int page, int count, string lastQuestion, Action open)
    {
        Page = page;
        Count = count;
        LastQuestion = string.Format(Localizer.Get("Study.Hot.Last"),
            string.IsNullOrWhiteSpace(lastQuestion) ? Localizer.Get("Study.Hot.Explain") : lastQuestion.Trim());
        OpenCommand = new RelayCommand(open);
    }

    public int Page { get; }

    public int Count { get; }

    public string Heading => string.Format(Localizer.Get("Study.Page.Count"), Page, Count);

    /// <summary>"Last asked: …".</summary>
    public string LastQuestion { get; }

    public RelayCommand OpenCommand { get; }
}

/// <summary>
/// The study page: the documents the user has been reading, where they left off, and a map
/// of the pages they asked about most. "Weak point" here means "asked about often": that is
/// the signal the app can honestly measure today. Practice results join it later (plan D9).
/// </summary>
public sealed class StudyViewModel : ObservableObject
{
    /// <summary>How many documents the list shows; the rest stay stored but are not listed.</summary>
    public const int MaxDocuments = 20;

    /// <summary>From this many questions a page is drawn in the dark shade.</summary>
    public const int HotFrom = 2;

    /// <summary>How many of the most-asked pages are listed under the map.</summary>
    public const int HotPagesShown = 3;

    /// <summary>A guard against a broken page count drawing thousands of squares.</summary>
    public const int MaxCells = 500;

    private readonly IShellDataSource _source;
    private readonly Func<string, int, Task<string?>> _open;
    private string? _selectedPath;
    private StudyDocumentRow? _selected;
    private int _documentCount;
    private int _questionCount;
    private string _message = string.Empty;
    private bool _showReview;

    /// <param name="open">Opens a file in the reader at a page; returns null or why it failed.</param>
    public StudyViewModel(IShellDataSource source, Func<string, int, Task<string?>> open)
    {
        _source = source;
        _open = open;

        Review = new ReviewSheetViewModel(source, open);
        Review.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ReviewSheetViewModel.Count) or nameof(ReviewSheetViewModel.Summary))
                NotifyView();
        };

        ShowDocumentsCommand = new RelayCommand(() => ShowReview = false);
        ShowReviewCommand = new RelayCommand(() => ShowReview = true);
    }

    // ---------- the page's two views ----------

    /// <summary>Explanations the user kept, one key point each.</summary>
    public ReviewSheetViewModel Review { get; }

    /// <summary>The review sheet is the view on screen (otherwise: documents and the map).</summary>
    public bool ShowReview
    {
        get => _showReview;
        set
        {
            if (!Set(ref _showReview, value)) return;
            NotifyView();
        }
    }

    public bool ShowDocuments => !_showReview;

    public RelayCommand ShowDocumentsCommand { get; }

    public RelayCommand ShowReviewCommand { get; }

    public string DocumentsTabText => Localizer.Get("Study.Tab.Documents");

    /// <summary>"Review sheet 5".</summary>
    public string ReviewTabText => string.Format(Localizer.Get("Study.Tab.Review"), Review.Count);

    public bool ShowDocumentsEmpty => !_showReview && IsEmpty;

    public bool ShowDocumentCards => !_showReview && HasDocuments;

    public bool ShowReviewEmpty => _showReview && Review.IsEmpty;

    public bool ShowReviewSheet => _showReview && Review.HasItems;

    /// <summary>The line under the page title: what the view on screen holds.</summary>
    public string HeaderSummary => _showReview ? Review.Summary : Summary;

    public bool HasHeaderSummary => _showReview ? Review.HasItems : HasDocuments;

    private void NotifyView()
    {
        OnPropertyChanged(nameof(ShowDocuments));
        OnPropertyChanged(nameof(ReviewTabText));
        OnPropertyChanged(nameof(ShowDocumentsEmpty));
        OnPropertyChanged(nameof(ShowDocumentCards));
        OnPropertyChanged(nameof(ShowReviewEmpty));
        OnPropertyChanged(nameof(ShowReviewSheet));
        OnPropertyChanged(nameof(HeaderSummary));
        OnPropertyChanged(nameof(HasHeaderSummary));
    }

    public ObservableCollection<StudyDocumentRow> Documents { get; } = [];

    /// <summary>One square per page of the selected document.</summary>
    public ObservableCollection<StudyPageCell> Cells { get; } = [];

    /// <summary>The selected document's most-asked pages, most first.</summary>
    public ObservableCollection<StudyHotPage> HotPages { get; } = [];

    public StudyDocumentRow? Selected
    {
        get => _selected;
        private set => Set(ref _selected, value);
    }

    public bool IsEmpty => _documentCount == 0;

    public bool HasDocuments => _documentCount > 0;

    /// <summary>"3 documents · 9 questions".</summary>
    public string Summary => string.Format(Localizer.Get("Study.Summary"), _documentCount, _questionCount);

    /// <summary>"SAD Lecture 5 · by the number of questions…".</summary>
    public string MapCaption => _selected is null
        ? string.Empty
        : string.Format(Localizer.Get("Study.Map.Caption"), _selected.Title);

    public bool SelectedHasQuestions => HotPages.Count > 0;

    public bool SelectedHasNoQuestions => _selected is not null && HotPages.Count == 0;

    /// <summary>Why the last action did not work (a file that was moved away, a refused removal).</summary>
    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrWhiteSpace(_message);

    /// <summary>Read the record again; <paramref name="select"/> picks the document to show on the right.</summary>
    public void Refresh(string? select = null)
    {
        if (select is not null) _selectedPath = select;

        IReadOnlyList<StudyDocument> all;
        try
        {
            all = _source.StudyDocuments();
        }
        catch (Exception ex)
        {
            all = [];
            Message = Localizer.Get("Study.LoadFailed") + " " + ex.Message;
        }

        var ordered = all.OrderByDescending(d => d.OpenedAt).ToList();
        _documentCount = ordered.Count;
        _questionCount = ordered.Sum(d => d.QuestionCount);

        Documents.Clear();
        foreach (var document in ordered.Take(MaxDocuments))
            Documents.Add(new StudyDocumentRow(document, row => ApplySelection(row), Continue, Forget));

        ApplySelection(Documents.FirstOrDefault(r => r.Path == _selectedPath) ?? Documents.FirstOrDefault());

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasDocuments));
        OnPropertyChanged(nameof(Summary));
        NotifyView();
    }

    public void RefreshText()
    {
        Refresh();
        Review.RefreshText();
        OnPropertyChanged(nameof(DocumentsTabText));
        NotifyView();
    }

    /// <summary>"Today", "Yesterday", else the date: when a document was last opened.</summary>
    public static string DayText(DateTime when)
    {
        var day = when.Date;
        if (day == DateTime.Today) return Localizer.Get("Study.Today");
        if (day == DateTime.Today.AddDays(-1)) return Localizer.Get("Study.Yesterday");
        return day.ToString("MM/dd", CultureInfo.InvariantCulture);
    }

    private void ApplySelection(StudyDocumentRow? row)
    {
        foreach (var each in Documents) each.IsSelected = ReferenceEquals(each, row);
        Selected = row;
        _selectedPath = row?.Path;

        Cells.Clear();
        HotPages.Clear();

        if (row is not null)
        {
            IReadOnlyList<StudyQuestion> questions;
            try
            {
                questions = _source.StudyQuestions(row.Path);
            }
            catch (Exception ex)
            {
                questions = [];
                Message = Localizer.Get("Study.LoadFailed") + " " + ex.Message;
            }

            var byPage = questions
                .Where(q => q.Page >= 1)
                .GroupBy(q => q.Page)
                .ToDictionary(g => g.Key, g => g.OrderBy(q => q.AskedAt).ToList());

            var pages = Math.Min(Math.Max(0, row.Document.PageCount), MaxCells);
            for (var page = 1; page <= pages; page++)
            {
                var target = page;
                var count = byPage.TryGetValue(page, out var asked) ? asked.Count : 0;
                Cells.Add(new StudyPageCell(page, count, () => OpenAt(row, target)));
            }

            foreach (var (page, asked) in byPage
                         .OrderByDescending(pair => pair.Value.Count)
                         .ThenByDescending(pair => pair.Value[^1].AskedAt)
                         .Take(HotPagesShown)
                         .Select(pair => (pair.Key, pair.Value)))
            {
                var target = page;
                HotPages.Add(new StudyHotPage(page, asked.Count, asked[^1].Question, () => OpenAt(row, target)));
            }
        }

        OnPropertyChanged(nameof(MapCaption));
        OnPropertyChanged(nameof(SelectedHasQuestions));
        OnPropertyChanged(nameof(SelectedHasNoQuestions));
    }

    private void Continue(StudyDocumentRow row) => OpenAt(row, Math.Max(1, row.Document.LastPage));

    private void OpenAt(StudyDocumentRow row, int page) => _ = OpenAsync(row.Path, page);

    private async Task OpenAsync(string path, int page)
    {
        Message = string.Empty;
        try
        {
            if (await _open(path, page).ConfigureAwait(true) is { } failure)
                Message = Localizer.Get("Study.OpenFailed") + " " + failure;
        }
        catch (Exception ex)
        {
            Message = Localizer.Get("Study.OpenFailed") + " " + ex.Message;
        }
    }

    private void Forget(StudyDocumentRow row)
    {
        string? failure;
        try
        {
            failure = _source.StudyForget(row.Path);
        }
        catch (Exception ex)
        {
            failure = ex.Message;
        }

        if (failure is not null)
        {
            Message = failure;
            return;
        }

        Message = string.Empty;
        if (_selectedPath == row.Path) _selectedPath = null;
        Refresh();
    }
}
