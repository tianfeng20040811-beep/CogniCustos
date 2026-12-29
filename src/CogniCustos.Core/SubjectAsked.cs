using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// F14 (real window on the final package, 12-24): on a slow computer 「时间片太大会怎样」 was sorted as talk, the lecture that says it was not opened, and the
/// 1.5B answered the opposite. A sentence that no rule sorts is now looked for among the materials by its words; these say whether it asks about a subject at
/// all, and what is left of it once the asking is taken out. No model takes part.
/// </summary>
public static class SubjectAsked
{
    private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string Adverbs = @"到底|究竟|其实|大概|一般|通常|稍微|简单(?:地|来说|点儿?|一点)?|通俗(?:易懂)?(?:地|一?点)?|详细(?:地|一?点)?|仔细(?:地|一?点)?|具体(?:地|来说|一?点)?|用?大白话|用(?:中文|英文|英语|马来文)(?:说|讲|回答|解释)?|换(?:一?[个种])?(?:说法|方式)";

    /// <summary>Words that ask for something of a subject: how it is, how much, what for, an example, its good and bad sides.</summary>
    private static readonly Regex AsksWords = Words(
        @"[?？]\s*$|怎样|怎么|咋|如何|什么|干嘛|为何|为啥|啥|哪|是否|还是|与否|吗(?=\W|$)|么(?=\W|$)|呢(?=\W|$)|(?<v>[是会能要有对用]|可以|需要)[不没]\k<v>|多(?:大|长|久|高|快|慢|少|深|宽)(?!了)|几(?:个|种|步|条|类|层|次|位|章|页|点|部分|阶段)"
        + @"|举.{0,4}例|例子|优缺点|优点|缺点|优势|劣势|好处|坏处|利弊|区别|不同|异同|差别|差异|对比|比较|关系|联系|作用|原理|含义|意思|定义|概念|公式|步骤|流程|特点|特性|特征|用途|应用场景|分类|种类|缩写|全称"
        + @"|讲(?:讲|解|一?下|细|清楚|明白|透)|说(?:说|明|一?下|清楚)|解释|介绍|总结|概括|简述|理解|(?:不太?|没(?:太|听|看)?|搞不|弄不|看不|听不)(?:懂|明白|清楚|理解)|分不清|搞混|弄混|教(?:我|一?下)|告诉我|想(?:知道|了解|弄懂|搞懂)"
        + @"|\b(?:what|why|how|which|when|where|who|explain|summar\w+|differences?|differ|describe|define|definitions?|compar\w+|examples?|advantages?|disadvantages?|pros|cons|drawbacks?|benefits?|purpose|meaning|versus|vs|steps?|formula|types?|understand|confused|teach\s+me|tell\s+me|show\s+me|walk\s+me|remind\s+me\s+(?:what|how|why)|apa(?:kah)?|bagaimana|mengapa|kenapa|berapa|terangkan|jelaskan|contoh|beza|perbezaan|maksud|kelebihan|kekurangan|fungsi)\b"
        + @"|^\W*(?:so\s+|and\s+|but\s+)?(?:is|are|does|do|can|could|will|would|should|has|was|were)\b(?!\s+(?:it\s+)?(?:me|you)\b)");

