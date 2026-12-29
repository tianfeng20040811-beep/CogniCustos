using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// 12-10 walk-through ruling: the folded reminders button sits in the header row, just left of the page's own
/// controls (the reader's page tools, or the pin and search box), so it covers no button. Fable, 12-19: where that row has
/// no room for it (English, a narrow window), it gets a row of its own under the header.
/// </summary>
public sealed partial class ShellView
{
    private bool _foldPlaceQueued;

    /// <summary>
    /// Real window 12-23, item 53: another page (or settings, the reader, the panel) came, and the button was still where the last page
    /// had room for it, over a button of the new one, until the new page was laid out. It is not drawn until it has its new place.
    /// </summary>
    private bool _foldMoving;
    private int _foldMoves;

    /// <summary>The button has a row of its own under the header and the search list lies there now: it is not drawn until the list closes.</summary>
    private bool _foldUnderList;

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
        ShellViewModel? watched = null;
        DataContextChanged += (_, _) => Watch();
        Watch();

        void Watch()
        {
            if (watched is not null) watched.PropertyChanged -= OnPageChanged;
            if (watched is not null) watched.Reader.PropertyChanged -= OnPageChanged;
            watched = DataContext as ShellViewModel;
            if (watched is null) return;
            watched.PropertyChanged += OnPageChanged;
            watched.Reader.PropertyChanged += OnPageChanged;
        }

