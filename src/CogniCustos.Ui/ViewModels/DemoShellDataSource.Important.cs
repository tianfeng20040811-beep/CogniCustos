using System.Text.RegularExpressions;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 28 in the sample: an in-memory important-senders list over the eight made-up mails of design 7.3.
/// The sample has no model, so every mail is sorted by rule and says no summary is written (no made-up AI text).
/// </summary>
public sealed partial class DemoShellDataSource
{
    private readonly List<string> _important = [];
    private DateTime? _importantSince;

    /// <summary>Tests: the next digest round holds until set.</summary>
    public TaskCompletionSource? MailDigestGate { get; set; }

    /// <summary>Tests: how many digest rounds ran.</summary>
    public int MailDigestRuns { get; private set; }

    public IReadOnlyList<string> ImportantSenders() => _important.ToList();

    /// <summary>Tests: the reply tasks proposed in the sample (title by mail key).</summary>
    public Dictionary<string, string> ReplyTasks { get; } = new(StringComparer.Ordinal);

    public string? ProposeReplyTask(string mailKey, string title)
    {
        ReplyTasks[mailKey] = title;
        return null;
    }

    /// <summary>Tests: a summary every listed mail has, in this language (the sample has no model, so it has none); null when there is none.</summary>
    public (string Text, string Language)? MailSummaryForTests { get; set; }

    /// <summary>Tests: what a rewrite brings back; null fails.</summary>
    public string? MailRewriteForTests { get; set; }

    public Task<MailListedInfo?> RewriteMailSummaryAsync(string mailKey, CancellationToken ct = default) =>
        Task.FromResult(MailRewriteForTests is { } text && ListedDemo().FirstOrDefault(x => KeyOf(x.Mail) == mailKey) is { Info: { } info }
            ? info with { Summary = text, SummaryState = MailSummaryState.Ready, SummaryLanguage = CogniCustos.Ui.Localization.Localizer.Current } : null);

    public DateTime? ImportantSince() => _importantSince;

    public ImportantAddResult AddImportantSender(string raw)
    {
        var entry = (raw ?? string.Empty).Trim();
        if (entry.StartsWith('@')) entry = entry.ToLowerInvariant();
        else if (entry.Contains('@')) entry = entry.ToLowerInvariant();
        var ok = entry.StartsWith('@') ? Regex.IsMatch(entry, @"^@[a-z0-9-]+(\.[a-z0-9-]+)+$")
            : entry.Contains('@') ? Regex.IsMatch(entry, @"^[^@\s]+@[a-z0-9-]+(\.[a-z0-9-]+)+$")
            : entry.Length is >= 2 and <= 64;
        if (!ok) return ImportantAddResult.Bad;
        if (_important.Any(e => string.Equals(e, entry, StringComparison.OrdinalIgnoreCase))) return ImportantAddResult.Same;
        if (_notRead.Contains(entry)) return ImportantAddResult.NotRead;
        if (_important.Count >= 20) return ImportantAddResult.Full;
        _important.Add(entry);
        _importantSince ??= DateTime.Today.AddDays(-30);
        return ImportantAddResult.Added;
    }

    /// <summary>Design 48, 4-6 d: the demo mails have tags (off until a scene turns it on: the demo mails are a course's own).</summary>
    public bool ShowMailTags { get; set; }

    private readonly List<string> _trusted = [];

    public IReadOnlyList<string> TrustedMailSenders() => _trusted.ToList();

    public bool TrustMailSender(string address)
    {
        if (!address.Contains('@')) return false;
        if (!_trusted.Contains(address)) _trusted.Add(address);
        return true;
    }

    public bool ForgetTrustedMailSender(string address) => _trusted.Remove(address);

    private MailDoubt DemoDoubt(DemoMailSet.DemoMail mail) => !ShowMailTags || _trusted.Contains(mail.SenderAddress) ? MailDoubt.None
        : mail.File switch { "04-urgent.eml" => MailDoubt.Suspicious, "03-registration.eml" => MailDoubt.Ad, _ => MailDoubt.None };

    private bool _mailWatch;

    public bool MailWatch() => _mailWatch;

    public void SetMailWatch(bool on) => _mailWatch = on;

    private readonly List<string> _notRead = [];

    public IReadOnlyList<string> NotReadSenders() => _notRead.ToList();

    public NotReadAddResult AddNotReadSender(string raw)
    {
        var entry = (raw ?? string.Empty).Trim().ToLowerInvariant();
        if (!Regex.IsMatch(entry, @"^[^@\s]*@[a-z0-9-]+(\.[a-z0-9-]+)+$")) return NotReadAddResult.Bad;
        if (_notRead.Contains(entry)) return NotReadAddResult.Same;
        if (_important.Contains(entry)) return NotReadAddResult.Important;
        if (_notRead.Count >= 20) return NotReadAddResult.Full;
        _notRead.Add(entry);
        return NotReadAddResult.Added;
    }

    public bool RemoveNotReadSender(string entry) => _notRead.Remove(entry);

    private readonly List<string> _adWords = [];

    public IReadOnlyList<string> AdWords() => _adWords.ToList();

