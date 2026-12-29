using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>The pages the left navigation switches between (re-layout v2, plan task A8).</summary>
public enum NavPage
{
    Today,
    Calendar,
    Tasks,
    Study,
    /// <summary>User test 12-06 (#1): the knowledge base, its own item after Study (it was Study's third tab).</summary>
    Knowledge,
    Inbox,
    Sandbox,
}

/// <summary>
/// One entry in the left navigation: icon above a short label, a pill behind it when it is
/// the current page, and an optional count badge (the inbox shows how many items wait).
/// </summary>
public sealed class NavItem : ObservableObject
{
    private readonly string _labelKey;
    private readonly string _shortcut;
    private bool _isActive;
    private int _badge;

    public NavItem(NavPage page, string glyph, string labelKey, string shortcut, RelayCommand command)
    {
        Page = page;
        Glyph = glyph;
        _labelKey = labelKey;
        _shortcut = shortcut;
        Command = command;
    }

    public NavPage Page { get; }

    /// <summary>Segoe Fluent / MDL2 glyph, the same icon font the rest of the shell uses.</summary>
    public string Glyph { get; }

    public RelayCommand Command { get; }

    public string Label => Localizer.Get(_labelKey);

    /// <summary>Tooltip and screen-reader name: the label plus its keyboard shortcut.</summary>
    public string Tooltip => string.IsNullOrEmpty(_shortcut) ? Label : $"{Label} · {_shortcut}";

    public bool IsActive
    {
        get => _isActive;
        set => Set(ref _isActive, value);
    }

    public int Badge
    {
        get => _badge;
        set
        {
            if (!Set(ref _badge, value)) return;
            OnPropertyChanged(nameof(HasBadge));
            OnPropertyChanged(nameof(BadgeText));
        }
    }

    public bool HasBadge => _badge > 0;

    public string BadgeText => _badge > 9 ? "9+" : _badge.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Tooltip));
    }
}

/// <summary>One line of the hover on an entry; a link stays on one line and is cut when it is long (design 62, R8).</summary>
public sealed record StripTipLine(string Text, bool IsLink = false)
{
    public Avalonia.Media.TextWrapping Wrapping => IsLink ? Avalonia.Media.TextWrapping.NoWrap : Avalonia.Media.TextWrapping.Wrap;
}

/// <summary>
/// One entry shown in a day column of the 7-day strip. User, 12-24 ("crowded, and still not all of it is shown"; the sample was approved) and design 62: the box
/// holds the time and the name alone, the hover says everything the entry has, and a press opens the entry to change or delete it.
/// </summary>
public sealed record StripEntry(string Time, string Title, bool IsDeadline = false, bool IsWaiting = false)
{
    /// <summary>Design 58: the entry shares its time with another (amber and bold); <see cref="TipLines"/> then says with what.</summary>
    public bool IsClash { get; init; }

    /// <summary>Design 62, R4: it is over; shown where there is room for it, in pale letters.</summary>
    public bool IsOver { get; init; }

    /// <summary>"entry:7" or "deadline:3": what a press opens.</summary>
    public string Ref { get; init; } = string.Empty;

    /// <summary>The hover, under the name: the day and both times ("12月25日 周五 15:00–17:00", "截止：12月27日 周日 23:59").</summary>
    public string TipWhen { get; init; } = string.Empty;

    /// <summary>The hover, under that: the type, the place, the link and what it overlaps; only what the entry has.</summary>
    public IReadOnlyList<StripTipLine> TipLines { get; init; } = [];

    /// <summary>The whole hover as text: what a screen reader says for the button.</summary>
    public string FullTip => string.Join(Environment.NewLine, TipLines.Select(l => l.Text).Prepend(TipWhen.Length > 0 ? TipWhen : Time).Prepend(Title));

    /// <summary>A press on the entry: its form, on the Today page.</summary>
    public RelayCommand? OpenCommand { get; init; }

    /// <summary>What the box shows of <paramref name="item"/>, and all of it for the hover.</summary>
    public static StripEntry Of(CalendarItemView item, bool over = false, Action<CalendarItemView>? open = null)
    {
        var lines = new List<StripTipLine>();
        if (!item.IsDeadline && CalendarViewModel.CategoryName(item.Category) is { } type) lines.Add(new(string.Format(Localizer.Get("Today.Strip.Tip.Type"), type)));
        if (item.Place is { Length: > 0 } place) lines.Add(new(string.Format(Localizer.Get("Calendar.Entry.Place"), place)));
        if (item.Link is { } link) lines.Add(new(string.Format(Localizer.Get("Link.Card.Host"), link.Url), IsLink: true));
        lines.AddRange(ClashText.Lines(item.HasClash ? item.Clashes : []).Select(l => new StripTipLine(l)));
        var time = WhenText.Short(item);
        return new StripEntry(!item.IsDeadline && item.Category == "exam" && time.Length > 0 ? $"{time} · {Localizer.Get("Calendar.Category.Exam")}" : time,
            item.Title, item.IsDeadline, item.Waiting)
        {
            Ref = item.Ref,
            IsClash = item.HasClash,
            IsOver = over,
            TipWhen = item.IsDeadline
                ? string.Format(Localizer.Get("Reminder.When.Task"), WhenText.DateAndTime(item.Day, item.Start is { } due ? StudyPlanText.Clock(due) : null))
                : WhenText.DateAndTime(item.Day, WhenText.InDay(item)),
            TipLines = lines,
            OpenCommand = open is null ? null : new RelayCommand(() => open(item)),
        };
    }

    /// <summary>Open item 606: the title as the narrow card draws it, free to end a line after a full-width mark before a Latin word.</summary>
    public string ShownTitle => LineBreaks.AfterPhraseMarks(Title);

    /// <summary>
    /// User, 12-24: English is not laid out like Chinese. Its words are long and break only between them, so a name without a Chinese character has a slightly smaller
    /// letter. Every name may take three lines (Fable's check of design 62, R3).
    /// </summary>
    public double TitleSize => IsChinese ? 14 : 13;

    private bool IsChinese => Title.Any(c => c > 0x2E7F);
}

/// <summary>
/// One day of the rolling 7-day strip on the today page (design 62): the weekday and the date on a button that opens the calendar on that day, up to
/// <see cref="MaxShown"/> entries, each a button that opens the entry, and "N more" for the rest.
/// </summary>
public sealed class StripDay
{
    public const int MaxShown = 2;

    /// <summary>R5: the hover on "N more" names this many.</summary>
    public const int MaxNamed = 6;

    /// <param name="today">The day it is, with the hour: what is over by now gives its place to what is still to come.</param>
    /// <param name="all">Design 58: every row of the day, waiting ones too, for what the day says about itself.</param>
    /// <param name="openEntry">A press on one entry.</param>
    public StripDay(DateTime date, string weekday, IReadOnlyList<CalendarItemView> items, RelayCommand open, DateTime? today = null,
        IReadOnlyList<CalendarItemView>? all = null, Action<CalendarItemView>? openEntry = null)
    {
        var now = today ?? DateTime.Now;
        var shown = Pick(items, now);
        // R6: the day's word is for an overlap that none of the entries really drawn carries
        var marks = new DayMarks(date, [.. shown, .. (all ?? items).Where(i => !shown.Contains(i))], now, shown.Count);
        Mark = marks.Word;
        MarkIsClash = marks.Hidden;
        DayTip = marks.Tip;
        Date = date.Date;
        Weekday = weekday;
        IsToday = Date == now.Date;
        Count = items.Count;
        EntryCount = items.Count(i => !i.IsDeadline && !i.Waiting);
        Entries = shown.Select(i => StripEntry.Of(i, IsOver(i, now), openEntry)).ToList();
        var rest = InOrder(items.Where(i => !shown.Contains(i))).Select(i => $"{WhenText.InDay(i)}  {i.Title}").ToList();
        if (rest.Count > MaxNamed) rest = [.. rest.Take(MaxNamed), string.Format(Localizer.Get("Clash.More"), rest.Count - MaxNamed)];
        MoreTip = rest.Count > 0 ? string.Join(Environment.NewLine, rest) : null;
        var waiting = (all ?? items).Count(i => i.Waiting);
        FreeText = shown.Count > 0 ? null : waiting > 0 ? string.Format(Localizer.Get("Calendar.Day.Waiting"), waiting) : Mark.Length > 0 ? null : Localizer.Get("Today.Strip.Free");
        OpenCommand = open;
    }

