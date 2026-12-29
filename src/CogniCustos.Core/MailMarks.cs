using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 55, R18: the words the sender marked in a mail's HTML (bold, <c>mark</c>, red text, a background colour), at most
/// three passages of 8 to 120 characters, for the top of the mail's text. Rules only, no model, the same on every computer
/// (line E's rulings ㉒–㉖ of 12-17: what counts as marked, what a passage is, what is a heading, a signature, a link or an
/// earlier mail quoted below, and the 30 % share).
/// </summary>
public static class MailMarks
{
    public const int MinChars = 8;
    public const int MaxChars = 120;
    public const int MaxCount = 3;

    /// <summary>R18: more of the text marked than this, and the marks are the mail's style, not its highlights.</summary>
    public const double MaxShare = 0.3;

    private static readonly Regex Token = new(
        @"<(?<close>/)?(?<name>[a-zA-Z][a-zA-Z0-9]*)\b(?<attrs>[^>]*)>|<[^>]*>|(?<text>[^<]+)",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex Attr = new(
        @"(?<name>[a-zA-Z_:][-a-zA-Z0-9_:.]*)\s*=\s*(?:""(?<v>[^""]*)""|'(?<v>[^']*)'|(?<v>[^\s""'>]+))",
        RegexOptions.CultureInvariant);

    private static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase)
    {
        "br", "img", "hr", "input", "meta", "link", "wbr", "col", "area", "base", "embed", "param", "source", "track",
    };

