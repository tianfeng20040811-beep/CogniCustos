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

            // nothing saved yet (a new data folder, a classmate's first start): the system's language, remembered once
            var zhCn = System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
            var enUs = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            var fresh = Path.Combine(root, "restart-first", "settings.json");
            SettingsStore.Save(fresh, new AppSettings { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b", UseGpu = true });
            var firstZh = AppRuntime.StartLanguage(fresh, zhCn, remember: true);
            var keptZh = SettingsStore.Load(fresh);
            var laterEn = AppRuntime.StartLanguage(fresh, enUs, remember: true); // Windows switched to English later
            var firstSavedOk = keptZh.UiLanguage == "zh" && keptZh.LocalModelSource == "ollama" && keptZh.OllamaModel == "qwen2.5:3b" && keptZh.UseGpu
                               && SettingsStore.Load(fresh).UiLanguage == "zh";
            var freshEn = Path.Combine(root, "restart-first-en", "settings.json");
            var firstEn = AppRuntime.StartLanguage(freshEn, enUs, remember: true);
            var savedEn = SettingsStore.Load(freshEn).UiLanguage;
            // a CLI start (no window) does not write anything
            var freshCli = Path.Combine(root, "restart-first-cli", "settings.json");
            var cliZh = AppRuntime.StartLanguage(freshCli, zhCn);
            var cliWrote = File.Exists(freshCli);
            // the student's choice wins over the system's
            SettingsStore.Save(freshEn, SettingsStore.Load(freshEn) with { UiLanguage = "en" });
            var chosenEn = AppRuntime.StartLanguage(freshEn, zhCn, remember: true);

            var ok = Environment.GetEnvironmentVariable("COGNI_LANG") is { Length: > 0 }
                         ? true // COGNI_LANG wins on purpose; the language lines are not meaningful then
                         : language == "zh" && regional == "zh"
                           && unknown == CogniCustos.Ui.Localization.Localizer.FromSystem(System.Globalization.CultureInfo.CurrentUICulture)
                           && firstZh == "zh" && laterEn == "zh" && firstSavedOk && firstEn == "en" && savedEn == "en"
                           && cliZh == "zh" && !cliWrote && chosenEn == "en";
            Console.WriteLine($"first    : no language saved + zh-CN -> {firstZh} (saved {keptZh.UiLanguage}, other settings kept {firstSavedOk}), later en-US -> {laterEn}; "
                              + $"en-US -> {firstEn} (saved {savedEn}); no window -> {cliZh}, wrote {cliWrote}; saved en + zh-CN -> {chosenEn}");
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
