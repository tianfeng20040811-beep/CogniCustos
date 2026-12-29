using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-26: what a student asks to be written that is no message for somebody: questions to practise with, an outline, a list, a few lines for a photo, a speech. Through the chat with its tools the model on
/// this computer said "I am writing it for you now" and nothing came. Here it is asked for with an instruction of its own and no tool in reach, and what is asked about it afterwards is answered from it.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The last such text, for as long as it is talked of.</summary>
    private Piece? _piece;

    /// <param name="From">What it was made from: the pages of a lecture, or what a course is about.</param>
    /// <param name="Wish">The first wish, which holds the subject: "harder" and "two more" stay with it.</param>
    private sealed record Piece(string Text, int Turn, bool Questions, string From, string Wish, IReadOnlyList<KnowledgeHit> Hits);

    /// <summary>The wish for questions whose subject was asked for (T360), and when.</summary>
    private (string Said, int Turn)? _subjectAsked;

    private static readonly Regex
        PiQuizEn = new(@"^\W*(?:(?:(?:and|so|ok(?:ay)?|now|then|hey|please|pls|kindly|(?:can|could|will|would)\s+(?:you|u)|i\s+(?:want|need)\s+you\s+to|let['’]?s|help\s+me(?:\s+to)?)[,\s]+)*)(?:(?:quiz|test)\s+(?:me|us)\b|(?:i\s+(?:want|need)|(?:give|make|ask|write|create|generate|set|prepare|show|send)(?:\s+(?:me|us|up))?|do\s+you\s+have|any|got)\s+(?:(?:some|a\s+few|a\s+couple\s+of|\d{1,2}|one|two|three|four|five|six|seven|eight|nine|ten|more|another|any|new|short|easy|easier|hard|harder|quick|practi[cs]e|quiz|exam|mock|revision|multiple[-\s]choice|mcq|true\s+or\s+false|true[-/]false|open|sample|test|study|review)\s+)*(?:(?:questions?|problems?|exercises)\b(?<=(?:practi[cs]e|quiz|exam|mock|revision|choice|mcq|false|open|sample|test|study|review|\d|one|two|three|four|five|six|seven|eight|nine|ten|some|few|of|more|another|easy|hard|new|short|me|us|easier|harder|quick)\s+(?:questions?|problems?|exercises))|mcqs?\b))", Loose),
        PiQuizZh = new(@"考考我|考我(?:几|一下|[一两二三四五六七八九十]|\d|这)|测(?:一?测|试一下)我|(?<!在|没|不会|不想)(?:出|来|给我|写|做|生成|整|弄)(?!了|过|完|好|不|错|对)(?:点儿?|几|[一两二三四五六七八九十]|\d{1,2}|一些|一点|多)*(?:道|个|些|份)?[^，,。？?]{0,14}?(?:道[^，,。？?]{0,12}?题目?|(?:选择|判断|填空|简答|问答|练习|测试|测验|模拟|复习|思考)题)(?!是|的答案|怎么|在哪|做完|写完|交)|出(?:点儿?|些|一些|几个|一点)?(?:小)?题(?!目)", RegexOptions.CultureInvariant),
        // questions that are put to somebody, and are none to practise with
        PiForOthers = new(@"\bto\s+ask\b|\b(?:survey|interview|questionnaire|poll|icebreakers?)\b|问卷|采访|访谈|面试|问老师|问他|问她|请教", Loose),
        PiChoice = new(@"\bmultiple[-\s]choice\b|\bmcqs?\b|选择题", Loose),
        PiCount = new(@"(?<!\d)(?<n>\d{1,2})(?!\d|\s*(?:am|pm|:|月|日|号|点|周|week))|\b(?<w>one|two|three|four|five|six|seven|eight|nine|ten|a\s+couple)\b|(?<z>[一两二三四五六七八九十])(?=\s*(?:道|个|条|题))", Loose),
        PiFillerEn = new(@"\b(?:quiz|test|me|us|give|make|ask|write|create|generate|set|prepare|show|send|some|few|couple|of|more|another|any|new|practi[cs]e|exam|mock|revision|multiple|choice|mcqs?|true|or|false|questions?|problems?|exercises?|please|pls|can|could|will|would|you|now|ok|okay|so|and|then|for|to|with|the|a|an|my|answers?|on|about|hard|harder|easy|easier|short|quick|again|i|need|want|it|this|that|them|these|something|anything|do|have|got|let|lets|help|one|two|three|four|five|six|seven|eight|nine|ten|open|sample|study|review|hey|up|at|end|too|also|first|only)\b|[^A-Za-z]", Loose),
        PiFillerZh = new(@"考考|测测|测一测|测试一下|考|测|出|来|给|帮|我们?|几|道|个|些|份|点儿?|再|多|选择|判断|填空|简答|问答|练习|测验|模拟|复习|思考|题目?|的|练练|试试|练手|练一练|做做|做|写|生成|整|弄|吧|呗|啊|呢|吗|一下|请|麻烦|能不能|可以|可不可以|答案|附上?|带|难|简单|容易|小|新|这|那|它|想|要|[一两二三四五六七八九十]|[\s\p{P}\p{S}\d]", RegexOptions.CultureInvariant),
        // "harder", "two more", "another one", 「再来两道」, 「难一点」 behind such a text
        PiMoreEn = new(@"^\W*(?:(?:ok(?:ay)?|and|now|then|please|pls|(?:can|could|will)\s+(?:you|u)|make\s+(?:it|them|that|this|these)|give\s+me|show\s+me|write|i\s+(?:want|need)|do|a\s+(?:bit|little)|a\s+lot|much|even|too|something|some|the)[,\s]+)*(?:(?:(?:a\s+(?:bit|little)|much|even)\s+)?(?:harder|easier|simpler|shorter|longer|funnier|sadder|happier|clearer|(?:more|less)\s+(?:difficult|advanced|basic|formal|fun(?:ny)?|detailed|serious|simple|casual|poetic))(?:\s+(?:ones?|questions?|version))?|(?:(?:one|two|three|four|five|\d{1,2}|some|a\s+few)\s+)?more(?:\s+(?:questions?|of\s+(?:them|those|these)|like\s+(?:that|this|these)))?|another\s+(?:one|question|version|few)|(?:the\s+)?next\s+(?:one|question))(?:\s+(?:please|pls|now|then|too))*\W*$", Loose),
        PiMoreZh = new(@"^\W*(?:那|好的?|嗯|请|帮我|能不能|可以|可不可以|把它|把这个|给我|写|改|弄|变|要|出|来|再|换成?|更)*(?:(?:难|简单|容易|短|长|有趣|搞笑|好玩|正式|口语化?|活泼|幽默|详细|押韵|伤感|轻松)(?:一点儿?|点儿?|一些|些)(?:的|版)?|(?:(?<=再(?:来|出|写|给我|加|要)?)(?:[几一两二三四五六七八九十]|\d{1,2})(?:道|个|首|段|条|题|份)(?:题目?)?(?:新的)?|(?<=(?:换|下|另)(?:一)?)(?:道|个|首|段|题)|(?<=再)(?:来|出)(?:点儿?|一些|些)(?:题)?))(?:吧|呗|呢|啊|吗|可以吗)?\W*$", RegexOptions.CultureInvariant),
        // 「第一题的答案是什么」, "what's the answer to number 2", "show me the answers", "is 3 B?"
        PiAnswerOf = new(@"\banswers?\b[^?]{0,24}?\b(?:question|number|no\.?|q)?\s*(?<n>\d{1,2})\b|\b(?:question|number|no\.?|q)\s*(?<n>\d{1,2})\b[^?]{0,16}\banswers?\b|第\s*(?<n>\d{1,2}|[一二三四五六七八九十])\s*(?:道|个)?题?[^，,。？?]{0,6}答案|答案[^，,。？?]{0,4}第\s*(?<n>\d{1,2}|[一二三四五六七八九十])\s*(?:道|个)?题", Loose),
        PiOfIt = new(@"\b(?:question|number|no\.?|q)\s*\d{1,2}\b|\b(?:the\s+)?(?:first|second|third|fourth|fifth|last)\s+(?:question|one)\b|\banswers?\b|第\s*(?:\d{1,2}|[一二三四五六七八九十])\s*(?:道|个)?题|最后一?(?:道|个)?题|答案|对不对|对了吗|我(?:选|答|觉得是)|\bi\s+(?:think|say|choose|pick|guess)\b|\bis\s+it\s+[a-d]\b|^\W*(?:\d{1,2}\s*[.)、:：]?\s*[a-d]\b[\s,;，；]*)+\W*$|^\W*[a-d]\W*$", Loose),
        PiAnswerHead = new(@"(?mi)^\s*(?:the\s+)?(?:answers?(?:\s+key)?|答案)\s*[:：]?\s*$", RegexOptions.CultureInvariant),
        PiAnswerInline = new(@"(?i)(?:^|(?<=[\s。.？?）)]))[ \t]*(?:correct\s+)?(?:answers?|正确答案|答案)\s*[:：]\s*(?<a>\S[^\n]*)$", RegexOptions.CultureInvariant | RegexOptions.Multiline),
        PiNumbered = new(@"(?m)^\s*(?<n>\d{1,2})\s*[.)、．:：]\s*(?<t>\S[^\n]*)$", RegexOptions.CultureInvariant),
        // "I will write it for you now", 「好的，正在为您生成 5 道练习题。」: said, and nothing written
        PiOnlySays = new(@"^\s*(?:(?:sure|ok(?:ay)?|certainly|of\s+course|great|got\s+it|understood|好的?|明白了?|没问题|当然|收到)[^\p{L}\p{N}]*)*(?:(?:i(?:['’]?ll|\s+will|['’]?m\s+going\s+to|\s+am\s+going\s+to|\s+can)|let\s+me|please\s+(?:provide|give|share|copy|paste|tell))\b|(?:我)?(?:正在|马上|这就|稍等|请稍)|我(?:来|会|将)|请(?:提供|告诉|先))[^\n]{0,260}\s*$", Loose),
        PiOldWay = new(@"\b(?:summari[sz]e|summary|translate|proof\s*read|rephrase|rewrite|reword|correct|fix|grammar|check)\b|总结|概括|归纳|摘要|翻译|改写|润色|改错|语法|校对|检查|梳理", Loose),
        PiNoSubjectEn = new(@"\b(?:presentation|speech|talk|slides?|project|essay|report|agenda|meeting)\b(?!.*\b(?:about|on|of|for\s+[A-Z]{2,4}\d)\b)", Loose),
        PiNoSubjectZh = new(@"^(?!.*(?:关于|主题是|题目是|内容|讲(?!稿|话|义)|介绍|说的?是|围绕|讨论)).*(?:展示|演讲|汇报|发言|报告|项目|作文|议程)", RegexOptions.CultureInvariant),
        // what cannot be written before something is said: a title, a conclusion, an abstract
        PiNeedsMatter = new(@"\b(?:titles?|conclusions?|abstracts?)\b|标题|结论|摘要", Loose),
        PiMatterEn = new(@"\b(?:write|draft|make|create|compose|give|come|up|with|think|of|suggest|i|need|want|me|us|you|can|could|please|pls|help|to|a|an|the|my|our|some|another|one|two|three|four|five|\d+|titles?|ideas?|conclusions?|abstracts?|for|report|essay|paper|project|assignment|presentation|slides?|thesis|lab|good|nice|catchy|short|short(?:er)?|and|so|ok|now|then|it|this|that|by|in|on|next|week|today|tomorrow|tonight|(?:mon|tues|wednes|thurs|fri|satur|sun)day|english|chinese|malay)\b|[^A-Za-z]", Loose),
        PiMatterZh = new(@"帮我|给我?|为|我们?的?|这份|这个|写|想|起|拟|来|做|出|一?下|标题|结论|摘要|报告|论文|作业|项目|实验|演讲|展示|文章|作文|好的?|请|麻烦|能不能|可以|吗|吧|呢|的|用|中文|英文|[一两二三四五几\d]?(?:个|段|篇|条|份)|[一两二三四五几]|[\s\p{P}\d]", RegexOptions.CultureInvariant),
        PiCards = new(@"\bflash\s*cards?\b|闪卡|记忆卡", Loose),
        PiNames = new(@"\btitles?\b|\bnames?\b|\bslogans?\b|\btaglines?\b|\bideas?\b|标题|(?:队|组|项目|应用|小组)名|名字|口号", Loose),
        PiRows = new(@"\b(?:check)?lists?\b|\bagendas?\b|\boutlines?\b|\bcheat\s*sheets?\b|\bhashtags?\b|\bsteps?\b|清单|列表|提纲|大纲|议程|标签|步骤", Loose),
        PiShares = new(@"分(?:一?下|配一?下|个)?工|分配一?下?(?:任务|工作)", RegexOptions.CultureInvariant),
        PiDuty = new(@"^\W*(?:(?:and|so|but|oh|then|also)[,\s]+)*(?:i|we)\s+(?:still\s+|also\s+|really\s+)?(?:need|have|must|should|got|gotta|want|am\s+going|['’]?m\s+going)\s*(?:to\s+)?(?:write|draft|make|prepare|finish|do|start)\b|我们?(?:还|也|今天|得|要|需要|必须|应该|想)*(?:要|得|需要|必须|应该)(?:去|开始|赶紧)?(?:写|做|准备|拟|想)", Loose),
        PiList = new(@"\b(?:check)?lists?\b|清单|列表|列(?:一下|出|个|成)", Loose);

    /// <summary>"quiz me on transactions", 「给我出两道选择题」: questions to practise with are wanted.</summary>
    private static bool ExerciseAsked(string said) => said.Length <= 200 && !said.Contains('\n') && (said.Any(SearchTerms.IsCjk) ? PiQuizZh : PiQuizEn).IsMatch(said) && !PiForOthers.IsMatch(said) && !HourSaid.IsMatch(said)
        && !Regex.IsMatch(said, @"\bremind\b|提醒|老师[^，,。]{0,4}出|\b(?:add|move|cancel)\b|日历|任务", Loose);

    /// <summary>"harder", 「再来两道」: about the text just written, which was the last thing in the talk.</summary>
    private bool MorePiece(string said) => _piece is { } piece && _wrote == piece.Text && _turnNo - piece.Turn <= 3 && said.Length <= 60 && (said.Any(SearchTerms.IsCjk) ? PiMoreZh : PiMoreEn).IsMatch(said);

    /// <summary>Whether the library holds anything that is no course plan: then questions are made from its pages, the older way.</summary>
    private bool LecturesThere() => KnowledgeStore is { } kb && PaDocuments(kb) is { Count: > 0 } files && (files.Count > 6 || Plans(files, kb).Select(p => p.Document.Id).Distinct().Count() < files.Count);

    /// <summary>Whether a text that is wanted is one of these: no message for somebody, no text that was brought along, nothing that is looked up in the materials, no whole assignment.</summary>
    private bool PieceWanted(string said, Meaning read) => read.Kind == MeaningReader.Text && !PiDuty.IsMatch(said) && !WorkNow.BringsText(said) && !PiOldWay.IsMatch(said) && !HomeworkAsked(said) && !MailDraftOwn(said)
        && (_wrote is null || _piece?.Text == _wrote) && !(MeantStudyText.IsMatch(said) && LecturesThere());

    // "write a poem about ...", "3 title ideas for my report", 「给我的报告想三个标题」, 「给组员分一下工」: by its form, with no call for what it means
    private static readonly Regex
        PiFormEn = new(@"^\W*(?:(?:(?:and|so|ok(?:ay)?|now|then|hey|please|pls|kindly|also|just)|(?:can|could|will|would)\s+(?:you|u)|help\s+me(?:\s+to)?|i\s+(?:want|need)\s+you\s+to)[,\s]+)*(?:(?:(?:write|draft|make|create|compose|generate|prepare|give|come\s+up\s+with|think\s+of|suggest|i\s+(?:need|want))\s+(?:me\s+|us\s+|up\s+)?(?:(?:a|an|the|my|our|some|another|one|two|three|four|five|six|seven|eight|nine|ten|\d{1,2})\s+)|(?:an?|some|another|one|two|three|four|five|six|seven|eight|nine|ten|\d{1,2})\s+(?!.*\b(?:is|are|was|were|has|have)\b))(?:[A-Za-z'’-]+\s+){0,3}?(?:poems?|haikus?|limericks?|rap|songs?|lyrics|stor(?:y|ies)|outlines?|agendas?|speech(?:es)?|toasts?|captions?|slogans?|taglines?|titles?(?:\s+ideas?)?|(?:team|group|project|app)\s+names?|name\s+ideas?|flash\s*cards?|cheat\s*sheets?|(?:birthday|thank[-\s]you|greeting|christmas|farewell|get[-\s]well)\s+cards?|bios?|(?:self[-\s])?introductions?|opening(?:\s+lines?)?|closing(?:\s+lines?)?|conclusions?|abstracts?|paragraphs?|dialogues?|jokes?|riddles?|recipes?|mnemonics?|templates?|hashtags?|posts?|tweets?|scripts?|(?:python|java|sql|c|c\+\+|javascript|html|css|r|matlab)\s+(?:code|functions?|quer(?:y|ies)|programs?|scripts?|snippets?|pages?|class(?:es)?|examples?)|code(?!\s+review)|quer(?:y|ies)|functions?|regex(?:es)?|(?:packing|shopping|grocery|check|reading|revision|to-bring)[-\s]*lists?|lists?\s+of\s+(?:things|questions|ideas|foods?|games|books|topics|songs|words|steps|reasons))\b|(?:cheat\s*sheets?|flash\s*cards?|mnemonics?|outlines?|(?:title|slogan|name|caption)\s+ideas?|(?:packing|shopping|check)\s*lists?)\s+(?:for|on|about|of)\b)", Loose),
        PiFormZh = new(@"^\W*(?:那|好的?|请|麻烦|你?能不能|可以|可不可以|再|顺便)*(?:(?:你|帮|给|替|为)(?:我们?|组员|大家|[^，,。]{1,12}?))?(?:写|编|作|做|想|起|拟|列|出|来|弄|设计|准备|生成|整理)(?:一?下)?(?!了|过|完|好)(?:出|成|个|一|首|段|篇|份|张|条|几|两|三|四|五|六|七|八|九|十|\d{1,2}|些|句|点|组|套|[^，,。]{0,14}?的)*[^，,。]{0,10}?(?:诗(?!人)|故事|提纲|大纲|议程|演讲稿|发言稿|讲稿|稿子|文案|朋友圈|(?:复习|购物|行李|检查|物品|东西)?清单|闪卡|记忆卡|口号|标题|(?:队|组|项目|小组|应用)名|台词|剧本|祝福(?:语)?|祝词|贺卡|简介|自我介绍|开场白|结束语|结论|摘要|段落|一段话|几句话|一句话|句子|对话|笑话|谜语|歌词|菜谱|食谱|代码|函数|查询语句|正则|口诀|顺口溜|模板|帖子|小红书|标签|分工(?:表)?)|(?:给|帮|替|为)[^，,。]{1,10}?(?:分(?:一?下|个)?工(?!作)|分配一?下?(?:任务|工作))|^\W*(?:请|帮我)?分一?下工(?!作)", Loose),
        PiOwnData = new(@"\b(?:due|deadlines?|my\s+(?:tasks?|exams?|class(?:es)?|appointments?|week|day|schedule|calendar|to[-\s]?dos?|assignments?)|upcoming|remind(?:ers?)?)\b|截止|待办|日程|提醒|日历|我的任务|任务清单", Loose);

    /// <summary>A text of a kind that has a name, asked for in so many words, for nobody else, with no day it is to be done on.</summary>
    private bool PieceByForm(string said) => said.Length is >= 5 and <= 260 && !said.Contains('\n') && (said.Any(SearchTerms.IsCjk) ? PiFormZh : PiFormEn).IsMatch(said) && !PiOwnData.IsMatch(said) && !PiOldWay.IsMatch(said) && !MeantForSomebody.IsMatch(said)
        && !WorkNow.BringsText(said) && !HomeworkAsked(said) && !MailDraftOwn(said) && !SaysDay(said) && !HourSaid.IsMatch(said) && !(MeantStudyText.IsMatch(said) && LecturesThere()) && NotesNotThere(said) is null && !said.EndsWith('?') && !AsksByForm(said);

    /// <summary>The form the model is to keep, by the kind of the text: points on lines of their own, so many of them, cards with their answers.</summary>
    private static string FormOf(string typed, bool chinese, int? count)
    {
        if (PiCards.IsMatch(typed)) return chinese ? $"要求：{count ?? 5} 张卡，从 1 编号，一行一张：正面的问题，然后「 — 」，然后背面的短答案。" : $"Wanted: {count ?? 5} cards, numbered from 1, one on each line: the question of the front, then \" — \", then the short answer of the back.";
        if (PiShares.IsMatch(typed)) return chinese ? $"要求：{(count is { } people ? $"正好 {people} 份，一人一份" : "一人一份")}，从 1 编号，一行一份，写清楚做什么；没说名字就写「成员 1」「成员 2」。" : $"Wanted: {(count is { } heads ? $"exactly {heads} parts, one for each person" : "one part for each person")}, numbered from 1, one on each line.";
        if (PiNames.IsMatch(typed)) return chinese ? $"要求：{(count is { } names ? $"正好 {names} 个" : "三个，都不一样")}，从 1 编号，一行一个，前后都不要别的话。" : $"Wanted: {(count is { } titles ? $"exactly {titles}" : "three different ones")}, numbered from 1, one on each line, and nothing else.";
        if (PiRows.IsMatch(typed)) return chinese ? $"要求：一行一条，每条一句短话{(count is { } points ? $"，正好 {points} 条" : string.Empty)}，从 1 编号，前后都不要别的话。" : $"Wanted: a list with one short point on each line{(count is { } rows ? $", exactly {rows}" : string.Empty)}, numbered from 1, and nothing before or after it.";
        return string.Empty;
    }

    /// <summary>"i need a title for my report", 「写个结论」: nothing says about what, and what came of it was made up.</summary>
    private static bool LacksMatter(string typed, bool chinese) => PiNeedsMatter.IsMatch(typed) && (chinese ? PiMatterZh : PiMatterEn).Replace(typed, string.Empty).Length < (chinese ? 2 : 3);

    /// <summary>「数据库的索引」 behind "which subject and topic?": the wish from before, with its subject. Null when something else is said.</summary>
    private string? SubjectOfPiece(string said)
    {
        if (_subjectAsked is not { } asked || _turnNo - asked.Turn != 1 || said.Length > (ExerciseAsked(asked.Said) ? 80 : 240) || AsksByForm(said) || said.EndsWith('?') || said.EndsWith('？') || SaysWhen(said) || HourSaid.IsMatch(said) || RkPutsDown.IsMatch(said) && !said.Contains('记')
            || ChangeAsked.IsMatch(said) && ExerciseAsked(asked.Said) || RefusesOnly(said) || ThanksAlone.IsMatch(said) || AgreesOnly.IsMatch(said) || ExerciseAsked(said)) return null;
        var subject = Regex.Replace(said.Trim().TrimEnd('.', '。', '!', '！', ' '), @"^(?:(?:about|on|maybe|just|something\s+(?:on|about)|the)\s+|关于|就|考|那就|要)+", string.Empty, Loose);
        return subject.Length < 2 ? null : asked.Said.Any(SearchTerms.IsCjk) ? $"{asked.Said.TrimEnd('。', '！', '？', ' ')}，关于{subject}" : $"{asked.Said.TrimEnd('.', '!', '?', ' ')}, about {subject}";
    }

    private static bool MailDraftOwn(string said) => MailDraft.Read(said) is { Kind: MailDraft.Kind.Leave or MailDraft.Kind.Later };

    private static readonly Regex MeantStudyText = new(@"\b(?:notes?|explain|chapter|lecture|topic|revision|study|exam|concept)\b|笔记|讲义|章|复习|考点|知识点|概念", Loose);

    /// <summary>One of these texts. <paramref name="wish"/> is what the sentence was read as, when it leans on the talk. Null when nothing came of it; then it goes on as before.</summary>
    private async Task<ChatReply?> PieceAsync(string typed, string? wish, bool questions, CancellationToken ct)
    {
        if (OnDevice.Reasoning(Models) is not { } model) return null;
        typed = typed.Trim();
        var chinese = typed.Any(SearchTerms.IsCjk);
        var old = _piece is { } last && _wrote == last.Text ? last : null;
        var ownTongue = old is null || chinese == old.Text.Any(SearchTerms.IsCjk) ? null : chinese ? "en" : "zh";
        var into = TextInEnglish.IsMatch(typed) || typed.Length <= 16 && Regex.IsMatch(typed, @"英文|英语|\benglish\b", RegexOptions.IgnoreCase) ? "en" : TextInChinese.IsMatch(typed) || typed.Length <= 16 && Regex.IsMatch(typed, @"中文|华文|汉语|\b(?:chinese|mandarin)\b", RegexOptions.IgnoreCase) ? "zh"
            : TextInMalay.IsMatch(typed) ? "ms" : ownTongue ?? (AnswerLanguage.IsMalaySaid(typed) ? "ms" : chinese ? "zh" : "en");
        questions |= old is { Questions: true };
        var shorter = old is not null && TextShorter.IsMatch(typed);
        var topic = (chinese ? PiFillerZh : PiFillerEn).Replace(typed, string.Empty);
        var before = _talkSoFar.Where(t => _turnNo - t.Turn <= 3 && FrameClock() - t.At <= TimeSpan.FromMinutes(10)).TakeLast(2).ToList();
        var (course, hits) = (string.Empty, (IReadOnlyList<KnowledgeHit>)[]);
        var notInFiles = false;
        // "harder", "two more": from the same pages, about the same subject
        if (old is not null && topic.Length < (chinese ? 2 : 3)) (course, hits) = (old.From, old.Hits);
        if (questions && old is null)
        {
            var lecture = await LecturePagesAsync(typed, topic.Trim(), ct).ConfigureAwait(false);
            if (lecture.Which.Count > 0) { _subjectAsked = (typed, _turnNo); return Program(typed, FrameReply(FrameMessages.T362(lecture.Which.Select(ShownName).ToList())), "piece"); }
            (hits, notInFiles) = (lecture.Hits, lecture.NotThere);
            if (lecture.Text.Length > 0) course = (chinese ? $"讲义《{ShownName(lecture.File!)}》：\n" : $"The lecture \"{ShownName(lecture.File!)}\":\n") + lecture.Text + "\n\n";
        }

        if (course.Length == 0 && (old is null || topic.Length >= (chinese ? 2 : 3)) && (questions || MeantStudyText.IsMatch(typed))) course = await CourseLineAsync(typed, chinese, ct).ConfigureAwait(false);
        if (questions && old is null && course.Length == 0 && topic.Length < (chinese ? 2 : 3) && before.Count == 0) return NoSubject();
        ChatReply NoSubject() { _subjectAsked = (typed, _turnNo); return Program(typed, FrameReply(FrameMessages.T360()), "piece"); }

        if (!questions && old is null && LacksMatter(typed, chinese) && !(before.Count > 0 && wish is { Length: > 0 } && !LacksMatter(wish, wish.Any(SearchTerms.IsCjk))))
        {
            _subjectAsked = (typed, _turnNo);
            return Program(typed, FrameReply(FrameMessages.T364()), "piece");
        }

        var count = PiCount.Match(typed) is { Success: true } n ? n.Groups["n"].Success ? int.Parse(n.Groups["n"].Value, CultureInfo.InvariantCulture)
            : n.Groups["w"].Success ? n.Groups["w"].Value.ToLowerInvariant() is var word && word.EndsWith("couple", StringComparison.Ordinal) ? 2 : Array.IndexOf(["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"], word)
            : "一二三四五六七八九十".IndexOf(n.Groups["z"].Value[0]) is >= 0 and var at ? at + 1 : 2 : 5;
        count = Math.Clamp(count, 1, 20);
        var choice = PiChoice.IsMatch(typed) || old is { Questions: true } && Regex.IsMatch(old.Text, @"(?m)^\s*D\s*[.)、．]");
        var wanted = questions
            ? chinese ? $"要求：{(old is null ? string.Empty : "照学生这句话改；上一段里的题一道都不要再写。")}{count} 道新的{(choice ? "选择题，每题下面四个选项 A 到 D，一行一个" : "练习题")}，从 1 编号；题目全部写完以后，另起一行写「答案：」和每题的答案。"
                : $"Wanted: {(old is null ? string.Empty : "do what the student says now; none of the questions of the last text again; ")}{count} new {(choice ? "multiple choice questions, each with four choices A to D on lines of their own" : "questions to practise with")}, numbered from 1; after the last question the line \"Answers:\" and the answers."
            : FormOf(typed, chinese, PiCount.IsMatch(typed) && count > 1 ? count : null) + ((chinese ? PiNoSubjectZh : PiNoSubjectEn).IsMatch(typed) && wish is null ? chinese ? "学生没有说主题：主题的地方写成 [主题]，不要自己编。" : " The student did not say what it is about: write [topic] in that place and do not make one up." : string.Empty);
        // nothing says what the questions are to be about: the model looks at the talk, and says so when that has no subject either
        if (hits.Count > 0) wanted += chinese ? "题目和答案都只用上面讲义里写到的内容。" : " Questions and answers only from what the lecture above says.";
        var none = questions && old is null && topic.Length < (chinese ? 2 : 3) && course.Length == 0;
        if (none) wanted += chinese ? "要是上面的对话里没有一个可以学的主题，就只写：没有主题" : " When the talk above has no subject to learn, write only: NO SUBJECT";
        var user = course + (old is not null ? (chinese ? $"学生先前要的：{old.Wish}\n上一段：" : $"What the student wanted first: {old.Wish}\nThe last text: ") + old.Text + "\n" : string.Concat((questions && hits.Count > 0 ? [] : before).Select(b => chinese ? $"学生：{WorkNow.OneLine(b.Said, 200)}\n助手：{WorkNow.OneLine(b.Answer, 300)}\n" : $"The student: {WorkNow.OneLine(b.Said, 200)}\nAnswer: {WorkNow.OneLine(b.Answer, 300)}\n")))
            + (chinese ? "学生：" : "The student: ") + typed + (wish is { Length: > 4 } && !wish.Trim('。', '.', ' ').Equals(typed.Trim('。', '.', ' '), StringComparison.OrdinalIgnoreCase) ? (chinese ? "\n意思是：" : "\nThat is: ") + wish : string.Empty) + (wanted.Length > 0 ? "\n" + wanted : string.Empty);
        for (var i = 0; i < 2; i++)
        {
            string text, by;
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(100));
                var came = await ModelCalls.CompleteAsync(model, MeaningReader.Piece(chinese && into == "zh", into == "zh" ? "Chinese" : into == "ms" ? "Malay (Bahasa Melayu, as used in Malaysia)" : "English"),
                    user + (i == 0 ? string.Empty : chinese ? "\n现在就把内容写出来，第一个字就是内容。" : "\nWrite the text itself now, from the first word on."), limit.Token, Models as ModelRouter).ConfigureAwait(false);
                (by, text) = (came.ServedBy.Id, AgentProtocol.Parse(came.Text) is { Kind: AgentProtocol.Kind.Answer } parsed ? parsed.Text : came.Text);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log?.Invoke("a piece: " + ex.GetType().Name);
                return null;
            }

            text = TextFrame.Replace(text.Replace("\r", string.Empty, StringComparison.Ordinal).Trim(), string.Empty).Replace("**", string.Empty, StringComparison.Ordinal).Trim();
            Log?.Invoke($"a piece: {WorkNow.OneLine(text, 240)}");
            if (none && Regex.IsMatch(text, @"^\W*(?:NO\s+SUBJECT|没有主题)", RegexOptions.IgnoreCase)) return NoSubject();
            // 「画一个规范化的思维导图」 came as "[主题] … 二级分支": what it is about was said, so it is written
            if (!questions && (topic.Length >= (chinese ? 2 : 3)) && Regex.Matches(text, @"\[[^\]\n]{1,24}\]").Count >= 2 && !WorkNow.Sends(typed))
            {
                if (i == 0) { user += chinese ? "\n不要用方括号留空，也不要写「一级分支」这种字：直接写出这个主题真正的内容，每一条都要有具体的词。" : "\nNo brackets and no empty places: write the real content of this subject, with its own words in every line."; continue; }
                var filled = text.Split('\n').Where(l => !Regex.IsMatch(l, @"\[[^\]\n]{1,24}\]")).ToList();
                if (filled.Count(l => l.Trim().Length > 3) >= 3) text = string.Join('\n', filled).Trim();
            }

            if (text.Length < 6 || PiOnlySays.IsMatch(text) || into != "ms" && AnswerLanguage.Wrong(text, into, typed, typed) || WorkNow.ClaimsSent(text)) continue;
            if (shorter && i == 0 && old is { } was && text.Length >= was.Text.Length * 0.8) { user += chinese ? "\n只留一半，别的删掉。" : "\nKeep half of it and leave the rest out."; continue; }
            // "another one", and the same question came; "make it funnier", and the same poem
            if (!shorter && i == 0 && old is not null && into == (old.Text.Any(SearchTerms.IsCjk) ? "zh" : "en") && SameLines(old.Text, text) >= (questions ? 0.34 : 0.6))
            {
                user += questions ? chinese ? "\n上面那几题已经出过了，要全新的。" : "\nThose questions were asked already; ask about something else." : chinese ? "\n重新写一遍，大部分句子要换新的。" : "\nWrite it anew: most of the lines must be new ones.";
                continue;
            }

            // the small model wrote its own questions once more under "Answers" (12-29)
            if (questions && i == 0 && AnswersRepeat(AnswersLast(text, into))) { user += chinese ? "\n答案里要写出每一题真正的答案，不要把题目再抄一遍。" : "\nUnder \"Answers:\" write what the answer to each one is; do not copy the questions."; continue; }
            if (questions && i == 0 && AreStatements(text)) { user += chinese ? "\n每一题都要是一个问句，用问号结尾；答案只写在最后。" : "\nEach one must be a question that ends with a question mark; the answers stand only at the end."; continue; }
            if (questions && PiHead.Matches(AnswersLast(text, into)).Count == 0 && PiNumbered.Matches(text).Count > 0) text += await AnswersToAsync(text, course, into, chinese, ct).ConfigureAwait(false);
            text = questions ? OnlySoMany(AnswersLast(text, into), count) : PiList.IsMatch(typed) ? InLines(text) : text;
            if (CurrentFrame is { } idle) idle.Idle++;
            var route = new RouteTrace("chat", "piece", by, "", 0, [], by, false, false, null, null);
            Remember(typed, text, withOwnNotes: false);
            RecordRequest(typed, new Trace { Model = by }, text, route);
            (_wrote, _piece) = (text, new Piece(text, _turnNo, questions, course, old?.Wish ?? typed, hits));
            IReadOnlyList<string> notes = questions ? notInFiles ? [FrameMessages.T363Not(), FrameMessages.T363()] : [FrameMessages.T363()]
                : text.Contains('[', StringComparison.Ordinal) && Regex.IsMatch(text, @"\[[^\]\n]{1,30}\](?!\()") ? [FrameMessages.T360Blanks()] : [];
            return new ChatReply(text, notes) { ServedBy = by, Route = route, Sources = hits.Count == 0 ? [] : SourcesOf(hits.DistinctBy(h => (h.DocumentId, h.Page)).Take(6).ToList()) };
        }

        return null;
    }

    /// <summary>"1. every fact is stored once": each of the student's answers against the one that was written with the question, by the model that wrote them. Null when none of the numbers is there.</summary>
    private async Task<ChatReply?> CheckedAnswersAsync(string said, CancellationToken ct)
    {
        if (_piece is not { } piece || OnDevice.Reasoning(Models) is not { } model || PiHead.Match(piece.Text) is not { Success: true } head) return null;
        static Dictionary<int, string> Numbered(string text) => PiNumbered.Matches(text).DistinctBy(m => m.Groups["n"].Value).ToDictionary(m => int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture), m => m.Groups["t"].Value.Trim());
        var (asked, right) = (Numbered(piece.Text[..head.Index]), Numbered(piece.Text[(head.Index + head.Length)..]));
        var mine = PiMineFree.Matches(said).Select(m => (N: m.Groups["n"].Value is [>= '0' and <= '9', ..] ? int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) : "一二三四五六七八九十".IndexOf(m.Groups["n"].Value[0]) + 1, Text: m.Groups["t"].Value.Trim(' ', ',', '，', ';', '；'))).Where(x => x.Text.Length > 0 && asked.ContainsKey(x.N) && right.ContainsKey(x.N)).ToList();
        if (mine.Count == 0) return null;
        var chinese = said.Any(SearchTerms.IsCjk) || PromptLanguage.A("zh", "en", "ms") == "zh";
        var user = string.Concat(mine.Select(x => chinese ? $"第 {x.N} 题：{asked[x.N]}\n正确答案：{right[x.N]}\n学生的答案：{x.Text}\n\n" : $"Question {x.N}: {asked[x.N]}\nRight answer: {right[x.N]}\nThe student's answer: {x.Text}\n\n"))
            + (chinese ? "学生的答案和正确答案意思一样就是对，话不一样没关系。每题一行：题号，然后「对。」或「不对。」，再用一句短话说为什么。别的都不要写。"
                : "The student's answer is right when it means the same as the right answer, also in other words. One line for each question: its number, then \"Right.\" or \"Not right.\", then why in one short sentence. Nothing else.");
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(60));
            var came = await ModelCalls.CompleteAsync(model, MeaningReader.Known(chinese ? "zh" : "en"), user, limit.Token, Models as ModelRouter).ConfigureAwait(false);
            var text = (AgentProtocol.Parse(came.Text) is { Kind: AgentProtocol.Kind.Answer } parsed ? parsed.Text : came.Text).Replace("**", string.Empty, StringComparison.Ordinal).Trim();
            Log?.Invoke($"a piece, the student's answers: {WorkNow.OneLine(text, 160)}");
            if (text.Length < 2 || AnswerLanguage.Wrong(text, chinese ? "zh" : "en", said, said)) return null;
            var route = new RouteTrace("chat", "piece", came.ServedBy.Id, "", 0, [], came.ServedBy.Id, false, false, null, null);
            Remember(said, text, withOwnNotes: false);
            RecordRequest(said, new Trace { Model = came.ServedBy.Id }, text, route);
            return new ChatReply(text, []) { ServedBy = came.ServedBy.Id, Route = route };
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log?.Invoke("a piece, the student's answers: " + ex.GetType().Name);
            return null;
        }
    }

    // "1. every fact is stored once, 2. one value", 「第一题：让每件事只存一次」
    private static readonly Regex PiMineFree = new(@"(?:^|(?<=[\s,，;；。]))(?:(?:question|number|no\.?|q)\s*|第\s*)?(?<n>\d{1,2}|(?<=第\s*)[一二三四五六七八九十])\s*题?\s*[.)、：:是，,]\s*(?<t>.+?)(?=(?:[\s,，;；。]+(?:(?:question|number|no\.?|q)\s*|第\s*)?(?:\d{1,2}|(?<=第\s*)[一二三四五六七八九十])\s*题?\s*[.)、：:是])|$)", Loose);

    /// <summary>How much of a text stood in the one before it, line by line.</summary>
    private static double SameLines(string before, string now)
    {
        static HashSet<string> Lines(string text) => [.. (PiHead.Match(text) is { Success: true } head ? text[..head.Index] : text).Split('\n').Select(l => Regex.Replace(l, @"^\s*\d{1,2}\s*[.)、．]|[^\p{L}\p{N}]+", string.Empty).ToLowerInvariant()).Where(l => l.Length > 5)];
        var (old, fresh) = (Lines(before), Lines(now));
        return fresh.Count == 0 ? 0 : fresh.Count(old.Contains) / (double)fresh.Count;
    }

    /// <summary>"another one", and two came: the ones behind the number asked for are left out, their answers too.</summary>
    public static string OnlySoMany(string text, int count)
    {
        if (PiHead.Match(text) is not { Success: true } head || PiNumbered.Matches(text[..head.Index]).Count <= count) return text;
        string Cut(string part) => PiNumbered.Matches(part).FirstOrDefault(m => int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) > count) is { } over ? part[..over.Index].TrimEnd() : part.TrimEnd();
        var behind = text[(head.Index + head.Length)..];
        return Cut(text[..head.Index]) + "\n\n" + head.Value.Trim() + (behind.StartsWith('\n') ? string.Empty : " ") + Cut(behind);
    }

    /// <summary>Half of the answers or more are the questions once more.</summary>
    public static bool AnswersRepeat(string text)
    {
        if (PiHead.Match(text) is not { Success: true } head) return false;
        static List<string> Lines(string part) => [.. PiNumbered.Matches(part).Select(m => Regex.Replace(m.Groups["t"].Value, @"[^\p{L}\p{N}]+", string.Empty).ToLowerInvariant()).Where(l => l.Length > 3)];
        var (asked, told) = (Lines(text[..head.Index]), Lines(text[head.Index..]));
        return told.Count > 0 && told.Count(asked.Contains) * 2 >= told.Count;
    }

    /// <summary>「第一范式要求每个格子只能有一个值。」 is a sentence of the lecture and no question.</summary>
    private static bool AreStatements(string text)
    {
        var asked = PiNumbered.Matches(PiHead.Match(text) is { Success: true } head ? text[..head.Index] : text).Select(m => m.Groups["t"].Value.Trim()).ToList();
        return asked.Count > 0 && !Regex.IsMatch(text, @"(?m)^\s*B\s*[.)、．:：]") && asked.Count(q => !Regex.IsMatch(q, @"[?？]|_{2,}|（\s*）|\(\s*\)|什么|哪|几|多少|为什么|怎么|如何|是否|\b(?:explain|describe|name|list|define|write|give|compare|state|true\s+or\s+false|calculate|find|draw|show)\b|说明|解释|写出|列出|举|比较|判断|简述", Loose)) * 2 > asked.Count;
    }

    /// <summary>The answers to questions that were written without them, asked for on their own.</summary>
    private async Task<string> AnswersToAsync(string questions, string course, string into, bool chinese, CancellationToken ct)
    {
        if (OnDevice.Reasoning(Models) is not { } model) return string.Empty;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(60));
            var came = await ModelCalls.CompleteAsync(model, MeaningReader.Piece(chinese && into == "zh", into == "zh" ? "Chinese" : into == "ms" ? "Malay (Bahasa Melayu, as used in Malaysia)" : "English"),
                course + questions + (chinese ? "\n\n只写这些题的答案：每个题号一句短答案，不要重复题目。" : "\n\nWrite only the answers to these questions: one short answer for each number, without the questions."), limit.Token, Models as ModelRouter).ConfigureAwait(false);
            var text = PiAnswerHead.Replace((AgentProtocol.Parse(came.Text) is { Kind: AgentProtocol.Kind.Answer } parsed ? parsed.Text : came.Text).Replace("\r", string.Empty, StringComparison.Ordinal), string.Empty).Replace("**", string.Empty, StringComparison.Ordinal).Trim();
            text = PiHead.Replace(text, string.Empty).Trim();
            Log?.Invoke($"a piece, its answers: {WorkNow.OneLine(text, 160)}");
            return PiNumbered.Matches(text).Count == 0 ? string.Empty : "\n\n" + (into switch { "zh" => "答案：", "ms" => "Jawapan:", _ => "Answers:" }) + "\n" + text;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log?.Invoke("a piece, its answers: " + ex.GetType().Name);
            return string.Empty;
        }
    }

    /// <summary>
    /// The pages questions are made from: those of the file that is named, those that write about the subject, those of the file just talked of, or of the only one there is. Several
    /// and nothing named: which one is asked. A subject none of the files writes about: the questions come from what the model knows, and that is said.
    /// </summary>
    private async Task<(KnowledgeDocument? File, string Text, IReadOnlyList<KnowledgeHit> Hits, IReadOnlyList<KnowledgeDocument> Which, bool NotThere)> LecturePagesAsync(string typed, string topic, CancellationToken ct)
    {
        if (KnowledgeStore is not { } kb) return (null, string.Empty, [], [], false);
        var files = PaDocuments(kb);
        var plans = Plans(files, kb).Select(p => p.Document.Id).ToHashSet();
        var lectures = files.Where(d => !plans.Contains(d.Id)).ToList();
        if (lectures.Count == 0) return (null, string.Empty, [], [], false);
        if (CodeOf(typed) is { Length: > 0 } code)
        {
            lectures = lectures.Where(d => CodeOf(d.Name) is "" || CodeOf(d.Name) == code).ToList() is { Count: > 0 } ofCourse ? ofCourse.Any(d => CodeOf(d.Name) == code) ? ofCourse.Where(d => CodeOf(d.Name) == code).ToList() : ofCourse : [];
            topic = Regex.Replace(topic, @"[A-Za-z]{2,4}\s*\d{0,4}", string.Empty).Trim();
            if (lectures.Count == 0) return (null, string.Empty, [], [], false);
        }

        var named = (FileAsked.Of(typed, lectures) ?? FileAsked.Of(typed + (typed.Any(SearchTerms.IsCjk) ? "讲义" : " lecture"), lectures))?.Document;
        // "SQL joins", 「第三范式」: more than the words of the asking are left
        var subject = Regex.Replace(topic, @"\b(?:lectures?|notes?|slides?|chapters?|files?|materials?|from|based|using|pdf|weeks?|exams?|finals?|midterms?|tests?|quiz(?:zes)?|class|course)\b|讲义|课件|笔记|资料|幻灯片|文件|里面?|上面?|根据|按照?|照着?|用|讲|第?[\d一二三四五六七八九十]*[讲章周]|期[中末]|考试|小测", string.Empty, Loose).Trim();
        if (named is null && subject.Length >= (subject.Any(SearchTerms.IsCjk) ? 2 : 3))
        {
            var ids = lectures.Select(l => l.Id).ToHashSet();
            var found = (await Knowledge.SearchAsync(subject, 12, ct).ConfigureAwait(false)).Where(h => h.DocumentId is { } id && ids.Contains(id) && SubjectAsked.Shares(SubjectAsked.Of(subject), h.Text ?? h.Snippet)).Take(5).ToList();
            if (found.Count == 0) return (null, string.Empty, [], [], true);
            return FileAsked.Fit(found.Select(h => h.Text ?? h.Snippet).ToList(), 1500) is var (some, _) ? (lectures.First(l => l.Id == found[0].DocumentId), string.Join("\n", some), found, [], false) : (null, string.Empty, [], [], false);
        }

        named ??= _study is { } study && _turnNo - study.Turn <= 3 && lectures.Where(l => study.Documents.Contains(l.Id)).ToList() is [var talked] ? talked : lectures is [var only] ? only : null;
        if (named is null) return (null, string.Empty, [], lectures.Take(6).ToList(), false);
        var pages = PagesOf(named, kb).Where(p => (p.Text ?? p.Snippet).Trim().Length > 40).ToList();
        if (pages.Count == 0) return (null, string.Empty, [], [], true);
        // a long lecture: pages spread over all of it, so many as can be read at once
        if (pages.Sum(p => FileAsked.Cost(p.Text ?? p.Snippet)) > 1500 && pages.Count > 8) pages = Enumerable.Range(0, 8).Select(i => pages[i * (pages.Count - 1) / 7]).Distinct().ToList();
        return FileAsked.Fit(pages.Select(p => p.Text ?? p.Snippet).ToList(), 1500) is var (texts, _) ? (named, string.Join("\n", texts), pages, [], false) : (null, string.Empty, [], [], true);
    }

    /// <summary>「课程：ABC221 数据库系统。第5周 SQL 连接；…」: the course that is meant and what its weeks are about.</summary>
    private async Task<string> CourseLineAsync(string message, bool chinese, CancellationToken ct)
    {
        if (await CaPlanAsync(message, ct).ConfigureAwait(false) is not var (document, pages)) return string.Empty;
        var name = PlanTitles(document.Name, pages.FirstOrDefault() is { } first ? (first.Text ?? first.Snippet) is { Length: > 300 } top ? top[..300] : first.Text ?? first.Snippet : string.Empty).Where(t => t.Length > 1).OrderByDescending(t => t.Length).FirstOrDefault() ?? Path.GetFileNameWithoutExtension(document.Name);
        // what the weeks are about, without their numbers, the tests and the days things are due: no question is made of those
        var rows = WeekAsked.RowsOf(pages).ToList();
        var stretch = PiWeeks.Match(message) is { Success: true } said1 ? said1 : PiMidTerm.IsMatch(message) ? rows.Where(x => PiMidTerm.IsMatch(x.Text)).Select(x => PiWeeks.Match(Regex.Replace(x.Text, @"^\W*(?:week\s*\d+|第\s*\d+\s*周)", string.Empty, Loose))).FirstOrDefault(x => x.Success) : null;
        if (stretch is { Success: true } && int.TryParse(stretch.Groups["a"].Value, out var fromWeek))
        {
            var toWeek = stretch.Groups["b"].Success ? int.Parse(stretch.Groups["b"].Value, CultureInfo.InvariantCulture) : fromWeek;
            if (rows.Where(x => x.Week >= fromWeek && x.Week <= toWeek).ToList() is { Count: > 0 } those) rows = those;
        }

        var topics = rows.SelectMany(r => Regex.Split(Regex.Replace(r.Text, @"^\W*(?:(?:week|wk|w|minggu)\s*\d+(?:\s*[-–~to]+\s*\d+)?|第?\s*[\d一二三四五六七八九十]+(?:\s*[-–~至到]\s*[\d一二三四五六七八九十]+)?\s*周)\s*[:：.、-]?\s*", string.Empty, Loose), "[;；|]"))
            .Select(t => t.Trim(' ', ',', '，', '.', '。', '-', '–')).Where(t => t.Length is >= 2 and <= 80 && PlanTable.KindIn(t) is null && !PiNoTopicRow.IsMatch(t)).Distinct(StringComparer.OrdinalIgnoreCase).Take(16).ToList();
        return topics.Count == 0 ? string.Empty : (chinese ? $"课程：{name}。讲的内容：" : $"The course: {name}. What it covers: ") + string.Join(chinese ? "；" : "; ", topics) + (chinese ? "。\n" : ".\n");
    }

    private static readonly Regex PiMidTerm = new(@"\bmid[-\s]?terms?\b|期中", Loose);
    private static readonly Regex PiWeeks = new(@"\bweeks?\s*(?<a>\d{1,2})(?:\s*(?:-|–|~|to|until|and)\s*(?:week\s*)?(?<b>\d{1,2}))?|第\s*(?<a>\d{1,2})\s*周?(?:\s*(?:-|–|~|至|到)\s*第?\s*(?<b>\d{1,2}))?\s*周", Loose);
    private static readonly Regex PiNoTopicRow = new(@"\b(?:due|deadline|submission|break|holiday|no\s+class(?:es)?|revision\s+week|study\s+week|exam|test|quiz|presentation|weeks?\s+\d)\b|截止|放假|假期|停课|考试|小测|测验|提交|上交|汇报|第\s*\d+", Loose);

    /// <summary>The answers behind the last question, also when the model wrote each of them right under its question.</summary>
    public static string AnswersLast(string text, string tongue)
    {
        var head = tongue switch { "zh" => "答案：", "ms" => "Jawapan:", _ => "Answers:" };
        if (PiAnswerHead.Matches(text).Count == 1 && PiAnswerInline.Matches(text).Count == 0) return text;
        var (questions, answers, number) = (new List<string>(), new List<string>(), 0);
        var behind = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (PiAnswerHead.IsMatch(line)) { behind = true; continue; }
            var numbered = PiNumbered.Match(line);
            if (behind && numbered.Success && numbered.Groups["n"].Value == number.ToString(CultureInfo.InvariantCulture)) { answers.Add(line.Trim()); continue; }
            if (behind && !numbered.Success && line.Trim().Length > 0) { answers.Add($"{Math.Max(1, number)}. {line.Trim()}"); continue; }
            if (behind && line.Trim().Length == 0) continue;
            behind = false;
            if (numbered.Success) number = int.Parse(numbered.Groups["n"].Value, CultureInfo.InvariantCulture);
            if (PiAnswerInline.Match(line) is { Success: true } inline)
            {
                answers.Add($"{Math.Max(1, number)}. {inline.Groups["a"].Value.Trim()}");
                line = line[..inline.Index].TrimEnd();
                if (line.Length == 0) continue;
            }

            questions.Add(line);
        }

        // the answers stood in one block already, or there are none to move
        return answers.Count == 0 || questions.Count == 0 ? text : string.Join("\n", questions).Trim() + $"\n\n{head}\n" + string.Join("\n", answers);
    }

    /// <summary>「书包、水杯、课本、充电宝、钥匙。」 for a list: one thing on each line.</summary>
    public static string InLines(string text) => !text.Contains('\n') && text.Trim().TrimEnd('。', '.').Split('、') is { Length: >= 4 } things && things.All(t => t.Trim().Length is > 0 and <= 16) ? string.Join("\n", things.Select(t => "- " + t.Trim())) : text;

    /// <summary>「第一题的答案是什么」 behind questions the program wrote: the line of its answers. Null when it asks for more than that.</summary>
    private string? AnswerOfPiece(string said)
    {
        if (_piece is not { Questions: true } piece || _turnNo - piece.Turn > 4 || said.Length > 60 || PiAnswerOf.Match(said) is not { Success: true } m || Regex.IsMatch(said, @"\bwhy\b|为什么|为啥|解释|explain", Loose)) return null;
        var n = m.Groups["n"].Value is [>= '0' and <= '9', ..] ? int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) : "一二三四五六七八九十".IndexOf(m.Groups["n"].Value[0]) + 1;
        if (PiHead.Match(piece.Text) is not { Success: true } head) return null;
        return PiNumbered.Matches(piece.Text[(head.Index + head.Length)..]).FirstOrDefault(x => x.Groups["n"].Value == n.ToString(CultureInfo.InvariantCulture)) is { } line ? $"{n}. {line.Groups["t"].Value.Trim()}" : null;
    }

    private static readonly Regex
        PiMine = new(@"(?<n>\d{1,2})\s*[.)、:：是选]?\s*(?<c>[A-Da-d])(?![A-Za-z])", RegexOptions.CultureInvariant),
        PiMineRow = new(@"^\W*(?:my\s+answers?(?:\s+(?:are|is))?|i\s+(?:say|choose|pick|got|think)|我(?:的答案)?(?:是|选|答))?[\s:：]*(?<row>[A-Da-d](?:[\s,，、/]*[A-Da-d]){1,19})\W*$", Loose);

    /// <summary>"1 A, 2 C", 「B C A」 behind questions with choices: each one against the answers that were written with them.</summary>
    private string? MarkedPiece(string said)
    {
        if (_piece is not { Questions: true } piece || _turnNo - piece.Turn > 4 || said.Length > 120 || PiHead.Match(piece.Text) is not { Success: true } head) return null;
        var right = PiNumbered.Matches(piece.Text[(head.Index + head.Length)..]).Select(x => (N: int.Parse(x.Groups["n"].Value, CultureInfo.InvariantCulture), Letter: Regex.Match(x.Groups["t"].Value, @"^\W*([A-D])(?![A-Za-z])").Groups[1].Value)).Where(x => x.Letter.Length == 1).DistinctBy(x => x.N).ToDictionary(x => x.N, x => x.Letter);
        // "1 b, 2 a" behind questions without choices: the model called it right (12-29)
        if (right.Count == 0) return PiMine.Matches(said).Count > 0 && PiMine.Replace(said, string.Empty).All(c => !char.IsLetterOrDigit(c)) && !Regex.IsMatch(piece.Text, @"(?m)^\s*B\s*[.)、．:：]") ? FrameMessages.T484() : null;
        var mine = PiMine.Matches(said) is { Count: > 0 } pairs && PiMine.Replace(said, string.Empty).All(c => !char.IsLetterOrDigit(c) || "我选答是的案题第和".Contains(c)) ? pairs.Select(p => (N: int.Parse(p.Groups["n"].Value, CultureInfo.InvariantCulture), Letter: p.Groups["c"].Value.ToUpperInvariant())).ToList()
            : PiMineRow.Match(said) is { Success: true } row && row.Groups["row"].Value.Where(char.IsLetter).ToList() is var letters && letters.Count == right.Count ? [.. letters.Select((c, i) => (N: i + 1, Letter: char.ToUpperInvariant(c).ToString()))] : [];
        return mine.Count == 0 || mine.Any(m => !right.ContainsKey(m.N)) ? null : FrameMessages.T361([.. mine.Select(m => (m.N, right[m.N] == m.Letter, right[m.N]))]);
    }

    private static readonly Regex PiHead = new(@"(?mi)^\s*(?:the\s+)?(?:answers?(?:\s+key)?|答案|jawapan)\s*[:：]", RegexOptions.CultureInvariant);

    /// <summary>What is said about those questions, with their text in front of the model: "why is 2 B?", "1 A, 2 C".</summary>
    private bool OfPiece(string said) => _piece is { Questions: true } piece && _turnNo - piece.Turn <= 3 && said.Length <= 200 && (PiOfIt.IsMatch(said) && !SaysWhen(said) && !HourSaid.IsMatch(said) || AnswersPiece(said));

    /// <summary>"1. every fact is stored once" behind open questions: the student's own answers, to be looked at.</summary>
    private bool AnswersPiece(string said) => _piece is { Questions: true } piece && _wrote == piece.Text && _turnNo - piece.Turn <= 2 && Regex.IsMatch(said, @"^\W*(?:(?:question|number|no\.?|q)\s*)?\d{1,2}\s*[.)、：:]\s*\S{2}|^\W*第\s*(?:\d{1,2}|[一二三四五六七八九十])\s*题?\s*[:：是，,]", Loose) && !said.EndsWith('?') && !said.EndsWith('？');
}