    /// <summary>What a day without entries says in their place: how many things wait for a yes on it, or that nothing is on; null when it has entries.</summary>
    public string? FreeText { get; }

    public bool SaysFree => FreeText is not null;

    /// <summary>The order the entries are drawn in: a whole day first, then by the clock, a deadline without an hour last.</summary>
    private static IReadOnlyList<CalendarItemView> InOrder(IEnumerable<CalendarItemView> items) =>
        items.OrderBy(i => i.Start is not null ? 1 : i.IsDeadline ? 2 : 0).ThenBy(i => i.Start ?? TimeSpan.Zero).ToList();

    /// <summary>R4: it has an end, and that is past. What is going on now, a deadline and a whole day are not over.</summary>
    private static bool IsOver(CalendarItemView item, DateTime now) =>
        !item.IsDeadline && item.Day.Date == now.Date && item.End is { } end && end <= now.TimeOfDay;

    /// <summary>
    /// R4: which of the day's things find room: an exam, then a deadline, then the rest, then a block of the study plan; what is over comes last, the one that
    /// ended last first. Before (12-24), an exam in the afternoon stood behind "+2" while the lecture of the morning, long over, kept its place.
    /// </summary>
    public static IReadOnlyList<CalendarItemView> Pick(IReadOnlyList<CalendarItemView> items, DateTime now)
    {
        var first = InOrder(items).OrderBy(Rank).ThenBy(i => IsOver(i, now) ? -i.End!.Value.Ticks : 0).Take(MaxShown);
        return InOrder(first);

        int Rank(CalendarItemView i) => IsOver(i, now) ? 4 : i.IsDeadline ? 1 : i.Category switch { "exam" => 0, "deadline" => 1, "study" => 3, _ => 2 };
    }

    /// <summary>Design 58: one word at most beside the weekday: 重叠 when no shown entry carries the overlap, or else 较满.</summary>
    public string Mark { get; }

    public bool HasMark => Mark.Length > 0;

    public bool MarkIsClash { get; }

    /// <summary>Design 58: the hover on the day, away from its entries; null when the day has nothing to say.</summary>
    public string? DayTip { get; }

    /// <summary>The calendar entries alone (deadlines not counted): the Today summary's "N entries today".</summary>
    public int EntryCount { get; }

    public DateTime Date { get; }

    public string Weekday { get; }

    public string DayNumber => Date.Day.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public bool IsToday { get; }

    public bool IsOtherDay => !IsToday;

    /// <summary>All calendar items of the day (entries and deadlines), not only the ones shown.</summary>
    public int Count { get; }

    public IReadOnlyList<StripEntry> Entries { get; }

    public bool HasMore => Count > MaxShown;

    public string MoreText => string.Format(Localizer.Get("Today.Strip.More"), Count - MaxShown);

    /// <summary>The entries behind <see cref="MoreText"/>, one line each; null when all are shown.</summary>
    public string? MoreTip { get; }

    /// <summary>Screen-reader name of "N more": with the entries it stands for.</summary>
    public string MoreName => MoreTip is null ? MoreText : MoreText + Environment.NewLine + MoreTip;

    /// <summary>The day has entries to read in its column.</summary>
    public bool IsBusy => Entries.Count > 0;

    /// <summary>R2: a free day beside busy ones is narrower, so the names of the others get the room (<see cref="StripWidths"/>).</summary>
    public bool IsQuiet { get; internal set; }

    public RelayCommand OpenCommand { get; }

    /// <summary>Screen-reader name of the day: "周五 25 日，2 条".</summary>
    public string AccessibleName => string.Format(Localizer.Get("Today.Strip.Day"), Weekday, DayNumber, Count);
}

/// <summary>
/// User, 12-24, and design 62, R1: the seven days keep the width they had together, but a free day is narrower, and the days with entries share the rest, so more of
/// a name fits. With all seven days busy, or none, they are as wide as each other.
/// </summary>
public static class StripWidths
{
    /// <summary>
    /// The number beside the weekday, and under them that nothing is on. At 50, with the weekday under the number, a week that ends in a free day looked as if it
    /// ended the day before (user, 12-24).
    /// </summary>
    public const double Narrow = 80;

    /// <summary>A name needs no more than this; what is left over goes back to the free days.</summary>
    public const double Widest = 220;

    /// <summary>In whole pixels; what is left over goes to the last day with entries.</summary>
    public static IReadOnlyList<double> Of(double width, IReadOnlyList<bool> busy)
    {
        if (busy.Count == 0) return [];
        var full = busy.Count(b => b);
        var equal = width / busy.Count;
        double wide = equal, narrow = equal;
        if (full > 0 && full < busy.Count && equal > Narrow)
        {
            wide = Math.Floor(Math.Min(Math.Max(Widest, equal), (width - (busy.Count - full) * Narrow) / full));
            narrow = Math.Floor((width - full * wide) / (busy.Count - full));
        }

        var widths = busy.Select(b => Math.Floor(b ? wide : narrow)).ToList();
        widths[full > 0 ? busy.ToList().LastIndexOf(true) : busy.Count - 1] += width - widths.Sum();
        return widths;
    }
}

