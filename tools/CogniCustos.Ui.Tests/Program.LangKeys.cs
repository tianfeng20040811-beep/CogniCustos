using System.Text.RegularExpressions;

namespace CogniCustos.Ui.Tests;

/// <summary>12-10, for the line merges (line A adds keys at the end of both files): same count, no key twice.</summary>
internal static partial class Program
{
    private static void LangKeyCountTests()
    {
        Test("language_files_have_the_same_key_count_and_no_repeats", (_, _) =>
        {
            List<string> Keys(string file) => Regex.Matches(File.ReadAllText(FindSourceFile(file)), "x:Key=\"([^\"]+)\"")
                .Select(m => m.Groups[1].Value).ToList();
            var zh = Keys("src/CogniCustos.Ui/Resources/Lang.zh.axaml");
            var en = Keys("src/CogniCustos.Ui/Resources/Lang.en.axaml");
            var twiceZh = zh.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            var twiceEn = en.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Check(twiceZh.Count == 0 && twiceEn.Count == 0, "keys twice: zh " + string.Join(", ", twiceZh) + "; en " + string.Join(", ", twiceEn));
            Check(zh.Count == en.Count, $"zh has {zh.Count} keys, en {en.Count}");
        });

        // design 39, Z4 R1: the sample texts a run without a window uses are the language files' texts, key by key
        Test("sample_texts_equal_the_language_files_key_by_key", (_, _) =>
        {
            Dictionary<string, string> Values(string file) => Regex.Matches(File.ReadAllText(FindSourceFile(file)), "x:Key=\"([^\"]+)\">([^<]*)<")
                .ToDictionary(m => m.Groups[1].Value, m => System.Net.WebUtility.HtmlDecode(m.Groups[2].Value));
            var zh = Values("src/CogniCustos.Ui/Resources/Lang.zh.axaml");
            var en = Values("src/CogniCustos.Ui/Resources/Lang.en.axaml");
            var ms = Values("src/CogniCustos.Ui/Resources/Lang.ms.axaml");
            Check(CogniCustos.Ui.ViewModels.SampleTexts.All.Count == 7, "seven sample keys");
            foreach (var (key, cn, english, malay) in CogniCustos.Ui.ViewModels.SampleTexts.All)
            {
                Check(zh.TryGetValue(key, out var z) && z == cn, $"{key} zh: file '{z}' vs '{cn}'");
                Check(en.TryGetValue(key, out var e) && e == english, $"{key} en: file '{e}' vs '{english}'");
                Check(ms.TryGetValue(key, out var m) && m == malay, $"{key} ms: file '{m}' vs '{malay}'");
            }
        });
    }
}
