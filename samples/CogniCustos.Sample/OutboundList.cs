using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Print the outbound record the way the privacy section of the settings page reads it, without
/// opening a window:
///
///   CogniCustos.Sample.exe --outbound-list [dataFolder]
///
/// The rows come through the same data source the page uses (RuntimeShellDataSource.OutboundRecords),
/// newest first, so a test run can show that one cloud request adds a row to the page (plan C9).
/// It only reads the record and sends nothing.
/// </summary>
public static class OutboundList
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        var index = Array.IndexOf(args, "--outbound-list");
        var folder = index + 1 < args.Length && !args[index + 1].StartsWith('-') ? args[index + 1] : null;
        var root = AppRuntime.Home(folder);
        var (runtime, _) = AppRuntime.Build(root);
        var source = new RuntimeShellDataSource(runtime);
        var rows = source.OutboundRecords(PrivacyViewModel.Shown).OrderByDescending(r => r.At).ToList();

        Console.WriteLine($"data    : {root}");
        Console.WriteLine($"records : {rows.Count} (the privacy section shows the newest {PrivacyViewModel.Shown})");
        foreach (var row in rows)
        {
            Console.WriteLine($"  {row.At:MM-dd HH:mm:ss}  {row.Decision,-20} {row.Provider}  {row.Length} chars  [{string.Join("; ", row.Reasons)}]");
        }

        return 0;
    }
}
