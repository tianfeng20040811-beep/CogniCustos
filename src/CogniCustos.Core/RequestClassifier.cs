using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>The kinds a request is sorted into before it is run (design 05, A1).</summary>
public enum RequestRoute { StudyPlan, Command, HowTo, Materials, Planner, Chat, Other }

/// <summary>What was decided for one message, and how the turn is then run (A6's three switches).</summary>
public sealed record RouteDecision(RequestRoute Route, string Basis, bool Lookup, bool HoldChanges, bool GuidanceFirst)
{
    /// <summary>The guide topics found when the message asks how to use the app.</summary>
    public IReadOnlyList<GuideHit> Guide { get; init; } = [];

    /// <summary>The on-device model asked in step 8, by Id.</summary>
    public string? ClassifierModel { get; init; }
}

public sealed record GuideRef(string Id, string Title);

/// <summary>
/// What one turn did: the line under the answer and the request record are made from this (L1, L4).
/// Codes only, so the interface words them in its own language.
/// </summary>
public sealed record RouteTrace(string Kind, string Basis, string? ClassifierModel, string Did, int Count,
    IReadOnlyList<GuideRef> Guide, string? ServedBy, bool ByProgram, bool FellBack, string? Check, int? CheckMs)
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Null when the text is not a route (an older record, a damaged row); never throws.</summary>
    public static RouteTrace? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var trace = JsonSerializer.Deserialize<RouteTrace>(json, Json);
            return trace is { Kind.Length: > 0 } ? trace with { Guide = trace.Guide ?? [] } : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Sorts each message (design 05, A2): seven rule steps first, which need no model; only when none
/// applies is the model on this computer asked for one word. A cloud model is never asked.
/// </summary>
public static class RequestClassifier
{
    public static readonly TimeSpan ModelLimit = TimeSpan.FromSeconds(5);
    public const int ModelChars = 300;
    public const double GuideThreshold = SelfDocs.GuideThreshold;
    public const int GeneralTitleHits = 2;

    public static string Code(RequestRoute route) => route switch
    {
        RequestRoute.StudyPlan => "study-plan",
        RequestRoute.Command => "command",
        RequestRoute.HowTo => "how-to",
        RequestRoute.Materials => "materials",
        RequestRoute.Planner => "planner",
        RequestRoute.Chat => "chat",
        _ => "other",
    };

