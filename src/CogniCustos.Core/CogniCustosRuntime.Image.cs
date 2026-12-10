using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// A picture in the chat (proposal UC03; design 07): the local vision model turns it into text, the text goes into the
/// turn as reference only, and the program alone may stage the one dated item it describes. The picture is never kept.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private readonly SemaphoreSlim _oneImage = new(1, 1);

    /// <summary>The local vision model (set by the app); null: pictures cannot be read in this build.</summary>
    public IVisionModel? Vision { get; set; }

    /// <summary>Asked fresh each time (R7); null when no vision model is attached.</summary>
    public VisionAvailability? ProbeVision() => Vision?.Probe();

    public Task<ImageReading> ReadImageAsync(byte[] png, CancellationToken ct = default) => ReadImageAsync(png, ImageText.ReadTimeout, ct);

    /// <summary>R8–R10: one picture at a time, 180 s at most, the five ends; the bytes are not kept.</summary>
    public async Task<ImageReading> ReadImageAsync(byte[] png, TimeSpan limit, CancellationToken ct = default)
    {
        var state = ProbeVision();
        if (Vision is null || state != VisionAvailability.Ready)
            return new ImageReading(ImageReadOutcome.Unavailable, string.Empty, false, Vision?.ActiveModel ?? string.Empty, 0,
                state?.ToString() ?? "none");

        await _oneImage.WaitAsync(ct).ConfigureAwait(false);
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
            return new ImageReading(ImageReadOutcome.TimedOut, string.Empty, false, Vision.ActiveModel, clock.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            return new ImageReading(ImageReadOutcome.Failed, string.Empty, false, Vision.ActiveModel, clock.ElapsedMilliseconds, ex.Message);
        }
        finally
        {
            _oneImage.Release();
        }
    }

    /// <summary>
    /// A message with a picture already read (design 07, 6.3): the ends that read nothing say so and record nothing; the
    /// student's own words alone decide whether it is a question or a change (R12); the program stages at most one item.
    /// </summary>
    public Task<ChatReply> ChatReplyWithImageAsync(string userMessage, ImageReading image, CancellationToken ct = default) =>
        ChatReplyWithImageAsync(userMessage, image, followUp: false, ct);

    /// <summary>
    /// Design 07, R17: the last picture's text in this conversation, kept in memory only (never written), until a new picture,
    /// 新对话 or the program ends.
    /// </summary>
    private ImageReading? _lastImage;

    private static readonly System.Text.RegularExpressions.Regex AboutPicture = new(
        @"图|图片|截图|照片|\b(?:image|picture|screenshot|photo)s?\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>R17: a message without a picture asks on about the last one (a follow-up, or it names a picture).</summary>
    public bool AsksAboutLastPicture(string message) =>
        _lastImage is not null && !string.IsNullOrWhiteSpace(message) && !IsChoiceLabel(message) && (IsFollowUp(message) || AboutPicture.IsMatch(message));

    /// <summary>The follow-up turn (R17): the same handling as a picture turn (R14), with "used the text of the picture before".</summary>
    private Task<ChatReply> FollowUpOnPictureAsync(string message, CancellationToken ct) =>
        ChatReplyWithImageAsync(message, _lastImage!, followUp: true, ct);

    private async Task<ChatReply> ChatReplyWithImageAsync(string userMessage, ImageReading image, bool followUp, CancellationToken ct)
    {
        // design 25, S5: the program's sentences in this answer follow the question's language
        using var answerIn = PromptLanguage.AnswerIn(AnswerLanguage.Of(userMessage));
        switch (image.Outcome)
        {
            case ImageReadOutcome.Cancelled: return ChatReply.Of(ImageMessages.Cancelled());
            case ImageReadOutcome.TimedOut: return ChatReply.Of(ImageMessages.TimedOut());
            case ImageReadOutcome.NothingRead: return ChatReply.Of(ImageMessages.NothingRead());
            case ImageReadOutcome.KeptThinking: return ChatReply.Of(ImageMessages.KeptThinking(image.Model));
            case ImageReadOutcome.Failed: return ChatReply.Of(ImageMessages.Failed(image.Detail));
            case ImageReadOutcome.Unavailable: return ChatReply.Of(ImageMessages.Unavailable(image.Detail));
        }

        // decided on the typed words, before an empty message becomes the default question (design 07, 11)
        var typed = (userMessage ?? string.Empty).Trim();
        var onlyPicture = typed.Length == 0;
        var wantsChange = onlyPicture || IsChangeRequest(typed);
        if (!followUp) _lastImage = image;   // R17: kept for the next message, in memory only
        _whichChoice = null;   // review round 3: a listing is answered by the next message only
        var notes = new List<string>
        {
            followUp
                ? PromptLanguage.L("参考了刚才那张图片的文字。", "Used the text of the picture you sent before.")
                : ImageMessages.ReadNote(image.Model, image.Text.Length, image.ElapsedMs / 1000.0),
        };
        var block = ImageText.Block(image.Text, out var clipped);
        if (clipped) notes.Add(ImageMessages.Clipped());

        // F12: the one item with a date and a time, staged by the program, never by a model
        string? staged = null;
        string? stagedSentence = null;
        var scan = ImageEvents.Find(image.Text, DateTime.Today);
        // review 12-07: the student's date (and, round 3, the title words that set one item apart) names one of the picture's
        // items: that one, with no question
        var saidDate = wantsChange && !onlyPicture ? SaidDate(typed, DateTime.Today) : null;
        var (picked, choose) = wantsChange && !onlyPicture ? Resolve(typed, scan.All, saidDate) : (null, null);
        // #19: the student named a day and the picture another: ask first, stage nothing yet
        if (picked is null && choose is null && saidDate is { } said && (scan.First ?? scan.Past) is { } seen && said.Date.Date != seen.Date.Date)
        {
            var ask = AskDate(seen, said.Date, said.Words, "image", DateTime.Today, notes);
            RecordRequest(typed, new Trace { Model = "program:item" }, ask.Answer, null);
            return ask;
        }

        // review 12-07 (#11): several items and the words name none, or more than one, of them: stage nothing and list them
        // (round 3: kept in memory for the next message only); a bare "帮我加进日历" still stages the first
        if (choose is not null)
        {
            _whichChoice = choose;
            var which = ChatReply.Of(ImageMessages.WhichOne(choose, DateTime.Today)) with { ByProgram = true, Notes = notes };
            RecordRequest(typed, new Trace { Model = "program:item" }, which.Answer, null);
            return which;
        }

        string? notStaged = null;
        if (wantsChange)
        {
            var (note, proposalId) = await StageImageItemAsync(scan, ct, picked).ConfigureAwait(false);
            if (proposalId is null) notStaged = note;
            else stagedSentence = note;
            staged = proposalId;
        }
        else if (scan.First is { } hint)
        {
            notes.Add(ImageMessages.Hint($"{ImageMessages.Day(hint.Date, DateTime.Today)} {hint.Start}"));
        }

        // 12-07: "帮我添加进去" alone: the program's sentence is the answer, no model is asked (a small model answered a bare
        // refusal; review round 3: a 7B model added "请确认是否继续添加此安排。" before the staged sentence); words that also
        // ask something go to the model with the reason
        var programSentence = notStaged ?? stagedSentence;
        var answeredByProgram = programSentence is not null && !onlyPicture && OnlyAsksToAdd(typed);
        if (notStaged is not null && !answeredByProgram) notes.Add(notStaged);

        var trace = new Trace { ImageBlock = block, ImageStaged = staged is not null, ImageNotStaged = answeredByProgram ? null : notStaged };
        if (staged is not null && Gate.Get(staged) is { } proposal) trace.Staged.Add(proposal);
        trace.Retrieved.Add(PromptLanguage.L($"图片文字（{image.Text.Length} 字）：", $"Text from the picture ({image.Text.Length} characters): ")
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
        else
        {
            var question = onlyPicture ? ImageMessages.DefaultQuestion() : typed;
            var decision = new RouteDecision(RequestRoute.Other, "picture", false, true, !wantsChange);
            reply = await ChatCoreAsync(question, decision, trace, ct).ConfigureAwait(false);
            if (!reply.ByProgram && reply.ServedBy is null && trace.Model is { } model) reply = reply with { ServedBy = model, FellBack = trace.FellBack };
        }

        // #19: the closing sentence about what was staged is the program's; a model's "already confirmed" goes
        if (answeredByProgram || (reply.ByProgram && stagedSentence is null))
        {
            // the program's own answer stays as it is
        }
        else if (stagedSentence is not null)
            reply = reply with { Answer = StagedTruth.Append(StagedTruth.Strip(reply.Answer), stagedSentence) };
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
            reply = reply with { Answer = kept.Length > 0 ? kept : ImageMessages.NothingStaged() };
        }

        if (trace.Model is { } served) trace.Model = image.Model + " → " + served;
        var asked = onlyPicture ? ImageMessages.OnlyPicture() : typed;
        Remember(asked + " " + Clipped(image.Text, RecordedSnippet), reply.Answer, trace.OwnNotes, unsent: !trace.Sent);
        RecordRequest(asked, trace, reply.Answer, null);
        return reply with { Notes = [.. notes, .. reply.Notes], ImageProposalId = staged };
    }

    // review 12-07: longer words first ("加进去" before "加进"), so a pure request leaves nothing behind
    private static readonly System.Text.RegularExpressions.Regex AddWords = new(
        @"帮我|帮忙|麻烦|请你?|能不能|可以|能|好吗|吗|谢谢|把|这个|那个|这条|那条|这些|它|一下|一个|一条|个|吧|呀|啊|哦|"
        + @"加进去|放进去|添加到|添加进|添加|加进|加到|加入|加上|添进|放进|放到|存进|存到|记进|记到|记下来|记下|写进|安排进|排进|安排|进去|上去|"
        + @"日历|日程|里面?|中|加|存|进|到|上|来|去|"
        + @"\b(?:please|pls|can|could|you|add|put|save|it|this|that|these|event|item|one|to|into|in|on|my|the|calendar|schedule|for|me|thanks|thank)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>12-07: the typed words only ask to add the picture's item ("帮我添加进去", "add this to my calendar").</summary>
    public static bool OnlyAsksToAdd(string typed) =>
        typed.Trim().Length > 0
        && System.Text.RegularExpressions.Regex.Replace(AddWords.Replace(typed, string.Empty), @"[\s\p{P}\p{S}]", string.Empty).Length == 0;

    /// <summary>
    /// Review 12-07 (#11, round 3 D3/D4/RC-5/RC-6): which of the items the student's words name. A date keeps the items on that
    /// day; the words then decide among them by the title words that set one item apart (a word every title shares, such as
    /// "Quiz" or "Week", decides nothing). One item: that one. Several, or none named: <c>Ask</c> lists them and nothing is
    /// staged. (null, null): the words name nothing to choose (one item, a bare "add it", or a date no item has).
    /// </summary>
    internal static (ImageEventCandidate? One, IReadOnlyList<ImageEventCandidate>? Ask) Resolve(string typed,
        IReadOnlyList<ImageEventCandidate> items, (string Words, DateTime Date)? said)
    {
        var pool = said is { } s ? items.Where(c => c.Date.Month == s.Date.Month && c.Date.Day == s.Date.Day).ToList() : items.ToList();
        if (said is not null && pool.Count == 1) return (pool[0], null);
        if (said is not null && pool.Count == 0) return (null, null);
        if (said is null && (items.Count < 2 || OnlyAsksToAdd(typed))) return (null, null);
        var words = said is { } w ? typed.Replace(w.Words, " ", StringComparison.Ordinal) : typed;
        var named = NamedByTitle(words, pool);
        return named.Count == 1 ? (named[0], null) : (null, named.Count > 1 ? named : pool);
    }

    private static readonly System.Text.RegularExpressions.Regex TitleToken = new(@"[A-Za-z]{2,}|\d+|\p{IsCJKUnifiedIdeographs}{2,}",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly HashSet<string> StopWords = ["of", "the", "on", "at", "in", "to", "for", "and", "an", "by", "with", "via"];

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

        var said = typed.ToLowerInvariant();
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
            var today = DateTime.Today;
            if (scan.DateOnly is { } day) return (ImageMessages.DateOnly(ImageMessages.Day(day, today)), null);
            // review 12-07: a guessed end is not shown as if the picture said it
            if (scan.Past is { } past)
                return (past.Basis == "written"
                    ? ImageMessages.PastWritten(ImageMessages.Day(past.Date, today), RelativeDates.WeekdayName(past.Date), past.Start, past.EndAssumed ? null : past.End)
                    : ImageMessages.Past(past.Words, ImageMessages.Day(past.Date, today)), null);
            return (ImageMessages.NoneFound(), null);
        }

        // #19: one way of staging for pictures and pasted text; its sentence is the turn's closing sentence
        var (note, proposalId) = await StageItemAsync(item, "image", ct).ConfigureAwait(false);
        return (proposalId is not null && picked is null && scan.Timed > 1 ? note + " " + ImageMessages.More(scan.Timed) : note, proposalId);
    }
}
