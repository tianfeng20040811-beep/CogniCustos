using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>One request the made-up portal answered: what was asked, under which host name, and whether its session was valid.</summary>
internal sealed record PortalFakeRequest(string Method, string Target, string Host, bool SignedIn);

/// <summary>
/// A made-up Moodle on this computer's loopback address, for <c>--check</c> and for trying the app without the
/// school's site (<c>--portal-fake [port]</c>). It has a sign-in page that sets a session cookie and sends the
/// browser to the dashboard, the dashboard, the month and upcoming calendar, one course page, two assignment
/// pages, a quiz page, and a course planner behind Moodle's wrapper page. Without a valid session every page
/// sends the browser to the sign-in page, as Moodle does.
///
/// Every course, title, date and text here is invented (dates count from today, so it never goes stale), and
/// every page carries <see cref="PageMarker"/>, so a check can tell that no page content reached a place it
/// must never be. It listens on 127.0.0.1 only and never contacts anything.
/// </summary>
internal sealed class PortalFakeSite : IDisposable
{
    public const string SessionCookie = "MoodleSession";

    public const string CourseCode = "ABC101";

    /// <summary>A phrase in every page this site serves.</summary>
    public const string PageMarker = "Made-up portal page text 7f3a";

    private const string Html = "text/html; charset=utf-8";

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _sync = new();
    private readonly HashSet<string> _sessions = new(StringComparer.Ordinal);
    private readonly List<PortalFakeRequest> _requests = [];
    private readonly DateTime _today;

