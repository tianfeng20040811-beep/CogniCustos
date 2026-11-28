using System.Text;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

public sealed class ToolRegistry : IToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ITool> All => _tools.Values.ToList();

    public void Register(ITool tool)
    {
        var d = tool.Describe();
        _tools[d.Name] = tool;
    }

    public ITool? Find(string name) => _tools.TryGetValue(name, out var t) ? t : null;

    /// <summary>
    /// The tool list in the chat prompt (and the /tools answer). Not written as calls on purpose:
    /// small local models copied "task.add(title, due?, level?)" into their replies instead of the
    /// JSON object the protocol asks for (measured 2026-11-28 with qwen2.5:3b).
    /// </summary>
    public string DescribeForPrompt()
    {
        var sb = new StringBuilder();
        foreach (var t in _tools.Values)
        {
            var d = t.Describe();
            var args = d.Parameters.Count == 0
                ? PromptLanguage.L("无", "none")
                : string.Join(PromptLanguage.L("、", ", "), d.Parameters.Select(p => p.Required ? p.Name + PromptLanguage.L("（必填）", " (required)") : p.Name));
            var kind = d.Kind == ToolKind.Read ? PromptLanguage.L("只读", "read") : PromptLanguage.L("写入", "write");
            sb.AppendLine($"- {d.Name}｜{PromptLanguage.L("参数：", "args: ")}{args}｜{kind}｜{d.Description}");
        }
        return sb.ToString().TrimEnd();
    }

    public async Task<ToolResult> InvokeAsync(string name, IReadOnlyDictionary<string, string> args, CancellationToken ct = default)
    {
        var tool = Find(name);
        if (tool is null) return ToolResult.Fail($"unknown tool '{name}'");
        try
        {
            return await tool.InvokeAsync(args, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ToolResult.Fail($"{name} threw: {ex.Message}");
        }
    }
}
