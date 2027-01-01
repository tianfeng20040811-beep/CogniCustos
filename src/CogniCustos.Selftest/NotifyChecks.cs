using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 45, 1-3: the lead of a calendar reminder (R1) and the record of what went out as a notification (R6). Made-up data only.</summary>
internal static partial class Program
{
    private static async Task NotifyChecksAsync()
    {
        await Check("reminders 1-3 (R1): an entry reminds 5, 15, 30 or 60 minutes before; any other lead is 15; the key and deadlines do not move", () =>
        {
            var problems = new List<string>();
            var day = new DateTime(2026, 12, 21);
            var blocks = new[] { new ScheduleBlock(1, "2026-12-21", "10:00", "11:00", "ABC123 Lecture", null) };
            var tasks = new[] { new TaskItem(7, "ABC123 Quiz 2", "2026-12-21 18:00", false), new TaskItem(8, "ABC123 Essay", "2026-12-22", false) };
            static bool Reminding(IReadOnlyList<AttentionItem> list) => list.Any(a => a.ItemRef == "entry:1" && a.Reminding);

            foreach (var (minutes, chosen) in new (int, int?)[] { (5, 5), (15, 15), (30, 30), (60, 60), (15, 20), (15, null), (15, 0), (15, -5) })
            {
                var lead = ReminderRules.Lead(chosen);
                if (lead != TimeSpan.FromMinutes(minutes)) problems.Add($"lead {chosen?.ToString() ?? "none"} is {lead.TotalMinutes} minutes");
                var from = day.AddHours(10).AddMinutes(-minutes);
                if (Reminding(ReminderRules.Attention(tasks, blocks, from.AddSeconds(-1), null, lead))) problems.Add($"{minutes}: reminds a second early");
                var at = ReminderRules.Attention(tasks, blocks, from, null, lead);
                if (!Reminding(at)) problems.Add($"{minutes}: not reminding at {from:HH:mm}");
                if (at.FirstOrDefault(a => a.ItemRef == "entry:1")?.Key is not "entry:1:2026-12-21T10:00") problems.Add($"{minutes}: the key changed with the lead");
            }

            if (Reminding(ReminderRules.Attention(tasks, blocks, day.AddHours(9).AddMinutes(44)))) problems.Add("no lead given: reminds before 15 minutes");
            if (!Reminding(ReminderRules.Attention(tasks, blocks, day.AddHours(9).AddMinutes(45)))) problems.Add("no lead given: not at 15 minutes");

            // deadlines keep their own times: the same rows with the shortest and the longest lead
            string Deadlines(TimeSpan lead, DateTime now) => string.Join(" | ", ReminderRules.Attention(tasks, blocks, now, null, lead)
                .Where(a => a.Kind == "task").Select(a => $"{a.Key}:{a.Phase}:{a.Reminding}"));
            foreach (var now in new[] { day.AddHours(8), day.AddHours(17).AddMinutes(30), day.AddHours(18).AddMinutes(5) })
                if (Deadlines(TimeSpan.FromMinutes(5), now) != Deadlines(TimeSpan.FromMinutes(60), now))
                    problems.Add($"a deadline moved with the lead at {now:HH:mm}: {Deadlines(TimeSpan.FromMinutes(60), now)}");

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("reminders 1-3 (R6): what went out as a notification is kept by key apart from dismissals; v21 upgrades to v22 keeping them", () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "notify-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            var db = Path.Combine(dir, "remind.db");
            try
            {
                var problems = new List<string>();
                // a file as 1-3 found it: the old table (a dismissal needs its time) and one dismissal, at v21
                var tasks = new SqliteTaskStore(db);
                tasks.AddAsync("survives v22", "2026-12-01").GetAwaiter().GetResult();
                ExecSql(db, """
                    DROP TABLE reminder_log;
                    CREATE TABLE reminder_log (key TEXT PRIMARY KEY, dismissed_at TEXT NOT NULL);
                    INSERT INTO reminder_log VALUES ('deadline:7:2026-12-10:day', '2026-12-10T08:00:00.0000000');
                    PRAGMA user_version = 21;
                    """);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var log = new ReminderLog(db);
                if (UserVersion(db) != SqliteSchema.Version) problems.Add($"version {UserVersion(db)}");
                if (!log.Dismissed().SetEquals(["deadline:7:2026-12-10:day"])) problems.Add("the old dismissal is gone");
                if (log.Notified().Count != 0) problems.Add("a dismissal reads as sent");
                if (!tasks.ListAsync().GetAwaiter().GetResult().Any(t => t.Title == "survives v22")) problems.Add("a task was lost");

                var now = DateTime.Now;
                const string Lecture = "entry:1:2026-12-21T10:00";
                log.MarkNotified([Lecture, Lecture, "deadline:7:2026-12-10:day"], now);
                var reopened = new ReminderLog(db);
                if (!reopened.Notified().SetEquals([Lecture, "deadline:7:2026-12-10:day"])) problems.Add("sent: " + string.Join(", ", reopened.Notified()));
                if (!reopened.Dismissed().SetEquals(["deadline:7:2026-12-10:day"])) problems.Add("dismissed: " + string.Join(", ", reopened.Dismissed()));
                reopened.Dismiss(Lecture, now);
                if (!reopened.Notified().Contains(Lecture) || !reopened.Dismissed().Contains(Lecture)) problems.Add("dismissing forgot that it went out");
                reopened.MarkNotified([Lecture], now);
                if (!reopened.Dismissed().Contains(Lecture)) problems.Add("sending again forgot the dismissal");

                // the entry moved to 11:00 is another reminder: a new key, not sent yet (it goes out again, which is right)
                var moved = ReminderRules.Attention([], [new ScheduleBlock(1, "2026-12-21", "11:00", "12:00", "ABC123 Lecture", null)],
                    new DateTime(2026, 12, 21, 10, 50, 0)).First(a => a.ItemRef == "entry:1").Key;
                if (moved == Lecture || reopened.Notified().Contains(moved)) problems.Add("the moved entry kept its key: " + moved);

                // forgetting goes by a row's last mark
                reopened.MarkNotified(["entry:9:2026-10-01T09:00"], now.AddDays(-40));
                var forgotten = reopened.Forget(now.AddDays(-30));
                if (forgotten != 1 || reopened.Notified().Contains("entry:9:2026-10-01T09:00") || !reopened.Notified().Contains(Lecture)
                    || !reopened.Dismissed().Contains("deadline:7:2026-12-10:day"))
                    problems.Add($"forgot {forgotten}; left {string.Join(", ", reopened.Notified())}");

                // design 12, R17: keys and times only, never a title
                if (AllText(db, "reminder_log").Contains("Lecture", StringComparison.Ordinal)) problems.Add("a title in the log");

                // opening a v22 file again runs nothing twice
                ExecSql(db, "PRAGMA user_version = 21;");
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var again = new ReminderLog(db);
                if (UserVersion(db) != SqliteSchema.Version || !again.Notified().Contains(Lecture)) problems.Add("a second upgrade lost the rows");

                foreach (var p in problems) Console.WriteLine("      " + p);
                return Task.FromResult(problems.Count == 0);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(dir, true); } catch { }
            }
        });

        await Check("reminders 1-3 (user, 12-24): the settings file keeps how long a card stays, and an important one on its own; an older file reads as 10 seconds and never; an exam is known by its name", () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "notify-card-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "settings.json");
            try
            {
                var problems = new List<string>();
                File.WriteAllText(path, """{ "SchemaVersion": 1, "UiLanguage": "zh", "ReminderLeadMinutes": 30 }""");
                var old = SettingsStore.Load(path);
                if (old.ReminderCardSeconds is not null || old.ImportantCardSeconds is not null || ReminderRules.CardSeconds(old.ReminderCardSeconds) != 10
                    || ReminderRules.CardSeconds(old.ImportantCardSeconds, important: true) != 0)
                    problems.Add("an older file does not read as 10 seconds and never");
                foreach (var seconds in ReminderRules.CardSecondChoices)
                {
                    SettingsStore.Update(path, s => s with { ReminderCardSeconds = seconds, ImportantCardSeconds = 20 });
                    var kept = SettingsStore.Load(path);
                    if (ReminderRules.CardSeconds(kept.ReminderCardSeconds) != seconds || kept is not { ImportantCardSeconds: 20, ReminderLeadMinutes: 30, UiLanguage: "zh" })
                        problems.Add($"{seconds} not kept: " + File.ReadAllText(path));
                }

                if (ReminderRules.CardSeconds(45) != 10 || ReminderRules.CardSeconds(-1) != 10 || ReminderRules.CardSeconds(45, important: true) != 0) problems.Add("45 seconds did not read as 10, or never");
                foreach (var exam in new[] { "ABC123 期中考试", "离散数学测验", "期末", "ABC123 Quiz 2", "Midterm test", "Final exam DEF204", "Peperiksaan akhir", "Ujian 1", "Kuiz 3" })
                    if (!ReminderRules.IsExam(exam)) problems.Add("not an exam: " + exam);
                foreach (var other in new[] { "考虑选题", "参考书", "思考题", "Latest notes", "Contest form", "Read chapter 4", "Tugasan 2", "", null })
                    if (ReminderRules.IsExam(other)) problems.Add("an exam: " + other);
                // design 63, B11: the entry's type decides before its name; more names
                foreach (var exam in new[] { "英语口试", "笔试", "CST201 Assessment 1", "Mid-sem CST201" })
                    if (!ReminderRules.IsExam(exam)) problems.Add("not an exam: " + exam);
                foreach (var other in new[] { "Mid-semester break", "Self-assessment form" })
                    if (ReminderRules.IsExam(other)) problems.Add("an exam: " + other);
                if (!ReminderRules.IsExam("CAT304 Paper 2", ScheduleCategory.Exam) || ReminderRules.IsExam("CAT304 Paper 2", null) || ReminderRules.IsExam("Midterm", ScheduleCategory.Study) || !ReminderRules.IsExam("Midterm", ScheduleCategory.Class)) problems.Add("the type of the entry is not heeded");
                // the line of the week, "1 exam": one from a mail has a name and no type; the time to study for it is none
                foreach (var exam in new[] { "Exam: ABC123 Quiz 2", "期中考试", "Peperiksaan akhir ABC101", "ABC101 midterm" })
                    if (!ReminderRules.IsExamEntry(exam, null)) problems.Add("not counted in the week: " + exam);
                foreach (var other in new[] { "Revise for the midterm", "study for quiz 2", "复习期末考试", "Ulang kaji kuiz 2", "Badminton", "", null })
                    if (ReminderRules.IsExamEntry(other, null)) problems.Add("counted in the week: " + other);
                if (!ReminderRules.IsExamEntry("CAT304 Paper 2", ScheduleCategory.Exam) || ReminderRules.IsExamEntry("Quiz 2", ScheduleCategory.Class)) problems.Add("the type does not decide in the line of the week");

                foreach (var p in problems) Console.WriteLine("      " + p);
                return Task.FromResult(problems.Count == 0);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        });

        await Check("reminders 1-3 (R1, R7): the settings file keeps the lead and the three choices; an older file reads as on, 15, off", () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "notify-set-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "settings.json");
            try
            {
                var problems = new List<string>();
                File.WriteAllText(path, """{ "SchemaVersion": 1, "UiLanguage": "zh" }""");
                var old = SettingsStore.Load(path);
                if (old.WindowsNotifications is not null || old.KeepInTray || old.TrayNoteShown || ReminderRules.Lead(old.ReminderLeadMinutes) != TimeSpan.FromMinutes(15))
                    problems.Add("an older file does not read as on, 15, off");
                SettingsStore.Update(path, s => s with { WindowsNotifications = false, ReminderLeadMinutes = 30, KeepInTray = true, TrayNoteShown = true });
                var kept = SettingsStore.Load(path);
                if (kept is not { WindowsNotifications: false, ReminderLeadMinutes: 30, KeepInTray: true, TrayNoteShown: true, UiLanguage: "zh" })
                    problems.Add("not kept: " + File.ReadAllText(path));
                File.WriteAllText(path, """{ "SchemaVersion": 1, "ReminderLeadMinutes": 45 }""");
                if (ReminderRules.Lead(SettingsStore.Load(path).ReminderLeadMinutes) != TimeSpan.FromMinutes(15)) problems.Add("45 minutes did not read as 15");

                foreach (var p in problems) Console.WriteLine("      " + p);
                return Task.FromResult(problems.Count == 0);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        });
    }
}
