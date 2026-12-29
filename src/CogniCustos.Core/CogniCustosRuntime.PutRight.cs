using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-26: a day or an hour put right without a word of change ("midterm -> 9:00", "the repair more like 18:15", "shift not on the 29th but on saturday", 「统计下午3点才对」, 「野餐时间不对，下午2点开始」, 「西班牙语改前一天」),
/// and other short ways of saying what the rules know in plain words. The rules took the whole sentence for the name of something new. A sentence is written as "move … to …" only when exactly one
/// thing of the calendar or the tasks is meant and what is left is nothing but a day or an hour.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string PrOneWhenEn = @"(?:(?:on|at|to|by)\s+)?(?:(?:next|this|the)\s+)*(?:(?:mon|tues?|weds?|thurs?|thu|fri|sat|sun)(?:day|nesday|rsday|sday|urday)?|today|tomorrow|tonight|noon|midnight|\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d{1,2}(?:st|nd|rd|th)?|\d{1,2}(?:st|nd|rd|th)|\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m)?|(?:half|quarter)\s+(?:past|to)\s+\w+)(?:\s+(?:in\s+the\s+)?(?:morning|afternoon|evening|night))?";
    private const string PrWEn = "(?<w>" + PrOneWhenEn + @"(?:[,\s]+" + PrOneWhenEn + ")?)";
    private const string PrLeadEn = @"^\W*(?:(?:oh|hey|so|ok(?:ay)?|yo|um+|hmm+|and|also|btw|sorry|wait|no|well|the|my|our|actually|now|yes|yeah)[,\s]+)*";
    private const string PrXEn = @"(?<x>[a-z][^,;:?!.]{1,40}?)";
    private const string PrNotEn = @"(?:\s*,?\s*(?:and\s+)?not\s+[^,]{1,20})?";
    private const string PrLeadZh = @"^(?:对了|哦|啊|那么?|还有|另外|不好意思|抱歉|[，,\s])*(?:那|这)?(?:个|节|场|次|门|堂)?";
    private const string PrXZh = @"(?<x>[^，,。；;？?！!：:]{2,14}?)";
    private const string PrWZh = @"(?<w>(?:下?下?(?:周|星期|礼拜)|今|明|大?后天|\d|[一二两三四五六七八九十]+[点月号日]|上午|早上|早|中午|下午|傍晚|晚上|晚|下个?月)[^，,。；;？?！!]{1,13}?)";

    private static readonly Regex[] PrMovesEn =
    [
        new(PrLeadEn + PrXEn + @"\s+(?:should|needs?\s+to|is\s+supposed\s+to|ought\s+to)\s+(?:say|be|read|show|start|begin)\s+" + PrWEn + PrNotEn + @"\W*$", Loose),
        new(PrLeadEn + PrXEn + @"\s+(?:(?:is|at|on)\s+)?" + PrWEn + @"\s*,?\s+(?:actually|instead|rather|after\s+all|sorry|i\s+mean|not\s+" + PrOneWhenEn + @")\W*$", Loose),
        new(PrLeadEn + PrXEn + @"\s*(?:->|=>|→)\s*" + PrWEn + @"\W*$", Loose),
        new(PrLeadEn + PrXEn + @"\s+(?:(?:is|starts?|will\s+be|should\s+be|it['’]?s)\s+)?(?:more\s+like|rather|only|actually|really)\s+" + PrWEn + PrNotEn + @"\W*$", Loose),
        new(PrLeadEn + PrXEn + @"\s+(?:(?:is|are|will\s+be)\s+(?:happening|taking\s+place|held|going\s+to\s+be|gonna\s+be)|is|starts?)\s+" + PrWEn + @"\s+now\W*$", Loose),
        new(@"^\W*(?:(?:so|ok(?:ay)?|and|oh)[,\s]+)*now\s+(?:the\s+|my\s+|our\s+)?" + PrXEn + @"\s+(?:is|starts?)\s+" + PrWEn + @"\W*$", Loose),
        new(PrLeadEn + @"new\s+(?:deadline|due\s+date|date|time|day|hour)\s+(?:for|of)\s+(?:the\s+|my\s+|our\s+)?" + PrXEn + @"\s*(?::|,|\s+is\s+|=)\s*" + PrWEn + @"\W*$", Loose),
        new(PrLeadEn + PrXEn + @"\s+(?:is\s+|starts?\s+)?not\s+" + PrOneWhenEn + @"\s*,?\s*but\s+" + PrWEn + @"\W*$", Loose),
        new(@"^\W*(?:(?:oh|hey|so|yo|wait|no|sorry|actually)[,\s]+)*(?:it['’]?s|it\s+is)\s+" + PrWEn + @"\s+for\s+(?:the\s+|my\s+|our\s+)?" + PrXEn + PrNotEn + @"\W*$", Loose),
        new(PrLeadEn + @"(?:wrong|not\s+the\s+right)\s+(?:day|date|time|hour)\s+for\s+(?:the\s+|my\s+|our\s+)?" + PrXEn + @"\s*[,:.]\s*(?:(?:it['’]?s|it\s+is|it\s+should\s+be|should\s+be)\s+)?" + PrWEn + @"\W*$", Loose),
        new(PrLeadEn + PrXEn + @"\s+(?:goes|moves|(?:(?:has|got|was|is|been)\s+)*(?:moved|moving|pushed|shifted|rescheduled|changed|switched))\s+(?:back\s+|forward\s+)?to\s+(?:" + PrOneWhenEn + @"\s*,?\s*(?:that['’]?s|which\s+is|i\s+mean|meaning)\s+)?" + PrWEn + @"\W*$", Loose),
        new(PrLeadEn + PrOneWhenEn + @"\s+(?:is|are|was)\s+(?:bad|no\s+good|not\s+good|impossible|too\s+busy|taken|full|wrong)\s+for\s+(?:the\s+|my\s+|our\s+)?" + PrXEn + @"\s*[,.;]?\s*(?:so\s+)?(?:make\s+it|let['’]?s\s+(?:say|do|make\s+it)|how\s+about|better|rather|move\s+it\s+to|do)\s+" + PrWEn + @"\W*$", Loose),
        new(PrLeadEn + PrXEn + @"\s+(?:doesn['’]?t|does\s+not|won['’]?t|can['’]?t|cannot)\s+(?:work|be|happen|go)\s+" + PrOneWhenEn + @"\s*[,.;]\s*(?:so\s+)?(?:make\s+it|let['’]?s\s+(?:say|do|make\s+it)|how\s+about|better|rather|move\s+it\s+to|do)\s+" + PrWEn + @"\W*$", Loose),
        new(@"^.{0,60}?\bwe\s+(?:said|agreed\s+on|settled\s+on|picked|chose)\s+" + PrWEn + @"\s+for\s+(?:the\s+|my\s+|our\s+)?" + PrXEn + @"\W*$", Loose),
    ];

    private static readonly Regex[] PrMovesZh =
    [
        new(PrLeadZh + PrXZh + @"(?:的?(?:时间|日期|日子))?其实(?:应该)?(?:是|在|改到|定在)?" + PrWZh + "(?:开始|开|才对)?(?:吧|啊|的|哦)?$", RegexOptions.CultureInvariant),
        new(PrLeadZh + PrXZh + @"(?:被|给)?(?:排|挪|调|改|移|换|推)(?:到|在)" + PrWZh + "去了$", RegexOptions.CultureInvariant),
        new(PrLeadZh + PrXZh + @"\s*(?:->|=>|→)\s*" + PrWZh + "$", RegexOptions.CultureInvariant),
        new(PrLeadZh + PrXZh + @"(?:的?(?:时间|日期|日子|截止(?:日期)?))?(?:应该|该)?(?:是|在)?" + PrWZh + "才对$", RegexOptions.CultureInvariant),
        new(PrLeadZh + PrXZh + @"(?:的?(?:时间|日期|日子|截止(?:日期)?|那天))?(?:我们?)?(?:写|记|说|搞|弄|看|排|填)(?:错|反)了?[，,。\s]*(?:应该|其实|原来)*(?:是|在|改到|改成)?" + PrWZh + "(?:开始|开|才对)?(?:吧|啊|的)?$", RegexOptions.CultureInvariant),
        new(PrLeadZh + PrXZh + @"(?:的?(?:时间|日期|日子))?不对[，,。\s]*(?:应该|其实|原来)*(?:是|在)?" + PrWZh + "(?:开始|开|才对)?(?:吧|啊|的)?$", RegexOptions.CultureInvariant),
        new(PrLeadZh + PrXZh + @"就(?:定?在|放在|定)?" + PrWZh + "(?:吧|好了)$", RegexOptions.CultureInvariant),
    ];

    private static readonly Regex
        PrPostEn = new(PrLeadEn + PrXEn + @"\s+(?:(?:was|is|got|has\s+been|were)\s+)?(?<v>postponed|delayed|pushed\s+back|moved\s+back|put\s+back|brought\s+forward|moved\s+up|moved\s+forward)\s+(?:by\s+)?(?<n>(?:an?|one|two|three|four|five|six|seven|\d{1,3}|half\s+an)\s+(?:days?|weeks?|hours?|minutes?|mins?))\W*$", Loose),
        PrDayByDayZh = new(PrLeadZh + PrXZh + @"(?:提|改|放|挪|换)(?:到|在|成)?(?<d>前一|后一|第二|上一|下一)天$", RegexOptions.CultureInvariant),
        PrCallZh = new(PrLeadZh + PrXZh + @"(?:以后)?就?(?:都)?(?:应该|该|改)?叫(?!上|来|着|醒|人|他|她|我|大家|车|外卖|停|号)(?:做|成)?(?<n>[^，,。？?！!吗什么]{2,14}?)(?:吧|了|哦|啊)?$", RegexOptions.CultureInvariant),
        PrWeekZh = new(PrLeadZh + PrXZh + @"(?:以后)?(?:每(?:周|个?星期|个?礼拜)都?有|(?:设|弄|改|变|调)(?:成|为)每(?:周|个?星期|个?礼拜)(?:一次|都有|重复)?)(?:吧|了|哦)?$", RegexOptions.CultureInvariant),
        PrCannotZh = new(@"^(?:对了|哦|那|[，,\s])*(?:我)?(?<a>[^，,。？?]{2,8}?)(?:我)?(?:去不了|来不了|赶不上|参加不了|没空去?|不能去)(?:那|这)?(?:个|节|场|次)?(?<x>[^，,。？?]{2,12}?)[，,。\s]+(?:能不能|可不可以|要不)?(?:改)?" + PrWZh + "(?:可以|行|吧|有空|方便)?$", RegexOptions.CultureInvariant),
        PrNotThenZh = new(PrLeadZh + PrXZh + @"(?:不能|不可以|别)(?:放|排|安排|定|在)+(?<a>[^，,。？?]{2,8}?)[，,。\s]+(?:[^，,。]{2,12}[，,。]\s*)?" + PrWZh + "吧$", RegexOptions.CultureInvariant),
        PrMayMoveZh = new(PrLeadZh + PrXZh + @"(?:能不能|可不可以|能否|可以)(?:换|改|挪|移|调)(?:成|到|为|至|在)?" + PrWZh + @"(?:吗|呢|啊)?[？?\s]*$", RegexOptions.CultureInvariant),
        PrHeldAtZh = new(PrLeadZh + PrXZh + @"(?:是|改)?(?:在|去)(?<p>[^，,。？?哪]{1,14}?(?:室|楼|馆|厅|堂|中心|校区|操场|机房|食堂|层|座|店|吧|公园|门口|线上|网上))(?:考|上课|上|开会|开|见面|见|碰头|集合|举行|进行)(?:哦|啊|的|了)?$", RegexOptions.CultureInvariant),
        PrOrZh = new(PrLeadZh + PrXZh + @"(?:是|要)?(?:去|在|到)?(?:[^，,。？?]{1,8}?)还是(?:是|要|去|在|到)?(?:线上|线下|网上|学校|校外|校内|家里?|公司|宿舍|图书馆)(?:上课|上|开会|开|考|见)?(?:呢|啊)?[？?\s]*$", RegexOptions.CultureInvariant),
        PrOrEn = new(@"^\W*(?:(?:so|and|hey)[,\s]+)*is\s+(?:the\s+|my\s+|our\s+)?" + PrXEn + @"\s+(?:on\s+campus|in\s+person|at\s+(?:school|uni|home)|online|on\s+zoom)\s+or\s+(?:on\s+campus|in\s+person|at\s+(?:school|uni|home)|online|on\s+zoom)\W*$", Loose),
        PrTickZh = new(PrLeadZh + PrXZh + @"\s*[：:]\s*(?:完成了?|做完了?|搞定了?|已完成|交了|写完了?|弄完了?)$", RegexOptions.CultureInvariant),
        PrTickEn = new(PrLeadEn + PrXEn + @"\s*[:=-]\s*(?:done|finished|complete[d]?|submitted|handed\s+in|sent)\W*$", Loose),
        PrMustZh = new(@"^(?:对了|那|哦|[，,\s])*我?(?:可|千万|一定)?(?:不能|别|不可以|不要)忘(?:了|记)?(?:要|去)?(?<x>[^，,。？?！!]{2,24})(?:啊|哦)?$", RegexOptions.CultureInvariant),
        PrMustEn = new(@"^\W*(?:(?:oh|and|also|so)[,\s]+)*i\s+(?:must\s+not|mustn['’]?t|can['’]?t|cannot|should\s+not|shouldn['’]?t|better\s+not)\s+forget\s+(?:to\s+)?(?<x>[^?\n]{4,60})$", Loose),
        PrOpenZh = new(@"^(?=.*(?:活|事|任务|作业|东西|没[做弄交完]|要[做弄]))(?:那|所以|[，,\s])*我?(?:现在)?还(?:剩|有)(?:下)?(?:多少|几个|几件|几样|哪些|什么)(?:活|事情?|任务|作业|东西)?(?:没做|没弄|没交|要做|要弄|没完成|没做完)?(?:的)?(?:了|呢|啊)?[？?\s]*$", RegexOptions.CultureInvariant),
        PrToDoEn = new(@"^\W*(?:to[-\s]?do|todo|task|new\s+task|new\s+to-?do|next\s+one|next\s+up)\s*:\s*(?:to\s+)?(?<x>[^\n]{4,80})$", Loose),
        PrToDoZh = new(@"^(?:下一?个|下一件|还有一个|再来一个|待办|新任务)\s*[：:]\s*(?<x>[^\n]{3,50})$", RegexOptions.CultureInvariant),
        PrBothEn = new(@"^\W*(?:(?:please|pls|i\s+(?:need|have)\s+to)\s+)?(?<a>[a-z][^,;?!]{4,60}?)\s+and\s+(?<b>[a-z][^,;?!]{4,60}?)\s*,?\s*both\s+(?:are\s+)?(?:due\s+)?(?:by|before|due|on|for)\s+(?<d>[^,;?!]{3,20})$", Loose),
        PrBothZh = new(@"^(?:我)?(?:要|得|需要)?(?<a>[^，,。？?和]{2,16})和(?<b>[^，,。？?]{2,16}?)[，,]?(?:都|两个都|两件都)(?:要|得|是)?(?:在)?(?<d>[^，,。？?]{2,10}?)(?:之前|以前|前|截止)(?:弄|做|交|完成|搞)?(?:完|好|定)?$", RegexOptions.CultureInvariant),
        PrDuesZh = new(@"^(?:有|还有|我有)?(?:[一两二三四五六]个)?(?:ddl|DDL|截止|要交的|作业|任务|due)\s*[：:]\s*(?<l>[^。？?]{6,90})$", RegexOptions.CultureInvariant),
        PrNextToEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|and)[,\s]+)*write\s+[""“'‘](?<n>[^""”'’\n]{2,60})[""”'’]\s+(?:next\s+to|on|under|beside|at|by|in)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,;?!]{2,40}?)(?:\s+(?:ok(?:ay)?|please|pls))?\W*$", Loose),
        PrFreeThatEn = new(@"^\W*(?:(?:oh|so|but|hey)[,\s]+)*(?:mon|tues?|weds?|thurs?|thu|fri|sat|sun)[a-z]*\s+is\s+(?<h>[^,?]{4,24}?)\s*,\s*(?:so\s+)?(?:am\s+i|are\s+we)\s+(?:free|off|busy)\W*$", Loose),
        PrFreeThatZh = new(@"^(?:那|对了|[，,\s])*(?:下?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}[日号])(?:就)?是(?<h>[^，,？?]{2,8}?)[，,]\s*(?:那天|当天)?我?(?:有空|没事|闲着?|空着?|放假|有没有空|有事)(?:的)?(?:吧|吗|么|是吧|对吧)?[？?\s]*$", RegexOptions.CultureInvariant),
        PrDayOfZh = new(@"^(?:那|对了|[，,\s])*(?<h>[^，,？?]{2,8}?)(?:那天)?(?:就)?是(?:下?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}[日号])[，,]\s*(?:那天|当天)?我?(?:有空|没事|闲着?|空着?|放假|有没有空|有事)(?:的)?(?:吧|吗|么|是吧|对吧)?[？?\s]*$", RegexOptions.CultureInvariant);

    private bool PrOnlyWhenZh(string w) => (OneDay(w) is not null || SaysDay(w) || HourSaid.IsMatch(w)) && OwnWords(Regex.Replace(w, "[\\d一二三四五六七八九十]+[号日月]", string.Empty), true).Length == 0;

    /// <summary>The first day from today on with nothing of the calendar in that part of it, a part of today that is nearly over left out.</summary>
    private async Task<DateTime?> NextFreeAsync(string part, bool noWeekend, CancellationToken ct)
    {
        var (now, today) = (FrameClock(), FrameClock().Date);
        var (from, to) = part switch { "morning" => ("08:00", "12:00"), "afternoon" => ("12:00", "18:00"), "evening" or "night" => ("18:00", "22:00"), _ => ("08:00", "22:00") };
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var entries = await Schedule.ListRangeAsync(Iso(today), Iso(today.AddDays(30)), ct).ConfigureAwait(false);
        var waiting = CalendarWaiting.Items(Gate.Pending(), DateOnly.FromDateTime(today), DateOnly.FromDateTime(today.AddDays(30))).Where(w => w.Kind != "task").ToList();
        for (var d = 0; d <= 30; d++)
        {
            var day = today.AddDays(d);
            if (noWeekend && day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            if (d == 0 && (part == "day" || string.CompareOrdinal(now.AddHours(1).ToString("HH:mm", CultureInfo.InvariantCulture), to) >= 0)) continue;
            bool In(string? start, string? end) => string.IsNullOrEmpty(start) || string.CompareOrdinal(start, to) < 0 && string.CompareOrdinal(string.IsNullOrEmpty(end) ? start : end, from) > 0;
            if (!entries.Any(b => b.Date == Iso(day) && In(b.Start, b.End)) && !waiting.Any(w => w.Day == DateOnly.FromDateTime(day) && In(w.Start?.ToString("HH:mm", CultureInfo.InvariantCulture), w.End?.ToString("HH:mm", CultureInfo.InvariantCulture)))) return day;
        }

        return null;
    }

    // different words for the same kind of thing
    private static readonly string[][] Kin =
    [
        ["火车", "高铁", "动车", "列车"], ["驾校", "练车", "学车"], ["跑步", "晨跑", "夜跑", "慢跑"], ["踢球", "足球"], ["疫苗", "打针", "接种"], ["看片", "电影"], ["理发", "剪头发", "剪发", "理个发", "剪头", "剪个头"], ["上班", "打工", "兼职", "值班"], ["桌游", "狼人杀"], ["快递", "包裹"], ["幻灯片", "ppt", "PPT"],
        ["车检", "验车", "年检"], ["通话", "电话"], ["体检", "检查身体"], ["口试", "面试"], ["train", "railway"], ["driving", "driving lesson"], ["run", "running", "jog"], ["football", "soccer"], ["jab", "vaccine", "vaccination", "shot"], ["movies", "movie", "film", "cinema"], ["haircut", "barber"],
        ["game", "games"], ["check-up", "checkup", "physical"], ["parcel", "package"], ["slides", "presentation", "ppt"], ["stats", "statistics"], ["training", "practice"], ["训练", "练习"], ["chem", "chemistry", "chm"], ["bio", "biology"], ["maths", "math", "mathematics"], ["phys", "physics"], ["econ", "economics"], ["psych", "psychology"],
        ["micro", "microbiology", "microeconomics"], ["bike", "bicycle"], ["flat", "apartment"], ["registration", "register"], ["gp", "doctor"], ["gym", "workout"], ["insurance", "policy"],
    ];

    /// <summary>「火车到早上11点半结束吧」 with 「去苏州的高铁」 in the calendar: the sentence with the name that stands there; null when a thing is named already, when it is something new, or when more than one fits.</summary>
    private async Task<string?> KinnedAsync(string said, bool english, CancellationToken ct)
    {
        if (said.Length > 90 || !(AsksByForm(said) || ChangeAsked.IsMatch(said) || AsksToDelete(said) || MeantJustDone.IsMatch(said) || KinTicks.IsMatch(said) || KinStarts.IsMatch(said) || PutsRight.IsMatch(said) || said.EndsWith('吧')) || RkPutsDown.IsMatch(said)) return null;
        var names = (await NamesThereAsync(ct).ConfigureAwait(false)).Where(n => n.Length > 1).ToList();
        if (names.Count == 0 || SaidWhole(said, names).Count > 0 || names.Any(n => SaidIn(said, n))) return null;
        var fits = Kin.SelectMany(k => k.Where(w => KinSaid(said, w)).Select(w => (Word: w, Names: names.Where(n => k.Any(o => KinHas(n, o))).ToList()))).Where(k => k.Names.Count > 0).ToList();
        if (fits.Count == 0 || fits.SelectMany(f => f.Names).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is not [var name] || fits.OrderByDescending(f => f.Word.Length).First().Word is not { } word) return null;
        return english ? Regex.Replace(said, $@"(?<![A-Za-z])(?:the\s+|my\s+|our\s+)?{Regex.Escape(word)}(?![a-z])", name, RegexOptions.IgnoreCase) : said.Replace(word, name, StringComparison.Ordinal);
    }

    private static readonly Regex KinStarts = new(@"^\W*(?:the\s+|my\s+|our\s+)?[a-z]+\s+(?:now\s+)?(?:starts?|begins?|ends?)\s+(?:now\s+)?at\s+\S+(?:\s*[ap]m)?\W*$|^[^，,。？?]{2,6}(?:改)?(?:从)?[^，,。？?]{2,8}(?:开始|结束)了?\W*$", Loose);

    private static readonly Regex KinTicks = new(@"勾|划掉|打钩|\b(?:tick|check|cross)\b", Loose);

    private static bool KinHas(string text, string word) => word.Any(SearchTerms.IsCjk) ? text.Contains(word, StringComparison.Ordinal) : Regex.IsMatch(text, $@"(?<![A-Za-z]){Regex.Escape(word)}(?![a-z])", RegexOptions.IgnoreCase);

    /// <summary>The sentence has another everyday word for the kind of thing the name is.</summary>
    internal static bool Kindred(string said, string name) => Kin.Any(k => k.Any(w => KinSaid(said, w)) && k.Any(w => KinHas(name, w)));

    /// <summary>「练习」 behind another noun (「地图练习」) is the name of something else.</summary>
    private static bool KinSaid(string said, string word) => KinHas(said, word) && (word is not ("练习" or "训练") || KinAlone.IsMatch(said));

    private static readonly Regex KinAlone = new(@"(?:^|[^\u4e00-\u9fff]|[的把将个次场去有没天点半分和跟与给让到周日一二三四五六])(?:练习|训练)", RegexOptions.CultureInvariant);

    private static readonly Regex
        PrTradesEn = new(@"^\W*(?:(?:so|ok(?:ay)?|and|let|have)[,\s]+)*(?:the\s+|my\s+|our\s+)?(?<a>[a-z][^,?]{1,40}?)\s+(?:and\s+(?:the\s+|my\s+|our\s+)?(?<b>[a-z][^,?]{1,40}?)\s+)?(?:should\s+|can\s+|to\s+)?(?:trades?|swaps?|switch(?:es)?|exchanges?|changes?)\s+(?:places?|times?|slots?|days?|spots?)(?:\s+with\s+(?:the\s+|my\s+|our\s+)?(?<b>[a-z][^,?]{1,40}?))?\W*$", Loose),
        PrTradesZh = new(@"^(?:那|就|把|让|[，,\s])*(?<a>[^，,。？?]{2,14}?)(?:和|跟|与|同)(?<b>[^，,。？?]{2,14}?)(?:的时间|的日子)?(?:互相|相互)?(?:换个?(?:时间|日子|位置|顺序)|换换|换下|调个个?儿?|掉个个?儿?)(?:吧|一下)?$|^(?:那|就|让|[，,\s])*(?<a>[^，,。？?]{2,14}?)用(?<b>[^，,。？?]{2,14}?)的?(?:时间|时段|位置)?[，,\s]*\k<b>用\k<a>的?(?:时间|时段|位置)?(?:吧)?$", RegexOptions.CultureInvariant),
        PrPlaceNoteEn = new(PrLeadEn + PrXEn + @"\s+(?:is|will\s+be|happens)\s+(?:at|in|on)\s+(?<p>[^,;?!]{2,40}?)\s*[,;.]\s*(?:so\s+|please\s+|pls\s+)?(?:write|note|put|save|add|jot)\s+(?:it|that|this)\s*(?:down|in|there)?\W*$", Loose),
        PrPlaceNoteZh = new(PrLeadZh + PrXZh + @"(?:这次)?(?:是|改)?在(?<p>[^，,。？?]{2,16}?)[，,\s]+(?:帮我)?(?:记一?下(?:来)?|写上|备注一下|标一下|写进去|记上|写一下)(?:吧|哦)?$", RegexOptions.CultureInvariant),
        PrWhenBeAt = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey|wait)[,\s]+)*(?:when\s+(?:do|should|must)\s+i\s+(?:(?:need|have)\s+to\s+)?(?:be|go|show\s+up|turn\s+up)\s+(?:at|to|in|for)|(?:have\s+you\s+)?got\s+the\s+(?:time|day|date)\s+(?:for|of)|what['’]?s\s+the\s+(?:time|hour)\s+(?:for|of))\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,?]{3,40}?)\W*$", Loose),
        PrFreeBeforeZh = new(@"^(?:那|在那|在这|这|[，,\s])*之前(?:我)?(?:还)?(?:有空|有时间|有没有空|空着|闲)(?:吗|么|没)?[？?\s]*$", RegexOptions.CultureInvariant),
        PrNoSeatZh = new(@"^(?:那|[，,\s])*(?<x>[^，,。？?]{2,12}?)(?:那天|那边)?(?:订|约|抢|排)不(?:到|上)[^，,。？?]{0,10}[，,\s]*(?:那|就|还是|[，,\s])*(?:换|改|挪)(?:到|成|在)?(?<n>(?:早上|上午|中午|下午|晚上)?[一二两三四五六七八九十\d]{1,3}(?:点(?:半|[一三]刻|[一二三四五十\d]{1,3}分?)?|[:：]\d{2}))(?:吧|了|好了|算了)?\W*$", RegexOptions.CultureInvariant),
        PrBusyFirstZh = new(@"^(?<why>[^，,。；;？?]{1,14}?(?:要?考试|有(?:事|考试|课|面试)|来不了|去不了|没空|生病了?|病了|感冒了?|出差|请假|加班|不在|要上课)(?:了)?)[，,\s]+(?:所以|那|就)?(?<c>[^。？?]{4,40})$", RegexOptions.CultureInvariant),
        PrBusyFirstEn = new(@"^(?<why>(?!i\b|the\s|my\s)[a-z][^,;.?]{1,40}?\b(?:has|have|got)\s+(?:an?\s+|another\s+)?(?:exam|test|quiz|shift|class|lab|interview|appointment|meeting)\b[^,;.?]{0,20})[,;.\s]+(?:so\s+|can\s+you\s+|please\s+|pls\s+)*(?<c>[^?]{8,70})$", Loose),
        PrKindHead = new(@"^(?:(?:please|pls|can\s+(?:we|you)|let['’]?s)\s+)*(?:move|push|shift|put|bring|change)\s+(?:the\s+|our\s+|my\s+)?(?:meeting|exam|class|lecture|report)\s+", Loose),
        PrKindHeadZh = new(@"^(?:把|将)?(?:那个|这个)?(?:会议?|考试|课|作业|报告)", RegexOptions.CultureInvariant),
        PrMakeItEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?:will|can|would|could|do)\s+i\s+(?:still\s+)?(?:make\s+it|get|have\s+(?:enough\s+)?time\s+to\s+get)\s+(?:in\s+time\s+)?from\s+(?:the\s+|my\s+)?(?<a>[^,?]{2,30}?)\s+to\s+(?:the\s+|my\s+)?(?<b>[^,?]{2,30}?)(?:\s+(?:in|on)\s+time)?\W*$", Loose),
        PrMakeItZh = new(@"^(?:那|我|[，,\s])*(?<a>[^，,。？?]{2,12}?)(?:完|结束)(?:了|以后|之后)?(?:还)?(?:赶得上|赶得及|来得及)(?:去|上|赶)?(?<b>[^，,。？?]{2,12}?)(?:吗|么|不|吧)?\W*$", RegexOptions.CultureInvariant),
        PrGoingToEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?:(?:does|would|will|is\s+there\s+any(?:thing)?)\s+|any\s+(?:conflicts?|clash(?:es)?|overlaps?)\s+with\s+)(?:the\s+|my\s+)?(?<x>[^,?]{2,30}?)\s+(?:heading|going|moving|moved|shifted|being\s+moved)\s+to\s+(?<w>[^,?]{3,30}?)(?:\s+(?:clash|conflict|overlap)\s+with\s+(?:anything|something)(?:\s+else)?)?\W*$", Loose),
        PrTimeForEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*how\s+much\s+time\s+(?:(?:do\s+i|have\s+i|is\s+there|i)\s+)?(?:still\s+)?(?:have|got|left)?(?:\s+left)?\s+(?<p>for|until|till|before)\s+(?:the\s+|my\s+)?(?<x>[^,?]{3,40}?)\W*$", Loose),
        PrAnyEventsEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?:(?:are\s+there|do\s+i\s+have|have\s+i\s+got|got)\s+)?any\s+(?:events?|plans?|entries|things?|stuff)(?:\s+(?:planned|scheduled|in\s+my\s+calendar))?\s+(?<w>(?:on|for|this|next|tomorrow|today|tonight|in|after|before|around)\b.{0,30}?)\W*$", Loose),
        PrAddEventEn = new(@"^\W*(?:(?:ok(?:ay)?|so|and|please|pls|can\s+you|could\s+you|also|oh)[,\s]+)*(?:add|put\s+in|schedule|plan)\s+(?:an?\s+|another\s+)?(?<x>(?:[a-z]+\s+){0,2}(?:call|meeting|dinner|lunch|breakfast|brunch|supper|coffee|drinks|appointment|interview|class|lesson|catch[-\s]?up|session|visit|chat|date)\s+with\s+(?:my\s+|the\s+)?[a-z][^,;?!:]{1,30}?)\W*$", Loose),
        PrAddEventZh = new(@"^(?:那|再|也|请|麻烦|帮我|[，,\s])*(?:加|添|记|安排)(?:一?个|一?场|一?顿|一?次)(?<x>(?:和|跟|与|同)[^，,。？?]{1,8}?的?(?:会议?|课|饭|电话|聚餐|约会|面试|见面|通话|晚饭|午饭|咖啡))(?:吧|哦)?$", RegexOptions.CultureInvariant),
        PrFirstToDoEn = new(@"^\W*(?:(?:so|ok(?:ay)?|hey|and)[,\s]+)*(?:first(?:\s+of\s+all|ly|\s+up)?[,\s]+what\s+(?:do\s+i|should\s+i|must\s+i)\s+(?:(?:need|have|got)\s+to\s+)?do|i\s+wonder\s+what['’]?s\s+first|what['’]?s\s+the\s+first\s+thing\s+i\s+(?:gotta|need\s+to|have\s+to|should|must)\s+do)\W*$", Loose),
        PrKnowPlansEn = new(@"^\W*(?:(?:so|ok(?:ay)?|hey|and)[,\s]+)*(?:i\s+(?:need|want|would\s+like|wanna|like)\s+(?:to\s+)?(?:know|see|check|hear)|tell\s+me|let\s+me\s+(?:know|see)|show\s+me)\s+(?:about\s+)?(?:my\s+|the\s+|our\s+)?(?:plans?|schedule|calendar|agenda)\s+(?<w>(?:after|before|on|for|from|around)\s+.{3,40}?)\W*$", Loose),
        PrDaysBeforeZh = new(@"^(?:那|对了|还有|[，,\s])*提前(?<n>[一两二三四五六七]|\d)天[，,\s]*我(?:还)?(?:得|要|需要|想|必须|应该)(?:先)?(?<x>[^，,。？?]{2,20}?)(?:[，,\s]+(?:帮我|给我)?(?:记一?下|记上|记着|写上|加上|别忘了|提醒我|提醒一下)(?:哦|啊|吧)?)?$", RegexOptions.CultureInvariant),
        PrAsksMeZh = new(@"^(?<w>(?!(?:老师|教授|导师|妈妈?|爸爸?|医生|领导|老板|学校|系里))[\u4e00-\u9fff]{1,4}?)(?:喊|约|拉|叫|请|邀)(?:了|上)?我(?:一起|一块)?(?<r>.{4,60})$", RegexOptions.CultureInvariant),
        PrDoesZh = new("(?:去)?(?:吃|喝|看(?!牙|病|医生)|打(?!电话|印|扫|针)|玩|逛|唱|爬|游泳|跑步|聚|滑|钓|露营|踢)", RegexOptions.CultureInvariant),
        PrNothingEn = new(@"^(?:(?:so|ok(?:ay)?|then|and|wait)[,\s]+)*(?:(?:there['’]?s|there\s+is|i\s+have|i['’]?ve\s+got)\s+)?(?:nothing|no\s+(?:tasks?|deadlines?|homework))\s+(?:else\s+|more\s+)?(?:is\s+)?(?<p>due(?:\s+(?:on|by))?|on|planned\s+(?:for|on))\s+(?<d>[^,.?!]{3,24})\??$", Loose),
        PrNothingZh = new(@"^(?:那么?|所以|这么说|[，,\s])*(?<d>[^，,。？?没]{2,8}?)(?:就)?(?:没有?|没啥|没什么)(?<p>要?交的?|截止的?|任务|安排|事)(?:东西|事)?了?(?:吧|对吧|是吧)?$", RegexOptions.CultureInvariant),
        PrLooksEn = new(@"^(?:so\s+|and\s+)?(?:what\s+(?:does|do)|how\s+(?:does|do|is))\s+(?:my\s+)?(?<d>[^,.?!]{3,20}?)\s+(?:look(?:ing)?(?:\s+like)?)\s+(?<w>after|before|from)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon|lunch)\??$", Loose),
        PrNotDoingEn = new(@"^(?:i\s*['’]?a?m\s+not\s+(?:doing|writing|handing\s+in|submitting)|i\s+(?:don['’]?t|dont|do\s+not|no\s+longer)\s+(?:have\s+to|need\s+to)\s+(?:do|write|hand\s+in|submit))\s+(?:the\s+|my\s+)?(?<x>[^,.?!]{3,40}?)(?:\s+(?:anymore|any\s+more|any\s+longer|now))?(?:[,.].*)?$", Loose),
        PrNotDoingZh = new(@"^(?<x>[^，,。？?]{2,16}?)(?:我|现在|已经)?(?:不(?:用|需要)?(?:做|交|写)了)(?:[，,。].*)?$", RegexOptions.CultureInvariant),
        PrForgotWhenZh = new(@"^(?:糟了|完了|我|又|[，,\s])*(?:把)?(?<x>[^，,。？?]{2,14}?)(?:是|在)?(?:几点|哪天|什么时候|几号)(?:了)?(?:我)?(?:给)?(?:忘(?:了|记了|掉了|光了)|不记得了|记不清了?|想不起来了?)$", RegexOptions.CultureInvariant),
        PrCanLongZh = new(@"^(?:那|请问|[，,\s])*(?:能不能|可不可以|能|可以|能否)(?:帮我|再)?把(?<x>[^，,。？?]{2,14}?)(?:再)?(?<v>延长|缩短|加长|推迟到?|提前到?|延后到?|往后推|往前提|改到|改成|挪到|换到|调到|移到)(?<l>[^，,。？?哪几多]{2,14}?)(?:吗|么|呢)?[？?\s]*$", RegexOptions.CultureInvariant),
        PrShiftFitsZh = new(@"^(?!.*(?:帮我|请|把))(?:(?![^，,]*(?:周|号|点|天))[^，,。？?]{2,14}[，,]\s*)?(?:那|不过|对了|[，,\s])*(?<x>[^，,。？?]{2,14}?)(?:往[后前])?(?<v>推迟|推后|延后|推|晚|早|提前)(?:个|了)?(?<l>(?:\d{1,3}|[一两二三四五六七八九十]{1,3}|半)个?半?(?:小时|钟头|分钟|刻钟)半?)(?:再?开始|开)?(?:行吗|行不行|可以吗|可不可以|好吗|好不好|成吗|能行吗|方便吗)[？?\s]*$", RegexOptions.CultureInvariant),
        PrAgreeEn = new(@"^\W*(?:(?:(?:it|that)(?:['’]?s|\s+is)\s+)?(?:fine|ok(?:ay)?|alright|good|perfect|great|no\s+(?:problem|worries))[,.!\s]+)+(?:just\s+)?(?:do|make|change|move)\s+(?:that|it)(?:\s+(?:then|please|pls|anyway))?\W*$", Loose),
        PrAgreeZh = new(@"^(?:没事儿?|没关系|不要紧|不碍事|撞就撞吧?|没问题|无所谓|[，,\s])+(?:就|那就)?(?:这么|这样|按这个|照这个)(?:改|定|办|弄|安排|来)(?:吧|了|好了)?$", RegexOptions.CultureInvariant),
        PrFitsZh = new(PrLeadZh + PrXZh + @"(?:放|挪|换|定|安排|约)(?:到|在|去|成)?" + PrWZh + @"(?<ask>行吗|行不行|可以吗|可不可以|好吗|合适吗|成吗|方便吗)$", RegexOptions.CultureInvariant),
        PrDueRightEn = new(@"^\W*(?:(?:and|so|but|wait|ok(?:ay)?|oh)[,\s]+)*(?:the\s+|my\s+)?(?<x>[a-z][^?,]{2,40}?)(?:['’]s|\s+is|\s+was)\s+(?:due|to\s+be\s+handed\s+in)\s+(?:on\s+|by\s+)?(?<d>[^?,]{3,24}?)[,\s]+(?:right|correct|yes|yeah|isn['’]?t\s+it|is\s+it|innit|no)\W*$", Loose),
        PrDueRightZh = new(@"^(?:那|对了|等等|所以|[，,\s])*(?<x>[^，,。？?是]{2,14}?)(?:的截止(?:日期|时间)?)?(?:是不是|是)?(?:在)?(?<d>\d{1,2}月\d{1,2}[日号]|\d{1,2}[日号]|(?:这|下|本)?个?(?:周|星期|礼拜)[一二三四五六日天]|明天|大?后天|今天)(?:就)?(?:截止|到期|要?交)(?:的)?(?:吗|吧|么|对吗|是吗|对吧|是吧|对不对)?$", RegexOptions.CultureInvariant),
        PrSameDayEn = new(PrLeadEn + PrXEn + @"\s*[,:]?\s*(?:(?:is|stays|stay|on|keep)\s+)?(?:on\s+)?(?:the\s+)?same\s+day\s*,?\s*(?:(?:but|just|only|and|now)\s+)*(?:(?:it['’]?s|at|make\s+it|to)\s+)*(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon)(?:\s+(?:instead|now|though|please|pls))*\W*$", Loose),
        PrSameDayZh = new(PrLeadZh + PrXZh + @"(?:还是|就)?(?:在)?(?:那天|同一天|当天|原来那天)(?:不变|不动)?[，,\s]*(?:但是?|不过|就|只是|时间)*(?:改成|改到|换成|换到|变成|是)?(?<h>(?:早上|上午|中午|下午|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:点(?:半|一刻|三刻|[\d一二三四五]{1,3}分?)?|[:：]\d{2}))(?:吧|开始|开)?$", RegexOptions.CultureInvariant),
        PrLongEn = new(PrLeadEn + PrXEn + @"\s*(?::|\s[-–=]\s|\s(?:is|takes|lasts|runs(?:\s+for)?|will\s+(?:only\s+|just\s+)?(?:be|take|last)|should\s+(?:only\s+|just\s+)?(?:be|take|last)))\s*(?:(?:only|just|like|about|now|around)\s+)*(?<l>(?:\d{1,3}(?:\.\d)?|an?|one|two|three|four|half\s+an)\s*(?:hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+half)?)(?:\s+(?:long|now|only|instead|max|tops|this\s+time))*(?:\s*,?\s*(?:and\s+)?not\s+(?:half|an?|one|two|\d{1,3})(?:\s+(?:an\s+)?(?:hours?|hrs?|minutes?|mins?))?)?\W*$", Loose),
        PrLongZh = new(PrLeadZh + PrXZh + @"\s*(?:[：:]|这次|现在)?\s*(?:就|只|只有|只要|只上|只开|大概|大约|也就|开|上|要|一共)+\s*(?<l>(?:\d{1,3}|[一两二三四五六七八九十]{1,3}|半)个?半?(?:小时|钟头|分钟|刻钟)半?)(?:就够了?|就行了?|就好了?|了|吧)?$", RegexOptions.CultureInvariant),
        PrSayWhenEn = new(@"^\W*(?:(?:so|and|wait|hey|oh|remind\s+me|ok(?:ay)?)[,\s]+)*(?:when|what\s+(?:day|time|date))\s+did\s+(?:we|i|they|you)\s+(?:say|agree(?:\s+on)?|set|put|plan|settle(?:\s+on)?|write|note|fix)\s+(?:down\s+)?(?:for\s+|that\s+)?(?<x>[^?]{2,50}?)(?:\s+(?:was|is|on|at|for|in|again|down|to\s+be|starts?))*\s*\?*\W*$", Loose),
        PrSayWhenZh = new(@"^(?:那|对了|等等|[，,\s])*(?:我们?|之前|当时|上次)*(?<x>[^，,。？?]{2,14}?)(?:我们?|之前|当时|上次)*(?:定|约|说|排|记)(?:的|好的|好)?(?:是|在|到)?(?:哪天|几点|什么时候|几号|周几|星期几)(?:来着|了|的|呢|啊)*[？?\s]*$", RegexOptions.CultureInvariant),
        PrAtInEn = new(PrLeadEn + PrXEn + @"\s+(?:is|starts|begins|will\s+be|got\s+moved|was\s+moved|has\s+moved|moved)\s+(?:now\s+)?(?:at|to)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon)\s*,?\s*(?:and\s+)?(?:now\s+)?(?:in|at)\s+(?<p>(?:room|lab|hall|block|studio|theatre|the\s+)[^,?!]{1,30}?|[A-Z]{1,3}\s?\d{1,4})(?:\s+now)?\W*$", Loose),
        PrNowAtZh = new(PrLeadZh + PrXZh + @"(?:现在|这次|这周|下次|已经|以后)(?:是|改)?(?:换|搬|改|挪)?(?:在|到|去)(?<p>[^，,。？?哪]{1,14}?(?:室|楼|馆|厅|堂|中心|校区|操场|机房|食堂|层|座|店|吧|公园|门口|线上|网上)(?:\s*[A-Za-z]?\d{1,4})?)(?:了|上课|上|开会|开|见面|举行|进行)?(?:哦|啊|的)?$", RegexOptions.CultureInvariant),
        PrBothHoursZh = new(@"^(?:那|就|[，,\s])*(?<x1>[^，,。？?\d]{2,10}?)(?:改到|改成|改)?(?<h1>(?:早上|上午|中午|下午|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|[\d一二三四五]{1,3}分?)?)[，,\s]+(?<x2>[^，,。？?\d]{2,10}?)(?:改到|改成|改)?(?<h2>(?:早上|上午|中午|下午|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|[\d一二三四五]{1,3}分?)?)(?:吧)?$", RegexOptions.CultureInvariant),
        PrBothHoursEn = new(PrLeadEn + @"(?<x1>[a-z][^,;:?!.\d]{1,30}?)\s+(?:at\s+)?(?<h1>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)\s*(?:,|and|,\s*and)\s*(?<x2>[a-z][^,;:?!.\d]{1,30}?)\s+(?:at\s+)?(?<h2>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)\W*$", Loose),
        PrBeforeFirstEn = new(@"^before\s+(?:the\s+|my\s+|our\s+)?[^,]{3,50}?,?\s+(?<b>i\s+(?:have\s+to|need\s+to|must|should|want\s+to|['’]ve\s+got\s+to|gotta)\s+[^,]{3,60}),\s*(?<c>(?:so\s+|and\s+)?(?:please\s+)?remind\s+me\s+(?:to|about)\s+.+)$", Loose),
        PrWhenFreeEn = new(@"^\W*(?:(?:so|and|then|ok(?:ay)?|well|hey|oh|but)[,\s]+)*(?:when\s+(?:am\s+i|are\s+we)\s+(?:next\s+|actually\s+)?(?:free|available)|when\s+(?:do\s+i\s+have|have\s+i\s+got)\s+(?:some\s+|any\s+)?(?:free\s+)?time|what['’]?s\s+free|when\s+is\s+(?:it\s+)?free)(?:\s+(?:then|next|again|at\s+all))?\W*$", Loose),
        PrWhenFreeZh = new(@"^(?:那|对了|不过|[，,\s])*(?:我)?(?:什么时候|啥时候|几时)(?:我)?(?:有空|有时间|空着?|没事|闲着?)(?:呢|啊|来着)?[？?\s]*$", RegexOptions.CultureInvariant),
        PrStillRightEn = new(@"^\W*(?:(?:ok(?:ay)?|and|so|what\s+about|oh|good|great|is)[,\s]+)*(?:the\s+|my\s+)?(?<x>[a-z][^?,]{2,40}?)(?:\s+one|['’]s)?\s+(?:is\s+)?(?:still\s+)?(?:correct|right|fine|ok(?:ay)?|good|unchanged|the\s+same)(?:\s+(?:though|then|right|too|yeah))?\s*\?\W*$", Loose),
        PrSwapThemEn = new(@"^\W*(?:(?:ok(?:ay)?|so|then|and|please|pls|can\s+you|could\s+you|just)[,\s]+)*(?:swap|switch|exchange)\s+(?:them|those|these|the\s+two|those\s+two|these\s+two|both|their\s+times)(?:\s+(?:two|around|over|round|with\s+each\s+other))*(?:[,\s]+(?:ok(?:ay)?|please|pls|then))*\W*$", Loose),
        PrSwapThemZh = new(@"^(?:那|就|帮我|请|[，,\s])*(?:把)?(?:(?:它们|他们|这两个|那两个|这俩|那俩|两个|两件|这两件|那两件)(?:的?时间)?(?:对调|互换|调换|对换|换)|对调|互换|调换|对换)(?:一下|过来)*(?:时间)?(?:吧|行吗|好吗|可以吗|啦)*$", RegexOptions.CultureInvariant),
        PrPlaceEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|and|also)[,\s]+)*(?:change|set|move|switch|update)\s+the\s+(?:location|place|venue|room|address)\s+(?:of|for)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,;?!]{2,40}?)\s+to\s+(?<p>[^,;?!]{2,40}?)\W*$", Loose),
        PrDueOfZh = new(@"^(?:那|还有|[，,\s])*(?<x>[^，,。？?]{2,12}?)呢[？?\s]*$", RegexOptions.CultureInvariant),
        PrDueAsked = new(@"截止|什么时候交|哪天交|几号交|ddl|\b(?:due|deadline)\b", Loose),
        PrByDayEn = new(@"^\W*(?:(?:also|and|then|please|pls|i\s+(?:have|need|got|want)\s+to|i\s+must|i['’]?ve\s+got\s+to|gotta|must)[,\s]+)*(?<x>(?!(?:move|push|change|shift|reschedule|postpone|delay|bring|delete|cancel|remove|drop|make|set|remind|be|meet|come|arrive|leave|add|put|what|when|where|which|how|who|is|are|am|do|does|did|can|could|will|would|should|anything|any|tell|show|write|draft|send\s+(?:an?\s+)?(?:e-?mail|message)|e-?mail|text|message|ask|the|my|a|an|it|that|this|i|we|he|she|they|you|first|second|third|fourth|last|other|next|both|one|done|finished|free|busy)\b)[a-z]+(?:\s+[\w'’&-]+){1,8}?)\s*,?\s+(?:by|before)\s+(?<d>(?:(?:next|this)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|the\s+\d{1,2}(?:st|nd|rd|th)|\d{1,2}\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d{1,2})\W*$", Loose),
        PrDoneEn = new(@"^\W*(?:(?:so|hey|wait|and|oh)[,\s]+)*(?:(?:is|are)\s+(?:the\s+|my\s+)?(?<x>[^,?]{3,40}?)\s+(?:all\s+)?(?:done|finished|complete[d]?|ticked\s+off|marked\s+(?:as\s+)?done|handed\s+in|submitted)|(?:did|have)\s+i\s+(?:already\s+)?(?!(?:tell|told|say|said|move|change|add|put|mention|ask|have|had|get|got|need|want|write|wrote|plan)\b)(?:hand(?:ed)?\s+in|tick(?:ed)?(?:\s+off)?|[a-z]{2,12})\s+(?:the\s+|my\s+)?(?<x>[^,?]{3,40}?))(?:\s+(?:yet|already|as\s+done|in|off|now))?\s*\??\s*$", Loose),
        PrDoneZh = new(@"^(?:那|对了|[，,\s])*(?:我)?(?<x>[^，,。？?]{1,14}?)(?:我)?(?:是不是|有没有)?(?:已经)?(?:(?:做完|写完|弄完|完成|搞定|交上去|勾掉|划掉|标完成|还掉)了?(?:吗|没有|没|么|了没有?)|(?:交|还|做|写)(?:了(?:吗|没有|没|么)|没有?))[？?\s]*$", RegexOptions.CultureInvariant);

    /// <summary>"is the lab report done", 「实验三报告做完了吗」: whether the task is marked as done. The program never knows more than what was ticked.</summary>
    private async Task<ChatReply?> DoneYetAsync(string message, bool english, CancellationToken ct)
    {
        if ((english ? PrDoneEn : PrDoneZh).Match(message) is not { Success: true } m || m.Groups["x"].Value.Trim() is not { Length: > 0 } x) return null;
        var all = (await Tasks.ListAsync(ct).ConfigureAwait(false)).ToList();
        var titles = all.Select(t => t.Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var its = titles.Where(t => SaidIn(x, t)).ToList();
        if (its.Count == 0 && LooselyCalled(english ? x : Regex.Replace(x, "^(?:我的?|那个?|那份|这个?)|的$", string.Empty), titles) is { } loosely) its = [loosely];
        if (its.Count == 0 && !english) its = titles.Where(t => NounOf(x, t, titles)).ToList();
        if (its is not [var name] || all.LastOrDefault(t => t.Title.Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } task) return null;
        var line = DayMessages.DueLine(task) + (DoneWaits(task) ? FrameMessages.T274DoneWaits() : string.Empty);
        return Listed(message, task.Done ? FrameMessages.T389Done(name) : FrameMessages.T389(line), [line]);
    }

    /// <summary>The one thing told in the last answer that these words name.</summary>
    private string? TalkedJustNow(string words)
    {
        if (_talkSoFar.Count == 0 || _turnNo - _talkSoFar[^1].Turn > 1 || words.Trim().Length < 2) return null;
        var told = Gate.Pending().Where(p => p.Changes.Count == 1).Select(p => PlannerTools.SplitPlace(Field(p.Changes[0].Payload, "title") ?? string.Empty).Title.Trim()).Where(t => t.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).Where(t => _talkSoFar[^1].Answer.Contains(FrameMessages.Shown(t), StringComparison.OrdinalIgnoreCase)).ToList();
        return told.Where(t => SaidIn(words, t)).ToList() is [var one] ? one : LooselyCalled(words.Trim(), told);
    }

    private static readonly Regex
        PrCouldGoEn = new(PrLeadEn + @"(?:could|can|might|would)\s+(?:the\s+|my\s+|our\s+)?" + PrXEn + @"\s+(?:go|be|happen|fit|work|take\s+place)\s+(?!to\b)(?:in\s+)?(?<w>(?:(?:on|at)\s+)?[^,?!]{3,40}?)(?:\s+(?:instead|maybe|do\s+you\s+think))?\W*$", Loose),
        PrAlsoByEn = new(@"^\W*(?:and|also|plus)[,\s]+(?:the\s+|my\s+)?(?<x>[a-z][^,?!]{2,40}?)\s+(?:by|to|on|for)\s+(?<w>[^,?!]{3,24}?)(?:\s+(?:too|as\s+well|please|pls))?\W*$", Loose),
        PrPutWhenEn = new(@"^\W*(?:(?:ok(?:ay)?|and|just|maybe|actually|then|so|hmm+|no|well)[,\s]+)*(?:put|say|write|set|use|choose|pick|let['’]?s\s+(?:say|put|do|go\s+with|take))\s+(?:(?:it|that|this)\s+)?(?:down\s+)?(?:(?:to|for)\s+)?(?<w>[^,?!]{3,24}?)(?:\s+(?:la|lah|lor|leh|please|pls|instead|then))?\W*$", Loose),
        PrPutWhenZh = new(@"^(?:那|就|先|还是|要不|不如|[，,\s])*(?:写|填|记|放|算|按|定)(?:在|到|成|为)?(?<w>[^，,？?]{2,10}?)(?:吧|好了|算了|好吧)?$", RegexOptions.CultureInvariant),
        PrNextFreeEn = new(@"^\W*(?:(?:so|and|hey|ok(?:ay)?)[,\s]+)*(?:(?:when(?:['’]?s|\s+is)?|what(?:['’]?s|\s+is)|which\s+is)\s+)?(?:my\s+|the\s+)?next\s+(?:completely\s+|totally\s+)?(?:free|open|empty)\s+(?<p>morning|afternoon|evening|night|day)(?<r>[^?,]{0,60})\W*$", Loose),
        PrNextFreeZh = new(@"^(?:那|我|[，,\s])*(?:下一个|最近(?:的)?一个|最近)(?:有空|空着?|没事|没安排|空闲)的?(?<p>早上|上午|下午|晚上|白天|一?天|日子)(?<r>[^？?]{0,24})(?:是|在)(?:哪天|哪一天|什么时候|几号|周几|星期几)[呢啊？?\s]*$", RegexOptions.CultureInvariant),
        PrTurnsEn = new(@"\b(?:hop(?:e|es|ing)|wish|if|whether|unless|might|maybe|perhaps|possibly|(?:has|have|is|was|are|were|did|does|do|wo|would|could|should|ca)n['’]?t|not|never|no\s+longer|almost|nearly|supposed|think|thought|heard|guess|wonder(?:ing)?|afraid|worried|scared|say|says|said|told|tell|ask|asked|asking|want|wants|wanted|rumou?r)\b", Loose),
        PrTurnsZh = new("希望|但愿|巴不得|如果|要是|万一|假如|可能|也许|说不定|没有?$|没有?被|不$|别|差点|听说|据说|好像|担心|害怕|会不会|是不是|不知道|不确定|以为|觉得", RegexOptions.CultureInvariant),
        // "i mean dont add it", 「先别加」, with nothing waiting
        PrAddNotEn = new(@"^\W*(?:(?:no|oh|wait|i\s+mean|actually|ok(?:ay)?|sorry|just|well|hmm*)[,\s]+)*(?:please\s+)?(?:don['’]?t|do\s+not|no\s+need\s+to|you\s+don['’]?t\s+(?:have|need)\s+to)\s+(?:add|put|book|write|note|save|create|make)\s+(?:it|that|this|them|anything|one)(?:\s+(?:down|in|up|anywhere|yet|then|please|pls|after\s+all|to\s+(?:my|the)\s+calendar|in\s+(?:my|the)\s+calendar))*\W*$", Loose),
        PrAddNotZh = new(@"^(?:我是说|不是|哦|呃|其实|算了|那|你|先|就|，|,|\s)*(?:别|不用|不要|不必|先不|没必要)(?:先|再)?(?:加|写|记|放|建|添|存)(?:进去|上去|上|下来|进日历|到日历里?|它|这个)?(?:了|啊|哈|吧|呢)*$", RegexOptions.CultureInvariant),
        // "what else do i need to hand in", 「还有什么要交的」 in the middle of a talk
        PrWhatElseEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|great|cool|nice|good|then|now)[,\s]+)*(?:what\s+else\s+(?:do\s+i\s+(?:still\s+)?(?:need|have)\s+to|must\s+i|should\s+i)\s+(?:do|hand\s+in|submit|turn\s+in|finish|get\s+done|complete)|what\s+else\s+(?:is|are|['’]s)\s+(?:due|left|there\s+to\s+(?:do|hand\s+in|submit)|to\s+do|still\s+(?:open|to\s+do))|anything\s+else\s+(?:due|to\s+(?:hand\s+in|submit|do)|i\s+(?:need|have)\s+to\s+(?:do|hand\s+in|submit)))\W*$", Loose),
        // "so where am i standing now", right after marks were worked out
        PrStandEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hmm*|then|well)[,\s]+)*(?:where\s+(?:am\s+i\s+(?:standing|at)|do\s+i\s+stand)|how\s+am\s+i\s+doing|what(?:['’]?s|\s+is)\s+my\s+(?:standing|situation|total|score|grade))(?:\s+(?:so\s+far|(?:right\s+)?now|then|overall|at\s+the\s+moment|with\s+(?:my\s+)?(?:marks|grades)))*\W*$", Loose),
        PrStandZh = new(@"^(?:那|所以|，|,|\s)*(?:我)?(?:现在)?(?:算|是|处在|大概)*(?:什么|啥|怎么?样的?|怎样的?)(?:水平|情况|状况|局面|成绩)(?:了|啊|呢)?$|^(?:那|所以|，|,|\s)*我?现在(?:一共|总共|总分)?(?:有|拿了|是|拿到)?(?:多少|几)分?(?:了|啊|呢)?$", RegexOptions.CultureInvariant),
        // 「改成五点结束」, 「结束时间改到五点」, "make it end at 5pm": the end, and the start stays
        PrEndsZh = new($@"^(?:那|就|还是|帮我|，|,|\s)*(?:(?:改成|改到|改为|变成|换成|让它|调到|延到|推到)(?<h>{PrHourZh})(?:左右)?(?:就)?(?:结束|下课|散会|散场)|(?:把)?(?:它的?)?结束(?:的)?(?:时间|点)?(?:改到|改成|改为|推迟到|延到|提前到|调到|换成|是)(?<h>{PrHourZh}))(?:吧|了|好了)?$", RegexOptions.CultureInvariant),
        PrXEndsEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|then|hey|oh|actually|please|pls)[,\s]+)*(?:(?:can|could)\s+(?:the\s+|my\s+|our\s+)?(?<x>[a-z][^,?!]{2,40}?)\s+(?:end|finish|stop)|(?:the\s+|my\s+|our\s+)?(?<x>[a-z][^,?!]{2,40}?)\s+(?:should|needs?\s+to|has\s+to|must)\s+(?:end|finish|stop|be\s+over|be\s+done))\s+(?:at|by)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon|midnight)(?:\s+(?:please|pls|instead|then|now|latest))*\W*$", Loose),
        PrXEndsZh = new($@"^(?:那|就|把|让|，|,|\s)*(?<x>[^，,。？?]{{2,14}}?)(?:能不能|可不可以|可以|能|得|要|就)?(?:提前|推迟|延长|改)?(?:到|成)?(?<h>{PrHourZh})(?:左右)?(?:就|再|才)?(?:结束|散会|散场|下课)(?:行吗|行不行|可以吗|可不可以|好吗|就行|就好|就可以)?(?:吗|吧|了|好了)?$", RegexOptions.CultureInvariant),
        PrEndsEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|then|please|pls|oh|actually|can\s+you|could\s+you)[,\s]+)*(?:make\s+it\s+(?:end|finish|stop)\s+(?:at|by)|(?:change|set|move|push)\s+(?:the|its)\s+end(?:\s+time)?\s+to)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon|midnight)(?:\s+(?:please|pls|instead|then|now))*\W*$", Loose);
    private const string PrHourZh = @"(?:上午|下午|晚上|中午|早上|傍晚|凌晨)?(?:\d{1,2}(?:[:：]\d{2}|点(?:半|\d{1,2}分?)?)|[一二两三四五六七八九十]{1,3}点(?:半|[一二三四五六七八九十]{1,3}分?)?)";

    private static readonly Regex PrWatchTillZh = new(@"^(?:大概|估计|应该|会|要|得|[，,\s])*(?:看|玩|开|唱|聊|吃|打|喝|待|弄|搞|写|学)(?:到|至)(?<h>(?:凌晨|半夜|夜里)?\s*(?:零点|十二点|12点|一点|1点|两点|2点)(?:半|一刻|三刻|\d{1,2}分?)?)(?:左右|吧)?$", RegexOptions.CultureInvariant);

    /// <summary>「看到零点半」, "make it end at 12.30am" of something that begins in the evening: from its start to that hour, and the card says that an entry ends at 23:59 (12-27).</summary>
    private async Task<string?> PastMidnightAsync(string? name, string hour, bool english, CancellationToken ct)
    {
        var said = hour.Trim();
        var clock = IntentFrame.AllTimes(said).Select(t => t.Start).FirstOrDefault(t => t is { Length: 5 });
        if (!english && Regex.Match(said, "^(?:凌晨|半夜|夜里)?\\s*(?<h>零点|十二点|12点|一点|1点|两点|2点)(?<m>半|一刻|三刻)?$") is { Success: true } zh)
            clock = $"0{(zh.Groups["h"].Value is "一点" or "1点" ? 1 : zh.Groups["h"].Value is "两点" or "2点" ? 2 : 0)}:{(zh.Groups["m"].Value is "半" ? "30" : zh.Groups["m"].Value is "一刻" ? "15" : zh.Groups["m"].Value is "三刻" ? "45" : "00")}";
        if (clock is null || !clock.StartsWith("00", StringComparison.Ordinal) && !clock.StartsWith("01", StringComparison.Ordinal) && !clock.StartsWith("02", StringComparison.Ordinal)) return null;
        var it = name is null ? await FocusAsync(2, ct).ConfigureAwait(false) : await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false);
        if (it is not { Task: false, Start: { } from } || from.Hour < 18) return null;
        return english ? $"move {it.Name} to {Plainly(from, true)} to {int.Parse(clock[..2], CultureInfo.InvariantCulture) switch { 0 => "12", var h => h.ToString(CultureInfo.InvariantCulture) }}:{clock[3..]} am"
            : $"把{it.Name}改到晚上{from.Hour - 12}点{(from.Minute == 0 ? string.Empty : from.Minute + "分")}到凌晨{int.Parse(clock[..2], CultureInfo.InvariantCulture)}点{(clock.EndsWith("00", StringComparison.Ordinal) ? string.Empty : clock[3..] + "分")}";
    }

    /// <summary>The sentence in the plain form the rules read, or null when it is none of these.</summary>
    private async Task<string?> PutRightAsync(string bare, bool english, CancellationToken ct)
    {
        // "I hope the group meeting gets moved to 4", "the group meeting hasn't been moved to 4": what stands in front of the word turns it round (12-26)
        async Task<string?> One(string x) => (english ? PrTurnsEn : PrTurnsZh).IsMatch(x) ? null : Regex.Replace(Regex.Replace(x.Trim(), english ? @"^(?:the\s+|my\s+|our\s+)?(?:new\s+)?(?:deadline|due\s+date|date|time|day)\s+(?:for|of)\s+|\s+(?:deadline|due\s+date|date|time)$" : "的?(?:截止(?:日期?|时间)?|日期|时间|ddl)$", string.Empty, Loose), english ? @"^(?:the|my|our)\s+|\s+(?:is|are|it['’]?s|its|at|on)$" : "^(?:我的?|那|这)|(?:的|是|都|也|又)$", string.Empty, Loose) is { Length: > 1 } name && !SaysWhen(name) && await KindOneAsync(name, ct).ConfigureAwait(false) is { } it1
            && !(await NamesThereAsync(ct).ConfigureAwait(false)).Any(o => !it1.Equals(PlannerTools.SplitPlace(o).Title.Trim(), StringComparison.OrdinalIgnoreCase) && o.Any(SearchTerms.IsCjk) != name.Any(SearchTerms.IsCjk) && OtherTongue.Alike(name, o)) ? it1 : null;
        if (bare.Length < (english ? 5 : 3) || bare.Length > 110) return null;
        // "thats fine, do it", 「没事就这么改」, after a change that was only shown
        if ((english ? PrAgreeEn : PrAgreeZh).IsMatch(bare) && (_wouldBeAt is { } shown1 && _turnNo - shown1.Turn <= 2 || _cardShown is { } card1 && _turnNo - card1.Turn <= 2)) return english ? "do it" : "就这么改";
        if ((english ? PrEndsEn : PrEndsZh).Match(bare) is { Success: true } night && await PastMidnightAsync(null, night.Groups["h"].Value, english, ct).ConfigureAwait(false) is { } pastTwelve) return pastTwelve;
        if (!english && PrWatchTillZh.Match(bare) is { Success: true } till && await PastMidnightAsync(null, till.Groups["h"].Value, english, ct).ConfigureAwait(false) is { } tillLate) return tillLate;
        if ((english ? PrXEndsEn : PrXEndsZh).Match(bare) is { Success: true } night1 && await One(night1.Groups["x"].Value).ConfigureAwait(false) is { } lateOne && await PastMidnightAsync(lateOne, night1.Groups["h"].Value, english, ct).ConfigureAwait(false) is { } lateEnd) return lateEnd;
        if ((english ? PrEndsEn : PrEndsZh).Match(bare) is { Success: true } endsAt) return english ? $"until {endsAt.Groups["h"].Value.Trim()}" : $"{endsAt.Groups["h"].Value.Trim()}结束";
        // "can our tuesday meeting end at 4.30 instead", 「小组会四点半结束就行」
        if ((english ? PrXEndsEn : PrXEndsZh).Match(bare) is { Success: true } itEnds && !SaysWhen(itEnds.Groups["x"].Value.Trim()) && await One(itEnds.Groups["x"].Value).ConfigureAwait(false) is { } endsThing)
            return english ? $"make {endsThing} end at {itEnds.Groups["h"].Value.Trim()}" : $"把{endsThing}的结束时间改到{itEnds.Groups["h"].Value.Trim()}";
        if ((english ? PrAddNotEn : PrAddNotZh).IsMatch(bare) && CurrentFrame is not { Waiting: not "none" } && LastPut() is null) return english ? "never mind" : "算了";
        if (english && PrWhatElseEn.IsMatch(bare)) return "what is still to do?";
        if ((english ? PrStandEn : PrStandZh).IsMatch(bare) && _marksTold is { Marks.Count: > 0 } mine && _turnNo - mine.Turn <= 4) return english ? "what is my total so far?" : bare.StartsWith("我现在总分", StringComparison.Ordinal) ? "现在一共多少分？" : "我现在总分多少？";
        // "When do I need to be at the debate meeting?", "got the time for volleyball?" (12-27)
        if (english && PrWhenBeAt.Match(bare) is { Success: true } beAt && await One(beAt.Groups["x"].Value).ConfigureAwait(false) is { } beAtThing) return $"When is {beAtThing}?";
        // 「之前我有空吗」, right behind a thing that was told: before it begins
        if (!english && PrFreeBeforeZh.IsMatch(bare) && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: false, Start: { } itsBegin } beforeThat) return $"{DayText(beforeThat.Day, false)}{itsBegin:HH:mm}以前有空吗？";
        // "blood donation at 5pm instead", which it was already, then "oh does it overlap with anything now": the thing that was told
        if ((english ? ClashEn : ClashZh).IsMatch(bare) && !ClashOf(bare) && !(_lastAtOnce is { } lately && _turnNo - lately.Turn <= 3) && LastPut() is null && (await FocusAsync(2, ct).ConfigureAwait(false) is { Task: false } told0 ? told0.Name : await OneToldAsync(2, ct).ConfigureAwait(false)) is { Length: > 1 } toldOf)
            return english ? $"Does {toldOf} clash with anything?" : $"{toldOf}跟别的事撞吗？";
        // "when am i free?", 「我什么时候有空」, with no day talked of, or while it is asked when something should move to: the next seven days, and not today alone
        if ((english ? PrWhenFreeEn : PrWhenFreeZh).IsMatch(bare) && (CurrentFrame is { Waiting: not "none" } || TalkDay() is null)) return english ? "when am i free in the next 7 days" : "这几天什么时候有空";
        // "anything on april 3rd", two things, then "swap them ok?"
        if ((english ? PrSwapThemEn : PrSwapThemZh).IsMatch(bare) && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && _talkSoFar[^1].Answer.Contains(FrameMessages.Shown(a.Title), StringComparison.OrdinalIgnoreCase)).Select(a => a.Title).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var told1, var told2]) return english ? $"swap {told1} and {told2}" : $"{told1}和{told2}对调一下";
        // "the group meeting trades places with the dentist", 「小组会用看牙医的时间，看牙医用小组会的」
        if ((english ? PrTradesEn : PrTradesZh).Match(bare) is { Success: true } trades && await One(trades.Groups["a"].Value).ConfigureAwait(false) is { } trade1 && await One(trades.Groups["b"].Value).ConfigureAwait(false) is { } trade2 && !trade1.Equals(trade2, StringComparison.OrdinalIgnoreCase))
            return english ? $"swap {trade1} and {trade2}" : $"{trade1}和{trade2}对调一下";
        // "the coffee with mei is at the student kitchen, write it down", 「小组会在学生厨房，记一下」: its place, and no note
        if ((english ? PrPlaceNoteEn : PrPlaceNoteZh).Match(bare) is { Success: true } atPlace && !SaysWhen(atPlace.Groups["p"].Value) && await One(atPlace.Groups["x"].Value).ConfigureAwait(false) is { } placed)
            return english ? $"set the place of {placed} to {atPlace.Groups["p"].Value.Trim()}" : $"{placed}的地点写{atPlace.Groups["p"].Value.Trim()}";
        if (english && PrFirstToDoEn.IsMatch(bare)) return "what is still to do?";
        // "add a call with my supervisor": something that has a day and an hour, and no task that is due
        if ((english ? PrAddEventEn : PrAddEventZh).Match(bare) is { Success: true } newEvent && !SaysWhen(bare) && !AsksByForm(bare) && (await SaidThingAsync(newEvent.Groups["x"].Value.Trim(), ct).ConfigureAwait(false)).Count == 0)
            return english ? $"add {newEvent.Groups["x"].Value.Trim()} to my calendar" : $"把{newEvent.Groups["x"].Value.Trim()}加进日历";
        // 「石头喊我周日晚上打乒乓」: with him, and no part of the name
        if (!english && PrAsksMeZh.Match(bare) is { Success: true } asksMe && SaysWhen(asksMe.Groups["r"].Value) && PrDoesZh.Match(asksMe.Groups["r"].Value) is { Success: true } does)
            return asksMe.Groups["r"].Value.Insert(does.Index, "和" + asksMe.Groups["w"].Value);
        // "so nothing due monday", 「那周一没有要交的了」: asked, and no task named "nothing"
        if ((english ? PrNothingEn : PrNothingZh).Match(bare) is { Success: true } nothingOn && SaysDay(nothingOn.Groups["d"].Value))
            return english ? (nothingOn.Groups["p"].Value.StartsWith("due", StringComparison.OrdinalIgnoreCase) ? $"what is due {nothingOn.Groups["d"].Value.Trim()}?" : $"anything on {nothingOn.Groups["d"].Value.Trim()}?") : $"{nothingOn.Groups["d"].Value.Trim()}{(nothingOn.Groups["p"].Value.Contains('交') || nothingOn.Groups["p"].Value.Contains("截止", StringComparison.Ordinal) ? "要交什么？" : "有什么安排？")}";
        // "what does my monday look like after 11"
        if (english && PrLooksEn.Match(bare) is { Success: true } looks && SaysDay(looks.Groups["d"].Value)) return $"anything {looks.Groups["w"].Value.ToLowerInvariant()} {(int.TryParse(looks.Groups["h"].Value.Trim(), out var bareAt) ? $"{(bareAt < 7 ? bareAt + 12 : bareAt)}:00" : looks.Groups["h"].Value.Trim())} on {looks.Groups["d"].Value.Trim()}?";
        // 「实验三报告不做了，我换组了」, "im not doing lab report 3 anymore": how it is taken away
        if ((english ? PrNotDoingEn : PrNotDoingZh).Match(bare) is { Success: true } notDoing && await One(notDoing.Groups["x"].Value).ConfigureAwait(false) is { } offTask && (await Tasks.ListAsync(ct).ConfigureAwait(false)).Any(t => !t.Done && t.Title.Equals(offTask, StringComparison.OrdinalIgnoreCase)))
            return english ? $"delete {offTask}" : $"删掉{offTask}";
        if (english && PrAnyEventsEn.Match(bare) is { Success: true } anyOn && SaysDay(anyOn.Groups["w"].Value)) return $"anything {anyOn.Groups["w"].Value.Trim()}?";
        // "will i make it from stats to game night?", 「听力完赶得上游泳吗」: whether the two are in each other's way (12-27)
        if ((english ? PrMakeItEn : PrMakeItZh).Match(bare) is { Success: true } makeIt && await KindOneAsync(makeIt.Groups["a"].Value.Trim(), ct).ConfigureAwait(false) is { } fromIt && await KindOneAsync(makeIt.Groups["b"].Value.Trim(), ct).ConfigureAwait(false) is { } toIt && fromIt != toIt)
            return english ? $"does {fromIt} clash with {toIt}?" : $"{fromIt}和{toIt}撞吗？";
        // "does the bus going to 27 December clash with anything?", "any conflict with the bus going to 27 December?"
        if (english && PrGoingToEn.Match(bare) is { Success: true } goingTo && Regex.IsMatch(bare, @"\b(?:clash|conflict|overlap)", Loose) && SaysWhen(goingTo.Groups["w"].Value) && await KindOneAsync(goingTo.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } going)
            return $"if {going} moves to {Regex.Replace(goingTo.Groups["w"].Value.Trim(), @"^on\s+", string.Empty, Loose)}, does that clash with anything?";
        // 「跨年聚餐订不到八点的位子，换九点吧」
        if (!english && PrNoSeatZh.Match(bare) is { Success: true } noSeat && await KindOneAsync(noSeat.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } seatOf) return $"把{seatOf}改到{noSeat.Groups["n"].Value.Trim()}";
        // 「小北周二要考试，会往后放两天行不行，改一下」, "ben has an exam on tuesday, push the meeting back two days": what somebody has to do is the reason, and the meeting is what moves
        if ((english ? PrBusyFirstEn : PrBusyFirstZh).Match(bare) is { Success: true } busy && Regex.Replace(busy.Groups["c"].Value.Trim(), @"^会(?=往|推|提|改|挪|延|放|换|移|调|晚|早)", "会议") is var itsClause && (ChangeAsked.IsMatch(itsClause) || ShiftSaid(itsClause) is not null) && !Regex.IsMatch(busy.Groups["why"].Value, @"会(?![来不])|\bmeetings?\b.*\b(?:mine|ours|too)\b", Loose)
            && LastKind(itsClause) is not null && await KindOneAsync(!english && PrKindHeadZh.Match(itsClause) is { Success: true } headZh ? headZh.Value.TrimEnd('议').TrimStart('把', '将', '那', '这', '个') : itsClause, ct).ConfigureAwait(false) is { } moves0)
            return SaidIn(itsClause, moves0) ? itsClause : english ? $"move {moves0} {PrKindHead.Replace(itsClause, string.Empty)}" : PrKindHeadZh.Replace(itsClause, moves0, 1);
        // "how much time do i have for the application": the days until it is due; "for lunch" is how long lunch is
        if (english && PrTimeForEn.Match(bare) is { Success: true } timeFor0 && !SaysWhen(timeFor0.Groups["x"].Value))
        {
            var due0 = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task || timeFor0.Groups["p"].Value.ToLowerInvariant() != "for").Where(a => NamedIn(timeFor0.Groups["x"].Value, a.Title, strict: false) > 0).ToList();
            if (due0 is [var its0]) return $"how many days until {its0.Title}?";
        }

        if (english && PrKnowPlansEn.Match(bare) is { Success: true } plansOf && SaysDay(plansOf.Groups["w"].Value)) return $"what is on {Regex.Replace(plansOf.Groups["w"].Value.Trim(), @"^(?:on|for)\s+", string.Empty, Loose)}?";
        if (!english)
        {
            if (PrForgotWhenZh.Match(bare) is { Success: true } forgot && await One(forgot.Groups["x"].Value).ConfigureAwait(false) is { } forgotten) return $"{forgotten}是什么时候？";
            if (PrDaysBeforeZh.Match(bare) is { Success: true } daysBefore && await FocusAsync(3, ct).ConfigureAwait(false) is { } toldThing && (SpokenTimes.NumberIn(daysBefore.Groups["n"].Value) ?? (int.TryParse(daysBefore.Groups["n"].Value, out var n9) ? n9 : 0)) is > 0 and < 15 and var early9)
                return $"加个任务：{daysBefore.Groups["x"].Value.Trim()}，{DayText(toldThing.Day.AddDays(-early9), false)}截止";
            // 「能把小组会延长90分钟吗」: an order asked nicely
            if (PrCanLongZh.Match(bare) is { Success: true } canLong && await One(canLong.Groups["x"].Value).ConfigureAwait(false) is { } longerOne) return $"把{longerOne}{canLong.Groups["v"].Value}{canLong.Groups["l"].Value}";
            // 「小组会晚90分钟行不行」 changes nothing by itself (HL604): what it would be, with its button
            if (PrShiftFitsZh.Match(bare) is { Success: true } wouldShift && await One(wouldShift.Groups["x"].Value).ConfigureAwait(false) is { } shiftsName && MinutesSaid(wouldShift.Groups["l"].Value) is { TotalMinutes: > 0 and < 600 } by2
                && await StandsNowAsync(shiftsName, null, _turnNo, ct).ConfigureAwait(false) is { Start: { } startsNow, Day: var dayNow } && startsNow.ToTimeSpan() + (wouldShift.Groups["v"].Value is "提前" or "早" ? -by2 : by2) is var shifted && shifted >= TimeSpan.Zero && shifted < TimeSpan.FromHours(24))
                return $"{shiftsName}改到{(TimeOnly.FromTimeSpan(shifted) is var newAt && newAt.Minute == 0 ? $"{newAt.Hour}点" : $"{newAt.Hour}点{newAt.Minute:00}分")}行吗";
        }

        // another everyday word for a thing that is there: the other forms go on with its name
        if (await KinnedAsync(bare, english, ct).ConfigureAwait(false) is { } kinned && !kinned.Equals(bare, StringComparison.Ordinal)) return await PutRightAsync(kinned, english, ct).ConfigureAwait(false) ?? kinned;
        if (english)
        {
            foreach (var form in PrMovesEn)
                if (form.Match(bare) is { Success: true } m && !AsksByForm(bare) && await One(m.Groups["x"].Value).ConfigureAwait(false) is { } its) return $"move {its} to {Regex.Replace(Regex.Replace(m.Groups["w"].Value.Trim(), @"^(?:to|on|at|by)\s+", string.Empty, Loose), @"(?:\bat\s+)?\b(?:noon|midday)\b", "at 12:00pm", Loose)}";
            if (PrPostEn.Match(bare) is { Success: true } post && await One(post.Groups["x"].Value).ConfigureAwait(false) is { } later) return $"move {later} {post.Groups["n"].Value} {(Regex.IsMatch(post.Groups["v"].Value, "forward|up", Loose) ? "earlier" : "later")}";
            if (PrDueRightEn.Match(bare) is { Success: true } dueRightEn && SaysDay("on " + dueRightEn.Groups["d"].Value) && await OneThingAsync(dueRightEn.Groups["x"].Value.Trim(), ct, tasks: true).ConfigureAwait(false) is { } dueTaskEn) return $"is the {dueTaskEn} due on {dueRightEn.Groups["d"].Value.Trim()}?";
            if (PrSameDayEn.Match(bare) is { Success: true } sameDay && await One(sameDay.Groups["x"].Value).ConfigureAwait(false) is { } sameName) return $"move {sameName} to {Regex.Replace(sameDay.Groups["h"].Value.Trim(), "^noon$", "12:00pm", Loose)}";
            if (PrLongEn.Match(bare) is { Success: true } long1 && !AsksByForm(bare) && await One(long1.Groups["x"].Value).ConfigureAwait(false) is { } longName) return $"make {longName} {long1.Groups["l"].Value.Trim()} long";
            if (PrSayWhenEn.Match(bare) is { Success: true } sayWhen && await One(sayWhen.Groups["x"].Value).ConfigureAwait(false) is { } saidThing) return $"when is {saidThing}?";
            if (PrBothHoursEn.Match(bare) is { Success: true } hours2 && TalkedJustNow(hours2.Groups["x1"].Value) is { } gone1 && TalkedJustNow(hours2.Groups["x2"].Value) is { } gone2 && gone1 != gone2) return $"move {gone1} to {hours2.Groups["h1"].Value.Trim()} and {gone2} to {hours2.Groups["h2"].Value.Trim()}";
            // "ok and the lab report one is correct?", right behind the day of another one
            if (PrStillRightEn.Match(bare) is { Success: true } still1 && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && Regex.IsMatch(_talkSoFar[^1].Answer, @"\b\d{1,2}\s+(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\b", Loose) && await One(still1.Groups["x"].Value).ConfigureAwait(false) is { } still2) return $"when is {still2}?";
            if (PrPlaceEn.Match(bare) is { Success: true } moved && await One(moved.Groups["x"].Value).ConfigureAwait(false) is { } newPlace) return $"Set the place of {newPlace} to {moved.Groups["p"].Value.Trim()}.";
            if (PrOrEn.Match(bare) is { Success: true } where && await One(where.Groups["x"].Value).ConfigureAwait(false) is { } place) return $"Where is {place}?";
            if (PrAlsoByEn.Match(bare) is { Success: true } alsoBy && _lastAtOnce is { } justNow && _turnNo - justNow.Turn <= 1 && SaysDay(alsoBy.Groups["w"].Value) && await OneThingAsync(alsoBy.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } alsoThing)
                return $"move {alsoThing} to {alsoBy.Groups["w"].Value.Trim()}";
            // "put 9 jan to be safe", right behind the card that was put down: its day
            if (PrPutWhenEn.Match(bare) is { Success: true } putWhen && SaysWhen("on " + putWhen.Groups["w"].Value) && OwnWords(putWhen.Groups["w"].Value, false).Length == 0 && await FocusAsync(2, ct).ConfigureAwait(false) is { } putOn && !(putOn.Task && HourSaid.IsMatch(putWhen.Groups["w"].Value))) return $"make it {Regex.Replace(putWhen.Groups["w"].Value.Trim(), @"^(?:on|at)\s+", string.Empty, Loose)}";
            if (PrNextFreeEn.Match(bare) is { Success: true } nextFree && await NextFreeAsync(nextFree.Groups["p"].Value.ToLowerInvariant(), DayAsked.NoWeekend.IsMatch(nextFree.Groups["r"].Value), ct).ConfigureAwait(false) is { } freeOn)
                return $"am I free on {DayText(freeOn, true)}{(nextFree.Groups["p"].Value.ToLowerInvariant() switch { "day" => string.Empty, "night" => " in the evening", var p => " in the " + p })}?";
            // "could the group meeting go on monday at 2": would it do, and nothing is ordered
            if (PrCouldGoEn.Match(bare) is { Success: true } couldGo && SaysWhen("on " + couldGo.Groups["w"].Value) && await One(couldGo.Groups["x"].Value).ConfigureAwait(false) is { } goes)
                return $"is {Regex.Replace(couldGo.Groups["w"].Value.Trim(), @"^(?:on|at)\s+", string.Empty, Loose)} fine for the {goes}?";
            if (PrTickEn.Match(bare) is { Success: true } tick && await OneThingAsync(tick.Groups["x"].Value.Trim(), ct, tasks: true).ConfigureAwait(false) is { } ticked) return $"Mark {ticked} as done.";
            if (PrMustEn.Match(bare) is { Success: true } must) return RemindedOf($"remind me to {must.Groups["x"].Value.Trim()}", true) is var (what, dueOn) ? $"add a task: {what}, due {DayText(dueOn, true)}" : $"add a task: {must.Groups["x"].Value.Trim()}";
            if (PrToDoEn.Match(bare) is { Success: true } toDo) return $"add a task: {toDo.Groups["x"].Value.Trim()}";
            if (PrBothEn.Match(bare) is { Success: true } both && SaysDay("on " + both.Groups["d"].Value)) return $"{both.Groups["a"].Value.Trim()} is due on {both.Groups["d"].Value.Trim()}, {both.Groups["b"].Value.Trim()} is due on {both.Groups["d"].Value.Trim()}";
            if (PrNextToEn.Match(bare) is { Success: true } next && await One(next.Groups["x"].Value).ConfigureAwait(false) is { } besides) return $"Add a note to {besides}: {next.Groups["n"].Value.Trim()}";
            // "also back up my laptop by saturday": something to do, and its last day
            if (PrByDayEn.Match(bare) is { Success: true } byDay1 && SaysDay("on " + byDay1.Groups["d"].Value) && !HourSaid.IsMatch(bare) && !SaysWhen(byDay1.Groups["x"].Value) && await One(byDay1.Groups["x"].Value).ConfigureAwait(false) is null) return $"add a task: {byDay1.Groups["x"].Value.Trim()}, due {byDay1.Groups["d"].Value.Trim()}";
            if (PrFreeThatEn.Match(bare) is { Success: true } holy && Holidays.DayOf(holy.Groups["h"].Value.Trim(), FrameClock().Date) is { } off) return $"am i free on {DayText(off, true)}";
            return null;
        }

        if (PrFreeThatZh.Match(bare) is { Success: true } holyZh && Holidays.DayOf(holyZh.Groups["h"].Value.Trim(), FrameClock().Date) is { } offZh) return DayText(offZh, false) + "有空吗";
        if (PrDayOfZh.Match(bare) is { Success: true } dayOf && (dayOf.Groups["h"].Value is "跨年" or "跨年夜" ? new DateTime(FrameClock().Year, 12, 31) : Holidays.DayOf(dayOf.Groups["h"].Value.Trim(), FrameClock().Date)) is { } offOf) return DayText(offOf, false) + "有空吗";
        if (PrMayMoveZh.Match(bare) is { Success: true } may && PrOnlyWhenZh(may.Groups["w"].Value) && await One(may.Groups["x"].Value).ConfigureAwait(false) is { } mayMove) return $"{mayMove}改到{may.Groups["w"].Value.Trim()}行吗";
        if (PrOrZh.Match(bare) is { Success: true } either && await One(either.Groups["x"].Value).ConfigureAwait(false) is { } placeZh) return $"{placeZh}在哪？";
        if (PrSameDayZh.Match(bare) is { Success: true } sameZh && await One(sameZh.Groups["x"].Value).ConfigureAwait(false) is { } sameThing) return $"把{sameThing}改到{sameZh.Groups["h"].Value.Trim()}";
        if (PrLongZh.Match(bare) is { Success: true } longZh && !AsksByForm(bare) && !Regex.IsMatch(longZh.Groups["x"].Value, "(?:多|再|少|晚|早|提前|推迟|延长|缩短|往后|往前)$") && await One(longZh.Groups["x"].Value).ConfigureAwait(false) is { } longThing) return $"把{longThing}改成{longZh.Groups["l"].Value.Trim()}";
        if (PrSayWhenZh.Match(bare) is { Success: true } sayZh && await One(sayZh.Groups["x"].Value).ConfigureAwait(false) is { } saidZh) return $"{saidZh}是什么时候？";
        if (PrNowAtZh.Match(bare) is { Success: true } nowAt && await One(nowAt.Groups["x"].Value).ConfigureAwait(false) is { } nowThing) return $"{nowThing}的地点写{nowAt.Groups["p"].Value.Trim()}";
        if (PrBothHoursZh.Match(bare) is { Success: true } hoursZh && TalkedJustNow(hoursZh.Groups["x1"].Value) is { } first1 && TalkedJustNow(hoursZh.Groups["x2"].Value) is { } second1 && first1 != second1) return $"把{first1}改到{hoursZh.Groups["h1"].Value.Trim()}，把{second1}改到{hoursZh.Groups["h2"].Value.Trim()}";
        if (PrOpenZh.IsMatch(bare)) return "还有什么没做？";
        // 「海报哪天截止」, then 「选课呢」
        if (PrDueOfZh.Match(bare) is { Success: true } dueOf && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && PrDueAsked.IsMatch(_talkSoFar[^1].Said) && await OneThingAsync(dueOf.Groups["x"].Value.Trim(), ct, tasks: true).ConfigureAwait(false) is { } dueTask) return $"{dueTask}什么时候截止？";
        // 「实验三报告是30号截止吗」: yes or no, and its day
        if (Regex.IsMatch(bare, "[吗吧么？?]|是不是|对不对") && PrDueRightZh.Match(bare.TrimEnd('？', '?')) is { Success: true } dueRight && await OneThingAsync(dueRight.Groups["x"].Value.Trim(), ct, tasks: true).ConfigureAwait(false) is { } dueTask1) return $"{dueTask1}{dueRight.Groups["d"].Value}交吗";
        // 「小组会放周一两点行吗」: would it do, and nothing is ordered
        if (PrFitsZh.Match(bare) is { Success: true } fits1 && PrOnlyWhenZh(fits1.Groups["w"].Value.Trim()) && await One(fits1.Groups["x"].Value).ConfigureAwait(false) is { } would1)
        {
            var when1 = Regex.Replace(fits1.Groups["w"].Value.Trim(), @"(?<=[一二三四五六日天号日]\s*)\s+", string.Empty);
            // an hour from one to six with no half of the day said is in the afternoon here, and the answer shows it
            if (!IntentFrame.SaysHalfOfDay(when1)) when1 = Regex.Replace(when1, "(?<![\\d十])(?<h>[1-6]|[一二两三四五六])(?=点)", m => "下午" + m.Value);
            return $"{would1}改到{when1}行吗";
        }

        if (PrNextFreeZh.Match(bare) is { Success: true } nextFreeZh && await NextFreeAsync(nextFreeZh.Groups["p"].Value switch { "早上" or "上午" => "morning", "下午" => "afternoon", "晚上" => "evening", _ => "day" }, DayAsked.NoWeekend.IsMatch(nextFreeZh.Groups["r"].Value), ct).ConfigureAwait(false) is { } freeOnZh)
            return $"{DayText(freeOnZh, false)}{(nextFreeZh.Groups["p"].Value is "早上" or "上午" or "下午" or "晚上" ? nextFreeZh.Groups["p"].Value : string.Empty)}有空吗？";
        if (AsksByForm(bare)) return null;
        if (PrPutWhenZh.Match(bare) is { Success: true } putWhenZh && PrOnlyWhenZh(putWhenZh.Groups["w"].Value.Trim()) && await FocusAsync(2, ct).ConfigureAwait(false) is { } putOnZh && !(putOnZh.Task && HourSaid.IsMatch(putWhenZh.Groups["w"].Value))) return $"改成{putWhenZh.Groups["w"].Value.Trim()}";
        foreach (var form in PrMovesZh)
            if (form.Match(bare) is { Success: true } m && PrOnlyWhenZh(m.Groups["w"].Value) && await One(m.Groups["x"].Value).ConfigureAwait(false) is { } its) return $"把{its}改到{m.Groups["w"].Value.Trim()}";
        if (PrDayByDayZh.Match(bare) is { Success: true } byDay && await One(byDay.Groups["x"].Value).ConfigureAwait(false) is { } shifts) return $"把{shifts}{(byDay.Groups["d"].Value is "前一" or "上一" ? "提前" : "推迟")}一天";
        if (PrWeekZh.Match(bare) is { Success: true } weekly && await One(weekly.Groups["x"].Value).ConfigureAwait(false) is { } each) return $"{each}每周都加";
        if (PrCannotZh.Match(bare) is { Success: true } cannot && PrOnlyWhenZh(cannot.Groups["w"].Value) && PrOnlyWhenZh(cannot.Groups["a"].Value) && await One(cannot.Groups["x"].Value).ConfigureAwait(false) is { } missed) return $"{missed}改到{cannot.Groups["w"].Value.Trim()}行吗";
        if (PrNotThenZh.Match(bare) is { Success: true } notThen && PrOnlyWhenZh(notThen.Groups["w"].Value) && await One(notThen.Groups["x"].Value).ConfigureAwait(false) is { } other) return $"把{other}改到{notThen.Groups["w"].Value.Trim()}";
        if (PrHeldAtZh.Match(bare) is { Success: true } heldAt && !SaysWhen(heldAt.Groups["p"].Value) && await One(heldAt.Groups["x"].Value).ConfigureAwait(false) is { } heldThing) return $"{heldThing}的地点写{heldAt.Groups["p"].Value.Trim()}";
        if (PrCallZh.Match(bare) is { Success: true } calls && !SaysWhen(calls.Groups["n"].Value) && await One(calls.Groups["x"].Value).ConfigureAwait(false) is { } renamed) return $"把{renamed}的名字改成{calls.Groups["n"].Value.Trim()}";
        if (PrTickZh.Match(bare) is { Success: true } tickZh && await OneThingAsync(tickZh.Groups["x"].Value.Trim(), ct, tasks: true).ConfigureAwait(false) is { } tickedZh) return $"{tickedZh}做完了";
        if (PrMustZh.Match(bare) is { Success: true } mustZh) return RemindedOf("提醒我" + mustZh.Groups["x"].Value.Trim(), false) is var (whatZh, dueZh) ? $"加个任务：{whatZh}，{DayText(dueZh, false)}截止" : $"加个任务：{mustZh.Groups["x"].Value.Trim()}";
        if (PrToDoZh.Match(bare) is { Success: true } toDoZh && TpItems(toDoZh.Groups["x"].Value).Count(i => OwnWords(i, true).Length > 0) < 2) return $"加个任务：{toDoZh.Groups["x"].Value.Trim()}";
        if (PrBothZh.Match(bare) is { Success: true } bothZh && SaysDay(bothZh.Groups["d"].Value)) return $"{bothZh.Groups["a"].Value.Trim()}{bothZh.Groups["d"].Value.Trim()}截止，{bothZh.Groups["b"].Value.Trim()}{bothZh.Groups["d"].Value.Trim()}截止";
        if (PrDuesZh.Match(bare) is { Success: true } dues)
        {
            // 「两个ddl：案例分析下周三，营销方案6/1」
            var each1 = Regex.Split(dues.Groups["l"].Value, "[，,；;、]").Select(d => d.Trim()).Where(d => d.Length > 2).ToList();
            var named = each1.Select(d => (Name: OwnTitle(d, false), Day: OneDay(d))).ToList();
            if (named.Count is > 1 and < 5 && named.All(d => d.Name is { Length: > 1 } && d.Day is not null)) return string.Join("，", named.Select(d => $"{d.Name}{DayText(d.Day!.Value, false)}截止"));
        }

        return null;
    }
}

public static partial class FrameMessages
{
    /// <summary>12-26: a task that is still open, when it is asked whether it is done.</summary>
    public static string T389(string line) => PromptLanguage.A($"还没有标成完成：\n- {line}", $"It is not marked as done yet:\n- {line}", $"Belum ditandakan selesai:\n- {line}");

    /// <summary>12-26: a task that is done.</summary>
    public static string T389Done(string name) => PromptLanguage.A($"做完了：「{Shown(name)}」已经标成完成。", $"Yes: \"{Shown(name)}\" is marked as done.", $"Ya: \"{Shown(name)}\" sudah ditandakan selesai.");
}
