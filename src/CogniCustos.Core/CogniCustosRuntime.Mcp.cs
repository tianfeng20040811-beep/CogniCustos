using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design F1 (F-A, step 4): every tool call from the chat loop and the slash commands goes through
/// the in-process MCP services. The switch (settings UseMcp) turns it off; if the MCP layer itself
/// fails, the runtime logs it, remembers the fault and calls the tools directly from then on.
/// Parsing, date handling and duplicate-call handling in the chat loop are unchanged.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private McpToolLayer? _mcp;
    private readonly SemaphoreSlim _mcpGate = new(1, 1);
    private string? _mcpFault;

    /// <summary>The settings switch: on unless the student turned it off.</summary>
    public bool McpOn => SettingsStore.Load(SettingsPath).UseMcp != false;

    /// <summary>Why calls fell back to direct ones this run; null when MCP is working (or off).</summary>
    public string? McpFault => _mcpFault;

    /// <summary>The services for the settings page; starts them if needed. Empty when the switch is off or they failed.</summary>
    public async Task<IReadOnlyList<McpServiceInfo>> McpServicesAsync(CancellationToken ct = default) =>
        (await EnsureMcpAsync(ct).ConfigureAwait(false))?.Services ?? [];

    /// <summary>The settings switch. Turning it on again also clears a remembered fault.</summary>
    public void SetMcp(bool on)
    {
        var settings = SettingsStore.Load(SettingsPath);
        SettingsStore.Save(SettingsPath, settings with { UseMcp = on });
        _mcpFault = null;
        if (!on) DropMcp();
        Log?.Invoke($"mcp {(on ? "on" : "off (direct calls)")}");
    }

    private async Task<McpToolLayer?> EnsureMcpAsync(CancellationToken ct)
    {
        if (_mcpFault is not null || !McpOn) return null;
        if (_mcp is { } ready) return ready;
        await _mcpGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_mcp is null && _mcpFault is null)
            {
                _mcp = await McpToolLayer.StartAsync(_registry, ct).ConfigureAwait(false);
                Log?.Invoke($"mcp: {_mcp.Services.Count} services, {_mcp.Services.Sum(s => s.ToolCount)} tools, {McpToolLayer.InProcess}");
            }
            return _mcp;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _mcpFault = ex.Message;
            Log?.Invoke($"mcp could not start, direct calls from now: {ex.Message}");
            return null;
        }
        finally
        {
            _mcpGate.Release();
        }
    }

    /// <summary>
    /// FB-32 (Fable 12-16, design 21 X8), for the self-test only: stands in for the MCP layer's call, so a layer that breaks after
    /// its tool already ran can be played. Null (always, outside the self-test): the real layer.
    /// </summary>
    public Func<string, IReadOnlyDictionary<string, string>, CancellationToken, Task<ToolResult>>? McpCallForTests { get; set; }

    /// <summary>One tool call: through MCP when on and working, otherwise straight to the registry.</summary>
    public async Task<ToolResult> CallToolAsync(string name, IReadOnlyDictionary<string, string> args, CancellationToken ct = default)
    {
        var layer = await EnsureMcpAsync(ct).ConfigureAwait(false);
        if (layer is not null)
        {
            // design 21, X8: what this call may already have staged, so a failing layer never makes it run twice
            var proposalsBefore = Gate.All().Count;
            try
            {
                return await (McpCallForTests is { } played ? played(name, args, ct) : layer.InvokeAsync(name, args, ct)).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // the layer broke, not the tool (a tool's own error comes back as a failed result)
                _mcpFault = ex.Message;
                DropMcp();
                Log?.Invoke($"mcp failed, direct calls from now: {ex.Message}");
                if (Gate.All().Count > proposalsBefore)
                {
                    Log?.Invoke($"mcp: {name} had already staged a proposal; not called a second time");
                    return ToolResult.Ok0(PromptLanguage.L("这一步已经放进待确认，没有再做一次。", "This step is already waiting under To confirm; it was not done a second time."));
                }
            }
        }
        return await _registry.InvokeAsync(name, args, ct).ConfigureAwait(false);
    }

    private void DropMcp()
    {
        var old = _mcp;
        _mcp = null;
        if (old is not null) _ = old.DisposeAsync().AsTask();
    }
}
