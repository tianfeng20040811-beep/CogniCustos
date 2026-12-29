using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>Design 48, 4-1: the list of a course plan beside its pages. Esc closes it; a box being typed in keeps its own keys.</summary>
public sealed partial class CoursePlanPanel : UserControl
{
    public CoursePlanPanel()
    {
        InitializeComponent();
        SidePanelKeys.Wire(this, "ReaderMore");
        SidePanelKeys.FromTheTop(this.FindControl<ScrollViewer>("CoursePlanScroll")!);
        // the year is asked: it can be typed at once, over the one offered
        var year = this.FindControl<TextBox>("CoursePlanYear")!;
        ((Control)year.Parent!).PropertyChanged += (sender, e) =>
        {
            if (e.Property != IsVisibleProperty || sender is not Control { IsVisible: true }) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (!year.IsEffectivelyVisible) return;
                year.Focus();
                year.SelectAll();
            }, DispatcherPriority.Background);
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape || DataContext is not ShellViewModel shell) return;
            e.Handled = true;
            shell.CoursePlan.CloseCommand.Execute(null);
        }, RoutingStrategies.Bubble);
    }

    private void OnDateTyped(object? sender, CalendarDatePickerDateValidationErrorEventArgs e) => DateBoxes.Read(sender, e);
}