/// <summary>
/// One thing waiting for a decision, as the inbox and the today page show it. A data source
/// may describe one proposal as several rows (one per place it would be written to); rows
/// that share a reference are one entry here, so there is one card and one decision.
/// </summary>
public sealed partial class InboxEntry
{
    public InboxEntry(IReadOnlyList<CardItem> rows)
    {
        Rows = rows;
        Head = rows[0];

        Title = string.IsNullOrWhiteSpace(Head.Heading) ? Head.Title : Head.Heading!;
        Time = rows.Select(r => r.EventTime).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))
               // a plain row (no heading) keeps its time in the "when" line
               ?? (string.IsNullOrWhiteSpace(Head.Heading) ? Head.When : string.Empty);
        Place = rows.Select(r => r.Place).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) ?? string.Empty;
        LinkHost = rows.Select(r => r.LinkHost).FirstOrDefault(h => !string.IsNullOrWhiteSpace(h)) ?? string.Empty;
        LinkNote = rows.Select(r => r.LinkNote).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? string.Empty;
        // a study plan has days, not a time and a place: its card says them in its own line
        if (Head.Plan is not null)
        {
            Time = string.Empty;
            Place = string.Empty;
        }

        // a card from the school portal: the bridge leaves the time empty and the UI writes it from
        // the facts, so a language switch rewords it
        if (Head.Portal is { } portal)
        {
            Time = PortalWhen(portal);
            Place = string.Empty;
            OldTime = PortalOldWhen(portal);
        }

        // a mail card (design 11): its subject as the title, the time and place from what the proposal holds now
        if (Head.Mail is { } mail)
        {
            Title = MailTitle(mail);
            Time = MailTime(mail);
            OldTime = MailOldTime(mail);
            Place = mail.Place ?? string.Empty;
        }

        var details = new List<string>();
        if (string.IsNullOrWhiteSpace(Head.Heading))
        {
            if (Head.HasSource) details.Add(Head.Source!);
            if (Head.HasSourceFile) details.Add(Head.SourceFile!);
        }
        else
        {
            // each row is one line that would really be written; the first row carries the check result
            details.AddRange(rows.Select(r => r.Title).Where(t => !string.IsNullOrWhiteSpace(t)));
            if (Head.HasSourceFile) details.Add(Head.SourceFile!);
        }

        Details = details;
    }

    public IReadOnlyList<CardItem> Rows { get; }

    /// <summary>The row decisions are made on (it carries the reference and the command).</summary>
    public CardItem Head { get; }

    public string Title { get; }

    public string Time { get; }

    public bool HasTime => !string.IsNullOrWhiteSpace(Time);

    public string Place { get; }

    public bool HasPlace => !string.IsNullOrWhiteSpace(Place);

    /// <summary>Design 26, section 4: "链接：abc-uni.webex.com" under the place; the card cannot open it.</summary>
    public string LinkHost { get; }

    public string LinkLine => LinkHost.Length == 0 ? string.Empty : string.Format(Localizer.Get("Link.Card.Host"), LinkHost);

    public bool HasLinkLine => LinkHost.Length > 0;

    /// <summary>Design 26, section 4: the link is in the original notice, the notice has several, or it came from a picture.</summary>
    public string LinkNote { get; }

    public bool HasLinkNote => LinkNote.Length > 0;

    /// <summary>An event with a time but no stated place: say so instead of leaving a gap (the portal never states one; a change says only what changes, 12-24).</summary>
    public bool PlaceMissing => HasTime && !HasPlace && !IsPortal && string.IsNullOrWhiteSpace(Head.Was)
                                && (Head.Mail is null || Head.Mail.Category is MailCategory.Exam or MailCategory.Event);

    public bool HasTimeOrPlace => HasTime || HasPlace || HasOldTime || HasLinkLine || HasLinkNote;

    public string? Tag => Head.Mail is { } mail ? MailTag(mail) : Head.Tag;

    public bool HasTag => !string.IsNullOrWhiteSpace(Tag);

    public IReadOnlyList<string> Details { get; }

    public bool HasDetails => Details.Count > 0;

    public RelayCommand? Command => Head.Command;

    /// <summary>Whether the source can correct this item before it is confirmed.</summary>
    public bool CanRevise { get; set; }

    // ---------- a study plan draft: the plan card ----------

    public bool IsPlan => Head.Plan is not null;

    /// <summary>The heading on the card: a plan counts only the blocks still chosen.</summary>
    public string DisplayTitle => IsPlan ? PlanTitle : Title;

    public bool IsNotPlan => Head.Plan is null;

    /// <summary>"8 个时间段 · 共 11.5 小时" (the blocks still chosen: the source keeps that choice).</summary>
    public string PlanTitle => Head.Plan is { } plan ? StudyPlanText.InboxTitle(plan) : string.Empty;

    /// <summary>"11/30 – 12/5 · 都排在截止日期之前", or how many tasks did not fit.</summary>
    public string PlanFacts => Head.Plan is { } plan ? StudyPlanText.InboxFacts(plan) : string.Empty;

    public bool PlanIsShort => Head.Plan is { Unplaced.Count: > 0 };

    public bool PlanIsClear => Head.Plan is { Unplaced.Count: 0 };

    public PlanThumb? PlanThumb => Head.Plan is { } plan ? PlanThumb.From(plan, onGrey: false) : null;

    // ---------- a card from the school portal (plan section 十.3) ----------

    /// <summary>What the portal card draws; null on every other entry.</summary>
    public PortalCardInfo? Portal => Head.Portal;

    public bool IsPortal => Head.Portal is not null;

    /// <summary>The grey chip after the tag: 时间变了 / 课件 / 门户上不见了 (a new deadline has none).</summary>
    public string? KindChip => Head.Mail is { } mail ? MailCategoryText(mail.Category) : Head.Portal?.Kind switch
    {
        // which way it moved: 提前了 / 推迟了; the same day with another time is still 时间变了
        PortalCardKind.TimeChanged => Localizer.Get(Moved(Head.Portal) switch
        {
            < 0 => "Portal.Kind.Earlier",
            > 0 => "Portal.Kind.Later",
            _ => "Portal.Kind.Changed",
        }),
        PortalCardKind.Mismatch => Localizer.Get("Portal.Kind.Mismatch"),
        PortalCardKind.File => Localizer.Get("Portal.Kind.File"),
        PortalCardKind.Gone => Localizer.Get("Portal.Kind.Gone"),
        _ => null,
    };

    public bool HasKindChip => KindChip is not null;

    /// <summary>The kind chip is amber for 时间变了 (red instead when it is <see cref="KindIsUrgent"/>).</summary>
    public bool KindIsWarn => (Head.Portal?.Kind == PortalCardKind.TimeChanged && !KindIsUrgent) || Head.Portal?.Kind == PortalCardKind.Mismatch;

    /// <summary>Moved earlier, to a day within the next 7: the chip is red (01 section 5).</summary>
    public bool KindIsUrgent => Head.Portal is { Kind: PortalCardKind.TimeChanged, Due: { } due } portal
                                && Moved(portal) < 0 && due.Date <= DateTime.Today.AddDays(7);

    /// <summary>Negative when the new date is earlier than the old one, positive when later, 0 otherwise.</summary>
    private static int Moved(PortalCardInfo portal) =>
        portal is { Due: { } due, OldDue: { } old } ? due.Date.CompareTo(old.Date) : 0;

    /// <summary>The course code chip after the title ("ABC101").</summary>
    public string? Course => Head.Portal?.Course;

    public bool HasCourse => !string.IsNullOrWhiteSpace(Course);

    /// <summary>Time-changed cards: the old date (and a calendar entry's old start), drawn struck through before the new one.</summary>
    public string? OldTime { get; }

    public bool HasOldTime => !string.IsNullOrWhiteSpace(OldTime);

    /// <summary>"任务里只记日期": the card shows the portal's time of day, but a task stores the date only.</summary>
    public string? TimeNote =>
        Head.Portal is { } portal && !IsPortalEvent(portal) &&
        (portal.Kind is PortalCardKind.NewDeadline or PortalCardKind.TimeChanged) &&
        !string.IsNullOrWhiteSpace(portal.DueTime) && portal.Due is not null
            ? Localizer.Get("Portal.DateOnly")
            : null;

    public bool HasTimeNote => TimeNote is not null;

    /// <summary>The submission chip: 还没提交 / 已提交; null when the portal did not say.</summary>
    public string? StatusText => Head.Portal?.Submission switch
    {
        PortalSubmission.NotSubmitted => Localizer.Get("Portal.Status.NotSubmitted"),
        PortalSubmission.Submitted => Localizer.Get("Portal.Status.Submitted"),
        _ => null,
    };

    public bool IsSubmitted => Head.Portal?.Submission == PortalSubmission.Submitted;

    public bool HasStatus => StatusText is not null;

    /// <summary>
    /// The caption under a portal card: what confirming does ("作业 · 确认后加进任务"), the file line, the
    /// gone line, or, when the card cannot be confirmed now, why.
    /// </summary>
    public string? PortalLine => Head.Portal is { } portal ? PortalCaption(portal) : null;

    public bool HasPortalLine => PortalLine is not null;

    /// <summary>The time strip or the submission chip is there (the details dialog's fact row).</summary>
    public bool HasFacts => HasTimeOrPlace || HasStatus;

    /// <summary>The list's row under the title: the time strip, the submission chip and the portal's line.</summary>
    public bool HasFactRow => IsNotPlan && (HasFacts || HasPortalLine || HasMailEffect);

    /// <summary>The portal card's buttons say what they do (design 03, 5.1); the shared confirm label on every other row.</summary>
    public string PrimaryLabel => IsNotice ? Localizer.Get("Mail.Notice.Seen") : TakesOff ? Localizer.Get("Mail.Change.TakeOff") : Localizer.Get(Head.Portal?.Kind switch
    {
        PortalCardKind.File => "Portal.Button.Download",
        PortalCardKind.Gone => "Portal.Button.Archive",
        PortalCardKind.TimeChanged => "Portal.Button.Retime",
        PortalCardKind.Mismatch => "Portal.Button.UsePortal",
        PortalCardKind.Submitted => "Portal.Button.Done",
        PortalCardKind.NewDeadline or PortalCardKind.NewEvent => "Portal.Button.Add",
        _ => "Dialog.Confirm",
    });

    /// <summary>不加入 / 保持原时间 / 保持我的 / 不下载 / 保留 on a portal card; the shared ignore label elsewhere.</summary>
    public string SecondaryLabel => TakesOff ? Localizer.Get("Mail.Notice.Seen") : Localizer.Get(Head.Portal?.Kind switch
    {
        PortalCardKind.Gone => "Portal.Button.Keep",
        PortalCardKind.TimeChanged => "Portal.Button.KeepTime",
        PortalCardKind.Mismatch => "Portal.Button.KeepMine",
        PortalCardKind.Submitted => "Portal.Button.NotDone",
        PortalCardKind.File => "Portal.Button.NoDownload",
        PortalCardKind.NewDeadline or PortalCardKind.NewEvent => "Portal.Button.Skip",
        // design 02, R34: a study plan is given up, not "ignored"
        _ => Head.Plan is not null ? "Plan.Discard" : "Dialog.Ignore",
    });

    /// <summary>The second button's pointer-rest note on a portal card: what setting it aside means.</summary>
    public string? SecondaryTip => Head.Portal is null ? null
        : Localizer.Get(Head.Portal.Kind switch
        {
            PortalCardKind.Gone => "Portal.Tip.Keep",
            PortalCardKind.Submitted => "Portal.Tip.NotDone",
            _ => "Portal.Tip.SetAside",
        });

    /// <summary>Why the card is back, or what the task says now (design 03, 5.1); null when there is nothing to add.</summary>
    public string? PortalNote => Head.Portal is { } portal ? NoteOf(portal) : null;

    public bool HasPortalNote => PortalNote is not null;

    /// <summary>False when the dry run says confirming would fail: the primary button is disabled (UI-20).</summary>
    public bool CanConfirm => IsNotice || Head.Mail?.Change is not { Asks: true } && (Head.Portal?.CanConfirm ?? Head.Mail?.CanConfirm ?? true);

    /// <summary>
    /// A mail's card that only tells something (an invitation called off): 「知道了」 is its one button, and nothing is written
    /// (the coordinator's list 1113, 4: before, confirming it added a task without a date).
    /// </summary>
    public bool IsNotice => Head.Mail?.TellsOnly == true;

    /// <summary>忽略 and its portal words: not on a card that is only a notice.</summary>
    public bool HasSecondary => !IsNotice;

    /// <summary>The same in the short list of the first page, where a study plan has none either.</summary>
    public bool ShortHasSecondary => !IsNotice && IsNotPlan;

    /// <summary>A portal card that cannot be confirmed now: its line says why, in amber.</summary>
    public bool IsBlocked => (IsPortal || IsMail) && !CanConfirm;

    /// <summary>
    /// Nothing runs on this card: while "下载并收录" runs, both buttons are off. The shell builds the entries
    /// again when a download starts or ends, so this is read fresh each time.
    /// </summary>
    public bool CanDecide => Download is not { IsRunning: true } && !IsConfirming;

    /// <summary>The filled button works: the card can be confirmed and nothing runs on it.</summary>
    public bool PrimaryEnabled => CanConfirm && CanDecide;

    /// <summary>A file card whose download runs: its stage line and bar show.</summary>
    public bool IsDownloading => Download is { IsRunning: true };

    /// <summary>A download on this card ended without success: its sentence (and maybe one button) shows under it.</summary>
    public bool HasDownloadFailure => Download is { IsRunning: false, HasFailure: true };

    /// <summary>
    /// 确认 was pressed on this card and the write still runs: both buttons are off and the card says
    /// "正在处理…" until it ends. Set by the shell when it builds the entries.
    /// </summary>
    public bool IsConfirming { get; set; }

    /// <summary>A portal card hides the renderer lines in the list; the details dialog still shows what would be written.</summary>
    public bool ShowDetailsInList => !IsPortal && !IsMail;

    /// <summary>The renderer lines under the card in the list (never on a portal card).</summary>
    public bool ShowDetails => HasDetails && ShowDetailsInList;

    /// <summary>"学校门户 · 今天 14:05 读取 · 5 条" above the first card of a read; set by the shell when it groups the inbox.</summary>
    public string? BatchHeader { get; set; }

    public bool HasBatchHeader => !string.IsNullOrEmpty(BatchHeader);

    /// <summary>A running "下载并收录" on this card; the shell keeps one per reference, so a regroup keeps it.</summary>
    public PortalDownloadView? Download { get; set; }

    /// <summary>A calendar entry rather than a task: a new event, or a time change that carries an end time.</summary>
    internal static bool IsPortalEvent(PortalCardInfo portal) =>
        portal.Kind == PortalCardKind.NewEvent ||
        (portal.Kind == PortalCardKind.TimeChanged && !string.IsNullOrWhiteSpace(portal.EndTime));

    /// <summary>"12月4日 周五" / "Fri 4 Dec": the one date format (design 12, F16).</summary>
    private static string PortalDay(DateTime date) => WhenText.Date(date);

    /// <summary>
    /// The fact bar's time: "12/4 周五 23:59 截止" for a deadline, "12/4 周五 15:00–17:00" for an event,
    /// the date alone when the portal gave no time; empty for a file or a gone item.
    /// </summary>
    private static string PortalWhen(PortalCardInfo portal)
    {
        if (portal.Kind is PortalCardKind.File or PortalCardKind.Gone || portal.Due is not { } due) return string.Empty;

        var day = PortalDay(due);
        if (IsPortalEvent(portal))
        {
            var range = string.IsNullOrWhiteSpace(portal.EndTime)
                ? portal.DueTime ?? string.Empty
                : $"{portal.DueTime}–{portal.EndTime}";
            return string.IsNullOrWhiteSpace(range) ? day : $"{day} {range}";
        }

        var when = string.IsNullOrWhiteSpace(portal.DueTime) ? day : $"{day} {portal.DueTime}";
        return string.Format(Localizer.Get("Portal.Due"), when);
    }

    private static string? PortalOldWhen(PortalCardInfo portal)
    {
        if (portal.Kind != PortalCardKind.TimeChanged || portal.OldDue is not { } old) return null;
        var day = PortalDay(old);
        return string.IsNullOrWhiteSpace(portal.OldTime) ? day : $"{day} {portal.OldTime}";
    }

    private static string PortalCaption(PortalCardInfo portal)
    {
        if (!portal.CanConfirm) return Localizer.Get("Portal.Card.Blocked");

        return portal.Kind switch
        {
            PortalCardKind.Mismatch => string.Format(Localizer.Get("Portal.Line.Mismatch"),
                When(portal.Due, portal.DueTime), When(portal.OldDue, portal.OldTime)),
            PortalCardKind.File => Localizer.Get("Portal.Line.File"),
            PortalCardKind.Gone => Localizer.Get("Portal.Line.Gone"),
            PortalCardKind.Submitted => Localizer.Get("Portal.Line.Submitted"),
            PortalCardKind.TimeChanged => Localizer.Get(IsPortalEvent(portal) ? "Portal.Line.Moved" : "Portal.Line.Changed"),
            PortalCardKind.NewEvent => string.Format(Localizer.Get("Portal.Line.Event"), ActivityWord(portal.Activity)),
            _ => string.Format(
                Localizer.Get(string.IsNullOrWhiteSpace(portal.DueTime) ? "Portal.Line.NoTime" : "Portal.Line.New"),
                ActivityWord(portal.Activity)),
        };
    }

    private static string? NoteOf(PortalCardInfo portal)
    {
        var mine = portal.MineDue is { } day ? string.Format(Localizer.Get("Portal.Line.Mine"), When(day, portal.MineTime)) : null;
        var note = portal.Note switch
        {
            PortalCardNote.DeclinedBefore or PortalCardNote.ExpiredBefore or PortalCardNote.RemovedBefore =>
                string.Format(Localizer.Get("Portal.Note." + portal.Note), When(portal.OldDue, portal.OldTime), When(portal.Due, portal.DueTime)),
            PortalCardNote.NewWhenPutBack => string.Format(Localizer.Get("Portal.Note.NewWhenPutBack"), When(portal.Due, portal.DueTime)),
            PortalCardNote.KeptTimeBefore or PortalCardNote.ChangedAgain or PortalCardNote.BackOnPortal => Localizer.Get("Portal.Note." + portal.Note),
            _ => null,
        };
        return note is null ? mine : mine is null ? note : note + " " + mine;
    }

    /// <summary>"12/9 周三 23:59", or the day alone.</summary>
    private static string When(DateTime? day, string? time)
    {
        if (day is not { } d) return string.Empty;
        var text = Localizer.Current == Localizer.Malay ? WhenText.Date(d) : $"{d.Month}/{d.Day} {StudyPlanText.Weekday(d)}";
        return string.IsNullOrWhiteSpace(time) ? text : $"{text} {time}";
    }

    /// <summary>作业 / 测验 / 上课, or 截止 when the portal did not say what it is.</summary>
    private static string ActivityWord(string? activity) => Localizer.Get(activity switch
    {
        "assignment" => "Portal.Activity.Assignment",
        "test" => "Portal.Activity.Test",
        "class" => "Portal.Activity.Class",
        _ => "Portal.Activity.Other",
    });

    /// <summary>Consecutive rows with the same non-empty reference are one entry.</summary>
    public static IReadOnlyList<InboxEntry> Group(IEnumerable<CardItem> rows)
    {
        var entries = new List<InboxEntry>();
        List<CardItem>? current = null;

        foreach (var row in rows)
        {
            if (current is not null && !string.IsNullOrEmpty(row.Ref) && row.Ref == current[0].Ref)
            {
                current.Add(row);
                continue;
            }

            if (current is not null) entries.Add(new InboxEntry(current));
            current = [row];
        }

        if (current is not null) entries.Add(new InboxEntry(current));
        return entries;
    }
}

