using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The demo content the sandbox has always shown. Behaviour is identical to the
/// hard-coded seeds it replaced, so the tests and the screenshot states do not change.
/// </summary>
public sealed partial class DemoShellDataSource : IShellDataSource
{
    // ---------- the calendar and the Today list, derived from the sample's own entries and tasks (design 12, F12) ----------

    /// <summary>Reminders a screenshot state or a test puts on screen as they are; appended to the Today list.</summary>
    public List<ReminderNotice> Pinned { get; } = [];

    public IReadOnlyList<CalendarItemView> CalendarItems(DateTime from, DateTime to)
    {
        // design 31, R13: a timed entry carries what it overlaps on its day, worked out by the sample's own Clashes
        var entries = CalendarEntries(from, to).Select(CalendarItemView.FromEntry)
            .Select(i => i.Start is { } start && Clashes(i.Day, start, i.End ?? start, i.Ref) is { Count: > 0 } hits ? i with { Clashes = hits } : i);
        var deadlines = Tasks()
            .Where(t => !t.Done && t.Due is { } d && d.Date >= from.Date && d.Date <= to.Date)
            .Select(t => new CalendarItemView(CalendarItemView.Deadline + ":" + t.Id, CalendarItemView.Deadline, t.Due!.Value.Date,
                t.Due.Value.TimeOfDay == TimeSpan.Zero ? null : t.Due.Value.TimeOfDay, null, t.Title));
        return CalendarItemView.Ordered(entries.Concat(deadlines));
    }

    /// <summary>
    /// A small version of the real list (no cards of its own: the sample never interrupts): overdue deadlines, today's
    /// entries not over yet and today's deadlines, tomorrow's deadlines; then <see cref="Pinned"/>.
    /// </summary>
    public IReadOnlyList<ReminderNotice> Attention(DateTime now)
    {
        var today = now.Date;
        var rows = new List<ReminderNotice>();
        var open = Tasks().Where(t => !t.Done && t.Due is not null).ToList();
        foreach (var t in open.Where(t => t.Due!.Value.Date < today).OrderBy(t => t.Due))
            rows.Add(Deadline(t, ReminderNotice.Overdue, (today - t.Due!.Value.Date).Days));
        foreach (var item in CalendarItems(today, today))
        {
            if (item.IsDeadline)
            {
                if (open.FirstOrDefault(t => CalendarItemView.Deadline + ":" + t.Id == item.Ref) is { } task) rows.Add(Deadline(task, ReminderNotice.DueToday, 0));
                continue;
            }
            var end = item.End is { } e ? today + e : (DateTime?)null;
            if (item.Start is { } s && (end ?? today + s + TimeSpan.FromMinutes(5)) <= now) continue;
            rows.Add(new ReminderNotice($"{item.Ref}:{today:yyyy-MM-dd}", ReminderCard.BlockKind, item.Title, today + (item.Start ?? TimeSpan.Zero), end,
                item.AllDay ? ReminderNotice.AllDayToday : ReminderNotice.Later, item.Ref, Reminding: false, Timed: !item.AllDay && item.Start is not null,
                Link: item.Link));
        }
        foreach (var t in open.Where(t => t.Due!.Value.Date == today.AddDays(1)))
            rows.Add(Deadline(t, ReminderNotice.DueTomorrow, 0));
        // a pinned reminder stands for its item: the item's own row is not listed twice
        rows.RemoveAll(r => Pinned.Any(p => p.ItemRef == r.ItemRef));
        rows.AddRange(Pinned);
        return rows;
    }

    private static ReminderNotice Deadline(TaskEntry task, string phase, int overdueDays) =>
        new($"deadline:{task.Id}:{phase}", ReminderCard.TaskKind, task.Title, task.Due!.Value, null, phase,
            CalendarItemView.Deadline + ":" + task.Id, Reminding: false, Timed: task.Due.Value.TimeOfDay != TimeSpan.Zero, OverdueDays: overdueDays);

    /// <summary>Keys the student closed in this sample session.</summary>
    public HashSet<string> Dismissed { get; } = new(StringComparer.Ordinal);

    public string? DismissReminder(string key, DateTime now)
    {
        Dismissed.Add(key);
        var at = Pinned.FindIndex(n => n.Key == key);
        if (at >= 0) Pinned[at] = Pinned[at] with { Reminding = false };
        return null;
    }

    /// <summary>Sample cards confirmed or ignored: the reload after it does not bring them back.</summary>
    private readonly HashSet<string> _demoDecided = new(StringComparer.Ordinal);

    /// <summary>[C12] The sample cards confirmed (the others in <see cref="_demoDecided"/> were ignored): a card in the conversation says which.</summary>
    private readonly HashSet<string> _demoConfirmed = new(StringComparer.Ordinal);

    /// <summary>Puts made-up tasks due today in the list (the long-list screenshot).</summary>
    public void AddSampleTasksDueToday(int count, string title)
    {
        for (var i = 1; i <= count; i++) DemoTasks.Add(new($"t{_nextTask++}", $"{i:00}  {title}", DateTime.Today, false, "short"));
    }

    // In-memory calendar entries, so the calendar window can be exercised without a database.
    private readonly List<CalendarEntry> _entries = [];
    private int _nextEntryId = 1;

    public DemoShellDataSource()
    {
        // A few entries so the 7-day strip is not empty in the screenshots. Day +2 stays
        // free: the calendar round-trip test adds its own entry there.
        var today = DateTime.Today;
        Seed(today, "15:00", "17:00", "Demo.Plan1.Title");
        Seed(today.AddDays(1), "10:00", "12:00", "Demo.Strip1", DemoClassLink); // design 26: a made-up class link
        Seed(today.AddDays(1), "19:30", "20:30", "Demo.Strip2");
        Seed(today.AddDays(4), "14:00", "16:00", "Demo.Strip3");
        Seed(today.AddDays(5), "09:00", "10:00", "Demo.Strip2");
        Seed(today.AddDays(5), "13:00", "14:00", "Demo.Strip1");
        Seed(today.AddDays(5), "23:00", "23:59", "Demo.Strip4");
        SeedStudy();
        SeedReview();
    }

