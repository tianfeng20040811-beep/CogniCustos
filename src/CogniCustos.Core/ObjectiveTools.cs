using System.Text;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Tools that complete proposal objectives 2, 3 and 7:
///   fs.read          read-only file access (the AI may read, never write)
///   doc.search       answers from the application's own documentation and source
///   sensitive.check  what the local gatekeeper thinks about a piece of text
///   cloud.ask        the only path to a cloud model, always gated
///   audit.recent     what has been attempted off-device, including refusals
/// </summary>
public static class ObjectiveTools
{
    /// <summary>
    /// The path is the folder itself or inside it. A bare prefix test would also accept a
    /// neighbour whose name only starts the same way ("C:\app-old" for "C:\app").
    /// </summary>
    public static bool IsInside(string path, string folder)
    {
        var p = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var f = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return p.Equals(f, StringComparison.OrdinalIgnoreCase)
               || p.StartsWith(f + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public static IEnumerable<ITool> Create(
        ISelfDocs selfDocs,
        ISensitiveContentChecker checker,
        Func<CloudGateway?> cloudAccessor,
        IOutboundAudit audit,
        SelfDocsLayout layout,
        IReadOnlyList<string> closedRoots)
    {
        var readRoot = layout.Base;
        yield return new DelegateTool(
            new ToolDescriptor("fs.read", "Read a text file. Read-only and confined to the program's own guide, source and README, never the data or settings folders (settings, keys and the student's data are reached through their own tools); the AI can read code and documents but cannot write anything.",
                new[] { new ToolParameter("path", "string", "Absolute path, or a path relative to the application root", true) },
                ToolKind.Read),
            (args, ct) =>
            {
                args.TryGetValue("path", out var raw);
                if (string.IsNullOrWhiteSpace(raw)) return Task.FromResult(ToolResult.Fail("path is required"));

                var full = Path.IsPathRooted(raw) ? Path.GetFullPath(raw) : Path.GetFullPath(Path.Combine(readRoot, raw));
                // only the program's own guide, source and README (design 05, U3); not the folder it sits in
                var allowed = layout.ReadRoots.Any(r => IsInside(full, r))
                              || (layout.Readme is { } readme && string.Equals(Path.GetFullPath(readme), full, StringComparison.OrdinalIgnoreCase));
                if (!allowed)
                    return Task.FromResult(ToolResult.Fail(PromptLanguage.L($"拒绝：只能读程序里的使用说明、源码和 README（{readRoot}）",
                        $"Refused: only the program's own guide, source and README can be read ({readRoot})")));
                // The data folder holds the cloud key (state/settings.json), mail app passwords
                // (state/secrets.json) and the student's data; the AI reaches data through tools,
                // never as files (found 11-29: both files were readable here).
                if (closedRoots.Any(c => IsInside(full, c)))
                    return Task.FromResult(ToolResult.Fail(PromptLanguage.L(
                        "拒绝：这是程序的数据文件夹（里面有设置、密钥和学生的数据），只能通过对应的工具读取。",
                        "Refused: this is the application's data folder (settings, keys and the student's data); it is read only through its own tools.")));
                if (!File.Exists(full)) return Task.FromResult(ToolResult.Fail($"no such file: {full}"));

                var info = new FileInfo(full);
                if (info.Length > 512 * 1024) return Task.FromResult(ToolResult.Fail(PromptLanguage.L($"文件过大（{info.Length} 字节），上限 512 KB",
                    $"File too large ({info.Length} bytes); the limit is 512 KB")));

                try
                {
                    var text = File.ReadAllText(full, Encoding.UTF8);
                    return Task.FromResult(ToolResult.Ok0(text.Length > 20000
                        ? text[..20000] + PromptLanguage.L("\n…（已截断）", "\n… (truncated)")
                        : text, full));
                }
                catch (Exception ex)
                {
                    return Task.FromResult(ToolResult.Fail(PromptLanguage.L("读取失败：", "Read failed: ") + ex.Message));
                }
            });

        yield return new DelegateTool(
            new ToolDescriptor("doc.search", "Search this application's own user guide, README and source code to explain how to use it and how it works.",
                new[] { new ToolParameter("query", "string", "What to look up", true) },
                ToolKind.Read),
            (args, _) =>
            {
                args.TryGetValue("query", out var query);
                if (string.IsNullOrWhiteSpace(query)) return Task.FromResult(ToolResult.Fail("query is required"));
                var hits = selfDocs.Search(query!, 5);
                if (hits.Count == 0) return Task.FromResult(ToolResult.Ok0("(no match in the application's own docs)"));
                var text = string.Join("\n\n", hits.Select(h => $"[{h.Source}] score={h.Score:0.00}\n{h.Snippet}"));
                return Task.FromResult(ToolResult.Ok0(text, hits));
            });

        yield return new DelegateTool(
            new ToolDescriptor("sensitive.check", "Run the local sensitive-content gatekeeper over a piece of text, without sending it anywhere.",
                new[] { new ToolParameter("text", "string", "Text to check", true) },
                ToolKind.Read),
            async (args, ct) =>
            {
                args.TryGetValue("text", out var text);
                if (string.IsNullOrWhiteSpace(text)) return ToolResult.Fail("text is required");
                var r = await checker.CheckAsync(text!, ct).ConfigureAwait(false);
                // design 05, F16: say truthfully whether the local model looked
                if (!r.Flagged) return ToolResult.Ok0(r.ModelLooked
                    ? PromptLanguage.L("未发现敏感内容（规则检查；本机模型也看过）", "Nothing sensitive found (rule check; the local model also looked)")
                    : PromptLanguage.L("未发现敏感内容（规则检查；本机模型没有看）", "Nothing sensitive found (rule check; the local model did not look)"));
                var sb = new StringBuilder(PromptLanguage.L("发现可能敏感的内容：\n", "Possibly sensitive content found:\n"));
                foreach (var reason in r.Reasons) sb.AppendLine("  - " + reason);
                sb.AppendLine(PromptLanguage.L("\n打码预览：\n", "\nMasked preview:\n") + r.RedactedPreview);
                return ToolResult.Ok0(sb.ToString(), r);
            });

        yield return new DelegateTool(
            new ToolDescriptor("cloud.ask", "Send a question to the configured cloud model. The local gatekeeper runs first; flagged text goes out only if the user agrees in the confirmation dialog.",
                new[]
                {
                    new ToolParameter("text", "string", "What to ask", true),
                },
                ToolKind.Write),
            async (args, ct) =>
            {
                var cloud = cloudAccessor();
                if (cloud is null) return ToolResult.Fail(PromptLanguage.L("未配置云端模型（设置里填 OpenAI 兼容端点）。",
                    "No cloud model is configured (enter an OpenAI-compatible endpoint in Settings)."));
                args.TryGetValue("text", out var text);
                if (string.IsNullOrWhiteSpace(text)) return ToolResult.Fail("text is required");
                // an "allowFlagged" argument is ignored: only the user's answer in the dialog releases flagged text
                // 12-19 (English cards): the cloud answers in the language of this turn's answer, not always in Chinese
                var result = await cloud.SendAsync(PromptLanguage.A("你是家用学习助手，用中文简洁回答。",
                    "You are a study assistant at home. Answer briefly in English."), text!, ct).ConfigureAwait(false);
                if (!result.Sent) return ToolResult.Fail(result.Refusal ?? PromptLanguage.A("未发送", "Not sent"));
                return ToolResult.Ok0(result.Reply, result);
            });

        yield return new DelegateTool(
            new ToolDescriptor("audit.recent", "Show recent outbound attempts: what was sent, what was refused, and why.",
                new[] { new ToolParameter("count", "int", "How many records (default 10)") },
                ToolKind.Read),
            (args, _) =>
            {
                var n = args.TryGetValue("count", out var c) && int.TryParse(c, out var k) ? k : 10;
                var rows = audit.Recent(n);
                if (rows.Count == 0) return Task.FromResult(ToolResult.Ok0("(no outbound attempts recorded)"));
                var text = string.Join("\n", rows.Select(r =>
                    $"{r.At:MM-dd HH:mm:ss}  {r.Decision,-14} {r.Length,6} chars  {r.Provider}" +
                    (r.Reasons.Count > 0 ? "  [" + string.Join("; ", r.Reasons.Take(2)) + "]" : "")));
                return Task.FromResult(ToolResult.Ok0(text, rows));
            });
    }
}
