using System.Text;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 55, step 6: through the real bridge in a throw-away data folder, a mail's calendar invitation gives its card the time and
/// place (R15), and an attachment gives the date a mail without one lacks (R16); the card says which file. 「认日程」 on a file with
/// several items lists them with a button each, by the program alone (R17). Made-up mails only.
/// </summary>
internal static partial class SelfCheck
{
    private static bool MailDateBridgeChecks(string root)
    {
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "maildates-check"));
            var source = new RuntimeShellDataSource(runtime);
            var folder = Path.Combine(root, "maildates-check-mails");
            Directory.CreateDirectory(folder);
            var day = DateTime.Today.AddDays(5);
            const string office = "\"ABC101 Office\" <office@made-up.example>";
            var invite = $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:d1-55@made-up.example\r\nSUMMARY:Midterm review\r\nLOCATION:DK A\r\n" +
                         $"DTSTART:{day:yyyyMMdd}T100000\r\nDTEND:{day:yyyyMMdd}T113000\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
            File.WriteAllText(Path.Combine(folder, "d1.eml"),
                MadeUpMail("d1-55@made-up.example", office, "ABC101 midterm review", "invite.ics", "text/calendar", Encoding.UTF8.GetBytes(invite)));
            File.WriteAllText(Path.Combine(folder, "d2.eml"),
                MadeUpMail("d2-55@made-up.example", office, "ABC101 final exam", "final.txt", "text/plain",
                    Encoding.UTF8.GetBytes($"ABC101 final exam\nFinal exam: {day:yyyy-MM-dd} 10:00 DK A\nBring your student card.\n")));
            var quiz = day.AddDays(2);
            File.WriteAllText(Path.Combine(folder, "d3.eml"),
                MadeUpMail("d3-55@made-up.example", office, "ABC101 quizzes", "quizzes.txt", "text/plain",
                    Encoding.UTF8.GetBytes($"Quiz 1: {day:yyyy-MM-dd} 09:00 DK B\nQuiz 2: {quiz:yyyy-MM-dd} 09:00 DK B\nLab test: {quiz.AddDays(1):yyyy-MM-dd} 14:00 DK C\n")));
            var setUp = source.SetMailFolder(folder) == MailProblem.None;
            source.MailReadAsync().GetAwaiter().GetResult();
            var cards = source.PendingCard().Items.Where(i => i.Mail is not null).Select(i => i.Mail!).ToList();
            var fromInvite = cards.FirstOrDefault(c => c.Subject.Contains("midterm", StringComparison.Ordinal));
            var fromFile = cards.FirstOrDefault(c => c.Subject.Contains("final exam", StringComparison.Ordinal));
            // R17: the card counted the three items (M16); 认日程 on its file lists them, no model, and the record says so
            var many = cards.FirstOrDefault(c => c.Subject.Contains("quizzes", StringComparison.Ordinal));
            var file = many is null ? null : source.MailFilesOf(many.Key).FirstOrDefault(f => f.Name == "quizzes.txt");
            var listed = file is null ? null
                : source.FindDatesInMailFilesAsync([file.Id], "把「quizzes.txt」里的安排加进日历", "zh").GetAwaiter().GetResult();
            var record = runtime.Sandbox is SandboxStore store ? store.Requests().FirstOrDefault() : null;
            var listOk = many is { DateFrom: { Kind: MailDateFromKind.FileMany, Count: 3 } } && file is { State: MailFileRowState.Taken }
                         && listed is { Stamp.Engine: "program", Choices: [var q1, _, _, "都加（3）", "不加"] } && q1.StartsWith("1. Quiz 1 ", StringComparison.Ordinal)
                         && listed.Answer.StartsWith("认出 3 条安排，要加哪条？", StringComparison.Ordinal) && record?.Model == "program:file";
            Console.WriteLine($"maildates: 认日程 on {file?.Name} ({many?.DateFrom?.Kind} {many?.DateFrom?.Count}): '{listed?.Answer.Split('\n')[0]}' " +
                              $"[{string.Join(" | ", listed?.Choices ?? [])}], record {record?.Model}, ok {listOk}");
            // window pass 12-17: a press goes the window's way (a chat line), and its card says it came from the mail's file
            var pressed = listed?.Choices is [_, var second, ..] ? source.AskReplyAsync(second, new AskProgress()).GetAwaiter().GetResult() : null;
            var quiz2 = source.PendingCard().Items.FirstOrDefault(i => i.Heading == "Quiz 2" && i.Origin is not null);
            var tagOk = quiz2 is { Origin: { FileName: "quizzes.txt", Page: 0 } } && quiz2.Tag == PromptLanguage.L("邮件附件", "Mail attachment");
            Console.WriteLine($"maildates: pressed '{pressed?.Answer.Split('\n')[0]}', card '{quiz2?.Heading}' tag '{quiz2?.Tag}' file '{quiz2?.Origin?.FileName}', ok {tagOk}");
            var ok = setUp && listOk && tagOk
                     && fromInvite is { DateFrom: { Kind: MailDateFromKind.Invite, File: "invite.ics" }, Start: "10:00", End: "11:30", Place: "DK A" } && fromInvite.Date == day
                     && fromFile is { DateFrom: { Kind: MailDateFromKind.File, File: "final.txt", Page: 0 }, Start: "10:00", Place: "DK A" } && fromFile.Date == day
                     && fromFile.Evidence?.Contains("Final exam:", StringComparison.Ordinal) == true;
            Console.WriteLine($"maildates: invitation {fromInvite?.DateFrom?.Kind} {fromInvite?.Start}-{fromInvite?.End} {fromInvite?.Place}, " +
                              $"attachment {fromFile?.DateFrom?.Kind} {fromFile?.DateFrom?.File} p.{fromFile?.DateFrom?.Page} {fromFile?.Start} {fromFile?.Place}, ok {ok}");
            return ok;
        }
        catch (Exception e)
        {
            Console.WriteLine("maildates: " + e.GetType().Name + ": " + e.Message);
            return false;
        }
    }
}
