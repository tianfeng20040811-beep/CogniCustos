using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// W15 (real window, 12-24): the student asks to have something written down ("记一条笔记：图书馆二楼的插座最多", "Take a note: the second floor has the
/// most sockets", "Ali 的电话是 …，帮我记下来"). Read by the program, so the three models do the same: the 1.5B asked 「是哪一天？」, the 3B and the 7B went to
/// their own writing tool. Two ways to ask: the words name a note, and whatever follows is it; or they only say to put it down, and then what
/// follows has to be a fact. A thing to do ("帮我记一下：买牛奶") and a thing that happens ("帮我记一下小组会") belong in the plans, as before.
/// </summary>
/// <param name="Text">What is to be written, in the student's words; empty when they said none.</param>
/// <param name="Named">The words name a note, or say to write it down.</param>
public sealed record NoteAsked(string Text, bool Named)
{
    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline;

    private const string LeadZh = @"^\s*(?:(?:麻烦你?|请你?|你|帮忙|[帮替给]我们?|能不能|能否|可不可以|可以|能|先|再|也|顺便|顺手|另外|还有|好的?|嗯|那|来|我(?:想|要)|(?:这个|这点|这条)?[要得](?=记))\s*[,，]?\s*)*",
        LeadEn = @"^\s*(?:(?:please|pls|hey|hi|ok(?:ay)?|also|and|now|just|can\s+you|could\s+you|would\s+you|will\s+you|help\s+me(?:\s+to)?|i(?:\s+want|\s+need|\s+would\s+like|['’]d\s+like)\s+(?:you\s+)?to|tolong)\b\s*,?\s*)*",
        NoteZh = "(?:笔记|便签|便条|备忘录?)", MineZh = @"(?:我的?|今天(?:页)?的?|今天页上的?)?\s*", MineEn = @"(?:my|the|today['’]?s?)\s+(?:today\s+)?",
        AndDone = @"(?:[,，。.!！\s]*(?:谢谢你?|多谢|好吗|可以吗|行吗|好不好|吧|一下|thanks?(?:\s+you)?|please|ok(?:ay)?))*[?？。.!！\s]*$";

