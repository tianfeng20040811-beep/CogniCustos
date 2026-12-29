using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>Design 45, 1-4 (R7): the notice about old files with a key that is not encrypted. Esc takes back the first press.</summary>
public partial class OldKeyFilesNotice : UserControl
{
    public OldKeyFilesNotice()
    {
        AvaloniaXamlLoader.Load(this);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape || DataContext is not OldKeyFilesViewModel { Armed: true } files) return;
            files.CancelCommand.Execute(null);
            e.Handled = true;
        });
    }
}
