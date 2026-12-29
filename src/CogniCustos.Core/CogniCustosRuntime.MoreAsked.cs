using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, from 72 harder conversations on real models: questions about the student's own plans in more words than the lists had. "小组会是下午五点开始对吧？" (a wrong hour in the
/// question: the 3B said yes, the 1.5B repeated it), "那天还有别的事吗" after a card, "when is the dentist, and is that before the group meeting?", "what's still open this week".
/// The program answers from the calendar, the tasks and To confirm.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex QuestionLead = new(
            @"^\s*(?:(?:对了|等等|等一?下|哎|诶|哦|噢|话说|顺便(?:问一?下|问问)?|(?:我)?(?:想)?问一?下)[，,、\s]+"
            + @"|(?:wait|hang\s+on|hold\s+on|oh|btw|by\s+the\s+way|quick\s+question|one\s+(?:more|last|quick)\s+(?:thing|question)|sorry|hmm+|um+|ok(?:ay)?|right|also)[,.!…:\s]+(?=(?:when|what|where|which|how|is|are|do|does|am|did|will|anything|any|and)\b))+", Loose),
        ThatDay = new(@"那天|当天|同一天|(?:on\s+)?\b(?:that|the\s+same)\s+(?:same\s+)?day\b", Loose),
        ElseToo = new(@"还有(?:没有)?(?:别的|其[他它]的?)(?:事(?:情|儿)?|安排|东西)?(?:吗|么|没有?)?|\b(?:do\s+i\s+have\s+|is\s+there\s+|have\s+i\s+got\s+)?(?:anything|something)\s+else(?:\s+(?:on|planned))?\b|\bwhat\s+else\s+(?:is\s+(?:there|on)|do\s+i\s+have)\b", Loose);

    // what is still to be handed in, in the other words for it; the day or the week said goes with it
    private static readonly Regex StillDue = new(
        @"(?:我)?(?:还|都)?(?:有|剩)(?:下)?(?:什么|啥|哪些|多少|几[个份项门件])(?:作业|任务|报告|功课|东西)?(?:还)?(?:没有?|未|要|得|需要)(?:交|写|做|完成|弄|搞)完?"
        + @"|(?:还|都)?(?:有|剩)(?:下)?(?:什么|啥|哪些|几[个份项门件])(?:作业|任务|功课|报告|ddl)|(?:哪些|什么|啥|哪[个份])(?:作业|任务|报告|功课)(?:我)?(?:还)?(?:没有?|未)(?:交|写|做|完成|弄)完?"
        + @"|下一?个(?:截止(?:日期|时间)?|ddl|deadline|要交的(?:作业|东西|任务)?)(?:是)?(?:什么时候|哪一?天|几号|什么|啥|哪个)?|(?:我)?还欠(?:着)?(?:哪些|什么|几[个份])(?:作业|任务|报告|功课)?|最(?:着?急|紧急|赶|紧)的(?:作业|任务)?是?(?:什么|哪一?[个件项]|啥)"
        + @"|\b(?:what(?:['’]s|\s+is)|is\s+anything|anything)\s+(?:still\s+)?(?:open|outstanding|pending|unfinished|overdue|left\s+(?:to\s+(?:hand\s+in|submit|do|finish)|for\s+me))\b"
        + @"|\b(?:what|which)\s+(?:homework|assignments?|tasks?|coursework|hand-?ins?)\s+(?:(?:is|are)\s+(?:still\s+)?(?:due|open|left|unfinished|outstanding|not\s+(?:done|finished))|(?:do|have)\s+I\s+(?:still\s+)?(?:have|got|need)?\s*(?:to\s+)?(?:hand\s+in|submit|turn\s+in|finish|do|left|due)?)"
        + @"|\bwhat\s+do\s+I\s+(?:still\s+)?(?:need|have)\s+(?:left\s+)?to\s+(?:hand\s+in|submit|turn\s+in)\b|\bdo\s+I\s+(?:still\s+)?have\s+(?:any\s+)?(?:homework|assignments?|tasks?|coursework)(?:\s+(?:left|due|open|to\s+(?:do|hand\s+in|submit|finish)))?"
        + @"|\bwhat(?:['’]s|\s+is)\s+(?:my\s+|the\s+)?(?:next\s+(?:deadline|due\s+date|thing\s+due|assignment)|due\s+(?:next|first|soonest)|most\s+urgent)|\bhow\s+many\s+(?:assignments?|tasks?|hand-?ins?)\s+(?:are|do\s+I\s+have)\s*(?:still\s+)?(?:left|due|open|to\s+do)?", Loose),
        HowMany = new(@"^\s*how\s+many\s+(?:meetings?|events?|things|appointments?|entries|classes|lectures?|lessons?)\s*(?:(?:do|have)\s+I\s+(?:have|got)|are\s+(?:there|planned)|is\s+there|(?:have\s+I\s+)?got)?\s*(?:planned\s+)?(?<span>(?:(?:on|in|for)\s+)?(?:(?:this|next)\s+(?:week(?:end)?|month)|today|tomorrow|(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day))\s*\?*\s*$", Loose),
        WhichSuits = new(@"(?:哪一?天|哪个时间)(?:去|做)?(?:比较|更|最)?(?:合适|方便|好|行|可以)|\bwhich\s+(?<of>day|evening|afternoon|morning)\b.*\b(?:best|better|good|suits?|works?|ok(?:ay)?|right)\b|\bwhich\s+(?<of>day|evening|afternoon|morning)\b(?!.*\b(?:i|we)\b).*\bis\s+(?:the\s+)?(?:most\s+|least\s+)?(?:free|freest|empty|emptiest|open|busy)\b", Loose),
        ByUrgency = new(@"按(?:照)?(?:急不急|紧急(?:程度|与否)?|轻重缓急|重要(?:程度|性)|截止(?:时间|日期)?|先后(?:顺序)?|时间(?:先后|顺序)?)(?:的?顺序)?(?:给我|帮我)?(?:排|列|理|整理|分)|\b(?:sort|order|rank|list|arrange)\b.*\bby\s+(?:urgency|importance|priority|deadline|due\s+date|date)\b", Loose),
        DueSpan = new(@"(?:这|本|下)个?(?:周|星期|礼拜|月)(?:末|[一二三四五六日天])?|周末|今天|明天|后天|\b(?:(?:this|next)\s+(?:week(?:end)?|month)|today|tomorrow|tonight)\b", Loose),
        // "… and what's the most urgent?", "先做哪个": what is due stands in the order of its days, so the first is it
        DueToo = new(@"(?:哪[个件一]|什么|啥)?(?:是)?最(?:着?急|紧急|赶|紧)的?(?:是(?:什么|啥|哪一?[个件]))?|先(?:做|交|写)哪一?[个件份]|\b(?:and\s+)?(?:what(?:['’]s|\s+is)|which\s+(?:one\s+)?is)\s+(?:the\s+)?(?:most\s+urgent|first|due\s+first)(?:\s+one)?\b|\bwhich\s+(?:one\s+)?(?:should\s+I\s+do\s+first|comes\s+first)\b", Loose);

    /// <summary>For the self-test: a sentence with its typing mistakes put right; <paramref name="names"/> are the entries there, with | between them.</summary>
    /// <summary>The hours of a sentence as the program writes them out before it reads them (the check of the standing talks).</summary>
    public static string PlainTimesForTests(string message, DateTime now) => PlainTimes(message, now);

    public static string RespelledForTests(string message, string names) => Respelled.Of(message, names.Split('|', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>For the self-test: <see cref="WithoutUnknown"/>.</summary>
    public static string WithoutUnknownForTests(string sentence) => WithoutUnknown(sentence);

    // 「小明问我明天下午有没有空，我怎么回他」, "Mia is asking if I'm free tomorrow afternoon, what do I tell her?": what was asked of the student is the question
    private static readonly Regex AskedOfMeZh = new(@"^\s*[^，,。？?\n]{1,10}?(?:又|刚刚?|刚才|今天)?问(?:我们?|咱们?)[，,：:\s]*(?<q>[^。？?\n]{3,40}?)[，,。？?\s]+(?:那?我)?(?:该|要|应该|可以)?(?:怎么|咋|如何)(?:回复?|回答|说|答|跟)(?:他们?|她们?|人家|对方)?(?:说|讲)?[呢啊好]*\s*[?？。]*\s*$", Loose),
        AskedOfMeEn = new(@"^\s*(?:my\s+)?[\w'’ ]{2,24}?\s+(?:is\s+asking|(?:just\s+)?asked|asks|wants\s+to\s+know|is\s+wondering)(?:\s+me)?\s+(?:if|whether)\s+(?<who>I|we)(?:['’]m|['’]re|\s+am|\s+are|\s+was)\s+(?<q>free\s+[^,.?!\n]{3,40}?)[,.?!\s]+(?:so\s+)?(?:what|how)\s+(?:do|should|can|shall|could)\s+(?:I|we)\s+(?:say|tell|reply|answer|respond)(?:\s+(?:to\s+)?(?:him|her|them))?\s*[?.]*\s*$", Loose);

    /// <summary>The day of the one line the program has just told of: "that day" after "when is my midterm?".</summary>
    private DateTime? DayListed() => _dayListed is [var line] && _turnNo - _listedTurn <= 2 ? _listedDay ?? (ImageEvents.DatesIn(line, FrameClock().Date) is [var on, ..] ? on.Date.Date : null) : null;

    /// <summary>A question in the words the lists have.</summary>
    private string Reasked(string message, bool dayBefore)
    {
        if (message.Length > 90 || message.Contains('\n')) return message;
        var said = QuestionLead.Replace(message, string.Empty);
        if (AskedOfMeZh.Match(said) is { Success: true } ofMe && DayAsked.Asking(ofMe.Groups["q"].Value) is var asks && Regex.IsMatch(asks, "有没有空|有空|有时间|忙不忙|有没有(?:安排|事)|空不空|几点|哪天|什么时候", Loose))
            said = (asks.StartsWith('我') || asks.StartsWith("咱", StringComparison.Ordinal) ? string.Empty : "我") + asks;
        else if (AskedOfMeEn.Match(said) is { Success: true } ofMine) said = $"am I {ofMine.Groups["q"].Value.Trim()}?";
        if (ThatDay.IsMatch(said) && (dayBefore ? ElseToo.IsMatch(said) ? DayTalkedOf() : null : DaySpokenOf()) is { } day)
        {
            // "那天还有别的事吗": the day of what was just put down or changed
            var english = !said.Any(SearchTerms.IsCjk);
            if (ElseToo.IsMatch(said)) said = ElseToo.Replace(said, english ? "what do I have" : "有什么安排");
            said = ThatDay.Replace(said, english ? "on " + day.ToString("d MMMM", CultureInfo.InvariantCulture) : $"{day.Month}月{day.Day}日");
        }

        if (_turnNo - _listedTurn == 1 && _tasksSpoken < _listedTurn && _dayListed is [_] && FmElseAlone.IsMatch(said) && DayListed() is { } sameDay) return said.Any(SearchTerms.IsCjk) ? DayText(sameDay, false) + "有什么安排" : $"what do I have on {DayText(sameDay, true)}?";
        // 「那还剩什么」, "what's left?" after the tasks were told of
        if (_turnNo - _tasksSpoken <= 3 && !(_dayBefore is var (_, seen) && seen > _tasksSpoken) && FmLeft.IsMatch(said)) return said.Any(SearchTerms.IsCjk) ? "有什么作业要交" : "what is due?";
        if (HowMany.Match(said) is { Success: true } many) return $"what do I have {many.Groups["span"].Value.Trim()}".TrimEnd() + "?";
        // 「这周末我想去爬山，哪天合适」, "which evening next week is best for a film?": the days that are free
        if (WhichSuits.Match(said) is { Success: true } suits && DueSpan.Match(said) is { Success: true } in1 && !IsChangeRequest(said))
            return said.Any(SearchTerms.IsCjk) ? $"我{in1.Value}哪天有空" : $"which {(suits.Groups["of"].Value is { Length: > 0 } of ? of : "day")} am I free {in1.Value}?";
        if (ByUrgency.Match(said) is { Success: true } urgent && DueSpan.Match(said) is { Success: true } in2) return urgent.Value.Any(SearchTerms.IsCjk) ? in2.Value + "有什么安排" : $"what do I have {in2.Value}?";
        if (StillDue.Match(said) is { Success: true } due && !IsChangeRequest(said) && NothingElse(DueToo.Replace(StillDue.Replace(said, " "), " ")))
        {
            // 「这周和下周有什么要交的」: both weeks
            var span = string.Join(said.Any(SearchTerms.IsCjk) ? "和" : " and ", DueSpan.Matches(said).Select(s => s.Value).Distinct());
            return said.Any(SearchTerms.IsCjk) ? span + "有什么作业要交" : $"what is due {span}".TrimEnd() + "?";
        }

        return said;

        static bool NothingElse(string rest) => Regex.Replace(DueSpan.Replace(rest, " "), @"我|的|呢|啊|呀|吗|了|都|还|和|那|哪|是|[\s\p{P}\p{S}]|\b(?:and|do|I|have|on|for|my|the|to|still|now|left|by|in|is|are|this|which|that)\b", string.Empty, Loose).Length == 0;
    }

    /// <summary>The day 「那天」, "that evening" mean: the one asked about or told of last, or the one of what was put down or changed; the later of the two turns counts.</summary>
    /// <remarks>12-25: a card for Wednesday, then 「我后天忙不忙」, then 「那天晚上八点看电影」 went to Wednesday.</remarks>
    private DateTime? DaySpokenOf()
    {
        var asked = _turnNo - _listedTurn <= 2 ? _listedDay ?? DayListed() : null;
        if (DayLastMade() is not { } made) return asked;
        var turn = Math.Max(_lastMade is var (_, put) && _turnNo - put <= 3 ? put : 0, _lastChange is { } change && _turnNo - change.Turn <= 3 ? change.Turn : 0);
        return asked is { } day && _listedTurn > turn ? day : made;
    }

    /// <summary>The same with a question about days before it (12-25, a week told, an entry of it moved twice, then 「那天还有别的吗」): the day moved to, else the day asked about.</summary>
    private DateTime? DayTalkedOf()
    {
        var asked = _dayBefore is ({ Days: [_] }, var at) ? at : 0;
        var made = Math.Max(_lastMade is var (_, put) ? put : 0, Math.Max(_lastChange?.Turn ?? 0, _lastAtOnce is { } now ? now.Turn : 0));
        return asked > made && TalkDay() is { } talked ? talked : DaySpokenOf() ?? TalkDay();
    }

    /// <summary>The day of the one thing the last three turns put down or changed; null when there is none, or several on several days.</summary>
    private DateTime? DayLastMade()
    {
        if (_lastMade is var (items, turn) && _turnNo - turn <= 3 && items.Select(i => i.Day).Distinct().ToList() is [var made]) return made.ToDateTime(TimeOnly.MinValue);
        // moved twice, or read from a list: the day it stands on now (12-25, 「那天还有别的吗」 had no answer)
        if (_lastAtOnce is { } now && _turnNo - now.Turn <= 3 && ChangedLast() is { } changed) return changed.Day.Date;
        return _lastChange is { Target: { Block: { } b } } change && _turnNo - change.Turn <= 3 && change.Card is { } id && Gate.Get(id)?.Changes is [var c, ..]
            && DateTime.TryParse(Field(c.Payload, "date") is { Length: > 0 } on ? on : b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day.Date : null;
    }

    private static readonly Regex SureOfIt = new(@"是|对[吧吗不]|没错|吗|\b(?:right|correct|is|isn['’]?t)\b", Loose), SoThen = new(@"^\s*(?:那么?|所以|就|应该|好像|[，,\s])+", Loose);

    private static readonly Regex RightSo = new(@"[，,\s]*(?:对吧|对吗|对不对|是吧|是不是|没错吧?|吧|吗|[，,]\s*(?:right|correct|yes|yeah|no|is\s+that\s+right|isn['’]?t\s+it|wasn['’]?t\s+it)|\bright)\s*[?？]*\s*$", Loose),
        // "is badminton on Monday" typed without its question mark is a question by the order of its words
        IsItEn = new(@"^\s*(?:(?:so|and|wait|hey)[,\s]+)*(?:is|are|isn['’]?t|does)\s+(?!(?:it|this|that|there)\b)\w", Loose),
        ChecksEn = new(@"^\s*(?:is|does|are|isn['’]?t|so)\b|\b(?:right|correct|isn['’]?t\s+it)\s*\?*\s*$", Loose),
        CheckGlue = new(@"是不是|开始|开|的|是|在|不|了|就|还|定|改到|那个|这个|我们?|咱们?|确定|现在|应该|没|\b(?:is|does|do|are|the|my|our|it|on|at|in|from|starts?|starting|begins?|takes?\s+place|happen(?:s|ing)?|still|now|so|held|be|will|due|that|this|supposed\s+to|going\s+to|for|scheduled)\b|[\s\p{P}\p{S}]", Loose);

    /// <summary>「小组会是下午五点开始对吧？」, "the group meeting starts at 5, right?": yes or no by the program, and when it really is.</summary>
    /// <remarks>With no name in it, it is about the one entry that was just told (12-25: 「是十点开始对吧」 got 「是的，十点开始。」 from the built-in model, and the exam begins at nine). 「四点吧」 alone may be a wish.</remarks>
    private async Task<ChatReply?> CheckedAsync(string message, IReadOnlyList<string>? listed, CancellationToken ct)
    {
        if (message.Length > 60 || CurrentFrame is { Waiting: not "none" } || !RightSo.IsMatch(message) && !(ChecksEn.IsMatch(message) && message.TrimEnd().EndsWith('?')) && !IsItEn.IsMatch(message) || IsChangeRequest(message) || DayAsked.IsOther(message)) return null;
        var (today, english) = (FrameClock().Date, !message.Any(SearchTerms.IsCjk));
        var said = RightSo.Replace(message, " ");
        var (days, hours) = (ImageEvents.DatesIn(said, today), HourSaid.Matches(said));
        if (days.Count + hours.Count == 0 || days.Count > 1 || hours.Count > 1) return null;
        var there = await NamesThereAsync(ct).ConfigureAwait(false);
        var names = SaidWhole(said, there);
        if (names.Count == 0 && listed is [var only] && SureOfIt.IsMatch(message)) (names, said) = (SaidWhole(only, there), SoThen.Replace(said, string.Empty));
        // 「期末考试是1月6日吗」 with 「数据库原理期末考试」 and "ABC123 final exam" there: every final counts
        var bare = names.Count == 0 ? CheckGlue.Replace(DayParts.Replace(days.Aggregate(HourSaid.Replace(said, " "), (r, d) => r.Replace(d.Text, " ", StringComparison.Ordinal)), " "), m => string.IsNullOrWhiteSpace(m.Value) ? " " : string.Empty).Trim() : string.Empty;
        var alike = bare.Length > 1 ? there.Where(t => OtherTongue.Alike(bare, t)).ToList() : [];
        List<ScheduleBlock> found = [];
        foreach (var n in names.Count == 1 ? [names.First()] : alike)
            found.AddRange((await EntriesNamedAsync(n, ct).ConfigureAwait(false)).Where(b => found.All(f => f.Id != b.Id)));
        if (names.Count > 1 || found.Count == 0) return null;
        found = [.. found.OrderBy(b => b.Date, StringComparer.Ordinal).ThenBy(b => b.Start, StringComparer.Ordinal)];
        // more in it than the name, the day and the hour: about something else
        var rest = days.Aggregate(HourSaid.Replace(said, " "), (r, d) => r.Replace(d.Text, " ", StringComparison.Ordinal));
        foreach (var w in Regex.Matches(names.Count == 1 ? names.First() : bare, @"[A-Za-z0-9]+|\p{IsCJKUnifiedIdeographs}+").Select(m => m.Value)) rest = Regex.Replace(rest, Regex.Escape(w), " ", Loose);
        if (CheckGlue.Replace(DayParts.Replace(rest, " "), string.Empty).Length > 0) return null;
        // of two group meetings the one on that day is shown, not the first of them
        bool Is(ScheduleBlock b) => (days.Count == 0 || b.Date == days[0].Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            || RelativeDates.IsWeekday(days[0].Text.Trim()) && DateTime.Parse(b.Date, CultureInfo.InvariantCulture).DayOfWeek == days[0].Date.DayOfWeek) && (hours.Count == 0 || StartsAt(b, (DayParts.Match(said) is { Success: true } part && !IntentFrame.SaysHalfOfDay(hours[0].Value) && !english ? part.Value : string.Empty) + hours[0].Value.Trim(), english));
        var right = found.Any(Is);
        var lines = (right ? found.Where(Is).Take(1) : found.Take(MostFound)).Select(b => FrameMessages.DayLine(DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, PlannerTools.Told(b)) + MoveNote(b)).ToList();
        return Listed(message, FrameMessages.T210(right, lines), lines);
    }

    private ChatReply Listed(string message, string answer, IReadOnlyList<string> lines)
    {
        if (CurrentFrame is { } idle) idle.Idle++;
        _dayListed = lines;
        Remember(message, answer, true, unsent: true);
        return FrameReply(answer);
    }

    private static readonly Regex DayParts = new("凌晨|早上|上午|中午|下午|傍晚|晚上|今晚|\\b(?:morning|afternoon|evening|noon|tonight)\\b", Loose);

    private static readonly Regex TwoAsked = new(@"什么时候|几点|哪一?天|几[号日]|先|早|晚(?!上)|之前|之后|前面|后面|冲突|撞|\b(?:when|what\s+(?:time|day)|before|after|first|earlier|later|clash|overlap|which)\b", Loose);

    /// <summary>"When is the dentist, and is that before or after the group meeting?": both, in the order of their days.</summary>
    private async Task<ChatReply?> BothAskedAsync(string message, CancellationToken ct)
    {
        if (message.Length > 100 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || !AsksByForm(message) || !TwoAsked.IsMatch(message) || IsChangeRequest(message)
            || WorkNow.WantsText(message) || PortalTools.IsPortalQuestion(message) || ImageEvents.DatesIn(message, FrameClock().Date).Count > 0) return null;
        var names = SaidWhole(message, await NamesThereAsync(ct).ConfigureAwait(false));
        if (names.Count is < 2 or > 4) return null;
        var lines = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => names.Any(n => SaidWhole(a.Title, n))).GroupBy(a => a.Title).Select(g => g.First()).OrderBy(a => a.Day).ToList();
        return lines.Count < 2 ? null : Listed(message, FrameMessages.T211() + "\n" + string.Join("\n", lines.Select(l => "- " + l.Line)), lines.Select(l => l.Line).ToList());
    }

    private static readonly Regex MakesIt = new(@"^\s*(?:(?:ok(?:ay)?|so|then|well|oh|and|actually|no|right|alright|please|can\s+you|could\s+you)[,\s]+)*(?:(?<make>make)|move|change|push|shift|switch|put)\s+(?:the\s+|my\s+)?(?<thing>[A-Za-z](?:(?!\s+(?:to|on)\s)[\w ]){1,40}?)(?:['’]s)?\s+(?:be\s+)?(?:at\s+|to\s+)?(?<hour>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\b\.?)?)(?:\s+(?:then|instead|please|now))*\W*$", Loose),
        WasFine = new(@"^\s*(?:(?:actually|no|nah|sorry|wait|hmm+|oh|ok(?:ay)?|please)[,\s]+)*(?:make|put|set|move)\s+it\s+(?:back\s+)?(?:to\s+|at\s+)?(?<hour>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\b\.?)?)\s+again\W*$|^\s*(?:(?:actually|no|nah|never\s*mind|sorry|wait|hmm+|oh|on\s+second\s+thoughts?)[,\s]+)*(?<hour>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\b\.?)?)\s*(?:o['’]?clock\s+)?(?:was|is|works|would\s+be)\s+(?:just\s+)?(?:fine|ok(?:ay)?|good|better|alright|right|great|perfect)(?:\s+(?:after\s+all|actually|too))?\W*$", Loose),
        MayItBe = new(@"^\s*(?:(?:please|sorry|so|hi|hey)[,\s]+)*(?:can|could|may)\s+(?<thing>(?:my|the|our)\s+[^,.;?]{2,50}?)\s+be\s+(?:(?:moved|pushed|shifted|changed|rescheduled)\s+)?(?<to>(?:an?\s+hour|half\s+an\s+hour|\d{1,3}\s+(?:minutes?|mins?|hours?|days?))\s+(?:later|earlier)|(?:on|at|to)\s+[^,.;?]{2,40})\s*(?:instead|please)?\s*\?*\s*$", Loose);

    /// <summary>The order to put what a card holds at another hour, in the half of the day it stands in.</summary>
    private string? AtHour(string id, string hour)
    {
        if (Gate.Get(id)?.Changes is not [var c, ..] || Field(c.Payload, "title") is not { Length: > 0 } title || Field(c.Payload, "start") is not { Length: > 0 } start) return null;
        var at = IntentFrame.SaysHalfOfDay(hour) ? ImageEvents.TimeOf("at " + hour)?.Start : IntentFrame.LikeBefore(hour, start, true)?.Start;
        return at is null ? null : $"change {PlannerTools.SplitPlace(title).Title} to {at}";
    }

    private static readonly Regex OffNow = new(@"\b(?:is|are|['’]s)\s+(?:off|cancell?ed|not\s+(?:happening|on))\s+(?:on\s+)?(?<old>[^,.;!?]{3,24}?)(?:,?\s*\b(?:and|but)\b|[,;])\s*(?:(?:it|that|they)\s+)?(?:will\s+(?:now\s+)?be|is\s+now|is|are|['’]ll\s+be|goes|now)\s+(?:held\s+|moved\s+)?(?:to\s+|on\s+)?(?<rest>[^,.;!?]{3,40})", Loose);

    private static readonly Regex NotThenAt = new(@"^\s*(?:把|那|对了)?[，,\s]*(?<x>[^，,。；;？?\d]{2,14}?)(?:就|还是)?(?:别|不要|不|甭)(?:在|约|定)?\s*(?:" + HourToken + @")(?:了|开始|吧)*[，,\s]+(?:改(?:成|到)?|换(?:成|到)?|就)?\s*(?<h>" + HourToken + @")(?:开始|吧|好了|再?开)*[。！!\s]*$"
        + @"|^\s*(?:the\s+|my\s+|our\s+)?(?<x>[a-z][\w ]{2,30}?)\s+(?:is\s+|['’]s\s+)?not\s+(?:at\s+)?(?:" + HourToken + @"|\d{1,2})\s*(?:any\s?more|now)?[,;\s]+(?:it['’]?s\s+|but\s+)?(?:at\s+)?(?<h>" + HourToken + @")(?:\s+(?:instead|now|please))*[.!\s]*$", Loose);

    /// <summary>"the revision class is off on Monday and will be Tuesday instead": moved, not dropped.</summary>
    private async Task<string?> OffThenOnAsync(string message, CancellationToken ct)
    {
        var today = FrameClock().Date;
        // 「羽毛球别七点了，晚上七点半开始」, "badminton not at 7, at 7.30" (12-25)
        if (message.Length <= 60 && NotThenAt.Match(message) is { Success: true } then && (await EntriesNamedAsync(then.Groups["x"].Value.Trim(), ct).ConfigureAwait(false)) is [var its, ..])
            return message.Any(SearchTerms.IsCjk) ? $"把{PlannerTools.TitleAndPlace(its.Title ?? string.Empty, its.Place).Title}改到{then.Groups["h"].Value.Trim()}" : $"move the {PlannerTools.TitleAndPlace(its.Title ?? string.Empty, its.Place).Title} to {then.Groups["h"].Value.Trim()}";
        if (OffNow.Match(message) is not { Success: true } m || ImageEvents.DatesIn(m.Groups["rest"].Value, today) is not [var day] || ImageEvents.DatesIn(m.Groups["old"].Value, today) is not [var old]
            || SaidWhole(message[..m.Index], await NamesThereAsync(ct).ConfigureAwait(false)) is not { Count: 1 } name
            || !(await EntriesNamedAsync(name.First(), ct).ConfigureAwait(false)).Any(b => b.Date == old.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))) return null;
        return $"move {name.First()} to {day.Text}" + (HourSaid.Match(m.Groups["rest"].Value) is { Success: true } hour ? " at " + hour.Value.Trim() : string.Empty);
    }

    /// <summary>"…, no idea what time, just note it down", 「…，也不知道几点，先帮我记一下」: said beside a plan, it asks nothing.</summary>
    private static readonly Regex UnknownAside = new(
            @"(?:^|(?<=[，,。.;；!！]))\s*(?:(?:也|还|但是?|就是|不过|先|目前|暂时)\s*)*(?:我|他|她|老师|组长)?\s*(?:也|还|都)?(?:不知道|不清楚|不晓得|不确定|没有?说|没讲|没有?定|没通知|忘了问?)(?:是|在|要|具体|到底|定在)*(?<hour>几点)?(?:什么时候|啥时候|哪一?天|几[号日]|在?哪(?:里|儿|个教室)?|多久)?(?:了|呢|啊)?(?=\s*(?:$|[，,。.;；!！]))"
            + @"|(?:^|(?<=[,.;!]))\s*(?:(?:but|and|though|still|sorry)[\s,]+)*(?:(?:I\s+have\s+|I['’]ve\s+(?:got\s+)?)?no\s+idea|(?:I['’]?m\s+)?not\s+sure|(?:I\s+|we\s+)?(?:still\s+)?don['’]?t\s+know(?:\s+yet)?|(?:s?he|they)\s+did\s?n['’]?t\s+say)\s+(?:yet\s+)?(?:about\s+|of\s+)?(?<hour>(?:at\s+)?what\s+time|the\s+time)?(?:when|which\s+day|where|how\s+long)?(?:\s+(?:yet|though|exactly))*(?=\s*(?:$|[,.;!]))", Loose),
        PutDown = new(@"记一?下|记上|加[上进到]|排[上进]|放进|\b(?:note|add|put|jot|pencil|write)\b", Loose);

    /// <summary>The sentence without such a clause, when the rest of it says what to put down or to change; else as it is.</summary>
    private static string WithoutUnknown(string sentence) =>
        UnknownAside.IsMatch(sentence) && UnknownAside.Replace(sentence, " ") is var rest && ContentOf(rest).Length >= 4 && (PutDown.IsMatch(rest) || ChangeAsked.IsMatch(rest) || AlsoMoved.IsMatch(rest) || OffNow.IsMatch(rest)) ? rest : sentence;

    /// <summary>「可以把看牙医改成周五上午十点吗」, "can we swap the dentist to Friday?": asked of the program, it is to be done; it was answered with "you are free on Friday".</summary>
    private static readonly Regex PoliteOrder = new(
        @"^\s*(?:(?:你好|麻烦|那|所以|对了)[，,\s]*)*你?(?:能不能|可不可以|可否|能否|可以|能|方便)\s*(?:帮我|帮忙|帮|麻烦|给我)?\s*(?<order>[把将][^\n?？]{1,40}?(?:改|换|挪|移|推|调|延|提前|提早|往后|往前|缩短|延长)[^\n?？]{1,40}?)\s*(?:[，,]?\s*(?:可以|好|行)?(?:吗|么|嘛|吧|不))?\s*[?？]*\s*$"
        + @"|^\s*(?:(?:hey|hi|so|and|ok(?:ay)?|sorry|well)[,\s]+)*(?:can|could|would|will)\s+(?:you|we)\s+(?:please\s+|just\s+|maybe\s+)*(?<order>(?:move|push|shift|switch|swap|change|reschedule|postpone|bring|delay|make)\s+[^?\n]{3,80}?)\s*(?:,?\s*please)?\s*\?*\s*$", Loose);

    /// <summary>"make Sam's 9 then", "8 was fine", "can my group meeting be an hour later?": the same as a plain order to move it.</summary>
    private async Task<string?> AsOrderAsync(string message, CancellationToken ct)
    {
        if (PoliteOrder.Match(message) is { Success: true } polite && polite.Groups["order"].Value.Trim(' ', ',', '，') is var asked && (SaysWhen(asked) || ShiftSaid(asked) is not null) && !WorkNow.WantsText(asked) && !SendsWord.IsMatch(asked)) return asked;
        if (MakesIt.Match(message) is { Success: true } make && make.Groups["thing"].Value is var called && !Regex.IsMatch(called, @"^(?:it|that|this|them)$", Loose))
        {
            // the card that waits is meant first: "make Sam's 9 then" after "dinner with Sam tomorrow at 8pm"
            if (CurrentFrame is { } f && PendingStaged(f).Where(c => NamesTitle(called, c.Title)).ToList() is [var card] && AtHour(card.Id, make.Groups["hour"].Value) is { } same) return same;
            if (make.Groups["make"].Success && (await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => NamesTitle(called, n))) return $"move {called} to {make.Groups["hour"].Value}";
        }

        if (WasFine.Match(message) is { Success: true } fine && (_lastRevised is { } r && _turnNo - r.Turn <= 3 ? r.Id : _lastAtOnce is { } o && _turnNo - o.Turn <= 3 ? o.Id : null) is { } id
            && AtHour(id, fine.Groups["hour"].Value) is { } again) return again;
        if (MayItBe.Match(message) is { Success: true } may && await EntriesNamedAsync(IntentFrame.WithoutDatesAndTimes(may.Groups["thing"].Value), ct).ConfigureAwait(false) is { Count: > 0 })
            return $"move {may.Groups["thing"].Value} {Regex.Replace(may.Groups["to"].Value, @"^(?:on|at)\s", "to ", Loose)}";
        return null;
    }
}