    // the words that name a note, and what follows a colon, a comma or a space
    private static readonly Regex[] Named_ =
    [
        new(LeadZh + @"(?:记录|写下|记下|记|写|加|做|添加|添|存|新建|新增|建)\s*(?:一?下|上)?\s*(?:[一1]?\s*[个条则]|一)?\s*新?的?\s*" + NoteZh
            + @"\s*(?<colon>[:：]|(?:内容是?|里?面?写(?:上|着)?|说)\s*[:：])\s*(?<t>.+)$", Opt),
        new(LeadZh + @"(?:记录|写下|记下|记|写|加|添加|添|存|新建|新增|建)\s*(?:一?下|上)?\s*(?:[一1]\s*[个条则]|[个条则]|一)\s*新?的?\s*" + NoteZh + @"\s*[,，。\s—-]*(?:内容是|说)?\s*(?<t>[^\s,，。:：—-].+)$", Opt),
        new(LeadZh + @"(?:" + MineZh + NoteZh + @"\s*(?:里面?|中|上|本里)?\s*(?:加|记|写|添)\s*(?:上|下)?\s*一?[条句个笔]|记\s*一\s*[条笔])\s*(?<colon>[:：,，])\s*(?<t>.+)$", Opt),
        new(LeadZh + @"(?:在|往)\s*" + MineZh + NoteZh + @"\s*(?:里面?|中|上|本里)?\s*(?:记|写|加|添|补|存)\s*(?:上|下|进)?\s*(?:一下|一?[条句个笔]|一行)?\s*(?<colon>[:：])?[,，\s]*(?<t>[^\s,，:：].+)$", Opt),
        new(LeadZh + @"(?:记录|记|写|加|存|保存)\s*(?:到|进|在)\s*" + MineZh + NoteZh + @"\s*(?:里面?|中|上|本里)?\s*(?<colon>[:：]|[,，])\s*(?<t>.+)$", Opt),
        new(LeadZh + @"(?:把|将)\s*(?<t>.{2,}?)\s*(?:记录|记|写|加|存|放|保存|添加)\s*(?:到|进|在|入)\s*" + MineZh + NoteZh + @"\s*(?:里面?|中|上|本里)?(?:去)?" + AndDone, Opt),
        new(@"^\s*(?<t>.{2,}?)\s*[,，。；;]\s*(?:(?:麻烦你?|请你?|你|帮忙|[帮替给]我们?|把(?:它|这个|这条))\s*)*(?:(?:记|写|加|存)(?:到|进|在)\s*" + MineZh + NoteZh + @"(?:里面?|中|上)?|(?:记|写|做|加)\s*(?:一?[个条则]|成)\s*"
            + NoteZh + ")" + AndDone, Opt),
        new(LeadEn + @"(?:take(?:\s+down)?|make|add|save|leave|create|keep)\s+(?:(?:a|an|this|the|one|another|me\s+a)\s+)?(?:(?:quick|short|new|small|little|personal)\s+)*notes?(?:\s+(?:down|for\s+me|to\s+self|in\s+" + MineEn + @"notes?|on\s+(?:the\s+)?today(?:\s+page)?))?"
            + @"\s*(?<colon>[:—–]|\s-\s|,)\s*(?:that\s+)?(?<t>.+)$", Opt),
        new(LeadEn + @"(?:take|make|add|save|leave|create|keep)\s+(?:a|another|me\s+a)\s+(?:(?:quick|short|new|small|little|personal)\s+)*note(?:\s+for\s+me)?\s+(?:that\s+(?!says)|saying\s+(?:that\s+)?|to\s+(?=\w)|of\s+(?=the\s|my\s))(?<t>.+)$", Opt),
        new(LeadEn + @"(?:take|make|add|save|leave|create|keep)\s+(?:a|another)\s+note\s+(?:about|on)\s+(?<t>[^:\n]{2,40}(?<colon>:)\s*.+)$", Opt),
        new(LeadEn + @"(?:write|take|put)\s+(?:this|the\s+following)\s+down\s*(?<colon>[:—–])\s*(?<t>.+)$", Opt),
        new(LeadEn + @"(?:let\s+me\s+)?note\s+(?:something|this|one\s+thing|the\s+following)\s*(?:down)?\s*(?<colon>[:—–])\s*(?<t>.+)$", Opt),
        new(@"^\s*(?:i\s+(?:want|need|would\s+like)\s+you\s+to|(?:can|could)\s+you(?:\s+please)?|also|just)\s+note\s+that\s+(?!down\b)(?<t>.+)$", Opt),
        new(@"^\s*(?<t>.{4,}?)\s*[,.;]\s*(?:(?:please|pls|can\s+you|could\s+you)\s+)*(?:add|put|save|write)\s+(?:that|this|it)\s+(?:down\s+)?(?:in|to|into)\s+" + MineEn + @"notes?" + AndDone, Opt),
        new(LeadEn + @"(?:note|jot)\s+(?:this\s+|it\s+)?down\s*(?:(?<colon>[:—–]|\s-\s|,)|\s(?=that\s))\s*(?:that\s+)?(?<t>.+)$", Opt),
        new(LeadEn + @"(?:add|put|save|write|store|record)\s+(?:(?:this|it)\s+)?(?:(?:down\s+)?in|to|into)\s+" + MineEn + @"notes?\s*(?<colon>[:—–]|\s-\s|,|\sthat\s)\s*(?:that\s+)?(?<t>.+)$", Opt),
        new(@"^\s*in\s+" + MineEn + @"notes?\s*,?\s*(?:write|put|add|save)\s*(?:down\s*)?(?<colon>[:—–,]|that\s)?\s*(?<t>.+)$", Opt),
        new(LeadEn + @"(?:add|put|save|write|store|record)\s+(?:down\s+)?(?:that\s+)?(?<t>.{4,}?)\s+(?:in|to|into)\s+" + MineEn + @"notes?" + AndDone, Opt),
        new(LeadEn + @"(?:catat(?:kan)?(?:\s+(?:dalam|di|ke)\s+nota)?|(?:buat|simpan|tulis|tambah)\s+nota)\s*(?:ini)?\s*(?<colon>[:—–,])\s*(?<t>.+)$", Opt),
    ];

