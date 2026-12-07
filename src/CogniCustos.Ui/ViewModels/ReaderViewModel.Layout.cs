using System;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// User test round 2 (12-06): the three columns. Any one may be collapsed (at most one at a time, so two always stay);
/// a collapsed column leaves a narrow strip that opens it again; the bars between columns are dragged to change the
/// widths and double-clicked to go back to the default; the state and the widths are kept for the next start.
/// </summary>
public sealed partial class ReaderViewModel
{
    private ReaderLayout _layout = ReaderLayout.Default;
    private Action<ReaderLayout>? _saveLayout;

    /// <summary>The view lays the columns out again.</summary>
    public event Action? LayoutChanged;

    public ReaderLayout Layout => _layout;

    /// <summary>Review B1: the columns' total width when the view last laid them out (0 before that).</summary>
    public double LastTotal { get; set; }

    /// <summary>Where the layout is kept; the kept one is applied at once.</summary>
    public void UseLayoutStore(Func<ReaderLayout> load, Action<ReaderLayout> save)
    {
        _saveLayout = save;
        try
        {
            SetLayout(load().Clean(), keep: false);
        }
        catch (Exception)
        {
            SetLayout(ReaderLayout.Default, keep: false);
        }
    }

    public bool LeftCollapsed => _layout.Collapsed == "left";
    public bool MiddleCollapsed => _layout.Collapsed == "middle";
    public bool RightCollapsed => _layout.Collapsed == "right";
    public bool LeftShown => !LeftCollapsed;
    public bool MiddleShown => !MiddleCollapsed;
    public bool RightShown => !RightCollapsed;

    public string CollapseLeftTip => Localizer.Get("Reader.Layout.CollapseLeft");
    public string CollapseMiddleTip => Localizer.Get("Reader.Layout.CollapseMiddle");
    public string CollapseRightTip => Localizer.Get("Reader.Layout.CollapseRight");
    public string ExpandLeftTip => Localizer.Get("Reader.Layout.ExpandLeft");
    public string ExpandMiddleTip => Localizer.Get("Reader.Layout.ExpandMiddle");
    public string ExpandRightTip => Localizer.Get("Reader.Layout.ExpandRight");
    public string SplitterTip => Localizer.Get("Reader.Layout.Splitter");

    /// <summary>Collapse this column; pressed again (or on its strip) it opens. Collapsing one opens any other.</summary>
    public RelayCommand ToggleColumnCommand => _toggleColumn ??= new RelayCommand((object? p) =>
    {
        if (p is not string column || column is not ("left" or "middle" or "right")) return;
        var next = _layout with { Collapsed = _layout.Collapsed == column ? string.Empty : column };
        // review B1: a side column opened again fits beside the other one, which may have grown meanwhile
        SetLayout(next.Fit(LastTotal, _layout.Collapsed), keep: true);
    });

    private RelayCommand? _toggleColumn;

    /// <summary>A drag of the bar left of the page column (or between the two columns when the page is collapsed).</summary>
    public void DragLeftBar(double newLeftWidth, double total)
    {
        if (MiddleCollapsed)
        {
            SetShare(newLeftWidth / Math.Max(1, total - 2 * ReaderLayout.Gap - ReaderLayout.Strip), keep: false);
            return;
        }

        if (LeftCollapsed) return;
        var free = total - 2 * ReaderLayout.Gap;
        var right = RightCollapsed ? ReaderLayout.Strip : _layout.Widths(total).Right;
        var max = Math.Max(ReaderLayout.MinLeft, free - right - ReaderLayout.MinMiddle);
        LastTotal = total;
        SetLayout((_layout with { LeftWidth = Math.Clamp(newLeftWidth, ReaderLayout.MinLeft, max) }).Fit(total, "left"), keep: false);
    }

    /// <summary>A drag of the bar right of the page column (or between the two columns when the page is collapsed).</summary>
    public void DragRightBar(double newRightWidth, double total)
    {
        if (MiddleCollapsed)
        {
            var both = Math.Max(1, total - 2 * ReaderLayout.Gap - ReaderLayout.Strip);
            SetShare((both - newRightWidth) / both, keep: false);
            return;
        }

        if (RightCollapsed) return;
        var free = total - 2 * ReaderLayout.Gap;
        var left = LeftCollapsed ? ReaderLayout.Strip : _layout.Widths(total).Left;
        var max = Math.Max(ReaderLayout.MinRight, free - left - ReaderLayout.MinMiddle);
        LastTotal = total;
        SetLayout((_layout with { RightWidth = Math.Clamp(newRightWidth, ReaderLayout.MinRight, max) }).Fit(total, "right"), keep: false);
    }

    /// <summary>The drag ended: keep the widths.</summary>
    public void CommitLayout() => Keep();

    /// <summary>A double-click on a bar: that side back to its default width (the share back to half).</summary>
    public void ResetBar(string bar)
    {
        if (MiddleCollapsed) SetLayout(_layout with { SplitShare = 0.5 }, keep: true);
        else if (bar == "left") SetLayout((_layout with { LeftWidth = ReaderLayout.DefaultLeft }).Fit(LastTotal, "left"), keep: true);
        else SetLayout((_layout with { RightWidth = ReaderLayout.DefaultRight }).Fit(LastTotal, "right"), keep: true);
    }

    private void SetShare(double share, bool keep) =>
        SetLayout(_layout with { SplitShare = Math.Clamp(share, 0.15, 0.85) }, keep);

    private void SetLayout(ReaderLayout layout, bool keep)
    {
        var columnChanged = layout.Collapsed != _layout.Collapsed;
        _layout = layout;
        if (columnChanged)
        {
            OnPropertyChanged(nameof(LeftCollapsed));
            OnPropertyChanged(nameof(MiddleCollapsed));
            OnPropertyChanged(nameof(RightCollapsed));
            OnPropertyChanged(nameof(LeftShown));
            OnPropertyChanged(nameof(MiddleShown));
            OnPropertyChanged(nameof(RightShown));
        }

        OnPropertyChanged(nameof(Layout));
        LayoutChanged?.Invoke();
        if (keep) Keep();
    }

    private void Keep()
    {
        try
        {
            _saveLayout?.Invoke(_layout);
        }
        catch (Exception)
        {
            // not kept: the columns stay as they are on screen
        }
    }

    private void RefreshLayoutText()
    {
        OnPropertyChanged(nameof(CollapseLeftTip));
        OnPropertyChanged(nameof(CollapseMiddleTip));
        OnPropertyChanged(nameof(CollapseRightTip));
        OnPropertyChanged(nameof(ExpandLeftTip));
        OnPropertyChanged(nameof(ExpandMiddleTip));
        OnPropertyChanged(nameof(ExpandRightTip));
        OnPropertyChanged(nameof(SplitterTip));
    }
}
