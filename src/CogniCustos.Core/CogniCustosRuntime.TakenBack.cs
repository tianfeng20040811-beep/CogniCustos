using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27, from twelve packs of practice talks read sentence by sentence: "undo that" while the change only waits was answered "I can't do this", "leave it where it was" and 「还是中午」 went to a model,
// "ok no keep it" of a card just ignored got "nothing was changed", and of two things moved by one sentence both went back though one was named.
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        TbStaysEn = new(@"\b(?:leave|leaving|keep|keeping|stays?|stick(?:ing)?\s+(?:with|to))\b|\bback\s+to\b|\bafter\s+all\b", Loose),
        TbStaysZh = new(@"还是|照旧|照原|保持|别动|不动|留在|留着|[不别][换改挪调移]", Loose),
        TbOneSide = new(@"(?:结束|开始|时间|钟点|几点|地点|地方|日子|日期|教室|房间)[^，,。]{0,3}(?:还是|照旧|照原|保持|不变|不动|一样|别动|别改|不改)|\b(?:the\s+)?(?:end|start|time|place|room|venue|day|date|hours?)\b[^,.;]{0,10}\b(?:stays?|the\s+same|unchanged|as\s+(?:it\s+)?(?:is|was))\b|\b(?:same|keep\s+the)\s+(?:end|start|time|place|room|venue|day|date|hours?)\b", Loose),
        TbAsItWas = new(@"\b(?:where|as|how|the\s+way|like)\s+(?:it|they)\s+(?:was|were)\b|原来|原样|原先|照旧|照原", Loose),
        TbKeepIt = new(@"^\W*(?:(?:ok(?:ay)?|no|nah|wait|actually|hmm+|well|oh|sorry|please|pls|then|yeah)[,.!\s]+)*(?:(?:keep|leave|put)\s+(?:it|that|them)(?:\s+(?:in|back|there|after\s+all|then|pls|please))*|undo(?:\s+(?:that|it|the\s+last\s+change))?|i\s+(?:do\s+)?want\s+it(?:\s+back)?)\W*$"
            + @"|^\W*(?:(?:啊|不|等等|等下|那|还是|算了|嗯|好|好吧|别|哎|唉)[，,\s]*)*(?:留着|留下|别删|别忽略|放回去|放回来|还要|撤销(?:刚才的改动)?|撤回|加回去|加回来)(?:吧|了|它|啦)*\W*$", Loose),
        TbDropped = new("\"(?<n>[^\"]{2,60})\" (?:was ignored|telah diabaikan)|已忽略「(?<n>[^」]{2,40})」", RegexOptions.CultureInvariant),
        TbForgets = new(@"^\W*(?:(?:no|nah|ok(?:ay)?|oh|wait|actually|hmm+)[,.!\s]+)*(?:forget\s+(?:about\s+)?(?:it|that)|never\s*mind|nvm|scrap\s+(?:it|that))\b|^\W*(?:(?:那|唉|哎|还是|不|啊)[，,\s]*)*(?:算了|不用了|不加了|别加了|不弄了|不记了)", Loose),
        TbPlanWords = new(@"(?:排|做|定|弄|列)(?:个|一个|份|一份|一下|出)?(?:学习|复习)?计划|排(?:上|个)?(?:几|两|三|四|五)天|分(?:成)?(?:几|两|三|四|五)天|\b(?:make|give|draw)\s+(?:me\s+)?(?:a\s+)?(?:study\s+|revision\s+)?plan\b|\bover\s+(?:a\s+few|several|the\s+next\s+few)\s+days\b", Loose),
        TbSameDay = new(@"(?:挪|改|换|移|推|放)(?:到|成|去)?(?:和|跟|同)?.{0,6}(?:同一天|那一?天|一样的?日子)|\b(?:move|push|shift|put)\b.*\b(?:the\s+)?same\s+(?:day|date)\b", Loose),
        TbNoon = new(@"中午|\b(?:noon|midday|lunch\s?time)\b", Loose),
        TbTold = new(@"确认|\b[Cc]onfirm|\bsahkan", RegexOptions.CultureInvariant);

    // the sentence says that the last change is to be as it was before
    private int _asItWas = -9;

    /// <summary>The turn in which an ignored card was put back: nothing about that is in doubt.</summary>
    private int _cardWaitsAgain = -9;

    /// <summary>The changes that wait and were told in the newest of the last answers that has any, with the turn of that answer.</summary>
    private (List<(string Id, string Title)> Its, int Turn) TbWaiting(int turns)
    {
        var all = Gate.Pending().Where(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate or BuiltinTools.TargetTasksUpdate }])
            .Select(p => (p.Id, Title: BareName(Field(p.Changes[0].Payload, "title") ?? string.Empty))).Where(p => p.Title.Length > 1).ToList();
        if (all.Count == 0) return ([], -9);
        foreach (var t in Enumerable.Reverse(_talkSoFar).Where(t => _turnNo - t.Turn >= 0 && _turnNo - t.Turn <= turns))
            if (TbTold.IsMatch(t.Answer) && all.Where(p => t.Answer.Contains(FrameMessages.Shown(p.Title), StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } its) return (its, t.Turn);
        return ([], -9);
    }

    /// <summary>Those of the titles that the words name: a whole word of four letters or more, or two Chinese characters in a row.</summary>
    private static List<string> TbNamed(string words, IReadOnlyList<string> titles) =>
        [.. titles.Where(t => SaidWhole(words, t) || SharedWith(words, t, t.Any(SearchTerms.IsCjk)).Length > (t.Any(SearchTerms.IsCjk) ? 1 : 3)).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>"undo that" while the change it means only waits: the card goes, and it is said where the thing stands. The same when nothing was changed at all.</summary>
    private async Task<ChatReply?> TbUndoAsync(string message, CancellationToken ct)
    {
        if (!CanUnderstand || message.Length > 60 || !StagedTruth.AsksToUndoLast(message) || StagedTruth.AsksTheWay(message) || StagedTruth.AsksIfUndone(message)) return null;
        var words = _meant?.Typed ?? message;
        if (NwReader && await ArUndoBothAsync(words, ct).ConfigureAwait(false) is { } both) return both;   // Around.cs
        var (waits, at) = TbWaiting(3);
        var written = _lastAtOnce is { } done && _turnNo - done.Turn <= 3 && Gate.Get(done.Id) is { Status: ProposalStatus.Approved, UndoneAt: null } ? done.Turn : -9;
        if (waits.Count > 0 && at >= written && !(_lastMade is { } made && made.Turn > at))
        {
            if (waits.Count > 1 && TbNamed(words, [.. waits.Select(w => w.Title)]) is { Count: > 0 } named && named.Count < waits.Count) waits = [.. waits.Where(w => named.Contains(w.Title, StringComparer.OrdinalIgnoreCase))];
            var gone = waits.Where(w => Gate.Reject(w.Id).Ok).ToList();
            if (gone.Count == 0) return null;
            // "put it back how it was at the start": what was written before it goes as well (12-28)
            var toFirst = NwReader && written >= 0 && AtFirst.IsMatch(words);
            if (toFirst)
            {
                (_changeWhen, _changeAsk, _lastRevised, _lastMade) = (null, null, null, null);   // the question on the one that waited is gone with it
                if (CurrentFrame is { PendingChange: not null }) _frame = null;
            }

            var also = at == written || toFirst || NwReader && written >= 0 && _sentenceBefore > 0 && written >= _sentenceBefore ? TakesBackLast(message)?.Answer : null;   // one sentence wrote the one and only showed the other
            var there = await PaAllAsync(ct).ConfigureAwait(false);
            (_changeWhen, _changeAsk, _lastRevised) = (null, null, null);
            if (CurrentFrame is { PendingChange: not null }) _frame = null;
            if (toFirst && also is not null && gone.All(w => also.Contains(w.Title, StringComparison.OrdinalIgnoreCase))) return FrameReply(also);
            return FrameReply((also is null ? string.Empty : also + "\n") + string.Join("\n", gone.Select(w => FrameMessages.T430(w.Title, there.Where(a => !a.Waits && a.Name.Equals(w.Title, StringComparison.OrdinalIgnoreCase)).Select(a => WhenShown(a.At)).FirstOrDefault() ?? string.Empty))));
        }

        // 「啊不对 我交的是水费」, behind "marked done after you confirm" for the electricity: that card goes, and the task is as open as it was (12-27)
        if (written < 0 && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && Gate.Pending().Where(p => p.Changes is [{ Target: BuiltinTools.TargetTasksComplete }] && _talkSoFar[^1].Answer.Contains(FrameMessages.Shown(TbTicked(p)), StringComparison.OrdinalIgnoreCase)).ToList() is [{ } ticked] && Gate.Reject(ticked.Id).Ok)
        {
            var open = TbTicked(ticked);
            var its0 = (await PaAllAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => a.Task && open.Contains(a.Name, StringComparison.OrdinalIgnoreCase));
            return FrameReply(FrameMessages.T435(its0?.Name ?? open, its0 is null ? null : WhenShown(its0.At)));
        }

        // nothing was changed, put down or confirmed lately: there is nothing to take back
        if (_talkSoFar.Count == 0 || _lastAtOnce is not null || waits.Count > 0 || LastPut() is not null || CurrentFrame is { StagedIds.Count: > 0 } || CurrentFrame is { Waiting: not "none" }
            || Gate.Confirmed(3).Any(p => p.DecidedAt is { } when && DateTimeOffset.Now - when < TimeSpan.FromMinutes(30)) || Gate.All().Any(p => p.UndoneAt is { } back && DateTimeOffset.Now - back < TimeSpan.FromMinutes(30))) return null;
        var lean = _meant?.Read.Lean.Trim() ?? string.Empty;
        var its = lean.Length > 1 ? (await PaAllAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => a.Name.Equals(lean, StringComparison.OrdinalIgnoreCase)) : null;
        return FrameReply(FrameMessages.T429(its?.Name, its is null ? null : WhenShown(its.At)));
    }

    /// <summary>"ok no keep it", 「还是留着」, right after a card was ignored in the chat: it waits again.</summary>
    private ChatReply? TbPutBackCard(string message)
    {
        if (message.Length > 50 || _talkSoFar.Count == 0 || _turnNo - _talkSoFar[^1].Turn > 1 || !TbKeepIt.IsMatch(message) || TbDropped.Matches(_talkSoFar[^1].Answer) is not [{ } gone]) return null;
        var title = gone.Groups["n"].Value.Trim();
        if (Gate.All().Where(p => p is { Status: ProposalStatus.Rejected, UndoneAt: null, Changes.Count: 1 } && p.DecidedAt is { } when && DateTimeOffset.Now - when < TimeSpan.FromMinutes(20) && BareName(Field(p.Payload, "title") ?? string.Empty).Equals(BareName(title), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.DecidedAt).FirstOrDefault() is not { } card || !((ApprovalGate)Gate).Reopen(card.Id).Ok) return null;
        var item = Planned([card]).FirstOrDefault();
        if (item is not null) _lastMade = ([item], _turnNo);
        _cardWaitsAgain = _turnNo;
        return FrameReply(FrameMessages.T431(title, item is null ? string.Empty : FrameMessages.When(item.Day.ToDateTime(TimeOnly.MinValue), Clock(item.Start), Clock(item.End), item.Start is null)));
    }

    /// <summary>"no leave it on weds", 「还是中午」, "leave it where it was", right after a change that was made or shown: it is to be as it was before. Only what the change altered counts, and only when it was that.</summary>
    private Meaning? TbAsBefore(Meaning read, string said, List<MeaningLine> lines)
    {
        if (read.Kind is not (MeaningReader.Chat or MeaningReader.Order) || read.Say.Count > 1 || said.Length > 100 || AsksByForm(said) || said.TrimEnd().EndsWith('?') || said.TrimEnd().EndsWith('？') || MeantTag.IsMatch(said)) return null;
        var chinese = said.Any(SearchTerms.IsCjk);
        if (!(chinese ? TbStaysZh : TbStaysEn).IsMatch(said) || read.Say is [{ } only] && VerbOf(only.Trim().TrimEnd('.', '。'), only.Any(SearchTerms.IsCjk)) is not ("move" or "undo")) return null;
        string title, was, now;
        if (_lastAtOnce is { } done && _turnNo - done.Turn <= 2 && Gate.Get(done.Id) is { Status: ProposalStatus.Approved, UndoneAt: null } && !(_renamed is { } called && called.Id == done.Id)) (title, was, now) = (done.Title, done.Was, done.Now);
        else if (TbWaiting(2).Its is [var waits] && lines.Where(l => !l.Card && l.Name.Equals(waits.Title, StringComparison.OrdinalIgnoreCase)).ToList() is [{ Day: { } day0 } stands]
            && Gate.Get(waits.Id) is { } move && DateTime.TryParse(Field(move.Payload, "date") ?? Field(move.Payload, "due"), CultureInfo.InvariantCulture, out var to))
            (title, was, now) = (waits.Title, FrameMessages.When(day0, Clock(stands.Start), Clock(stands.End), stands.Start is null), FrameMessages.When(to, Field(move.Payload, "start") is { Length: 5 } s ? s : null, Field(move.Payload, "end") is { Length: 5 } e ? e : null, Field(move.Payload, "start") is not { Length: 5 }));
        else return null;
        if (lines.Any(l => l.Name.Length > 1 && !l.Name.Equals(title, StringComparison.OrdinalIgnoreCase) && !title.Contains(l.Name, StringComparison.OrdinalIgnoreCase) && SaidWhole(said, l.Name))) return null;
        // 「小测也说推迟一周，那案例还是照原来的交」 is read as an order about the test, 「算了照原本交」 is said of the case notes: the change of another thing stays (12-27)
        if (read.Say is [{ } about] && VerbOf(about.Trim().TrimEnd('.', '。'), about.Any(SearchTerms.IsCjk)) is "move" && !SaidWhole(about, title)) return null;
        if (read.Lean.Trim() is { Length: > 1 } lean && !lean.Equals(title, StringComparison.OrdinalIgnoreCase) && lines.Any(l => l.Name.Equals(lean, StringComparison.OrdinalIgnoreCase))) return null;
        // 「结束时间照旧」, 「时间照旧」 after a new room, "the end stays": one side of it stays, and the change is not taken back
        if (TbOneSide.IsMatch(said)) return null;
        var today = FrameClock().Date;
        static string? First(string line) => Regex.Match(line, @"\d{1,2}:\d{2}") is { Success: true } m ? m.Value : null;
        var (wasAt, nowAt) = (First(was), First(now));
        var days = AkDaysOf(said);
        var clocks = IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, today), today)).Select(t => t.Start).ToList();
        if (clocks.Count == 0 && BareHourIn(said) is { } bare && SaidClock(bare) is var (h, m)) clocks.Add($"{h:00}:{m:00}");
        if (clocks.Count == 0 && TbNoon.IsMatch(said)) clocks.Add("12:00");
        bool Same(string a, string b) => TimeOnly.TryParse(a, CultureInfo.InvariantCulture, out var x) && TimeOnly.TryParse(b, CultureInfo.InvariantCulture, out var y) && x.Hour % 12 == y.Hour % 12 && x.Minute == y.Minute;
        var movedDay = !AkDaysOf(was).ToHashSet().SetEquals(AkDaysOf(now));
        var movedHour = wasAt is not null && nowAt is not null && !Same(wasAt, nowAt);
        if (days.Count == 0 && clocks.Count == 0) { if (!TbAsItWas.IsMatch(said)) return null; }
        else if (days.Count > 1 || clocks.Count > 1 || days.Count == 1 && (!movedDay || !OnThatDay(was, days[0]) || OnThatDay(now, days[0])) || clocks.Count == 1 && (!movedHour || !Same(clocks[0], wasAt!))
            || movedDay && days.Count == 0 || movedHour && clocks.Count == 0) return null;
        _asItWas = _turnNo;
        NoteMeant("it is to be as it was before: " + title);
        return new Meaning(MeaningReader.Order, title, [chinese ? "撤销刚才的改动。" : "Undo the last change."]);
    }

    // 「周日中午」 without an hour: taken for twelve, and said so
    private int _noonTaken = -9;

    private static readonly Regex
        TbNoonZh = new(@"中午(?!\s*(?:[\d一二两三四五六七八九十]|前|后|之前|之后|过后|以前|以后|休息|吃饭|饭))", RegexOptions.CultureInvariant),
        TbNoonEn = new(@"\b(?:at\s+)?(?:around\s+|about\s+)?(?:lunch\s?time|midday|noonish)\b", Loose);

    /// <summary>「把老乡聚会改到周日中午」, "Move it to Sunday lunchtime", and no hour in the sentence: twelve, shown as a guess. It had been asked at what hour of the noon.</summary>
    private string TbAtNoon(string plain, string said, List<MeaningLine> lines)
    {
        var zh = plain.Any(SearchTerms.IsCjk) && TbNoonZh.IsMatch(plain);
        if (!zh && !TbNoonEn.IsMatch(plain) || VerbOf(plain.Trim().TrimEnd('.', '。'), zh) is not ("move" or "add") || Regex.IsMatch(said, @"\d\s*[:：.]\s*\d{2}|[\d一二两三四五六七八九十]\s*点", Loose) || !TbNoon.IsMatch(said) && !(NwReader && Regex.IsMatch(said, @"\blunch\b|午[饭餐]", Loose))) return plain;
        if (KeepsItsHour() is { } asItIs)
        {
            foreach (var l in lines.Where(l => l.Start is { } at && at >= new TimeOnly(11, 30) && at < new TimeOnly(14, 0))) _workedHours.Add(l.Start!.Value.ToString("HH:mm", CultureInfo.InvariantCulture));
            NoteMeant("it is at lunchtime already, and keeps its hour: " + asItIs);
            return zh ? TbNoonZh.Replace(plain, asItIs, 1) : TbNoonEn.Replace(plain, "at " + asItIs, 1);
        }

        _noonTaken = _turnNo;
        _workedHours.Add("12:00");
        return zh ? TbNoonZh.Replace(plain, "中午12点", 1) : TbNoonEn.Replace(plain, "at 12 pm", 1);

        // "rep wants friday lunchtime rather than weds", of a meeting that is at one: it is at lunchtime already, and keeps its hour (12-27)
        string? KeepsItsHour() => VerbOf(plain.Trim().TrimEnd('.', '。'), zh) is "move" && NtSubject.Match(plain) is { Success: true } moved && lines.Where(l => l.Start is not null && l.Name.Equals(moved.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [{ Start: { } itsStart }] && itsStart >= new TimeOnly(11, 30) && itsStart < new TimeOnly(14, 0) && itsStart != new TimeOnly(12, 0) && AkDaysOf(plain).Count == 1 ? NtClock(itsStart, zh) : null;
    }

    private static readonly Regex
        TbBefore = new(@"\b(?:before(?:hand)?|ahead\s+of|prior\s+to|first)\b|之前|以前|前面|(?<![优首])先(?!生)", Loose),
        TbAfter = new(@"\bafter\b(?!\s+all)|\bafterwards?\b|以后|之后|完(?![全成整])|散会|放学|下课", Loose),
        TbReady = new(@"\b(?:warm(?:ing)?[\s-]*up|set(?:ting)?\s+(?:off|out)|leav(?:e|ing)|head(?:ing)?\s+(?:off|out|there)|get(?:ting)?\s+(?:ready|there|up|dressed)|wake|waking|alarm|pack(?:ing)?|stretch(?:ing)?|breakfast|pick\s+up|collect|grab|meet\s+up|check[\s-]*in|sign[\s-]*in|depart\w*|taxi|lift)\b|热身|出发|集合|准备|动身|坐车|打车|乘车|起床|闹钟|早饭|早餐|收拾|拉伸|签到|报到|装车|化妆|换衣", Loose),
        TbClockEn = new(@"\b(?:at|from)\s+(?<h>\d{1,2})(?<m>[:.]\d{2})?(?:\s*(?:to|until|till|-|–)\s*(?<h2>\d{1,2})(?<m2>[:.]\d{2})?)?(?!\s*[ap]\.?m\b|\d|[:.]\d|\s*(?:hours?|minutes?|mins?)\b)", Loose),
        TbClockZh = new(@"(?<![\d一二三四五六七八九十])(?<!上午|下午|晚上|早上|中午|凌晨|傍晚|清早|早)(?<t>(?<h>\d{1,2}|[一二两三四五六七八九十]{1,2})点(?:半|一刻|三刻|\d{1,2}分?)?)(?!\d|钟?[前后])", Loose),
        TbHalfThere = new(@"\d\s*[ap]\.?m\b|\b(?:morning|afternoon|evening|tonight|night|noon)\b|上午|下午|晚上|早上|中午|凌晨|傍晚|清早|[今明昨]晚|[今明]早", Loose);

    /// <summary>
    /// "yeah put warm up then seven to eight", of the trial that starts at eight in the morning; "i need to grab buckets at nine before the car wash": what is done before a thing, or to get ready for it,
    /// lies before it and near to it. Of the two halves of the day only one does that, and it was put down in the evening, or asked (12-27).
    /// </summary>
    private List<string> TbHalfBefore(List<string> say, string lean, string said, List<MeaningLine> lines)
    {
        // "flight home 9 jan 11.40am, and need to be at the airport 9.30": the half stands with the other new thing of the sentence, and that is what it is done before (12-27)
        var halfSaid = TbHalfThere.IsMatch(said) && !Regex.IsMatch(said, @"\bnight\s+before\b|\bmorning\s+of\b", Loose) || TbAfter.IsMatch(said);
        if (say.Count > 4 || halfSaid && say.Count == 1) return say;
        var beforeSaid = TbBefore.IsMatch(said);
        var known = NtLines(lines).Where(l => !l.Card || l.Name.Equals(lean, StringComparison.OrdinalIgnoreCase)).ToList();
        List<string> now = [];
        foreach (var one in say)
        {
            now.Add(one);
            var zh = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^(?:add|move|make|set)\\b", Loose);
            if (VerbOf(one.Trim().TrimEnd('.', '。'), zh) != "add" || TbHalfThere.IsMatch(one) || NewName(one.Trim().TrimEnd('.', '。'), zh) is not { Length: > 0 } name || known.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            if (AkDaysOf(one) is not [var day]) continue;
            if (!(halfSaid ? MwPlaceToBe.IsMatch(name) : beforeSaid || TbReady.IsMatch(name))) continue;
            // what it is done before: the thing that was named behind the word, else the one the sentence leans on
            var onDay = known.Where(l => l.Day == day.Date && l.Start is not null).ToList();
            var its = onDay.Where(l => SaidIn(said, l.Name) || SharedWith(said, l.Name, l.Name.Any(SearchTerms.IsCjk)).Length > (l.Name.Any(SearchTerms.IsCjk) ? 1 : 3)).ToList();
            if (its.Count == 0) its = [.. onDay.Where(l => l.Name.Equals(lean, StringComparison.OrdinalIgnoreCase))];
            if (its.Count == 0 && _talkSoFar.Count > 0) its = [.. onDay.Where(l => _talkSoFar[^1].Answer.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase))];
            if (halfSaid)
            {
                its = [.. say.Where(x => x != one && VerbOf(x.Trim().TrimEnd('.', '。'), zh) == "add" && AkDaysOf(x) is [var d2] && d2 == day).Select(x => (Name: NewName(x.Trim().TrimEnd('.', '。'), zh) ?? string.Empty, At: IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(x, FrameClock().Date), FrameClock().Date))))
                    .Where(x => x.At is [{ AmPmUnclear: false }] && TimeOnly.TryParse(x.At[0].Start, CultureInfo.InvariantCulture, out _)).Select(x => new MeaningLine(x.Name, string.Empty, day, TimeOnly.Parse(x.At[0].Start, CultureInfo.InvariantCulture), null, true))];
            }

            if (its is not [{ Start: { } starts }]) continue;
            var clock = (zh ? TbClockZh : TbClockEn).Matches(one);
            if (clock is not [{ } at] || SaidClock(zh ? at.Groups["t"].Value : at.Groups["h"].Value + at.Groups["m"].Value) is not var (h, m) || h is < 1 or > 12 || at.Groups["h"].Value.StartsWith('0')) continue;
            bool Fits(int hour) => new TimeSpan(hour, m, 0) is var t && t < starts.ToTimeSpan() && starts.ToTimeSpan() - t <= TimeSpan.FromHours(6);
            var (early, late) = (Fits(h % 12), Fits(h % 12 + 12));
            if (early == late) continue;
            var half = zh ? early ? h % 12 < 9 ? "早上" : "上午" : h % 12 + 12 < 18 ? "下午" : "晚上" : early ? " am" : " pm";
            string English()
            {
                var end = at.Groups["h2"].Success ? $" to {at.Groups["h2"].Value}{at.Groups["m2"].Value}{(early && int.Parse(at.Groups["h2"].Value, CultureInfo.InvariantCulture) is var h2 && (h2 == 12 || h2 < h % 12) ? " pm" : half)}" : string.Empty;
                return $"{at.Value[..at.Value.IndexOf(at.Groups["h"].Value, StringComparison.Ordinal)]}{at.Groups["h"].Value}{at.Groups["m"].Value}{half}{end}";
            }

            now[^1] = zh ? one.Insert(at.Index, half) : one.Remove(at.Index, at.Length).Insert(at.Index, English());
            NoteMeant($"before {its[0].Name} at {starts:HH\\:mm}: {now[^1]}");
        }

        return now;
    }

    /// <summary>「那明天跑完步就交 八点」, with the run from seven to eight on that morning: of the two halves of the day the one right behind the thing that is over by then (12-27).</summary>
    private List<string> TbHalfAfter(List<string> say, string said, List<MeaningLine> lines)
    {
        if (say.Count > 4 || !TbAfter.IsMatch(said) || TbHalfThere.IsMatch(said)) return say;
        var known = NtLines(lines).Where(l => !l.Card && l.End is not null).ToList();
        return [.. say.Select(one =>
        {
            var zh = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, @"^(?:add|move|make|set)\b", Loose);
            if (VerbOf(one.Trim().TrimEnd('.', '。'), zh) != "add" || TbHalfThere.IsMatch(one) || AkDaysOf(one) is not [var day]) return one;
            if ((zh ? TbClockZh : TbClockEn).Matches(one) is not [{ } at] || SaidClock(zh ? at.Groups["t"].Value : at.Groups["h"].Value + at.Groups["m"].Value) is not var (h, m) || h is < 1 or > 12 || at.Groups["h2"].Success || at.Groups["h"].Value.StartsWith('0')) return one;
            bool Fits(int hour) => new TimeSpan(hour, m, 0) is var t && known.Any(l => l.Day == day.Date && t >= l.End!.Value.ToTimeSpan() && t - l.End!.Value.ToTimeSpan() <= TimeSpan.FromMinutes(60));
            var (early, late) = (Fits(h % 12), Fits(h % 12 + 12));
            if (early == late) return one;
            var now = zh ? one.Insert(at.Index, early ? h % 12 < 9 ? "早上" : "上午" : h % 12 + 12 < 18 ? "下午" : "晚上") : one.Insert(at.Index + at.Length, early ? " am" : " pm");
            NoteMeant("right behind what is over by then: " + now);
            return now;
        })];
    }

    private static readonly Regex TbTimed = new(@"\b(?:long|longer|shorter)\b|\bend\s+at\b|\bto\s+\d|结束时间|分钟|小时|钟头|点", Loose);

    /// <summary>"make it an hour and a half actually", right after "physiology notes" was put into Wednesday, and read as the task 「生理学笔记」 of the same name: a task has no length, the card it is (12-27).</summary>
    private string TbOfCard(string one, string said, List<MeaningLine> lines)
    {
        if (LastPut() is not { Start: not null, Title: { Length: > 1 } title } || !TbTimed.IsMatch(one) || NtSubject.Match(one) is not { Success: true } subject || subject.Groups["n"].Value.Trim() is not { Length: > 1 } name || name.Equals(BareName(title), StringComparison.OrdinalIgnoreCase)
            || VerbOf(one.Trim().TrimEnd('.', '。'), one.Any(SearchTerms.IsCjk) && one.StartsWith('把')) is not "move" || SaidIn(said, name) || lines.Where(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList() is not { Count: > 0 } its || !its.All(MeantTaskLine)) return one;
        // 「付钱推到四点半」, right behind an answer about that very task, and 「那前一晚收完行李 八点开始」 of 「打包行李」: the task is what they speak of, and it gets an hour (12-27: the entry was moved)
        if (SharedWith(said, name, name.Any(SearchTerms.IsCjk)).Length > (name.Any(SearchTerms.IsCjk) ? 1 : 3) || _talkSoFar.LastOrDefault() is { Answer: { } told0 } && told0.Contains(name, StringComparison.OrdinalIgnoreCase)) return one;
        var now = one.Remove(subject.Groups["n"].Index, subject.Groups["n"].Length).Insert(subject.Groups["n"].Index, BareName(title));
        NoteMeant("of the card just put down, a task has no hours: " + now);
        return now;
    }

    /// <summary>"breakfast at seven and before that stretch at quarter to seven wait make the stretch half six", read as "Add breakfast" and "Move stretch": it is only named here, so it is new (12-27).</summary>
    private List<string> TbAlsoNew(List<string> say, string said, List<MeaningLine> lines)
    {
        if (say.Count is < 2 or > 4) return say;
        var adds = say.Any(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "add" or "task");
        return [.. say.Select(one =>
        {
            if (!adds || TbMoveTo.Match(one.Trim()) is not { Success: true } to || to.Groups["n"].Value.Trim() is not { Length: > 2 } name || !SaidIn(said, name) || AkDaysOf(one).Count != 1 || lines.Any(l => l.Name.Length > 1 && (SaidIn(name, l.Name) || SaidIn(l.Name, name) || OtherTongue.Names(name, [l.Name])))) return one;
            var now = one.StartsWith('把') ? $"加{name}，{to.Groups["w"].Value.Trim().TrimEnd('。')}。" : $"Add {name} {Regex.Replace(to.Groups["w"].Value.Trim().TrimEnd('.'), @"\bto\s+(?=\d)", "at ", Loose)}.";
            NoteMeant("only named in this sentence, so it is new: " + now);
            return now;
        })];
    }

    private static readonly Regex TbMoveTo = new(@"^move\s+(?:the\s+)?(?<n>.+?)\s+(?<w>(?:on|to)\s+.+)$|^把(?<n>.+?)(?:改|挪|推|移|换)到(?<w>.+)$", Loose);

    /// <summary>「就十二点吧」, "yes 12", behind a card that took noon for twelve: that is the hour, and the change is theirs (12-27).</summary>
    private bool TbTwelve(string message) => _turnNo - _noonTaken is 1 or 2 && message.Trim().Length <= 24 && !AsksByForm(message) && Regex.IsMatch(message, @"^\W*(?:(?:就|那就|嗯|对|好|是|定|行|yes|yeah|ok(?:ay)?|yep|just|make\s+it|at)[，,\s]*)*(?:中午)?(?:十二点整?|12\s*(?:点整?|[:：.]00|noon|pm)?|noon)(?:[，,\s]*(?:吧|就行|好了|可以|整|then|is\s+(?:fine|good)|sharp|pls|please))?\W*$", Loose);

    private async Task<ChatReply?> TbTwelveAsync(string message, CancellationToken ct)
    {
        if (!TbTwelve(message) || TbWaiting(2).Its is not [var waits] || Gate.Get(waits.Id) is not { Status: ProposalStatus.Pending } card || Field(card.Payload, "start") is not "12:00" || !DateTime.TryParse(Field(card.Payload, "date"), CultureInfo.InvariantCulture, out var to)) return null;
        if ((await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Waits && a.Name.Equals(waits.Title, StringComparison.OrdinalIgnoreCase)).ToList() is not [{ } stands]) return null;
        var (was, now) = (WhenShown(stands.At), FrameMessages.When(to, "12:00", Field(card.Payload, "end"), false));
        _agreedNow = true;
        var written = WriteAtOnce(waits.Id, stands.At.Title, was, now);
        _agreedNow = false;
        if (!written) return null;
        _noonTaken = -9;
        return Program(message, FrameReply(FrameMessages.T201(stands.At.Title, was, now, task: false)), "frame-c1");
    }

    private static readonly Regex TbPlanFor = new(@"^\s*(?:make|draw\s+up|give)\s+(?:me\s+)?a\s+(?:study|revision)\s+plan\s+for\s+(?:the\s+|my\s+)?(?<n>[^,.!?]{2,60}?)\s*[.!]*\s*$|^\s*(?:帮我)?给(?<n>[^，,。]{2,24}?)(?:排|做|定)(?:个|一个|份|一份)?(?:学习|复习)?计划[。！!\s]*$", Loose),
        TbPlanAny = new(@"^(?:(?:my|the|all|these|those|this|next|coming|every|其他|所有|全部|这|那|下|我的?|本|几|门|个|些|的)\s*)*(?:tasks?|deadlines?|work|weeks?|weekend|months?|semester|term|days?|exams?|tests?|finals?|mid-?terms?|quiz(?:zes)?|assignments?|homework|courses?|subjects?|modules?|everything|it|them|me|myself|study|studying|revision|任务|作业|考试|期末|期中|小测|测验|周|星期|礼拜|月|学期|天|课|课程|科目|事|事情|自己|我|它|它们)(?:\s+(?:week|month|exams?|tests?|and\s+.+))?$", Loose);

    /// <summary>
    /// "Make a study plan for Audit data." with other tasks there: only that one is planned. A thing that is no task yet, or a card that still waits, is told: a plan is made from the tasks and their last days
    /// (12-27: asked for the poster, the student got a plan for the passport scan).
    /// </summary>
    private async Task<(List<string> Titles, string? Told)> TbPlanTaskAsync(string message, PlanAsk ask, CancellationToken ct)
    {
        var open = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && StudyPlanner.DueDay(t) is not null).Select(t => t.Title).ToList();
        // only what the plan is asked for: "plan my week, the essay is due friday" and "all but the lab report" name a task as well
        bool AskedFor(string t) => t.Length > 2 && SaidWhole(message, t) && !Regex.IsMatch(message, @"\b(?:except|but|besides|without|other\s+than|apart\s+from|not)\b|除了|不包括|不算|以外|之外", Loose)
            && Regex.IsMatch(message, $@"\b(?:for|to\s+(?:finish|do|write))\s+(?:the\s+|my\s+|this\s+)?{Regex.Escape(t)}|(?:给|为|帮我?把?|对|按|针对|把)(?:这个|那个|我的)?{Regex.Escape(t)}|{Regex.Escape(t)}的?(?:学习|复习)?计划", Loose);
        if (open.Where(AskedFor).ToList() is { Count: > 0 } whole) return (whole, null);
        if (_meant is null || TbPlanFor.Match(message) is not { Success: true } of || of.Groups["n"].Value.Trim() is not { Length: > 1 } name || TbPlanAny.IsMatch(name) || SbSpan.IsMatch(name) || FdDays(name) || KindExam.IsMatch(name)) return ([], null);
        if (LooselyCalled(name, open) is { } its) return ([its], null);
        if (ask.Scope is { Count: > 0 } scope && open.Any(t => StudyPlanner.Named(t, scope))) return ([], null);
        if (CalendarWaiting.Items(Gate.Pending(), DateOnly.FromDateTime(FrameClock().Date), DateOnly.FromDateTime(FrameClock().Date.AddDays(366))).Any(w => BareName(w.Title).Equals(name, StringComparison.OrdinalIgnoreCase))) return ([], FrameMessages.T434(name));
        return ([], FrameMessages.T433(name));
    }
}

