using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// User test, 12-24: 「用中文总结一下这段：」 over a page of a lecture was read as an entry, and the program asked what the thing is called. A sentence that asks
/// for a summary, the main points, an explanation, a translation or other words, with a pasted text beside it, puts nothing into the calendar,
/// whatever days and hours the text has. Who wants an entry says so ("加进日历", "add it to my calendar"). Seen from the form alone, so it holds for every
/// model.
/// </summary>
public static class PastedAsk
{
    private const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>
    /// The student's own words, the text beside them, and whether the text is wanted back in another form (a translation, other words) or told
    /// (a summary, the main points, an explanation). The words stand on the first line, before the first colon, on the last line, round a quotation
    /// or in front of a text on the same line. Null when the message is no such thing.
    /// </summary>
    public static (string Request, string Text, bool Rewords)? Read(string? message, DateTime today)
    {
        var all = (message ?? string.Empty).Replace("\r\n", "\n").Trim();
        if (all.Length < 16) return null;
        var lines = WorkNow.Lines(all);
        // an entry asked for in words of the student's own, first or last, comes before anything else
        if (AsksForEntry(Head(lines[0])) || lines.Count > 1 && AsksForEntry(lines[^1]) || CogniCustosRuntime.SplitAttached(all) is { } split && AsksForEntry(split.Words)) return null;
        foreach (var (request, text, last) in Splits(all, lines))
            if (Asked(request, text, last, today) is { } rewords)
                return (request, text, rewords);
        return null;
    }

    /// <summary>Whether the words ask for the summary, the points or the explanation of a text, not for the text in another form.</summary>
    public static bool Tells(string request) => Told.IsMatch(request);

    /// <summary>「把这句话改成英文」, "change this sentence so it sounds formal": the thing to be changed is a text. 「把这封邮件里的会改到周五」 changes an entry.</summary>
    public static bool Reworks(string request) => TextReworked.IsMatch(request);

    private static IEnumerable<(string Request, string Text, bool Last)> Splits(string all, IReadOnlyList<string> lines)
    {
        var colon = CogniCustosRuntime.LabelColon(all);
        if (lines.Count > 1)
        {
            var rest = string.Join("\n", lines.Skip(1));
            if (Short(lines[0])) yield return (Bare(lines[0]), rest, false);
            // "帮我总结一下：Lecture 3 …" with more lines under it
            if (colon > 0 && colon < all.IndexOf('\n') && Short(all[..colon])) yield return (Bare(all[..colon]), all[(colon + 1)..].Trim(), false);
            if (Short(lines[^1])) yield return (Bare(lines[^1]), string.Join("\n", lines.Take(lines.Count - 1)), true);
        }

        foreach (Match m in Quotation.Matches(all))
            if (all.Remove(m.Index, m.Length) is var round && Short(round)) yield return (Bare(round), m.Value[1..^1].Trim(), false);
        // a Chinese request in front of an English text, before the colon: that one may be the text's own ("帮我总结一下这段 Lecture notes for 10.301: …")
        if (InFront.Match(all) is { Success: true } front) yield return (Bare(front.Groups["r"].Value), all[front.Length..].Trim(), false);
        if (lines.Count == 1 && colon > 0 && Short(all[..colon])) yield return (Bare(all[..colon]), all[(colon + 1)..].Trim(), false);
        // a first sentence that points at what follows it
        if (FirstSaid.Match(all) is { Success: true } said) yield return (Bare(said.Groups["r"].Value), all[said.Length..].Trim(), false);
        // "… Lecture notes。用中文总结一下": what is asked stands after the last sentence of the text
        if (Behind.Match(all) is { Success: true } behind) yield return (Bare(behind.Groups["r"].Value), all[..behind.Index].Trim(), true);
    }

