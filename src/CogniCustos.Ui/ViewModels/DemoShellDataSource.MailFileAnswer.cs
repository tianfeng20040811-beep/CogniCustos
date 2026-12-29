using System.Text.RegularExpressions;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

public sealed partial class DemoShellDataSource
{
    /// <summary>
    /// Design 61, R3, for the demo: "座位表在哪" or "where is the seat plan" is answered as the runtime answers it, with the exam mail's
    /// seat plan under the answer and the count of the mail's other files.
    /// </summary>
    private AssistantReply? DemoMailFileAnswer(string instruction)
    {
        if (!Regex.IsMatch(instruction, "座位表|seat(?:ing)?[ _]?plan", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
        var files = MailFilesOf("mail:demo-01");
        if (files.FirstOrDefault(f => f.Name.Contains("seat_plan", StringComparison.OrdinalIgnoreCase)) is not { } seat) return null;
        var zh = Localizer.Current.StartsWith("zh", StringComparison.Ordinal);
        const string sender = "ABC101 Lecturer", subject = "ABC101 Midterm Exam: venue and time";
        var when = zh ? "昨天 16:20" : "yesterday, 16:20";
        var answer = zh ? $"在 {when} {sender} 的邮件《{subject}》里：" : $"It came with the email \"{subject}\" from {sender}, {when}:";
        return new AssistantReply(answer, [])
        {
            Route = new AnswerRoute("mail", "", 1),
            MailFiles = [new MailFileGroupInfo("mail:demo-01", $"{when} · {sender} · {subject}", [seat.Id], files.Count - 1)],
        };
    }
}
