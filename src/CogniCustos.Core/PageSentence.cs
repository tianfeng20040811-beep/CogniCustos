using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Real window, 12-24: the built-in 1.5B explained a page with "This A stack is a last-in, first-out (LIFO) data structure." The page says "A stack is a …":
/// one word too many in front of a sentence copied whole. Such a line gets the page's own sentence back. Pure code.
/// </summary>
public static class PageSentence
{
    // a word that joins the sentence to the one before is the model's own and may stand: "But the stack is …"
    private static readonly Regex Extra = new(@"^(?!(?:but|and|or|so|yet|if|when|while|because|since|although|though|as|unless|until|once|not|no|never|only|also|then|thus|hence|here|even|both|either|neither)\b)[a-z]+\s+$|^(?:这|那|该|此|其|它|即|这个|那个|这是|它是|就是|所谓)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Mark = new(@"^\s*(?:(?:[-*•·]|\d{1,2}[.)、．])\s*)?", RegexOptions.CultureInvariant);

    /// <summary>The text with each sentence that is one of the page's with a single word in front put back as the page has it.</summary>
    public static string Restore(string text, string page)
    {
        if (text.Length == 0 || string.IsNullOrWhiteSpace(page)) return text;
        var whole = ReaderEvidence.Normalize(page);
        var own = EvidencePick.Sentences(page, int.MaxValue).Select(s => Regex.Replace(s, @"\s+", " ").Trim()).Select(s => (Text: s, Norm: ReaderEvidence.Normalize(s)))
            .Where(s => s.Norm.Length >= (EvidencePick.IsChinese(s.Text) ? 8 : 20)).OrderByDescending(s => s.Norm.Length).ToList();
        if (own.Count == 0) return text;
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var mark = Mark.Match(lines[i]).Value;
            foreach (var said in EvidencePick.Sentences(lines[i][mark.Length..], int.MaxValue))
            {
                var norm = ReaderEvidence.Normalize(said);
                if (whole.Contains(norm, StringComparison.Ordinal)) continue;
                var (from, _) = own.FirstOrDefault(s => norm.EndsWith(s.Norm, StringComparison.Ordinal) && Extra.IsMatch(norm[..^s.Norm.Length]));
                if (from is null || lines[i].IndexOf(said, mark.Length, StringComparison.Ordinal) is not (>= 0 and var at)) continue;
                lines[i] = lines[i][..at] + from + lines[i][(at + said.Length)..];
            }
        }

        return string.Join('\n', lines);
    }
}
