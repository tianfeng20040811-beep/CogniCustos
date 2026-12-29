using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One line of the review sheet: the page, what was asked, and the key point. Everything else
/// (the boxed text, the full explanation) stays folded away until the row is opened, because
/// the sheet is for going over things quickly.
/// </summary>
public sealed class ReviewRow : ObservableObject
{
    private readonly ReviewSheetViewModel _owner;
    private bool _isExpanded;
    private bool _isRevealed;
    private bool _isEditing;
    private bool _deleteArmed;
    private string _editText = string.Empty;

    public ReviewRow(ReviewItem item, ReviewSheetViewModel owner)
    {
        Item = item;
        _owner = owner;

        ToggleExpandCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        RevealCommand = new RelayCommand(() => IsRevealed = true);
        OpenCommand = new RelayCommand(() => owner.Open(this));
        EditCommand = new RelayCommand(() =>
        {
            EditText = Item.KeyPoint;
            IsEditing = true;
        });
        SaveEditCommand = new RelayCommand(() => owner.SaveKeyPoint(this, EditText));
        CancelEditCommand = new RelayCommand(() => IsEditing = false);
        DeleteCommand = new RelayCommand(() =>
        {
            // removing cannot be undone: the first press only arms
            if (!DeleteArmed)
            {
                DeleteArmed = true;
                return;
            }

            owner.Delete(this);
        });
    }

    public ReviewItem Item { get; }

    /// <summary>Takes over what the student did on the row it replaces.</summary>
    internal ReviewRow Like(ReviewRow? before)
    {
        if (before is null) return this;
        IsExpanded = before.IsExpanded;
        IsRevealed = before.IsRevealed;
        EditText = before.EditText;
        IsEditing = before.IsEditing;
        return this;
    }

    public string Id => Item.Id;

    public string PageText => string.Format(Localizer.Get("Review.Page"), Item.Page);

    /// <summary>Design 46, 2-3 R4: the material was imported again, and this point moved to another page or is not in it.</summary>
    public string VersionNote => Item.NotFound ? Localizer.Get("Review.NotInNewVersion")
        : Item.WasPage is { } was ? string.Format(Localizer.Get("Review.WasOnPage"), was)
        : string.Empty;

    public bool HasVersionNote => VersionNote.Length > 0;

    public string Question => Item.Question;

    public string KeyPoint => Item.KeyPoint;

    /// <summary>The point was cut from the explanation because no model answered: say so.</summary>
    public bool IsFallback => Item.KeyPointKind is ReviewKinds.Fallback or ReviewKinds.Source;

    public string FallbackText => Localizer.Get("Review.Fallback");

    public string FallbackTip => Localizer.Get(Item.KeyPointKind == ReviewKinds.Source ? "Review.Source.Tip" : "Review.Fallback.Tip");

    public string Excerpt => Item.Excerpt;

    public bool HasExcerpt => !string.IsNullOrWhiteSpace(Item.Excerpt);

    public string Answer => Item.Answer;

    public bool HasAnswer => !string.IsNullOrWhiteSpace(Item.Answer);

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (!Set(ref _isExpanded, value)) return;
            OnPropertyChanged(nameof(ExpandGlyph));
        }
    }

    /// <summary>Chevron down while folded, up while open.</summary>
    public string ExpandGlyph => _isExpanded ? "\uE70E" : "\uE70D";

    /// <summary>In self-test mode: this row's point was uncovered.</summary>
    public bool IsRevealed
    {
        get => _isRevealed;
        set
        {
            if (!Set(ref _isRevealed, value)) return;
            NotifyCover();
        }
    }

    /// <summary>The key point is on screen (not covered, not being edited).</summary>
    public bool ShowKeyPoint => !_isEditing && (!_owner.Cover || _isRevealed);

    /// <summary>The key point is covered for self-testing: a button stands in for it.</summary>
    public bool ShowCover => !_isEditing && _owner.Cover && !_isRevealed;

    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (!Set(ref _isEditing, value)) return;
            OnPropertyChanged(nameof(IsIdle));
            NotifyCover();
        }
    }

    public bool IsIdle => !_isEditing;

    public string EditText
    {
        get => _editText;
        set => Set(ref _editText, value);
    }

    public bool DeleteArmed
    {
        get => _deleteArmed;
        private set
        {
            if (!Set(ref _deleteArmed, value)) return;
            OnPropertyChanged(nameof(DeleteIdle));
        }
    }

    public bool DeleteIdle => !_deleteArmed;

    public RelayCommand ToggleExpandCommand { get; }
    public RelayCommand RevealCommand { get; }
    public RelayCommand OpenCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand SaveEditCommand { get; }
    public RelayCommand CancelEditCommand { get; }
    public RelayCommand DeleteCommand { get; }

    internal void NotifyCover()
    {
        OnPropertyChanged(nameof(ShowKeyPoint));
        OnPropertyChanged(nameof(ShowCover));
    }
}

