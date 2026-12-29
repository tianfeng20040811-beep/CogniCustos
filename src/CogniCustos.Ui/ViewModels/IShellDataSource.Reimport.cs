namespace CogniCustos.Ui.ViewModels;

public partial interface IShellDataSource
{
    /// <summary>
    /// Design 46, 2-3 R2: a look at every material's file, in the background, when the knowledge page opens; the ids of the
    /// materials whose file now holds something else. Unchanged older materials learn their file's size and SHA-256 on the way (R1).
    /// </summary>
    Task<IReadOnlyList<string>> KnowledgeChangedFilesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
}
