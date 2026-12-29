using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25 (the four parts of an entry said in every usual order, 160 sentences): what stands between them. "Quiz 2 - 15 December, 10am - DK B" was read as
/// the days 2 to 15 December, "Friday at 3pm: group meeting" was not read at all without a model, and 「上午十点12月15日」 was 10:12.
/// </summary>
public static class EntryForm
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private const string WhenWordEn = @"(?:today|tomorrow|tonight|tmr|(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?|jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?|noon|midnight|[ap]\.?m\.?)";

    /// <summary>A line between two parts, with a space on both sides.</summary>
    private static readonly Regex Dash = new(@"(?<l>\S+)\s+[-–—|]\s+(?=(?<r>\S+))", Loose);

    private static readonly Regex EndsInWhen = new(@"(?:\d|[点时分半刻日号天]|(?<![A-Za-z])" + WhenWordEn + @"|(?:周|星期|礼拜)[一二三四五六日天])$", Loose);
    private static readonly Regex StartsWithWhen = new(@"^(?:\d|(?:上|下|早|中|晚|凌)[午上晨]|[今明后]天|(?:周|星期|礼拜)[一二三四五六日天]|" + WhenWordEn + @"(?![A-Za-z]))", Loose);

    /// <summary>The number in front belongs to the name: "Quiz 2 - 15 December", 「作业3 - 12月30日」.</summary>
    private static readonly Regex NumberedName = new(@"(?:\b(?:quiz|test|lab|assignment|homework|hw|chapter|ch|week|lecture|lec|tutorial|tut|part|phase|project|exam|paper|topic|session|round|group|no\.?)\s*#?|作业|测验|小测|实验|报告|章节?|讲|课|第\s*)\d{1,2}$", Loose);

    private static readonly Regex InBrackets = new(@"\s*[（(]\s*(?<in>[^（()）]{2,60}?)\s*[)）]\s*", RegexOptions.CultureInvariant);

    private static readonly Regex HourBeforeDay = new(@"(?<h>(?:(?:早上|上午|中午|下午|傍晚|晚上|凌晨)\s*)?[一二两三四五六七八九十\d]{1,3}\s*[点时](?:半|整|[一三]刻)?)\s*(?<d>(?:\d{4}\s*年\s*)?\d{1,2}\s*月\s*\d{1,2}\s*[日号]?)(?!\d)", RegexOptions.CultureInvariant);

    private static readonly Regex Label = new(@"^\s*(?<a>[^:：，,。;；!！?？\n]{2,40}?)\s*[:：](?!\d{2}(?!\s*[月日号]))\s*(?<b>\S.*)$", RegexOptions.CultureInvariant);

    /// <summary>What stands in front of a colon and is no name of an entry.</summary>
    private static readonly Regex NoName = new(@"通知|公告|提醒|时间|地点|日期|注意|任务|待办|日程|日历|主题|标题|内容|备注|截止|翻译|改写|润色|总结|[说讲问答写加记放排删改]$|[帮请查这那]|看看|看一?下|下面|[句段]话?$|邮件|短信|\b(?:notice|reminder|remind|time|date|venue|place|location|subject|from|to|cc|note|task|to-?do|add|put|entry|calendar|schedule|translate|rewrite|summari[sz]e|said|says|say|writes?|wrote|asked|told|due|deadline|update|fw|fwd|re|check|look|this|these|following|sentence|text|message|mail|e-?mail|paragraph|below|correct|fix|proofread|how|what|why|who|is|are|if)\b", Loose);

    // "new one: 3 Jan, 7pm, video call with my supervisor", 「再加一条：…」
    private static readonly Regex OnlyNew = new(@"^(?:(?:and|also|then|ok(?:ay)?)\s+)*(?:an?\s+)?(?:new|another|next|extra|one\s+more|this)(?:\s+(?:one|thing|entry|event|appointment|item|plan))?$|^(?:还有?|再|另外?|又|新)?(?:来|加|有|增|建|添)?(?:了)?[一1]?[条个件项]?(?:新的?)?(?:日程|安排|事情?)?$", Loose);

    private static readonly Regex PlaceLabel = new(@"(?<sep>[，,；;。.]\s*)(?:(?:上课|开会|见面|集合|考试)?(?:地点|地址|教室|考场)\s*(?:是|在)?|(?:the\s+)?(?:venue|location|place)\s*(?:is|will\s+be)?)\s*(?<c>[:：])?\s*(?<p>[^，,。；;:：\n]{2,40})(?=$|[，,。；;.])", Loose);

    private static readonly Regex PlaceBehindHour = new(@"(?<=\d\s*[ap]\.?m\.?|\d[:.]\d{2}|\b(?:noon|midnight)|[点分半刻整])\s+(?!(?:at|in|on|from|to|till|until|with|for|and|or)\b|[在到至和跟@])(?<p>[^，,。；;：:!?！？\n]{2,40}?)\s*[.。]?$", Loose);

    private static readonly Regex OnOrAt = new(@"^(?:on|at|by|this|next|the|从|在|\s)*$", Loose);

    /// <summary>"go for a walk in the evening tomorrow at 6" (12-25): the half of the day goes to the hour.</summary>
    private static readonly Regex HalfThenDay = new(@"\b(?<half>in\s+the\s+(?:morning|afternoon|evening))\s+(?<day>(?:on\s+)?(?:this\s+|next\s+)?(?:tomorrow|today|(?:mon|tues|wednes|thurs|fri|satur|sun)day))\s+(?<at>at\s+(?:1[0-2]|[1-9])(?:[:.][0-5]\d)?)(?![\d:]|\s*[ap]\.?m)", Loose);

    /// <summary>The sentence with its parts set apart the plain way. Only one line, and only when it says a day or an hour.</summary>
    public static string Plainly(string message, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > 200 || message.Contains('\n')) return message;
        var zh = message.Any(SearchTerms.IsCjk);
        var comma = zh ? "，" : ", ";
        bool Says(string t) => ImageEvents.DatesIn(t, today).Count > 0 || IntentFrame.DayOnly(t, today) is not null || IntentFrame.AllTimes(t).Count > 0;
        if (!Says(message)) return message;

        var said = HourBeforeDay.Replace(message, m => m.Groups["d"].Value + m.Groups["h"].Value);
        said = HalfThenDay.Replace(said, "${day} ${at} ${half}");
        said = Dash.Replace(said, m =>
        {
            var (left, right) = (m.Groups["l"].Value, m.Groups["r"].Value);
            var before = said[..(m.Index + left.Length)];
            var apart = NumberedName.IsMatch(before) || !(EndsInWhen.IsMatch(left) && StartsWithWhen.IsMatch(right));
            return apart ? left.TrimEnd('，', ',') + comma : m.Value;
        });
        said = InBrackets.Replace(said, m =>
        {
            var (inside, before, after) = (m.Groups["in"].Value, said[..m.Index], said[(m.Index + m.Length)..]);
            if (before.Trim().Length < 2 || !(PlaceInName.IsPlace(inside) || Says(inside) && !Says(before))) return m.Value;
            return comma + inside + (after.Length > 0 ? comma : string.Empty);
        });
        // "Group meeting Friday 3pm the library", 「小组会 周五下午三点 图书馆」: a place right behind the hour, and nothing after it
        said = PlaceBehindHour.Replace(said, m => PlaceInName.IsPlace(m.Groups["p"].Value) ? (zh ? "，在" : ", at ") + m.Groups["p"].Value.Trim() : m.Value);
        said = PlaceLabel.Replace(said, m => m.Groups["c"].Success || PlaceInName.IsPlace(m.Groups["p"].Value.Trim())
            ? comma + (zh ? "在" : "at ") + m.Groups["p"].Value.Trim() : m.Value);
        if (Label.Match(said) is { Success: true } label && label.Groups["a"].Value is var a && label.Groups["b"].Value is var b)
        {
            var bare = IntentFrame.WithoutDatesAndTimes(IntentFrame.WithoutDayOnly(a));
            if (Says(a) && OnOrAt.IsMatch(bare) || !Says(a) && !NoName.IsMatch(a) && !OnlyNew.IsMatch(a.Trim()) && Says(b) && StartsWithWhen.IsMatch(Regex.Replace(b, @"^(?:on|at|this|next|下个?|这个?|本)\s*", string.Empty, Loose))) said = a.Trim() + comma + b;
        }

        return said;
    }
}

