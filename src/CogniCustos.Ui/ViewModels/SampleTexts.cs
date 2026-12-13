namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 39, Z4 (R1): the sample data's seven sentences, the same pairs as the language files. The window takes them from
/// the language files; a run without a window (no language files loaded) takes them from here. The interface tests check
/// that each pair equals the language files.
/// </summary>
public static class SampleTexts
{
    public static readonly IReadOnlyList<(string Key, string Zh, string En)> All =
    [
        ("Sample.Format", "示例：{0}", "Sample: {0}"),
        ("Sample.Task.Review", "复习 ABC123 第 3–4 章", "Review ABC123 chapters 3-4"),
        ("Sample.Task.Outline", "写小组项目大纲", "Draft the group project outline"),
        ("Sample.Event.Test", "ABC123 第一次测验", "ABC123 Test 1"),
        ("Sample.Card.Meeting", "小组项目讨论", "Group project meeting"),
        ("Sample.Card.Place", "图书馆讨论室 2", "Library discussion room 2"),
        ("Sample.Card.Note", "示例数据，不是从邮件或网页读到的。", "Sample data, not read from any mail or page."),
    ];

    /// <summary>The text for <paramref name="key"/>: the language file when it is loaded in that language and has the key, else this pair in <paramref name="chinese"/> or English.</summary>
    public static string Get(string key, bool chinese)
    {
        // the language file only when it is loaded in the language asked for (in the window they are the same)
        var loaded = CogniCustos.Ui.Localization.Localizer.Current == (chinese ? CogniCustos.Ui.Localization.Localizer.Chinese : CogniCustos.Ui.Localization.Localizer.English);
        if (loaded && CogniCustos.Ui.Localization.Localizer.HasKey(key)) return CogniCustos.Ui.Localization.Localizer.Get(key);
        var pair = All.First(p => p.Key == key);
        return chinese ? pair.Zh : pair.En;
    }

    /// <summary>A sample title: 「示例：…」 / "Sample: …" around the text of <paramref name="key"/>.</summary>
    public static string Title(string key, bool chinese) => string.Format(Get("Sample.Format", chinese), Get(key, chinese));
}
