using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// C30 (the real 1.5B, 12-24): 「给小组群写一条消息，提醒大家今晚把自己那部分发给我」 came back as 「请把你们的部分发给我，谢谢！」, with no 今晚 in it. A day or an hour the
/// student gives for a text to somebody else has to stand in that text: it is asked for once more, and what is still left out is said under the answer.
/// </summary>
public static class WhenKept
{
    private const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Part = @"(?:早上|上午|中午|下午|傍晚|晚上)";
    private const string EnPart = @"(?:\s+(?:morning|afternoon|evening|night))";
    private const string EnDay = @"(?<d>mon|tues|wednes|thurs|fri|satur|sun)day";
    private const string Month = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)";

    private static readonly Regex Words = new(
        $@"(?<h>(?:早上|上午|中午|下午|傍晚|晚上)?\s*(?<hn>\d{{1,2}}|[一二两三四五六七八九十]{{1,3}})\s*点(?!心|钟?以前写)(?:半|\d{{1,2}}分?|[一二三四五]?十[一二三四五六七八九]?分?)?)|(?<h>\b(?<hn>\d{{1,2}})(?::\d{{2}})?\s*(?:am|pm)\b)"
        + $@"|(?<date>\d{{1,2}}\s*月\s*\d{{1,2}}\s*[日号]|(?<![\d月])\d{{1,2}}\s*[号日](?!线|楼|码)|\b\d{{1,2}}(?:st|nd|rd|th)?\s+{Month}\b|\b{Month}\s+\d{{1,2}}(?:st|nd|rd|th)?\b)"
        + $@"|(?<week>(?:这个?|本|下个?)?(?:周|星期|礼拜)(?<w>[一二三四五六日天]){Part}?)|(?<week>\b(?:next\s+|this\s+)?{EnDay}{EnPart}?\b)"
        + $@"|(?<rel>大后天|后天{Part}?|明天{Part}?|明晚|明早|今天{Part}?|今晚上?|今早|\bthe\s+day\s+after\s+tomorrow\b|\btomorrow{EnPart}?\b|\btonight\b|\bthis\s+(?:morning|afternoon|evening)\b|\btoday\b)", Plain);

    /// <summary>The words that ask for the text; a time in front of them is when the student wants it, not what it says ("今晚帮我写一封…").</summary>
    private static readonly Regex Asks = new(
        @"(?:写|起草|拟|编|发|回)(?:一?下|个|一?[封条段份篇则])?[^，,。：:]{0,12}?(?:邮件|信息|消息|短信|信|通知|公告|留言|微信|私信|回复|假条|请假条|话|文案)|\b(?:write|draft|word|compose|send|text|e-?mail|message|reply(?:\s+to)?|tell)\b", Plain);

    /// <summary>What the request says of when and the text does not, in the student's words; empty when nothing is left out or the text gives a date of its own.</summary>
    public static IReadOnlyList<string> Missing(string request, string text)
    {
        if (text.Trim().Length == 0) return [];
        var from = Asks.Match(request) is { Success: true } asks ? asks.Index : 0;
        var gone = new List<string>();
        foreach (Match m in Words.Matches(request))
        {
            if (m.Index < from && !Follows(request, m)) continue;
            if (!Says(text, m)) gone.Add(m.Value.Trim());
        }

        return gone.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>「我明天去不了，帮我写封邮件跟老师说」: said before the asking, and about the student, so the text needs it.</summary>
    private static bool Follows(string request, Match when)
    {
        var after = request[(when.Index + when.Length)..];
        var end = after.IndexOfAny(['，', ',', '。', '.', '；', ';']);
        return end >= 2 && !Asks.IsMatch(after[..end]);   // the clause goes on with something of its own before the text is asked for
    }

    private static readonly Regex AnyDate = new($@"\d{{1,2}}\s*月\s*\d{{1,2}}\s*[日号]|\d{{4}}-\d{{1,2}}-\d{{1,2}}|\b\d{{1,2}}(?:st|nd|rd|th)?\s+{Month}\b|\b{Month}\s+\d{{1,2}}\b|\b\d{{1,2}}/\d{{1,2}}\b", Plain);

    private static bool Says(string text, Match m)
    {
        if (text.Contains(m.Value.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        if (m.Groups["h"].Success)
        {
            if (Number(m.Groups["hn"].Value) is not { } hour) return true;   // not read: nothing is said about it
            var other = hour < 12 ? hour + 12 : hour - 12;
            return Regex.IsMatch(text, $@"(?<!\d)(?:{hour}|{other}|{hour:00}|{other:00})\s*(?:[:：]|点|时|\s*(?:am|pm|a\.m|p\.m|o'clock))|(?<![一二三四五六七八九十两]){Chinese(hour)}\s*[点时]", Plain);
        }

        if (AnyDate.IsMatch(text)) return true;   // the text gives the day as a date
        if (m.Groups["date"].Success)
        {
            var day = Regex.Match(m.Value, @"\d{1,2}(?=\s*[号日])|(?<!\d)\d{1,2}(?!\d)").Value;
            return day.Length > 0 && Regex.IsMatch(text, $@"(?<!\d)0?{day}(?:\s*[号日]|st|nd|rd|th)", Plain);
        }

        if (m.Groups["week"].Success)
        {
            var at = m.Groups["w"].Success ? "一二三四五六日天".IndexOf(m.Groups["w"].Value[0]) is var i && i == 7 ? 6 : i
                : Array.IndexOf(Days, m.Groups["d"].Value.ToLowerInvariant());
            return at >= 0 && Regex.IsMatch(text, $@"(?:周|星期|礼拜){(at == 6 ? "[日天]" : "一二三四五六"[at])}|\b{Days[at]}day\b", Plain);
        }

        var said = m.Value.ToLowerInvariant();
        var same = said.Contains("后天") || said.Contains("after tomorrow") ? "后天|day after tomorrow"
            : said.StartsWith('明') || said.StartsWith("tomorrow", StringComparison.Ordinal) ? "明天|明早|明晚|明日|tomorrow"
            : said.Contains('晚') || said.Contains("tonight") || said.Contains("evening") ? "今晚|今天晚上|今天夜里|今夜|tonight|this evening"
            : "今天|今晚|今日|今早|today|tonight|this (?:morning|afternoon|evening)";
        return Regex.IsMatch(text, same, Plain);
    }

    private static readonly string[] Days = ["mon", "tues", "wednes", "thurs", "fri", "satur", "sun"];

    private static int? Number(string s)
    {
        if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return n is >= 0 and <= 24 ? n : null;
        for (var i = 1; i <= 24; i++) if (Chinese(i) == s || i == 2 && s == "二") return i;
        return null;
    }

    private static string Chinese(int n)
    {
        const string digits = "零一两三四五六七八九";
        return n < 10 ? digits[n].ToString() : (n >= 20 ? "二十" : "十") + (n % 10 == 0 ? string.Empty : n % 10 == 2 ? "二" : digits[n % 10].ToString());
    }

    /// <summary>The last line of the second asking.</summary>
    public static string Again(IReadOnlyList<string> missing, bool chinese) => chinese
        ? $"要写进去的时间：{string.Join("、", missing)}。上一次漏写了，这次一定要写上。"
        : $"The text must say when: {string.Join(", ", missing)}. It was left out last time.";

    /// <summary>Under an answer that still leaves it out.</summary>
    public static string Note(IReadOnlyList<string> missing) => PromptLanguage.A($"这段里没有写到「{string.Join("」「", missing)}」，发之前请补上。",
        $"This text does not say \"{string.Join("\", \"", missing)}\". Add it before you send it.", $"Teks ini tidak menyebut \"{string.Join("\", \"", missing)}\". Tambah perkara itu sebelum anda menghantarnya.");
}
