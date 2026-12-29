using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// The tasks page (proposal UC06). The view model does the work; here only the keyboard is moved
/// to where the last action left off (rows are rebuilt after every action) and a date the picker
/// could not read is reported instead of being dropped silently.
/// </summary>
public sealed partial class TasksPage : UserControl
{
    private TasksViewModel? _tasks;

    public TasksPage()
    {
        AvaloniaXamlLoader.Load(this);
        DataContextChanged += (_, _) => Hook();
    }

    private void Hook()
    {
        if (_tasks is not null)
        {
            _tasks.FocusRequested -= OnFocusRequested;
            _tasks.RevealRequested -= OnRevealRequested;
        }

        _tasks = (DataContext as ShellViewModel)?.Tasks;
        if (_tasks is not null)
        {
            _tasks.FocusRequested += OnFocusRequested;
            _tasks.RevealRequested += OnRevealRequested;
        }
    }

    /// <summary>Design 46, 2-2: a search result (or 去任务页) scrolls to the row and outlines it for two seconds.</summary>
    private void OnRevealRequested(TaskRow row) => RevealFrame.Show(this, "TaskRevealRoot", row);

    /// <summary>Date pickers (the add bar's and the editor's) raise this when their text is not a date.</summary>
    private void OnDateError(object? sender, CalendarDatePickerDateValidationErrorEventArgs e)
    {
        // "12月25日", "25 Dec": read here, the box itself only knows its own format (12-23)
        if (sender is CalendarDatePicker { } box && DateWords.Read(e.Text, DateTime.Today) is { } day)
        {
            box.SelectedDate = day;
            return;
        }

        if (sender is not CalendarDatePicker picker) return;
        if (picker.DataContext is TaskRow row) row.ReportBadDate(e.Text);
        else _tasks?.ReportBadNewDate(e.Text);
    }

    private void OnFocusRequested(TaskFocus request) =>
        Dispatcher.UIThread.Post(() => Apply(request), DispatcherPriority.Background);

    private void Apply(TaskFocus request)
    {
        if (!IsEffectivelyVisible) return;
        if (request.Target == TaskFocusTarget.NewBox)
        {
            this.FindControl<TextBox>("NewTaskBox")?.Focus();
            return;
        }

        var name = request.Target switch
        {
            TaskFocusTarget.EditTitle => "TaskEditTitle",
            TaskFocusTarget.CancelDelete => "TaskCancelDelete",
            TaskFocusTarget.EditButton => "TaskEditButton",
            TaskFocusTarget.Tick => "TaskTick",
            _ => "TaskRowRoot",
        };
        var control = this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c =>
            c.Name == name && c.DataContext is TaskRow row && row.Id == request.Id && c.IsEffectivelyVisible);
        if (control is null) return;

        if (request.Target == TaskFocusTarget.Reveal)
        {
            control.BringIntoView();
            return;
        }

        control.Focus(NavigationMethod.Unspecified);
        if (control is TextBox box) box.SelectAll();
    }
}
