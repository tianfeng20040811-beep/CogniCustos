using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

public static partial class FrameMessages
{
    /// <summary>A change that waited is given up: the thing stays where it is.</summary>
    public static string T481(string title, string stands) => PromptLanguage.A($"好，「{Bare(title)}」不改了，还是 {stands}。", $"OK, \"{Bare(title)}\" stays as it is: {stands}.", $"Baik, \"{Bare(title)}\" kekal seperti sedia ada: {stands}.");

    /// <summary>How the day of a card came about: the words, the day they were said on, and what that makes.</summary>
    public static string T482(string words, string today, string when) => PromptLanguage.A($"你说的是「{words}」。今天是 {today}，所以是 {when}。", $"You said \"{words}\". Today is {today}, so that is {when}.", $"Anda menyebut \"{words}\". Hari ini {today}, jadi ia bermaksud {when}.");

    /// <summary>"why that day", and the change it asks about was undone since.</summary>
    public static string T485(string title, string when) => PromptLanguage.A($"那次改动已经撤销了，「{Shown(title)}」还是原来的 {when}。", $"That change was undone: \"{Shown(title)}\" is still on {when}.", $"Perubahan itu telah dibuat asal: \"{Shown(title)}\" masih pada {when}.");

    /// <summary>The plan of the course names nobody.</summary>
    public static string T483(string file, string course) => PromptLanguage.A($"《{file}》里没有写{(course.Length > 0 ? " " + course + " " : "这门课")}是谁教的。可以看课程页面或者课件的第一页，知道以后告诉我也行。",
        $"\"{file}\" does not say who teaches {(course.Length > 0 ? course : "this course")}. The page of the course, or the first page of a lecture file, usually has the name.",
        $"\"{file}\" tidak menyatakan siapa yang mengajar {(course.Length > 0 ? course : "kursus ini")}. Nama itu biasanya ada pada halaman kursus atau pada halaman pertama fail kuliah.");

    /// <summary>The same as T482, of a card made from a picture, a mail or a pasted notice.</summary>
    public static string T482Read(string words, string when) => PromptLanguage.A($"那里写的是「{words}」，也就是 {when}。", $"It says \"{words}\" there, which is {when}.", $"Di situ tertulis \"{words}\", iaitu {when}.");
}

