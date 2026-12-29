using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 47, 3-5: the history of one section of the AI notes, or of the guidance. Opening it puts the cursor in the list;
/// closing it (「返回」 or Esc) puts it back on the 「历史版本」 button that opened it (53 #25), found again by the section
/// when using a version has drawn the page's sections anew.
/// </summary>
public partial class SandboxHistoryView : UserControl
{
    private string? _key;

    public SandboxHistoryView() => AvaloniaXamlLoader.Load(this);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsVisibleProperty) return;

        if (change.GetNewValue<bool>())
        {
            _key = (DataContext as ShellViewModel)?.Sandbox.History.Key;
            Dispatcher.UIThread.Post(() =>
            {
                // the selected row takes the cursor, so the arrow keys move through the versions at once
                if (!IsEffectivelyVisible || this.FindControl<ListBox>("SandboxHistoryList") is not { } list) return;
                var row = list.SelectedIndex >= 0 ? list.ContainerFromIndex(list.SelectedIndex) : null;
                if (row?.Focus() != true) list.Focus();
            }, DispatcherPriority.Loaded);
            return;
        }

        var key = _key;
        Dispatcher.UIThread.Post(() => FocusOpener(key), DispatcherPriority.Loaded);
    }

    private void FocusOpener(string? key)
    {
        if (key is null || TopLevel.GetTopLevel(this) is not { } top) return;
        var opener = top.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible
            && (key == "guidance"
                ? b.Name == "SandboxGuidanceHistory"
                : b.Name == "SandboxSectionHistory" && b.DataContext is SandboxSectionRow row && row.Key == key));
        opener?.Focus();
    }
}
