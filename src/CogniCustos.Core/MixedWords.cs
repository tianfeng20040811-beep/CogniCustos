using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25: students here put both languages into one sentence (「帮我 check 一下下周的 schedule」, 「实验三报告 done 了」) and leave the apostrophe out ("wheres the group meeting"). The everyday English
/// words of a Chinese sentence are put in Chinese; names stay as they are written. What the student sees of their own words is still what they typed.
/// </summary>
internal static class MixedWords
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Cjk = @"[\u3400-\u9fff，。、：；？！]", Before = @"(?<=" + Cjk + @"\s*|^\s*)(?<![A-Za-z0-9])(?:", After = @")(?![A-Za-z0-9])(?=\s*(?:" + Cjk + @"|\d|[?!.,]|$))";

    /// <summary>A whole word, with Chinese, a sign or nothing on both sides of it.</summary>
    private static Regex W(string words, string behind = "", string front = "") => new(front + Before + words + After + behind, Loose);

    private static readonly (Regex From, string To)[] InChinese =
    [
        (W("check", @"(?=\s*一?下)"), "看"), (W("check"), "看一下"), (W("cancel(?:l?ed)?"), "取消"), (W("delete|remove"), "删掉"),
        (W("add|put", @"(?=\s*(?:一|个|条|上|进|到|这|新))"), "加"),
        (W("(?:re)?schedule|move|shift|change", @"(?=\s*(?:到|成|去|在|一?下))"), "改"), (W("postpone|delay"), "推迟"),
        (W(@"submit|hand\s*in|turn\s*in"), "交"), (W("done|finish(?:ed)?|completed?", @"(?=\s*(?:了|啦|吗|没))"), "做完"),
        (W(@"deadline|due\s+date|ddl"), "截止日期"), (W("due"), "截止"),
        (W("tasks?|to-?dos?", front: @"(?<=(?:个|条|有|什么|哪些|我的|新|几|的)\s*)"), "任务"),
        (W("remind(?:er)?", @"(?=\s*(?:一下)?我)"), "提醒"), (W("free", front: @"(?<=(?:有|没)\s*)"), "空"), (W("free"), "有空"), (W("busy"), "忙"),
        (W("schedule|calendar", front: @"(?<=(?:的|个|看|我|有)\s*)"), "日程"),
        (W("percent(?:age)?|marks?|points?", front: @"(?<=(?:多少|几)\s*)"), "分"),
        (W("lecturer|teacher|prof(?:essor)?", @"(?=\s*(?:是谁|叫什么|是哪位|的?邮箱))"), "老师"),
        (W("today"), "今天"), (W("tomorrow|tmrw?"), "明天"), (W("tonight"), "今晚"), (W("yesterday"), "昨天"), (W("weekend"), "周末"),
        (W("morning"), "上午"), (W("afternoon"), "下午"), (W("evening|night"), "晚上"), (W("noon"), "中午"),
        (W("pls|please|plz"), string.Empty), (W(@"btw|by\s+the\s+way"), "对了"),
    ];

    // the kinds of work and tests, only where a course plan is asked: elsewhere they may be the name of an entry
    private static readonly Regex OfThePlan = new(@"占|多少分|几分|权重|比重|开卷|闭卷|迟交|晚交|第几周", RegexOptions.CultureInvariant);

    private static readonly (Regex From, string To)[] Kinds =
    [
        (W(@"finals?(?:\s+exam)?"), "期末考试"), (W(@"mid-?terms?(?:\s+(?:exam|test))?"), "期中考试"), (W("quiz(?:zes)?"), "小测"), (W("assignments?"), "作业"), (W(@"lab\s+reports?"), "实验报告"), (W("projects?"), "项目"),
    ];

    // "whats on tuesday", "wheres the group meeting": the word without its apostrophe is not the one the rules listen for
    private static readonly (Regex From, string To)[] Apostrophe =
    [
        (new(@"\b(where|when|who)(?:s|['’]s)\b(?!['’])", Loose), "$1 is"), (new(@"\b(what|how|that|there)s\b(?!['’])", Loose), "$1's"), (new(@"\bwho\s+is\s+(?:teaching|lecturing|taking)\b", Loose), "who teaches"), (new(@"\b(do|does|did|is|are|was|were|could|would|should|has|have|had)nt\b", Loose), "$1n't"), (new(@"\bcant\b", Loose), "can't"),
        (new(@"\bwont\b", Loose), "won't"), (new(@"\bim\b(?!['’])", Loose), "I'm"), (new(@"\bive\b", Loose), "I've"), (new(@"\byoure\b", Loose), "you're"), (new(@"\btheyre\b", Loose), "they're"),
        (new(@"\bits\s+(?=(?:due(?!\s+date)|not|online|now|moved|been|done|fine|ok(?:ay)?|on|at|in|the|a|an|tomorrow|today|too|for)\b)", Loose), "it's "),
        (new(@"^(\W*)can't\s+(?=(?:make|attend|join|come|go)\b)", Loose), "$1I can't "),
    ];

    // the way people type when they talk (12-26): "can u move it to thurs", "lunch wiht mia tmr", "write a msg to my group"
    private static readonly (Regex From, string To)[] Spoken =
    [
        (new(@"\b(can|could|will|would|do|did|if|thank|so|are|when|should)\s+u\b", Loose), "$1 you"), (new(@"\bu\s+(can|could|are|should|have|know|said|told|did)\b", Loose), "you $1"), (new(@"\br\s+u\b", Loose), "are you"),
        (new(@"\b(?:tmr|tmrw|tmw|tmrow|tomorow|tommorow|tommorrow|tomorrw|tomoro|2moro|2mrw)\b", Loose), "tomorrow"), (new(@"\bthurs?\b\.?", Loose), "thursday"), (new(@"\btues\b\.?", Loose), "tuesday"), (new(@"\bweds\b\.?", Loose), "wednesday"),
        (new(@"\b(?:wiht|wtih|wih|iwth)\b", Loose), "with"), (new(@"\bteh\b", Loose), "the"), (new(@"\b(?:abt|abuot)\b|(?<=[a-z]\s)bout(?=\s+[a-z])", Loose), "about"), (new(@"\b(?:remnd|remid|remined|reminde)\b", Loose), "remind"),
        (new(@"\bgonna\b", Loose), "going to"), (new(@"\bwanna\b", Loose), "want to"), (new(@"\bgotta\b", Loose), "have to"), (new(@"\blemme\b", Loose), "let me"), (new(@"\bgimme\b", Loose), "give me"), (new(@"\b(?:i\s+)?dunno\b", Loose), "I don't know"), (new(@"\bidk\b", Loose), "I don't know"),
        (new(@"\brn\b(?=\s*[?.!]*\s*$)", Loose), "now"),
        // "actually make it 9 30"
        (new(@"(?<=\b(?:at|to|it|from|until|till|by|around|about)\s)(1[0-2]|0?[1-9])\s([0-5][05])(?=\s*(?:[ap]\.?m\b|(?:then|please|pls|instead|on|tomorrow|today|tonight)\b|[.!?]*\s*$))", Loose), "$1:$2"),
        // "wednesday 2pm to 2.30", "2.30 to 3pm": a dot in the hour, where an hour stands beside it (not "3.50" alone)
        (new(@"(?<=\b\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?\s*(?:-|–|to|until|till)\s*)(1[0-2]|0?[1-9])\.(00|15|30|45)\b(?!\s*%)", Loose), "$1:$2"),
        (new(@"\b(1[0-2]|0?[1-9])\.(00|15|30|45)(?=\s*(?:[ap]\.?m\b|(?:-|–|to|until|till)\s*\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m)?\b))", Loose), "$1:$2"),
        // "put gym down for Saturday", "put lunch with Mia in for Sunday"
        (new(@"^(?<a>\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|and|then|so)[,\s]+)*)(?:put|note|write|jot|pencil|mark)\s+(?!(?:it|that|this|them|me|down|in)\b)(?<x>[a-z][a-z0-9'’ -]{1,30}?)\s+(?:down|in)\s+(?=(?:for|on|at)\s+(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|tonight|\d|next|this|the\s+\d))", Loose), "${a}add ${x} "),
        // "2pm to 2:30": the same hour, so the same half of the day
        (new(@"\b(?<h>1[0-2]|0?[1-9])(?<m>:[0-5]\d)?\s*(?<a>[ap])\.?m\.?\s*(?<t>-|–|to|until|till)\s*\k<h>:(?<n>[0-5]\d)(?!\d|\s*[ap]\.?m\b)", Loose), "${h}${m}${a}m ${t} ${h}:${n}${a}m"),
        // "wake me at 10 tho", "sleep in then lol": what only colours the end
        (new(@"(?<=\S)[,\s]+(?:tho(?:ugh)?|lol|lmao|haha+|hehe+|btw|pls|plz|lah|leh|lor)\s*[.!]*\s*$", Loose), ""),
        // "remind me 1 hr before", "2 hrs", "30 mins"
        (new(@"\b(?:1|one|an)\s*hrs?\b(?=\s+(?:before|earlier|later|ahead|longer|shorter|after|more|early)\b|\s*[.!?]*\s*$)", Loose), "an hour"), (new(@"\b(\d{1,2}(?:\.5)?)\s*hrs\b", Loose), "$1 hours"), (new(@"\b(\d{1,3})\s*mins?\b", Loose), "$1 minutes"),
        // "no wait the lab report is due Wednesday", "ok whatever, keep it"
        (new(@"^\W*(?:(?:no\s+wait|oh\s+wait|wait(?:\s+no)?|hold\s+on|hm+|oh(?:\s+no)?|ah|uh|um)[,.!\s]+)+(?=(?:the|my|our)\s+[^,.?!\n]{2,40}?\s+(?:is|are|was|were|has|starts|ends)\b)", Loose), ""), (new(@"^\W*(?:ok(?:ay)?[,\s]+|oh[,\s]+)?(?:whatever|nvm|never\s*mind|forget\s+it)[,.\s]+(?=(?:just\s+)?(?:keep|leave)\b)", Loose), ""),
    ];
    private static readonly Regex Msg = new(@"\b(?<a>an?|the|this|that|my|your|short|quick|whatsapp|group)\s+msg\b|\bmsg(?=\s+(?:to|for)\b)", Loose);

    // 「明儿」「啥」「咋」「行不」「来着」: the everyday forms, put as they are written
    private static readonly (Regex From, string To)[] SpokenZh =
    [
        (new("大后儿个?", RegexOptions.CultureInvariant), "大后天"), (new("明儿个?(?!子)", RegexOptions.CultureInvariant), "明天"), (new("今儿个?(?!子)", RegexOptions.CultureInvariant), "今天"), (new("(?<!以|之|今|此|然|最|往|背|落)后儿个?(?!子)", RegexOptions.CultureInvariant), "后天"), (new("昨儿个?(?!子)", RegexOptions.CultureInvariant), "昨天"),
        // 「明天一共几件事」
        (new("(?:一共|总共)(?=(?:几|多少)[件个场节门条])", RegexOptions.CultureInvariant), "一共有"),
        (new("为啥", RegexOptions.CultureInvariant), "为什么"), (new("干啥|干嘛", RegexOptions.CultureInvariant), "做什么"), (new("啥", RegexOptions.CultureInvariant), "什么"), (new("咋(?=办|样|弄|用|改|加|删|导|写|做|回事|去|走|说|还|没|这么|那么)", RegexOptions.CultureInvariant), "怎么"),
        (new("[木米]有(?=时间|空|课|事|安排)", RegexOptions.CultureInvariant), "没有"), (new("钟头", RegexOptions.CultureInvariant), "小时"), (new("(?<![他她你我们咱它])俩(?=小时|会|事|作业|任务|人|报告)", RegexOptions.CultureInvariant), "两个"), (new("(?<![他她你我们咱它])仨(?=小时|会|事|作业|任务|人|报告)", RegexOptions.CultureInvariant), "三个"),
        (new(@"^(?:好[嘞哒滴呐]|得嘞|妥了?)(?=[，,。！!\s]|$|谢)", RegexOptions.CultureInvariant), "好的"),
        (new(@"^(?:(?:哎呀?|诶|欸|唉|啊呀?|哦|噢|喔|嗯+|额|呃|嘿|喂)[，,。！!～~\s]*)+(?=[^，,。？?！!～~\s].)", RegexOptions.CultureInvariant), string.Empty),
        // 「哎不对周三要交报告」: a whole new sentence behind it; 「不对，是周四」 stays a correction
        (new(@"^不对[，,\s]*(?=(?:(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|我)[^，,。？?！!\n]{0,6}(?:要|得|有|还有|约了)[^，,。？?！!\n]{2,})", RegexOptions.CultureInvariant), string.Empty),
        (new(@"(?<=[^，,。？?！!\s]{2})来着(?=[。？?！!～~\s]*$)", RegexOptions.CultureInvariant), string.Empty),
        (new(@"(?<=[^，,。？?！!\s]{2})(?:呗|(?<!哈)哈|哟|咯|喽|捏)(?=[。？?！!～~\s]*$)", RegexOptions.CultureInvariant), string.Empty),
        (new(@"(?<=[^，,。？?！!\s]{1,}(?:行|好|对|空|卷|能去|能来|去|来|开|用|贵|难|远|近|忙|急|可以|方便|合适|冲突))不(?=[？?。\s]*$)", RegexOptions.CultureInvariant), "吗"),
    ];

    /// <summary>A sentence of the student's own, not one that brings a text or asks for one: those keep every word.</summary>
    private static bool KeepsWords(string message) => message.IndexOfAny([':', '：', '(', '（']) >= 0 || WorkNow.WantsText(message) || WorkNow.BringsText(message);

    // 「due 是什么意思」, 「cancel 和 postpone 有什么区别」: the words themselves are asked about
    private static readonly Regex OfTheWord = new(@"意思|区别|怎么[说读拼写念]|拼写|造句|语法|用法|翻译|单词|这个?词|英[文语]|中文|解释|发音|近义|反义", RegexOptions.CultureInvariant);

    // 「add 一个 task：买牛奶，明天交」
    private static readonly Regex TaskFirst = new(@"^\s*(?:帮我|请)?\s*(?:add|put|create|make|加|记|建|新建|添加)\s*(?:一?个|一?条)?\s*(?:new\s+)?(?:tasks?|to-?dos?|reminders?)\s*[：:，,]", Loose);

    private static readonly Regex English = new(@"\b(?:to|by|is|are|was|the|on|at|for|when|what|where|how|and|of|in|my|do|does|can|from|before|after|me)\b", Loose);

    public static string Of(string message)
    {
        if (message.Length > 110 || message.Contains('\n') || message.IndexOfAny(['「', '“', '"', '《', '`']) >= 0) return message;
        if (!message.Any(SearchTerms.IsCjk))
        {
            message = Msg.Replace(message, m => (m.Groups["a"].Success ? m.Groups["a"].Value + " " : string.Empty) + "message");
            if (!KeepsWords(message)) foreach (var (from, to) in Spoken) message = from.Replace(message, to);
            foreach (var (from, to) in Apostrophe) message = from.Replace(message, to);
            return message;
        }

        if (!OfTheWord.IsMatch(message) && !KeepsWords(message)) foreach (var (from, to) in SpokenZh) message = from.Replace(message, to);
        if (English.IsMatch(message) || OfTheWord.IsMatch(message)) return message;   // "postpone 小组会 by one hour": an English sentence with a Chinese name in it
        if (!message.Any(char.IsAsciiLetter) || WorkNow.WantsText(message) || WorkNow.BringsText(message) && !TaskFirst.IsMatch(message) || message.Count(SearchTerms.IsCjk) < 2) return message;
        var put = message;
        foreach (var (from, to) in OfThePlan.IsMatch(message) ? InChinese.Concat(Kinds) : InChinese) put = from.Replace(put, to);
        return put == message ? message : Regex.Replace(put, @"(?<=" + Cjk + @")[ \t]+(?=" + Cjk + ")", string.Empty).Trim();
    }
}