/// <summary>
/// "下载并收录" on a file card while it runs (F6): one stage line and a fraction for the bar; the card's
/// buttons are disabled meanwhile. The shell keeps one per card reference and feeds it the progress.
/// </summary>
public sealed class PortalDownloadView : ObservableObject
{
    private bool _isRunning;
    private string _stageText = string.Empty;
    private double _fraction = double.NaN;
    private string? _failure;
    private PortalDownloadAction _action;
    private CancellationTokenSource? _cts;

    public bool IsRunning
    {
        get => _isRunning;
        private set => Set(ref _isRunning, value);
    }

    /// <summary>Cancels the running download (its 「取消」); the card then says it was cancelled.</summary>
    public CancellationToken Token => _cts?.Token ?? CancellationToken.None;

    /// <summary>The one sentence under the card after a download that did not succeed; null otherwise.</summary>
    public string? Failure
    {
        get => _failure;
        private set
        {
            if (!Set(ref _failure, value)) return;
            OnPropertyChanged(nameof(HasFailure));
            OnPropertyChanged(nameof(HasAction));
            OnPropertyChanged(nameof(ActionLabel));
        }
    }

    public bool HasFailure => _failure is not null;

    /// <summary>The one button that goes with the sentence: 重新登录, 再试一次, or none.</summary>
    public PortalDownloadAction Action => _action;

