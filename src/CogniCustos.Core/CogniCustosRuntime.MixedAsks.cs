using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, plain requests that students type and that had no answer or a wrong one: "find me a free slot for 2 hours next week", "block out Monday afternoon" (an entry called "block out"), "set an alarm for
/// 7am" (called "set an alarm"), "swap the dentist and the group meeting", 「取消小组会的提醒」 (told how the meeting itself is deleted), 「小组会的备注写带电脑」, "how many exams do I have" (told the next seven days).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string MaLeadEn = @"^\s*(?:(?:and|so|ok(?:ay)?|then|also|but|btw|hey|please|pls|can\s+(?:you|we|i)|could\s+(?:you|we|i)|will\s+you|help\s+me(?:\s+to)?|i\s+(?:want|need|would\s+like)\s+to|let['’]?s)[,\s]+)*",
        MaLeadZh = @"^(?:那么?|还有|然后|所以|请问|请|麻烦你?|帮我|给我|替我|能不能|可不可以|可以|能|我想|我要|你|再|[，,\s])*",
        MaPartEn = @"(?:\s+(?:morning|afternoon|evening|night))?",
        MaDayEn = @"(?:(?:on|for|in|during|sometime)\s+)?(?:(?:the\s+)?(?:this|next|coming)\s+(?:week(?:end)?|(?:mon|tues|wednes|thurs|fri|satur|sun)day" + MaPartEn + @")|(?:the\s+)?weekend|today|tonight|tomorrow" + MaPartEn + @"|(?:mon|tues|wednes|thurs|fri|satur|sun)day" + MaPartEn + @"|\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*)",
        MaLongEn = @"(?:(?:\d{1,2}|an?|one|two|three|four|half\s+an)\s*-?\s*(?:hours?|hrs?|minutes?|mins?))",
        MaDayZh = @"(?:(?:这|本|下下?)?个?(?:周|星期|礼拜)(?:[一二三四五六日天]|末)?|今[天晚]|明[天晚]|大?后天|这几天|接下来几天|\d{1,2}\s*月\s*\d{1,2}\s*[日号])(?:早上|上午|中午|下午|傍晚|晚上)?";

    private static readonly Regex
        MaSlotEn = new(MaLeadEn + @"(?:find|get|give|show|suggest|pick|look\s+for|choose)\s+(?:me\s+|us\s+)?(?:a|an|some|any|another|the\s+best)\s+(?:(?:free|open|empty|good|suitable|common|" + MaLongEn + @")\s+)*(?:slots?|times?|gaps?|windows?|periods?|days?)\b(?<rest>[^?!.\n]{0,60})[?!.\s]*$", Loose),
        MaWhenCanEn = new(MaLeadEn + @"when\s+(?:can|could|should)\s+(?:i|we)\s+(?:best\s+)?(?:meet|study|revise|go|play|have|hang\s+out|exercise|work|practi[cs]e|catch\s+up|get\s+together|fit|squeeze|do)\b(?<rest>[^?!.\n]{0,60})\s*[?.!]*\s*$", Loose),
        MaNotMineEn = new(@"\b(?:results?|grades?|marks?|answers?|solutions?|lecturer|professor|prof|teacher|tutor|doctor|library|office|shop|exams?|tests?|resit)\b", Loose),
        MaSlotZh = new(MaLeadZh + @"(?<a>[^，,。？?！!\n]{0,14}?)(?:找|挑|选|抽)(?:一?[个段块]|出|一下|下)?(?<b>[^，,。？?！!\n]{0,14}?)的?(?:空闲|空档|空当|空余|有空|空(?![间调气白了出]))的?(?:时间|时段|日子)?(?<c>[^，,。？?！!\n]{0,12}?)[吧吗。？?！!\s]*$", RegexOptions.CultureInvariant),
        MaWhenCanZh = new(MaLeadZh + @"(?:我们?|咱们?)?(?<d>" + MaDayZh + @")(?:我们?|咱们?)?(?:什么时候|哪天|几点|什么时间)(?:能|可以|方便|适合|有时间|抽得出时间)(?<rest>[^，,。？?！!\n]{0,16}?)[呢啊呀吗]?[？?。\s]*$", RegexOptions.CultureInvariant),
        MaNotMineZh = new("成绩|分数|老师|教授|导师|答案|图书馆|考试|交|出来|开门|医生|食堂|查|领|取", RegexOptions.CultureInvariant),
        MaLongIn = new(@"\b(?:for\s+)?(?<l>" + MaLongEn + @")", Loose), MaDayInEn = new(@"\b" + MaDayEn + @"\b", Loose), MaDayInZh = new(MaDayZh, RegexOptions.CultureInvariant),
        MaBlockEn = new(MaLeadEn + @"(?:(?:block|reserve|book|set\s+aside)(?:\s+(?:out|off|up))?\s+(?:(?<l>" + MaLongEn + @")\s+)?(?<d>" + MaDayEn + @")(?:\s+for\s+(?<l2>" + MaLongEn + @"))?(?:\s+(?:for|to)\s+(?<x>[^,.?!\n]{3,40}?))?|(?:keep|leave)\s+(?<d>" + MaDayEn + @")\s+(?<free>free|empty|open|clear))(?:\s+for\s+me)?\s*[.!]*\s*$", Loose),
        MaKeepZh = new(MaLeadZh + @"(?:把|将)?(?<d>" + MaDayZh + @")(?:的?时间)?(?:都|也|请|先|什么|啥)*(?:别|不要|不用|不)(?:给我|再|帮我)*(?:安排|排|放|加|塞)(?:任何|别的|其他)?(?:事情?|东西|日程|活动|会)?(?:了|吧)*(?:[，,\s]+(?:我|因为|那天)[^，,。？?]{2,14})?[。！!\s]*$"
            + "|" + MaLeadZh + @"(?:把|将)?(?<d>" + MaDayZh + @")(?:的?时间)?(?:都|也|先)*(?:帮我|给我)?(?:空(?:着|出来|下来)|留(?:着|出来|空)|留给自己)(?:吧|了)*[。！!\s]*$", RegexOptions.CultureInvariant),
        MaBareDay = new(@"^(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|^\d", Loose), MaTeen = new(@"\bat\s+\d|\d\s*[ap]\.?m\b", Loose),
        MaAlarmEn = new(MaLeadEn + @"(?:set|put|create|make|add)\s+(?:(?:me|up)\s+)?(?:an?\s+|the\s+)?alarm(?:\s+clock)?\s+(?<w>(?:for|at|to|on|tomorrow|today|tonight)\b[^?!.\n]{2,40}?)[.!\s]*$", Loose),
        MaWakeEn = new(MaLeadEn + @"wake\s+me(?:\s+up)?\s+(?<w>(?:at|by|on|tomorrow|before|around)\b[^?!.\n]{1,40}?)[.!?\s]*$", Loose),
        MaAlarmZh = new(MaLeadZh + @"(?<a>[^，,。？?！!\n]{0,14}?)(?:定|设|订|开|上|调|加)(?:一?个|好|上)?(?<b>[^，,。？?！!\n]{0,14}?)的?闹钟(?:吧|了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        MaHourFirstEn = new(@"^\s*(?<d>tonight|this\s+(?:morning|afternoon|evening)|(?:(?:on\s+)?(?:tomorrow|(?:next\s+|this\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day)\s+(?:morning|afternoon|evening|night)))[,\s]+(?<h>at\s+\d{1,2}(?:[:.][0-5]\d)?)\s+(?!(?:[ap]\.?m|to|till|until|or|and|o['’]?clock|people|pages?|hours?|minutes?)\b|-|–)(?<x>[a-z][^,.?!\n]{2,50}?)[.!\s]*$", Loose),
        MaAboutEn = new(MaLeadEn + @"remind\s+me\s+(?:about|of)\s+(?:the|my|our)\s+(?<x>[^,.?!\n]{2,40}?)\s+(?<w>(?:" + MaDayEn + @")(?:\s+at\s+[^,.?!\n]{1,12})?|at\s+[^,.?!\n]{1,12}(?:\s+" + MaDayEn + @")?)[.!?\s]*$", Loose),
        MaSwapEn = new(MaLeadEn + @"(?:swap|switch|exchange|trade)\s+(?:(?:the\s+)?(?:times?|days?|slots?)\s+(?:of|for)\s+)?(?:the\s+|my\s+)?(?<a>[^,.?!\n]{2,40}?)\s+(?:and|with|for)\s+(?:the\s+|my\s+)?(?<b>[^,.?!\n]{2,40}?)(?:\s+(?:around|over|round))?[.!?\s]*$", Loose),
        MaSwapZh = new(MaLeadZh + @"(?:把|将)?(?<a>[^，,。？?！!\n]{2,16}?)(?:和|跟|与)(?<b>[^，,。？?！!\n]{2,16}?)的?(?:时间|日期|顺序)?(?:换一?下|对调|互换|调换|交换|换过来|对换|调一?下)(?:一?下)?(?:时间|日期|顺序)?[吧吗。？?！!\s]*$", RegexOptions.CultureInvariant),
        MaNoRemindEn = new(MaLeadEn + @"(?:(?:cancel|remove|delete|turn\s+off|switch\s+off|stop|disable|mute|drop)\s+(?:the\s+|my\s+|all\s+)?(?:reminders?|notifications?|alerts?)\s+(?:for|of|about|on)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{2,40}?)|(?:don['’]?t|do\s+not|no\s+need\s+to|stop)\s+remind(?:ing)?\s+me\s+(?:about|of)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{2,40}?))[.!?\s]*$", Loose),
        MaNoRemindZh = new(MaLeadZh + @"(?:(?:取消|关掉|关闭|删掉|去掉|不要|停掉)(?<x>[^，,。？?！!\n]{2,16}?)的?(?:提醒|通知)|(?:把|将)?(?<x>[^，,。？?！!\n]{2,16}?)的?(?:提醒|通知)(?:取消|关掉|关了|关闭|删掉|去掉|停掉|不要了)|(?:不用|别|不要|不需要)(?:再)?提醒我(?:去)?(?<x>[^，,。？?！!\n]{2,16}?)|(?<x>[^，,。？?！!\n]{2,16}?)(?:就)?(?:不用|别|不要|不需要)(?:再)?提醒我?)(?:了|吧)*[。！!\s]*$", RegexOptions.CultureInvariant),
        MaNoteWrites = new(@"备注(?:里|上|栏)?写上?\s*[：:，,]\s*", RegexOptions.CultureInvariant),
        MaNoteEn = new(MaLeadEn + @"(?:(?:add|put|write|attach|leave|make)\s+(?:a\s+)?(?:notes?|remarks?|comments?|description)\s+(?:to|on|for|in|under)\s+(?:the\s+|my\s+)?(?<x>[^,.:?!\n]{2,40}?)\s*(?:[:,]|\s+(?:that\s+says|saying|to|that)\s)\s*(?<n>[^\n]{2,60}?)|(?:note|remark)\s+(?:on|for)\s+(?:the\s+|my\s+)?(?<x>[^,.:?!\n]{2,40}?)\s*:\s*(?<n>[^\n]{2,60}?))[.!\s]*$", Loose),
        MaNoteZh = new(MaLeadZh + @"(?:(?:给|在|把)?(?<x>[^，,。：:？?！!\n]{2,16}?)的?(?:里面?|上)?(?:加|写|记|添)?(?:个|一?条|上|一下)?(?:备注|注释|说明)(?:里|上|栏)?(?:写上?|改成|加上?|填|记|是|为)?\s*[：:，,]?\s*(?<n>[^，,。？?！!\n]{2,30}?))(?:吧|了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        MaAddEn = new(MaLeadEn + @"(?:add|put|schedule|enter|include)\s+(?:(?:an?|the|my|our|some|another|new)\s+)*(?<x>[^,.:;?!\n]{2,40}?)\s+(?:to|in|on|into|onto)\s+(?:my|the|our)\s+(?:calendar|schedule|diary|agenda)(?:\s+(?:please|for\s+me))?\s*[.!?]*\s*$", Loose),
        MaAddZh = new(MaLeadZh + @"(?:(?:把|将)(?<x>[^，,。：:？?！!\n]{2,16}?)(?:加|记|放|写|排|添)(?:进|到|入|在|上)(?:去)?(?:我的?)?(?:日历|日程|行程)(?:里|中|上)?(?:去)?|(?:加|记|排|安排|添加|新增|新建)(?:一?[个场次条节])?(?<x>[^，,。：:？?！!\n]{2,12}?)(?:到|进|在)(?:我的?)?(?:日历|日程|行程)(?:里|中|上)?(?:去)?)(?:吧|了|呗)?[。！!\s]*$", RegexOptions.CultureInvariant),
        MaNoThing = new(@"^(?:it|one|some|both|something|anything|things?|stuff|events?|entr(?:y|ies)|dates?|the\s+rest|everyone|birthdays?)$|\b(?:all|every|everything|each|these|those|this|that|them|it|exams|tests|quizzes|classes|lectures|deadlines?|due\s+dates?|holidays?|timetable|plans?|course|outline|syllabus|files?|pictures?|images?|photos?|screenshots?|notices?|e-?mails?|mails?|attachments?|tasks?|notes?|reminders?|semester|weeks?|follow\w*|below|above)\b|这|那|它|全部|所有|都|每|刚才|刚刚|上面|下面|图片?|照片|截图|文件|邮件|附件|通知|大纲|计划|课表|课程|任务|笔记|备注|提醒|闹钟|日期|截止|内容|东西|事情?$|安排$|活动$|日程|假期|学期|周次", Loose),
        MaExamsEn = new(MaLeadEn + @"how\s+many\s+(?:more\s+)?(?:final\s+)?(?:exams?|finals?|tests?|mid-?terms?|quiz(?:zes)?)\s+(?:(?:do|have)\s+(?:i|we)\s+(?:still\s+)?(?:have|got)|are\s+(?:left|coming(?:\s+up)?|in\s+my\s+calendar))(?:\s+(?:left|ahead|coming(?:\s+up)?|in\s+total|altogether|in\s+my\s+calendar))?\s*\?*\s*$", Loose),
        MaDayHowZh = new(MaLeadZh + @"(?:我们?)?(?<d>" + MaDayZh + @")(?:我们?)?(?:该|要|应该)?(?:怎么|如何)(?:安排|过|度过|规划)(?:比较好|才好|好)?[呢啊呀]?[？?。\s]*$", RegexOptions.CultureInvariant),
        MaInTimeZh = new(MaLeadZh + @"(?:我)?(?<d>" + MaDayZh + @")(?:之前|以前|前)?(?:我)?(?:能|可以|能不能|可不可以)?(?:全部?|都)?(?:(?:做|写|弄|搞|忙|赶|复习|看)得?完|来得及|搞得?定|忙得过来)(?:这些|它们|所有的?)?[吗么呢]?[？?。\s]*$", RegexOptions.CultureInvariant);

    private async Task<(ChatReply? Reply, string Message)?> MixedAsksAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 100 || message.Contains('\n')) return null;
        if (english)
        {
            if (MaHourFirstEn.Match(message) is { Success: true } first) return (null, $"{first.Groups["x"].Value.Trim()} {first.Groups["d"].Value.Trim()} {first.Groups["h"].Value.Trim()}");
            if (MaExamsEn.IsMatch(message) && await ExamsAheadAsync(message, new DayAsked([], null, false, "exam") { Assumed = true }, ct).ConfigureAwait(false) is { } exams) return (exams, message);
            if (MaSlotEn.Match(message) is { Success: true } slot) return (null, "when am I free " + Period(message[..slot.Groups["rest"].Index] + slot.Groups["rest"].Value));
            if (MaWhenCanEn.Match(message) is { Success: true } can && MaDayInEn.IsMatch(can.Groups["rest"].Value) && !MaNotMineEn.IsMatch(can.Groups["rest"].Value) && !HourSaid.IsMatch(can.Groups["rest"].Value)) return (null, "when am I free " + Period(can.Groups["rest"].Value));
            if (MaBlockEn.Match(message) is { Success: true } block && !HourSaid.IsMatch(message))
            {
                var (day, what) = (block.Groups["d"].Value.Trim(), block.Groups["x"].Value.Trim());
                var length = block.Groups["l"].Success ? block.Groups["l"].Value : block.Groups["l2"].Value;
                return (null, $"add {(what.Length > 0 ? what : "keep free")} {(MaBareDay.IsMatch(day) ? "on " : string.Empty)}{day}{(length.Length > 0 ? " for " + length : string.Empty)}");
            }

            if (MaAlarmEn.Match(message) is { Success: true } alarm && HourSaid.IsMatch(" " + Regex.Replace(alarm.Groups["w"].Value, @"\bfor\s+(?=\d)", "at ", Loose))) return (null, AlarmNoted("alarm " + Regex.Replace(alarm.Groups["w"].Value.Trim(), @"^(?:for|to)\s+(?=\d)", "at ", Loose)));
            if (MaWakeEn.Match(message) is { Success: true } wake && HourSaid.IsMatch(" " + wake.Groups["w"].Value)) return (null, AlarmNoted("wake up " + wake.Groups["w"].Value.Trim()));
            // on the day it stands on, with no hour: how early the reminder comes is one setting; else it is something to be reminded of then
            if (MaAboutEn.Match(message) is { Success: true } about && await SaidThingAsync(about.Groups["x"].Value, ct).ConfigureAwait(false) is [var its])
            {
                if (MaTeen.IsMatch(about.Groups["w"].Value) || ImageEvents.DatesIn(RelativeDates.SpelledOut(about.Groups["w"].Value, FrameClock().Date), FrameClock().Date).All(d => d.Date.Date != its.Day.Date))
                    return (null, $"remind me to remember the {about.Groups["x"].Value.Trim()} {about.Groups["w"].Value.Trim()}");
                if (its.Task) return (Listed(message, FrameMessages.T88Line(its.Line) + "\n" + FrameMessages.T217(), [its.Line]), message);
                var set = FrameMessages.T32(message.Trim(' ', '.', '!'), LeadNow());
                return (WithSettingsButton(Listed(message, FrameMessages.T88Line(its.Line) + "\n" + set, [its.Line]), ReminderSettingsAction), message);
            }
        }
        else
        {
            if (MaSlotZh.Match(message) is { Success: true } slot && MaDayInZh.Match(slot.Groups["a"].Value + " " + slot.Groups["b"].Value + " " + slot.Groups["c"].Value) is { Success: true } on) return (null, on.Value + "什么时候有空");
            if (MaWhenCanZh.Match(message) is { Success: true } can && !MaNotMineZh.IsMatch(can.Groups["rest"].Value)) return (null, can.Groups["d"].Value + "什么时候有空");
            if (MaKeepZh.Match(message) is { Success: true } keep) 
            {
                var freeOn = keep.Groups["d"].Value.Trim();
                return Regex.Match(freeOn, "的?(?<p>早上|上午|中午|下午|傍晚|晚上)$") is { Success: true, Index: > 0 } partOf
                    ? (null, $"加个日程，{freeOn[..partOf.Index]}{partOf.Groups["p"].Value switch { "早上" or "上午" => "8:00到12:00", "中午" => "12:00到14:00", "下午" => "12:00到18:00", _ => "18:00到22:00" }}留空")
                    : (null, $"加个日程，{freeOn}全天留空");
            }
            if (MaAlarmZh.Match(message) is { Success: true } alarm && HourSaid.IsMatch(alarm.Groups["a"].Value + alarm.Groups["b"].Value)) return (null, AlarmNoted(alarm.Groups["a"].Value + alarm.Groups["b"].Value.TrimEnd('的') + "闹钟"));
            if (MaDayHowZh.Match(message) is { Success: true } how) return (null, how.Groups["d"].Value + "有什么安排");
            if (MaInTimeZh.Match(message) is { Success: true } inTime) return (null, $"今天到{inTime.Groups["d"].Value}有什么安排");
        }

        // "add haircut to my calendar", 「把理发加进日历」: a thing with no day is asked for its day
        if ((english ? MaAddEn : MaAddZh).Match(message) is { Success: true } add && add.Groups["x"].Value.Trim() is { Length: > 1 } addWhat && !SaysDay(message) && !SaysWhen(message) && !HourSaid.IsMatch(message) && !MaNoThing.IsMatch(addWhat) && !PlanTable.IsKind(addWhat) && _changeWhen is null && _changeAsk is null
            && !PlanJustTalkedOf() && (await SaidThingAsync(addWhat, ct).ConfigureAwait(false)).Count == 0)
        {
            var f = NewFrame("typed", message);
            f.Title = addWhat;
            return (Wait(f, "date", FrameMessages.T1(addWhat)), message);
        }

        if ((english ? MaSwapEn : MaSwapZh).Match(message) is { Success: true } swap && await SaidThingAsync(swap.Groups["a"].Value, ct).ConfigureAwait(false) is [{ Task: false } a] && await SaidThingAsync(swap.Groups["b"].Value, ct).ConfigureAwait(false) is [{ Task: false } b] && a.Line != b.Line)
        {
            // both have an hour: each goes where the other one is, at once and with 「撤销」 for both (12-26; one at a time before)
            if (FxClock(FxHours.Match(a.Line).Groups["a"]) is { } hourA && FxClock(FxHours.Match(b.Line).Groups["a"]) is { } hourB && Name(a) != Name(b) && !Gate.Pending().Any(p => p.Changes.Count > 0 && Field(p.Changes[0].Payload, "title") is { Length: > 0 } waits && (waits == a.Title || waits == b.Title)))
                return (null, english ? $"move {Name(a)} to {DayText(b.Day, true)} at {Plainly(hourB, true)} and move {Name(b)} to {DayText(a.Day, true)} at {Plainly(hourA, true)}" : $"把{Name(a)}改到{DayText(b.Day, false)}{Plainly(hourB, false)}，把{Name(b)}改到{DayText(a.Day, false)}{Plainly(hourA, false)}");
            return (Listed(message, FrameMessages.T271Swap([a.Line, b.Line], Name(a), To(b), Name(b), To(a)), [a.Line, b.Line]), message);
        }

        if ((english ? MaNoRemindEn : MaNoRemindZh).Match(message) is { Success: true } off && await SaidThingAsync(off.Groups["x"].Value, ct).ConfigureAwait(false) is [var silent])
            return (silent.Task ? Listed(message, FrameMessages.T88Line(silent.Line) + "\n" + FrameMessages.T217(), [silent.Line])
                : WithSettingsButton(Listed(message, FrameMessages.T271NoLead(silent.Line, LeadNow()), [silent.Line]), ReminderSettingsAction), message);
        if ((english ? MaNoteEn : MaNoteZh).Match(MaNoteWrites.Replace(message, "备注：")) is { Success: true } note && await SaidThingAsync(note.Groups["x"].Value, ct).ConfigureAwait(false) is [var noted])
            // an entry has no notes of its own; the notes stand on the Today page (the same as "add a note to the group meeting: …")
            return await NoteAskedAsync(english ? $"take a note: {Name(noted)}: {note.Groups["n"].Value.Trim()}" : $"记一条笔记：{Name(noted)}：{note.Groups["n"].Value.Trim()}", ct).ConfigureAwait(false) is { } written ? (written, message) : null;
        return null;

        static string Period(string said) => $"{(MaDayInEn.Match(said) is { Success: true } day ? day.Value.Trim() : "this week")}{(MaLongIn.Match(said) is { Success: true } length ? " for " + length.Groups["l"].Value : string.Empty)}";
        static string Name((string Title, bool Task, string Line, DateTime Day) x) => PlannerTools.SplitPlace(x.Title).Title.Trim();
        string To((string Title, bool Task, string Line, DateTime Day) x) => DayText(x.Day, english) + (FxClock(FxHours.Match(x.Line).Groups["a"]) is { } at ? (english ? " " : string.Empty) + Plainly(at, english) : string.Empty);
    }

    /// <summary>"the lab report is due on Friday" with "Lab report 3" among the tasks, due on another day: the new card waits, and the one that is there is named.</summary>
    private async Task<string> LikeItAsync(string title, string? due, CancellationToken ct)
    {
        var like = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && t.Title != title && (ButForNumber(title, t.Title) || SameTest(title, t.Title) || OtherTongue.Alike(title, t.Title))).ToList();
        if (like is not [var its] || (its.Due ?? string.Empty) == (due ?? string.Empty) || !DateTime.TryParse((due ?? string.Empty).Split(' ')[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return string.Empty;
        return "\n" + FrameMessages.T271Like(DayMessages.DueLine(its), its.Title, DayText(day, PromptLanguage.A("zh", "en", "en") == "en"));
    }
}

public static partial class FrameMessages
{
    public static string T271Swap(IReadOnlyList<string> lines, string a, string toA, string b, string toB) => PromptLanguage.A($"对调要一条一条改，现在什么都没有动：\n- {string.Join("\n- ", lines)}\n先说「把{a}改到{toA}」，再说「把{b}改到{toB}」。",
        $"Two entries are swapped one at a time; nothing was changed yet:\n- {string.Join("\n- ", lines)}\nSay \"move the {a} to {toA}\", then \"move the {b} to {toB}\".",
        $"Untuk menukar masa dua entri, ubah satu demi satu; belum ada apa-apa yang diubah:\n- {string.Join("\n- ", lines)}\nTaip \"move the {a} to {toA}\", kemudian \"move the {b} to {toB}\".");

    public static string T271NoLead(string line, int minutes) => PromptLanguage.A($"提醒不能只关一条：日程都在开始前 {Lead(minutes)}提醒。要改提前多久：设置 › {InterfaceNames.ReminderSettings} ›「{InterfaceNames.ReminderLead}」。这一条没有动：{line}。",
        $"The reminder of one entry alone cannot be turned off: every entry is reminded of {Lead(minutes)} before it starts. To change how early: Settings › {InterfaceNames.ReminderSettings} › \"{InterfaceNames.ReminderLead}\". This entry stays as it is: {line}.",
        $"Peringatan bagi satu entri sahaja tidak boleh dimatikan: setiap entri diingatkan {Lead(minutes)} sebelum entri itu bermula. Untuk mengubah tempoh itu: Tetapan › {InterfaceNames.ReminderSettings} › \"{InterfaceNames.ReminderLead}\". Entri ini tidak diubah: {line}.");

    public static string T271Like(string line, string name, string day) => PromptLanguage.A($"任务里还有一条很像的：{line}。要改的是它，就说「把{name}改到{day}」。", $"A task much like it is there already: {line}. If you meant that one, say \"move {name} to {day}\".",
        $"Ada tugas yang hampir sama: {line}. Jika itu yang anda maksudkan, taip \"move {name} to {day}\".");
}
