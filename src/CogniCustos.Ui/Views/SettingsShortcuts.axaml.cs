using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 45, 1-7 D: Settings › 快捷键, read only. The rows come from the shell's own key bindings (<see cref="ShortcutTable"/>),
/// filled when the section is shown and again when the language changes.
/// </summary>
public partial class SettingsShortcuts : UserControl
{
    public SettingsShortcuts() => AvaloniaXamlLoader.Load(this);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Localizer.LanguageChanged += OnLanguageChanged;
        Fill();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // a static event: let go of it, or a closed window stays in memory (50 C15)
        Localizer.LanguageChanged -= OnLanguageChanged;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible) Fill();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => Fill();

    private void Fill()
    {
        if (this.FindAncestorOfType<ShellView>() is not { DataContext: ShellViewModel shell } view) return;
        if (this.FindControl<ItemsControl>("ShortcutRows") is { } rows) rows.ItemsSource = ShortcutTable.Rows(view.KeyBindings, shell);
    }
}
