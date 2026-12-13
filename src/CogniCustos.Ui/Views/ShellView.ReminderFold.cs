using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// 12-10 walk-through ruling: the folded reminders button sits in the header row, just left of the page's own
/// controls (the reader's page tools, or the pin and search box), so it covers no button.
/// </summary>
public sealed partial class ShellView
{
    private bool _foldPlaceQueued;

    private void WireReminderFold()
    {
        if (this.FindControl<Button>("ReminderFolded") is not { } pill) return;
        pill.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty || e.Property == BoundsProperty) QueueFoldPlace();
        };
        if (this.FindControl<Grid>("PageArea") is { } area)
            area.PropertyChanged += (_, e) =>
            {
                if (e.Property == BoundsProperty) QueueFoldPlace();
            };
        LayoutUpdated += (_, _) =>
        {
            if (pill.IsVisible) QueueFoldPlace();
        };
    }

    private void QueueFoldPlace()
    {
        if (_foldPlaceQueued) return;
        _foldPlaceQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _foldPlaceQueued = false;
            PlaceFoldedReminders();
        }, DispatcherPriority.Render);
    }

    private void PlaceFoldedReminders()
    {
        if (this.FindControl<Button>("ReminderFolded") is not { IsVisible: true } pill || pill.GetVisualParent() is not Visual parent) return;
        var shell = DataContext as ShellViewModel;
        Control? anchor = null;
        if (shell?.Reader.IsOpen == true)
            anchor = this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "ReaderHeaderTools" && c.IsEffectivelyVisible);
        else if (shell?.SettingsOpen != true)
            anchor = this.FindControl<StackPanel>("SearchLayer") is { IsEffectivelyVisible: true } search ? search : null;

        Thickness margin;
        if (anchor is not null && anchor.TranslatePoint(new Point(0, anchor.Bounds.Height / 2), parent) is { } left)
        {
            // a page may have its own buttons in that row left of the anchor (知识库's 导入): go left of those too
            var x = left.X;
            foreach (var b in this.GetVisualDescendants().OfType<Button>())
            {
                if (b == pill || !b.IsEffectivelyVisible || b.Bounds.Width < 1 || b.TranslatePoint(new Point(0, 0), parent) is not { } p) continue;
                if (p.Y > left.Y || p.Y + b.Bounds.Height < left.Y || p.X < parent.Bounds.Width * 0.35 || p.X >= x) continue;
                if (IsCovered(b, shell)) continue;
                x = p.X;
            }

            var right = Math.Max(0, parent.Bounds.Width - x + 10);
            var top = Math.Max(0, left.Y - (pill.Bounds.Height > 0 ? pill.Bounds.Height : 34) / 2);
            margin = new Thickness(0, Math.Round(top), Math.Round(right), 0);
        }
        else
        {
            margin = new Thickness(0, 28, 40, 0); // settings: its header row has nothing on the right
        }

        if (pill.Margin != margin) pill.Margin = margin;
    }

    /// <summary>A button of a page that the reader or settings lies over does not count.</summary>
    private static bool IsCovered(Control button, ShellViewModel? shell)
    {
        if (shell is null) return false;
        var inReader = button.GetVisualAncestors().Any(a => a is ReaderPage);
        var inSettings = button.GetVisualAncestors().Any(a => a is SettingsPage);
        if (shell.Reader.IsOpen) return !inReader;
        if (shell.SettingsOpen) return !inSettings;
        return inReader || inSettings;
    }
}
