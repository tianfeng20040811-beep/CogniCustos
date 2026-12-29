using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Batch A5: design 26, meeting links (made-up course ABC123 and made-up addresses only).</summary>
internal static partial class Program
{
    private const string WebexLink = "https://abc-uni.webex.com/meet/xyz123";
    private const string ZoomLink = "https://abc-uni.zoom.us/j/98765432?pwd=AbCd1234";
    private const string FilesLink = "https://files.abc-uni.example/week12";

    private static async Task A5ChecksAsync()
    {
        await Check("links (26 R1, R1a, R2): what an address is, which hosts are meeting sites, Outlook's rewritten link unwrapped", () =>
        {
            var problems = new List<string>();
            foreach (var host in new[] { "abc-uni.webex.com", "zoom.us", "teams.microsoft.com", "meet.google.com", "teams.live.com", "ABC-UNI.Zoom.US" })
                if (!MeetingLinks.IsMeetingHost(host)) problems.Add("not known: " + host);
            foreach (var host in new[] { "webex.com.abc.example", "notwebex.com", "abc-uni.example", "xn--abc-uni.webex.com", "abc.xn--webex.com" })
                if (MeetingLinks.IsMeetingHost(host)) problems.Add("known: " + host);

            foreach (var bad in new[] { "ftp://abc-uni.webex.com/x", "javascript:alert(1)", "https://user@abc-uni.webex.com/", "https://", "https:///meet", "abc", "www.abc-uni.webex.com/meet/x" })
                if (MeetingLinks.Valid(bad) is not null) problems.Add("an address: " + bad);
            if (MeetingLinks.Valid(WebexLink)?.AbsoluteUri != WebexLink) problems.Add("the Webex link is not an address");
            if (MeetingLinks.Valid("https://abc-uni.webex.com/" + new string('a', 2000)) is not null) problems.Add("over 2000 characters is an address");

            var said = MeetingLinks.Find($"Join: {WebexLink}. Slides: ({FilesLink}), 资料：{FilesLink}?id=7。下一行\n第二行 {ZoomLink}");
            var got = string.Join(" | ", said.Select(f => $"{f.Uri.AbsoluteUri}@{f.Line}"));
            var want = $"{WebexLink}@0 | {FilesLink}@0 | {FilesLink}?id=7@0 | {ZoomLink}@1";
            if (got != want) problems.Add($"found {got}, want {want}");

            var safe = new Uri("https://apc01.safelinks.protection.outlook.com/?url=https%3A%2F%2Fabc-uni.webex.com%2Fmeet%2Fxyz123&data=05");
            if (MeetingLinks.Unwrap(safe).AbsoluteUri != WebexLink) problems.Add("safe link not unwrapped: " + MeetingLinks.Unwrap(safe));
            var ftp = new Uri("https://apc01.safelinks.protection.outlook.com/?url=ftp%3A%2F%2Fabc-uni.example%2Fx&data=05");
            if (MeetingLinks.Unwrap(ftp) != ftp) problems.Add("an ftp safe link was unwrapped");
            var other = new Uri("https://short.abc-uni.example/?url=https%3A%2F%2Fabc-uni.webex.com%2Fmeet%2Fxyz123");
            if (MeetingLinks.Unwrap(other) != other) problems.Add("another host's url= was unwrapped");
            var picked = MeetingLinks.Pick("Join: " + safe.OriginalString, null);
            if (picked.Link != WebexLink) problems.Add("the safe link in a notice gives " + (picked.Link ?? "nothing"));

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("links (26 R4, R5): one candidate is attached; of several the one by the date; else none and up to five to choose", () =>
        {
            var problems = new List<string>();
            void Want(string what, (string? Link, IReadOnlyList<string> Choices) got, string? link, int choices)
            {
                if (got.Link != link || got.Choices.Count != choices)
                    problems.Add($"{what}: link {got.Link ?? "none"}, {got.Choices.Count} choices (want {link ?? "none"}, {choices})");
            }

            const string second = "https://abc-uni.webex.com/meet/other456";
            Want("one", MeetingLinks.Pick($"ABC123 Week 12 on Thursday 5:30 PM\nJoin: {WebexLink}", 0), WebexLink, 0);
            Want("two, one under the date", MeetingLinks.Pick($"Tutorial: {second}\n\nABC123 Week 12 on Thursday 5:30 PM\nJoin: {WebexLink}", 2), WebexLink, 0);
            Want("two, one on the date's line", MeetingLinks.Pick($"Thursday 5:30 PM {WebexLink}\n\n\nBackup: {second}", 0), WebexLink, 0);
            Want("two, neither by the date", MeetingLinks.Pick($"Thursday 5:30 PM\n\n\nMain: {WebexLink}\nBackup: {second}", 0), null, 2);
            Want("two, no date line", MeetingLinks.Pick($"Main: {WebexLink}\nBackup: {second}", null), null, 2);
            Want("another host only", MeetingLinks.Pick($"Thursday 5:30 PM\nSlides: {FilesLink}", 0), null, 0);
            Want("another host and one meeting link", MeetingLinks.Pick($"Thursday 5:30 PM\nSlides: {FilesLink}\n\n\nJoin: {WebexLink}", 0), WebexLink, 0);
            Want("the same link twice", MeetingLinks.Pick($"Join: {WebexLink}\n\n\nor again {WebexLink}.", 0), WebexLink, 0);
            Want("http is not attached", MeetingLinks.Pick("Join: http://abc-uni.webex.com/meet/xyz123", 0), null, 0);
            var seven = string.Join("\n", Enumerable.Range(1, 7).Select(i => $"Room {i}: https://abc-uni.zoom.us/j/{i}000"));
            Want("seven far from the date", MeetingLinks.Pick("Thursday 5:30 PM\n\n\n" + seven, 0), null, MeetingLinks.MaxChoices);
            Want("a mail's href under the date", MeetingLinks.Pick("Thursday 5:30 PM\nWeek 12 Online Class Link", 0, [(WebexLink, 1), (second, 7)]), WebexLink, 0);
            Want("a mail's href above the date", MeetingLinks.Pick("Week 12 Online Class Link\nThursday 5:30 PM", 1, [(WebexLink, 0), (second, 7)]), null, 2);
            if (MeetingLinks.LineIndex("a\n  Thursday 5:30 PM  \nb", "Thursday 5:30 PM") != 1) problems.Add("LineIndex");

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("links (26 R11): the place for a class online, from the words (a lone Teams or Meet, project teams: not online)", () =>
        {
            var problems = new List<string>();
            var cases = new (string Text, string? Platform)[]
            {
                ("ABC123 class via Webex on Thursday", "Webex"), ("周四通过Webex上课", "Webex"), ("Lecture on ZOOM", "Zoom"),
                ("Join on Microsoft Teams", "Teams"), ("MS Teams at 3pm", "Teams"), ("via Teams", "Teams"), ("on Teams", "Teams"),
                ("Teams meeting at 3pm", "Teams"), ("the Teams link is below", "Teams"), ("Google Meet at 10:00", "Google Meet"),
                ("The class is online this week", ""), ("本周线上上课", ""), ("今天网课", ""),
                ("project teams of four", null), ("Teams", null), ("Meet me at DK A", null), ("notwebex", null),
                ($"Join: {WebexLink}", null), ("Venue: DK A", null),
            };
            foreach (var (text, want) in cases)
                if (MeetingLinks.Platform(text) != want) problems.Add($"'{text}': {MeetingLinks.Platform(text) ?? "null"} (want {want ?? "null"})");
            if (MeetingLinks.PlatformOfHost("abc-uni.webex.com") != "Webex" || MeetingLinks.PlatformOfHost("teams.live.com") != "Teams"
                || MeetingLinks.PlatformOfHost("abc-uni.example") is not null) problems.Add("PlatformOfHost");
            var platformOf = new (string Text, string? Link, string[] Choices, string? Want)[]
            {
                ("The class is online", WebexLink, [], "Webex"), ("ABC123 class", null, [WebexLink, "https://abc-uni.webex.com/meet/b"], "Webex"),
                ("ABC123 class", null, [WebexLink, ZoomLink], null), ("ABC123 online class", null, [WebexLink, ZoomLink], ""),
                ("ABC123 class via Zoom", WebexLink, [], "Zoom"), ("ABC123 class", null, [], null),
            };
            foreach (var (text, link, choices, want) in platformOf)
                if (MeetingLinks.PlatformOf(text, link, choices) is var got && got != want) problems.Add($"PlatformOf '{text}': {got ?? "null"} (want {want ?? "null"})");
            if (new InfoKeywords().FindPlace("Main room: https://abc-uni.webex.com/meet/main13\nVenue: DK A") != "DK A"
                || new InfoKeywords().FindPlace("Meeting room: " + WebexLink) is not null) problems.Add("FindPlace takes a web address");
            if (MeetingLinks.OnlinePlace("Webex", "zh") != "线上（Webex）" || MeetingLinks.OnlinePlace("Webex", "en") != "Online (Webex)"
                || MeetingLinks.OnlinePlace("", "zh") != "线上" || MeetingLinks.OnlinePlace("", "en") != "Online") problems.Add("OnlinePlace");
            if (PlannerTools.SplitPlace("ABC123 Week 12（地点：线上（Webex））") != ("ABC123 Week 12", "线上（Webex）")) problems.Add("SplitPlace zh");
            if (PlannerTools.SplitPlace("ABC123 Week 12 (place: Online (Webex))") != ("ABC123 Week 12", "Online (Webex)")) problems.Add("SplitPlace en");

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("links (26 R16, R18, R20, R22, R23): button text, when to ask, masked for the cloud and in summaries", () =>
        {
            var problems = new List<string>();
            if (MeetingLinks.Short(ZoomLink) != "abc-uni.zoom.us/j/98765432") problems.Add("Short: " + MeetingLinks.Short(ZoomLink));
            if (MeetingLinks.Short("https://abc-uni.webex.com/" + new string('x', 80)).Length != MeetingLinks.ShortLength) problems.Add("Short is not cut");
            if (MeetingLinks.HostOf(WebexLink) != "abc-uni.webex.com" || MeetingLinks.HostOf("abc") != "") problems.Add("HostOf");
            var card = ChangeRenderer.Describe(new Change(PlannerTools.TargetScheduleAdd,
                $$"""{"date":"2026-12-17","start":"17:30","end":"19:00","title":"ABC123 Week 12","place":"线上（Webex）","link":"{{WebexLink}}","online":"Webex"}""")).Line;
            if (!(card.Contains("链接：abc-uni.webex.com", StringComparison.Ordinal) || card.Contains("link: abc-uni.webex.com", StringComparison.Ordinal))
                || card.Contains("xyz123", StringComparison.Ordinal)) problems.Add("card: " + card);
            var noLink = ChangeRenderer.Describe(new Change(PlannerTools.TargetScheduleAdd,
                """{"date":"2026-12-17","start":"17:30","end":"19:00","title":"ABC123 Week 12","place":null}""")).Line;
            if (noLink.Contains("链接", StringComparison.Ordinal) || noLink.Contains("link:", StringComparison.Ordinal)) problems.Add("card without a link: " + noLink);

            string Ask(string url, params string[] trusted) => MeetingLinks.Ask(MeetingLinks.Valid(url)!, trusted);
            if (Ask(WebexLink) != "no") problems.Add("a meeting host asks");
            if (Ask(FilesLink) != "first") problems.Add("another host does not ask");
            if (Ask(FilesLink, "files.abc-uni.example") != "no") problems.Add("a trusted host asks");
            if (Ask("http://files.abc-uni.example/week12", "files.abc-uni.example") != "always") problems.Add("http does not always ask");
            if (Ask("http://abc-uni.webex.com/meet/xyz123") != "always") problems.Add("http on a meeting host does not always ask");

            var (zoom, zoomHosts) = MeetingLinks.MaskForCloud($"Class link: {ZoomLink}.");
            if (zoom != "Class link: https://abc-uni.zoom.us/…." || zoomHosts.SingleOrDefault() != "abc-uni.zoom.us") problems.Add($"zoom masked: {zoom} [{string.Join(",", zoomHosts)}]");
            var (files, filesHosts) = MeetingLinks.MaskForCloud(FilesLink + "?id=7#top");
            if (files != FilesLink + "?…" || filesHosts.SingleOrDefault() != "files.abc-uni.example") problems.Add("files masked: " + files);
            var (plain, plainHosts) = MeetingLinks.MaskForCloud("See " + FilesLink + " and ABC123 notes");
            if (plain != "See " + FilesLink + " and ABC123 notes" || plainHosts.Count != 0) problems.Add("a path with no query was changed: " + plain);
            var (none, noneHosts) = MeetingLinks.MaskForCloud("没有网址的文字，pwd=1");
            if (none != "没有网址的文字，pwd=1" || noneHosts.Count != 0) problems.Add("text with no address was changed");
            var (user, _) = MeetingLinks.MaskForCloud("https://student:secret@abc-uni.example/x?y=1");
            if (user.Contains("secret", StringComparison.Ordinal) || user.Contains("y=1", StringComparison.Ordinal)) problems.Add("a user name stayed: " + user);
            var both = MeetingLinks.MaskForCloud($"{WebexLink}\n{ZoomLink}").Text;
            if (both.Contains("xyz123", StringComparison.Ordinal) || both.Contains("AbCd1234", StringComparison.Ordinal)) problems.Add("masked text keeps a path: " + both);

            if (MeetingLinks.MaskForDisplay($"原文：周四上课 {WebexLink}。", "zh") != "原文：周四上课 [链接 abc-uni.webex.com]。") problems.Add("display zh");
            if (MeetingLinks.MaskForDisplay($"Join ({ZoomLink}).", "en") != "Join ([link abc-uni.zoom.us]).") problems.Add("display en: " + MeetingLinks.MaskForDisplay($"Join ({ZoomLink}).", "en"));

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("links (26, 5, R14): a v19 file gets the link column, old rows none, twice is fine; UpdateAsync keeps a link, SetLinkAsync clears it", async () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "a5-store-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            var db = Path.Combine(dir, "old.db");
            var problems = new List<string>();
            try
            {
                var store = new SqliteScheduleStore(db);
                var old = await store.AddAsync("2026-12-17", "17:30", "19:00", "ABC123 before the link column", null);
                ExecSql(db, "ALTER TABLE schedule_blocks DROP COLUMN link; PRAGMA user_version = 19;");
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                if (UserVersion(db) != 19) problems.Add("not back to v19");
                store = new SqliteScheduleStore(db);
                store = new SqliteScheduleStore(db);
                if (UserVersion(db) != SqliteSchema.Version) problems.Add($"version {UserVersion(db)}, schema {SqliteSchema.Version}");   // 52 §4: no fixed number, later steps add versions

                var withLink = await store.AddAsync("2026-12-17", "17:30", "19:00", "ABC123 Week 12", null, link: WebexLink);
                var bad = await store.AddAsync("2026-12-18", "09:00", "10:00", "ABC123 file link", null, link: "file:///C:/notes/week12.html");
                var rows = (await store.ListRangeAsync("2026-12-17", "2026-12-18")).ToDictionary(b => b.Id);
                if (rows[old].Link is not null) problems.Add("the old row has a link: " + rows[old].Link);
                if (rows[withLink].Link != WebexLink) problems.Add("stored link: " + rows[withLink].Link);
                if (rows[bad].Link is not null) problems.Add("a file:/// link was stored");

                await store.UpdateAsync(withLink, "2026-12-17", "18:00", "19:30", "ABC123 Week 12 (moved)");
                if ((await store.ListDayAsync("2026-12-17")).Single(b => b.Id == withLink).Link != WebexLink) problems.Add("UpdateAsync lost the link");
                if (await store.SetLinkAsync(withLink, "abc")) problems.Add("SetLinkAsync took abc");
                if (!await store.SetLinkAsync(old, "  " + ZoomLink + " ")) problems.Add("SetLinkAsync did not set");
                if (!await store.SetLinkAsync(withLink, null)) problems.Add("SetLinkAsync did not clear");
                rows = (await store.ListRangeAsync("2026-12-17", "2026-12-18")).ToDictionary(b => b.Id);
                if (rows[withLink].Link is not null || rows[old].Link != ZoomLink) problems.Add($"after SetLinkAsync: {rows[withLink].Link}, {rows[old].Link}");
                if (await store.SetLinkAsync(999, WebexLink)) problems.Add("SetLinkAsync on no row");

                var items = CalendarItems.Build([], await store.ListRangeAsync("2026-12-17", "2026-12-17"), new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 17));
                if (items.SingleOrDefault(i => i.Id == old)?.Link != ZoomLink) problems.Add("CalendarItem has no link");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(dir, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("links (26 R13): a confirmed card stores its link (a file:/// one as none, the block still written); a portal update keeps it, in the archived copy too", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "a5-apply-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var good = new Change(PlannerTools.TargetScheduleAdd, $$"""{"date":"2026-12-17","start":"17:30","end":"19:00","title":"ABC123 Week 12","place":"线上（Webex）","link":"{{WebexLink}}","online":"Webex"}""");
                var file = new Change(PlannerTools.TargetScheduleAdd, """{"date":"2026-12-18","start":"09:00","end":"10:00","title":"ABC123 notes","link":"file:///C:/notes/week12.html"}""");
                var set = rt.Gate.ProposeSet("ABC123", "made up", new[] { good, file });
                if (!rt.Gate.Approve(set.Id).Ok) problems.Add("not approved");
                var rows = await rt.Schedule.ListRangeAsync("2026-12-17", "2026-12-18");
                var week12 = rows.SingleOrDefault(b => b.Date == "2026-12-17");
                if (week12?.Link != WebexLink) problems.Add("the Week 12 block: " + (week12?.Link ?? "no link"));
                if (rows.SingleOrDefault(b => b.Date == "2026-12-18") is not { Link: null }) problems.Add("the file:/// block is missing or has a link");

                var update = new Change(PlannerTools.TargetScheduleUpdate, $$"""{"id":{{week12!.Id}},"date":"2026-12-17","start":"18:00","end":"19:30","title":"ABC123 Week 12"}""");
                if (!rt.Gate.Approve(rt.Gate.ProposeSet("ABC123", "made up", new[] { update }).Id).Ok) problems.Add("update not approved");
                var after = (await rt.Schedule.ListDayAsync("2026-12-17")).SingleOrDefault();
                if (after is not { Start: "18:00", Link: WebexLink }) problems.Add($"after the update: {after}");
                var db = ((SqliteTaskStore)rt.Tasks).DbPath;
                if (Scalar(db, $"SELECT COUNT(*) FROM schedule_blocks WHERE archived_at IS NOT NULL AND link = '{WebexLink}';") != 1) problems.Add("the archived copy has no link");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("links (26 R9): an HTML mail keeps its href addresses with the line of their words; the body is as before; a plain part wins with none", () =>
        {
            var problems = new List<string>();
            const string head = "From: ABC123 Tutor <tutor@cs.abc-uni.example>\nSubject: ABC123 Week 12 online class\nDate: Wed, 09 Dec 2026 10:00:00 +0800\n";
            const string html = "<html><head><style>p{}</style></head><body><p>ABC123 Week 12 class</p>\n<p>Thursday, 17 December 2026, 5:30 PM</p>"
                                + "<p><a href=\"https://abc-uni.webex.com/meet/xyz123\">Week 12 Online Class Link</a></p>"
                                + "<p>Notes: <a href='mailto:tutor@cs.abc-uni.example'>mail me</a> &amp; <a href=https://files.abc-uni.example/week12>slides</a></p>"
                                + "<!-- <a href=\"https://abc-uni.zoom.us/j/1\">old</a> --></body></html>";
            var mail = MailMessageParser.Parse(head + "Content-Type: text/html; charset=utf-8\n\n" + html);
            const string body = "ABC123 Week 12 class\nThursday, 17 December 2026, 5:30 PM\nWeek 12 Online Class Link\nNotes: mail me & slides";
            if (mail.Body != body) problems.Add("body: " + mail.Body.Replace("\n", " | "));
            var links = string.Join(" ", mail.Links.Select(l => $"{l.Url}@{l.Line}"));
            if (links != $"{WebexLink}@2 {FilesLink}@3") problems.Add("links: " + links);

            const string alternative = "Content-Type: multipart/alternative; boundary=\"b1\"\n\n--b1\nContent-Type: text/plain; charset=utf-8\n\n"
                                       + "ABC123 Week 12 class\nThursday, 17 December 2026, 5:30 PM\n--b1\nContent-Type: text/html; charset=utf-8\n\n" + html + "\n--b1--\n";
            var plain = MailMessageParser.Parse(head + alternative);
            if (plain.BodyWasHtml || plain.Links.Count != 0) problems.Add($"plain part: html {plain.BodyWasHtml}, {plain.Links.Count} links");
            if (MailMessageParser.AnchorsOf("<p>x</p>").Count != 0 || MailMessageParser.AnchorsOf("<a href=\"x>y\">z</a>").Count != 0) problems.Add("AnchorsOf found something");

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("links (26 R9, R11, R12, R22): a mail's card gets the link by the date, the online place, the keys only with a value; the body shows [链接 host]", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "a5-mail-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                string Eml(string subject, string type, string text) =>
                    $"From: ABC123 Tutor <tutor@cs.abc-uni.example>\nSubject: {subject}\nDate: Wed, 09 Dec 2026 10:00:00 +0800\nContent-Type: {type}; charset=utf-8\n\n{text}";
                File.WriteAllText(Path.Combine(inbox, "1-html.eml"), Eml("ABC123 Week 12 class rescheduled", "text/html",
                    "<p>ABC123 Week 12 class is rescheduled and will be held online via Webex.</p><p>Thursday, 17 December 2026, 5:30 PM</p><p><a href=\"" + WebexLink + "\">Week 12 Online Class Link</a></p>"));
                File.WriteAllText(Path.Combine(inbox, "2-two.eml"), Eml("ABC123 Week 13 quiz", "text/plain",
                    "ABC123 Week 13 quiz, Friday 18 December 2026, 9:00 AM.\n\n\nMain room: https://abc-uni.webex.com/meet/main13\nBackup: https://abc-uni.webex.com/meet/backup13\n"));
                File.WriteAllText(Path.Combine(inbox, "3-venue.eml"), Eml("ABC123 Week 14 class postponed", "text/plain",
                    "ABC123 Week 14 class is postponed to Monday 21 December 2026, 2:00 PM.\nVenue: DK A\nSlides: " + FilesLink + "\n"));
                var poller = new InfoPoller(rt.Raw, rt.Gate, new IInfoSource[] { new InboxInfoSource(inbox) }, Path.Combine(own, "state", "settings.json"));
                await poller.RunAsync(new DateTime(2026, 12, 10));

                System.Text.Json.JsonElement? Block(string date)
                {
                    foreach (var p in rt.Gate.Pending())
                        foreach (var c in p.Changes.Where(c => c.Target == PlannerTools.TargetScheduleAdd))
                        {
                            var e = System.Text.Json.JsonDocument.Parse(c.Payload).RootElement;
                            if (e.GetProperty("date").GetString() == date) return e;
                        }
                    return null;
                }

                string? S(System.Text.Json.JsonElement? e, string key) =>
                    e is { } x && x.TryGetProperty(key, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
                bool Has(System.Text.Json.JsonElement? e, string key) => e is { } x && x.TryGetProperty(key, out _);

                var w12 = Block("2026-12-17");
                if (w12 is null) problems.Add("no card for the HTML mail; pending: " + string.Join(" / ", rt.Gate.Pending().Select(p => p.Title)));
                else if (S(w12, "link") != WebexLink || S(w12, "online") != "Webex" || S(w12, "place") is not ("线上（Webex）" or "Online (Webex)") || Has(w12, "linkChoices"))
                    problems.Add("HTML mail: " + w12);
                var w13 = Block("2026-12-18");
                if (w13 is null) problems.Add("no card for the two-link mail");
                else if (Has(w13, "link") || w13.Value.TryGetProperty("linkChoices", out var ch) is false || ch.GetArrayLength() != 2 || S(w13, "online") != "Webex" || S(w13, "place") is not ("线上（Webex）" or "Online (Webex)"))
                    problems.Add("two links: " + w13);
                var w14 = Block("2026-12-21");
                if (w14 is null) problems.Add("no card for the venue mail");
                else if (S(w14, "place") != "DK A" || Has(w14, "link") || Has(w14, "linkChoices") || Has(w14, "online")) problems.Add("venue mail: " + w14);

                var two = rt.Gate.Pending().FirstOrDefault(p => p.Changes.Any(c => c.Payload.Contains("2026-12-18", StringComparison.Ordinal)));
                if (two is not null && (!two.Summary.Contains("[链接 abc-uni.webex.com]", StringComparison.Ordinal) && !two.Summary.Contains("[link abc-uni.webex.com]", StringComparison.Ordinal)
                                        || two.Summary.Contains("main13", StringComparison.Ordinal))) problems.Add("summary: " + two.Summary.Replace("\n", " | "));

                // R12: no link and no online word, the payload is the string it was before
                var old = System.Text.Json.JsonSerializer.Serialize(new { date = "2026-12-21", start = "14:00", end = "15:00", title = "ABC123", place = (string?)null });
                var now = System.Text.Json.JsonSerializer.Serialize(MeetingLinks.WithLinkKeys(new Dictionary<string, object?>
                    { ["date"] = "2026-12-21", ["start"] = "14:00", ["end"] = "15:00", ["title"] = "ABC123", ["place"] = null }, null, [], null));
                if (old != now) problems.Add($"payload changed: {old} → {now}");
                var zh = System.Text.Json.JsonSerializer.Serialize(new { date = "2026-12-21", start = "14:00", end = "15:00", title = "小组会", place = "地点 A" });
                var zhNow = System.Text.Json.JsonSerializer.Serialize(MeetingLinks.WithLinkKeys(new Dictionary<string, object?>
                    { ["date"] = "2026-12-21", ["start"] = "14:00", ["end"] = "15:00", ["title"] = "小组会", ["place"] = "地点 A" }, null, null, null));
                if (zh != zhNow) problems.Add($"payload changed: {zh} → {zhNow}");
                if (InfoPoller.BodyLine("Subject", "a\nb 17 Dec", 12) != 1 || InfoPoller.BodyLine("Subject 17 Dec", "a", 9) is not null) problems.Add("BodyLine");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("links (26 R21, R23, R24, R25): the calendar tools say (has link) only; the cloud gets masked addresses, the record the host; Passcode is a password", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "a5-privacy-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                // R21: the tools' text says an entry has a link; the address never appears
                var rt = CogniCustosRuntime.Create(own);
                await rt.Schedule.AddAsync("2026-12-17", "17:30", "19:00", "ABC123 Week 12", null, link: ZoomLink);
                await rt.Schedule.AddAsync("2026-12-17", "20:00", "21:00", "ABC123 notes", null);
                foreach (var tool in new[] { "schedule.day", "schedule.week" })
                {
                    var said = (await rt.CallToolAsync(tool, new Dictionary<string, string> { ["date"] = "2026-12-17" })).Content;
                    if (said.Contains("http", StringComparison.OrdinalIgnoreCase) || said.Contains("zoom", StringComparison.OrdinalIgnoreCase)
                        || !(said.Contains("ABC123 Week 12（有链接）", StringComparison.Ordinal) || said.Contains("ABC123 Week 12 (has link)", StringComparison.Ordinal))
                        || said.Contains("ABC123 notes（有链接）", StringComparison.Ordinal) || said.Contains("ABC123 notes (has link)", StringComparison.Ordinal))
                        problems.Add($"{tool}: {said.Replace("\n", " | ")}");
                }

                // R23, R24: what a made-up cloud endpoint receives, and what the record says
                var audit = new MemoryAudit();
                var guard = new OutboundGuard(audit);
                string? sentSystem = null, sentUser = null;
                await guard.SendAsync("stub://cloud", $"Class link: {ZoomLink}", $"Join {WebexLink} and read {FilesLink}?id=7#top please",
                    (s, u, _) => { (sentSystem, sentUser) = (s, u); return Task.FromResult("ok"); });
                var sent = sentSystem + "\n" + sentUser;
                if (sent.Contains("xyz123", StringComparison.Ordinal) || sent.Contains("AbCd1234", StringComparison.Ordinal) || sent.Contains("98765432", StringComparison.Ordinal)
                    || sent.Contains("id=7", StringComparison.Ordinal) || !sent.Contains("https://abc-uni.zoom.us/…", StringComparison.Ordinal)
                    || !sent.Contains("https://files.abc-uni.example/week12?…", StringComparison.Ordinal)) problems.Add("sent: " + sent);
                var record = audit.Records.Single();
                if (record.Decision != "sent" || !record.Reasons.Contains("link: abc-uni.zoom.us") || !record.Reasons.Contains("link: abc-uni.webex.com")
                    || !record.Reasons.Contains("link: files.abc-uni.example") || record.Reasons.Any(r => r.Contains("/j/", StringComparison.Ordinal) || r.Contains("pwd", StringComparison.Ordinal)))
                    problems.Add($"record: {record.Decision} {string.Join(", ", record.Reasons)}");
                await guard.SendAsync("stub://cloud", "s", "no address here", (_, _, _) => Task.FromResult("ok"));
                if (audit.Records[^1].Reasons.Count != 0) problems.Add("a send without an address has reasons: " + string.Join(", ", audit.Records[^1].Reasons));

                // R23: an embedding is masked before the check, so a meeting link's pwd= does not stop it
                var inner = new EmbedRecorder();
                await new GuardedModelProvider(inner, guard).EmbedAsync($"Week 12 class {ZoomLink}");
                if (inner.Last is not "Week 12 class https://abc-uni.zoom.us/…") problems.Add("embedded: " + inner.Last);

                // R25: a meeting passcode outside an address is a password; "passcode policy" is not
                if (!SensitiveContentChecker.Find("Passcode: 482913").Any(f => f.Kind == "password")) problems.Add("Passcode: 482913 not found");
                if (!SensitiveContentChecker.Find("Meeting password: Qx81Lm").Any(f => f.Kind == "password")) problems.Add("Meeting password not found");
                if (SensitiveContentChecker.Find("The passcode policy changed.").Count != 0) problems.Add("passcode policy was a finding");
            }
            catch (Exception ex)
            {
                problems.Add(ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
        await Check("check before a send, the rules: a phone number, a card, an identity number, a key and a student number are found and masked, in Chinese and in English; dates, hours, rooms and course codes are not", async () =>
        {
            await Task.CompletedTask;
            var problems = new List<string>();
            // made-up numbers; the card is a payment provider's published test number, and the keys are put together here
            const string Card = "4111 1111 1111 1111";
            foreach (var (text, kind, secret) in new[]
            {
                ("我的电话是 13900000000，晚上打给我", "phone_cn", "13900000000"), ("call me on 012-345 6789", "phone", "012-345 6789"), ("我的号码+60123456789", "phone", "+60123456789"),
                ("银行卡号 " + Card + " 帮我记着", "card", Card), ("my card is 4111-1111-1111-1111, thanks", "card", "4111-1111-1111-1111"), ("卡号4111111111111111", "card", "4111111111111111"),
                ("我的身份证是 000101-07-0000", "ic_number", "000101-07-0000"), ("IC no 000101070000", "ic_number", "000101070000"),
                ("the key is sk-" + new string('a', 20), "api_key", "sk-" + new string('a', 20)), ("密钥 ghp_" + new string('b', 24) + " 别外传", "api_key", "ghp_" + new string('b', 24)), ("AKIA" + new string('Q', 16), "api_key", "AKIA" + new string('Q', 16)),
                ("我的学号是 123456", "student_id", "123456"), ("matric number: 1234567", "student_id", "1234567"), ("my matric number is 123456", "student_id", "123456"), ("my student number is 123456, Year 3", "student_id", "123456"), ("Student ID no. 1234567", "student_id", "1234567"),
                ("nombor matrik saya ialah 123456", "student_id", "123456"), ("No. Matrik: 123456", "student_id", "123456"), ("matric no 123456 please", "student_id", "123456"), ("学号是：123456", "student_id", "123456"),
                ("+60 12-345 6789 is my number", "phone", "+60 12-345 6789"), ("+60-12-3456789", "phone", "+60-12-3456789"), ("我的手机 139 0000 0000", "phone_cn", "139 0000 0000"), ("+86 139-0000-0000", "phone_cn", "+86 139-0000-0000"), ("write to aina@example.com", "email", "aina@example.com"),
                ("验证码是 482913", "otp", "482913"), ("我的密码是 abcd1234", "password", "abcd1234"),
            })
            {
                if (SensitiveContentChecker.Find(text) is not [{ } one] || one.Kind != kind || one.Value.Trim(' ', '-') != secret) problems.Add($"{text}: {string.Join(", ", SensitiveContentChecker.Find(text).Select(f => f.Kind + "=" + f.Value))}");
                if (!SensitiveContentChecker.CheckRules(text).Flagged) problems.Add("not stopped: " + text);
                if (SensitiveContentChecker.Redact(text) is var masked && (masked.Contains(secret, StringComparison.Ordinal) || SensitiveContentChecker.RedactForSending(text) is var sent && (sent.Contains(secret, StringComparison.Ordinal) || !sent.Contains(SensitiveContentChecker.Placeholder(kind), StringComparison.Ordinal)))) problems.Add($"still there: {masked} | {SensitiveContentChecker.RedactForSending(text)}");
            }

            foreach (var text in new[]
            {
                "小组会 2026-12-28 14:00-16:00 在 DK A", "ABC123 final exam 8/1/2027 9:00 am, room 301", "第 12 周到第 15 周，占 20%，满分 100", "The quiz is on 6 January 2027 from 09:00 to 10:30.", "密码学是一门学科", "the password policy changed", "our student id cards", "电话会议改到三点", "Chapter 13 has 45 pages and 1200 words", "matrices of 1200000 numbers", "student numbers rose to 120000 last year", "the matric card office is in block B2", "2026 1228 小组会", "Weeks 13 to 14, 2026/2027"
            })
                if (SensitiveContentChecker.CheckRules(text).Flagged) problems.Add($"nothing personal: {text}: {string.Join(", ", SensitiveContentChecker.Find(text).Select(f => f.Kind + "=" + f.Value))}");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("links (26 R7, R8, R11, R12, R22): pasted and picture text: the link by the date, the online place, the keys after place, the program's sentence, the 原文 line masked", async () =>
        {
            var problems = new List<string>();
            var today = new DateTime(2026, 12, 10);
            // R7: pasted text with one meeting link on the next line
            var paste = "ABC123 Week 12 class: Thursday, 17 December 2026, 5:30 PM - 7:00 PM\nJoin: " + WebexLink + "\nPlease be on time.";
            var p = ImageEvents.Find(paste, today, "text").First;
            if (p is null || p.Link != WebexLink || p.Place is not ("线上（Webex）" or "Online (Webex)")) problems.Add($"paste: {p?.Link} {p?.Place}");
            else
            {
                var json = ImageEvents.Payload(p, "text");
                var (place, link, task) = (json.IndexOf("\"place\"", StringComparison.Ordinal), json.IndexOf("\"link\"", StringComparison.Ordinal), json.IndexOf("\"taskId\"", StringComparison.Ordinal));
                if (!(place >= 0 && place < link && link < task)) problems.Add("keys not after place: " + json);
                var said = CogniCustosRuntime.LinkSentence(p, "text");
                if (!(said.Contains("已带上链接（abc-uni.webex.com）", StringComparison.Ordinal) || said.Contains("The link (abc-uni.webex.com) is attached", StringComparison.Ordinal))
                    || said.Contains("核对", StringComparison.Ordinal) || said.Contains("Check it", StringComparison.Ordinal)) problems.Add("sentence: " + said);
                var fromPicture = CogniCustosRuntime.LinkSentence(p, "image");
                if (!fromPicture.Contains("核对", StringComparison.Ordinal) && !fromPicture.Contains("Check it", StringComparison.Ordinal)) problems.Add("picture note: " + fromPicture);
            }

            // R11: a place written stays; "via Zoom" with no link: the online place and the platform, no link
            var venue = ImageEvents.Find("ABC123 Lab 3: Friday, 18 December 2026, 10:00 AM - 11:00 AM at DK2, slides via Zoom", today, "text").First;
            if (venue is null || venue.Place != "DK2") problems.Add("venue: " + venue?.Place);
            var zoom = ImageEvents.Find("ABC123 tutorial on Friday, 18 December 2026, 2:00 PM - 3:00 PM via Zoom", today, "text").First;
            if (zoom is null || zoom.Link is not null || zoom.Online != "Zoom" || zoom.Place is not ("线上（Zoom）" or "Online (Zoom)")
                || !(CogniCustosRuntime.LinkSentence(zoom, "text") is var inNotice && (inNotice.Contains("链接在原通知里", StringComparison.Ordinal) || inNotice.Contains("The link is in the original notice", StringComparison.Ordinal))))
                problems.Add($"zoom: {zoom?.Online} {zoom?.Place}");

            // R12: no link and no online word: the payload has none of the three keys
            var plain = ImageEvents.Find("ABC123 Lab on Friday, 18 December 2026, 10:00 AM - 11:00 AM", today, "text").First;
            if (plain is null || ImageEvents.Payload(plain).Contains("\"link", StringComparison.Ordinal) || ImageEvents.Payload(plain).Contains("\"online\"", StringComparison.Ordinal))
                problems.Add("plain: " + (plain is null ? "not found" : ImageEvents.Payload(plain)));

            // R8, R22 end to end: a picture with a link; pressed, the card carries the link and its summary shows [链接 host]
            var folder = Path.Combine(AppContext.BaseDirectory, "a5-picture-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var day = DateTime.Today.AddDays(7);
                rt.Vision = new FakeVision($"ABC123 Week 12 class {day.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)}, 5:30 PM - 7:00 PM, join at {WebexLink}");
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"这是一条上课通知。"}"""));
                var reply = await rt.ChatReplyWithImageAsync("", await rt.ReadImageAsync(TinyPng));
                var button = reply.Actions?.FirstOrDefault(a => a.Label.Contains("ABC123", StringComparison.Ordinal));
                var pressed = button is null ? null : await rt.ChatChoiceAsync(button.Id, button.Label);
                var card = rt.Gate.Pending().FirstOrDefault(c => c.Target == PlannerTools.TargetScheduleAdd);
                if (card is null) problems.Add("no card from the picture: " + reply.Answer);
                else
                {
                    var payload = card.Changes[0].Payload;
                    if (!payload.Contains(WebexLink, StringComparison.Ordinal)) problems.Add("picture payload: " + payload);
                    if (card.Summary.Contains("xyz123", StringComparison.Ordinal) || !(card.Summary.Contains("[链接 abc-uni.webex.com]", StringComparison.Ordinal) || card.Summary.Contains("[link abc-uni.webex.com]", StringComparison.Ordinal)))
                        problems.Add("summary: " + card.Summary.Replace("\n", " | "));
                    if (pressed is null || !(pressed.Answer.Contains("核对", StringComparison.Ordinal) || pressed.Answer.Contains("Check it", StringComparison.Ordinal)))
                        problems.Add("pressed: " + pressed?.Answer);
                }
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
            }

            foreach (var problem in problems) Console.WriteLine("      " + problem);
            return problems.Count == 0;
        });
        await Check("links (26 section 7, line F 12-10 17:20, 2): an online class mail with a date gets a card with its link; 课件已上传 none; a class already in the calendar none", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "a5-class-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox-class");
                Directory.CreateDirectory(inbox);
                string Eml(string subject, string text) =>
                    $"From: ABC123 Tutor <tutor@cs.abc-uni.example>\nSubject: {subject}\nDate: Wed, 09 Dec 2026 10:00:00 +0800\nContent-Type: text/plain; charset=utf-8\n\n{text}";
                File.WriteAllText(Path.Combine(inbox, "1-online.eml"), Eml("ABC123 Week 12 class",
                    "ABC123 Week 12 class will be conducted online via Webex on Thursday, 17 December 2026, 5:30 PM - 7:00 PM.\nJoin: " + WebexLink + "\n"));
                File.WriteAllText(Path.Combine(inbox, "2-slides.eml"), Eml("ABC123 课件已上传", "本周课件已上传到课程页面，请查看。\n"));
                File.WriteAllText(Path.Combine(inbox, "3-known.eml"), Eml("ABC123 Week 13 class",
                    "ABC123 Week 13 class will be online via Zoom on Friday, 18 December 2026, 5:30 PM - 7:00 PM.\nJoin: " + ZoomLink + "\n"));
                File.WriteAllText(Path.Combine(inbox, "4-usual.eml"), Eml("ABC123 class as usual", "ABC123 class is as usual on Monday, 21 December 2026, 9:00 AM at DK A.\n"));
                await rt.Schedule.AddAsync("2026-12-18", "17:30", "19:00", "ABC123 Week 13", null);
                await rt.Poller.RunSourcesAsync(new IInfoSource[] { new InboxInfoSource(inbox) }, new DateTime(2026, 12, 10));

                var blocks = rt.Gate.Pending().SelectMany(p => p.Changes).Where(c => c.Target == PlannerTools.TargetScheduleAdd).Select(c => c.Payload).ToList();
                var week12 = blocks.Where(b => b.Contains("2026-12-17", StringComparison.Ordinal)).ToList();
                if (week12.Count != 1 || !week12[0].Contains(WebexLink, StringComparison.Ordinal)) problems.Add("online class: " + string.Join(" || ", week12));
                if (blocks.Any(b => b.Contains("2026-12-18", StringComparison.Ordinal))) problems.Add("a class already in the calendar got a card");
                if (blocks.Any(b => b.Contains("2026-12-21", StringComparison.Ordinal))) problems.Add("a class as usual got a card");
                if (rt.Gate.Pending().Any(p => p.Title.Contains("课件", StringComparison.Ordinal) || p.Summary.Contains("课件已上传", StringComparison.Ordinal)))
                    problems.Add("课件已上传 got a card");
                if (!InfoKeywords.OnlineClass("ABC123 Week 12 class", "Webex link: " + WebexLink) || InfoKeywords.OnlineClass("ABC123 课件", "本周课件已上传到线上课程页面")
                    || InfoKeywords.OnlineClass("Project teams", "Join the Teams channel")) problems.Add("OnlineClass words");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
        await Check("calendar C1, S6-2 (line F 12-10 18:20, 18:40): the thing a change names; the model's 'changed / cancelled' is found, the school's is not", () =>
        {
            var things = new[] { CogniCustosRuntime.ThingSaidForTests("把明天的讲座改到周五"), CogniCustosRuntime.ThingSaidForTests("move the lecture to Friday") };
            var claims = new[] { "已经改到周五了。", "已取消。", "I've moved it to Friday.", "The lecture has been rescheduled." }.Select(CogniCustosRuntime.ChangedClaimForTests).ToList();
            var school = new[] { "老师把考试改到 20 日了", "学校已经把期末考试改到下周", "考试安排在12月16日" }.Select(CogniCustosRuntime.ChangedClaimForTests).ToList();
            Console.WriteLine($"      things [{string.Join(" | ", things)}] claims [{string.Join(",", claims)}] school [{string.Join(",", school)}]");
            return Task.FromResult(things[0] == "讲座" && things[1] == "lecture" && claims.All(c => c) && school.All(c => !c));
        });
        await Check("calendar S6-4 (line F 12-10 19:10): nothing happened in the store: the model's 'changed / cancelled' goes and T43 says so; the teacher's change stays", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "s6-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.ClassifyByModel = false;   // a scripted model; the intent frame is not under test here
                rt.AddModel(new ScriptedChatProvider(
                    """{"action":"answer","text":"好的，已经改到周六了。"}""",
                    """{"action":"answer","text":"已取消。"}""",
                    """{"action":"answer","text":"老师把考试改到 20 日了。"}""",
                    """{"action":"answer","text":"二叉搜索树删除节点分三种情况。"}"""));
                var moved = await rt.ChatReplyAsync("把周五的复习改到周六");
                var cancelled = await rt.ChatReplyAsync("把周五的复习取消吧");
                var teacher = await rt.ChatReplyAsync("帮我把周三的复习挪到周四");
                var tutoring = await rt.ChatReplyAsync("二叉搜索树怎么删除节点？");
                string All(ChatReply r) => r.Answer + " | " + string.Join(" | ", r.Notes);
                Console.WriteLine($"      moved '{All(moved)}'; cancelled '{All(cancelled)}'; teacher '{All(teacher)}'; tutoring '{All(tutoring)}'");
                return !moved.Answer.Contains("已经改到") && moved.Answer.Contains("这一轮没有改动日历和待确认")
                       && !cancelled.Answer.Contains("已取消") && cancelled.Answer.Contains("这一轮没有改动日历和待确认")
                       && teacher.Answer.Contains("老师把考试改到 20 日了") && teacher.Answer.Contains("这一轮没有改动日历和待确认")
                       && !All(tutoring).Contains("这一轮没有改动") && rt.Gate.Pending().Count == 0
                       && CogniCustosRuntime.AsksCalendarForTests("把明天的讲座改到周五") && !CogniCustosRuntime.AsksCalendarForTests("二叉搜索树怎么删除节点？");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
        await Check("calendar S6-2 on a turn that staged a card (coordinator 12-17 08:55): the model's 'changed / cancelled' goes there too, in Chinese and English, in the chat and after a picture; the program's sentence stays, and so do a quoted line and the teacher's change", async () =>
        {
            var problems = new List<string>();
            var was = PromptLanguage.Code;
            const string notice = "ABC123 Lab\nThursday, 17 December 2026, 2:00pm-4:00pm\nLab 3";

            async Task Turn(string name, string language, string? picture, string ask, string answer, string[] gone, string[] kept)
            {
                PromptLanguage.Set(language);
                var own = Path.Combine(AppContext.BaseDirectory, "s62-" + Guid.NewGuid().ToString("N")[..6]);
                try
                {
                    var rt = CogniCustosRuntime.Create(own);
                    rt.ClassifyByModel = false;   // a scripted model; the intent frame is not under test here
                    rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                    var said = System.Text.Json.JsonSerializer.Serialize(new { action = "answer", text = answer });
                    ChatReply reply;
                    if (picture is null)
                    {
                        rt.AddModel(new ScriptedChatProvider(
                            """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-02","start":"15:00","end":"16:00","title":"ABC123 Quiz"}}""", said));
                        reply = await rt.ChatReplyAsync(ask);
                    }
                    else
                    {
                        // the picture alone first (it stages nothing), then words about it that ask to add it and ask something else
                        rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"ABC123 Lab"}""", said));
                        rt.Vision = new FakeVision(picture);
                        await rt.ChatReplyWithImageAsync("", await rt.ReadImageAsync(TinyPng));
                        reply = await rt.ChatReplyAsync(ask);
                    }

                    var waiting = rt.Gate.Pending().Count;
                    Console.WriteLine($"      {name}: waiting {waiting} | '{reply.Answer.Replace("\n", " / ")}'");
                    if (waiting != 1) problems.Add($"{name}: {waiting} waiting, not 1");
                    problems.AddRange(gone.Where(g => reply.Answer.Contains(g, StringComparison.Ordinal)).Select(g => $"{name}: still says '{g}'"));
                    problems.AddRange(kept.Where(k => !reply.Answer.Contains(k, StringComparison.Ordinal)).Select(k => $"{name}: lost '{k}'"));
                }
                finally
                {
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(own, true); } catch { }
                }
            }

            try
            {
                const string zh = "帮我安排 3 月 2 日下午三点的测验", en = "Add a quiz on 2 March at 3 pm";
                await Turn("zh, changed", "zh", null, zh, "测验放进待确认了。另外已经把周五的复习改到周六了。", ["改到周六"], ["已放进待确认"]);
                await Turn("zh, cancelled", "zh", null, zh, "测验放进待确认了。另外已经把周五的复习取消了。", ["复习取消了"], ["已放进待确认"]);
                await Turn("en, moved", "en", null, en, "The quiz is waiting under To confirm. I've also moved Friday's revision to Saturday.",
                    ["moved Friday's revision"], ["Put under To confirm"]);
                await Turn("en, cancelled", "en", null, en, "The quiz is waiting under To confirm. I've already cancelled Friday's revision.",
                    ["cancelled Friday's revision"], ["Put under To confirm"]);
                await Turn("zh, the teacher's change and a quoted line", "zh", null, zh, "测验放进待确认了。老师把考试改到 20 日了。通知原文写着「讲座已改到周五」。",
                    [], ["老师把考试改到 20 日了", "「讲座已改到周五」", "已放进待确认"]);
                await Turn("zh, picture", "zh", notice, "把图里的实验加进日历，实验前要准备什么？", "实验前把讲义看一遍。另外已经把周五的复习改到周六了。",
                    ["改到周六"], ["实验前把讲义看一遍", "已放进待确认"]);
                await Turn("en, picture", "en", notice, "Add the lab in the picture to my calendar. What should I bring?",
                    "I've also moved Friday's revision to Saturday. Bring your lab sheet.", ["moved Friday's revision"], ["Bring your lab sheet", "Put under To confirm"]);
            }
            finally
            {
                PromptLanguage.Set(was);
            }

            var words = new[] { "I've also moved it to Friday.", "It has already been cancelled.", "The school has also moved the exam." }
                .Select(CogniCustosRuntime.ChangedClaimForTests).ToList();
            if (words is not [true, true, false]) problems.Add("the change words: " + string.Join(",", words));
            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
        await Check("answer language (coordinator 12-17 08:55, line C's report): the program's sentence about what it put under To confirm is in the answer's language, the item's line too; the card keeps the interface language", async () =>
        {
            var problems = new List<string>();
            var was = PromptLanguage.Code;

            async Task Turn(string name, string screen, string ask, string tool, string[] said, string[] notSaid, string card)
            {
                PromptLanguage.Set(screen);
                var own = Path.Combine(AppContext.BaseDirectory, "lang-" + Guid.NewGuid().ToString("N")[..6]);
                try
                {
                    var rt = CogniCustosRuntime.Create(own);
                    rt.ClassifyByModel = false;   // a scripted model; the intent frame is not under test here
                    rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                    await rt.Tasks.AddAsync("Read chapter 3", null);
                    rt.AddModel(new ScriptedChatProvider(tool, """{"action":"answer","text":"OK."}"""));
                    var reply = await rt.ChatReplyAsync(ask);
                    var waiting = rt.Gate.Pending();
                    var cardLine = waiting is [{ Changes: [{ } change, ..] }] ? ChangeRenderer.Describe(change).Line : "(no card)";
                    Console.WriteLine($"      {name}: '{reply.Answer.Replace("\n", " / ")}' | card '{cardLine}'");
                    problems.AddRange(said.Where(s => !reply.Answer.Contains(s, StringComparison.Ordinal)).Select(s => $"{name}: does not say '{s}'"));
                    problems.AddRange(notSaid.Where(s => reply.Answer.Contains(s, StringComparison.Ordinal)).Select(s => $"{name}: says '{s}'"));
                    if (!cardLine.StartsWith(card, StringComparison.Ordinal)) problems.Add($"{name}: the card reads '{cardLine}'");
                }
                finally
                {
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(own, true); } catch { }
                }
            }

            try
            {
                const string quiz = """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-02","start":"15:00","end":"16:00","title":"ABC123 Quiz"}}""";
                await Turn("Chinese screen, English question, calendar", "zh", "Add a quiz on 2 March at 3 pm", quiz,
                    ["Put under To confirm: Calendar entry Tue 2 Mar 15:00–16:00 \"ABC123 Quiz\". It goes into the calendar"], ["日程", "周二", "「"], "日程 3月2日 周二");
                await Turn("English screen, Chinese question, calendar", "en", "帮我安排 3 月 2 日下午三点的测验", quiz,
                    ["已放进待确认：日程 3月2日 周二 15:00–16:00「ABC123 Quiz」。确认后才会写进日历。"], ["Calendar entry", "Tue"], "Calendar entry Tue 2 Mar");
                await Turn("Chinese screen, English question, task", "zh", "Add a task: review lecture 5", """{"action":"tool","tool":"task.add","args":{"title":"Review lecture 5"}}""",
                    ["Put under To confirm: New task \"Review lecture 5\" (short-term). It is added to your tasks"], ["新增任务", "短期", "「"], "新增任务「Review lecture 5」");
                await Turn("Chinese screen, English question, done", "zh", "Mark task 1 as done", """{"action":"tool","tool":"task.complete","args":{"id":"1"}}""",
                    ["Put under To confirm: Complete task #1: Read chapter 3. It is marked done only after you confirm it."], ["完成任务"], "完成任务 #1");
                await Turn("English screen, Chinese question, done", "en", "把任务 1 标成完成", """{"action":"tool","tool":"task.complete","args":{"id":"1"}}""",
                    ["已放进待确认：完成任务 #1：Read chapter 3。确认后才会标成完成。"], ["Complete task"], "Mark task #1 done");
            }
            finally
            {
                PromptLanguage.Set(was);
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
        await Check("calendar S6-3 (K1, 12-14): a how-to question that mentions reminders is answered from the guide with no T43; a calendar change still gets it", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "s6h-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.ClassifyByModel = false;   // rules route the questions; the model's answers are scripted
                // design 56, R9: both questions also ask for a yes or no, so the topic as written is the answer and no model is asked
                rt.AddModel(new ScriptedChatProvider(
                    """{"action":"answer","text":"好的，已经改到周六了。"}"""));
                var english = await rt.ChatReplyAsync("How do I set a reminder? Will it remind me on my phone?");
                var chinese = await rt.ChatReplyAsync("怎么设置提醒？提醒我的时间可以改吗？");
                var change = await rt.ChatReplyAsync("把周五的复习改到周六");
                string All(ChatReply r) => r.Answer + " | " + string.Join(" | ", r.Notes);
                bool Said(ChatReply r) => All(r).Contains("这一轮没有改动日历和待确认") || All(r).Contains("Nothing in your calendar or To confirm changed");
                Console.WriteLine($"      english [{english.Route?.Kind}] '{All(english)}'; chinese [{chinese.Route?.Kind}] '{All(chinese)}'; change '{All(change)}'");
                return english.Route?.Kind == "how-to" && chinese.Route?.Kind == "how-to"
                       && !Said(english) && !Said(chinese)
                       && english.Answer.Contains("with the app open") && chinese.Answer.Contains("程序开着的时候出现")
                       && Said(change) && !change.Answer.Contains("已经改到");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
        await Check("secrets Z2 (39, R1, R4, R5): sealed as dpapi1:, opened again; plain is plain; a damaged or unprotected value is null, never an exception", () =>
        {
            var was = SecretBox.Protector;
            try
            {
                SecretBox.Protector = new FlipProtector();
                var sealedKey = SecretBox.Seal("made-up-key-39");
                var back = SecretBox.Open(sealedKey);
                var plain = SecretBox.Open("made-up-key-39");
                var damaged = SecretBox.Open(SecretBox.Prefix + "not-base64!!");
                var wrong = SecretBox.Open(SecretBox.Prefix + Convert.ToBase64String(new byte[] { 1, 2, 3 }));
                SecretBox.Protector = null;
                var none = SecretBox.Seal("made-up-key-39");
                var noneOpen = SecretBox.Open(sealedKey);
                Console.WriteLine($"      sealed {sealedKey?[..10]}…; back {back}; damaged {damaged ?? "null"}; wrong {wrong ?? "null"}; no protector {none ?? "null"} / {noneOpen ?? "null"}");
                return Task.FromResult(sealedKey is { } s && s.StartsWith("dpapi1:") && !s.Contains("made-up-key-39") && back == "made-up-key-39"
                                       && plain == "made-up-key-39" && damaged is null && wrong is null && none is null && noneOpen is null);
            }
            finally { SecretBox.Protector = was; }
        });
        await Check("secrets Z2 (g) 39: settings.json and secrets.json hold no made-up key; plain old files are sealed on first read; a damaged key stays in the file, reads as empty and goes when the address changes; with no protector a new key is not written", async () =>
        {
            var was = SecretBox.Protector;
            var own = Path.Combine(AppContext.BaseDirectory, "z2-" + Guid.NewGuid().ToString("N")[..6]);
            var path = Path.Combine(own, "state", "settings.json");
            try
            {
                SecretBox.Protector = new FlipProtector();
                const string key = "made-up-key-39";
                SettingsStore.Save(path, new AppSettings { CloudModel = "m", CloudBaseUrl = "https://api.example.edu/v1", CloudApiKey = key });
                var text1 = File.ReadAllText(path);
                var back = SettingsStore.Load(path).CloudApiKey;
                var sealedText = SettingsStore.Load(path).CloudApiKeyStored ?? "";
                // an older file with the key in plain text: read once, then sealed, same value
                File.WriteAllText(path, text1.Replace(sealedText, key));
                var plainBack = SettingsStore.Load(path).CloudApiKey;
                var text2 = File.ReadAllText(path);
                // a damaged sealed value: empty, unreadable, kept through another save, gone after a new address
                File.WriteAllText(path, text2.Replace(SettingsStore.Load(path).CloudApiKeyStored!, "dpapi1:AAAA"));
                var damaged = SettingsStore.Load(path);
                SettingsStore.Save(path, damaged with { AiName = "Made-up helper" });
                var keptDamaged = File.ReadAllText(path).Contains("dpapi1:AAAA");
                var cloud = new CloudModelService(new ModelRouter(), path);
                var notRegistered = cloud.KeyUnreadable;
                var used = cloud.UseCloud("m", "https://other.example.edu/v1", "made-up-key-40");
                var text3 = File.ReadAllText(path);
                var after = SettingsStore.Load(path).CloudApiKey;
                // no protector: the new key is not written; the file keeps what it had
                var before = SettingsStore.Load(path).CloudApiKeyStored;
                SecretBox.Protector = null;
                SettingsStore.Save(path, SettingsStore.Load(path) with { CloudApiKey = "made-up-key-41" });
                var text4 = File.ReadAllText(path);
                SecretBox.Protector = new FlipProtector();
                // the app passwords the same way
                var mail = new EmailAccountsService(path);
                mail.SaveSecret("a@example.edu", "made-up-pass-39");
                var secretsText = File.ReadAllText(mail.SecretsPath);
                var pass = mail.SecretFor("a@example.edu");
                File.WriteAllText(mail.SecretsPath, "{ \"b@example.edu\": \"made-up-pass-40\" }");
                var oldPass = mail.SecretFor("b@example.edu");
                var secretsText2 = File.ReadAllText(mail.SecretsPath);
                mail.Remove("b@example.edu");
                var removed = mail.SecretFor("b@example.edu") is null && !File.ReadAllText(mail.SecretsPath).Contains("b@example.edu");
                Console.WriteLine($"      file1 plain {text1.Contains(key)}, back {back == key}; old plain read {plainBack == key}, sealed after {!text2.Contains(key) && text2.Contains("dpapi1:")}; damaged null {damaged.CloudApiKey is null}, unreadable {SettingsStore.KeyUnreadable(damaged)}/{notRegistered}, kept {keptDamaged}, after new address {used.Ok}/{!text3.Contains("dpapi1:AAAA")}/{after == "made-up-key-40"}; no protector {!text4.Contains("made-up-key-41")}/{text4.Contains(before ?? "?")}; mail {!secretsText.Contains("made-up-pass-39")}/{pass == "made-up-pass-39"}/{oldPass == "made-up-pass-40"}/{!secretsText2.Contains("made-up-pass-40")}/{removed}");
                return !text1.Contains(key) && back == key && plainBack == key && !text2.Contains(key) && text2.Contains("dpapi1:")
                       && damaged.CloudApiKey is null && SettingsStore.KeyUnreadable(damaged) && notRegistered && keptDamaged
                       && used.Ok && !text3.Contains("dpapi1:AAAA") && !text3.Contains("made-up-key-40") && after == "made-up-key-40"
                       && !text4.Contains("made-up-key-41") && before is not null && text4.Contains(before)
                       && !secretsText.Contains("made-up-pass-39") && pass == "made-up-pass-39" && oldPass == "made-up-pass-40"
                       && !secretsText2.Contains("made-up-pass-40") && removed;
            }
            finally
            {
                SecretBox.Protector = was;
                try { Directory.Delete(own, true); } catch { }
            }
        });
        await Check("secrets Z2 (R8) 39: a server that echoes the key in a 401 body never puts it into the error sentence", async () =>
        {
            const string key = "made-up-key-39-echo";
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            var serve = Task.Run(async () =>
            {
                for (var i = 0; i < 2; i++)
                {
                    using var client = await listener.AcceptTcpClientAsync();
                    var stream = client.GetStream();
                    var buffer = new byte[65536];
                    var got = new System.Text.StringBuilder();
                    while (!got.ToString().Contains("\r\n\r\n"))
                    {
                        var n = await stream.ReadAsync(buffer);
                        if (n == 0) break;
                        got.Append(System.Text.Encoding.UTF8.GetString(buffer, 0, n));
                    }

                    var body = "{\"error\":{\"message\":\"Incorrect API key provided: " + key + "\"}}";
                    var reply = "HTTP/1.1 401 Unauthorized\r\nContent-Type: application/json\r\nContent-Length: " + System.Text.Encoding.UTF8.GetByteCount(body) + "\r\nConnection: close\r\n\r\n" + body;
                    await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(reply));
                }
            });
            string message;
            try
            {
                var provider = new CogniCustos.Adapters.OpenAiCompatibleProvider($"http://127.0.0.1:{port}/v1", "m", key);
                await provider.CompleteAsync("s", "u");
                message = "(no error)";
            }
            catch (Exception ex)
            {
                message = ex.Message;
            }
            finally
            {
                listener.Stop();
            }

            Console.WriteLine($"      error: {message}");
            return !message.Contains(key) && message.Contains("***");
        });
        await Check("read text Z3 (39): 3 made-up mails and 1 web page read; after the clear the raw files and the body sentences are gone, cards end with the marker, tasks and calendar stay, no mail is new again, a portal card is untouched", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "z3-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(Path.Combine(own, "data"));
                var inbox = Path.Combine(own, "mail");
                Directory.CreateDirectory(inbox);
                static string Eml(string id, string subject, string body) =>
                    $"From: Course Office <office@example.edu>\r\nSubject: {subject}\r\nDate: {SentOn(-1, 9)}\r\nMessage-ID: <{id}@example.edu>\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n{body}\r\n";
                // 12-14 ruling: the read uses today's date, so the dates count from today
                File.WriteAllText(Path.Combine(inbox, "01-exam.eml"), Eml("z3a", "ABC101 final exam",
                    "The final exam is on " + AheadDay(6) + " from 09:00 - 11:00 at DK A. Purple lanterns hum quietly behind the hall."));
                File.WriteAllText(Path.Combine(inbox, "02-work.eml"), Eml("z3b", "Assignment 2",
                    "Assignment 2 is due on " + AheadDay(7) + " at 11:59 PM. Silver kettles wander east before noon."));
                File.WriteAllText(Path.Combine(inbox, "03-promo.eml"), Eml("z3c", "Newsletter",
                    "20% off this week. Orange umbrellas whisper in the rain. To unsubscribe, reply STOP."));
                SettingsStore.Save(rt.SettingsPath, SettingsStore.Load(rt.SettingsPath) with { InboxPath = inbox, LastFetchDate = "2000-01-01" });
                rt.SetMailFolder(inbox);
                var first = await rt.RunMailReadAsync();
                rt.WebSources.Add("https://test.example/notices");
                rt.WebSources.Allow("test.example");
                rt.WebFetcher = new StubPageFetcher("<html><title>Notices</title><body>期末考试安排：deadline " + AheadDay(14) + "，地点 A301。Copper owls sing softly at dusk.</body></html>");
                var web = await rt.RunWebFetchAsync();
                var portal = rt.Gate.Propose("Portal card", "Source: portal\n\nPortal body text stays here.", BuiltinTools.TargetTasksAdd,
                    System.Text.Json.JsonSerializer.Serialize(new { title = "Portal task", due = "2026-12-30", level = "mid" }));
                var facts = rt.Mail.OfRead(first.ReadId);
                var examCard = facts.Single(f => f.Subject == "ABC101 final exam").ProposalId!;
                var workCard = facts.Single(f => f.Subject == "Assignment 2").ProposalId!;
                rt.Gate.Approve(examCard);
                var db = Path.Combine(rt.Root, "state", "cognicustos.db");
                long Rows(string table)
                {
                    using var conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + db);
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = $"SELECT COUNT(*) FROM {table};";
                    return (long)cmd.ExecuteScalar()!;
                }

                var before = rt.ReadTextStored();
                var tasks = Rows("tasks");
                var blocks = Rows("schedule_blocks");
                var rawRoot = ((SqliteRawStore)rt.Raw).Root;
                var rawFiles = Directory.GetFiles(rawRoot, "*", SearchOption.AllDirectories).Length;
                static string Shared(string f)
                {
                    using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var ms = new MemoryStream();
                    fs.CopyTo(ms);
                    return System.Text.Encoding.UTF8.GetString(ms.ToArray());
                }

                var phrases = new[] { "Purple lanterns", "Silver kettles", "Orange umbrellas", "Copper owls" };
                var filesBefore = Directory.GetFiles(Path.Combine(rt.Root, "state"), "*", SearchOption.TopDirectoryOnly)
                    .Where(f => Path.GetFileName(f).StartsWith("cognicustos.db", StringComparison.Ordinal) || Path.GetFileName(f) == "proposals.json").ToList();
                var foundBefore = phrases.Count(ph => filesBefore.Any(f => Shared(f).Contains(ph, StringComparison.Ordinal)));
                var outcome = rt.ClearReadText("（原文已清除）");
                var after = rt.ReadTextStored();
                var rawLeft = Directory.GetFiles(rawRoot, "*", SearchOption.AllDirectories).Length;
                var again = await rt.RunMailReadAsync();
                var work = rt.Gate.Get(workCard)!;
                var exam = rt.Gate.Get(examCard)!;
                var portalAfter = rt.Gate.Get(portal.Id)!;
                var workFacts = rt.Mail.ByKey(facts.Single(f => f.Subject == "Assignment 2").Key)!;
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var stateFiles = Directory.GetFiles(Path.Combine(rt.Root, "state"), "*", SearchOption.TopDirectoryOnly)
                    .Where(f => Path.GetFileName(f).StartsWith("cognicustos.db", StringComparison.Ordinal) || Path.GetFileName(f) == "proposals.json").ToList();
                var found = phrases.Where(ph => stateFiles.Any(f => Shared(f).Contains(ph, StringComparison.Ordinal))).ToList();
                var tasksAfter = Rows("tasks");
                var blocksAfter = Rows("schedule_blocks");
                Console.WriteLine($"      read {first.NewMails}/{first.Cards} web {web?.ProposalIds.Count}; stored {before.Mails}/{before.Pages} files {rawFiles}; cleared {outcome.Ok}/{outcome.Cleared.Mails}/{outcome.Cleared.Pages} left {after.Total} files {rawLeft}; again new {again.NewMails}; tasks {tasks}->{tasksAfter} blocks {blocks}->{blocksAfter}; phrases before {foundBefore}, after [{string.Join(",", found)}] in {stateFiles.Count} files");
                Console.WriteLine($"      waiting card: {work.Summary.Replace("\n", " | ")}");
                return first is { NewMails: 3, Cards: 2 } && web is { ProposalIds.Count: 1 } && before == new ReadTextCounts(3, 1) && rawFiles >= 4
                       && outcome is { Ok: true, Busy: false } && outcome.Cleared == new ReadTextCounts(3, 1) && after.Total == 0 && rawLeft == 0
                       && again.NewMails == 0 && tasks == tasksAfter && blocks == blocksAfter
                       && work.Status == ProposalStatus.Pending && work.Summary.EndsWith("\n\n（原文已清除）", StringComparison.Ordinal) && work.Summary.Contains("office@example.edu")
                       && exam.Summary.EndsWith("（原文已清除）", StringComparison.Ordinal) && portalAfter.Summary == "Source: portal\n\nPortal body text stays here."
                       && workFacts is { Preview: "", Evidence: null, ArtifactId: null, DigestTries: 2 } && foundBefore >= 3 && found.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
        // real mail 12-11, ruling 5: made-up mboxes only
        static string MadeUpMail(int n, string subject, string text, int padBytes = 0, string? attachment = null)
        {
            var date = new DateTime(2026, 11, 1, 9, 0, 0).AddDays(n);
            var head = $"From - {date.ToString("ddd MMM dd HH:mm:ss yyyy", System.Globalization.CultureInfo.InvariantCulture)}\r\nFrom: Course Office <office{n}@example.edu>\r\nDate: {date.ToString("ddd, dd MMM yyyy HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)} +0800\r\n"
                       + $"Subject: {subject}\r\nMessage-ID: <made-up-{n}@example.edu>\r\n";
            var pad = padBytes > 0 ? "\r\n" + string.Join("\r\n", Enumerable.Repeat(new string('x', 76), padBytes / 78)) : "";
            if (attachment is null) return head + "Content-Type: text/plain; charset=utf-8\r\n\r\n" + text + pad + "\r\n";
            return head + "Content-Type: multipart/mixed; boundary=\"b1\"\r\n\r\n--b1\r\nContent-Type: text/plain; charset=utf-8\r\n\r\n" + text + "\r\n"
                   + "--b1\r\nContent-Type: application/pdf; name=\"slides.pdf\"\r\nContent-Disposition: attachment; filename=\"slides.pdf\"\r\nContent-Transfer-Encoding: base64\r\n\r\n"
                   + attachment + "\r\n--b1--\r\n";
        }

        static string MboxFile(string name, string content)
        {
            var path = Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6] + ".mbox");
            File.WriteAllText(path, content, new System.Text.UTF8Encoding(false));
            return path;
        }

        await Check("thunderbird 12-11 ①: three mails then a 5 MB one with an attachment: all 4 read, the big one has its subject, sender and text, and its words count as whole", () =>
        {
            var base64 = string.Join("\r\n", Enumerable.Repeat(new string('Q', 76), 5 * 1024 * 1024 / 78));
            var path = MboxFile("tb-big", MadeUpMail(1, "Week 10 notes", "Notes for week 10.") + MadeUpMail(2, "Week 11 notes", "Notes for week 11.")
                                          + MadeUpMail(3, "Quiz reminder", "Quiz on Friday.") + MadeUpMail(4, "ABC123 slides for week 12", "Slides attached; the class moves to DK2.", attachment: base64));
            try
            {
                var mails = ThunderbirdMail.ReadRecentParsed(path, 20, out var bad);
                var big = mails.FirstOrDefault();
                Console.WriteLine($"      {mails.Count} mails, unreadable {bad}; newest '{big?.Subject}' from {big?.From.Address} truncated {big?.BodyTruncated} body '{big?.Body[..Math.Min(40, big.Body.Length)]}'");
                return Task.FromResult(mails.Count == 4 && bad == 0 && big is { Subject: "ABC123 slides for week 12", BodyTruncated: false }
                                       && big.From.Address == "office4@example.edu" && big.Body.Contains("the class moves to DK2"));
            }
            finally { File.Delete(path); }
        });
        await Check("thunderbird 12-11 ②: 25 mails of 300 KB each: the newest 20, newest first", () =>
        {
            var path = MboxFile("tb-many", string.Concat(Enumerable.Range(1, 25).Select(n => MadeUpMail(n, $"Mail {n}", $"Text of mail {n}.", 300 * 1024))));
            try
            {
                var mails = ThunderbirdMail.ReadRecentParsed(path, 20, out var bad);
                Console.WriteLine($"      {mails.Count} mails, unreadable {bad}; '{mails.FirstOrDefault()?.Subject}' … '{mails.LastOrDefault()?.Subject}'");
                return Task.FromResult(mails.Count == 20 && bad == 0 && mails[0].Subject == "Mail 25" && mails[^1].Subject == "Mail 6"
                                       && mails.Zip(mails.Skip(1)).All(p => p.First.SentAt > p.Second.SentAt));
            }
            finally { File.Delete(path); }
        });
        await Check("thunderbird 12-11 ③: a file that is one piece of data with no headers gives 0 mails and 1 unreadable, so no 日常 item", () =>
        {
            var path = MboxFile("tb-noheaders", string.Join("\r\n", Enumerable.Repeat(new string('Z', 76), 2000)) + "\r\n");
            try
            {
                var mails = ThunderbirdMail.ReadRecentParsed(path, 20, out var bad);
                Console.WriteLine($"      {mails.Count} mails, unreadable {bad}");
                return Task.FromResult(mails.Count == 0 && bad == 1);
            }
            finally { File.Delete(path); }
        });
        await Check("thunderbird 12-11 ④: the look-back limit (made small here) stops the search and is counted as unreadable, not quietly fewer", () =>
        {
            var was = ThunderbirdMail.ScanLimitBytes;
            var path = MboxFile("tb-limit", string.Concat(Enumerable.Range(1, 3).Select(n => MadeUpMail(n, $"Old {n}", "Old text.", 100 * 1024)))
                                            + MadeUpMail(4, "New 4", "New text.") + MadeUpMail(5, "New 5", "New text."));
            try
            {
                ThunderbirdMail.ScanLimitBytes = 64 * 1024;
                var mails = ThunderbirdMail.ReadRecentParsed(path, 20, out var bad);
                ThunderbirdMail.ScanLimitBytes = was;
                var all = ThunderbirdMail.ReadRecentParsed(path, 20, out var badAll);
                Console.WriteLine($"      limited: {mails.Count} mails ({string.Join(", ", mails.Select(m => m.Subject))}), unreadable {bad}; unlimited: {all.Count}, unreadable {badAll}");
                return Task.FromResult(mails.Count == 2 && mails[0].Subject == "New 5" && bad == 1 && all.Count == 5 && badAll == 0);
            }
            finally { ThunderbirdMail.ScanLimitBytes = was; File.Delete(path); }
        });
        await Check("thunderbird 12-11 ⑤ (review): enough starts found inside the first chunk: the part before them is not read as one mail, even when the file's first mail has the newest date", () =>
        {
            var content = MadeUpMail(100, "First written, newest date", "Written first.", 10 * 1024)
                          + string.Concat(Enumerable.Range(2, 49).Select(n => MadeUpMail(n, $"Small {n}", $"Small mail {n}.", 10 * 1024)))
                          + string.Concat(Enumerable.Range(51, 10).Select(n => MadeUpMail(n, $"Big {n}", $"Big mail {n}.", 420 * 1024)));
            var path = MboxFile("tb-order", content);
            try
            {
                var mails = ThunderbirdMail.ReadRecentParsed(path, 20, out var bad);
                Console.WriteLine($"      {mails.Count} mails, unreadable {bad}; '{mails.FirstOrDefault()?.Subject}' … '{mails.LastOrDefault()?.Subject}'; a body with a separator: {mails.Any(m => m.Body.Contains("From - "))}");
                return Task.FromResult(mails.Count == 20 && bad == 0 && mails.All(m => m.Subject != "First written, newest date")
                                       && !mails.Any(m => m.Body.Contains("From - ")));
            }
            finally { File.Delete(path); }
        });
        await Check("mail summary 12-11 (ruling 02:55): an English reply under a Chinese interface is asked for once more in Chinese and kept only if it passes; English twice gives no summary and the round is final", async () =>
        {
            const string title = "ABC123 Week 12 quiz";
            const string body = "The ABC123 Week 12 quiz will be held on Friday, 18 December 2026 at 2:00 PM in DK2. It covers chapters 7 to 9.";
            var problems = new List<string>();
            var fixedUp = new ScriptedChatProvider("The ABC123 Week 12 quiz is on Friday, 18 December 2026 at 2:00 PM in DK2.", "ABC123 第 12 周小测在 12 月 18 日周五下午 2 点，地点 DK2。");
            var (one, answeredOne) = await MailDigest.ModelSummaryRoundAsync(fixedUp, title, body, "zh", CancellationToken.None);
            if (one != "ABC123 第 12 周小测在 12 月 18 日周五下午 2 点，地点 DK2。" || !answeredOne) problems.Add($"redo not kept: '{one}'");
            if (fixedUp.Users.Count != 2 || !fixedUp.Users[1].Contains("简体中文") || !fixedUp.Users[1].Contains("2:00 PM in DK2")) problems.Add("the second call did not hand back the first sentence");
            var stillEnglish = new ScriptedChatProvider("The quiz is on 18 December 2026.", "The quiz is on 18 December 2026 in DK2.");
            var (two, answeredTwo) = await MailDigest.ModelSummaryRoundAsync(stillEnglish, title, body, "zh", CancellationToken.None);
            if (two is not null || !answeredTwo || stillEnglish.Users.Count != 2) problems.Add($"english kept or retried: '{two}', calls {stillEnglish.Users.Count}");
            var madeUp = new ScriptedChatProvider("The quiz is on 18 December 2026.", "小测在 12 月 25 日。");
            var (three, _) = await MailDigest.ModelSummaryRoundAsync(madeUp, title, body, "zh", CancellationToken.None);
            if (three is not null) problems.Add($"a redo with a made-up date passed: '{three}'");
            var english = new ScriptedChatProvider("ABC123 第 12 周小测在 12 月 18 日。", "The ABC123 Week 12 quiz is on 18 December 2026.");
            var (four, _) = await MailDigest.ModelSummaryRoundAsync(english, title, body, "en", CancellationToken.None);
            if (four != "The ABC123 Week 12 quiz is on 18 December 2026.") problems.Add($"english interface redo: '{four}'");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
        await Check("picture year 12-10 (coordinator's ruling): the year only on the title line gives 按图里写的 2026 年算 (yearInImage); no year anywhere keeps 图里没写年份", () =>
        {
            var today = new DateTime(2026, 12, 10);
            var titled = ImageEvents.Find("ABC123 Week 13 Timetable 2026\nMon 14 Dec 10am Lecture DK1\nWed 16 Dec 2pm Lab 3", today);
            var plain = ImageEvents.Find("ABC123 Week 13 Timetable\nMon 14 Dec 10am Lecture DK1\nWed 16 Dec 2pm Lab 3", today);
            var a = titled.All; var b = plain.All;
            var payloadA = a.Count > 0 ? ImageEvents.Payload(a[0]) : "";
            var payloadB = b.Count > 0 ? ImageEvents.Payload(b[0]) : "";
            Console.WriteLine($"      titled {a.Count} events, year assumed {string.Join(",", a.Select(e => e.YearAssumed))}, in image {string.Join(",", a.Select(e => e.YearInImage))}; plain {b.Count}, in image {string.Join(",", b.Select(e => e.YearInImage))}");
            return Task.FromResult(a.Count == 2 && a.All(e => e.YearAssumed && e.YearInImage && e.Date.Year == 2026) && payloadA.Contains("\"yearInImage\":true")
                                   && b.Count == 2 && b.All(e => e.YearAssumed && !e.YearInImage) && !payloadB.Contains("yearInImage"));
        });
    }

    /// <summary>Design 39, Z2 (g): a made-up protector for the self-test: a marker byte, then every byte inverted.</summary>
    private sealed class FlipProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plain) => [0x39, .. plain.Select(b => (byte)~b)];

        public byte[] Unprotect(byte[] sealedBytes) =>
            sealedBytes is [0x39, .. var rest] ? rest.Select(b => (byte)~b).ToArray() : throw new System.Security.Cryptography.CryptographicException("not ours");
    }

    /// <summary>A model that keeps the last text it was asked to embed.</summary>
    private sealed class EmbedRecorder : IModelProvider
    {
        public string? Last { get; private set; }
        public string Id => "cloud:embed-recorder";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult("ok");

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
        {
            Last = text;
            return Task.FromResult(Array.Empty<float>());
        }
    }
}