    // a label or a word that a notice and a question hold as well: only with one line behind it, and no question in it
    private static readonly Regex Labelled = new(@"^\s*(?:" + NoteZh + @"|(?:note\s+(?:to\s+self|for\s+my\s?self)|(?:(?:quick|new|short)\s+)?note|nota))\s*[:：]\s*(?<t>.+)$|^\s*note\s+that\s+(?<t>.+)$", Opt);

    // only "put it down": what follows has to be a fact
    private static readonly Regex[] PutDown =
    [
        new(LeadZh + @"(?:记|写)(?:录一?下|一下|下来?|住|上|着|(?=[:：]))\s*[哈啊哦呀吧噢嘛]?\s*[:：,，]?\s*(?<t>.+)$", Opt),
        new(@"^\s*(?<t>.{2,}?)\s*[,，。；;]\s*(?:(?:麻烦你?|请你?|你|帮忙|[帮替给]我们?|把(?:它|这个|这条))\s*)*(?:记|写)(?:录一?下|录|一下|下来?|住)" + AndDone, Opt),
        new(LeadEn + @"(?:(?:note|jot|write)\s+down|remember(?:\s+this(?=\s*:))?|keep\s+in\s+mind)\s*[:,]?\s+(?!to\b|when\b|how\b|what\b|me\b|this\b|it\b)(?:that\s+)?(?<t>.+)$", Opt),
        new(@"^\s*(?<t>.{4,}?)\s*[,.;]\s*(?:(?:please|pls|can\s+you|could\s+you)\s+)*(?:(?:write|note|jot)\s+(?:that|this|it)\s+down|remember\s+(?:that|this|it)(?:\s+for\s+me)?|make\s+a\s+note(?:\s+of\s+(?:that|this|it))?)" + AndDone, Opt),
    ];

    private static readonly Regex Bare = new(
        LeadZh + @"(?:记|写|加|做|新建|建)\s*(?:一?下)?\s*(?:[一1]?\s*[个条则]|一)\s*新?的?\s*" + NoteZh + @"\s*[:：]?" + AndDone + "|"
        + LeadEn + @"(?:take|make|add|write|create)\s+a\s+(?:(?:quick|short|new)\s+)*note(?:\s+for\s+me)?\s*:?" + AndDone, Opt);

    // what was said or shown before, not words to write; behind a colon only when it is all that stands there
    private static readonly Regex OnlyRefers = new(
        @"^\s*(?:(?:把)?(?:[这那]个?|它|上面|以上|前面|刚才|刚刚|全部|所有)(?:的)?(?:内容|回答|答案|结果|话|东西|一?[条段句点])?(?:这个|那个)?|(?:this|that|it|these|those|everything|all\s+of\s+(?:this|that|it)|the\s+above|(?:the|your)\s+(?:answer|result|summary))(?:\s+one)?)\s*[。.!！]*$", Opt);

    private static readonly Regex Refers = new(
        @"^\s*(?:(?:[这那](?!里的?|边|栋|家|门课|学期|周|个?月|台|本|位|间|层|次考)|它|上面|以上|前面|刚才|刚刚|全部|所有|你[的说刚写]|答案|回答|结果|下面|第.{1,3}[条点段句])"
        + @"|(?:this|that|it|these|those|them|everything|all\s+(?:of|this|that)|the\s+(?:above|answer|result|summary|list)|the\s+(?:last|first|second|third)\s+(?:one|point|item|part|sentence|answer|paragraph)|what\s+you|your|an?\s+(?:summary|list)|notes?)\b)", Opt);

