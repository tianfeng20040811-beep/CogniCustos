namespace CogniCustos.Core;

/// <summary>
/// Design 08, 3.4 (A1-A6): the one profile picture, kept only in the configuration folder (it never moves with the
/// data folder). Saved atomically, checked again here (a 256x256 PNG of at most 1 MB with only seven kinds of chunk
/// kept), never logged, never sent anywhere.
/// </summary>
public sealed class AvatarStore
{
    public const int Side = 256;
    public const int MaxBytes = 1024 * 1024;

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
            return (false, PromptLanguage.L("不是 256×256 的 PNG 图片。", "Not a 256×256 PNG picture."));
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
            return (false, ex.Message);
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
            return (false, ex.Message);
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
    /// A3, pure: a PNG of 256x256 and at most 1 MB; only IHDR, PLTE, tRNS, sRGB, gAMA, IDAT and IEND kept (copied as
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
                if (width != Side || height != Side) { problem = "not 256x256"; return false; }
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
