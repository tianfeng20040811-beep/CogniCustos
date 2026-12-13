using CogniCustos.Portal.Windows;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Sample;

/// <summary>Design 24, R4a and R7: 检查这台电脑 in its own process, and whether the sign-in window can open at all.</summary>
public sealed partial class RuntimeShellDataSource
{
    public async Task<IReadOnlyList<string>> RunEnvCheckAsync() =>
        await EnvCheck.RunInChildAsync(Localizer.Current) ?? [Localizer.Get("EnvCheck.NotFinished")];

    public bool WebView2Installed() => WebView2PortalLogin.RuntimeInstalled();
}
