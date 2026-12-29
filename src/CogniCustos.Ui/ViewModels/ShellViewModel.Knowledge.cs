using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 06 in the shell: a source tag always goes somewhere (R29), and importing materials opens the
/// reading, preview and confirm dialog (5.3).
/// </summary>
public sealed partial class ShellViewModel
{
    private KnowledgeImportViewModel? _import;

    /// <summary>The import dialog while it is open; null otherwise.</summary>
    public KnowledgeImportViewModel? Import
    {
        get => _import;
        private set
        {
            if (_import is not null) _import.PropertyChanged -= FollowImport;
            if (!Set(ref _import, value)) return;
            if (_import is not null) _import.PropertyChanged += FollowImport;
            _importAside = false;
            ImportPlaceChanged();
        }
    }

    private bool _importAside;

    public bool ImportOpen => _import is not null && !_importAside;

    /// <summary>
    /// Design 53, row 10: reading a scan can take minutes, so the dialog can be put aside; reading goes on, a line on the
    /// knowledge page says how far it is, and a notice says when it waits for the student.
    /// </summary>
    public bool ImportAside => _import is not null && _importAside;

    public string ImportAsideText => _import is not { } import ? string.Empty
        : import.IsPreview ? Localizer.Get(import.ReadyCount > 0 ? "Import.Aside.Ready" : "Import.Aside.Failed")
        : import.Progress;

    public RelayCommand PutImportAsideCommand => _putImportAside ??= new RelayCommand(() => SetImportAside(true), () => _import is { IsReading: true });

    public RelayCommand ShowImportCommand => _showImport ??= new RelayCommand(() => SetImportAside(false));

    private RelayCommand? _putImportAside;
    private RelayCommand? _showImport;

    private void SetImportAside(bool aside)
    {
        if (_import is null || _importAside == aside) return;
        _importAside = aside;
        ImportPlaceChanged();
    }

    private void ImportPlaceChanged()
    {
        OnPropertyChanged(nameof(ImportOpen));
        OnPropertyChanged(nameof(ImportAside));
        OnPropertyChanged(nameof(ImportAsideText));
        _putImportAside?.RaiseCanExecuteChanged();
    }

