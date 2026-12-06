using System.Text;
using CogniCustos.Core;
using CogniCustos.Portal.Windows;

namespace CogniCustos.Sample;

/// <summary>
/// Development command: open the portal login window once, then save the raw HTML of every page the
/// crawler reads. The saved pages are what the extractors are written against — real markup instead
/// of guesses. Nothing is imported here, and no cookie value is written to disk.
///
///   CogniCustos.Sample.exe --portal-capture &lt;directory&gt; [seed-url]
/// </summary>
internal static class PortalCapture
{
    /// <summary>True when the folder or any folder above it holds a ".git" folder or file (a work tree or a worktree link).</summary>
    public static bool InsideGitWorkTree(string folder)
    {
        for (var dir = new DirectoryInfo(Path.GetFullPath(folder)); dir is not null; dir = dir.Parent)
        {
            var git = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git)) return true;
        }

        return false;
    }

    public static int Run(string[] args)
    {
        // the console is GBK on a Chinese Windows; without this the Chinese lines print as garbage
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* a redirected console may refuse */ }

        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("--portal-capture 需要 Windows（WebView2）。");
            return 2;
        }

        // design 03, C3 (PT11): captured pages hold real course content, so the folder is always named, and never one
        // inside a git work tree (where it could be committed by accident)
        var index = Array.IndexOf(args, "--portal-capture");
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            Console.WriteLine("--portal-capture <folder>: name a folder outside any repository for the captured pages.");
            return 2;
        }

        var outDir = Path.GetFullPath(args[index + 1]);
        if (InsideGitWorkTree(outDir))
        {
            Console.WriteLine("Refused: that folder is inside a git work tree; captured pages must not end up in a repository.");
            return 2;
        }

        Directory.CreateDirectory(outDir);

        // USM runs Moodle under a course-site prefix: "/my/" at the host root does not exist,
        // "/sidang2627/my/" does. The seed is a parameter for exactly this reason.
        var seed = args.FirstOrDefault(a => a.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                                            || a.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                   ?? "https://elearning.usm.my/sidang2627/my/";

        // a sandboxed run (or a test) may not be allowed to write under %LOCALAPPDATA%
        var profileIndex = Array.IndexOf(args, "--portal-profile");
        var profile = profileIndex >= 0 && profileIndex + 1 < args.Length
            ? Path.GetFullPath(args[profileIndex + 1])
            : WebView2PortalLogin.DefaultProfileDirectory;

        Console.WriteLine("等一下会打开一个浏览器窗口：在里面登录，登录成功后点「完成登录」。");
        Console.WriteLine($"  种子地址：{seed}");
        Console.WriteLine($"  样本目录：{outDir}");
        Console.WriteLine($"  浏览器档案：{profile}（第二次运行通常不用再登录）");

        var login = WebView2PortalLogin.RunAsync(new PortalLoginOptions(seed, profile, PortalLoginTexts.Default))
            .GetAwaiter().GetResult();

        // the end and the cookie names (never values): this is the command line, where they help diagnose a sign-in
        Console.WriteLine($"登录：{login.End} {login.Diagnostics}");
        if (!login.Ok) return 2;

        var session = new PortalSession();
        session.Replace(login.Cookies);
        Console.WriteLine($"  会话主机：{string.Join(", ", session.Hosts)}");

        var seedHost = new Uri(seed).Host;
        var allowed = new List<string> { seedHost };
        var labels = seedHost.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (labels.Length >= 3) allowed.Add(string.Join('.', labels[^2..]));

        // the same spacing as the app: one request at a time, 300-500 ms apart
        var reader = new PortalReader(new PortalFetcher(), () => allowed, session, new PortalThrottle());
        var scan = new PortalCrawler(reader).ScanAsync(seed).GetAwaiter().GetResult();
        Console.WriteLine("抓取：" + scan.Summary);
        foreach (var note in scan.Notes) Console.WriteLine("  说明：" + note);

        if (scan.Pages.Count == 0)
        {
            Console.WriteLine("没有读到任何页面——Cookie 很可能没有被门户接受。");
            Console.WriteLine("  会话主机：" + (session.IsEmpty ? "(空)" : string.Join(", ", session.Hosts)));
            Console.WriteLine("  已知 Cookie：" + login.Diagnostics);
            Console.WriteLine("  请把这几行发给我，我按 Cookie 的 domain/path 判断是被过滤了还是登录没生效。");
        }

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var report = new StringBuilder();
        report.AppendLine("# portal capture " + DateTime.Now.ToString("O"));
        report.AppendLine($"seed    : {seed}");
        report.AppendLine($"hosts   : {string.Join(", ", session.Hosts)}");
        report.AppendLine($"summary : {scan.Summary}");

        for (var i = 0; i < scan.Pages.Count; i++)
        {
            var page = scan.Pages[i];
            var kind = PortalCrawler.KindOf(page.Url).ToString().ToLowerInvariant();
            var name = $"{stamp}-{i + 1:00}-{kind}-{Slug(page.Url)}.html";
            var path = Path.Combine(outDir, name);
            File.WriteAllText(path, page.Html, new UTF8Encoding(false));
            report.AppendLine($"page    : {page.Url} → {name} ({page.Html.Length:N0} chars)");
            Console.WriteLine($"  已保存 {name}");
        }

        // The extractors also need: the upcoming view (it carries times) and each assignment page
        // (it carries the due time and the submission status).
        var extras = new List<(string Name, string Url)>();
        var calendarPage = scan.Pages.FirstOrDefault(p => PortalCrawler.KindOf(p.Url) == PortalPageKind.Calendar);
        if (calendarPage is not null)
        {
            var upcoming = calendarPage.Url.Replace("view=month", "view=upcoming", StringComparison.OrdinalIgnoreCase);
            if (!string.Equals(upcoming, calendarPage.Url, StringComparison.OrdinalIgnoreCase))
                extras.Add(("calendar-upcoming", upcoming));
        }

        var assignments = scan.Pages
            .SelectMany(p => PortalLinks.Extract(p.Html, p.Url))
            .Where(l => l.Url.AbsolutePath.Contains("/mod/assign/view.php", StringComparison.OrdinalIgnoreCase))
            .Select(l => (Url: l.Url.ToString(), Id: ActivityId(l.Url.ToString())))
            .Where(x => x.Id is not null)
            .GroupBy(x => x.Id!)
            .Select(g => g.First())
            .Take(30)
            .ToList();

        foreach (var assignment in assignments) extras.Add(("assign-" + assignment.Id, assignment.Url));

        foreach (var (extraName, extraUrl) in extras)
        {
            var extra = reader.ReadAsync(extraUrl).GetAwaiter().GetResult();
            if (!extra.Ok)
            {
                Console.WriteLine($"  {extraName} 读不到：{extra.Detail}");
                report.AppendLine($"extra   : {extraUrl} FAILED {extra.Detail}");
                continue;
            }

            var fileName = $"{stamp}-x-{extraName}.html";
            File.WriteAllText(Path.Combine(outDir, fileName), extra.Html, new UTF8Encoding(false));
            report.AppendLine($"extra   : {extraUrl} → {fileName}");
            Console.WriteLine($"  已保存 {fileName}");
        }

        foreach (var document in scan.Documents)
        {
            report.AppendLine($"document: {document.Url}  text='{document.Text}'  why={document.Why}");
        }

        foreach (var note in scan.Notes) report.AppendLine("note    : " + note);
        foreach (var skipped in scan.Skipped.Take(40)) report.AppendLine($"skipped : {skipped.Url} ({skipped.Why})");

        var reportPath = Path.Combine(outDir, $"{stamp}-report.txt");
        File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false));

        Console.WriteLine($"完成：{scan.Pages.Count} 个页面，{scan.Documents.Count} 个文件链接。报告：{reportPath}");
        return scan.Pages.Count > 0 ? 0 : 1;
    }

    private static string Slug(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return "page";
        var text = uri.AbsolutePath.Trim('/').Replace('/', '-');
        if (text.Length == 0) text = uri.Host;
        foreach (var c in Path.GetInvalidFileNameChars()) text = text.Replace(c, '-');
        return text.Length > 60 ? text[..60] : text;
    }

    /// <summary>The activity id in a Moodle URL ("…/mod/assign/view.php?id=37787" → "37787").</summary>
    private static string? ActivityId(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        var match = System.Text.RegularExpressions.Regex.Match(url, @"[?&]id=(?<id>\d+)");
        return match.Success ? match.Groups["id"].Value : null;
    }
}
