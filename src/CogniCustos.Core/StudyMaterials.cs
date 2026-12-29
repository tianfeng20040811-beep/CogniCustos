using CogniCustos.Contracts;
using CogniCustos.Documents;

namespace CogniCustos.Core;

/// <summary>Design 31, R17: a material that can be suggested: the stored row and the file found for it.</summary>
public sealed record MaterialFile(KnowledgeDocument Document, string File);

/// <summary>
/// Design 31, R21: one material suggested for a task, at the page asked about most in Close reading. With no question
/// on it, <see cref="Page"/> is null and <see cref="Asked"/> 0 (it opens at page 1).
/// </summary>
public sealed record MaterialSuggestion(long DocumentId, string Name, int? Page, int Asked);

/// <summary>
/// Design 31, part B: which of the student's materials go with a task, matched by course code (R14–R21). Worked out
/// each time and never stored (R22); it does not change what the planner places (R25).
/// </summary>
public static class StudyMaterials
{
    /// <summary>R20: at most this many per task.</summary>
    public const int PerTask = 2;

    /// <summary>
    /// R17: the materials that can be suggested: kind <c>material</c> or <c>textbook</c> whose file is found and opens in Close reading.
    /// Summaries, review points, web pages and materials whose file is gone are left out. Reads the disk, so it is not
    /// part of the pure matching below.
    /// </summary>
    public static IReadOnlyList<MaterialFile> Candidates(IEnumerable<KnowledgeDocument> documents, string root)
    {
        var list = new List<MaterialFile>();
        foreach (var document in documents)
        {
            if (document.Kind is not ("material" or "textbook")) continue;
            if (KnowledgeFiles.Find(document, root) is not { } file || !DocumentOpener.IsSupported(file)) continue;
            list.Add(new MaterialFile(document, file));
        }

        return list;
    }

    /// <summary>
    /// R16: a material's codes: from its name (extension kept), then from the folder its file is in; for a file that came along from
    /// another computer (design 49, 5-4) that is the folder it had there, since here they all lie in materials\.
    /// </summary>
    public static IReadOnlyList<string> CodesOf(MaterialFile material)
    {
        var folder = Path.GetFileName(Path.GetDirectoryName(material.Document.Path ?? material.File) ?? string.Empty);
        return CourseCodes.All(material.Document.Name).Concat(CourseCodes.All(folder)).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// R18: the same code, or the same but for one letter at the end of one side ("CAT304W" and "CAT304" match;
    /// "CAT304W" and "CAT304E" do not).
    /// </summary>
    public static bool Match(string a, string b) =>
        string.Equals(a, b, StringComparison.Ordinal) || OneLetterMore(a, b) || OneLetterMore(b, a);

    private static bool OneLetterMore(string longer, string shorter) =>
        shorter.Length > 0 && longer.Length == shorter.Length + 1 && char.IsAsciiLetter(longer[^1]) && char.IsAsciiDigit(shorter[^1])
        && longer.StartsWith(shorter, StringComparison.Ordinal);

    /// <summary>
    /// R15 and R18–R21: the materials for one task title (a task's, or a plan block's calendar entry, which carries the
    /// task's name), the ones asked about first, at most <see cref="PerTask"/>. Empty when the title has no code or no
    /// material matches; nothing says "none found".
    /// </summary>
    public static IReadOnlyList<MaterialSuggestion> For(string? title, IReadOnlyList<MaterialFile> materials, IReadOnlyList<AskedPage> asked)
    {
        var codes = CourseCodes.All(title);
        if (codes.Count == 0 || materials.Count == 0) return [];

        var found = new List<(MaterialFile Material, (int Page, int Count)? Top)>();
        var seen = new HashSet<long>();
        foreach (var material in materials)
        {
            var own = CodesOf(material);
            if (!codes.Any(c => own.Any(o => Match(c, o))) || !seen.Add(material.Document.Id)) continue;
            found.Add((material, TopPage(material, asked)));
        }

        // R20: asked about first (the page's count, most first); then, and for the rest, the newest import; then name and id
        return found
            .OrderBy(f => f.Top is null ? 1 : 0)
            .ThenByDescending(f => f.Top?.Count ?? 0)
            .ThenByDescending(f => f.Material.Document.ImportedAt)
            .ThenBy(f => f.Material.Document.Name, StringComparer.Ordinal)
            .ThenBy(f => f.Material.Document.Id)
            .Take(PerTask)
            .Select(f => new MaterialSuggestion(f.Material.Document.Id, f.Material.Document.Name, f.Top?.Page, f.Top?.Count ?? 0))
            .ToList();
    }

    /// <summary>
    /// R19: the page of this material asked about most (the lower page on a tie) and how often. A question counts when it
    /// was asked under the stored path or under the file found (full paths, case not minded; the two added up); pages
    /// outside 1..<see cref="KnowledgeDocument.Pages"/> are left out (no upper limit when that is 0).
    /// </summary>
    private static (int Page, int Count)? TopPage(MaterialFile material, IReadOnlyList<AskedPage> asked)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (FullPath(material.Document.Path) is { } stored) paths.Add(stored);
        if (FullPath(material.File) is { } file) paths.Add(file);
        var pages = material.Document.Pages;
        var counts = new Dictionary<int, int>();
        foreach (var row in asked)
        {
            if (row.Page < 1 || (pages > 0 && row.Page > pages) || row.Count <= 0) continue;
            if (FullPath(row.Path) is not { } path || !paths.Contains(path)) continue;
            counts[row.Page] = counts.GetValueOrDefault(row.Page) + row.Count;
        }

        if (counts.Count == 0) return null;
        var top = counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key).First();
        return (top.Key, top.Value);
    }

    private static string? FullPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
