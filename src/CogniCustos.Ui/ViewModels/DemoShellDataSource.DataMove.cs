namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 49, 5-4: made-up answers for 搬到另一台电脑 and for a data folder that already holds data; nothing is copied.</summary>
public sealed partial class DemoShellDataSource
{
    /// <summary>What <see cref="LookAtDataFolder"/> says; a test or a picture sets it.</summary>
    public DataFolderLook FolderLook { get; set; } = new(DataFolderKind.Empty);

    /// <summary>What <see cref="PlanDataMove"/> says; the folder is the chosen one.</summary>
    public DataMovePreview MovePlan { get; set; } = new(string.Empty, 12_582_912, 14, 86_507_520,
        [@"D:\made-up\CST334\Lecture 03 - Process scheduling.pdf", @"E:\made-up\Tutorial 5 answers.docx"], Free: 15_032_385_536);

    public DataMoveResult MoveResult { get; set; } = new(null, @"E:\CogniCustos-2026-12-23", new DataFolderLook(DataFolderKind.HasData, 42, 1, 16), []);

    /// <summary>A test holds the copy here to see its progress, or to cancel it.</summary>
    public ManualResetEventSlim? MoveHold { get; set; }

    /// <summary>What was asked: "look &lt;folder&gt;", "use &lt;folder&gt;", "plan &lt;folder&gt;", "move True".</summary>
    public List<string> MoveAsked { get; } = [];

    public DataFolderLook LookAtDataFolder(string path)
    {
        lock (MoveAsked) MoveAsked.Add("look " + path);
        return FolderLook;
    }

    public string? UseDataFolder(string path)
    {
        lock (MoveAsked) MoveAsked.Add("use " + path);
        return null;
    }

    public DataMovePreview PlanDataMove(string chosen, CancellationToken ct = default)
    {
        lock (MoveAsked) MoveAsked.Add("plan " + chosen);
        return MovePlan with { Folder = chosen };
    }

    public DataMoveResult MoveDataOut(bool withMaterials, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        lock (MoveAsked) MoveAsked.Add("move " + withMaterials);
        progress?.Report(0.4);
        try
        {
            MoveHold?.Wait(TimeSpan.FromSeconds(20), ct);
        }
        catch (OperationCanceledException)
        {
            return new DataMoveResult("DataMove.Problem.Cancelled", null, null, []);
        }

        return MoveResult;
    }
}
