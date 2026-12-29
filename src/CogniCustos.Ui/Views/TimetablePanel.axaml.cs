using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>Design 48, 4-2: the week read from a picture, over the calendar page. Esc closes it.</summary>
public sealed partial class TimetablePanel : UserControl
{
    public TimetablePanel()
    {
        InitializeComponent();
        SidePanelKeys.Wire(this, "CalendarMore");
        SidePanelKeys.FromTheTop(this.FindControl<ScrollViewer>("TimetableScroll")!);
        // the picture gets a third of the panel, so that in a small window the classes under it can still be read and in a large one the picture can
        SizeChanged += (_, e) => this.FindControl<Border>("TimetablePictureFrame")!.MaxHeight = Math.Clamp(e.NewSize.Height * 0.36, 120, 420);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape || DataContext is not ShellViewModel shell) return;
            e.Handled = true;
            shell.Timetable.CloseCommand.Execute(null);
        }, RoutingStrategies.Bubble);
    }

    private void OnDateTyped(object? sender, CalendarDatePickerDateValidationErrorEventArgs e) => DateBoxes.Read(sender, e);

    private void OnPickClicked(object? sender, RoutedEventArgs e) => _ = PickAsync(TopLevel.GetTopLevel(this), DataContext as ShellViewModel);

    /// <summary>更多 › 从课表图片加每周的课, and 换一张: a picture from this computer, prepared as one for the assistant is.</summary>
    internal static async Task PickAsync(TopLevel? top, ShellViewModel? shell)
    {
        if (shell is null || await ImagePicker.PickAsync(top) is not { } path) return;
        var (image, problem) = ImagePicker.Load(path);
        await shell.Timetable.OpenAsync(image?.Png, problem);
    }
}
