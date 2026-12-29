using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, a second set of 68 harder conversations on real models: sentences that lean on something else. The day is that of another entry ("小组会那天中午…", "the day of the group
/// meeting I also …"), the hour is the same as the one just put down, the thing is "the Tuesday one", or the sentence comes in bits ("周五" "下午三点" "开班会"). Each is read as the plain
/// sentence it stands for. Next to it: a thing that has another place now, a hand-in that may come later, and a change the student is not sure of.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex DayOfZh = new(@"(?<x>[^，,。.；;：:？?！!\s]{2,14}?)的?(?:(?:那一?天|当天|同一天)(?!后)|(?<back>[前头]一天|前一(?=晚))|(?<on>后一天|第二天))", Loose),
        DayOfEn = new(@"\b(?:on\s+)?the\s+(?:(?:same\s+)?day\s+(?:of|as)|(?<back>day|evening|night)\s+before|(?<on>day)\s+after)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.;:?!\n]{3,40}?)(?=\s*(?:[,.;:?!]|$)|\s+(?:I|we|there|at|from|until|between|also|can|is|are|do|does|let)\b)", Loose),
        ThatDayToo = new(@"(?:^|(?<=[，,\s]))(?:那一?天|当天|同一天|(?<n>那一?晚上?|当晚))(?=[^，,。？?]{2,})|\b(?:on\s+)?(?:that|the)\s+same\s+day\b|\b(?:on\s+)?that\s+day\b(?!\s+(?:of|when|that|we|I|you|he|she|they|it|before|after)\b)|\b(?:on\s+|in\s+)?(?:that|the\s+same)\s+(?:same\s+)?(?<part>morning|afternoon|evening|night)\b", Loose),
        TheDaysOne = new(@"\b(?:the|that|my)\s+(?<day>(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow)(?:['’]s)?\s+(?:one|thing|entry|appointment|slot)\b|\bthe\s+one\s+on\s+(?<day>(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b", Loose),
        OnlyPicks = new(@"\b(?:no|nope|not|that|this|it|its|is|was|sorry|oops|wait|actually|i|mean|meant|oh|ok(?:ay)?|the|please|one|and|but|you|me|change|move|pick|take)\b|[\s\p{P}]", Loose),
        SameHour = new(@"(?:还是|也是|也|在)?(?:同一?个?时间|同样的?时间|一样的?时间|老时间|那个时间)|\b(?:at\s+)?(?:the\s+)?same\s+(?:time|hour)\b", Loose),
        NextDay = new(@"第二天|隔天|次日|\b(?:on\s+)?the\s+(?:day\s+after(?!\s+(?:tomorrow|the|that|my))|next\s+day|following\s+day)\b", Loose),
        OneMore = new(@"^\s*(?:(?:还有|再|另外)(?:帮我)?(?:加|来|记|排|添)?(?:上)?一?[个条次场件]|再(?:帮我)?(?:加|来|记|排|添)(?:上)?|(?:(?:and|also|add|oh)\s+)*(?:one\s+more|another(?:\s+one)?)(?=\s*[,:]))\s*[，,:：]?\s*", Loose),
        OnlyWith = new(@"^(?:(?:和|跟|与)(?<who>[^，,。\s]{1,8}?)(?:的)?|with\s+(?<who>[^,.;?!]{2,30}?))$", Loose),
        WithWho = new(@"(?<=[和跟与])(?<who>[^，,。\s]{1,4}?)(?=一起|吃|见|开|看|去|打|聊|对|喝|逛|讨论|约|$)|(?<=\bwith\s+)(?<who>.+)$", Loose),
        XToWhen = new(@"^\s*(?<fix>(?:(?:actually|no|nah|wait|sorry|hmm+|oh|ok(?:ay)?|so|and)[,\s]+)*)(?:the\s+|my\s+|our\s+)?(?<x>[^,.;:?!\n]{2,40}?)\s+(?<prep>to|on|at|for)\s+(?<when>[^,.;:?!\n]{2,40}?)(?<more>\s+(?:instead|please|then))?(?<tail>[,.;][^\n]*)?$", Loose),
        MoreTimeZh = new(@"(?<![不没])(?:可以|能|准|准许|允许|同意|答应|批准?|让(?:我们?)?)了?[^，,。；;？?\n]{0,14}?(?:再)?(?:晚|迟|拖|延期?|宽限)(?:交|提交)?(?<n>[一两二三四五六七八九十]|\d{1,2})(?:个)?(?<u>天|周|星期|礼拜)(?:再)?(?:交|提交|上交)?(?:了|的)?\s*[。！!]*\s*$|(?:延期|宽限|延长)了?(?<n>[一两二三四五六七八九十]|\d{1,2})(?:个)?(?<u>天|周|星期|礼拜)", Loose),
        MoreTimeEn = new(@"\b(?:can|may|could)\s+(?:be|come|go\s+in)\s+(?:handed\s+in\s+|submitted\s+)?(?<n>an?|one|two|three|four|five|\d{1,2})\s+(?<u>days?|weeks?)\s+late(?:r)?\b|\b(?:got|gave|given|has|have|with)\b[^.?!\n]{0,40}?\b(?<n>an?|one|two|three|four|five|\d{1,2})[\s-]+(?<u>day|week)s?\s+extension\b|\bextended\s+by\s+(?<n>an?|one|two|three|four|five|\d{1,2})\s+(?<u>days?|weeks?)\b", Loose);

    /// <summary>What the program put down or changed last, within two turns.</summary>
    private WaitingItem? LastPut() => _lastMade is var (items, turn) && _turnNo - turn <= 2 && items.Count > 0 ? items[^1] : null;

    /// <summary>The sentence with the day, the hour or the thing in it that it only says by another one; as it is when it leans on nothing.</summary>
    private async Task<string> LeansAsync(string message, CancellationToken ct)
    {
        if (message.Length is < 3 or > 160 || message.Contains('\n') || WorkNow.WantsText(message) || WorkNow.BringsText(message) || PartOfText.IsMatch(message)) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        message = await DayOfThatAsync(message, english, ct).ConfigureAwait(false);
        if (CurrentFrame is { Waiting: not "none" }) return message;
        message = TimeForIt(await BeforeThatAsync(DayAfter(await LengthenAsync(message, ct).ConfigureAwait(false)), ct).ConfigureAwait(false), english);
        message = EitherDay(LikeTheLast(RemindedToDoIt(message, english), english), english);
        return english ? await MoreTimeAsync(await XToWhenAsync(message, ct).ConfigureAwait(false), true, ct).ConfigureAwait(false) : await MoreTimeAsync(message, false, ct).ConfigureAwait(false);
    }

    /// <summary>An hour nobody has to be asked about: 上午11:30, 11:30am.</summary>
    private static string Plainly(TimeOnly at, bool english) => english ? at.ToString("h:mmtt", CultureInfo.InvariantCulture).ToLowerInvariant()
        : (at.Hour < 12 ? "上午" : at.Hour == 12 ? "中午" : string.Empty) + at.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static readonly Regex DoItThenZh = new(@"把(?<x>[^，,。；;]{1,14}?)(?:给|都)?(?<v>[写做弄改看读背交练画填])(?:完|好|出来|掉|了)[^，,。；;]{0,6}[，,。；;]\s*(?:所以|那|就|你)?(?:记得|帮我|请|麻烦)?提醒我(?<when>[^，,。；;]{2,14}?)(?:去|来|要|得|就)?\k<v>(?:一下|它|完)?[。！!\s]*$", Loose),
        DoItThenEn = new(@"\b(?:finish|complete|write|do|prepare|read|submit|hand\s+in|revise|edit|print)\s+(?:writing\s+|reading\s+|preparing\s+)?(?<x>(?:the|my|our)\s+[^,.;:]{2,30}?)\s*[,.;:]?\s+(?:(?:and|so|then)\s+)*(?:please\s+)?remind\s+me\s+to\s+(?<v>[a-z]+(?:\s+(?:on|in))?)\s+it\s+(?<when>[^,.;:]{3,40}?)[.!\s]*$", Loose);

    /// <summary>「小组会前我得先把演讲稿写完，提醒我二十九号晚上写」, "…finish the speech, remind me to write it on the 29th": what "it" is stands in the clause before.</summary>
    private string RemindedToDoIt(string message, bool english) => (english ? DoItThenEn : DoItThenZh).Match(message) is { Success: true } m && (SaysDay(m.Groups["when"].Value) || IntentFrame.DayOnly(m.Groups["when"].Value, FrameClock().Date) is not null)
        ? english ? $"remind me to {m.Groups["v"].Value} {m.Groups["x"].Value} {m.Groups["when"].Value}" : $"提醒我{m.Groups["when"].Value}{m.Groups["v"].Value}{m.Groups["x"].Value}" : message;

    private static readonly Regex MayBe = new(@"可能|也许|说不定|或许|兴许|没准|不然|要不|或者?|\b(?:might|may|maybe|perhaps|possibly|or|either|probably|could)\b", Loose),
        MayBeLead = new(@"^\s*(?:(?:我|I|we)\s*)?(?:可能|也许|说不定|或许|兴许|没准|might|may|maybe|perhaps|possibly|either|could)\s*(?:会|要|得|是)?\s*", Loose),
        MayBeRest = new(@"也|可能|也许|说不定|或许|兴许|没准|不然就?|要不就?|或者?|会|要|得|是|就|再|去|来|做|弄|吧|呢|都行|也行|也可以|\b(?:or|might|may|maybe|perhaps|possibly|either|probably|could|be|it|do|go|on|instead|then|the|will)\b|[\s\p{P}]", Loose);

    /// <summary>The turn whose sentence left two days open: a plan by its form, also on a computer without a model.</summary>
    private int _twoDays = -1;

    /// <summary>「可能明天去医院，也可能后天去」, "might go to the clinic tomorrow, or maybe Saturday": one thing and two days to choose from; a small model took the first one, or repeated the sentence.</summary>
    private string EitherDay(string message, bool english)
    {
        if (AsksByForm(message) || Clause.Split(message).Select(c => c.Trim()).Where(c => c.Length > 0).ToList() is not [var a, var b] || !MayBe.IsMatch(b) || !MayBe.IsMatch(a) && !Regex.IsMatch(b, @"可能|也许|\bmaybe\b|\bperhaps\b", Loose)) return message;
        var today = FrameClock().Date;
        if (ImageEvents.DatesIn(a, today) is not [var first] || ImageEvents.DatesIn(b, today) is not [var second] || first.Date.Date == second.Date.Date || HourSaid.IsMatch(b)) return message;
        // nothing of its own in the second clause: what it is stands in the first
        if (MayBeRest.Replace(IntentFrame.WithoutDatesAndTimes(b), string.Empty) is { Length: > 0 } left && !a.Contains(left, StringComparison.OrdinalIgnoreCase)) return message;
        var days = english ? $"{DayText(first.Date, true)} or {DayText(second.Date, true)}" : $"{DayText(first.Date, false)}或者{DayText(second.Date, false)}";
        _twoDays = _turnNo;
        return MayBeLead.Replace(a, string.Empty).Replace(first.Text, days, StringComparison.OrdinalIgnoreCase);
    }

    private static string DayText(DateTime day, bool english) => english ? day.ToString("d MMMM", CultureInfo.InvariantCulture) : $"{day.Month}月{day.Day}日";

    /// <summary>"小组会那天", "the day of the group meeting", "that same day"; and "the Tuesday one" when that day has one entry.</summary>
    private async Task<string> DayOfThatAsync(string message, bool english, CancellationToken ct)
    {
        // 「羽毛球那天要晚半小时才开始」 is about the badminton itself, not about its day
        if ((english ? DayOfEn : DayOfZh).Match(message) is { Success: true } m && m.Groups["x"].Value is var x && !SaysDay(x)
            && ShiftSaid(message) is null && !MovedSaid.IsMatch(message[(m.Index + m.Length)..]) && !SaysCancelled(message))
        {
            var ahead = await AheadAsync(ct).ConfigureAwait(false);
            // 「期中考试那天」 of an entry called "ABC101 Midterm Exam: venue and time"
            var its = OtherTongue.Of(x, ahead.Select(a => a.Title).Distinct().ToList());
            var fit = ahead.Select(a => (a.Day, Fit: its == x ? NamedIn(x, a.Title, strict: false) : SaidWhole(its, a.Title) ? its.Length : 0)).Where(a => a.Fit > 0).ToList();
            if (fit.Count > 0 && fit.Where(f => f.Fit == fit.Max(b => b.Fit)).Select(f => f.Day.Date).Distinct().ToList() is [var day])
            {
                // 「期中考试前一天晚上」, "the evening before the midterm"
                day = day.AddDays(m.Groups["back"].Success ? -1 : m.Groups["on"].Success ? 1 : 0);
                return message[..m.Index] + (english ? "on " : string.Empty) + DayText(day, english) + (m.Groups["back"].Value is "evening" or "night" ? " in the evening" : string.Empty) + message[(m.Index + m.Length)..];
            }
        }

        // "那天晚上八点还要看电影" after a card: the day of that card. A question about it is read where the days are asked about
        if (!AsksByForm(message) && HourSaid.IsMatch(message) && ThatDayToo.Match(message) is { Success: true } that && DaySpokenOf() is { } last)
            return message[..that.Index] + (english ? "on " : string.Empty) + DayText(last, english) + (that.Groups["n"].Success ? "晚上" : that.Groups["part"].Value is { Length: > 0 } part ? part.Equals("night", StringComparison.OrdinalIgnoreCase) ? " at night" : $" in the {part.ToLowerInvariant()}" : string.Empty)
                   + message[(that.Index + that.Length)..];

        // "no, the one on Monday" says which of two was meant, and is read by what was asked or changed just before
        if (english && TheDaysOne.Match(message) is { Success: true } one && OnlyPicks.Replace(message.Remove(one.Index, one.Length), string.Empty).Length > 0 && ImageEvents.DatesIn(one.Groups["day"].Value, FrameClock().Date) is [var on])
        {
            var iso = on.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (await Schedule.ListRangeAsync(iso, iso, ct).ConfigureAwait(false) is [var only])
                return message[..one.Index] + "the " + PlannerTools.SplitPlace(PlannerTools.Shown(only)).Title + ((await EntriesNamedAsync(PlannerTools.Shown(only), ct).ConfigureAwait(false)).Count > 1 ? " on " + DayText(on.Date, true) : string.Empty) + message[(one.Index + one.Length)..];
        }

        return message;
    }

    /// <summary>"再加一个，后天同一时间和阿明" after "明天晚上六点和小林吃饭": the hour, the day and what they do are those of the card just put down.</summary>
    private string LikeTheLast(string message, bool english)
    {
        if (LastPut() is not { } last || message.Length > 80 || AsksByForm(message) || MovedSaid.IsMatch(message) || AsksToDelete(message)) return message;
        var (more, today) = (OneMore.Match(message), FrameClock().Date);
        var rest = more.Success ? message[more.Length..] : message;
        var before = rest;
        if (last.Start is { } at && SameHour.IsMatch(rest) && !HourSaid.IsMatch(SameHour.Replace(rest, " "))) rest = SameHour.Replace(rest, english ? $" at {Plainly(at, true)} " : Plainly(at, false), 1);
        if (NextDay.IsMatch(rest) && ImageEvents.DatesIn(rest, today).Count == 0) rest = NextDay.Replace(rest, (english ? "on " : string.Empty) + DayText(last.Day.ToDateTime(TimeOnly.MinValue).AddDays(1), english), 1);
        if (!more.Success && rest == before || !SaysWhen(rest)) return message;
        rest = Regex.Replace(rest, @"\s{2,}", " ").Trim();
        // "with Ana" alone: the same as with the other one
        var left = HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(rest), " ").Trim(' ', '，', ',', '。', '.', '！', '!');
        left = Regex.Replace(left, @"^(?:(?:at|on)\s+)+|(?:\s+(?:at|on))+$", string.Empty, Loose).Trim();
        var title = left.Length == 0 && more.Success ? last.Title : OnlyWith.Match(left) is { Success: true } w && WithWho.IsMatch(last.Title) ? WithWho.Replace(last.Title, w.Groups["who"].Value.Trim(), 1) : null;
        if (title is null) return rest == before ? message : rest;
        if (left.Length > 0) rest = rest.Replace(left, " ", StringComparison.Ordinal);
        rest = Regex.Replace(rest, @"\s{2,}", " ").Trim(' ', '，', ',', '。', '.', '！', '!');
        return english ? $"{title} {rest}" : rest + title;
    }

    /// <summary>"Group meeting to Friday 10am", "actually Ana on Sunday": an order without its verb, about a thing that is there.</summary>
    private async Task<string> XToWhenAsync(string message, CancellationToken ct)
    {
        if (message.Length > 120 || XToWhen.Match(message) is not { Success: true } m || Ordering.IsMatch(message) || AsksByForm(m.Groups["x"].Value + " " + m.Groups["when"].Value)) return message;
        var (x, when) = (m.Groups["x"].Value.Trim(), m.Groups["when"].Value.Trim());
        if (!SaysWhen(m.Groups["prep"].Value + " " + when) || ContentOf(HourSaid.Replace(" at " + IntentFrame.WithoutDatesAndTimes(when), " ")).Length > 2) return message;
        var fixes = m.Groups["more"].Value.Contains("instead", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(m.Groups["fix"].Value, @"\b(?:actually|no|nah|wait|sorry)\b", Loose);
        var names = await NamesThereAsync(ct).ConfigureAwait(false);
        var named = m.Groups["prep"].Value.Equals("to", StringComparison.OrdinalIgnoreCase) ? names.Where(n => SaidWhole(x, n) && ContentOf(x).Length <= ContentOf(n).Length + 3).ToList()
            : fixes ? names.Where(n => NamedIn(x, n, strict: false) > 0 && ContentOf(x).Length <= ContentOf(n).Length).ToList() : [];
        return named.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? $"move {x} to {when}{m.Groups["tail"].Value}" : message;
    }

    /// <summary>"实验报告老师说可以晚两天交", "a two-day extension for the lab report": the day it is due is that much later.</summary>
    private async Task<string> MoreTimeAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 90 || AsksByForm(message) || NotAChange.IsMatch(message) || (english ? MoreTimeEn : MoreTimeZh).Match(message) is not { Success: true } m) return message;
        var fit = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && TaskDue.TryParse(t.Due, out _, out _)).Select(t => (t.Title, Fit: NamedIn(message, t.Title, strict: false))).Where(t => t.Fit > 0).ToList();
        if (fit.Count == 0 || fit.Where(f => f.Fit == fit.Max(b => b.Fit)).Select(f => f.Title).Distinct().ToList() is not [var title]) return message;
        var word = m.Groups["n"].Value.ToLowerInvariant();
        var n = int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var digits) ? digits : word is "a" or "an" ? 1 : english ? (int)EnglishNumber(word) : SpokenTimes.NumberIn(word) ?? 0;
        if (Regex.IsMatch(m.Groups["u"].Value, "^(?:week|周|星期|礼拜)", Loose)) n *= 7;
        return n is < 1 or > 60 ? message : english ? $"push {title} back by {n} days" : $"把{title}推迟{n}天";
    }

    // the sentence in bits -------------------------------------------------------------------------------------------------------------------------------------------------------

    private (string Said, int Turn)? _bits;

    /// <summary>This turn's sentence is a day and an hour said in bits, and nothing else: something is to be put down then.</summary>
    private bool _onlyWhen;

    private static readonly Regex NoBit = new(@"总结|解释|翻译|讲讲|讲一下|帮我写|帮我看|怎么|什么|为什么|谢谢|算了|不用|不要|\b(?:summari[sz]e|explain|translate|write|draft|thanks?|never\s*mind|forget|cancel|what|how|why)\b", Loose);

    /// <summary>"周五", then "下午三点", then "开班会": a day or an hour alone is kept for the next sentence; a day alone is also answered with what it has.</summary>
    private async Task<(ChatReply? Asked, string Message)> BitsAsync(string message, CancellationToken ct)
    {
        var before = _bits is var (kept, turn) && _turnNo - turn == 1 ? kept : null;
        (_bits, _onlyWhen) = (null, false);
        if (message.Length > 40 || message.Contains('\n') || AsksByForm(message) || CurrentFrame is { Waiting: not "none" } || _changeWhen is not null || _changeAsk is not null || NoBit.IsMatch(message) || ChangesSomething(message)) return (null, message);
        var english = !message.Any(SearchTerms.IsCjk);
        if (before is not null && english != before.Any(SearchTerms.IsCjk) && !(SaysDay(before) && SaysDay(message))) message = english ? before + " " + message : before + message;
        else if (before is not null) before = null;
        if (!SaysWhen(message) || ContentOf(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes((english ? "at " : string.Empty) + message), " ")).Length > (english ? 2 : 0)) return (null, message);
        // right after a card or a change it says when that one is to be; right after a question about the days it is the next question
        if (before is null && (CurrentFrame is { } f && PendingStaged(f).Count > 0 || _lastMade is { } made && _turnNo - made.Turn <= 2 || _lastAtOnce is { } moved && _turnNo - moved.Turn <= 2 || _dayAsked is not null)) return (null, message);
        var hour = HourSaid.IsMatch((english ? "at " : string.Empty) + message) || IntentFrame.AllTimes(message).Count > 0;
        if (hour && SaysDay(message))
        {
            (_dayAsked, _dayListed, _onlyWhen) = (null, null, before is not null);   // both: only the name is missing, and T3 asks for it
            return (null, message);
        }

        _bits = (message, _turnNo);
        if (hour)
        {
            Remember(message, FrameMessages.T220(message), true, unsent: true);
            return (FrameReply(FrameMessages.T220(message)), message);
        }

        if (await DayAskedAsync(english ? $"what do I have {(Regex.IsMatch(message, "^(?:on|to|tomorrow|next|this)", Loose) ? string.Empty : "on ")}{message}?" : message + "有什么安排", ct).ConfigureAwait(false) is not { } day) return (null, message);
        return (day with { Answer = day.Answer + "\n" + FrameMessages.T219() }, message);
    }

    // another place, and a change nobody is sure of ----------------------------------------------------------------------------------------------------------------------------------

    private const string Online = @"腾讯会议|Zoom|Teams|Google\s*Meet|钉钉|飞书|Webex";

    private static readonly Regex PlaceSaidZh = new(@"^\s*(?:把|给)?(?<x>[^，,。；;？?\n]{2,30}?)的?(?:(?:加(?:上|一?个|一下)?|补(?:上|一?个|一下)?|写上)地[点方]|地[点方](?:是|在|就在|定在|改(?:到|成|在)|换(?:到|成)))\s*[，,：:]?\s*(?:在|是|就在|定在)?\s*(?<p>[^，,。；;？?！!\n]{2,20}?)(?:吧|了|好了)?[。！!\s]*$"
            + @"|^\s*(?:把)?(?<x>[^，,。；;？?\n]{2,30}?)(?:也|都|就)?(?:改(?:成|到|为|在)?|换(?:成|到)?|转(?:成|到)?|是|在)(?<p>线上|线下|网上|" + Online + @")(?:开|进行|上)?(?:了|吧)?(?:[，,]\s*(?:用|在|走|是)?\s*(?<via>" + Online + @"|微信)(?:开|上)?)?[。！!\s]*$", Loose),
        PlaceSaidEn = new(@"^\s*(?:(?:so|and|ok(?:ay)?|btw|oh)[,\s]+)*(?:the\s+|my\s+|our\s+)?(?<x>[^,.;:?!\n]{3,40}?)\s+(?:(?:is|will\s+be|['’]s)\s+(?:now\s+)?(?:at|in)\s+(?!\d{1,2}(?:[:.]\d{2})?\s*(?:now\b|instead\b|then\b|[ap]\.?m\b|o['’]?clock\b))(?!\d{1,2}\b(?!\s*[A-Za-z]{3}))(?<p>[^,.;:?!\n]{2,30}?)\s+(?:now|instead)|(?:is|was)\s+(?:now\s+)?(?:at|in)\s+(?<p>(?-i:[A-Z])[^,.;:?!\n]{1,30}?)\s+now|(?:has\s+|was\s+|is\s+|got\s+)?(?:been\s+)?moved\s+to\s+(?<p>(?:the\s+)?[A-Za-z][^,.;:?!\n]{1,30}?)|(?:is|will\s+be|goes|has\s+gone)\s+(?:now\s+)?(?<p>online)(?:\s+now)?|(?:is|will\s+be|['’]s|goes|moved)\s+(?:now\s+)?(?:on|via|over|to)\s+(?<p>zoom|(?:ms\s+|microsoft\s+)?teams|google\s+meet|webex|discord)(?:\s+(?:now|instead))?|(?:is|will\s+be|['’]s)\s+(?:going\s+to\s+be\s+)?(?:at|in)\s+(?<q>(?:the\s+)?[A-Za-z][^,.;:?!\n]{1,30}?))(?:,?\s*(?:on|via|using|over)\s+(?<via>" + Online + @"))?[.!\s]*$"
            + @"|^\s*(?:please\s+)?(?:add|set|put)\s+(?:the\s+|a\s+)?(?:place|location|venue)\s+(?:of|for|to)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.;:?!\n]{3,40}?)\s*(?:\s+to|\s+as|\s+is|:|,)\s*(?:at\s+|in\s+)?(?<p>[^,.;:?!\n]{2,30}?)[.!\s]*$", Loose);

    // 「在图书馆开」, "and it's in the library" right after a card or an entry: only where, and nothing of what
    private static readonly Regex PlaceAloneZh = new(@"^\s*(?:(?:那|对了|哦|嗯|还有|就)[，,\s]*)*(?:它|这个|那个|会)?(?:的?(?:地[点方]|位置)(?:是|在|就在|定在|改(?:到|成|在|为)|换(?:到|成|在))|是在|就在|在|去)\s*(?<p>家(?=[里吧。！!\s]|$)|[^，,。；;？?！!\n]{2,18}?)(?:里面?|那边|那里)?(?:开会?|上课?|进行|见面?|碰头|集合|举行|考)?(?:吧|哦|哈|啊|呢|的|啦)?[。！!\s]*$", Loose),
        PlaceAloneEn = new(@"^\s*(?:(?:and|so|oh|btw|also|ok(?:ay)?|well)[,\s]+)*(?:(?:it|that)(?:['’]?s|\s+is|\s+will\s+be|\s+takes\s+place)\s+|(?:the\s+)?(?:place|venue|location)\s+is\s+|we(?:['’]re|\s+are|\s+will)?\s+meet(?:ing)?\s+|(?:let['’]?s\s+)?(?:put|make|have|do|hold|set)\s+(?:it|that|this)\s+|let['’]?s\s+(?:meet|eat|go)\s+)?(?:at|in)\s+(?<p>(?:the\s+|our\s+|my\s+)?[^,.;:?!\n]{2,30}?)[.!\s]*$", Loose),
        // "change the place to DK B", "the venue is DK C": the word itself says that it is a place
        PlaceNewEn = new(@"^\s*(?:(?:and|so|oh|btw|also|ok(?:ay)?|well|please|no|wait|actually|sorry|(?:can|could)\s+(?:you|we))[,\s]+)*(?:(?:change|set|update|switch|move|make)\s+(?:the\s+|its\s+|that\s+)?(?:place|venue|location|room)\s+(?!(?:of|for)\b)(?:to\s+|as\s+)?|(?:the\s+|its\s+|new\s+)*(?:place|venue|location|room)\s*(?:is|will\s+be|should\s+be|:)\s*(?:now\s+)?)(?:at\s+|in\s+)?(?<p>(?:the\s+|our\s+|my\s+)?[^,.;:?!\n]{2,30}?)(?:\s+(?:please|instead|now))?[.!?\s]*$", Loose),
        IsPlaceZh = new(@"(?:馆|教室|楼|室|厅|堂|餐厅|饭店|酒店|咖啡|店|吧|校区|门口|校门|操场|球场|场|宿舍|公寓|中心|公园|医院|诊所|站|商场|超市|家|学校|大学|学院|线上|网上|楼下|楼上|星巴克|麦当劳|肯德基|海底捞|[A-Za-z]+\s*\d+|\d{3,4})$", Loose),
        IsPlaceEn = new(@"\b(?:room|hall|lab|library|office|cent(?:re|er)|building|block|campus|cafe|café|caffe|gate|entrance|counter|canteen|cafeteria|gym|clinic|hospital|school|station|airport|studio|theat(?:re|er)|house|park|mall|street|road|lobby|lounge|dorm|hostel|court|field|pool|restaurant|bar|pub|church|museum|starbucks|online|dk|floor|foyer|classroom|faculty|home|flat|apartment|hotel|temple|mosque|beach|market|stadium|arena|garden|zoo|bank|shop|store)\b|^(?!(?:the\s+)?(?:first|second|third|last|same|right|wrong|other)\b)\S.*\splace$|^(?:the\s+)?[A-Z]{1,4}\s?\d{1,4}$", Loose),
        NoPlaceAtAll = new(@"\b(?:calendar|folders?|lists?|files?|notes?|tasks?|hours?|minutes?|mins?|days?|weeks?|months?|years?|time|general|english|chinese|case|fact|morning|afternoon|evening|night|noon|least|once|all|person|advance|total|i|we|you|he|she|they|is|are|was|were|has|have|had|will)\b", Loose);

    /// <summary>The place, when that is all the sentence says; null for anything else ("in the morning", "in 2 hours").</summary>
    private string? PlaceAlone(string message)
    {
        var chinese = message.Any(SearchTerms.IsCjk);
        if (message.Length <= 40 && SlOnline.Match(message) is { Success: true } online)   // "on teams", 「在腾讯会议」
            return Regex.Replace(online.Groups["p"].Value.Trim(), @"^(?:zoom|(?:ms\s+|microsoft\s+)?teams|google\s*meet|webex|discord|whatsapp|skype)$",
                m => Regex.Replace(m.Value.ToLowerInvariant(), @"^ms(?=\s)|\b[a-z]", c => c.Value.ToUpperInvariant()).Replace("Whatsapp", "WhatsApp", StringComparison.Ordinal), Loose);
        if (!chinese && message.Length <= 80 && PlaceNewEn.Match(message) is { Success: true } said && said.Groups["p"].Value.Trim() is var its)
            return !FxPlaceWord.IsMatch(its) && FxHowItIs.IsMatch(its) || SaysDay(its) || HourSaid.IsMatch(its) || ImageEvents.TimeOf(its) is not null || !its.Any(char.IsAsciiLetter) || Regex.IsMatch(its, @"^(?:the\s+)?(?:same|different|not|unknown|tba|tbd|free|full|closed|changed?|wrong|right|ok(?:ay)?)\b", Loose) ? null : its;
        if (message.Length > 60 || message.Contains('\n') || (chinese ? PlaceAloneZh : PlaceAloneEn).Match(message) is not { Success: true } m) return null;
        var place = m.Groups["p"].Value.Trim();
        return SaysDay(message) || HourSaid.IsMatch(message) || ImageEvents.TimeOf(place) is not null || !(chinese ? IsPlaceZh : IsPlaceEn).IsMatch(place) || !chinese && NoPlaceAtAll.IsMatch(place) ? null : place;
    }

    /// <summary>12-25, on the built-in model: "and it's in the library" after the card of a meeting was answered "still waiting: click confirm", and the place was gone.</summary>
    private async Task<ChatReply?> PlaceAloneAsync(string message, CancellationToken ct)
    {
        var chinese = message.Any(SearchTerms.IsCjk);
        if (CurrentFrame is { Waiting: not "none" } || AsksByForm(message) || NotAChange.IsMatch(message) || WorkNow.WantsText(message) || PlaceAlone(message) is not { } place) return null;
        if (CurrentFrame is { IsTask: false, StagedIds.Count: > 0 } open && PendingStaged(open) is { Count: > 0 } cards)
        {
            open.LastUsed = FrameClock();
            return cards.Count == 1 ? ReviseCard(cards[0].Id, new PendingRevision(message, null, null, null, null, false, null, Place: place)) : null;
        }

        var called = _lastAtOnce is { } moved && _turnNo - moved.Turn <= 2 && (_lastMade is not { } made || made.Turn < moved.Turn) ? moved.Title : LastPut() is { Kind: "block", Title: { Length: > 0 } name } ? name : null;
        return called is { Length: > 0 } title ? await PlaceSaidAsync(chinese ? $"{title}的地点是{place}" : $"set the place of {title} to {place}", ct).ConfigureAwait(false) : null;
    }

    /// <summary>「跨年聚餐加个地点，在海底捞」, "New Year dinner is at Nando's now", 「对进度那个改线上了，用腾讯会议」: only the place, of one entry that is there.</summary>
    private async Task<ChatReply?> PlaceSaidAsync(string message, CancellationToken ct)
    {
        if (message.Length > 100 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || AsksByForm(message) || NotAChange.IsMatch(message) || WorkNow.WantsText(message)
            || (message.Any(SearchTerms.IsCjk) ? PlaceSaidZh : PlaceSaidEn).Match(message) is not { Success: true } m) return null;
        // "the haircut is at the campus salon": no "now" in it, so the words behind it have to be a place
        if (m.Groups["q"].Success && (!IsPlaceEn.IsMatch(m.Groups["q"].Value) || NoPlaceAtAll.IsMatch(m.Groups["q"].Value))) return null;
        var (x, place, today) = (m.Groups["x"].Value.Trim(), m.Groups["via"].Success ? m.Groups["via"].Value : (m.Groups["q"].Success ? m.Groups["q"] : m.Groups["p"]).Value.Trim(), FrameClock().Date);
        place = Regex.Replace(place, @"^(?:zoom|(?:ms |microsoft )?teams|google meet|webex|discord)$", s => string.Join(' ', s.Value.Split(' ').Select(w => w.Equals("ms", StringComparison.OrdinalIgnoreCase) ? "MS" : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant())), Loose);
        if (place.Length == 0 || SaysDay(place) || HourSaid.IsMatch(place) || ImageEvents.TimeOf(place) is not null) return null;
        var (words, days) = (IntentFrame.WithoutDatesAndTimes(x), ImageEvents.DatesIn(x, today).Select(d => d.Date.Date).ToList());
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var there = (await Schedule.ListRangeAsync(Iso(today), Iso(today.AddDays(120)), ct).ConfigureAwait(false))
            .Where(b => days.Count == 0 || days.Any(d => Iso(d) == b.Date)).Select(b => (Block: b, Fit: NamedIn(words, PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title, strict: false))).Where(b => b.Fit > 0).ToList();
        if (there.Count == 0)
        {
            // 「理发的地点是南门理发店」 of a card that still waits, with another one put down after it (12-25)
            var cards = Gate.Pending().Where(p => p.Changes is [{ Target: PlannerTools.TargetScheduleAdd }] && (days.Count == 0 || days.Any(d => Iso(d) == Field(p.Payload, "date"))))
                .Select(p => (p.Id, Fit: NamedIn(words, PlannerTools.SplitPlace(Field(p.Payload, "title")).Title, strict: false))).Where(c => c.Fit > 0).ToList();
            return cards.Count > 0 && cards.Where(c => c.Fit == cards.Max(o => o.Fit)).ToList() is [var waits] ? ReviseCard(waits.Id, new PendingRevision(message, null, null, null, null, false, null, Place: place)) : null;
        }

        if (there.Where(b => b.Fit == there.Max(o => o.Fit)).Select(b => b.Block).ToList() is not [var its]) return null;
        var target = new ChangeTarget(null, PlannerTools.Told(its), DateTime.Parse(its.Date, CultureInfo.InvariantCulture), its.Start ?? string.Empty, its.End ?? string.Empty, Block: its);
        return await ChangeTargetAsync(target, new PendingRevision(message, null, null, null, null, false, null, Place: place), BareTitle(target), message, ct).ConfigureAwait(false);
    }

    private static readonly Regex ToAClass = new(@"^\s*(?:各位|同学们|大家好|dear\b|hi\s+(?:all|everyone)|hello\s+(?:all|everyone)|salam\b)", Loose);

    /// <summary>
    /// 「本周三的 ABC123 讲座上课地点改到主楼201，时间不变」 (12-25, design 63 B10): asked "to when?" before. Said by the student it is changed at once like any change of theirs; a line written to a whole class is a notice
    /// and waits under To confirm.
    /// </summary>
    private async Task<ChatReply?> RoomSaidAsync(string message, CancellationToken ct)
    {
        if (message.Length > 200 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || AsksByForm(message) || NotAChange.IsMatch(message) || WorkNow.WantsText(message)) return null;
        var today = FrameClock().Date;
        if (ChangeNotice.Read(null, message, today) is not { OnlyPlace: true } change) return null;
        var found = await Notices.FindAsync(change, today, ct).ConfigureAwait(false);
        if (found.Fit != NoticeChanges.Fit.One) return null;
        if (ToAClass.IsMatch(message) || found.Targets[0].Block is not { } its) return await StageNoticeAsync(change, found.Targets[0], "text", ct).ConfigureAwait(false);
        var target = new ChangeTarget(null, PlannerTools.Told(its), DateTime.Parse(its.Date, CultureInfo.InvariantCulture), its.Start ?? string.Empty, its.End ?? string.Empty, Block: its);
        return await ChangeTargetAsync(target, new PendingRevision(message, null, null, null, null, false, null, Place: change.Place), BareTitle(target), message, ct).ConfigureAwait(false);
    }

    private static readonly Regex NotSure = new(@"好像|似乎|听说|貌似|不确定|不太确定|不清楚|拿不准|说不定|可能|也许|\b(?:I\s+think|not\s+(?:quite\s+|really\s+|too\s+)?sure|maybe|might\s+(?:have|be)|may\s+have|apparently|I\s+heard|seems?|no\s+idea\s+if|they\s+say)\b", Loose),
        GotMoved = new(@"改|换|挪|推|调|延|提前|变|取消|\b(?:moved?|changed?|pushed|shifted|rescheduled|postponed|delayed|cancell?ed|off)\b", Loose);

    /// <summary>「补课好像改时间了，我也不确定」: nothing is changed on a rumour; the program says how it stands.</summary>
    private async Task<ChatReply?> PerhapsButAsync(string message, CancellationToken ct)
    {
        if (message.Length > 100 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || AsksByForm(message) || !NotSure.IsMatch(message) || !GotMoved.IsMatch(message) || SaysDay(message) || HourSaid.IsMatch(message)
            || ShiftSaid(message) is not null || WorkNow.WantsText(message) || PutsIn.IsMatch(message)) return null;
        var fit = (await AheadAsync(ct).ConfigureAwait(false)).Select(a => (a.Title, a.Line, Fit: NamedIn(message, a.Title, strict: false))).Where(a => a.Fit > 0).ToList();
        if (fit.Count == 0 || fit.Where(f => f.Fit == fit.Max(b => b.Fit)).ToList() is not { Count: <= 3 } best || best.Select(b => b.Title).Distinct().Count() > 1) return null;
        return Listed(message, FrameMessages.T221(best.Select(b => b.Line).ToList()), best.Select(b => b.Line).ToList());
    }

    private static readonly Regex WhenOfIt = new(@"几点|什么时候|啥时候|哪一?天|几[号日]|\b(?:when|what\s+(?:time|day))\b", Loose),
        QuestionCut = new(@"[，,；;？?]+\s*|\s+(?:and|also)\s+|还有|以及", Loose);

    /// <summary>「牙医几点，明天羽毛球又是几点」, "what time is the dentist and what time is badminton tomorrow?": each question names one thing.</summary>
    private async Task<ChatReply?> WhensAsync(string message, CancellationToken ct)
    {
        if (message.Length > 120 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || WhenOfIt.Matches(message).Count < 2 || WorkNow.WantsText(message) || PortalTools.IsPortalQuestion(message)) return null;
        var parts = QuestionCut.Split(message).Where(p => p.Trim().Length > 0).ToList();
        if (parts.Count is < 2 or > 4 || parts.Any(p => !WhenOfIt.IsMatch(p))) return null;
        var (ahead, today, found) = (await AheadAsync(ct).ConfigureAwait(false), FrameClock().Date, new List<(DateTime Day, string Line)>());
        foreach (var part in parts)
        {
            var days = ImageEvents.DatesIn(part, today).Select(d => d.Date.Date).ToList();
            var fit = ahead.Where(a => days.Count == 0 || days.Contains(a.Day.Date)).Select(a => (a.Day, a.Line, Fit: NamedIn(part, a.Title, strict: false))).Where(a => a.Fit > 0).ToList();
            if (fit.Count == 0) return null;
            found.Add(fit.Where(f => f.Fit == fit.Max(b => b.Fit)).Select(f => (f.Day, f.Line)).First());
        }

        var lines = found.DistinctBy(f => f.Line).OrderBy(f => f.Day).Select(f => f.Line).ToList();
        return Listed(message, FrameMessages.T211() + "\n" + string.Join("\n", lines.Select(l => "- " + l)), lines);
    }
}

public static partial class FrameMessages
{
    /// <summary>12-24: a day alone was said; what it has is listed in front of this.</summary>
    public static string T219() => PromptLanguage.A("要在这一天加一条，接着说几点、什么事就行。", "To add something on that day, go on with the hour and what it is.", "Untuk menambah sesuatu pada hari itu, teruskan dengan masa dan perkaranya.");

    /// <summary>12-24: an hour alone was said.</summary>
    public static string T220(string hour) => PromptLanguage.A($"「{hour.Trim()}」是哪一天、什么事？", $"\"{hour.Trim()}\": on which day, and what is it?", $"\"{hour.Trim()}\": pada hari apa, dan untuk apa?");

    /// <summary>12-24: a change the student is not sure of.</summary>
    public static string T221(IReadOnlyList<string> lines) => PromptLanguage.A($"还没确定的话，先不改。现在是：{string.Join("；", lines)}。问清楚了，说一声新的时间就行。",
        $"As it is not certain yet, nothing was changed. For now: {string.Join("; ", lines)}. Tell me the new time when you know it.", $"Oleh sebab perkara ini belum pasti, tiada apa-apa diubah. Buat masa ini: {string.Join("; ", lines)}. Beritahu saya masa baharu apabila anda sudah tahu.");
}
