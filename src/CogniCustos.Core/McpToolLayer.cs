using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Text.Json;
using System.Text.Json.Nodes;
using CogniCustos.Contracts;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CogniCustos.Core;

/// <summary>One MCP service as the settings page shows it (design F1, F-A step 6).</summary>
public sealed record McpServiceInfo(
    string Key,
    string Name,
    string Transport,
    bool Connected,
    IReadOnlyList<string> Tools,
    IReadOnlyList<string> Refused)
{
    public int ToolCount => Tools.Count;
}

/// <summary>
/// Design F1 (F-A): the chat loop lists and calls its tools through MCP. The registry's tools are
/// grouped into a few MCP services, each an <see cref="McpServer"/> joined to an <see cref="McpClient"/>
/// by in-memory pipes in this process. No port is opened and no outside MCP service is connected;
/// <see cref="OfflineProblems"/> says so in the self-check. Tools that only propose still only
/// propose: the call reaches the same <see cref="ITool"/> as before. The full <see cref="ToolResult"/>
/// (its Data, e.g. a staged proposal) stays in this process and is handed back by a ticket, because
/// the chat loop needs the object, not its JSON.
/// </summary>
public sealed class McpToolLayer : IAsyncDisposable
{
    /// <summary>The only transport this layer builds.</summary>
    public const string InProcess = "in-process";

    private const string TicketKey = "cc.ticket";

    /// <summary>Step 2: which service each tool belongs to, by the tool name's prefix. Unknown prefixes go to "system".</summary>
    private static readonly (string Key, string[] Prefixes, string Zh, string En)[] Groups =
    [
        ("data", ["task.", "plan.", "schedule.", "proposal."], "数据库和计划", "Database and plan"),
        ("knowledge", ["kb.", "raw.", "doc."], "知识库", "Knowledge base"),
        ("files", ["fs."], "只读文件", "Read-only files"),
        ("sandbox", ["sandbox."], "沙箱", "Sandbox"),
        ("web", ["portal.", "web."], "学校网页（只读）", "School pages (read-only)"),
        ("system", [], "系统", "System"),
    ];

    /// <summary>Step 7: these services offer read tools only; a write tool given to them is refused, not exposed.</summary>
    public static readonly IReadOnlySet<string> ReadOnlyServices = new HashSet<string> { "files", "web" };

    public static string ServiceOf(string toolName)
    {
        foreach (var g in Groups)
            if (g.Prefixes.Any(p => toolName.StartsWith(p, StringComparison.OrdinalIgnoreCase))) return g.Key;
        return "system";
    }

    public static string ServiceName(string key)
    {
        var g = Groups.FirstOrDefault(x => x.Key == key);
        return g.Key is null ? key : PromptLanguage.L(g.Zh, g.En);
    }

    /// <summary>Step 6: anything that is not an in-process service is a problem (the deliberately broken case in the self-check).</summary>
    public static IReadOnlyList<string> OfflineProblems(IEnumerable<McpServiceInfo> services) =>
        services.Where(s => s.Transport != InProcess).Select(s => $"{s.Key}: {s.Transport}").ToList();

    private readonly IToolRegistry _registry;
    private readonly ConcurrentDictionary<string, ToolResult> _results = new();
    private readonly Dictionary<string, McpClient> _byTool = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _refused = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(McpServer Server, McpClient Client, Task Running)> _parts = [];
    private readonly List<McpServiceInfo> _services = [];

    private McpToolLayer(IToolRegistry registry) => _registry = registry;

    public IReadOnlyList<McpServiceInfo> Services => _services;

    /// <summary>Builds the services, connects a client to each and lists its tools (the listing is the proof the service answers).</summary>
    public static async Task<McpToolLayer> StartAsync(IToolRegistry registry, CancellationToken ct = default)
    {
        var layer = new McpToolLayer(registry);
        try
        {
            await layer.BuildAsync(ct).ConfigureAwait(false);
            return layer;
        }
        catch
        {
            await layer.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task BuildAsync(CancellationToken ct)
    {
        var tools = _registry.All.Select(t => (Tool: t, D: t.Describe())).ToList();
        foreach (var g in Groups)
        {
            var mine = tools.Where(t => ServiceOf(t.D.Name) == g.Key).ToList();
            if (mine.Count == 0) continue;
            var refused = ReadOnlyServices.Contains(g.Key)
                ? mine.Where(t => t.D.Kind != ToolKind.Read).Select(t => t.D.Name).ToList()
                : [];
            foreach (var r in refused) _refused.Add(r);
            var offered = mine.Where(t => !refused.Contains(t.D.Name)).ToList();

            var toServer = new Pipe();
            var toClient = new Pipe();
            var options = new McpServerOptions
            {
                ServerInfo = new Implementation { Name = "cognicustos-" + g.Key, Version = "1" },
                ToolCollection = [.. offered.Select(t => (McpServerTool)new RegistryTool(t.Tool, t.D, _results))],
            };
            var server = McpServer.Create(new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream()), options);
            var running = server.RunAsync(CancellationToken.None);
            var client = await McpClient.CreateAsync(
                new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()),
                cancellationToken: ct).ConfigureAwait(false);
            _parts.Add((server, client, running));

            var listed = await client.ListToolsAsync(cancellationToken: ct).ConfigureAwait(false);
            foreach (var t in listed) _byTool[t.Name] = client;
            _services.Add(new McpServiceInfo(g.Key, ServiceName(g.Key), InProcess, true,
                listed.Select(t => t.Name).ToList(), refused));
        }
    }