    public bool HasAction => HasFailure && _action != PortalDownloadAction.None;

    public string ActionLabel => _action switch
    {
        PortalDownloadAction.SignIn => Localizer.Get("Portal.SignInAgain"),
        PortalDownloadAction.Retry => Localizer.Get("Portal.Retry"),
        _ => string.Empty,
    };

    public void Cancel()
    {
        try
        {
            _cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // already over
        }
    }

    /// <summary>The sentence and its button for a download that ended without success.</summary>
    public void Fail(string sentence, PortalDownloadAction action)
    {
        _action = action;
        Failure = sentence;
        OnPropertyChanged(nameof(Action));
    }

    /// <summary>The sentence goes (a new attempt, or the student signed in again).</summary>
    public void ClearFailure()
    {
        _action = PortalDownloadAction.None;
        Failure = null;
        OnPropertyChanged(nameof(Action));
    }

    /// <summary>"正在下载…（1.2 MB）", "正在读取第 3/12 页", "正在收进知识库".</summary>
    public string StageText
    {
        get => _stageText;
        private set => Set(ref _stageText, value);
    }

    /// <summary>0..1; NaN while the size is unknown.</summary>
    public double Fraction
    {
        get => _fraction;
        private set
        {
            // NaN never equals itself, so compare by hand: a repeated NaN is no change
            if (double.IsNaN(value) && double.IsNaN(_fraction)) return;
            if (!Set(ref _fraction, value)) return;
            OnPropertyChanged(nameof(HasFraction));
            OnPropertyChanged(nameof(BarWidth));
        }
    }

    public bool HasFraction => !double.IsNaN(_fraction);

    /// <summary>The filled part of the card's 150-wide bar; empty while the size is unknown.</summary>
    public double BarWidth => HasFraction ? PortalViewModel.BarWidth * _fraction : 0;

    public void Start()
    {
        ClearFailure();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        IsRunning = true;
        Report(new PortalDownloadProgress(PortalDownloadStage.Downloading, 0, null, 0, 0));
    }

    /// <summary>Another file is being downloaded; this one starts when it is done.</summary>
    public void ShowQueued() => StageText = Localizer.Get("Portal.Download.Queued");

    public void Report(PortalDownloadProgress progress)
    {
        switch (progress.Stage)
        {
            case PortalDownloadStage.Downloading:
                // "3.2 MB / 12.0 MB" when the portal said the size; only what came so far when it did not
                StageText = progress.TotalBytes is long size && size > 0
                    ? string.Format(Localizer.Get("Portal.Download.GettingOf"), SizeText(progress.Bytes), SizeText(size))
                    : string.Format(Localizer.Get("Portal.Download.Getting"), SizeText(progress.Bytes));
                Fraction = progress.TotalBytes is long total && total > 0
                    ? Math.Clamp((double)progress.Bytes / total, 0, 1)
                    : double.NaN;
                break;
            case PortalDownloadStage.Reading:
                StageText = string.Format(Localizer.Get("Portal.Download.Reading"), progress.Page, progress.Pages);
                Fraction = progress.Pages > 0 ? Math.Clamp((double)progress.Page / progress.Pages, 0, 1) : double.NaN;
                break;
            default:
                StageText = Localizer.Get("Portal.Download.Adding");
                Fraction = double.NaN;
                break;
        }
    }

