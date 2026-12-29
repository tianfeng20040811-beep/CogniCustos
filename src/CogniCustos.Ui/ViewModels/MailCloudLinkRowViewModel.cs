using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 55, R26: one cloud-drive link of a mail, after its files: what it is called, the drive, 「在网盘里，要登录才能看」 and
/// 「打开链接」. The program never fetches it. A press asks in the row first, as design 26 asks (R18), unless the student trusted
/// the site: the question names the site and says the link came by mail, with 「打开」, 「先不开」 and "don't ask again for this
/// site" (line E's ruling ㊱ of 12-17: in the row like M17, because a dialog of its own would close the pending mail's dialog).
/// </summary>
public sealed class MailCloudLinkRowViewModel : ObservableObject
{
    // the glyph of a cloud (Segoe Fluent Icons, as the file rows' glyphs)
    private const string GlyphCloud = "\uE753";

    private readonly MailFilesViewModel _owner;
    private MailCloudLinkInfo _link;
    private bool _asking;
    private bool _remember;
    private Func<string>? _note;

    public MailCloudLinkRowViewModel(MailFilesViewModel owner, MailCloudLinkInfo link)
    {
        _owner = owner;
        _link = link;
        OpenCommand = new RelayCommand(Open);
        ConfirmCommand = new RelayCommand(Confirm, () => _asking);
        CancelCommand = new RelayCommand(() => Asking = false);
    }

    public MailCloudLinkInfo Link => _link;

    public string Glyph => GlyphCloud;

    /// <summary>The link's words in the mail; else the address shortened (host and path, design 26 R16), all of it in the tooltip.</summary>
    public string Name => _link.Name is { Length: > 0 } name ? name : LinkView.Short(_link.Url);

    public string Address => _link.Url;

    public string Drive => _link.Drive;

    public string StateLine => Localizer.Get("MailFiles.Cloud.State");

    public string OpenLinkText => Localizer.Get("MailFiles.Cloud.Open");

    public RelayCommand OpenCommand { get; }

    public RelayCommand ConfirmCommand { get; }

    public RelayCommand CancelCommand { get; }

    /// <summary>The question under the row, open.</summary>
    public bool Asking
    {
        get => _asking;
        private set
        {
            if (!Set(ref _asking, value)) return;
            ConfirmCommand.RaiseCanExecuteChanged();
            if (value) _owner.RevealLink(this);
        }
    }

    public string AskText => string.Format(Localizer.Get("MailFiles.Cloud.Ask"), _link.Host);

    public string OpenText => Localizer.Get("Link.Ask.Open");

    public string NotNowText => Localizer.Get("MailFiles.NotNow");

    public string RememberText => Localizer.Get("Link.Ask.Remember");

    /// <summary>Design 26, R18: "don't ask again for this site"; unticked each time the question opens.</summary>
    public bool Remember
    {
        get => _remember;
        set => Set(ref _remember, value);
    }

    /// <summary>What went wrong the last time, under the row (the browser would not open, the site could not be kept).</summary>
    public string Note => _note?.Invoke() ?? string.Empty;

    public bool HasNote => _note is not null;

    private void Open()
    {
        SetNote(null);
        if (_link.Ask == LinkView.No)
        {
            OpenNow();
            return;
        }

        Remember = false;
        Asking = true;
    }

    private void Confirm()
    {
        if (!_asking) return;
        var trust = _remember;
        Asking = false;
        if (trust)
        {
            try
            {
                _owner.Source.TrustLinkHost(_link.Host);
                _owner.Trusted(_link.Host);
            }
            catch (Exception ex)
            {
                var message = ex.Message;
                SetNote(() => message);
            }
        }

        OpenNow();
    }

    private void OpenNow()
    {
        string? refused;
        try
        {
            refused = _owner.Source.OpenLink(_link.Url);
        }
        catch (Exception ex)
        {
            refused = ex.Message;
        }

        if (refused is not null) SetNote(() => string.Format(Localizer.Get("Link.OpenFailed"), refused));
    }

    /// <summary>The student trusted this row's site: a press opens it at once from now on.</summary>
    internal void Trust()
    {
        if (_link.Ask == LinkView.No) return;
        _link = _link with { Ask = LinkView.No };
        OnPropertyChanged(nameof(Link));
    }

    /// <summary>The same link read again (a reload of the section): the row keeps its question and its line.</summary>
    internal void Update(MailCloudLinkInfo link)
    {
        _link = link;
        OnPropertyChanged(nameof(Link));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Drive));
        OnPropertyChanged(nameof(Address));
        OnPropertyChanged(nameof(AskText));
    }

    private void SetNote(Func<string>? note)
    {
        _note = note;
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(HasNote));
    }

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(StateLine), nameof(OpenLinkText), nameof(AskText), nameof(OpenText), nameof(NotNowText),
                     nameof(RememberText), nameof(Note), nameof(Name) })
            OnPropertyChanged(name);
    }
}
