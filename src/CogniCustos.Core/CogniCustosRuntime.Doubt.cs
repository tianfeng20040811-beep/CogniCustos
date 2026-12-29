using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-26: what was said has to come back in the answer. The rules answer a sentence they know half of as surely as one they know whole ("movie night friday, start 9pm ends around 11.30" was asked
/// "What time?"), and a reading that did not pass the checks went the old way, where nobody sees the talk ("Which day is 'scrap the haircut idea'?"). Of 68 wrong answers to two sets of talks nobody had
/// seen, more than half were of these two kinds. So an answer that leaves an hour, a day or a name of the sentence unused, or that asks for what was said, is looked at once more with the meaning a
/// model reads; the one that uses more of what was said is given. What was written into the calendar already is never taken back here, and what comes from the second look is shown, not written.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    // the reading of this turn that did not pass the checks; a turn is looked at twice at most; the checks that only ask whether a reading may be trusted are left out for a second look
    private Meaning? _notUsed, _readSoft;
    private bool _noSecondLook, _soft, _forShow, _secondLook, _readHere, _meantHere;

    /// <summary>The program's own rules only: for the self-tests that hold what one step does.</summary>
    public bool LooksTwice { get; set; } = true;

    /// <summary>What the rules put down, ask back about or only show by themselves is read by the model as well.</summary>
    public bool LooksAtRulesAlone { get; set; } = true;

    private sealed record Doubt(int Weight, string Why);

    // the reading that the second look made by itself

    private const string KeptAndNotAnswered = "the rules kept it, and none of them answered";

    // the cards an answer has put down that is being looked at again: "they're starting" is no name the student knows (12-27)
    private HashSet<string> _notShownYet = [];

    private async Task<ChatReply?> SecondLookAsync(string typed, string said, ChatReply reply, object?[] stood, HashSet<string> waited, ChatTurn? turn, CancellationToken ct)
    {
        if (!LooksTwice || _noSecondLook || _ownHead is not null || _evQuestion == _sentenceFrom && _evQuestion > 0 || _cardWaitsAgain == _turnNo || _atOnce.Count > 0 || !CanUnderstand || typed.Length > 260 || typed.Contains('\n')) return null;
        // the answer is compared with the program's own sentences: they must be in the language of the talk, not in the one of the window (12-27: "I could not follow that" to an English
        // sentence was not known again under a Chinese window, and the sentence was not looked at once more)
        var tongue = InWhatTongue(OwnTongue(said));
        using var inItsTongue = PromptLanguage.AnswerIn(AnswerLanguage.Of(tongue), tongue);
        if (await DoubtAsync(said, reply, waited, ct).ConfigureAwait(false) is not { } first) return null;
        if (OqStays(said, reply) is { } openStill) { NoteMeant("the program's own question stays: " + openStill); return null; }   // OwnQuestions.cs
        NoteMeant($"a second look ({first.Weight}): {first.Why}");
        var turns = TurnsSoFar();
        var firstCards = Gate.Pending().Select(p => p.Id).Where(id => !waited.Contains(id)).ToList();
        var newTitles = Gate.Pending().Where(p => !waited.Contains(p.Id)).SelectMany(p => p.Changes).Select(c => Field(c.Payload, "title") ?? string.Empty).Append(CurrentFrame is { Waiting: not "none", StagedIds.Count: 0 } asked0 ? asked0.Title : string.Empty).Where(t => t.Length > 0).ToList();
        var firstWhen = first.Why == NewAlone ? PutDownWhen(waited) : string.Empty;
        var asksName = CurrentFrame is { Waiting: "title" } unnamed0 && unnamed0.LastUsed >= FrameClock().AddSeconds(-1) && _dayBefore is ({ Free: true }, var freeAsked0) && _turnNo - freeAsked0 <= 2 && SaysOnlyWhen(said);
        var ownStand = StandsAt();
        // what the first reading changed in a card that waits is taken back while the sentence is read once more, and put there again when that one stays
        var afterFirst = Gate.Pending().ToList();
        CardsLike(_cardsThen);
        BackTo(stood);
        MeantTurn? meant;
        _readSoft = null;
        _turnNo++;
        _notShownYet = [.. firstCards];
        try
        {
            // both things are named in full, in a form that is answered from their hours: the sentence is its own reading, and no model is asked
            meant = await SoftReadingAsync(typed, _notUsed ?? (first.Why == OnlyTheirOrder ? new Meaning(MeaningReader.Ask, string.Empty, [typed.Trim()]) : null), ct).ConfigureAwait(false);
            // neither is trusted: the answer of the rules is doubted, and the reading failed only where the check asks whether it may be believed. Thrown away, the doubted answer was given all the same
            // (12-27: 14 turns of the 16 sets that are asked with the right readings). So it is carried out for the student to see, a card or a change that waits, and nothing is written
            // the same where the rules went first and the reading was made only now: it is the one reading there is ("said come at quarter to twelve", and the rules had put down "they're running behind")
            // a question that the program answers by itself is asked all the same: it writes nothing, and a model was left to answer in its place
            if (meant is null && first.Weight >= 3 && (_notUsed ?? _readSoft) is { Kind: MeaningReader.Order or MeaningReader.Ask } unused
                && (unused.Kind == MeaningReader.Order || !reply.ByProgram && unused.Say is [{ } asked9] && (AskForm.Knows(asked9) || DxAsksOf(asked9, await NamesThereAsync(ct).ConfigureAwait(false)))))
            {
                _forShow = true;
                try { meant = await SoftReadingAsync(typed, unused, ct).ConfigureAwait(false); }
                finally { _forShow = false; }
            }
        }
        finally { (_turnNo, _notShownYet) = (_turnNo - 1, []); }
        // "ok 4pm", right after "am i free on monday": the program asks what it is to be called. A reading that moves something nobody spoke of is no answer to that (12-27)
        if (asksName && meant is { Read: { Kind: MeaningReader.Order, Say: { Count: > 0 } moves } } && moves.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is not ("add" or "task" or null)) && !SaidJustBefore(moves[0]))
        {
            NoteMeant("the rules ask what it is to be called, and that stays");
            CardsAsFirst(afterFirst);
            BackTo(ownStand);
            return null;
        }

        // two entries fit, and the talk was just about one of them: a reading that takes the other is a guess (12-29, OwnQuestions.cs)
        if (_oqOnly.Count > 0 && meant is { Read: { Kind: MeaningReader.Order, Say: { Count: > 0 } taken } } && !taken.Any(s => _oqOnly.Any(p => s.Contains(p, StringComparison.OrdinalIgnoreCase))))
        {
            NoteMeant("the program's own question stays: the reading takes another one than the talk was about");
            CardsAsFirst(afterFirst);
            BackTo(ownStand);
            return null;
        }

        // half of what was said is an order, and the rules answered the question alone: a day that is in no part of the answer does not bring that answer back
        if (first.Why == ListAlone && meant is { Read: { Kind: MeaningReader.Order, Say.Count: > 1 } half9 } && half9.Say.Any(AsksPlainly) && !half9.Say.All(AsksPlainly)) first = first with { Weight = 3 };
        if (first.Why is NewAlone or ListAlone or ToldAlone or ToldUnasked && !(_arFirst > 0 && _arFirst == _sentenceFrom) && await StaysWithRulesAsync(first.Why, meant, said, newTitles, ct, reply.Answer).ConfigureAwait(false))
        {
            NoteMeant("the rules' own answer stays");
            CardsAsFirst(afterFirst);
            BackTo(ownStand);
            return null;
        }

        // "ill email them can you write it asking for friday afternoon instead": the rules kept it, and a model wrote about the coach that was asked about just before. The reading says what the mail is about (12-27)
        var itsText = meant is { Read: { Kind: MeaningReader.Text, Say: [{ Length: > 12 }, ..] } } && first.Why == KeptAndNotAnswered;
        // 「收到的邮件能自动帮我记考试时间吗」: the reader named the page, and the model of 2B had answered by itself that the program cannot do it (12-28)
        var itsPage = meant is { Read: { Kind: MeaningReader.App, Lean: { Length: > 5 } page9 } } && page9.StartsWith("page:", StringComparison.Ordinal) && page9 != "page:none" && !reply.ByProgram && first.Why == KeptAndNotAnswered;
        if (meant is null || meant.Read.Kind is not (MeaningReader.Order or MeaningReader.Ask) && !itsText && !itsPage && first.Why != NewAlone && (first.Weight < 3 || !reply.ByProgram))
        {
            if (meant is null && await RatherTalkAsync(first, typed, firstCards, turns.Before, turn, ct).ConfigureAwait(false) is { } talked) return talked;
            CardsAsFirst(afterFirst);
            BackTo(ownStand);
            // "i mean as a to do, not now": talk, and that nothing in the calendar changed is no answer to it
            return meant?.Read.Kind == MeaningReader.Chat && !reply.ByProgram && reply.Answer.IndexOf(FrameMessages.T43(), StringComparison.Ordinal) is > 0 and var note ? reply with { Answer = reply.Answer[..note].TrimEnd() } : null;
        }

        TakeBackCards(firstCards);
        TakeBackTurns(turns.Before);
        ChatReply? second;
        Doubt? left;
        _secondLook = true;
        // "put a nap in friday 2pm to 4", while another thing is asked about: it is put down, and the question stays open (12-27)
        var aside = AboutAnother(meant.Read, typed) ? _frame : null;
        if (aside is not null) { NoteMeant("about another thing than the one asked about"); _frame = null; }
        try
        {
            second = await CarryOutAsync(meant, typed, turn, ct).ConfigureAwait(false);
            left = second is null ? new Doubt(9, "nothing came of it") : await DoubtAsync(said, second, waited, ct).ConfigureAwait(false);
        }
        finally
        {
            _secondLook = false;
            if (aside is not null && _frame is null or { Waiting: "none", StagedIds.Count: 0 }) { _frame = aside; aside!.LastUsed = FrameClock(); }
        }

        // a plain question answered from the calendar: the hours beside it ("my train goes at half past 7, can i stay till the end of the run?") need not stand in the answer
        if (NwReader && second is { ByProgram: true } && first.Why is ListAlone or ToldUnasked or NewAlone && meant.Read is { Kind: MeaningReader.Ask, Say: [{ } plain9] } && !NotFoundSaid.IsMatch(second.Answer) && NwAsksMore(plain9, said, [.. await NamesThereAsync(ct).ConfigureAwait(false)])) left = null;
        // both have put something new down: of the reader's only its name is taken, never another day or hour than the words gave the rules
        var otherWhen = first.Why == NewAlone && meant.Read.Kind == MeaningReader.Order && meant.Read.Say.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "add" or "task" or null) && PutDownWhen(waited) != firstWhen;
        if (otherWhen) left = new Doubt(9, $"another day or hour: {firstWhen} / {PutDownWhen(waited)}");
        // a sentence in Malay that the rules had put down with its day and its hour: the reader was never taught Malay names ("Jumpa penyelia" came back as "jumpa", 12-29)
        else if (first.Why == NewAlone && meant.Read.Kind == MeaningReader.Order && firstWhen.Contains(':') && AnswerLanguage.IsMalaySaid(typed)) left = new Doubt(9, "Malay, and the rules had all of it");
        // the rules had put it down whole, and the reading only leads to a question back ("flight is at 8.15", after "bus to the airport 3 jan 5.30am": a card before, "8:15 in the morning or the afternoon?" now)
        if (left is not { Weight: 9 } && firstCards.Count > 0 && first.Why.EndsWith("by the rules alone", StringComparison.Ordinal) && !Gate.Pending().Any(p => !waited.Contains(p.Id)) && CurrentFrame is { Waiting: "ampm" or "time" or "date" } back && back.LastUsed >= FrameClock().AddSeconds(-1))
            left = new Doubt(9, "it only asks back");
        // both have put it down on the same day at the same hour, and only the rules have its end ("keep 2 hours for it on sunday from 9am")
        if (left is not { Weight: 9 } && firstCards.Count > 0 && second is not null && first.Why.EndsWith("by the rules alone", StringComparison.Ordinal) && !GuessesEnd.IsMatch(reply.Answer) && GuessesEnd.IsMatch(second.Answer))
            left = new Doubt(9, "it lost the end");
        // 「垃圾邮件太多能挡一下不」: it was asked, and the reader names the page with no doubt; neither page was given, for no rule saw the question (12-28)
        if (NwReader && left is { Weight: 3 } && left.Why.StartsWith("a page of the guide nobody asked for", StringComparison.Ordinal) && meant.Read is { Kind: MeaningReader.App, Lean: { Length: > 5 } sure8 } && sure8.StartsWith("page:", StringComparison.Ordinal) && sure8 != "page:none" && _kindSure >= 0.97 && AsksByForm(typed) && !TcToYou.IsMatch(typed)
            && Manual.Topic(sure8[5..], AnswerLanguage.Of(second?.Answer ?? typed) == "zh" ? "zh" : "en") is { } topic8 && (second?.Answer ?? string.Empty).Contains(topic8.Title, StringComparison.OrdinalIgnoreCase)) left = null;
        // written, and no answer came of it that would tell of it: put back as it was, before the first answer is given again
        if (second is null && _atOnce.Count > 0)
        {
            foreach (var id in _atOnce.ToList()) if (Gate.Get(id) is { Status: ProposalStatus.Approved, UndoneAt: null }) Gate.Undo(id);
            _atOnce.Clear();
            NoteMeant("written, and nothing came of it: put back");
        }

        // what was written at once cannot be taken back here: it is given, as the first reading of a sentence is where no rule went before it
        if (second is not null && ((left?.Weight ?? 0) < first.Weight || _atOnce.Count > 0 || first.Why == "the same question twice" && second.Answer.Trim() != reply.Answer.Trim() || first.Why == NewAlone && meant.Read.Kind == MeaningReader.Chat || CountsWhatIsQuoted(reply.Answer, second.Answer)))
        {
            NoteMeant($"the second one is given ({left?.Weight ?? 0}{(_atOnce.Count > 0 ? ", written" : string.Empty)})");
            return second;
        }

        NoteMeant($"the first one stays ({left?.Weight ?? 0}: {left?.Why})");
        var secondCards = Gate.Pending().Select(p => p.Id).Where(id => !waited.Contains(id)).ToList();
        TakeBackCards(secondCards);
        TakeBackTurns(turns.Before);
        BackTo(stood);
        if (await RatherTalkAsync(first, typed, firstCards, turns.Before, turn, ct).ConfigureAwait(false) is { } rather) return rather;
        BackTo(ownStand);
        if (firstCards.Count == 0) CardsAsFirst(afterFirst); else CardsLike(_cardsThen);
        if (firstCards.Count == 0)
        {
            lock (_turns) _turns.AddRange(turns.Mine);
            BackTo(ownStand);
            return null;
        }

        BackTo(stood);
        _noSecondLook = true;
        try { return await ChatReplyWholeAsync(typed, turn, ct).ConfigureAwait(false); }
        finally { _noSecondLook = false; }
    }

    // 「大作业晚交三个小时扣多少」: one answer quotes the rule, and the other quotes the same rule and has counted what it comes to (12-28)
    private static bool CountsWhatIsQuoted(string first, string second)
    {
        var quoted = Regex.Matches(first, "「([^」]{4,})」|\"([^\"]{4,})\"").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToList();
        if (quoted.Count == 0 || second.Length <= first.Length || !quoted.All(q => second.Contains(q, StringComparison.Ordinal))) return false;
        string Own(string s) => Regex.Replace(s, "「[^」]*」|\"[^\"]*\"", " ");
        return !Regex.IsMatch(Own(first), @"\d") && Regex.IsMatch(Own(second), @"\d+(?:\.\d+)?\s*(?:%|分|marks?\b)");
    }

    private static readonly Regex GuessesEnd = new("结束时间是估的|The end time is a guess|Masa tamatnya ialah anggaran", RegexOptions.CultureInvariant);

    // the thing of a plain sentence was named by the student in one of the two sentences before
    private bool SaidJustBefore(string plain)
    {
        var name = Regex.Match(plain, @"^\s*(?:Move|Make|Set\s+the\s+place\s+of|Change)\s+(?<n>.+?)(?:\s+(?:to|on|at|end|start|\d).*)?$|^\s*把(?<n>.+?)(?:的(?:结束|开始)?时间|的地点)?(?:改|推|提|延|挪|缩|移)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Groups["n"].Value.Trim();
        List<string> before;
        lock (_turns) before = _turns.Take(_turnsAtHead).TakeLast(2).Select(t => t.Question).ToList();
        return name.Length > 1 && (before.Any(q => SaidIn(q, name)) || _leanedOn is { } leaned1 && _turnNo - leaned1.Turn <= 2 && leaned1.Name.Equals(name, StringComparison.OrdinalIgnoreCase));   // 「咨询那个可以改下午吗」, then 「就两点」
    }

    /// <summary>
    /// An answer of the rules that is beside the point by its own mark, and no reading to put in its place: a page of the guide nobody asked for ("still an hour"), a question about a "name" that
    /// is the sentence itself ("book can stay" was asked which day "can stay" is, 12-27). The talk stands as it stood before the turn, the sentence is talked about, and nothing is put down or asked.
    /// </summary>
    private async Task<ChatReply?> RatherTalkAsync(Doubt first, string typed, List<string> firstCards, int turnsBefore, ChatTurn? turn, CancellationToken ct)
    {
        if (first.Weight < 3 || !(first.Why.StartsWith("a page of the guide nobody asked for", StringComparison.Ordinal) || first.Why.StartsWith("an odd name", StringComparison.Ordinal) && firstCards.Count == 0)) return null;
        TakeBackCards(firstCards);
        TakeBackTurns(turnsBefore);
        NoteMeant("neither is given: it is talked about, and nothing is put down");
        _secondLook = true;
        try { return await CarryOutAsync(new MeantTurn(new Meaning(MeaningReader.Chat, string.Empty, []), typed, false), typed, turn, ct).ConfigureAwait(false); }
        finally { _secondLook = false; }
    }

    /// <summary>How many turns were kept before this one: what a turn that is taken back has put there goes again.</summary>
    private (int Before, List<(string Question, string Answer, bool Private, bool Unsent, bool FromRead)> Mine) TurnsSoFar()
    {
        lock (_turns) return (_turnsAtHead, _turns.Skip(_turnsAtHead).ToList());
    }

    private int _turnsAtHead;

    // cards of a turn nobody has been shown yet
    private void TakeBackCards(IReadOnlyCollection<string> ids)
    {
        if (ids.Count > 0 && Gate is ApprovalGate gate) gate.Purge(ids);
    }

    /// <summary>The waiting cards before this sentence.</summary>
    private List<Proposal> _cardsThen = [];

    /// <summary>
    /// What the first reading changed in a card that was waiting already is taken back before the second one is carried out: "push coffee with Zoe back half an hour", said while the program asked for the day
    /// of another thing, moved it by an hour (12-27, found by holding every order against every state of a talk).
    /// </summary>
    private void CardsLike(IReadOnlyList<Proposal> then)
    {
        if (Gate is not ApprovalGate gate) return;
        foreach (var card in then)
        {
            if (gate.Get(card.Id) is not { } now) continue;
            if (now is { Status: ProposalStatus.Rejected, UndoneAt: null }) gate.Reopen(card.Id);
            if (now.Status is ProposalStatus.Pending or ProposalStatus.Rejected && (now.Title != card.Title || now.Summary != card.Summary || !now.Changes.SequenceEqual(card.Changes))) gate.Relabel(card.Id, card.Changes, card.Title, card.Summary);
        }
    }

    /// <summary>The first answer stays, and with it what it dropped: 「啊我还没交呢」 was told as "not marked as done", and the card came back while the sentence was read once more and went on waiting (12-28).</summary>
    private void CardsAsFirst(IReadOnlyList<Proposal> afterFirst)
    {
        CardsLike(afterFirst);
        foreach (var gone in _cardsThen.Where(c => afterFirst.All(a => a.Id != c.Id) && Gate.Get(c.Id) is { Status: ProposalStatus.Pending })) Gate.Reject(gone.Id);
    }

    private void TakeBackTurns(int before)
    {
        lock (_turns)
            while (_turns.Count > before) _turns.RemoveAt(_turns.Count - 1);
    }

    /// <summary>
    /// The plain sentences one after the other. One that ends in a question of the program's comes last: "football training thurs 5-7, sunday match at 8am" was asked whether 5 is in the morning, and the
    /// match that came behind it answered with its own "8am" (12-26).
    /// </summary>
    private async Task<ChatReply?> AllOfAsync(IReadOnlyList<string> plain, ChatTurn? turn, CancellationToken ct)
    {
        ChatReply? whole = null;
        var rest = plain.ToList();
        var shown = plain.Where((_, i) => _shownAt.Contains(i)).ToHashSet(StringComparer.Ordinal);
        _shownAt.Clear();
        var later = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < rest.Count; i++)
        {
            var one = rest[i];
            // told by the way, in a reading of several sentences (ToldAside): put under To confirm when it is complete, and not asked about when it is not
            var aside = plain.Count > 1 && _meant is { Read.Kind: MeaningReader.Order, Typed: { } typed0 } && ToldAside(one, typed0) && (whole is not null || rest.Skip(i + 1).Any(x => !ToldAside(x, typed0)));
            if (aside && _meant is { Typed: { } typed1 } && NotTheOnlyOne(one, typed1)) { NoteMeant("only the other one was to be put down, left out: " + one); rest.RemoveAt(i--); continue; }
            var (ahead, turns) = (aside || i + 1 < rest.Count && !later.Contains(one) ? StandsAt() : null, 0);
            var had = ahead is null ? null : Cards();
            lock (_turns) turns = _turns.Count;
            var asWhole = _meant;
            if (asWhole is not null && shown.Contains(one)) _meant = asWhole with { Orders = false };
            if (plain.Count > 1 && (asWhole is { Read.Kind: MeaningReader.Order } && AsksPlainly(one) || asWhole is { Read: { Kind: MeaningReader.Ask, Say.Count: > 1 } })) _meant = asWhole with { Orders = false, Read = asWhole.Read with { Kind = MeaningReader.Ask, Say = [one] } };
            ChatReply reply;
            try { reply = await ChatReplyWholeAsync(one, turn, ct).ConfigureAwait(false); }
            finally { _meant = asWhole; }
            if (ahead is not null && !(aside && later.Contains(one) && NwReader && CurrentFrame is { Waiting: not "none" } open9 && NwAsksWhatWasSaid(open9.Waiting, one)) && CurrentFrame is { Waiting: not "none" } && _atOnce.Count == 0 && Cards() == had)
            {
                var asked9 = CurrentFrame!.Waiting;
                BackTo(ahead);
                TakeBackTurns(turns);
                // only the half of the day is open, or which Friday: the day and the hour were said, and it is asked about after the rest (12-27: "drinks with farid next friday at 9:30! what else do i have that day")
                // 「周四想去超市…，还要给手机贴膜，再加一个晚上九点跟爸妈视频」, "water the plants tonight and …": wanted, with its day, and only the hour is open: down for the whole day (12-28: it was lost without a word)
                if (NwReader && asked9 == "time" && _meant is { Typed: { } typed8 } && (aside || later.Contains(one)) && FtWholeDay(one, typed8) is { } wholeDay9)
                {
                    NoteMeant("no hour was said: for the whole day: " + wholeDay9);
                    rest[i--] = wholeDay9;
                    later.Remove(one);
                    continue;
                }

                if (aside && (later.Contains(one) || !NwReader || !NwAsksWhatWasSaid(asked9, one))) { NoteMeant("told by the way, and its time is not complete: not asked about: " + one); rest.RemoveAt(i--); continue; }
                later.Add(one);
                rest.RemoveAt(i--);
                rest.Add(one);
                continue;
            }

            // 「那今天呢，今天最后一件事几点结束」, read as two questions with one answer (12-28)
            if (whole is not null && NwReader && _meant is { Read.Kind: MeaningReader.Ask } && reply.Answer.Trim() is { Length: > 0 } again9 && whole.Answer.Contains(again9, StringComparison.Ordinal)) { NoteMeant("the same answer, told once"); continue; }
            whole = whole is null ? reply : ToldUnder(whole, reply);
            // 「半小时，别叫洗牙叫牙齿清洁」: the card has its new name now, and the rest of the sentence knows it by the old one
            if (NwReader && i + 1 < rest.Count && FtCalls.Match(one.Trim()) is { Success: true } calls9 && Gate.Pending().Any(p => p.Changes.Count > 0 && Field(p.Changes[0].Payload, "title").StartsWith(calls9.Groups["t"].Value.Trim(), StringComparison.OrdinalIgnoreCase)))
                for (var j = i + 1; j < rest.Count; j++) rest[j] = rest[j].Replace(calls9.Groups["x"].Value.Trim(), calls9.Groups["t"].Value.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        return QdVerdict(whole);

        string Cards() => string.Join("|", Gate.Pending().Select(p => p.Id + string.Concat(p.Changes.Select(c => c.Payload))));
    }

    /// <summary>
    /// A new thing in a reading of several sentences that stands inside a statement about something else: "got sick, clinic mc till wed, lab report 3 due date is now 2 jan",
    /// "im working mon morning until 1 so dentist gotta be after that". Its own clause of what was typed has no word that asks to put anything down, and says more than a name and a time
    /// ("warmup 7", "dentist friday" are things to put down). It was told, as the reason or by the way. Complete, it is put under To confirm like any other; with its day or its hour missing
    /// it is not asked about: a question is answered by the next sentence, whatever that sentence was about (12-27, the six sets with the trained model's own readings: about ten turns).
    /// </summary>
    private static bool ToldAside(string plain, string typed)
    {
        var chinese = plain.Any(SearchTerms.IsCjk);
        var bare = Regex.Replace(plain.Trim(), @"[.。]+$", string.Empty);
        if (VerbOf(bare, chinese) is not ("add" or "task") || NewName(bare, chinese) is not { Length: > 1 } name) return false;
        var clauses = AsideCut.Split(typed).Where(c => c.Trim().Length > 0).ToList();
        if (clauses.Count < 2) return false;
        var words = WordsOf(name, chinese).ToList();
        var own = clauses.Where(c => words.Any(w => c.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        return own.Count > 0 && !own.Any(c => OqAlso.IsMatch(c) || PutsDown(c) || MeantWantsIt.IsMatch(c) || MeantTimeFor.IsMatch(c) || ContentOf(words.Aggregate(c, (rest, w) => rest.Replace(w, " ", StringComparison.OrdinalIgnoreCase))).Length < 2);
    }

    /// <summary>「只记值班就行」, "just put the shift": the one thing that was to be put down is named, and this new thing is another.</summary>
    private static bool NotTheOnlyOne(string plain, string typed)
    {
        if (OnlyThisOne.Match(typed) is not { Success: true } only) return false;
        var chinese = plain.Any(SearchTerms.IsCjk);
        var name = NewName(Regex.Replace(plain.Trim(), @"[.。]+$", string.Empty), chinese);
        var one = only.Groups["x"].Value.Trim();
        return name.Length > 1 && one.Length > 1 && !WordsOf(name, chinese).Any(w => one.Contains(w, StringComparison.OrdinalIgnoreCase)) && !WordsOf(one, chinese).Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly Regex AsideCut = new(@"[，,。；;！!？?\n]+|\.\s+|\s+(?:so|and|but|then|because|cos|cuz|coz)\s+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        OnlyThisOne = new(@"只(?:要|用|需要?)?(?:记|加|放|写|存)(?:一下|上)?(?<x>[^，,。]{1,12}?)(?:就行|就好|就可以|即可|就够)|\b(?:just|only)\s+(?:add|note|put|save|write)\s+(?:down\s+)?(?:(?:the|my)\s+)?(?<x>[^,.!]{2,30}?)\s*(?=[,.!]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Add a task: return the drill, due Monday.", while the last day of another task is asked for: a thing of its own, and its day answers nothing (12-27).</summary>
    private void LetGoOfOpen(Meaning read)
    {
        if (read.Kind != MeaningReader.Order || CurrentFrame is not { Source: "typed", Waiting: "due" or "date" or "time", StagedIds.Count: 0, Title.Length: > 1 } open) return;
        if (!read.Say.All(s => s.Trim().TrimEnd('.', '。') is var one && one.Any(SearchTerms.IsCjk) is var chinese && VerbOf(one, chinese) is "add" or "task" && NewName(one, chinese) is { Length: > 1 } its && PutsDownAnother(chinese ? "加" + its : "add " + its, open.Title))) return;
        NoteMeant("another thing than the one that is asked about");
        _frame = null;
    }

    /// <summary>The meaning carried out, as in <see cref="MeantAsync"/>.</summary>
    private async Task<ChatReply?> CarryOutAsync(MeantTurn meant, string typed, ChatTurn? turn, CancellationToken ct)
    {
        meant = SeSpread(meant)!;   // Series.cs
        var kept = meant.Read;
        NoteMeant($"{kept.Kind}{(kept.Kind == MeaningReader.Order && !meant.Orders ? " (shown only)" : string.Empty)} | {string.Join(" // ", kept.Say)}");
        NamedByReading(kept);
        LetGoOfOpen(kept);
        _meant = meant;
        try
        {
            if (kept.Kind == MeaningReader.Text && await WholeTextAsync(meant, ct).ConfigureAwait(false) is { } text) return text;
            return await AllOfAsync(CarriedOut(kept, typed), turn, ct).ConfigureAwait(false);
        }
        finally
        {
            _meant = null;
        }
    }

    /// <summary>The reading with only those checks that keep a made-up day, hour or name out; who said it, and whether it was ordered, decides no more than whether it is written or only shown.</summary>
    private async Task<MeantTurn?> SoftReadingAsync(string typed, Meaning? before0, CancellationToken ct)
    {
        var said = await AsReadAsync(typed, ct).ConfigureAwait(false);
        var chinese = said.Any(SearchTerms.IsCjk);
        var before = _talkSoFar.Where(t => _turnNo - t.Turn <= 4 && FrameClock() - t.At <= TimeSpan.FromMinutes(10)).TakeLast(2).Select(t => (t.Said, t.Answer)).ToList();
        var lines = await MeaningLinesAsync(InItsWeek(PlainTimes(typed, FrameClock()).Trim()), chinese, before, ct).ConfigureAwait(false);   // the lines the model is shown: by the words as they were typed
        _meantNames = [.. lines.Select(l => l.Name).Distinct()];
        if (before0 is not null) return await SoftKeptAsync(before0, first: false).ConfigureAwait(false);
        var (one, sure, other) = MeaningReader.Forked(await SmallAsync("meaning", MeaningSystem(chinese), MeaningReader.User(chinese, FrameClock(), lines.Select(l => l.Text).ToList(), before, typed, MeaningExamples(chinese, typed, before.LastOrDefault().Answer)), MeaningForm, ct, MeaningLimit, meaning: true).ConfigureAwait(false));
        if (MeaningReader.Parse(one) is not { } heard) return null;
        _kindSure = sure;
        // it hears talk and is not sure, and the rules had found something in the same words: what else it may have been is looked at first (Meaning.cs)
        if (other is not null && WorthHearing(other, sure, said))
        {
            var stood = StandsAt();
            if (await SoftKeptAsync(other, first: true).ConfigureAwait(false) is { Read.Kind: not MeaningReader.Chat } next) return next with { Orders = false };
            BackTo(stood);
        }

        return await SoftKeptAsync(heard, first: true).ConfigureAwait(false);

        async Task<MeantTurn?> SoftKeptAsync(Meaning read, bool first)
        {
            read = await SpelledAsync(read, ct).ConfigureAwait(false);
            read = first ? ArRemindTask(RelKept(WorkedOut(Related(read, said, lines), said, lines, before)), said) : RelKept(Related(read, said, lines));   // Relations.cs, WorkedOut.cs; the second look gets the reading as the reader wrote it
            var stands = first ? await AsItStandsAsync(read, said, lines, before, ct).ConfigureAwait(false) : null;   // when the checks throw it away, a plain order is shown as it stands (Faithful.cs)
            var arShows = _arShow == _sentenceFrom && _arShow > 0;   // what the program worked out and is only to be shown (Around.cs)
            // what the program has counted is carried out as it is (Faithful.cs)
            if (stands is not null && FaCounted(stands))
            {
                _readSoft = stands;
                NoteLeaning(stands, lines);
                return new MeantTurn(stands, typed, !arShows && !_onlyShown && !_forShow && OrdersItself(said) && !AnotherDaySaid(stands, said, lines));
            }

            if (stands is not null) read = read with { Say = FaBefore(read.Say, stands.Say) };
            var told = string.Join("\n", before.Select(b => b.Said + "\n" + b.Answer));
            if (first) _readSoft = read = OrdersInUsualForm(ChangesInUsualForm(InUsualForm(read, said, _meantNames, string.Join("\n", before.Select(b => b.Said))), said, lines), said, lines);
            NoteLeaning(read, lines);
            if (read.Kind is MeaningReader.Chat or MeaningReader.Know or MeaningReader.App or MeaningReader.Text or MeaningReader.Outside) return new MeantTurn(read, typed, false);
            if (read.Kind == MeaningReader.Order && OrdersNothing(said)) return null;
            // 「把讲座改到下午四点」, and two lectures wait: neither is taken for the other (12-29, OwnQuestions.cs)
            if (read.Kind == MeaningReader.Order && read.Say.Any(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) == "move" && lines.Where(l => l.Name.Length > 1 && s.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).MaxBy(l => l.Name.Length) is { } moved && OqEither(moved.Name, said, chinese, lines.Select(l => l.Name))))
            {
                NoteMeant("not used: two of that name, and only where it goes was said");
                return null;
            }

            // "i think i messed up the interview" was read as "Delete the interview." (12-26)
            // not so where what it deletes is in the calendar and still to come: why a thing falls through is said in any words ("leo bailed", 「今晚的班小周帮我顶了」), and of what is
            // over nobody says that it is off (Meaning.cs)
            if (stands is null && read.Kind == MeaningReader.Order && read.Say.Where(s => VerbOf(s.TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "delete" or "drop").ToList() is { Count: > 0 } gone && !(chinese ? DbGoneZh : DbGoneEn).IsMatch(typed)
                && !gone.All(s => VerbOf(s.TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) == "delete" && DeletesWhatIsToCome(s, lines))) return null;
            // no reading was made of this sentence before: the rules read it first, as they do at the head of a talk. So this is its first reading, and where it stands the whole check and the
            // words order it, it is carried out as it would have been before the rules, and written by the same rule (12-27: "move the 4 pm coffee to 5.30" at the head of a talk, which the rules
            // took otherwise, ended as a card; a third of the changes that waited on talks nobody had seen came this way). In any other case it is as it was: shown, and never written
            if (first && !_forShow && read.Kind == MeaningReader.Order)
            {
                var kept0 = (_onlyShown, _onlyTold, _intoText, _asSaid, _noOrder, _ownName, _sayCount, _saysAll, _dayOfNext, _newThingTurn);
                // the rules have had their turn with it: that it says everything itself, and is theirs to carry out, holds no more (Meaning.cs, CheckedMeaning)
                var tried = _rulesTried;
                (_onlyShown, _mute, _rulesTried) = (false, true, true);
                Meaning? whole;
                try { whole = CheckedMeaning(read, said, chinese, lines, before); }
                finally { (_mute, _rulesTried) = (false, tried); }
                // the plain order as it stands says something else: that one is shown, as before (「延到六点」, heard as the end, became the start)
                if (whole is { Kind: MeaningReader.Order } && (stands is null || FaSame(stands.Say, whole.Say) || FaHolds(stands.Say, whole.Say, [.. lines.Select(l => l.Name)]) == "fuller") && !arShows && !_onlyShown && _onlySpokenAt < _turnNo - 1 && OrdersItself(said) && !AnotherDaySaid(whole, said, lines)
                    && !whole.Say.All(one => VerbOf(one.TrimEnd('.', '。'), one.Any(SearchTerms.IsCjk)) is "add" or "task"))
                {
                    NoteMeant("its first reading, and it stands the whole check");
                    return new MeantTurn(whole, typed, true);
                }

                (_onlyShown, _onlyTold, _intoText, _asSaid, _noOrder, _ownName, _sayCount, _saysAll, _dayOfNext, _newThingTurn) = kept0;
            }

            var plain = new List<string>();
            _soft = true;
            try
            {
                (_sayCount, _saysAll) = (read.Say.Count, read.Say);
                foreach (var one in read.Say)
                    if ((_otherSays = read.Say.Count > 1 ? read.Say.Where(x => !ReferenceEquals(x, one)).ToList() : []) is { } && read.Kind == MeaningReader.Order && read.Say.Count > 1 && AsksPlainly(one)) plain.Add(CheckedSentence(one, read.Lean, false, said, told, before, chinese, lines) ?? one);
                    else if (CheckedSentence(one, read.Lean, read.Kind == MeaningReader.Order, said, told, before, chinese, lines) is { } kept) plain.Add(kept);
                    else return stands is null ? null : new MeantTurn(stands, typed, false);
            }
            finally
            {
                _soft = false;
            }

            return plain.Count == 0 ? null : new MeantTurn(read with { Say = plain }, typed, false);
        }
    }

    private static readonly Regex
        // words that point at what was told: "on the day prior", "the first free slot", 「头一天」, 「那天」
        DbOfADay = new(@"没有安排|日历里有|\bin\s+your\s+calendar\b", Loose),
        DbPoints = new(@"\b(?:that|there|then|it|this|prior|before|after|first|last|same|slot)\b|那|这|前|后|头一?天|第一|同", Loose),
        DbHoldsMore = new(@"\d|\b(?:instead|rather|should\s+be|needs?|room|place|hall|lab|office|cafe|library|zoom|online|called|name[ds]?|start(?:s|ing)?|end(?:s|ing)?|earlier|later|noon|midnight)\b|换成|改成|改叫|叫做?|教室|地点|房间|会议室|楼|名字|结束|开始|线上|线下|[早晚推提]", Loose),
        ToWhenSaid = new(@"要改到什么时候？|When should it move to\?", RegexOptions.CultureInvariant),
        WhichUnknown = new(@"^(?:没听出要删哪一条|I couldn't tell which one)", RegexOptions.CultureInvariant),
        DbInstead = new(@"\binstead\b|\brather\b|pushed\b|\bbrought\s+forward\b|改在|换在|挪在", Loose),
        DbBefore = new(@"\b(?:before|by|until|till)\b|前", Loose),
        DbGoneEn = new(@"\b(?:cancel\w*|ignore|call(?:ed)?\s+off|delet\w*|remov\w*|eras\w*|drop\w*|scrap\w*|bin|ditch\w*|axe|rid|off|out|away|forget|skip\w*|not|n['’]?t|dont|doesnt|cant|wont|isnt|no|nvm|never\s*mind|clear\w*|wip\w*|kill|strike|undo|gone|over|through|without|instead)\b|n['’]t\b", Loose),
        DbGoneZh = new("弄[走掉]|搞掉|加错|重复|多余|勾|取消|删|去掉|去除|不要|不去|不用|不必|不参加|不办|不开|不上|不考|不约|不想|没了|黄了|泡汤|算了|去不了|来不了|去不成|来不成|撤|划掉|清|扔|作废|免了|退|吹了|别|没有|无(?!线|论|法|关|人|聊|所)|停", RegexOptions.CultureInvariant);

    // ---- what of the sentence is not in the answer

    private static readonly Regex
        // a name made of the whole sentence, or of the words that order something
        OddNameEn = new(@"->|=>|\bhas\s+an?\s+(?:free|open)\b|^lovely\b|^(?:first|second|third|last|other)\s+one\b|\brunning\s+late\b|\blate\s+(?:for|to)\b|\b(?:about|for|with|at|to|of|before|after|like|from)$|\b(?:works?|good|fine|free)\s+for\s+(?:me|her|him|them|us)\b|^(?:now|then|today|tonight|noon)$|\bnow$|\btakes?\s+(?:me|forever|ages)\b|\b(?:called|rang|texted|emailed|says|said)\b|\bcan\s+only\b|\bonly\s+(?:do|has|have|can|free)\b|\b(?:is|are|was|were)\s+\w+ing\b|\b(?:opens?|closes?|leaves?|departs?|lands?|arrives?)$|^\d+(?:\s*(?:to|-)\s*\d+)?$|[.!?;]\s|\bi(?:['’](?:ll|m|d|ve)|\s+(?:have|need|want|will|am|gotta))\b|^gonna\b|^(?:again|same|rename)\b(?!\s*-)|^(?:change|set|put|switch|move)\s+.+\s+to\b|^(?:finished|got|handed|submitted|by|at|on|in|has|have)\b(?!\s*-)|^(?:next|this|last)\s+(?:mon|tue|wed|thu|fri|sat|sun|week|month|year)|^(?:date|time)\s*[:\d]|\b(?:ends?|starts?|begins?|added|cancelled|canceled|dropped)$|^(?:finish|get\s+off|leave|end)\s+(?:my\s+|the\s+)?(?:work|class|school|uni|campus|lecture|lab|shift|tutorial)$|^if\b|\b(?:wants?|needs?|has|have)\s+to\b|^just\b|\bmore\s+like\b|\bshould\s+be\b|\b(?:is|was)\s+(?:bad|wrong|off)\b|^new\s+(?:deadline|date|time)\b|^if\s+possible|\bfell\s+through\b|\bpostponed\b|\b(?:can['’]?t|cannot|won['’]?t|got\s+(?:set|moved|invited)|sounds|has\s+class)\b|^(?:and|then|but|so|ok(?:ay)?|hey|hi|he|she|they|we|i|its?|that|this|scrap|cancel|forget|leave|keep|swap|push|move|make|say|tell|only|not|no|yes|actually|maybe|instead|also|great|cool|nice|fine|well|oh|um|because|cause|how|what|when|where|which|who|why|is|are|can|could|do(?=\s+(?:i|you|u|we|they|it|that|this|not)\b)|does|will|would|should)\b(?!\s*-)|\b(?:instead|actually|pls|please|idea|whats|cos|because|btw|lol)\b", Loose),
        OddNameZh = new(@"->|=>|^就(?:开|走|去|来|回|出发|开始|散)?$|我打算|从到|^打算|^记着|^直接在|[\u4e00-\u9fff]\s+[\u4e00-\u9fff]|^(?:去)?(?:写|做|弄|交|取|拿|搞|吃|买|看|还|送|办)(?:掉|完|好|了)?$|^去[取拿交还办]\s*(?:$|就)|我[想要得也还拿]|前我|^都|差一个|约一个|^没有的话|(?:提早|提前|推迟|改|挪|换|延|移)到?$|^下了|大概|听说|[来去做到]不$|(?:结束|开始)$|\d点|小时.{1,}|到$|才[走到能]$|才对|其实|死了|叫我$|时间是$|^(?:下班|放学|下课)$|^(?:哦|诶|唉|哎)|要.{1,8}到$|[写记说搞弄看排]错|不对|就$|^叫|^换成|来电话|打电话来|不去了|不要了|用不着|取消|想再|去不了|真是|^(?:把|忘了|被|截止|是不是|对吧|那|就(?!业|医|诊|餐|寝|读|职|任|座)|然后|但|他(?!们系)|她|它|我(?!们)|你|别|不|还是|算了|改|换|写上|加上|再|先|提前|推迟|往后|往前|如果|要是|因为|是不是|能不能|可以|好的|行)|(?:了|吗|呢|吧|啊|呀|对)$|^一个(?!人)|[，,。？?！!]", Loose),
        AboutAppEn = new(@"\b(?:how\s+(?:do|can|to|does)|can\s+(?:i|you|it|this)|does\s+(?:it|this|the)|is\s+there|where\s+(?:do|can|is)|this\s+(?:app|program|thing|assistant)|the\s+(?:app|program|assistant)|setting|button|page|notification|reminder|remind|turn\s+(?:on|off)|language|password|account|version|update|install|uninstall|import|upload|export|backup|sync|shortcut|window|screen|theme|colou?r|font|chat|conversation)s?\b", Loose),
        AboutAppZh = new(@"怎么|如何|能不能|可不可以|可以.{0,12}吗|能.{0,12}吗|有没有|在哪|哪里|软件|程序|应用|助手|设置|按钮|页|通知|提醒|语言|密码|账号|版本|更新|安装|卸载|导入|上传|导出|备份|同步|快捷键|窗口|界面|主题|颜色|字体|对话|聊天", Loose),
        PartOfCourse = new(@"\b(?:quiz(?:zes)?|mid-?\s?terms?|assignments?|finals?|tests?)\b|小测|期中|期末|作业", Loose),
        LengthEn = new(@"\b(?:\d+(?:\.\d+)?|an?|one|two|three|four|five|six|half\s+an)\s*(?:hours?|hrs?|h|minutes?|mins?)\b", Loose),
        LengthZh = new(@"(?:[\d.一两二三四五六七八九十半]+\s*个?\s*半?\s*(?:小时|钟头|分钟|刻钟))", Loose);

    private const string OnlyTheirOrder = "of two things, and only their order was told";

    // T211, in whichever language the answer was given
    private static readonly Regex OrderTold = new("^(?:按时间先后：|In the order of their days:|Mengikut urutan hari:)", RegexOptions.CultureInvariant);

    private async Task<Doubt?> DoubtAsync(string said, ChatReply reply, HashSet<string> waited, CancellationToken ct)
    {
        var answer = reply.Answer;
        if (answer.Length == 0) return new Doubt(3, "no answer");
        if ((_apTook == _sentenceFrom || _sbSure == _sentenceFrom) && reply.ByProgram || _moGave == _sentenceFrom) return null;
        if (_sbSure == _sentenceFrom && _sbEnglish is not null && reply.Answer.Length > 40) return null;   // a sentence in Malay whose form is known was read in English; read once more in Malay, "Buat ringkasan tentang …" was only said back (12-29)   // an item of the picture was told of or picked, by its own name (AfterPicture.cs)
        if (_secondLook && reply.ByProgram && waited.Any(id => Gate.Get(id) is { Status: ProposalStatus.Rejected })) return null;   // 「周五那次不要了，要去见辅导员」: its card is gone, and the rest is the reason
        var english = !said.Any(SearchTerms.IsCjk);
        var basis = reply.Route?.Basis ?? string.Empty;
        if (basis is "letter" or "text-back" or "piece" || _letterAsked is not null || _wrote is not null && _wrote == answer && _notUsed is not { Kind: MeaningReader.Order or MeaningReader.Ask } && (_meantHere || WorkNow.WantsText(said) || WorkNow.BringsText(said) && !LabelOnly(said))) return null;   // what was written for somebody holds what it holds
        if (Manual.AskedFor(said) is not null) return null;   // a page's own question, and the page has answered
        if (_planMadeAt == _turnNo && _planExam is not null) return null;   // a study plan for that exam: its days are the plan's
        // "what do you know about the final": the line of the plan is the answer (12-28: a list of all four exams took its place)
        if (_evKnew == _sentenceFrom && _evKnew > 0 && reply.ByProgram && (answer.Contains("里写的是", StringComparison.Ordinal) || answer.Contains(" says:", StringComparison.Ordinal) || answer.Contains("The material says", StringComparison.Ordinal))) return null;
        // marks the student told, worked out by the program (12-28: "got 15 out of 20 in the midterm, what does that give me", right at first, and a list of the week came instead)
        if (reply.ByProgram && (answer.Contains("worked out from the plan", StringComparison.Ordinal) || answer.Contains("这是算出来的", StringComparison.Ordinal))) return null;
        if (_pkAt == _turnNo || _dpAt == _turnNo) return null;   // picked for this very question out of what follows from the plan, or from the calendar
        if (answer == FrameMessages.T14()) return new Doubt(3, "it could not be followed");
        if (!_secondLook && (answer.StartsWith(FrameMessages.T19(), StringComparison.Ordinal) || answer.StartsWith(FrameMessages.T19(true), StringComparison.Ordinal)) && !AgreesOnly.IsMatch(said) && (SaysWhen(said) || BareHourIn(said) is not null || MinutesSaid(said) is not null || WayLong(said) is not null)) return new Doubt(3, "only told that it waits");
        var guide = answer.StartsWith("使用说明《", StringComparison.Ordinal) || answer.StartsWith("From the guide topic", StringComparison.Ordinal);
        if (guide)
        {
            return (english ? AboutAppEn : AboutAppZh).IsMatch(said) ? null : new Doubt(3, "a page of the guide nobody asked for");
        }

        // 「一直到十二点半」, behind a card: the rules took it for talk by themselves, and the reader was not asked (12-28)
        if (reply.ByProgram && _ownRemarkAt == _turnNo && !_secondLook && NwReader && !_readHere && !_meantHere && said.Length <= 120 && !LooksTwiceNot(said)) return new Doubt(3, KeptAndNotAnswered);
        if (!reply.ByProgram)
        {
            // a model has answered, and the calendar was meant: the reading was refused, or the rules kept the sentence and none of them answered it
            if (_secondLook) return new Doubt(2, "a model answers");
            if (_notUsed is { Kind: MeaningReader.Order }) return new Doubt(3, "an order, and a model answered");
            var aside = _notUsed;
            if (aside is { Kind: MeaningReader.Ask, Say: [{ } asked1, ..] } && (await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => n.Length > 2 && asked1.Contains(n, StringComparison.OrdinalIgnoreCase))) return new Doubt(3, "a question about a thing that is there, and a model answered");
            if (aside is { Kind: MeaningReader.Ask, Lean.Length: > 0 }) return new Doubt(3, "a question about a thing that is there, and a model answered");
            // 「周日白天空吧」, read 「周日白天有空吗？」: the program answers that from the calendar (AskForm.cs)
            if (aside is { Kind: MeaningReader.Ask, Say: [{ } asked2] } && AskForm.Knows(asked2)) return new Doubt(3, "a question about the days, and a model answered");
            return _readHere || _meantHere || said.Length > 120 || said.Count(char.IsLetter) < 2 || WorkNow.WantsText(said) || WorkNow.BringsText(said) && !LabelOnly(said) || LooksTwiceNot(said) ? null : new Doubt(3, KeptAndNotAnswered);
        }

        // "ok book the lunch", and lunch at twelve was just talked of
        if (_deedAsked is { } deed && deed.Turn == _turnNo) return _talkSoFar.Count > 0 && Regex.IsMatch(said, @"\bbook\b|订|约", RegexOptions.IgnoreCase) ? new Doubt(2, "a booking, in the middle of a talk") : null;
        // 「找到 2 条「答辩」，要改哪一条？」, and once more the same behind 「四点半吧」: it was no choice between the two
        if (!_secondLook && _talkSoFar.Count > 0 && answer.Length > 8 && answer.TrimEnd()[^1] is '?' or '？' && _talkSoFar[^1].Answer.Trim() == answer.Trim() && !LooksTwiceNot(said)) return new Doubt(3, "the same question twice");
        // "drummer is late, push to 5.30": nothing of that name, and the model knew what was meant
        if (!_secondLook && NotFoundSaid.IsMatch(answer) && !LooksTwiceNot(said)) return new Doubt(3, "not found");
        // "Does Boxing clash with NAV201 test?", "Which ends later, A or B?", typed as the first sentence of a talk: the rules told the two lines in the order of their days, and whether
        // they overlap, or which one ends later, is said from their hours (Direct.cs)
        if (!_secondLook && OrderTold.IsMatch(answer) && DxOfTwoAsked(said, await NamesThereAsync(ct).ConfigureAwait(false)) is "clash" or "later") return new Doubt(3, OnlyTheirOrder);
        // 「那我四点能走了」: a question, and the program asks which half of the day
        if (!_secondLook && _notUsed is { Kind: MeaningReader.Ask } && CurrentFrame is { Waiting: not "none", StagedIds.Count: 0 } newlyOpen && newlyOpen.LastUsed >= FrameClock().AddSeconds(-1)) return new Doubt(3, "a question, and the program asks");
        if (!_secondLook && _notUsed is { Kind: MeaningReader.Order, Say.Count: > 0 } readChange && CurrentFrame is { Waiting: not "none", StagedIds.Count: 0 } newAsked && newAsked.LastUsed >= FrameClock().AddSeconds(-1) && VerbOf(readChange.Say[0].TrimEnd('.', '。'), !english) is "move" or "place" or "rename" or "done"
            && !(newAsked.Title.Length > 1 && readChange.Say[0].Contains(newAsked.Title, StringComparison.OrdinalIgnoreCase))) return new Doubt(3, "something new is asked about, and a change was read");
        if (!_secondLook && CurrentFrame is { Waiting: not "none", Title.Length: > 1 } first0 && first0.LastUsed >= FrameClock().AddSeconds(-1) && (english ? OddNameEn : OddNameZh).IsMatch(first0.Title) && !(await NamesThereAsync(ct).ConfigureAwait(false)).Contains(first0.Title, StringComparer.OrdinalIgnoreCase)) return new Doubt(3, "an odd name: " + first0.Title);
        // "When should it move to?", and more than the name was said: a place, another name, "the 25th instead of its current date"; "take it off pls", of the optician (12-27)
        if (!_secondLook && (ToWhenSaid.IsMatch(answer) && (SaysWhen(said) || BareHourIn(said) is not null || DbHoldsMore.IsMatch(said) || _oneRead is { Read: { Kind: MeaningReader.Order, Say: [{ } allSaid] } } whole1 && whole1.Turn == _turnNo && VerbOf(allSaid.TrimEnd('.', '。'), !english) is "move" or "place") || WhichUnknown.IsMatch(answer)) && said.Trim().Length > (english ? 14 : 6)) return new Doubt(3, "it asks what was said");
        if (CurrentFrame is { Waiting: not "none", Queue.Count: > 0 } && (!NwReader || _secondLook || _readHere || _meantHere)) return null;   // the other things of the sentence come after the one that is asked about
        // "gonna be late for basketball on thursday, make it start 4:45": the model has read one change of a thing that is there, and the rules put down something new (12-27)
        if (!_secondLook && _oneRead is { } whole0 && whole0.Turn == _turnNo && whole0.Read is { Kind: MeaningReader.Order, Say: [{ } onlyOne] } && VerbOf(onlyOne.TrimEnd('.', '。'), !english) is "move" or "place" or "rename" or "done" or "drop" or "delete" or "note"
            && (Gate.Pending().Any(p => !waited.Contains(p.Id) && p.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd) || CurrentFrame is { Waiting: not "none", StagedIds.Count: 0 } newOpen && newOpen.LastUsed >= FrameClock().AddSeconds(-1))) return new Doubt(3, "a change was read, and something new was put down");
        // 「模拟那个三点才开始」: read as a change of a thing that is there, which did not pass the checks; and the rules put down something new from the same words
        var newThing = Gate.Pending().Any(p => !waited.Contains(p.Id) && p.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd);
        if (LooksAtRulesAlone && !_secondLook && _readHere && newThing && _notUsed is { Kind: MeaningReader.Order, Say: [{ } notKept] } && VerbOf(notKept.TrimEnd('.', '。'), notKept.Any(SearchTerms.IsCjk)) is "move" or "place" or "rename" or "done" or "note")
            return new Doubt(3, "a change was read, and something new was put down");
        var weight = 0;
        var why = new List<string>();
        void Say(int by, string what) { weight += by; why.Add(what); }
        var cards = CalendarWaiting.Items(Gate.Pending().Where(p => !waited.Contains(p.Id)), DateOnly.FromDateTime(FrameClock().Date), DateOnly.FromDateTime(FrameClock().Date.AddDays(400)));
        var held = answer + "\n" + reply.ClashLine + "\n" + string.Join("\n", cards.Select(c => $"{c.Title} {FrameMessages.When(c.Day.ToDateTime(TimeOnly.MinValue), c.Start?.ToString("HH:mm", CultureInfo.InvariantCulture), c.End?.ToString("HH:mm", CultureInfo.InvariantCulture), c.Start is null)}"));
        var today = FrameClock().Date;
        // 「赶不上周二的小组会」 is no Tuesday of last week
        // and "two days late" is no day
        var spelled = IntentFrame.WithMonth(RelativeDates.SpelledOut(Regex.Replace(Regex.Replace(said, "(?<=[赶跟来比追碰遇加算撞][不得]?上)(?=周|星期|礼拜)", "，"), @"\b(?:\d{1,2}|an?|one|two|three|four|five|a\s+couple\s+of|a\s+few)\s+(?:days?|weeks?)\s+(?:late|early|long|overdue)\b|(?:晚|迟)(?:交|到|了)?(?:了)?[\d一两二三四五六七]+(?:天|个?星期|周)", " ", RegexOptions.IgnoreCase), today), today);

        // 「我堵在路上了，论文那个会晚90分钟行不行」: how much later was said, and the answer is a day
        if (!_secondLook && cards.Count == 0 && _atOnce.Count == 0 && CurrentFrame is not { Waiting: not "none" } && ShiftSaid(said) is not null && DbOfADay.IsMatch(answer)) Say(3, "a shift, and only a day was told");

        // hours: "21:00" or, not yet known which half of the day, the words themselves
        foreach (var t in IntentFrame.AllTimes(spelled))
        {
            bool Held(string? clock) => clock is null || held.Contains(clock, StringComparison.Ordinal) || int.TryParse(clock.Split(':')[0], out var h) && held.Contains($"{(h + 12) % 24:00}:{clock.Split(':')[1]}", StringComparison.Ordinal);
            if (held.Contains(t.Text.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            if (CurrentFrame is { Waiting: not "none" } keeps && (keeps.Start == t.Start || keeps.TimeWords is { Length: > 0 } itsWords && itsWords.Contains(t.Text.Trim(), StringComparison.OrdinalIgnoreCase))) continue;   // "ok 4pm", and its name is asked
            if (!Held(t.Start)) Say(2, "an hour: " + t.Text.Trim());
            else if (!t.EndAssumed && !Held(t.End)) Say(2, "an end: " + t.Text.Trim());
        }

        // "elm street 22", 「七号实验室」, 「榆树街22号」: a number of a place is no day (12-27)
        if (NwReader) spelled = NwPlaceNumber.Replace(spelled, " ");
        // days: the one that was named, in the answer or on a card
        var names = (await NamesThereAsync(ct).ConfigureAwait(false)).Where(n => n.Length > 1).ToList();
        var days = ImageEvents.DatesIn(names.Where(n => n.Length > 2).Aggregate(spelled, (t, n) => t.Replace(n, " ", StringComparison.OrdinalIgnoreCase)), today).Select(d => d.Date.Date).Distinct().ToList();
        if (days.Count is > 0 and <= 3)
            foreach (var d in days)
                // "gym mon wed fri at 7pm", said on a Friday: the one in a week's time
                if (!(d == today && !Regex.IsMatch(said, @"今天|今晚|today|tonight|this\s+(?:morning|afternoon|evening)", RegexOptions.IgnoreCase) && (held.Contains(DayText(d.AddDays(7), english), StringComparison.OrdinalIgnoreCase) || OnThatDay(held, d.AddDays(7)))) && !(CurrentFrame is { Waiting: not "none", Date: { } kept0 } && kept0.Date == d) && !held.Contains(DayText(d, true), StringComparison.OrdinalIgnoreCase) && !held.Contains(DayText(d, false), StringComparison.Ordinal) && !held.Contains($"{d.Month}月{d.Day}日", StringComparison.Ordinal) && !held.Contains($"{d.Day} {d.ToString("MMM", CultureInfo.InvariantCulture)}", StringComparison.OrdinalIgnoreCase)
                    // 「化学习题课能不能换成礼拜六」: the Saturday of the week the class is in (12-27)
                    && !(cards.Count == 0 && CurrentFrame is not { Waiting: not "none" } && MeantBareWeekday.IsMatch(said) && new[] { 7, 14, 21, -7 }.Any(by9 => OnThatDay(held, d.AddDays(by9)) || held.Contains(DayText(d.AddDays(by9), english), StringComparison.OrdinalIgnoreCase)))
                    && !(DbBefore.IsMatch(said) && (held.Contains(DayText(d.AddDays(-1), english), StringComparison.OrdinalIgnoreCase) || OnThatDay(held, d.AddDays(-1))))
                    && !(d == today && (cards.Count == 0 && CurrentFrame is not { Waiting: not "none" } || Regex.IsMatch(held, @"今天|today", RegexOptions.IgnoreCase)))) Say(2, "a day: " + DayText(d, english));

        // "can we do interview practice on Sunday instead?", "that's when my train got pushed": a change of a thing that is there, and only a day was told (12-27)
        if (!_secondLook && cards.Count == 0 && CurrentFrame is not { Waiting: not "none" } && DbOfADay.IsMatch(answer) && (MeantMoved.IsMatch(said) || LeanChanges.IsMatch(said) || ChangeAsked.IsMatch(said) || DbInstead.IsMatch(said))
            && names.Any(n => !held.Contains(n, StringComparison.OrdinalIgnoreCase) && (SaidIn(said, n) || ByItsWord(said, n, names)))) Say(3, "a change, and only a day was told");

        // 「周六十点叫我起床，另外小组会地点写错了，在C座三楼」: only the first half was done
        if (!_secondLook && cards.Count + _atOnce.Count == 1 && CurrentFrame is not { Waiting: not "none" } && Clause.Split(said) is { Length: > 1 } halves0 && halves0.Skip(1).Select(h => h.Trim()).Where(h => h.Length >= (english ? 8 : 4)).Any(h => names.Any(n => !held.Contains(FrameMessages.Shown(n), StringComparison.OrdinalIgnoreCase) && !held.Contains(n, StringComparison.OrdinalIgnoreCase) && SaidIn(h, n)))) Say(2, "a second thing");
        // "swap them to sunday", with a card and a question on another thing: the day answered the question, and the card stayed where it was
        if (CurrentFrame is { Waiting: not "none" } && !_secondLook && Regex.IsMatch(said, @"\b(?:them|both)\b|都(?:改|挪|移|换|放|搬)|两个都|它们", RegexOptions.IgnoreCase)) Say(2, "more than one thing is meant");
        // "my shift ends at 6 on monday, whats after": put down as a new thing whose hour is asked, and the question was the point
        if (CurrentFrame is { Waiting: not "none" } && !_secondLook && Clause.Split(said) is { Length: > 1 } pieces && pieces.Any(p => p.Trim().Length > 5 && AsksByForm(p.Trim()))) Say(2, "something was asked");

        // the program asks for something: a name that stands in the sentence, a name made of the whole of it
        if (CurrentFrame is { Waiting: not "none" } open && open.LastUsed >= FrameClock().AddSeconds(-1))
        {
            if (open.Waiting == "title" && OwnWords(said, !english).Length >= (english ? 4 : 2)) Say(3, "its name is asked");
            if (open.Waiting is "time" && HourOpen(said)) Say(3, "the hour is asked, and a number was said");
            // 「九点还要跟组里开会」, and this evening was just talked of
            if (open.Waiting is "date" or "due" or "time" && !_secondLook && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && (open.Waiting is "date" || DbPoints.IsMatch(said))) Say(1, "something is asked, in the middle of a talk");
        }

        // "return the book the same day as the dentist": put down as a new thing, and it is a task already
        if (CurrentFrame is { Waiting: not "none", Title.Length: > 3 } asks && !SaysAnother(said) && !(asks.Date is { } newDay && SaysDay(said) && (await AheadAsync(ct).ConfigureAwait(false)).All(a => a.Day.Date != newDay.Date)) && names.Where(n => Regex.Replace(asks.Title, @"\b(?:the|my|a|an)\s+", string.Empty, Loose) is var plain && LooselyCalled(plain, [n]) is not null).ToList() is [var there]) Say(3, "it is there already: " + there);

        // "remind me to book a table the day before", 「组长让我周四把数据发他」: an entry whose hour is asked, and the model read something to do
        if (!_secondLook && CurrentFrame is { Waiting: "time", IsTask: false } && _notUsed is { Kind: MeaningReader.Order } readAs && readAs.Say.Count > 0 && VerbOf(readAs.Say[0].TrimEnd('.', '。'), !english) == "task") Say(2, "something to do, as the model read it");
        foreach (var title in (CurrentFrame is { Waiting: not "none", Title.Length: > 1 } f ? new[] { f.Title } : []).Concat(cards.Select(c => PlannerTools.SplitPlace(c.Title).Title)))
            // a name that a reading gave: 「换衣服」, 「改论文」 begin like an order and name the thing all the same. 「我表姐来」 is a sentence, whoever wrote it
            // and "leave house", "call the landlord" of the trained reader are deeds as well: only a name that is none is odd (12-27)
            if ((english ? OddNameEn : OddNameZh).IsMatch(title) && !(NwReader && _namedByReading.Contains(title.Trim()) && !MwOddName.IsMatch(title.Trim())) && !(_namedByReading.Contains(title.Trim()) && Regex.IsMatch(title.Trim(), "^[改换](?![到成为在个]|一下)[\u4e00-\u9fffA-Za-z]{2}") && !OddNameZh.IsMatch(title.Trim()[1..]))
                // 「加把钥匙给班长」 of the trained reader is a deed and its thing (12-27)
                && !(_secondLook && (ReadsBeside ?? TrainedReader) && title.Trim() is ['把', _, _, _, ..] deed9 && !OddNameZh.IsMatch(deed9[1..])) && !(_secondLook && title.Length > 3 && (_readSoft ?? _notUsed) is { Kind: MeaningReader.Order } named9 && named9.Say.Any(x => x.Contains("加个任务：" + title, StringComparison.Ordinal) || x.Contains("Add a task: " + title, StringComparison.OrdinalIgnoreCase))) && (!names.Contains(title, StringComparer.OrdinalIgnoreCase) || cards.Any(c => PlannerTools.SplitPlace(c.Title).Title.Trim().Equals(title.Trim(), StringComparison.OrdinalIgnoreCase)))) { Say(3, "an odd name: " + title); break; }

        // a thing of the calendar or a part of the course that was named, and the answer is about something else
        if (cards.Count == 0 && CurrentFrame is not { Waiting: not "none" })
        {
            var spoken = SaidWhole(said, names).ToList();
            if (spoken.Count == 0) spoken = names.Where(n => SaidIn(said, n)).ToList();
            if (spoken.Count > 0 && !spoken.Any(n => held.Contains(FrameMessages.Shown(n), StringComparison.OrdinalIgnoreCase) || held.Contains(n, StringComparison.OrdinalIgnoreCase))) Say(1, "a thing: " + spoken.First());
            var parts = PartOfCourse.Matches(said).Select(m => PlanTable.KindIn(m.Value)).Where(k => k is not null).Distinct().ToList();
            if (spoken.Count == 0 && parts.Count > 0 && !MeantOwnMark.IsMatch(said) && !Regex.IsMatch(said, @"提醒|\bremind", RegexOptions.IgnoreCase) && !PartOfCourse.Matches(held).Select(m => PlanTable.KindIn(m.Value)).Any(parts.Contains) && !MkKind.Matches(held).Select(m => PlanTable.KindIn(m.Value)).Any(parts.Contains)) Say(2, "a part of the course: " + PartOfCourse.Match(said).Value);
        }

        // what the rules put down, asked back about or only showed how it would be, by themselves, and nobody had read the sentence: on twenty sets of talks that nobody had mended the program on,
        // such turns were right half of the time, and nine times of ten where the reading was used (12-27). So the reading is asked as well. It is shown and never written, and it takes the place
        // of what the rules did only when it is an order or a question that passes the checks and holds every hour and day that was said
        if (LooksAtRulesAlone && _cardWaitsAgain != _turnNo && !_secondLook && !_readHere && !_meantHere && _wantedTurn == _turnNo && (weight == 0 || why.All(w => w.StartsWith("a thing", StringComparison.Ordinal)))
            && (cards.Count > 0 || _heldBack is var (_, shownAt) && shownAt == _turnNo || CurrentFrame is { Waiting: not "none" } asksBack && asksBack.LastUsed >= FrameClock().AddSeconds(-1)))
        {
            // something new, and no word of the sentence asks to put anything down (「理发店讲明天十点 full 了」): when the reading takes it for talk, it is talked about and nothing is put down.
            // The same when its day or its hour is asked for: 「考完周一就解放了想想都开心」 was asked 「几点？」, and the sentence after it became the hour of a thing with that name
            var asksOfNew = CurrentFrame is { Waiting: "date" or "time" or "title" or "due", PendingChange: null } opened && opened.LastUsed >= FrameClock().AddSeconds(-1);
            weight = (newThing || asksOfNew) && !PutsDown(said) && !ChangeAsked.IsMatch(said) ? 3 : 2;
            why.Add("decided by the rules alone");
        }

        // a change that the rules made by themselves and that was not written, because an hour, a length or a day of the sentence is not in it (SaidInFull.cs): they did not take in all of it.
        // "so finish at 10" had been written as a start at 22:00; the reading says "Make it end at 10"
        if (LooksAtRulesAlone && !_secondLook && !_meantHere && _notAllSaid == _turnNo)
        {
            weight = Math.Max(weight, 3);
            why.Add("not all that was said is in the change");
        }

        // a thing that was named and is not in the answer says little by itself: "what do i need in the final to get 70" names the final exam of the calendar as well
        return weight == 0 || why.All(w => w.StartsWith("a thing", StringComparison.Ordinal)) ? ByRulesAlone(said, reply, cards.Count > 0, held, english) is { } alone ? new Doubt(1, alone) : null : new Doubt(weight, string.Join("; ", why));
    }

    /// <summary>
    /// What kind of sentence it is, as the model read it when the reading itself did not pass the checks. A second question about the same sentence, with nothing of the talk in it, knew no better and took
    /// two seconds more (12-26).
    /// </summary>
    private IntentFrameValue? FrameOfReading(string message)
    {
        if (_notUsed is not { } read) return null;
        var verb = read.Kind == MeaningReader.Order && read.Say.Count > 0 ? VerbOf(Regex.Replace(read.Say[0], @"[.。]+$", string.Empty), read.Say[0].Any(SearchTerms.IsCjk)) : null;
        var act = read.Kind switch
        {
            // a change that did not pass the checks is not made by another way: only what is new, asked or said
            MeaningReader.Order => verb switch { "add" or "task" => "add", _ => null },
            MeaningReader.Ask or MeaningReader.App or MeaningReader.Outside or MeaningReader.Know => "ask",
            _ => "chat",
        };
        return act is null ? null : new IntentFrameValue(act, verb == "task" ? "task" : "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty);
    }

    /// <summary>An order that was understood is written in one of a few plain forms ("Add … on …", 「把…改到…」): its first word says what it does, and nobody has to be asked once more.</summary>
    private IntentFrameValue? FrameOfMeant(string message)
    {
        if (!MeantIs(MeaningReader.Order)) return null;
        var said = Regex.Replace(message.Trim(), @"[.。]+$", string.Empty);
        var chinese = said.Any(SearchTerms.IsCjk);
        var verb = VerbOf(said, chinese);
        var act = verb switch { "add" or "task" => "add", "move" or "place" or "rename" => "change", "delete" or "drop" => "cancel", _ => null };
        return act is null ? null : new IntentFrameValue(act, verb == "task" ? "task" : "event", [], false, string.Empty, string.Empty, act == "add" ? NewName(said, chinese) : string.Empty, string.Empty);
    }

    private static readonly Regex NotFoundSaid = new(@"^(?:任务里没有找到|No task matches|""[^""]{1,60}"" is not in your calendar or under To confirm|日历和待确认里都没有找到|《[^》]{1,60}》里没有写到|""[^""]{1,60}"" does not mention)", RegexOptions.CultureInvariant);

    // "?", "hm", and what somebody else knows better than the calendar
    private static bool LooksTwiceNot(string said) => said.Count(char.IsLetter) < 3 || !said.Any(SearchTerms.IsCjk) && said.Trim().Length < 5;

    /// <summary>A number stands in the sentence that no day, length or name has taken: an hour the rules did not read.</summary>
    private static bool HourOpen(string said) => HourSaid.IsMatch(said) || BareHourIn(said) is not null || IntentFrame.AllTimes(said).Count > 0;
}
