using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 31 part A (C19) through the data source the window uses (section 7, the "bridge"): a waiting entry's card says what
/// it overlaps and says nothing once that entry is gone (R8, R9); the forms' look-up leaves out the entry being changed (R5,
/// R11); the day list marks the entries that overlap each other, waiting ones too (R13); a study plan's draft is neither a card with
/// overlap lines nor counted against another card or row (R1); a portal card that moves an entry says what the new time overlaps,
/// never the entry's own old time (R8b); the database is still at the version the program writes.
/// </summary>
internal static partial class SelfCheck
{
    private static bool ClashChecks(string root)
    {
        try
        {
            var home = Path.Combine(root, "clash");
            var rt = CogniCustosRuntime.Create(home);
            rt.ClassifyByModel = false;
            var source = new RuntimeShellDataSource(rt);
            var inv = CultureInfo.InvariantCulture;
            foreach (var other in rt.Tasks.ListAsync().GetAwaiter().GetResult().Where(t => !t.Done))
                rt.Tasks.CompleteAsync(other.Id).GetAwaiter().GetResult(); // the runtime's own sample task is not this check's

            // the bridge: a 14:00–16:00 card over the calendar's 14:00–15:30 lecture (its place is not part of the name)
            var day = DateTime.Today.AddDays(7);
            var added = source.AddCalendarEntry(day, "14:00", "15:30", "ABC123 Lecture（地点：DK A）") is null;
            var entry = source.CalendarEntries(day, day).First(e => e.Title.StartsWith("ABC123 Lecture", StringComparison.Ordinal));
            var card = rt.Gate.ProposeSet("Group meeting", "made up", [new Change(PlannerTools.TargetScheduleAdd,
                $$"""{"date":"{{day.ToString("yyyy-MM-dd", inv)}}","start":"14:00","end":"16:00","title":"Group meeting"}""")]);
            IReadOnlyList<ClashInfo> CardClashes(string id) => source.PendingCard().Items.FirstOrDefault(i => i.Ref == id)?.Clashes ?? [];
            var before = CardClashes(card.Id);
            var bridged = added && before is [{ Title: "ABC123 Lecture", Time: "14:00–15:30", Waiting: false }];

            // R11, R5: the forms find the lecture and the waiting card; changing the lecture itself does not find the lecture
            var form = source.Clashes(day, TimeSpan.FromHours(15), TimeSpan.FromHours(16));
            var itself = source.Clashes(day, TimeSpan.FromHours(14), TimeSpan.FromHours(15), $"{CalendarItemView.Entry}:{entry.Id}");
            var formOk = form is [{ Title: "ABC123 Lecture", Waiting: false }, { Title: "Group meeting", Time: "14:00–16:00", Waiting: true }]
                         && itself is [{ Title: "Group meeting", Waiting: true }];

            // R13: the day list: the lecture and the waiting card mark each other; a deadline at 15:00 inside both and an entry that
            // overlaps nothing are not marked; read as part of the month around it, the day has the same marks
            var club = source.AddCalendarEntry(day, "17:00", "18:00", "Club") is null;
            var essay = rt.Tasks.AddAsync("XYZ110 Essay", day.ToString("yyyy-MM-dd", inv) + " 15:00").GetAwaiter().GetResult();
            static string Marks(IEnumerable<CalendarItemView> list) => string.Join("; ", list.Where(i => i.Clashes.Count > 0)
                .Select(i => $"{i.Ref}: {string.Join(" + ", i.Clashes.Select(c => $"{c.Title} {c.Time}{(c.Waiting ? " waiting" : "")}"))}"));
            var onDay = source.CalendarItems(day, day);
            var dayMarks = Marks(onDay);
            var monthMarks = Marks(source.CalendarItems(day.AddDays(-14), day.AddDays(14)).Where(i => i.Day.Date == day.Date));
            var marked = $"{CalendarItemView.Entry}:{entry.Id}: Group meeting 14:00–16:00 waiting; {CalendarWaiting.Kind}:{card.Id}: ABC123 Lecture 14:00–15:30";
            var marksOk = club && dayMarks == marked && monthMarks == marked
                          && onDay.Any(i => i.Ref == $"{CalendarItemView.Deadline}:{essay}" && i.Start == TimeSpan.FromHours(15))
                          && onDay.Any(i => i.Title == "Club" && i.Start == TimeSpan.FromHours(17));
            rt.Tasks.CompleteAsync(essay).GetAwaiter().GetResult(); // the study plan below plans for open tasks only
            Console.WriteLine($"           day list: {dayMarks}{(monthMarks == dayMarks ? string.Empty : $" (month: {monthMarks})")}");

            // R8b: a portal card that moves the tutorial: onto the lab's time it says so; at a free time, or over its own old time, it
            // does not; a start that is empty or written 9:00 gives no line either (ruling 8), even with an end inside the lab, nor
            // does a card that also adds something (one calendar write only); what waits in To confirm counts; each card is rejected
            // once read
            var moveDay = DateTime.Today.AddDays(9);
            var moveText = moveDay.ToString("yyyy-MM-dd", inv);
            var tutorialAdded = source.AddCalendarEntry(moveDay, "09:00", "10:00", "ABC123 Tutorial") is null;
            var labAdded = source.AddCalendarEntry(moveDay, "11:00", "12:00", "XYZ110 Lab") is null;
            var tutorial = source.CalendarEntries(moveDay, moveDay).First(e => e.Title == "ABC123 Tutorial");
            string Moved(string start, string end, bool alsoAdds = false, bool chat = false)
            {
                // design 50 B5: a change typed in the chat carries the old values and no portal tag
                var was = chat ? $$""","was":{"date":"{{moveText}}","start":"09:00","end":"10:00","title":"ABC123 Tutorial"}""" : string.Empty;
                var payload = $$"""{"id":{{tutorial.Id}},"date":"{{moveText}}","start":"{{start}}","end":"{{end}}","title":"ABC123 Tutorial"{{was}}}""";
                List<Change> changes = [new Change(PlannerTools.TargetScheduleUpdate, payload)];
                if (alsoAdds)
                    changes.Add(new Change(PlannerTools.TargetScheduleAdd,
                        $$"""{"date":"{{moveText}}","start":"15:00","end":"16:00","title":"XYZ110 Review"}"""));
                var moving = rt.Gate.ProposeSet("ABC123 Tutorial", "made up", changes, chat ? null : PortalProposals.Tag);
                var said = string.Join(" / ", CardClashes(moving.Id).Select(c => $"{c.Title} {c.Time}{(c.Waiting ? " waiting" : "")}"));
                rt.Gate.Reject(moving.Id);
                return said;
            }
            var onLab = Moved("11:30", "12:30");
            var free = Moved("13:00", "14:00");
            var ownOld = Moved("09:30", "10:30");
            var noStart = Moved("", "11:30");
            var loose = Moved("9:00", "11:30");
            var alsoAdds = Moved("11:30", "12:30", alsoAdds: true);
            var review = rt.Gate.ProposeSet("ABC221 Review", "made up", [new Change(PlannerTools.TargetScheduleAdd,
                $$"""{"date":"{{moveText}}","start":"15:00","end":"16:00","title":"ABC221 Review"}""")]);
            var onWaiting = Moved("15:30", "16:30");
            rt.Gate.Reject(review.Id);
            var chatOnLab = Moved("11:30", "12:30", chat: true);
            var chatOwnOld = Moved("09:30", "10:30", chat: true);
            Console.WriteLine($"           chat move (design 50 B5): onto the lab '{chatOnLab}', over its old time '{chatOwnOld}'");
            var movedOk = chatOnLab == "XYZ110 Lab 11:00–12:00" && chatOwnOld.Length == 0 && tutorialAdded && labAdded && onLab == "XYZ110 Lab 11:00–12:00" && free.Length == 0 && ownOld.Length == 0
                          && noStart.Length == 0 && loose.Length == 0 && alsoAdds.Length == 0 && onWaiting == "ABC221 Review 15:00–16:00 waiting";
            Console.WriteLine($"           portal move: onto the lab '{onLab}', free '{free}', over its old time '{ownOld}', no start '{noStart}', 9:00 '{loose}', also adds '{alsoAdds}', onto a waiting card '{onWaiting}'");

            // design 58: the card's day counts what the calendar shows on it, waiting ones too: the lecture, the meeting and the club are
            // three hours; a workshop up to 23:00 makes nine, and a minute two of them share counts once
            DayLoad? CardDay() => source.PendingCard().Items.First(i => i.Ref == card.Id).Day;
            var light = CardDay() is { Things: 3, Minutes: 180, Full: false };
            var longOne = source.AddCalendarEntry(day, "16:00", "23:00", "XYZ110 Workshop") is null;
            var heavy = CardDay() is { Things: 4, Minutes: 540, Full: true };
            source.DeleteCalendarEntry(source.CalendarEntries(day, day).First(e => e.Title == "XYZ110 Workshop").Id);
            var loadOk = light && longOne && heavy;
            Console.WriteLine($"           the card's day: three hours {light}, nine with a workshop {heavy}");

            // R9: nothing is kept; with the lecture gone the card has no line
            var gone = source.DeleteCalendarEntry(entry.Id) is null && CardClashes(card.Id).Count == 0;

            // R1: a plan draft of one block (a reading task gets 1 × 60 minutes: one change, so the calendar would list it as
            // waiting); a card at its block's time does not count it, and its own row has no lines
            rt.Tasks.AddPlannedAsync("XYZ110 · Read chapter 3", DateTime.Today.AddDays(2).ToString("yyyy-MM-dd", inv), "short", null).GetAwaiter().GetResult();
            var (plan, failure) = source.PlanStudy();
            var block = plan?.Blocks.FirstOrDefault();
            var planOk = false;
            if (failure is null && plan?.Reference is { } planId && block is not null)
            {
                var over = rt.Gate.ProposeSet("Study group", "made up", [new Change(PlannerTools.TargetScheduleAdd,
                    $$"""{"date":"{{block.Date.ToString("yyyy-MM-dd", inv)}}","start":"{{block.Start.ToString(@"hh\:mm", inv)}}","end":"{{block.End.ToString(@"hh\:mm", inv)}}","title":"Study group"}""")]);
                var onBlock = source.Clashes(block.Date, block.Start, block.End);
                // R13 with R1: in the day list the draft's own row and the card over it carry no mark
                var planDay = source.CalendarItems(block.Date, block.Date)
                    .Where(i => i.Ref == $"{CalendarWaiting.Kind}:{planId}" || i.Ref == $"{CalendarWaiting.Kind}:{over.Id}").ToList();
                planOk = plan.Blocks.Count == 1 && CardClashes(over.Id).Count == 0 && CardClashes(planId).Count == 0
                         && onBlock is [{ Title: "Study group", Waiting: true }] && planDay.Count == 2 && planDay.All(i => i.Clashes.Count == 0);
                Console.WriteLine($"           plan draft: {plan.Blocks.Count} block(s), card over its first {CardClashes(over.Id).Count}, plan row {CardClashes(planId).Count}, form {onBlock.Count}, day list {planDay.Count} rows with {planDay.Sum(i => i.Clashes.Count)} marks");
            }

            // the database: still at the version the program writes (nothing of this needs a new one)
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var file = Directory.EnumerateFiles(home, "cognicustos.db", SearchOption.AllDirectories).First();
            int onDisk;
            using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file};Mode=ReadOnly"))
            {
                conn.Open();
                onDisk = SqliteSchema.UserVersion(conn);
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var schemaOk = onDisk == SqliteSchema.Version;

            var ok = bridged && formOk && marksOk && movedOk && loadOk && gone && planOk && schemaOk;
            Console.WriteLine($"clash    : card {bridged} ({string.Join(" / ", before.Select(c => $"{c.Title} {c.Time}"))}), forms {formOk}, day list {marksOk}, portal move {movedOk}, the card's day {loadOk}, entry gone {gone}, plan draft {planOk}, database {onDisk} ({schemaOk}), ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"clash    : failed ({ex.GetType().Name}: {ex.Message})");
            return false;
        }
    }
}
