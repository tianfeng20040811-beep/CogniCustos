using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// "what is 20% of 50", 「50的20%是多少」, "5+5+20+20=?": a small sum in figures, worked out here and not by a model (12-26: the 4B took "20% of 50" for a question about the final exam). Only
/// what is asked for as a sum: "12/26-1/8" and "3-5" are days and hours.
/// </summary>
public static partial class SmallSum
{
    private const string N = @"\d{1,9}(?:\.\d{1,6})?";

    [GeneratedRegex(@"^\W*(?:(?:so|and|hey|ok(?:ay)?|btw|quick\s+question)[,:\s]+)*(?:(?:what(?:['’]?s|\s+is)|whats|how\s+much\s+is|calculate|work\s+out|count)\s+)?(?<p>" + N + @")\s*(?:%|％|percent|per\s+cent)\s+(?:of|from)\s+(?<of>" + N + @")\s*(?:marks?|points?)?\s*[?=.]*\s*$"
        + @"|^\W*(?:那么?|请问|算一?下|帮我算一?下|[，,：:\s])*(?<of>" + N + @")\s*(?:分|块|元)?的\s*(?:(?<p>" + N + @")\s*[%％]|百分之\s*(?<p>" + N + @"))\s*(?:是|等于|有)(?:多少|几|什么)(?:分|块|元)?[？?。=\s]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Share();

    [GeneratedRegex(@"^\W*(?:(?:so|and|hey|ok(?:ay)?|btw|quick\s+question)[,:\s]+)*(?<ask>(?:what(?:['’]?s|\s+is)|whats|how\s+much\s+is|calculate|work\s+out|算一?下|帮我算一?下|请问|那么?)\s*)?(?<s>" + N + @"(?:\s*(?:[+＋*×x÷/−-]|plus|minus|times|divided\s+by|加|减|乘以?|除以)\s*" + N + @"){1,12})\s*(?<end>[=＝]\s*[?？]*|(?:是|等于|一共|总共)\s*(?:多少|几)[？?。]*|[？?])?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Chain();

    /// <summary>What was asked, its result, and whether it is a share ("p|of"); null for anything else.</summary>
    public static (string Asked, string Result, bool Share)? Of(string? message)
    {
        var said = (message ?? string.Empty).Trim();
        if (said.Length is < 3 or > 90 || said.Contains('\n')) return null;
        if (Share().Match(said) is { Success: true } share)
            return ($"{share.Groups["p"].Value}|{share.Groups["of"].Value}", Shown(Read(share.Groups["p"].Value) * Read(share.Groups["of"].Value) / 100m), true);
        if (Chain().Match(said) is not { Success: true } chain) return null;
        var (asks, ends) = (chain.Groups["ask"].Success, chain.Groups["end"].Success);
        var sum = chain.Groups["s"].Value;
        var plain = Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(sum, @"\s*(?:plus|[+＋加])\s*", " + ", RegexOptions.IgnoreCase), @"\s*(?:minus|[−减])\s*|(?<=\s)-(?=\s)", " − ", RegexOptions.IgnoreCase), @"\s*(?:times|[*×x]|乘以?)\s*", " × ", RegexOptions.IgnoreCase), @"\s*(?:divided\s+by|÷|除以)\s*", " ÷ ", RegexOptions.IgnoreCase);
        // "3-5", "12/26", "8/1": days and hours, unless the sentence asks for a sum
        if (Regex.IsMatch(plain, @"\d\s*[-/]\s*\d"))
        {
            // "what is 100-35": no day and no hour has such a number
            var large = asks && Regex.Matches(plain, @"\d+").Any(n => n.Value.Length is > 2 and not 4 || n.Value.Length == 2 && int.Parse(n.Value, CultureInfo.InvariantCulture) > 31);
            if (!large && !(ends && chain.Groups["end"].Value.IndexOfAny(['=', '＝', '等', '多', '几']) >= 0) || Regex.IsMatch(plain, @"^\d{1,2}\s*[-/]\s*\d{1,2}$") && !large && !chain.Groups["end"].Value.StartsWith('=')) return null;
            plain = Regex.Replace(Regex.Replace(plain, @"\s*/\s*", " ÷ "), @"\s*-\s*", " − ");
        }

        if (!asks && !ends && !Regex.IsMatch(plain, "[+×÷]")) return null;
        var parts = Regex.Split(plain, @"\s+").Where(p => p.Length > 0).ToList();
        if (parts.Count < 3 || parts.Count % 2 == 0) return null;
        try
        {
            var (total, last, op) = (0m, Read(parts[0]), '+');
            for (var i = 1; i < parts.Count; i += 2)
            {
                var (sign, next) = (parts[i][0], Read(parts[i + 1]));
                if (sign == '×') last *= next;
                else if (sign == '÷') { if (next == 0) return null; last /= next; }
                else
                {
                    total = op == '−' ? total - last : total + last;
                    (op, last) = (sign, next);
                }
            }

            return (string.Join(' ', parts), Shown(op == '−' ? total - last : total + last), false);
        }
        catch (Exception ex) when (ex is OverflowException or FormatException)
        {
            return null;
        }
    }

    private const string
        ClockEn = @"(?:\d{1,2}(?:[:.]\d{2})?\s*(?:a\.?m\.?|p\.?m\.?)?|noon|midnight)",
        ClockZh = @"(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}(?:[:：]\d{2}|点(?:半|一刻|三刻|\d{1,2}分?)?)|(?:十[一二]?|[一二两三四五六七八九])点(?:半|一刻|三刻)?)",
        LongEn = @"(?<n>\d{1,3}(?:\.5)?|an?|one|two|three|four|five|half\s+an?)\s*(?<u>hours?|hrs?|h|minutes?|mins?|min)(?:\s+(?:and\s+)?(?:(?<half>a\s+half)|(?<m>\d{1,2})\s*(?:minutes?|mins?|min)))?",
        LongZh = @"(?<n>\d{1,3}|[一两二三四五六七八九十半]{1,3})\s*(?<u>个?半?小时|个?半?钟头|分钟|刻钟)(?:(?<m>\d{1,2})分钟?)?";

    [GeneratedRegex(@"^\W*(?:(?:so|and|hey|ok(?:ay)?|btw|quick\s+question)[,:\s]+)*(?:what(?:\s+time)?(?:['’]?s|\s+is|\s+will\s+it\s+be)?|when\s+is|whats)\s+(?:it\s+)?(?:(?<c>" + ClockEn + @")\s*(?<op>plus|\+|and|add|minus|less|-|−)\s*" + LongEn + "|" + LongEn + @"\s+(?<op>after|from|past|before|earlier\s+than|later\s+than)\s+(?<c>" + ClockEn + @"))\s*[?=.]*\s*$"
        + @"|^\W*(?:那么?|请问|算一?下|[，,\s])*(?<c>" + ClockZh + @")(?:再)?(?:(?<op>过|加上?|往后推?|后|减去?|往前推?|前)" + LongZh + "|" + LongZh + @"(?<op>之?后|以后|之?前|以前))(?:是|就是|等于)?(?:几点(?:几分)?|什么时候|多少)?[？?。=\s]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OnClock();

    /// <summary>"what is 3pm plus 90 minutes", 「三点再过90分钟是几点」: the hour it comes to (the 4B said 5 pm, 12-26); null for anything else.</summary>
    public static (string From, bool Later, int Minutes, string To, int Days)? Clock(string? message)
    {
        var said = (message ?? string.Empty).Trim();
        if (said.Length is < 6 or > 80 || said.Contains('\n') || OnClock().Match(said) is not { Success: true } m) return null;
        if (!said.Any(SearchTerms.IsCjk) && !Regex.IsMatch(said, "what|when", RegexOptions.IgnoreCase) || said.Any(SearchTerms.IsCjk) && !Regex.IsMatch(said, "几点|什么时候|多少|[?？=]")) return null;
        var clock = m.Groups["c"].Value.Trim();
        var known = Regex.IsMatch(clock, @"[ap]\.?m|noon|midnight|早上|上午|中午|下午|傍晚|晚上", RegexOptions.IgnoreCase);
        int start;
        if (Regex.IsMatch(clock, "^noon$", RegexOptions.IgnoreCase)) start = 12 * 60;
        else if (Regex.IsMatch(clock, "^midnight$", RegexOptions.IgnoreCase)) start = 0;
        else
        {
            var digits = Regex.Match(clock, @"(?<h>\d{1,2}|十[一二]?|[一二两三四五六七八九])(?:[:：.](?<m>\d{2})|点(?:(?<half>半)|(?<q>一刻|三刻)|(?<m>\d{1,2}))?)?");
            var h = int.TryParse(digits.Groups["h"].Value, out var hh) ? hh : digits.Groups["h"].Value switch { "十" => 10, "十一" => 11, "十二" => 12, "两" => 2, var z => "零一二三四五六七八九".IndexOf(z[0]) };
            var min = digits.Groups["half"].Success ? 30 : digits.Groups["q"].Success ? digits.Groups["q"].Value[0] == '一' ? 15 : 45 : int.TryParse(digits.Groups["m"].Value, out var mm) ? mm : 0;
            if (h > 23 || min > 59) return null;
            if (Regex.IsMatch(clock, @"p\.?m|下午|傍晚|晚上", RegexOptions.IgnoreCase) && h < 12) h += 12;
            if (Regex.IsMatch(clock, @"a\.?m", RegexOptions.IgnoreCase) && h == 12) h = 0;
            if (h > 12) known = true;
            start = h * 60 + min;
        }

        var n = m.Groups["n"].Value.ToLowerInvariant();
        var unit = m.Groups["u"].Value;
        var many = decimal.TryParse(n, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d
            : Regex.IsMatch(n, "^half|^半$") ? 0.5m : n switch { "a" or "an" or "one" or "一" => 1, "two" or "两" or "二" => 2, "three" or "三" => 3, "four" or "四" => 4, "five" or "五" => 5, _ => SpokenTimes.NumberIn(n) ?? 0 };
        var minutes = Regex.IsMatch(unit, "刻") ? many * 15 : Regex.IsMatch(unit, "^h|小时|钟头", RegexOptions.IgnoreCase) ? (many + (unit.Contains('半') || m.Groups["half"].Success ? 0.5m : 0)) * 60 : many;
        if (int.TryParse(m.Groups["m"].Value, out var more)) minutes += more;
        if (minutes is <= 0 or > 6000) return null;
        var later = !Regex.IsMatch(m.Groups["op"].Value, "minus|less|before|earlier|^[-−]|前|减", RegexOptions.IgnoreCase);
        var end = start + (int)(later ? minutes : -minutes);
        var days = (int)Math.Floor(end / 1440m);
        var at = end - days * 1440;
        string Show(int v) => known ? $"{v / 60:00}:{v % 60:00}" : $"{(v / 60 % 12 == 0 ? 12 : v / 60 % 12)}:{v % 60:00}";
        return (Show(start), later, (int)minutes, Show(at), known ? days : 0);
    }

    private static decimal Read(string number) => decimal.Parse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    private static string Shown(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture).Replace("-", "−", StringComparison.Ordinal);
}
