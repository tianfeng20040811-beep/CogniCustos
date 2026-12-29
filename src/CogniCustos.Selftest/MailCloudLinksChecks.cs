using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 55, step 7 (R26): the cloud-drive links of a mail, by rule only (line E's rulings ㉞–㊲ of 12-17), stored with the mail
/// and cleared with its text. Made-up addresses only; nothing is fetched or opened.
/// </summary>
internal static partial class Program
{
    private static string ClSaid(IEnumerable<MailCloudLink> links) =>
        "[" + string.Join(" | ", links.Select(l => $"{MailCloudLinks.DriveOf(l.Url)}: {l.Name ?? "(no name)"}")) + "]";

    private static async Task MailCloudLinksChecksAsync()
    {
        await Check("mail cloud links (R26): a share of OneDrive, SharePoint, Google Drive or Dropbox counts; a drive's home page, help, settings, a form, another site or http does not", () =>
        {
            string[] shares =
            [
                "https://1drv.ms/b/s!AbCdEf-made-up", "https://onedrive.live.com/?cid=ABC&id=ABC%21123&authkey=made-up",
                "https://onedrive.live.com/redir?resid=ABC!123", "https://abc-my.sharepoint.com/:b:/g/personal/lecturer_abc_example/EaBcD?e=x1",
                "https://abc.sharepoint.com/sites/ABC101/Shared%20Documents/notes.pdf", "https://drive.google.com/file/d/1AbC-made-up/view?usp=sharing",
                "https://drive.google.com/drive/folders/1AbC-made-up", "https://drive.google.com/drive/u/0/folders/1AbC-made-up",
                "https://drive.google.com/open?id=1AbC-made-up", "https://docs.google.com/document/d/1AbC-made-up/edit",
                "https://docs.google.com/spreadsheets/u/1/d/1AbC-made-up/edit", "https://www.dropbox.com/scl/fi/abc123/Week%205%20notes.pdf?rlkey=x&dl=0",
                "https://www.dropbox.com/s/abc123/slides.pptx?dl=0", "https://db.tt/AbC123", "https://paper.dropbox.com/doc/Group-notes--abc123",
            ];
            string[] others =
            [
                "http://1drv.ms/b/s!AbCdEf-made-up", "https://onedrive.live.com/", "https://onedrive.live.com/about/en-gb/",
                "https://abc.sharepoint.com/", "https://drive.google.com/", "https://drive.google.com/drive/my-drive",
                "https://drive.google.com/settings/notifications", "https://docs.google.com/forms/d/e/1FAIpQL-made-up/viewform",
                "https://docs.google.com/document/u/0/", "https://www.dropbox.com/", "https://www.dropbox.com/login",
                "https://help.dropbox.com/share/view-only-access", "https://www.dropbox.com/home/Class", "https://onedrive-share.example.com/s/abc",
                "https://sharepoint.com.example.net/:b:/g/x", "https://zoom.us/j/123456789", "not an address",
            ];
            var missed = shares.Where(u => MailCloudLinks.DriveOf(u) is null).ToList();
            var letIn = others.Where(u => MailCloudLinks.DriveOf(u) is not null).ToList();
            var drives = string.Join(",", new[] { shares[0], shares[3], shares[5], shares[11] }.Select(MailCloudLinks.DriveOf));
            Console.WriteLine($"      missed {missed.Count} [{string.Join(" ", missed)}]; let in {letIn.Count} [{string.Join(" ", letIn)}]; drives {drives}");
            return Task.FromResult(missed.Count == 0 && letIn.Count == 0 && drives == "OneDrive,SharePoint,Google Drive,Dropbox");
        });

        await Check("mail cloud links (R26): an odd host in a mail (punycode, a letter outside ASCII, a port, a trailing dot, a bare IP) never stops the read", () =>
        {
            string[] odd =
            [
                "https://xn--.sharepoint.com/:b:/g/x", "https://xn--zz-.1drv.ms/b/s!x", "https://ex\u00e4mple-my.sharepoint.com/:b:/g/personal/x",
                "https://1drv.ms:8443/b/s!AbC", "https://1drv.ms./b/s!AbC", "https://drive.google.com.:443/file/d/1AbC/view",
                "https://[::1]/s/abc", "https://127.0.0.1/s/abc", "https://www.dropbox.com/s/%ZZ/bad%20escape.pdf",
                "https://xn--80ak6aa92e.com/s/abc", "https://\u0434\u0440\u043e\u043f.com/s/abc",
            ];
            var drives = new List<string>();
            var thrown = new List<string>();
            foreach (var u in odd)
            {
                try
                {
                    drives.Add(MailCloudLinks.DriveOf(u) ?? "-");
                }
                catch (Exception e)
                {
                    thrown.Add($"{u}: {e.GetType().Name}");
                }
            }

            IReadOnlyList<MailCloudLink> found = [];
            try
            {
                found = MailCloudLinks.Find([string.Concat(odd.Select(u => $"<a href=\"{u}\">here</a> "))], odd);
            }
            catch (Exception e)
            {
                thrown.Add($"Find: {e.GetType().Name}");
            }

            Console.WriteLine($"      drives [{string.Join(" ", drives)}]; found {found.Count}; thrown [{string.Join("; ", thrown)}]");
            return Task.FromResult(thrown.Count == 0 && found.Count <= 10);
        });

        await Check("mail cloud links (R26): the HTML's links keep their words, plain addresses follow, one per address; a safe link is opened; a comment, a form and a bare site are left out", () =>
        {
            var inner = "https://abc-my.sharepoint.com/:p:/g/personal/lecturer_abc_example/EfGh?e=y2";
            var safe = "https://apc01.safelinks.protection.outlook.com/?url=" + Uri.EscapeDataString(inner) + "&amp;data=05%7C02%7C&amp;reserved=0";
            var html = "<html><head><style>a{color:blue}</style><title>x</title></head><body>"
                       + "<p>Slides: <a href=\"https://drive.google.com/file/d/1AbC-made-up/view?usp=sharing\">Week 5 slides</a></p>"
                       + $"<p>Recording: <a class=x href='{safe}'><img src=\"cid:icon\"> Lecture <b>5</b>\n recording</a></p>"
                       + "<p>Notes <a href=\"https://www.dropbox.com/scl/fi/abc123/Week%205%20notes.pdf?rlkey=x&amp;dl=0\">here</a>.</p>"
                       + "<!-- <a href=\"https://1drv.ms/b/s!Hidden-made-up\">old link</a> -->"
                       + "<p>Form: <a href=\"https://docs.google.com/forms/d/e/1FAIpQL-made-up/viewform\">Feedback form</a></p>"
                       + "<p><a href=https://1drv.ms/f/s!Folder-made-up>https://1drv.ms/f/s!Folder-made-up</a></p></body></html>";
            string[] plain =
            [
                "https://drive.google.com/file/d/1AbC-made-up/view?usp=sharing", "https://1drv.ms/x/s!Plain-made-up.", "https://onedrive.live.com/",
            ];
            var found = MailCloudLinks.Find([html], plain);
            var want = new (string Url, string? Name)[]
            {
                ("https://drive.google.com/file/d/1AbC-made-up/view?usp=sharing", "Week 5 slides"),
                (inner, "Lecture 5 recording"),
                ("https://www.dropbox.com/scl/fi/abc123/Week%205%20notes.pdf?rlkey=x&dl=0", "Week 5 notes.pdf"),
                ("https://1drv.ms/f/s!Folder-made-up", null),
                ("https://1drv.ms/x/s!Plain-made-up", null),
            };
            var same = found.Count == want.Length && found.Zip(want).All(p => p.First.Url == p.Second.Url && p.First.Name == p.Second.Name);
            Console.WriteLine($"      found {found.Count} {ClSaid(found)}");
            return Task.FromResult(same);
        });

        await Check("mail cloud links (R26): a later link with words names one listed before without; words that only say how to use a link do not; at most ten", () =>
        {
            var html = "<p><a href=\"https://1drv.ms/b/s!Twice-made-up\">https://1drv.ms/b/s!Twice-made-up</a></p>"
                       + "<p><a href=\"https://1drv.ms/b/s!Twice-made-up\">Tutorial 3 answers</a></p>"
                       + "<p><a href=\"https://drive.google.com/file/d/Generic-made-up/view\">Click here</a> or <a href=\"https://1drv.ms/b/s!Generic2\">点这里</a></p>";
            var named = MailCloudLinks.Find([html], []);
            var many = MailCloudLinks.Find([], Enumerable.Range(1, 12).Select(i => $"https://1drv.ms/b/s!Many-{i:00}").ToList());
            var ok = named.Count == 3 && named[0].Name == "Tutorial 3 answers" && named[1].Name is null && named[2].Name is null
                     && many.Count == MailCloudLinks.Most && many[^1].Url.EndsWith("Many-10", StringComparison.Ordinal);
            Console.WriteLine($"      named {ClSaid(named)}; of 12: {many.Count}, last {many.LastOrDefault()?.Url}");
            return Task.FromResult(ok);
        });

        await Check("mail cloud links (R26): a mail read whole gives them from both versions, the plain text unchanged; a plain-only mail gives its address", () =>
        {
            var mail = string.Join("\r\n",
                "From: ABC123 Lecturer <lecturer@cs.example.edu>", "Subject: ABC123 week 5", "MIME-Version: 1.0",
                "Content-Type: multipart/alternative; boundary=\"alt\"", "",
                "--alt", "Content-Type: text/plain; charset=utf-8", "",
                "Dear students,", "", "The slides are here: Week 5 slides <https://abc-my.sharepoint.com/:p:/g/personal/lecturer_abc_example/EfGh?e=y2>", "",
                "Fill in the feedback form: https://docs.google.com/forms/d/e/1FAIpQL-made-up/viewform", "", "ABC123 Lecturer",
                "--alt", "Content-Type: text/html; charset=utf-8", "",
                "<html><body><p>Dear students,</p><p>The slides are here: <a href=\"https://abc-my.sharepoint.com/:p:/g/personal/lecturer_abc_example/EfGh?e=y2\">Week 5 slides</a></p>"
                + "<p>Fill in the feedback form: <a href=\"https://docs.google.com/forms/d/e/1FAIpQL-made-up/viewform\">feedback form</a></p><p>ABC123 Lecturer</p></body></html>",
                "--alt--", "");
            var parsed = MailMessageParser.Parse(mail);
            var plainOnly = MailMessageParser.Parse(string.Join("\r\n",
                "From: Study Group <study.group@example.org>", "Subject: Notes", "Content-Type: text/plain; charset=utf-8", "",
                "Our notes: https://www.dropbox.com/s/abc123/group%20notes.docx?dl=0, see you.", ""));
            var ok = parsed.CloudLinks is [{ Name: "Week 5 slides" } one] && MailCloudLinks.DriveOf(one.Url) == MailCloudLinks.SharePoint
                     && !parsed.BodyWasHtml && parsed.Body.Contains("Week 5 slides <https://", StringComparison.Ordinal)
                     && parsed.LinkHosts.Contains("abc-my.sharepoint.com")
                     && plainOnly.CloudLinks is [{ Name: "group notes.docx" } note] && note.Url == "https://www.dropbox.com/s/abc123/group%20notes.docx?dl=0";
            Console.WriteLine($"      whole {ClSaid(parsed.CloudLinks)}; plain only {ClSaid(plainOnly.CloudLinks)}; hosts [{string.Join(", ", parsed.LinkHosts)}]");
            return Task.FromResult(ok);
        });

        await Check("mail cloud links (R26): stored with the mail and read back as they were; cleared with the mail's text (line E's ruling 34); a row without any reads as none", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "cloud55-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(own);
            var db = Path.Combine(own, "cloud.db");
            try
            {
                var log = new MailLog(db);
                MailFacts Row(string key, string artifact, IReadOnlyList<MailCloudLink> links) =>
                    new(key, 1, artifact, "folder", "made-up", "", "ABC123 week 5", "ABC123 Lecturer", "lecturer@cs.example.edu",
                        DateTimeOffset.Now, "The slides are here.", [], false, false, "routine", "notice",
                        null, null, null, null, null, "none", null, null, null, null) { CloudLinks = links };
                MailCloudLink[] two =
                [
                    new("https://abc-my.sharepoint.com/:p:/g/personal/lecturer_abc_example/EfGh?e=y2", "Week 5 slides"),
                    new("https://1drv.ms/f/s!Folder-made-up", null),
                ];
                log.Add(Row("cloud-1", "raw-1", two));
                log.Add(Row("cloud-2", "raw-2", []));
                var back = log.ByKey("cloud-1");
                var none = log.ByKey("cloud-2");
                var cleared = log.ClearText(["raw-1"]);
                var after = log.ByKey("cloud-1");
                var ok = back is { } b && b.CloudLinks.SequenceEqual(two) && none is { CloudLinks.Count: 0 } && cleared == 1 && after is { CloudLinks.Count: 0 };
                Console.WriteLine($"      back {ClSaid(back?.CloudLinks ?? [])}; none {none?.CloudLinks.Count}; cleared {cleared}, after {after?.CloudLinks.Count}");
                return Task.FromResult(ok);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}
