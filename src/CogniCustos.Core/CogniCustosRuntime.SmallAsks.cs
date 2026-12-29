using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>12-27, after the sixth pack: small questions that were heard rightly and answered beside the point.</summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        // 「原来是几号来着」, "when was it before", "what was the old time"
        SaWas = new(@"(?:原来|原先|之前|本来|原本|改之?前|一开始)(?:的)?(?:时间|日子)?(?:是|定的?|说的?|约的?|排的?)?(?:在)?(?:几号|几点|哪一?天|什么时候|啥时候|周几|星期几|礼拜几|多少)|\b(?:what|when|which)\b[^?\n]{0,24}\b(?:was\s+it|it\s+was|was\s+that)\b[^?\n]{0,16}\b(?:before|originally|at\s+first|to\s+begin\s+with)\b|\b(?:what|when)(?:['’]?s|\s+is|\s+was)\s+the\s+(?:old|original|previous)\s+(?:time|date|day|hour|deadline|one)\b|\bwhat\s+(?:day|time|date)\s+was\s+it\s+(?:before|originally)\b", Loose),
        // "how should i split the weekend for revision", 「周末两天怎么安排复习比较好」: advice, and no plan is ordered
        SaAdvice = new(@"怎么(?:安排|分配|规划|复习|分)[^，,。？?]{0,12}(?:比较好|好一点|才好|合适|合理|好(?:呢|啊|呀)?[？?]?$)|(?:有什么|有啥)(?:建议|好办法)|\bhow\s+(?:should|would|do|can)\s+(?:i|we|you)\b[^?\n]{0,24}\b(?:split|divide|organi[sz]e|plan|spend|use|arrange|tackle|approach|revise|study)\b|\bwhat(?:['’]?s|\s+is)\s+(?:the\s+best|a\s+good)\s+way\b|\bany\s+(?:tips|advice|ideas?)\b", Loose),
        SaPlanFor = new(@"^\s*(?:给|为)(?<x>.{1,30}?)排(?:个|一个|一份)?(?:学习|复习)?计划|^\s*(?:Make|Plan)\s+(?:a\s+)?(?:study|revision)\s+plan(?:\s+for\s+(?<x>.{1,40}?))?\W*$", Loose),
        // 「还有三天，那行」: days that are left, and nothing is put off
        SaLeft = new(@"^\W*(?:(?:那|哦|噢|嗯|好|行|so|ok|oh)[，,\s]*)*(?:还有|还剩|只剩|剩下?|就剩)\s*[一二两三四五六七八九十\d]{1,3}\s*个?(?:天|周|星期|礼拜|月|小时|钟头)|\b(?:\d{1,2}|one|two|three|four|five|six|seven|a\s+few)\s+(?:more\s+)?(?:days?|weeks?|hours?)\s+(?:left|to\s+go)\b", Loose),
        // 「多少钱来着」, "how much is it again": money, and no marks of a course
        SaAmount = new(@"多少钱|几块钱?|什么价|价格|要花多少|\bhow\s+much\s+(?:is|was|were|are|does|do|did|will)\b(?![^?\n]*\b(?:worth|count|grade|marks?|percent|time|left|longer|weigh)\b)|\bwhat(?:['’]?s|\s+is|\s+was)\s+the\s+(?:price|cost|fee)\b|\bwhat\s+(?:does|did|will)\s+\S+\s+cost\b", Loose),
        SaWhatIsOn = new(@"有什么安排|有空|没有?事|^\s*(?:What\s+is\s+on|Is\s+.{1,30}\s+free|Am\s+I\s+free)\b", Loose),
        SaIndefinite = new(@"(?:啥|什么|谁|哪里?|哪儿|怎么)(?:样)?(?:都|也)", RegexOptions.CultureInvariant),
        SaThird = new(@"\bthe\s+student\b|\bno\s?(?:body|one)\s+else\s+can\s+tell\b|(?:只有)?学生(?:自己|本人)", Loose);

    /// <summary>The guide page the last answer was, and its turn.</summary>
    private (string Id, int Turn)? _guidePage;

    /// <summary>The model that read the page said that it does not answer this.</summary>
    private bool _guideUnsaid;

    /// <summary>How sure the reader was of the kind of the sentence now in hand.</summary>
    private double _kindSure = 1;

    /// <summary>
    /// 「还有三天，那行」, heard as "put it off by three days" with a share of 0.44, was written into the calendar at once (2B, 12-27). Of the orders heard with less than 0.8 a good half were none
    /// (the small model 18 of 29 on the used talks, the bigger one 6 of 14): what they change is only shown.
    /// </summary>
    private bool UnsureOfIt()
    {
        if (_kindSure >= 0.8) return false;
        NoteMeant($"not sure that it is an order ({_kindSure.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}): only shown");
        return true;
    }

    /// <summary>Heard as an order with little more than a guess, and no word of the sentence orders anything: talk.</summary>
    private bool GuessedOrder(Meaning read, string said) =>
        read.Kind == MeaningReader.Order && _kindSure < 0.65
        // "film night starts later", "finish sunday" of the task that was just spoken of: it is asked about, or shown (12-28)
        && !(read.Say is [{ } onlyOne] && (FtLater.IsMatch(onlyOne.Trim()) || _kindSure >= 0.5 && said.Length <= 40 && !(MeantDropCard.IsMatch(onlyOne.Trim()) && !MeantDropsIt.IsMatch(said)) && read.Lean is { Length: > 1 } leansOn && SaysDay(said) && _talkSoFar.Count > 0 && (_talkSoFar[^1].Said + "\n" + _talkSoFar[^1].Answer).Contains(leansOn, StringComparison.OrdinalIgnoreCase))) && !(NwReader && read.Say.All(x => Regex.IsMatch(x, @"^(?:Add\b|加)", Loose)) && (GwMustDo.IsMatch(said) || read.Say is [{ } told9] && NtHasHour(told9, FrameClock().Date) && NtHasHour(said, FrameClock().Date) && AkDaysOf(OneSpelling.Of(said)).Count == 1 && !AsksByForm(said) && !GwIsOver.IsMatch(said))) && !ChangeAsked.IsMatch(said) && !LeanChanges.IsMatch(said) && !RkPutsDown.IsMatch(said) && !PutsDown(said) && !AsksToDelete(said) && !SaysCancelled(said) && !MeantDropsIt.IsMatch(said) && !IsChangeRequest(said) && !MeantOfName.IsMatch(said);

    /// <summary>「原来是几号来着」 right after a change that was written at once: the day it had before stands in the record of that change.</summary>
    private ChatReply? WasAsked(string message) =>
        _lastAtOnce is { } last && _turnNo - last.Turn <= 3 && SaWas.IsMatch(_meant?.Typed ?? message) ? Program(message, FrameReply(FrameMessages.T438(last.Title, last.Was, last.Now)), "was-before") : null;

    private static bool AsksAdvice(string said, string? plan, IReadOnlyList<MeaningLine> lines) =>
        plan is not null && SaPlanFor.Match(plan.Trim()) is { Success: true } of && SaAdvice.IsMatch(said) && !lines.Any(l => l.Name.Length > 1 && (SaidWhole(said, [l.Name]).Count > 0 || of.Groups["x"].Value.Contains(l.Name, StringComparison.OrdinalIgnoreCase)));

    /// <summary>「周末两天怎么安排复习比较好」, read as what is on at the weekend, or as the page on study plans: how it is best done was asked (2B, 12-27).</summary>
    private static bool AdviceOfDays(Meaning read, string said, IReadOnlyList<MeaningLine> lines) =>
        read is { Kind: MeaningReader.Ask or MeaningReader.App, Say: [{ } asked] } && SaAdvice.IsMatch(said) && !lines.Any(l => l.Name.Length > 1 && SaidWhole(said, [l.Name]).Count > 0)
        && (read.Kind == MeaningReader.App ? read.Lean.StartsWith("page:study-plan", StringComparison.Ordinal) && !NamesTheApp.IsMatch(said) : SaWhatIsOn.IsMatch(asked));

    /// <summary>"how much is it again", of a thing that has no amount beside it: that is told, and nothing is made up. Null when something is written there, or no thing is meant.</summary>
    private string? NoAmountOf(MeantTurn meant, string message, string facts)
    {
        if (!SaAmount.IsMatch(meant.Typed)) return null;
        var name = _meantNames.Where(n => n.Length > 1 && (meant.Read.Lean.Equals(n, StringComparison.OrdinalIgnoreCase) || message.Contains(n, StringComparison.OrdinalIgnoreCase))).OrderByDescending(n => n.Length).FirstOrDefault();
        if (name is null) return null;
        var beside = string.Join("\n", facts.Split('\n').Where(l => l.Contains(name, StringComparison.OrdinalIgnoreCase))).Replace(name, " ", StringComparison.OrdinalIgnoreCase);
        beside = Regex.Replace(beside, @"\d{4}-\d\d-\d\d|\d{1,2}[:：]\d\d|\d{4}年|\d{1,2}月\d{1,2}日|\b\d{1,2}\s+(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\w*(?:\s+\d{4})?|^\W*\d{1,2}[.)]|\(in\s+\d+\s+days?\)|\(\d+\s+days?\s+ago[^)]*\)|（(?:还有\s*)?\d+\s*天[^）]*）", " ", Loose | RegexOptions.Multiline);
        return beside.Any(char.IsDigit) ? null : name;
    }

    /// <summary>A question about the program that was read into words that name none of it, right behind talk: 「感觉自己啥都学不会」, 「尤其是数据库」.</summary>
    private bool TalkGoesOn(Meaning read, string said) =>
        read is { Kind: MeaningReader.App, Say: [{ } asked] } && _talkTurn == _turnNo - 1 && !NamesTheApp.IsMatch(said) && !AsksByForm(said) && !said.TrimEnd().EndsWith('?') && !said.TrimEnd().EndsWith('？')
        && !SubjectAsked.Shares(SubjectAsked.Of(said), asked);

    /// <summary>A text was changed, and a day or an hour of it is gone that nobody wanted out (「别写去医院，写身体不舒服」 left out 「周一下午」).</summary>
    private static bool LostWhen(string had, string now, string wish) =>
        !SaTakesOut.IsMatch(wish) && WeekdaysIn(had).Except(WeekdaysIn(now)).Any() && !WeekdaysIn(wish).Any() && !Regex.IsMatch(wish, @"[今明后]天|今晚|明晚|\b(?:today|tonight|tomorrow)\b|\d", Loose);

    private static readonly Regex SaTakesOut = new(@"短|简|一句|去掉|删|(?:别|不要|不用)(?:提|说|写)(?:时间|日子|哪天|周|星期|几点|什么时候)|\b(?:short\w*|brief\w*|leave\s+out|without|remove|delete|drop|take\s+out|one\s+line)\b", Loose);
}

