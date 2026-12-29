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

    /// <summary>Design 48, 4-9, R3: the picture itself was on the clipboard (a screenshot just taken), not a file.</summary>
    public bool Pasted { get; init; }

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
        // design 50, A7: "去设置" under an answer about mail or the portal; 12-24: under one about how early a reminder comes
        if (open is "set:mail" or "set:portal" or "set:reminders")
        {
            OpenSettingsSection(open == "set:mail" ? "Section.EmailRetrieval" : open == "set:portal" ? "Section.Portal" : "Section.Notifications");
            return;
        }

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

    /// <summary>A picture was read in this run, so the model is loaded: "第一次要加载模型" would no longer be true.</summary>
    private bool _imageWasRead;

    /// <summary>Real window 12-23, item 37: past half a minute it no longer says "可能要半分钟", and only the first picture says "第一次".</summary>
    public string ImageWaitNote(int seconds) => seconds switch
    {
        >= 30 => " " + Localizer.Get("Assistant.Image.StillReading"),
        >= 5 when !_imageWasRead => " " + Localizer.Get("Assistant.Image.FirstLoad"),
        _ => string.Empty,
    };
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
            ImageInputState.NotFound => Localizer.Get("Composer.Image.NotFound"),
            ImageInputState.NotInstalled => string.Format(Localizer.Get("Composer.Image.NotInstalled"), _imageInfo.Model.Length > 0 ? _imageInfo.Model : "qwen3-vl:2b"),
            ImageInputState.NotLocal => string.Format(Localizer.Get("Composer.Image.NotLocal"), _imageInfo.Address),
            _ => Localizer.Get("Composer.Image.Unsupported"),
        };
        ImageNoticeHasSettings = _imageInfo.State is ImageInputState.NotRunning or ImageInputState.NotFound or ImageInputState.NotInstalled or ImageInputState.NotLocal;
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
            PictureName = image.Name,
            OnlyPicture = text.Length == 0,
        };
        var pending = new ChatMessage(ChatRole.Assistant, string.Format(Localizer.Get("Assistant.Image.Reading"), 0), isPending: true)
        {
            CanCancelImage = true,
        };
        AddTurn(question, pending);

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
                               + ImageWaitNote(seconds);
            };
            timer.Start();
        }
        catch (InvalidOperationException) { /* no dispatcher (tests) */ }

        var progress = new Progress<ImageAskProgress>(p =>
        {
            if (p.Stage != ImageAskStage.Read) return;
            _imageWasRead = true;
            question.PictureText = p.Text;
            question.PictureTruncated = p.Truncated;
            // a report posted after the answer arrived must not cover it
            if (!pending.IsPending) return;
            pending.CanCancelImage = false;
            pending.Text = TurnText(pending);
            // read: from here on 「停下」 stops the answer, where 「取消识别」 stopped the reading (12-23)
            ArmStop(pending, cancel);
            TickWaiting(DateTime.Now);
        });

        var before = BeforeTurn(pending);
        AssistantReply? reply;
        try
        {
            reply = await _source.AskWithImageAsync(text, png, progress, cancel.Token, image.Name, image.Pasted).ConfigureAwait(true);
            if (pending.IsStopping && !DoneAnyway(reply))
            {
                ShowStopped(pending, text, before);
                return;
            }
        }
        catch (Exception) when (pending.IsStopping)
        {
            ShowStopped(pending, text, before);
            return;
        }
        catch (Exception ex)
        {
            reply = new AssistantReply(Localizer.Reason(ex), []);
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
        pending.SetChoices(ChoicesBesideCards(reply), PressChoice); // #19: the picture's date and the student's differ; [C12] 40, 3-2
        pending.SetTranslate(reply?.TranslateTo, TranslatorFor(reply)); // design 23, R19
        pending.ClashLine = reply?.ClashLine; // design 31, R12: under the answer, not in it
        ShowAnswer(pending, reply?.Answer ?? Localizer.Get("Assistant.NoAnswer"),
            reply is null || reply.Notes.Count == 0 ? null : string.Join("\n", reply.Notes));
        ShowCards(pending, reply); // [C12] design 22, 4.1: the card the picture put under To confirm (read again just above)
        TurnArrived(pending, reply, answered: !string.IsNullOrWhiteSpace(reply?.Answer)); // design 32, R5
    }
}
