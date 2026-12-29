using System.Diagnostics;
using System.Text;

namespace CogniCustos.Core;

/// <summary>What one try at a file in a mailbox on the network came to: the file, or why not.</summary>
/// <param name="Outcome">Null when the mail was reached; then <paramref name="File"/> is null only when the mail holds no such content.</param>
public sealed record RemoteCopy(MailTakeOutcome? Outcome, (string Sha256, long Bytes, bool Cut)? File = null);

/// <summary>Design 55, section 7: files of a mail that is not on this computer, taken over a connection.</summary>
public interface IRemoteMails
{
    /// <summary>The mail's bytes are here already (a mail fetched whole in this read): taking a file costs no more network.</summary>
    bool AtHand(string sourceRef);

    /// <summary>Decodes file <paramref name="ord"/> of the mail into <paramref name="target"/>.</summary>
    RemoteCopy Copy(string sourceRef, string mailKey, int ord, Stream target, long maxFileBytes, CancellationToken ct);
}

/// <summary>A source that keeps its connection until its mails were handled (their files are taken over it).</summary>
public interface IHoldsConnection
{
    Task ReleaseAsync();
}

/// <summary>
/// Design 44, step A: the mail accounts read without Thunderbird. Makes one source per account for a read, and takes one file
/// later over a connection of its own (design 55, R27).
/// </summary>
public sealed class ImapMail : IRemoteMails
{
    /// <summary>A file asked for by hand may take long; it stops when nothing has arrived for this long.</summary>
    public static TimeSpan StallLimit { get; set; } = TimeSpan.FromSeconds(30);

    public ImapMail(EmailAccountsService accounts, Func<string, bool> isRead,
        Func<(IReadOnlyList<string> List, DateTime? Since)>? important = null)
    {
        Accounts = accounts;
        IsRead = isRead;
        Important = important ?? (() => ([], null));
    }

    internal EmailAccountsService Accounts { get; }

    internal Func<string, bool> IsRead { get; }

    internal Func<(IReadOnlyList<string> List, DateTime? Since)> Important { get; }

    /// <summary>Design 48, 4-6 b: whether a sender (name, address) is one whose mails are not read: then only the head is fetched.</summary>
    public Func<string, string, bool> NotRead { get; set; } = (_, _) => false;

    /// <summary>R2; self-tests make it small instead of waiting.</summary>
    public Func<ImapBudget> NewBudget { get; set; } = () => new ImapBudget();

    /// <summary>The accounts a read goes to: none while nothing can connect (section 3 (7)), and no Microsoft one (R10).</summary>
    public IReadOnlyList<EmailAccount> Readable() => Accounts.Connector is null
        ? []
        : Accounts.Accounts.Where(a => !ImapRules.IsMicrosoft(a.Address, a.ImapHost)).ToList();

    /// <summary>One source per account. <paramref name="automatic"/>: the read of the day, which leaves out an account that failed to sign in today (R3).</summary>
    public IReadOnlyList<ImapMailSource> Sources(bool automatic)
    {
        var budget = NewBudget();
        return Readable().Select((a, i) => new ImapMailSource(this, a, budget, first: i == 0, automatic)).ToList();
    }

    public bool AtHand(string sourceRef) => false;

    public RemoteCopy Copy(string sourceRef, string mailKey, int ord, Stream target, long maxFileBytes, CancellationToken ct) =>
        CopyAsync(sourceRef, mailKey, ord, target, maxFileBytes, ct).GetAwaiter().GetResult();

    private async Task<RemoteCopy> CopyAsync(string sourceRef, string mailKey, int ord, Stream target, long maxFileBytes, CancellationToken ct)
    {
        if (Accounts.Connector is not { } connector || ImapRules.ReadRef(sourceRef) is not { } at
            || Readable().FirstOrDefault(a => ImapRules.AccountRef(a) == at.Account) is not { } account) return new(MailTakeOutcome.AccountGone);
        if (Accounts.SecretFor(account.Address) is not { Length: > 0 } password) return new(MailTakeOutcome.NoPassword);
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void Moving() => stall.CancelAfter(StallLimit);
        Moving();
        try
        {
            await using var session = await connector.OpenAsync(account, password, stall.Token).ConfigureAwait(false);
            Accounts.SignedIn(account.Address);
            Moving();
            return await CopyFromAsync(session, at.Validity, at.Uid, mailKey, ord, null, target, maxFileBytes, Moving, stall.Token).ConfigureAwait(false);
        }
        catch (ImapException e)
        {
            if (e.Trouble == MailTrouble.SignInFailed) Accounts.SignInFailed(account.Address);
            return new(OutcomeOf(e.Trouble));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(MailTakeOutcome.Unreachable);
        }
    }

