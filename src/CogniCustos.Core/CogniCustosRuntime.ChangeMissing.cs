using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 22a, rule C1 (line F's ruling 12-10 18:20): a sentence that changes a thing it names, and the thing is not a card of the open frame.
/// The program looks for it in the calendar (only the day the sentence gives for it, when it gives one) and under To confirm, by the
/// words of its title. None: no tool loop and no card, T40 with 新加一条 / 不用. Several: which one, a button each. One card: that card
/// changes. One calendar entry, or an unfinished task when nothing else has the name: a change card under To confirm (Fable 12-23 23:35, from line D's
/// design 50 B on tf/post: efc8729, 3650077, 71a007c, 36d2d71); the calendar changes once it is confirmed, and no model has a part in it. Before, the
/// program asked 「要改它吗」 of an entry it could not change, and the press was answered "not changed", twice in the real window.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What a C1 sentence wants, kept on the frame while a button is waiting.</summary>
    /// <param name="Was">The day and the hours it had, for 新加一条 of a change that gives only one of them ("moved from 2 pm to 4 pm", "由 DK1 改为 DK3").</param>
    private sealed record ChangeAsk(string Thing, PendingRevision Change, List<ChangeTarget> Targets, bool OwnFrame, PendingRevision Was, bool Past = false)
    {
        /// <summary>The turn it was asked in and the frame its buttons ride on: typed words answer it only in the very next turn (review 12-23).</summary>
        public int Turn { get; init; }
        public int FrameId { get; init; }

        /// <summary>The first of them was put down in this chat just now ("刚加的那个").</summary>
        public bool Newest { get; init; }

        /// <summary>T10: the change with each of the two days; T222: with the hour in the morning and in the evening.</summary>
        public IReadOnlyList<PendingRevision> Options { get; init; } = [];

        /// <summary>T222: the two are halves of the day.</summary>
        public bool Halves { get; init; }

        /// <summary>Design 48, 4-4 R5: the question is a notice's, so the change is the notice's as well (NoticeFlow.cs).</summary>
        public NoticeAsk? Notice { get; init; }
    }

    /// <summary>Counts what the student does in the conversation: a sentence, a picture, a button.</summary>
    private int _turnNo;

    /// <summary>
    /// Real window, 12-23 (coordinator: once ignored, a card is done with): the cards of the conversation that were ignored or taken away, here, on the card or
    /// on To confirm, are no longer what the next sentence is about. Those still waiting are; with none left, the ones confirmed (T15).
    /// </summary>
    private void DropDecided()
    {
        if (_frame is not { StagedIds.Count: > 0 } f) return;
        List<string> Are(ProposalStatus status) => f.StagedIds.Where(id => Gate.Get(id)?.Status == status).Distinct().ToList();
        var keep = Are(ProposalStatus.Pending) is { Count: > 0 } waiting ? waiting : Are(ProposalStatus.Approved);
        if (keep.Count == f.StagedIds.Count) return;
        f.StagedIds.Clear();
        f.StagedIds.AddRange(keep);
        f.PendingChange = null;
        if (keep.Count == 0 && f is { Waiting: "none", Queue.Count: 0, Candidates.Count: 0 }) _frame = null;
    }

    /// <param name="Block">Design 50, B1: the calendar entry it is, when it is one.</param>
    /// <param name="Task">Design 50, B1: the unfinished task it is, when it is one (no due date: <see cref="DateTime.MinValue"/>).</param>
    /// <param name="Due">It is a task's card that waits: the day is its due date.</param>
    private sealed record ChangeTarget(string? ProposalId, string Title, DateTime Date, string Start, string End, ScheduleBlock? Block = null, TaskItem? Task = null, bool Due = false);

    private ChangeAsk? _changeAsk;

    /// <summary>
    /// Design 50, B4: the entry or task the last answer was about, when it asked when it should move to (T53) or put its change under To confirm (T52): the
    /// next sentence may say it, or another day or hour ("改到周日"), within ten minutes.
    /// </summary>
    /// <param name="Half">"改到周三上午": the half of the day said with no hour, and what else was said with it; the hour that comes next is of that half.</param>
    private sealed record ChangeWhen(ChangeTarget Target, DateTime Asked, string? Half = null, PendingRevision? With = null);

    private ChangeWhen? _changeWhen
    {
        get => _changeWhenNow;
        set
        {
            if (value is not null && !ReferenceEquals(value, _changeWhenNow)) _changeWhenAt = _turnNo;
            _changeWhenNow = value;
        }
    }

    private ChangeWhen? _changeWhenNow;

    /// <summary>The turn it was asked in, or the change was made in.</summary>
    private int _changeWhenAt = -9;

    /// <summary>12-17: an English notice says it in the passive ("The meeting on 22 December is moved to 24 December"), as 改到 does: the same steps.</summary>
    /// <remarks>12-19: a heading leaves the "is" out ("Tutorial moved to 22 December, 9am"). Read as a change, it found no word of a move here and
    /// went on to the tool loop, which put down an entry under a name of its own (3B).</remarks>
    private static readonly Regex IsMoved = new(@"\b(?:is|are|was|were|been|be|now)\s+(?:moved|shifted|postponed|changed|brought\s+forward|pushed\s+back)\b"
        + @"|\b(?:moved|shifted|postponed|brought\s+forward|pushed\s+back)\s+(?:to|until|till)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>12-25: "the lecture was moved to 3pm btw", 「研讨课改到下午四点了」 beside a card that waits: a small model made a new entry called "lecture was moved" of it.</summary>
    private static readonly Regex ToldMoved = new(@"\b(?:is|are|was|were|has\s+been|have\s+been|got|gets)\s+(?:(?:just|now|already)\s+)?(?:moved|changed|shifted|pushed|postponed|rescheduled|delayed|brought\s+forward)\b"
        + @"|(?:改|挪|推迟|提前|调|换|移|延)(?:到|成|至)[^，,。？?]{1,16}了[。！!\s]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C1: null when the sentence is not a change of a named thing, or the thing is a card of the open frame.</summary>
    /// <param name="named">The name of the thing, when the notice gives it on a line of its own (<see cref="ImageEvents.AsMove"/>).</param>
    /// <param name="first">Before any model has read the sentence (<see cref="SaidMovedAsync"/>): only when it says nothing but the change of a thing that is there.</param>
    /// <param name="readAsChange">The model read the sentence as a change: a thing said to be moved to a day or an hour and not found is said to be not found.</param>
    private async Task<ChatReply?> ChangeMissingAsync(string message, OpenFrame? open, CancellationToken ct, string? named = null,
        (string? Text, DateTime Date) on = default, bool again = false, bool first = false, bool readAsChange = false, List<ChangeTarget>? among = null)
    {
        // "Add shift at the cafe on Sunday from 12 to 5", the plain form of a new thing: "shift" is its name and no word of a change (12-28)
        if (NwReader && named is null && !again && _meant is { Read.Kind: MeaningReader.Order } && SePlainAdd.IsMatch(message ?? string.Empty)) return null;
        var said = IntentFrame.WithMonth(LeadRequest.Replace(message ?? string.Empty, " "), FrameClock().Date);
        // "请提前保存文件", "提前十分钟到场" ask for something early, they move nothing (12-17, a notice of a lab that closes)
        var cue = DoneEarly.Replace(said, m => new string(' ', m.Length));
        // 12-24: said in everyday words ("the dentist moved me to 3pm", "is due on Monday now", "half an hour shorter"): only of a thing that is there under that name
        var ends = named is null || again ? EndSaid(said) : null;
        var cut = ChangeAsked.Match(cue) is { Success: true } asked ? asked : IsMoved.Match(cue) is { Success: true } moved ? moved : WorkMoved.Match(cue);
        // 12-24: "I heard the group meeting moved to Saturday, please change it": the new day stands behind the first word of a move, nothing behind the second
        bool When(string part) => ImageEvents.DatesIn(part, FrameClock().Date).Count > 0 || ImageEvents.TimeOf(part) is not null;
        if (cut.Success && IsMoved.Match(cue) is { Success: true } told && told.Index < cut.Index && !When(said[cut.Index..]) && When(said[told.Index..cut.Index])) cut = told;
        var also = (named is null || again) && ends is null ? AlsoMoved.Match(cue) : Match.Empty;
        // 「往后拖一小时」, "push badminton an hour later", 「老师多给了两天」: how far, with none of the words above
        if (!also.Success && !cut.Success && ends is null && (named is null || again) && ShiftSaid(said) is not null)
            also = ShiftBy.Match(cue) is { Success: true } by ? by : ExtraDaysZh.Match(cue) is { Success: true } days ? days : ExtraDaysEn.Match(cue);
        var loose = ends is not null || also.Success && (!cut.Success || also.Index < cut.Index && cut.Value.Equals("instead", StringComparison.OrdinalIgnoreCase));
        if (loose) cut = ends is null ? also : EndMoves.Match(said);
        if (loose && (Unsure.IsMatch(said) || AskedPolitely.Replace(message ?? string.Empty, string.Empty) is var plain && (WorkNow.WantsText(plain) || WorkNow.AsksForIt(plain)))) return null;
        // 「羽毛球训练改到周六了吗」 asks, 「告诉大家羽毛球训练改到周六了」 wants a message written
        if (named is null && (AsksIfMoved.IsMatch(said) || SendsWord.IsMatch(said))) return null;
        if (!cut.Success || (loose ? false : DateIsRead(said, cut.Index)) is not { } sure) return null;
        if (named is null && (!loose && OnlyText(said, cut.Index) || AskedAbout.IsMatch(said) && !(readAsChange && HowToMove.IsMatch(said)))) return null;
        // "周五碰头那个往后挪一个小时", "周五要跟组员碰个头改成下午5点30": no 把 and no kind of event in it, so the thing is what stands in front of the word of
        // the change; it is one only when an entry or a card has that name, or when it is pointed at ("碰头那个")
        // "把讲座改到周六，再加一个周日下午三点的小组会": the day of the other thing is not the new day of this one
        string? rest = null;
        if (named is null && AnotherAsk.Match(said, cut.Index + cut.Length) is { Success: true } other)
            (said, rest) = (said[..other.Index].TrimEnd(' ', ',', '，', ';', '；', '。', '.'), other.Groups["rest"].Value.Trim(' ', ',', '，', '。', '.', '；', ';'));
        var front = said[..cut.Index];
        var bySubject = named is null && (loose || !NamesThing(said));
        var subject = !bySubject || NotSubject.IsMatch(said[cut.Index..]) ? string.Empty
            : loose && ThingWords(cut.Groups["thing"].Success ? cut.Groups["thing"].Value : front) is { Length: > 1 } own ? own
            : ThingWords(front);
        // 「实验二报告老师给延到30号了」: what is called exactly what the sentence says comes before what only shares a word with it (网络实验课)
        var there = named is null ? await NamesThereAsync(ct).ConfigureAwait(false) : [];
        var wholes = SaidWhole(said, there);
        if (loose && subject.Length < 2 && wholes.Count > 0) subject = wholes.First();
        // "周五那个往后挪一个小时", "push the one on Friday back an hour": the day points to it
        var pointed = among is not null || bySubject && subject.Length < 2 && TheOneOn.IsMatch(said);
        if (bySubject && subject.Length < 2 && !pointed) return null;
        if (among is null && !loose && !again && open is not null && !await SameNameElsewhereAsync(open, said, ct).ConfigureAwait(false) && PendingStaged(open).Any(c => c.Proposal.Target == PlannerTools.TargetScheduleAdd)
            && (bySubject ? StagedTitles(open).Any(t => t.Length > 0 && NamesTitle(said, t)) : !ChangeForOther(message!, StagedTitles(open))) && !await NamedBetterThereAsync(message!, open, ct).ConfigureAwait(false)) return null;
        var today = FrameClock().Date;
        var thing = named ?? Regex.Replace(bySubject ? subject : ThingSaid(said), @"(?<=\S{2})(?:也|都|就|再)$", string.Empty);
        // "数据结构课调课通知" over "原定…的课改到…": the name stands above, the sentence has only the kind of thing
        // "Move Shoot day 1 an hour later", with a "Shoot day 2" beside it: "Shoot 1" was looked for, and two matched (12-27)
        if (named is null && !bySubject && (await NamesThereAsync(ct).ConfigureAwait(false)).Where(n => n.Length > 3 && NumberedName.IsMatch(n) && said.Contains(n, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var wholeName]) thing = wholeName;
        if (named is null && !bySubject && (thing.Length <= 3 || KindWord.Match(thing).Value == thing) && ImageEvents.NameAbove(said, today) is { } above) thing = above;
        if (thing.Length == 0 && !pointed) return null;

        var apart = false;
        var beforeDates = ImageEvents.DatesIn(said[..cut.Index], today);
        var afterDates = ImageEvents.DatesIn(said[cut.Index..], today);
        // "唉今天好累啊，刚才组长又说小组会不在周三开了，改到下周一": the day beside the thing is the one it was on, not the first one said
        var beside = beforeDates.Count < 2 ? beforeDates : Clause.Split(said[..cut.Index]).FirstOrDefault(c => c.Contains(thing, StringComparison.OrdinalIgnoreCase)) is { } itsClause && ImageEvents.DatesIn(itsClause, today) is { Count: > 0 } itsDays ? itsDays : [beforeDates[^1]];
        var (old, now) = afterDates.Count >= 2 ? (afterDates[0], afterDates[^1])
            : (beside.Count > 0 ? beside[0] : default, afterDates.Count > 0 ? afterDates[0] : default);
        // "Move the lecture on Friday to 4 pm": the day before the "to" is the one it is on
        if (old.Text is null && afterDates.Count == 1 && (ends is not null || OldDayFirst(said[cut.Index..], afterDates[0].Text))) (old, now) = (afterDates[0], default);
        // "move the group meeting on 30 December to Thursday": beside a date with its month the name of a day was not read, and the program asked when
        if (ends is null && old.Text is { Length: > 0 } was && now.Text is null && said.IndexOf(was, cut.Index, StringComparison.Ordinal) is >= 0 and var stands
            && NewDayBehind.Match(said[(stands + was.Length)..]) is { Success: true } behind && ImageEvents.DatesIn(behind.Groups["d"].Value, today) is [var then] && then.Date.Date != old.Date.Date) (now, apart) = (then, true);
        // 「把下周三的小组会改到周五」, "move the group meeting on 30 December to Friday": the Friday of the week the old day is in, not tomorrow
        if (old.Text is not null && now.Text is not null && RelativeDates.IsWeekday(now.Text) && RelativeDates.InWeekOf(old.Date, now.Date.DayOfWeek) is var same && old.Date.Date > now.Date.Date && same > today && same != old.Date.Date
            && (!RelativeDates.IsWeekday(old.Text) || now.Date.Date == today || RelativeDates.Nearer(old.Date, same, now.Date))) now = (now.Text, same);
        if (NotThat.Match(said) is { Success: true } not && ImageEvents.DatesIn(said[..not.Index], today) is [.., var kept] && ImageEvents.DatesIn(said[not.Index..], today) is var dropped)
            (old, now) = (dropped.Count > 0 ? dropped[0] : default, kept);
        if (on.Text is not null) old = (on.Text, on.Date);   // "周五那个", after the change
        if (pointed && old.Text is null && among is null) return null;
        var time = NotThat.Match(said) is { Success: true } notAt && ImageEvents.TimeOf(said[..notAt.Index]) is { } newHour ? newHour : ImageEvents.Moves(said) ? ImageEvents.TimeNow(said) : ImageEvents.TimeOf(said[cut.Index..]);   // "moved from 2 pm to 4 pm": 16:00
        var change = new PendingRevision(message!, now.Text is null ? null : now.Date, now.Text, time?.Start, time?.End,
            time?.EndAssumed ?? false, time?.Text ?? BareHourIn(NotThat.Match(said) is { Success: true } notHour && notHour.Index > cut.Index ? said[cut.Index..notHour.Index] : said[cut.Index..]), Place: ImageEvents.RoomIn(said[cut.Index..]) ?? TypedPlace(said[cut.Index..]))
        {
            Clash = now.Text is null || apart ? null : MismatchOf(said[cut.Index..], today), Rest = rest,
            Half = time is null && BareHourIn(said[cut.Index..]) is null && ShiftSaid(said) is null ? IntentFrame.HalfAlone(said[cut.Index..], now.Text) : null,
        };
        // the start stays and only the end moves: no hour of the sentence is a new start
        if (ends is not null) change = change with { Date = null, DateWords = null, Start = null, End = null, EndAssumed = false, TimeWords = null, Clash = null, Half = null, Ends = ends };
        var says = change is not { Date: null, Start: null, TimeWords: null, Half: null, Ends: null } || ShiftSaid(said) is not null || !loose && change.Place is not null;
        if ((loose || first) && !says) return null;

        // "my ABC123 quiz", "ABC123 的小测": the course said with the thing. Another course's is not meant, and a quiz of this one is its test (12-24)
        var course = CourseOf(said, thing);
        HashSet<string>? only = null;
        bool OfAnotherCourse(string title) => course.Length > 0 && CodeSaid.Matches(title) is { Count: > 0 } its && its.All(m => CodeIn(m.Value) != course);
        bool Named(string title) => only is not null ? only.Contains(title) : !OfAnotherCourse(title) && (NamesTitle(thing, title) || OtherTongue.Alike(thing, title) || course.Length > 0 && SameTest(course + " " + thing, title));
        bool Is(ChangeTarget t, string? start = null) => only is not null ? string.IsNullOrEmpty(start) || t.Start.Length == 0 || t.Start == start : Exactly(thing, t, start) || course.Length > 0 && SameTest(course + " " + thing, BareTitle(t)) && (string.IsNullOrEmpty(start) || t.Start.Length == 0 || t.Start == start);
        var byPlace = false;
        // what has the name on a day, or on any day; the place points to one only on the day said
        async Task<List<ChangeTarget>> OnDay(DateTime? day, bool places)
        {
            var (targets, entries) = (new List<ChangeTarget>(), new List<ChangeTarget>());
            var (from, to) = day is { } only ? (only, only) : (today.AddDays(-7), today.AddDays(120));
            foreach (var b in await Schedule.ListRangeAsync(from.ToString("yyyy-MM-dd"), to.ToString("yyyy-MM-dd"), ct).ConfigureAwait(false))
                if (DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    entries.Add(new ChangeTarget(null, PlannerTools.Told(b), d, b.Start ?? string.Empty, b.End ?? string.Empty, Block: b));
            // the entry's own name is matched, its place is not (a column of its own since design 48, 4-10): with the place in the name, "地点" in the sentence
            // named every entry that has one, and a room ("DK 101") read as another course's code
            targets.AddRange(entries.Where(t => pointed || Named(BareTitle(t))));
            foreach (var p in Gate.Pending())
            {
                if (p.Changes.FirstOrDefault(c => c.Target == PlannerTools.TargetScheduleAdd) is not { } c) continue;
                var title = Field(c.Payload, "title");
                if (!DateTime.TryParse(Field(c.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) continue;
                if (day is { } on && d.Date != on.Date) continue;
                if (pointed || Named(title)) targets.Add(new ChangeTarget(p.Id, title, d, Field(c.Payload, "start"), Field(c.Payload, "end")));
            }

            // no name fits: the place may be what points to it ("把 DK2 那节改到周五")
            var pointing = Squeezed(IntentFrame.WithoutDatesAndTimes(said[..cut.Index]) + " " + thing);
            if (places && targets.Count == 0 && !pointed)
            {
                targets.AddRange(entries.Where(t => t.Block?.Place is { } at && Squeezed(at) is { Length: > 1 } room && pointing.Contains(room, StringComparison.Ordinal)));
                byPlace = targets.Count > 0;
            }

            // nothing in the calendar and no card has the name: an unfinished task may ("把交实验报告改到周五"); a portal's deadline has an entry as well, and that is it
            if (targets.Count == 0)
                foreach (var p in Gate.Pending())
                    if (p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c] && (pointed || Named(Field(c.Payload, "title"))))
                    {
                        var dated = TaskDue.TryParse(Field(c.Payload, "due"), out var due, out var at);
                        if (day is null || dated && due.ToDateTime(TimeOnly.MinValue) == day?.Date)
                            targets.Add(new ChangeTarget(p.Id, Field(c.Payload, "title"), dated ? due.ToDateTime(TimeOnly.MinValue) : DateTime.MinValue, at?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty, string.Empty, Due: true));
                    }

            if (targets.Count == 0)
                foreach (var t in await Tasks.ListAsync(ct).ConfigureAwait(false))
                {
                    if (t.Done || !pointed && !Named(t.Title)) continue;
                    if (TaskDue.TryParse(t.Due, out var due, out var at))
                    {
                        if (day is null || due.ToDateTime(TimeOnly.MinValue) == day?.Date)
                            targets.Add(new ChangeTarget(null, t.Title, due.ToDateTime(TimeOnly.MinValue), at?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty, string.Empty, Task: t));
                    }
                    else if (day is null) targets.Add(new ChangeTarget(null, t.Title, DateTime.MinValue, string.Empty, string.Empty, Task: t));
                }
            return targets;
        }

        var targets = among ?? await OnDay(old.Text is null ? null : old.Date, places: true).ConfigureAwait(false);
        // "the lab report" is the task "Lab 2 report" and not the "Networks lab" of the calendar, which only shares a word
        var called = wholes.Count > 0 ? wholes : targets.Any(t => Is(t)) || thing.Length < 2 ? [] : there.Where(n => !OfAnotherCourse(n) && Exactly(thing, new ChangeTarget(null, n, default, string.Empty, string.Empty), null)).ToHashSet(StringComparer.Ordinal);
        if (called.Count > 0 && !pointed && !targets.Any(t => called.Contains(BareTitle(t))))
        {
            (only, thing, byPlace) = (called, wholes.Count > 0 ? wholes.First() : thing, false);
            targets = await OnDay(old.Text is null ? null : old.Date, places: false).ConfigureAwait(false);
        }

        // "把周四的测验改到上午" of a test on Tuesday: the day was wrong, not the name (real window, 12-24)
        var others = targets.Count > 0 || old.Text is null || pointed ? [] : (await OnDay(null, places: false).ConfigureAwait(false)).Where(t => t.Date == DateTime.MinValue || t.Date.Date >= today).ToList();
        // 「把英语演讲稿缩短到三分钟」 is about the text; only what has hours gets longer or shorter
        if (loose && GivesDays(said)) (targets, others) = (targets.Where(t => t.Task is not null || t.Due).ToList(), others.Where(t => t.Task is not null || t.Due).ToList());
        if (ends is { To: null }) (targets, others) = (targets.Where(t => t.Task is null && !t.Due).ToList(), others.Where(t => t.Task is null && !t.Due).ToList());
        if (pointed && targets.Count == 0) return null;   // nothing on that day: it goes on as before
        if (targets.Count + others.Count == 0 && WorkMoved.Match(cue) is { Success: true } later && later.Index == cut.Index) return null;   // "作业延到周日": not there yet, so it is a new task
        if (!pointed && !byPlace && (!sure || bySubject && !PointedAt.IsMatch(said[..cut.Index])))
        {
            var (those, elsewhere) = (targets.Where(t => Is(t)).ToList(), others.Where(t => Is(t)).ToList());
            // "the physio moved me to 3pm" with no such entry: read as a change, it is said to be not there, or the one that shares a word is offered
            if (those.Count + elsewhere.Count > 0) (targets, others) = (those, elsewhere);
            else if (!loose || first || !readAsChange || ends is not null || (now.Text ?? time?.Text) is null) return null;
        }

        // "my ABC123 quiz": the one of that course, not a card that only says "quiz"
        if (course.Length > 0 && targets.Count > 1 && targets.Where(t => CodeIn(t.Title) == course && Is(t)).ToList() is { Count: > 0 } ofCourse) targets = ofCourse;
        // titles that have the thing in as many words come first: 小组会 is not also "Webex meeting"
        // (and 「期末考试」 is 「数据库原理期末考试」 as well as "ABC123 final exam": which one is asked, 12-25; not when one of them is called just that: 「小组会」 beside "Group meeting")
        var justThat = targets.Any(t => BareTitle(t).Equals(thing, StringComparison.OrdinalIgnoreCase));
        if (!pointed && !byPlace && targets.Where(t => BareTitle(t).Contains(thing, StringComparison.OrdinalIgnoreCase) || !justThat && OtherTongue.Alike(thing, BareTitle(t))).ToList() is { Count: > 0 } whole) targets = whole;
        // the reader writes the names as they stand: 「辩论赛」 is not 「辩论赛模辩」 as well (12-27)
        if (justThat && targets.Count > 1 && ReadSo(said) && targets.Where(t => BareTitle(t).Equals(thing, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } calledSo) targets = calledSo;
        // "ABC123 的讲座" is ABC123 讲座 and not ABC221 讲座, which only has the kind of thing in common
        else if (!pointed && !byPlace && targets.Count > 1 && targets.Where(t => Is(t)).ToList() is { Count: > 0 } exact) targets = exact;
        // the same with no 把: "ABC123 的讲座推迟一小时", of which only the kind of thing was taken
        if (targets.Count > 1 && !byPlace && !bySubject && named is null && ObjectContent(SubjectTail.Replace(IntentFrame.WithoutDatesAndTimes(UpToBa.Replace(said[..cut.Index], string.Empty)), " ")) is { } ahead
            && ahead.Length > thing.Length && ahead.Contains(thing, StringComparison.OrdinalIgnoreCase) && targets.Where(t => Exactly(ahead, t, null)).ToList() is { Count: > 0 } its) targets = its;
        // "morning piano somebody take the room", with one in the morning and one in the evening: the half of the day, the hour it has or its length says which (WorkedOut.cs, 12-27)
        if (!pointed && targets.Count > 1 && WhichOfThem((_meant is null ? string.Empty : _meant.Typed + "\n") + (_typed ?? said), targets, time?.Start) is { } saidWhich) targets = [saidWhich];
        // 12-17: "实验课" moved the card of 实验室安全培训, and a CAT304 lecture at 10 moved a lecture at 2 pm (3B, 7B): one that only shares a word, or
        // stands at another hour than the sentence says it had, is the closest there is, and the student says whether it is the one
        var near = !pointed && !byPlace && targets is [var lone] && (!Is(lone, ImageEvents.TimeOf(said[..cut.Index])?.Start) && !(ButForNumber(thing, BareTitle(lone)) && there.Count(n => ButForNumber(thing, n)) == 1) || !wholes.Contains(BareTitle(lone)) && OfSomeoneElse(said, BareTitle(lone)));
        // no model has read it yet: only a sentence that says this change and nothing more, of a thing found under its name
        if (first && (targets.Count == 0 || near || pointed || byPlace || !targets.All(t => Is(t)) || change.Rest is not null || LeftOver(said, thing, targets.Select(BareTitle)).Length > 0)) return null;
        if (!near && targets is [var the])
            return await ChangeTargetAsync(the, change, thing, message!, ct).ConfigureAwait(false);

        // the buttons ride on the open frame, which stays as it is (S08: its card is changed in the next turn); with none, a new one
        var f = open ?? NewFrame("typed", message!);
        if (open is null) f.Waiting = "which";
        var had = ImageEvents.TimeOf(said[..cut.Index]);
        var wrongDay = targets.Count == 0 && others.Count > 0;
        if (wrongDay) targets = others.Where(t => BareTitle(t).Contains(thing, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } full ? full : others;
        var count = targets.Count;
        // F6: the one this chat has just put down stands first
        var said0 = open?.StagedIds.Select(id => Gate.Get(id)?.Payload).OfType<string>().ToList() ?? [];
        bool JustSaid(ChangeTarget t) => t.ProposalId is { } p && open?.StagedIds.Contains(p) == true
            || said0.Any(p => Field(p, "date") == t.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) && Field(p, "start") == t.Start && t.Title.StartsWith(Field(p, "title"), StringComparison.Ordinal));
        targets = targets.OrderBy(t => JustSaid(t) ? 0 : 1).ThenBy(t => t.Date).ThenBy(t => t.Start, StringComparer.Ordinal).Take(MostPicks).ToList();
        _lastChange = new LastChange(message!, thing, null, _turnNo);
        _changeAsk = new ChangeAsk(pointed ? string.Empty : thing, change, targets, open is null,
            new PendingRevision(message!, old.Text is null ? null : old.Date, old.Text, had?.Start, had?.End, had?.EndAssumed ?? false, had?.Text)) { Turn = _turnNo, FrameId = f.Id, Newest = targets.Count > 1 && JustSaid(targets[0]) && !JustSaid(targets[1]) };
        if (count == 0)
            return FrameReply(FrameMessages.T40(course.Length > 0 && CodeIn(thing).Length == 0 ? course + " " + thing : thing), [new ChatAction(FrameMessages.AddAsNew(), Act(f, "c1:new")), new ChatAction(FrameMessages.NoNeed(), Act(f, "no"))]);
        near |= wrongDay;
        return FrameReply(wrongDay ? FrameMessages.OnOtherDays(old.Text!, thing, count, targets[0].Title, WhenShown(targets[0])) : near ? FrameMessages.T67(IntentFrame.Normalize(message!).Contains(IntentFrame.Normalize(thing), StringComparison.Ordinal) ? thing : string.Empty) : among is not null ? FrameMessages.T253(count) : pointed && old.Text is not null ? FrameMessages.T254(old.Date, count) : FrameMessages.T41(count, targets.Select(BareTitle).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var one] ? one : thing),
            targets.Select((t, i) => new ChatAction(FrameMessages.CardLabel(t.Title, WhenShown(t)), Act(f, "c1:pick:" + i)))
                .Append(new ChatAction(FrameMessages.AddAsNew(), Act(f, "c1:new"))).Concat(near ? [new ChatAction(FrameMessages.NoNeed(), Act(f, "no"))] : []).ToList());   // it may be none of them
    }

    /// <summary>
    /// F6: a card of this chat has the name the sentence says, and so has an entry still to come: which one is meant is asked. It used to be the card, or whichever
    /// the model named, without a word. Not when the sentence says the day it is on.
    /// </summary>
    private async Task<bool> SameNameElsewhereAsync(OpenFrame open, string said, CancellationToken ct)
    {
        var cards = PendingStaged(open).Where(c => c.Proposal.Target == PlannerTools.TargetScheduleAdd && c.Title.Length > 0 && NamesTitle(said, c.Title)).ToList();
        if (cards.Count != 1 || !NamesThing(said)) return false;
        var now = FrameClock();
        // the card 「开小组会」, as the sentence it came from has it, is a 「小组会」 too
        static string Bare(string s) => Regex.Replace(Regex.Replace(s, @"[\s\p{P}\p{S}的]", string.Empty), "^开(?=[^幕学放题工].{0,4}会$)", string.Empty).ToLowerInvariant();
        return (await Schedule.ListRangeAsync(now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), now.AddDays(120).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false))
            .Any(b => (Bare(b.Title ?? string.Empty).StartsWith(Bare(cards[0].Title), StringComparison.Ordinal)
                          // "my ABC123 quiz got moved" with a card "quiz" waiting and ABC123 Test 1 in the calendar: the course is said (built-in 1.5B, 12-24)
                          || CodeIn(said) is { Length: > 0 } code && CodeIn(cards[0].Title).Length == 0 && CodeIn(b.Title ?? string.Empty) == code)
                      && (b.Date != now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) || string.IsNullOrEmpty(b.End) || string.CompareOrdinal(b.End, now.ToString("HH:mm", CultureInfo.InvariantCulture)) > 0));
    }

    // F6: with its 把 still in front, "小组会" was the name of the one with no place only, and "小组会（图书馆讨论室2）" was never offered
    private static readonly Regex UpToBa = new(@"^.*(?:把|将)\s*", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    /// <summary>T41 has a button for this many at most; the rest is named by its day.</summary>
    private const int MostPicks = 6;

    /// <summary>"怎么把明天的小组会改到周五", read as a change: it asks for the change to be made (design 50, A8), not what was done.</summary>
    private static readonly Regex HowToMove = new(@"(?:怎么|怎样|如何)(?:才能|可以|能)?把|\bhow\s+(?:do|can|could|to)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"羽毛球什么时候改到周六的", "when was badminton moved to Friday?": what was done, not what to do.</summary>
    private static readonly Regex AskedAbout = new(@"(?:什么时候|几时|谁|为什么|为啥|怎么|怎样|如何)[^，。,；;]{0,8}(?:改|换|挪|推|提前|延)|\b(?:when|why|who|how)\s+(?:was|were|did|do|does|moved|changed|can|to)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What may stand between the thing and the word of the change: "碰头那个往后(挪)", "牙医那条时间(改)".</summary>
    private static readonly Regex SubjectTail = new(@"的?(?:地点|地方|场地|教室)\s*$|^\s*(?:can|could|should|let['’]?s\s+(?:do|have))\s+|(?:往|向)[前后]|(?:那|这)[个条件场节次](?:事情?|安排|日程)?|\b(?:is|are|was|has|been|be|now|should)\b|\b(?:the\s+)?one\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The thing is pointed at right in front of the change: it is one even when nothing has its name, and T40 says so.</summary>
    private static readonly Regex PointedAt = new(@"\S(?:那|这)[个条件场节次](?:事情?|安排|日程)?\s*(?:的?时间)?\s*(?:往|向)?[前后]?\s*$", RegexOptions.CultureInvariant);

    /// <summary>Words with 改 or 换 in them that move nothing: "改天再约", "换句话说", "改善".</summary>
    private static readonly Regex NotSubject = new(@"^(?:改(?:天|日(?!期)|善|进|正|主意|良|革|编|写)|换(?:句话|个话题|衣|乘|位|人)|提前(?:告诉|说|通知|准备|预习))", RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 50: 「推迟、提前 {时长}」 adds the length to the old time ("推迟一小时", "提前两天", "往后挪半小时", "an hour later", "two days
    /// earlier"); earlier is negative. Null without one of those words before the length (or later / earlier after it). A reminder lead
    /// ("提前一小时提醒我") and a request to come early ("提前十分钟到场") are no shift.
    /// </summary>
    internal static (TimeSpan Time, int Days)? ShiftSaid(string said)
    {
        var plain = WithExtraDays(DoneEarly.Replace(LeadRequest.Replace(said ?? string.Empty, " "), " "));
        // counted from the day it stands on: 「改到第二天」, 「推到前一天同一时间」, "to the same time next week"
        if (OwnDays.Match(plain) is { Success: true } own) return (TimeSpan.Zero, own.Groups["week"].Success ? 7 : own.Groups["back"].Success ? -1 : 1);
        if (ShiftBy.Match(plain) is not { Success: true } m)
        {
            // 12-23: said in other words ("晚半小时", "往后挪个一小时"), and no clock time to move it to
            if (ImageEvents.TimeOf(plain) is not null || MinutesSaid(plain) is not { } other) return null;
            return MovesLater.IsMatch(plain) ? (other, 0) : MovesEarlier.IsMatch(plain) ? (-other, 0) : null;
        }

        var sign = m.Groups["early"].Success ? -1 : 1;
        var amount = m.Groups["amt"].Value.Trim();
        if (ShiftDays.Match(amount) is { Success: true } d)
        {
            var n = (d.Groups["n"].Success ? d.Groups["n"] : d.Groups["en"]).Value.ToLowerInvariant() switch
            {
                "一" => 1, "两" or "二" => 2, "三" => 3, "四" => 4, "五" => 5, "六" => 6, "七" => 7, "十" => 10,
                var v => (int)EnglishNumber(v),
            };
            if (d.Groups["week"].Success) n *= 7;
            return n is > 0 and <= 60 ? (TimeSpan.Zero, sign * n) : null;
        }

        return MinutesSaid(amount) is { } length ? (sign * length, 0) : null;
    }

    /// <summary>A length as every other rule reads it: 「四十五分钟」, 「一刻钟」 and 「十分钟」 were not among the words of the shift.</summary>
    private static TimeSpan? MinutesSaid(string words) => SaidLength(words) ?? (RelativeDates.LongIn(words) is > 0 and var minutes ? TimeSpan.FromMinutes(minutes) : null);

    private static readonly Regex OwnDays = new(@"(?:改|挪|推|推迟|换|移|调|延|延后|顺延|提前)(?:到|至)\s*(?:(?<next>后一天|第二天|隔天|次日)|(?<back>前一天|头一天)|(?<week>下(?:个)?(?:周|星期|礼拜)的?(?=同一?个?时间|同样的?时间|这个时候|老时间|原来?的?时间)))(?:的?(?:同一?个?时间|同样的?时间|这个时候|老时间|原来?的?时间))?(?=\s*(?:[，,。；;！!？?]|吧|了|$))"
        + @"|\b(?:move|push|shift|change|reschedule|postpone|put|bring|moved|pushed|shifted|changed|rescheduled|postponed)\b[^.?!;]{0,60}?\bto\s+(?:(?<week>(?:the\s+)?same\s+(?:time|slot|day(?:\s+and\s+time)?)\s+next\s+week|next\s+week,?\s+(?:at\s+)?(?:the\s+)?same\s+(?:time|slot|day))|(?<next>the\s+(?:day\s+after|next\s+day|following\s+day))|(?<back>the\s+(?:day\s+before|previous\s+day)))(?=\s*(?:[,.;!?]|at\s+the\s+same|same\s+time|instead|please|$))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static (TimeSpan Time, int Days)? ShiftSaidForTests(string said) => ShiftSaid(said);

    private static readonly Regex ShiftBy = new(
        @"(?:(?<late>(?:晚|迟|推迟|延后)开始|推迟|推后|延后|挪后|拖后|顺延|后延|后推|往后(?:推|挪|移|拖|延|放|错|顺延)?|向后(?:推|挪|移|拖|延)?|(?<![往向])拖了?(?=\s*[\d一二两三四五六七八九十半]))|(?<early>(?:早|提前|提早)开始|提前|提早|往前(?:推|挪|移|提|赶)?|向前(?:推|挪|移)?|挪前))了?\s*(?<amt>[^，。,.；;！!？?\s到至]{1,12})"
        + @"|(?<amt>\b(?:\d{1,3}(?:\.\d)?|an?|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|fifteen|twenty|thirty|forty|forty-?five|ninety|half\s+an)\s*(?:days?|weeks?|hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+half)?)\s+(?:(?<late>later)|(?<early>earlier))\b"
        // 「时间晚半小时」, 「早一个小时开始」; not 「今晚两个小时」, nor 「我晚十分钟到」
        + @"|(?:(?<late>(?<![今明昨前后当每周天傍夜早一二三四五六日])晚)|(?<early>(?<![今明昨每清大一最多])早))了?\s*(?<amt>(?:半个?|(?:\d{1,3}|[一两二三四五六七八九十]{1,3})\s*个?半?)\s*(?:小时|钟头|分钟|天|周|星期|礼拜))(?!\s*(?:就|才)?(?:到|来|去|进|交|起|睡|走|回|出|结束|下课))"
        // "hand it in a day early"
        + @"|(?<amt>\b(?:\d{1,2}|an?|one|two|three|four|five|six)\s+(?:days?|weeks?))\s+(?<early>early)\b"
        // "the class starts 30 minutes late"
        + @"|\b(?:is|are|starts?|starting|begins?|runs?|running)\s+(?:about\s+)?(?<amt>(?:\d{1,3}|an?|one|two|half\s+an|five|ten|fifteen|twenty|thirty|forty-?five)\s*(?:hours?|hrs?|minutes?|mins?))\s+(?:(?<late>late)|(?<early>early))\b"
        // "postpone it by two hours", "push it back an hour", "bring it forward by a day"
        + @"|(?:(?<late>\b(?:postpone|delay|push\s+back|move\s+back)\b[^.?!;]{1,60}?\bby|\bpush(?:ed)?\b[^.?!;]{0,60}?\bby|\b(?:push|move)\b[^.?!;]{1,60}?\bback)|(?<early>\bbring\s+forward\b[^.?!;]{1,60}?\bby|\b(?:bring|move)\b[^.?!;]{1,60}?\bforward|\b(?:bring|move|shift)\b[^.?!;]{1,60}?\bup(?=\s+by\b)))\s+(?:by\s+)?(?<amt>(?:\d{1,3}(?:\.\d)?|an?|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|fifteen|twenty|thirty|forty|forty-?five|ninety|half\s+an)\s*(?:days?|weeks?|hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+half)?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ShiftDays = new(
        @"^(?:(?<n>\d{1,2}|[一两二三四五六七十])\s*(?:天|日)|(?<week>(?<n>[一两二三四]|\d)\s*(?:周|个星期|个礼拜|星期))|(?<en>\d{1,2}|an?|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)\s*(?:days?|(?<week>weeks?)))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string Counted = @"(?=\s*(?:了|个)?\s*[\d一二两三四五六七八九十半])";
    private static readonly Regex MovesLater = new(@"(?:往|向)后|推后|推迟|延后|延迟|延期|(?<![今明昨前后当每周天傍夜早一二三四五六日])晚" + Counted + @"|\b(?:later|back|postpone\w*|delay\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex MovesEarlier = new(@"(?:往|向)前|提前|(?<![今明昨每清大最])早" + Counted + @"|\b(?:earlier|forward|ahead)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The letters and digits of a text, in small letters.</summary>
    private static string Squeezed(string s) => Regex.Replace(s, @"[\s\p{P}\p{S}]", string.Empty).ToLowerInvariant();

    /// <summary>What an entry is called, its place left off.</summary>
    private static string BareTitle(ChangeTarget t) => t.Block is { } b ? PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title : t.Title;

    /// <summary>The one found is the thing the sentence names: one name stands whole in the other, in either language, and no other hour is said for it.</summary>
    /// <summary>「实验报告」 of the only 「实验三报告」, as "lab report" is "Lab report 3": the name without its number.</summary>
    private static readonly Regex NumberedName = new(@"\b(?:day|week|night|morning|afternoon|evening|mon|tues|wednes|thurs|fri|satur|sun)(?:day)?\b|\bday\s*\d|[天日周晚]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool ButForNumber(string thing, string title)
    {
        var (said, bare) = (Regex.Replace(thing, @"\s+", string.Empty), Regex.Replace(Regex.Replace(title, @"(?<![A-Za-z])[A-Za-z]{2,4}\s?\d{3}[A-Za-z]?(?![A-Za-z0-9])", string.Empty), @"第?[一二三四五六七八九十0-9]+[号次]?|\s+", string.Empty));
        return said.Length > 2 && said.Any(SearchTerms.IsCjk) && !Regex.IsMatch(said, "[一二三四五六七八九十0-9]") && bare.Length < title.Length && bare == said;
    }

    private static bool Exactly(string thing, ChangeTarget target, string? oldStart)
    {
        var own = BareTitle(target);
        if (!string.IsNullOrEmpty(oldStart) && target.Start.Length > 0 && target.Start != oldStart) return false;
        if (SameTest(thing, own) || OtherTongue.Alike(thing, own)) return true;   // 「期末考试」 and "ABC551 final exam" beside 「考ABC441期末考试」: the first one was moved without a word (walk of 029887b1, 12-25)
        static string Bare(string s) => Regex.Replace(Unsplit(s), @"[\s\p{P}\p{S}的]", string.Empty).ToLowerInvariant();
        var (name, title) = (Bare(thing), Bare(own));
        if (title.Length == 0 || name.Contains(title, StringComparison.Ordinal) || title.Contains(name, StringComparison.Ordinal)
            || Bare(WithTitleEquivalents(thing.ToLowerInvariant())).Contains(title, StringComparison.Ordinal) || Bare(WithTitleEquivalents(own.ToLowerInvariant())).Contains(name, StringComparison.Ordinal)) return true;
        static HashSet<string> Words(string s) => Regex.Matches(s.ToLowerInvariant(), @"[a-z0-9]{2,}").Select(m => m.Value).Where(w => !TitleStop.Contains(w) && !StopWords.Contains(w)).ToHashSet(StringComparer.Ordinal);
        return !thing.Any(SearchTerms.IsCjk) && Words(thing) is { Count: > 0 } a && Words(own) is { Count: > 0 } b && (a.IsSubsetOf(b) || b.IsSubsetOf(a));
    }

    /// <summary>12-24: "my ABC123 quiz" is the "ABC123 Test 1" of the calendar: a quiz and a test are one kind, the course is the same, and nothing else is said of it.</summary>
    private static bool SameTest(string thing, string title)
    {
        return CodeIn(thing) is { Length: > 0 } code && code == CodeIn(title) && TestWord.IsMatch(title) && TestWord.IsMatch(thing)
            && Regex.Replace(TestWord.Replace(CodeSaid.Replace(thing, " "), " "), @"[\s\p{P}\p{S}的]|\b(?:my|the|our)\b", string.Empty, RegexOptions.IgnoreCase).Length == 0;
    }

    private static string CodeIn(string s) => Regex.Replace(CodeSaid.Match(s).Value, @"\s", string.Empty).ToUpperInvariant();

    /// <summary>The course code said right in front of the thing, or in it; empty when there is none.</summary>
    private static string CourseOf(string said, string thing)
    {
        if (CodeIn(thing) is { Length: > 0 } own) return own;
        if (thing.Length == 0) return string.Empty;
        foreach (Match m in CodeSaid.Matches(said))
            if (Regex.IsMatch(said[(m.Index + m.Length)..], @"^\s*(?:的|['’]s)?\s*" + Regex.Escape(thing), RegexOptions.IgnoreCase) && !Regex.IsMatch(said[..m.Index], @"(?:\b(?:in|at|room)|在|@)\s*$", RegexOptions.IgnoreCase))
                return CodeIn(m.Value);
        return string.Empty;
    }

    private static readonly Regex CodeSaid = new(@"(?<![A-Za-z])[A-Za-z]{2,5}\s?\d{3,4}[A-Za-z]?(?![A-Za-z\d])", RegexOptions.CultureInvariant);
    private static readonly Regex TestWord = new(@"小测验?|测验|(?<![A-Za-z])(?:quiz(?:zes)?|tests?)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool ExactlyForTests(string thing, string title, string start = "", string? oldStart = null) => Exactly(thing, new ChangeTarget(null, title, default, start, string.Empty), oldStart);

    /// <summary>A target as a button shows when it is: its day and hours, a task its due date.</summary>
    private static string WhenShown(ChangeTarget t) => t.Date == DateTime.MinValue
        ? PromptLanguage.A("没有截止日期", "no deadline")
        : t.Task is not null || t.Due ? FrameMessages.DueWhen(t.Date, t.Start)
        : FrameMessages.When(t.Date, t.Start.Length == 0 ? null : t.Start, t.End.Length == 0 ? null : t.End, t.Start.Length == 0);

    /// <summary>
    /// One thing to change, a card or an entry or a task: a day that does not fit its weekday
    /// is asked about (T10), and what else the sentence asked for is said to be not done.
    /// </summary>
    private async Task<ChatReply> ChangeTargetAsync(ChangeTarget t, PendingRevision change, string thing, string message, CancellationToken ct, bool pastAccepted = false)
    {
        if (change.Clash is { } mm)
        {
            var open = CurrentFrame;
            var f = open ?? NewFrame("typed", message);
            if (open is null) f.Waiting = "which";
            _changeAsk = new ChangeAsk(thing, change, [t], open is null, change)
            {
                Turn = _turnNo, FrameId = f.Id, Options = [change with { Date = mm.Date, Clash = null }, change with { Date = mm.ByWeekday, Clash = null }],
            };
            return FrameReply(FrameMessages.T10(mm.Written, FrameMessages.WeekdayOf(mm.Date), mm.SaidDay),
                [new ChatAction(FrameMessages.UseDay(mm.Date), Act(f, "c1:opt:0")), new ChatAction(FrameMessages.UseDay(mm.ByWeekday), Act(f, "c1:opt:1")),
                 new ChatAction(FrameMessages.DontChange(), Act(f, "c1:keep"))]);
        }

        // 「提前一小时开始，提前半小时结束」: each of the two by itself (BothEnds.cs, 12-27)
        if (t.Task is null && !t.Due && _meant?.Read.Say.Count is null or 1 && BothEnds.Of(_meant?.Typed ?? _typed ?? message) is var (startBy, endBy) && TimeOnly.TryParse(t.Start, CultureInfo.InvariantCulture, out _) && TimeOnly.TryParse(t.End, CultureInfo.InvariantCulture, out _))
        {
            var (from1, until1) = (Clock(t.Start) + TimeSpan.FromMinutes(startBy), Clock(t.End) + TimeSpan.FromMinutes(endBy));
            if (from1 >= TimeSpan.Zero && until1 > from1 && until1 < TimeSpan.FromHours(24))
                change = change with { Ends = null, Start = from1.ToString(@"hh\:mm", CultureInfo.InvariantCulture), End = until1.ToString(@"hh\:mm", CultureInfo.InvariantCulture), EndAssumed = false, Half = null };
        }

        if (change.Ends is { } ends)
        {
            // a task has no length, only an hour it is due at; a waiting card gets its new end from its own start
            if (t.Task is not null || t.Due) change = change with { Ends = null, Start = ends.To is { } at ? ImageEvents.TimeOf(at)?.Start : null, TimeWords = ends.To };
            else if (t.ProposalId is not null)
            {
                if (EndNow(ends, t.Start, t.End) is not var (cardEnd, _)) return AskWhen(t);
                change = change with { Ends = null, Start = t.Start, End = cardEnd };
            }
        }

        // "tuesday 9.30 in the morning then", shown, and "he said 9": near the hour that was shown
        var stoodAt = _cardShown is { } shown9 && _turnNo - shown9.Turn <= 3 && shown9.Title.Equals(t.Title, StringComparison.OrdinalIgnoreCase) && Regex.Match(shown9.Now, @"\b\d{2}:\d{2}\b") is { Success: true } at9 ? at9.Value : t.Start;
        if (stoodAt != t.Start && t.Task is null && !t.Due && HalfUnsure(change, t.Start) is var (early9, late9) && HalfUnsure(change, stoodAt) is null && change.Start is not null)
            change = Math.Abs(MinutesOf(early9.Start!) - MinutesOf(stoodAt)) <= Math.Abs(MinutesOf(late9.Start!) - MinutesOf(stoodAt)) ? early9 : late9;
        else if (t.Task is null && !t.Due && HalfUnsure(change, t.Start) is var (early, late))
        {
            var open = CurrentFrame;
            var f = open ?? NewFrame("typed", message);
            if (open is null) f.Waiting = "which";
            _changeAsk = new ChangeAsk(thing, change, [t], open is null, change) { Turn = _turnNo, FrameId = f.Id, Options = [early, late], Halves = true };
            return FrameReply(FrameMessages.T222(t.Title, Regex.Replace(change.TimeWords!, @"^\s*(?:to|at|from)\s+", string.Empty, Loose).Trim()),
                [new ChatAction(FrameMessages.Morning(), Act(f, "c1:opt:0")), new ChatAction(FrameMessages.Evening(), Act(f, "c1:opt:1")), new ChatAction(FrameMessages.DontChange(), Act(f, "c1:keep"))]);
        }

        _lastChange = new LastChange(change.Said, thing, t, _turnNo);
        if (_onlyIf && t.ProposalId is not null) return FrameReply(FrameMessages.T22());   // not worked out for a card that waits: it stays as it is
        if (AskHourOf(t, change) is { } which) return which;
        var before = Gate.Pending().Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var reply = t.ProposalId is { } id ? ReviseCard(id, WithHour(change, t.Start)) : await StageChangeAsync(t, change, thing, pastAccepted, message, ct).ConfigureAwait(false);
        _lastChange = _lastChange with { Card = _atOnce.LastOrDefault() ?? Gate.Pending().FirstOrDefault(p => !before.Contains(p.Id))?.Id ?? t.ProposalId };
        return change.Rest is { Length: > 0 } rest ? reply with { Answer = reply.Answer + "\n" + FrameMessages.T124(rest) } : reply;
    }

    /// <summary>
    /// 12-24: "swap Tuesday's test to the morning", "把测验改到周三上午" of a test at three in the afternoon: which hour of it is asked, the day said is kept
    /// (T109). The hours stay when they are in that half already.
    /// </summary>
    private ChatReply? AskHourOf(ChangeTarget t, PendingRevision change)
    {
        if (change is not { Half: { } half, Start: null, TimeWords: null } || t.Task is not null || t.Due) return null;
        if (t.Start.Length > 0 && Clock(t.Start) is var at && half switch
            {
                "下午" or "傍晚" => at >= TimeSpan.FromHours(12) && at < TimeSpan.FromHours(19), "中午" => at >= TimeSpan.FromHours(11) && at < TimeSpan.FromHours(14),
                "晚上" => at >= TimeSpan.FromHours(18), "凌晨" => at < TimeSpan.FromHours(6), _ => at < TimeSpan.FromHours(12),
            }) return null;
        _changeWhen = new ChangeWhen(t, FrameClock(), half, change);
        static string When(DateTime day, string start, string end) => FrameMessages.When(day, start.Length == 0 ? null : start, end.Length == 0 ? null : end, start.Length == 0);
        var (now, waiting) = (When(t.Date, t.Start, t.End), (string?)null);
        // a change of it is waiting already ("改到周三同一时间"): the hour goes on that card, so its day is said as well
        if (Gate.Pending().FirstOrDefault(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate } c] && t.Block is { } b && IdOf(c.Payload) == b.Id)?.Changes[0].Payload is { } w
            && DateTime.TryParse(Field(w, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && When(day, Field(w, "start"), Field(w, "end")) is var other && other != now)
            waiting = other;
        return FrameReply(FrameMessages.T109(t.Title, now, half, waiting));
    }

    /// <summary>In English the day the thing is on may stand after the verb: "move the lecture on Friday to 4 pm", "push Friday's lab back an hour".</summary>
    private static bool OldDayFirst(string said, string day)
    {
        if (said.Any(SearchTerms.IsCjk) || said.IndexOf(day, StringComparison.Ordinal) is not (>= 0 and var at)) return false;
        return !Onto.IsMatch(said[..at]) && Onto.IsMatch(said[(at + day.Length)..]);
    }

    private static readonly Regex NewDayBehind = new(@"^\s*,?\s*(?:to|till|until|onto)\s+(?<d>(?:(?:this|next|the\s+following)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Onto = new(@"\b(?:to|till|until|onto|back|forward|by|later|earlier)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TheOneOn = new(@"[那这](?:一)?(?:个|条|节|件|场|堂)|\b(?:the|that)\s+one\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The next thing asked for in the same sentence.</summary>
    private static readonly Regex AnotherAsk = new(
        @"[，,。；;.]?\s*(?:(?:再|另外|还要|顺便|然后|并且|同时)\s*(?:帮我|给我)?\s*(?:加|添加|新增|记|安排)(?:上|一下)?|(?:and|then)\s+(?:also\s+)?(?:add|create|schedule)\b)(?:一?个|一条)?\s*(?<rest>\S.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);


    /// <summary>
    /// Design 50, B1–B6: the one calendar entry or unfinished task a sentence changes. The program reads the new values from the student's words
    /// (R4, B2); what they do not say stays (B3). A change card under To confirm, the calendar changes once it is confirmed (B5, T52); nothing new
    /// read T53, the same values T54, a day gone T81 (B4). No tool loop this turn (B7). One entry, one card: a change already waiting for the
    /// same entry is changed instead, from the values the student last asked for.
    /// </summary>
    private async Task<ChatReply> StageChangeAsync(ChangeTarget t, PendingRevision change, string thing, bool pastAccepted, string message, CancellationToken ct)
    {
        // the button or the next sentence may come after the entry was changed or deleted on the Calendar page: what it is now counts
        if (t.Block is { } known)
        {
            if ((await Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false)).FirstOrDefault(b => b.Id == known.Id) is not { } live
                || !DateTime.TryParse(live.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)) return FrameReply(FrameMessages.T42Gone(t.Title));
            t = new ChangeTarget(null, PlannerTools.Shown(live), on, live.Start ?? string.Empty, live.End ?? string.Empty, Block: live);
        }
        else if (t.Task is { } listed)
        {
            if ((await Tasks.ListAsync(ct).ConfigureAwait(false)).FirstOrDefault(x => x.Id == listed.Id && !x.Done) is not { } now)
                return FrameReply(PromptLanguage.A($"任务「{t.Title}」已经完成或者删掉了，所以没有改。", $"The task \"{t.Title}\" is done or deleted, so it was not changed.",
                    $"Tugas \"{t.Title}\" sudah selesai atau dipadam, jadi tugas itu tidak diubah."));
            var dated = TaskDue.TryParse(now.Due, out var dueDay, out var dueAt);
            t = new ChangeTarget(null, now.Title, dated ? dueDay.ToDateTime(TimeOnly.MinValue) : DateTime.MinValue, dated ? dueAt?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty : string.Empty, string.Empty, Task: now);
        }

        _changeSaid = (_turnNo, change.Said);
        var shift = change.Ends is null ? ShiftSaid(change.Said) : null;
        if (t.Task is { } task) return await StageTaskChangeAsync(t, task, change, thing, pastAccepted, message, ct).ConfigureAwait(false);
        var block = t.Block!;
        var waiting = Gate.Pending().FirstOrDefault(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate } c] && IdOf(c.Payload) == block.Id);
        var (baseDate, baseStart, baseEnd) = waiting?.Changes[0].Payload is { } w
            && DateTime.TryParse(Field(w, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var wd)
            ? (wd, Field(w, "start"), Field(w, "end"))
            : (t.Date, t.Start, t.End);
        var allDay = baseStart.Length == 0;
        change = WithDay(WithHour(change, baseStart), baseDate);
        var date = (change.Date ?? baseDate).AddDays(shift?.Days ?? 0);
        var (start, end, over) = (baseStart, baseEnd, (string?)null);
        if (change.Ends is { } ends)
        {
            if (EndNow(ends, baseStart, baseEnd) is not { } later) return AskWhen(t);
            (end, over) = later;
        }
        else if (change.Start is { } newStart)
        {
            // B3: a new start keeps the length (or a length the sentence says); past midnight 23:59 and T44's line
            start = newStart;
            if (change.EndAssumed || change.End is null)
            {
                var kept = KeptEnd(newStart, change.End, change.Said, allDay ? null : baseStart, allDay ? null : baseEnd, false);
                (end, over) = (kept.End ?? Ending(newStart, TimeSpan.FromHours(1)).End, kept.Over);
            }
            else end = change.End;
        }
        else if (shift is { Time: var by } && by != TimeSpan.Zero)
        {
            // an all-day entry has no hour to move: the student says when (T53)
            if (allDay) return AskWhen(t);
            var moved = Clock(baseStart) + by;
            var days = (int)Math.Floor(moved.TotalDays);
            date = date.AddDays(days);
            start = TimeOnly.FromTimeSpan(moved - TimeSpan.FromDays(days)).ToString("HH:mm", CultureInfo.InvariantCulture);
            if (baseEnd.Length > 0) (end, _, over) = Ending(start, Clock(baseEnd) >= Clock(baseStart) ? Clock(baseEnd) - Clock(baseStart) : TimeSpan.FromHours(24) + Clock(baseEnd) - Clock(baseStart));
        }

        // B6: the place may change, the title does not; the place the entry already has is no change (its own column since design 48, 4-10)
        // with a card waiting, "the place it has" is the card's: the old place said again takes that change back
        var (bare, hadPlace) = PlannerTools.TitleAndPlace(block.Title ?? string.Empty, block.Place);
        var nowPlace = waiting is null ? hadPlace : Field(waiting.Changes[0].Payload, "place");
        bool SamePlace(string? a, string? b) => string.Equals(a?.Trim() ?? string.Empty, b?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        var place = change.Place is { Length: > 0 } said && !SamePlace(said, nowPlace) ? said.Trim() : null;
        if (change is { Date: null, Start: null, Ends: null } && shift is null && string.IsNullOrWhiteSpace(change.Place)) return AskWhen(t);
        var allDayNow = start.Length == 0;
        string When(DateTime d, string s, string e) => FrameMessages.When(d, s.Length == 0 ? null : s, e.Length == 0 ? null : e, s.Length == 0);
        // "no, lunch tuesday", while its move to Saturday at ten waits: the Tuesday it is on, and not Tuesday at ten (12-28)
        if (waiting is not null && change is { Start: null, TimeWords: null or "", Ends: null } && ShiftSaid(change.Said) is null && MinutesSaid(change.Said) is null && date.Date == t.Date.Date && baseDate.Date != t.Date.Date && place is null) (start, end) = (t.Start, t.End);
        if (_onlyIf) return await WouldBeAsync(t, block, date, start, end, place, ct).ConfigureAwait(false);
        // 「她说想改到一点半」, then 「那就改到一点半吧」 (12-25): what waited is now the student's own word; "it is at that time already" was said, and it was not
        if (waiting is not null && date.Date == baseDate.Date && start == baseStart && end == baseEnd && place is null)
        {
            if (!Ordered(change.Said) || ChatChange.Was(waiting.Changes[0]) is null || !WriteAtOnce(waiting.Id, t.Title, When(t.Date, t.Start, t.End), When(date, start, end))) return FrameReply(FrameMessages.T249(t.Title, When(date, start, end)));
            await KeepChangedAsync(bare, date, start, ct).ConfigureAwait(false);
            return FrameReply(FrameMessages.T201(t.Title, When(t.Date, t.Start, t.End), When(date, start, end)));
        }

        // "dentist is moved to next monday", of one that is on that very Monday: the Monday after it (12-28)
        if (NwReader && waiting is null && shift is null && date.Date == baseDate.Date && start == baseStart && end == baseEnd && place is null && FbNextWeekday.IsMatch(change.Said) && GwMovesWord.IsMatch(_meant?.Typed ?? _rawSaid ?? change.Said) && !HourSaid.IsMatch(change.Said) && BareHourIn(change.Said) is null) date = date.AddDays(7);
        if (date.Date == baseDate.Date && start == baseStart && end == baseEnd && place is null)
            return FrameReply(FrameMessages.T54(PlannerTools.Told(bare, string.IsNullOrWhiteSpace(nowPlace) ? null : nowPlace), When(baseDate, baseStart, baseEnd)));
        // back to what the calendar has ("还是周五吧"): the card waiting for it is taken away, there is nothing to change
        if (waiting is not null && date.Date == t.Date.Date && start == t.Start && end == t.End && SamePlace(place ?? nowPlace, hadPlace))
            return Gate.Reject(waiting.Id).Ok ? FrameReply(FrameMessages.T54Back(t.Title, When(t.Date, t.Start, t.End))) : FrameReply(FrameMessages.T22());
        if (!pastAccepted && AskYear(t, change, thing, message) is { } year) return year;
        if (date.Date < FrameClock().Date && !pastAccepted) return AskPast(t, change, thing, date, message);
        _changeWhen = new ChangeWhen(t, FrameClock());
        if (waiting is not null)
        {
            var again = ReviseCard(waiting.Id, new PendingRevision(change.Said, date, change.DateWords, allDayNow ? null : start, allDayNow ? null : end, false, change.TimeWords,
                Place: place));
            var over2 = allDayNow ? null : await ChangeClashAsync(block.Id, date, start, end, ct).ConfigureAwait(false);
            // the student's own change that waited (it only wondered then) and is now ordered; a mail's or the portal's keeps its card
            if (Ordered(change.Said) && ChatChange.Was(waiting.Changes[0]) is not null && Gate.Get(waiting.Id) is { Status: ProposalStatus.Pending } card
                && Field(card.Payload, "date") == date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) && Field(card.Payload, "start") == start
                && WriteAtOnce(waiting.Id, t.Title, When(t.Date, t.Start, t.End), When(date, start, end)))
            {
                await KeepChangedAsync(bare, date, start, ct).ConfigureAwait(false);
                // the place that waited is said as well: "now Sat 16:00-17:00 (it was Sat 16:00-17:00)" told nothing (12-27)
                var newPlace = place ?? (Field(card.Payload, "place") is { Length: > 0 } stood && !SamePlace(stood, hadPlace) ? stood : null);
                again = FrameReply(newPlace is not null && date.Date == t.Date.Date && start == t.Start && end == t.End ? FrameMessages.T202(t.Title, When(t.Date, t.Start, t.End), newPlace)
                    : FrameMessages.T201(t.Title, When(t.Date, t.Start, t.End), When(date, start, end) + FrameMessages.AtPlace(newPlace)));
            }

            return allDayNow ? again : again with { ClashLine = over2 };
        }

        // "coach moved um thursday swim to like five so change the thursday one not tomorrow": the rules alone put Tuesday's training on the Thursday, where one of its name stands already (12-27)
        if (_rulesOnly && LeavesOver && (ReadsBeside ?? TrainedReader) && date.Date != t.Date.Date
            && (await Schedule.ListRangeAsync(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false)).Any(b => b.Id != block.Id && PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title.Trim().Equals(bare.Trim(), StringComparison.OrdinalIgnoreCase)))
            return LeftOver();

        var payload = new Dictionary<string, object?>
        {
            ["id"] = block.Id, ["date"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["start"] = start, ["end"] = end,
            ["title"] = bare,
            ["reason"] = "changed in the chat",
            ["was"] = new Dictionary<string, string?> { ["date"] = block.Date, ["start"] = block.Start, ["end"] = block.End, ["title"] = bare, ["place"] = hadPlace },
        };
        if ((place ?? hadPlace) is { Length: > 0 } at) payload["place"] = at;
        var (wasWhen, nowWhen) = (When(t.Date, t.Start, t.End), When(date, start, end) + FrameMessages.AtPlace(place));
        var wasAt = place is null ? string.Empty : FrameMessages.AtPlace(hadPlace);   // a new place is said with the old one
        var code = PromptLanguage.Code;
        var onlyPlace = place is not null && date.Date == t.Date.Date && start == t.Start && end == t.End;   // "switch my Wednesday meeting to the library"
        var summary = $"{PromptLanguage.L("来自对话", "From the chat")}（{AnswerDates.Stamp(DateTime.Now, code: code)}）\n"
                      + PromptLanguage.L("原文：", "Text: ") + MeetingLinks.MaskForDisplay(Typed(change.Said), code == "en" ? "en" : "zh") + "\n"
                      + (onlyPlace ? PromptLanguage.L($"地点改成 {place}{(string.IsNullOrEmpty(hadPlace) ? "" : $"（原来是 {hadPlace}）")}，时间不变：{wasWhen}", $"New place: {place}{(string.IsNullOrEmpty(hadPlace) ? "" : $" (it was {hadPlace})")}; the time stays: {wasWhen}",
                              $"Tempat baharu: {place}{(string.IsNullOrEmpty(hadPlace) ? "" : $" (asalnya {hadPlace})")}; masanya kekal: {wasWhen}")
                          : PromptLanguage.L($"原来 {wasWhen}{wasAt}，改到 {nowWhen}", $"Was {wasWhen}{wasAt}; now {nowWhen}", $"Asalnya {wasWhen}{wasAt}; kini {nowWhen}"))
                      + (over is null ? string.Empty : "\n" + FrameMessages.KeptOvernight(over, true));
        var proposal = ((ApprovalGate)Gate).Propose(PromptLanguage.L($"修改日程：{block.Title}", $"Change: {block.Title}", $"Ubah: {block.Title}"), summary,
            PlannerTools.TargetScheduleUpdate, JsonSerializer.Serialize(payload));
        await Sandbox.AppendThoughtAsync($"staged a change (typed) -> {proposal.Id}", ct).ConfigureAwait(false);
        // design 22a, S1: said only once the proposal reads back as waiting
        if (Gate.Get(proposal.Id)?.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.NotStaged(block.Title ?? string.Empty));
        // B5, design 31: an overlap is said under the answer (the turn's own check reads only new entries); read before it is written, or it would overlap itself
        var clash = allDayNow ? null : await ChangeClashAsync(block.Id, date, start, end, ct).ConfigureAwait(false);
        // an entry of a day that is over is no plan any more: 「我上次打羽毛球是哪天」, 「改到周五行不行」 (12-25)
        if (!Ordered(change.Said)) NoteMeant($"shown and not written: it is not ordered outright{(_meant is { Orders: false } ? " (by the reading)" : string.Empty)}");
        var done = Ordered(change.Said) && t.Date.Date >= FrameClock().Date && WriteAtOnce(proposal.Id, t.Title, wasWhen + wasAt, nowWhen);
        if (done) await KeepChangedAsync(bare, date, start, ct).ConfigureAwait(false);
        else if (!onlyPlace) _cardShown = (proposal.Id, t.Title, wasWhen + wasAt, nowWhen, false, c => KeepChangedAsync(bare, date, start, c), _turnNo);
        var reply = FrameReply((onlyPlace ? done ? FrameMessages.T202(t.Title, wasWhen, place!) : FrameMessages.T52Place(t.Title, wasWhen, place!)
            : done ? FrameMessages.T201(t.Title, wasWhen, nowWhen) : FrameMessages.T52(t.Title, wasWhen, nowWhen)) + (over is null ? string.Empty : "\n" + FrameMessages.KeptOvernight(over)));
        return allDayNow ? reply : reply with { ClashLine = clash };
    }

    /// <summary>Design 50, B1–B5 for an unfinished task: its due date (and time) moves; the title and the level stay.</summary>
    private async Task<ChatReply> StageTaskChangeAsync(ChangeTarget t, TaskItem task, PendingRevision change, string thing,
        bool pastAccepted, string message, CancellationToken ct)
    {
        var waiting = Gate.Pending().FirstOrDefault(p => p.Changes is [{ Target: BuiltinTools.TargetTasksUpdate } c] && IdOf(c.Payload) == task.Id);
        var baseDue = waiting is null ? task.Due ?? string.Empty : Field(waiting.Changes[0].Payload, "due");
        if (change.Date is null && (at0(message) || change is { EndAssumed: false, Start: { Length: > 0 }, End: { Length: > 0 } } && Regex.IsMatch(message, @"开始|\bstart|\bbegin", RegexOptions.IgnoreCase))) return AskWhen(t);
        if (DueMoved(baseDue, change) is not var (due, day, at)) return AskWhen(t);
        // 「空出来的时间改ppt，七点半开始，两个小时」 (12-27)
        static bool at0(string m) => Regex.IsMatch(m, @"[点时分]半?(?:开始|起)|\b(?:start(?:ing)?|begin(?:ning)?)\s+(?:at|from)\b", RegexOptions.IgnoreCase);   // a last day does not begin
        var nowWhen = FrameMessages.DueWhen(day, at);
        if (_onlyIf)
        {
            _wouldBe = due != baseDue;
            _wouldBeAt = (t.Title, day, at is { } hour ? hour.ToString() ?? string.Empty : string.Empty, string.Empty, true, _turnNo);
            return FrameReply(FrameMessages.T226(t.Title, nowWhen));
        }

        if (due == baseDue) return FrameReply(FrameMessages.T54(t.Title, nowWhen));
        if (waiting is not null && due == (task.Due ?? string.Empty)) return Gate.Reject(waiting.Id).Ok ? FrameReply(FrameMessages.T54Back(t.Title, nowWhen)) : FrameReply(FrameMessages.T22());
        if (!pastAccepted && AskYear(t, change, thing, message) is { } year) return year;
        if (day.Date < FrameClock().Date && !pastAccepted) return AskPast(t, change, thing, day, message);
        var wasWhen = TaskDue.TryParse(task.Due, out var oldDay, out var oldAt)
            ? FrameMessages.DueWhen(oldDay.ToDateTime(TimeOnly.MinValue), oldAt?.ToString("HH:mm", CultureInfo.InvariantCulture))
            : PromptLanguage.A("没有截止日期", "no deadline");
        var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = task.Id, ["title"] = task.Title, ["due"] = due, ["level"] = task.Level, ["reason"] = "changed in the chat",
            ["was"] = new Dictionary<string, string?> { ["due"] = task.Due },
        });
        var code = PromptLanguage.Code;
        var summary = $"{PromptLanguage.L("来自对话", "From the chat")}（{AnswerDates.Stamp(DateTime.Now, code: code)}）\n"
                      + PromptLanguage.L("原文：", "Text: ") + MeetingLinks.MaskForDisplay(Typed(change.Said), code == "en" ? "en" : "zh") + "\n"
                      + PromptLanguage.L($"截止：原来 {wasWhen}，改到 {nowWhen}", $"Due: was {wasWhen}; now {nowWhen}", $"Tarikh akhir: asalnya {wasWhen}; kini {nowWhen}");
        _changeWhen = new ChangeWhen(t, FrameClock());
        var cardTitle = PromptLanguage.L($"修改任务：{task.Title}", $"Change task: {task.Title}", $"Ubah tugas: {task.Title}");
        if (waiting is not null)
        {
            // a mail's card for this task keeps waiting; the student's own that waited is written once it is ordered
            var own = Field(waiting.Changes[0].Payload, "reason") == "changed in the chat";
            if (!((ApprovalGate)Gate).Revise(waiting.Id, [new Change(BuiltinTools.TargetTasksUpdate, payload)], cardTitle, summary).Ok) return FrameReply(FrameMessages.T22());
            return own ? await SayTaskAsync(waiting.Id).ConfigureAwait(false) : FrameReply(FrameMessages.T52(t.Title, wasWhen, nowWhen, task: true));
        }

        var proposal = ((ApprovalGate)Gate).Propose(cardTitle, summary, BuiltinTools.TargetTasksUpdate, payload);
        await Sandbox.AppendThoughtAsync($"staged a task change (typed) -> {proposal.Id}", ct).ConfigureAwait(false);
        if (Gate.Get(proposal.Id)?.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.TaskNotStaged(task.Title));
        return await SayTaskAsync(proposal.Id).ConfigureAwait(false);

        async Task<ChatReply> SayTaskAsync(string id)
        {
            if (!Ordered(change.Said) || change is { End.Length: > 0, EndAssumed: false } || !WriteAtOnce(id, t.Title, wasWhen, nowWhen))
            {
                _cardShown = (id, t.Title, wasWhen, nowWhen, true, c => KeepChangedTaskAsync(task.Title, due, day, at, c), _turnNo);
                return FrameReply(FrameMessages.T52(t.Title, wasWhen, nowWhen, task: true));
            }

            await KeepChangedTaskAsync(task.Title, due, day, at, ct).ConfigureAwait(false);
            return FrameReply(FrameMessages.T201(t.Title, wasWhen, nowWhen, task: true));
        }
    }

    /// <summary>B4: T53, and the next sentence is read for the new day, hours or place (<see cref="ChangeWhenAsync"/>).</summary>
    private ChatReply AskWhen(ChangeTarget t)
    {
        _changeWhen = new ChangeWhen(t, FrameClock());
        return FrameReply(t.Date == DateTime.MinValue ? FrameMessages.T53(t.Title, null) : FrameMessages.T53(t.Title, WhenShown(t)),
            t.Block is null ? null : [new ChatAction(FrameMessages.OpenThisDay(), CalendarDayAction + t.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))]);
    }

    /// <summary>
    /// B4 with Fable's ruling of 12-19 (待定 1558): a new day already gone asks T81. 「仍改到…」 stages the change anyway (c1:past), 「不改」
    /// changes nothing (c1:keep, T68). Only the day counts, not the hour (22a P8).
    /// </summary>
    private ChatReply AskPast(ChangeTarget t, PendingRevision change, string thing, DateTime day, string message) =>
        AskAnyway(t, change, thing, message, FrameMessages.T81(day), FrameMessages.ChangeAnyway(day));

    /// <summary>
    /// 22a D3 for a change, as for adding: a written date without a year that has passed this year is asked about (T30), never moved to
    /// next year without a word. Null when the date needs no question.
    /// </summary>
    private ChatReply? AskYear(ChangeTarget t, PendingRevision change, string thing, string message) =>
        change.Date is { } date && IntentFrame.PassedNext(change.DateWords, date, FrameClock().Date) is { } next
            ? AskAnyway(t, change with { Date = next }, thing, message, FrameMessages.T30(change.DateWords!, next), FrameMessages.Yes())
            : null;

    private ChatReply AskAnyway(ChangeTarget t, PendingRevision change, string thing, string message, string question, string yes)
    {
        var open = CurrentFrame;
        var f = open ?? NewFrame("typed", message);
        if (open is null) f.Waiting = "which";
        _changeAsk = new ChangeAsk(thing, change, [t], open is null, change, Past: true) { Turn = _turnNo, FrameId = f.Id };
        return FrameReply(question, [new ChatAction(yes, Act(f, "c1:past")), new ChatAction(FrameMessages.DontChange(), Act(f, "c1:keep"))]);
    }

    /// <summary>
    /// T81 or T30 answered in words instead of by its buttons ("不用了", "还是改吧", "yes"); null for any other sentence, which goes on as usual.
    /// Only in the turn after the question, while its frame is open: a "好" said to something else later must not bring the change back.
    /// </summary>
    private async Task<ChatReply?> PastAnsweredAsync(string message, CancellationToken ct)
    {
        if (_changeAsk is not { Past: true } ask || ask.Turn != _turnNo - 1 || CurrentFrame?.Id != ask.FrameId) return null;
        if (RefusesOnly(message) || KeepSaid.IsMatch(message)) return await ChangeChoiceAsync("c1:keep", ct).ConfigureAwait(false);
        return ChangeSaid.IsMatch(message) ? await ChangeChoiceAsync("c1:past", ct).ConfigureAwait(false) : null;
    }

    private static readonly Regex KeepSaid = new(
        @"^\W*(?:(?:那|就|还是|先)*(?:不改|别改|不用改|不要改|不|取消)(?:了|吧|啦)*|no|nope|nah|cancel(?:\s+(?:it|that))?|(?:no,?\s*)?(?:don'?t|do\s+not)\s+change(?:\s+(?:it|that))?)\W*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ChangeSaid = new(
        @"^\W*(?:(?:对|是|是的|嗯|好|好的|可以|要)?[，,\s]*(?:(?:那|就|还是|仍|仍然|照样)*(?:要)?改(?:到(?:这|那)一?天)?(?:吧|的)?)|就?(?:这|那)一?天(?:吧)?|对|是|是的|嗯|好|好的|可以|要|yes|yeah|yep|sure|ok(?:ay)?|(?:yes,?\s*)?(?:change\s+(?:it|that)(?:\s+anyway)?|do\s+it|go\s+ahead))\W*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>B4: the sentence after T53. Null when it gives no day, hour, shift or place: it goes on as any other sentence.</summary>
    private async Task<ChatReply?> ChangeWhenAsync(ChangeWhen asked, string message, CancellationToken ct)
    {
        var t = asked.Target;
        var said = IntentFrame.WithMonth(LeadRequest.Replace(message ?? string.Empty, " "), FrameClock().Date);
        // T109 asked which hour of the morning: "9", "at 10" is one
        if (asked.Half is { } of12 && HourAlone.Match(said) is { Success: true } digits && int.Parse(digits.Groups["h"].Value, CultureInfo.InvariantCulture) is >= 1 and <= 12 and var h12)
            said = $"{h12}:{(digits.Groups["m"].Success ? digits.Groups["m"].Value : "00")} {(of12 is "凌晨" or "早上" or "早晨" or "上午" && h12 != 12 || of12 == "中午" && h12 == 11 ? "am" : "pm")}";
        if (!OnlyWhen(said)) return null;
        var dates = ImageEvents.DatesIn(said, FrameClock().Date);
        var time = ImageEvents.TimeOf(said);
        var place = ImageEvents.RoomIn(said);
        var hour = time?.Text ?? BareHourIn(said);
        // the hour of the half that was said before: "九点" after "改到上午"
        if (hour is { Length: > 0 } && asked.Half is { } half && !IntentFrame.SaysHalfOfDay(said) && IntentFrame.WithHalf(hour, half, !hour.Any(SearchTerms.IsCjk), true) is { } of)
            (time, hour) = ((hour, of.Start, of.End, of.EndAssumed, false), half + hour);
        if (dates.Count == 0 && hour is null && place is null && ShiftSaid(said) is null) return null;
        var change = new PendingRevision(message!, dates.Count > 0 ? dates[0].Date : null, dates.Count > 0 ? dates[0].Text : null, time?.Start, time?.End,
            time?.EndAssumed ?? false, hour, Place: place) { Clash = dates.Count > 0 ? MismatchOf(said, FrameClock().Date) : null };
        if (asked.With is { } with) change = change with { Date = change.Date ?? with.Date, DateWords = change.DateWords ?? with.DateWords, Place = change.Place ?? with.Place };
        if (t.ProposalId is { } id)
        {
            if (Gate.Get(id) is not { } card || card.Status == ProposalStatus.Rejected) return null;
            if (card.Status == ProposalStatus.Pending) return ReviseCard(id, WithHour(change, t.Start));
            // confirmed since: it is a task by then
            if ((await Tasks.ListAsync(ct).ConfigureAwait(false)).LastOrDefault(k => !k.Done && k.Title == t.Title) is not { } task) return null;
            t = t with { ProposalId = null, Task = task };
        }

        return await ChangeTargetAsync(t, change, t.Title, message!, ct).ConfigureAwait(false);
    }

    /// <summary>12-23: the sentence says only a day, an hour, how far or a room ("改到周日", "还是四点吧"); one that names anything else is about that.</summary>
    private static bool OnlyWhen(string said)
    {
        // "push the badminton back by 60 minutes" right after the dentist was moved: the words of the shift went out as a whole, with the name in them, and the dentist moved again (12-25)
        if (ShiftOfThing.Match(said) is { Success: true } moved && !NoThingMoved.IsMatch(moved.Groups["x"].Value.Trim())) return false;
        var rest = ShiftBy.Replace(said, " ");
        if (ImageEvents.TimeOf(rest) is null) rest = BareHourSaid.Replace(BareSpanEn.Replace(rest, " "), " ");   // "上午11点" goes as a whole, or 上午 is left over
        if (ImageEvents.RoomIn(rest) is { Length: > 0 } room) rest = rest.Replace(room, " ", StringComparison.OrdinalIgnoreCase);
        return MoveOnly.Replace(ContentOf(rest), string.Empty).Length == 0;
    }

    public static bool OnlyWhenForTests(string said) => OnlyWhen(said);

    private static readonly Regex
        ShiftOfThing = new(@"\b(?:push|move|bring|shift|postpone|delay|put)(?:e?d)?\s+(?:back\s+|forward\s+|up\s+)?(?<x>[^.?!;,]{1,60}?)\s+(?:back|forward|up|by|(?:an?|half\s+an|\d{1,3}|one|two|three|four|five|ten|fifteen|twenty|thirty)\s+(?:hours?|hrs?|minutes?|mins?|days?|weeks?)\s+(?:later|earlier))\b", Loose),
        NoThingMoved = new(@"^(?:(?:please|just|again|maybe|then|back|forward|up)\s*)*(?:it|that|this|them|both|(?:that|this|the|the\s+same)\s+(?:one|thing|entry|card|event)|(?:the|its|that)\s+(?:time|hour|date|day|start(?:ing)?(?:\s+time)?|end(?:ing)?(?:\s+time)?)|(?:an?|half\s+an|\d{1,3}|one|two|three|four|five|ten|fifteen|twenty|thirty)\s+(?:hours?|hrs?|minutes?|mins?|days?|weeks?))?(?:\s*(?:back|forward|up|please|again|then|a\s+(?:bit|little)))*$", Loose);

    private static readonly Regex MoveOnly = new(@"^(?:那|就)+|[改换挪移调推]|推迟|提前|延后|[往向][前后]|[成到为至在去]|的|时间|日期|地点|开始|晚|早|move|change|make|push|put|bring|back|forward|start|to|on|at|by|the|time|date|day|room|instead|lets|its", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-23: a new hour said with no half of the day is the one nearer to what it was (16:30 to 三点 is 15:00, 19:00 to 八点 is 20:00, 14:00 to 十点 is
    /// 10:00); as near both ways, the half it was in. An entry with no hours goes by the middle of the day (三点 is 15:00, 九点 is 09:00). The card shows the
    /// hour, and nothing changes before it is confirmed. As it is when the half was said, or no hour.
    /// </summary>
    private static PendingRevision WithHour(PendingRevision change, string wasStart)
    {
        if (change.TimeWords is not { Length: > 0 } words || IntentFrame.SaysHalfOfDay(words) || LeadingZero.IsMatch(words)) return change;
        var english = !words.Any(SearchTerms.IsCjk);
        var was = wasStart.Length == 0 ? new TimeSpan(12, 30, 0) : Clock(wasStart);
        var at = new[] { was >= TimeSpan.FromHours(12), was < TimeSpan.FromHours(12) }
            .Select(afternoon => IntentFrame.WithPeriod(words, afternoon, english)).Where(a => a is not null)
            // nobody moves the lecture of 10:00 to 04:00: an hour of the night only for what was within two hours of it (a run from 07:00 to 六点)
            .OrderBy(a => Clock(a!.Value.Start) < TimeSpan.FromHours(7) && (Clock(a.Value.Start) - was).Duration() > TimeSpan.FromHours(2) ? 1 : 0)
            .ThenBy(a => (Clock(a!.Value.Start) - was).Duration()).FirstOrDefault();
        return at is { } hour ? change with { Start = hour.Start, End = hour.End, EndAssumed = hour.EndAssumed } : change;
    }

    /// <summary>
    /// A weekday alone is read from today, but it is meant in the week the thing is in: "move the group meeting to Saturday" of a meeting on Wednesday next week is that week's
    /// Saturday, not tomorrow (12-25; 12-24 it was so only when the sentence named the old day as well). A meeting on Monday "to Sunday" is the Sunday right before it: of the two the nearer
    /// one is meant. Put off, it is the first such day after its own; brought forward, the last one before it. "下周三" and "今天" say it themselves, and a day of that week that is over or
    /// its own stays as it was read.
    /// </summary>
    private static readonly Regex MovedBack = new(@"\bback\s+(?:to|on)\b(?<=\b(?:change|switch|put|move|set|make)[a-z]*\b[^,.;]{0,40}\bback\s+(?:to|on))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private PendingRevision WithDay(PendingRevision change, DateTime was)
    {
        if (change.Date is not { } read || change.DateWords is not { } words || was == DateTime.MinValue || !WeekdayAlone.IsMatch(words.Trim())) return change;
        var (today, its) = (FrameClock().Date, RelativeDates.InWeekOf(was, read.DayOfWeek));
        // "change it back to Monday" puts nothing off
        if (MovesLater.IsMatch(MovedBack.Replace(change.Said, " "))) its = its <= was.Date ? its.AddDays(7) : its;
        else if (MovesEarlier.IsMatch(change.Said)) its = its >= was.Date ? its.AddDays(-7) : its;
        else if (read.Date != today && !RelativeDates.Nearer(was, its, read)) return change;
        if (read.Date == today && its <= today && was.Date != today && !MovesEarlier.IsMatch(change.Said)) return change with { Date = today.AddDays(7) };   // said on a Monday, "to monday" is the next one: today is called today
        // 「改到星期三下午两点」 of something on Wednesday next week: that Wednesday, at another hour (12-27)
        if (its == was.Date && was.Date > today && read.Date != was.Date && (change.Start is not null || change.TimeWords is not null)) return change with { Date = was.Date };
        return its <= today || its == was.Date || its <= read.Date && read.Date != today ? change : change with { Date = its };
    }

    private static readonly Regex HourAlone = new(@"^\W*(?:at\s+)?(?<h>\d{1,2})(?:[:.](?<m>[0-5]\d))?(?:\s*o['’]?clock)?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WeekdayAlone = new(
        @"^(?:(?:周|星期|礼拜)[一二三四五六日天]|(?:on\s+)?(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// "三点", "三点到五点", "at 3", "to 3": an hour with no word for the half of the day, which <see cref="ImageEvents.TimeOf"/> leaves alone. "早一点" is no hour,
    /// "改到一点" is.
    /// </summary>
    private static string? BareHourIn(string said) => BareSpanEn.Match(said) is { Success: true } span ? span.Groups["t"].Value : BareHourSaid.Matches(CountsPoints.Replace(said, m => new string(' ', m.Length))).FirstOrDefault(m => m.Value.Trim() != "一点" || m.Index > 0 && "到成为在至".Contains(said[..m.Index].TrimEnd()[^1..], StringComparison.Ordinal))?.Value.Trim();

    /// <summary>"move the group meeting to 4 to 6", "to 9-11": both hours of the new time; not "to 4 to 6 January", "to 10 to 12 people".</summary>
    private static readonly Regex BareSpanEn = new(@"\b(?:to|from|at|be|it|is)\s+(?:from\s+)?(?<t>(?:1[0-2]|[1-9])\s*(?:to|till|until|-|–)\s*(?:1[0-2]|[1-9]))(?=\s*(?:[.!?,;]|instead\b|please\b|on\s+(?:mon|tues|wednes|thurs|fri|satur|sun)|now\b|today\b|tomorrow\b|$))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string BareHourZh = @"(?:\d{1,2}|(?<!周|星期|礼拜)[零一二两三四五六七八九十]{1,3})\s*" + SpokenTimes.HourMark + @"(?:半|一刻|三刻|\d{1,2}\s*分?|" + SpokenTimes.MinuteWords + ")?";

    // 「主要讲三点」, 「注意两点」, 「三点要求」, "covers weeks 1 to 5": points and weeks, no hour
    private static readonly Regex CountsPoints = new(
        @"(?:讲|注意|强调|总结|归纳|概括|列|写|补充|记住|提)(?:了|出|成|一下|以下|这|如下|下面|好)?\s*[一二两三四五六七八九十\d]{1,3}\s*点(?=\s*(?:$|[，。；！？,.;!?]))|[一二两三四五六七八九十\d]{1,3}\s*点(?=内容|要求|建议|意见|原因|理由|事项|注意|经验|想法|体会|结论|好处|坏处|不同|区别)"
        + @"|\b(?:weeks?|chapters?|units?|topics?|lectures?|pages?|questions?|sections?|parts?|modules?|labs?|tutorials?|problems?|exercises?|slides?|groups?)\s+\d{1,3}\s*(?:to|and|through|-|–)\s*\d{1,3}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex BareHourSaid = new(
        @"(?<![\d:：.])" + ABitZh + BareHourZh + @"(?:\s*(?:到|至|-|–|~|～)\s*" + BareHourZh + @")?(?!儿)|(?<![A-Za-z])(?:at|to)\s+\d{1,2}(?:\s+o'?clock)?(?=\s*(?:[.!?,;]|instead\b|please\b|on\b|now\b|$))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The sentence is a change of the calendar (<see cref="OfCalendar"/>), by its own words or by how far it moves: true. False when that depends on the thing, which
    /// has to be an entry, a card or a task then: "把碰头改一下", "把碰头改到三点" are, "把这段话改一下", "把理由改成三点" are not. Null: no change of the calendar.
    /// </summary>
    private static bool? DateIsRead(string said, int cut) =>
        OfCalendar(said) || ShiftSaid(said) is not null ? true : BareHourIn(said[cut..]) is not null || ChangeOnly.IsMatch(said[cut..]) || ToHalfOrWeek.IsMatch(said[cut..]) ? false : null;

    /// <summary>「把看牙医挪到下午」, 「推到下周」 (12-25): to a half of the day or to another week, and no more; no answer came at all.</summary>
    private static readonly Regex ToHalfOrWeek = new(@"^(?:也|都|再)?(?:改|挪|推|移|换|调|延|放|搬)(?:迟|后|动|一下)?(?:到|成|至|在|去)?\s*(?:早上|上午|中午|下午|傍晚|晚上|(?<!下)下下?个?(?:周|星期|礼拜)|下个?月)(?:去|吧|了|再说|行吗|可以吗)*[。.！!？?\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex ChangeOnly = new(
        @"^(?:改|挪|换|调)(?:一下|一改|改|动)?(?:行吗|可以吗|好吗|吧|呗|了)?[\s。.！!？?]*$|^(?:change|move|reschedule|postpone)\s+[^.?!,;]{2,60}[\s.?!]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex LeadingZero = new(@"(?<!\d)(?:0\d|1[3-9]|2[0-3])[:：]\d{2}", RegexOptions.CultureInvariant);

    /// <summary>
    /// T15 had said of a card already confirmed that it is changed on the Calendar page; the entry it became is changed like any other (Fable 12-23 23:35).
    /// Not found there any more, or not one alone: T15, with the button that opens the day.
    /// </summary>
    private async Task<ChatReply> ConfirmedAsync(Proposal proposal, string said, CancellationToken ct)
    {
        var name = PlannerTools.TitleAndPlace(Field(proposal.Payload, "title"), Field(proposal.Payload, "place") is { Length: > 0 } room ? room : null);
        var today = FrameClock().Date;
        var all = await Schedule.ListRangeAsync(today.AddDays(-7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), today.AddDays(400).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct)
            .ConfigureAwait(false);
        var named = all.Where(b => PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place) == name).ToList();
        // the change confirmed after it gave the entry a room, or took it away
        if (named.Count == 0) named = all.Where(b => PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title == name.Title).ToList();
        // moved or deleted since: "already in your calendar" was said of an entry that was no longer there (real window, 12-24)
        if (named.Count == 0) return FrameReply(FrameMessages.T200(Field(proposal.Payload, "title"), WhenOf(proposal.Payload)));
        if (named.Count > 1) named = named.Where(b => b.Date == Field(proposal.Payload, "date") && (b.Start ?? string.Empty) == Field(proposal.Payload, "start")).ToList();
        if (named is not [var entry] || !DateTime.TryParse(entry.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return Confirmed(proposal);
        var cut = ChangeAsked.Match(said);   // "三点不行，改成四点": the new hour stands behind the word of the change
        var (after, changed) = (IntentFrame.WithMonth(cut.Success ? said[cut.Index..] : said, FrameClock().Date), FrameClock().Date);
        var dates = ImageEvents.DatesIn(after, changed);
        var time = ImageEvents.TimeOf(after);
        return await StageChangeAsync(new ChangeTarget(null, PlannerTools.Shown(entry), day, entry.Start ?? string.Empty, entry.End ?? string.Empty, Block: entry),
            new PendingRevision(said, dates.Count > 0 ? dates[0].Date : null, dates.Count > 0 ? dates[0].Text : null, time?.Start, time?.End, time?.EndAssumed ?? false, time?.Text ?? BareHourIn(after),
                Place: ImageEvents.RoomIn(after)), name.Title, false, said, ct).ConfigureAwait(false);
    }

    /// <summary>B5 with design 31: the overlap line for a changed entry, the entry itself left out.</summary>
    private async Task<string?> ChangeClashAsync(int blockId, DateTime date, string start, string end, CancellationToken ct)
    {
        if (!TimeOnly.TryParseExact(start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from)) return null;
        TimeOnly? to = TimeOnly.TryParseExact(end, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var e) ? e : null;
        var day = DateOnly.FromDateTime(date);
        var text = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var items = CalendarItems.Build(await Tasks.ListAsync(ct).ConfigureAwait(false), await Schedule.ListRangeAsync(text, text, ct).ConfigureAwait(false), day, day);
        var plan = PendingStudyPlan()?.Id;
        var waiting = CalendarWaiting.Items(Gate.Pending().Where(p => p.Id != plan), day, day);
        return ScheduleClash.ReplyLine([ScheduleClash.Find(day, from, to, items, waiting, "entry:" + blockId.ToString(CultureInfo.InvariantCulture))]);
    }

    private static int? IdOf(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty("id", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var id) ? id : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly Regex DoneEarly = new(
        @"(?:请|务必|记得|需要?|应)\s*(?:各位|大家|同学们?)?\s*提前|提前\s*(?:[\d一二两三四五六七八九十半]+\s*个?\s*(?:分钟|小时|天|周|日))?\s*(?:到场|入场|进场|到达|到(?=\s*(?:$|[，,。；;！!）)]|教室|考场|现场|那))|去(?!掉)|出发|出门|来|集合|报到|排队|起床|签到|准备|做完|写完|完成|看完|结束|保存|预约|报名|通知|告知|联系|提交|预习|下载|安装)"
        // "help him move on Sunday", "moving out on Saturday": people move house, no entry moves
        + @"|\bhelp(?:ing)?\s+(?:him|her|them|me|us|(?:my|our|a|the)\s+\w+|[A-Z]\w+)\s+(?:to\s+)?mov(?:e|ing)\b(?!\s+(?:the|it|my|our|this|that)\b)|\bmov(?:e|ing)\s+(?:house|home|out\b|in\b(?!\s+(?:the|my)\s+(?:calendar|schedule))|into\s+(?:my|the|a|our)\s+(?:new\s+)?(?:flat|room|hostel|apartment|house|dorm))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C1: the answer to a button of a C1 answer; null for a press that is not one.</summary>
    private async Task<ChatReply?> ChangeChoiceAsync(string what, CancellationToken ct)
    {
        if (!what.StartsWith("c1:", StringComparison.Ordinal)) return null;
        if (_changeAsk is not { } ask) return FrameReply(FrameMessages.Expired(true));
        _changeAsk = null;
        if (what == "c1:new")
        {
            // a new frame: the thing as its title, the new date of the sentence; a time not said is asked as usual
            // what the change does not say stays as it was: "moved from 2 pm to 4 pm" on the same day, another room at the same hour
            var day = ask.Change.Date is null ? ask.Was : ask.Change;
            var asked = ask.Was.Start is { Length: > 0 } from ? WithHour(ask.Change, from) : ask.Change;
            var hours = asked.Start is not null || asked.TimeWords is not null ? asked : ask.Was;
            var said = string.Join(" ", new[] { day.DateWords, hours.TimeWords, ask.Thing }.Where(w => !string.IsNullOrEmpty(w)));
            var f = NewFrame("typed", said);
            f.Title = ask.Thing;
            (f.Date, f.DateWords, f.Place) = (day.Date, day.DateWords, ask.Change.Place);
            if (hours.Start is not null) (f.Start, f.End, f.EndAssumed, f.TimeWords) = (hours.Start, hours.End, hours.EndAssumed, hours.TimeWords);
            else if (hours.TimeWords is { Length: > 0 } bare) (f.TimeWords, f.Waiting) = (bare, "ampm");   // 22a K2: a new entry at 三点 is asked about, T20
            if (DueAtHour(ask.Change.Said) || DueOnDay(ask.Change.Said)) (f.IsTask, f.Title) = (true, TaskTitle(f.Title, FrameClock().Date));   // "交报告改到周日 23:59"
            return await NextStepAsync(f, said, ct).ConfigureAwait(false);
        }

        if (what.StartsWith("c1:pick:", StringComparison.Ordinal) && int.TryParse(what[8..], out var i) && i >= 0 && i < ask.Targets.Count)
        {
            var t = ask.Targets[i];
            if (ask.OwnFrame) _frame = null;   // the frame made only for these buttons; an open frame of the student's stays
            if (ask.Notice is { } notice) return await StageNoticeAsync(notice.Change, notice.Entries[i], notice.Source, ct).ConfigureAwait(false);
            // a card changes; a calendar entry or a task gets a change card (design 50, B1)
            return await ChangeTargetAsync(t, ask.Change, ask.Thing, ask.Change.Said, ct).ConfigureAwait(false);
        }

        // design 50, B4: the new day has gone (T81): the student wants it anyway, or leaves it as it is
        if (what == "c1:keep")
        {
            if (ask.OwnFrame) _frame = null;
            return FrameReply(FrameMessages.T68());
        }

        if (what == "c1:past" && ask.Targets is [var gone])
        {
            if (ask.OwnFrame) _frame = null;
            return await ChangeTargetAsync(gone, ask.Change, ask.Thing, ask.Change.Said, ct, pastAccepted: true).ConfigureAwait(false);
        }

        // T10: which of the two days
        if (what.StartsWith("c1:opt:", StringComparison.Ordinal) && int.TryParse(what[7..], out var o) && o >= 0 && o < ask.Options.Count && ask.Targets is [var one])
        {
            if (ask.OwnFrame) _frame = null;
            return await ChangeTargetAsync(one, ask.Options[o], ask.Thing, ask.Change.Said, ct).ConfigureAwait(false);
        }

        return FrameReply(FrameMessages.Expired(true));
    }

    /// <summary>C1: the words of the thing the sentence changes ("把明天的讲座改到周五" → 讲座), or "" when none.</summary>
    private static string ThingSaid(string said)
    {
        var plain = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(HowFar.Replace(said, " ")), " ");
        if (BaObject.Match(plain) is { Success: true } ba && ObjectContent(ba.Groups[1].Value) is { Length: >= 2 } zh) return zh;
        if (EnObject.Match(plain) is { Success: true } en && ObjectGlue.Replace(en.Groups[1].Value, " ").Trim() is { Length: >= 2 } words)
            return Regex.Replace(Regex.Replace(words, @"^['’]s\s+|\s+(?:from|on|at|by|until|till)\s*$", string.Empty, RegexOptions.IgnoreCase), @"\s+", " ");   // "move [Tuesday]'s test", "move the group meeting from [30 December]"
        if (ReportOf.Match(plain) is { Success: true } report) return report.Value;   // the lab report is not the lab
        // 「期末考试改到1月10日」, "my final exam is moved to 10 January": the final and not any exam; of two finals only the one with 考试 in its name was seen, and it was moved without a word (12-25)
        if (WhichExam.Match(plain) is { Success: true } exam) return exam.Value;
        // 「补概率论那节课挪到下午两点」 (12-24): which class it is stands in front of 那节课
        if (ThatOne.Match(plain) is { Success: true } that && ObjectContent(that.Groups["n"].Value) is { Length: >= 2 } which) return which;
        return KindWord.Match(plain) is { Success: true } k ? k.Value : string.Empty;
    }

    private static readonly Regex WhichExam = new(@"期[末中](?:考试?|测[试验]|小测)|\b(?:final|mid-?\s?terms?)\s+(?:exam(?:ination)?s?|tests?|papers?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ThatOne = new(@"(?:^|[，,。；;])\s*(?:[^，,。；;]{0,8}(?:说|讲了?|通知)(?:我们?)?)?\s*(?:把|将|我们?的?|咱们?的?)?\s*(?:补|去上|上|听|考|参加)?(?<n>[\u4e00-\u9fffA-Za-z0-9 ]{2,14}?)(?<!今天|明天|后天|上午|下午|晚上|早上|中午)的?(?:那|这)一?[节个场次门堂](?:课|会|考试|活动|讲座|实验|小测|测验|训练|聚餐|比赛)", RegexOptions.CultureInvariant);

    private static readonly Regex ReportOf = new(@"(?:实验|读书|课程|小组|学期|毕业|期[中末])(?:报告|作业|论文)|\blab\s+reports?\b"
        + @"|\b(?:(?!(?:the|my|our|a|an|this|that|your|his|her|their)\b)[\w-]+\s+){1,2}(?:reports?|essays?|papers?|proposals?|drafts?|assignments?)\b(?=\s+(?:is|are|was|were|has|have|will)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"switch my Wednesday meeting to the library", "to room 204": a place as it is typed; <see cref="ImageEvents.RoomIn"/> reads printed ones.</summary>
    private static string? TypedPlace(string change) => PlaceTyped.Matches(change) is [.., var last] ? last.Groups["p"].Value.Trim()
        // 「小组会改到周四，在五号室」: the room was left out without a word (12-27)
        : PlaceAfterComma(change);

    /// <summary>「…改到周四，在五号室」: the piece behind the comma that only says where.</summary>
    private static string? PlaceAfterComma(string words) =>
        PlaceBehind.Match(words) is { Success: true } at && at.Groups["p"].Value is var p && (PlaceInName.IsPlace(p) || PlaceKindZh.IsMatch(p)) && p.IndexOfAny(['点', '周', '日', '号'] ) is var bad9 && (bad9 < 0 || p.EndsWith('室') || p.EndsWith('楼')) && !HourSaid.IsMatch(p) ? p : null;

    private static readonly Regex PlaceKindZh = new(@"(?:室|楼|馆|厅|礼堂|操场|食堂|机房|宿舍|门口|大门|店|医院|中心|球场|广场|车站|地铁站|家里?|线上|网上)$", RegexOptions.CultureInvariant);

    private static readonly Regex PlaceBehind = new(@"[，,、；;\s](?:地点)?(?:在|改在|去|是|换到)(?<p>[^，,。！!？?\s]{2,12}?)(?:开|上|见|集合|碰头)?[。！!吧\s]*$", RegexOptions.CultureInvariant);

    internal const string EnPlaceKind = "(?:library|room|hall|lab|building|block|caf[eé]|cafeteria|canteen|office|campus|lounge|auditorium|gym)";

    private static readonly Regex PlaceTyped = new(
        @"\b(?:to|at|in)\s+(?:(?:the|our|my)\s+)?(?<p>(?:(?!(?:at|on|in|to|by|and|the|next|this|today|tomorrow|after|before|straight|right|then|(?:mon|tues|wednes|thurs|fri|satur|sun)day|\d+)\b)[\w'’-]+\s+){0,2}?" + EnPlaceKind
        + @"(?:\s+(?:[A-Za-z]{0,3}\d[\w.-]{0,5}|(?-i:[A-Z])\b))?)\b(?!\s+(?:class|session|meeting|report|test|quiz|exam|hours?)\b)"
        // "羽毛球换到体育馆二楼"
        + @"|(?<=[换改挪](?:成|到|为|在|去)\s*)(?<p>[\u4e00-\u9fff]{0,8}?(?:馆|楼|室|厅|堂|场|中心|校区|店|门口|宿舍)(?:[一二三四五六七八九十\d]{1,3}\s*(?:楼|层|室|号))?)(?=\s*(?:吧|好了|可以吗|行吗|好吗|$|[，,。！!？?]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"due on Sunday instead of Friday", "改到周日，不是周五": what stands behind these words is the old day or hour.</summary>
    internal static readonly Regex NotThat = new(@"\b(?:instead\s+of|rather\s+than|not)\s+(?=(?:on\s+|at\s+)?(?:\d|(?:this\s+|next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow))|(?:而)?不(?:再)?是(?=\s*(?:原来的?|之前的?)?\s*(?:\d|(?:这|下|本)?个?(?:周|星期|礼拜)|今天|明天|后天|[上下]午|[早晚]上|[一二两三四五六七八九十]))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Move the lecture one hour later", "postpone the lecture two hours": how far is no part of the name.</summary>
    private static readonly Regex HowFar = new(
        @"\s(?:\d{1,2}(?:\.\d)?|an?|one|two|three|four|five|six|seven|half\s+an)\s*(?:days?|weeks?|hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+half)?(?:\s+(?:later|earlier)\b|(?=\s*[.?!]?\s*$))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string ThingSaidForTests(string said) => ThingSaid(said);

    /// <summary>
    /// C1, S6: the change is of the calendar: the sentence gives a date, a clock time or a kind of event ("把这句话改成英文" is not). Design 50:
    /// or a room ("把复习改到 DK1"), or asks about the time with no new one yet ("把复习改一下时间", T53).
    /// </summary>
    private static bool OfCalendar(string said) =>
        ImageEvents.DatesIn(said, DateTime.Today).Count > 0 || ImageEvents.TimeOf(said) is not null || KindWord.IsMatch(said)
        || ImageEvents.RoomIn(said) is not null || WhenWord.IsMatch(said);

    private static readonly Regex WhenWord = new(@"时间|日期|几点|哪天|\b(?:time|date)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>C1, one calendar entry: the model says it is where the student wants it, or needs no change.</summary>
    internal static readonly Regex SaysArranged = new(
        @"已经?(?:安排|放|排|定)在|(?:无需|不需要|不用|没必要)(?:再)?(?:更改|修改|改动|改)|\b(?:is|are) already (?:on|scheduled|set)\b|\bno (?:change|need to change)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool ChangedClaimForTests(string sentence) => ChangedClaim.IsMatch(sentence);

    /// <summary>
    /// 22a S6-2, change words (line F 12-10 18:40): the assistant says it changed or cancelled something ("已经改到周五", "已取消",
    /// "I've moved it"). The school's own arrangement ("老师把考试改到 20 日了") is not the assistant's. 12-17 (coordinator 08:55, S6-2
    /// on a turn that staged a card): "I've also moved", "it has already been cancelled": also, already, just or now may stand
    /// before the verb.
    /// </summary>
    internal static readonly Regex ChangedClaim = new(
        @"(?<!(?:学校|学院|院系|系里|教务|老师|教授|讲师|助教|辅导员|校方|官方|主办方)[^。！!？?\n]{0,8})(?:已经?|帮你|为你|给你)[^。！!？?\n]{0,24}?(?:改到|改成(?!英文|中文|英语|汉语|马来文|马来语|繁体|简体)|改为|改至|挪到|调到|换到|推迟到|提前到|延到|更新了|取消了|删除了|删掉了|去掉了)|已取消"
        + @"|\b(?:I(?:'ve| have)?|it(?:'s| has| is)|this(?:'s| has| is)|they(?:'ve| have| are)|the (?:\w+ )?(?:event|lecture|class|meeting|entry|item|time|date|task|reminder)(?:'s| has| is| has been)?)\s+(?:(?:also|already|just|now|been)\s+){0,3}(?:moved|rescheduled|changed|updated|cancelled|canceled|removed|deleted)\b"
        // 12-24: the program's own sentences for a change that is written (T201, T202, PutBack), which a small model copies from the conversation
        + @"|^\W*已改好\s*[：:，,]|已改回\s*\d|^\W*Done\s*:[^.\n]{0,80}?\bis\s+(?:now\s+(?:on|due|at)|back\s+to)\b|^\W*Sudah diubah\s*:[^.\n]{0,80}?\bkini\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
