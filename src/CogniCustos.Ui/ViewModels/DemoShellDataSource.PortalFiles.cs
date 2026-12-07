namespace CogniCustos.Ui.ViewModels;

/// <summary>The save location in the demo: a made-up root, two courses, choices kept in memory; folders are not opened.</summary>
public sealed partial class DemoShellDataSource
{
    private string? _portalRoot;
    private readonly Dictionary<string, string> _portalCourseFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folders the demo was asked to open (tests read it).</summary>
    public List<(string Folder, string? File)> OpenedFolders { get; } = [];

    private const string DemoPortalRoot = @"C:\made-up\CogniCustos\portal-files";

    private static readonly (string Code, string Name)[] DemoCourses = [("ABC101", "ABC101 MADE-UP COURSE"), ("XYZ202", "XYZ202 ANOTHER COURSE")];

    public PortalFilesInfo PortalFiles()
    {
        var root = _portalRoot ?? DemoPortalRoot;
        return new PortalFilesInfo(root, _portalRoot is null, DemoCourses.Select(c =>
            new PortalCourseFolder(c.Code, c.Name, _portalCourseFolders.GetValueOrDefault(c.Code) ?? System.IO.Path.Combine(root, c.Name),
                _portalCourseFolders.ContainsKey(c.Code))).ToList());
    }

    public string? SetPortalFilesRoot(string? folder)
    {
        if (folder is not null && folder.Contains("readonly", StringComparison.OrdinalIgnoreCase))
            return CogniCustos.Ui.Localization.Localizer.Get("Portal.Files.CannotWrite");
        _portalRoot = folder;
        return null;
    }

    public string? SetPortalCourseFolder(string code, string? folder)
    {
        if (folder is null) _portalCourseFolders.Remove(code);
        else _portalCourseFolders[code] = folder;
        return null;
    }

    public void OpenFolder(string folder, string? selectFile) => OpenedFolders.Add((folder, selectFile));
}
