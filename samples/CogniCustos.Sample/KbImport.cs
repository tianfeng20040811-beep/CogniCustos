using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 06, 7.3: import materials through the same bridge the window uses, and print what was read:
///
///   CogniCustos.Sample.exe --kb-import D:\made-up\kb-demo.pdf
///
/// Uses the home folder the app uses (set COGNICUSTOS_HOME to a test folder).
/// </summary>
public static class KbImport
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var paths = args.Skip(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
        if (paths.Count == 0)
        {
            Console.WriteLine("usage: --kb-import <file> [more files]");
            return 1;
        }

        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home());
        var source = new RuntimeShellDataSource(runtime, vision);
        var preview = source.KnowledgeReadAsync(paths).GetAwaiter().GetResult();
        foreach (var item in preview.Items)
            Console.WriteLine($"read     : {item.Name} -> {item.Problem}, pages {item.Pages}, passages {item.Passages}"
                              + (item.EmptyPages.Count > 0 ? $", no text on {string.Join(",", item.EmptyPages)}" : "")
                              + (item.Replaces ? ", replaces the stored one" : "")
                              + (item.ImagePages.Length > 0 ? $", read from pictures: pages {item.ImagePages}" : "")
                              + (item.ImageSkipped > 0 ? $", {item.ImageSkipped} picture pages over the limit" : "")
                              + (item.NoVision ? ", no vision model to read its pictures" : ""));
        var result = source.KnowledgeImportAsync(preview.Id).GetAwaiter().GetResult();
        foreach (var added in result.Imported) Console.WriteLine($"added    : #{added.DocumentId} {added.Name} ({added.Pages} pages, {added.Passages} passages)");
        if (result.Failure is not null) Console.WriteLine($"failed   : {result.Failure}");
        Console.WriteLine($"stored   : {source.KnowledgeDocuments().Count} material(s)");
        return result.Imported.Count > 0 ? 0 : 1;
    }
}
