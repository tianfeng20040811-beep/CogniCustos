using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

internal static partial class SelfCheck
{
    /// <summary>A local model that always says the same.</summary>
    private sealed class OneAnswer(string reply) : IModelProvider
    {
        public string Id => "builtin:one-answer";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult(reply);
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>
    /// 12-23: a box on a scanned page that was only read as a box (the page itself never was). What is written from it is looked up in
    /// those words: the evidence finds a sentence that is there and not one that is not, and a node of the map gets its points.
    /// </summary>
    private static bool BoxOnPictureLookedUp(string folder)
    {
        const string there = "参与者是系统外部的角色。";
        var pdf = Path.Combine(folder, "ABC123_one_page_scan.pdf");
        BuildPicturePdf(pdf, 1);
        var runtime = CogniCustosRuntime.Create(Path.Combine(folder, "home-box"));
        runtime.ClassifyByModel = false;
        var off = new OllamaOff();
        (runtime.Vision, runtime.Ocr) = (off, new BuiltInPageReader(PictureWords));
        runtime.AddModel(new OneAnswer("{\"points\":[{\"text\":\"参与者在系统外面\",\"quote\":\"" + there + "\"}]}"));
        var reader = new RuntimeReaderService(runtime, off);
        if (reader.Open(pdf) is not null) return false;
        SpinWait.SpinUntil(() => reader.CanReadPictures, 3000);
        var ran = reader.RunActionAsync(1, 0.1, 0.1, 0.8, 0.5, ReaderActionIds.Explain).GetAwaiter().GetResult();
        var noPageText = reader.PageText(1).Length == 0;
        var found = reader.EvidenceAsync(1, 0.1, 0.1, 0.8, 0.5, [there, "参与者一定是人。"], "builtin:one-answer", false, TimeSpan.FromSeconds(10))
            .GetAwaiter().GetResult();
        var node = reader.NodePointsAsync(new ReaderNodeRequest(1, string.Empty, "用例图 › 参与者", false, "builtin:one-answer", (0.1, 0.1, 0.8, 0.5)),
            TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        reader.Close();
        var evidenceOk = found is { PictureText: true } && found.Points[0].State == ReaderEvidenceStates.Found && found.Points[1].State != ReaderEvidenceStates.Found;
        var nodeOk = node is { Status: ReaderNodeStatuses.Ok } && node.Points is [{ Found: true }];
        Console.WriteLine($"box      : a box on a scanned page: action {ran.Status}, page text empty {noPageText}, evidence {found?.Outcome} "
                          + $"[{string.Join(",", found?.Points.Select(p => p.State) ?? [])}], node {node?.Status} found {node?.Points.Count(p => p.Found)}, ok {ran.IsOk && noPageText && evidenceOk && nodeOk}");
        return ran.IsOk && noPageText && evidenceOk && nodeOk;
    }
}
