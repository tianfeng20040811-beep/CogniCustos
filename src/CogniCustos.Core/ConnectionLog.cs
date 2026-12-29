using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CogniCustos.Core;

/// <summary>Connections to one host, one after the other within a few minutes.</summary>
/// <param name="At">When the last of them began.</param>
/// <param name="Place">One of <see cref="NetworkContacts.Places"/>.</param>
/// <param name="Host">The host asked, and the one it was passed on to; never a path, a name or an address of a page.</param>
/// <param name="Times">How many.</param>
/// <param name="Bytes">What was received in all; null when that cannot be known (the sign-in window, a download Ollama makes).</param>
/// <param name="Failed">How many did not end well: no connection, an error answered, broken off or not ended when the program closed.</param>
public sealed record ConnectionRow(DateTimeOffset At, string Place, string Host, int Times, long? Bytes, int Failed);

/// <summary>
/// Every connection out of this computer (ruling of 12-24, after design 45, 1-7 C): the kind, the host, the time, how much was received
/// and whether it ended well. Never what was sent or received. One file, <c>&lt;data&gt;\state\connections.jsonl</c>: a line when a
/// connection begins, a line when it ends, so one the program was closed in stands there too. This computer talking to itself (Ollama,
/// a server of the student's own on it) is no connection out. Never throws: a connection goes ahead whether or not it could be written.
/// </summary>
public static class ConnectionLog
{
    public const string FileName = "connections.jsonl";

    /// <summary>The newest ones kept; the file is cut back to them when the program starts.</summary>
    public const int Keep = 1000;

    private static readonly TimeSpan Together = TimeSpan.FromMinutes(5);
    private static readonly object Gate = new();
    private static readonly List<Line> Lines = [];
    private static string? _path;
    private static long _next;

    private sealed class Line
    {
        public required string Id { get; init; }
        public required DateTimeOffset At { get; init; }
        public required string Place { get; init; }
        public required string Host { get; set; }
        public long? Bytes { get; set; }
        public bool? Ok { get; set; }
        public bool Running { get; set; }
    }

