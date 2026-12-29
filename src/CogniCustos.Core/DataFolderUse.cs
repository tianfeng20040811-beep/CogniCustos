using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CogniCustos.Core;

/// <summary>
/// Design 49, 5-4 R8: the mark that says a data folder is open. Each computer writes its own small file in <c>in-use\</c>, named by
/// a random number, holding only the time; it is written again every three minutes and removed when the window closes. Another
/// computer's mark from the last ten minutes means the folder is open there too: the student is told and decides. Nothing is locked,
/// kept in step or merged.
/// </summary>
public sealed class DataFolderUse : IDisposable
{
    public const string FolderName = "in-use";

    public static readonly TimeSpan Recent = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan Beat = TimeSpan.FromMinutes(3);

    private readonly string _file;
    private readonly Func<DateTimeOffset> _now;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private bool _closed;

    private DataFolderUse(string file, bool elsewhere, Func<DateTimeOffset> now)
    {
        _file = file;
        _now = now;
        OpenElsewhere = elsewhere;
        Write();
        _timer = new Timer(_ => Write(), null, Beat, Beat);
    }

    /// <summary>Another computer had this folder open within the last ten minutes when it was opened here.</summary>
    public bool OpenElsewhere { get; }

    /// <summary>
    /// Marks <paramref name="dataRoot"/> as open here. <paramref name="configRoot"/> keeps this computer's number, so it never travels
    /// with a data folder. Null when the mark cannot be kept (a folder that cannot be written); the program goes on without it.
    /// </summary>
    public static DataFolderUse? Open(string dataRoot, string configRoot, Func<DateTimeOffset>? now = null, string? machine = null)
    {
        var clock = now ?? (() => DateTimeOffset.UtcNow);
        try
        {
            var id = ComputerId(configRoot, machine ?? Environment.MachineName);
            var folder = Path.Combine(dataRoot, FolderName);
            Directory.CreateDirectory(folder);
            var elsewhere = false;
            foreach (var file in Directory.EnumerateFiles(folder, "*.txt"))
            {
                if (string.Equals(Path.GetFileNameWithoutExtension(file), id, StringComparison.OrdinalIgnoreCase)) continue;
                if (ReadTime(file) is not { } time) continue;
                // the two clocks may differ a little either way
                var apart = (clock() - time).Duration();
                if (apart <= Recent) elsewhere = true;
                else if (apart > TimeSpan.FromDays(1)) File.Delete(file); // left by a computer that went off without closing
            }

            return new DataFolderUse(Path.Combine(folder, id + ".txt"), elsewhere, clock);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>T111: said once in the window at start, when the folder is open elsewhere.</summary>
    public static string Warning() => PromptLanguage.L(
        "这个数据文件夹在过去 10 分钟里还在另一台电脑上开着。两边同时用，后写的会盖掉先写的。先把那边的程序关掉，再在这里接着用。",
        "This data folder was open on another computer within the last 10 minutes. If both use it at once, one can overwrite what the other wrote. Close the program there before you go on here.");

    /// <summary>
    /// A random number kept in this computer's own settings folder. It is tied to the computer's name by a digest, so a settings
    /// folder copied whole to another computer gets a new number there.
    /// </summary>
    private static string ComputerId(string configRoot, string machine)
    {
        var file = Path.Combine(configRoot, "state", "computer-id.txt");
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(machine)))[..16];
        if (File.Exists(file) && File.ReadAllLines(file) is [{ Length: 32 } id, var kept, ..] && kept == name && id.All(char.IsAsciiHexDigit)) return id;
        var made = Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllLines(file, [made, name]);
        return made;
    }

    private static DateTimeOffset? ReadTime(string file)
    {
        try
        {
            return DateTimeOffset.TryParse(File.ReadAllText(file).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) ? time : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Write()
    {
        lock (_gate)
        {
            if (_closed) return;
            try
            {
                File.WriteAllText(_file, _now().ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // the drive may be unplugged for a moment; the next beat tries again
            }
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            try
            {
                File.Delete(_file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // it runs out by itself in ten minutes
            }
        }
    }
}
