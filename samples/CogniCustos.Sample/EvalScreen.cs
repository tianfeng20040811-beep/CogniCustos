using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 34, 5.2: the check before sending on a fixed set of made-up sentences.
///
///   CogniCustos.Sample.exe --eval-screen &lt;set.tsv&gt; [--out &lt;folder&gt;] [--rules-only]
///
/// Writes screen_samples.csv and screen_summary.csv into &lt;out&gt;\screen_&lt;time&gt;_&lt;model&gt;\.
/// The model is the one this data folder uses (COGNICUSTOS_HOME). Without a model on this computer and without
/// --rules-only, only the "rules" rows are written and the exit code is 1.
/// </summary>
internal static class EvalScreen
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var setPath = args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal) ? args[1] : null;
        if (setPath is null || !File.Exists(setPath))
        {
            Console.Error.WriteLine("usage: --eval-screen <set.tsv> [--out <folder>] [--rules-only]");
            return 2;
        }

        var outIndex = Array.IndexOf(args, "--out");
        var outRoot = outIndex >= 0 && outIndex + 1 < args.Length ? args[outIndex + 1] : Directory.GetCurrentDirectory();
        var rulesOnly = args.Contains("--rules-only");

        List<EvalScreenCore.SetRow> rows;
        try { rows = EvalScreenCore.Load(setPath); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("set file: " + ex.Message);
            return 2;
        }

        var (runtime, _) = AppRuntime.Build(AppRuntime.Home());
        var checker = (SensitiveContentChecker)runtime.Checker;
        var modelId = rulesOnly ? null : OnDevice.Reasoning(runtime.Models)?.Id;

        Console.WriteLine($"build : {Measure.BuildId()}");
        Console.WriteLine($"model : {(rulesOnly ? "(rules only)" : modelId ?? "(none on this computer)")}");
        Console.WriteLine($"time  : {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        Console.WriteLine(Measure.OllamaLine(runtime.LocalModels.OllamaBaseUrl));   // FB-21

        var withModel = modelId is not null;
        if (withModel)
        {
            var warm = checker.WarmUpAsync().GetAwaiter().GetResult();
            Console.WriteLine($"warm  : {(warm ? "ok" : "no verdict")}");
        }

        var samples = EvalScreenCore.RunAsync(rows, withModel ? text => checker.ScreenAsync(text) : null).GetAwaiter().GetResult();

        var mark = withModel ? Safe(modelId!) : "rules";
        var folder = Path.Combine(outRoot, $"screen_{DateTime.Now:yyyyMMdd-HHmmss}_{mark}");
        Directory.CreateDirectory(folder);
        var setFile = Path.GetFileName(setPath);
        var sha = EvalScreenCore.Sha256(setPath);
        EvalScreenCore.WriteCsv(Path.Combine(folder, "screen_samples.csv"), EvalScreenCore.SampleLines(samples, withModel));
        EvalScreenCore.WriteCsv(Path.Combine(folder, "screen_summary.csv"),
            EvalScreenCore.SummaryLines(samples, Measure.BuildId(), modelId ?? "-", setFile, sha, withModel));

        foreach (var (mode, useModel) in withModel ? new[] { ("rules", false), ("rules+model", true) } : new[] { ("rules", false) })
        {
            var all = EvalScreenCore.Tally(samples, useModel);
            Console.WriteLine($"{mode,-12}: n {all.N}, tp {all.Tp}, fp {all.Fp}, fn {all.Fn}, tn {all.Tn}; precision {all.Precision}, recall {all.Recall}, f1 {all.F1}"
                              + (useModel ? $"; asked {all.Asked}, not read {all.Failed}, timed out {all.TimedOut}, median {all.MsMedian} ms" : ""));
        }

        Console.WriteLine($"set   : {setFile} ({rows.Count} rows, sha256 {sha[..12]})");
        Console.WriteLine($"out   : {Path.GetFileName(folder)}");
        if (!rulesOnly && !withModel)
        {
            Console.WriteLine("note  : no model on this computer; only the rules were scored (use --rules-only to ask for that)");
            return 1;
        }

        return 0;
    }

    private static string Safe(string id) => new(id.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' ? c : '-').ToArray());
}
