namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 45, 1-7 B: made-up facts of a packaged copy; nothing is opened, the paths asked for are kept for the tests.</summary>
public sealed partial class DemoShellDataSource
{
    /// <summary>What 程序详情 shows; a test sets a development version or takes a file away.</summary>
    public SoftwareFacts SoftwareShown { get; set; } = new("1.0.20", "a1b2c3d", new DateOnly(2026, 12, 18), 22,
        @"C:\made-up\CogniCustos\THIRD-PARTY-NOTICES.txt", @"C:\made-up\CogniCustos\source");

    /// <summary>The files and folders 程序详情 asked to open (tests read it).</summary>
    public List<string> OpenedSoftwarePaths { get; } = [];

    /// <summary>What an Open press comes to; a test sets Gone or Failed.</summary>
    public SoftwareOpenResult SoftwareOpenAnswer { get; set; } = SoftwareOpenResult.Opened;

    public SoftwareFacts Software() => SoftwareShown;

    public SoftwareOpenResult OpenSoftwarePath(string path)
    {
        OpenedSoftwarePaths.Add(path);
        return SoftwareOpenAnswer;
    }
}
