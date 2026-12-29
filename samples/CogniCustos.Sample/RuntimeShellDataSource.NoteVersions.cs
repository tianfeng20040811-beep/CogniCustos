using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 47, 3-5: the history of the AI notes and of the guidance, read from <see cref="SandboxStore"/>.</summary>
public sealed partial class RuntimeShellDataSource
{
    public IReadOnlyDictionary<string, int> SandboxVersionCounts() =>
        Store?.VersionCounts() ?? new Dictionary<string, int>();

    public IReadOnlyList<SandboxVersionInfo> SandboxVersions(string section) =>
        Store is { } store
            ? store.Versions(section)
                .Select(v => new SandboxVersionInfo(v.Id, v.Text, v.At.LocalDateTime, v.ByStudent, v.Current, v.LastOwn))
                .ToList()
            : [];

    /// <summary>53 #18: the data file is read-only, held by another program, or the disk is full.</summary>
    private static bool CannotWrite(Exception ex) =>
        ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException;

    public string? SandboxRestoreVersion(string section, int versionId)
    {
        if (Store is not { } store) return Localizer.Get("Sandbox.Error.Unsupported");
        bool used;
        try
        {
            used = store.RestoreAsync(section, versionId).GetAwaiter().GetResult();
        }
        catch (ArgumentException)
        {
            return Localizer.Get("Sandbox.Error.Unknown");
        }
        catch (Exception ex) when (CannotWrite(ex))
        {
            return Localizer.Get("Sandbox.History.Failed");
        }

        if (!used) return Localizer.Get("Sandbox.History.Gone");
        if (section == "notes") LoadNotes();
        return null;
    }

    public string? SandboxDeleteVersion(string section, int versionId)
    {
        if (Store is not { } store) return Localizer.Get("Sandbox.Error.Unsupported");
        try
        {
            return store.DeleteVersion(section, versionId) switch
            {
                SandboxVersionDelete.Deleted => null,
                SandboxVersionDelete.Current => Localizer.Get("Sandbox.History.Reason.Current"),
                SandboxVersionDelete.LastOwn => Localizer.Get("Sandbox.History.Reason.LastOwn"),
                _ => Localizer.Get("Sandbox.History.Gone"),
            };
        }
        catch (ArgumentException)
        {
            return Localizer.Get("Sandbox.Error.Unknown");
        }
        catch (Exception ex) when (CannotWrite(ex))
        {
            return Localizer.Get("Sandbox.History.Failed");
        }
    }
}
