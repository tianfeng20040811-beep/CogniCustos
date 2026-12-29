using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27: what the rules did alone. On talks no rule was made for, the rules were nearly always right when they changed a thing that is there, and often wrong when they put something new down
// ("my shift friday got cut they only need me til two" became a new entry of that name) or told a whole day for a question about one thing. So in these two cases the trained reader reads the sentence as well,
// and its reading counts when it is of another kind.
public sealed partial class CogniCustosRuntime
{
    private const string NewAlone = "something new by the rules alone", ListAlone = "a question answered by the rules alone", ToldAlone = "nothing done, by the rules alone", ToldUnasked = "something told by the rules alone, and nothing was asked";

    /// <summary>Whether a reader is asked as well where the rules have done something new, or told a list, alone; null: only the trained one, which takes a moment.</summary>
    public bool? ReadsBeside { get; set; }

    // a question of the program was open when this turn began: its answer belongs to the rules
    private bool _askedBefore;

    private string? ByRulesAlone(string said, ChatReply reply, bool newCards, string held, bool english)
    {
        if (_secondLook || _readHere || _meantHere || _askedBefore || !reply.ByProgram || !(ReadsBeside ?? TrainedReader) || _atOnce.Count > 0 || said.Length > 160 || LooksTwiceNot(said)) return null;
        if (newCards || CurrentFrame is { Waiting: not "none", StagedIds.Count: 0 } open && open.LastUsed >= FrameClock().AddSeconds(-1)) return NewAlone;
        // "grandma sleep early now, call her 7" got "I can't make phone calls", 「吉他排练明天提前半小时开始」 the setting of the reminders, 「漫展那边通知早上提前一个钟头到」 "the entry itself is not changed"
        if (AdNothingDone.IsMatch(reply.Answer) && !AdRemindWord.IsMatch(said) && (SaysDay(said) || HourSaid.IsMatch(said) || BareHourIn(said) is not null || ShiftSaid(said) is not null || MinutesSaid(said) is not null)) return ToldAlone;
        // 「裁缝说裙子周四就好了 还是那个时间去拿」 got the list of that Thursday, 「值日我跟师兄换了换到周四晚上了那个韩语班就冲了吧」 the line of the Korean class, 「英语那个听说改机房考了，在外语楼五楼」 "it is not certain yet" (12-27)
        if (!AsksByForm(said) && !AdRemindWord.IsMatch(said) && !said.Contains('?') && !said.Contains('？') && said.Length > 5 && CurrentFrame is not { Waiting: not "none" } && AdOnlyTold.IsMatch(reply.Answer)) return ToldUnasked;
        // "what's on tomorrow?" has no word of its own that the answer could have missed
        return AsksByForm(said) && CurrentFrame is not { Waiting: not "none" } && OwnWords(said, !english) is { Length: > 1 } own && WordsOf(own, !english).Any(w => w.Length > 1 && !held.Contains(w, StringComparison.OrdinalIgnoreCase)) ? ListAlone : null;
    }