    /// <summary>What is taken out to leave the subject: asking words, the side of it that is asked, politeness, and the words that only tie them together.</summary>
    private static readonly Regex Asking = Words(
        Adverbs
        + @"|举(?:一?[个些点]|几个)?(?:简单的?|具体的?|生活中的?|实际的?)?(?:例子|例)(?:来)?(?:说明|解释|讲)?|(?:简单的?|具体的?|生活中的?|实际的?)?例子|会?(?:怎么样|怎么办|怎样|咋样)|怎么(?:才能|会)?|咋|如何|为什么(?:会|要)?|为何|为啥(?:会|要)?|什么时候|(?:是|用来)?(?:干嘛|干什么|干啥|做什么|做啥)(?:用)?|(?:就是|是|叫做?|指的?是?)?什么(?:是|叫)?|啥|(?:差|区别|不同|不一样)在(?:哪里?|哪儿|什么地方)|哪?几个(?:词|字|字母|单词)|哪(?:里|儿|些|个|种|一?[种个])?|是否|是不是|有没有|会不会|能不能|可不可以|要不要|需不需要|用不用|还是|与否"
        + @"|(?:取|设|选|定)?(?:成|到|为|得)?多(?:大|长|久|高|快|慢|少|深|宽)|(?:分为?|包括)?几(?:个|种|步|条|类|层|次|位|部分|阶段)|(?:比较|最|才|更)?(?:合适|恰当|合理)|优缺点|优点|缺点|优势|劣势|好处|坏处|利弊|区别|不同|异同|差别|差异|对比|比较|关系|联系|作用|原理|含义|意思|定义|概念|公式|步骤|流程|特点|特性|特征|用途|应用场景|分类|种类|缩写|全称"
        + @"|(?:帮我|给我|请|麻烦你?|你|再|能|可以|想让你|跟我)*(?:讲(?:讲|解|一?下|细|清楚|明白|透)?(?![义座师台])|说(?:说|明|一?下|清楚)|解释|介绍|总结|概括|简述|理解|弄懂|搞懂|弄清楚|搞清楚|了解)(?:一?下|一?点)?|(?:我)?(?:还是|有点)?(?:不太?|没(?:太|听|看)?|搞不|弄不|看不|听不)(?:懂|明白|清楚|理解)|(?:我)?(?:总是|老是|一直)?(?:分不清|搞混|弄混)|教(?:教)?我|告诉我|我?想(?:知道|了解|弄懂|搞懂|问)(?:一?下)?"
        + @"|帮我|给我|请问|请|麻烦你?|我们?|你|一下|一点|各(?:会|是|有|自)|分别|(?:会|能)?(?:发生|出现|导致|造成)|(?<=[\u4e00-\u9fff]{2})(?:里面?|当中|之中|中)(?!程|斯|断|缀|序|位|间|心)|(?:的)?(?:时候|情况下?|话)|如果|要是|假如|的|了|(?<=[\u4e00-\u9fff])(?:跟|和|与|及|或者?)(?=[\u4e00-\u9fff])|会(?=$|\W)|有(?=$|\W)|问题(?=$|\W)|好(?=$|\W)"
        + @"|\b(?:advantages?|disadvantages?|pros|cons|drawbacks?|benefits?|examples?|happens?|happen|occurs?|means?|meaning|works?|working|used?|using|useful|purpose|too|very|really|much|many|good|bad|best|better|simple|simply|plain|easy|words?|details?|detail|detailed|more|again|show|teach|walk|through|understand|confused|know|want|need|help|get|got|actually|exactly|basically|some|one|just|should|would|will|has|have|had|not|differ\w*|different|versus|vs|deal|handle|types?|steps?|kinds?|say|says|said|if|whether|quickly|briefly|short|let|me|us|please|remind|terms|make|makes|sense|point|idea|apa(?:kah)?|itu|yang|bagaimana|mengapa|kenapa|berapa|terangkan|jelaskan|contoh|beza|perbezaan|maksud|kelebihan|kekurangan|fungsi|dengan|antara|dan|tentang|saya|tolong)\b");

    /// <summary>Said of anything, on many a page: a passage that shares only these is not about what was asked ("你今天怎么样", "你叫什么名字").</summary>
    public static bool IsEveryday(string word) => SearchTerms.ForIndex(word) is var index && (index.Count == 0 || index.All(Everyday.Contains));

