using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 45, 1-4 (R4): which model is asked first, above the assistant's input box. The wheel over the closed box does nothing: a
/// scroll of the conversation that ends on it must not send the next question to another service.
/// </summary>
public partial class CloudAccountPicker : UserControl
{
    public CloudAccountPicker()
    {
        AvaloniaXamlLoader.Load(this);
        this.FindControl<ComboBox>("CloudAccountPickerBox")!.AddHandler(PointerWheelChangedEvent, (sender, e) =>
        {
            if (sender is ComboBox { IsDropDownOpen: false }) e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }
}