/// <summary>All review lines from one document.</summary>
public sealed class ReviewGroup
{
    public ReviewGroup(string title, IReadOnlyList<ReviewRow> rows)
    {
        Title = title;
        Rows = rows;
    }

    public string Title { get; }

    public IReadOnlyList<ReviewRow> Rows { get; }

    public string CountText => string.Format(Localizer.Get("Review.Group.Count"), Rows.Count);
}

/// <summary>
/// The review sheet: every explanation the user kept from the point-read window, one key point
/// each, grouped by document and in page order. It is built for going over a course quickly:
/// the point is what shows; the question sits above it in small type; the full explanation is
/// one click away. "Cover key points" hides the points so the user can test their recall.
/// </summary>
public sealed class ReviewSheetViewModel : ObservableObject
{
    private readonly IShellDataSource _source;
    private readonly Func<string, int, Task<string?>> _open;
    private bool _cover;
    private int _count;
    private int _documentCount;
    private string _message = string.Empty;
    private bool _messageIsError;

    public ReviewSheetViewModel(IShellDataSource source, Func<string, int, Task<string?>> open)
    {
        _source = source;
        _open = open;
        ToggleCoverCommand = new RelayCommand(() => Cover = !Cover);
    }

    public ObservableCollection<ReviewGroup> Groups { get; } = [];

    public int Count => _count;

    public bool IsEmpty => _count == 0;

    public bool HasItems => _count > 0;

    /// <summary>"5 key points · 2 documents".</summary>
    public string Summary => string.Format(Localizer.Get("Review.Summary"), _count, _documentCount);

    /// <summary>Self-test mode: key points are covered until each row is uncovered.</summary>
    public bool Cover
    {
        get => _cover;
        set
        {
            if (!Set(ref _cover, value)) return;
            foreach (var row in AllRows())
            {
                row.IsRevealed = false;
                row.NotifyCover();
            }

            OnPropertyChanged(nameof(CoverText));
        }
    }

    public string CoverText => Localizer.Get(_cover ? "Review.Uncover" : "Review.Cover");

