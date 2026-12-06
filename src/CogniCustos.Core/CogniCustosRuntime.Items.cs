using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// User test 12-06 (#19): a calendar item in a picture or in pasted text. The program, not a model, finds the date and
/// the time span; when the student's own words name another day it asks first (two buttons) instead of staging; and when
/// a turn staged something, the closing sentence is the program's, never a model's "added" or "confirmed".
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>A question waiting for its answer: which date to use.</summary>
    private sealed record PendingDateChoice(ImageEventCandidate Item, DateTime Said, string SaidWords, string Kind, string SaidLabel, string SourceLabel);

    private PendingDateChoice? _dateChoice;

    private static readonly Regex ChoiceLabel = new(@"^(?:按我说的|按原文) \d{1,2}/\d{1,2}$|^Use (?:mine|the text's): \d{1,2}/\d{1,2}$", RegexOptions.CultureInvariant);

    /// <summary>The date the student named in their own words, if any (a written date wins over a weekday).</summary>
    internal static (string Words, DateTime Date)? SaidDate(string words, DateTime today)
    {
        var dates = ImageEvents.DatesIn(words, today);
        return dates.Count == 0 ? null : (dates[0].Text, dates[0].Date);
    }

    /// <summary>The two button labels: they are sent back as the student's answer.</summary>
    private static (string Said, string Source) ChoiceLabels(DateTime said, DateTime source) =>
        (PromptLanguage.L($"按我说的 {said:M/d}", $"Use mine: {said:M/d}"), PromptLanguage.L($"按原文 {source:M/d}", $"Use the text's: {source:M/d}"));

    /// <summary>"你说的是 12/11（周五），原文写的是 11/26（周四，已经过去了）。按哪个加？"</summary>
    private static string ChoiceQuestion(DateTime said, DateTime source, DateTime today)
    {
        var past = source.Date < today.Date;
        return PromptLanguage.L(
            $"你说的是 {said:M/d}（{RelativeDates.WeekdayName(said)}），原文写的是 {source:M/d}（{RelativeDates.WeekdayName(source)}{(past ? "，已经过去了" : "")}）。按哪个加？",
            $"You said {said:M/d} ({RelativeDates.WeekdayName(said)}); the text says {source:M/d} ({RelativeDates.WeekdayName(source)}{(past ? ", already past" : "")}). Which one should I add?");
    }

    /// <summary>The words of the student and the content they attached, or null when nothing is attached.</summary>
    internal static (string Words, string Attached)? SplitAttached(string message)
    {
        var text = (message ?? string.Empty).Replace("\r\n", "\n").Trim();
        var cut = text.IndexOf('\n');
        if (cut < 0)
        {
            // "帮我在 12/11 加一个日程：<原文>" on one line: the part after the first colon
            var colon = text.IndexOfAny(['：', ':']);
            if (colon < 0 || text.Length - colon < 20) return null;
            cut = colon;
        }

        var words = text[..cut].Trim();
        var attached = text[(cut + 1)..].Trim();
        return words.Length == 0 || attached.Length < 10 ? null : (words, attached);
    }

    /// <summary>The answer to a date question: stage with the chosen date. Null when this is not such an answer.</summary>
    private async Task<ChatReply?> AnswerDateChoiceAsync(string message, CancellationToken ct)
    {
        // a button pressed after the question went (a restart, or another message in between): say so, never hand it to a model
        if (_dateChoice is null && ChoiceLabel.IsMatch(message.Trim()))
            return ChatReply.Of(PromptLanguage.L("这个问题已经过期了，没有加任何日程。请把原来的话（连同图片或原文）再发一次。",
                "That question has expired and nothing was added. Please send your message (with the picture or the text) again.")) with { ByProgram = true };
        if (_dateChoice is not { } pending) return null;
        var m = message.Trim();
        _dateChoice = null;
        if (m != pending.SaidLabel && m != pending.SourceLabel) return null;
        var item = m == pending.SaidLabel
            ? pending.Item with { Date = pending.Said, Words = pending.SaidWords, Basis = "said", YearAssumed = false, SlashAmbiguous = false }
            : pending.Item;
        var (sentence, _) = await StageItemAsync(item, pending.Kind, ct).ConfigureAwait(false);
        return ChatReply.Of(sentence) with { ByProgram = true };
    }

    /// <summary>
    /// #19 for typed text: a change request with pasted text that holds a dated, timed item. Asks first when the student's own
    /// date differs; otherwise the program stages the item itself. Null when the message is not like that.
    /// </summary>
    private async Task<ChatReply?> PastedItemAsync(string message, CancellationToken ct)
    {
        if (SplitAttached(message) is not { } parts || !IsChangeRequest(parts.Words)) return null;
        var today = DateTime.Today;
        var scan = ImageEvents.Find(parts.Attached, today);
        var item = scan.First ?? scan.Past;
        if (item is null) return null;
        var said = SaidDate(parts.Words, today);
        if (said is { } s && s.Date.Date != item.Date.Date) return AskDate(item, s.Date, s.Words, "text", today, []);
        if (scan.First is null)
            return ChatReply.Of(PromptLanguage.L($"原文里的日期“{item.Words}”是 {item.Date:M/d}，已经过去了，没有提日程。",
                $"The text's date \"{item.Words}\" is {item.Date:M/d}, which has passed, so nothing was staged.")) with { ByProgram = true };
        var (sentence, _) = await StageItemAsync(scan.First, "text", ct).ConfigureAwait(false);
        return ChatReply.Of(sentence) with { ByProgram = true };
    }

    /// <summary>The question with its two buttons; nothing is staged until one is pressed.</summary>
    private ChatReply AskDate(ImageEventCandidate item, DateTime said, string saidWords, string kind, DateTime today, IReadOnlyList<string> notes)
    {
        var (mine, theirs) = ChoiceLabels(said, item.Date);
        _dateChoice = new PendingDateChoice(item, said, saidWords, kind, mine, theirs);
        return new ChatReply(ChoiceQuestion(said, item.Date, today), notes) { ByProgram = true, Choices = [mine, theirs] };
    }

    /// <summary>One schedule proposal for the item, and the program's sentence about it (or why it was not staged).</summary>
    private async Task<(string Sentence, string? ProposalId)> StageItemAsync(ImageEventCandidate item, string kind, CancellationToken ct)
    {
        var payload = ImageEvents.Payload(item, kind);
        if (BuiltinTools.WaitingAlready((ApprovalGate)Gate, PlannerTools.TargetScheduleAdd, payload) is not null)
            return (ImageMessages.AlreadyPending(), null);
        var day0 = item.Date.ToString("yyyy-MM-dd");
        var sameDay = await Schedule.ListRangeAsync(day0, day0, ct).ConfigureAwait(false);
        if (sameDay.Any(b => b.Start == item.Start && b.End == item.End && string.Equals(b.Title, item.Title, StringComparison.Ordinal)))
            return (ImageMessages.AlreadyInCalendar(), null);
        var origin = kind == "image" ? PromptLanguage.L("来自图片", "From a picture") : PromptLanguage.L("来自粘贴的原文", "From pasted text");
        var summary = $"{origin}（{DateTime.Now:MM/dd HH:mm}）\n" + PromptLanguage.L("原文：", "Text: ") + item.SourceLine;
        var proposal = ((ApprovalGate)Gate).Propose(
            PromptLanguage.L($"{origin}的安排：{day0} {item.Start}-{item.End} {item.Title}", $"{origin}: {day0} {item.Start}-{item.End} {item.Title}"),
            summary, PlannerTools.TargetScheduleAdd, payload);
        await Sandbox.AppendThoughtAsync($"staged an item ({kind}) -> {proposal.Id}", ct).ConfigureAwait(false);
        return (StagedTruth.Sentence(item.Date, item.Start, item.End, item.Title, item.EndAssumed), proposal.Id);
    }
}

