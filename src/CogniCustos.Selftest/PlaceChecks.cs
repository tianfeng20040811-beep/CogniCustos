using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-10: a calendar entry's place in its own field. Made-up data only.</summary>
internal static partial class Program
{
    private static async Task PlaceChecksAsync()
    {
        await Check("place 4-10 (R1): a v26 file gets the place column; a place comes off the end of a title (archived rows too), other brackets stay; the file as it was is copied once; opened again nothing is split twice", async () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "place-up-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            var db = Path.Combine(dir, "cognicustos.db");
            var plainDb = Path.Combine(dir, "plain.db");
            var problems = new List<string>();
            try
            {
                var store = new SqliteScheduleStore(db);
                var titles = new Dictionary<string, (string Title, string? Place)>
                {
                    ["ABC123 Lecture（地点：DK B）"] = ("ABC123 Lecture", "DK B"),
                    ["XYZ110 Lab (place: Room 3)"] = ("XYZ110 Lab", "Room 3"),
                    ["期中考试（第二次）"] = ("期中考试（第二次）", null),
                    ["Lab (group B)"] = ("Lab (group B)", null),
                    ["Talk（地点：A）（地点：B）"] = ("Talk（地点：A）", "B"),
                    ["（地点：DK B）"] = ("（地点：DK B）", null),
                };
                var ids = new Dictionary<string, int>();
                foreach (var title in titles.Keys) ids[title] = await store.AddAsync("2026-12-21", "10:00", "11:00", title, null);
                var archived = await store.AddAsync("2026-12-14", "09:00", "10:00", "Old quiz（地点：DK C）", null);
                await store.ArchiveAsync(archived, "made up");
                var before = Scalar(db, "SELECT COUNT(*) FROM schedule_blocks;");
                ExecSql(db, "ALTER TABLE schedule_blocks DROP COLUMN place; PRAGMA user_version = 26;");

                var plain = new SqliteScheduleStore(plainDb);
                await plain.AddAsync("2026-12-21", "10:00", "11:00", "Plain title", null);
                ExecSql(plainDb, "ALTER TABLE schedule_blocks DROP COLUMN place; PRAGMA user_version = 26;");
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

                store = new SqliteScheduleStore(db);
                if (UserVersion(db) != SqliteSchema.Version) problems.Add($"version {UserVersion(db)}, schema {SqliteSchema.Version}");
                if (Scalar(db, "SELECT COUNT(*) FROM schedule_blocks;") != before) problems.Add("the number of rows changed");
                var rows = (await store.ListRangeAsync("2026-12-21", "2026-12-21")).ToDictionary(b => b.Id);
                foreach (var (stored, (title, place)) in titles)
                    if (rows[ids[stored]] is var b && (b.Title != title || b.Place != place))
                        problems.Add($"\"{stored}\" became \"{b.Title}\" / {b.Place ?? "no place"}");
                if (Text(db, $"SELECT title || '|' || place FROM schedule_blocks WHERE id = {archived};") != "Old quiz|DK C")
                    problems.Add("the archived row: " + Text(db, $"SELECT title || '|' || IFNULL(place, '-') FROM schedule_blocks WHERE id = {archived};"));

                var copy = DatabaseBackups.List(db).FirstOrDefault()?.Path ?? "none"; // state\backup in a data folder
                if (!File.Exists(copy)) problems.Add("no copy of the file as it was");
                else
                {
                    if (UserVersion(copy) != 26) problems.Add($"the copy is at version {UserVersion(copy)}");
                    if (Text(copy, $"SELECT title FROM schedule_blocks WHERE id = {ids["ABC123 Lecture（地点：DK B）"]};") != "ABC123 Lecture（地点：DK B）")
                        problems.Add("the copy does not hold the old title");
                }
                var copied = File.Exists(copy) ? File.GetLastWriteTimeUtc(copy) : default;

                // opened again: the step does not run twice, so "Talk（地点：A）" keeps its brackets and the copy is not made again
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                store = new SqliteScheduleStore(db);
                if ((await store.ListDayAsync("2026-12-21")).Single(b => b.Id == ids["Talk（地点：A）（地点：B）"]) is { Title: not "Talk（地点：A）" } twice)
                    problems.Add("split twice: " + twice.Title);
                if (File.Exists(copy) && File.GetLastWriteTimeUtc(copy) != copied) problems.Add("the copy was written again");

                _ = new SqliteScheduleStore(plainDb);
                if (UserVersion(plainDb) != SqliteSchema.Version) problems.Add("the plain file was not upgraded");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(dir, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("place 4-10 (R2, R3): a place is stored trimmed, a blank one as none; UpdateAsync keeps it, SetPlaceAsync sets and clears it; the calendar list carries it", async () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "place-store-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            var problems = new List<string>();
            try
            {
                var store = new SqliteScheduleStore(Path.Combine(dir, "store.db"));
                var placed = await store.AddAsync("2026-12-21", "10:00", "11:00", "ABC123 Lecture", null, place: "  DK B  ");
                var blank = await store.AddAsync("2026-12-21", "12:00", "13:00", "ABC123 Tutorial", null, place: "   ");
                var none = await store.AddAsync("2026-12-21", "14:00", "15:00", "Group meeting", null);
                var rows = (await store.ListDayAsync("2026-12-21")).ToDictionary(b => b.Id);
                if (rows[placed].Place != "DK B") problems.Add("stored place: " + rows[placed].Place);
                if (rows[blank].Place is not null || rows[none].Place is not null) problems.Add("a blank place was stored");

                await store.UpdateAsync(placed, "2026-12-21", "10:30", "11:30", "ABC123 Lecture (moved)");
                if ((await store.ListDayAsync("2026-12-21")).Single(b => b.Id == placed).Place != "DK B") problems.Add("UpdateAsync lost the place");
                if (!await store.SetPlaceAsync(none, " Library room 2 ")) problems.Add("SetPlaceAsync did not set");
                if (!await store.SetPlaceAsync(placed, " ")) problems.Add("SetPlaceAsync did not clear");
                rows = (await store.ListDayAsync("2026-12-21")).ToDictionary(b => b.Id);
                if (rows[none].Place != "Library room 2" || rows[placed].Place is not null) problems.Add($"after SetPlaceAsync: {rows[none].Place}, {rows[placed].Place}");
                await store.ArchiveAsync(blank, "made up");
                if (await store.SetPlaceAsync(blank, "DK C")) problems.Add("SetPlaceAsync changed an archived row");
                if (await store.SetPlaceAsync(999, "DK C")) problems.Add("SetPlaceAsync on no row");
                var day = new DateOnly(2026, 12, 21);
                var items = CalendarItems.Build([], await store.ListDayAsync("2026-12-21"), day, day);
                if (items.SingleOrDefault(i => i.Id == none)?.Place != "Library room 2") problems.Add("CalendarItem has no place");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(dir, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
    }

    private static async Task PlaceWriteChecksAsync()
    {
        await Check("place 4-10 (R2, R4): a card staged before the place column is split when confirmed; a portal update keeps the place, one that names a place sets it; the model and the answer about a day read title（地点：X）; a portal class with a place is found again", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "place-write-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                bool Approve(string target, string payload) => rt.Gate.Approve(rt.Gate.Propose("made up", "place test", target, payload).Id).Ok;
                async Task<ScheduleBlock?> Block(string date) => (await rt.Schedule.ListDayAsync(date)).SingleOrDefault();

                if (!Approve(PlannerTools.TargetScheduleAdd, """{"date":"2026-12-21","start":"09:00","end":"10:00","title":"Quiz 1（地点：DK C）"}"""))
                    problems.Add("the old card was not written");
                var quiz = await Block("2026-12-21");
                if (quiz is not { Title: "Quiz 1", Place: "DK C" }) problems.Add($"old card: {quiz?.Title} / {quiz?.Place}");
                var id = quiz?.Id ?? 0;

                // a portal retime names no place: the entry keeps its place
                if (!Approve(PlannerTools.TargetScheduleUpdate, $$"""{"id":{{id}},"date":"2026-12-22","start":"09:00","end":"10:00","title":"Quiz 1"}"""))
                    problems.Add("the update was not written");
                if (await Block("2026-12-22") is not { Title: "Quiz 1", Place: "DK C" }) problems.Add("an update with no place lost the place");
                if (!Approve(PlannerTools.TargetScheduleUpdate, $$"""{"id":{{id}},"date":"2026-12-22","start":"09:00","end":"10:00","title":"Quiz 1","place":" DK D "}"""))
                    problems.Add("the second update was not written");
                if (await Block("2026-12-22") is not { Place: "DK D" }) problems.Add("an update that names a place did not set it");

                var day = await rt.CallToolAsync("schedule.day", new Dictionary<string, string> { ["date"] = "2026-12-22" });
                if (!day.Content.Contains("Quiz 1（地点：DK D）", StringComparison.Ordinal)) problems.Add("the schedule tool says: " + day.Content);
                // the answer to a question about the day says where, as it did when the place was part of the title
                rt.FrameClock = () => new DateTime(2026, 12, 21, 9, 0, 0);
                rt.AddModel(new GuideModel("""{"about_app": false}""", id: "ollama:place-test:1.5b")
                {
                    Says = "不知道。",
                    FrameOf = sent => sent.Contains("move Quiz 1") ? J("change", date: "Tuesday", time: "9am", title: "Quiz 1")
                        : sent.Contains("delete Quiz 1") ? J("cancel", date: "Tuesday", title: "Quiz 1") : null,
                });
                var told = await rt.ChatReplyAsync("周二有什么安排");
                if (told.Route?.Basis != "frame-day" || !told.Answer.Contains("- 09:00–10:00 Quiz 1（地点：DK D）", StringComparison.Ordinal)) problems.Add("the day's answer: " + told.Answer.Replace("\n", " / "));
                var asked = await rt.ChatReplyAsync("am I free on Tuesday");
                if (!asked.Answer.Contains("Quiz 1 (place: DK D)", StringComparison.Ordinal)) problems.Add("the day's answer in English: " + asked.Answer.Replace("\n", " / "));
                var gone = await rt.ChatReplyAsync("delete Quiz 1 on Tuesday");
                if (!gone.Answer.Contains("Quiz 1 (place: DK D)", StringComparison.Ordinal) || gone.Answer.Contains('（')) problems.Add("asked to delete, in English: " + gone.Answer.Replace("\n", " / "));
                var same = await rt.ChatReplyAsync("move Quiz 1 on Tuesday to 9am");
                if (!same.Answer.Contains("Quiz 1 (place: DK D)", StringComparison.Ordinal) || same.Answer.Contains('（')) problems.Add("moved to where it is, in English: " + same.Answer.Replace("\n", " / "));
                // a class on a page that names its course and its place is the entry it was stored as: not a new one, and moved when its hours are
                var lab = new PortalEvent("CMT221", PortalEventKind.Class, "Lab 5", Date: "2026-12-28", Start: "09:00", End: "11:00", Place: "DK1");
                if (!Approve(PlannerTools.TargetScheduleAdd, System.Text.Json.JsonSerializer.Serialize(new { date = lab.Date, start = lab.Start, end = lab.End, title = lab.StoredTitle })))
                    problems.Add("the portal's class was not written");
                var stored = await rt.Schedule.ListRangeAsync("2026-12-01", "2026-12-31");
                var verdicts = PortalDiff.Compare([lab, lab with { Start = "14:00", End = "16:00" }, lab with { Title = "Lab 6" }], [], stored).Select(m => m.Change).ToList();
                if (stored.SingleOrDefault(b => b.Date == "2026-12-28") is not { Place: "DK1" } || !verdicts.SequenceEqual([PortalChange.Unchanged, PortalChange.TimeChanged, PortalChange.New]))
                    problems.Add("a portal class with a place compares as " + string.Join(", ", verdicts));
                // the archived copies (4-3 will put them back) hold the place each version had
                var copies = Scalar(((SqliteTaskStore)rt.Tasks).DbPath, $"SELECT COUNT(*) FROM schedule_blocks WHERE superseded_by = {id} AND place = 'DK C';");
                if (copies != 2) problems.Add($"{copies} archived copies keep the old place, not 2");

                // design 50 B with 4-10: what the student wrote into the entry while the chat's card waited stays, unless the card changes it;
                // the archived copy says the change came from the chat
                var card = $$$"""{"id":{{{id}}},"date":"2026-12-23","start":"09:00","end":"10:00","title":"Quiz 1","place":"DK D","reason":"changed in the chat","was":{"date":"2026-12-22","start":"09:00","end":"10:00","title":"Quiz 1","place":"DK D"}}""";
                // the card says the old place only when the place changes
                string Line(string payload) => ChangeRenderer.Describe(new Change(PlannerTools.TargetScheduleUpdate, payload)).Line;
                if (Line(card).Split("DK D").Length != 2) problems.Add("the same place is said twice: " + Line(card));
                var moved = Line(card.Replace("\"place\":\"DK D\",\"reason\"", "\"place\":\"DK F\",\"reason\"", StringComparison.Ordinal));
                if (!moved.Contains("DK D", StringComparison.Ordinal) || !moved.Contains("DK F", StringComparison.Ordinal)) problems.Add("a new place without the old one: " + moved);
                await rt.Schedule.UpdateAsync(id, "2026-12-22", "09:00", "10:00", "Quiz 1, bring the calculator");
                await rt.Schedule.SetPlaceAsync(id, "DK E");
                if (!Approve(PlannerTools.TargetScheduleUpdate, card)) problems.Add("the chat's change was not written");
                if (await Block("2026-12-23") is not { Title: "Quiz 1, bring the calculator", Place: "DK E" })
                    problems.Add($"an edit made while the card waited was lost: {(await Block("2026-12-23"))?.Title} / {(await Block("2026-12-23"))?.Place}");
                if (!Approve(PlannerTools.TargetScheduleUpdate, card.Replace("\"place\":\"DK D\",\"reason\"", "\"place\":\"DK F\",\"reason\"", StringComparison.Ordinal))) problems.Add("the new place was not written");
                if (await Block("2026-12-23") is not { Place: "DK F" }) problems.Add("a card that changes the place did not set it");
                var said = Scalar(((SqliteTaskStore)rt.Tasks).DbPath, $"SELECT COUNT(*) FROM schedule_blocks WHERE superseded_by = {id} AND archived_reason = 'changed in the chat';");
                if (said != 2) problems.Add($"{said} archived copies say the change came from the chat, not 2");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
    }

    private static string? Text(string db, string sql)
    {
        using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar() as string;
    }
}
