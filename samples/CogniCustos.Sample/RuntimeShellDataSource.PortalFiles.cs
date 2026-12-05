using System.Diagnostics;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Where portal course files are saved (real portal check, 12-06), through the bridge.</summary>
public sealed partial class RuntimeShellDataSource
{
    public PortalFilesInfo PortalFiles()
    {
        var (root, isDefault, courses) = _rt.PortalFolders();
        return new PortalFilesInfo(root, isDefault, courses.Select(c => new PortalCourseFolder(c.Code, c.Name, c.Folder, c.Chosen)).ToList());
    }

    public string? SetPortalFilesRoot(string? folder) => _rt.SetPortalFilesRoot(folder);

    public string? SetPortalCourseFolder(string code, string? folder) => _rt.SetPortalCourseFolder(code, folder);

    /// <summary>Explorer at the folder (made if missing), with the file selected when there is one.</summary>
    public void OpenFolder(string folder, string? selectFile)
    {
        try
        {
            if (selectFile is not null && File.Exists(selectFile))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{selectFile}\"") { UseShellExecute = false });
                return;
            }

            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[portal] the folder did not open: {ex.Message}");
        }
    }
}
