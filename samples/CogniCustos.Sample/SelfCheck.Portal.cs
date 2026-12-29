using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Portal.Windows;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// The school portal through the bridge (plan section 十.3), against <see cref="PortalFakeSite"/>: a made-up
/// Moodle on 127.0.0.1 with made-up courses. No WebView2 here: a made-up sign-in window does what a browser
/// does on the sign-in page. Every call goes through <see cref="IShellDataSource"/>, the seam the shell uses.
/// </summary>
internal static partial class SelfCheck
{
    /// <summary>The sign-in window, made up: it keeps a file in the browser folder (as WebView2 does) and signs in on the made-up site.</summary>
    private sealed class FakeLoginWindow(PortalFakeSite site)
    {
        public List<PortalLoginOptions> Opened { get; } = [];

        /// <summary>Set: the window stays open until this completes or the app cancels it.</summary>
        public TaskCompletionSource? Hold { get; set; }

        /// <summary>Set: the window ends this way instead of signing in.</summary>
        public PortalLoginEnd? EndWith { get; set; }

        /// <summary>Set: the window signs in, but its cookie belongs to another site.</summary>
        public bool ForeignCookie { get; set; }

        public string? LastCookieValue { get; private set; }

        public async Task<PortalLoginResult> RunAsync(PortalLoginOptions options, CancellationToken ct)
        {
            Opened.Add(options);
            Directory.CreateDirectory(options.ProfileDirectory);
            await File.WriteAllTextAsync(Path.Combine(options.ProfileDirectory, "Local State"), "{\"made-up\":true}", ct);

            if (Hold is { } hold)
            {
                try
                {
                    await hold.Task.WaitAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    return new PortalLoginResult(PortalLoginEnd.Cancelled, []) { Diagnostics = "cancelled by the app" };
                }
            }

            if (EndWith is { } end) return new PortalLoginResult(end, []) { Diagnostics = "made-up window" };

            if (ForeignCookie)
                return new PortalLoginResult(PortalLoginEnd.SignedIn,
                    [new PortalCookie("other", "made-up", "elsewhere.example", "/", Secure: false)]) { Diagnostics = "other(/)" };

            var cookie = await site.SignInAsync(ct);
            LastCookieValue = cookie?.Value;
            return cookie is null
                ? new PortalLoginResult(PortalLoginEnd.NoCookies, []) { Diagnostics = "no cookie" }
                : new PortalLoginResult(PortalLoginEnd.SignedIn, [cookie]) { Diagnostics = cookie.Name + "(" + cookie.Path + ")" };
        }
    }

    /// <summary>Collects reports at once, on the reporting thread (then runs an optional step, e.g. a cancel).</summary>
    private sealed class Collect<T>(Action<T>? then = null) : IProgress<T>
    {
        private readonly List<T> _items = [];

        public IReadOnlyList<T> Items
        {
            get { lock (_items) return _items.ToList(); }
        }

        public void Report(T value)
        {
            lock (_items) _items.Add(value);
            then?.Invoke(value);
        }
    }

    private static bool HasChinese(string? text) => (text ?? string.Empty).Any(c => c >= (char)0x4E00 && c <= (char)0x9FFF);

    /// <summary>The rows of one read sit together in To confirm (the batch header goes over the first).</summary>
    private static bool Together(IReadOnlyList<CardItem> rows, string readId)
    {
        var at = rows.Select((row, index) => (row, index)).Where(x => x.row.Portal?.ReadId == readId).Select(x => x.index).ToList();
        return at.Count > 0 && at[^1] - at[0] == at.Count - 1;
    }

    private static PortalLoginTexts LangLoginTexts() => new(
        Localizer.Get("Portal.Login.Title"), Localizer.Get("Portal.Login.Hint"), Localizer.Get("Portal.Login.Starting"),
        Localizer.Get("Portal.Login.Done"), Localizer.Get("Portal.Login.Cancel"));

