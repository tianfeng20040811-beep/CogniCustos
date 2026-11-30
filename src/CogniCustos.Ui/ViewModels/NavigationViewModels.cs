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
    public string Tooltip => $"{Label} · {_shortcut}";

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

/// <summary>One entry shown in a day column of the 7-day strip.</summary>
public sealed record StripEntry(string Time, string Title)
{
    /// <summary>The whole entry when the pointer rests on it (the title may be cut on screen).</summary>
    public string Tip => $"{Time}  {Title}";
}

/// <summary>
/// One day of the rolling 7-day strip on the today page: the weekday, the date, up to
/// <see cref="MaxShown"/> entries and a "+N" for the rest. The whole column is a button
/// that opens the calendar page on that day.
/// </summary>
public sealed class StripDay
{
    public const int MaxShown = 2;

    public StripDay(DateTime date, string weekday, IReadOnlyList<CalendarEntry> entries, RelayCommand open)
    {
        Date = date.Date;
        Weekday = weekday;
        IsToday = Date == DateTime.Today;
        Count = entries.Count;
        Entries = entries.Take(MaxShown).Select(e => new StripEntry(e.Start, e.Title)).ToList();
        OpenCommand = open;
    }

    public DateTime Date { get; }

    public string Weekday { get; }

    public string DayNumber => Date.Day.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public bool IsToday { get; }

    public bool IsOtherDay => !IsToday;

    /// <summary>All entries of the day, not only the ones shown.</summary>
    public int Count { get; }

    public IReadOnlyList<StripEntry> Entries { get; }

    public bool HasMore => Count > MaxShown;

    public string MoreText => "+" + (Count - MaxShown).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public RelayCommand OpenCommand { get; }

    /// <summary>Screen-reader name: "Fri 27, 2".</summary>
    public string AccessibleName => $"{Weekday} {DayNumber}, {Count}";
}

/// <summary>
/// One thing waiting for a decision, as the inbox and the today page show it. A data source
/// may describe one proposal as several rows (one per place it would be written to); rows
/// that share a reference are one entry here, so there is one card and one decision.
/// </summary>
public sealed class InboxEntry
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
        // a study plan has days, not a time and a place: its card says them in its own line
        if (Head.Plan is not null)
        {
            Time = string.Empty;
            Place = string.Empty;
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

    /// <summary>An event with a time but no stated place: say so instead of leaving a gap.</summary>
    public bool PlaceMissing => HasTime && !HasPlace;

    public bool HasTimeOrPlace => HasTime || HasPlace;

    public string? Tag => Head.Tag;

    public bool HasTag => Head.HasTag;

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

/// <summary>Where an answer about a study plan leads: the waiting draft, a fresh try, or nowhere.</summary>
public enum ChatPlanLink
{
    None,
    Open,
    Start,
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
public sealed class ChatMessage : ObservableObject
{
    private string _text;
    private bool _isPending;
    private string? _note;

    public ChatMessage(ChatRole role, string text, bool isPending = false)
    {
        Role = role;
        _text = text;
        _isPending = isPending;
        Time = DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    }

    public ChatRole Role { get; }

    public bool IsUser => Role == ChatRole.User;

    public bool IsAssistant => Role == ChatRole.Assistant;

    public bool IsStatus => Role == ChatRole.Status;

    public string Time { get; }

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
            OnPropertyChanged(nameof(HasPlanPart));
        }
    }

    /// <summary>"View plan" opens the waiting draft.</summary>
    public bool HasPlanOpen => _planLink == ChatPlanLink.Open;

    /// <summary>Nothing was staged (nothing fitted): "view plan" tries again and shows why.</summary>
    public bool HasPlanStart => _planLink == ChatPlanLink.Start;

    public bool HasPlanPart => HasPlan || _planLink != ChatPlanLink.None;
}
