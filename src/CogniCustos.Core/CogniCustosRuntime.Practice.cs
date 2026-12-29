using CogniCustos.Contracts;
using CogniCustos.Documents;

namespace CogniCustos.Core;

/// <summary>Design 47, 3-1: opening a round of practice on pages of a file.</summary>
public sealed partial class CogniCustosRuntime
{
    private PracticeStore? _practice;

    /// <summary>The rounds and their answers, in the main database.</summary>
    public PracticeStore Practice => _practice ??= new PracticeStore(Study.DbPath);

    /// <summary>How long the model may take over one multiple-choice question; the next ones are written while the student answers.</summary>
    public TimeSpan PracticeChoiceLimit { get; set; } = TimeSpan.FromSeconds(25);

    /// <summary>
    /// From this size on (billions of parameters; the built-in model counts as 1.5) a local model writes multiple-choice questions. Null: none
    /// does, every question is a gap in a sentence. It stays null until the trial of 3-1 finds a size whose questions a person accepts
    /// (16 of 20).
    /// </summary>
    public double? PracticeChoiceFrom { get; set; }

    private IConstrainedModelProvider? PracticeModel() =>
        PracticeChoiceFrom is { } from && OnDevice.Reasoning(Models) is IConstrainedModelProvider model && !OnDevice.IsUnder(model, from) ? model : null;

    /// <summary>
    /// Reads the chosen pages (R1: the text layer, or what the reader on this computer finds in the picture) and plans the round.
    /// Slow the first time for Word and PowerPoint: call it off the UI thread. <paramref name="why"/> in the answer says why there is none.
    /// </summary>
    public async Task<(PracticeSession? Round, string? Why)> OpenPracticeAsync(string path, string title, IReadOnlyList<int> pages, Random? random = null,
        CancellationToken ct = default)
    {
        string sha;
        var texts = new List<(int Page, string Text)>();
        if (DocumentOpener.TryOpen(path, Root, out var message, Log) is not { } opened) return (null, message);
        using (opened.Book)
        {
            sha = ReaderOcrStore.KeyOf(path);
            var kept = ReaderOcrStore.Load(Root, sha);
            foreach (var page in pages.Distinct().Where(p => p >= 1 && p <= opened.Book.PageCount))
            {
                ct.ThrowIfCancellationRequested();
                var text = opened.Book.Text(page);
                if (string.IsNullOrWhiteSpace(text)) text = kept.TryGetValue(page, out var before) ? before.Text : await FromPictureAsync(opened.Book, page).ConfigureAwait(false);
                texts.Add((page, text));
            }
        }

        var past = Practice.Rounds(path, sha);
        var model = PracticeModel();
        var plan = PracticeRound.Plan(texts, past, model is not null, random ?? Random.Shared);
        return (new PracticeSession(Practice, path, sha, title, plan, model, random ?? Random.Shared, PracticeChoiceLimit, Log), null);

        async Task<string> FromPictureAsync(DocumentBook book, int page)
        {
            if (ProbePagePictures() != VisionAvailability.Ready) return string.Empty;
            var reading = await ReadPagePictureAsync(book.Render(page).ToPng(), ct).ConfigureAwait(false);
            if (!reading.Ok || string.IsNullOrWhiteSpace(reading.Text)) return string.Empty;
            var text = ImagePageText.Mark + " " + reading.Text.Trim();
            try { ReaderOcrStore.Save(Root, sha, page, text, reading.Model); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log?.Invoke("practice: picture text not kept: " + ex.Message); }
            return text;
        }
    }

    /// <summary>R15: the file's rounds, page by page; without the file as it is now nothing is called an old version.</summary>
    public IReadOnlyList<PracticePageLine> PracticeResults(string path)
    {
        var sha = string.Empty;
        try { if (File.Exists(path)) sha = ReaderOcrStore.KeyOf(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return PracticeRound.Lines(Practice.Rounds(path, sha), sha);
    }
}
