using System.Diagnostics;
using System.Globalization;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 22, 7.3: a sequence of conversations from a UTF-8 file, one turn per line, a blank line between conversations, '#' a comment.
///
///   CogniCustos.Sample.exe --ask-seq turns.txt [--frame-only]
///
/// A line ending in "| imagetext=&lt;file&gt;" sends a picture already read as text; "!press &lt;suffix&gt;" presses a button of the last
/// answer. --frame-only asks the intent frame alone and prints it (R24's timing). Uses COGNICUSTOS_HOME like --ask.
///
/// Design 40, 10.2: with --frame-only, "!other" makes one constrained call that is not the frame, "!limit &lt;s&gt;" sets the frame's time
/// limit, "!wait &lt;s&gt;" waits, and "!warm" starts the frame prefix warm-up the window starts when the cursor enters the ask box; each
/// frame call prints the built-in model's path (cached, prefix built, uncached).
///
/// Design 56: with --route-only every line is a conversation of its own and only its sorting is wanted: the real model reads the intent
/// frame and the guide questions, and nothing writes an answer. A "⏎" inside a line is a line break, as in a text pasted from a notice.
/// </summary>
public static partial class AskSeq
{
    /// <summary>The program's steps shown under each sentence: what each small question was answered, and how long it took (designs 56, 57).</summary>
    private static readonly string[] Steps = ["intent frame", "guide pick", "where it goes", "who does it", "whose line", "the job", "about the app", "about the guide answer", "about the picture", "which kind", "work now", "agent: asked once more", "answer language"];

