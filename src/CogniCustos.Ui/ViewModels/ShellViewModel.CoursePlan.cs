namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 48, 4-1: 资料精读 › 更多 › 把这份计划写进日历, for the file that is open in the reader.</summary>
public sealed partial class ShellViewModel
{
    public CoursePlanViewModel CoursePlan { get; private set; } = null!;

    /// <summary>Design 48, 4-2: 日历 › 更多 › 从课表图片加每周的课.</summary>
    public TimetableViewModel Timetable { get; private set; } = null!;

    private void WireCoursePlan()
    {
        CoursePlan = new CoursePlanViewModel(() => _source, () => Reader.IsOpen ? Reader.DocumentPath : string.Empty, Reader.GoToPage, _clock);
        Reader.BesideReady = CoursePlan.ReadyToClose;
        CoursePlan.Written += () =>
        {
            RefreshTimeViews();
            Tasks.Refresh();
            RefreshConfirmed(); // 12-24, real window: the group just written was missing under 待确认 › 最近确认, so there was nothing to undo it with
        };
        Timetable = new TimetableViewModel(() => _source, _clock);
        Timetable.Written += () =>
        {
            RefreshTimeViews();
            RefreshConfirmed();
        };
        Timetable.CalendarRequested += day => Calendar.ShowDay(day, string.Empty);
        CoursePlan.CalendarRequested += day =>
        {
            Reader.Close();
            Navigate(NavPage.Calendar);
            Calendar.ShowDay(day, string.Empty);
        };
        // 12-24, real window at its smallest: the assistant lies over the right of the page there (design 24, R2d), just where both lists
        // have their ✕ and their buttons. It makes room once, when a list opens; the student can open it again beside the list
        var (weekWasOpen, planWasOpen) = (false, false);
        Timetable.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TimetableViewModel.IsOpen)) MakeRoom(ref weekWasOpen, Timetable.IsOpen); };
        CoursePlan.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(CoursePlanViewModel.IsOpen)) MakeRoom(ref planWasOpen, CoursePlan.IsOpen); };
        // another file, or the reader was left: the list belongs to the file it was read from
        Reader.DocumentOpened += (_, _) => CoursePlan.Close();
        Reader.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReaderViewModel.IsOpen) && !Reader.IsOpen && CoursePlan.IsOpen) CoursePlan.Close();
        };

        void MakeRoom(ref bool wasOpen, bool isOpen)
        {
            if (isOpen && !wasOpen && IsCompact) AssistantOpen = false;
            wasOpen = isOpen;
        }
    }
}
