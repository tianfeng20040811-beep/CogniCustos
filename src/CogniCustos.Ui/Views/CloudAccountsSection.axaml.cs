using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 45, 1-4 (R3): the cloud accounts on Settings › 模型配置. Here only what needs the controls: Enter in a box saves, Esc gives up the
/// form or a removal asked for once, and focus goes into the form and back to the button it was opened from.
/// </summary>
public partial class CloudAccountsSection : UserControl
{
    private CloudAccountsViewModel? _wired;

    public CloudAccountsSection()
    {
        AvaloniaXamlLoader.Load(this);
        DataContextChanged += (_, _) => Wire(DataContext as CloudAccountsViewModel);
        AddHandler(KeyDownEvent, OnKey);
    }

    private void Wire(CloudAccountsViewModel? accounts)
    {
        if (ReferenceEquals(accounts, _wired)) return;
        if (_wired is not null)
        {
            _wired.FormOpened -= OnFormOpened;
            _wired.FormClosed -= OnFormClosed;
        }

        _wired = accounts;
        if (accounts is null) return;
        accounts.FormOpened += OnFormOpened;
        accounts.FormClosed += OnFormClosed;
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_wired is not { } accounts || e.Handled) return;
        var inForm = e.Source is Avalonia.Visual v && this.FindControl<Border>("CloudAccountForm") is { } form && form.IsVisualAncestorOf(v);
        if (e.Key == Key.Enter && inForm && e.Source is TextBox)
        {
            accounts.SaveCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (inForm)
            {
                accounts.CloseFormCommand.Execute(null);
                e.Handled = true;
            }
            else if (accounts.Disarm()) e.Handled = true;
        }
    }

    // both after the layout has the form (or the buttons) on screen
    private void OnFormOpened(bool atKey) => Dispatcher.UIThread.Post(() =>
    {
        if (this.FindControl<TextBox>(atKey ? "AccountFormKey" : "AccountFormName") is not { IsEffectivelyVisible: true } box) return;
        this.FindControl<Border>("CloudAccountForm")?.BringIntoView();
        box.Focus();
        box.CaretIndex = box.Text?.Length ?? 0;
    }, DispatcherPriority.Background);

    private void OnFormClosed(string? account) => Dispatcher.UIThread.Post(() =>
    {
        var button = account is null
            ? this.FindControl<Button>("CloudAccountAdd")
            : this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "AccountEdit" && (b.DataContext as CloudAccountRow)?.Id == account);
        if (button is { IsEffectivelyVisible: true }) button.Focus();
    }, DispatcherPriority.Background);
}
