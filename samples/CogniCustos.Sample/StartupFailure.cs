using System.Globalization;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Sample;

/// <summary>What the small window says when the data could not be opened (01 section 6), apart from the window so the checks can read it.</summary>
internal static class StartupFailure
{
    /// <summary>
    /// The sentence, and the folder with the copy from before the upgrade when this version can open one. The copy is only
    /// spoken of when it is there, with its day, because what was added after that day is not in it.
    /// </summary>
    public static (string Sentence, string? BackupFolder) Say(DatabaseTooNewException? tooNew, string dataFolder)
    {
        if (tooNew is null) return (string.Format(Localizer.Get("Startup.Failed"), dataFolder), null);
        var sentence = string.Format(Localizer.Get("Startup.TooNew"), tooNew.Found, tooNew.Supported);
        if (DatabaseBackups.For(tooNew.DatabaseFile, tooNew.Supported) is not { } backup) return (sentence, null);
        var folder = Path.GetDirectoryName(backup.Path)!;
        return (sentence + Environment.NewLine + Environment.NewLine + string.Format(Localizer.Get("Startup.TooNew.Backup"),
            backup.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Path.GetFileName(backup.Path), folder, tooNew.DatabaseFile), folder);
    }

    /// <summary>The folder the data is really in: the one from the settings when it is there, not only the default one.</summary>
    public static string DataFolder()
    {
        try
        {
            var root = DataHome.Resolve();
            var configured = SettingsStore.Load(Path.Combine(root, "state", "settings.json")).DataRoot;
            return DataHome.HoldsData(configured) ? Path.GetFullPath(configured!) : root;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }
}