    /// <summary>Design 56, --route-only: the constrained calls go to the real model; a free answer is not written.</summary>
    private sealed class SortOnly(IConstrainedModelProvider inner) : IConstrainedModelProvider
    {
        public string Id => inner.Id;
        public ModelRole Role => inner.Role;
        public bool IsAvailable => inner.IsAvailable;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult("(sorting only)");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => inner.EmbedAsync(text, ct);
        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) =>
            inner.CompleteConstrainedAsync(system, user, output, ct);
    }

    /// <summary>Design 40, 10.2: the frame-only lines for the prefix checks; false for a sentence.</summary>
    private static bool PrefixLine(CogniCustosRuntime runtime, string line)
    {
        if (line == "!other")
        {
            if (OnDevice.Reasoning(runtime.Models) is not IConstrainedModelProvider model)
            {
                Console.WriteLine("other    : no constrained local model");
                return true;
            }

            var clock = Stopwatch.StartNew();
            var answer = model.CompleteConstrainedAsync("Answer with one word.", "Is the sky blue? Answer YES or NO.",
                new ConstrainedOutput("root ::= \"YES\" | \"NO\"", "{\"type\":\"string\",\"enum\":[\"YES\",\"NO\"]}", 4)).GetAwaiter().GetResult();
            Console.WriteLine($"other    : '{answer}' in {clock.ElapsedMilliseconds} ms; path {LlamaModelProvider.LastFramePath}");
            return true;
        }

        if (line.StartsWith("!limit ", StringComparison.Ordinal) && double.TryParse(line[7..], NumberStyles.Float, CultureInfo.InvariantCulture, out var limit))
        {
            CogniCustosRuntime.FrameLimit = TimeSpan.FromSeconds(limit);
            Console.WriteLine($"limit    : {limit} s");
            return true;
        }

        if (line.StartsWith("!wait ", StringComparison.Ordinal) && double.TryParse(line[6..], NumberStyles.Float, CultureInfo.InvariantCulture, out var wait))
        {
            Thread.Sleep(TimeSpan.FromSeconds(wait));
            Console.WriteLine($"waited   : {wait} s");
            return true;
        }

        if (line == "!warm")
        {
            // what the window does the first time the cursor enters the ask box (the command line never does it on its own)
            runtime.WarmUpAllowed = true;
            _ = runtime.WarmUpFrameAsync();
            Console.WriteLine("warm-up  : started");
            return true;
        }

        return false;
    }

    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var at = Array.IndexOf(args, "--ask-seq");
        if (at < 0 || at + 1 >= args.Length || !File.Exists(args[at + 1]))
        {
            Console.WriteLine("usage: --ask-seq <file> [--frame-only | --route-only] [--log] | --ask-seq <cases file> --cases [--only R01,S02] [--fixture-text]");
            return 1;
        }

        if (args.Contains("--cases")) return RunCases(args[at + 1], args);   // design 22a, section 5
        var frameOnly = args.Contains("--frame-only");
        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home());
        var source = new RuntimeShellDataSource(runtime, vision);
        var frameLines = new List<string>();
        var kbLines = new List<string>();
        var mailLines = new List<string>();
        var all = args.Contains("--log");
        runtime.Log += line =>
        {
            if (all) Console.WriteLine("  log: " + line.ReplaceLineEndings(" / "));
            if (Steps.Any(step => line.StartsWith(step, StringComparison.Ordinal)))
                lock (frameLines) frameLines.Add(line);
            if (line.StartsWith("mail ask: ", StringComparison.Ordinal)) lock (mailLines) mailLines.Add(line["mail ask: ".Length..]);   // design 41, acceptance 7
            if (line.StartsWith("knowledge retrieval: ", StringComparison.Ordinal)) lock (kbLines) kbLines.Add(line["knowledge retrieval: ".Length..]);
        };
        var routeOnly = args.Contains("--route-only");
        if (routeOnly && OnDevice.Reasoning(runtime.Models) is IConstrainedModelProvider real) ((ModelRouter)runtime.Models).AddFirst(new SortOnly(real));
        // design 34, 5.5: the same first lines as the other evaluation commands; FB-21: the Ollama version after them
        Console.WriteLine($"build : {Measure.BuildId()}");
        Console.WriteLine($"model : {source.AnsweringModelName()}");
        Console.WriteLine($"time  : {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        Console.WriteLine(Measure.OllamaLine(runtime.LocalModels.OllamaBaseUrl));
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
                if (PrefixLine(runtime, line)) continue;
                var call = runtime.FrameAsync(line, null, [], false, null, DateTime.Today).GetAwaiter().GetResult();
                times.Add(call.Ms);
                Console.WriteLine($"frame    : {call.Raw}");
                Console.WriteLine($"path     : {LlamaModelProvider.LastFramePath ?? "(none: no answer from the built-in model)"}");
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

            if (line == "!ledger")
            {
                Console.WriteLine($"ledger   : {MadeUpLedger(runtime)} made-up mails in one read");
                continue;
            }

            if (routeOnly) runtime.ResetConversation();
            lock (kbLines) kbLines.Clear();
            lock (mailLines) mailLines.Clear();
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
            else reply = runtime.ChatReplyAsync(line.Replace("⏎", "\n"), new ChatTurn()).GetAwaiter().GetResult();

            times.Add(clock.ElapsedMilliseconds);
            last = reply;
            lock (frameLines)
            {
                foreach (var f in frameLines) Console.WriteLine($"frame    : {f}");
                frameLines.Clear();
            }

            lock (kbLines) Console.WriteLine($"kb       : {(kbLines.Count == 0 ? "(not searched)" : string.Join(" / ", kbLines))}");
            lock (mailLines) if (mailLines.Count > 0) Console.WriteLine($"mail     : {string.Join(" / ", mailLines)}");
            Console.WriteLine($"answer   : {reply.Answer.Trim()}");
            if (reply.ClashLine is { } clash) Console.WriteLine($"clash    : {clash}"); // design 31, R12: on its own line after the answer
            if (reply.Notes.Count > 0) Console.WriteLine($"notes    : {string.Join(" / ", reply.Notes)}");
            if (reply.Actions is { Count: > 0 } buttons) Console.WriteLine($"buttons  : {string.Join(" | ", buttons.Select(a => a.Id + "=" + a.Label))}");
            if (reply.Open is { } open) Console.WriteLine($"open     : {open} (the window opens this page)");   // C13
            if (reply.Sources.Count > 0) Console.WriteLine($"sources  : {string.Join(" | ", reply.Sources.Select(s => $"{s.Name} p.{s.Page}"))}");
            // design 35, E3: what this turn put under To confirm, field by field, to hold against the demo script
            foreach (var p in runtime.Gate.All().Where(p => p.Status == CogniCustos.Contracts.ProposalStatus.Pending
                                                           && p.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd && !stagedBefore.Contains(p.Id)))
                Console.WriteLine($"staged   : {(p.Target == BuiltinTools.TargetTasksAdd ? TaskPayload(p.Payload) : Payload(p.Payload))}");   // C17: a task too
            if (reply.Route is { } route) Console.WriteLine($"sorted   : {route.Kind} {route.Basis}{(route.FollowUp is { } on ? " followup=" + on : "")}");
            if (reply.Route?.Guide is { Count: > 0 } guide) Console.WriteLine($"guide    : {string.Join("、", guide.Select(g => $"{g.Id}《{g.Title}》"))}"); // design 36, 5.4
            Console.WriteLine($"ms       : {clock.ElapsedMilliseconds}");
        }

        foreach (var item in source.PendingCard().Items.Where(i => !string.IsNullOrEmpty(i.Heading)))
            Console.WriteLine($"waiting  : {item.Heading} {item.EventTime}".TrimEnd());
        if (times.Count > 0) Console.WriteLine($"median   : {times.Order().ElementAt(times.Count / 2)} ms over {times.Count} turn(s)");
        return 0;
    }

    /// <summary>
    /// Design 41, acceptance 7: "!ledger" puts six made-up mails into the data folder's mail ledger, as one good read two hours ago
    /// (one with a summary, one without, one in English, an ad, one two weeks old, one that made a card). Only for a test data
    /// folder: nothing is read from a mailbox.
    /// </summary>
    private static int MadeUpLedger(CogniCustosRuntime runtime)
    {
        var now = DateTimeOffset.Now;
        static MailFacts Fact(string key, long read, string subject, string name, string address, DateTimeOffset sent, string preview, string label = "notice") =>
            new(key, read, null, "folder", "inbox", "inbox", subject, name, address, sent, preview, [], false, false, label, "other",
                null, null, null, null, null, "none", null, null, null, null);
        // design 41, step 2: the quiz's day as the program found it, and the meeting's card still waiting under To confirm
        var friday = now.Date.AddDays(((int)DayOfWeek.Friday - (int)now.DayOfWeek + 7) % 7);
        var thursday = now.Date.AddDays(((int)DayOfWeek.Thursday - (int)now.DayOfWeek + 7) % 7);
        var card = ((ApprovalGate)runtime.Gate).Propose("Group meeting", "made-up card for the test ledger", PlannerTools.TargetScheduleAdd,
            $$"""{"title":"Group meeting","date":"{{thursday:yyyy-MM-dd}}","start":"15:00","end":"16:00","place":"library"}""");
        var read = runtime.Mail.Begin("manual", now.AddHours(-2));
        var mails = new[]
        {
            Fact("t1", read, "ABC123 Quiz 2 venue change", "Dr Lim Wei Hong", "lim.wh@example.edu", now.AddDays(-1), "Dear all, Quiz 2 will be held in DK B on Friday at 10am.")
                with
                {
                    Summary = "Quiz 2 moves to DK B on Friday, 10:00.", Topic = "exam", ImpSender = "lim.wh@example.edu",
                    FoundDate = friday.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), FoundClock = "10:00", FoundPlace = "DK B",
                    LinkHosts = ["elearning.example.edu"],
                },
            Fact("t2", read, "期末考试安排已公布", "教务处", "registry@example.edu", now.AddDays(-2), "各位同学：期末考试时间表已经公布，请登录门户查看。"),
            Fact("t3", read, "Lab 5 report reminder", "Ms Tan Mei Ling", "tan.ml@example.edu", now.AddDays(-3), "Please submit your Lab 5 report by Sunday.")
                with { Summary = "Lab 5 report is due on Sunday.", Topic = "assignment", Attachments = ["lab5-template.docx"] },
            Fact("t4", read, "12.12 Mega Sale ends tonight", "Shop Deals", "deals@shop.example", now.AddDays(-4), "Up to 90% off.", "promo"),
            Fact("t5", read, "Week 10 slides", "Dr Lim Wei Hong", "lim.wh@example.edu", now.AddDays(-15), "The Week 10 slides are on the portal."),
            Fact("t6", read, "Group meeting on Thursday", "Ahmad Faiz", "ahmad.f@example.edu", now.AddDays(-1).AddHours(-3), "Let us meet on Thursday 3pm at the library.")
                with { ProposalId = card.Id },
        };
        foreach (var m in mails) runtime.Mail.Add(m);
        runtime.Mail.End(new MailReadOutcome(read, now.AddHours(-2), "manual", mails.Length, 0, 0, 0, 1, 0, 0, MailTrouble.None, []));
        return mails.Length;
    }

    /// <summary>A staged calendar entry's fields: title | date | start-end | place.</summary>
    /// <summary>C17: "task 交报告 | due 2026-12-18 | typed".</summary>
    private static string TaskPayload(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;
        string F(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
        var from = root.TryGetProperty("from", out var f) && f.TryGetProperty("kind", out var k) ? k.GetString() : "-";
        return $"task {F("title")} | due {(F("due").Length > 0 ? F("due") : "(none)")} | {from}";
    }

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
