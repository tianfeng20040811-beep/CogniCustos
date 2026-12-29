using Avalonia.Media.Imaging;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 08, 5.1: the round picture at the top of the navigation and its small menu. The bytes go file → data source
/// → here only; the original file's name and path are never kept.
/// </summary>
public sealed class AvatarViewModel : ObservableObject
{
    private readonly IShellDataSource _source;
    private readonly Action<string> _notify;
    private Bitmap? _image;
    private bool _hasStoredFile;
    private bool _menuOpen;

    public AvatarViewModel(IShellDataSource source, Action<string> notify)
    {
        _source = source;
        _notify = notify;
        ToggleMenuCommand = new RelayCommand(() => IsMenuOpen = !IsMenuOpen);
        RemoveCommand = new RelayCommand(Remove);
        Reload();
    }

    public Bitmap? Image
    {
        get => _image;
        private set
        {
            var old = _image;
            if (!Set(ref _image, value)) return;
            old?.Dispose();
            OnPropertyChanged(nameof(HasImage));
            OnPropertyChanged(nameof(NoImage));
            OnPropertyChanged(nameof(IsBroken));
            OnPropertyChanged(nameof(ChooseLabel));
        }
    }

    public bool HasImage => _image is not null;
    public bool NoImage => _image is null;

    /// <summary>Bytes exist, even when they cannot be decoded.</summary>
    public bool HasStoredFile
    {
        get => _hasStoredFile;
        private set
        {
            if (!Set(ref _hasStoredFile, value)) return;
            OnPropertyChanged(nameof(IsBroken));
            OnPropertyChanged(nameof(ChooseLabel));
        }
    }

    /// <summary>A9: a stored file that cannot be opened: the default icon, a line saying so, and a way to remove it.</summary>
    public bool IsBroken => _hasStoredFile && _image is null;

    public bool IsMenuOpen
    {
        get => _menuOpen;
        set => Set(ref _menuOpen, value);
    }

    public string Tip => Localizer.Get("Avatar.Tip");
    public string Note => Localizer.Get("Avatar.Menu.Note");
    public string BrokenText => Localizer.Get("Avatar.Menu.Broken");
    public string ChooseLabel => Localizer.Get(_hasStoredFile ? "Avatar.Menu.Change" : "Avatar.Menu.Choose");
    public string RemoveLabel => Localizer.Get("Avatar.Menu.Remove");

    public RelayCommand ToggleMenuCommand { get; }
    public RelayCommand RemoveCommand { get; }

    // ---- user test 12-06 (#3, then the user's follow-up): the picture large, over a dark layer (AvatarLightbox) ----

    private bool _viewOpen;

    public bool IsViewOpen
    {
        get => _viewOpen;
        set => Set(ref _viewOpen, value);
    }

    public string ViewLabel => Localizer.Get("Avatar.Menu.View");

    /// <summary>"256 × 256 像素": the stored picture's real size.</summary>
    public string ViewSizeText => _image is { } b
        ? string.Format(Localizer.Get("Avatar.View.Size"), b.PixelSize.Width, b.PixelSize.Height)
        : string.Empty;

    /// <summary>User test round 3 (12-07): below this many pixels a side, the large view suggests a sharper picture.</summary>
    public const int ClearPixels = 512;

    public bool IsSmallPicture => _image is { } b && Math.Min(b.PixelSize.Width, b.PixelSize.Height) < ClearPixels;

    /// <summary>"这张图只有 338×338 像素，换一张更清楚的照片会更好看".</summary>
    public string SmallPictureText => _image is { } b && IsSmallPicture
        ? string.Format(Localizer.Get("Avatar.View.Small"), b.PixelSize.Width, b.PixelSize.Height)
        : string.Empty;

    public RelayCommand ViewCommand => _view ??= new RelayCommand(() =>
    {
        IsMenuOpen = false;
        OnPropertyChanged(nameof(ViewSizeText));
        OnPropertyChanged(nameof(IsSmallPicture));
        OnPropertyChanged(nameof(SmallPictureText));
        IsViewOpen = _image is not null;
    });

    public RelayCommand CloseViewCommand => _closeView ??= new RelayCommand(() => IsViewOpen = false);

    private RelayCommand? _view;
    private RelayCommand? _closeView;

    private RelayCommand? _rotateLeft;
    private RelayCommand? _rotateRight;

    /// <summary>Design 21, Y6: 「向左转」 in the large view, 90 degrees counter-clockwise; the stored picture is saved again.</summary>
    public RelayCommand RotateLeftCommand => _rotateLeft ??= new RelayCommand(() => Rotate(8));

    /// <summary>Design 21, Y6: 「向右转」, 90 degrees clockwise.</summary>
    public RelayCommand RotateRightCommand => _rotateRight ??= new RelayCommand(() => Rotate(6));

    private void Rotate(int orientation)
    {
        if (_image is not { } current) return;
        string? failure;
        try
        {
            using var turned = AvatarImage.Upright(current, orientation);
            using var output = new MemoryStream();
            turned.Save(output);
            failure = _source.SaveAvatar(output.ToArray());
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is not null)
        {
            _notify(failure == Localizer.Get("Avatar.Error.Unsupported") ? failure : string.Format(Localizer.Get("Avatar.Error.Save"), failure));
            return;
        }

        Reload(); // the small picture in the header shows the same bitmap
    }

    /// <summary>Reads the source and decodes from memory (the file is never kept open).</summary>
    public void Reload()
    {
        byte[]? bytes;
        try
        {
            bytes = _source.AvatarPng();
        }
        catch (Exception)
        {
            bytes = null;
        }

        HasStoredFile = bytes is { Length: > 0 };
        Bitmap? decoded = null;
        if (bytes is { Length: > 0 })
        {
            try
            {
                using var stream = new MemoryStream(bytes);
                decoded = new Bitmap(stream);
            }
            catch (Exception)
            {
                decoded = null;
            }
        }

        Image = decoded;
    }

    /// <summary>A picture the student chose: made ready here, kept by the data source, said in a notice.</summary>
    public void SetFromFile(string path) => SetFromResult(AvatarImage.FromFile(path));

    /// <summary>The same for bytes already read (tests).</summary>
    public void SetFromBytes(byte[] file) => SetFromResult(AvatarImage.FromBytes(file));

    private void SetFromResult((byte[]? Png, string? ProblemKey) prepared)
    {
        IsMenuOpen = false;
        if (prepared.Png is not { } png)
        {
            _notify(Localizer.Get(prepared.ProblemKey ?? "Avatar.Error.Unreadable"));
            return;
        }

        string? failure;
        try
        {
            failure = _source.SaveAvatar(png);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is not null)
        {
            _notify(failure == Localizer.Get("Avatar.Error.Unsupported") ? failure : string.Format(Localizer.Get("Avatar.Error.Save"), failure));
            return;
        }

        Reload();
        _notify(Localizer.Get("Avatar.Saved"));
    }

    private void Remove()
    {
        IsMenuOpen = false;
        string? failure;
        try
        {
            failure = _source.RemoveAvatar();
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is not null)
        {
            _notify(string.Format(Localizer.Get("Avatar.Error.Remove"), failure));
            return;
        }

        Reload();
        _notify(Localizer.Get("Avatar.Removed"));
    }

    /// <summary>The file window could not be opened.</summary>
    public void SayNoPicker()
    {
        IsMenuOpen = false;
        _notify(Localizer.Get("Avatar.Error.NoPicker"));
    }

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Tip), nameof(Note), nameof(BrokenText), nameof(ChooseLabel), nameof(RemoveLabel) })
            OnPropertyChanged(name);
    }
}
