using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Selftest;

/// <summary>One made-up mail of <see cref="FakeImapServer"/>; <paramref name="Raw"/> is the whole message with CRLF line ends.</summary>
internal sealed record FakeImapMail(uint Uid, byte[] Raw, DateTimeOffset Arrived)
{
    public bool Seen { get; set; }
}

/// <summary>
/// A made-up IMAP server for the self-test: 127.0.0.1 only, TLS from the first byte with its own self-signed certificate,
/// one INBOX held in memory. It reads (IMAP4rev1) and refuses everything that would change the mailbox. The only thing a
/// client can change is \Seen, by fetching BODY[] without PEEK in a box opened with SELECT, as on a real server.
/// </summary>
internal sealed class FakeImapServer : IDisposable
{
    private const int SendChunk = 16 * 1024;
    private const int MaxLine = 1024 * 1024;
    private const int MaxLiteral = 64 * 1024 * 1024;

    /// <summary>The folders beside INBOX; always empty.</summary>
    private static readonly (string Name, string Use)[] OtherFolders =
        [("Sent", @"\Sent"), ("Drafts", @"\Drafts"), ("Trash", @"\Trash"), ("Junk", @"\Junk")];

    private readonly string _user;
    private readonly string _password;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<TcpClient, Task> _open = [];
    private readonly List<string> _commands = [];
    private readonly List<string> _errors = [];
    private readonly Task _accepting;
    private long _bytesSent;
    private int _signIns, _failedSignIns, _connections, _disposed;

