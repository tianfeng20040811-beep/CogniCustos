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
        _lastImage is not null && !string.IsNullOrWhiteSpace(message) && (IsFollowUp(message) || AboutPicture.IsMatch(message));

    /// <summary>The follow-up turn (R17): the same handling as a picture turn (R14), with "used the text of the picture before".</summary>
    private Task<ChatReply> FollowUpOnPictureAsync(string message, CancellationToken ct) =>
        ChatReplyWithImageAsync(message, _lastImage!, followUp: true, ct);

    private async Task<ChatReply> ChatReplyWithImageAsync(string userMessage, ImageReading image, bool followUp, CancellationToken ct)
    {
        switch (image.Outcome)
        {
            case ImageReadOutcome.Cancelled: return ChatReply.Of(ImageMessages.Cancelled());
            case ImageReadOutcome.TimedOut: return ChatReply.Of(ImageMessages.TimedOut());
            case ImageReadOutcome.NothingRead: return ChatReply.Of(ImageMessages.NothingRead());
            case ImageReadOutcome.Failed: return ChatReply.Of(ImageMessages.Failed(image.Detail));
            case ImageReadOutcome.Unavailable: return ChatReply.Of(ImageMessages.Unavailable(image.Detail));
        }

        // decided on the typed words, before an empty message becomes the default question (design 07, 11)
        var typed = (userMessage ?? string.Empty).Trim();
        var onlyPicture = typed.Length == 0;
        var wantsChange = onlyPicture || IsChangeRequest(typed);
        if (!followUp) _lastImage = image;   // R17: kept for the next message, in memory only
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
        var scan = ImageEvents.Find(image.Text, DateTime.Today);
        if (wantsChange)
        {
            var (note, proposalId) = await StageImageItemAsync(scan, ct).ConfigureAwait(false);
            notes.Add(note);
            staged = proposalId;
        }
        else if (scan.First is { } hint)
        {
            notes.Add(ImageMessages.Hint($"{hint.Date:MM/dd} {hint.Start}"));
        }

        var trace = new Trace { ImageBlock = block, ImageStaged = staged is not null };
        if (staged is not null && Gate.Get(staged) is { } proposal) trace.Staged.Add(proposal);
        trace.Retrieved.Add(PromptLanguage.L($"图片文字（{image.Text.Length} 字）：", $"Text from the picture ({image.Text.Length} characters): ")
                            + Clipped(image.Text, RecordedSnippet));

        ChatReply reply;
        if (Models.Resolve(ModelRole.Reasoning) is StandbyModelProvider)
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

        if (trace.Model is { } served) trace.Model = image.Model + " → " + served;
        var asked = onlyPicture ? ImageMessages.OnlyPicture() : typed;
        Remember(asked + " " + Clipped(image.Text, RecordedSnippet), reply.Answer, trace.OwnNotes, unsent: !trace.Sent);
        RecordRequest(asked, trace, reply.Answer, null);
        return reply with { Notes = [.. notes, .. reply.Notes], ImageProposalId = staged };
    }

    /// <summary>R18–R23: one proposal for the first future item, or the sentence that says why there is none.</summary>
    private async Task<(string Note, string? ProposalId)> StageImageItemAsync(ImageEventScan scan, CancellationToken ct)
    {
        if (scan.First is not { } item)
        {
            if (scan.DateOnly is { } day) return (ImageMessages.DateOnly($"{day:MM/dd}"), null);
            if (scan.Past is { } past) return (ImageMessages.Past(past.Words, $"{past.Date:MM/dd}"), null);
            return (ImageMessages.NoneFound(), null);
        }

        var payload = ImageEvents.Payload(item);
        if (BuiltinTools.WaitingAlready((ApprovalGate)Gate, PlannerTools.TargetScheduleAdd, payload) is not null)
            return (ImageMessages.AlreadyPending(), null);
        var day0 = item.Date.ToString("yyyy-MM-dd");
        var sameDay = await Schedule.ListRangeAsync(day0, day0, ct).ConfigureAwait(false);
        if (sameDay.Any(b => b.Start == item.Start && b.End == item.End && string.Equals(b.Title, item.Title, StringComparison.Ordinal)))
            return (ImageMessages.AlreadyInCalendar(), null);

        var when = $"{item.Date:MM/dd}（{RelativeDates.WeekdayName(item.Date)}）{item.Start}–{item.End}";
        var summary = PromptLanguage.L($"来自图片（{DateTime.Now:MM/dd HH:mm} 添加）", $"From a picture (added {DateTime.Now:MM/dd HH:mm})")
                      + "\n" + PromptLanguage.L("原文：", "Text: ") + item.SourceLine;
        var proposal = ((ApprovalGate)Gate).Propose(
            PromptLanguage.L($"图片里的安排：{day0} {item.Start}-{item.End} {item.Title}", $"From a picture: {day0} {item.Start}-{item.End} {item.Title}"),
            summary, PlannerTools.TargetScheduleAdd, payload);
        await Sandbox.AppendThoughtAsync($"staged an item from a picture -> {proposal.Id}", ct).ConfigureAwait(false);
        var note = ImageMessages.Staged(when, item.Title);
        return (scan.Timed > 1 ? note + " " + ImageMessages.More(scan.Timed) : note, proposal.Id);
    }
}
