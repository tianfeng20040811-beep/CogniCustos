using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// C17 (design 40, section 10): a task typed in the chat, through the bridge with a scripted frame (no model needed). Its To confirm
/// card carries the 对话 tag and where its due date came from, and no end or am/pm note; a task card from elsewhere is unchanged.
/// </summary>
internal static partial class SelfCheck
{
    private static bool TypedTaskChecks(string root)
    {
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "typed-task"));
            runtime.AddModel(new ScriptModel((system, user) => system.Contains("意图表")
                ? CogniCustos.Testing.CalendarCases.FrameJson(user.Contains("读第三章") ? "add kind=task title=读第三章" : "add kind=task date=周五 title=交报告")
                : """{"action":"answer","text":"好的。"}"""));
            var source = new RuntimeShellDataSource(runtime);
            var problems = new List<string>();
            // the same task staged by the tool loop (no "from"): its card stays as it was, no tag and no lines
            var other = runtime.Gate.ProposeSet("Add task: Lab 5", "", [new Change(BuiltinTools.TargetTasksAdd, """{"title":"Lab 5","due":null,"level":"short"}""")]);
            var reply = source.AskReplyAsync("周五前交报告，记个任务").GetAwaiter().GetResult();
            CardItem? Card(Func<Proposal, bool> which) =>
                runtime.Gate.Pending().FirstOrDefault(which) is { } p ? source.PendingCard().Items.FirstOrDefault(i => i.Ref == p.Id) : null;
            static bool Typed(Proposal p, string title) => p.Target == BuiltinTools.TargetTasksAdd && p.Payload.Contains("\"typed\"", StringComparison.Ordinal)
                                                           && p.Title.Contains(title, StringComparison.Ordinal);
            var dated = Card(p => Typed(p, "交报告"));
            var datedLines = dated is null ? [] : ImageCautions.Of(dated.Origin);
            if (dated is not { Tag: "对话" or "Chat", Origin.Kind: "typed" }) problems.Add($"dated card: tag {dated?.Tag ?? "(no card)"}, origin {dated?.Origin?.Kind}");
            if (datedLines.Count != 1 || datedLines[0] != string.Format(Localizer.Get("Inbox.Caution.Said"), "周五"))
                problems.Add("dated card lines: " + string.Join(" / ", datedLines));

            // no due date said, 「不设截止」 pressed: the card has the tag and no line at all
            source.AskReplyAsync("记个任务：读第三章").GetAwaiter().GetResult();
            var noDue = reply is not null && runtime.CurrentFrame is { } f ? runtime.ChatChoiceAsync($"f{f.Id}:nodue", FrameMessages.NoDue()).GetAwaiter().GetResult() : null;
            var undated = Card(p => Typed(p, "读第三章"));
            if (undated is not { Tag: "对话" or "Chat", Origin.Kind: "typed" } || ImageCautions.Of(undated.Origin).Count != 0)
                problems.Add($"undated card: tag {undated?.Tag ?? "(no card)"}, lines {(undated is null ? -1 : ImageCautions.Of(undated.Origin).Count)}");
            var tool = source.PendingCard().Items.FirstOrDefault(i => i.Ref == other.Id);
            if (tool is null || tool.Origin is not null || tool.Tag is "对话" or "Chat") problems.Add($"tool-loop task card: origin {tool?.Origin?.Kind}, tag {tool?.Tag}");

            // 12-17 ruling (P09): the answer gives the task's card; confirmed there it is written, and it is on the tasks page
            if (reply?.Cards is not [var cardId] || dated?.Ref != cardId) problems.Add($"cards under the answer: {string.Join(",", reply?.Cards ?? [])}");
            else
            {
                var draft = source.PendingDraftOf(dated!);
                if (draft is not { HasTask: true, HasEvent: false, Due: not null }) problems.Add("the card has no due date to show");
                var refused = source.IncomingConfirmed(dated!);
                if (refused is not null || source.ChatCardStateOf(cardId) != ChatCardState.Written || !source.Tasks().Any(t => t.Title == draft?.Title && t.Due?.Date == draft.Due?.Date))
                    problems.Add("confirmed, the task is not on the tasks page: " + refused);
            }

            var ok = problems.Count == 0 && noDue is not null;
            Console.WriteLine($"task     : typed task cards: tag {dated?.Tag}, due line {datedLines.Count}, no due lines {(undated is null ? -1 : ImageCautions.Of(undated.Origin).Count)}, ok {ok}"
                              + (problems.Count == 0 ? string.Empty : " | " + string.Join(" | ", problems)));
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"task     : failed: {ex.Message}");
            return false;
        }
    }
}
