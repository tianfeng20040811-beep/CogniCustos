namespace CogniCustos.Core;

/// <summary>
/// Design 08, 3.4 (A1-A6): the one profile picture, kept only in the configuration folder (it never moves with the
/// data folder). Saved atomically, checked again here (a PNG with each side 64 to 1024 pixels, of at most 5 MB, with
/// only seven kinds of chunk kept), never logged, never sent anywhere.
/// User test 12-06: the side went from a fixed 256 (design 08, A3) to at most 1024, so the picture can be looked at
/// large; a picture saved at 256 before is still accepted.
/// </summary>
public sealed class AvatarStore
{
    public const int MaxSide = 1024;
    public const int MinSide = 64;

    /// <summary>
    /// 1024 x 1024 in 8-bit RGBA is 4 MB of raw pixels (plus one filter byte a row); a PNG of noise that does not
    /// compress at all is about that plus 0.1 %, so 5 MB leaves room for the worst case and still stops anything absurd.
    /// </summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly HashSet<string> Kept = ["IHDR", "PLTE", "tRNS", "sRGB", "gAMA", "IDAT", "IEND"];

    private readonly string? _dataRoot;
    private readonly string _configRoot;

    public AvatarStore(string configRoot, string? dataRoot = null)
    {
        _configRoot = configRoot;
        _dataRoot = dataRoot;
        FilePath = Path.Combine(configRoot, "profile", "avatar.png");
    }

    /// <summary>&lt;configRoot&gt;/profile/avatar.png.</summary>
    public string FilePath { get; }

    private string TempPath => FilePath + ".tmp";

    /// <summary>Null when missing or unreadable; never throws.</summary>
    public byte[]? Load()
    {
        try
        {
            return File.Exists(FilePath) ? File.ReadAllBytes(FilePath) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>A4: checked and cleaned, written to a temporary file, then put in place in one step.</summary>
    public (bool Ok, string Message) Save(ReadOnlySpan<byte> png)
    {
        if (!TryClean(png, out var cleaned, out _))
            return (false, PromptLanguage.L("不是边长 64 到 1024 像素的 PNG 图片。", "Not a PNG picture with sides of 64 to 1024 pixels."));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            if (File.Exists(TempPath)) File.Delete(TempPath);
            File.WriteAllBytes(TempPath, cleaned);
            File.Move(TempPath, FilePath, overwrite: true);
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            try { if (File.Exists(TempPath)) File.Delete(TempPath); } catch (Exception) { }
            return (false, PlainErrors.Say(ex));
        }
    }

    /// <summary>A5: the file, a temporary file left behind, the empty folder, and a copy under the data folder.</summary>
    public (bool Ok, string Message) Remove()
    {
        try
        {
            if (File.Exists(TempPath)) File.Delete(TempPath);
            if (File.Exists(FilePath)) File.Delete(FilePath);
            var folder = Path.GetDirectoryName(FilePath)!;
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception ex)
        {
            return (false, PlainErrors.Say(ex));
        }

        SweepCopies();
        return (true, string.Empty);
    }

    /// <summary>A5: at start-up, the copy a data move took along; also a leftover temporary file. Never throws.</summary>
    public void SweepCopies()
    {
        try
        {
            if (File.Exists(TempPath)) File.Delete(TempPath);
        }
        catch (Exception)
        {
        }

        if (string.IsNullOrWhiteSpace(_dataRoot)) return;
        try
        {
            if (string.Equals(Path.GetFullPath(_dataRoot).TrimEnd('\\', '/'), Path.GetFullPath(_configRoot).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                return;
            var copy = Path.Combine(_dataRoot, "profile", "avatar.png");
            if (File.Exists(copy)) File.Delete(copy);
            var folder = Path.GetDirectoryName(copy)!;
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// A3, pure: a PNG with each side 64 to 1024 and at most 5 MB; only IHDR, PLTE, tRNS, sRGB, gAMA, IDAT and IEND kept (copied as
    /// they are, checksums included); everything after IEND dropped.
    /// </summary>
    public static bool TryClean(ReadOnlySpan<byte> png, out byte[] cleaned, out string problem)
    {
        cleaned = [];
        problem = string.Empty;
        if (png.Length > MaxBytes) { problem = "too large"; return false; }
        if (png.Length < Signature.Length + 25 || !png[..8].SequenceEqual(Signature)) { problem = "not a PNG"; return false; }

        var output = new List<byte>(png.Length);
        output.AddRange(Signature);
        var at = 8;
        var sawHeader = false;
        var sawEnd = false;
        while (at + 12 <= png.Length)
        {
            var length = (png[at] << 24) | (png[at + 1] << 16) | (png[at + 2] << 8) | png[at + 3];
            if (length < 0 || at + 12 + length > png.Length) { problem = "broken chunk"; return false; }
            var type = System.Text.Encoding.ASCII.GetString(png.Slice(at + 4, 4));
            if (!sawHeader)
            {
                if (type != "IHDR" || length != 13) { problem = "no header"; return false; }
                var width = (png[at + 8] << 24) | (png[at + 9] << 16) | (png[at + 10] << 8) | png[at + 11];
                var height = (png[at + 12] << 24) | (png[at + 13] << 16) | (png[at + 14] << 8) | png[at + 15];
                if (width is < MinSide or > MaxSide || height is < MinSide or > MaxSide) { problem = $"{width}x{height} is outside 64-1024"; return false; }
                sawHeader = true;
            }

            if (Kept.Contains(type)) output.AddRange(png.Slice(at, 12 + length).ToArray());
            at += 12 + length;
            if (type == "IEND")
            {
                sawEnd = true;
                break;
            }
        }

        if (!sawEnd) { problem = "no end"; return false; }
        cleaned = output.ToArray();
        return true;
    }
}
