using System.Linq;
using System.Text.RegularExpressions;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 12-10 walk-through ruling: a point written in another language than the page (a Chinese restatement of an English
/// slide) is not "not found"; it says so and is counted apart. Matching across languages is line F's kbkeys design.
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

    /// <summary>"这句是中文转述，原文是英文，没有逐句对照" (or the other way round).</summary>
    public static string Line(string point) =>
        Localizer.Get(IsChinese(point) ? "Reader.Evidence.CrossZh" : "Reader.Evidence.CrossEn");

    /// <summary>Appended to the count: "（另有 2 条是换了语言的转述，没有逐句对照）".</summary>
    public static string CountNote(int crossed) =>
        crossed > 0 ? " " + string.Format(Localizer.Get("Reader.Evidence.CrossCount"), crossed) : string.Empty;

    [GeneratedRegex("[A-Za-z]{2,}")]
    private static partial Regex EnglishWord();
}
