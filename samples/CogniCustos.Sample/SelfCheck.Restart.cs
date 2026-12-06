using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// User test 12-06, round 2: "whatever I changed it to last time stays that way next time I open it". Each
/// setting is changed the way the window changes it, then a new runtime on the same folder (a restart) reads it
/// back the way the window reads it at start. No mail, portal or model is touched.
/// </summary>
internal static partial class SelfCheck
{
    private static bool RestartChecks(string root)
    {
        try
        {
            var home = Path.Combine(root, "restart");
            var source = new RuntimeShellDataSource(CogniCustosRuntime.Create(home));
            var filesRoot = Path.Combine(root, "restart-course-files");

            // what the person changes in the window
            source.LanguageChanged("zh");
            source.SetGpu(true);
            var cloudSaved = source.SetCloudEnabled(false) is null;
            var checkSaved = source.SetOutboundModelCheck(false) is null;
            source.SetMcp(false);
            var filesSaved = source.SetPortalFilesRoot(filesRoot) is null;
            var lookSaved = source.SetStudyPlanBusyLook("navy") is null;
            var prefsSaved = source.SaveReadingPreferences(new CogniCustos.Ui.ViewModels.ReadingPreferences("en", "brief", false)) is null;

            // the app is opened again
            var settingsPath = Path.Combine(home, "state", "settings.json");
            var again = CogniCustosRuntime.Create(home);
            var back = new RuntimeShellDataSource(again);
            var language = AppRuntime.StartLanguage(settingsPath);
            var gpu = back.GpuEnabled();
            var cloud = again.CloudModels.Enabled;
            var check = again.ModelCheckState();
            var mcp = again.McpOn;
            var files = back.PortalFiles();
            var look = back.StudyPlanBusyLook();
            var prefs = back.ReaderActions().Preferences;

            // a code saved by hand or by an older build ("zh-CN") still opens in Chinese; one the app does not have opens in the default
            SettingsStore.Save(settingsPath, SettingsStore.Load(settingsPath) with { UiLanguage = "zh-CN" });
            var regional = AppRuntime.StartLanguage(settingsPath);
            SettingsStore.Save(settingsPath, SettingsStore.Load(settingsPath) with { UiLanguage = "fr" });
            var unknown = AppRuntime.StartLanguage(settingsPath);

            var ok = Environment.GetEnvironmentVariable("COGNI_LANG") is { Length: > 0 }
                         ? true // COGNI_LANG wins on purpose; the language lines are not meaningful then
                         : language == "zh" && regional == "zh" && unknown == CogniCustos.Ui.Localization.Localizer.Current;
            ok = ok && gpu && cloudSaved && !cloud && checkSaved && check is { ChosenByStudent: true, On: false } && !mcp
                 && filesSaved && !files.IsDefault && string.Equals(Path.GetFullPath(files.Root), Path.GetFullPath(filesRoot), StringComparison.OrdinalIgnoreCase)
                 && lookSaved && look == "navy" && prefsSaved && prefs == new CogniCustos.Ui.ViewModels.ReadingPreferences("en", "brief", false);
            Console.WriteLine($"restart  : language {language} (zh-CN -> {regional}, fr -> {unknown}), gpu {gpu}, cloud on {cloud}, send check {check.On}/{check.ChosenByStudent}, "
                              + $"mcp {mcp}, course files kept {!files.IsDefault}, plan look {look}, reading prefs {prefs.Language}/{prefs.Depth}/{prefs.KeepTerms}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"restart  : CHECK FAIL {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
