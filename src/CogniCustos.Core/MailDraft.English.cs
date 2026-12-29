using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25: 「帮我写一封英文邮件跟老师请假，明天下午的课，我发烧了」 is what a student here asks most, and the built-in model wrote "I am sick and will have class tomorrow afternoon." Leave and
/// a later hand-in asked for in Chinese and wanted in English are written by the program as well: the day, the course and the common reasons are words it knows, and what it does
/// not know is a blank.
/// </summary>
public static partial class MailDraft
{
    private static readonly Regex WantsEnglish = new(@"[，,]?\s*(?:请|要)?用英[文语](?:来)?|英[文语](?:版)?的?(?=邮件|电邮|e-?mail|信(?!息)|消息|短信|留言|(?:请[^，,。\s]{0,3}|[病事])假|假条|延期|版)|[，,]?\s*(?:写|译|改)成英[文语]的?|[，,]\s*(?:要|得|需要|写)?是?英[文语]的?\s*(?=$|[，,。！!])", NoCase);

    private static readonly (Regex Zh, string En)[] ReasonsKnown =
    [
        (new("发高烧|高烧"), "I have a high fever"), (new("发烧|发热|低烧"), "I have a fever"), (new("流感"), "I have the flu"), (new("感冒"), "I have a cold"), (new("新冠|阳了|确诊"), "I have COVID-19"),
        (new("食物中毒"), "I have food poisoning"), (new("拉肚子|腹泻|闹肚子"), "I have an upset stomach"), (new("(?:肚子|胃).{0,3}[疼痛]"), "I have a stomach ache"), (new("头.{0,3}[疼痛]"), "I have a headache"),
        (new("骨折"), "I have a broken bone"), (new("受了?伤"), "I am injured"), (new("住院"), "I am in hospital"), (new("看牙|牙医"), "I have a dental appointment"), (new("牙.{0,3}[疼痛]"), "I have a toothache"),
        (new("看(?:病|医生)"), "I have to see a doctor"), (new("(?:去|到|上).{0,3}医院"), "I have to go to the hospital"), (new("不(?:太|大|是很)?舒服"), "I am not feeling well"), (new("生病|病了"), "I am ill"),
        (new("过敏"), "I have an allergic reaction"), (new("(?:电脑|笔记本)[^，]{0,3}(?:坏|死机|开不了)"), "my computer broke down"), (new("停电|断电|(?:家里?|宿舍|房间)没电"), "we had a power cut"), (new("断网|没网|网络?(?:断|坏)了"), "I had no internet"),
        (new("车[^，]{0,3}(?:坏|抛锚)"), "my car broke down"), (new("(?:航班|飞机|火车|大巴)[^，]{0,3}(?:延误|晚点|取消)"), "my trip was delayed"), (new("驾照|驾考|路考"), "I have a driving test"), (new("搬家|搬宿舍"), "I am moving house"),
        (new("(?:奶奶|外婆|姥姥|祖母)[^，]{0,2}(?:去世|过世|走了|不在了)"), "my grandmother passed away"), (new("(?:爷爷|外公|姥爷|祖父)[^，]{0,2}(?:去世|过世|走了|不在了)"), "my grandfather passed away"),
        (new("(?<!(?:奶奶|外婆|姥姥|祖母|爷爷|外公|姥爷|祖父)[^，]{0,2})(?:去世|过世)|奔丧|丧事"), "there was a death in my family"),
        (new("婚礼"), "I have to attend a wedding"), (new("葬礼|追悼会"), "I have to attend a funeral"), (new("(?:要|得|需要)?回(?:国|老家|家)(?!作)"), "I have to travel home"),
        (new("面试"), "I have an interview"), (new("比赛"), "I have a competition"), (new("签证"), "I have a visa appointment"), (new("家里?.{0,3}(?:有|出了?).{0,3}事"), "I have an urgent family matter"),
        (new("有(?:点|些)?急?事"), "something urgent has come up"), (new("(?:没|来不及|没法|没能)(?:有)?(?:写|做|弄|完成|准备)(?:完|好)?|时间(?:不够|来不及)|来不及"), "I have not been able to finish it in time"),
    ];

    private static readonly Dictionary<string, string> CoursesEn = new(StringComparer.Ordinal)
    {
        ["数据库"] = "database", ["数学"] = "mathematics", ["高数"] = "calculus", ["微积分"] = "calculus", ["线性代数"] = "linear algebra", ["线代"] = "linear algebra", ["概率论"] = "probability", ["概率"] = "probability",
        ["统计"] = "statistics", ["统计学"] = "statistics", ["物理"] = "physics", ["化学"] = "chemistry", ["生物"] = "biology", ["英语"] = "English", ["马来语"] = "Malay", ["编程"] = "programming", ["程序设计"] = "programming",
        ["数据结构"] = "data structures", ["操作系统"] = "operating systems", ["计算机网络"] = "computer networks", ["软件工程"] = "software engineering", ["人工智能"] = "artificial intelligence",
        ["机器学习"] = "machine learning", ["算法"] = "algorithms", ["经济学"] = "economics", ["会计"] = "accounting",
    };

