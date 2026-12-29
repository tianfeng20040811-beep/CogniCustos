using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, from unseen conversations: "dinner with Miro tomorrow at 7", 「周六十一点半约小陈吃饭」 and 「明天八点吃早饭」 were each asked "in the morning or the afternoon?". A meal, a film and the like tell the half of the
/// day themselves. Only the hours that go with the thing: dinner at 7 is in the evening, lunch at 9 is still asked.
/// </summary>
public static class HalfByThing
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex
        Morning = new(@"早饭|早餐|早茶|晨跑|晨练|晨读|晨会|早读|早操|早自习|早课|日出|升旗|起床|\b(?:breakfast|sunrise|wak(?:e|ing)\s+(?:me\s+)?up|wak(?:e|ing)\s+me|get(?:ting)?\s+up|sarapan)\b", Loose),
        Noon = new(@"午饭|午餐|中饭|午休|午睡|午觉|\b(?:lunch|brunch|makan\s+tengah\s*hari)\b", Loose),
        Evening = new(@"晚饭|晚餐|晚宴|年夜饭|团圆饭|晚自习|晚课|夜跑|夜市|夜宵|宵夜|日落|\b(?:dinner|supper|sunset|night\s+(?:market|run|class|out)|makan\s+malam)\b", Loose),
        Meal = new(@"吃饭|吃个饭|吃顿饭|约饭|饭局|聚餐|火锅|烧烤|烤肉|自助餐|庆功|披萨|撸串|\b(?:pizza|potluck|farewell|eat(?:ing)?\s+(?:out|together|with|at)|hot\s?pot|steamboat|bbq|barbecue|buffet)\b", Loose),
        BigMeal = new(@"饭局|聚餐|火锅|烧烤|烤肉|庆功|披萨|撸串|\b(?:hot\s?pot|steamboat|bbq|barbecue|pizza|potluck|farewell)\b", Loose),
        Show = new(@"看电影|电影院|演唱会|音乐会|去唱歌|唱K|KTV|\b(?:movies?|cinema|concert|karaoke|clubbing)\b", Loose),
        Night = new(@"晚|夜|凌晨|跨年|\b(?:tonight|midnight|night|evening|party|countdown|new\s+year)\b", Loose),
        NoShow = new(@"彩排|排练|排队|布置|比赛|票|志愿|兼职|\b(?:rehearsal|practice|set\s*up|setup|tickets?|volunteer\w*|shift|booth)\b", Loose);

    /// <summary>「晚上」, 「下午」, 「上午」 or 「早上」 for an hour said without its half of the day; null when the thing does not tell.</summary>
    /// <param name="what">The name of the entry and the sentence it was said in.</param>
    public static string? Of(string? what, string? hourWords)
    {
        if (what is not { Length: > 0 } || hourWords is not { Length: > 0 } || IntentFrame.SaysHalfOfDay(hourWords) || HourOf(hourWords) is not (>= 1 and <= 12 and var h)) return null;
        // "lunch tomorrow at 12", "meeting at 12": noon, as 「12点」 is (22a K1), unless something in it speaks of the night
        if (h == 12) return Night.IsMatch(what) || Evening.IsMatch(what) ? null : "中午";
        var night = h >= 6 ? "晚上" : "下午";
        var said = new List<string>();
        if (Morning.IsMatch(what)) said.Add(h >= 4 ? "早上" : string.Empty);
        if (Noon.IsMatch(what)) said.Add(h >= 10 ? "上午" : h <= 3 ? "下午" : string.Empty);
        if (Evening.IsMatch(what)) said.Add(h >= 4 ? night : string.Empty);
        if (said.Count == 0 && Meal.IsMatch(what)) said.Add(h == 11 ? "上午" : h <= 3 || h is >= 5 and <= 7 || h is 8 or 9 && BigMeal.IsMatch(what) ? night : string.Empty);
        if (said.Count == 0 && Show.IsMatch(what) && !NoShow.IsMatch(what)) said.Add(h <= 9 ? night : string.Empty);
        // "breakfast at 8 and dinner at 7" in one sentence: not told by one thing
        return said is [{ Length: > 0 } half] ? half : null;
    }

    /// <summary>A thing that is done by day: an office, a doctor, a class, a driving lesson.</summary>
    internal static bool IsByDay(string name) => ByDay.IsMatch(name);

    private static readonly Regex
        ByDay = new(@"柜台|窗口|办事处|学生处|教务处|财务处|助学金|前台|\b(?:office|embassy|counter|helpdesk|front\s+desk)\b|兽医|看牙|牙医|看医生|门诊|诊所|医院|体检|复诊|抽血|银行|邮局|签证|移民局|派出所|办公室|驾照|路考|面试|答辩|学车|练车|驾校|上课|听课|考试|早课|实验课|升旗|去(?:交|还|取|拿|领|办|买|寄)|\b(?:(?:hand|drop|turn)\s+(?:in|off)|vets?|dentist|doctor|clinic|hospital|check-?up|follow-?up|blood\s+test|bank|post\s+office|visa|immigration|driving\s+(?:test|lessons?|class|school)|interview|viva|lectures?|tutorials?|labs?|exams?|registration|briefing|breakfast|church|mass|sunday\s+school)\b|做礼拜|教堂|弥撒", Loose),
        AtNight = new(@"晚|夜|凌晨|跨年|\b(?:tonight|midnight|night|evening|countdown)\b", Loose),
        Flight = new(@"飞机|航班|机场|登机|起飞|\b(?:flights?|planes?|airport|boarding|take-?off)\b", Loose),
        Journey = new(@"火车|高铁|动车|大巴|班车|出发|日出|起床|闹钟|\b(?:trains?|bus|coach|ferry|leave|leaving|depart\w*|set\s+off|alarm|sunrise)\b", Loose);

    /// <summary>
    /// 12-27: the half of the day an hour has when neither the words nor the thing tell it. A talk at 4 is in the afternoon, a meeting at 10 in the morning. Seven, eight and nine can be both and are asked,
    /// and so are a flight, an early journey, and what belongs to the night.
    /// </summary>
    /// <param name="endWords">The end said with it: "9 to 5" begins in the morning.</param>
    public static string? Usual(string what, string? hourWords, string? endWords = null)
    {
        if (hourWords is not { Length: > 0 } || IntentFrame.SaysHalfOfDay(hourWords) || HourOf(hourWords) is not (>= 1 and <= 11 and var h) || Flight.IsMatch(what) || h is >= 4 and <= 6 && Journey.IsMatch(what)) return null;
        if (AtNight.IsMatch(what)) return h is 6 or 10 or 11 ? "晚上" : null;
        if (h is >= 7 and <= 9 && ByDay.IsMatch(what)) return "上午";
        if (h is >= 7 and <= 9) return endWords is { Length: > 0 } && !IntentFrame.SaysHalfOfDay(endWords) && HourOf(endWords) is >= 1 and <= 6 ? "上午" : null;
        return h >= 10 ? "上午" : h == 6 ? "晚上" : "下午";
    }

    /// <summary>A flight, a train, getting up: what may well begin at five in the morning.</summary>
    public static bool EarlyStart(string what) => Flight.IsMatch(what) || Journey.IsMatch(what) || Morning.IsMatch(what);

    /// <summary>The bare hour of the words, 0 when there is none.</summary>
    public static int Hour(string words) => HourOf(words);

    /// <summary>「明天早饭八点，晚饭七点」, "breakfast at 8 and dinner at 7 tomorrow": each hour with the half of the day its own part tells. With one hour in it the sentence stays as it is (<see cref="Of"/>).</summary>
    public static string Each(string message)
    {
        if (message.Length > 120 || message.Contains('\n') || BareHour.Matches(message).Count < 2) return message;
        return string.Concat(Regex.Split(message, @"([，,、；;。]|\s+(?:and|then)\s+|然后|接着)", Loose).Select(part =>
            BareHour.Matches(part) is [var hour] && !IntentFrame.SaysHalfOfDay(part) && Of(part, hour.Value) is { } half
                ? part[..hour.Index] + (hour.Value.Contains('点') ? half + hour.Value : hour.Value + (half is "上午" or "早上" ? "am" : "pm")) + part[(hour.Index + hour.Length)..] : part));
    }

    private static readonly Regex BareHour = new(@"(?<![\d:：.第])(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|钟|[0-5]?\d分?)?|(?<=\bat\s)\d{1,2}(?:[:.][0-5]\d)?(?!\s*(?:[ap]\.?m\b|\d|[:.]\d|%|o['’]?clock))(?![A-Za-z])", Loose);

    private static int HourOf(string words)
    {
        var m = Regex.Match(words, @"\d{1,2}|[一二两三四五六七八九十]{1,3}");
        return !m.Success ? 0 : int.TryParse(m.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : SpokenTimes.NumberIn(m.Value) ?? 0;
    }
}
