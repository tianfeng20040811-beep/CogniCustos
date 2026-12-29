using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Deviation list A24 (F1 step 2): the portal as read-only tools of the "web" MCP service.</summary>
internal static partial class Program
{
    private sealed class PortalWriteProbe : ITool
    {
        public ToolDescriptor Describe() => new("portal.write", "probe", [], ToolKind.Write);

        public Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default) =>
            Task.FromResult(ToolResult.Ok0("wrote"));
    }

    private static async Task PortalToolChecksAsync()
    {
        await Check("portal (A24): the read-only web service offers portal.status and portal.read and refuses a portal write tool", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "portaltool-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var asked = 0;
                rt.AddTool(PortalTools.Read(_ => { asked++; return Task.FromResult("read once"); }, rt.Portal, () => DateTime.Now));
                rt.SetMcp(true);
                var services = await rt.McpServicesAsync();
                var web = services.SingleOrDefault(s => s.Key == "web");
                var status = await rt.CallToolAsync(PortalTools.StatusName, new Dictionary<string, string>());
                var read = await rt.CallToolAsync(PortalTools.ReadName, new Dictionary<string, string>());

                var registry = new ToolRegistry();
                registry.Register(new PortalWriteProbe());
                registry.Register(PortalTools.Status(rt.Portal, () => DateTime.Now));
                await using var layer = await McpToolLayer.StartAsync(registry);
                var probe = layer.Services.SingleOrDefault(s => s.Key == "web");
                var write = await layer.InvokeAsync("portal.write", new Dictionary<string, string>());
                Console.WriteLine($"      web: {string.Join(",", web?.Tools ?? [])} ({web?.Transport}); status ok {status.Ok}; read ok {read.Ok} asked {asked}; probe offers {string.Join(",", probe?.Tools ?? [])}, refused {string.Join(",", probe?.Refused ?? [])}; write {write.Ok}");
                return web is { Transport: McpToolLayer.InProcess } && web.Tools.Contains(PortalTools.StatusName) && web.Tools.Contains(PortalTools.ReadName)
                       && status.Ok && status.Data is PortalLocalView { LastRead: null, Upcoming.Count: 0 }
                       && read.Ok && asked == 1
                       && probe is not null && probe.Refused.Contains("portal.write") && !probe.Tools.Contains("portal.write") && !write.Ok;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("portal (A24): offline, portal.read says it could not read and portal.status still answers; nothing is written", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "portaltool-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.WebSources.Allow("localhost");
                rt.Portal.Session.Replace([new PortalCookie("sid", "check", "localhost", "/", Secure: false)]);
                // a port nobody listens on stands for the network being cut; the read path answers in a value, not a throw
                var closed = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                closed.Start();
                var port = ((System.Net.IPEndPoint)closed.LocalEndpoint).Port;
                closed.Stop();
                PortalReadProblem? seen = null;
                rt.AddTool(PortalTools.Read(async ct =>
                {
                    var outcome = await rt.Portal.ScanAsync($"http://localhost:{port}/p/my/", ct);
                    seen = outcome.Problem;
                    return outcome.Problem == PortalReadProblem.Unreachable ? "offline" : outcome.Problem.ToString();
                }, rt.Portal, () => DateTime.Now));
                // a host whose read throws is said as "could not read", never a failed turn
                var throwing = PortalTools.Read(_ => throw new HttpRequestException("no network"), rt.Portal, () => DateTime.Now);

                var tasksBefore = (await rt.Tasks.ListAsync()).Count;
                var read = await rt.CallToolAsync(PortalTools.ReadName, new Dictionary<string, string>());
                var thrown = await throwing.InvokeAsync(new Dictionary<string, string>());
                var status = await rt.CallToolAsync(PortalTools.StatusName, new Dictionary<string, string>());
                var tasksAfter = (await rt.Tasks.ListAsync()).Count;
                Console.WriteLine($"      read: ok {read.Ok}, problem {seen}; thrown: ok {thrown.Ok} '{thrown.Content.Split('\n')[0]}'; status ok {status.Ok}; tasks {tasksBefore}->{tasksAfter}");
                return read.Ok && seen == PortalReadProblem.Unreachable && read.Content.StartsWith("offline")
                       && thrown.Ok && thrown.Content.Contains(nameof(HttpRequestException))
                       && status.Ok && tasksAfter == tasksBefore;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("portal (A24): after a read of the made-up portal, portal.status lists the quiz due from today as waiting in To confirm", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "portaltool-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.WebSources.Allow("localhost");
                rt.Portal.Session.Replace([new PortalCookie("sid", "check", "localhost", "/", Secure: false)]);
                var ahead = DateTime.Today.AddDays(5).ToString("dddd, d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ", 11:59 PM";
                var routes = new Dictionary<string, (int Status, string ContentType, string Body, string? Location)>
                {
                    ["/p/my/"] = (200, "text/html; charset=utf-8", """<html><body><a href="/p/course/view.php?id=7">ABC101</a></body></html>""", null),
                    ["/p/course/view.php"] = (200, "text/html; charset=utf-8", """
                        <html><head><title>Course: ABC101 MADE-UP COURSE | elearn</title></head><body>
                        <a href="/p/mod/quiz/view.php?id=601" class="aalink"><span class="instancename">Test 1 <span class="accesshide">Quiz</span></span></a>
                        </body></html>
                        """, null),
                    ["/p/mod/quiz/view.php?id=601"] = (200, "text/html; charset=utf-8", $"""
                        <html><head><title>ABC101: Test 1 | elearn</title></head><body>
                        <div data-region="activity-dates"><div><strong>Closes:</strong> {ahead}</div></div><p>No attempts have been made yet</p></body></html>
                        """, null),
                };
                using var server = new RoutedStubServer(routes);
                var outcome = await rt.Portal.ScanAsync(server.Base + "/p/my/");
                var status = await rt.CallToolAsync(PortalTools.StatusName, new Dictionary<string, string>());
                var view = status.Data as PortalLocalView;
                var item = view?.Upcoming.FirstOrDefault();
                // review 12-23: the read rows go after 90 days; with the quiz still stored, "never read on this computer" would be false
                rt.Portal.Log?.Prune(DateTimeOffset.Now.AddDays(PortalReadLog.KeepDays + 10));
                var later = PortalTools.Describe(rt.Portal.LocalView(DateOnly.FromDateTime(DateTime.Today)), DateTime.Now);
                if (rt.Portal.LocalView(DateOnly.FromDateTime(DateTime.Today)).LastRead is not null || PortalTools.SaysNeverRead(later) || !later.Contains("Test 1")) { Console.WriteLine("      after 90 days: " + later); return false; }
                var tasks = (await rt.Tasks.ListAsync()).Count;
                Console.WriteLine($"      read: new {outcome.Counts.NewDeadlines}; last read {view?.LastRead?.PagesRead} pages; first: {item?.Due} {item?.Time} {item?.Kind} '{item?.Title}' {item?.State}; waiting {view?.WaitingCards}; tasks {tasks}");
                return outcome.Counts.NewDeadlines == 1 && view is { LastRead.PagesRead: > 0, WaitingCards: 1 }
                       && item is { Kind: PortalEventKind.Test, Time: "23:59", State: PortalItemState.Waiting } && item.Title.Contains("Test 1")
                       && item.Due == DateTime.Today.AddDays(5).ToString("yyyy-MM-dd") && tasks == 0
                       && status.Content.Contains("Test 1");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}
