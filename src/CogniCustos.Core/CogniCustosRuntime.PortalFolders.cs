namespace CogniCustos.Core;

/// <summary>
/// Where course files from the portal are saved (the student's request at the real portal check, 12-06): a root the
/// student may change, and a folder per course. Files already downloaded stay where they are.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The root now, whether it is the default, and each known course with its folder.</summary>
    public (string Root, bool IsDefault, IReadOnlyList<(string Code, string Name, string Folder, bool Chosen)> Courses) PortalFolders()
    {
        var settings = SettingsStore.Load(SettingsPath);
        var names = settings.PortalCourseNames ?? [];
        var chosen = settings.PortalCourseFolders ?? [];
        var courses = names.Keys.Concat(chosen.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)
            .Select(code => (code, names.GetValueOrDefault(code) ?? code, Portal.FolderFor(code), chosen.ContainsKey(code)))
            .ToList();
        return (Portal.FilesRoot, string.IsNullOrWhiteSpace(settings.PortalFilesRoot), courses);
    }

    /// <summary>
    /// A folder the student chose is used only after a test write succeeds there; null puts it back to the default.
    /// Null on success, else why not (in the interface language).
    /// </summary>
    public string? SetPortalFilesRoot(string? folder)
    {
        if (folder is not null && TryWrite(folder) is { } failure) return failure;
        SettingsStore.Save(SettingsPath, SettingsStore.Load(SettingsPath) with { PortalFilesRoot = folder is null ? null : Path.GetFullPath(folder) });
        return null;
    }

    /// <summary>One course's folder; null goes back to "root\code name".</summary>
    public string? SetPortalCourseFolder(string code, string? folder)
    {
        if (string.IsNullOrWhiteSpace(code)) return PromptLanguage.L("没有这门课。", "There is no such course.");
        if (folder is not null && TryWrite(folder) is { } failure) return failure;
        var settings = SettingsStore.Load(SettingsPath);
        var chosen = new Dictionary<string, string>(settings.PortalCourseFolders ?? [], StringComparer.OrdinalIgnoreCase);
        if (folder is null) chosen.Remove(code);
        else chosen[code] = Path.GetFullPath(folder);
        SettingsStore.Save(SettingsPath, SettingsStore.Load(SettingsPath) with { PortalCourseFolders = chosen });
        return null;
    }

    /// <summary>A path is a folder that exists (or can be made) and takes a file; a file path is refused with its own sentence.</summary>
    private static string? TryWrite(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return PromptLanguage.L("请填一个文件夹。", "Please give a folder.");
        string full;
        try { full = Path.GetFullPath(folder.Trim().Trim('"')); }
        catch (Exception) { return PromptLanguage.L("这不是一个能用的文件夹路径。", "This is not a usable folder path."); }
        if (File.Exists(full)) return PromptLanguage.L("这是一个文件，不是文件夹。请拖一个文件夹进来，或选一个文件夹。",
            "This is a file, not a folder. Drop a folder here, or choose one.");
        try
        {
            Directory.CreateDirectory(full);
            var probe = Path.Combine(full, ".cognicustos-write-test-" + Guid.NewGuid().ToString("N")[..8]);
            File.WriteAllText(probe, "test");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PromptLanguage.L($"这个文件夹写不进去：{ex.Message}", $"This folder cannot be written to: {ex.Message}");
        }
    }
}
