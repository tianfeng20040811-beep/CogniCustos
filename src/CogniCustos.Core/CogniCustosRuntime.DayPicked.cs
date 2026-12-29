using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-28: a question about the calendar that asks more than what is on a day or when a thing is. The program works out what can be said (DayFacts.cs), the model names the sentence that answers, and that sentence
// stands in front of the list which the older answers gave alone.
public sealed partial class CogniCustosRuntime
{
    /// <summary>The question as it was read, for the look at the answer: what was typed leans on what was said before.</summary>
    private string? _dpRead;

    /// <summary>The turn in which a sentence worked out from the calendar was the answer.</summary>
    private int _dpAt = -9;

    // the bare answers: a list of a day, or one entry
    private static readonly Regex
        DpBare = new(@"^(?:That is this one:|These are (?:the|these) ones?:|是这一条：|是这几条：)|\b(?:\d+ entr(?:y|ies)|nothing) in your calendar\b|日历里(?:有 \d+ 条|没有安排)|^(?:Tasks due:|要交的任务：)", Loose),
        DpPoints = new(@"\b(?:that|it|its|this|those|they|them|both|the\s+one)\b|那个|那件|那场|那次|那节|它|这个|这件|[俩两]个|^\W*那", Loose),
        DpReady = new(@"(?<l>half\s+an?\s+h\w*|an?\s+h\w+|\d+(?:\.\d+)?\s*(?:h|m)\w*)\s+(?:to|for|of)\s+(?:get(?:ting)?\s+)?(?:ready|dress\w*|shower\w*|pack\w*|breakfast|eat)|(?:洗漱|收拾|准备|吃早[饭餐]|化妆)[^，,。\d半一二三四五]{0,4}(?<l>半个?(?:小时|钟头?)|\d+\s*分钟?|[一二三四五]?十[一二三四五]?分钟?|一个?(?:小时|钟头?)|一刻钟)", Loose),
        DpBeforeNewYear = new(@"\b(?:before|by|until|till|this)\s+(?:the\s+)?(?:new\s+year|2027|end\s+of\s+(?:the\s+)?year|year\s+ends)\b|(?:元旦|新年|跨年|年底|过年)(?:之?前|以前)|今年(?:最后|还)", Loose),
        DpPlainEn = new(@"\b(?:what(?:['’]?s)?|is|are|was|do|does|did|i|im|i['’]m|we|have|has|ive|i['’]ve|got|get|anything|something|any|thing|things|stuff|plans?|on|in|at|for|the|my|our|me|a|an|of|to|so|and|ok|okay|hey|pls|please|again|btw|also|there|up|happening|going|planned|scheduled|calendar|schedule|agenda|when(?:['’]?s)?|time|which|day|date|where(?:['’]?s)?|am|free|busy|tell|show|list|check|remind|you|can|could|wait|hmm|um|uh|well|then|now|about|how|look|looks|like|lah?|right|yeah|just|need|want|know|wanna|let|see|due|exactly)\b", Loose),
        DpPlainZh = new("请问|想问|问一?下|帮我?|看看|看一?下|查一?下|一下|来着|有没有|是不是|什么时候|啥时候|什么|哪一?天|几点钟?|几号|时间|安排|日程|活动|事情|有空|空着|没事|日历|是|在|有|啥|事|要|会|都|空|忙|我|你|的|了|呢|啊|吗|吧|呀|哦|哈|嘛|那|这|个|里|上|啦|诶|哎|嗯|对了|话说|开始", Loose);

    /// <summary>The question says more than "what is on that day" and "when is it": the list alone does not answer it.</summary>
    private bool DpSaysMore(string said, IEnumerable<string> names)
    {
        var zh = said.Any(SearchTerms.IsCjk);
        var rest = DpDays.Replace(said, " ");
        foreach (var n in names.OrderByDescending(n => n.Length)) rest = rest.Replace(n, " ", StringComparison.OrdinalIgnoreCase);
        rest = zh ? DpPlainZh.Replace(rest, " ") : DpPlainEn.Replace(rest, " ");
        return Regex.IsMatch(rest, @"[A-Za-z]{2,}|\p{IsCJKUnifiedIdeographs}");
    }

    private static readonly Regex DpDays = new(@"\b(?:today|tonight|tomorrow|tmrw?|tmr|yesterday|(?:this|next|coming|on|the)\s+(?=week|mon|tue|wed|thu|fri|sat|sun|morning|afternoon|evening|night)|week|weekend|weeks?|month|morning|afternoon|evening|night|noon|(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?s?|jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|dec(?:ember)?|nov(?:ember)?|\d{1,2}(?:st|nd|rd|th)?)\b"
        + @"|今天|明天|后天|大后天|今晚|明晚|后晚|今早|明早|(?:这|本|下|上)?个?(?:周|星期|礼拜)[一二三四五六日天末]?|(?:\d{1,2}|[一二三四五六七八九十]{1,3})\s*(?:月|号|日)|元旦|早上|上午|中午|下午|傍晚|晚上|白天|全天|整天|那天|当天", Loose);

