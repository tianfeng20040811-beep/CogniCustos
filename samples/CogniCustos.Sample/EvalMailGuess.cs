using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 48, 4-6 d: the tags on mail from unknown senders, on the 14 demo mails (design 34, set d) and a set of made-up mails.
///   CogniCustos.Sample.exe --eval-mail-guess &lt;set.tsv&gt; [--no-demo]
/// Pass line: at most one normal mail gets a tag. Exit code 0: passed.
/// </summary>
internal static class EvalMailGuess
{
    private sealed record Row(string Id, string Label, string From, string Subject, string Body);

    public static int Run(string[] args)
    {
        if (args.Length < 2 || !File.Exists(args[1]))
        {
            Console.Error.WriteLine("usage: --eval-mail-guess <set.tsv> [--no-demo]");
            return 2;
        }

        var rows = new List<Row>();
        if (!args.Contains("--no-demo"))
            rows.AddRange(DemoMailSet.All(DateTime.Today, important: true).Select(m => new Row(m.File, m.File switch
            {
                "04-urgent.eml" => MailGuess.Suspicious,
                "05-bookstore.eml" => MailGuess.Ad,
                _ => MailGuess.Normal,
            }, $"{m.SenderName} <{m.SenderAddress}>", m.Subject, MailMessageParser.Parse(DemoMailSet.Eml(m, DateTime.Today)).Body)));
        rows.AddRange(File.ReadLines(args[1]).Skip(1).Where(l => l.Trim().Length > 0).Select(l => l.Split('\t'))
            .Select(c => new Row(c[0], c[2], c[3], c[4], c[5].Replace("\\n", "\n"))));

        var (runtime, _) = AppRuntime.Build(AppRuntime.Home());
        var model = OnDevice.Reasoning(runtime.Models);
        Console.WriteLine($"build : {Measure.BuildId()}");
        Console.WriteLine($"model : {model?.Id ?? "(none on this computer)"}");
        Console.WriteLine($"time  : {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        if (model is null) return 1;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var times = new List<long>();
        var results = new List<(Row Row, string? Rule, string? Said)>();
        foreach (var row in rows)
        {
            clock.Restart();
            var said = MailGuess.AskAsync(model, row.From, row.Subject, row.Body, CancellationToken.None).GetAwaiter().GetResult();
            times.Add(clock.ElapsedMilliseconds);
            var rule = MailGuess.ByRule(row.Subject, row.Body);
            results.Add((row, rule, said));
            Console.WriteLine($"{(row.Label == (rule ?? said) ? "ok   " : "WRONG")} {row.Id,-20} {row.Label,-10} model {said ?? "-",-10} rule {rule ?? "-"}");
        }

        string? Final((Row Row, string? Rule, string? Said) r) => r.Rule ?? r.Said;
        var normal = results.Where(r => r.Row.Label == MailGuess.Normal).ToList();
        var tagged = normal.Count(r => Final(r) is MailGuess.Ad or MailGuess.Suspicious);
        int Found(string label, bool any) => results.Count(r => r.Row.Label == label && (Final(r) == label || any && Final(r) is MailGuess.Ad or MailGuess.Suspicious));
        int Of(string label) => results.Count(r => r.Row.Label == label);
        times.Sort();
        Console.WriteLine($"normal mails tagged {tagged}/{normal.Count} (at most 1); ads {Found(MailGuess.Ad, false)}/{Of(MailGuess.Ad)}, with any tag {Found(MailGuess.Ad, true)}; suspicious {Found(MailGuess.Suspicious, false)}/{Of(MailGuess.Suspicious)}, with any tag {Found(MailGuess.Suspicious, true)}; no answer {results.Count(r => r.Said is null)}; median {times[times.Count / 2]} ms");
        return tagged <= 1 ? 0 : 1;
    }
}
