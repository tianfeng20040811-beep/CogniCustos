using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One passage of the preview, by its page.</summary>
public sealed record KnowledgePassageInfo(string Id, int Page, string Text, bool Highlight);

/// <summary>Some passages of a material and how many there are in all.</summary>
public sealed record KnowledgePassagePage(IReadOnlyList<KnowledgePassageInfo> Passages, int Total)
{
    public static KnowledgePassagePage Empty { get; } = new([], 0);
}

/// <summary>One search result: the material, the page, a snippet and the words to mark.</summary>
public sealed record KnowledgeSearchRow(string DocumentId, string DocumentName, KnowledgeOrigin Origin, int? Page,
    string PassageId, string Snippet, IReadOnlyList<string> Terms, bool ByMeaning);

/// <summary>A page of the preview: its number, "open this page", and its passages.</summary>
public sealed class PreviewPage
{
    private readonly bool _minutes;

    /// <param name="minutes">A recording's text: its pages are minutes (design 47, 3-7).</param>
    public PreviewPage(int page, IReadOnlyList<KnowledgePassageInfo> passages, bool canOpen, Action<int> open, bool minutes = false)
    {
        _minutes = minutes;
        Page = page;
        Passages = passages;
        CanOpen = canOpen && page > 0;
        OpenCommand = new RelayCommand(() => open(page));
    }

    public int Page { get; }
    public string PageText => Page > 0 ? string.Format(Localizer.Get(_minutes ? "Lecture.Minute" : "Knowledge.Preview.Page"), Page) : string.Empty;
    public bool HasPage => Page > 0;
    public IReadOnlyList<KnowledgePassageInfo> Passages { get; }
    public bool CanOpen { get; }
    public RelayCommand OpenCommand { get; }
}

/// <summary>One search result line.</summary>
public sealed class SearchResultItem
{
    public SearchResultItem(KnowledgeSearchRow row, Action<SearchResultItem> pick)
    {
        Row = row;
        PickCommand = new RelayCommand(() => pick(this));
    }

    public KnowledgeSearchRow Row { get; }
    public string Heading => Row.Page is { } page ? Row.DocumentName + " · " + string.Format(Localizer.Get(Row.Origin == KnowledgeOrigin.Recording ? "Lecture.Minute" : "Knowledge.Preview.Page"), page) : Row.DocumentName;
    public string Snippet => Row.Snippet;
    public IReadOnlyList<string> Terms => Row.Terms;
    public RelayCommand PickCommand { get; }
}

/// <summary>
/// Design 06, F7: the full knowledge tab: the passages of the chosen material, page by page with "show 40 more", and a keyword
/// search over every material (150 ms after the last key) whose result opens that page with the passage marked.
/// </summary>
public sealed partial class KnowledgeViewModel
{
    public const int PreviewTake = 40;

    private string _query = string.Empty;
    private CancellationTokenSource? _searchCts;
    private int _previewShown;
    private int _previewTotal;
    private int? _onlyPage;
    private int _previewFrom;
    private string? _highlight;
    private string? _previewFor;
    private RelayCommand? _more, _showAll, _clear, _ask;

    /// <summary>Asks the assistant the search words (set by the shell).</summary>
    public Action<string>? AskAssistant { get; set; }

    public ObservableCollection<SearchResultItem> Results { get; } = [];

    public ObservableCollection<PreviewPage> Preview { get; } = [];

