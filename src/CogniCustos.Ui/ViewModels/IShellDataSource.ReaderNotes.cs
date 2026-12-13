namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 27, R41–R43: one result kept in the knowledge base as an AI summary.</summary>
public sealed record ReaderNote(string FilePath, string Name, int Page, string Body);

/// <summary>The name it was kept under (R42), or why not (S2).</summary>
public sealed record ReaderNoteSaved(string? Name, string? Failure);

public partial interface IShellDataSource
{
    /// <summary>Design 27, R41: kept with no file path, kind "summary", source "reader:" and the file's checksum.</summary>
    ReaderNoteSaved SaveReaderNote(ReaderNote note) => new(null, Localization.Localizer.Get("Knowledge.Error.Unsupported"));
}
