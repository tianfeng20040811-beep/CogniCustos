using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Real window 12-23, item 19 (design 53, row 12): after 确认 under To confirm the status line says what was written and where, with one
/// link to it. Before, the card left and only "正在处理…" had been on screen. The assistant's own cards say it on the card.
/// </summary>
public sealed partial class ShellViewModel
{
    private sealed record Written(string Text, string Link, Action? Go);

    private string _toastLinkText = string.Empty;
    private Action? _toastGo;
    private RelayCommand? _toastLink;
    private RelayCommand? _startInAssistant;

    /// <summary>The link at the end of the notice: 去日历, 去任务页; empty for a notice without one.</summary>
    public string ToastLinkText => _toastLinkText;

    public bool HasToastLink => _toastLinkText.Length > 0;

    /// <summary>The link was pressed: the notice closes and the page opens.</summary>
    public RelayCommand ToastLinkCommand => _toastLink ??= new RelayCommand(() =>
    {
        var go = _toastGo;
        DismissNoticeCommand.Execute(null);
        go?.Invoke();
    });

    /// <summary>
    /// The assistant panel's status line. On To confirm the page's own line says it already, two lines below the title, unless the
    /// panel lies over that page (compact) or something else does.
    /// </summary>
    public bool ShowPanelToast => HasToast && !(IsInboxPage && !IsCompact && !SettingsOpen && Reader is not { IsOpen: true });

    /// <summary>To confirm is empty: its one next step opens the assistant with the cursor in its box (item 21; design 53, row 4).</summary>
    public RelayCommand StartInAssistantCommand => _startInAssistant ??= new RelayCommand(() =>
    {
        AssistantOpen = true;
        InputFocusRequested?.Invoke(this, EventArgs.Empty);
    });

    private void SetToastLink(string text, Action? go)
    {
        _toastGo = go;
        if (_toastLinkText == text) return;
        _toastLinkText = text;
        OnPropertyChanged(nameof(ToastLinkText));
        OnPropertyChanged(nameof(HasToastLink));
    }

    private void SayWritten(Written? wrote)
    {
        if (wrote is null) return;
        SayWithLink(wrote);
        _toldWritten = wrote.Text;
    }

    private void SayWithLink(Written wrote)
    {
        SetToast(wrote.Text);
        if (wrote.Link.Length == 0) return;
        SetToastLink(wrote.Link, wrote.Go);
        var time = NoticeDuration(wrote.Text);
        _toastTimer.Stop();
        _toastTimer.Interval = time < LinkNoticeTime ? LinkNoticeTime : time; // long enough to read it and reach the link
        _toastTimer.Start();
    }

    /// <summary>What the last notice said was written; taken away when that is undone (design 48, 4-3).</summary>
    private string _toldWritten = string.Empty;

    private static readonly TimeSpan LinkNoticeTime = TimeSpan.FromSeconds(10);

    /// <summary>What confirming this item writes, and where. Read before the write: afterwards the proposal no longer waits.</summary>
    private Written WroteWhere(CardItem item)
    {
        var title = item.Heading is { Length: > 0 } heading ? heading : item.Title;
        if (item.Portal is { } portal)
        {
            if (portal.Kind == PortalCardKind.Gone) return new(string.Format(Localizer.Get("Confirm.Done.Archived"), title), string.Empty, null);
            if (!InboxEntry.IsPortalEvent(portal)) return ToTasks("Confirm.Done.Task", title);
            return portal.Due is { } on ? ToCalendar("Confirm.Done.Calendar", on, portal.DueTime, portal.EndTime, title) : Other(title);
        }

        PendingDraft? draft = null;
        try
        {
            draft = item.Plan is null ? _source.PendingDraftOf(item) : null;
        }
        catch (Exception)
        {
            // the sentence only: the write goes on and says for itself whether it worked
        }

        if (draft is { HasEvent: true, Date: { } day }) return ToCalendar(draft.HasTask ? "Confirm.Done.Both" : "Confirm.Done.Calendar", day, draft.Start, draft.End, draft.Title);
        return draft is { HasTask: true } ? ToTasks("Confirm.Done.Task", draft.Title) : Other(title);

        static Written Other(string title) => new(string.Format(Localizer.Get("Confirm.Done.Other"), title), string.Empty, null);

        Written ToTasks(string key, string title) =>
            new(string.Format(Localizer.Get(key), title), Localizer.Get("Reminder.OpenTasks"), () => Navigate(NavPage.Tasks));

        Written ToCalendar(string key, DateTime day, string? start, string? end, string title)
        {
            var when = WhenText.Date(day);
            if (!string.IsNullOrWhiteSpace(start)) when += " " + start + (string.IsNullOrWhiteSpace(end) ? string.Empty : "–" + end);
            return new(string.Format(Localizer.Get(key), when, title), Localizer.Get("Chat.Card.GoCalendar"), () =>
            {
                Navigate(NavPage.Calendar);
                Calendar.ShowDay(day, string.Empty);
            });
        }
    }
}
