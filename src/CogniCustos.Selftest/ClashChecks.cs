using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Testing;

namespace CogniCustos.Selftest;

/// <summary>C19, design 31 part A (R1–R7, R12): which timed entries overlap a time, and the sentences that say so.</summary>
internal static partial class Program
{
    private static readonly DateOnly ClashDay = new(2026, 12, 16);

    /// <summary>A model on this computer that answers the planner's way and counts every call (R12: the overlap asks it nothing more).</summary>
    private sealed class ClashModel : IConstrainedModelProvider
    {
        public int Calls;
        public string Id => "builtin:clash-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult("""{"action":"answer","text":"好的。"}""");
        }

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(CalendarCases.FrameJson("chat"));
        }
    }

    private static IReadOnlyList<CalendarItem> ClashItems(IEnumerable<TaskItem> tasks, params ScheduleBlock[] blocks) =>
        CalendarItems.Build(tasks, blocks, ClashDay, ClashDay);

    private static ScheduleBlock ClashBlock(int id, string start, string end, string title = "ABC123 Lecture", int? task = null) =>
        new(id, "2026-12-16", start, end, title, task);

    private static Proposal ClashAdd(string id, string start, string end, string title) =>
        new(id, "made up", "", [new Change(PlannerTools.TargetScheduleAdd, $$"""{"date":"2026-12-16","start":"{{start}}","end":"{{end}}","title":"{{title}}"}""")],
            ProposalStatus.Pending, DateTimeOffset.Now);

    private static IReadOnlyList<WaitingItem> ClashWaiting(params Proposal[] proposals) => CalendarWaiting.Items(proposals, ClashDay, ClashDay);

    private static TimeOnly ClashAt(string hhmm) => TimeOnly.ParseExact(hhmm, "HH:mm", CultureInfo.InvariantCulture);

    private static string ClashShow(IReadOnlyList<ClashHit> hits) =>
        "[" + string.Join("; ", hits.Select(h => $"{h.Ref} '{h.Title}' {ScheduleClash.Time(h)}{(h.Waiting ? " waiting" : "")}")) + "]";

    private static string ClashRefs(IReadOnlyList<ClashHit> hits) => string.Join(",", hits.Select(h => h.Ref));

    private static async Task ClashChecks()
    {
        await Check("schedule clash (31 R3): end to start is no overlap, one shared minute is", () =>
        {
            var touching = ScheduleClash.Find(ClashDay, ClashAt("10:00"), ClashAt("11:00"), ClashItems([], ClashBlock(1, "11:00", "12:00")), []);
            var oneMinute = ScheduleClash.Find(ClashDay, ClashAt("10:00"), ClashAt("11:00"), ClashItems([], ClashBlock(2, "10:59", "12:00")), []);
            var after = ScheduleClash.Find(ClashDay, ClashAt("12:00"), ClashAt("13:00"), ClashItems([], ClashBlock(1, "11:00", "12:00")), []);
            var otherDay = ScheduleClash.Find(ClashDay.AddDays(1), ClashAt("10:00"), ClashAt("11:00"), ClashItems([], ClashBlock(2, "10:59", "12:00")), []);
            Console.WriteLine($"      touching {ClashShow(touching)}, one minute {ClashShow(oneMinute)}, after {ClashShow(after)}, other day {ClashShow(otherDay)}");
            return Task.FromResult(touching.Count == 0 && oneMinute is [{ Ref: "entry:2", Waiting: false }] && ScheduleClash.Time(oneMinute[0]) == "10:59–12:00"
                                   && after.Count == 0 && otherDay.Count == 0);
        });

        await Check("schedule clash (31 R2): all-day entries, unreadable clock times and deadlines with or without a time do not count", () =>
        {
            TaskItem[] tasks = [new(7, "ABC123 Quiz", "2026-12-16 10:30", false), new(8, "XYZ110 Essay", "2026-12-16", false)];
            var items = ClashItems(tasks, ClashBlock(1, "", "", "Open day"), ClashBlock(2, "abc", "def", "Club"));
            var kinds = string.Join(",", items.Select(i => $"{i.Kind}/{i.Clock}"));
            var hits = ScheduleClash.Find(ClashDay, ClashAt("10:00"), ClashAt("11:00"), items, []);
            Console.WriteLine($"      inputs {kinds}; hits {ClashShow(hits)}");
            // the inputs really are one all-day entry, one unreadable one and two deadlines, one of them at 10:30
            var shaped = items.Count == 4 && items.Count(i => i.Kind == CalendarItem.Deadline) == 2
                         && items.Any(i => i is { Kind: CalendarItem.Entry, Clock: CalendarItem.AllDay })
                         && items.Any(i => i is { Kind: CalendarItem.Entry, Clock: CalendarItem.Unclear })
                         && items.Any(i => i is { Kind: CalendarItem.Deadline, Clock: CalendarItem.Timed });
            return Task.FromResult(shaped && hits.Count == 0);
        });

        await Check("schedule clash (31 R4): a start alone is one minute, and 23:59 does not run past midnight", () =>
        {
            var items = ClashItems([], ClashBlock(1, "10:30", "", "Office hour"), ClashBlock(2, "23:59", "", "Night note"));
            var inside = ScheduleClash.Find(ClashDay, ClashAt("10:00"), ClashAt("11:00"), items, []);
            var past = ScheduleClash.Find(ClashDay, ClashAt("10:31"), ClashAt("11:00"), items, []);
            var lateRange = ScheduleClash.Find(ClashDay, ClashAt("23:00"), ClashAt("23:59"), items, []);
            var lateStart = ScheduleClash.Find(ClashDay, ClashAt("23:59"), null, items, []);
            var noStart = ScheduleClash.Find(ClashDay, null, ClashAt("11:00"), items, []);
            Console.WriteLine($"      10:00–11:00 {ClashShow(inside)}, 10:31–11:00 {ClashShow(past)}, 23:00–23:59 {ClashShow(lateRange)}, 23:59 alone {ClashShow(lateStart)}, no start {ClashShow(noStart)}");
            return Task.FromResult(inside is [{ Ref: "entry:1", End: null }] && ScheduleClash.Time(inside[0]) == "10:30" && past.Count == 0
                                   && lateRange.Count == 0 && lateStart is [{ Ref: "entry:2" }] && noStart.Count == 0);
        });

        await Check("schedule clash (31 R2, R5): an entry paired with its task counts once; the entry being changed is not counted", () =>
        {
            var paired = ClashItems([new TaskItem(7, "ABC123 Test 1", "2026-12-16 15:00", false)], ClashBlock(1, "14:00", "15:00", "ABC123 Test 1"));
            var once = ScheduleClash.Find(ClashDay, ClashAt("14:30"), ClashAt("15:30"), paired, []);
            var items = ClashItems([], ClashBlock(1, "14:00", "15:30"), ClashBlock(2, "15:00", "16:00", "XYZ110 Lab"));
            var others = ScheduleClash.Find(ClashDay, ClashAt("14:00"), ClashAt("15:30"), items, [], "entry:1");
            var none = ScheduleClash.Find(ClashDay, ClashAt("14:00"), ClashAt("15:00"), items, [], "entry:1");
            Console.WriteLine($"      paired {ClashShow(once)}, itself left out {ClashShow(others)}, only itself {ClashShow(none)}");
            return Task.FromResult(once is [{ Ref: "entry:1" }] && others is [{ Ref: "entry:2" }] && none.Count == 0);
        });

        await Check("schedule clash (31 R1, R4): two waiting entries see each other, a waiting task does not count, an end not after the start is one minute", () =>
        {
            var task = new Proposal("p-c", "made up", "", [new Change(BuiltinTools.TargetTasksAdd, """{"title":"XYZ110 Essay","due":"2026-12-16 15:00"}""")],
                ProposalStatus.Pending, DateTimeOffset.Now);
            var waiting = ClashWaiting(ClashAdd("p-a", "14:00", "16:00", "Group study"), ClashAdd("p-b", "15:00", "16:00", "ABC123 Review"), task,
                ClashAdd("p-d", "15:30", "15:30", "Call"));
            var forA = ScheduleClash.Find(ClashDay, ClashAt("14:00"), ClashAt("16:00"), [], waiting, "waiting:p-a");
            var forB = ScheduleClash.Find(ClashDay, ClashAt("15:00"), ClashAt("16:00"), [], waiting, "waiting:p-b");
            var forD = ScheduleClash.Find(ClashDay, ClashAt("15:30"), ClashAt("15:30"), [], waiting, "waiting:p-d");
            Console.WriteLine($"      waiting {waiting.Count}; for a {ClashShow(forA)}; for b {ClashShow(forB)}; for d {ClashShow(forD)}");
            return Task.FromResult(waiting.Any(w => w.Kind == "task")
                                   && ClashRefs(forA) == "waiting:p-b,waiting:p-d" && forA.All(h => h.Waiting) && ScheduleClash.Time(forA[1]) == "15:30"
                                   && ClashRefs(forB) == "waiting:p-a,waiting:p-d" && ClashRefs(forD) == "waiting:p-a,waiting:p-b");
        });

        await Check("schedule clash (31 R6, R8): the calendar's first, then the waiting ones, each by start, title and ref; past two, one more sentence", () =>
        {
            var items = ClashItems([], ClashBlock(3, "10:00", "11:00", "B talk"), ClashBlock(4, "09:30", "10:30", "A walk"), ClashBlock(5, "10:00", "11:00", "A talk"));
            var waiting = ClashWaiting(ClashAdd("p-e", "09:00", "10:15", "Early"));
            var hits = ScheduleClash.Find(ClashDay, ClashAt("10:00"), ClashAt("10:20"), items, waiting);
            using var zh = PromptLanguage.AnswerIn("zh");
            var lines = ScheduleClash.Lines(hits);
            var three = ScheduleClash.Lines(hits.Take(3).ToList());
            Console.WriteLine($"      {ClashShow(hits)}; lines {string.Join(" | ", lines)}");
            return Task.FromResult(ClashRefs(hits) == "entry:4,entry:5,entry:3,waiting:p-e"
                                   && lines.Count == 3 && lines[2] == "另有 2 条。" && three.Count == 3 && three[2] == "另有 1 条。"
                                   && ScheduleClash.Lines([]).Count == 0);
        });

        await Check("schedule clash (31 R6, R7, section 4): the title loses its place, the time reads 14:00–15:30, the words match the interface's in both languages", () =>
        {
            var items = ClashItems([], ClashBlock(1, "14:00", "15:30", "ABC123 Lecture（地点：DK A）"), ClashBlock(2, "14:30", "15:00", "XYZ110 Lab (place: Room 2)"),
                ClashBlock(6, "15:00", "15:10", " "));
            var waiting = ClashWaiting(ClashAdd("p-a", "14:00", "16:00", "Group study"));
            var hits = ScheduleClash.Find(ClashDay, ClashAt("14:00"), ClashAt("16:00"), items, waiting);
            string[] zh, en;
            using (PromptLanguage.AnswerIn("zh")) zh = hits.Select(ScheduleClash.Line).Append(ScheduleClash.More(3)).ToArray();
            using (PromptLanguage.AnswerIn("en")) en = hits.Select(ScheduleClash.Line).Append(ScheduleClash.More(3)).ToArray();
            Console.WriteLine($"      zh {string.Join(" ", zh)}");
            Console.WriteLine($"      en {string.Join(" ", en)}");
            return Task.FromResult(zh.SequenceEqual([
                                       "和「ABC123 Lecture」（14:00–15:30）时间重叠。", "和「XYZ110 Lab」（14:30–15:00）时间重叠。", "和「（没有标题）」（15:00–15:10）时间重叠。",
                                       "和待确认里的「Group study」（14:00–16:00）时间重叠。", "另有 3 条。"])
                                   && en.SequenceEqual([
                                       "Overlaps with \"ABC123 Lecture\" (14:00–15:30).", "Overlaps with \"XYZ110 Lab\" (14:30–15:00).",
                                       "Overlaps with \"(untitled)\" (15:00–15:10).",
                                       "Overlaps with \"Group study\" (14:00–16:00), which is still waiting to be confirmed.", "And 3 more."]));
        });

        await Check("schedule clash (31 R8, R9): each waiting entry with a start gets its own hits, never itself; a waiting task or an entry without a start gets none; the calendar is read for one span of days", () =>
        {
            Proposal On(string id, string date, string start, string end, string title) =>
                new(id, "made up", "", [new Change(PlannerTools.TargetScheduleAdd, $$"""{"date":"{{date}}","start":"{{start}}","end":"{{end}}","title":"{{title}}"}""")],
                    ProposalStatus.Pending, DateTimeOffset.Now);
            var task = new Proposal("p-c", "made up", "", [new Change(BuiltinTools.TargetTasksAdd, """{"title":"XYZ110 Essay","due":"2026-12-16 15:00"}""")],
                ProposalStatus.Pending, DateTimeOffset.Now);
            var all = CalendarWaiting.Items([On("p-a", "2026-12-16", "14:00", "16:00", "Group study"), On("p-b", "2026-12-17", "09:00", "", "Morning run"), task,
                On("p-f", "2026-12-16", "", "", "Open day")], DateOnly.MinValue, DateOnly.MaxValue);
            ScheduleBlock[] blocks = [new(1, "2026-12-16", "14:00", "15:30", "ABC123 Lecture（地点：DK A）", null), new(2, "2026-12-17", "09:00", "10:00", "XYZ110 Lab", null)];
            var days = ScheduleClash.Days(all);
            var hits = ScheduleClash.ForWaiting(all, all, [], blocks);
            var onlyA = ScheduleClash.ForWaiting(all.Where(w => w.ProposalId == "p-a"), all, [], blocks);
            var none = ScheduleClash.Days(all.Where(w => w.ProposalId is "p-c" or "p-f"));
            Console.WriteLine($"      waiting {all.Count}, days {days}; " + string.Join("; ", hits.Select(h => $"{h.Key} {ClashShow(h.Value)}")) + $"; only a: {string.Join(",", onlyA.Keys)}; task and no start: {(none is null ? "null" : none.ToString())}");
            return Task.FromResult(all.Count == 4 && days == (new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 17))
                                   && hits.Count == 2 && ClashRefs(hits["p-a"]) == "entry:1" && hits["p-a"][0].Title == "ABC123 Lecture"
                                   && ClashRefs(hits["p-b"]) == "entry:2" && string.Join(",", onlyA.Keys) == "p-a" && none is null);
        });

        await Check("schedule clash (31 R13): each timed entry and each waiting entry with a start gets what it overlaps on its own day, never itself; deadlines, all-day entries, waiting tasks and another day's entries get nothing", () =>
        {
            var next = ClashDay.AddDays(1);
            TaskItem[] tasks = [new(7, "ABC123 Quiz", "2026-12-16 14:30", false), new(8, "XYZ110 Essay", "2026-12-16", false)];
            ScheduleBlock[] blocks = [ClashBlock(1, "14:00", "15:30"), ClashBlock(2, "15:00", "16:00", "XYZ110 Lab"), ClashBlock(3, "17:00", "18:00", "Club"),
                ClashBlock(4, "", "", "Open day"), new(5, "2026-12-17", "14:00", "15:00", "ABC123 Lecture", null)];
            var items = CalendarItems.Build(tasks, blocks, ClashDay, next);
            var report = new Proposal("p-c", "made up", "", [new Change(BuiltinTools.TargetTasksAdd, """{"title":"XYZ110 Report","due":"2026-12-16 15:00"}""")],
                ProposalStatus.Pending, DateTimeOffset.Now);
            var waiting = CalendarWaiting.Items([ClashAdd("p-a", "15:45", "17:15", "Group study"), report], ClashDay, next);
            var marks = ScheduleClash.ForDays(items, waiting);
            var shown = string.Join("; ", marks.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => $"{m.Key}={ClashRefs(m.Value)}"));
            Console.WriteLine($"      items {items.Count}, waiting {waiting.Count}: {shown}");
            // the ones left out have to be there for that to mean something
            var present = items.Count(i => i.Kind == CalendarItem.Deadline) == 2 && items.Any(i => i.Ref == "entry:4" && i.Clock == CalendarItem.AllDay)
                          && items.Any(i => i.Ref == "entry:5" && i.Day == next) && waiting.Any(w => w.ProposalId == "p-c" && w.Kind == "task" && w.Start is not null);
            return Task.FromResult(present && shown == "entry:1=entry:2; entry:2=entry:1,waiting:p-a; entry:3=waiting:p-a; waiting:p-a=entry:2,entry:3");
        });

        await Check("schedule clash (31 R12, ruling 2): one change staged carries its card's words; several carry one sentence; nothing overlapping, no line", () =>
        {
            var items = ClashItems([], ClashBlock(1, "14:00", "15:30"), ClashBlock(2, "14:30", "15:00", "XYZ110 Lab"), ClashBlock(3, "14:45", "16:00", "Club"));
            var one = ScheduleClash.Find(ClashDay, ClashAt("14:00"), ClashAt("14:20"), items, []);
            var three = ScheduleClash.Find(ClashDay, ClashAt("14:00"), ClashAt("16:00"), items, []);
            string? zhOne, zhThree, zhSeveral, enThree, enSeveral, none, noneSeveral;
            using (PromptLanguage.AnswerIn("zh"))
            {
                zhOne = ScheduleClash.ReplyLine([one]);
                zhThree = ScheduleClash.ReplyLine([three]);
                zhSeveral = ScheduleClash.ReplyLine([one, [], three]);
                none = ScheduleClash.ReplyLine([[]]);
                noneSeveral = ScheduleClash.ReplyLine([[], []]);
            }

            using (PromptLanguage.AnswerIn("en"))
            {
                enThree = ScheduleClash.ReplyLine([three]);
                enSeveral = ScheduleClash.ReplyLine([one, three]);
            }

            Console.WriteLine($"      zh one {zhOne} | zh three {zhThree} | zh several {zhSeveral} | en three {enThree} | en several {enSeveral} | none {none ?? "null"}, {noneSeveral ?? "null"}");
            return Task.FromResult(zhOne == "和「ABC123 Lecture」（14:00–15:30）时间重叠。"
                                   && zhThree == "和「ABC123 Lecture」（14:00–15:30）时间重叠。和「XYZ110 Lab」（14:30–15:00）时间重叠。另有 1 条。"
                                   && zhSeveral == "其中 2 条和别的安排时间重叠，卡片上写了是哪一条。"
                                   && enThree == "Overlaps with \"ABC123 Lecture\" (14:00–15:30). Overlaps with \"XYZ110 Lab\" (14:30–15:00). And 1 more."
                                   && enSeveral == "Time overlaps were found for 2 of them; each card says which."
                                   && none is null && noneSeveral is null);
        });

        await Check("schedule clash (31 R12, ruling 2): a picture turn that stages an overlapping card carries the line in its own field, not in the answer; the model is asked as often as without the overlap", async () =>
        {
            const string notice = "ABC123 Lab\nThursday, 17 December 2026, 2:00pm-4:00pm\nLab 3";
            async Task<(ChatReply Reply, int Calls)> Picture(bool withEntry)
            {
                var own = Path.Combine(AppContext.BaseDirectory, "clash-" + Guid.NewGuid().ToString("N")[..6]);
                try
                {
                    var rt = CogniCustosRuntime.Create(own);
                    var model = new ClashModel();
                    rt.AddModel(model);
                    rt.FrameClock = () => CalendarCases.DefaultToday;
                    if (withEntry) await rt.Schedule.AddAsync("2026-12-17", "15:00", "17:00", "XYZ110 讲座", null);
                    rt.Vision = new FakeVision(notice);
                    var reply = await rt.ChatReplyWithImageAsync("帮我加进日历", await rt.ReadImageAsync(TinyPng));
                    return (reply, model.Calls);
                }
                finally
                {
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
                }
            }

            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var (plain, plainCalls) = await Picture(false);
                var (clash, clashCalls) = await Picture(true);
                Console.WriteLine($"      without: line {plain.ClashLine ?? "null"}, calls {plainCalls}; with: line {clash.ClashLine ?? "null"}, calls {clashCalls}");
                Console.WriteLine($"      answer: {clash.Answer.Replace("\n", " / ")}");
                return plain.ClashLine is null && clash.ClashLine == "和「XYZ110 讲座」（15:00–17:00）时间重叠。" && !clash.Answer.Contains("时间重叠")
                       && clashCalls == plainCalls;
            }
            finally { PromptLanguage.Set(was); }
        });

        await Check("schedule clash (31 R12, ruling 2): a planner turn that stages an overlapping card keeps the line after its answer in the conversation memory, so the next turn's prompt has it", async () =>
        {
            async Task<(ChatReply Reply, string Last, string NextPrompt)> Planner(bool withEntry)
            {
                var own = Path.Combine(AppContext.BaseDirectory, "clashmem-" + Guid.NewGuid().ToString("N")[..6]);
                try
                {
                    var rt = CogniCustosRuntime.Create(own);
                    rt.ClassifyByModel = false; // the planner's own way: the intent frame is not under test here
                    var model = new ScriptedChatProvider(
                        """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-02","start":"15:00","end":"16:00","title":"测验"}}""",
                        """{"action":"answer","text":"放进待确认了。"}""", """{"action":"answer","text":"好"}""");
                    rt.AddModel(model);
                    if (withEntry) await rt.Schedule.AddAsync("2027-03-02", "15:30", "16:30", "XYZ110 讲座", null);
                    var reply = await rt.ChatReplyAsync("帮我安排 3 月 2 日下午三点到四点的测验");
                    var last = rt.LastRememberedAnswerForTests();
                    await rt.ChatReplyAsync("那天还有别的吗");
                    return (reply, last, model.Users.Count == 0 ? string.Empty : model.Users[^1]);
                }
                finally
                {
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
                }
            }

            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var (plain, plainLast, plainNext) = await Planner(false);
                var (clash, clashLast, clashNext) = await Planner(true);
                Console.WriteLine($"      without: line {plain.ClashLine ?? "null"}; with: line {clash.ClashLine ?? "null"}");
                Console.WriteLine($"      memory: {clashLast.Replace("\n", " / ")}");
                return plain.ClashLine is null && clash.ClashLine == "和「XYZ110 讲座」（15:30–16:30）时间重叠。" && !clash.Answer.Contains("时间重叠")
                       && clashLast.EndsWith("\n" + clash.ClashLine, StringComparison.Ordinal) && clashNext.Contains(clash.ClashLine, StringComparison.Ordinal)
                       && !plainLast.Contains("时间重叠") && !plainNext.Contains("时间重叠");
            }
            finally { PromptLanguage.Set(was); }
        });

        await Check("schedule clash (31 section 4): the program's sentences are the language files' Clash.* words, word for word, in both languages", () =>
        {
            string? Folder()
            {
                for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                    if (File.Exists(Path.Combine(dir.FullName, "src", "CogniCustos.Ui", "Resources", "Lang.zh.axaml"))) return Path.Combine(dir.FullName, "src", "CogniCustos.Ui", "Resources");
                return null;
            }

            if (Folder() is not { } folder) return Task.FromResult(false);
            var ok = true;
            foreach (var language in new[] { "zh", "en" })
            {
                var words = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(folder, $"Lang.{language}.axaml")), "x:Key=\"(Clash\\.[^\"]+)\">([^<]*)<")
                    .ToDictionary(m => m.Groups[1].Value, m => System.Net.WebUtility.HtmlDecode(m.Groups[2].Value));
                using var answerIn = PromptLanguage.AnswerIn(language);
                var lecture = new ClashHit("entry:1", "ABC123 Lecture", new TimeOnly(14, 0), new TimeOnly(15, 30), false);
                var held = lecture with { Ref = "waiting:7", Waiting = true };
                var untitled = lecture with { Title = "" };
                var pairs = new (string Key, string Program, string File)[]
                {
                    ("Clash.Line", ScheduleClash.Line(lecture), Format(words, "Clash.Line", "ABC123 Lecture", "14:00–15:30")),
                    ("Clash.Line.Waiting", ScheduleClash.Line(held), Format(words, "Clash.Line.Waiting", "ABC123 Lecture", "14:00–15:30")),
                    ("Clash.More", ScheduleClash.More(3), Format(words, "Clash.More", 3)),
                    ("Clash.Untitled", ScheduleClash.Name(untitled), words.GetValueOrDefault("Clash.Untitled") ?? "(missing)"),
                    ("Clash.Reply.Several", ScheduleClash.ReplyLine([[lecture], [held], []]) ?? "", Format(words, "Clash.Reply.Several", 2)),
                };
                foreach (var (key, program, file) in pairs.Where(x => x.Program != x.File))
                {
                    Console.WriteLine($"      {language} {key}: program '{program}', file '{file}'");
                    ok = false;
                }
            }

            return Task.FromResult(ok);

            static string Format(Dictionary<string, string> words, string key, params object[] args) =>
                words.TryGetValue(key, out var text) ? string.Format(System.Globalization.CultureInfo.InvariantCulture, text, args) : "(missing)";
        });

        await Check("schedule clash (31 R12, ruling 2): a press that stages the card (下午 for 明天3点) carries the line too; the question before it does not", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "clashpress-" + Guid.NewGuid().ToString("N")[..6]);
            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => CalendarCases.DefaultToday;
                rt.AddModel(new FrameModel(J("add", date: "明天", time: "3点", title: "开会")));
                await rt.Schedule.AddAsync("2026-12-11", "14:00", "16:00", "ABC123 讲座", null);
                var ask = await rt.ChatReplyAsync("明天3点开会");
                var pm = ask.Actions?.FirstOrDefault(a => a.Id.EndsWith("ampm:pm", StringComparison.Ordinal));
                var pressed = pm is null ? null : await rt.ChatChoiceAsync(pm.Id, pm.Label);
                Console.WriteLine($"      asked: line {ask.ClashLine ?? "null"}; pressed: {pressed?.Answer.Replace("\n", " / ")} | line {pressed?.ClashLine ?? "null"}");
                return ask.ClashLine is null && pressed?.ClashLine == "和「ABC123 讲座」（14:00–16:00）时间重叠。"
                       && !pressed.Answer.Contains("时间重叠", StringComparison.Ordinal);
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("schedule clash (31 R12, ruling 2): --ask-seq --cases prints the line on its own after the answer (case X04)", async () =>
        {
            if (CasesFile() is not { } file) return false;
            var (fixtures, cases) = CalendarCases.Parse(file);
            var x04 = cases.FirstOrDefault(c => c.Id == "X04");
            if (x04 is null) return false;
            var own = Path.Combine(AppContext.BaseDirectory, "clashlog-" + Guid.NewGuid().ToString("N")[..6]);
            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var model = new CaseModel();
                rt.AddModel(model);
                rt.FrameClock = () => CalendarCases.DefaultToday;
                var lines = new List<string>();
                var problems = await CalendarCases.RunAsync(x04, rt, fixtures,
                    turn => model.NextFrame = turn.Frame is null ? null : CalendarCases.FrameJson(turn.Frame),
                    _ => rt.ReadImageAsync(TinyPng), lines.Add);
                var answer = lines.FindIndex(l => l.StartsWith("    answer : ", StringComparison.Ordinal));
                foreach (var l in lines) Console.WriteLine("      " + l);
                return problems.Count == 0 && answer >= 0 && lines.ElementAtOrDefault(answer + 1) == "    clash  : 和「ABC123 讲座」（14:00–16:00）时间重叠。"
                       && !lines[answer].Contains("时间重叠", StringComparison.Ordinal);
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
