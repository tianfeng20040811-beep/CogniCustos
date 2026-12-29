using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// F15 (real window on the final package, 12-24): 「第二点再讲细一点」 got the last answer once more, word for word. The program knows which point is meant,
/// takes it out of the answer it stands in, and sees when a new answer only repeats the old one. No model takes part.
/// </summary>
public static class PointAsked
{
    private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string Han = "一二三四五六七八九十";

    // "第二点钟", "第三点半" are hours; a day ("第二天") is no point
    private static readonly Regex Which = Words(
        @"(?:第\s*(?<n>[一二两三四五六七八九十]|\d{1,2})|(?<last>最后(?:那|这)?一?))\s*(?:个?(?:要点|方面|部分|步骤|原因|理由)|[点条项步]|个(?!月|星期|礼拜|小时|学期))(?!\s*(?:钟|半|整|\d))"
        + @"|\b(?:(?<n>first|second|third|fourth|fifth|sixth|1st|2nd|3rd|4th|5th|6th)|(?<last>last|final))\s+(?:point|one|item|bullet|reason|step|part)\b|\b(?:of|on|about|explain)\s+the\s+(?<n>first|second|third|fourth|fifth|sixth)(?=\W*$)|\b(?:point|number|item|bullet|step|reason)\s*#?(?<n>\d{1,2}|one|two|three|four|five|six)\b"
        + @"|\b(?:perkara|isi|poin|langkah|sebab)\s+(?:yang\s+)?(?:(?<n>pertama|kedua|ketiga|keempat|kelima)|(?<last>terakhir))\b");

    private static readonly Regex More = Words(
        @"细|展开|具体|再(?:讲|说|解释)|多(?:讲|说)|(?:讲|说)(?:讲|说|一?下|清楚)|解释|说明|(?:什么|啥)意思|(?:不|没)(?:太|大|听|看)*(?:懂|明白|理解)|举.{0,3}例|例子|为什么|为啥|怎么|呢\W*$|深入|补充|继续"
        + @"|\b(?:more|details?|explain|expand|elaborate|means?|why|how|understand|examples?|deeper|clarify|what\s+about|tell\s+me\s+about|go\s+(?:into|on|over)|lagi|lanjut|terangkan|jelaskan|huraikan|contoh|maksud|kenapa|mengapa)\b");

    // 「刚才第四个又是啥」; "第二个作业是什么时候" has a thing of its own
    private static readonly Regex IsWhat = Words(@"^(?:刚才|刚刚|上面|前面|你?说的|讲的|的|那|\W)*(?:又|到底|究竟)?(?:是|叫)(?:什么|啥)(?:来着|呀|啊)?\W*$|^\W*(?:and\s+|so\s+)?what\s+(?:was|is)\s+(?:the|that)?\W*(?:again)?\W*$");

    /// <summary>Which point of the answer is asked about: from 1, or 0 for the last one. Null: none.</summary>
    public static int? In(string? message)
    {
        var t = (message ?? string.Empty).Trim();
        if (t.Length is 0 or > 60 || Which.Match(t) is not { Success: true } m) return null;
        // "第二点" and nothing else, or more is asked of it
        if (!More.IsMatch(t.Remove(m.Index, m.Length)) && !IsWhat.IsMatch(t.Remove(m.Index, m.Length)) && Regex.Replace(t.Remove(m.Index, m.Length), @"\b(?:and|then|the|so|ok|what|is|s)\b|[\W的那]", string.Empty, RegexOptions.IgnoreCase).Length > 0) return null;
        return m.Groups["last"].Success ? 0 : Number(m.Groups["n"].Value);
    }

    private static int? Number(string s) => int.TryParse(s, out var d) ? d is > 0 and < 30 ? d : null : s.ToLowerInvariant() switch
    {
        "两" => 2,
        "first" or "1st" or "one" or "pertama" => 1,
        "second" or "2nd" or "two" or "kedua" => 2,
        "third" or "3rd" or "three" or "ketiga" => 3,
        "fourth" or "4th" or "four" or "keempat" => 4,
        "fifth" or "5th" or "five" or "kelima" => 5,
        "sixth" or "6th" or "six" => 6,
        { Length: 1 } one when Han.Contains(one, StringComparison.Ordinal) => Han.IndexOf(one, StringComparison.Ordinal) + 1,
        _ => null,
    };

