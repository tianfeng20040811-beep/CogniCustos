using System.Globalization;
using System.Reflection;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-7 B: what Settings › 程序详情 shows about the copy of the app that is running.
/// </summary>
/// <param name="Version">"major.minor.build", the part of the build's informational version before '+'.</param>
/// <param name="Commit">The first 7 characters of the commit the build was made from; null when the build recorded none.</param>
/// <param name="PackDate">The day the package was made (scripts\publish-release.ps1 stamps it); null for a development version.</param>
/// <param name="DataVersion">The format version of the data file (the schema version); null when the source keeps no data file.</param>
/// <param name="NoticesFile">THIRD-PARTY-NOTICES.txt beside the program; null when this version does not include it.</param>
/// <param name="SourceFolder">The source folder beside the program; null when this version does not include it.</param>
public sealed record SoftwareFacts(string Version, string? Commit, DateOnly? PackDate, int? DataVersion, string? NoticesFile, string? SourceFolder)
{
    public const string NoticesFileName = "THIRD-PARTY-NOTICES.txt";
    public const string SourceFolderName = "source";

    /// <summary>The assembly metadata key the package script stamps (Directory.Build.props, -p:CogniCustosPackDate).</summary>
    public const string PackDateKey = "PackDate";

    /// <summary>The facts of the build in <paramref name="assembly"/>, with the notices and the source looked for in <paramref name="folder"/>.</summary>
    public static SoftwareFacts Read(Assembly assembly, int? dataVersion, string folder)
    {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var packDate = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == PackDateKey)?.Value;
        var number = assembly.GetName().Version;
        var notices = Path.Combine(folder, NoticesFileName);
        var source = Path.Combine(folder, SourceFolderName);
        return From(informational, number is null ? string.Empty : $"{number.Major}.{number.Minor}.{Math.Max(0, number.Build)}", packDate, dataVersion,
            File.Exists(notices) ? notices : null, Directory.Exists(source) ? source : null);
    }

    /// <summary>
    /// "1.0.19+0b403ab…" is version 1.0.19 and commit 0b403ab. A commit shorter than 7 or not hexadecimal is not one; a packaging
    /// day not written yyyy-MM-dd is not one; an empty version falls back to <paramref name="fallbackVersion"/>.
    /// </summary>
    public static SoftwareFacts From(string? informationalVersion, string fallbackVersion, string? packDate, int? dataVersion,
        string? noticesFile, string? sourceFolder)
    {
        var text = (informationalVersion ?? string.Empty).Trim();
        var plus = text.IndexOf('+');
        var version = (plus >= 0 ? text[..plus] : text).Trim();
        var commit = plus >= 0 ? text[(plus + 1)..].Trim() : string.Empty;
        if (version.Length == 0) version = fallbackVersion;
        var shortCommit = commit.Length >= 7 && commit.All(Uri.IsHexDigit) ? commit[..7].ToLowerInvariant() : null;
        DateOnly? day = DateOnly.TryParseExact((packDate ?? string.Empty).Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
            out var parsed) ? parsed : null;
        return new SoftwareFacts(version, shortCommit, day, dataVersion, noticesFile, sourceFolder);
    }
}

/// <summary>Design 45, 1-7 B: what became of an Open press in 程序详情.</summary>
public enum SoftwareOpenResult
{
    /// <summary>Windows took it.</summary>
    Opened,

    /// <summary>The file or folder is no longer there; nothing was made in its place.</summary>
    Gone,

    /// <summary>Windows could not open it.</summary>
    Failed,
}

public partial interface IShellDataSource
{
    /// <summary>Design 45, 1-7 B: the facts of the running copy. The default reads the window's own build and keeps no data file.</summary>
    SoftwareFacts Software() => SoftwareFacts.Read(typeof(IShellDataSource).Assembly, null, AppContext.BaseDirectory);

    /// <summary>Opens a file with the program Windows picks for it, or a folder in the file manager; never makes either.</summary>
    SoftwareOpenResult OpenSoftwarePath(string path) => SoftwareOpenResult.Failed;
}
