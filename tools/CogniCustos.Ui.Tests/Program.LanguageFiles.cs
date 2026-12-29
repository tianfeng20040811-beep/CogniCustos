using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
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
    private static readonly string[] SameInBothAllowed =
    [
        "Settings.Portal.SeedWatermark",
        // the sample practice round is on a lecture written in English: its sentences stay as they stand on the page
        "Demo.Practice.S1", "Demo.Practice.S2", "Demo.Practice.S3", "Demo.Practice.Q2", "Demo.Practice.O2",
    ];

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

        // design 25, T3 (C01): one way of writing dates, whatever the thread's culture. AnswerDates (Core) has its own self-check,
        // "dates S4 (C01 ...)", under the same culture: this project references the interface only
        Test("dates_follow_the_one_format", (_, _) =>
        {
            var failing = new List<string>();
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            var uiCulture = System.Globalization.CultureInfo.CurrentUICulture;
            var was = Localizer.Current;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ms-MY");
                System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("ms-MY");
                var today = new DateTime(2026, 12, 10);
                var fri = new DateTime(2026, 12, 18);
                var block = new ReminderNotice("k", "calendar", "ABC123", fri.AddHours(19), fri.AddHours(20));
                var expected = new Dictionary<string, string[]>
                {
                    [Localizer.Chinese] = ["12月18日 周五", "12月18日 周五 19:00\u201320:00", "12月18日 14:05", "12月18日", "1月5日", "2027年8月1日",
                        "1月5日 08:00", "2027年7月1日 09:30", "2025年12月18日 14:05", "1月1日", "12月18日 周五 19:00\u201320:00"],
                    [Localizer.English] = ["Fri 18 Dec", "Fri 18 Dec, 19:00\u201320:00", "18 Dec, 14:05", "18 Dec", "5 Jan", "1 Aug 2027",
                        "5 Jan, 08:00", "1 Jul 2027, 09:30", "18 Dec 2025, 14:05", "1 Jan", "Fri 18 Dec, 19:00\u201320:00"],
                };
                foreach (var (lang, want) in expected)
                {
                    Localizer.SetLanguage(lang);
                    string[] got =
                    [
                        WhenText.Date(fri), WhenText.Standalone(block, today), WhenText.Stamp(fri.AddHours(14).AddMinutes(5), today),
                        WhenText.StampDay(fri, today), WhenText.StampDay(new DateTime(2027, 1, 5), today), WhenText.StampDay(new DateTime(2027, 8, 1), today),
                        // C11: within the next 180 days no year; past it, and last year, with it; the plan grid's month start; a block
                        WhenText.Stamp(new DateTime(2027, 1, 5, 8, 0, 0), today), WhenText.Stamp(new DateTime(2027, 7, 1, 9, 30, 0), today),
                        WhenText.Stamp(new DateTime(2025, 12, 18, 14, 5, 0), today), WhenText.MonthDay(new DateTime(2027, 1, 1)), WhenText.Block(fri, "19:00", "20:00"),
                    ];
                    for (var i = 0; i < want.Length; i++)
                        if (got[i] != want[i]) failing.Add($"{lang}:{i}:'{got[i]}'");
                    // design 25, section 5 (C11): the forms come from the language files; WhenText's own copy is only for the command line
                    foreach (var key in new[] { "When.Stamp", "When.StampDay", "When.StampYear" })
                        if (!Localizer.HasKey(key)) failing.Add($"{lang}:no {key}");
                }
            }
            finally
            {
                Localizer.SetLanguage(was);
                System.Globalization.CultureInfo.CurrentCulture = culture;
                System.Globalization.CultureInfo.CurrentUICulture = uiCulture;
            }

            Check(failing.Count == 0, "dates not in the one form: " + string.Join("; ", failing));

            // R12: every other date in the view models and Core goes through WhenText or AnswerDates; no slash or dash month-day format
            // is left, written as a format string or inside an interpolation ({x:MM/dd}); the study plan's ShortDate and WhenText's
            // fallback stay, and Core's *Tools.cs, whose text the model reads (R12) (C11 moved the rest and emptied the T3 rows of
            // LanguagePending.txt)
            var found = new List<string>();
            foreach (var dir in new[] { Path.Combine(RepoRoot(), "src", "CogniCustos.Ui", "ViewModels"), Path.Combine(RepoRoot(), "src", "CogniCustos.Core") })
                foreach (var path in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
                {
                    if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
                    var name = Path.GetFileName(path);
                    if (dir.EndsWith("CogniCustos.Core", StringComparison.Ordinal) && name.EndsWith("Tools.cs", StringComparison.Ordinal)) continue;
                    foreach (var line in File.ReadLines(path))
                    {
                        if ((name == "StudyPlanData.cs" && line.Contains("ShortDate(", StringComparison.Ordinal))
                            || (name == "WhenText.cs" && line.Contains("\"M/d ddd\"", StringComparison.Ordinal))) continue;
                        foreach (Match m in Regex.Matches(line, "\"(MM/dd|M/d|MM-dd)[^\"]*\"|\\{[^{}\"]*:(MM/dd|M/d|MM-dd)[^{}\"]*\\}"))
                            found.Add($"{name}:{m.Value.Trim('"')}");
                    }
                }

            Judge("T3", found.Distinct());
        });

        // C11 (R11): the privacy page's times grew from "12-17 14:02" to "12月17日 14:02", and a record from last year carries its
        // year ("2025年12月18日 14:05"); the time column was 92 wide: it now fits its longest time and keeps a gap before the chip
        Test("privacy_record_times_fit_with_their_year_and_keep_clear_of_the_chip", (_, _) =>
        {
            var source = new RecordingSource();
            var now = DateTime.Now;
            var lastYear = (now.Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            source.AccessRows.Add(new PortalAccessRow(new DateTime(now.Year - 1, 12, 18, 14, 5, 0), "read", "elearning.example.edu", "/my/", null, "ok"));
            source.AccessRows.Add(new PortalAccessRow(now.AddMinutes(-1), "read", "elearning.example.edu", "/my/", null, "ok"));
            var (shell, window) = PortalShell(source);
            var failing = new List<string>();
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    shell.SetLanguageCommand.Execute(language);
                    shell.OpenSettingsSection("Section.Privacy");
                    shell.Settings.Privacy.PortalRefreshCommand.Execute(null);
                    Pump();
                    var list = window.GetVisualDescendants().OfType<Avalonia.Controls.ItemsControl>().First(i => i.Name == "PortalAccessRecords");
                    var rows = list.GetVisualDescendants().OfType<Avalonia.Controls.Grid>().Where(g => g.ColumnDefinitions.Count == 3).ToList();
                    if (rows.Count != 2) failing.Add($"{language}: {rows.Count} rows");
                    foreach (var row in rows)
                    {
                        var time = row.Children.OfType<Avalonia.Controls.TextBlock>().First(t => Avalonia.Controls.Grid.GetColumn(t) == 0);
                        var chip = row.Children.OfType<Avalonia.Controls.Border>().First(b => Avalonia.Controls.Grid.GetColumn(b) == 1);
                        using var layout = new Avalonia.Media.TextFormatting.TextLayout(time.Text ?? string.Empty,
                            new Avalonia.Media.Typeface(time.FontFamily, time.FontStyle, time.FontWeight, time.FontStretch), time.FontSize, null);
                        if (layout.WidthIncludingTrailingWhitespace > time.Bounds.Width + 1)
                            failing.Add($"{language}: '{time.Text}' needs {layout.WidthIncludingTrailingWhitespace:0}, gets {time.Bounds.Width:0}");
                        if (time.Bounds.Right + 8 > chip.Bounds.Left)
                            failing.Add($"{language}: '{time.Text}' ends at {time.Bounds.Right:0}, its chip starts at {chip.Bounds.Left:0}");
                    }
                    if (!rows.Any(r => r.Children.OfType<Avalonia.Controls.TextBlock>().Any(t => t.Text?.Contains(lastYear, StringComparison.Ordinal) == true)))
                        failing.Add($"{language}: last year's record does not show its year");
                }
            }
            finally
            {
                window.Close();
                Pump();
            }

            Check(failing.Count == 0, string.Join("; ", failing));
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
                File.WriteAllLines(path, new[] { "# design 25, T1, T2, T5, T8: keys that do not pass yet (the last batch of design 25 empties this down to P2)" }.Concat(rows));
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
