using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// The 12 o'clock of a night (ruling of 12-24): "今晚12点" and "tonight at 12" are the end of the day said. A deadline is that day at
/// 23:59; anything else starts at 00:00 of the next day, and the card and the answer say so. Shared by typed words and pictures.
/// </summary>
public static partial class SpokenTimes
{
    /// <summary>The words as quoted ("今晚12点"), the time on the next day ("00:00", "00:30"), and whether it is an end ("今晚12点前", "by 12 tonight").</summary>
    public sealed record NightHour(string Text, string Time, bool Before);

    private const string NightWord = @"今晚上?|今夜|明晚上?|明夜|后晚|当晚|昨晚上?|(?<=[一二三四五六日天号日])晚(?![上点饭餐会课])|晚上|夜里|夜晚|夜间|半夜|深夜|午夜";

    private static readonly Regex NightTwelveZh = new(
        $@"(?<!(?<![改调挪推移延])(?:到|至)\s*)(?<n>{NightWord})"
        // between the two nothing that is a time, an end or another half of the day ("今晚和小明12点看球", not "今晚的课改到中午12点")
        + @"(?<g>(?:(?!中午|正午|上午|下午|早)[^\d零一二两三四五六七八九十点时到至\-–~～，,。；;、\n]){0,8}?)"
        + @"(?<c>(?:12|十二)\s*(?>[点时]\s*(?:整|(?<q>半|一刻|三刻)|(?<m>[0-5]?\d)\s*分?|(?<q>" + MinuteWords + @"))?|[:：]\s?(?<m>[0-5]\d)))"
        + @"(?!\s*(?:\d|到|至|-|–|~|～))\s*(?<b>之前|以前|前)?",
        RegexOptions.CultureInvariant);

    private const string TwelveEn = @"(?:midnight|12(?:[:.](?<m>[0-5]\d))?(?:\s*(?:a\.?m\.?|midnight)(?![A-Za-z]))?)";

    private static readonly Regex NightTwelveEn = new(
        // "tonight 12 people come" has no hour in it: without "at" the 12 needs its minutes, am or midnight
        @"(?<![A-Za-z\d:.\-–])(?<!(?:(?<![A-Za-z])(?:to|until|till)|[\-–])\s*)(?:(?<b>by|before)\s+)?(?:tonight\s*,?\s+(?:(?:at|(?<b>by|before))\s+" + TwelveEn
        + @"|(?=midnight|12(?:[:.]\d|\s*(?:a\.?m|midnight)))" + TwelveEn + @")|(?:at\s+)?" + TwelveEn + @"\s+tonight)(?![A-Za-z\d:]|\s*(?:p\.?m|noon|to\s+\d|until|till|-|–))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // "before midnight", "due at midnight on Friday": the end of that day, with "tonight" or without (real window, 12-24)
    private static readonly Regex MidnightEn = new(
        @"(?<![A-Za-z])(?<b>by|before|due(?:\s+(?:at|by))?)\s+(?<w>midnight)(?![A-Za-z]|\s*(?:to|until|till|-|–))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The text with <paramref name="mark"/> where the 12 o'clock of a night stood, the word that makes it an end gone with it; what stands between the night and the hour stays.</summary>
    internal static string WithoutNightTwelve(string text, string mark)
    {
        text = NightTwelveZh.Replace(text, m => mark + m.Groups["g"].Value + (m.Groups["g"].Length > 0 ? mark : string.Empty));
        return MidnightEn.Replace(NightTwelveEn.Replace(text, mark), mark);
    }

    /// <summary>The one 12 o'clock of a night in <paramref name="text"/>; null when there is none, or when another clock time stands beside it.</summary>
    public static NightHour? NightTwelve(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var zh = NightTwelveZh.Match(text);
        var m = zh.Success ? zh : NightTwelveEn.Match(text);
        if (!m.Success) m = MidnightEn.Match(text);
        if (!m.Success) return null;
        var rest = text.Remove(m.Index, m.Length);
        if (AnyClock.IsMatch(rest)) return null;
        var minutes = m.Groups["q"].Value switch { "半" => 30, "一刻" => 15, "三刻" => 45, _ => m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : Minutes(m.Groups["q"]) ?? 0 };
        if (minutes > 59) return null;
        var words = m.Groups["w"].Success ? m.Groups["w"].Value : zh.Success ? m.Groups["n"].Value + m.Groups["c"].Value.Trim() : Regex.Replace(m.Value.Trim(), @"^(?:by|before|at)\s+", string.Empty, RegexOptions.IgnoreCase);
        return new NightHour(words, $"00:{minutes:00}", m.Groups["b"].Success);
    }

    // another clock time in the same sentence ("今晚12点看直播，明天3点开会"): its readers offer both
    private static readonly Regex AnyClock = new(
        @"(?:\d|[零一二两三四五六七八九十])\s*点(?!儿)|\d{1,2}[:：]\d{2}|(?<![A-Za-z\d])\d{1,2}\s*[ap]\.?m(?![A-Za-z])|(?<![A-Za-z])at\s+\d",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The day and time <paramref name="night"/> stands for, said of <paramref name="day"/>: a deadline is that day at 23:59, any other the next day.</summary>
    public static (DateTime Day, string Time) OnNight(NightHour night, DateTime day, bool deadline = false) =>
        deadline && night.Time == "00:00" ? (day.Date, "23:59") : (day.Date.AddDays(1), night.Time);
}
