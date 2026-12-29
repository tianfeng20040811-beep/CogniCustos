using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-24 ruling: a review key point in another language than its explanation is asked for once more, then left out.</summary>
internal static partial class Program
{
    private const string StackEnglish = "A stack keeps the newest item on top, so the last item pushed is the first one popped.";

    private static async Task KeyPointLanguageChecksAsync()
    {
        await Check("lecture: a key point in the wrong language is asked for once more, then left out", async () =>
        {
            async Task<(string? Point, List<string> Asked)> Ask(string question, string answer, params string[] replies)
            {
                var asked = new List<string>();
                var router = new ModelRouter();
                router.Add(new KeyPointReplies(replies, asked));
                return (await new DocLecture(router).KeyPointAsync(question, answer), asked);
            }

            var right = await Ask("What is a stack?", StackEnglish, "The last item pushed is popped first.", "never asked");
            var second = await Ask("What is a stack?", StackEnglish, "栈是后进先出的结构。", "The last item pushed is popped first.");
            var never = await Ask("What is a stack?", StackEnglish, "栈是后进先出的结构。", "栈：后进先出。");
            var chinese = await Ask("栈是什么？", "栈是后进先出的：最后放进去的元素最先拿出来。", "Items come out in the reverse order of arrival.", "后进先出。");
            // asked in Chinese for an English explanation: the second try names English, not "the language of the question"
            var translated = await Ask("翻成英文", StackEnglish, "栈是后进先出的结构。", "The last item pushed is popped first.");
            Console.WriteLine($"      right '{right.Point}' ({right.Asked.Count}), second '{second.Point}' ({second.Asked.Count}), never '{never.Point}' ({never.Asked.Count}), "
                              + $"chinese '{chinese.Point}' ({chinese.Asked.Count}), translated '{translated.Point}'");
            return right is { Point: "The last item pushed is popped first.", Asked.Count: 1 }
                   && second is { Point: "The last item pushed is popped first.", Asked.Count: 2 } && second.Asked[1].Contains("answer in English")
                   && !second.Asked[1].Contains("(Write the key point in English.)")
                   && never is { Point: null, Asked.Count: 2 }
                   && chinese is { Point: "后进先出。", Asked.Count: 2 } && chinese.Asked[1].Contains("这一次整段用简体中文")
                   && translated.Point == "The last item pushed is popped first." && translated.Asked[1].Contains("answer in English");
        });
    }

    private sealed class KeyPointReplies(string[] replies, List<string> asked) : IModelProvider
    {
        public string Id => "local:keypoint";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            asked.Add(user);
            return Task.FromResult(replies[Math.Min(asked.Count, replies.Length) - 1]);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