    /// <summary>From now on the connections are kept in <paramref name="path"/>; null: in memory only. A line that cannot be read is left out.</summary>
    public static void Configure(string? path)
    {
        lock (Gate)
        {
            _path = path;
            Lines.Clear();
            if (path is null) return;
            try
            {
                if (!File.Exists(path)) return;
                var known = new Dictionary<string, Line>(StringComparer.Ordinal);
                var read = 0;
                foreach (var text in File.ReadLines(path))
                {
                    read++;
                    if (Parse(text) is not { } o || Text(o, "id") is not { } id) continue;
                    if (Text(o, "place") is { } place && Text(o, "host") is { } host
                        && DateTimeOffset.TryParse(Text(o, "at"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                        Lines.Add(known[id] = new Line { Id = id, At = at, Place = place, Host = host });
                    else if (known.TryGetValue(id, out var begun))
                    {
                        begun.Ok = o["ok"] is JsonValue ok && ok.TryGetValue<bool>(out var b) && b;
                        begun.Bytes = o["bytes"] is JsonValue n && n.TryGetValue<long>(out var bytes) ? bytes : null;
                        if (Text(o, "to") is { } to) begun.Host += " → " + to;
                    }
                }

                if (Lines.Count > Keep) Lines.RemoveRange(0, Lines.Count - Keep);
                // two lines for each at most: more means that old ones are still in the file
                if (read <= 2 * Keep) return;
                var temp = path + ".tmp";
                File.WriteAllLines(temp, Lines.SelectMany(Written));
                File.Move(temp, path, overwrite: true);
            }
            catch (Exception)
            {
                // what could be read stands; the next connections are added
            }
        }
    }

    private static IEnumerable<string> Written(Line line)
    {
        var hosts = line.Host.Split(" → ", 2);
        yield return Begun(line, hosts[0]);
        if (line.Ok is { } ok) yield return Ended(line.Id, line.Bytes, ok, hosts.Length > 1 ? hosts[1] : null);
    }

    private static string Begun(Line line, string host) =>
        new JsonObject { ["id"] = line.Id, ["at"] = line.At.ToString("o", CultureInfo.InvariantCulture), ["place"] = line.Place, ["host"] = host }.ToJsonString();

    private static string Ended(string id, long? bytes, bool ok, string? to)
    {
        var o = new JsonObject { ["id"] = id, ["ok"] = ok };
        if (bytes is { } n) o["bytes"] = n;
        if (to is not null) o["to"] = to;
        return o.ToJsonString();
    }

    private static JsonObject? Parse(string text)
    {
        try { return JsonNode.Parse(text) as JsonObject; }
        catch (JsonException) { return null; } // a line cut off when the power went
    }

    private static string? Text(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;

    /// <summary>A connection begins now. Null when it does not leave this computer.</summary>
    public static Connection? Begin(string place, string? host)
    {
        host = host?.Trim().Trim('[', ']').ToLowerInvariant();
        if (string.IsNullOrEmpty(host) || IsHere(host)) return null;
        try
        {
            var line = new Line { Id = $"{DateTime.UtcNow.Ticks:x}-{Interlocked.Increment(ref _next)}", At = NetworkContacts.Clock(), Place = place, Host = host };
            lock (Gate)
            {
                Lines.Add(line);
                if (Lines.Count > Keep) Lines.RemoveAt(0);
                Append(Begun(line, host));
            }

            return new Connection(line);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The self-test's servers are on this computer: it has them counted as if they were not.</summary>
    public static bool HereToo { get; set; }

    private static bool IsHere(string host) =>
        !HereToo && (host == "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal) || IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip));

    /// <summary>Only into a folder that is already there. Called under the lock.</summary>
    private static void Append(string text)
    {
        if (_path is null) return;
        try
        {
            if (Directory.Exists(Path.GetDirectoryName(_path))) File.AppendAllText(_path, text + "\n", new UTF8Encoding(false));
        }
        catch (Exception)
        {
            // this line is lost; the connection itself is not stopped
        }
    }

    /// <summary>The newest first; those to one host that follow each other within five minutes are one row (the portal is read page by page).</summary>
    public static IReadOnlyList<ConnectionRow> Recent(int count)
    {
        var rows = new List<ConnectionRow>();
        lock (Gate)
        {
            DateTimeOffset before = default;
            foreach (var line in Enumerable.Reverse(Lines))
            {
                var failed = line.Ok == true || line.Running ? 0 : 1;
                if (rows.Count > 0 && rows[^1] is var last && last.Place == line.Place && last.Host == line.Host && before - line.At < Together)
                    rows[^1] = last with { Times = last.Times + 1, Failed = last.Failed + failed, Bytes = last.Bytes is null && line.Bytes is null ? null : (last.Bytes ?? 0) + (line.Bytes ?? 0) };
                else if (rows.Count == count) break;
                else rows.Add(new ConnectionRow(line.At, line.Place, line.Host, 1, line.Bytes, failed));
                before = line.At;
            }
        }

        return rows;
    }

    /// <summary>One connection under way. <see cref="End"/> counts once; disposed without it, the connection did not end well.</summary>
    public sealed class Connection : IDisposable
    {
        private readonly Line _line;
        private long _bytes;
        private int _ended;

        internal Connection(object line)
        {
            _line = (Line)line;
            _line.Running = true;
        }

        public void Received(int bytes) => Interlocked.Add(ref _bytes, bytes);

        public long Bytes => Interlocked.Read(ref _bytes);

        /// <param name="counted">False when nobody counted what came.</param>
        /// <param name="to">The host it was passed on to, when that is another one.</param>
        public void End(bool ok, bool counted = true, string? to = null)
        {
            if (Interlocked.Exchange(ref _ended, 1) != 0) return;
            lock (Gate)
            {
                _line.Running = false;
                _line.Ok = ok;
                _line.Bytes = counted ? Bytes : null;
                to = to?.ToLowerInvariant();
                if (to == _line.Host) to = null;
                if (to is not null) _line.Host += " → " + to;
                Append(Ended(_line.Id, _line.Bytes, ok, to));
            }
        }

        public void Dispose() => End(false);
    }

    // ---------- HTTP: the answer is counted while it is read ----------

    /// <summary>The answer's body behind a counter; the connection has ended when it was read to its end or let go of.</summary>
    internal static void Count(HttpResponseMessage response, Stream body, Connection connection)
    {
        var old = response.Content;
        var status = (int)response.StatusCode;
        var to = response.RequestMessage?.RequestUri?.Host;
        // an answer that sends the program elsewhere is complete without its body
        var expected = status is >= 300 and < 400 ? 0 : old.Headers.ContentLength;
        var content = new StreamContent(new CountedStream(body, connection, all => connection.End(status < 400 && (all || expected is null || connection.Bytes >= expected), to: to), old));
        foreach (var header in old.Headers) content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        response.Content = content;
    }

    private sealed class CountedStream(Stream inner, Connection connection, Action<bool> end, IDisposable owner) : Stream
    {
        private int Took(int read, int asked)
        {
            if (read > 0) connection.Received(read);
            else if (asked > 0) end(true);
            return read;
        }

        public override int Read(byte[] buffer, int offset, int count) => Took(inner.Read(buffer, offset, count), count);
        public override int Read(Span<byte> buffer) => Took(inner.Read(buffer), buffer.Length);
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Took(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false), buffer.Length);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                end(false);
                inner.Dispose();
                owner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