    private static bool? Asked(string request, string text, bool last, DateTime today)
    {
        if (request.Length == 0 || Adds(request) || ToReaders.IsMatch(request) && !ThisOne.IsMatch(request)) return null;
        // 12-24, seen in the window: "帮我把下面这句话改得更礼貌：老师我明天不来了" was looked up in the calendar because of the day in it, and nothing called 「下面这句话」 was
        // found there. What is changed is named as a text, so however short it is, it is wanted back in other words
        if (!last && Reworks(request)) return Size(text) >= 4 ? true : null;
        var (tells, rewords) = (Told.Match(request), Reworded.Match(request));
        var points = Points.IsMatch(request);
        if (!tells.Success && !rewords.Success && !(points && WorkNow.NamesRewrite(request) && !WorkNow.AsksAbout(request))) return null;
        // "Summarise the following paper in 500 words." as the last line of an assignment: nothing follows, so it is not said of this text
        if (last && Following.IsMatch(request)) return null;
        // "解释一下：TCP 和 UDP 的区别", "解释一下这个概念：死锁": a question about the course, answered from the materials
        if (Subject.IsMatch(request)) return null;
        if (!points && Elsewhere.IsMatch(request)) return null;
        // "周五前总结一下：第三章、第四章": a day in front of the word says when the student does it
        if (tells.Success && When(request, tells.Index, today)) return null;
        var size = Size(text);
        var dated = ImageEvents.DatesIn(text, today).Count > 0 || IntentFrame.AllTimes(text).Count > 0;
        // the word alone ("总结：", "Summary:") may be the heading of a notice
        if (OnlyTheWord.IsMatch(request) && (size < 40 || ImageEvents.LooksLikeNotice(text))) return null;
        // "Summarise in 500 words." under an assignment with its due date is the assignment's own
        if (last && HowLong.IsMatch(request) && HandedIn.IsMatch(text)) return null;
        var most = Explains.IsMatch(request) ? points ? 30 : 60 : points || dated ? 12 : 40;
        if (size < most || !points && !dated && !Sentences.IsMatch(text) && CogniCustosRuntime.AsksByForm(text)) return null;
        return !tells.Success;
    }

    /// <summary>A day or an hour in the same clause, before the word that says what to do.</summary>
    private static bool When(string request, int at, DateTime today)
    {
        var start = at == 0 ? 0 : request.LastIndexOfAny(['，', ',', '。', '；', ';', '.'], at - 1) + 1;
        var before = request[start..at];
        return before.Length > 1 && (ImageEvents.DatesIn(before, today).Count > 0 || IntentFrame.AllTimes(before).Count > 0);
    }

    /// <summary>Chinese characters, and two for each other word.</summary>
    private static int Size(string text) => text.Count(SearchTerms.IsCjk) + 2 * Word.Matches(text).Count;

    private static bool Short(string request) => request.Trim().Length <= (request.Count(SearchTerms.IsCjk) >= 2 ? 60 : 140);

    private static string Bare(string request) => request.Trim(' ', '\t', ':', '：', '，', ',', '、');

    private static string Head(string line) => CogniCustosRuntime.LabelColon(line) is > 0 and var c ? line[..c] : line.Length > 140 ? line[..140] : line;

    /// <summary>A line of the message that asks for an entry; a line of the pasted text ("add it to the queue", 「加到就绪队列末尾」, "Please add this to your calendar") is none.</summary>
    private static bool AsksForEntry(string line) =>
        line.Length <= 80 && !ToReaders.IsMatch(line) && (IntoCalendar.IsMatch(line) || CogniCustosRuntime.IsChangeRequest(line) && CogniCustosRuntime.OnlyAsksToAdd(line));   // "Thank you." has nothing but polite words either

    private static bool Adds(string words) => IntoCalendar.IsMatch(words) || AddsToo.IsMatch(words);

    private static readonly Regex IntoCalendar = new(
        @"(?:加|放|写|记|存|排|录|填|安排)[^，,。\n]{0,8}(?:日历|日程(?!表)|待办|任务清单|提醒)|提醒我|设[个置]?提醒"
        + @"|\b(?:remind\s+me|(?:to|in|into|on)\s+(?:(?:my|the)\s+)?(?:calendar|to-?do\w*|planner)|(?:to|in|into|on)\s+my\s+(?:schedule|tasks?)|set\s+(?:a|the)\s+reminder|ingatkan|masukkan)\b", Plain);

