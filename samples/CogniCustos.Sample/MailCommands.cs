using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// <c>--mail-demo &lt;folder&gt; [--fresh]</c>: writes the six made-up mails (design 11, 6.7) into a folder and nothing else.
/// <c>--mail-read</c>: one mail read in the current data folder (COGNICUSTOS_HOME), with what each waiting mail card shows.
/// Only ever point these at temporary folders; neither touches a real mailbox.
/// </summary>
internal static class MailCommands
{
    public static int Demo(string[] args)
    {
        var at = Array.IndexOf(args, "--mail-demo");
        if (at < 0 || at + 1 >= args.Length || args[at + 1].StartsWith("--", StringComparison.Ordinal))
        {
            Console.WriteLine("usage: --mail-demo <folder> [--fresh]");
            return 2;
        }

        var salt = args.Contains("--fresh") ? Guid.NewGuid().ToString("N")[..6] : "";
        var today = DateTime.Today;
        var expected = DemoMailSet.For(today).ToDictionary(m => m.File, m => m.Expected);
        foreach (var path in DemoMailSet.WriteTo(args[at + 1], today, salt))
            Console.WriteLine($"{Path.GetFileName(path),-20} {expected[Path.GetFileName(path)]}");
        return 0;
    }

    public static async Task<int> ReadAsync()
    {
        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home());
        var source = new RuntimeShellDataSource(runtime, vision);
        var result = await source.MailReadAsync();
        Console.WriteLine($"mail     : new {result.NewMails}, read before {result.AlreadyRead}, cards {result.Cards}, routine {result.Routine}, " +
                          $"promo {result.Promo}, unreadable {result.Unreadable}, left out {result.LeftOut}, problem {result.Problem}, other {result.OtherProblem}");
        foreach (var entry in InboxEntry.Group(source.PendingCard().Items).Where(e => e.IsMail))
        {
            Console.WriteLine($"waiting  : [{entry.Tag}] [{entry.KindChip}] {entry.Title}");
            Console.WriteLine($"           from {entry.MailFromLine}; attachments {entry.Mail!.Attachments.Count}");
            Console.WriteLine($"           facts \"{entry.Time}\"{(entry.HasPlace ? " at " + entry.Place : "")}; caution \"{entry.MailCaution ?? ""}\"");
        }

        var tasks = await runtime.Tasks.ListAsync();
        var blocks = await runtime.Schedule.ListRangeAsync("2000-01-01", "2100-12-31");
        Console.WriteLine($"store    : tasks {tasks.Count}, calendar entries {blocks.Count}");
        return 0;
    }
}