    public RelayCommand ToggleCoverCommand { get; }

    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
            OnPropertyChanged(nameof(HasError));
            OnPropertyChanged(nameof(HasNotice));
        }
    }

    public bool HasMessage => !string.IsNullOrWhiteSpace(_message);

    public bool HasError => HasMessage && _messageIsError;

    public bool HasNotice => HasMessage && !_messageIsError;

    public IEnumerable<ReviewRow> AllRows() => Groups.SelectMany(g => g.Rows);

    /// <summary>Design 46, 2-2 (R1): the sheet asks its view to scroll to this row and outline it.</summary>
    public event Action<ReviewRow>? RevealRequested;

    /// <summary>
    /// Design 46, 2-2 (R1): the row of review item <paramref name="id"/>, scrolled to and outlined. The sheet is read
    /// again once when the row is not on it; under "cover key points" this row's point is uncovered, as it was in the
    /// search result. False when the item is gone (R4).
    /// </summary>
    public bool Reveal(string id)
    {
        var row = AllRows().FirstOrDefault(r => r.Id == id);
        if (row is null)
        {
            Refresh();
            row = AllRows().FirstOrDefault(r => r.Id == id);
        }

        if (row is null) return false;
        if (Cover) row.IsRevealed = true;
        RevealRequested?.Invoke(row);
        return true;
    }

    public void Refresh()
    {
        IReadOnlyList<ReviewItem> items;
        try
        {
            items = _source.ReviewItems();
        }
        catch (Exception ex)
        {
            items = [];
            Say(Localizer.Get("Review.LoadFailed") + " " + Localizer.Reason(ex), error: true);
        }

        // review 12-23, item 24: a row being edited keeps the typed text, and an opened or uncovered row stays so
        var before = AllRows().ToDictionary(r => r.Id);
        // documents with the newest item first; inside a document, page order
        var groups = items
            .GroupBy(i => i.Path)
            .OrderByDescending(g => g.Max(i => i.CreatedAt))
            .Select(g =>
            {
                var rows = g.OrderBy(i => i.Page).ThenBy(i => i.CreatedAt)
                    .Select(i => new ReviewRow(i, this).Like(before.GetValueOrDefault(i.Id)))
                    .ToList();
                var title = g.OrderByDescending(i => i.CreatedAt).First().DocumentTitle;
                return new ReviewGroup(title, rows);
            })
            .ToList();

        Groups.Clear();
        foreach (var group in groups) Groups.Add(group);

        _count = items.Count;
        _documentCount = groups.Count;
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid() => Message = string.Empty;

    public void RefreshText()
    {
        Refresh();
        OnPropertyChanged(nameof(CoverText));
    }

    /// <summary>
    /// The sheet as a short Markdown file: per document, one line per page and question, the key
    /// point under it. Full explanations are left out on purpose: this is the version to revise from.
    /// </summary>
    public string BuildExport(DateTime day)
    {
        var text = new StringBuilder()
            .Append("# ").AppendLine(string.Format(Localizer.Get("Review.Export.Title"),
                day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
            .AppendLine();

        foreach (var group in Groups)
        {
            text.Append("## ").AppendLine(group.Title).AppendLine();
            foreach (var row in group.Rows)
            {
                text.AppendLine(string.Format(Localizer.Get("Review.Export.Row"), row.PageText, OneLine(row.Question)));
                text.AppendLine(string.Format(Localizer.Get("Review.Export.Point"), OneLine(row.KeyPoint)));
            }

            text.AppendLine();
        }

        // design 47, 3-3 R7: the quick cards of every document, one more section
        foreach (var cards in _source.AllQuickCards().GroupBy(c => c.DocumentTitle))
            text.Append("## ").AppendLine(string.Format(Localizer.Get("Cards.Title"), cards.Key)).AppendLine().Append(QuickCardsViewModel.ExportRows(cards)).AppendLine();

        return text.ToString().TrimEnd() + Environment.NewLine;
    }

    /// <summary>The view wrote the export file.</summary>
    public void SayExported(string fileName) => Say(string.Format(Localizer.Get("Review.Export.Done"), fileName), error: false);

    public void SayExportFailed(string reason) => Say(Localizer.Get("Review.Export.Failed") + " " + reason, error: true);

    internal void Open(ReviewRow row) => _ = OpenAsync(row);

    private async Task OpenAsync(ReviewRow row)
    {
        Message = string.Empty;
        try
        {
            if (await _open(row.Item.Path, row.Item.Page).ConfigureAwait(true) is { } failure)
                Say(Localizer.Get("Study.OpenFailed") + " " + failure, error: true);
        }
        catch (Exception ex)
        {
            Say(Localizer.Get("Study.OpenFailed") + " " + Localizer.Reason(ex), error: true);
        }
    }

    internal void SaveKeyPoint(ReviewRow row, string text)
    {
        var point = (text ?? string.Empty).Trim();
        if (point.Length == 0)
        {
            Say(Localizer.Get("Review.Error.EmptyPoint"), error: true);
            return;
        }

        string? failure;
        try
        {
            failure = _source.ReviewUpdateKeyPoint(row.Id, point);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is not null)
        {
            Say(Localizer.Get("Review.SaveFailed") + " " + failure, error: true);
            return;
        }

        Message = string.Empty;
        row.IsEditing = false;
        Refresh();
    }

    internal void Delete(ReviewRow row)
    {
        string? failure;
        try
        {
            failure = _source.ReviewRemove(row.Id);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is not null)
        {
            Say(failure, error: true);
            return;
        }

        Message = string.Empty;
        Refresh();
    }

    private void Say(string text, bool error)
    {
        _messageIsError = error;
        Message = string.Empty;   // re-raise even when the same text comes twice
        Message = text;
    }

    /// <summary>A key point or question on one line (the export is a list).</summary>
    private static string OneLine(string text) =>
        string.Join(' ', (text ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
}
