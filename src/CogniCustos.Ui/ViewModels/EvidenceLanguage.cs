using System.Linq;
using System.Text.RegularExpressions;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 12-10 walk-through ruling: a point written in another language than the page (a Chinese restatement of an English
/// slide) is not "not found"; it says so and is counted apart. Design 43: a sentence that may be the one is shown as such.
/// 12-24 (real window): it is said once, in the count under the points; which two languages is not said (the page may be Malay).
/// </summary>
public static partial class EvidenceLanguage
{
    /// <summary>More Chinese characters than English words.</summary>
    public static bool IsChinese(string? text)
    {
        var t = text ?? string.Empty;
        return t.Count(c => c is >= '一' and <= '鿿') > EnglishWord().Matches(t).Count;
    }

    /// <summary>The point and the page it came from are in different languages (an empty source never crosses).</summary>
    public static bool Crosses(string? point, string? source) =>
        !string.IsNullOrWhiteSpace(point) && !string.IsNullOrWhiteSpace(source) && IsChinese(point) != IsChinese(source);

    /// <summary>Appended to the count: "（另有 3 条换了语言，只找到可能的那一句）（另有 2 条是换了语言的转述，没有逐句对照）"; a zero is left out.</summary>
    public static string CountNote(int crossed, int possible = 0) =>
        (possible > 0 ? " " + string.Format(Localizer.Get("Reader.Evidence.PossibleCount"), possible) : string.Empty)
        + (crossed > 0 ? " " + string.Format(Localizer.Get("Reader.Evidence.CrossCount"), crossed) : string.Empty);

    /// <summary>
    /// Design 43, R12: "AI 归纳 · 2/5 条在第 3 页找到了依据" with what was counted apart after it. When every point is in another language than
    /// the page there is nothing to count: that is said, not "0/0" or, with no possible sentence either, "0/5". A flow counts its steps the same way and keeps its own opening words.
    /// </summary>
    /// <param name="total">The points shown, without the ones that repeat a sentence.</param>
    public static string Counted(int found, int possible, int crossed, int total, int page, bool flow = false)
    {
        object[] head = flow ? [Localizer.Get("Reader.Flow.NotChecked")] : [];
        var counted = total - possible - crossed;
        if (total > 0 && crossed == total)
            return string.Format(Localizer.Get(flow ? "Reader.Flow.Cross" : "Reader.Evidence.Cross"), [.. head, page]);
        return counted <= 0 && total > 0
            ? string.Format(Localizer.Get(flow ? "Reader.Flow.NoneCounted" : "Reader.Evidence.NoneCounted"), [.. head, page, possible, total])
            : string.Format(Localizer.Get(flow ? "Reader.Flow.Checked" : "Reader.Evidence.Checked"), [.. head, found, counted, page]) + CountNote(crossed, possible);
    }

    [GeneratedRegex("[A-Za-z]{2,}")]
    private static partial Regex EnglishWord();
}
