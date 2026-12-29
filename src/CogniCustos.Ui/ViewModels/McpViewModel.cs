using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One MCP service as the settings page lists it (design F1, F-A step 6).</summary>
public sealed record McpServiceRow(string Name, int ToolCount, bool InProcess, bool Connected, IReadOnlyList<string> Tools);

/// <summary>The tool layer's state: whether calls go through MCP, why not if they stopped, and its services.</summary>
public sealed record McpInfo(bool Supported, bool On, string? Fault, IReadOnlyList<McpServiceRow> Services)
{
    public static McpInfo Unsupported { get; } = new(false, false, null, []);
}

/// <summary>
/// Design F1: the MCP layer is invisible in use, so the privacy section lists its services, their tool
/// counts and whether each is connected, with the switch back to direct calls. Reading the state can start
/// the services, so it runs off the UI thread.
/// </summary>
public sealed class McpViewModel : ObservableObject
{
    private Func<Task<McpInfo>>? _read;
    private Func<bool, string?>? _write;
    private McpInfo _info = McpInfo.Unsupported;
    private string _message = string.Empty;

    public void Attach(Func<Task<McpInfo>> read, Func<bool, string?> write)
    {
        _read = read;
        _write = write;
    }

    public bool Show => _info.Supported;

    /// <summary>The tick: clicking saves at once.</summary>
    public bool On
    {
        get => _info.On;
        set
        {
            if (value == _info.On || _write is null) return;
            var failure = _write(value);
            if (failure is not null)
            {
                Message = failure;
                OnPropertyChanged(nameof(On));
                return;
            }
            Message = string.Empty;
            Apply(_info with { On = value, Fault = null, Services = value ? _info.Services : [] });
            _ = ReadAsync();
        }
    }

    public string State => !_info.On
        ? Localizer.Get("Mcp.Off")
        : _info.Fault is { Length: > 0 } fault
            ? string.Format(Localizer.Get("Mcp.Fault"), fault)
            : _info.Services.Count == 0
                ? Localizer.Get("Mcp.Starting")
                : string.Format(Localizer.Get("Mcp.On"), _info.Services.Count, _info.Services.Sum(s => s.ToolCount));

    /// <summary>"数据库和计划 · 9 个工具 · 进程内 · 已连接", one line per service.</summary>
    public IReadOnlyList<string> Rows => _info.On
        ? _info.Services.Select(s => string.Format(Localizer.Get("Mcp.Row"), s.Name, s.ToolCount,
            Localizer.Get(s.InProcess ? "Mcp.InProcess" : "Mcp.Network"),
            Localizer.Get(s.Connected ? "Mcp.Connected" : "Mcp.NotConnected"))).ToList()
        : [];

    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    public void Apply(McpInfo info)
    {
        _info = info;
        OnPropertyChanged(nameof(Show));
        OnPropertyChanged(nameof(On));
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(Rows));
    }

    public async Task ReadAsync()
    {
        if (_read is null) return;
        try
        {
            Apply(await _read().ConfigureAwait(true));
        }
        catch (Exception)
        {
            // the list keeps its last state
        }
    }

    /// <summary>The words follow the language switch.</summary>
    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid() => Message = string.Empty;

    public void Relocalize()
    {
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(Rows));
    }
}