    public PortalFakeSite(int port = 0, DateTime? today = null)
    {
        _today = (today ?? DateTime.Today).Date;
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoopAsync);
    }

    public int Port { get; }

    public string Origin => "http://127.0.0.1:" + Port.ToString(CultureInfo.InvariantCulture);

    /// <summary>The dashboard: the address the student saves.</summary>
    public string Seed => Origin + "/my/";

    /// <summary>Essay 1 is due two days later than at first (a time-changed card).</summary>
    public bool EssayMoved { get; set; }

    /// <summary>Lab Report 3 is no longer on the portal (a gone card).</summary>
    public bool LabDropped { get; set; }

    /// <summary>The dashboard also links the calendar under the name "localhost": another site name, which a read must not use.</summary>
    public bool LinkOtherHost { get; set; }

    /// <summary>The course page answers this late.</summary>
    public TimeSpan CourseDelay { get; set; }

    public IReadOnlyList<PortalFakeRequest> Requests
    {
        get { lock (_sync) return _requests.ToList(); }
    }

    public int RequestCount
    {
        get { lock (_sync) return _requests.Count; }
    }

    /// <summary>Every session ends, as when the portal's sign-in times out.</summary>
    public void ExpireSessions()
    {
        lock (_sync) _sessions.Clear();
    }

    /// <summary>What a browser does on the sign-in page: send the form, keep the cookie the site sets. Null when none came back.</summary>
    public async Task<PortalCookie?> SignInAsync(CancellationToken ct = default)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false });
        using var form = new FormUrlEncodedContent([new KeyValuePair<string, string>("username", "made-up-student")]);
        using var response = await http.PostAsync(Origin + "/login/index.php", form, ct).ConfigureAwait(false);
        if (!response.Headers.TryGetValues("Set-Cookie", out var values)) return null;

        foreach (var value in values)
        {
            var pair = value.Split(';', 2)[0];
            var equals = pair.IndexOf('=');
            if (equals > 0 && pair[..equals].Trim() == SessionCookie)
                return new PortalCookie(SessionCookie, pair[(equals + 1)..].Trim(), "127.0.0.1", "/", Secure: false);
        }

        return null;
    }

    public void Dispose()
    {
        _stop.Cancel();
        try
        {
            _listener.Stop();
        }
        catch (SocketException)
        {
            // already stopped
        }
    }

    /// <summary><c>--portal-fake [port]</c>: serve the made-up portal until the process is stopped.</summary>
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* a redirected console may refuse */ }

        var index = Array.IndexOf(args, "--portal-fake");
        var port = index + 1 < args.Length && int.TryParse(args[index + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var asked)
            ? asked
            : 0;

        using var site = new PortalFakeSite(port);
        using var stop = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Set();
        };

        Console.WriteLine("Made-up portal (no real data, this computer only): " + site.Seed);
        Console.WriteLine("Save that address in the app's School portal settings; any user name signs in. Stop with Ctrl+C.");
        stop.Wait();
        return 0;
    }

    // ---------- the server ----------

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return;   // stopped
            }

            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                var (head, body) = await ReadRequestAsync(stream).ConfigureAwait(false);
                if (head is null) return;

                var lines = head.Split("\r\n");
                var first = lines[0].Split(' ');
                if (first.Length < 2) return;
                var method = first[0].ToUpperInvariant();
                var target = first[1];
                string Header(string name) =>
                    lines.Skip(1)
                        .Where(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
                        .Select(l => l[(name.Length + 1)..].Trim())
                        .FirstOrDefault() ?? string.Empty;

                var signedIn = HasSession(Header("Cookie"));
                lock (_sync) _requests.Add(new PortalFakeRequest(method, target, Header("Host"), signedIn));
                _ = body;

                var answer = Answer(method, target, signedIn);
                if (answer.Delay > TimeSpan.Zero) await Task.Delay(answer.Delay, _stop.Token).ConfigureAwait(false);
                await WriteAsync(stream, answer).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // the client went away, or the site stopped: nothing to answer
            }
        }
    }

    /// <summary>The request head (up to the blank line) and the body its Content-Length announces.</summary>
    private static async Task<(string? Head, byte[] Body)> ReadRequestAsync(NetworkStream stream)
    {
        var buffer = new List<byte>(4096);
        var chunk = new byte[4096];
        int end;
        while ((end = HeadEnd(buffer)) < 0)
        {
            if (buffer.Count > 64 * 1024) return (null, []);
            var read = await stream.ReadAsync(chunk).ConfigureAwait(false);
            if (read == 0) return (null, []);
            buffer.AddRange(chunk.AsSpan(0, read).ToArray());
        }

        var head = Encoding.ASCII.GetString(buffer.GetRange(0, end).ToArray());
        var length = 0;
        foreach (var line in head.Split("\r\n"))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                int.TryParse(line["Content-Length:".Length..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out length);
        }

        var body = buffer.Skip(end + 4).ToList();
        while (body.Count < Math.Min(length, 64 * 1024))
        {
            var read = await stream.ReadAsync(chunk).ConfigureAwait(false);
            if (read == 0) break;
            body.AddRange(chunk.AsSpan(0, read).ToArray());
        }

        return (head, body.ToArray());
    }

    private static int HeadEnd(List<byte> buffer)
    {
        for (var i = 3; i < buffer.Count; i++)
        {
            if (buffer[i - 3] == '\r' && buffer[i - 2] == '\n' && buffer[i - 1] == '\r' && buffer[i] == '\n') return i - 3;
        }

        return -1;
    }

    private sealed record FakeAnswer(int Status, string ContentType, byte[] Body)
    {
        public string? Location { get; init; }

        public string? SetCookie { get; init; }

        public string? Disposition { get; init; }

        public TimeSpan Delay { get; init; }
    }

    private static async Task WriteAsync(NetworkStream stream, FakeAnswer answer)
    {
        var reason = answer.Status switch { 200 => "OK", 303 => "See Other", 404 => "Not Found", _ => "Status" };
        var head = new StringBuilder();
        head.Append(CultureInfo.InvariantCulture, $"HTTP/1.1 {answer.Status} {reason}\r\n");
        head.Append("Content-Type: ").Append(answer.ContentType).Append("\r\n");
        head.Append(CultureInfo.InvariantCulture, $"Content-Length: {answer.Body.Length}\r\n");
        if (answer.Location is { } location) head.Append("Location: ").Append(location).Append("\r\n");
        if (answer.SetCookie is { } cookie) head.Append("Set-Cookie: ").Append(cookie).Append("\r\n");
        if (answer.Disposition is { } disposition) head.Append("Content-Disposition: ").Append(disposition).Append("\r\n");
        head.Append("Cache-Control: no-store\r\nConnection: close\r\n\r\n");

        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString())).ConfigureAwait(false);
        await stream.WriteAsync(answer.Body).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
    }

    private bool HasSession(string cookieHeader)
    {
        foreach (var part in cookieHeader.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = part.IndexOf('=');
            if (equals <= 0 || part[..equals] != SessionCookie) continue;
            lock (_sync)
            {
                if (_sessions.Contains(part[(equals + 1)..])) return true;
            }
        }

        return false;
    }

    // ---------- the pages ----------

    private FakeAnswer Answer(string method, string target, bool signedIn)
    {
        var path = target.Split('?', 2)[0];
        var query = target.Contains('?') ? target[(target.IndexOf('?') + 1)..] : string.Empty;
        string? Query(string name) => query.Split('&')
            .Select(p => p.Split('=', 2))
            .Where(p => p.Length == 2 && p[0] == name)
            .Select(p => Uri.UnescapeDataString(p[1]))
            .FirstOrDefault();

        if (path.Equals("/login/index.php", StringComparison.OrdinalIgnoreCase))
        {
            if (method != "POST") return Page(LoginPage());

            // any name signs in: the session is a random value, kept only in this process
            var session = Guid.NewGuid().ToString("N");
            lock (_sync) _sessions.Add(session);
            return new FakeAnswer(303, Html, [])
            {
                Location = Seed,
                SetCookie = $"{SessionCookie}={session}; path=/; HttpOnly",
            };
        }

        if (path.Equals("/login/logout.php", StringComparison.OrdinalIgnoreCase))
        {
            ExpireSessions();
            return new FakeAnswer(303, Html, []) { Location = Origin + "/login/index.php" };
        }

        // Moodle sends a visitor without a session to its sign-in page
        if (!signedIn) return new FakeAnswer(303, Html, []) { Location = Origin + "/login/index.php" };

        switch (path.ToLowerInvariant())
        {
            case "/" or "/my" or "/my/" or "/my/index.php":
                return Page(Dashboard());
            case "/calendar/view.php":
                return Page(Query("view") == "upcoming" ? Upcoming() : Month());
            case "/course/view.php":
                return Page(CoursePage()) with { Delay = CourseDelay };
            case "/mod/assign/view.php":
                return Query("id") switch
                {
                    "41" => Page(Assignment("Essay 1", EssayDue, "11:59 PM", "No submissions have been made yet")),
                    "42" when !LabDropped => Page(Assignment("Lab Report 3", LabDue, "5:00 PM", "Submitted for grading")),
                    _ => NotFound(),
                };
            case "/mod/quiz/view.php" when Query("id") == "43":
                return Page(Wrap("ABC101: Quiz 2", "<p>Quiz 2 closes on " + Long(QuizDue) + ". Made-up quiz.</p>"));
            case "/mod/resource/view.php" when Query("id") == "51":
                return Page(Wrap("ABC101: Course Planner",
                    "<p>Click the link to open the file.</p><a href=\"/pluginfile.php/51/mod_resource/content/1/course-planner.txt\">course-planner.txt</a>"));
            case "/pluginfile.php/51/mod_resource/content/1/course-planner.txt":
                return new FakeAnswer(200, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(PlannerText()))
                {
                    Disposition = "inline; filename=\"course-planner.txt\"",
                };
            default:
                return NotFound();
        }
    }

    private DateTime EssayDue => _today.AddDays(EssayMoved ? 6 : 4);

    private DateTime LabDue => _today.AddDays(7);

    private DateTime QuizDue => _today.AddDays(10);

    private static FakeAnswer Page(string html) => new(200, Html, Encoding.UTF8.GetBytes(html));

    private static FakeAnswer NotFound() => new(404, Html, Encoding.UTF8.GetBytes(Wrap("Not found", "<p>This made-up page does not exist.</p>")));

    private static string Wrap(string title, string body) =>
        $"<html><head><title>{title} | made-up portal</title></head><body><p>{PageMarker}</p>{body}</body></html>";

    private static string Long(DateTime day) => day.ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture);

    private static string LoginPage() => Wrap("Log in to the site",
        "<form action=\"/login/index.php\" method=\"post\"><label>Username <input name=\"username\"></label> "
        + "<label>Password <input type=\"password\" name=\"password\"></label> <button type=\"submit\">Log in</button></form>"
        + "<p>This is a made-up portal on this computer: any user name signs in, and no password is checked.</p>");

    private string Dashboard()
    {
        var other = LinkOtherHost
            ? $"<a href=\"http://localhost:{Port.ToString(CultureInfo.InvariantCulture)}/calendar/view.php?view=day\">Calendar (another address)</a>"
            : string.Empty;
        return Wrap("Dashboard",
            $"<a href=\"/course/view.php?id=101\">{CourseCode} Made-up Course</a> "
            + "<a href=\"/calendar/view.php?view=month\">Calendar</a> " + other
            + " <a href=\"https://accounts.example.com/profile\">Account</a>");
    }

    /// <summary>The month view: a day anchor before each event, as Moodle prints it.</summary>
    private string Month()
    {
        var events = new List<(DateTime Day, string Component, string Type, string Href, string Title)>
        {
            (EssayDue, "mod_assign", "due", "/mod/assign/view.php?id=41", "Essay 1 is due"),
        };
        if (!LabDropped) events.Add((LabDue, "mod_assign", "due", "/mod/assign/view.php?id=42", "Lab Report 3 is due"));
        events.Add((QuizDue, "mod_quiz", "close", "/mod/quiz/view.php?id=43", "Quiz 2 closes"));

        var html = new StringBuilder("<p>Made-up month calendar.</p>");
        foreach (var (day, component, type, href, title) in events.OrderBy(e => e.Day))
        {
            html.Append(CultureInfo.InvariantCulture,
                $"<a data-action=\"view-day-link\" data-year=\"{day.Year}\" data-month=\"{day.Month}\" data-day=\"{day.Day}\" data-timestamp=\"1\"></a>");
            html.Append(CultureInfo.InvariantCulture,
                $"<div data-region=\"day-content\"><ul><li data-region=\"event-item\" data-event-component=\"{component}\" data-event-eventtype=\"{type}\">");
            html.Append(CultureInfo.InvariantCulture, $"<a href=\"{href}\"><span class=\"eventname\">{title}</span></a></li></ul></div>");
        }

        return Wrap("Calendar", html.ToString());
    }

    /// <summary>The upcoming view without times: the deadlines take their time of day from the assignment pages.</summary>
    private static string Upcoming() => Wrap("Upcoming events", "<p>No upcoming events with a time in this made-up calendar.</p>");

    private string CoursePage()
    {
        var activities = new List<(string Kind, int Id, string Title, string TypeWord)> { ("assign", 41, "Essay 1", "Assignment") };
        if (!LabDropped) activities.Add(("assign", 42, "Lab Report 3", "Assignment"));
        activities.Add(("quiz", 43, "Quiz 2", "Quiz"));
        activities.Add(("resource", 51, "Course Planner", "File"));

        var html = new StringBuilder("<p>Made-up course page.</p>");
        foreach (var (kind, id, title, typeWord) in activities)
        {
            html.Append(CultureInfo.InvariantCulture,
                $"<a href=\"/mod/{kind}/view.php?id={id}\" class=\" aalink stretched-link\" onclick=\"\"><span class=\"instancename\">{title} <span class=\"accesshide \" > {typeWord}</span></span></a>");
        }

        return $"<html><head><title>Course: {CourseCode} MADE-UP COURSE | made-up portal</title></head><body><p>{PageMarker}</p>{html}</body></html>";
    }

    /// <summary>An assignment page: the due date with its time and the submission status, in Moodle's table.</summary>
    private static string Assignment(string title, DateTime due, string time, string status) => Wrap($"{CourseCode}: {title}",
        "<table class=\"generaltable\">"
        + $"<tr><th>Due date</th><td>{Long(due)}, {time}</td></tr>"
        + $"<tr><th>Submission status</th><td>{status}</td></tr>"
        + "</table>");

    private string PlannerText() =>
        $"{CourseCode} made-up course planner.\n"
        + $"Week 1: introduction to the made-up course.\n"
        + $"Week 2: Essay 1 is due on {EssayDue.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.\n"
        + $"Week 3: Quiz 2 closes on {QuizDue.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.\n"
        + "Every line of this planner is invented for the sample check.\n";
}
