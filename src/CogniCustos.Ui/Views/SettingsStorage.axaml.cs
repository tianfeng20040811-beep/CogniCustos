using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CogniCustos.Ui.Views;

/// <summary>Design 45, 1-7 A: Settings › 存储与数据. Everything is bound; the shell counts the sizes and does the clears.</summary>
public partial class SettingsStorage : UserControl
{
    public SettingsStorage() => AvaloniaXamlLoader.Load(this);
}
