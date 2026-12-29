using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 「羽毛球之前先去取球拍」, "half an hour before the group meeting I need to print something" (12-25): the day is that of the other thing, and with a length in front of it the hour too. The
/// models asked which day badminton is, or put nothing down.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        BfZh = new(@"^(?:(?:那么?|对了|然后|还有)[，,\s]*)*(?:我们?)?(?:得|要|想|还|先|打算)*(?:在)?(?<thing>[那这它](?=之前|以前|前)|" + Bit + @"{2,16}?)(?:开始)?(?:之前|以前|(?<![提往向目当跟面])前)(?!天|晚|一晚|几天|后|\s*(?:\d{1,2}|[一两二三四五六七八九十]{1,2})\s*个?(?:天|周|星期|礼拜|月))的?\s*(?:(?<n>" + RelativeDates.LongZh + @")(?:左右)?)?[，,\s]*(?:我们?|咱们?)?(?:得|要|想|先|还|再|需要|顺便|打算|就|不如|别忘了?|不要忘了?|记得)*\s*(?<rest>\S[^\n]{1,50})$", Loose),
        BfEn = new(@"^(?:(?:so|and|also|then|ok(?:ay)?)[,\s]+)*(?:(?<n>" + RelativeDates.LongEn + @")\s+|right\s+|just\s+|shortly\s+)?before\s+(?:the\s+|my\s+|our\s+)?(?<thing>" + BitEn + @"{2,40}?)(?:,\s*|\s+(?=I\b|we\b|let['’]?s\b))(?<rest>\S[^\n]{2,80})$"
            + @"|^(?<rest>" + BitEn + @"{3,60}?)\s+(?:(?<n>" + RelativeDates.LongEn + @")\s+|right\s+|just\s+|shortly\s+)?before\s+(?:the\s+|my\s+|our\s+)?(?<thing>" + BitEn + @"{2,40}?)\W*$", Loose),
        BfDone = new(@"完成|(?:做|写|弄|搞|看|背|读|改|画|练|整理|准备|打印|印|订|买)(?:完|好|熟|定)|搞定|交(?:上|给|了)?|\b(?:finish\w*|complete\w*|submit\w*|hand\s+in|done|ready)\b", Loose);

    /// <summary>
    /// 12-25, the reverse of this rule: 「小组会之后大家都很累」, "after the exam I can finally relax", "I always get nervous before the exam" were put down as things of that day. How somebody
    /// is or feels, what one always, usually or never does, and nothing at all are no plans.
    /// </summary>
    private static readonly Regex BfNoDeed = new(
        @"^(?:(?:我们?|咱们?|你们?|他们?|她们?|大家|所有人|每个人|全班|全组|组员们?|同学们?|老师|导师|组长)\s*)?(?:(?:应该|可能|大概|估计|也许|肯定|一定|就|都|也|还|才|可以|能|会|其实|基本|差不多|要)\s*)*(?:终于|总算|(?:没有?|无)(?:什么|别的|其他的?|啥|任何)*(?:事情?|空|安排|时间|课|活动|东西|别的|其他|问题)"
        + @"|有空|有时间|空着|空闲|空了|自由|解放|轻松|放松|舒服|开心|高兴|放心|安心|好受|完事|完了|散了|(?:很|好(?!好)|太|真|挺|有点儿?|有些|特别|非常|超级?|最|更)\s*[累困饿渴慌忙烦怕难乱吵挤贵远近满空热冷晚早急紧焦担害高开舒轻闲无]|[累困饿]"
        + @"|总是|一般|通常|经常|常常|老是|平时|每次|从来|一直|一向|往往|总在|老在|都?在(?=\S{1,6}$)|[睡吃坐待]不|受不了|不(?!如)|别(?!忘)|禁止|觉得|感觉|认为|以为|听说|(?<=老师|导师|组长|同学|他|她|们)说(?!要|让|叫))"
        + @"|^(?:(?:I|we|you|they|he|she|it|(?:the|my|our)\s+\w+)(?:['’](?:m|re|s|ll))?\s+)?(?:(?:am|are|is|was|were|will|would|can|could|should|may|might|still|just|also|really|already|sometimes|probably|definitely)\s+)*"
        + @"(?:(?:be|feel|get|become|being|feeling|getting|gets|feels|felt|got)\s+)?(?:(?:so|very|really|too|all|pretty|quite|a\s+bit|super|totally|completely)\s+)*(?:finally|always|usually|never|often|normally|generally|free|busy|done|finished|happy|tired|exhausted|sick|nervous|relaxed"
        + @"|stressed|hungry|sleepy|sad|glad|scared|anxious|worried|(?<!\bget\s)ready|late|empty|full|over|gone|bored|excited|available|dead|fine|ok(?:ay)?|hate|love|enjoy|prefer|think|believe|know|wish|hope|cannot|(?:do|does|did|can|could|wo|would|is|are|was|were|have|has|had|must|should)n['’]?t(?!\s+forget)|not(?!\s+forget))\b"
        + @"|^(?:(?:I|we)(?:\s+(?:will|['’]ll))?\s+(?:have|had|got)\s+|there(?:['’]s|\s+(?:is|are|was|were|will\s+be))\s+)?(?:nothing|none|no)\b|^(?:everyone|everybody|nobody|no\s+one|people)\b"
        + @"|^(?:(?:I|we|they|he|she|it|(?:the|my|our)\s+\w+)\s+)(?!(?:need|feed)\b)(?:was|were|went|had|got|did|came|felt|took|ate|left|saw|met|said|told|forgot|fell|slept|lost|\w{2,}ed)\b", Loose);

    private static readonly Regex LongAtEnd = new(@"[，,\s]*(?:大概|大约|差不多|\bfor\s+(?:about\s+|around\s+)?)?\s*(?<n>" + RelativeDates.LongZh + "|" + RelativeDates.LongEn + @")\s*(?:左右|吧|就行)?\s*$", Loose);

    /// <summary>The sentence with the day, and where it can be told the hour, of the thing it is to come before.</summary>
    private async Task<(string Message, string? Note)?> BeforeItAsync(string message, CancellationToken ct)
    {
        var english = !message.Any(SearchTerms.IsCjk);
        message = await CommaAfterNameAsync(message, english, ct).ConfigureAwait(false);
        if ((english ? BfEn : BfZh).Match(message) is not { Success: true } m || AsksByForm(message) || WorkNow.WantsText(message) || WorkNow.AsksForIt(message) || OnlyPast(m.Groups["rest"].Value)) return null;
        var (thing, rest) = (m.Groups["thing"].Value.Trim(), m.Groups["rest"].Value.Trim());
        if (Regex.IsMatch(rest, @"^\s*(?:就|能|会|要|可以)*(?:结束|开始|完|到)\s*(?:了|吧|吗)?\W*$", Loose)) return null;   // 「小组会前半个小时结束」 is about the thing itself
        if (BfNoDeed.IsMatch(rest) || SaysDay(rest) || HourSaid.IsMatch(thing) || Regex.IsMatch(thing, "[把将后]|\\bafter\\b", Loose) || ChangesSomething(rest) && !PutsIn.IsMatch(rest) || AsksToDelete(message)) return null;
        var today = FrameClock().Date;
        var on = ImageEvents.DatesIn(thing, today);
        if (on.Count > 1 || SaysDay(thing) && on.Count == 0) return null;
        var called = on.Count == 0 ? thing : IntentFrame.WithoutDatesAndTimes(thing).Trim();
        // "an hour before that I have to call the bank": before what was spoken of last
        var it = BfThat.IsMatch(called) && await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false, Start: not null } that ? that : null;
        var named = it is null ? await BesideNamedAsync(called, ct).ConfigureAwait(false) : [new ScheduleBlock(0, it.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Clock(it.Start)!, Clock(it.End) ?? string.Empty, it.Name, null)];
        // 「考试前别忘了带学生证」, and 期中考试 is the only one there
        var onlyOne = named.Select(b => (BareName(PlannerTools.Shown(b)), b.Date, b.Start)).Distinct().Count() == 1;
        if (named.FirstOrDefault(b => (it is not null || onlyOne || SaidWhole(called, PlannerTools.Shown(b))) && (on.Count == 0 || b.Date == on[0].Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))) is not { Start.Length: 5 } other) return null;
        rest = GoingTo.Replace(rest, string.Empty).Trim(' ', '，', ',', '。', '.', '！', '!');
        if (m.Groups["n"].Success) rest = Regex.Replace(rest, @"\s+for(?:\s+(?:about|around|at\s+least))?$", string.Empty, Loose);   // "study for the final for 3 hours before the exam"
        if (ContentOf(rest).Length < 2) return null;
        var (day, start) = (DateTime.Parse(other.Date, CultureInfo.InvariantCulture), TimeOnly.Parse(other.Start, CultureInfo.InvariantCulture));
        string? at = null;
        if (RelativeDates.LongIn(m.Groups["n"].Value) is > 0 and var minutes)
        {
            if (start.ToTimeSpan().TotalMinutes < minutes || HourSaid.IsMatch(rest)) return null;
            at = Plainly(start.AddMinutes(-minutes), english) + (english ? " to " : "到") + Plainly(start, english);
        }
        else if (HourSaid.Matches(rest) is { Count: > 0 } hours)
        {
            if (hours.Count > 1) return null;
            var said = hours[0].Value.Trim();
            var may = IntentFrame.SaysHalfOfDay(said) ? [ImageEvents.TimeOf(said)?.Start] : new[] { "上午", "下午", "晚上" }.Select(half => IntentFrame.WithHalf(said, half, english, true)?.Start).ToArray();
            if (may.Where(t => t is not null && string.CompareOrdinal(t, other.Start) <= 0).OrderDescending(StringComparer.Ordinal).FirstOrDefault() is not { } fits) return null;
            var from = TimeOnly.Parse(fits, CultureInfo.InvariantCulture);
            at = Plainly(from, english) + (from < start && start - from < TimeSpan.FromHours(1) ? (english ? " to " : "到") + Plainly(start, english) : string.Empty);
            rest = (AboutHour.Replace(rest[..hours[0].Index], string.Empty) + " " + rest[(hours[0].Index + hours[0].Length)..]).Trim(' ', '，', ',', '。', '.', '！', '!');
            if (ContentOf(rest).Length < 2) return null;
        }

        var date = english ? day.ToString("d MMMM", CultureInfo.InvariantCulture) : $"{day.Month}月{day.Day}日";
        if (at is null && BfDone.IsMatch(rest)) return (english ? $"{rest} by {date}" : $"{date}前{rest}", FrameMessages.T260(PlannerTools.Shown(other), other.Start));
        return (english ? $"{rest} on {date}" + (at is null ? string.Empty : $" at {at}") : $"{date}{at}{rest}", FrameMessages.T260(PlannerTools.Shown(other), other.Start));
    }

    private static readonly Regex BfLead = new(@"^\s*(?:(?:so|and|also|then|ok(?:ay)?)[,\s]+)*(?:(?:" + RelativeDates.LongEn + @"|right|just|shortly|straight)\s+)?(?:before|after)\s+(?:the\s+|my\s+|our\s+)?", Loose);

    /// <summary>"after the haircut meet Sam for coffee": the comma that belongs behind the name, which the program knows.</summary>
    private async Task<string> CommaAfterNameAsync(string message, bool english, CancellationToken ct)
    {
        if (!english || BfLead.Match(message) is not { Success: true } lead) return message;
        var names = (await NamesThereAsync(ct).ConfigureAwait(false)).Concat(Planned(Gate.Pending()).Select(w => w.Title)).Select(BareName).Where(n => n.Length > 1).OrderByDescending(n => n.Length);
        // "the exam" is enough when only one name there ends so
        var all = names.ToList();
        var last = all.Where(n => n.Contains(' ')).Select(n => n[(n.LastIndexOf(' ') + 1)..]).Where(w => w.Length > 3).GroupBy(w => w.ToLowerInvariant()).Where(g => g.Count() == 1).Select(g => g.First());
        return all.Concat(last).FirstOrDefault(n => string.Compare(message, lead.Length, n + " ", 0, n.Length + 1, StringComparison.OrdinalIgnoreCase) == 0) is { } name
               && Regex.IsMatch(message[(lead.Length + name.Length)..], @"^\s+(?!(?:on|at|this|next|and|or|is|was|ends?|starts?|finish\w*)\b)[a-z]+\s+[a-z]", Loose) ? message.Insert(lead.Length + name.Length, ",") : message;
    }

    /// <summary>Said to come before or after an entry of the calendar.</summary>
    private async Task<bool> BesideAnEntryAsync(string message, CancellationToken ct) =>
        Regex.IsMatch(message, @"[之以]?[前后]|结束|完|\b(?:before|after)\b", Loose) && (await AfterItAsync(message, ct).ConfigureAwait(false) ?? await BeforeItAsync(message, ct).ConfigureAwait(false)) is not null;

    private static readonly Regex BfThat = new(@"^(?:that|it|this|[那这它]个?)$", Loose);

    /// <summary>The entries of that name, and behind them the cards of it that still wait: "haircut tomorrow at 3pm", then "half an hour before the haircut …" (12-25, in the window).</summary>
    private async Task<List<ScheduleBlock>> BesideNamedAsync(string called, CancellationToken ct)
    {
        var there = await EntriesNamedAsync(called, ct).ConfigureAwait(false);
        if (called.Trim().Length < 2) return there;
        var today = DateOnly.FromDateTime(FrameClock().Date);
        return [.. there, .. Planned(Gate.Pending()).Where(w => w is { Kind: "block", Start: not null } && w.Day >= today && NamesTitle(called.Trim(), PlannerTools.SplitPlace(w.Title).Title))
            .Select(w => new ScheduleBlock(0, w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Clock(w.Start)!, Clock(w.End) ?? string.Empty, w.Title, null))];
    }

    /// <summary>「明天早上我七点起床」: the half of the day belongs to the hour.</summary>
    private static readonly Regex BfHalfApart = new(@"(?<h>早上|上午|中午|下午|傍晚|晚上|凌晨)(?<w>(?:我们?|咱们?|他们?|她们?|大家)(?:得|要|想|会|就|还|大概|差不多|再)*)(?<t>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})[点:：])", RegexOptions.CultureInvariant);
}

public static partial class FrameMessages
{
    /// <summary>12-25: something that is to come before an entry: when that begins.</summary>
    public static string T260(string title, string start) => PromptLanguage.A($"「{Bare(title)}」{start} 开始。", $"\"{Bare(title)}\" starts at {start}.", $"\"{Bare(title)}\" bermula pada pukul {start}.");
}
