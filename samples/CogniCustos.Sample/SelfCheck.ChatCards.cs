using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// [C12] Design 22, 4.1 and design 40, section 3, through the data source the window uses: a typed turn's answer carries its card
/// and the action id of each button (so the window can leave out the chat's own 确认 / 忽略 beside one card); the card's row says
/// the student's words and that the end was set by rule, and says nothing of their words once the form changed the date or time;
/// asked by id, the card is waiting, written, ignored or gone, whichever way it was decided.
/// </summary>
internal static partial class SelfCheck
{
    private static bool ChatCardChecks(string root)
    {
        try
        {
            var inv = CultureInfo.InvariantCulture;
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "chatcards"));
            runtime.AddModel(new ScriptModel((system, user) => !system.Contains("意图表") ? """{"action":"answer","text":"好的。"}"""
                : CogniCustos.Testing.CalendarCases.FrameJson(user.TrimEnd().Contains("开会改到", StringComparison.Ordinal)
                    ? $"change date={DateTime.Today.AddDays(5):M月d日} title=开会" : user.Contains("后天", StringComparison.Ordinal)
                    ? "add date=后天 time=上午十点 title=小组讨论" : "add date=明天 time=下午3点 title=开会")));
            var now = DateTime.Today.AddHours(9);
            runtime.FrameClock = () => now;
            var source = new RuntimeShellDataSource(runtime);

            // the answer: its card, and the id of each of its buttons, label for label
            var reply = source.AskReplyAsync("明天下午3点开会", new AskProgress()).GetAwaiter().GetResult();
            var id = reply?.Cards is [var only] ? only : null;
            var replyOk = id is not null && runtime.Gate.Get(id)?.Status == ProposalStatus.Pending;
            var choices = reply?.Choices ?? [];
            var ids = reply?.ChoiceIds ?? [];
            var idsOk = choices.Count == ids.Count && ids.Any(i => i?.EndsWith(":ok", StringComparison.Ordinal) == true)
                        && ids.Any(i => i?.EndsWith(":drop", StringComparison.Ordinal) == true);
            var mapped = RuntimeShellDataSource.ChoiceIdsOf(new ChatReply("x", [])
            {
                Choices = ["确认写进日历", "下午", "换一种方式重读"], Actions = [new ChatAction("确认写进日历", "f1:ok"), new ChatAction("下午", "f1:ampm:pm")],
            });
            var mappedOk = mapped is ["f1:ok", "f1:ampm:pm", null];

            // the row's basis: the words as said (明天下午3点, not the program's 明天 下午3点) and the end set by rule
            CardItem? Row(string? reference) => source.PendingCard().Items.FirstOrDefault(i => i.Ref == reference);
            var row = Row(id);
            var saidOk = row?.Said is { Words: "明天下午3点", EndAssumed: true } && row.Origin is null;

            // a second one, changed in the edit form: its words are no longer what it holds, so no basis line
            var second = source.AskReplyAsync("后天上午十点小组讨论", new AskProgress()).GetAwaiter().GetResult();
            var secondId = second?.Cards is [var two] ? two : null;
            var secondRow = Row(secondId);
            var before = secondRow?.Said;
            var draft = secondRow is null ? null : source.PendingDraftOf(secondRow);
            var revised = draft is not null && source.RevisePending(secondRow!, draft with { Start = "11:00", End = "12:00" }) is null;
            var editedOk = before is { Words: "后天上午十点" } && revised && Row(secondId) is { Said: null } edited && edited.EventTime?.Contains("11:00", StringComparison.Ordinal) == true;

            // a picture's entry has its own lines (the To confirm ones), not a typed basis
            var day = DateTime.Today.AddDays(3).ToString("yyyy-MM-dd", inv);
            var picture = runtime.Gate.ProposeSet("ABC123 Lab", "made up", [new Change(PlannerTools.TargetScheduleAdd,
                $$$"""{"date":"{{{day}}}","start":"14:00","end":"16:00","title":"ABC123 Lab","place":null,"taskId":null,"from":{"kind":"image","words":"Thursday","basis":"written","anchor":"{{{DateTime.Today.ToString("yyyy-MM-dd", inv)}}}","yearAssumed":false,"slash":false,"endAssumed":false,"amPmUnclear":false,"edited":false}}""")]);
            var pictureOk = Row(picture.Id) is { Said: null, Origin: not null };

