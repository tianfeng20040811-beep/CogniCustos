using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// The page surface: rubber-band selection on top of the rendered page, and the one click
/// that opens another file.
///
/// The selection is kept in *normalised* page coordinates (0..1, origin top-left) because
/// that is the only form that survives a window resize, a different zoom or a different
/// file: the service turns it into PDF points when it needs to find words in the box.
/// </summary>
public partial class ReaderPage : UserControl
{
    private Point? _dragStart;
    private ReaderViewModel? _watched;

    public ReaderPage()
    {
        InitializeComponent();

        // The page can be laid out (or a fixture can set a box) after the selection was
        // announced, so keep the band pinned to the current page geometry as well.
        LayoutUpdated += (_, _) =>
        {
            if (_watched?.HasSelection == true) DrawCommitted();
        };

        // user test 12-06 (#6): Ctrl+wheel zooms the map around the pointer; the wheel alone scrolls
        if (this.FindControl<ScrollViewer>("ReaderMapScroll") is { } mapScroll)
            mapScroll.AddHandler(PointerWheelChangedEvent, (_, e) =>
            {
                if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || Reader is not { } reader) return;
                e.Handled = true;
                // review B2 (12-07): like the page, one step per full notch; a sideways swipe is no zoom
                var direction = MapWheelStep(e.Delta.Y);
                if (direction == 0) return;
                var before = reader.MapView.Zoom;
                var after = Math.Round(Math.Clamp(before + (direction > 0 ? MindMapViewModel.ZoomStep : -MindMapViewModel.ZoomStep),
                    MindMapViewModel.MinZoom, MindMapViewModel.MaxZoom), 2);
                if (after == before) return;
                var at = e.GetPosition(mapScroll);
                var content = new Point(mapScroll.Offset.X + at.X, mapScroll.Offset.Y + at.Y);
                reader.MapView.Zoom = after;
                mapScroll.UpdateLayout();
                var k = after / before;
                mapScroll.Offset = new Vector(Math.Max(0, content.X * k - at.X), Math.Max(0, content.Y * k - at.Y));
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        // design 33, R10 and R11: a click on a second- or third-level node opens its card
        if (this.FindControl<MindMapCanvas>("ReaderMapCanvas") is { } mapCanvas)
        {
            mapCanvas.Selectable = (node, level) => Reader?.MapView.CanSelect(node, level) == true;
            mapCanvas.NodeClicked += box => Reader?.MapView.SelectNode(box.Node, box.Level);
        }

        // user test 12-06 (#14): Enter asks, Shift+Enter starts a new line
        if (this.FindControl<TextBox>("ReaderQuestion") is { } question)
            question.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
                e.Handled = true;
                if (Reader?.AskCommand is { } ask && ask.CanExecute(null)) ask.Execute(null);
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        // user test 12-06 (#4, #11): zoom and the wheel over the page
        WireZoom();
        WireLayout(); // user test round 2: the three columns

        // user test 12-06 (#16): whether the digits reach the quick actions shows on the buttons
        PageHost.GotFocus += (_, _) => { if (Reader is { } r) r.PageFocused = true; };
        PageHost.LostFocus += (_, _) => { if (Reader is { } r) r.PageFocused = false; };
    }

    private ReaderViewModel? Reader => (DataContext as ShellViewModel)?.Reader;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        WatchReader();
    }

    /// <summary>Watch the view-model so a page change (which clears the box) also hides the band.</summary>
    private void WatchReader()
    {
        if (_watched is not null)
        {
            _watched.PropertyChanged -= OnReaderPropertyChanged;
            _watched.ExchangeAdded -= OnExchangeAdded;
        }

        _watched = Reader;
        if (_watched is not null)
        {
            _watched.PropertyChanged += OnReaderPropertyChanged;
            _watched.ExchangeAdded += OnExchangeAdded;
        }

        ApplyHighlightColour();
    }

