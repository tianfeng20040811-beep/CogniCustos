using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 49, 5-2: Malay words for days and hours are read (R4), and the program's own sentences and dates come out in Malay (R2, R3, R5).</summary>
internal static partial class Program
{
    private static async Task MalayChecksAsync()
    {
        static string Own28(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop28(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        var saturday = new DateTime(2026, 11, 28);

        // R4 asks for one per word: every line below is one, and a wrong one is named
        await Check("malay: words for days become dates (today Saturday 2026-11-28)", () =>
        {
            string D(string words) => RelativeDates.TryResolve(words, saturday, out var d) ? d.ToString("yyyy-MM-dd") : "-";
            var cases = new (string Words, string Date)[]
            {
                ("esok", "2026-11-29"), ("lusa", "2026-11-30"), ("tulat", "2026-12-01"), ("semalam", "2026-11-27"), ("kelmarin", "2026-11-26"),
                ("hari ini", "2026-11-28"), ("pagi ini", "2026-11-28"), ("petang ini", "2026-11-28"), ("malam ini", "2026-11-28"),
                ("Isnin", "2026-11-30"), ("Selasa", "2026-12-01"), ("Rabu", "2026-12-02"), ("Khamis", "2026-12-03"), ("Jumaat", "2026-12-04"),
                ("Sabtu", "2026-11-28"), ("Ahad", "2026-11-29"), ("hari Jumaat", "2026-12-04"), ("sebelum Jumaat", "2026-12-04"),
                ("Jumaat ini", "2026-12-04"), ("Isnin depan", "2026-11-30"), ("Rabu minggu depan", "2026-12-02"), ("Rabu lepas", "2026-11-18"),
                ("setiap Isnin", "-"), ("minggu", "-"), ("ulang kaji", "-"),
            };
            var wrong = cases.Where(c => D(c.Words) != c.Date).Select(c => $"{c.Words} is {D(c.Words)}, want {c.Date}").ToList();
            var every = RelativeDates.FindAll("ulang kaji setiap Isnin dan setiap hari Khamis", saturday).Count;
            Console.WriteLine($"      wrong: {string.Join("; ", wrong.DefaultIfEmpty("none"))}; days read from two weekly ones: {every}");
            return Task.FromResult(wrong.Count == 0 && every == 0);
        });

        await Check("malay: written months, also the ones spelled unlike English", () =>
        {
            string D(string line) => string.Join(" ", ImageEvents.DatesIn(line, saturday).Select(d => d.Date.ToString("MM-dd")).Distinct());
            var months = new[] { "Januari", "Februari", "Mac", "April", "Mei", "Jun", "Julai", "Ogos", "September", "Oktober", "November", "Disember" };
            var wrong = months.Select((name, i) => (Line: $"Kuiz pada 14 {name}", Want: $"{i + 1:00}-14")).Where(c => D(c.Line) != c.Want)
                .Select(c => $"{c.Line} is {D(c.Line)}").ToList();
            var both = D("Isnin, 21 Disember 2026"); // the written day decides, not the weekday beside it
            Console.WriteLine($"      wrong: {string.Join("; ", wrong.DefaultIfEmpty("none"))}; with a weekday: {both}");
            return Task.FromResult(wrong.Count == 0 && both == "12-21");
        });

        await Check("malay: words for hours become HH:mm", () =>
        {
            string T(string words) => ImageEvents.TimeOf(words) is { } t ? t.Start : "-";
            var cases = new (string Words, string Clock)[]
            {
                ("pukul 3 petang", "15:00"), ("3 petang", "15:00"), ("jam 9 pagi", "09:00"), ("pukul 2.30 petang", "14:30"),
                ("pukul 12 tengah hari", "12:00"), ("pukul 8 malam", "20:00"), ("pukul 10 pagi hingga 12 tengah hari", "10:00"),
            };
            var wrong = cases.Where(c => T(c.Words) != c.Clock).Select(c => $"{c.Words} is {T(c.Words)}, want {c.Clock}").ToList();
            var left = IntentFrame.WithoutDatesAndTimes("Mesyuarat projek esok pukul 3 petang");
            Console.WriteLine($"      wrong: {string.Join("; ", wrong.DefaultIfEmpty("none"))}; left of a sentence: \"{left}\"");
            return Task.FromResult(wrong.Count == 0 && left == "Mesyuarat projek");
        });

        await Check("malay: the program's own sentences and days follow the interface or the question", () =>
        {
            var before = PromptLanguage.Malay ? "ms" : PromptLanguage.Code;
            try
            {
                var year = DateTime.Today.Year;
                string Card() => ChangeRenderer.Describe(new Change(PlannerTools.TargetScheduleAdd,
                    $"{{\"date\":\"{year}-12-21\",\"start\":\"15:00\",\"end\":\"16:00\",\"title\":\"SAD\"}}")).Line;
                PromptLanguage.Set("ms");
                var day = AnswerDates.Day(new DateTime(2026, 12, 21), saturday);
                var card = Card();
                var fixedOne = PromptLanguage.L("没有打开文件。", "No file is open.");
                var none = PromptLanguage.L("没有马来文的句子", "A sentence with no Malay form");
                var lines = new List<(string What, bool Ok)>
                {
                    ("day " + day, day == "Isnin, 21 Dis"),
                    ("card " + card, card.StartsWith("Entri kalendar ", StringComparison.Ordinal) && card.Contains("21 Dis 15:00–16:00 \"SAD\"")),
                    ("sentence " + fixedOne, fixedOne == "Tiada fail dibuka."),
                    ("without a Malay form " + none, none == "A sentence with no Malay form"),
                    ("code " + PromptLanguage.Code, PromptLanguage.Code == "en"),
                };
                PromptLanguage.Set("zh");
                using (PromptLanguage.AnswerIn("en", "Bila kuiz untuk kursus ini dan apa yang perlu saya baca?"))
                    lines.Add(("Malay question, Chinese screen: " + FrameMessages.T43(), FrameMessages.T43().StartsWith("Tiada apa-apa", StringComparison.Ordinal)));
                using (PromptLanguage.AnswerIn("en", "When is the quiz and what should I read?"))
                    lines.Add(("English question: " + FrameMessages.T43(), FrameMessages.T43().StartsWith("Nothing in your calendar", StringComparison.Ordinal)));
                PromptLanguage.Set("en");
                lines.Add(("English card " + Card(), Card().StartsWith("Calendar entry ", StringComparison.Ordinal)));
                foreach (var (what, ok) in lines) if (!ok) Console.WriteLine("      wrong: " + what);
                Console.WriteLine($"      {card}");
                return Task.FromResult(lines.All(l => l.Ok));
            }
            finally { PromptLanguage.Set(before); }
        });

        // a title keeps the words it was stored with; the window shows the program's own part in Malay, and reads one stored in Malay back
        await Check("malay: a stored title's own frame is shown in Malay, one stored in Malay is shown in the other languages, and the student's words stay", () =>
        {
            var before = PromptLanguage.Malay ? "ms" : PromptLanguage.Code;
            var wrong = new List<string>();
            void Is(string got, string want) { if (got != want) wrong.Add($"{got} != {want}"); }
            try
            {
                var titles = new[] { ("考试：Quiz 2（地点：DK1）", "Exam: Quiz 2 (place: DK1)", "Peperiksaan: Quiz 2 (tempat: DK1)"),
                    ("做：回复：Group list", "Work on: Reply: Group list", "Kerjakan: Balas: Group list"), ("Notice of Chapter 3", "Notice of Chapter 3", "Notice of Chapter 3") };
                var cards = new[] { ("完成任务 #5：Quiz 1", "Complete task #5: Quiz 1", "Siapkan tugas #5: Quiz 1"), ("修改日程：SAD", "Change: SAD", "Ubah: SAD") };
                foreach (var language in new[] { "zh", "en", "ms" })
                {
                    PromptLanguage.Set(language);
                    string In((string Zh, string En, string Ms) t) => language == "zh" ? t.Zh : language == "ms" ? t.Ms : t.En;
                    foreach (var t in titles) foreach (var stored in new[] { t.Item1, t.Item2, t.Item3 }) Is(StoredTitles.Show(stored), In(t));
                    foreach (var t in cards) foreach (var stored in new[] { t.Item1, t.Item2, t.Item3 }) Is(StoredTitles.ShowCard(stored), In(t));
                }

                Is(StoredTitles.Tag("重要通知") ?? "", "Notis penting");
                if (!StoredTitles.StoredFor("ulang kaji").Contains("复习：") || !StoredTitles.StoredFor("ulang kaji").Contains("Revise:")) wrong.Add("search: " + string.Join("|", StoredTitles.StoredFor("ulang kaji")));
            }
            finally { PromptLanguage.Set(before); }
            Console.WriteLine("      wrong: " + (wrong.Count == 0 ? "none" : string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        // R9: nothing is written again by itself; asked for, one summary changes, and a bad reply leaves the old one
        await Check("malay: a kept mail summary stays after the language changes and is written again only when asked", async () =>
        {
            var before = PromptLanguage.Malay ? "ms" : PromptLanguage.Code;
            var own = Own28("r9");
            try
            {
                PromptLanguage.Set("en");
                var rt = CogniCustosRuntime.Create(own);
                rt.AddImportantSender("@abc-uni.example");
                await rt.Poller.RunSourcesAsync([new MadeUpMail([Listed28("r9-1", "ABC123 groups", "Form your groups by Friday.", DateTime.Today.AddDays(-1))])], DateTime.Today);
                var model = new RewriteModel();
                rt.AddModel(model);
                model.Reply = "Form a group by Friday.";
                await rt.DigestImportantMailAsync();
                var first = rt.Mail.ByKey("r9-1");
                PromptLanguage.Set("ms");
                await rt.DigestImportantMailAsync();
                var left = rt.Mail.ByKey("r9-1");
                model.Reply = "";
                var failed = await rt.RewriteMailSummaryAsync("r9-1");
                var kept = rt.Mail.ByKey("r9-1");
                model.Reply = "Bentuk kumpulan anda sebelum Jumaat.";
                var done = await rt.RewriteMailSummaryAsync("r9-1");
                var now = rt.Mail.ByKey("r9-1");
                var gone = await rt.RewriteMailSummaryAsync("no such mail");
                Console.WriteLine($"      first '{first?.Summary}' {first?.SummaryLang}; after the change '{left?.Summary}'; failed {failed} '{kept?.Summary}'; done {done} '{now?.Summary}' {now?.SummaryLang}; gone {gone}");
                return first is { Summary: "Form a group by Friday.", SummaryLang: "en" } && left?.Summary == first.Summary && !failed && kept?.Summary == first.Summary
                       && done && now is { Summary: "Bentuk kumpulan anda sebelum Jumaat.", SummaryLang: "ms" } && !gone
                       && model.LastSystem.Contains("Malay", StringComparison.Ordinal) && !model.LastSystem.Contains("English", StringComparison.Ordinal);
            }
            finally
            {
                PromptLanguage.Set(before);
                Drop28(own);
            }
        });
    }

    /// <summary>Design 49, 5-2 (3): the English prompts are used, and the line that names the answer's language says Malay.</summary>
    private static async Task ReaderInMalayAsync()
    {
        await Check("malay: the reader's actions, maps, points and translations are asked for in Malay", async () =>
        {
            var before = PromptLanguage.Malay ? "ms" : PromptLanguage.Code;
            const string En = "A stack is a last-in, first-out structure. The push adds an item to the top of it.";
            const string Ms = "Tindanan ialah struktur data yang masuk akhir dan keluar dahulu untuk pelajar ini.";
            const string Zh = "栈是后进先出的数据结构，压栈把元素放到最上面。";
            var auto = new ReadingPrefs(ReadingPrefs.Auto, ReadingPrefs.Standard, true);
            string? Last(string id, string region, string form = ReaderActionCatalog.FormText, string? custom = null, ReadingPrefs? prefs = null, string? map = null) =>
                DocLecture.BuildActionPrompt(new DocActionRequest("a.pdf", 1, "", region, id, custom, form, prefs ?? auto, map), region, "")?.LastLine;
            try
            {
                PromptLanguage.Set("ms");
                var bad = new List<string>();
                void Want(string what, string? got, string has, string? hasNot = null)
                {
                    if (got is null || !got.Contains(has, StringComparison.Ordinal) || hasNot is not null && got.Contains(hasNot, StringComparison.Ordinal)) bad.Add($"{what}: {got}");
                }

                Want("explain", Last("explain", En), "Malay", "English");
                Want("explain, reading language English", Last("explain", En, prefs: auto with { Language = ReadingPrefs.English }), "English", "Malay");
                Want("translate an English box", Last("translate", En), "Malay", "English");
                Want("translate a Chinese box", Last("translate", Zh), "Malay", "English");
                Want("translate a Malay box", Last("translate", Ms), "English", "Malay");
                Want("map", Last(ReaderActionCatalog.MindMap, En, ReaderActionCatalog.FormMap), "Malay", "English");
                Want("map, Malay chosen", Last(ReaderActionCatalog.MindMap, En, ReaderActionCatalog.FormMap, map: ReadingPrefs.Malay), "Malay", "English");
                Want("map, English chosen", Last(ReaderActionCatalog.MindMap, En, ReaderActionCatalog.FormMap, map: ReadingPrefs.English), "English", "Malay");
                Want("own instruction in Malay", Last("c-1", En, custom: "Terangkan apa yang penting untuk saya"), "Malay", "English");
                Want("own instruction in English", Last("c-1", En, custom: "Explain what the point of this is"), "English", "Malay");
                Want("own instruction in Chinese", Last("c-1", En, custom: "讲讲这段的重点"), "简体中文");

                // typed: "translate" alone goes into Malay, a Malay passage into English
                Want("terjemahkan, English box", AnswerLanguage.Target("Tolong terjemahkan petikan ini", En)?.Name, "Malay");
                Want("terjemahkan, Malay box", AnswerLanguage.Target("Tolong terjemahkan petikan ini", Ms)?.Name, "English");
                Want("Translate this, English box", AnswerLanguage.Target("Translate this", En)?.Name, "Malay");
                Want("named language", AnswerLanguage.Target("Terjemahkan petikan ini ke bahasa Inggeris", Ms)?.Name, "Inggeris");

                // a Malay answer passes, a Chinese one is asked for once more and Malay is named
                async Task<(int Calls, string Last, string Text)> Run(bool typed, params string[] replies)
                {
                    var model = new RepliesModel(replies);
                    var router = new ModelRouter();
                    router.Add(model);
                    var lecture = new DocLecture(router);
                    var text = typed
                        ? (await lecture.AskCheckedAsync(new DocQuestion("a.pdf", 1, En, En, "", true), null)).Text
                        : (await lecture.RunActionAsync(new DocActionRequest("a.pdf", 1, "", En, "explain", null, ReaderActionCatalog.FormText, auto))).Text;
                    return (model.Users.Count, model.Users[^1], text);
                }

                foreach (var typed in new[] { false, true })
                {
                    var good = await Run(typed, Ms);
                    var again = await Run(typed, "这是一个栈，它是后进先出的结构。", Ms);
                    if (good.Calls != 1 || good.Text != Ms || !good.Last.Contains("Malay", StringComparison.Ordinal)) bad.Add($"a Malay answer (typed {typed}): {good.Calls} calls, '{good.Text}'");
                    if (again.Calls != 2 || again.Text != Ms || !again.Last.Contains("answer in Malay", StringComparison.Ordinal)) bad.Add($"a Chinese answer (typed {typed}): {again.Calls} calls, '{again.Last[^150..]}'");
                }

                PromptLanguage.Set("en");
                Want("explain in the English interface", Last("explain", En), "English", "Malay");
                Want("translate in the English interface", Last("translate", En), "简体中文");
                foreach (var b in bad) Console.WriteLine("      " + b);
                return bad.Count == 0;
            }
            finally
            {
                PromptLanguage.Set(before);
            }
        });
    }

    private sealed class RewriteModel : IModelProvider
    {
        public string Reply { get; set; } = "";
        public string LastSystem { get; private set; } = "";
        public string Id => "builtin:rewrite-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            LastSystem = system;
            return Task.FromResult(system.Contains("one digit", StringComparison.Ordinal) ? "4" : Reply);
        }
    }
}