    private static Letter? InEnglishOf(string said)
    {
        if (!Chinese(said) || !WantsEnglish.IsMatch(said) || said.Contains("马来", StringComparison.Ordinal)) return null;
        return Zh(WantsEnglish.Replace(said, m => m.Value[0] is '，' or ',' ? "，" : string.Empty).Trim()) is { Kind: Kind.Leave or Kind.Later } letter ? letter with { InEnglish = true } : null;
    }

    /// <summary>Every reason that was given is one the program has English words for; true as well when none was given.</summary>
    public static bool KnowsWhy(Letter letter) => Clauses(letter).All(c => WhyEn(c).Count > 0);

    /// <summary>What was given as a reason and has no English words here ("我家里的水管爆了"); null when there is nothing of the kind.</summary>
    public static string? WhyUnknown(Letter letter) => Clauses(letter).Where(c => WhyEn(c).Count == 0).ToList() is { Count: > 0 } left ? string.Join("，", left) : null;

    /// <summary>One or two plain English sentences and nothing else: no letter of its own, no question, no Chinese.</summary>
    public static bool IsReason(string? told) => told?.Trim() is { Length: > 3 and < 240 } t && !t.Any(c => c is >= '\u3000' and <= '\u9fff' or '\n' or '?' or ':') && !Regex.IsMatch(t, @"^(?:dear|hi|hello|subject|sorry|here)\b", NoCase) && Regex.IsMatch(t, "[A-Za-z]{2}");

    private static IEnumerable<string> Clauses(Letter letter) => letter.Says.Split('，', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(c => !NoWhyZh.IsMatch(c) && !PartZh.IsMatch(c));

    private static List<string> WhyEn(string clause)
    {
        if (OthersSickZh.IsMatch(clause)) return [];   // whose illness it is would be lost
        var found = new List<(int At, int End, string En)>();
        foreach (var (zh, en) in ReasonsKnown)
            if (zh.Match(clause) is { Success: true } m && !found.Any(f => m.Index < f.End && f.At < m.Index + m.Length)) found.Add((m.Index, m.Index + m.Length, en));
        return [.. found.OrderBy(f => f.At).Select(f => f.En).Distinct()];
    }

    private static string WriteEnglish(Letter letter, DateTime today, string days, string? course, bool teacher, string? told)
    {
        var why = Clauses(letter).SelectMany(WhyEn).Distinct().Take(3).ToList();
        var reason = why.Count == 0 ? string.Empty : Sentences(string.Join(" and ", why)) + " ";
        if (told is not null) reason += Sentences(told.Trim()) + " ";
        var name = course is null ? $"{Blank} (course code)" : char.IsAscii(course[0]) ? course : CoursesEn.GetValueOrDefault(course) ?? $"{Blank} (course code)";
        var last = reason.Length == 0 ? $" because {Blank} (reason)." : ".";
        if (letter.Kind == Kind.Leave)
        {
            var on = days.Length == 0 ? $"on {Blank} (date)" : days.StartsWith("from ", StringComparison.Ordinal) ? days : "on " + days;
            var length = Regex.Match(letter.Whole, @"请(?:个)?(?<n>[半一两二三四五六七八九十\d]+)个?(?<u>天|周|星期)的?[病事]?假");
            var ask = length.Success && Long(length) is { } many ? $"I would like to ask for {many} of leave{(teacher ? $" from the {name} class" : string.Empty)}, starting {on}"
                : $"I would like to ask for leave{(teacher ? $" from the {name} class" : string.Empty)} {on}";
            return Compose(letter.Mail ? $"Absence{(teacher ? $" from {name}" : string.Empty)} {on}" : null, reason + ask + last, letter.To, false, signed: true);
        }

        var thing = Regex.Match(letter.Whole, WorkZh).Value switch { "作业" or "练习" => "assignment", "实验报告" => "lab report", "报告" => "report", "论文" => "essay", "项目" => "project", _ => $"{Blank} (name of the work)" };
        var until = Regex.Matches(letter.Whole, @"(?:延(?:期|后|长)?到|推迟到|晚(?:点)?到|宽限到)(?<d>[^，,。交]{1,12})").Select(m => One(m.Groups["d"].Value, today)).FirstOrDefault(d => d is not null);
        var more = Regex.Match(letter.Whole, @"(?:晚交?|迟交?|延期|延后|延长|推迟|宽限)(?<n>[一两二三四五六七八九十\d]+)个?(?<u>天|周|星期|小时)");
        var wish = until is { } day ? $"I would like to ask for an extension for the {name} {thing} until {Day(day, today, false, null)}"
            : more.Success && Long(more) is { } much ? $"I would like to ask for an extension of {much} for the {name} {thing}"
            : $"I would like to ask for an extension for the {name} {thing} until {Blank} (date)";
        return Compose(letter.Mail ? $"Extension for the {name} {thing}" : null, reason + wish + last, letter.To, false, signed: true);

        static string? Long(Match said)
        {
            if (said.Groups["n"].Value == "半") return "half a day";
            if ((int.TryParse(said.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : SpokenTimes.NumberIn(said.Groups["n"].Value)) is not { } count || count is < 1 or > 60) return null;
            var words = new[] { "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };
            return $"{(count <= 10 ? words[count - 1] : count.ToString(CultureInfo.InvariantCulture))} {said.Groups["u"].Value switch { "天" => "day", "小时" => "hour", _ => "week" }}{(count == 1 ? string.Empty : "s")}";
        }
    }
}
