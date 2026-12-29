using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One file in the import dialog: its name and where it stands (waiting, reading, the preview result).</summary>
public sealed class KnowledgeImportRow : ObservableObject
{
    private string _state = string.Empty;
    private KnowledgeImportItem? _item;
    private bool _isTextbook;
    private bool _textbookSet;

    public KnowledgeImportRow(string path)
    {
        Path = path;
        Name = System.IO.Path.GetFileName(path);
        _state = Localizer.Get("Import.Reading.Waiting");
    }

    public string Path { get; }
    public string Name { get; private set; }

    public string State
    {
        get => _state;
        set => Set(ref _state, value ?? string.Empty);
    }

    public KnowledgeImportItem? Item
    {
        get => _item;
        set
        {
            if (!Set(ref _item, value) || value is null) return;
            Name = value.Name;
            // read again, a textbook starts ticked; a change of the language brings the same item back and keeps the student's tick
            if (!_textbookSet) (_textbookSet, _isTextbook) = (true, value.WasTextbook);
            OnPropertyChanged(nameof(ShowsTextbook));
            OnPropertyChanged(nameof(IsTextbook));
            OnPropertyChanged(nameof(TextbookNote));
            OnPropertyChanged(nameof(HasTextbookNote));
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(Notes));
            OnPropertyChanged(nameof(HasNotes));
            OnPropertyChanged(nameof(Failed));
            OnPropertyChanged(nameof(FailureText));
            State = value.Problem == KnowledgeImportProblem.None
                ? string.Format(Localizer.Get("Import.Row.Ready"), value.Pages, value.Passages)
                : string.Empty;
        }
    }

    public bool Failed => _item is { Problem: not KnowledgeImportProblem.None };

    public string FailureText => _item?.Problem switch
    {
        null or KnowledgeImportProblem.None => string.Empty,
        KnowledgeImportProblem.NotFound => Localizer.Get("Import.Problem.NotFound"),
        KnowledgeImportProblem.Unsupported => Localizer.Get("Import.Problem.Unsupported"),
        KnowledgeImportProblem.TooLarge => Localizer.Get("Import.Problem.TooLarge"),
        KnowledgeImportProblem.NoText => Localizer.Get("Import.Problem.NoText")
                                         + (_item.NoVision ? " " + Localizer.Get("Import.Problem.NoVision") : string.Empty),
        KnowledgeImportProblem.Protected => Localizer.Get("Import.Problem.Protected"),
        KnowledgeImportProblem.Unreadable => Localizer.Get(_item.IsOffice ? "Import.Problem.UnreadableOffice" : "Import.Problem.Unreadable"),
        _ => Localizer.Get("Import.Problem.Unreadable"),
    };

    /// <summary>Pages without text (R4), a replacement (R5), the Office caution (R3).</summary>
    public string Notes
    {
        get
        {
            if (_item is not { Problem: KnowledgeImportProblem.None } item) return string.Empty;
            var lines = new List<string>();
            if (item.ImagePages.Length > 0) lines.Add(string.Format(Localizer.Get("Import.Row.ImagePages"), item.ImagePages));
            if (item.ImageSkipped > 0) lines.Add(string.Format(Localizer.Get("Import.Row.ImageSkipped"), item.ImageSkipped));
            if (item.EmptyPages.Count > 8)
                lines.Add(string.Format(Localizer.Get("Import.Row.EmptyPagesMore"), string.Join("、", item.EmptyPages.Take(8)), item.EmptyPages.Count));
            else if (item.EmptyPages.Count > 0)
                lines.Add(string.Format(Localizer.Get("Import.Row.EmptyPages"), string.Join(", ", item.EmptyPages)));
            if (item.Replaces) lines.Add(Localizer.Get("Import.Row.Replaces"));
            if (item.IsOffice) lines.Add(Localizer.Get("Import.Row.Office"));
            return string.Join("\n", lines);
        }
    }

    public bool HasNotes => Notes.Length > 0;

    // ---- design 46, 2-4 R1: 「这是教材」 ----

    /// <summary>A file with more pages than this is worth asking about; it is never ticked for the student.</summary>
    public const int LongFile = 150;

    public bool ShowsTextbook => _item is { Problem: KnowledgeImportProblem.None };

    public bool IsTextbook
    {
        get => _isTextbook;
        set
        {
            if (!Set(ref _isTextbook, value)) return;
            OnPropertyChanged(nameof(TextbookNote));
            OnPropertyChanged(nameof(HasTextbookNote));
        }
    }

    /// <summary>Ticked: what is kept of the book. Not ticked and a long file: that it may be one.</summary>
    public string TextbookNote => !ShowsTextbook ? string.Empty
        : _isTextbook ? Localizer.Get("Import.Textbook.Note")
        : _item!.Pages > LongFile ? string.Format(Localizer.Get("Import.Textbook.Long"), _item.Pages) : string.Empty;

    public bool HasTextbookNote => TextbookNote.Length > 0;
}

