using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27: a question on a course plan that no form of the program fits: the program writes down what follows from the plan (PlanFacts.cs), and a model names the sentence that answers.
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        // words that turn a plain question into another one: "the second biggest", 「差多少」. The plain forms do not see them
        PkRank = new(@"\b(?:second|2nd|third|3rd|fourth|next)[\s-]+(?:biggest|most|highest|largest|smallest|lowest|heaviest)\b|\brunner|第[二三四]\s*(?:大|多|高|重|小|少)|其次|排第[二三四]|仅次", Loose),
        PkDiffers = new(@"\bagainst\s+(?:all|everything|the)\b|\bdifference\b|\bhow\s+much\s+(?:more|less|worse)\b|\bcompared\b|\b(?:worth|counts?|weighs?)\s+(?:more|less)\b|\bby\s+how\s+much\b|\b(?:more|less|bigger|smaller|heavier|lighter|higher|lower)\s+than\b|\b(?:the\s+)?same\s+(?:as|weight|amount|share|marks?|percent\w*)\b|\b(?:weigh|count|worth)\s+(?:the\s+same|as\s+much)\b|\bcompare\b|[多高重少低轻大小]还是[^，,。？?]{1,12}[多高重少低轻大小]|哪[个项](?:的)?占比|差(?:多少|几分|多大|了?多少)|哪(?:一)?[个项](?:占)?[得的]?(?:分)?(?:多|少|大|小|高|低|重)|\bwhich\b[^?]{0,24}\b(?:bigger|heavier|higher|more)\b|多扣(?:多少|几)|少扣|相差|比[^，,。？?]{1,14}?(?:多|少|高|低|重)|(?:占|分)[^，,。？?]{0,6}一样(?:多|高|重)?", Loose),
        // "the week before the midterm", 「二次型前一次讲的是啥」
        PkBeside = new(@"\b(?:week|lecture|topic|class|one)\s+(?:right\s+)?(?:before|after)\b|\b(?:right|just)\s+(?:before|after)\b|\bsame\s+week\b|\bthat\s+week\b|[前后上下]面?(?:那|的)?一?(?:周|次|节|讲|个)(?=[^，,。？?]{0,6}(?:讲|上|学|教|内容|是|有|干|做|什么|啥|呢))|[那同]一?周|加(?:起来|在?一起)|合起来|\b(?:together|combined|altogether|added\s+up)\b", Loose),
        // what is asked of the student's own days is no question on the plan
        PkOwnDays = new(@"\b(?:do|am|are)\s+(?:i|we)\s+(?:have|free|busy)\b|\bmy\s+(?:calendar|schedule|week|day)\b|\bfree\b|我(?:有|还有|要)(?:什么|啥|几)|有空|空闲|日历|日程|忙不忙", Loose),
        // words that turn a plain question on a plan into another one; the plain forms drop them ("do the two quizzes count more than the assignment", 「期中占的跟谁一样多」)
        PkTurns = new(@"\b(?:which|what)\s+week\s+(?:do|did|will|are|does)\s+(?:we|i|it|they)\s+(?:get|reach|come|start|begin|hit)\b|\bsplit\s+up\b|\bbroken\s+down\b|\bbreak\s*-?down\b|\b(?:the\s+)?same\b|\bequal|\bbefore\b|\bafter\b|\bexcept\b|\bbesides\b|\bapart\s+from\b|\bwithout\b|\bother\s+than\b|\brest\b|\bleft\b|\bremain|\belse\b|\beverything\b|\brank|\bsort\b|\bby\s+(?:weight|share)\b|\border\s+(?:the|of|them|by)\b|\bat\s+(?:most|least)\b(?=\s+(?:\d|one|two|three|half|a\b|how))|(?<=\b(?:how|what|which|counts?|worth|percent|weighs?|need)\b[^.?!]{0,40})\bat\s+(?:most|least)\b|\bmax(?:imum)?\b|\bhalf\b|\bwhich\s+(?:two|2|three|3)\b|\bnot\b|\bsave\b|\bhand(?:ed)?\s+in\b|\bnothings?\b|\bbreak\s+week\b|\bbusiest\b|\bin\s+the\s+(?:course\s+)?(?:plan|outline|syllabus)\b|\bbetween\b|\brelative\s+to\b|\b(?:which|what)\s+weeks\b|\bhow\s+many\s+days\b(?=[^?]*\blate\b)|\b(?:big|small|heav|light|larg)\w*est\b|\bnext\s+(?:test|quiz|exam|one|part|assignment)\b|\bearliest\b|\blatest\b"
            + @"|一样|相同|之?前(?!后)|之后|以后|后面|前面|除了|除开|不算|剩|其[他余它]|别的|另外|最忙|至少|一半|顺序|排(?:个)?序|从[高大多]到|哪(?:两|三|几)[个项]|要交|没写|没内容|最多|最迟|之间|中间|哪几(?:个)?周|计划里|大纲里|占?最[多少大小重轻]的|又(?:有|要|考)|(?:相差|差|隔)\s*(?:了)?\s*(?:几|多少)\s*(?:周|个?星期|个?礼拜)|哪[个次]?最[先早晚后]|最[先早晚]", Loose),
        PkRest = new(@"\brest\b|\bleft\b|\bremain|\bother\s+(?:part|half|one)\b|剩|其余|另(?:外)?一半", Loose),
        PkTop = new(@"\bthe\s+(?:top|biggest|first|highest)(?:\s+one)?\b|第一(?!次|周|个|项|章|节)|最[多大高重]的", Loose),
        // the days of the calendar, and no weeks of a plan
        PkOfDays = new(@"\bdays?\b(?!\s+late)|\btoday\b|\btomorrow\b|\btonight\b|\b(?:this|next|coming)\s+(?:week|month)\b|\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|\bo['’]?clock\b|\b\d{1,2}\s*(?:am|pm)\b|今天|明天|后天|今晚|这周|下周(?!一?[讲学上])|本周|下个?星期|(?:周|星期|礼拜)[一二三四五六日天末]|几天|哪天|几点|几号|\d{1,2}[号日点]"
            // "i want 20 min right after that to write up notes": minutes and hours are of a day, and no plan of a course has them (12-28)
            + @"|\b(?:\d+|an?|half\s+an|one|two|three)\s*(?:min(?:ute)?s?|hrs?|hours?)\b|分钟|小时|钟头", Loose),
        // words that speak of a course plan and not of the calendar
        PkOfPlan = new(@"\bsplit\s+up\b|\bbroken\s+down\b|\bbreak\s*-?down\b|\bgraded\b|\b100\s+marks\b|总评|\b(?:which|what)\s+weeks?\b|\b(?:worth|weigh\w*|grade|assessments?|syllabus|outline|course)\b|哪(?:几|一)?(?:个)?周|占|分值|比重|考核|教学(?:计划|大纲)|那门课|这门课", Loose),
        PkBusy = new(@"\bbusiest\b|\bbusy\b|最(?:忙|挤|满)", Loose),
        // 「考试和小测加起来占多少」: 加 orders nothing there
        PkAdds = new(@"加(?:起来|在?一起|上)|合起来", RegexOptions.CultureInvariant),
        PkLosing = new(@"\b(?:lose|losing|lost|flop\w*|bomb\w*)\b|丢(?:掉|了)?(?:多少|几)", Loose), PkLateDays = new(@"\blate\b|\bdays?\b|\bper\b|迟|晚|天|拖", Loose),
        PkLastTime = new(@"上(?:一)?次(?![^，,。？?]{0,6}(?:讲|学|上的|内容))|\blast\s+time\b", Loose),
        PkShareToo = new(@"占(?:了)?(?:多少|几|百分)|\bworth\b|\bcounts?\b[^?]{0,20}\b(?:and|,)", Loose),
        PkThat = new(@"\b(?:that|it|this)\b|那个|它|这个", Loose),
        PkMarks = new(@"(?:得|要|需要|该|至少)考(?:到|个)?(?:多少|几)(?!次|门|周)|总分[^，,。？?]{0,8}(?:\d{2,3}|[四五六七八九]十)|\b(?:got|get|scored?|have\s+(?:got|had))\s+(?:an?\s+)?\d{2,3}\b(?!\s*(?:days?|weeks?|hours?|minutes?))|(?:拿|得|考)(?:了|到|个)?\s*\d{2,3}(?!\s*(?:天|周|小时|分钟))|没戏|还能(?:有|拿|得|考)|能(?:拿|得|考)(?:到)?(?:多少|几|满)|(?:可以|能)?及格|\b(?:can|could|will|would)\s+i\s+(?:still\s+)?(?:get|pass|fail)\b|\bstill\s+(?:get|pass)\b|\bdo\s+i\s+need\b|\bi\s+(?:got|get|scored)\s+\d", Loose),
        // the sentence leans on what was said before
        PkLeans = new(@"\b(?:that|it|this|those|them|then|there|one|ones)\b|那(?!么)|它|这个|这些|剩|其[他余它]|别的|另外", Loose),
        PkMissing = new(@"\bis\s+not\s+in\s+your\s+calendar\b|日历[^。]{0,12}(?:没有|找不到)|没有写|没写|没有找到|没找到|没有说|没说|\b(?:does|do|did)\s+not\s+(?:say|mention|give|have)\b|\bdid\s+not\s+find\b|\bnothing\b[^.]{0,30}\b(?:about|on)\b|\bno\s+(?:week|share)\b", Loose),
        PkDaysOf = new(@"\b(?:\d{1,2}|one|two|three|four|five|six|seven)\b(?=\s+(?:days?|instead|or\b|late\b|versus|vs\b|than\b)|\s*\W*$)|(?<=\b(?:instead\s+of|than|or|versus|vs|and)\s+)\b(?:\d{1,2}|one|two|three|four|five|six|seven)\b(?!\s*(?:%|marks?|points?|percent|weeks?))|(?:\d{1,2}|[一二两三四五六七])\s*天|当天", Loose);

    /// <summary>The words as they were typed, when what is carried out is the reading of them.</summary>
    private string? PkTyped(string message) => _meant is { Typed: { Length: > 1 } its, Read: { Kind: MeaningReader.Ask, Say.Count: 1 } } && its.Trim() != message.Trim() && its.Length <= 160 ? its.Trim() : null;

    /// <summary>Two parts side by side, a place in the order of the weights, two numbers of days late: no plain form of the program looks at both.</summary>
    private static bool PkCompares(string s) => PkRank.IsMatch(s) || PkDiffers.IsMatch(s) || PlanFacts.SpeaksOfLate(s) && PkDaysOf.Matches(s).Select(m => m.Value).Distinct().Count() > 1;

    /// <summary>The sentence, as it was typed or as it was read, has a word the plain forms drop.</summary>
    // 「备注里写一下 闭卷」, "write on it: closed book"
    private static readonly Regex PkNotesIt = new(@"^[^，,。：:?？]{1,30}的备注(?:里|上)?(?:写|记|加|放)|^\W*add\s+a\s+note\s+to\b|^[^，,。：:?？]{1,16}(?:那条|那个|那场|那张)(?:卡片?)?(?:里|上)?(?:写上|记上|备注上?|注明|标上)|^\W*(?:(?:那|再|然后|对了|哦)[，,\s]*)*(?:(?:在|给)?(?:它的|这个的?|那个的?)?备注(?:里|上|栏)?(?:再)?(?:写|记|加|放|标)|(?:帮我)?(?:记|写|标)(?:一)?(?:下|上|个)(?:备注)?[：:\s])|^\W*(?:(?:oh|and|also|then|ok(?:ay)?|pls|please)[,\s]+)*(?:(?:can|could)\s+(?:yo)?u\s+)?(?:please\s+)?(?:write|note|jot|put|add|stick)\s+(?:(?:a\s+|in\s+the\s+|on\s+the\s+)?notes?\b|(?:on|in|to|under|for|with)\s+(?:it|that|there|the\s+(?:card|notes?))\b|(?:it\s+|that\s+)?down\b)", Loose);

    // 「实验报告写了一半了」: how far they are, and nothing asked of the plan (12-28)
    private static readonly Regex PkHowFar = new(@"^[^，,。？?]{2,20}?(?:写|做|弄|搞|看|背|复习|准备|完成)(?:了|好|完)?(?:一半|一大半|大半|一多半|一点|差不多|七七八八|\d+%)(?:了|啦|咯)[。！!]?$|^\W*(?:i['’]?m|i\s+am|i['’]?ve|i\s+have|i)?\s*(?:just\s+|already\s+)?(?:finished|done|did|written|wrote|got\s+through)\s+(?:about\s+)?half\s+(?:of\s+)?(?:the|my)\b[^?]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private bool PkTurned(string message) => !PkHowFar.IsMatch(message.Trim()) && !PkNotesIt.IsMatch(message) && !PkNotesIt.IsMatch(PkTyped(message) ?? message) && WorkNow.TextFor(PkTyped(message) ?? message) is null && MailDraft.Read(PkTyped(message) ?? message) is null && !PkAsksSaid.IsMatch(message) && (PkTyped(message) is { } typed ? message + "\n" + typed : message) is var both && (PkBeside.IsMatch(both) || PkTurns.IsMatch(both) || PlanFacts.AsksManner(both) || PkHowOf(PkTyped(message) ?? message, _turnNo) is not null || PlanFacts.OfRange.IsMatch(both) || PlanFacts.EndWeek.IsMatch(both) || PlanFacts.OfSpan.IsMatch(both) || PlanFacts.SpeaksOfLate(both) && PkDaysOf.IsMatch(both));

    /// <summary>「计划里有没有写教材？」, "does the plan say anything about a textbook": the plain form knows it, and says so when nothing is written.</summary>
    private static readonly Regex PkAsksSaid = new(@"^\W*(?:计划|教学计划|大纲)(?:里|上|中)?(?:有没有|有)(?:写|提|说)(?:到|过)?[^，,。？?]{1,16}(?:吗|没有?)?\W*$|^\W*does\s+the\s+(?:course\s+)?(?:plan|outline|syllabus)(?:\s+of\s+\S+)?\s+(?:say|mention|have)\s+(?:anything\s+(?:about|on)\s+)?[^?]{2,40}\?*\s*$", Loose);

    /// <summary>A question on a course plan whose own words leave one sentence that answers it ("do the two quizzes count more than the assignment", 「它前面那次课讲啥」): it is answered as one, before a reading parts it or hears another part in it.</summary>
    private async Task<bool> PkWholeAsync(string typed, CancellationToken ct) =>
        typed.Length is >= 6 and <= 160 && !typed.Contains('\n') && WorkNow.TextFor(typed) is null && !WorkNow.WantsText(typed) && !TextColon.IsMatch(typed) && MailDraft.Read(typed) is null && !PkNotesIt.IsMatch(typed) && (PkCompares(typed) || PlanFacts.AsksManner(typed) || PkHowOf(typed, _turnNo + 1) is not null || PlanFacts.OfSpan.IsMatch(typed) || PlanFacts.OfRange.IsMatch(typed) || PlanFacts.EndWeek.IsMatch(typed) || PkBeside.IsMatch(typed) || PkTurns.IsMatch(typed)) && await PkFactsAsync(typed, null, _turnNo + 1, null, ct).ConfigureAwait(false) is { Clear: true };

    /// <summary>How a part is done was asked just before, and with what words: "is the midterm open book", and then "and the final" (12-28).</summary>
    private (int Turn, string Words)? _mannerAsked;

    // "and which week is the black death" asks something of its own
    private static readonly Regex PkAndThis = new(@"^\W*(?:(?:and|what\s+about|how\s+about|same\s+for)\s+)+(?!.*\b(?:which|what|when|where|who|why|how|is|are|was|were|do|does|did|can|could|will|would|week|weeks|worth|percent|marks?|due|late)\b)(?:the\s+|for\s+)*[a-z][a-z \d-]{2,30}?(?:\s+(?:too|then))?\W*$|^(?:那|那么)?(?![^呢]*(?:几|什么|啥|哪|多少|怎么|周|占|分|交|迟|晚))[^，,。？?]{2,8}呢\W*$", Loose);

    private string? PkHowOf(string own, int turn) => PlanFacts.AsksManner(own) ? own : _mannerAsked is var (at, words) && turn > at && turn - at <= 1 && PkAndThis.IsMatch(own) ? words : null;

    /// <summary>The sentence names a thing of the calendar that is no part of the plan: "is the group meeting before the midterm".</summary>
    private async Task<bool> PkOfCalendarAsync(string said, IReadOnlyList<string> called, CancellationToken ct)
    {
        var there = await NamesThereAsync(ct).ConfigureAwait(false);
        return SaidWhole(said, there).Any(n => !called.Any(c => n.Contains(c, StringComparison.OrdinalIgnoreCase) || c.Contains(n, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The turn in which a sentence was picked from what the plan says: nothing is read a second time.</summary>
    private int _pkAt = -9;

    /// <summary>
    /// The sentence that answers a question on a course plan, picked out of those the program worked out. Null when no one plan is meant, no model can be asked, or none of the sentences answers it.
    /// </summary>
    private sealed record PkFound(IReadOnlyList<string> Facts, bool Clear, KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages, List<string> Called, List<int> Named, bool SaysIt, bool Chinese);

    /// <summary>What the plan says to a question. <paramref name="typed"/>: the student's own words, when <paramref name="message"/> is the reading of them. Null when no one plan is meant or the plan says nothing of it.</summary>
    private async Task<PkFound?> PkFactsAsync(string message, string? typed, int turn, string? why, CancellationToken ct)
    {
        var own = typed ?? message;
        PkFound? Not(string because) { if (why is not null) Log?.Invoke($"course plan: {why}, not looked for: {because}"); return null; }
        // a sentence that was read as a question is one, whatever its words: 「除了期末别的加起来多少分」, 「那要是拖到第四天呢」
        if (PkOwnDays.IsMatch(own) || !MeantIs(MeaningReader.Ask) && PkAdds.Replace(PlanFacts.WithoutManner(own), " ") is var bare9 && (ChangeAsked.IsMatch(bare9) || RkPutsDown.IsMatch(bare9))) return Not("the student's own days, or an order");
        if ((PkOfDays.IsMatch(own) || PkOfDays.IsMatch(message)) && !PlanFacts.SpeaksOfLate(own)) return Not("days of the calendar");
        // 「读书心得我肯定没戏了，最多还能有多少分」: marks that can still be got are counted elsewhere (MarksSum.cs)
        if (PkMarks.IsMatch(own + "\n" + _rawSaid)) return Not("marks of the student's own");
        if (PkLastTime.IsMatch(own)) return Not("the last time stands in the calendar");
        if ((PsHalfZh.IsMatch(own) || PsHalfEn.IsMatch(own)) && !ElHalfDay.IsMatch(own)) return Not("half of a part is worked out (PlanSums.cs)");
        if (ElHoldOut.IsMatch(own) && !AsksByForm(own)) return Not("a word to the computer");
        if (ElDeed.IsMatch(own) && !AsksByForm(own) && !own.EndsWith('?') && !own.EndsWith('？')) return Not("something to do");
        if (PlanFacts.SpeaksOfLate(own) && PkShareToo.IsMatch(own)) return Not("two things are asked");
        if (PkLosing.IsMatch(own) && !PkLateDays.IsMatch(own) && !PkRest.IsMatch(own)) return Not("marks that would be lost");
        if (await CaPlanAsync(message, ct).ConfigureAwait(false) is not var (document, pages)) return null;
        var zh = own.Any(SearchTerms.IsCjk);
        if (PromptLanguage.A("zh", "en", "ms") == "ms") return null;   // the sentences are written in the two languages of the reader
        var read = await Task.Run(() => PkRead(pages), ct).ConfigureAwait(false);
        if (read.Parts.Count == 0 && read.Weeks.Count == 0) return null;
        var called = read.Parts.Select(p => p.Name).ToList();
        var said = CodeInName.Replace(message, " ");
        var earlier = _talkSoFar.LastOrDefault(t => t.Turn < turn && turn - t.Turn <= 2) is { Said: { Length: > 0 } last } ? ElLeftFor.Match(last) is { Success: true } of7 ? of7.Groups["x"].Value : last : string.Empty;   // "… whats left for the final" speaks of the final
        var before = earlier.Length > 0 ? PkNamed(CodeInName.Replace(earlier, " "), called) : [];
        // what the student named counts; the reading may add what was spoken of before, and nothing else ("which half is not exam or labs" was read as "presentation and exam")
        var (its, heard) = (PkNamed(CodeInName.Replace(own, " "), called), PkNamed(said, called));
        if (PlanFacts.AsksManner(own) && PkNamed(CodeInName.Replace(PlanFacts.WithoutManner(own), " "), called) is { Count: > 0 } named9) its = named9;
        // 「小测二跟作业哪个占比高」, and the plan has one row for all the quizzes: that row is compared (12-28)
        if (PkCompares(own)) foreach (Match m in PkNumbered.Matches(own))
            if (m.Groups.Values.Skip(1).First(g => g.Success).Value is var kind9 && called.Select((n, i) => (n, i)).Where(x => x.n.Contains(kind9, StringComparison.OrdinalIgnoreCase)).ToList() is [var row] && !Regex.IsMatch(row.n, @"\d|[一二三四五]", Loose) && !its.Contains(row.i)) its = [.. its.Append(row.i).OrderBy(i => i)];
        if ((PkCompares(own) || PkAdds.IsMatch(own) || PkBeside.IsMatch(own)) && its.Count < 2 && heard.Count > 1) its = heard;
        var named = its.Count == 0 ? before.Count > 0 && PkRest.IsMatch(own) ? before : heard : its.Union(heard.Where(h => before.Contains(h) && PkLeans.IsMatch(own))).OrderBy(i => i).ToList();
        static List<int> WeeksIn(string s) => Regex.Matches(PkWeekWord.Replace(s, m => "week " + (Array.IndexOf(PkNumbers, m.Groups[1].Value.ToLowerInvariant()) + 1)), @"\bweeks?\s*(\d{1,2})|第\s*(\d{1,2}|[一二三四五六七八九十]{1,3})\s*周", Loose).Select(m => m.Groups[1].Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : int.TryParse(m.Groups[2].Value, out var n) ? n : SpokenTimes.NumberIn(m.Groups[2].Value) ?? 0).Where(n => n is > 0 and <= 30).Distinct().ToList();
        var weeks = WeeksIn(own) is { Count: > 0 } ofOwn ? ofOwn : WeeksIn(message);
        List<(int Week, string Topic)> TopicsIn(string s) => read.Weeks.Select(w => (w.Week, Topic: PkTopic(s, w.Text, called))).Where(x => x.Topic is not null).Select(x => (x.Week, x.Topic!)).DistinctBy(x => x.Item2).Take(3).ToList();
        // a topic of the plan that is named stands for its week: 「二次型前一次讲的是啥」
        var topics = TopicsIn(own) is { Count: > 0 } typedOnes ? typedOnes : TopicsIn(said);
        // "when exactly is assignment 1 due", and the plan has one assignment: it is that one (12-28)
        if (its.Count == 0 && Regex.Match(own, @"\b(?<k>assignment|project|lab|report|essay)\s*(?:1|one)\b|(?<k>作业|实验|报告)\s?(?:一|1)(?![\d次])|第一次(?<k>作业|实验|报告)", Loose) is { Success: true } first9 && Enumerable.Range(0, called.Count).Where(i => called[i].Contains(first9.Groups["k"].Value, StringComparison.OrdinalIgnoreCase)).ToList() is [var single9] && !Regex.IsMatch(called[single9], @"\d|[一二三四五]", Loose)) named = its = [single9];
        // "whats due before that", 「它前面那次课讲啥」: what the sentence before was about
        if (named.Count == 0 && topics.Count == 0 && weeks.Count == 0 && PkLeans.IsMatch(own)) (topics, weeks) = TopicsIn(earlier) is { Count: > 0 } was ? (was, weeks) : (topics, WeeksIn(earlier));
        // 「小组做还是一个人做」, right behind an answer that named the parts of the plan (12-28)
        var ofPlan = PlanFacts.OfAbsence.IsMatch(own) || PlanFacts.EndWeek.IsMatch(own) || PkHowOf(own, turn) is not null && _talkSoFar.LastOrDefault(t => t.Turn < turn && turn - t.Turn <= 1) is { Answer: { Length: > 0 } just9 } && PkNamed(just9, called).Count > 0 || named.Count > 0 || topics.Count > 0 || weeks.Count > 0 || CodeOf(message).Length > 0 || PlanJustTalkedOf() || PlanTable.KindIn(own) is not null || PkOfPlan.IsMatch(own) || PlanFacts.SpeaksOfLate(own) && PkDaysOf.IsMatch(own)
            || PlanTitles(document.Name, pages[0].Text ?? pages[0].Snippet).Any(t => t.Length > 1 && own.Contains(t, StringComparison.OrdinalIgnoreCase));
        // the busiest week of the calendar is another question than that of a course
        if (!ofPlan || PkBusy.IsMatch(own) && CodeOf(own).Length == 0 && !PlanJustTalkedOf() && !Regex.IsMatch(own, @"\bcourse\b|\bclass\b|课", Loose)) return Not("nothing of a plan in it");
        if (await PkOfCalendarAsync(own, called, ct).ConfigureAwait(false)) return Not("a thing of the calendar is named");
        // 「跟第一差多少」 after the second one was told: that one against the biggest
        if (PkDiffers.IsMatch(own) && PkTop.IsMatch(own) && named.Count <= 1 && read.Parts.Count > 1)
        {
            var top = Enumerable.Range(0, called.Count).MaxBy(i => read.Parts[i].Share);
            var other = its is [var said9] ? said9 : _talkSoFar.LastOrDefault(t => t.Turn < turn && turn - t.Turn <= 2) is { Answer: { Length: > 0 } told9 } && PkNamed(CodeInName.Replace(told9, " "), called).Where(i => i != top).ToList() is [var one9] ? one9 : -1;
            if (other >= 0 && other != top) named = [.. new[] { top, other }.OrderBy(i => i)];
        }

        // 「计划里有说期中考多长时间吗」: answered with the weeks it is about
        if (NwReader && its is [var long9] && TcHowLongTest.IsMatch(own) && !PlanFacts.SpeaksOfLate(own) && Regex.IsMatch(called[long9], @"exam|test|quiz|考试|小测|测验", Loose) && !TcDuration.IsMatch(read.Text ?? string.Empty))
            return new PkFound([zh ? $"计划里没有写{called[long9]}考多长时间，问老师最稳。" : $"The plan does not say how long the {called[long9]} is. It is safest to ask your lecturer."], true, document, pages, called, [long9], true, zh);
        if (NwReader && PlanFacts.SpeaksOfLate(own) && ElHalfDayLate(read, own, zh) is { } halfDay9) return new PkFound([halfDay9], true, document, pages, called, its, true, zh);   // EverydayLast.cs
        // 「跟期末比哪个多」, behind a sum of three; "is quiz 1, quiz 2 and the midterm together more than the final": the sum against the one
        if (NwReader && (ElSumAgainst.Match(own) is { Success: true } sum9 && PkNamed(sum9.Groups["b"].Value, called) is [var one7] ? ElSumOver(read, PkNamed(sum9.Groups["a"].Value, called), one7, zh)
            : (zh ? ElAgainstZh : ElAgainstEn).Match(own.Trim()) is { Success: true } against9 && before.Count > 1 && PkNamed(against9.Groups["b"].Value, called) is [var one8] ? ElSumOver(read, before, one8, zh) : null) is { } over9)
            return new PkFound([over9], true, document, pages, called, its, true, zh);
        // what a test is about is no question of marks: the older answers know the weeks that stand beside it, and where they find nothing the plan is told from here (12-28)
        var test = named is [var t9] ? t9 : named.Count == 0 && before is [var b9] ? b9 : -1;
        if (its.Count == 1 && test >= 0 && PlanFacts.OfNeeds.IsMatch(own) && PlanFacts.HasRange(read, test)) return new PkFound([PlanFacts.Range(read, own, test, topics, zh)], true, document, pages, called, [test], true, zh);
        // one half of 「期中是第几周 有没有考心肺」 asks for the week alone
        if (!PlanFacts.SpeaksOfLate(own) && (PlanFacts.OfRange.IsMatch(own) || PlanFacts.OfSpan.IsMatch(own)) && !(typed is not null && PlanFacts.WhichWeek.IsMatch(message) && !PlanFacts.OfRange.IsMatch(message)))
        {
            // the plan gives no weeks for it, and the week of the topic is known: both are told
            if (test < 0 || !(why is "a model would have answered" || PlanFacts.OfSpan.IsMatch(own) && weeks.Count == 0 || topics.Count == 1 && !PlanFacts.HasRange(read, test))) return Not("what a test is about");
            return new PkFound([PlanFacts.Range(read, own, test, topics, zh)], true, document, pages, called, [test], true, zh);
        }

        if (PkHowOf(own, turn) is { } how9)
        {
            var works = Enumerable.Range(0, called.Count).Where(i => !PkExam.IsMatch(called[i]) && !PkQuiz.IsMatch(called[i])).ToList();
            return new PkFound([PlanFacts.Manner(read, how9, test >= 0 ? test : works is [var w9] && !PlanFacts.OfAbsence.IsMatch(how9) ? w9 : null, zh)], true, document, pages, called, test >= 0 ? [test] : [], true, zh);
        }

        // "is that more than presentation and summary together", "field notes plus quiz is more than that?": what was spoken of just before is one side
        var apart = -1;
        if (PkCompares(own) && its.Count > 0 && PkThat.IsMatch(own) && before is [var was8] && !its.Contains(was8)) (apart, named) = (was8, [.. its.Append(was8).OrderBy(i => i)]);
        // "so quiz 2 is after that": the one that is named beside the one spoken of just before
        if (apart < 0 && its is [var one6] && before is [var was6] && one6 != was6 && PlanFacts.AfterThat.IsMatch(own.Trim())) named = [.. new[] { one6, was6 }.OrderBy(i => i)];
        var question = typed is null ? message : message + "\n" + typed;
        var (facts, sure) = PlanFacts.Of(read, question, own, named, before, weeks, zh, topics, apart);
        if (facts.Count == 0) return Not("the plan says nothing of it");
        // 「第5周讲什么？」: a sentence on the other quiz answers nothing of that week
        if (NwReader && !sure && facts.Count > 1 && weeks is [var ofWeek] && !PkCompares(own) && facts.Where(f => WeeksIn(f).Contains(ofWeek)).ToList() is { Count: > 0 } inWeek && inWeek.Count < facts.Count) facts = inWeek;
        // the reading is told in brackets only where the sentence does not say itself what it is about: a wrong one led the model away from the right sentence
        return new PkFound(facts, sure, document, pages, called, named, its.Count > 0 || topics.Count > 0 && PkTopicSaid(own, topics) || weeks.Count > 0, zh);
    }

    private async Task<ChatReply?> PlanPickedAsync(string message, string why, CancellationToken ct)
    {
        var typed = PkTyped(message);
        if (message.Length is < 3 or > 160 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || MeantIs(MeaningReader.Text)) return null;
        if (await PkFactsAsync(message, typed, _turnNo, why, ct).ConfigureAwait(false) is not { } its || !its.Clear && !CanAskSmall) return null;
        // 「ABC221 的计划里有没有写上课时间？」: what stands nowhere in the plan is told so, and no other sentence is picked for it
        if (NwReader && !its.Clear && TcSaysOf.Match((typed ?? message).Trim()) is { Success: true } of9 && of9.Groups["x"].Value.Trim() is { Length: > 1 } about9 && !its.Facts.Any(f => PkHolds(f, about9)) && !its.Pages.Any(p => PkHolds(p.Text ?? p.Snippet, about9))) { NoteMeant("not picked, the plan has no such word: " + about9); return null; }
        // 「这门课缺勤会扣分吗」, read as 「计划里有没有写缺勤扣分？」: not one word of it stands in the plan (12-28)
        if (NwReader && !its.Clear && TcSaysOf.Match(message.Trim().TrimEnd('?', '？') + '?') is { Success: true } of8 && of8.Groups["x"].Value.Trim() is { Length: > 1 } about8 && ElWordsOf(about8) is { Count: > 0 } itsWords && !itsWords.Any(w => its.Facts.Any(f => PkHolds(f, w)) || its.Pages.Any(p => PkHolds(p.Text ?? p.Snippet, w)))) { NoteMeant("not picked, the plan has no word of it: " + about8); return null; }
        // 「实验一什么时候交」, of a plan that speaks of no 实验: told so, for no other line is an answer to it (12-29)
        if (NwReader && !its.Clear && why is "a model would have answered" && ElWhenIs.Match((typed ?? message).Trim()) is { Success: true } of6 && of6.Groups["x"].Value.Trim() is { Length: > 1 } about6 && ElWordsOf(about6) is { Count: > 0 } words6 && !words6.Any(w => its.Facts.Any(f => PkHolds(f, w)) || its.Pages.Any(p => PkHolds(p.Text ?? p.Snippet, w)))) { NoteMeant("not picked, the plan has no word of it: " + about6); return Program(message, FrameReply(FrameMessages.T330None(about6, [its.Document.Name])), "plain-plan"); }
        var (facts, zh) = (its.Facts, its.Chinese);
        var at = its.Clear ? 1 : PlanFacts.Picked(await SmallAsync("plan pick", zh ? PlanFacts.AskZh : PlanFacts.AskEn, PlanFacts.User(facts, typed is null ? message : its.SaysIt ? typed : typed + (zh ? $"（意思是：{message}）" : $" (meaning: {message})"), zh), PlanFacts.Form(facts.Count), ct, TimeSpan.FromSeconds(15), counts: false).ConfigureAwait(false), facts.Count);
        Log?.Invoke($"course plan: {why}, {facts.Count} sentences worked out, {(at == 0 ? "none of them answers" : (its.Clear ? "the one that fits: " : "picked: ") + facts[at - 1])}");
        if (at == 0) return null;
        _pkAt = _turnNo;
        if (PkHowOf(typed ?? message, _turnNo) is { } how8) _mannerAsked = (_turnNo, how8);
        // what was spoken of is kept as after the older answers: "and in DEF204?", 「四天呢」, "so which week is it due" go on from it
        var own8 = typed ?? message;
        if (PlanFacts.SpeaksOfLate(own8)) _planTalk = (_turnNo, new PlanTable.Asked(PlanTable.Want.Late, its.Named is [var lateOne] ? its.Called[lateOne] : string.Empty), new[] { its.Document.Id }.ToHashSet());
        else if (PlanTable.Read(own8) is { } read8 && read8.What is not (PlanTable.Want.All or PlanTable.Want.Together)) _planTalk = (_turnNo, read8 with { Thing = its.Named is [var one8] ? its.Called[one8] : read8.Thing }, new[] { its.Document.Id }.ToHashSet());
        else CaTalked(its.Document, its.Named is [var one] ? its.Called[one] : null);
        Keep(Regex.Replace(own8, @"\b([1-7])(?=\s+days?\b)", m => m.Value switch { "1" => "one", "2" => "two", "3" => "three", "4" => "four", "5" => "five", "6" => "six", _ => "seven" }, Loose), [its.Document.Id]);
        var hits = its.Pages.Take(2).ToList();
        return Program(message, ChatReply.Of(facts[at - 1].Trim()), "plain-plan") with { Sources = SourcesOf(hits), Retrieval = PlanTrace(hits.Count) };
    }

    private static bool PkTopicSaid(string own, IReadOnlyList<(int Week, string Topic)> topics) => topics.All(t => PkHolds(own, t.Topic.TrimEnd('s')));

    /// <summary>「SQL连接」 is 「SQL 连接」.</summary>
    private static bool PkHolds(string said, string topic) => said.Contains(topic, StringComparison.OrdinalIgnoreCase) || topic.Any(SearchTerms.IsCjk) && PkTight(said).Contains(PkTight(topic), StringComparison.OrdinalIgnoreCase);

    private static string PkTight(string s) => Regex.Replace(s, @"(?<=[\u4e00-\u9fff])\s+|\s+(?=[\u4e00-\u9fff])", string.Empty);

    /// <summary>The topic of a row of the plan that the sentence names ("SQL joins", 「二次型」).</summary>
    private static string? PkTopic(string said, string row, IReadOnlyList<string> called) =>
        // 「爵士和声」 is one thing: only what is not said whole is parted at its 和 (12-28)
        Regex.Split(PlanFacts.Bare(row), @"[;；,，、/&]", Loose).Concat(Regex.Split(PlanFacts.Bare(row), @"[;；,，、/&]|\band\b|和|与", Loose)).Select(p => Regex.Replace(p.Trim(), @"\s*[(（][^)）]*[)）]\s*|^the\s+", string.Empty, Loose)).FirstOrDefault(p => (p.Length >= (p.Any(SearchTerms.IsCjk) ? 2 : 4) || p.Length == 1 && SearchTerms.IsCjk(p[0]) && Regex.IsMatch(said, $"(?:^|[，,、。？?\\s])(?:那|那么)?{p}(?=考不考|会考|要考|也考|考吗|会不会|是第几周|在第几周|什么时候讲|哪周讲|呢)")) && !called.Any(c => c.Equals(p, StringComparison.OrdinalIgnoreCase)) && !Regex.IsMatch(p, @"^(?:mid-?\s?term|final|exam|test|quiz|revision|review|holiday|break)s?(?:\s+(?:test|exam))?$|^(?:期中|期末)?(?:考试|小测|测验|复习)$|\bdue$|截止$", Loose) && PkHolds(said, p.TrimEnd('s')));

    private static PlanFacts.Plan PkRead(IReadOnlyList<KnowledgeHit> pages)
    {
        var text = string.Join("\n", pages.Select(p => (p.Text ?? p.Snippet).Replace("\r", string.Empty)));
        var teacher = PlanFact.Said(PlanClause.Want.Teacher, pages) is { } fact ? fact.Value.Trim() : null;
        return new PlanFacts.Plan([.. PlanTable.SharesIn(pages).Parts.Select(p => (p.Name, p.Share))], PlanTable.SharesIn(pages).Whole, [.. WeekAsked.RowsOf(pages).Select(r => (r.Week, r.Until, r.Text.Trim()))],
            StudyTurn.LateRuleIn(text, string.Empty) ?? PlanTable.SharesIn(pages).Parts.Select(p => StudyTurn.LateRuleIn(text, p.Name)).FirstOrDefault(r => r is not null) ?? StudyTurn.LateRuleIn(text, "作业") ?? StudyTurn.LateRuleIn(text, "assignment"), PlanTable.LateRules(pages).Select(r => r.Text.Trim()).FirstOrDefault(), teacher, text);
    }

    /// <summary>The parts a phrase speaks of: "quiz 1" is one, "the quizzes" and 「考试」 are all of that kind.</summary>
    private static List<int> PkNamed(string phrase, List<string> called)
    {
        phrase = Regex.Replace(phrase, @"\b\d{1,2}(?=\s*(?:days?|weeks?|hours?|marks?|points?|percent)\b)", " ", Loose);   // "hand in the assignment 2 days late" names no Assignment 2 (12-28)
        var its = PsWhich(phrase, called);
        // 「读书报告比期末论文重要吗」: a part called by its full name is that part, and 报告 in it is not every report (12-27)
        var loose = called.Where(n => n.Length > 2).OrderByDescending(n => n.Length).Aggregate(phrase, (s, n) => s.Replace(n, " ", StringComparison.OrdinalIgnoreCase));
        foreach (Match m in PkAllOf.Matches(loose))
            its.AddRange(called.Select((n, i) => (n, i)).Where(x => m.Value.Contains("小测", StringComparison.Ordinal) || m.Value.StartsWith("quiz", StringComparison.OrdinalIgnoreCase) ? PkQuiz.IsMatch(x.n) : PkExam.IsMatch(x.n) && !PkQuiz.IsMatch(x.n)).Select(x => x.i));
        // 「两次作业」, "both assignments": all of a kind when no number says which
        foreach (var kind in new[] { "作业", "实验", "报告", "assignment", "lab", "report", "essay", "project" })
            if (called.Select((n, i) => (n, i)).Where(x => x.n.Contains(kind, StringComparison.OrdinalIgnoreCase)).Select(x => x.i).ToList() is { Count: > 1 } alike
                && Regex.IsMatch(loose, $@"(?<!第[一二三四五\d]次?){kind}s?(?!\s*[一二三四五\d])", Loose) && !Regex.IsMatch(loose, $@"第[一二三四五\d]次?{kind}|{kind}\s*[一二三四五\d]", Loose)) its.AddRange(alike);
        // 「访谈最少要找几个人」: the 访谈作业, when no other part begins so (12-28)
        if (its.Count == 0 && phrase.Any(SearchTerms.IsCjk))
        {
            static string Stem(string n) => Regex.Replace(n, "(?:作业|报告|考试|小测|测验|展示|论文|项目|实验|练习|设计|任务)$", string.Empty);
            its.AddRange(called.Select((n, i) => (Of: Stem(n), i)).Where(x => x.Of.Length >= 2 && x.Of.All(SearchTerms.IsCjk) && x.Of is not ("小组" or "个人" or "期末" or "期中" or "课堂" or "平时" or "课程") && phrase.Contains(x.Of, StringComparison.Ordinal) && called.Count(n => n.Contains(x.Of, StringComparison.Ordinal)) == 1).Select(x => x.i));
        }

        // 「汇报跟报告哪个比较重」: the 小组汇报, when it is the only part that ends so (12-28)
        for (var i = 0; i < called.Count; i++)
            if (!its.Contains(i) && called[i].Length >= 4 && called[i].All(SearchTerms.IsCjk) && called[i][^2..] is var tail && called.Count(n => n.Contains(tail, StringComparison.Ordinal)) == 1 && phrase.Contains(tail, StringComparison.Ordinal)) its.Add(i);

        for (var i = 0; i < called.Count; i++) if (OwnPart(phrase, called[i]) || called[i].Length is 2 && called[i].All(SearchTerms.IsCjk) && (called[i] is not ("考试" or "作业" or "实验" or "报告" or "小测" or "项目") && phrase.Contains(called[i], StringComparison.Ordinal)
                // 「大作业跟实验哪个占得多」: a part that is called by the bare word, and no longer name around it (12-28)
                || Regex.IsMatch(loose, $"(?<![大小期中末])(?<!第[一二三四五\\d]次?){called[i]}(?![一二三四五\\d室课])"))) its.Add(i);
        // "labs", "the review", "the essay": a word that only one part has
        if (!phrase.Any(SearchTerms.IsCjk))
        {
            static string One(string w) => w.Length > 4 && w.EndsWith("ies", StringComparison.Ordinal) ? w[..^3] + "y" : w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss", StringComparison.Ordinal) ? w[..^1] : w;
            static HashSet<string> Words(string s) => Regex.Matches(s.ToLowerInvariant(), "[a-z]{3,}").Select(m => One(m.Value)).Except(["the", "and", "for", "test", "exam", "part", "work", "final", "term", "mid", "project", "assignment", "class", "course", "week"]).ToHashSet(StringComparer.Ordinal);
            var (of, spoken) = (called.Select(Words).ToList(), Words(phrase));
            foreach (var w in spoken) if (of.Count(o => o.Contains(w)) == 1) its.Add(of.FindIndex(o => o.Contains(w)));
        }

        return its.Distinct().OrderBy(i => i).ToList();
    }

    private static readonly string[] PkNumbers = ["one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen"];
    private static readonly Regex PkWeekWord = new(@"\bweeks?\s+(one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen)\b", Loose),
        // 「小测二」 where the plan has one row for all of them
        PkNumbered = new(@"(小测|测验|作业|实验|报告)\s?[一二三四五\d]|第[一二三四五\d]次(小测|测验|作业|实验|报告)|\b(quiz|assignment|lab|report)\s*\d", Loose);

    private static readonly Regex
        PkAllOf = new(@"\bquizzes\b|(?<!final\s|mid-?term\s|midterm\s)\bexams\b|\btests\b|(?<![末中])考试(?![一二三\d])|小测(?![一二三\d验]|\s?\d)|(?:两|几|所有|全部)次?小测", Loose),
        PkQuiz = new(@"quiz|小测|测验", Loose),
        PkExam = new(@"exam|final(?!.*(?:report|project|paper|essay))|mid-?\s?term|\btest|考试|期中|期末(?!.*(?:论文|报告|作业|项目|展示))|闭卷|开卷", Loose);
}
