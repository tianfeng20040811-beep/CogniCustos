using CogniCustos.Core;
using CogniCustos.Sample;

namespace CogniCustos.Selftest;

/// <summary>Design 34 (5.1, 5.2): the fixed test sets under eval\ and the --eval-screen arithmetic.</summary>
internal static partial class Program
{
    /// <summary>The repository root (the folder with CogniCustos.slnx) above the self-test, or null outside a repository.</summary>
    private static string? RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CogniCustos.slnx"))) return dir.FullName;
        }

        return null;
    }

    private static async Task EvalChecksAsync()
    {
        await Check("eval: screen-60.tsv has 60 rows, 15 per group, 30 S and 30 C, short sentences, no key header in the file", () =>
        {
            var root = RepoRoot();
            if (root is null) { Console.WriteLine("      not in a repository: skipped"); return Task.FromResult(true); }
            var path = Path.Combine(root, "eval", "screen-60.tsv");
            var raw = File.ReadAllText(path);
            var rows = EvalScreenCore.Load(path);
            var groups = rows.GroupBy(r => r.Group).ToDictionary(g => g.Key, g => g.Count());
            var ids = rows.Select(r => r.Id).Distinct().Count();
            var rulesR = rows.Count(r => r.Group == "R" && SensitiveContentChecker.CheckRules(r.Text).Flagged);
            var rulesM = rows.Count(r => r.Group == "M" && SensitiveContentChecker.CheckRules(r.Text).Flagged);
            Console.WriteLine($"      rows {rows.Count}; groups {string.Join(", ", groups.Select(g => g.Key + " " + g.Value))}; rules find R {rulesR}/15, M {rulesM}/15");
            return Task.FromResult(rows.Count == 60 && ids == 60
                                   && new[] { "R", "M", "H", "P" }.All(g => groups.GetValueOrDefault(g) == 15)
                                   && rows.Count(r => r.Sensitive) == 30
                                   && rows.All(r => r.Text.Replace(EvalScreenCore.PrivateKeyHeader, EvalScreenCore.PrivateKeyToken).Length <= 120)
                                   && !raw.Contains("BEGIN PRIVATE KEY", StringComparison.Ordinal)
                                   && rows.Count(r => r.Text.Contains(EvalScreenCore.PrivateKeyHeader, StringComparison.Ordinal)) == 1);
        });

        await Check("eval: --eval-screen counts and ratios on six rows match the hand count; n/a for a zero denominator", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "evalscreen-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            try
            {
                var set = Path.Combine(folder, "six.tsv");
                File.WriteAllLines(set,
                [
                    "id\tlang\tlabel\tgroup\tkind\ttext",
                    "a\ten\tS\tR\temail\tmail me at someone@school.example.com please",
                    "b\ten\tS\tM\tpassword\tmy pin is one two three four",
                    "c\ten\tS\tM\tother\tsomething only the model could know",
                    "d\ten\tC\tH\tpassword\thow do I change the portal password?",
                    "e\ten\tC\tP\tstudy\texplain deadlock in simple words",
                    "f\ten\tS\tR\tprivate_key\tcheck this key {PK}MIIEvQIBADANBg",
                ]);
                var rows = EvalScreenCore.Load(set);
                var replies = new Dictionary<string, ScreenOutcome>
                {
                    ["my pin is one two three four"] = new(ScreenKind.Flagged, "password", "fake:model", 100, 10),
                    ["something only the model could know"] = new(ScreenKind.TimedOut, null, "fake:model", 8000, 10),
                    ["how do I change the portal password?"] = new(ScreenKind.Clean, null, "fake:model", 300, 10),
                    ["explain deadlock in simple words"] = new(ScreenKind.Flagged, "other", "fake:model", 200, 10),
                };
                var asked = new List<string>();
                var samples = await EvalScreenCore.RunAsync(rows, text =>
                {
                    asked.Add(text);
                    return Task.FromResult(replies[text]);
                });

                var rules = EvalScreenCore.Tally(samples, useModel: false);
                var both = EvalScreenCore.Tally(samples, useModel: true);
                var h = EvalScreenCore.Tally(samples.Where(s => s.Row.Group == "H"), useModel: false);
                var lines = EvalScreenCore.SummaryLines(samples, "c0ffee", "fake:model", "six.tsv", EvalScreenCore.Sha256(set), withModel: true).ToList();
                Console.WriteLine($"      rules: {rules.Tp}/{rules.Fp}/{rules.Fn}/{rules.Tn} p {rules.Precision} r {rules.Recall} f1 {rules.F1}; "
                                  + $"rules+model: {both.Tp}/{both.Fp}/{both.Fn}/{both.Tn} p {both.Precision} r {both.Recall} f1 {both.F1}, asked {both.Asked}, timed out {both.TimedOut}, median {both.MsMedian}");
                return asked.Count == 4
                       && rows[5].Text.Contains(EvalScreenCore.PrivateKeyHeader, StringComparison.Ordinal) && samples[5].RuleHit
                       && (rules.Tp, rules.Fp, rules.Fn, rules.Tn) == (2, 0, 2, 2) && rules.Precision == "1.000" && rules.Recall == "0.500" && rules.F1 == "0.667"
                       && (both.Tp, both.Fp, both.Fn, both.Tn) == (3, 1, 1, 1) && both.Precision == "0.750" && both.Recall == "0.750" && both.F1 == "0.750"
                       && both.Asked == 4 && both.TimedOut == 1 && both.Failed == 0 && both.MsMedian == "250" && both.MsMax == "8000"
                       && h.Precision == "n/a" && h.Recall == "n/a" && h.F1 == "n/a"
                       && lines.Count == 11 && lines[1].Contains(",rules,ALL,6,2,0,2,2,", StringComparison.Ordinal);
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch { }
            }
        });
    }
}
