using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CogniCustos.Ui.Views;

/// <summary>Design 31 (ruling 6): the plan page's material suggestions, opened from 「资料建议」 at the end of the legend row.</summary>
public partial class PlanMaterialsPanel : UserControl
{
    public PlanMaterialsPanel() => AvaloniaXamlLoader.Load(this);
}