    /// <summary>The things of the calendar that a question names, in the order in which it names them: the one that fits best takes its words away before the next is looked for.</summary>
    private static List<DayFacts.Thing> DpNamed(string said, IReadOnlyList<DayFacts.Thing> all, bool letters)
    {
        var found = new List<(int At, DayFacts.Thing Of)>();
        var words = said.ToLowerInvariant();
        var left = all.DistinctBy(t => (t.Name, t.Day)).ToList();
        for (var round = 0; round < 3 && left.Count > 0; round++)
        {
            var best = left.Select(t => (Of: t, Hit: Hits(words, t.Name))).Where(x => x.Hit.Score > (letters ? 0 : 1)).OrderByDescending(x => x.Hit.Score).ThenBy(x => OtherTongue.Core(SampleMark.Replace(x.Of.Name, string.Empty)).Length <= x.Hit.Parts.Sum(p => p.Length) ? 0 : 1).ThenBy(x => x.Of.Name.TrimEnd() is { Length: > 1 } its9 && SearchTerms.IsCjk(its9[^1]) && Regex.IsMatch(said, "(?:的|那|这)[个场节次]?" + its9[^1]) ? 0 : 1).ThenBy(x => x.Of.From).ToList();
            if (best.Count == 0) break;
            var top = best[0];
            // 「考试」 of two exams, "lunch" of two lunches: the next one that comes is meant
            found.Add((top.Hit.At, top.Of));
            foreach (var part in top.Hit.Parts) words = words.IndexOf(part, StringComparison.Ordinal) is >= 0 and var at ? words.Remove(at, part.Length).Insert(at, new string('#', part.Length)) : words;
            left.RemoveAll(t => t.Name == top.Of.Name);
        }

        return [.. found.OrderBy(f => f.At).Select(f => f.Of)];

        static (int Score, int At, List<string> Parts) Hits(string words, string title)
        {
            var name = OtherTongue.Core(SampleMark.Replace(title, string.Empty)).ToLowerInvariant();
            var (score, at, parts) = (0, int.MaxValue, new List<string>());
            if (name.Any(SearchTerms.IsCjk))
            {
                // the longest piece of the name that stands in the sentence, then the next one behind it
                var rest = name;
                while (rest.Length > 1)
                {
                    var piece = Pieces(rest).FirstOrDefault(p => words.Contains(p, StringComparison.Ordinal) && !Regex.IsMatch(p, "^(?:时间|今天|明天|什么|一个|[一二三四五六七八九十]+)$"));
                    if (piece is null) break;
                    parts.Add(piece);
                    score += piece.Length * 2;
                    at = Math.Min(at, words.IndexOf(piece, StringComparison.Ordinal));
                    rest = rest[(rest.IndexOf(piece, StringComparison.Ordinal) + piece.Length)..];
                }

                // 「会要是拖一小时」, 「还书」, 「球打完」, 「那顿饭」: one letter that says what it is
                if (parts.Count == 0 && Regex.Match(name, "[书会球饭课考牙车药]", RegexOptions.RightToLeft) is { Success: true } one && Regex.Match(words, one.Value switch { "会" => "(?<![社机不只都就还才也])会(?!要(?!是)|[不有是去能把给让自来跟影撞冲耽错])|开会", "饭" => "(?<!吃上|吃个|吃得上|吃|做|煮)饭", "课" => "(?<!几节|[节门堂])课", "考" => "考(?!虑)", "书" => "书(?!馆|[房桌])(?<!图书)", "车" => "车(?!站|程)", var w => w }) is { Success: true } there)
                    (score, at, parts) = (1, there.Index, [there.Value]);
                return (score, at, parts);
                static IEnumerable<string> Pieces(string s) { for (var n = s.Length; n >= 2; n--) for (var i = 0; i + n <= s.Length; i++) yield return s.Substring(i, n); }
            }

            var said = Regex.Matches(words, "[a-z0-9]+").ToList();
            foreach (var token in Regex.Matches(name, "[a-z0-9]+").Select(m => m.Value).Where(t => !TitleStop.Contains(t) && !StopWords.Contains(t) && t is not ("time" or "part" or "new" or "year" or "day" or "last" or "first" or "end" or "thing" or "free" or "next" or "late" or "long")).Distinct())
                if (said.FirstOrDefault(m => Alike(m.Value, token)) is { } m)
                {
                    score += KindWord.IsMatch(token) ? 1 : 2;
                    at = Math.Min(at, m.Index);
                    parts.Add(m.Value);
                }

            return (score, at, parts);
            static bool Alike(string w, string t) => w == t || w.Length > 2 && (w == t + "s" || w + "s" == t) || w.Length >= 4 && t.Length >= 4 && (t.StartsWith(w, StringComparison.Ordinal) || w.EndsWith('s') && t.StartsWith(w[..^1], StringComparison.Ordinal) && w.Length >= 5);
        }
    }

    private static readonly Regex
        DpThatDay = new(@"\b(?:that|same)\s+(?:day|morning|afternoon|evening|night)\b|\bthat\s+one\b|\bby\s+then\b|到时候|那时候?|那[天晚]|当[天晚]|那个(?:上午|下午|晚上)", Loose),
        DpLighter = new(@"\b(?:freer|lighter|quieter|emptier|less\s+(?:busy|packed)|free|easier)\s+(?:one|day)\b|(?:闲|松|空|轻松)一?[点些]?的?(?:那|这)?[天个]", Loose),
        DpBusier = new(@"\b(?:busier|fuller|more\s+(?:busy|packed)|busy)\s+(?:one|day)\b|(?:忙|满)一?[点些]?的?(?:那|这)?[天个]", Loose),
        DpBesideDay = new(@"\b(?:the\s+)?(?:day|night|evening|morning)\s+(?<w>before|after)\s+(?:the\s+|my\s+|our\s+)?(?<x>[a-z][^,.?!]{1,40})|(?<x>[^，,。？?]{1,14}?)的?(?<w>前|后)一[天晚]", Loose),
        DpLeansOn = new(@"\b(?:it|that|this|then|there|one|those|them|which|any|also|and|instead|what\s+about|how\s+about|prefer|rather|earliest|still)\b|那|这|它|呢|还|再|哪|只|几点|挑|最", Loose);

