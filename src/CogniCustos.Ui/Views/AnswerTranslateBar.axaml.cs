using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CogniCustos.Ui.Views;

/// <summary>Design 23, R19: 「翻成中文」/「翻成英文」 under an answer that stayed in the wrong language.</summary>
public partial class AnswerTranslateBar : UserControl
{
    public AnswerTranslateBar() => AvaloniaXamlLoader.Load(this);
}
