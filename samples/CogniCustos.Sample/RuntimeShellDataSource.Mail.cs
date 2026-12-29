using System.Globalization;
using System.Net.NetworkInformation;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Mail reading for the interface (design 11, 6.6): translation only. Reading, judging and recording happen in Core;
/// the facts of each card come from the mail ledger, the current values from the proposal itself.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    public MailStatusInfo MailStatus()
    {
        try
        {
            var setup = _rt.GetMailSetup();
            var last = _rt.Mail.LastFinished();
            var waiting = 0;
            if (last is not null)
            {
                var pendingIds = _rt.Gate.Pending().Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
                waiting = _rt.Mail.OfRead(last.ReadId).Count(f => f.ProposalId is { } id && pendingIds.Contains(id));
            }

            var folderProblem = setup.FolderPath.Length == 0 ? MailProblem.None
                : !setup.FolderExists ? MailProblem.FolderMissing
                : setup.FolderFiles == 0 ? MailProblem.FolderEmpty
                : MailProblem.None;
            return new MailStatusInfo(true, setup.FolderPath, setup.FolderName, setup.FolderFiles, folderProblem,
                setup.ThunderbirdOn, setup.ThunderbirdFound, setup.ThunderbirdSelected, setup.Busy,
                last is null ? null : ToResult(last), waiting) { Accounts = setup.Accounts };
        }
        catch (Exception)
        {
            return MailStatusInfo.NotWired with { Available = true };
        }
    }

    public Task<MailReadResult> MailRecheckAsync(CancellationToken ct = default) => ReadMailAsync(true, null, ct);

    public Task<MailReadResult> MailReadAsync(CancellationToken ct = default) => ReadMailAsync(false, null, ct);

    public Task<MailReadResult> MailReadAsync(bool recheck, IProgress<(int Done, int Total)> progress, CancellationToken ct = default) => ReadMailAsync(recheck, progress, ct);

    private async Task<MailReadResult> ReadMailAsync(bool recheck, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
    {
        var outcome = await Task.Run(() => _rt.RunMailReadAsync(ct, recheckRecent: recheck, progress), ct).ConfigureAwait(false);
        return ToResult(outcome);
    }

    public MailProblem SetMailFolder(string? path) => _rt.SetMailFolder(path) switch
    {
        MailTrouble.None => MailProblem.None,
        MailTrouble.FolderMissing => MailProblem.BadFolder,
        _ => MailProblem.OwnFolder,
    };

    /// <summary>Design 11, F10: the mails one read newly found and what became of each.</summary>
    public IReadOnlyList<MailReadItem> MailReadItems(string readId, int limit)
    {
        if (!readId.StartsWith('m') || !long.TryParse(readId[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) return [];
        var adWords = _rt.AdWordList; // design 48, 4-6 c
        var (trusted, important) = (_rt.TrustedMailSenders, _rt.ImportantSenderList);
        return _rt.Mail.OfRead(id, limit)
            .Select(f => new MailReadItem(f.Key, f.Subject, f.SenderName, f.SenderAddress, f.SentAt?.LocalDateTime, VerdictOf(f), f.Attachments.Count)
                { Listed = ListedOf(f), SenderFlagged = FlagShown(f), CloudLinks = CloudLinksShown(f).Count,
                    AdWord = f.Label == "promo" ? Core.AdWords.Match(adWords, f.Subject, f.SenderName) : null, Doubt = DoubtOf(f, trusted, important) })
            .ToList();
    }

    /// <summary>Design 55, R19 (line E's ruling ㉗ of 12-17): the sender's mark shows, except on advertising.</summary>
    private static bool FlagShown(MailFacts f) => f.SenderFlag == "high" && f.Label != "promo";

    /// <summary>Design 55, R18 (ruling ㉗): what the sender marked, except on advertising.</summary>
    private static IReadOnlyList<string> MarkedShown(MailFacts f) => f.Label == "promo" ? [] : f.Marked;

    /// <summary>
    /// Design 55, R26 (line E's rulings ㉞, ㉟ of 12-17): the stored cloud-drive links still a drive's share when checked again,
    /// except on advertising, which shows no files either.
    /// </summary>
    private static IReadOnlyList<(Uri Uri, string Drive, string? Name)> CloudLinksShown(MailFacts f) => f.Label == "promo"
        ? []
        : f.CloudLinks.Select(l => MeetingLinks.Valid(l.Url) is { } u && MailCloudLinks.DriveOf(u) is { } drive ? (u, drive, l.Name) : default)
            .Where(l => l.u is not null).Select(l => (l.u, l.drive, l.Name)).ToList();

    /// <summary>R26: a mail's cloud-drive links for the files section; a site the student trusted opens at once (design 26, R18).</summary>
    public IReadOnlyList<MailCloudLinkInfo> MailCloudLinksOf(string mailKey)
    {
        if (_rt.Mail.ByKey(mailKey) is not { } facts) return [];
        var trusted = TrustedHosts();
        return CloudLinksShown(facts).Select(l => new MailCloudLinkInfo(l.Uri.AbsoluteUri, l.Uri.IdnHost, l.Drive, l.Name, MeetingLinks.Ask(l.Uri, trusted)))
            .ToList();
    }

    private static MailVerdict VerdictOf(MailFacts f) => f.SkipReason switch
    {
        "duplicate" => MailVerdict.Duplicate,
        "old" => MailVerdict.Old,
        "past" => MailVerdict.Past,
        "before" => MailVerdict.Before,
        "same" => MailVerdict.Same, // design 48, 4-4
        "changed" => MailVerdict.Changed,
        _ when f.ProposalId is not null => MailVerdict.Card,
        _ when f.Label == "promo" => MailVerdict.Promo,
        _ => MailVerdict.Routine,
    };

    // ---------- design 28: important senders ----------

    /// <summary>R21, R22: a ledger row from an important sender as the interface sees it; null for any other mail.</summary>
    private MailListedInfo? ListedOf(MailFacts f)
    {
        if (f.ImpSender is not { } entry) return null;
        var topic = f.Topic switch
        {
            "assignment" => MailTopic.Assignment,
            "exam" => MailTopic.Exam,
            "change" => MailTopic.Change,
            "reply" => MailTopic.Reply,
            _ => MailTopic.Notice,
        };
        var state = f.Summary is { Length: > 0 } ? MailSummaryState.Ready
            : _rt.MailDigestModel is null ? MailSummaryState.NoModel
            : f.DigestTries >= 2 ? MailSummaryState.None
            : MailSummaryState.Waiting;
        var card = f.ProposalId is { Length: > 0 } id && f.SkipReason is null or "duplicate" or "changed"
            ? _rt.Gate.Get(id) switch
            {
                { Status: ProposalStatus.Pending } => MailCardState.Waiting,
                { Status: ProposalStatus.Approved } => MailCardState.Confirmed,
                { Status: ProposalStatus.Rejected, UndoneAt: not null } => MailCardState.Undone, // design 48, 4-3
                { Status: ProposalStatus.Rejected } => MailCardState.Dismissed,
                _ => MailCardState.None,
            }
            : MailCardState.None;
        var time = f.FoundClock is { } clock ? clock + (f.FoundEnd is { } end ? "–" + end : string.Empty) : null;
        return new MailListedInfo(entry, topic, f.TopicBy == "model", f.Summary, state, f.FoundDate, time, f.FoundPlace, f.LinkHosts, f.Attachments, card,
            AiOrderOf(f)) { SummaryLanguage = f.SummaryLang };
    }

    public async Task<MailListedInfo?> RewriteMailSummaryAsync(string mailKey, CancellationToken ct = default) =>
        await _rt.RewriteMailSummaryAsync(mailKey, ct).ConfigureAwait(false) && _rt.Mail.ByKey(mailKey) is { } f ? ListedOf(f) : null;

    private readonly Dictionary<string, bool> _aiOrder = new(StringComparer.Ordinal);

    /// <summary>Design 39 Z6: the mail has a line giving an order to an AI (its text is read once per mail).</summary>
    private bool AiOrderOf(MailFacts f)
    {
        lock (_aiOrder)
            if (_aiOrder.TryGetValue(f.Key, out var known)) return known;
        var body = (f.ArtifactId is { } id ? _rt.Raw.ReadText(id) : null) ?? f.Preview;
        var found = MailDigest.HasAiOrder(f.Subject + "\n" + body);
        lock (_aiOrder) _aiOrder[f.Key] = found;
        return found;
    }

    public IReadOnlyList<string> ImportantSenders() => _rt.ImportantSenderList;

    public DateTime? ImportantSince() => _rt.ImportantSince;

    public ImportantAddResult AddImportantSender(string raw) => _rt.AddImportantSender(raw) switch
    {
        ImportantSenderAdd.Added => ImportantAddResult.Added,
        ImportantSenderAdd.Full => ImportantAddResult.Full,
        ImportantSenderAdd.Same => ImportantAddResult.Same,
        ImportantSenderAdd.NotRead => ImportantAddResult.NotRead,
        _ => ImportantAddResult.Bad,
    };

    public bool RemoveImportantSender(string entry) => _rt.RemoveImportantSender(entry);

    // design 48, 4-6 a
    public bool MailWatch() => _rt.MailWatchOn;

    public void SetMailWatch(bool on) => _rt.SetMailWatch(on);

    public Task<bool> MailArrivedAsync(DateTime now, CancellationToken ct = default) => Task.Run(() => _rt.MailArrived(now), ct);

    public async Task<MailReadResult> MailReadArrivedAsync(IProgress<(int Done, int Total)> progress, CancellationToken ct = default) =>
        ToResult(await Task.Run(() => _rt.RunArrivedMailReadAsync(progress, ct), ct).ConfigureAwait(false));

    // design 48, 4-6 b
    public IReadOnlyList<string> NotReadSenders() => _rt.NotReadSenderList;

    public NotReadAddResult AddNotReadSender(string raw) => _rt.AddNotReadSender(raw) switch
    {
        NotReadAdd.Added => NotReadAddResult.Added,
        NotReadAdd.Full => NotReadAddResult.Full,
        NotReadAdd.Same => NotReadAddResult.Same,
        NotReadAdd.Important => NotReadAddResult.Important,
        _ => NotReadAddResult.Bad,
    };

    public bool RemoveNotReadSender(string entry) => _rt.RemoveNotReadSender(entry);

    // design 48, 4-6 c
    public IReadOnlyList<string> AdWords() => _rt.AdWordList;

    public AdWordAddResult AddAdWord(string raw) => _rt.AddAdWord(raw) switch
    {
        AdWordAdd.Added => AdWordAddResult.Added,
        AdWordAdd.Full => AdWordAddResult.Full,
        AdWordAdd.Same => AdWordAddResult.Same,
        _ => AdWordAddResult.Bad,
    };

    public bool RemoveAdWord(string word) => _rt.RemoveAdWord(word);

    // design 48, 4-6 d
    private static MailDoubt DoubtOf(MailFacts facts, IReadOnlyList<string> trusted, IReadOnlyList<string> important) => MailGuess.Shown(facts, trusted, important) switch
    {
        MailGuess.Ad => MailDoubt.Ad,
        MailGuess.Suspicious => MailDoubt.Suspicious,
        _ => MailDoubt.None,
    };

    public async Task<int> MailGuessAsync(CancellationToken ct = default) => (await _rt.GuessNewMailAsync(ct).ConfigureAwait(false))?.Tagged ?? 0;

    public IReadOnlyList<string> TrustedMailSenders() => _rt.TrustedMailSenders;

    public bool TrustMailSender(string address) => _rt.TrustMailSender(address);

    public bool ForgetTrustedMailSender(string address) => _rt.ForgetTrustedMailSender(address);

    public IReadOnlyList<bool> CanStopReading(IReadOnlyList<(string Name, string Address)> senders)
    {
        var (blocked, important) = (_rt.NotReadSenderList, _rt.ImportantSenderList);
        return senders.Select(s => Core.ImportantSenders.Normalize(s.Address) is { Kind: ImportantSenderKind.Address }
            && !Core.NotReadSenders.Blocks(blocked, important, s.Name, s.Address)
            && Core.ImportantSenders.Match(important, s.Name, s.Address) is null).ToList();
    }

    public bool SetImportantSince(DateTime date) => _rt.SetImportantSince(date);

    public IReadOnlyList<MailRecentSender> RecentMailSenders(int limit) =>
        _rt.Mail.RecentSenders(limit).Select(s => new MailRecentSender(s.Name, s.Address, s.Count)).ToList();

    public async Task<MailDigestInfo?> MailDigestAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var result = await _rt.DigestImportantMailAsync(progress, ct).ConfigureAwait(false);
        return result is null ? null : new MailDigestInfo(result.Total, result.Done, result.Summaries, result.Model is null);
    }

    public string? ProposeReplyTask(string mailKey, string title)
    {
        if (_rt.Mail.ByKey(mailKey) is null) return CogniCustos.Ui.Localization.Localizer.Get("Mail.Reply.Gone");
        var name = StoredTitles.Clipped(title.Trim(), 55, SensitiveContentChecker.ClipSafely);
        // one proposal per mail: a second click while the first waits adds nothing, also after the language was switched (12-23)
        if (_rt.Gate.Pending().Any(p => StoredTitles.Show(p.Title) == StoredTitles.Show(name))) return null;
        _rt.Gate.Propose(name, name, BuiltinTools.TargetTasksAdd,
            JsonSerializer.Serialize(new { title = name, due = (string?)null, level = "mid", note = (string?)null }));
        return null;
    }

    /// <summary>R26: the current list's entries, each with its mails since the start date, newest first, at most 30.</summary>
    public IReadOnlyList<MailSenderGroup> MailBySender()
    {
        var list = _rt.ImportantSenderList;
        var since = _rt.ImportantSince ?? DateTime.Today.AddDays(-Core.ImportantSenders.SinceMaxDays);
        var rows = _rt.Mail.ListedSince(since);
        return list.Select(entry =>
        {
            // grouped by the first entry of the current list the sender matches; a mail no entry matches any more is not shown
            var mine = rows.Where(f => Core.ImportantSenders.Match(list, f.SenderName, f.SenderAddress) == entry).ToList();
            // design 55, R19 (ruling ㉙): the ones the sender marked important first, so they are not the ones left out
            var mails = mine.OrderByDescending(FlagShown).Take(30)
                .Select(f => new MailSenderMail(f.Key, f.Subject, f.SentAt?.LocalDateTime, f.SenderAddress, VerdictOf(f), ListedOf(f)!) { SenderFlagged = FlagShown(f) })
                .ToList();
            return new MailSenderGroup(entry, since, mails, Math.Max(0, mine.Count - 30));
        }).ToList();
    }

    public MailOriginal? MailOriginalOf(string key)
    {
        if (_rt.Mail.ByKey(key) is not { } facts) return null;
        string? body = null;
        try
        {
            if (facts.ArtifactId is { } id) body = _rt.Raw.ReadText(id);
        }
        catch (Exception)
        {
            body = null;
        }

        return new MailOriginal(facts.Key, facts.Subject, facts.SenderName, facts.SenderAddress, facts.SentAt?.LocalDateTime,
            SourceKindOf(facts), facts.Mailbox, facts.Folder,
            facts.Attachments, body, facts.WasHtml, facts.Truncated)
            { SenderFlagged = FlagShown(facts), Marked = MarkedShown(facts), CloudLinks = CloudLinksShown(facts).Count };
    }

    private static MailSourceKind SourceKindOf(MailFacts facts) => facts.SourceKind switch
    {
        "thunderbird" => MailSourceKind.Thunderbird,
        "imap" => MailSourceKind.Account,
        _ => MailSourceKind.Folder,
    };

    private MailReadResult ToResult(MailReadOutcome o)
    {
        var problem = Problem(o.Trouble);
        var other = o.Trouble == MailTrouble.None
            ? o.Sources.Where(s => s.Trouble is not (MailTrouble.None or MailTrouble.FolderEmpty)).Select(s => Problem(s.Trouble)).FirstOrDefault()
            : MailProblem.None;
        var offline = false;
        try
        {
            offline = SettingsStore.Load(_rt.SettingsPath).UseThunderbird && !NetworkInterface.GetIsNetworkAvailable();
        }
        catch (Exception)
        {
            offline = false;
        }

        return new MailReadResult(o.ReadId > 0 ? "m" + o.ReadId.ToString(CultureInfo.InvariantCulture) : "", o.At.LocalDateTime, o.Trigger is "daily" or "watch",
            o.NewMails, o.AlreadyRead, o.Cards, o.Routine, o.Promo, o.Unreadable, o.LeftOut - o.Sources.Where(s => s.Kind == "imap").Sum(s => s.LeftOut),
            offline, problem, other, MailReadResult.NextFor(problem != MailProblem.None ? problem : other))
        {
            Rechecked = o.Rechecked, Listed = o.Listed, NotRead = o.Sources.Sum(s => s.NotRead),
            // design 44: an account is named by the part of its address after the @
            Problems = o.Sources.Where(s => s.Trouble != MailTrouble.None && (problem != MailProblem.None || s.Trouble != MailTrouble.FolderEmpty))
                .Select(s => new MailPlaceProblem(Problem(s.Trouble), s.Kind == "imap" ? s.Label : string.Empty)).ToList(),
            Unfinished = o.Sources.Where(s => s.Kind == "imap" && s.LeftOut > 0).Select(s => (s.Label, s.LeftOut)).ToList(),
        };
    }

    private static MailProblem Problem(MailTrouble trouble) => trouble switch
    {
        MailTrouble.None => MailProblem.None,
        MailTrouble.NotSetUp => MailProblem.NotSetUp,
        MailTrouble.FolderMissing => MailProblem.FolderMissing,
        MailTrouble.FolderEmpty => MailProblem.FolderEmpty,
        MailTrouble.NoMailboxSelected => MailProblem.NoMailboxSelected,
        MailTrouble.ThunderbirdMissing => MailProblem.ThunderbirdMissing,
        MailTrouble.Busy => MailProblem.Busy,
        MailTrouble.BadFolder => MailProblem.BadFolder,
        MailTrouble.OwnFolder => MailProblem.OwnFolder,
        MailTrouble.SignInFailed => MailProblem.SignInFailed,
        MailTrouble.ServerUnreachable => MailProblem.ServerUnreachable,
        MailTrouble.CertificateBad => MailProblem.CertificateBad,
        MailTrouble.PasswordMissing => MailProblem.PasswordMissing,
        _ => MailProblem.Failed,
    };

    /// <summary>The mail facts of the waiting proposals; a read that fails leaves the cards generic.</summary>
    private Dictionary<string, MailFacts> MailFactsOf(IReadOnlyList<Proposal> pending)
    {
        try
        {
            return _rt.Mail.ByProposal(pending.Select(p => p.Id)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        }
        catch (Exception)
        {
            return new Dictionary<string, MailFacts>(StringComparer.Ordinal);
        }
    }

    /// <summary>One mail card: a row per change (the details list), the mail's subject as the heading, the facts on each row.</summary>
    private IEnumerable<CardItem> MailRows(Proposal proposal, ProposalPreview preview, MailFacts facts)
    {
        var info = MailCardOf(proposal, preview, facts);
        for (var i = 0; i < preview.Changes.Count; i++)
        {
            var change = preview.Changes[i];
            var row = new CardItem(change.Line, string.Empty, change.Label, null, tag: StoredTitles.Tag(proposal.Tag))
            {
                Ref = proposal.Id,
                Mail = info,
            };
            if (i == 0)
            {
                row.Heading = facts.Subject;
                row.RawId = _rt.Raw.ForProposal(proposal.Id)?.Id; // review T8: design 06 F10 on mail cards too
                (row.LinkHost, row.LinkNote) = LinkFacts(proposal); // design 26, section 4
            }
            yield return row;
        }
    }

    private MailCardInfo MailCardOf(Proposal proposal, ProposalPreview preview, MailFacts facts)
    {
        string? Field(Change c, string name)
        {
            using var doc = JsonDocument.Parse(c.Payload);
            return doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }

        var block = proposal.Changes.FirstOrDefault(c => string.Equals(c.Target, PlannerTools.TargetScheduleAdd, StringComparison.OrdinalIgnoreCase));
        var task = proposal.Changes.FirstOrDefault(c => string.Equals(c.Target, BuiltinTools.TargetTasksAdd, StringComparison.OrdinalIgnoreCase));
        DateTime? Day(string? text) =>
            DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        var date = block is null ? null : Field(block, "date");
        var start = block is null ? null : Field(block, "start");
        var end = block is null ? null : Field(block, "end");
        var place = block is null ? null : Field(block, "place");
        var due = task is null ? null : Field(task, "due");
        // edited: what the proposal holds now is not what the read proposed (R22)
        var edited = (block is not null && (date != facts.ProposedDate || start != facts.ProposedStart || end != facts.ProposedEnd))
                     || (block is null && task is not null && due != facts.ProposedDate);
        var readAt = _rt.Mail.ReadAt(facts.ReadId);
        return new MailCardInfo(facts.Key, facts.Subject, facts.SenderName, facts.SenderAddress, facts.SentAt?.LocalDateTime,
            SourceKindOf(facts), facts.Mailbox, facts.Folder,
            facts.Preview, facts.Attachments, CategoryOf(facts.Category), facts.Category is "exam" or "assignment",
            block is not null, Day(date), start, end, string.IsNullOrWhiteSpace(place) ? null : place, Day(due),
            facts.TimeKind switch { "range" => MailTimeKind.Range, "start" => MailTimeKind.Start, "deadline" => MailTimeKind.Deadline, _ => MailTimeKind.None },
            facts.FoundClock, facts.Evidence, edited, "m" + facts.ReadId.ToString(CultureInfo.InvariantCulture), readAt?.LocalDateTime,
            _rt.Mail.TriggerOf(facts.ReadId) is "daily" or "watch", preview.Ok)
        {
            Listed = ListedOf(facts), DateFrom = DateFromOf(facts.DateFrom), Change = ChangeOf(proposal),
            SenderFlagged = FlagShown(facts), Marked = MarkedShown(facts), // design 55, R18, R19
            Doubt = DoubtOf(facts, _rt.TrustedMailSenders, _rt.ImportantSenderList),
        };
    }

    /// <summary>Design 48, 4-4: what the mail's notice does and, when several entries come close, the entries as buttons (those that are still there).</summary>
    private MailChangeInfo? ChangeOf(Proposal proposal)
    {
        if (NoticeChanges.ToldBy(proposal) is not { } told) return null;
        var kind = told.Kind switch
        {
            ChangeNoticeKind.Cancelled => MailChangeKind.CalledOff,
            ChangeNoticeKind.PutOff => MailChangeKind.PutOff,
            ChangeNoticeKind.Link => MailChangeKind.Link,
            _ => MailChangeKind.Moved,
        };
        var choices = _rt.Notices.AskedAsync(told, DateTime.Today).GetAwaiter().GetResult()
            .Select(t => new MailChangeChoice(t.Key, t.Title, t.Date, t.Start, t.End, t.Key == told.Picked)).ToList();
        // none of them: a new time is something new to add, and what is called off or has another link is only told
        if (choices.Count > 0) choices.Add(new MailChangeChoice(NoticeChanges.New, string.Empty, null, string.Empty, string.Empty, told.Picked == NoticeChanges.New));
        var entry = told.Entry is { } e ? new MailChangeEntry(e.Title, e.WasDate, e.WasStart, e.WasEnd, e.Date, e.Start, e.End) : null;
        return new MailChangeInfo(kind, entry, choices);
    }

    /// <summary>R5: 「改的是哪一条？」 answered on the card. Null when the card holds it now; else what went wrong.</summary>
    public string? PickMailChange(CardItem item, string key)
    {
        if (StillPending(item) is not { } proposal) return PromptLanguage.L("这一条已经处理过了。", "This item has already been decided.");
        return _rt.Notices.PickAsync(proposal.Id, key, DateTime.Today).GetAwaiter().GetResult()
            ? null : CogniCustos.Ui.Localization.Localizer.Get("Mail.Change.EntryGone");
    }

    /// <summary>Design 55, R15, R16: the ledger's note of the file the date came from, for the card's line.</summary>
    internal static MailDateFromInfo? DateFromOf(string? stored) => MailFileDate.FromJson(stored) is { } kept
        ? new MailDateFromInfo(kept.Source switch
        {
            MailDateSource.Invite => MailDateFromKind.Invite,
            MailDateSource.InviteCancelled => MailDateFromKind.InviteCancelled,
            MailDateSource.InviteMany => MailDateFromKind.InviteMany,
            MailDateSource.File => MailDateFromKind.File,
            _ => MailDateFromKind.FileMany,
        }, kept.File, kept.Count, kept.Page, kept.Files, kept.Repeats, kept.ZoneUnknown) { Next = kept.Next, Until = kept.Until }
        : null;

    private static MailCategory CategoryOf(string category) => category switch
    {
        "exam" => MailCategory.Exam,
        "assignment" => MailCategory.Assignment,
        "admin" => MailCategory.Admin,
        "event" => MailCategory.Event,
        _ => MailCategory.Notice,
    };
}