public static partial class FrameMessages
{
    /// <summary>12-26: questions to practise with, and nothing says about what.</summary>
    public static string T360() => PromptLanguage.A(
        $"想练哪一科、哪个主题？比如「数据库的 SQL 连接」。也可以先在「{InterfaceNames.KnowledgePage}」导入资料，我照着资料出题。",
        $"Which subject and topic? For example \"SQL joins in databases\". Or import your lecture notes under \"{InterfaceNames.KnowledgePage}\" first, and I can make the questions from them.",
        $"Subjek dan topik yang mana? Contohnya \"SQL joins dalam pangkalan data\". Atau import nota kuliah di \"{InterfaceNames.KnowledgePage}\" dahulu, dan saya boleh buat soalan daripadanya.");

    /// <summary>12-26: a title, a conclusion or an abstract is wanted, and nothing says about what.</summary>
    public static string T364() => PromptLanguage.A("讲什么的？说一下主题，或者做了什么、结果怎么样，我就写。", "What is it about? Tell me the topic, or what you did and what came out, and I will write it.", "Tentang apa? Beritahu topiknya, atau apa yang anda buat dan hasilnya, dan saya akan tulis.");

    /// <summary>12-26: several lectures, and nothing says which one the questions are to be made from.</summary>
    public static string T362(IReadOnlyList<string> files) => PromptLanguage.A("用哪一份资料出题？说名字或者主题就行。", "Which file should the questions come from? Its name or a topic is enough.", "Soalan daripada fail yang mana? Namanya atau satu topik sudah cukup.")
        + string.Concat(files.Select(f => "\n- " + f));

