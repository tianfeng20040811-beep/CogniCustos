namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 14: the reader's quick bar reads the student's actions through the shell, and its gear opens Settings.</summary>
public sealed partial class ShellViewModel
{
    private void WireReaderActions()
    {
        Reader.LoadQuickActions = () =>
        {
            try
            {
                return _source.ReaderActions().Actions;
            }
            catch
            {
                return ReaderActionDefaults.Set().Actions;
            }
        };
        // opening Settings closes the reader (ToggleSettings does it)
        Reader.OpenQuickSettings = () => OpenSettingsSection("Section.Reader");
        Settings.Reader.Attach(_source, () => Reader.ReloadQuickActions());
    }
}
