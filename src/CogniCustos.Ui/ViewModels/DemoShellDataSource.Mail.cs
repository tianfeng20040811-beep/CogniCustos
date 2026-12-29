using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Mail reading in the sample (design 11, 6.7): the folder "demo-mail" holds the six made-up mails; it was read
/// yesterday at 18:40 and mail 01 waits (the old <c>demo-1</c>); 检查邮件 brings 02, 03, 04, a second press nothing new.
/// </summary>
public sealed partial class DemoShellDataSource
{
    internal enum MailDemoRead { News, NothingNew, FolderMissing, FolderEmpty, Failed, Partial }

    /// <summary>What the next read answers (screenshots and tests set it).</summary>
    internal MailDemoRead? MailNextRead { get; set; }

    /// <summary>A read that holds until set (the "reading" screenshot).</summary>
    internal TaskCompletionSource? MailHoldRead { get; set; }

    private bool _mailFolderSet = true;
    private bool _mailReadToday;
    private MailReadResult? _mailLast;
    private readonly HashSet<string> _mailDecided = new(StringComparer.Ordinal);

    private static DateTime MailYesterdayRead => DateTime.Today.AddDays(-1).AddHours(18).AddMinutes(40);

    internal void MailDemoFresh()
    {
        _mailFolderSet = false;
        _mailLast = null;
        _mailReadToday = false;
    }

    internal void MailDemoReturning()
    {
        _mailFolderSet = true;
        _mailLast = null;
        _mailReadToday = false;
    }

    public MailStatusInfo MailStatus()
    {
        var last = _mailLast ?? new MailReadResult("m1", MailYesterdayRead, false, 1, 0, 1, 0, 0, 0, 0, false, MailProblem.None, MailProblem.None, MailNextStep.None);
        var waiting = _mailReadToday
            ? MailCards().Count(c => c.ReadId == "m2")
            : MailCards().Count(c => c.ReadId == "m1");
        return new MailStatusInfo(true, _mailFolderSet ? @"C:\demo\demo-mail" : "", _mailFolderSet ? "demo-mail" : "",
            _mailFolderSet ? 6 : 0, MailProblem.None, false, 0, 0, MailHoldRead is not null, _mailFolderSet ? last : null, waiting);
    }

    public Task<MailReadResult> MailReadAsync(bool recheck, IProgress<(int Done, int Total)> progress, CancellationToken ct = default)
    {
        progress.Report((3, 11));
        return MailReadAsync(ct);
    }

    public async Task<MailReadResult> MailReadAsync(CancellationToken ct = default)
    {
        if (MailHoldRead is { } hold) await hold.Task;
        var now = DateTime.Now;
        var kind = MailNextRead ?? (_mailReadToday ? MailDemoRead.NothingNew : MailDemoRead.News);
        MailNextRead = null;
        MailReadResult result = kind switch
        {
            MailDemoRead.News => new("m2", now, false, 5, 1, 3, 1, 1, 0, 0, false, MailProblem.None, MailProblem.None, MailNextStep.None),
            MailDemoRead.NothingNew => new("m3", now, false, 0, 6, 0, 0, 0, 0, 0, false, MailProblem.None, MailProblem.None, MailNextStep.None),
            MailDemoRead.FolderMissing => new("m4", now, false, 0, 0, 0, 0, 0, 0, 0, false, MailProblem.FolderMissing, MailProblem.None, MailNextStep.OpenSettings),
            MailDemoRead.FolderEmpty => new("m4", now, false, 0, 0, 0, 0, 0, 0, 0, false, MailProblem.FolderEmpty, MailProblem.None, MailNextStep.OpenSettings),
            MailDemoRead.Failed => new("m4", now, false, 0, 0, 0, 0, 0, 0, 0, false, MailProblem.Failed, MailProblem.None, MailNextStep.Retry),
            _ => new("m4", now, false, 2, 4, 1, 1, 0, 1, 0, false, MailProblem.None, MailProblem.ThunderbirdMissing, MailNextStep.OpenSettings),
        };
        if (kind == MailDemoRead.News) _mailReadToday = true;
        _mailLast = result;
        return result;
    }

