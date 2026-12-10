using System.Text;

namespace CogniCustos.Report;

/// <summary>
/// Design 36, 5.1:
///
///   CogniCustos.Report schema &lt;out.md&gt; [--source &lt;SqliteSchema.cs&gt;]
///   CogniCustos.Report facts &lt;repo root&gt; &lt;out.md&gt; &lt;numbers.csv&gt; [--selftest-log f] [--uitest-log f] [--check-log f] [--release-check f]
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        if (args.Length >= 2 && args[0] == "schema")
        {
            var source = Option(args, "--source") ?? FindSchemaSource();
            var text = SchemaReport.Render(source, out var summary);
            Write(args[1], text);
            Console.WriteLine(summary);
            return 0;
        }

        if (args.Length >= 4 && args[0] == "facts")
        {
            var facts = new FactsReport(args[1])
            {
                SelftestLog = Option(args, "--selftest-log"),
                UitestLog = Option(args, "--uitest-log"),
                CheckLog = Option(args, "--check-log"),
                ReleaseCheck = Option(args, "--release-check"),
            };
            var (markdown, csv, missing) = facts.Build();
            Write(args[2], markdown);
            Write(args[3], csv, bom: true);
            Console.WriteLine($"facts: {facts.Rows.Count} numbers, {missing} [UNVERIFIED]");
            return 0;
        }

        Console.WriteLine("usage:");
        Console.WriteLine("  CogniCustos.Report schema <out.md> [--source <SqliteSchema.cs>]");
        Console.WriteLine("  CogniCustos.Report facts <repo root> <out.md> <numbers.csv> [--selftest-log f] [--uitest-log f] [--check-log f] [--release-check f]");
        return 2;
    }

    private static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>SqliteSchema.cs in the repository above this tool, for the version history.</summary>
    private static string? FindSchemaSource()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "src", "CogniCustos.Core", "SqliteSchema.cs");
            if (File.Exists(path)) return path;
        }

        return null;
    }

    private static void Write(string path, string text, bool bom = false)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(bom));
    }
}
