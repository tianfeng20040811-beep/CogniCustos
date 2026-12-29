using System.ComponentModel;
using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 47, 3-3. Enter adds the word typed. In the covered test the keyboard goes with the card: 「看要点」, then 「再看」 (pressing twice by
/// mistake then only brings a card back). Copying and saving a file need a window, which is why those two steps are here.
/// </summary>
public partial class QuickCardsView : UserControl
{
    private QuickCardsViewModel? _cards;
    private string _shown = string.Empty;

    public QuickCardsView()
    {
        AvaloniaXamlLoader.Load(this);
        foreach (var box in new[] { "CardsOwn", "CardsOther" })
            this.FindControl<TextBox>(box)!.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || _cards is not { IsChoosing: true } cards) return;
                e.Handled = true;
                cards.AddWordCommand.Execute(null);
                this.FindControl<TextBox>("CardsOwn")!.Focus();
            };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_cards is not null) _cards.PropertyChanged -= OnChanged;
        _cards = (DataContext as ShellViewModel)?.Study.Cards;
        if (_cards is not null) _cards.PropertyChanged += OnChanged;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not QuickCardsViewModel cards || !string.IsNullOrEmpty(e.PropertyName)) return;
        var now = cards.IsCovered ? "covered " + cards.TestCount : cards.IsUncovered ? "shown " + cards.TestCount : cards.IsTested ? "tested" : string.Empty;
        if (now == _shown) return;
        _shown = now;
        if (now.Length == 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsEffectivelyVisible) return;
            this.FindControl<Button>(cards.IsCovered ? "CardsShowLine" : cards.IsUncovered ? "CardsAgain" : "CardsTestAgain")?.Focus();
        }, DispatcherPriority.Loaded);
    }

    private async void OnCopyClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: QuickCardRow row } || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        try
        {
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, row.CopyText);
            row.SayCopied();
        }
        catch (Exception)
        {
            // another program holds the clipboard: the button keeps its first words, and nothing claims to be copied
        }
    }

    private async void OnExportClicked(object? sender, RoutedEventArgs e)
    {
        if (_cards is not { } cards || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage) return;
        try
        {
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Localizer.Get("Cards.Export.PickTitle"),
                SuggestedFileName = Localizer.Get("Cards.Export.FileName") + "_" + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".md",
                DefaultExtension = "md",
                FileTypeChoices = [new FilePickerFileType("Markdown") { Patterns = ["*.md"] }, new FilePickerFileType("Text") { Patterns = ["*.txt"] }],
            });
            if (file is null) return;
            await using (var stream = await file.OpenWriteAsync())
            await using (var writer = new System.IO.StreamWriter(stream, new UTF8Encoding(true)))
                await writer.WriteAsync(cards.BuildExport());
            cards.SayExported(file.Name);
        }
        catch (Exception ex)
        {
            cards.SayExportFailed(ex.Message);
        }
    }
}
