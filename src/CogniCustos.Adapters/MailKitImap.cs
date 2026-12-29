using System.Net.Security;
using System.Text;
using CogniCustos.Core;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using MimeKit;

namespace CogniCustos.Adapters;

/// <summary>
/// Design 44, step A: signs in to a mail account with MailKit. TLS from the first byte on any port, never a connection that begins
/// in plain text; a certificate that does not pass the check ends it, and there is no way round it (R1).
/// </summary>
/// <param name="certificates">Only for the self-test, whose made-up server has a certificate of its own; the program passes none.</param>
public sealed class MailKitImapConnector(RemoteCertificateValidationCallback? certificates = null) : IImapConnector
{
    /// <summary>How the program names itself to servers that ask (163.com opens no mailbox without it); nothing about the student.</summary>
    private static readonly ImapImplementation Us = new() { Name = "CogniCustos" };

    public async Task<IImapSession> OpenAsync(EmailAccount account, string password, CancellationToken ct)
    {
        NetworkContacts.Touch(NetworkContacts.Mail); // design 45, 1-7 C: every connection to a mailbox starts here
        var connection = ConnectionLog.Begin(NetworkContacts.Mail, account.ImapHost);
        var client = connection is null ? new ImapClient() : new ImapClient(new Counted(connection));
        var refused = false;
        try
        {
            // the certificate's list of withdrawn ones is not asked for, as for every other connection of the app: where that list
            // cannot be reached, a good certificate would count as a bad one
            client.CheckCertificateRevocation = false;
            client.ServerCertificateValidationCallback = (sender, certificate, chain, errors) =>
            {
                var good = certificates?.Invoke(sender, certificate, chain, errors) ?? errors == SslPolicyErrors.None;
                refused |= !good;
                return good;
            };
            await client.ConnectAsync(account.ImapHost, account.ImapPort, SecureSocketOptions.SslOnConnect, ct).ConfigureAwait(false);

            // one try with the password: left to itself the library tries again another way, and wrong tries get an account locked (R3)
            if (client.AuthenticationMechanisms.Contains("PLAIN"))
                await client.AuthenticateAsync(new SaslMechanismPlain(Encoding.UTF8, account.Address, password), ct).ConfigureAwait(false);
            else
            {
                client.AuthenticationMechanisms.Clear();
                await client.AuthenticateAsync(Encoding.UTF8, account.Address, password, ct).ConfigureAwait(false);
            }

            if (client.Capabilities.Contains(ImapCapability.Id)) await client.IdentifyAsync(Us, ct).ConfigureAwait(false);
            await client.Inbox!.OpenAsync(FolderAccess.ReadOnly, ct).ConfigureAwait(false);
            return new Session(client, connection);
        }
        catch (Exception e)
        {
            client.Dispose();
            connection?.End(false);
            if (e is OperationCanceledException && ct.IsCancellationRequested) throw;
            throw new ImapException(e switch
            {
                AuthenticationException or NotSupportedException => MailTrouble.SignInFailed,
                _ when refused => MailTrouble.CertificateBad,
                // signed in, but the inbox does not open: the provider keeps programs like this one out
                ImapCommandException => MailTrouble.SignInFailed,
                _ => MailTrouble.ServerUnreachable,
            }, e);
        }
    }

    /// <summary>The library hands every byte past here on its way; only how many came is kept, never one of them.</summary>
    private sealed class Counted(ConnectionLog.Connection connection) : IProtocolLogger
    {
        public IAuthenticationSecretDetector? AuthenticationSecretDetector { get; set; }
        public void LogConnect(Uri uri) { }
        public void LogClient(byte[] buffer, int offset, int count) { }
        public void LogServer(byte[] buffer, int offset, int count) => connection.Received(count);
        public void Dispose() { }
    }

    private sealed class Session(ImapClient client, ConnectionLog.Connection? connection) : IImapSession
    {
        private readonly IMailFolder _inbox = client.Inbox!;

        public int Count => _inbox.Count;

        public uint Validity => _inbox.UidValidity;

        public Task<IReadOnlyList<uint>> FindAsync(ImapFind find, CancellationToken ct) => Asked(async () =>
        {
            SearchQuery query = SearchQuery.All;
            if (find.Since is { } since) query = query.And(SearchQuery.DeliveredAfter(since.Date));
            if (find.UnreadOnly) query = query.And(SearchQuery.NotSeen);
            if (find.From is { Length: > 0 } from) query = query.And(SearchQuery.FromContains(from));
            if (find.MessageId is { Length: > 0 } id) query = query.And(SearchQuery.HeaderContains("Message-ID", id));
            var found = await _inbox.SearchAsync(query, ct).ConfigureAwait(false);
            return (IReadOnlyList<uint>)found.Select(u => u.Id).Order().ToList();
        }, ct);

        public Task<IReadOnlyList<ImapHead>> HeadsAsync(IReadOnlyList<uint> uids, CancellationToken ct) => Asked(async () =>
        {
            if (uids.Count == 0) return [];
            var request = new FetchRequest(MessageSummaryItems.UniqueId | MessageSummaryItems.Size,
                [HeaderId.From, HeaderId.Subject, HeaderId.Date, HeaderId.MessageId]);
            var found = await _inbox.FetchAsync(Ids(uids), request, ct).ConfigureAwait(false);
            return (IReadOnlyList<ImapHead>)found.Where(m => m.UniqueId.IsValid).Select(m => new ImapHead(m.UniqueId.Id, m.Size ?? 0, Lines(m.Headers))).ToList();
        }, ct);

