using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Built-in 1.5B, 12-24 (34 sentences nobody had written before): what a typed sentence says by counting or in words is written out before the turn reads it:
/// "两周后的周四", "in two weeks", "before the 30th", "at half past six". Only for the reading of one typed line: a text to be translated or kept, a mail and a
/// picture are never changed.
/// </summary>
public static partial class RelativeDates
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string EnNumber = "one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve";
    /// <summary>三号楼, 二号线, 一号作业: the number of something, not a day.</summary>
    private const string NoRoomBehind = "(?!室|楼|馆|门|线|厅|教|机|场|店|床|桌|考|食|院|车|柜|码|文|字|作|题|选|技|球|公|路|房|宿|大)";
    private const string EnDayName = "(?:mon|tues|wednes|thurs|fri|satur|sun)day";

    // not "开学两周后", "提交三天后": those are counted from something else; "第三周后", "每两周后" are no day
    private static readonly Regex CountedZh = new(
        @"(?<!开学|开课|放假|结束|开始|提交|毕业|[考交做写完了第每\d])(?:(?<over>再过)\s*)?(?<n>\d{1,2}|[一二两三四五六七八九十]{1,3})\s*(?:(?<u>天)|个?\s*(?<u>周|星期|礼拜)|个\s*(?<u>月))"
        + @"(?:\s*(?<after>(?:以|之)?后)(?![面台排])(?:\s*的?\s*(?:周|星期|礼拜)(?<w>[一二三四五六日天]))?)?", RegexOptions.CultureInvariant);

    private static readonly Regex DayInWordsZh = new(@"(?<![月第\d一二三四五六七八九十])(?:(?<m>十[一二]?|[一二三四五六七八九])月|(?<mo>\d{1,2}\s*月\s*))?(?<d>二十[一二三四五六七八九]?|三十一?|十[一二三四五六七八九]?|[一二三四五六七八九])(?:(?<u>号)" + NoRoomBehind + @"|(?<=月.{1,3})(?<u>日))", RegexOptions.CultureInvariant),
        NineToFive = new(@"[早朝](?<a>[七八九十]|\d{1,2})晚(?<b>[四五六七八九]|\d{1,2})", RegexOptions.CultureInvariant),
        HoursApartZh = new(@"(?:(?<=(?:周|星期|礼拜)[一二三四五六日天])|(?<![\d:：一二两三四五六七八九十]|上午|下午|晚上|早上|凌晨|中午|今晚|明晚|傍晚))(?<a>十一?|[七八九]|7|8|9|1[01])点(?<am>半|钟)?\s*(?:到|至|-|–|—|~|～)\s*(?<b>[一二两三四五六七八九]|[1-9])点(?<bm>半|钟)?(?!\d)", RegexOptions.CultureInvariant),
        HoursApartEn = new(@"(?<=(?:^|[,;(]|\b(?:from|days?|weekend|Saturday|Sunday|Monday|Tuesday|Wednesday|Thursday|Friday|tomorrow|today))\s*)(?<![\d:.])(?<a>[789]|1[01])(?<am>(?::[0-5]\d)?)\s*(?:to|till|until)\s*(?<b>[1-9])(?<bm>(?::[0-5]\d)?)(?=\s*(?:$|[,.;!?)]|\b(?:on|this|next|tomorrow|today|at|in|with|for|every|and|then|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b))(?!\s*(?:in|at)\s+(?:the\s+)?(?:evening|night|morning))", Loose),
        HalfThenHour = new(@"(?<front>(?<half>上午|早上|中午|下午|傍晚|晚上|今晚|明晚)(?!\s*(?:\d|[一二两三四五六七八九十]{1,3}\s*[点:：]))[^，,。；;：:！!？?\d点]{1,14}[，,]\s*(?:大概|大约|就|约|差不多|应该|可能|是|\s)*)(?<hour>(?<h>\d{1,2}|十[一二]?|[一二两三四五六七八九])点(?:半|钟|整|\d{1,2}分?|一刻|三刻)?)(?=\s*(?:吧|左右|前后|的?样子|多|开始|开场|开演|集合|见面?|出发|到)?\s*(?:$|[，,。；;！!？?]))", RegexOptions.CultureInvariant),
        HalfTheHour = new(@"(?<=\b(?:at|by|around|about|from|until|till|before|say)\s+)half\s+(?<h>1[0-2]|[1-9]|" + EnNumber + @")\b(?![:.]\d|\s*(?:hours?|days?|of|the|an?|way|price|term|minutes?|marks?|per))", Loose),
        HalfOnFirst = new(@"(?<![\d:.])(?<a>\d{1,2})(?<am>(?::[0-5]\d)?)\s*(?<half>[ap]\.?m\b\.?)\s*(?:to|till|until|-|–)\s*(?<b>\d{1,2})(?<bm>(?::[0-5]\d)?)(?!\s*(?:[ap]\.?m\b|:|%|st\b|nd\b|rd\b|th\b|(?:people|persons?|chapters?|pages?|questions?|hours?|minutes?|mins?|laps?|km|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*)\b)|\d|[./-]\d)", Loose);

    /// <summary>"周日一早七点" is seven in the morning; the 一 of it stayed in the name. Not 周一早, 统一早餐, nor 一早上, which is the whole of it.</summary>
    private static readonly Regex EarlyZh = new(@"(?:(?<![周期拜统同十])一大?早|大清早|大早上?|(?<!大)清早)(?![上餐饭点期教])", RegexOptions.CultureInvariant);

    /// <summary>"夜里11点" is 晚上, "半夜两点" is 凌晨 (own sentences, 12-24).</summary>
    private static readonly Regex NightZh = new(@"(?:夜里|深夜|夜晚|夜间|大晚上)\s*(?<late>(?=(?:[6-9]|1[0-2]|[六七八九]|十[一二]?)\s*(?:点|[:：]\d)))|(?:后半夜|大?半夜|夜里|深夜)\s*(?=(?:[1-5]|[一二两三四五])\s*(?:点|[:：]\d))", RegexOptions.CultureInvariant);

    /// <summary>"9pm to midnight", "9am to noon": the end was not read, and an hour was guessed.</summary>
    private static readonly Regex ToTwelve = new(@"(?<![\d:.])(?<a>\d{1,2})(?<am>(?::[0-5]\d)?)\s*(?<half>[ap]\.?m\b\.?)?\s*(?:to|till|until|-|–)\s*(?:(?<m>midnight)|noon|midday)\b", Loose);

    /// <summary>"tomorrow morning 8 to 11", "Saturday night from 9 to 12": the half of the day stands before the hours, and "What time?" was asked.</summary>
    private static readonly Regex HalfBefore = new(@"(?<=\b(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|this|\d{1,2}(?:st|nd|rd|th)?|january|february|march|april|may|june|july|august|september|october|november|december)\s+)"
        + @"(?<half>morning|afternoon|evening|night)\s*,?\s*(?:from\s+|between\s+)?(?<a>\d{1,2})(?<am>(?::[0-5]\d)?)\s*(?:to|till|until|and|-|–)\s*(?<b>\d{1,2})(?<bm>(?::[0-5]\d)?)(?!\s*(?:[ap]\.?m\b|st\b|nd\b|rd\b|th\b|:|%|(?:people|persons?|chapters?|pages?|questions?|hours?|minutes?|mins?|laps?|km)\b)|\d|[./-]\d)", Loose);

    /// <summary>"9 to 12 at night" was put down as nine in the morning.</summary>
    private static readonly Regex AtNight = new(@"(?<![\d:.])(?<a>\d{1,2})(?<am>(?::[0-5]\d)?)\s*(?:to|till|until|-|–)\s*(?<b>\d{1,2})(?<bm>(?::[0-5]\d)?)\s+at\s+night\b", Loose);

    private static readonly Regex CountedEn = new(
        @"\bin\s+(?:(?<n>\d{1,2}|a|" + EnNumber + @")\s+(?<u>day|week|month)s?|(?<u>a\s+fortnight))(?:['’]s?)?(?:\s+time)?\b(?:\s*,?\s*(?:on\s+)?(?<w>" + EnDayName + @")\b)?"
        + @"|\b(?<n>\d{1,2}|a|" + EnNumber + @")\s+(?<u>day|week|month)s?\s+from\s+(?:now(?!\s+on\b)|today|(?<from>" + EnDayName + @"))\b", Loose);

    // "before the 30th", "dentist on the 5th at 10", "Friday the 1st"; not "the 5th floor", "the 5th of January"
    private static readonly Regex DayOfMonthEn = new(
        @"(?<=\b(?:on|by|before|until|till|due|from|to|" + EnDayName + @")\s+)the\s+(?<d>\d{1,2})(?:st|nd|rd|th)\b"
        + @"(?=\s*(?:$|[,.;!?)]|\d|(?:at|by|for|from|to|till|until|with|around|and|because|so|please|morning|afternoon|evening|in\s+the\s+(?:morning|afternoon|evening))\b))(?!\s*,?\s*(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))", Loose);

    // "the 8th of january", "january the 8th", "2nd of feb": no reader of a day knew them, and the whole month was told (12-26)
    private const string MonthNameEn = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)";
    private static readonly Regex OfMonthEn = new(@"\b(?:the\s+)?(?<d>\d{1,2})(?:st|nd|rd|th)?\s+(?:day\s+)?of\s+(?:(?<m>" + MonthNameEn + @")\b\.?|(?<now>this|next)\s+month\b)", Loose),
        MonthTheEn = new(@"\b(?<m>" + MonthNameEn + @")\s+the\s+(?<d>\d{1,2})(?:st|nd|rd|th)?\b", Loose),
        // "what about the 8th", "am i free the 8th", "is the 27th ok"; "the 2nd" may be the second of a list
        TheDayEn = new(@"(?<=\b(?:about|is|are|was|free|busy|for|and|or|after|since|around|not|with|than|move\s+it|do)\s+)the\s+(?<d>\d{1,2})th\b(?=\s*(?:$|[,.;!?)]|(?:at|by|and|or|is|ok(?:ay)?|fine|free|good|instead|then|too|please|pls|works?|as\s+well|same|morning|afternoon|evening|night|in\s+the)\b))", Loose);

    /// <summary>"from the 3rd to the 5th": days in a row, as "3 to 5 January" is.</summary>
    private const string HourFigures = @"(?:[01]\d|2[0-3])[0-5][05]";
    private static readonly Regex LastOfMonth = new(@"(?:(?<next>下个?月)|这个?月|本月|(?<year>今年|这一?年)|(?<!\d)(?<m>1[0-2]|[1-9])月(?:份)?)的?最后一天"
        + @"|\b(?<en>(?:on\s+)?the\s+last\s+day)\s+of\s+(?:(?<next>next\s+month)|(?:the|this)\s+month|(?<year>(?:the|this)\s+year))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        FourFigures = new(@"(?<![\d:./-])(?<a>" + HourFigures + @")\s*(?:-|–|—|~|to\b|until\b|till\b|至|到)\s*(?<b>" + HourFigures + @")(?![\d:./年-])(?:\s*(?:hrs?|hours|h)\b)?"
            + @"|(?<=\b(?:at|from)\s+)(?<a>" + HourFigures + @")(?![\d:./年-])(?:\s*(?:hrs?|hours|h)\b)?|(?<![\d:./-])(?<a>" + HourFigures + @")\s*(?:hrs?|hours)\b|(?<=(?:周|星期|礼拜)[一二三四五六日天]\s*|\d[日号]\s*|[今明后]天\s*)(?<a>" + HourFigures + @")(?![\d:./年-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex EndOfMonth = new(@"(?:(?<next>下个?月)|这个?月|本月|(?<year>今年|(?<![0-9一二三四五六七八九十去明后前每])年)|(?<![0-9一二三四五六七八九十上每])月)[底末](?=\s*(?:之|以)?前)"
        + @"|\b(?<en>by|before)\s+(?:the\s+)?end\s+of\s+(?:(?<next>next\s+month)|(?:the|this)\s+month|(?<year>(?:the|this)\s+year))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DaysOfMonthEn = new(@"\b(?:from\s+)?the\s+(?<a>\d{1,2})(?:st|nd|rd|th)\s*(?:to|till|until|through|-|–)\s*(?:the\s+)?(?<b>\d{1,2})(?:st|nd|rd|th)\b(?!\s*(?:of\b|floors?\b|,?\s*(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)))", Loose);

    private static readonly Regex PastOrTo = new(
        @"\b(?:(?<half>half)\s+past|(?:a\s+)?(?<quarter>quarter)\s+(?<way>past|to|after)|(?<min>five|ten|twenty|\d{1,2})(?:\s+minutes)?\s+past|(?<=\b(?:at|by|around|about|until|till|to|before)\s+)(?<min>five|ten|twenty(?:[\s-]five)?)(?:\s+minutes)?\s+(?<way>to))\s+(?<h>\d{1,2}|" + EnNumber + @")\b(?![:.]\d)", Loose);

    private static readonly Regex HourInWords = new(
        @"(?<=\b(?:at|by|around|about|from|until|till|before)\s+)(?<h>" + EnNumber + @")\b(?=\s*(?:$|[,.;!?]|o['’]?clock|[ap]\.?m\b|in\s+the\s+(?:morning|afternoon|evening)|at\s+night|tonight|tomorrow|today|this\s|next\s|on\s|sharp|then\b|and\b|so\b|for\s+(?:an?\s|half\b|about\b|around\b|like\b|\d|" + EnNumber + @")|(?:to|till|until|-|–)\s*(?:\d|"
        + EnNumber + @")\b))|(?<=\bfrom\s+(?:\d{1,2}(?::\d{2})?|" + EnNumber + @")\s+(?:to|till|until)\s+)(?<h>" + EnNumber + @")\b|\b(?<h>" + EnNumber + @")(?=\s*(?:o['’]?clock|[ap]\.?m\b))", Loose);

    /// <summary>"at 10 on Saturday morning", "to 9 tomorrow morning" (12-24): the hour and its half of the day stand apart, and the name between them was lost.</summary>
    private static readonly Regex HourThenDay = new(
        // not the end of "gym 8 to 11 tomorrow morning"
        @"(?<!\b\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?\s+)\b(?:at|(?<to>to))\s+(?<h>\d{1,2})(?<m>[:.]\d{2})?\s+(?<d>(?:on\s+)?(?:(?:this|next|coming|the)\s+){0,2}(?:mon|tues|wednes|thurs|fri|satur|sun)day|on\s+(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?(?:\s+(?:of\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*)?|tomorrow|today)\s+(?:in\s+the\s+)?(?<p>morning|afternoon|evening|night)\b", Loose);

    /// <summary><see cref="SpelledOut(string?)"/>, and days counted from today and hours in words written as a date and as numbers.</summary>
    public static string SpelledOut(string? sentence, DateTime today)
    {
        var said = SpelledOut(sentence);
        if (said.Length is 0 or > 300 || said.Contains('\n')) return said;
        today = today.Date;
        said = OfMonthEn.Replace(said, m => int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture) is >= 1 and <= 31 and var nth
            ? $"{nth} {(m.Groups["now"].Success ? today.AddDays(1 - today.Day).AddMonths(m.Groups["now"].Value.Equals("next", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToString("MMMM", CultureInfo.InvariantCulture) : m.Groups["m"].Value)}" : m.Value);
        said = MonthTheEn.Replace(said, m => int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture) is >= 1 and <= 31 and var nth ? $"{nth} {m.Groups["m"].Value}" : m.Value);
        // "三十号", "十二月二十九号" (as speech is typed); not 三号楼, 二号线
        said = DayInWordsZh.Replace(said, m => (m.Groups["m"].Success ? SpokenTimes.NumberIn(m.Groups["m"].Value) + "月" : m.Groups["mo"].Value) + SpokenTimes.NumberIn(m.Groups["d"].Value) + m.Groups["u"].Value);
        said = AfterDay(said, today);
        // 「这个月最后一天」, "the last day of the month" (12-25)
        said = LastOfMonth.Replace(said, m =>
        {
            var month = int.TryParse(m.Groups["m"].Value, out var named) ? named : 0;
            if (month > 12) return m.Value;
            var first = m.Groups["year"].Success ? new DateTime(today.Year, 12, 1) : month > 0 ? new DateTime(month < today.Month ? today.Year + 1 : today.Year, month, 1) : new DateTime(today.Year, today.Month, 1).AddMonths(m.Groups["next"].Success ? 1 : 0);
            var last = first.AddMonths(1).AddDays(-1);
            return m.Groups["en"].Success ? $"on {En(last)}" : last.Year == today.Year ? $"{last.Month}月{last.Day}号" : $"{last.Year}年{last.Month}月{last.Day}号";
        });
        // "0900-1100", "at 1430", 「周三1430」 as a timetable writes them; "2026-2027" are years
        var zh = said.Any(SearchTerms.IsCjk);
        if (FourFigures.IsMatch(said) && (FindAll(said, today).Count > 0 || ImageEvents.DatesIn(said, today).Count > 0))
            said = FourFigures.Replace(said, m => m.Groups["b"].Success
                ? Minutes(m.Groups["b"].Value) - Minutes(m.Groups["a"].Value) >= 30 ? $"{Figures(m.Groups["a"].Value, zh)}-{(zh ? $"{m.Groups["b"].Value[..2]}:{m.Groups["b"].Value[2..]}" : Figures(m.Groups["b"].Value, zh))}" : m.Value : Figures(m.Groups["a"].Value, zh));
        static int Minutes(string f) => int.Parse(f[..2], CultureInfo.InvariantCulture) * 60 + int.Parse(f[2..], CultureInfo.InvariantCulture);
        // four figures are always the 24-hour clock, so the half of the day is written with them
        static string Figures(string f, bool zh) => (int.Parse(f[..2], CultureInfo.InvariantCulture), f[2..]) switch
        {
            (0, var m) => "00:" + m,
            (< 12 and var h, var m) => zh ? $"上午{h}:{m}" : $"{h}:{m}am",
            (12, var m) => zh ? $"中午12:{m}" : $"12:{m}pm",
            (var h, var m) => $"{h}:{m}"
        };
        said = NineToFive.Replace(said, m => $"上午{m.Groups["a"].Value}点到下午{m.Groups["b"].Value}点");
        said = HoursApartZh.Replace(said, m => SpokenTimes.NumberIn(m.Groups["a"].Value) is >= 7 and <= 11 and var a && SpokenTimes.NumberIn(m.Groups["b"].Value) is >= 1 and var b && b < a ? $"上午{m.Groups["a"].Value}点{m.Groups["am"].Value}到下午{m.Groups["b"].Value}点{m.Groups["bm"].Value}" : m.Value);
        said = HoursApartEn.Replace(said, m => int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture) is >= 7 and <= 11 and var a && int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture) is >= 1 and var b && b < a ? $"{a}{m.Groups["am"].Value}am to {b}{m.Groups["bm"].Value}pm" : m.Value);
        // 「后天下午去理发，三点吧」: the half of the day stands in the clause before
        said = HalfThenHour.Replace(said, m => SpokenTimes.NumberIn(m.Groups["h"].Value) is { } hour && m.Groups["half"].Value switch
            { "下午" => hour is >= 1 and <= 6, "晚上" or "今晚" or "明晚" => hour is >= 6 and <= 11, "傍晚" => hour is >= 5 and <= 7, "中午" => hour is 11 or 12 or 1, _ => hour is >= 5 and <= 11 }
            ? m.Groups["front"].Value + (m.Groups["half"].Value.EndsWith('晚') && m.Groups["half"].Value != "傍晚" ? "晚上" : m.Groups["half"].Value) + m.Groups["hour"].Value : m.Value);
        said = HalfTheHour.Replace(said, m => Count(m.Groups["h"].Value) is >= 1 and <= 12 and var h ? $"{h}:30" : m.Value);
        // "10am to 12": the second hour is the next one of that name
        said = HalfOnFirst.Replace(said, m =>
        {
            var (a, b, morning) = (int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture), m.Groups["half"].Value[0] is 'a' or 'A');
            if (a is < 1 or > 12 || b is < 1 or > 12 || a == b) return m.Value;
            var passes = b == 12 || b < a && a != 12;
            return $"{a}{m.Groups["am"].Value}{m.Groups["half"].Value} to {b}{m.Groups["bm"].Value}{(morning != passes ? "am" : "pm")}";
        });
        // 「月底前买好回家的票」, "by the end of the month": the last day of it
        said = EndOfMonth.Replace(said, m =>
        {
            var last = m.Groups["year"].Success ? new DateTime(today.Year, 12, 31) : new DateTime(today.Year, today.Month, 1).AddMonths(m.Groups["next"].Success ? 2 : 1).AddDays(-1);
            return m.Groups["en"].Success ? $"{m.Groups["en"].Value} {En(last)}" : $"{last.Month}月{last.Day}号";
        });
        said = Holidays.Dated(Worded(said, today), today);
        said = EarlyZh.Replace(said, "早上");
        said = NightZh.Replace(said, m => m.Groups["late"].Success ? "晚上" : "凌晨");
        said = ToTwelve.Replace(said, m =>
        {
            var night = m.Groups["m"].Success;
            var half = m.Groups["half"].Success ? m.Groups["half"].Value : int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture) is var a && (night ? a is >= 1 and <= 11 : a is >= 5 and <= 11) ? night ? "pm" : "am" : string.Empty;
            return $"{m.Groups["a"].Value}{m.Groups["am"].Value}{half} to {(night ? "12am" : "12pm")}";
        });
        said = AtNight.Replace(said, m => int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture) is var a && int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture) is var b
            && a is >= 6 and <= 11 && b is >= 1 and <= 12 && a != b ? $"{a}{m.Groups["am"].Value}pm to {b}{m.Groups["bm"].Value}{(b == 12 || b < a ? "am" : "pm")}" : m.Value);
        said = HalfBefore.Replace(said, m =>
        {
            var (a, b) = (int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture));
            var half = m.Groups["half"].Value.ToLowerInvariant();
            // "night 1 to 3" may be either side of midnight, "afternoon 11 to 12" is none
            if (a is < 1 or > 12 || b is < 1 or > 12 || a == b || half is "night" or "evening" && a is < 5 or 12 || half == "afternoon" && a is > 7 and < 12 || half == "morning" && a == 12) return m.Value;
            var passes = b == 12 || b < a && a != 12;   // the second hour lies past the next twelve
            var (from, to) = half == "morning" ? ("am", passes ? "pm" : "am") : ("pm", passes ? "am" : "pm");
            return $"{a}{m.Groups["am"].Value}{from} to {b}{m.Groups["bm"].Value}{to}";
        });
        said = CountedZh.Replace(said, m =>
        {
            // "两天" alone is how long, "再过三天" and "三天后" are when; "再过两天" is about then
            if (!m.Groups["after"].Success && (!m.Groups["over"].Success || m.Groups["n"].Value is "两" or "二" or "2" && m.Groups["u"].Value == "天") || SpokenTimes.NumberIn(m.Groups["n"].Value) is not (> 0 and <= 60 and var n)) return m.Value;
            var day = Counted(today, n, m.Groups["u"].Value switch { "天" => 'd', "月" => 'm', _ => 'w' }, m.Groups["w"].Success ? ZhWeekday(m.Groups["w"].Value[0]) : null);
            return $"{(FarOff(day) ? day.Year + "年" : string.Empty)}{day.Month}月{day.Day}号";
        });
        said = CountedEn.Replace(said, m =>
        {
            var unit = char.ToLowerInvariant(m.Groups["u"].Value[0]);
            var n = m.Groups["n"].Success ? Count(m.Groups["n"].Value) : 2;
            if (n is < 1 or > 60 || unit == 'd' && n == 1) return m.Value;   // "read two chapters in a day" is how fast
            if (m.Groups["from"].Success) return "on " + En(Counted(Weekday(EnWeekday(m.Groups["from"].Value), string.Empty, today), n, unit, null));
            var on = Counted(today, n, unit == 'a' ? 'w' : unit, m.Groups["w"].Success ? EnWeekday(m.Groups["w"].Value) : null);
            return "on " + En(on) + (FarOff(on) ? " " + on.Year.ToString(CultureInfo.InvariantCulture) : string.Empty);
        });
        said = InSequence(said);
        said = DaysOfMonthEn.Replace(said, m =>
        {
            var (a, b) = (int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture));
            var month = new DateTime(today.Year, today.Month, 1);
            if (a < today.Day) month = month.AddMonths(1);
            if (a < 1 || a >= b || b > DateTime.DaysInMonth(month.Year, month.Month)) return m.Value;
            // F5: "move the quiz from the 29th to the 31st" is the old day and the new one, not three days in a row
            return MovesOne.IsMatch(said[..m.Index]) ? $"{En(month.AddDays(a - 1))} to {En(month.AddDays(b - 1))}" : $"{a} to {b} {month.ToString("MMMM", CultureInfo.InvariantCulture)}";
        });
        said = TheDayEn.Replace(said, m =>
        {
            var d = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            var month = new DateTime(today.Year, today.Month, 1);
            if (d < today.Day) month = month.AddMonths(1);
            return d >= 4 && d <= DateTime.DaysInMonth(month.Year, month.Month) ? En(month.AddDays(d - 1)) : m.Value;
        });
        said = DayOfMonthEn.Replace(said, m =>
        {
            var d = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            var month = new DateTime(today.Year, today.Month, 1);
            if (d < today.Day) month = month.AddMonths(1);
            return d >= 1 && d <= DateTime.DaysInMonth(month.Year, month.Month) ? En(month.AddDays(d - 1)) : m.Value;
        });
        said = PastOrTo.Replace(said, m =>
        {
            var (h, before) = (Count(m.Groups["h"].Value), m.Groups["way"].Value.Equals("to", StringComparison.OrdinalIgnoreCase));
            var minutes = m.Groups["half"].Success ? 30 : m.Groups["quarter"].Success ? before ? 45 : 15
                : m.Groups["min"].Value.StartsWith("twenty", StringComparison.OrdinalIgnoreCase) && m.Groups["min"].Value.Length > 6 ? before ? 35 : 25 : before ? 60 - Count(m.Groups["min"].Value) : Count(m.Groups["min"].Value);
            if (h is < 1 or > 23 || minutes > 59) return m.Value;
            return $"{(before ? h == 1 ? 12 : h - 1 : h)}:{minutes:00}";
        });
        said = HourInWords.Replace(said, m => Count(m.Groups["h"].Value).ToString(CultureInfo.InvariantCulture));
        said = WithLength(said);
        return HourThenDay.Replace(said, m =>
        {
            var (h, half, day) = (int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture), m.Groups["p"].Value.ToLowerInvariant(), m.Groups["d"].Value);
            if (h is < 1 or > 12 || half == "morning" && h == 12 || half == "night" && h is < 5 or 12) return m.Value;
            var at = $"at {h}{m.Groups["m"].Value}{(half == "morning" ? "am" : "pm")}";
            return m.Groups["to"].Success ? $"to {(day.StartsWith("on ", StringComparison.OrdinalIgnoreCase) ? day[3..] : day)} {at}" : $"{day} {at}";
        });

        static string En(DateTime day) => day.ToString("d MMMM", CultureInfo.InvariantCulture);
        // "in 6 months" said in December: "25 June" alone was asked back as a day that has passed (12-25)
        bool FarOff(DateTime day) => day.Year != today.Year && (day - today).TotalDays > 60;
    }

    private static readonly Regex MovesOne = new(@"\b(?:move|change|reschedule|push|shift|swap|switch|postpone|delay|bring)\b[^.?!;]*$|\b(?:is|are|was|been|be)\s+(?:moved|shifted|postponed|changed|rescheduled)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>So many days, weeks or months on; with a weekday, that one of the week it comes to.</summary>
    private static DateTime Counted(DateTime from, int n, char unit, int? weekday)
    {
        var day = unit switch { 'd' => from.AddDays(n), 'm' => from.AddMonths(n), _ => from.AddDays(7 * n) };
        return weekday is { } w ? day.AddDays(w - (((int)day.DayOfWeek + 6) % 7 + 1)) : day;
    }

    /// <summary>The next day of that name, today counted: "Tuesday" said on a Thursday.</summary>
    internal static DateTime Coming(string weekday, DateTime today) => Weekday(EnWeekday(weekday), string.Empty, today);

    internal static int Count(string word) => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n
        : word.ToLowerInvariant() switch
        {
            "a" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10, "eleven" => 11, "twelve" => 12, "twenty" => 20, _ => 0,
        };
}