/// <summary>
/// The import dialog (design 06, 5.3): reading with progress and cancel, a preview, and the student's
/// confirmation, which is what writes (R2: no proposal card). Cancelling at any point writes nothing (R7).
/// </summary>
public sealed class KnowledgeImportViewModel : ObservableObject
{
    private readonly IShellDataSource _source;
    private readonly Action<KnowledgeImportResult?, bool> _done;
    private CancellationTokenSource? _reading;
    private KnowledgeImportPreview? _preview;
    private KnowledgeImportRow? _progress;
    private bool _isReading;
    private bool _isAdding;
    private bool _cloudAllowed;
    private string _failure = string.Empty;

    /// <param name="done">Called when the dialog closes: the result of adding (null when cancelled), and whether it was cancelled.</param>
    public KnowledgeImportViewModel(IShellDataSource source, Action<KnowledgeImportResult?, bool> done)
    {
        _source = source;
        _done = done;
        ConfirmCommand = new RelayCommand(() => _ = ConfirmAsync(), () => CanConfirm);
        CancelCommand = new RelayCommand(Cancel, () => !_isAdding);
    }

    public ObservableCollection<KnowledgeImportRow> Rows { get; } = [];

    public bool IsReading
    {
        get => _isReading;
        private set
        {
            if (!Set(ref _isReading, value)) return;
            Notify();
        }
    }

    /// <summary>The file being read and how far, on one line.</summary>
    public string Progress => (_progress ?? Rows.FirstOrDefault()) is { } row ? row.Name + "  " + row.State : string.Empty;

    public bool IsPreview => !_isReading && _preview is not null;

    public bool IsAdding
    {
        get => _isAdding;
        private set
        {
            if (!Set(ref _isAdding, value)) return;
            Notify();
        }
    }

    public string Title => Localizer.Get(_isReading ? "Import.Reading.Title" : "Import.Preview.Title");

    public int ReadyCount => _preview?.Items.Count(i => i.Problem == KnowledgeImportProblem.None) ?? 0;

    public bool CanConfirm => IsPreview && !_isAdding && ReadyCount > 0;

    public string ConfirmText => _isAdding ? Localizer.Get("Import.Adding")
        : ReadyCount > 1 ? string.Format(Localizer.Get("Import.Confirm.Many"), ReadyCount)
        : Localizer.Get("Import.Confirm.One");

    /// <summary>
    /// What adding does. When every file to add came with a mail, the general line's cloud sentence would say the opposite of the
    /// switch under it (12-17 window pass), so only its first half is said and the switch says the rest.
    /// </summary>
    public string Note => Localizer.Get(OnlyFromMail ? "Import.Note.Mail" : "Import.Note");

    private bool OnlyFromMail => _preview is { FromMail: true } preview
                                 && preview.Items.Where(i => i.Problem == KnowledgeImportProblem.None).All(i => i.FromMail);

    /// <summary>Design 55, R22: a file to add came with a mail, so the preview asks whether a cloud model may read it too.</summary>
    public bool ShowsCloud => IsPreview && _preview?.FromMail == true;

    /// <summary>R22: 「云端模型也可以看」, off until the student turns it on (mail often holds names and marks).</summary>
    public bool CloudAllowed
    {
        get => _cloudAllowed;
        set => Set(ref _cloudAllowed, value);
    }

    public string CloudText => Localizer.Get("Import.Cloud");

    public string CloudNote => Localizer.Get("Import.Cloud.Note");

    public string TrimmedText => _preview?.Trimmed == true ? Localizer.Get("Import.TooMany") : string.Empty;

    public bool HasTrimmed => TrimmedText.Length > 0;

    public string Failure
    {
        get => _failure;
        private set
        {
            if (!Set(ref _failure, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasFailure));
        }
    }

    public bool HasFailure => _failure.Length > 0;

    public RelayCommand ConfirmCommand { get; }
    public RelayCommand CancelCommand { get; }