    // ---------- study page: an in-memory reading record ----------

    private sealed class DemoStudyDoc
    {
        public required string Path { get; init; }

        /// <summary>Demo documents are named through the resources so they follow the language.</summary>
        public string? TitleKey { get; init; }

        public string Title { get; set; } = string.Empty;

        public int Pages { get; set; }

        public int LastPage { get; set; } = 1;

        public DateTime OpenedAt { get; set; }

        public string DisplayTitle => TitleKey is null ? Title : Localizer.Get(TitleKey);
    }

    private sealed record DemoStudyQuestion(string Path, int Page, string? Key, string Text, DateTime AskedAt)
    {
        public string Question => Key is null ? Text : Localizer.Get(Key);
    }

    private readonly List<DemoStudyDoc> _studyDocs = [];
    private readonly List<DemoStudyQuestion> _studyQuestions = [];

    /// <summary>Paths of the demo's own study documents (none of them exists on disk).</summary>
    public const string DemoSadPath = "demo-sad-05.pdf";
    public const string DemoPlanPath = "demo-lecture.pdf";
    public const string DemoObPath = "demo-ob-02.pptx";

    private void SeedStudy()
    {
        var now = DateTime.Now;
        _studyDocs.Add(new DemoStudyDoc
        {
            Path = DemoSadPath, TitleKey = "Demo.Study.Doc1", Pages = 24, LastPage = 12, OpenedAt = now.AddMinutes(-40),
        });
        _studyDocs.Add(new DemoStudyDoc
        {
            Path = DemoPlanPath, TitleKey = "Demo.Reader.Title", Pages = DemoReaderService.DefaultPages, LastPage = 3,
            OpenedAt = now.AddDays(-1),
        });
        _studyDocs.Add(new DemoStudyDoc
        {
            Path = DemoObPath, TitleKey = "Demo.Study.Doc3", Pages = 18, LastPage = 7, OpenedAt = now.AddDays(-3),
        });

        // page 12 is the one the user keeps coming back to; page 18 twice; pages 3 and 13 once
        AskSeed(DemoSadPath, 12, "Demo.Study.Q2", now.AddDays(-3));
        AskSeed(DemoSadPath, 12, "Demo.Study.Q2", now.AddDays(-1));
        AskSeed(DemoSadPath, 12, "Demo.Study.Q1", now.AddMinutes(-45));
        AskSeed(DemoSadPath, 18, "Demo.Study.Q5", now.AddDays(-2));
        AskSeed(DemoSadPath, 18, "Demo.Study.Q5", now.AddDays(-1).AddHours(-2));
        AskSeed(DemoSadPath, 3, "Demo.Study.Q3", now.AddDays(-3).AddHours(1));
        AskSeed(DemoSadPath, 13, "Demo.Study.Q4", now.AddMinutes(-50));
        AskSeed(DemoPlanPath, 6, "Demo.Study.Q6", now.AddDays(-2));
        AskSeed(DemoPlanPath, 6, "Demo.Study.Q6", now.AddDays(-1));
    }

    private void AskSeed(string path, int page, string key, DateTime at) =>
        _studyQuestions.Add(new DemoStudyQuestion(path, page, key, string.Empty, at));

    public IReadOnlyList<StudyDocument> StudyDocuments() =>
        _studyDocs.Select(d => new StudyDocument(d.Path, d.DisplayTitle, d.Pages, d.LastPage, d.OpenedAt,
                _studyQuestions.Count(q => q.Path == d.Path)))
            .ToList();

    public IReadOnlyList<StudyQuestion> StudyQuestions(string path) =>
        _studyQuestions.Where(q => q.Path == path)
            .OrderBy(q => q.AskedAt)
            .Select(q => new StudyQuestion(q.Page, q.Question, q.AskedAt))
            .ToList();

    public void StudyOpened(string path, string title, int pageCount)
    {
        var doc = _studyDocs.FirstOrDefault(d => d.Path == path);
        if (doc is null)
        {
            _studyDocs.Add(new DemoStudyDoc { Path = path, Title = title, Pages = pageCount, OpenedAt = DateTime.Now });
            return;
        }

        if (doc.TitleKey is null) doc.Title = title;
        if (pageCount > 0) doc.Pages = pageCount;
        doc.OpenedAt = DateTime.Now;
    }

    public void StudyPageSeen(string path, int page)
    {
        if (_studyDocs.FirstOrDefault(d => d.Path == path) is { } doc && page >= 1) doc.LastPage = page;
    }

    public void StudyAsked(string path, int page, string question) =>
        _studyQuestions.Add(new DemoStudyQuestion(path, page, null, question, DateTime.Now));

    public string? StudyForget(string path)
    {
        if (_studyDocs.RemoveAll(d => d.Path == path) == 0) return Localizer.Get("Study.Error.Missing");
        _studyQuestions.RemoveAll(q => q.Path == path);
        return null;
    }

    // ---------- review sheet: in memory ----------

