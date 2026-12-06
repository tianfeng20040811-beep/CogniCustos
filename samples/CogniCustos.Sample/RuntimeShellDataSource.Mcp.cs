using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design F1: the settings page's MCP list and switch, read from the runtime.</summary>
public sealed partial class RuntimeShellDataSource
{
    public McpInfo McpState()
    {
        var on = _rt.McpOn;
        var services = on ? _rt.McpServicesAsync().GetAwaiter().GetResult() : [];
        return new McpInfo(true, on, _rt.McpFault,
            services.Select(s => new McpServiceRow(McpToolLayer.ServiceName(s.Key), s.ToolCount, s.Transport == McpToolLayer.InProcess, s.Connected, s.Tools)).ToList());
    }

    public string? SetMcp(bool on)
    {
        _rt.SetMcp(on);
        return null;
    }
}