    private static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "div", "tr", "li", "ul", "ol", "table", "tbody", "thead", "tfoot", "h1", "h2", "h3", "h4", "h5", "h6", "blockquote",
        "pre", "dl", "dt", "dd", "section", "article", "header", "footer", "center", "address", "hr", "caption",
    };

    /// <summary>Ruling ㉒: a background on these is a highlight; on a paragraph, a cell or a table it is the layout.</summary>
    private static readonly HashSet<string> Inline = new(StringComparer.OrdinalIgnoreCase)
    {
        "span", "font", "b", "strong", "i", "em", "u", "mark",
    };

    /// <summary>One open element: what it sets (null: as its parent) and what it is.</summary>
    private sealed record Open(string Name, bool? Bold, bool? Red, bool? Back, bool Link, bool Heading, bool Quote, bool Signature);

    /// <summary>A run of text with what it was inside.</summary>
    private readonly record struct Piece(string Text, bool Marked, bool Link, bool Heading, bool Quote, bool Signature);

    /// <summary>The passages, in reading order; none for a mail without HTML, or whose marks are its style (R18).</summary>
    public static IReadOnlyList<string> Of(string? html, string? subject = null)
    {
        if (string.IsNullOrWhiteSpace(html)) return [];
        var lines = Lines(Clean(html));
        var total = lines.Sum(l => l.Sum(p => Kept(p.Text)));
        if (total == 0) return [];

        // ruling ㉔: from a reply's quote line on, and from a signature's first line on, nothing is this sender's highlight
        var cut = CutLine(lines);
        var title = Plain(subject);
        var found = new List<string>();
        var counted = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            foreach (var passage in Passages(lines[i]))
            {
                if (i >= cut || passage.Any(p => p.Heading || p.Quote || p.Signature)) continue;
                if (passage.All(p => p.Link || Kept(p.Text) == 0)) continue; // only a link's words
                var text = Collapse(string.Concat(passage.Select(p => p.Text)));
                if (text.Length == 0 || Excluded(text, title)) continue;
                counted += Kept(text);
                found.Add(text);
            }
        }

        // ruling ㉕: the marks that count, over the whole text (white space not counted)
        if (counted > MaxShare * total) return [];
        var kept = new List<string>();
        foreach (var text in found)
        {
            if (text.Length < MinChars) continue;
            var shown = text.Length <= MaxChars ? text : Shorten(text);
            if (kept.Any(k => string.Equals(k, shown, StringComparison.OrdinalIgnoreCase))) continue;
            kept.Add(shown);
            if (kept.Count == MaxCount) break;
        }

        return kept;
    }

    /// <summary>As <see cref="MailMessageParser.HtmlToText"/> starts: no comments, head, script or style; a line end in the source is a space.</summary>
    private static string Clean(string html)
    {
        var text = html.Replace("\r\n", "\n");
        text = Regex.Replace(text, @"<!--.*?-->", " ", RegexOptions.Singleline);
        text = Regex.Replace(text, @"<(head|script|style|title)\b[^>]*>.*?</\1\s*>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return Regex.Replace(text, @"\s*\n\s*", " ");
    }

    /// <summary>The text as lines of pieces: br and the block elements end a line (ruling ㉓).</summary>
    private static List<List<Piece>> Lines(string html)
    {
        var lines = new List<List<Piece>>();
        var line = new List<Piece>();
        var stack = new List<Open>();

        void Break()
        {
            if (line.Count > 0 && line.Any(p => Kept(p.Text) > 0)) lines.Add(line);
            line = [];
        }

        bool State(Func<Open, bool?> pick)
        {
            for (var i = stack.Count - 1; i >= 0; i--)
                if (pick(stack[i]) is { } set) return set;
            return false;
        }

        foreach (Match m in Token.Matches(html))
        {
            if (m.Groups["text"].Success)
            {
                var text = WebUtility.HtmlDecode(m.Groups["text"].Value);
                if (text.Length == 0) continue;
                line.Add(new Piece(text, State(o => o.Bold) || State(o => o.Red) || State(o => o.Back),
                    stack.Any(o => o.Link), stack.Any(o => o.Heading), stack.Any(o => o.Quote), stack.Any(o => o.Signature)));
                continue;
            }

            if (!m.Groups["name"].Success) continue; // <!doctype>, <?xml?>, a stray bracket
            var name = m.Groups["name"].Value.ToLowerInvariant();
            if (m.Groups["close"].Success)
            {
                var at = stack.FindLastIndex(o => o.Name == name);
                if (at >= 0) stack.RemoveRange(at, stack.Count - at); // an inline element left open ends with its block
                if (Blocks.Contains(name)) Break();
                else if (name is "td" or "th") line.Add(new Piece(" ", false, false, false, false, false));
                continue;
            }

            if (name == "br") { Break(); continue; }
            if (Blocks.Contains(name)) Break();
            var attrs = m.Groups["attrs"].Value;
            if (Void.Contains(name) || attrs.TrimEnd().EndsWith('/')) continue;
            stack.Add(OpenOf(name, attrs));
        }

        Break();
        return lines;
    }

    private static Open OpenOf(string name, string attrs)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match a in Attr.Matches(attrs)) values.TryAdd(a.Groups["name"].Value, WebUtility.HtmlDecode(a.Groups["v"].Value));
        var style = values.GetValueOrDefault("style") ?? string.Empty;
        var classes = values.GetValueOrDefault("class") ?? string.Empty;
        var id = values.GetValueOrDefault("id") ?? string.Empty;

        // ruling ㉒: bold by tag unless its own style says otherwise (a Google Docs paste wraps everything in <b style="font-weight:normal">)
        var weight = Weight(style);
        bool? bold = name is "b" or "strong" ? weight ?? true : weight;

        var colourText = StyleValue(style, @"(?<![-\w])color") ?? (name == "font" ? values.GetValueOrDefault("color") : null);
        bool? red = colourText is null ? null : Colour(colourText) is { } c ? IsRed(c) : null;

        bool? back = null;
        if (Inline.Contains(name))
        {
            var backText = StyleValue(style, @"(?<![-\w])background(?:-color)?") ?? values.GetValueOrDefault("bgcolor");
            if (backText is not null && Colour(backText) is { } b) back = IsBackground(b);
            else if (name == "mark") back = backText is null || !backText.Contains("transparent", StringComparison.OrdinalIgnoreCase);
        }

        var heading = name is "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "th";
        var quote = name == "blockquote";
        var signature = classes.Contains("gmail_signature", StringComparison.OrdinalIgnoreCase)
                        || classes.Contains("moz-signature", StringComparison.OrdinalIgnoreCase)
                        || id.Equals("Signature", StringComparison.OrdinalIgnoreCase);
        return new Open(name, bold, red, back, name == "a", heading, quote, signature);
    }

    private static string? StyleValue(string style, string property)
    {
        var m = Regex.Match(style, property + @"\s*:\s*(?<v>[^;]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return m.Success ? m.Groups["v"].Value.Replace("!important", "", StringComparison.OrdinalIgnoreCase).Trim() : null;
    }

    /// <summary>bold, bolder, 600–900: true; normal, lighter, 100–500: false; nothing said: null.</summary>
    private static bool? Weight(string style)
    {
        if (StyleValue(style, @"(?<![-\w])font-weight") is not { } value) return null;
        value = value.ToLowerInvariant();
        if (value is "bold" or "bolder") return true;
        if (value is "normal" or "lighter") return false;
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n >= 600 : null;
    }

    private static readonly Dictionary<string, (int R, int G, int B)> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["red"] = (255, 0, 0), ["darkred"] = (139, 0, 0), ["crimson"] = (220, 20, 60), ["firebrick"] = (178, 34, 34),
        ["maroon"] = (128, 0, 0), ["tomato"] = (255, 99, 71), ["orangered"] = (255, 69, 0), ["indianred"] = (205, 92, 92),
        ["orange"] = (255, 165, 0), ["yellow"] = (255, 255, 0), ["gold"] = (255, 215, 0), ["khaki"] = (240, 230, 140),
        ["lightyellow"] = (255, 255, 224), ["lemonchiffon"] = (255, 250, 205), ["lime"] = (0, 255, 0), ["lightgreen"] = (144, 238, 144),
        ["cyan"] = (0, 255, 255), ["aqua"] = (0, 255, 255), ["lightblue"] = (173, 216, 230), ["magenta"] = (255, 0, 255),
        ["fuchsia"] = (255, 0, 255), ["pink"] = (255, 192, 203), ["hotpink"] = (255, 105, 180), ["blue"] = (0, 0, 255),
        ["navy"] = (0, 0, 128), ["green"] = (0, 128, 0), ["purple"] = (128, 0, 128), ["teal"] = (0, 128, 128), ["olive"] = (128, 128, 0),
        ["black"] = (0, 0, 0), ["white"] = (255, 255, 255), ["gray"] = (128, 128, 128), ["grey"] = (128, 128, 128),
        ["silver"] = (192, 192, 192), ["whitesmoke"] = (245, 245, 245),
    };

    /// <summary>#rgb, #rrggbb (#rrggbbaa), rgb()/rgba() with numbers or percentages, or a colour name; null for anything else (transparent included).</summary>
    private static (int R, int G, int B)? Colour(string text)
    {
        var value = text.Trim().ToLowerInvariant();
        var hex = Regex.Match(value, @"#(?<h>[0-9a-f]{8}|[0-9a-f]{6}|[0-9a-f]{3})\b");
        if (hex.Success)
        {
            var h = hex.Groups["h"].Value;
            if (h.Length == 3) h = string.Concat(h.Select(c => new string(c, 2)));
            if (h.Length == 8 && h[6..] == "00") return null;
            return (Convert.ToInt32(h[..2], 16), Convert.ToInt32(h[2..4], 16), Convert.ToInt32(h[4..6], 16));
        }

        var rgb = Regex.Match(value, @"rgba?\(\s*(?<r>[\d.]+%?)\s*[, ]\s*(?<g>[\d.]+%?)\s*[, ]\s*(?<b>[\d.]+%?)\s*(?:[,/]\s*(?<a>[\d.]+%?)\s*)?\)");
        if (rgb.Success)
        {
            static double Number(string p) => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0; // "1.2.3" is 0
            static int Part(string p) => p.EndsWith('%')
                ? (int)Math.Round(255 * Math.Clamp(Number(p[..^1]), 0, 100) / 100)
                : (int)Math.Clamp(Math.Round(Number(p)), 0, 255);
            if (rgb.Groups["a"].Success && rgb.Groups["a"].Value.TrimEnd('%') is var a && double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var alpha) && alpha == 0)
                return null;
            return (Part(rgb.Groups["r"].Value), Part(rgb.Groups["g"].Value), Part(rgb.Groups["b"].Value));
        }

        var word = Regex.Match(value, @"^[a-z]+").Value;
        return Named.TryGetValue(word, out var named) ? named : null;
    }

    private static (double Hue, double Sat, double Val) Hsv((int R, int G, int B) c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var hue = delta == 0 ? 0 : max == r ? 60 * ((g - b) / delta % 6) : max == g ? 60 * ((b - r) / delta + 2) : 60 * ((r - g) / delta + 4);
        if (hue < 0) hue += 360;
        return (hue, max == 0 ? 0 : delta / max, max);
    }

    /// <summary>Ruling ㉒: hue 340°–20°, saturation ≥ 0.5, brightness ≥ 0.4 (orange and Outlook's dark blue are not red).</summary>
    private static bool IsRed((int R, int G, int B) c)
    {
        var (hue, sat, val) = Hsv(c);
        return sat >= 0.5 && val >= 0.4 && (hue <= 20 || hue >= 340);
    }

    /// <summary>Ruling ㉒: a colour, or a dark shade; white and the light greys of code and quotes are not a highlight.</summary>
    private static bool IsBackground((int R, int G, int B) c)
    {
        var (_, sat, val) = Hsv(c);
        return sat >= 0.15 || val <= 0.85;
    }

    /// <summary>The marked runs of one line; runs with only white space between them are one (ruling ㉓).</summary>
    private static IEnumerable<List<Piece>> Passages(List<Piece> line)
    {
        var run = new List<Piece>();
        var gap = new List<Piece>();
        foreach (var piece in line)
        {
            if (piece.Marked)
            {
                if (run.Count > 0) run.AddRange(gap);
                gap.Clear();
                run.Add(piece);
            }
            else if (run.Count > 0 && Kept(piece.Text) == 0) gap.Add(piece);
            else
            {
                if (run.Count > 0) yield return run;
                run = [];
                gap.Clear();
            }
        }

        if (run.Count > 0) yield return run;
    }

    private static readonly Regex Closing = new(
        @"^(best|best wishes|best regards|kind regards|warm regards|warmest regards|many thanks|regards|thanks|thanks again|thank you|thank you all|sincerely|sincerely yours|yours sincerely|yours faithfully|yours truly|cheers|此致|此致敬礼|敬礼|谢谢|谢谢大家|祝好|祝学习进步|顺祝商祺|顺颂商祺)[\s,，.。!！]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex QuoteLine = new(@"^(on\s.{4,300}\swrote:|在.{2,300}写道[:：])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Ruling ㉔: the first line that is no longer this sender's own words: a signature's "-- ", a closing line, or the line
    /// that starts a reply's quote. A forward's "Original Message" and gmail_quote are not here: what was forwarded is the mail.
    /// </summary>
    private static int CutLine(List<List<Piece>> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var text = Collapse(string.Concat(lines[i].Select(p => p.Text)));
            if (text == "--" || Closing.IsMatch(text) || QuoteLine.IsMatch(text)) return i;
        }

        return lines.Count;
    }

    /// <summary>Ruling ㉔: the mail's title, a label ending in a colon, a web or mail address.</summary>
    private static bool Excluded(string text, string title)
    {
        if (text.EndsWith(':') || text.EndsWith('：')) return true;
        if (Regex.IsMatch(text, @"^(https?://|www\.)\S+$", RegexOptions.IgnoreCase) || Regex.IsMatch(text, @"^[^\s@]+@[^\s@]+\.[^\s@]+$")) return true;
        var plain = Plain(text);
        return title.Length > 0 && plain.Length > 0 && title.Contains(plain, StringComparison.Ordinal);
    }

    /// <summary>Lower case, single spaces, without the Re:/Fwd: in front: for comparing a passage with the title.</summary>
    private static string Plain(string? text)
    {
        var value = Collapse(text ?? string.Empty).ToLowerInvariant();
        string before;
        do
        {
            before = value;
            value = Regex.Replace(value, @"^(re|fw|fwd|aw|回复|答复|转发)\s*[:：]\s*", "", RegexOptions.CultureInvariant);
        }
        while (value != before);
        return value;
    }

    /// <summary>Ruling ㉓: more than 120 characters end at the last sentence end within them, else at a space, with an ellipsis.</summary>
    private static string Shorten(string text)
    {
        for (var i = MaxChars - 1; i >= MinChars - 1; i--)
        {
            var c = text[i];
            if (c is '。' or '！' or '？' or '；') return text[..(i + 1)];
            if (c is '.' or '!' or '?' && (i + 1 >= text.Length || text[i + 1] == ' ')) return text[..(i + 1)];
        }

        var space = text.LastIndexOf(' ', MaxChars - 2);
        return (space >= MinChars ? text[..space] : text[..(MaxChars - 1)]).TrimEnd() + "…";
    }

    private static string Collapse(string text) => Regex.Replace(text, @"\s+", " ").Trim();

    /// <summary>Characters that count: not white space, control or format (as the parser's own count).</summary>
    private static int Kept(string text)
    {
        var n = 0;
        foreach (var c in text)
            if (!char.IsWhiteSpace(c) && !char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format) n++;
        return n;
    }
}
