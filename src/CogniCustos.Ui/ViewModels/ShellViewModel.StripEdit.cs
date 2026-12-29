using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// User, 12-24, about the next seven days on the Today page: 「点击它之后，它会显示完整的信息，并可以去编辑。」 A press on an entry opens the whole of it in a small form, to
/// change or delete it there and then (design 62). A deadline is its task: its name and its day can be changed, and it can be marked as done. Every write is the
/// student's own, as on the calendar page and the tasks page, and is checked and refused in the same words.
/// </summary>
public sealed partial class ShellViewModel
{
    private CalendarItemView? _stripItem;
    private (string Id, string Title)? _stripPaired;
    private (string Ref, DateTime Day)? _stripFrom;
    private bool _stripDeleteArmed;
    private DispatcherTimer? _stripArmed;
    private RelayCommand? _stripDelete;
    private RelayCommand? _stripDone;

    /// <summary>When the next of today's entries is over: its letters turn pale, and its place goes to one still to come.</summary>
    private DateTime? _stripUntil;

    /// <summary>R10: 确认删除 is 删除 again after this long.</summary>
    public static TimeSpan StripArmedTime { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>The seven days as they are now. A free day beside busy ones is narrow (R1, R2).</summary>
    private void StripFrom(IReadOnlyList<StripDay> days, IReadOnlyList<CalendarItemView> today)
    {
        var busy = days.Any(d => d.IsBusy);
        Strip.Clear();
        foreach (var day in days)
        {
            day.IsQuiet = busy && !day.IsBusy;
            Strip.Add(day);
        }

        var now = _clock();
        _stripUntil = today.Where(i => !i.IsDeadline && i.End > now.TimeOfDay).Min(i => i.End) is { } next ? now.Date + next : null;
    }

    public void TickStrip(DateTime now)
    {
        if (_stripUntil is { } at && now >= at) RefreshOverview();
    }

    /// <summary>The form of an entry or a task is open: 删除, and 标为完成 for a task, stand on its left.</summary>
    public bool ShowStripDelete => Dialog.Kind == DialogKind.EntryEdit && _stripItem is not null;

    public bool ShowStripDone => ShowStripDelete && _stripItem is { IsDeadline: true };

    public bool StripDeleteArmed => _stripDeleteArmed;

    public string StripDeleteText => Localizer.Get(_stripDeleteArmed ? "Tasks.DeleteConfirm" : "Tasks.Delete");

    public string StripDoneText => Localizer.Get("Tasks.MarkDone");

    /// <summary>The first press makes the button say 确认删除, the second one deletes.</summary>
    public RelayCommand StripDeleteCommand => _stripDelete ??= new RelayCommand(DeleteStripEntry);

    /// <summary>What was changed in the form before the press is saved with it.</summary>
    public RelayCommand StripDoneCommand => _stripDone ??= new RelayCommand(FinishStripTask);

    /// <summary>R10: the keyboard left the button, or its time is up: it is 删除 again.</summary>
    public void DisarmStripDelete() => ArmStripDelete(false);

    /// <summary>R12: where the keyboard goes when the form closes: the entry it was opened from, or its day. Asked once.</summary>
    internal (string Ref, DateTime Day)? TakeStripReturn()
    {
        var from = _stripFrom;
        _stripFrom = null;
        return from;
    }

    private void ArmStripDelete(bool armed)
    {
        _stripArmed?.Stop();
        if (armed)
        {
            if (_stripArmed is null)
            {
                _stripArmed = new DispatcherTimer();
                _stripArmed.Tick += (_, _) => DisarmStripDelete();
            }

            _stripArmed.Interval = StripArmedTime;
            _stripArmed.Start();
        }

        if (_stripDeleteArmed == armed) return;
        _stripDeleteArmed = armed;
        OnPropertyChanged(nameof(StripDeleteArmed));
        OnPropertyChanged(nameof(StripDeleteText));
    }

    private void SayStripButtons()
    {
        OnPropertyChanged(nameof(ShowStripDelete));
        OnPropertyChanged(nameof(ShowStripDone));
        OnPropertyChanged(nameof(StripDeleteText));
        OnPropertyChanged(nameof(StripDoneText));
    }

    private void EditStripEntry(CalendarItemView item)
    {
        PendingDraft? draft;
        try
        {
            draft = StripDraft(item);
        }
        catch (Exception ex)
        {
            SetToast(string.Format(Localizer.Get("Calendar.LoadProblem"), Localizer.Reason(ex)));
            return;
        }

        if (draft is null)
        {
            StripEntryGone();   // deleted, or done, somewhere else since the seven days were read
            return;
        }

        _stripItem = item;
        _stripFrom = (item.Ref, item.Day.Date);
        ArmStripDelete(false);
        Dialog.Open(DialogKind.EntryEdit, Localizer.Get(item.IsDeadline ? "Today.Strip.Edit.Task" : "Calendar.Form.Edit"), string.Empty,
            BuildDialogButtons(DialogKind.EntryEdit),
            form: new PendingEditViewModel(draft, (day, start, end) => _source.Clashes(day, start, end, item.Ref),
                (day, start, end) => day < _clock().Date ? null
                    : DayLoad.Of(_source.CalendarItems(day, day).Where(i => !i.Waiting && i.Ref != item.Ref), start, end), "Day.Full.With")
            {
                // R11: as on the tasks page, the hour of a deadline is shown and stays
                DueClock = item is { IsDeadline: true, Start: { } due } ? StudyPlanText.Clock(due) : string.Empty,
            });
    }

    /// <summary>What is stored now, not what the strip showed; null when it is gone.</summary>
    private PendingDraft? StripDraft(CalendarItemView item)
    {
        if (item.IsDeadline)
            return StripTask(item) is { } task
                ? new PendingDraft(task.Title, null, string.Empty, string.Empty, string.Empty, task.Due?.Date, HasEvent: false, HasTask: true) : null;
        return StripStored(item) is { } entry
            ? new PendingDraft(entry.Title, entry.Date.Date, entry.Start, entry.End, entry.Place ?? string.Empty, null, HasEvent: true, HasTask: false,
                entry.Link?.Url ?? string.Empty, Category: entry.Category ?? string.Empty) : null;
    }

    private TaskEntry? StripTask(CalendarItemView item) => _source.Tasks().FirstOrDefault(t => t.Id == item.Id && !t.Done);

    private CalendarEntry? StripStored(CalendarItemView item) => _source.CalendarEntries(item.Day, item.Day).FirstOrDefault(e => e.Id == item.Id);

    private IEnumerable<DialogButton> StripEditButtons() =>
    [
        new(Localizer.Get("Tasks.Save"), new RelayCommand(SaveStripEntry), true),
        new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
    ];

    /// <summary>R9: it went while its form was open: that is said, the form closes, and nothing new is written.</summary>
    private void StripEntryGone()
    {
        if (Dialog.Kind == DialogKind.EntryEdit) FinishDialog();
        AfterStripChange();
        SetToast(Localizer.Get("Calendar.Gone"));
    }

    private void SaveStripEntry()
    {
        if (_stripItem is not { } item || Dialog.Form is not { } form || form.StopsAtBadDate()) return;
        if (form.IsUnchanged)
        {
            FinishDialog();
            return;
        }

        if (item.IsDeadline)
        {
            if (!SaveStripTask(item, form)) return;
            var due = form.ToDraft().Due?.Date;
            FinishDialog();
            AfterStripChange();
            if (due is { } to && to != item.Day.Date) SayStripMoved(to, string.Format(Localizer.Get("Calendar.Done.Moved"), WhenText.Date(to)));
            else SetToast(Localizer.Get("Calendar.Done.Edit"));
            return;
        }

        var typed = form.ToDraft();
        if (CalendarViewModel.Problem(typed.Title, typed.Date, form.Start, form.End, typed.Link, out var start, out var end) is { } problem)
        {
            form.Error = Localizer.Get(problem);
            return;
        }

        if (StripStored(item) is null)
        {
            StripEntryGone();
            return;
        }

        var day = typed.Date!.Value.Date;
        var moved = day != item.Day.Date;
        var paired = moved ? StripPaired(item) : null;   // its task keeps its own deadline, and the line says so
        if (_source.UpdateCalendarEntry(item.Id, day, start, end, typed.Title, typed.Link, typed.Place, typed.Category) is { } refused)
        {
            form.Error = refused;
            return;
        }

        FinishDialog();
        AfterStripChange();
        if (!moved)
        {
            SetToast(Localizer.Get("Calendar.Done.Edit"));
            return;
        }

        SayStripMoved(day, string.Format(Localizer.Get(paired is null ? "Calendar.Done.Moved" : "Calendar.Done.Moved.Task"), WhenText.Block(day, start, end), WhenText.Date(item.Day)));
    }

    /// <summary>R12: which day it went to, and the way there (design 53, row 12).</summary>
    private void SayStripMoved(DateTime day, string words) => SayWithLink(new Written(words, Localizer.Get("Chat.Card.GoCalendar"), () =>
    {
        Navigate(NavPage.Calendar);
        Calendar.ShowDay(day, string.Empty);
    }));

    /// <summary>The name and the day of a deadline's task; its hour and its level stay. False: not saved, and the form or the notice says why.</summary>
    private bool SaveStripTask(CalendarItemView item, PendingEditViewModel form)
    {
        var typed = form.ToDraft();
        if (typed.Title.Length == 0)
        {
            form.Error = Localizer.Get("Tasks.Error.NoTitle");
            return false;
        }

        if (StripTask(item) is not { } task)
        {
            StripEntryGone();
            return false;
        }

        var due = typed.Due is { } day ? day.Date + (task.Due?.TimeOfDay ?? TimeSpan.Zero) : (DateTime?)null;
        if (typed.Title == task.Title && due == task.Due) return true;
        if (_source.UpdateTask(item.Id, typed.Title, due, task.Level) is not { } refused) return true;
        form.Error = refused;
        return false;
    }

    private void FinishStripTask()
    {
        if (_stripItem is not { IsDeadline: true } item || Dialog.Form is not { } form || form.StopsAtBadDate() || !SaveStripTask(item, form)) return;
        if (_source.SetTaskDone(item.Id, true) is { } refused)
        {
            form.Error = refused;
            return;
        }

        FinishDialog();
        AfterStripChange();
        SetToast(Localizer.Get("Calendar.Done.Task"));
    }

    private void DeleteStripEntry()
    {
        if (_stripItem is not { } item || Dialog.Form is not { } form) return;
        if (!_stripDeleteArmed)
        {
            ArmStripDelete(true);
            return;
        }

        var paired = item.IsDeadline ? null : StripPaired(item);
        if ((item.IsDeadline ? _source.DeleteTask(item.Id) : _source.DeleteCalendarEntry(item.Id)) is { } refused)
        {
            ArmStripDelete(false);
            form.Error = refused;
            return;
        }

        FinishDialog();
        AfterStripChange();
        if (paired is null)
        {
            SetToast(Localizer.Get("Calendar.Done.Delete"));
            return;
        }

        // F18: it was one thing with a task: whether the task goes too, in the calendar page's words
        _stripPaired = (paired, item.Title);
        Dialog.Open(DialogKind.EntryPairedTask, Localizer.Get("Calendar.Done.Delete"), string.Format(Localizer.Get("Calendar.Paired.Ask"), item.Title),
            BuildDialogButtons(DialogKind.EntryPairedTask), stays: true);
    }

    private IEnumerable<DialogButton> StripPairedButtons() =>
    [
        new(Localizer.Get("Calendar.Paired.Delete"), new RelayCommand(DeleteStripPaired), Danger: true),
        new(Localizer.Get("Calendar.Paired.Keep"), Dialog.CancelCommand),
    ];

    private void DeleteStripPaired()
    {
        if (_stripPaired is not { } task) return;
        _stripPaired = null;
        FinishDialog();
        var refused = _source.DeleteTask(task.Id);
        AfterStripChange();
        SetToast(refused ?? Localizer.Get("Calendar.Paired.Deleted"));
    }

    /// <summary>The id of the open task that is one thing with this entry (same name, same day); null when there is none, or it cannot be read.</summary>
    private string? StripPaired(CalendarItemView item)
    {
        try
        {
            return _source.CalendarItems(item.Day, item.Day).FirstOrDefault(i => i.Ref == item.Ref)?.PairedRef is { } paired && paired.IndexOf(':') is var at and > 0
                ? paired[(at + 1)..] : null;
        }
        catch (Exception)
        {
            return null; // the extra line only; the write itself goes on
        }
    }

    /// <summary>As after a write on the calendar page: the calendar, the seven days, the tasks and the reminders read again.</summary>
    private void AfterStripChange()
    {
        Cards[0].Refresh();
        RefreshTimeViews();
    }
}