    private static readonly Regex Marked = Words(@"^\s*(?:[*#>\s]*)(?:第\s*(?<h>[一二三四五六七八九十])\s*(?:点|条|步|个?方面)?\s*[、，,：:.]?|[（(]?(?<d>\d{1,2})\s*[)）、．:：]|(?<d>\d{1,2})\.(?!\d)|(?<h>[一二三四五六七八九十])\s*、|[（(](?<h>[一二三四五六七八九十])[)）]|(?<c>[①②③④⑤⑥⑦⑧⑨⑩]))\s*(?<t>.*)$");
    private static readonly Regex Bullet = Words(@"^(?<in>\s*)[-*•·–]\s+(?<t>\S.*)$");
    private static readonly Regex Ordinal = Words(@"^\s*(?:首先|其次|再次|再者|然后|接着|此外|另外|最后|first(?:ly)?|second(?:ly)?|third(?:ly)?|next|then|finally|lastly)\s*[，,：:]\s*(?<t>.*)$");
    private static readonly Regex Inline = Words(@"(?<=[。；;！!？?：:，,.\s])(?=\d{1,2}[)）.、．]\s*[^\d\s])|(?=[①②③④⑤⑥⑦⑧⑨⑩])|(?<=[。；;！!？?.]\s*)(?=(?:首先|其次|再次|再者|此外|另外|最后)[，,]|(?:First|Second|Third|Finally|Lastly)(?:ly)?,)");

    /// <summary>The words of one point of an answer: a numbered one, a dash, or 首先 … 其次 …. Null when the answer has no such point.</summary>
    public static string? Of(string? answer, int number)
    {
        var points = Points(answer ?? string.Empty);
        var at = number == 0 ? points.Count - 1 : number - 1;
        return points.Count > 1 && at < points.Count && points[at].Length > 1 ? points[at] : null;
    }

    private static readonly Regex SentenceEnd = new(@"(?<=[。！？!?])\s*|(?<=\.)\s+(?=[\p{Lu}\d""“(])|\s*\n+\s*", RegexOptions.CultureInvariant);

    /// <summary>
    /// The built-in 1.5B often answers in one paragraph (12-24, real model): then the second point is its second sentence. Null when the answer has points
    /// of its own, or fewer sentences than that.
    /// </summary>
    public static (string Text, int Number)? Sentence(string? answer, int number)
    {
        if (Points(answer ?? string.Empty).Count > 1) return null;
        var said = SentenceEnd.Split((answer ?? string.Empty).Replace("**", string.Empty)).Select(x => x.Trim()).Where(x => x.Count(char.IsLetter) > 1).ToList();
        var at = number == 0 ? said.Count - 1 : number - 1;
        return said.Count > 1 && at < said.Count ? (said[at], at + 1) : null;
    }

    private static readonly Regex Listed = Words(@"(?:分别是|分别为|包括|就是|有|是)(?:以下|这)?[一二三四五六七八九十\d]*[个点种条]?[：:，,]?\s*(?<l>[^\n。；;：:，,]{1,16}(?:、[^\n。；;：:，,]{1,16}){2,}(?:、?(?:以及|和|及|与)[^\n。；;：:，,]{1,16})?)(?=[。；;，,\n]|$)|(?:\bare|\binclude|\bnamely|:)\s+(?<l>[^\n.;:,]{2,40}(?:,\s+(?!and\b)[^\n.;:,]{2,40}){1,8},?\s+and\s+[^\n.;:,]{2,40})(?=[.;\n]|$)");

