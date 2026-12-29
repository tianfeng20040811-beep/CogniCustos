using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// The user's rule of 12-24, 15:25: 「人为改期不需要再确认，但是如果邮件再次识别到被改日期了就要再次确认」. What the student moves in their own words is
/// written at once: the answer says the old time, and the card under it takes it back. A change read from a mail, the portal, a picture or a pasted notice still
/// waits under To confirm, also when the student has moved the entry before. A sentence that only wonders ("要不要改到周六", "I heard it moved") waits as before.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What this turn wrote at once, in order.</summary>
    private readonly List<string> _atOnce = [];

    /// <summary>A picture is being answered: what is written on it is not the student's own word.</summary>
    private bool _pictureTurn;

    /// <summary>The last of them in this conversation, for 「撤销」 and "put it back".</summary>
    private (string Id, string Title, string Was, string Now, int Turn)? _lastAtOnce;

    /// <summary>The last change to a card that still waits under To confirm, with what the card held before: 「撤销」 gives it back there too, instead of offering to drop the card.</summary>
    private (string Id, string Title, string Was, string Before, string? OldTitle, int Turn)? _lastRevised;

    /// <summary>For the tests: whether a sentence orders a change, or only wonders about one or carries a longer text.</summary>
    public static bool OrdersChange(string said) => said.Length <= 160 && !said.Trim().Contains('\n') && (DoThat.IsMatch(said) || !EitherAsked.IsMatch(said) && !Wonders.IsMatch(PoliteIf.Replace(OrderOf(said), " ")));

    /// <summary>"priya asked if the dentist could be an hour later, do that": what was wondered before it is ordered now (12-28).</summary>
    internal static readonly System.Text.RegularExpressions.Regex DoThat = new(@"[,.;，。；]\s*(?:(?:ok(?:ay)?|yes|yeah|sure|so|pls|please)[,\s]+)*(?:do\s+(?:that|it|so)|make\s+it\s+so)\b\W*(?:(?:please|pls|plz|for\s+me|ok(?:ay)?|now|thanks?|thx)\W*)*$|[,.;，。；]\s*(?:那)?(?:就)?(?:照办|这么改|这样改|照他说的改|照她说的改)(?:吧)?\W*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // 12-27: "bus strike on tuesday apparently. move our meeting to thursday 3pm", "swap my dentist to 2 jan and pls check if thats a holiday": what is not certain is something else, and the order stands by itself
    private static readonly Regex
        OrderCut = new(@"(?<=\S)[.!;](?=\s|$)\s*|[。！；]\s*|\s*[,，]\s*|\s+(?:and|but)\s+(?=(?:(?:also|then)\s+)?(?:pls|please|can|could|check|tell|see|let|remind)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        OrderPlain = new(@"^\W*(?:(?:so|then|and|ok(?:ay)?|pls|please|just|well|hey|can\s+you|could\s+you|那么?|就|所以|请|麻烦|帮我|你)[,，\s]*)*(?:(?:move|push|shift|bring|put|change|reschedule|postpone|delay|make|set|switch|swap|extend|shorten|rename)\b|把|将)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        OrderBare = new(@"\b(?:move|push|shift|change|reschedule|postpone|delay|make|set|switch|rename)\s+(?:it|that|this|them|those)\W*$|^[^，,。]{0,8}(?:把它?|将)?(?:改|挪|换|推)(?:一下|了)?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),   // "I heard it moved to Saturday, please change it": what was heard is all there is
        OrderIf = new(@"\b(?:if|whether|unless|in\s+case|when)\b|如果|要是|万一|假如|除非|\b(?:jika|kalau)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        OrderCheck = new(@"^\W*(?:(?:and|also|then|pls|please|can\s+you|could\s+you|顺便|再|帮我|请)[,，\s]*)*(?:check|tell\s+me|see|let\s+me\s+know|find\s+out|look\s+up|看看|看一下|查|告诉我)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string OrderOf(string said)
    {
        var parts = OrderCut.Split(said).Where(p => p.Trim().Length > 0).ToList();
        var at = parts.FindIndex(p => OrderPlain.IsMatch(p));
        return parts.Count < 2 || at < 0 || OrderBare.IsMatch(parts[at]) || parts.Take(at).Any(p => OrderIf.IsMatch(p)) ? said : string.Join(", ", parts.Skip(at).Where((p, i) => i == 0 || !OrderCheck.IsMatch(p)));
    }

    private static readonly Regex EitherAsked = new(@"(?:是|要|去|在|到|用)[^，,。！!？?]{1,12}还是(?:要|去|在|到|用)?[^，,。！!？?吧]{1,12}(?:呢|啊|呀)?[？?\s]*$|\b(?:is|are|do|does|should|will)\b[^,.!?]{3,50}\bor\b[^,.!?]{2,30}\?*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Ordered, and not asked (design 63, A1): read from what was typed, whatever words the sentence was read in.</summary>
    private bool Ordered(string said) => _meant is { } meant ? meant.Orders && !UnsureOfIt() && OrdersChange(said) : OrdersChange(said) && (_frameOfModel != _turnNo || SaysChange(said) || SaysChange(Typed(said))) && (_oneThing == _turnNo || !SeveralParts(said) || !SeveralSayWhen(said)) && !MoveAsked.Doubtful(said) && !MoveAsked.Doubtful(Typed(said)) && !SaysAnother(said) && !SaysAnother(Typed(said));

    // the turn whose sentence a model took for a change: written at once only when a word of the sentence says so as well
    private int _frameOfModel = -9;

    private bool SaysChange(string said) => ChangeAsked.IsMatch(said) || LeanChanges.IsMatch(said) || MeantOrdersWord.IsMatch(said) || MeantStates.IsMatch(said) || IsMoved.IsMatch(said) || ShiftSaid(said) is not null || SaidLength(said) is not null && Regex.IsMatch(said, @"\b(?:take|takes|last|lasts|need|needs|is|be)\b|要|只|得|用", Loose) || _changeWhen is not null || _changeAsk is not null;

    /// <summary>For the tests. Design 63, B7: a classmate, a friend, "someone" says it, who does not decide on it: as good as "I heard". A lecturer, a leader or an office does decide.</summary>
    /// <remarks>12-26: somebody called by a name as well ("mia told me the meeting moved to 4", 「小林说小组会改到四点」): who that is nobody knows, so the change waits.</remarks>
    public static bool SaysAnother(string said) => (said.Any(SearchTerms.IsCjk) ? AnotherZh : AnotherEn).IsMatch(said)
        || (said.Any(SearchTerms.IsCjk) ? ByNameZh : ByNameEn).Match(said) is { Success: true } by && !DecidesOnIt.IsMatch(by.Groups["w"].Value);

    private static readonly Regex
        ByNameZh = new(@"^\W*(?:(?:刚刚?|刚才|对了|那个|哦|诶|嗯|另外)[，,\s]*)*(?<w>[\u4e00-\u9fff]{2,3}?|[A-Za-z]{2,12})(?:刚刚?|刚才|又)?(?:跟我说|和我说|告诉我|发消息说|说)(?!好|定|明白|清楚|不定|一下|一声|的|过|到)", RegexOptions.CultureInvariant),
        ByNameEn = new(@"^\W*(?:(?:so|and|oh|hey|ok(?:ay)?|btw|also|just\s+now)[,\s]+)*(?<w>[A-Za-z]{2,14})\s+(?:(?:just|already)\s+)?(?:told\s+(?:me|us)|texted(?:\s+(?:me|us))?|messaged(?:\s+(?:me|us))?|said|says|wrote)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        DecidesOnIt = new(@"老师|教授|讲师|导师|助教|系|学院|学校|办公室|教务|医院|诊所|医生|大夫|牙医|店|客服|长$|经理|老板|教练|主任|通知|邮件|短信|公告|门户|计划|^(?:我|你|咱|他|她|它|这|那|谁|听|据|再|又|就|是|可|虽|如|有|就是|也|先|还|都|话)|^(?:i|we|you|it|he|she|they|which|what|who|that|this|doctors?|dentist|doc|dr|prof|professor|sir|madam|miss|lecturer|teacher|tutor|boss|manager|coach|leader|office|school|faculty|clinic|hospital|shop|mail|email|portal|notice|plan|calendar|have|has)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex
        AnotherZh = new(@"(?<![跟和与给向对])(?<![跟和与给向对]我的?)(?:同学|室友|舍友|同桌|朋友|闺蜜|哥们|有人|别人|某人|他们|她们|大家|群里|群友)(?:们)?(?:都|刚刚?|刚才|已经|又|也|在群里|里有人|有人)*(?:(?:跟|和|对|给)我们?)?(?:说|讲|发消息|通知|提到|提醒|告诉我|转告)(?!好了?(?:要|会)?[，,]|定|不定|明白|清楚)"
            // 「她说想改到一点半」 (12-25): what she would like is not yet the student's word
            + @"|(?<![跟和与给向对其\p{IsCJKUnifiedIdeographs}])(?:他|她)们?(?:刚刚?|刚才|又|也)*(?:(?:说|讲)(?:他|她)?(?:更|比较)?)?(?:问|想|希望|建议|提议)(?!好了?[，,]|定|不定)", RegexOptions.CultureInvariant),
        AnotherEn = new(@"\b(?:friends?|class\s?mates?|course\s?mates?|group\s?mates?|team\s?mates?|room\s?mates?|house\s?mates?|someone|somebody|people|they|everyone|everybody)\s+(?:in\s+(?:the|our|my)\s+(?:group|class|chat)\s+)?(?:(?:just|already|has|have|all|also)\s+)*(?:told|said|says?|mentioned|texted|messaged|heard|claims?|claimed|thinks?|reckons?)\b"
            + @"|\b(?:she|he|they)\s+(?:(?:just|already|also|now)\s+)*(?:(?:says?|said)\s+(?:that\s+)?(?:she|he|they)(?:['’]d|\s+would|\s+will)?\s+(?:like|prefer|rather|wants?|wanted|prefers?|hopes?)|(?:asks?|asked)\s+(?:if|whether|for)|wants?|wanted|suggests?|suggested|prefers?|would\s+(?:like|prefer|rather)|hopes?|is\s+asking|was\s+asking)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PoliteIf = new(@"(?:写|记|弄|搞|标|填|看|放|排)错了?[^。？?]{0,8}应该是|"
        + @"(?:如果|要是)(?:可以|方便|行|能行|没问题)(?:的话)?|\bif\s+(?:possible|you\s+can|you\s+could|that['’]?s\s+(?:ok|okay|fine|possible|alright))\b|\bjika\s+boleh\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Wonders = new(
        "听说|据说|好像|似乎|也许|或许|可能|说不定|大概|要不要|该不该|应不应该|是不是|会不会|有没有必要|你觉得|你看(?:行|好|合适)|合不合适|如果|万一|假如|(?<!主)要是|考虑"
        // design 63, B3: not certain either
        + "|应该|估计|貌似|八成|多半(?! ?(?:个|小时|钟头|天|年|月|刻))|恐怕|不确定|不知道|不清楚|说不好"
        + @"|\b(?:not\s+sure|i\s+(?:believe|suppose)|seems?|looks?\s+like|supposedly|idk|dunno|kot|rasanya|dengar\s+kata|katanya)\b"
        + @"|\b(?:should|shall)\s+(?:i|we)\b|\bi\s+(?:heard|hear|think|guess|wonder|was\s+thinking)\b"
        + @"|\b(?:maybe|perhaps|probably|apparently|might|if|whether|do\s+you\s+think|is\s+it\s+(?:ok|okay|better|possible))\b"
        + @"|\b(?:mungkin|agaknya|khabarnya|patutkah|perlukah|jika|kalau)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The change just put under To confirm is written, by the same way as 「确认」. False: it could not be, and waits there with its card.</summary>
    // a change that was only asked for ("can we do it an hour earlier") waits on its card; the next word may be "ok do that"
    private (string Id, string Title, string Was, string Now, bool Task, Func<CancellationToken, Task> Keep, int Turn)? _cardShown;

    /// <summary>"ok do that", 「那就这么改」, with the card of the student's own question waiting: it is their word now, and the change is written like any other they order.</summary>
    private async Task<ChatReply?> AgreedToCardAsync(string message, CancellationToken ct)
    {
        // 「周日兼职是上午对吧，不撞就改」, "if nothing clashes move it": agreed to when nothing else is at that time (12-28)
        var ifFree = NwReader && _cardShown is { } shown9 && _turnNo - shown9.Turn <= 2 && message.Trim().Length <= 90 && FwIfFree.IsMatch(message);
        if (ifFree && await FwTakenAsync(_cardShown!.Value.Id, ct).ConfigureAwait(false) is { Count: > 0 } taken)
            return Program(message, Listed(message, string.Join("\n", taken.Select(FrameMessages.T88Line)) + "\n" + FrameMessages.T249(_cardShown.Value.Title, _cardShown.Value.Now), [.. taken]), "frame-c1");
        if (_cardShown is not { } card || _turnNo - card.Turn > 2 || !ifFree && ( message.Trim().Length > 40 || !(MeantAgrees.IsMatch(message) || NwReader && FwForMe.IsMatch(message) || CwSave.IsMatch(message) || CwCloses.IsMatch(message) && _turnNo - card.Turn <= 1 || _turnNo - card.Turn <= 1 && (NxYesEn.IsMatch(message) || NxYesZh.IsMatch(message) || NwReader && GwYesDo.IsMatch(message) || AgreesWithDay(message, card.Id)))) || Gate.Get(card.Id)?.Status != ProposalStatus.Pending) return null;
        _cardShown = null;
        _agreedNow = _meant is not null;   // what was shown is agreed to: words that were read as that need not say its hours again
        var written = WriteAtOnce(card.Id, card.Title, card.Was, card.Now);
        _agreedNow = false;
        if (!written) return null;

        await card.Keep(ct).ConfigureAwait(false);
        var beside = ifFree ? (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Waits && !a.Name.Equals(card.Title, StringComparison.OrdinalIgnoreCase) && FbNames(message, a.Name)).Select(a => a.Line).Take(2).ToList() : [];
        return Program(message, FrameReply(string.Concat(beside.Select(l => FrameMessages.T88Line(l) + "\n")) + FrameMessages.T201(card.Title, card.Was, card.Now, task: card.Task)), "frame-c1");
    }

    private static readonly System.Text.RegularExpressions.Regex AgWithDay = new(@"^\W*(?<d>.{3,30}?)[,\s]+(?:(?:right|correct|good|fine|works)[,\s]+)?(?:(?:ok(?:ay)?|yes|yeah|yep|alright|sure)[,\s]+)+(?:do|make|change|move|put)\s+(?:it|that)(?:\s+(?:then|please|pls))?\W*$|^\W*(?<d>.{2,14}?)(?:对吧?|没错|是吧)?[，,\s]*(?:好的?|行|嗯|可以)[，,\s]*(?:就)?(?:改吧|这么改吧?|这样改吧?|定了|改了吧?)\W*$", Loose);

    /// <summary>"wednesday right ok yeah do it", with the change to that Wednesday waiting: the day is said once more, and it is agreed to.</summary>
    private bool AgreesWithDay(string message, string card) => (NwReader && !AgWithDay.IsMatch(message) ? GwYesDay : AgWithDay).Match(message) is { Success: true } m && AkOnlyWhen(m.Groups["d"].Value) && AkDaysOf(m.Groups["d"].Value) is [var day]
        && Gate.Get(card)?.Changes is [{ } change, ..] && (Field(change.Payload, "date") ?? Field(change.Payload, "due")) is { Length: >= 10 } on && on[..10] == day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>"ok both are done", 「帮我确认」, "confirm them": the cards are there, and their buttons do it.</summary>
    private ChatReply? CardsStillWait(string message)
    {
        if (message.Trim().Length > 40 || Gate.Pending() is not { Count: > 0 } waits || CurrentFrame is { Waiting: not "none" }) return null;
        var both = waits.Count > 1 && MeantBothDone.IsMatch(message) && waits.Count(p => p.Target == BuiltinTools.TargetTasksComplete) > 1;
        if (!both && !MeantConfirm.IsMatch(message)) return null;
        return Program(message, FrameReply(waits.Count == 1 ? FrameMessages.T19(waits[0].Target is BuiltinTools.TargetTasksAdd or BuiltinTools.TargetTasksComplete) : FrameMessages.T19Many(waits.Count)), "frame-c13");
    }

    /// <summary>What the model read of these words did not pass the checks, and it is another thing or another hour than the one that is about to be written (12-26: "the tutorial should say 4 not 11am" moved it to the day asked about before, at 11).</summary>
    private static bool ReadOtherwise(Meaning read, string title, string now)
    {
        var name = BareName(title);
        var about = read.Say.Where(s => name.Length > 1 && s.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (about.Count == 0) return true;
        var hours = about.SelectMany(s => Regex.Matches(s, @"(?<!\d)(\d{1,2})(?::\d{2})?\s*(?:am|pm)\b|\bat\s+(\d{1,2})\b|(?<!\d)(\d{1,2})(?::\d{2}|点)", RegexOptions.IgnoreCase).Select(m => int.Parse(m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value, CultureInfo.InvariantCulture) % 12)).ToHashSet();
        if (hours.Count == 0) return false;
        return !Regex.Matches(now, @"(\d{1,2}):\d{2}").Any(m => hours.Contains(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) % 12));
    }

    /// <summary>The words of this turn were read as an agreement to the change that is shown: what they leave out was said before.</summary>
    private bool _agreedNow;

    /// <summary>Something speaks against writing it at once: it was read otherwise, the student's own words are not sure, or an hour, a length or a day of the sentence is not in the change (SaidInFull.cs). It is shown and waits.</summary>
    private bool HeldBack(string title, string was, string now)
    {
        if (_halfOfShown > 0 && _halfOfShown == _turnNo) { NoteMeant("shown and not written: the change it goes on from waits itself"); return true; }
        if (_notUsed is { Kind: MeaningReader.Order, Say.Count: > 0 } read0 && !_asSaid && ReadOtherwise(read0, title, now)) { NoteMeant("shown and not written: it was read otherwise"); return true; }
        if (NotSureEnough(title, was, now) is { } unsure) { NoteMeant("shown and not written: " + unsure); return true; }
        return !AllSaidIsIn(title, was, now);
    }

    private bool WriteAtOnce(string id, string title, string was, string now)
    {
        if (!_agreedNow && HeldBack(title, was, now)) return false;
        if (_pictureTurn || !Gate.Approve(id).Ok || Gate.Get(id)?.Status != ProposalStatus.Approved) return false;
        _atOnce.Add(id);
        _arWritten.Add((id, title, was, _turnNo));   // Around.cs
        // moved a second time: "改回原来的" means where it stood at first
        // "i mean the time only", behind the swap of two things: "forget it" afterwards means the swap as well (12-28)
        if (_lastAtOnce is not { } earlier || earlier.Turn < _sentenceFrom)
        {
            _rightedFrom.Clear();
            _rightedSwap = _ftRights == _sentenceFrom;
            if (_lastAtOnce is { } wrong9 && _turnNo - wrong9.Turn <= 2 && (_rightedSwap || _cwRight)) _rightedFrom.AddRange([.. _withLast, (wrong9.Id, wrong9.Title, wrong9.Was)]);
        }

        if (_lastAtOnce is { } before && before.Title == title) _movedBefore.Add((before.Id, before.Was));
        else _movedBefore.Clear();
        // all that this sentence has written before: each part of a sentence is carried out as a turn of its own ("move it to 1pm, and it's online", 12-27: "undo" took only the place back)
        if (_lastAtOnce is not { } first || first.Turn < _sentenceFrom || first.Id == id) _withLast.Clear();
        else _withLast.Add((first.Id, first.Title, first.Was));
        _lastAtOnce = (id, title, was, now, _turnNo);
        _lastOrder = _typed;
        return true;
    }

    /// <summary>The changed entry has a new row: the next sentence ("改成八点") is about that one.</summary>
    private async Task KeepChangedAsync(string title, DateTime date, string start, CancellationToken ct)
    {
        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var there = (await Schedule.ListRangeAsync(day, day, ct).ConfigureAwait(false))
            .LastOrDefault(b => (b.Start ?? string.Empty) == start && PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title == title);
        _changeWhen = there is null ? null : new ChangeWhen(new ChangeTarget(null, PlannerTools.Shown(there), date, start, there.End ?? string.Empty, Block: there), FrameClock());
    }

    private async Task KeepChangedTaskAsync(string title, string due, DateTime day, string? at, CancellationToken ct)
    {
        var there = (await Tasks.ListAsync(ct).ConfigureAwait(false)).LastOrDefault(t => !t.Done && t.Title == title && t.Due == due);
        _changeWhen = there is null ? null : new ChangeWhen(new ChangeTarget(null, title, day, at ?? string.Empty, string.Empty, Task: there), FrameClock());
    }

    /// <summary>
    /// 「撤销」, 「改回去」, "undo that", "put it back" within three turns of a change written at once: it is taken back. 「算了」 right after it may mean either, so it
    /// changes nothing and says how. Null for any other sentence, and when something else was put down since.
    /// </summary>
    private static readonly Regex CancelsSaid = new(@"^\W*(?:(?:ok(?:ay)?|no|nah|actually|hmm+|well|so|then|please|pls|oh|sorry|wait)[,.\s]+)*(?:(?:cancel|remove|delete|drop|scrap|discard|forget)(?:\s+(?:about\s+)?(?:that|it|this|that\s+(?:one|thing)|the\s+whole\s+thing))|cancel|never\s*mind|nvm)(?:\s+(?:then|please|pls|now))*\W*$"
        + @"|^\W*(?:(?:那|还是|就|好的?|嗯|不|唉)[，,\s]*)*(?:(?:取消|删掉|删除|删了|去掉|撤掉)(?:它|这个|那个|这条|那条|掉)?|(?:把)?(?:它|这个|那个|这条|那条)(?:取消|删掉|删除|删了|去掉)|算了|不要(?:了|它|这个|那个)?)(?:吧|了|啦)*\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private ChatReply? TakesBackLast(string message)
    {
        if (CardAsBefore(message) is { } card) return card;
        // 「时间还是原来那个吧」 right after a new name was given: only the name changed (12-26; the old name was brought back)
        if (message.Length <= 40 && _renamed is { } called && _lastAtOnce is { } lately && lately.Id == called.Id && _turnNo - lately.Turn <= 2 && WhenOrWhere.IsMatch(message) && !SaysDay(message) && !HourSaid.IsMatch(message)
            && (BackAgain.IsMatch(message) || StagedTruth.AsksToUndoLast(message) || Unchanged.IsMatch(message))) return FrameReply(FrameMessages.T54(called.New, lately.Now));
        // design 63, B8: whether or how it can be undone, right after a change written at once: yes, and how
        if (message.Length <= 40 && _lastAtOnce is { } done && _turnNo - done.Turn <= 3 && _lastMade is not { Turn: var later } | _lastMade?.Turn <= done.Turn && (StagedTruth.AsksIfUndone(message) || HowBack.IsMatch(message))
            && Gate.Get(done.Id) is { Status: ProposalStatus.Approved, UndoneAt: null })
            return FrameReply(FrameMessages.T240(done.Title, done.Was, done.Now));
        // "cancel it", 「取消吧」, 「算了」 right after a change that was written, or that waits: "OK. Nothing was changed." was not true. The change or the thing itself: both ways are told (12-27)
        if (message.Length <= 40 && CancelsSaid.IsMatch(message) && !StagedTruth.AsksToUndoLast(message))
        {
            if (_lastAtOnce is { } written && _turnNo - written.Turn == 1 && !(_lastMade is { } put9 && put9.Turn > written.Turn) && Gate.Get(written.Id) is { Status: ProposalStatus.Approved, UndoneAt: null })
                return FrameReply(FrameMessages.T420(written.Title, written.Now, written.Was));
            if (Gate.Pending().Where(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate }]).ToList() is [var moves] && _talkSoFar.Count > 0 && PlannerTools.SplitPlace(Field(moves.Payload, "title")).Title.Trim() is { Length: > 1 } its9
                && _talkSoFar[^1].Answer.Contains(its9, StringComparison.OrdinalIgnoreCase) && DateTime.TryParseExact(Field(moves.Payload, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to9))
                return FrameReply(FrameMessages.T421(its9, FrameMessages.When(to9, Field(moves.Payload, "start") is { Length: 5 } s9 ? s9 : null, Field(moves.Payload, "end") is { Length: 5 } e9 ? e9 : null, Field(moves.Payload, "start").Length == 0)));
        }

        if (_lastAtOnce is not { } last || _turnNo - last.Turn > 3 || _lastMade is { } made && made.Turn > last.Turn || message.Length > 40 || StagedTruth.AsksTheWay(message)
            || Gate.Get(last.Id) is not { Status: ProposalStatus.Approved, UndoneAt: null }) return null;
        // "put it back" with another thing asked about in between: that change it is, and the other thing is left out and said so (3B, 12-26)
        if (last.Turn != _turnNo - 1 && SaysBack.IsMatch(message) && CurrentFrame is { Waiting: "time" or "date" or "ampm" or "title", StagedIds.Count: 0 } between)
        {
            if (between.Title.Length > 0) _putAway = (FrameMessages.T291(between.Title), _turnNo);
            (_frame, _changeWhen) = (null, null);
        }

        // a question about something else was asked since: "不改了" answers that one
        if (last.Turn != _turnNo - 1 && _backNamed != _turnNo && (_changeAsk is { } ask && ask.Turn == _turnNo - 1 || CurrentFrame is { Waiting: not "none" } || _changeWhen is { } when && when.Target.Title != last.Title)) return null;
        if (!BackAgain.IsMatch(message) && !StagedTruth.AsksToUndoLast(message))
            return last.Turn >= _turnNo - 2 && RefusesOnly(message) ? FrameReply(_renamed is { } named && named.Id == last.Id ? FrameMessages.T270Told(named.Old, named.New) : FrameMessages.T203(last.Title, last.Now, last.Was)) : null;
        _changeWhen = null;
        // "No, do leave the clinic on Saturday", after the clinic and the dentist were moved by one sentence: that one goes back, and the other stays where it was moved to (12-27)
        if (_onlyBack is { } only && _turnNo - only.Turn is >= 0 and <= 1 && _withLast.Select(w => w.Title).Append(last.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
        {
            string? stoodAt = null;
            foreach (var (id3, title3, was3) in Enumerable.Reverse(_withLast).Prepend((last.Id, last.Title, last.Was)).Where(w => BareName(w.Item2).Equals(BareName(only.Name), StringComparison.OrdinalIgnoreCase)).ToList())
                if (Gate.Get(id3) is { Status: ProposalStatus.Approved, UndoneAt: null } && Gate.Undo(id3) is { Ok: true, Left: 0 }) stoodAt = was3;
            _onlyBack = null;
            if (stoodAt is not null)
            {
                _withLast.RemoveAll(w => BareName(w.Title).Equals(BareName(only.Name), StringComparison.OrdinalIgnoreCase));
                if (BareName(last.Title).Equals(BareName(only.Name), StringComparison.OrdinalIgnoreCase)) (_lastAtOnce, _lastChange) = (null, null);
                return FrameReply(FrameMessages.PutBack(only.Name, stoodAt));
            }
        }

        if (Gate.Undo(last.Id) is not { Ok: true, Left: 0 }) return FrameReply(FrameMessages.T204(last.Title));
        (_lastAtOnce, _lastChange) = (null, null);
        _sbUndone = (last.Id, _turnNo);
        // the order that is taken back now: "do it again" may want it after all
        _takenBack = _saidSoFar.FirstOrDefault(s => s.Turn == last.Turn) is { Text.Length: > 0 } order && order.Turn < _turnNo ? (order.Text, _turnNo) : null;
        var was = last.Was;
        if (AtFirst.IsMatch(message) || NwReader && _meant is { Typed: { Length: > 0 and <= 60 } typed9 } && AtFirst.IsMatch(typed9))
            foreach (var (id, stood) in Enumerable.Reverse(_movedBefore))
                if (Gate.Get(id) is { Status: ProposalStatus.Approved, UndoneAt: null } && Gate.Undo(id) is { Ok: true, Left: 0 }) was = stood;
                else break;
        _movedBefore.Clear();
        if (_renamed is { } had && had.Id == last.Id) return FrameReply(FrameMessages.T270Back(had.Old, was));
        var others = new List<(string Title, string Was)>();
        foreach (var (id2, title2, was2) in Enumerable.Reverse(_withLast))
        {
            if (Gate.Get(id2) is not { Status: ProposalStatus.Approved, UndoneAt: null } || Gate.Undo(id2) is not { Ok: true, Left: 0 }) break;
            if (title2 == last.Title) was = was2;
            else
            {
                others.RemoveAll(o => o.Title == title2);
                others.Insert(0, (title2, was2));
            }
        }

        _withLast.Clear();
        if (_rightedFrom.Count > 0 && (_rightedSwap || FtForgets.IsMatch(_meant?.Typed ?? _rawSaid ?? message)))
            foreach (var (id4, title4, was4) in Enumerable.Reverse(_rightedFrom))
            {
                // the change of the one was taken back when it was put right, and that of the other still stands
                if (Gate.Get(id4) is not { Status: ProposalStatus.Approved, UndoneAt: null } || Gate.Undo(id4) is not { Ok: true, Left: 0 }) continue;
                if (title4 == last.Title) was = was4;
                else
                {
                    others.RemoveAll(o => o.Title == title4);
                    others.Insert(0, (title4, was4));
                }
            }

        _rightedFrom.Clear();
        return FrameReply(string.Concat(others.Select(o => FrameMessages.PutBack(o.Title, o.Was) + "\n")) + FrameMessages.PutBack(last.Title, was));
    }

    private static readonly Regex SaysBack = new(@"\bback\b|\bundo\b|改回|换回|挪回|移回|调回|撤销|撤回|恢复|还原", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HowBack = new(@"^\W*(?:那|我|要是|想|要|请问|还|如果|改错了|后悔了|[，,\s])*(?:怎么|怎样|如何)(?:才能|能|可以|把它)*(?:撤销|撤回|改回|换回|挪回|恢复|还原|变回|退回)[^，,。！!？?\n]{0,8}\W*$|^\W*(?:(?:and|so|but|ok(?:ay)?)[\s,]+)*how\s+(?:do|can|could|to|would)\s+(?:i\s+|we\s+)?(?:undo|revert|take\s+(?:it|that|this)\s+back|(?:put|change|move|get|set)\s+(?:it|that|this)\s+back|go\s+back)\b[^.!?\n]{0,16}\W*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The changes written before the last one by the same sentence, the oldest first: "swap the dentist and the group meeting", "move it to 1pm, and it's online".</summary>
    private readonly List<(string Id, string Title, string Was)> _withLast = [];

    /// <summary>What the last written change put right, all of it: "forget it" takes back both, "undo" only the last.</summary>
    private readonly List<(string Id, string Title, string Was)> _rightedFrom = [];
    private bool _rightedSwap;

    private static readonly Regex FtForgets = new(@"\b(?:forget\s+(?:it|that|about\s+it|the\s+whole)|scrap\s+(?:it|that|the)|never\s*mind|nvm|leave\s+(?:it\s+all|everything|both|them)|don['’]?t\s+bother|as\s+(?:it|they)\s+(?:was|were)|how\s+(?:it|they)\s+(?:was|were)|cannot|can['’]?t)\b|算了|不换了|不改了|都别|别换|别改|都不|原样|照旧|照原来|当我没说|作罢", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The one of several changed things whose change is to be taken back.</summary>
    private (string Name, int Turn)? _onlyBack;

    // the turn with which the student's sentence began
    private int _sentenceFrom;

    /// <summary>The changes of the same thing written before the last one, the oldest first, with where it stood before each.</summary>
    private readonly List<(string Id, string Was)> _movedBefore = [];

    private static readonly Regex
        WhenOrWhere = new(@"时间|日期|日子|钟点|几点|哪天|地点|地方|\b(?:time|date|day|hour|place|room|when|where)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        Unchanged = new(@"没(?:有)?(?:变|改|动)|不变|一样|还是|原来|\b(?:same|still|unchanged|as\s+before)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AtFirst = new(@"原来的|原先|最初|最开始|一开始|开始那|原样|\b(?:original(?:ly)?|(?:how|where|what|when|the\s+way)\s+it\s+was|(?:at|the)\s+(?:first|beginning|start))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // the turn in which the thing to be put back was named: a question about another thing does not stand in the way
    private int _backNamed = -9;

    /// <summary>The same words after the time on a waiting card was changed: the card has its old time again and still waits.</summary>
    private ChatReply? CardAsBefore(string message)
    {
        if (_lastRevised is not { } last || _turnNo - last.Turn > 3 || _lastMade is { } made && made.Turn > last.Turn || _lastAtOnce is { } written && written.Turn > last.Turn
            || message.Length > 40 || !AsksForOldTime(message) || StagedTruth.AsksTheWay(message) || Gate.Get(last.Id) is not { Status: ProposalStatus.Pending } proposal) return null;
        if (last.Turn != _turnNo - 1 && _backNamed != _turnNo && (_changeAsk is { } ask && ask.Turn == _turnNo - 1 || CurrentFrame is { Waiting: not "none" })) return null;   // it answers what was asked since
        var note = PromptLanguage.L($"改回 {last.Was}（{AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code)}）：{message.Trim()}", $"Back to {last.Was} ({AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code)}): {message.Trim()}",
            $"Dikembalikan kepada {last.Was} ({AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code)}): {message.Trim()}");
        _lastRevised = null;
        if (!((ApprovalGate)Gate).Revise(last.Id, [new Change(proposal.Target, last.Before)], last.OldTitle, note).Ok) return FrameReply(FrameMessages.T22());
        _changeWhen = null;
        if (_renamed is { } had && had.Id == last.Id && had.New == last.Title)
        {
            if (_lastMade is var (items, _)) _lastMade = (items.Select(i => i.ProposalId == last.Id ? i with { Title = had.Old } : i).ToList(), _turnNo);
            if (_frame is { } f && f.StagedIds.Contains(last.Id)) f.Title = had.Old;
            return FrameReply(FrameMessages.T270Back(had.Old, last.Was));
        }

        return FrameReply(FrameMessages.T207(last.Title, last.Was));
    }

    /// <summary>For the tests: the sentence asks for the time from before the change.</summary>
    public static bool AsksForOldTime(string said) => BackAgain.IsMatch(said) || StagedTruth.AsksToUndoLast(said);

    private const string OldTime = @"(?:(?:how|what|where|when|as|the\s+way)\s+it\s+was(?:\s+(?:before|at\s+first|originally))?|(?:the\s+)?(?:old|original|previous)\s+(?:time|date|day|one)|before)";

    private static readonly Regex BackAgain = new(
        @"^\W*(?:(?:不对|不是|错了|(?:弄|改|搞)错了|等等|算了|不行|还是|那|请|麻烦你?|帮我|给我|能不能|可以|能)[，,。！!\s]*)*(?:把)?(?:它|这个|那个|这条|那条|刚才那个|刚才那条|时间|日期)?"
        + @"(?:(?:改|换|调|挪|移|变|放|恢复|还原|退)(?:回去|回来|回(?:到)?原来的?(?:时间|日期|日子|那天|样子)?|回原样)|(?:恢复|还原)(?:一下)?|(?:保持|按|用|就)?原来(?:的(?:时间|日期|日子|那天)?|那天|那个时间)(?:就好|就行)?|别改了|不改了|不要改了?)"
        + @"(?:吧|了|吗|好吗|可以吗)?\W*$"
        + @"|^\W*(?:(?:no|sorry|wait|oops|actually|please|can\s+you|could\s+you|ok(?:ay)?|never\s*mind|nvm|nah|hmm+|forget\s+(?:it|that)|scratch\s+that|on\s+second\s+thoughts?|you\s+know\s+what|just)[\s,.!]+)*(?:(?:change|move|put|set|switch|bring)\s+(?:it|that|this)\s+back(?:\s+(?:to\s+)?" + OldTime + ")?"
        + @"|(?:go\s+back|keep(?:\s+it)?|leave\s+it)\s+(?:to\s+|at\s+)?" + OldTime + @")(?:[\s,]+please)?\W*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}

public static partial class FrameMessages
{
    internal static string BackLine() => PromptLanguage.A($"改错了就点卡片上的「{InterfaceNames.UndoOne}」，或者说「撤销」。", $" If that is wrong, press \"{InterfaceNames.UndoOne}\" on the card, or say \"undo\".",
        $" Jika tersilap, klik \"{InterfaceNames.UndoOne}\" pada kad itu, atau taip \"undo\".");

    /// <summary>Design 63, B8: asked whether or how the last change can be undone.</summary>
    public static string T240(string title, string was, string now) => PromptLanguage.A(
        $"能。「{Bare(title)}」刚从 {was} 改到 {now}：点那张卡片上的「{InterfaceNames.UndoOne}」，或者直接说「撤销」，就改回 {was}。",
        $"Yes. \"{Bare(title)}\" was just moved from {was} to {now}: press \"{InterfaceNames.UndoOne}\" on that card, or say \"undo\", and it goes back to {was}.",
        $"Boleh. \"{Bare(title)}\" baru diubah daripada {was} kepada {now}: klik \"{InterfaceNames.UndoOne}\" pada kad itu, atau taip \"undo\", dan masanya kembali kepada {was}.");

    /// <summary>What the student moved is written at once (the user's rule of 12-24).</summary>
    public static string T201(string title, string was, string now, bool task = false) => (task
        ? PromptLanguage.A($"已改好：「{Bare(title)}」的截止现在是 {now}（原来是 {was}）。", $"Done: \"{Bare(title)}\" is now due {now} (it was {was}).", $"Sudah diubah: tarikh akhir \"{Bare(title)}\" kini {now} (asalnya {was}).")
        : PromptLanguage.A($"已改好：「{Bare(title)}」现在是 {now}（原来是 {was}）。", $"Done: \"{Bare(title)}\" is now on {now} (it was {was}).", $"Sudah diubah: \"{Bare(title)}\" kini pada {now} (asalnya {was}).")) + BackLine();

    public static string T202(string title, string when, string place) => PromptLanguage.A($"已改好：「{Bare(title)}」的地点现在是 {place}，时间不变（{when}）。",
        $"Done: \"{Bare(title)}\" is now {PlaceEn(place)}. The time stays the same ({when}).", $"Sudah diubah: \"{Bare(title)}\" kini di {place}. Masanya kekal sama ({when}).") + BackLine();

    public static string T203(string title, string now, string was) => PromptLanguage.A($"「{Bare(title)}」已经改到 {now} 了。要改回 {was}，点卡片上的「{InterfaceNames.UndoOne}」，或者说「撤销」。",
        $"\"{Bare(title)}\" is on {now} now. To go back to {was}, press \"{InterfaceNames.UndoOne}\" on the card, or say \"undo\".",
        $"\"{Bare(title)}\" kini pada {now}. Untuk kembali kepada {was}, klik \"{InterfaceNames.UndoOne}\" pada kad itu, atau taip \"undo\".");

    /// <summary>12-24: the same words after the time on a waiting card was changed.</summary>
    public static string T207(string title, string was) => PromptLanguage.A($"「{Bare(title)}」已改回 {was}，还在待确认里。", $"\"{Bare(title)}\" is back to {was}; still waiting to be confirmed.",
        $"\"{Bare(title)}\" dikembalikan kepada {was}; masih menunggu untuk disahkan.");

    public static string T204(string title) => PromptLanguage.A($"「{Bare(title)}」后来又改过，没有改回去。要改成什么时候，直接说日子和钟点就行。",
        $"\"{Bare(title)}\" was changed again since, so it was not put back. Say the day and the time it should have.",
        $"\"{Bare(title)}\" telah diubah lagi selepas itu, jadi masanya tidak dikembalikan. Sebut hari dan masa yang anda mahu.");
}