    public string Query
    {
        get => _query;
        set
        {
            if (!Set(ref _query, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(IsSearching));
            OnPropertyChanged(nameof(HasQuery));
            _ = SearchSoonAsync(_query);
        }
    }

    public bool HasQuery => _query.Length > 0;

    /// <summary>Two characters start a search (one is enough for Chinese).</summary>
    public bool IsSearching => _query.Trim().Length >= 2 || _query.Trim().Any(c => c >= 0x4E00 && c <= 0x9FFF);

    public string ResultsTitle => string.Format(Localizer.Get("Knowledge.Search.Count"), Results.Count);

    public bool NoResults => IsSearching && Results.Count == 0 && !_searching;

    public string NoResultsText => string.Format(Localizer.Get("Knowledge.Search.None"), _query.Trim());

    private bool _searching;

    public RelayCommand ClearSearchCommand => _clear ??= new RelayCommand(() => Query = string.Empty);

    public RelayCommand AskSearchCommand => _ask ??= new RelayCommand(() => AskAssistant?.Invoke(_query.Trim()));

    /// <summary>The results on screen once more, after the interface language changed.</summary>
    internal void SearchAgain()
    {
        if (IsSearching) _ = SearchSoonAsync(_query);
    }

    private async Task SearchSoonAsync(string query)
    {
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        Results.Clear();
        if (!IsSearching)
        {
            RaiseSearch();
            return;
        }

        _searching = true;
        RaiseSearch();
        try
        {
            await Task.Delay(150, cts.Token).ConfigureAwait(true);
            var rows = await _source.KnowledgeSearchAsync(query.Trim(), false, cts.Token).ConfigureAwait(true);
            if (cts.IsCancellationRequested) return;
            Results.Clear();
            foreach (var row in rows) Results.Add(new SearchResultItem(row, Pick));
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            Error = Localizer.Get("Knowledge.LoadFailed") + " " + Localizer.Reason(ex);
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts)) _searching = false;
        }

