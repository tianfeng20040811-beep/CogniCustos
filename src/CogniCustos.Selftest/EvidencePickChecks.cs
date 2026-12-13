using System.Diagnostics;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-11 ruling (10:14) on design 27: the second look-up by sentence number, with a made-up model.</summary>
internal static partial class Program
{
    /// <summary>The first call gets the first reply (the JSON look-up); each later call the next one, the last repeated.</summary>
    private sealed class PickModel(string[] replies, TimeSpan? laterDelay = null) : IModelProvider
    {
        public int Calls { get; private set; }
        public List<string> Users { get; } = [];
        public string Id { get; init; } = "ollama:qwen2.5:7b";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Calls++;
            Users.Add(user);
            if (Calls > 1 && laterDelay is { } wait) await Task.Delay(wait, ct);
            return replies[Math.Min(Calls - 1, replies.Length - 1)];
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private const string PickPage =
        "Stacks\nA stack is a last-in, first-out (LIFO) data structure. Push adds an item to the top; pop removes the top item.\n" +
        "Peek returns the top item without removing it. The call stack keeps one frame for every function that has not yet re-\n" +
        "turned, which is why very deep recursion can run out of memory.";

    private static string EmptyFirst(int n) =>
        "{\"evidence\":[" + string.Join(",", Enumerable.Range(1, n).Select(i => $"{{\"i\":{i},\"quote\":\"\"}}")) + "]}";

