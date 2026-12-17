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

    /// <summary>Design 56, R5: the titles next nearest to the topic the model on this computer picked, named under the answer.</summary>
    public IReadOnlyList<string> Near { get; init; } = [];

    /// <summary>The on-device model asked in step 8, by Id.</summary>
    public string? ClassifierModel { get; init; }

    /// <summary>[C15] Design 22, step 13: the act the intent frame read for this turn; null when the turn did not go through a frame.</summary>
    public string? FrameAct { get; init; }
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
        // design 36, 5.4: the new guide topics (only added, never removed); 资料精读 and 发送记录 are design 25's names
        + @"语音|麦克风|图片|截图|发件人|电脑|链接|小旗|依据|导出|窗口|资料精读|发送记录|"
        + @"\b(?:calendar|events?|tasks?|reminders?|to confirm|proposals?|study plan|review sheet|reader|materials?|knowledge base|ai notes|guidance|settings|models?|cloud|privacy|outbound|portal|mail|language|shortcuts?|import|data folder|update|assistant|"
        + @"voice|microphone|pictures?|screenshots?|senders?|computer|links?|flags?|export|window|intensive reading|close reading|sending record)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Review 12-11 (m2): an hour with no period word ("三点", "3点半"): unclear between morning and afternoon, still a time.
    /// Review 12-14: a whole number only, and not a point in a list: 「第 3 点」「第13点」「第十三点」, 「这两点」「那几点」「以下三点」「上述两点」「前三点」.
    /// </summary>
    private static readonly Regex BareHour = new(
        @"(?<![\d一二两三四五六七八九十])(?<!(?:第|这|那|以下|以上|上述|前)\s*)[\d一二两三四五六七八九十]{1,3}\s*点(?!击|心|子|赞|名)",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// Review 12-14 (m2): a point in a list, not an hour ("第13点", "以下三点"). Blanked before a how question's time checks only,
    /// since the other time readers would take "13点" as 13:00; their own behaviour does not change.
    /// </summary>
    private static readonly Regex ListPoint = new(
        @"(?:第|这|那|以下|以上|上述|前)\s*[\d一二两三四五六七八九十几]{1,3}\s*点(?![钟半\d])", RegexOptions.CultureInvariant);

    /// <summary>One sentence with the marks that end it, so a sentence that ends in "？" can be told from one that does not.</summary>
    private static readonly Regex Sentence = new(@"[^。？?！!；;\n]+[。？?！!；;\n]*", RegexOptions.CultureInvariant);

    private static readonly Regex ClauseBreak = new(@"[，,]+", RegexOptions.CultureInvariant);

    /// <summary>Review 12-14 (m3): words that ask the assistant to do it for the student ("你帮我…", "can you … for me").</summary>
    private static readonly Regex ForMe = new(
        @"帮我|帮忙|替我|请你|请帮|麻烦你|你帮|\bfor me\b|\b(?:can|could|would) you\b|\bplease\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Review 12-11 (m3), narrowed 12-14: a sentence after the first is a request only when it asks the assistant to do something
    /// ("你帮我加一下吧", "can you add it for me?", "能不能帮我加进日历？"), or is a command that is not a question ("帮我加一下").
    /// A follow-up question is not ("Will it remind me on my phone?", "提醒我的时间可以改吗？", "能不能批量删除？"). After a comma
    /// ("…加进日历，你帮我加一下吧") only the first kind counts.
    /// </summary>
    public static bool LaterSentenceAsks(string t)
    {
        var sentences = Sentence.Matches(t).Select(m => m.Value.Trim()).Where(s => s.Length > 0).ToList();
        if (sentences.Skip(1).Any(s => AsksAssistant(s) || (CogniCustosRuntime.IsOutrightRequest(s) && !CogniCustosRuntime.IsQuestionForm(s))))
            return true;
        return sentences.SelectMany(s => ClauseBreak.Split(s)).Select(c => c.Trim()).Where(c => c.Length > 0).Skip(1).Any(AsksAssistant);
    }

    private static bool AsksAssistant(string s) => ForMe.IsMatch(s) && CogniCustosRuntime.NamesAction(s);

    /// <summary>Design 56, R7: the sentence asks the assistant to do something for the student ("帮我 …", "please …"), whatever it is.</summary>
    internal static bool AsksForMe(string s) => ForMe.IsMatch(s);

    /// <summary>
    /// Design 36, 5.4: the sentence opens by asking how. FB-09 (12-16 Fable): 怎么还、怎么没、怎么不、怎么又、怎么会、怎么办、怎么样、
    /// 怎么回事 ask why or what now, not how to do it. Coordinator 12-17: 还原 and 办理 are verbs (「怎么还原删掉的任务」), and
    /// 怎么样 only when it stands alone (「怎么样了」「怎么样？」「怎么样，…」); 「怎么样才能…」「怎么样把…」 still ask how.
    /// </summary>
    private static readonly Regex HowOpening = new(
        @"^\s*(?:请问\s*)?(?:(?:要|该)?怎么(?!还(?!原)|没|不|又|会|办(?!理)|样(?=[了啊呀呢吗嘛？?，,。！!\s]|$)|回事)|如何|怎样)"
        + @"|^\s*how (?:do|can|should) i\b|^\s*how to\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 42, 5.4 (12-16): the tasks topic's word. X1 "How do I add a deadline?" named no word of <see cref="AppNoun"/>, so
    /// the intent frame sorted it (3B read it as an add; the built-in model took 8.5 s cold). Only a sentence that opens by
    /// asking how and names no date or time counts it: "有没有截止日期？" asks about the student's own deadlines. "ddl" only as
    /// a whole word ("middle").
    /// </summary>
    private static readonly Regex DeadlineNoun = new(
        @"截止|期限|\b(?:deadlines?|due dates?|ddls?)\b",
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
        // design 36, 5.4: "怎么把图片里的通知加进日历" asks how, though "加进日历" reads as a command; a sentence that opens with a
        // how word and names no date or time is looked up in the guide first ("怎么把明天三点的会加进日历" still goes to the planner)
        // review 12-11: m2, a time is read the way the calendar reads it ("15:00", "8:00", "三点" too); m3, a later sentence that
        // asks outright ("…？帮我加一下", "…? Can you just add it for me") is a request, not a how question
        var timed = ListPoint.Replace(t, " ");
        bool PlainHow() => HowOpening.IsMatch(t) && RelativeDates.Hint(timed, DateTime.Today).Length == 0 && SpokenTimes.Hint(timed).Length == 0
                           && IntentFrame.AllTimes(timed).Count == 0 && !BareHour.IsMatch(timed) && ImageEvents.DatesIn(timed, DateTime.Today).Count == 0
                           && !LaterSentenceAsks(t);
        var howFirst = changing && PlainHow();
        if ((!changing || howFirst) && (IsHowTo(t, out var strong, out var operational) || (DeadlineNoun.IsMatch(t) && PlainHow())))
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

    /// <summary>
    /// Design 22, R7: the route of a sentence the intent frame read. add/task, change and cancel go to the planner's tool loop (P1);
    /// ask to the guide or the chat; chat to the chat with changes held. add/event, pick and supply never come here (the program does them).
    /// </summary>
    public static RouteDecision FromFrame(IntentFrameValue frame, string message, Func<string, IReadOnlyList<GuideHit>> searchGuide, string? model)
    {
        RouteDecision Made(RequestRoute route, string basis, bool lookup, bool hold, bool guidance) =>
            new(route, basis, lookup, hold, guidance) { ClassifierModel = model, FrameAct = frame.Act };
        switch (frame.Act)
        {
            case "ask":
            {
                var guide = searchGuide(message ?? string.Empty);
                if (guide.Count > 0 && guide[0].Score >= GuideThreshold)
                    return Made(RequestRoute.HowTo, "frame-ask", false, true, true) with { Guide = guide };
                return Made(RequestRoute.Chat, "frame-ask", true, true, true);
            }
            case "chat":
                return Made(RequestRoute.Chat, "frame-chat", false, true, false);
            default:
                return Made(RequestRoute.Planner, "frame-change", false, false, false);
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

    /// <summary>
    /// Design 42, R1: the model a turn uses (the first of a fallback chain) is on this computer and under 3 billion parameters:
    /// the built-in model, or a local model whose name shows a size below 3B. A name that shows no size is not small.
    /// </summary>
    public static bool IsSmall(IModelProvider provider) => IsUnder(provider, 3.0);

    /// <summary>The same for another size: on this computer, and the built-in model or a name that shows fewer billions of parameters.</summary>
    public static bool IsUnder(IModelProvider provider, double billions)
    {
        var used = provider is FallbackModelProvider chain ? chain.Primary : provider;
        if (!Is(used)) return false;
        if (used.Id.StartsWith("builtin:", StringComparison.Ordinal)) return true;
        var name = used.Id.Contains(':') ? used.Id[(used.Id.IndexOf(':') + 1)..] : used.Id;
        return EvidencePick.SizeOf(name) is { } size && size < billions;
    }

    /// <summary>The first such reasoning model in the router; availableOnly false skips the availability question.</summary>
    public static IModelProvider? Reasoning(IModelRouter models, bool availableOnly = true) =>
        models.All.FirstOrDefault(p => p.Role == ModelRole.Reasoning && Is(p) && (!availableOnly || p.IsAvailable));
}
