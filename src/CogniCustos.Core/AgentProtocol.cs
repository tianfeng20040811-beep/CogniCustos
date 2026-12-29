using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// The wire protocol between the reasoning model and the tool registry. The canonical form is one
/// JSON object. A reply that is neither that object nor a call written out in front (see
/// <see cref="ParseCallSyntax"/>) is shown verbatim instead of being guessed at.
/// </summary>
public static class AgentProtocol
{
    public enum Kind { ToolCall, Answer }

    public sealed record Call(Kind Kind, string ToolName, IReadOnlyDictionary<string, string> Args, string Text);

    /// <param name="isKnownTool">Only a registered tool name is taken as a call.</param>
    /// <param name="parametersOf">The tool's declared parameters; needed to read a call written as text.</param>
    public static Call? Parse(string raw, Func<string, bool>? isKnownTool = null,
        Func<string, IReadOnlyList<ToolParameter>?>? parametersOf = null)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var json = ExtractJsonObject(raw);
        var parsed = json is null ? null : ParseJson(json, isKnownTool);
        return parsed ?? ParseCallSyntax(raw, isKnownTool, parametersOf) ?? ScriptedAnswer(raw) ?? RecoverAnswer(raw);
    }

    // ---------- the protocol written out as a script ----------

    private static readonly Regex AnswerObject = new(@"\{\s*""action""\s*:\s*""answer""", RegexOptions.CultureInvariant);

    private static readonly Regex ScriptMarker = new(@"最终回答|[Ff]inal answer|调用工具|""action""\s*:\s*""tool""",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// qwen2.5:3b, asked a follow-up (11-29), wrote "- 调用工具：{broken call}" and then
    /// "- 最终回答：{answer}". The last answer object is the reply; the broken call is not run.
    /// </summary>
    private static Call? ScriptedAnswer(string raw)
    {
        var last = AnswerObject.Matches(raw).LastOrDefault();
        if (last is null || !ScriptMarker.IsMatch(raw[..last.Index])) return null;
        var json = ExtractJsonObject(raw[last.Index..]);
        var call = json is null ? null : ParseJson(json, null);
        return call?.Kind == Kind.Answer ? call : RecoverAnswer(raw[last.Index..]);
    }

    // ---------- an answer object that does not parse ----------

    /// <summary>The reply opens as an answer object: {"action":"answer","text":" (or just {"text":").</summary>
    private static readonly Regex AnswerHead = new(
        @"\A\s*(?:```[A-Za-z]*\s*)?\{\s*(?:""action""\s*:\s*""answer""\s*,\s*)?""(?:text|answer)""\s*:\s*""",
        RegexOptions.CultureInvariant);

    /// <summary>What closes it, when it was not cut off.</summary>
    private static readonly Regex AnswerTail = new(
        @"""\s*(?:,\s*""action""\s*:\s*""answer""\s*)?\}?\s*(?:```)?\s*\z", RegexOptions.CultureInvariant);

    private static readonly Regex JsonEscape = new(@"\\(u[0-9a-fA-F]{4}|.)", RegexOptions.CultureInvariant);

    /// <summary>
    /// Small models leave the quotes inside "text" unescaped (measured 11-29 with qwen2.5:3b listing
    /// steps), or the reply is cut off, and the object does not parse; the panel then showed the raw
    /// object with literal "\n". The text is taken out of such an object. Only answers are recovered:
    /// a broken tool call stays text, so nothing is ever run from a reply that does not parse.
    /// </summary>
    private static Call? RecoverAnswer(string raw)
    {
        var head = AnswerHead.Match(raw);
        if (!head.Success) return null;
        var body = raw[head.Length..];
        var tail = AnswerTail.Match(body);
        if (tail.Success) body = body[..tail.Index];
        var text = JsonEscape.Replace(KeepCommands(body), m => m.Groups[1].Value switch
        {
            "n" => "\n",
            "t" => "\t",
            "r" => "\r",
            "\"" => "\"",
            "\\" => "\\",
            "/" => "/",
            var u when u.Length == 5 => ((char)Convert.ToInt32(u[1..], 16)).ToString(),
            var other => "\\" + other,
        });
        return new Call(Kind.Answer, "", new Dictionary<string, string>(), text);
    }

    /// <summary>
    /// A call in the canonical form. The runtime shows the model its earlier calls this way, so the
    /// examples in front of the model are the form it has to answer in.
    /// </summary>
    public static string Format(Call call)
    {
        var args = new JsonObject();
        foreach (var (key, value) in call.Args) args[key] = value;
        var obj = new JsonObject { ["action"] = "tool", ["tool"] = call.ToolName, ["args"] = args };
        return obj.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static Call? ParseJson(string json, Func<string, bool>? isKnownTool)
    {
        try
        {
            var node = ParseLastWins(json);
            if (node is not JsonObject obj) return null;
            var action = obj["action"]?.GetValue<string>()?.Trim();
            var toolField = obj["tool"]?.GetValue<string>()?.Trim();

            // Tolerate the shapes small models actually emit:
            //   {"action":"tool","tool":"task.add","args":{...}}   canonical
            //   {"tool":"task.add","args":{...}}                    no action
            //   {"action":"task.add","args":{...}}                  tool name in action
            //   {"action":"answer","text":"..."} / {"text":"..."}   final answer
            var toolName =
                !string.IsNullOrWhiteSpace(toolField) ? toolField
                : (!string.IsNullOrEmpty(action) && !action.Equals("tool", StringComparison.OrdinalIgnoreCase)
                    && !action.Equals("answer", StringComparison.OrdinalIgnoreCase)
                    && isKnownTool?.Invoke(action) == true) ? action
                : null;

            if (toolName is not null)
                return new Call(Kind.ToolCall, toolName, ReadArgs(obj), "");

            if (string.Equals(action, "answer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(action, "text", StringComparison.OrdinalIgnoreCase)
                || obj["text"] is not null)
                return new Call(Kind.Answer, "", new Dictionary<string, string>(), obj["text"]?.ToString() ?? obj["answer"]?.ToString() ?? "");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }

        return null;
    }

    // ---------- a call written out as text ----------

    /// <summary>The reply starts with a tool name and "(": "[tool] task.add(", "```task.add(" or "task.add(".</summary>
    private static readonly Regex CallHead = new(
        @"\A\s*(?:`{1,3}[A-Za-z]*\s*)?(?:\[[^\]\r\n]{1,16}\]\s*)?(?<name>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_\-]+)+)\s*\(",
        RegexOptions.CultureInvariant);

    /// <summary>The reply is a tool name followed by its arguments: "schedule.add : {…}" (qwen2.5:1.5b, 11-29).</summary>
    private static readonly Regex CallObjectHead = new(
        @"\A\s*(?:`{1,3}[A-Za-z]*\s*)?(?:\[[^\]\r\n]{1,16}\]\s*)?(?<name>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_\-]+)+)\s*[:：]?\s*(?=\{)",
        RegexOptions.CultureInvariant);

    private static readonly Regex NamedArg = new(@"\A(?<key>[A-Za-z_][A-Za-z0-9_]*)\s*[=:：]\s*(?<value>.*)\z",
        RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly Regex DateValue = new(@"\A\d{4}-\d{2}-\d{2}(?:[ T]\d{1,2}:\d{2})?\z", RegexOptions.CultureInvariant);
    private static readonly Regex TimeValue = new(@"\A\d{1,2}:\d{2}\z", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> LevelWords = new(StringComparer.OrdinalIgnoreCase) { "long", "mid", "short" };
    private static readonly HashSet<string> ShapedNames = new(StringComparer.OrdinalIgnoreCase) { "level", "due", "date", "start", "end" };

    /// <summary>
    /// Small local models copy a call out of the prompt instead of writing the JSON object (measured
    /// 2026-11-28 with qwen2.5:3b): <c>[tool] task.add("复习 SDLC","short")</c>,
    /// <c>plan.add({"title":"…"})</c>, <c>task.add() {"title":"…"}</c>, <c>plan.add(title=…, level=long)</c>.
    /// Read as a call only when the reply opens with a registered tool and every argument finds a
    /// declared parameter: a named one by its name, a positional one by its shape (a date goes to
    /// due or date, a time to start then end, long/mid/short to level, anything else to the next
    /// ordinary parameter such as title). Anything else stays text. A call still goes through the
    /// tool's own checks, and what a writing tool produces is only a proposal the student confirms.
    /// </summary>
    private static Call? ParseCallSyntax(string raw, Func<string, bool>? isKnownTool,
        Func<string, IReadOnlyList<ToolParameter>?>? parametersOf)
    {
        if (isKnownTool is null) return null;
        var head = CallHead.Match(raw);
        if (!head.Success)
        {
            // only when nothing but the object follows the name: anything more stays text
            var named = CallObjectHead.Match(raw);
            if (!named.Success || !isKnownTool(named.Groups["name"].Value)) return null;
            var rest = raw[(named.Index + named.Length)..];
            var json = ExtractJsonObject(rest);
            var at = json is null ? -1 : rest.IndexOf(json, StringComparison.Ordinal);
            if (at < 0 || rest[(at + json!.Length)..].Trim().Trim('`').Trim().Length > 0) return null;
            return ObjectArgs(named.Groups["name"].Value, json);
        }

        var name = head.Groups["name"].Value;
        if (!isKnownTool(name)) return null;

        var open = head.Index + head.Length - 1;
        var close = MatchingParen(raw, open);
        if (close < 0) return null;
        var inside = raw[(open + 1)..close].Trim();
        var parameters = parametersOf?.Invoke(name) ?? [];

        if (inside.StartsWith('{'))
            return ObjectArgs(name, inside); // plan.add({"title":"…"})

        if (inside.Length == 0)
        {
            // task.add() {"title":"…"}; or a tool that takes nothing: time.now()
            var after = ExtractJsonObject(raw[(close + 1)..]);
            if (after is not null) return ObjectArgs(name, after);
            return parameters.Any(p => p.Required) ? null : new Call(Kind.ToolCall, name, new Dictionary<string, string>(), "");
        }

        var parts = SplitArguments(inside);
        if (parts is null) return null;

        var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var positional = new List<string>();
        foreach (var (key, value) in parts)
        {
            if (key is null)
            {
                positional.Add(value);
                continue;
            }

            // a named argument must be a declared parameter
            var declared = parameters.FirstOrDefault(p => p.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (declared is null) return null;
            args[declared.Name] = value;
        }

        return PlaceByShape(positional, parameters, args) ? new Call(Kind.ToolCall, name, args, "") : null;
    }

    private static bool PlaceByShape(List<string> values, IReadOnlyList<ToolParameter> parameters, Dictionary<string, string> args)
    {
        string? Free(string wanted) =>
            parameters.FirstOrDefault(p => p.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)) is { } p && !args.ContainsKey(p.Name)
                ? p.Name
                : null;

        foreach (var value in values)
        {
            string? target = null;
            if (LevelWords.Contains(value)) target = Free("level");
            else if (DateValue.IsMatch(value)) target = Free("due") ?? Free("date");
            else if (TimeValue.IsMatch(value)) target = Free("start") ?? Free("end");
            target ??= parameters.Select(p => p.Name)
                .FirstOrDefault(n => !ShapedNames.Contains(n) && !args.ContainsKey(n));
            if (target is null) return false;
            args[target] = value;
        }

        return true;
    }

    private static Call? ObjectArgs(string name, string json)
    {
        try
        {
            if (ParseLastWins(json) is not JsonObject obj) return null;
            var args = obj["args"] is JsonObject ? ReadArgs(obj) : ReadProperties(obj);
            return new Call(Kind.ToolCall, name, args, "");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>The index of the ")" that closes the "(" at <paramref name="open"/>, quotes respected; -1 if none.</summary>
    private static int MatchingParen(string text, int open)
    {
        var depth = 0;
        char? quote = null;
        for (var i = open; i < text.Length; i++)
        {
            var c = text[i];
            if (quote is { } q)
            {
                if (c == '\\' && q is '"' or '\'') { i++; continue; }
                if (c == Closing(q)) quote = null;
                continue;
            }

            if (IsOpeningQuote(c)) quote = c;
            else if (c == '(') depth++;
            else if (c == ')' && --depth == 0) return i;
        }

        return -1;
    }

    /// <summary>"a", 'b', title=c, level: d — split on commas outside quotes; null when a quote is left open.</summary>
    private static List<(string? Key, string Value)>? SplitArguments(string inside)
    {
        var items = new List<string>();
        var current = new StringBuilder();
        char? quote = null;
        foreach (var c in inside)
        {
            if (quote is { } q)
            {
                current.Append(c);
                if (c == Closing(q)) quote = null;
                continue;
            }

            if (IsOpeningQuote(c)) quote = c;
            if (c is ',' or '，')
            {
                items.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(c);
        }

        if (quote is not null) return null;
        items.Add(current.ToString());

        var parts = new List<(string?, string)>();
        foreach (var item in items.Select(i => i.Trim()).Where(i => i.Length > 0))
        {
            var named = NamedArg.Match(item);
            parts.Add(named.Success
                ? (named.Groups["key"].Value, Unquote(named.Groups["value"].Value.Trim()))
                : (null, Unquote(item)));
        }

        return parts;
    }

    private static bool IsOpeningQuote(char c) => c is '"' or '\'' or '“' or '「';

    private static char Closing(char open) => open switch { '“' => '”', '「' => '」', _ => open };

    private static string Unquote(string value) =>
        value.Length >= 2 && IsOpeningQuote(value[0]) && value[^1] == Closing(value[0]) ? value[1..^1] : value;

    private static Dictionary<string, string> ReadArgs(JsonObject obj) =>
        obj["args"] is JsonObject argObj ? ReadProperties(argObj) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, string> ReadProperties(JsonObject obj)
    {
        var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in obj)
        {
            var v = kv.Value;
            args[kv.Key] = v is null ? "" : (v is JsonValue jv ? jv.ToString() : v.ToJsonString());
        }

        return args;
    }

    /// <summary>
    /// A model writes a formula into the object as it would on paper: "1 \times 4", and JSON reads "\t" as a tab, so the student saw "1 &#9;imes 4" (7B, 12-24).
    /// The backslash of a formula's command is doubled first; "\n" and "\t" before anything else are left as they are.
    /// </summary>
    internal static string KeepCommands(string json) => json.Contains('\\') ? FormulaCommand.Replace(json, @"\\") : json;

    private static readonly Regex FormulaCommand = new(
        @"(?<=(?<!\\)(?:\\\\)*)\\(?=(?:b(?:egin|eta|ar|inom|mod|igg?[lr]?|ullet|oxed|oldsymbol|ot|m)|f(?:rac|orall|box)|n(?:abla|eq|eg(?![.,:])|otin)|r(?:ight(?:arrow)?|ho|angle|ceil|floor)|"
        + @"t(?:imes|ext(?:bf|it|rm)?|heta|anh?|au|o|op|riangle|frac|ilde|herefore)|u(?:nder(?:line|brace|set)|parrow|psilon))(?![A-Za-z]))", RegexOptions.CultureInvariant);

    /// <summary>
    /// A small model sometimes writes the same key twice ({"title":"a","title":"b"}; F2, 2026-11-28,
    /// qwen2.5:3b in two runs of three). JsonNode.Parse takes such text but throws once the object is
    /// read, and the chat turn ended in that exception. Read through JsonDocument instead, the last
    /// value of a repeated key winning, as in JavaScript; the call still only makes a proposal.
    /// </summary>
    private static JsonNode? ParseLastWins(string json)
    {
        using var doc = JsonDocument.Parse(KeepCommands(json));
        return Copy(doc.RootElement);
    }

    private static JsonNode? Copy(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var obj = new JsonObject();
                foreach (var property in element.EnumerateObject()) obj[property.Name] = Copy(property.Value);
                return obj;
            case JsonValueKind.Array:
                var array = new JsonArray();
                foreach (var item in element.EnumerateArray()) array.Add(Copy(item));
                return array;
            case JsonValueKind.Null or JsonValueKind.Undefined:
                return null;
            default:
                return JsonValue.Create(element.Clone());
        }
    }

    /// <summary>Pulls the first balanced {...} block, tolerating code fences and prose around it.</summary>
    private static string? ExtractJsonObject(string text)
    {
        var start = text.IndexOf('{');
        if (start < 0) return null;
        var depth = 0;
        var inString = false;
        var escape = false;
        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (escape) escape = false;
                else if (c == '\\') escape = true;
                else if (c == '"') inString = false;
                continue;
            }

            switch (c)
            {
                case '"': inString = true; break;
                case '{': depth++; break;
                case '}':
                    depth--;
                    if (depth == 0) return text.Substring(start, i - start + 1);
                    break;
            }
        }

        return null;
    }
}

/// <summary>
/// Tool commands a model wrote inside its answer instead of calling (small models do: "task.add
/// {...}" in a list, or a broken {"action":"tool"...}). The student never sees them raw: a titled
/// one becomes its title, the rest are dropped.
/// </summary>
public static partial class ToolSyntax
{
    public static (string Text, bool Removed) Remove(string answer)
    {
        var removed = false;
        var text = Command().Replace(answer ?? string.Empty, match =>
        {
            removed = true;
            var title = Title().Match(match.Value);
            return title.Success ? title.Groups[1].Value : string.Empty;
        });
        if (!removed) return (text.Trim(), false);

        // lines left empty or holding only a list mark or a lead-in go too
        var lines = text.Split('\n')
            .Select(l => l.TrimEnd())
            .Where(l => !LeftOver().IsMatch(l));
        return (Blank().Replace(string.Join("\n", lines), "\n\n").Trim(), true);
    }

    [System.Text.RegularExpressions.GeneratedRegex(
        @"\{\s*""action""\s*:\s*""(?:tool|[a-z]+\.[a-z_.]+)""[^\n]*|(?<![A-Za-z_.])(task\.add|task\.complete|task\.list|plan\.add|plan\.tree|schedule\.add|schedule\.day|kb\.index|kb\.search|sandbox\.write|sandbox\.read|time\.now|doc\.search|fs\.read)\s*[:：]?\s*[\(\{][^\n]*")]
    private static partial System.Text.RegularExpressions.Regex Command();

    [System.Text.RegularExpressions.GeneratedRegex(@"""title""\s*[:：]\s*""([^""\n]+)""")]
    private static partial System.Text.RegularExpressions.Regex Title();

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(?:[-*•]|\d+[.、)])?\s*(?:调用工具|调用|工具|结果|Call|Result|call the tool)?\s*[:：]?\s*`*\s*$")]
    private static partial System.Text.RegularExpressions.Regex LeftOver();

    [System.Text.RegularExpressions.GeneratedRegex(@"\n{3,}")]
    private static partial System.Text.RegularExpressions.Regex Blank();
}
