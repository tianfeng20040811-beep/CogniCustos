using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 05, 8.3: six kinds through the real runtime and bridge; the guide; the local-model check. No network, no real model.</summary>
internal static partial class SelfCheck
{
    /// <summary>A model on this computer that answers by script: the chat protocol for answers, a word or verdict otherwise.</summary>
    private sealed class ScriptModel(Func<string, string, string> reply) : IModelProvider
    {
        public string Id => "builtin:check-script";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult(reply(system, user));
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>Design 40, 10.2-4: a built-in model on this computer that only records its warm-ups.</summary>
    private sealed class WarmScript : IConstrainedModelProvider
    {
        public int Warmed { get; private set; }
        public string Id => "builtin:check-warm";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult("""{"action":"answer","text":"好的。"}""");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) => Task.FromResult(string.Empty);

        public Task WarmUpAsync(string system, ConstrainedOutput output, CancellationToken ct = default)
        {
            Warmed++;
            return Task.CompletedTask;
        }
    }

    private sealed class CheckCloud : ICloudModelProvider
    {
        public string Endpoint => "https://api.example-cloud.com/v1";
        public string Id => "cloud:check-cloud";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult("""{"action":"answer","text":"cloud"}""");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private sealed class AnswerConsent(OutboundChoice choice) : IOutboundConsent
    {
        public List<OutboundQuestionKind> Asked { get; } = [];
        public Task<OutboundChoice> AskAsync(OutboundQuestion question, CancellationToken ct = default)
        {
            Asked.Add(question.Kind);
            return Task.FromResult(choice);
        }
    }

    private static bool RouteChecks(string root)
    {
        var ok = true;
        try
        {
            // six kinds, each through the bridge the panel uses
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "routes"));
            runtime.Knowledge.Import(new MaterialImport("SAD notes.txt", "material", null, ["include 是基础用例一定执行的子流程，extend 只在满足条件时插入。"]));
            // design 22, R5 (merged with 22a, 12-10): a sentence with a time is read into an intent frame first; a model that cannot
            // fill one sends it to chat, so the script fills it the way the calendar cases do
            runtime.AddModel(new ScriptModel((system, user) => system.Contains("请求分类器") ? "chat"
                : system.Contains("意图表") ? user.Contains("周五下午三点小组讨论") ? CogniCustos.Testing.CalendarCases.FrameJson("add date=周五 time=下午三点 title=小组讨论") : CogniCustos.Testing.CalendarCases.FrameJson("chat")
                : user.Contains("周五") ? """{"action":"tool","tool":"schedule.add","args":{"date":"2027-01-08","start":"15:00","end":"16:00","title":"小组讨论"}}"""
                : """{"action":"answer","text":"好的。"}"""));
            var source = new RuntimeShellDataSource(runtime);
            (string Ask, string Kind)[] six =
            [
                ("/tasks", "command"), ("帮我安排这周的复习", "study-plan"), ("怎么添加日程？", "how-to"),
                ("include 和 extend 有什么区别？", "materials"), ("周五下午三点小组讨论", "planner"), ("你好", "chat"),
            ];
            var kinds = six.Select(s => source.AskReplyAsync(s.Ask, new AskProgress()).GetAwaiter().GetResult()?.Route?.Kind ?? "none").ToList();
            var record = source.SandboxRequests(1).FirstOrDefault();
            // "你好" right after a card was staged is read through the open frame (design 22, R8), so its basis is frame-chat; since 12-28 a greeting is answered by the program itself, with no
            // model asked, and the newest record is that of the card
            var routeOk = kinds.SequenceEqual(six.Select(s => s.Kind)) && record?.Route is { Kind: "chat", Basis: "small-talk" or "frame-chat" } or { Kind: "planner", Basis: "frame-add" };
            Console.WriteLine($"route    : {string.Join(" ", kinds)}, record keeps the route {record?.Route is not null} ({record?.Route?.Basis}), ok {routeOk}");
            ok &= routeOk;

            // the guide in both languages, and a how-to answered from its topic
            var howto = runtime.ChatReplyAsync("怎么添加日程？").GetAwaiter().GetResult();
            var zh = runtime.Manual.Topics("zh").Count;
            var en = runtime.Manual.Topics("en").Count;
            var guideOk = zh >= 9 && zh == en && howto.Route?.Guide.FirstOrDefault()?.Id == "add-schedule";
            Console.WriteLine($"guide    : topics zh {zh} / en {en}, how-to from '{howto.Route?.Guide.FirstOrDefault()?.Id}', ok {guideOk}");
            ok &= guideOk;