    /// <summary>Reads the chosen files off the UI thread; nothing is written until the student confirms.</summary>
    public async Task StartAsync(IReadOnlyList<string> paths)
    {
        Rows.Clear();
        _progress = null;
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)) Rows.Add(new KnowledgeImportRow(path));
        _preview = null;
        CloudAllowed = false;
        Failure = string.Empty;
        _reading?.Cancel();
        var reading = _reading = new CancellationTokenSource();
        IsReading = true;
        var progress = new Progress<KnowledgeReadProgress>(p =>
        {
            // a report posted late (after the preview arrived) must not cover the result
            if (p.File < 1 || p.File > Rows.Count || Rows[p.File - 1].Item is not null || reading.IsCancellationRequested) return;
            Rows[p.File - 1].State = p.Converting ? Localizer.Get("Import.Reading.Converting")
                : p.Pages > 0 ? string.Format(Localizer.Get(p.FromPictures ? "Import.Reading.Picture" : "Import.Reading.Page"), p.Page, p.Pages)
                : Localizer.Get("Import.Reading.Waiting");
            _progress = Rows[p.File - 1];
            OnPropertyChanged(nameof(Progress));
        });

        KnowledgeImportPreview preview;
        try
        {
            preview = await _source.KnowledgeReadAsync(Rows.Select(r => r.Path).ToList(), progress, reading.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            preview = new KnowledgeImportPreview(string.Empty,
                Rows.Select(r => new KnowledgeImportItem(r.Path, r.Name, KnowledgeImportProblem.Unreadable, 0, 0, [], false, false)).ToList(), false);
            Console.Error.WriteLine("[kb] import: " + ex.Message);   // the library's words are for the log
            Failure = string.Format(Localizer.Get("Import.Failed"), Localizer.Reason(ex));
        }

        if (reading.IsCancellationRequested) return;
        _preview = preview;
        // design 55, Fable 12-17 ⑥: files from mail read again start with the answer they had (on only when every one had a yes);
        // the switch stays in sight, so the student sees it and can change it
        CloudAllowed = preview.FromMail && preview.Items.Where(i => i.FromMail && i.Problem == KnowledgeImportProblem.None).All(i => i.WasCloud);
        for (var i = 0; i < Rows.Count; i++)
            Rows[i].Item = preview.Items.FirstOrDefault(item => string.Equals(item.Path, Rows[i].Path, StringComparison.OrdinalIgnoreCase))
                           ?? new KnowledgeImportItem(Rows[i].Path, Rows[i].Name,
                               preview.Id.Length == 0 ? KnowledgeImportProblem.NotAvailable : KnowledgeImportProblem.Unreadable, 0, 0, [], false, false);
        IsReading = false;
        Notify();
    }

    private async Task ConfirmAsync()
    {
        if (!CanConfirm || _preview is not { } preview) return;
        IsAdding = true;
        Failure = string.Empty;
        KnowledgeImportResult result;
        try
        {
            // design 55, R22: the answer about the cloud goes only with files from mail; the others keep the default
            var textbooks = Rows.Where(r => r.ShowsTextbook && r.IsTextbook).Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            result = await _source.KnowledgeImportAsync(preview.Id, preview.FromMail ? _cloudAllowed : null, textbooks).ConfigureAwait(true);
            if (preview.FromMail) result = result with { KeptHere = !_cloudAllowed };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[kb] import: " + ex.Message);
            result = new KnowledgeImportResult([], [], Localizer.WriteFailed(Localizer.Reason(ex)));
        }

        IsAdding = false;
        if (result.Imported.Count == 0)
        {
            Failure = string.Format(Localizer.Get("Import.Failed"), result.Failure ?? result.Failed.FirstOrDefault()?.Name ?? "?");
            return;
        }

        _preview = null;
        _done(result, false);
    }

    /// <summary>Cancel while reading or on the preview: the read text is dropped and nothing is written.</summary>
    public void Cancel()
    {
        if (_isAdding) return;
        _reading?.Cancel();
        if (_preview is { Id.Length: > 0 } preview)
        {
            try { _source.KnowledgeDiscard(preview.Id); } catch (Exception) { }
        }
        _preview = null;
        IsReading = false;
        _done(null, true);
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(IsPreview));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(ReadyCount));
        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(ConfirmText));
        OnPropertyChanged(nameof(TrimmedText));
        OnPropertyChanged(nameof(HasTrimmed));
        OnPropertyChanged(nameof(ShowsCloud));
        OnPropertyChanged(nameof(CloudText));
        OnPropertyChanged(nameof(CloudNote));
        OnPropertyChanged(nameof(Note));
        ConfirmCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
    }

    public void RefreshText()
    {
        Notify();
        foreach (var row in Rows)
        {
            var item = row.Item;
            row.Item = null;
            if (item is not null) row.Item = item;
        }
    }
}
