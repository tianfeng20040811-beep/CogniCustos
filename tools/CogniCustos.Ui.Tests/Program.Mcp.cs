using Avalonia.Controls;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design F1: the privacy section lists the MCP services and has the switch back to direct calls.</summary>
internal static partial class Program
{
    private static void McpTests()
    {
        Test("settings_privacy_lists_the_mcp_services_and_switches_them", (vm, w) =>
        {
            var on = true;
            var writes = new List<bool>();
            McpInfo Read() => on
                ? new McpInfo(true, true, null,
                [
                    new McpServiceRow("数据库和计划", 9, true, true, ["task.list"]),
                    new McpServiceRow("知识库", 5, true, true, ["kb.search"]),
                ])
                : new McpInfo(true, false, null, []);
            vm.Settings.Mcp.Attach(() => Task.FromResult(Read()), value => { writes.Add(value); on = value; return null; });
            vm.OpenSettingsSection("Section.Privacy");
            Pump();
            var mcp = vm.Settings.Mcp;
            Check(Find<StackPanel>(w, "McpBlock").IsEffectivelyVisible, "the MCP block is not shown");
            Check(mcp.Rows.Count == 2 && mcp.Rows[0].Contains("9") && mcp.Rows[0].Contains(Localizer.Get("Mcp.InProcess"))
                && mcp.Rows[0].Contains(Localizer.Get("Mcp.Connected")), "the rows do not name the tool count, transport and state");
            Check(mcp.State == string.Format(Localizer.Get("Mcp.On"), 2, 14), "the state line does not count services and tools");
            mcp.On = false;
            Pump();
            Check(writes.SequenceEqual([false]) && mcp.Rows.Count == 0 && mcp.State == Localizer.Get("Mcp.Off"), "turning it off did not save or clear the list");
            mcp.Apply(new McpInfo(true, true, "pipe closed", []));
            Check(mcp.State == string.Format(Localizer.Get("Mcp.Fault"), "pipe closed"), "a fault is not said");
        });
    }
}
