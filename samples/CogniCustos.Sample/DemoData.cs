using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 35, E1 (steps 1, 2 and 5): build a demo data folder from nothing, the same way every time.
///
///   CogniCustos.exe --demo-data &lt;root&gt; [--reset] [--lang en|zh] [--model builtin|ollama:&lt;name&gt;] [--gpu]
///
/// The data goes to &lt;root&gt;\home, the made-up files to &lt;root&gt;\files, the report to &lt;root&gt;\demo-data.log.
/// Exit codes: 0 all fine; 1 a check failed (overlap, a file that does not read back, a search that misses);
/// 2 refused or wrong usage, nothing touched; 3 the database is in use ("Close the app first").
/// </summary>
internal static class DemoData
{
    public const string Marker = "demo-data.json";
    public const string Domain = "abc-uni.example";

    /// <summary>The slots the live demo adds things into (35, E1): preset entries must keep clear of them.</summary>
    private static readonly (string Start, string End, string What)[] Reserved =
    [
        ("09:00", "11:00", "mail"), ("14:00", "16:00", "mail"), ("12:30", "13:30", "added by hand"),
        ("16:30", "18:00", "picture"), ("20:00", "21:00", "voice"),
    ];

    private sealed record Options(string Root, bool Reset, string Lang, string ModelSource, string OllamaModel, bool Gpu);

    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        var options = Parse(args, out var usage);
        if (options is null)
        {
            Console.WriteLine(usage);
            Console.WriteLine("usage: --demo-data <root> [--reset] [--lang en|zh] [--model builtin|ollama:<name>] [--gpu]");
            return 2;
        }

        var log = new StringBuilder();
        void Say(string line)
        {
            Console.WriteLine(line);
            log.AppendLine(line);
        }

        int Finish(int code)
        {
            try { File.WriteAllText(Path.Combine(options.Root, "demo-data.log"), log.ToString(), new UTF8Encoding(false)); }
            catch (Exception ex) { Console.Error.WriteLine("could not write demo-data.log: " + ex.Message); }
            return code;
        }

        var home = Path.Combine(options.Root, "home");
        var files = Path.Combine(options.Root, "files");
        var refusal = Refuse(options, home);
        if (refusal is not null)
        {
            // refused: nothing is touched, not even the log
            Console.WriteLine("refused: " + refusal);
            return 2;
        }

        Directory.CreateDirectory(options.Root);
        Say($"demo data for {options.Root}");
        Say($"time     : {DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}");
        Say($"options  : lang {options.Lang}, model {(options.ModelSource == "ollama" ? "ollama:" + options.OllamaModel : "builtin")}, gpu {(options.Gpu ? "on" : "off")}");

        if (options.Reset)
        {
            if (InUse(home))
            {
                Say("Close the app first. / 先关掉程序。");
                return Finish(3);
            }

            try
            {
                DeleteFolder(home);
                DeleteFolder(files);
            }
            catch (IOException)
            {
                Say("Close the app first. / 先关掉程序。");
                return Finish(3);
            }

            Say("reset    : home and files removed");
        }

        var today = DateTime.Today;
        var failures = new List<string>();

        // step 1: settings and the two markers first, so the window's first-run samples never go in
        Directory.CreateDirectory(Path.Combine(home, "state"));
        var settingsPath = Path.Combine(home, "state", "settings.json");
        SettingsStore.Update(settingsPath, s => s with
        {
            UiLanguage = options.Lang,
            UseThunderbird = false,
            CloudEnabled = false,
            PortalDailyRead = false,
            LocalModelSource = options.ModelSource,
            OllamaModel = options.ModelSource == "ollama" ? options.OllamaModel : s.OllamaModel,
            UseGpu = options.Gpu,
        });
        File.WriteAllText(Path.Combine(home, "state", "sample-seeded"), DateTime.Now.ToString("O", CultureInfo.InvariantCulture));
        File.WriteAllText(Path.Combine(home, "state", Marker), JsonSerializer.Serialize(new
        {
            created = DateTime.Now.ToString("O", CultureInfo.InvariantCulture),
            lang = options.Lang,
            model = options.ModelSource == "ollama" ? "ollama:" + options.OllamaModel : "builtin",
            gpu = options.Gpu,
            design = "35 E1",
        }, new JsonSerializerOptions { WriteIndented = true }));
        Say("settings : written (cloud off, Thunderbird off, daily portal read off)");

