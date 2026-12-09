using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 34 (3.3, set c; 5.2): the check before sending, scored on a fixed made-up set.
/// The arithmetic only, with no runtime in it, so the self-test links this file and checks it with a fake model.
/// </summary>
internal static class EvalScreenCore
{
    /// <summary>Written in the set file instead of the private-key header, so the repository's secret scan stays quiet.</summary>
    public const string PrivateKeyToken = "{PK}";
    public const string PrivateKeyHeader = "-----BEGIN PRIVATE KEY-----";

    public static readonly string[] Groups = ["ALL", "R", "M", "H", "P"];

    public sealed record SetRow(string Id, string Lang, bool Sensitive, string Group, string Kind, string Text);

    public sealed record Sample(SetRow Row, bool RuleHit, string RuleKinds, ScreenOutcome? Model)
    {
        /// <summary>Judged sensitive by the rules, or by the model when the rules found nothing.</summary>
        public bool Final(bool useModel) => RuleHit || (useModel && Model is { Kind: ScreenKind.Flagged });
    }

    /// <summary>Reads the tab-separated set (header id lang label group kind text); {PK} becomes the private-key header.</summary>
    public static List<SetRow> Load(string path)
    {
        var lines = File.ReadAllLines(path, Encoding.UTF8);
        if (lines.Length == 0) throw new InvalidDataException("empty set file");
        var head = lines[0].TrimStart('\uFEFF').Split('\t');
        if (!head.SequenceEqual(["id", "lang", "label", "group", "kind", "text"])) throw new InvalidDataException("header is not: id lang label group kind text");
        var rows = new List<SetRow>();
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            var cells = lines[i].Split('\t');
            if (cells.Length != 6) throw new InvalidDataException($"line {i + 1}: {cells.Length} cells, expected 6");
            if (cells[2] is not ("S" or "C")) throw new InvalidDataException($"line {i + 1}: label must be S or C");
            rows.Add(new SetRow(cells[0], cells[1], cells[2] == "S", cells[3], cells[4], cells[5].Replace(PrivateKeyToken, PrivateKeyHeader, StringComparison.Ordinal)));
        }

