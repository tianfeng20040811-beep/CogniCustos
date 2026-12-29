using System.Globalization;
using System.Text.Json.Nodes;

namespace CogniCustos.Core;

/// <summary>
/// Design 45, 1-7 C: when each place last connected out, for Settings › 离线与网络 (Offline and network). Only the time, to the
/// minute, never what went out: what goes to a model stays in the outbound record (<see cref="OutboundAudit"/>), and each connection
/// of every place, without what it carried, in <see cref="ConnectionLog"/>. One small file, <c>&lt;data&gt;\state\network-last.json</c>, named once when the runtime starts
/// (<see cref="Configure"/>). Never throws: a contact goes ahead whether or not its time could be written.
/// </summary>
public static class NetworkContacts
{
    /// <summary>A cloud model account: chat, the reader, the review sheet and the account's test.</summary>
    public const string Cloud = "cloud";

    /// <summary>The school portal: its reads and the sign-in check after the sign-in window.</summary>
    public const string Portal = "portal";

    /// <summary>The web pages the student added (the daily read, and one page read from 网页读取).</summary>
    public const string Web = "web";

    /// <summary>检查新版本: GitHub's latest release, and its zip when it is newer.</summary>
    public const string Update = "update";

    /// <summary>A model download: the app's own (the built-in models, the speech model) and a pull it asks Ollama for.</summary>
    public const string Download = "download";

    /// <summary>A mail account's 测试: the receiving server, asked only whether it answers.</summary>
    public const string Mail = "mail";

    /// <summary>The sign-in window (WebView2) on the portal's sign-in pages.</summary>
    public const string SignIn = "sign-in";

    /// <summary>Ollama, on this computer or (design 04, G15) another one.</summary>
    public const string Ollama = "ollama";

    /// <summary>Every place, in the order the settings section lists them.</summary>
    public static IReadOnlyList<string> Places { get; } = [Cloud, Portal, Web, Update, Download, Mail, SignIn, Ollama];

    public const string FileName = "network-last.json";

    private const string Format = "yyyy-MM-dd'T'HH:mm";

    private static readonly object Gate = new();
    private static readonly Dictionary<string, DateTime> Times = new(StringComparer.Ordinal);
    private static string? _path;

    /// <summary>The clock a contact is stamped with; the checks move it.</summary>
    public static Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    /// <summary>Where the times are kept now; null keeps them in memory only (the checks, a host with no data folder).</summary>
    public static string? FilePath
    {
        get { lock (Gate) return _path; }
    }

    /// <summary>
    /// From now on the times are kept in <paramref name="path"/>, starting from what that file holds. A file that cannot be read
    /// counts as empty and is written over at the next contact: it only ever held times.
    /// </summary>
    public static void Configure(string? path)
    {
        lock (Gate)
        {
            _path = path;
            Times.Clear();
            if (path is null) return;
            try
            {
                if (!File.Exists(path) || JsonNode.Parse(File.ReadAllText(path)) is not JsonObject file) return;
                foreach (var (place, value) in file)
                    if (Places.Contains(place) && value is JsonValue v && v.TryGetValue<string>(out var text)
                        && DateTime.TryParseExact(text, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                        Times[place] = at;
            }
            catch (Exception)
            {
                Times.Clear();
            }
        }
    }

    /// <summary>
    /// A contact with <paramref name="place"/> starts now. The file is written at most once a minute for each place, and only into a
    /// folder that is already there (a data folder taken away since is not made again).
    /// </summary>
    public static void Touch(string place)
    {
        DateTime now;
        try
        {
            now = Clock();
        }
        catch (Exception)
        {
            return;
        }

        var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, DateTimeKind.Unspecified);
        lock (Gate)
        {
            if (Times.TryGetValue(place, out var last) && last == minute) return;
            Times[place] = minute;
            if (_path is null) return;
            try
            {
                if (!Directory.Exists(Path.GetDirectoryName(_path))) return;
                var file = new JsonObject();
                foreach (var key in Places)
                    if (Times.TryGetValue(key, out var at))
                        file[key] = at.ToString(Format, CultureInfo.InvariantCulture);
                var temp = _path + ".tmp";
                File.WriteAllText(temp, file.ToJsonString());
                File.Move(temp, _path, overwrite: true);
            }
            catch (Exception)
            {
                // the time is lost; the contact itself is not stopped
            }
        }
    }

    /// <summary>When <paramref name="place"/> last connected, to the minute; null when it has not since the times were kept.</summary>
    public static DateTime? Last(string place)
    {
        lock (Gate) return Times.TryGetValue(place, out var at) ? at : null;
    }

    /// <summary>
    /// A message handler that stamps <paramref name="place"/> before each request it passes on, and keeps the request in the list of
    /// connections (<see cref="ConnectionLog"/>): its host, and how much came back.
    /// </summary>
    public static HttpMessageHandler Counting(string place, HttpMessageHandler? inner = null) =>
        new CountingHandler(place, inner ?? new HttpClientHandler());

    private sealed class CountingHandler(string place, HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Touch(place);
            if (ConnectionLog.Begin(place, request.RequestUri?.Host) is not { } connection)
                return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            try
            {
                var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
                ConnectionLog.Count(response, await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), connection);
                return response;
            }
            catch
            {
                connection.End(false);
                throw;
            }
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Touch(place);
            if (ConnectionLog.Begin(place, request.RequestUri?.Host) is not { } connection) return base.Send(request, cancellationToken);
            try
            {
                var response = base.Send(request, cancellationToken);
                ConnectionLog.Count(response, response.Content.ReadAsStream(cancellationToken), connection);
                return response;
            }
            catch
            {
                connection.End(false);
                throw;
            }
        }
    }
}