    private static bool PortalChecks(string root)
    {
        var all = true;

        void Check(string name, bool ok, string detail = "")
        {
            all &= ok;
            Console.WriteLine($"portal   : {name}: {(ok ? "ok" : "FAIL")}{(detail.Length == 0 ? string.Empty : " (" + detail + ")")}");
        }

        // the interface texts: the bridge words the tag, the sign-in window and its refusals from them
        var language = Localizer.Current;
        try
        {
            // the interface texts are compiled Avalonia resources: the localiser loads them through the
            // platform's asset loader, so this windowless check sets the platform up once (nothing is shown).
            // No UI loop runs here, so the check keeps no synchronisation context: its blocking waits would
            // otherwise wait for continuations posted to a thread that is the one waiting.
            if (Avalonia.Application.Current is null)
            {
                Program.BuildAvaloniaApp().SetupWithoutStarting();
                SynchronizationContext.SetSynchronizationContext(null);
            }
            Localizer.SetLanguage(Localizer.Chinese);
        }
        catch (Exception ex)
        {
            Check("interface texts load", false, ex.GetType().Name + ": " + ex.Message);
            return false;
        }

        PromptCatalog.ConfigureLanguage("zh-CN");
        if (!Localizer.HasKey("Portal.Tag"))
        {
            Check("interface texts load", false, "Lang.zh.axaml could not be read");
            return false;
        }

        using var site = new PortalFakeSite();
        var today = DateTime.Today;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            var rt = CogniCustosRuntime.Create(Path.Combine(root, "portal"));
            var profile = Path.Combine(root, "portal-browser", WebView2PortalLogin.ProfileFolderName);
            var source = new RuntimeShellDataSource(rt, portalProfileDirectory: profile);
            var window = new FakeLoginWindow(site);
            source.PortalLoginWindow = window.RunAsync;
            IShellDataSource shell = source;

            // 1. the state follows the address; nothing is requested before an address is saved and signed in
            var fresh = shell.PortalStatus();
            var suggested = shell.PortalSeedUrl();
            var noSeedRead = shell.PortalReadAsync().GetAwaiter().GetResult();
            var noSeedSignIn = shell.PortalSignInAsync(CancellationToken.None).GetAwaiter().GetResult();
            var badAddress = shell.SetPortalSeedUrl("ftp://portal.example.com/my/");
            var plainHttp = shell.SetPortalSeedUrl("http://portal.example.com/my/");
            var saved = shell.SetPortalSeedUrl(site.Seed);
            var signedOut = shell.PortalStatus();
            var notSignedIn = shell.PortalReadAsync().GetAwaiter().GetResult();
            Check("status follows the address",
                fresh is { Available: true, SavedSeed: "", Login: PortalLoginState.SignedOut, HasBrowserData: false, LastReadAt: null, Busy: false }
                && suggested == fresh.SuggestedSeed && suggested.StartsWith("https://", StringComparison.Ordinal)
                && noSeedRead is { Problem: PortalProblem.NoSeed, Next: PortalNextStep.SaveSeed }
                && noSeedSignIn.Outcome == PortalSignInOutcome.NoSeed
                && badAddress == Localizer.Get("Portal.Error.BadAddress") && plainHttp == badAddress && saved is null
                && signedOut.SavedSeed == site.Seed && shell.PortalSeedUrl() == site.Seed && signedOut.Login == PortalLoginState.SignedOut
                && notSignedIn is { Problem: PortalProblem.NotSignedIn, Next: PortalNextStep.SignIn }
                && site.RequestCount == 0 && window.Opened.Count == 0,
                $"requests before sign-in {site.RequestCount}");

            // 2. sign-in: the window gets the interface texts, keeps its folder; the session, the allow-list and one record row follow
            var signIn = shell.PortalSignInAsync(CancellationToken.None).GetAwaiter().GetResult();
            var opened = window.Opened.LastOrDefault();
            var signedIn = shell.PortalStatus();
            Check("sign-in in the interface language",
                signIn is { Outcome: PortalSignInOutcome.SignedIn, At: not null }
                && opened is not null && opened.StartUrl == site.Seed
                && string.Equals(Path.GetFullPath(opened.ProfileDirectory), Path.GetFullPath(profile), StringComparison.OrdinalIgnoreCase)
                && opened.Texts == LangLoginTexts() && HasChinese(opened.Texts!.Title) && HasChinese(opened.Texts.Done)
                && signedIn is { Login: PortalLoginState.SignedIn, HasBrowserData: true, SignedInAt: not null }
                && shell.WebAllowedDomains().Contains("127.0.0.1")
                && shell.PortalAccessLog(10).Any(r => r is { Action: "sign-in", Result: "ok" }),
                $"window texts '{opened?.Texts?.Title}' / '{opened?.Texts?.Done}'");

            // 2b. the sign-in is kept between runs (TW ccb1e40): sealed on disk, and a new start with an empty
            // session uses it without opening the window and without a "sign-in" row
            var keptPath = PortalCookieStore.PathFor(rt.Root);
            var keptBytes = File.Exists(keptPath) ? File.ReadAllBytes(keptPath) : [];
            var keptText = System.Text.Encoding.UTF8.GetString(keptBytes);
            var windowsBefore = window.Opened.Count;
            var restartRt = CogniCustosRuntime.Create(Path.Combine(root, "portal"));
            IShellDataSource restarted = new RuntimeShellDataSource(restartRt, portalProfileDirectory: profile);
            var restartedStatus = restarted.PortalStatus();
            Check("sign-in kept between runs",
                keptBytes.Length > 0 && window.LastCookieValue is { Length: > 0 } cookieValue
                && !keptText.Contains(cookieValue, StringComparison.Ordinal)
                && !keptText.Contains(PortalFakeSite.SessionCookie, StringComparison.Ordinal)
                && restartedStatus is { Login: PortalLoginState.SignedIn, HasBrowserData: true }
                && window.Opened.Count == windowsBefore
                && restarted.PortalAccessLog(10).Count(r => r.Action == "sign-in") == 1,
                $"kept {keptBytes.Length} bytes, after a restart {restartedStatus.Login}");

            // 3. one read with progress: the portal's own site only, although another name for it is allowed and linked
            shell.AllowWebDomain("localhost");
            site.LinkOtherHost = true;
            var before = site.RequestCount;
            var pages = new Collect<PortalReadProgress>();
            var first = shell.PortalReadAsync(pages).GetAwaiter().GetResult();
            var asked = site.Requests.Skip(before).ToList();
            var afterRead = shell.PortalStatus();
            var reports = pages.Items;
            Check("read with progress",
                first is { Problem: PortalProblem.None, Next: PortalNextStep.None, NewDeadlines: 2, TimeChanged: 0, Files: 1, Gone: 0, PagesMissed: 0, EventsFound: 3, MaxPages: 96, PagesLeft: 0 }
                && first.ReadId.Length > 0 && first.PagesRead >= 5
                && reports.Count > first.PagesRead && reports[^1].PagesRead == first.PagesRead
                && reports.Zip(reports.Skip(1)).All(p => p.Second.PagesRead >= p.First.PagesRead)
                // first the most one read takes, then how many pages there are, to the last one (12-29)
                && reports.All(p => p.Known ? p.MaxPages >= p.PagesRead : p.MaxPages == 96) && !reports[0].Known && reports[^1].Known && reports[^1].MaxPages == first.PagesRead
                && afterRead.LastReadAt is not null && afterRead.LastReadPages == first.PagesRead
                && asked.Count > 0 && asked.All(r => r.Host.StartsWith("127.0.0.1:", StringComparison.Ordinal) && r.SignedIn),
                $"pages {first.PagesRead}, reports {string.Join(" ", reports.Select(r => $"{r.PagesRead}/{(r.Known ? "" : "up to ")}{r.MaxPages}"))}, requests {asked.Count}, cards {first.NewDeadlines}/{first.TimeChanged}/{first.Files}/{first.Gone}");

            // 4. the cards: facts on each row, the tag in the interface language, no internal words, one read together
            var rows = shell.PendingCard().Items;
            var portalRows = rows.Where(r => r.Portal is not null).ToList();
            var essay = portalRows.FirstOrDefault(r => r.Heading == "Essay 1");
            var lab = portalRows.FirstOrDefault(r => r.Heading == "Lab Report 3");
            var quiz = portalRows.FirstOrDefault(r => r.Heading == "Quiz 2");
            var planner = portalRows.FirstOrDefault(r => r.Portal!.Kind == PortalCardKind.File);
            var ids = new Regex(@"#\d|p\d{13}-[0-9a-f]{4}");
            // one card per thing; a deadline card carries two rows now (its calendar entry and its task, TW 886f9fc)
            Check("cards draw from the read's facts",
                // one row per card now (portal.add), Lab Report 3 not offered: it is submitted (design 03, FL-3)
                portalRows.Select(r => r.Ref).Distinct().Count() == 3 && lab is null
                && essay?.Portal is { Kind: PortalCardKind.NewDeadline, Course: PortalFakeSite.CourseCode, Activity: "assignment", DueTime: "23:59", Submission: PortalSubmission.NotSubmitted, CanConfirm: true, ReadAt: not null }
                && essay.Portal.Due == today.AddDays(4) && essay.Portal.ReadId == first.ReadId
                && quiz?.Portal is { Activity: "test", DueTime: null, Submission: PortalSubmission.Unknown }
                && planner?.Portal is { Course: PortalFakeSite.CourseCode, CanConfirm: true } && planner.Heading == "Course Planner"
                && portalRows.All(r => r.Tag == Localizer.Get("Portal.Tag") && string.IsNullOrEmpty(r.EventTime) && r.When.Length == 0
                                       && r.SourceFile is null && r.Ref is { Length: > 0 })
                && portalRows.All(r => !r.Title.Contains("未知变更类型", StringComparison.Ordinal) && !r.Title.Contains("Unknown change type", StringComparison.Ordinal)
                                       && !ids.IsMatch(r.Title) && !ids.IsMatch(r.Heading ?? string.Empty))
                && Together(rows, first.ReadId) && shell.PendingDraftOf(essay) is null,
                $"rows {portalRows.Count}: {string.Join(" | ", portalRows.Select(r => r.Portal!.Kind + " " + r.Heading))}");

            // 5. the record: one row per request, never page text or the session cookie
            var record = shell.PortalAccessLog(200);
            // reads refused before any request (design 39, Z1) are rows too, with no path; they are not requests
            var refusedRows = record.Where(r => r.Action == "read" && r.Result.StartsWith("refused-", StringComparison.Ordinal)).ToList();
            var readRows = record.Where(r => r.Action == "read").Except(refusedRows).ToList();
            bool Clean(PortalAccessRow r) => new[] { r.Action, r.Host, r.Path, r.FileName ?? string.Empty, r.Result }
                .All(t => !t.Contains(PortalFakeSite.PageMarker, StringComparison.Ordinal)
                          && !t.Contains(PortalFakeSite.SessionCookie, StringComparison.Ordinal)
                          && (window.LastCookieValue is null || !t.Contains(window.LastCookieValue, StringComparison.Ordinal)));
            Check("record has every request and no page content",
                readRows.Count == asked.Count && readRows.All(r => r is { Host: "127.0.0.1", Result: "ok" })
                && readRows.Any(r => r.Path == "/course/view.php?id=…") && readRows.Any(r => r.Path == "/calendar/view.php?view=month")
                && record.All(Clean) && refusedRows.All(r => r.Path.Length == 0),
                $"rows {record.Count}, read rows {readRows.Count}, refused {refusedRows.Count}");

            // 6. confirming a deadline writes the task through the gate
            var confirmed = essay is null ? "no card" : shell.IncomingConfirmed(essay);
            var task = rt.Tasks.ListAsync().GetAwaiter().GetResult().FirstOrDefault(t => t.Title == PortalFakeSite.CourseCode + " · Essay 1");
            // the deadline keeps the portal's time (TM-1)
            Check("confirm a deadline", confirmed is null && task?.Due == today.AddDays(4).ToString("yyyy-MM-dd", inv) + " 23:59", confirmed ?? "");

            // 7. 下载并收录 through the bridge: off this thread, in stages, into the knowledge base, card approved
            var stages = new Collect<PortalDownloadProgress>();
            var download = planner is null
                ? new PortalDownloadResult(false, null, 0, PortalProblem.Failed)
                : shell.PortalDownloadAsync(planner, stages).GetAwaiter().GetResult();
            var steps = stages.Items.Select(s => s.Stage).Distinct().ToList();
            // the course folder is "code name" since 12-06 (real portal check)
            var plannerFile = Path.Combine(rt.Portal.FolderFor(PortalFakeSite.CourseCode), "course-planner.txt");
            Check("download and add",
                download is { Ok: true, Problem: PortalProblem.None, Pages: >= 1 } && download.Name is { } name
                && name.Contains("Course Planner", StringComparison.Ordinal) && !name.EndsWith(" File", StringComparison.Ordinal)
                && rt.Knowledge.Documents().Count(d => d.Name.Contains("Course Planner", StringComparison.Ordinal)) == 1
                && File.Exists(plannerFile) && rt.Gate.Get(planner!.Ref!)?.Status == ProposalStatus.Approved
                && steps.SequenceEqual([PortalDownloadStage.Downloading, PortalDownloadStage.Reading, PortalDownloadStage.Adding])
                && shell.PortalAccessLog(50).Any(r => r is { Action: "download", Result: "ok", FileName.Length: > 0 }),
                $"{download.Name}, {download.Problem}, stages {string.Join(">", steps)}");

            // 8. the portal moves Essay 1 and drops Lab Report 3: a time-changed card and a gone card, each read together
            site.EssayMoved = true;
            site.LabDropped = true;
            var second = shell.PortalReadAsync().GetAwaiter().GetResult();
            rows = shell.PendingCard().Items;
            var moved = rows.FirstOrDefault(r => r.Portal?.Kind == PortalCardKind.TimeChanged);
            var gone = rows.FirstOrDefault(r => r.Portal?.Kind == PortalCardKind.Gone);
            Check("second read stages the change and the gone card",
                // Lab Report 3 was never added (submitted): its going away is no card (GN-4)
                second is { Problem: PortalProblem.None, NewDeadlines: 0, TimeChanged: 1, Files: 0, Gone: 0, AlreadyPending: 1 }
                && moved?.Portal is { Title: "Essay 1", CanConfirm: true } && moved.Portal.Due == today.AddDays(6) && moved.Portal.OldDue == today.AddDays(4)
                && gone is null
                // every waiting card was read again this time, so they all sit under this read
                && Together(rows, second.ReadId),
                $"cards {second.NewDeadlines}/{second.TimeChanged}/{second.Files}/{second.Gone}, waiting {second.AlreadyPending}; " +
                string.Join(" | ", rows.Where(r => r.Portal is not null && r.Heading is not null).Select(r => $"{r.Portal!.Kind} {r.Heading} read {r.Portal.ReadId}")));

            // 8b. a deadline with no clock time (Quiz 2, still waiting): every row is a sentence, not a parse error,
            // and confirming adds one task and one all-day calendar entry
            List<CardItem> quizRows = quiz is null ? [] : rows.Where(r => r.Ref == quiz.Ref).ToList();
            var quizDay = today.AddDays(10).ToString("yyyy-MM-dd", inv);
            var tasksBefore = rt.Tasks.ListAsync().GetAwaiter().GetResult().Count;
            var blocksBefore = rt.Schedule.ListDayAsync(quizDay).GetAwaiter().GetResult().Count;
            var quizConfirmed = quiz is null ? "no card" : shell.IncomingConfirmed(quiz);
            var tasksAfter = rt.Tasks.ListAsync().GetAwaiter().GetResult().Count;
            var quizBlocks = rt.Schedule.ListDayAsync(quizDay).GetAwaiter().GetResult();
            Check("a deadline without a clock time",
                quizRows.Count == 1
                && quizRows.All(r => !r.Title.Contains("读不懂", StringComparison.Ordinal) && !r.Title.Contains("Cannot read", StringComparison.Ordinal)
                                     && !r.Title.Contains("为空", StringComparison.Ordinal))
                && quizRows.Any(r => r.Title.Contains("全天", StringComparison.Ordinal)) && quizRows[0].Portal is { CanConfirm: true }
                && quizConfirmed is null && tasksAfter == tasksBefore + 1 && quizBlocks.Count == blocksBefore + 1
                && quizBlocks.Any(x => x.Start.Length == 0 && x.End.Length == 0 && x.Title.Contains("Quiz 2", StringComparison.Ordinal)),
                $"rows: {string.Join(" / ", quizRows.Select(r => r.Title))}; confirm {quizConfirmed ?? "ok"}; tasks {tasksBefore}->{tasksAfter}; " +
                $"entries {blocksBefore}->{quizBlocks.Count}");

            // 9. one read at a time: a second one meanwhile is told so, and the card says busy
            site.CourseDelay = TimeSpan.FromMilliseconds(1500);
            var running = shell.PortalReadAsync();
            SpinWait.SpinUntil(() => rt.Portal.IsBusy, TimeSpan.FromSeconds(3));
            var busyStatus = shell.PortalStatus();
            var meanwhile = shell.PortalReadAsync().GetAwaiter().GetResult();
            var third = running.GetAwaiter().GetResult();
            site.CourseDelay = TimeSpan.Zero;
            Check("one read at a time",
                busyStatus.Busy && meanwhile is { Problem: PortalProblem.Busy, Next: PortalNextStep.None }
                && third is { Problem: PortalProblem.None, Cards: 0 },
                $"third read cards {third.Cards}, waiting {third.AlreadyPending}");

            // 9b. design 48, 4-8: a read the student asks for in the chat (the assistant's portal.read) is the same read,
            // and its rows say 「对话」 in the record (R1, R2); nothing of what the student said is kept. The whole way: the
            // student's sentence, a scripted model that calls the tool once, the read, the record
            const string said = "帮我重新读一下学校门户，看看有没有新的截止日期";
            var calls = 0;
            rt.AddModel(new ScriptModel((system, user) => system.Contains("请求分类器") ? "chat"
                : system.Contains("意图表") ? CogniCustos.Testing.CalendarCases.FrameJson("chat")
                : system.Contains(PortalTools.ReadName) && calls++ == 0 ? """{"action":"tool","tool":"portal.read","args":{}}"""
                : """{"action":"answer","text":"读完了。"}"""));
            var chatRead = rt.ChatReplyAsync(said).GetAwaiter().GetResult();
            var chatLog = shell.PortalAccessLog(50);
            var chatRows = chatLog.TakeWhile(r => r.Chat).ToList();
            Check("a read asked for in the chat is marked so in the record",
                calls > 0 && !chatLog.Any(r => (r.Path + r.FileName).Contains("截止日期")) && chatRows.Count > 0 && chatRows.All(r => !r.Auto) && chatRows.Any(r => r.Action == "read")
                && chatLog.Count(r => r.Chat) == chatRows.Count && chatLog.Skip(chatRows.Count).Any(r => r.Action == "read"),
                $"{chatRows.Count} chat rows of {chatLog.Count}, the model asked {calls} time(s): {chatRead.Answer.Split('\n')[0]}");

            // 10. a card that cannot be confirmed any more (its task is gone) says so, and confirming it changes nothing
            if (task is not null) rt.Tasks.DeleteAsync(task.Id).GetAwaiter().GetResult();
            var blocked = shell.PendingCard().Items.FirstOrDefault(r => r.Portal?.Kind == PortalCardKind.TimeChanged);
            var refused = blocked is null ? null : shell.IncomingConfirmed(blocked);
            Check("blocked card",
                blocked?.Portal is { CanConfirm: false } && blocked.SourceFile is null && !ids.IsMatch(blocked.Title)
                && refused == Localizer.Get("Portal.Confirm.Failed") && rt.Gate.Get(blocked.Ref!)?.Status == ProposalStatus.Pending,
                refused ?? "no refusal");

            // 11. a cancelled read sends nothing more and stages nothing
            var pendingBefore = rt.Gate.Pending().Count;
            var lastBefore = shell.PortalStatus().LastReadAt;
            var requestsBefore = site.RequestCount;
            using (var cts = new CancellationTokenSource())
            {
                site.CourseDelay = TimeSpan.FromSeconds(2);
                var cancelPages = new Collect<PortalReadProgress>(p =>
                {
                    if (p.PagesRead >= 1) cts.Cancel();
                });
                var cancelled = shell.PortalReadAsync(cancelPages, cts.Token).GetAwaiter().GetResult();
                var atEnd = site.RequestCount;
                Thread.Sleep(1200);   // a request still on its way would arrive meanwhile
                var later = site.RequestCount;
                site.CourseDelay = TimeSpan.Zero;
                Check("cancel",
                    cancelled is { Problem: PortalProblem.Cancelled, Next: PortalNextStep.None, Cards: 0 }
                    && later == atEnd && atEnd - requestsBefore == 1
                    && rt.Gate.Pending().Count == pendingBefore && shell.PortalStatus().LastReadAt == lastBefore,
                    $"requests during the read {atEnd - requestsBefore}, after it {later - atEnd}");
            }

            // 12. the portal ends the session: the read says so, the card says expired; signing in again clears it
            site.ExpireSessions();
            var expired = shell.PortalReadAsync().GetAwaiter().GetResult();
            var expiredStatus = shell.PortalStatus();
            var keptAfterExpiry = File.Exists(keptPath);
            var again = shell.PortalSignInAsync(CancellationToken.None).GetAwaiter().GetResult();
            Check("expired sign-in",
                expired is { Problem: PortalProblem.Expired, Next: PortalNextStep.SignIn }
                && expiredStatus.Login == PortalLoginState.Expired
                && again.Outcome == PortalSignInOutcome.SignedIn && shell.PortalStatus().Login == PortalLoginState.SignedIn
                && shell.PortalAccessLog(50).Any(r => r.Result == "needs-login")
                && !keptAfterExpiry && File.Exists(keptPath),
                $"kept file after the expired read {keptAfterExpiry}, after signing in again {File.Exists(keptPath)}");

            // 13. a window that ends any other way changes nothing; a cookie for another site is no sign-in
            var ends = new List<(PortalLoginEnd End, PortalSignInOutcome Expected)>
            {
                (PortalLoginEnd.Closed, PortalSignInOutcome.Closed), (PortalLoginEnd.Cancelled, PortalSignInOutcome.Cancelled),
                (PortalLoginEnd.NoCookies, PortalSignInOutcome.NoCookies), (PortalLoginEnd.CookieReadFailed, PortalSignInOutcome.NoCookies),
                (PortalLoginEnd.WindowFailed, PortalSignInOutcome.WindowFailed), (PortalLoginEnd.Unsupported, PortalSignInOutcome.Unsupported),
            };
            var endsOk = true;
            foreach (var (end, expected) in ends)
            {
                window.EndWith = end;
                endsOk &= shell.PortalSignInAsync(CancellationToken.None).GetAwaiter().GetResult().Outcome == expected;
            }

            window.EndWith = null;
            window.ForeignCookie = true;
            var foreign = shell.PortalSignInAsync(CancellationToken.None).GetAwaiter().GetResult();
            window.ForeignCookie = false;
            Check("window endings",
                endsOk && foreign.Outcome == PortalSignInOutcome.NoCookies && shell.PortalStatus().Login == PortalLoginState.SignedIn
                && rt.Portal.Session.Covers("127.0.0.1"));

            // 14. sign-out: refused while the window is open (the app's cancel closes it), then the session and the folder go
            window.Hold = new TaskCompletionSource();
            PortalSignOutResult whileOpen;
            PortalSignInResult closedByApp;
            bool busyWhileOpen;
            using (var windowCts = new CancellationTokenSource())
            {
                var waiting = shell.PortalSignInAsync(windowCts.Token);
                whileOpen = shell.PortalSignOutAsync().GetAwaiter().GetResult();
                busyWhileOpen = shell.PortalStatus().Busy;
                windowCts.Cancel();
                closedByApp = waiting.GetAwaiter().GetResult();
            }

            window.Hold = null;
            var beforeOut = shell.PortalStatus();
            var signOut = shell.PortalSignOutAsync().GetAwaiter().GetResult();
            var outStatus = shell.PortalStatus();
            var readAfterOut = shell.PortalReadAsync().GetAwaiter().GetResult();
            Check("sign-out clears the session and the browser folder",
                whileOpen.Outcome == PortalSignOutOutcome.WindowOpen && busyWhileOpen && closedByApp.Outcome == PortalSignInOutcome.Cancelled
                && beforeOut is { Login: PortalLoginState.SignedIn, HasBrowserData: true }
                && signOut.Outcome == PortalSignOutOutcome.Cleared && !Directory.Exists(profile) && !File.Exists(keptPath)
                && outStatus is { Login: PortalLoginState.SignedOut, HasBrowserData: false, SignedInAt: null }
                && readAfterOut.Problem == PortalProblem.NotSignedIn && rt.Portal.Session.IsEmpty
                && shell.PortalAccessLog(50).Any(r => r.Action == "sign-out")
                && shell.WebAllowedDomains().Contains("127.0.0.1"));

            // 15. a folder the browser still holds: signed out now, the folder goes at the next start
            var relogin = shell.PortalSignInAsync(CancellationToken.None).GetAwaiter().GetResult();
            PortalSignOutResult heldOut;
            bool flagged, keptWhileHeld;
            using (new FileStream(Path.Combine(profile, "Local State"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                heldOut = shell.PortalSignOutAsync().GetAwaiter().GetResult();
                flagged = SettingsStore.Load(rt.SettingsPath).PortalProfilePendingDelete;
                keptWhileHeld = Directory.Exists(profile);
            }

            var heldStatus = shell.PortalStatus();
            _ = new RuntimeShellDataSource(rt, portalProfileDirectory: profile);
            Check("a folder in use goes at the next start",
                relogin.Outcome == PortalSignInOutcome.SignedIn && heldOut.Outcome == PortalSignOutOutcome.ClearedAfterRestart
                && flagged && keptWhileHeld && heldStatus.Login == PortalLoginState.SignedOut
                && !Directory.Exists(profile) && !SettingsStore.Load(rt.SettingsPath).PortalProfilePendingDelete);

            // 16. only a folder named portal-profile is ever deleted; 完成登录 only on the portal's own site, past its sign-in page
            var other = Path.Combine(root, "portal-browser", "not-the-profile");
            Directory.CreateDirectory(other);
            var refusedClear = WebView2PortalLogin.ClearProfileAsync(other).GetAwaiter().GetResult();
            var wrongName = false;
            try
            {
                _ = new RuntimeShellDataSource(rt, portalProfileDirectory: other);
            }
            catch (ArgumentException)
            {
                wrongName = true;
            }

            const string host = "elearning.example.edu";
            Check("only portal-profile is deleted; the done button's site rule",
                refusedClear == PortalProfileClear.Refused && Directory.Exists(other) && wrongName
                && WebView2PortalLogin.CanFinishAt(new Uri("https://elearning.example.edu/sidang/my/"), host)
                && WebView2PortalLogin.CanFinishAt(new Uri("https://m.elearning.example.edu/my/"), host)
                && !WebView2PortalLogin.CanFinishAt(new Uri("https://xelearning.example.edu/my/"), host)
                && !WebView2PortalLogin.CanFinishAt(new Uri("https://elearning.example.edu.other.example/my/"), host)
                && !WebView2PortalLogin.CanFinishAt(new Uri("https://elearning.example.edu/sidang/login/index.php"), host));

            // 16b. moving the data folder (TW 15fc2e5) copies the data, never the sign-in window's folder
            var moveFrom = Path.Combine(root, "move-from");
            var moveTo = Path.Combine(root, "move-to");
            Directory.CreateDirectory(Path.Combine(moveFrom, "state"));
            Directory.CreateDirectory(Path.Combine(moveFrom, WebView2PortalLogin.ProfileFolderName, "Default"));
            File.WriteAllText(Path.Combine(moveFrom, "state", "settings.json"), "{}");
            File.WriteAllText(Path.Combine(moveFrom, WebView2PortalLogin.ProfileFolderName, "Default", "Cookies"), "made up");
            var dataMove = DataHome.MoveData(moveFrom, moveTo);
            Check("a data move leaves the sign-in window's folder behind",
                dataMove.Migrated && File.Exists(Path.Combine(moveTo, "state", "settings.json"))
                && !Directory.Exists(Path.Combine(moveTo, WebView2PortalLogin.ProfileFolderName))
                && DataHome.NotDataFolders.Contains(WebView2PortalLogin.ProfileFolderName, StringComparer.OrdinalIgnoreCase),
                dataMove.Warning ?? string.Empty);

            // 17. an English data folder: every portal text the bridge produces is English
            Localizer.SetLanguage(Localizer.English);
            PromptCatalog.ConfigureLanguage("en-US");
            site.EssayMoved = false;
            site.LabDropped = false;
            site.LinkOtherHost = false;
            var enRt = CogniCustosRuntime.Create(Path.Combine(root, "portal-english"));
            var enSource = new RuntimeShellDataSource(enRt,
                portalProfileDirectory: Path.Combine(root, "portal-english-browser", WebView2PortalLogin.ProfileFolderName));
            var enWindow = new FakeLoginWindow(site);
            enSource.PortalLoginWindow = enWindow.RunAsync;
            IShellDataSource en = enSource;

            var texts = new List<string> { en.SetPortalSeedUrl("not an address") ?? string.Empty };
            en.SetPortalSeedUrl(site.Seed);
            var enSignIn = en.PortalSignInAsync(CancellationToken.None).GetAwaiter().GetResult();
            var enOpened = enWindow.Opened.LastOrDefault()?.Texts;
            if (enOpened is not null) texts.AddRange([enOpened.Title, enOpened.Hint, enOpened.Starting, enOpened.Done, enOpened.Cancel]);
            var enRead = en.PortalReadAsync().GetAwaiter().GetResult();
            var enRows = en.PendingCard().Items.Where(r => r.Portal is not null).ToList();
            texts.AddRange(enRows.SelectMany(r => new[]
                { r.Title, r.When, r.Tag ?? "", r.Source ?? "", r.SourceFile ?? "", r.Heading ?? "", r.EventTime ?? "" }));
            var enQuiz = enRows.FirstOrDefault(r => r.Heading == "Quiz 2");
            var enConfirm = enQuiz is null ? "no card" : en.IncomingConfirmed(enQuiz);
            var enRefused = enQuiz is null ? null : en.IncomingConfirmed(enQuiz);   // decided already: refused
            texts.Add(enRefused ?? string.Empty);
            texts.AddRange(en.PortalAccessLog(100).SelectMany(r => new[] { r.Action, r.Host, r.Path, r.FileName ?? "", r.Result }));
            var chinese = texts.Where(HasChinese).Distinct().ToList();
            Check("english folder has no Chinese portal text",
                enSignIn.Outcome == PortalSignInOutcome.SignedIn && enOpened == LangLoginTexts() && enOpened.Done == "Done signing in"
                && enRead.Problem == PortalProblem.None && enRows.Select(r => r.Ref).Distinct().Count() == 3 && enRows.All(r => r.Tag == "Portal")
                && enConfirm is null && enRefused == Localizer.Get("Portal.Confirm.Failed") && chinese.Count == 0,
                $"{texts.Count} texts, with Chinese {chinese.Count}{(chinese.Count == 0 ? "" : ": " + string.Join(" | ", chinese.Take(3)))}");
        }
        catch (Exception ex)
        {
            Check("ran to the end", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            PromptCatalog.ConfigureLanguage("zh-CN");
            Localizer.SetLanguage(language);
        }

        Console.WriteLine($"portal   : made-up site served {site.RequestCount} requests on 127.0.0.1, ok {all}");
        return all;
    }
}
