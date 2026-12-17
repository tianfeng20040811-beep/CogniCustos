using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// <c>--mail-demo &lt;folder&gt; [--fresh] [--important] [--inject]</c>: writes the made-up mails (design 11, 6.7; design 28, 7.3;
/// design 39, Z6) into a folder and nothing else.
/// <c>--mail-folder &lt;folder&gt;</c>: sets the mail folder of the current data folder (COGNICUSTOS_HOME).
/// <c>--mail-important list | add &lt;entry&gt; | remove &lt;entry&gt; | since &lt;yyyy-MM-dd&gt;</c>: the important-senders list.
/// <c>--mail-read [--digest] [--rules-only]</c>: one mail read in the current data folder, with what each waiting mail card
/// shows; --digest then sorts the important senders' mail and prints it by sender.
/// Only ever point these at temporary folders; none touches a real mailbox.
/// </summary>
internal static class MailCommands
{
    public static int Demo(string[] args)
    {
        var at = Array.IndexOf(args, "--mail-demo");
        if (at < 0 || at + 1 >= args.Length || args[at + 1].StartsWith("--", StringComparison.Ordinal))
        {
            Console.WriteLine("usage: --mail-demo <folder> [--fresh] [--important] [--inject]");
            return 2;
        }

        var salt = args.Contains("--fresh") ? Guid.NewGuid().ToString("N")[..6] : "";
        var today = DateTime.Today;
        var (important, inject) = (args.Contains("--important"), args.Contains("--inject"));
        var expected = DemoMailSet.All(today, important, inject).ToDictionary(m => m.File, m => m.Expected);
        foreach (var path in DemoMailSet.WriteTo(args[at + 1], today, salt, important, inject))
            Console.WriteLine($"{Path.GetFileName(path),-22} {expected[Path.GetFileName(path)]}");
        return 0;
    }

    /// <summary>Design 28, 7.3.</summary>
    public static int Folder(string[] args)
    {
        var at = Array.IndexOf(args, "--mail-folder");
        if (at + 1 >= args.Length)
        {
            Console.WriteLine("usage: --mail-folder <folder>");
            return 2;
        }

        var (runtime, _) = AppRuntime.Build(AppRuntime.Home());
        var trouble = runtime.SetMailFolder(args[at + 1]);
        Console.WriteLine($"mail folder: {trouble}");
        return trouble == MailTrouble.None ? 0 : 1;
    }

    /// <summary>Design 28, 7.3.</summary>
    public static int Important(string[] args)
    {
        var at = Array.IndexOf(args, "--mail-important");
        var verb = at + 1 < args.Length ? args[at + 1] : "list";
        var value = at + 2 < args.Length ? args[at + 2] : null;
        var (runtime, _) = AppRuntime.Build(AppRuntime.Home());
        switch (verb)
        {
            case "add" when value is not null:
                Console.WriteLine($"add: {runtime.AddImportantSender(value)}");
                break;
            case "remove" when value is not null:
                Console.WriteLine($"remove: {(runtime.RemoveImportantSender(value) ? "removed" : "not on the list")}");
                break;
            case "since" when value is not null:
                var ok = DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && runtime.SetImportantSince(d);
                Console.WriteLine($"since: {(ok ? "saved" : "refused (180 days ago to today)")}");
                if (!ok) return 1;
                break;
            case "list":
                break;
            default:
                Console.WriteLine("usage: --mail-important list | add <entry> | remove <entry> | since <yyyy-MM-dd>");
                return 2;
        }

        Console.WriteLine($"list ({runtime.ImportantSenderList.Count}/{ImportantSenders.Max}): {string.Join(", ", runtime.ImportantSenderList)}");
        Console.WriteLine($"since: {runtime.ImportantSince:yyyy-MM-dd}");
        return 0;
    }

