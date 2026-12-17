namespace CogniCustos.Core;

/// <summary>
/// Design 31, part B on the runtime: the materials that can be suggested and the questions counted by page, each read
/// once (R22), and how many suggestions a plan's tasks get (step 12: the plan's answer says so).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>R17: kind <c>material</c>, its file found and opening in Close reading. Empty without a knowledge store.</summary>
    public IReadOnlyList<MaterialFile> SuggestableMaterials() =>
        KnowledgeStore is { } store ? StudyMaterials.Candidates(store.Documents(), Root) : [];

    /// <summary>
    /// Step 12: how many material suggestions the plan page shows for these task titles (the sum over them). 0 when there
    /// is nothing to match or the knowledge base cannot be read: the plan's answer then says nothing about materials.
    /// </summary>
    private int MaterialSuggestionCount(IEnumerable<string> titles)
    {
        try
        {
            var materials = SuggestableMaterials();
            if (materials.Count == 0) return 0;
            var asked = Study.AskedPages();
            return titles.Sum(t => StudyMaterials.For(t, materials, asked).Count);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"[materials] not counted: {ex.Message}");
            return 0;
        }
    }

    /// <summary>The suggestions on the plan page come from these tasks (the review's work, as the page shows it).</summary>
    private int MaterialSuggestionCount(PlanReview review) => MaterialSuggestionCount(review.Work.Select(w => w.Task.Title));
}
