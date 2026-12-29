using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// A picture in the chat (proposal UC03; design 07): the local vision model turns it into text, the text goes into the
/// turn as reference only, and the program alone may stage the one dated item it describes. The picture is never kept; the text read
/// from it is, with the reader's other read pages (design 48, 4-9 R6), until the student clears them.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private readonly SemaphoreSlim _oneImage = new(1, 1);

    /// <summary>The local vision model (set by the app); null: pictures cannot be read in this build.</summary>
    public IVisionModel? Vision { get; set; }

    /// <summary>Design 22a, G7.1: the text reader that ships with the program (read first; <see cref="Vision"/> is the second source).</summary>
    public IVisionModel? Ocr { get; set; }

    /// <summary>G7.2: the last picture's bytes and words, in memory only, for 「换一种方式重读」; a new picture or 新对话 replaces them.</summary>
    private byte[]? _lastPicture;
    private string _lastPictureWords = string.Empty;

    /// <summary>Asked fresh each time (R7); null when no vision model is attached.</summary>
    public VisionAvailability? ProbeVision() => Vision?.Probe();

    public Task<ImageReading> ReadImageAsync(byte[] png, CancellationToken ct = default) => ReadImageAsync(png, ImageText.ReadTimeout, ct);

    /// <summary>
    /// R8–R10: one picture at a time, 180 s at most, the five ends; the bytes are not written. Design 22a, G7: the reader that ships
    /// with the program reads first; the vision model in Ollama reads when that text holds no dated item or nothing was read (G8:
    /// a source that fails hands over at once); both reading nothing is said with the reason of each (G7.3).
    /// </summary>
    public async Task<ImageReading> ReadImageAsync(byte[] png, TimeSpan limit, CancellationToken ct = default)
    {
        _lastPicture = png;
        await _oneImage.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // design 48, 4-9, R6: the same picture again: the words read then, and the dates counted afresh
            if (ReadBefore(png) is { } before) return before;
            return Kept(png, await ReadFreshAsync(png, limit, ct).ConfigureAwait(false));
        }
        finally
        {
            _oneImage.Release();
        }
    }

    /// <summary>
    /// R6: what this picture said when it was read before, from the reader's own store (<see cref="ReaderOcrStore"/>, on this computer only), by the
    /// SHA-256 of its bytes. The built-in reader's text with no dated item is read again when a vision model is there, as the first time.
    /// </summary>
    private ImageReading? ReadBefore(byte[] png)
    {
        if (!ReaderOcrStore.Load(Root, KeyOf(png)).TryGetValue(1, out var kept)) return null;
        if (kept.Model == ImageText.BuiltInReader && !HasDatedItem(kept.Text) && Vision?.Probe() == VisionAvailability.Ready) return null;
        return new ImageReading(ImageReadOutcome.Read, kept.Text, false, kept.Model, 0) { Reused = true };
    }

    private ImageReading Kept(byte[] png, ImageReading reading)
    {
        if (!reading.Ok || reading.Truncated) return reading;
        try { ReaderOcrStore.Save(Root, KeyOf(png), 1, reading.Text, reading.Model); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* read again next time */ }
        return reading;
    }

    private static string KeyOf(byte[] png) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png)).ToLowerInvariant();

    private async Task<ImageReading> ReadFreshAsync(byte[] png, TimeSpan limit, CancellationToken ct)
    {
        if (Ocr is not { } ocr || ocr.Probe() != VisionAvailability.Ready) return await ReadWithAsync(Vision, png, limit, ct).ConfigureAwait(false);
        var first = await ReadWithAsync(ocr, png, ImageText.OcrTimeout, ct).ConfigureAwait(false);
        if (first.Outcome == ImageReadOutcome.Cancelled || first.Ok && HasDatedItem(first.Text)) return first;
        var second = await ReadWithAsync(Vision, png, limit, ct).ConfigureAwait(false);
        if (second.Outcome == ImageReadOutcome.Cancelled) return second;
        if (second.Ok && (!first.Ok || HasDatedItem(second.Text))) return second;
        if (first.Ok) return first;   // the built-in text stands: the vision model found no more, or is not there
        return second with { Tried = first };
    }

    /// <summary>G7.2: the text holds at least one item with a date (with or without a time, past or not).</summary>
    private bool HasDatedItem(string text)
    {
        var scan = ImageEvents.Find(text, FrameClock().Date);
        return scan.All.Count > 0 || scan.Past is not null || scan.DateOnly is not null;
    }

    /// <summary>What of a picture is offered: the items with a clock time and the last one passed; with none of these, the items with only a date (22a P6, C06: T2 once one is chosen).</summary>
    public static List<ImageEventCandidate> OfferedOf(ImageEventScan scan)
    {
        var candidates = scan.All.Take(9).Concat(scan.Past is { } past ? [past] : Array.Empty<ImageEventCandidate>()).ToList();
        return candidates.Count == 0 ? scan.Undated.ToList() : candidates;
    }

    /// <summary>12-24 ruling: "今晚12点" of a picture or a notice is on the next day, and the answer says which day that is.</summary>
    private static List<string> NightsOf(IEnumerable<ImageEventCandidate> offered) =>
        offered.Where(c => ImageEvents.NightOf(c) is not null).Select(c => FrameMessages.T101(ImageEvents.NightOf(c)!, c.Date, c.Start)).Distinct().Take(3).ToList();

    /// <summary>12-24: the days still to come that are in none of the items offered, as the picture writes them, three at most.</summary>
    private static List<string> DaysAlone(ImageEventScan scan, List<ImageEventCandidate> offered) =>
        offered.Any(c => c.Start.Length == 0) ? [] : scan.Undated.Where(u => u.Words.Any(char.IsDigit) && offered.All(c => c.Date.Date != u.Date.Date)).DistinctBy(u => u.Date.Date).Select(u => u.Words.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();

    /// <summary>One source, one picture: the five ends (R8–R10).</summary>
    private static async Task<ImageReading> ReadWithAsync(IVisionModel? source, byte[] png, TimeSpan limit, CancellationToken ct)
    {
        var state = source?.Probe();
        if (source is null || state != VisionAvailability.Ready)
            return new ImageReading(ImageReadOutcome.Unavailable, string.Empty, false, source?.ActiveModel ?? string.Empty, 0,
                state?.ToString() ?? "none");

        var Vision = source;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(limit);
        try
        {
            var reading = await Vision.ReadAsync(PromptCatalog.Render(PromptKeys.ImageTranscribe), png, ImageText.MaxTokens, timeout.Token)
                .WaitAsync(limit, ct).ConfigureAwait(false);
            if (ImageText.KeptThinking(reading.Text, reading.Truncated, reading.ThinkingChars))
                return new ImageReading(ImageReadOutcome.KeptThinking, string.Empty, true, Vision.ActiveModel, clock.ElapsedMilliseconds);
            var text = ImageText.Clean(reading.Text);
            return ImageText.IsNothing(text)
                ? new ImageReading(ImageReadOutcome.NothingRead, string.Empty, false, Vision.ActiveModel, clock.ElapsedMilliseconds)
                : new ImageReading(ImageReadOutcome.Read, text, reading.Truncated, Vision.ActiveModel, clock.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new ImageReading(ImageReadOutcome.Cancelled, string.Empty, false, Vision.ActiveModel, clock.ElapsedMilliseconds);
        }
        catch (Exception) when (clock.Elapsed >= limit || timeout.IsCancellationRequested)
        {
            timeout.Cancel();
            return new ImageReading(ImageReadOutcome.TimedOut, string.Empty, false, Vision.ActiveModel, clock.ElapsedMilliseconds) { Limit = limit };
        }
        catch (Exception ex)
        {
            return new ImageReading(ImageReadOutcome.Failed, string.Empty, false, Vision.ActiveModel, clock.ElapsedMilliseconds, ex.Message);
        }
    }

    /// <summary>G7.2: 「换一种方式重读」: the last picture again, by the vision model in Ollama, with the words sent with it.</summary>
    private async Task<ChatReply> RereadAsync(CancellationToken ct)
    {
        if (_lastPicture is not { } png) return ChatReply.Of(FrameMessages.Expired()) with { ByProgram = true };
        ImageReading reading;
        await _oneImage.WaitAsync(ct).ConfigureAwait(false);
        try { reading = await ReadWithAsync(Vision, png, ImageText.ReadTimeout, ct).ConfigureAwait(false); }
        finally { _oneImage.Release(); }
        // design 48, 4-9: this reading is the picture's now, and whether it was pasted does not change
        return await ChatReplyWithImageAsync(_lastPictureWords, Kept(png, reading) with { Pasted = _lastImage?.Pasted == true }, followUp: false, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// A message with a picture already read (design 07, 6.3): the ends that read nothing say so and record nothing; the
    /// student's own words alone decide whether it is a question or a change (R12); the program stages at most one item.
    /// </summary>
    public Task<ChatReply> ChatReplyWithImageAsync(string userMessage, ImageReading image, CancellationToken ct = default) =>
        ChatReplyWithImageAsync(userMessage, image, pictureName: null, ct);

    /// <summary>The same with the picture's file name, saved with the message (design 32, R6).</summary>
    public Task<ChatReply> ChatReplyWithImageAsync(string userMessage, ImageReading image, string? pictureName, CancellationToken ct = default) =>
        KeptAsync(userMessage, PictureOf(pictureName, image), () =>
            WithClashesAsync(() => ChatReplyWithImageAsync(userMessage, image, followUp: false, ct), AnswerLanguage.Of(userMessage), ct), ct); // design 31, R12

    /// <summary>
    /// Design 07, R17: the last picture of this conversation, for the next message, in memory only, until a new picture, 新对话 or the program ends.
    /// (The text read from it is also in the reader's store, by the picture's content: design 48, 4-9 R6.)
    /// </summary>
    private ImageReading? _lastImage;

    // design 40, R32 (C16): no single 图 any more: 地图, 试图, 意图, 导图, 图书馆 and 把图上传 do not name a picture; the English words
    // are unchanged. The same words whether the intent frame is on or not.
    private static readonly System.Text.RegularExpressions.Regex AboutPicture = new(
        @"图片|截图|照片|(?<![地插意构蓝拼导试企])图(?:里|中|上(?!传))|(?:这|那|上|刚才?发?的?)(?:一)?张图|\b(?:image|picture|screenshot|photo)s?\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// R17: a message without a picture asks on about the last one (a follow-up, or it names a picture). Design 40, R33 (C16): a
    /// follow-up with no picture word in which the program reads a date or a clock time and that asks for a change ("还有周三下午三点的
    /// 小组会也加上") is a new thing for the intent frame, not a question about the picture; so is one the rules read as a statement
    /// with a time that has both a date and a clock time and no word pointing at one of the picture's things ("然后周五下午两点开会",
    /// Fable's ruling of 12-17 on C16).
    /// </summary>
    public bool AsksAboutLastPicture(string message) =>
        _lastImage is not null && !string.IsNullOrWhiteSpace(message) && !IsChoiceLabel(message)
        // 「那几个我都想去」 with 「要加哪条？」 open answers the list, and asks nothing of the picture
        && !(CurrentFrame is { Waiting: "which", Source: "image" } && !AboutPicture.IsMatch(message) && !ApAsks(message) && message.TrimEnd() is var asked && !asked.EndsWith('?') && !asked.EndsWith('？') && !asked.EndsWith('呢'))
        && (AboutPicture.IsMatch(message) && !ApAnyPicture.IsMatch(message) && !ApPageNamed && (_onPicture || _meant is not { Typed: { Length: > 0 } typed } || AboutPicture.IsMatch(typed)) || _onPicture && IsFollowUp(message) && !ApOnlySays(message) && !ApWrites(message) && !ApOfProgram.IsMatch(message) && !NewThingWithTime(message));

    // Fable 12-17 on C16: words pointing at one of the things in the picture ("周五两点那个", "the first one"); with one of them a
    // sentence stays on the picture
    private static readonly System.Text.RegularExpressions.Regex PointsAtOne = new(
        @"[这那哪]一?个|第几个|第[一二三四五六七八九十]个|(?<![A-Za-z])(?:this|that|which|the\s+(?:first|second|third|last))\s+one(?![A-Za-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 40, R33: a date or a clock time read in the whole sentence, and the sentence asks for a change. Fable 12-17 on C16: or
    /// the rules read it as a statement with a time (a question never is one), it has both a date and a clock time, and no word in
    /// it points at one of the picture's things. A sentence ending in 呢 asks ("那周三下午三点呢") though the rules find no question
    /// word in it, so it stays a question about the picture, as Fable's "a question never is one" means.
    /// </summary>
    private bool NewThingWithTime(string message)
    {
        var dated = ImageEvents.DatesIn(message, TurnClock.Today).Count > 0;
        var timed = IntentFrame.AllTimes(message).Count > 0;
        if ((dated || timed) && IsChangeRequest(message)) return true;
        return dated && timed && !PointsAtOne.IsMatch(message) && !message.Trim().TrimEnd('？', '?', ' ').EndsWith('呢')
               && RequestClassifier.ByRules(message, q => Manual.SearchGuide(q)) is { Basis: "statement-with-time" };
    }

    /// <summary>The follow-up turn (R17): the same handling as a picture turn (R14), with "used the text of the picture before".</summary>
    private Task<ChatReply> FollowUpOnPictureAsync(string message, CancellationToken ct) =>
        ChatReplyWithImageAsync(message, _lastImage!, followUp: true, ct);

    private async Task<ChatReply> ChatReplyWithImageAsync(string userMessage, ImageReading image, bool followUp, CancellationToken ct)
    {
        using var clock = TurnClock.Use(FrameClock());   // design 22a, G9
        if (InCurrentConversation()) (_onPicture, _usedPicture) = (true, true);
        var before = Gate.Pending().Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        _pictureTurn = true; // what a picture says waits, also when it is one line ("CAT201 lecture moved to Friday")
        ChatReply reply;
        try
        {
            reply = await ChatReplyWithImageCoreAsync(userMessage, image, followUp, ct).ConfigureAwait(false);
        }
        finally
        {
            _pictureTurn = false;
        }

        // line F's ruling 12-10 18:20: whichever way a card was staged this turn (the picture's own, the intent frame's), the answer
        // carries it, so the window shows 去待确认 beside the card's buttons
        if (reply.ImageProposalId is null
            && Gate.Pending().LastOrDefault(p => !before.Contains(p.Id) && p.Changes.Any(c => c.Target == PlannerTools.TargetScheduleAdd)) is { } fresh)
            reply = reply with { ImageProposalId = fresh.Id };
        // design 22a, G7.2: read by the built-in reader and a vision model is there: one more button reads it that way
        if (followUp || !image.Ok || image.Model != ImageText.BuiltInReader || Vision?.Probe() != VisionAvailability.Ready) return reply;
        var actions = Offer([.. reply.Actions ?? [], new ChatAction(ImageMessages.RereadButton(), "img:reread")]);
        // a button that only sends its words back has no action: it stays in front of the new one
        return reply with { Actions = actions, Choices = [.. reply.Actions is null ? reply.Choices ?? [] : [], .. actions.Select(a => a.Label)] };
    }

    private async Task<ChatReply> ChatReplyWithImageCoreAsync(string userMessage, ImageReading image, bool followUp, CancellationToken ct)
    {
        // design 25, S5: the program's sentences in this answer follow the question's language
        using var answerIn = PromptLanguage.AnswerIn(AnswerLanguage.Of(userMessage), userMessage);
        switch (image.Outcome)
        {
            case ImageReadOutcome.Cancelled: return ChatReply.Of(ImageMessages.Cancelled());
            // design 22a, G7.3 and T34: why it was not read, and two ways on (no second source yet: 8.4 is not done)
            case ImageReadOutcome.TimedOut or ImageReadOutcome.NothingRead or ImageReadOutcome.KeptThinking or ImageReadOutcome.Failed
                or ImageReadOutcome.Unavailable:
            {
                IReadOnlyList<ChatAction> ways = [new(ImageMessages.PasteButton(), "img:paste"), new(ImageMessages.ManualButton(), "img:manual")];
                return ChatReply.Of(ImageMessages.T34(image)) with { Actions = Offer(ways), Choices = ways.Select(a => a.Label).ToList() };
            }
        }

        // decided on the typed words, before an empty message becomes the default question (design 07, 11)
        var typed = (userMessage ?? string.Empty).Trim();
        var onlyPicture = typed.Length == 0;
        var wantsChange = onlyPicture || IsChangeRequest(typed);
        if (!followUp && InCurrentConversation())   // design 32, R9: not into another conversation
        {
            (_lastImage, _imageTurn) = (image, _turnNo);   // R17: kept for the next message, in memory only
            _guided = null;   // design 47, 3-8 R1
            (_wrote, _last) = (null, default);   // design 57, R12
            _lastPictureWords = userMessage ?? string.Empty;
        }
        _whichChoice = null;   // review round 3: a listing is answered by the next message only
        var notes = new List<string>
        {
            followUp
                ? PromptLanguage.A("参考了刚才那张图片的文字。", "Used the text of the picture you sent before.")
                : image.Reused ? ImageMessages.ReusedNote(image.Text.Length)
                : ImageMessages.ReadNote(image.Model, image.Text.Length, image.ElapsedMs / 1000.0),
        };
        var block = ImageText.Block(image.Text, out var clipped);
        if (clipped) notes.Add(ImageMessages.Clipped());

        // F12: the one item with a date and a time, staged by the program, never by a model
        string? staged = null;
        string? stagedSentence = null;
        var today = FrameClock().Date;
        // design 48, 4-9: "昨天老师发的，帮我加进日历" says when the message was sent; it is not the day of the item
        var sentSaid = MessageDays.SentSaid(typed, today);
        var asks = sentSaid is { } told ? typed.Replace(told.Words, " ", StringComparison.Ordinal).Trim() : typed;
        if (!followUp) _lastDays = new PictureDays(image.Pasted);
        if (sentSaid is { } sentOn) _lastDays = _lastDays with { Said = sentOn.Day };
        var scan = ImageEvents.Find(image.Text, today, "image", _lastDays);
        // design 22a, G1: what was read is shown to the student, whatever happens next
        if (!followUp) notes.Add(FrameMessages.PictureText(image.Text));
        // design 22a, G2–G4, P3, P4: every item is a candidate with a button. Nothing is staged unless the student asked, and
        // never "the first one" of several. The word list is the floor (it never blocks); the local model widens it by context
        IReadOnlyList<ChatAction>? pictureActions = null;
        var frameTimedOut = false;   // V14 (b): the frame call ran out of time
        if (!followUp)
        {
            var candidates = OfferedOf(scan);
            if (AllOff(scan, WorkNow.Lines(image.Text), today) is { } off)
            {
                // a class that is off gets no button and no card
                if (!onlyPicture && (wantsChange || NamesAction(typed) && !IsQuestionForm(typed)))
                {
                    // design 48, 4-4 R6: the calendar has it: a card takes it off, or the student says which one it is
                    if (await NoticeChangeAsync(image.Text, "image", null, ct).ConfigureAwait(false) is { } taken)
                    {
                        RecordRequest(typed, new Trace { Model = "program:frame" }, taken.Answer, null);
                        return taken with { Notes = [.. notes, .. taken.Notes] };
                    }

                    RecordRequest(typed, new Trace { Model = "program:frame" }, off, null);
                    return FrameReply(off) with { Notes = notes };
                }

                notes.Add(off);
                (candidates, wantsChange) = ([], false);
            }

            // 12-24: asked to put a week's timetable down: said plainly, with a model or without one
            if (!onlyPicture && candidates.Count == 0 && scan.Undated.Count == 0 && scan.Past is null && PictureLines.WeekTable(image.Text)
                && (wantsChange || NamesAction(typed) && !IsQuestionForm(typed)))
            {
                RecordRequest(typed, new Trace { Model = "program:frame" }, FrameMessages.T159(), null);
                return FrameReply(FrameMessages.T159()) with { Notes = notes };
            }

            var open = NewFrame("image", typed, notice: image.Text);
            open.Candidates.AddRange(candidates);
            if (onlyPicture)
            {
                wantsChange = false;   // G3: a picture alone stages nothing
                pictureActions = candidates.Count > 0 ? Offer(CandidateActions(open, leave: false)) : null;
                if (DaysAlone(scan, candidates) is { Count: > 0 } left) notes.Add(FrameMessages.T151(left));
                notes.AddRange(NightsOf(candidates));
            }
            else if (ApLooks.IsMatch(LocalMalay.KnownForm(typed) ?? typed) && await ApItemsToldAsync(typed, candidates, look: true, ct).ConfigureAwait(false) is { } looked)
            {
                if (DaysAlone(scan, candidates) is { Count: > 0 } left) looked = looked with { Answer = looked.Answer + "\n\n" + FrameMessages.T151(left) };
                RecordRequest(typed, new Trace { Model = "program:frame" }, looked.Answer, null);
                return looked with { Notes = [.. notes, .. looked.Notes] };
            }
            else if (candidates.Count > 0)
            {
                IntentFrameValue? frame = null;
                if (ClassifyByModel && OnDevice.Reasoning(Models) is not null)
                {
                    var call = await FrameAsync(asks, null, candidates.Select(CandidateLine).ToList(), true, null, today, ct).ConfigureAwait(false);
                    if (call.Frame is { } raw) frame = IntentFrame.Check(raw, asks, candidates.Count);
                    // 12-17 Fable on V14 (a): no frame (the model too slow, or broken): words that ask to do something and are no
                    // question are an add, the old way without a frame ("加一下" is not lost because the model was slow)
                    else if (NamesAction(typed) && !IsQuestionForm(typed)) wantsChange = true;
                    frameTimedOut = call.Failure == "timeout";
                }

                wantsChange = wantsChange || frame?.Act is "add" or "pick" or "supply" or "change";
                if (wantsChange && await PictureItemsAsync(open, asks, frame, today, ct).ConfigureAwait(false) is { } done)
                {
                    // design 22a, section 9 (line F 12-10): the item has passed and the student asked something else too: T9
                    // first, then the model answers only that half, through StagedTruth; with no model on this computer T9 alone
                    if (open.Waiting == "past" && QuestionHalf(typed) is { } half && OnDevice.Reasoning(Models) is not null)
                    {
                        var halfTrace = new Trace { ImageBlock = block };
                        var more = await ChatCoreAsync(half, new RouteDecision(RequestRoute.Other, "picture", false, true, true), halfTrace, ct).ConfigureAwait(false);
                        var extra = StagedTruth.Strip(StagedTruth.StripCalendarTalk(more.Answer)).Trim();
                        if (extra.Length > 0) done = done with { Answer = done.Answer + "\n" + extra };
                    }

                    done = LeadNote(typed, done);
                    if (NightsOf(candidates) is { Count: > 0 } nights) done = done with { Answer = done.Answer + "\n" + string.Join("\n", nights) };
                    if (DaysAlone(scan, candidates) is { Count: > 0 } left) done = done with { Answer = done.Answer + "\n\n" + FrameMessages.T151(left) };
                    RecordRequest(typed, new Trace { Model = "program:frame" }, done.Answer, null);
                    return done with { Notes = [.. notes, .. done.Notes] };
                }
            }
        }
        else if (onlyPicture) wantsChange = false;
        else if (!wantsChange && ApWorth.IsMatch(typed) && !ApHasWorth.IsMatch(image.Text))
        {
            // the 2B sent the student to a teacher whose name it had made up (12-29)
            _apTook = _sentenceFrom;
            RecordRequest(typed, new Trace { Model = "program:frame" }, FrameMessages.T480(), null);
            return FrameReply(FrameMessages.T480());
        }
        else if (await ApItemsToldAsync(typed, OfferedOf(scan), look: false, ct).ConfigureAwait(false) is { } itsItem)
        {
            _apTook = _sentenceFrom;
            RecordRequest(typed, new Trace { Model = "program:frame" }, itsItem.Answer, null);
            return itsItem;
        }
        else if (wantsChange && scan.All.Count > 1 && OfferedOf(scan) is { Count: > 1 } offered0)
        {
            // "can you add them", said a turn later, goes the same way as with the picture: all of them, the one that is named, or the list with its buttons
            var again = CurrentFrame is { Source: "image" } f0 && f0.Candidates.Select(c => c.Title).SequenceEqual(offered0.Select(c => c.Title), StringComparer.Ordinal) ? f0 : NewFrame("image", typed, notice: image.Text);
            if (again.Candidates.Count == 0) again.Candidates.AddRange(offered0);
            if (await PictureItemsAsync(again, asks, null, today, ct).ConfigureAwait(false) is { } done0)
            {
                _apTook = _sentenceFrom;
                RecordRequest(typed, new Trace { Model = "program:frame" }, done0.Answer, null);
                return done0;
            }
        }

        // review 12-07: the student's date (and, round 3, the title words that set one item apart) names one of the picture's
        // items: that one, with no question
        var saidDate = wantsChange && !onlyPicture ? SaidDate(asks, FrameClock().Date) : null;
        var (picked, choose) = wantsChange && !onlyPicture ? Resolve(asks, scan.All, saidDate) : (null, null);
        // design 48, 4-9: the one item's day hangs on a day the picture does not tell, and the student gave the day of the item
        if (picked is null && choose is null && saidDate is { } own && scan.All is [{ Sent: not null } open1]) picked = OnSaidDay(open1, own.Date, own.Words);
        // #19: the student named a day and the picture another: ask first, stage nothing yet
        if (picked is null && choose is null && saidDate is { } said && (scan.First ?? scan.Past) is { } seen && said.Date.Date != seen.Date.Date)
        {
            var ask = AskDate(seen, said.Date, said.Words, "image", FrameClock().Date, notes);
            RecordRequest(typed, new Trace { Model = "program:item" }, ask.Answer, null);
            return ask;
        }

        // review 12-07 (#11): several items and the words name none, or more than one, of them: stage nothing and list them
        // (round 3: kept in memory for the next message only); a bare "帮我加进日历" still stages the first
        if (choose is not null)
        {
            _whichChoice = choose;
            var which = ChatReply.Of(ImageMessages.WhichOne(choose, FrameClock().Date)) with { ByProgram = true, Notes = notes };
            RecordRequest(typed, new Trace { Model = "program:item" }, which.Answer, null);
            return which;
        }

        // design 48, 4-9, R3: the message's day first, then the rest
        if (wantsChange && (picked ?? scan.First ?? scan.Undated.FirstOrDefault(u => u.Sent is not null) ?? (scan.Past is { Sent: not null } ? scan.Past : null)) is { Sent: not null } unsettled
            && await AskSentFirstAsync([unsettled], scan.All.Count > 0 ? scan.All : scan.Undated, typed, ct).ConfigureAwait(false) is { } dayAsked)
        {
            RecordRequest(typed, new Trace { Model = "program:frame" }, dayAsked.Answer, null);
            return dayAsked with { Notes = [.. notes, .. dayAsked.Notes] };
        }

        // C06 ruling 5 (Fable 12-17): the item to stage has a date and a weekday that disagree (a follow-up message comes this way):
        // T10 with its two buttons, as the frame asks; never put under To confirm on the written date without asking
        if (wantsChange && (picked ?? scan.First) is { } first && await AskClashFirstAsync(first, scan.All, typed, "image", ct).ConfigureAwait(false) is { } clashAsked)
        {
            RecordRequest(typed, new Trace { Model = "program:frame" }, clashAsked.Answer, null);
            return clashAsked with { Notes = [.. notes, .. clashAsked.Notes] };
        }

        string? notStaged = null;
        if (wantsChange)
        {
            var (note, proposalId) = await StageImageItemAsync(scan, ct, picked).ConfigureAwait(false);
            if (proposalId is null) notStaged = note;
            else stagedSentence = note;
            staged = proposalId;
        }
        else if (scan.First is { } hint && pictureActions is null)
        {
            notes.Add(ImageMessages.Hint(FrameMessages.WhenOf(hint with { EndAssumed = true }, saidEnd: true, FrameClock().Date)));
        }

        // 12-07: "帮我添加进去" alone: the program's sentence is the answer, no model is asked (a small model answered a bare
        // refusal; review round 3: a 7B model added "请确认是否继续添加此安排。" before the staged sentence); words that also
        // ask something go to the model with the reason
        var programSentence = notStaged ?? stagedSentence;
        var answeredByProgram = programSentence is not null && !onlyPicture && OnlyAsksToAdd(asks);
        if (notStaged is not null && !answeredByProgram) notes.Add(notStaged);

        var trace = new Trace { ImageBlock = block, ImageStaged = staged is not null, ImageNotStaged = answeredByProgram ? null : notStaged };
        if (staged is not null && Gate.Get(staged) is { } proposal) trace.Staged.Add(proposal);
        trace.Retrieved.Add(PromptLanguage.L($"图片文字（{image.Text.Length} 字）：", $"Text from the picture ({image.Text.Length} characters): ", $"Teks daripada gambar ({image.Text.Length} aksara): ")
                            + Clipped(image.Text, RecordedSnippet));

        ChatReply reply;
        if (answeredByProgram)
        {
            reply = ChatReply.Of(programSentence!) with { ByProgram = true };
            trace.Model = "program:image";
        }
        else if (Models.Resolve(ModelRole.Reasoning) is StandbyModelProvider)
        {
            reply = ChatReply.Of(ImageMessages.NoModel()) with { ByProgram = true };
            trace.Model = "program:image";
        }
        // a picture sent without a word, and its text is little more than its items: the program tells them (12-29: one model left a room out, the other "will now add these")
        else if (onlyPicture && OfferedOf(scan) is { Count: >= 1 and <= 5 } offeredNow && image.Text.Split('\n').Count(l => l.Trim().Length > 1) <= offeredNow.Count * 2 && await ApItemsToldAsync(string.Empty, offeredNow, look: true, ct).ConfigureAwait(false) is { } itsItems)
        {
            reply = itsItems;
            trace.Model = "program:image";
        }
        else
        {
            var question = onlyPicture ? ImageMessages.DefaultQuestion() : typed;
            // 22a 9.1 (line F 12-10): a turn with only a picture is answered from its words; the tool loop looks nothing up for it
            var decision = new RouteDecision(RequestRoute.Other, onlyPicture ? "picture-only" : "picture", false, true, !wantsChange);
            reply = await ChatCoreAsync(question, decision, trace, ct).ConfigureAwait(false);
            if (!reply.ByProgram && reply.ServedBy is null && trace.Model is { } model) reply = reply with { ServedBy = model, FellBack = trace.FellBack };
            // the model kept asking for tools it does not have: what the program read is told instead of nothing (12-29)
            if (trace.NoAnswer && !wantsChange && await ApItemsToldAsync(typed, OfferedOf(scan), look: true, ct).ConfigureAwait(false) is { } instead) reply = instead with { Notes = reply.Notes, ByProgram = false };
            // the model gave one item of the picture the day or the room of another (2B, 12-29: both on 6 January): what the program read is told
            else if (!reply.ByProgram && !wantsChange && (PictureSaid.Wrong(reply.Answer, OfferedOf(scan)) || onlyPicture && PictureSaid.Misses(reply.Answer, OfferedOf(scan))) && await ApItemsToldAsync(typed, OfferedOf(scan), look: true, ct).ConfigureAwait(false) is { } read9)
            {
                NoteMeant("the model's words about the picture do not fit what was read in it");
                reply = read9 with { Notes = reply.Notes, ByProgram = false };
            }
        }

        // #19: the closing sentence about what was staged is the program's; a model's "already confirmed" goes
        if (answeredByProgram || (reply.ByProgram && stagedSentence is null))
        {
            // the program's own answer stays as it is
        }
        else if (stagedSentence is not null)
            reply = reply with { Answer = StagedTruth.Append(StagedTruth.StripForStaged(reply.Answer, image.Text), stagedSentence) };   // S6-2 (12-17)
        // review 12-07: nothing was staged and a model answered: its "已经帮你加入日历了" or promise goes, the program's reason closes;
        // user test 12-07: so do its sentences about the calendar ("请确保你已经查看了日历上的安排" from the built-in 1.5B)
        else if (notStaged is not null && !reply.ByProgram)
        {
            reply = reply with { Answer = StagedTruth.Append(StagedTruth.StripCalendarTalk(reply.Answer), notStaged) };
            notes.Remove(notStaged);
        }
        // review round 3 (RC-8): a question about the picture stages nothing either; a model's "added" or "arranged" goes,
        // its other words stay
        else if (!wantsChange && !reply.ByProgram && staged is null)
        {
            var kept = StagedTruth.Strip(reply.Answer);
            // 12-17 Fable on V14 (b): when the frame call ran out of time, the student hears that, and that sending again works
            reply = reply with { Answer = kept.Length > 0 ? kept : frameTimedOut ? FrameMessages.T60() : ImageMessages.NothingStaged() };
        }

        if (trace.Model is { } served) trace.Model = image.Model + " → " + served;
        var asked = onlyPicture ? ImageMessages.OnlyPicture() : typed;
        Remember(asked + " " + Clipped(image.Text, RecordedSnippet), reply.Answer, trace.OwnNotes, unsent: !trace.Sent);
        RecordRequest(asked, trace, reply.Answer, null);
        return reply with
        {
            Notes = [.. notes, .. reply.Notes], ImageProposalId = staged, Actions = pictureActions ?? reply.Actions,
            Choices = pictureActions?.Select(a => a.Label).ToList() ?? reply.Choices,
        };
    }

    /// <summary>
    /// Design 22a, P2–P4, P8: what a picture's (or a pasted notice's) candidates become once the student asked to add. The
    /// student's own words decide first (all, a date, a title word); the model's numbers only when the words name something the
    /// program cannot match by itself; a bare "add it" with several items is always a question with buttons. Null: the words name
    /// a day no item has, which the said-or-written question handles.
    /// </summary>
    private async Task<ChatReply?> PictureItemsAsync(OpenFrame f, string typed, IntentFrameValue? frame, DateTime today, CancellationToken ct)
    {
        // design 48, 4-4: a notice that something moved is about an entry the calendar has; only with none near is it a new one, and it says so (R5)
        ChangeNotice? missed = null;
        if (f.Notice is { } words && await NoticeChangeAsync(words, f.Source, n => missed = n, ct).ConfigureAwait(false) is { } changed)
            return await WithTheRestAsync(f, typed, frame?.All == true, changed, today, ct).ConfigureAwait(false);
        var added = await PictureNewAsync(f, typed, frame, today, ct).ConfigureAwait(false);
        return added is null || missed is not { Kind: ChangeNoticeKind.Moved } ? added : added with { Answer = NoticeMessages.T102() + "\n" + added.Answer };
    }

    private async Task<ChatReply?> PictureNewAsync(OpenFrame f, string typed, IntentFrameValue? frame, DateTime today, CancellationToken ct)
    {
        var all = f.Candidates;
        var future = all.Where(c => !MessageDays.Passed(c, today)).ToList();
        var said = SaidDate(typed, today);
        if (said is { } day && all.All(c => c.Date.Date != day.Date.Date))
        {
            // design 48, 4-9: what the picture says is not a day yet, so there is no other day to choose from: the student's is taken
            if (all is [{ Sent: not null } only]) (all[0], said) = (OnSaidDay(only, day.Date, day.Words), null);
            else if (all.All(c => c.Sent is null)) return null;
            else return Listing(f);
        }

        // FB-08 follow-up (Fable 12-16, frame-46 row 40): "还有这个" names nothing once 还有 is out, as "嗯好" does: the model's
        // which and all are not taken
        var bare = NamesNothing(typed);
        // FB-08 follow-up (Fable 12-16; design 22, R11): one item, and the frame's checked title and the item's title are plainly
        // not the same kind of thing ("小组展示" against an online class): T8, no card, whatever which says. A side that shows no
        // kind, or no frame (no model, or it ran out of time): put under To confirm as before
        if (all.Count == 1 && frame is { TitleText.Length: > 0 } && OtherKind(frame.TitleText, all[0].Title)) return OneItemQuestion(f, all[0], frame.TitleText);
        var (one, _) = Resolve(typed, all, said);
        // 12-24: "把考试都加进日历": the exams, not all of the picture, whatever the model made of 都
        if (all.Count > 1 && AllOfKind(all, typed, today) is { } kind) return await StageCandidatesAsync(f, kind.Items, kind.Passed, ct).ConfigureAwait(false);
        // 12-24: "把这张图里的安排加进日历" speaks of the whole picture; the 3B still picked one of three, and the answer was "没完全对上"
        var byModel = !bare && !NamesNothing(PictureWords.Replace(typed, " ")) && frame is { All: false, Which.Count: > 0 } ? frame.Which.Select(i => all[i - 1]).ToList() : null;
        IReadOnlyList<ImageEventCandidate>? chosen =
            all.Count == 1 ? all
            // 22a line 79 and P8 (V10): "这两个都帮我记上" counts every item of the picture, a passed one too; the future ones are staged
            : future.Count > 0 && (SaysAll(typed, all.Count, future.Count) || f.Source == "text" && SaysBelow(typed) || !bare && frame?.All == true) ? future
            // 22a, section 9 (d): the program's own unique match puts the card, whatever the model picked (the 1.5B said Quiz 2 for
            // "小组展示" and overrode the table, 12-10)
            : one is not null ? [one]
            : null;
        if (chosen is { Count: > 0 })
            return await StageCandidatesAsync(f, chosen, ReferenceEquals(chosen, future) && all.Count > future.Count, ct).ConfigureAwait(false);

        // design 22a, section 9 (R25, line F's (c)): only the model named one item: ask with T35, no card on any tier
        // C06 (Fable 12-17, 22a P3): the student's own words disagree (a date for one item, a title word for another): T7, never
        // the model's pick
        if (one is null && byModel is { Count: 1 } guess && DateTitleClash(typed, all, said) is null) return GuessQuestion(f, guess[0]);
        return Listing(f);
    }

    /// <summary>
    /// FB-08 follow-up (Fable 12-16; design 22, R11 and T8): the one item and what the student named are plainly not the same
    /// kind of thing: ask, no card. Two buttons, "是，加这一条" and "不加"; "是的" typed next adds it (<see cref="OpenFrame.Guess"/>).
    /// </summary>
    private ChatReply OneItemQuestion(OpenFrame f, ImageEventCandidate item, string span)
    {
        f.Waiting = "which";
        f.Guess = 0;
        return FrameReply(FrameMessages.T8(StagedTruth.Line(item), span),
            [new ChatAction(FrameMessages.YesThisOne(), Act(f, "pick:1")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
    }

    private const System.Text.RegularExpressions.RegexOptions KindOptions =
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant;

    /// <summary>
    /// FB-08 follow-up (Fable 12-16): the five kinds of event, as Fable listed them; a word may be in two (报告). Other words
    /// (活动, 面试, talk, session) show no kind.
    /// </summary>
    private static readonly (string Kind, System.Text.RegularExpressions.Regex Words)[] Kinds =
    [
        ("class", new(@"讲座|(?<!下)课(?!后|间)|辅导|实验|\b(?:lectures?|class(?:es)?|tutorials?|labs?|seminars?|workshops?)\b", KindOptions)),
        ("exam", new(@"考试|测验|小测|期中|期末|\b(?:quiz(?:zes)?|tests?|exams?|midterms?)\b", KindOptions)),
        ("show", new(@"展示|答辩|汇报|报告|\bpresentations?\b", KindOptions)),
        ("hand-in", new(@"作业|报告|\b(?:assignments?|essays?|reports?)\b", KindOptions)),
        ("meeting", new(@"会议|组会|例会|开会|班会|讨论|\bmeetings?\b", KindOptions)),
    ];

    /// <summary>FB-08 follow-up: plainly not the same kind of thing: both sides show a kind, and they share none.</summary>
    internal static bool OtherKind(string said, string title)
    {
        var a = Kinds.Where(k => k.Words.IsMatch(said)).Select(k => k.Kind).ToHashSet();
        var b = Kinds.Where(k => k.Words.IsMatch(title)).Select(k => k.Kind).ToHashSet();
        return a.Count > 0 && b.Count > 0 && !a.Overlaps(b);
    }

    public static bool OtherKindForTests(string said, string title) => OtherKind(said, title);

    /// <summary>The picture's listing: T28 for a moved class (P4, the new time first), else T7 with a button per item.</summary>
    private ChatReply Listing(OpenFrame f, string? lead = null)
    {
        var all = f.Candidates;
        f.Waiting = "which";
        f.Guess = null;   // FB-08 follow-up: a listing asks afresh, so "嗯好" after it lists again
        static string With(string? lead, string text) => lead is null ? text : lead + "\n" + text;
        // P4: a moved class: the old and the new time are both shown, the new one first
        if (all.Count == 2 && all.FindIndex(c => c.Role == "new") is var now and >= 0 && all.FindIndex(c => c.Role == "old") is var was and >= 0)
        {
            string When(ImageEventCandidate c) => FrameMessages.WhenOf(c);
            return FrameReply(With(lead, FrameMessages.T28(When(all[was]), When(all[now]))),
            [
                new ChatAction(PromptLanguage.A($"加新的：{When(all[now])}", $"Add the new one: {When(all[now])}", $"Tambah yang baharu: {When(all[now])}"), Act(f, "pick:" + (now + 1))),
                new ChatAction(PromptLanguage.A($"加原来的：{When(all[was])}", $"Add the old one: {When(all[was])}", $"Tambah yang asal: {When(all[was])}"), Act(f, "pick:" + (was + 1))),
                new ChatAction(FrameMessages.DontAdd(), Act(f, "no")),
            ]);
        }

        return FrameReply(With(lead, FrameMessages.T7(all.Count)), CandidateActions(f));
    }

    private static readonly System.Text.RegularExpressions.Regex Ordinal = new(
        @"第\s*(?<n>[一二三四五12345])\s*(?:个|条|项|件|节|行)?|^\s*(?:加|要)?\s*(?<n>[1-5])\s*(?:个|条|号)?\s*$|(?<last>最后(?:一|那)?(?:个|条|项)?)"
        // "on the 2nd and the 3rd", "by the 4th", "the 2nd of January" are days (12-29)
        + @"|(?<!\b(?:on|by|until|till|from|before|after|since)\s+(?:the\s+)?(?:(?:\d{1,2}(?:st|nd|rd|th)|first|second|third|fourth|fifth)\s*(?:,|and|or|to|till|until|-)\s*(?:the\s+)?)*)\b(?<en>first|second|third|fourth|fifth|1st|2nd|3rd|4th|5th|last)\b(?!\s+(?:of\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b)"
        + @"|\b(?<en>first|second|third|fourth|fifth|1st|2nd|3rd|4th|5th|last)(?=\s+(?:one|item|entry|event)s?\b)|(?:number|no\.?|#)\s*(?<n>[1-5])\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The words say not to add something ("第一个不要", "not the second"); the "no." of "no. 2" is a number.</summary>
    private static bool LeavesOut(string words) => NotAdding.IsMatch(Ordinal.Replace(words, " "));

    private static readonly System.Text.RegularExpressions.Regex NewWords = new(@"新的|新时间|改后|改到的|\bnew (?:one|time)\b|\bthe new\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex OldWords = new(@"原来的|原来那|原时间|旧的|改前|\b(?:old|original) (?:one|time)\b|\bthe old\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex Weekday = new(
        @"(?:周|星期|礼拜)(?<d>[一二三四五六日天])|\b(?<e>mon|tue|wed|thu|fri|sat|sun)[a-z]*\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex AQuestion = new(@"[?？]|吗|什么|哪里|哪儿|为什么|怎么|几点|多久|\b(?:what|where|why|how|when|who)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Design 22a, section 9: the part of "帮我加进日历，要准备什么？" that asks something else, or null.</summary>
    private static string? QuestionHalf(string typed)
    {
        var pieces = System.Text.RegularExpressions.Regex.Split(typed, @"(?<=[，,。；;！!？?\n])")
            .Where(p => AQuestion.IsMatch(p) && !OnlyAsksToAdd(AddWords.Replace(p, " ")) && AddWords.Replace(p, string.Empty).Trim().Length > 1)
            .Select(p => AddWords.Replace(p, string.Empty).Trim(' ', '，', ','))
            .ToList();
        return pieces.Count == 0 ? null : string.Join(" ", pieces);
    }

    /// <summary>The program's own reading of a typed answer to the listing: the items it names, or null when it names none or several ways.</summary>
    private static IReadOnlyList<ImageEventCandidate>? ProgramPick(IReadOnlyList<ImageEventCandidate> all, string words, DateTime today)
    {
        var future = all.Where(c => !MessageDays.Passed(c, today)).ToList();
        if (future.Count > 0 && SaysAll(words, all.Count, future.Count)) return future;
        if (AllOfKind(all, words, today) is { } kind) return kind.Items;
        if (Ordinal.Match(words) is { Success: true } o)
        {
            var n = o.Groups["last"].Success ? all.Count
                : o.Groups["n"].Success ? "一二三四五".IndexOf(o.Groups["n"].Value[0]) is var k and >= 0 ? k + 1 : o.Groups["n"].Value[0] - '0'
                : o.Groups["en"].Value.ToLowerInvariant() switch
                {
                    "first" or "1st" => 1, "second" or "2nd" => 2, "third" or "3rd" => 3, "fourth" or "4th" => 4, "fifth" or "5th" => 5, _ => all.Count,
                };
            return n >= 1 && n <= all.Count ? [all[n - 1]] : null;
        }

        var isNew = NewWords.IsMatch(words);
        var isOld = OldWords.IsMatch(words);
        if (isNew != isOld && all.Where(c => c.Role == (isNew ? "new" : "old")).ToList() is { Count: 1 } role) return role;
        if (Weekday.Match(words) is { Success: true } w)
        {
            var day = w.Groups["d"].Success
                ? "日一二三四五六".IndexOf(w.Groups["d"].Value == "天" ? "日" : w.Groups["d"].Value, StringComparison.Ordinal)
                : Array.IndexOf(["sun", "mon", "tue", "wed", "thu", "fri", "sat"], w.Groups["e"].Value.ToLowerInvariant());
            if (all.Where(c => (int)c.Date.DayOfWeek == day).ToList() is { Count: 1 } onDay) return onDay;
        }

        return Resolve(words, all, SaidDate(words, today)).One is { } one ? [one] : null;
    }

    /// <summary>
    /// Design 22a, P3 (line F's ruling 12-10): the program's reading, then the intent frame's pick against the listed items, then the
    /// same buttons again. A question about something else is not an answer to the listing: null, and the listing stays open.
    /// </summary>
    private async Task<ChatReply?> PickFromListingAsync(OpenFrame f, string words, DateTime today, CancellationToken ct)
    {
        var all = f.Candidates;
        // design 22a, section 9: a question with no add word goes to the conversation and the listing stays ("这几节课在哪栋楼？");
        // "加第二个可以吗？" still names an item
        // 12-29: "how much is it worth", "is the exam in my calendar": "it", "my", "in" stand among the words an order is made of, and the question was taken for a pick
        if (ApAsks(words) && !PutsItIn(words) && !(ProgramPick(all, words, today) is { Count: > 0 } named0 && ApLeft(words, named0).Length <= 1)) return null;
        var future = all.Where(c => c.Date >= today).ToList();
        // the student's own words take every item ("两个我都要"): then a passed item that stays out is said (22a P8, C13)
        var saidAll = future.Count > 0 && SaysAll(words, all.Count, future.Count);
        var chosen = ProgramPick(all, words, today);
        // 12-17: "都不要", "不用了，谢谢", "none of them" name no item and add none: the listing is closed. It was shown again, however often they said no
        if (chosen is null && Declines(words)) return CallOff(f);

        // "第一个不要", "not the first one" name an item to leave out, and it was put under To confirm: which to add is asked again
        if (chosen is not null && LeavesOut(words)) return Listing(f);

        // FB-08 follow-up (Fable 12-16): T8 or T35 asked about one item; "是的", "好", "加吧" add that one (before: "没听出是哪一条")
        if (chosen is null && f.Guess is { } guessed && guessed >= 0 && guessed < all.Count && NamesNothing(words)) chosen = [all[guessed]];
        // T80 asked whether every item is meant; "是的", "好", "加吧" add them all
        if (chosen is null && f.Guess == EveryItem && future.Count > 0 && NamesNothing(words)) (chosen, saidAll) = (future, true);
        // the model's pick is the student's only when the words name something: "嗯好" or "加吧" names no item (the real 1.5B
        // read "嗯好" as which=[1], the 3B as all; 12-10), as the picture turn's own words ignore the model when bare
        if (chosen is null && !NamesNothing(words) && ClassifyByModel && OnDevice.Reasoning(Models) is not null && !IsChoiceLabel(words))
        {
            var call = await FrameAsync(words, "选哪条", all.Select(CandidateLine).ToList(), false, null, today, ct).ConfigureAwait(false);
            // 22a M5: the program is waiting for an answer (T7, T8, T35) and the student calls it off ("算了，不加了"): the question
            // closes with T16, as a typed frame does (before: "没听出是哪一条" and the same listing again)
            if (call.Frame is { Act: "cancel" }) return CallOff(f);
            if (call.Frame is { } raw && IntentFrame.Check(raw, words, all.Count) is { Act: "add" or "pick" or "supply" or "change" } read)
            {
                // design 22a, section 9 (R25, line F's (c)): the model's pick alone stages nothing; one item → T35, several → the buttons.
                // Fable 12-19 (pending list line 1381): the same holds for its "all". The program's own reading found no "all" in
                // these words, and the models say it of remarks too ("那天都排满了" on the 3B, "都记住了，谢谢" on the 7B put every
                // item under To confirm): T80 asks, no card; with one item still to come it is T35 about that one
                if (read.All && future.Count > 0) return future.Count == 1 ? GuessQuestion(f, future[0]) : AllQuestion(f, future.Count);
                if (!read.All && read.Which.Count == 1) return GuessQuestion(f, all[read.Which[0] - 1]);
            }
        }

        // 22a C13: every item was asked for and a passed one stays out: said, also when one item is all that goes in ("两个我都要"
        // with one of the two passed said nothing about the other, 12-19)
        if (chosen is { Count: > 0 })
            return await StageCandidatesAsync(f, chosen, saidAll ? all.Count > future.Count : AllOfKind(all, words, today)?.Passed == true, ct).ConfigureAwait(false);
        return Listing(f, ImageMessages.WhichNotCaught());
    }

    /// <summary>
    /// 22a M5 on a picture's listing: T16 and the question closes; a card of this picture still waiting is not dropped by typing
    /// (T21 with its 忽略 button), as in <see cref="TypedFlowAsync"/>.
    /// </summary>
    private ChatReply CallOff(OpenFrame f)
    {
        var waiting = PendingStaged(f).Count;
        if (waiting > 0) return FrameReply(FrameMessages.T21(waiting), waiting == 1 ? [ConfirmActions(f, 1)[^1]] : DropActions(f, waiting));
        _frame = null;
        return FrameReply(FrameMessages.T16());
    }

    /// <summary>
    /// 22a line 79 and P8 (V10): "都加", "这俩", "这两个都帮我记上", "both" name all the items, whether the count said is the picture's
    /// (a passed item included: the built-in 1.5B listed instead, 12-17) or the future ones'; the passed ones never go in (P8).
    /// </summary>
    private static bool SaysAll(string words, int listed, int future) =>
        AsksForAll(words, listed) || AsksForAll(words, Math.Max(future, 2));

    private static readonly System.Text.RegularExpressions.Regex RestWords = new(@"剩下|剩余|其余|其他的|另外的|\bthe (?:rest|others)\b|\bremaining\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Design 22a, section 9 (R25, line F's (c)): T35 with "yes, this one" first, then the other items, add all, don't add.</summary>
    private ChatReply GuessQuestion(OpenFrame f, ImageEventCandidate guess)
    {
        f.Waiting = "which";
        f.Guess = f.Candidates.IndexOf(guess);   // FB-08 follow-up: "是的" next adds it
        var yes = Act(f, "pick:" + (f.Candidates.IndexOf(guess) + 1));
        var actions = new List<ChatAction> { new(FrameMessages.YesThisOne(), yes) };
        actions.AddRange(CandidateActions(f).Where(a => a.Id != yes));
        return FrameReply(FrameMessages.T35(guess.Title, FrameMessages.DayOf(guess)), actions);
    }

    /// <summary>What <see cref="OpenFrame.Guess"/> holds after T80: every item still to come was asked about.</summary>
    private const int EveryItem = -1;

    /// <summary>
    /// Design 22a, section 9 (R25 (c) for "all"; Fable 12-19, T80): only the model read "all of them" in the student's words: ask,
    /// no card. 都加（N） first, then the items, 不加 last; "是的" typed next adds them all (<see cref="OpenFrame.Guess"/>).
    /// </summary>
    private ChatReply AllQuestion(OpenFrame f, int future)
    {
        f.Waiting = "which";
        f.Guess = EveryItem;
        var every = Act(f, "all");
        var actions = CandidateActions(f);
        return FrameReply(FrameMessages.T80(future), [.. actions.Where(a => a.Id == every), .. actions.Where(a => a.Id != every)]);
    }

    /// <summary>
    /// Design 22a, M11 (line F, 12-10): after a card the listing's items stay; the program's own reading of the student's words
    /// (an ordinal, a date, a title word, "the rest") puts one more under To confirm, one already there is said so. No model here;
    /// null: the words name none of them, the usual typed path goes on.
    /// </summary>
    internal async Task<ChatReply?> PickAfterStagingAsync(OpenFrame f, string words, DateTime today, CancellationToken ct)
    {
        // 12-29 (the demo walk): "When is Test 1 of ABC123?" and "is the group presentation in my calendar?" were told "That one is already under To confirm": a word of a title in the
        // picture stood in them. After a card the list is answered by an order to add, or by the name of an item and nothing else; what asks, moves or takes away is about something else
        if (LeavesOut(words) || MoveWords.IsMatch(words) || AsksToDelete(words)) return null;
        var puts = PutsItIn(words);
        var also = AlsoWords.IsMatch(words);
        var otherOne = (puts || also) && ApOtherOne.IsMatch(words) && ApLeft(ApOtherOne.Replace(words, " "), f.Candidates).Length <= 1;
        // "Add these to my calendar", right behind the picture and whatever was answered about it: all of it that is still to come (12-29)
        if (puts && f.StagedPicks.Count == 0 && _turnNo - _imageTurn <= 1 && !(_apTold is var (told, _, toldAt) && ReferenceEquals(told, f) && _turnNo - toldAt <= 1)
            && f.Candidates.Where(c => !MessageDays.Passed(c, today)).ToList() is { Count: > 0 } ahead && (NamesNothing(words) || SaysAll(words, f.Candidates.Count, ahead.Count))) return await StageCandidatesAsync(f, ahead, false, ct).ConfigureAwait(false);
        if (puts && NamesNothing(words) || otherOne)
        {
            // 「加上吧」 right behind 「小测是 10:00」, 「也帮我加上吧」, "and the other one too" after one of them was put under To confirm
            if (!otherOne && _apTold is var (its, at, turn) && ReferenceEquals(its, f) && _turnNo - turn <= 1 && !f.StagedPicks.Contains(at)) return await StageCandidatesAsync(f, [f.Candidates[at]], false, ct).ConfigureAwait(false);
            if (f.StagedPicks.Count > 0 && (also || otherOne))
            {
                var left = f.Candidates.Where((c, i) => !f.StagedPicks.Contains(i) && !MessageDays.Passed(c, today)).ToList();
                return left.Count == 0 ? FrameReply(FrameMessages.AlreadyStaged()) : left.Count == 1 ? await StageCandidatesAsync(f, left, false, ct).ConfigureAwait(false) : AllQuestion(f, f.Candidates.Count(c => !MessageDays.Passed(c, today)));
            }
        }

        if (!puts && ApAsks(words)) return null;
        // "剩下的都加" / "add the rest": the future items not yet put under To confirm
        var rest = RestWords.IsMatch(words) && (AddWords.IsMatch(words) || words.Contains('都') || words.Contains('全'));
        if ((rest ? f.Candidates.Where(c => !MessageDays.Passed(c, today)).ToList() : ProgramPick(f.Candidates, words, today)) is not { Count: > 0 } picked) return null;
        // line A: a clock time of its own that no picked item has is a new request ("周三下午三点还有个小组会，也加上" after the
        // timetable), not a pick; the usual typed path takes it
        if (ImageEvents.TimeOf(words) is { } own && picked.All(c => c.Start != own.Start)) return null;
        // "add a task: buy printer paper by Wednesday" names the Wednesday of an item, and is no pick of it
        if (!rest && ApLeft(words, picked).Length > 1 && !(puts && (Ordinal.IsMatch(words) || ApWhole(words, picked)))) return null;
        var fresh = picked.Where(c => !f.StagedPicks.Contains(f.Candidates.IndexOf(c))).ToList();
        if (fresh.Count == 0) return FrameReply(FrameMessages.AlreadyStaged());
        return await StageCandidatesAsync(f, fresh, false, ct).ConfigureAwait(false);
    }

    /// <summary>The buttons under an answer the model wrote: remembered, so that pressing one (its label comes back as the next message) is acted on by the program.</summary>
    private IReadOnlyList<ChatAction> Offer(IReadOnlyList<ChatAction> actions)
    {
        _lastActions = actions;
        return actions;
    }

    /// <summary>Design 22, 4.2: one candidate as a line for the frame and as a button.</summary>
    private static string CandidateLine(ImageEventCandidate c) =>
        $"{c.Title}｜{FrameMessages.DayOf(c)}{(string.IsNullOrEmpty(c.Start) ? "" : " " + c.Start + "–" + c.End)}";

    /// <summary>
    /// Design 22, 4.2 and ruling 2: up to five candidate buttons, past ones marked, "add all" for the future ones, and "不加" last (ruling 12-17): with no model
    /// a typed "不加了" is not understood, and there was no other way out of the list.
    /// </summary>
    private List<ChatAction> CandidateActions(OpenFrame f, bool leave = true)
    {
        var today = FrameClock().Date;
        if (f.Candidates.Count == 1)
        {
            var c = f.Candidates[0];
            // design 22a, P8: a passed item's button says so, the one alone too
            return [new ChatAction(PromptLanguage.A($"加进日历：{c.Title} {FrameMessages.DayOf(c)} {c.Start}", $"Add to calendar: {c.Title} {FrameMessages.DayOf(c)} {c.Start}", $"Tambah ke kalendar: {c.Title} {FrameMessages.DayOf(c)} {c.Start}").TrimEnd()
                                   + (MessageDays.Passed(c, today) ? PromptLanguage.A("（已过去）", " (past)") : ""), Act(f, "pick:1")), .. Leave()];
        }

        var actions = f.Candidates.Take(5).Select(c => CandidateAction(f, c, today)).ToList();
        var future = f.Candidates.Count(c => !MessageDays.Passed(c, today));
        if (future > 1) actions.Add(new ChatAction(PromptLanguage.A($"都加（{future}）", $"Add all ({future})", $"Tambah semua ({future})"), Act(f, "all")));
        actions.AddRange(Leave());
        return actions;

        // offered under an answer that was asked for, the buttons can be left alone
        ChatAction[] Leave() => leave ? [new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))] : [];
    }

    /// <summary>Design 22, R12: stages the chosen candidates (T4 or T5); a past one is asked about first (R15b).</summary>
    private async Task<ChatReply> StageCandidatesAsync(OpenFrame f, IReadOnlyList<ImageEventCandidate> chosen, bool pastLeftOut, CancellationToken ct)
    {
        if (AskSentDay(f, chosen, pastLeftOut) is { } sentWhen) return sentWhen;   // design 48, 4-9, R3
        f.Waiting = "none";
        f.IsTask = false;
        // design 48, 4-9, R4: which day 「明天（周五）」 is comes before whether it has passed
        if (chosen.Count == 1 && chosen[0].Date < FrameClock().Date && MessageDays.ClashOf(chosen[0]) is null)
        {
            var at = f.Candidates.IndexOf(chosen[0]) + 1;
            f.Waiting = "past";
            return FrameReply(FrameMessages.T9(chosen[0].Date),
                [new ChatAction(FrameMessages.AddAnyway(chosen[0].Date), Act(f, "pastpick:" + at)), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        }

        // 22a P5, P6, K2 (C06): one item whose written date and weekday disagree (T10), that has no clock time (T2), or whose time
        // is 1:00 to 6:59 with no word for the half of the day (T20): the frame asks, and the item goes under To confirm once answered
        if (chosen.Count == 1 && (IntentFrame.PictureClash(chosen[0]) is not null
                                  || chosen[0].Start.Length == 0 || ClockUnclear(chosen[0])))
            return await TakeItemAsync(f, chosen[0], ct).ConfigureAwait(false);

        // C06 ruling 4 (Fable 12-17, 22a P5, P6, K2, 9.3): 都加 asks nothing one by one and takes nothing wrongly. Only a date: an
        // all-day card (T57). 1:00 to 6:59 with no word for the half of the day: afternoon, start and end 12 hours on (T58). The
        // written date and weekday disagree: not put under To confirm (T59); its button, after 全部确认 / 全部忽略, takes the
        // one-item way (T10)
        var many = chosen.Count > 1;
        var clashed = many ? chosen.Where(c => IntentFrame.PictureClash(c) is not null).ToList() : [];
        var allDay = 0;
        var afternoon = new List<(string Title, string Start)>();
        var lines = new List<string>();
        var staged = 0;
        foreach (var c in chosen)
        {
            if (clashed.Contains(c)) continue;
            var item = many && ClockUnclear(c) ? c with { Start = Afternoon(c.Start), End = Afternoon(c.End) } : c;
            var (sentence, id) = await StageItemAsync(item, f.Source == "text" ? "text" : "image", ct).ConfigureAwait(false);
            // design 22a, S1: "put under To confirm" is said only once the proposal reads back as waiting
            if (id is not null && Gate.Get(id)?.Status != ProposalStatus.Pending)
            {
                lines.Add(FrameMessages.NotStaged(c.Title));
                continue;
            }

            lines.Add(sentence.Replace("\n" + FrameMessages.T157(), string.Empty, StringComparison.Ordinal));
            if (id is null)
            {
                // already waiting: "改成四点" after it is about that card (both models answered it with words of their own and changed nothing, 12-17)
                if (_twin is { } twin)
                {
                    if (!f.StagedIds.Contains(twin)) f.StagedIds.Add(twin);
                    f.StagedPicks.Add(f.Candidates.IndexOf(c));
                }

                continue;
            }

            f.StagedIds.Add(id);
            f.StagedPicks.Add(f.Candidates.IndexOf(c));
            staged++;
            if (many) _manyListed = (chosen.Select(CandidateLine).ToList(), null, _turnNo);   // "which room is the lab test in?", then "and the other one?" (12-29)
            if (many && c.Start.Length == 0) allDay++;
            if (!ReferenceEquals(item, c)) afternoon.Add((item.Title, item.Start));
        }

        if (chosen.Any(c => c.Basis == "pasted") && staged > 0) lines.Add(FrameMessages.T157());   // once for all of them
        if (staged > 1) lines.Add(FrameMessages.T5(staged));
        if (allDay > 0) lines.Add(FrameMessages.T57(allDay));
        if (afternoon.Count > 0) lines.Add(FrameMessages.T58(afternoon));
        if (clashed.Count > 0) lines.Add(FrameMessages.T59(clashed.Select(c => c.Title).ToList()));
        if (pastLeftOut) lines.Add(PromptLanguage.A("已经过去的那条没有加。", "The item that has passed was not added."));
        // the button writes every card of this list still waiting, so it counts those, not only what this turn put there
        var waiting = PendingStaged(f).Count;
        List<ChatAction> actions = waiting == 0 ? [] : [.. ConfirmActions(f, waiting)];
        actions.AddRange(clashed.Take(3).Select(c => CandidateAction(f, c, FrameClock().Date)));
        return FrameReply(string.Join("\n", lines), actions.Count == 0 ? null : actions);
    }

    /// <summary>C06 ruling 4: a clock time 12 hours on (a 1:00 to 6:59 taken as afternoon); 12:00 and later stay.</summary>
    private static string Afternoon(string hhmm) =>
        TimeOnly.TryParseExact(hhmm, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t) && t.Hour < 12
            ? t.AddHours(12).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)
            : hhmm;

    /// <summary>A candidate's button as the listing writes it ("2. Quiz 2 12月15日 周二 10:00", past ones marked).</summary>
    private ChatAction CandidateAction(OpenFrame f, ImageEventCandidate c, DateTime today)
    {
        var i = f.Candidates.IndexOf(c);
        return new ChatAction($"{i + 1}. {c.Title} {FrameMessages.DayOf(c)} {c.Start}".TrimEnd() + (MessageDays.Passed(c, today) ? PromptLanguage.A("（已过去）", " (past)") : ""),
            Act(f, "pick:" + (i + 1)));
    }

    /// <summary>Design 22, principle 6: what was just put under To confirm can be confirmed here, with a button (never by typing).
    /// Design 25 (4.4): the buttons say 忽略 / Ignore and follow the interface language.</summary>
    private List<ChatAction> ConfirmActions(OpenFrame f, int count) =>
        // 12-23: hand-ins of a picture go to the task list, beside entries for the calendar
        count > 1 && PendingStaged(f).Any(c => c.Proposal.Target == BuiltinTools.TargetTasksAdd)
        ? [new ChatAction(PromptLanguage.L($"全部确认（{count}）", $"Confirm all ({count})", $"Sahkan semua ({count})"), Act(f, "ok")), new ChatAction(PromptLanguage.L("全部忽略", "Ignore all"), Act(f, "drop"))]
        : f.IsTask || count == 1 && PendingStaged(f) is [{ Proposal.Target: BuiltinTools.TargetTasksAdd }]   // C17: a task goes to the task list, not the calendar
        ? [new ChatAction(PromptLanguage.L("确认加进任务", "Confirm and add it"), Act(f, "ok")), new ChatAction(InterfaceNames.IgnoreOne, Act(f, "drop"))]
        : count == 1
        ? [new ChatAction(PromptLanguage.L("确认写进日历", "Confirm and write it"), Act(f, "ok")), new ChatAction(InterfaceNames.IgnoreOne, Act(f, "drop"))]
        : [new ChatAction(PromptLanguage.L($"全部确认写进日历（{count}）", $"Confirm all ({count})", $"Sahkan semua ({count})"), Act(f, "ok")), new ChatAction(PromptLanguage.L("全部忽略", "Ignore all"), Act(f, "drop"))];

    // review 12-07: longer words first ("加进去" before "加进"), so a pure request leaves nothing behind
    private static readonly System.Text.RegularExpressions.Regex AddWords = new(
        @"帮我|帮忙|麻烦|请你?|能不能|可以|能|好吗|吗|谢谢|把|这个|那个|这条|那条|这些|它|一下|一个|一条|个|吧|呀|啊|哦|"
        + @"加进去|放进去|添加到|添加进|添加|加进|加到|加入|加上|添进|放进|放到|存进|存到|记进|记到|记下来|记下|记上|写进|写上|安排进|排进|排上|安排|进去|上去|"
        + @"日历|日程|里面?|中|加|存|进|到|上|来|去|"
        + @"\b(?:please|pls|can|could|you|add|put|save|it|this|that|these|event|item|one|to|into|in|on|my|the|calend[ae]r|calandar|calander|schedule|for|me|thanks|thank)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>12-07: the typed words only ask to add the picture's item ("帮我添加进去", "add this to my calendar").</summary>
    private static readonly System.Text.RegularExpressions.Regex Acknowledgement = new(
        @"嗯+|好的?|行|对的?|是的?|没问题|收到|知道了|明白了?|\b(?:ok(?:ay)?|yes|yeah|yep|sure|fine)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A reply to a listing made of add words and acknowledgements only ("嗯好", "好的，加吧", "ok"): it names no item.</summary>
    public static bool NamesNothingForTests(string typed) => NamesNothing(typed);

    internal static bool NamesNothing(string typed)
    {
        // FB-08 follow-up (Fable 12-16): "还有这个", "这个也加上", "and this one too" name nothing once these are out; "还有展示那个"
        // still names one. Only taken out here, to see what is left: they never mark a new thing (22a)
        var t = AlsoWords.Replace(typed, " ");
        return t.Trim().Length == 0 || OnlyAsksToAdd(Acknowledgement.Replace(t, " ")) || Acknowledgement.Replace(t, "").Trim(' ', '，', ',', '。', '.', '!', '！').Length == 0;
    }

    /// <summary>What a student calls the picture itself and all that is in it; what is left after them may name one item.</summary>
    private static readonly System.Text.RegularExpressions.Regex PictureWords = new(
        @"[这那]?[张幅]?(?:图片|截图|照片|海报|图)(?:里面?|上面?|中)?|的|都|全部?|所有|(?:安排|活动|事情|内容|信息|时间|日期|东西)|\b(?:picture|photo|image|screenshot|poster|from|of|what|is|are|in|all|dates?|events?|items?|entries|things?)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex AlsoWords = new(@"还有|另外|顺便|以及|再|也|还|\b(?:and|also|too|as well|another)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static bool OnlyAsksToAdd(string typed) =>
        typed.Trim().Length > 0
        && System.Text.RegularExpressions.Regex.Replace(AddWords.Replace(typed, string.Empty), @"[\s\p{P}\p{S}]", string.Empty).Length == 0;

    /// <summary>
    /// Review 12-07 (#11, round 3 D3/D4/RC-5/RC-6): which of the items the student's words name. A date keeps the items on that
    /// day; the words then decide among them by the title words that set one item apart (a word every title shares, such as
    /// "Quiz" or "Week", decides nothing). One item: that one. Several, or none named: <c>Ask</c> lists them and nothing is
    /// staged. (null, null): the words name nothing to choose (one item, a bare "add it", or a date no item has).
    /// </summary>
    /// <summary>22a K2 (C06): a picture's or a notice's 1:00 to 6:59 with no 上午 / 下午 / am / pm on its line is not clear.</summary>
    private static bool ClockUnclear(ImageEventCandidate c) =>
        c.Start.Length > 0 && string.CompareOrdinal(c.Start, "01:00") >= 0 && string.CompareOrdinal(c.Start, "07:00") < 0
        && !IntentFrame.SaysHalfOfDay(c.SourceLine);

    /// <summary>22a P5, P6, K2 (C06): the frame takes the item's fields and asks what is missing or unclear (T10, T2, T20).</summary>
    private async Task<ChatReply> TakeItemAsync(OpenFrame f, ImageEventCandidate c, CancellationToken ct)
    {
        var clock = c.Start.Length > 0 ? ImageEvents.TimeOf(c.SourceLine) : null;
        (f.Item, f.Title, f.Place, f.Date, f.DateWords, f.Said, f.YearAsked, f.Clash) = (c, c.Title, c.Place, c.Date, c.Words, c.SourceLine, true, null);
        (f.Start, f.End, f.EndAssumed, f.TimeWords, f.AllDay, f.Waiting) = c.Start.Length == 0
            ? (null, null, false, null, false, "none") : (c.Start, c.End, c.EndAssumed, clock?.Text, false, "none");
        f.Half = c.Start.Length == 0 ? IntentFrame.HalfAlone(c.SourceLine, c.Words) : null;
        if (ClockUnclear(c)) (f.Start, f.End, f.Waiting) = (null, null, "ampm");
        if (IntentFrame.PictureClash(c) is { } clash) (f.Clash, f.Date, f.DateWords) = (clash, null, null);
        // S01: "实验报告 周五 5:00 交" is a task due then, once 上午还是下午 is answered
        if (f.IsTask = c.Start.Length > 0 && c.EndAssumed && DueAtHour(c.SourceLine)) f.Title = DueTitle(c.Title, FrameClock().Date);
        return await NextStepAsync(f, c.SourceLine, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// C06 ruling 5 (Fable 12-17, 22a P5, D4): an item about to go under To confirm straight away (a follow-up on a picture, a pasted
    /// notice) whose written date and weekday disagree, "Fri 17/12/2026" or "Fri 17 Dec 2026": a frame asks T10 with its two
    /// buttons first, as when it is chosen from the picture's buttons. Null when they agree.
    /// </summary>
    private async Task<ChatReply?> AskClashFirstAsync(ImageEventCandidate item, IReadOnlyList<ImageEventCandidate> all, string typed, string source, CancellationToken ct)
    {
        if (IntentFrame.PictureClash(item) is null) return null;
        var open = NewFrame(source, typed, PromptLanguage.Code == "en" ? "en" : "zh");   // the buttons answer in this turn's language
        open.Candidates.AddRange(all.Take(9));
        if (!open.Candidates.Contains(item)) open.Candidates.Add(item);
        return LeadNote(typed, await StageCandidatesAsync(open, [item], false, ct).ConfigureAwait(false));
    }

    /// <summary>22a P3 (C06): 「下午那个」「两点那个」「the 2pm one」: the half of the day or the clock time sets the items apart.</summary>
    private static List<ImageEventCandidate> NamedByClock(string words, IReadOnlyList<ImageEventCandidate> pool)
    {
        var timed = pool.Where(c => c.Start.Length > 0).ToList();
        if (timed.Count < 2) return [];
        static bool Has(string w, string pattern) => System.Text.RegularExpressions.Regex.IsMatch(w, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static bool From(string s, string a, string b) => string.CompareOrdinal(s, a) >= 0 && string.CompareOrdinal(s, b) < 0;
        Func<string, bool>? half =
            Has(words, "上午|早上|早晨|morning") ? s => From(s, "00:00", "12:00")
            : Has(words, "中午|noon") ? s => From(s, "11:00", "14:00")
            : Has(words, "下午|afternoon") ? s => From(s, "12:00", "18:00")
            : Has(words, "晚上|傍晚|evening|tonight") ? s => From(s, "17:00", "24:00")
            : null;
        var at = IntentFrame.AllTimes(words).FirstOrDefault();
        Func<string, bool>? clock = at.Start is null ? null
            : at.AmPmUnclear ? s => int.Parse(s[..2], System.Globalization.CultureInfo.InvariantCulture) % 12 == int.Parse(at.Start[..2], System.Globalization.CultureInfo.InvariantCulture) % 12 && s[3..] == at.Start[3..]
            : s => s == at.Start;
        if (half is null && clock is null) return [];
        return timed.Where(c => (half?.Invoke(c.Start) ?? true) && (clock?.Invoke(c.Start) ?? true)).ToList();
    }

    internal static (ImageEventCandidate? One, IReadOnlyList<ImageEventCandidate>? Ask) Resolve(string typed,
        IReadOnlyList<ImageEventCandidate> items, (string Words, DateTime Date)? said)
    {
        var pool = said is { } s ? items.Where(c => c.Date.Month == s.Date.Month && c.Date.Day == s.Date.Day).ToList() : items.ToList();
        // C06 (Fable 12-17, 22a P3): the date names one item and a title word another: neither is taken, the student is asked
        if (said is not null && pool.Count == 1) return DateTitleClash(typed, items, said) is { } clash ? (null, clash) : (pool[0], null);
        if (said is not null && pool.Count == 0) return (null, null);
        if (said is null && (items.Count < 2 || OnlyAsksToAdd(typed))) return (null, null);
        var words = said is { } w ? typed.Replace(w.Words, " ", StringComparison.Ordinal) : typed;
        var named = NamedByTitle(words, pool);
        if (named.Count != 1 && NamedByClock(words, named.Count > 1 ? named : pool) is { Count: 1 } byClock) return (byClock[0], null);
        return named.Count == 1 ? (named[0], null) : (null, named.Count > 1 ? named : pool);
    }

    /// <summary>
    /// C06 (Fable 12-17, 22a P3): the student's date names one item and a title word, read over every item, names another one
    /// ("加 12/18 那个 Quiz 2", Quiz 2 on 12/15): the two items, which T7 asks about. Null when they agree or the words name none.
    /// Dates and clock times are taken out first, so "下午2点" does not name "Quiz 2".
    /// </summary>
    internal static IReadOnlyList<ImageEventCandidate>? DateTitleClash(string typed, IReadOnlyList<ImageEventCandidate> items,
        (string Words, DateTime Date)? said)
    {
        if (said is not { } s || items.Count < 2) return null;
        var pool = items.Where(c => c.Date.Month == s.Date.Month && c.Date.Day == s.Date.Day).ToList();
        if (pool.Count != 1) return null;
        var words = IntentFrame.WithoutDatesAndTimes(typed.Replace(s.Words, " ", StringComparison.Ordinal));
        var named = NamedByTitle(words, items);
        return named.Count == 1 && !ReferenceEquals(named[0], pool[0]) ? [pool[0], named[0]] : null;
    }

    private static readonly System.Text.RegularExpressions.Regex TitleToken = new(@"[A-Za-z]{2,}|\d+|\p{IsCJKUnifiedIdeographs}{2,}",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly HashSet<string> StopWords = ["of", "the", "on", "at", "in", "to", "for", "and", "an", "by", "with", "via"];

    // design 22a, section 9 (R25, line F's (d)): a small table of Chinese and English title words, so that "小组展示" names
    // "group presentation" by the program and "quiz" names "期中小测"; the floor, not the only way
    private static readonly (string Zh, string En, string ZhWords)[] TitleWordPairs =
    [
        ("小组", "group", "小组"), ("展示", "presentation", "展示"), ("小测|测验", "quiz", "小测 测验"), ("讲座", "lecture", "讲座"),
        ("辅导", "tutorial", "辅导"), ("实验", "lab", "实验"), ("考试", "exam", "考试"), ("作业", "assignment", "作业"),
        ("会议|开会|组会|例会", "meeting", "会议"),
    ];

    internal static string WithTitleEquivalents(string said)
    {
        var extra = new System.Text.StringBuilder();
        foreach (var (zh, en, zhWords) in TitleWordPairs)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(said, zh)) extra.Append(' ').Append(en);
            if (System.Text.RegularExpressions.Regex.IsMatch(said, $@"(?<![a-z]){en}s?(?![a-z])")) extra.Append(' ').Append(zhWords);
        }

        return extra.Length == 0 ? said : said + extra;
    }

    /// <summary>The items whose own title words (not shared with every other item) appear in the typed words.</summary>
    private static List<ImageEventCandidate> NamedByTitle(string typed, IReadOnlyList<ImageEventCandidate> pool)
    {
        // English words and numbers whole; Chinese runs as pairs of characters ("期中小测" names "数据结构期中小测")
        static HashSet<string> Tokens(string title)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (System.Text.RegularExpressions.Match m in TitleToken.Matches(
                         System.Text.RegularExpressions.Regex.Replace(title, @"^[A-Z]{2,5}\s?\d{3,4}[A-Z]?\s+", "")))
            {
                var v = m.Value.ToLowerInvariant();
                if (v[0] >= 0x3400)
                    for (var k = 0; k + 1 < v.Length; k++) set.Add(v.Substring(k, 2));
                else if (!StopWords.Contains(v)) set.Add(v);
            }

            return set;
        }

        var said = WithTitleEquivalents(typed.ToLowerInvariant());
        bool Has(string token) => token[0] >= 0x3400
            ? said.Contains(token, StringComparison.Ordinal)
            : System.Text.RegularExpressions.Regex.IsMatch(said, char.IsDigit(token[0]) ? $@"(?<!\d){token}(?!\d)" : $@"(?<![a-z]){token}(?![a-z])");
        var sets = pool.Select(c => Tokens(c.Title)).ToList();
        // a token only this item has names it; a token some (not all) items share names those items
        var unique = pool.Where((_, i) => sets[i].Any(t => Has(t) && sets.Where((_, j) => j != i).All(o => !o.Contains(t)))).ToList();
        if (unique.Count > 0) return unique;
        return pool.Where((_, i) => sets[i].Any(t => Has(t) && !sets.All(o => o.Contains(t)))).ToList();
    }

    /// <summary>R18–R23: one proposal for the first future item (or the one the student's date named), or the sentence that says why there is none.</summary>
    private async Task<(string Note, string? ProposalId)> StageImageItemAsync(ImageEventScan scan, CancellationToken ct, ImageEventCandidate? picked = null)
    {
        if ((picked ?? scan.First) is not { } item)
        {
            var today = FrameClock().Date;
            if (scan.DateOnly is { } day)
                return (ImageMessages.DateOnly(scan.Undated.FirstOrDefault() is { Sent: not null } u ? u.Words : ImageMessages.Day(day, today)), null);
            // review 12-07: a guessed end is not shown as if the picture said it
            if (scan.Past is { } past)
                return (past.Basis == "written"
                    ? ImageMessages.PastWritten(past.Date, today, past.Start, past.EndAssumed ? null : past.End)
                    : ImageMessages.Past(past.Words, ImageMessages.Day(past.Date, today)), null);
            return (ImageMessages.NoneFound(), null);
        }

        // #19: one way of staging for pictures and pasted text; its sentence is the turn's closing sentence
        var (note, proposalId) = await StageItemAsync(item, "image", ct).ConfigureAwait(false);
        note = proposalId is not null && picked is null && scan.Timed > 1 ? note + " " + ImageMessages.More(scan.Timed) : note;
        return (note, proposalId);
    }
}
