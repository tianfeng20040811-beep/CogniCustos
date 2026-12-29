using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// W19 (real window, 12-24): what the conversation has just put down ("我刚才加的那个是几点来着", "what time was that again?"), the exams ahead, and the
/// day of something just added ("帮我放进去，顺便告诉我那天还有没有别的事"). All read from the calendar, the tasks and To confirm; no model is asked.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>A tool of this turn read the calendar or the tasks: the model's words then rest on something.</summary>
    private bool _plansRead;

    private static readonly HashSet<string> PlanReaders = new(StringComparer.OrdinalIgnoreCase) { "schedule.day", "schedule.week", "task.list", "plan.tree" };

    /// <summary>What the latest turn that touched To confirm put there or changed: each as it stood, and the turn.</summary>
    private (IReadOnlyList<WaitingItem> Items, int Turn)? _lastMade;

    private void NoteMade(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
    {
        var touched = after.Where(w => !before.TryGetValue(w.Key, out var was) || was != w.Value).Select(w => w.Key).ToHashSet(StringComparer.Ordinal);
        if (touched.Count > 0) _cardsOf = (touched.ToList(), _turnNo);
        if (touched.Count + _atOnce.Count > 0 && Planned(Gate.Pending().Where(p => touched.Contains(p.Id)).Concat(_atOnce.Select(Gate.Get).OfType<Proposal>())) is { Count: > 0 } made)
        {
            _lastMade = (made, _turnNo);
            NoteMadeAll(made);
        }

    }

    /// <summary>The entries and tasks these proposals write, a change of an entry included.</summary>
    private static List<WaitingItem> Planned(IEnumerable<Proposal> proposals)
    {
        var list = new List<WaitingItem>();
        foreach (var p in proposals)
        {
            if (CalendarWaiting.Items([p], DateOnly.MinValue, DateOnly.MaxValue) is [var item]) { list.Add(item); continue; }
            if (p.Changes is not [var change] || !change.Target.Equals(PlannerTools.TargetScheduleUpdate, StringComparison.OrdinalIgnoreCase)) continue;
            if (DateOnly.TryParseExact(Field(change.Payload, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && Field(change.Payload, "title") is { Length: > 0 } title)
                list.Add(new WaitingItem(p.Id, "block", day, Hour(Field(change.Payload, "start")), Hour(Field(change.Payload, "end")), title));
        }

        return list.OrderBy(i => i.Day).ThenBy(i => i.Start ?? TimeOnly.MaxValue).ToList();
        static TimeOnly? Hour(string? text) => TimeOnly.TryParseExact(text ?? string.Empty, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
    }

    private static string? Clock(TimeOnly? at) => at?.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>What waits to be moved, by what is moved ("entry:12", "deadline:7"): the calendar marks the day it would move to (12-24), and the answers tell the same.</summary>
    private Dictionary<string, WaitingItem> WaitingMoves()
    {
        var all = new Dictionary<string, WaitingItem>(StringComparer.Ordinal);
        foreach (var (item, what) in CalendarWaiting.Moves(Gate.Pending(), DateOnly.MinValue, DateOnly.MaxValue)) all[what] = item;
        return all;
    }

    private static string RefOf(ScheduleBlock b) => CalendarItem.Entry + ":" + b.Id.ToString(CultureInfo.InvariantCulture);

    private static string RefOf(TaskItem t) => CalendarItem.Deadline + ":" + t.Id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Added to the line of an entry that waits to be moved. A change of the name or the place alone moves nothing.</summary>
    private string MoveNote(ScheduleBlock b) => WaitingMoves().TryGetValue(RefOf(b), out var to)
        && (to.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) != b.Date || (Clock(to.Start) ?? string.Empty) != (b.Start ?? string.Empty) || (Clock(to.End) ?? string.Empty) != (b.End ?? string.Empty))
            ? DayMessages.T205(WhenTo(to)) : string.Empty;

    private string MoveNote(TaskItem t) => WaitingMoves().TryGetValue(RefOf(t), out var to) && (!TaskDue.TryParse(t.Due, out var day, out var at) || day != to.Day || at != to.Start)
        ? DayMessages.T205(WhenTo(to)) : string.Empty;

    private static string WhenTo(WaitingItem w) => w.Kind == "task" ? FrameMessages.Day(w.Day.ToDateTime(TimeOnly.MinValue)) + (Clock(w.Start) is { } hour ? " " + hour : string.Empty)
        : FrameMessages.When(w.Day.ToDateTime(TimeOnly.MinValue), Clock(w.Start), Clock(w.End), w.Start is null);

    private string WaitingLine(WaitingItem w) => (w.Kind == "task"
        ? DayMessages.DueLine(w.Day, w.Start, w.Title)
        : FrameMessages.DayLine(w.Day.ToDateTime(TimeOnly.MinValue), Clock(w.Start), Clock(w.End), PlannerTools.TitleWithPlace(w.Title, PlaceOf(w)))) + DayMessages.T177();

    /// <summary>A card keeps its place beside the name; only the calendar has it at the end of the name.</summary>
    private string? PlaceOf(WaitingItem w) => PlannerTools.SplitPlace(w.Title).Place is not null ? null : Gate.Pending().Where(p => p.Id == w.ProposalId)
        .SelectMany(p => p.Changes).Where(c => Field(c.Payload, "title") == w.Title).Select(c => Field(c.Payload, "place")).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));

    /// <summary>
    /// "那个是几点来着", "what time was that again": the thing just put down or changed. With "我刚才加的" the last one of this conversation, else only one of
    /// the last three turns. It is told where it stands now: still under To confirm, or in the calendar or the tasks.
    /// </summary>
    private async Task<ChatReply?> LastMadeAsync(string message, IReadOnlyList<string>? listed, CancellationToken ct)
    {
        // 「现在是在哪上课」 right after the room was changed (12-25); 「现在几点」 asks for the hour of the clock
        if (Again.Match(NowWhere.IsMatch(message.Trim()) ? "那个在哪里" : MovedWhere(message.Trim())) is not { Success: true } said) return null;
        var made = said.Groups["made"].Success;
        if (!made && listed is { Count: > 0 })
        {
            _dayListed = listed;
            return Told(listed);
        }

        // "the one I just added", with nothing added in this conversation: it is asked which is meant
        if (_lastMade is not var (items, turn)) return made ? FrameReply(FrameMessages.T88()) : null;
        if (!made && _turnNo - turn > 3) return null;
        var waiting = Planned(Gate.Pending());
        var tasks = await Tasks.ListAsync(ct).ConfigureAwait(false);
        var lines = new List<string>();
        foreach (var item in items)
        {
            if (waiting.FirstOrDefault(w => w.ProposalId == item.ProposalId) is { } now) { lines.Add(WaitingLine(now)); continue; }
            var day = item.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (item.Kind == "task")
            {
                if (tasks.LastOrDefault(t => t.Title == item.Title) is { } task) lines.Add(string.IsNullOrEmpty(task.Due) ? FrameMessages.Shown(task.Title) : DayMessages.DueLine(task));
            }
            else if ((await Schedule.ListRangeAsync(day, day, ct).ConfigureAwait(false)).LastOrDefault(b => b.Title.StartsWith(item.Title, StringComparison.Ordinal)) is { } block)
                lines.Add(FrameMessages.DayLine(item.Day.ToDateTime(TimeOnly.MinValue), block.Start, block.End, PlannerTools.Told(block)));
        }

        if (lines.Count == 0) return FrameReply(FrameMessages.T88());   // it was ignored or deleted since: asked which, not guessed
        _dayListed = lines;
        _lastMade = (items, _turnNo);
        return Told(lines);

        ChatReply Told(IReadOnlyList<string> found)
        {
            var answer = found.Count == 1 ? FrameMessages.T88Line(found[0]) : DayMessages.T171(found.Count, MostFound) + "\n" + string.Join("\n", found.Take(MostFound).Select(l => "- " + l));
            if (CurrentFrame is { } idle) idle.Idle++;
            Remember(message, answer, true, unsent: true);
            return FrameReply(answer);
        }
    }

    private static readonly Regex NowWhere = new(@"^(?:那么?|所以|对了)?[，,\s]*(?:它|这个|那个)?现在(?:是|要|得|改)?在(?:哪里?|哪儿|什么地方|哪个(?:教室|考场|地方|房间))(?:考试?|上课?|开会?|见面?|举行|集合)?[了呢啊呀的]?\s*[?？。]?$", Loose);

    private const string Lead = @"^\s*(?:(?:那么?|对了|诶|欸|哎|等等|请问|so|and|sorry|wait|ok(?:ay)?|hey|hmm+|um+|oh)[，,\s]+)*", When = "(?:几点|什么时候|啥时候|什么时间|哪[一几]?[天日]|几月几[号日]|几[号日]|周几|星期几|礼拜几|在?(?:哪里?|哪儿|什么地方|哪个(?:教室|地方)))";

    private static readonly Regex Again = new(
        Lead + @"(?:"
        + @"我?(?<made>(?:刚才?|刚刚|方才)?(?:让你|叫你)?(?:加|放|记|说|写|安排|添|改|存|建|定|设|排)(?:进去|进|上|下|到)?了?的)(?:那|这)?一?[个条件场节项]?(?:事情?|事儿|安排|日程|会|课|活动|任务)?"
        + @"|(?:刚才|刚刚|刚)(?:那|这)?一?[个条件场节项](?:事情?|事儿|安排|日程|会|课|活动|任务)?|(?:那|这)(?:一?[个条件场节项](?:事情?|事儿|安排|日程|活动|任务)?|件?事)|它)?"
        + @"\s*(?:到底|具体)?(?:是|会|定|约|安排)?在?" + When + @"(?:开始|结束|截止|交)?(?<tail>来着|的|呢|啊|呀|了|吗)*\s*[?？。]?\s*$"
        + "|" + Lead + @"(?:remind\s+me\s+)?(?:when|where|what(?:\s+(?:time|day|date))?|which\s+day)\s*(?:['’]s|is|was|did\s+(?:i|you|we)\s+(?:say|put|set|add|book))?\s*"
        + @"(?:(?:that|it|this)(?:\s+(?:one|thing|event|entry|appointment))?|(?<made>the\s+(?:one|thing|event|entry|appointment|last\s+one)\s+(?:that\s+)?(?:i|you|we)(?:['’]ve|\s+have)?\s+(?:just\s+)?(?:added|put\s+in|made|mentioned|said|set|booked|saved)))"
        + @"\s*(?:is|was)?\s*(?:on|at|for|set\s+for)?\s*(?:again|exactly)?\s*[?.!]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex
        ExamsThen = new(@"^\W*(?:(?:and|so|ok(?:ay)?|hey|hi|do|does|are|is|have|has|i|we|got|there|got|gotta)[,\s]+)*(?:any|other|more)\s+(?:exams?|tests?|quiz(?:zes)?|finals?|mid-?terms?)\b|(?:有没有|有)(?:什么|啥|哪些|别的)?(?:考试|测验|小测|期中|期末)(?:吗|么|没有?|呢|啊)?[？?。\s]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        StretchSaid = new(@"\b(?:this|next|coming|following)\s+(?:week|weekend|month|few\s+days)\b|\b(?:soon|today|tomorrow|tonight)\b|(?:这|下|本|上)个?(?:周|星期|礼拜|月)|最近|近期|这几天|过几天", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"最近有什么考试", "when do my exams start": every exam ahead, not only those of the next seven days; null when there is none.</summary>
    private async Task<ChatReply?> ExamsAheadAsync(string message, DayAsked asked, CancellationToken ct)
    {
        if (asked is not { Of: "exam" } || !asked.Assumed && !ExamsSoon.IsMatch(message)) return null;
        return Found(message, (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && TitleExam.IsMatch(a.Title)).Select(a => a.Line).ToList());
    }

    /// <summary>What is ahead in the calendar, the open tasks with a day and To confirm, in order, each with its line.</summary>
    private async Task<List<(string Title, bool Task, string Line, DateTime Day)>> AheadAsync(CancellationToken ct)
    {
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var (today, now) = (FrameClock().Date, FrameClock().ToString("HH:mm", CultureInfo.InvariantCulture));
        var until = today.AddDays(366);
        var (entries, tasks) = ToldOnce((await Schedule.ListRangeAsync(Iso(today), Iso(until), ct).ConfigureAwait(false))
                .Where(b => b.Date != Iso(today) || string.IsNullOrEmpty(b.End) || string.CompareOrdinal(b.End, now) > 0),
            (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && TaskDue.TryParse(t.Due, out var on, out _) && on >= DateOnly.FromDateTime(today)), today);
        return entries
            .Select(b => (Day: DateTime.Parse(b.Date, CultureInfo.InvariantCulture), At: b.Start ?? string.Empty, b.Title, Task: false, Line: FrameMessages.DayLine(DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, PlannerTools.Told(b)) + MoveNote(b)))
            .Concat(tasks
                .Select(t => (Day: DateTime.Parse(t.Due!, CultureInfo.InvariantCulture).Date, At: string.Empty, t.Title, Task: true, Line: DayMessages.DueLine(t) + MoveNote(t))))
            .Concat(CalendarWaiting.Items(Gate.Pending(), DateOnly.FromDateTime(today), DateOnly.FromDateTime(until))
                .Select(w => (Day: w.Day.ToDateTime(TimeOnly.MinValue), At: Clock(w.Start) ?? string.Empty, w.Title, Task: w.Kind == "task", Line: WaitingLine(w))))
            .OrderBy(a => a.Day).ThenBy(a => a.At, StringComparer.Ordinal).Select(a => (a.Title, a.Task, a.Line, a.Day)).ToList();
    }

    /// <summary>
    /// 12-24 (an exam read from a mail is an entry with its hours and a task with its day): one thing is told once, as the calendar shows it (design 12, R3). An entry
    /// with an hour speaks for the task of its name and day, a task for an all-day entry.
    /// </summary>
    private static (List<ScheduleBlock> Entries, List<TaskItem> Tasks) ToldOnce(IEnumerable<ScheduleBlock> entries, IEnumerable<TaskItem> tasks, DateTime from)
    {
        var (blocks, open) = (entries.ToList(), tasks.ToList());
        if (blocks.Count == 0 || open.Count == 0) return (blocks, open);
        var shown = CalendarItems.Build(open, blocks, DateOnly.FromDateTime(from), DateOnly.FromDateTime(from).AddDays(366)).Select(i => i.Ref).ToHashSet(StringComparer.Ordinal);
        return (blocks.Where(b => shown.Contains($"{CalendarItem.Entry}:{b.Id}")).ToList(), open.Where(t => shown.Contains($"{CalendarItem.Deadline}:{t.Id}")).ToList());
    }

    /// <summary>T179 behind the lines when it was asked where, and none of them has a place.</summary>
    private static string NoPlaceNoted(string message, IReadOnlyList<string> lines) =>
        ThingWhere.IsMatch(message) && !lines.Any(l => l.Contains("地点：") || l.Contains("place:")) ? (lines.Count > 1 ? "\n" : PromptLanguage.A("", " ")) + DayMessages.T179(lines.Count) : string.Empty;

    private ChatReply? Found(string message, IReadOnlyList<string> lines, DateTime? notOn = null)
    {
        if (lines.Count == 0) return null;
        var answer = (notOn is { } day ? DayMessages.T242(day) : string.Empty) + (lines.Count == 1 ? FrameMessages.T88Line(lines[0]) : DayMessages.T171(lines.Count, MostFound) + "\n" + string.Join("\n", lines.Take(MostFound).Select(l => "- " + l)));
        answer += NoPlaceNoted(message, lines);
        if (CurrentFrame is { } idle) idle.Idle++;
        _dayListed = lines.Take(MostFound).ToList();
        Remember(message, answer, true, unsent: true);
        return FrameReply(answer);
    }

    /// <summary>
    /// The names in the student's own calendar, tasks and To confirm are key words as well (the user, 12-24 02:09): a few characters or words of one, with a
    /// word that asks when or where and nothing else in the sentence, mean that one ("操作系统的考试安排在哪儿", "数据库报告哪天要交掉呀"); several are listed.
    /// "进程是什么时候被创建的" has more in it, and is about processes.
    /// </summary>
    private async Task<ChatReply?> ThingAskedAsync(string message, CancellationToken ct)
    {
        var said = AskedPlain(message);
        if (said.Length is 0 or > 80 || !ThingWhen.IsMatch(said) && !(ThingHow.IsMatch(said) && !NotOfTimes.IsMatch(said) && (AsksByForm(message) || FxWhichFirst.IsMatch(said))) || JustPasted() || IsChangeRequest(message) || PortalTools.IsPortalQuestion(message) || DayAsked.IsOther(said)) return null;
        // 「下周我哪几天有瑜伽」, "how many times do I have yoga next week" (12-25): the 7B took next week for the seven days from today, and said there is no yoga
        IReadOnlyList<DateTime>? within = null;
        if (InSpan.Match(said) is { Success: true } span && DayAsked.Read(span.Value.Any(SearchTerms.IsCjk) ? span.Value + "有什么安排" : "what do I have " + span.Value.Trim(), FrameClock().Date) is { Days.Count: > 1 } spanned)
            (within, said) = (spanned.Days, said.Remove(span.Index, span.Length).Insert(span.Index, " "));
        // a day in it as well ("what time does badminton finish on Friday"): the one of that day, if there is one
        var plain = DayAsked.Plain(DayAsked.Shorten(said), FrameClock().Date).Said;
        var days = ImageEvents.DatesIn(plain, FrameClock().Date).Select(d => d.Date.Date).ToHashSet();
        if (days.Count > 0) said = Regex.Replace(IntentFrame.WithoutDatesAndTimes(plain), @"\s+", " ");
        var rest = ThingGlue.Replace(ThingWhen.Replace(Numbered(said), " "), " ");
        var best = 0;
        var found = new List<(string Line, DateTime Day)>();
        var ahead = await AheadAsync(ct).ConfigureAwait(false);
        // 「帮我看看小组会在哪」, "where is the group meeting" (window, 12-25): the one whose whole name is said, before those that share a word with it
        var called = SaidWhole(said, ahead.Select(a => a.Title).Distinct(StringComparer.Ordinal).ToList());
        foreach (var (title, _, line, day) in ahead)
        {
            var (shared, left) = InCommon(title, rest);
            if (called.Count == 1 && !called.Contains(title)) continue;
            if (shared == 0 || left.Count(SearchTerms.IsCjk) > 1 || Regex.IsMatch(left, "[A-Za-z0-9]") || shared < best) continue;
            if (shared > best) (best, _) = (shared, found.RemoveAll(_ => true));
            found.Add((line, day));
        }

        // 「期末考试在哪里考」: the "ABC123 final exam" is one as well as 「数据库原理期末考试」
        if (called.Count == 0) found.AddRange(ahead.Where(a => (OtherTongue.Alike(rest, a.Title) || OtherTongue.Alike(ThingWhen.Replace(said, " "), a.Title)) && found.All(f => f.Line != a.Line)).Select(a => (a.Line, a.Day)));
        found.Sort((a, b) => a.Day.CompareTo(b.Day));
        if (found.Any(f => days.Contains(f.Day))) found.RemoveAll(f => !days.Contains(f.Day));
        // 「明天的quiz几点」 with the quiz on Monday (12-25): "quiz" alone names no entry in the net above, and the 3B made an hour up
        DateTime? only = days.Count == 1 ? days.First() : null;
        // 「和导师见面是在瑜伽之前还是之后」, "is yoga before or after the supervisor meeting": both, in the order of their days
        if (found.Count == 0 && days.Count == 0)
        {
            var (pool, left, both) = (ahead.Select(a => a.Title).Distinct(StringComparer.Ordinal).ToList(), rest, new HashSet<string>(StringComparer.Ordinal));
            while (both.Count < 3 && pool.Select(t => (Title: t, In: InCommon(t, left))).Where(x => x.In.Shared > 0).OrderByDescending(x => x.In.Shared).FirstOrDefault() is { Title: { } next, In: var its })
            {
                both.Add(next);
                pool.Remove(next);
                left = its.Left;
            }

            if (both.Count > 1 && left.Count(SearchTerms.IsCjk) <= 1 && !Regex.IsMatch(left, "[A-Za-z0-9]")
                && ahead.Where(a => both.Contains(a.Title) && within?.Contains(a.Day.Date) != false).Select(a => a.Line).Take(MostFound + 1).ToList() is { Count: > 1 } inOrder)
            {
                var order = FrameMessages.T211() + "\n" + string.Join("\n", inOrder.Select(l => "- " + l));
                if (CurrentFrame is { } open) open.Idle++;
                _dayListed = inOrder;
                Remember(message, order, true, unsent: true);
                return FrameReply(order);
            }
        }

        if (within is not null && found.Count > 0)
        {
            var next = found[0].Line;
            if (found.RemoveAll(f => !within.Contains(f.Day.Date)) > 0 && found.Count == 0)
            {
                var none = FrameMessages.T252(within[0], within[^1]) + next + PromptLanguage.A("。", ".");
                _dayListed = [next];
                Remember(message, none, true, unsent: true);
                return FrameReply(none);
            }
        }

        // 「29号那个见面是几点来着」: nothing but the kind of thing is said, so that day is told
        if (found.Count == 0 && only is { } its1 && its1 >= FrameClock().Date && !rest.Any(char.IsLetterOrDigit) && ThingKind.IsMatch(message))
            return await DayReplyAsync(message, new DayAsked([its1], null, false, string.Empty), ct).ConfigureAwait(false);
        if (found.Count == 0) return only is { } on ? await WhenIsAsync(said, false, ct, message, on).ConfigureAwait(false) : null;
        return Found(message, found.Select(f => f.Line).ToList(), only is { } asked && found.All(f => f.Day.Date != asked) ? asked : null);
    }

    /// <summary>「明天的羽毛球几点」, "what time is my badminton tomorrow" with no such thing anywhere: the day is told, and nobody makes an hour up.</summary>
    private DayAsked? DayOfThing(string message)
    {
        if (message.Length > 40 || !ThingOfDay.IsMatch(message) || JustPasted() || IsChangeRequest(message) || PortalTools.IsPortalQuestion(message) || DayAsked.IsOther(message)) return null;
        var today = FrameClock().Date;
        return ImageEvents.DatesIn(DayAsked.Plain(DayAsked.Shorten(message), today).Said, today).Select(d => d.Date.Date).Distinct().ToList() is [var day] && day >= today ? new DayAsked([day], null, false, string.Empty) : null;
    }

    private static readonly Regex ThingOfDay = new(@"^\s*(?:请问|那)?\s*(?:[今明后]天|大后天|(?:这个?|下个?)?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}[号日]|\d{1,2}月\d{1,2}[号日]?)\s*(?:[早中晚]上|上午|下午)?的\s*[^，,。？?\s]{1,8}?\s*(?:是|在|要)?\s*(?:几点|什么时候|什么时间|哪里|哪儿)(?:开始|开|上)?\s*[呢啊]?\s*[？?]*\s*$"
        + @"|^\s*(?:so\s+|and\s+)?(?:when|what\s+time|where)(?:['’]?s|\s+is|\s+are)\s+(?:my|our)\s+[\w ]{2,30}?\s+(?:today|tomorrow|tonight|(?:on\s+|this\s+|next\s+)?\w+day)\s*\??\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>How much of a title stands in the sentence, two Chinese characters in a row or a whole English word at least, and the sentence without it.</summary>
    private static (int Shared, string Left) InCommon(string title, string said)
    {
        var (shared, left) = (0, Numbered(said));
        foreach (var part in Regex.Split(Numbered(Regex.Replace(title, @"^(?:示例|Sample)\s*[:：]\s*|（地点：.*$|\s\(place:.*$", string.Empty)), @"[^\p{L}\p{N}]+").Where(p => p.Length > 0))
            if (part.Any(SearchTerms.IsCjk))
            {
                if (Longest(part, left) is not { } piece) continue;
                (shared, left) = (shared + piece.Length, left.Remove(left.IndexOf(piece, StringComparison.OrdinalIgnoreCase), piece.Length));
            }
            else if (part.Length >= 3 && !ThingCommon.IsMatch(part) && Regex.Match(left, $@"(?<![A-Za-z0-9]){Regex.Escape(part)}(?![A-Za-z0-9])", RegexOptions.IgnoreCase) is { Success: true } word)
                (shared, left) = (shared + part.Length, left.Remove(word.Index, word.Length).Insert(word.Index, " "));
            // "when is the lab": Lab 3, for want of a number
            else if (WithNumber.Match(part) is { Success: true } kind && !ThingCommon.IsMatch(kind.Groups[1].Value) && Regex.Match(left, $@"(?<![A-Za-z0-9]){Regex.Escape(kind.Groups[1].Value)}(?![A-Za-z0-9])", RegexOptions.IgnoreCase) is { Success: true } bare)
                (shared, left) = (shared + kind.Groups[1].Length, left.Remove(bare.Index, bare.Length).Insert(bare.Index, " "));
        return (shared, left);

        static string? Longest(string part, string said)
        {
            for (var size = part.Length; size >= 2; size--)
                for (var at = 0; at + size <= part.Length; at++)
                    if (said.Contains(part.Substring(at, size), StringComparison.OrdinalIgnoreCase)) return part.Substring(at, size);
            return null;
        }
    }

    private static readonly Regex InSpan = new(@"(?:这|本|下下?)个?(?:周|星期|礼拜|月)末?(?![一二三四五六日天])(?:里|内|之内)?|(?:接下来|往后|未来)的?这?(?:几天|[一二两三1-4]个?(?:天|周|星期|礼拜|月))"
            + @"|\b(?:in\s+|over\s+|for\s+|during\s+|within\s+)?(?:(?:this|next|the\s+coming|the\s+next)\s+(?:(?:two|three|2|3)\s+)?(?:weeks?|months?|weekend|few\s+days))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        // asked how often, or which of two comes first
        ThingHow = new(@"[几多]少?次|哪几?次|每个?(?:周|星期|礼拜|天|月)|平时|一般|通常|平常|固定|(?:之前|之后|以前|以后|前面?|后面?|早|先|晚)还是|哪个(?:更|比较)?(?:先|早|晚|后)|谁(?:先|早)|(?:相?隔|相?差|间隔)了?(?:几|多少|多久)|都[是在]"
            + @"|\bhow\s+(?:many\s+times|often|many\s+days)\b|\b(?:which|what)\s+(?:days|dates|times)\b|\b(?:every|each)\s+(?:week|day|month)\b|\b(?:usually|normally|always|typically)\b|\b(?:before|after|earlier|later)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        // 「瑜伽课一般多少钱一次」, "can I do yoga every day"
        NotOfTimes = new(@"钱|费|价|贵|便宜|为什么|为啥|怎么|如何|好处|坏处|区别|效果|能不能|可不可以|(?:可以|能|应该|需要)[^，,。]{0,6}(?:吗|么)|\b(?:can|could|should|may|must|might)\s+(?:i|we|you|one|people)\b|\b(?:why|cost|price|pay|good|bad|better|worth|healthy|benefit\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        ThingKind = new(@"见面|会议|开会|的会|个会|那?节?课|考试?|约会?|\b(?:meeting|class|lecture|exam|test|appointment|session)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WithNumber = new(@"^([A-Za-z]{3,})\d{1,2}$", RegexOptions.CultureInvariant);

    private static readonly Regex ThingWhere = new(@"哪里|哪儿|在哪(?![天日])|哪[个间栋]?" + RoomZh + @"|几号楼|几楼|几号教室|\bwhere\b|\b(?:which|what)\s+(?:room|hall|venue|building|place)\b|\bwhat(?:['’]s|\s+is)\s+the\s+(?:venue|room|place|location)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        ThingWhen = new(@"哪些天|哪几?次|\b(?:which|what)\s+(?:days|dates|times)\b|在?哪[个间栋]?" + RoomZh + @"|在?(?:几号楼|几楼|几号教室)|\b(?:in\s+)?(?:which|what)\s+(?:room|hall|venue|building|place)\b|\bwhat(?:['’]s|\s+is)\s+the\s+(?:venue|room|place|location)\b|什么时候|啥时候|什么时间|几点|哪[一几]?[天日]|几月几[号日]|几[号日]|周几|星期几|礼拜几|在?(?:哪里?|哪儿|什么地方)|多久|多长时间|还[有剩差]几天|\b(?:when|what\s+(?:time|day|date)|where|how\s+long|which\s+day)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        ThingGlue = new(@"每个?(?:周|星期|礼拜|天|月)|平时|一般|通常|平常|固定|之前|之后|以前|以后|前面?|后面?|早|先|晚上?|上午|下午|中午|傍晚|更|比较?|还是|或者?|哪个|谁|相?隔|相?差|间隔|多少|几|一共|总共|也|再|[次节回天周]|又|只|才|来着|同一?|[我咱]们?|见面|碰面|碰头|见|和|跟|打|的|那|这|一?[次场节个条门份]|是|在|要|得|该|会(?!议)|去|了|掉|呢|啊|呀|吗|到底|具体|请问|大概|现在|还|就|都|什么|安排|地点|定|约|开始|结束|截止|到期|需|交|考试?|会议?|开|上|课|离|距离?|到|有|剩|[?？。,，!！]|\b(?:is|are|was|the|my|our|a|an|that|this|do|does|i|we|have|to|on|at|in|for|of|it|which|what|when|how|often|many|times?|days?|dates?|every|each|week|month|usually|normally|always|typically|earlier|later|after|than|or|then|first|both|apart|between|morning|afternoon|evening|night|evenings|mornings|regularly|usual|same|got|start|starts|begin|end|finish|due|hand|submit|go|take|again|exactly|held|happening|place|venue|room|until|till|before|exam|test|quiz|meeting|class|lecture|appointment|so|and|hey|am|will|be|being|see|seeing|meet|visit|visiting|with|over|done|ends|finishes|finishing|starting|ending|last|lasts|get|going|gonna|can|you|tell|me|remind)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        ThingCommon = new(@"^(?:the|and|for|with|sample|new|one|due|meeting|class|test|exam|quiz|lecture)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ExamsSoon = new(@"最近|近期|接下来|下一?[场次个]|\b(?:coming|upcoming|soon|next(?!\s+(?:week|month|\w+day))|ahead)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"…帮我放进去，顺便告诉我那天还有没有别的事": the entry is under To confirm, and the rest of its day is told below.</summary>
    private async Task<ChatReply> AlsoThatDayAsync(string message, ChatReply reply, Ledger before, Ledger after, int remembered, CancellationToken ct)
    {
        if (!reply.ByProgram || !AlsoThatDay.IsMatch(message)) return reply;
        var added = after.Waiting.Keys.Where(id => !before.Waiting.ContainsKey(id)).ToHashSet(StringComparer.Ordinal);
        if (added.Count == 0 || Planned(Gate.Pending().Where(p => added.Contains(p.Id))) is not { Count: > 0 } made) return reply;
        var days = made.Select(m => m.Day.ToDateTime(TimeOnly.MinValue)).Distinct().Order().ToList();
        if (await DayLinesAsync(new DayAsked(days, null, false, string.Empty), added, ct).ConfigureAwait(false) is not var (lines, _)) return reply;
        var rest = string.Join("\n", lines);
        lock (_turns)
            if (_remembered > remembered && _turns.Count > 0) _turns[^1] = _turns[^1] with { Answer = _turns[^1].Answer + "\n" + rest, Private = true, Unsent = true };
        return reply with { Answer = reply.Answer + "\n" + rest };
    }

    private static readonly Regex AlsoThatDay = new(
        @"(?:顺便|顺带|另外|再|然后|也|还有|并且|同时|告诉|看看|看一?下|查一?下|说一?下|[，,；;。])[^，,；;。]{0,8}?(?:那|当|这)(?:一)?天[^，,；;。]{0,6}?(?:还|有没有|有什么|有啥|有哪些|其[他它]|别的|忙不忙|空不空)[^，,；;。]{0,10}?(?:事|安排|日程|课|会|什么|啥|吗|没有|空|忙)"
        + @"|\b(?:what\s+else|anything\s+else|what(?:['’]s|\s+is)\s+(?:also\s+)?on|if\s+i\s+(?:have|am|['’]m)|how\s+busy)\b[^.;]{0,40}\b(?:that|the\s+same)\s+day\b|\b(?:tell|show|check|see|let)\b[^.;]{0,30}\b(?:else|other)\b[^.;]{0,30}\b(?:that|the\s+same)\s+day\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
