using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 47, 3-1. The keyboard goes with the round: a new question puts the cursor in the gap (or on the first option), Enter shows the
/// answer, and then 「下一题」 has it. The view tells the view model when time counts: this page on screen, its window in front (R12).
/// </summary>
public partial class PracticeView : UserControl
{
    private PracticeViewModel? _practice;
    private string _shown = string.Empty;

    public PracticeView()
    {
        AvaloniaXamlLoader.Load(this);
        this.FindControl<TextBox>("PracticeGiven")!.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || _practice is not { IsAsking: true } practice) return;
            e.Handled = true;
            practice.ShowAnswerCommand.Execute(null);
        };
        this.FindControl<TextBox>("PracticeOwnPages")!.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || _practice is not { IsChoosing: true } practice) return;
            e.Handled = true;
            practice.StartCommand.Execute(null);
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_practice is not null) _practice.PropertyChanged -= OnChanged;
        _practice = (DataContext as ShellViewModel)?.Study.Practice;
        if (_practice is null) return;
        _practice.PropertyChanged += OnChanged;
        _practice.InFront = () => IsEffectivelyVisible && TopLevel.GetTopLevel(this) is Window { IsActive: true };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not PracticeViewModel practice || !string.IsNullOrEmpty(e.PropertyName)) return;
        var now = practice.IsAsking ? "ask " + practice.CountText : practice.IsAnswered ? "answered " + practice.CountText : practice.IsDone ? "done" : practice.IsChoosing ? "choose" : "wait";
        if (now == _shown) return;
        _shown = now;
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsEffectivelyVisible) return;
            Control? next = practice.IsAsking && practice.IsFillIn ? this.FindControl<TextBox>("PracticeGiven")
                : practice.IsAsking ? this.FindControl<ItemsControl>("PracticeOptions")?.GetVisualDescendants().OfType<RadioButton>().FirstOrDefault()
                : practice.IsAnswered ? this.FindControl<Button>("PracticeNext")
                : practice.IsDone ? this.FindControl<Button>("PracticeAgain")
                : practice.IsChoosing && practice.IsOpen ? this.FindControl<Button>("PracticeStart") : null;
            next?.Focus();
        }, DispatcherPriority.Loaded);
    }
}