public sealed partial class CogniCustosRuntime
{
    /// <summary>The task a "done" card is about: its payload has the number only, the card's title has the name behind it ("Complete task #1: Essay draft").</summary>
    private static string TbTicked(Proposal card) => BareName(Field(card.Changes[0].Payload, "title") is { Length: > 0 } called ? called : System.Text.RegularExpressions.Regex.Replace(card.Title, @"^[^:：]{2,30}[:：]\s*", string.Empty));
}

public static partial class FrameMessages
{
    public static string T429(string? name, string? when) => PromptLanguage.A("这次聊天里还没有改过什么，不用撤销。", "Nothing was changed in this chat, so there is nothing to undo.", "Tiada apa-apa yang diubah dalam sembang ini, jadi tiada yang perlu dibatalkan.")
        + (name is { Length: > 0 } && when is { Length: > 0 } ? PromptLanguage.A($"「{Shown(name)}」还是 {when}。", $" \"{Shown(name)}\" is still on {when}.", $" \"{Shown(name)}\" masih pada {when}.") : string.Empty);

    public static string T430(string name, string when) => when.Length == 0 ? PromptLanguage.A($"「{Shown(name)}」不改了，还是原来那样。", $"\"{Shown(name)}\" stays as it was.", $"\"{Shown(name)}\" kekal seperti asal.")
        : PromptLanguage.A($"「{Shown(name)}」不改了，还是 {when}。", $"\"{Shown(name)}\" stays as it was: {when}.", $"\"{Shown(name)}\" kekal seperti asal: {when}.");

