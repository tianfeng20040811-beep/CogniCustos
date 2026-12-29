using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, own tries: 「明天下午三点开会，四点去图书馆」, "meeting tomorrow at 3pm, library at 4". The second hour says no half of the day, so it was no hour of its own: the program asked what the
/// thing is called, and a model put down one of the two. It is the next hour of that name after the one before it. 「早上九点有课，八点看电影」 may be either half and is asked about.
/// </summary>
public static partial class RelativeDates
{
    private static readonly Regex NextPart = new(@"[，,。；;！!？?\n]+|然后|之后|接着|再(?=[\d一二两三四五六七八九十])|\b(?:and|then)\b|\.\s", Loose),
        BareZh = new(@"(?<![\d:：.第一二三四五六七八九十])(?<h>1[0-2]|[1-9]|十[一二]?|[一二两三四五六七八九])点(?<m>半|钟|整|[0-5]?\d分?|一刻|三刻)?(?![\d要儿点]|意见|建议|内容|问题|注意|理由|原因|想法|说明|心得|感想|希望|不同|区别)", RegexOptions.CultureInvariant),
        BareEn = new(@"\b(?:at|by|around|about|from|before)\s+(?<h>1[0-2]|[1-9])(?::(?<m>[0-5]\d))?(?!\d|:|\.\d|\s*(?:[ap]\.?m\b|o['’]?clock|%|st\b|nd\b|rd\b|th\b|(?:people|persons?|chapters?|pages?|questions?|hours?|minutes?|mins?|days?|weeks?|laps?|km|marks?|points?|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*)\b))", Loose);

    /// <summary>The sentence with the half of the day written to an hour that follows another one.</summary>
    internal static string InSequence(string said)
    {
        if (!said.Any(char.IsAsciiDigit) && !said.Contains('点') || said.Length > 300) return said;
        var english = !said.Any(SearchTerms.IsCjk);
        int? before = null;
        var (built, from) = (new System.Text.StringBuilder(), 0);
        foreach (var (start, length) in PartsOf(said))
        {
            var part = said.Substring(start, length);
            built.Append(said, from, start - from);
            from = start + length;
            if (ImageEvents.TimeOf(part) is { AmPmUnclear: false, Start.Length: 5 } full)
            {
                // the end of 「三点到五点」 is what the next one comes after
                before = Minutes(full.EndAssumed || full.End.Length != 5 || string.CompareOrdinal(full.End, full.Start) <= 0 ? full.Start : full.End);
                built.Append(part);
                continue;
            }

            if (before is { } last && !IntentFrame.SaysHalfOfDay(part) && (english ? BareEn : BareZh).Match(part) is { Success: true } m
                && SpokenTimes.NumberIn(m.Groups["h"].Value) is >= 1 and <= 12 and var h)
            {
                var minute = m.Groups["m"].Value switch { "半" => 30, "一刻" => 15, "三刻" => 45, var w when int.TryParse(w.TrimEnd('分'), NumberStyles.None, CultureInfo.InvariantCulture, out var n) => n, _ => 0 };
                var early = h % 12 * 60 + minute;
                // later in the same half, or past noon: at one to five in the morning nobody plans anything
                int? at = last < 720 ? early > last ? early : h is 12 or <= 5 ? early + 720 : null : early + 720 > last ? early + 720 : null;
                if (at is { } on)
                {
                    before = on;
                    built.Append(english ? part[..(m.Index + m.Length)] + (on < 720 ? "am" : "pm") + part[(m.Index + m.Length)..]
                        : part[..m.Index] + (on < 720 ? "上午" : on < 780 ? "中午" : on < 1080 ? "下午" : "晚上") + part[m.Index..]);
                    continue;
                }
            }

            built.Append(part);
        }

        said = built.Append(said, from, said.Length - from).ToString();
        // 「下午三点开会，四点结束」, "meeting at 3pm, ends at 4": from three to four, no second thing
        said = StartsZh.Replace(said, string.Empty);
        said = UntilZh.Replace(UntilEn.Replace(said, m => $"{m.Groups["start"].Value} to {(m.Groups["end"].Value.ToLowerInvariant() switch { "noon" or "midday" => "12pm", "midnight" => "11:59pm", _ => m.Groups["end"].Value })}{m.Groups["rest"].Value}"), "${start}到${end}${rest}");
        // 「明天早上七点坐车回槟城，十一点到」, "bus to KL at 7am, arrives at 11am" (12-25): the ride is from seven to eleven
        if (Rides.IsMatch(said)) said = ArrivesZh.Replace(ArrivesEn.Replace(said, "${start} to ${end}${rest}"), "${start}到${end}${rest}");
        return EndsZh.Replace(EndsEn.Replace(said, "${start} to ${end}${rest}"), "${start}到${end}${rest}");
    }

    private const string HourZh = @"(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|钟|整|[0-5]?\d分?|一刻|三刻)?";

