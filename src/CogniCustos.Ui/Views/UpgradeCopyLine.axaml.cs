using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CogniCustos.Ui.Views;

/// <summary>Beside a clear: the copy from before an upgrade still has what was cleared (<see cref="ViewModels.UpgradeCopyNotice"/>).</summary>
public partial class UpgradeCopyLine : UserControl
{
    public UpgradeCopyLine() => AvaloniaXamlLoader.Load(this);
}
