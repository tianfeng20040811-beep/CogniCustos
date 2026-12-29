using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>Design 32, R28: the note under an answer, written in place. Enter saves, Shift+Enter starts a new line, Escape leaves it as it was.</summary>
public partial class AnswerUserNote : UserControl
{
    public AnswerUserNote()
    {
        AvaloniaXamlLoader.Load(this);
        // before the box itself, which takes Enter as a new line
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ChatMessage { NoteEditing: true } message
            || this.FindAncestorOfType<ShellView>()?.DataContext is not ShellViewModel shell) return;
        if (e.Key == Key.Escape)
        {
            // handled here: it must not go on and close the page behind the panel
            e.Handled = true;
            shell.CancelNoteCommand.Execute(message);
        }
        // an input method still composing reports ImeProcessed, not Enter, so its Enter is left alone
        else if (e.Key == Key.Enter && e.Source is Visual source && source.FindAncestorOfType<TextBox>(true) is not null
                 && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            shell.SaveNoteCommand.Execute(message);
        }
    }

    /// <summary>The writing starts: the caret goes into the box.</summary>
    private void OnEditorShown(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty || e.NewValue is not true || this.FindControl<TextBox>("AnswerNoteBox") is not { } box) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!box.IsEffectivelyVisible) return;
            box.Focus();
            box.CaretIndex = box.Text?.Length ?? 0;
        }, DispatcherPriority.Background);
    }
}
