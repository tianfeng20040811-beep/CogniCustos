using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-5: the demo's history of the AI notes and of the guidance, kept in memory like the real one.</summary>
public sealed partial class DemoShellDataSource
{
    private const int DemoVersionsKept = 20;

    /// <summary>One demo version. The built-in texts are read in the language shown now; a save keeps the words it saved.</summary>
    private sealed record DemoVersion(int Id, Func<string> Text, DateTime At, bool ByStudent);

    /// <summary>Each section's versions, oldest first; the last one is in use.</summary>
    private readonly Dictionary<string, List<DemoVersion>> _versions = new(StringComparer.Ordinal);

    private int _nextVersion = 1000;

    /// <summary>The built-in versions the demo starts from, made the first time a section's history is needed.</summary>
    private List<DemoVersion> VersionLog(string section)
    {
        if (_versions.TryGetValue(section, out var log)) return log;
        var now = DateTime.Now;
        log = section switch
        {
            // the brief had an earlier version, so the demo's history is more than one row
            "brief" =>
            [
                new(_nextVersion++, () => Localizer.Get("Demo.Sandbox.A1"), now.AddDays(-3), false),
                new(_nextVersion++, () => Localizer.Get("Demo.Sandbox.Brief"), now.AddDays(-1).AddHours(-2), false),
            ],
            "notes" => [new(_nextVersion++, () => Localizer.Get("Demo.Note1"), now.AddDays(-3), true)],
            "guidance" => [new(_nextVersion++, () => Localizer.Get("Demo.Sandbox.Guidance"), now.AddDays(-4), true)],
            _ => [],
        };
        _versions[section] = log;
        return log;
    }

    /// <summary>A save on the page: the history is made from the page as it was first, then the new version is added.</summary>
    private void SaveDemoVersion(string section, string text, Action apply)
    {
        var log = VersionLog(section);
        var same = section != "guidance" && log.Count > 0 && log[^1].Text() == text;
        apply();
        if (same) return; // the real store records nothing for a save without a change
        log.Add(new DemoVersion(_nextVersion++, () => text, DateTime.Now, true));

        var lastOwn = log.LastOrDefault(v => v.ByStudent);
        while (log.Count > DemoVersionsKept && log.FirstOrDefault(v => v != log[^1] && v != lastOwn) is { } oldest) log.Remove(oldest);
    }

    public IReadOnlyDictionary<string, int> SandboxVersionCounts() =>
        new[] { "brief", "notes", "output", "guidance" }
            .Select(section => (section, VersionLog(section).Count))
            .Where(x => x.Count > 0)
            .ToDictionary(x => x.section, x => x.Count, StringComparer.Ordinal);

    public IReadOnlyList<SandboxVersionInfo> SandboxVersions(string section)
    {
        var log = VersionLog(section);
        var lastOwn = log.LastOrDefault(v => v.ByStudent);
        return log.AsEnumerable().Reverse()
            .Select(v => new SandboxVersionInfo(v.Id, v.Text(), v.At, v.ByStudent, v == log[^1], v == lastOwn))
            .ToList();
    }

    public string? SandboxRestoreVersion(string section, int versionId)
    {
        var log = VersionLog(section);
        var version = log.FirstOrDefault(v => v.Id == versionId);
        if (version is null || version == log[^1] || version.Text() == log[^1].Text()) return Localizer.Get("Sandbox.History.Gone");
        return section == "guidance" ? SandboxSetGuidance(version.Text()) : SandboxEdit(section, version.Text());
    }

    public string? SandboxDeleteVersion(string section, int versionId)
    {
        var log = VersionLog(section);
        var version = log.FirstOrDefault(v => v.Id == versionId);
        if (version is null) return Localizer.Get("Sandbox.History.Gone");
        if (version == log[^1]) return Localizer.Get("Sandbox.History.Reason.Current");
        if (version == log.LastOrDefault(v => v.ByStudent)) return Localizer.Get("Sandbox.History.Reason.LastOwn");
        log.Remove(version);
        return null;
    }
}
