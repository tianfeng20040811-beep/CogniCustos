using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// C13 (design 40, section 10): "把明天的小组会删掉" through the bridge the window uses (a scripted frame, no model). The answer lists
/// the entry with one button; the button's label sent back, as the window does, opens the calendar on that day. Nothing is deleted.
/// </summary>
internal static partial class SelfCheck
{
    private static bool DeleteListChecks(string root)
    {
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "delete-list"));
            runtime.AddModel(new ScriptModel((system, user) => system.Contains("意图表")
                ? CogniCustos.Testing.CalendarCases.FrameJson("cancel date=明天 title=小组会")
                : """{"action":"answer","text":"好的。"}"""));
            var tomorrow = DateTime.Today.AddDays(1);
            runtime.Schedule.AddAsync(tomorrow.ToString("yyyy-MM-dd"), "15:00", "16:00", "小组会", null).GetAwaiter().GetResult();
            var source = new RuntimeShellDataSource(runtime);
            var problems = new List<string>();
            // the overload the window calls: the other one had the page to open while this one lost it (review 12-23)
            var listed = source.AskReplyAsync("把明天的小组会删掉", new AskProgress()).GetAwaiter().GetResult();
            if (listed is null || !listed.Answer.Contains("删除要在日历页做，我没有删任何东西。", StringComparison.Ordinal)
                || listed.Choices is not ["去日历页看这一天"] || listed.Open is not null)
                problems.Add($"listed: '{listed?.Answer}' [{string.Join(" | ", listed?.Choices ?? [])}] open {listed?.Open}");
            // the window sends the pressed label as the next message
            var pressed = source.AskReplyAsync("去日历页看这一天", new AskProgress()).GetAwaiter().GetResult();
            if (pressed?.Open != "cal:day:" + tomorrow.ToString("yyyy-MM-dd")) problems.Add($"pressed: '{pressed?.Answer}' open {pressed?.Open}");
            // the panel asks through the overload with progress, and a chip or a picture comes back its own way: each has to carry the page along
            _ = source.AskReplyAsync("把明天的小组会删掉").GetAwaiter().GetResult();
            var panel = source.AskReplyAsync("去日历页看这一天", new AskProgress()).GetAwaiter().GetResult();
            var chip = source.PressChipAsync("cal:day:" + tomorrow.ToString("yyyy-MM-dd"), "去日历页看这一天").GetAwaiter().GetResult();
            if (panel?.Open != pressed?.Open || chip?.Open != pressed?.Open) problems.Add($"the panel opens {panel?.Open ?? "nothing"}, the chip {chip?.Open ?? "nothing"}");
            var left = runtime.Schedule.ListRangeAsync("2000-01-01", "2100-12-31").GetAwaiter().GetResult().Count;
            if (left != 1 || runtime.Gate.Pending().Count != 0) problems.Add($"calendar {left}, pending {runtime.Gate.Pending().Count}");

            var ok = problems.Count == 0;
            Console.WriteLine($"delete   : listed with {listed?.Choices?.Count ?? 0} button, pressed opens {pressed?.Open}, calendar {left}, ok {ok}"
                              + (ok ? string.Empty : " | " + string.Join(" | ", problems)));
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"delete   : failed: {ex.Message}");
            return false;
        }
    }
}