        void OnPageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ShellViewModel.ReminderLayerShown)) QueueFoldPlace(); // the search list came or went
            if (e.PropertyName is not (nameof(ShellViewModel.CurrentPage) or nameof(ShellViewModel.SettingsOpen) or nameof(ShellViewModel.AssistantOpen)
                or nameof(ShellViewModel.ShowStudyPlan) or nameof(ReaderViewModel.IsOpen))) return;
            _foldMoving = true;
            var move = ++_foldMoves;
            DispatcherTimer.RunOnce(() => { if (move == _foldMoves) EndFoldMove(pill); }, FoldMoveMost);
            pill.Opacity = 0;
            QueueFoldPlace();
        }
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

    private const double FoldGap = 10;     // between the button and what is next to it
    private const double FoldRowGap = 6;   // between the header and the button's own row
    private const double LineLead = 3;     // the empty part of a line above its letters: the line under the title may touch it

    private void PlaceFoldedReminders()
    {
        var shell = DataContext as ShellViewModel;
        if (this.FindControl<Button>("ReminderFolded") is not { IsVisible: true } pill || pill.GetVisualParent() is not Visual parent)
        {
            if (shell is not null) shell.FoldRow = 0;
            return;
        }

        Control? anchor = null;
        if (shell?.Reader.IsOpen == true)
            anchor = this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "ReaderHeaderTools" && c.IsEffectivelyVisible);
        else if (shell?.SettingsOpen != true)
            anchor = this.FindControl<StackPanel>("SearchLayer") is { IsEffectivelyVisible: true } search ? search : null;

        var margin = new Thickness(0, 28, 40, 0); // settings: its header row has nothing on the right
        var ownRow = 0.0;
        if (anchor is not null && Box(anchor, parent) is { } at)
        {
            // the search list hangs in the same layer: with it open the button went to the middle of the results and lay over them (real window, 12-24)
            if (anchor.Name == "SearchLayer" && this.FindControl<Control>("PinButton") is { IsEffectivelyVisible: true } pin && Box(pin, parent) is { } line)
                at = new Rect(at.X, line.Y, at.Width, line.Height);
            var height = pill.Bounds.Height > 0 ? pill.Bounds.Height : 34;
            var width = pill.DesiredSize.Width - pill.Margin.Left - pill.Margin.Right; // DesiredSize carries the margin
            var top = at.Center.Y - height / 2;
            if (shell is not { CurrentPage: NavPage.Today, SettingsOpen: false }) top = Math.Max(0, top); // on the today page it scrolls away with the title

            // the assistant panel lies over the page in the compact layout: nothing goes under it
            var limit = parent.Bounds.Width;
            if (shell?.Reader.IsOpen != true && this.FindControl<Control>("AssistantPanel") is { IsEffectivelyVisible: true } panel && Box(panel, parent) is { } over)
                limit = over.X;

            // the button spans the page and assistant columns (ShellView.axaml), so x counts from the window's left edge
            // and the margin from its right edge
            var x = Math.Min(at.X, limit);
            var right = Math.Min(at.Right, limit - FoldGap);
            var head = this.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(c => c.Classes.Contains("pageHead") && c.IsEffectivelyVisible && !IsCovered(c, shell));
            if (head is not null && Box(head, parent) is { } row)
            {
                // every button of the page right of its title counts (知识库's 导入, 待确认's 查收邮件): go left of them all.
                // What stands left of the title (the study plan's way back) does not.
                var inHead = head.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width >= 1).ToList();
                var titleLeft = inHead.OfType<TextBlock>().Where(t => t.Classes.Contains("pageTitle")).Select(t => Box(t, parent)?.X).FirstOrDefault() ?? row.X;
                var buttons = inHead.OfType<Button>().Select(b => Box(b, parent)).OfType<Rect>().Where(b => b.X > titleLeft).ToList();
                if (buttons.Count > 0)
                {
                    // (the study plan's decisions may have a row of their own)
                    x = Math.Min(x, buttons.Where(b => b.Y < top + height && b.Bottom > top).Select(b => b.X).DefaultIfEmpty(x).Min());
                    right = Math.Min(buttons.Max(b => b.Right), limit - FoldGap);
                }

                // the words it must stay clear of: the title, and any other text of that row (the plan's dates, a long file name).
                // A text stretches over its column; what counts is as wide as its words.
                var words = inHead.OfType<TextBlock>()
                    .Where(t => !string.IsNullOrEmpty(t.Text) && !t.GetVisualAncestors().TakeWhile(a => a != head).Any(a => a is Button))
                    .Select(t => (box: Box(t, parent), ink: t.DesiredSize.Width - t.Margin.Left - t.Margin.Right))
                    .Where(t => t.box is { } b && b.X < x && b.Y < top + height - LineLead && b.Bottom > top + LineLead)
                    .Select(t => t.box!.Value.X + Math.Min(t.box.Value.Width, t.ink)).DefaultIfEmpty(row.X).Max();
                if (words + FoldGap + width + FoldGap > x)
                {
                    // no room (Fable, 12-19: never over a word or a button, never cut): a row of its own under the header, its right
                    // edge on the page's own buttons, and the page moves down by that row
                    top = row.Bottom + FoldRowGap;
                    ownRow = FoldRowGap + height;
                    x = right + FoldGap;
                }
            }

            margin = new Thickness(0, Math.Round(top), Math.Round(Math.Max(0, parent.Bounds.Width - x + FoldGap)), 0);
        }

        if (pill.Margin != margin) pill.Margin = margin;
        if (shell is not null) shell.FoldRow = ownRow;
        _foldUnderList = ownRow > 0 && shell?.Search.ShowPanel == true;
        pill.IsHitTestVisible = !_foldUnderList;
        if (!_foldMoving) pill.Opacity = _foldUnderList ? 0 : 1;
        if (!_foldMoving) return;
        // the new page is not laid out yet: the layout pass still to come (LayoutUpdated) places the button again. It is not asked for from
        // here: a closed or minimised window is never laid out, and asking again and again would keep the program busy for good.
        if (!IsArrangeValid || !IsMeasureValid || this.GetVisualDescendants().OfType<Control>().Any(c => c.Classes.Contains("pageHead") && c.IsEffectivelyVisible && !c.IsArrangeValid)) return;
        EndFoldMove(pill);
    }

    private void EndFoldMove(Button pill)
    {
        _foldMoving = false;
        pill.Opacity = _foldUnderList ? 0 : 1;
    }

    /// <summary>However the layout goes, the button is back after this long.</summary>
    private static readonly TimeSpan FoldMoveMost = TimeSpan.FromMilliseconds(250);

    private static Rect? Box(Visual visual, Visual root)
        => visual.TranslatePoint(new Point(0, 0), root) is { } at ? new Rect(at, visual.Bounds.Size) : null;

    /// <summary>What belongs to a page that the reader or settings lies over does not count.</summary>
    private static bool IsCovered(Control control, ShellViewModel? shell)
    {
        if (shell is null) return false;
        var inReader = control.GetVisualAncestors().Any(a => a is ReaderPage);
        var inSettings = control.GetVisualAncestors().Any(a => a is SettingsPage);
        if (shell.Reader.IsOpen) return !inReader;
        if (shell.SettingsOpen) return !inSettings;
        return inReader || inSettings;
    }
}
