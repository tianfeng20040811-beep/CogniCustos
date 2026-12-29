using CogniCustos.Adapters;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 48, 4-1 and 4-2 from the command line, for the real runs: --timetable picture.png [more …] prints the classes the built-in reader finds,
/// --course-plan file prints the plan's lines through the same reading as the window's, with the model that is chosen. Nothing is written.
/// </summary>
public static class PlanReads
{
    private sealed class Steps : IProgress<(int Done, int Total)>
    {
        public string Said { get; private set; } = string.Empty;
        public void Report((int Done, int Total) value) => Said += $"{(Said.Length > 0 ? " " : "")}{value.Done}/{value.Total}";
    }

    public static int Timetable(string[] args)
    {
        using var reader = OnnxOcrReader.Find(Path.Combine(AppRuntime.Home(), "models", "ocr"), Path.Combine(AppContext.BaseDirectory, "models", "ocr"));
        if (reader is null) { Console.WriteLine("ocr      : no model files found"); return 1; }
        foreach (var file in args.Skip(Array.IndexOf(args, "--timetable") + 1).Where(a => !a.StartsWith("--", StringComparison.Ordinal)))
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // as the window reads it, a few lines at a time
            var steps = new Steps();
            var words = reader.ReadPlacedAsync(File.ReadAllBytes(file), default, steps).GetAwaiter().GetResult();
            var read = TimetableReader.Read(words.Select(w => new PlacedText(w.Text, w.X0, w.Y0, w.X1, w.Y1) { Left = w.Left, Right = w.Right, Top = w.Top, Bottom = w.Bottom }).ToList());
            Console.WriteLine($"=== {Path.GetFileName(file)}  {clock.ElapsedMilliseconds} ms  problem '{read.Problem}'  steps {steps.Said}");
            foreach (var c in read.Classes) Console.WriteLine($"class\t{c.Day}\t{c.Start}\t{c.End}\t{c.Title}\t{c.Place}\t{c.Weeks}\t{(c.Unsure ? "?" : "")}");
            if (args.Contains("--words")) foreach (var w in words) Console.WriteLine($"word\t{w.X0:0},{w.Y0:0}-{w.X1:0},{w.Y1:0}\t[{w.Left:0},{w.Top:0}-{w.Right:0},{w.Bottom:0}]\t{w.Text}");
        }

        return 0;
    }

    public static int CoursePlan(string[] args)
    {
        string? After(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        DateTime? Day(string name) => After(name) is { } said ? DateTime.Parse(said, System.Globalization.CultureInfo.InvariantCulture) : null;
        var (runtime, _) = AppRuntime.Build(AppRuntime.Home(), borrowLocalModel: false);
        if (runtime.Models.Resolve(CogniCustos.Contracts.ModelRole.Reasoning) is null or StandbyModelProvider) NamedModel.BorrowWhenNone(runtime);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (runtime.ReadCoursePlanAsync(After("--course-plan")!).GetAwaiter().GetResult() is not { } text) { Console.WriteLine("the file could not be opened"); return 1; }
        Console.WriteLine($"pages    : {text.Pages}, read {text.Read}, pictures {text.PicturePages}, unread {text.Unread}  {clock.ElapsedMilliseconds} ms");
        if (args.Contains("--lines")) foreach (var l in text.Lines) Console.WriteLine($"line\tp{l.Page}\t{l.Text.Replace("\t", " | ")}");
        var list = runtime.ListCoursePlanAsync(text, Day("--today") ?? DateTime.Today, int.TryParse(After("--year"), out var y) ? y : null, Day("--week-one")).GetAwaiter().GetResult();
        var plan = list.Plan;
        Console.WriteLine($"model    : {list.Model ?? "none"}{(list.ModelLeftOut ? " (left out)" : "")}  {clock.ElapsedMilliseconds} ms");
        Console.WriteLine($"asks     : {(plan.NeedsYear ? "year " + plan.YearGuess : plan.NeedsWeekOne ? "week one" : "nothing")}  course {plan.Course}  cut {plan.Cut}");
        foreach (var e in list.Entries) Console.WriteLine($"entry\t{e.Group}\t{e.Row.Kind}\t{e.Date:yyyy-MM-dd}\t{(e.Row.Until is { } u ? u.ToString("MM-dd") : "")}\t{e.Row.Start}\tp{e.Row.Page}\t{(e.Ticked ? "x" : " ")}\t{e.Title}");
        return 0;
    }
}
