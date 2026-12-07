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
    }
}