            // asked by id: waiting; written (and on the calendar); ignored; gone
            var waiting = id is not null && source.ChatCardStateOf(id) == ChatCardState.Waiting;
            var written = row is not null && source.IncomingConfirmed(row) is null && source.ChatCardStateOf(id!) == ChatCardState.Written
                          && source.CalendarEntries(now.Date.AddDays(1), now.Date.AddDays(1)).Any(e => e.Title.Contains("开会", StringComparison.Ordinal));
            var ignored = Row(secondId) is { } ignoreRow && source.IncomingIgnored(ignoreRow) is null && source.ChatCardStateOf(secondId!) == ChatCardState.Ignored;
            var gone = source.ChatCardStateOf("p-not-there") == ChatCardState.Gone;

            // the user's rule of 12-24: the entry just written, moved in the chat, is moved at once; its card says when it was and takes it back
            var to = DateTime.Today.AddDays(5);
            runtime.ResetConversation();
            var change = source.AskReplyAsync($"把开会改到{to:M月d日}", new AskProgress()).GetAwaiter().GetResult();
            var changeId = change?.Cards is [var moving] ? moving : null;
            var drawn = changeId is null ? null : source.WrittenCardOf(changeId);
            var old = source.CalendarEntries(now.Date.AddDays(1), now.Date.AddDays(1)).Count(e => e.Title.Contains("开会", StringComparison.Ordinal));
            var changed = drawn is { IsTask: false } && drawn.Day == to && drawn.Was.Contains("15:00–16:00", StringComparison.Ordinal) && drawn.When.Contains("15:00–16:00", StringComparison.Ordinal) && drawn.When != drawn.Was
                          && source.ChatCardStateOf(changeId!) == ChatCardState.Written && Row(changeId) is null && old == 0
                          && source.CalendarEntries(to, to).Any(e => e.Title.Contains("开会", StringComparison.Ordinal));
            var taken = source.AskReplyAsync("撤销", new AskProgress()).GetAwaiter().GetResult();
            changed &= source.ChatCardStateOf(changeId ?? "") == ChatCardState.Undone && !source.CalendarEntries(to, to).Any(e => e.Title.Contains("开会", StringComparison.Ordinal))
                       && source.CalendarEntries(now.Date.AddDays(1), now.Date.AddDays(1)).Any(e => e.Title.Contains("开会", StringComparison.Ordinal));
            // a sentence that only wonders waits; until it is confirmed the new day has it already, marked 待确认
            runtime.ResetConversation();
            var heard = source.AskReplyAsync($"听说开会改到{to:M月d日}了，帮我改一下", new AskProgress()).GetAwaiter().GetResult();
            var heardId = heard?.Cards is [var waits] ? waits : null;
            var heardRow = Row(heardId);
            var movedShown = heardRow is { Was: { } was } && was.Contains("15:00–16:00", StringComparison.Ordinal) && heardRow.ChangedTo == to
                             && source.CalendarItems(to, to).Any(i => i.Waiting && i.ProposalId == heardId && i.Title.Contains("开会", StringComparison.Ordinal) && i.Start == TimeSpan.FromHours(15));
            if (!changed || !movedShown)
                Console.WriteLine($"chatcard : change: {change?.Answer} | cards {string.Join(",", change?.Cards ?? [])} | drawn {drawn} | taken back: {taken?.Answer} | wondered: {heard?.Answer} | cards {string.Join(",", heard?.Cards ?? [])} | on the new day {movedShown}");
            changed &= movedShown && source.IncomingConfirmed(heardRow!) is null && source.CalendarEntries(to, to).Any(e => e.Title.Contains("开会", StringComparison.Ordinal));

            var ok = changed && replyOk && idsOk && mappedOk && saidOk && editedOk && pictureOk && waiting && written && ignored && gone;
            Console.WriteLine($"chatcard : answer card {replyOk}, button ids {string.Join(",", ids.Select(i => i ?? "-"))} ({idsOk}), labels to ids {mappedOk}, " +
                              $"basis '{row?.Said?.Words}' end set {row?.Said?.EndAssumed} ({saidOk}), edited no basis {editedOk}, picture its own lines {pictureOk}, " +
                              $"waiting {waiting}, written {written}, ignored {ignored}, gone {gone}, moved in the chat {changed}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"chatcard : failed ({ex.GetType().Name}: {ex.Message})");
            return false;
        }
    }
}
