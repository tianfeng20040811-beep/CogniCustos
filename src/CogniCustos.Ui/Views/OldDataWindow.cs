using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 50, C9: the question before data of an earlier copy of the app is brought over, shown before the main window. The
/// caller does the work it is given (true: bring it over, false: start fresh); when it is done <see cref="Decided"/> is raised.
/// A copy that fails is said here and both buttons can be pressed again.
/// </summary>
public sealed class OldDataWindow : Window
{
    private readonly Func<bool, IProgress<double>, Task> _apply;
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13, IsVisible = false };
    private readonly ProgressBar _bar = new() { Minimum = 0, Maximum = 1, IsVisible = false };

    public OldDataWindow(string folder, DateTime lastUsed, Func<bool, IProgress<double>, Task> apply)
    {
        _apply = apply;
        Title = "CogniCustos";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        BringButton = Choice("Startup.OldData.Bring", true);
        FreshButton = Choice("Startup.OldData.Fresh", false);
        BringButton.Classes.Add("primary");
        BringButton.IsDefault = true;
        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = Localizer.Get("Startup.OldData.Title"), FontSize = 16, FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    Text = string.Format(Localizer.Get("Startup.OldData.Body"), folder, lastUsed.ToString("yyyy-MM-dd")),
                    TextWrapping = TextWrapping.Wrap,
                },
                _bar,
                _note,
                new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, ItemSpacing = 10, LineSpacing = 8, Children = { FreshButton, BringButton } },
            },
        };
        Opened += (_, _) => BringButton.Focus();
    }

    /// <summary>The choice is made and carried out: the main window can open.</summary>
    public event EventHandler? Decided;

    public Button BringButton { get; }

    public Button FreshButton { get; }

    /// <summary>What the window says under the question: how far the copy is, or that it failed. Empty before a choice.</summary>
    public string Note => _note.IsVisible ? _note.Text ?? string.Empty : string.Empty;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // as the window's own X: the app closes with nothing chosen and asks again next time; not while files are being copied
        if (e.Key == Key.Escape && BringButton.IsEnabled)
        {
            e.Handled = true;
            Close();
        }

        base.OnKeyDown(e);
    }

    private Button Choice(string key, bool bringOver)
    {
        var button = new Button { Content = Localizer.Get(key), Classes = { "dialog" } };
        button.Click += async (_, _) => await ChooseAsync(bringOver);
        return button;
    }

    private async Task ChooseAsync(bool bringOver)
    {
        BringButton.IsEnabled = FreshButton.IsEnabled = false;
        _bar.Value = 0;
        _bar.IsVisible = bringOver;
        Say(bringOver ? string.Format(Localizer.Get("Startup.OldData.Working"), 0) : null);
        try
        {
            await _apply(bringOver, new Progress<double>(done =>
            {
                if (!_bar.IsVisible) return;
                _bar.Value = done;
                Say(string.Format(Localizer.Get("Startup.OldData.Working"), (int)(done * 100)));
            }));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[startup] old data: " + ex.GetType().Name);
            // starting fresh copies nothing; a data folder that cannot be used is said by the window that opens next
            if (!bringOver)
            {
                Decided?.Invoke(this, EventArgs.Empty);
                return;
            }

            _bar.IsVisible = false;
            Say(Localizer.Get("Startup.OldData.Failed"));
            BringButton.IsEnabled = FreshButton.IsEnabled = true;
            BringButton.Focus();
            return;
        }

        Decided?.Invoke(this, EventArgs.Empty);
    }

    private void Say(string? text)
    {
        _note.Text = text ?? string.Empty;
        _note.IsVisible = text is not null;
    }
}
