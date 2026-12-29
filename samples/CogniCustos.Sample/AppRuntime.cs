using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// The one place that assembles a runtime for this demo.
///
/// It exists because "the settings test passes but the reader still says there is no model"
/// can only be answered if the GUI, the CLI checks and the diagnostics build the runtime the
/// same way. Before this, each entry point wired its own copy and they could drift.
/// </summary>
internal static class AppRuntime
{
    public const string OllamaUrl = "http://127.0.0.1:11434";
    /// <summary>The default vision tag (design 07, R6); the settings' VisionModel overrides it.</summary>
    public const string VisionModel = ModelRoleService.RecommendedVision; // user test 12-06 (#18): the thinking 2b wrote no answer

    /// <summary>
    /// What happened at start-up that the student should know (a copy of old data that failed, a data
    /// folder that could not be found): shown once in the window, never only on a console it does not have.
    /// </summary>
    public static List<string> StartupNotices { get; } = [];

    // design 50, C9: what the student chose at this start, so the window that opens next does not ask again
    private static bool? _bringOver;

    /// <summary>
    /// The data folder of this start. An explicit folder (argument or COGNICUSTOS_HOME) is never copied into: it is the home.
    /// Design 50, C9: old data is copied only with <paramref name="bringOver"/> true, which the start-up window passes on. A
    /// command cannot ask, so before the window has it works in a folder of its own and the window still asks.
    /// </summary>
    public static string Home(string? overrideRoot = null, bool? bringOver = null, IProgress<double>? progress = null)
    {
        if (bringOver is not null) _bringOver = bringOver;
        var root = DataHome.Resolve(overrideRoot);
        var (step, legacy) = OldData(overrideRoot, _bringOver);
        if (step == OldDataStep.Ask)
        {
            Console.WriteLine($"[data] data of an earlier copy is at {legacy}; the window asks whether to bring it over. This command leaves it alone.");
            var own = Path.Combine(root, DataHome.NotAskedFolderName);
            Directory.CreateDirectory(own);
            return own;
        }

        var prepared = DataHome.Prepare(root, step == OldDataStep.BringOver ? legacy : null, message => Console.WriteLine("[data] " + message), progress);

        if (prepared.Warning is not null && bringOver == true)
        {
            // the start-up window says it and lets the student try again; nothing was written into the new folder
            Console.Error.WriteLine(prepared.Warning);
            throw new IOException(prepared.Warning);
        }

        if (prepared.Warning is not null)
        {
            Console.Error.WriteLine(prepared.Warning);
            StartupNotices.Add(prepared.Warning);
        }

        if (prepared.Migrated) Console.WriteLine($"[data] moved from {prepared.MovedFrom} to {prepared.Root}");
        if (prepared.Notice is not null) StartupNotices.Add(prepared.Notice); // design 39, Z13b

        return prepared.Root;
    }

