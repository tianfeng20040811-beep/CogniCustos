using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CogniCustos.Ui.Views;

/// <summary>
/// The calendar as a page of the shell (month on the left, the selected day on the right).
/// The only code here is the switch to compact day cells when the month gets narrow.
/// </summary>
public sealed partial class CalendarPage : UserControl
{
    /// <summary>Below this month-card width a day cell shows a count instead of titles.</summary>
    public const double CompactBelow = 560;

    public CalendarPage()
    {
        AvaloniaXamlLoader.Load(this);

        var root = this.FindControl<Grid>("CalendarRoot");
        var month = this.FindControl<Border>("MonthCard");
        if (root is null || month is null) return;

        month.SizeChanged += (_, e) => root.Classes.Set("compact", e.NewSize.Width < CompactBelow);
    }
}