    private sealed class DemoReviewItem
    {
        public required string Id { get; init; }
        public required string Path { get; init; }
        public string? TitleKey { get; init; }
        public string Title { get; init; } = string.Empty;
        public int Page { get; init; }
        public string? QuestionKey { get; init; }
        public string Question { get; init; } = string.Empty;
        public string? PointKey { get; set; }
        public string Point { get; set; } = string.Empty;
        public string Kind { get; set; } = ReviewKinds.Model;
        public string? ExcerptKey { get; init; }
        public string Excerpt { get; init; } = string.Empty;
        public string? AnswerKey { get; init; }
        public string Answer { get; init; } = string.Empty;
        public DateTime CreatedAt { get; init; }

        private static string Text(string? key, string text) => key is null ? text : Localizer.Get(key);

        public ReviewItem ToItem() => new(Id, Path, Text(TitleKey, Title), Page, Text(QuestionKey, Question),
            Text(PointKey, Point), Kind, Text(ExcerptKey, Excerpt), Text(AnswerKey, Answer), CreatedAt);
    }

    private readonly List<DemoReviewItem> _review = [];
    private int _nextReviewId = 1;

    private void SeedReview()
    {
        var now = DateTime.Now;
        void Add(string path, string titleKey, int page, string questionKey, string pointKey, string kind, DateTime at) =>
            _review.Add(new DemoReviewItem
            {
                Id = (_nextReviewId++).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Path = path, TitleKey = titleKey, Page = page, QuestionKey = questionKey,
                PointKey = pointKey, Kind = kind, ExcerptKey = "Demo.Review.Excerpt", AnswerKey = "Demo.Review.Answer",
                CreatedAt = at,
            });

        Add(DemoSadPath, "Demo.Study.Doc1", 12, "Demo.Study.Q1", "Demo.Review.P1", ReviewKinds.Model, now.AddMinutes(-44));
        Add(DemoSadPath, "Demo.Study.Doc1", 12, "Demo.Study.Q2", "Demo.Review.P2", ReviewKinds.Model, now.AddDays(-1));
        Add(DemoSadPath, "Demo.Study.Doc1", 3, "Demo.Study.Q3", "Demo.Review.P3", ReviewKinds.Model, now.AddDays(-3));
        Add(DemoSadPath, "Demo.Study.Doc1", 18, "Demo.Study.Q5", "Demo.Review.P4", ReviewKinds.Fallback, now.AddDays(-2));
        Add(DemoPlanPath, "Demo.Reader.Title", 6, "Demo.Study.Q6", "Demo.Review.P5", ReviewKinds.User, now.AddDays(-1).AddHours(-3));
    }

    public IReadOnlyList<ReviewItem> ReviewItems() => _review.Select(i => i.ToItem()).ToList();

