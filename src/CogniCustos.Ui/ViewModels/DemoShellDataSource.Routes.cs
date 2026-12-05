using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 05 in the demo: three sample guide topics, routes on the two sample records, clearing in memory.</summary>
public sealed partial class DemoShellDataSource
{
    private static readonly string[] DemoGuideIds = ["add-schedule", "confirm", "ai-notes"];

    private bool _requestsCleared;

    public IReadOnlyList<GuideTopicInfo> GuideTopics() =>
        DemoGuideIds.Select((id, i) => new GuideTopicInfo(id, Localizer.Get($"Demo.Guide.T{i + 1}.Title"))).ToList();

    public GuideTopicText? GuideTopic(string id)
    {
        var i = Array.IndexOf(DemoGuideIds, id);
        return i < 0 ? null
            : new GuideTopicText(id, Localizer.Get($"Demo.Guide.T{i + 1}.Title"), Localizer.Get($"Demo.Guide.T{i + 1}.Body").Replace("\n", "\n"));
    }

    public int SandboxRequestCount() => _requestsCleared ? 0 : 2;

    public (int Removed, string? Failure) SandboxClearRequests()
    {
        var removed = SandboxRequestCount();
        _requestsCleared = true;
        return (removed, null);
    }
}