    /// <summary>Beside the word that asks for the summary: "总结一下，然后帮我加上", "summarise this and add it".</summary>
    private static readonly Regex AddsToo = new(@"加(?:到|进|入)|记(?:到|进)|排进|帮我(?:加|记)(?!粗)|\badd\s+(?:it|this|them|these)\b", Plain);

    private const string Zh = "总结|概括|归纳|概述|提炼|梳理|缩写|精简|翻译|解释|讲解|改写|重写|润色|复述";
    private const string En = @"summari[sz]e|sum\s+up|outline|condense|recap|explain|break\s+down|simplify";
    private const string EnOther = @"translate|paraphrase|rephrase|reword|rewrite|shorten|polish|proofread";
    private const string Below = "这|那|下面|以下|上面|以上|如下|它|全文|原文";
    private const string TheText = @"(?:this|these|it|that|(?:the\s+)?(?:following|above|below)|the\s+(?:text|passage|paragraph|notes?|lecture|message|notice|e-?mail|article|whole))\b";
    private const string Kindly = @"^\s*(?:(?:please|pls|can|could|would|will|you|help|me|to|and|then|hi|hey|ok|just|briefly|quickly|now|in|english|chinese|malay)[\s,]+)*";

    /// <summary>A text named as one: 「这段」, 「下面的内容」, 「这篇讲义」; 「这周」 and 「这个会」 are none.</summary>
    private const string ThisText = "(?:这|那|下面|以下|上面|以上)(?:的|这|那|个)?(?:一?[段篇封页则条]|些?(?:话|文字|内容|文章|讲义|笔记|通知|课文|材料|邮件))";
    private const string PointWords = "要点|重点|大纲|提纲|大意|摘要|概要|小结|总结";
    private const string EnPoints = @"(?:summary|outline|gist|overview|recap|explanation|(?:key|main)\s+(?:points?|ideas?)|takeaways|bullet\s+points?)\b";

    /// <summary>「总结一下」, 「帮我概括」, 「用中文解释这段」, "summarise this", "give me the main points", 「这段讲了什么」. A plan or a heading that only has the word
    /// ("写总结", 「这周的重点」, 「跟你说一下这周的安排」, "Write a one-page summary", "Summary of the meeting") is none.</summary>
    private static readonly Regex Told = new(
        Verbs("总结|概括|归纳|概述|提炼|梳理|解释|讲解|复述")
        + $@"|(?<!我来|(?<![给帮替])我|[跟和给]你|大家)(?:讲讲|说说|讲一?下|说一?下)\s*(?:{ThisText}|(?:这个|下面|以下|上面)\s*$)|^\s*(?:这|下面|以下|上面)[^，,。？?]{{0,10}}[讲说写](?:了|的)?是?(?:什么|啥)"
        + $@"|(?:{ThisText})[^，,。？?]{{0,8}}(?:{PointWords}|主要内容|中心思想|什么意思|[讲说写](?:了|的)?是?(?:什么|啥))|^\s*(?:这|下面|以下|上面)[^，,。？?]{{0,10}}(?:主要内容|{PointWords}|意思)是?(?:什么|啥|哪)"
        + $@"|(?:帮我|帮忙|给我|替我|请你?|麻烦你?|能不能|能否|可不可以|可以|把[^，,。]{{1,20}})[^，,。]{{0,8}}(?:列|提取|整理|找|抓|划|写|做|给|来)[^，,。]{{0,12}}(?:{PointWords})|给我(?:一[个份])?(?:{PointWords})"
        + $@"|(?:列|提取|划|找|抓)(?:出|一下)[^，,。]{{0,12}}(?:{PointWords})|(?:{PointWords})[^，,。]{{0,4}}(?:(?:列|提取|整理|找|写|划)出|列一?下)"
        + $@"|{Kindly}(?<!\w)(?:{En})(?:\s*[:.!]?\s*$|\s+(?:{TheText}|what\b|all\b|in\b|into\b|for\s+me\b|briefly\b))|\b(?:{En})\s+{TheText}"
        + $@"|\b(?:give|get|show|write|make|draw)\s+me\s+(?:[\w-]+\s+){{0,4}}{EnPoints}|\b(?:list|extract|pull\s+out|give|show)\s+(?:the\s+|some\s+|its\s+)?(?:key|main)\s+(?:points?|ideas?)\b"
        + $@"|\b(?:please|can\s+you|could\s+you|would\s+you)\b[^.,:]{{0,30}}\b{EnPoints}|\b{EnPoints}\s*(?:(?:of|for|from)\s+{TheText}|in\s+(?:english|chinese|malay|\w+\s+(?:sentences?|words|lines|points))\b|,?\s*please\b)"
        + @"|^\s*(?:summary|tl;?\s?dr)\s*$|\btl;?\s?dr\s*,?\s*please\b|\bwhat(?:'s|\s+is|\s+does|\s+are)\s+" + TheText + @"(?=.*\b(?:about|say|mean)\b)"
        + @"|\bwhat\s+(?:is|are)\s+the\s+(?:main|key)\s+(?:points?|ideas?)\b"
        + @"|\b(?:ringkas\w*|rumus\w*|terangkan|jelaskan|huraikan)\b\s*(?:ini|teks|petikan|perenggan|nota|dalam|di\s+bawah|berikut|[:.]?\s*$)", Plain);