/// <summary>
/// What may be asked right behind each step of a demonstration, in other words than those that were practised (12-29): "can you make it two weeks" behind a study plan, "what if i hand in the assignment two days late"
/// (what it costs, not how many days that is), 「第几周考」 behind 「那期末呢」 (of the final, not of the test before it), "why that day" behind a card, 「算了不加了」 behind a change.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        SbTwoWeeksEn = new(@"^\W*(?:(?:ok(?:ay)?|and|now|then|so|please|pls|actually)[,\s]+)*(?:(?:can|could|would)\s+(?:you|u|we)\s+(?:also\s+|please\s+)?)?(?:make|change|extend|stretch|do|plan|draw|turn)\s+(?:it|that|this|the\s+plan|one)\s*(?:to|for|into|cover|over)?\s*(?:the\s+next\s+)?(?:two|2|14)\s*(?:weeks?|days)(?:\s+(?:long|instead|please|pls|plan))*\W*$"
            + @"|^\W*(?:what|how)\s+about\s+(?:for\s+)?(?:the\s+next\s+)?(?:two|2)\s+weeks(?:\s+(?:instead|then))?\W*$|^\W*(?:i\s+(?:want|need|prefer)\s+)?(?:for\s+)?(?:two|2)\s+weeks\s+(?:please|instead|pls)\W*$", Loose),
        SbTwoWeeksZh = new(@"^\W*(?:能不能|可不可以|可以|能|帮我|给我|那|就|请|麻烦|把(?:它|计划|这个)|[，,\s])*(?:改成|改为|排成?|延长?到|做成?|弄成?|换成|要|出)(?:未来|接下来)?(?:两|二|2)个?(?:周|星期|礼拜)(?:的)?(?:计划)?(?:吗|吧|呢|行吗|可以吗|好吗|行不行)?\W*$"
            + @"|^\W*(?:那)?(?:两|二|2)个?(?:周|星期|礼拜)(?:的)?(?:呢|可以吗|行吗|行不行|能排吗|能不能排)\W*$", Loose),
        SbLateEn = new(@"^\W*(?:(?:and|so|but|ok(?:ay)?|hey)[,\s]+)*what\s+(?:happens\s+)?(?:if|when)\s+(?:i|we)\s+(?:hand|turn|give|send|submit|finish)(?:\s+in)?\s+(?<x>(?:(?:the|my|our|an?)\s+)?[A-Za-z][\w ]{0,40}?)(?:\s+in)?\s+(?<n>\d{1,2}|an?|one|two|three|four|five|six|seven)\s+days?\s+late\W*$", Loose),
        SbLateZh = new(@"^\W*(?:那么?|如果|要是|假如|万一|我|[，,\s])*(?<x>[^，,。？?\s]{0,14}?)(?:晚|迟|拖)(?:交)?(?:了)?(?<n>[一二两三四五六七\d]{1,2})天(?:才?交)?(?:了)?(?:的话)?[，,]?\s*(?:会怎么?样|怎么办|会怎么着|有什么后果|有影响吗|要紧吗|怎么算)\W*$", Loose),
        SbWeekEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:in\s+)?(?:which|what)\s+week(?:\s+(?:is\s+(?:it|that)(?:\s+(?:in|on))?|does\s+(?:it|that)\s+(?:happen|fall)(?:\s+in)?))?\W*$", Loose),
        // 「那第几周讲的」, "which week was it taught in": of the topic just spoken of (12-29)
        SbTaughtIn = new(@"(?:第?几周|哪一?周|哪个?星期|第?几个?星期).{0,6}(?:讲|教|学|上的|上到)|(?:讲|教|学|上).{0,6}(?:第?几周|哪一?周|哪个?星期)|\b(?:which|what)\s+week\b.*\b(?:taught|teach|cover(?:ed|s)?|learn(?:ed|t)?|about)\b", Loose),
        SbWeekZh = new(@"^\W*(?:那|是|在|它|大概|[，,\s])*(?:第?几周|哪一?周|第?几个?星期|哪个?星期)(?:要)?(?:考|交|考试|截止)?(?:的|呢|啊|呀)?\W*$", Loose),
        SbWhy = new(@"^\W*(?:(?:but|and|so|ok(?:ay)?|hey)[,\s]+)*(?:why\s+(?:is\s+(?:it|that)\s+)?(?:on\s+)?(?:(?:that|this|the)\s+(?:day|date|time)|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)|(?:mon|tues|wednes|thurs|fri|satur|sun)day|(?:the\s+day\s+after\s+)?tomorrow|today)|how\s+(?:did|do|does)\s+(?:you|u|it)\s+(?:get|work\s+out|figure\s+out|know|find|come\s+up\s+with|calculate)\s+(?:that|the|this)\s+(?:day|date|time)|where\s+(?:does|did)\s+(?:that|the|this)\s+(?:day|date|time)\s+come\s+from)\W*$"
            + @"|^\W*(?:那|但|[，,\s])*(?:为什么|为啥|怎么)是(?:[那这]一?天|[今明后]天|大后天|(?:周|星期|礼拜)[一二三四五六日天]|[那这]个?(?:日期|时间)|\d{1,2}[号日])(?:呢|啊|呀)?\W*$|^\W*(?:[这那]个?)?(?:日期|日子|时间)(?:是)?怎么(?:算|来|得)(?:出来)?的(?:呢|啊|呀)?\W*$|^\W*(?:你)?(?:是)?怎么(?:算|知道)(?:出来)?(?:是)?[这那](?:一?天|个?日期)的?(?:呢|啊|呀)?\W*$", Loose);

    /// <summary>The words as they were typed say all of it: no model reads them, and nothing else is told first.</summary>
    private int _sbSure = -1;

    /// <summary>What a sentence in Malay stands for, in English, for this turn.</summary>
    private string? _sbEnglish;

    /// <summary>The plans were looked through, and give a part no week: nothing else in them answers that.</summary>
    private int _sbWeekless = -1;

    private static readonly Regex
        SbAdds = new(@"^\W*(?:(?:请|麻烦|帮我|给我|[，,\s])*(?:加|添|记|放|排|写)|(?:(?:please|pls|can\s+you|could\s+you)\s+)*(?:add|put|schedule|book|note|set)\b)", Loose),
        SbWho = new(@"^\W*(?:(?:and|so|ok|then)\s+)*who\s+(?:teaches|is\s+teaching|lectures|runs|takes)\s+(?:us\s+)?(?:it|(?:this|that|the|my|our)(?:\s+(?:course|class|module|subject))?|[a-z]{2,4}\s?\d{3,4}(?:\s+(?:course|class))?)\W*$"
            + @"|^\W*(?:(?:and|so|ok|then)\s+)*who(?:['’]s|\s+is)\s+(?:the|our|my)\s+(?:lecturer|teacher|instructor|prof(?:essor)?)(?:\s+(?:of|for|in)\s+(?:it|(?:this|that|the|my|our)(?:\s+(?:course|class|module|subject))?|[a-z]{2,4}\s?\d{3,4}(?:\s+(?:course|class))?))?\W*$"
            + @"|^\W*(?:那么?|请问)?(?:(?:[这那]门?课?|[a-z]{2,4}\s?\d{3,4})(?:这门课)?(?:是|的)?)?\s*(?:谁|哪(?:位|个)老师)(?:来|在)?(?:教|上|讲|带)(?:课|的|我们)*(?:啊|呀|呢)?\W*$|^\W*(?:(?:[这那]门?课?|[a-z]{2,4}\s?\d{3,4})(?:这门课)?的?)?(?:任课|授课|主讲)?(?:老师|讲师|教授)(?:是谁|是哪位|叫什么(?:名字)?)(?:啊|呀|呢)?\W*$", Loose),
        SbSumsUp = new(@"^\W*(?:请|麻烦|帮我|帮忙|给我|你|能不能|可以|可不可以)*(?:总结|概括|归纳|小结|梳理|讲解|讲讲|介绍)(?:一下|下)?[^，,。？?！!\n]{2,30}?(?:的?(?:重点|要点|内容))?[吗嘛吧呗]?\W*$|^\W*(?:(?:please|can\s+you|could\s+you)\s+)*(?:summari[sz]e|sum\s+up|explain|give\s+me\s+(?:a\s+)?(?:short\s+)?(?:summary|overview)\s+of)\s+[^?.!\n]{3,60}\W*$", Loose),
        SbAppPart = new(@"界面|功能|按钮|日历|日程|任务|计划|邮件|邮箱|通知|提醒|待确认|聊天|对话|历史|快捷键|语言|模型|隐私|今天|明天|本周|这周|下周|这个月|资料精读|\b(?:calendar|tasks?|plan|mails?|e-?mails?|notices?|reminders?|chats?|conversations?|history|shortcuts?|language|models?|privacy|today|tomorrow|week|day|features?)\b", Loose),
        SbListLine = new(@"(?:^|\n)\s*(?:[-*•]|\d{1,2}[.)、])\s", RegexOptions.CultureInvariant),
        SbTeacher = new(@"\b(?:lecturers?|instructors?|coordinators?|taught\s+by|professor|prof\.|dr\.)|\bdr\s+[A-Z]|讲师|老师|教授|\bpensyarah\b", Loose),
        SbPlanLeans = new(@"它|这个(?!周|星期|礼拜|月)|那个|这些|那些|刚才|上面|\b(?:it|that|them|those|these|this(?!\s+(?:week|weekend|month|semester|term|afternoon|evening|morning))|one|for\s+(?!(?:(?:the|this|next|my|all|a|coming|following|whole|entire|rest\s+of|of)\s+)*(?:(?:one|two|three|four|\d+|few)\s+)?(?:weeks?|weekends?|days?|months?|semester|term|fortnight|today|tomorrow|me)\b))\b|[,，;；]", Loose),
        SbTheFinal = new(@"^(?:the\s+|my\s+)?(?:finals?|final\s+(?:exam|examination|test|paper)|期末|期末考|期末考试|期终考试?)$", Loose),
        // "a study plan for the next two weeks" is for no task of that name
        SbSpan = new(@"^(?:(?:the|next|coming|following|whole|entire|this|rest\s+of\s+(?:the|this)|接下来的?|未来的?|后面的?|今后的?|往后的?|整个|这|下|本)\s*)*(?:(?:\d{1,2}|one|two|three|four|five|six|seven|ten|fourteen|a\s+few|few|couple\s+of|a\s+couple\s+of|several|一|二|两|三|四|几)\s*个?\s*)?(?:weeks?|days?|months?|weekends?|semester|term|周末|周|星期|礼拜|天|日|月|学期)(?:的)?$", Loose);

    private static readonly Regex SbGeneral = new(@"^(?:appts?|appointments?|sessions?|class(?:es)?|lessons?|things?|practice|training|with|at|in|on|the|my|our|for|and|to|of|is|it|then)$", Loose);

    /// <summary>"group photo" of "Group meeting": one word is shared, and another one says that it is something else. "haircut appt" of "Haircut at Salon X" is the same thing (12-29).</summary>
    private static bool SbAnother(string own, string there)
    {
        var words = Regex.Matches(own, @"[A-Za-z][A-Za-z0-9]+").Select(m => m.Value).Where(w => !SbGeneral.IsMatch(w)).ToList();
        var known = words.Where(w => Regex.IsMatch(there, $@"\b{Regex.Escape(w)}", Loose)).ToList();
        return known.Count > 0 && known.Count < words.Count;
    }

    /// <summary>「明天下午三点小组会」 with "ABC123 group discussion" on another day: a day, an hour and a name are something new, unless the thing that is there is called by its own words or is that very thing in the other language.</summary>
    private static bool SbNewBeside(string own, IReadOnlyList<string> named, DateTime day, IReadOnlyList<MeaningLine> lines)
    {
        if (named is not [var there] || lines.Any(l => l.Name.Equals(there, StringComparison.OrdinalIgnoreCase) && l.Day?.Date == day)) return false;
        if (there.Contains(own, StringComparison.OrdinalIgnoreCase) || own.Contains(there, StringComparison.OrdinalIgnoreCase) || OtherTongue.Alike(own, there)) return false;
        var words = Regex.Matches(own, @"[A-Za-z0-9]{2,}").Select(m => m.Value).ToList();
        return own.Any(SearchTerms.IsCjk) || words.Count > 0 && !words.All(w => Regex.IsMatch(there, $@"\b{Regex.Escape(w)}", Loose));
    }

    /// <summary>「算了不加了」, "never mind", with no question open: a change that waits is given up, one that is written already says how to take it back.</summary>
    private ChatReply? SbLetsBe()
    {
        if (_cardShown is not var (id, title, was, _, _, _, turn) || _turnNo - turn > 5 || _lastMade is var (_, made) && made > turn || Gate.Get(id) is not { Status: ProposalStatus.Pending }) return null;
        var gone = Gate.Reject(id);
        return FrameReply(gone.Ok ? FrameMessages.T481(title, was) : FrameMessages.NotWritten(title, gone.Content));
    }

    /// <summary>What it costs to hand something in late, when a course plan here says so: in the words the plan's own rules read. Null for anything else.</summary>
    private string? SbLate(string typed)
    {
        if (typed.Length > 110 || KnowledgeStore is not { } kb) return null;
        var english = !typed.Any(SearchTerms.IsCjk);
        if ((english ? SbLateEn : SbLateZh).Match(typed) is not { Success: true } late) return null;
        var plans = Plans(Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList(), kb);
        if (PlanTable.LateRules(plans.SelectMany(p => p.Pages).ToList()).Count == 0) return null;
        var thing = late.Groups["x"].Value.Trim();
        var days = late.Groups["n"].Value;
        return english ? $"How much is taken off if {(Regex.IsMatch(thing, "^(?:it|this|that)$", Loose) ? "the assignment" : thing)} is {(Regex.IsMatch(days, "^an?$", Loose) ? "one" : days)} days late?" : $"{(thing.Length is 0 or 1 ? "作业" : thing)}晚交{days}天扣多少";
    }

    /// <summary>A sentence that leans on the step before it, in words that say all of it.</summary>
    private string SbPlain(string typed)
    {
        (_sbSure, _sbEnglish) = (-1, null);
        if (typed.Length > 110 || typed.Contains('\n')) return typed;
        // "batalkan" right behind a change that was made at once: that change goes back (the 2B asked what to cancel, 12-29)
        if (_lastAtOnce?.Turn == _turnNo && SbCancelMs.IsMatch(typed)) (_sbSure, _sbEnglish) = (_sentenceFrom, "undo");
        if (_sbEnglish is not null) return typed;
        // a sentence in Malay that the program knows: it is read in English from here on, and stays Malay for the answer
        if (LocalMalay.KnownForm(typed) is { } known)
        {
            _sbEnglish = SbPlainly(known);
            _sbSure = _sentenceFrom;
            return typed;
        }

        if (AnswerLanguage.IsMalaySaid(typed) && LocalMalay.PlanQuestion(typed) is not null || _planTalk is { Asked.Thing.Length: > 1 } its && its.Turn == _turnNo && LocalMalay.PlanMore(typed) is not null)
        {
            _sbSure = _sentenceFrom;
            return typed;
        }

        return SbPlainly(SbDaysSaid(typed));
    }

    private static readonly Regex SbDayAfterTomorrow = new(@"\b(?:the\s+)?day\s+after\s+(?:tomorrow|tomorow|tommorow|tommorrow|tmrw?|tmw|tomoz)\b(?!['’]s)", Loose);
    private static readonly Regex SbFromADay = new(@"(?<!\b(?:once|twice|times?|hours?|hrs?|minutes?|mins?|days?|sessions?|pages?|chapters?|more|less)\s+)\b(?<n>an?|one|two|three|four|five|six|seven|eight|nine|ten|\d{1,2})\s+(?<u>day|week|month)s?\s+from\s+(?:now(?!\s+on\b)|today|(?<next>tomorrow|tmrw?|tmw)|(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day))\b(?!['’]s)", Loose);
    private static readonly Regex SbNextWeekOn = new(@"\b(?:on\s+)?next\s+week,?\s+(?:on\s+)?(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b(?!['’]s)", Loose);
    private static readonly Regex SbToBeWritten = new(@"\b(?:write|translate|translation|message|text|tell|say|says|said|reply|mail|e-?mail|draft|rephrase|polish|paragraph|sentence|mean|means|meaning)\b|[""“”]", Loose);
    private static readonly Regex SbLeadsToDay = new(@"(?:^|\b(?:on|by|to|until|till|for|from|before|after|since|about|around|is|are|was|next|this|and|or)|['’]s|[,;:(])\s*$", Loose);

    /// <summary>What was typed for the day that stands in its place since: for the answer to "why that day".</summary>
    private (string Shown, string Said, DateTime Day, string Typed, string Plain, int From)? _sbDayTyped;

    /// <summary>
    /// Days that are said by counting, written as the date they come to: "the day after tomorrow", "two weeks from today", "next week on Tuesday".
    /// The words "tomorrow", "today" and "the day after" in them led both models and several rules astray (12-29: on a Monday "the day after tomorrow" became Friday with the 4B and tomorrow with the 2B,
    /// "two weeks from today" was put on today, "a week from Tuesday" on the Tuesday itself with the 4B). A date and no weekday: "Wednesday" is taken in the week of the entry that moves. A text for somebody else keeps the student's words.
    /// </summary>
    private string SbDaysSaid(string typed)
    {
        if (SbToBeWritten.IsMatch(typed) || SbWhy.IsMatch(typed)) return typed;
        var today = FrameClock().Date;
        var plain = typed;
        void Put(Match its, string shown, DateTime day)
        {
            var front = plain[..its.Index];
            var instead = front + (SbLeadsToDay.IsMatch(front) ? string.Empty : "on ") + shown + plain[(its.Index + its.Length)..];
            _sbDayTyped = (shown, its.Value, day, typed, instead, _sentenceFrom);
            plain = instead;
        }

        if (SbDayAfterTomorrow.Matches(plain) is [var two]) Put(two, today.AddDays(2).ToString("d MMMM", CultureInfo.InvariantCulture), today.AddDays(2));
        if (SbFromADay.Matches(plain) is [var far] && (far.Groups["n"].Value.ToLowerInvariant() is "a" or "an" ? 1 : RelativeDates.Count(far.Groups["n"].Value)) is > 0 and <= 60 and var n)
        {
            var from = far.Groups["next"].Success ? today.AddDays(1) : far.Groups["d"].Success ? RelativeDates.Coming(far.Groups["d"].Value, today) : today;
            var day = char.ToLowerInvariant(far.Groups["u"].Value[0]) switch { 'd' => from.AddDays(n), 'm' => from.AddMonths(n), _ => from.AddDays(7 * n) };
            Put(far, day.ToString((day - today).TotalDays > 300 ? "d MMMM yyyy" : "d MMMM", CultureInfo.InvariantCulture), day);
        }

        if (SbNextWeekOn.Matches(plain) is [var week] && Enumerable.Range(0, 7).Select(i => today.AddDays(7 - ((int)today.DayOfWeek + 6) % 7 + i)).First(d => d.DayOfWeek.ToString().Equals(week.Groups["d"].Value, StringComparison.OrdinalIgnoreCase)) is var ofNextWeek)
            Put(week, ofNextWeek.ToString("d MMMM", CultureInfo.InvariantCulture), ofNextWeek);
        if (plain != typed) NoteMeant("the day it comes to: " + plain);
        return plain;
    }

    private string SbPlainly(string typed)
    {
        var english = !typed.Any(SearchTerms.IsCjk);
        var plain = typed;
        // 「第几周考」, 「考哪几章」, "how much is it worth", right behind a part of the plan: more of that part, and the program reads these forms itself
        if (_planTalk is { Asked.Thing.Length: > 1 } talk && talk.Turn == _turnNo && typed.Length <= (english ? 48 : 16) && ((english ? SbWeekEn : SbWeekZh).IsMatch(typed) || PlanTable.KindIn(typed) is null && CodeIn(typed).Length == 0 && PlanTable.Next(typed, talk.Asked) is not null && !SbTaughtIn.IsMatch(typed))
            || SbWhyDay(typed) is not null || MoAbout(typed, _turnNo) is not null)
        {
            _sbSure = _sentenceFrom;
            // "which week is it in": the plan's own rule reads it without the last word
            if (english && _planTalk is { Asked: { } asked9 } && SbWeekEn.IsMatch(typed) && PlanTable.Next(typed, asked9) is null) plain = "which week is it";
        }
        // 「帮我排一下这周的学习计划」 behind 「哪个最急」: the plan of the week, and not that of the one task just told
        else if (typed.Length <= (english ? 60 : 24) && StudyPlanner.Classify(typed) is { Kind: PlanAskKind.Draft, Scope: null or { Count: 0 } } && !SbPlanLeans.IsMatch(typed)) _sbSure = _sentenceFrom;
        if (_turnNo - _planMadeAt <= 2 && PendingStudyPlan() is not null && (english ? SbTwoWeeksEn : SbTwoWeeksZh).IsMatch(typed)) (plain, _sbSure) = (english ? "plan my study for the next two weeks" : "帮我排接下来两周的学习计划", _sentenceFrom);
        else if (SbLate(typed) is { } late) (plain, _sbSure) = (late, _sentenceFrom);
        if (plain != typed) NoteMeant("behind the step before it, it stands for: " + plain);
        return plain;
    }

    /// <summary>"who teaches this course", and its plan names nobody: said so, before a model makes somebody up (12-29: "the Systems Analysis and Design course team"). A lecturer that is named is told by the plan's own words, as before.</summary>
    private async Task<ChatReply?> SbTeacherAsync(string message, CancellationToken ct)
    {
        if (message.Length > 90 || !SbWho.IsMatch(message) || KnowledgeStore is not { } kb) return null;
        var plans = await Task.Run(() => Plans(PaDocuments(kb), kb), ct).ConfigureAwait(false);
        var code = CodeOf(message);
        var its = code.Length > 0 ? plans.Where(p => CodeOf(p.Document.Name) == code).ToList() : _planTalk is { } talk && _turnNo - talk.Turn <= 4 ? plans.Where(p => talk.Documents.Contains(p.Document.Id)).ToList() : [.. plans];
        if (its is not [var one] || PlanFact.Said(PlanClause.Want.Teacher, one.Pages) is not null || one.Pages.Any(p => SbTeacher.IsMatch(p.Text ?? p.Snippet))) return null;
        return ChatReply.Of(FrameMessages.T483(one.Document.Name, CodeOf(one.Document.Name))) with { ByProgram = true, Sources = SourcesOf([one.Pages[0]]), Retrieval = PlanTrace(1) };
    }

    /// <summary>"next Tuesday 8 pm", and the card has been moved to nine since: only the day is quoted (12-29).</summary>
    private static string SbStill(string words, string start) =>
        start.Length > 0 && IntentFrame.AllTimes(words) is [{ AmPmUnclear: false } its] && its.Start != start && words.IndexOf(its.Text, StringComparison.Ordinal) is > 1 and var cut
            ? Regex.Replace(words[..cut], @"[\s,，]*(?:\b(?:at|from|jam|pukul)\s*)?$", string.Empty, Loose) : words;

    /// <summary>Of the words a card was made from, those the student has typed: an hour that a later change put there ("4pm to 6pm" for 「jadikan dua jam」) is the program's form of it and no quotation (12-29).</summary>
    private string SbSaid(string words)
    {
        static string Flat(string text) => Regex.Replace(Regex.Replace(text, @"\b(?:at|on|from|jam|pukul|pada)\b", " ", Loose), @"[\s,，。.]+", string.Empty);
        var typed = Flat(string.Join("\n", _talkSoFar.Select(t => t.Said).Append(_rawSaid ?? string.Empty).Append(_sbDayTyped?.Typed ?? string.Empty)));
        var cuts = words.Any(SearchTerms.IsCjk) ? Enumerable.Range(2, Math.Max(0, words.Length - 1)).ToList() : [.. Enumerable.Range(1, words.Length).Where(i => i == words.Length || words[i] == ' ')];
        var kept = cuts.Where(i => i <= words.Length).Select(i => words[..i]).LastOrDefault(w => typed.Contains(Flat(w), StringComparison.OrdinalIgnoreCase));
        return kept is { Length: > 1 } ? kept.Trim() : words;
    }

    /// <summary>"in 3 days", 「三天后」, "3 hari lagi": a day said by how far off it is.</summary>
    private static readonly Regex SbInDays = new(@"\bin\s+(?<n>an?|one|two|three|four|five|six|seven|eight|nine|ten|\d{1,2})\s+(?<u>day|week)s?\b(?:['’]?\s+time\b)?|(?<n>[一二两三四五六七八九十]|\d{1,2})\s*个?(?<u>天|周|星期|礼拜)(?:之后|以后|后)|\b(?<n>\d{1,2})\s+(?<u>hari|minggu)\s+lagi\b", Loose);

    /// <summary>
    /// The words for a day as the student typed them, for the card that quotes them. Several ways to say a day are written as their date before the sentence is read, so a card quoted
    /// "3 January" for "the day after tomorrow" and "2 January" for "by tomorrow" (01-01). Words that were typed stay; so do words when nothing that was typed means this day.
    /// </summary>
    private string SbAsTyped(string? words, DateTime? day)
    {
        if (words is not { Length: > 0 } || day is not { } on || _rawSaid is not { Length: > 0 and <= 400 } now) return words ?? string.Empty;
        var today = FrameClock().Date;
        // the day was counted in this very sentence, or in the one before it, and the reading says the rest of it in words of its own ("Add call with Mum on 3 January at 6:30 pm.")
        if (_sbDayTyped is { } its9 && its9.Day.Date == on.Date && !its9.Typed.Contains(words, StringComparison.OrdinalIgnoreCase)
            && (its9.From == _sentenceFrom || its9.From == _sentenceBefore && !(_meant?.Typed ?? now).Contains(words, StringComparison.OrdinalIgnoreCase))) return its9.Said;
        foreach (var typed in _talkSoFar.Where(t => _turnNo - t.Turn is > 0 and <= 2).Select(t => t.Said).Append(now).Reverse())
        {
            // SbDaysSaid wrote the date into this very sentence, or into the one it is a part of
            if (_sbDayTyped is { } counted && counted.Day.Date == on.Date && counted.Shown.Equals(words, StringComparison.OrdinalIgnoreCase)
                && typed.Trim() is var its && (its == counted.Plain.Trim() || its.Length >= words.Length + 10 && counted.Plain.Contains(its, StringComparison.Ordinal))) return counted.Said;
            if (typed.Contains(words, StringComparison.OrdinalIgnoreCase)) return words;
            var said = RelativeDates.FindAll(typed, today).Where(d => d.Date.Date == on.Date).Select(d => d.Text.Trim())
                .Concat(SbInDays.Matches(typed).Where(m => today.AddDays(SbCount(m.Groups["n"].Value) * (char.ToLowerInvariant(m.Groups["u"].Value[0]) is 'd' or '天' or 'h' ? 1 : 7)) == on.Date).Select(m => m.Value.Trim()))
                .Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (said.Count > 0) return said.Count == 1 ? said[0] : words;
        }

        return words;
    }

    private static int SbCount(string n) => "一二三四五六七八九十".IndexOf(n, StringComparison.Ordinal) is >= 0 and var at && n.Length == 1 ? at + 1 : n == "两" ? 2 : n.Equals("an", StringComparison.OrdinalIgnoreCase) ? 1 : RelativeDates.Count(n);

    private static readonly Regex SbCancelMs = new(@"^\W*(?:tolong\s+)?batal(?:kan)?(?:\s+(?:saja|sahaja|je|lah|itu|tu|perubahan|tadi))*\W*$", Loose);

    /// <summary>The change that was undone last, and when.</summary>
    private (string Id, int Turn)? _sbUndone;

    /// <summary>"why that day" right behind a change, written or still waiting: the sentence it was said with, and what that comes to from today (12-29: the 4B made up a reason, "because it fits your other commitments").</summary>
    private ChatReply? SbWhyMoved(string message)
    {
        if (message.Length > 70 || !SbWhy.IsMatch(message)) return null;
        if (_sbUndone is var (undone, at) && _turnNo - at <= 3 && (_lastChange?.Turn ?? -1) < at && !(_lastMade is var (_, put) && put > at) && Gate.Get(undone) is { UndoneAt: not null, Changes: [{ Target: PlannerTools.TargetScheduleUpdate } back] })
        {
            using var read = JsonDocument.Parse(back.Payload);
            return read.RootElement.TryGetProperty("was", out var was) && WhenOf(was.GetRawText()) is { Length: > 1 } before ? FrameReply(FrameMessages.T485(Field(back.Payload, "title"), before)) : null;
        }

        if (_lastChange is not { Card: { } card } its || _turnNo - its.Turn > 4 || _lastMade is var (_, made) && made > its.Turn) return null;
        if (Gate.Get(card) is not { UndoneAt: null, Changes: [{ Target: PlannerTools.TargetScheduleUpdate } change] }) return null;
        var said = _talkSoFar.FirstOrDefault(t => t.Turn >= its.Turn).Said?.Trim().TrimEnd('.', '。', '!', '！');
        if (_sbDayTyped is { } counted && counted.Plain.Trim().TrimEnd('.', '!') == said) said = counted.Typed.Trim().TrimEnd('.', '!');
        return said is { Length: > 1 and <= 90 } && !said.Contains('\n') ? FrameReply(FrameMessages.T482(said, FrameMessages.Day(FrameClock().Date), WhenOf(change.Payload))) : null;
    }

    /// <summary>"why that day", 「日期是怎么算出来的」, right behind a card: the words it was made from, and what they come to from today.</summary>
    private ChatReply? SbWhyDay(string message)
    {
        if (SbWhyMoved(message) is { } moved) return moved;
        if (message.Length > 70 || !SbWhy.IsMatch(message) || _lastMade is not var (items, turn) || _turnNo - turn > 4 || items.Count == 0) return null;
        if (Gate.Get(items[^1].ProposalId) is not { Changes: [{ Target: PlannerTools.TargetScheduleAdd } change] }) return null;
        try
        {
            using var read = JsonDocument.Parse(change.Payload);
            if (!read.RootElement.TryGetProperty("from", out var from) || from.ValueKind != JsonValueKind.Object || !from.TryGetProperty("words", out var said) || said.GetString() is not { Length: > 1 } words) return null;
            var kind = from.TryGetProperty("kind", out var k) ? k.GetString() : null;
            var when = WhenOf(change.Payload);
            // the day stands there as the date it comes to: what was typed for it is quoted
            var quoted = _sbDayTyped is var (shown, itsWords, day, _, _, _) && (Field(change.Payload, "date") ?? string.Empty).StartsWith(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal) && words.IndexOf(shown, StringComparison.OrdinalIgnoreCase) is >= 0 and var at
                ? words.Remove(at, shown.Length).Insert(at, itsWords) : words;
            quoted = SbStill(SbSaid(quoted), Field(change.Payload, "start"));
            return kind == "typed" ? FrameReply(FrameMessages.T482(quoted, FrameMessages.Day(FrameClock().Date), when)) : FrameReply(FrameMessages.T482Read(words, when));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
