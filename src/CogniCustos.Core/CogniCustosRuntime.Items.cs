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

    /// <summary>Review round 3 (RC-1): the picture items just listed (WhichOne), in memory only, for the next message.</summary>
    private IReadOnlyList<ImageEventCandidate>? _whichChoice;

    /// <summary>
    /// Review round 3 (RC-1): the message after a picture's listing names exactly one listed item by its date or its title
    /// ("加 12/18 那个"): that item is staged from the remembered picture. Null otherwise; the listing is dropped either way.
    /// </summary>
    private async Task<ChatReply?> AnswerWhichAsync(string message, CancellationToken ct)
    {
        if (_whichChoice is not { } listed) return null;
        _whichChoice = null;
        var m = message.Trim();
        if (MoveWords.IsMatch(m) || !(IsChangeRequest(m) || (m.Length <= 20 && m.IndexOfAny(['?', '？']) < 0))) return null;
        var said = SaidDate(m, DateTime.Today);
        // a date, or the title words that set one listed item apart
        var (one, _) = Resolve(m, listed, said);
        if (one is null) return null;
        var (sentence, _) = await StageItemAsync(one, "image", ct).ConfigureAwait(false);
        return ChatReply.Of(sentence) with { ByProgram = true };
    }

    private static readonly Regex ChoiceLabel = new(@"^(?:按我说的|按原文|按图里的) \d{1,2}/\d{1,2}$|^Use (?:mine|the text's|the picture's): \d{1,2}/\d{1,2}$", RegexOptions.CultureInvariant);

    /// <summary>For tests: a sent text is one of the date buttons (any kind, any language).</summary>
    public static bool IsChoiceLabel(string text) => ChoiceLabel.IsMatch((text ?? string.Empty).Trim());

    /// <summary>The date the student named in their own words, if any (a written date wins over a weekday).</summary>
    internal static (string Words, DateTime Date)? SaidDate(string words, DateTime today)
    {
        var dates = ImageEvents.DatesIn(words, today);
        return dates.Count == 0 ? null : (dates[0].Text, dates[0].Date);
    }

    /// <summary>The two button labels: they are sent back as the student's answer.</summary>
    /// <summary>Review 12-07: a picture's button says 按图里的 / the picture's; pasted text keeps 按原文.</summary>
    internal static (string Said, string Source) ChoiceLabels(DateTime said, DateTime source, string kind = "text")
    {
        var s = said.ToString("M/d", System.Globalization.CultureInfo.InvariantCulture);
        var o = source.ToString("M/d", System.Globalization.CultureInfo.InvariantCulture);
        return (PromptLanguage.L($"按我说的 {s}", $"Use mine: {s}"),
            kind == "image" ? PromptLanguage.L($"按图里的 {o}", $"Use the picture's: {o}") : PromptLanguage.L($"按原文 {o}", $"Use the text's: {o}"));
    }

    /// <summary>"你说的是 12/11（周五），原文写的是 11/26（周四，已经过去了）。按哪个加？"</summary>
    public static string ChoiceQuestion(DateTime said, DateTime source, DateTime today, string kind = "text")
    {
        var past = source.Date < today.Date;
        // 12-07: a picture is not "原文"; pasted text is
        var where = kind == "image" ? "图里写的是" : "原文写的是";
        var whereEn = kind == "image" ? "the picture says" : "the text says";
        return PromptLanguage.L(
            $"你说的是 {ImageMessages.Day(said, today, "M/d")}（{RelativeDates.WeekdayName(said)}），{where} {ImageMessages.Day(source, today, "M/d")}（{RelativeDates.WeekdayName(source)}{(past ? "，已经过去了" : "")}）。按哪个加？",
            $"You said {ImageMessages.Day(said, today, "M/d")} ({RelativeDates.WeekdayName(said)}); {whereEn} {ImageMessages.Day(source, today, "M/d")} ({RelativeDates.WeekdayName(source)}{(past ? ", already past" : "")}). Which one should I add?");
    }

    /// <summary>The words of the student and the content they attached, or null when nothing is attached.</summary>
    public static (string Words, string Attached)? SplitAttached(string message)
    {
        var text = (message ?? string.Empty).Replace("\r\n", "\n").Trim();
        var cut = text.IndexOf('\n');
        if (cut < 0)
        {
            // "帮我在 12/11 加一个日程：<原文>" on one line: the part after the first colon that is not inside a clock time
            var colon = LabelColon(text);
            if (colon < 0 || text.Length - colon < 20) return null;
            cut = colon;
        }

        var words = text[..cut].Trim();
        var attached = text[(cut + 1)..].Trim();
        if (words.Length == 0 || attached.Length < 10) return null;
        // review C1: only a part that reads like a notice counts as attached; a typed request goes to the model
        return ImageEvents.LooksLikeNotice(attached) ? (words, attached) : null;
    }

    /// <summary>The first ':' or '：' that is not between two digits ("15:30" is a time, not a label).</summary>
    private static int LabelColon(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not (':' or '：')) continue;
            var digitBefore = i > 0 && char.IsDigit(text[i - 1]);
            var digitAfter = i + 1 < text.Length && char.IsDigit(text[i + 1]);
            if (!(digitBefore && digitAfter)) return i;
        }

        return -1;
    }

    /// <summary>Review C1: "挪到/改到/推迟/move/reschedule": a change to something that exists, never a new entry from pasted text.</summary>
    private static readonly Regex MoveWords = new(
        @"挪|移到|改到|改成|改为|改一下|推迟|延后|提前到|换到|调到|取消|删|\b(?:move|moved|reschedul\w*|postpone\w*|change|delay|cancel|delete|shift)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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
        if (SplitAttached(message) is not { } parts || !IsChangeRequest(parts.Words) || MoveWords.IsMatch(parts.Words)) return null;
        var today = DateTime.Today;
        var scan = ImageEvents.Find(parts.Attached, today, "text");
        var item = scan.First ?? scan.Past;
        if (item is null) return null;
        var said = SaidDate(parts.Words, today);
        // review 12-07: the student's date (round 3: and the title words that set one item apart) names one of the text's
        // items: that one, with no question; several, or none named: list them, stage nothing
        var (picked, choose) = Resolve(parts.Words, scan.All, said);
        if (picked is not null)
            return ChatReply.Of((await StageItemAsync(picked, "text", ct).ConfigureAwait(false)).Sentence) with { ByProgram = true };
        if (choose is not null) return ChatReply.Of(ImageMessages.WhichOne(choose, today, "text")) with { ByProgram = true };
        if (said is { } s && s.Date.Date != item.Date.Date) return AskDate(item, s.Date, s.Words, "text", today, []);
        if (scan.First is null)
            return ChatReply.Of(PromptLanguage.L($"原文里的日期“{item.Words}”是 {ImageMessages.Day(item.Date, today, "M/d")}，已经过去了，没有提日程。",
                $"The text's date \"{item.Words}\" is {ImageMessages.Day(item.Date, today, "M/d")}, which has passed, so nothing was staged.")) with { ByProgram = true };
        var (sentence, _) = await StageItemAsync(scan.First, "text", ct).ConfigureAwait(false);
        // review C1: never drop the others silently
        if (scan.Timed > 1) sentence += "\n\n" + MoreInText(scan.Timed);
        return ChatReply.Of(sentence) with { ByProgram = true };
    }

    internal static string MoreInText(int count) => PromptLanguage.L(
        $"原文里一共认出 {count} 处带时间的安排，只提了第一处；其余的请分开发给我，或在日历页手动添加。",
        $"{count} items with a time were found in the text; only the first was staged. Send the others one at a time, or add them on the Calendar page.");

    /// <summary>The question with its two buttons; nothing is staged until one is pressed.</summary>
    private ChatReply AskDate(ImageEventCandidate item, DateTime said, string saidWords, string kind, DateTime today, IReadOnlyList<string> notes)
    {
        var (mine, theirs) = ChoiceLabels(said, item.Date, kind);
        _dateChoice = new PendingDateChoice(item, said, saidWords, kind, mine, theirs);
        return new ChatReply(ChoiceQuestion(said, item.Date, today, kind), notes) { ByProgram = true, Choices = [mine, theirs] };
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
        // 12-07: 安排进 / 排进 / 放入 / 记进 / 记到 too, and a promise to do it when the program staged it
        // review 12-07: 加好 / 排好 / 设置好; promises with 帮你 / 为您 / 让我; "let me add it", "on your calendar", "calendar is updated"
        @"已经?[^。！!？?\n]{0,24}?(?:添加|加上|加入|加进|加到|加好|放进|放到|放入|创建|设好|设置好|安排好|安排了|安排进|排进|排好|写入|写进|记下|记进|记到|确认|保存)"
        + @"|(?:我将|我会|我来|我马上|马上|这就)[^。！!？?\n]{0,6}?(?:为您|为你|帮您|帮你|给您|给你)?(?:安排|添加|加上|加进|加入|放进|记下|创建)"
        + @"|(?:帮你|帮您|为你|为您|让我)[^。！!？?\n]{0,6}?(?:添加|加进|加入|加到|安排|放进)(?:[^。！!？?\n]{0,12}?(?:日历|日程)|这个|这节|这条|这场|它|该)"
        + @"|(?:加到|加进|加入|放进|放到|放入|添加到|创建在|安排在|安排进|排进|记进|记到)[^。！!？?\n]{0,8}日[历程]|日历[^。！!？?\n]{0,6}(?:能|可以|就能|会)?(?:看到|显示|找到)|已确认"
        + @"|\b(?:has|have|it's|it has|it is) been (?:added|scheduled|confirmed|saved|created|put)|\balready (?:added|confirmed|scheduled|in your calendar)|\bis (?:now )?(?:already )?(?:confirmed|in your calendar)"
        + @"|\bI(?:'ll| will| am going to) (?:add|schedule|put|create) (?:it|this|that|them|the (?:\w+ )?(?:event|class|item|lecture|quiz|meeting|session|exam|test))\b|\bI(?:'ll| will| am going to) (?:add|schedule|put|create)\b[^.!?\n]{0,30}\b(?:to|in|into|on) your calendar"
        + @"|\blet me (?:add|schedule|put|create) (?:it|this|that|them)\b|\b(?:is|it's|it is) (?:now )?on your calendar|\bcalendar (?:has been|is|was) updated|\b(?:adding|scheduling) (?:it|this) now"
        + @"|\byou can (?:now )?see it|\bI(?:'ve| have)? ?(?:added|scheduled|created|put)\b|\b(?:added|put|scheduled) (?:it |this |the \w+ )?(?:to|in|into|on) your calendar"
        // review round 3 (RC-3): "I'll add your ABC123 tutorial", "I'll add Quiz 2 to your schedule", "I'll schedule ..."
        + @"|\bI(?:'ll| will| am going to) (?:add|put) your\b|\bI(?:'ll| will| am going to) schedule\b|\bI(?:'ll| will| am going to) (?:add|put)\b[^.!?\n]{0,30}\b(?:to|in|into|on) your schedule"
        // review round 3 (RC-4): past tense without 已 ("我帮你添加了", "帮你加进去了", "日程添加成功")
        + @"|(?:帮你|帮您|给你|给您|为你|为您)[^。！!？?\n]{0,8}?(?:添加|加进|加入|加上|加好|安排|放进)(?:了|去了|好了|进去了|上了)(?!吗)|添加成功|加好了(?!吗)|安排好了(?!吗)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Review 12-07: "已安排" is a claim unless the sentence says it waits to be confirmed. Review round 3: also "已将 … 安排在"
    /// ("已将数据结构期中小测安排在2026年12月16日14:00至15:30"), never "这个安排已经过去了" or "考试安排在12月16日".
    /// </summary>
    private static readonly Regex AlreadyArranged = new(
        @"已经?安排|已经?(?:将|把|为您|为你|帮您|帮你|给您|给你)[^。！!？?\n]{0,24}?安排", RegexOptions.CultureInvariant);

    /// <summary>Review round 3 (RC-2): a sentence is judged clause by clause, so advice beside a claim does not keep the claim.</summary>
    private static readonly Regex Clause = new(@"(?<=[，,；;])", RegexOptions.CultureInvariant);

    private static readonly Regex Speaker = new(@"我|\bI\b|\blet me\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Done = new(@"已|\balready\b|\b(?:has|have) been\b|\bI(?:'ve| have) ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Review 12-07: advice ("你可以在日历页手动添加", "建议你加入学习小组", "You can add it on the Calendar page") is kept.</summary>
    private static readonly Regex Advice = new(
        @"(?:你|您)(?:也)?可以[^。！!？?\n]{0,10}?(?:手动)?(?:添加|加进|加入|加到|放进|安排)|手动(?:添加|加进|加入|加到)|建议|需要你|你需要"
        + @"|\byou (?:can|could|may|might) (?:also )?(?:add|put|schedule)\b|\byou (?:should|need to)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Quoted words (a notice's own line) are not the model's claim.</summary>
    private static readonly Regex Quoted = new(@"“[^”]*”?|「[^」]*」?|""[^""]*""?", RegexOptions.CultureInvariant);

    private static bool IsClaim(string piece)
    {
        var p = piece.Trim();
        if (p.StartsWith('>')) return false;
        var own = Quoted.Replace(p, " ");
        if (!Advice.IsMatch(own)) return ClaimIn(own);
        // review round 3 (RC-2): only the advice itself is kept ("我会帮你添加到日历，建议提前复习" still promises); in a clause
        // with advice, the words before and after the advice are still read
        foreach (var clause in Clause.Split(own))
        {
            if (Advice.Match(clause) is not { Success: true } a || Done.IsMatch(clause))
            {
                if (ClaimIn(clause)) return true;
                continue;
            }

            // what the advice governs ("建议你把讲座加入日历") stays; after it, only the speaker's own claim counts
            var after = clause[(a.Index + a.Length)..];
            if (ClaimIn(clause[..a.Index]) || (Speaker.IsMatch(after) && ClaimIn(after))) return true;
        }

        return false;
    }

    private static bool ClaimIn(string text) => Claim.IsMatch(text) || (AlreadyArranged.IsMatch(text) && !text.Contains("确认"));

    /// <summary>"已放进待确认：12/11（周五）17:30–19:00 CAT304W 在线课。确认后才会写进日历。"</summary>
    public static string Sentence(DateTime date, string start, string end, string title, bool endAssumed) =>
        PromptLanguage.L(
            $"已放进待确认：{ImageMessages.Day(date, DateTime.Today, "M/d")}（{RelativeDates.WeekdayName(date)}）{start}–{end} {title}。{(endAssumed ? "结束时间是估的。" : "")}确认后才会写进日历。",
            $"Put under To confirm: {ImageMessages.Day(date, DateTime.Today, "M/d")} ({RelativeDates.WeekdayName(date)}) {start}–{end} {title}. {(endAssumed ? "The end time is a guess. " : "")}It goes into the calendar only after you confirm it.");

    /// <summary>The model's sentences that claim something was added or confirmed go; the program's sentence for each staged item is added.</summary>
    public static string Rewrite(string answer, IEnumerable<Proposal> staged)
    {
        var lines = staged.Select(Closing).ToList();
        return Append(Strip(answer), string.Join("\n", lines));
    }

    /// <summary>The kept answer, then the program's sentence on its own paragraph (review T1: never glued to the last word).</summary>
    public static string Append(string kept, string programSentence)
    {
        kept = kept.Trim();
        programSentence = programSentence.Trim();
        if (programSentence.Length == 0) return kept;
        return kept.Length == 0 ? programSentence : kept + "\n\n" + programSentence;
    }

    /// <summary>Review T3: the closing clause names where the item goes once confirmed; a task completion names the task.</summary>
    private static string Closing(Proposal p)
    {
        var target = p.Changes.Count > 0 ? p.Changes[0].Target : string.Empty;
        var line = target == BuiltinTools.TargetTasksComplete || p.Changes.Count == 0 ? p.Title : ChangeRenderer.Describe(p.Changes[0]).Line;
        var (zh, en) = target switch
        {
            PlannerTools.TargetScheduleAdd or PlannerTools.TargetScheduleUpdate or PortalProposals.TargetAdd or PortalProposals.TargetRetime
                => ("确认后才会写进日历。", "It goes into the calendar only after you confirm it."),
            BuiltinTools.TargetTasksAdd or BuiltinTools.TargetTasksUpdate or PlannerTools.TargetPlanAdd
                => ("确认后才会加进任务。", "It is added to your tasks only after you confirm it."),
            BuiltinTools.TargetTasksComplete => ("确认后才会标成完成。", "It is marked done only after you confirm it."),
            BuiltinTools.TargetKbIndex => ("确认后才会收进知识库。", "It goes into the knowledge base only after you confirm it."),
            _ => ("确认后才会生效。", "It takes effect only after you confirm it."),
        };
        return PromptLanguage.L($"已放进待确认：{line.TrimEnd('。', '.')}。{zh}", $"Put under To confirm: {line.TrimEnd('。', '.')}. {en}");
    }

    /// <summary>
    /// The answer without the sentences that claim something was added or confirmed. Review T1/C3: filtered line by line,
    /// so line breaks, blank lines and Markdown lists stay as the model wrote them.
    /// </summary>
    public static string Strip(string answer)
    {
        var output = new List<string>();
        foreach (var line in (answer ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
        {
            if (line.Trim().Length == 0)
            {
                if (output.Count > 0 && output[^1].Length > 0) output.Add(string.Empty);
                continue;
            }

            var pieces = Regex.Split(line, @"(?<=[。！!？?])|(?<=[.])\s+").Where(s => s.Trim().Length > 0).ToList();
            var kept = pieces.Where(s => !IsClaim(s)).ToList();
            if (kept.Count == 0) continue;
            if (kept.Count == pieces.Count)
            {
                output.Add(line.TrimEnd());
                continue;
            }

            // keep the line's indentation or list marker ("- ", "1. ") from its first piece
            var indent = line[..(line.Length - line.TrimStart().Length)];
            output.Add(indent + JoinInline(kept.Select(s => s.Trim())));
        }

        while (output.Count > 0 && output[^1].Length == 0) output.RemoveAt(output.Count - 1);
        return string.Join("\n", output).Trim('\n');
    }

    /// <summary>Chinese sentences side by side; a space after a sentence that ends in Latin punctuation.</summary>
    private static string JoinInline(IEnumerable<string> parts)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var part in parts)
        {
            if (sb.Length > 0 && sb[^1] is '.' or '!' or '?' or ',') sb.Append(' ');
            sb.Append(part);
        }

        return sb.ToString();
    }

    /// <summary>For tests and the image path: a model's sentence claims something was added or confirmed.</summary>
    public static bool Claims(string sentence) => IsClaim(sentence ?? string.Empty);
}