    /// <summary>12-26: under questions a model wrote.</summary>
    public static string T363() => PromptLanguage.A("题目和答案是模型写的，可能有错；拿不准的时候看资料。", "A model wrote the questions and the answers, and they can be wrong. When in doubt, look into your notes.", "Soalan dan jawapan ini ditulis oleh model dan mungkin salah. Jika ragu-ragu, semak nota anda.");

    /// <summary>12-26: the subject stands in none of the files.</summary>
    public static string T363Not() => PromptLanguage.A("你的资料里没有写到这个主题，这些题不是照资料出的。", "Your files do not write about this topic; the questions were not made from them.", "Fail anda tidak menyentuh topik ini; soalan ini tidak dibuat daripadanya.");

    /// <summary>12-26: the student's choices against the answers.</summary>
    public static string T484() => PromptLanguage.A("这几道题没有 A、B、C、D 选项，用自己的话写答案就行，比如「1. …」。", "These questions have no choices A to D. Write the answer in your own words, for example \"1. …\".", "Soalan ini tiada pilihan A hingga D. Tulis jawapan dengan ayat anda sendiri, contohnya \"1. …\".");
    public static string T361(IReadOnlyList<(int Number, bool Right, string Answer)> marked) =>
        PromptLanguage.A($"答对 {marked.Count(m => m.Right)} 道，一共 {marked.Count} 道。", $"{marked.Count(m => m.Right)} of {marked.Count} right.", $"{marked.Count(m => m.Right)} daripada {marked.Count} betul.")
        + string.Concat(marked.Select(m => $"\n{m.Number}. " + (m.Right ? PromptLanguage.A("对。", "Right.", "Betul.") : PromptLanguage.A($"不对，是 {m.Answer}。", $"No, it is {m.Answer}.", $"Tidak, jawapannya {m.Answer}."))));

    /// <summary>12-26: blanks in a text that is no letter.</summary>
    public static string T360Blanks() => PromptLanguage.A("方括号里的要你自己填。", "Fill in what stands in [brackets] yourself.", "Isi sendiri bahagian dalam [kurungan].");
}
