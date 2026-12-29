using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 46, 2-2 (R2): a search result opened on its page is scrolled into view and outlined for two seconds in
/// the accent colour, then the outline goes. One row is outlined at a time: a new one takes the outline over.
/// Every row that can be outlined carries its outline in its template: a child <c>Border.revealFrame</c>, transparent
/// until the row has the <see cref="Class"/> class, so the row does not move or change size and nothing blinks.
/// An outline on the window's adorner layer was tried first: it showed in the test window but not in the real one,
/// where the page sits in a Viewbox (12-17 real-window check).
/// </summary>
public static class RevealFrame
{
    /// <summary>How long the outline stays (R2: 2 s).</summary>
    public static TimeSpan Duration { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>The class an outlined row carries while the outline is on (tests look for it).</summary>
    public const string Class = "revealed";

    /// <summary>How many times to look again while the page lays its rows out.</summary>
    private const int Tries = 6;

    /// <summary>Room kept above and below the row when the list scrolls to it, so it does not sit on the edge.</summary>
    private const double Room = 80;

    private static Control? _current;
    private static DispatcherTimer? _timer;

    /// <summary>How long until the outline goes, while one is on; null otherwise (tests: the headless dispatcher runs no timers).</summary>
    public static TimeSpan? Armed => _timer is { IsEnabled: true } timer ? timer.Interval : null;

    /// <summary>
    /// Once the page has laid out: find the control called <paramref name="name"/> under <paramref name="root"/>
    /// whose data is <paramref name="row"/> (any data when null: a part of the page that is not a list row), scroll
    /// it into view and outline it.
    /// </summary>
    public static void Show(Control root, string name, object? row) => Post(root, name, row, Tries);

    private static void Post(Control root, string name, object? row, int left) =>
        Dispatcher.UIThread.Post(() => Find(root, name, row, left), DispatcherPriority.Background);

    private static void Find(Control root, string name, object? row, int left)
    {
        var target = root.GetVisualDescendants().OfType<Control>().FirstOrDefault(c =>
            c.Name == name && (row is null || ReferenceEquals(c.DataContext, row)) && c.IsEffectivelyVisible);
        if (target is null || target.Bounds.Height <= 0)
        {
            if (left > 1) Post(root, name, row, left - 1);
            return;
        }

        Outline(target);
    }

    /// <summary>Scroll <paramref name="target"/> into view and outline it for <see cref="Duration"/>.</summary>
    public static void Outline(Control target)
    {
        Clear();
        // the room shrinks to what the list shows, so a short list still shows the whole row (12-19: a 143 px day list
        // cut the 47th row by 3 px when the room asked for 66 + 2 x 80)
        var room = Room;
        if (target.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() is { Viewport.Height: > 0 } scroll)
            room = Math.Clamp((scroll.Viewport.Height - target.Bounds.Height) / 2, 0, Room);
        target.BringIntoView(new Rect(target.Bounds.Size).Inflate(new Thickness(0, room)));
        target.Classes.Add(Class);
        _current = target;

        _timer = new DispatcherTimer { Interval = Duration };
        _timer.Tick += (_, _) => Clear();
        _timer.Start();
    }

    /// <summary>The row's template has its outline (a child Border.revealFrame), drawn by the style.</summary>
    public static bool HasOwnFrame(Control target) =>
        target.GetVisualChildren().OfType<Border>().Any(b => b.Classes.Contains("revealFrame"));

    /// <summary>Take the outline off (the timer ran out, or another row is outlined).</summary>
    public static void Clear()
    {
        _timer?.Stop();
        _timer = null;
        if (_current is not { } control) return;
        _current = null;
        control.Classes.Remove(Class);
    }
}
