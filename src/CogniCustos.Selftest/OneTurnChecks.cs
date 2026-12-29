using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-23: questions sent one after the other are answered one after the other (CogniCustosRuntime.OneTurn.cs).</summary>
internal static partial class Program
{
    /// <summary>Answers each frame call with the next frame once the test lets it go; counts how many calls were open at the same time.</summary>
    private sealed class HeldFrameModel(params string[] frames) : IConstrainedModelProvider
    {
        private int _next;
        private int _open;
        public int MostAtOnce { get; private set; }
        public int Started { get; private set; }
        public SemaphoreSlim LetGo { get; } = new(0);
        public string Id => "builtin:held-frames";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult("好的。");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public async Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (!output.KeepPrefix) return """{"about_app": false}""";
            var frame = _next < frames.Length ? frames[_next++] : J("chat");
            Started++;
            MostAtOnce = Math.Max(MostAtOnce, Interlocked.Increment(ref _open));
            try { await LetGo.WaitAsync(ct).ConfigureAwait(false); }
            finally { Interlocked.Decrement(ref _open); }
            return frame;
        }
    }

    private static async Task OneTurnChecks()
    {
        async Task<bool> With(string name, Func<CogniCustosRuntime, HeldFrameModel, List<string>, Task> body, params string[] frames)
        {
            var own = Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                var model = new HeldFrameModel(frames);
                rt.AddModel(model);
                rt.FormFirst = false;   // the turns are told apart by the held model
                var problems = new List<string>();
                await body(rt, model, problems);
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        }

        static async Task<bool> Until(Func<bool> done)
        {
            for (var i = 0; i < 400 && !done(); i++) await Task.Delay(10);
            return done();
        }

        await Check("one turn at a time (12-23): two things sent one after the other each give their own one card, and the second is asked only when the first has ended", () =>
            With("one-turn", async (rt, model, problems) =>
            {
                var first = Task.Run(() => rt.ChatReplyAsync("帮我设一个周五下午三点的小组会"));
                if (!await Until(() => model.Started == 1)) problems.Add("the first question was not asked");
                var second = Task.Run(() => rt.ChatReplyAsync("明天晚上8点提醒我交作业"));
                await Task.Delay(300);
                if (model.Started != 1 || second.IsCompleted) problems.Add($"the second ran beside the first (model calls {model.Started})");
                model.LetGo.Release(4);
                var (a, b) = (await first, await second);
                Console.WriteLine($"      first cards {a.Cards?.Count.ToString() ?? "null"}, second cards {b.Cards?.Count.ToString() ?? "null"}, at most {model.MostAtOnce} model call at once");
                if (a.Cards is not [var one] || b.Cards is not [var two] || one == two) problems.Add("the two answers do not show one card each");
                if (model.MostAtOnce != 1) problems.Add($"{model.MostAtOnce} model calls at once");
            }, J("add", date: "周五", time: "下午三点", title: "小组会"), J("add", date: "明天", time: "晚上8点", title: "交作业")));

        await Check("one turn at a time (12-23): a question waiting for its turn can be stopped; the next one is still answered", () =>
            With("one-turn-stop", async (rt, model, problems) =>
            {
                var first = Task.Run(() => rt.ChatReplyAsync("帮我设一个周五下午三点的小组会"));
                await Until(() => model.Started == 1);
                using var stop = new CancellationTokenSource();
                var waiting = Task.Run(() => rt.ChatReplyAsync("明天晚上8点提醒我交作业", stop.Token));
                await Task.Delay(100);
                stop.Cancel();
                if (!await Until(() => waiting.IsCompleted) || !waiting.IsCanceled) problems.Add($"the waiting question did not stop ({waiting.Status})");
                model.LetGo.Release(4);
                await first;
                var third = rt.ChatReplyAsync("周六上午10点跑步");
                if (await Task.WhenAny(third, Task.Delay(8000)) != third) problems.Add("nothing is answered after a stop");
                if (rt.Gate.Pending().Count != 2) problems.Add($"{rt.Gate.Pending().Count} waiting, not 2: the stopped one was done, or another was not");
            }, J("add", date: "周五", time: "下午三点", title: "小组会"), J("add", date: "周六", time: "上午10点", title: "跑步")));

        await Check("one turn at a time (12-23): New conversation pressed while a question is answered: that question is not remembered in the new one", () =>
            With("one-turn-new", async (rt, model, problems) =>
            {
                // small talk, because an answer that only puts an entry under To confirm is not remembered anyway
                var old = Task.Run(() => rt.ChatReplyAsync("今天有点累"));
                if (!await Until(() => model.Started == 1)) problems.Add("the first question was not asked");
                rt.ResetConversation();
                model.LetGo.Release(4);
                await old;
                if (rt.LastRememberedAnswerForTests().Length > 0) problems.Add("the old answer is in the new conversation: " + rt.LastRememberedAnswerForTests());
                await rt.ChatReplyAsync("晚饭吃什么好呢");
                if (rt.LastRememberedAnswerForTests().Length == 0) problems.Add("the new conversation remembers nothing");
            }, J("chat"), J("chat")));
    }
}
