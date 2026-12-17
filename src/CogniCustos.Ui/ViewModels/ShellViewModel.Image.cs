using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>A picture prepared for the assistant (design 07, R2): its name, size, a small preview and the PNG bytes.</summary>
public sealed class ImageAttachment
{
    public const long MaxFileBytes = 20L * 1024 * 1024;
    public const int MaxSide = 1600;

    public ImageAttachment(string name, int width, int height, byte[] png, Avalonia.Media.IImage? thumbnail = null)
    {
        Name = name;
        Width = width;
        Height = height;
        Png = png;
        Thumbnail = thumbnail;
    }

    public string Name { get; }
    public int Width { get; }
    public int Height { get; }
    public Avalonia.Media.IImage? Thumbnail { get; }
    public byte[]? Png { get; private set; }
    public string SizeText => $"{Width}×{Height}";

    /// <summary>The bytes are dropped once the turn ends (R3).</summary>
    public void Release() => Png = null;
}

/// <summary>Design 07 in the shell: attach, the reason it cannot, send with a picture, cancel reading.</summary>
public sealed partial class ShellViewModel
{
    /// <summary>
    /// C13 (design 40, section 10): an answer that opens a page. Core gives only the id ("cal:day:2026-12-11"); the calendar opens on
    /// that day with nothing else changed. An id this window does not know opens nothing.
    /// </summary>
    public void OpenFromAnswer(string? open)
    {
        const string day = "cal:day:";
        if (open is null || !open.StartsWith(day, StringComparison.Ordinal)
            || !DateTime.TryParseExact(open[day.Length..], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var date))
            return;
        Navigate(NavPage.Calendar);
        if (StudyPlan.IsOpen) StudyPlan.BackCommand.Execute(null);
        Calendar.ShowDay(date, string.Empty);
    }

    private ImageAttachment? _attachment;
    private string _imageNotice = string.Empty;
    private bool _imageNoticeHasSettings;
    private bool _readingImage;
    private ImageInputInfo _imageInfo = ImageInputInfo.Unsupported;
    private CancellationTokenSource? _imageCancel;
    private RelayCommand? _removeImage;
    private RelayCommand? _cancelImage;

    public ImageAttachment? Attachment
    {
        get => _attachment;
        private set
        {
            if (!Set(ref _attachment, value)) return;
            OnPropertyChanged(nameof(HasAttachment));
            OnPropertyChanged(nameof(AttachmentNote));
        }
    }

    public bool HasAttachment => _attachment is not null;

    // ---- user test 12-07: a sent picture, large (PictureLightbox), like the profile picture's large view ----

    private Avalonia.Media.Imaging.Bitmap? _viewedPicture;

    /// <summary>The picture shown large: decoded from the message's in-memory copy when it opens, let go when it closes.</summary>
    public Avalonia.Media.Imaging.Bitmap? ViewedPicture
    {
        get => _viewedPicture;
        private set
        {
            var old = _viewedPicture;
            if (!Set(ref _viewedPicture, value)) return;
            old?.Dispose();
            OnPropertyChanged(nameof(IsPictureViewOpen));
        }
    }

    public bool IsPictureViewOpen => _viewedPicture is not null;

    /// <summary>Shows a sent picture large; a message without one, or bytes that do not decode, opens nothing.</summary>
    public void OpenPicture(ChatMessage message)
    {
        if (message.PictureBytes is not { Length: > 0 } png) return;
        try
        {
            using var stream = new MemoryStream(png);
            ViewedPicture = new Avalonia.Media.Imaging.Bitmap(stream);
        }
        catch (Exception)
        {
            ViewedPicture = null;
        }
    }

    public void ClosePicture() => ViewedPicture = null;

    public string AttachmentNote => Localizer.Get(_imageInfo.TextGoesToCloud ? "Composer.Image.CloudNote" : "Composer.Image.LocalNote");

    public string ImageNotice
    {
        get => _imageNotice;
        private set
        {
            if (!Set(ref _imageNotice, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasImageNotice));
        }
    }

    public bool HasImageNotice => _imageNotice.Length > 0;

    public bool ImageNoticeHasSettings
    {
        get => _imageNoticeHasSettings;
        private set => Set(ref _imageNoticeHasSettings, value);
    }

    public bool IsReadingImage
    {
        get => _readingImage;
        private set => Set(ref _readingImage, value);
    }

    public RelayCommand RemoveImageCommand => _removeImage ??= new RelayCommand(() =>
    {
        Attachment?.Release();
        Attachment = null;
    });

    public RelayCommand CancelImageCommand => _cancelImage ??= new RelayCommand(() => _imageCancel?.Cancel());

