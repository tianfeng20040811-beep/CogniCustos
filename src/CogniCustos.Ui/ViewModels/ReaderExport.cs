using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 27, R45–R47: a result as a .txt (the default) or a .md file. The .txt takes away only paired <c>**</c>, a heading's
/// leading <c>#</c> and highlight marks; code (fenced blocks, <c>if (a == b)</c>, <c>#include</c>) stays as written.
/// </summary>
public static class ReaderExport
{
    private static readonly Regex Bold = new(@"\*\*(?=\S)(.+?)(?<=\S)\*\*", RegexOptions.CultureInvariant);
    private static readonly Regex Heading = new(@"^#{1,6}[ \t]+", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex Highlight = new(@"==(?=[^=\s])([^=\n]{1,80}?)(?<=[^=\s])==", RegexOptions.CultureInvariant);
    private static readonly Regex Fence = new(@"```.*?```", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>R46: the plain text of a result; fenced code untouched.</summary>
    public static string Clean(string? text)
    {
        var source = (text ?? string.Empty).Replace("\r", "");
        var result = new StringBuilder();
        var at = 0;
        foreach (Match fence in Fence.Matches(source))
        {
            result.Append(CleanPart(source[at..fence.Index])).Append(fence.Value);
            at = fence.Index + fence.Length;
        }

        return result.Append(CleanPart(source[at..])).ToString();
    }

    private static string CleanPart(string part) => ReaderHighlights.Strip(Heading.Replace(Bold.Replace(part, "$1"), "")); // R71: code-aware

    /// <summary>R46 .txt: first line "file · page · action"; the body (a map as an indented dash list); the sources; label, file, date.</summary>
    public static string Txt(ReaderExchange exchange, DateTime day)
    {
        var nl = Environment.NewLine;
        // design 27, R74: with highlights shown, 【words】; otherwise the marks go (Clean)
        var body = exchange.Map is { } map && !exchange.IsFlow ? MindMapOutline.ToMarkdown(map.Root) // design 33, R56: a flow is its numbered list
            : Clean(exchange.ShowHighlights ? ReaderHighlights.Brackets(exchange.Answer) : exchange.Answer);
        var text = new StringBuilder()
            .Append(Head(exchange)).Append(nl).Append(nl)
            .Append(body.Trim().Replace("\n", nl)).Append(nl).Append(nl);
        foreach (var row in exchange.EvidenceRows.Where(r => r.IsFound))
            text.Append(string.Format(Localizer.Get("Reader.Evidence.Source"), row.Quote)).Append(nl);
        return text.Append(exchange.EvidenceLabel).Append(" · ").Append(exchange.DocumentTitle).Append(" · ").Append(day.ToString("yyyy-MM-dd")).Append(nl)
            .ToString();
    }

    /// <summary>R46 .md: a map as before; a text result as a heading, the body and the label in a quote block.</summary>
    public static string Md(ReaderExchange exchange, DateTime day)
    {
        if (exchange.Map is { } map && !exchange.IsFlow) return MindMapOutline.BuildExport(map.Root, exchange.DocumentTitle, exchange.Page, day);
        var nl = Environment.NewLine;
        var text = new StringBuilder()
            .Append("# ").Append(Head(exchange)).Append(nl).Append(nl)
            .Append((exchange.ShowHighlights ? ReaderHighlights.Bold(exchange.Answer) : ReaderHighlights.Strip(exchange.Answer))
                .Replace("\r", "").Trim().Replace("\n", nl)).Append(nl).Append(nl); // R74: shown as bold in .md
        foreach (var row in exchange.EvidenceRows.Where(r => r.IsFound))
            text.Append("- ").Append(string.Format(Localizer.Get("Reader.Evidence.Source"), row.Quote)).Append(nl);
        return text.Append(nl).Append("> ").Append(exchange.EvidenceLabel).Append(" · ").Append(day.ToString("yyyy-MM-dd")).Append(nl).ToString();
    }

    private static string Head(ReaderExchange exchange) =>
        string.Format(Localizer.Get("Reader.Kb.Name"), exchange.DocumentTitle, exchange.Page, exchange.Question);
}