    /// <summary>What the question is about and what it says, for the sentences that can be worked out.</summary>
    private async Task<(DayFacts.Asked Asked, IReadOnlyList<string> Names)> DpAskedAsync(string typed, string? plain, int turn, CancellationToken ct)
    {
        var today = FrameClock().Date;
        var zh = typed.Any(SearchTerms.IsCjk);
        static TimeOnly? At(string s) => TimeOnly.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
        var all = (await PaAllAsync(ct).ConfigureAwait(false)).Select(a => (Of: a, Now: NowOf(a))).Select(a => new DayFacts.Thing(a.Of.Name, a.Now.Day.Date, At(a.Now.Start), At(a.Now.End), a.Of.Task, a.Of.Waits)).DistinctBy(t => (t.Name, t.Day, t.Start, t.Task)).ToList();
        var names = all.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var last = _talkSoFar.LastOrDefault(t => t.Turn < turn && turn - t.Turn <= 2);
        var leans = last.Said is { Length: > 0 };
        var spelled = OneSpelling.Of(DpDotted.Replace(typed, "${h}:${m}"), names);
        List<DayFacts.Thing> In(string? words) => words is null ? [] : [.. SaidWhole(words, names).Select(n => (At: words.IndexOf(n, StringComparison.OrdinalIgnoreCase), Of: all.FirstOrDefault(a => a.Name == n && (words.Contains($"{a.Day.Month}月{a.Day.Day}日", StringComparison.Ordinal) || words.Contains(a.Day.ToString("d MMM", CultureInfo.InvariantCulture), StringComparison.Ordinal))) ?? all.First(a => a.Name == n))).OrderBy(x => x.At).Select(x => x.Of)];
        var told = leans && last.Answer is { Length: > 0 } ? In(last.Answer) : [];
        if (told.Count == 0 && leans) told = DpNamed(last.Said, all, false);
        // "which one is first", behind "whats due next week": of what is due, and the dentist is not
        if (NwReader && told.Count > 1 && leans && TcAskedDue.IsMatch(last.Said) && TcWhichFirst.IsMatch(typed) && told.Any(t => t.Task)) told = [.. told.Where(t => t.Task)];
        // the reading names a thing in full; what was typed names it more or less
        // 「十一点的图书馆活动」, "a 10.30 thing": something of its own, that stands nowhere
        var own9 = DpOther.Replace(typed, "${h}");
        var of = DpNamed(own9, all, false);
        foreach (var t in In(plain)) if (!of.Any(o => o.Name == t.Name) && of.Count < 3) of.Add(t);
        if (of.Count == 0 && told.Count == 0) of = DpNamed(own9, all, true);
        // 「那顿饭」, 「会要是拖一小时」: the one that was spoken of, when it can be called that
        else if (of.Count == 0 && DpNamed(own9, told, true) is { Count: > 0 } called) of = called;
        else if (of.Count == 0) of = DpNamed(own9, all, true) is [var short9] && !(told.Count == 1 && DpPoints.IsMatch(typed)) ? [short9] : [];
        // "is that before or after my exam": that is what was spoken of just before
        var named = of.Count > 0;
        // 「周四中午不是还有个会嘛那个几点完来着」, read as "when does the warden meeting end": the reading has found out which one "that" is
        var byReading = of.Count == 1 && In(plain) is [var read9] && read9.Name == of[0].Name && DpNamed(own9, all, false).Count == 0;
        if (!byReading && of.Count == 1 && told.Count is 1 or 2 && DpPoints.Match(typed) is { Success: true } points && points.Index < DpWhere(typed, of[0].Name) - points.Length - 1 && told[^1] is var that && that.Name != of[0].Name) of.Insert(0, that);
        if (of.Count == 0 && told.Count == 1) of = [told[0]];
        List<DateTime> DaysIn(string words) => AkDaysOf(words).Where(d => d >= today && (d - today).TotalDays <= 120).Distinct().OrderBy(d => d).Take(3).ToList() is { Count: > 0 } said9 ? said9
            : DpOrdinal.Match(words) is { Success: true } the && int.Parse(the.Groups["n"].Value, CultureInfo.InvariantCulture) is >= 1 and <= 28 and var n9 ? [new DateTime(today.Year, today.Month, n9) is var at9 && at9 < today ? at9.AddMonths(1) : at9] : [];
        (DateTime, DateTime)? SpanIn(string words, string typed9) => QdSpan(words, words.Any(SearchTerms.IsCjk)) ?? DpFromTo(words, today) ?? (DpBeforeNewYear.IsMatch(typed9) ? (today, new DateTime(today.Year, 12, 31)) : null);
        var days = DaysIn(spelled);
        // "can i do anything on fri morning", said on a Friday evening: the coming one
        if (days.Count == 1 && days[0] == today && WeekdaysIn(spelled).Any() && Regex.IsMatch(typed, @"\b(?:morning|afternoon)\b|早上|上午|下午", Loose)) days = [today.AddDays(7)];
        // 「元旦中午那顿饭」: of what is on that day
        if (days.Count > 0 && of.Count == 1 && DpNamed(own9, all, false).Count == 0 && !days.Contains(of[0].Day.Date)) (of, named) = ([], false);
        var span = SpanIn(spelled, typed);
        if (span is null && days.Count == 2 && Regex.IsMatch(spelled, @"\b(?:from|to|till|until|through|back)\b|\d\s*-\s*\d|到|至|回", Loose) && !Regex.IsMatch(spelled, @"\bor\b|还是|哪", Loose)) span = (days[0], days[1]);
        if (span is not null) days = days.Where(d => d < span.Value.Item1 || d > span.Value.Item2).ToList();
        // "the day after the dinner dont book me anything", read as "Am I free on 1 January?" (12-28)
        if (plain is { Length: > 0 } && FtAsksFree.IsMatch(plain) && !HourSaid.IsMatch(plain) && days.Count == 0 && span is null && DaysIn(OneSpelling.Of(plain, names)) is [var ofPlain9])
        {
            days = [ofPlain9];
            if (!of.Any(o => o.Day.Date == ofPlain9)) (of, named) = ([], false);
        }

        var daysSaid = days.Count > 0;
        // 「面试前一天空不空」 is about the day before it
        if (days.Count == 0 && span is null && DpBesideDay.Match(typed) is { Success: true } beside && DpNamed(beside.Groups["x"].Value, all, true) is [var by9, ..] && by9.Day != DateTime.MaxValue.Date && beside.Groups["w"].Value.ToLowerInvariant() is var w9)
            of = [by9];
        else if (days.Count == 0 && span is null)
        {
            // what the sentence leaves out was said before: "that day", 「闲的那天」, "and the emptiest one"
            var daysBefore = leans ? DaysIn(OneSpelling.Of(last.Said, names)) : [];
            if (leans && daysBefore.Count == 2 && (DpLighter.IsMatch(typed) || DpBusier.IsMatch(typed))) days = [DayFacts.Lighter(all, daysBefore[0], daysBefore[1], DpLighter.IsMatch(typed))];
            else if (leans && (DpThatDay.IsMatch(typed) || DpHalfOnly.IsMatch(typed)) && DaysIn(last.Answer) is { Count: > 0 } told9 && (told9.Count == 1 || daysBefore.Count == 2)) days = [told9.Count == 1 ? told9[0] : told9.MinBy(d => last.Answer.IndexOf(zh ? $"{d.Month}月{d.Day}日" : d.ToString("d MMM", CultureInfo.InvariantCulture), StringComparison.Ordinal) is >= 0 and var at9 ? at9 : int.MaxValue)];
            // "could i do the quiz on that", behind the days on which nothing is
            else if (leans && of is [{ Task: true }] && DpOnThat.IsMatch(typed) && DaysIn(last.Answer) is { Count: > 0 } those) days = those;
            else if (leans && of.Count == 0 && DpBedTill.IsMatch(typed) && DaysIn(last.Answer) is [var bedDay]) days = [bedDay];
            else if (plain is not null && of.Count == 0) (days, span) = (DaysIn(OneSpelling.Of(plain, names)), SpanIn(plain, plain));
            if (days.Count == 0 && span is null && leans && (DpLeansOn.IsMatch(typed) && (of.Count == 0 || told.Count != 1) || DpBack.IsMatch(typed))) (days, span) = (daysBefore, SpanIn(OneSpelling.Of(last.Said, names), last.Said));
            if (span is not null) days = [];
        }

        var lengths = SaidInFull.LengthsOf(spelled).Where(l => l is > 0 and < 1440).Distinct().ToList();
        var ready = DpReady.Match(typed) is { Success: true } r ? SaidInFull.LengthsOf(r.Groups["l"].Value).FirstOrDefault() : 0;
        var before = leans ? SaidInFull.LengthsOf(OneSpelling.Of(last.Said, names)).Where(l => l is > 0 and < 720).ToList() : [];
        // 「看牙医路上要四十分钟，几点出门」, then 「那我几点起，洗漱要半小时」
        if (ready > 0 && lengths.All(l => l == ready)) lengths.InsertRange(0, before.Where(l => l < 300));
        // an hour whose half was not said is the one that comes after the thing it is said of
        var from = (of.FirstOrDefault(o => o.Timed) ?? told.FirstOrDefault(o => o.Timed))?.Start;
        // "am i free on september 5 at 7 pm", then "also at 8": in the evening as well (12-28)
        var askedBefore = NwReader && _talkSoFar is [.., { } prior] && _turnNo - prior.Turn <= 1 && typed.Length <= 40 && DpAsWell.IsMatch(typed) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(OneSpelling.Of(prior.Said, names), today), today)) is [{ Start: { } start8 }] ? At(start8) : null;
        var hours = IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(spelled, today), today)).SelectMany(t => new[] { (At: t.Start, t.AmPmUnclear), (At: t.EndAssumed ? null : t.End, t.AmPmUnclear) }).Where(t => t.At is not null).Select(t => (At: At(t.At!), t.AmPmUnclear)).Where(t => t.At is not null)
            .Select(t => t.At!.Value is var h && h.Hour is > 0 and < 12 && !Regex.IsMatch(typed, @"\d\s*am\b|\b0\d[:.]|凌晨|早上|上午|早", Loose) && (h.Hour < 7 || from is { } f && f.Hour >= 12 && h < f || askedBefore is { Hour: >= 12 }) && !(DpReady.IsMatch(typed) || DpSleeps.IsMatch(typed)) ? h.AddHours(12) : t.At!.Value).Distinct().Take(3).ToList();
        if (hours.Count == 0 && DpTill.Match(typed) is { Success: true } till && int.Parse(till.Groups["h"].Value, CultureInfo.InvariantCulture) is > 0 and <= 23 and var th)
            hours = [new TimeOnly(th < 7 && !DpSleeps.IsMatch(typed) || (from is { Hour: >= 12 } || askedBefore is { Hour: >= 12 }) && th < 12 && !DpSleeps.IsMatch(typed) ? th + 12 : th, till.Groups["m"].Success ? int.Parse(till.Groups["m"].Value, CultureInfo.InvariantCulture) : 0)];
        // 「六点的饭还赶得上不」, 「七点能吃上饭不」
        if (hours.Count == 0) hours = [.. DpHourZh.Matches(typed).Select(m => (H: SpokenTimes.NumberIn(m.Groups["h"].Value), M: m.Groups["m"].Value is var part && part.Length == 0 ? 0 : part.StartsWith('半') ? 30 : part.StartsWith("一刻", StringComparison.Ordinal) ? 15 : part.StartsWith("三刻", StringComparison.Ordinal) ? 45 : SpokenTimes.NumberIn(part.TrimEnd('分')) ?? 0, Part: m.Groups["p"].Value))
            .Where(x => x.H is > 0 and < 25 && x.M is >= 0 and < 60).Select(x => new TimeOnly((x.H!.Value < 12 && (x.Part is "下午" or "晚上" or "今晚" or "明晚" or "傍晚" || x.Part.Length == 0 && !DpSleeps.IsMatch(typed) && (x.H < 7 || from is { Hour: >= 12 } f2 && x.H < f2.Hour || askedBefore is { Hour: >= 12 })) ? x.H.Value + 12 : x.H.Value) % 24, x.M)).Distinct().Take(3)];
        if (hours.Count == 0 && BareHourIn(typed) is { } bare && SaidClock(bare) is var (bh, bm) && bh is > 0 and < 24 && Regex.IsMatch(typed, @"\b(?:at|by|till|until|before|around)\s+(?:like\s+)?\d", Loose)) hours = [new TimeOnly(bh < 7 || (from is { Hour: >= 12 } || askedBefore is { Hour: >= 12 }) && bh < 12 && !Regex.IsMatch(typed, @"\b(?:sleep|wake|up|bed)\b", Loose) ? (bh + 12) % 24 : bh, bm)];
        var words = plain is null || plain.Equals(typed, StringComparison.OrdinalIgnoreCase) ? typed : typed + "\n" + plain;
        static string Short(IEnumerable<DayFacts.Thing> l) => string.Join(", ", l.Select(t => t.Name));
        // 「那两点半出门够了吧」, of a meeting at three in the afternoon: that is no hour of the night
        if (hours is [{ Hour: < 12 and > 0 } goes9] && DpGoes.IsMatch(typed) && !Regex.IsMatch(typed, @"早|上午|凌晨|睡|起|\d\s*am\b|\b(?:sleep|asleep|wake|up|bed|crash)\b", Loose) && from is { } starts9 && goes9.AddHours(12) is var later9 && later9 < starts9 && (starts9 - later9).TotalHours < 5) hours = [later9];
        Log?.Invoke($"day asked: of {Short(of)}{(named ? string.Empty : " (spoken of)")}; told {Short(told)}; days {string.Join(", ", days.Select(d => d.ToString("d MMM", CultureInfo.InvariantCulture)))}{(span is var (s1, s2) ? $" {s1:d.M.}–{s2:d.M.}" : string.Empty)}; hours {string.Join(", ", hours)}; lengths {string.Join(", ", lengths)}{(ready > 0 ? $" ready {ready}" : string.Empty)}{(before.Count > 0 ? $" before {string.Join(", ", before)}" : string.Empty)}");
        return (new DayFacts.Asked(words, all, of, told, days, span, lengths, hours, FrameClock(), zh, ready, leans ? last.Said : string.Empty, before, named, !daysSaid && days.Count > 0), names);
    }

    private static readonly Regex
        DpHourZh = new(@"(?<p>下午|晚上|今晚|明晚|傍晚|上午|早上|中午|凌晨)?(?<h>\d{1,2}|[二两三四五六七八九十]{1,3}|(?<=上午|下午|晚上|中午|凌晨|早上|到|在|^|[，,。 ])一)点(?!点)(?<m>半|[一三]刻|[零〇一二三四五六七八九十]{1,3}分?|\d{1,2}分?)?(?!钟头|个|头)", Loose),
        DpOnThat = new(@"\bon\s+(?:that|those|one\s+of\s+(?:them|those))\W*$|[那这][天几]", Loose),
        DpBedTill = new(@"\b(?:sleep|stay\s+in\s+bed|lie\s+in|in\s+bed)\s+(?:till|til|until)\b|睡到", Loose),
        DpOther = new(@"(?<h>(?:\d{1,2}|[一二两三四五六七八九十]{1,2})点(?:半|[一二三]刻|[零一二三四五六七八九十\d]{1,3}分?)?|\d{1,2}[:：]\d\d)的[^，,。？?！!吗么]{1,10}|(?<h>\b\d{1,2}[:.]\d\d|\b\d{1,2}\s*(?:am|pm))\s+(?:thing|one|event|talk|party|flight|train|bus|movie|film|dinner|lunch|class)\b", Loose),
        DpOrdinal = new(@"\bthe\s+(?<n>\d{1,2})(?:st|nd|rd|th)\b", Loose),
        DpHalfOnly = new(@"\b(?:my|the)\s+(?:morning|afternoon|evening|night)\b|^\W*(?:那|这)?(?:上午|早上|下午|晚上)", Loose),
        DpBack = new(@"\bback\s+in\s+time\b|\bcoming\s+back\b|赶得?回来|来得及回", Loose),
        DpTill = new(@"\b(?:at|by|till|til|until|before|around|to|from)\s+(?:like\s+|about\s+)?(?<h>\d{1,2})(?:[:.](?<m>[0-5]\d))?(?![\d:.%])(?!\s*(?:%|days?|hours?|h\b|hrs?|mins?|minutes?|weeks?|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec|st\b|nd\b|rd\b|th\b|-))", Loose),
        DpSleeps = new(@"\b(?:sleep|asleep|wake|up|bed|crash|leave|set\s+off)\b|睡|起床?|出门|出发", Loose);

    /// <summary>Where the thing is named in the sentence.</summary>
    private static int DpWhere(string said, string name)
    {
        var at = Regex.Matches(name, name.Any(SearchTerms.IsCjk) ? @"\p{L}{2}" : @"[A-Za-z]{3,}").Select(m => said.IndexOf(m.Value, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(said.Length).Min();
        return at;
    }

    private static readonly Regex DpFromToEn = new(@"\b(?<a>\d{1,2})\s*(?:st|nd|rd|th)?\s*(?:-|–|to|till|until)\s*(?<b>\d{1,2})\s*(?:st|nd|rd|th)?\s+(?:of\s+)?(?<m>jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b|\b(?<m>jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+(?<a>\d{1,2})\s*(?:-|–|to|till)\s*(?<b>\d{1,2})\b|(?<m>\d{1,2})\s*月\s*(?<a>\d{1,2})\s*[号日]?\s*(?:-|–|~|到|至)\s*(?<b>\d{1,2})\s*[号日]", Loose);

    /// <summary>"2-5 jan", 「1月2号到5号」.</summary>
    private static (DateTime, DateTime)? DpFromTo(string words, DateTime today)
    {
        if (DpFromToEn.Match(words) is not { Success: true } m) return null;
        var month = int.TryParse(m.Groups["m"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : "janfebmaraprmayjunjulaugsepoctnovdec".IndexOf(m.Groups["m"].Value.ToLowerInvariant(), StringComparison.Ordinal) / 3 + 1;
        var (a, b) = (int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture));
        if (month is < 1 or > 12 || a < 1 || b <= a || b > DateTime.DaysInMonth(today.Year, month)) return null;
        var year = new DateTime(today.Year, month, b) < today ? today.Year + 1 : today.Year;
        return (new DateTime(year, month, a), new DateTime(year, month, b));
    }

    /// <summary>
    /// The sentence worked out from the calendar that answers the question. Null when nothing can be worked out, when the model names none, and when it names what the older answers tell.
    /// One sentence that the words ask for is given without a model (<paramref name="only"/>: nothing else is).
    /// </summary>
    private async Task<(string Text, double Sure, bool Clear)?> DpPickAsync(string typed, string? plain, int turn, string why, CancellationToken ct, bool only = false, bool free = false, bool model = false)
    {
        if (!NwReader || typed.Length is < 3 or > 200 || typed.Contains('\n') || PromptLanguage.A("zh", "en", "ms") == "ms") return null;
        var (asked, _) = await DpAskedAsync(typed, plain, turn, ct).ConfigureAwait(false);
        _dpNamed = asked.Named;
        // what waits is not in the calendar yet, and an answer that names it says so (12-29: "on Wed there is \"group photo\"", with its card not confirmed)
        string Told(string text) => asked.All.Where(a => a.Waits && !asked.All.Any(o => !o.Waits && o.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase)) && text.Contains(asked.Zh ? $"「{a.Name}」" : $"\"{a.Name}\"", StringComparison.OrdinalIgnoreCase)).Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } open ? text + "\n" + FrameMessages.T66Waiting(open) : text;
        // before it is read: "eh tmr lab what time ah" with no lab there, 「它那个几点能弄完」 with two things told just before
        // "is there anything after the midterm besides the final": a part of the course that is not in the calendar
        if (only && DpOfCourse.Matches(typed).Any(m => !asked.All.Any(o => o.Name.Contains(m.Value, StringComparison.OrdinalIgnoreCase) || DpSameKind(m.Value, o.Name)))) return null;
        if (only && !asked.Named && (asked.Lengths.Count == 0 && DpWhatTime.IsMatch(typed) && DpUnknown(typed) || asked.Told.Count > 1 && Regex.IsMatch(typed, @"它|那个|这个|(?<!\b(?:any|all|some|most|half|rest)\s+of\s)\b(?:it|that\s+one|this\s+one)\b", Loose))) return null;
        // "that's free right", of three o'clock on Thursday: the hour stands in the reading alone, and it is looked up as it was asked (12-28)
        if (plain is { Length: > 0 } && FtAsksFree.IsMatch(plain) && asked.Hours.Count == 0 && (HourSaid.Matches(plain).Count == 1 || HourSaid.IsMatch(plain) && AkDaysOf(OneSpelling.Of(plain)) is [var hours9, ..] && !(asked.Days.Count > 0 ? asked.Days.Any(d => d.Date == hours9.Date) : asked.Of.Any(o => o.Day.Date == hours9.Date)))) return null;
        // "am I free then", with a change to that day waiting: that thing itself is no hindrance, and the calendar tells both
        if ((FwAsksFree.IsMatch(typed.Trim()) || plain is { Length: > 0 } && FtAsksFree.IsMatch(plain)) && AkDaysOf(OneSpelling.Of(typed)).Count == 0 && _cardShown is { } shown9 && turn - shown9.Turn <= 1 && Gate.Get(shown9.Id) is { Status: Contracts.ProposalStatus.Pending }) return null;
        var facts = DayFacts.Of(asked);
        // asked whether a stretch is free, only what says so is an answer; asked when a thing is, where an hour is free is none (12-28)
        if ((plain is { Length: > 0 } && FtAsksFree.IsMatch(plain) || FwAsksFree.IsMatch(typed.Trim()) && !Regex.IsMatch(typed, @"[前后]一?天|第二天|\bday\s+(?:before|after)\b", Loose)) && facts.Where(f => f.Kind is "free" or "fit" or "hour" or "half").ToList() is { Count: > 0 } ofFree) facts = [.. ofFree.Select(f => ofFree.Count == 1 && asked.Days.Count < 2 ? f with { Clear = true } : f)];
        else if (plain is { Length: > 0 } && FtAsksWhen.IsMatch(plain) || DpAsksDue.IsMatch(typed)) facts = [.. facts.Where(f => f.Kind is not ("free" or "fit" or "half"))];
        if (facts.Count == 0) return null;
        var clear = facts.Where(f => f.Clear && (!only || f.Kind switch
        {
            "leave" when asked.Lengths.Count > 0 && _turnNo > 0 => true, "pair" => asked.Hours.Count == 0 && asked.Days.Count == 0 && asked.Lengths.Count > 0 || asked.Hours.Count == 0 && asked.Days.Count == 0 && asked.Of.Concat(asked.Told).Any(t => t.Task) && !asked.Named, "ends" => false, "leave" => asked.Ready > 0 || asked.Hours.Count > 0, "extreme" => asked.Days.Count == 1, _ => true,
        })).ToList();
        if (clear.Count > 0) Log?.Invoke($"day facts: {why}, clear: " + string.Join(" | ", clear.Select(f => $"{f.Kind}: {f.Text}")));
        if (clear is [var one]) return (Told(one.Text), 1, true);
        if (only || clear.Count == 0 && (free || !model && !DpSaysMore(typed, asked.Of.Select(o => o.Name)))) return null;
        if (!CanAskSmall) return clear.Count > 0 ? (Told(clear[0].Text), 1, true) : null;
        if (facts.All(f => f.Kind is "list" or "when") && !(model && facts.Count > 0)) { Log?.Invoke($"day pick: {why}: nothing worked out"); return null; }
        var zh = asked.Zh;
        var question = plain is null || plain.Trim('?', '？', '.', '。').Equals(typed.Trim('?', '？', '.', '。'), StringComparison.OrdinalIgnoreCase) ? typed : typed + (zh ? $"（意思是：{plain}）" : $" (meaning: {plain})");
        var raw = await SmallAsync("day pick", zh ? PlanFacts.AskZh : PlanFacts.AskEn, PlanFacts.User([.. facts.Select(f => f.Text)], question, zh), PlanFacts.Form(facts.Count) with { TellsShare = true }, ct, TimeSpan.FromSeconds(15), counts: false).ConfigureAwait(false);
        var picked = GuideLine.Of(raw, facts.Count);
        Log?.Invoke($"day facts: {why}: " + string.Join(" | ", facts.Select((f, i) => $"{i + 1} {f.Kind}{(f.Clear ? "!" : string.Empty)}: {f.Text}")));
        if (picked is not var (n, sure) || n == 0) { Log?.Invoke($"day pick: none of {facts.Count}"); return null; }
        var its = facts[n - 1];
        Log?.Invoke($"day pick: {n} ({its.Kind}, {sure.ToString("0.00", CultureInfo.InvariantCulture)}): {its.Text}");
        var small = OnDevice.Reasoning(Models) is { } reasons && OnDevice.IsUnder(reasons, 3);
        // named out of those the words ask for; else only when the model is sure, a little less so where it would have made up the answer itself
        var from = its.Clear ? 0.2 : model ? small ? 0.3 : 0.35 : small ? DayFacts.SureSmall : DayFacts.Sure;
        return its.Kind is "list" or "when" && !model || sure < from ? null : (Told(its.Text), sure, its.Clear);
    }

    // 「实验报告哪天交」 asks for its last day, and not for free time until then (12-28)
    private static readonly Regex DpAsksDue = new(@"(?:哪一?[天日]|几[号日]|什么时候|啥时候)(?:要|得|该|需要)?(?:交|截止|到期|还(?!有)|考试?(?!虑))(?!.{0,6}(?:好|合适|方便))|\bwhen\b[^?]{0,40}\b(?:due|handed\s+in)\b", Loose);

    /// <summary>What the calendar says to a question before it is read: only where its words ask for just one thing, and it names what it is about.</summary>
    private string? _dpWhole;

    /// <summary>The question names a thing of the calendar itself.</summary>
    private bool _dpNamed;

    // an order, a text, something to be put down: not a question about what is there
    // what a mark comes to is the course plan's
    private static readonly Regex DpMarks = new(@"\b(?:marks?|points?|percent|penalt\w*|lose|deduct\w*|worth|weigh\w*|counts?\s+(?:for|towards?))\b|%|扣(?![掉除])|几分(?!钟)|多少分(?!钟)|占|权重|分数|百分", Loose);

    // "and ask if he's free in the morning" goes into a message
    private static readonly Regex DpTexts = new(@"^\W*(?:(?:please|pls|can\s+(?:yo)?u|could\s+(?:yo)?u|hey|ok(?:ay)?|and|then|also|so|just|oh)[,\s]+)*(?:text|tell|msg|message|write|send|reply|ask|say|e-?mail|mention|let\s+(?:him|her|them|everyone))\b|^\W*(?:那|就|再|然后|请|麻烦|顺便|也|还有|[，,\s])*(?:帮我?|给我|替我)?(?:问|跟|给|告诉|回复?|发|写|说|叫|让)(?:一?[下声]|问)?(?:他|她|它|大家|老师|妈|爸|组|同学|群|室友|朋友|[一-龥]{1,3}[：:])", Loose);

    private static readonly Regex DpOrders = new(@"^\W*(?:(?:please|pls|can\s+(?:yo)?u|could\s+(?:yo)?u|hey|ok(?:ay)?|and|then|also|so|just)[,\s]+)*(?:add|put|move|shift|remind|cancel|delete|remove|change|make|book|set|schedule|text|tell|msg|message|write|send|reply|ask|note|save|call|rename|push|bring|swap|reschedule|plan|draft|email|mark|drop|undo|block|stick|pencil|show|list|open|explain|summari\w+)\b"
        + @"|^\W*(?:那|就|再|然后|请|麻烦)*(?:帮我?|给我|替我)?(?:加|添|记|放|排|写|发|回|删|取消|改|挪|移|推|提前|推迟|提醒|跟|给|告诉|问|叫|撤|存|保存|新建|新增|设|标|订|约)|(?<!哪会儿|时候|几点|哪天|怎么|怎样)(?:能不能|能|可以|可不可以).{0,8}(?:[短长早晚](?:一?[点些]|一下|半|[一二两\d])|提前|推迟|延长|缩短|换|改|挪)|\b(?:can|could)\s+(?:we|it|i|u|you|this|that)\b.*\b(?:shorter|longer|earlier|later|moved?|shift(?:ed)?|push(?:ed)?)\b|\b(?:starts?|begins?|ends?|finish(?:es)?|runs?)\s+(?:half\s+an?|an?|one|two|three|\d+)\s*(?:hours?|hrs?|h|mins?|minutes?)\s+(?:earlier|later|longer|shorter)\b|帮我|提醒我|发给|写给|改到|挪到|推到|换到|改成|挪去", Loose),
        DpGoes = new(@"\b(?:leave|leaving|set\s+(?:off|out)|head\s+(?:out|off))\b|出门|出发|动身", Loose),
        DpIf = new(@"\b(?:if|what\s+if|might|gonna|in\s+case)\b|要是|如果|万一|假如|会不会", Loose);

    private async Task<string?> DpWholeAsync(string typed, CancellationToken ct)
    {
        if (typed.Trim().Length < (typed.Any(SearchTerms.IsCjk) ? 3 : 5) || typed.Length > 170 || DpMarks.IsMatch(typed) || DpTexts.IsMatch(typed) || typed.Contains('\n') || !DpAsks.IsMatch(DpPolite.Replace(typed, string.Empty)) || (DpOrders.IsMatch(typed) || DpChanges.IsMatch(typed)) && !DpIf.IsMatch(typed) || DpLeaves.IsMatch(typed) || WantsATextNow(typed) || OwnTongue(typed) is { Length: > 0 } own && AnswerLanguage.IsMalaySaid(own)) return null;
        if (_sbSure == _sentenceFrom) return null;   // SaidBehind.cs
        using var answerIn = PromptLanguage.AnswerIn(AnswerLanguage.Of(typed), typed);
        return await DpPickAsync(typed, null, _turnNo + 1, "before it is read", ct, only: true).ConfigureAwait(false) is { Clear: true } its ? its.Text : null;
    }

    // before anything is read, only what asks by its own form: 「协议拖到1号吧」, 「项目那个会老是拖堂 写成半个小时吧」, "bus pass can wait till 12 feb, also …" are orders (12-28)
    private static readonly Regex DpAsks = new(@"[?？]|(?:^|[,，.;。；!！]\s*|\b(?:so|and|or|but|then|cool|ok(?:ay)?|right|hmm+|wait|well|actually|also|lol|hey|hi)\s+)(?:is|are|am|do|does|did|can|could|will|would|should|any|anything|enough|if|has|have)\b|\b(?:what|when|which|how|where|who)(?:['’]?s)?\b|\bfind\s+me\b|\bright\W*$|\b(?:pick|choose)\b(?!\s+(?:up|him|her|them|me|my|it)\b)"
        + @"|吗|[么嘛呢]\W*$|[没不]\W*$|没有\W*$|(\p{L})不\1|是不是|有没有|什么|啥|(?<![过这好前头十])几|哪|多[久少远晚早]|怎|谁|(?:够|空|行|可以|来得及|赶[得不]上)了?吧|(?<!(?:的话|如果|要是|中间|还有|还剩|一共).*)(?:对|是这样|没错)(?:吧|吗|不对|么)\W*$|挑|选一|只想|来得及|赶得上|会不会|能不能|(?:能|可以|行|够)[^，,。]{0,10}[咯啰喽]\W*$", Loose);

    // "lab got pushed to wednesday ok?": that asks nothing
    private static readonly Regex DpPolite = new(@"(?:[,，\s]*(?:\b(?:ok(?:ay)?|please|pls|plz|thanks?|thx|ty)\b|好吗|好不好|行吗|行不行|可以吗|麻烦(?:你)?了?|谢谢(?:了|你|啦)?))+\W*$", Loose),
        DpChanges = new(@"\bput\s+(?:it|that|this|them)\b|(?:几点|哪天|什么时候|啥时候)\S{0,4}都(?:行|可以|好|成|没问题)|\bany\s*time\s+(?:is\s+|works?|will\s+do)|\b(?:got|was|were|is|are|been|being|gets?)\s+(?:\w+\s+)?(?:pushed|moved|postponed|shifted|cancell?ed|rescheduled|swapped|scrapped)\b|\b(?:make|making)\s+(?:it|that|this)\b|\b(?:also|and|plus|then)\s+(?:add|make|put|move|remind|push|cancel|delete|change|set|book)\b|\bonly\s+\d+\s*(?:min|hour|hr)|写成|改成|延后|推后|划掉|划去|去掉|不开了|取消了|往[后前](?:推|挪|移|拖|\S{0,3}(?:刻|钟|小时|天))|[拖移挪]到|缩[到成短]|[叫喊]我|别忘了|麻烦(?:你|了)|[晚早]\S{0,8}(?:小时|分钟|刻钟|个钟)开始|会拖堂", Loose);

    // what the reader hears better, or another part of the program answers: general knowledge, orders and news beside the question, what others do, whether two things overlap, what is told of in the course plan (12-28)
    private static readonly Regex DpAsWell = new(@"^\W*(?:and|also|or|plus|then|what\s+about|how\s+about|same)\b|^\W*(?:那|还有|或者|再)|呢\W*$", Loose),
        DpLeaves = new(@"\b(?:an?|one|two|three|half\s+an|\d+)\s+(?:hours?|hrs?|minutes?|mins?)\s+(?:later|earlier)\b|\bis\s*n['’]?t\s+where\b|\binstead\W*(?:$|[.;,])|\b(?:handed|submitted|sent|turned\s+in|done\s+(?:with|handing))\b.*[,;.]\s*\w|(?:交|寄|还|做完|写完|弄完|搞定|做好|写好)了[，,。！!；;]|\bcosts?\b|\bpenalt\w*\b|\blose\s+(?:marks?|points?)\b|扣(?:多少|几)?分|扣多少|\b(?:is|was|are)\s+(?:it|that|this|they)\s+(?:done|finished|ticked|complete)\b|做完了?(?:吗|没)|完成了?(?:吗|没)|\bis\s+it\s+(?:ok(?:ay)?|good|bad|safe|healthy|normal|weird|worth|rude)\b|\b(?:can|could)\s+(?:yo)?u\s+(?:also\s+)?(?:add|put|make|move|set|book|schedule|remind|push|change|cancel|delete)\b|\bnvm\b|\bnever\s*mind\b|\b(?:clash|overlap|conflict)\w*(?!.*\d)(?<!\d.*)|\bwho\s+knows\b|\b(?:do|will|did)\s+(?:they|he|she)\b|\b(?:is|does)\s+(?:he|she)\b|\blet['’]?s\s+(?:call|make|say|do|go)\b|\bcall\s+it\b"
        + @"|\b(?:straight|right)\s+after\b(?!\s+that\s*\?)|\bdoes\s+that\s+leave\b|\bdamage\b|\bi\s+(?:wo|ca)n['’]?t\b|\bdo\s+(?:that|it|this|so)\b\W*(?:(?:please|pls|plz|for\s+me|ok(?:ay)?|now|thanks?|thx)\W*)*$|\b(?:until|till|by|before)\b[^,.?!]{2,30}\blatest\b(?!\s*\?)|\bwhat\s+(?:can|could|should|shall)\s+i\s+(?:do|get\s+done|work\s+on|start)\b"
        + @"|改(?:到|成|在|去)?[^，,。？?不]{1,8}了(?=[，,。；])|能?(?:干|做)(?:点|些)(?:啥|什么)|能(?:干|做)(?:啥|什么)|[吗么嘛？?不][，,。？?\s]*(?:还有|另外|顺便)[^，,。]{0,14}(?:哪|几|什么|吗|怎)|(?:冲突|撞|重叠)(?!.*(?:\d|点))(?<!(?:\d|点).*)|对了|顺便|另外|不要了|不去了|去不了|不上了|不来了|就行[，, ]|算了|不是(?:还)?有个?|还有个|还是.{0,8}(?:小时|节课|分钟|个钟)|几点(?:要|得|该|之前|以前)(?:要|得)?到\W*$|^\W*(?:那|所以)?(?:上|打|考|讲|开)到几点", Loose),
        DpWhatTime = new(@"\bwhat\s+time\b|\bwhen\b|几点|什么时候|啥时候|多久|\bhow\s+long\b", Loose),
        DpPlain = new(@"\b(?:eh|ah|lah|leh|hor|the|my|is|are|do|does|did|i|me|we|have|has|got|to|at|on|for|of|in|a|an|and|so|then|ok|okay|again|what|whats|time|when|whens|which|how|long|day|days|today|tomorrow|tmr|tmrw|tonight|this|next|week|weekend|morning|afternoon|evening|night|mon|tue|tues|wed|thu|thur|thurs|fri|sat|sun|(?:mon|tues|wednes|thurs|fri|satur|sun)day|free|start|starts|begin|begins|end|ends|finish|finishes|done|until|till|first|last|earliest|latest|thing|things|anything|something|everything|it|that|there|be|will|can|could|would|should|need|leave|out|up|get|go|home|back|from|between|before|after|by|or|if|just|only|still|else|other|much|many|hours?|minutes?|mins?|early|late|later|earlier|busy|most|least|best|gap|slot|spot|fit|squeeze|find|sleep|wake|lie|bed|please|pls|btw|hey|hi|well|hmm+|um+|actually|right|now|soon|about|around|with|without|not|no|yes)\b"
            + @"|今天|明天|后天|大后天|昨天|今晚|明晚|这周|下周|本周|周末|周[一二三四五六日天]|星期[一二三四五六日天]|礼拜[一二三四五六日天]|\d+\s*[月号日]|早上|上午|中午|下午|傍晚|晚上|夜里|几点|什么时候|啥时候|多久|多长|时间|时候|有没有|是不是|能不能|可以|开始|结束|出门|回家|睡觉|起床|最早|最晚|第一|最后|一个|几个|哪天|哪个|什么|安排|有空|空闲|空档|还有|那天|这天|当天|之前|之后|以前|以后|前面|后面|中间|我|的|了|在|是|有|要|得|能|会|到|从|就|都|也|再|还|那|这|个|件|事|吗|呢|啊|吧|嘛|么|呀|哦|来着|大概|应该|[一二两三四五六七八九十]|[点半刻分]|完|好|下|上|去|来", Loose);

    private static readonly Regex DpOfCourse = new(@"\b(?:mid-?\s?terms?|quiz(?:zes)?|assignments?|finals?|exams?|tests?|coursework|projects?)\b|期中|期末|小测|测验|作业|考试|大作业", Loose);

    /// <summary>「期末」 of 「ABC221 期末考试」, "the exam" of "Statistics final".</summary>
    private static bool DpSameKind(string word, string name) => word.TrimEnd('s') is { Length: > 2 } stem && name.Contains(stem, StringComparison.OrdinalIgnoreCase)
        || Regex.IsMatch(word, "^(?:exams?|tests?|finals?|考试)$", Loose) && Regex.IsMatch(name, @"\b(?:exam|test|final|quiz|mid-?\s?term)|考", Loose);

    /// <summary>"eh tmr lab what time ah", with no lab in the calendar: it is asked of a thing that is not known here.</summary>
    private static bool DpUnknown(string typed) => DpPlain.Replace(OneSpelling.Of(typed), " ") is var left && (left.Any(SearchTerms.IsCjk) ? left.Count(SearchTerms.IsCjk) >= 2 : left.Count(char.IsLetter) >= 3);

    private static bool WantsATextNow(string typed) => WorkNow.WantsText(typed) || WorkNow.WritesFewWords(typed);

    /// <summary>A bare list, or one entry, given to a question that asks more: the sentence that answers it goes in front.</summary>
    private async Task<ChatReply> DpAboveAsync(string typed, ChatReply reply, CancellationToken ct)
    {
        if (_dpAt == _turnNo || _elAsked == _sentenceFrom || _turnNo != _sentenceFrom || _atOnce.Count > 0 || CurrentFrame is { Waiting: not "none" } || !reply.ByProgram || !DpBare.IsMatch(reply.Answer) || typed.Contains('\n')) return reply;
        var spoken = InWhatTongue(OwnWords(OwnTongue(typed)));
        using var answerIn = PromptLanguage.AnswerIn(AnswerLanguage.Of(spoken), spoken);
        // "nothing in your calendar, so you are free" is an answer: only what the words ask for by themselves goes in front of it
        var free = DpSaysFree.IsMatch(reply.Answer) && !reply.Answer.Contains("\n- ", StringComparison.Ordinal);
        if (await DpPickAsync(typed, _dpRead, _turnNo, "a bare list", ct, free: free).ConfigureAwait(false) is not { } its) return reply;
        _dpAt = _turnNo;
        // "the physio still 4 ah", read as "When is Physio?": its line is the answer, and where an hour is free is none; asked whether a stretch is free, two things and which comes first are none (12-28)
        if (_dpRead is { Length: > 0 } asks9 && (FtAsksWhen.Match(asks9) is { Success: true } of9 && !its.Text.Contains(of9.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) || FtAsksFree.IsMatch(asks9) && !Regex.IsMatch(its.Text, @"\bfree\b|\bfits?\b|\bnothing\b|空|没有安排|放得下", Loose))) { _dpAt = -9; return reply; }
        // a sentence the words ask for says it all; else the list stays below it, when it was not told just before
        var again = _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 2 && reply.Answer.Split('\n').Where(l => l.StartsWith("- ", StringComparison.Ordinal)).ToList() is { Count: > 0 } lines && lines.All(l => _talkSoFar[^1].Answer.Contains(l.Trim(), StringComparison.Ordinal));
        return reply with { Answer = its.Clear || again || Regex.IsMatch(reply.Answer, @"^(?:That is this one|是这一条)") && !reply.Answer.Contains('\n') ? its.Text : its.Text + "\n" + reply.Answer };
    }

    private static readonly Regex DpDotted = new(@"(?<![\d.])(?<h>\d{1,2})\.(?<m>[0-5]\d)(?![\d.%])", Loose);

    private static readonly Regex DpSaysFree = new(@"so you are free|，有空。", Loose);

    /// <summary>Before a model answers from the lines of the calendar in its own words.</summary>
    private async Task<ChatReply?> DpInsteadAsync(string typed, string plain, CancellationToken ct)
    {
        if (CurrentFrame is { Waiting: not "none" } || await DpPickAsync(typed, plain, _turnNo, "a model would have answered", ct, model: true).ConfigureAwait(false) is not { } its) return null;
        _dpAt = _turnNo;
        return Program(plain, FrameReply(its.Text), "day-facts");
    }
}
