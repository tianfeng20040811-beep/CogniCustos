using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// 12-19, the user's report (relayed by the coordinator): with the interface in English, a card that pops up sometimes has
/// Chinese on it. Every kind of card and notice is built once from made-up data with the interface in English: the reminder
/// cards (each phase, an entry still waiting, a class link), the To confirm entries (typed in the chat, from a picture, from
/// mail, from the portal, the study plan, an overlap and a full day), the buttons under a chat card and the short notices.
/// What the student, a mail, the portal or a picture wrote is taken out first: it is shown as written, not translated.
/// Nothing else may hold a Chinese character or a missing-key marker.
/// Fable 12-19 (pending list line 1294): the same cards made while the interface was Chinese and then shown in English are
/// judged the same way; made in English and shown in Chinese, none of the program's English fixed words may be left. Not
/// judged in those two: the conversation of that time (its answers and buttons) and a mail row's stored tag, which the window
/// does not draw (it draws the tag made now). There, a title saved as the form showed it must keep the text that was stored.
/// </summary>
internal static partial class SelfCheck
{
    /// <summary><c>--check-en-cards</c>: this check alone, in its own throw-away folder. No model is needed.</summary>
    public static int RunEnglishCards()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var root = Path.Combine(Environment.CurrentDirectory, "artifacts", "en-cards-check");
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        Directory.CreateDirectory(root);
        var ok = EnglishCardChecks(root);
        Console.WriteLine(ok ? "OK: English cards" : "CHECK FAIL");
        return ok ? 0 : 1;
    }

    /// <summary>Chinese characters and the full-width punctuation that comes with them.</summary>
    private static readonly Regex HanText = new(@"[\u3000-\u303f\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\uff01-\uff60]", RegexOptions.CultureInvariant);

    /// <summary>What <see cref="Localizer.Get"/> shows for a key no language file has.</summary>
    private static readonly Regex MissingKey = new(@"![A-Z][A-Za-z0-9]*(?:\.[A-Za-z0-9-]+)+!", RegexOptions.CultureInvariant);

    private static bool EnglishCardChecks(string root)
    {
        var interfaceBefore = Localizer.Current;
        var promptBefore = PromptLanguage.Code;
        try
        {
            if (Avalonia.Application.Current is null)
            {
                // the interface texts are compiled Avalonia resources (as in SelfCheck.Portal.cs): set the platform up once,
                // nothing is shown, and keep no synchronisation context for the blocking waits below
                Program.BuildAvaloniaApp().SetupWithoutStarting();
                SynchronizationContext.SetSynchronizationContext(null);
            }

            // load both dictionaries: setting the language the localiser already has reads nothing
            Localizer.SetLanguage(Localizer.Chinese);
            if (!Localizer.HasKey("Reminder.Dismiss"))
            {
                Console.WriteLine("en-cards : FAIL: the interface texts could not be read");
                return false;
            }

            // 1. made and shown with the interface in English
            Interface("en");
            var now = DateTime.Today.AddHours(10);
            var english = BuildCards(Path.Combine(root, "en-cards-english"), now, null, PlanTimes[0]); // its own folders: the whole --check shares one root
            var problems = english.Set.Problems();
            File.WriteAllLines(Path.Combine(root, "en-cards-english-problems.txt"), problems); // the whole list; the line below shows twelve
            var ownShown = english.Set.Texts.Any(t => t.Text.Contains(OwnChinese, StringComparison.Ordinal));
            var ok = problems.Count == 0 && english.Missing.Count == 0 && ownShown;
            Console.WriteLine($"en-cards : made in English: {english.Summary}; the student's own Chinese title shown as written {ownShown}"
                              + (english.Missing.Count == 0 ? string.Empty : "; NOT BUILT: " + string.Join(", ", english.Missing))
                              + $"; Chinese program text {problems.Count}" + (problems.Count == 0 ? string.Empty : ": " + string.Join(" | ", problems.Take(12)))
                              + $", ok {ok}");

            // 2. made while the interface was Chinese, then shown in English: judged the same way (Fable 12-19, line 1294)
            // 3. the other way round: made in English, shown in Chinese; none of the program's English fixed words is left
            // each with the plan made at the two times of the day
            var switchedOk = true;
            foreach (var at in PlanTimes) switchedOk &= MadeInChinese(root, now, at);
            foreach (var at in PlanTimes) switchedOk &= MadeInEnglish(root, now, at);
            // 4. a study plan colour kept as the guess for 「考试：Quiz 2」 still covers the title the window shows after a switch
            var (colourOk, colour) = ColourFollows(root);
            Console.WriteLine($"en-cards : a plan colour for 「考试：Quiz 2」 chosen in Chinese: {colour}; ok {colourOk}");
            return ok && switchedOk && colourOk;
        }
        catch (Exception ex)
        {
            Console.WriteLine("en-cards : FAILED " + ex.GetType().Name + ": " + ex.Message);
            return false;
        }
        finally
        {
            Localizer.SetLanguage(interfaceBefore);
            PromptCatalog.ConfigureLanguage(promptBefore == "en" ? "en-US" : "zh-CN");
        }
    }

    private static bool MadeInChinese(string root, DateTime now, TimeSpan planAt)
    {
        Interface("zh");
        var name = $"en-cards-made-in-chinese-{planAt:hhmm}";
        var switched = BuildCards(Path.Combine(root, name), now, "en", planAt);
        var kept = switched.Set.Problems();
        File.WriteAllLines(Path.Combine(root, name + "-shown-in-english.txt"), kept);
        var ok = kept.Count == 0 && switched.Missing.Count == 0 && switched.Set.Saves.Count == 0;
        Console.WriteLine($"en-cards : made in Chinese (the plan at {StudyPlanText.Clock(planAt)}), shown in English: {switched.Summary}; Chinese program text {kept.Count}"
                          + (kept.Count == 0 ? string.Empty : ": " + string.Join(" | ", kept.Take(12)))
                          + (switched.Missing.Count == 0 ? string.Empty : "; NOT BUILT: " + string.Join(", ", switched.Missing))
                          + $"; saved as shown: {switched.Set.SaveSummary}"
                          + (switched.Set.Saves.Count == 0 ? string.Empty : "; NOT KEPT: " + string.Join(" | ", switched.Set.Saves))
                          + $"; the conversation of that time, not judged: {switched.Set.Before.Count}, ok {ok}");
        return ok;
    }

    private static bool MadeInEnglish(string root, DateTime now, TimeSpan planAt)
    {
        Interface("en");
        var name = $"en-cards-made-in-english-{planAt:hhmm}";
        var reverse = BuildCards(Path.Combine(root, name), now, "zh", planAt);
        var left = reverse.Set.EnglishLeft();
        File.WriteAllLines(Path.Combine(root, name + "-shown-in-chinese.txt"), left);
        var ok = left.Count == 0 && reverse.Missing.Count == 0 && reverse.Set.Saves.Count == 0;
        Console.WriteLine($"en-cards : made in English (the plan at {StudyPlanText.Clock(planAt)}), shown in Chinese: {reverse.Summary}; English fixed words {left.Count}"
                          + (left.Count == 0 ? string.Empty : ": " + string.Join(" | ", left.Take(12)))
                          + (reverse.Missing.Count == 0 ? string.Empty : "; NOT BUILT: " + string.Join(", ", reverse.Missing))
                          + $"; saved as shown: {reverse.Set.SaveSummary}"
                          + (reverse.Set.Saves.Count == 0 ? string.Empty : "; NOT KEPT: " + string.Join(" | ", reverse.Set.Saves))
                          + $", ok {ok}");
        return ok;
    }

    private static void Interface(string code)
    {
        Localizer.SetLanguage(code == "en" ? Localizer.English : Localizer.Chinese);
        PromptCatalog.ConfigureLanguage(code == "en" ? "en-US" : "zh-CN");
    }

    /// <summary>
    /// When the study plan is made (12-23): before and after eight in the evening. The plan starts from the time it is made, so
    /// which task gets a block today depends on it: on 12-19 the same check passed at 18:29 and failed at 20:04, by the clock alone.
    /// </summary>
    private static readonly TimeSpan[] PlanTimes = [new(18, 30, 0), new(20, 5, 0)];

    /// <summary>A task the student wrote in Chinese: shown as written in either language.</summary>
    private const string OwnChinese = "复习线性代数";

    private sealed class CardSet
    {
        public List<(string Where, string Text)> Texts { get; } = [];

        /// <summary>Written by the student, a mail, the portal or a picture: shown as written.</summary>
        public List<string> Content { get; } = [];

        /// <summary>The conversation before the language was switched: it stays as it was said (Fable 12-19, line 1294), not judged.</summary>
        public List<(string Where, string Text)> Before { get; } = [];

        /// <summary>Titles saved as the form showed them that did not keep the stored text.</summary>
        public List<string> Saves { get; } = [];

        public string SaveSummary { get; set; } = "not tried";

        public void Said(string where, string? text)
        {
            if (!string.IsNullOrWhiteSpace(text)) Before.Add((where, text));
        }

        public void Add(string where, string? text)
        {
            if (!string.IsNullOrWhiteSpace(text)) Texts.Add((where, text));
        }

        /// <summary>Every text a view model shows: its string properties and its lists of strings (but the properties in <paramref name="skip"/>).</summary>
        public void AddAll(string where, object? model, params string[] skip)
        {
            if (model is null) return;
            foreach (var property in model.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0 || skip.Contains(property.Name)) continue;
                object? value;
                try
                {
                    value = property.GetValue(model);
                }
                catch (Exception)
                {
                    continue;
                }

                if (value is string text) Add(where + "." + property.Name, text);
                else if (value is IEnumerable<string> list)
                    foreach (var item in list) Add(where + "." + property.Name, item);
            }
        }

        public void Kept(params string?[] texts)
        {
            foreach (var text in texts)
                if (!string.IsNullOrWhiteSpace(text)) Content.Add(text.Trim());
        }

        /// <summary>A text with what someone else wrote taken out.</summary>
        private string Strip(string text)
        {
            foreach (var kept in Content.Distinct().OrderByDescending(c => c.Length))
                text = text.Replace(kept, " ", StringComparison.Ordinal);
            return text;
        }

        /// <summary>The Chinese left in a text once what someone else wrote is taken out.</summary>
        private string Leftover(string text) => string.Concat(HanText.Matches(Strip(text)).Select(m => m.Value));

        /// <summary>
        /// The other way round (line 1294): the texts that still hold one of the program's English fixed words once what someone
        /// else wrote is taken out: the English of every format in StoredTitles (a title's, a card's, a tag's), the place's
        /// " (place: " and the English samples.
        /// </summary>
        public List<string> EnglishLeft()
        {
            var words = StoredTitles.Formats.Concat(StoredTitles.CardFormats).Concat(StoredTitles.TagFormats).Select(f => f.En.Trim())
                .Concat(["(place:", "Complete task #", "Mark as done"])
                .Concat(SampleTexts.All.Select(p => p.Key == "Sample.Format" ? p.En.Replace("{0}", string.Empty).Trim() : p.En))
                .ToList();
            return Texts.Select(t => (t.Where, t.Text, Left: Strip(t.Text)))
                .Where(t => words.Any(w => t.Left.Contains(w, StringComparison.Ordinal)))
                .Select(t => $"{t.Where}: {OneLine(t.Text)}")
                .Distinct()
                .ToList();
        }

        public List<string> Problems() =>
            Texts.Select(t => (t.Where, t.Text, Left: Leftover(t.Text), Missing: MissingKey.IsMatch(t.Text)))
                .Where(t => t.Left.Length > 0 || t.Missing)
                .Select(t => $"{t.Where}: {OneLine(t.Text)}" + (t.Missing ? " (missing key)" : string.Empty))
                .Distinct()
                .ToList();
    }

    private static string OneLine(string text)
    {
        var one = text.Replace("\r", string.Empty).Replace("\n", " / ");
        return one.Length > 100 ? one[..100] + "…" : one;
    }

    /// <summary>
    /// A new data folder with every kind of card in it, made in the interface language set now; <paramref name="showIn"/>
    /// switches the language (as the window's language button does) before the cards are read.
    /// </summary>
    private static (CardSet Set, string Summary, List<string> Missing) BuildCards(string folder, DateTime now, string? showIn, TimeSpan planAt)
    {
        var set = new CardSet();
        var missing = new List<string>();
        var today = now.Date;
        var inv = CultureInfo.InvariantCulture;
        string Day(int offset) => today.AddDays(offset).ToString("yyyy-MM-dd", inv);
        var notice = $"Dear students, the SDLC midterm quiz is on {today.AddDays(2).ToString("d MMMM", inv)} 14:00-16:00, venue DK A.";

        var runtime = CogniCustosRuntime.Create(folder);
        runtime.Vision = new MadeUpVision(notice);
        // the frame of a typed request comes from a scripted model; the words are the student's (made up)
        runtime.AddModel(new ScriptModel((system, user) => system.Contains("意图表")
            ? CogniCustos.Testing.CalendarCases.FrameJson(
                // the frame call also carries the turns before, so the later request is looked for first
                user.Contains("essay", StringComparison.Ordinal) ? "add kind=task date=Friday title=Hand in the essay"
                : user.Contains("ABC123 lab", StringComparison.Ordinal) ? "add date=tomorrow time=14:00-16:00 title=ABC123 lab place=DK1"
                : "add")
            : """{"action":"answer","text":"OK."}"""));
        var source = new RuntimeShellDataSource(runtime) { PlanClock = () => today + planAt };
        // what the conversation said: judged when the language stays; kept as it was said when it is switched later (line 1294)
        void Talk(string where, string? text)
        {
            if (showIn is null) set.Add(where, text);
            else set.Said(where, text);
        }

        set.Kept(OwnChinese, "Read chapter 4", "Lab 3 report", "Quiz 1 corrections", "ABC123 Tutorial", "Group meeting", "Sports day",
            "Office hours", "Study day", "Seminar", "DK2", "SDLC quiz", "Read chapter 3", "ABC123 lab", "DK1", "Hand in the essay", "tomorrow", "Friday",
            "meet.example.edu", notice);

        // the tasks and calendar pages: at 10:00 one task is overdue, one due today, two tomorrow (one written in Chinese);
        // one entry starts soon (with a class link), one has started, one is all day, one is later; one has a place in its
        // title, as a confirmed entry with a place is written; tomorrow is filled by a long block
        source.AddTask("Read chapter 4", today.AddDays(1));
        source.AddTask("Lab 3 report", today);
        source.AddTask(OwnChinese, today.AddDays(1));
        runtime.Tasks.AddPlannedAsync("Quiz 1 corrections", Day(0) + "T09:00", "short", null).GetAwaiter().GetResult();
        runtime.Tasks.AddPlannedAsync("SDLC quiz", Day(5), "short", null).GetAwaiter().GetResult();
        runtime.Tasks.AddPlannedAsync("Read chapter 3", Day(4), "short", null).GetAwaiter().GetResult();
        source.AddCalendarEntry(today, "10:10", "11:00", "ABC123 Tutorial", "https://meet.example.edu/abc123");
        source.AddCalendarEntry(today, "09:50", "10:30", "Group meeting");
        source.AddCalendarEntry(today, "", "", "Sports day");
        source.AddCalendarEntry(today, "15:00", "16:00", "Office hours");
        runtime.Schedule.AddAsync(Day(0), "10:05", "10:50", PlannerTools.TitleWithPlace("Seminar", "DK2"), null).GetAwaiter().GetResult();
        source.AddCalendarEntry(today.AddDays(1), "08:00", "17:00", "Study day");

        // typed in the chat: an entry tomorrow with a place, on the full day and over the long block (it reminds while it waits), and a task
        foreach (var said in new[] { "Add ABC123 lab tomorrow 14:00-16:00 in DK1", "Remind me to hand in the essay by Friday" })
        {
            var reply = source.AskReplyAsync(said).GetAwaiter().GetResult();
            set.Kept(said);
            Talk("chat answer", reply?.Answer);
            foreach (var note in reply?.Notes ?? []) Talk("chat note", note);
            foreach (var choice in reply?.Choices ?? []) Talk("chat card button", choice);
        }

        // a picture of a notice
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9];
        var seen = source.AskWithImageAsync("Add this to my calendar", png).GetAwaiter().GetResult();
        foreach (var choice in seen?.Choices ?? []) Talk("picture card button", choice);

        // the six made-up mails (one written in Chinese)
        var mails = folder + "-mails";
        DemoMailSet.WriteTo(mails, today);
        source.SetMailFolder(mails);
        source.MailReadAsync().GetAwaiter().GetResult();

        // the made-up portal on 127.0.0.1
        using var site = new PortalFakeSite();
        var cookie = site.SignInAsync().GetAwaiter().GetResult();
        runtime.WebSources.Allow("127.0.0.1");
        source.SetPortalSeedUrl(site.Seed);
        if (cookie is not null) runtime.Portal.SignedIn([cookie]);
        var portalRead = source.PortalReadAsync().GetAwaiter().GetResult();

        // the other cards the program names itself: a task to complete, a plan item, a text for the knowledge base, a web page's
        // notice, and a reply made into a task from a mail
        var sampleTask = runtime.Tasks.ListAsync().GetAwaiter().GetResult().First(t => t.Title == SampleTexts.Title("Sample.Task.Review", PromptLanguage.Code));
        void Tool(string tool, params (string Name, string Value)[] args)
        {
            var result = runtime.Tools.InvokeAsync(tool, args.ToDictionary(a => a.Name, a => a.Value)).GetAwaiter().GetResult();
            if (!result.Ok) missing.Add($"{tool}: {result.Content}");
        }

        Tool("task.complete", ("id", sampleTask.Id.ToString(inv)));
        Tool("plan.add", ("title", "Term project"), ("level", "mid"));
        Tool("kb.index", ("source", "Lecture notes"), ("text", "Coupling and cohesion."));
        runtime.Poller.RunSourcesAsync([new MadeUpPage("library.example.edu", "Library closed", $"IMPORTANT: the library is closed on {Day(6)}.")], today)
            .GetAwaiter().GetResult();
        var replyTo = source.PendingCard().Items.First(i => i.Mail is not null).Mail!;
        new MailReplyTask(replyTo.Key, replyTo.Subject, source.ProposeReplyTask).Command.Execute(null);
        set.Kept("Term project", "Lecture notes", "Coupling and cohesion.", "library.example.edu", "Library closed");

        // a study plan for the two tasks later in the week; then an entry with a place on its last block
        var (plan, planFailure) = source.PlanStudy();
        set.Kept("Guest talk", "DK3");
        if (plan?.Blocks.LastOrDefault() is { } crossed)
            runtime.Schedule.AddAsync(crossed.Date.ToString("yyyy-MM-dd", inv), StudyPlanText.Clock(crossed.Start), StudyPlanText.Clock(crossed.End),
                PlannerTools.TitleWithPlace("Guest talk", "DK3"), null).GetAwaiter().GetResult();

        // the language button
        if (showIn is not null)
        {
            Interface(showIn);
            source.LanguageChanged(showIn == "en" ? "en-US" : "zh-CN");
            // the same button on the same mail in the other language: its task is already waiting
            var waitingBefore = runtime.Gate.Pending().Count;
            new MailReplyTask(replyTo.Key, replyTo.Subject, source.ProposeReplyTask).Command.Execute(null);
            if (runtime.Gate.Pending().Count != waitingBefore) missing.Add("the mail's reply task was put forward twice");
        }

        // the short notices
        set.Add("notice: portal read", PortalText.ReadDone(portalRead));
        foreach (var problem in Enum.GetValues<PortalProblem>()) set.Add("notice: portal " + problem, PortalText.Problem(problem));
        set.Add("notice: plan", planFailure);
        set.Add("notice: read web now", source.FetchWebNow());
        set.Add("notice: confirm a card that is gone", source.IncomingConfirmed(new CardItem("x") { Ref = "p-gone" }));
        set.Add("notice: ignore a card that is gone", source.IncomingIgnored(new CardItem("x") { Ref = "p-gone" }));
        set.Add("notice: tick a task that is gone", source.SetTaskDone("424242", true));

        // a portal event that states a place: no page gives one today, but the title it would store is built here
        set.Kept("CAT304", "Lecture 5");
        set.Add("portal: the title stored for an event with a place",
            new PortalEvent("CAT304", PortalEventKind.Class, "Lecture 5", Date: Day(1), Start: "10:00", End: "11:00", Place: "DK1").StoredTitle);

        // the reader's line for a file that does not open (not a pop-up, the same rule)
        var files = folder + "-files";
        Directory.CreateDirectory(files);
        File.WriteAllText(Path.Combine(files, "broken.pdf"), "not a pdf");
        CogniCustos.Documents.DocumentOpener.TryOpen(Path.Combine(files, "broken.pdf"), files, out var broken);
        CogniCustos.Documents.DocumentOpener.TryOpen(Path.Combine(files, "gone.pdf"), files, out var gone);
        set.Kept(files);
        set.Add("reader: a PDF that does not open", broken);
        set.Add("reader: a file that is gone", gone);

        // the To confirm entries (each as the list, the decision dialog and the details show it)
        var kinds = new SortedSet<string>(StringComparer.Ordinal);
        var listed = new List<string>();
        void ToConfirm(string when)
        {
            var card = source.PendingCard();
            set.Add("to confirm: title", card.Title);
            set.Add("to confirm: empty", card.Empty);
            foreach (var entry in InboxEntry.Group(card.Items))
            {
                var kind = entry.IsPlan ? "plan" : entry.IsPortal ? "portal" : entry.IsMail ? "mail"
                    : entry.Head.Origin?.Kind is "typed" || entry.Head.Said is not null ? "chat" : entry.IsImage ? "picture" : "other";
                kinds.Add(kind);
                if (when == "before") listed.Add($"{kind}: {OneLine(entry.Title)} @ {entry.Time}");
                if (entry.Mail is { } m)
                {
                    set.Kept(m.Subject, m.SenderName, m.SenderAddress, m.Preview, m.Evidence, m.Place, m.Mailbox, m.Folder);
                    set.Kept(entry.PreviewBefore, entry.PreviewWords, entry.PreviewAfter);
                    set.Kept([.. m.Attachments]);
                    if (source.MailOriginalOf(m.Key)?.Body is { } body) set.Kept(body.Split('\n'));
                }

                if (entry.Portal is { } p) set.Kept(p.Title, p.Course);
                if (entry.Head.Origin is { } o) set.Kept(o.Words);
                if (entry.Head.Said is { } said) set.Kept(said.Words);
                var where = $"to confirm {when} ({kind} \"{OneLine(entry.Title)}\")";
                set.AddAll(where, entry);
                // after a switch a mail row's stored tag is not drawn: the entry draws the tag made now (InboxEntry.Tag, MailTag)
                foreach (var row in entry.Rows) set.AddAll(where + " row", row);
                // the card under a chat answer, drawn as the window draws a waiting one (ShellViewModel.ChatCards, RefreshChatCards)
                if (entry.Head.Ref is { } reference)
                {
                    var head = entry.Head;
                    var day = source.PendingDraftOf(head)?.Date ?? head.Origin?.Date;
                    var chatCard = new ChatCardViewModel(reference, _ => { }, _ => { }, _ => { }, _ => { });
                    chatCard.ShowWaiting(head.Heading ?? head.Title, head.EventTime ?? head.When, head.Place, ChatCardText.Lines(head, day, today), day, false);
                    set.AddAll(where + " chat card", chatCard);
                }
                if (entry.Rows.Any(r => r.Clashes.Count > 0)) kinds.Add("overlap");
                if (entry.Cautions.Any(c => entry.Head.Day?.Sentence("Day.Full.Waiting") == c)) kinds.Add("full day");
            }
        }

        // the reminder cards (the Today list and the overflow list show the same notices)
        var phases = new SortedSet<string>(StringComparer.Ordinal);
        void Reminders(string when)
        {
            foreach (var n in source.Attention(now))
            {
                phases.Add(n.Kind == ReminderCard.WaitingKind ? "waiting" : n.Phase);
                var card = new ReminderCard(n, _ => { }, _ => { }, () => today, _ => { }, _ => { });
                set.AddAll($"reminder {when} ({n.Kind} {n.Phase} \"{OneLine(n.Title)}\")", card);
                // the same notice as a row of the reminders list (ShellViewModel: the title and WhenText.Standalone)
                set.AddAll($"reminder list {when} (\"{OneLine(n.Title)}\")", new ReminderItem(n.Title, n.IsOverdue) { When = WhenText.Standalone(n, today) });
            }
        }

        // the pages (12-23): every other place that shows a stored title, over the days the plan and the mails reach
        var pages = new SortedSet<string>(StringComparer.Ordinal);
        void Pages(string when)
        {
            var (from, to) = (today.AddDays(-7), today.AddDays(30));
            foreach (var item in source.CalendarItems(from, to))
            {
                set.AddAll($"calendar {when}", item);
                foreach (var clash in item.Clashes) set.AddAll($"calendar {when} overlap", clash);
            }

            foreach (var entry in source.CalendarEntries(from, to)) set.AddAll($"calendar list {when}", entry);
            foreach (var row in source.CalendarCard().Items) set.AddAll($"calendar card {when}", row);
            foreach (var task in source.Tasks()) set.AddAll($"tasks {when}", task);
            foreach (var row in source.PortalSetAside()) set.AddAll($"portal set aside {when}", row);
            foreach (var row in source.PortalBin()) set.AddAll($"portal bin {when}", row);

            // the reminders at five times of each of the next eight days
            for (var d = 0; d < 8; d++)
                foreach (var hour in new[] { 8, 12, 16, 20, 23 })
                    foreach (var n in source.Attention(today.AddDays(d).AddHours(hour)))
                        set.Add($"reminder {when} at {d}d {hour}:00", n.Title);

            if (source.StudyPlanDraft() is { } draft)
            {
                pages.Add("plan");
                foreach (var task in draft.Tasks) set.AddAll($"plan task {when}", task);
                foreach (var busy in draft.Busy) set.AddAll($"plan calendar {when}", busy);
                foreach (var block in draft.Blocks)
                {
                    set.AddAll($"plan block {when}", block);
                    if (block.ConflictWith is { Length: > 0 }) pages.Add("plan overlap");
                }

                foreach (var short_ in draft.Unplaced) set.AddAll($"plan no time {when}", short_);
                foreach (var past in draft.PastExams ?? []) set.Add($"plan past exam {when}", past);
                foreach (var covered in draft.Covered?.Tasks ?? []) set.Add($"plan covered {when}", covered);
            }

            // search: what the program names (tasks, calendar, To confirm); a note, a material or a review item is content
            foreach (var word in new[] { "ABC", "CAT304", "Quiz", "report", "Lab", "library", "Lecture", "project", "example", "chapter", "plan", "notice",
                         "Sample", "复习", "计划", "通知", "示例" })
                foreach (var hit in source.Search(word).Where(h => h.Kind is SearchGroupKind.Task or SearchGroupKind.Calendar or SearchGroupKind.Pending))
                {
                    pages.Add("search: " + hit.Kind);
                    set.AddAll($"search {when} ({hit.Kind})", hit, nameof(SearchResult.Ref));
                }

            // the sample tasks' own study blocks are in the calendar once the plan is written
            if (source.CalendarEntries(from, to).Any(e => StudyPlanner.IsStudyTitle(e.Title) && SampleTexts.All.Any(s => e.Title.Contains(s.Zh, StringComparison.Ordinal) || e.Title.Contains(s.En, StringComparison.Ordinal))))
                pages.Add("a sample's study block");
        }

        ToConfirm("before");
        Reminders("before");
        Pages("before");

        // confirmed: the chat entry with its place, the first mail with an event, the reply task, the portal's cards, the plan's blocks
        var rows = source.PendingCard().Items;
        var replyTask = string.Format(CultureInfo.CurrentCulture, Localizer.Get("Mail.Reply.TaskTitle"), replyTo.Subject);
        foreach (var row in rows.Where(r => r.Heading is { } h && h.Contains("ABC123 lab", StringComparison.Ordinal))
                     .Concat(rows.Where(r => r.Mail is { HasEvent: true }).Take(1))
                     .Concat(rows.Where(r => r.Heading == replyTask))
                     .Concat(rows.Where(r => r.Portal is not null).Skip(1)))
            set.Add("notice: confirm", source.IncomingConfirmed(row));
        // and one of the portal's cards set aside
        if (rows.FirstOrDefault(r => r.Portal is not null) is { } aside) set.Add("notice: set aside", source.IncomingIgnored(aside));
        if (plan?.Reference is { } reference && source.StudyPlanDraft() is { } written && written.Reference == reference)
            set.Add("notice: plan written", source.ConfirmStudyPlanBlocks(written.Blocks.Where(b => b.ConflictWith is null).Select(b => b.Key).ToList()).Failure);
        ToConfirm("after");
        Reminders("after");
        Pages("after");
        if (source.Tasks().Any(t => t.Title == replyTask)) pages.Add("a reply task");
        foreach (var wanted in new[] { "plan", "plan overlap", "search: Task", "search: Calendar", "search: Pending", "a sample's study block", "a reply task" })
            if (!pages.Contains(wanted)) missing.Add("page: " + wanted);

        foreach (var wanted in new[] { "plan", "portal", "mail", "chat", "picture", "overlap", "full day" })
            if (!kinds.Contains(wanted)) missing.Add("to confirm: " + wanted);
        foreach (var wanted in new[] { ReminderRules.Soon, ReminderRules.Started, ReminderRules.AllDayToday, ReminderRules.DueToday,
                     ReminderRules.DueTomorrow, ReminderRules.Overdue, "waiting" })
            if (!phases.Contains(wanted)) missing.Add("reminder: " + wanted);

        if (showIn is not null) set.SaveSummary = SavedAsShown(source, runtime, set);

        var summary = $"{set.Texts.Count} texts; To confirm: {string.Join(", ", kinds)}; reminders: {string.Join(", ", phases)}";
        // what was built, when a kind is missing: the set-up is wrong, not the cards
        if (missing.Count > 0) summary += "; built: " + string.Join(" / ", listed);
        return (set, summary, missing);
    }

    /// <summary>
    /// Line 1294: the colour panel guesses the whole title as the subject when it has no course code (「考试：Quiz 2」). Kept so,
    /// the choice must still cover the title once it shows as "Exam: Quiz 2", and saving it again must not make a second one.
    /// </summary>
    private static (bool Ok, string Text) ColourFollows(string root)
    {
        Interface("zh");
        var runtime = CogniCustosRuntime.Create(Path.Combine(root, "en-cards-colour"));
        var source = new RuntimeShellDataSource(runtime);
        var guess = PlanColors.GuessSubject("考试：Quiz 2");
        var first = source.SetSubjectColor(guess, 3);
        Interface("en");
        source.LanguageChanged("en-US");
        var english = source.SubjectColors();
        var covers = PlanColors.Match("Exam: Quiz 2", english)?.Hue == 3;
        var again = source.SetSubjectColor("Exam: Quiz 2", 5, previous: "Exam: Quiz 2");
        var after = source.SubjectColors();
        Interface("zh");
        source.LanguageChanged("zh-CN");
        var chinese = source.SubjectColors();
        static string Show(IReadOnlyList<SubjectColor> colors) => "[" + string.Join(", ", colors.Select(c => $"{c.Subject} {c.Hue}")) + "]";
        var ok = guess == "考试：Quiz 2" && first is null && again is null && covers
                 && after.Count == 1 && after[0].Hue == 5 && chinese.Count == 1 && chinese[0].Subject == "考试：Quiz 2" && chinese[0].Hue == 5;
        return (ok, $"guessed \"{guess}\"; in English {Show(english)}, covers \"Exam: Quiz 2\" {covers}; saved again {Show(after)}; back in Chinese {Show(chinese)}");
    }

    /// <summary>
    /// Fable 12-19 (line 1294): one task, one calendar entry and one card waiting in To confirm whose title the window shows
    /// differently from how it is stored, saved as the form showed it: each must keep the stored text.
    /// </summary>
    private static string SavedAsShown(RuntimeShellDataSource source, CogniCustosRuntime runtime, CardSet set)
    {
        var tried = new List<string>();
        var inv = CultureInfo.InvariantCulture;
        string StoredTask(string id) => runtime.Tasks.ListAsync().GetAwaiter().GetResult().First(t => t.Id.ToString(inv) == id).Title;
        string StoredEntry(string id) =>
            runtime.Schedule.ListRangeAsync("0000-01-01", "9999-12-31").GetAwaiter().GetResult().First(b => b.Id.ToString(inv) == id).Title;
        string? StoredCard(string id) => runtime.Gate.Get(id)?.Changes
            .Select(c => System.Text.Json.Nodes.JsonNode.Parse(c.Payload)?["title"]?.GetValue<string>())
            .FirstOrDefault(t => t is not null);

        void Compare(string what, string before, string after, string? problem)
        {
            tried.Add($"{what} \"{OneLine(before)}\"");
            if (problem is not null || after != before)
                set.Saves.Add($"{what}: \"{OneLine(before)}\" became \"{OneLine(after)}\"" + (problem is null ? string.Empty : $" ({problem})"));
        }

        if (source.Tasks().FirstOrDefault(t => StoredTask(t.Id) != t.Title) is { } task)
        {
            var before = StoredTask(task.Id);
            var problem = source.UpdateTask(task.Id, task.Title, task.Due, task.Level);
            Compare("task", before, StoredTask(task.Id), problem);
        }
        else set.Saves.Add("no task is shown differently from how it is stored");

        var today = DateTime.Today;
        if (source.CalendarEntries(today.AddDays(-7), today.AddDays(30)).FirstOrDefault(e => StoredEntry(e.Id) != e.Title) is { } entry)
        {
            var before = StoredEntry(entry.Id);
            var problem = source.UpdateCalendarEntry(entry.Id, entry.Date, entry.Start, entry.End, entry.Title);
            Compare("calendar entry", before, StoredEntry(entry.Id), problem);
        }
        else set.Saves.Add("no calendar entry is shown differently from how it is stored");

        var card = false;
        foreach (var row in source.PendingCard().Items.Where(r => r.Ref is not null))
        {
            if (source.PendingDraftOf(row) is not { } draft || StoredCard(row.Ref!) is not { } before || before == draft.Title) continue;
            var problem = source.RevisePending(row, draft);
            Compare("card", before, StoredCard(row.Ref!) ?? "(gone)", problem);
            card = true;
            break;
        }

        if (!card) set.Saves.Add("no card in To confirm is shown differently from how it is stored");
        return tried.Count == 0 ? "nothing tried" : string.Join(", ", tried);
    }

    /// <summary>One web page with a notice (12-23): the card it makes keeps a stored tag.</summary>
    private sealed class MadeUpPage(string host, string title, string text) : IInfoSource
    {
        public string Kind => "web";

        public Task<IReadOnlyList<FetchedItem>> FetchAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FetchedItem>>([new FetchedItem("web", host, title, text, $"https://{host}/notice")]);
    }
}