        Environment.SetEnvironmentVariable(DataHome.RootVariable, home);
        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home(), borrowLocalModel: false);

        var zh = options.Lang == "zh";
        string T(string en, string cn) => zh ? cn : en;
        var blocks = new (int Day, string Title)[]
        {
            (0, T("ABC214 online tutorial", "ABC214 线上辅导课")),
            (2, T("ABC123 group discussion", "ABC123 小组讨论")),
            (5, T("Badminton", "羽毛球")),
        };
        var tasks = new (int Day, string Title)[]
        {
            (2, T("ABC123 Assignment 1 report", "ABC123 作业 1 报告")),
            (4, T("ABC214 Lab report 3", "ABC214 实验报告 3")),
            (6, T("Revise ABC123 chapters 5-6", "复习 ABC123 第 5–6 章")),
        };
        foreach (var (day, title) in blocks)
            runtime.Schedule.AddAsync(Date(today, day), "18:30", "19:30", title, null).GetAwaiter().GetResult();
        foreach (var (day, title) in tasks)
            runtime.Tasks.AddPlannedAsync(title, Date(today, day), "short", null).GetAwaiter().GetResult();

        var storedBlocks = runtime.Schedule.ListRangeAsync("0000-01-01", "9999-12-31").GetAwaiter().GetResult();
        var storedTasks = runtime.Tasks.ListAsync().GetAwaiter().GetResult();
        Say($"schedule : {storedBlocks.Count} entries");
        Say($"tasks    : {storedTasks.Count}");

        // step 2: the made-up files, then the two PDFs into the knowledge base the way the window imports them
        var written = DemoFiles.WriteAll(files, today);
        Say($"files    : {string.Join(", ", written.Select(Path.GetFileName))}");
        var notice = DemoFiles.NoticeLines(today);
        Say($"notice   : {notice[0]} | {notice[1]}");

        var source = new RuntimeShellDataSource(runtime, vision);
        var pdfs = new[] { Path.Combine(files, DemoFiles.CoursePlan), Path.Combine(files, DemoFiles.LectureNotes) };
        var preview = source.KnowledgeReadAsync(pdfs).GetAwaiter().GetResult();
        var expectedPages = new Dictionary<string, int> { [DemoFiles.CoursePlan] = 2, [DemoFiles.LectureNotes] = 3 };
        foreach (var item in preview.Items)
        {
            var file = Path.GetFileName(item.Path);
            Say($"read     : {file} -> {item.Problem}, pages {item.Pages}, passages {item.Passages}"
                + (item.EmptyPages.Count > 0 ? $", no text on {string.Join(",", item.EmptyPages)}" : ""));
            if (item.Problem != KnowledgeImportProblem.None
                || (expectedPages.TryGetValue(file, out var want) && item.Pages != want)
                || item.EmptyPages.Count > 0)
                failures.Add($"{file} did not read back as {(expectedPages.TryGetValue(file, out var w) ? w : 0)} pages with text");
        }

        var result = source.KnowledgeImportAsync(preview.Id).GetAwaiter().GetResult();
        foreach (var added in result.Imported) Say($"knowledge: {added.Name} ({added.Pages} pages, {added.Passages} passages)");
        if (result.Failure is not null) failures.Add("knowledge import: " + result.Failure);
        if (result.Imported.Count != 2) failures.Add($"knowledge import: {result.Imported.Count} of 2 materials stored");

        // the search the demo relies on, without a model
        CheckSearch(runtime, "Test 1", DemoFiles.CoursePlan, 2, Say, failures);
        CheckSearch(runtime, "泛化", DemoFiles.LectureNotes, 2, Say, failures);

        // preset entries against each other and against the slots the demo adds into
        foreach (var problem in Overlaps(storedBlocks)) failures.Add(problem);

        // only made-up domains in anything generated
        var generated = string.Join("\n", blocks.Select(b => b.Title).Concat(tasks.Select(t => t.Title)).Concat(notice)
            .Concat(DemoFiles.CoursePlanPages().SelectMany(p => p)).Concat(DemoFiles.LectureNotePages().SelectMany(p => p)));
        var domains = OtherDomains(generated);
        Say(domains.Count == 0 ? $"domains  : none other than {Domain}" : $"domains  : {string.Join(", ", domains)}");
        if (domains.Count > 0) failures.Add("other domains in the generated text");

        Say($"counts   : schedule {storedBlocks.Count}, tasks {storedTasks.Count}, materials {source.KnowledgeDocuments().Count}, files {written.Count}");
        foreach (var f in failures) Say("FAILED   : " + f);
        Say(failures.Count == 0 ? "demo data: OK" : $"demo data: {failures.Count} problem(s)");
        return Finish(failures.Count == 0 ? 0 : 1);
    }

    private static Options? Parse(string[] args, out string usage)
    {
        usage = "";
        var rest = args.SkipWhile(a => a != "--demo-data").Skip(1).ToList();
        if (rest.Count == 0 || rest[0].StartsWith("--", StringComparison.Ordinal))
        {
            usage = "missing <root>";
            return null;
        }

        var root = Path.GetFullPath(rest[0]);
        var reset = false; var gpu = false; var lang = "en"; var source = "builtin"; var ollama = "";
        for (var i = 1; i < rest.Count; i++)
        {
            switch (rest[i])
            {
                case "--reset": reset = true; break;
                case "--gpu": gpu = true; break;
                case "--lang" when i + 1 < rest.Count && rest[i + 1] is "en" or "zh": lang = rest[++i]; break;
                case "--model" when i + 1 < rest.Count:
                    var m = rest[++i];
                    if (m == "builtin") source = "builtin";
                    else if (m.StartsWith("ollama:", StringComparison.Ordinal) && m.Length > 7) { source = "ollama"; ollama = m[7..]; }
                    else { usage = "unknown --model " + m; return null; }
                    break;
                default:
                    usage = "unknown option " + rest[i];
                    return null;
            }
        }

        return new Options(root, reset, lang, source, ollama, gpu);
    }

    /// <summary>Why this folder is refused, or null. Refusals touch nothing.</summary>
    private static string? Refuse(Options options, string home)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(local) && IsUnder(options.Root, local))
            return $"{options.Root} is under %LOCALAPPDATA%, where the student's own data lives";
        var marker = Path.Combine(home, "state", Marker);
        var hasData = Directory.Exists(home) && Directory.EnumerateFileSystemEntries(home).Any();
        if (hasData && !File.Exists(marker))
            return $"{home} holds data that this command did not make (no state\\{Marker})";
        if (File.Exists(marker) && !options.Reset)
            return "demo data is already there; add --reset to build it again";
        return null;
    }

    private static bool IsUnder(string path, string folder)
    {
        var p = Path.GetFullPath(path).TrimEnd('\\', '/') + "\\";
        var f = Path.GetFullPath(folder).TrimEnd('\\', '/') + "\\";
        return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The database is held open by a running app: an exclusive open fails.</summary>
    private static bool InUse(string home)
    {
        var db = Path.Combine(home, "state", "cognicustos.db");
        if (!File.Exists(db)) return false;
        try
        {
            using var _ = new FileStream(db, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private static string Date(DateTime today, int days) => today.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static void CheckSearch(CogniCustosRuntime runtime, string query, string file, int page, Action<string> say, List<string> failures)
    {
        var hits = runtime.Knowledge.SearchAsync(query, 5).GetAwaiter().GetResult();
        var first = hits.FirstOrDefault();
        var ok = first is not null && first.Page == page
                 && (first.Source.Contains(Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase)
                     || first.Source.Contains(file, StringComparison.OrdinalIgnoreCase));
        say($"search   : \"{query}\" -> {(first is null ? "no hit" : $"{first.Source} p.{first.Page}")}{(ok ? "" : $" (wanted {file} p.{page})")}");
        if (!ok) failures.Add($"search \"{query}\" did not put {file} page {page} first");
    }

    /// <summary>Preset entries that overlap each other on a day, or that sit in a slot the demo adds into.</summary>
    internal static IReadOnlyList<string> Overlaps(IReadOnlyList<ScheduleBlock> blocks)
    {
        var problems = new List<string>();
        for (var i = 0; i < blocks.Count; i++)
        {
            var a = blocks[i];
            foreach (var (start, end, what) in Reserved)
                if (Cross(a.Start, a.End, start, end))
                    problems.Add($"{a.Title} {a.Date} {a.Start}-{a.End} sits in the {what} slot {start}-{end}");
            for (var j = i + 1; j < blocks.Count; j++)
            {
                var b = blocks[j];
                if (a.Date == b.Date && Cross(a.Start, a.End, b.Start, b.End))
                    problems.Add($"{a.Title} and {b.Title} overlap on {a.Date}");
            }
        }

        return problems;
    }

    // HH:mm strings compare in time order
    private static bool Cross(string s1, string e1, string s2, string e2) =>
        string.CompareOrdinal(s1, e2) < 0 && string.CompareOrdinal(s2, e1) < 0;

    internal static IReadOnlyList<string> OtherDomains(string text) =>
        Regex.Matches(text, @"\b[a-z0-9][a-z0-9-]*(?:\.[a-z0-9-]+)*\.(?:com|net|org|edu|io|my|cn|uk|example|test|local)\b", RegexOptions.IgnoreCase)
            .Select(m => m.Value.ToLowerInvariant())
            .Where(d => d != Domain && !d.EndsWith("." + Domain, StringComparison.Ordinal))
            .Distinct()
            .ToList();
}
