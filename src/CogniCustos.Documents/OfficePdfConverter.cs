using System.Diagnostics;
using System.Text;
using System.Runtime.Versioning;

namespace CogniCustos.Documents;

/// <summary>
/// Turns a .ppt/.pptx/.doc/.docx into a PDF using the Office install on this machine.
///
/// The conversion runs in a **child PowerShell process**, not in this one, for a measured
/// reason: from .NET 8, <c>CreateInstance(Word.Application)</c> never returns on this machine
/// (a bare 45-line .NET 8 console app reproduces it), while the same call from PowerShell
/// finishes in about two seconds. Because the work happens in another process, the timeout is
/// also a real one — a wedged Office window is killed instead of freezing the reader.
///
/// Nothing here is required for PDFs; without Office, .doc/.docx/.ppt/.pptx report a reason
/// and ask the user to save as PDF.
/// </summary>
public static class OfficePdfConverter
{
    /// <summary>Review B5 (12-07): messages in English when the UI is English (set with the prompt language).</summary>
    public static bool English { get; set; }

    private static string L(string zh, string en) => English ? en : zh;

    private static readonly string[] OfficeExtensions = [".doc", ".docx", ".ppt", ".pptx"];

    internal const string SaveAsZh = "请用 Office 的「另存为 → PDF」导出一份，再用资料精读打开那个 PDF。";
    // 待定 item 26 (12-17): the program's own English sentences never say "Please"
    internal const string SaveAsEn = "Export a copy with Office's \"Save as → PDF\" and open that PDF in Intensive reading.";

    /// <summary>
    /// The converter's own copy, without the "from the internet" mark its original keeps (design 55, R13; review 12-23: File.Copy took it
    /// along): Office would open a marked file in Protected View, where nothing converts it. Macros stay off for both programs.
    /// </summary>
    public static void PrivateCopy(string source, string working)
    {
        using var from = File.OpenRead(source);
        using var to = File.Create(working);
        from.CopyTo(to);
    }

    public static bool IsOfficeDocument(string path) =>
        OfficeExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>How long Word or PowerPoint may take. Its first start on a busy laptop took 20 s (12-24), so 25 s was too little.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>One conversion at a time: a second click on the same file waits and then finds the PDF already made.</summary>
    private static readonly SemaphoreSlim One = new(1, 1);

