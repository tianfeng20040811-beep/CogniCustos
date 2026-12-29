using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 45, 1-7 B: the shell reads Settings › 程序详情 from the data source and opens what it points at.</summary>
public sealed partial class ShellViewModel
{
    private void WireSoftware()
    {
        var software = Settings.Software;
        software.RefreshRequested += () => software.Set(_source.Software());
        software.OpenRequested += path =>
        {
            var result = _source.OpenSoftwarePath(path);
            software.ShowOpenResult(result);
            // gone since the section opened: its row says so now, in place of the button
            if (result == SoftwareOpenResult.Gone) software.Set(_source.Software());
        };
        software.ComputerCheckRequested += () => OpenSettingsSection("Section.General");
        software.Set(_source.Software());
    }

    /// <summary>The page copied the facts: the same line as 检查这台电脑's copy says so.</summary>
    public void SaySoftwareCopied() => SetToast(Localizer.Get("EnvCheck.Copied"));
}
