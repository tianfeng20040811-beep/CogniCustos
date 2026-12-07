using System.Text;

namespace CogniCustos.Core;

/// <summary>
/// The arithmetic behind <c>--measure</c> (design 08, M6 and M12): a median, a nearest-rank 90th
/// percentile that is withheld under ten samples, and RFC 4180 CSV lines.
/// </summary>
public static class MeasureStats
{
    /// <summary>The middle value after sorting; the mean of the middle two for an even count; 0 for none.</summary>
    public static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0;
        var sorted = values.OrderBy(v => v).ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2d;
    }

    /// <summary>Nearest rank: the <c>ceil(0.9 × n)</c>-th value after sorting; null with fewer than <paramref name="minSamples"/>.</summary>
    public static double? P90(IReadOnlyList<double> values, int minSamples = 10)
    {
        if (values.Count == 0 || values.Count < minSamples) return null;
        var sorted = values.OrderBy(v => v).ToArray();
        var rank = (int)Math.Ceiling(0.9 * sorted.Length);
        return sorted[Math.Clamp(rank, 1, sorted.Length) - 1];
    }

    /// <summary>One CSV line (no line ending): a cell with a comma, a quote or a line break is quoted, quotes doubled.</summary>
    public static string CsvLine(IEnumerable<string> cells)
    {
        var line = new StringBuilder();
        var first = true;
        foreach (var cell in cells)
        {
            if (!first) line.Append(',');
            first = false;
            var text = cell ?? string.Empty;
            if (text.IndexOfAny([',', '"', '\r', '\n']) >= 0) line.Append('"').Append(text.Replace("\"", "\"\"")).Append('"');
            else line.Append(text);
        }

        return line.ToString();
    }

    /// <summary>Splits one CSV record written by <see cref="CsvLine"/> (quoted cells may hold commas and doubled quotes).</summary>
    public static List<string> CsvCells(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(c);
        }

        cells.Add(cell.ToString());
        return cells;
    }

    /// <summary>
    /// Reads a CSV file written by <c>--measure</c>: records may span lines inside quotes. The header row
    /// becomes the keys of each row.
    /// </summary>
    public static List<Dictionary<string, string>> ReadCsv(string path)
    {
        var text = File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF');
        var records = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        foreach (var c in text)
        {
            if (c == '"') inQuotes = !inQuotes;
            if (!inQuotes && (c == '\n' || c == '\r'))
            {
                if (current.Length > 0) records.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(c);
        }

        if (current.Length > 0) records.Add(current.ToString());
        if (records.Count == 0) return [];
        var header = CsvCells(records[0]);
        return records.Skip(1).Select(r =>
        {
            var cells = CsvCells(r);
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < header.Count; i++) row[header[i]] = i < cells.Count ? cells[i] : string.Empty;
            return row;
        }).ToList();
    }
}
