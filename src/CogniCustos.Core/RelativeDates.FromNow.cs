using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, own tries: 「提醒我两个小时后喝水」 was answered with the guide page on reminders, "I have a call in half an hour" with nothing. So long from now is an hour of today, over
/// midnight one of tomorrow; it is written as that day and hour before the sentence is read. 「考完两个小时后」, "two hours after class" count from something else and stay.
/// </summary>
public static partial class RelativeDates
{
    private static readonly Regex
        FromNowZh = new(@"(?:(?<=^|[，,。；;：:、\s]|提醒我们?|叫我们?|喊我|通知我|叫醒我|记得|记一下|麻烦你?|请|帮我|给我|我|我们|咱们|就|要|得|会|有|在|再|过|大概|大约|差不多|[改挪移推延调换放]到|推迟到|安排在|定在|约在)|(?<=了)(?=再过))\s*(?:再?过\s*)?"
            + LongZh + @"\s*(?:之后|以后|过后|后)(?![天面来果半台边排门院勤])|(?<=^|[，,。；;：:、\s])再?过\s*" + LongZh + @"(?=\s*(?:提醒|叫|喊|通知|记得|我|要|就|有|得|去|开|上|下|吃|喝|关|拿|取|出|打))", RegexOptions.CultureInvariant),
        FromNowEn = new(@"(?<!\b(?:can|could|cannot|can['’]t|finish(?:ed)?|done|read|learn(?:ed)?|solved?|wrote|did|walk|drive|get\s+there|arrived?|completed?|ready|usually|always)\b[^,.;!?\n]{0,30})\b(?:in|within)\s+(?:about\s+|around\s+)?"
            + LongEn + @"(?:['’]?s?['’]?\s+time\b)?(?!\s+(?:of|or|each|per|total|a\s+(?:day|week))\b)|" + LongEn + @"\s+from\s+now\b", Loose);

    /// <summary>The sentence with "in 2 hours", 「半小时后」 written as the day and the hour that is.</summary>
    public static string FromNow(string? sentence, DateTime now)
    {
        var said = sentence ?? string.Empty;
        if (said.Length is < 4 or > 300 || said.Contains('\n')) return said;
        var english = !said.Any(SearchTerms.IsCjk);
        return (english ? FromNowEn : FromNowZh).Replace(said, m =>
        {
            var minutes = LongIn(m.Groups["l"].Value);
            if (minutes is < 1 or > 20 * 60) return m.Value;
            var at = now.AddMinutes(minutes);
            var next = at.Date > now.Date;
            if (english) return $"{(next ? "tomorrow" : "today")} at {(at.Hour % 12 == 0 ? 12 : at.Hour % 12)}{(at.Minute > 0 ? $":{at.Minute:00}" : string.Empty)}{(at.Hour < 12 ? "am" : "pm")}";
            var half = at.Hour switch { < 6 => "凌晨", < 12 => "上午", 12 => "中午", < 18 => "下午", _ => "晚上" };
            return $"{(next ? "明天" : "今天")}{half}{(at.Hour > 12 ? at.Hour - 12 : at.Hour)}点{(at.Minute > 0 ? $"{at.Minute.ToString(CultureInfo.InvariantCulture)}分" : string.Empty)}";
        }, 1);
    }
}
