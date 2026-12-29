using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 22a C1, real built-in model, 12-24: people say a change in more ways than any list has. 「羽毛球教练有事，这次少打半小时」 was talked about, 「老师说演讲稿下周二再交也行」 made a second task,
/// "Miro can't do 2, let's say 4 for our meeting" was asked what to call it. What they have in common: a thing that is there is named, with another day, hour or length than it has.
/// Then the student is asked whether that is the one, and one press makes the change; nothing is changed on a guess.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>Asks whether a thing was moved already, or when it is: a question to answer and no change.</summary>
    private static readonly Regex AsksIfMoved = new(@"是不是|是否|有没有|(?:了|过|成|到)\s*(?:吗|么|没有?)\s*[?？。]*\s*$|^\s*(?:did|has|have|had|was|were|is|are|does|do)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AsksToKnow = new(
        @"几点|哪天|哪一天|什么|多少|多久|怎么|为什么|为何|是不是|会不会|要不要|[?？]\s*$(?<=(?:吗|么|呢|没有?)\s*[?？]\s*)|(?:吗|呢)\s*$|^\s*(?:when|what|which|how|why|where|who|will|should|shall|would|did|has|have|was|were|is|are|does|do)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A word that goes with a change, in a sentence that says none the program knows.</summary>
    private static readonly Regex ChangeTone = new(
        @"[改换挪调推延拖移]|提前|提早|再(?:交|去|来|打|说|开|上|还)|也行|也可以|只能|还是[^，,。！!？?]{1,10}(?:好|吧|合适|方便)|来不了|没空|有事|\b(?:instead|rather|can['’]?t|cannot|can\s+(?:only|wait)|let['’]?s|how\s+about|make\s+it|new\s+time|now|better|suits?|can\s+(?:go|be)|mov\w+|chang\w+|push\w*|shift\w*|bump\w*|resched\w+|postpon\w+|delay\w*|switch\w*|swap\w*)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NotAChange = new(@"希望|申请|\bI\s+(?:need|hope|wish)\b|如果|要是|假如|万一|[没别不]\s*(?:有\s*|用\s*|要\s*)?(?:改|换|挪|推迟|延)|昨[天晚]|前[天晚]|上周|上个?星期|\b(?:if|unless|whether|might|maybe|perhaps|yesterday|last\s+(?:week|month)|did\s?n['’]?t|don['’]?t\s+(?:move|change))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 「羽毛球训练改到周六了吗」: the real 1.5B said "改到周六了" of a thing that still stands on Friday (12-24). The program tells where it stands. Null when no thing there has the
    /// name, or several of different names do.
    /// </summary>
    private async Task<ChatReply?> MovedAlreadyAsync(string message, CancellationToken ct)
    {
        var whether = MoveAsked.Whether(message) || MoveAsked.Whether(Typed(message));
        if (message.Length > 60 || !whether && !AsksIfMoved.IsMatch(message) || !MovedSaid.IsMatch(message) || RequestClassifier.AsksHowTo(message)) return null;
        var words = IntentFrame.WithoutDatesAndTimes(IntentFrame.WithMonth(message, FrameClock().Date));
        var (best, found) = (0, new List<(string Title, string Line, bool Task, DateTime Day)>());
        foreach (var a in await AheadAsync(ct).ConfigureAwait(false))
        {
            var fit = NamedIn(words, a.Title, strict: false);
            if (fit == 0 || fit < best) continue;
            if (fit > best) (best, _) = (fit, found.RemoveAll(_ => true));
            found.Add((a.Title, a.Line, a.Task, a.Day));
        }

        // "the quiz postponed to next week meh", and there is one quiz: Quiz 2
        if (whether && found.Count == 0)
            found = [.. (await AheadAsync(ct).ConfigureAwait(false)).Where(a => KindWord.Matches(a.Title).Any(k => Regex.IsMatch(words, $@"(?<![A-Za-z]){Regex.Escape(k.Value)}(?![A-Za-z])", Loose))).Select(a => (a.Title, a.Line, a.Task, a.Day))];
        // "change to Friday already ah?" right after one entry was told is about that one (design 63, B6)
        if (whether && found.Count == 0 && _dayListed is [var told] && _turnNo - _listedTurn <= 1 && ContentOf(NoNameMoved.Replace(words, " ")).Length == 0)
            found = [.. (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Line == told).Select(a => (a.Title, a.Line, a.Task, a.Day))];
        if (found.Select(f => f.Title).Distinct(StringComparer.Ordinal).Count() != 1) return null;
        if (found.Count > 1) return Found(message, found.Select(f => f.Line).ToList());
        if (CurrentFrame is { } idle) idle.Idle++;
        _dayListed = [found[0].Line];
        var answer = FrameMessages.StandsNow(found[0].Line, found[0].Task);
        if (whether && MoveAsked.ToWhen(message) is { } when && (SaysWhen(when) || BareHourIn("to " + when) is not null) && !StandsAt(when, found[0].Line, found[0].Day)) answer += FrameMessages.T239(found[0].Title, when);
        Remember(message, answer, true, unsent: true);
        return FrameReply(answer);
    }

    /// <summary>The entry already is at the day and hour that were asked about.</summary>
    private bool StandsAt(string when, string line, DateTime day)
    {
        var days = ImageEvents.DatesIn(when, FrameClock().Date);
        var hours = IntentFrame.AllTimes(when).Select(t => t.Start).ToList();
        if (days.Count + hours.Count == 0 || days.Count > 0 && days[0].Date.Date != day.Date) return false;
        return hours.Count == 0 || Regex.Match(line, @"(?<h>\d{1,2}):(?<m>\d{2})") is { Success: true } at
            && int.Parse(hours[0][..2], CultureInfo.InvariantCulture) % 12 == int.Parse(at.Groups["h"].Value, CultureInfo.InvariantCulture) % 12 && hours[0][3..] == at.Groups["m"].Value;
    }

    // "postpone to next week liao?" names no thing either
    private static readonly Regex NoNameMoved = new(@"下个?(?:周|星期|礼拜|月)|这个?(?:周|星期|礼拜)|改天|\b(?:(?:next|this)\s+(?:week|month|sem(?:ester)?)|later|earlier|another\s+day)\b|往[前后]|提前|推迟|延迟|延期|改期|[改换挪推延调移迟]|到|成|了|没有?|吗|么|吧|对|是|不|它|这个|那个|已经|请问|我想问一?下|\b(?:mov\w+|chang\w+|push\w*|shift\w*|resched\w+|postpon\w+|delay\w*|switch\w*|bump\w*|been|was|is|has|it|that|one|the|to|on|at|by|already|now|so|liao|dy|edi|right|ah|ar|arh|meh|hor|huh|lah|la|lor|is\s+it|izzit|or\s+not|anot|kan)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AnotherDeed = new(@"\b(?:print|photocopy|scan|bind|staple|e-?mail|send|show|collect|pick\s+up|fetch|buy|proofread|check|review|ask|call|discuss|present|read)\b|打印|复印|扫描|装订|发给|寄|拿给|给[^，,。]{1,6}看|校对|检查|取|领|买|讨论|问", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MovedSaid = new(@"[改换挪推延调移]|提前|\b(?:mov\w+|chang\w+|push\w*|shift\w*|resched\w+|postpon\w+|delay\w*|switch\w*|bump\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TellsWhenItIs = new(@"\b(?:is|are|starts?|begins?)\s+(?:at|on|from)\b|(?:时间)?(?:是|定在|在)(?=\s*(?:周|星期|礼拜|今|明|后|早|上午|中午|下午|晚|\d|[一二两三四五六七八九十]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private async Task<ChatReply?> PerhapsMovedAsync(IntentFrameValue frame, string message, CancellationToken ct)
    {
        if (_newThingTurn == _turnNo) return null;   // 「小组会的资料我周四再改」
        if (message.Length > 100 || message.Trim().Contains('\n') || frame.Act == "cancel") return null;
        var polite = AskedPolitely.Replace(message, string.Empty);
        if (AsksToKnow.IsMatch(polite) || NotAChange.IsMatch(message) || RequestClassifier.AsksHowTo(message) || PartOfText.IsMatch(message) || AsksToDelete(message) || SaysCancelled(message)
            || RemindAsk.IsMatch(message) || SendsWord.IsMatch(message)) return null;
        var today = FrameClock().Date;
        var said = IntentFrame.WithMonth(LeadRequest.Replace(message, " "), today);
        var (ends, shift) = (EndSaid(said), ShiftSaid(said));
        var taskAdd = frame.Act == "add" && (frame.Kind == "task" || TaskTurnSaid(message) || DueAtHour(message) || DueBy(message));
        // "Speech draft: due Monday" is a hand-in, though it has the word draft in it
        if (frame.Act != "add" && (WorkNow.WantsText(polite) || WorkNow.BringsText(message))) return null;
        // 12-24: "New Year dinner is at 6:30" of a dinner at 20:00: a word of a change stands nowhere, but the whole name does, with another hour
        if (!taskAdd && ends is null && shift is null && !AlsoMoved.IsMatch(said) && !ChangeTone.IsMatch(said)
            && !((TellsWhenItIs.IsMatch(said) || SaysNow.IsMatch(said)) && SaidWhole(said, await NamesThereAsync(ct).ConfigureAwait(false)).Count == 1)) return null;

        // the new day and hour stand in the last clause that has one: "can't do 2, let's say 4", 「补课地点没变，时间晚半小时」
        (DateTime? Date, string? DateWords, string? Start, string? End, bool Assumed, string? TimeWords) now = default;
        if (ends is null && shift is null)
            foreach (var clause in said.Split(',', '，', ';', '；').Reverse())
            {
                if (NotThat.Match(clause) is { Success: true } old && string.IsNullOrWhiteSpace(clause[..old.Index])) continue;   // "is at 7 now, not 8"
                var day = ImageEvents.DatesIn(clause, today) is [.., var last] ? last : default;
                var time = ImageEvents.TimeOf(clause);
                var hour = time?.Text ?? BareHourIn(clause) ?? (SayHour.Match(clause) is { Success: true } h ? "at " + h.Groups["h"].Value : null);
                if (day.Text is null && hour is null) continue;
                now = (day.Text is null ? null : day.Date, day.Text, time?.Start, time?.End, time?.EndAssumed ?? false, hour);
                break;
            }
        var change = new PendingRevision(message, now.Date, now.DateWords, now.Start, now.End, now.Assumed, now.TimeWords, Place: ends is null && shift is null ? ImageEvents.RoomIn(said) ?? TypedPlace(said) : null) { Ends = ends };
        // "the dentist is in room 204 now", 「现在小组会在图书馆开，四点开始」: how it stands, by its whole name
        var stands = ends is null && shift is null && SaysNow.IsMatch(message);
        if (stands && change.Place is null && PlaceNowZh.Match(said) is { Success: true } where) change = change with { Place = where.Groups["p"].Value };
        if (ends is null && shift is null && now.DateWords is null && now.TimeWords is null && !(stands && change.Place is not null)) return null;

        var words = IntentFrame.WithoutDatesAndTimes(said);
        // "half an hour later" is no new entry, whatever a small model reads
        var strict = frame.Act == "add" && ends is null && shift is null;
        var found = new List<(ChangeTarget Target, int Fit)>();
        if (!taskAdd && !GivesDays(said))
            foreach (var b in await Schedule.ListRangeAsync(today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), today.AddDays(120).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false))
                if (DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                {
                    var t = new ChangeTarget(null, PlannerTools.Told(b), d, b.Start ?? string.Empty, b.End ?? string.Empty, Block: b);
                    if (NamedIn(words, BareTitle(t), strict) is > 0 and var fit) found.Add((t, fit));
                }
        if (ends is null or { To: not null })
            foreach (var task in (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done))
                if ((taskAdd && SameName(TaskTitle(frame.TitleText, today), task.Title) ? 100 : NamedIn(words, task.Title, strict)) is > 0 and var fit && TaskDue.TryParse(task.Due, out var due, out var at))
                    found.Add((new ChangeTarget(null, task.Title, due.ToDateTime(TimeOnly.MinValue), at?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty, string.Empty, Task: task), fit));
        if (found.Count == 0) return null;
        var best = found.Max(f => f.Fit);
        var targets = found.Where(f => f.Fit == best).Select(f => f.Target).Where(t => Differs(t, change, ends is not null || shift is not null) || stands && change.Place is { } at && t.Block is { } its && !at.Equals(its.Place, StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.Date).ThenBy(t => t.Start, StringComparer.Ordinal).ToList();
        // two things of different names that fit as well as each other: nothing says which
        if (targets.Count == 0 || targets.Select(BareTitle).Distinct(StringComparer.Ordinal).Count() > 1) return null;
        // the trained reader has heard which of the two it is: a new thing with an hour of its own beside the task ("那礼拜五去交押金收据 十一点"), or that task on another day (12-27)
        if ((ReadsBeside ?? TrainedReader) && MeantIs(MeaningReader.Order) && targets.All(t => t.Task is not null))
        {
            var heard = VerbOf(message.Trim().TrimEnd('.', '。'), message.Any(SearchTerms.IsCjk));
            if (heard == "add" && now.TimeWords is not null) return null;
            if (heard == "move" && targets is [var thatTask] && SaidWhole(message, BareTitle(thatTask))) return await ChangeTargetAsync(thatTask, change, BareTitle(thatTask), message, ct).ConfigureAwait(false);
        }

        // "add a task: print lab report 3, due tuesday" with the lab report itself in the tasks: printing it is another thing to do (12-26)
        if (taskAdd && AnotherDeed.Match(said) is { Success: true } deed && targets.All(t => !t.Title.Contains(deed.Value, StringComparison.OrdinalIgnoreCase))) return null;

        // the student's rule of 12-24: what they say themselves is changed at once, and can be taken back. One thing is named, and the sentence says how far it moves, when it ends,
        // or what hour it is at now and which it was; "晚了半小时" may tell of one that ran late, and stays a question
        if (targets is [var sure] && found.Count(f => f.Fit == best) == 1 && (ends is not null || shift is not null ? !RanLate.IsMatch(message) && !MayIt.IsMatch(message) : NoLongerAt(message, sure) || SaysNow.IsMatch(message) && SaidWhole(message, BareTitle(sure)) || OrderedThere.IsMatch(message) || CantThen.IsMatch(message)))
            return await ChangeTargetAsync(sure, change, BareTitle(sure), message, ct).ConfigureAwait(false);

        var f0 = NewFrame("typed", message);
        f0.Waiting = "which";
        var (count, title) = (targets.Count, BareTitle(targets[0]));
        targets = targets.Take(MostPicks).ToList();
        _lastChange = new LastChange(message, title, null, _turnNo);
        _changeAsk = new ChangeAsk(title, change, targets, true, change) { Turn = _turnNo, FrameId = f0.Id };
        var another = ends is null && shift is null;
        var picks = targets.Select((t, i) => new ChatAction(FrameMessages.CardLabel(t.Title, WhenShown(t)), Act(f0, "c1:pick:" + i)));
        if (another) picks = picks.Append(new ChatAction(FrameMessages.AddAsNew(), Act(f0, "c1:new")));
        return FrameReply(count > 1 ? FrameMessages.T41(count, title) : FrameMessages.PerhapsThat(targets[0].Title, WhenShown(targets[0]), targets[0].Task is not null, another),
            picks.Append(new ChatAction(FrameMessages.NoNeed(), Act(f0, "no"))).ToList());
    }

    // 「羽毛球明天打不了，帮我挪到周日同一时间」: a clause that is the order, though the name stands in another; "can't do badminton tomorrow, same time on Sunday works"
    private static readonly Regex OrderedThere = new(@"(?:^|[，,。；;！!\s])(?:那|就|还是|干脆|直接|\s)*(?:(?:帮我|请|麻烦你?|给我)\s*(?:把它|它)?|把它|它)?\s*(?:挪|改|换|调|移)(?:到|成|至)|(?:^|[,.;!]\s*)(?:(?:so|then|please|can\s+you|could\s+you|just)\s+)*(?:move|push|change|switch|shift)\s+it\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        CantThen = new(@"(?:^|[,.;]\s*)(?:(?:I|we)\s+)?(?:can['’]?t|cannot|won['’]?t\s+(?:be\s+able\s+to\s+)?|(?:am|are|['’]m|['’]re)\s+not\s+able\s+to)\s*(?:do|make|go|come|attend)\b.*[,;.]\s*.*\b(?:works?|suits?(?:\s+me)?|is\s+(?:fine|good|better|ok(?:ay)?)|instead)\s*[.!]*\s*$|我[^，,。]{0,10}(?:[打去来上做见赶]|参加)不了[^，,。]{0,6}[，,。].*(?:可以|没问题|就行|吧)\s*[。！!]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"The group meeting is in the library now, and it starts at 4": said of how it stands, by its whole name.</summary>
    private static readonly Regex SaysNow = new(@"\b(?:is|are|starts?|begins?)\b[^.?!\n]{0,40}?\bnow\b|\bnow\s+(?:is|at|in|on|starts?|begins?)\b|现在(?:是|在|改|定|变|[^，,。？?\n]{2,12}(?:在|改|是|定))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PlaceNowZh = new(@"(?<!现)在(?<p>(?!在)[\u4e00-\u9fffA-Za-z0-9]{0,8}?(?:馆|楼|室|厅|堂|场|中心|校区|店|门口|宿舍)(?:[一二三四五六七八九十\d]{1,3}\s*(?:楼|层|室|号))?)(?=\s*(?:开|上|举行|进行|见|集合|了|$|[，,。！!]))", RegexOptions.CultureInvariant);

    /// <summary>"could the networks lab go an hour longer", 「羽毛球能不能多打半小时」: asked whether it can, not told to do it.</summary>
    private static readonly Regex MayIt = new(@"^\s*(?:could|can|may|might)\s+(?!you\b|u\b)|(?<=\S)(?:能不能|能否|可不可以|可否)(?!帮|把|替)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex RanLate = new(@"[晚早迟长短少多][了过]|\b(?:was|were|ran|ended|started|finished|took|had)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"The New Year dinner is at 7 now, not 8", 「聚餐现在是七点，不是八点」 of a dinner at 20:00: the hour it no longer has is the one it stands at.</summary>
    private static bool NoLongerAt(string message, ChangeTarget t)
    {
        if (t.Start.Length == 0 || NoLonger.Match(message) is not { Success: true } not) return false;
        var hour = int.TryParse(not.Groups["h"].Value, out var n) ? n : ZhNumber(not.Groups["h"].Value.Replace('两', '二'));
        var minute = not.Groups["m"].Success ? int.Parse(not.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
        var at = Clock(t.Start);
        return at.Hours % 12 == hour % 12 && at.Minutes == minute;
    }

    private static readonly Regex NoLonger = new(@"\bnot\s+(?:at\s+)?(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?(?!\s*(?:hours?|minutes?|mins?|days?|people)\b)|(?:而)?不(?:再)?是\s*(?:上午|下午|晚上|早上|中午)?\s*(?<h>\d{1,2}|[一二两三四五六七八九十]{1,2})\s*[点:：](?<m>\d{2})?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"let's say 4", "make it 3", "how about 5": an hour with no "at" in front.</summary>
    private static readonly Regex SayHour = new(@"\b(?:say|do|make\s+it|about|only)\s+(?<h>\d{1,2})(?![\w:.%]|\s*(?:hours?|minutes?|mins?|days?|weeks?|more|people|times?)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Word to be sent to someone else: 「告诉大家羽毛球改到周六了」 asks for a message.</summary>
    private static readonly Regex SendsWord = new(
        @"告诉(?!了?我)|转告|(?:^|[帮替请]我?|麻烦你?|给(?!我)[^，,。]{1,8}?)\s*(?:写|发|回)(?:一?[封条个份])?(?:邮件|消息|信息|短信|通知|微信)"
        + @"|^\s*(?:(?:can|could)\s+you\s+|please\s+|help\s+me\s+)*(?:write|draft|compose|text|e-?mail|message|tell|remind|inform)\s+(?!me\b|us\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool SameName(string a, string b) => Bared(a) is { Length: > 1 } x && x == Bared(b);

    private static string Bared(string s) => Regex.Replace(s, @"[\s\p{P}\p{S}的]", string.Empty).ToLowerInvariant();

    /// <summary>The time said is another one than the thing has.</summary>
    private bool Differs(ChangeTarget t, PendingRevision change, bool moves)
    {
        if (moves) return t.Start.Length > 0 || t.Task is not null;
        if (change.Date is { } day && day.Date != t.Date.Date) return true;
        return change.TimeWords is not null && WithHour(change, t.Start).Start is { } start && start != t.Start;
    }

    /// <summary>
    /// How well a name is said in the sentence, 0 for not at all: whole, or a part of two characters or more of a Chinese one (「演讲稿」 of 英语演讲稿), or some of the words of an
    /// English one. What comes before or after the thing is another thing (「打完羽毛球以后」), and so is one with another number (「作业三」 beside 数据库作业二). <paramref name="strict"/>: the
    /// sentence was read as something to add, so more than half of the name has to be there.
    /// </summary>
    internal static int NamedIn(string words, string title, bool strict)
    {
        if (!title.Any(SearchTerms.IsCjk))
        {
            // "Miro wants to meet on Wednesday instead" is about "Meeting with Miro" (12-24)
            static string One(string w) => w is "meetings" or "meeting" or "meets" or "met" ? "meet" : w;
            var tokens = Regex.Matches(title.ToLowerInvariant(), "[a-z0-9]+").Select(m => m.Value).Where(w => !TitleStop.Contains(w) && !StopWords.Contains(w)).Select(One).Distinct().ToList();
            var there = Regex.Matches(words.ToLowerInvariant(), "[a-z0-9]+").Select(m => One(m.Value)).ToHashSet(StringComparer.Ordinal);
            var shared = tokens.Where(there.Contains).ToList();
            if (shared.Count == 0 || shared.Count < tokens.Count && (strict || shared.All(w => KindWord.IsMatch(w) || w.Length < 3))
                || shared.Any(w => Regex.IsMatch(words, $@"\b(?:before|after)\s+(?:the\s+|my\s+|our\s+)?(?:\w+\s+)?{Regex.Escape(w)}\b", RegexOptions.IgnoreCase))) return 0;
            return shared.Count == tokens.Count ? 100 : shared.Count * 10;
        }

        var (said, name) = (Bared(words), Bared(title));
        for (var length = name.Length; length >= Math.Max(2, strict ? (name.Length + 1) / 2 + (name.Length > 4 ? 0 : 1) : 2); length--)
            for (var from = 0; from + length <= name.Length; from++)
            {
                var part = name.Substring(from, length);
                if (said.IndexOf(part, StringComparison.Ordinal) is not (>= 0 and var at)) continue;
                var behind = said[(at + length)..];
                if (Regex.IsMatch(behind, @"^(?:之?[前后]|以[前后]|完|[一二三四五六七八九十\d])")) return 0;
                if (length < name.Length && Regex.IsMatch(name, "[一二三四五六七八九十0-9]") && !Regex.IsMatch(part, "[一二三四五六七八九十0-9]") && strict) return 0;
                return length == name.Length ? 100 : length * 10;
            }
        return 0;
    }
}
