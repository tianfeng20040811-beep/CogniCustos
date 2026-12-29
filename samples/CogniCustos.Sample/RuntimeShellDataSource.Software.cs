using System.Diagnostics;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 45, 1-7 B: Settings › 程序详情. The version and commit come from this build's informational version, the packaging day
/// from the metadata scripts\publish-release.ps1 stamps, the data format from the schema the data file was brought up to when
/// the app opened it (a newer file stops the app before this), and the notices and source from the folder the program runs in.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    public SoftwareFacts Software() => SoftwareFacts.Read(typeof(RuntimeShellDataSource).Assembly, SqliteSchema.Version, AppContext.BaseDirectory);

    /// <summary>Nothing is made when the path has gone; Windows picks the program for a file and opens a folder in Explorer.</summary>
    public SoftwareOpenResult OpenSoftwarePath(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return SoftwareOpenResult.Gone;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return SoftwareOpenResult.Opened;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[software] did not open: {ex.Message}");
            return SoftwareOpenResult.Failed;
        }
    }
}
