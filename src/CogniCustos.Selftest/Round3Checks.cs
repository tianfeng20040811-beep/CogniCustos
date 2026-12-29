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
            return Task.FromResult(missed.Count == 0 && wrong.Count == 0 && stripped == "这是ABC123的Quiz 2。建议提前复习。");
        });

        await Check("image round 3: a pure add with a staged item is the staged sentence alone, no model call; a picture alone with more in it than its items still asks the model", async () =>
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
                // 12-29: hardly more than its item: the program tells it
                var alone = await rt.ChatReplyWithImageAsync("", await rt.ReadImageAsync(TinyPng));
                var plain = model.Users.Count;
                rt.Vision = new FakeVision(notice.Replace("14:00-16:00", "11:00-12:00") + "\n考试范围：第 1 到第 6 章。\n请带学生证。\n不能带计算器。");
                await rt.ChatReplyWithImageAsync("", await rt.ReadImageAsync(TinyPng));
                Console.WriteLine($"      '{reply.Answer}' calls {calls} model '{record.Model}'; picture alone '{alone.Answer.Replace("\n", " / ")}' calls {plain}, with more in it {model.Users.Count}");
                // design 22a: the picture's one item goes through the program's frame ("program:frame"; before "program:image");
                // G5: the title is the thing that happens, not the sentence ("ABC123 期中测验")
                return reply.ByProgram && reply.Answer.StartsWith("已放进待确认") && reply.Answer.Contains("ABC123 期中测验") && !reply.Answer.Contains("各位同学")
                       && calls == 0 && rt.Gate.Pending().Count >= 1 && item.Title == "ABC123 期中测验"
                       && record.Model.StartsWith("program:", StringComparison.Ordinal) && plain == 0 && alone.Answer.Contains("ABC123 期中测验") && alone.Answer.Contains("09:00") && model.Users.Count == 1;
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
                // 12-14 ruling: "now" fixed through the runtime's FrameClock. Counted from the real today, the second date crossed
                // into January in late December, and "1/2" then reads as 1 February (slash dates are day/month, 22a D3)
                var now = FixedToday.AddHours(9);
                var d1 = FixedToday.AddDays(8);
                var d2 = FixedToday.AddDays(11);
                var quizzes = $"Quiz 1: {Long(d1)}, 10:00-11:00am\nQuiz 2: {Long(d2)}, 10:00-11:00am";
                var sameDay = $"Quiz 2: {Long(d1)}, 10:00-11:00am, Room DK3\nTutorial 5: {Long(d1)}, 2-4pm, Room 108";
                var rt = CogniCustosRuntime.Create(folder);
                rt.FrameClock = () => now;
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
                rt2.FrameClock = () => now;
                rt2.ClassifyByModel = false;
                rt2.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"已为你添加12/18的日程。"}"""));
                rt2.Vision = new FakeVision($"ABC123 Announcements\nQuiz 2: {Long(d1)}, 10:00-11:00am, Room DK3\nGroup presentation: {Long(d2)}, 2-4pm, Room 108");
                var listed = await rt2.ChatReplyWithImageAsync("帮我把那个活动加进日历", await rt2.ReadImageAsync(TinyPng));   // 22a section 9 (d): see image review 12-07
                var follow = await rt2.ChatReplyAsync($"加 {d2:M/d} 那个");
                var followPayload = rt2.Gate.Pending().FirstOrDefault()?.Changes[0].Payload ?? "";
                var again = await rt2.ChatReplyAsync($"加 {d1:M/d} 那个");
                var afterAgain = rt2.Gate.Pending().Count;
                // 22a, M11: after a card the listing stays, so "加 d1 那个" puts that one in too; a bare "add it" the program
                // cannot read goes to the model, whose "已为你添加12/18的日程" goes (line A 12-10, logged)
                var thanks = await rt2.ChatReplyAsync("也帮我加上吧"); var afterThanks = rt2.Gate.Pending().Count;
                var text = ImageMessages.WhichOne(ImageEvents.Find(quizzes, FixedToday, "text").All, FixedToday, "text");
                Drop(folder2);
                static string Labels(ChatReply r) => string.Join(" | ", r.Actions?.Select(a => a.Label) ?? []);
                Console.WriteLine($"      second {second.Answer.Contains("Quiz 2")} {secondPayload.Contains($"\"date\":\"{d2:yyyy-MM-dd}\"")}; shared '{shared.Answer}' [{Labels(shared)}] pending {afterShared}; "
                                  + $"tutorial {tutorialPayload.Contains("\"start\":\"14:00\"")}; both '{both.Answer}' [{Labels(both)}] pending {afterBoth}; "
                                  + $"follow '{follow.Answer}' {followPayload.Contains("Group presentation")}; again by model {!again.ByProgram} pending {afterAgain}; thanks '{thanks.Answer}' pending {afterThanks}; text '{text.Replace("\n", "⏎")}'");
                return secondPayload.Contains($"\"date\":\"{d2:yyyy-MM-dd}\"") && secondPayload.Contains("Quiz 2")
                       // design 22a, P3: a shared word or a shared day is asked with T7 and one button per item (before: listed in words)
                       && shared.ByProgram && shared.Answer.Contains("要加哪条") && Labels(shared).Contains("Quiz 1") && Labels(shared).Contains("Quiz 2") && afterShared == 1
                       && tutorialPayload.Contains("Tutorial 5") && tutorialPayload.Contains("\"start\":\"14:00\"")
                       && both.ByProgram && both.Answer.Contains("要加哪条") && Labels(both).Contains("Tutorial 5") && Labels(both).Contains("Quiz 2") && afterBoth == 2
                       && listed.ByProgram && listed.Answer.Contains("要加哪条") && follow.ByProgram && follow.Answer.StartsWith("已放进待确认")
                       && followPayload.Contains("Group presentation") && followPayload.Contains($"\"date\":\"{d2:yyyy-MM-dd}\"")
                       && afterAgain == 2 && again.ByProgram && again.Answer.StartsWith("已放进待确认")
                       // user test 12-07: the model's "已为你添加12/18的日程" in plain chat goes; the program says nothing was written
                       // (12-27: both of them are there already, and the program says so)
                       && !thanks.Answer.Contains("已为你添加") && (thanks.Answer.Contains("什么都没有写入") || thanks.Answer.Contains("已经在待确认里")) && afterThanks == 2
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
                // 12-14 ruling: "now" fixed through the runtime's FrameClock. Counted from the real today, the second date crossed
                // into January in late December, and "1/2" then reads as 1 February (slash dates are day/month, 22a D3)
                var now = FixedToday.AddHours(9);
                var d1 = FixedToday.AddDays(8);
                var d2 = FixedToday.AddDays(11);
                var rt = CogniCustosRuntime.Create(folder);
                rt.FrameClock = () => now;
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

        // user test 12-07 (a): after a picture listing, a message that names no listed item goes to plain chat; there the model's
        // "已为你添加…" only got a note under it and stayed in the answer
        await Check("user test 12-07: plain chat with nothing staged loses the model's 'added' and keeps its other sentences and the note; a bare claim leaves the program's sentence", async () =>
        {
            var folder = Own("r3claim");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                rt.AddModel(new ScriptedChatProvider(
                    """{"action":"answer","text":"已为你添加12/18的日程。保存后，已添加的任务会显示在任务页。"}""",
                    """{"action":"answer","text":"好的，我已经帮你把复习安排在周四下午。"}""",
                    """{"action":"answer","text":"小组展示要准备讲稿和幻灯片。"}""",
                    // user test 12-07: the program's staging sentence copied from earlier turns, with a made-up time, nothing staged
                    """{"action":"answer","text":"已放进待确认：12月10日（周四）10:00–12:00「坐飞机去槟城国际机场」，地点：槟城国际机场。确认后才会写进日历。"}"""));
                var mixed = await rt.ChatReplyAsync("12/18 的小组展示要准备什么？");
                var bare = await rt.ChatReplyAsync("小组展示之前要复习什么？");
                var plain = await rt.ChatReplyAsync("小组展示要准备什么？");
                var copied = await rt.ChatReplyAsync("在大后天添加我要去坐飞机去槟城国际机场");
                string Show(ChatReply r) => $"'{r.Answer.Replace("\n", "⏎")}' [{string.Join(" | ", r.Notes)}]";
                Console.WriteLine($"      mixed {Show(mixed)}; bare {Show(bare)}; plain {Show(plain)}; copied {Show(copied)}; pending {rt.Gate.Pending().Count}");
                return !mixed.Answer.Contains("已为你添加") && mixed.Answer.Contains("保存后，已添加的任务会显示在任务页。")
                       && mixed.Notes.Any(n => n.Contains("什么都没有写入"))
                       && bare.Answer.StartsWith("这次没有生成新的提议") && !bare.Answer.Contains("帮你") && !bare.Notes.Any(n => n.Contains("什么都没有写入"))
                       && plain.Answer == "小组展示要准备讲稿和幻灯片。" && !plain.Notes.Any(n => n.Contains("什么都没有写入"))
                       && (copied.Answer.StartsWith("这次没有生成新的提议") || copied.Answer.StartsWith("这一轮没有改动日历和待确认"))   // 22a S6-3: T43 && !copied.Answer.Contains("已放进待确认") && !copied.Answer.Contains("10:00")
                       && rt.Gate.Pending().Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        // user test 12-07 (b): a past picture with a question staged nothing; the built-in 1.5B wrote "请确保你已经查看了日历上的安排"
        await Check("user test 12-07: a picture that stages nothing loses the model's sentences about the calendar; its other words and the program's reason stay", async () =>
        {
            var folder = Own("r3caltalk");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var past = DateTime.Today.AddDays(-11);
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"这节课要提前准备电脑和耳机。请确保你已经查看了日历上的安排。\n通知里写着“please add it to your calendar”。"}"""));
                rt.Vision = new FakeVision($"ABC123 Week 9 online class\n{Long(past)}, 5:30-7pm");
                var reply = await rt.ChatReplyWithImageAsync("帮我加进日历，要准备什么？", await rt.ReadImageAsync(TinyPng));
                Console.WriteLine($"      '{reply.Answer.Replace("\n", "⏎")}' pending {rt.Gate.Pending().Count}");
                // design 22a, P8 and X2: the passed item is asked about (T9) by the program, so no model sentence about the calendar
                // reaches the student; the question "要准备什么？" is not answered on this turn (待定 A｜22a)
                return reply.ByProgram && !reply.Answer.Contains("日历上的安排") && reply.Answer.Contains("已经过去了") && reply.Answer.Contains("还要加吗")
                       && rt.Gate.Pending().Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        // user test 12-07 (c): the model's "确认后才会写进日历。" stood above the program's sentence that ends the same way
        await Check("user test 12-07: a model's sentence the program's closing sentence already says is not said twice; other sentences stay", () =>
        {
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var p = new Proposal("p1", "x", "y", [new Change(PlannerTools.TargetScheduleAdd, "{\"date\":\"2026-12-18\",\"start\":\"14:00\",\"end\":\"16:00\",\"title\":\"Group presentation\"}")],
                    ProposalStatus.Pending, DateTimeOffset.Now);
                var twice = StagedTruth.Rewrite("确认后才会写进日历。", [p]);
                var kept = StagedTruth.Rewrite("记得带电脑。\n确认后才会写进日历。", [p]);
                var picture = StagedTruth.Append("好的。确认后才会写进日历。", StagedTruth.Sentence(DateTime.Today.AddDays(11), "14:00", "16:00", "Group presentation", false));
                int Count(string s) => System.Text.RegularExpressions.Regex.Matches(s, "确认后才会写进日历").Count;
                Console.WriteLine($"      twice '{twice.Replace("\n", "⏎")}'; kept '{kept.Replace("\n", "⏎")}'; picture '{picture.Replace("\n", "⏎")}'");
                return Task.FromResult(twice.StartsWith("已放进待确认：") && Count(twice) == 1
                                       && kept.StartsWith("记得带电脑。\n\n已放进待确认：") && Count(kept) == 1
                                       && picture.StartsWith("好的。\n\n已放进待确认：") && Count(picture) == 1);
            }
            finally
            {
                PromptLanguage.Set(was);
            }
        });

        // user test 12-07: "两个都要" after the listing went to the model, which said "我已经把这两个任务都添加到日历了" and staged nothing
        await Check("user test 12-07: '两个都要' after a picture's listing stages every listed item from the picture; '不都要' does not", async () =>
        {
            var folder = Own("r3both");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                // 12-14 ruling: "now" fixed through the runtime's FrameClock. Counted from the real today, the second date crossed
                // into January in late December, and "1/2" then reads as 1 February (slash dates are day/month, 22a D3)
                var now = FixedToday.AddHours(9);
                var d1 = FixedToday.AddDays(8);
                var d2 = FixedToday.AddDays(11);
                var rt = CogniCustosRuntime.Create(folder);
                rt.FrameClock = () => now;
                rt.ClassifyByModel = false;
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"好的，我已经把这两个任务都添加到日历了。请确认一下是否需要添加到日程。"}"""));
                rt.Vision = new FakeVision($"ABC123 Announcements\nQuiz 2: {Long(d1)}, 10:00-11:00am, Room DK3\nGroup presentation: {Long(d2)}, 2-4pm, Room 108");
                var listed = await rt.ChatReplyWithImageAsync("帮我把那个活动加进日历", await rt.ReadImageAsync(TinyPng));
                var both = await rt.ChatReplyAsync("两个都要");
                var payloads = rt.Gate.Pending().Select(p => p.Changes[0].Payload).ToList();
                // review 12-07 (#4): both already waiting: no "已放进待确认 2 条", each one named with why it was not put in again
                await rt.ChatReplyWithImageAsync("帮我把那个活动加进日历", await rt.ReadImageAsync(TinyPng));
                var again = await rt.ChatReplyAsync("两个都要");
                var afterAgain = rt.Gate.Pending().Count;
                await rt.ChatReplyWithImageAsync("帮我把那个活动加进日历", await rt.ReadImageAsync(TinyPng));
                var notBoth = await rt.ChatReplyAsync("不都要");
                var after = rt.Gate.Pending().Count;
                Console.WriteLine($"      both '{both.Answer.Replace("\n", "⏎")}' [{string.Join(" | ", payloads)}]; again '{again.Answer.Replace("\n", "⏎")}' pending {afterAgain}; not both '{notBoth.Answer.Replace("\n", "⏎")}' pending {after}");
                // design 22a, P3: the listing is T7 with a button per item and 「都加（2）」 (before: "都要就回复“都要”" in words);
                // typing "两个都要" still takes in both; X1: both already waiting puts neither in again
                return listed.Actions?.Any(a => a.Label.StartsWith("都加")) == true && both.ByProgram && both.Answer.Contains("已放进待确认")
                       && payloads.Count == 2
                       && payloads.Any(p => p.Contains("Quiz 2") && p.Contains($"\"date\":\"{d1:yyyy-MM-dd}\"") && p.Contains("\"start\":\"10:00\""))
                       && payloads.Any(p => p.Contains("Group presentation") && p.Contains($"\"date\":\"{d2:yyyy-MM-dd}\"") && p.Contains("\"start\":\"14:00\"") && p.Contains("Room 108"))
                       && again.ByProgram && !again.Answer.Contains("已放进待确认") && afterAgain == 2
                       && again.Answer.Contains("已经有")
                       // line F's ruling 3 (12-10, 22a P3): words that name no listed item get the same buttons again
                       // (before: handed to the model, !ByProgram); nothing is staged either way
                       && !notBoth.Answer.Contains("已经把这两个") && notBoth.Answer.Contains("要加哪条") && after == 2;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });
        // review 12-07 (#2): removing the model's "added" took real answers with it: a school's arrangement, a translation after
        // "已经帮你改成英文：", a description, quoted words, an English edit; and "好的！已为你添加…" left a lone "好的！"
        await Check("review 12-07: removing the model's 'added' keeps third-party, quoted, translation and descriptive sentences; a leftover '好的！' gives way to the note", async () =>
        {
            var was = PromptLanguage.Code;
            var pending = 0;
            // one runtime per question, so a question the program answers itself cannot shift the scripted answers
            async Task<ChatReply> Ask(string answer, string question)
            {
                var folder = Own("r3keep");
                try
                {
                    var rt = CogniCustosRuntime.Create(folder);
                    rt.ClassifyByModel = false;
                    rt.AddModel(new ScriptedChatProvider($$"""{"action":"answer","text":"{{answer}}"}"""));
                    var reply = await rt.ChatReplyAsync(question);
                    pending += rt.Gate.Pending().Count;
                    return reply;
                }
                finally
                {
                    Drop(folder);
                }
            }

            try
            {
                PromptLanguage.Set("zh");
                var school = await Ask("学校已经为你们安排了期末考试：12月20日 9:00–11:00。", "12月20日 9:00–11:00 的期末考试怎么复习？"); // not "when is it": the program answers that itself (F20)
                var english = await Ask("好的，已经帮你改成英文：I am a student.", "帮我把“我是学生”翻译成英文");
                var process = await Ask("创建成功后，进程会进入就绪状态。", "进程创建以后处于什么状态？");
                var quoted = await Ask("老师的通知里写着「已为你安排好座位」，到了直接坐。", "座位的事老师怎么说的？");
                var edit = await Ask("I've added a few linking words to it.", "Can you make this sentence flow better?");
                var filler = await Ask("好的！已为你添加12/18的日程。", "小组展示的事怎么样了？");
                // user test 12-07 (package 24b5471): what slipped through on 1.5B (no one named) and 3B ("已将…") with nothing staged
                var passive = await Ask("记得提醒你，大后天去槟城国际机场的行程已经添加到日程。", "记得提醒我");
                var held = await Ask("已将周五18号14:00-15:00的小组汇报添加到待确认列表。", "第二个");
                // and on 7B in a picture turn ("已记录…"), and "请查看日历" after a past picture
                var picture = StagedTruth.Strip("已记录第12周在线课程的信息。12月17日的课改到线上。");
                var calendar = StagedTruth.StripCalendarTalk("这门课在11月26日。请查看日历以获取详细信息。");
                (string Text, bool Own)[] units =
                [
                    ("好的，我已经帮你把复习安排在周四下午。", true), ("Sure, I've added the revision session to your calendar.", true),
                    ("提醒设好了！", true), ("好的，已为你添加。", true), ("已经帮你把周四的复习，挪到周五了。", true),
                    ("学校已经为你们安排了期末考试。", false), ("我们学校已经安排了期末考试。", false), ("我觉得不错，学校已经为你们安排了期末考试。", false),
                    ("创建成功后，进程会进入就绪状态。", false), ("好的，已经帮你改成英文：I am a student.", false),
                    ("I've added a few linking words to it.", false), ("> 已为你添加周四的日程。", false), ("通知写着“已为你安排好周四的座位”。", false),
                    ("记得提醒你，大后天（2026-12-27）去槟城国际机场的行程已经添加到日程。", true), ("已将周五18号14:00-15:00的小组汇报添加到待确认列表。", true),
                    ("已记录第12周在线课程的信息。", true), ("提醒已设置好了。", true), ("已添加到日历。", true), ("好的，已保存。", true), ("好的，已经记住了12月25日放假一天。", true), ("记住：先备份再删除。", false),
                    ("It has been added to your calendar.", true),
                    ("期末考试已经安排在12月20日上午9点。", false), ("原定的会议已经取消。", false), ("The exam has been scheduled for 20 December.", false),
                    ("你已经把它加到日历了吗？", false), ("这个安排已经过去了。", false),
                    ("保存后，已添加的任务会显示在任务页。", false), ("已保存的笔记在 AI 笔记页。", false),
                ];
                var wrong = units.Where(u => CogniCustosRuntime.OwnPlannerClaim(u.Text) != u.Own).Select(u => u.Text).ToList();
                string Show(ChatReply r) => $"'{r.Answer.Replace("\n", "⏎")}'";
                Console.WriteLine($"      school {Show(school)}; english {Show(english)}; process {Show(process)}; quoted {Show(quoted)}; edit {Show(edit)}; filler {Show(filler)}; passive {Show(passive)}; held {Show(held)}; picture '{picture}'; calendar '{calendar}'; wrong [{string.Join(" | ", wrong)}]");
                return school.Answer.StartsWith("学校已经为你们安排了期末考试：12月20日 9:00–11:00。")
                       && english.Answer.Contains("已经帮你改成英文：I am a student.")
                       && process.Answer.StartsWith("创建成功后，进程会进入就绪状态。")
                       && quoted.Answer.Contains("「已为你安排好座位」，到了直接坐。")
                       && edit.Answer.StartsWith("I've added a few linking words to it.")
                       && filler.Answer.StartsWith("这次没有生成新的提议") && !filler.Answer.Contains("好的") && !filler.Answer.Contains("12/18")
                       && passive.Answer.Length > 0 && !passive.Answer.Contains("已经添加到日程")
                       && held.Answer.Length > 0 && !held.Answer.Contains("添加到待确认列表")
                       && picture == "12月17日的课改到线上。" && calendar == "这门课在11月26日。"
                       && wrong.Count == 0 && pending == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
            }
        });

        // review 12-07 (#3, #5, #6): "都要" inside other words is not "take them all"; a school's calendar is not the student's
        // calendar; a heading line equal to a title is not a repeat
        await Check("review 12-07: only a bare 'all of them' takes every listed item; a school's Academic Calendar and 'ask the office to confirm' stay; a heading line stays", () =>
        {
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                string[] all = ["两个都要", "都加上吧", "没问题，都要", "全部加进日历", "两个都添加到日历", "这两个都加进去", "两个都要，谢谢", "both", "add them all", "Yes, both please",
                    "两个我都要", "我两个都想要", "这俩都帮我加一下", "都给我加上", "I want both", "I'd like both of them", "go ahead and add both",
                    "这些都加上", "都可以", "add them", "two of them", "两个",
                    // real window 12-24: four items were read, and these were asked "which one"
                    "里面的活动帮我都加进日历", "图里的都加", "把图里的安排都加进日历", "上面的事情都记到日历里", "把这张截图里的内容全部加进日历", "活动都要", "海报上的活动全加上吧",
                    "add all the events in the picture", "put everything in this screenshot on my calendar", "Can you add all the activities for me?", "add every one of them"];
                string[] notAll = ["12/15 和 12/20 的都要", "第一个和第三个都要", "all right, thanks", "ok that's all", "all good", "都记住了", "那天都排满了",
                    "把考试都加进日历", "上午的活动都加上", "里面的考试都要", "图里都写了什么", "add all the exams", "add all but one", "活动都取消了", "事情都办完了",
                    "全部都是网课吗", "提醒我明天把作业全部交了", "我都要考试了", "不都要", "都不要", "not both", "都排上午", "两点的都要", "第二个"];
                // the number said must be the number listed: after three items, "三个都要" is all of them and "两个都要" is not
                (string Text, int Listed, bool All)[] counted = [("三个都要", 3, true), ("3个都加上", 3, true), ("都要", 3, true), ("all three", 3, true),
                    ("两个都要", 3, false), ("both", 3, false), ("三个都要", 2, false)];
                var wrongAll = all.Where(m => !CogniCustosRuntime.AsksForAll(m)).Concat(notAll.Where(m => CogniCustosRuntime.AsksForAll(m)))
                    .Concat(counted.Where(c => CogniCustosRuntime.AsksForAll(c.Text, c.Listed) != c.All).Select(c => $"{c.Text}/{c.Listed}")).ToList();
                var school = StagedTruth.StripCalendarTalk("这是一张学校的 Academic Calendar（校历）截图。请确保你已经查看了日历上的安排。If unsure, ask your faculty office to confirm.");
                var english = StagedTruth.StripCalendarTalk("The class is online. Please check your calendar for it.");
                var heading = StagedTruth.Append("Group presentation\n记得带电脑。", StagedTruth.Sentence(DateTime.Today.AddDays(11), "14:00", "16:00", "Group presentation", false));
                Console.WriteLine($"      wrong [{string.Join(" | ", wrongAll)}]; school '{school}'; english '{english}'; heading '{heading.Replace("\n", "⏎")}'");
                return Task.FromResult(wrongAll.Count == 0
                                       && school == "这是一张学校的 Academic Calendar（校历）截图。If unsure, ask your faculty office to confirm."
                                       && english == "The class is online."
                                       && heading.StartsWith("Group presentation\n记得带电脑。\n\n已放进待确认："));
            }
            finally
            {
                PromptLanguage.Set(was);
            }
        });

        // pre-push review 12-07: explanations and translations stay and the claims that slipped through go; a school's
        // arrangement in a picture stays and a list number left alone goes; a date days away, a Chinese period word and a span
        // over midnight; "add all 3" and "每个都要" take every listed item
        await Check("pre-push review 12-07: claims go and explanations stay; picture dates, period words and midnight; more ways to say 'all'", async () =>
        {
            var was = PromptLanguage.Code;
            var pending = 0;
            async Task<ChatReply> Ask(string answer, string question)
            {
                var folder = Own("r3push");
                try
                {
                    var rt = CogniCustosRuntime.Create(folder);
                    rt.ClassifyByModel = false;
                    rt.AddModel(new ScriptedChatProvider($$"""{"action":"answer","text":"{{answer}}"}"""));
                    var reply = await rt.ChatReplyAsync(question);
                    pending += rt.Gate.Pending().Count;
                    return reply;
                }
                finally
                {
                    Drop(folder);
                }
            }

            try
            {
                PromptLanguage.Set("zh");
                // kept: a translation after "已经帮你改成英文：", and sentences that explain what a confirm does
                var english = await Ask("已经帮你改成英文：Group meeting on Monday at 10am.", "帮我把这句话翻译成英文");
                var after = await Ask("确认后，日程已添加到日历，你可以在日历页看到。", "点了确认以后会怎样？");
                var ifSet = await Ask("如果提醒已设置好了，你会在前一天收到通知。", "提醒什么时候会响？");
                var held = await Ask("已放进待确认的提议，需要你点确认才生效。", "待确认是什么意思？");
                // removed: 加进, a topic first, 安排上, a leading 搞定, 加入待确认
                var added = await Ask("好的，已经帮你加进日历了。", "小组展示的事怎么样了？");
                var topic = await Ask("ABC123测验已为你添加到日历。", "小组展示的事怎么样了？");
                var arranged = await Ask("周五的复习已经帮你安排上了。", "小组展示的事怎么样了？");
                var done = await Ask("搞定！已经帮你把它放进日历。", "小组展示的事怎么样了？");
                var putIn = await Ask("已把它加入待确认。", "小组展示的事怎么样了？");
                // a picture turn: the school's arrangement and a confirmed venue stay; the model's own arranging goes, and so does
                // the list number it leaves behind
                var notice = StagedTruth.Strip("这是一则考试通知：ABC123期末考试已经安排在12月20日上午9点，地点DK1，请带学生证和计算器。");
                var venue = StagedTruth.Strip("The venue has been confirmed as DK1.");
                var slot = StagedTruth.Strip("已安排在12月16日14:00。");
                var confirmed = StagedTruth.Strip("好的，已经为你确认了时间。");
                var list = StagedTruth.Strip("1. 时间：周五\n2. 我已经为你添加到日历。\n3. 地点：DK1");
                // picture dates: a later anchor does not push a date days away a year ahead; 晚上 and 下午 say pm; a span over
                // midnight ends at 23:59 and says so
                var today = new DateTime(2026, 12, 7);
                var revision = ImageEvents.Find("Revision class 14 December, 2pm-4pm\nFinal exam 20 January 2027, 9am-12pm", today);
                var evening = ImageEvents.Find("线代小测\n2026年12月18日 晚上8:00-9:00", today).First;
                var afternoon = ImageEvents.Find("ABC123 讲座\n2026年12月18日 下午2:00-4:00", today).First;
                var night = ImageEvents.Find("Hackathon session 18 December 2026 10pm-2am", today).First;
                // the listing's follow-up
                (string Text, int Listed, bool All)[] asks = [("add all 3", 3, true), ("所有的都加上", 3, true), ("每个都要", 3, true), ("add everything", 3, true),
                    ("三个都要", 3, true), ("都可以", 2, true), ("这些都加上", 2, true), ("两个都要", 3, false), ("第二个", 3, false),
                    ("第一个和第三个都要", 3, false), ("每个都不要", 3, false), ("all except the first", 3, false), ("都不用了", 2, false), ("add all 2", 3, false)];
                var wrongAll = asks.Where(a => CogniCustosRuntime.AsksForAll(a.Text, a.Listed) != a.All).Select(a => $"{a.Text}/{a.Listed}").ToList();
                string Show(ChatReply r) => $"'{r.Answer.Replace("\n", "⏎")}'";
                string Slot(ImageEventCandidate? c) => c is null ? "none" : $"{c.Date:yyyy-MM-dd} {c.Start}-{c.End} assumed {c.EndAssumed} unclear {c.AmPmUnclear}";
                Console.WriteLine($"      english {Show(english)}; after {Show(after)}; if {Show(ifSet)}; held {Show(held)}; added {Show(added)}; topic {Show(topic)}; "
                                  + $"arranged {Show(arranged)}; done {Show(done)}; put in {Show(putIn)}; notice '{notice}'; venue '{venue}'; slot '{slot}'; "
                                  + $"confirmed '{confirmed}'; list '{list.Replace("\n", "⏎")}'; revision {string.Join(",", revision.All.Select(c => c.Date.ToString("yyyy-MM-dd")))}; "
                                  + $"evening {Slot(evening)}; afternoon {Slot(afternoon)}; night {Slot(night)}; wrong all [{string.Join(" | ", wrongAll)}]");
                return english.Answer.Contains("Group meeting on Monday at 10am.")
                       && after.Answer.StartsWith("确认后，日程已添加到日历")
                       // 22a, section 9 (line F 12-10): a sentence that tells of a reminder the student will get goes, "如果" or not
                       && !ifSet.Answer.Contains("如果提醒已设置好了") && !ifSet.Answer.Contains("收到通知")
                       && held.Answer.StartsWith("已放进待确认的提议")
                       && !added.Answer.Contains("加进日历") && !topic.Answer.Contains("添加到日历") && !arranged.Answer.Contains("安排上了")
                       && !done.Answer.Contains("搞定") && !done.Answer.Contains("放进日历") && !putIn.Answer.Contains("加入待确认")
                       && notice == "这是一则考试通知：ABC123期末考试已经安排在12月20日上午9点，地点DK1，请带学生证和计算器。"
                       && venue == "The venue has been confirmed as DK1." && slot.Length == 0 && confirmed.Length == 0
                       && list == "1. 时间：周五\n3. 地点：DK1"
                       && revision.First?.Date == new DateTime(2026, 12, 14) && revision.All.Any(c => c.Date == new DateTime(2027, 1, 20))
                       && evening is { Start: "20:00", End: "21:00", AmPmUnclear: false }
                       && afternoon is { Start: "14:00", End: "16:00", AmPmUnclear: false }
                       && night is { Start: "22:00", End: "23:59", EndAssumed: true }
                       && wrongAll.Count == 0 && pending == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
            }
        });
    }
}