    internal static MailTakeOutcome OutcomeOf(MailTrouble trouble) => trouble switch
    {
        MailTrouble.SignInFailed => MailTakeOutcome.SignInFailed,
        MailTrouble.CertificateBad => MailTakeOutcome.CertificateBad,
        MailTrouble.PasswordMissing => MailTakeOutcome.NoPassword,
        MailTrouble.Failed => MailTakeOutcome.Failed,
        _ => MailTakeOutcome.Unreachable,
    };

    /// <summary>
    /// The file out of a mail in this inbox: by its number while that still holds the same mail, else by its Message-ID. A mail up
    /// to <see cref="ImapRules.WholeBytes"/> is walked as an .eml is; of a larger one only the part itself is fetched.
    /// </summary>
    internal static async Task<RemoteCopy> CopyFromAsync(IImapSession session, uint validity, uint uid, string mailKey, int ord, byte[]? raw,
        Stream target, long maxFileBytes, Action? moving, CancellationToken ct)
    {
        if (raw is null)
        {
            var id = MailFileStore.MessageIdOf(mailKey);
            var head = session.Validity == validity ? (await session.HeadsAsync([uid], ct).ConfigureAwait(false)).FirstOrDefault() : null;
            if (head is not null && id is not null && IdOf(head) != id) head = null;
            if (head is null && id is not null)
                foreach (var found in await session.FindAsync(new ImapFind(MessageId: id), ct).ConfigureAwait(false))
                {
                    head = (await session.HeadsAsync([found], ct).ConfigureAwait(false)).FirstOrDefault(h => IdOf(h) == id);
                    if (head is not null) break;
                }

            if (head is null) return new(MailTakeOutcome.MailMissing);
            uid = head.Uid;
            moving?.Invoke();
            if (head.Size <= ImapRules.WholeBytes)
            {
                raw = await session.MailAsync(uid, null, ct).ConfigureAwait(false);
                if (raw.Length == 0) return new(MailTakeOutcome.MailMissing);
            }
        }

        if (raw is not null) return new(null, MailParts.Copy(new MemoryStream(raw, writable: false), ord, target, maxFileBytes, raw.Length, ct));
        var files = MailParts.FilesOf(await session.PartsAsync(uid, ct).ConfigureAwait(false));
        moving?.Invoke();
        if (ord >= files.Count || MailParts.KindOfHeaders(files[ord].Headers).Gone) return new(null);
        await using var body = await session.PartAsync(uid, files[ord].Section, null, moving, ct).ConfigureAwait(false);
        return new(null, MailParts.CopyPart(files[ord].Headers, body, target, maxFileBytes, ct));

        static string IdOf(ImapHead head) => (MailMessageParser.Header(head.Headers, "Message-ID") ?? string.Empty).Trim().Trim('<', '>');
    }
}

/// <summary>
/// Design 44, step A: one mail account's inbox, read over IMAP without a trace: nothing is moved, deleted or marked as read. The
/// mails go the way an .eml goes (their bytes to <see cref="MailMessageParser"/>, their Message-ID as the key), so a mail that
/// also came through Thunderbird counts once.
/// </summary>
public sealed class ImapMailSource : IInfoSource, IMailSourceReport, IRemoteMails, IHoldsConnection
{
    private readonly ImapMail _mail;
    private readonly EmailAccount _account;
    private readonly ImapBudget _budget;
    private readonly bool _first;
    private readonly bool _automatic;
    private readonly string _label;
    private readonly Dictionary<string, byte[]> _whole = new(StringComparer.Ordinal);
    private IImapSession? _session;
    private TimeSpan _used;
    private int _found, _unreadable, _left;
    private MailTrouble _trouble;

    internal ImapMailSource(ImapMail mail, EmailAccount account, ImapBudget budget, bool first, bool automatic)
    {
        (_mail, _account, _budget, _first, _automatic) = (mail, account, budget, first, automatic);
        _label = ImapRules.LabelOf(account);
    }

    public string Kind => "email";