    private static readonly Regex Strong = new(
        @"这个(?:软件|程序|应用|助手|系统)|本(?:软件|程序)|cognicustos|你(?:能|会|可以)(?:做|干)(?:什么|些什么|哪些)|(?:有|都有)(?:什么|哪些)功能|"
        + @"\bthis (?:app|program|software|assistant)\b|\bwhat can you do\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Operational = new(
        @"怎么(?:用|使用|打开|设置|添加|加|新建|删|修改|改|导入|确认|关|开|切换|看|找|配置|登录|清空)|如何(?:使用|打开|设置|添加|删除|修改|导入|确认|切换|配置)|在哪|哪里|哪儿|"
        + @"\bhow do i\b|\bhow to\b|\bhow can i\b|\bwhere (?:is|are|do i|can i)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex General = new(
        @"怎么|如何|怎样|能不能|可不可以|可以.{0,20}吗|能.{0,20}吗|有没有|是什么|什么是|有什么用|什么意思|"
        + @"\bcan i\b|\bis there\b|\bwhat is\b|\bwhat does\b|\bwhat are\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AppNoun = new(
        @"日程|日历|任务|提醒|待确认|提议|学习计划|复习表|点读|讲义|资料|知识库|ai\s*笔记|指导|设置|模型|云端|隐私|出站记录|门户|邮箱|邮件|网页|语言|快捷键|导入|数据文件夹|更新|助手|"
        + @"\b(?:calendar|events?|tasks?|reminders?|to confirm|proposals?|study plan|review sheet|reader|materials?|knowledge base|ai notes|guidance|settings|models?|cloud|privacy|outbound|portal|mail|language|shortcuts?|import|data folder|update|assistant)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SmallTalkWords = new(
        @"^\s*(?:你好|您好|嗨|哈喽|在吗|早上好|下午好|晚上好|晚安|谢谢|多谢|辛苦了|好的|好|嗯|再见|"
        + @"hi|hello|hey|thanks|thank you|ok|okay|bye|good (?:morning|afternoon|evening|night))[\s\p{P}~～]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A3: whether the message asks how to use the app; strong when it names the app itself.</summary>
    public static bool IsHowTo(string message, out bool strong, out bool operational)
    {
        var t = message ?? string.Empty;
        strong = Strong.IsMatch(t);
        operational = Operational.IsMatch(t);
        return strong || ((operational || General.IsMatch(t)) && AppNoun.IsMatch(t));
    }

    /// <summary>A4: the whole message is a greeting or thanks.</summary>
    public static bool IsSmallTalk(string message) => SmallTalkWords.IsMatch(message ?? string.Empty);

    /// <summary>Steps 1 to 7 of A2; null when the rules cannot tell.</summary>
    public static RouteDecision? ByRules(string message, Func<string, IReadOnlyList<GuideHit>> searchGuide, bool afterHowTo = false)
    {
        var t = (message ?? string.Empty).Trim();
        if (t.StartsWith('/')) return new RouteDecision(RequestRoute.Command, "slash", false, false, false);
        if (StudyPlanner.IsPlanRequest(t)) return new RouteDecision(RequestRoute.StudyPlan, "plan-request", false, false, false);

        var changing = CogniCustosRuntime.IsChangeRequest(t);
        var question = CogniCustosRuntime.LooksLikeQuestion(t);
        if (!changing && IsHowTo(t, out var strong, out var operational))
        {
            var guide = searchGuide(t);
            if (strong) return new RouteDecision(RequestRoute.HowTo, "howto-app", false, true, true) { Guide = guide };
            var best = guide.Count > 0 ? guide[0] : null;
            if (best is not null && best.Score >= GuideThreshold && (operational || best.TitleHits >= GeneralTitleHits))
                return new RouteDecision(RequestRoute.HowTo, "howto-guide", false, true, true) { Guide = guide };
        }

        if (changing) return new RouteDecision(RequestRoute.Planner, "change-request", question, false, false);
        var mayChange = CogniCustosRuntime.MayChange(t);
        if (question) return new RouteDecision(RequestRoute.Chat, "question", true, !mayChange, true);
        if (RelativeDates.Hint(t, DateTime.Today).Length > 0 || SpokenTimes.Hint(t).Length > 0 || mayChange)
            return new RouteDecision(RequestRoute.Planner, "statement-with-time", false, false, false);
        if (IsSmallTalk(t)) return new RouteDecision(RequestRoute.Chat, "small-talk", false, true, true);
        return null;
    }

    /// <summary>Rules first; only when they cannot tell is <paramref name="onDevice"/> called and asked for one word.</summary>
    public static async Task<RouteDecision> ClassifyAsync(string message, Func<string, IReadOnlyList<GuideHit>> searchGuide,
        Func<IModelProvider?>? onDevice, bool afterHowTo = false, TimeSpan? limit = null, CancellationToken ct = default)
    {
        var byRules = ByRules(message, searchGuide, afterHowTo);
        if (byRules is not null) return byRules;

        var undecided = new RouteDecision(RequestRoute.Other, "undecided", false, false, false);
        var model = onDevice?.Invoke();
        if (model is null) return undecided;

        string? label;
        try
        {
            var text = (message ?? string.Empty).Trim();
            if (text.Length > ModelChars) text = text[..ModelChars];
            var user = PromptLanguage.L("学生的话：", "The student's message: ") + text;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(limit ?? ModelLimit);
            var reply = await model.CompleteAsync(PromptCatalog.Render(PromptKeys.RouteClassify), user, timeout.Token)
                .WaitAsync(limit ?? ModelLimit, ct).ConfigureAwait(false);
            label = ParseLabel(reply);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            label = null;
        }

        var asked = undecided with { Basis = "model", ClassifierModel = model.Id };
        switch (label)
        {
            case "plan":
                return asked with { Route = RequestRoute.Planner };
            case "howto":
            {
                var guide = searchGuide(message ?? string.Empty);
                if (guide.Count > 0 && guide[0].Score >= GuideThreshold)
                    return asked with { Route = RequestRoute.HowTo, HoldChanges = true, GuidanceFirst = true, Guide = guide };
                return asked with { Route = RequestRoute.Chat, HoldChanges = true };
            }
            case "materials":
                return asked with { Route = RequestRoute.Materials, Lookup = true, HoldChanges = true, GuidanceFirst = true };
            case "chat":
                return asked with { Route = RequestRoute.Chat, HoldChanges = true };
            default:
                return undecided with { ClassifierModel = model.Id };
        }
    }

    /// <summary>The word in the first 40 characters of a reply; null when there is none (read strictly).</summary>
    public static string? ParseLabel(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply)) return null;
        var head = reply.Trim();
        if (head.Length > 40) head = head[..40];
        head = head.ToLowerInvariant();
        var words = new (string Word, string Label)[]
        {
            ("plan", "plan"), ("安排", "plan"),
            ("how-to", "howto"), ("howto", "howto"), ("怎么用", "howto"),
            ("materials", "materials"), ("material", "materials"), ("资料", "materials"),
            ("chat", "chat"), ("聊天", "chat"),
        };
        var best = words.Select(w => (w.Label, At: head.IndexOf(w.Word, StringComparison.Ordinal)))
            .Where(w => w.At >= 0).OrderBy(w => w.At).FirstOrDefault();
        return best.Label;
    }
}

/// <summary>Models that run on this computer (design 05, K3): the only ones that may sort or screen text.</summary>
public static class OnDevice
{
    /// <summary>Not a cloud model, not standby or a fallback chain, not a hosted name, and at a loopback address.</summary>
    public static bool Is(IModelProvider provider)
    {
        if (provider is ICloudModelProvider or StandbyModelProvider or FallbackModelProvider) return false;
        if (provider.Id.StartsWith("cloud:", StringComparison.Ordinal) || provider.Id == "standby") return false;
        var name = provider.Id.Contains(':') ? provider.Id[(provider.Id.IndexOf(':') + 1)..] : provider.Id;
        if (LocalModelService.IsHostedModel(name)) return false;
        return provider is not INetworkModel network || ModelPlacement.IsLoopback(network.BaseUrl);
    }

    /// <summary>The first such reasoning model in the router; availableOnly false skips the availability question.</summary>
    public static IModelProvider? Reasoning(IModelRouter models, bool availableOnly = true) =>
        models.All.FirstOrDefault(p => p.Role == ModelRole.Reasoning && Is(p) && (!availableOnly || p.IsAvailable));
}