    private static readonly System.Text.RegularExpressions.Regex AdNothingDone = new(@"日程本身没有改|The entry itself is not changed|Entri itu sendiri tidak diubah|我不能打电话|I can't make phone calls|提前多久提醒|How early a reminder comes", Loose),
        AdOnlyTold = new(@"^(?:日历里现在是：|是这一条：|还没确定的话，先不改|(?:\d{4}年)?\d{1,2}月\d{1,2}日 周.[^\n]{0,8}，(?:日历里|你)|The calendar has: |That is this one: |As it is not certain yet, nothing was changed|[A-Z][a-z]{2} \d{1,2} [A-Z][a-z]{2}(?: \d{4})?[^\n]{0,22}: (?:\d|you |nothing))", System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdRemindWord = new(@"提醒|叫我|叫醒|闹钟|\b(?:remind\w*|alarm|wake|notif\w*|alert)\b", Loose),
        AdInstead = new(@"\binstead\b|\brather\s+(?:do|have|make)\b|(?:改|换|挪|推|移)(?:到|成|在|去|一下)", Loose),
        AdAgreed = new(@"我(?:就)?(?:说|回|跟.{1,4}说)(?:了)?(?:行|好|可以|没问题|没事|ok|OK)|答应(?:了)?|\bi\s+(?:said|told\s+\w+)\s+(?:yes|yeah|ok(?:ay)?|sure|fine|that['’]?s\s+fine)\b|\bi\s+agreed\b", Loose);

    private static readonly System.Text.RegularExpressions.Regex AdFull = new(@"full\s*了|[满爆]了|约满|订满|排满|没有?(?:空)?位|\b(?:fully?\s+booked|booked\s+(?:out|up)|is\s+full|are\s+full|no\s+slots?|unavailable|not\s+available|sold\s+out)\b", Loose);

    private static readonly System.Text.RegularExpressions.Regex AdWake = new(@"\bwake\b|\balarm\b|叫醒|叫我|闹钟|起床", Loose);

    /// <summary>The days and hours of what a turn has put down or asks about: "2027-06-13 12:00-13:00", with nothing for what is not known yet.</summary>
    private string PutDownWhen(HashSet<string> waited) =>
        string.Join("|", Gate.Pending().Where(p => !waited.Contains(p.Id)).SelectMany(p => p.Changes).Select(c => $"{Field(c.Payload, "date") ?? Field(c.Payload, "due")} {Field(c.Payload, "start")}-{Field(c.Payload, "end")}").OrderBy(x => x, StringComparer.Ordinal))
        + (CurrentFrame is { Waiting: not "none", StagedIds.Count: 0 } asks ? $"? {asks.Date:yyyy-MM-dd} {asks.Start}" : string.Empty);

    /// <summary>The rules' own answer stays: the reader has read the same, or something that is no better.</summary>
    /// <summary>
    /// A change is written at once, and nobody looks at it a second time: also as the first sentence of a talk it goes to the trained reader. "move the group meeting to wednesday lunchtime" was
    /// written by the rules at the hour it had, and nothing said that "lunchtime" was left over (12-27). The same for a study plan of one thing.
    /// </summary>
    private bool AdForReader(string words) => NwReader && (FwCalls.IsMatch(words.Trim()) || EvRide.IsMatch(words) && NtHasHour(words, FrameClock().Date) && !AsksByForm(words)) || LeanChanges.IsMatch(words) || ChangeAsked.IsMatch(words) || MeantMoved.IsMatch(words) || AdChangesToo.IsMatch(words) || NtNeedsMore.IsMatch(words) || NtSooner.IsMatch(words) || TbNoon.IsMatch(words) && !HourSaid.IsMatch(words)
        || StudyPlanner.IsPlanRequest(words) && AdPlanOf.IsMatch(words);

    private static readonly System.Text.RegularExpressions.Regex
        AdChangesToo = new(@"\b(?:finish|end|start|begin)\w*\b[^,.;?]{0,40}\b(?:at|by|till|until|earlier|later)\b|\b(?:instead|rather\s+than|swap\w*|switch\w*|longer|shorter|earlier|later|put\s+(?:it|that|them)|bring\w*)\b|结束时间|开始时间|提前|提早|延|晚(?:点|一点|些|半)|早(?:点|一点|些|半)", Loose),
        AdPlanOf = new(@"\bplans?\b.{0,20}\bfor\s+(?!(?:me|us|the|this|next|my|a)\s*(?:week|month|exam|finals?|tasks?|deadlines?)?\W*$)\w|\b(?:study|revision)\b.{0,30}\bfor\b|给.{1,16}排|排.{0,6}计划|计划", Loose);

    private static readonly System.Text.RegularExpressions.Regex AdNoSuch = new(@"日历和任务里没有「|is not in your calendar or t", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex
        AdOnlyPlan = new(@"only\s+holds\s+(?:a\s+)?course\s+plans?|(?:资料|知识)库里(?:现在)?只有(?:一份)?(?:课程|教学)计划|hanya\s+ada\s+pelan\s+kursus", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdFreeDays = new(@"^which\s+days?\b.{0,60}\bfree\b|哪(?:几|些|一)?天(?:有空|没有?安排|空)", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdListsFree = new(@"没有安排的日子|日到\d{1,2}月\d{1,2}日[^，]{0,4}，日历里没有安排|Days with nothing on|\d\s+[A-Z][a-z]{2}\s+to\s+.{6,12}:\s+nothing|Hari tanpa", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdAlready = new(@"本来就是|is\s+already\s+at|memang\s+sudah", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdAsksFor = new(@"\b(?:can|could|would|will)\s+(?:you|u|we|i)\b.{0,40}\b(?:mak\w*|mov\w*|chang\w*|shift\w*|push\w*|put|bring|swap|have|do|set|get)\b|能不能|能否|可不可以|可以.{1,14}吗|帮我|麻烦", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdAsksHour = new(@"What\s+time\?|几点？|Pukul\s+berapa", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdNotFollowed = new(@"这句话我没看懂|I could not follow that|Saya tidak faham|这件事叫什么？|What should I call it\?|Apa nama", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdAsksName = new(@"这件事叫什么？|What should I call it\?", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdAmFree = new(@"^\W*am\s+i\s+free\b.*\b(?:at|from|after|before|between)\b|点.{0,24}(?:有空|有没有空)", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdHits = new(@"\b(?:clash|overlap|collide|conflict)\w*\b|冲突|撞", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdSaysFree = new(@"\bfree\b|\b(?:clash|overlap)\w*\b|有空|没空|撞|冲突|重叠|lapang|bertindih", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdOpensYes = new(@"^\W*(?:yes|no)\b|^(?:是的|不是|对|能|不能|够|不够)", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdShare = new(@"^how\s+much\s+is\s+(?<x>.+?)\s+worth|^(?<x>.+?)占多少", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AdWhichFirst = new(@"^(?<a>.{2,20}?)(?:和|跟|与)(?<b>.{2,20}?)哪个(?:先|在前|更早|早|近|先到|先交|先考)|^which\s+(?:is|comes)\s+(?:first|sooner|earlier),?\s+(?:the\s+)?(?<a>.{2,30}?)\s+or\s+(?:the\s+)?(?<b>.{2,30}?)\s*\?*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex GuidePageSaid = new("From\\s+the\\s+guide\\s+topic|The\\s+guide\\s+topic\\s+\"|使用说明《|Daripada\\s+topik\\s+panduan|topik\\s+panduan\\s+\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private async Task<bool> StaysWithRulesAsync(string why, MeantTurn? meant, string said, IReadOnlyList<string> newTitles, CancellationToken ct, string answered = "")
    {
        if (meant is null) return true;
        // 「妈妈那个是八点半还是八点 我忘了」, answered with "morning or afternoon?": it was asked (12-28)
        if (NwReader && meant.Read.Kind == MeaningReader.Ask && GwForgot.IsMatch(said)) return false;
        // "what week is the assignment due", read from the rows of the plan, and heard as "When is Lab report 3 due?" (12-28); 「功课占多少分」, heard as "how is the course marked?" (12-29)
        if (NwReader && _planRowsAt == _sentenceFrom && meant.Read is { Kind: MeaningReader.Ask, Say.Count: 1 } && !PkMissing.IsMatch(answered)) return true;
        // "I could not follow that", "What should I call it?": anything that was understood is better (12-27)
        if (AdNotFollowed.IsMatch(answered) && (meant.Read.Kind != MeaningReader.Chat || AdAsksName.IsMatch(answered))) return false;
        // "is 50 the max i can lose in the final or what": "Yes: the Final exam counts 50%, so it is 50 marks …" says more than the share alone (12-28)
        if (why is ListAlone or ToldUnasked && meant.Read is { Kind: MeaningReader.Ask, Say: [{ } share9] } && AdShare.Match(share9.Trim()) is { Success: true } of9 && AdOpensYes.IsMatch(answered) && answered.Contains('%') && answered.Contains(of9.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        if (NwReader && why is ListAlone or ToldUnasked or NewAlone && meant.Read is { Kind: MeaningReader.Ask, Say: [{ } more9] }
            && NwAsksMore(more9, said, (await PaAllAsync(ct).ConfigureAwait(false)).SelectMany(a => new[] { a.Name, a.At.Title }).ToList())) return false;
        if (why is ListAlone or ToldUnasked && meant.Read is { Kind: MeaningReader.Ask, Say: [{ } known9] })
        {
            var names9 = (await PaAllAsync(ct).ConfigureAwait(false)).SelectMany(a => new[] { a.Name, a.At.Title }).ToList();
            // which days are free, which of two is longer, whether they clash: told from the calendar itself, and not with a list of the days (AskDirect.cs)
            if (QdKnows(known9, said, names9)) return false;
            // "would that clash with anything", answered with the list of the day
            if ((AdAmFree.IsMatch(known9) || AdHits.IsMatch(known9)) && !AdSaysFree.IsMatch(answered)) return false;
        }

        // "picked up the parcel. what do i have next saturday", "my run is at the main gate this time, when does it start again": the rules answered the question, and the other half was lost (12-27)
        if (why == ListAlone && meant.Read is { Kind: MeaningReader.Order, Say.Count: > 1 } both9 && both9.Say.Any(AsksPlainly) && !both9.Say.All(AsksPlainly)) return false;
        // "on christmas day, thats sat, Wei and me go bowling at 13:30 ok?": told what the day holds, and it was to be put down
        if (why == ListAlone && meant.Read.Kind == MeaningReader.Order && NwOkTag.IsMatch(said)) return false;
        // the share of each of two was asked for, and the answer names only one of them
        // (「期中占的比小测多多少」 asks for the difference, and the rules have counted it)
        if (why == ListAlone && !System.Text.RegularExpressions.Regex.IsMatch(said, @"多多少|差多少|少多少|\bhow\s+much\s+more\b|\bdifference\b", Loose) && meant.Read is { Kind: MeaningReader.Ask, Say: [{ } share1, { } share2] } && AdShare.Match(share1) is { Success: true } of1 && AdShare.Match(share2) is { Success: true } of2
            && !(answered.Contains(of1.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && answered.Contains(of2.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase))) return false;
        // "is there a way to get flashcards from my notes", answered with "the library only holds a course plan": how it is done was asked, and the guide has a page on it (12-27)
        if (meant.Read is { Kind: MeaningReader.App, Lean.Length: > 5 } && AdOnlyPlan.IsMatch(answered)) return false;
        // 「最长能多久」, behind the page on the reminder cards, answered with the page on recordings: the page the reader names, when it is sure of it (12-28)
        if (NwReader && meant.Read is { Kind: MeaningReader.App, Lean: { Length: > 5 } page6 } && page6.StartsWith("page:", StringComparison.Ordinal) && _kindSure >= 0.97 && GuidePageSaid.IsMatch(answered)
            && Manual.Topic(page6[5..], AnswerLanguage.Of(answered) == "zh" ? "zh" : "en") is { } topic6 && !answered.Contains(topic6.Title, StringComparison.OrdinalIgnoreCase)) return false;
        // 「从今天到考试中间哪几天全空」, answered with today alone: which days are free was asked, and the answer lists none
        if (why == ListAlone && meant.Read is { Kind: MeaningReader.Ask, Say: [{ } free] } && AdFreeDays.IsMatch(free) && !AdListsFree.IsMatch(answered)) return false;
        // "could you make my dentist the first thing monday, 8.30" got "already at 10:00, nothing changed", 「还书能不能记成下周日」 "that Sunday is free" (12-27): asked for, and to be done
        if (why == ListAlone && meant.Read.Kind == MeaningReader.Order && (AdAlready.IsMatch(answered) || AdAsksFor.IsMatch(said)) && meant.Read.Say.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "move" or "place" or "rename")) return false;
        // "sign tenancy form, 7 jan": the rules ask for its hour, and it is something to be done by that day (12-27)
        if (why == NewAlone && meant.Read.Kind == MeaningReader.Order && AdAsksHour.IsMatch(answered) && meant.Read.Say.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "task")) return false;
        // 「那先忙哪个」 after the shares of two parts of a course: it leans on those two, and the answer of the rules says nothing of either
        if (why == ListAlone && meant.Read is { Kind: MeaningReader.Ask, Say: [{ } leans] } && AdWhichFirst.Match(leans.Trim()) is { Success: true } first && !answered.Contains(first.Groups["a"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && !answered.Contains(first.Groups["b"].Value.Trim(), StringComparison.OrdinalIgnoreCase)
            && _talkSoFar.TakeLast(2).Any(t => (t.Said + t.Answer).Contains(first.Groups["a"].Value.Trim(), StringComparison.OrdinalIgnoreCase))) return false;
        // an order takes its place, and nothing else does
        if (why == ToldUnasked) return meant.Read.Kind != MeaningReader.Order;
        // only a change of a thing that is there takes the place of "that is left to you"
        if (why == ToldAlone) return meant.Read.Kind != MeaningReader.Order || !meant.Read.Say.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "move" or "place");
        // 「问我周二行不行，我说可以的，还是四点」: what they agreed to is no question any more
        // "can we do the group meeting next week instead" was answered with the list of that week
        if (why == ListAlone && meant.Read.Kind == MeaningReader.Order && (AdAgreed.IsMatch(said) || AdInstead.IsMatch(said)) && meant.Read.Say.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "move")) return false;
        if (why == ListAlone)
        {
            // "「期中考完离小测二」 is not in the calendar": the rules took the whole question for a name (12-27)
            if (meant.Read.Kind == MeaningReader.Ask && AdNoSuch.IsMatch(answered)) return false;
            // only what is told from one thing by its whole name is better than the list
            if (meant.Read is not { Kind: MeaningReader.Ask, Say: [{ } one] }) return true;
            var names = (await PaAllAsync(ct).ConfigureAwait(false)).SelectMany(a => new[] { a.Name, a.At.Title }).ToList();
            return DxMasked(one.Trim(), names) is not (_, var bare) || !DxAsks.Any(a => a.What is "ends" or "long" or "where" or "until" or "when" && a.Form.IsMatch(bare));
        }

        if (meant.Read.Kind == MeaningReader.Order)
        {
            if (!meant.Read.Say.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "add" or "task" or null)) return false;
            // both put the same down: the name the reader gives it is the better one ("空出来我正好回趟家出发" is 「回家出发」), as long as its day and its hours are those of the rules (looked at below)
            return meant.Read.Say is not [{ } same] || newTitles.Count != 1 || AdWake.IsMatch(same) || NewName(same.Trim().TrimEnd('.', '。'), same.Any(SearchTerms.IsCjk)) is not { Length: > 1 } read || read.Equals(newTitles[0].Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // 「理发店讲明天十点 full 了」: an hour that is gone, and nothing to put down
        if (AdFull.IsMatch(said)) return false;
        // a day and an hour with a name are no mere talk
        return HourSaid.IsMatch(said) || BareHourIn(said) is not null;
    }
}