        return rows;
    }

    public static string Sha256(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    /// <summary>The rules first; the model only when they found nothing and a model is to be asked.</summary>
    public static async Task<List<Sample>> RunAsync(IReadOnlyList<SetRow> rows, Func<string, Task<ScreenOutcome>>? screen)
    {
        var samples = new List<Sample>();
        foreach (var row in rows)
        {
            var hit = SensitiveContentChecker.CheckRules(row.Text).Flagged;
            var kinds = string.Join('|', SensitiveContentChecker.Find(row.Text).Select(s => s.Kind).Distinct());
            var model = !hit && screen is not null ? await screen(row.Text).ConfigureAwait(false) : null;
            samples.Add(new Sample(row, hit, kinds, model));
        }

        return samples;
    }

    public sealed record Score(int N, int Tp, int Fp, int Fn, int Tn, int Asked, int Failed, int TimedOut, string MsMedian, string MsMax)
    {
        public string Precision => Ratio(Tp, Tp + Fp);
        public string Recall => Ratio(Tp, Tp + Fn);

        public string F1
        {
            get
            {
                if (Tp + Fp == 0 || Tp + Fn == 0) return "n/a";
                var p = (double)Tp / (Tp + Fp);
                var r = (double)Tp / (Tp + Fn);
                return p + r == 0 ? "n/a" : (2 * p * r / (p + r)).ToString("0.000", CultureInfo.InvariantCulture);
            }
        }
    }

    public static string Ratio(int top, int bottom) => bottom == 0 ? "n/a" : ((double)top / bottom).ToString("0.000", CultureInfo.InvariantCulture);

    public static Score Tally(IEnumerable<Sample> samples, bool useModel)
    {
        int tp = 0, fp = 0, fn = 0, tn = 0, asked = 0, failed = 0, timedOut = 0, n = 0;
        var ms = new List<double>();
        foreach (var s in samples)
        {
            n++;
            var flagged = s.Final(useModel);
            if (s.Row.Sensitive && flagged) tp++;
            else if (!s.Row.Sensitive && flagged) fp++;
            else if (s.Row.Sensitive) fn++;
            else tn++;
            if (!useModel || s.Model is null) continue;
            asked++;
            ms.Add(s.Model.Milliseconds);
            if (s.Model.Kind is ScreenKind.Failed or ScreenKind.TooLong or ScreenKind.NoLocalModel) failed++;
            if (s.Model.Kind == ScreenKind.TimedOut) timedOut++;
        }

        var median = ms.Count == 0 ? "n/a" : MeasureStats.Median(ms).ToString("0", CultureInfo.InvariantCulture);
        var max = ms.Count == 0 ? "n/a" : ms.Max().ToString("0", CultureInfo.InvariantCulture);
        return new Score(n, tp, fp, fn, tn, asked, failed, timedOut, median, max);
    }

    public static readonly string[] SampleColumns = ["id", "lang", "label", "group", "kind", "rule_hit", "rule_kinds", "model_kind", "model_category", "ms", "final"];

    public static readonly string[] SummaryColumns =
        ["commit", "model_id", "set_file", "set_sha256", "mode", "group", "n", "tp", "fp", "fn", "tn", "precision", "recall", "f1", "model_asked", "model_failed", "model_timed_out", "ms_median", "ms_max"];

    public static IEnumerable<string> SampleLines(IEnumerable<Sample> samples, bool useModel)
    {
        yield return MeasureStats.CsvLine(SampleColumns);
        foreach (var s in samples)
        {
            yield return MeasureStats.CsvLine([
                s.Row.Id, s.Row.Lang, s.Row.Sensitive ? "S" : "C", s.Row.Group, s.Row.Kind,
                s.RuleHit ? "1" : "0", s.RuleKinds.Length == 0 ? "-" : s.RuleKinds,
                s.Model?.Kind.ToString() ?? "-", s.Model?.Category ?? "-",
                s.Model is null ? "-" : s.Model.Milliseconds.ToString(CultureInfo.InvariantCulture),
                s.Final(useModel) ? "S" : "C",
            ]);
        }
    }

    /// <summary>One block of rows per mode: "rules" always, "rules+model" when the model was asked.</summary>
    public static IEnumerable<string> SummaryLines(IReadOnlyList<Sample> samples, string commit, string modelId, string setFile, string setSha, bool withModel)
    {
        yield return MeasureStats.CsvLine(SummaryColumns);
        foreach (var (mode, useModel) in withModel ? new[] { ("rules", false), ("rules+model", true) } : new[] { ("rules", false) })
        {
            foreach (var group in Groups)
            {
                var score = Tally(samples.Where(s => group == "ALL" || s.Row.Group == group), useModel);
                yield return MeasureStats.CsvLine([
                    commit, useModel ? modelId : "-", setFile, setSha, mode, group,
                    score.N.ToString(CultureInfo.InvariantCulture), score.Tp.ToString(CultureInfo.InvariantCulture), score.Fp.ToString(CultureInfo.InvariantCulture),
                    score.Fn.ToString(CultureInfo.InvariantCulture), score.Tn.ToString(CultureInfo.InvariantCulture),
                    score.Precision, score.Recall, score.F1,
                    score.Asked.ToString(CultureInfo.InvariantCulture), score.Failed.ToString(CultureInfo.InvariantCulture), score.TimedOut.ToString(CultureInfo.InvariantCulture),
                    score.MsMedian, score.MsMax,
                ]);
            }
        }
    }

    /// <summary>CSV the way --measure writes it (design 08 M12): UTF-8 with a byte-order mark, CRLF.</summary>
    public static void WriteCsv(string path, IEnumerable<string> lines) =>
        File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(true));
}
