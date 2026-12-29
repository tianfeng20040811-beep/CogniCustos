using System.Globalization;
using System.Text;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 55, step 7 (R26): cloud-drive links read through the real bridge: the demo's exam mail shares a OneDrive folder, a made-up
/// lecturer's mail has a SharePoint link and a form but no files, a made-up advert has a Dropbox link. Stored with the mail, shown
/// in the files section except on advertising, counted for the report and the kept text, opened at once after the student trusted
/// the site, cleared with the mail's text and not brought back by reading again (line E's rulings ㉞–㊲ of 12-17). Nothing is
/// fetched or opened.
/// </summary>
internal static partial class SelfCheck
{
    private static string CloudMail(string n, string from, string subject, DateTime sent, string body) =>
        $"From: {from}\r\nTo: student@student.example.edu\r\nSubject: {subject}\r\n"
        + $"Date: {new DateTimeOffset(sent, TimeSpan.FromHours(8)).ToString("ddd, d MMM yyyy HH:mm:ss", CultureInfo.InvariantCulture)} +0800\r\n"
        + $"Message-ID: <cloud-{n}-{sent:yyyyMMdd}@mail.example.edu>\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n"
        + body.Replace("\n", "\r\n");

    private static bool MailCloudLinkBridgeChecks(string root)
    {
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "mail-cloud-check"));
            var source = new RuntimeShellDataSource(runtime);
            var folder = Path.Combine(root, "mail-cloud-mails");
            var today = DateTime.Today;
            DemoMailSet.WriteTo(folder, today);
            var yesterday = today.AddDays(-1).AddHours(10);
            File.WriteAllText(Path.Combine(folder, "07-materials.eml"), CloudMail("07", "\"ABC123 Lecturer\" <lecturer@cs.example.edu>",
                "ABC123 week 5 materials", yesterday,
                "Dear students,\n\nThe week 5 slides are on SharePoint: https://abc-my.sharepoint.com/:p:/g/personal/lecturer_abc_example/EfGh?e=y2\n\n"
                + "Please fill in the feedback form: https://docs.google.com/forms/d/e/1FAIpQL-made-up/viewform\n\nABC123 Lecturer\n"), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(folder, "08-catalogue.eml"), CloudMail("08", "\"Campus Bookstore\" <news@bookstore.example.com>",
                "Bookstore newsletter: 20% off planners", yesterday.AddHours(1),
                "This week only: 20% off all planners at the campus bookstore. Our catalogue: https://www.dropbox.com/s/abc123/catalogue.pdf?dl=0\n"
                + "To unsubscribe from this newsletter, reply STOP.\n"), new UTF8Encoding(false));
            var read = source.SetMailFolder(folder) == MailProblem.None ? source.MailReadAsync().GetAwaiter().GetResult() : null;

            string Key(string n, DateTime day) => n.Length == 2 && n[0] == '0' && int.Parse(n, CultureInfo.InvariantCulture) <= 6
                ? $"mail:demo-{n}-{today:yyyyMMdd}@mail.example.edu" : $"mail:cloud-{n}-{day:yyyyMMdd}@mail.example.edu";
            var examKey = Key("01", today);
            var materialsKey = Key("07", yesterday);
            var advertKey = Key("08", yesterday);

            // 1. stored as the mail gave them: the exam mail's OneDrive folder with its words from the HTML version
            var exam = runtime.Mail.ByKey(examKey);
            var storedOk = exam?.CloudLinks is [{ Url: "https://1drv.ms/f/s!ABC101-past-papers-demo", Name: "ABC101 past papers" }];

            // 2. shown in the files section: the drive, the host the question names, asked first (design 26, R18)
            var examLinks = source.MailCloudLinksOf(examKey);
            var materials = source.MailCloudLinksOf(materialsKey);
            var shownOk = examLinks is [{ Drive: "OneDrive", Host: "1drv.ms", Name: "ABC101 past papers", Ask: LinkView.First }]
                          && materials is [{ Drive: "SharePoint", Host: "abc-my.sharepoint.com", Name: null, Ask: LinkView.First }];

            // 3. the advert keeps its link stored and shows it nowhere, as it shows no files (ruling ㊲)
            var advert = runtime.Mail.ByKey(advertKey);
            var items = read is null ? [] : source.MailReadItems(read.ReadId, 50);
            MailReadItem? Item(string key) => items.FirstOrDefault(i => i.Key == key);
            var advertOk = advert is { Label: "promo", CloudLinks.Count: 1 } && source.MailCloudLinksOf(advertKey).Count == 0
                           && Item(advertKey) is { Verdict: MailVerdict.Promo, CloudLinks: 0 };

            // 4. counted for the report and the kept text; a mail with links and no files still asks for its section
            var asked = new List<string>();
            var report = new MailReportViewModel();
            if (read is not null) report.Open(read, items, _ => { }, key => { asked.Add(key); return null; });
            var examOriginal = source.MailOriginalOf(examKey);
            var countOk = Item(examKey) is { CloudLinks: 1, Attachments: 1 } && Item(materialsKey) is { CloudLinks: 1, Attachments: 0 }
                          && asked.Contains(materialsKey) && asked.Contains(examKey) && !asked.Contains(advertKey)
                          && examOriginal is { CloudLinks: 1 } && examOriginal.Body?.Contains("ABC101 past papers <https://1drv.ms/", StringComparison.Ordinal) == true;

            // 5. a site the student trusted opens at once from then on (design 26, R18)
            source.TrustLinkHost("1drv.ms");
            var trustOk = source.MailCloudLinksOf(examKey) is [{ Ask: LinkView.No }] && source.MailCloudLinksOf(materialsKey) is [{ Ask: LinkView.First }];

            // 6. 清除读到的邮件和网页原文 (design 39, Z3): the links go with the text (ruling ㉞); reading the folder again skips the mails
            //    already read, so they do not come back
            var cleared = source.ClearReadText("（原文已清除）");
            var afterClear = (source.MailCloudLinksOf(examKey).Count, source.MailCloudLinksOf(materialsKey).Count, runtime.Mail.ByKey(examKey)?.CloudLinks.Count,
                source.MailOriginalOf(examKey)?.CloudLinks);
            var again = source.MailReadAsync().GetAwaiter().GetResult();
            var afterAgain = (source.MailCloudLinksOf(examKey).Count, runtime.Mail.ByKey(materialsKey)?.CloudLinks.Count);
            var clearOk = cleared.Ok && afterClear == (0, 0, 0, 0) && again is { NewMails: 0 } && afterAgain == (0, 0);

            var ok = read is { NewMails: 8 } && storedOk && shownOk && advertOk && countOk && trustOk && clearOk;
            Console.WriteLine($"mailcloud: read {read?.NewMails}; stored [{string.Join(" | ", exam?.CloudLinks.Select(l => $"{l.Url} = {l.Name}") ?? [])}]; "
                              + $"shown [{string.Join(" | ", examLinks.Concat(materials).Select(l => $"{l.Drive}/{l.Host}/{l.Name ?? "-"}/{l.Ask}"))}]; "
                              + $"advert {advert?.Label} stored {advert?.CloudLinks.Count} shown {source.MailCloudLinksOf(advertKey).Count} item {Item(advertKey)?.CloudLinks}; "
                              + $"counts exam {Item(examKey)?.CloudLinks}/{Item(examKey)?.Attachments} materials {Item(materialsKey)?.CloudLinks}/{Item(materialsKey)?.Attachments} "
                              + $"report asked {asked.Count} (materials {asked.Contains(materialsKey)}, advert {asked.Contains(advertKey)}) kept {examOriginal?.CloudLinks}; "
                              + $"trusted {trustOk}; cleared {cleared.Ok}/{cleared.Mails} -> {afterClear}, read again {again?.NewMails} -> {afterAgain}; ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"mailcloud: failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
