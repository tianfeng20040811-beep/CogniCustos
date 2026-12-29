namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 53, rows 10 and 14: leaving close reading for another page or another file does not lose what was there. The results
/// and the half-typed question of the last few files stay in memory until the program closes, and come back with the file.
/// An action still running is given up as before (design 14, R3).
/// </summary>
public sealed partial class ReaderViewModel
{
    private const int KeptFiles = 5;

    private sealed record KeptReading(string Path, DateTime Written, IReadOnlyList<ReaderExchange> Exchanges, string Question);

    private readonly List<KeptReading> _kept = [];

    /// <summary>Set by the shell: whether a result added to the review sheet is still on it.</summary>
    public Func<string, ReaderExchange, bool>? OnReviewSheet { get; set; }

    /// <summary>Set by the shell: whether a result kept in the knowledge base is still there, by its name.</summary>
    public Func<string, bool>? InKnowledge { get; set; }

    /// <summary>Put away what the open file has. Call it before anything of that file is cleared.</summary>
    private void PutAway()
    {
        if (!_isOpen || DocumentPath.Length == 0) return;
        _kept.RemoveAll(k => Same(k.Path, DocumentPath));
        if (Exchanges.Count == 0 && string.IsNullOrWhiteSpace(Question)) return;
        foreach (var exchange in Exchanges.Where(e => e.IsLooking).ToList())
        {
            // its look-up stops with the file: the button is there again when it comes back
            exchange.IsLooking = false;
            exchange.SetEvidence(null, false, JumpToSource);
        }

        _kept.Add(new KeptReading(DocumentPath, WrittenAt(DocumentPath), Exchanges.ToList(), Question));
        if (_kept.Count > KeptFiles) _kept.RemoveAt(0);
    }

    /// <summary>The file is open again: its results and question return. A file that was changed meanwhile starts empty.</summary>
    private void TakeBack(string path)
    {
        if (_kept.FirstOrDefault(k => Same(k.Path, path)) is not { } kept) return;
        _kept.Remove(kept);
        if (kept.Written != WrittenAt(path)) return;
        foreach (var exchange in kept.Exchanges)
        {
            // taken off the review sheet or out of the knowledge base meanwhile: "added" would no longer be true
            if (exchange.InReview && OnReviewSheet?.Invoke(path, exchange) == false) exchange.InReview = false;
            if (exchange.SavedToKnowledge && InKnowledge?.Invoke(exchange.KnowledgeName) == false) exchange.LeftKnowledge();
            Exchanges.Add(exchange);
        }

        OnPropertyChanged(nameof(HasExchanges));
        Question = kept.Question;
    }

    /// <summary>The student removed this file from the study list: nothing of it stays.</summary>
    public void Forget(string path)
    {
        _kept.RemoveAll(k => Same(k.Path, path));
        if (!_isOpen && Same(_questionFor, path)) (_questionFor, Question) = (string.Empty, string.Empty);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static DateTime WrittenAt(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); }
        catch (Exception) { return default; } // not a readable path: nothing to compare
    }
}