    public AdWordAddResult AddAdWord(string raw)
    {
        var word = (raw ?? string.Empty).Trim();
        if (word.Length is < 2 or > 20) return AdWordAddResult.Bad;
        if (_adWords.Contains(word, StringComparer.OrdinalIgnoreCase)) return AdWordAddResult.Same;
        if (_adWords.Count >= 30) return AdWordAddResult.Full;
        _adWords.Add(word);
        return AdWordAddResult.Added;
    }

    public bool RemoveAdWord(string word) => _adWords.Remove(word);

    public IReadOnlyList<bool> CanStopReading(IReadOnlyList<(string Name, string Address)> senders) =>
        senders.Select(s => !_notRead.Concat(_important).Any(e => e == s.Address || e.StartsWith('@') && s.Address.EndsWith(e, StringComparison.Ordinal))).ToList();

    public bool RemoveImportantSender(string entry) =>
        _important.RemoveAll(e => string.Equals(e, entry, StringComparison.OrdinalIgnoreCase)) > 0;

    public bool SetImportantSince(DateTime date)
    {
        if (date.Date > DateTime.Today || date.Date < DateTime.Today.AddDays(-180)) return false;
        _importantSince = date.Date;
        return true;
    }

    public IReadOnlyList<MailRecentSender> RecentMailSenders(int limit) =>
        DemoMailSet.For(DateTime.Today).Concat(DemoMailSet.ImportantFor(DateTime.Today))
            .Where(m => !m.SenderAddress.StartsWith("news@", StringComparison.OrdinalIgnoreCase))
            .GroupBy(m => m.SenderAddress, StringComparer.OrdinalIgnoreCase)
            .Select(g => new MailRecentSender(g.First().SenderName, g.Key, g.Count()))
            .OrderByDescending(s => s.Count).ThenBy(s => s.Address, StringComparer.Ordinal)
            .Take(limit).ToList();

    public async Task<MailDigestInfo?> MailDigestAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        MailDigestRuns++;
        if (MailDigestGate is { } gate) await gate.Task.WaitAsync(ct).ConfigureAwait(false);
        var total = _important.Count == 0 ? 0 : ListedDemo().Count;
        progress?.Report((total, total));
        return new MailDigestInfo(total, total, 0, true);
    }

    public IReadOnlyList<MailSenderGroup> MailBySender()
    {
        var since = _importantSince ?? DateTime.Today.AddDays(-30);
        var listed = ListedDemo();
        return _important.Select(entry =>
        {
            var mails = listed.Where(x => x.Entry == entry && x.Mail.Sent >= since)
                .OrderByDescending(x => x.Mail.Sent)
                .Select(x => new MailSenderMail(KeyOf(x.Mail), x.Mail.Subject, x.Mail.Sent, x.Mail.SenderAddress,
                    x.Info.Card == MailCardState.Waiting ? MailVerdict.Card : MailVerdict.Routine, x.Info) { SenderFlagged = DemoFlagged(x.Mail) })
                .ToList();
            return new MailSenderGroup(entry, since, mails.Take(30).ToList(), Math.Max(0, mails.Count - 30));
        }).ToList();
    }

    /// <summary>The first list entry that matches (the order of the list decides, as in Core).</summary>
    private string? ImportantMatch(string name, string address) => _important.FirstOrDefault(e =>
        e.StartsWith('@')
            ? address.EndsWith(e, StringComparison.OrdinalIgnoreCase) || address.EndsWith("." + e[1..], StringComparison.OrdinalIgnoreCase)
            : e.Contains('@') ? string.Equals(e, address, StringComparison.OrdinalIgnoreCase)
            : string.Equals(e, name.Trim(), StringComparison.OrdinalIgnoreCase));

    private List<(string Entry, DemoMailSet.DemoMail Mail, MailListedInfo Info)> ListedDemo()
    {
        var list = new List<(string, DemoMailSet.DemoMail, MailListedInfo)>();
        foreach (var m in DemoMailSet.ImportantFor(DateTime.Today).Concat(DemoMailSet.For(DateTime.Today)))
        {
            if (ImportantMatch(m.SenderName, m.SenderAddress) is not { } entry) continue;
            var expect = m.Expected;
            var topic = expect.Contains("assignment") ? MailTopic.Assignment
                : expect.Contains("exam") ? MailTopic.Exam
                : expect.Contains("change") ? MailTopic.Change
                : expect.Contains("reply") ? MailTopic.Reply
                : MailTopic.Notice;
            var card = expect.StartsWith("card", StringComparison.Ordinal) ? MailCardState.Waiting : MailCardState.None;
            var links = Regex.Matches(m.Body, @"https?://([^/\s]+)").Select(x => x.Groups[1].Value).Distinct().Take(5).ToList();
            list.Add((entry, m, new MailListedInfo(entry, topic, false, MailSummaryForTests?.Text,
                MailSummaryForTests is null ? MailSummaryState.NoModel : MailSummaryState.Ready, null, null, null, links, m.Attachments, card)
                { SummaryLanguage = MailSummaryForTests?.Language }));
        }

        return list;
    }
}
