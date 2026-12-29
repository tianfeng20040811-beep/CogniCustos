using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-4: a notice that something is at another time, called off or on another link. Made-up mail and calendar only.</summary>
internal static partial class Program
{
    /// <summary>The mails are of Monday, 21 December 2026.</summary>
    private static readonly DateTime NoticeSent = new(2026, 12, 21);

    private static async Task ChangeNoticeChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder) { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }

        await Check("4-4 notice, step 1: ten notices against twelve entries: six find theirs, two are asked about, two are something new", async () =>
        {
            var own = Own("notice-ten");
            Directory.CreateDirectory(own);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                async Task Entry(string date, string start, string end, string title, string? place = null) => await rt.Schedule.AddAsync(date, start, end, title, null, place: place);
                await Entry("2026-12-25", "10:00", "12:00", "ABC123 Lecture", "DK1");
                await Entry("2026-12-28", "14:00", "16:00", "ABC123 Lab 2");
                await Entry("2026-12-30", "09:00", "10:00", "ABC123 Quiz 1");
                await Entry("2026-12-24", "14:00", "16:00", "ABC221 讲座");
                await Entry("2026-12-29", "11:00", "12:00", "ABC221 Tutorial");
                await Entry("2027-01-04", "09:00", "11:00", "XYZ100 Midterm exam");
                await Entry("2026-12-23", "19:00", "20:00", "小组讨论");
                await Entry("2026-12-24", "10:00", "10:30", "导师面谈");
                await Entry("2027-01-05", "14:00", "16:00", "数据结构考试");
                await Entry("2026-12-26", "20:00", "21:00", "Club meeting");
                await Entry("2026-12-25", "10:00", "12:00", "MTH105 Lecture");
                await rt.Tasks.AddAsync("交实验报告", "2026-12-30");

                var changes = new NoticeChanges(rt.Schedule, rt.Tasks, rt.Gate);
                var problems = new List<string>();
                async Task Mail(string subject, string body, NoticeChanges.Fit fit, string expected)
                {
                    if (ChangeNotice.Read(subject, body, NoticeSent) is not { } n) { problems.Add($"\"{subject}\" reads as no change"); return; }
                    var found = await changes.FindAsync(n, NoticeSent);
                    var plan = found.Fit == NoticeChanges.Fit.One ? changes.PlanFor(n, found.Targets[0]) : null;
                    var got = plan is null ? string.Join(" | ", found.Targets.Select(t => t.Title))
                        : $"{found.Targets[0].Title} -> {(n.Kind is ChangeNoticeKind.Cancelled ? "off" : $"{plan.Date:MM-dd} {plan.Start}-{plan.End}")}";
                    if (found.Fit != fit || got != expected) problems.Add($"\"{subject}\": {found.Fit} [{got}], not {fit} [{expected}] ({n.Kind}, old {n.Clue.OldDate:MM-dd} {n.Clue.OldStart}, words \"{n.Clue.Words}\")");
                }

                await Mail("ABC123 lecture moved", "Dear all,\n\nThe ABC123 lecture on Friday, 25 December, 10 am has been moved to Monday, 28 December, 3 pm at DK2.\n\nRegards,\nThe course team",
                    NoticeChanges.Fit.One, "ABC123 Lecture -> 12-28 15:00-17:00");
                await Mail("调课通知", "各位同学：\n12月24日（周四）下午2点的 ABC221 讲座改到12月29日下午4点，地点不变。\n谢谢。",
                    NoticeChanges.Fit.One, "ABC221 讲座 -> 12-29 16:00-18:00");
                await Mail("Change of time: ABC123 Quiz 1", "ABC123 Quiz 1\nOld time: Wednesday, 30 December, 9 am\nNew time: Thursday, 31 December, 11 am",
                    NoticeChanges.Fit.One, "ABC123 Quiz 1 -> 12-31 11:00-12:00");
                await Mail("XYZ100 midterm exam rescheduled", "Please note that the midterm exam will now be held on\nWednesday, 6 January 2027, from 2 pm to 4 pm in Hall B.",
                    NoticeChanges.Fit.One, "XYZ100 Midterm exam -> 01-06 14:00-16:00");
                await Mail("数据结构考试推迟", "原定1月5日下午2点的数据结构考试推迟到1月8日上午9点，请互相转告。",
                    NoticeChanges.Fit.One, "数据结构考试 -> 01-08 09:00-11:00");
                await Mail("ABC221 tutorial cancelled", "Dear all, the ABC221 tutorial on Tuesday, 29 December is cancelled. See you in the new year.",
                    NoticeChanges.Fit.One, "ABC221 Tutorial -> off");
                await Mail("Lecture on Friday", "The lecture on Friday, 25 December at 10 am has been moved to Saturday, 26 December, 10 am.",
                    NoticeChanges.Fit.Which, "ABC123 Lecture | MTH105 Lecture");
                await Mail("ABC123 class", "The ABC123 class has been rescheduled to Tuesday, 29 December, 5 pm.",
                    NoticeChanges.Fit.Which, "ABC123 Lecture | ABC123 Lab 2 | ABC123 Quiz 1");
                await Mail("PHY200 lecture", "The PHY200 lecture on Thursday, 24 December, 3 pm is moved to Monday, 28 December, 3 pm.", NoticeChanges.Fit.None, "");
                await Mail("外拍改期", "摄影社的外拍改到12月27日早上8点，在校门口集合。", NoticeChanges.Fit.None, "");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop(own); }
        });

        await Check("4-4 notice: what is read as a change: moved, called off, put off, another link; and what is not", () =>
        {
            var problems = new List<string>();
            void Reads(string subject, string body, string expected)
            {
                var n = ChangeNotice.Read(subject, body, NoticeSent);
                var got = n is null ? "none" : $"{n.Kind} {n.Clue.OldDate:MM-dd} {n.Clue.OldStart} > {n.Date:MM-dd} {n.Start}{(n.End is null || n.EndAssumed ? "" : "-" + n.End)}{(n.Place is null ? "" : " @" + n.Place)}{(n.Link is null ? "" : " link")}{(n.HourUnsure ? " ?" : "")}";
                got = System.Text.RegularExpressions.Regex.Replace(got, @"\s+", " ").Trim();
                if (got != expected) problems.Add($"\"{subject}\" / \"{body.Replace("\n", " / ")}\": {got}, not {expected}");
            }

            // the day stays, the hour changes; the hour's half of the day is the old one's
            Reads("", "The ABC123 lab on Friday, 25 December is moved from 2 pm to 4 pm.", "Moved 12-25 14:00 > 16:00");
            Reads("", "ABC123 实验课时间从12月25日下午2点改到4点", "Moved 12-25 14:00 > 16:00");
            Reads("", "ABC123 实验课从12月25日下午2点改到12月29日4点", "Moved 12-25 14:00 > 12-29 16:00");
            Reads("", "ABC123 实验课从12月25日下午2点改到12月29日", "Moved 12-25 14:00 > 12-29");
            // the old time after the new one
            Reads("", "ABC123 lecture is moved to Monday, 28 December, 3 pm (originally Friday, 25 December, 10 am).", "Moved 12-25 10:00 > 12-28 15:00");
            // the subject says it too, with less; "Re:" is no part of it
            Reads("Re: ABC123 lecture moved to Monday 28 December", "The lecture on Friday, 25 December, 10 am is moved to Monday, 28 December, 3 pm.", "Moved 12-25 10:00 > 12-28 15:00");
            // called off, and held on another day for it
            Reads("", "Friday's ABC123 lecture (25 December) is cancelled. A replacement class will be held on Monday, 28 December, 3 pm.", "Moved 12-25 > 12-28 15:00");
            Reads("停课通知", "12月25日的 ABC123 讲座停课一次。", "Cancelled 12-25 >");
            Reads("Cancelled: ABC123 tutorial", "There is no tutorial on Tuesday, 29 December.", "Cancelled 12-29 >");
            Reads("ABC221 tutorial cancelled", "I am ill and cannot hold the tutorial on Tuesday, 29 December.", "Cancelled 12-29 >");
            Reads("ABC221 tutorial cancelled", "The quiz is on Tuesday, 29 December.", "none");
            // the new time is still to come: the day it gives is the old one
            Reads("Test postponed", "The ABC123 test on Friday, 25 December is postponed. The new date will be announced.", "PutOff 12-25 >");
            Reads("", "12月25日的 ABC123 测验延期，时间另行通知。", "PutOff 12-25 >");
            // R7: only the link
            Reads("New link for ABC123 lecture", "The Webex link for the ABC123 lecture on Friday, 25 December has been changed: https://example.webex.com/meet/abc123", "Link 12-25 > link");
            // nobody to ask which half of the day a mail means
            Reads("", "The ABC123 lecture is moved to Monday, 28 December, 3:00.", "Moved > 12-28 03:00 ?");
            // no change: something that may be cancelled, a new thing, two changes in one mail, a change of something with no time
            Reads("Booking", "如需取消，请在12月25日前联系我们。", "none");
            Reads("ABC123 quiz", "ABC123 Quiz 2 will be held on Monday, 28 December, 3 pm at DK1.", "none");
            Reads("Changes", "ABC123 lecture is moved to Monday, 28 December, 3 pm.\nABC221 lecture is moved to Tuesday, 29 December, 9 am.", "none");
            Reads("", "The report format is changed to PDF. Hand it in by 30 December.", "none");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        // design 63, B10: another room at the same time
        await Check("4-4 notice: another room at the same time is a change of its own", () =>
        {
            var problems = new List<string>();
            void Reads(string subject, string body, string expected)
            {
                var n = ChangeNotice.Read(subject, body, NoticeSent);
                var got = n is null ? "none" : System.Text.RegularExpressions.Regex.Replace($"{(n.OnlyPlace ? "Room" : n.Kind.ToString())} {n.Clue.OldDate:MM-dd} {n.Clue.OldStart} > {n.Date:MM-dd} {n.Start} @{n.Place}", @"\s+", " ").Trim();
                if (got != expected) problems.Add($"\"{subject}\" / \"{body.Replace("\n", " / ")}\": {got}, not {expected}");
            }

            Reads("CAT304 lecture", "CAT304 lecture this Wednesday will be held at DK B instead of DK A. Time remains the same.", "Room 12-23 > @DK B");
            Reads("Venue change", "Dear all, the ABC123 lecture on Wednesday, 23 December will be at DK C.", "Room 12-23 > @DK C");
            Reads("ABC123 lecture", "The venue of the ABC123 lecture on Wednesday, 23 December, 10 am has been changed from DK A to DK B.", "Room 12-23 10:00 > @DK B");
            Reads("ABC123 lecture", "The ABC123 lecture on Wednesday has been moved to the Main Library. The time stays the same.", "Room 12-23 > @Main Library");
            Reads("New venue", "ABC123 tutorial on Tuesday, 29 December\nNew venue: Lab 3", "Room 12-29 > @Lab 3");
            Reads("换教室", "各位同学，本周三的 ABC123 讲座上课地点改到主楼201，时间不变。", "Room 12-23 > @主楼201");
            Reads("", "ABC123 实验课这周四在三号机房上课，不在二号机房。", "Room 12-24 > @三号机房");
            Reads("", "The ABC123 lab on Friday, 25 December is moved from 2 pm to 4 pm, at DK B.", "Moved 12-25 14:00 > 16:00 @DK B");
            // nothing of a room: a format, a group, a question, one that did not change, two classes at once
            Reads("", "The report format is changed to PDF.", "none");
            Reads("", "The assignment on Wednesday has been changed to group work.", "none");
            Reads("", "Has the venue of Wednesday's lecture been changed to DK B?", "none");
            Reads("", "The venue has not been changed to DK B.", "none");
            Reads("ABC123 quiz", "ABC123 Quiz 2 will be held on Monday, 28 December, 3 pm at DK1.", "none");
            Reads("", "Wednesday's lecture will be held at DK B instead of DK A, and Friday's tutorial at DK C.", "none");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("4-4 notice: mails as a school sends them, none of them looked at while the reading was written", () =>
        {
            var problems = new List<string>();
            void Reads(string subject, string body, string expected)
            {
                var n = ChangeNotice.Read(subject, body, NoticeSent);
                var got = n is null ? "none" : $"{n.Kind} {n.Clue.OldDate:MM-dd} {n.Clue.OldStart} > {n.Date:MM-dd} {n.Start}{(n.Link is null ? "" : " link")}{(n.HourUnsure ? " ?" : "")}";
                got = System.Text.RegularExpressions.Regex.Replace(got, @"\s+", " ").Trim();
                if (got != expected) problems.Add($"\"{subject}\" / \"{body.Replace("\n", " / ")}\": {got}, not {expected}");
            }

            Reads("CST201 tutorial", "Dear students, tomorrow's CST201 tutorial is cancelled due to a staff meeting.", "Cancelled 12-22 >");
            Reads("MGT105 test", "The MGT105 test originally scheduled on 30 December at 9 am will be held on 6 January 2027 at 9 am instead.", "Moved 12-30 09:00 > 01-06 09:00");
            Reads("CST201 实验课取消", "各位同学，原定于12月24日下午2点的CST201实验课因老师出差取消，补课时间另行通知。", "Cancelled 12-24 14:00 >");
            Reads("Quiz 2", "Quiz 2 will be brought forward to Wednesday, 23 December, 2 pm.", "Moved > 12-23 14:00");
            Reads("Assignment 2 deadline", "The deadline for Assignment 2 has been extended to 5 January 2027, 11:59 pm.", "Moved > 01-05 23:59");
            Reads("Assignment 2", "Good news: Assignment 2 is now due on 5 January 2027 instead of 28 December.", "Moved 12-28 > 01-05");
            Reads("作业二延期", "作业二的截止时间由12月28日延长到1月5日晚上11点。", "Moved 12-28 > 01-05 23:00");
            Reads("Class on Thursday", "No class on Thursday, 24 December. Enjoy the holidays!", "Cancelled 12-24 >");
            Reads("线上课通知", "周三的 CST201 讲座照常上课，会议链接换成 https://example.zoom.us/j/123456789 ，时间不变。", "Link 12-23 > link");
            Reads("Consultation", "I have to move our meeting on Wednesday, 23 December, 3 pm. Could we meet on Monday, 28 December, 11 am?", "none");
            Reads("Room change", "The CST201 lecture on Wednesday, 23 December will be in DK2 instead of DK1. The time stays the same.", "Moved 12-23 >");
            Reads("Holiday notice", "The library is closed on 25 December and opens again on 28 December, 9 am.", "none");
            Reads("Event cancelled?", "Some of you asked whether the talk on 23 December is cancelled. It is not: see you there.", "none");
            // written after the first thirteen were put right
            Reads("讨论课", "原定12月24日下午2点的讨论课将于12月29日4点进行，地点不变。", "Moved 12-24 14:00 > 12-29 16:00");
            Reads("作业三", "由于系统维护，作业三的提交时间顺延至1月4日。", "Moved > 01-04");
            Reads("Quiz 2", "Quiz 2 is now on Wednesday, 23 December, 2 pm.", "Moved > 12-23 14:00");
            Reads("Course registration", "Course registration has been extended until 30 December 2026.", "Moved > 12-30");
            Reads("Assignment 3", "The deadline for Assignment 3 remains 28 December.", "none");
            Reads("Form", "The form is now on the website. Submit it by 28 December.", "none");
            Reads("讲座", "讲座没有取消，12月23日下午2点照常举行。", "none");
            Reads("Lab", "Is the lab on 24 December cancelled? Ask your tutor.", "none");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("4-4 type of an entry: kept as one of four, stays when the entry is moved, comes with a confirmed card, one the student chose after a confirmed change outlives its undo, and an old entry has none", async () =>
        {
            var own = Own("entry-type");
            Directory.CreateDirectory(own);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var problems = new List<string>();
                void Is(string what, string? got, string? expected) { if (got != expected) problems.Add($"{what}: {got ?? "none"}, not {expected ?? "none"}"); }
                async Task<string?> TypeOf(string title) => (await rt.Schedule.ListRangeAsync("2026-12-01", "2027-01-31")).Single(b => b.Title == title).Category;

                var exam = await rt.Schedule.AddAsync("2026-12-28", "09:00", "11:00", "ABC123 Final", null, category: ScheduleCategory.Exam);
                await rt.Schedule.AddAsync("2026-12-28", "14:00", "15:00", "ABC123 Lab", null, category: "party");
                await rt.Schedule.AddAsync("2026-12-29", "14:00", "15:00", "Lunch", null);
                Is("an exam", await TypeOf("ABC123 Final"), "exam");
                Is("a word that is no type", await TypeOf("ABC123 Lab"), null);
                Is("not said", await TypeOf("Lunch"), null);
                await rt.Schedule.UpdateAsync(exam, "2026-12-30", "10:00", "12:00", "ABC123 Final");
                Is("the student moves it", await TypeOf("ABC123 Final"), "exam");
                if (!await rt.Schedule.SetCategoryAsync(exam, ScheduleCategory.Class) || await rt.Schedule.SetCategoryAsync(9999, ScheduleCategory.Class)) problems.Add("setting it says the wrong thing");
                Is("set again", await TypeOf("ABC123 Final"), "class");
                await rt.Schedule.SetCategoryAsync(exam, null);
                Is("cleared", await TypeOf("ABC123 Final"), null);
                await rt.Schedule.SetCategoryAsync(exam, ScheduleCategory.Exam);

                // a card that says it, one that does not, and one with a word that is none of the four
                foreach (var (title, said, expected) in new[] { ("Quiz 1", "exam", "exam"), ("Walk", null, null), ("Trip", "holiday", null) })
                {
                    var block = new System.Text.Json.Nodes.JsonObject { ["date"] = "2027-01-04", ["start"] = "09:00", ["end"] = "10:00", ["title"] = title };
                    if (said is not null) block["category"] = said;
                    if (!rt.Gate.Approve(rt.Gate.Propose(title, "made up", PlannerTools.TargetScheduleAdd, block.ToJsonString()).Id).Ok) problems.Add($"{title} was not written");
                    Is($"the card of {title}", await TypeOf(title), expected);
                }

                // a confirmed change keeps the type, and so does the entry an undo puts back
                var update = new System.Text.Json.Nodes.JsonObject { ["id"] = exam, ["date"] = "2027-01-05", ["start"] = "10:00", ["end"] = "12:00", ["title"] = "ABC123 Final" };
                var moved = rt.Gate.Propose("ABC123 Final", "made up", PlannerTools.TargetScheduleUpdate, update.ToJsonString());
                if (!rt.Gate.Approve(moved.Id).Ok) problems.Add("the change was not written");
                Is("changed by a card", await TypeOf("ABC123 Final"), "exam");
                await rt.Schedule.SetCategoryAsync(exam, ScheduleCategory.Class);
                // the student set it since, so the undo leaves it unless it is ticked (4-3 R5)
                if (rt.Gate.Undo(moved.Id) is not { Ok: false, Left: 1 }) problems.Add("what the student changed since was not left");
                if (!rt.Gate.Undo(moved.Id, rt.Gate.PreviewUndo(moved.Id).Items.Select(i => i.Key).ToList()).Ok) problems.Add("the change was not undone");
                Is("undone: the type the student chose since stays", await TypeOf("ABC123 Final"), "class");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop(own); }
        });

        await Check("4-4 notice by mail: the card changes the entry; several are asked about; a second mail changes the same card; called off comes off; what is so already makes no card", async () =>
        {
            var own = Own("notice-mail");
            Directory.CreateDirectory(own);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                async Task Entry(string date, string start, string end, string title, string? place = null) => await rt.Schedule.AddAsync(date, start, end, title, null, place: place);
                await Entry("2026-12-30", "09:00", "10:00", "ABC123 Quiz 1", "DK1");
                await Entry("2026-12-25", "10:00", "12:00", "ABC123 Lecture");
                await Entry("2026-12-25", "10:00", "12:00", "MTH105 Lecture");
                await Entry("2026-12-29", "11:00", "12:00", "ABC221 Tutorial");

                var problems = new List<string>();
                async Task<IReadOnlyList<MailFacts>> Read(params (string Key, string Subject, string Body)[] mails)
                {
                    var poller = new InfoPoller(rt.Raw, rt.Gate, [new FixedSource(mails.Select(m => new FetchedItem("email", "folder", m.Subject, m.Body, Key: m.Key, When: NoticeSent.AddHours(8))).ToArray())],
                        Path.Combine(own, "state", "settings.json"), mail: rt.Mail) { Notices = rt.Notices };
                    var read = await poller.RunAsync(NoticeSent);
                    return rt.Mail.OfRead(read.Mail!.ReadId);
                }

                Proposal? CardOf(IReadOnlyList<MailFacts> rows, string subject) => rows.FirstOrDefault(r => r.Subject == subject)?.ProposalId is { } id ? rt.Gate.Get(id) : null;
                string Writes(Proposal? card) => card is null ? "no card" : string.Join(" + ", card.Changes.Select(c => c.Target + " " + string.Join(" ",
                    new[] { "date", "due", "start", "end" }.Select(n => System.Text.Json.JsonDocument.Parse(c.Payload).RootElement.TryGetProperty(n, out var v) ? v.GetString() : null).Where(v => v is { Length: > 0 }))));
                void Is(string what, string got, string expected) { if (got != expected) problems.Add($"{what}: {got}, not {expected}"); }

                const string Quiz = "Change of time: ABC123 Quiz 1", Friday = "Lecture on Friday", Off = "ABC221 tutorial cancelled", Again = "ABC123 Quiz 1 moved again";
                var first = await Read(("q", Quiz, "ABC123 Quiz 1\nOld time: Wednesday, 30 December, 9 am\nNew time: Thursday, 31 December, 11 am"),
                    ("f", Friday, "The lecture on Friday, 25 December at 10 am has been moved to Saturday, 26 December, 10 am."),
                    ("o", Off, "Dear all, the ABC221 tutorial on Tuesday, 29 December is cancelled. See you in the new year."),
                    ("n", "ABC123 Quiz 2", "ABC123 Quiz 2 will be held on Monday, 28 December, 3 pm at DK1."));
                var (quiz, friday, off) = (CardOf(first, Quiz), CardOf(first, Friday), CardOf(first, Off));
                Is("the quiz", Writes(quiz), "schedule.update 2026-12-31 11:00 12:00");
                if (quiz is not null && NoticeChanges.ToldBy(quiz) is not { Kind: ChangeNoticeKind.Moved, Entry: { Title: "ABC123 Quiz 1", WasStart: "09:00", Start: "11:00" } }) problems.Add("the quiz's card does not say which entry");
                Is("the tutorial", Writes(off), "schedule.archive 2026-12-29 11:00 12:00");
                if (CardOf(first, "ABC123 Quiz 2") is not { } fresh || NoticeChanges.ToldBy(fresh) is not null) problems.Add("a new quiz is not a plain new card");

                // several come close: the card is something new until the student says which
                var told = friday is null ? null : NoticeChanges.ToldBy(friday);
                if (told is not { Asks: true, Maybe.Count: 2 }) problems.Add($"the lecture: asks {told?.Asks}, {told?.Maybe.Count} entries; {Writes(friday)}");
                else
                {
                    var asNew = Writes(friday);
                    var asked = await rt.Notices.AskedAsync(told, NoticeSent);
                    var mth = asked.Single(t => t.Title.StartsWith("MTH105", StringComparison.Ordinal)).Key;
                    var abc = asked.Single(t => t.Title.StartsWith("ABC123", StringComparison.Ordinal)).Key;
                    if (!await rt.Notices.PickAsync(friday!.Id, mth, NoticeSent)) problems.Add("the first pick was refused");
                    Is("picked", Writes(rt.Gate.Get(friday.Id)), "schedule.update 2026-12-26 10:00 12:00");
                    if (!await rt.Notices.PickAsync(friday.Id, NoticeChanges.New, NoticeSent)) problems.Add("none of them was refused");
                    Is("none of them", Writes(rt.Gate.Get(friday.Id)), asNew);
                    if (await rt.Notices.PickAsync(friday.Id, "block:9999", NoticeSent)) problems.Add("an entry that was not asked about was taken");
                    if (!await rt.Notices.PickAsync(friday.Id, abc, NoticeSent) || !rt.Gate.Approve(friday.Id).Ok) problems.Add("the last pick was not written");
                    var day = string.Join(", ", (await rt.Schedule.ListRangeAsync("2026-12-25", "2026-12-26")).Select(b => $"{b.Date} {b.Start}-{b.End} {b.Title}"));
                    Is("the calendar", day, "2026-12-25 10:00-12:00 MTH105 Lecture, 2026-12-26 10:00-12:00 ABC123 Lecture");
                }

                // design 63, B10: only another room: the card changes the place, the hours stay; told a second time it makes no card
                await Entry("2026-12-23", "10:00", "12:00", "CAT304 Lecture", "DK A");
                const string Room = "CAT304 lecture this week", RoomAgain = "Reminder: CAT304 lecture";
                var moved = await Read(("r", Room, "CAT304 lecture this Wednesday will be held at DK B instead of DK A. Time remains the same."));
                var room = CardOf(moved, Room);
                Is("another room", Writes(room), "schedule.update 2026-12-23 10:00 12:00");
                if (room is not null && (!room.Changes[0].Payload.Contains("\"place\":\"DK B\"", StringComparison.Ordinal) || !room.Summary.Contains("DK A", StringComparison.Ordinal))) problems.Add("the room's card: " + room.Changes[0].Payload + " / " + room.Summary);
                if (room is null || !rt.Gate.Approve(room.Id).Ok) problems.Add("the room was not written");
                Is("the same room again", Writes(CardOf(await Read(("r2", RoomAgain, "CAT304 lecture this Wednesday will be held at DK B instead of DK A.")), RoomAgain)), "no card");

                // R4: moved again before it was confirmed: the same card, no second one, and the card shows the later mail
                var waiting = rt.Gate.Pending().Count;
                var second = await Read(("q2", Again, "ABC123 Quiz 1 on Thursday, 31 December, 11 am is now moved to Friday, 1 January 2027, 10 am."));
                Is("moved again", $"{second[0].SkipReason} {Writes(quiz is null ? null : rt.Gate.Get(quiz.Id))}, cards {rt.Gate.Pending().Count - waiting}", "changed schedule.update 2027-01-01 10:00 11:00, cards 0");
                if (quiz is not null && (!rt.Mail.ByProposal([quiz.Id]).TryGetValue(quiz.Id, out var shown) || shown.Subject != Again)) problems.Add("the card shows the earlier mail");
                if (quiz is not null && !rt.Gate.Approve(quiz.Id).Ok || off is not null && !rt.Gate.Approve(off.Id).Ok) problems.Add("a card was not written");
                var rest = string.Join(", ", (await rt.Schedule.ListRangeAsync("2026-12-28", "2027-01-05")).Select(b => $"{b.Date} {b.Start}-{b.End} {b.Title} {b.Place}".Trim()));
                Is("after both", rest, "2027-01-01 10:00-11:00 ABC123 Quiz 1 DK1");

                // it is like that already
                var third = await Read(("q3", "Reminder: ABC123 Quiz 1 moved", "ABC123 Quiz 1 is moved to Friday, 1 January 2027, 10 am."));
                Is("told again", $"{third[0].SkipReason ?? "card"} {third[0].ProposalId}", "same ");

                // the user's rule of 12-24: the student moves it, written at once; a mail that gives another time asks again, and nothing changes before 「确认」
                async Task<string> Now() => string.Join(", ", (await rt.Schedule.ListRangeAsync("2026-12-28", "2027-01-05")).Select(b => $"{b.Date} {b.Start}-{b.End} {b.Title} {b.Place}".Trim()));
                var row = (await rt.Schedule.ListRangeAsync("2027-01-01", "2027-01-01")).Single();
                var mine = rt.Gate.Propose("Change: ABC123 Quiz 1", "made up", PlannerTools.TargetScheduleUpdate, $$$"""{"id":{{{row.Id}}},"date":"2027-01-02","start":"14:00","end":"15:00","title":"ABC123 Quiz 1","place":"DK1","reason":"changed in the chat","was":{"date":"2027-01-01","start":"10:00","end":"11:00"}}""");
                if (!rt.Gate.Approve(mine.Id).Ok) problems.Add("the student's change was not written");
                const string Late = "Last reminder: ABC123 Quiz 1 moved";
                var fourth = await Read(("q4", Late, "ABC123 Quiz 1 is moved to Friday, 1 January 2027, 10 am."));
                var asks = CardOf(fourth, Late);
                Is("a mail after the student's own change", $"{asks?.Status} {Writes(asks)}", "Pending schedule.update 2027-01-01 10:00 11:00");
                Is("until it is confirmed", await Now(), "2027-01-02 14:00-15:00 ABC123 Quiz 1 DK1");
                if (asks is not null && !rt.Gate.Approve(asks.Id).Ok) problems.Add("the mail's card was not written");
                Is("once it is confirmed", await Now(), "2027-01-01 10:00-11:00 ABC123 Quiz 1 DK1");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Drop(own); }
        });
    }
}
