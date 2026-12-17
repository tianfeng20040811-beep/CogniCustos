namespace CogniCustos.Core;

/// <summary>Design 42, A and C: what the program itself writes on the guide path.</summary>
public static class GuideAnswers
{
    /// <summary>
    /// R3: the second topic is named under the first when it scored at least nine tenths of the first and has a term in its
    /// title; null otherwise. Only its title is given, never its text.
    /// </summary>
    public static GuideHit? SeeAlso(IReadOnlyList<GuideHit> guide) =>
        guide.Count > 1 && guide[1].Score >= 0.9 * guide[0].Score && guide[1].TitleHits > 0 ? guide[1] : null;

    /// <summary>
    /// R2-R3: the first topic as written under one line that names it, in the topic's own language (the question's, when the
    /// guide has that copy), then the see-also line when there is one.
    /// </summary>
    public static string Page(IReadOnlyList<GuideHit> guide)
    {
        var top = guide[0];
        var en = top.Language == "en";
        var page = (en ? $"From the guide topic \"{top.Title}\":" : $"使用说明《{top.Title}》里写着：") + "\n\n" + top.Body.Trim();
        if (SeeAlso(guide) is { } other)
            page += "\n\n" + (en ? $"See also \"{other.Title}\"." : $"相近的还有《{other.Title}》。");
        return page;
    }

    /// <summary>
    /// R9 (T51): under an answer made from a guide topic, when the question's language is not the screen's, one line says the
    /// button names are the other language's and how to switch; null when the two are the same. The switch is named as the
    /// guide's own topic on languages names it ("the language button at the bottom left (中 / EN)").
    /// </summary>
    public static string? ScreenLanguageLine(string asked, string screen) =>
        asked == screen ? null
        : asked == "en"
            ? "The button names above are the English ones; your screen is in Chinese. Use the language button at the bottom left (中 / EN) to change it."
            : "上面的按钮名是中文界面的叫法，你现在用的是英文界面；点左下角的语言按钮（中 / EN）可以换。";
}
