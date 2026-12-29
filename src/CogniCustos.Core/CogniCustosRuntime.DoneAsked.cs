using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-24 (real 1.5B): "I finished the outline, tick it off" was answered "The outline has been ticked off." with the task as it was, and
/// 「复习ABC123那个任务做完了，划掉吧」 was asked what it is called. The program looks for the task itself and puts "mark as done" under To confirm,
/// the way the task.complete tool does; with several it asks which, with none it says so. Nothing is marked before the student confirms.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The buttons under such an answer: "task:done:3f…", "task:drop:3f…" (proposals), "task:pick:12" (a task).</summary>
    private const string TaskDoneAction = "task:";

    private const int DoneListMax = 5;

    /// <summary>What was put under To confirm last by this flow, for "不要了" right after it.</summary>
    private List<string> _doneCards = [];

    private string _doneLanguage = "zh";

    private static readonly Regex TickAsked = new(
        @"划掉|划了吧|勾掉|勾上|打[个上]?[勾钩]|标(?:记)?(?:成|为|上)?(?:已)?(?:完成|做完)|设[成为](?:已)?完成|算(?:它|是)?(?:已)?完成"
        + @"|\b(?:tick|cross|strike)\s+(?:[\w'’-]+\s+){0,8}?off\b|\bcheck\s+(?:(?:it|that|this|them)\s+)?off\b|\bmark\b[^.!?\n]{0,60}?\b(?:done|completed?|finished)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DoneSaid = new(
        @"(?:已经?)?(?:做|写|弄|搞|看|读|背|复习|预习|整理|画|改|准备|学|听|抄|填|练)(?:完|好)(?:了|啦|咯)|(?:已经?)?(?:搞定|完成|提交|上交|交上去|交)(?:了|啦|咯)|已经?(?:做完|写完|搞定|完成|提交|交)|(?:已经?|刚刚?|刚才)?(?:还|付|寄|发|送)(?:掉|出去|回去)(?:了|啦|咯)"
        + @"|\bI(?:['’]ve|\s+have|['’]m|\s+am)?\s+(?:(?:just|already|finally|now|all)\s+)*(?:finished|completed|submitted|handed\s+in|turned\s+in|done)\b(?:\s+with\b)?"
        + @"|\b(?:done|finished)\s+with\b|\b(?:is|are)\s+(?:(?:now|all|already|finally)\s+)*(?:done|finished|completed?|submitted)\b|\b(?:is|are|was|were|(?:has|have)\s+been)\s+(?:(?:now|all|already|finally)\s+)*(?:returned|handed\s+in|turned\s+in|sent(?:\s+(?:in|off))?|paid|uploaded)\b|\bI(?:['’]ve|\s+have)?\s+(?:(?:just|already|finally|now)\s+)*(?:returned|paid|uploaded)\b|^\s*(?:(?:just|finally)\s+)?(?:finished|completed|submitted|handed\s+in|done)\b"
        + @"|\b(?:did|done)\s+(?:that|it|this)(?:\s+one)?(?:\s+(?:already|yesterday|today|just\s+now|earlier))*(?=\s*[.!]*\s*$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"mark the outline as done": what stands between is the name.</summary>
    private static readonly Regex TickVerb = new(@"\b(?:tick|cross|strike|check|mark|done|completed?|finished)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Not finished, not yet, or something said about how or when: such a sentence tells of no finished task.</summary>
    private static readonly Regex NotDoneYet = new(
        @"没|未|不|吗|[?？]|明[天早晚]|后天|下个?(?:周|星期|礼拜|月)|今晚|待会|等下|怎么|如何|什么|几|哪|多少|之后|以后|后再|再|才|就|等|如果|要|得|之前|以前|争取|打算|希望|想|提醒|记得|别忘|帮我(?!划|勾|打|标)"
        + @"|\b(?:how|what|when|where|which|once|after|before|if|until|till|should|need|must|will|would|have\s+to|not|never|no|remind|want|by|almost|nearly|half)\b|n['’]t\b|\b(?:tomorrow|tonight|later)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"今天一早就把报告交了", "我今天早上已经把报告交了": earlier today, no plan and no part of the name.</summary>
    private static readonly Regex EarlierSaid = new(@"(?:(?:今天|昨天|前天)\s*)?(?:一大?早|大清早|早上|上午|中午|昨晚)\s*就?(?=[^，。！？\n]*[了啦咯]\s*[。.！!]*\s*$)|早就(?=[^，。！？\n]*[了啦咯])|(?:昨天|前天|昨晚|前几天|上周)\s*就(?=[^，。！？\n]*[了啦咯]\s*[。.！!]*\s*$)"
        + @"|\b(?:(?:this|yesterday)\s+(?:morning|afternoon)|earlier\s+today|last\s+night)\b(?=\s*[.!]*\s*$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What is over and says so: with no task of that name it is still nothing new to do.</summary>
    private static readonly Regex OverSaid = new(
        @"已经?|早就|刚[刚才]|昨[天晚]|前天|终于|(?:早上|上午|一大?早|中午)\s*就|\bI(?:['’]ve|\s+have)?\s+(?:(?:just|already|finally|now|all)\s+)*(?:finished|completed|submitted|handed\s+in|turned\s+in)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HalfDone = new(@"(?:交|写|做|看|弄|改|背|复习|完成)了?(?:一半|一部分|一点|大半|几页)|\bhalf(?:way)?\s+(?:done|finished|through|written)\b|\b(?:did|wrote|finished|submitted|read)\s+(?:only\s+)?half\b|\b(?:almost|nearly)\s+(?:done|finished)\b|快(?:写|做|弄|改|看)?完了|差一点", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HandedIn = new(@"\b(?:handed|turned)\s+in\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TickHow = new(
        @"怎么|如何|怎样|在哪|哪里|哪儿|(?:别|不要|先不|不用|不能|没)[^，,。！!？?\n]{0,10}?(?:划|勾|打|标)|\bhow\b|\bwhere\b|\bwhy\b|\bdon['’]?t\b|\bnot\s+(?:tick|cross|mark|check)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DoneGlue = new(
        @"请|麻烦|帮我|帮忙|给我|替我|可以|能不能|能|把|将|我的|我|你|那个|这个|那条|这条|那项|这项|那|这|它|任务|待办|已经|已|刚刚|刚才|刚|终于|今天|昨天|都|全部|全|了|吧|啦|咯|的|啊|呀|哦|好|从(?=列表|清单)|列表|清单|里面|里|上"
        + @"|\b(?:please|pls|can|could|you|for|me|i|i['’]ve|i['’]m|have|has|am|is|are|the|my|a|an|it|its|that|this|them|one|off|as|so|and|just|already|finally|now|all|with|from|on|in|to|of|list|tasks?|to-?dos?|today|yesterday|thanks|thank|ok|okay|hey|hi)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DoneToken = new(@"[A-Za-z]{2,5}\s?\d{3,4}[A-Za-z]?|[A-Za-z]{2,}|\d+|\p{IsCJKUnifiedIdeographs}{2,}", RegexOptions.CultureInvariant);

    /// <summary>The student asks to tick a task off, whether or not it is named.</summary>
    public static bool AsksToTick(string? message) =>
        message is { Length: > 0 } said && TickAsked.IsMatch(said) && !TickHow.IsMatch(said) && !PartOfText.IsMatch(said) && !StagedTruth.AsksToRestore(said)
        && !WorkNow.WantsText(said) && !WorkNow.BringsText(said) && !AsksByForm(AskedPolitely.Replace(said, string.Empty));

    /// <summary>The student tells that something is finished ("大纲写完了", "I've handed in the lab report"), and nothing else.</summary>
    public static bool TellsDone(string? message) =>
        message is { Length: > 0 } said && !said.Contains('\n') && DoneSaid.IsMatch(said) && !NotDoneYet.IsMatch(said) && !WorkNow.WantsText(said) && !WorkNow.BringsText(said)
        && !AsksByForm(said) && !AsksToDelete(said);

    /// <summary>The words that name the finished thing, or "".</summary>
    internal static string DoneThing(string message)
    {
        var t = DoneGlue.Replace(DoneSaid.Replace(TickAsked.Replace(message, m => m.Value[0] >= 0x3400 ? " " : TickVerb.Replace(m.Value, " ")), " "), " ");
        return Regex.Replace(Regex.Replace(t, @"[^\p{L}\p{N}\s-]", " "), @"\s+", " ").Trim();
    }

    private static string WithDigits(string words) =>
        Regex.Replace(words, "(?<=第)[一二三四五六七八九十](?=[章节讲次周课篇题])", m => ("一二三四五六七八九十".IndexOf(m.Value[0]) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static List<string> DoneTokens(string words) => DoneToken.Matches(WithDigits(words).ToLowerInvariant())
        .SelectMany(m => m.Value[0] >= 0x3400 ? Enumerable.Range(0, m.Value.Length - 1).Select(k => m.Value.Substring(k, 2)) : [m.Value.Replace(" ", string.Empty)])
        .Where(v => !TitleStop.Contains(v)).Distinct().ToList();

    private static readonly (string Zh, string En)[] WorkWords =
        [("大纲|提纲", "outline"), ("初稿|草稿", "draft"), ("终稿|定稿", "final"), ("论文|作文", "essay|paper"), ("报告", "report"), ("作业", "homework|assignment"), ("章", "chapter"),
         ("复习", "revise|revision|review"), ("项目", "project"), ("海报", "poster"), ("幻灯片", "slides"), ("笔记", "notes"), ("测验|小测", "quiz|test")];

    /// <summary>How many of the words name this title, and of how many. More than half of them have to: 「英语作业」 is not 「数据库作业」.</summary>
    private static (int Hit, int Of) DoneMatch(string thing, string title)
    {
        // the title as the answer shows it too (a sample task has a name in each language), and the common words for work in both
        var shown = WithTitleEquivalents(WithDigits(title + " " + FrameMessages.Shown(title)).ToLowerInvariant());
        var both = WorkWords.Where(w => Regex.IsMatch(shown, w.Zh) || Regex.IsMatch(shown, $@"\b(?:{w.En})\b")).Select(w => " " + w.Zh.Replace('|', ' ') + " " + w.En.Replace('|', ' '));
        var (inTitle, words) = (DoneTokens(shown + string.Concat(both)), DoneTokens(thing));
        return (words.Count(w => inTitle.Contains(w)), words.Count);
    }

    /// <summary>The tasks the words name best: one, or those that fit equally well.</summary>
    internal static List<TaskItem> DoneNamed(string thing, IReadOnlyList<TaskItem> tasks)
    {
        var fits = tasks.Select(t => (Task: t, Fit: DoneMatch(thing, t.Title))).Where(f => f.Fit.Hit * 2 > f.Fit.Of).ToList();
        if (fits.Count == 0) return [];
        if (fits.Where(f => string.Equals(f.Task.Title.Trim(), thing, StringComparison.OrdinalIgnoreCase)).Select(f => f.Task).ToList() is [var same]) return [same];
        var best = fits.Max(f => f.Fit.Hit);
        return fits.Where(f => f.Fit.Hit == best).Select(f => f.Task).ToList();
    }

    private static readonly Regex DueThen = new(@"(?:(?:这|本|下)?个?(?:周|星期|礼拜)[一二三四五六日天末]|今天|明天|后天|\d{1,2}\s*月\s*\d{1,2}\s*[号日]|\d{1,2}\s*[号日])(?:之?前)?(?:要|就|得)?(?:截止|到期|要?交)的|\b(?:that\s+(?:is|was)\s+|which\s+is\s+)?due\s+(?:on\s+|by\s+)?(?:(?:this|next)\s+)?(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|\d{1,2}(?:st|nd|rd|th)?\s+[A-Z][a-z]+)\b(?=\s+(?:is|was|has|and|which|that|I)\b)", Loose);

    private async Task<ChatReply?> TaskDoneAskedAsync(string message, CancellationToken ct)
    {
        // 「除了保险表格，别的待办我都做完了，勾掉吧」: all the others, and the named one stays (12-28: it was the only one that was ticked)
        if ((ArDoneBut.Match(message) is { Success: true } but7 ? but7 : ArDoneButZh.Match(message)) is { Success: true } but9)
        {
            var open9 = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).ToList();
            var stay9 = open9.Where(t => GwNames(but9.Groups["x"].Value, t.Title) || FbNames(but9.Groups["x"].Value, t.Title)).ToList();
            if (stay9.Count == 0 && LooselyCalled(but9.Groups["x"].Value, open9.Select(t => t.Title).ToList()) is { } loosely9) stay9 = [.. open9.Where(t => t.Title == loosely9)];
            if (stay9.Count > 0 && open9.Count > stay9.Count && open9.Count - stay9.Count <= 8) return StageDone([.. open9.Except(stay9)]);
        }

        var over = OverSaid.IsMatch(message);
        // 「实验报告交了一半，算完成不」, "the essay is half done, tick it?": it stays open (12-27)
        if (HalfDone.IsMatch(message) && DoneNamed(DoneThing(HalfDone.Replace(message, " ")), (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).ToList()) is [var part])
            return FrameReply(FrameMessages.T404(DayMessages.DueLine(part)));
        // 「这周六截止的那个报告我写完了」, "that report due Saturday is done": the day it is due tells which, and is no part of its name
        var dueOn = DueThen.Match(message) is { Success: true } then && ImageEvents.DatesIn(then.Value, FrameClock().Date) is [var on] ? on.Date : (DateTime?)null;
        if (dueOn is not null) message = DueThen.Replace(message, " ", 1).Trim();
        if (!NotDoneYet.IsMatch(EarlierSaid.Replace(message, " "))) message = EarlierSaid.Replace(message, " ").Trim();
        var asked = AsksToTick(message);
        // a plain "大纲写完了" while a question is open may be the answer to it
        if (!asked && (CurrentFrame is { Waiting: not "none" } || !TellsDone(message))) return null;
        // "划掉大纲，再加一个周六的小组会": the other thing is not looked for, and it is said to be not done
        if (AnotherAsk.Match(message) is { Success: true, Index: > 1 } other)
            return asked && await TaskDoneAskedAsync(message[..other.Index], ct).ConfigureAwait(false) is { } first
                ? first with { Answer = first.Answer + "\n" + FrameMessages.T124(other.Groups["rest"].Value.Trim(' ', ',', '，', '。', '.', '；', ';')) } : null;

        var all = await Tasks.ListAsync(ct).ConfigureAwait(false);
        var open = all.Where(t => !t.Done && (dueOn is null || TaskDue.TryParse(t.Due, out var due, out _) && due == DateOnly.FromDateTime(dueOn.Value))).OrderBy(t => string.IsNullOrEmpty(t.Due) ? "9999" : t.Due, StringComparer.Ordinal).ToList();
        var thing = DoneThing(message);
        _doneLanguage = AnswerLanguage.Of(message) == "en" ? "en" : "zh";
        // "when is lab report 3 due?", then "mark it as done", 「做完了」: the task that was told of (12-25: which one was asked)
        if (DoneTokens(thing).Count == 0 && await FocusAsync(asked ? 3 : 1, ct, kept: asked).ConfigureAwait(false) is { Task: true, Card: null } spoken && open.FirstOrDefault(t => t.Title == spoken.Name) is { } itself) return StageDone([itself]);
        // "what's due on Monday?" told one task and an entry: "done with that one", 「这个做完了」
        if (DoneTokens(thing).Count == 0 && _duesListed is var (onlyDue, dueTurn) && _turnNo - dueTurn <= 2 && open.FirstOrDefault(t => t.Title == onlyDue) is { } theOne) return StageDone([theOne]);
        if (DoneTokens(thing).Count == 0)
            return !asked ? null : open.Count == 0 ? FrameReply(DoneMessages.NoTasks()) : open.Count == 1 ? StageDone(open) : WhichDone(DoneMessages.Which(), open);

        var named = DoneNamed(thing, open);
        // 「数据库作业和英语作文都交了」: every part names one task of its own
        var parts = Regex.Split(thing, @"和|跟|、|\s{2,}").Where(p => DoneTokens(p).Count > 0).ToList();
        if (parts.Count > 1 && !(named is [var whole] && DoneMatch(thing, whole.Title) is var (hit, of) && hit * 5 >= of * 4)
            && parts.Select(p => DoneNamed(p, open)).ToList() is var each && each.All(e => e.Count == 1) && each.Select(e => e[0].Id).Distinct().Count() == each.Count)
            return StageDone(each.Select(e => e[0]).ToList());
        if (await BothDoneAsync(message, !message.Any(SearchTerms.IsCjk), ct).ConfigureAwait(false) is { } both9) return both9;
        if (named.Count == 1) return StageDone(named);
        if (named.Count > 1) return WhichDone(DoneMessages.Several(named.Count), named);

        if (DoneNamed(thing, all.Where(t => t.Done).ToList()) is [var finished, ..]) return FrameReply(DoneMessages.Already(finished.Title));
        // the card of a new task that was never confirmed: there is nothing to tick yet
        if (Gate.Pending().Select(p => (p.Id, Card: p.Changes.FirstOrDefault(c => c.Target == BuiltinTools.TargetTasksAdd)))
                .FirstOrDefault(c => c.Card is not null && DoneMatch(thing, Field(c.Card.Payload, "title")) is var (h, o) && h * 2 > o) is { Card: not null } waiting)
            return WaitingCard(waiting.Id, waiting.Card, message);
        // "我今天早上已经把报告交了" with no such task went on and became a new task to do (12-24)
        if (!asked) return over && (TaskSaid.IsMatch(message) || HandedIn.IsMatch(message)) ? FrameReply(DoneMessages.NotFound(thing)) : null;
        // "Mark Dentist as done.": an entry of the calendar has no such mark (12-27)
        if ((await SaidThingAsync(thing, ct).ConfigureAwait(false)).Where(x => !x.Task).ToList() is [var entry]) return FrameReply(FrameMessages.T407(entry.Line));
        return open.Count == 0 ? FrameReply(DoneMessages.NotFound(thing)) : WhichDone(DoneMessages.NotFound(thing) + DoneMessages.OrOne(), open);
    }

    private ChatReply WhichDone(string says, List<TaskItem> tasks) =>
        (_allDoneAsked = _turnNo) < 0 ? FrameReply(says) : FrameReply(says, tasks.Take(DoneListMax).Select(t => new ChatAction(FrameMessages.Shown(t.Title), TaskDoneAction + "pick:" + t.Id)).DistinctBy(a => a.Label).ToList());

    /// <summary>Puts "mark as done" under To confirm for each, the same card as the task.complete tool; one that is waiting already is not put there twice.</summary>
    private ChatReply StageDone(List<TaskItem> tasks)
    {
        var waited = tasks.Count > 0 && tasks.All(t => Gate.Pending().Any(p => p.Changes is [{ Target: BuiltinTools.TargetTasksComplete } c] && c.Payload == JsonSerializer.Serialize(new { id = t.Id })));
        var cards = tasks.Select(t =>
        {
            var payload = JsonSerializer.Serialize(new { id = t.Id });
            return Gate.Pending().FirstOrDefault(p => p.Changes is [{ Target: BuiltinTools.TargetTasksComplete } c] && c.Payload == payload)
                   ?? Gate.Propose(PromptLanguage.L($"完成任务 #{t.Id}：{t.Title}", $"Complete task #{t.Id}: {t.Title}", $"Tandakan tugas #{t.Id} sebagai selesai: {t.Title}"), PromptLanguage.L("标记为完成", "Mark as done", "Tandakan sebagai selesai"),
                       BuiltinTools.TargetTasksComplete, payload);
        }).ToList();
        if (cards.FirstOrDefault(c => Gate.Get(c.Id)?.Status != ProposalStatus.Pending) is not null) return FrameReply(FrameMessages.NotStaged(tasks[0].Title));
        _doneCards = cards.Select(c => c.Id).ToList();
        _tasksSpoken = _turnNo;
        if (tasks is [var one]) _doneSpoken = (one.Title, _turnNo);
        var ids = string.Join(",", _doneCards);
        // "yeah tick it", behind the card that was just put there: it waits for the button (12-28)
        return FrameReply(waited ? cards.Count == 1 ? FrameMessages.T464() : FrameMessages.T19Many(cards.Count) : string.Join("\n", cards.Select(StagedTruth.Closing)),
        [
            new ChatAction(cards.Count == 1 ? PromptLanguage.L("确认标成完成", "Confirm it is done") : PromptLanguage.L($"全部标成完成（{cards.Count}）", $"Confirm all as done ({cards.Count})",
            $"Sahkan semuanya selesai ({cards.Count})"), TaskDoneAction + "done:" + ids),
            new ChatAction(cards.Count == 1 ? InterfaceNames.IgnoreOne : PromptLanguage.L("全部忽略", "Ignore all"), TaskDoneAction + "drop:" + ids),
        ]);
    }

    /// <summary>"不要了" right after such a card: it is dropped, not left waiting under "nothing was changed".</summary>
    private async Task<ChatReply?> DoneRefusedAsync(CancellationToken ct) =>
        _doneCards.Any(id => Gate.Get(id)?.Status == ProposalStatus.Pending)
            ? await TaskDonePressedAsync(TaskDoneAction + "drop:" + string.Join(",", _doneCards), ct).ConfigureAwait(false) : null;

    private async Task<ChatReply?> TaskDonePressedAsync(string actionId, CancellationToken ct)
    {
        if (!actionId.StartsWith(TaskDoneAction, StringComparison.Ordinal) || actionId.Split(':', 3) is not [_, var what, var rest]) return null;
        using var answerIn = PromptLanguage.AnswerIn(_doneLanguage);
        var all = await Tasks.ListAsync(ct).ConfigureAwait(false);
        if (what == "pick")
            return all.FirstOrDefault(t => t.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) == rest) is not { } picked ? FrameReply(FrameMessages.Expired())
                : picked.Done ? FrameReply(DoneMessages.Already(picked.Title)) : StageDone([picked]);

        var open9 = what == "drop" ? await PaAllAsync(ct).ConfigureAwait(false) : [];
        var lines = new List<string>();
        foreach (var id in rest.Split(',').Where(id => Gate.Get(id)?.Status == ProposalStatus.Pending))
        {
            using var doc = JsonDocument.Parse(Gate.Get(id)!.Payload);
            var task = doc.RootElement.GetProperty("id").GetInt32();
            var title = all.FirstOrDefault(t => t.Id == task)?.Title ?? $"#{task}";
            var ran = what == "drop" ? Gate.Reject(id) : Gate.Approve(id);
            // "marked" is said only once the task reads back as done (22a, S1)
            var there = what == "drop" || ran.Ok && (await Tasks.ListAsync(ct).ConfigureAwait(false)).Any(t => t.Id == task && t.Done);
            lines.Add(!ran.Ok || !there ? FrameMessages.NotWritten(title, ran.Ok ? DoneMessages.NotReadBack() : ran.Content)
                // 「啊我还没做呢」: it stays open, and that is what is said (12-28)
                : what == "drop" ? NwReader && Regex.IsMatch(_rawSaid ?? string.Empty, @"还没|没(?:做|写|交|弄|完|搞)|\bnot\b|n['’]t\b|\byet\b", RegexOptions.IgnoreCase) && open9.FirstOrDefault(a => a.Task && a.Name.Equals(title, StringComparison.OrdinalIgnoreCase)) is { } still9 ? FrameMessages.T435(still9.Name, WhenShown(still9.At)) : FrameMessages.TaskDropped(title) : DoneMessages.Marked(title));
        }

        _doneCards = [];
        return FrameReply(lines.Count == 0 ? FrameMessages.NothingWaiting() : string.Join("\n", lines));
    }

    /// <summary>
    /// 12-24 (real 1.5B): nothing was changed, the student told of something to do, and the model says it is done or there: "You have a dentist
    /// appointment on the 5th", 「好的，我帮您约周四下午两点的导师见面」, "The outline has been ticked off."; or it repeats what it was told about "the student",
    /// or answers in the other language (「请使用学生的原话。」 to an English sentence). None of it is shown.
    /// </summary>
    public static bool SaysOfItself(string piece, string message)
    {
        var p = StagedTruth.Unquoted(piece.Trim());
        if (p.Length == 0) return false;
        if (NotForStudent(piece, message)) return true;
        return !p.EndsWith('?') && !p.EndsWith('？') && !Regex.IsMatch(p, "[吗呢]$") && !OffersIt.IsMatch(p) && !Condition.IsMatch(p) && MadeUpDeed.IsMatch(p);
    }

    /// <summary>
    /// The part of it that no card makes right: 「请确认这个任务是否需要你完成。」 stood over the card of an English sentence (1.5B, 12-24).
    /// </summary>
    public static bool NotForStudent(string piece, string message)
    {
        var p = StagedTruth.Unquoted(piece.Trim());
        if (p.Length == 0) return false;
        if (StudentToldOf.IsMatch(p) && !message.Contains("学生") && !message.Contains("student", StringComparison.OrdinalIgnoreCase)) return true;
        // "Please mark this task as complete in the database once you are done": where the program keeps things is nothing the student can do
        if (InTheDatabase.IsMatch(p) && !Regex.IsMatch(message, "数据库|database", RegexOptions.IgnoreCase)) return true;
        // "The final answer is: {"title":"写终稿","level":"long",…}": the example of a prompt, or a call written out
        if (CallWritten.IsMatch(piece) && !message.Contains("json", StringComparison.OrdinalIgnoreCase)) return true;
        // 「请确认这是你想要的安排。」 with nothing there to confirm
        if (NothingToConfirm.IsMatch(p) && !p.EndsWith('?') && !p.EndsWith('？')) return true;
        return InOtherLanguage(p, message);
    }

    private static readonly Regex StudentToldOf = new(@"学生的?(?:原话|这句话|消息|意思)|学生(?:说|想|要|没有|需要|希望|提到)|\bthe\s+student(?:['’]s)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex InTheDatabase = new(@"\bin(?:to)?\s+the\s+(?:main\s+)?database\b|主?数据库[里中]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex CallWritten = new(@"\{\s*[""'“]?(?:title|due|date|start|action|tool|level)[""'”]?\s*[:：]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NothingToConfirm = new(@"请[你您]?(?:先|再)?确认(?:一下)?(?:这|以上|上面|上述|安排|信息|是否|后)|\bplease\s+confirm\s+(?:this|that|these|the\s+above|if|whether|it)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OffersIt = new(@"要不要|需不需要|需要我|要我|如需|可以帮|能帮|\b(?:would\s+you\s+like|do\s+you\s+want|shall\s+I|should\s+I|I\s+can|can\s+I|let\s+me\s+know)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MadeUpDeed = new(
        @"我(?:会|来|就|这就|马上|现在|已经?)?(?:帮|替|为|给)[你您](?:把)?[^。！!？?\n，,]{0,20}?(?:约|订|预约|预订|安排|记|加|设|划掉|勾|标|改|取消|删|挪|排)"
        + @"|已经?(?:被|成功)?(?:划掉|勾掉|勾上|打[勾钩]|标(?:记)?(?:成|为)?(?:已)?完成|约好|订好|预约|预订)"
        // 「好的，周四下午两点的导师见面约定了。」 (1.5B)
        + @"|(?:约定|约好|定好|定下|定下来|订好|排好|安排好|预约好|记好|设好)(?:了|啦)"
        + @"|[你您](?:已经?)?有一?(?:个|场|节|次)[^。！!？?\n]{0,24}?(?:预约|会议|见面|会面|考试|测验|讲座|课)"
        + @"|\b(?:has|have|is|are|was|were|it['’]s)\s+(?:(?:now|already|just|been|successfully)\s+)*(?:ticked|checked|crossed)\s+off\b"
        + @"|\b(?:has|have)\s+(?:(?:now|already|just)\s+)*been\s+(?:successfully\s+)?(?:marked|moved|swapped|switched|rescheduled|changed|updated|cancell?ed|removed|deleted|booked|scheduled|added|set|noted|completed|recorded)\b"
        + @"|\bI(?:['’]ve|\s+have|['’]ll|\s+will)\s+(?:(?:now|already|just|also)\s+)*(?:tick(?:ed)?|mark(?:ed)?|cross(?:ed)?|book(?:ed)?|swap(?:ped)?|switch(?:ed)?|move[d]?|note[d]?|record(?:ed)?|schedule[d]?|add(?:ed)?|set|put|remind)\b"
        + @"|\byou(?:\s+(?:now\s+)?have|['’]ve\s+got)\s+an?\s+[^.!?\n]{0,40}?\b(?:appointment|meeting|class|lecture|test|quiz|exam|event|session)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NamesLanguage = new(@"中文|英文|英语|汉语|华文|翻译|译成|双语|马来|\b(?:chinese|english|mandarin|malay|translat\w*|bilingual)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool InOtherLanguage(string piece, string message)
    {
        if (NamesLanguage.IsMatch(message)) return false;
        int Han(string s) => s.Count(c => c is >= '\u3400' and <= '\u9fff');
        int Words(string s) => Regex.Matches(s, "[A-Za-z]{2,}").Count;
        return Han(message) == 0 && Words(message) >= 2 && Han(piece) >= 4 && Words(piece) < 3
               || Han(message) >= 4 && Words(message) == 0 && Han(piece) == 0 && Words(piece) >= 5;
    }

    /// <summary>The student tells of something to put down, to change or to tick off: what the model says it did about it is checked.</summary>
    private bool TellsOfDeed(string message) =>
        !AsksByForm(AskedPolitely.Replace(message, string.Empty)) && !AsksUnmarked.IsMatch(AskedPolitely.Replace(message, string.Empty)) && !WorkNow.WantsText(message) && !WorkNow.BringsText(message)
        && (SaysWhen(message) || BareClock.IsMatch(message) || OnTheDay.IsMatch(message) || NamesEvent(message) || IsChangeRequest(message) || MayChange(message) || TickAsked.IsMatch(message) || DoneSaid.IsMatch(message));

    /// <summary>"will Tuesday be a nightmare for me", typed without its question mark.</summary>
    private static readonly Regex AsksUnmarked = new(@"^\s*(?:(?:so|and|but|then|hey|ok)[\s,]+)*(?:will|is|are|am|was|were|does|did|has|had|would|should|may|might|do\s+(?:i|you|we|they)|can\s+(?:i|we)|could\s+(?:i|we))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OnTheDay = new(@"\bon\s+the\s+\d{1,2}(?:st|nd|rd|th)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static class DoneMessages
    {
        public static string Which() => PromptLanguage.A("是哪一条做完了？", "Which one is done?");
        public static string Several(int n) => PromptLanguage.A($"任务里有 {n} 条对得上，是哪一条做完了？", $"{n} of your tasks fit. Which one is done?",
            $"{n} tugas anda sepadan. Yang mana satu sudah selesai?");
        public static string NotFound(string what) => PromptLanguage.A($"任务里没有找到「{what}」，什么都没有改。", $"No task matches \"{what}\", so nothing was changed.",
            $"Tiada tugas yang sepadan dengan \"{what}\", jadi tiada apa-apa diubah.");
        public static string OrOne() => PromptLanguage.A("是下面哪一条吗？", " Is it one of these?");
        public static string NoTasks() => PromptLanguage.A("任务里没有还没做完的，什么都没有改。", "You have no open tasks, so nothing was changed.");
        public static string Already(string title) => PromptLanguage.A($"「{FrameMessages.Shown(title)}」已经是完成的了。", $"\"{FrameMessages.Shown(title)}\" is already marked as done.",
            $"\"{FrameMessages.Shown(title)}\" sudah ditandakan selesai.");
        public static string Marked(string title) => PromptLanguage.A($"已标成完成：「{FrameMessages.Shown(title)}」。", $"Marked as done: \"{FrameMessages.Shown(title)}\".",
            $"Ditandakan selesai: \"{FrameMessages.Shown(title)}\".");
        public static string NotReadBack() => PromptLanguage.A("标了以后在任务里读到的还是没做完", "the task still read as open afterwards");
    }
}
