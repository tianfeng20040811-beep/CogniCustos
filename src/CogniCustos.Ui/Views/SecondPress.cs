using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace CogniCustos.Ui.Views;

/// <summary>
/// 53 #11 for the whole window (Fable, 12-17 06:20): a double click does it once. The first press often changes what is under the
/// mouse: it opens another page, takes a card away, opens a dialog or turns a button into its confirmation, and the second press
/// of the same double click then presses whatever came there. So a press with a click count of 2 or more is passed on only when
/// it lands on what the first press pressed: the same control standing for the same thing, or a control drawn again in place of
/// it (the first one has left the window) for the same command and the same thing. Two cases are not the same (line D, 待定
/// 889–895): a first control that is still there, only hidden, was swapped for a confirmation button bound to the same command;
/// and a control the first press turned red (the danger style) is now that confirmation. Nothing pressable at both presses (text,
/// a blank place, a text box) is the same, so a double click there still selects a word; nothing pressable after a button is not:
/// the second press would close, through its backdrop, what the first one opened (the mail report, a mail, the saved list). The
/// same button pressed twice (the calendar's next month) still counts twice. Caught once for the whole shell, before the controls
/// see it (tunnel).
/// </summary>
internal static class SecondPress
{
    /// <summary>What a press pressed: the control, the thing it stood for, what it would do, and whether it was a confirmation.</summary>
    private sealed record Pressed(Control Control, object? Item, ICommand? Command, object? Parameter, bool Confirms);

    public static void Watch(Control root)
    {
        Pressed? first = null;
        root.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            var now = PressedAt(e.Source as Visual);
            if (e.ClickCount < 2)
            {
                first = now;
                return;
            }

            if (!Same(first, now)) e.Handled = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>The nearest control that can be pressed, at or above the point pressed (a text box takes the answer of the control it is in).</summary>
    private static Pressed? PressedAt(Visual? hit)
    {
        for (var visual = hit; visual is not null; visual = visual.GetVisualParent())
        {
            switch (visual)
            {
                case Button button: // ToggleButton, CheckBox, RadioButton, RepeatButton and ToggleSwitch are buttons too
                    return new Pressed(button, button.DataContext, button.Command, button.CommandParameter, button.Classes.Contains("danger"));
                case MenuItem item:
                    return new Pressed(item, item.DataContext, item.Command, item.CommandParameter, false);
                case ListBoxItem or ComboBox or TabItem or TreeViewItem or Slider: // a ComboBoxItem is a ListBoxItem
                    var control = (Control)visual;
                    return new Pressed(control, control.DataContext, null, null, false);
            }
        }

        return null;
    }

    private static bool Same(Pressed? first, Pressed? now)
    {
        if (first is null || now is null) return first is null && now is null;
        if (ReferenceEquals(first.Control, now.Control))
            return SameThing(first.Item, now.Item) && (first.Confirms || !now.Confirms);

        // drawn again in its place (a list redrawn under the mouse): the first control has left the window
        return first.Command is not null && ReferenceEquals(first.Command, now.Command) && SameThing(first.Parameter, now.Parameter)
               && TopLevel.GetTopLevel(first.Control) is null;
    }

    /// <summary>The same object; a text or a number by its value. Two cards that read alike are still two cards.</summary>
    private static bool SameThing(object? a, object? b) => ReferenceEquals(a, b) || (a is string or ValueType && Equals(a, b));
}