    /// <summary>Calls a tool through its MCP service. Throws when the layer itself fails (the runtime then falls back to direct calls).</summary>
    public async Task<ToolResult> InvokeAsync(string name, IReadOnlyDictionary<string, string> args, CancellationToken ct = default)
    {
        if (_refused.Contains(name))
            return ToolResult.Fail(PromptLanguage.L($"{name} 是写入工具，只读服务不提供。", $"{name} writes, and a read-only service does not offer it."));
        if (!_byTool.TryGetValue(name, out var client)) return ToolResult.Fail($"unknown tool '{name}'");

        var input = args.ToDictionary(kv => kv.Key, kv => (object?)kv.Value);
        var reply = await client.CallToolAsync(name, input, cancellationToken: ct).ConfigureAwait(false);
        if (reply.Meta?[TicketKey]?.GetValue<string>() is { } ticket && _results.TryRemove(ticket, out var full)) return full;
        var text = string.Concat(reply.Content.OfType<TextContentBlock>().Select(c => c.Text));
        return new ToolResult(reply.IsError != true, text);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var (server, client, running) in _parts)
        {
            try { await client.DisposeAsync().ConfigureAwait(false); } catch { /* closing */ }
            try { await server.DisposeAsync().ConfigureAwait(false); } catch { /* closing */ }
            try { await running.ConfigureAwait(false); } catch { /* closing */ }
        }
        _parts.Clear();
        _results.Clear();
    }

    /// <summary>Step 3: one registry tool as an MCP tool. Arguments arrive as JSON and go to the tool as the strings it always took.</summary>
    private sealed class RegistryTool : McpServerTool
    {
        private readonly ITool _tool;
        private readonly ConcurrentDictionary<string, ToolResult> _results;

        public RegistryTool(ITool tool, ToolDescriptor d, ConcurrentDictionary<string, ToolResult> results)
        {
            _tool = tool;
            _results = results;
            ProtocolTool = new Tool
            {
                Name = d.Name,
                Description = d.Description,
                InputSchema = SchemaOf(d),
                Annotations = new ToolAnnotations { ReadOnlyHint = d.Kind == ToolKind.Read, OpenWorldHint = d.Name.Equals("cloud.ask", StringComparison.OrdinalIgnoreCase) },
            };
        }

        public override Tool ProtocolTool { get; }

        public override IReadOnlyList<object> Metadata { get; } = [];

        public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
        {
            var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (request.Params?.Arguments is { } given)
                foreach (var (k, v) in given)
                    args[k] = v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.GetRawText();

            ToolResult result;
            try
            {
                result = await _tool.InvokeAsync(args, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                result = ToolResult.Fail($"{ProtocolTool.Name} threw: {ex.Message}");
            }

            var ticket = Guid.NewGuid().ToString("N");
            _results[ticket] = result;
            return new CallToolResult
            {
                Content = [new TextContentBlock { Text = result.Content }],
                IsError = !result.Ok,
                Meta = new JsonObject { [TicketKey] = ticket },
            };
        }

        private static JsonElement SchemaOf(ToolDescriptor d)
        {
            var props = new JsonObject();
            foreach (var p in d.Parameters)
                props[p.Name] = new JsonObject { ["type"] = "string", ["description"] = p.Description };
            var schema = new JsonObject { ["type"] = "object", ["properties"] = props };
            var required = d.Parameters.Where(p => p.Required).Select(p => (JsonNode?)JsonValue.Create(p.Name)).ToArray();
            if (required.Length > 0) schema["required"] = new JsonArray(required);
            return JsonSerializer.SerializeToElement(schema);
        }
    }
}
