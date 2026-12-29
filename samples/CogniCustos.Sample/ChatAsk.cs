using System.Diagnostics;

namespace CogniCustos.Sample;

/// <summary>
/// One assistant turn through the data source the window uses, printed:
///
///   CogniCustos.Sample.exe --ask "帮我安排这周的复习"
///   CogniCustos.Sample.exe --ask "在大后天添加我要去坐飞机去槟城国际机场" --then "我是晚上7点的飞机"
///
/// It uses the home folder the app uses (set COGNICUSTOS_HOME to a test folder) and its model
/// settings. It prints the answer, the plan when the program drafted one, and what then waits under
/// To confirm: the one real run with the local model that each batch of work is checked with.
/// </summary>
public static class ChatAsk
{
    /// <summary><c>--guidance "<text>"</c>: saves the guidance box in the home folder the app uses (set COGNICUSTOS_HOME to a test folder).</summary>
    /// <summary>Global search from the command line: each result as the panel groups it, and how long it took.</summary>
    public static int Search(string text)
    {
        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home());
        var source = new RuntimeShellDataSource(runtime, vision);
        var clock = Stopwatch.StartNew();
        var results = source.Search(text);
        Console.WriteLine($"search   : {text} -> {results.Count} result(s) in {clock.ElapsedMilliseconds} ms");
        foreach (var r in results) Console.WriteLine($"  {r.Kind,-9} {r.Title} | {r.Detail} | ref {r.Ref}{(r.Page is { } p ? " p." + p : "")}");
        return 0;
    }

    public static int SetGuidance(string text)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var (runtime, _) = AppRuntime.Build(AppRuntime.Home(), borrowLocalModel: false);
        if (runtime.Sandbox is not CogniCustos.Core.SandboxStore store)
        {
            Console.WriteLine("guidance : no guidance store");
            return 1;
        }

        store.SetGuidanceAsync(text.Trim()).GetAwaiter().GetResult();
        Console.WriteLine($"guidance : saved ({text.Trim().Length} chars)");
        return 0;
    }

    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        // design 07, F9: --image <png> sends a picture with the message (a PNG file, given as it is)
        // user test 12-07: "--then <message> [--image <png>]" asks again in the same conversation, for the replies that need the
        // turn before them ("还有这个", "我是晚上7点的飞机", "两个都要")
        // 12-17 ruling (待定 item 4): "--today 2026-12-14 [HH:mm]" fixes the day the turns count from, for the package check
        var (words, today, problem) = AskToday.Take(args.Skip(1).ToArray());
        var turns = Turns(words);
        if (problem is not null || turns.Count == 0 || turns.Any(turn => turn.Text.Length == 0 && turn.Image is null))
        {
            Console.WriteLine(problem ?? "usage: --ask <message> [--image <png>] [--then <message> [--image <png>]]... [--today yyyy-MM-dd [HH:mm]]");
            return 1;
        }

        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home());
        AskToday.Use(runtime, today, Console.Out);
        var source = new RuntimeShellDataSource(runtime, vision);
        // design F1: which tools ran, and whether through the MCP services
        var toolLines = new List<string>();
        runtime.Log += line =>
        {
            // design 23, R11: how the materials were looked up
            if (line.StartsWith("knowledge retrieval: ", StringComparison.Ordinal)) Console.WriteLine($"kb       : {line["knowledge retrieval: ".Length..]}");
            if (line.StartsWith("answer language: ", StringComparison.Ordinal) || line.StartsWith("language retry failed", StringComparison.Ordinal)) Console.WriteLine($"lang     : {line}");
            if (line.StartsWith("tool ", StringComparison.Ordinal) && line.Contains("->") || line.StartsWith("mcp", StringComparison.Ordinal))
                lock (toolLines) toolLines.Add(line);
        };
        Console.WriteLine($"model    : {source.AnsweringModelName()}");

        for (var n = 0; n < turns.Count; n++)
        {
            if (turns.Count > 1) Console.WriteLine($"turn     : {n + 1}");
            if (Ask(source, turns[n].Text, turns[n].Image, turns[n].Pasted, toolLines) is { } failed) return failed;
        }

        Console.WriteLine($"mcp      : {(runtime.McpOn ? runtime.McpFault is { } fault ? "fell back to direct calls: " + fault : "on" : "off")}");

        foreach (var item in source.PendingCard().Items.Where(i => i.Plan is not null || !string.IsNullOrEmpty(i.Heading)))
            Console.WriteLine($"waiting  : {(item.Plan is not null ? item.Title : item.Heading)} {item.EventTime}".TrimEnd());
        return 0;
    }

    /// <summary>The words and the picture of each turn: the first after --ask, then one after each --then.</summary>
    private static List<(string Text, string? Image, bool Pasted)> Turns(string[] rest)
    {
        var turns = new List<(string Text, string? Image, bool Pasted)>();
        var words = new List<string>();
        string? image = null;
        var pasted = false;   // design 48, 4-9: --pasted: the picture is sent as one from the clipboard
        for (var i = 0; i <= rest.Length; i++)
        {
            if (i == rest.Length || rest[i] == "--then")
            {
                turns.Add((string.Join(' ', words).Trim(), image, pasted));
                words.Clear();
                (image, pasted) = (null, false);
            }
            else if (rest[i] == "--image" && i + 1 < rest.Length) image = rest[++i];
            else if (rest[i] == "--pasted") pasted = true;
            else words.Add(rest[i]);
        }

        return turns;
    }

    /// <summary>One turn, printed as before; null when it ran, else the exit code.</summary>
    private static int? Ask(RuntimeShellDataSource source, string text, string? imagePath, bool pasted, List<string> toolLines)
    {
        Console.WriteLine($"asked    : {text}");

        var clock = Stopwatch.StartNew();
        CogniCustos.Ui.ViewModels.AssistantReply? reply;
        if (imagePath is not null)
        {
            var png = File.ReadAllBytes(imagePath);
            if (png.Length < 8 || png[0] != 0x89 || png[1] != 0x50 || png[2] != 0x4E || png[3] != 0x47)
            {
                Console.WriteLine("image    : not a PNG file");
                return 1;
            }

            var status = source.ImageInputStatusAsync().GetAwaiter().GetResult();
            Console.WriteLine($"vision   : {status.Model} {status.State}");
            var progress = new Progress<CogniCustos.Ui.ViewModels.ImageAskProgress>(p =>
            {
                if (p.Stage == CogniCustos.Ui.ViewModels.ImageAskStage.Read) Console.WriteLine($"read     : {p.Text.Length} chars in {clock.Elapsed.TotalSeconds:0.0} s");
            });
            reply = source.AskWithImageAsync(text, png, progress, pasted: pasted).GetAwaiter().GetResult();
        }
        else reply = source.AskReplyAsync(text, new CogniCustos.Ui.ViewModels.AskProgress()).GetAwaiter().GetResult();
        Console.WriteLine($"time     : {clock.Elapsed.TotalSeconds:0.0}s");
        Console.WriteLine($"answer   : {reply?.Answer}");
        if (reply?.ClashLine is { } overlap) Console.WriteLine($"clash    : {overlap}"); // design 31, R12: on its own line after the answer
        if (reply?.Cards is { Count: > 0 } cards) Console.WriteLine($"cards    : {cards.Count} ({string.Join(", ", cards)})"); // [C12] the window draws one card each
        if (reply?.Choices is { Count: > 0 } buttons) Console.WriteLine($"buttons  : {string.Join(" | ", buttons)}"); // the buttons under the answer
        foreach (var note in reply?.Notes ?? []) Console.WriteLine($"note     : {note}");
        foreach (var group in reply?.MailFiles ?? []) // design 61, 5.5: the files under the answer, as words
        {
            Console.WriteLine($"files    : {group.Line}{(group.More > 0 ? $" (+{group.More} more in this email)" : "")}");
            foreach (var row in group.Rows ?? []) Console.WriteLine($"  {row}");
        }
        if (reply?.TranslateTo is { } to) Console.WriteLine($"translate: button offered, to {to}");
        // who really answered (design 04, T5): the engine and the name, or the program, or nobody
        if (reply?.Stamp is { } stamp)
            Console.WriteLine($"stamp    : {stamp.Engine switch { "builtin" => "内置 · " + stamp.Name, "ollama" => "Ollama · " + stamp.Name, "cloud" => "云端 · " + stamp.Name, "program" => "program", "none" => "no model", _ => stamp.Name }}{(stamp.FellBack ? " (fell back)" : "")}");
        // how the request was sorted and what was done (design 05, F25), as the codes the interface words
        if (reply?.Route is { } route)
        {
            Console.WriteLine($"route    : {route.Kind}{(route.Did.Length > 0 ? " · " + route.Did : "")}{(route.Count > 0 ? " " + route.Count : "")}");
            Console.WriteLine($"sorted   : {route.Basis}{(route.ClassifierModel is { } by ? " (" + by + ")" : "")}");
            if (route.Guide is { Count: > 0 } guide) Console.WriteLine($"guide    : {string.Join("、", guide.Select(g => $"{g.Id}《{g.Title}》"))}"); // design 36, 5.4
        }

        // where the answer came from (design 06, F3)
        foreach (var cited in reply?.Sources ?? [])
            Console.WriteLine($"source   : {cited.Name}{(cited.Page is { } page ? " p." + page : "")} ({(cited.ByMeaning ? "vector" : "keyword")})");

        if (reply?.Plan is { } plan)
        {
            Console.WriteLine($"plan     : {plan.Blocks.Count} block(s), staged {plan.IsStaged}, not fitted {plan.Unplaced.Count}, guidance {plan.Guidance.Count}");
            foreach (var block in plan.Blocks)
            {
                var clash = block.ConflictWith is null ? "" : $" (over: {block.ConflictWith})";
                Console.WriteLine($"  {block.Date:MM-dd} {block.Start:hh\\:mm}-{block.End:hh\\:mm} {plan.TaskOf(block.TaskKey)?.Title}{clash}");
            }

            // design 31, step 8: the materials suggested for each task (a page only when one was asked about)
            foreach (var task in plan.Tasks)
                foreach (var material in task.Materials)
                    Console.WriteLine($"material : {task.Title} -> {material.Name}{(material.Page is { } page ? $" p.{page} (asked {material.Asked})" : "")}");
        }

        lock (toolLines)
        {
            foreach (var line in toolLines) Console.WriteLine($"tools    : {line}");
            toolLines.Clear();
        }

        return null;
    }
}