    public MailProblem SetMailFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            _mailFolderSet = false;
            return MailProblem.None;
        }

        _mailFolderSet = true;
        return MailProblem.None;
    }

    public MailOriginal? MailOriginalOf(string key)
    {
        var today = DateTime.Today;
        var mail = DemoMailSet.For(today).FirstOrDefault(m => KeyOf(m) == key);
        if (mail is null) return null;
        var body = mail.Html ? HtmlText(mail.Body) : mail.Body.Trim();
        return new MailOriginal(key, mail.Subject, mail.SenderName, mail.SenderAddress, mail.Sent, MailSourceKind.Folder, "demo-mail", "",
            mail.Attachments, body, mail.Html, false)
            { SenderFlagged = DemoFlagged(mail), Marked = DemoMarked(mail), CloudLinks = MailCloudLinksOf(key).Count };
    }

    private Dictionary<string, List<MailCloudLinkInfo>>? _cloudLinks;

    /// <summary>
    /// Design 55, R26: the cloud-drive links of each mail, by its key: the exam mail of the demo set shares a OneDrive folder; the
    /// advert's would show nowhere, so it has none here. Tests may put links of their own.
    /// </summary>
    public Dictionary<string, List<MailCloudLinkInfo>> CloudLinks => _cloudLinks ??= DemoMailSet.For(DateTime.Today)
        .Where(m => m.Links.Count > 0 && !DemoAdvert(m))
        .ToDictionary(KeyOf, m => m.Links
            .Select(l => LinkView.Valid(l.Url) is { } u ? new MailCloudLinkInfo(u.AbsoluteUri, u.IdnHost, l.Drive, l.Words, LinkView.First) : null)
            .OfType<MailCloudLinkInfo>().ToList(), StringComparer.Ordinal);

    /// <summary>R26: a mail's cloud-drive links; a site the student trusted opens at once (design 26, R18).</summary>
    public IReadOnlyList<MailCloudLinkInfo> MailCloudLinksOf(string mailKey) => CloudLinks.TryGetValue(mailKey, out var links)
        ? links.Select(l => TrustedLinkHosts.Contains(l.Host.ToLowerInvariant()) ? l with { Ask = LinkView.No } : l).ToList()
        : [];

    /// <summary>Design 55, R18, R19 (ruling ㉗): the demo's advertisement shows neither its mark nor its highlight.</summary>
    private static bool DemoAdvert(DemoMailSet.DemoMail mail) => mail.Expected.Contains("(promo)", StringComparison.Ordinal);

    private static bool DemoFlagged(DemoMailSet.DemoMail mail) => mail.Flag is not null && !DemoAdvert(mail);

    private static IReadOnlyList<string> DemoMarked(DemoMailSet.DemoMail mail) => DemoAdvert(mail) ? [] : mail.Marked;

    private static string KeyOf(DemoMailSet.DemoMail mail) => "mail:demo-" + mail.File[..2];

    /// <summary>The sample's HTML mail as plain text: the same rule as the reader (no tags, no addresses, no script).</summary>
    private static string HtmlText(string html)
    {
        var text = System.Text.RegularExpressions.Regex.Replace(html, @"<(head|script|style)\b[^>]*>.*?</\1\s*>", " ",
            System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"</p\s*>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"<[^>]+>", "");
        return System.Text.RegularExpressions.Regex.Replace(text, @"[ \t]*\n[ \t\n]*", "\n").Trim();
    }

    /// <summary>Design 11, F10: yesterday's read found 01; today's found 02–06 (three cards, one routine, one advert).</summary>
    public IReadOnlyList<MailReadItem> MailReadItems(string readId, int limit)
    {
        var mails = DemoMailSet.For(DateTime.Today);
        var listed = ListedDemo();
        MailReadItem Item(int i, MailVerdict v) =>
            new(KeyOf(mails[i]), mails[i].Subject, mails[i].SenderName, mails[i].SenderAddress, mails[i].Sent,
                v == MailVerdict.Promo && listed.Any(x => x.Mail.File == mails[i].File) ? MailVerdict.Routine : v, mails[i].Attachments.Count)
            {
                Listed = listed.FirstOrDefault(x => x.Mail.File == mails[i].File).Info, SenderFlagged = DemoFlagged(mails[i]),
                CloudLinks = MailCloudLinksOf(KeyOf(mails[i])).Count, // design 55, R26
                Doubt = v == MailVerdict.Promo ? MailDoubt.None : DemoDoubt(mails[i]),
            };
        return readId switch
        {
            "m1" => [Item(0, MailVerdict.Card)],
            "m2" => new[] { Item(1, MailVerdict.Card), Item(2, MailVerdict.Card), Item(3, MailVerdict.Card), Item(4, MailVerdict.Promo), Item(5, MailVerdict.Routine) }
                .Take(limit).ToList(),
            _ => [],
        };
    }

    /// <summary>The waiting mail cards: 01 from yesterday's read; 02–04 after today's.</summary>
    private IReadOnlyList<MailCardInfo> MailCards()
    {
        var today = DateTime.Today;
        var mails = DemoMailSet.For(today);
        var list = new List<MailCardInfo>();
        string Preview(string body) => System.Text.RegularExpressions.Regex.Replace(body, @"\s+", " ").Trim() is var p && p.Length > 160 ? p[..160] : p;
        MailCardInfo Card(DemoMailSet.DemoMail m, MailCategory category, bool important, bool hasEvent, DateTime? date, string? start, string? end,
            string? place, DateTime? due, MailTimeKind kind, string? clock, string? evidence, string readId, DateTime readAt) =>
            new(KeyOf(m), m.Subject, m.SenderName, m.SenderAddress, m.Sent, MailSourceKind.Folder, "demo-mail", "",
                Preview(m.Html ? HtmlText(m.Body) : m.Body), m.Attachments, category, important, hasEvent, date, start, end, place, due,
                kind, clock, evidence, false, readId, readAt, false)
            {
                Listed = ListedDemo().FirstOrDefault(x => x.Mail.File == m.File).Info,
                SenderFlagged = DemoFlagged(m), // design 55, R19
                Marked = DemoMarked(m), // design 55, R18
                Doubt = DemoDoubt(m),
            };

        if (!_demoDecided.Contains("demo-1"))
        {
            var edit = _demoEdits.GetValueOrDefault("demo-1");
            var exam = Card(mails[0], MailCategory.Exam, true, true, edit?.Date ?? today.AddDays(6), edit?.Start ?? "09:00", edit?.End ?? "11:00",
                edit is null ? "DK A" : edit.Place.Length == 0 ? null : edit.Place, today.AddDays(6), MailTimeKind.Range, "09:00",
                $"Date : {today.AddDays(6):yyyy-MM-dd} ({today.AddDays(6).ToString("dddd", System.Globalization.CultureInfo.InvariantCulture)})",
                "m1", MailYesterdayRead);
            var shown = edit is null ? exam : exam with { Edited = edit.Date != today.AddDays(6) || edit.Start != "09:00" || edit.End != "11:00" };
            list.Add(ExamDateFrom is null ? shown : shown with { DateFrom = ExamDateFrom });
        }

        if (_mailReadToday)
        {
            var readAt = _mailLast is { ReadId: "m2" } r ? r.At : DateTime.Now;
            foreach (var (mail, i) in mails.Select((m, i) => (m, i)).Where(x => x.i is 1 or 2 or 3))
            {
                if (_mailDecided.Contains(KeyOf(mail))) continue;
                list.Add(i switch
                {
                    1 => Card(mail, MailCategory.Assignment, true, false, null, null, null, null, today.AddDays(9), MailTimeKind.Deadline, "23:59",
                        $"Assignment 2 is due on {today.AddDays(9):yyyy-MM-dd} at 11:59 PM. Submit one PDF through the course portal.", "m2", readAt),
                    2 => Card(mail, MailCategory.Admin, false, false, null, null, null, null, null, MailTimeKind.None, null, null, "m2", readAt),
                    _ => Card(mail, MailCategory.Exam, true, false, null, null, null, null, null, MailTimeKind.None, null, null, "m2", readAt),
                });
            }
        }

        return list;
    }

    /// <summary>The rows of the waiting mail cards for the pending card (demo-1 keeps its old Ref).</summary>
    private IEnumerable<CardItem> MailRows()
    {
        foreach (var card in MailCards())
        {
            var reference = card.Key == "mail:demo-01" ? "demo-1" : card.Key;
            var name = InboxEntry.MailCategoryText(card.Category) + Localizer.Get("Mail.Demo.Colon") + card.Subject;
            var lines = new List<string> { string.Format(Localizer.Get("Mail.Demo.Task"), name) };
            if (card.HasEvent && card.Date is { } d) lines.Add(string.Format(Localizer.Get("Mail.Demo.Entry"), WhenText.Block(d, card.Start, card.End), name));
            // one row per card, like the sample's other items; the second line that would be written goes to the details
            yield return new CardItem(lines[0], string.Empty, null, lines.Count > 1 ? lines[1] : null, tag: Localizer.Get("Card.Tag.Mail"))
            {
                Ref = reference,
                Mail = card,
                Heading = card.Subject,
            };
        }
    }

    private bool MailDecided(CardItem item)
    {
        if (item.Mail is not { } mail || mail.Key == "mail:demo-01") return false;
        _mailDecided.Add(mail.Key);
        return true;
    }
}
