namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 08, 5.1: the profile picture at the top of the navigation.</summary>
public sealed partial class ShellViewModel
{
    private AvatarViewModel? _avatar;

    public AvatarViewModel Avatar => _avatar ??= new AvatarViewModel(_source, SetToast);
}
