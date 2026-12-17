using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design F1 (F-A, step 6): the tools go through in-process MCP services, never a network transport.</summary>
internal static partial class Program
{
    private sealed class WriteProbeTool : ITool
    {
        public ToolDescriptor Describe() => new("fs.write", "probe: a write tool in the read-only files service", [], ToolKind.Write);
        public Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default) =>
            Task.FromResult(ToolResult.Ok0("written"));
    }

    /// <summary>12-17: says the clock of the turn it runs in (<see cref="TurnClock"/>, carried with the call like the turn's words).</summary>
    private sealed class ClockProbeTool : ITool
    {
        public ToolDescriptor Describe() => new("probe.clock", "probe: the turn's clock as the tool sees it", [], ToolKind.Read);
        public Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default) =>
            Task.FromResult(ToolResult.Ok0(TurnClock.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>12-17: waits until its call is cancelled.</summary>
    private sealed class SlowProbeTool : ITool
    {
        public ToolDescriptor Describe() => new("probe.slow", "probe: waits until cancelled", [], ToolKind.Read);
        public async Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return ToolResult.Ok0("waited");
        }
    }

    /// <summary>12-17: a tool that throws.</summary>
    private sealed class ThrowProbeTool : ITool
    {
        public ToolDescriptor Describe() => new("probe.throw", "probe: throws", [], ToolKind.Read);
        public Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default) =>
            throw new InvalidOperationException("probe");
    }

    /// <summary>12-17: the turn's ChatTurn and outbound focus as a tool sees them.</summary>
    private sealed record TurnSeen(ChatTurn? Turn, OutboundFocus? Focus);

    /// <summary>12-17: what the turn that runs it looks like from inside a tool: its words (22a S4 holds a date and time to them), the adds
    /// it refuses (C1), its clock, its answer language, its ChatTurn and its outbound focus (what the check before sending reads).</summary>
    private sealed class TurnProbeTool : ITool
    {
        public ToolDescriptor Describe() => new("probe.turn", "probe: the turn's state as the tool sees it", [], ToolKind.Read);
        public Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default)
        {
            var (date, start, end) = TurnWords.Hold("2027-01-01", "08:00", "09:00");
            var clock = TurnClock.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var text = $"words {date} {start}-{end}; refused {TurnWords.AddsRefusedFor ?? "none"}; clock {clock}; answer {PromptLanguage.AnswerCode}; focus {OutboundFocus.Current?.Text ?? "none"}";
            return Task.FromResult(ToolResult.Ok0(text, new TurnSeen(ChatTurn.Current, OutboundFocus.Current)));
        }
    }

    private static async Task McpChecksAsync()
    {
        await Check("mcp (F1): every tool is listed and called through an in-process MCP service", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mcp-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var services = await runtime.McpServicesAsync();
                var listed = services.Sum(s => s.ToolCount);
                var registered = runtime.Tools.All.Count;
                var problems = McpToolLayer.OfflineProblems(services);
                var add = await runtime.CallToolAsync("task.add", new Dictionary<string, string> { ["title"] = "MCP probe essay" });
                var list = await runtime.CallToolAsync("task.list", new Dictionary<string, string>());
                var now = await runtime.CallToolAsync("time.now", new Dictionary<string, string>());
                var unknown = await runtime.CallToolAsync("no.such", new Dictionary<string, string>());
                Console.WriteLine($"      services: {string.Join(", ", services.Select(s => $"{s.Key}={s.ToolCount}/{s.Transport}"))}");
                Console.WriteLine($"      listed {listed} of {registered}; offline problems: {problems.Count}; fault: {runtime.McpFault ?? "none"}");
                Console.WriteLine($"      task.add staged a proposal: {add.Data is Proposal}; task.list ok: {list.Ok}; time.now ok: {now.Ok}; unknown fails: {!unknown.Ok}");
                return services.Count >= 4 && listed == registered && problems.Count == 0 && runtime.McpFault is null
                    && add.Ok && add.Data is Proposal && list.Ok && now.Ok && !unknown.Ok
                    && services.All(s => s.Transport == McpToolLayer.InProcess && s.Connected);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        // FB-32 (Fable 12-16): design 21, X8. A layer that breaks after its tool staged a proposal does not make the tool run a
        // second time; a layer that breaks before doing anything leaves the direct call to do it, once
        await Check("mcp (FB-32, design 21 X8): the MCP layer stages a proposal and then breaks: the direct call stages no second one, also when its card would differ; broken before the tool ran: the direct call stages it once", async () =>
        {
            var homes = Enumerable.Range(0, 3).Select(i => Path.Combine(AppContext.BaseDirectory, $"mcpx8{i}-" + Guid.NewGuid().ToString("N")[..6])).ToArray();
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("en");
                const string already = "This step is already waiting under To confirm; it was not done a second time.";
                var add = new Dictionary<string, string> { ["title"] = "X8 probe essay" };

                // 1. the tool ran inside the service and staged its card, then the layer broke
                var after = CogniCustosRuntime.Create(homes[0]);
                after.McpCallForTests = async (name, args, ct) =>
                {
                    await after.Tools.InvokeAsync(name, args, ct);
                    throw new IOException("scripted: the MCP layer broke after the tool ran");
                };
                var first = await after.CallToolAsync("task.add", add);
                var waitingAfter = after.Gate.Pending().Count;
                var fault = after.McpFault;
                // the layer is off now: the next call goes straight to the registry, the stand-in is never asked again
                var next = await after.CallToolAsync("task.add", new Dictionary<string, string> { ["title"] = "X8 next essay" });
                var waitingNext = after.Gate.Pending().Count;

                // 2. the same, but the card staged in the service is not the one a direct call would stage, so the tool's own
                //    "an identical card is already waiting" cannot hold the second one back: only this guard does
                var differs = CogniCustosRuntime.Create(homes[1]);
                differs.McpCallForTests = async (name, args, ct) =>
                {
                    await differs.Tools.InvokeAsync(name, new Dictionary<string, string>(args) { ["title"] = args["title"] + " (in the service)" }, ct);
                    throw new IOException("scripted: the MCP layer broke after the tool ran");
                };
                var second = await differs.CallToolAsync("task.add", add);
                var waitingDiffers = differs.Gate.Pending().Count;

                // 3. the layer broke before the tool ran: the direct call stages the card, once
                var before = CogniCustosRuntime.Create(homes[2]);
                before.McpCallForTests = (_, _, _) => throw new IOException("scripted: the MCP layer broke before the tool ran");
                var direct = await before.CallToolAsync("task.add", add);
                var waitingDirect = before.Gate.Pending().Count;

                Console.WriteLine($"      same card: '{first.Content}' waiting {waitingAfter}, fault '{fault}', next ok {next.Ok} waiting {waitingNext}");
                Console.WriteLine($"      other card: '{second.Content}' waiting {waitingDiffers}; broke before: ok {direct.Ok} proposal {direct.Data is Proposal} waiting {waitingDirect}");
                return first.Ok && first.Content == already && waitingAfter == 1 && fault is not null
                       && next.Ok && next.Data is Proposal && waitingNext == 2
                       && second.Ok && second.Content == already && waitingDiffers == 1
                       && direct.Ok && direct.Data is Proposal && waitingDirect == 1;
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                foreach (var h in homes)
                {
                    try { Directory.Delete(h, true); } catch { }
                }
            }
        });

        await Check("mcp (F1): a service on another transport is reported; settings name no outside MCP service", () =>
        {
            var broken = new[]
            {
                new McpServiceInfo("data", "data", McpToolLayer.InProcess, true, ["task.list"], []),
                new McpServiceInfo("knowledge", "knowledge", "http://127.0.0.1:3001", true, ["kb.search"], []),
            };
            var problems = McpToolLayer.OfflineProblems(broken);
            var mcpSettings = typeof(AppSettings).GetProperties().Where(p => p.Name.Contains("Mcp", StringComparison.OrdinalIgnoreCase)).Select(p => p.Name).ToList();
            Console.WriteLine($"      problems: {string.Join("; ", problems)}; MCP settings: {string.Join(", ", mcpSettings)}");
            return Task.FromResult(problems.Count == 1 && problems[0].StartsWith("knowledge") && mcpSettings.SequenceEqual(["UseMcp"]));
        });

        await Check("mcp (F1): the switch calls tools directly; a read-only service refuses a write tool", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mcp-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                runtime.SetMcp(false);
                var off = await runtime.McpServicesAsync();
                var direct = await runtime.CallToolAsync("time.now", new Dictionary<string, string>());
                runtime.SetMcp(true);
                var on = await runtime.McpServicesAsync();

                var registry = new ToolRegistry();
                registry.Register(new WriteProbeTool());
                await using var layer = await McpToolLayer.StartAsync(registry);
                var files = layer.Services.SingleOrDefault(s => s.Key == "files");
                var write = await layer.InvokeAsync("fs.write", new Dictionary<string, string>());
                Console.WriteLine($"      off: {off.Count} services, direct ok {direct.Ok}; on again: {on.Count}; files offers {files?.ToolCount}, refused {string.Join(",", files?.Refused ?? [])}; write: {write.Ok}");
                return off.Count == 0 && direct.Ok && on.Count > 0 && files is { ToolCount: 0 } && files.Refused.Contains("fs.write") && !write.Ok;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("mcp turn (12-17): a tool called through MCP runs in the turn that calls it, not the one that started the services; a call that brings no turn sees none, two at once each see their own; no context is kept once a call returns, fails or is cancelled", async () =>
        {
            var registry = new ToolRegistry();
            registry.Register(new ClockProbeTool());
            registry.Register(new SlowProbeTool());
            registry.Register(new ThrowProbeTool());
            McpToolLayer layer;
            using (TurnClock.Use(new DateTime(2030, 1, 1))) layer = await McpToolLayer.StartAsync(registry);
            string inTurn, outside, bare;
            string[] both;
            var cancelled = false;
            bool failed;
            int held;
            await using (layer)
            {
                async Task<string> At(DateTime? day)
                {
                    using (day is { } d ? TurnClock.Use(d) : null)
                        return (await layer.InvokeAsync("probe.clock", new Dictionary<string, string>())).Content;
                }

                inTurn = await At(new DateTime(2031, 2, 2));
                outside = await At(null);
                both = await Task.WhenAll(At(new DateTime(2032, 3, 3)), At(new DateTime(2033, 4, 4)));
                // a caller with no context to bring (flow suppressed): the tool still runs, in no turn
                Task<ToolResult> pending;
                using (ExecutionContext.SuppressFlow()) pending = layer.InvokeAsync("probe.clock", new Dictionary<string, string>());
                bare = (await pending).Content;
                using (var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300)))
                {
                    try { await layer.InvokeAsync("probe.slow", new Dictionary<string, string>(), cancel.Token); }
                    catch (OperationCanceledException) { cancelled = true; }
                }

                failed = !(await layer.InvokeAsync("probe.throw", new Dictionary<string, string>())).Ok;
                held = layer.CallersHeld;
            }

            var today = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Console.WriteLine($"      started in 2030-01-01; called in 2031-02-02: {inTurn}; in no turn: {outside}; with no context: {bare} (today {today}); two at once: {string.Join(", ", both)}");
            Console.WriteLine($"      cancelled call stopped: {cancelled}; throwing tool failed: {failed}; contexts still held: {held}");
            return inTurn == "2031-02-02" && outside == today && bare == today && both is ["2032-03-03", "2033-04-04"]
                   && cancelled && failed && held == 0;
        });

        await Check("mcp turn (12-17): each state of the second turn, read by a tool it calls through MCP, is its own: its words (22a S4), the adds it refuses (C1), its clock, its answer language, its ChatTurn and its outbound focus (the check before sending)", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mcpstate-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                runtime.Tools.Register(new TurnProbeTool());
                var today = new DateTime(2026, 12, 10);
                async Task<ToolResult> Turn(string words, string refused, DateTime clock, string answer, ChatTurn turn, string typed)
                {
                    using var said = TurnWords.Enter(words, today);
                    TurnWords.RefuseAdds(refused);
                    using var day = TurnClock.Use(clock);
                    using var language = PromptLanguage.AnswerIn(answer);
                    using var entered = ChatTurn.Enter(turn);
                    using var focus = OutboundFocus.Enter(typed);
                    return await runtime.CallToolAsync("probe.turn", new Dictionary<string, string>());
                }

                var turn1 = new ChatTurn();
                var turn2 = new ChatTurn();
                // the first turn's call starts the services
                var first = await Turn("3 月 2 日下午三点的测验", "旧的那条", new DateTime(2030, 1, 1), "zh", turn1, "the first turn's words");
                var second = await Turn("Add a group meeting on 3 March at 10 am", "复习", new DateTime(2031, 2, 2), "en", turn2, "the second turn's words");
                var seen = second.Data as TurnSeen;
                Console.WriteLine($"      mcp on {runtime.McpOn}, fault {runtime.McpFault ?? "none"}");
                Console.WriteLine($"      first : {first.Content}; its ChatTurn {ReferenceEquals((first.Data as TurnSeen)?.Turn, turn1)}");
                Console.WriteLine($"      second: {second.Content}; its ChatTurn {ReferenceEquals(seen?.Turn, turn2)}, its focus object {seen?.Focus is { Text: "the second turn's words" }}");
                return runtime.McpOn && runtime.McpFault is null
                       && first.Content == "words 2027-03-02 15:00-16:00; refused 旧的那条; clock 2030-01-01; answer zh; focus the first turn's words"
                       && second.Content == "words 2027-03-03 10:00-11:00; refused 复习; clock 2031-02-02; answer en; focus the second turn's words"
                       && ReferenceEquals(seen?.Turn, turn2) && seen?.Focus is { Text: "the second turn's words" };
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        // 12-17: the planner's tool loop over two turns, the first turn's tool call starting the services
        async Task<bool> TwoTurns(string ui, string first, string firstTool, string second, string secondTool, string[] cardsWanted, string t23)
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mcpturn-" + Guid.NewGuid().ToString("N")[..6]);
            var was = PromptLanguage.Code;
            PromptLanguage.Set(ui);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                runtime.ClassifyByModel = false; // the planner's tool loop is under test, not the intent frame
                runtime.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                runtime.AddModel(new ScriptedChatProvider(firstTool, """{"action":"answer","text":"OK."}""", secondTool, """{"action":"answer","text":"OK."}"""));
                var one = await runtime.ChatReplyAsync(first);
                var two = await runtime.ChatReplyAsync(second);
                var cards = runtime.Gate.Pending().Select(p => p.Title).OrderBy(t => t, StringComparer.Ordinal).ToList();
                var notes = string.Join(" | ", two.Notes);
                Console.WriteLine($"      mcp on {runtime.McpOn}, fault {runtime.McpFault ?? "none"}; waiting: {string.Join(" ; ", cards)}");
                Console.WriteLine($"      second turn's notes: {notes}");
                return runtime.McpOn && runtime.McpFault is null && cards.SequenceEqual(cardsWanted)
                       && notes.Contains(t23) && !string.Join(" | ", one.Notes).Contains(t23);
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        }

        await Check("mcp turn (12-17): Chinese, two turns: after a turn whose tool call started the services, the next turn's card follows its own words (22a S4) and its T23 note reaches that answer", () => TwoTurns(
            "zh",
            "帮我安排 3 月 2 日下午三点的测验",
            """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-02","start":"15:00","end":"16:00","title":"测验"}}""",
            "3 月 3 日上午十点加个小组会",
            // the model writes the wrong day; the student said 3 月 3 日 上午十点
            """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-04","start":"10:00","end":"11:00","title":"小组会"}}""",
            ["Block 2027-03-02 15:00-16:00: 测验", "Block 2027-03-03 10:00-11:00: 小组会"],
            "日期按你说的「3 月 3 日」"));

        await Check("mcp turn (12-17): English, two turns: after a turn whose tool call started the services, the next turn's card follows its own words (22a S4) and its T23 note reaches that answer", () => TwoTurns(
            "en",
            "Add a quiz on 2 March at 3 pm",
            """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-02","start":"15:00","end":"16:00","title":"quiz"}}""",
            "Add a group meeting on 3 March at 10 am",
            """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-04","start":"10:00","end":"11:00","title":"group meeting"}}""",
            ["Block 2027-03-02 15:00-16:00: quiz", "Block 2027-03-03 10:00-11:00: group meeting"],
            "The date follows your words \"3 March\""));

        await Check("raw turn (12-17): the background summary queue belongs to no turn: started inside one turn, it reads no turn's clock or ChatTurn, for that turn's text or for what a later turn saves while it runs", async () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "rawturn-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var store = new SqliteRawStore(Path.Combine(dir, "state"));
                store.BackgroundSummaries = true;
                using var hold = new ManualResetEventSlim(false);
                var seen = new System.Collections.Concurrent.ConcurrentQueue<string>();
                store.Summarizer = text =>
                {
                    var day = TurnClock.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                    seen.Enqueue(day + "/" + (ChatTurn.Current is null ? "no turn" : "a turn"));
                    // the first summary waits, so the second text is queued behind it for the same worker
                    if (text.Contains("first", StringComparison.Ordinal)) hold.Wait(TimeSpan.FromSeconds(10));
                    return "summary of " + text[..Math.Min(12, text.Length)];
                };
                var updated = 0;
                using var both = new CountdownEvent(2);
                store.SummaryUpdated += _ => { if (Interlocked.Increment(ref updated) <= 2) both.Signal(); };
                using (TurnClock.Use(new DateTime(2030, 1, 1)))
                using (ChatTurn.Enter(new ChatTurn()))
                    store.Put("note", "turn one", "the first text, saved in turn one", "one");
                using (TurnClock.Use(new DateTime(2031, 2, 2)))
                using (ChatTurn.Enter(new ChatTurn()))
                    store.Put("note", "turn two", "the second text, saved in turn two", "two");
                hold.Set();
                var done = await Task.Run(() => both.Wait(TimeSpan.FromSeconds(20)));
                var today = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                Console.WriteLine($"      summaries done {done}; the summariser saw: {string.Join(", ", seen)} (today {today})");
                return done && seen.Count == 2 && seen.All(s => s == today + "/no turn");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(dir, true); } catch { }
            }
        });
    }
}