        public Task<byte[]> MailAsync(uint uid, int? max, CancellationToken ct) => Bytes(uid, max is { } m
            ? () => _inbox.GetStreamAsync(new UniqueId(uid), 0, m, ct)
            : () => _inbox.GetStreamAsync(new UniqueId(uid), ct), ct);

        public Task<byte[]> HeaderAsync(uint uid, CancellationToken ct) => Bytes(uid, () => _inbox.GetStreamAsync(new UniqueId(uid), "HEADER", ct), ct);

        public Task<IReadOnlyList<ImapPart>> PartsAsync(uint uid, CancellationToken ct) => Asked(async () =>
        {
            var found = await _inbox.FetchAsync(Ids([uid]), new FetchRequest(MessageSummaryItems.UniqueId | MessageSummaryItems.BodyStructure), ct).ConfigureAwait(false);
            var leaves = new List<ImapPart>();
            if (found.FirstOrDefault()?.Body is { } body) Walk(body, leaves);
            return (IReadOnlyList<ImapPart>)leaves;
        }, ct);

        public Task<Stream> PartAsync(uint uid, string section, int? max, Action? moving, CancellationToken ct) => Asked(async () =>
        {
            var progress = moving is null ? null : new Progress(moving);
            try
            {
                return max is { } m
                    ? await _inbox.GetStreamAsync(new UniqueId(uid), section, 0, m, ct, progress).ConfigureAwait(false)
                    : await _inbox.GetStreamAsync(new UniqueId(uid), section, ct, progress).ConfigureAwait(false);
            }
            catch (MessageNotFoundException)
            {
                return Stream.Null;
            }
        }, ct);

        /// <summary>Signs out; a server that does not answer is left after two seconds.</summary>
        public async ValueTask DisposeAsync()
        {
            try
            {
                using var soon = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await client.DisconnectAsync(true, soon.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // gone already
            }

            client.Dispose();
            connection?.End(true);
        }

        private Task<byte[]> Bytes(uint uid, Func<Task<Stream>> ask, CancellationToken ct) => Asked(async () =>
        {
            try
            {
                await using var body = await ask().ConfigureAwait(false);
                using var held = new MemoryStream();
                await body.CopyToAsync(held, ct).ConfigureAwait(false);
                return held.ToArray();
            }
            catch (MessageNotFoundException)
            {
                return [];
            }
        }, ct);

        /// <summary>One question to the server. Failed: it said no to this one and is still there; ServerUnreachable: the connection is gone.</summary>
        private async Task<T> Asked<T>(Func<Task<T>> ask, CancellationToken ct)
        {
            try
            {
                return await ask().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                throw new ImapException(e is ImapCommandException && client.IsConnected ? MailTrouble.Failed : MailTrouble.ServerUnreachable, e);
            }
        }

        private static List<UniqueId> Ids(IReadOnlyList<uint> uids) => uids.Select(u => new UniqueId(u)).ToList();

        /// <summary>The header lines as they were sent (folded lines kept), read as UTF-8 as a whole mail is.</summary>
        private static string Lines(HeaderList? headers)
        {
            var all = new MemoryStream();
            foreach (var header in headers ?? [])
            {
                all.Write(header.RawField);
                all.WriteByte((byte)':');
                all.Write(header.RawValue);
                if (header.RawValue is not [.., (byte)'\n']) all.WriteByte((byte)'\n');
            }

            return Encoding.UTF8.GetString(all.ToArray()).Replace("\r\n", "\n");
        }

        /// <summary>The leaves in the mail's order; an attached mail is one file, not walked into, as in an .eml.</summary>
        private static void Walk(BodyPart part, List<ImapPart> leaves)
        {
            if (part is BodyPartMultipart many)
            {
                foreach (var one in many.BodyParts) Walk(one, leaves);
                return;
            }

            var basic = part as BodyPartBasic;
            var lines = new StringBuilder(Line(part.ContentType.ToString()));
            if (basic?.ContentTransferEncoding is { Length: > 0 } encoding) lines.Append(Line("Content-Transfer-Encoding: " + encoding));
            if (basic?.ContentDisposition is { } disposition) lines.Append(Line(disposition.ToString()));
            if (basic?.ContentId is { Length: > 0 } id) lines.Append(Line("Content-ID: <" + id.Trim().Trim('<', '>') + ">"));
            leaves.Add(new ImapPart(part.PartSpecifier is { Length: > 0 } at ? at : "1", lines.ToString(), basic?.Octets ?? 0));

            static string Line(string text) => text.Replace("\r", string.Empty).Replace("\n", " ").Trim() + "\n";
        }

        private sealed class Progress(Action moving) : ITransferProgress
        {
            public void Report(long bytesTransferred, long totalSize) => moving();

            public void Report(long bytesTransferred) => moving();
        }
    }
}