    private static readonly Regex Reworded = new(
        Verbs("缩写|精简|翻译|改写|重写|润色")
        + $@"|{Kindly}(?<!\w)(?:{EnOther})(?:\s*[:.!]?\s*$|\s+(?:{TheText}|in\b|into\b|to\b|for\s+me\b))|\b(?:{EnOther})\s+{TheText}"
        + @"|\bterjemah\w*\b\s*(?:ini|teks|petikan|perenggan|nota|ke|dalam|di\s+bawah|berikut|[:.]?\s*$)", Plain);

    /// <summary>A sentence, a passage or a letter pointed at, and right after it (or before it) the word that asks for other words.</summary>
    private const string OwnText = "(?:这|那|下面|以下|上面|以上)(?:的|这|那|个)?(?:一?[句段篇封](?:话|文字|内容|英文|英语|中文|马来文|邮件|信|作文|句子)?|一?[条个则]?(?:话|文字|英文|句子|段落|消息|短信|邮件|信|作文|文案))";
    private static readonly Regex TextReworked = new(
        $@"{OwnText}\s*(?:给我|帮我|再|也|都|怎么|应该|要怎么|该怎么)*(?:改(?![到期在]|时间|日期)|换(?!到)|变[得成]|写[得成]|说[得成]|弄得|[译翻])"
        + $@"|(?:改|修改|检查|润色|订正)(?:一下|一改|改)?\s*(?:我的?|我写的)?{OwnText}\s*$"
        + @"|\b(?:make|change|turn|edit|fix|correct|improve|put|get|reword|rephrase)\s+(?:this|that|these|the|my)\s+(?:\w+\s+)?(?:sentences?|paragraphs?|text|message|e-?mail|lines?|wording|draft|letter|essay|caption|reply)\b(?!\s+(?:to|on|for|from)\s+(?:the\s+|next\s+|this\s+)?(?:\d|(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|tonight))", Plain);

    /// <summary>The word used as a verb: said to the assistant, or with what it is done to or how after it; "周五总结会" and "交总结报告" are neither.</summary>
    private static string Verbs(string verbs)
    {
        const string NoVerb = "(?!大?会|报告|课|班|表|好|文档|材料|[写交做发弄完])";
        return $@"(?:{verbs}){NoVerb}\s*(?:一下|一遍|下(?![周个午次])|成|出|给我|{Below})|^\s*(?:{verbs})\s*(?:{PointWords}|中心思想|主要内容)"
               + $@"|(?:帮我|帮忙|给我|替我|请你?|麻烦你?|能不能|能否|可不可以|可以|你|简单|简要|简短|大概|快速|^\s*[一两三几\d]句话|用[^，,。]{{1,8}}|(?:把|将)[^，,。]{{1,20}})\s*(?:地|来)?\s*(?:{verbs}){NoVerb}"
               + $@"|^\s*(?:{verbs})\s*[。.!！]?$";
    }