public static partial class FrameMessages
{
    /// <summary>12-24: a question that says a day or an hour and wants to hear yes or no.</summary>
    public static string T210(bool right, IReadOnlyList<string> lines) => right
        ? PromptLanguage.A($"对，{lines[0]}。", $"Yes: {lines[0]}.", $"Ya: {lines[0]}.")
        : PromptLanguage.A($"不对，日历里是：{string.Join("；", lines)}。", $"No. The calendar has: {string.Join("; ", lines)}.", $"Tidak. Dalam kalendar: {string.Join("; ", lines)}.");

    /// <summary>Design 63, A3: the same about the last day of a task.</summary>
    public static string T210Due(bool right, string line) => right
        ? PromptLanguage.A($"对，{line}。", $"Yes: {line}.", $"Ya: {line}.")
        : PromptLanguage.A($"不对，任务里是：{line}。", $"No. Your tasks have: {line}.", $"Tidak. Dalam tugas anda: {line}.");

    /// <summary>12-24: two things asked about at once.</summary>
    public static string T211() => PromptLanguage.A("按时间先后：", "In the order of their days:", "Mengikut urutan hari:");

    /// <summary>12-25: 「下周哪天有瑜伽」 with none in that week; the next one there is stands behind it.</summary>
    public static string T252(DateTime from, DateTime to) => PromptLanguage.A($"{Day(from)}到{Day(to)}没有。之后最近的一次：", $"None from {Day(from)} to {Day(to)}. The nearest one: ", $"Tiada dari {Day(from)} hingga {Day(to)}. Yang paling dekat: ");

    /// <summary>12-24: moved to another day by a student who does not know the hour yet.</summary>
    public static string T212(string hours) => PromptLanguage.A($"几点还没定，先留着原来的 {hours}；知道了说一声就行。", $"The hour is not known yet, so the old one ({hours}) stays; say it when you know.", $"Masanya belum diketahui, jadi masa asal ({hours}) dikekalkan; beritahu saya apabila anda sudah tahu.");
}