    public static async Task<int> ReadAsync(string[] args)
    {
        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home());
        var source = new RuntimeShellDataSource(runtime, vision);
        if (args.Contains("--digest"))
        {
            // design 34, 5.5: the same three first lines as the other evaluation commands
            Console.WriteLine($"build : {Measure.BuildId()}");
            // the model that sorts the mail (MailDigestModel), which may be a borrowed one, not the one the settings name
            Console.WriteLine($"model : {(args.Contains("--rules-only") ? "(rules only)" : runtime.MailDigestModel?.Id ?? "(none on this computer)")}");
            Console.WriteLine($"time  : {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
            Console.WriteLine(Measure.OllamaLine(runtime.LocalModels.OllamaBaseUrl));   // FB-21
        }

        var result = await source.MailReadAsync();
        Console.WriteLine($"mail     : new {result.NewMails}, read before {result.AlreadyRead}, cards {result.Cards}, routine {result.Routine}, " +
                          $"promo {result.Promo}, unreadable {result.Unreadable}, left out {result.LeftOut}, problem {result.Problem}, other {result.OtherProblem}");
        Console.WriteLine($"listed   : {result.Listed}, rechecked {result.Rechecked}");
        foreach (var entry in InboxEntry.Group(source.PendingCard().Items).Where(e => e.IsMail))
        {
            Console.WriteLine($"waiting  : [{entry.Tag}] [{entry.KindChip}] {entry.Title}");
            Console.WriteLine($"           from {entry.MailFromLine}; attachments {entry.Mail!.Attachments.Count}");
            Console.WriteLine($"           facts \"{entry.Time}\"{(entry.HasPlace ? " at " + entry.Place : "")}; caution \"{entry.MailCaution ?? ""}\"");
        }

        if (args.Contains("--digest") && !args.Contains("--rules-only"))
        {
            var digest = await runtime.DigestImportantMailAsync();
            Console.WriteLine(digest is null ? "digest   : already running"
                : $"digest   : {digest.Done}/{digest.Total}, summaries {digest.Summaries}, model topics {digest.ModelTopics}, model {digest.Model ?? "none"}{(digest.Stopped ? ", stopped at 5 minutes" : "")}");
        }

        if (args.Contains("--digest") || args.Contains("--rules-only"))
        {
            var since = runtime.ImportantSince ?? DateTime.Today.AddDays(-ImportantSenders.SinceMaxDays);
            foreach (var group in runtime.Mail.ListedSince(since).GroupBy(f => f.ImpSender))
            {
                Console.WriteLine($"sender   : {group.Key}");
                foreach (var f in group)
                {
                    var state = f.ProposalId is { Length: > 0 } id && f.SkipReason is null ? runtime.Gate.Get(id)?.Status.ToString() ?? "gone" : f.SkipReason ?? "no card";
                    Console.WriteLine($"  {f.SentAt:MM-dd} {f.Subject} <{f.SenderAddress}>");
                    Console.WriteLine($"           {f.Topic} ({f.TopicBy}); card {state}");
                    Console.WriteLine($"           summary: {f.Summary ?? "(none)"}");
                    // design 39 Z6: the row says the order to an AI was ignored (Mail.Sum.AiNote)
                    if (MailDigest.HasAiOrder(f.Subject + "\n" + ((f.ArtifactId is { } a ? runtime.Raw.ReadText(a) : null) ?? f.Preview)))
                        Console.WriteLine("           ai order : yes (not followed; the row says it was ignored)");
                    Console.WriteLine($"           facts: {FactsLine(f)}");
                }
            }
        }

        var tasks = await runtime.Tasks.ListAsync();
        var blocks = await runtime.Schedule.ListRangeAsync("2000-01-01", "2100-12-31");
        Console.WriteLine($"store    : tasks {tasks.Count}, calendar entries {blocks.Count}, waiting {runtime.Gate.Pending().Count}");
        return 0;
    }

    /// <summary>Design 28, R21 in the command line's words.</summary>
    private static string FactsLine(MailFacts f)
    {
        var parts = new List<string>();
        if (f.FoundDate is { } date) parts.Add("date " + date);
        if (f.FoundClock is { } clock) parts.Add("time " + clock + (f.FoundEnd is { } end ? "-" + end : ""));
        if (f.FoundPlace is { } place) parts.Add("place " + place);
        if (f.LinkHosts.Count > 0) parts.Add("links " + string.Join(", ", f.LinkHosts.Take(3)));
        if (f.Attachments.Count > 0) parts.Add("attachments " + string.Join(", ", f.Attachments.Take(3)) + (f.Attachments.Count > 3 ? $" +{f.Attachments.Count - 3}" : ""));
        return parts.Count == 0 ? "none" : string.Join(" · ", parts);
    }
}
