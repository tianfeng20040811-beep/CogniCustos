using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 46, 2-4: the one thing a model does with a textbook's terms, and when their book may be read by it.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The model that answers next is not on this computer: then a book kept for this computer gives it no terms (design 55, R22).</summary>
    public bool AnswersElsewhere => Elsewhere(Models.Resolve(ModelRole.Reasoning));

    private static bool Elsewhere(IModelProvider model) =>
        model is FallbackModelProvider chain ? chain.Fallbacks.Append(chain.Primary).Any(m => !OnDevice.Is(m)) : !OnDevice.Is(model);

    /// <summary>
    /// Rule 2: one definition put into "zh" or "en" on the student's click, kept with the term and shown beside the book's own words. A book kept for
    /// this computer goes to a local model only. Null: no model, or what came back is not a translation of it.
    /// </summary>
    public async Task<TermSaid?> SayTermAsync(StoredTerm term, string to, CancellationToken ct = default)
    {
        if (term.Source == BookTermSource.Index || KnowledgeStore is not { } store) return null;
        if (term.Said is { } kept && kept.Language == to) return kept;
        var model = Models.Resolve(ModelRole.Reasoning);
        string? only = null;
        if (Elsewhere(model) && store.KeptFromCloud().Contains(term.DocumentId))
        {
            if (Models.All.FirstOrDefault(m => m.IsAvailable && m.Role == ModelRole.Reasoning && OnDevice.Is(m)) is not { } local) return null;
            model = local;
            only = local.Id;
        }

        if (model is StandbyModelProvider) return null;
        var raw = await TranslateAnswerAsync(term.Word + (to == "zh" ? "：" : ": ") + term.Meaning, to, only, ct).ConfigureAwait(false);
        if (ReadSaid(raw, term, to) is not var (word, meaning)) return null;
        var said = new TermSaid(word, meaning, to, model.Id);
        store.SetTermSaid(term.Id, said);
        return said;
    }

    /// <summary>"word: meaning" as it came back. Not taken when it is still in the other language, says no more than the word, or is far longer than the book's.</summary>
    public static (string Word, string Meaning)? ReadSaid(string? raw, StoredTerm term, string to)
    {
        var text = string.Join(' ', (raw ?? string.Empty).Replace("*", string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var at = text.IndexOfAny([':', '：']);
        if (at is < 1 or > 60) return null;
        var (word, meaning) = (text[..at].Trim(' ', '"', '“', '”', '「', '」', '《', '》'), text[(at + 1)..].Trim());
        if (word.Length == 0 || meaning.Length < 4 || meaning.Length > Math.Max(60, term.Meaning.Length * 5)) return null;
        var chinese = ReaderPromptRules.MostlyChinese(meaning);
        return chinese == (to == "zh") ? (word, meaning) : null;
    }
}