    /// <summary>What the read did so far; a mail whose text is fetched while the mails are handled counts too, so it is asked for afterwards.</summary>
    public MailSourceReport LastReport => new("imap", _label, _found, _unreadable, _left, _trouble);

    /// <summary>R2: the time for this account, or for the whole read, is over.</summary>
    private sealed class OutOfTimeException : Exception;

    public async Task<IReadOnlyList<FetchedItem>> FetchAsync(CancellationToken ct)
    {
        await ReleaseAsync().ConfigureAwait(false);
        if (_first) _budget.Restart();
        (_used, _found, _unreadable, _left, _trouble) = (TimeSpan.Zero, 0, 0, 0, MailTrouble.None);
        var items = new List<FetchedItem>();
        // R3: after a refused password, only the student's own click tries again that day; many wrong tries get an account locked
        if (_automatic && _mail.Accounts.SignInFailedToday(_account.Address))
        {
            _trouble = MailTrouble.SignInFailed;
            return items;
        }

        if (_mail.Accounts.SecretFor(_account.Address) is not { Length: > 0 } password)
        {
            _trouble = MailTrouble.PasswordMissing;
            return items;
        }

        try
        {
            _session = await Timed(c => _mail.Accounts.Connector!.OpenAsync(_account, password, c), ct).ConfigureAwait(false);
            _mail.Accounts.SignedIn(_account.Address);
        }
        catch (ImapException e)
        {
            if (e.Trouble == MailTrouble.SignInFailed) _mail.Accounts.SignInFailed(_account.Address);
            _trouble = e.Trouble;
            return items;
        }
        catch (OutOfTimeException)
        {
            _trouble = MailTrouble.ServerUnreachable;
            return items;
        }

        var seen = new HashSet<uint>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        // R5: the days asked for; R6: at most 50 that were not read yet, and the rest is said. Going past the mails read before
        // means the next read gets on with what this one left, instead of leaving the same ones each day
        await ReadAsync(await FindAsync(new ImapFind(DateTime.Today.AddDays(-_account.LookbackDays), _account.UnreadOnly), ct).ConfigureAwait(false),
            _ => true).ConfigureAwait(false);

        // R6: important senders are looked for by name from the list's start date, up to 50 more
        var (list, since) = _mail.Important();
        if (list.Count > 0 && _trouble == MailTrouble.None && _session is not null)
        {
            var listed = new SortedSet<uint>();
            foreach (var entry in list)
                listed.UnionWith(await FindAsync(new ImapFind(since, From: entry.TrimStart('@')), ct).ConfigureAwait(false));
            listed.ExceptWith(seen);
            await ReadAsync(listed.ToList(), mail => ImportantSenders.Match(list, mail.From.Name, mail.From.Address) is not null
                && (since is null || mail.SentAt is null || mail.SentAt.Value.LocalDateTime.Date >= since.Value.Date)).ConfigureAwait(false);
        }

        _found = items.Count;
        return items;

        // the newest first, a page of heads at a time; the text of the ones not read before
        async Task ReadAsync(IReadOnlyList<uint> uids, Func<ParsedMail, bool> wanted)
        {
            var taken = 0;
            for (var end = uids.Count; end > 0; end -= ImapRules.HeadsAtOnce)
            {
                var page = uids.Skip(Math.Max(0, end - ImapRules.HeadsAtOnce)).Take(Math.Min(end, ImapRules.HeadsAtOnce)).ToList();
                var waiting = page.Count;
                try
                {
                    if (_session is null) throw new OutOfTimeException();
                    var heads = await Timed(c => _session.HeadsAsync(page, c), ct).ConfigureAwait(false);
                    waiting = heads.Count;
                    foreach (var head in heads.OrderByDescending(h => h.Uid))
                    {
                        if (seen.Add(head.Uid) && Head(head) is { } mail && wanted(mail) && keys.Add(ImapRules.KeyOf(mail, _label)))
                        {
                            var key = ImapRules.KeyOf(mail, _label);
                            // R7: a mail read before gives its head only; "check again" and the important senders' list may still ask for its text
                            if (_mail.IsRead(key) || _mail.NotRead(mail.From.Name, mail.From.Address)) items.Add(Item(mail, key) with { Whole = c => LaterAsync(head, key, c) });
                            else if (taken >= ImapRules.PerRead) _left++;
                            else if (await OneAsync(head, key).ConfigureAwait(false) is { } item)
                            {
                                items.Add(item);
                                taken++;
                            }
                        }

                        waiting--;
                    }
                }
                catch (Exception e) when (e is OutOfTimeException or ImapException)
                {
                    // R2: what was read is handled as usual; the rest was not read this time. Nothing at all came: say so
                    _left += waiting + Math.Max(0, end - ImapRules.HeadsAtOnce);
                    if (items.Count == 0 && e is ImapException broken) _trouble = broken.Trouble;
                    await ReleaseAsync().ConfigureAwait(false);
                    return;
                }
            }
        }

        // the server says no to this one mail and is still there: it is counted as unreadable, and the ones behind it are read
        async Task<FetchedItem?> OneAsync(ImapHead head, string key)
        {
            try
            {
                return await WholeAsync(head, key, ct).ConfigureAwait(false);
            }
            catch (ImapException e) when (e.Trouble == MailTrouble.Failed)
            {
                _unreadable++;
                return null;
            }
        }

        async Task<IReadOnlyList<uint>> FindAsync(ImapFind find, CancellationToken token)
        {
            if (_session is not { } session) return [];
            try
            {
                return await Timed(c => session.FindAsync(find, c), token).ConfigureAwait(false);
            }
            catch (ImapException e) when (e.Trouble == MailTrouble.Failed && find.From is not null)
            {
                return []; // this server cannot look for that name; the others are still looked for
            }
            catch (Exception e) when (e is OutOfTimeException or ImapException)
            {
                if (items.Count == 0) _trouble = e is ImapException broken ? broken.Trouble : MailTrouble.ServerUnreachable;
                await ReleaseAsync().ConfigureAwait(false);
                return [];
            }
        }
    }

