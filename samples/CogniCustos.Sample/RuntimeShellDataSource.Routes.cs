using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;
using UiGuideRef = CogniCustos.Ui.ViewModels.GuideRef;

namespace CogniCustos.Sample;

/// <summary>The bridge for design 05: routes as codes, the guide in the interface language, request records.</summary>
public sealed partial class RuntimeShellDataSource
{
    /// <summary>Only codes and numbers cross; the interface words them.</summary>
    internal static AnswerRoute? RouteOf(RouteTrace? trace) => trace is null
        ? null
        : new AnswerRoute(trace.Kind, trace.Did, trace.Count, trace.Guide.Select(g => new UiGuideRef(g.Id, g.Title)).ToList(),
            trace.Basis, trace.ClassifierModel, trace.Check, trace.CheckMs);

    /// <summary>The stamp of a stored route: the same words as under the answer.</summary>
    private AnswerStamp? StampOfRoute(RouteTrace trace) =>
        trace.ByProgram ? new AnswerStamp("program", string.Empty, false)
        : trace.ServedBy is "standby" ? new AnswerStamp("none", string.Empty, false)
        : trace.ServedBy is { } id ? StampOf(id) with { FellBack = trace.FellBack }
        : null;

    /// <summary>"ms" gives the Malay pages, and the English one where there is none.</summary>
    private static string GuideLanguage() =>
        CogniCustos.Ui.Localization.Localizer.Current is var shown && shown.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh" : shown == CogniCustos.Ui.Localization.Localizer.Malay ? "ms" : "en";

    public IReadOnlyList<GuideTopicInfo> GuideTopics() =>
        _rt.Manual.Topics(GuideLanguage()).Select(t => new GuideTopicInfo(t.Id, t.Title)).ToList();

    public GuideTopicText? GuideTopic(string id) =>
        _rt.Manual.Topic(id, GuideLanguage()) is { } t ? new GuideTopicText(t.Id, t.Title, t.Body) { About = t.About, Where = t.Where } : null;

    public OutboundCheckInfo OutboundModelCheck()
    {
        var (on, chosen, model, available) = _rt.ModelCheckState();
        var cloud = _rt.CloudModels.IsConfigured && _rt.CloudModels.Enabled;
        return new OutboundCheckInfo(true, on, chosen, model, available, cloud, SensitiveContentChecker.ScreenChars);
    }

    public string? SetOutboundModelCheck(bool on)
    {
        var (ok, message) = _rt.SetModelCheck(on);
        return ok ? null : message;
    }

    public int SandboxRequestCount() => Store?.RequestCount() ?? 0;

    public (int Removed, string? Failure) SandboxClearRequests()
    {
        if (Store is null) return (0, CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Clear.Unsupported"));
        try
        {
            return (_rt.ClearRequestRecords(), null);
        }
        catch (Exception ex)
        {
            return (0, PlainErrors.Say(ex));
        }
    }

    private SandboxRequest RequestRow(StoredRequest r)
    {
        var route = RouteTrace.FromJson(r.Route);
        // design 50, C1: an answer cleared with the text it came from says so in the interface's language
        return new SandboxRequest(r.At.LocalDateTime, r.Question, r.Model, r.Retrieved.Select(ImagePageText.ShownWithin).ToList(), r.Proposals.Select(SandboxStore.AnswerShown).ToList(),
            ImagePageText.ShownWithin(SandboxStore.AnswerShown(r.Answer)), r.AnswerId, r.Verified)
        {
            Wrong = r.Wrong,
            Group = r.Group,
            Route = RouteOf(route),
            Stamp = route is null ? null : StampOfRoute(route),
        };
    }
}