public static partial class FrameMessages
{
    public static string T438(string title, string was, string now) => PromptLanguage.A($"改之前是 {was}；现在{Shown(title)}是 {now}。", $"Before the change it was {was}. {Shown(title)} is now {now}.", $"Sebelum diubah: {was}. {Shown(title)} kini {now}.");

    /// <summary>The page was just shown, and it does not answer this.</summary>
    public static string T439(string page) => PromptLanguage.A($"使用说明里没写这一点，刚才那页《{page}》就是它讲的全部。在程序里试一下最快。", $"The guide does not say that; the page \"{page}\", which you have just seen, is all it has on this. Trying it in the program is the quickest way to find out.", $"Panduan tidak menyatakannya; halaman \"{page}\" tadi ialah semua yang ada tentang perkara ini. Cuba terus dalam program.");

    public static string T441(string title) => PromptLanguage.A($"{Shown(title)}没记金额。你告诉我多少，我可以记在备注里。", $"No amount is noted for {Shown(title)}. Tell me and I can keep it as a note.", $"Tiada jumlah dicatat untuk {Shown(title)}. Beritahu saya dan saya boleh simpan sebagai nota.");

    public static string T440() => PromptLanguage.A("使用说明里没直接写这一点，最接近的是这一页：", "The guide does not say this in so many words. This is the nearest page:", "Panduan tidak menyatakannya secara langsung. Ini halaman yang paling hampir:");
}
