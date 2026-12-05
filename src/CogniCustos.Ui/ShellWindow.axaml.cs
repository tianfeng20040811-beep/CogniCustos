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
            // Top-most first: the question before sending to the cloud (Escape = don't send),
            // dialog, the help panel (it opens over the reader), calendar, reader, advanced panel,
            // shell overlays.
            if (vm.Outbound.IsOpen) vm.Outbound.CancelCommand.Execute(null);
            // a mail's kept text sits over the details dialog it was opened from
            else if (vm.MailViewer.IsOpen) vm.MailViewer.Close();
            else if (vm.Dialog.IsOpen) vm.Dialog.CancelCommand.Execute(null);
            else if (vm.HelpOpen) vm.CloseFloating();
            else if (vm.Calendar.IsVisible) vm.Calendar.Close();
            else if (vm.Reader.IsOpen) vm.Reader.Close();
            else if (vm.Advanced.IsOpen) vm.Advanced.Close();
            else if (vm.IsTasksPage && !vm.SettingsOpen && vm.Tasks.CancelPending()) { }
            // the study plan: its colour panel first, then back to the month (the draft stays where it is);
            // a menu open over it closes first
            else if (vm.ShowStudyPlan && !vm.SettingsOpen && !vm.MenuOpen && !vm.IsLanguageMenuOpen && vm.StudyPlan.Colors.IsOpen)
                vm.StudyPlan.Colors.Close();
            else if (vm.ShowStudyPlan && !vm.SettingsOpen && !vm.MenuOpen && !vm.IsLanguageMenuOpen && vm.StudyPlan.Looks.IsOpen)
                vm.StudyPlan.Looks.Close();
            else if (vm.ShowStudyPlan && !vm.SettingsOpen && !vm.MenuOpen && !vm.IsLanguageMenuOpen) vm.StudyPlan.Close();
            else vm.CloseOverlays();

            e.Handled = true;
        }

        base.OnKeyDown(e);
    }
}
