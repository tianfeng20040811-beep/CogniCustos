using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Real window 12-24: the time boxes took "15:00" and nothing else, so "1500" was answered with an error. This reads the other ways a
/// student writes one time: "1500", "15.30", "3pm", "3.30 p.m.", "下午3点", "晚上八点半", "15点". What can be two times is still refused,
/// and the form then says how to write it: "3" and "3点" are night or afternoon, "晚上12点" is this day's end or the next day's start.
/// </summary>
public static partial class ClockWords
{
    private const string Hours = "零一二三四五六七八九十";

    [GeneratedRegex(@"^(?<h>\d{1,2})(?:[:.](?<m>\d{2})|(?<m>\d{2}))?(?<half>[ap])\.?m\.?$")]
    private static partial Regex HalfDay();

    [GeneratedRegex(@"^(?<h>\d{1,2})\.(?<m>\d{2})$")]
    private static partial Regex Dotted();

    [GeneratedRegex(@"^(?<h>\d{1,2}?)(?<m>\d{2})?$")]
    private static partial Regex Digits();

    [GeneratedRegex(@"^(?<part>凌晨|清晨|早上|早晨|上午|中午|下午|傍晚|晚上|夜里)?(?<h>\d{1,2}|[零一二两三四五六七八九十]{1,3})(?:[点點时時](?<m>半|一刻|三刻|整|\d{1,2}|[零一二三四五六七八九十]{1,3})?分?|:(?<m>\d{2}))$")]
    private static partial Regex Spoken();

    /// <summary>Null when it is not one time of the day.</summary>
    public static TimeSpan? Read(string? text)
    {
        if (CalendarItemView.ReadClock(text) is { } plain) return plain;
        var words = string.Concat((text ?? string.Empty).Normalize(NormalizationForm.FormKC).ToLowerInvariant().Where(c => !char.IsWhiteSpace(c)));
        if (HalfDay().Match(words) is { Success: true } english)
        {
            var hour = int.Parse(english.Groups["h"].Value);
            return hour is < 1 or > 12 ? null : At(hour % 12 + (english.Groups["half"].Value == "p" ? 12 : 0), Minute(english.Groups["m"].Value));
        }

        if (Dotted().Match(words) is { Success: true } dotted) return At(int.Parse(dotted.Groups["h"].Value), Minute(dotted.Groups["m"].Value));
        if (Digits().Match(words) is { Success: true } digits)
        {
            var hour = int.Parse(digits.Groups["h"].Value);
            // "0300" says that it is the night; "300" and "3" do not
            return digits.Groups["h"].Length == 2 && digits.Groups["m"].Success || IsPlain(hour) ? At(hour, Minute(digits.Groups["m"].Value)) : null;
        }

        if (Spoken().Match(words) is not { Success: true } spoken) return null;
        if (Number(spoken.Groups["h"].Value) is not { } said || Minute(spoken.Groups["m"].Value) is not { } minute) return null;
        return spoken.Groups["part"].Value switch
        {
            "" => said == 0 || IsPlain(said) ? At(said, minute) : null,
            "凌晨" or "清晨" or "早上" or "早晨" or "上午" => said < 12 ? At(said, minute) : null,
            "中午" => said is 11 or 12 ? At(said, minute) : said is 1 or 2 ? At(said + 12, minute) : null,
            "下午" => said is >= 1 and <= 11 ? At(said + 12, minute) : said >= 12 ? At(said, minute) : null,
            _ => said is >= 5 and <= 11 ? At(said + 12, minute) : said is > 12 ? At(said, minute) : null, // 傍晚, 晚上, 夜里
        };
    }

    /// <summary>An hour that nobody means the other half of the day with, or that the box has always read as the morning ("9:00").</summary>
    private static bool IsPlain(int hour) => hour is >= 8 and <= 23;

    private static TimeSpan? At(int hour, int? minute) => hour is >= 0 and <= 23 && minute is >= 0 and <= 59 ? new TimeSpan(hour, minute.Value, 0) : null;

    private static int? Minute(string words) => words switch { "" or "整" => 0, "半" => 30, "一刻" => 15, "三刻" => 45, _ => Number(words) };

    /// <summary>"8", "08", "八", "十二", "二十", "三十五"; null for characters in no such order.</summary>
    private static int? Number(string words)
    {
        if (int.TryParse(words, out var plain)) return plain;
        if (words == "零") return 0;
        words = words.Replace('两', '二').TrimStart('零');
        var ten = words.IndexOf('十');
        if (ten < 0) return words.Length == 1 ? Hours.IndexOf(words[0]) : null;
        if (ten > 1 || words.Length > ten + 2 || words.LastIndexOf('十') != ten) return null;
        return (ten == 0 ? 1 : Hours.IndexOf(words[0])) * 10 + (words.Length == ten + 1 ? 0 : Hours.IndexOf(words[^1]));
    }
}
