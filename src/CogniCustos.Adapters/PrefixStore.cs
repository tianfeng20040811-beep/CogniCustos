using System.Security.Cryptography;
using System.Text;

namespace CogniCustos.Adapters;

/// <summary>
/// 12-26: the computed instructions of the built-in model, kept as files. Reading an instruction of 3,000 tokens takes a computer without a
/// graphics card up to a minute; reading its file takes a tenth of a second. The files hold nothing of the student's, only the program's
/// own instructions as the model remembers them.
/// A file is only ever a shortcut: one that is damaged, missing or from another version is worked out anew, and nobody is told.
/// </summary>
public sealed class PrefixStore(string folder)
{
    /// <summary>No more files than this; the ones used longest ago go first (a file is 50 to 200 MB).</summary>
    public const int Most = 6;

    /// <summary>Nothing is written when the disk would have less than this left.</summary>
    private const long LeaveFree = 2L << 30;

    private const string Ending = ".prefix", Unfinished = ".writing";

    private static readonly byte[] Mark = "CCPREFX1"u8.ToArray();

    /// <summary>The files looked through in this run, with their length and time: a file is not read twice for its check sum.</summary>
    private readonly Dictionary<string, (long Length, DateTime Written)> _whole = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A name that changes with everything the content depends on.</summary>
    /// <param name="model">Which model file it is; see <see cref="ModelMark"/>.</param>
    /// <param name="engine">The version of the engine and what it runs on.</param>
    public static string NameFor(string model, string engine, int context, string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{model}\n{engine}\n{context}\n{text}")))[..32].ToLowerInvariant();

    /// <summary>The size of the model file and 64 KB from its middle: two models of the same size are told apart without reading them whole.</summary>
    public static string ModelMark(string modelFile)
    {
        using var file = new FileStream(modelFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var part = new byte[(int)Math.Min(64 * 1024, file.Length)];
        file.Position = (file.Length - part.Length) / 2;
        file.ReadExactly(part);
        return $"{file.Length}-{Convert.ToHexString(SHA256.HashData(part))}";
    }

    /// <summary>The file of that name when it is there and whole; a damaged one is taken away. Never throws.</summary>
    public string? Find(string name)
    {
        var path = PathOf(name);
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return null;
            if (_whole.TryGetValue(name, out var seen) && seen == (file.Length, file.LastWriteTimeUtc)) return path;
            if (!IsWhole(path))
            {
                Drop(name);
                return null;
            }

            Used(name, path);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes under another name first and gives the file its own name only when it is whole, so a program that is closed half-way leaves no
    /// half file under a good name. False when it could not be written. Never throws.
    /// </summary>
    /// <param name="write">Writes the content to the path it is given.</param>
    public bool Keep(string name, Action<string> write)
    {
        var part = $"{PathOf(name)}.{Guid.NewGuid():N}{Unfinished}";
        try
        {
            Directory.CreateDirectory(folder);
            if (!HasRoom()) return false;
            write(part);
            byte[] sum;
            using (var file = File.OpenRead(part)) sum = SHA256.HashData(file);
            using (var file = new FileStream(part, FileMode.Append, FileAccess.Write))
            {
                file.Write(sum);
                file.Write(Mark);
            }

            File.Move(part, PathOf(name), overwrite: true);
            Used(name, PathOf(name));
            Prune();
            return true;
        }
        catch (Exception)
        {
            // a full disk, a folder that may not be written, a file another copy of the program holds: the instruction stays in memory
            Delete(part);
            return false;
        }
    }

    /// <summary>Takes one file away, and what is known about it.</summary>
    public void Drop(string name)
    {
        _whole.Remove(name);
        Delete(PathOf(name));
    }

    private string PathOf(string name) => Path.Combine(folder, name + Ending);

    /// <summary>The time of the file is the time it was last used; the oldest goes first.</summary>
    private void Used(string name, string path)
    {
        try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var file = new FileInfo(path);
        _whole[name] = (file.Length, file.LastWriteTimeUtc);
    }

    private static bool IsWhole(string path)
    {
        using var file = File.OpenRead(path);
        var end = SHA256.HashSizeInBytes + Mark.Length;
        if (file.Length <= end) return false;
        var tail = new byte[end];
        file.Position = file.Length - end;
        file.ReadExactly(tail);
        if (!tail.AsSpan(SHA256.HashSizeInBytes).SequenceEqual(Mark)) return false;
        file.Position = 0;
        using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var piece = new byte[1 << 20];
        for (var left = file.Length - end; left > 0;)
        {
            var read = file.Read(piece, 0, (int)Math.Min(piece.Length, left));
            if (read == 0) return false;
            sum.AppendData(piece, 0, read);
            left -= read;
        }

        return tail.AsSpan(0, SHA256.HashSizeInBytes).SequenceEqual(sum.GetHashAndReset());
    }

    private void Prune()
    {
        var folderNow = new DirectoryInfo(folder);
        foreach (var old in folderNow.EnumerateFiles("*" + Ending).OrderByDescending(f => f.LastWriteTimeUtc).Skip(Most).ToList()) Delete(old.FullName);
        // left behind by a program that was closed while it wrote
        foreach (var half in folderNow.EnumerateFiles("*" + Unfinished).Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddHours(-1)).ToList()) Delete(half.FullName);
    }

    private bool HasRoom()
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace > LeaveFree; }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { return true; } // a network folder has no letter: the writing itself will tell
    }

    private static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