    private static readonly Regex Points = new(Below + "|" + TheText + @"|\b(?:ini|berikut|bawah|atas)\b", Plain);
    private static readonly Regex ThisOne = new(@"\bthis\b|\bit\b|这段", Plain);
    private static readonly Regex Following = new(@"下面|以下|如下|\b(?:following|below|berikut|bawah)\b", Plain);
    private static readonly Regex Explains = new(@"解释|讲解|讲讲|说说|\bexplain\b|\bterangkan\b|\bjelaskan\b|\bhuraikan\b", Plain);
    private static readonly Regex Subject = new(@"问题|[这道]题|概念|名词|术语|[单个这]词|公式|代码|算法|区别|\b(?:questions?|terms?|concepts?|formulas?|code|difference|soalan|konsep)\b|\b(?:this|the|these)\s+words?\b", Plain);
    private static readonly Regex Elsewhere = new(@"第\s*[一二三四五六七八九十\d]+\s*[章节课讲周单]|《|\b(?:chapter|lecture|unit|week|section|page|assignment|lab|bab)\s*\d", Plain);
    private static readonly Regex OnlyTheWord = new($@"^\s*(?:{Zh}|summary|tl;?\s?dr|outline|{En}|{EnOther})\s*$", Plain);

    private static readonly Regex HowLong = new(@"\d{3,}\s*(?:words?\b|字)|\bpages?\b|\d\s*页", Plain);
    private static readonly Regex HandedIn = new(@"截止|前交|[提上]交|\b(?:due|deadline|submit|submission|hand\s+in)\b", Plain);

    /// <summary>What a notice or an assignment says to the people who read it.</summary>
    private static readonly Regex ToReaders = new(
        @"各位|同学们|请于|提交|上交|不少于|字以上|\byour\b|\byou\s+(?:must|should|need|have\s+to)\b|\bstudents?\b|\bsubmit\b|\bhand\s+in\b|\bdue\b", Plain);

    private static readonly Regex Quotation = new(@"「[^」]{12,}」|『[^』]{12,}』|“[^”]{12,}”|""[^""]{12,}""", RegexOptions.CultureInvariant);

    private static readonly Regex InFront = new(@"^(?<r>[^A-Za-z\n]{4,48}?)[\s，,。.:：]*(?=[A-Za-z][^\u4e00-\u9fff]{60})", Plain);

    private static readonly Regex FirstSaid = new(
        $@"^(?<r>[^，,。.:：\n]{{0,30}}(?:{Below}|\b(?:this|following)\b)[^，,。.:：\n]{{0,20}}(?:[，,]\s*(?:用|要|写|不|in\b)[^，,。.\n]{{1,14}})?)[，,。.]\s*(?=.{{40}})", Plain);

    private static readonly Regex Behind = new($@"(?<=[。.!！?？”""）)\]\w]\s*)(?<r>(?:请|帮|麻烦|用|把|将|给我|{Zh})[^A-Za-z。\n]{{1,40}})$|(?<=[。.!！?？]\s+)(?<r>(?:please|can\s+you|could\s+you|{En}|{EnOther})\b[^\n]{{2,80}})$", Plain);

    /// <summary>More than one sentence or line.</summary>
    private static readonly Regex Sentences = new(@"[。！？!?\n]\s*\S|\.\s+\S", RegexOptions.CultureInvariant);

    private static readonly Regex Word = new(@"[A-Za-zÀ-ÿ]+(?:['’-][A-Za-z]+)*", RegexOptions.CultureInvariant);
}
