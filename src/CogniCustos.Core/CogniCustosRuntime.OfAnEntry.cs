using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25: 「小组会的报告推迟到周五交」, "move the group meeting slides to Friday" speak of something that belongs to an entry, not of the entry. Read as a change
/// of the entry, such a sentence moved the meeting at once. Now nothing in the calendar changes: the program says that no such thing is there and offers to
/// put it down as a new one.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What may follow 「小组会的」 and still be the entry itself: its time, its place, "that one", what kind of event it is.</summary>
    private static readonly Regex OeSelf = new(@"^\s*(?:时间|日期|日子|钟点|时段|时候|几点|地点|地方|位置|场地|会议室|教室|房间|会场|考场|开始|结束|开头|起止|长度|时长|那|这|下一?[次个场节]|上一?[次个场节]|第|每|全部|所有"
        + @"|事|活动|安排|日程|行程|计划|约|预约|标题|题目|名[字称]|主题|类别|分类|颜色|链接|网址|备注|截止|期限|考试|课(?!件|本|堂)|会(?!议(?:纪要|记录|材料|资料|PPT|报告|通知))|场|训练|比赛|见面|会面|面谈|讨论|聚[会餐]|复[诊查]|讲座|面试|演出|ddl|deadline|due|time|date|place|room"
        + @"|改|要|得|能|可以|推|延|提前|往|向)", Loose);

    /// <summary>Things that go with an event and are none, said right behind its name.</summary>
    private const string OeZh = "PPT|幻灯片|课件|材料|资料|报告|纪要|笔记|海报|稿子?|讲稿|文稿|照片|相片|录音|录像|视频|文件|文档|邀请函?|议程|作业|总结|方案|预算|问卷|表格|名单|彩排|排练|清单|提纲|大纲|初稿|草稿";
    private const string OeEn = @"slides?|slide\s+deck|deck|notes?|minutes|report|agenda|posters?|scripts?|hand-?outs?|materials?|documents?|docs?|files?|photos?|pictures?|summary|recording|invites?|invitations?|homework|assignment|draft|essay|paper|feedback|presentation|ppt|powerpoint|budget|proposal|list|prep|preparation|rehearsal|revision|readings?|exercises?|results?|survey|form|e-?mail|message|announcement|video|recap|write-?up|reminders?|alarm";

    private static readonly Regex OeEnds = new(@"改|挪|换|调|推|移|延|提前|放|排(?!练)|定|拖|往|向|能|可以|要|得|会|想|应该|周|星期|礼拜|明|后天|今|昨|下|上|早|晚|中午|\d|也|都|还|再|先|到|在|是|就|已经|被|不|没|别|给|交|发|[，,。；;！!？?]|$", Loose),
        OeMovesZh = new(@"改(?:到|成|为|在|至|回|期)|挪|换到|调整?到|推迟|推后|推到|延[长期后到至]|移到|提前|拖到|[往向][前后]|放[到在]|排[到在]|定[到在]", Loose),
        OeMovesEn = new(@"\b(?:mov(?:e|ed|ing)|push(?:ed)?|shift(?:ed)?|chang(?:e|ed)|reschedul\w+|postpon\w+|delay(?:ed)?|put|br(?:ing|ought)|extend(?:ed)?|shorten(?:ed)?)\b", Loose),
        OeUntil = new(@"\b(?:by|before)\s+(?!an?\b|half\b|one\b|two\b|three\b|\d+\s*(?:h|m|d|w))", Loose),
        OeChat = new(@"群里|群聊|群文件|\b(?:group\s+chat|channel)\b", Loose),
        OePut = new(@"文件夹|抽屉|柜|桌|书包|袋|盒|盘里|网盘|云端|群里|\b(?:folder|drawer|drive|bag|box|shelf|cloud|cupboard|desk|channel|group\s+chat)\b", Loose),
        OeKnown = new($"^(?:会议|小组|最终|最后|本周|上次)?(?:{OeZh}|通知|消息|记录|反馈|邮件)(?:的)?(?:PPT|初稿|草稿|提纲|大纲|材料)?", Loose),
        OeWork = new(@"^(?:做|写|准备|打印|整理|画|改|交|弄|搞|完成|提交|发)?$|^(?:make|write|prepare|print|finish|do|submit|draft|send)?(?:\s*(?:the|a|an|my|our))?\s*$", Loose),
        OeChanges = new(@"改|换|调整|\b(?:chang\w+|edit\w*|updat\w+|revis\w+|rewrit\w+)\b", Loose),
        OeReminds = new(@"^(?:提醒|闹钟|闹铃|reminders?|alarm)$", Loose),
        OeEarlier = new(@"早|晚|提前|设|之?前|\b(?:earlier|later|sooner|before|set)\b", Loose);

    /// <summary>The turn whose sentence puts down a new thing, although it has a word of a change in it ("change the group meeting slides by Friday").</summary>
    private int _newThingTurn = -1;

    private async Task<(ChatReply? Reply, bool Talk)> OfAnEntryAsync(string message, CancellationToken ct)
    {
        if (message.Length > 160 || message.Contains('\n') || WorkNow.WantsText(message) || WorkNow.BringsText(message)) return default;
        var zh = message.Any(SearchTerms.IsCjk);
        if (!(zh ? OeMovesZh : OeMovesEn).IsMatch(message) && !OeChanges.IsMatch(message) && !Regex.IsMatch(message, @"提醒|闹[钟铃]|\b(?:reminder|alarm)", Loose)) return default;
        var names = (await NamesThereAsync(ct).ConfigureAwait(false)).Select(n => BareName(n).Trim()).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).ToList();
        foreach (var name in names)
        {
            var own = Regex.Escape(name);
            var m = zh ? Regex.Match(message, own + @"(?<of>的)(?<x>[^，,。；;！!？?]{1,24})|" + own + $"(?<x>{OeZh})", Loose)
                : Regex.Match(message, $@"\b{own}(?:['’]s)?\s+(?<x>{OeEn})\b|\b(?<x>{OeEn})\s+(?:of|for|from)\s+(?:the\s+|my\s+|our\s+)?{own}\b", Loose);
            if (!m.Success || m.Groups["of"].Success && OeSelf.IsMatch(m.Groups["x"].Value)) continue;
            var x = m.Groups["x"].Value;
            if (m.Groups["of"].Success) x = OeKnown.Match(x) is { Success: true } known ? known.Value : x[..OeEnds.Match(x).Index].Trim();
            if (x.Length is 0 or > 24) continue;
            // the clause it stands in: what is said of it there, and of nothing else
            var (from, to) = (message.LastIndexOfAny(['，', ',', '。', '；', ';', '！', '!', '？', '?'], m.Index) + 1, message.IndexOfAny(['，', ',', '。', '；', ';', '！', '!', '？', '?'], m.Index));
            var clause = message[from..(to < 0 ? message.Length : to)];
            var thing = zh ? name + m.Groups["of"].Value + x : m.Value.EndsWith(x, StringComparison.OrdinalIgnoreCase) ? $"{name} {x}" : m.Value;
            var rest = clause.Replace(zh ? thing : m.Value, " ");
            string Plain(string t) => Regex.Replace(t.ToLowerInvariant(), @"[\s的]", string.Empty);
            if (names.Any(n => zh ? Plain(n).Contains(Plain(thing)) : !n.Equals(name, StringComparison.OrdinalIgnoreCase) && SaidWhole(n, $"{name} {x}"))) return default;   // it is there under its own name
            if (names.Any(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase) && SaidWhole(rest, n))) return default;
            if (OeReminds.IsMatch(x)) return OeEarlier.IsMatch(rest) || (zh ? OeMovesZh : OeMovesEn).IsMatch(rest) ? (await ItsReminderAsync(message, name, clause[clause.IndexOf(x, StringComparison.OrdinalIgnoreCase)..].Trim(), ct).ConfigureAwait(false), false) : default;
            var says = ImageEvents.DatesIn(rest, FrameClock().Date).Count > 0 || ImageEvents.TimeOf(rest) is not null || ShiftSaid(rest) is not null;
            if (!(zh ? OeMovesZh : OeMovesEn).IsMatch(rest) || !zh && OeUntil.IsMatch(rest))
            {
                if (!OeChanges.IsMatch(rest) && !OeUntil.IsMatch(rest)) continue;
                // 「把小组会的通知改得正式一点」 is about a text; 「小组会的PPT周五之前要换成新模板」 is something to do
                if (!says) return (null, true);
                _newThingTurn = _turnNo;
                return default;
            }

            Log?.Invoke($"of an entry: \"{thing}\" is not \"{name}\"");
            // 「把小组会的资料放在周四的文件夹里」: files are moved by the student; the built-in model said it had done so (12-25)
            if (OePut.IsMatch(rest)) return (new ChatReply(OeChat.IsMatch(rest) ? FrameMessages.CannotDo(OutsideAsk.Deed.Send) : FrameMessages.T263(), []), false);
            // 「小组会的海报往后推一天」 with a task 做海报: that one is meant
            if (x.Length > 1 && names.Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase) && n.EndsWith(x, StringComparison.OrdinalIgnoreCase) && OeWork.IsMatch(n[..^x.Length])).ToList() is [var alone])
                return await ChangeMissingAsync(message.Replace(zh ? thing : m.Value, alone), null, ct).ConfigureAwait(false) is { } its ? (its, false) : default;
            var date = ImageEvents.DatesIn(rest, FrameClock().Date) is [var d, ..] ? d : default;
            var time = ImageEvents.TimeOf(rest);
            if (date.Text is null && time is null)
                return ShiftSaid(rest) is null ? (null, true) : (new ChatReply(FrameMessages.T262(thing), []), false);
            var open = CurrentFrame;
            var f = open ?? NewFrame("typed", message);
            if (open is null) f.Waiting = "which";
            _lastChange = new LastChange(message, thing, null, _turnNo);
            _changeAsk = new ChangeAsk(thing, new PendingRevision(message, date.Text is null ? null : date.Date, date.Text, time?.Start, time?.End, time?.EndAssumed ?? false, time?.Text), [], open is null,
                new PendingRevision(message, null, null, null, null, false, null)) { Turn = _turnNo, FrameId = f.Id };
            return (FrameReply(FrameMessages.T40(thing), [new ChatAction(FrameMessages.AddAsNew(), Act(f, "c1:new")), new ChatAction(FrameMessages.NoNeed(), Act(f, "no"))]), false);
        }

        return default;
    }

    /// <summary>「把小组会的提醒改到一小时前」, "can the reminder for the group meeting come earlier": how early a reminder comes is one setting for all entries.</summary>
    private async Task<ChatReply?> ItsReminderAsync(string message, string name, string said, CancellationToken ct)
    {
        if ((await AheadAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => BareName(a.Title).Equals(name, StringComparison.OrdinalIgnoreCase)) is not { Title.Length: > 0 } one) return null;
        var how = one.Task ? FrameMessages.T217() : !Regex.IsMatch(one.Line, @"\d{1,2}:\d{2}") ? FrameMessages.T13() : FrameMessages.T32(said, LeadNow());
        var reply = Listed(message, FrameMessages.T88Line(one.Line) + "\n" + how, [one.Line]);
        return one.Task ? reply : WithSettingsButton(reply, ReminderSettingsAction);
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: something that belongs to an entry is to be moved, and there is nothing of that name.</summary>
    public static string T263() => PromptLanguage.A("我不能替你搬动或整理文件，这一步要你自己来。想让我读这份资料，就在「知识库」页点「导入资料」。日历没有动。",
        "I can't move or sort files for you, so that is left to you. If I am to read this one, press \"Import\" on the Knowledge page. The calendar is unchanged.",
        "Saya tidak dapat memindahkan atau menyusun fail untuk anda, jadi langkah itu perlu anda lakukan sendiri. Jika anda mahu saya membaca fail ini, klik \"Import\" di halaman Rujukan. Kalendar tidak berubah.");

    public static string T262(string thing) => PromptLanguage.A($"日历和待确认里都没有「{thing}」，所以没有改，别的日程也没有动。",
        $"\"{thing}\" is not in your calendar or under To confirm, so nothing was changed, and the other entries stay as they are.",
        $"\"{thing}\" tiada dalam kalendar anda atau di Pengesahan, jadi tiada apa-apa diubah, dan entri lain juga tidak berubah.");
}