    /// <summary>"Word" or "PowerPoint": the program that reads this kind of file.</summary>
    public static string ProgramFor(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".doc" or ".docx" ? "Word" : "PowerPoint";

    /// <summary>
    /// Convert to <paramref name="pdfPath"/>. Returns null on success, or a message saying
    /// what stopped it (no Office, a dialog, a broken file).
    /// </summary>
    /// <param name="shell">For tests: the program run in PowerShell's place.</param>
    [SupportedOSPlatform("windows")]
    public static string? TryConvert(string source, string pdfPath, TimeSpan timeout, Action<string>? log = null, string? shell = null)
    {
        if (!OperatingSystem.IsWindows()) return L("只有 Windows 上才能自动转换 Office 文件；请另存为 PDF 再打开。", "Office files can only be converted automatically on Windows; please save as PDF and open that.");
        if (!File.Exists(source)) return L("文件不存在：", "File not found: ") + source;

        // known by its first bytes: Office need not start for it (review 12-23, item 15)
        if (IsProtected(source)) return ProtectedText;

        var powershell = shell ?? PowershellPath();
        if (powershell is null) return L("找不到 PowerShell，无法调用 Office 转换；请另存为 PDF 再打开。", "PowerShell was not found, so Office cannot be used to convert; please save as PDF and open that.");

        One.Wait();
        try
        {
            return File.Exists(pdfPath) && new FileInfo(pdfPath).Length > 0 ? null : Convert(powershell, source, pdfPath, timeout, log);
        }
        finally
        {
            One.Release();
        }
    }

    private static string? Convert(string powershell, string source, string pdfPath, TimeSpan timeout, Action<string>? log)
    {
        var program = ProgramFor(source);
        var directory = Path.GetDirectoryName(pdfPath)!;
        var probePath = Path.Combine(directory, ProbeName);
        var mark = "conv-" + Guid.NewGuid().ToString("N")[..8];
        // Convert a private copy: Office holds the file open while it works, and the user's
        // original must not be locked (or touched) by our reading of it.
        var working = Path.Combine(directory, mark + Path.GetExtension(source).ToLowerInvariant());
        // the PDF gets its own name only when it is whole: what a stopped run left would be opened the next time (12-24)
        var made = Path.Combine(directory, mark + ".pdf");
        try
        {
            Directory.CreateDirectory(directory);
            var scriptPath = Path.Combine(directory, "office-to-pdf.ps1");
            File.WriteAllText(scriptPath, Script, new UTF8Encoding(true));
            PrivateCopy(source, working);
            File.SetAttributes(working, FileAttributes.Normal); // a read-only original: the copy could not be deleted again

            var resultPath = Path.Combine(directory, "conv-result.txt");
            try { File.Delete(resultPath); } catch { }

            // UseShellExecute: the child gets its own (hidden) console. Measured on this
            // machine, Word started by a console-less WinExe sits on its startup screen and
            // never opens the document — the same script from a console finishes in seconds.
            var start = new ProcessStartInfo(powershell)
            {
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            foreach (var argument in new[]
                     {
                         "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                         "-File", scriptPath,
                         "-Source", working,
                         "-Target", made,
                         "-Result", resultPath,
                     })
            {
                start.ArgumentList.Add(argument);
            }

            log?.Invoke("powershell: starting conversion");
            using var process = Process.Start(start);
            if (process is null) return L("无法启动 PowerShell。", "PowerShell could not be started.");

            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                // A wedged Office window is the common case; killing the child is the whole
                // point of running it out of process.
                try { process.Kill(entireProcessTree: true); } catch { }
                Remember(probePath, "FAIL " + Today() + " " + program + " timeout");
                return NoAnswer(program, (int)timeout.TotalSeconds);
            }

            var text = ReadIfExists(resultPath);
            log?.Invoke("powershell: " + text.Replace("\r", " ").Replace("\n", " | ").Trim());

            if (text.StartsWith("OK", StringComparison.Ordinal) && File.Exists(made) && new FileInfo(made).Length > 0)
            {
                File.Move(made, pdfPath, overwrite: true);
                Remember(probePath, "OK " + Today());
                return null;
            }

            // a file that cannot be opened says nothing about Word or PowerPoint on this computer (12-24)
            if (!text.StartsWith("ERR open", StringComparison.Ordinal)) Remember(probePath, "FAIL " + Today() + " " + program);
            return Reason(text, program);
        }
        catch (Exception ex)
        {
            log?.Invoke("conversion: " + ex.GetType().Name + ": " + ex.Message);
            return L("转换失败：", "Conversion failed: ") + Innermost(ex).Message;
        }
        finally
        {
            foreach (var file in new[] { working, made })
                try { File.Delete(file); } catch { }
        }
    }

    /// <summary>The verdict of the last run in the data folder's <c>reader</c> folder, for 「检查这台电脑」 only. It stops nothing (12-24: one
    /// file with a password used to stop every Word and PowerPoint file for the rest of the day).</summary>
    public const string ProbeName = "office-bridge.txt";

    private static string Today() => DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Review 12-23, item 27: one sentence for a file with an open password, whatever its kind.</summary>
    public static string ProtectedText => L("这份文件设了打开密码，本应用读不了加密的文件。请另存一份不带密码的，再打开那一份。",
        "This file has an open password, and protected files cannot be read here. Save a copy without the password and open that copy.");

    /// <summary>
    /// A .docx or .pptx is a zip; one with an open password is an OLE container instead (its zip is encrypted inside). An old .doc
    /// or .ppt is always such a container, so nothing can be told there.
    /// </summary>
    public static bool IsProtected(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is not (".docx" or ".pptx")) return false;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> head = stackalloc byte[4];
            if (file.ReadAtLeast(head, 4, throwOnEndOfStream: false) != 4 || !head.SequenceEqual((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0]))
                return false;
            // an old .doc renamed to .docx starts the same way; only a protected one holds this stream
            if (file.Length > 200L * 1024 * 1024) return false;
            var all = new byte[file.Length];
            file.Position = 0;
            file.ReadExactly(all);
            return all.AsSpan().IndexOf(Encoding.Unicode.GetBytes("EncryptedPackage")) >= 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>What the script said ("ERR start/open/save: …"), in the student's words. Office's own text goes to the log.</summary>
    public static string Reason(string result, string program)
    {
        if (result.StartsWith("ERR open", StringComparison.Ordinal))
            return L($"{program} 打不开这个文件，可能设了打开密码，或者已经损坏。先用 {program} 打开看看。能打开的话，用「另存为 → PDF」导出一份，再用资料精读打开那个 PDF。",
                $"{program} could not open this file; it may have a password or be damaged. Try it in {program} first. If it opens there, export a copy with \"Save as → PDF\" and open that PDF in Intensive reading.");
        if (result.StartsWith("ERR save", StringComparison.Ordinal))
            return L($"{program} 打开了这个文件，但没有存成 PDF。\n" + SaveAsZh, $"{program} opened this file but made no PDF.\n" + SaveAsEn);
        return L($"这台电脑上的 {program} 用不了，可能没有安装，或者还没有激活。可以用 WPS 或网页版 Office 打开这个文件，导出成 PDF，再用资料精读打开那个 PDF。",
            $"{program} cannot be used on this computer; it may not be installed or activated. Open the file in WPS or Office on the web, export it as PDF, and open that PDF in Intensive reading.");
    }

    /// <summary>It was still working, or waiting behind a window of its own, when the time was up.</summary>
    public static string NoAnswer(string program, int seconds) =>
        L($"等了 {seconds} 秒，{program} 还没有转好，这次先停了。打开 {program} 看看有没有要点掉的提示，再试一次。\n" + SaveAsZh,
            $"{program} was not finished after {seconds} seconds, so this was stopped. Open {program}, close any message it shows, and try again.\n" + SaveAsEn);

    /// <summary>Remember today's verdict so a repeat attempt fails immediately.</summary>
    private static void Remember(string path, string value)
    {
        try { File.WriteAllText(path, value); } catch { }
    }

    private static string ReadIfExists(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// PowerShell 7 when it is there, else the Windows PowerShell 5.1 that every Windows has (the script runs in both).
    /// .NET 8 itself blocks forever on creating Word (measured).
    /// </summary>
    private static string? PowershellPath()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "PowerShell", "7", "pwsh.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "PowerShell", "7-preview", "pwsh.exe"),
        };

        foreach (var candidate in candidates)
            if (File.Exists(candidate)) return candidate;

        var onPath = WhereIs("pwsh.exe");
        if (onPath is not null) return onPath;

        var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        return File.Exists(legacy) ? legacy : null;
    }