            // the local model flags, and is asked; with no verdict, the student is asked again with "rules only"
            var screenRuntime = CogniCustosRuntime.Create(Path.Combine(root, "screen"));
            screenRuntime.ClassifyByModel = false;
            var verdict = "YES:password";
            screenRuntime.AddModel(new ScriptModel((system, _) => system.Contains("隐私检查器") ? verdict : """{"action":"answer","text":"local"}"""));
            var consent = new AnswerConsent(OutboundChoice.SendOriginal);
            screenRuntime.Outbound.Consent = consent;
            screenRuntime.AddCloud(new CheckCloud());
            screenRuntime.Cloud!.SendAsync("", "我的取款密码是六个八，帮我编个口诀").GetAwaiter().GetResult();
            verdict = "我觉得可以";
            screenRuntime.Cloud!.SendAsync("", "帮我总结第三章").GetAwaiter().GetResult();
            var decisions = screenRuntime.Audit.Recent(5).Select(r => (r.Decision, r.Check)).ToList();
            var screenOk = consent.Asked.SequenceEqual(new[] { OutboundQuestionKind.ModelFlagged, OutboundQuestionKind.Unscreened })
                           && decisions.Contains(("sent-after-consent", "model-flagged")) && decisions.Contains(("sent-unscreened", "model-error"));
            Console.WriteLine($"screen   : model flag asked and recorded, unscreened asked, ok {screenOk}");
            ok &= screenOk;

            // [C09] design 22, R20 with design 40 (10.1-2): the chip reaches the panel through the overload the panel calls (with the
            // cloud-wait progress), and one press stages one card at that date and start
            var chipRuntime = CogniCustosRuntime.Create(Path.Combine(root, "chip"));
            chipRuntime.AddModel(new ScriptModel((system, _) => system.Contains("意图表")
                ? CogniCustos.Testing.CalendarCases.FrameJson("ask date=明天 time=下午三点 title=课")
                : """{"action":"answer","text":"明天下午三点你没有课。"}"""));
            var chipSource = new RuntimeShellDataSource(chipRuntime);
            var chipReply = chipSource.AskReplyAsync("明天下午三点有课吗", new AskProgress()).GetAwaiter().GetResult();
            var chipPressed = chipReply?.Chip is { } chip ? chipSource.PressChipAsync(chip.ActionId, chip.Label).GetAwaiter().GetResult() : null;
            // a new data folder starts with one sample card (示例), so only the card titled 课 is the chip's
            var chipCards = chipRuntime.Gate.Pending().Where(p => p.Target == PlannerTools.TargetScheduleAdd
                                                                   && p.Payload.Contains("\"title\":\"课\"", StringComparison.Ordinal)).ToList();
            var chipOk = chipReply?.Chip is { } shown && shown.Label.StartsWith(PromptLanguage.L("加进日历：", "Add to calendar: "), StringComparison.Ordinal)
                         && shown.Label.EndsWith("15:00", StringComparison.Ordinal) && chipCards.Count == 1
                         && chipCards[0].Payload.Contains("\"start\":\"15:00\"", StringComparison.Ordinal);
            Console.WriteLine($"chip     : '{chipReply?.Chip?.Label}' through the panel's call, pressed: {chipPressed?.Answer}, cards {chipCards.Count}, ok {chipOk}");
            ok &= chipOk;

            // design 40, 10.2-4: the panel's warm-up reaches the built-in model through the data source, only with a window, once
            var warmRuntime = CogniCustosRuntime.Create(Path.Combine(root, "warm"));
            var warmModel = new WarmScript();
            warmRuntime.AddModel(warmModel);
            var warmSource = new RuntimeShellDataSource(warmRuntime);
            warmSource.WarmUpAsk();                                   // no window: nothing
            for (var i = 0; i < 25 && warmModel.Warmed == 0; i++) Thread.Sleep(20);
            var warmNoWindow = warmModel.Warmed;
            warmRuntime.WarmUpAllowed = true;
            warmSource.WarmUpAsk();
            warmSource.WarmUpAsk();
            for (var i = 0; i < 100 && warmModel.Warmed == 0; i++) Thread.Sleep(20);
            Thread.Sleep(100);
            var warmOk = warmNoWindow == 0 && warmModel.Warmed == 1 && warmRuntime.FrameWarmUpStarted;
            Console.WriteLine($"warm-up  : no window {warmNoWindow}, with a window asked twice {warmModel.Warmed} (frame prefix), ok {warmOk}");
            ok &= warmOk;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"route    : failed: {ex.Message}");
            return false;
        }

        return ok;
    }
}