    public (ReviewItem? Item, string? Failure) ReviewAdd(ReviewDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.KeyPoint)) return (null, Localizer.Get("Review.Error.EmptyPoint"));

        var same = _review.FirstOrDefault(i => i.Path == draft.Path && i.Page == draft.Page
                                                && i.ToItem().Question == draft.Question && i.ToItem().Answer == draft.Answer);
        if (same is not null) return (same.ToItem(), null);

        var item = new DemoReviewItem
        {
            Id = (_nextReviewId++).ToString(System.Globalization.CultureInfo.InvariantCulture),
            Path = draft.Path, Title = draft.DocumentTitle, Page = draft.Page, Question = draft.Question,
            Point = draft.KeyPoint.Trim(), Kind = draft.KeyPointKind, Excerpt = draft.Excerpt, Answer = draft.Answer,
            CreatedAt = DateTime.Now,
        };
        _review.Add(item);
        return (item.ToItem(), null);
    }

    public string? ReviewUpdateKeyPoint(string id, string keyPoint)
    {
        if (string.IsNullOrWhiteSpace(keyPoint)) return Localizer.Get("Review.Error.EmptyPoint");
        if (_review.FirstOrDefault(i => i.Id == id) is not { } item) return Localizer.Get("Review.Error.Missing");
        item.PointKey = null;
        item.Point = keyPoint.Trim();
        item.Kind = ReviewKinds.User;
        return null;
    }

    public string? ReviewRemove(string id) =>
        _review.RemoveAll(i => i.Id == id) == 1 ? null : Localizer.Get("Review.Error.Missing");

    /// <summary>The demo reader opens the demo's own documents under their names and page counts.</summary>
    private (string TitleKey, int Pages)? KnownDocument(string path) =>
        _studyDocs.FirstOrDefault(d => d.Path == path && d.TitleKey is not null) is { } doc
            ? (doc.TitleKey!, doc.Pages)
            : null;

    // sample titles are kept as resource keys, so they follow the language like the sample tasks do
    private void Seed(DateTime date, string start, string end, string titleKey, string? link = null)
    {
        var id = (_nextEntryId++).ToString();
        _entries.Add(new CalendarEntry(id, date.Date, start, end, titleKey));
        if (link is not null) _entryLinks[id] = link;
    }

    // ---------- design 26: class links (made up; nothing is opened) ----------

    /// <summary>The sample's class link: a made-up address on a usual meeting site.</summary>
    public const string DemoClassLink = "https://abc-uni.webex.com/meet/xyz123";

    private static readonly string[] DemoMeetingHosts = ["webex.com", "zoom.us", "teams.microsoft.com", "teams.live.com", "meet.google.com"];

    /// <summary>Each entry's link, by entry id, as saved.</summary>
    private readonly Dictionary<string, string> _entryLinks = new(StringComparer.Ordinal);

    /// <summary>Hosts the student said not to ask about again (R18), for this sample session.</summary>
    public HashSet<string> TrustedLinkHosts { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>R19: the sample starts no program; it keeps the addresses it was asked to open.</summary>
    public List<string> OpenedLinks { get; } = [];

    /// <summary>
    /// R18 for the sample; the real rule is MeetingLinks.Ask in Core: http asks every time; a usual meeting site, or a site
    /// the student trusted, opens at once; any other site asks first.
    /// </summary>
    private LinkView? DemoLink(string? url)
    {
        if (LinkView.Valid(url) is not { } u) return null;
        var host = u.IdnHost.ToLowerInvariant();
        var meeting = !host.Contains("xn--", StringComparison.Ordinal)
                      && DemoMeetingHosts.Any(k => host == k || host.EndsWith("." + k, StringComparison.Ordinal));
        var ask = u.Scheme == Uri.UriSchemeHttp ? LinkView.Always : meeting || TrustedLinkHosts.Contains(host) ? LinkView.No : LinkView.First;
        return new LinkView(u.AbsoluteUri, u.IdnHost, ask);
    }

    public string? OpenLink(string url)
    {
        if (LinkView.Valid(url) is not { } u) return Localizer.Get("Link.Invalid");
        OpenedLinks.Add(u.AbsoluteUri);
        return null;
    }

    public void TrustLinkHost(string host)
    {
        if (!string.IsNullOrWhiteSpace(host)) TrustedLinkHosts.Add(host.Trim().ToLowerInvariant());
    }

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) CalendarCard()
    {
        var rows = CalendarEntries(DateTime.Today, DateTime.Today.AddDays(14))
            .Select(e => new CardItem(e.Title, WhenText.Block(e.Date, e.Start, e.End)) { Ref = e.Id })   // design 25, R10 (C11)
            .ToList();
        return (WhenText.Date(DateTime.Today), string.Empty, rows);
    }

    public IReadOnlyList<CalendarEntry> CalendarEntries(DateTime from, DateTime to)
    {
        ThrowIfCalendarFails();
        return CalendarEntriesKept(from, to);
    }

    private IReadOnlyList<CalendarEntry> CalendarEntriesKept(DateTime from, DateTime to) =>
        _entries.Where(e => e.Date.Date >= from.Date && e.Date.Date <= to.Date)
            .OrderBy(e => e.Date).ThenBy(e => e.Start, StringComparer.Ordinal)
            .Select(e => e.Title.StartsWith("Demo.", StringComparison.Ordinal) ? e with { Title = Localizer.Get(e.Title) } : e)
            .Select(e => _entryLinks.TryGetValue(e.Id, out var url) ? e with { Link = DemoLink(url) } : e)
            .ToList();

    public string? AddCalendarEntry(DateTime date, string start, string end, string title, string? link = null, string? place = null, string? category = null)
    {
        var clean = link?.Trim() ?? string.Empty;
        var valid = LinkView.Valid(clean);
        if (clean.Length > 0 && valid is null) return Localizer.Get("Link.Invalid");
        var id = (_nextEntryId++).ToString();
        _entries.Add(new CalendarEntry(id, date.Date, start, end, title, Place: string.IsNullOrWhiteSpace(place) ? null : place.Trim(),
            Category: string.IsNullOrEmpty(category) ? null : category));
        if (valid is not null) _entryLinks[id] = valid.AbsoluteUri;
        return null;
    }

    public string? UpdateCalendarEntry(string id, DateTime date, string start, string end, string title, string? link = null, string? place = null, string? category = null)
    {
        var index = _entries.FindIndex(e => e.Id == id);
        if (index < 0) return Localizer.Get("Calendar.Error.Missing");
        var clean = link?.Trim();
        var valid = LinkView.Valid(clean);
        if (clean is { Length: > 0 } && valid is null) return Localizer.Get("Link.Invalid");
        // design 48, 4-10: null leaves the place as it is, empty removes it
        var kept = place is null ? _entries[index].Place : string.IsNullOrWhiteSpace(place) ? null : place.Trim();
        _entries[index] = new CalendarEntry(id, date.Date, start, end, title, Place: kept, Category: category is null ? _entries[index].Category : category.Length == 0 ? null : category);
        // R15: null leaves the link, empty removes it
        if (clean is null) return null;
        if (valid is null) _entryLinks.Remove(id);
        else _entryLinks[id] = valid.AbsoluteUri;
        return null;
    }

    public string? DeleteCalendarEntry(string id)
    {
        _entryLinks.Remove(id);
        return _entries.RemoveAll(e => e.Id == id) == 1 ? null : Localizer.Get("Calendar.Error.Missing");
    }

    // corrections typed into the edit form, kept so the cards show them (memory only)
    private readonly Dictionary<string, PendingDraft> _demoEdits = new(StringComparer.Ordinal);

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) PendingCard()
    {
        var first = new CardItem(Localizer.Get("Demo.Plan1.Title"), string.Empty,
            Localizer.Get("Demo.Incoming.Source"), Localizer.Get("Demo.Incoming.File"),
            tag: Localizer.Get("Card.Tag.Mail")) { Place = Localizer.Get("Demo.Incoming.Place"), Ref = "demo-1" };
        var second = new CardItem(Localizer.Get("Demo.Plan2.Title"), string.Empty) { Ref = "demo-2" };
        foreach (var item in new[] { first, second })
        {
            // the dates are relative to today (+3, +6: free days on the sample calendar), written the one way (design 12, F16):
            // "12月10日 周四 09:00–11:00", as the real pending entries
            var draft = PendingDraftOf(item)!;
            item.Title = draft.Title;
            var day = draft.Date is { } date ? WhenText.Date(date) : string.Empty;
            item.When = WhenText.Range(CalendarItemView.ReadClock(draft.Start), CalendarItemView.ReadClock(draft.End),
                draft.Start.Length == 0 && draft.End.Length == 0) is var span && span.Length > 0
                ? $"{day} {span}".Trim() : day;
            if (_demoEdits.ContainsKey(item.Ref!)) item.Place = draft.Place.Length == 0 ? null : draft.Place;
            item.Clashes = SampleClashes(item, draft); // design 31, section 5
            if (draft is { HasEvent: true, Date: { } on } && on.Date >= DateTime.Today && CalendarItemView.ReadClock(draft.Start) is { } from) // design 58
                item.Day = DayLoad.Of(CalendarItems(on, on), from, CalendarItemView.ReadClock(draft.End));
        }

        // a waiting study plan draft is newer than the sample items, so it comes first; the school portal's
        // cards come before it (there are none until the demo portal has been read: DemoShellDataSource.Portal.cs)
        var rows = new List<CardItem>(PortalRows());
        if (PlanRow() is { } plan) rows.Add(plan);
        // the sample mail cards (design 11, 6.7): 01 is the old demo-1, read yesterday; 02-04 after 检查邮件
        rows.AddRange(MailRows());
        if (ImageRow() is { } picture) rows.Insert(0, picture);
        if (!_demoDecided.Contains("demo-2")) rows.Add(second);
        return (Localizer.Get("Card.Pending"), Localizer.Get("Card.Empty.Pending"), rows);
    }

    public PendingDraft? PendingDraftOf(CardItem item)
    {
        if (item.Ref is not ("demo-1" or "demo-2") && !IsImageRef(item.Ref)) return null; // only the sample items can be edited
        if (_demoEdits.TryGetValue(item.Ref!, out var edit)) return edit;
        if (IsImageRef(item.Ref)) return ImageDraft(); // [C12] the picture's entry, as its card shows it
        // demo-1 is mail 01 (D6 09:00-11:00, DK A); demo-2 the assistant's item on today + 3
        var day = DateTime.Today.AddDays(item.Ref == "demo-1" ? 6 : 3);
        var (start, end) = ("09:00", "11:00");
        var title = item.Ref == "demo-1" ? DemoMailSet.For(DateTime.Today)[0].Subject : item.Title;
        var place = item.Ref == "demo-1" ? "DK A" : item.Place ?? string.Empty;
        return new PendingDraft(title, day, start, end, place, day, HasEvent: true, HasTask: true);
    }

    public string? RevisePending(CardItem item, PendingDraft draft)
    {
        if (item.Ref is null) return Localizer.Get("Revise.Nothing");
        if (draft.Title.Trim().Length == 0) return Localizer.Get("Calendar.Error.Title");
        var was = IsImageRef(item.Ref) ? ImageDraft() : null;
        _demoEdits[item.Ref] = draft;
        // [C12] design 07, R21: a picture's entry whose date or time changed says so instead of its basis (as the real one does)
        if (was is not null && (was.Date != draft.Date || was.Start != draft.Start || was.End != draft.End)) DemoImageEdited = true;
        return null;
    }

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) NoteCard() => (
        Localizer.Get("Card.Note"),
        Localizer.Get("Card.Empty.Note"),
        NotesText().Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select((text, i) => new CardItem(text) { Ref = i.ToString(System.Globalization.CultureInfo.InvariantCulture) })
            .ToList());

    public bool IsSample => true;

    /// <summary>Made-up records, one of each kind, so the privacy section can be looked at.</summary>
    public IReadOnlyList<OutboundLogRow> OutboundRecords(int count)
    {
        var now = DateTime.Now;
        const string cloud = "https://api.example-cloud.com/v1";
        return new List<OutboundLogRow>
        {
            new(now.AddMinutes(-3), "sent-redacted", cloud, 412, ["student_id: ******32"]),
            new(now.AddMinutes(-20), "sent", cloud, 538, []),
            new(now.AddHours(-2), "refused-by-user", cloud, 377, ["email: **********du"]),
            new(now.AddHours(-5), "send-failed", cloud, 291, ["attempted: sent", "error: connection refused"]),
            new(now.AddDays(-1), "refused-no-consent", cloud, 650, ["student_id: ******32"]),
        }.Take(Math.Max(0, count)).ToList();
    }

    // ---------- the AI notes page: an in-memory sandbox ----------

    private string? _notes;
    private string? _guidance;
    private readonly Dictionary<string, (string Text, DateTime At, bool ByUser)> _sandboxEdits = new(StringComparer.Ordinal);
    private readonly HashSet<int> _checked = [];

    /// <summary>The notes section and the today page's notes card are one text (as in the real source).</summary>
    private string NotesText() => _notes ?? Localizer.Get("Demo.Note1");

    public IReadOnlyList<SandboxSection> SandboxSections()
    {
        var now = DateTime.Now;
        var list = new List<SandboxSection>
        {
            new("brief", Localizer.Get("Demo.Sandbox.Brief"), now.AddDays(-1).AddHours(-2), false, !_checked.Contains(1), 1),
            // the demo note is the student's own words (it is on the today page), not the AI's
            new("notes", NotesText(), now.AddDays(-3), true),
            new("output", string.Empty, null, false),
            new("proposals", Localizer.Get("Demo.Sandbox.Proposals"), now.AddMinutes(-9), false, !_checked.Contains(2), 2),
        };

        foreach (var (key, edit) in _sandboxEdits)
        {
            var i = list.FindIndex(s => s.Key == key);
            if (i >= 0) list[i] = new SandboxSection(key, edit.Text, edit.At, edit.ByUser);
        }

        return list;
    }

    public IReadOnlyList<SandboxRequest> SandboxRequests(int limit)
    {
        if (_requestsCleared) return [];
        var now = DateTime.Now;
        var plus2 = WhenText.Date(DateTime.Today.AddDays(2)); // design 12, F16
        return new List<SandboxRequest>
        {
            new(now.AddMinutes(-10), Localizer.Get("Demo.Sandbox.Q1"), "local:qwen2.5:3b", [],
                [], Localizer.Get("Demo.Sandbox.A1"), 11, _checked.Contains(11))
            {
                Wrong = _wrong.Contains(11),
                Group = "demo-q1",
                Stamp = new AnswerStamp("ollama", "qwen2.5:3b", false),
                Route = new AnswerRoute("chat", "", Basis: "question"),
            },
            new(now.AddDays(-1).AddMinutes(-30), Localizer.Get("Demo.Sandbox.Q2"), "local:qwen2.5:3b",
                [Localizer.Get("Demo.Sandbox.R1")], [$"{plus2} 14:00–16:00 {Localizer.Get("Demo.Strip3")}", Localizer.Get("Demo.Sandbox.T1")],
                Localizer.Get("Demo.Sandbox.A2"), 12, true)
            {
                Group = "demo-q2",
                Stamp = new AnswerStamp("ollama", "qwen2.5:3b", false),
                Route = new AnswerRoute("planner", "proposals", 2, Basis: "change-request"),
            },
        }.Take(Math.Max(0, limit)).ToList();
    }

    public string? SandboxMarkChecked(int entryId)
    {
        _checked.Add(entryId);
        return null;
    }

    private readonly HashSet<int> _wrong = [];

    public string? SandboxMarkWrong(int entryId, bool wrong)
    {
        if (wrong && !_checked.Contains(entryId)) _wrong.Add(entryId);
        else if (!wrong) _wrong.Remove(entryId);
        return null;
    }

    public string SandboxGuidance() => _guidance ?? Localizer.Get("Demo.Sandbox.Guidance");

    public string? SandboxSetGuidance(string text)
    {
        SaveDemoVersion("guidance", text, () => _guidance = text); // design 47, 3-5
        return null;
    }

    public string? SandboxEdit(string section, string text)
    {
        if (!SandboxViewModel.SectionKeys.Contains(section)) return Localizer.Get("Sandbox.Error.Unknown");
        SaveDemoVersion(section, text, () => // design 47, 3-5
        {
            if (section == "notes") _notes = text;
            else _sandboxEdits[section] = (text, DateTime.Now, true);
        });
        return null;
    }

    // a plan confirmed through the generic path writes what is still chosen, like the plan page does; a portal
    // card leaves the demo's own list, so the reload after it does not bring it back
    public string? IncomingConfirmed(CardItem item)
    {
        if (MailDecided(item)) return null;
        if (item.Ref is { } sample && (sample is "demo-1" or "demo-2" || IsImageRef(sample)))
        {
            // a sample card confirmed really lands on the sample calendar (design 12, F12); [C12] so does the picture's entry
            var draft = PendingDraftOf(item)!;
            _entries.Add(new CalendarEntry((_nextEntryId++).ToString(), (draft.Date ?? DateTime.Today).Date, draft.Start, draft.End, draft.Title));
            _demoDecided.Add(sample);
            _demoConfirmed.Add(sample);
            DemoWrote(sample, [_entries[^1]]); // design 48, 4-3
            return null;
        }

        return item.Ref == PlanReference
            ? ConfirmStudyPlan(_planBlocks?.Where(b => !_planLeftOut.Contains(b.Key)).Select(b => b.Key).ToList() ?? [])
            : PortalDecided(item, confirmed: true);
    }

    public string? IncomingIgnored(CardItem item)
    {
        if (MailDecided(item)) return null;
        if (item.Ref is { } sample && (sample is "demo-1" or "demo-2" || IsImageRef(sample)))
        {
            _demoDecided.Add(sample);
            return null;
        }

        return item.Ref == PlanReference ? DiscardStudyPlan() : PortalDecided(item, confirmed: false);
    }

    public string? NoteEdited(CardItem? item, string text)
    {
        _notes = NoteText.Change(NotesText(), item?.Title, int.TryParse(item?.Ref, out var index) ? index : -1, text);
        return null;
    }

    public Task<string?> AskAsync(string instruction) => Task.FromResult<string?>(null);

    public string LocalModelStatus() => Localizer.Get("Demo.LocalModel");

    public string? EnableOllama(string model) => null;

    public string? InstallBuiltIn(IProgress<double> progress)
    {
        progress.Report(1);
        return null;
    }

    /// <summary>Demo data: two sizes so the picker has something to show.</summary>
    public IReadOnlyList<LocalModelOption> LocalModelOptions() =>
    [
        new("demo-small", "Demo 0.5B", "0.4 GB", false, false),
        new("demo-large", "Demo 1.5B", "1.0 GB", true, false)
    ];

    public string? RecommendedLocalModelId() => "demo-large";

    public string? DeleteBuiltIn(out string message)
    {
        message = Localizer.Get("Demo.LocalModelDeleted");
        return null;
    }

    public string? SwitchToBuiltIn() => null;

    public (string Status, bool Available, bool Enabled) ThunderbirdMail() =>
        (Localizer.Get("Demo.Thunderbird.Status"), true, true);

    public bool SetUseThunderbird(bool enabled) => true;

    public IReadOnlyList<MailFolderInfo> MailFolders() =>
    [
        new("outlook.office365.com", "INBOX", "student@student.example.edu", "outlook.office365.com", 282.3, true),
        new("imap.gmail-1.com", "INBOX", "study.one@example.com", "imap.gmail.com", 107.6, true),
        new("imap.gmail-2.com", "INBOX", "study.two@example.com", "imap.gmail.com", 76.6, false),
        new("imap.163-1.com", "INBOX", "study@example.cn", "imap.163.com", 0.4, true),
    ];

    public bool SetMailFolderEnabled(string account, string folder, bool enabled) => true;

    public bool SetOnlyMailbox(string mailbox) => true;

    public string FetchNow() => string.Empty;

    public void RescanMail()
    {
    }

    public IReadOnlyList<EmailAccountInfo> EmailAccounts() =>
        [new EmailAccountInfo("student@student.example.edu", "imap.example.edu", 993, 7, false)];

    public IReadOnlyList<MailProviderInfo> MailProviders() =>
    [
        new("Gmail", "imap.gmail.com", 993, "gmail.com"),
        new(Localizer.Current.StartsWith("zh", StringComparison.Ordinal) ? "QQ 邮箱" : "QQ Mail", "imap.qq.com", 993, "qq.com"),
    ];

    public string? AddEmailAccount(string address, string host, int port, string secret, int lookbackDays,
        bool unreadOnly) => null;

    public bool RemoveEmailAccount(string address) => true;

    public string ImportEmailAccounts() => Localizer.Get("Demo.Thunderbird.Import");

    public Task<MailAccountTest> TestEmailAccountAsync(string address) => Task.FromResult(new MailAccountTest(MailProblem.None, 12));

    public IReadOnlyList<string> WebSources() => ["https://elearning.usm.my/notices"];

    public string? AddWebSource(string url) => null;

    public bool RemoveWebSource(string url) => true;

    private List<TaskEntry>? _tasks;
    private int _nextTask = 100;

    private List<TaskEntry> DemoTasks => _tasks ??=
    [
        new("t1", "Demo.Task.1", DateTime.Today.AddDays(-1), false, "short"),
        new("t2", "Demo.Task.2", DateTime.Today, false, "short"),
        new("t3", "Demo.Task.3", DateTime.Today.AddDays(3), false, "mid"),
        new("t4", "Demo.Task.4", DateTime.Today.AddDays(20), false, "long"),
        new("t5", "Demo.Task.5", null, false, "short"),
        new("t6", "Demo.Task.6", DateTime.Today.AddDays(-3), true, "short"),
    ];

    /// <summary>Sample titles are kept as resource keys so they follow the language; typed titles stay as typed.</summary>
    public IReadOnlyList<TaskEntry> Tasks() => DemoTasks
        .Select(t => t.Title.StartsWith("Demo.Task.", StringComparison.Ordinal) ? t with { Title = Localizer.Get(t.Title) } : t)
        .ToList();

    public string? AddTask(string title, DateTime? due)
    {
        DemoTasks.Add(new($"t{_nextTask++}", title, due, false, "short"));
        return null;
    }

    public string? UpdateTask(string id, string title, DateTime? due, string level) =>
        ChangeTask(id, t => t with { Title = title, Due = due, Level = level });

    public string? SetTaskDone(string id, bool done) => ChangeTask(id, t => t with { Done = done });

    public string? DeleteTask(string id) =>
        DemoTasks.RemoveAll(t => t.Id == id) > 0 ? null : Localizer.Get("Tasks.Error.Gone");

    private string? ChangeTask(string id, Func<TaskEntry, TaskEntry> change)
    {
        var at = DemoTasks.FindIndex(t => t.Id == id);
        if (at < 0) return Localizer.Get("Tasks.Error.Gone");
        DemoTasks[at] = change(DemoTasks[at]);
        return null;
    }

    // design 45, 1-4: the three fields show the made-up account in use (DemoShellDataSource.CloudAccounts.cs)
    public (string Model, string Url, bool Configured) CloudSettings() =>
        DemoAccount is { } a ? (a.Model, a.Url, true) : (string.Empty, string.Empty, false);

    public string? SaveCloud(string model, string url, string apiKey)
    {
        var result = DemoAccount is { } a ? ChangeCloudAccount(a.Id, a.OwnName, model, url, apiKey) : AddCloudAccount(string.Empty, model, url, apiKey);
        return result.Ok ? null : result.Message;
    }

    public string? RemoveCloud()
    {
        _demoAccounts.RemoveAll(a => a.Current);
        return null;
    }

    public bool GpuEnabled() => false;

    public string? SetGpu(bool enabled) => null;

    /// <summary>Tests (review 12-23, item 17): this reader instead of the demo's.</summary>
    public IReaderService? ReaderOverride { get; set; }

    public IReaderService CreateReader() => ReaderOverride ?? new DemoReaderService(KnownDocument)
        { FormOf = ReaderFormOf, OutlineOverride = ReaderOutlineOverride, AskOverride = ReaderAskOverride };

    /// <summary>Tests (review B3/B7, 12-07): passed to every reader made from now on.</summary>
    public Func<CancellationToken, Task<ReaderOutline>>? ReaderOutlineOverride { get; set; }

    /// <summary>Tests (review B3): passed to every reader made from now on.</summary>
    public Func<Task<string>>? ReaderAskOverride { get; set; }

    // ---------- advanced panel (demo store) ----------
    //
    // The demo keeps a tiny in-memory store with the same shape as the real one, so the panel's
    // edit / save / reset / refuse paths can be exercised without Core or a settings file.

    private static readonly Dictionary<string, string> PromptDefaults = new(StringComparer.Ordinal)
    {
        ["lecture.persona/persona"] =
            "你是一位博学、热心的学长/学姐，正在陪学弟/学妹看一份课程材料。你讲得具体、口语、不端架子。",
        ["summary.one-line/instruction"] = "你是摘要器。用一句话概括下面的材料，不超过 80 字。",
        ["chat.system/protocol"] = "输出格式：只输出一个 JSON 对象，不要代码块、不要解释。",
    };

    private readonly Dictionary<string, string> _promptStore = new(PromptDefaults, StringComparer.Ordinal);

    /// <summary>Two prompt entries and one parameter group: enough for the panel, shots and tests.</summary>
    public AdvancedSnapshot AdvancedSnapshot() => new(
    [
        new AdvancedItemData("prompt", "Prompt.Chat.Title", "Prompt.Chat.Purpose",
            string.Format(Localizer.Get("Demo.CallSite"), "CogniCustosRuntime.ChatAsync"),
            [
                new AdvancedRowData("Prompt.Chat.Persona", "", "你是 CogniCustos 的助手，运行在学生的本地电脑上。…",
                    false, "chat.system", "persona"),
                new AdvancedRowData("Prompt.Chat.Protocol", "", Prompt("chat.system/protocol"), true,
                    "chat.system", "protocol"),
            ]),
        new AdvancedItemData("prompt", "Prompt.LecturePersona.Title", "Prompt.LecturePersona.Purpose",
            string.Format(Localizer.Get("Demo.CallSite"), "DocLecture.OutlineAsync / AskAsync"),
            [
                new AdvancedRowData("Prompt.LecturePersona.Persona", "", Prompt("lecture.persona/persona"),
                    false, "lecture.persona", "persona", IsOverridden("lecture.persona/persona")),
            ],
            CanTry: true),
        new AdvancedItemData("prompt", "Prompt.Summary.Title", "Prompt.Summary.Purpose",
            string.Format(Localizer.Get("Demo.CallSite"), "RawStore.Summarizer"),
            [
                new AdvancedRowData("Prompt.Summary.Instruction", "", Prompt("summary.one-line/instruction"),
                    false, "summary.one-line", "instruction", IsOverridden("summary.one-line/instruction")),
            ],
            CanTry: true),
        new AdvancedItemData("parameter", "Advanced.Llama.Title", "Advanced.Llama.Purpose",
            string.Format(Localizer.Get("Demo.CallSite"), "LlamaModelProvider"),
            [
                new AdvancedRowData(null, "contextSize", "2048", false),
                new AdvancedRowData(null, "maxTokens", "512", false),
            ]),
    ]);

    public PromptEditResult SavePromptOverride(string promptKey, string segmentId, string text)
    {
        var id = promptKey + "/" + segmentId;
        if (!PromptDefaults.ContainsKey(id))
            return new PromptEditResult(Localizer.Get("Demo.Prompt.Missing"), string.Empty, false);
        if (id == "chat.system/protocol")
            return new PromptEditResult(Localizer.Get("Demo.Prompt.Locked"), string.Empty, false);
        if (string.IsNullOrWhiteSpace(text))
            return new PromptEditResult(Localizer.Get("Demo.Prompt.Empty"), string.Empty, false);

        _promptStore[id] = text.Trim();
        return new PromptEditResult(null, _promptStore[id], IsOverridden(id));
    }

    public PromptEditResult ResetPromptOverride(string promptKey, string segmentId)
    {
        var id = promptKey + "/" + segmentId;
        if (!PromptDefaults.TryGetValue(id, out var text))
            return new PromptEditResult(Localizer.Get("Demo.Prompt.Missing"), string.Empty, false);
        if (id == "chat.system/protocol")
            return new PromptEditResult(Localizer.Get("Demo.Prompt.Locked"), string.Empty, false);

        _promptStore[id] = text;
        return new PromptEditResult(null, text, false);
    }

    public IReadOnlyList<string> WebAllowedDomains() => _demoAllowed;

    public string FetchWebNow() => Localizer.Get("Demo.FetchWeb");

    private static readonly List<string> _demoAllowed = ["www.usm.my"];

    public string? AllowWebDomain(string domain)
    {
        if (!_demoAllowed.Contains(domain)) _demoAllowed.Add(domain);
        return null;
    }

    public string? RevokeWebDomain(string domain) { _demoAllowed.Remove(domain); return null; }

    private readonly HashSet<string> _demoCookies = [];

    public string? SetWebCookie(string host, string cookieHeader)
    {
        if (string.IsNullOrWhiteSpace(cookieHeader)) return Localizer.Get("Demo.CookieEmpty");
        _demoCookies.Add(host);
        return null;
    }

    public string? ClearWebCookie(string host) { _demoCookies.Remove(host); return null; }

    public bool WebCookieSet(string host) => _demoCookies.Contains(host);

    public Task<string> ReadWebOnceAsync(string url) =>
        Task.FromResult(Localizer.Get("Demo.WebRead"));

    public VoiceInfo SpeechStatus() => new(true, "system", Localizer.Get("Demo.Speech"));

    public Task<VoiceResult> ListenAsync(CancellationToken ct = default) =>
        Task.FromResult(new VoiceResult(true, Localizer.Get("Demo.VoiceText"), "", 12, "system"));

    public string? UseModelSpeech(bool useModel) =>
        useModel ? Localizer.Get("Demo.NoAsrModel") : null;

    public void LanguageChanged(string culture)
    {
        // the demo has no runtime behind it; the labels already follow the localiser
    }

    public Task<CloudTestResult> TestCloudAsync(string model, string url, string apiKey) =>
        Task.FromResult(string.IsNullOrWhiteSpace(url)
            ? new CloudTestResult(false, Localizer.Get("Demo.CloudUrlEmpty"), 1)
            : new CloudTestResult(true, string.Format(Localizer.Get("Demo.CloudOk"), model), 42));
    public Task<PromptTryResult> TryPromptAsync(string promptKey) =>
        Task.FromResult(new PromptTryResult(true,
            Localizer.Get("Demo.TryPrompt"),
            Localizer.Get("Demo.TryAnswer"),
            12, string.Empty));

    private string Prompt(string id) => _promptStore.TryGetValue(id, out var text) ? text : string.Empty;

    private bool IsOverridden(string id) =>
        _promptStore.TryGetValue(id, out var text) && PromptDefaults.TryGetValue(id, out var original)
        && text != original;
}