    public void Stop()
    {
        IsRunning = false;
        StageText = string.Empty;
        Fraction = double.NaN;
    }

    /// <summary>"820 KB", "1.2 MB".</summary>
    private static string SizeText(long bytes) =>
        bytes < 1024 * 1024
            ? Math.Max(1, (bytes + 1023) / 1024).ToString(System.Globalization.CultureInfo.InvariantCulture) + " KB"
            : (bytes / (1024.0 * 1024.0)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
}

/// <summary>Where an answer about a study plan leads: the waiting draft, a fresh try, or nowhere.</summary>
public enum ChatPlanLink
{
    None,
    Open,
    Start,
    Offer,
    Calendar,
}

public enum ChatRole
{
    User,
    Assistant,
    Status,
}

/// <summary>
/// One line in the assistant panel. The assistant's line starts as "thinking…" and is
/// replaced in place when the answer arrives, so the list never jumps.
/// </summary>
public sealed partial class ChatMessage : ObservableObject
{
    private string _text;
    private bool _isPending;
    private string? _note;
    private readonly DateTime _at;

    /// <param name="at">Design 32: when a saved message was said; now for a new one.</param>
    public ChatMessage(ChatRole role, string text, bool isPending = false, DateTime? at = null)
    {
        Role = role;
        _text = text;
        _isPending = isPending;
        _at = at ?? DateTime.Now;
    }

    public ChatRole Role { get; }

    public bool IsUser => Role == ChatRole.User;

    public bool IsAssistant => Role == ChatRole.Assistant;

    public bool IsStatus => Role == ChatRole.Status;

    public string Time => TimeText(_at);

    public string Text
    {
        get => _text;
        set => Set(ref _text, value);
    }

    /// <summary>True while the answer has not arrived yet.</summary>
    public bool IsPending
    {
        get => _isPending;
        set => Set(ref _isPending, value);
    }

    /// <summary>
    /// What goes with an answer but is not part of it (the local model answered because the cloud
    /// could not; unconfirmed material looks relevant). Shown as a label above the answer.
    /// </summary>
    public string? Note
    {
        get => _note;
        set
        {
            if (Set(ref _note, value)) OnPropertyChanged(nameof(HasNote));
        }
    }

    public bool HasNote => !string.IsNullOrWhiteSpace(_note);

    private PlanThumb? _plan;

    /// <summary>The small week under an answer that drafted a study plan, with "view plan" beside it.</summary>
    public PlanThumb? Plan
    {
        get => _plan;
        set
        {
            if (Set(ref _plan, value)) OnPropertyChanged(nameof(HasPlan));
        }
    }

    public bool HasPlan => _plan is not null;

    private ChatPlanLink _planLink;

    /// <summary>The draft this answer is about (its small week follows that draft), or null.</summary>
    public string? PlanReference { get; set; }

    /// <summary>What "view plan" under the answer does.</summary>
    public ChatPlanLink PlanLink
    {
        get => _planLink;
        set
        {
            if (!Set(ref _planLink, value)) return;
            OnPropertyChanged(nameof(HasPlanOpen));
            OnPropertyChanged(nameof(HasPlanStart));
            OnPropertyChanged(nameof(HasPlanOffer));
            OnPropertyChanged(nameof(HasPlanCalendar));
            OnPropertyChanged(nameof(HasPlanPart));
        }
    }

    /// <summary>"View plan" opens the waiting draft.</summary>
    public bool HasPlanOpen => _planLink == ChatPlanLink.Open;

    /// <summary>Nothing was staged (nothing fitted): "view plan" tries again and shows why.</summary>
    public bool HasPlanStart => _planLink == ChatPlanLink.Start;

    /// <summary>A view or cancel found no draft: 「排学习计划」.</summary>
    public bool HasPlanOffer => _planLink == ChatPlanLink.Offer;

    /// <summary>Every task already has its study time: 「去日历」, on the day of <see cref="PlanNext"/>.</summary>
    public bool HasPlanCalendar => _planLink == ChatPlanLink.Calendar;

    /// <summary>The next study entry still to come (for 「去日历」).</summary>
    public DateTime? PlanNext { get; set; }

    public bool HasPlanPart => HasPlan || _planLink != ChatPlanLink.None;

    // ---------- who answered, and the wait (design 04, T5, W4, W9) ----------

    private string _stamp = string.Empty;
    private string _waitText = string.Empty;
    private bool _canUseLocal;
    private bool _switching;

    /// <summary>"Ollama · qwen2.5:3b" under the answer; empty: no stamp.</summary>
    public string Stamp
    {
        get => _stamp;
        set
        {
            if (!Set(ref _stamp, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasStamp));
        }
    }

    public bool HasStamp => _stamp.Length > 0;

    /// <summary>
    /// Design 31, R12 (ruling 2 in section 11): what the cards this answer staged overlap, one line under the answer in the cards'
    /// amber; not part of the answer. Null: nothing overlaps. When a card under this answer says it in its own lines, the line is
    /// kept but not drawn (<see cref="ShowsClashLine"/>).
    /// </summary>
    public string? ClashLine
    {
        get => _clashLine;
        set
        {
            if (!Set(ref _clashLine, string.IsNullOrWhiteSpace(value) ? null : value.Trim())) return;
            OnPropertyChanged(nameof(HasClashLine));
            OnPropertyChanged(nameof(ShowsClashLine));
        }
    }

    private string? _clashLine;

    public bool HasClashLine => _clashLine is not null;

    private bool _clashOnCards;

    /// <summary>
    /// [C19] Design 31, step 5 and ruling 2 in section 11: a card drawn under this answer says the overlap in its lines, so the same
    /// sentence is not said again under the answer. Once set it stays: the card's lines follow To confirm (R9), the answer does not.
    /// </summary>
    public bool ClashOnCards
    {
        get => _clashOnCards;
        set
        {
            if (!Set(ref _clashOnCards, value)) return;
            OnPropertyChanged(nameof(ShowsClashLine));
        }
    }

    /// <summary>[C19] One of this answer's proposals past the five cards (T17) overlaps: no card here says it, so the line stays.</summary>
    public bool ClashBeyondCards { get; set; }

    /// <summary>[C19] The line under the answer: there is one and no card of this answer says it.</summary>
    public bool ShowsClashLine => _clashLine is not null && !_clashOnCards;

    /// <summary>
    /// [C12] Design 22, 4.1: the cards of this answer, one for each proposal it put under To confirm (at most five), drawn and redrawn
    /// by the shell from the proposals' ids (design 40, 3-3); then T17 for the rest.
    /// </summary>
    public System.Collections.ObjectModel.ObservableCollection<ChatCardViewModel> Cards { get; } = [];

    public bool HasCards => Cards.Count > 0;

    private int _moreCards;

    /// <summary>[C12] T17: how many more this answer put under To confirm than it shows as cards.</summary>
    public int MoreCards => _moreCards;

    public bool HasMoreCards => _moreCards > 0;

    public string MoreCardsText => _moreCards > 0
        ? string.Format(CogniCustos.Ui.Localization.Localizer.Get(_moreCards == 1 ? "Chat.Card.More.One" : "Chat.Card.More"), _moreCards)
        : string.Empty;

