using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>The pages the left navigation switches between (re-layout v2, plan task A8).</summary>
public enum NavPage
{
    Today,
    Calendar,
    Study,
    Inbox,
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
public sealed record StripEntry(string Time, string Title);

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
}
