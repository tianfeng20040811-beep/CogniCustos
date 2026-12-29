namespace CogniCustos.Ui.ViewModels;

public enum DataFolderKind
{
    /// <summary>No data in it: the data in use is copied there, as before.</summary>
    Empty,

    /// <summary>It holds CogniCustos data this version can open.</summary>
    HasData,

    /// <summary>A newer version of the program wrote it.</summary>
    Newer,

    /// <summary>There is a data file, and it cannot be read.</summary>
    Unreadable,
}

/// <summary>Design 49, 5-4 R5, R6: what a chosen data folder holds.</summary>
public sealed record DataFolderLook(DataFolderKind Kind, int Events = 0, int Tasks = 0, int Materials = 0, DateTime? LastUsed = null);

/// <summary>Design 49, 5-4 R1, R3: what would go to another computer, before anything is copied.</summary>
/// <param name="Folder">Where the copy goes: the chosen folder when it is empty, else a new folder in it.</param>
/// <param name="Materials">Material files outside the data folder: how many, and their size.</param>
/// <param name="Missing">Recorded material files that are nowhere.</param>
/// <param name="Free">The room left there; null when it cannot be told.</param>
/// <param name="Problem">Why nothing can be copied there, as a language key; null when it can.</param>
public sealed record DataMovePreview(string Folder, long DataBytes, int Materials, long MaterialBytes, IReadOnlyList<string> Missing,
    long? Free = null, string? Problem = null);

/// <param name="Problem">Why nothing was copied, as a language key; null when it was.</param>
/// <param name="Copied">What the copy holds, counted in the copy itself (R4).</param>
/// <param name="NotCopied">Material files that could not be copied; everything else is there.</param>
public sealed record DataMoveResult(string? Problem, string? Folder, DataFolderLook? Copied, IReadOnlyList<string> NotCopied);

public partial interface IShellDataSource
{
    /// <summary>What the folder holds; it reads the disk, so the shell calls it off the UI thread.</summary>
    DataFolderLook LookAtDataFolder(string path) => new(DataFolderKind.Empty);

    /// <summary>R5: use a folder that already has data, from the next start on. The folder in use is left as it is. Null when saved, else a language key.</summary>
    string? UseDataFolder(string path) => "DataMove.Problem.Failed";

    /// <summary>What would go along to <paramref name="chosen"/>. Nothing is written. Off the UI thread.</summary>
    DataMovePreview PlanDataMove(string chosen, CancellationToken ct = default) => new(chosen, 0, 0, 0, [], Problem: "DataMove.Problem.Failed");

    /// <summary>Copies what the last plan listed and checks the copy. Off the UI thread.</summary>
    DataMoveResult MoveDataOut(bool withMaterials, IProgress<double>? progress = null, CancellationToken ct = default) =>
        new("DataMove.Problem.Failed", null, null, []);
}