    /// <summary>[C12] The cards of this answer and how many more it put under To confirm (T17).</summary>
    public void SetCards(IEnumerable<ChatCardViewModel> cards, int more)
    {
        Cards.Clear();
        foreach (var card in cards) Cards.Add(card);
        _moreCards = Math.Max(0, more);
        OnPropertyChanged(nameof(HasCards));
        OnPropertyChanged(nameof(MoreCards));
        OnPropertyChanged(nameof(HasMoreCards));
        OnPropertyChanged(nameof(MoreCardsText));
    }

    /// <summary>The line of <see cref="Note"/> that says the cards are not written yet.</summary>
    public string? WaitingNote { get; set; }

    /// <summary>12-24: every card is decided, and the note above them still said that nothing was written.</summary>
    public void DropWaitingNote()
    {
        if (WaitingNote?.Trim() is not { } line || HasMoreCards || Cards.Count == 0 || Cards.Any(c => c.IsWaiting)) return;
        WaitingNote = null;
        Note = Note is { } note && note.Split('\n').Where(l => l.Trim() != line).ToList() is { Count: > 0 } left ? string.Join("\n", left) : null;
    }

    /// <summary>[C12] A language switch words the T17 line again (the cards themselves are drawn again by the shell).</summary>
    public void RewordCards() => OnPropertyChanged(nameof(MoreCardsText));

    /// <summary>The structured stamp, kept so a language switch can reword it.</summary>
    public AnswerStamp? StampInfo { get; set; }

    /// <summary>How the request was sorted (design 05); the line under the answer is made from it and the stamp.</summary>
    public AnswerRoute? RouteInfo { get; set; }

    /// <summary>Design 05, F23: the guide topics a how-to answer came from (at most 2), each opening the help panel at it.</summary>
    public System.Collections.ObjectModel.ObservableCollection<GuideChip> GuideChips { get; } = [];

    public bool HasGuideChips => GuideChips.Count > 0;

    /// <summary>User test 12-06 (#19): the answer's buttons ("按我说的 12/11", "按原文 11/26").</summary>
    public System.Collections.ObjectModel.ObservableCollection<ReplyChoice> Choices { get; } = [];

    public bool HasChoices => Choices.Count > 0;

    private ReplyChip? _chip;
    private System.Windows.Input.ICommand? _chipCommand;

    /// <summary>[C09] Design 22, R20: the small chip under the answer (date and start); null: none.</summary>
    public string? ChipLabel => _chip?.Label;

    public System.Windows.Input.ICommand? ChipCommand => _chipCommand;

    public bool HasChip => _chip is not null;

    /// <summary>[C09] Pressing the chip takes it away (one press) and hands it to <paramref name="press"/>.</summary>
    public void SetChip(ReplyChip? chip, Action<ReplyChip> press)
    {
        _chip = chip;
        _chipCommand = chip is null ? null : new CogniCustos.Ui.Mvvm.RelayCommand(() =>
        {
            var pressed = _chip;
            _chip = null;
            _chipCommand = null;
            OnPropertyChanged(nameof(HasChip));
            OnPropertyChanged(nameof(ChipLabel));
            OnPropertyChanged(nameof(ChipCommand));
            if (pressed is not null) press(pressed);
        });
        OnPropertyChanged(nameof(HasChip));
        OnPropertyChanged(nameof(ChipLabel));
        OnPropertyChanged(nameof(ChipCommand));
    }

    public void SetChoices(IReadOnlyList<string>? labels, Action<string> send) =>
        SetChoices((labels ?? []).Select(label => (label, (string?)null)).ToList(), (label, _) => send(label));

    /// <summary>Pressing one sends its label and its id and takes the buttons away (the question is answered).</summary>
    public void SetChoices(IReadOnlyList<(string Label, string? Id)> choices, Action<string, string?> send)
    {
        Choices.Clear();
        foreach (var (label, id) in choices)
        {
            Choices.Add(new ReplyChoice(label, new CogniCustos.Ui.Mvvm.RelayCommand(() =>
            {
                Choices.Clear();
                OnPropertyChanged(nameof(HasChoices));
                send(label, id);
            })));
        }

        OnPropertyChanged(nameof(HasChoices));
    }

    private string? _translateTo;
    private bool _translating;
    private bool _translateFailed;
    private Func<Task<AnswerTranslation?>>? _translate;

    // S11: the answer as it came, and its translation once there is one; the button swaps them, the model is asked once
    private AnswerTranslation? _original;
    private AnswerTranslation? _translated;
    private bool _showsTranslation;

    /// <summary>Design 23, R19: "zh" or "en" when the answer offers a translation; null when it does not.</summary>
    public string? TranslateTo
    {
        get => _translateTo;
        private set
        {
            if (!Set(ref _translateTo, value)) return;
            OnPropertyChanged(nameof(CanTranslate));
            OnPropertyChanged(nameof(TranslateToChinese));
            OnPropertyChanged(nameof(TranslateToEnglish));
        }
    }

    public bool CanTranslate => _translateTo is not null;
    public bool TranslateToChinese => _translateTo == "zh" && !_showsTranslation;
    public bool TranslateToEnglish => _translateTo == "en" && !_showsTranslation;

    /// <summary>S11: the translation is shown, and the button reads 「看原文」.</summary>
    public bool ShowsTranslation
    {
        get => _showsTranslation;
        private set
        {
            if (!Set(ref _showsTranslation, value)) return;
            OnPropertyChanged(nameof(TranslateToChinese));
            OnPropertyChanged(nameof(TranslateToEnglish));
        }
    }

    public CogniCustos.Ui.Mvvm.RelayCommand? ShowOriginalCommand { get; private set; }

    /// <summary>The button is grey and "正在翻译…" shows while it runs.</summary>
    public bool IsTranslating
    {
        get => _translating;
        private set
        {
            if (Set(ref _translating, value)) OnPropertyChanged(nameof(CanPressTranslate));
        }
    }

    public bool CanPressTranslate => !_translating;

    /// <summary>"翻译没有成功，原文还在。": the answer is unchanged and the button stays.</summary>
    public bool TranslateFailed
    {
        get => _translateFailed;
        private set => Set(ref _translateFailed, value);
    }

    public CogniCustos.Ui.Mvvm.RelayCommand? TranslateCommand { get; private set; }

    /// <summary>Offer the translation; the call gives the translated text and the note (T5), or null when it failed.</summary>
    public void SetTranslate(string? to, Func<Task<AnswerTranslation?>>? translate)
    {
        _translate = translate;
        TranslateCommand = new CogniCustos.Ui.Mvvm.RelayCommand(() => _ = TranslateAsync());
        ShowOriginalCommand = new CogniCustos.Ui.Mvvm.RelayCommand(ShowOriginal);
        OnPropertyChanged(nameof(TranslateCommand));
        OnPropertyChanged(nameof(ShowOriginalCommand));
        TranslateFailed = false;
        (_original, _translated, ShowsTranslation) = (null, null, false);
        TranslateTo = translate is null || to is not ("zh" or "en") ? null : to;
    }

    public async Task TranslateAsync()
    {
        if (_translate is null || _translating || _translateTo is null || _showsTranslation) return;
        if (_translated is { } kept)
        {
            Swap(kept, translation: true); // translated before: the same words again, no second call
            return;
        }

        IsTranslating = true;
        TranslateFailed = false;
        AnswerTranslation? done = null;
        try
        {
            done = await _translate().ConfigureAwait(true);
        }
        catch (Exception)
        {
            done = null; // the original stays, and the student is told
        }

        IsTranslating = false;
        if (done is null || string.IsNullOrWhiteSpace(done.Text))
        {
            TranslateFailed = true;
            return;
        }

        _original = new AnswerTranslation(Text, Note ?? string.Empty);
        _translated = done;
        Swap(done, translation: true);
    }