    public static string T435(string name, string? when) => PromptLanguage.A($"「{Shown(name)}」不标完成了，还没做完{(when is { Length: > 0 } ? "，截止 " + when : string.Empty)}。", $"\"{Shown(name)}\" is not marked as done; it is still open{(when is { Length: > 0 } ? ", due " + when : string.Empty)}.",
        $"\"{Shown(name)}\" tidak ditanda siap; ia masih belum selesai{(when is { Length: > 0 } ? ", perlu siap " + when : string.Empty)}.");

    public static string T431(string name, string when) => PromptLanguage.A($"「{Shown(name)}」又放回待确认里了{(when.Length > 0 ? "：" + when : string.Empty)}。确认后才会写进日历。", $"\"{Shown(name)}\" is back under To confirm{(when.Length > 0 ? ": " + when : string.Empty)}. It is written only after you confirm it.",
        $"\"{Shown(name)}\" kembali di Pengesahan{(when.Length > 0 ? ": " + when : string.Empty)}. Ia ditulis hanya selepas anda mengesahkannya.");

    public static string T432() => PromptLanguage.A("你说的是中午，没说几点，先按 12:00 算；不对就直接说钟点。", "You said noon and no hour, so I took 12:00. If that is wrong, just say the hour.", "Anda menyebut tengah hari tanpa jam, jadi saya ambil 12:00. Jika salah, sebut sahaja jamnya.");

    public static string T433(string name) => PromptLanguage.A($"「{Shown(name)}」还不在任务里。学习计划是照任务的截止日期排的：先说「加个任务：{Shown(name)}，截止几月几日」，加好以后再让我排。",
        $"\"{Shown(name)}\" is not one of your tasks yet. A study plan is made from the tasks and their deadlines: say \"add a task: {Shown(name)}, due\" with the date first, then ask for the plan again.",
        $"\"{Shown(name)}\" belum ada dalam tugas anda. Pelan belajar dibuat daripada tugas dan tarikh akhirnya: sebut \"tambah tugas: {Shown(name)}\" dengan tarikh akhirnya dahulu, kemudian minta pelan itu sekali lagi.");

    public static string T434(string name) => PromptLanguage.A($"「{Shown(name)}」还在待确认里。先点「{InterfaceNames.Confirm}」把它加进任务，再让我排计划。", $"\"{Shown(name)}\" still waits under To confirm. Click \"{InterfaceNames.Confirm}\" on its card first, then ask for the plan again.",
        $"\"{Shown(name)}\" masih menunggu di Pengesahan. Klik \"{InterfaceNames.Confirm}\" pada kadnya dahulu, kemudian minta pelan itu sekali lagi.");
}
