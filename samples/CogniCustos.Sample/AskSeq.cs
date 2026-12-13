using System.Diagnostics;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 22, 7.3: a sequence of conversations from a UTF-8 file, one turn per line, a blank line between conversations, '#' a comment.
///
///   CogniCustos.Sample.exe --ask-seq turns.txt [--frame-only]
///
/// A line ending in "| imagetext=&lt;file&gt;" sends a picture already read as text; "!press &lt;suffix&gt;" presses a button of the last
/// answer. --frame-only asks the intent frame alone and prints it (R24's timing). Uses COGNICUSTOS_HOME like --ask.
/// </summary>
public static partial class AskSeq
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var at = Array.IndexOf(args, "--ask-seq");
        if (at < 0 || at + 1 >= args.Length || !File.Exists(args[at + 1]))
        {
            Console.WriteLine("usage: --ask-seq <file> [--frame-only]");
            return 1;
        }

        if (args.Contains("--cases")) return RunCases(args[at + 1], args);   // design 22a, section 5
        var frameOnly = args.Contains("--frame-only");
        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home());
        var source = new RuntimeShellDataSource(runtime, vision);
        var frameLines = new List<string>();
        var kbLines = new List<string>();
        runtime.Log += line =>
        {
            if (line.StartsWith("intent frame", StringComparison.Ordinal)) lock (frameLines) frameLines.Add(line);
            if (line.StartsWith("knowledge retrieval: ", StringComparison.Ordinal)) lock (kbLines) kbLines.Add(line["knowledge retrieval: ".Length..]);
        };
        // design 34, 5.5: the same three first lines as the other evaluation commands
        Console.WriteLine($"build : {Measure.BuildId()}");
        Console.WriteLine($"model : {source.AnsweringModelName()}");
        Console.WriteLine($"time  : {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        var times = new List<long>();
        var conversation = 1;
        ChatReply? last = null;
        var asked = false;
        foreach (var rawLine in File.ReadAllLines(args[at + 1]))
        {
            var line = rawLine.Trim();
            if (line.StartsWith('#')) continue;
            if (line.Length == 0)
            {
                // a blank line ends a conversation; blank lines with nothing asked since (after comments) do not count
                if (!asked) continue;
                runtime.ResetConversation();
                conversation++;
                last = null;
                asked = false;
                continue;
            }

            Console.WriteLine($"=== {conversation} | {line}");
            if (frameOnly)
            {
                var call = runtime.FrameAsync(line, null, [], false, null, DateTime.Today).GetAwaiter().GetResult();
                times.Add(call.Ms);
                Console.WriteLine($"frame    : {call.Raw}");
                if (call.Frame is { } f)
                {
                    var checkedFrame = IntentFrame.Check(f, line, 0);
                    var read = IntentFrame.Read(checkedFrame, line, DateTime.Today);
                    Console.WriteLine($"checked  : {checkedFrame.Act}/{checkedFrame.Kind} date='{checkedFrame.DateText}' time='{checkedFrame.TimeText}' title='{checkedFrame.TitleText}' place='{checkedFrame.PlaceText}'");
                    Console.WriteLine($"read     : {read.Date:yyyy-MM-dd} {read.Start}-{read.End}{(read.EndAssumed ? " (end assumed)" : "")}{(read.TimeUnread || read.AmPmUnclear ? " (am/pm unclear)" : "")}");
                }
                else Console.WriteLine($"failed   : {call.Failure}");
                Console.WriteLine($"ms       : {call.Ms}");
                continue;
            }

            lock (kbLines) kbLines.Clear();
            var stagedBefore = runtime.Gate.All().Select(p => p.Id).ToHashSet();
            asked = true;
            var clock = Stopwatch.StartNew();
            ChatReply reply;
            if (line.StartsWith("!press ", StringComparison.Ordinal))
            {
                // a button of the last answer, by the end of its id (f3:all, f3:ok …), pressed the way the window does
                var suffix = line[7..].Trim();
                var action = last?.Actions?.FirstOrDefault(a => a.Id.EndsWith(":" + suffix, StringComparison.Ordinal));
                if (action is null)
                {
                    Console.WriteLine($"failed   : no button '{suffix}'");
                    continue;
                }

                reply = runtime.ChatChoiceAsync(action.Id, action.Label).GetAwaiter().GetResult();
            }
            else if (ImageText(line, args[at + 1]) is { } image)
            {
                if (image.Problem is { } problem)
                {
                    Console.WriteLine($"failed   : {problem}");
                    continue;
                }

                reply = runtime.ChatReplyWithImageAsync(image.Words, new ImageReading(ImageReadOutcome.Read, image.Text, false, "imagetext", 0))
                    .GetAwaiter().GetResult();
            }
            else reply = runtime.ChatReplyAsync(line, new ChatTurn()).GetAwaiter().GetResult();

            times.Add(clock.ElapsedMilliseconds);
            last = reply;
            lock (frameLines)
            {
                foreach (var f in frameLines) Console.WriteLine($"frame    : {f}");
                frameLines.Clear();
            }

            lock (kbLines) Console.WriteLine($"kb       : {(kbLines.Count == 0 ? "(not searched)" : string.Join(" / ", kbLines))}");
            Console.WriteLine($"answer   : {reply.Answer.Trim()}");
            if (reply.Notes.Count > 0) Console.WriteLine($"notes    : {string.Join(" / ", reply.Notes)}");
            if (reply.Actions is { Count: > 0 } buttons) Console.WriteLine($"buttons  : {string.Join(" | ", buttons.Select(a => a.Id + "=" + a.Label))}");
            if (reply.Sources.Count > 0) Console.WriteLine($"sources  : {string.Join(" | ", reply.Sources.Select(s => $"{s.Name} p.{s.Page}"))}");
            // design 35, E3: what this turn put under To confirm, field by field, to hold against the demo script
            foreach (var p in runtime.Gate.All().Where(p => p.Status == CogniCustos.Contracts.ProposalStatus.Pending
                                                           && p.Target == PlannerTools.TargetScheduleAdd && !stagedBefore.Contains(p.Id)))
                Console.WriteLine($"staged   : {Payload(p.Payload)}");
            if (reply.Route is { } route) Console.WriteLine($"sorted   : {route.Kind} {route.Basis}");
            if (reply.Route?.Guide is { Count: > 0 } guide) Console.WriteLine($"guide    : {string.Join("、", guide.Select(g => $"{g.Id}《{g.Title}》"))}"); // design 36, 5.4
            Console.WriteLine($"ms       : {clock.ElapsedMilliseconds}");
        }

        foreach (var item in source.PendingCard().Items.Where(i => !string.IsNullOrEmpty(i.Heading)))
            Console.WriteLine($"waiting  : {item.Heading} {item.EventTime}".TrimEnd());
        if (times.Count > 0) Console.WriteLine($"median   : {times.Order().ElementAt(times.Count / 2)} ms over {times.Count} turn(s)");
        return 0;
    }

    /// <summary>A staged calendar entry's fields: title | date | start-end | place.</summary>
    private static string Payload(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        string F(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
        return $"{F("title")} | {F("date")} | {F("start")}-{F("end")} | {F("place")}";
    }

    /// <summary>
    /// "words | imagetext=&lt;file&gt;": the words, and the file's text as a picture already read. The file is looked for next to the
    /// sequence file, then in the current folder, then in the files folder beside COGNICUSTOS_HOME (the demo data's layout, design 35 E1).
    /// Null: not a picture line.
    /// </summary>
    private static (string Words, string Text, string? Problem)? ImageText(string line, string seqFile)
    {
        var bar = line.LastIndexOf("| imagetext=", StringComparison.Ordinal);
        if (bar < 0) return null;
        var words = line[..bar].Trim();
        var name = line[(bar + "| imagetext=".Length)..].Trim();
        var home = AppRuntime.Home();
        var candidates = new[]
        {
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(seqFile)) ?? ".", name),
            Path.GetFullPath(name),
            Path.Combine(Path.GetDirectoryName(home.TrimEnd('\\', '/')) ?? home, "files", name),
        };
        var found = candidates.FirstOrDefault(File.Exists);
        return found is null
            ? (words, string.Empty, $"imagetext file '{name}' not found")
            : (words, File.ReadAllText(found).Trim(), null);
    }
}
