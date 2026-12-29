using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 49, 5-4: moving the data to another computer, and using a folder that came from one. The rules are in <see cref="DataMove"/>.</summary>
public sealed partial class RuntimeShellDataSource
{
    /// <summary>What the page last showed: the copy takes exactly that.</summary>
    private (DataMovePlan Plan, string Target)? _dataMove;

    public DataFolderLook LookAtDataFolder(string path)
    {
        // the folder in use is not a question
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)
            || string.Equals(Path.GetFullPath(path).TrimEnd('\\', '/'), Path.GetFullPath(_rt.Root).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            return new DataFolderLook(DataFolderKind.Empty);
        return LookOf(DataMove.Look(path));
    }

    private static DataFolderLook LookOf(DataFolderFacts facts) => new(facts.State switch
    {
        DataFolderState.Ready => DataFolderKind.HasData,
        DataFolderState.TooNew => DataFolderKind.Newer,
        DataFolderState.Unreadable => DataFolderKind.Unreadable,
        _ => DataFolderKind.Empty,
    }, facts.Events, facts.Tasks, facts.Materials, facts.LastUsed?.LocalDateTime);

    public string? UseDataFolder(string path)
    {
        // looked at again: the stick may have been pulled out, or the folder changed, since the question was asked
        path = Path.GetFullPath(path);
        var facts = DataMove.Look(path);
        if (facts.State != DataFolderState.Ready)
            return facts.State == DataFolderState.TooNew ? "DataFolder.Newer" : "DataFolder.Unreadable";
        // R6: an older one is upgraded at the next start; the database as it is now is kept first
        if (facts.Version < SqliteSchema.Version && !DataMove.KeepBeforeUpgrade(path)) return "DataFolder.NoBackup";
        try
        {
            SettingsStore.Update(_rt.SettingsPath, s => s with { DataRoot = path });
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Note("data-folder", ex.GetType().Name);
            return "DataFolder.NotSaved";
        }
    }

    public DataMovePreview PlanDataMove(string chosen, CancellationToken ct = default)
    {
        _dataMove = null;
        static DataMovePreview No(string folder, string problem) => new(folder, 0, 0, 0, [], Problem: problem);
        try
        {
            var root = Path.GetFullPath(_rt.Root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            if ((Path.GetFullPath(chosen).TrimEnd('\\', '/') + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return No(chosen, "DataMove.Problem.Inside");
            var target = DataMove.TargetFor(chosen, DateOnly.FromDateTime(DateTime.Today));
            var plan = DataMove.Plan(_rt.Root, ct);
            _dataMove = (plan, target);
            return new DataMovePreview(target, plan.DataBytes, plan.Materials.Count, plan.MaterialBytes, plan.Missing, DataMove.FreeBytes(target));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Note("data-move", ex.GetType().Name);
            return No(chosen, "DataMove.Problem.Failed");
        }
    }

    public DataMoveResult MoveDataOut(bool withMaterials, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (_dataMove is not { } move) return new DataMoveResult("DataMove.Problem.Failed", null, null, []);
        var outcome = DataMove.Export(move.Plan, move.Target, withMaterials, DateOnly.FromDateTime(DateTime.Today), progress, ct);
        if (outcome.Problem is not (DataMoveProblem.None or DataMoveProblem.Cancelled)) Note("data-move", outcome.Problem.ToString());
        return new DataMoveResult(outcome.Problem == DataMoveProblem.None ? null : "DataMove.Problem." + outcome.Problem,
            outcome.Folder, outcome.Copied is { } copied ? LookOf(copied) : null, outcome.NotCopied);
    }
}
