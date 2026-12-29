using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, on the built-in model: "can you push it back by an hour?" got "Sure, I can push it back by an hour. Sat 26 Dec: 16:00–17:00 group meeting.", and nothing had been changed. An answer of a model that
/// gives an entry an hour it does not have is put right by how the entry stands. Also here: thanks alone, which the same model answered by saying its last answer again.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        ClockSpan = new(@"(?<![\d:])(?<a>\d{1,2}:\d{2})(?:\s*(?:[–—~-]|至|到|to|until)\s*(?<b>\d{1,2}:\d{2}))?(?![\d:])", Loose),
        AnswerPiece = new(@"[。！!？?\n]|(?<=[A-Za-z0-9])\.(?=\s|$)", Loose),
        MovesAny = new(@"[改挪移推延调换]|提前|往[前后]|[早晚]一?(?:点|些)|\b(?:push|move|shift|bring(?=\b.*\bforward\b)|postpone|delay|reschedule|change|swap|switch|extend|make\s+it|put\s+it|later|earlier)\b", Loose),
        GapZh = new(@"^\s*(?:(?:那么?|我|请问|帮我看看|算算|[，,\s])*)(?<a>[^，,。？?\n]{2,24}?)\s*(?:和|跟|与|到)\s*(?<b>[^，,。？?\n]{2,20}?)\s*(?:之间|中间|当中)?\s*(?:一共|总共|大概|还)?\s*(?:有|隔|差|空|能有|会有)(?:了|着|出)?\s*(?:多久|多长(?:时间)?|几个?(?:小时|钟头)|多少(?:时间|分钟|小时)|几分钟)(?:的?(?:空|时间|空档|间隔))?[呢啊呀]?\s*[？?。]*\s*$", Loose),
        GapEn = new(@"^\s*(?:(?:and|so|then|ok(?:ay)?|hey)[,\s]+)*how\s+(?:long|much\s+(?:free\s+)?time|many\s+(?:hours|minutes))\s+(?:(?:do|will|would)\s+I\s+(?:have|get)\s+|is\s+there\s+|(?:is|are)\s+)?(?:free\s+)?(?:in\s+)?between\s+(?:the\s+|my\s+|our\s+)?(?<a>[^,?\n]{2,40}?)\s+and\s+(?:the\s+|my\s+|our\s+)?(?<b>[^,?\n]{2,40}?)\s*[?.]*\s*$", Loose),
        SaysMoved = new(@"(?:改|挪|移|推迟|推后|延后|提前|调整)(?:到|成|为|至)|\b(?:moved|rescheduled|pushed|shifted|postponed|brought\s+forward)\b", Loose),
        OnlySuggests = new(@"可以|建议|如果|要不要|考虑|是否|需要|想要|希望|不妨|最好|没有|无法|不能|[吗么]\s*$|\b(?:could|can|cannot|can['’]?t|may|might|should|would|if|consider|suggest|recommend|want|like\s+to|need|not|unable|whether)\b", Loose),
        ThanksAlone = new(@"^\s*(?:(?:够了|就这些了?|没别的了|没事了|(?:that['’]?s|thats)\s+(?:all|it|enough)|好的?|行|嗯+|哦|ok(?:ay)?|great|cool|perfect|nice|awesome|got\s+it|alright|知道了|明白了?|懂了)[，,!！.。\s]*)*(?:(?:非常|太|真的?|十分|多)?(?:谢谢|感谢|谢了|谢啦|多谢)(?:你|您|啦|了|哦|呀|啊|哈|老师)*|辛苦(?:你)?(?:了|啦)|thx|ty|tq|thanks?(?:\s+(?:you|u|ya))?(?:\s+(?:so\s+much|a\s+lot|very\s+much|again|a\s+bunch))?|cheers|terima\s+kasih)"
            + @"(?:[，,!！.。~～\s]*(?:辛苦(?:你)?(?:了|啦)|你真好|真棒|太好了|帮大忙了|(?:that|this)\s+(?:helps|helped)(?:\s+a\s+lot)?|that['’]?s\s+(?:all|great|helpful|perfect)|bye|再见|拜拜))*[!！.。~～\s]*$", Loose);

    /// <summary>「明天小组会和羽毛球中间有多久」, "how much time do I have between the lab and dinner?": counted by the program from the two entries of one day. Null when one of them is not there or they share no day.</summary>
    private async Task<ChatReply?> GapBetweenAsync(string message, CancellationToken ct)
    {
        if (message.Length > 90 || CurrentFrame is { Waiting: not "none" } || (message.Any(SearchTerms.IsCjk) ? GapZh : GapEn).Match(message) is not { Success: true } m) return null;
        async Task<List<Contracts.ScheduleBlock>> Of(string part) =>
            (await EntriesNamedAsync(IntentFrame.WithoutDatesAndTimes(part).Trim(' ', '的'), ct).ConfigureAwait(false)).Where(b => b.Start is { Length: 5 } && b.End is { Length: 5 }).ToList();
        var (first, second) = (await Of(m.Groups["a"].Value).ConfigureAwait(false), await Of(m.Groups["b"].Value).ConfigureAwait(false));
        if (first.SelectMany(a => second.Where(b => b.Date == a.Date && b.Id != a.Id).Select(b => (A: a, B: b))).OrderBy(p => p.A.Date, StringComparer.Ordinal).FirstOrDefault() is not { A: not null } pair) return null;
        var (early, late) = string.CompareOrdinal(pair.A.Start, pair.B.Start) <= 0 ? (pair.A, pair.B) : (pair.B, pair.A);
        var lines = new[] { early, late }.Select(b => FrameMessages.DayLine(DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, PlannerTools.Told(b))).ToList();
        return Listed(message, FrameMessages.T233(MinutesOf(late.Start) - MinutesOf(early.End), lines), lines);
    }

    /// <summary>「谢谢」, "thanks!": the program's own word, at once; what is open stays open.</summary>
    private ChatReply? OnlyThanks(string message)
    {
        if (message.Length > 40 || !ThanksAlone.IsMatch(message)) return null;
        var open = _cardsOf is var (ids, turn) && turn == _turnNo - 1 ? ids.Select(id => Gate.Get(id)).OfType<Proposal>().Where(p => p.Status == ProposalStatus.Pending).ToList() : [];
        return Program(message, FrameReply(FrameMessages.T232(open.Count, open.Count > 0 && open.All(p => p.Changes.All(c => c.Target.Contains("task", StringComparison.OrdinalIgnoreCase))))), "small-talk");
    }

    /// <summary>The cards the last answer put under To confirm, or said to be waiting there.</summary>
    private (IReadOnlyList<string> Ids, int Turn)? _cardsOf;

    private async Task<ChatReply> WithRealHoursAsync(string message, ChatReply reply, Ledger before, Ledger after, CancellationToken ct)
    {
        if (reply.ByProgram || reply.Sources.Count > 0 || reply.Route?.Kind is not ("chat" or "other" or "planner") || !Same(before, after) || !ClockSpan.IsMatch(reply.Answer) && !SaysMoved.IsMatch(reply.Answer) || WorkNow.WantsText(message) || message.Contains('\n')) return reply;
        var names = await NamesThereAsync(ct).ConfigureAwait(false);
        var pending = string.Join("\n", Gate.Pending().SelectMany(p => p.Changes).Select(c => c.Payload));
        var wrong = new List<string>();
        // 「好的，小组会改到五点吧。」 with nothing changed (built-in, 12-25)
        foreach (var piece in AnswerPiece.Split(reply.Answer).Where(p => SaysMoved.IsMatch(p) && !OnlySuggests.IsMatch(p)))
            if (SaidWhole(piece, names) is { Count: 1 } it && await EntriesNamedAsync(it.First(), ct).ConfigureAwait(false) is { Count: > 0 } those)
                return reply with { Answer = FrameMessages.T231(FrameMessages.DayLine(DateTime.Parse(those[0].Date, CultureInfo.InvariantCulture), those[0].Start, those[0].End, PlannerTools.Told(those[0]))) };
        if (HourSaid.IsMatch(message) || ImageEvents.TimeOf(message) is not null) return reply;
        foreach (var piece in AnswerPiece.Split(reply.Answer).Where(p => ClockSpan.IsMatch(p)))
        {
            if (SaidWhole(piece, names) is not { Count: 1 } said || await EntriesNamedAsync(said.First(), ct).ConfigureAwait(false) is not { Count: > 0 } its) continue;
            if (ClockSpan.Matches(piece).All(m => Fits(m, its) || pending.Contains(Two(m.Groups["a"].Value), StringComparison.Ordinal))) continue;
            wrong.Add(FrameMessages.DayLine(DateTime.Parse(its[0].Date, CultureInfo.InvariantCulture), its[0].Start, its[0].End, PlannerTools.Told(its[0])));
        }

        if (wrong.Count == 0) return reply;
        Log?.Invoke("an answer gave an entry an hour it does not have; how it stands is told");
        var line = wrong.Distinct().First();
        return reply with { Answer = MovesAny.IsMatch(message) ? FrameMessages.T231(line) : reply.Answer.TrimEnd() + "\n\n" + FrameMessages.T231(line, asked: false) };

        static string Two(string clock) => clock.Length == 4 ? "0" + clock : clock;
        static bool Fits(Match m, IReadOnlyList<Contracts.ScheduleBlock> its)
        {
            var (a, b) = (Two(m.Groups["a"].Value), m.Groups["b"].Success ? Two(m.Groups["b"].Value) : null);
            return its.Any(x => x.Start is not { Length: 5 } start || (b is not null ? start == a : string.CompareOrdinal(start, a) <= 0 && string.CompareOrdinal(a, x.End is { Length: 5 } end ? end : start) <= 0));
        }
    }
}