    /// <summary>A head's lines as a mail without a text; null when they cannot be read.</summary>
    private ParsedMail? Head(ImapHead head)
    {
        try
        {
            return MailMessageParser.Parse(head.Headers.TrimEnd('\r', '\n') + "\n\n");
        }
        catch
        {
            _unreadable++;
            return null;
        }
    }

    private FetchedItem Item(ParsedMail mail, string key) => new("email", _label, mail.Subject, mail.Body, null, key,
        mail.FromRaw.Length > 0 ? mail.FromRaw : null, mail.SentAt?.LocalDateTime, mail, null, _label, "INBOX") { SourceKind = "imap" };

    /// <summary>The whole item of a mail read before, when the read turns out to need it; null when it can no longer be fetched.</summary>
    private async Task<FetchedItem?> LaterAsync(ImapHead head, string key, CancellationToken ct)
    {
        try
        {
            if (_session is not null && await WholeAsync(head, key, ct).ConfigureAwait(false) is { } item) return item;
        }
        catch (ImapException e) when (e.Trouble == MailTrouble.Failed)
        {
            _unreadable++;
            return null;
        }
        catch (Exception e) when (e is OutOfTimeException or ImapException)
        {
            await ReleaseAsync().ConfigureAwait(false);
        }

        _left++;
        return null;
    }

