using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CogniCustos.Ui.Views;

/// <summary>Design 32, R16: the picture line, where the proposals stand and the grey buttons of a message loaded from what was saved.</summary>
public partial class StoredMessageParts : UserControl
{
    public StoredMessageParts() => AvaloniaXamlLoader.Load(this);
}
