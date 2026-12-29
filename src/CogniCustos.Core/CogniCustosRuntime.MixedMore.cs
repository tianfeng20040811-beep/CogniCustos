using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, a fifth batch of long talks: "and tasks?" after the entries of a week, the last and the nearest deadline, "do the same meeting again next week", two things finished in one sentence, which of
/// two comes first, 「改到和期末同一天」, a study plan "for the final" that said nothing of the final.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string MmLeadEn = @"^\s*(?:(?:and|so|ok(?:ay)?|then|also|but|btw)[,\s]+)*", MmLeadZh = @"^(?:那么?|还有|然后|所以|请问|再问一?下|[，,\s])*", MmX = @"(?:(?:the|my|our)\s+)?(?<{0}>[^,;?!\n]{{2,40}}?)";

    private static readonly Regex
        MmTasksEn = new(MmLeadEn + @"(?:(?:what|how)\s+about\s+|any\s+|and\s+)?(?:(?:the|my|any|other)\s+)*(?:tasks?|deadlines?|assignments?|homework|hand-?ins?|to-?dos?|(?:things|stuff)\s+due|due\s+(?:things|stuff|dates?))(?:\s+(?:then|too|as\s+well|due))?\s*\?*\s*$", Loose),
        MmTasksZh = new(MmLeadZh + @"(?:我的?)?(?:任务|作业|待办|截止日期|要交的(?:东西|作业|任务)?)(?:呢|有吗|有没有|有哪些|有什么|是哪些)?[？?。\s]*$", RegexOptions.CultureInvariant),
        MmDeadlineEn = new(MmLeadEn + @"(?:(?:what|which|when)(?:['’]s|\s+is|\s+are)?\s+)?(?:my|the)\s+(?:very\s+)?(?:(?<last>latest|last|furthest|farthest)|(?<first>next|nearest|closest|earliest|first|soonest|upcoming|most\s+urgent))\s+(?:deadline|due\s+date|task(?:\s+due)?|hand-?in|submission|assignment\s+due|thing\s+(?:due|to\s+hand\s+in))(?:\s+(?:(?:that\s+)?(?:do\s+)?i(?:['’]ve\s+got|\s+have)|of\s+mine))?\s*\?*\s*$"
            + "|" + MmLeadEn + @"which\s+(?:deadline|task|one|hand-?in)\s+is\s+(?:due\s+)?(?:the\s+)?(?:(?<last>latest|last|furthest|farthest)|(?<first>next|nearest|closest|earliest|first|soonest|most\s+urgent))(?:\s+(?:one|away|due))?\s*\?*\s*$"
            + "|" + MmLeadEn + @"what(?:['’]s|\s+is)\s+due\s+(?:(?<last>last|latest)|(?<first>first|next|soonest|earliest))\s*\?*\s*$|" + MmLeadEn + @"what\s+(?:do|should|must)\s+i\s+(?:have\s+to\s+|need\s+to\s+)?(?:hand\s+in|submit|turn\s+in)\s+(?:(?<last>last)|(?<first>first|next))\s*\?*\s*$", Loose),
        MmDeadlineZh = new(MmLeadZh + @"(?:我)?(?:最(?:(?<last>晚|迟|后|远)|(?<first>近|早|先|快|急|紧))(?:的一?[个项件]?|一[个项件]|要)?(?:截止(?:日期)?|到期|要?交)的?(?:任务|作业|东西|日期)?(?:是)?(?:哪一?[个项件天]|什么(?:时候)?|几号|啥)?|哪一?[个项件](?:任务|作业|截止(?:日期)?)?的?(?:截止(?:日期)?|到期)?(?:是)?(?:最(?:(?<last>晚|迟|后|远)|(?<first>近|早|先|快|急))|(?<first>先))(?:截止|到期|要?交)?|(?<first>下一?)[个项件](?:截止(?:日期)?|到期|要?交)的?(?:任务|作业|东西)?(?:是)?(?:哪一?[个项件天]|什么(?:时候)?|几号|啥)?)[的了呢啊呀]?\s*[？?。]*\s*$", RegexOptions.CultureInvariant),
        MmOfWork = new(@"截止|到期|交|任务|作业|\b(?:deadlines?|due|tasks?|hand|submi\w+|assignments?|turn)\b", Loose),
        MmOtherEdge = new(MmLeadEn + @"(?:the\s+)?(?:(?<last>latest|last|furthest|farthest)|(?<first>next|nearest|closest|earliest|first|soonest))(?:\s+one)?\s*\?*\s*$|" + MmLeadZh + @"最(?:(?<last>晚|迟|后|远)|(?<first>近|早|先|快|急))的?(?:一?个|那个)?呢[？?。\s]*$", Loose),
        MmLastOne = new(MmLeadEn + @"(?:(?:what|which)(?:['’]s|\s+is)\s+)?(?:the\s+)?(?:(?<last>last)|(?<first>first))\s+one(?:\s+(?:again|about))?\s*\?*\s*$|" + MmLeadZh + @"(?:(?<last>最后)那?一?|(?<first>第一)那?)[个件项条](?:事情?|任务|安排)?(?:是)?(?:什么|哪一?[个件项条]|啥)?[呢啊呀]?[？?。\s]*$", Loose),
        MmAgain = new(@"\b(?:again|same|repeat|another)\b|再(?!说|看|讲|问|想|聊|议)|重复|也(?=开|来|约)", Loose),
        MmAgainGlue = new(@"\b(?:do|have|repeat|book|add|schedule|plan|hold|put|run|let['’]?s|can|could|we|you|i|want|to|the|my|our|same|again|another|one|also|too|as\s+well|for|in|on|please|pls|and|a|an|of|it|that|this)\b|再|重复|照旧|同样|一样|也|帮我|请|把|我们?|咱们?|想|要|[开来约加安排搞弄办订]+一?[次场个下回]?|一?[次场回]|吧|的|了|时间|同一", Loose),
        MmAnd = new(@"\s*[，,；;。]\s*(?:and\s+)?(?:也|然后|还有|再|还)?|\s+and\s+(?:also\s+|then\s+)?|(?<=[了完])(?:，|,|\s)*(?=[^，,。\s]{1,6}也)", Loose),
        MmDoneEn = new(@"^\s*(?:(?:ok(?:ay)?|btw|yay|finally|update)[,:\s]+)*(?:(?:the|my|our)\s+)?(?<x>[^,.;?!\n]{3,40}?)\s+(?:(?:is|are)\s+)?(?:(?:all|already|finally|now)\s+)*(?:done|finished|completed?|submitted|handed\s+in|returned|paid)(?:\s+(?:already|lah|liao|now|yay|today|just\s+now))*\s*[.!]*\s*$", Loose),
        MmSameDayZh = new(@"^(?<a>.*?)(?:改|挪|移|换|推迟|推|提前|调|放|安排|定)?(?:到|成|在|去)\s*(?:和|跟|与|同|像)(?<x>[^，,。？?！!\n]{1,16}?)(?:是|在)?(?:同一?天|同日|一天|那一?天|当天)(?<z>[^\n]{0,20})$", RegexOptions.CultureInvariant),
        MmFirstEn = new(MmLeadEn + @"(?:(?:is|does|will)\s+" + string.Format(CultureInfo.InvariantCulture, MmX, "a") + @"\s+(?:(?:come|be|due|happening)\s+)?(?<rel>before|after|earlier\s+than|later\s+than)(?<or>\s+or\s+(?:before|after))?\s+" + string.Format(CultureInfo.InvariantCulture, MmX, "b")
            + @"|(?:which|what)(?:\s+one)?(?:['’]s|\s+is|\s+comes?|\s+goes)?\s+(?:due\s+|up\s+)?(?:first|earlier|sooner|later|last|nearer|closer|(?:more|most)\s+urgent)[,:\s]+" + string.Format(CultureInfo.InvariantCulture, MmX, "a") + @"\s+or\s+" + string.Format(CultureInfo.InvariantCulture, MmX, "b")
            + "|" + string.Format(CultureInfo.InvariantCulture, MmX, "a") + @"\s+or\s+" + string.Format(CultureInfo.InvariantCulture, MmX, "b") + @"[,\s]+(?:which|what)(?:\s+(?:one|is|comes?|goes))*\s+(?:first|earlier|sooner|later|last))\s*\?*\s*$", Loose),
        MmFirstZh = new(MmLeadZh + @"(?:(?<a>[^，,。？?！!\n]{1,14}?)(?:和|跟|与|还是)(?<b>[^，,。？?！!\n]{1,14}?)[，,]?\s*(?:哪一?[个项场件]|谁)(?:的)?(?:日期|时间)?(?:比较|更|最|会|要)?(?:先|早|近|晚|后|迟|紧?急|紧|赶|在前面?|在后面?)(?:交|到|开始|考|截止|来|一点|些)?"
            + @"|(?<a>[^，,。？?！!\n]{1,14}?)(?:是不是|是|会|要)?(?:在|比)(?<b>[^，,。？?！!\n]{1,14}?)的?(?<rel>前面|之前|以前|前|后面|之后|以后|后|早|晚|先)(?<or>还是(?:之|以)?(?:后|前|晚|早)面?)?)[吗么呢啊的]*[？?。\s]*$", RegexOptions.CultureInvariant),
        MmFreeRight = new(MmLeadEn + @"i(?:['’]?m|\s+am)\s+(?<s>free|busy|available)\s+(?<d>[^,;?!\n]{3,30}?)[,\s]+(?:right|correct|yeah|yes|or\s+not|isn['’]?t\s+it)\s*\?*\s*$", Loose),
        MmExam = new(@"(?<k>期末(?!报告|项目|作业|论文)|期中(?!报告|项目|作业|论文)|考试|测验|小测)|\b(?<k>finals?(?!\s+(?:report|project|year|paper\s+draft|presentation))|mid-?terms?|exams?|tests?|quiz(?:zes)?)\b", Loose);

    /// <summary>The turn in which the last or the nearest deadline was told.</summary>
    private int _deadlineTold = -9;

    private static readonly Regex MmThat = new(@"^(?:that|it|this|那|它|这|是|那个|这个|那天|这天)$", Loose);

    /// <summary>The exam a study plan was asked for, and in which turn: "how many days do I have" is until then.</summary>
    private (string Title, int Turn)? _planExam;

    /// <summary>Read near the head of the mixed talk; a sentence in other words, an answer, or nothing.</summary>
    private async Task<(ChatReply? Reply, string Message)?> MixedMoreAsync(string message, bool english, CancellationToken ct)
    {
        // "what do I have next week", "and tasks?": what is due in those days, and after them
        if ((english ? MmTasksEn : MmTasksZh).IsMatch(message) && _dayBefore is var (asked, turn) && _turnNo - turn <= 2 && asked.Of != "due"
            && await DayReplyAsync(message, asked with { Of = "due", Free = false, Part = null, Thing = string.Empty, Assumed = true }, ct).ConfigureAwait(false) is { } tasks) return (tasks, message);

        // "what's my latest deadline?", "and the closest one?"
        var edge = (english ? MmDeadlineEn : MmDeadlineZh).Match(message);
        if (edge.Success && !MmOfWork.IsMatch(message)) edge = System.Text.RegularExpressions.Match.Empty;   // 「哪个最早」 right after a list is about the list
        if (!edge.Success && _turnNo - _deadlineTold <= 2) edge = MmOtherEdge.Match(message);
        if (edge.Success)
        {
            var doneSaid = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && DoneWaits(t)).Select(t => t.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var due = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && !doneSaid.Contains(a.Title)).ToList();
            if (due.Count == 0) return (FrameReply(FrameMessages.T271None()), message);
            _deadlineTold = _turnNo;
            var day = (edge.Groups["last"].Success ? due[^1] : due[0]).Day.Date;
            var those = due.Where(a => a.Day.Date == day).Select(a => a.Line).Take(3).ToList();
            return (Listed(message, FrameMessages.T271(edge.Groups["last"].Success, those), those), message);
        }

        // "what's the last one?" right after a list
        if (MmLastOne.Match(message) is { Success: true } one && (_manyListed is { Lines.Count: > 1 } many && _turnNo - many.Turn <= 2 ? many.Lines : _dayListed is { Count: > 1 } listed && _turnNo - _listedTurn <= 2 ? listed : null) is { } lines)
        {
            var keep = _manyListed;
            var its = one.Groups["last"].Success ? lines[^1] : lines[0];
            var told = Listed(message, one.Groups["last"].Success ? FrameMessages.T271Last(its) : FrameMessages.T234([its]), [its]);
            _manyListed = keep;   // "and the other one to 4" is still of that list
            return (told, message);
        }

        if (english && MmFreeRight.Match(message) is { Success: true } free) return (null, $"am I {free.Groups["s"].Value.ToLowerInvariant()} {free.Groups["d"].Value}?");
        if (await AgainNextWeekAsync(message, english, ct).ConfigureAwait(false) is { } again) return (null, again);
        if (await WhichOfTwoAsync(message, english, ct).ConfigureAwait(false) is { } order) return (order, message);
        if (await BothDoneAsync(message, english, ct).ConfigureAwait(false) is { } both) return (both, message);

        // 「把实验三报告改到和期末同一天」
        if (!english && message.Length <= 60 && MmSameDayZh.Match(message) is { Success: true } same && await SaidThingAsync(same.Groups["x"].Value, ct).ConfigureAwait(false) is [var day0])
            return (null, $"{same.Groups["a"].Value}改到{DayText(day0.Day, false)}{same.Groups["z"].Value}");
        return null;
    }

    /// <summary>The entries, cards and tasks that what was said may mean: one of its own name, one that holds the words, or every final when "the final" is said.</summary>
    private async Task<List<(string Title, bool Task, string Line, DateTime Day)>> SaidThingAsync(string words, CancellationToken ct)
    {
        words = Regex.Replace(words.Trim(), @"^(?:the|my|our|that|this)\s+|^(?:我的|那个|这个|把|将)", string.Empty, Loose).Trim();
        if (words.Length < 2) return [];
        var ahead = await AheadAsync(ct).ConfigureAwait(false);
        var names = ahead.Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var called = OneCalled(words, names) ?? LooselyCalled(words, names);
        var its = called is not null ? ahead.Where(a => PlannerTools.SplitPlace(a.Title).Title.Trim() == called).ToList() : ahead.Where(a => OtherTongue.Alike(words, PlannerTools.SplitPlace(a.Title).Title)).ToList();
        if (its.Count == 0 && OtherTongue.Of(words, names) is var other && other != words) its = ahead.Where(a => PlannerTools.SplitPlace(a.Title).Title.Trim() == other.Trim()).ToList();
        return its;
    }

    /// <summary>"is the final before or after the lab report", 「期末和实验报告哪个先」: both, in the order of their days, with yes or no in front when that was asked.</summary>
    private async Task<ChatReply?> WhichOfTwoAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 90 || (english ? MmFirstEn : MmFirstZh).Match(message) is not { Success: true } m || WorkNow.WantsText(message) || !english && m.Groups["rel"].Success && !Regex.IsMatch(message, "吗|么|是不是|还是|[?？]")) return null;   // 「小组会在图书馆前面」 tells of a place
        var (a, b) = (MmThat.IsMatch(m.Groups["a"].Value.Trim()) ? await TalkedOfAsync(ct).ConfigureAwait(false) : await SaidThingAsync(m.Groups["a"].Value, ct).ConfigureAwait(false), await SaidThingAsync(m.Groups["b"].Value, ct).ConfigureAwait(false));
        if (a.Count == 0 || b.Count == 0 || a.Count + b.Count > 5 || a.Any(x => b.Any(y => y.Line == x.Line))) return null;
        static DateTime At((string Title, bool Task, string Line, DateTime Day) x) => x.Day.Date + (FxClock(FxHours.Match(x.Line).Groups["a"])?.ToTimeSpan() ?? TimeSpan.FromHours(x.Task ? 23.98 : 0));
        var lines = a.Concat(b).OrderBy(At).Select(x => x.Line).ToList();
        var head = string.Empty;
        if (m.Groups["rel"].Success && !m.Groups["or"].Success && a.Count == 1 && b.Count == 1)
        {
            var before = At(a[0]) < At(b[0]);
            var asked = Regex.IsMatch(m.Groups["rel"].Value, "before|earlier|前|早|先", Loose);
            head = before == asked ? PromptLanguage.A("是的。", "Yes. ", "Ya. ") : PromptLanguage.A("不是。", "No. ", "Tidak. ");
        }
        else if (m.Groups["or"].Success && a.Count == 1 && b.Count == 1) head = FrameMessages.T274Order(At(a[0]) < At(b[0]));

        if (lines.Count == 2) _twoTold = (lines[0], lines[1], _turnNo);

        return Listed(message, head + FrameMessages.T211() + "\n" + string.Join("\n", lines.Select(l => "- " + l)), lines);
    }

    /// <summary>"do the same meeting again next week", 「下周再开一次小组会」: the sentence the older rule reads ("again, same time as last time"), with the name in it.</summary>
    private async Task<string?> AgainNextWeekAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 70 || AsksByForm(message) || ChangeAsked.IsMatch(message) || !MmAgain.IsMatch(message) || (FxInTwoWeeks.Match(message) is { Success: true } two ? two : FxNextWeek.Match(message)) is not { Success: true } week || AsksToDelete(message)) return null;
        var plain = FxSameHour.Replace(message.Remove(week.Index, week.Length), " ");
        if (HourSaid.IsMatch(plain) || ImageEvents.DatesIn(plain, FrameClock().Date).Count > 0 || SaysDay(plain)) return null;
        var words = Regex.Replace(MmAgainGlue.Replace(plain, " "), @"[\s\p{P}]+", " ").Trim();
        if (words.Length < 2) return null;
        var names = (await NamesThereAsync(ct).ConfigureAwait(false)).ToList();
        if ((OneCalled(words, names) ?? LooselyCalled(words, names)) is not { } name || (await AheadAsync(ct).ConfigureAwait(false)).All(a => a.Task || !SaidWhole(name, PlannerTools.SplitPlace(a.Title).Title))) return null;
        return english ? $"book {name} again {week.Value}, same time as last time" : $"{name}{week.Value}再来一次，和上次一样的时间";
    }

    /// <summary>"I finished the lab report and returned the book", 「实验报告写完了，书也还了」: every part tells of a task of its own.</summary>
    private static readonly Regex AnyVerb = new(@"\b(?:is|are|was|were|have|has|need|add|move|push|change|to|at|on|by|remind|tomorrow|today)\b|改|挪|推|加|提醒|明天|今天|要|没", Loose);

    private async Task<ChatReply?> BothDoneAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 100 || AsksByForm(message)) return null;
        var open = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).ToList();
        if (open.Count == 0) return null;
        if (english && MmDoneEn.Match(message) is { Success: true } alone && !NotDoneYet.IsMatch(message) && !message.Contains(" and ", StringComparison.OrdinalIgnoreCase) && !TellsDone(message)
            && LooselyCalled(alone.Groups["x"].Value, open.Select(t => t.Title).ToList()) is { } its) return StageDone([open.First(t => t.Title == its)]);
        var parts = MmAnd.Split(message.Trim(' ', '.', '。', '!', '！')).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (parts.Count is < 2 or > 4) return null;
        var found = new List<TaskItem>();
        foreach (var part in parts)
        {
            if ((DoneOf(part) ?? (found.Count > 0 ? BareOf(part) : null)) is not { } task || found.Contains(task)) return null;
            found.Add(task);
        }

        return StageDone(found);

        // "done with lab report 3 AND the book": the second one has no word of its own
        TaskItem? BareOf(string part)
        {
            var words = Regex.Replace(part, @"^\s*(?:(?:also|the|my|our|and|还有|以及|连|另外)\s*)+|\s*(?:too|as\s+well|也是?|一起)?[\s\p{P}]*$", string.Empty, Loose).Trim();
            if (words.Length is < 2 or > 40 || AnyVerb.IsMatch(words)) return null;
            return DoneNamed(words, open) is [var one] ? one : LooselyCalled(words, open.Select(t => t.Title).ToList()) is { } loose ? open.First(t => t.Title == loose) : null;
        }

        TaskItem? DoneOf(string part)
        {
            if (NotDoneYet.IsMatch(part)) return null;
            var said = english && !Regex.IsMatch(part, @"^\s*(?:i|we|the|my|our)\b", Loose) ? "I " + part : part;
            if (TellsDone(said) && DoneThing(said) is { Length: > 1 } thing) return DoneNamed(thing, open) is [var one] ? one : LooselyCalled(thing, open.Select(t => t.Title).ToList()) is { } loose ? open.First(t => t.Title == loose) : null;
            if (english || MtDoneZh.Match(part) is not { Success: true } over) return null;
            var (x, v) = (over.Groups["x"].Value.Where(c => char.IsLetterOrDigit(c) && c is not ('也' or '都' or '已' or '经')).ToList(), over.Groups["v"].Value);
            return open.Where(t => t.Title.Contains(v, StringComparison.Ordinal) && x.All(c => t.Title.Contains(c, StringComparison.OrdinalIgnoreCase))).ToList() is [var whose] ? whose : null;
        }
    }

    /// <summary>
    /// "make me a study plan for the final": a plan is made from tasks, and the final stands in the calendar only. It is work to plan for all the same: the exams of the calendar the request
    /// names, by their kind or their name (the plan is then for them alone), or by the words of its scope (「线代的复习」: beside the tasks called so). <c>Far</c>: one named that lies further
    /// ahead than a plan looks. The request of 12-26 was planned with the library book alone.
    /// </summary>
    private async Task<(List<(int Id, string Title, DateTime Day, bool ByName)> Exams, (string Title, DateTime Day)? Far)> ExamsNamedAsync(string message, PlanAsk ask, DateTime now, CancellationToken ct)
    {
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var kind = MmExam.Match(message);
        var scope = ask.Scope?.Where(f => f.Length > 1 && !MmOnlyExam.IsMatch(f)).ToList();
        if (!kind.Success && scope is not { Count: > 0 }) return ([], null);
        var any = Regex.IsMatch(kind.Groups["k"].Value, "^(?:考试|exams?)$", Loose);
        var word = Regex.Replace(kind.Groups["k"].Value, "^期(?<k>末|中)$", "期${k}考试") is var w && Regex.IsMatch(w, "^finals?$", Loose) ? "final exam" : w;
        var there = (await Schedule.ListRangeAsync(Iso(now.AddDays(1)), Iso(now.AddDays(120)), ct).ConfigureAwait(false)).Where(b => b.Id > 0)
            .Select(b => (b.Id, Title: PlannerTools.SplitPlace(b.Title).Title, Day: DateTime.Parse(b.Date, CultureInfo.InvariantCulture))).Where(e => StudyPlanner.KindOf(e.Title) == PlanKind.Exam && !StudyPlanner.IsStudyTitle(e.Title)).DistinctBy(e => e.Title).ToList();
        var whole = there.Where(e => SaidWhole(message, e.Title)).ToList();
        var byKind = whole.Count > 0 ? whole : kind.Success ? there.Where(e => any || OtherTongue.Alike(word, e.Title)).ToList() : [];
        // "for the ABC221 final", with two finals there: the one of that course
        if (byKind.Count > 1 && scope is { Count: > 0 } && byKind.Where(e => StudyPlanner.Named(e.Title, scope)).ToList() is { Count: > 0 } ofCourse) byKind = ofCourse;
        var found = byKind.Count > 0 ? byKind.Select(e => (e.Id, e.Title, e.Day, ByName: true)).ToList() : scope is { Count: > 0 } ? there.Where(e => StudyPlanner.Named(e.Title, scope)).Select(e => (e.Id, e.Title, e.Day, ByName: false)).ToList() : [];
        // 「线代的复习」, and 「线性代数考试」 stands in the calendar (12-26)
        if (found.Count == 0 && scope is [{ Length: >= 2 } shortly] && !shortly.StartsWith(StudyPlanner.Exactly) && LooselyCalled(shortly, [.. there.Select(e => e.Title)]) is { } its) found = [.. there.Where(e => e.Title == its).Select(e => (e.Id, e.Title, e.Day, ByName: true))];
        // a task to revise for it stands there already: that one is planned, as before
        var open = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && StudyPlanner.DueDay(t) is not null).Select(t => t.Title).ToList();
        found.RemoveAll(e => open.Any(t => t.Contains(e.Title, StringComparison.OrdinalIgnoreCase)));
        var last = now.Date.AddDays(StudyPlanner.LookAhead(StudyPlanner.LongPlanDays));
        var near = found.Where(e => e.Day <= last).Take(3).ToList();
        return (near, near.Count == 0 && found.FirstOrDefault(e => e.ByName) is { Title.Length: > 0 } far ? (far.Title, far.Day) : null);
    }

    private static readonly Regex MmOnlyExam = new("^(?:期末|期中|考试|期末考试|期中考试|测验|小测|备考|EXAMS?|FINALS?|QUIZ|TESTS?)$", Loose);

    /// <summary>The exams of the calendar as work to plan for: those the scope names whole, and those by number (the entry's own, below zero, which no task has).</summary>
    private async Task<IReadOnlyList<TaskItem>> ExamWorkAsync(IReadOnlyList<string>? scope, IReadOnlyCollection<int>? ids, DateTime now, int days, CancellationToken ct)
    {
        var whole = scope?.Where(s => s.StartsWith(StudyPlanner.Exactly)).ToList();
        if (ids is not { Count: > 0 } && whole is not { Count: > 0 }) return [];
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return [.. (await Schedule.ListRangeAsync(Iso(now), Iso(now.AddDays(StudyPlanner.LookAhead(days))), ct).ConfigureAwait(false)).Where(b => b.Id > 0).Select(b => (Entry: b, PlannerTools.SplitPlace(b.Title).Title))
            .Where(b => StudyPlanner.KindOf(b.Title) == PlanKind.Exam && (ids?.Contains(-b.Entry.Id) == true || whole is { Count: > 0 } && StudyPlanner.Named(b.Title, whole)))
            .Select(b => new TaskItem(-b.Entry.Id, b.Title, TimeOnly.TryParse(b.Entry.Start, CultureInfo.InvariantCulture, out var at) ? b.Entry.Date + " " + at.ToString("HH:mm", CultureInfo.InvariantCulture) : b.Entry.Date, false))];
    }

    private static HashSet<int> ExamsIn(Proposal proposal) => StudyPlanner.BlocksOf(proposal).OfType<ProposedBlock>().Select(b => b.Block.TaskId).Where(id => id < 0).ToHashSet();

    private static readonly Regex
        MmLaterZh = new(@"(?<=完[^，,。\s]{1,12}|结束|下课|散会|散场|[会课赛试医面球餐饭])\s*(?:再?过)?\s*(?<n>" + RelativeDates.LongZh + @")\s*(?:之后|以后|过后|后)(?=[，,\s再就我去还跟和给要到取买吃看做写回拿陪])|(?<=完[^，,。\s]{1,12}|结束|下课|[会课赛试])(?:之后|以后|后)\s*(?:再?过)?\s*(?<n>" + RelativeDates.LongZh + @")(?:之后|以后|后)?(?=[，,\s]*(?:再|就|我|去))", Loose),
        MmLaterEn = new(@"(?<!\bfor\s+(?:about\s+|around\s+|just\s+)?)(?<!\bhalf\s+)\b(?<n>" + RelativeDates.LongEn + @")\s+after\s+(?=(?:the|my|our)\s)", Loose);

    /// <summary>「看完牙医一个小时以后去取快递」, "call mum two hours after the group meeting": how long after the other thing ends, and the sentence without it.</summary>
    private static (string Message, int Minutes) LaterThanIt(string message)
    {
        var english = !message.Any(SearchTerms.IsCjk);
        if ((english ? MmLaterEn : MmLaterZh).Match(message) is not { Success: true } m || RelativeDates.LongIn(m.Groups["n"].Value) is not (> 0 and <= 600 and var minutes)) return (message, 0);
        return (message.Remove(m.Index, m.Length).Insert(m.Index, english ? "after " : "以后"), minutes);
    }
}

