using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// The calendar as a page of the shell (month on the left, the selected day on the right).
/// The code here switches to compact day cells when the month gets narrow, outlines a search result's row, and reports a typed date the picker could not read.
/// </summary>
public sealed partial class CalendarPage : UserControl
{
    private CalendarViewModel? _calendar;

    /// <summary>Below this month-card width a day cell shows a count instead of titles.</summary>
    public const double CompactBelow = 560;

    /// <summary>Below this month-card height a compact day cell has one line under its number, not two.</summary>
    public const double ShortBelow = 470;

    public CalendarPage()
    {
        AvaloniaXamlLoader.Load(this);
        DataContextChanged += (_, _) => Hook();

        var root = this.FindControl<Grid>("CalendarRoot");
        var month = this.FindControl<Border>("MonthCard");
        if (root is null || month is null) return;

        month.SizeChanged += (_, e) =>
        {
            root.Classes.Set("compact", e.NewSize.Width < CompactBelow);
            root.Classes.Set("short", e.NewSize.Height < ShortBelow);
        };
        WireDayPanel();
    }

    private void Hook()
    {
        if (_calendar is not null) _calendar.RevealRequested -= OnRevealRequested;
        _calendar = (DataContext as ShellViewModel)?.Calendar;
        if (_calendar is not null) _calendar.RevealRequested += OnRevealRequested;
    }

    /// <summary>Design 46, 2-2: a search result's row, scrolled into view and outlined for two seconds.</summary>
    private void OnRevealRequested(CalendarDayRow row) => RevealFrame.Show(this, "DayRevealRoot", row);

    /// <summary>
    /// 12-24, real window at its smallest: the form under the day's entries left them half a row. While the entries have room they scroll
    /// alone and the form stays in sight, as before; in a short window the column gets the height it needs and scrolls as a whole.
    /// </summary>
    private void WireDayPanel()
    {
        if (this.FindControl<ScrollViewer>("DayPanelScroll") is not { } scroll || this.FindControl<Grid>("DayPanelRows") is not { } rows
            || this.FindControl<Control>("DayHead") is not { } head || this.FindControl<Control>("DayForm") is not { } form
            || this.FindControl<ItemsControl>("DayEntriesList") is not { } entries) return;
        scroll.SizeChanged += (_, _) => Fit();
        head.SizeChanged += (_, _) => Fit();
        form.SizeChanged += (_, _) => Fit();
        entries.SizeChanged += (_, _) => Fit();

        // the pencil puts an entry into the form: the form is what the student came for, so a column that scrolls goes there, and back when it is done
        CalendarViewModel? watched = null;
        var editing = false;
        DataContextChanged += (_, _) =>
        {
            if (watched is not null) watched.PropertyChanged -= FormMode;
            watched = (DataContext as ShellViewModel)?.Calendar;
            if (watched is not null) watched.PropertyChanged += FormMode;
        };

        void FormMode(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(CalendarViewModel.IsEditing) || watched is not { } calendar) return;
            var was = editing;
            editing = calendar.IsEditing;
            if (!editing && !was) return;   // said again without a change (a new day, a refresh): the place in the column stays
            // after the layout: the form's own height changes with it
            Avalonia.Threading.Dispatcher.UIThread.Post(() => scroll.Offset = new Avalonia.Vector(0, editing ? scroll.Extent.Height : 0), Avalonia.Threading.DispatcherPriority.Background);
        }

        void Fit()
        {
            var list = entries.Bounds.Height + DayListMargins;
            var need = head.Bounds.Height + form.Bounds.Height + Math.Min(list, DayListLeast);
            var height = Math.Max(scroll.Bounds.Height, Math.Ceiling(need));
            if (Math.Abs((double.IsNaN(rows.Height) ? 0 : rows.Height) - height) >= 1) rows.Height = height;
            rows.Margin = new Avalonia.Thickness(0, 0, height > scroll.Bounds.Height + 0.5 ? BarRoom : 0, 0);
        }
    }

    /// <summary>The space above and below the day's entries (CalendarPage.axaml), and the least they get: two entries.
    /// Less than in the course version: this form also has the place and the kind, and the column must not scroll in a 1280×672 window.</summary>
    private const double DayListMargins = 24;
    private const double DayListLeast = 140;

    /// <summary>The scroll bar's own room beside the column, so that it does not lie on the buttons.</summary>
    private const double BarRoom = 12;

    private void OnDateError(object? sender, CalendarDatePickerDateValidationErrorEventArgs e)
    {
        // "12月25日", "25 Dec": read here, the box itself only knows its own format (12-23)
        if (sender is CalendarDatePicker { } box && DateWords.Read(e.Text, DateTime.Today) is { } day)
        {
            box.SelectedDate = day;
            return;
        }

        (DataContext as ShellViewModel)?.Calendar.ReportBadDate(e.Text);
    }
}