    private static readonly Regex Rides = new(@"车|飞机|航班|高铁|动车|机票|坐船|飞(?=[\u4e00-\u9fff])|\b(?:bus|train|flight|fly(?:ing)?|ferry|coach|plane|drive|driving(?!\s+(?:lessons?|practi[cs]e|tests?|class(?:es)?|exams?|school|course|theory|licen[cs]e|instructor)\b)|ets|leave|depart(?:s|ing)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        ArrivesZh = new(@"(?<start>(?:凌晨|早上|上午|中午|下午|傍晚|晚上)\s*" + HourZh + @")(?!\s*(?:到|至|-|–|~|～|前|之前|以前))(?<rest>[^，,。；;！!？?\n]{0,20}?)[，,]\s*(?:大概|大约|差不多|估计|预计|\s)*(?<end>(?:上午|中午|下午|傍晚|晚上)\s*" + HourZh
            + @")\s*(?:左右)?\s*(?:就|才|能|会|可以)*\s*(?:到(?:达|站|那边?|那里|家)?|抵达|落地)了?(?=\s*(?:$|[，,。；;！!]))", RegexOptions.CultureInvariant),
        ArrivesEn = new(@"(?<start>\b\d{1,2}(?::\d\d)?\s*[ap]\.?m\b\.?)(?!\s*(?:to|till|until|-|–))(?<rest>[^,.;?!\n]{0,40}?)\s*(?:[,;]\s*(?:and\s+)?|\s+and\s+)(?:(?:it|I|we)\s+)?(?:should\s+|will\s+)?(?:arriv(?:es?|ing)|lands?|landing|gets?\s+(?:there|in)|reach(?:es|ing)?)\s+(?:there\s+)?(?:at\s+|by\s+|around\s+|about\s+)?(?<end>\d{1,2}(?::\d\d)?\s*[ap]\.?m\b\.?)(?=\s*(?:$|[,.;!]))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex EndsZh = new(@"(?<start>(?:凌晨|早上|上午|中午|下午|傍晚|晚上)\s*" + HourZh + @")(?!\s*(?:到|至|-|–|~|～|前|之前|以前))(?<rest>[^，,。；;！!？?\n]{0,20}?)[，,]\s*(?:大概|大约|差不多|估计|预计|到|\s)*(?<end>(?:上午|中午|下午|傍晚|晚上)\s*" + HourZh
            + @")\s*(?:左右)?\s*(?:就|才|能|会|可以)*\s*(?:结束|散场|散会|下课|[开打考上看吃弄做]完|完事)了?(?=\s*(?:$|[，,。；;！!]))", RegexOptions.CultureInvariant),
        // 「晚上八点复习，复习到十点」, "revision at 8pm, until 10pm"; not 「下午三点，改到四点」
        UntilZh = new(@"(?<start>(?:凌晨|早上|上午|中午|下午|傍晚|晚上)\s*" + HourZh + @")(?!\s*(?:到|至|-|–|~|～|前|之前|以前))(?<rest>[^，,。；;！!？?\n]{0,20}?)[，,]\s*(?:大概|大约|差不多|估计|预计|一直|就|会|要|\s)*(?![改换挪移调推延])(?:[\p{IsCJKUnifiedIdeographs}]{1,3})?(?<![改换挪移调推延提])(?:到|至)\s*(?<end>(?:凌晨|早上|上午|中午|下午|傍晚|晚上)\s*" + HourZh
            + @")\s*(?:左右|为止|结束|吧|就行|就好|就可以|就够了?|了)*(?=\s*(?:$|[，,。；;！!]))", RegexOptions.CultureInvariant),
        UntilEn = new(@"(?<start>\b\d{1,2}(?::\d\d)?\s*[ap]\.?m\b\.?)(?!\s*(?:to|till|until|-|–))(?<rest>[^,.;?!\n]{0,40}?)\s*[,;]?\s+(?:and\s+)?(?:(?:it|that|which)\s+)?(?:(?:runs?|lasts?|goes(?:\s+on)?|going|lasting|staying|stays?)\s+)?(?:until|till)\s+(?:about\s+|around\s+)?(?<end>\d{1,2}(?::\d\d)?\s*[ap]\.?m\b\.?|noon\b|midday\b|midnight\b)", Loose),
        // 「九点开始学数据库」: the start is the hour's, not the name's
        StartsZh = new(@"(?<=(?:\d|[一二两三四五六七八九十])点(?:半|钟|整|[一三]刻|[0-5]?\d分?)?|[:：][0-5]\d)\s*(?:就|才|正式)?开始(?=[^，,。；;！!？?\s的了吧吗呢]{2})", RegexOptions.CultureInvariant),
        EndsEn = new(@"(?<start>\b\d{1,2}(?::\d\d)?\s*[ap]\.?m\b\.?)(?!\s*(?:to|till|until|-|–))(?<rest>[^,.;?!\n]{0,40}?)\s*(?:[,;]\s*(?:and\s+)?|\s+and\s+)(?:(?:it|that|which)\s+)?(?:should\s+|will\s+)?(?:ends?|ending|finish(?:es)?|finishing|(?:is|be)\s+over|goes\s+on)\s+(?:at\s+|by\s+|around\s+|about\s+|until\s+|till\s+)?(?<end>\d{1,2}(?::\d\d)?\s*[ap]\.?m\b\.?)", Loose);

    private static int Minutes(string clock) => int.Parse(clock[..2], CultureInfo.InvariantCulture) * 60 + int.Parse(clock[3..], CultureInfo.InvariantCulture);

    private static IEnumerable<(int Start, int Length)> PartsOf(string said)
    {
        var from = 0;
        foreach (Match cut in NextPart.Matches(said))
        {
            if (cut.Index > from) yield return (from, cut.Index - from);
            from = cut.Index + cut.Length;
        }

        if (from < said.Length) yield return (from, said.Length - from);
    }
}
