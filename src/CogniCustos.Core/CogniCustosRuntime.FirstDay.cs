using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// What somebody asks who has just unpacked the program, with little or nothing in the calendar (12-28, from the remarks of ten students who tried 1.0.22):
/// 「帮我安排一下今天」 is the study plan and no task called 「今天」, "what should i do first" gets the nearest hand-ins or, with none, how to begin.
/// </summary>
public static partial class FrameMessages
{
    /// <summary>What the program read in a picture, item by item.</summary>
    public static string T479(IReadOnlyList<string> lines) => PromptLanguage.A("图里写的是：\n- ", "In the picture:\n- ", "Dalam gambar itu:\n- ") + string.Join("\n- ", lines);

    /// <summary>What a part counts is asked of a picture that does not say it.</summary>
    public static string T480() => PromptLanguage.A("图里没有写占多少分。", "The picture does not say how much it counts.", "Gambar itu tidak menyatakan berapa peratus markahnya.");

    /// <summary>One item of a picture, and where it stands: under To confirm, in the calendar, passed, or not in yet.</summary>
    public static string T479Line(string line, string state, string? now = null) => line + state switch
    {
        "waits" when now is not null => PromptLanguage.A($"（卡片已改成 {now}，在{InterfaceNames.ToConfirm}里等着）", $" (the card was changed to {now}; it waits under {InterfaceNames.ToConfirm})", $" (kad telah diubah kepada {now}; ia menunggu di {InterfaceNames.ToConfirm})"),
        "waits" => PromptLanguage.A($"（在{InterfaceNames.ToConfirm}里等着）", $" (waiting under {InterfaceNames.ToConfirm})", $" (menunggu di {InterfaceNames.ToConfirm})"),
        "in" => PromptLanguage.A("（日历里已经有）", " (already in your calendar)", " (sudah ada dalam kalendar)"),
        "past" => PromptLanguage.A("（已过去）", " (past)", " (sudah berlalu)"),
        _ => PromptLanguage.A("（还没加进日历）", " (not in your calendar yet)", " (belum ada dalam kalendar)"),
    };

    public static string T478(string? next) => next is { Length: > 0 }
        ? PromptLanguage.A($"没有要交的任务，近处也没有考试。日历里最近的一件是：{next}。", $"No deadline and no exam is ahead. The next thing in your calendar is: {next}.", $"Tiada tarikh akhir dan tiada peperiksaan dalam masa terdekat. Perkara seterusnya dalam kalendar anda: {next}.")
        : PromptLanguage.A($"日历和任务都还空着，没有东西可以排。先告诉我一件事就行，比如「周三交实验报告」或「明天下午三点小组会」；也可以把课程计划放进「{InterfaceNames.KnowledgePage}」，我照着它回答。",
            $"Your calendar and your tasks are still empty, so there is nothing to plan yet. Tell me one thing to begin with, for example \"lab report due on Wednesday\" or \"group meeting tomorrow at 3pm\". You can also add your course plan under {InterfaceNames.KnowledgePage}, and I answer from it.",
            $"Kalendar dan tugas anda masih kosong, jadi belum ada apa-apa untuk dirancang. Beritahu saya satu perkara dahulu, contohnya \"laporan makmal perlu dihantar hari Rabu\" atau \"mesyuarat kumpulan esok pukul 3 petang\". Anda juga boleh menambah rancangan kursus di {InterfaceNames.KnowledgePage}, dan saya menjawab berdasarkannya.");
}

public sealed partial class CogniCustosRuntime
{
    private const string FdDayEn = @"(?:(?:the\s+)?(?:rest|remainder)\s+of\s+)?(?:(?:my|the|this|next|coming|whole|entire)\s+)*(?:day|today|tonight|tomorrow|afternoon|evening|morning|week|weekend|month|semester|(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:\s+(?:morning|afternoon|evening|night))?",
        FdDayZh = "(?:我的?|这个?|下个?|本|整个?|一整?|接下来的?|剩下的?|今后|未来)*(?:今天|明天|后天|今晚|明晚|今早|明早|周末|星期[一二三四五六日天]|周[一二三四五六日天]|礼拜[一二三四五六日天]|几天|两天|三天|周|星期|礼拜|个?月|学期|天)(?:早上|上午|中午|下午|晚上)?";