/// <summary>#19: the closing sentence of a turn that staged something is the program's own.</summary>
public static class StagedTruth
{
    private static readonly Regex Claim = new(
        @"已经?[^。！!？?\n]{0,24}?(?:添加|加上|加入|加进|安排好|写入|写进|记下|确认|保存)|日历上(?:已经)?(?:可以)?(?:看到|显示)|已确认"
        + @"|\b(?:has|have) been (?:added|scheduled|confirmed|saved)|\balready (?:added|confirmed|scheduled|in your calendar)|\bis (?:now )?(?:already )?(?:confirmed|in your calendar)"
        + @"|\byou can (?:now )?see it|\bI(?:'ve| have) (?:added|scheduled)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"已放进待确认：12/11（周五）17:30–19:00 CAT304W 在线课。确认后才会写进日历。"</summary>
    public static string Sentence(DateTime date, string start, string end, string title, bool endAssumed) =>
        PromptLanguage.L(
            $"已放进待确认：{date:M/d}（{RelativeDates.WeekdayName(date)}）{start}–{end} {title}。{(endAssumed ? "结束时间是估的。" : "")}确认后才会写进日历。",
            $"Put under To confirm: {date:M/d} ({RelativeDates.WeekdayName(date)}) {start}–{end} {title}. {(endAssumed ? "The end time is a guess. " : "")}It goes into the calendar only after you confirm it.");

    /// <summary>The model's sentences that claim something was added or confirmed go; the program's sentence for each staged item is added.</summary>
    public static string Rewrite(string answer, IEnumerable<Proposal> staged)
    {
        var kept = Sentences(answer).Where(s => !Claim.IsMatch(s));
        var lines = staged.Select(p => p.Changes.Count > 0 ? ChangeRenderer.Describe(p.Changes[0]).Line : p.Title)
            .Select(line => PromptLanguage.L($"已放进待确认：{line}。确认后才会写进日历。", $"Put under To confirm: {line}. It is written only after you confirm it."));
        return Join(kept.Concat(lines));
    }

    /// <summary>The answer without the sentences that claim something was added or confirmed.</summary>
    public static string Strip(string answer) => Join(Sentences(answer).Where(s => !Claim.IsMatch(s)));

    private static IEnumerable<string> Sentences(string? answer) =>
        Regex.Split(answer ?? string.Empty, @"(?<=[。！!？?\n])|(?<=[.])\s+").Select(s => s.Trim()).Where(s => s.Length > 0);

    /// <summary>Chinese sentences side by side; a space after a sentence that ends in Latin punctuation.</summary>
    private static string Join(IEnumerable<string> parts)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var part in parts)
        {
            if (sb.Length > 0 && sb[^1] is '.' or '!' or '?' or ',') sb.Append(' ');
            sb.Append(part);
        }

        return sb.ToString().Trim();
    }

    /// <summary>For tests and the image path: a model's sentence claims something was added or confirmed.</summary>
    public static bool Claims(string sentence) => Claim.IsMatch(sentence ?? string.Empty);
}
