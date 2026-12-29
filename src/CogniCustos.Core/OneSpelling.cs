using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-27: one spelling. The same sentence typed another way ("fri" for "friday", 「明儿」 for 「明天」, a full stop behind it, a space where a comma stood) came out differently in
/// 85 of 5,171 tries on the practice talks, the readings being the same: every rule and every check listens for the spellings its writer thought of, and none knows them all. So what
/// was typed is brought into one spelling once, before the rules and the check read it. The model is still given the words as they were typed, and the names of the things that are
/// there stay as they are. Measured by way\tools\vary.py; a text of several lines (a notice, a mail, a text to work on) is left alone.
/// </summary>
internal static class OneSpelling
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <remarks>
    /// <paramref name="forRules"/>: the words as the older rules are given them. 「一个钟」 for an hour is left out there: with it they took 「提早一个钟叫我」 for an order to move the thing an
    /// hour earlier and wrote that at once (12-27, three talks of the sets with right readings); the reading knows that it is about when to be reminded.
    /// </remarks>
    public static string Of(string? typed, IEnumerable<string>? names = null, bool forRules = false)
    {
        if (string.IsNullOrWhiteSpace(typed) || typed.Length > 300 || typed.Contains('\n') || typed.Any(c => c is >= '\uE000' and <= '\uF8FF')) return typed ?? string.Empty;
        // the names of what is there are held back: "Fri prayers", 「周六 排练」 are not to be respelled
        var held = new List<string>();
        var s = typed;
        foreach (var n in (names ?? []).Select(n => n.Trim()).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).Take(400))
        {
            if (held.Count >= 6000 || s.IndexOf(n, StringComparison.OrdinalIgnoreCase) < 0) continue;
            var whole = (char.IsAsciiLetterOrDigit(n[0]) ? "(?<![A-Za-z0-9])" : string.Empty) + Regex.Escape(n) + (char.IsAsciiLetterOrDigit(n[^1]) ? "(?![A-Za-z0-9])" : string.Empty);
            s = Regex.Replace(s, whole, m => { held.Add(m.Value); return ((char)(0xE000 + held.Count - 1)).ToString(); }, Loose);
        }

        s = Percents.Replace(s, "占多少分");   // 「coursework 几多趴」 (12-28)
        s = Arvo.Replace(s, m => Cased(m.Value, "afternoon"));
        s = Rite.Replace(s, "right");
        s = DayLater.Replace(s, "one day ${w}");
        s = Spoken.Replace(s, m => Cased(m.Value, m.Groups["tmr"].Success ? "tomorrow" : m.Groups["tdy"].Success ? "today" : m.Groups["tn"].Success ? "tonight" : m.Groups["ytd"].Success ? "yesterday"
            : m.Groups["nxt"].Success ? "next" : m.Groups["wk"].Success ? (m.Value.EndsWith('s') ? "weeks" : "week") : m.Groups["pls"].Success ? "please" : "before"));
        s = HourAndHalf.Replace(s, "${n} and a half");
        s = OClock.Replace(s, m => (m.Groups["at"].Success ? m.Groups["at"].Value : "at ") + m.Groups["h"].Value);
        s = LetItBe.Replace(s, "算了");
        s = HoursAndMinutes(s);
        s = MinutesBefore(s);
        // "quarter to eight in the evening" was put down at 20:15 (12-28)
        s = QuarterTo.Replace(s, m => Hour(m.Groups["h"].Value) is > 0 and var word ? QuarterOf(word, m) : int.TryParse(m.Groups["h"].Value, out var digits) && digits is > 0 and < 25 ? QuarterOf(digits, m) : m.Value);
        s = DaysInWords(s);
        s = ZhOneOClock.Replace(s, "1点");
        s = QuarterHour.Replace(s, m => m.Groups["three"].Success ? "45 minutes" : "15 minutes");
        s = BareHourAndHalf.Replace(s, "an $0");
        s = NoticeOf.Replace(s, m => $"remind me {m.Groups["n"].Value} before{(m.Groups["x"].Success ? " " + m.Groups["x"].Value : string.Empty)}");
        s = WordHourHalf.Replace(s, m => Hour(m.Value).ToString(System.Globalization.CultureInfo.InvariantCulture));
        s = Meridiem.Replace(s, "${h}${a}m");
        s = WordClock.Replace(s, m =>
        {
            if (m.Groups["half"].Success) return $"{Hour(m.Groups["h1"].Value)}:30";
            if (m.Groups["m2"].Success) return $"{Hour(m.Groups["h2"].Value)}:{Minute(m.Groups["m2"].Value):00}";
            for (var n = 1; n <= 3; n++)
                if (m.Groups["ra" + n].Success) return $"{Hour(m.Groups["ra" + n].Value)}{m.Groups["rt" + n].Value}{Hour(m.Groups["rb" + n].Value)}{(m.Groups["rh" + n].Success ? ":30" : m.Groups["rm" + n].Success ? $":{Minute(m.Groups["rm" + n].Value):00}" : string.Empty)}";
            return m.Groups["p"].Success ? $"{m.Groups["p"].Value}{Hour(m.Groups[m.Groups["h3"].Success ? "h3" : "h3o"].Value)}" : $"{m.Groups["v"].Value}{Hour(m.Groups["h4"].Value)}";
        });
        s = WordClockBehind.Replace(s, m => Hour(m.Value).ToString(System.Globalization.CultureInfo.InvariantCulture));
        s = ShortDay.Replace(s, m => IsDay(s, m) ? Cased(m.Value, LongDay(m.Value)) : m.Value);
        s = ZhDay.Replace(s, "$1天");
        s = ZhSunday.Replace(ZhShortWeekday.Replace(ZhWeekday.Replace(s, "周"), "周"), "周日");
        if (!forRules) s = ZhHourLong.Replace(s, "小时");
        s = ZhTwoThree.Replace(s, m => m.Value == "俩" ? "两个" : "三个");
        s = ZhHalfPast.Replace(ZhOClock.Replace(s, m => m.Groups["one"].Success ? "1点" : string.Empty), "半");
        s = ZhPercent.Replace(s, m => m.Groups["n"].Value is { Length: > 0 } n ? (char.IsDigit(n[0]) ? n : (SpokenTimes.NumberIn(n) ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)) + "%" : "占多少");
        s = PleaseBehind.Replace(s, string.Empty);
        s = ZhMoodBehind.Replace(s, string.Empty);
        s = ZhDoneBehind.Replace(s, "了");
        s = StopBehind.Replace(s, "${s}");
        s = ThisWeekHour.Replace(s, string.Empty);
        s = WeekBehindThis.Replace(s, "next week");
        s = ZhGap.Replace(s, m => Parts(s, m, held) ? "，" : m.Value);
        return held.Count == 0 ? s : Regex.Replace(s, "[\uE000-\uF8FF]", m => held[m.Value[0] - 0xE000]);
    }

    private static string Cased(string was, string now) => was.Length > 1 && was.All(c => !char.IsLetter(c) || char.IsUpper(c)) && was.Any(char.IsLetter) ? now.ToUpperInvariant() : char.IsUpper(was[0]) ? char.ToUpperInvariant(now[0]) + now[1..] : now;

    // "tmr", "tdy", "tonite", "ytd", "nxt wk", "b4": the short words of a chat for days
    private static readonly Regex Spoken = new(@"(?<![A-Za-z0-9])(?:(?<tmr>tmr|tmrw|tmw|tmrow|tomorow|tommorow|tommorrow|tomorrw|tomoro|tomoz|2moro|2morrow|2mrw)|(?<tdy>tdy|2day)|(?<tn>tonite|tnite|2nite|tonigt)|(?<ytd>ytd|yday)|(?<nxt>nxt)(?=\s+[A-Za-z])"
        + @"|(?<=(?<![A-Za-z])(?:next|nxt|this|last|every|each|per|a|one|two|three|four|\d{1,2})\s+)(?<wk>wks?)|(?<wk>wk)(?=\s*\d{1,2}(?!\d))|(?<=^\W*)(?<pls>pls+|plz+)|(?<b4>b4))(?![A-Za-z0-9])", Loose);

    /// <summary>"mon rite after dentist", "exam on 8 jan rite".</summary>
    /// <summary>"make it an evening later": the same hour, a day later.</summary>
    private static readonly Regex DayLater = new(@"\b(?:an?|one)\s+(?:evening|night|morning|afternoon)\s+(?<w>later|earlier|sooner)\b", Loose);

    private static readonly Regex Rite = new(@"\brite\b(?=\s*(?:after|before|now|away|then)\b|\s*[?？.!]*\s*$)", Loose);

    // "an hour n a half", "an hr & half" (12-28)
    // "parcel pickup, mon, 3 oclock": the hour was seen by nobody (12-28)
    private static readonly Regex OClock = new(@"(?<!\b(?:the|my|your|our|his|her|their|an?|that|this)\s)(?<at>\b(?:at|from|to|until|till|by|before|after|around|about|past|or|and|between)\s+)?\b(?<h>\d{1,2}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)\s*o\s?['’‘]?\s?clock\b", Loose);

    // 「那算咯，在家洗」
    private static readonly Regex LetItBe = new("算(?:咯|啦|喽|嘞|鸟)(?![算上下])|蒜了", RegexOptions.CultureInvariant);

    private const string FewEn = "five|ten|fifteen|twenty(?:[\\s-]five)?|thirty|forty(?:[\\s-]five)?|fifty";
    private static readonly Regex HourMinutes = new(@"\b(?<h>an?|one|two|three|four|\d)\s*(?:hours?|hrs?)\s*(?:,\s*|and\s+)?(?<m>\d{1,2}|" + FewEn + @")\s*(?:minutes?|mins?)\b|(?<h>[一二两三四五六]|\d)个?小时(?:零|又)?(?<m>\d{1,2}|[一二三四五]?十[一二三四五六七八九]?|[一二三四五六七八九])分钟?", Loose);

    /// <summary>"1 hour 30 minutes", 「一小时二十分钟」 were read as an hour: said in minutes there is one number (12-28).</summary>
    internal static string HoursAndMinutes(string s) => HourMinutes.Replace(s, m => (Number(m.Groups["h"].Value) * 60 + Number(m.Groups["m"].Value)) is > 60 and < 600 and var all ? all + (m.Value.Contains('分', StringComparison.Ordinal) ? "分钟" : " minutes") : m.Value);

    private static int Number(string w) => int.TryParse(w, out var n) ? n : w.ToLowerInvariant().Replace('-', ' ') switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "ten" => 10, "fifteen" => 15, "twenty" => 20, "twenty five" => 25, "thirty" => 30, "forty" => 40, "forty five" => 45, "fifty" => 50, _ => SpokenTimes.NumberIn(w) ?? 0
    };

    private static readonly Regex MinutesAhead = new(@"(?<![\d点])(?<h>十[一二]|[一二两三四五六七八九十]|\d{1,2})点(?<half>半)?(?:钟)?(?:之|以)?前(?<n>\d{1,2}|[一二三四五]?十[一二三四五六七八九]?|[一二三四五六七八九])分钟(?!以?内|之内)"
        + @"|\b(?<n>\d{1,2}|" + FewEn + @")\s*(?:minutes?|mins?)\s+before\s+(?<h>\d{1,2}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)(?:[:.](?<min>[0-5]\d))?(?<a>\s*[ap]\.?m\.?)?(?!\s*(?:\d|minutes?|mins?|hours?|days?|weeks?|[:.]\d))(?=\W|$)", Loose);

    /// <summary>「九点前十五分钟提醒我」, "ten minutes before nine": a quarter to nine, an hour like any other (12-28).</summary>
    internal static string MinutesBefore(string s) => MinutesAhead.Replace(s, m =>
    {
        var h = int.TryParse(m.Groups["h"].Value, out var d) ? d : Hour(m.Groups["h"].Value) is > 0 and var e ? e : SpokenTimes.NumberIn(m.Groups["h"].Value) ?? 0;
        var (n, past) = (Number(m.Groups["n"].Value), m.Groups["half"].Success ? 30 : int.TryParse(m.Groups["min"].Value, out var min) ? min : 0);
        if (h is < 1 or > 23 || n is < 1 or > 59) return m.Value;
        var at = h * 60 + past - n;
        if (at < 60) at += 720;
        return (m.Value.Any(SearchTerms.IsCjk) ? string.Empty : "at ") + $"{at / 60}:{at % 60:00}{m.Groups["a"].Value}";
    });

    /// <summary>The hour that is named and the one that is meant: nine, and a quarter to nine.</summary>
    internal static (TimeOnly Named, TimeOnly Meant)? AheadOf(string s)
    {
        if (MinutesAhead.Match(s) is not { Success: true } m) return null;
        var h = int.TryParse(m.Groups["h"].Value, out var d) ? d : Hour(m.Groups["h"].Value) is > 0 and var e ? e : SpokenTimes.NumberIn(m.Groups["h"].Value) ?? 0;
        var (n, past) = (Number(m.Groups["n"].Value), m.Groups["half"].Success ? 30 : int.TryParse(m.Groups["min"].Value, out var min) ? min : 0);
        if (h is < 1 or > 23 || n is < 1 or > 59) return null;
        var named = new TimeOnly(h, past);
        return (named, named.AddMinutes(-n));
    }

    private static readonly Regex HourAndHalf = new(@"(?<n>\b(?:an?|one|two|three|\d)\s*(?:hours?|hrs?))\s*(?:'?n'?|&|\+|and(?=\s+half\b))\s*(?:a\s+)?half\b(?!\s+(?:past|an?\s+hour|hour))", Loose);

    private const string OrdinalWords = "first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|eleventh|twelfth|thirteenth|fourteenth|fifteenth|sixteenth|seventeenth|eighteenth|nineteenth|twentieth|twenty[\\s-]?first|twenty[\\s-]?second|twenty[\\s-]?third|twenty[\\s-]?fourth|twenty[\\s-]?fifth|twenty[\\s-]?sixth|twenty[\\s-]?seventh|twenty[\\s-]?eighth|twenty[\\s-]?ninth|thirtieth|thirty[\\s-]?first";
    private const string MonthWords = "jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?";
    // "the second of january", "january the second", "saturday the second" (12-28)
    private static readonly Regex DayInWords = new(@"\b(?:the\s+)?(?<o>" + OrdinalWords + @")\s+(?:of\s+)?(?<m1>" + MonthWords + @")\b|(?<!\d(?:st|nd|rd|th)?\s+)\b(?<m2>" + MonthWords + @")\s+(?:the\s+)?(?<o>" + OrdinalWords + @")\b|\b(?<wd>(?:mon|tues|wednes|thurs|fri|satur|sun)day|mon|tues?|wed|thurs?|fri|sat|sun)\s+the\s+(?<o>" + OrdinalWords + @")\b(?!\s+(?:one|time|half|week|class|lecture|thing|part|session|round|exam|test|quiz|meeting|of)\b)", Loose);
    private static readonly string[] Ordinals = [.. OrdinalWords.Split('|').Select(w => w.Replace("[\\s-]?", string.Empty))];

    /// <summary>"the second of january" as "2 january", "saturday the second" as "saturday the 2nd".</summary>
    internal static string DaysInWords(string s) => DayInWords.Replace(s, m => NumberOfDay(m) is > 0 and var n ? m.Groups["wd"].Success ? $"{m.Groups["wd"].Value} the {n}{(n is 1 or 21 or 31 ? "st" : n is 2 or 22 ? "nd" : n is 3 or 23 ? "rd" : "th")}" : $"{n} {m.Groups["m1"].Value}{m.Groups["m2"].Value}" : m.Value);

    private static int NumberOfDay(Match m) => Array.IndexOf(Ordinals, Regex.Replace(m.Groups["o"].Value.ToLowerInvariant(), @"[\s-]", string.Empty)) + 1;

    // 「那一点提醒我出门」: the hour, and not "a little" (12-28)
    private static readonly Regex ZhOneOClock = new("(?<![早晚快慢多少近远好大小十点有差第每一])一点(?=(?:提醒|叫|喊|通知)(?:一下)?我|(?:就|要|得)?(?:出门|出发|见面|集合|开始))", RegexOptions.CultureInvariant);

    private static readonly Regex Arvo = new(@"(?<![A-Za-z0-9])arvo(?![A-Za-z0-9])", Loose);

    // "5 p.m.", "9 a.m": the dots say nothing, and a full stop behind them would be taken for one
    private static readonly Regex Meridiem = new(@"(?<h>\d\s?)(?<a>[ap])\.\s?m\b\.?(?![A-Za-z])", Loose);

    // an hour written as a word: "to ten thirty", "half nine", "at nine for half an hour", "is at nine now", "three to five", "ten til half eleven", "at six or seven". The older rules
    // asked "when should it move to?" at the first, and at "is at nine now" took "nine" for the place and wrote it at once (12-27; one writer of the practice talks types every hour
    // this way). "half past nine", "quarter to twelve", "ten to nine" were read before and stay as they are. A number of things ("at two places", "to five people", "two to three
    // weeks", "one of them") is no hour: behind the word stands nothing more of the clause, or a word that goes with an hour. Tried on every typed sentence of the practice talks and on
    // sentences that must stay by way\tools\wordclock.py, which holds the same pattern
    private const string HourWord = "one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve";
    private const string HourNotOne = "two|three|four|five|six|seven|eight|nine|ten|eleven|twelve";   // "one" is a word of its own too often
    private const string MinuteWord = @"fifteen|twenty(?:[\s-]five)?|thirty(?:[\s-]five)?|forty(?:[\s-]five)?|fifty(?:[\s-]five)?";
    private static readonly Regex Percents = new(@"(?:占(?:了)?)?\s*(?:几多|多少|几)\s*(?:个)?趴(?:啊|呀|呢)?", Loose);

    private const string NoCount = @"(?!\s+(?:(?:of|more|other|people|persons?|pax|pages?|days?|weeks?|months?|years?|hours?|hrs?|minutes?|mins?|times|things?|items?|chapters?|questions?|slides?|sets?|parts?|pieces?|percent|bucks|dollars|ringgit|rm)\b|or\s+(?:" + HourWord + @")\s+[a-z]))";
    private const string GoesOn = @"am|pm|a\.m|p\.m|ish|sharp|o'?clock|tonight|today|tomorrow|tmr|instead|now|then|on|in|this|next|for|and|so|but|because|cos|cuz|or|still|again|same|not|is|are|was|though|tho|yeah|ya|yes|ok|okay|pls|please|latest|max|right|if|when|"
        + "until|till|til|to(?=\\s+(?!(?:" + HourWord + "|half|quarter|noon|midnight)\\b)[a-z])|before|after|as|lah|la|only|too|also|already|anyway|rather|either|i|we|he|she|they|it|its|my|can|could|will|would|should|that|which|with|at|by|from|"
        + "mon|tues?|wed|thu|thurs?|fri|sat|sun|monday|tuesday|wednesday|thursday|friday|saturday|sunday|every|each|btw|thanks|thx";
    private const string GoesOnOne = @"am|pm|a\.m|p\.m|ish|sharp|o'?clock|tonight|today|tomorrow|tmr|instead|now|then|on|this|next|in\s+the|for";

    private static string SpanEnd(int n) => $@"(?:(?<rh{n}>half)\s+)?(?<rb{n}>{HourWord})(?:[\s-]+(?<rm{n}>{MinuteWord}))?(?![A-Za-z0-9-]){NoCount}";

    private static readonly Regex QuarterTo = new(@"(?<![\w:.])(?:an?\s+)?(?:(?<q>quarter)\s+(?<r>to|before|past|after)|(?<m>five|ten|twenty(?:[\s-]five)?)\s+(?:minutes\s+)?(?<r>past)|(?<m>twenty(?:[\s-]five)?)\s+(?:minutes\s+)?(?<r>to))\s+(?<h>one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|\d{1,2})(?![\w:]|\.\d)(?!\s*(?:hours?|minutes?|mins?|people|percent|%))", Loose);

    private static string QuarterOf(int hour, Match m)
    {
        var minutes = m.Groups["q"].Success ? 15 : m.Groups["m"].Value.ToLowerInvariant() switch { "five" => 5, "ten" => 10, "twenty" => 20, _ => 25 };
        return m.Groups["r"].Value.ToLowerInvariant() is "past" or "after" ? $"{hour}:{minutes:00}" : $"{(hour == 1 ? 12 : hour - 1)}:{60 - minutes}";
    }

    private static readonly Regex WordClock = new(@"(?<![A-Za-z0-9])(?:"
        + @"(?<half>half)\s+(?<h1>" + HourWord + @")(?![A-Za-z0-9])(?!\s+(?:of|the|an?|hours?|days?|weeks?|minutes?|mins?|people|pages|times)\b)"
        + @"|(?<h2>" + HourWord + @")[\s-]+(?<m2>" + MinuteWord + @")(?![A-Za-z0-9])(?!\s*(?:minutes?|mins?|hours?|hrs?|days?|weeks?|months?|years?|people|pages|percent|%|times|bucks|dollars|ringgit|rm\b))"
        // a span: "three to five", "ten til half eleven", "from ten to twelve"; "ten to nine" and "five to six" by themselves are minutes before the hour and stay
        + @"|(?<ra1>" + HourWord + @")(?<rt1>\s+(?:till|til|until)\s+)" + SpanEnd(1)
        + @"|(?<ra2>(?!(?:five|ten)\b)(?:" + HourWord + @"))(?<rt2>\s+to\s+)" + SpanEnd(2)
        + @"|(?:(?<=from\s)|(?<=between\s))(?<ra3>five|ten)(?<rt3>\s+to\s+)" + SpanEnd(3)
        + @"|(?<!quarter\s)(?<!five\s)(?<!ten\s)(?<!twenty\s)(?<p>(?:at|to|by|till|til|until|around|from|before|after)\s+)(?:(?<h3>" + HourNotOne + @")(?![A-Za-z0-9-])(?!(?:(?<=five)|(?<=ten))\s+(?:to|past)\s+(?:" + HourWord + @")\b)(?=\s*(?:$|[,.;!?)]|(?:" + GoesOn + @")\b))" + NoCount
            + @"|(?<h3o>one)(?![A-Za-z0-9-])(?=\s*(?:$|[,.;!?)]|(?:" + GoesOnOne + @")\b)))"
        + @"|(?<v>(?:do|say|make\s+it|call\s+it)\s+)(?<h4>" + HourNotOne + @")(?![A-Za-z0-9-])(?=\s*(?:$|[,.;!?)]|(?:instead|then|or|am|pm)\b))" + NoCount
        + ")", Loose),
        // "ok its seven pm", "two o'clock it is"; "a quarter of an hour" was heard as an hour (12-27)
        // "hour and a half" without its "an"; "would you kindly give me an hour's notice of it"
        BareHourAndHalf = new(@"(?<!\b(?:an?|one|two|three|four|\d+)\s{0,2})\bhour\s+and\s+(?:a\s+)?(?:half|quarter)\b", Loose),
        NoticeOf = new(@"\b(?:(?:would|could|can|will)\s+you\s+)?(?:kindly\s+|please\s+)?give\s+me\s+(?<n>half\s+an\s+hour|an?\s+hour|\d{1,3}\s+(?:hours?|minutes?|mins?)|(?:two|three|ten|fifteen|twenty|thirty)\s+(?:hours?|minutes?|mins?))(?:['’]s|s['’])?\s+(?:notice|warning|heads[\s-]?up)(?:\s+(?:of|for|about|before)\s+(?:it|that|this)\b|\s+(?:of|for|about|before)\s+(?<x>[^,.?!]{2,40}))?", Loose),
        WordHourHalf = new(@"(?<![A-Za-z0-9])(?:" + HourWord + @")(?=\s*(?:[ap]\.?\s?m\b|o['’ ]?clock\b))", Loose),
        QuarterHour = new(@"\b(?:(?<three>three)\s+quarters?|(?:a\s+|one\s+)?quarter)\s+of\s+an\s+hour\b", Loose),
        // behind an hour in digits: "at 6 or seven", "at 5 not four"
        WordClockBehind = new(@"(?:(?<=\d\sor\s)|(?<=\d\snot\s)|(?<=\d\sand\s))(?:" + HourNotOne + @")(?![A-Za-z0-9-])" + NoCount, Loose);

    private static int Hour(string word) => Array.IndexOf(HourWord.Split('|'), word.ToLowerInvariant()) + 1;

    private static int Minute(string words) => Regex.Replace(words.ToLowerInvariant(), @"[\s-]+", " ").Split(' ') is var w ? w.Sum(x => x switch { "fifteen" => 15, "twenty" => 20, "thirty" => 30, "forty" => 40, "fifty" => 50, "five" => 5, _ => 0 }) : 0;

    private static readonly Regex ShortDay = new(@"(?<![A-Za-z0-9])(?:mon|tues?|weds?|thu|thurs?|fri|sat|sun)(?![A-Za-z0-9])", Loose);

    private static string LongDay(string s) => char.ToLowerInvariant(s[0]) switch
    {
        'm' => "monday", 'w' => "wednesday", 'f' => "friday",
        't' => char.ToLowerInvariant(s[1]) == 'u' ? "tuesday" : "thursday",
        _ => char.ToLowerInvariant(s[1]) == 'a' ? "saturday" : "sunday",
    };

    /// <summary>
    /// In what a student types to a calendar, "fri", "mon", "tue", "wed", "thu" are days wherever they stand by themselves. "sat" and "sun" are words of their own as well: "i sat the
    /// test", "the SAT", "in the sun", "Dr Sun" are no days; "all of sat", "sat works", "free sun?" are.
    /// </summary>
    private static bool IsDay(string s, Match m)
    {
        var (before, after, w) = (s[..m.Index], s[(m.Index + m.Length)..], m.Value);
        var low = w.ToLowerInvariant();
        if (low is "wed" && WedBefore.IsMatch(before)) return false;
        if (low is not ("sat" or "sun")) return true;
        if (DayBefore.IsMatch(before)) return true;
        if (low == "sat") return !(SatSubject.IsMatch(before) || SatGoesOn.IsMatch(after) || w == "SAT" && (TheBefore.IsMatch(before) || SatExam.IsMatch(after)));
        return !(TheBefore.IsMatch(before) || SunGoesOn.IsMatch(after) || char.IsUpper(w[0]) && before.Trim().Length > 0 && PersonBefore.IsMatch(before) && !DayGoesOn.IsMatch(after));
    }

    private static readonly Regex WedBefore = new(@"(?<![A-Za-z])(?:to|get|got|gets|getting|be|been|newly|just)\s+$", Loose),
        DayBefore = new(@"(?<![A-Za-z])(?:(?:on|by|before|until|till|til|due|next|this|last|every|each|coming)\s+|(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?\s*(?:,|&|/|\+|-|–|and\b|or\b|to\b|n\b)?\s*)$", Loose),
        SatSubject = new(@"(?<![A-Za-z])(?:i|we|he|she|they|you|who|have|has|had|having|just|already|never|ve|d)\s+$", Loose),
        SatGoesOn = new(@"^\s+(?:down|there|here|beside|behind|through|next\s+to|for\s+(?:the|my|a|an|it|that)\b|the\s+(?!\d)|my\b|his\b|her\b|an?\b|it\b|that\s+(?:exam|test|paper))", Loose),
        SatExam = new(@"^\s+(?:prep|exams?|tests?|scores?|class(?:es)?|practice|mock|registration|results?|papers?|tutor|math|reading|subject)\b", Loose),
        TheBefore = new(@"(?<![A-Za-z])(?:the|in\s+the|under\s+the|dr|mr|mrs|ms|miss|prof|professor)\.?\s+$", Loose),
        SunGoesOn = new(@"^\s*(?:screen|block|cream|light|shine|set|rise|burn|glasses|hat|bath|yat|tzu|ny\b)", Loose),
        PersonBefore = new(@"(?<![A-Za-z])(?:with|meet|see|ask|call|tell|and|from|to|for|of)\s+$", Loose),
        DayGoesOn = new(@"^\s*(?:$|[.;!?,)]|(?:at\s+)?\d|morning|afternoon|evening|night|noon)", Loose);

    // 「明儿」, 「今儿个」, 「后儿」, 「大后儿」: the day words as they are spoken (「小明儿」 is somebody)
    private static readonly Regex ZhDay = new(@"(?<![小阿老])([明今后昨前])儿个?(?![子女童科戏歌孙媳化])", RegexOptions.CultureInvariant);

    // 「礼拜五」, 「星期五」, 「下个礼拜三」, 「周天」: one word for the days of the week (「三个星期一次」 and 「一周天气」 are no days)
    private static readonly Regex ZhWeekday = new(@"(?<![每几一二两三四五六七八九十\d]|(?<![上下这本])个)(?:礼拜|星期)(?=[一二三四五六日天])", RegexOptions.CultureInvariant),
        ZhSunday = new(@"(?<![一二两三四五六七八九十几每半\d])周天(?![气数内前后里])", RegexOptions.CultureInvariant),
        // 「拜六」, 「拜一」, as it is said in Malaysia (「拜一拜」, 「拜天地」 are no days)
        ZhShortWeekday = new(@"(?<![礼跪朝参叩结膜崇])拜(?=[一二三四五六日天](?!拜|回|次|个|地|下(?!午)))", RegexOptions.CultureInvariant);

    // 「半个钟」, 「一个钟」, 「两个半钟」: how long, as it is said in Malaysia and in the south; 「一个钟头」 stays, and 「一个钟」 that hangs on a wall is no length
    // 「俩钟头」, 「仨小时」, 「俩礼拜」: a number and its measure in one sign (12-27)
    private static readonly Regex ZhTwoThree = new(@"[俩仨](?=(?:半?小时|钟头|礼拜|星期|月))", RegexOptions.CultureInvariant);

    private static readonly Regex ZhHourLong = new(@"(?<=(?:半|[一二两三四五六七八九十几\d])个半?)钟(?![头表点楼声])", RegexOptions.CultureInvariant);

    // 「九点钟」, 「三点钟到五点钟」 are 「九点」, 「三点到五点」 (「一点钟」 is the hour and not "a bit"); 「三点30」 is 「三点半」
    private static readonly Regex ZhOClock = new(@"(?<one>(?<![十二\d])一点钟)|(?<=[零一二两三四五六七八九十\d]点)钟(?!头)", RegexOptions.CultureInvariant),
        ZhHalfPast = new(@"(?<=[零一二两三四五六七八九十\d]点)30(?![\d分])", RegexOptions.CultureInvariant);

    // 「占几巴仙」, 「三十巴仙」: per cent, as it is said in Malaysia (12-27)
    private static readonly Regex ZhPercent = new(@"(?<n>\d+(?:\.\d+)?|[一二两三四五六七八九十]{1,3})\s*巴仙|(?:占|算|值|是)?\s*(?:几多|几|多少)\s*个?\s*巴仙", RegexOptions.CultureInvariant);

    // "… pls", "…, please" behind a sentence; 「…哈」, 「…哦」, 「…呗」 behind one: they only colour it. 「…啦」, 「…咯」 are 「了」
    private static readonly Regex PleaseBehind = new(@"(?<=\S)[,\s]+(?:pls+|plz+|please)\s*(?=[.!]*\s*$)", Loose),
        ZhMoodBehind = new(@"(?<=[^哈哦噢喔呗哟哇呀\s，,。！!？?])(?:哈+|哦|噢|喔|呗|哟|哇|呀)(?=[。！!\s]*$)", RegexOptions.CultureInvariant),
        ZhDoneBehind = new(@"(?<=[\u4e00-\u9fff])[啦咯喽](?=[。！!\s]*$)", RegexOptions.CultureInvariant);

    // one short sentence with a full stop or "!" behind it: the mark says nothing ("same time." is "same time", 「还是两点！」 is 「还是两点」). Two sentences keep theirs
    private static readonly Regex StopBehind = new(@"^(?<s>(?:[^.。！!？?]|(?<=\d)\.(?=\d)){1,120}?)\s*[.。！!]+\s*$", RegexOptions.CultureInvariant);

    // 「改明天 同一时间」, 「石头喊我周日晚上打乒乓 八点」: a space between two parts of a Chinese sentence is a comma
    // 「这周调到六点四十五」, written as 「改到这周六点四十五」: the six belongs to the hour, and "this week" says nothing more (12-27: it was taken for this Saturday)
    private static readonly Regex ThisWeekHour = new("(?:这|本)个?(?:周|星期|礼拜)(?=[一二三四五六](?:点|點)(?:钟|整|半|一刻|三刻|[零〇一二三四五六七八九十0-9]|[，,。！!？?\\s]|$|开|了))", RegexOptions.CultureInvariant);

    // "phew, and the week after that?" behind a question about this week, written as "the week after this week"
    private static readonly Regex WeekBehindThis = new(@"(?<![A-Za-z])the\s+week\s+(?:right\s+)?after\s+(?:this(?:\s+(?:week|one))?|the\s+current\s+week)(?![A-Za-z])", Loose);

    private static readonly Regex ZhGap = new(@"(?<=[\u4e00-\u9fff\uE000-\uF8FF])[ \u3000]+(?=[\u4e00-\u9fff\uE000-\uF8FF])", RegexOptions.CultureInvariant);

    /// <summary>
    /// A space that parts a sentence, and not one that only sets words apart (「把 小组会 改到 三点」): three characters or more stand before it since the last break, two or more behind
    /// it, and the word before it is not one that still waits for its other half (把, 给, 改到, 在, 的 …).
    /// </summary>
    private static bool Parts(string s, Match m, List<string> held)
    {
        bool Cjk(char c, bool last) => c is >= '\u4e00' and <= '\u9fff' || c is >= '\uE000' and <= '\uF8FF' && held[c - 0xE000] is { Length: > 0 } n && (last ? n[^1] : n[0]) is >= '\u4e00' and <= '\u9fff';
        int Long(char c) => c is >= '\uE000' and <= '\uF8FF' ? held[c - 0xE000].Length : 1;
        if (!Cjk(s[m.Index - 1], true) || !Cjk(s[m.Index + m.Length], false)) return false;
        if (ZhDayEnds.IsMatch(s[..m.Index]) && ZhHourBegins.IsMatch(s[(m.Index + m.Length)..])) return false;   // 「选课系统 1月4日 早上9点开放」: the day and its hour stay together
        var (left, right) = (0, 0);
        for (var i = m.Index - 1; i >= 0 && !Break.Contains(s[i]); i--) left += Long(s[i]);
        for (var i = m.Index + m.Length; i < s.Length && !Break.Contains(s[i]); i++) right += Long(s[i]);
        return left >= 3 && right >= 2 && !Waits.Contains(s[m.Index - 1]);
    }

    private static readonly Regex ZhDayEnds = new(@"(?:\d\s*[日号]|[今明后昨]天|(?:周|星期|礼拜)[一二三四五六日天])$", RegexOptions.CultureInvariant),
        ZhHourBegins = new(@"^(?:早上|早晨|上午|中午|下午|傍晚|晚上|夜里|凌晨|[零一二两三四五六七八九十\d]{1,3}\s*[点:：])", RegexOptions.CultureInvariant);

    private const string Break = " \u3000，,。；;！!？?、", Waits = "把将给跟和与同在到成从向往对比被让叫请是有要想的地得个";
}