    // without a colon these words ask the assistant to make the note: "做个笔记，总结第三章"
    private static readonly Regex Makes = new(
        @"^\s*(?:总结|整理|概括|归纳|关于|根据|翻译|列[出一个]|解释|讲[讲解一]|提炼|摘[录要]|用[中英]文|的|吗|呢|软件|方法|技巧|模板|格式|本子?)|^\s*(?:about|on|from|summari[sz]\w*|explain\w*|translat\w*|list\w*)\b", Opt);

    // a second thing asked for in the same sentence: written into the note it would be lost
    private static readonly Regex AsksMore = new(
        @"[,，。；;\n]\s*(?:然后|再|另外|顺便|还有|同时|并且?|接着)?\s*(?:帮我|请你?|给我|提醒我|告诉我|(?:然后|再|顺便|接着)\s*(?:总结|翻译|加|把|写|讲|解释|查|找|删|改|排))"
        + @"|(?:[,.;\n]|\b(?:and|then|also)\b)\s*(?:(?:and|then|also|please)\s+)*(?:remind\s+me|tell\s+me|give\s+me|show\s+me|help\s+me|(?:can|could)\s+you|(?:then|also|please)\s+(?:add|put|summari[sz]e|translate|explain|write|list|find|delete|move))\b", Opt);

    // wishes for the assistant itself: they belong in the guidance, and no note makes it follow them
    private static readonly Regex ForAssistant = new(@"回答|回复我|以后(?:都|请|别|不要|用)|下次(?:请|别|不要|用)|用[中英]文|叫我|称呼我|^\s*(?:你|别|不要)|\b(?:answers?|reply|replies|call\s+me|you|your)\b", Opt);

    // the student has to do it, or it is theirs to go to
    private static readonly Regex ToDo = new(@"^\s*(?:我们?)?\s*(?:不|要|得|需要|还要|记得|别忘|必须|该|有|在|去|买|交|带|想)|^\s*(?:i|we)\s+(?:have|need|must|should|want|am|are|will)\b|^\s*to\s", Opt);

    private static readonly Regex Fact = new(
        @".(?:在|是|有|占|最|可以|不能|不[办收开供接提带上]|不用|不需要|不许|不让|不考|不算|叫|位于|等于|属于|包括|密码|只|很|比|没有|开门|关门|开放|免费|够|适合|容易|[=＝])"
        + @"|\w\s+(?:is|are|was|were|has|have|had|can|cannot|can['’]t|do(?:es)?(?:n['’]t|\s+not)|needs?|means?|costs?|closes?|opens?|counts?|covers?|holds?|uses?|lives?|works?|takes?|says?|starts?|belongs?|allows?|contains?|adalah|ialah|ada|boleh)\b|=", Opt);

    /// <summary>
    /// A password, a code, a card or an identity number: the notes are not encrypted and are sent along with questions to the models, so the program does
    /// not write one there by itself. An address, a telephone number and a matric number are what notes are for.
    /// </summary>
    public static bool HoldsSecret(string text) =>
        SensitiveContentChecker.Find(text).Any(s => s.Kind is "password" or "otp" or "card" or "ic_number" or "api_key" or "private_key") || Secret.IsMatch(text);

    private static readonly Regex Secret = new(
        @"(?:密码|口令|取款码|验证码|身份证|护照|银行卡|信用卡|\b(?:pin|passwords?|passcode|passport|(?:ic|identity\s+card|bank\s+account|credit\s+card|debit\s+card)\s+(?:number|no\.?)|cvv)\b)"
        + @"[^,，。;；\n]{0,14}?(?:[A-Za-z]{0,4}\d{3,}|[零〇一二三四五六七八九十]{4,}|[一二两三四五六七八九]个[零一二三四五六七八九])|\b(?:pin|password|passcode)\s+(?:is|was)\s+\S*(?:\d|(?:one|two|three|four|five|six|seven|eight|nine|zero)\s)", Opt);

    /// <summary>The hours a place keeps ("the library closes at 10 pm") are no hour of the student's day.</summary>
    public static bool OpeningHours(string text) => Opening.IsMatch(text);

    private static readonly Regex Opening = new(@"开门|关门|开放|营业|闭馆|开馆|\b(?:opens?|closes?|is\s+(?:open|closed))\b", Opt);