    public FakeImapServer(string user, string password, params FakeImapMail[] mails)
    {
        _user = user;
        _password = password;
        Inbox = [.. mails];
        Certificate = SelfSigned();
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accepting = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    /// <summary>Self-signed for "localhost" and 127.0.0.1; gone, its key too, after <see cref="Dispose"/>.</summary>
    public X509Certificate2 Certificate { get; }

    /// <summary>The mails. A session sees the ones there when it opens the box. While a client is connected, use <see cref="Deliver"/> or lock this list.</summary>
    public List<FakeImapMail> Inbox { get; }

    /// <summary>False: plain text on the port, to prove that a client which wants TLS refuses.</summary>
    public bool Tls { get; init; } = true;

    /// <summary>What CAPABILITY answers. Leave out SASL-IR, LITERAL+ or AUTH=PLAIN to see how a client signs in without them; the server takes all forms anyway.</summary>
    public string Capabilities { get; init; } = "IMAP4rev1 LITERAL+ SASL-IR AUTH=PLAIN ID NAMESPACE CHILDREN SPECIAL-USE UNSELECT";

    /// <summary>A wait before each FETCH command is answered (once a command, not once a mail).</summary>
    public TimeSpan FetchDelay { get; set; }

    /// <summary>Each connection gets this many FETCH commands answered; the next one gets no answer and the connection is closed.</summary>
    public int? DropAfterFetches { get; set; }

    /// <summary>As 163.com does: no SELECT or EXAMINE before the client has sent ID.</summary>
    public bool RequireId { get; set; }

    /// <summary>Mails whose contents the server will not give (NO, the connection stays): a broken mail on a real server.</summary>
    public HashSet<uint> Refused { get; } = [];

    /// <summary>A new value tells clients that every UID they remember is void.</summary>
    public uint UidValidity { get; set; } = 1;

    /// <summary>Every command so far without its tag, literals written as quoted text, passwords as ***. A line that is no command at all is left out.</summary>
    public IReadOnlyList<string> Commands { get { lock (_commands) return [.. _commands]; } }

    /// <summary>Faults of this server itself (not of a client that went away); a test should find none.</summary>
    public IReadOnlyList<string> Errors { get { lock (_errors) return [.. _errors]; } }

    /// <summary>Bytes of FETCH answers sent so far, over all connections.</summary>
    public long BytesSent => Interlocked.Read(ref _bytesSent);

    public int SignIns => Volatile.Read(ref _signIns);

    public int FailedSignIns => Volatile.Read(ref _failedSignIns);

    /// <summary>Connections accepted so far, the refused handshakes too.</summary>
    public int Connections => Volatile.Read(ref _connections);

    public void Deliver(FakeImapMail mail)
    {
        lock (Inbox) Inbox.Add(mail);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _listener.Stop();
        Task[] running;
        lock (_open)
        {
            foreach (var client in _open.Keys) client.Dispose();
            running = [.. _open.Values, _accepting];
        }

        Task.WaitAll(running, TimeSpan.FromSeconds(5));
        Certificate.Dispose();
    }

    /// <remarks>
    /// SslStream on Windows cannot serve with a key that lives in memory only, so the pair goes through a PFX (in memory) and is
    /// loaded with the default flags: Windows keeps the key in a file of its own until the certificate is disposed.
    /// </remarks>
    private static X509Certificate2 SelfSigned()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false)); // server authentication
        using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        try
        {
            return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null);
        }
        catch (CryptographicException ex)
        {
            // sandboxes that block the user's key store cannot hold the private key this test server needs;
            // the checks that use this server are skipped there, not failed (they are not about certificates)
            throw new CheckSkippedException("the fake IMAP server needs a certificate key in the user's key store, which this environment refuses: " + ex.Message);
        }
    }

    private async Task AcceptAsync()
    {
        while (true)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (SocketException) when (!_stop.IsCancellationRequested) { continue; } // a client that hung up at once
            catch { return; } // stopped

            Interlocked.Increment(ref _connections);
            lock (_open)
            {
                if (_stop.IsCancellationRequested)
                {
                    client.Dispose();
                    return;
                }

                _open[client] = Task.Run(() => ServeAsync(client));
            }
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            client.NoDelay = true;
            Stream stream = client.GetStream();
            if (Tls)
            {
                var tls = new SslStream(stream);
                stream = tls;
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = Certificate }, _stop.Token);
            }

            await using (stream) await new Session(this, stream, _stop.Token).RunAsync();
        }
        catch (Exception e) when (e is IOException or SocketException or AuthenticationException or OperationCanceledException or ObjectDisposedException)
        {
            // the client refused the certificate or went away, or the connection was dropped on purpose
        }
        catch (Exception e)
        {
            lock (_errors) _errors.Add(e.ToString());
        }
        finally
        {
            client.Dispose();
            lock (_open) _open.Remove(client);
        }
    }

    // ---------- one connection ----------

    private sealed class Session(FakeImapServer server, Stream stream, CancellationToken stop)
    {
        private static readonly Regex LiteralAtEnd = new(@"\{(?<n>\d+)(?<now>\+?)\}$", RegexOptions.CultureInvariant);
        private static readonly Regex Append = new(@"^\S+ APPEND ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Tag = new(@"^[A-Za-z0-9.]+$", RegexOptions.CultureInvariant);
        private static readonly Regex Verb = new(@"^[A-Z][A-Z0-9]*$", RegexOptions.CultureInvariant);

        private readonly byte[] _buffer = new byte[16 * 1024];
        private int _at, _filled;
        private bool _signedIn, _idSent, _readOnly;
        private int _fetches;
        private FakeImapMail[]? _box; // the mails when the box was opened, by UID; null: none open

        public async Task RunAsync()
        {
            await SendAsync("* OK Fake IMAP server ready\r\n");
            while (await ReadCommandAsync() is { } line)
            {
                var args = new Args(line);
                string tag, verb;
                try
                {
                    tag = args.Word();
                    verb = args.Word().ToUpperInvariant();
                    if (verb == "UID") verb = "UID " + args.Word().ToUpperInvariant();
                }
                catch (FormatException)
                {
                    await SendAsync("* BAD Not a command\r\n");
                    continue;
                }

                if (!Tag.IsMatch(tag) || !Verb.IsMatch(verb.StartsWith("UID ", StringComparison.Ordinal) ? verb[4..] : verb))
                {
                    await DoneAsync(Tag.IsMatch(tag) ? tag : "*", "BAD Not a command");
                    continue;
                }

                if (verb is not ("LOGIN" or "AUTHENTICATE")) Record(line[(tag.Length + 1)..].Trim());
                try
                {
                    if (!await AnswerAsync(tag, verb, args)) return;
                }
                catch (FormatException)
                {
                    await DoneAsync(tag, "BAD Arguments not understood");
                }
            }
        }

        private void Record(string command)
        {
            lock (server._commands) server._commands.Add(command);
        }

        /// <returns>False when the connection is over.</returns>
        private async Task<bool> AnswerAsync(string tag, string verb, Args args)
        {
            switch (verb)
            {
                case "CAPABILITY":
                    await SendAsync($"* CAPABILITY {server.Capabilities}\r\n");
                    await DoneAsync(tag, "OK Done");
                    return true;
                case "NOOP":
                    await DoneAsync(tag, "OK Done");
                    return true;
                case "ID":
                    _idSent = true;
                    await SendAsync("* ID (\"name\" \"FakeImapServer\")\r\n");
                    await DoneAsync(tag, "OK Done");
                    return true;
                case "LOGOUT":
                    await SendAsync("* BYE Signing out\r\n");
                    await DoneAsync(tag, "OK Done");
                    return false;
                case "LOGIN":
                    await LoginAsync(tag, args);
                    return true;
                case "AUTHENTICATE":
                    return await AuthenticateAsync(tag, args);
            }

            if (!_signedIn)
            {
                await DoneAsync(tag, "BAD Sign in first");
                return true;
            }

            switch (verb)
            {
                case "NAMESPACE":
                    await SendAsync("* NAMESPACE ((\"\" \"/\")) NIL NIL\r\n");
                    await DoneAsync(tag, "OK Done");
                    return true;
                case "LIST" or "LSUB":
                    await ListAsync(tag, verb, args);
                    return true;
                case "STATUS":
                    await StatusAsync(tag, args);
                    return true;
                case "SELECT" or "EXAMINE":
                    await OpenAsync(tag, verb, args);
                    return true;
                case "STORE" or "COPY" or "MOVE" or "EXPUNGE" or "APPEND" or "DELETE" or "CREATE" or "RENAME" or "SUBSCRIBE" or "UNSUBSCRIBE"
                    or "UID STORE" or "UID COPY" or "UID MOVE" or "UID EXPUNGE":
                    await DoneAsync(tag, "NO This server is never changed");
                    return true;
                case "CLOSE" or "UNSELECT" or "CHECK" or "SEARCH" or "UID SEARCH" or "FETCH" or "UID FETCH":
                    break;
                default:
                    await DoneAsync(tag, "BAD Unknown command");
                    return true;
            }

            if (_box is null)
            {
                await DoneAsync(tag, "BAD No box is open");
                return true;
            }

            switch (verb)
            {
                case "SEARCH" or "UID SEARCH":
                    await SearchAsync(tag, args, verb == "UID SEARCH");
                    return true;
                case "FETCH" or "UID FETCH":
                    return await FetchAsync(tag, args, verb == "UID FETCH");
                default:
                    if (verb != "CHECK") _box = null;
                    await DoneAsync(tag, "OK Done");
                    return true;
            }
        }

        // ---------- signing in ----------

        private async Task LoginAsync(string tag, Args args)
        {
            string user, password;
            try
            {
                user = args.Word();
                password = args.Word();
            }
            catch (FormatException)
            {
                Record("LOGIN ***"); // what came may hold the password
                throw;
            }

            Record($"LOGIN {user} ***");
            await SignInAsync(tag, user, password);
        }

        private async Task<bool> AuthenticateAsync(string tag, Args args)
        {
            var mechanism = args.Word().ToUpperInvariant();
            Record($"AUTHENTICATE {mechanism} ***");
            if (mechanism != "PLAIN")
            {
                await DoneAsync(tag, "NO Mechanism not supported");
                return true;
            }

            string answer;
            if (args.End)
            {
                await SendAsync("+ \r\n");
                if (await ReadLineAsync() is not { } line) return false;
                answer = Encoding.ASCII.GetString(line);
                if (answer == "*")
                {
                    await DoneAsync(tag, "BAD Given up");
                    return true;
                }
            }
            else answer = args.Word();

            // [act as] NUL user NUL password
            var fields = Encoding.UTF8.GetString(Convert.FromBase64String(answer)).Split('\0');
            if (fields.Length != 3) throw new FormatException();
            await SignInAsync(tag, fields[1], fields[2]);
            return true;
        }

        private async Task SignInAsync(string tag, string user, string password)
        {
            _signedIn = user == server._user && password == server._password;
            Interlocked.Increment(ref (_signedIn ? ref server._signIns : ref server._failedSignIns));
            await DoneAsync(tag, _signedIn ? "OK Signed in" : "NO [AUTHENTICATIONFAILED] Wrong user or password");
        }

        // ---------- folders ----------

        private async Task ListAsync(string tag, string verb, Args args)
        {
            var onlySpecial = args.Peek('(') && args.List().Contains("SPECIAL-USE", StringComparer.OrdinalIgnoreCase);
            var reference = args.Word();
            var patterns = args.Peek('(') ? args.List() : [args.Word()];
            // RETURN (...) needs nothing more: the special-use marks are always sent
            var answer = new StringBuilder();
            if (patterns is [""]) answer.Append($"* {verb} (\\Noselect) \"/\" \"\"\r\n");
            foreach (var (name, use) in OtherFolders.Prepend((Name: "INBOX", Use: "")))
            {
                if (onlySpecial && use.Length == 0) continue;
                if (!patterns.Any(p => p.Length > 0 && Regex.IsMatch(name,
                        "^" + Regex.Escape(reference + p).Replace(@"\*", ".*").Replace("%", "[^/]*") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))) continue;
                answer.Append($"* {verb} (\\HasNoChildren{(use.Length > 0 ? " " + use : "")}) \"/\" \"{name}\"\r\n");
            }

            if (answer.Length > 0) await SendAsync(answer.ToString());
            await DoneAsync(tag, "OK Done");
        }

        /// <summary>The mails of a folder in UID order; null when there is no such folder.</summary>
        private FakeImapMail[]? MailsOf(string folder)
        {
            if (folder.Equals("INBOX", StringComparison.OrdinalIgnoreCase))
                lock (server.Inbox) return [.. server.Inbox.OrderBy(m => m.Uid)];
            return OtherFolders.Any(f => f.Name == folder) ? [] : null;
        }

        private static uint NextUid(FakeImapMail[] mails) => mails.Length == 0 ? 1 : mails[^1].Uid + 1;

        private async Task StatusAsync(string tag, Args args)
        {
            var folder = args.Word();
            var asked = args.List();
            if (MailsOf(folder) is not { } mails)
            {
                await DoneAsync(tag, "NO [NONEXISTENT] No such folder");
                return;
            }

            var values = asked.Select(a => a.ToUpperInvariant() + " " + a.ToUpperInvariant() switch
            {
                "MESSAGES" => mails.Length,
                "RECENT" => 0,
                "UNSEEN" => mails.Count(m => !m.Seen),
                "UIDNEXT" => NextUid(mails),
                "UIDVALIDITY" => server.UidValidity,
                _ => throw new FormatException(),
            }).ToList();
            await SendAsync($"* STATUS {Quoted(folder)} ({string.Join(' ', values)})\r\n");
            await DoneAsync(tag, "OK Done");
        }

        private async Task OpenAsync(string tag, string verb, Args args)
        {
            _box = null; // also when this one cannot be opened
            var folder = args.Word();
            if (server.RequireId && !_idSent)
            {
                await DoneAsync(tag, "NO Unsafe Login");
                return;
            }

            if (MailsOf(folder) is not { } mails)
            {
                await DoneAsync(tag, "NO [NONEXISTENT] No such folder");
                return;
            }

            _box = mails;
            _readOnly = verb == "EXAMINE";
            var unseen = Array.FindIndex(mails, m => !m.Seen);
            await SendAsync("* FLAGS (\\Answered \\Flagged \\Deleted \\Seen \\Draft)\r\n" +
                            $"* {mails.Length} EXISTS\r\n* 0 RECENT\r\n" +
                            (unseen >= 0 ? $"* OK [UNSEEN {unseen + 1}] First unread\r\n" : "") +
                            $"* OK [PERMANENTFLAGS ({(_readOnly ? "" : @"\Seen")})] Flags kept\r\n" +
                            $"* OK [UIDVALIDITY {server.UidValidity}] UIDs valid\r\n* OK [UIDNEXT {NextUid(mails)}] Next UID\r\n");
            await DoneAsync(tag, _readOnly ? "OK [READ-ONLY] Done" : "OK [READ-WRITE] Done");
        }

        // ---------- search ----------

        private async Task SearchAsync(string tag, Args args, bool uid)
        {
            if (args.TakeWord("CHARSET") && args.Word().ToUpperInvariant() is not ("UTF-8" or "US-ASCII"))
            {
                await DoneAsync(tag, "NO [BADCHARSET (UTF-8 US-ASCII)] Character set not supported");
                return;
            }

            var match = SearchKeys(args);
            if (!args.End) throw new FormatException();
            var found = Enumerable.Range(0, _box!.Length).Where(match).Select(i => uid ? _box[i].Uid : (uint)i + 1);
            await SendAsync($"* SEARCH{string.Concat(found.Select(n => " " + n))}\r\n");
            await DoneAsync(tag, "OK Done");
        }

        /// <summary>Keys up to a closing bracket or the end; all of them must hold.</summary>
        private Func<int, bool> SearchKeys(Args args)
        {
            var keys = new List<Func<int, bool>> { SearchKey(args) };
            while (!args.End && !args.Peek(')')) keys.Add(SearchKey(args));
            return i => keys.TrueForAll(k => k(i));
        }

        private Func<int, bool> SearchKey(Args args)
        {
            if (args.Take('('))
            {
                var inner = SearchKeys(args);
                return args.Take(')') ? inner : throw new FormatException();
            }

            var key = args.Word().ToUpperInvariant();
            switch (key)
            {
                case "ALL" or "UNANSWERED" or "UNDELETED" or "UNDRAFT" or "UNFLAGGED" or "OLD": return _ => true;
                case "ANSWERED" or "DELETED" or "DRAFT" or "FLAGGED" or "RECENT" or "NEW": return _ => false; // no mail here has these
                case "SEEN": return i => _box![i].Seen;
                case "UNSEEN": return i => !_box![i].Seen;
                case "NOT":
                {
                    var inner = SearchKey(args);
                    return i => !inner(i);
                }
                case "OR":
                {
                    var (one, other) = (SearchKey(args), SearchKey(args));
                    return i => one(i) || other(i);
                }
                case "FROM" or "TO" or "CC" or "BCC" or "SUBJECT": return HeaderHas(key, args.Word());
                case "HEADER": return HeaderHas(args.Word(), args.Word());
                case "LARGER" or "SMALLER":
                {
                    if (!long.TryParse(args.Word(), NumberStyles.None, CultureInfo.InvariantCulture, out var size)) throw new FormatException();
                    return i => key == "LARGER" ? _box![i].Raw.Length > size : _box![i].Raw.Length < size;
                }
                // the day is the one written in INTERNALDATE; time and time zone are left out (RFC 3501, 6.4.4)
                case "SINCE" or "BEFORE" or "ON" or "SENTSINCE" or "SENTBEFORE" or "SENTON":
                {
                    if (!DateTime.TryParseExact(args.Word().Trim(), "d-MMM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) throw new FormatException();
                    return i => (key.StartsWith("SENT", StringComparison.Ordinal) ? SentOn(i) : _box![i].Arrived.Date) is { } on
                                && (key.EndsWith("SINCE", StringComparison.Ordinal) ? on >= day : key.EndsWith("BEFORE", StringComparison.Ordinal) ? on < day : on == day);
                }
                case "UID": return InSet(args.Word(), uid: true).Contains;
                default:
                    // a sequence set; a key not known here (BODY, TEXT, ...) is answered with BAD, never with a guess
                    return key is [>= '0' and <= '9' or '*', ..] ? InSet(key, uid: false).Contains : throw new FormatException();
            }
        }

        private Func<int, bool> HeaderHas(string name, string words) => i =>
            HeaderBlock.Of(_box![i].Raw).All(name).Any(v => HeaderBlock.Decode(v).Contains(words, StringComparison.OrdinalIgnoreCase));

        private DateTime? SentOn(int i)
        {
            var written = Regex.Replace(HeaderBlock.Of(_box![i].Raw)["Date"] ?? "", @"\s*\([^)]*\)\s*$", "");
            return DateTimeOffset.TryParse(written, CultureInfo.InvariantCulture, DateTimeStyles.None, out var sent) ? sent.Date : null;
        }

        /// <summary>The places in the box a set like "1,3:5,7:*" names. "*" is the last mail, so "900:*" always gives at least that one.</summary>
        private HashSet<int> InSet(string set, bool uid)
        {
            var last = uid ? NextUid(_box!) - 1 : (uint)_box!.Length;
            uint Number(string text) =>
                text == "*" ? last : uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : throw new FormatException();
            var ranges = set.Split(',').Select(r =>
            {
                var ends = r.Split(':');
                if (ends.Length > 2) throw new FormatException();
                var (a, b) = (Number(ends[0]), Number(ends[^1]));
                return (From: Math.Min(a, b), To: Math.Max(a, b));
            }).ToList();
            return Enumerable.Range(0, _box!.Length)
                .Where(i => ranges.Exists(r => (uid ? _box[i].Uid : (uint)i + 1) is var n && n >= r.From && n <= r.To)).ToHashSet();
        }

        // ---------- fetch ----------

        /// <param name="Section">What stands in the brackets of BODY[...]; null for every other item.</param>
        private sealed record FetchItem(string Name, string? Section = null, bool Peek = true, int? Offset = null, int Count = 0);

        private static readonly Regex BodyItem = new(@"^BODY(?<peek>\.PEEK)?\[(?<section>[^\]]*)\](?:<(?<from>\d{1,9})\.(?<count>\d{1,9})>)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static IEnumerable<FetchItem> ItemsOf(string word)
        {
            var body = BodyItem.Match(word);
            if (body.Success)
                return [new FetchItem("BODY", body.Groups["section"].Value, body.Groups["peek"].Success,
                    body.Groups["from"].Success ? int.Parse(body.Groups["from"].Value, CultureInfo.InvariantCulture) : null,
                    body.Groups["count"].Success ? int.Parse(body.Groups["count"].Value, CultureInfo.InvariantCulture) : 0)];
            return word.ToUpperInvariant() switch
            {
                "RFC822" => [new FetchItem("RFC822", "", Peek: false)],
                "RFC822.TEXT" => [new FetchItem("RFC822.TEXT", "TEXT", Peek: false)],
                "RFC822.HEADER" => [new FetchItem("RFC822.HEADER", "HEADER")],
                "FAST" => [new("FLAGS"), new("INTERNALDATE"), new("RFC822.SIZE")],
                "ALL" => [new("FLAGS"), new("INTERNALDATE"), new("RFC822.SIZE"), new("ENVELOPE")],
                "FULL" => [new("FLAGS"), new("INTERNALDATE"), new("RFC822.SIZE"), new("ENVELOPE"), new("BODY")],
                "UID" or "FLAGS" or "INTERNALDATE" or "RFC822.SIZE" or "ENVELOPE" or "BODY" or "BODYSTRUCTURE" => [new(word.ToUpperInvariant())],
                _ => throw new FormatException(),
            };
        }

        private async Task<bool> FetchAsync(string tag, Args args, bool uid)
        {
            var places = InSet(args.Word(), uid);
            var words = args.Peek('(') ? args.List() : [args.Word()];
            var items = words.SelectMany(ItemsOf).ToList();
            foreach (var item in items) if (item.Section is { } section) MimeNode.CheckSection(section);
            if (uid && !items.Exists(i => i.Name == "UID")) items.Insert(0, new FetchItem("UID"));

            if (server.DropAfterFetches is { } most && _fetches >= most) return false;
            _fetches++;
            if (server.FetchDelay > TimeSpan.Zero) await Task.Delay(server.FetchDelay, stop);

            if (places.Any(p => server.Refused.Contains(_box![p].Uid)) && items.Exists(i => i.Section is "" or "TEXT" or "1"))
            {
                await DoneAsync(tag, "NO [SERVERBUG] The message cannot be read");
                return true;
            }

            foreach (var place in places.Order())
            {
                foreach (var piece in FetchAnswer(place, items))
                    for (var at = 0; at < piece.Length; at += SendChunk)
                    {
                        var chunk = piece[at..Math.Min(piece.Length, at + SendChunk)];
                        await stream.WriteAsync(chunk, stop);
                        Interlocked.Add(ref server._bytesSent, chunk.Length);
                    }
            }

            await DoneAsync(tag, "OK Done");
            return true;
        }

        private List<ReadOnlyMemory<byte>> FetchAnswer(int place, List<FetchItem> items)
        {
            var mail = _box![place];
            var root = MimeNode.Parse(mail.Raw);
            var flagsToo = false;
            if (!_readOnly && !mail.Seen && items.Exists(i => i.Section is not null && !i.Peek))
            {
                mail.Seen = true;
                flagsToo = !items.Exists(i => i.Name == "FLAGS");
            }

            var pieces = new List<ReadOnlyMemory<byte>>();
            var text = new StringBuilder($"* {place + 1} FETCH (");
            var first = true;
            foreach (var item in flagsToo ? items.Append(new FetchItem("FLAGS")) : items)
            {
                if (!first) text.Append(' ');
                first = false;
                if (item.Section is null)
                {
                    text.Append(item.Name).Append(' ').Append(item.Name switch
                    {
                        "UID" => mail.Uid.ToString(CultureInfo.InvariantCulture),
                        "FLAGS" => mail.Seen ? @"(\Seen)" : "()",
                        "INTERNALDATE" => "\"" + mail.Arrived.ToString("dd-MMM-yyyy HH:mm:ss ", CultureInfo.InvariantCulture)
                                               + mail.Arrived.ToString("zzz", CultureInfo.InvariantCulture).Replace(":", "") + "\"",
                        "RFC822.SIZE" => mail.Raw.Length.ToString(CultureInfo.InvariantCulture),
                        "ENVELOPE" => root.Envelope(),
                        "BODY" => root.Structure(extended: false),
                        _ => root.Structure(extended: true),
                    });
                    continue;
                }

                text.Append(item.Name);
                if (item.Name == "BODY") text.Append('[').Append(item.Section).Append(']');
                if (item.Offset is { } offset) text.Append('<').Append(offset).Append('>');
                if (root.Section(item.Section) is not { } bytes)
                {
                    text.Append(" NIL"); // no such part
                    continue;
                }

                if (item.Offset is { } from)
                {
                    from = Math.Min(from, bytes.Length);
                    bytes = bytes.Slice(from, Math.Min(item.Count, bytes.Length - from));
                }

                text.Append(" {").Append(bytes.Length).Append("}\r\n");
                pieces.Add(Encoding.Latin1.GetBytes(text.ToString()));
                pieces.Add(bytes);
                text.Clear();
            }

            pieces.Add(Encoding.Latin1.GetBytes(text.Append(")\r\n").ToString()));
            return pieces;
        }

        // ---------- the wire ----------

        private Task DoneAsync(string tag, string result) => SendAsync($"{tag} {result}\r\n");

        private async Task SendAsync(string text) => await stream.WriteAsync(Encoding.Latin1.GetBytes(text), stop);

        /// <summary>One command with its literals put in as quoted text; null when the client is gone.</summary>
        private async Task<string?> ReadCommandAsync()
        {
            var command = new StringBuilder();
            while (true)
            {
                if (await ReadLineAsync() is not { } line) return null;
                var text = Encoding.UTF8.GetString(line);
                var literal = LiteralAtEnd.Match(text);
                if (!literal.Success) return command.Append(text).ToString();

                if (!int.TryParse(literal.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var size) || size > MaxLiteral)
                    throw new IOException("literal too long");
                command.Append(text, 0, literal.Index);
                var waits = literal.Groups["now"].Length == 0;
                var append = Append.IsMatch(command.ToString());
                if (append && waits) return command.Append(literal.Value).ToString(); // refused before the mail is sent
                if (waits) await SendAsync("+ Go on\r\n");
                var content = new byte[size];
                for (var got = 0; got < size;)
                {
                    if (_at == _filled && !await FillAsync()) return null;
                    var n = Math.Min(size - got, _filled - _at);
                    _buffer.AsSpan(_at, n).CopyTo(content.AsSpan(got));
                    _at += n;
                    got += n;
                }

                command.Append(append ? literal.Value : Quoted(Encoding.UTF8.GetString(content)));
            }
        }

        private async Task<byte[]?> ReadLineAsync()
        {
            var line = new MemoryStream();
            while (true)
            {
                if (_at == _filled && !await FillAsync()) return null;
                var end = Array.IndexOf(_buffer, (byte)'\n', _at, _filled - _at);
                line.Write(_buffer, _at, (end < 0 ? _filled : end) - _at);
                _at = end < 0 ? _filled : end + 1;
                if (line.Length > MaxLine) throw new IOException("line too long");
                if (end < 0) continue;
                var bytes = line.ToArray();
                return bytes is [.., (byte)'\r'] ? bytes[..^1] : bytes;
            }
        }

        private async Task<bool> FillAsync()
        {
            _at = 0;
            _filled = await stream.ReadAsync(_buffer, stop);
            return _filled > 0;
        }
    }

    private static string Quoted(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    /// <summary>Reads the words of a command one by one; <see cref="FormatException"/> when one is missing or broken.</summary>
    private sealed class Args(string text)
    {
        private int _at;

        public bool End
        {
            get
            {
                while (_at < text.Length && text[_at] == ' ') _at++;
                return _at >= text.Length;
            }
        }

        public bool Peek(char c) => !End && text[_at] == c;

        public bool Take(char c)
        {
            if (!Peek(c)) return false;
            _at++;
            return true;
        }

        public bool TakeWord(string word)
        {
            var before = _at;
            if (!End && !Peek('(') && Word().Equals(word, StringComparison.OrdinalIgnoreCase)) return true;
            _at = before;
            return false;
        }

        /// <summary>A quoted text or an atom; what stands in [ ] belongs to the atom, spaces and brackets too.</summary>
        public string Word()
        {
            if (End) throw new FormatException();
            var word = new StringBuilder();
            if (text[_at] == '"')
            {
                for (_at++; _at < text.Length; _at++)
                {
                    if (text[_at] == '"')
                    {
                        _at++;
                        return word.ToString();
                    }

                    if (text[_at] == '\\' && _at + 1 < text.Length) _at++;
                    word.Append(text[_at]);
                }

                throw new FormatException();
            }

            var inSection = false;
            for (; _at < text.Length && (inSection || text[_at] is not (' ' or '(' or ')')); _at++)
            {
                if (text[_at] == '[') inSection = true;
                if (text[_at] == ']') inSection = false;
                word.Append(text[_at]);
            }

            return word.Length > 0 ? word.ToString() : throw new FormatException();
        }

        /// <summary>The words of one bracketed list without lists in it.</summary>
        public List<string> List()
        {
            if (!Take('(')) throw new FormatException();
            var words = new List<string>();
            while (!Take(')')) words.Add(Word());
            return words;
        }
    }

    // ---------- the mails, as IMAP describes them ----------

    /// <summary>What a mail counts as white space. Bytes 0x85 and 0xA0 do not, though they are white space as Latin-1 letters.</summary>
    private static readonly char[] Blank = [' ', '\t'];

    /// <summary>The header of a message or part. Text is kept as Latin-1, so every byte comes out again as it went in.</summary>
    private sealed class HeaderBlock
    {
        private static readonly Regex EncodedWord = new(@"=\?(?<set>[^?*]+)(?:\*[^?]*)?\?(?<how>[BbQq])\?(?<text>[^?]*)\?=", RegexOptions.CultureInvariant);

        private readonly List<(string Name, string Value, string Lines)> _fields = [];

        /// <summary>Bytes up to and with the empty line.</summary>
        public int Length { get; private init; }

        public static HeaderBlock Of(ReadOnlyMemory<byte> raw)
        {
            var bytes = raw.Span;
            var end = bytes.StartsWith("\r\n"u8) ? 0 : bytes.IndexOf("\r\n\r\n"u8);
            var block = new HeaderBlock { Length = bytes.StartsWith("\r\n"u8) ? 2 : end < 0 ? bytes.Length : end + 4 };
            var lines = Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
            // a line that starts with a space or tab goes on with the one before
            foreach (var field in Regex.Split(lines, @"\r\n(?![ \t])"))
            {
                var colon = field.IndexOf(':');
                if (colon <= 0) continue;
                block._fields.Add((field[..colon].Trim(Blank), field[(colon + 1)..].Replace("\r\n", "").Trim(Blank), field + "\r\n"));
            }

            return block;
        }

        public string? this[string name] => All(name).FirstOrDefault();

        public IEnumerable<string> All(string name) => _fields.Where(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(f => f.Value);

        /// <summary>The fields named (or all but those), as they were written, with an empty line at the end.</summary>
        public byte[] Only(string[] names, bool not) => Encoding.Latin1.GetBytes(
            string.Concat(_fields.Where(f => names.Contains(f.Name, StringComparer.OrdinalIgnoreCase) != not).Select(f => f.Lines)) + "\r\n");

        /// <summary>A value as a reader sees it, for searching.</summary>
        public static string Decode(string value)
        {
            var text = Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(value));
            text = Regex.Replace(text, @"\?=\s+=\?", "?==?");
            return EncodedWord.Replace(text, m =>
            {
                try
                {
                    var bytes = m.Groups["how"].Value is "B" or "b"
                        ? Convert.FromBase64String(m.Groups["text"].Value)
                        : Encoding.Latin1.GetBytes(Regex.Replace(m.Groups["text"].Value.Replace('_', ' '), "=([0-9A-Fa-f]{2})",
                            x => ((char)Convert.ToByte(x.Groups[1].Value, 16)).ToString()));
                    var set = m.Groups["set"].Value;
                    return (CodePagesEncodingProvider.Instance.GetEncoding(set) ?? Encoding.GetEncoding(set)).GetString(bytes);
                }
                catch (Exception e) when (e is FormatException or ArgumentException)
                {
                    return m.Value;
                }
            });
        }
    }

    /// <summary>A message or one part of it: where its header and body are, its parts, and what IMAP says about it.</summary>
    private sealed class MimeNode
    {
        private static readonly Regex SectionForm = new(
            @"^(?:(?<path>[1-9]\d{0,3}(?:\.[1-9]\d{0,3})*)(?:\.(?=[A-Z])|$))?(?<what>HEADER\.FIELDS(?<not>\.NOT)? \((?<names>[^()]+)\)|HEADER|TEXT|MIME)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly ReadOnlyMemory<byte> _raw;
        private readonly HeaderBlock _header;
        private readonly string _type, _subtype;
        private readonly List<(string Name, string Value)> _parameters;
        private readonly List<MimeNode> _parts = []; // of a multipart
        private readonly MimeNode? _message; // of a message/rfc822

        private MimeNode(ReadOnlyMemory<byte> raw, string typeIfNone)
        {
            _raw = raw;
            _header = HeaderBlock.Of(raw);
            (var type, _parameters) = Fields(_header["Content-Type"] ?? typeIfNone);
            var slash = type.IndexOf('/');
            (_type, _subtype) = slash > 0 ? (type[..slash], type[(slash + 1)..]) : ("text", "plain");

            if (Is("multipart"))
            {
                var within = Is("multipart", "digest") ? "message/rfc822" : "text/plain";
                foreach (var part in Split(Body, _parameters.Find(p => p.Name.Equals("boundary", StringComparison.OrdinalIgnoreCase)).Value))
                    _parts.Add(new MimeNode(part, within));
                if (_parts.Count == 0) _parts.Add(new MimeNode("\r\n"u8.ToArray(), "text/plain")); // IMAP has no way to say "none"
            }
            else if (Is("message", "rfc822")) _message = new MimeNode(Body, "text/plain");
        }

        public static MimeNode Parse(byte[] raw) => new(raw, "text/plain");

        private ReadOnlyMemory<byte> Header => _raw[.._header.Length];

        private ReadOnlyMemory<byte> Body => _raw[_header.Length..];

        private bool Is(string type, string? subtype = null) =>
            _type.Equals(type, StringComparison.OrdinalIgnoreCase) && (subtype is null || _subtype.Equals(subtype, StringComparison.OrdinalIgnoreCase));

        /// <summary>The parts between the boundary lines. The line end before a boundary belongs to the boundary.</summary>
        private static List<ReadOnlyMemory<byte>> Split(ReadOnlyMemory<byte> body, string? boundary)
        {
            var parts = new List<ReadOnlyMemory<byte>>();
            if (string.IsNullOrEmpty(boundary)) return parts;
            var mark = Encoding.Latin1.GetBytes("--" + boundary);
            var bytes = body.Span;
            var start = -1;
            for (var line = 0; line < bytes.Length;)
            {
                var length = bytes[line..].IndexOf("\r\n"u8);
                var next = length < 0 ? bytes.Length : line + length + 2;
                if (bytes[line..].StartsWith(mark))
                {
                    var rest = bytes[(line + mark.Length)..(length < 0 ? bytes.Length : line + length)].TrimEnd(" \t"u8);
                    if (rest.IsEmpty || rest.SequenceEqual("--"u8))
                    {
                        if (start >= 0) parts.Add(body[start..Math.Max(start, line - 2)]);
                        start = next;
                        if (!rest.IsEmpty) return parts;
                    }
                }

                line = next;
            }

            if (start >= 0) parts.Add(body[start..]); // the closing line is missing
            return parts;
        }

        // ----- sections -----

        public static void CheckSection(string section)
        {
            var form = SectionForm.Match(section);
            if (!form.Success || (form.Groups["what"].Value.Equals("MIME", StringComparison.OrdinalIgnoreCase) && !form.Groups["path"].Success)) throw new FormatException();
        }

        /// <summary>The bytes of BODY[section]; null when the mail has no such part.</summary>
        public ReadOnlyMemory<byte>? Section(string section)
        {
            var form = SectionForm.Match(section);
            var what = form.Groups["what"].Value.ToUpperInvariant();
            var message = this; // whose HEADER and TEXT are meant
            if (form.Groups["path"].Success)
            {
                var numbers = form.Groups["path"].Value.Split('.').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToList();
                var part = Child(numbers[0]);
                foreach (var n in numbers.Skip(1)) part = part is null ? null : part.Is("multipart") ? part.Child(n) : part._message?.Child(n);
                if (part is null) return null;
                if (what.Length == 0) return part.Body;
                if (what == "MIME") return part.Header;
                if (part._message is null) return null; // HEADER and TEXT exist for an attached message only
                message = part._message;
            }

            return what switch
            {
                "" => message._raw,
                "HEADER" => message.Header,
                "TEXT" => message.Body,
                _ => message._header.Only(form.Groups["names"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim('"')).ToArray(),
                    form.Groups["not"].Success),
            };
        }

        /// <summary>Part n of a message; a message that is no multipart has the one part 1, itself.</summary>
        private MimeNode? Child(int n) => Is("multipart") ? _parts.ElementAtOrDefault(n - 1) : n == 1 ? this : null;

        // ----- descriptions -----

        public string Structure(bool extended)
        {
            var text = new StringBuilder("(");
            if (Is("multipart"))
            {
                foreach (var part in _parts) text.Append(part.Structure(extended));
                text.Append(' ').Append(Text(_subtype));
                if (extended) text.Append(' ').Append(List(_parameters));
            }
            else
            {
                var body = Body.Span;
                text.Append(Text(_type)).Append(' ').Append(Text(_subtype)).Append(' ').Append(List(_parameters)).Append(' ')
                    .Append(Text(_header["Content-ID"])).Append(' ').Append(Text(_header["Content-Description"])).Append(' ')
                    .Append(Text(_header["Content-Transfer-Encoding"] ?? "7BIT")).Append(' ').Append(body.Length);
                if (_message is not null) text.Append(' ').Append(_message.Envelope()).Append(' ').Append(_message.Structure(extended));
                if (_message is not null || Is("text")) text.Append(' ').Append(body.Count((byte)'\n'));
                if (extended) text.Append(' ').Append(Text(_header["Content-MD5"]));
            }

            if (extended)
            {
                var (kind, parameters) = Fields(_header["Content-Disposition"] ?? "");
                text.Append(' ').Append(kind.Length == 0 ? "NIL" : $"({Text(kind)} {List(parameters)})")
                    .Append(' ').Append(Text(_header["Content-Language"])).Append(' ').Append(Text(_header["Content-Location"]));
            }

            return text.Append(')').ToString();
        }

        public string Envelope()
        {
            var from = Addresses(_header["From"]);
            string OrFrom(string name) => Addresses(_header[name]) is var list && list != "NIL" ? list : from;
            return "(" + string.Join(' ', Text(_header["Date"]), Text(_header["Subject"]), from, OrFrom("Sender"), OrFrom("Reply-To"),
                Addresses(_header["To"]), Addresses(_header["Cc"]), Addresses(_header["Bcc"]), Text(_header["In-Reply-To"]), Text(_header["Message-ID"])) + ")";
        }

        /// <summary>NIL, a quoted text, or a literal when the value has bytes a quoted text cannot hold.</summary>
        private static string Text(string? value) =>
            value is null ? "NIL" : value.All(c => c is >= ' ' and < '\x7f' or '\t') ? Quoted(value) : $"{{{value.Length}}}\r\n{value}";

        /// <summary>Names as they are written, filename* and filename*0* too: putting those together is the client's work.</summary>
        private static string List(List<(string Name, string Value)> parameters) =>
            parameters.Count == 0 ? "NIL" : "(" + string.Join(' ', parameters.Select(p => $"{Text(p.Name)} {Text(p.Value)}")) + ")";

        /// <summary>"attachment; filename=x" → the first word and the name=value pairs, without quotation marks.</summary>
        private static (string Main, List<(string Name, string Value)> Parameters) Fields(string value)
        {
            var pieces = Outside(value, ";").Select(p => p.Text.Trim(Blank)).ToList();
            var parameters = new List<(string, string)>();
            foreach (var piece in pieces.Skip(1))
                if (piece.IndexOf('=') is > 0 and var equals)
                    parameters.Add((piece[..equals].Trim(Blank), Unquoted(piece[(equals + 1)..].Trim(Blank))));
            return (pieces[0], parameters);
        }

        /// <summary>Cuts at the marks given that are not inside "..." (with <paramref name="brackets"/>: nor inside &lt;...&gt; or (...)); each piece comes with the mark after it.</summary>
        private static IEnumerable<(string Text, char Mark)> Outside(string value, string marks, bool brackets = false)
        {
            var (start, quoted, depth) = (0, false, 0);
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                if (c == '\\' && (quoted || depth > 0)) i++;
                else if (c == '"') quoted = !quoted;
                else if (quoted) continue;
                else if (brackets && c is '<' or '(') depth++;
                else if (brackets && c is '>' or ')') depth--;
                else if (depth <= 0 && marks.Contains(c))
                {
                    yield return (value[start..i], c);
                    start = i + 1;
                }
            }

            yield return (value[start..], '\0');
        }

        private static string Unquoted(string text) =>
            text.Length >= 2 && text[0] == '"' && text[^1] == '"' ? Regex.Replace(text[1..^1], @"\\(.)", "$1") : text;

        private static string Addresses(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "NIL";
            var list = new StringBuilder();
            foreach (var (piece, mark) in Outside(value, ",:;", brackets: true))
            {
                var text = piece.Trim(Blank);
                if (mark == ':') list.Append($"(NIL NIL {Text(Unquoted(text))} NIL)"); // a group starts
                else if (text.Length > 0)
                {
                    var named = Regex.Match(text, @"^(?<name>.*?)[ \t]*<[ \t]*(?<at>[^<>]*?)[ \t]*>");
                    var noted = Regex.Match(text, @"^(?<at>[^ \t]+)[ \t]*\((?<name>.*)\)$");
                    var (name, address) = named.Success ? (Unquoted(named.Groups["name"].Value), named.Groups["at"].Value)
                        : noted.Success ? (noted.Groups["name"].Value, noted.Groups["at"].Value) : ("", text);
                    var at = address.LastIndexOf('@');
                    // a host of NIL would mean a group, so an address without one gets an empty host
                    list.Append($"({(name.Length > 0 ? Text(name) : "NIL")} NIL {Text(at < 0 ? address : address[..at])} {Text(at < 0 ? "" : address[(at + 1)..])})");
                }

                if (mark == ';') list.Append("(NIL NIL NIL NIL)"); // and ends
            }

            return list.Length == 0 ? "NIL" : $"({list})";
        }
    }
}
