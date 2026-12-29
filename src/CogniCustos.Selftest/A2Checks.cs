using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Batch A2 (design 21 section 3, design 39 Z1, Z5, Z13b).</summary>
internal static partial class Program
{
    private static async Task A2ChecksAsync()
    {
        static string Own2(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop2(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        await Check("x13 settings: a key this build does not know survives a load and a save", async () =>
        {
            var own = Own2("x13a");
            Directory.CreateDirectory(own);
            try
            {
                var path = Path.Combine(own, "settings.json");
                await File.WriteAllTextAsync(path, """{ "UiLanguage": "en", "FutureKey": { "a": 1 }, "Reader": { "AnswerLanguage": "zh", "FutureReaderKey": [1, 2] } }""");
                var loaded = SettingsStore.Load(path);
                SettingsStore.Save(path, loaded with { UiLanguage = "zh" });
                var text = await File.ReadAllTextAsync(path);
                using var doc = System.Text.Json.JsonDocument.Parse(text);
                var root = doc.RootElement;
                return root.TryGetProperty("FutureKey", out var future) && future.GetProperty("a").GetInt32() == 1
                       && root.GetProperty("Reader").TryGetProperty("FutureReaderKey", out var r) && r.GetArrayLength() == 2
                       && root.GetProperty("Reader").GetProperty("AnswerLanguage").GetString() == "zh"
                       && root.GetProperty("UiLanguage").GetString() == "zh";
            }
            finally { Drop2(own); }
        });

        await Check("x13 settings: a Reader section survives code that does not know it", async () =>
        {
            // an older build had no Reader property: the section then rides in Unknown and is written back as it was
            var json = """{ "Reader": { "AnswerLanguage": "en", "Actions": [ { "Id": "explain" } ] } }""";
            var opts = new System.Text.Json.JsonSerializerOptions { WriteIndented = false };
            var old = System.Text.Json.JsonSerializer.Deserialize<OldSettings>(json, opts)!;
            var back = System.Text.Json.JsonSerializer.Serialize(old, opts);
            using var doc = System.Text.Json.JsonDocument.Parse(back);
            return await Task.FromResult(doc.RootElement.GetProperty("Reader").GetProperty("AnswerLanguage").GetString() == "en"
                                         && doc.RootElement.GetProperty("Reader").GetProperty("Actions").GetArrayLength() == 1);
        });

        await Check("x9 chat: a broken tool call is never shown; asked once, then the program's sentence", async () =>
        {
            var own = Own2("x9");
            try
            {
                const string broken = "{\"action\":\"task.list\",\"args: none\"}";
                var rt = CogniCustosRuntime.Create(own);
                rt.ClassifyByModel = false;
                var twice = new A1Model(null, broken, broken);
                rt.AddModel(twice);
                var reply = await rt.ChatReplyAsync("什么是二叉树？");
                var own3 = Own2("x9b");
                var rt2 = CogniCustosRuntime.Create(own3);
                rt2.ClassifyByModel = false;
                rt2.AddModel(new A1Model(null, broken, Says("二叉树的每个节点最多有两个子节点。")));
                var fixedReply = await rt2.ChatReplyAsync("什么是二叉树？");
                Drop2(own3);
                var ok = !reply.Answer.Contains("\"action\"", StringComparison.Ordinal) && reply.Answer.Contains("模型这次没有给出回答", StringComparison.Ordinal)
                         && twice.ChatUsers.Count == 2 && twice.ChatUsers[1].Contains("不要写 JSON", StringComparison.Ordinal)
                         && fixedReply.Answer.Trim() == "二叉树的每个节点最多有两个子节点。"
                         && CogniCustosRuntime.BrokenToolCall("```json\n{\"action\": \"x\" ") && !CogniCustosRuntime.BrokenToolCall("{ 这是一个集合 }");
                if (!ok) Console.WriteLine($"      answer={reply.Answer} calls={twice.ChatUsers.Count} fixed={fixedReply.Answer}");
                return ok;
            }
            finally { Drop2(own); }
        });

        await Check("x5 how-to: the student's guidance is not sent with a question about the app", async () =>
        {
            var own = Own2("x5");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.ClassifyByModel = false;
                await ((SandboxStore)rt.Sandbox).SetGuidanceAsync("周五下午不排复习，这是学生的偏好");
                // design 42, A: the built-in model is no longer asked on the guide path, so this check, which needs the model's
                // prompt, uses a 7B id
                var model = new A1Model(null, "1. 打开日历页，点「添加」。") { Id = "ollama:qwen2.5:7b" };
                rt.AddModel(model);
                var reply = await rt.ChatReplyAsync("怎么添加日程？");
                var sent = string.Join("\n", model.Others.Concat(model.ChatUsers));
                var ok = sent.Length > 0 && !sent.Contains("周五下午不排复习", StringComparison.Ordinal) && !reply.Answer.Contains("学生的偏好", StringComparison.Ordinal);
                if (!ok) Console.WriteLine($"      sent={sent.Length} answer={reply.Answer}");
                return ok;
            }
            finally { Drop2(own); }
        });

        await Check("x6 models: an Ollama on another computer does not catch a local failure; chosen first it is used", async () =>
        {
            var router = new ModelRouter();
            var down = new DownModel();
            var far = new FarModel();
            router.Add(down);
            router.Add(far);
            var resolved = router.Resolve(ModelRole.Reasoning);
            var chosen = new ModelRouter();
            chosen.Add(far);
            return await Task.FromResult(resolved is not FallbackModelProvider && ReferenceEquals(chosen.Resolve(ModelRole.Reasoning), far));
        });

        await Check("x1 dates: day/month first, the weekday decides, month/day only when day/month is no date", async () =>
        {
            var today = new DateTime(2026, 12, 1);
            DateTime? One(string text) => RelativeDates.FindAll(text, today).Where(f => f.Text.Any(char.IsDigit)).Select(f => (DateTime?)f.Date).FirstOrDefault();
            var cases = new (string Text, DateTime? Want)[]
            {
                ("18/12/2026", new DateTime(2026, 12, 18)),
                ("18/12", new DateTime(2026, 12, 18)),
                ("18.12.2026", new DateTime(2026, 12, 18)),
                ("18/12/26", new DateTime(2026, 12, 18)),
                ("Date: 18/12/2026", new DateTime(2026, 12, 18)),
                ("12/25", new DateTime(2026, 12, 25)),
                ("Thu 10/12", new DateTime(2026, 12, 10)),
                ("Fri 11/12", new DateTime(2026, 12, 11)),
                ("Thu 12/10", new DateTime(2026, 12, 10)),     // 12 October (2027) is a Tuesday; 10 December is the Thursday
                ("Khamis 10/12", new DateTime(2026, 12, 10)),
                ("周四 10/12", new DateTime(2026, 12, 10)),
                ("Mon 18/12/2026", null),                      // a Friday either way round: not read
            };
            var bad = cases.Where(c => One(c.Text) != c.Want).Select(c => $"{c.Text}={One(c.Text):yyyy-MM-dd}").ToList();
            // C06 ruling 5 (Fable 12-17): the line whose date fits its weekday in neither order is an item too, read as written, and
            // its clash is what T10 asks about with two buttons (the 18th, or Monday the 21st); the other line is read as before
            var scan = ImageEvents.Find("ABC123 Quiz\nMon 18/12/2026 2.00pm\nXYZ110 Lab\nFri 18/12/2026 2.00pm", today);
            var quiz = scan.All.FirstOrDefault(c => c.Title.Contains("Quiz", StringComparison.Ordinal));
            var lab = scan.All.FirstOrDefault(c => c.Title.Contains("Lab", StringComparison.Ordinal));
            var clash = quiz is null ? null : IntentFrame.PictureClash(quiz.SourceLine, quiz.Words, quiz.Date);
            var ok = bad.Count == 0 && RelativeDates.WeekdayMismatch("Mon 18/12/2026 2.00pm") && scan.All.Count == 2
                     && clash is not null && clash.Date == new DateTime(2026, 12, 18) && clash.ByWeekday == new DateTime(2026, 12, 21)
                     && lab is not null && IntentFrame.PictureClash(lab.SourceLine, lab.Words, lab.Date) is null
                     && lab.Date == new DateTime(2026, 12, 18) && lab.Start == "14:00" && lab.End == "15:00" && lab.EndAssumed;
            if (!ok) Console.WriteLine($"      bad={string.Join(", ", bad)} items={scan.All.Count} clash={clash?.Date:yyyy-MM-dd}/{clash?.ByWeekday:yyyy-MM-dd} lab={lab?.Date:yyyy-MM-dd} {lab?.Start}-{lab?.End} assumed={lab?.EndAssumed}");
            return await Task.FromResult(ok);
        });

        await Check("x1 dates (C23): Malay month names, each read as its month; a word that is no date stays out", async () =>
        {
            var today = new DateTime(2026, 12, 1);
            DateTime? One(string text) => ImageEvents.DatesIn(text, today).Where(f => f.Text.Any(char.IsDigit)).Select(f => (DateTime?)f.Date).FirstOrDefault();
            var cases = new (string Text, DateTime? Want)[]
            {
                ("18 Disember 2026", new DateTime(2026, 12, 18)),
                ("5 Januari 2027", new DateTime(2027, 1, 5)),
                ("14 Februari 2027", new DateTime(2027, 2, 14)),
                ("3 Mac 2027", new DateTime(2027, 3, 3)),
                ("20 Mei 2027", new DateTime(2027, 5, 20)),
                ("Julai 1, 2027", new DateTime(2027, 7, 1)),
                ("17 Ogos 2027", new DateTime(2027, 8, 17)),
                ("9 Oktober 2027", new DateTime(2027, 10, 9)),
                ("Khamis, 10 Disember", new DateTime(2026, 12, 10)),
                ("Tarikh: 18 DISEMBER 2026", new DateTime(2026, 12, 18)),
                ("Bring your Mac to class", null),
                ("Mei and Mac are names", null),
            };
            var bad = cases.Where(c => One(c.Text) != c.Want).Select(c => $"{c.Text}={One(c.Text):yyyy-MM-dd}").ToList();
            var item = ImageEvents.Find("ABC123 Kuiz 2\nKhamis, 17 Disember 2026, 2:00pm-3:00pm, DK1", today).First;
            var ok = bad.Count == 0 && item is { Start: "14:00", End: "15:00" } && item.Date == new DateTime(2026, 12, 17);
            if (!ok) Console.WriteLine($"      bad={string.Join(", ", bad)} item={item?.Date:yyyy-MM-dd} {item?.Start}-{item?.End}");
            return await Task.FromResult(ok);
        });

        await Check("x2 titles: each item takes its own line's course code and event word", async () =>
        {
            var today = new DateTime(2026, 12, 1);
            var exams = ImageEvents.Find("Final Examination Timetable\nABC123 Systems Analysis 18/12/2026 9.00am\nXYZ110 Databases 18/12/2026 9.00am", today);
            var lecture = ImageEvents.Find("12月18日 14:00 ABC123 讲座", today);
            var titles = exams.All.Select(c => c.Title).ToList();
            var ok = titles.Count == 2 && titles.Count(t => t.Contains("ABC123", StringComparison.Ordinal)) == 1
                     && titles.Count(t => t.Contains("XYZ110", StringComparison.Ordinal)) == 1
                     && lecture.All.Count == 1 && lecture.All[0].Title.Contains("ABC123", StringComparison.Ordinal) && lecture.All[0].Title.Contains("讲座", StringComparison.Ordinal);
            if (!ok) Console.WriteLine($"      exams=[{string.Join(" | ", titles)}] lecture=[{string.Join(" | ", lecture.All.Select(c => c.Title))}]");
            return await Task.FromResult(ok);
        });

        await Check("x3 staged truth: only the claiming clause goes, advice after it stays", async () =>
        {
            var zh = StagedTruth.Strip("我已经把讲座添加到日历，建议你提前一天复习。下周见。");
            var en = StagedTruth.Strip("I have added the lecture to your calendar, you should review the slides first.");
            var whole = StagedTruth.Strip("好的，我已经把讲座添加到日历。");
            var ok = zh == "建议你提前一天复习。下周见。" && en == "you should review the slides first." && whole.Length == 0;
            if (!ok) Console.WriteLine($"      zh={zh} | en={en} | whole={whole}");
            return await Task.FromResult(ok);
        });

        await Check("x11 reminders: a past entry leaves; a passed deadline stays overdue until midnight, then only the Tasks page has it", async () =>
        {
            var tasks = new[] { new TaskItem(1, "Essay", "2026-12-10 10:00", false) };
            var blocks = new[] { new ScheduleBlock(5, "2026-12-09", "10:00", "11:00", "Yesterday's class", null) };
            var afternoon = ReminderRules.Attention(tasks, blocks, new DateTime(2026, 12, 10, 15, 0, 0));
            var nextDay = ReminderRules.Attention(tasks, blocks, new DateTime(2026, 12, 11, 9, 0, 0));
            var calendar = CalendarItems.Build(tasks, [], new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 11));
            var ok = afternoon.Count(a => a.ItemRef == "entry:5") == 0
                     && afternoon.SingleOrDefault(a => a.ItemRef.StartsWith("deadline:1", StringComparison.Ordinal)) is { Phase: ReminderRules.Overdue, Reminding: true }
                     && !nextDay.Any(a => a.ItemRef.StartsWith("deadline:1", StringComparison.Ordinal))
                     && calendar.Any(c => c.Id == 1);
            if (!ok) Console.WriteLine($"      afternoon=[{string.Join(", ", afternoon.Select(a => a.ItemRef + ":" + a.Phase))}] next=[{string.Join(", ", nextDay.Select(a => a.ItemRef))}]");
            return await Task.FromResult(ok);
        });

        await Check("x10 schedule.day lists the same items as the calendar page, deadlines too", async () =>
        {
            var own = Own2("x10");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                await rt.Tasks.AddAsync("Essay 1", "2026-12-18 23:59");
                await rt.Schedule.AddAsync("2026-12-18", "10:00", "11:00", "ABC123 Lecture", null);
                var day = await rt.CallToolAsync("schedule.day", new Dictionary<string, string> { ["date"] = "2026-12-18" });
                var page = CalendarItems.Build(await rt.Tasks.ListAsync(), await rt.Schedule.ListDayAsync("2026-12-18"), new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 18));
                var ok = page.Count == 2 && page.All(i => day.Content.Contains(i.Title, StringComparison.Ordinal));
                if (!ok) Console.WriteLine($"      page={page.Count} said={day.Content}");
                return ok;
            }
            finally { Drop2(own); }
        });

        await Check("x12 notes: a record marked not right is kept as such and can be undone; a checked one cannot be marked", async () =>
        {
            var own = Own2("x12");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.ClassifyByModel = false;
                rt.AddModel(new A1Model(null, Says("外部角色。"), Says("内部角色。")));
                await rt.ChatReplyAsync("什么是参与者？");
                await rt.ChatReplyAsync("什么是边界？");
                var store = (SandboxStore)rt.Sandbox;
                var rows = store.Requests();
                var a = rows[0].AnswerId;
                var b = rows[1].AnswerId;
                var marked = store.MarkWrong(a, true);
                var wrongNow = store.Requests().First(r => r.AnswerId == a).Wrong;
                store.MarkVerified(b);
                var checkedRefused = !store.MarkWrong(b, true);
                var undone = store.MarkWrong(a, false) && !store.Requests().First(r => r.AnswerId == a).Wrong
                             && !store.Requests().First(r => r.AnswerId == a).Verified;
                return marked && wrongNow && checkedRefused && undone;
            }
            finally { Drop2(own); }
        });

        await Check("search: a calendar entry is found by its place (design 39, Z5)", async () =>
        {
            var own = Own2("z5");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                await rt.Schedule.AddAsync("2026-12-18", "10:00", "11:00", PlannerTools.TitleWithPlace("ABC123 讲座", "DK B"), null);
                var hits = await rt.Search.SearchAsync("DK B");
                var ok = hits.Any(h => h.Kind == SearchKind.Calendar && h.Title.Contains("ABC123", StringComparison.Ordinal));
                if (!ok) Console.WriteLine($"      hits=[{string.Join(" | ", hits.Select(h => h.Kind + ":" + h.Title))}]");
                return ok;
            }
            finally { Drop2(own); }
        });

        await Check("data home (Z13b): a first-start copy says so, leaves moved.txt and is not made twice; only CogniCustos* neighbours", async () =>
        {
            var dir = Own2("z13b");
            try
            {
                var parent = Path.Combine(dir, "apps");
                var program = Path.Combine(parent, "CogniCustos-ver1.0.20");
                var old = Path.Combine(parent, "CogniCustos-ver1.0.4", "data");
                var stranger = Path.Combine(parent, "someone-CogniCustos-old", "data");
                Directory.CreateDirectory(program);
                foreach (var d in new[] { old, stranger })
                {
                    Directory.CreateDirectory(Path.Combine(d, "state"));
                    await File.WriteAllTextAsync(Path.Combine(d, "state", "settings.json"), "{ }");
                }

                var home = Path.Combine(dir, "home");
                var first = DataHome.Prepare(home, DataHome.FindLegacyData(program, home));
                var moved = File.Exists(Path.Combine(old, DataHome.MovedFileName));
                Directory.Delete(home, true);
                var again = DataHome.FindLegacyData(program, home);
                var elsewhere = DataHome.FindLegacyData(program, Path.Combine(dir, "other-home"));
                File.Delete(Path.Combine(old, DataHome.MovedFileName));
                Directory.Delete(Path.GetDirectoryName(old)!, true);
                var strangerFound = DataHome.FindLegacyData(program, home);
                var ok = first.Migrated && first.Notice is { } n && n.Contains(old, StringComparison.Ordinal) && moved
                         && again is null && elsewhere is not null && strangerFound is null;
                if (!ok) Console.WriteLine($"      migrated={first.Migrated} notice={first.Notice} moved={moved} again={again} elsewhere={elsewhere} stranger={strangerFound}");
                return ok;
            }
            finally { Drop2(dir); }
        });

        await Check("read record: a refused read leaves one row (design 39, Z1)", async () =>
        {
            var own = Own2("z1");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var log = rt.Portal.Log!;
                int Count() => log.Recent(200).Count;
                var problems = new List<string>();
                async Task Expect(string what, Func<Task> act, string action, string result)
                {
                    var before = Count();
                    await act();
                    var rows = log.Recent(200);
                    if (rows.Count != before + 1 || rows[0].Action != action || rows[0].Result != result || rows[0].Path.Length != 0)
                        problems.Add($"{what}: rows {before}->{rows.Count} first={(rows.Count > 0 ? rows[0].Action + "/" + rows[0].Result + "/" + rows[0].Path : "-")}");
                }

                await Expect("portal no address", () => rt.Portal.ScanAsync("", new PortalScanOptions()), "read", "refused-no-address");
                await Expect("portal bad address", () => rt.Portal.ScanAsync("ftp://portal.example.invalid/", new PortalScanOptions()), "read", "refused-bad-address");
                await Expect("portal signed out", () => rt.Portal.ScanAsync("https://portal.example.invalid/my/", new PortalScanOptions()), "read", "refused-signed-out");
                var busy = typeof(PortalService).GetField("_busy", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                busy.SetValue(rt.Portal, 1);
                await Expect("portal busy", () => rt.Portal.ScanAsync("https://portal.example.invalid/my/", new PortalScanOptions()), "read", "refused-busy");
                busy.SetValue(rt.Portal, 0);

                await Expect("mail not set up", () => rt.RunMailReadAsync(), "mail-read", "refused-not-set-up");
                var gate = (SemaphoreSlim)typeof(CogniCustosRuntime).GetField("_mailGate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(rt)!;
                gate.Wait();
                await Expect("mail busy", () => rt.RunMailReadAsync(), "mail-read", "refused-busy");
                gate.Release();

                await Expect("web no pages", () => rt.RunWebFetchAsync(), "web-read", "refused-no-pages");
                var reader = new WebReader(new TwoHops(), () => ["pages.example.invalid"], null, () => log);
                await Expect("web bad address", () => reader.ReadAsync("not an address"), "web-read", "refused-bad-address");
                var before = Count();
                await reader.ReadAsync("https://other.example.invalid/x");
                var notAllowed = log.Recent(1)[0] is { Action: "web-read", Result: "not-allowed", Host: "other.example.invalid" } && Count() == before + 1;
                before = Count();
                await reader.ReadAsync("https://pages.example.invalid/notes");
                var two = log.Recent(2);
                var hops = Count() == before + 2 && two[0].Result == "ok" && two[1].Result == "redirect" && two[0].Status == 200;
                before = Count();
                await reader.ReadAsync("https://pages.example.invalid/done");
                var one = Count() == before + 1 && log.Recent(1)[0] is { Action: "web-read", Result: "ok", Path.Length: > 0 };
                if (!notAllowed) problems.Add("web not allowed");
                if (!hops) problems.Add("web redirect then ok: " + string.Join(", ", two.Select(r => r.Result + "/" + r.Status)));
                if (!one) problems.Add("web ok");

                // R4: no record at all changes nothing
                var quiet = await new WebReader(new TwoHops(), () => ["pages.example.invalid"]).ReadAsync("https://pages.example.invalid/done");
                if (quiet.Verdict != WebVerdict.Read) problems.Add("no record broke the read");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop2(own); }
        });
    }

    /// <summary>Made-up pages: /notes moves once to /done, /done reads.</summary>
    private sealed class TwoHops : IWebFetcher
    {
        public Task<WebPage> GetAsync(Uri url, string? cookieHeader, CancellationToken ct = default) =>
            Task.FromResult(url.AbsolutePath == "/notes"
                ? new WebPage(url.ToString(), url.Host, 302, "", "", "", WebVerdict.Redirect, "", "https://pages.example.invalid/done")
                : new WebPage(url.ToString(), url.Host, 200, "text/html", "Notes", "Made-up notes.", WebVerdict.Read, ""));
    }

    private sealed class DownModel : IModelProvider
    {
        public string Id => "builtin:down";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => throw new InvalidOperationException("down");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private sealed record OldSettings
    {
        public string? UiLanguage { get; init; }

        [System.Text.Json.Serialization.JsonExtensionData]
        public Dictionary<string, System.Text.Json.JsonElement>? Unknown { get; init; }
    }
}
