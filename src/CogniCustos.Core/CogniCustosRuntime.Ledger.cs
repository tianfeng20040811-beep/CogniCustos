using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 22a S6 (line F 12-10 18:40, 19:10): what really happened in a turn is read from the store, not from the words. The turn starts and
/// ends with a read of To confirm (each waiting proposal's id and content) and of the calendar around today and the dates the sentence
/// gives. A calendar request after which neither changed, and whose answer has no sentence of the program's saying why, gets T43 and a
/// reason; the model's sentences saying it added, changed or cancelled something go (S6-2).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <param name="Tasks">The open and the done tasks with their due dates; only <see cref="MadeUpWhen"/> reads it.</param>
    private sealed record Ledger(Dictionary<string, string> Waiting, string Calendar, string Tasks, string From, string To);

    private async Task<Ledger> ReadLedgerAsync(string message, CancellationToken ct, Ledger? same = null)
    {
        var waiting = Gate.Pending().ToDictionary(p => p.Id, p => p.Title + "\n" + string.Join("\n", p.Changes.Select(c => c.Target + " " + c.Payload)), StringComparer.Ordinal);
        string from, to;
        if (same is not null) (from, to) = (same.From, same.To);
        else
        {
            var today = FrameClock().Date;
            var days = ImageEvents.DatesIn(message ?? string.Empty, today).Select(d => d.Date.Date).Append(today.AddDays(-31)).Append(today.AddDays(366)).ToList();
            (from, to) = (days.Min().ToString("yyyy-MM-dd"), days.Max().ToString("yyyy-MM-dd"));
        }

        var blocks = await Schedule.ListRangeAsync(from, to, ct).ConfigureAwait(false);
        var tasks = string.Join("\n", (await Tasks.ListAsync(ct).ConfigureAwait(false)).Select(t => t.Title + " " + t.Due));
        return new Ledger(waiting, JsonSerializer.Serialize(blocks.OrderBy(b => b.Id)), tasks, from, to);
    }

    private static bool Same(Ledger a, Ledger b) =>
        a.Calendar == b.Calendar && a.Waiting.Count == b.Waiting.Count
        && a.Waiting.All(w => b.Waiting.TryGetValue(w.Key, out var v) && v == w.Value);

    /// <summary>S6-3: the turn asked the calendar to change: a request to add, move or cancel something the planner holds.</summary>
    private static bool AsksCalendar(string message) =>
        IsChangeRequest(message) && PlannerObject.IsMatch(message)
        || ChangeAsked.IsMatch(LeadRequest.Replace(message, " ")) && NamesThing(LeadRequest.Replace(message, " ")) && OfCalendar(message);

    /// <summary>S6-3: a sentence of the program's that already says what came of the request (T14, T22, T40–T42, T53, T54, T81, not staged, …).</summary>
    private static readonly Regex ProgramSaid = new(
        @"都没有找到|要改哪一[条张]|没有改成|没改成|没有放成|这句话我没看懂|什么都没有做|已经有这一条|已经在待确认里|只当作提问|没有改动日历|没读出|没有读出|改到什么时候|本来就是|还要改到这一天吗"
        + @"|is not in your calendar|which (?:one|of them) should change|was not changed|could not be changed|not staged|could not follow|nothing was done|should .{1,80} move to\?|when should it move to\?|is already at|Change it to that day anyway\?"
        + @"|already waiting|taken as a question|nothing in your calendar or to confirm changed|could not be read",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The planner's general "no new proposal" note, which T43 says better for a calendar request.</summary>
    private static readonly Regex NoNewProposal = new(@"这次没有生成新的提议|No new proposal was made this time", RegexOptions.CultureInvariant);

    /// <summary>A tool's name in the answer ("已调用 schedule.add 工具"): the student does not need it.</summary>
    private static readonly Regex ToolName = new(@"\b(?:schedule|task|plan|kb|sandbox|proposal|doc|time|model)\.[a-z]+\b", RegexOptions.CultureInvariant);

    private static readonly string HowToKind = RequestClassifier.Code(RequestRoute.HowTo), PlannerKind = RequestClassifier.Code(RequestRoute.Planner);

    /// <summary>
    /// Design 57, R9: a request to put something down or move it: by the student's own words (not those of a notice they pasted), or because it
    /// was read as one, was not work for the answer, and the turn went there ("备忘：明天带电脑" has none of the words).
    /// </summary>
    private bool WantsCalendar(string message, ChatReply reply) =>
        AsksCalendar(OwnWords(message)) || reply.Route?.Kind == PlannerKind && _forPlans == message;

    /// <summary>The message of this turn when it was read as an entry or a change and was not work for the answer (design 57, R1).</summary>
    private string? _forPlans;

    /// <summary>
    /// Design 57, R9: the answer names an hour or a day that the student did not say and that stands in none of the plans read: the model made it
    /// up. "安排如下：日期：2026-12-18 时间：09:00 - 10:00 事项：带电脑", with nothing staged, reads as if it were arranged (7B, 12-17).
    /// </summary>
    private bool MadeUpWhen(string answer, string message, Ledger read)
    {
        var today = FrameClock().Date;
        var plans = read.Calendar + "\n" + read.Tasks + "\n" + string.Join("\n", read.Waiting.Values);
        var hours = IntentFrame.AllTimes(message).SelectMany(t => new[] { t.Start, t.End }).ToHashSet(StringComparer.Ordinal);
        var days = ImageEvents.DatesIn(message, today).Select(d => d.Date.Date).Append(today).ToHashSet();
        return IntentFrame.AllTimes(answer).Any(t => !hours.Contains(t.Start) && !plans.Contains(t.Start, StringComparison.Ordinal))
               || ImageEvents.DatesIn(answer, today).Any(d => !days.Contains(d.Date.Date) && !plans.Contains(d.Date.ToString("yyyy-MM-dd"), StringComparison.Ordinal));
    }

    /// <summary>The titles and the day of the examples in the chat prompt ("schedule.add : {…"title":"写草稿"}").</summary>
    private static readonly string[] ExampleTitles = ["写草稿", "写终稿"];
    private const string ExampleDay = "2026-12-27";

    /// <summary>22a S7: the student leaves it to the assistant to find the day or the hour ("帮我安排周六的复习", "find a time for revision").</summary>
    private static readonly Regex LeavesItOpen = new(
        @"安排|规划|计划|排(?!球|练|队|版|骨|名|除|水|座)|复习|备考|作息|时间表|抽.{0,2}时间|找.{0,3}时间|有空|空闲|合适|建议|每天|每周"
        + @"|\b(?:plan|arrange|organi[sz]e|revis\w*|study|timetable|fit|find\s+(?:me\s+)?(?:a\s+|some\s+)?time|free\s+time|best\s+time|suggest\w*|every\s+day|each\s+day|daily)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 22a, S7 (12-17, Fable): a card the model asks for holds only what the student said or what was read for them in this turn. A title copied
    /// from the example in the prompt, a day or an hour nobody gave: the call is not run and the model is told what is missing, so it asks. Where the
    /// student leaves the day or the hour to the assistant, only the copied title counts. <paramref name="seen"/>: what the model was given to read.
    /// </summary>
    private (string What, string Said)? NotSaid(AgentProtocol.Call call, string message, string seen)
    {
        string Arg(string name) => call.Args.TryGetValue(name, out var v) ? v.Trim() : string.Empty;
        var title = Arg("title");
        if (ExampleTitles.Contains(title) && !seen.Contains(title, StringComparison.Ordinal))
            return ("title", PromptLanguage.L($"「{title}」是示例里的标题，学生没有说过，没有做。标题用学生自己的话；学生没有要加东西，就直接回答。",
                $"\"{title}\" is the title of the example; the student did not say it, so nothing was done. Use the student's own words, or just answer if nothing is to be added."));
        // a whole notice of the turn before as the name of a task (3B, "把周六改成周日", 12-17)
        if (title.Count(SearchTerms.IsCjk) > 40 || title.Length > 100 || Passage.IsMatch(title))
            return ("title", PromptLanguage.L("标题写成了一整段话，没有做。标题只写这件事叫什么；学生没有要加东西，就直接回答。",
                "The title is a whole passage, so nothing was done. A title only names the thing; just answer if nothing is to be added."));
        // a thing nobody spoke of: 「完成week 13的测验准备」 of "my lecturer changed the quiz to week 13", 「周一请假」 of "i was sick on monday", 「周五加任务」 of 「给周五加个任务」 (3B, 12-26)
        if (title.Length > 0 && !LeavesItOpen.IsMatch(message) && (SaidShare(title, message) < 0.34 && SaidShare(title, seen) < 0.8 || OnlyAsksToAdd(IntentFrame.WithoutDatesAndTimes(title))))
            return ("title", PromptLanguage.L($"「{title}」不是学生说的事，没有做。学生没有要加东西，就直接回答；要加，标题用学生自己的话，没有说名字就问叫什么。",
                $"\"{title}\" is nothing the student spoke of, so nothing was done. If they did not ask to add anything, just answer; if they did, use their own words, and ask for the name if they gave none."));
        if (!call.ToolName.Equals("schedule.add", StringComparison.OrdinalIgnoreCase) || LeavesItOpen.IsMatch(message)) return null;
        var today = FrameClock().Date;
        if (DateTime.TryParseExact(Arg("date"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day)
            && !DayStands(day, seen, today) && ImageEvents.DatesIn(message, today).Count == 0)   // a day the student said is put right by S4
            return ("day", PromptLanguage.L("学生没有说是哪一天，没有做。不要自己填日期，问学生是哪一天。", "The student did not say which day, so nothing was done. Do not fill in a date; ask which day."));
        if (Regex.IsMatch(Arg("start"), @"^\d{2}:\d{2}$") && !seen.Contains(Arg("start"), StringComparison.Ordinal) && IntentFrame.AllTimes(message).Count == 0
            && !IntentFrame.AllTimes(seen).Any(t => t.Start == Arg("start") || t.End == Arg("start")))
            return ("hour", PromptLanguage.L("学生没有说几点，没有做。不要自己填钟点，问学生几点。", "The student did not say what time, so nothing was done. Do not fill in an hour; ask what time."));
        return null;
    }

    /// <summary>How much of a name stands in the words: the pairs of its Chinese characters and its other words, of which the first four letters count.</summary>
    internal static double SaidShare(string title, string words)
    {
        var parts = new List<string>();
        foreach (Match run in Regex.Matches(title, @"[\u4e00-\u9fff]+|[A-Za-z]{2,5}\d{2,4}|[A-Za-z][A-Za-z'’]+|\d+"))   // a course code is one word
            if (SearchTerms.IsCjk(run.Value[0])) parts.AddRange(run.Length == 1 ? [run.Value] : Enumerable.Range(0, run.Length - 1).Select(i => run.Value.Substring(i, 2)));
            else if (!Regex.IsMatch(run.Value, "^(?:the|an?|my|our|to|for|of|on|at|in|and|with)$", Loose)) parts.Add(run.Length > 5 && !char.IsAsciiDigit(run.Value[^1]) ? run.Value[..4] : run.Value);
        return parts.Count == 0 ? 1 : parts.Count(p => words.Contains(p, StringComparison.OrdinalIgnoreCase)) / (double)parts.Count;
    }

    /// <summary>A sentence ends inside it and another begins.</summary>
    private static readonly Regex Passage = new(@"[。！？\n]\s*\S{2,}|[.!?]\s+[A-Z]\w+\s+\w+\s+\w+", RegexOptions.CultureInvariant);

    /// <summary>S7: a task whose due date nobody said loses the date, not the task.</summary>
    private AgentProtocol.Call? UnsaidDue(AgentProtocol.Call call, string message, string seen) =>
        !call.ToolName.Equals("schedule.add", StringComparison.OrdinalIgnoreCase) && AddingTools.Contains(call.ToolName)
        && call.Args.TryGetValue("due", out var due) && due.Trim() == ExampleDay && !DayStands(DateTime.Parse(ExampleDay, System.Globalization.CultureInfo.InvariantCulture), seen, FrameClock().Date)
        && !LeavesItOpen.IsMatch(message)
            ? call with { Args = call.Args.Where(a => a.Key != "due").ToDictionary(a => a.Key, a => a.Value, StringComparer.OrdinalIgnoreCase) }
            : null;

    internal static readonly string[] MalayMonths = ["Januari", "Februari", "Mac", "April", "Mei", "Jun", "Julai", "Ogos", "September", "Oktober", "November", "Disember"];

    /// <summary>The day stands in the text: read there as a date, or its number next to its month ("14 – 18 December" holds the 14th).</summary>
    internal static bool DayStands(DateTime day, string text, DateTime today)
    {
        if (ImageEvents.DatesIn(text, today).Any(d => d.Date.Date == day.Date)) return true;
        var en = System.Globalization.CultureInfo.InvariantCulture.DateTimeFormat;
        var month = $@"(?:(?<!\d)0?{day.Month}\s*月|(?<!\d)0?{day.Month}(?=\s*[-/.])|(?<=[-/.]\s*)0?{day.Month}(?!\d)|\b{en.GetMonthName(day.Month)}\b|\b{en.GetAbbreviatedMonthName(day.Month)}\b|\b{MalayMonths[day.Month - 1]}\b)";
        var number = $@"(?<!\d)0?{day.Day}(?!\d)";
        return Regex.IsMatch(text, $@"{number}[^\n]{{0,25}}?{month}|{month}[^\n]{{0,25}}?{number}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>S7: the first day written in the answer that stands nowhere in what the model was given; null when there is none. "今天是12月17日" is the clock's.</summary>
    public static string? UnsaidDay(string answer, string seen, DateTime today)
    {
        foreach (var (text, date) in ImageEvents.DatesIn(answer, today).Select(d => (d.Text, d.Date.Date)))
        {
            if (!text.Any(char.IsDigit) || DayStands(date, seen, today)) continue;
            var at = answer.IndexOf(text, StringComparison.Ordinal);
            // "5/10 = 0.5", said of a load factor, is no fifth of October (12-24)
            if (at >= 0 && Regex.IsMatch(text, @"^\d{1,2}/\d{1,2}$") && (Regex.IsMatch(answer[(at + text.Length)..], @"^\s*[=×*+]") || Regex.IsMatch(answer[..at], @"[=×*+]\s*$"))) continue;
            if (date == today && Regex.IsMatch(answer[Math.Max(0, at - 14)..Math.Max(0, at)], @"今天|现在|目前|\btoday\b|\bnow\b", RegexOptions.IgnoreCase)) continue;
            return text;
        }

        return null;
    }

    /// <summary>S6-1, S6-2, S6-3 on the answer of a turn.</summary>
    private ChatReply Settle(string message, ChatReply reply, Ledger before, Ledger after)
    {
        // K1 (12-14): a question the guide answered is not a calendar request (22a §9.2, S6-3), even when it says "remind me"
        if (reply.ByProgram || reply.Route?.Kind == HowToKind || !WantsCalendar(message, reply) || !Same(before, after)) return reply;
        // design 57 (12-17): a text was asked for, not a change ("写一条通知，说周五的讨论改到周六"), and it is there; its own words are no claim
        if (IsWorkNow(message) && WorkNow.WantsText(message) && reply.Answer.Trim().Length > 0 && !NoNewProposal.IsMatch(reply.Answer)) return reply;
        // S6-2: nothing happened; the model's word that it added, changed, cancelled or will do so goes, and so do tool names
        var answer = StagedTruth.Strip(reply.Answer, piece => StagedTruth.IsClaimForLedger(piece) || ChangedClaim.IsMatch(piece) || ToolName.IsMatch(piece));
        if (FillerOnly.IsMatch(answer) || MadeUpWhen(answer, message, after)) answer = string.Empty;
        var notes = reply.Notes.ToList();
        if (ProgramSaid.IsMatch(answer) || notes.Any(n => ProgramSaid.IsMatch(n)))
            return answer == reply.Answer ? reply : reply with { Answer = answer.Length > 0 ? answer : notes.FirstOrDefault(n => ProgramSaid.IsMatch(n)) ?? reply.Answer };
        // S6-3: the program says it, with the reason
        notes.RemoveAll(n => NoNewProposal.IsMatch(n));
        // 12-24: with no model nothing was asked of the student: "say which thing, which day" would be wrong of a sentence that said both
        var how = reply.ServedBy == "standby" ? string.Empty : HowToSay(message);
        answer = StagedTruth.Strip(answer, piece => NoNewProposal.IsMatch(piece)); if (how.Trim().Length > 0) answer = answer.Replace(how.Trim(), string.Empty);   // it is said once, below
        var said = FrameMessages.T43() + how;
        answer = answer.Trim().Length == 0 ? said : answer.TrimEnd() + "\n" + said;
        return reply with { Answer = answer, Notes = notes };
    }

    public static bool AsksCalendarForTests(string message) => AsksCalendar(message);
}
