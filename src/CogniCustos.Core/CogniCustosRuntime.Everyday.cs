using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Everyday sentences whose whole meaning stands in their own words (12-28): "study from now till 8", "keep sunday morning free for laundry", "the first two days of january", 「2号不下雨就去野餐」,
/// "swap the dentist for a phone call at the same time". Both models heard one or the other of these wrongly in sixty new talks. The program writes them out itself, or puts right what was read.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string EvHour = @"(?:half\s+(?:past\s+)?(?:\d{1,2}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)|\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon|midnight)",
        EvHourZh = @"(?:(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}[:：]\d{2}|(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|(?:\d{1,2}|[二三四五]?十[一二三四五六七八九]?|零[一二三四五六七八九])分?)?))",
        EvLead = @"^\W*(?:(?:ok(?:ay)?|so|right|well|and|then|also|please|pls|hey|actually|can\s+(?:yo)?u|could\s+(?:yo)?u|lets|let['’]?s)[,\s]+)*";

    private static readonly Regex
        EvFromNow = new(@"\bfrom\s+now\s+(?:on\s+)?(?:until|till?|'til|to)\s+(?<h>" + EvHour + @")\b", Loose),
        EvFromNowZh = new("从现在(?:起|开始)?(?:一直)?(?<x>[^，,。到]{0,8}?)到(?<h>" + EvHourZh + ")(?:为止)?", Loose),
        EvDoes = new(EvLead + @"(?:(?:i\s*['’]?\s*a?m\s+(?:gonna|going\s+to)|im\s+(?:gonna|going\s+to)|i\s*['’]?ll|i\s+will|gonna|let\s+me|i\s+(?:wanna|gotta|want\s+to|need\s+to|have\s+to)|time\s+to|put|add|book)\s+)?(?<x>[a-z][a-z '-]{2,30}?)\s*$", Loose),
        EvDoesZh = new("^(?:我|咱们?|我们)?(?:要|想|得|准备|打算|会|都|就|先|在)*(?<x>[^，,。！!？?的]{1,10}?)(?:吧|了|哈|啊)*[。！!]?$", Loose),
        EvRunTo = new(EvLead + @"(?:(?:no|nah|hm+)[,\s]+)*(?:make|call)\s+(?:it|that)\s+(?<h>" + EvHour + @")\W*$|" + EvLead + @"(?:till?|until)\s+(?<h>" + EvHour + @")(?:\s+(?:actually|then|instead))?\W*$", Loose),
        EvRunToZh = new("^(?:那|还是|就|不|嗯)*(?:改到|改成|延到|学到|到)(?<h>" + EvHourZh + ")(?:吧|好了|算了)?[。！!]?$", Loose),
        EvKeep = new(EvLead + @"(?:keep|leave|save|reserve|set\s+aside|put\s+aside|hold|block(?:\s+(?:out|off))?)\s+(?:the\s+|my\s+)?(?:(?<d>" + SeDayEn + @"|tomorrow|tmr|tmrw|today)(?:['’]?s)?\s+(?<p>morning|afternoon|evening|night)|(?<p>morning|afternoon|evening|night)\s+(?:of\s+|on\s+)?(?<d>" + SeDayEn + @")|(?<p>morning|afternoon|evening))\s+(?:free\s+|open\s+|clear\s+)?for\s+(?<x>[^,.?!\d]{2,40}?)\W*$", Loose),
        EvAndPart = new(@"^\W*(?:and|then|also)\s+(?:(?:keep|leave)\s+)?(?:the\s+)?(?<p>morning|afternoon|evening|night)\s+(?:is\s+)?for\s+(?<x>[^,.?!\d]{2,40}?)\W*$", Loose),
        EvKeepZh = new("^(?:(?:那|再|帮我|把|还有|然后|另外)[，,\\s]*)*(?<d>" + SeDayZh + ")?的?(?<p>上午|早上|下午|晚上)(?:的?时间)?(?:都|先|就|也)*(?:留给|留着|留出来|空出来|空着|腾出来|用来|拿来)(?:给我)?(?<x>[^，,。？?\\d]{2,16}?)(?:吧|哈|了|好了)?[。！!]?$", Loose),
        EvFirstDays = new(@"(?:\b(?:on|in|for|during)\s+)?\b(?:the\s+)?(?<w>first|last)\s+(?:(?<n>two|three|four|five|couple(?:\s+of)?|\d)\s+)?(?<u>days?|week)\s+(?:of|in)\s+(?<m>" + SeMonth + @"|the\s+(?:new\s+)?year)", Loose),
        EvFirstDaysZh = new("(?<m>\\d{1,2}|[一二三四五六七八九十]{1,3})月份?的?(?<w>头|前|最后)(?<n>[两二三四五六七]|\\d)天|元旦(?:那|这)(?<n>两|二|三)天", Loose),
        EvNthDay = new(@"\bon\s+the\s+(?<o>first|second|third|last)\s+(?:one|day|of\s+(?:them|those))\b", Loose),
        EvNever = new("^(?:算了|唉|哎|呃)[，,\\s]*(?=(?:还是|就)?(?:(?:明|后|今|大后)[天晚早]|(?:下|这|本)?(?:周|星期|礼拜)[一二三四五六日天])(?:早上|上午|中午|下午|晚上|晚|早)?(?:[\\d一二两三四五六七八九十]{1,3}点(?:半|一刻|三刻)?)?(?:吧|好了|再去|再说)?[。！!]?$)", Loose),
        EvIfFine = new(EvLead + @"(?:(?:maybe|we|i|might|could|do|go|have|having|add|an?|the)\s+)*(?<x>[a-z][a-z '-]{2,30}?)\s+(?:on\s+|is\s+on\s+)?(?:the\s+)?(?:" + SeDayEn + @"|\d{1,2}(?:st|nd|rd|th)|tomorrow|tmr)\s*,?\s+(?:if|unless|as\s+long\s+as)\s+(?:it|the\s+(?:weather|sun|rain))\b[^,?]{2,40}$", Loose),
        EvIfFineZh = new("^(?:" + SeDayZh + ")(?:的?(?:早上|上午|下午|晚上))?(?:要是|如果|假如|只要)?(?:不下雨|没下雨|没雨|天气好|不刮风|天晴|出太阳|不热|不冷)(?:的话)?[，,\\s]*(?:我们|咱们?|我)?(?:就|再)?(?:去)?(?<x>[^，,。？?]{2,10}?)(?:吧|哈)?[。！!]?$", Loose),
        EvReplaces = new(@"\b(?:swap|change|switch|replace|trade)\s+(?:the\s+|my\s+)?(?<x>[a-z][a-z '-]{1,30}?)\s+(?:for|with|to|into)\s+(?:an?\s+|the\s+)?(?<y>[a-z][a-z '-]{2,30}?)\s*,?\s+(?:at\s+(?:the\s+)?|but\s+(?:the\s+)?|keep(?:ing)?\s+(?:the\s+)?|the\s+)?same\s+(?:time|slot|hours?)\W*$", Loose),
        EvReplacesZh = new("^(?:把|将)?(?<x>[^，,。换改]{1,12}?)(?:换成|改成|变成)(?<y>[^，,。\\d]{2,12}?)[，,\\s]*(?:时间|钟点|几点)(?:都|还|也)?(?:不变|照旧|一样|不动|不用动)(?:吧|哈)?[。！!]?$|^把(?<x>[^，,。换改]{1,12}?)改名为(?<y>[^，,。\\d]{2,12}?)[。！!]?$", Loose),
        EvHalfOf = new(@"\b(?:make|there|attend|catch|come|go|stay|join)\b[^.?!]{0,24}\b(?<w>second|last|latter|first)\s+half\b|(?:只|才|就)(?:能|会|要)?(?:去|参加|赶上|听|上|来|到)[^，,。]{0,4}(?<w>后|下|前|上)半(?:场|段|节|部分|小节)?", Loose),
        EvAnother = new(@"复查|复诊|回访|二诊|\bfollow[- ]?up\b|\bcheck[- ]?up\b|\bre[- ]?check\b|\bsecond\s+visit\b", Loose),
        EvKeptIt = new(@"^\W*(?:(?:hm+|no|nah|ok(?:ay)?|actually|wait|oh|well|nvm)[,\s]+)*(?:actually\s+)?(?:just\s+)?(?:keep|leave)\s+(?:it|that|them)\b(?!.*\b(?:but|notes?|write|add|move|change|remind|till?|until|named?|call(?:ed)?)\b)[^?\d]{0,40}$|^(?:算了|那|还是|嗯|哦|不)*[，,\s]*(?:留着|先留着|别删|不删|先别删)(?:了|吧|它)?(?!.*(?:但|备注|记|写|改|提醒|挪|换))[^？?\d]{0,12}$", Loose),
        EvOnlyDayWords = new(@"^(?:(?:every|each|next|this|coming|week|weeks|weekend|month|morning|mornings|evening|evenings|night|nights|afternoon|day|days|daily|all|the|weekday|weekdays|for|at|on|in)\s*)+$", Loose),
        EvDayTail = new(@"\s+(?:(?:every|each)\s+(?:single\s+)?(?:day|morning|evening|night|afternoon|weekday)(?:\s+(?:next|this)\s+week)?|(?:next|this)\s+week|daily)$", Loose),
        EvBeforeEvery = new(EvLead + @"(?:(?:i\s*['’]?\s*a?m\s+(?:gonna|going\s+to)|im\s+(?:gonna|going\s+to)|i\s*['’]?ll|i\s+(?:wanna|gotta|want\s+to|need\s+to|have\s+to)|put|add|book|set\s+up|schedule|block)\s+)?(?<x>[a-z][a-z '-]{1,30}?)\s+(?:every|each|daily|from|on|next|at|for|mon|tue|wed|thu|fri|sat|sun)", Loose),
        EvHourInName = new(@"\s+at\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)$", Loose);

    private static readonly Regex EvDayOfMonth = new(@"\bthe\s+(?<o>first|second|third|fourth|fifth|sixth|seventh|last)\s+day\s+(?:of|in)\s+(?<m>" + SeMonth + ")", Loose);

    /// <summary>"the second day of january": the 2nd.</summary>
    private static string EvDated(string s, DateTime today) => EvDayOfMonth.Replace(s, m =>
    {
        var month = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames, x => x.Length > 0 && m.Groups["m"].Value.StartsWith(x, StringComparison.OrdinalIgnoreCase)) + 1;
        var n = Array.IndexOf(["first", "second", "third", "fourth", "fifth", "sixth", "seventh"], m.Groups["o"].Value.ToLowerInvariant()) + 1;
        if (month < 1) return m.Value;
        return FtDate(new DateTime(month < today.Month ? today.Year + 1 : today.Year, month, n > 0 ? n : DateTime.DaysInMonth(today.Year, month)), false);
    });

    /// <summary>The part of the day that was kept for something, and its day: "and the afternoon for groceries".</summary>
    private (DateTime Day, int Turn)? _evPart;

    /// <summary>What was begun "from now till 8": "make it half 8" is its end.</summary>
    private (string Name, int Turn)? _evRun;

    /// <summary>The days a question asked of: "on the second one".</summary>
    private (List<DateTime> Days, int Turn)? _evDays;

    /// <summary>「周五不跑」 of 「跑步」: that one is not wanted.</summary>
    private static bool EvNotDone(string said, string name) => Regex.Matches(said, "不(?<v>[\u4e00-\u9fff])(?=了|啦|吧|哈|$|[，,。！!\\s])").Any(m => name.Contains(m.Groups["v"].Value, StringComparison.Ordinal));

    private static readonly Regex EvLongWord = new(@"(?:\s+for|,)\s+(?<n>one|two|three|four|five|six|seven|eight|nine|ten|fifteen|twenty|twenty[- ]five|thirty|forty|forty[- ]five|fifty)\s+(?<u>minutes?|mins?|hours?|hrs?)(?:\s+long)?\b", Loose),
        EvAtTwice = new(@"\bat\s+(?<h>\d{1,2})(?=\s+(?:at|in)\s+(?:the\s+)?[a-z])", Loose);

    /// <summary>"Add call the landlord on Monday at 5 for ten minutes": the older ways take "for ten minutes" for a part of the name.</summary>
    private static string EvPlainly(string s) => EvAtTwice.Replace(EvLongWord.Replace(s, m => NtRangeIn.IsMatch(s) ? string.Empty : " for " + (MinutesSaid(m.Value) is { } by ? (int)by.TotalMinutes : 60).ToString(CultureInfo.InvariantCulture) + " minutes"), "at ${h}:00");

    private static readonly Regex EvFewZh = new("(?<![一二两三四五六七八九十百第点\\d])(?<n>[一二两三四五六七八九十])(?=分钟)", Loose),
        EvOnlyFrom = new(@"\b(?:only|just)\s+(?:from|after|starting(?:\s+(?:at|from))?)\s+(?<h>" + EvHour + @")\b|(?<me>\bi\s+can\s+only\s+(?:do|make|come|get|be|join|attend|go)\b)[^.?!]{0,40}?\bfrom\s+(?<h>" + EvHour + @")\b|\bnot\s+(?:before|until|till)\s+(?<h>" + EvHour + @")\b|(?:只|就)?从(?<h>" + EvHourZh + ")(?:才)?(?:开始|起)|(?<h>" + EvHourZh + ")才能(?:开始|去|来|到)", Loose),
        EvKeptPart = new("^(?:(?:那|再|帮我|把|还有|然后|另外)[，,\\s]*)*(?<d>" + SeDayZh + ")?的?(?<p>上午|早上|下午|晚上)(?:的?时间)?(?:都|先|就|给我|帮我|也)*(?:留着|空着|空出来|留出来|腾出来|留空)(?:给我|给我自己|给自己)?(?:吧|哈)?(?:[，,\\s]*(?:什么)?(?:都)?(?:别|不要)(?:给我)?(?:排|安排|加|放|约)[^，,。]{0,5})?[。！!]?$", Loose);

    /// <summary>「十分钟」 as 「10分钟」: the lengths are looked for in digits, and twenty and more are written so already.</summary>
    private static string EvDigits(string s) => EvFewZh.Replace(s, m => (SpokenTimes.NumberIn(m.Groups["n"].Value) ?? 0) is > 0 and var n ? n.ToString(CultureInfo.InvariantCulture) : m.Value);

    /// <summary>"half 8" is half past eight.</summary>
    private static TimeOnly? EvHourOf(string h, bool zh, TimeOnly now, bool later = true) => FbHourIn(zh ? h : "at " + Regex.Replace(h.Trim(), @"^half\s+(?:past\s+)?(?<n>\w+)$", m => ((Array.IndexOf(ChNumber.Split('|'), m.Groups["n"].Value.ToLowerInvariant()) is >= 0 and var w ? w + 1 : int.TryParse(m.Groups["n"].Value, out var n) ? n : 8) + ":30"), Loose), now, later ? now : null);

    private static readonly Regex EvAsksEn = new(EvLead + @"(?:am|is|are|do|does|did|can|could|will|would|what|what's|whats|when|which|how|have|has|who|where|why)\b", Loose),
        EvDayNot = new("^(?:那|嗯|哦|，|,|\\s)*(?<d>" + SeDayZh + ")(?:我|就|先|那天)?不(?<v>[\\u4e00-\\u9fff])(?:了|啦|吧|哈)?[。！!]?$", Loose),
        EvSoLong = new(@"\b(?:\d{1,3}(?:\.\d)?|an?|one|two|three|four|half\s+an)\s*(?:hours?|hrs?|minutes?|mins?)\s+(?:of|worth\s+of)\s+(?=[a-z])|(?:\d{1,3}|[一两二三四五六]|半)个?半?(?:小时|钟头|分钟)的(?=[\u4e00-\u9fff])", Loose),
        EvBareHour = new(@"^\W*(?:(?:maybe|make\s+it|at|around|about|say|ok(?:ay)?|then|那|就|嗯|大概|定)[,\s]*)*(?<h>(?:[6-9]|1[01])(?:[:.]\d{2})?(?=\W*$|ish\W*$|\s+then\W*$)|(?:[六七八九十]|十一|[6-9]|1[01])点(?:半|一刻|三刻)?(?=(?:吧|左右|就行|好了|整)*\W*$))", Loose),
        EvThatDay = new(@"^\W*(?:那|好|行|嗯)*[，,\s]*那(?:一)?(?:天|个?(?=下午|上午|早上|晚上))|\bthat\s+day\b", Loose), EvListsDays = new("没有安排的是：|with nothing on: |^Days with nothing on: ", Loose);

    private static (TimeOnly From, TimeOnly Till) EvPart(string part) => part.ToLowerInvariant() switch { "morning" or "上午" or "早上" => (new(8, 0), new(12, 0)), "afternoon" or "下午" => (new(13, 0), new(18, 0)), _ => (new(18, 0), new(22, 0)) };

    /// <summary>The sentence written out by the program, or with the one thing in it that nobody else reads put into plain words; null when there is nothing to do.</summary>
    private string? EvHead(string s, bool zh)
    {
        if (s.Length > 160 || s.Contains('\n')) return null;
        var (clock, today) = (FrameClock(), FrameClock().Date);
        var now = TimeOnly.FromDateTime(clock);
        if ((zh ? EvFromNowZh : EvFromNow).Match(s) is { Success: true } run && EvHourOf(run.Groups["h"].Value, zh, now) is { } till && till > now.AddMinutes(9) && till > now)
        {
            var from = new TimeOnly(clock.Hour, clock.Minute / 5 * 5);
            var (front, back) = (s[..run.Index].Trim(), s[(run.Index + run.Length)..].Trim());
            if (!AsksByForm(s) && !(!zh && EvAsksEn.IsMatch(s)))
            {
                var name = string.Empty;
                if (zh && EvDoesZh.Match(front.Length > 0 && Regex.IsMatch(front, "^(?:我|咱们?|我们|那我?|今天我?|好)$") || front.Length == 0 ? run.Groups["x"].Value.Length > 0 && back.Length < 2 ? run.Groups["x"].Value : run.Groups["x"].Value + back : string.Empty) is { Success: true } does)
                    name = does.Groups["x"].Value switch { "学" => "学习", "看" => "看书", "写" => "写作业", "睡" => "睡觉", "练" => "练习", "忙" or "有事" or "在" => string.Empty, var x => x };
                else if (!zh && back.Trim('.', '!', ' ').Length < 7 && EvDoes.Match(front) is { Success: true } doing && !Regex.IsMatch(doing.Groups["x"].Value, @"^(?:block|busy|out|away|free|keep|move|make|change|push|shift|extend)\b|\b(?:is|was|are)\b", Loose)) name = doing.Groups["x"].Value.Trim();
                if (name.Length > 1)
                {
                    _evRun = (name, _turnNo + 1);
                    FwHour(from, till);
                    return _ownHead = zh ? $"加{name}，{FtDate(today, true)}{from:HH\\:mm}到{till:HH\\:mm}" : $"Add {name} on {FtDate(today, false)} from {from:HH\\:mm} to {till:HH\\:mm}";
                }
            }

            FwHour(from, till);
            return zh ? $"{front}今天{from:HH\\:mm}到{till:HH\\:mm}{run.Groups["x"].Value}{back}" : $"{front} today from {from:HH\\:mm} to {till:HH\\:mm} {back}".Trim();
        }

        if (_evRun is { } began && _turnNo - began.Turn <= 1 && (zh ? EvRunToZh : EvRunTo).Match(s) is { Success: true } ends && EvHourOf(ends.Groups["h"].Value, zh, now) is { } end)
        {
            FwHour(end);
            return _ownHead = zh ? $"把{began.Name}的结束时间改到{end:HH\\:mm}" : $"Make {began.Name} end at {end:HH\\:mm}";
        }

        // "keep sunday morning free for laundry", and then "and the afternoon for groceries"
        // "keep tuesday evening free, maybe a movie", 「周二晚上先空着，可能去看电影」 (EverydayMore.cs)
        var kept = zh ? EvKeepZh.Match(s) is { Success: true } keepZh ? keepZh : EvFreeZh.Match(s) : EvKeep.Match(s) is { Success: true } keep ? keep : EvAndPart.Match(s) is { Success: true } andPart ? andPart : EvFreeEn.Match(s);
        var keptFor = kept.Groups["m"].Success ? Regex.Replace(kept.Groups["x"].Value.Trim(), "^去(?=[看吃买玩打逛游唱喝爬跑骑])", string.Empty) + (zh ? "（待定）" : " (maybe)") : kept.Groups["x"].Value.Trim().Length > 0 ? kept.Groups["x"].Value.Trim() : zh ? "留空" : "keep free";
        if (kept.Success && !AsksByForm(s) && !Regex.IsMatch(kept.Groups["x"].Value, @"^(?:me|myself|now|later|that|it|us)\b|^(?:别|不|我|给|自己|没|了|啦|咯|的|吧|呢|吗|啊|哈|也|就)", Loose))
        {
            DateTime? on = kept.Groups["d"].Success ? AkDaysOf(OneSpelling.Of(kept.Groups["d"].Value)) is [var typed] ? typed.Date == today && WeekdaysIn(kept.Groups["d"].Value).Count > 0 ? typed.Date.AddDays(7) : typed.Date : null
                : _evPart is { } lately && _turnNo - lately.Turn <= 2 ? lately.Day : _talkSoFar is [.., { Answer: { Length: > 0 } told } last] && _turnNo - last.Turn <= 1 && AkDaysOf(told).Select(d => d.Date).Distinct().ToList() is [var one] ? one : null;
            var (a, b) = EvPart(kept.Groups["p"].Value);
            if (on == today && now > a) a = new TimeOnly(clock.Hour, clock.Minute / 15 * 15).AddMinutes(15);
            if (on is { } day && day >= today && a < b)
            {
                _evPart = (day, _turnNo + 1);
                FwHour(a, b);
                return _ownHead = zh ? $"加{keptFor}，{FtDate(day, true)}{a:HH\\:mm}到{b:HH\\:mm}" : $"Add {keptFor} on {FtDate(day, false)} from {a:HH\\:mm} to {b:HH\\:mm}";
            }
        }

        // 「九点吧」, behind 「陶艺课前一天晚上提醒我买围裙」: nine in the evening
        if (EvBareHour.Match(s) is { Success: true } bare6 && _talkSoFar is [.., { } asked6] && _turnNo - asked6.Turn <= 1 && !HourSaid.IsMatch(asked6.Said) && BareHourIn(asked6.Said) is null && Regex.IsMatch(asked6.Said, @"晚上|[今明当那]晚|夜里|\b(?:evening|night|tonight)\b", Loose) && Planned(Gate.Pending()) is [.., { Kind: "task" }])
            return zh ? s[..bare6.Groups["h"].Index] + "晚上" + s[bare6.Groups["h"].Index..] : s[..(bare6.Groups["h"].Index + bare6.Groups["h"].Length)] + " pm" + s[(bare6.Groups["h"].Index + bare6.Groups["h"].Length)..];
        // 「明天上午空出来给我」, 「周六晚上留着别排东西」: that part of the day, as time that is kept
        if (zh && EvKeptPart.Match(s) is { Success: true } mine && (mine.Groups["d"].Success ? SeDayOf(mine.Groups["d"].Value, today, null) : _talkSoFar is [.., { Answer: { Length: > 0 } told6 } last6] && _turnNo - last6.Turn <= 1 && AkDaysOf(told6).Select(d => d.Date).Distinct().ToList() is [var only6] ? only6 : null) is { } free6 && free6 >= today)
        {
            var (a, b) = EvPart(mine.Groups["p"].Value);
            if (free6 > today || now < a)
            {
                FwHour(a, b);
                return _ownHead = $"加留空，{FtDate(free6, true)}{a:HH\\:mm}到{b:HH\\:mm}";
            }
        }

        // "put a hike on the second day of january"
        if (!zh && EvDated(s, today) is { } dated9 && dated9 != s) return dated9;
        // "what have i got on the first two days of january", 「1月头两天有什么事」
        if ((zh ? EvFirstDaysZh : EvFirstDays).Match(s) is { Success: true } some)
        {
            var month = zh ? some.Groups["m"].Success ? int.TryParse(some.Groups["m"].Value, out var mm) ? mm : SpokenTimes.NumberIn(some.Groups["m"].Value) ?? 0 : 1
                : Regex.IsMatch(some.Groups["m"].Value, "year", Loose) ? some.Groups["w"].Value.StartsWith("l", StringComparison.OrdinalIgnoreCase) ? 12 : 1 : Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames, x => x.Length > 0 && some.Groups["m"].Value.StartsWith(x, StringComparison.OrdinalIgnoreCase)) + 1;
            var many = some.Groups["u"].Success && some.Groups["u"].Value.StartsWith("w", StringComparison.OrdinalIgnoreCase) ? 7 : some.Groups["n"].Success ? some.Groups["n"].Value.StartsWith("couple", StringComparison.OrdinalIgnoreCase) ? 2 : SeN(some.Groups["n"].Value) : 1;
            if (month is >= 1 and <= 12 && many is >= 2 and <= 7)
            {
                var first = new DateTime(today.Year, month, 1);
                var atEnd = Regex.IsMatch(some.Groups["w"].Value, "last|最后", Loose);
                if (first.AddMonths(1) <= today || !atEnd && first.AddDays(many - 1) < today) first = first.AddYears(1);
                if (atEnd) first = first.AddMonths(1).AddDays(-many);
                var until = first.AddDays(many - 1);
                _evDays = ([.. Enumerable.Range(0, many).Select(i => first.AddDays(i))], _turnNo + 1);
                return zh ? s[..some.Index] + $"{FtDate(first, true)}到{FtDate(until, true)}" + s[(some.Index + some.Length)..] : s[..some.Index] + $"from {FtDate(first, false)} to {FtDate(until, false)}" + s[(some.Index + some.Length)..];
            }
        }

        if (!zh && _evDays is var (days, asked) && _turnNo - asked <= 1 && !AsksByForm(s) && EvNthDay.Match(s) is { Success: true } nth && (nth.Groups["o"].Value.ToLowerInvariant() switch { "first" => 0, "second" => 1, "third" => 2, _ => days.Count - 1 }) is var at && at < days.Count)
            return s[..nth.Index] + "on " + FtDate(days[at], false) + s[(nth.Index + nth.Length)..];
        // 「那天下午两点到四点去图书馆」, behind "free afternoons: 26, 27, 28 …" to 「最近哪天下午没安排」: the first of them
        if (s.Length <= 80 && _talkSoFar is [.., { Answer: { Length: > 0 } listed } told9] && _turnNo - told9.Turn <= 1 && EvListsDays.IsMatch(listed) && EvThatDay.Match(s) is { Success: true } that && AkDaysOf(listed.Split('\n')[0]).Select(d => d.Date).Distinct().Order().ToList() is { Count: > 1 } free9)
            return zh ? s[..that.Index] + FtDate(free9[0], true) + s[(that.Index + that.Length)..] : s[..that.Index] + "on " + FtDate(free9[0], false) + s[(that.Index + that.Length)..];
        // 「周五不跑」 of the cards 「跑步」: the one of Friday is not wanted
        if (zh && EvDayNot.Match(s) is { Success: true } not && SeDayOf(not.Groups["d"].Value, today, null) is { } offOn && CwCards(14).Any(c => c.Item.Day == DateOnly.FromDateTime(offOn) && c.Name.Contains(not.Groups["v"].Value, StringComparison.Ordinal))) return not.Groups["d"].Value + "的不要了";
        // 「把看牙换成打电话，时间不变」 asks for another name, and nobody to call
        if (zh && EvReplacesZh.Match(s) is { Success: true } named && !Regex.IsMatch(named.Groups["x"].Value, "^(?:那|就|它|这|还是|直接|要不|干脆|个|都|先|全)+$") && !SaysDay(named.Groups["y"].Value) && !HourSaid.IsMatch(named.Groups["y"].Value)) return $"把{named.Groups["x"].Value}改名为{named.Groups["y"].Value}";
        // 「算了明天早上吧」
        if (zh && s.Length <= 30 && EvNever.Match(s) is { Success: true } never) return s[never.Length..];
        return null;
    }

    /// <summary>What was read of such a sentence, put right by its own words.</summary>
    private static readonly Regex EvNthOf = new(@"\b(?:the\s+|my\s+)?(?:very\s+)?(?:first|second|third|fourth|fifth|last|middle|final)\s+(?<n>[\p{L}\d'’ ]{2,40}?)\s+(?:session|one|slot|time|class|lesson|day|evening|card|entry)\b|(?:第[一二三四五1-5]|最后一?|中间那?)(?:次|个|天|晚|场|节|张)的?(?<n>[\u4e00-\u9fffA-Za-z]{1,12}?)(?=改|的|推|挪|取消|从|只|往|提前|延|[，,。]|$)", Loose);

    private Meaning? EvRead(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        var today = FrameClock().Date;
        if (!zh && read.Say.Any(s => EvDayOfMonth.IsMatch(s))) return read with { Say = [.. read.Say.Select(s => EvDated(s, today))] };
        // "book 2 hours of prep the day before, 10ish", heard without its length
        if (EvSoLong.Match(words) is { Success: true } much && MinutesSaid(much.Value) is { TotalMinutes: >= 5 and <= 720 } itsLong && read is { Kind: MeaningReader.Order, Say: [{ } fresh9] } && VerbOf(fresh9.Trim().TrimEnd(ArDots), zh) == "add" && !FbNewTask.IsMatch(fresh9.Trim()) && MinutesSaid(fresh9) is null && NtHasHour(fresh9, today) && !NtRangeIn.IsMatch(fresh9) && CwHours(fresh9).To is null)
            return read with { Say = [zh ? fresh9.Trim().TrimEnd(ArDots) + $"，{(int)itsLong.TotalMinutes}分钟。" : fresh9.Trim().TrimEnd(ArDots) + $", {(int)itsLong.TotalMinutes} minutes long."] };
        // "the last one is only half an hour", heard as "Make the last yoga session 30 minutes long": which one it is was found by the program (12-28)
        if (_seOf is { Said: true, Of: [var just9] } && read is { Kind: MeaningReader.Order, Say: [{ } nth9] } && EvNthOf.Replace(nth9, m => m.Groups["n"].Value.Trim().Equals(just9.Title, StringComparison.OrdinalIgnoreCase) ? just9.Title : m.Value) is { } named9 && named9 != nth9)
        {
            NoteMeant("which one of them was said by its number");
            return read with { Say = [named9] };
        }

        // "make them all 6.45", heard as "Move the morning exercises to 6.45": the cards that were just put there, by their own name
        if (_seOf is { Said: true } chosen && read is { Kind: MeaningReader.Order, Say: [{ } theirs] } && VerbOf(theirs.Trim().TrimEnd(ArDots), zh) is not ("add" or "task" or "undo" or "plan") && !known.Any(l => theirs.Contains(l.Name, StringComparison.OrdinalIgnoreCase))
            && NtSubject.Match(theirs.Trim().TrimEnd(ArDots)) is { Success: true } unknown && unknown.Groups["n"].Value.Trim() is { Length: > 1 } wrongName && !SaidWhole(words, wrongName))
        {
            NoteMeant($"the cards that were meant are called {chosen.Set[0].Title}, not {wrongName}");
            return read with { Say = [theirs.Replace(wrongName, chosen.Set[0].Title, StringComparison.OrdinalIgnoreCase)] };
        }

        // "actually only from 3", of revision from one to six: it ends when it did
        if (EvOnlyFrom.Match(words) is { Success: true } onlyFrom && read is { Kind: MeaningReader.Order, Say: [{ } begins9] } && VerbOf(begins9.Trim().TrimEnd(ArDots), zh) == "move" && ArNamed(words, known, read) is { Day: { } its6, Start: { } s6, End: { } e6 } thing6
            && EvHourOf(onlyFrom.Groups["h"].Value, zh, s6) is { } h6 && h6 > s6 && h6 < e6 && AkDaysOf(CwDated(words, today)).All(d => d.Date == its6.Date))
        {
            if (onlyFrom.Groups["me"].Success) _arShow = _sentenceFrom;
            return ArSay(read, "only from then on", thing6.Name, ArMove(thing6.Name, its6, its6, h6, e6, zh));
        }

        // "swap the dentist for a phone call at the same time", 「把看牙换成打电话，时间不变」: the same hour, and called otherwise
        if ((zh ? EvReplacesZh : EvReplaces).Match(words) is { Success: true } other && known.Where(l => !l.Due && GwNames(other.Groups["x"].Value, l.Name)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [var was] && !known.Any(l => l.Name.Contains(other.Groups["y"].Value.Trim(), StringComparison.OrdinalIgnoreCase) || other.Groups["y"].Value.Contains(l.Name, StringComparison.OrdinalIgnoreCase)) && !NtHasHour(other.Groups["y"].Value, today) && AkDaysOf(other.Groups["y"].Value).Count == 0)
            return ArSay(read, "called otherwise, at the same time", was.Name, zh ? $"把{was.Name}改名为{other.Groups["y"].Value.Trim()}。" : $"Rename {was.Name} to {other.Groups["y"].Value.Trim()}.");
        // "the group meeting is at 3 but i'll only make it for the second half": from the middle on, and only shown
        if (EvHalfOf.Match(words) is { Success: true } half && ArNamed(words, known, read) is { Day: { } on, Start: { } from, End: { } till } it && till > from && (till - from).TotalMinutes >= 20)
        {
            var middle = from.AddMinutes(Math.Round((till - from).TotalMinutes / 2 / 5) * 5);
            var later = Regex.IsMatch(half.Groups["w"].Value, "second|last|latter|后|下", Loose);
            _arShow = _sentenceFrom;
            return ArSay(read, "one half of it", it.Name, later ? ArMove(it.Name, on, on, middle, till, zh) : ArMove(it.Name, on, on, from, middle, zh));
        }

        // "picnic on the 2nd if it doesnt rain", heard as talk: it is put down, and what waits can be dropped
        if (read.Kind == MeaningReader.Chat && (zh ? EvIfFineZh : EvIfFine).Match(words) is { Success: true } fine && AkDaysOf(CwDated(words, today)).Select(d => d.Date).Distinct().ToList() is [var goes] && goes >= today && !NtHasHour(words, today))
        {
            FtCounted(goes);
            _seDays.Add(goes);
            return ArSay(read, "it is planned, if the weather is fine", null, zh ? $"加{fine.Groups["x"].Value.Trim()}，{FtDate(goes, true)}。" : $"Add {fine.Groups["x"].Value.Trim()} on {FtDate(goes, false)}.");
        }

        // 「周五不跑」, read as 「删掉周五的跑步」 of a card that waits: it is let go
        if (read is { Kind: MeaningReader.Order, Say: [{ } off] } && VerbOf(off.Trim().TrimEnd(ArDots), zh) == "delete" && known.Where(l => l.Card && off.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).OrderByDescending(l => l.Name.Length).FirstOrDefault() is { } waits9 && EvNotDone(words, waits9.Name) && !known.Any(l => !l.Card && l.Name.Equals(waits9.Name, StringComparison.OrdinalIgnoreCase)))
        {
            NoteMeant("not wanted: the card goes");
            return read with { Say = [zh ? $"不要{waits9.Name}这张卡片了。" : $"Drop the card {waits9.Name}."] };
        }

        // 「后天下午三点半牙医复查」, read as the dentist moved there: one more visit, and nothing says that the first is off
        if (read is { Kind: MeaningReader.Order, Say: [{ } moved] } && EvAnother.Match(words) is { Success: true } visit && VerbOf(moved.Trim().TrimEnd(ArDots), zh) == "move" && !ChangeAsked.IsMatch(words) && !Regex.IsMatch(words, @"改|换|挪|推|提前|延|\b(?:move|push|shift|now|instead|make)\b", Loose)
            && known.Any(l => moved.Contains(l.Name, StringComparison.OrdinalIgnoreCase) && !l.Name.Contains(visit.Value, StringComparison.OrdinalIgnoreCase)) && Regex.Match(moved.Trim().TrimEnd(ArDots), zh ? "改到(?<w>.{2,20})$" : @"\bto\s+(?<w>.{2,40})$", Loose) is { Success: true } where
            && WithoutWhen(OneSpelling.Of(words), today).Replace("\u0001", string.Empty).Trim(' ', ',', '，', '.', '。', '的') is { Length: > 2 and < 24 } called && called.Contains(visit.Value, StringComparison.OrdinalIgnoreCase))
            return ArSay(read, "one more visit, and no change of the first", null, zh ? $"加{called}，{where.Groups["w"].Value}。" : $"Add {called} on {where.Groups["w"].Value}.");
        return null;
    }
}
