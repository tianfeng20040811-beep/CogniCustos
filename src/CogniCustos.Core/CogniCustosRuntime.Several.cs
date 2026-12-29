using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, from 72 harder conversations on real models (the user: "ask them complex ones, all mixed up"). One sentence asks for several things ("把羽毛球改到周六，顺便把跨年聚餐推迟一个小时",
/// "scrap the dentist, keep the group meeting, bring the other one forward to 1pm"): each is done by itself, by the same steps as a sentence of its own, and the answers stand
/// under each other. Read as one, the day of the first went to the second, and that was written at once. Next to it: a time said by another thing ("挪到小组会后面", "after the
/// dentist I'll …") and a sentence that says the old hour and the new one.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private enum Part { None, Change, Drop, Keep, Add, Question, Held }

    // where one thing ends and the next begins; "and" only in front of an order or of a name that is there
    private static readonly Regex PartCut = new(
        @"[，,；;。！!]+\s*(?:(?:然后|顺便|另外|还有|并且|同时|接着|对了|再就是|(?:and|then|also|plus|oh)\b)\s*[，,]?\s*)*|(?<=[?？])\s*|(?<=\p{IsCJKUnifiedIdeographs}\s*)(?:然后|顺便|另外|还有(?!什么|啥|事|别的|其他|其它|没有?|空|课|安排|活动|多少|几|哪|人|考|作业|任务|时间|吗)|并且|同时|接着)\s*[，,]?\s*"
        + @"|(?<=\w)\.\s+(?=\S)|\s+(?<and>and\s+then|and\s+also|then|also|plus|and)\s+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        Ordering = new(@"^(?:(?:please|can\s+you|could\s+you|also|then|just)\s+)*(?:move|push|shift|bring|reschedule|postpone|delay|cancel|delete|remove|drop|scrap|scratch|skip|call\s+off|keep|leave|add|put|schedule|create|book|set\s+up|make|change|switch|swap|remind|note|I\s+(?:need|have|want)\s+to|I['’]ve\s+got|we\s+have|don['’]?t)\b", Loose),
        StaysSaid = new(@"照旧|照常|不变|不动|不用[改动]|不改|保持|别[改动]|还是原来|留着|正常(?=去|开|上|$)|\b(?:keep|leave)\b(?!.*\b(?:to|until|till)\s+\d)|\bstays?\b|\bas\s+(?:planned|usual|it\s+is)\b|\bunchanged\b", Loose),
        PutsIn = new(@"加|记一?下|记上|安排|帮我|放进|排进|提醒|\b(?:add|put|schedule|create|book|set\s+up|remind|note|I\s+(?:need|have|want)\s+to|I['’]ve\s+got|we\s+have)\b", Loose);

    /// <summary>The words of this turn as they were typed, for what is shown of them ("原文：").</summary>
    private string? _typed;

    /// <summary>What the student typed, when a sentence of this turn was read in other words.</summary>
    private string Typed(string said) => _typed is { Length: > 0 } typed && typed.Length <= 200 ? typed : said;

    /// <summary>One of several things in a sentence, and by its form a new entry: a small model that takes the piece for talk does not leave it undone.</summary>
    private bool _sureAdd, _sureChange;

    /// <summary>The turn in which a thing was said to come before or after another one: something to put down, whatever the model reads.</summary>
    private int _besideTurn = -1;

    private async Task<(ChatReply? Handled, RouteDecision? Decision)?> SeveralAsync(string message, CancellationToken ct)
    {
        if (await PartsAsync(message, ct).ConfigureAwait(false) is not { } parts) return null;
        Log?.Invoke($"several things in one sentence: {string.Join(" | ", parts.Select(p => p.Kind + ": " + p.Text))}");
        var (said, actions, clashes, left, later) = (new List<string>(), new List<ChatAction>(), new List<string>(), new List<string>(), new List<string>());
        ChatReply? shape = null;
        string? rest = null;
        var sources = new List<AnswerSource>();
        var (asks, held) = (false, false);
        var told = (_dayListed, _listedTurn, _listedDay);
        var waitedAtHead = Gate.Pending().Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (kind, text) in parts)
        {
            if (kind == Part.Keep)
            {
                // 「小组会别改到四点，帮我加…」: said back, so that it is seen to be left as it is
                if (await OnlySpokenAsync(text, alone: true, ct).ConfigureAwait(false) is { Handled: { } stays }) Take(stays);
                continue;
            }

            if (kind == Part.Held)
            {
                if (shape is null) return null;
                said.Add(FrameMessages.T213(text));
                _heldBack = (text, _turnNo);
                held = true;
                continue;
            }

            if (kind == Part.Question)
            {
                var course = await AsksCourseAsync(text, ct).ConfigureAwait(false);
                if (await ClashAskedAsync(text, ct).ConfigureAwait(false) is { } clash) Take(Program(text, clash, "frame-day"));
                else if (IfItFits.IsMatch(text)) continue;   // its hour is asked for first; the card says what stands there
                else if (!course && await DayAskedAsync(text, ct).ConfigureAwait(false) is { } answered) Take(Program(text, answered, "frame-day"));
                // 「帮我看看作业一占多少，顺便把演讲稿的截止改到12月31号」: the plan says the one; what only a model can say is asked by itself when the rest is done
                else if ((await StudyTurnAsync(text, ct).ConfigureAwait(false)).Reply is { } studied)
                {
                    Remember(text, studied.Answer, withOwnNotes: false);
                    Take(studied);
                }
                else if ((course || shape is not null && CanUnderstand) && rest is null) rest = text;   // "i have a quiz on friday at 10am, what should i study": put down, and the question was dropped without a word (12-26)
                else return shape is null ? null : (Joined(), null);
                continue;
            }

            var before = (Frame: _frame, Written: _atOnce.Count, Waiting: Waiting(), Listed: (_dayListed, _listedTurn, _listedDay));
            (_changeAsk, _changeWhen) = (null, null);
            // what is to be taken out is found by the program, and no model is asked for it
            var reply = kind == Part.Drop && await DeleteAskedAsync(new IntentFrameValue("cancel", "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty), text, CurrentFrame, ct).ConfigureAwait(false) is { } listed
                ? Program(text, listed, "frame-c13") : null;
            (_sureAdd, _sureChange) = (kind == Part.Add, kind == Part.Change);
            reply ??= (await OneAsync(text, ct, piece: true).ConfigureAwait(false)).Handled;
            (_sureAdd, _sureChange) = (false, false);
            if (_leftOver)
            {
                // 「稿子和书评统统往后推一天」: the first of them is left to a model, and the whole sentence begins again. What another part has written already is taken back first (12-27: the review went two days further)
                foreach (var id in Enumerable.Reverse(_atOnce).ToList()) if (Gate.Get(id) is { Status: ProposalStatus.Approved, UndoneAt: null }) Gate.Undo(id);
                _atOnce.Clear();
                TakeBackCards(Gate.Pending().Select(p => p.Id).Where(id => !waitedAtHead.Contains(id)).ToList());
                return (ChatReply.Of(string.Empty), null);
            }

            if (reply is null) left.Add(text);
            else if (CurrentFrame is { Waiting: not "none" } || _changeAsk is not null || _changeWhen is not null && _atOnce.Count == before.Written && Waiting() == before.Waiting)
            {
                // one question at a time, and it is asked last: the other things are done first
                if (later.Count == 0) told = before.Listed;
                later.Add(text);
                (_frame, _changeAsk, _changeWhen) = (before.Frame, null, null);
            }
            else Take(reply);
        }

        if (later.Count > 0)
        {
            (_dayListed, _listedTurn, _listedDay) = told;   // what "it" in the sentence was, also the second time it is read
            if ((await OneAsync(later[0], ct, piece: true).ConfigureAwait(false)).Handled is { } open)
            {
                actions.Clear();
                Take(open);
                asks = true;
            }
            else left.Add(later[0]);
            left.AddRange(later[1..]);
        }

        if (shape is null) return null;
        _restAsked = rest;
        return (Joined(), null);

        string Waiting() => string.Join("|", Gate.Pending().Select(p => p.Id + p.Changes.Count + string.Concat(p.Changes.Select(c => c.Payload))));

        void Take(ChatReply one)
        {
            shape ??= one;
            if (!said.Contains(one.Answer)) said.Add(one.Answer);   // the question behind it got the same words: 「我周五上午十点小测，该复习什么」 (12-26)
            sources.AddRange(one.Sources.Where(x => !sources.Contains(x)));
            actions.AddRange((one.Actions ?? []).Where(a => actions.All(have => have.Id != a.Id)));
            if (one.ClashLine is { Length: > 0 } clash) clashes.Add(clash);
        }

        ChatReply Joined()
        {
            var lines = said.ToList();
            // "改错了就点卡片上的「撤销」" once, for all of them
            if (_atOnce.Count > 1) lines = [.. lines.Select(l => l.Replace(FrameMessages.BackLine().Trim(), string.Empty, StringComparison.Ordinal).TrimEnd()), FrameMessages.T208()];
            lines.AddRange(left.Select(FrameMessages.T124));
            // the buttons of a frame that is not the open one any more would only say that the question has gone; a card has its own
            var own = CurrentFrame is { } f ? $"f{f.Id}:" : null;
            var shown = asks ? actions : actions.Where(a => !FrameAct.IsMatch(a.Id) || own is not null && a.Id.StartsWith(own, StringComparison.Ordinal)).ToList();
            // a button typed as its words is found among these, not only among those of the last thing
            (_lastActions, _actionsTurn) = (shown.Count > 0 ? shown : null, _turnNo);
            var labels = (_lastActions ?? []).Select(a => a.Label).Concat(held ? [FrameMessages.DoAnyway()] : Array.Empty<string>()).ToList();
            return shape! with { Answer = string.Join("\n", lines), Sources = sources, Actions = _lastActions, Choices = labels.Count > 0 ? labels : null, ClashLine = clashes.Count > 0 ? string.Join("\n", clashes.Distinct()) : null };
        }
    }

    private static readonly Regex MayIGo = new(@"^\s*(?:那么?|所以|你说|你觉得|我们?|咱们?|时间上|到时候|\s)*(?:能不能去|能去|去得了|去不去得了|去得成|有空去|有时间去|可以去|能参加|参加得了|赶得过去|走得开|能答应|要不要去|该不该去|去不去)(?:吗|么|嘛|呢|不)?\s*[？?]*\s*$"
        + @"|^\s*(?:so\s+|and\s+|do\s+you\s+think\s+)*(?:can|could|may|should|will|would|am)\s+(?:I|we)\s+(?:(?:be\s+)?able\s+to\s+|still\s+|free\s+to\s+)*(?:go|join(?:\s+them)?|come|attend|say\s+yes|accept)(?:\s+(?:then|too|with\s+(?:him|her|them)|to\s+(?:it|that)))?\s*\??\s*$", Loose);

    private static readonly Regex FrameAct = new(@"^f[^:]+:", RegexOptions.CultureInvariant);

    /// <summary>One thing asked for, read in plain words first (<see cref="PlainlyAsync"/>).</summary>
    private async Task<(ChatReply? Handled, RouteDecision? Decision)> OneAsync(string message, CancellationToken ct, bool piece = false)
    {
        if (piece && await OnlySpokenAsync(message, alone: true, ct).ConfigureAwait(false) is { } spoken) return spoken;
        if (CurrentFrame is not { Waiting: not "none" } && UnknownAside.Match(message) is { Success: true } aside && aside.Groups["hour"].Success
            && UnknownAside.Replace(message, " ").Trim(' ', '，', ',', '。', '.', ';', '；') is var rest && ContentOf(rest).Length >= 2 && !HourSaid.IsMatch(rest) && !AsksByForm(rest) && (SaysDay(rest) || ChangesSomething(rest)))
        {
            if (await HourOfThatAsync(message, rest, ct).ConfigureAwait(false) is { } there) return (Program(message, there, "frame-day"), null);
            (message, _hourUnknown) = (rest, true);
        }

        try
        {
            var (plain, note) = await PlainlyAsync(message, ct).ConfigureAwait(false);
            var (before, written) = (Gate.Pending().Count, _atOnce.Count);
            var turn = await FrameTurnOnceAsync(plain, ct).ConfigureAwait(false);
            if (turn.Handled is not { } done) return turn;
            if (_hourUnknown && _atOnce.Count > written && Gate.Get(_atOnce[^1])?.Changes is [var moved, ..] && Field(moved.Payload, "start") is { Length: > 0 } from)
                note = FrameMessages.T212(from + (Field(moved.Payload, "end") is { Length: > 0 } to ? "–" + to : string.Empty));
            else if (Gate.Pending().Count <= before) note = null;
            else if (_hourUnknown && CurrentFrame is { AllDay: true }) note = FrameMessages.T214();
            return note is null ? turn : (done with { Answer = done.Answer + "\n" + note }, turn.Decision);
        }
        finally
        {
            _hourUnknown = false;
        }
    }

    /// <summary>The things a sentence asks for, one by one; null when it is one, or when they are all new (those are split where they are put down).</summary>
    /// <summary>「ABC101 期中考试是哪天几点，在哪里」: a question word alone asks more of the thing just asked about.</summary>
    private static readonly Regex OnlyAsksMore = new(@"^\s*(?:(?:以及|还有|和|又)?(?:它|这个)?(?:是|要)?(?:在|去|到)?(?:哪里|哪儿|哪|什么地方|哪个(?:教室|地方|楼|房间)|几点|什么时候|啥时候|什么时间|哪天|几号|星期几|周几|多久|多长时间)(?:要)?(?:考|开|上|结束|开始|交|截止|到期)?|(?:and\s+)?(?:where|when|what\s+time|how\s+long|(?:in\s+)?which\s+room|what\s+day)(?:\s+is\s+it)?)\s*(?:呢|啊|呀)?\s*[?？。!！]*\s*$", Loose);

    private async Task<List<(Part Kind, string Text)>?> PartsAsync(string message, CancellationToken ct)
    {
        if (message.Length is < 8 or > 220 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || PartOfText.IsMatch(message)
            || WorkNow.WantsText(message) || WorkNow.BringsText(message) || SplitAttached(message) is not null) return null;
        var names = await NamesThereAsync(ct).ConfigureAwait(false);   // an empty calendar too: 「下周一下午两点小组讨论，另外帮我看下饥饿怎么解决」 is two things
        var parts = new List<(Part Kind, string Text)>();
        var (from, front) = (0, string.Empty);
        foreach (var cut in PartCut.Matches(message).Select(m => (At: m.Index, Long: m.Length, And: m.Groups["and"].Success)).Append((At: message.Length, Long: 0, And: false)))
        {
            if (cut.At < from) continue;
            var next = message[(cut.At + cut.Long)..];
            var piece = Regex.Replace(message[from..cut.At].Trim(), @"^(?:but|and|then|so)\s+(?=\w)|^(?:但是?|不过|然后|而且)(?=\S{2})", string.Empty, Loose);
            // "what is on Wednesday and how much is the final worth?"
            if (cut.And && !Ordering.IsMatch(next) && !names.Any(n => next.StartsWith(n, StringComparison.OrdinalIgnoreCase)) && !(piece.Length > 11 && AsksNext.IsMatch(next) && (AsksByForm(piece) || Ordering.IsMatch(piece)))) continue;
            var glue = message.Substring(cut.At, cut.Long);
            from = cut.At + cut.Long;
            if (piece.Length == 0) continue;
            // "group meeting on Wednesday 3pm, right?": the last word asks whether what stands before it is so
            if (parts.Count > 0 && RightAlone.IsMatch(piece))
            {
                parts[^1] = (parts[^1].Kind, parts[^1].Text + (piece.Any(SearchTerms.IsCjk) ? "，" : ", ") + piece);
                continue;
            }

            // "小组会几点开始？改到四点吧": what the question before it is about
            var that = parts.Count > 0 && parts[^1].Kind == Part.Question && SaidWhole(piece, names) is not { Count: > 0 } && (ThatZh.IsMatch(piece) || ThatEn.IsMatch(piece) || MayItGo.IsMatch(piece));
            var kind = that ? Part.Change : await KindOfAsync(piece, ct).ConfigureAwait(false);
            // what asks for nothing by itself belongs to what stands before it ("改到周六，晚上七点"), or, at the beginning, to what follows
            if (kind == Part.Question && parts.Count > 0 && parts[^1].Kind == Part.Question && OnlyAsksMore.IsMatch(piece)) parts[^1] = (Part.Question, parts[^1].Text + (piece.Any(SearchTerms.IsCjk) ? "，" : ", ") + piece);
            else if (kind == Part.None && parts.Count > 0 && parts[^1].Kind is Part.Change or Part.Add or Part.Drop) parts[^1] = (parts[^1].Kind, parts[^1].Text + (piece.Any(SearchTerms.IsCjk) ? "，" : ", ") + piece);
            else if (kind == Part.None) front += piece + glue;
            else
            {
                if (parts.Count > 0 && parts[^1].Kind == Part.Drop && InItsPlace.Match(piece) is { Success: true } inPlace) (kind, piece) = (Part.Add, (inPlace.Value.Any(SearchTerms.IsCjk) ? "加" : "add ") + piece[inPlace.Length..]);
                parts.Add((kind, (kind is Part.Question or Part.Keep ? string.Empty : front) + piece));
                front = string.Empty;
            }
        }

        // 「朋友约我周二中午一点吃饭，我能去吗」 asks one thing: what stands there then (own days, W19). Taken apart, the invitation was put down and the question got no answer
        if (parts.Any(p => p.Kind == Part.Question && MayIGo.IsMatch(p.Text)) && parts.Any(p => p.Kind == Part.Add) && parts.All(p => p.Kind is Part.Question or Part.Add)) return null;
        parts = [.. (await Task.WhenAll(parts.Select(p => EachThingAsync(p.Kind, p.Text, ct))).ConfigureAwait(false)).SelectMany(p => p)];
        var real = parts.Where(p => p.Kind != Part.Keep).ToList();
        // "Tomorrow 10 to 12 study in the library, 2pm to 4pm gym, then badminton as usual": the new ones together, where the second has the day of the first
        if (parts.Count > real.Count && real.Count > 1 && real.All(p => p.Kind == Part.Add))
        {
            real = [(Part.Add, string.Join(message.Any(SearchTerms.IsCjk) ? "，" : ", ", real.Select(p => p.Text)))];
            parts = [.. parts.Where(p => p.Kind == Part.Keep), real[0]];
        }

        // "how much is the final worth, and am I free on Wednesday afternoon?": one question for the course plan and one for the calendar
        var both = real.Count == 2 && real.All(p => p.Kind == Part.Question) && await AsksCourseAsync(real[0].Text, ct).ConfigureAwait(false) != await AsksCourseAsync(real[1].Text, ct).ConfigureAwait(false);
        if (!both && !real.Any(p => p.Kind is Part.Change or Part.Drop) && !(parts.Any(p => p.Kind is Part.Question or Part.Keep) && real.Any(p => p.Kind == Part.Add)) || real.Count + (parts.Count > real.Count ? 1 : 0) < 2) return null;
        // "周五晚上有空吗？有的话帮我加个八点看电影": the evening asked about is the evening of the film, and it is only put down when it is free
        for (var i = 1; i < parts.Count; i++)
        {
            if (parts[i - 1].Kind != Part.Question || parts[i].Kind is not (Part.Add or Part.Change or Part.Drop)) continue;
            var lead = IfItIs.Match(parts[i].Text) is { Success: true } said ? said.Value : string.Empty;
            var text = parts[i].Kind == Part.Add ? WithDayOf(parts[i - 1].Text, parts[i].Text[lead.Length..]) : parts[i].Text[lead.Length..];
            parts[i] = (await HoldsAsync(parts[i - 1].Text, lead, text, ct).ConfigureAwait(false) ? parts[i].Kind : Part.Held, text);
        }

        return parts;
    }

    private string WithDayOf(string question, string add)
    {
        var today = FrameClock().Date;
        if (SaysDay(add) || ImageEvents.DatesIn(question, today) is not [var day, ..]) return add;
        var english = !add.Any(SearchTerms.IsCjk);
        if (IntentFrame.HalfAlone(question, day.Text) is { } half && HourSaid.Match(add) is { Success: true } hour && !IntentFrame.SaysHalfOfDay(hour.Value) && IntentFrame.WithHalf(hour.Value.Trim(), half, english, false) is { } at)
            add = add[..hour.Index] + (english ? "at " + TimeOnly.Parse(at.Start, CultureInfo.InvariantCulture).ToString("h:mmtt", CultureInfo.InvariantCulture).ToLowerInvariant() + (hour.Value[^1] == ' ' ? " " : string.Empty) : half + hour.Value) + add[(hour.Index + hour.Length)..];
        if (english && add.IndexOf(',') is > 0 and var behind && HourSaid.IsMatch(add[..behind]) && !HourSaid.IsMatch(add[behind..])) return $"{add[..behind]} on {day.Date.ToString("d MMMM", CultureInfo.InvariantCulture)}{add[behind..]}";   // "next monday? massage at 10:00, kinda forgot about it"
        return english ? $"{add.TrimEnd('.', '!', ' ')} on {day.Date.ToString("d MMMM", CultureInfo.InvariantCulture)}" : $"{day.Date.Month}月{day.Date.Day}日，{add}";
    }

    private static readonly Regex RightAlone = new(@"^(?:right|correct|yes|no|yeah|is\s+it|isn['’]?t\s+it|izzit|对吧|对吗|是吧|是吗|对不对|是不是|没错吧?)\s*[?？!.]*$", Loose);

    private static readonly Regex AsksNext = new(@"^(?:(?:please\s+|also\s+)*(?:tell|show|remind)\s+me\s+|let\s+me\s+know\s+|check\s+)?(?:how\s+(?:much|many|long)|what|when|where|which|who|am\s+I|is|are|do\s+I|does|can)\b", Loose);

    /// <summary>"把周三的小组会换到图书馆，时间改成下午四点": the hour of the same thing.</summary>
    private static readonly Regex OnlyWhichPart = new(@"^\s*(?:(?:把|将|然后)?(?:时间|日期|日子|钟点|地[点方]|教室)|(?:the\s+|its\s+)?(?:time|date|place|venue|room|hour))(?:也|都|就)?\s*(?:改|换|挪|调|变|是|定|在|\b(?:to|is|at|on|moves?|changes?)\b)", Loose),
        // "…? I've got something at 3" says why
        HasSomething = new(@"^\s*(?:(?:because|as|since|but)\s+)?(?:I|we)(?:['’]ve|\s+have)?\s*(?:also\s+)?(?:got\s+|have\s+)?(?:something|stuff|things|plans|another\s+thing)(?:\s+(?:else|on|to\s+do))?(?:\s+(?:at|from|until|till|around|then|on|before|after)\b[^,.;]*)?[.!\s]*$", Loose);

    private static readonly Regex MoveOf = new(@"^(?:(?:please|can\s+you|could\s+you|let['’]?s)\s+)*(?:move|push|shift|change|reschedule|postpone)\s+(?<x>.+?)\s+(?<to>(?:to|until|till|by|back|forward)\b.*)$", Loose),
        ThenTells = new(@"^(?<a>.{4,80}?)(?:[，,。；;.]\s*|\s+(?=and\s+(?:tell|let|inform|notify)))(?<b>[^，,。；;]{3,60})$", Loose);

    /// <summary>「把小组会改到周四，帮我通知一下组员」: the move first; then the words for the others, which say what was moved.</summary>
    private async Task<ChatReply?> MovedThenToldAsync(string message, CancellationToken ct)
    {
        if (await MovesThenTellsAsync(message, ct).ConfigureAwait(false) is not (var order, { } tell) || await OneAsync(order, ct, piece: true).ConfigureAwait(false) is not { Handled: { } done }) return null;
        if (_atOnce.Count > 0) _restAsked = tell;
        return done;
    }

    /// <summary>The order in front, and the request for a text behind it with what was moved in it; no text: the sentence is not of this kind.</summary>
    private async Task<(string Order, string? Tell)> MovesThenTellsAsync(string message, CancellationToken ct)
    {
        if (message.Length > 140 || message.Contains('\n') || ThenTells.Match(message) is not { Success: true } both || TellsOthers.Match(both.Groups["b"].Value) is not { Success: true } tells) return default;
        var order = both.Groups["a"].Value.Trim();
        if (await KindOfAsync(order, ct).ConfigureAwait(false) != Part.Change) return default;
        if (tells.Groups["do"].Success) return (order, "帮我" + tells.Groups["do"].Value);
        var who = tells.Groups["who"].Value.Trim();
        return (order, order.Any(SearchTerms.IsCjk) ? $"帮我告诉{who}：{Regex.Replace(order, "^(?:请|帮我|麻烦你?)*(?:把|将)", string.Empty)}"
            : $"let {who} know: {(MoveOf.Match(order) is { Success: true } m ? $"{m.Groups["x"].Value} is moved {m.Groups["to"].Value}" : order)}");
    }

    private static readonly Regex TellsOthers = new(@"^\s*(?:再|然后|顺便|并|也|都|和|帮我|麻烦你?|请|[，,\s])*(?:(?:告诉|通知|转告|跟)(?:一下|一声)?(?!我)(?<who>[^，,。？?说一]{1,10})(?:说)?(?:一声|一下)?|(?<do>提醒(?!我|一)[^，,。？?]{3,24}))[吧。.！!\s]*$"
        + @"|^\s*(?:(?:and|also|then|please)\s+)*(?:tell|let|inform|notify)\s+(?!me\b|us\b)(?<who>[\w'’ ]{2,40}?)(?:\s+(?:know|too|as\s+well|about\s+(?:it|that)))*[.!\s]*$", Loose);

    /// <summary>「报告也推到周四」, "the report to Thursday": the one name there that ends so.</summary>
    private static string? OneCalled(string words, IReadOnlyList<string> names)
    {
        var plain = Regex.Replace(SmThe.Replace(words.Trim(), string.Empty), @"^(?:把|将|那|这|我的)+|(?:也|都|就|再)+$", string.Empty, Loose).Trim();
        return plain.Length > 1 && names.Select(BareName).Where(n => n.Equals(plain, StringComparison.OrdinalIgnoreCase) || n.EndsWith(plain.Any(SearchTerms.IsCjk) ? plain : " " + plain, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var one] ? one : null;
    }

    private async Task<Part> KindOfAsync(string piece, CancellationToken ct)
    {
        var plain = AskedPolitely.Replace(piece, string.Empty);
        // "也不知道几点" asks for nothing: it stays with what stands before it
        if (UnknownAside.Match(piece) is { Success: true } aside && ContentOf(UnknownAside.Replace(piece, " ")).Length < 2) return Part.None;
        if (OnlyWhichPart.IsMatch(plain) || HasSomething.IsMatch(plain)) return Part.None;
        if (CouldGo.Match(piece) is { Success: true } could && SaysWhen(could.Groups["rest"].Value)) return Part.Change;
        // "Am I free on Friday evening?" asks; "can you move the dentist to Monday?" does not, its lead has been taken off
        if (AsksByForm(plain) || piece[^1] is '?' or '？' && piece.StartsWith(plain.TrimEnd(), StringComparison.Ordinal)) return Part.Question;
        if (StaysSaid.IsMatch(plain) && !SaysAnotherTime(plain, 0) && await InCalendarAsync(ObjectContent(StaysSaid.Replace(plain, " ")), ct).ConfigureAwait(false)) return Part.Keep;
        // 「小组会先别删，羽毛球删掉」
        if (MoveSpoken.Read(plain, alone: true).Kind == MoveSpoken.Kind.Stays && SaidWhole(plain, await NamesThereAsync(ct).ConfigureAwait(false)).Count > 0) return Part.Keep;
        if (await DroppedAsync(plain, ct).ConfigureAwait(false) is not null || DeleteAsk.IsMatch(plain) && !NoDeletion.IsMatch(plain) && await InCalendarAsync(DeleteContent(plain), ct).ConfigureAwait(false)) return Part.Drop;
        if ((ChangeAsked.IsMatch(plain) || WorkMoved.IsMatch(plain)) && SaysAnotherTime(plain, 0)
            && SaidWhole(plain, (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).Select(t => t.Title).ToList()).Count > 0) return Part.Change;
        // 「把小组会改到周四，实验报告也推到周四」
        if (AlsoMoved.Match(plain) is { Success: true } also && SaysAnotherTime(plain, 0) && await NamesThereAsync(ct).ConfigureAwait(false) is var there && (SaidWhole(plain, there).Count > 0 || OneCalled(plain[..also.Index], there) is not null)) return Part.Change;
        if (await MovedAsync(plain, ct).ConfigureAwait(false) is not null || await BesideAsync(plain, ct).ConfigureAwait(false) is not null) return Part.Change;
        if (ToHalfDay.IsMatch(plain) && SaidWhole(plain, await NamesThereAsync(ct).ConfigureAwait(false)).Count > 0) return Part.Change;
        return PutsIn.IsMatch(plain) && HourSaid.IsMatch(plain) || Things(plain).Count > 0 && (PutsIn.IsMatch(plain) || HourSaid.IsMatch(plain)) ? Part.Add : Part.None;
    }

    private static readonly Regex TwoObjectsZh = new(@"^(?<lead>(?:请|麻烦你?|帮我|顺便|\s)*(?:把|将)?)(?<obj>[^，,。；;]{4,40}?)(?:都|全都|全部|一起|一并|统统)*(?<tail>(?:给我)?(?:改|挪|移|推[迟后到]|延[后到]|拖到|调到|顺延|提前|取消|删|去掉|往[后前]).*)$", Loose),
        TwoObjectsEn = new(@"^(?<lead>(?:(?:please|can\s+you|could\s+you|also|then)\s+)*(?:move|push|shift|bring|postpone|delay|reschedule|cancel|delete|remove|scrap|drop|call\s+off)\s+)(?:both\s+)?(?<obj>.+?\s+and\s+.+?)(?<tail>(?:\s+both)?(?:\s+(?:to|back|forward|by|until|till)\b.*)?)$", Loose),
        ObjectCut = new(@"和|跟|与|以及|还有|、|,|\band\b|&", Loose);

    /// <summary>"把羽毛球和小组会都改到周六": the same for each of them, when each is an entry of its own.</summary>
    private async Task<List<(Part Kind, string Text)>> EachThingAsync(Part kind, string text, CancellationToken ct)
    {
        if (kind is not (Part.Change or Part.Drop) || (TwoObjectsZh.Match(text) is { Success: true } zh ? zh : TwoObjectsEn.Match(text)) is not { Success: true } two) return [(kind, text)];
        var objects = ObjectCut.Split(two.Groups["obj"].Value).Select(o => o.Trim()).Where(o => o.Length > 0).ToList();
        if (objects.Count is < 2 or > 4) return [(kind, text)];
        var ids = new HashSet<string>();
        var tasks = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).ToList();
        foreach (var o in objects)
        {
            // 「把小组会和实验报告都改到周四」: a task goes with it as well
            var bareOne = OwnTarget.Replace(o, string.Empty).Trim();
            var task = tasks.FirstOrDefault(t => BareName(t.Title).Equals(SmThe.Replace(bareOne, string.Empty), StringComparison.OrdinalIgnoreCase)) ?? (tasks.Where(t => NamedIn(SmThe.Replace(bareOne, string.Empty), t.Title, strict: false) > 0).ToList() is [var oneTask] ? oneTask : null);
            if (await EntriesNamedAsync(Regex.Replace(bareOne, @"^(?:the|my|our)\s+", string.Empty, Loose), ct).ConfigureAwait(false) is not [var only, ..]) only = null;
            if (only is null && task is null || !ids.Add(only is null ? "task" + task!.Id : "entry" + only.Id)) return [(kind, text)];
        }

        // "move the dentist to 11 and the group meeting to 4 pm": the first has an hour of its own already
        return [.. objects.Select(o => (kind, two.Groups["lead"].Value + o + (OwnTarget.IsMatch(o) ? string.Empty : Regex.Replace(two.Groups["tail"].Value, @"^\s+both\b", string.Empty, Loose))))];
    }

    private static readonly Regex InItsPlace = new(@"^(?:就|那就)?(?:换成|改成|改为|换为|改)(?=\S{2})(?![到\d一二两三四五六七八九十上下早晚中周星礼今明后])|^(?:do|make\s+it|put)\s+(?=[a-z]{4})(?=.*\binstead\b)", Loose);
    private static readonly Regex ToHalfDay = new(@"(?:改|挪|移|调|换)(?:到|成)?(?:早上|上午|中午|下午|傍晚|晚上)(?:去)?(?:吧|了)?$|\bto\s+(?:the\s+)?(?:morning|afternoon|evening)\W*$", Loose);
    private static readonly Regex OwnTarget = new(@"\s+(?:to|until|till|by)\s+(?:the\s+)?(?:\d|half\b|quarter\b|noon|midnight|mon|tue|wed|thu|fri|sat|sun|today|tomorrow|tonight|next\s|this\s|jan|feb|mar|apr|may\s+\d|jun|jul|aug|sep|oct|nov|dec|\w+\s+o['’]?clock).*$|(?:改|挪|移|推[迟后到]|调|换)(?:到|成)?\s*(?:[\d一二两三四五六七八九十]|周|星期|礼拜|今|明|后天|下|上午|早上|晚上|中午).*$", Loose);

    /// <summary>The entries from now on that have this name, the nearest first.</summary>
    private async Task<List<ScheduleBlock>> EntriesNamedAsync(string thing, CancellationToken ct)
    {
        if (thing.Trim().Length < 2) return [];
        var now = FrameClock();
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var there = (await Schedule.ListRangeAsync(Iso(now), Iso(now.AddDays(120)), ct).ConfigureAwait(false))
            .Where(b => NamesTitle(thing.Trim(), PlannerTools.Shown(b)) && (b.Date != Iso(now) || string.IsNullOrEmpty(b.End) || string.CompareOrdinal(b.End, now.ToString("HH:mm", CultureInfo.InvariantCulture)) > 0))
            .OrderBy(b => b.Date, StringComparer.Ordinal).ThenBy(b => b.Start, StringComparer.Ordinal).ToList();
        // "group meeting" is not "Meeting with Miro", which has a word of it: the whole name goes first, then the name that has all that was said
        return there.Where(b => SaidWhole(thing, PlannerTools.Shown(b))).ToList() is { Count: > 0 } whole ? whole
            : there.Where(b => SaidWhole(PlannerTools.Shown(b), thing)).ToList() is { Count: > 0 } within ? within : there;
    }

    /// <summary>The sentence with the time in it that it only says by another thing, and a line that says so; the sentence as it is when it is not one of those.</summary>
    private async Task<(string Message, string? Note)> PlainlyAsync(string message, CancellationToken ct)
    {
        if (message.Length > 160 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || WorkNow.BringsText(message) || PartOfText.IsMatch(message)) return (message, null);
        if (WhyBehind.Match(message) is { Success: true, Index: > 8 } why) message = message[..why.Index];   // "…be an hour later? I've got something at 3"
        if (await ThatOneAsync(message, ct).ConfigureAwait(false) is { } that) return (that, null);
        if (await NotThisButThatAsync(message, ct).ConfigureAwait(false) is { } right) return (right, null);
        if (CouldGo.Match(message) is { Success: true } could && SaysWhen(could.Groups["rest"].Value)) message = $"move the {could.Groups["x"].Value} {could.Groups["rest"].Value}";
        if (await AsOrderAsync(message, ct).ConfigureAwait(false) is { } order) return (order, null);
        if (await OffThenOnAsync(message, ct).ConfigureAwait(false) is { } on) return (on, null);
        if (await BesideAsync(message, ct).ConfigureAwait(false) is { } moved) return (moved, null);
        if (await OldAndNewAsync(message, ct).ConfigureAwait(false) is { } now) return (now, null);
        if ((await AfterItAsync(message, ct).ConfigureAwait(false) ?? await BeforeItAsync(message, ct).ConfigureAwait(false)) is not { } beside) return (message, null);
        _besideTurn = _turnNo;
        return beside;
    }

    private const string Bit = @"[^，,。；;！？!?\n]", BitEn = @"[^,.;!?\n]";

    private static readonly Regex BesideZh = new(@"^(?:(?:请|麻烦你?|帮我|能不能|可以|顺便)\s*)*(?:把|将)?(?<what>" + Bit + @"{1,24}?)(?<verb>改|挪|移|调|换|放|安?排)(?:到|在|去)\s*(?<thing>" + Bit + @"{2,20}?)(?:结束)?的?(?:(?<after>后面|之后|以后|后头|后边)|前面|之前|以前|前头|前边)(?:去|吧|了|进行)*\W*$", Loose),
        BesideEn = new(@"^(?:(?:please|can\s+you|could\s+you|also|then)\s+)*(?<verb>move|shift|push|bring|reschedule|put|schedule)\s+(?:the\s+|my\s+|our\s+)?(?<what>" + BitEn + @"{2,50}?)\s+(?:to\s+)?(?:(?:be|right|just|straight|directly|immediately)\s+)*(?:(?<after>after)|before)\s+(?:the\s+|my\s+|our\s+)?(?<thing>" + BitEn + @"{2,40}?)\W*$", Loose);

    /// <summary>「把和组长对进度挪到小组会后面」, "put the meeting with Miro right after the group meeting": the same with the day and the hour in it.</summary>
    private async Task<string?> BesideAsync(string message, CancellationToken ct)
    {
        if ((BesideZh.Match(message) is { Success: true } zh ? zh : BesideEn.Match(message)) is not { Success: true } m || AsksByForm(AskedPolitely.Replace(message, string.Empty))) return null;
        var (what, thing, english) = (m.Groups["what"].Value.Trim(), m.Groups["thing"].Value.Trim(), !message.Any(SearchTerms.IsCjk));
        if (SaysWhen(thing) || HourSaid.IsMatch(thing) || await EntriesNamedAsync(thing, ct).ConfigureAwait(false) is not [{ Start.Length: > 0 } other] ) return null;
        var own = await EntriesNamedAsync(what, ct).ConfigureAwait(false);
        var newOne = own.Count == 0 && Regex.IsMatch(m.Groups["verb"].Value, "^(?:放|安?排|put|schedule)$", Loose);
        if (own.Count > 1 || own.Count == 0 && !newOne || own is [var same] && same.Id == other.Id) return null;
        var length = own is [{ Start.Length: > 0, End.Length: > 0 } b] ? Clock(b.End!) - Clock(b.Start!) : TimeSpan.FromHours(1);
        var start = m.Groups["after"].Success ? other.End is { Length: > 0 } end ? Clock(end) : Clock(other.Start!) + TimeSpan.FromHours(1) : Clock(other.Start!) - length;
        if (start < TimeSpan.Zero || start >= TimeSpan.FromHours(24)) return null;
        var (day, at) = (DateTime.Parse(other.Date, CultureInfo.InvariantCulture), start.ToString(@"hh\:mm", CultureInfo.InvariantCulture));
        return english ? $"{(newOne ? "add" : "move")} {what} {(newOne ? "on" : "to")} {day.ToString("d MMMM", CultureInfo.InvariantCulture)} at {at}"
            : newOne ? $"加一个{day.Month}月{day.Day}日{at}的{what}" : $"把{what}改到{day.Month}月{day.Day}日{at}";
    }

    private static readonly Regex OldNewZh = new(@"^(?<thing>" + Bit + @"{2,24}?)(?:本来|原来|原本|原定|之前|以前)(?:说|定|安排)?好?的?(?:是|在)?(?<old>" + Bit + @"{2,16}?)[，,；;。\s]+(?<rest>\S[^\n]{1,60})$", Loose),
        OldNewEn = new(@"^(?:the\s+|my\s+|our\s+)?(?<thing>" + BitEn + @"{2,40}?)\s+(?:was|used\s+to\s+be)\s+(?:originally\s+|supposed\s+to\s+be\s+)?(?<old>(?:on|at|from)\s+" + BitEn + @"{1,30}?)(?:,?\s*\b(?:but|and)\s+|[,.;]\s*)(?<rest>\S[^\n]{2,80})$", Loose),
        FromOldTo = new(@"^(?<lead>.*?\b(?:move|change|push|shift|switch|reschedule|bring|delay|postpone)\s+(?:the\s+|my\s+|our\s+)?(?<thing>(?:(?!\bto\b)[^,.;?!\n]){2,40}?))\s+from\s+(?<a>(?:1[0-2]|[1-9])(?::[0-5]\d)?(?:\s*[ap]\.?m\b\.?)?)\s+to\s+(?<b>\d[^,;?!\n]*)$", Loose),
        NowSaysIt = new(@"现在|改|后来|变|说|通知|要|\b(?:now|says?|said|moved|changed|wants?|make|start\w*|new)\b", Loose);

    /// <summary>「羽毛球本来七点，现在教练说六点半到」, "badminton was at 7 but the coach now says 6:30": the entry has the old hour, so the other is the new one.</summary>
    private async Task<string?> OldAndNewAsync(string message, CancellationToken ct)
    {
        // "move the group meeting from 3 to 5": it starts at 3, so 5 is its new hour; one that does not start then is to be from 3 to 5
        if (FromOldTo.Match(message) is { Success: true } both && (await EntriesNamedAsync(both.Groups["thing"].Value, ct).ConfigureAwait(false)).Any(b => StartsAt(b, both.Groups["a"].Value, true)))
            return $"{both.Groups["lead"].Value} to {both.Groups["b"].Value}";
        if ((OldNewZh.Match(message) is { Success: true } zh ? zh : OldNewEn.Match(message)) is not { Success: true } m || AsksByForm(message)) return null;
        var (thing, old, rest, english) = (m.Groups["thing"].Value.Trim(), m.Groups["old"].Value, m.Groups["rest"].Value, !message.Any(SearchTerms.IsCjk));
        var today = FrameClock().Date;
        if (!NowSaysIt.IsMatch(rest) || HourSaid.Matches(rest) is not { Count: <= 1 } hours || ImageEvents.DatesIn(rest, today) is not { Count: <= 1 } days || hours.Count + days.Count == 0) return null;
        var (oldDay, oldHour) = (ImageEvents.DatesIn(old, today).Select(d => (DateTime?)d.Date.Date).FirstOrDefault(), HourSaid.Match(old) is { Success: true } h ? h.Value.Trim() : null);
        if (oldDay is null && oldHour is null) return null;
        if ((await EntriesNamedAsync(thing, ct).ConfigureAwait(false)).Where(b => (oldDay is null || b.Date == oldDay.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) && (oldHour is null || StartsAt(b, oldHour, english))).ToList() is not [_]) return null;
        var to = (days.Count > 0 ? days[0].Text : string.Empty) + (days.Count > 0 && hours.Count > 0 && english ? " at " : string.Empty) + (hours.Count > 0 ? hours[0].Value.Trim() : string.Empty);
        return english ? $"move {thing} to {to}" : $"把{thing}改到{to}";
    }

    /// <summary>"Could the group meeting go to Thursday?" asks for it, as "move the group meeting to Thursday" does.</summary>
    private static readonly Regex CouldGo = new(@"^\s*(?:(?:and|so|then|also|hey|hi|well)[,\s]+)*(?:can|could|may|would)\s+(?:the|my|our)\s+(?<x>[^,.;:?!\n]{2,40}?)\s+(?:be\s+(?:moved|pushed|shifted|changed|rescheduled)|go|move)\s+(?<rest>(?:to|till|until|back|forward|by)\s+[^?\n]{2,40}?)(?:\s+(?:instead|please))*\s*\?*\s*$", Loose);

    private static readonly Regex WhyBehind = new(@"(?<=[?？.!！。，,])\s*(?:(?:(?:because|as|since|but)\s+)?(?:I|we)(?:['’]ve|\s+have)?\s*(?:also\s+)?(?:got\s+|have\s+)?(?:something|stuff|things|plans|another\s+thing)(?:\s+(?:else|on|to\s+do))?(?:\s+(?:at|from|until|till|around|then|on|before|after)\b[^,.;?!]*)?|(?:因为)?我[^，,。？?！!]{0,8}(?:还|也)?有(?:点|别的|其他)?(?:的)?事(?:情)?)\s*[.!。！]*\s*$", Loose),
        RightNotZh = new(@"(?<x>" + Bit + @"{1,20}?)(?:应该|其实|的时间|时间)?(?:是|在|改成了?|改到了?)(?<a>[^，,。；;不是]{1,12}?)(?:[，,]\s*)?(?:而)?不(?:再)?是(?<b>" + Bit + @"{1,12}?)(?:了|哈|啊)?[。！!\s]*$|(?<x>" + Bit + @"{1,20}?)(?:的时间|时间)?不是(?:在)?(?<b>[^，,。；;是]{1,12}?)(?:[，,]\s*)?(?:而)?(?:应该)?是(?<a>" + Bit + @"{1,12}?)[。！!\s]*$", Loose),
        RightNotEn = new(@"(?:\bthe\s+|\bmy\s+|\bour\s+)?(?<x>\b" + BitEn + @"{2,40}?)\s+(?:is|starts|begins|was|should\s+be)\s+(?:actually\s+|really\s+|now\s+)?(?:at\s+|on\s+)?(?<a>" + BitEn + @"{1,24}?)\s*,?\s+(?:and\s+)?not\s+(?:at\s+|on\s+)?(?<b>" + BitEn + @"{1,24}?)[.!\s]*$", Loose);

    /// <summary>「我记错了，牙医是四点不是三点」, "the dentist is at 4 not 3": the entry has the hour (or the day) that is wrong, so the other one is right.</summary>
    private async Task<string?> NotThisButThatAsync(string message, CancellationToken ct)
    {
        if (message.Length > 100 || AsksByForm(message) || CurrentFrame is { Waiting: not "none" }) return null;
        var (english, today) = (!message.Any(SearchTerms.IsCjk), FrameClock().Date);
        if ((english ? RightNotEn : RightNotZh).Match(message) is not { Success: true } m) return null;
        var (a, b) = (m.Groups["a"].Value.Trim(), m.Groups["b"].Value.Trim());
        if (ContentOf(HourSaid.Replace((english ? "at " : string.Empty) + a, " ")).Length > 2 || ContentOf(HourSaid.Replace((english ? "at " : string.Empty) + b, " ")).Length > 2) return null;
        var (hour, old) = (HourSaid.Match((english ? "at " : string.Empty) + a), HourSaid.Match((english ? "at " : string.Empty) + b));
        var (day, oldDay) = (ImageEvents.DatesIn(a, today), ImageEvents.DatesIn(b, today));
        if (!(hour.Success && old.Success) && !(day.Count == 1 && oldDay.Count == 1)) return null;
        var words = IntentFrame.WithoutDatesAndTimes(m.Groups["x"].Value);
        var fit = (await Schedule.ListRangeAsync(today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), today.AddDays(120).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false))
            .Select(e => (Entry: e, Fit: NamedIn(words, PlannerTools.TitleAndPlace(e.Title ?? string.Empty, e.Place).Title, strict: false)))
            .Where(e => e.Fit > 0 && (old.Success ? StartsAt(e.Entry, old.Value.Trim(), english) : e.Entry.Date == oldDay[0].Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).ToList();
        if (fit.Count == 0 || fit.Where(e => e.Fit == fit.Max(o => o.Fit)).Select(e => e.Entry).ToList() is not [var its]) return null;
        var (title, on) = (PlannerTools.TitleAndPlace(its.Title ?? string.Empty, its.Place).Title, DateTime.Parse(its.Date, CultureInfo.InvariantCulture));
        if (!hour.Success) return english ? $"move {title} to {day[0].Text}" : $"把{title}改到{day[0].Text}";
        var at = hour.Value.Trim();
        if (!IntentFrame.SaysHalfOfDay(at) && IntentFrame.LikeBefore(at, its.Start, english) is { } like) at = Plainly(TimeOnly.Parse(like.Start, CultureInfo.InvariantCulture), english);
        return english ? $"move {title} on {DayText(on, true)} to {at}" : $"把{DayText(on, false)}的{title}改到{at}";
    }

    /// <summary>The entry begins at the hour said, the half of the day only when it is said.</summary>
    private static bool StartsAt(ScheduleBlock b, string hour, bool english) =>
        b.Start is { Length: > 0 } start && (IntentFrame.SaysHalfOfDay(hour) || Regex.IsMatch(hour, @"^(?:1[3-9]|2[0-3])[:：点]")
            ? ImageEvents.TimeOf(hour)?.Start == start
            : new[] { "上午", "下午", "晚上", "凌晨", "中午" }.Any(half => IntentFrame.WithHalf(hour, half, english, true)?.Start == start));

    private static readonly Regex AfterZh = new(@"^等?(?:(?:[看上开吃做打考见练跑聊谈听搞弄]|参加)完(?<thing>" + Bit + @"{1,16}?)(?:之后|以后|后)?|(?<thing>" + Bit + @"{2,16}?)(?:结束|下课|散会|散场)?(?:之后|以后|(?<=结束|下课|散会|散场)后?|后(?=[，,\s再就我去]))|(?<thing>" + Bit + @"{2,16}?)完(?:了|事)?)"
            + @"(?=[，,\s再就我去还跟和与要得想先给到找见吃买打看做写回拿取陪约顺咱]|大家(?=一起|去|要|再)|一起|一块|好好|开始|不如|别忘|(?<=后)(?:(?:大概|大约|差不多)?(?:上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})[点:：]))[，,\s]*(?:我们?|咱们?)?(?:再|就|还要|还得|要|得|想|顺便|然后|准备|打算|不如|别忘了?|记得)*\s*(?<rest>\S[^\n]{1,60})$", Loose),
        AfterEn = new(@"^(?:(?:so|and|then|ok(?:ay)?)[,\s]+)*(?:right\s+|straight\s+|just\s+)?(?:after|once)\s+(?:the\s+|my\s+|our\s+)?(?<thing>" + BitEn + @"{2,40}?)(?:\s+(?:is\s+(?:over|done|finished)|ends|finishes))?(?:,\s*|\s+(?=I\b|we\b|let['’]?s\b))(?<rest>\S[^\n]{2,80})$"
            + @"|^(?<rest>" + BitEn + @"{3,60}?)\s+(?:right\s+|straight\s+|just\s+)?after\s+(?:(?<the>the|my|our)\s+)?(?<thing>" + BitEn + @"{2,40}?)(?:,\s*(?<more>[^\n]{1,30}))?\W*$", Loose),
        AboutHour = new(@"[，,\s]*(?:大概|大约|差不多|约|\b(?:at|around|about|roughly|say|maybe|probably))\s*$", Loose),
        GoingTo = new(@"^(?:(?:I|we)(?:['’]m(?=\s+[a-z]{3,}ing\b)|\s+am(?=\s+[a-z]{3,}ing\b)|['’]ll|\s+will|['’]m\s+going\s+to|\s+am\s+going\s+to|\s+are\s+going\s+to|\s+(?:need|have|want|plan)\s+to|['’]d\s+like\s+to)|let['’]?s|also|then)\s+", Loose);

    /// <summary>「看完牙医再去买本书，大概五点」, "after the dentist I'll pick up a book, around 5": on that day, not before the other thing ends.</summary>
    private async Task<(string Message, string? Note)?> AfterItAsync(string message, CancellationToken ct)
    {
        (message, var later) = LaterThanIt(message);
        message = await CommaAfterNameAsync(message, !message.Any(SearchTerms.IsCjk), ct).ConfigureAwait(false);
        if ((AfterZh.Match(message) is { Success: true } zh ? zh : AfterEn.Match(message)) is not { Success: true } m || AsksByForm(message) || WorkNow.WantsText(message) || WorkNow.AsksForIt(message) || OnlyPast(message)) return null;
        var (thing, rest, english) = (m.Groups["thing"].Value.Trim(), (m.Groups["rest"].Value + (m.Groups["more"].Success ? ", " + m.Groups["more"].Value : string.Empty)).Trim(), !message.Any(SearchTerms.IsCjk));
        // "the day after tomorrow", "the evening after the midterm": a day of its own
        if (Regex.IsMatch(m.Groups["rest"].Value, @"\b(?:days?|mornings?|afternoons?|evenings?|nights?|weeks?|weekends?|months?)$", Loose)) return null;
        if (BfNoDeed.IsMatch(rest) || SaysDay(rest) || HourSaid.IsMatch(thing) || Regex.IsMatch(thing, "[把将前先得]|\\bbefore\\b", Loose) || ChangesSomething(rest) && !PutsIn.IsMatch(rest)) return null;
        // 「下周一补课完了去还书」, "after stats on Monday I'm grabbing lunch": the day said there is the day of both
        var on = ImageEvents.DatesIn(thing, FrameClock().Date);
        if (on.Count > 1 || SaysDay(thing) && on.Count == 0) return null;
        var called = on.Count == 0 ? thing : IntentFrame.WithoutDatesAndTimes(thing).Trim();
        if (ContentOf(called).Length == 0) return null;   // 「圣诞节后去理发」, "see the lecturer after new year": not on that day
        if ((await BesideNamedAsync(called, ct).ConfigureAwait(false)).FirstOrDefault(b => (on.Count == 0 || b.Date == on[0].Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) && (!english || m.Groups["the"].Success || message.TrimStart().StartsWith("after", StringComparison.OrdinalIgnoreCase) || message.Contains("once ", StringComparison.OrdinalIgnoreCase) || SaidWhole(called, PlannerTools.Shown(b)))) is not { Start.Length: > 0 } other)
            return on.Count == 0 || ContentOf(rest).Length < 2 ? null : (english ? $"{GoingTo.Replace(rest, string.Empty).Trim(' ', '.', '!')} on {on[0].Date.ToString("d MMMM", CultureInfo.InvariantCulture)}" : $"{on[0].Date.Month}月{on[0].Date.Day}日{rest}", null);
        var end = other.End is { Length: > 0 } e ? e : other.Start!;
        // the half of the day is known: 「看完牙医去取快递」 was asked whether 10:30 is in the morning (12-25)
        var at = TimeOnly.TryParse(end, CultureInfo.InvariantCulture, DateTimeStyles.None, out var over) ? Plainly(over.ToTimeSpan().TotalMinutes + later < 24 * 60 ? over.AddMinutes(later) : over, english) : end;
        if (HourSaid.Matches(rest) is { Count: > 0 } hours)
        {
            if (hours.Count > 1) return null;
            var said = hours[0].Value.Trim();
            var may = IntentFrame.SaysHalfOfDay(said) ? [ImageEvents.TimeOf(said)?.Start] : new[] { "上午", "下午", "晚上" }.Select(half => IntentFrame.WithHalf(said, half, english, true)?.Start).ToArray();
            if (may.Where(t => t is not null && string.CompareOrdinal(t, other.Start) >= 0).Order(StringComparer.Ordinal).FirstOrDefault() is not { } fits) return null;
            at = Plainly(TimeOnly.Parse(fits, CultureInfo.InvariantCulture), english);
            rest = (AboutHour.Replace(rest[..hours[0].Index], string.Empty) + " " + Regex.Replace(rest[(hours[0].Index + hours[0].Length)..], @"^\s*(?:左右|前后|的时候|or\s+so)", string.Empty, Loose)).Trim(' ', '，', ',', '。', '.', '！', '!');
        }

        rest = GoingTo.Replace(rest, string.Empty).Trim(' ', '，', ',', '。', '.', '！', '!');
        // 「小组会结束以后跟导师见面半小时」
        if (LongAtEnd.Match(rest) is { Success: true } takes && RelativeDates.LongIn(takes.Groups["n"].Value) is > 0 and <= 600 and var long_ && TimeOnly.TryParse(ImageEvents.TimeOf(at)?.Start ?? at, CultureInfo.InvariantCulture, out var from) && from.ToTimeSpan().TotalMinutes + long_ < 24 * 60)
            (at, rest) = (Plainly(from, english) + (english ? " to " : "到") + Plainly(from.AddMinutes(long_), english), rest[..takes.Index].TrimEnd());
        if (ContentOf(rest).Length < 2) return null;
        var day = DateTime.Parse(other.Date, CultureInfo.InvariantCulture);
        return (english ? $"{rest} on {day.ToString("d MMMM", CultureInfo.InvariantCulture)} at {at}" : $"{day.Month}月{day.Day}日{at}{rest}", FrameMessages.T209(PlannerTools.Shown(other), end));
    }
}

public static partial class FrameMessages
{
    /// <summary>12-24: several things were changed by one sentence.</summary>
    public static string T208() => PromptLanguage.A($"哪一件改错了，就点它卡片上的「{InterfaceNames.UndoOne}」。", $"If one of them is wrong, press \"{InterfaceNames.UndoOne}\" on its card.", $"Jika ada yang tersilap, klik \"{InterfaceNames.UndoOne}\" pada kadnya.");

    /// <summary>12-24: when it is was said by another thing.</summary>
    public static string T209(string title, string end) => PromptLanguage.A($"「{Bare(title)}」{end} 结束，这一条按接在它后面算。", $"\"{Bare(title)}\" ends at {end}, so this one was put after it.", $"\"{Bare(title)}\" tamat pada pukul {end}, jadi entri ini diletakkan selepasnya.");
}