    private static readonly Regex
        FdDayOnly = new(@"^\s*(?:" + FdDayEn + "|" + FdDayZh + @"|\d{1,2}\s+(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*|(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*\s+\d{1,2}|\d{1,2}月\d{1,2}[日号])(?:的)?(?:学习|复习|时间|日程|安排)?\s*$", Loose),
        FdTwoAsks = new("^(?<a>[^，,？?。]{3,30}(?:什么|啥|哪些|吗|没有|事)[^，,？?。]{0,6})[，,？?。]\\s*(?:那|然后|还有)?(?<b>[^，,？?。]{3,24})[？?。]?\\s*$", RegexOptions.CultureInvariant),
        FdPlainPlan = new(@"^\s*make\s+(?:me\s+)?a\s+(?:(?:day|daily|weekly)\s+)?(?:plan|schedule)\s+for\s+(?<d>.+?)[.!\s]*$|^\s*(?:给|为)(?<d>.+?)(?:排|做|定)(?:个|一个|份|一份)?(?:计划|安排|日程)[。！!\s]*$", Loose),
        // 「我现在该先做什么」, 「我现在该干嘛」, 「今天干点什么好」, 「从哪开始」
        FdFirstZh = new(@"^\W*(?:那么?|所以|好的?|嗯|你说|你觉得|帮我看看|请问|[，,\s])*(?:我们?|咱们?)?(?:现在|今天|今晚|这会儿|接下来|目前)?(?:我们?)?(?:到底|究竟)?(?:应该|该|要|得|可以)?(?:(?:最|优)?先(?:从)?(?:干|做|弄|搞|忙)(?:些|点)?(?:什么|啥|嘛|哪(?:个|件|样|一[个件]))(?:比较|更)?(?:好)?|(?:干|做|弄)(?:些|点)?(?:什么|啥|嘛)(?:比较|更)?好|(?<=该|应该)(?:干|做|弄)(?:些|点)?(?:什么|啥|嘛)|从(?:哪|哪里|哪儿|什么)(?:一?[个件])?(?:开始|做起|下手))(?:一点)?[呢啊呀吗]?\W*$", Loose),
        FdFirstEn = new(@"^\W*(?:(?:so|and|then|ok(?:ay)?|hey|hm+|well|now)[,\s]+)*(?:what|which\s+(?:one|thing|task))\s+(?:should|shall|must|do|can)\s+(?:i|we)\s+(?:do|start(?:\s+with)?|begin(?:\s+with)?|work\s+on|tackle)(?:\s+(?:first|now|today|right\s+now|tonight|this\s+(?:morning|afternoon|evening)))+\W*$|^\W*(?:(?:so|and|then|ok(?:ay)?|hey|hm+|well|now)[,\s]+)*(?:where|what)\s+(?:should|do|shall)\s+(?:i|we)\s+(?:start|begin)\W*$", Loose);

    /// <summary>「今天」, "my day", "rest of this week", "27 Dec": days, and no name of anything.</summary>
    private static bool FdDays(string name) => FdDayOnly.IsMatch(name);

    private static readonly Regex
        FdSetUp = new(@"^(?!.*(?:笔记|指导|邮件|邮箱|提醒|日历|门户)).*?(?:(?:怎么|如何|怎样|在哪里?|哪里|要不要|需不需要|需要)[^，,。]{0,6}(?:配置|配|设置|设定|安装|装|连接|接入|接|弄|搞)[^，,。]{0,4}(?:AI|人工智能|大?模型)|(?:AI|人工智能|大?模型)[^，,。]{0,6}(?:怎么|如何|怎样|在哪里?|哪里|要不要|需不需要|需要)[^，,。]{0,4}(?:配置|配|设置|设定|安装|装|连接|接入|接|弄|搞))|^(?!.*\b(?:notes?|guidance|mail|e-?mail|reminders?|calendar|portal)\b).*?\b(?:how|where)\b.{0,24}\b(?:set\s*up|setup|configure|install|connect|get)\b.{0,16}\b(?:ai|models?|llm)\b", Loose),
        FdSenders = new(@"(?:怎么|如何|怎样|哪里|在哪).{0,16}(?:老师|讲师|导师|教授|重要).{0,8}(?:邮件|信).{0,8}(?:标|突出|单独|分开|优先|置顶|高亮)|(?:怎么|如何|怎样|哪里|在哪).{0,10}(?:标|突出|单独|分开|优先|置顶|高亮).{0,12}(?:老师|讲师|导师|教授|重要).{0,6}(?:邮件|信)|\b(?:how|where)\b.{0,24}\b(?:mark|flag|highlight|star|pin|label|prioriti[sz]e|separate)\w*\b.{0,40}\b(?:lecturers?|teachers?|professors?|profs?|supervisors?|tutors?|important)\b", Loose);

    /// <summary>What to do first of all there is; "which one should i do first", in the middle of a talk, is of the ones just named.</summary>
    private bool FdAsksFirst(string said) => AsksWhatFirst(said) && !(_talkSoFar.Count > 0 && Regex.IsMatch(said, @"\bwhich\s+one\b", Loose));

    /// <summary>「我今天有什么安排，应该先做什么」: the two questions; null for anything else.</summary>
    private static List<string>? FdAsksFirstToo(string said) => FdTwoAsks.Match(said.Trim()) is { Success: true } two && AsksWhatFirst(two.Groups["b"].Value) ? [two.Groups["a"].Value.Trim() + "？", two.Groups["b"].Value.Trim() + "？"] : null;

    /// <summary>The page the words themselves ask for (12-28: "how do i set up the ai" got the page on AI notes).</summary>
    private static string? FdPageOf(string said) => said.Length > 90 ? null : FdSetUp.IsMatch(said) ? "models" : FdSenders.IsMatch(said) ? "mail-senders" : null;

    /// <summary>No hand-in and no exam ahead: the next entry of the calendar, or, with all of it empty, how to begin.</summary>
    private async Task<ChatReply?> FdNothingAsync(string message, CancellationToken ct)
    {
        var all = await PaAllAsync(ct).ConfigureAwait(false);
        var next = (await AheadAsync(ct).ConfigureAwait(false)).OrderBy(a => a.Day).Select(a => a.Line).FirstOrDefault();
        if (next is null && all.Count > 0) return null;
        return Listed(message, FrameMessages.T478(next), next is null ? [] : [next]);
    }
}
