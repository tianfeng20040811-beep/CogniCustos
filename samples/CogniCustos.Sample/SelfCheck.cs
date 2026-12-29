using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Headless check for the sample's wiring: build a runtime in a throwaway directory,
/// read what the shell would show, then confirm an incoming item the way the dialog
/// does and verify the row really landed in SQLite. Run with <c>--check</c>.
/// </summary>
internal static partial class SelfCheck
{
    /// <summary>A model that always gives the same four-line answer, longer than the old 120-character cut.</summary>
    private sealed class FixedAnswerModel : IModelProvider
    {
        public const string Answer =
            "可以分三步复习：\n第一步，把第三章的例题重新做一遍，只看题目，不看答案，做完再对照讲义第 12 到 15 页。\n"
            + "第二步，把做错的地方和讲义上的原文抄在复习表里，每条只写一句要点。\n第三步，做课后练习一到五，做完再看答案，错的题第二天再做一次。";

        public string Id => "check:fixed";

        public ModelRole Role => ModelRole.Reasoning;

        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) =>
            Task.FromResult(System.Text.Json.JsonSerializer.Serialize(new { action = "answer", text = Answer }));

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private sealed class NamedModel(string id) : IModelProvider
    {
        public string Id => id;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult(string.Empty);
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    public static int Run()
    {
        var root = Path.Combine(Environment.CurrentDirectory, "artifacts", "sample-check");
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        Directory.CreateDirectory(root);

        // design 39, Z2 (g): the real protector is set and one value goes through Windows DPAPI and back
        if (SecretBox.Protector is null || SecretBox.Seal("made-up-key-39") is not { } sealedCheck
            || sealedCheck.Contains("made-up-key-39") || SecretBox.Open(sealedCheck) != "made-up-key-39")
        {
            Console.WriteLine("CHECK FAIL: secrets are not sealed with DPAPI (design 39, Z2)");
            return 1;
        }

        Console.WriteLine("secrets  : DPAPI round trip ok");
        if (Environment.GetEnvironmentVariable("CC_CHECK_ONLY") is { Length: > 0 } only) return RunOnly(root, only); // SelfCheck.Only.cs

        try
        {
            var runtime = CogniCustosRuntime.Create(root);
            var source = new RuntimeShellDataSource(runtime);

            var line = source.Attention(DateTime.Now);
            // 12-07: one day for the before/after count, so a check that crosses midnight compares the same 30 days
            var checkDay = DateTime.Today;
            var plan = source.CalendarCard();
            var pending = source.PendingCard();
            var notes = source.NoteCard();

            Console.WriteLine($"line     : {line.Count} entries");
            Console.WriteLine($"plan     : {plan.Items.Count} blocks");
            Console.WriteLine($"incoming : {pending.Items.Count} proposals");
            Console.WriteLine($"notes    : {notes.Items.Count} paragraphs");

            var before = runtime.Schedule
                .ListRangeAsync(checkDay.ToString("yyyy-MM-dd"), checkDay.AddDays(30).ToString("yyyy-MM-dd"))
                .GetAwaiter().GetResult().Count;

            var item = pending.Items.FirstOrDefault();
            if (item is null)
            {
                Console.WriteLine("CHECK FAIL: no incoming item to confirm");
                return 1;
            }

            source.IncomingConfirmed(item);

            var after = runtime.Schedule
                .ListRangeAsync(checkDay.ToString("yyyy-MM-dd"), checkDay.AddDays(30).ToString("yyyy-MM-dd"))
                .GetAwaiter().GetResult().Count;
            var stillPending = runtime.Gate.Pending().Count;

            Console.WriteLine($"approve  : blocks {before} -> {after}, pending left {stillPending}");

            // a two-landing-point set must show up as two rows on the incoming card
            // 12-14 ruling: the day counts from today, so the check does not expire with the calendar
            var rowsDay = DateTime.Today.AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            runtime.Gate.ProposeSet("two lands", "card shows one row per landing point", new[]
            {
                new Change("tasks.add", $$"""{"title":"row one","due":"{{rowsDay}}","level":"short"}"""),
                new Change("schedule.add", $$"""{"date":"{{rowsDay}}","start":"10:00","end":"11:00","title":"row two"}"""),
            });

            var setRows = source.PendingCard().Items;
            var multiOk = setRows.Count >= 2
                          && setRows.Any(row => row.Title.Contains("row one"))
                          && setRows.Any(row => row.Title.Contains("row two"))
                          && setRows.Any(row => row.When is not null && row.When.Contains("共 2 处写入"));

            Console.WriteLine($"card rows: {setRows.Count} (multi landing point: {multiOk})");

            // study page and review sheet: written through the source, read back from SQLite
            source.StudyOpened(Path.Combine(root, "lecture.pdf"), "lecture.pdf", 12);
            source.StudyPageSeen(Path.Combine(root, "lecture.pdf"), 7);
            source.StudyAsked(Path.Combine(root, "lecture.pdf"), 7, "what does this mean?");
            var studied = source.StudyDocuments().SingleOrDefault();
            var (kept, refused) = source.ReviewAdd(new ReviewDraft(Path.Combine(root, "lecture.pdf"), "lecture.pdf", 7,
                "what does this mean?", "The point in one line.", ReviewKinds.Fallback, "boxed words", "the full answer"));
            var (_, badKind) = source.ReviewAdd(new ReviewDraft(Path.Combine(root, "lecture.pdf"), "lecture.pdf", 7,
                "q", "p", "guessed", "", "a"));
            var edited = kept is not null && source.ReviewUpdateKeyPoint(kept.Id, "My own words.") is null;
            var review = source.ReviewItems();
            var studyOk = studied is { PageCount: 12, LastPage: 7, QuestionCount: 1 }
                          && refused is null && badKind is not null
                          && edited && review.Count == 1 && review[0].KeyPoint == "My own words."
                          && review[0].KeyPointKind == ReviewKinds.User;
            Console.WriteLine($"study    : documents {source.StudyDocuments().Count}, review {review.Count}, ok {studyOk}");

            // the AI notes page: the AI's record and a section, read and edited through the real source
            runtime.Sandbox.WriteSectionAsync("brief", "written by the AI").GetAwaiter().GetResult();
            var written = source.SandboxSections().Single(x => x.Key == "brief");
            var sectionMarked = source.SandboxMarkChecked(written.EntryId) is null
                         && !source.SandboxSections().Single(x => x.Key == "brief").Unchecked;
            var guided = source.SandboxSetGuidance("no revision on Friday afternoons") is null
                         && source.SandboxGuidance() == "no revision on Friday afternoons";
            var briefBefore = source.SandboxSections().Single(x => x.Key == "brief");
            var editFailure = source.SandboxEdit("brief", "edited by the user");
            var briefAfter = source.SandboxSections().Single(x => x.Key == "brief");
            // a "## " line in the AI's notes must not cut the today page's note apart
            runtime.Sandbox.WriteSectionAsync("notes", "first line\n## a heading\nlast line").GetAwaiter().GetResult();
            var wholeNote = source.NoteCard().Items.Any(item => item.Title.Contains("last line"));
            // review 12-23, 1, 4, 7, 8, 12: a note written with the plus is stored, stays one with an empty line in it, and stays when
            // the AI writes; a second source is the program opened again
            var added = source.NoteEdited(null, "bring the lab coat\r\n\r\nand the form");
            runtime.Tools.Find("sandbox.write")!.InvokeAsync(new Dictionary<string, string> { ["section"] = "notes", ["content"] = "written later by the AI" }).GetAwaiter().GetResult();
            source.NoteCard();
            var plusNote = source.NoteCard().Items.SingleOrDefault(item => item.Title.StartsWith("bring", StringComparison.Ordinal));
            var changedNote = plusNote is not null && plusNote.Title.EndsWith("and the form", StringComparison.Ordinal) && source.NoteEdited(plusNote, "bring the coat") is null;
            var reopened = new RuntimeShellDataSource(runtime).NoteCard().Items.Select(item => item.Title).ToList();
            var plusOk = added is null && changedNote && reopened.SequenceEqual(["bring the coat", "written later by the AI"]);
            Console.WriteLine($"notes    : {string.Join(" | ", reopened)}, ok {plusOk}");
            var sandboxOk = plusOk && written.Unchecked && sectionMarked && guided && briefBefore is { Text: "written by the AI", EditedByUser: false }
                            && editFailure is null && briefAfter is { Text: "edited by the user", EditedByUser: true } && wholeNote;
            Console.WriteLine($"sandbox  : mark {sectionMarked}, guidance {guided}, edit {editFailure is null && briefAfter.EditedByUser}, whole note {wholeNote}");

            // the privacy section: the real outbound audit, read through the source
            runtime.Audit.Record(new OutboundRecord(DateTimeOffset.Now, "stub://check", "hash", 12, true, "refused-no-consent",
                ["student_id: ******32"]));
            var records = source.OutboundRecords(10);
            var privacyOk = records.Any(r => r.Decision == "refused-no-consent" && r.Provider == "stub://check"
                                             && r.Reasons.Contains("student_id: ******32"));
            Console.WriteLine($"privacy  : outbound records {records.Count}, ok {privacyOk}");

            // the calendar and the reminders from one list (design 12, 8.4), at a fixed noon so nothing straddles midnight
            var clock = DateTime.Today.AddHours(12);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var todayText = clock.ToString("yyyy-MM-dd", inv);
            var soonId = runtime.Schedule.AddAsync(todayText, "12:10", "13:00", "check: starts soon", null).GetAwaiter().GetResult();
            runtime.Schedule.AddAsync(todayText, "15:00", "15:50", "check: starts later", null).GetAwaiter().GetResult();
            runtime.Schedule.AddAsync(todayText, "18:00", "19:00", "check: exam", null).GetAwaiter().GetResult();
            runtime.Tasks.AddAsync("check: exam", todayText).GetAwaiter().GetResult();
            source.AddTask("check: due today", clock.Date);
            var dueTask = source.Tasks().Single(t => t.Title == "check: due today");

            // 2. what reminds and what is only listed
            var list = source.Attention(clock);
            var soonRow = list.SingleOrDefault(r => r.Title == "check: starts soon");
            var laterRow = list.SingleOrDefault(r => r.Title == "check: starts later");
            var dueRow = list.SingleOrDefault(r => r.Title == "check: due today");
            var windowsOk = soonRow is { Reminding: true, Phase: ReminderNotice.Soon } && laterRow is { Reminding: false }
                            && dueRow is { Phase: ReminderNotice.DueToday, Reminding: true };

            // 3. the list and the calendar say the same (I1, I2); the pair is one item
            var items = source.CalendarItems(clock.Date, clock.Date);
            var sameNames = list.Where(r => r.ItemRef.Length > 0 && r.At.Date == clock.Date).All(r => items.Any(i => i.Ref == r.ItemRef && i.Title == r.Title));
            var notOver = items.Where(i => !(i.Start is { } s && clock.Date + (i.End ?? s) <= clock))
                .All(i => list.Any(r => r.ItemRef == i.Ref));
            var exams = items.Where(i => i.Title == "check: exam").ToList();
            var pairs = items.Count(i => i.PairedRef is not null);
            var calendarOk = sameNames && notOver && exams.Count == 1 && exams[0].PairedRef is not null;
            Console.WriteLine($"calendar : items today {items.Count}, deadlines {items.Count(i => i.IsDeadline)}, pairs {pairs}, ok {calendarOk}");

            // 4. a dismissal is kept in the database: a second source on the same folder agrees
            var dismissedOk = soonRow is not null && source.DismissReminder(soonRow.Key, clock) is null;
            var again = new RuntimeShellDataSource(runtime).Attention(clock);
            var afterRestart = again.Count(r => r.Reminding);
            var restartOk = again.Single(r => r.Title == "check: starts soon").Reminding == false
                            && again.Single(r => r.Title == "check: due today").Reminding;

            // 5. deleted and done: gone from both
            source.DeleteCalendarEntry(soonId.ToString(inv));
            source.SetTaskDone(dueTask.Id, true);
            var afterWrites = source.Attention(clock);
            var itemsAfter = source.CalendarItems(clock.Date, clock.Date);
            var followsOk = afterWrites.All(r => r.Title is not ("check: starts soon" or "check: due today"))
                            && itemsAfter.All(i => i.Title is not ("check: starts soon" or "check: due today"));

            // 6. nothing unconfirmed reminds; once confirmed it does
            // 12-07: timed against the check's own noon clock, not the wall clock. "Now + 20 minutes" wrapped past
            // midnight from 23:40 on (start 00:xx, already over), so a package checked late in the evening failed
            var waitingSet = runtime.Gate.ProposeSet("check: waiting", "made up", new[]
            {
                new Change("schedule.add", $$"""{"date":"{{todayText}}","start":"{{clock.AddMinutes(20).ToString("HH:mm", inv)}}","end":"23:59","title":"check: waiting"}"""),
            });
            // design 12, F13: while it waits it shows only labelled as waiting (never as a confirmed entry)
            var hiddenWhileWaiting = source.Attention(clock).Where(r => r.Title == "check: waiting").All(r => r.Kind == ReminderCard.WaitingKind)
                                     && source.CalendarItems(clock.Date, clock.Date).Where(i => i.Title == "check: waiting").All(i => i.Waiting);
            var waitingCard = source.PendingCard().Items.First(i => i.Ref == waitingSet.Id);
            var confirmedWaiting = source.IncomingConfirmed(waitingCard) is null;
            var shownOnceConfirmed = source.CalendarItems(clock.Date, clock.Date).Any(i => i.Title == "check: waiting" && !i.Waiting)
                                     && source.Attention(clock).Any(r => r.Title == "check: waiting");
            var reminderOk = windowsOk && calendarOk && dismissedOk && restartOk && followsOk && hiddenWhileWaiting && confirmedWaiting && shownOnceConfirmed;
            Console.WriteLine($"reminder : listed {list.Count}, reminding {list.Count(r => r.Reminding)}, after dismiss {source.Attention(clock).Count(r => r.Reminding)}, after restart {afterRestart}, ok {reminderOk}");
            if (!reminderOk)
                Console.WriteLine($"           windows {windowsOk}, calendar {calendarOk}, dismissed {dismissedOk}, restart {restartOk}, follows {followsOk}, hidden {hiddenWhileWaiting}, confirmed {confirmedWaiting && shownOnceConfirmed}");

            // tasks (proposal UC06) through the demo data source
            var addedTask = source.AddTask("check: write the report", DateTime.Today.AddDays(2)) is null;
            var mine = source.Tasks().SingleOrDefault(t => t.Title == "check: write the report");
            var finished = mine is not null && source.SetTaskDone(mine.Id, true) is null
                           && source.Tasks().Single(t => t.Id == mine.Id).Done;
            var removed = mine is not null && source.DeleteTask(mine.Id) is null && source.Tasks().All(t => t.Id != mine.Id);
            var tasksOk = addedTask && mine?.Due == DateTime.Today.AddDays(2) && finished && removed;
            Console.WriteLine($"tasks    : added {addedTask}, finished {finished}, removed {removed}, ok {tasksOk}");

            // correcting a pending item before confirming it (proposal UC10): a refused correction
            // changes nothing; a good one is what confirming writes, with the hidden fields kept
            var mailLike = runtime.Gate.ProposeSet("2027-03-02 Report", "Source: example", new[]
            {
                new Change("tasks.add", """{"title":"Submit report","due":"2027-03-02","level":"mid"}"""),
                new Change("schedule.add", """{"date":"2027-03-02","start":"09:00","end":"10:00","title":"Report due","place":null}"""),
            });
            var toCorrect = source.PendingCard().Items.First(i => i.Ref == mailLike.Id);
            var draft = source.PendingDraftOf(toCorrect);
            var moved = new DateTime(2027, 3, 9);
            var refusedRevision = draft is null ? null : source.RevisePending(toCorrect, draft with { Start = "11:00", End = "10:00" });
            var revision = draft is null ? "no draft" : source.RevisePending(toCorrect, draft with
            {
                Title = "Report due (moved)", Date = moved, Due = moved, Start = "14：00", End = "15:30", Place = "Room 2",
            });
            var shownAfter = source.PendingCard().Items.Where(i => i.Ref == mailLike.Id).Select(i => i.Title).ToList();
            source.IncomingConfirmed(toCorrect);
            var movedBlocks = runtime.Schedule.ListRangeAsync("2027-03-09", "2027-03-09").GetAwaiter().GetResult();
            var movedTask = runtime.Tasks.ListAsync().GetAwaiter().GetResult().SingleOrDefault(t => t.Title == "Report due (moved)");
            var oldDay = runtime.Schedule.ListRangeAsync("2027-03-02", "2027-03-02").GetAwaiter().GetResult();
            var reviseOk = draft is { HasEvent: true, HasTask: true, Title: "Report due" } && draft.Due == new DateTime(2027, 3, 2)
                           && refusedRevision is not null && revision is null
                           && shownAfter.Any(line => line.Contains("14:00") && line.Contains("Report due (moved)"))
                           && movedBlocks.Count == 1 && movedBlocks[0] is { Start: "14:00", End: "15:30" } && PlannerTools.Shown(movedBlocks[0]).Contains("Room 2")
                           && movedTask is { Due: "2027-03-09", Level: "mid" } && oldDay.Count == 0
                           && (runtime.Gate.Get(mailLike.Id)?.Summary.Contains("Report due") ?? false);
            Console.WriteLine($"revise   : refused bad time {refusedRevision is not null}, saved {revision is null}, ok {reviseOk}{(revision is null ? "" : ": " + revision)}");

            // a proposal that only writes a task is headed with the task's name
            var taskOnly = runtime.Gate.ProposeSet("internal title", "", new[]
            {
                new Change("tasks.add", """{"title":"Read chapter 3","due":"2027-03-02","level":"short"}"""),
            });
            var headed = source.PendingCard().Items.Single(i => i.Ref == taskOnly.Id).Heading;
            var headingOk = headed == "Read chapter 3";
            runtime.Gate.Reject(taskOnly.Id);
            Console.WriteLine($"heading  : {headed}, ok {headingOk}");

            // sample items are written once, marked as samples: cleared away, they stay away on restart
            var used = CogniCustosRuntime.Create(Path.Combine(root, "restart"));
            var firstRun = new RuntimeShellDataSource(used);
            var marked = firstRun.Tasks().Count == 2 && firstRun.Tasks().All(t => t.Title.Contains(PromptLanguage.L("示例", "Sample")));
            foreach (var task in firstRun.Tasks()) firstRun.DeleteTask(task.Id);
            foreach (var waiting in used.Gate.Pending()) used.Gate.Reject(waiting.Id);
            foreach (var block in used.Schedule.ListRangeAsync("0000-01-01", "9999-12-31").GetAwaiter().GetResult())
                used.Schedule.DeleteAsync(block.Id).GetAwaiter().GetResult();
            var restarted = new RuntimeShellDataSource(used);
            var seedOk = marked && restarted.Tasks().Count == 0 && used.Gate.Pending().Count == 0 && restarted.NoteCard().Items.Count == 0
                         && used.Schedule.ListRangeAsync("0000-01-01", "9999-12-31").GetAwaiter().GetResult().Count == 0;
            Console.WriteLine($"restart  : samples marked {marked}, nothing back {seedOk}, ok {seedOk}");

            // the badge names the model that would answer, borrowed ones included
            var badgeRuntime = CogniCustosRuntime.Create(Path.Combine(root, "badge"));
            badgeRuntime.AddModel(new NamedModel("ollama:check-model")); // a borrowed model, without needing Ollama
            var badge = new RuntimeShellDataSource(badgeRuntime).AnsweringModelName();
            var badgeOk = badge == "Ollama · check-model";
            Console.WriteLine($"badge    : {badge}, ok {badgeOk}");

            // the whole answer comes back through the data source, with its note apart (11-29: the
            // panel used to get only the first line, so a note in front of an answer hid the answer)
            var answerRuntime = CogniCustosRuntime.Create(Path.Combine(root, "answer"));
            answerRuntime.AddModel(new FixedAnswerModel());
            // how to revise is the model's to answer; where the exam is, the program says itself (F20, 12-24)
            const string asked = "期中考试怎么复习";
            answerRuntime.Raw.Put("calendar", "portal.example", "期中考试复习：第一章到第五章，2027-03-02，第三讲堂。", "2027 期中考试复习（未确认）");
            IShellDataSource answerSource = new RuntimeShellDataSource(answerRuntime); // through the seam the panel uses
            var answered = answerSource.AskReplyAsync(asked).GetAwaiter().GetResult();
            var record = answerSource.SandboxRequests(10).FirstOrDefault();
            var answerOk = answered is not null && answered.Answer == FixedAnswerModel.Answer
                           && answered.Notes.Count == 1 && answered.Notes[0].Contains('#')
                           && !answered.Answer.Contains(answered.Notes[0])
                           && record is { Question: asked, Model: "check:fixed", Checked: false } && record.Answer == FixedAnswerModel.Answer;
            Console.WriteLine($"answer   : {answered?.Answer.Length ?? 0} characters on {answered?.Answer.Split('\n').Length ?? 0} lines, notes {answered?.Notes.Count ?? 0}, ok {answerOk}" + (answerOk ? string.Empty : " | " + string.Join(" | ", answered?.Notes ?? [])));
            // design 46, 2-2: the search result for that question names the record the AI notes page shows
            var noteHit = answerSource.Search(asked).FirstOrDefault(h => h.Kind == SearchGroupKind.Notes);
            var noteRefOk = record is { Group.Length: > 0 } && noteHit?.Ref == "requests:" + record.Group;
            Console.WriteLine($"note ref : {noteHit?.Ref ?? "none"} for group {record?.Group ?? "none"}, ok {noteRefOk}");

            // plan A4: a student who uses the app in English from the start sees English. A second data
            // folder is made after the switch, so its first-run items and every text the program writes
            // are made in English; text stored earlier keeps the language it was written in. (Thunderbird
            // is not asked: the check does not touch the mailbox of the computer it runs on.)
            PromptCatalog.ConfigureLanguage("en-US");
            var englishSource = new RuntimeShellDataSource(CogniCustosRuntime.Create(Path.Combine(root, "english")));
            var english = new List<string>();
            english.AddRange(englishSource.Attention(DateTime.Now).Select(r => r.Title));
            foreach (var card in new[] { englishSource.CalendarCard(), englishSource.PendingCard(), englishSource.NoteCard() })
            {
                english.Add(card.Title);
                english.Add(card.Empty);
                english.AddRange(card.Items.SelectMany(i => new[] { i.Title, i.When, i.Tag ?? "", i.Source ?? "", i.Heading ?? "", i.EventTime ?? "" }));
            }
            english.Add(EmailAccountsService.MicrosoftNote());
            english.Add(englishSource.SetWebCookie("not-allowed.example", "a=b") ?? "");
            english.Add(englishSource.LocalModelStatus());
            var chinese = english.Where(t => t.Any(c => c >= '\u4e00' && c <= '\u9fff')).Distinct().ToList();
            var englishOk = chinese.Count == 0;
            Console.WriteLine($"english  : {english.Count} texts, with Chinese {chinese.Count}{(englishOk ? "" : ": " + string.Join(" | ", chinese.Take(5)))}, ok {englishOk}");
            PromptCatalog.ConfigureLanguage("zh-CN");

            // UC09: the study plan through the data source the window uses (real runtime, real SQLite)
            var planRt = CogniCustosRuntime.Create(Path.Combine(root, "plan"));
            var planSource = new RuntimeShellDataSource(planRt);
            string PlanDay(int offset) => DateTime.Today.AddDays(offset).ToString("yyyy-MM-dd");
            planRt.Tasks.AddPlannedAsync("SDLC 测验", PlanDay(5), "short", null).GetAwaiter().GetResult();
            planRt.Tasks.AddPlannedAsync("读第 3 章", PlanDay(4), "short", null).GetAwaiter().GetResult();
            var (draft1, planFailure) = planSource.PlanStudy();
            var staged = planFailure is null && draft1 is { IsStaged: true } && draft1.Blocks.Count > 0;
            var planRows = planSource.PendingCard().Items.Where(i => i.Ref == draft1?.Reference).ToList();
            var rowOk = staged && planRows is [{ Plan: not null }] && planSource.PendingCard().Items[0].Plan is not null;
            var leftKey = staged ? draft1!.Blocks[0].Key : "";
            var leftTask = staged ? draft1!.Blocks[0].TaskKey : "";
            var leftOk = staged && planSource.SetStudyPlanChoice(draft1!.Reference!, leftKey, false) is null
                         && planSource.StudyPlanDraft()?.Blocks.Single(b => b.Key == leftKey).Chosen == false
                         // the choice is on the proposal: a new data source object (a restart) still reads it left out
                         && new RuntimeShellDataSource(planRt).StudyPlanDraft()?.Blocks.Single(b => b.Key == leftKey).Chosen == false;
            // the choices stay in the settings, and a model setting saved later does not undo them
            var colourOk = planSource.SetSubjectColor("SDLC", 5) is null && planSource.SetStudyPlanBusyLook("navy") is null;
            planRt.LocalModels.UseGpu = !planRt.LocalModels.UseGpu;
            planRt.LocalModels.UseGpu = !planRt.LocalModels.UseGpu;
            colourOk = colourOk && planSource.SubjectColors().Any(c => c is { Subject: "SDLC", Hue: 5 }) && planSource.StudyPlanBusyLook() == "navy";
            var chosenCount = staged ? draft1!.Blocks.Count - 1 : -1;
            // confirming every key writes only the live ones, and says how many it wrote (R7)
            var (wroteKeys, confirmFailure) = staged ? planSource.ConfirmStudyPlanBlocks(draft1!.Blocks.Select(b => b.Key).ToList()) : ([], "not staged");
            var confirmOk = confirmFailure is null && planSource.StudyPlanDraft() is null;
            var studyBlocks = planRt.Schedule.ListRangeAsync(PlanDay(0), PlanDay(7)).GetAwaiter().GetResult().Count(b => b.TaskId is not null);
            // asking the assistant again: the program plans only what is missing (the block left out, and what did not fit before)
            var planAnswer = planSource.AskReplyAsync("帮我安排这周的复习").GetAwaiter().GetResult();
            var againOk = planAnswer?.Plan is { IsStaged: true } replanned
                          && replanned.Blocks.Count(b => b.TaskKey == leftTask) == 1
                          && replanned.Blocks.All(b => b.TaskKey == leftTask || draft1!.Unplaced.Any(u => u.TaskKey == b.TaskKey))
                          && planAnswer.Answer.StartsWith("排了 ", StringComparison.Ordinal)
                          && planSource.SandboxRequests(1).FirstOrDefault()?.Model.StartsWith("program", StringComparison.Ordinal) == true;
            // everything written: asking once more is "already planned", not "nothing fits"
            var secondKeys = planSource.StudyPlanDraft()?.LiveBlocks.Select(b => b.Key).ToList() ?? [];
            var secondOk = planSource.ConfirmStudyPlanBlocks(secondKeys).Failure is null;
            // the runtime's own sample task is not this check's: ticked off, so only the two made-up tasks remain
            foreach (var other in planRt.Tasks.ListAsync().GetAwaiter().GetResult().Where(x => x.Title is not ("SDLC 测验" or "读第 3 章") && !x.Done))
                planRt.Tasks.CompleteAsync(other.Id).GetAwaiter().GetResult();
            var coveredAnswer = planSource.AskReplyAsync("帮我安排这周的复习").GetAwaiter().GetResult();
            var coveredOk = secondOk && coveredAnswer?.Plan is { IsStaged: false, Covered: not null }
                            && coveredAnswer.Answer.StartsWith("这几项在日历里已经排够学习时间了", StringComparison.Ordinal);
            // "取消学习计划" with no draft: the answer has no plan picture and offers to plan one
            var cancelAnswer = planSource.AskReplyAsync("取消学习计划").GetAwaiter().GetResult();
            var cancelOk = cancelAnswer is { Plan: null, OfferPlan: true };
            var planOk = staged && rowOk && leftOk && colourOk && confirmOk && studyBlocks == chosenCount && wroteKeys.Count == chosenCount
                         && againOk && coveredOk && cancelOk && planSource.StudyPlanDraft() is null;
            Console.WriteLine($"plan     : staged {staged}, inbox row {rowOk}, left out {leftOk}, colours kept {colourOk}, wrote {studyBlocks}/{chosenCount} (said {wroteKeys.Count}), asked again {againOk}, covered {coveredOk}, cancel offers {cancelOk}, ok {planOk}");

            // the school portal through the bridge, against a made-up Moodle on 127.0.0.1 (SelfCheck.Portal.cs)
            var portalOk = PortalChecks(root);
            var mailOk = MailChecks(root);
            var modelsOk = ModelRoleChecks(root);
            var routesOk = RouteChecks(root);
            var knowledgeOk = KnowledgeChecks(root);
            var imageOk = ImageChecks(root);
            var typedTaskOk = TypedTaskChecks(root); // C17 (design 40, section 10): a typed task's card
            var deleteOk = DeleteListChecks(root); // C13 (design 40, section 10): a delete is listed and opens the day
            var picturesOk = PicturePdfChecks(root); // 12-07: picture-only PDFs
            var ocrOk = ReaderOcrChecks(root); // design 27, 10.8: picture text kept per file
            var pagesOk = PagePictureChecks(root); // 12-16 ruling: picture pages read without Ollama
            var filesOk = ReaderFileChecks(root); // review 12-23: a file that cannot be opened, a write that failed
            var materialsOk = MaterialChecks(root); // design 31, part B (C20): material suggestions for the study plan
            var clashOk = ClashChecks(root); // design 31, part A (C19): what a waiting entry overlaps, through the data source
            var askTodayOk = AskTodayChecks(root); // 12-17 ruling (待定 item 4): --ask --today, SelfCheck.Today.cs
            var chatCardsOk = ChatCardChecks(root); // [C12] design 22 4.1, design 40 section 3: the cards in the conversation, SelfCheck.ChatCards.cs
            var marksOk = ReaderMarksChecks(root); // design 27, R7: page names and flags
            var injectOk = ReaderInjectChecks(root); // design 50, C10: a lecture page that hides an instruction
            var reimportOk = ReimportChecks(root); // design 46, 2-3: a changed file imported again
            var lecturesOk = LectureChecks(root); // design 47, 3-7: a recording into text
            var quickCardsOk = QuickCardBridgeChecks(root); // design 47, 3-3
            var mailFilesOk = MailFileBridgeChecks(root); // design 55, step 4: files from mail through the bridge
            var mailFilesListOk = MailFileListBridgeChecks(root); // design 55, step 5: the list, the knowledge base, clearing
            var mailDatesOk = MailDateBridgeChecks(root); // design 55, step 6: dates from an invitation and an attachment
            var mailMarksOk = MailMarkBridgeChecks(root); // design 55, step 6c: what the sender marked, and the sender's own mark
            var mailCloudOk = MailCloudLinkBridgeChecks(root); // design 55, step 7: cloud-drive links
            var undoOk = UndoGroupChecks(root); // design 48, 4-3: a confirmed group taken back, SelfCheck.Undo.cs
            var noticeOk = NoticeChecks(root); // design 48, 4-4: a notice moves or takes out the entry it is about, SelfCheck.Notice.cs
            var versionsOk = NoteVersionChecks(root); // design 47, 3-5 and 53 #18: SelfCheck.NoteVersions.cs
            var planDaysOk = PlanDaysChecks(root); // design 47, 3-4: SelfCheck.PlanDays.cs
            var moveOk = DataMoveChecks(root); // design 49, 5-4: the data on another computer, SelfCheck.DataMove.cs
            var icsOk = CalendarExportChecks(root); // design 49, 6.4: the calendar as an .ics file for a phone, SelfCheck.CalendarExport.cs
            var readerOk = ReaderActionChecks(root); // design 14, 8.3
            var evidenceOk = EvidenceChecks(); // design 27, 7.1
            var notesOk = ReaderNotesChecks(root); // design 27, 7.1 item 9
            var readerLanguageOk = ReaderLanguageChecks(); // design 23, S10
            var modelListOk = ModelListChecks(root); // design 39, Z7 R6 and Z13c
            var sampleLanguageOk = SampleLanguageChecks(root); // design 39, Z4
            var settingsKeptOk = RestartChecks(root); // user test 12-06, round 2: settings survive a restart
            var linksOk = LinkChecks(root); // design 26
            var notifyOk = NotifyChecks(root); // design 45, 1-3
            var networkOk = NetworkChecks(root); // design 45, 1-7 C
            var storageOk = StorageChecks(root); // design 45, 1-7 A
            var accountsOk = CloudAccountChecks(root); // design 45, 1-4
            var talksOk = ConversationChecks(root); // design 32, 1-5
            var headerOk = EvalOutputChecks(); // design 34, 5.5 and 10.1: evaluation output starts with build, model, time and has no path
            var updatesOk = UpdateStateChecks(); // line Q, 12-23
            var secretNoteOk = SecretNoteChecks(); // 12-14 review: the mail page says "stored encrypted" only when it can be
            var startNoticeOk = StartNoticeChecks(); // 12-14 ruling (R35): the start notice does not mention mail passwords
            var regionOk = RegionChecks(); // 12-24: dates and numbers as text on another region's Windows (SelfCheck.Region.cs)
            var enCardsOk = EnglishCardChecks(root); // 12-19, the user's report: every card that pops up, with the interface in English (SelfCheck.EnglishCards.cs)
            var keySearchOk = KeySearchChecks(); // design 50, C14: a saved cloud key is nowhere in the data folder or in what is printed
            // design 08, 8.3: the measuring pipeline with a made-up streaming model and a small corpus
            var measureOk = Measure.DryRun(Path.Combine(root, "measure"), out var measureSummary);
            Console.WriteLine($"measure  : {measureSummary}, ok {measureOk}");
            // design 03, C3: the capture tool refuses a folder inside a git work tree
            var fakeRepo = Path.Combine(root, "capture-repo");
            Directory.CreateDirectory(Path.Combine(fakeRepo, ".git"));
            Directory.CreateDirectory(Path.Combine(root, "capture-plain"));
            var captureOk = PortalCapture.InsideGitWorkTree(Path.Combine(fakeRepo, "portal-fixtures"))
                            && (!PortalCapture.InsideGitWorkTree(Path.Combine(root, "capture-plain")) || PortalCapture.InsideGitWorkTree(root));
            Console.WriteLine($"capture  : refuses a folder in a repository {captureOk}");
            // design 24, 7.1: 检查这台电脑 keeps going past a row that throws and names no user folder, user or computer
            var (envOk, envSummary) = EnvCheck.SelfTest();
            Console.WriteLine($"envcheck : {envSummary}, ok {envOk}");
            // 12-10 ruling (22:35): Ollama on a closed port with the shipped picture reader does not say pictures cannot be read
            var (ollamaRowOk, ollamaRowSummary) = EnvCheck.OllamaRowTest();
            Console.WriteLine($"envcheck : Ollama row {ollamaRowSummary}, ok {ollamaRowOk}");
            envOk &= ollamaRowOk;
            // 12-11 ruling: a role set to an Ollama model that cannot be reached fails the row and says the built-in model stands in
            var (chosenRowOk, chosenRowSummary) = EnvCheck.OllamaChosenRowTest();
            Console.WriteLine($"envcheck : Ollama row, model chosen: {chosenRowSummary}, ok {chosenRowOk}");
            envOk &= chosenRowOk;
            // 12-11 ruling (03:36): a vision model chosen in Settings that cannot be reached fails the row too
            var (visionRowOk, visionRowSummary) = EnvCheck.OllamaVisionChosenRowTest();
            Console.WriteLine($"envcheck : Ollama row, vision model chosen: {visionRowSummary}, ok {visionRowOk}");
            envOk &= visionRowOk;
            // FB-31 (2), 12-16: row 13 says the model is copied only when MirrorPlan says it will be
            var (pathRowOk, pathRowSummary) = EnvCheck.PathRowTest();
            Console.WriteLine($"envcheck : path row {pathRowSummary}, ok {pathRowOk}");
            envOk &= pathRowOk;
            // review 12-17 ④: the speech row and --voice-file find Whisper small where Settings downloads it
            var (speechRowOk, speechRowSummary) = EnvCheck.SpeechRowTest();
            Console.WriteLine($"envcheck : speech row {speechRowSummary}, ok {speechRowOk}");
            envOk &= speechRowOk;
            // design 60, R1 and R4: the speech download offered, and the model used at once after it
            var (speechSetupOk, speechSetupSummary) = SpeechSetup.SelfTest().GetAwaiter().GetResult();
            Console.WriteLine($"speech   : {speechSetupSummary}, ok {speechSetupOk}");
            envOk &= speechSetupOk;

            var ok = after == before + 1 && stillPending == 0 && multiOk && studyOk && sandboxOk && privacyOk && reminderOk && answerOk && noteRefOk && tasksOk && englishOk && reviseOk && headingOk && badgeOk && seedOk && planOk && portalOk && mailOk && modelsOk && routesOk && knowledgeOk && imageOk && typedTaskOk && deleteOk && measureOk && captureOk && readerOk && settingsKeptOk && envOk && picturesOk && marksOk && evidenceOk && notesOk && readerLanguageOk && modelListOk && sampleLanguageOk && ocrOk && linksOk && notifyOk && networkOk && storageOk && headerOk && secretNoteOk && startNoticeOk && reimportOk && lecturesOk && pagesOk && materialsOk && clashOk && askTodayOk && chatCardsOk && mailFilesOk && mailFilesListOk && mailDatesOk && mailMarksOk && mailCloudOk && icsOk && enCardsOk && keySearchOk && injectOk && moveOk && updatesOk && filesOk && regionOk && accountsOk && talksOk && versionsOk && planDaysOk && quickCardsOk && undoOk && noticeOk;
            Console.WriteLine(ok ? "OK: confirm wrote through the approval gate" : "CHECK FAIL");
            return ok ? 0 : 1;
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
                // the check must not fail on cleanup
            }
        }
    }
}
