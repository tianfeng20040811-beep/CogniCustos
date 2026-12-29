using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25 (the walk of the packed program), 22a N2 carried on: one thing on several days, each with its own hour: "yoga next Monday 7pm to 8pm and next Thursday 6pm to 7pm, and return the book on
/// Wednesday at 4pm". A part with a day and an hour of its own and no name is once more the thing named before it. It names nothing, so it had been left out without a word.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        // between two parts of a sentence, and what may just as well stand inside a name or between two people
        OmBreak = new(@"\s*[，,；;。]\s*(?:(?:还有|然后|另外|以及|(?<![A-Za-z])(?:and(?:\s+(?:then|also))?|then|also|plus)(?![A-Za-z]))\s*)?|\s*(?:还有|然后|另外)\s*", Loose),
        OmJoin = new(@"\s*(?:、|以及|[和跟与及&+])\s*|\s+(?:and(?:\s+(?:then|also))?|then|also|plus)\s+", Loose),
        // a choice, a refusal, a condition, every week, when something ends or has to be done by, a reminder, what is over
        OmNot = new(@"或|还是|要么|不然|要不|可能|也许|说不定|[也都](?:行|可以|好|成|OK)|不行|不对|不是|不要|不用|算了|如果|要是|的话|每(?:天|周|个|次|星期|逢)|除了|直到|截止|提醒|之?前(?:要|得|交|给|完)|结束|哪|昨|前天|上周|上个?(?:月|星期|礼拜)|刚才|原来|本来|[，,]\s*(?:一直)?[到至](?=\s*(?:下|周|星期|礼拜|明|后|\d))"
            + @"|[,;]\s*(?:to|thru|through)\s|\b(?:or|either|maybe|perhaps|possibly|might|may(?!\s+\d)|if|unless|whether|every|each|weekly|daily|except|works?\s+too|is\s+(?:fine|ok(?:ay)?|good)|sorry|actually|no|not|instead|rather|until|till|remind|deadline|due|ends?|cancel\w*|which|yesterday|last\s+(?:week|month|night|year)|was|were|used\s+to)\b", Loose),
        OmGlue = new(@"我们?|咱们?|[的再又也还都有是在从到至就去要得会个第天点钟分半整时间样同]|上午|下午|早上|晚上|中午|傍晚|凌晨|(?:周|星期|礼拜)[一二三四五六日天]|\b(?:(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?|on|at|from|to|the|and|also|then|again|plus|in|morning|afternoon|evening|night|noon|same|time|I|we|have|got|a|an|both)\b", Loose);

    /// <summary>The part has one day and one hour (a span counts as one).</summary>
    private bool OmWhole(string part)
    {
        var today = FrameClock().Date;
        var plain = RelativeDates.SpelledOut(part, today);
        return ImageEvents.DatesIn(plain, today).Select(d => d.Date.Date).Distinct().Count() == 1 && (IntentFrame.AllTimes(plain).Count == 1 || IntentFrame.AllTimes(plain).Count == 0 && BareHourIn(plain) is not null);
    }

    private (string Text, DateTime Date)? OmDay(string part) => ImageEvents.DatesIn(part, FrameClock().Date) is [var only] ? (only.Text, only.Date.Date) : null;

    /// <summary>Nothing is left of the part but words that go with a day or an hour.</summary>
    private bool OmNameless(string part) =>
        !OmGlue.Replace(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(part, FrameClock().Date)), " "), " ").Any(char.IsLetterOrDigit);

    /// <summary>
    /// 「瑜伽下周一晚上七点，下周四晚上六点」, "tutoring on Monday 3pm, Wednesday 4pm and Friday 5pm", 「瑜伽：下周一晚上七点，下周四晚上七点，还有下周三下午四点还书」, 「下周一晚上七点和下周四晚上七点瑜伽」:
    /// the sentence with the name put to every day of it. As it is when a day has no hour of its own (then T11 asks, with 「都加」), and when it is a choice.
    /// </summary>
    private string NamedAgain(string message)
    {
        if (message.Length > 200 || message.Contains('\n') || OmNot.IsMatch(message) || AsksByForm(message) || ChangeAsked.IsMatch(message) || ShiftSaid(message) is not null || AsksToDelete(message)
            || WorkNow.WantsText(message)) return message;
        var zh = message.Any(SearchTerms.IsCjk);
        if ((zh ? FxFreeZh : FxFreeEn).IsMatch(message)) return message;   // 「导师周一下午三点和周三下午四点有空」
        string? label = null;
        var body = message;
        if (LabelColon(message) is > 1 and <= 24 and var colon && !SaysWhen(message[..colon]) && !OnlyAsksToAdd(message[..colon]) && message[..colon].Trim() is var named && !NewOne.IsMatch(message)) (label, body) = (named, message[(colon + 1)..]);
        // "yoga next Monday at 7pm and Thursday same time"
        if (SameHour.Match(body) is { Success: true, Index: > 0 } same && SaysDay(body[..same.Index]) && IntentFrame.AllTimes(SameHour.Replace(body, " ")) is [var one])
            body = body[..same.Index].TrimEnd() + (zh ? string.Empty : " at ") + Regex.Replace(one.Text.Trim(), @"^at\s+", string.Empty, Loose) + body[(same.Index + same.Length)..];
        var parts = new List<string>();
        foreach (var piece in OmBreak.Split(body).Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            // "Monday 7pm and Thursday 6pm" is cut, "dinner with Sam and Lin", 「周六晚上七点和小陈吃饭」 are not: a day and an hour stand on both sides
            var rest = piece;
            while (OmJoin.Matches(rest).FirstOrDefault(j => j.Index > 0 && rest[(j.Index + j.Length)..] is var behind && OmWhole(rest[..j.Index]) && OmHasBoth(behind) && (OmDayFirst.IsMatch(behind) || OmNameless(rest[..j.Index]))) is { } join)
            {
                parts.Add(rest[..join.Index].Trim());
                rest = rest[(join.Index + join.Length)..].Trim();
            }

            parts.Add(rest);
        }

        if (parts.Count < 2) return message;
        var whole = parts.Select(OmWhole).ToList();
        // "next Thursday 6pm at the park": where it is, and still no name
        var bare = parts.Select((p, i) => whole[i] && (OmNameless(p) || i > 0 && JustWhere(p) is not null)).ToList();
        // a text that was brought ("notes: …") has other parts as well
        if (!bare.Contains(true) || (label is null ? bare.All(b => b) || WorkNow.BringsText(message) : whole.Contains(false))) return message;
        var names = parts.Select((p, i) => whole[i] && !bare[i] && TitleFromSentence(p) is { Length: > 1 and <= 40 } t && !OnlyAsksToAdd(t) && !WhenItEnds.IsMatch(p) && !HourOfIt.IsMatch(t) ? t : null).ToList();
        for (var i = 0; i < parts.Count; i++)
        {
            if (!bare[i]) continue;
            var before = i;
            while (before >= 0 && bare[before]) before--;
            var after = i;
            while (after < parts.Count && bare[after]) after++;
            // the name in front, the label, or the name behind: 「下周一晚上七点和下周四晚上七点瑜伽」
            var its = before >= 0 ? names[before] : label ?? (after < parts.Count ? names[after] : null);
            if (its is null) return message;
            if (JustWhere(parts[i]) is not null && OmWhere.Replace(its, string.Empty).Trim() is { Length: > 1 } only) its = only;   // "yoga at the gym next Monday 7pm, next Thursday 6pm at the park"
            // "Monday 3pm, Wednesday 4pm and Friday 5pm" said on a Friday: the Friday after that Wednesday, not today
            var said = parts[i];
            if (i > 0 && OmDay(parts[i - 1]) is { } last && OmDay(said) is { } day && day.Date < last.Date && WeekdayAlone.IsMatch(day.Text.Trim()) && last.Date - day.Date < TimeSpan.FromDays(7)) said = said.Replace(day.Text, DayText(day.Date.AddDays(7), !zh), StringComparison.Ordinal);
            parts[i] = zh ? said + its : its + " " + said;
        }

        return string.Join(zh ? "，" : ", ", parts);
    }

    private static readonly Regex OmWhere = new(@"\s+(?:at|in|@)\s+[^,]+$|^在[^，在]{1,8}?(?=[上打练吃做学看开跳跑游见聚])|[在@][^，]+$", Loose), OmAdds = new(@"^(?:please\s+)?(?:add|put|schedule|book|remind|set|create|note|help|then|also)\b|^(?:帮我|请|记|加|提醒|安排)", Loose);

    /// <summary>A day and an hour, and maybe more of them behind.</summary>
    private bool OmHasBoth(string part) =>
        RelativeDates.SpelledOut(part, FrameClock().Date) is var plain && ImageEvents.DatesIn(plain, FrameClock().Date).Count > 0 && (IntentFrame.AllTimes(plain).Count > 0 || BareHourIn(plain) is not null);

    // what a day begins with, so that a cut is made only right in front of one
    private static readonly Regex OmDayFirst = new(@"^(?:on\s+|also\s+|again\s+|this\s+|next\s+|the\s+|下下?个?|这个?|本|再|又|也|还有|在)*(?:(?:周|星期|礼拜)[一二三四五六日天末]|[今明后]天|大后天|[今明]晚|\d|(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?\b|today\b|tomorrow\b|tonight\b|tmr\b|day\s+after\b|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b|[一二三四五六七八九十]{1,3}[月号日])", Loose);
}