    private static readonly HashSet<string> Everyday = new(StringComparer.Ordinal)
    {
        "今天", "明天", "昨天", "后天", "最近", "现在", "以后", "以前", "刚才", "晚上", "早上", "下午", "上午", "周末", "时间", "时候", "名字", "天气", "心情", "生活", "感觉", "觉得", "喜欢", "东西", "事情", "问题", "办法", "方法", "朋友", "老师",
        "同学", "学生", "学校", "工作", "学习", "考试", "作业", "一个", "一些", "这样", "那样", "知道", "看到", "开始", "结束", "需要", "可能", "应该", "已经", "因为", "所以", "但是", "如果", "自己", "大家", "别人", "电影", "音乐", "手机", "电脑", "睡觉", "吃饭", "回家", "休息", "聊天",
        "today", "tomorrow", "yesterday", "now", "day", "week", "weekend", "time", "name", "weather", "life", "feel", "feeling", "like", "love", "thing", "problem", "way", "friend", "teacher", "student", "school", "work", "study", "exam", "assignment", "first", "last", "next", "new", "people", "go", "come", "see", "look", "think", "take", "movie", "music", "phone", "computer", "sleep", "eat", "home",
        "hard", "long", "good", "night", "morning", "talk", "chat", "joke", "story", "question", "answer", "help", "write", "start", "end", "here", "all", "no", "yes", "ok",
    };

    // a groan with the subject's name in it: "数据库为什么这么难啊", "哈希表好难", "maths is so boring"; "NP 问题为什么这么难" and "why is factoring so hard" ask
    private static readonly Regex Groan = Words(
        @"为什么(?:会)?(?:这么|那么)难(?=\W*[啊呀])|(?<!为什么会?)(?:怎么|咋)?(?:会)?(?:就)?(?:这么|那么|好|太|真(?:的|是)?|超级?|巨|有点|特别)(?:难|烦|累|无聊|枯燥|痛苦|讨厌|恶心|变态|离谱|可怕|折磨)(?:了|呀|啊|呢)*|烦死(?:我)?了?|累死(?:我)?了?|难死(?:我)?了?|学不(?:下去|进去|会)了?|(?:真的?|一点(?:都|也))?不想(?:学|上|写|考|看|背)|救命|崩溃|想哭|吐了|头(?:疼|秃|大)"
        + @"|(?<!\bwhy\s.*)\bso\s+(?:hard|boring|difficult|annoying|confusing|tiring|stupid)\b|\b(?:i\s+)?(?:hate|can['’]?t\s+stand|am\s+(?:so\s+)?(?:tired|sick|bored)\s+of|give\s+up\s+on)\b|\b(?:ugh|argh|lol|haha+)\b");

    // asked of the assistant itself, or of one's own day: "你今天怎么样", "晚饭吃什么好", "are you a real person". Nothing here may be said of a subject
    // ("人为什么会忘记", "you are given an array, …", "do you have an example" are questions)
    private static readonly Regex Chat = Words(
        @"^\W*你(?:们)?(?:今天|最近|现在|平时|还|也|真的?)*(?:怎么样|好吗|好不好|还好|过得|累|困|开心|难过|叫(?:什么|啥)|是(?:不是)?(?:谁|真人|机器人|人类?|男|女|在骗)|几岁|多大|喜欢|爱|会(?:不会)?(?:累|困|难过|生气|唱|跳|画|睡)|有(?:没有)?(?:女朋友|男朋友|感情|名字|朋友)|在干|无聊|忙|温柔|(?:能不能|可以|能)(?:温柔|别|不要|闭嘴|安静|正常))|你说我|你觉得哪个好[看听吃玩]"
        + @"|(?:早饭|午饭|晚饭|夜宵|早餐|午餐|晚餐|今晚|中午|晚上)(?:吃|喝)(?:什么|啥|点|哪)|(?:今天|周末|假期|最近)过得(?:怎么样|好吗|如何)|(?:点名|下雨|下课|放假)了?(?:吗|没)|^\W*(?:你|能不能|可以|能|请)*(?:说|讲|用)(?:中文|英文|人话)\W*(?:吗|行吗|好吗|可以吗|行不行)?\W*$"
        + @"|\bhow\s+(?:are|r|have)\s+(?:you|u)\b|\bhow['’]?s\s+it\s+going\b|\bwhat(?:['’]?s|\s+is)\s+your\s+(?:name|age|favou?rite)\b|\bwho\s+(?:are|made)\s+you\b|\bare\s+you\s+(?:a\s+|an\s+)?(?:ok|okay|real|human|robot|bot|person|alive|there|happy|tired|busy|free|sure)\b|\bdo\s+you\s+(?:like|love|sleep|dream|eat|feel|ever)\b"
        + @"|\bcan\s+you\s+(?:sing|dance|speak|stop|be\s+quiet)\b|\bwhat\s+should\s+i\s+(?:eat|wear|watch|cook|drink|play)\b|^\W*you(?:['’]re|\s+are)\s+(?:so\s+|the\s+|very\s+|really\s+)?(?:wrong|right|best|great|good|funny|nice|kind|stupid|useless|smart|welcome|amazing)\b|\bis\s+it\s+(?:raining|cold|hot|late)\b");

