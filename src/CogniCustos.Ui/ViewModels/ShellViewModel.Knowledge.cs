using CogniCustos.Ui.Localization;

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
            if (!Set(ref _import, value)) return;
            OnPropertyChanged(nameof(ImportOpen));
        }
    }

    public bool ImportOpen => _import is not null;

    /// <summary>The files the student chose: read them with progress, then show the preview. Nothing is written yet.</summary>
    public async Task ImportMaterialsAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        var import = new KnowledgeImportViewModel(_source, ImportFinished);
        Import = import;
        await import.StartAsync(paths).ConfigureAwait(true);
    }

    private void ImportFinished(KnowledgeImportResult? result, bool cancelled)
    {
        Import = null;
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
        knowledge.Notice = result.Imported.Count == 1 && result.Failed.Count == 0 && first is not null
            ? string.Format(Localizer.Get("Knowledge.Imported.One"), first.Name, first.Pages, first.Passages)
            : result.Failed.Count == 0
                ? string.Format(Localizer.Get("Knowledge.Imported.Many"), result.Imported.Count)
                : string.Format(Localizer.Get("Knowledge.Imported.Some"), result.Imported.Count, result.Failed.Count);
    }

    /// <summary>A source tag under an answer was clicked.</summary>
    private Task OpenSourceAsync(SourceChip chip) => OpenKnowledgeAsync(chip.Source.DocumentId, chip.Source.Page, chip);

    /// <summary>
    /// R29: (a) a file the reader opens: the reader at that page, only turning the page when it already shows that
    /// file; (b) no file, or a text file: the knowledge base tab with the material selected; (c) the file has
    /// moved: the same, saying so; (d) the material was removed: say so and grey the tag.
    /// </summary>
    public async Task OpenKnowledgeAsync(string documentId, int? page, SourceChip? chip = null)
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

        if (document is { CanOpen: true, Path: { } path })
        {
            if (Reader.IsOpen && string.Equals(Reader.DocumentPath, path, StringComparison.OrdinalIgnoreCase))
            {
                Reader.GoToPage(page ?? 1);
                return;
            }

            if (await OpenStudyDocumentAsync(path, page ?? 1).ConfigureAwait(true) is null) return;
        }

        Navigate(NavPage.Study);
        Study.OpenKnowledge(document.Id, document.FileMissing ? Localizer.Get("Source.FileMissing") : null);
    }
}
