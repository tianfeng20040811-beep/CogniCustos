using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 25, T1, T2 and T5 (moved forward to batch A2 by the 12-10 ruling, 11.2). Keys that do not pass yet are listed in
/// LanguagePending.txt, so the tests are green from the first day and every key added from now on is checked. The last
/// batch of design 25 empties the list down to its P2 rows. CC_LANG_PENDING_WRITE=1 rewrites the list from what fails now.
/// </summary>
internal static partial class Program
{
    private static readonly string[] PlaceholderAllowed = ["Plan.Guidance.More", "Plan.Names.More"];
    private static readonly string[] ChineseInEnglishAllowed = ["Lang.Chinese", "Lang.Code.Zh"];
    /// <summary>The same in both languages on purpose: an address, not words.</summary>
    private static readonly string[] SameInBothAllowed = ["Settings.Portal.SeedWatermark"];

    /// <summary>The "do not use" column of 4.1 and the words R4–R9 name, without single characters and words with other proper uses.</summary>
    private static readonly string[] BannedChinese =
    [
        "事项", "条目", "无视", "改一下", "待办事项", "到期", "逾期", "数据库", "上传", "收录", "存进知识库", "讲义", "参考资料", "点读", "讲评",
        "提纲", "时段", "学生网络", "网页浏览配置", "自带", "附带", "本地小模型", "本地模型", "主推理模型", "远程", "本地检查", "脱敏", "出站记录",
        "小 AI", "听写", "看图", "认图", "本软件", "软件", "待核实", "您", "尚未", "无法", "是否", "！", "调用", "渲染", "数据源", "沙箱", "抓取",
    ];

    private static readonly string[] BannedEnglish =
    [
        "Pending Items", "Incoming item", "staged", "Dismiss", "due date", "notification", "save to", "slides", "From your materials",
        "source sentence", "Point read", "Commentary", "review table", "time slot", "website", "browsing", "mails", "a mail", "VIP",
        "advertising", "promo", "bundled", "shipped", "this machine", "this device", "Primary Inference Model", "local check", "redact",
        "Outbound record", "bot", "photo", "configure", "Please", "provider", "payload", "token", "prompt", "GET",
    ];

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CogniCustos.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    private static Dictionary<string, string> LanguageFile(string code)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var doc = XDocument.Load(Path.Combine(RepoRoot(), "src", "CogniCustos.Ui", "Resources", $"Lang.{code}.axaml"));
        return doc.Root!.Elements().Where(e => e.Name.LocalName == "String")
            .ToDictionary(e => (string)e.Attribute(x + "Key")!, e => e.Value, StringComparer.Ordinal);
    }

    private static HashSet<string> Pending()
    {
        var path = Path.Combine(RepoRoot(), "tools", "CogniCustos.Ui.Tests", "LanguagePending.txt");
        return File.Exists(path)
            ? File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToHashSet(StringComparer.Ordinal)
            : [];
    }

    private static readonly List<string> FoundNow = [];

    private static void Judge(string test, IEnumerable<string> failing)
    {
        var rows = failing.Select(f => test + "|" + f).Distinct().ToList();
        lock (FoundNow) FoundNow.AddRange(rows);
        var pending = Pending();
        var fresh = rows.Where(r => !pending.Contains(r)).ToList();
        Check(fresh.Count == 0, $"{fresh.Count} not in LanguagePending.txt: {string.Join("; ", fresh.Take(8))}");
    }

    private static bool CjkIn(string s) => s.Any(c => c is >= '㐀' and <= '鿿' or >= '豈' and <= '﫿');

    private static IEnumerable<string> Placeholders(string s) =>
        Regex.Matches(s, @"\{(\d+)(?:[,:][^}]*)?\}").Select(m => m.Groups[1].Value).Distinct().Order();

    private static void LanguageFileTests()
    {
        Test("language_placeholders_match", (_, _) =>
        {
            var zh = LanguageFile("zh");
            var en = LanguageFile("en");
            var failing = zh.Keys.Intersect(en.Keys).Where(k => !PlaceholderAllowed.Contains(k))
                .Where(k => !Placeholders(zh[k]).SequenceEqual(Placeholders(en[k])));
            var missing = zh.Keys.Except(en.Keys).Concat(en.Keys.Except(zh.Keys)).Select(k => "missing:" + k);
            Judge("T1", failing.Concat(missing));
        });

        Test("english_file_has_no_chinese", (_, _) =>
        {
            var en = LanguageFile("en");
            Judge("T2en", en.Where(p => !ChineseInEnglishAllowed.Contains(p.Key) && CjkIn(p.Value)).Select(p => p.Key));
        });

        Test("chinese_file_is_translated", (_, _) =>
        {
            var zh = LanguageFile("zh");
            var en = LanguageFile("en");
            Judge("T2zh", zh.Where(p => !SameInBothAllowed.Contains(p.Key) && en.TryGetValue(p.Key, out var e) && e == p.Value
                                        && Regex.Matches(p.Value, @"[A-Za-z]{2,}").Count >= 3).Select(p => p.Key));
        });

        Test("wording_ban_list", (_, _) =>
        {
            var failing = new List<string>();
            foreach (var (code, file) in new[] { ("zh", LanguageFile("zh")), ("en", LanguageFile("en")) })
            {
                foreach (var (key, value) in file)
                {
                    if (key.StartsWith("Prompt.", StringComparison.Ordinal) || key.StartsWith("Advanced.", StringComparison.Ordinal)) continue;
                    failing.AddRange(Banned(value).Select(w => $"{code}:{key}:{w}"));
                }
            }

            // the program's own sentences in Core (PromptLanguage.L and .A), Prompts.cs aside
            var core = Path.Combine(RepoRoot(), "src", "CogniCustos.Core");
            foreach (var path in Directory.EnumerateFiles(core, "*.cs", SearchOption.AllDirectories))
            {
                if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || path.EndsWith("Prompts.cs", StringComparison.Ordinal)) continue;
                var lines = File.ReadAllLines(path);
                for (var i = 0; i < lines.Length; i++)
                {
                    if (!lines[i].Contains("PromptLanguage.L(", StringComparison.Ordinal) && !lines[i].Contains("PromptLanguage.A(", StringComparison.Ordinal)) continue;
                    var literals = string.Join(" ", Regex.Matches(lines[i], "\"((?:[^\"\\\\]|\\\\.)*)\"").Select(m => m.Groups[1].Value));
                    failing.AddRange(Banned(literals).Select(w => $"core:{Path.GetFileName(path)}:{w}"));
                }
            }

            if (Environment.GetEnvironmentVariable("CC_LANG_PENDING_WRITE") == "1")
            {
                var path = Path.Combine(RepoRoot(), "tools", "CogniCustos.Ui.Tests", "LanguagePending.txt");
                List<string> rows;
                lock (FoundNow) rows = FoundNow.Concat(failing.Select(f => "T5|" + f)).Distinct().Order(StringComparer.Ordinal).ToList();
                File.WriteAllLines(path, new[] { "# design 25, T1, T2, T5: keys that do not pass yet (the last batch of design 25 empties this down to P2)" }.Concat(rows));
            }

            Judge("T5", failing);
        });
    }

    private static IEnumerable<string> Banned(string value)
    {
        foreach (var w in BannedChinese)
            if (value.Contains(w, StringComparison.Ordinal)) yield return w;
        foreach (var w in BannedEnglish)
            if (Regex.IsMatch(value, $@"(?<![A-Za-z]){Regex.Escape(w)}(?![A-Za-z])", w == "GET" ? RegexOptions.None : RegexOptions.IgnoreCase)) yield return w;
    }
}