    private static string? WhereIs(string executable)
    {
        try
        {
            foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = Path.Combine(directory.Trim(), executable);
                if (File.Exists(candidate)) return candidate;
            }
        }
        catch
        {
            // a malformed PATH is not fatal; the fixed locations above are tried first
        }

        return null;
    }

    /// <summary>
    /// The bridge. Word and PowerPoint are opened invisibly, the document is exported to PDF,
    /// everything is closed, and the outcome is printed on one line so the parent can read it.
    /// 12-24: it has to work in Windows PowerShell 5.1, the only one most computers have. PowerPoint used to stop there on
    /// <c>DisplayAlerts = 0</c> (not a value of its own list), so no slides opened without PowerShell 7.
    /// </summary>
    private const string Script = """
        param($Source, $Target, $Result)

        $ErrorActionPreference = 'Stop'
        if (-not $Source -or -not $Target) {
            if ($Result) { Set-Content -Path $Result -Value 'ERR start: missing arguments' -Encoding utf8 }
            exit 1
        }

        $ext = [IO.Path]::GetExtension($Source).ToLowerInvariant()
        $app = $null
        $doc = $null
        $stage = 'start'
        $message = 'ERR start: unknown failure'
        $word = $ext -eq '.doc' -or $ext -eq '.docx'

        try {
            # Close and Quit take no arguments: Windows PowerShell 5.1 wants [ref] for Word's, PowerShell 7 does not
            if ($word) {
                $app = New-Object -ComObject Word.Application
                $app.Visible = $false
                $app.DisplayAlerts = 0
                $app.AutomationSecurity = 3
                $stage = 'open'
                # positional: named arguments hang on some machines. The fifth is a password nobody uses: a file that has one
                # then fails at once instead of waiting behind a hidden window that asks for it; other files ignore it
                $doc = $app.Documents.Open($Source, $false, $true, $false, 'no-password-given')
                $stage = 'save'
                $doc.SaveAs2($Target, 17)
                $doc.Close()
                $app.Quit()
            }
            else {
                # PowerPoint is one program for everybody: New-Object gives the one the student may have open. Its other
                # presentations stay, and it is closed again only when it was started here
                $was = @(Get-Process -Name POWERPNT -ErrorAction SilentlyContinue).Count -gt 0
                $app = New-Object -ComObject PowerPoint.Application
                # no macros, as for Word; the student's own PowerPoint gets its setting back
                $macros = $app.AutomationSecurity
                $app.AutomationSecurity = 3
                $stage = 'open'
                # the password in the same way, after two colons
                $doc = $app.Presentations.Open($Source + '::no-password-given::', -1, 0, 0)
                $stage = 'save'
                $doc.SaveAs($Target, 32)
                $doc.Close()
                $app.AutomationSecurity = $macros
                if (-not $was -and $app.Presentations.Count -eq 0) { $app.Quit() }
            }

            if (Test-Path -LiteralPath $Target) { $message = 'OK ' + (Get-Item -LiteralPath $Target).Length }
            else { $message = 'ERR save: no output file' }
        }
        catch {
            $message = 'ERR ' + $stage + ': ' + $_.Exception.Message
            if ($app -ne $null) {
                if ($word) { try { $app.Quit() } catch { } }
                else {
                    if ($doc -ne $null) { try { $doc.Close() } catch { } }
                    if ($macros -ne $null) { try { $app.AutomationSecurity = $macros } catch { } }
                    try { if (-not $was -and $app.Presentations.Count -eq 0) { $app.Quit() } } catch { }
                }
            }
        }

        if ($Result) { Set-Content -Path $Result -Value $message -Encoding utf8 }
        Write-Output $message
        if ($message.StartsWith('OK')) { exit 0 } else { exit 1 }
        """;

    private static Exception Innermost(Exception ex)
    {
        var current = ex;
        while (current.InnerException is { } inner) current = inner;
        return current;
    }
}
