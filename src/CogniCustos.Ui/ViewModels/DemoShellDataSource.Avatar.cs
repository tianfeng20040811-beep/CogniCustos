namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 08, 6.1 in the demo: the picture kept in memory, with two failure hooks and a drawn picture for screenshots.</summary>
public sealed partial class DemoShellDataSource
{
    private byte[]? _avatar;

    /// <summary>Tests: the next save fails with this reason.</summary>
    public string? AvatarSaveFailure { get; set; }

    /// <summary>Tests: the next removal fails with this reason.</summary>
    public string? AvatarRemoveFailure { get; set; }

    public byte[]? AvatarPng() => _avatar;

    public string? SaveAvatar(byte[] png)
    {
        if (AvatarSaveFailure is { } failure) return failure;
        _avatar = png;
        return null;
    }

    public string? RemoveAvatar()
    {
        if (AvatarRemoveFailure is { } failure) return failure;
        _avatar = null;
        return null;
    }

    /// <summary>Screenshots and tests: store raw bytes as they are (a broken file, for instance).</summary>
    public void StoreAvatarBytes(byte[]? bytes) => _avatar = bytes;

    /// <summary>A drawn 256x256 picture in two colours, for the screenshots.</summary>
    internal void UseDemoAvatar()
    {
        var bgra = new byte[256 * 256 * 4];
        for (var y = 0; y < 256; y++)
            for (var x = 0; x < 256; x++)
            {
                var i = (y * 256 + x) * 4;
                var top = y < 140;
                bgra[i] = (byte)(top ? 0xD5 : 0x7A);
                bgra[i + 1] = (byte)(top ? 0x9F : 0xC6);
                bgra[i + 2] = (byte)(top ? 0x4C : 0x5B);
                bgra[i + 3] = 0xFF;
            }

        _avatar = CogniCustos.Ui.Mvvm.AvatarImage.EncodeBgra(256, 256, bgra);
    }
}
