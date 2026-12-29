using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CogniCustos.Ui.Views;

/// <summary>Design 45, 1-3 R7: Settings › 提醒设置 (Windows notifications, how long before, staying in the tray).</summary>
public partial class SettingsNotifications : UserControl
{
    public SettingsNotifications() => AvaloniaXamlLoader.Load(this);
}