    /// <summary>
    /// Data of an earlier copy and what this start does about it. The pre-1.0.5 layout kept the data next to the exe; a
    /// sibling folder of an earlier version is looked in too (a new release is unzipped elsewhere).
    /// </summary>
    public static (OldDataStep Step, string? Folder) OldData(string? overrideRoot = null, bool? bringOver = null)
    {
        var explicitHome = !string.IsNullOrWhiteSpace(overrideRoot)
                           || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DataHome.RootVariable));
        if (explicitHome) return (OldDataStep.None, null);

        var root = DataHome.Resolve();
        var found = DataHome.FindLegacyData(AppContext.BaseDirectory, root);
        return (DataHome.NextStep(false, DataHome.IsEmptyData(root), found, bringOver), found);
    }

    /// <summary>
    /// The language of the question about old data: the one its settings name, else Windows'. The file is only read (the
    /// settings store may rewrite an older file, and the old copy stays as it is).
    /// </summary>
    public static string OldDataLanguage(string folder)
    {
        string? saved = null;
        try
        {
            var file = new[] { Path.Combine(folder, "state", "settings.json"), Path.Combine(folder, "settings.json") }.FirstOrDefault(File.Exists);
            if (file is not null)
            {
                using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
                if (json.RootElement.TryGetProperty(nameof(AppSettings.UiLanguage), out var value)) saved = value.GetString();
            }
        }
        catch (Exception)
        {
            // an unreadable settings file: Windows' language
        }

        return CogniCustos.Ui.Localization.Localizer.Match(Environment.GetEnvironmentVariable("COGNI_LANG"))
               ?? CogniCustos.Ui.Localization.Localizer.StartChoice(saved, System.Globalization.CultureInfo.CurrentUICulture);
    }

    /// <summary>Runtime + the vision adapter the reader uses for boxes without a text layer.</summary>
    public static (CogniCustosRuntime Runtime, OllamaVisionModel Vision) Build(string root,
        bool borrowLocalModel = true, Action<string>? log = null)
    {
        // the data folder is a setting: the database, models and downloaded files may live on
        // another drive while the settings stay in the per-user folder
        var settingsPath = Path.Combine(root, "state", "settings.json");
        var dataRoot = SettingsStore.Load(settingsPath).DataRoot;

        // a data folder that cannot be found (a drive not plugged in, a folder deleted): start on the default
        // folder this time and say so, instead of failing or creating an empty one there. The setting stays,
        // so plugging the drive back in and starting again uses it again (01 section 6)
        string? missingDataRoot = null;
        if (!string.IsNullOrWhiteSpace(dataRoot) && !DataHome.HoldsData(dataRoot))
        {
            missingDataRoot = dataRoot;
            dataRoot = null;
        }

        var runtime = log is null
            ? CogniCustosRuntime.Create(root, dataRoot)
            : CogniCustosRuntime.Create(root, dataRoot, log);

        // the desktop app injects the real HTTP and llama.cpp adapters after construction
        runtime.CloudModels.SetFactory((url, model, key) => new OpenAiCompatibleProvider(url, model, key));
        NativeModelLog.Sink = runtime.Note; // design 50, C2: the model library's errors, without paths
        runtime.LocalModels.BuiltInFactory = (path, gpu) =>
            new LlamaModelProvider(path, gpuLayers: gpu ? 99 : 0, preferVulkan: gpu) { PrefixFolder = Path.Combine(Path.GetDirectoryName(runtime.LocalModels.BuiltInPath.TrimEnd(Path.DirectorySeparatorChar)) ?? root, "prepared") };
        runtime.LocalModels.OllamaFactory = (url, model) => new OllamaModelProvider(url, model);

        // the local model named in the settings is registered behind any cloud model, so it can
        // answer when the cloud cannot be reached (plan F4)
        var saved = runtime.LocalModels.RegisterSaved();
        if (saved is not null) log?.Invoke($"local model registered: {saved.Id}");

        // the language is part of the settings: opening the app again keeps the one chosen last time.
        // COGNI_LANG still wins, so the CLI checks can exercise the other language without a window
        // with nothing saved, the first window start follows Windows' language and remembers it (user test 12-06, round 2)
        CogniCustos.Ui.Mvvm.AppThemes.Apply(SettingsStore.Load(runtime.SettingsPath).Theme); // design 49, R6: before the window shows
        var language = StartLanguage(runtime.SettingsPath, remember: Avalonia.Application.Current is not null);
        // without a window (--ask, --model-status ...) there is no Avalonia application to load the
        // interface dictionary from; only the prompt language applies then
        if (Avalonia.Application.Current is not null) CogniCustos.Ui.Localization.Localizer.SetLanguage(language);
        PromptCatalog.ConfigureLanguage(language);

        // design 44, step A: the mail accounts are read from here on; connecting waits for the daily read or a press
        runtime.UseMailAccounts(new CogniCustos.Adapters.MailKitImapConnector());

        // review item 9 (12-23): a settings file that could not be read is never passed over in silence
        if (SettingsNotice(SettingsStore.Trouble(settingsPath), Path.GetDirectoryName(settingsPath)!) is { } unread) StartupNotices.Add(unread);

        if (missingDataRoot is not null)
            StartupNotices.Add(PromptLanguage.L(
                $"设置里的数据文件夹现在找不到（{missingDataRoot}），这次先用默认的数据文件夹（{runtime.Root}）。接上那个盘后重新打开程序，就会用回它。",
                $"The data folder in the settings cannot be found right now ({missingDataRoot}), so this time the app uses the default one ({runtime.Root}). Plug that drive in and open the app again to use it again.",
                $"Folder data dalam tetapan tidak ditemui sekarang ({missingDataRoot}), jadi kali ini aplikasi menggunakan folder data lalai ({runtime.Root}). Sambungkan pemacu itu dan buka semula aplikasi untuk menggunakannya lagi."));

        // design 39, Z2 (R5): a saved cloud key or a mail app password this computer cannot open is said once at start; the mail
        // half is back with the accounts' block (design 44, R9; the 12-14 ruling had taken it out while nothing read with them)
        if (runtime.CloudModels.KeyUnreadable)
            StartupNotices.Add(PromptLanguage.L(
                "这台电脑读不出保存的云端模型密钥，请在设置里重新填写。",
                "The saved cloud model key cannot be read on this computer. Enter it again in Settings."));
        if (runtime.MailAccounts.Readable().Any(a => runtime.EmailAccounts.SecretUnreadable(a.Address)))
            StartupNotices.Add(PromptLanguage.L(
                "这台电脑读不出保存的邮箱应用专用密码，请在设置的「邮件读取」里重新填写。",
                "A saved mail app password cannot be read on this computer. Enter it again in Settings, under Mail reading."));

        // review S8 (12-07): the built-in model will be copied to a plain-English folder before its first answer: said now, before the copy
        if (runtime.LocalModels.Settings.LocalModelSource == "builtin"
            && runtime.LocalModels.FindBuiltIn() is { } builtInFile
            && CogniCustos.Adapters.LlamaModelProvider.MirrorPlan(builtInFile.Path) is { } mirrorPlan)
            StartupNotices.Add(mirrorPlan);

        // the vision model: the saved choice, else the default (the roles table picks an installed one, design 04, M11)
        // pictures are read only by an Ollama on this computer: the address from the settings is checked in Probe (design 07, R4)
        var vision = new OllamaVisionModel(runtime.LocalModels.OllamaBaseUrl, ModelRoleService.EffectiveVision(SettingsStore.Load(runtime.SettingsPath).VisionModel, VisionModel));
        runtime.Vision = vision;
        // design 22a, G7.1: the text reader that ships with the program reads first (its two model files: the data folder's
        // models\ocr, then models\ocr beside the program); without them pictures go to the vision model as before
        runtime.Ocr = CogniCustos.Adapters.OnnxOcrReader.Find(
            [.. new[] { dataRoot, root }.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => Path.Combine(r!, "models", "ocr")),
                Path.Combine(AppContext.BaseDirectory, "models", "ocr")]);
        WireModelRoles(runtime);

        if (borrowLocalModel) BorrowLocalModel(runtime);

        return (runtime, vision);
    }

    /// <summary>What the student is told when the settings file could not be read: what is in use now, and where the file went.</summary>
    internal static string? SettingsNotice(SettingsTrouble? trouble, string folder) => trouble switch
    {
        null => null,
        { FromCopy: true, Kept: null } => PromptLanguage.L(
            "设置文件正被别的程序占着，这次用的是上次打开程序时的设置。关掉这个程序，过一会儿再打开，就会用回最新的。",
            "Another program is holding the settings file, so this time the app uses the settings from the last time it was opened. Close the app and open it again in a while to use the latest ones."),
        { FromCopy: false, Kept: null } => PromptLanguage.L(
            "设置文件正被别的程序占着，这次先用默认设置。先不要改设置：关掉这个程序，过一会儿再打开，就会用回你的设置。",
            "Another program is holding the settings file, so this time the app uses the default settings. Do not change settings now: close the app and open it again in a while to use yours."),
        { FromCopy: true } => PromptLanguage.L(
            $"设置文件坏了，读不出来，这次用的是上次打开程序时的设置；那以后改过的设置要重新改。坏的那份留着，叫 {trouble.Kept}，在 {folder}。",
            $"The settings file is damaged and could not be read, so the app uses the settings from the last time it was opened. Change again what you changed after that. The damaged file is kept as {trouble.Kept} in {folder}.",
            $"Fail tetapan rosak dan tidak dapat dibaca, jadi aplikasi menggunakan tetapan daripada kali terakhir aplikasi dibuka. Ubah semula tetapan yang anda ubah selepas itu. Fail yang rosak disimpan sebagai {trouble.Kept} dalam {folder}."),
        _ => PromptLanguage.L(
            $"设置文件坏了，读不出来，这次用的是默认设置：语言、模型、邮件和门户地址要重新设置。换过数据文件夹的话，也到设置 › 隐私设置里选回原来的，日程和资料都还在那里。坏的那份留着，叫 {trouble.Kept}，在 {folder}。",
            $"The settings file is damaged and could not be read, so the app uses the default settings: set the language, the model, mail and the portal address again. If you had moved the data folder, choose it again in Settings › Privacy settings; your calendar and documents are still there. The damaged file is kept as {trouble.Kept} in {folder}.",
            $"Fail tetapan rosak dan tidak dapat dibaca, jadi aplikasi menggunakan tetapan lalai: tetapkan bahasa, model, e-mel dan alamat portal sekali lagi. Jika anda pernah mengalihkan folder data, pilih semula folder itu di Tetapan › Tetapan privasi; kalendar dan dokumen anda masih ada di sana. Fail yang rosak disimpan sebagai {trouble.Kept} dalam {folder}."),
    };

    /// <summary>
    /// The language this start uses: COGNI_LANG (the CLI checks), else the one saved last time ("zh-CN" counts as
    /// "zh"), else the system's interface language (zh-* Chinese, anything else English). A code the app has no
    /// dictionary for is passed over, never handed to the window.
    /// With <paramref name="remember"/> (a window start) and nothing saved at all, the system's choice is written
    /// into the settings, so a later change of the Windows language does not flip the app. That write goes through
    /// <see cref="SettingsStore.Update"/> (the same lock and one-step replace as every save) and sets UiLanguage only
    /// if it is still empty; a saved choice is never written again. <paramref name="system"/> is for the checks.
    /// </summary>
    public static string StartLanguage(string settingsPath, System.Globalization.CultureInfo? system = null, bool remember = false)
    {
        if (CogniCustos.Ui.Localization.Localizer.Match(Environment.GetEnvironmentVariable("COGNI_LANG")) is { } forced)
            return forced;

        var saved = SettingsStore.Load(settingsPath).UiLanguage;
        var chosen = CogniCustos.Ui.Localization.Localizer.StartChoice(saved, system ?? System.Globalization.CultureInfo.CurrentUICulture);
        if (!remember || !string.IsNullOrWhiteSpace(saved)) return chosen;

        try
        {
            var after = SettingsStore.Update(settingsPath, s => string.IsNullOrWhiteSpace(s.UiLanguage) ? s with { UiLanguage = chosen } : null);
            // someone saved a choice in between: that one wins
            return CogniCustos.Ui.Localization.Localizer.Match(after.UiLanguage) ?? chosen;
        }
        catch (Exception)
        {
            return chosen; // the folder cannot be written: this start still opens in the system's language
        }
    }

    /// <summary>The roles table's probes and tests, which need the adapters Core cannot see (design 04, 6.2).</summary>
    private static void WireModelRoles(CogniCustosRuntime runtime)
    {
        var roles = runtime.ModelRoles;
        roles.OllamaList = async (url, ct) =>
        {
            try
            {
                using var quick = CancellationTokenSource.CreateLinkedTokenSource(ct);
                quick.CancelAfter(OllamaModelProvider.ProbeTimeout);
                // review 12-07: no answer is "not running", never "running with nothing installed" (that offered a pull)
                var models = await new OllamaModelProvider(url, "probe").TryListModelsAsync(quick.Token).ConfigureAwait(false);
                return models is null ? new OllamaTags(false, []) : new OllamaTags(true, models);
            }
            catch (Exception)
            {
                return new OllamaTags(false, []);
            }
        };
        // design 29, R19: the one VoiceInput, shared with the microphones
        var voice = SpeechSetup.For(runtime);
        roles.SpeechStatus = () => SpeechSetup.Status(voice);
        roles.SpeechWantsModel = () => voice.WantsModel;
        roles.SpeechChoose = model => SpeechSetup.Choose(runtime, model);
        roles.SpeechInstallOffer = () => SpeechSetup.Offer(runtime, voice);
        roles.SpeechModelHere = () => SpeechSetup.SmallHere(voice); // design 60, R2
        roles.SpeechInstall = (choice, progress, ct) => SpeechSetup.InstallAsync(runtime, choice, progress, ct);
        // design 04, G14: the vision model is pulled only through the Ollama on this computer; review 3 #16b: the same address
        // the picture path uses (the settings' one), and nothing when that address is another machine
        roles.OllamaPull = (model, progress, ct) => runtime.LocalModels.OllamaIsLocal
            ? OllamaPull.PullAsync(runtime.LocalModels.OllamaBaseUrl, model, progress, ct)
            : Task.FromResult((false, PromptLanguage.L("识图只在这台电脑上做，设置里的 Ollama 地址不是本机。", "Pictures are only read on this computer, and the Ollama address in Settings is another machine.")));
        // review 3 #16a: a vision model chosen (or pulled) in Settings is used at once by the picture path and the reader
        roles.VisionChanged = model => runtime.Vision = new OllamaVisionModel(runtime.LocalModels.OllamaBaseUrl, model);
        roles.CloudTest = async (url, model, key, ct) => await new OpenAiCompatibleProvider(url, model, key).TestAsync(ct).ConfigureAwait(false);
        roles.VisionTest = async (model, ct) =>
        {
            // a 96 x 96 white picture with a black square, drawn here: nothing of the student's is sent
            var bgra = new byte[96 * 96 * 4];
            for (var y = 0; y < 96; y++)
                for (var x = 0; x < 96; x++)
                {
                    var dark = x is >= 28 and < 68 && y is >= 28 and < 68;
                    var i = (y * 96 + x) * 4;
                    bgra[i] = bgra[i + 1] = bgra[i + 2] = dark ? (byte)0 : (byte)255;
                    bgra[i + 3] = 255;
                }
            var started = DateTimeOffset.Now;
            var answer = await new OllamaVisionModel(runtime.LocalModels.OllamaBaseUrl, model)
                .DescribeAsync("图里是什么形状？用一个词回答。", CogniCustos.Documents.PngEncoder.FromBgra(96, 96, bgra), ct).ConfigureAwait(false);
            var ms = (long)(DateTimeOffset.Now - started).TotalMilliseconds;
            return string.IsNullOrWhiteSpace(answer) ? new RoleTestResult(false, ms, "the answer was empty") : new RoleTestResult(true, ms, answer.Trim());
        };
    }

    /// <summary>
    /// Register a local Ollama model as the session's fallback, but only when nothing else is
    /// available and only if one is already installed. This is what makes a fresh demo folder
    /// able to answer questions without a configuration step; it changes no settings on disk.
    /// </summary>
    /// <param name="handler">Only for the sample check: answers Ollama's calls instead of a real Ollama, and sees whether
    /// Ollama was asked at all (5d74b0f's check on tf/post-s1 reads the contacts record, which this branch does not have).</param>
    public static void BorrowLocalModel(CogniCustosRuntime runtime, HttpMessageHandler? handler = null)
    {
        try
        {
            // borrow when no LOCAL model is available: a configured cloud model needs a local one
            // behind it to fall back to (it used to count the cloud model and borrow nothing)
            var already = runtime.Models.All.Any(p =>
                p.Role == ModelRole.Reasoning && p.IsAvailable && p is not ICloudModelProvider);
            if (already) return;

            // 12-14 ruling, as the commands' NamedModel.BorrowWhenNone: only from Ollama on this computer. An address on another
            // computer is not even asked (design 45, 1-7 C: nothing goes there until Ollama is turned on), and a model borrowed from
            // it would answer without the check before sending (design 04, G15 wraps only the one chosen in Settings)
            if (!runtime.LocalModels.OllamaIsLocal) return;

            // a list answered within 2 s is Ollama running (its availability now also asks for one named model); at the address the
            // settings name (design 36, 5.4: a closed port there means no Ollama, it used to borrow from the default address anyway)
            var url = runtime.LocalModels.OllamaBaseUrl;
            var probe = new OllamaModelProvider(url, "probe", handler: handler);
            IReadOnlyList<string> listed;
            using (var quick = new CancellationTokenSource(OllamaModelProvider.ProbeTimeout))
                listed = probe.ListModelsAsync(quick.Token).GetAwaiter().GetResult();

            // models Ollama runs on its own servers are not local: never borrowed
            var installed = listed.Where(m => !LocalModelService.IsHostedModel(m)).ToList();
            var pick = installed.FirstOrDefault(m => m.StartsWith("qwen2.5:7b", StringComparison.OrdinalIgnoreCase))
                       ?? installed.FirstOrDefault(m => !m.Contains("vl", StringComparison.OrdinalIgnoreCase)
                                                       && !m.Contains("coder", StringComparison.OrdinalIgnoreCase)
                                                       && !m.Contains("r1", StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrWhiteSpace(pick)) return;

            runtime.AddModel(new OllamaModelProvider(url, pick, handler: handler));
            Console.WriteLine($"borrowed local model: {pick}");
        }
        catch
        {
            // borrowing is a convenience; failing to borrow must not stop the app
        }
    }
}