    private void FollowImport(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(KnowledgeImportViewModel.IsReading) or nameof(KnowledgeImportViewModel.Progress)
            or nameof(KnowledgeImportViewModel.IsPreview))) return;
        OnPropertyChanged(nameof(ImportAsideText));
        _putImportAside?.RaiseCanExecuteChanged();
        if (e.PropertyName == nameof(KnowledgeImportViewModel.IsReading) && _importAside && _import is { IsPreview: true } done)
            Notify(Localizer.Get(done.ReadyCount > 0 ? "Import.Aside.Notice" : "Import.Aside.FailedNotice"));
    }

    /// <summary>The files the student chose: read them with progress, then show the preview. Nothing is written yet.</summary>
    public async Task ImportMaterialsAsync(IReadOnlyList<string> paths)
    {
        // design 47, 3-7: recordings are asked about in a dialog of their own, after the documents of the same choice
        var recordings = paths.Where(_source.IsRecording).ToList();
        if (recordings.Count > 0) paths = paths.Where(p => !_source.IsRecording(p)).ToList();
        _recordingsNext = _recordingsNext.Concat(recordings).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (paths.Count == 0)
        {
            await AskRecordingsAsync().ConfigureAwait(true);
            return;
        }

        if (_import is not null)
        {
            // one is being read or waits for an answer: show it instead of dropping it
            SetImportAside(false);
            return;
        }

        var import = new KnowledgeImportViewModel(_source, ImportFinished);
        Import = import;
        await import.StartAsync(paths).ConfigureAwait(true);
    }

    private void ImportFinished(KnowledgeImportResult? result, bool cancelled)
    {
        Import = null;
        _ = AskRecordingsAsync();
        var knowledge = Study.Knowledge;
        knowledge.Error = string.Empty;
        if (cancelled || result is null)
        {
            knowledge.Notice = Localizer.Get("Import.Cancelled");
            return;
        }

        var first = result.Imported.FirstOrDefault();
        Navigate(NavPage.Study);
        Study.OpenKnowledge(first?.DocumentId ?? string.Empty, null);
        var notice = result.Imported.Count == 1 && result.Failed.Count == 0 && first is not null
            ? string.Format(Localizer.Get("Knowledge.Imported.One"), first.Name, first.Pages, first.Passages)
            : result.Failed.Count == 0
                ? string.Format(Localizer.Get("Knowledge.Imported.Many"), result.Imported.Count)
                : string.Format(Localizer.Get("Knowledge.Imported.Some"), result.Imported.Count, result.Failed.Count);

        // design 46, 2-3 R4, R5: a file imported again says what followed it to the new version.
        // The import line gets a full stop first; Chinese sentences follow without a space.
        var marks = result.Imported.Sum(i => i.MarksCarried);
        var review = result.Imported.Sum(i => i.ReviewMarked);
        // design 46, 2-4: what a textbook gave
        var books = result.Imported.Where(i => i.Terms >= 0).ToList();
        if (marks > 0 || review > 0 || books.Count > 0)
        {
            var chinese = Localizer.Current == Localizer.Chinese;
            var gap = chinese ? string.Empty : " ";
            if (notice.Length > 0 && !"。！？.!?".Contains(notice[^1])) notice += chinese ? "。" : ".";
            if (marks > 0) notice += gap + string.Format(Localizer.Get("Knowledge.Reimport.Marks"), marks);
            if (review > 0) notice += gap + string.Format(Localizer.Get("Knowledge.Reimport.Review"), review);
            if (books.Count > 0)
                notice += gap + (books.Sum(b => b.Terms) is > 0 and var terms ? string.Format(Localizer.Get("Knowledge.Imported.Terms"), terms) : Localizer.Get("Knowledge.Imported.NoTerms"));
        }
        knowledge.Notice = notice;
        Study.Review.Refresh();
    }

    /// <summary>A source tag under an answer was clicked.</summary>
    private Task OpenSourceAsync(SourceChip chip) => OpenKnowledgeAsync(chip.Source.DocumentId, chip.Source.Page, chip, chip.Source.PassageId);

    /// <summary>
    /// R29: (a) a file the reader opens: the reader at that page, only turning the page when it already shows that
    /// file; (b) no file, or a text file: the knowledge base tab with the material selected; (c) the file has
    /// moved: the same, saying so; (d) the material was removed: say so and grey the tag.
    /// </summary>
    public async Task OpenKnowledgeAsync(string documentId, int? page, SourceChip? chip = null, string? passageId = null)
    {
        KnowledgeDocumentInfo? document;
        try { document = _source.KnowledgeDocument(documentId); }
        catch (Exception) { document = null; }

        if (document is null)
        {
            if (chip is not null) chip.IsGone = true;
            Notify(Localizer.Get("Source.Gone"));
            return;
        }

        string? failure = null;
        if (document is { CanOpen: true, Path: { } path })
        {
            if (Reader.IsOpen && string.Equals(Reader.DocumentPath, path, StringComparison.OrdinalIgnoreCase))
            {
                Reader.GoToPage(page ?? 1);
                return;
            }

            if (!Reader.ReadyToLeave()) return;   // another file takes the reader's place and its explanations go (review 12-23, item 23)
            failure = await OpenStudyDocumentAsync(path, page ?? 1).ConfigureAwait(true);
            if (failure is null) return;
        }

        // review 12-23, item 16: the file being read stays open, with its explanations, until the student presses again
        if (!Reader.ReadyToLeave()) return;
        Navigate(NavPage.Study);
        // R29 and R37: the cited passage, marked, not the start of the material (review 12-23, item 20)
        Study.OpenKnowledge(document.Id, document.FileMissing ? Localizer.Get("Source.FileMissing") : failure, page, passageId);
        // a recording has no pages to open: its minute is shown in the knowledge base
        if (document.Origin == KnowledgeOrigin.Recording && page is not null) Study.Knowledge.ShowPreview(document.Id, page, passageId);
    }
}
