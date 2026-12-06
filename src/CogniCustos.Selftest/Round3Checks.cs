using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Review round 3 (12-07): years and anchors, picking among items, the listing's follow-up, claims, titles.</summary>
internal static partial class Program
{
    private static async Task Round3ChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { }
        }

        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string Long(DateTime d) => d.ToString("dddd, d MMMM yyyy", inv);

        await Check("image round 3: a written year from 1990 counts; a year-less date takes the first date on or after its anchor less 30 days", () =>
        {
            var today = new DateTime(2026, 12, 7);
            var later = ImageEvents.Find("Registration opened 1 December 2026\nFinal exam: 20 June, 9:00-12:00", today);
            var before = ImageEvents.Find("Registration opened 1 March 2026\nFinal exam: 20 June, 9:00-12:00", today);
            var week = ImageEvents.WrittenDates("16 November - 22 November\nThursday, 26 November 2026, 5:30-7pm", today);
            var old = ImageEvents.Find("ABC123 Week 9 class\nTuesday, 26 November 2024, 5:30-7pm", today);
            var semester = ImageEvents.Find("Semester 2 starts 2 March 2026\nQuiz 1: Wednesday, 20 May, 10:00-11:00", today);
            var time = ImageEvents.WrittenDates("Quiz 17 December 1400", today);
            var newYear = ImageEvents.WrittenDates("28 December - 3 January\nSaturday, 2 January 2027", new DateTime(2026, 12, 20));
            Console.WriteLine($"      later {later.First?.Date:yyyy-MM-dd}; before past {before.Past?.Date:yyyy-MM-dd} first {before.First?.Date:yyyy-MM-dd}; week {week[0].Date:yyyy-MM-dd}; "
                              + $"2024 past {old.Past?.Date:yyyy-MM-dd} first {old.First?.Date:yyyy-MM-dd}; semester past {semester.Past?.Date:yyyy-MM-dd}; 1400 '{time.FirstOrDefault().Text}' {time.FirstOrDefault().Date:yyyy-MM-dd}; "
                              + $"new year {string.Join(",", newYear.Select(h => h.Date.ToString("yyyy-MM-dd")))}");
            return Task.FromResult(later.First?.Date == new DateTime(2027, 6, 20)
                                   && before.First is null && before.Past?.Date == new DateTime(2026, 6, 20)
                                   && week[0].Date == new DateTime(2026, 11, 16) && week[1].Date == new DateTime(2026, 11, 22)
                                   && old.First is null && old.Past?.Date == new DateTime(2024, 11, 26)
                                   && semester.First is null && semester.Past?.Date == new DateTime(2026, 5, 20)
                                   && time.Count == 1 && time[0].Text == "17 December" && time[0].Date == new DateTime(2026, 12, 17)
                                   && newYear.Count == 3 && newYear[0].Date == new DateTime(2026, 12, 28) && newYear[1].Date == new DateTime(2027, 1, 3));
        });

        await Check("image round 3: titles under dates with a heading above, a time on its own line, an own line that is not a letter, a guessed end in the listing", () =>
        {
            var today = new DateTime(2026, 12, 7);
            var heading = ImageEvents.Find("ABC123 Class schedule\n15 December 2026 10:00-11:00\nQuiz 2\n18 December 2026 14:00-16:00\nGroup presentation", today);
            var split = ImageEvents.Find("15 December 2026\n10:00-11:00\nQuiz 2\n18 December 2026\n14:00-16:00\nGroup presentation", today);
            var above = ImageEvents.Find("Quiz 2\n15 December 2026 10:00-11:00\nGroup presentation\n18 December 2026 14:00-16:00", today);
            var own = ImageEvents.Find("ABC123 Week 12 class\nReminder: the group presentation will be held on 18 December 2026, 14:00-16:00 in DK3", today);
            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            var guessed = ImageMessages.WhichOne(ImageEvents.Find("Quiz 1: 15 December 2026, 10:00am\nQuiz 2: 18 December 2026, 10:00-11:00am", today).All, today);
            PromptLanguage.Set(was);
            static string T(ImageEventScan s) => string.Join(" | ", s.All.Select(c => c.Title));
            Console.WriteLine($"      heading [{T(heading)}]; split [{T(split)}]; above [{T(above)}]; own [{T(own)}]; guessed '{guessed.Replace("\n", "⏎")}'");
            return Task.FromResult(heading.All.Count == 2 && heading.All[0].Title.EndsWith("Quiz 2") && heading.All[1].Title.EndsWith("Group presentation")
                                   && split.All.Count == 2 && split.All[0].Title.EndsWith("Quiz 2") && split.All[1].Title.EndsWith("Group presentation")
                                   && split.All[1].Start == "14:00"
                                   && above.All.Count == 2 && above.All[0].Title.EndsWith("Quiz 2") && above.All[1].Title.EndsWith("Group presentation")
                                   && own.First?.Title.Contains("group presentation") == true
                                   && guessed.Contains("10:00 ") && !guessed.Contains("10:00–11:00 ABC") && guessed.Contains("10:00–11:00"));
        });

        await Check("image round 3: claims in both directions (advice beside a promise, 已将…安排在, past tense without 已, 'I'll add your …')", () =>
        {
            string[] claims = ["我会帮你添加到日历，建议提前复习。", "I'll add it to your calendar, and you should arrive early.", "Sure, I'll add your ABC123 tutorial on Friday.",
                "I'll add Quiz 2 to your schedule.", "好的，我帮你添加了。", "好的，帮你加进去了！", "日程添加成功！",
                "已将数据结构期中小测安排在2026年12月16日14:00至15:30，地点为DK2讲堂。", "已为你把这节课安排在周四。", "You should bring a laptop and I'll add it to your calendar."];
            string[] kept = ["这个安排已经过去了。", "考试安排在12月16日。", "已经过去的安排不用加。", "建议你把讲座加入日历。", "你需要把它加入日历。", "You should bring your laptop.",
                "我会建议你加入学习小组。", "其余两项你可以手动加进日历。", "确认后才会写进日历。", "I'll add a few tips: bring your laptop.", "你把时间安排好了吗？",
                "你需要先确认时间，再决定要不要加。"];
            var missed = claims.Where(c => !StagedTruth.Claims(c)).ToList();
            var wrong = kept.Where(StagedTruth.Claims).ToList();
            var stripped = StagedTruth.Strip("这是ABC123的Quiz 2。我会帮你添加到日历，建议提前复习。");
            Console.WriteLine($"      missed [{string.Join(" | ", missed)}] wrong [{string.Join(" | ", wrong)}]; stripped '{stripped}'");
            return Task.FromResult(missed.Count == 0 && wrong.Count == 0 && stripped == "这是ABC123的Quiz 2。");
        });

        await Check("image round 3: a pure add with a staged item is the staged sentence alone, no model call; a picture alone still asks the model", async () =>
        {
            var folder = Own("r3pure");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var future = DateTime.Today.AddDays(10);
                var notice = $"各位同学：ABC123 期中测验定于 {future.Month} 月 {future.Day} 日 14:00-16:00，地点：DK A。";
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                rt.Vision = new FakeVision(notice);
                var model = new ScriptedChatProvider("""{"action":"answer","text":"请确认是否继续添加此安排。"}""");
                rt.AddModel(model);
                var reply = await rt.ChatReplyWithImageAsync("帮我添加进去", await rt.ReadImageAsync(TinyPng));
                var calls = model.Users.Count;
                var item = ImageEvents.Find(notice, DateTime.Today).First!;
                var expected = StagedTruth.Sentence(item.Date, item.Start, item.End, item.Title, item.EndAssumed);
                var record = ((SandboxStore)rt.Sandbox).Requests(1).First();
                rt.Vision = new FakeVision(notice.Replace("14:00-16:00", "09:00-10:00"));
                await rt.ChatReplyWithImageAsync("", await rt.ReadImageAsync(TinyPng));
                Console.WriteLine($"      '{reply.Answer}' calls {calls} model '{record.Model}'; picture alone calls {model.Users.Count}");
                return reply.ByProgram && reply.Answer == expected && calls == 0 && reply.ImageProposalId is not null && rt.Gate.Pending().Count >= 1
                       && record.Model.EndsWith("program:image", StringComparison.Ordinal) && model.Users.Count == 1;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        await Check("image round 3: title words that set one item apart pick it; a shared word or a shared day lists them; the listing's date reply stages from the picture", async () =>
        {
            var folder = Own("r3pick");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var d1 = DateTime.Today.AddDays(8);
                var d2 = DateTime.Today.AddDays(11);
                var quizzes = $"Quiz 1: {Long(d1)}, 10:00-11:00am\nQuiz 2: {Long(d2)}, 10:00-11:00am";
                var sameDay = $"Quiz 2: {Long(d1)}, 10:00-11:00am, Room DK3\nTutorial 5: {Long(d1)}, 2-4pm, Room 108";
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"好的。"}"""));
                rt.Vision = new FakeVision(quizzes);
                var reading = await rt.ReadImageAsync(TinyPng);
                var second = await rt.ChatReplyWithImageAsync("帮我把 Quiz 2 加进日历", reading);
                var secondPayload = rt.Gate.Pending().LastOrDefault()?.Changes[0].Payload ?? "";
                var shared = await rt.ChatReplyWithImageAsync("帮我把 quiz 加进日历", reading);
                var afterShared = rt.Gate.Pending().Count;
                rt.Vision = new FakeVision(sameDay);
                var dayReading = await rt.ReadImageAsync(TinyPng);
                var tutorial = await rt.ChatReplyWithImageAsync($"帮我把 {d1.Month} 月 {d1.Day} 号的 Tutorial 加进日历", dayReading);
                var tutorialPayload = rt.Gate.Pending().Select(p => p.Changes[0].Payload).FirstOrDefault(p => p.Contains("Tutorial 5")) ?? "";
                var both = await rt.ChatReplyWithImageAsync($"把 {d1.Month} 月 {d1.Day} 号那个加进日历", dayReading);
                var afterBoth = rt.Gate.Pending().Count;
                // the listing, then the date it suggests, with no picture
                var folder2 = Own("r3which");
                var rt2 = CogniCustosRuntime.Create(folder2);
                rt2.ClassifyByModel = false;
                rt2.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"已为你添加12/18的日程。"}"""));
                rt2.Vision = new FakeVision($"ABC123 Announcements\nQuiz 2: {Long(d1)}, 10:00-11:00am, Room DK3\nGroup presentation: {Long(d2)}, 2-4pm, Room 108");
                var listed = await rt2.ChatReplyWithImageAsync("帮我把小组展示加进日历", await rt2.ReadImageAsync(TinyPng));
                var follow = await rt2.ChatReplyAsync($"加 {d2:M/d} 那个");
                var followPayload = rt2.Gate.Pending().FirstOrDefault()?.Changes[0].Payload ?? "";
                var again = await rt2.ChatReplyAsync($"加 {d1:M/d} 那个");
                var afterAgain = rt2.Gate.Pending().Count;
                var text = ImageMessages.WhichOne(ImageEvents.Find(quizzes, DateTime.Today, "text").All, DateTime.Today, "text");
                Drop(folder2);
                Console.WriteLine($"      second {second.Answer.Contains("Quiz 2")} {secondPayload.Contains($"\"date\":\"{d2:yyyy-MM-dd}\"")}; shared listed {shared.Answer.Contains("没有提日程")} pending {afterShared}; "
                                  + $"tutorial {tutorialPayload.Contains("\"start\":\"14:00\"")}; both listed {both.Answer.Contains("没有提日程")} pending {afterBoth}; "
                                  + $"follow '{follow.Answer}' {followPayload.Contains("Group presentation")}; again by model {!again.ByProgram} pending {afterAgain}; text '{text.Replace("\n", "⏎")}'");
                return secondPayload.Contains($"\"date\":\"{d2:yyyy-MM-dd}\"") && secondPayload.Contains("Quiz 2")
                       && shared.ByProgram && shared.Answer.Contains("Quiz 1") && shared.Answer.Contains("Quiz 2") && afterShared == 1
                       && tutorialPayload.Contains("Tutorial 5") && tutorialPayload.Contains("\"start\":\"14:00\"")
                       && both.ByProgram && both.Answer.Contains("Tutorial 5") && both.Answer.Contains("Quiz 2") && afterBoth == 2
                       && listed.ByProgram && listed.Answer.Contains("下一条消息") && follow.ByProgram && follow.Answer.StartsWith("已放进待确认")
                       && followPayload.Contains("Group presentation") && followPayload.Contains($"\"date\":\"{d2:yyyy-MM-dd}\"")
                       && afterAgain == 1 && !again.Answer.StartsWith("已放进待确认")
                       && text.Contains("再发一次") && text.Contains($"把 {d2.Month} 月 {d2.Day} 号那个加进日历");
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        await Check("image round 3: pasted text naming Quiz 2 stages it; a question about a picture loses the model's 'added' and keeps the rest", async () =>
        {
            var folder = Own("r3text");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var d1 = DateTime.Today.AddDays(8);
                var d2 = DateTime.Today.AddDays(11);
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                var pasted = await rt.ChatReplyAsync($"帮我把 Quiz 2 加进日历\nQuiz 1: {Long(d1)}, 10:00-11:00am\nQuiz 2: {Long(d2)}, 10:00-11:00am");
                var payload = rt.Gate.Pending().FirstOrDefault()?.Changes[0].Payload ?? "";
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"这是 ABC123 第 12 周的网课。我已经帮你加入日历了。建议提前准备电脑。"}"""));
                rt.Vision = new FakeVision($"ABC123 Week 12 online class\n{Long(d1)}, 5:30-7pm");
                var question = await rt.ChatReplyWithImageAsync("这是什么课？", await rt.ReadImageAsync(TinyPng));
                Console.WriteLine($"      pasted '{pasted.Answer}'; question '{question.Answer.Replace("\n", "⏎")}' pending {rt.Gate.Pending().Count}");
                return pasted.ByProgram && payload.Contains("Quiz 2") && payload.Contains($"\"date\":\"{d2:yyyy-MM-dd}\"")
                       && question.Answer.Contains("第 12 周的网课") && question.Answer.Contains("建议提前准备电脑") && !question.Answer.Contains("已经帮你")
                       && rt.Gate.Pending().Count == 1;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        await Check("image round 3: a hosted vision tag is not offered or chosen; only exact copies of the outline examples are dropped", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "roles-r3-" + Guid.NewGuid().ToString("N")[..6]);
            var settings = Path.Combine(root, "state", "settings.json");
            try
            {
                SettingsStore.Save(settings, new AppSettings() with { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b" });
                var router = new ModelRouter();
                var local = new LocalModelService(router, settings, Path.Combine(root, "models"), (u, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"));
                var roles = new ModelRoleService(router, local, new CloudModelService(router, settings), settings);
                roles.OllamaList = (_, _) => Task.FromResult(new OllamaTags(true, ["qwen2.5:3b", "qwen3-vl:2b-instruct", "qwen3-vl:235b-cloud"]));
                roles.SpeechStatus = () => new SpeechInfo(true, "windows", "ok");
                var row = (await roles.SnapshotAsync(probe: true))[3];
                var chose = await roles.ChooseAsync(ModelRole.Vision, "ollama:qwen3-vl:235b-cloud");
                var saved = SettingsStore.Load(settings).VisionModel;
                var outline = DocLecture.ParseOutline("{\"summary\":\"讲义。\",\"sections\":[{\"page\":1,\"title\":\"中文术语（English Term）\"},{\"page\":2,\"title\":\"专业术语表（English Terms）\"},"
                                                      + "{\"page\":3,\"title\":\"中文术语(English Term)\"},{\"page\":4,\"title\":\"这一页讲什么的短标题\"}]}", 5);
                Console.WriteLine($"      options [{string.Join(", ", row.Options.Select(o => o.Key))}] state {row.State}; chose {chose.Ok} '{chose.Message}' saved '{saved}'; "
                                  + $"outline [{string.Join(" | ", outline?.Sections.Select(s => $"p{s.Page} {s.Title}") ?? [])}]");
                return row.Options.All(o => !o.Key.Contains("cloud")) && row.State == ModelState.Ready && !chose.Ok && string.IsNullOrEmpty(saved)
                       && outline is { Sections.Count: 1 } && outline.Sections[0].Page == 2;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });

        // 12-07, main session's CLI run with Ollama's address on a closed port: the vision row said NotInstalled (and could offer
        // a pull) because an Ollama that did not answer came back as an empty list, read as "running, nothing installed"
        await Check("model rows 12-07: an Ollama that does not answer gives no list (not running), and the old list call still gives an empty one", async () =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using var quick = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var none = await new CogniCustos.Adapters.OllamaModelProvider("http://127.0.0.1:9", "probe").TryListModelsAsync(quick.Token);
            var empty = await new CogniCustos.Adapters.OllamaModelProvider("http://127.0.0.1:9", "probe").ListModelsAsync(quick.Token);
            Console.WriteLine($"      closed port: list {(none is null ? "none" : none.Count.ToString())}, old list {empty.Count} names, {watch.Elapsed.TotalSeconds:0.0} s");
            return none is null && empty.Count == 0;
        });
    }
}