    /// <summary>S11: back to the answer as it came, with the note it had then (T5 would be wrong under the original).</summary>
    private void ShowOriginal()
    {
        if (_showsTranslation && _original is { } original) Swap(original, translation: false);
    }

    private void Swap(AnswerTranslation shown, bool translation)
    {
        Text = shown.Text;
        Note = shown.Note;
        ShowsTranslation = translation;
    }

    public void SetGuide(IReadOnlyList<GuideRef>? guide, Action<GuideRef> open)
    {
        GuideChips.Clear();
        foreach (var topic in (guide ?? []).Take(2)) GuideChips.Add(new GuideChip(topic, open));
        OnPropertyChanged(nameof(HasGuideChips));
    }

    // ---- a picture in the question (design 07, 5.2) ----

    private Avalonia.Media.IImage? _picture;
    private string _pictureText = string.Empty;
    private bool _pictureTruncated;
    private bool _pictureOpen;
    private bool _canCancelImage;
    private bool _inboxLink;

    /// <summary>The small preview of the picture sent (at most 96 px); null for messages without one.</summary>
    public Avalonia.Media.IImage? Picture
    {
        get => _picture;
        set
        {
            if (!Set(ref _picture, value)) return;
            OnPropertyChanged(nameof(HasPicture));
        }
    }

    public bool HasPicture => _picture is not null;

    /// <summary>
    /// User test 12-07: the picture as it was sent (PNG, at most 1600 px a side), kept in memory only, for the large view.
    /// Design 07 R3, changed at the user's request: still never in the database or a file; gone with 新对话 or when the
    /// program closes.
    /// </summary>
    public byte[]? PictureBytes { get; init; }

    public bool CanViewPicture => PictureBytes is { Length: > 0 };

    public string PictureText
    {
        get => _pictureText;
        set
        {
            if (!Set(ref _pictureText, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasPictureText));
            OnPropertyChanged(nameof(PictureTextHeader));
        }
    }

    public bool HasPictureText => _pictureText.Length > 0;

    public string PictureTextHeader => string.Format(Localizer.Get("Assistant.Image.TextHeader"), _pictureText.Length);

    public bool PictureTruncated
    {
        get => _pictureTruncated;
        set => Set(ref _pictureTruncated, value);
    }

    public bool PictureTextOpen
    {
        get => _pictureOpen;
        set
        {
            if (!Set(ref _pictureOpen, value)) return;
            OnPropertyChanged(nameof(PictureToggleText));
        }
    }

    public string PictureToggleText => Localizer.Get(_pictureOpen ? "Assistant.Image.Collapse" : "Assistant.Image.Expand");

    public Mvvm.RelayCommand TogglePictureTextCommand => _togglePicture ??= new Mvvm.RelayCommand(() => PictureTextOpen = !PictureTextOpen);

    private Mvvm.RelayCommand? _togglePicture;

    /// <summary>The waiting bubble while a picture is read: 「取消识别」 shows.</summary>
    public bool CanCancelImage
    {
        get => _canCancelImage;
        set => Set(ref _canCancelImage, value);
    }

    /// <summary>The answer to a picture that staged a card offers 「去待确认」.</summary>
    public bool InboxLink
    {
        get => _inboxLink;
        set => Set(ref _inboxLink, value);
    }

    // ---- where the answer came from (design 06, 5.5) ----

    public const int SourcesShown = 4;

    private bool _allSources;

    public System.Collections.ObjectModel.ObservableCollection<SourceChip> Sources { get; } = [];

    public bool HasSources => Sources.Count > 0;

    /// <summary>The first four, and the rest after 「还有 N 处」.</summary>
    public IEnumerable<SourceChip> ShownSources => _allSources ? Sources : Sources.Where(s => !s.IsExtra);

    public bool HasMoreSources => !_allSources && Sources.Count > SourcesShown;

    public string MoreSourcesText => string.Format(Localizer.Get("Source.More"), Sources.Count - SourcesShown);

    public Mvvm.RelayCommand ShowAllSourcesCommand => _showAll ??= new Mvvm.RelayCommand(() =>
    {
        _allSources = true;
        OnPropertyChanged(nameof(ShownSources));
        OnPropertyChanged(nameof(HasMoreSources));
    });

    private Mvvm.RelayCommand? _showAll;

    /// <summary>Design 06, F6: "查看：标题" chips under the answer.</summary>
    public System.Collections.ObjectModel.ObservableCollection<UnconfirmedChip> Unconfirmed { get; } = [];

    public bool HasUnconfirmed => Unconfirmed.Count > 0;

    public void SetUnconfirmed(IReadOnlyList<UnconfirmedMaterialInfo> pieces, Action<UnconfirmedChip> open)
    {
        Unconfirmed.Clear();
        foreach (var piece in pieces) Unconfirmed.Add(new UnconfirmedChip(piece, open));
        OnPropertyChanged(nameof(HasUnconfirmed));
    }

    public void RemoveUnconfirmed(string id)
    {
        foreach (var chip in Unconfirmed.Where(c => c.Info.Id == id).ToList()) Unconfirmed.Remove(chip);
        OnPropertyChanged(nameof(HasUnconfirmed));
    }

    public void SetSources(IReadOnlyList<AnswerSourceInfo> sources, Func<SourceChip, Task> open)
    {
        Sources.Clear();
        for (var i = 0; i < sources.Count; i++) Sources.Add(new SourceChip(sources[i], i >= SourcesShown, open));
        _allSources = false;
        OnPropertyChanged(nameof(HasSources));
        OnPropertyChanged(nameof(ShownSources));
        OnPropertyChanged(nameof(HasMoreSources));
        OnPropertyChanged(nameof(MoreSourcesText));
    }

    private string _stampTip = string.Empty;

    /// <summary>What the line under the answer says, and how the request was sorted.</summary>
    public string StampTip
    {
        get => _stampTip.Length > 0 ? _stampTip : Localizer.Get("Assistant.Stamp.Tip");
        set => Set(ref _stampTip, value ?? string.Empty);
    }

    /// <summary>Rewords the line and its tip (a language switch).</summary>
    public void RefreshStamp()
    {
        if (StampInfo is null) return;
        Stamp = RouteText.Line(RouteInfo, StampInfo);
        StampTip = RouteText.Tip(RouteInfo);
    }

    /// <summary>"已等 12 秒" / "云端已等 12 秒，最多等 45 秒".</summary>
    public string WaitText
    {
        get => _waitText;
        set
        {
            if (!Set(ref _waitText, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasWaitText));
        }
    }

    public bool HasWaitText => _waitText.Length > 0;

    public bool CanUseLocal
    {
        get => _canUseLocal;
        set => Set(ref _canUseLocal, value);
    }

    public bool IsSwitching
    {
        get => _switching;
        set => Set(ref _switching, value);
    }

    private bool _canStop;
    private bool _stopping;

    /// <summary>12-23 (design 53, rows 8 and 9): 「停下」 under a question that is still being answered.</summary>
    public bool CanStop
    {
        get => _canStop;
        set => Set(ref _canStop, value);
    }

    /// <summary>Stop was pressed; the question ends as soon as the model lets go of it.</summary>
    public bool IsStopping
    {
        get => _stopping;
        set => Set(ref _stopping, value);
    }

    public RelayCommand? StopCommand { get; set; }

    public RelayCommand? UseLocalCommand { get; set; }

    public string? UseLocalTip { get; set; }

    /// <summary>When the question was asked (the local wait counts from here).</summary>
    public DateTime AskedAt { get; set; } = DateTime.Now;

    /// <summary>The cloud request on its way for this question, if any.</summary>
    public CloudWait? Cloud { get; set; }

    public AskProgress? Progress { get; set; }
}
