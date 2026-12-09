namespace CogniCustos.Ui.ViewModels;

/// <summary>User test round 2 (12-06): the reader's columns kept in memory, so a test can reopen the window and see them again.</summary>
public sealed partial class DemoShellDataSource
{
    /// <summary>Tests: what the reader last kept.</summary>
    public ReaderLayout KeptReaderLayout { get; set; } = ViewModels.ReaderLayout.Default;

    public ReaderLayout ReaderLayout() => KeptReaderLayout;

    public void SaveReaderLayout(ReaderLayout layout) => KeptReaderLayout = layout;
}