    /// <summary>Design 27, R73: the highlight colour (results and page flags) as the settings say.</summary>
    private void ApplyHighlightColour()
    {
        var hex = ViewModels.ReaderHighlights.HexOf(_watched?.HighlightColour);
        Resources["ReaderHighlight"] = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(hex));
    }

    // ---------- design 14, R6 (P3): number keys 1 to 9 run the quick actions ----------

    private TopLevel? _keyRoot;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _keyRoot = TopLevel.GetTopLevel(this);
        _keyRoot?.AddHandler(KeyDownEvent, OnRootKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _keyRoot?.RemoveHandler(KeyDownEvent, OnRootKeyDown);
        _keyRoot = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// A digit with no modifier, while the reader is open, the focus is not in a text box and nothing lies on top
    /// (the send check, a dialog, help, the avatar menu): the quick action with that number.
    /// </summary>
    private void OnRootKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ShellViewModel shell || !shell.Reader.IsOpen || !IsEffectivelyVisible || shell.Reader.MapView.IsOpen) return; // review U2
        if (e.KeyModifiers != KeyModifiers.None) return;
        var number = e.Key switch
        {
            >= Key.D1 and <= Key.D9 => e.Key - Key.D1 + 1,
            >= Key.NumPad1 and <= Key.NumPad9 => e.Key - Key.NumPad1 + 1,
            _ => 0,
        };
        if (number == 0) return;
        if (_keyRoot?.FocusManager?.GetFocusedElement() is TextBox) return;
        // review B4 (12-07): the avatar's large picture covers the reader too
        if (shell.Outbound.IsOpen || shell.Dialog.IsOpen || shell.HelpOpen || shell.Avatar.IsMenuOpen || shell.Avatar.IsViewOpen) return;
        if (shell.Reader.RunQuickByNumber(number)) e.Handled = true;
    }

    // ---------- design 14, 5.5 (P2): the map panel ----------

    /// <summary>"适应宽度": the whole picture's width into the panel.</summary>
    private void OnMapFitClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Reader is not { } reader || this.FindControl<MindMapCanvas>("ReaderMapCanvas") is not { Picture: { } picture }) return;
        var viewport = this.FindControl<ScrollViewer>("ReaderMapScroll")?.Viewport.Width ?? 0;
        reader.MapView.Fit(picture.Size.Width, viewport);
    }

    /// <summary>Design 33, R19: 「复制」 on a node card: node, points, source lines, label.</summary>
    private async void OnNodeCopyClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Reader is not { } reader || reader.MapView.CardCopyText is not { Length: > 0 } text) return;
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text);
            reader.SayNotice(CogniCustos.Ui.Localization.Localizer.Get("Reader.Result.Copied"));
        }
        catch (Exception ex)
        {
            reader.SayProblem(ex.Message);
        }
    }

    /// <summary>"存成图片": the whole map at twice the size, the "not checked" line under it, as a PNG the student places.</summary>
    private async void OnMapSaveImageClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Reader is not { } reader || reader.MapView.Root is not { } root) return;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage) return;
        try
        {
            var file = await storage.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = CogniCustos.Ui.Localization.Localizer.Get("Reader.Map.SaveImage.PickTitle"),
                SuggestedFileName = CogniCustos.Ui.Localization.Localizer.Get("Reader.Map.SaveImage.FileName") + ".png",
                DefaultExtension = "png",
                FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType("PNG") { Patterns = ["*.png"] }],
            });
            if (file is null) return;
            var png = RenderMap(root, reader.MapView.Label, reader.MapView.IsFlow, reader.MapView.FlowQuotes);
            await using (var stream = await file.OpenWriteAsync())
                await stream.WriteAsync(png);
            reader.SayNotice(string.Format(CogniCustos.Ui.Localization.Localizer.Get("Reader.Map.SaveImage.Done"), file.Name));
        }
        catch (Exception ex)
        {
            reader.SayProblem(CogniCustos.Ui.Localization.Localizer.Get("Reader.Map.SaveImage.Failed") + " " + ex.Message);
        }
    }

    /// <summary>The whole map (not the visible part) at twice the size, with the label line; for saving and for tests.</summary>
    public static byte[] RenderMap(MindMapNode root, string label, bool flow = false, IReadOnlyDictionary<int, string>? quotes = null)
    {
        var canvas = new MindMapCanvas { Root = root, Flow = flow, Quotes = quotes }; // design 33, R57: a flow is saved as drawn
        var caption = new TextBlock { Text = label, FontSize = 12, Margin = new Thickness(24, 0, 24, 16), Foreground = Avalonia.Media.Brushes.Gray };
        var panel = new StackPanel { Background = Avalonia.Media.Brushes.White, Children = { canvas, caption } };
        panel.Measure(Size.Infinity);
        panel.Arrange(new Rect(panel.DesiredSize));
        var size = panel.DesiredSize;
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(size.Width * 2), (int)Math.Ceiling(size.Height * 2)), new Vector(192, 192));
        bitmap.Render(panel);
        using var output = new MemoryStream();
        bitmap.Save(output);
        return output.ToArray();
    }

    // ---------- design 14: results in the log ----------

    /// <summary>A new result: scroll the log so its first line is in view.</summary>
    private void OnExchangeAdded(object? sender, ReaderExchange exchange)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (this.FindControl<ItemsControl>("ReaderLogList") is not { } list) return;
            var index = list.Items.IndexOf(exchange);
            if (index < 0 || list.ContainerFromIndex(index) is not Control row) return;
            row.BringIntoView(new Rect(0, 0, row.Bounds.Width, Math.Min(row.Bounds.Height, 40)));
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>复制: a text result as it is; a map as the outline plus the "not checked" line.</summary>
    private async void OnResultCopyClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ReaderExchange exchange || Reader is not { } reader) return;
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, exchange.CopyText);
            reader.SayNotice(CogniCustos.Ui.Localization.Localizer.Get("Reader.Result.Copied"));
        }
        catch (Exception ex)
        {
            reader.SayProblem(ex.Message);
        }
    }

    /// <summary>导出: the outline as a Markdown file the student places (UTF-8 with BOM, like the review sheet).</summary>
    private async void OnMapExportClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        // design 27, R45: every result exports; .txt first and the default, .md second; the chosen extension decides
        if ((sender as Control)?.DataContext is not ReaderExchange exchange || Reader is not { } reader) return;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage) return;
        var bare = System.IO.Path.GetFileNameWithoutExtension(exchange.DocumentTitle);
        var name = CogniCustos.Ui.Localization.Localizer.Get(exchange.IsMap ? "Reader.Map.Export.FileName" : "Reader.Export.FileName") + "_" + bare + "_p" + exchange.Page;
        foreach (var c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        try
        {
            var file = await storage.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = CogniCustos.Ui.Localization.Localizer.Get(exchange.IsMap ? "Reader.Map.Export.PickTitle" : "Reader.Export.PickTitle"),
                SuggestedFileName = name + ".txt",
                DefaultExtension = "txt",
                // design 33, R37: .txt (still the default), Word (.docx), Markdown (.md)
                FileTypeChoices = ReaderDocx.SaveTypes()
                    .Select(t => new Avalonia.Platform.Storage.FilePickerFileType(t.Name) { Patterns = [t.Pattern] }).ToList(),
            });
            if (file is null) return;
            if (file.Name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                // R38: the whole package first, then one write; a seekable stream is cut to what was written
                var docx = DocxWriter.Write(ReaderDocx.Blocks(exchange, exchange.ShowHighlights, DateTime.Today));
                await using (var stream = await file.OpenWriteAsync())
                {
                    await stream.WriteAsync(docx);
                    if (stream.CanSeek) stream.SetLength(stream.Position);
                }

                reader.SayNotice(string.Format(CogniCustos.Ui.Localization.Localizer.Get("Reader.Map.Export.Done"), file.Name));
                return;
            }

            var markdown = file.Name.EndsWith(".md", StringComparison.OrdinalIgnoreCase);
            await using (var stream = await file.OpenWriteAsync())
            await using (var writer = new System.IO.StreamWriter(stream, new System.Text.UTF8Encoding(true)))
            {
                await writer.WriteAsync(markdown ? ReaderExport.Md(exchange, DateTime.Today) : ReaderExport.Txt(exchange, DateTime.Today));
            }

            reader.SayNotice(string.Format(CogniCustos.Ui.Localization.Localizer.Get("Reader.Map.Export.Done"), file.Name));
        }
        catch (Exception ex)
        {
            reader.SayProblem(CogniCustos.Ui.Localization.Localizer.Get("Reader.Map.Export.Failed") + " " + ex.Message);
        }
    }

    private void OnReaderPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ReaderViewModel.HighlightColour)) ApplyHighlightColour();
        if (e.PropertyName is nameof(ReaderViewModel.HasSelection))
        {
            // a selection can also be set without a drag (fixtures, tests): keep the band honest
            if (_watched?.HasSelection == true) DrawCommitted();
            else HideBand();
            return;
        }

        // a new page means new pixel geometry: put the box back where it now belongs
        if (e.PropertyName is nameof(ReaderViewModel.HasPage) or nameof(ReaderViewModel.CurrentPage))
        {
            if (_watched?.HasSelection == true) DrawCommitted();
            else HideBand();
        }
    }

    // ---------- design 27, R3: renaming a page in the contents ----------

    /// <summary>F2 on the contents renames the page on screen.</summary>
    private void OnContentsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F2 || e.KeyModifiers != KeyModifiers.None || Reader is not { } reader) return;
        if (_keyRoot?.FocusManager?.GetFocusedElement() is TextBox) return;
        reader.RenameCurrentPage();
        e.Handled = true;
    }

    private void OnPageRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ReaderPageRow row || row.IsEditing) return;
        row.BeginRename();
        e.Handled = true;
    }

    /// <summary>Enter keeps the name, Esc leaves it as it was.</summary>
    private void OnPageNameKeyDown(object? sender, KeyEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ReaderPageRow row) return;
        if (e.Key == Key.Enter) { row.CommitRename(); e.Handled = true; }
        else if (e.Key == Key.Escape) { row.CancelRename(); e.Handled = true; }
    }

    private void OnPageNameLostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ReaderPageRow row) row.CommitRename();
    }

    /// <summary>The box takes the focus as it appears, with its text selected.</summary>
    private void OnPageNameBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty || sender is not TextBox box || !box.IsVisible) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        });
    }

    private void OnOpenFileClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell)
            _ = DocumentPicker.OpenIntoReaderAsync(shell, TopLevel.GetTopLevel(this));
    }

    // ---------- rubber band ----------

    private void OnPagePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Reader?.HasPage != true) return;
        if (!e.GetCurrentPoint(PageHost).Properties.IsLeftButtonPressed) return;

        _dragStart = e.GetPosition(PageHost);
        e.Pointer.Capture(PageHost);
        HideBand();
        Reader.ClearSelection();
    }

    private void OnPagePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start) return;
        DrawBand(start, e.GetPosition(PageHost));
    }

    private void OnPagePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragStart is not { } start) return;
        _dragStart = null;
        e.Pointer.Capture(null);

        var end = e.GetPosition(PageHost);

        // a click, not a box: drop the selection and the band
        if (Math.Abs(end.X - start.X) < 4 || Math.Abs(end.Y - start.Y) < 4)
        {
            HideBand();
            Reader?.ClearSelection();
            return;
        }

        DrawBand(start, end);

        var (ax, ay) = ToNormalised(start);
        var (bx, by) = ToNormalised(end);
        Reader?.SelectRectangle(ax, ay, bx, by);
        // user test 12-06 (#16): the keyboard goes to the page, so 1, 2, 3 run the quick actions instead of typing
        PageHost.Focus();
        Reader?.ShowKeyNumbers();
    }

    // ---------- page geometry ----------
    //
    // Avalonia already letterboxes for us: with Stretch=Uniform the Image control's own Bounds
    // *is* the drawn rectangle, offset inside the host. So the page rect in host coordinates is
    // (image origin, image size) — no scaling maths, and no chance of mixing two coordinate
    // spaces (which is what made an earlier version shift every selection to the left).

    /// <summary>The drawn page, in the coordinates the pointer events use (the host).</summary>
    private bool TryPageRect(out Rect page)
    {
        page = default;
        if (PageImage.Source is not Bitmap) return false;

        var origin = PageImage.TranslatePoint(new Point(0, 0), PageHost);
        if (origin is null) return false;

        page = new Rect(origin.Value, PageImage.Bounds.Size);
        return page.Width > 0.5 && page.Height > 0.5;
    }

    /// <summary>Window point → fraction of the page.</summary>
    private (double X, double Y) ToNormalised(Point point)
    {
        if (!TryPageRect(out var page)) return (0, 0);

        return (Math.Clamp((point.X - page.X) / page.Width, 0, 1),
                Math.Clamp((point.Y - page.Y) / page.Height, 0, 1));
    }

    /// <summary>Fraction of the page → window point.</summary>
    private Point ToViewPoint(double x, double y)
    {
        if (!TryPageRect(out var page)) return default;
        return new Point(page.X + x * page.Width, page.Y + y * page.Height);
    }

    private void DrawCommitted()
    {
        if (_watched is null || PageImage.Source is not Bitmap) return;

        var (x0, y0, x1, y1) = _watched.Selection;
        DrawBand(ToViewPoint(x0, y0), ToViewPoint(x1, y1));
    }

    private void DrawBand(Point a, Point b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        var width = Math.Abs(b.X - a.X);
        var height = Math.Abs(b.Y - a.Y);

        // LayoutUpdated calls this on every pass; only touch the band when it really moved,
        // otherwise writing Width/Height would schedule another layout forever.
        if (SelectionBand.IsVisible
            && Math.Abs(Canvas.GetLeft(SelectionBand) - x) < 0.5
            && Math.Abs(Canvas.GetTop(SelectionBand) - y) < 0.5
            && Math.Abs(SelectionBand.Width - width) < 0.5
            && Math.Abs(SelectionBand.Height - height) < 0.5)
        {
            return;
        }

        Canvas.SetLeft(SelectionBand, x);
        Canvas.SetTop(SelectionBand, y);
        SelectionBand.Width = width;
        SelectionBand.Height = height;
        SelectionBand.IsVisible = true;
    }

    private void HideBand()
    {
        SelectionBand.IsVisible = false;
        SelectionBand.Width = 0;
        SelectionBand.Height = 0;
    }
}
