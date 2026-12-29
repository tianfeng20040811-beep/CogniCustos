namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 39, Z4 (R1): the sample data's seven sentences, the same in each language as the language files. They are kept here
/// as well because a sample left in another language is known by its words, and only one language file is loaded at a time.
/// The interface tests check that each one equals the language files.
/// </summary>
public static class SampleTexts
{
    public static readonly IReadOnlyList<(string Key, string Zh, string En, string Ms)> All =
    [
        ("Sample.Format", "示例：{0}", "Sample: {0}",
            "Contoh: {0}"),
        ("Sample.Task.Review", "复习 ABC123 第 3–4 章", "Review ABC123 chapters 3-4",
            "Ulang kaji ABC123 bab 3-4"),
        ("Sample.Task.Outline", "写小组项目大纲", "Draft the group project outline",
            "Draf rangka projek kumpulan"),
        ("Sample.Event.Test", "ABC123 第一次测验", "ABC123 Test 1",
            "ABC123 Ujian 1"),
        ("Sample.Card.Meeting", "小组项目讨论", "Group project meeting",
            "Mesyuarat projek kumpulan"),
        ("Sample.Card.Place", "图书馆讨论室 2", "Library discussion room 2",
            "Bilik perbincangan 2, perpustakaan"),
        ("Sample.Card.Note", "示例数据，不是从邮件或网页读到的。", "Sample data, not read from any mail or page.",
            "Data contoh, bukan dibaca daripada mana-mana e-mel atau halaman."),
    ];

    /// <summary>The interface languages the samples are written in. A sample may have been left in any of them (design 49, 5-2).</summary>
    public static readonly IReadOnlyList<string> Languages = ["zh", "en", "ms"];

    /// <summary>The text for <paramref name="key"/> in <paramref name="language"/> ("zh", "en" or "ms").</summary>
    public static string Get(string key, string language)
    {
        var (_, zh, en, ms) = All.First(p => p.Key == key);
        return language switch { "zh" => zh, "ms" => ms, _ => en };
    }

    /// <summary>A sample title: 「示例：…」 / "Sample: …" / "Contoh: …" around the text of <paramref name="key"/>.</summary>
    public static string Title(string key, string language) => string.Format(Get("Sample.Format", language), Get(key, language));
}