        RaiseSearch();
    }

    private void RaiseSearch()
    {
        OnPropertyChanged(nameof(ResultsTitle));
        OnPropertyChanged(nameof(NoResults));
        OnPropertyChanged(nameof(NoResultsText));
    }

    /// <summary>A result opens that material's page with the passage marked.</summary>
    private void Pick(SearchResultItem item)
    {
        var row = Rows.FirstOrDefault(r => r.Info.Id == item.Row.DocumentId);
        if (row is not null) Select(row);
        ShowPassage(item.Row.DocumentId, item.Row.Page, item.Row.PassageId);
    }

    public bool HasPreview => Preview.Count > 0;

    public string PreviewTitle => Selected?.Info.Name ?? string.Empty;

    /// <summary>Where the material came from (5.6), or the sentence about a file that moved.</summary>
    public string PreviewFrom
    {
        get
        {
            if (Selected?.Info is not { } info) return string.Empty;
            if (info.FileMissing && info.Path is { } gone) return string.Format(Localizer.Get("Knowledge.Preview.MissingFile"), gone);
            return info.Origin switch
            {
                KnowledgeOrigin.Local => string.Format(Localizer.Get("Knowledge.Preview.From.Local"), info.Path ?? info.Name),
                KnowledgeOrigin.Portal => string.Format(Localizer.Get("Knowledge.Preview.From.Portal"), info.From ?? info.Path ?? info.Name),
                KnowledgeOrigin.MailFile => string.Format(Localizer.Get("Knowledge.Preview.From.MailFile"), info.Path ?? info.Name), // design 55
                KnowledgeOrigin.Recording => string.Format(Localizer.Get("Knowledge.Preview.From.Recording"), info.Path ?? info.Name), // design 47, 3-7
                KnowledgeOrigin.AiSummary => Localizer.Get("Knowledge.Preview.From.AiSummary"),
                KnowledgeOrigin.ReviewSheet => Localizer.Get("Knowledge.Preview.From.Review"),
                KnowledgeOrigin.Legacy => Localizer.Get("Knowledge.Preview.From.Legacy"),
                KnowledgeOrigin.Mail => string.Format(Localizer.Get("Knowledge.Preview.From.Mail"), info.From ?? info.Name),
                KnowledgeOrigin.Web => string.Format(Localizer.Get("Knowledge.Preview.From.Web"), info.From ?? info.Name),
                KnowledgeOrigin.PortalPage => string.Format(Localizer.Get("Knowledge.Preview.From.PortalPage"), info.From ?? info.Name),
                _ => string.Format(Localizer.Get("Knowledge.Preview.From.Raw"), info.From ?? info.Name),
            };
        }
    }

    public bool HasMore => _previewShown < _previewTotal;

    public string MoreText => string.Format(Localizer.Get("Knowledge.Preview.More"), Math.Min(PreviewTake, _previewTotal - _previewShown));

    private bool IsRecording => Selected?.Info.Origin == KnowledgeOrigin.Recording;

    public bool OnlyOnePage => _onlyPage is not null || _previewFrom > 0;

    public string OnlyPageText => _onlyPage is { } p ? string.Format(Localizer.Get(IsRecording ? "Knowledge.Preview.OnlyMinute" : "Knowledge.Preview.OnlyPage"), p)
        : _previewFrom > 0 ? Localizer.Get("Knowledge.Preview.FromPassage") : string.Empty;

    public RelayCommand MoreCommand => _more ??= new RelayCommand(() => LoadPreview(append: true));

    public RelayCommand ShowAllCommand => _showAll ??= new RelayCommand(() =>
    {
        if (_previewFor is { } id) ShowPreview(id, null, null);
    });

    /// <summary>The chosen material's passages from the start (or only one page, with one passage marked).</summary>
    public void ShowPreview(string documentId, int? page, string? highlight)
    {
        _previewFor = documentId;
        _onlyPage = page;
        _highlight = highlight;
        _previewShown = _previewFrom = 0;
        Preview.Clear();
        LoadPreview(append: false);
    }

    /// <summary>
    /// The page of one passage with it marked. A text file or a mail is one long page, so its first <see cref="PreviewTake"/>
    /// passages may not hold it: then the preview starts at the load that does, and 「显示全部」 goes back to the start.
    /// </summary>
    private void ShowPassage(string documentId, int? page, string? passageId)
    {
        ShowPreview(documentId, page, passageId);
        if (passageId is null || !HasMore || Preview.Any(p => p.Passages.Any(x => x.Highlight))) return;
        const int step = PreviewTake * 10;
        for (var skip = 0; skip < _previewTotal; skip += step)
        {
            IReadOnlyList<KnowledgePassageInfo> some;
            try { some = _source.KnowledgePassages(documentId, page, skip, step, passageId).Passages; }
            catch (Exception) { return; }
            var at = some.Select((p, i) => p.Highlight ? i : -1).FirstOrDefault(i => i >= 0, -1);
            if (at < 0) continue;
            _previewFrom = _previewShown = skip + at - at % PreviewTake;
            Preview.Clear();
            LoadPreview(append: false);
            return;
        }
    }

    private void LoadPreview(bool append)
    {
        if (_previewFor is not { } id) return;
        KnowledgePassagePage page;
        try
        {
            page = _source.KnowledgePassages(id, _onlyPage, _previewShown, PreviewTake, _highlight);
        }
        catch (Exception ex)
        {
            Error = Localizer.Get("Knowledge.LoadFailed") + " " + Localizer.Reason(ex);
            page = KnowledgePassagePage.Empty;
        }

        _previewTotal = page.Total;
        _previewShown += page.Passages.Count;
        var canOpen = Selected?.Info.CanOpen == true;
        var info = Selected?.Info;
        foreach (var group in page.Passages.GroupBy(p => p.Page))
        {
            // a page split across two loads continues under the same heading
            if (append && Preview.LastOrDefault() is { } last && last.Page == group.Key)
            {
                var merged = last.Passages.Concat(group).ToList();
                Preview[^1] = new PreviewPage(group.Key, merged, canOpen, p => OpenPage(info, p), IsRecording);
            }
            else Preview.Add(new PreviewPage(group.Key, group.ToList(), canOpen, p => OpenPage(info, p), IsRecording));
        }

        foreach (var name in new[] { nameof(HasPreview), nameof(PreviewTitle), nameof(PreviewFrom), nameof(HasMore), nameof(MoreText), nameof(OnlyOnePage), nameof(OnlyPageText) })
            OnPropertyChanged(name);
    }

    private async void OpenPage(KnowledgeDocumentInfo? info, int page)
    {
        if (info is null) return;
        if (await _open(info, page) is { } failure) Error = failure;
    }
}
