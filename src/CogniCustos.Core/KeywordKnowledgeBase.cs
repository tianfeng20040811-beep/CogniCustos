namespace CogniCustos.Core;

/// <summary>
/// The keyword matching the built-in documentation search uses. The student's knowledge base is
/// <see cref="SqliteKnowledgeBase"/>.
/// </summary>
public static class KeywordKnowledgeBase
{
    public static string Snippet(string text, string[] q)
    {
        foreach (var t in q)
        {
            var i = text.IndexOf(t, StringComparison.OrdinalIgnoreCase);
            if (i >= 0)
            {
                var start = Math.Max(0, i - 60);
                var len = Math.Min(text.Length - start, 200);
                return text.Substring(start, len).Replace("\n", " ").Trim();
            }
        }
        return text.Length <= 200 ? text : text[..200];
    }

    public static string[] Tokenize(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        var tokens = new List<string>();
        var buffer = new System.Text.StringBuilder();

        void Flush()
        {
            if (buffer.Length > 0)
            {
                var w = buffer.ToString().ToLowerInvariant();
                if (w.Length > 1) tokens.Add(w);
                buffer.Clear();
            }
        }

        foreach (var ch in text)
        {
            // Keep CJK characters as individual tokens so Chinese queries still match.
            if (ch >= 0x4E00 && ch <= 0x9FFF)
            {
                Flush();
                tokens.Add(ch.ToString());
            }
            else if (char.IsLetterOrDigit(ch))
            {
                buffer.Append(ch);
            }
            else
            {
                Flush();
            }
        }
        Flush();
        return tokens.Distinct().ToArray();
    }
}
