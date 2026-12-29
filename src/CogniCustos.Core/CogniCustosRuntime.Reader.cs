using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 64: a short sentence that is only understood by what was said before, and that no rule of the program reads. The model on this computer says which thing it is about and what is wanted of it
/// (TalkReader); the program checks both against what is there, puts the name into the sentence and reads it with the rules it has. Days and hours come from the student's own words or from the thing
/// itself, never from the model.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The last turns of this conversation: what was typed and what was answered.</summary>
    private readonly List<(string Said, string Answer, int Turn, DateTime At)> _talkSoFar = [];

    /// <summary>The words of this turn just as they were typed.</summary>
    private string? _rawSaid;

    /// <summary>The one reading of this turn, for the places that may ask for it.</summary>
    private (int Turn, LeanRead? Read)? _leanRead;

    /// <summary>The turn whose sentence the program has put together: it is not read a second time.</summary>
    private int _leanDone = -1;

    /// <summary>What the program itself took the talk to be about in this turn.</summary>
    private (string Name, int Turn)? _leanFocus;

    /// <summary>What was read and has passed the checks.</summary>
    /// <param name="Name">The thing's name when it is one of the lines; empty otherwise.</param>
    /// <param name="Thing">The same as it stands now; null when several have this name.</param>
    /// <param name="Topic">Words from the turns before, when it is none of the lines.</param>
    /// <param name="Asks">The sentence is a question by its form.</param>
    private sealed record LeanRead(string Kind, string Name, FocusThing? Thing, bool Open, string Topic, bool Asks);

    /// <summary>One line the sentence can be about: an entry, a task, or a card that still waits.</summary>
    private sealed record TalkLine(string Name, string Text, bool Task, bool Card, bool Open, DateTime Day, TimeOnly? Start, TimeOnly? End);

    private const int MostTalkLines = 12;

    private void NoteTalk(string said, string answer)
    {
        if (string.IsNullOrWhiteSpace(answer)) return;
        _talkSoFar.Add((said, answer, _turnNo, FrameClock()));
        if (_talkSoFar.Count > 4) _talkSoFar.RemoveAt(0);
    }

    private void ForgetTalkRead()
    {
        (_cardShown, _marksTold, _meantNames, _neededIn) = (null, null, [], null);
        _talkSoFar.Clear();
        (_piece, _subjectAsked) = (null, null);
        (_leanRead, _leanFocus, _leanDone, _rawSaid) = (null, null, -1, null);
        (_talkOffer, _alarmAt, _talkTurn, _textMade) = (-1, -1, -1, null);   // Remarks.cs
        (_sbUndone, _sbDayTyped) = (null, null);   // SaidBehind.cs
        (_moTold, _moLetter, _moPasted, _lastTold) = (null, -9, -9, null);   // MoreOfIt.cs: "beri contoh" in a new talk was answered with an example of what the talk before was about
    }

    // ---- which sentences are read together with the talk (1.5)

    private static readonly Regex
        LeanPointEn = new(@"\b(?:it|its|it['’]s|that|that['’]s|this|they|them|he|she|him|her|his|their|there|the\s+(?:one|other))\b", Loose),
        LeanPointZh = new(@"它|[这那](?!么)|[他她]|刚才|刚刚", RegexOptions.CultureInvariant),
        LeanHeadEn = new(@"^\W*(?:and|also|then|so|but|or|oh|ok|okay|hm+|wait|actually|no|nah|nvm|well|good|yes|yeah|btw|plus|sorry|right)\b", Loose),
        LeanHeadZh = new(@"^\W*(?:那就|那么|那|还有|再|也|要不|哦|噢|哎|诶|欸|嗯|对了|不过|算了|不用|好|行|等等|然后|另外|顺便|不对)", RegexOptions.CultureInvariant),
        LeanLikeEn = new(@"\b(?:too|same|again|instead|else|another|back|more|later|earlier|next\s+day|day\s+after|as\s+well)\b", Loose),
        LeanLikeZh = new(@"[也再另]|一样|同样|改回|还是|推迟|提前|第二天|前一天|照旧|原来", RegexOptions.CultureInvariant),
        LeanAsks = new(@"(?:吧|对吧|是吧|对不对)\W*$|\b(?:right|rite|ryt|yeah|yea|yes|no|innit|correct|huh)\W*$", Loose),
        LeanMay = new(@"[能会]|可以|应该|来得及|有空|没事|空了|\b(?:can|will|should|free|still)\b", Loose);

    /// <summary>The sentence is short, says no name of the calendar itself, and points at something or has nothing of its own to be called by.</summary>
    private async Task<bool> LeansAsync(string message, bool afterText, CancellationToken ct)
    {
        if (message.Length > 80 || message.Contains('\n') || SplitAttached(message) is not null || WorkNow.BringsText(message) || !afterText && WorkNow.WantsText(message)) return false;
        var names = await NamesThereAsync(ct).ConfigureAwait(false);
        if (SaidWhole(message, names).Count > 0 || OtherTongue.Names(message, names) || names.Any(n => NamedIn(message, n, strict: false) > 0)) return false;
        if (afterText) return true;
        var english = !message.Any(SearchTerms.IsCjk);
        if (english ? LeanPointEn.IsMatch(message) || LeanHeadEn.IsMatch(message) || LeanLikeEn.IsMatch(message) : LeanPointZh.IsMatch(message) || LeanHeadZh.IsMatch(message) || LeanLikeZh.IsMatch(message)) return true;
        var left = OwnTitle(message, english);
        return english ? left.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 2 : left.Count(SearchTerms.IsCjk) < 2;
    }

    private static readonly Regex
        LeanGlueEn = new(@"^\W*(?:(?:and|also|then|so|but|or|oh|ok|okay|hm+|wait|actually|no|nah|well|good|yes|yeah|btw|plus|sorry|right|maybe|let['’]?s|please|pls|add|put|do|book|have|with)\b\W*)+|\b(?:too|as\s+well|again|instead|also|then|please|pls|same(?:\s+(?:time|day|hours?|place))?(?:\s+as\s+(?:before|that|it|last\s+time))?|at\s+the\s+same\s+time|(?:the\s+)?(?:next\s+day|day\s+(?:after|before))(?:\s+(?:that|it))?|(?:that|the\s+same)\s+day|another\s+one|one\s+more|it|that|this|one)\b|\b(?:on|at|from|to|for|in|by)\s*$", Loose),
        LeanGlueZh = new(@"^\W*(?:(?:那就|那么|那|还有|再|也|要不|哦|噢|哎|诶|欸|嗯|对了|不过|好的?|行|等等|然后|另外|顺便|就|加上?|安排|约|放|给我|帮我|麻烦)\W*)+|(?:也|同样)?(?:一样|照旧|同一时间|同样(?:的)?时间|老时间)|第二天|前一天|(?:那|同)一?天|[也再]来?一?[次场节个]?|[吧啊呢哦了吗啦]+\W*$|^的|的$", RegexOptions.CultureInvariant);

    /// <summary>What the sentence itself would be called: without what leads in, what only compares, the day and the hour.</summary>
    private string OwnTitle(string message, bool english)
    {
        var today = FrameClock().Date;
        var plain = IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(message, today));
        plain = HourSaid.Replace(plain, " ");
        if (english && AnswerLanguage.IsMalaySaid(message)) plain = LocalMalay.WithoutHour(plain);
        for (var i = 0; i < 2; i++) plain = (english ? LeanGlueEn : LeanGlueZh).Replace(plain, " ").Trim(' ', ',', '，', '。', '.', '!', '！', '?', '？', '-', '、');
        return Regex.Replace(plain, @"\s+", english ? " " : string.Empty).Trim();
    }

    // ---- the reading (2) and its checks (3.1)

    private void NoteLean(string what) => Log?.Invoke("lean: " + what);

    /// <summary>Which thing the sentence is about and what is wanted, or null: not asked, not answered, or not believed.</summary>
    /// <param name="wrote">The text the assistant wrote in the turn before, when this sentence may be about it.</param>
    private async Task<LeanRead?> LeanReadAsync(string message, string? wrote, CancellationToken ct)
    {
        if (_leanRead is var (at, had) && at == _turnNo) return had;
        if (!CanPickGuide || _leanDone == _turnNo || wrote is null && CanUnderstand) return null;
        var before = _talkSoFar.Where(t => _turnNo - t.Turn <= 4 && FrameClock() - t.At <= TimeSpan.FromMinutes(10)).TakeLast(2).Select(t => (t.Said, t.Answer)).ToList();
        if (before.Count == 0 && CurrentFrame is null || !await LeansAsync(message, wrote is not null, ct).ConfigureAwait(false)) return null;
        _leanRead = (_turnNo, null);
        var said = _rawSaid is { Length: > 0 } raw && _typedMalay is null ? raw : message;
        var chinese = said.Any(SearchTerms.IsCjk) || before.Count > 0 && before[^1].Said.Any(SearchTerms.IsCjk);
        var lines = await TalkLinesAsync(chinese, before, ct).ConfigureAwait(false);
        var answer = await SmallAsync("lean", TalkReader.System(chinese), TalkReader.User(chinese, FrameClock().Date, lines.Select(l => l.Text).ToList(), before, said), TalkReader.Output(wrote is not null), ct, TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        if (TalkReader.Parse(answer) is not { } read) return null;
        var kept = await CheckedReadAsync(read, message, lines, before, ct).ConfigureAwait(false);
        _leanRead = (_turnNo, kept);
        return kept;
    }

    private async Task<LeanRead?> CheckedReadAsync(TalkReading read, string message, List<TalkLine> lines, List<(string Said, string Answer)> before, CancellationToken ct)
    {
        var asks = AsksByForm(message) || LeanAsks.IsMatch(message) && LeanMay.IsMatch(message);
        if (read.Kind is "closing" or "smalltalk") { NoteLean("not used: " + read.Kind); return null; }
        var about = LineMark.Replace(read.About, string.Empty).Trim(' ', '「', '」', '"', '“', '”');
        var told = string.Join("\n", before.Select(b => b.Said + "\n" + b.Answer));
        // V1: a name of one of the lines, or words from the turns before
        var same = lines.Where(l => string.Equals(l.Name, about, StringComparison.OrdinalIgnoreCase)).ToList();
        if (same.Count == 0 && about.Length > 1)
            same = lines.Where(l => l.Name.Contains(about, StringComparison.OrdinalIgnoreCase) || about.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (same.Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) same = [];
        if (same.Count > 0)
        {
            var name = same[0].Name;
            // V2: it was spoken of, or it waits
            if (!same.Any(l => l.Card || l.Open) && !told.Contains(name, StringComparison.OrdinalIgnoreCase) && !(BareName(name) is { Length: > 1 } bare && told.Contains(bare, StringComparison.OrdinalIgnoreCase)) && !OtherTongue.Names(told, [name]))
            {
                NoteLean($"not used: {name} was not spoken of");
                return null;
            }

            // two of one name: the one whose day stands in what was told
            var one = same.Count == 1 ? same[0] : same.Where(l => told.Contains(l.Text[(l.Text.IndexOf('|') + 1)..].Trim().Split(' ')[0], StringComparison.OrdinalIgnoreCase)).ToList() is [var by] ? by : null;
            // V5: the program knows better what is being talked about
            if (_leanFocus is var (its, turn) && turn == _turnNo && !string.Equals(its, name, StringComparison.OrdinalIgnoreCase)) { NoteLean($"not used: the talk is about {its}"); return null; }
            var thing = one is null || one.Open ? null : await StandsNowAsync(name, one.Day == DateTime.MaxValue ? null : one.Day, _turnNo, ct).ConfigureAwait(false);
            NoteLean($"{(asks ? "asks, " : string.Empty)}{read.Kind}: {name}{(one is null ? ", several" : one.Open ? ", asked about" : one.Card ? ", waiting" : one.Task ? ", task" : string.Empty)}");
            return new LeanRead(read.Kind, name, thing, one is { Open: true }, string.Empty, asks);
        }

        var topic = about.Length > 1 && !SaysWhen(about) && told.Contains(about, StringComparison.OrdinalIgnoreCase) ? about : string.Empty;
        NoteLean($"{(asks ? "asks, " : string.Empty)}{read.Kind}: {(topic.Length > 0 ? "of \"" + topic + "\"" : "no thing named")}{(about.Length > 0 && topic.Length == 0 ? $" (\"{about}\" is in no line and not in the turns before)" : string.Empty)}");
        return new LeanRead(read.Kind, string.Empty, null, false, topic, asks);
    }

    private static readonly Regex LineMark = new(@"^\s*(?:-\s*)?(?:(?:任务|卡片|日程)\s*[:：]|(?:task|card|entry)\s*:)\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The things the sentence can be about: the entries of the next two weeks, the tasks, the cards that wait, and whatever the last two turns named (2.4).</summary>
    private async Task<List<TalkLine>> TalkLinesAsync(bool chinese, IReadOnlyList<(string Said, string Answer)> before, CancellationToken ct)
    {
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        static TimeOnly? At(string? clock) => TimeOnly.TryParse(clock, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
        static string Hours(TimeOnly? a, TimeOnly? b) => a is { } from ? " " + from.ToString("HH:mm", CultureInfo.InvariantCulture) + (b is { } to ? "-" + to.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty) : string.Empty;
        string Day(DateTime d) => chinese ? $"{d.Month}月{d.Day}日 {RelativeDates.WeekdayName(d)}" : d.ToString("ddd d MMM", CultureInfo.InvariantCulture);
        static string Name(string title) => PlannerTools.SplitPlace(title).Title.Trim();
        var today = FrameClock().Date;
        var told = string.Join("\n", before.Select(b => b.Said + "\n" + b.Answer));
        bool Spoken(string name) => told.Contains(name, StringComparison.OrdinalIgnoreCase);

        var entries = (await Schedule.ListRangeAsync(Iso(today), Iso(today.AddDays(366)), ct).ConfigureAwait(false))
            .Select(b => (Name: Name(PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title), Read: DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day), Day: day.Date, Start: At(b.Start), End: At(b.End)))
            .Where(e => e.Read && e.Name.Length > 0).OrderBy(e => e.Day).ThenBy(e => e.Start).ToList();
        var near = entries.Where(e => e.Day < today.AddDays(14)).Take(6).ToList();
        near.AddRange(entries.Where(e => Spoken(e.Name) && !near.Contains(e)).Take(4));
        var lines = near.OrderBy(e => e.Day).ThenBy(e => e.Start).Select(e => new TalkLine(e.Name, $"{e.Name} | {Day(e.Day)}{Hours(e.Start, e.End)}", false, false, false, e.Day, e.Start, e.End)).ToList();

        var tasks = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && !string.IsNullOrWhiteSpace(t.Title))
            .Select(t => (t.Title, Dated: TaskDue.TryParse(t.Due, out var due, out var at), Due: due, At: at)).OrderBy(t => t.Dated ? 0 : 1).ThenBy(t => t.Due).ToList();
        var first = tasks.Take(4).ToList();
        first.AddRange(tasks.Where(t => Spoken(t.Title) && !first.Contains(t)).Take(3));
        lines.AddRange(first.Select(t => t.Dated
            ? new TalkLine(t.Title.Trim(), (chinese ? "任务：" : "task: ") + $"{t.Title.Trim()} | {(chinese ? "截止 " : "due ")}{Day(t.Due.ToDateTime(TimeOnly.MinValue))}{Hours(t.At, null)}", true, false, false, t.Due.ToDateTime(TimeOnly.MinValue), t.At, null)
            : new TalkLine(t.Title.Trim(), (chinese ? "任务：" : "task: ") + t.Title.Trim(), true, false, false, DateTime.MaxValue, null, null)));

        var cards = CalendarWaiting.Items(Gate.Pending(), DateOnly.FromDateTime(today), DateOnly.FromDateTime(today.AddDays(366))).TakeLast(4)
            .Select(w => new TalkLine(Name(w.Title), (chinese ? "卡片：" : "card: ") + $"{Name(w.Title)} | {Day(w.Day.ToDateTime(TimeOnly.MinValue))}{Hours(w.Start, w.End)}", w.Kind == "task", true, false, w.Day.ToDateTime(TimeOnly.MinValue), w.Start, w.End)).ToList();
        if (CurrentFrame is { Waiting: not "none", Title.Length: > 1 } open && !cards.Any(c => c.Name.Equals(open.Title, StringComparison.OrdinalIgnoreCase)))
            cards.Add(new TalkLine(open.Title, (chinese ? "卡片：" : "card: ") + open.Title + (open.Date is { } on ? " | " + Day(on) + Hours(At(open.Start), At(open.End)) : string.Empty), open.IsTask, false, true, open.Date ?? DateTime.MaxValue, At(open.Start), At(open.End)));
        // what was spoken of and what waits stay when there are too many
        while (lines.Count + cards.Count > MostTalkLines && lines.FindLastIndex(l => !Spoken(l.Name)) is >= 0 and var drop) lines.RemoveAt(drop);
        lines.AddRange(cards);
        return lines.Take(MostTalkLines + 4).ToList();
    }

    // ---- a question: the thing itself goes on to the rules that answer it (3.2, D6)

    /// <summary>The program knows of nothing that the talk is about: the thing the model points at, when it stands there.</summary>
    private async Task<(FocusThing Thing, bool Asks)?> LeanThingAsync(string message, CancellationToken ct) =>
        await LeanReadAsync(message, null, ct).ConfigureAwait(false) is { Thing: { } thing } read && (read.Asks || read.Kind is "change" or "add") ? (thing, read.Asks) : null;

    private static readonly Regex
        LeanLastEn = new(@"\b(?:it|that(?!\s+(?:week|day|morning|afternoon|evening|night|time))|this(?!\s+(?:week|month|morning|afternoon|evening))|them|they|he|him|she|her)\b(?!['’])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.RightToLeft),
        LeanItsEn = new(@"\b(?:its|his|their)\b", Loose),
        LeanFirstZh = new(@"(?:[这那]个(?:会|课|考试|作业|报告|任务)?|[这那](?=[是在要有会能还几什])|它|[这那]件事|[这那]一?条|他们?|她们?)(?!周|天)", RegexOptions.CultureInvariant),
        LeanOpenZh = new(@"^(?:(?:那么?|所以|好的?|嗯|哦|噢|对了|不过|行|然后)[，,\s]*)*", RegexOptions.CultureInvariant);

    /// <summary>The name in the place of the word that points at it, else in front (Chinese) or behind "of" (English).</summary>
    private static string WithNamed(string message, string name, bool english)
    {
        if (english)
        {
            var called = LeanThe(name);
            if (LeanLastEn.Match(message) is { Success: true } m) return message.Remove(m.Index, m.Length).Insert(m.Index, called);
            if (LeanItsEn.Match(message) is { Success: true } its) return message.Remove(its.Index, its.Length).Insert(its.Index, called + "'s");
            return message.TrimEnd(' ', '?', '.', '!') + $" ({name})" + (message.TrimEnd().EndsWith('?') ? "?" : string.Empty);
        }

        if (LeanFirstZh.Match(message) is { Success: true } z) return message.Remove(z.Index, z.Length).Insert(z.Index, name);
        var at = LeanOpenZh.Match(message).Length;
        return message[..at] + name + message[at..];
    }

    // ---- what is to be done (3.2, F2)

    private static readonly Regex LeanDone = new(@"\b(?:done|finished|bought|returned|handed|submitted|sent|paid|completed|got)\b|好了|完了|买了|买好|还了|交了|做完|写完|搞定|弄好|买到", Loose);

    /// <summary>The sentence no rule could read, read together with the talk: carried out by the program, or null and it goes on as before.</summary>
    private async Task<(ChatReply? Handled, RouteDecision? Decision)?> LeanTurnAsync(string message, OpenFrame? open, CancellationToken ct)
    {
        // a model that writes down what is meant has said already what the sentence leans on, and what it said did not fit: "ok 4pm", after "am i free on monday", moved the dentist told there (12-26)
        if (CanUnderstand || _leanDone == _turnNo || await LeanReadAsync(message, null, ct).ConfigureAwait(false) is not { } read) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        if (read.Asks) return null;
        var (it, today) = (read.Thing, FrameClock().Date);
        var waiting = CurrentFrame is { } f ? PendingStaged(f).Count : 0;
        var onlyOpen = read.Name.Length == 0 || read.Open || it?.Card is { } card && CurrentFrame is { } of && of.StagedIds.Contains(card);
        string? again = null;
        switch (read.Kind)
        {
            case "undo":
                // D1a: the change of the last three turns
                if (_lastAtOnce is { } last && _turnNo - last.Turn <= 3 && (read.Name.Length == 0 || LeanSame(read.Name, last.Title)) && TakesBackLast(english ? "undo" : "撤销") is { } back) return (Program(message, back, "frame-cancel"), null);
                // D1b: what waits, or what is being asked about
                if (onlyOpen && CurrentFrame is { } dropped && (dropped.Waiting != "none" || waiting > 0)) return (Program(message, await DropOpenAsync(dropped, message, ct).ConfigureAwait(false), "frame-cancel"), null);
                if (it?.Card is not null) again = english ? $"cancel the {it.Name}" : $"取消{it.Name}";
                // D1c: nothing was changed
                else if (it is not null) return (Program(message, FrameReply(FrameMessages.T304(it.Line.TrimStart('-', ' '))), "frame-cancel"), null);
                break;
            case "drop":
                var little = (english ? message.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 6 : message.Count(SearchTerms.IsCjk) <= 12) && !SaysWhen(message);
                if (it is { Task: true, Card: null } && LeanDone.IsMatch(message)) again = english ? $"{it.Name} is done" : $"{it.Name}做完了";   // D2b
                else if ((read.Name.Length > 0 || little) && onlyOpen && CurrentFrame is { } off && (off.Waiting != "none" || waiting > 0)) return (Program(message, await DropOpenAsync(off, message, ct).ConfigureAwait(false), "frame-cancel"), null);   // D2a
                else if (read.Name.Length > 0) again = english ? $"cancel the {read.Name}" : $"取消{read.Name}";   // D2c
                break;
            case "change" when read.Name.Length > 0 && !read.Open:
                again = it is null ? null : TaskOfIt(message, it, english) ?? (it.Card is null ? SpanOfIt(message, it, english) : null);
                if (again is null && it is not null && OrderOfIt(message, it, english) is { } order)
                {
                    if (order.Reply is not null) return (Program(message, order.Reply, "frame-c1"), null);
                    again = order.Message;
                }

                again ??= LeanChange(message, read.Name, it, english, today);
                break;
            case "add":
                again = LeanAdd(message, read, english, today);
                break;
        }

        if (again is null || again.Trim() == message.Trim()) { NoteLean("nothing to do with it"); return null; }
        _leanDone = _turnNo;
        NoteLean("read as: " + again);
        if (read.Kind == "add" && CurrentFrame is { Waiting: not "none" } asked && !read.Open) _frame = null;
        var typed = _typed;
        var (reply, decision) = await FrameTurnAsync(again, ct).ConfigureAwait(false);
        _typed = typed;
        return reply is not null ? (reply, null) : decision is { Route: RequestRoute.Planner } ? (null, decision) : null;
    }

    private static bool LeanSame(string a, string b) => string.Equals(PlannerTools.SplitPlace(a).Title.Trim(), PlannerTools.SplitPlace(b).Title.Trim(), StringComparison.OrdinalIgnoreCase);

    private static readonly Regex
        LeanMoreEn = new(@"\b(?<n>\d{1,2}|an?|one|two|three|four|five|six|seven|ten)\s+(?:more|extra|additional)\s+(?<u>days?|weeks?)\b|\b(?:another|extra)\s+(?<u>day|week)\b|\bextended?\s+(?:it\s+)?(?:by\s+)?(?<n>\d{1,2}|an?|one|two|three|four|five|six|seven|ten)\s+(?<u>days?|weeks?)\b", Loose),
        LeanMoreZh = new(@"(?:多(?:给|了|出)?(?:我们?)?了?|宽限(?:了)?|延长(?:了)?|晚|延后?(?:了)?|推迟(?:了)?)\s*(?<n>\d{1,2}|[一两二三四五六七八九十])\s*(?<u>天|周|个?星期|个?礼拜)", RegexOptions.CultureInvariant),
        LeanChanges = new(@"\b(?:change|move|push|shift|fix|update|reschedule|postpone|extend)\b|改|挪|换|推|调", Loose);

    /// <summary>D3: the plain order with the name in it; the day, the hour or the shift are the student's own words.</summary>
    private string? LeanChange(string message, string name, FocusThing? it, bool english, DateTime today)
    {
        var plain = IntentFrame.WithMonth(RelativeDates.SpelledOut(message, today), today);
        var days = ImageEvents.DatesIn(plain, today).Select(d => it is null ? d.Date.Date : WithDay(new PendingRevision(message, d.Date.Date, d.Text, null, null, false, null), it.Day).Date!.Value.Date).Distinct().ToList();
        // "so 10 am not 09:00 right": the hour it is not (12-28; it became ten in the morning to nine at night)
        var hours = HourSaid.Matches((english ? " at " : string.Empty) + LeanNotAt.Replace(plain, " ")).Select(h => Regex.Replace(h.Value.Trim(), @"^at\s+", string.Empty, Loose)).Where(h => h.Length > 0).Distinct().ToList();
        if (days.Count > 1 || days is [var gone] && gone < today) return null;
        if (days.Count == 0 && it is not null && MoreDays(plain, it, english) is { } longer) return longer;
        if (days.Count == 0 && ShiftSaid(message) is not null) return english ? $"move the {name} {ShiftOnly(message)}" : $"把{name}{ShiftOnly(message)}";
        if (hours.Count > 1) hours = [string.Join(english ? " to " : "到", hours.Take(2))];
        if (it is { Task: true } && days.Count == 0) hours = [];   // a task has a last day; an hour alone is none of its own
        if (days.Count == 0 && hours.Count == 0) return LeanChanges.IsMatch(message) ? english ? $"move the {name}" : $"{name}要改时间" : null;
        var hour = hours.Count == 0 ? string.Empty : hours[0];
        // 「要不改下午吧，四点」: the half of the day stands apart from the hour
        if (hour.Length > 0 && !IntentFrame.SaysHalfOfDay(hour) && HalfWords.Match(plain) is { Success: true, Value: var half }) hour = english ? $"{hour} {(half.StartsWith("in ", StringComparison.OrdinalIgnoreCase) ? half : "in the " + half)}" : half + hour;
        var day = days.Count == 1 ? DayText(days[0], english) : string.Empty;
        return english ? $"move the {name} to {day}{(day.Length > 0 && hour.Length > 0 ? " at " : string.Empty)}{hour}" : $"把{name}改到{day}{hour}";
    }

    /// <summary>"we got 2 more days, change it", 「老师多给了两天」: the task's last day, that many days later.</summary>
    private static string? MoreDays(string message, FocusThing it, bool english)
    {
        if (it is not { Task: true, Card: null } || it.Day == DateTime.MaxValue || (english ? LeanMoreEn : LeanMoreZh).Match(message) is not { Success: true } more) return null;
        var n = int.TryParse(more.Groups["n"].Value, out var said) ? said : more.Groups["n"].Value.ToLowerInvariant() is "a" or "an" or "" ? 1 : SpokenTimes.NumberIn(more.Groups["n"].Value) ?? 0;
        if (n is < 1 or > 60) return null;
        var due = it.Day.AddDays(Regex.IsMatch(more.Groups["u"].Value, "week|周|星期|礼拜", Loose) ? 7 * n : n);
        return english ? $"move the {it.Name} to {DayText(due, true)}" : $"把{it.Name}改到{DayText(due, false)}";
    }

    private static readonly Regex
        LeanNotAt = new(@"\b(?:not|instead\s+of|rather\s+than)\s+(?:at\s+|from\s+)?\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b\.?)?|(?:不是|而不是|不在)(?:早上|上午|中午|下午|晚上)?[\d一二两三四五六七八九十]{1,3}(?:[:：]\d{2}|点(?:半|一刻|三刻|[\d一二三四五]{1,3}分?)?)", Loose),
        LeanNextDay = new(@"\b(?:the\s+)?(?:next\s+day|day\s+after)\b(?!\s+tomorrow)|第二天|后一天", Loose),
        LeanSameDay = new(@"\b(?:that|the\s+same)\s+day\b|那(?:一)?天|同一?天|当天", Loose),
        LeanSameHour = new(@"\bsame\s+(?:time|hours?)\b|(?:同|一)(?:一|样)(?:的)?(?:时间|钟点)|老时间|一样", Loose);

    /// <summary>D4: one more, told in full: its own name or that of the thing, its day and hour or those of the thing.</summary>
    private string? LeanAdd(string message, LeanRead read, bool english, DateTime today)
    {
        var plain = IntentFrame.WithMonth(RelativeDates.SpelledOut(message, today), today);
        var days = ImageEvents.DatesIn(plain, today).Select(d => d.Date.Date).Distinct().ToList();
        // "so 10 am not 09:00 right": the hour it is not (12-28; it became ten in the morning to nine at night)
        var hours = HourSaid.Matches((english ? " at " : string.Empty) + LeanNotAt.Replace(plain, " ")).Select(h => Regex.Replace(h.Value.Trim(), @"^at\s+", string.Empty, Loose)).Where(h => h.Length > 0).Distinct().ToList();
        if (days.Count > 1 || hours.Count > 2) return null;
        var length = Regex.Match(plain, @"(?<!\d)(?:\d{1,2}(?:\.5)?|an?|one|two|three|half\s+an?|[一两二三四半]|\d{1,3})\s*(?:个)?(?:半)?(?:hours?|hrs?|minutes?|mins?|小时|钟头|分钟)(?![\u4e00-\u9fff]*[前后])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var own = OwnTitle(length.Success ? message.Replace(length.Value, " ", StringComparison.OrdinalIgnoreCase) : message, english);
        var title = own.Length > 1 ? own : read.Name.Length > 0 ? read.Name : read.Topic;
        if (title.Length < 2) return null;
        var it = read.Thing;
        var day = days.Count == 1 ? days[0] : it is null || it.Day == DateTime.MaxValue ? (DateTime?)null : LeanNextDay.IsMatch(message) ? it.Day.AddDays(1) : LeanSameDay.IsMatch(message) ? it.Day : null;
        if (day is null && hours.Count == 0) return null;
        // "and wednesday too", "same time": the hours of the thing itself
        var same = hours.Count == 0 && it?.Start is not null && (LeanSameHour.IsMatch(message) || own.Length <= 1);
        var hour = same ? Plainly(it!.Start!.Value, english) + (it.End is { } until && until > it.Start.Value ? (english ? " to " : "到") + Plainly(until, english) : string.Empty) : string.Join(english ? " to " : "到", hours);
        if (day is null) day = it is { Task: false } && it.Day != DateTime.MaxValue && it.Day >= today ? it.Day : null;
        if (day is null) return null;
        var on = DayText(day.Value, english);
        if (read is { Thing: { Task: true, Card: null }, Kind: "add" } && own.Length <= 1) return null;   // the same task twice is not wanted
        return english ? $"add {title} on {on}{(hour.Length > 0 ? " at " + hour : string.Empty)}{(length.Success ? " for " + length.Value : string.Empty)}"
            : $"{on}{hour}{title}{(length.Success ? "，" + length.Value : string.Empty)}";
    }

    // ---- closing words (1.4)

    private static readonly Regex
        ClosesEn = new(@"^\W*(?:(?:never\s*mind|nvm|forget\s+it|whatever|ok|okay|k|kk|alright|right|fine|good|great|nice|cool|perfect|sure|yes|yep|yeah|yup|got\s+it|gotcha|i\s+see|understood|noted|done|thanks|thank\s+you|thx|ty|cheers|(?:ha)+h?|(?:he)+h?|lol|oh|ah|hm+|wow|well|then|so|that['’]?s\s+all|a\s+lot|so\s+much|very\s+much)\b\W*)+$", Loose),
        ClosesZh = new(@"^\W*(?:(?:算了|不想了|不聊了|不说了|不问了|不管了|好的?|好吧|好嘞|好滴|行吧|行了|行|可以了|可以|嗯+|哦+|噢|知道了|明白了|懂了|了解了?|收到|谢谢你?|谢了|多谢|谢啦|哈+|嘿+|对的?|是的|没事了|没了|那?就这样|先这样|那好|ok|吧|啦|了)\W*)+$", Loose),
        ClosesThanks = new(@"谢|\b(?:thanks?|thx|ty|cheers)\b", Loose),
        ClosesAgrees = new(@"\b(?:yes|yep|yeah|yup|sure|ok|okay|right|fine|alright)\b|好|行|可以|对|是的|嗯", Loose);

    /// <summary>"good thanks", "haha ok", 「行」, 「可以了」 with nothing open: a word back, and the last answer is not told once more (3B, 12-26).</summary>
    private ChatReply? ClosesOnly(string message, string? wrote)
    {
        var english = !message.Any(SearchTerms.IsCjk);
        if (message.Length > 40 || _leanDone == _turnNo || !(english ? ClosesEn : ClosesZh).IsMatch(message) || (english ? message.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 4 : message.Count(SearchTerms.IsCjk) > 8)) return null;
        if (_talkSoFar.Count == 0 || CurrentFrame is { } open && (open.Waiting != "none" || PendingStaged(open).Count > 0) || _changeAsk is not null) return null;
        var thanks = ClosesThanks.IsMatch(message);
        // the last answer asked something, and this may be the answer to it
        if (!thanks && ClosesAgrees.IsMatch(message) && Regex.IsMatch(_talkSoFar[^1].Answer.TrimEnd(), @"[?？]$|[吗呢][。.]?$")) return null;
        return FrameReply(thanks ? FrameMessages.T303Thanks() : wrote is not null ? FrameMessages.T303Text() : FrameMessages.T303());
    }
}

public static partial class FrameMessages
{
    /// <summary>Design 64, 1.4: closing words with nothing open.</summary>
    public static string T303() => PromptLanguage.A("好的。", "OK.", "Baik.");

    public static string T303Thanks() => PromptLanguage.A("不客气。", "You're welcome.", "Sama-sama.");

    public static string T303Text() => PromptLanguage.A("好的。要用就自己复制去发，我发不了。", "OK. Copy it and send it yourself; I cannot send it.", "Baik. Salin dan hantar sendiri; saya tidak boleh menghantarnya.");

    /// <summary>Design 64, D1c: something is to be taken back, and nothing was changed.</summary>
    public static string T304(string line) => PromptLanguage.A($"没有改动过。{line} 还在。", $"Nothing was changed. {line} is still there.", $"Tiada apa-apa yang diubah. {line} masih ada.");
}
