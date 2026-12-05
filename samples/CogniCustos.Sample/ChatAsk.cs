using System.Diagnostics;

namespace CogniCustos.Sample;

/// <summary>
/// One assistant turn through the data source the window uses, printed:
///
///   CogniCustos.Sample.exe --ask "帮我安排这周的复习"
///
/// It uses the home folder the app uses (set COGNICUSTOS_HOME to a test folder) and its model
/// settings. It prints the answer, the plan when the program drafted one, and what then waits under
/// To confirm: the one real run with the local model that each batch of work is checked with.
/// </summary>
public static class ChatAsk
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        var text = string.Join(' ', args.Skip(1)).Trim();
        if (text.Length == 0)
        {
            Console.WriteLine("usage: --ask <message>");
            return 1;
        }

        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home());
        var source = new RuntimeShellDataSource(runtime, vision);
        Console.WriteLine($"model    : {source.AnsweringModelName()}");
        Console.WriteLine($"asked    : {text}");

        var clock = Stopwatch.StartNew();
        var reply = source.AskReplyAsync(text, new CogniCustos.Ui.ViewModels.AskProgress()).GetAwaiter().GetResult();
        Console.WriteLine($"time     : {clock.Elapsed.TotalSeconds:0.0}s");
        Console.WriteLine($"answer   : {reply?.Answer}");
        foreach (var note in reply?.Notes ?? []) Console.WriteLine($"note     : {note}");
        // who really answered (design 04, T5): the engine and the name, or the program, or nobody
        if (reply?.Stamp is { } stamp)
            Console.WriteLine($"stamp    : {stamp.Engine switch { "builtin" => "内置 · " + stamp.Name, "ollama" => "Ollama · " + stamp.Name, "cloud" => "云端 · " + stamp.Name, "program" => "program", "none" => "no model", _ => stamp.Name }}{(stamp.FellBack ? " (fell back)" : "")}");
        // how the request was sorted and what was done (design 05, F25), as the codes the interface words
        if (reply?.Route is { } route)
        {
            Console.WriteLine($"route    : {route.Kind}{(route.Did.Length > 0 ? " · " + route.Did : "")}{(route.Count > 0 ? " " + route.Count : "")}");
            Console.WriteLine($"sorted   : {route.Basis}{(route.ClassifierModel is { } by ? " (" + by + ")" : "")}");
            if (route.Guide is { Count: > 0 } guide) Console.WriteLine($"guide    : {string.Join("、", guide.Select(g => g.Title))}");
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
        }

        foreach (var item in source.PendingCard().Items.Where(i => i.Plan is not null || !string.IsNullOrEmpty(i.Heading)))
            Console.WriteLine($"waiting  : {(item.Plan is not null ? item.Title : item.Heading)} {item.EventTime}".TrimEnd());
        return 0;
    }
}
