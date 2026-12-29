using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// 12-24, real window: settings and close reading lie over the page, and the page stayed in use underneath: Tab from the navigation went
/// through its buttons unseen, and Space on "Confirm" wrote an entry nobody saw. What is covered is out of use until the cover is gone
/// (for a screen reader too); the keyboard goes to the cover when it was on something covered, and back to it afterwards.
/// </summary>
public sealed partial class ShellView
{
    private ShellViewModel? _coverShell;
    private IInputElement? _beforeCover;

    private void WireCoveredPages()
    {
        DataContextChanged += (_, _) => Watch();
        Watch();

        void Watch()
        {
            if (_coverShell is not null)
            {
                _coverShell.PropertyChanged -= OnCoverChanged;
                _coverShell.Reader.PropertyChanged -= OnCoverChanged;
            }

            _coverShell = DataContext as ShellViewModel;
            if (_coverShell is null) return;
            _coverShell.PropertyChanged += OnCoverChanged;
            _coverShell.Reader.PropertyChanged += OnCoverChanged;
            SyncCovered();
        }
    }

    private void OnCoverChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellViewModel.SettingsOpen) or nameof(ReaderViewModel.IsOpen)) SyncCovered();
    }

    private void SyncCovered()
    {
        if (_coverShell is not { } shell) return;
        var settings = CoverPage<SettingsPage>();
        var cover = shell.Reader.IsOpen ? CoverPage<ReaderPage>() : shell.SettingsOpen ? (Control?)settings : null;
        var keyboard = TopLevel.GetTopLevel(this)?.FocusManager;
        var now = keyboard?.GetFocusedElement();
        List<Control> covered = [.. new[] { "PageArea", "AssistantPanel" }.Select(this.FindControl<Control>).OfType<Control>()];
        if (settings is not null) covered.Add(settings);

        var lost = false;
        foreach (var part in covered)
        {
            var use = cover is null || part == cover;
            if (!use && now is Visual at && (at == part || part.IsVisualAncestorOf(at)))
            {
                _beforeCover ??= now;
                lost = true;
            }

            part.IsEnabled = use;
        }

        if (cover is not null)
        {
            if (lost) Dispatcher.UIThread.Post(() => EnterCover(cover), DispatcherPriority.Background);
            return;
        }

        var back = _beforeCover;
        _beforeCover = null;
        if (back is not null)
            Dispatcher.UIThread.Post(() =>
            {
                // only when the student has not gone elsewhere meanwhile (the navigation, another cover)
                if (keyboard?.GetFocusedElement() is Visual { IsEffectivelyVisible: true } || back is not Control { IsEffectivelyVisible: true, IsEffectivelyEnabled: true }) return;
                back.Focus();
            }, DispatcherPriority.Background);
    }

    /// <summary>The cover itself, never one of its buttons: the next Space must not press one (as in the dialogs). It takes the keyboard for
    /// this once only; a press on its empty part leaves the keyboard where it is, as before.</summary>
    private void EnterCover(Control cover)
    {
        if (!cover.IsEffectivelyVisible || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual { IsEffectivelyVisible: true }) return;
        cover.Focusable = true;
        cover.LostFocus += Left;
        cover.Focus();

        void Left(object? sender, EventArgs e)
        {
            if (cover.IsFocused) return;
            cover.LostFocus -= Left;
            cover.Focusable = false;
        }
    }

    private T? CoverPage<T>() where T : Control => this.FindControl<Grid>("RootGrid")?.Children.OfType<T>().FirstOrDefault();
}
