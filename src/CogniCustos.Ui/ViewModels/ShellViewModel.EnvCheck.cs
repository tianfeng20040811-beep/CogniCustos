using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 24, 3.4 and 4.1: the shell runs 「检查这台电脑」 for Settings › General.</summary>
public sealed partial class ShellViewModel
{
    private void WireEnvCheck()
    {
        Settings.EnvCheck.RunRequested += () => _ = RunEnvCheckAsync();
    }

    /// <summary>R4f: in the background, the button grey while it runs; a check that throws says it did not finish.</summary>
    public async Task RunEnvCheckAsync()
    {
        var check = Settings.EnvCheck;
        if (check.IsRunning) return;
        check.Begin();
        IReadOnlyList<string> lines;
        try
        {
            lines = await _source.RunEnvCheckAsync();
            if (lines.Count == 0) lines = [Localizer.Get("EnvCheck.NotFinished")];
        }
        catch (Exception)
        {
            lines = [Localizer.Get("EnvCheck.NotFinished")];
        }

        check.End(lines);
    }

    /// <summary>The page copied the result: one line says so.</summary>
    public void SayEnvCheckCopied() => SetToast(Localizer.Get("EnvCheck.Copied"));
}
