using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>Design 08, 6.1: the profile picture in the configuration folder only (it never moves with the data).</summary>
public sealed partial class RuntimeShellDataSource
{
    private AvatarStore? _avatarStore;

    private AvatarStore AvatarFiles
    {
        get
        {
            if (_avatarStore is null)
            {
                _avatarStore = new AvatarStore(_rt.ConfigRoot, _rt.Root);
                _avatarStore.SweepCopies(); // A5: a copy a data move took along goes at the first look
            }

            return _avatarStore;
        }
    }

    public byte[]? AvatarPng() => AvatarFiles.Load();

    public string? SaveAvatar(byte[] png)
    {
        var (ok, message) = AvatarFiles.Save(png);
        return ok ? null : message;
    }

    public string? RemoveAvatar()
    {
        var (ok, message) = AvatarFiles.Remove();
        return ok ? null : message;
    }
}