    /// <summary>R7, R24: opens the panel, asks fresh whether a picture can be read, and writes the reason when not.</summary>
    public async Task<bool> PrepareImageAsync()
    {
        AssistantOpen = true;
        ImageNotice = Localizer.Get("Composer.Image.Checking");
        ImageNoticeHasSettings = false;
        try { _imageInfo = await _source.ImageInputStatusAsync().ConfigureAwait(true); }
        catch (Exception) { _imageInfo = ImageInputInfo.Unsupported; }
        OnPropertyChanged(nameof(AttachmentNote));
        if (_imageInfo.State == ImageInputState.Ready)
        {
            ImageNotice = string.Empty;
            return true;
        }

        ImageNotice = _imageInfo.State switch
        {
            ImageInputState.NotRunning => Localizer.Get("Composer.Image.NotRunning"),
            ImageInputState.NotInstalled => string.Format(Localizer.Get("Composer.Image.NotInstalled"), _imageInfo.Model.Length > 0 ? _imageInfo.Model : "qwen3-vl:2b"),
            ImageInputState.NotLocal => string.Format(Localizer.Get("Composer.Image.NotLocal"), _imageInfo.Address),
            _ => Localizer.Get("Composer.Image.Unsupported"),
        };
        ImageNoticeHasSettings = _imageInfo.State is ImageInputState.NotRunning or ImageInputState.NotInstalled or ImageInputState.NotLocal;
        return false;
    }

    /// <summary>One picture per message (R1): a new one replaces the old and says so.</summary>
    public void AttachImage(ImageAttachment image)
    {
        var replaced = _attachment is not null;
        _attachment?.Release();
        Attachment = image;
        ImageNotice = replaced ? Localizer.Get("Composer.Image.Replaced") : string.Empty;
        ImageNoticeHasSettings = false;
    }

    /// <summary>A file that is not a usable picture, or too big: said on the notice line; the attachment stays.</summary>
    public void RefuseImage(string key)
    {
        ImageNotice = Localizer.Get(key);
        ImageNoticeHasSettings = false;
    }

    /// <summary>Sending with a picture (R1, R9, R24): checks, then the question bubble, reading with a cancel, the answer.</summary>
    private async Task SubmitWithImageAsync(string text)
    {
        if (text.StartsWith('/')) { RefuseImage("Composer.Image.NoSlash"); return; }
        if (IsReadingImage) { RefuseImage("Composer.Image.Busy"); return; }
        if (!await PrepareImageAsync().ConfigureAwait(true)) return;
        var image = _attachment;
        if (image?.Png is not { } png) return;

        InputText = string.Empty;
        Attachment = null;
        var question = new ChatMessage(ChatRole.User, text.Length == 0 ? Localizer.Get("Assistant.Image.OnlyPicture") : text)
        {
            Picture = image.Thumbnail,
            // user test 12-07: a press on the small picture shows it large; the copy lives in memory only (R3, changed)
            PictureBytes = png,
        };
        Chat.Add(question);
        var pending = new ChatMessage(ChatRole.Assistant, string.Format(Localizer.Get("Assistant.Image.Reading"), 0), isPending: true)
        {
            CanCancelImage = true,
        };
        Chat.Add(pending);
        OnPropertyChanged(nameof(ChatIsEmpty));

        IsReadingImage = true;
        var cancel = _imageCancel = new CancellationTokenSource();
        var started = DateTime.Now;
        DispatcherTimer? timer = null;
        try
        {
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                if (!pending.CanCancelImage) return;
                var seconds = (int)(DateTime.Now - started).TotalSeconds;
                pending.Text = string.Format(Localizer.Get("Assistant.Image.Reading"), seconds)
                               // design 22a, G8: past 5 seconds it says why it may take a while
                               + (seconds >= 5 ? " " + Localizer.Get("Assistant.Image.FirstLoad") : string.Empty);
            };
            timer.Start();
        }
        catch (InvalidOperationException) { /* no dispatcher (tests) */ }

        var progress = new Progress<ImageAskProgress>(p =>
        {
            if (p.Stage != ImageAskStage.Read) return;
            question.PictureText = p.Text;
            question.PictureTruncated = p.Truncated;
            // a report posted after the answer arrived must not cover it
            if (!pending.IsPending) return;
            pending.CanCancelImage = false;
            pending.Text = Localizer.Get("Assistant.Thinking");
        });

        AssistantReply? reply;
        try
        {
            reply = await _source.AskWithImageAsync(text, png, progress, cancel.Token).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            reply = new AssistantReply(ex.Message, []);
        }
        finally
        {
            timer?.Stop();
            image.Release();
            IsReadingImage = false;
            _imageCancel = null;
        }

        pending.CanCancelImage = false;
        pending.InboxLink = reply?.PendingReference is not null;
        pending.SetChoices(ChoicesBesideCards(reply), Ask); // #19: the picture's date and the student's differ; [C12] 40, 3-2
        pending.SetTranslate(reply?.TranslateTo, TranslatorFor(reply)); // design 23, R19
        pending.ClashLine = reply?.ClashLine; // design 31, R12: under the answer, not in it
        ShowAnswer(pending, reply?.Answer ?? Localizer.Get("Assistant.NoAnswer"),
            reply is null || reply.Notes.Count == 0 ? null : string.Join("\n", reply.Notes));
        ShowCards(pending, reply); // [C12] design 22, 4.1: the card the picture put under To confirm (read again just above)
    }
}
