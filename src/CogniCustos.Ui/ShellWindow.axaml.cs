using Avalonia.Input;
using Avalonia.Markup.Xaml;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui;

public sealed partial class ShellWindow : LocalizedWindow
{
    public ShellWindow()
    {
        InitializeComponent();
        DataContext = new ShellViewModel();
        WindowSizing.FitToScreen(this);
    }

    public ShellWindow(ShellViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        WindowSizing.FitToScreen(this);
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Escape is handled at the window level on purpose: right after launch nothing
    /// has focus, so a key handler on the view would never see the key.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is ShellViewModel vm)
        {
            // the order lives in the view model, shared with the real program's window (design 08, U7)
            vm.CloseTopmost();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }
}
