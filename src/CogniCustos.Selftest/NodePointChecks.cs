using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 33, 7.1 item 1: the key points of a mind-map node, with a made-up model.</summary>
internal static partial class Program
{
    private sealed class NodeModel(string reply, TimeSpan? delay = null) : IModelProvider
    {
        public int Calls { get; private set; }
        public string LastUser { get; private set; } = string.Empty;
        public string Id => "builtin:node";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Calls++;
            LastUser = user;
            if (delay is { } wait) await Task.Delay(wait, ct);
            return reply;
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private const string NodePage =
        "A stack keeps items in order. Push adds an item to the top. Pop removes the top item. The newest item leaves first.";

    private static async Task NodePointChecks()
    {
        var lecture = new DocLecture(new ModelRouter());
        var limit = TimeSpan.FromSeconds(15);

        await Check("node points: 3 points, one quote not on the page: 2 with a source first, 1 without (design 33, R15)", async () =>
        {
            var model = new NodeModel("{\"points\":[{\"text\":\"新元素放在顶上\",\"quote\":\"Push adds an item to the top.\"}," +
                                      "{\"text\":\"栈有大小上限\",\"quote\":\"A stack has a fixed size.\"}," +
                                      "{\"text\":\"最新的先出去\",\"quote\":\"The newest item leaves first.\"}]}");
            var run = await lecture.NodePointsAsync("ABC123_L3.pdf", 2, "Stacks › Push", NodePage, "", model, limit);
            return run.Status == NodePointsStatus.Ok && run.Points.Count == 3 && run.Points.Count(p => p.Found) == 2
                   && run.Points[2] is { Found: false, Text: "栈有大小上限" } && run.Calls == 1;
        });

        await Check("node points: 6 points keep 4; an empty array is K4; no text means no call (design 33, R13/R14)", async () =>
        {
            var six = new NodeModel("{\"points\":[" + string.Join(",", Enumerable.Range(1, 6).Select(i => $"{{\"text\":\"要点{i}\",\"quote\":\"\"}}")) + "]}");
            var many = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", six, limit);
            var none = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", new NodeModel("{\"points\":[]}"), limit);
            var blank = new NodeModel("{\"points\":[{\"text\":\"x\",\"quote\":\"\"}]}");
            var noText = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", "", "", blank, limit);
            return many.Points.Count == 4 && none.Status == NodePointsStatus.Empty && noText.Status == NodePointsStatus.Empty && blank.Calls == 0;
        });

        await Check("node points: a model taking 20 s stops at the limit (design 33, R17)", async () =>
        {
            var slow = new NodeModel("{\"points\":[]}", TimeSpan.FromSeconds(20));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var run = await lecture.NodePointsAsync("a.pdf", 2, "Stacks", NodePage, "", slow, TimeSpan.FromMilliseconds(300));
            return run.Status == NodePointsStatus.TimedOut && watch.Elapsed < TimeSpan.FromSeconds(5);
        });

        await Check("node points: the prompt names only this node's path, not the other nodes (design 33, 7.1)", async () =>
        {
            var model = new NodeModel("{\"points\":[]}");
            await lecture.NodePointsAsync("a.pdf", 2, "Stacks › Push", NodePage, "", model, limit);
            return model.LastUser.Contains("Stacks › Push", StringComparison.Ordinal) && !model.LastUser.Contains("Queue", StringComparison.Ordinal)
                   && model.LastUser.Contains("Push adds an item", StringComparison.Ordinal);
        });
    }
}