    // "那我明白了", "I understand it now": said of the answer just given
    private static readonly Regex Settled = Words(@"(?:我|就|都|终于|完全|大概|差不多)*(?:理解|弄懂|懂|明白|知道|清楚|了解)了(?!吗|没|么)|\bi\s+(?:now\s+|think\s+i\s+)?(?:understand|get|see)\b(?!\W+(?:how|why|what|where|when))");

    /// <summary>The sentence asks something of a subject.</summary>
    public static bool Asks(string? message) => AsksWords.IsMatch(Settled.Replace(message ?? string.Empty, " "));

    /// <summary>Only a groan about a subject (with it taken out nothing is asked any more), or something asked of the assistant itself.</summary>
    public static bool OnlyGroans(string? message) =>
        Chat.IsMatch(message ?? string.Empty) ||
        Groan.IsMatch(message ?? string.Empty) && !Asks(Regex.Replace(Groan.Replace(message!, " "), @"[?？!！\s]+$", string.Empty));

    /// <summary>What is asked about, without the asking.</summary>
    public static string Of(string? message) => Regex.Replace(Asking.Replace(message ?? string.Empty, " "), @"[^\p{L}\p{N}+#./\-]+", " ").Trim(' ', '.', '-', '/');

    /// <summary>
    /// A passage found for the question is about its subject: every word of it, two that are not said of anything, one the passage says more than once, or
    /// three characters in a row ("短作业" in 最短作业优先). Among two hundred lectures any single word stands somewhere.
    /// </summary>
    public static bool Shares(string subject, string passage)
    {
        if (subject.Length == 1) return SearchTerms.IsCjk(subject[0]) && passage.Count(c => c == subject[0]) > 2;   // 栈, 树, 熵: the page is full of it
        var body = SearchTerms.ForIndex(passage);
        var said = SearchTerms.ForQuery(subject).Where(t => t.Length > 1 && !t.All(char.IsDigit)).ToList();
        var shared = said.Where(t => !Everyday.Contains(t) && body.Contains(t)).ToList();
        if (shared.Count != 1) return shared.Count > 1;
        return said.All(body.Contains) || body.Count(shared[0].Equals) > 1
            || Enumerable.Range(0, Math.Max(0, subject.Length - 2)).Select(i => subject.Substring(i, 3))
                .Any(run => run.All(SearchTerms.IsCjk) && run.Contains(shared[0], StringComparison.Ordinal) && passage.Contains(run, StringComparison.Ordinal));
    }

    // "那好吧", "that was fast": somebody says something, no name of a subject
    private static readonly Regex Sentence = Words(@"[我你您他她它咱]|^[那这]|[吧啊呀啦哦嘛呢了]\W*$|\b(?:i|you|he|she|it|we|they|that|this|was|were|is|are|am|my|your|let)\b");

    /// <summary>Nothing but the subject was typed ("时间片轮转", "RR 调度"): every word of it is in the passage, or in the name of its file.</summary>
    public static bool IsAll(string message, string passage, string file)
    {
        var (terms, body) = (SearchTerms.ForQuery(message), SearchTerms.ForIndex(passage).ToHashSet(StringComparer.Ordinal));
        var name = SearchTerms.ForIndex(file).ToHashSet(StringComparer.Ordinal);
        return message.Trim().Length <= 40 && !Sentence.IsMatch(message) && terms.Count > 0 && terms.All(t => body.Contains(t) || name.Contains(t)) && terms.Any(t => body.Contains(t) && !Everyday.Contains(t));
    }
}
