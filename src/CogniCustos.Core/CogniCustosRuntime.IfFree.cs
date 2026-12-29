using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, harder conversations: a thing asked for under a condition ("周五晚上有空吗？有的话帮我加个八点看电影", "am I free on Saturday? If not, move badminton to Sunday"). The program
/// looks the time up and does the thing only when the condition holds; when it does not, it says so and offers to do it anyway. The other half: a thing whose hour the student does
/// not know yet ("我明天有线代考试，不知道几点") is not asked about again.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex IfItIs = new(
            @"^\s*(?:那么?)?\s*(?:(?:如果|要是)?\s*(?:没有?(?:别的)?(?:事(?:情)?|安排|课|空|时间)?|有(?:空|时间|事(?:情)?|安排|课)?|可以|行|是|不行|空着?|没问题|不忙|忙)的话|(?:如果|要是)(?:没有?(?:事(?:情)?|安排|课|空)?|有(?:空|事|安排|课)|可以|不忙|空着)|不然(?:的话)?|否则)\s*[，,]?\s*(?:就|那就|那|再)?\s*"
            + @"|^\s*(?:(?:and|but|then)\s+)*(?:if\s+(?:so|yes|not|no|nothing(?:\s+is)?(?:\s+(?:on|there))?|there(?:['’]?s|\s+is)\s+nothing|i\s+am(?:\s+(?:free|not|busy))?|i['’]?m\s+(?:free|not|busy)|free|busy|possible|that['’]?s\s+(?:ok|fine))|in\s+that\s+case|otherwise)\b\s*[,，]?\s*(?:then\s+)?", Loose),
        FreeAsked = new(@"有空|空着|空不空|没事(?:吗|吧)|有时间|有没有(?:空|时间)|不忙|\b(?:free|available)\b", Loose),
        BusyAsked = new(@"有事|有(?:什么)?安排|有课|有没有(?:事|安排|课)|忙(?:吗|不忙)|有(?:什么|别的)(?:事|安排)|\b(?:anything|something|busy|booked)\b", Loose),
        LeadFree = new(@"没(?:有)?(?:别的)?(?:事|安排|课)|有空|有时间|空着|不忙|\bfree\b|\bnothing\b", Loose),
        LeadBusy = new(@"有(?:事|安排|课)|没(?:有)?(?:空|时间)|(?<!不)忙|\bbusy\b", Loose),
        LeadNo = new(@"没有?的话|不行|不然|否则|(?:如果|要是)没有?\s*[，,]?\s*(?:就|那|再)?\s*$|\bif\s+(?:not|no\b|i\s+am\s+not|i['’]?m\s+not)|\botherwise\b", Loose);

    // "如果周五晚上没事就帮我加个八点看电影", "add a film at 8pm on Friday if I'm free": the same as the question and the order after it
    private static readonly Regex OnlyIfZh = new(@"^\s*(?:(?:如果|要是|假如)\s*(?:我)?(?<when>[^，,。；;？?]{2,16}?)\s*(?<cond>有空|没有?事|没有?安排|没有?课|有时间|空着|不忙)(?:的话)?|(?:我)?(?<when>[^，,。；;？?如果要是]{2,16}?)\s*(?<cond>有空|没有?事|没有?安排|没有?课|有时间|空着|不忙)的话)\s*[，,]?\s*(?:就|那就|那)?\s*(?<rest>\S.{3,60})$", Loose),
        OnlyIfEn = new(@"^\s*(?:(?:so|and|ok(?:ay)?|please)[,\s]+)*if\s+(?:(?<free>(?:I['’]?m|I\s+am)\s+free)|(?:there['’]?s|there\s+is|I\s+have|I['’]ve\s+got)\s+nothing(?:\s+(?:on|planned))?)\s+(?<when>[^,]{3,30}?)\s*,?\s*(?:then\s+)?(?=(?:please\s+|can\s+you\s+)?(?:add|put|move|schedule|book|set|remind|push|shift|change|note)\b)(?<rest>\S.{3,80})$"
            + @"|^\s*(?<rest>(?:please\s+|can\s+you\s+)?(?:add|put|move|schedule|book|set\s+up|push|shift|note)\b[^?\n]{4,80}?)\s*,?\s*(?:but\s+)?(?:only\s+)?if\s+(?:I['’]?m|I\s+am)\s+free(?:\s+then)?\s*[.!?]*\s*$", Loose);

    /// <summary>One sentence with its condition in it, as a question and an order.</summary>
    private string AskedFirst(string message)
    {
        if (message.Length > 140 || message.Contains('\n')) return message;
        if (OnlyIfZh.Match(message) is { Success: true } zh && SaysDay(zh.Groups["when"].Value)) return $"{zh.Groups["when"].Value}有空吗？有空的话{zh.Groups["rest"].Value}";
        if (OnlyIfEn.Match(message) is not { Success: true } en) return message;
        var rest = en.Groups["rest"].Value.Trim();
        if (en.Groups["when"].Success) return SaysDay(en.Groups["when"].Value) ? $"Am I free {en.Groups["when"].Value.Trim()}? If I'm free {rest}" : message;
        return ImageEvents.DatesIn(rest, FrameClock().Date) is [var day] ? $"Am I free on {day.Date.ToString("d MMMM", CultureInfo.InvariantCulture)}? If I'm free {rest}" : message;
    }

    /// <summary>Whether what follows a question may be done: true when it carries no condition, or one that is no question of being free.</summary>
    private async Task<bool> HoldsAsync(string question, string lead, string text, CancellationToken ct)
    {
        var (free, busy) = (FreeAsked.IsMatch(question), BusyAsked.IsMatch(question));
        if (lead.Length == 0 || !free && !busy) return true;
        var wantsFree = LeadFree.IsMatch(lead) || !LeadBusy.IsMatch(lead) && (LeadNo.IsMatch(lead) ? !free : free);
        var today = FrameClock().Date;
        if (ImageEvents.DatesIn(question, today) is not [var day, ..]) return true;
        // the hours of the new thing when it says them, else the part of the day that was asked about
        var (from, to) = ImageEvents.TimeOf(text) is { AmPmUnclear: false } said ? (Clock(said.Start), Clock(said.End) is var e && e > Clock(said.Start) ? e : TimeSpan.FromHours(24))
            : ImageEvents.TimeOf(question) is { AmPmUnclear: false } asked ? (Clock(asked.Start), Clock(asked.End))
            : IntentFrame.HalfAlone(question, day.Text) switch
            {
                "早上" or "上午" => (TimeSpan.FromHours(6), TimeSpan.FromHours(12)), "中午" => (TimeSpan.FromHours(11), TimeSpan.FromHours(14)), "下午" => (TimeSpan.FromHours(12), TimeSpan.FromHours(18)),
                "傍晚" or "晚上" => (TimeSpan.FromHours(18), TimeSpan.FromHours(24)), "凌晨" => (TimeSpan.Zero, TimeSpan.FromHours(6)), _ => (TimeSpan.Zero, TimeSpan.FromHours(24)),
            };
        var iso = day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var there = (await Schedule.ListRangeAsync(iso, iso, ct).ConfigureAwait(false)).Any(b => b.Start is not { Length: > 0 } start ? busy : Clock(start) < to && (b.End is { Length: > 0 } end ? Clock(end) : Clock(start) + TimeSpan.FromHours(1)) > from);
        return there != wantsFree;
    }

    /// <summary>What was not done because its condition did not hold, for "do it anyway".</summary>
    private (string Text, int Turn)? _heldBack;

    /// <summary>The turn in which a change was worked out and offered (「就这样改」).</summary>
    private int _offeredTurn = -99;

    /// <summary>The yes right behind such an offer: 「可以，就这样改」, "yes, do it". A bare 「好的」 may only mean that it was read, and is told that nothing has changed yet.</summary>
    private static readonly Regex YesLikeThat = new(@"^\s*(?:(?:可以|好(?:的|啊|呀|吧)?|行(?:啊|吧)?|嗯+|对|没问题|那|就|是的|ok(?:ay)?)[，,、。！!\s]*)*?(?:可以|行(?:啊|吧)?|没问题|(?:那|就|你|请|直接|帮我|麻烦你?|给我)*(?:(?:这样|这么|照这样|按这个|照这个)(?:改|挪|调|换|办|弄|来|定)|改|挪|调|换)(?:了|过去|一下|掉)?(?:吧|好了|就行|就好)?)[。！!\s]*$"
            + @"|^\s*(?:(?:yes|yeah|yep|yup|sure|ok(?:ay)?|great|good|perfect|fine|cool|alright|right|then|so)[,.!\s]*)*?(?:yes|yeah|yep|yup|sure|go\s+ahead|do\s+(?:so|it|that)|(?:change|move|make|push|put)\s+(?:it|that)(?:\s+(?:like\s+that|that\s+way|there))?)(?:[,\s]+(?:then|please|now|pls))*[.!\s]*$", Loose),
        OnlyOk = new(@"^\s*(?:(?:好(?:的|啊|呀)?|嗯+|哦|知道了|明白了?|ok(?:ay)?|great|good|fine|cool|alright|i\s+see|got\s+it)[，,。.！!\s]*)+$", Loose);

    private async Task<(ChatReply? Handled, RouteDecision? Decision)?> OfferTakenAsync(string message, CancellationToken ct)
    {
        if (_heldBack is not var (text, turn) || _offeredTurn != turn || _turnNo - turn != 1 || CurrentFrame is { Waiting: not "none" } || message.Length > 40) return null;
        if (YesLikeThat.IsMatch(message))
        {
            _heldBack = null;
            if (await RenameAsync(text, !text.Any(SearchTerms.IsCjk) || text.StartsWith("rename ", StringComparison.Ordinal), ct).ConfigureAwait(false) is { } renamed) return (Program(message, renamed, "frame-change"), null);
            return await OneAsync(text, ct).ConfigureAwait(false);
        }

        if (NoToIt.IsMatch(message))
        {
            _heldBack = null;
            return (Program(message, FrameReply(FrameMessages.T68()), "frame-day"), null);
        }

        if (!OnlyOk.IsMatch(message)) return null;
        _heldBack = (text, _offeredTurn = _turnNo);
        return (Program(message, FrameReply(FrameMessages.T257()) with { Choices = [FrameMessages.LikeThat()] }, "frame-day"), null);
    }

    // "is 2pm ok for the group meeting", the way it would be, "no" (12-25)
    private static readonly Regex NoToIt = new(@"^\s*(?:(?:oh|hmm+|ok(?:ay)?|well|actually)[,.\s]+)*(?:no|nope|nah|not\s+(?:now|yet|really)|no\s+(?:thanks?|thank\s+you|need)|better\s+not|don['’]?t)[.!\s]*$|^\s*(?:那|还是|就|算了|[，,\s])*(?:不|不了|不用了?|不要了?|不行|别|别了|别改了?|先不|先别|先不改了?|不改了?)[。！!\s]*$", Loose);

    private static readonly Regex Anyway = new(@"^\s*(?:那)?就?(?:这样|这么|照这样)改(?:吧|好了)?\W*$|^\s*change\s+it\s+like\s+(?:that|this)\W*$|^\s*(?:那)?(?:就)?(?:还是|照样|照旧)(?:帮我)?(?:照做|加|加上|加进去|改|改过去|做|放进去|放上)(?:吧|好了|一下)?\W*$|^\s*(?:(?:ok(?:ay)?|yes|just|please|no)[,\s]+)*(?:do|add|put|move|change)\s+it\s+(?:in\s+)?anyway\W*$", Loose);

    /// <summary>The student does not know the hour yet: this turn it is not asked for.</summary>
    private bool _hourUnknown;

    /// <summary>"我明天有线代考试，不知道几点" when it stands in the calendar: its line, with the hour.</summary>
    private async Task<ChatReply?> HourOfThatAsync(string message, string rest, CancellationToken ct)
    {
        if (PutDown.IsMatch(rest) || ChangesSomething(rest) || ImageEvents.DatesIn(rest, FrameClock().Date) is not [var day]) return null;
        var words = IntentFrame.WithoutDatesAndTimes(rest);
        return Found(message, (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Day.Date == day.Date.Date && NamedIn(words, a.Title, strict: false) > 0).Select(a => a.Line).ToList());
    }
}

public static partial class FrameMessages
{
    public static string DoAnyway() => PromptLanguage.A("还是照做", "Do it anyway", "Tetap lakukan");

    /// <summary>12-24: asked for under a condition that does not hold.</summary>
    public static string T213(string rest) => PromptLanguage.A($"条件没满足，所以「{rest}」没有做。还要做的话，点「{DoAnyway()}」。", $"The condition is not met, so this was not done: \"{rest}\". Press \"{DoAnyway()}\" if you still want it.",
        $"Syaratnya tidak dipenuhi, jadi ini tidak dilakukan: \"{rest}\". Klik \"{DoAnyway()}\" jika anda masih mahukannya.");

    /// <summary>12-24: put down by a student who does not know the hour yet.</summary>
    public static string T214() => PromptLanguage.A("几点还没定，先记成全天；知道了说一声就行。", "The hour is not known yet, so it is put down as all day; say it when you know.", "Masanya belum diketahui, jadi entri ini ditulis sebagai sepanjang hari; beritahu saya apabila anda sudah tahu.");
}
