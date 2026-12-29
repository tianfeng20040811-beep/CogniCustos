using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// C13 (design 22, step 11 and 10.3; design 40, section 10): "把明天的小组会删掉". There is no delete tool: the program lists the
/// calendar entries that match (five at most) with a button per day that opens it on the Calendar page, and says deleting is done
/// there. Nothing is deleted or written. The "change" half of step 11 is not here (C1 answers it with T42).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>C13: the id of a button that opens the calendar on a day ("cal:day:2026-12-11"). Core gives only the id; the window opens the page.</summary>
    public const string CalendarDayAction = "cal:day:";

    private const int DeleteListMax = 5;

    /// <summary>
    /// C13: the answer to a cancel the model read, when no question is open and the sentence names a thing (or a day, with a delete
    /// word). Null: the old way goes on (R13 with T16 or T21 for this chat's cards, else the usual route).
    /// </summary>
    private async Task<ChatReply?> DeleteAskedAsync(IntentFrameValue frame, string message, OpenFrame? open, CancellationToken ct)
    {
        // "cancel the group meeting", while the program asks which day the haircut is: that is another thing, and it is seen to (12-27)
        if (frame.Act != "cancel" || open is { Waiting: not "none" } && !(open.Title.Length > 1 && !SaidIn(message ?? string.Empty, open.Title) && MeantNamed(message ?? string.Empty))) return null;
        var said = LeadRequest.Replace(message ?? string.Empty, " ");
        // 12-24: "把周五的讲座删掉，再加一个周六的小组会": the other thing is not looked for, and it is said to be not done
        if (DeleteWord.Match(said) is { Success: true } word && AnotherAsk.Match(said, word.Index + word.Length) is { Success: true } other)
            return await DeleteAskedAsync(frame, said[..other.Index], open, ct).ConfigureAwait(false) is { } first
                ? first with { Answer = first.Answer + "\n" + FrameMessages.T124(other.Groups["rest"].Value.Trim(' ', ',', '，', '。', '.', '；', ';')) } : null;
        // 12-17: a notice that there is none that day names the day, not a thing ("停课一天", "no class")
        var none = !DeleteWord.IsMatch(said) && SaysNoClass(message!);
        var thing = none ? string.Empty : DeleteThing(frame, said);
        // 「MBI204 practical删掉」, "Delete Cat sitter in.": the plain sentence of the reading has the whole name, and it stays whole (12-27: "MBI204practical", "Cat sitter")
        var wholeName = !none && _meant is not null ? await WholeNameInAsync(said, ct).ConfigureAwait(false) : null;
        if (wholeName is not null) thing = wholeName;
        // "No dentist tomorrow after all" (12-24): the name is Dentist, whatever the model copied
        if (!none && !DeleteWord.IsMatch(said) && await DroppedAsync(message!, ct).ConfigureAwait(false) is { } dropped) thing = dropped;
        // 12-24: "周五的安排全部取消", "cancel everything on Friday": what stands on that day, not a thing of that name
        if (!none && Everything.IsMatch(thing) && (ImageEvents.DatesIn(said, FrameClock().Date).Count > 0 || IntentFrame.DayOnly(said, FrameClock().Date) is not null)) (thing, frame) = (string.Empty, frame with { TitleText = string.Empty });
        // 22a M5 first: with cards of this chat waiting, a sentence that names one of them, or names nothing, is about them (T21)
        if (open is not null && open.StagedIds.Any(id => Gate.Get(id)?.Status == ProposalStatus.Pending)
            && (thing.Length == 0 || StagedTitles(open).Any(t => t.Length > 0 && NamesTitle(said, t))))
            return null;

        var today = FrameClock().Date;
        var read = IntentFrame.Read(frame, wholeName is null ? said : said.Replace(wholeName, " ", StringComparison.OrdinalIgnoreCase), today);
        // 12-24 ruling: what was put in for "今晚12点" stands on the next day
        List<DateTime> days = read.Date is { } one ? [NightDay(one.Date, read.Start, said, true, null).Day] : read.Dates.Select(d => d.Item2.Date).Distinct().ToList();
        // nothing to look for: no title words, and no day said with a delete word ("明天再说吧" read as cancel)
        if (none && days.Count == 0) days = ImageEvents.DatesIn(message!, today).Select(d => d.Date.Date).Distinct().ToList();
        if (thing.Length == 0 && (days.Count == 0 || !none && !DeleteWord.IsMatch(said))) return null;
        // only the model's title names a thing, in a sentence with no delete word: the 3B read "今天好累，明天再说吧" as cancel with the
        // title 再说 (12-17). What is found is listed; with nothing found the sentence goes on as before C13 (E07, E08)
        var titleOnly = !none && !DeleteWord.IsMatch(said) && DeleteThing(frame with { TitleText = string.Empty }, said).Length == 0;

        var ranges = days.Count > 0 ? days.Select(d => (From: d, To: d)).ToList() : [(today.AddDays(-7), today.AddDays(120))];
        var found = new List<(string Title, DateTime Date, string Start, string End)>();
        foreach (var (from, to) in ranges)
            foreach (var b in await Schedule.ListRangeAsync(from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                         to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false))
                if ((thing.Length == 0 || NamesTitle(thing, PlannerTools.Shown(b)))
                    && DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    found.Add((PlannerTools.Told(b), d.Date, b.Start ?? string.Empty, b.End ?? string.Empty));
        found = found.Distinct().OrderBy(e => e.Date).ThenBy(e => e.Start, StringComparer.Ordinal).ToList();
        // 「删掉Buy wedding gift。」 of a reading named the wedding: the whole name of a task, and no entry has it (12-27)
        if (wholeName is not null && !found.Any(f => PlannerTools.SplitPlace(f.Title).Title.Trim().Equals(wholeName, StringComparison.OrdinalIgnoreCase)) && (await Tasks.ListAsync(ct).ConfigureAwait(false)).Any(t => !t.Done && t.Title.Trim().Equals(wholeName, StringComparison.OrdinalIgnoreCase)))
            return AsListed(message!, FrameReply(FrameMessages.DeleteTask([wholeName])));
        // 「小组会不开了」 with 小组项目讨论 there as well (window, 12-25): the one that is called just that
        if (thing.Length > 0 && found.Any(f => JustThat(thing, f.Title))) found.RemoveAll(f => !JustThat(thing, f.Title));
        var what = wholeName ?? (thing.Length > 0 ? AsSaid(thing, said) : string.Join("、", days.Select(FrameMessages.Day)));
        // 「删掉跨年聚餐，我不去了」, "delete New Year dinner, I'm not going": the name is the one it has, without the reason behind it
        if (thing.Length > 0 && found.Select(f => PlannerTools.SplitPlace(f.Title).Title).Distinct(StringComparer.Ordinal).ToList() is [var its] && what.Length > its.Length && what.Contains(its, StringComparison.OrdinalIgnoreCase)) what = its;

        if (found.Count == 0)
        {
            if (titleOnly) return null;
            // not in the calendar but a card under To confirm (of an earlier chat, a picture, mail): it is dropped there (M5's words)
            if (thing.Length > 0 && Gate.Pending()
                    .Select(p => (p.Id, Card: p.Changes.FirstOrDefault(c => c.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd)))
                    .FirstOrDefault(c => c.Card is not null && NamesTitle(thing, Field(c.Card.Payload, "title")) && OnOneOf(days, c.Card.Payload)) is { Card: not null } waiting)
                return WaitingCard(waiting.Id, waiting.Card, message!);
            // 12-17: "delete my lab report task", and 把实验报告删了 of a task: the list of tasks is looked through too
            var bare = TaskWord.Replace(thing, " ").Trim();
            if (bare.Length > 0 && (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && NamesTitle(bare, t.Title)).Select(t => t.Title).Take(DeleteListMax).ToList() is { Count: > 0 } tasks)
                return AsListed(message!, FrameReply(FrameMessages.DeleteTask(tasks)));
            if ((await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && ShortFor(bare, t.Title)).Select(t => t.Title).ToList() is [var full]) return AsListed(message!, FrameReply(FrameMessages.DeleteTask([full])));
            if (bare.Length > 0 && TaskWord.IsMatch(said)) return FrameReply(FrameMessages.DeleteNoTask(bare));
            return FrameReply(FrameMessages.DeleteNone(what, thing.Length > 0));
        }

        var shown = found.Take(DeleteListMax).ToList();
        var lines = shown.Select(e => "- " + FrameMessages.CardLabel(e.Title,
            FrameMessages.When(e.Date, e.Start.Length == 0 ? null : e.Start, e.End.Length == 0 ? null : e.End, e.Start.Length == 0)));
        // one button a day (two entries on one day open the same page); with one day the label is the design's own words
        var shownDays = shown.Select(e => e.Date).Distinct().ToList();
        var actions = shownDays.Select(d => new ChatAction(shownDays.Count == 1 ? FrameMessages.OpenThisDay() : FrameMessages.OpenDay(d),
            CalendarDayAction + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).ToList();
        // "when is it again?" after it is about the one that was found
        if (shown is [var one1]) (_dayListed, _listedDay, _listedTurn) = ([FrameMessages.DayLine(one1.Date, one1.Start, one1.End, one1.Title)], one1.Date, _turnNo);
        return AsListed(message!, FrameReply(FrameMessages.DeleteFound(found.Count, shown.Count, what, thing.Length > 0) + "\n" + string.Join("\n", lines)
                          + "\n" + FrameMessages.DeleteOnCalendar(), actions));
    }

    /// <summary>What was asked to be deleted, kept for the "yes" that may come next.</summary>
    private ChatReply AsListed(string message, ChatReply reply)
    {
        _toDelete = (message, _turnNo);
        return reply;
    }

    /// <summary>
    /// C13, 12-17: the thing to delete waits under To confirm: that card is the one talked about now, with the button that drops it, so "不要了" and
    /// "改成四点" after it are about it. Before, "不要了" was answered "好，没有加。" with the card still there (3B).
    /// </summary>
    private ChatReply WaitingCard(string id, Change card, string message)
    {
        // one of several days of one thing ("drop the Friday one"): the cards stay together, and the next "make Wednesday 7pm" is of Wednesday's (12-26: it changed the card that was to go)
        if (CurrentFrame is { Waiting: "none" } many && many.StagedIds.Contains(id) && PendingStaged(many) is { Count: > 1 } cards && cards.Select(c => c.Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
        {
            many.LastUsed = FrameClock();
            return FrameReply(FrameMessages.DeleteWaiting(Field(card.Payload, "title"), card.Target == BuiltinTools.TargetTasksAdd), [new ChatAction(InterfaceNames.IgnoreOne, Act(many, "dropone:" + many.StagedIds.IndexOf(id)))]);
        }

        var f = NewFrame("typed", message);
        (f.IsTask, f.Title) = (card.Target == BuiltinTools.TargetTasksAdd, Field(card.Payload, "title"));
        if (DateTime.TryParse(Field(card.Payload, f.IsTask ? "due" : "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) f.Date = day.Date;
        if (!f.IsTask) (f.Start, f.End, f.AllDay) = (Field(card.Payload, "start"), Field(card.Payload, "end"), Field(card.Payload, "start").Length == 0);
        f.StagedIds.Add(id);
        return FrameReply(FrameMessages.DeleteWaiting(f.Title, f.IsTask), [ConfirmActions(f, 1)[^1]]);
    }

    /// <summary>「和组长那个会不开了」 was answered with 「和组长会」 in quotation marks (12-24): a name that is quoted stands as it was said.</summary>
    internal static string AsSaid(string thing, string said)
    {
        if (thing.Length < 3 || !thing.All(SearchTerms.IsCjk) || said.Contains(thing, StringComparison.Ordinal)) return thing;
        var from = said.IndexOf(thing[..2], StringComparison.Ordinal);
        var to = from < 0 ? -1 : said.IndexOf(thing[^1], from + 2);
        return to > 0 && to - from < thing.Length + 4 && said[from..(to + 1)].All(SearchTerms.IsCjk) ? said[from..(to + 1)] : thing;
    }

    /// <summary>「还书那条」 is the task 「还图书馆的书」 (12-24): its characters in their order, the first and the last of the title among them.</summary>
    internal static bool ShortFor(string said, string title)
    {
        var s = Regex.Replace(Regex.Replace(said, @"(?:那|这)一?[条个项件]|的$", string.Empty), @"\s+", string.Empty);
        var t = Regex.Replace(title, @"[\s\p{P}\p{S}]", string.Empty);
        if (s.Length is < 2 or > 4 || t.Length <= s.Length || !s.All(SearchTerms.IsCjk) || s[0] != t[0] || s[^1] != t[^1]) return false;
        var at = 0;
        foreach (var c in t) if (at < s.Length && c == s[at]) at++;
        return at == s.Length;
    }

    private static readonly Regex TaskWord = new(@"任务|待办|\b(?:tasks?|to-?dos?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The card is on one of the days the sentence says ("Our lab session on 22 December is cancelled" is not the safety training of the 24th), or it says none.</summary>
    private static readonly Regex Everything = new(@"^(?:所有|全部|一切|整天)?的?(?:安排|日程|活动|事(?:情|儿)?|行程|计划|东西)?(?:都|全部|全都|统统)?$|^(?:(?:everything|anything|all)(?:\s+(?:of\s+)?(?:it|that|my|the))?\s*(?:plans|events|entries|appointments|things|stuff)?(?:\s+(?:I\s+have|planned|on))*|(?:my\s+|the\s+)?(?:plans|events|entries|appointments|schedule|things|stuff))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool OnOneOf(List<DateTime> days, string payload) =>
        days.Count == 0 || !DateTime.TryParse(Field(payload, "date") is { Length: > 0 } on ? on : Field(payload, "due"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
        || days.Contains(day.Date);

    /// <summary>C13: a press of a day button. The reply carries the id for the window; the command line only prints the sentence.</summary>
    private static ChatReply? CalendarDayPressed(string actionId) =>
        actionId.StartsWith(CalendarDayAction, StringComparison.Ordinal)
        && DateTime.TryParseExact(actionId[CalendarDayAction.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? ChatReply.Of(FrameMessages.OnCalendar(day)) with { ByProgram = true, Open = actionId }
            : null;

    /// <summary>
    /// C13: the words of the thing to delete: the model's title words (title_text, which the frame check keeps only when the sentence
    /// has them), else the object the program reads ("把明天的小组会删掉", "取消周五的讲座", "小组会不去了", "delete the quiz"), else
    /// a kind of event. "" when none ("删掉它", "不要了").
    /// </summary>
    private static string DeleteThing(IntentFrameValue frame, string said)
    {
        // "明天的小测取消，下周再说": what is called off stands before the word, whatever the model took for the name ("下周再说", 1.5B 12-17)
        if (Cancelled.Match(said) is { Success: true, Index: > 1 } off && (frame.TitleText.Length == 0 || said.IndexOf(frame.TitleText, StringComparison.Ordinal) > off.Index)
            && DeleteContent(NoticeLine.Replace(said[..off.Index], string.Empty)) is { Length: >= 2 } before)
            return before;
        if (frame.TitleText.Length > 0 && DeleteContent(frame.TitleText) is { Length: >= 2 } named) return named;
        var plain = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(said), " ");
        // the 把 form first ("帮我把周五的讲座删了"), then the thing before the word ("小组会不去了"), then after it ("取消周五的讲座")
        foreach (var form in DeleteObjects)
            if (form.Match(plain) is { Success: true } zh && DeleteContent(zh.Groups["o"].Value) is { Length: >= 2 } z) return z;
        if (EnDeleteObject.Match(plain) is { Success: true } en && DeleteContent(en.Groups["o"].Value) is { Length: >= 2 } e) return e;
        return KindWord.Match(plain) is { Success: true } k ? k.Value : string.Empty;
    }

    public static string DeleteThingForTests(string said, string titleText = "") =>
        DeleteThing(new IntentFrameValue("cancel", "event", [], false, "", "", titleText, ""), said);

    private static string DeleteContent(string words)
    {
        // "上次加的那个讲座", "the lecture I added earlier": the lecture
        var t = AddedBefore.Replace(DeleteWord.Replace(BareClock.Replace(IntentFrame.WithoutDatesAndTimes(words), " "), " "), " ");
        // "把讲座", "的都": the 把 that led the clause and a closing 都 / 全部 are not the thing ("把明天的都删了" names none)
        if (Regex.IsMatch(t, @"\p{IsCJKUnifiedIdeographs}")) return Regex.Replace(ObjectContent(t), @"^(?:把|将)|(?:都|全部|全都|所有)$", string.Empty);
        t = Regex.Replace(ObjectGlue.Replace(t, " "), @"'s\b|[^\w\s-]", " ");
        return Regex.Replace(t, @"\s+", " ").Trim();
    }

    /// <summary>"把那个删掉", "delete that": a word that deletes and nothing named. It is not about the program, whatever page a model picks (7B, 12-17).</summary>
    public static bool DeletesNothingNamed(string message) =>
        DeleteWord.IsMatch(message) && Regex.Replace(PointsOnly.Replace(DeleteWord.Replace(message, " "), " "), @"[\s\p{P}\p{S}]", string.Empty).Length == 0;

    private static readonly Regex AddedBefore = new(
        @"(?:我|你)?(?:上次|上回|刚才|刚刚|刚|之前|先前|前面|早上)?(?:我|你)?(?:新?加|添加|放|记|写|设|安排)(?:进去|进来|进|上|好|了)?的(?:那|这)?(?:[个条场节])?|\b(?:that\s+)?(?:i|you|we)\s+(?:just\s+)?(?:added|put|made|saved|set)\b.*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// "cancel the study group", "取消理发": calls off a thing of the student's own. No page of the guide shares its words; the 3B opened 《Add to the
    /// calendar by chatting》 for the first (12-17). "把提醒关掉", "delete my notes" are about the program.
    /// </summary>
    private bool CallsOffOwnThing(string message)
    {
        var said = LeadRequest.Replace(message ?? string.Empty, " ").Trim();
        return DeleteAsk.IsMatch(said) && !NoDeletion.IsMatch(said) && !PartOfText.IsMatch(said) && !DeletesNothingNamed(said)
               && (Manual.NearestTopics(said, 1) is not [var near, ..] || near.Score < AboutTheGuide);
    }

    /// <summary>The least a page scores for a sentence about the program: of 26 sentences that delete, cancel or turn off something, the student's own things score up to 3.9, most about the program from 4.2; "remove the model" (3.0) and "cancel the download" (2.5) stay below and are looked for in the calendar (12-17).</summary>
    private const double AboutTheGuide = 4;

    private static readonly Regex PartOfText = new(
        @"第[一二两三四五六七八九十\d]+[句段行]|最后[一两]?[句段行]|[那这几][句段]|句话|段话|称呼|开头|结尾|标点|感叹号|表情|\b(?:sentences?|paragraphs?|lines?|words?|greeting|ending|sign-?off|bullets?|emojis?|exclamation)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The whole sentence says that nothing is wanted ("不要了", "算了，不加了", "never mind", "no thanks").</summary>
    public static bool RefusesOnly(string message) => Refusal.IsMatch(message ?? string.Empty)
        && Regex.Replace(RefusalEdge.Replace(Refusal.Replace(message!, " "), " "), @"[\s\p{P}\p{S}]", string.Empty).Length == 0;

    private static readonly Regex Refusal = new(
        @"不要|不用|不加|别加|不必|算了|没事|\b(?:never\s*mind|forget\s+(?:it|about\s+(?:it|that))|no\s+need|no,?\s+thanks?(?:\s+you)?|not\s+now|nvm|don'?t\s+bother|leave\s+it|skip\s+it|tak\s+payah|tak\s+apa|tak\s+jadi)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RefusalEdge = new(@"(?:我)?自己(?:来|记着?|记得|记住|弄|加|写|处理|搞定?|安排)(?:就行|就好|好了)?|谢谢|多谢|先|都|也|那|就|还是|我|了|吧|啦|呢|的|嗯|哦|好|\bi(?:['’]?ll|\s+will|\s+can)\s+(?:just\s+)?(?:remember|do|handle|write|add|note|sort)(?:\s+(?:it|that))?(?:\s+(?:down|in|out))?\s+(?:myself|on\s+my\s+own)|\b(?:ok(?:ay)?|oh|actually|no|nah|nope|so|then|thanks?|thank\s+you|please|sorry|it|that|lah)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PointsOnly = new(@"帮我|给我|麻烦|刚才|刚刚|上面|全部|请|把|将|那|这|它|们|个|条|张|些|都|吧|了|的|掉|我|你|\b(?:please|can|could|you|that|this|it|them|those|these|one|ones|the|all|just|now|for|me)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C13: the words that ask to delete or cancel; with a day and no thing, they say the day's entries are meant.</summary>
    private static readonly Regex DeleteWord = new(
        @"删除|删掉|删了|删去|删|去掉|取消|撤销|撤掉|不要了|不去了|用不着了|不需要了|\b(?:delete|remove|cancel|drop|clear|erase)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// C13 by the form of the sentence, for a model that read it as a change or an addition: it asks to take out a kind of event or what stands on a
    /// day ("把明天的小组会删掉", "取消周五的讲座", "delete the quiz"). Not a move, not a reminder to cancel something, not a detail of an entry.
    /// </summary>
    /// <summary>What the model read is something new to put down, whatever word its name begins with (「取消电影会员」, "cancel the gym membership").</summary>
    private bool AddsByMeaning => _meant is { Read: { Kind: MeaningReader.Order, Say: { Count: > 0 } say } } && (say.Count == 1 ? say[0] : _rawSaid ?? string.Empty) is { Length: > 1 } only && VerbOf(only.TrimEnd('.', '。'), only.Any(SearchTerms.IsCjk)) is "add" or "task";

    public static bool AsksToDelete(string message)
    {
        var said = LeadRequest.Replace(message ?? string.Empty, " ").Trim();
        // H60: "把周五的讲座删掉，再加一个周六下午三点的小组会" asks for both (the 7B put the lecture down once more)
        if (AnotherAsk.Match(said) is { Success: true, Index: > 0 } other) said = said[..other.Index];
        return DeleteAsk.IsMatch(said) && !NoDeletion.IsMatch(said) && (KindWord.IsMatch(said) || IntentFrame.WithoutDatesAndTimes(said) != said);
    }

    /// <summary>「取消学习小组」, "cancel the study group": nothing but an order to take a thing out, whatever the thing is and whatever the model read.</summary>
    private static bool OnlyDeletes(string message) => message.Trim() is { Length: > 0 and <= 40 } said && !NoDeletion.IsMatch(said)
        && Regex.IsMatch(said, @"^(?:帮我|请|麻烦你?|给我)?(?:取消|删除|删掉|去掉)(?!了)[^，,。？?！!\n]{2,14}[。！!]?$|^(?:please\s+|can\s+you\s+|could\s+you\s+)?(?:cancel|delete|remove)\s+(?:the|my|our)\s+[^,.?!\n]{3,30}[.!]?$", Loose);

    /// <summary>
    /// C13, 12-17: a notice says that something on a day is called off ("Our lab session on 22 December is cancelled", "12月22日的实验课取消") and
    /// tells of nothing else with a day. Words for what may be cancelled one day ("如需取消请提前一天") are not it.
    /// </summary>
    internal bool SaysCancelled(string message)
    {
        var said = Regex.Split(message ?? string.Empty, @"[\n。！!？?；;]+|\.(?=\s|$)").Where(s => s.Trim().Length > 0).ToList();
        var today = FrameClock().Date;
        return !NewTime.IsMatch(message ?? string.Empty) && said.Any(s => Cancelled.IsMatch(s) && ImageEvents.DatesIn(s, today).Count > 0)
               && said.Where(s => !Cancelled.IsMatch(s)).All(s => ImageEvents.DatesIn(s, today).Count == 0 || ImageEvents.TimeOf(s) is null);
    }

    /// <summary>
    /// Evaluation of 12-24: a typed sentence that says a thing will not be, in words no notice uses ("网络实验课今天不上了", "羽毛球不打了", "scrap badminton on
    /// Friday", "badminton is off"): the name of the entry the calendar has for it. Null when the calendar has none, or when the sentence says a new time or another thing.
    /// </summary>
    private async Task<string?> DroppedAsync(string message, CancellationToken ct)
    {
        if (message.Contains('\n') || message.Length > 80 || NewTime.IsMatch(message) || PartOfText.IsMatch(message) || OnlyWished.IsMatch(message) || Dropped.Match(message) is not { Success: true } word) return null;
        // "周五的实验课不去了，帮我记一下周六下午两点补做" is about the other thing
        var behind = message[(word.Index + word.Length)..];
        if (AnotherAsk.IsMatch(message, word.Index + word.Length) || WorkNow.SaysPutDown(behind) || Clause.Split(behind) is { Length: > 1 } more && more.Skip(1).Any(SaysWhen)) return null;
        // "skip badminton on Friday, I'm tired": the clause with the word in it names it; "周五的羽毛球训练，我不去了": the one before does
        var (from, to) = (message.LastIndexOfAny(DropEnds, word.Index) + 1, message.IndexOfAny(DropEnds, word.Index + word.Length));
        var thing = DeleteContent(WithoutDrop(message[from..(to < 0 ? message.Length : to)]));
        if (thing.Length < 2) thing = DeleteContent(WithoutDrop(message));
        return await InCalendarAsync(thing, ct).ConfigureAwait(false) ? thing : null;
    }

    /// <summary>What a sentence asks to take out first, with another thing to add behind it; null when the calendar has no such entry.</summary>
    private async Task<string?> DeletesFirstAsync(string message, CancellationToken ct)
    {
        if (message.Contains('\n') || PartOfText.IsMatch(message) || AnotherAsk.Match(message) is not { Success: true, Index: > 0 } other) return null;
        var said = LeadRequest.Replace(message[..other.Index], " ").Trim();
        return DeleteAsk.IsMatch(said) && !NoDeletion.IsMatch(said) && DeleteContent(said) is var thing && await InCalendarAsync(thing, ct).ConfigureAwait(false) ? thing : null;
    }

    /// <summary>An entry from today on, four months ahead, has this name.</summary>
    private async Task<bool> InCalendarAsync(string thing, CancellationToken ct)
    {
        if (thing.Length < 2) return false;
        var today = FrameClock().Date;
        foreach (var b in await Schedule.ListRangeAsync(today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), today.AddDays(120).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false))
            if (NamesTitle(thing, PlannerTools.Shown(b))) return true;
        return false;
    }

    private static readonly Regex CantMakeIt = new(@"赶不[上及到]|来不及|(?:打|看|听|买|找|追|跟|排)不(?:开|到|上|见|懂|清)", RegexOptions.CultureInvariant);

    /// <summary>A typed sentence that asks for another day, hour or place of an entry the calendar has, by the words for it: the entry's name as said; else null.</summary>
    private async Task<string?> MovedAsync(string message, CancellationToken ct)
    {
        if (message.Contains('\n') || message.Length > 80 || PartOfText.IsMatch(message) || WorkNow.BringsText(message)) return null;
        var said = LeadRequest.Replace(message, " ");
        var cue = DoneEarly.Replace(said, m => new string(' ', m.Length));
        if ((ChangeAsked.Match(cue) is { Success: true } asked ? asked : IsMoved.Match(cue)) is not { Success: true } cut || AskedAbout.IsMatch(said)) return null;
        var behind = said[cut.Index..];
        if (OnlyText(said, cut.Index) || !(SaysAnotherTime(said, cut.Index) || OnlyVerb.IsMatch(behind) || TypedPlace(behind) is not null)) return null;
        var thing = NamesThing(said) ? ThingSaid(said) : ObjectContent(SubjectTail.Replace(said[..cut.Index], " "));
        return await InCalendarAsync(thing, ct).ConfigureAwait(false) ? thing : null;
    }

    /// <summary>"把讲座笔记改成英文", "move on to the next lecture topic", "change my mind about the lecture": about a text, with no other day, hour or room in it.</summary>
    private bool OnlyText(string said, int cut) => OfText.IsMatch(said) && !SaysAnotherTime(said, cut);

    private bool SaysAnotherTime(string said, int cut) =>
        SaysWhen(said[cut..]) || BareHourIn(said[cut..]) is not null || ShiftSaid(said) is not null || ImageEvents.RoomIn(said[cut..]) is not null;

    private static readonly Regex OfText = new(@"笔记|内容|讲义|提纲|大纲|要点|说法|语气|格式|标题|字体|措辞|\b(?:notes?|slides?|topics?|summary|outline|wording|tone|title|font|bullets?|text|my\s+mind)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"把碰头改一下", "复习换个时间", "reschedule the lecture": that it moves and not yet where to.</summary>
    private static readonly Regex OnlyVerb = new(@"^(?:改|换|挪|调)(?:一下|一改|个|到)?(?:别的|其他)?(?:的)?(?:时间|日期|日子|地点|地方|教室)?(?:一下|吧|吗|可以吗|行吗)?\W*$|^(?:move|change|reschedule|postpone|delay)\s+(?:\S+\s*){1,5}\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AsksHow = new(@"怎么|怎样|如何|为什么|为何|是不是|有没有|谁|哪[里儿个些天]|什么时候|几点了|\b(?:how|why|what|which|who|where|when|did|does|was)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Refuses = new(@"不(?:要|用|加|去|来|开|上|了)|别|算了|没了|\b(?:not|no|never|don['’]?t|won['’]?t|can['’]?t|forget|skip|without)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"今天开会", "周五有考试", "exam on Friday": a day and a kind of event, and not a word more.</summary>
    private bool OnlyDayAndThing(string message) =>
        message.Length <= 40 && !message.Contains('\n') && SaysDay(message) && !ChangesSomething(message)
        && OnlyKind.Match(IntentFrame.WithoutDatesAndTimes(IntentFrame.WithoutDayOnly(message)).Trim(' ', '，', ',', '。', '.', '！', '!')) is { Success: true } only && only.Groups["k"].Value is var kind
        && KindWord.Matches(kind).Any(k => k.Index + k.Length == kind.Length);

    /// <summary>"ABC123 lecture half an hour earlier": a change with no verb.</summary>
    private static readonly Regex ShiftsAtEnd = new(@"^\s*(?!(?:please\s+)?(?:move|push|shift|bring|make|change|start|let|can|could|i|we|it|that|this)\b)((?:\S+\s+){1,6}?(?:half\s+an|an?|one|two|three|\d{1,3})\s+(?:hours?|minutes?|mins?|days?|weeks?)\s+(?:earlier|later))\s*(?:please)?\s*[.!]?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OnlyKind = new(@"^(?:我们?|咱们?|i\s+have|i['’]?ve\s+got|we\s+have|there['’]?s|got)?\s*(?:要|得|有|还有)?\s*(?:一?[个场节次]|an?|my|the)?\s*(?<k>(?![的没不无别])[\u4e00-\u9fff]{2,6}|(?!no\b|not\b)(?:[a-z]+\s)?[a-z]+(?<!\bon))(?:\s+on)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"周五的实验课不去了，帮我记一下周六下午两点补做": what is to be put down, without the clause of what will not be; null when there is no such clause or nothing else with a day.</summary>
    private string? BesidesDropped(string message)
    {
        var clauses = Clause.Split(message).Where(c => c.Trim().Length > 0).ToList();
        var kept = clauses.Where(c => !Dropped.IsMatch(c)).ToList();
        return kept.Count > 0 && kept.Count < clauses.Count && kept.Any(SaysDay) ? string.Join(WorkNow.InChinese(message) ? "，" : ", ", kept) : null;
    }

    /// <summary>"I wish the group meeting was cancelled", 「要是小组会不开了就好了」: it is not.</summary>
    private static readonly Regex OnlyWished = new(@"\b(?:wish|hope(?:fully)?|if\s+only)\b|希望|但愿|(?:要是|如果|能|可以)[^，,。]*就好了", Loose);

    private static readonly Regex Dropped = new(
        // 「这周没有小组会，阿龙病了」, 「本周无小组」 (12-27)
        @"^(?:那|对了|哦|[，,\s])*(?:(?:今[天晚]|明[天晚]|后天|[这本下]周[一二三四五六日天]?|[这下]个?(?:星期|礼拜)[一二三四五六日天]?|周[一二三四五六日天]|(?:星期|礼拜)[一二三四五六日天])(?:早上|上午|中午|下午|晚上)?)(?:没有?|无)(?!有|空|时间|事|安排|问题|办法|什么|啥|关系|人)(?=[^，,。.！!；;？?吗么呢]{2,8}(?:[，,。！!；;]|$))|"
        + @"(?:我|我们|咱们)?\s*(?:都|就|先)?(?:不(?!(?<=[赶跟追比买打看听吃睡坐排轮搭算用]不)[上开见])|没法|不能|不用|不想)再?(?:去)?(?:上|打|去|开|办|练|参加|搞|跑|踢|见|学|聚|约|来|考|测|做|讲|玩|吃|看|拍|比|排|聊|谈|逛|爬|骑|游|唱|弄|举行|举办|进行|安排)(?:课|会|试|班|球|步|山|饭|街)?了(?=\s*(?:吧|啦|哦|$|[，,。.！!；;]))"
        // 「羽毛球砍了吧」, 「看牙医那个不要了」, 「周五不打羽毛球了」 (12-25)
        + @"|(?:用不着|不需要|不用去|去不成|不要|砍掉?|撤掉?|划掉|拿掉|作废)了(?=\s*(?:吧|啦|哦|$|[，,。.！!；;]))|(?<!(?:地点|地址|时间|备注|提醒|链接|标题|字|句|段|话|词)\s*)(?:去掉|划掉|拿掉|砍掉|撤掉|作废)(?=\s*(?:吧|啦|哦|$|[，,。.！!；;]))"
        // 「赶不上羽毛球了」, 「电脑打不开了」 call nothing off
        + @"|(?:用不着|不需要)再?(?:去|来)(?=[^，,。.！!；;？?\n不]{2,10}了\s*(?:吧|啦|哦|$|[，,。.！!；;]))"
        + @"|(?:不(?!(?<=[赶跟追比买打看听吃睡坐排轮搭算用]不)[上开见])|不想|没法|不能)再?去?(?:打|上|开|看|见|练|参加)(?=[^，,。.！!；;？?\n不]{2,10}了\s*(?:吧|啦|哦|$|[，,。.！!；;]))"
        + @"|(?:^|(?<=[,.;]\s*))\s*(?:please\s+|can\s+you\s+|let['’]?s\s+)?(?:scrap|call\s+off|scratch|ditch|axe|skip(?!\s+(?:to|ahead|the\s+(?:intro\w*|first|next|last|rest)))|bin|kill|get\s+rid\s+of|clear(?!\s+(?:up|out|the\s+(?:chat|conversation|screen)))|forget(?!\s+(?:to|that|it|what|how)\b)(?:\s+about)?)\b"
        + @"|(?:^|(?<=[,.;]\s*))\s*let['’]?s\s+not\s+(?:do|have|play|go\s+to)\b|^\s*(?:(?:so|oh|ok(?:ay)?|sorry|actually)[,\s]+)*no\s+(?!more\b|need\b|problem|idea\b|way\b|one\b|worries\b|thanks\b|longer\b)(?=[\w'’ -]{2,40}?\s(?:this|next|on|today|tomorrow|tonight)\b[^?]*$)"
        + @"|\bfell\s+through\b|\b(?:is|are)\s+(?:not|no\s+longer)\s+needed\b"
        + @"|\b(?:is|are)\s+out(?=\s*(?:$|[,.;!]|this\b|on\b|today\b|tomorrow\b))"
        // 「周二的测验不考了」 (3B, 7B, 12-24) was read as a change, and the 7B said that it had been marked as done
        + @"|(?<!有)没有?了(?=\s*(?:吧|啦|哦|$|[，,。.！!；;]))|(?:黄|泡汤|吹|(?<!避)免)了(?=\s*(?:吧|啦|哦|$|[，,。.！!；;]))|算了(?=\s*吧?\s*[。.！!]?\s*$)"
        // "No dentist tomorrow after all" (12-24) was put down as an entry of that name
        + @"|^\s*(?:(?:so|oh|ok(?:ay)?|sorry|actually)[,\s]+)*no\s+(?!more\b|need\b|problem|idea\b|way\b|one\b|worries\b|thanks\b|longer\b)(?=[\w'’ -]{2,50}?\s(?:after\s+all|any\s*more)\b)"
        // "there is no group meeting on Wednesday" (12-25)
        + @"|^\s*(?:(?:so|oh|ok(?:ay)?|sorry|actually)[,\s]+)*there\s*(?:['’]?s|\s+is|\s+will\s+be)\s+no\s+(?!more\b|need\b|problem|idea\b|way\b|one\b|time\b|longer\b)(?=[\w'’ -]{2,40}?\s(?:this|next|on|today|tomorrow|tonight|after\s+all|any\s*more)\b[^?]*$)"
        + @"|\b(?:is|are)\s+(?:called\s+)?off(?=\s*(?:$|[,.;!]|now\b|this\b|on\b|today\b|tomorrow\b))"
        + @"|\b(?:is|are)(?:n['’]?t|\s+not|\s+no\s+longer)\s+(?:happening|taking\s+place|on(?=\s*(?:$|[,.;!]|any\s*more\b)))|\bwon['’]?t\s+(?:happen|be\s+happening|take\s+place)\b|\b(?:is|are|ha(?:s|ve)\s+been|got|gets|was|were)\s+(?:scrapped|dropped|called\s+off|cancell?ed)\b"
        + @"|\b(?:i['’]?m|i\s+am|we['’]?re|we\s+are)\s+(?:not|no\s+longer)\s+(?:doing|going\s+to|playing|attending|having)\b(?:\s+(?:my|the|our)\b)?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string WithoutDrop(string words) => Regex.Replace(Dropped.Replace(IntentFrame.WithoutDayOnly(SpanSaid.Replace(words, " ")), " "), @"\b(?:any\s*more|after\s+all|now)\b\s*[.!]?\s*$", " ", RegexOptions.IgnoreCase);

    private static readonly Regex SpanSaid = new(@"\b(?:this|next)\s+(?:week|month|time)\b|(?:这|本|下下?)个?(?:周|星期|礼拜|月|次)(?![一二三四五六日天])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool JustThat(string thing, string title) => NamedWhole(thing, SampleMark.Replace(PlannerTools.SplitPlace(title).Title, string.Empty));

    /// <summary>「下周三没有小组会了」 (12-25): told, not asked, with an entry of that name on that day. 「周三没有小组会了吧」 asks.</summary>
    private static readonly Regex NoMoreZh = new(@"^[^，,。.？?！!\n]{0,12}?没有(?!了|空|时间|人|关系|问题|办法)(?<x>[^，,。.？?！!\n]{2,12}?)了\s*[。.！!~]*\s*$", RegexOptions.CultureInvariant);

    private async Task<ChatReply?> NoMoreAsync(string message, CancellationToken ct)
    {
        if (CurrentFrame is { Waiting: not "none" } || NoMoreZh.Match(message.Trim()) is not { Success: true } m || ImageEvents.DatesIn(message, FrameClock().Date) is not [var day]) return null;
        var on = day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!(await Schedule.ListRangeAsync(on, on, ct).ConfigureAwait(false)).Any(b => NamedWhole(m.Groups["x"].Value, SampleMark.Replace(PlannerTools.Shown(b), string.Empty)))) return null;
        return await DeleteAskedAsync(new IntentFrameValue("cancel", "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty) with { TitleText = m.Groups["x"].Value }, message, null, ct).ConfigureAwait(false);
    }

    /// <summary>A word that says no: such a sentence is no plan, whatever day and hour it holds.</summary>
    private static readonly Regex TakesNothing = new(@"[不没别勿]|取消|删|撤|\b(?:no|not|never|none|cannot|unable|off|instead|\w+n['’]?t|cancel\w*|delete\w*|remove\w*|drop\w*|undo|forget|skip\w*)\b", Loose);

    private static readonly char[] DropEnds = ['，', ',', '。', '；', ';', '！', '!'];

    /// <summary>12-17: a pasted notice that says there is none that day ("There will be no class on 24 December", "周五停课"), and names no other time.</summary>
    private bool SaysNoClass(string notice)
    {
        var today = FrameClock().Date;
        return !NewTime.IsMatch(notice) && WorkNow.Lines(notice).Where(l => ImageEvents.DatesIn(l, today).Count > 0).ToList() is { Count: > 0 } dated && dated.All(l => NoClass.IsMatch(l));
    }

    private static readonly Regex NoClass = new(@"停课|没有?(?:课|讲座|实验课|辅导课)|不(?:用|必|需要?)?上课|\bno\s+(?:\w+\s+)?(?:class|lecture|tutorial|lab|lesson|meeting|session)(?:es|s)?\b|\btiada\s+(?:kelas|kuliah)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Cancelled = new(
        @"(?<![如需要可想若])(?:已经?|临时|全部|全体|都|被)?取消(?=\s*(?:了|[，,、]|$))|\b(?:is|are|was|were|been|be)\s+(?:cancell?ed|called\s+off)\b|\bdibatalkan\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NewTime = new(@"改|换|挪|推迟|延后|延期|延到|补[课上考]|\b(?:mov\w+|chang\w+|reschedul\w+|postpon\w+|replac\w+|instead)\b|\b(?:ditangguhkan|ditunda|ganti|diubah)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DeleteAsk = new(
        @"(?:把|将).+?(?:删|去掉|取消|撤掉|撤销)|^(?:删除|删掉|删了|取消|去掉|撤销|撤掉)|^\S{0,16}(?:删掉|删了|删除|取消|取消了|取消掉)\s*吧?\s*[。！!.]*$|^(?:please\s+|can\s+you\s+|could\s+you\s+)?(?:delete|remove|cancel|drop|erase)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NoDeletion = new(
        @"改|挪|推迟|延后|提前|换成|提醒|记得|别忘|记一下|加|任务|待办|地点|时间|日期|备注|链接|标题|[？?]"
        + @"|\b(?:move|reschedul\w*|postpon\w*|instead|remind\w*|remember|forget|add|tasks?|to-?dos?|place|venue|time|date|note|link|title)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex[] DeleteObjects =
    [
        new(@"(?:把|将)\s*(?<o>.+?)\s*(?:删|去掉|取消|撤)", RegexOptions.CultureInvariant),
        new(@"(?<o>.+?)\s*(?:删掉|删了|删除|去掉|取消|不要了|不去了|用不着了?|不需要了)\s*(?:吧|吗|了|啊|呀)?\s*[。！？!?.，,]*$", RegexOptions.CultureInvariant),
        new(@"(?:删除|删掉|取消|去掉|撤销|撤掉)\s*(?<o>.+)", RegexOptions.CultureInvariant),
    ];

    private static readonly Regex EnDeleteObject = new(
        @"\b(?:delete|remove|cancel|drop|clear|erase)\s+(?<o>.+?)(?:\s+(?:from|on|in|for|at)\b|[.!?]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
