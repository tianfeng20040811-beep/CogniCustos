using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-5: one kept version of a section of the AI notes, or of the guidance, as the history lists it.</summary>
/// <param name="ByStudent">The student saved it (a rewrite, or an earlier version used again); otherwise the AI wrote it.</param>
/// <param name="Current">The version in use now.</param>
/// <param name="LastOwn">The student's last own save, which the assistant still refers to (R4).</param>
public sealed record SandboxVersionInfo(int Id, string Text, DateTime At, bool ByStudent, bool Current, bool LastOwn);

/// <summary>Design 47, 3-5: the versions every save of the AI notes and of the guidance leaves behind.</summary>
public partial interface IShellDataSource
{
    /// <summary>The section keys with a history (brief, notes, output, guidance) and how many versions each has.</summary>
    IReadOnlyDictionary<string, int> SandboxVersionCounts() => new Dictionary<string, int>();

    /// <summary>The kept versions of one section, newest first.</summary>
    IReadOnlyList<SandboxVersionInfo> SandboxVersions(string section) => [];

    /// <summary>R3: that version saved again as the student's change; the older ones stay. Null on success, else why not.</summary>
    string? SandboxRestoreVersion(string section, int versionId) => Localizer.Get("Sandbox.Error.Unsupported");

    /// <summary>R4: that version deleted (never the one in use or the student's last own save). Null on success, else why not.</summary>
    string? SandboxDeleteVersion(string section, int versionId) => Localizer.Get("Sandbox.Error.Unsupported");
}
