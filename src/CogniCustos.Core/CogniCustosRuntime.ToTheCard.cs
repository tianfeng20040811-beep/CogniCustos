using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// What is said to the card that was just put there (12-28, from three packs nobody had seen: nine of the thirteen everyday sentences that went wrong were of this kind). A card waits, and the
/// student goes on: 「球拍记得带 写上去」, "its about my fyp topic", 「他临时有事 不吃了」, "drop the saturday one". The model mostly heard it right and the program threw it away, for no word of its lists
/// stood there. A note writes nothing into the calendar and a card that goes can be fetched back, so what was heard is done.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        // 「帮我写上山脚集合」, 「球拍记得带 写上去」
        TcWriteUp = new(@"^(?:那|再|顺便|也|还有|对了|[，,\s])*(?:帮我|给我|替我|麻烦)?(?:再|也)?(?:写上|加上|记上|标上|注上|写进去|备注上)(?:一下|一句)?[，,：:\s]*(?<n>[^，,。？?]{2,30})[。！!]*$|^(?<n>[^？?]{2,30}?)[，,\s]*(?:也)?(?:帮我|给我)?(?:写上去|写进去|加上去|记上去|写上|记上|标上|备注上|写一下|备注一下)(?:吧|哦|呗|哈)?[。！!]*$", RegexOptions.CultureInvariant),
        TcOfAText = new(@"消息|通知|短信|邮件|微信|群里|发给|告诉|公告|文案|稿|回复|贺卡|日历|日程|待办|任务|\b(?:message|msg|text|e-?mail|letter|calendar|task)\b", Loose),
        TcRenamed = new(@"^把(?<x>.+?)的名字改成(?<y>.+?)。?$|^Rename\s+(?<x>.+?)\s+to\s+(?<y>.+?)\.?$", Loose),
        TcOfAName = new(@"名字|名称|叫|改名|标题|题目|\b(?:nam(?:e|ed)|rename|call(?:ed|\s+it)?|title)\b", Loose),
        // "its about my fyp topic", 「是关于毕业论文的」
        TcAbout = new(@"^\W*(?:(?:oh|btw|and|so|ok(?:ay)?|yeah)[,\s]+)*(?:it['’]?s|it\s+is|this\s+is|that['’]?s|we['’]?re\s+meeting)\s+(?:(?:mostly|mainly|just|all)\s+)?(?<n>(?:about(?!\s+(?:time|to)\b)|regarding|to\s+(?:discuss|talk\s+about|go\s+over|sort(?:\s+out)?|check|practi[cs]e))\s+.{3,60}?)\W*$|^\W*(?:这个|这次|它|那个)?(?:主要)?(?:是|就是)?(?<n>(?:关于|讨论|商量|聊聊?|谈谈)[^，,。？?]{2,24}?)(?:的事|的)?\W*$", Loose),
        // 「顺便把要讲的点理一理」
        TcByTheWay = new(@"^(?:顺便|到时候|然后|记得)(?:也|再)?(?<n>把[^，,。]{2,14}?(?:理一理|过一遍|看一看|想一想|整理(?:一下)?|准备好|看一下|理一下|过一下|想一下|带上|带来|带过去))(?:吧|哦)?[。！!]*$", RegexOptions.CultureInvariant),
        // "i wanna write 'no phone' on it"
        TcOnIt = new("(?:wanna|want\\s+to|need\\s+to|let\\s+me|please|pls|and|also|,)\\s+(?:write|put|note|add|jot(?:\\s+down)?)\\s+['\"‘’“”](?<n>[^'\"‘’“”]{2,60})['\"‘’“”]\\s+(?:on|to|in|for)\\s+(?:it|that|there)\\b|(?:在上面|给它|上面)(?:写|备注|记)(?:上|一句|下)?[「“\"'](?<n>[^」”\"']{2,40})[」”\"']", Loose),
        TcNote = new(@"^Add\s+a\s+note\b|的备注写|备注", Loose),
        TcDropNamed = new(@"^(?:Drop|Delete|Remove|Cancel|Ignore)\s+the\s+(?<x>(?!card\b).+?)\s+card(?:\s+(?<on>(?:on|for)\s+.+?))?\s*\.?$|^(?:Delete|Remove|Cancel|Ignore)\s+(?:the\s+)?card\s+(?:for\s+|of\s+)?(?<x>.+?)(?:\s+(?<on>on\s+.+?))?\s*\.?$", Loose),
        TcKeeps = new(@"\b(?:keep|leave|don['’]?t\s+(?:drop|cancel|delete|remove)|still\s+(?:on|going))\b|留着|别删|别取消|不要删|先放着|照旧|还是去", Loose),
        TcNoLast = new(@"^(?<t>\s*(?:Add\s+a\s+task:|加(?:个|一个)?任务[:：]).*[\w\u4e00-\u9fff].*?)[，,]\s*(?:没有?(?:什么)?(?:具体的?|固定的?|明确的?)?(?:期限|截止(?:日期|时间)?|日期|时限|时间限制)|不(?:设|限|定)(?:日期|期限|截止(?:日期)?|时间)|无(?:期限|截止(?:日期)?)|不急|不着急|什么时候都行|哪天都行"
            + @"|(?:with\s+|there['’]?s\s+)?no\s+(?:(?:particular|specific|fixed|set|certain)\s+)?(?:due\s+)?(?:date|deadline|day|rush|hurry)|whenever|any\s*time|not\s+urgent)\s*[.。]?\s*$", Loose),
        TcUnwanted = new(@"\bleave\s+(?:out\b|(?:it|that|this|\w+day)\s+out\b)|\bminus\s+(?:the\s+)?\w+day\b|不[^，,。！!？?\s]{1,5}了|(?:去|来|赶|做|吃|看|用)不(?:了|成|上)|(?:来|去)不了|没法[来去]|没(?:空|法|办法|戏)|忽略|免了|算了|取消|撤|删|去掉|拿掉|不要|不用|不去|不想|不必|别(?:加|记|放|去)|作罢|黄了|泡汤"
            + @"|\b(?:drop|skip|cancel\w*|forget|ignore|scrap|ditch|bin|remove|delete|call(?:ed)?\s+off|not\s+(?:going|doing|coming|happening|on|needed)|won['’]?t|can['’]?t|cannot|couldn['’]?t|no\s+longer|don['’]?t\s+(?:need|want|bother)|do\s+not\s+(?:need|want)|no\s+need|needn['’]?t|shan['’]?t|never\s*mind|nvm|(?:is|it['’]?s|that['’]?s)\s+off|bail(?:ed|ing)?|pulled\s+out)\b", Loose),
        TcReminds = new(@"提醒|闹钟|换成|改成|\b(?:remind\w*|alarm|instead)\b", Loose),
        TcNoName = new(@"^(?:the\s+|that\s+|this\s+|my\s+)?(?:first|second|third|fourth|last|next|other|former|latter|earlier|later|same)(?:\s+(?:one|thing|card|task|entry|event|item))?$|^(?:刚才|前面|上面|后面)?(?:说|讲)?的?(?:那|这)?第?[一二三四五两\d首末最后前]{1,2}(?:个|条|件|项|张|门|场)$", Loose),
        TcDeletes = new(@"^(?:删掉|取消|去掉)(?<x>.+?)。?$|^(?:Delete|Cancel|Remove)\s+(?<x>.+?)\.?$|^不要(?<x>.+?)(?:这张|那张)卡片了?。?$|^Drop\s+the\s+card\s+(?<x>.+?)\.?$", Loose),
        // 「刚加的那个复习不要了」, "the gym thing i just added, scrap it"
        TcJustAdded = new(@"^(?:刚才?|刚刚)(?:加|放|记|写|说)的(?:那个|那条|这个|这条)?(?<x>[^，,。]{1,12}?)[，,\s]*(?:还是)?(?:不要了|不用了|去掉吧?|删了?吧?|取消(?:吧|了)?|算了)[。！!]*$|^(?:the\s+)?(?<x>.{2,30}?)(?:\s+(?:thing|one|card))?\s+(?:that\s+)?(?:i|you|we)\s+just\s+(?:added|put(?:\s+(?:in|down))?|made)[,\s]+(?:scrap|drop|forget|remove|delete|cancel|ditch|bin)\b", Loose),
        TcPlace = new(@"^(?<x>.+?)的地点(?:写|改成|是)(?<p>.+?)。?$|^Set\s+the\s+place\s+of\s+(?<x>.+?)\s+to\s+(?<p>.+?)\.?$", Loose),
        // "make that a task for sunday instead", asked what time it is
        TcAsTask = new(@"^\W*(?:(?:ok(?:ay)?|then|so|just|actually|pls|please|hmm+|no|nah)[,\s]+)*(?:make|put|save|add|keep|count|set)\s+(?:that|it|this)\s+(?:as\s+|in\s+as\s+|down\s+as\s+)?(?:a\s+)?(?:task|to-?do)(?:\s+(?:for|on|due|by)\s+(?<d>.+?))?(?:\s+instead)?\W*$|^\W*(?:那|就|还是|[，,\s])*(?:当成?|算作?|记成|改成|做成|放成)(?:个|一个)?(?:任务|待办)(?:吧|好了|就行)?[，,\s]*(?<d>[^，,。]{2,8}?)?(?:之?前)?(?:做|弄|完成)?\W*$", Loose),
        // "which one is first", behind "whats due next week"
        TcAskedDue = new(@"\b(?:due|deadlines?|hand(?:ed)?\s+in)\b|截止|要交|交什么|到期", Loose),
        TcWhichFirst = new(@"^\W*(?:(?:and|so|ok(?:ay)?)\s+)*(?:which|what)\s+(?:one\s+|of\s+(?:them|those)\s+)?(?:is|['’]?s|comes)\s+(?:due\s+)?(?:first|next|the\s+(?:first|nearest|soonest|earliest|most\s+urgent))\W*$|^\W*(?:那)?哪(?:个|一个|件|项)(?:是)?(?:最)?(?:先|急|早|近)(?:到期|交|截止)?\W*$", Loose),
        // "cool, dinner at aunties that night 7 till late": no question on late work
        TcTellsATime = new(@"\bthat\s+(?:night|day|evening|morning|afternoon)\b|\btill\s+late\b|\b\d{1,2}\s*(?:to|till|until|-)\s*(?:\d|late)", Loose),
        TcHowDoI = new(@"^\W*(?:(?:and|so|ok(?:ay)?|hey|btw)[,\s]+)*(?:how\s+(?:do|can|could|would)\s+(?:i|you|we)\s+(?:get|make|do|set|turn|add|find|use|open|see|create|print|export|change)|where\s+(?:do|can)\s+i)\b|^(?:那)?(?:怎么|如何|咋)(?:才能)?(?:样)?(?:做|弄|用|开|加|建|生成|找|看|导|设)", Loose),
        TcSaysOf = new(@"^(?:.{0,16}?(?:计划|大纲)里?)?(?:有没有|有)(?:写|提|说)(?:到|明)?(?<x>[^，,。？?]{2,12}?)(?:没有?|吗)?[？?]$|^Does\s+the\s+(?:.{0,12}?\s)?plan\s+(?:say|mention)\s+(?:anything\s+(?:about|on)\s+)?(?<x>.+?)\?$", Loose),
        TcHowLongTest = new(@"多长时间|考多久|多久|几个?小时|几分钟|\bhow\s+long\b|\bduration\b|\bhow\s+many\s+(?:hours|minutes)\b", Loose),
        TcDuration = new(@"\d\s*(?:个)?(?:小时|分钟)|[一二两三]\s*(?:个)?(?:半)?小时|\b\d+(?:\.\d)?\s*-?\s*(?:hours?|hrs?|minutes?|mins?)\b|\b(?:one|two|three)\s+hours?\b", Loose),
        // 「你会不会觉得我话很多」, 「虽然我也不知道为什么能跑」: heard as a question about the program
        TcToYou = new(@"你(?:会不会|是不是|会|不会)?(?:觉得|嫌|讨厌|喜欢|介意)|\b(?:do|would|did)\s+you\s+(?:think\s+(?:i|im|i['’]m)|like|mind|hate|love)\b|\bam\s+i\s+(?:annoying|boring|weird|talking\s+too)", Loose),
        TcOnlySaid = new(@"^(?:虽然|反正|不过|可是|其实|结果|但是?)[^？?]*$|^(?:although|even\s+though|though|tho|but|anyway|honestly|tbh)\b[^?]*$", Loose),
        TcOfTheApp = new(@"程序|软件|这个(?:app|东西)|设置|按钮|页面|说明书|助手|日历|提醒|资料|\b(?:app|program|settings?|button|page|guide|assistant|calendar|reminders?|this\s+thing)\b", Loose),
        // a question that is about nothing the program keeps: "tell me im allowed to nap", "is that lunch or dinner"
        TcKept = new(@"日历|日程|安排|任务|待办|计划|课|考|作业|实验|报告|分|周|星期|礼拜|今天|明天|后天|几点|什么时候|有空|截止|提醒|文件|资料|\b(?:calendar|schedule\w*|tasks?|plans?|due|deadlines?|free|busy|exams?|finals?|quiz\w*|tests?|assignments?|marks?|grades?|class\w*|course\w*|lectur\w*|weeks?|today|tomorrow|tonight|monday|tuesday|wednesday|thursday|friday|saturday|sunday|when|what\s+time|remind\w*|files?|notes?|slides?|semester|credits?|attendance)\b", Loose),
        // "and one more half hour", behind "push the dentist back an hour"
        TcOneMore = new(@"^Make\s+(?<x>.+?)\s+(?:one\s+more|another|an?\s+(?:additional|extra|further))\s+(?<n>half(?:\s+an?)?\s+hour|hour|\d+\s*(?:min\w*|hours?))(?:\s+(?:long|longer|later|more))?\.?$|^把(?<x>.+?)(?:再)?(?:延长|加长)(?<n>半个?小时|一个?小时|\d+分钟)。?$", Loose),
        TcMoreSaid = new(@"\b(?:one\s+more|another|more|again)\b|再|又", Loose),
        TcLongerSaid = new(@"\b(?:long(?:er)?|extend|stretch|lasts?|end)\b|长|延|结束", Loose),
        // "got their email?", behind "Dr. Tan."
        TcTheirs = new(@"^\W*(?:(?:and|so|ok(?:ay)?|cool)[,\s]+)*(?:(?:have\s+you\s+)?got|do\s+(?:you|we|i)\s+have|is\s+there|what['’]?s|what\s+is|any)?\s*(?:his|her|their|the\s+(?:lecturer|teacher|prof)['’]?s?)\s+(?<w>e-?mail(?:\s+address)?|phone(?:\s+number)?|number|office|room|contacts?)(?:\s+(?:in\s+(?:it|there|the\s+plan)|there|too|anywhere))?\W*$|^\W*(?:那)?(?:有)?(?:他|她|老师)的?(?<w>邮箱|邮件地址|电话|办公室|联系方式)(?:呢|有吗|有没有|是什么|在哪|有写吗)?\W*$", Loose),
        TcTeacher = new(@"^(?<t>(?:Dr|Prof|Mr|Ms|Mrs|Miss|Madam)\.?\s+[A-Z][\w'’-]+)|^(?<t>[\u4e00-\u9fff]{1,3}(?:老师|教授|博士))", RegexOptions.CultureInvariant),
        // 「加完跟我说一声」, "let me know once its in"
        TcTellMe = new(@"^\W*(?:等)?(?:加|弄|写|改|放|记|安排|搞|存)(?:完|好)了?(?:之后|以后|的话)?(?:就)?(?:跟|和|告诉|通知|喊|叫)我(?:说|讲|通知)?(?:一声|一下|下|声)?\W*$|^\W*(?:let\s+me\s+know|tell\s+me|ping\s+me|give\s+me\s+a\s+shout)\s+(?:when|once)\s+(?:it['’]?s|that['’]?s|you['’]?ve|you\s+have)\s+(?:all\s+)?(?:done|in|added|saved|put\s+it\s+in|finished)\W*$", Loose);

    /// <summary>What was to go and stands nowhere: told so, in place of a page of the guide.</summary>
    private (string Name, int At)? _tcNowhere;

    /// <summary>The sentence that was answered from the rows of a course plan.</summary>
    private int _planRowsAt = -9;

    /// <summary>The one card, or the one thing, that the last sentence put there, changed or told of.</summary>
    private MeaningLine? TcJust(List<MeaningLine> known, string lean, bool cards)
    {
        if (_talkSoFar is not [.., { } last] || _turnNo - last.Turn > 1) return null;
        var its = known.Where(l => (l.Card || !cards) && (last.Answer ?? string.Empty).Contains(l.Name, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList();
        its = [.. its.Where(a => !its.Any(b => b.Name.Length > a.Name.Length && b.Name.Contains(a.Name, StringComparison.OrdinalIgnoreCase)))];
        if (its is [var one]) return one;
        var leaned = lean.Trim() is { Length: > 1 } name ? known.FirstOrDefault(l => (l.Card || !cards) && l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) : null;
        return leaned is not null && (its.Count == 0 || its.Any(i => i.Name == leaned.Name)) ? leaned : its.Count == 0 && CwCards(1) is [var only] ? known.FirstOrDefault(l => l.Card && l.Name.Equals(only.Name, StringComparison.OrdinalIgnoreCase)) : null;
    }

    /// <summary>A reading that lets a waiting card go, heard with no doubt, and words that say it is not wanted. "The post office is closed on Tuesdays" is a reason, and the card may be moved next.</summary>
    // "nah, leave that one", behind the card it is about
    private static readonly Regex TcLeaveOut = new(@"^\W*(?:(?:and|but|just|pls|please|oh|ok(?:ay)?|then|so)\W+)*leave\s+(?:out\s+(?:the\s+)?[\w'’ ]{2,20}|[\w'’ ]{2,20}\s+out)\W*$|^\W*(?:nah|no+|nope|hmm+|actually)[,.\s]+(?:just\s+)?(?:leave|skip)\s+(?:that|this)(?:\s+one)?(?:\s+out)?\W*$", Loose);

    private bool TcLetsGo(string plain, string said, List<MeaningLine> lines) => NwReader && _kindSure >= 0.9 && (TcLeaveOut.IsMatch(said) || (TcUnwanted.IsMatch(said) || lines.Any(l => l.Card && plain.Contains(l.Name, StringComparison.OrdinalIgnoreCase) && EvNotDone(said, l.Name))) && !TcKeeps.IsMatch(said)) && !TcReminds.IsMatch(said) && !AsksByForm(said) && VerbOf(plain.Trim().TrimEnd('.', '。'), plain.Any(SearchTerms.IsCjk)) is "drop"
        && lines.Any(l => l.Card && plain.Contains(l.Name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A sentence that adds to what was just put there, or lets it go.</summary>
    private Meaning? TcRead(Meaning read, string said, string words, List<MeaningLine> known, bool zh)
    {
        var today = FrameClock().Date;
        Meaning Now(string why, params string[] say)
        {
            NoteMeant("to the card that was just put there: " + why);
            return new Meaning(MeaningReader.Order, read.Lean, say);
        }

        string Note(string name, string text) => zh ? $"{name}的备注写{text.Trim().TrimEnd('。', '！', '!')}。" : $"Add a note to {name}: {text.Trim().TrimEnd('.', '!')}.";
        var when = SaysDay(words) || NtHasHour(words, today) || MinutesSaid(words) is not null;

        // 「你会不会觉得我话很多」, heard as a question about the program
        if (read.Kind is MeaningReader.App && !TcOfTheApp.IsMatch(said) && (TcToYou.IsMatch(said) || TcOnlySaid.IsMatch(said.Trim())))
        {
            NoteMeant("a remark, and nothing of the program is asked");
            return new Meaning(MeaningReader.Chat, string.Empty, []);
        }

        // "wat did i have on the 8th again, i wanna write 'no phone' on it": the one thing of that day
        if (read.Kind != MeaningReader.Text && TcOnIt.Match(said) is { Success: true } on && !read.Say.Any(x => TcNote.IsMatch(x)))
        {
            var named = known.Where(l => GwNames(words, l.Name)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList();
            var its = named is [var n1] ? n1 : named.Count == 0 && AkDaysOf(CwDated(words, today)) is [var day] ? known.Where(l => !l.Due && l.Day?.Date == day.Date).DistinctBy(l => l.Name).ToList() is [var d1] ? d1 : null : named.Count == 0 ? TcJust(known, read.Lean ?? string.Empty, false) : null;
            if (its is not null) return Now("written on it", read is { Kind: MeaningReader.Ask, Say: [{ Length: > 3 } first] } ? [first, Note(its.Name, on.Groups["n"].Value)] : [Note(its.Name, on.Groups["n"].Value)]);
        }

        if (AsksByForm(said) || TcOfAText.IsMatch(words) || when) return Drops();
        // 「帮我写上山脚集合」, heard as a message; 「球拍记得带 写上去」, heard as another name
        // (「地点是图书馆三楼 帮我记上」 was heard as a place, and is one; 「上课前十分钟提醒就写进去」 speaks of a reminder)
        if (read.Kind is MeaningReader.Text or MeaningReader.Order or MeaningReader.Chat && !read.Say.Any(x => TcNote.IsMatch(x)) && !(read.Kind == MeaningReader.Order && !read.Say.All(x => TcRenamed.IsMatch(x))) && !TcReminds.IsMatch(words) && TcWriteUp.Match(words.Trim()) is { Success: true } up && up.Groups["n"].Value.Trim() is { Length: > 1 } what && !Regex.IsMatch(what, "^(?:它|这个|那个|吧|了|去|来|好)+$")
            && TcJust(known, read.Lean ?? string.Empty, false) is { } upOn) return Now("written on it", Note(upOn.Name, Regex.Replace(what, "记得带$", string.Empty) is { Length: > 0 } brings && brings != what ? "带" + brings.Trim() : what));
        if (read is { Kind: MeaningReader.Order, Say: [{ } only] } && TcRenamed.Match(only) is { Success: true } renamed && !TcOfAName.IsMatch(words) && renamed.Groups["x"].Value.Trim() is { Length: > 1 } was && renamed.Groups["y"].Value is var now && now.Length > was.Length + 1 && now.Contains(was, StringComparison.OrdinalIgnoreCase) && known.Any(l => l.Name.Equals(was, StringComparison.OrdinalIgnoreCase)))
        {
            var more = Regex.Replace(now.Replace(was, " ", StringComparison.OrdinalIgnoreCase), @"^[\s，,:：（(\-–—]+|[\s）)]+$", string.Empty);
            // "Idris is coming to lunch too", 「生日会小雪也来」: with whom is part of the name, as it was before
            if (more.Length > 1 && !Regex.IsMatch(more, @"^(?:and|with|w|plus)\b|^[&+]|^(?:和|跟|与|同|还有|、)", Loose)) return Now("more about it, and no other name", Note(was, TcAbout.Match(words) is { Success: true } said9 ? said9.Groups["n"].Value : more));
        }

        if (read.Kind is MeaningReader.Chat or MeaningReader.Order && !read.Say.Any(x => TcNote.IsMatch(x) || TcDeletes.IsMatch(x)) && TcAbout.Match(words.Trim()) is { Success: true } about && TcJust(known, read.Lean ?? string.Empty, true) is { } aboutIt) return Now("what it is about", Note(aboutIt.Name, about.Groups["n"].Value));
        if (read.Kind is not (MeaningReader.Ask or MeaningReader.Text) && TcByTheWay.Match(words.Trim()) is { Success: true } way && !read.Say.Any(x => TcNote.IsMatch(x)) && TcJust(known, read.Lean ?? string.Empty, true) is { } alsoIt) return Now("to be done on the way", Note(alsoIt.Name, way.Groups["n"].Value));
        return Drops();

        // what is to go and stands nowhere
        Meaning? Drops()
        {
            if (read.Kind is MeaningReader.Order or MeaningReader.App or MeaningReader.Chat && TcJustAdded.Match(words.Trim()) is { Success: true } just && just.Groups["x"].Value.Trim() is { Length: > 1 } called && !TcNoName.IsMatch(called) && !read.Say.Any(x => known.Any(l => l.Name.Length > 1 && x.Contains(l.Name, StringComparison.OrdinalIgnoreCase) && !GwNames(called, l.Name))))
            {
                var its = known.Where(l => GwNames(called, l.Name) || l.Name.Contains(called, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => (l.Name, l.Card)).ToList();
                if (its.Where(l => l.Card).ToList() is [var card, ..]) return Now("the one that was just put there", zh ? $"不要{card.Name}这张卡片了。" : $"Drop the card {card.Name}.");
                if (its is [var stands, ..]) return Now("it is in the calendar", zh ? $"删掉{stands.Name}。" : $"Delete {stands.Name}.");
                _tcNowhere = (called, _sentenceFrom);
                NoteMeant("to the card that was just put there: none is called " + called);
                return new Meaning(MeaningReader.Chat, string.Empty, []);
            }

            if (read is { Kind: MeaningReader.Order, Say: [{ } goes] } && TcDeletes.Match(goes.Trim()) is { Success: true } gone && gone.Groups["x"].Value.Trim() is { Length: > 1 } name && !TcNoName.IsMatch(name) && !Regex.IsMatch(name, @"^(?:it|that|this|them|(?:everything|anything|all|both|the\s+(?:rest|others?))\b.*|它|这个|那个|那两个|所有.*|全部.*|其他.*|剩下.*)$", Loose) && !known.Any(l => l.Name.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(l.Name, StringComparison.OrdinalIgnoreCase) || GwNames(name, l.Name) || GwNames(words, l.Name))
                && LooselyCalled(name, [.. known.Select(l => l.Name)]) is null && words.Contains(name, StringComparison.OrdinalIgnoreCase) && !SaysDay(words) && !NtHasHour(words, today) && known.All(l => SharedWith(name, l.Name, zh) is not { Length: > 0 }) && CurrentFrame is not { Waiting: not "none" })
            {
                _tcNowhere = (name, _sentenceFrom);
                NoteMeant("to the card that was just put there: none is called " + name);
                return new Meaning(MeaningReader.Chat, string.Empty, []);
            }

            return null;
        }
    }

    /// <summary>One plain sentence: "Drop the gym card on Saturday.", and the place of a task, for a task has none.</summary>
    private string TcOne(string one, string said, List<MeaningLine> known)
    {
        // 「还有洗衣服 这个没期限」, heard as 「加个任务：洗衣服，没期限。」: that it has no last day is no part of the name
        if (TcNoLast.Match(one) is { Success: true } dateless) one = dateless.Groups["t"].Value.TrimEnd() + (one.Any(SearchTerms.IsCjk) ? "。" : ".");
        if (TcDropNamed.Match(one.Trim()) is { Success: true } drop && drop.Groups["x"].Value.Trim() is var name && known.Any(l => l.Card && l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return $"Drop the card {name}{(drop.Groups["on"].Success ? " " + Regex.Replace(drop.Groups["on"].Value.Trim(), @"^for\b", "on", Loose) : string.Empty)}.";
        if (TcPlace.Match(one.Trim()) is { Success: true } place && known.FirstOrDefault(l => l.Name.Equals(place.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } task && (task.Due || task.TaskCard) && !Regex.IsMatch(task.Name, @"\b(?:mon|tues?|wed|thu|thurs?|fri|sat|sun)\b", Loose)
            // 「放地点 图书馆」 of 「写Placement logbook」, a card of two hours, beside the task of that name
            && !known.Any(l => !l.Due && !l.TaskCard && (l.Name.Contains(task.Name, StringComparison.OrdinalIgnoreCase) || task.Name.Contains(l.Name, StringComparison.OrdinalIgnoreCase))))
        {
            var (zh, where) = (one.Any(SearchTerms.IsCjk), place.Groups["p"].Value.Trim());
            var typed = said.Trim().TrimEnd('。', '.', '！', '!');
            NoteMeant("a task has no place: noted on it");
            return zh ? $"{task.Name}的备注写{(typed.Length <= 14 && typed.Contains(where, StringComparison.Ordinal) ? typed : where)}。" : $"Add a note to {task.Name}: {(typed.Length <= 40 && typed.Contains(where, StringComparison.OrdinalIgnoreCase) ? typed : where)}.";
        }

        // "and one more half hour", behind a push of an hour: pushed once more, and not made longer
        if (TcOneMore.Match(one.Trim()) is { Success: true } more && TcMoreSaid.IsMatch(said) && !TcLongerSaid.IsMatch(said) && _lastAtOnce is { } pushed && _turnNo - pushed.Turn <= 1 && BareName(pushed.Title).Equals(more.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)
            && (CwHours(pushed.Was), CwHours(pushed.Now)) is ({ From: { } a1, To: { } b1 }, { From: { } a2, To: { } b2 }) && a1 != a2 && b1 - a1 == b2 - a2)
        {
            var (cn, n) = (one.Any(SearchTerms.IsCjk), more.Groups["n"].Value.Trim());
            var by = MinutesSaid(cn ? n : Regex.Replace(n, @"^(?:half(?:\s+an?)?\s+hour)$", "30 minutes", Loose) is var plain && plain.Equals("hour", StringComparison.OrdinalIgnoreCase) ? "60 minutes" : plain);
            if (by is { TotalMinutes: > 0 and < 600 } step) return cn ? $"把{BareName(pushed.Title)}{(a2 > a1 ? "推迟" : "提前")}{step.TotalMinutes:0}分钟。" : $"Move {BareName(pushed.Title)} {step.TotalMinutes:0} minutes {(a2 > a1 ? "later" : "earlier")}.";
        }

        return one;
    }

    /// <summary>A word of the sentence that stands in the title or the questions of a page: "lecture recordings".</summary>
    private static bool TcOfPage(string typed, GuideTopic page)
    {
        var its = string.Join("\n", [page.Title, .. page.Asks]).ToLowerInvariant();
        return typed.Any(SearchTerms.IsCjk) ? SubjectAsked.Shares(SubjectAsked.Of(typed), its) : Regex.Matches(typed.ToLowerInvariant(), "[a-z]{6,}").Any(m => its.Contains(m.Value.TrimEnd('s'), StringComparison.Ordinal));
    }

    /// <summary>
    /// "does that work for lecture recordings too", behind the page on speaking: the reader named the page on recordings, and the plain question beside it was that of the page before. True when the page
    /// it named has a word of what was typed and the one the plain question belongs to has none (12-28).
    /// </summary>
    private bool TcOtherPage(GuideTopic asked)
    {
        if (!NwReader || _meant is not { Typed: { Length: > 0 } typed, Read.Lean: { Length: > 5 } lean } || !lean.StartsWith("page:", StringComparison.Ordinal) || lean["page:".Length..].Trim() is var id && id == asked.Id || Manual.AskedFor(typed) is not null) return false;
        return Manual.Topic(id, asked.Language) is { } named && TcOfPage(typed, named) && !TcOfPage(typed, asked);
    }

    /// <summary>A question that asks nothing of the calendar, the tasks or a plan, and that the reader was not sure of.</summary>
    private bool TcOfNothing(string said, IEnumerable<string> names) => NwReader && _kindSure < 0.9 && !TcKept.IsMatch(said) && !names.Any(n => GwNames(said, n));

    /// <summary>"make that a task for sunday instead", asked what time it is: a task needs none.</summary>
    private string? TcTaskOf(string message, OpenFrame open, bool english)
    {
        if (!NwReader || open.StagedIds.Count > 0 || open.Waiting is not ("time" or "ampm" or "date") || open.Title is not { Length: > 1 } title || TcAsTask.Match(message.Trim()) is not { Success: true } task) return null;
        var day = task.Groups["d"].Value.Trim() is { Length: > 1 } said && AkDaysOf(said) is [var typed] ? typed.Date : open.Date is { } its ? its.Date : (DateTime?)null;
        if (day is null && open.Waiting != "date") return null;
        _frame = null;
        NoteMeant("a task, and no hour is needed");
        return english ? $"Add a task: {title}{(day is { } on ? ", due " + FtDate(on, false) : string.Empty)}." : $"加个任务：{title}{(day is { } at ? "，" + FtDate(at, true) + "截止" : string.Empty)}。";
    }
}