public static partial class FrameMessages
{
    /// <summary>12-26: a study plan for an exam that lies further ahead than a plan looks.</summary>
    public static string T342(string exam, DateTime day) => PromptLanguage.A($"「{exam}」在 {Day(day)}，还早：学习计划从今天起排两周，只看三周以内要考的。到时候再说一次就能排；想现在就开始，先说「加个任务：复习{exam}」，再给它一个近一点的截止日期。",
        $"\"{exam}\" is on {Day(day)}, still a long way off: a study plan covers two weeks from today and looks at exams within three weeks. Ask again nearer the time. To start now, say \"add a task: revise for {exam}\" with an earlier due date.",
        $"\"{exam}\" pada {Day(day)}, masih lama lagi: pelan belajar meliputi dua minggu dari hari ini dan melihat peperiksaan dalam tiga minggu. Minta sekali lagi apabila tarikhnya semakin dekat.");

    /// <summary>12-25: the last or the nearest day something has to be handed in.</summary>
    public static string T271(bool last, IReadOnlyList<string> lines) => last ? PromptLanguage.A($"最晚的是：{string.Join("；", lines)}。", $"The latest is: {string.Join("; ", lines)}.", $"Yang paling lewat: {string.Join("; ", lines)}.")
        : PromptLanguage.A($"最近的是：{string.Join("；", lines)}。", $"The nearest is: {string.Join("; ", lines)}.", $"Yang paling dekat: {string.Join("; ", lines)}.");

    public static string T271Last(string line) => PromptLanguage.A($"最后一个是：{line}。", $"The last one is: {line}.", $"Yang terakhir: {line}.");

    public static string T271None() => PromptLanguage.A("任务里没有还没完成又带截止日期的。", "No open task has a deadline.", "Tiada tugas belum selesai yang mempunyai tarikh akhir.");
}