    private static async Task EvidencePickChecks()
    {
        var lecture = new DocLecture(new ModelRouter());
        var limit = TimeSpan.FromSeconds(15);

        await Check("evidence pick: on for Ollama 3b and up and names without a size, off for the built-in model and under 3b (12-11 ruling, 10:42)", () =>
        {
            var ok = !EvidencePick.AppliesTo("builtin:qwen2.5-1.5b-instruct-q4_k_m") && !EvidencePick.AppliesTo("ollama:qwen2.5:1.5b")
                     && EvidencePick.AppliesTo("ollama:qwen2.5:3b") && EvidencePick.AppliesTo("ollama:qwen2.5:7b")
                     && EvidencePick.AppliesTo("ollama:qwen2.5:7b-instruct-q4_K_M") && EvidencePick.AppliesTo("ollama:mistral")
                     && EvidencePick.AppliesTo("ollama:llama3.2") && !EvidencePick.AppliesTo("ollama:gemma2:2b") && EvidencePick.AppliesTo("ollama:phi3:3.8b")
                     && !EvidencePick.AppliesTo("") && EvidencePick.SizeOf("qwen2.5:1.5b") == 1.5 && EvidencePick.SizeOf("qwen2.5") is null;
            return Task.FromResult(ok);
        });

        await Check("evidence pick: the built-in model is not asked again; the result is the first look-up's (12-11 ruling, 10:42)", async () =>
        {
            var model = new PickModel([EmptyFirst(1), "4"]) { Id = "builtin:qwen2.5-1.5b-instruct-q4_k_m" };
            var run = await lecture.EvidenceAsync(2, ["Popping takes away whatever sits at the top."], PickPage, "", model, limit);
            return model.Calls == 1 && run.Points[0].State == EvidenceState.NotFound;
        });

        await Check("evidence pick: the reply's number is read; 「无」, none, 0 and out of range give nothing (12-11 ruling)", () =>
        {
            var ok = EvidencePick.ParsePick("3", 6) == 3 && EvidencePick.ParsePick("编号：2", 6) == 2 && EvidencePick.ParsePick(" Sentence 4.", 6) == 4 && EvidencePick.ParsePick("S5", 6) == 5
                     && EvidencePick.ParsePick("无", 6) is null && EvidencePick.ParsePick("None", 6) is null && EvidencePick.ParsePick("0", 6) is null
                     && EvidencePick.ParsePick("9", 6) is null && EvidencePick.ParsePick("无，第 3 句也不行", 6) is null
                     && EvidencePick.ParsePick("", 6) is null && EvidencePick.ParsePick("没有能支持的句子", 6) is null;
            return Task.FromResult(ok);
        });

        await Check("evidence pick (12-14 ruling): an apostrophe s before a number is not a label; s4 in lower case still is", () =>
        {
            var ok = EvidencePick.ParsePick("There's 1 matching sentence: S4", 6) == 4
                     && EvidencePick.ParsePick("The page's 2nd line, [S5]", 6) == 5
                     && EvidencePick.ParsePick("The page’s 2nd line, [S5]", 6) == 5
                     && EvidencePick.ParsePick("s4", 6) == 4;
            return Task.FromResult(ok);
        });

        await Check("evidence pick: the page's sentences: ; and . cut, a wrapped line joins, the heading stays (12-11 ruling)", () =>
        {
            var s = EvidencePick.Sentences(PickPage);
            var ok = s.Count == 6 && s[0] == "Stacks" && s[2] == "Push adds an item to the top;" && s[3] == "pop removes the top item."
                     && s[5].StartsWith("The call stack", StringComparison.Ordinal) && s[5].EndsWith("out of memory.", StringComparison.Ordinal)
                     && s.All(x => ReaderEvidence.Verify(x, PickPage, ""));
            return Task.FromResult(ok);
        });

        await Check("evidence pick: a reworded point gets the numbered sentence word for word; a point not on the page answered 「无」 stays empty", async () =>
        {
            var model = new PickModel([EmptyFirst(2), "4", "无"]);
            var run = await lecture.EvidenceAsync(2, ["Popping takes away whatever sits at the top.", "Hash tables find a value in constant time."],
                PickPage, "", model, limit);
            return model.Calls == 3 && run.Points[0].State == EvidenceState.Found && run.Points[0].Quote == "pop removes the top item."
                   && run.Points[1].State == EvidenceState.NotFound && run.Points[1].Quote.Length == 0
                   && model.Users[1].Contains("[S4] pop removes the top item.", StringComparison.Ordinal);
        });

        await Check("evidence pick: a number out of range leaves the point empty; a Chinese point over an English page is not asked again", async () =>
        {
            var model = new PickModel([EmptyFirst(2), "17"]);
            var run = await lecture.EvidenceAsync(2, ["Binary search trees keep smaller keys on the left.", "栈是后进先出的结构，最后放进去的最先拿出来"],
                PickPage, "", model, limit);
            return model.Calls == 2 && run.Points.All(p => p.State == EvidenceState.NotFound);
        });

        await Check("evidence pick: at most 4 points are asked again; a copied sentence is still found without the model", async () =>
        {
            var model = new PickModel([EmptyFirst(5), "无"]);
            var points = new[] { "Peek returns the top item without removing it.", "One thing.", "Two things here.", "Three more words.", "Four of them now.", "Five is the last." };
            var run = await lecture.EvidenceAsync(2, points, PickPage, "", model, limit);
            return model.Calls == 1 + EvidencePick.MaxPoints && run.Points[0].State == EvidenceState.Found;
        });

        await Check("evidence pick: the S label wins over an earlier number; a reply with two bare numbers picks nothing (review m4)", () =>
        {
            var ok = EvidencePick.ParsePick("第2页的S5", 6) == 5 && EvidencePick.ParsePick("Page 2, [S3]", 6) == 3
                     && EvidencePick.ParsePick("Sentence 3 does not fit; none", 6) is null
                     && EvidencePick.ParsePick("2 and 4", 6) is null && EvidencePick.ParsePick("none of them, not S2", 6) is null;
            return Task.FromResult(ok);
        });

        await Check("evidence pick: small model sizes in other spellings are read, so the second look-up stays off (review m7)", () =>
        {
            var ok = !EvidencePick.AppliesTo("ollama:gemma3n:e2b") && !EvidencePick.AppliesTo("ollama:smollm2:360m") && !EvidencePick.AppliesTo("ollama:smollm:135m")
                     && EvidencePick.SizeOf("gemma3n:e4b") == 4 && EvidencePick.SizeOf("smollm2:360m") == 0.36
                     && EvidencePick.AppliesTo("ollama:qwen2.5:7b") && EvidencePick.AppliesTo("cloud:deepseek-chat");
            return Task.FromResult(ok);
        });

        await Check("evidence pick: cancelled during the second look-up, the first look-up's found point is kept (review m5)", async () =>
        {
            var model = new PickModel([EmptyFirst(2), "4"], TimeSpan.FromSeconds(5));
            using var cts = new CancellationTokenSource();
            cts.CancelAfter(TimeSpan.FromSeconds(1));
            var run = await lecture.EvidenceAsync(2, ["Peek returns the top item without removing it.", "Popping takes away whatever sits at the top."],
                PickPage, "", model, limit, cts.Token);
            return run.Points[0].State == EvidenceState.Found && run.Points[1].State == EvidenceState.NotFound;
        });

        await Check("evidence pick: the second look-up stops after 8 s and the points stay empty", async () =>
        {
            var model = new PickModel([EmptyFirst(2), "2"], TimeSpan.FromSeconds(20));
            var clock = Stopwatch.StartNew();
            var run = await lecture.EvidenceAsync(2, ["The newest item leaves first.", "Popping takes the top item."], PickPage, "", model, limit);
            return clock.Elapsed < TimeSpan.FromSeconds(11) && run.Points.All(p => p.State == EvidenceState.NotFound);
        });
    }
}