    /// <summary>「四点分别是：原子性、一致性、隔离性、持久性」: the points of an answer that names them in one sentence.</summary>
    // a long answer counts when its first sentence is the list and the rest speaks of each of them
    private static List<string> InOneSentence(string answer) => Listed.Match((answer.Length < 260 ? answer : FirstWithList(answer)).Replace("**", string.Empty)) is { Success: true } m
        ? Regex.Split(m.Groups["l"].Value, m.Groups["l"].Value.Contains('、') ? "、?(?:以及)|[、]|(?<=.{2})和(?=[^、]{2,}$)" : Regex.IsMatch(m.Groups["l"].Value, @",\s+and\s") ? @",\s+(?:and\s+)?" : @",\s+(?:and\s+)?|\s+and\s+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList() : [];

    /// <summary>The first of the opening three sentences that names three or more things.</summary>
    private static string FirstWithList(string answer) => Regex.Split(answer.Trim(), @"(?<=[。.])(?=\s|[^\s\d.])|\n").Where(x => x.Trim().Length > 0).Take(3).ToList() is { Count: > 0 } opening ? opening.FirstOrDefault(x => Listed.IsMatch(x)) ?? opening[0] : answer;

    private static List<string> Points(string answer)
    {
        var points = Marks(answer);
        return points.Count > 1 ? points : InOneSentence(answer);
    }

    private static List<string> Marks(string answer)
    {
        var lines = Inline.Replace(answer.Replace("\r", string.Empty), "\n").Split('\n');
        var numbered = Collect(lines, (line, have) => Marked.Match(line) is { Success: true } m && Count(m) == have + 1 ? m.Groups["t"].Value : null);
        if (numbered.Count > 1) return numbered;
        var least = lines.Select(l => Bullet.Match(l)).Where(m => m.Success).Select(m => m.Groups["in"].Length).DefaultIfEmpty(0).Min();
        var dashes = Collect(lines, (line, _) => Bullet.Match(line) is { Success: true } m && m.Groups["in"].Length == least ? m.Groups["t"].Value : null);
        return dashes.Count > 1 ? dashes : Collect(lines, (line, _) => Ordinal.Match(line) is { Success: true } m ? m.Groups["t"].Value : null);
    }

    private static int Count(Match m) => m.Groups["d"].Success ? int.Parse(m.Groups["d"].Value)
        : m.Groups["c"].Success ? "①②③④⑤⑥⑦⑧⑨⑩".IndexOf(m.Groups["c"].Value, StringComparison.Ordinal) + 1 : Han.IndexOf(m.Groups["h"].Value, StringComparison.Ordinal) + 1;

    private static List<string> Collect(string[] lines, Func<string, int, string?> start)
    {
        var (points, open) = (new List<StringBuilder>(), false);
        for (var i = 0; i < lines.Length; i++)
        {
            if (start(lines[i], points.Count) is { } text) { points.Add(new StringBuilder(text)); open = true; }
            else if (lines[i].Trim().Length == 0) open = open && i + 1 < lines.Length && (lines[i + 1].StartsWith(' ') || lines[i + 1].Trim().Length == 0);   // what closes the list is no part of its last point
            else if (open) points[^1].Append('\n').Append(lines[i].Trim());
        }

        return points.Select(p => p.ToString().Replace("**", string.Empty).Trim() is var t && t.Length > 400 ? t[..400] : p.ToString().Replace("**", string.Empty).Trim()).ToList();
    }

    /// <summary>Four fifths of what the new answer says stood in the old one.</summary>
    public static bool Repeats(string answer, string before)
    {
        var (now, old) = (Pieces(answer), Pieces(before).ToHashSet(StringComparer.Ordinal));
        return now.Count == 0 || now.Count(old.Contains) >= 0.8 * now.Count;
    }

    // pairs of characters in Chinese, pairs of words elsewhere
    private static List<string> Pieces(string text)
    {
        var words = Regex.Matches(text.ToLowerInvariant(), @"[\u4e00-\u9fff]|[\p{L}\p{N}]+").Select(m => m.Value).ToList();
        return words.Zip(words.Skip(1), (a, b) => a + " " + b).Distinct(StringComparer.Ordinal).ToList();
    }
}