    /// <summary>R8: a mail up to 256 KB whole; of a larger one its header lines and its text, its files listed from the structure.</summary>
    private async Task<FetchedItem?> WholeAsync(ImapHead head, string key, CancellationToken ct)
    {
        var session = _session!;
        var at = ImapRules.RefOf(_account, session.Validity, head.Uid);
        byte[] bytes;
        IReadOnlyList<MailPart>? files;
        var cut = false;
        IReadOnlyList<ImapPart> parts = [];
        if (head.Size > ImapRules.WholeBytes) parts = await Timed(c => session.PartsAsync(head.Uid, c), ct).ConfigureAwait(false);
        if (parts.Count == 0)
        {
            // small, or a server that does not say what a mail is made of: then its first 256 KB
            cut = head.Size > ImapRules.WholeBytes;
            bytes = await Timed(c => session.MailAsync(head.Uid, cut ? ImapRules.WholeBytes : null, c), ct).ConfigureAwait(false);
            if (bytes.Length == 0) return null; // moved or deleted a moment ago
            files = cut ? null : MailParts.List(new MemoryStream(bytes, writable: false), bytes.Length, ct);
            if (files is { Count: > 0 }) _whole[at] = bytes;
        }
        else
        {
            var headers = await Timed(c => session.HeaderAsync(head.Uid, c), ct).ConfigureAwait(false);
            if (headers.Length == 0) return null;
            var texts = new List<(string Headers, byte[] Body)>();
            foreach (var part in ImapRules.TextParts(parts))
            {
                var body = await PartAsync(session, head.Uid, part, ImapRules.WholeBytes, ct).ConfigureAwait(false);
                if (part.Octets > ImapRules.WholeBytes) (body, cut) = (ImapRules.WholeLines(body), true);
                texts.Add((part.Headers, body));
            }

            bytes = ImapRules.TextOnly(headers, texts);
            var shown = MailParts.PicturesShown(texts.Select(t => MailParts.Decoded(t.Headers, t.Body)));
            var listed = new List<MailPart>();
            foreach (var part in MailParts.FilesOf(parts))
            {
                var file = MailParts.PartOf(listed.Count, part.Headers, part.Octets, shown);
                // design 55, R8: a logo in a signature is left out by its size, which is at the start of the picture
                if (file.InText)
                {
                    var start = await PartAsync(session, head.Uid, part, PictureStart, ct).ConfigureAwait(false);
                    var (width, height) = MailFileRules.PictureSize(MailParts.Decoded(part.Headers, ImapRules.WholeLines(start)));
                    file = file with { Width = width, Height = height };
                }

                listed.Add(file);
            }

            files = listed;
        }

        try
        {
            var mail = MailMessageParser.Parse(TextBytes.Decode(bytes));
            return Item(mail with
            {
                Origin = new MailOrigin(at, false) { Files = files },
                BodyTruncated = mail.BodyTruncated || cut,
                Attachments = files is null || parts.Count == 0 ? mail.Attachments : files.Where(f => !f.InText).Select(f => f.Name).Take(MailMessageParser.MaxAttachmentNames).ToList(),
            }, key);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _unreadable++;
            return null;
        }
    }

    /// <summary>Enough of a picture to read its size: a photo's camera notes come before it.</summary>
    private const int PictureStart = 96 * 1024;

    private async Task<byte[]> PartAsync(IImapSession session, uint uid, ImapPart part, int max, CancellationToken ct)
    {
        await using var body = await Timed(c => session.PartAsync(uid, part.Section, part.Octets > max ? max : null, null, c), ct).ConfigureAwait(false);
        using var held = new MemoryStream();
        await body.CopyToAsync(held, ct).ConfigureAwait(false);
        return held.ToArray();
    }

    /// <summary>R2: one call to the server within what is left of the account's 30 seconds and the read's two minutes.</summary>
    private async Task<T> Timed<T>(Func<CancellationToken, Task<T>> call, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var left = _budget.Account - _used;
        if (_budget.Left < left) left = _budget.Left;
        if (left <= TimeSpan.Zero) throw new OutOfTimeException();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(left);
        var clock = Stopwatch.StartNew();
        try
        {
            return await call(limit.Token).ConfigureAwait(false);
        }
        catch (Exception) when (limit.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new OutOfTimeException();
        }
        finally
        {
            _used += clock.Elapsed;
            _budget.Spend(clock.Elapsed);
        }
    }

    // ---------- the files of the mails just read, over the same connection (design 55, section 7) ----------

    public bool AtHand(string sourceRef) => _whole.ContainsKey(sourceRef);

    public RemoteCopy Copy(string sourceRef, string mailKey, int ord, Stream target, long maxFileBytes, CancellationToken ct)
    {
        if (ImapRules.ReadRef(sourceRef) is not { } at) return new(MailTakeOutcome.MailMissing);
        _whole.TryGetValue(sourceRef, out var raw);
        if (raw is null && _session is null) return new(MailTakeOutcome.Unreachable);
        try
        {
            return ImapMail.CopyFromAsync(_session!, at.Validity, at.Uid, mailKey, ord, raw, target, maxFileBytes, null, ct).GetAwaiter().GetResult();
        }
        catch (ImapException e)
        {
            if (e.Trouble != MailTrouble.Failed) ReleaseAsync().GetAwaiter().GetResult();
            return new(ImapMail.OutcomeOf(e.Trouble));
        }
        catch (OperationCanceledException)
        {
            // cut off in the middle of an answer: this connection is of no more use
            ReleaseAsync().GetAwaiter().GetResult();
            throw;
        }
    }

    /// <summary>Signs out and forgets the mails' bytes; never fails.</summary>
    public async Task ReleaseAsync()
    {
        _whole.Clear();
        if (_session is not { } session) return;
        _session = null;
        try
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // the connection was gone already
        }
    }
}