    // a room or a thing named after a class is none
    private static readonly Regex Rooms = new(
        @"(?:实验|会议|自习|办公|讨论|教)室|\b(?:lab(?:oratory)?|class|meeting|lecture|exam|study|discussion)\s*(?:rooms?|halls?|printers?|codes?|doors?|manuals?|computers?|locks?|lockers?)\b", Opt);

    // of a test, a class or a meeting: only what holds for it whatever its day is
    private static readonly Regex FactOfEvent = new(
        @"占|不(?:用|能|考|需要|许|让|算|计)|可以|能带|范围|包括|最|[开闭]卷|计入|线上的|[%％]|\b(?:worth|counts?|covers?|allowed|percent|open[- ]book|closed[- ]book|does\s+not|doesn['’]t|can(?:not|['’]t)?)\b", Opt);

    /// <summary>The note a sentence asks for; null when it asks for something else. The dates in it are for the caller to read.</summary>
    public static NoteAsked? Read(string? message)
    {
        var said = (message ?? string.Empty).Replace("\r\n", "\n").Trim();
        if (said.Length is 0 or > 4000) return null;
        if (Bare.IsMatch(said)) return new NoteAsked(string.Empty, true);

        foreach (var form in Named_)
        {
            if (form.Match(said) is not { Success: true } m) continue;
            var (text, colon) = (Clean(m.Groups["t"].Value, said), m.Groups["colon"].Success);
            if (text.Length < 2 || (colon ? OnlyRefers : Refers).IsMatch(text) || AsksMore.IsMatch(text) || AsksAtEnd(text)) return null;
            if (!colon && (Makes.IsMatch(text) || CogniCustosRuntime.AsksByForm(text))) return null;
            return new NoteAsked(text, true);
        }

        if (said.Contains('\n')) return null;
        if (Labelled.Match(said) is { Success: true } label)
        {
            var text = Clean(label.Groups["t"].Value, said);
            return text.Length < 4 || Refers.IsMatch(text) || AsksMore.IsMatch(text) || ForAssistant.IsMatch(text) || CogniCustosRuntime.AsksByForm(text) ? null : new NoteAsked(text, true);
        }

        foreach (var form in PutDown)
        {
            if (form.Match(said) is not { Success: true } m) continue;
            var text = Clean(m.Groups["t"].Value, said);
            if (text.Length < 4 || Refers.IsMatch(text) || Makes.IsMatch(text) || AsksMore.IsMatch(text) || ForAssistant.IsMatch(text) || ToDo.IsMatch(text)
                || CogniCustosRuntime.AsksByForm(text) || !Fact.IsMatch(text)) return null;
            return CogniCustosRuntime.NamesEvent(Rooms.Replace(text, " ")) && !FactOfEvent.IsMatch(text) ? null : new NoteAsked(text, false);
        }

        return null;
    }

    // "能不能帮我记一条笔记：…？", "Can you note down: …, please?": the question mark and the thanks are for the assistant
    private static string Clean(string text, string said)
    {
        text = text.Trim();
        text = Regex.Replace(text, @"(?:[,，。.!！\s]+(?:谢谢你?|多谢|好吗|可以吗|行吗|thanks?(?:\s+you)?|please))+[?？。.!！\s]*$", string.Empty, Opt).Trim();
        if (Regex.IsMatch(said, @"^\s*(?:(?:你|请)?\s*(?:能不能|能否|可不可以|可以|能)|(?:can|could|would|will)\s+you\b)", Opt)) text = text.TrimEnd('?', '？', ' ');
        return text.Length > 2 && (text[0], text[^1]) is ('"', '"') or ('“', '”') or ('「', '」') ? text[1..^1].Trim() : text;
    }

    // a pasted text with a question under it is for the assistant to answer
    private static bool AsksAtEnd(string text) =>
        text.Contains('\n') && text[(text.LastIndexOf('\n') + 1)..] is var last && (CogniCustosRuntime.AsksByForm(last) || WorkNow.AsksForIt(last));
}