/// <summary>Where a thing is, said inside its name: 「小组会在图书馆」, "dentist appointment at Block C", 「期中考试（讲堂B）」, "Group meeting @ the library".</summary>
public static class PlaceInName
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private const string Code = @"(?:DK|LT|BT|BK|TR)[A-Z]?\s?(?:\d{1,3}[A-Z]?|[A-Z])(?![A-Za-z0-9])";

    private const string ZhWord = @"(?:图书馆|自习室|讨论室|研讨室|教室|讲堂|课室|会议室|实验室|报告厅|礼堂|机房|活动室|体育馆|体育场|操场|[篮足排羽网]球场|球场|健身房|食堂|餐厅|饭店|酒店|咖啡[店馆厅]|奶茶店|书店|超市|商场|电影院|影院|剧院|医院|诊所|医务室|药房|银行|邮局|地铁站|火车站|高铁站|车站|机场|码头|公园|博物馆|美术馆|游泳池|泳池|宿舍|公寓|[学活服体商][一-鿿]{1,2}中心|办公室|教学楼|主楼|办公楼|实验楼|校门口|大厅|广场|工作室|线上|网上)";

    private const string Zh = @"(?:[^\s，,。（(）)去到等找买吃看打做写交开和跟与在]{0,6}?" + ZhWord + @"(?:的?" + ZhWord + @"){0,2}(?:\s?[A-Za-z0-9]{1,5}(?:[号室]|(?![A-Za-z0-9]))|[一二三四五六七八九十\d]{1,2}楼)?|" + Code + ")";

    /// <summary>Behind 在, an English room too: 「在Lab 2做实验」.</summary>
    private const string ZhAt = "(?:" + Zh + @"|(?:lab|room|block|hall|studio)\s?(?:\d{1,4}[A-Z]?|[A-Z])(?![A-Za-z0-9]))";

    private const string EnWord = @"(?:library|hall|room|lab|laboratory|caf[eé]|cafeteria|canteen|restaurant|gym|courts?|field|pool|stadium|office|block|building|campus|clinic|hospital|cent(?:re|er)|mall|station|airport|park|studio|theat(?:re|er)|cinema|auditorium|lobby|hostel|dorm|classroom|lounge|foyer|museum|church|mosque|temple|surau|masjid|perpustakaan|makmal|kafe|kafeteria|dewan|bilik)";

    // "Dewan Kuliah A", "Bilik Mesyuarat 2", "Perpustakaan Hamzah Sendut": the kind stands first in Malay
    private const string MsPlace = @"(?:dewan|bilik|makmal|perpustakaan|blok|kafe|kantin|pejabat|fakulti|pusat|padang|gelanggang|studio|surau|masjid|asrama|desasiswa|restoran|klinik|hospital)(?:\s+(?!(?:dengan|untuk|dan|pada|pukul|esok|hari)\b)[A-Za-z0-9'’&.-]+){1,3}(?![A-Za-z0-9])";

    private const string En = @"(?:(?:(?:the|our)\s+)?(?:(?!(?:at|in|on|to|with|for|and|or|of|by|from|the|my)\b)[A-Za-z0-9'’&.-]+\s+){0,3}?" + EnWord + @"(?:\s+(?:[A-Z]?\d{1,4}[A-Z]?|[A-Z]))?(?![A-Za-z0-9])|" + MsPlace + "|" + Code + @"|(?:my|our|his|her|their|[A-Za-z]{2,12}['’]s)\s+(?:place|house|home|flat|apartment)(?![A-Za-z])|(?:zoom|(?:ms\s+|microsoft\s+)?teams|webex|google\s+meet|starbucks|mcdonald['’]?s|kfc)(?![A-Za-z]))";

    private static readonly Regex Alone = new(@"^\s*(?:在|(?:at|in|@)\s+)?(?:" + Zh + "|" + En + @")\s*[。.]?\s*$", Loose);

    private static readonly Regex[] Forms =
    [
        new(@"^(?<n>.{2,}?)\s*[（(]\s*(?:在|(?:at|in|venue|location)\s*:?\s+|地点\s*[:：]?\s*)?(?<p>" + Zh + "|" + En + @")\s*[)）]$", Loose),
        new(@"^(?<n>.{2,}?)(?:\s+@\s*|\s*@\s+|(?<=[\u4e00-\u9fff])@|@(?=[\u4e00-\u9fff]))(?<p>[^@]{2,30})$", Loose),
        new(@"^(?<n>.{2,}?)\s*在\s*(?<p>" + ZhAt + ")$", Loose),
        new(@"^(?<n>.{3,}?)\s+(?:at|in)\s+(?<p>" + En + ")$", Loose),
        new(@"^在\s*(?<p>" + ZhAt + "(?:[和与、]" + Zh + @")?)\s*(?<n>[^\s的里旁边门].+)$", Loose),
        // 「和小陈在体育馆打羽毛球」: 和小陈打羽毛球, at 体育馆 (12-25)
        new(@"^(?<w>(?:(?:和|跟|与|陪|约|帮|带)[^\s在，,]{1,8}?|[^\s在，,]{2,6}?)(?<![实现存所自内外潜好正何]))在\s*(?<p>" + ZhAt + @")\s*(?<n>[^\s的里旁边门上下][\u4e00-\u9fffA-Za-z0-9]{1,14})$", Loose),
        new(@"^(?<n>[^\s]{2,12})\s+(?<p>" + Zh + ")$", RegexOptions.CultureInvariant),
        new(@"^(?<n>[A-Za-z].{2,}?)\s+(?<p>(?:DK|LT|BT|BK|TR)[A-Z]?\d{1,3}[A-Z]?)$", Loose),   // "database lecture lt1" (12-27)
        // 「讲堂B期中考试」 (3B, for 「12月15日上午十点到讲堂B期中考试」): a room with its letter or number, and a kind of event right behind it
        new(@"^(?<p>" + Code + @"|[\u4e00-\u9fff]{0,6}?(?:讲堂|教室|课室|会议室|实验室|机房|报告厅|考场)\s?(?![23]D|AI|VR|5G)[A-Za-z0-9]{1,5})\s*(?<n>[\u4e00-\u9fff]{0,6}(?:会|会议|考试|测验|小测|讲座|课|面试|答辩|活动|训练|讨论))$", Loose),
        // 「到图书馆小组会」, 「到讲堂B期中考试」: what stands there is no verb of what is done there (「到图书馆还书」 stays as it is)
        new(@"^到(?<p>" + Zh + @")(?<n>(?:[^\s，,。]{0,6}(?:会|会议|考试|测验|小测|讲座|课|球|面试|答辩|活动|训练|讨论|聚餐|晚餐|午餐)|看(?:牙医|牙|医生|病|电影)))$", RegexOptions.CultureInvariant),
    ];

    // "meet at the library", 「见面在图书馆」: without where there is no name left
    private static readonly Regex OnlyGoes = new(@"^(?:meet(?:ing)?|be|go(?:ing)?|come|wait|arrive|gather|stay|i|we|see\s+you|就|我|我们|见|见面|集合|等|约|定)$", Loose);

    // 「期中考试在」 when the room behind it was read already; not 实在, 现在, 存在
    private static readonly Regex LeftAt = new(@"(?<=\S{2})(?<![实现存所自内外潜好正何])在\s*$", RegexOptions.CultureInvariant);

    /// <summary>The name without the 在 that led to where it is.</summary>
    public static string Trimmed(string title) => LeftAt.Replace(title ?? string.Empty, string.Empty).TrimEnd();

    /// <summary>The words are a place and nothing else ("the library", 「讲堂B」, 「校医院」).</summary>
    public static bool IsPlace(string text) => text is { Length: > 1 and <= 40 } && Alone.IsMatch(text);

    /// <summary>The name without where it is, and where; no place when the name has none.</summary>
    public static (string Title, string? Place) Split(string title)
    {
        var t = (title ?? string.Empty).Trim();
        if (t.Length is < 4 or > 80) return (title ?? string.Empty, null);
        foreach (var form in Forms)
            if (form.Match(t) is { Success: true } m && (m.Groups["w"].Value + m.Groups["n"].Value).Trim(' ', '，', ',', '-', '–') is { Length: >= 2 } name && !OnlyGoes.IsMatch(name)
                && (!IsPlace(name) || Regex.IsMatch(name, "^(?:lab|gym|pool)$", Loose) && m.Groups["p"].Value.Any(char.IsAsciiDigit)))   // "lab in Lab 2"
                return (name, Regex.Replace(m.Groups["p"].Value.Trim(), @"^the\s+", string.Empty, Loose));
        return (title!, null);
    }
}
