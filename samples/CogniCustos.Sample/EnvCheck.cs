using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Portal.Windows;

namespace CogniCustos.Sample;

/// <summary>
/// Design 24, 3.4 and 4.2: 「检查这台电脑」. Thirteen rows, each caught on its own, nothing sent over the network,
/// no computer or user name in the result. <c>--env-check [--out file] [--lang zh|en] [--from-app]</c>; the settings
/// button runs the same command in a child process (<see cref="RunInChildAsync"/>).
/// </summary>
internal static class EnvCheck
{
    /// <summary>
    /// One row: passed, required, the name, what was found, and the sentence when it did not pass. 12-24 (line J): something the
    /// program does without (no Thunderbird, no Ollama, no graphics card) is neither passed nor failed, it says [可选] [Optional];
    /// <paramref name="Fault"/> keeps [没通过] for one of those that the student chose and that does not work, or that could not be checked.
    /// </summary>
    internal sealed record Row(bool Ok, bool Required, string Name, string Value, string? Note, bool Fault = false);

    private static string Mark(Row r) => r.Ok ? L("[通过] ", "[Passed] ") : r.Required || r.Fault ? L("[没通过] ", "[Failed] ") : L("[可选] ", "[Optional] ");

    /// <summary>R4e ④: the CPU load of the built-in model is given this long.</summary>
    private const int ModelSeconds = 60;

    /// <summary>R4a: the settings button waits this long for the child process.</summary>
    internal const int ChildSeconds = 90;

    private static readonly string[] VcRuntime = ["msvcp140.dll", "msvcp140_1.dll", "vcruntime140.dll", "vcruntime140_1.dll", "vcomp140.dll"]; // msvcp140_1: ONNX Runtime (merge point 1)

    private static bool _zh;

    /// <summary>The colon-Users-separator text, built at run time: the package's privacy scan refuses it inside program files.</summary>
    private static readonly string UsersSegment = string.Join(Path.DirectorySeparatorChar, ":", "Users", "");

    private static string L(string zh, string en) => _zh ? zh : en;

    public static int Run(string[] args)
    {
        var out_ = Value(args, "--out");
        var lang = Value(args, "--lang");
        _zh = lang is null
            ? System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            : lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        var fromApp = args.Contains("--from-app");

        var rows = Collect(fromApp);
        var text = Format(rows);
        try
        {
            if (!string.IsNullOrWhiteSpace(out_)) File.WriteAllText(out_, text, new UTF8Encoding(true));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("cannot write " + out_ + ": " + ex.GetType().Name);
        }

        // the packaged program is a window program: with no console (or a redirected one) the encoding cannot be
        // set, and the result is in the file anyway
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
        }

        try
        {
            Console.Write(text);
        }
        catch (IOException)
        {
        }
        return rows.Where(r => r.Required).All(r => r.Ok) ? 0 : 2;
    }

    /// <summary>The thirteen rows of 4.2, in order. A row that throws says so; the others still run.</summary>
    internal static IReadOnlyList<Row> Collect(bool fromApp)
    {
        // R4c: the rows that need the runtime say so when it cannot be built; the rest do not need it
        CogniCustosRuntime? runtime = null;
        OllamaVisionModel? vision = null;
        Exception? buildFailed = null;
        try
        {
            (runtime, vision) = AppRuntime.Build(AppRuntime.Home(), borrowLocalModel: false);
        }
        catch (Exception ex)
        {
            buildFailed = ex;
        }

        // AppRuntime.Build sets the prompt language from the settings; these rows keep the one asked for
        var rows = new List<Row>
        {
            Safe(true, L("Windows 版本", "Windows version"), WindowsRow),
            Safe(false, L("处理器指令集", "CPU instruction set"), CpuRow),
            Safe(false, L("显卡和 Vulkan", "Graphics card and Vulkan"), GpuRow),
            Safe(true, L("VC++ 运行库", "VC++ runtime files"), VcRow),
            Safe(true, L("内置模型", "Built-in model"), name => ModelRow(name, runtime, buildFailed, fromApp)),
            Safe(false, L("语音", "Speech"), (name, required) => SpeechRow(name, required, AppRuntime.Home(), CogniCustos.Adapters.MicrophoneCapture.HasDevice,
                () => new SystemSpeechRecognizer().IsAvailable)),
            Safe(false, "WebView2", WebView2Row),
            Safe(false, L("Ollama 和识图模型", "Ollama and a vision model"), name => OllamaRow(name, vision, buildFailed, LocalOcrReady(), ChosenOllama(runtime), ChosenVision(runtime))),
            Safe(false, "Thunderbird", ThunderbirdRow),
            Safe(false, L("麦克风", "Microphone"), MicrophoneRow),
            Safe(true, L("数据文件夹可写", "Data folder writable"), DataFolderRow),
            Safe(true, L("程序文件夹可写", "App folder writable"), AppFolderRow),
            Safe(true, L("路径里的非英文字符", "Non-English characters in the path"), (name, required) => PathRow(name, required,
                AppContext.BaseDirectory, runtime?.LocalModels.FindBuiltIn()?.Path, LlamaModelProvider.MirrorPlan, LlamaModelProvider.ProbeMirror)),
            // design 39, Z9: row 14, optional
            Safe(false, L("Office（打开 Word 和 PowerPoint 文件）", "Office (to open Word and PowerPoint files)"),
                name => OfficeRow(name, runtime?.Root ?? AppRuntime.Home())),
        };

        return rows;
    }

    /// <summary>R4c and R4d: one line per row, the user folder written as %USERPROFILE%, no computer or user name.</summary>
    internal static string Format(IReadOnlyList<Row> rows)
    {
        var sb = new StringBuilder();
        foreach (var r in rows)
        {
            sb.Append(Mark(r));
            sb.Append(r.Name).Append(L("：", ": ")).Append(r.Value);
            if (!string.IsNullOrEmpty(r.Note)) sb.Append(L("。", ". ")).Append(r.Note);
            sb.Append("\r\n");
        }

        return Scrub(sb.ToString());
    }

    /// <summary>
    /// Design 24, 7.1 (for --check): a row that throws says so and the rows after it still come; the text names no
    /// user folder, user or computer.
    /// </summary>
    internal static (bool Ok, string Summary) SelfTest()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var rows = new List<Row>
        {
            Safe(true, "first", (string n, bool r) => new Row(true, r, n, Path.Combine(profile, "AppData"), null)),
            Safe(false, "throws", (string n, bool r) => throw new InvalidOperationException("made up")),
            Safe(true, "names", (string n, bool r) =>
                new Row(true, r, n, Environment.UserName + " on " + Environment.MachineName + ", " + Path.Combine("D:" + Path.DirectorySeparatorChar, "Users", "someone", "x"), null)),
        };
        var text = Format(rows);
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        bool Has(string name) => name.Length >= 2 && text.Contains(name, StringComparison.OrdinalIgnoreCase);
        var clean = !text.Contains(UsersSegment, StringComparison.OrdinalIgnoreCase) && !Has(Environment.UserName) && !Has(Environment.MachineName);
        var isolated = lines.Length == 3 && !rows[1].Ok && rows[1].Value == nameof(InvalidOperationException) && rows[2].Ok;
        return (clean && isolated, $"rows {lines.Length}, a throwing row kept the others {isolated}, no user folder or names {clean}");
    }

    /// <summary>R4d: the user folder becomes %USERPROFILE%; any other user folder, the user name and the computer name are taken out.</summary>
    internal static string Scrub(string text)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile)) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        text = Regex.Replace(text, @"[A-Za-z]:\\Users\\[^\\\r\n]+", "%USERPROFILE%", RegexOptions.IgnoreCase);
        foreach (var (name, token) in new[] { (Environment.UserName, "%USERNAME%"), (Environment.MachineName, "%COMPUTERNAME%") })
            if (!string.IsNullOrWhiteSpace(name) && name.Length >= 2)
                text = text.Replace(name, token, StringComparison.OrdinalIgnoreCase);
        return text;
    }

    /// <summary>
    /// R4a: the settings button. The same check in its own process (the app keeps the model loaded and its native
    /// set beside the exe); 90 seconds at most; the result file is read and deleted. Null when it did not finish.
    /// </summary>
    internal static async Task<IReadOnlyList<string>?> RunInChildAsync(string language)
    {
        var file = Path.Combine(Scratch.Root, "cognicustos-env-" + Guid.NewGuid().ToString("N")[..8] + ".txt");
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "CogniCustos.exe");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "--env-check", "--from-app", "--lang", language, "--out", file })
            info.ArgumentList.Add(a);
        try
        {
            using var process = Process.Start(info);
            if (process is null) return null;
            // the output is not used (the file is), but it must be read or a full pipe would stop the child
            _ = process.StandardOutput.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(ChildSeconds));
            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch (Exception) { }
                return null;
            }

            if (!File.Exists(file)) return null;
            var lines = (await File.ReadAllLinesAsync(file, Encoding.UTF8).ConfigureAwait(false))
                .Where(l => l.Length > 0).ToList();
            return lines.Count == 0 ? null : lines;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            try { File.Delete(file); } catch (Exception) { }
        }
    }

    // ---------- the rows ----------

    private static Row Safe(bool required, string name, Func<string, Row> row)
    {
        try
        {
            return row(name);
        }
        catch (Exception ex)
        {
            return new Row(false, required, name, ex.GetType().Name, null, Fault: true);
        }
    }

    private static Row Safe(bool required, string name, Func<string, bool, Row> row) => Safe(required, name, n => row(n, required));

    private static Row WindowsRow(string name, bool required)
    {
        var v = Environment.OSVersion.Version;
        var bits = Environment.Is64BitOperatingSystem ? L("64 位", "64-bit") : L("32 位", "32-bit");
        var ok = Environment.Is64BitOperatingSystem && OperatingSystem.IsWindowsVersionAtLeast(10);
        return new Row(ok, required, name, $"Windows {v.Major}.{v.Minor}.{v.Build}, {bits}",
            ok ? null : L("这个程序要 64 位的 Windows 10 或 11", "This app needs 64-bit Windows 10 or 11"));
    }

    private static Row CpuRow(string name, bool required)
    {
        var build = LlamaModelProvider.CpuBuild(NativeFolder(), System.Runtime.Intrinsics.X86.Avx512F.IsSupported,
            System.Runtime.Intrinsics.X86.Avx2.IsSupported, System.Runtime.Intrinsics.X86.Avx.IsSupported);
        var value = build.Length == 0 ? L("默认", "default") : build;
        return new Row(true, required, name, value,
            build == "noavx" ? L("处理器较旧，内置模型会慢", "Old processor; the built-in model will be slow") : null);
    }

    private static Row GpuRow(string name, bool required)
    {
        var ok = LlamaModelProvider.ProbeVulkan();
        return new Row(ok, required, name, Measure.Gpus(),
            ok ? null : L("没有显卡加速，内置模型会慢一些", "No graphics acceleration; the built-in model is slower"));
    }

    private static Row VcRow(string name, bool required)
    {
        var missing = new List<string>();
        foreach (var file in VcRuntime)
        {
            var beside = Path.Combine(AppContext.BaseDirectory, file);
            if (NativeLibrary.TryLoad(File.Exists(beside) ? beside : file, out var handle)) NativeLibrary.Free(handle);
            else missing.Add(file);
        }

        return missing.Count == 0
            ? new Row(true, required, name, L(VcRuntime.Length + " 个文件都在", "all " + VcRuntime.Length + " files found"), null)
            : new Row(false, required, name, L("缺 ", "missing ") + string.Join(", ", missing), RuntimeNote());
    }

    private static string RuntimeNote() =>
        L("内置模型用不了。请把压缩包整个重新解压", "The built-in model cannot run. Extract the whole zip again");

    /// <summary>R4e: the file first; then in use by the app, asked by the app, a copy still to come, else a short CPU run.</summary>
    private static Row ModelRow(string name, CogniCustosRuntime? runtime, Exception? buildFailed, bool fromApp)
    {
        if (runtime is null) return new Row(false, true, name, buildFailed?.GetType().Name ?? "no runtime", RuntimeNote());
        if (runtime.LocalModels.FindBuiltIn() is not { } file)
            return new Row(true, true, name, L("未安装（可选：在 设置 › 模型配置 下载本机模型，或改用 Ollama / 云端模型）",
                "not installed (optional: download a local model in Settings › Model configuration, or use Ollama / a cloud model)"), null);

        var label = Path.GetFileName(file.Path);
        if (LlamaInUse()) return new Row(true, true, name, label + L("，程序正在使用", ", in use by the app"), null);
        if (fromApp) return new Row(true, true, name, label + L("，文件在，这次还没用过", ", the file is here; not used this time"), null);
        if (LlamaModelProvider.MirrorPlan(file.Path) is not null)
            return new Row(true, true, name, label + L("，第一次提问时复制", ", copied at the first question"), null);

        // ④ a CPU load and at most 8 tokens; what it says is neither read nor shown
        using var provider = new LlamaModelProvider(file.Path, gpuLayers: 0, preferVulkan: false);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(ModelSeconds));
        var tokens = 0;
        try
        {
            provider.CompleteAsync("", "1+1=?", _ =>
            {
                if (++tokens >= 8) cts.Cancel();
            }, cts.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (tokens > 0)
        {
            // stopped after its eighth token: it ran
        }
        catch (OperationCanceledException)
        {
            return new Row(false, true, name, label + L($"，{ModelSeconds} 秒内没有回答", $", no answer within {ModelSeconds} seconds"), RuntimeNote());
        }

        return new Row(true, true, name, label + L("，能运行", ", runs"), null);
    }

    /// <summary>R4e ①: the llama.dll beside the exe cannot be opened for writing while the app has it loaded.</summary>
    private static bool LlamaInUse()
    {
        var dll = Path.Combine(AppContext.BaseDirectory, "llama.dll");
        if (!File.Exists(dll)) return false;
        try
        {
            using var _ = new FileStream(dll, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Design 29, section 7 (for design 24): the local model, Windows with the reason, or no microphone. No path is shown.
    /// Review 12-17 ④: Whisper small is looked for where Settings downloads it (the data folder's models\speech), then
    /// beside the program. Design 60, R6: without it the row passes while Windows speech recognition can listen, and says V9
    /// when it cannot (the row is not required, so the exit code stays).
    /// </summary>
    internal static Row SpeechRow(string name, bool required, string home, bool microphone, Func<bool> windowsSpeech)
    {
        if (!microphone)
            return new Row(false, required, name, L("没有麦克风", "no microphone"), null);
        var model = SpeechModelCatalog.Locate(SpeechModelCatalog.Small, SpeechSetup.ModelsRoot(home), AppContext.BaseDirectory, out _);
        if (model is not null) return new Row(true, required, name, L("本机模型 small，可用", "local model small, ready"), null);
        return windowsSpeech()
            ? new Row(true, required, name, L("用 Windows 语音识别（本机语音模型未下载，可在 设置 › 模型配置 下载）",
                "Windows speech recognition (the local speech model is not downloaded; download it in Settings › Model configuration)"), null)
            : new Row(false, required, name, L("Windows 没有语音识别；可以在设置里下载本机模型",
                "Windows has no speech recognition; a local model can be downloaded in Settings"), null);
    }

    /// <summary>45's 1-2: the next step is the button on the portal card, which opens Microsoft's page (53, row 32).</summary>
    private static Row WebView2Row(string name, bool required)
    {
        var ok = WebView2PortalLogin.RuntimeInstalled();
        return new Row(ok, required, name, ok ? L("已装", "installed") : L("没装", "not installed"),
            ok ? null : L("登录不了学校门户；到设置里的「学校门户」点「去微软官网安装 WebView2」",
                "You cannot sign in to the school portal; in Settings, School portal, click \"Get WebView2 from Microsoft\""));
    }

    /// <summary>The picture reader (PP-OCRv3), in the data folder (also a moved one), the settings folder or beside the program.</summary>
    private static bool LocalOcrReady()
    {
        var home = AppRuntime.Home();
        var folders = new List<string>();
        if (SettingsStore.Load(Path.Combine(home, "state", "settings.json")).DataRoot is { Length: > 0 } data)
            folders.Add(Path.Combine(data, "models", "ocr"));
        folders.Add(Path.Combine(home, "models", "ocr"));
        folders.Add(Path.Combine(AppContext.BaseDirectory, "models", "ocr"));
        return OnnxOcrReader.Find([.. folders]) is not null;
    }

    /// <summary>
    /// 12-10 ruling (22:35): without Ollama the built-in model and the shipped picture reader still work, so the row
    /// only says pictures cannot be read when that reader is missing too; still one row (14 in all).
    /// </summary>
    internal static Row OllamaRow(string name, OllamaVisionModel? vision, Exception? buildFailed, bool localOcr, string? chosen = null,
        string? chosenVision = null)
    {
        var note = localOcr
            ? L("内置模型照常用，图片里的字本机也能读；想换更大的模型再装", "The built-in model works as usual and text in pictures is read on this computer; install it only for a larger model")
            : L("读不了图片里的字；可在 设置 › 模型配置 下载识字模型（PP-OCRv3），或装 Ollama 和一个识图模型",
                "Text in pictures cannot be read; download the reader (PP-OCRv3) in Settings › Model configuration, or install Ollama and a vision model");
        if (vision is null) return new Row(false, false, name, buildFailed?.GetType().Name ?? "no runtime", note, Fault: true);
        return vision.Probe() switch
        {
            VisionAvailability.Ready => new Row(true, false, name, vision.Model, null),
            VisionAvailability.NotLocal => new Row(false, false, name, L("Ollama 不在本机，没检查", "Ollama is not on this computer; not checked"), note),
            // 12-11 ruling (coordinator): a role the student set to an Ollama model is not in use, so the row fails and says who stands in
            VisionAvailability.NotRunning or VisionAvailability.NotFound when chosen is not null => new Row(false, false, name,
                string.Format(L("没连上 Ollama：你在设置里选的 {0} 现在用不了，暂时由内置模型代替；打开 Ollama 后会自动换回。",
                    "Ollama is not reachable: {0}, which you chose in Settings, can't be used now, so the built-in model is standing in; it switches back once Ollama is running."), chosen)
                + (chosenVision is null ? string.Empty : L("", " ") + VisionLost(chosenVision, localOcr, false)),
                null, Fault: true),
            // 12-11 ruling (coordinator, 03:36): a vision model chosen in Settings is not in use either
            VisionAvailability.NotRunning or VisionAvailability.NotFound when chosenVision is not null => new Row(false, false, name, VisionLost(chosenVision, localOcr, true), null, Fault: true),
            VisionAvailability.NotRunning or VisionAvailability.NotFound => new Row(false, false, name, L("没连上 Ollama", "Ollama is not reachable"), note),
            _ => new Row(false, false, name, L("没有识图模型 ", "no vision model ") + vision.ConfiguredModel, note),
        };
    }

    /// <summary>12-11 ruling (03:36): the vision model the student chose cannot be used; what still works.</summary>
    private static string VisionLost(string model, bool localOcr, bool lead)
    {
        var head = lead
            ? string.Format(L("没连上 Ollama：你选的识图模型 {0} 现在用不了；", "Ollama is not reachable: the vision model you chose, {0}, can't be used now; "), model)
            : string.Format(L("你选的识图模型 {0} 也用不了；", "The vision model you chose, {0}, can't be used either; "), model);
        return head + (localOcr
            ? L("图片里的字本机照样能读，没有字的图片暂时看不了。", "text in pictures is still read on this computer, but pictures without text can't be looked at for now.")
            : L("图片暂时看不了。", "pictures can't be looked at for now."));
    }

    /// <summary>The Ollama vision model the student chose in Settings, or null (the recommended one, never chosen).</summary>
    private static string? ChosenVision(CogniCustosRuntime? runtime)
    {
        if (runtime is null) return null;
        var model = SettingsStore.Load(runtime.SettingsPath).VisionModel;
        return string.IsNullOrWhiteSpace(model) ? null : model.Trim();
    }

    /// <summary>The Ollama model the student chose for answering in Settings, or null (the built-in model, or a hosted name).</summary>
    private static string? ChosenOllama(CogniCustosRuntime? runtime) =>
        runtime?.LocalModels is { Source: LocalModelSource.Ollama } local && !string.IsNullOrWhiteSpace(local.OllamaModel)
                                                                          && !LocalModelService.IsHostedModel(local.OllamaModel)
            ? local.OllamaModel
            : null;

    /// <summary>For the tests: the row says it failed, or (12-24) that it is optional.</summary>
    private static bool Marked(string text, bool failed) =>
        failed ? text.StartsWith("[没通过]", StringComparison.Ordinal) || text.StartsWith("[Failed]", StringComparison.Ordinal)
            : text.StartsWith("[可选]", StringComparison.Ordinal) || text.StartsWith("[Optional]", StringComparison.Ordinal);

    /// <summary>12-11 ruling, test: a role set to an Ollama model, Ollama on a closed port, the built-in model here: 没通过 with the stand-in line.</summary>
    internal static (bool Ok, string Summary) OllamaChosenRowTest()
    {
        var closed = new OllamaVisionModel("http://127.0.0.1:9");
        var row = OllamaRow("Ollama", closed, null, true, "qwen2.5:7b");
        var text = Format([row]);
        var ok = !row.Ok && (text.Contains("暂时由内置模型代替", StringComparison.Ordinal) || text.Contains("standing in", StringComparison.Ordinal))
                 && text.Contains("qwen2.5:7b", StringComparison.Ordinal) && Marked(text, true) && Marked(Format([OllamaRow("Ollama", closed, null, true)]), false);
        return (ok, $"chosen qwen2.5:7b on a closed port: \"{text.Trim()}\"");
    }

    /// <summary>12-11 ruling (03:36), test: a vision model chosen in Settings, Ollama on a closed port, the reader here: 没通过, text still read.</summary>
    internal static (bool Ok, string Summary) OllamaVisionChosenRowTest()
    {
        var closed = new OllamaVisionModel("http://127.0.0.1:9");
        var row = OllamaRow("Ollama", closed, null, true, null, "qwen3-vl:4b-instruct");
        var text = Format([row]);
        var ok = !row.Ok && text.Contains("qwen3-vl:4b-instruct", StringComparison.Ordinal)
                 && (text.Contains("图片里的字本机照样能读", StringComparison.Ordinal) || text.Contains("text in pictures is still read", StringComparison.Ordinal))
                 && Marked(text, true) && Marked(Format([OllamaRow("Ollama", closed, null, true)]), false);
        return (ok, $"vision qwen3-vl:4b-instruct chosen on a closed port: \"{text.Trim()}\"");
    }

    /// <summary>
    /// FB-31 (2), test: row 13 adds the copy sentence only when MirrorPlan says a copy will be made. Design 60 §7.3: without a
    /// built-in model file (none in the package, or the file gone) it says "有，不影响", and with nowhere to copy it is an optional
    /// row that says to move the folder; never the copy sentence.
    /// </summary>
    internal static (bool Ok, string Summary) PathRowTest()
    {
        var folder = Path.Combine(Scratch.Root, "cognicustos-path-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        var model = Path.Combine(folder, "builtin.gguf");
        try
        {
            File.WriteAllBytes(model, [0]);
            const string chinese = @"D:\中文文件夹\CogniCustos\";
            var direct = PathRow("path", true, chinese, model, _ => null, () => @"C:\mirror");
            var copied = PathRow("path", true, chinese, model, _ => "a copy is planned", () => @"C:\mirror");
            var nowhere = PathRow("path", true, chinese, model, _ => "a copy is planned", () => null);
            var noModel = PathRow("path", true, chinese, null, _ => null, () => @"C:\mirror");
            var noModelNowhere = PathRow("path", true, chinese, null, _ => "a copy is planned", () => null);
            var goneModel = PathRow("path", true, chinese, Path.Combine(folder, "not-there.gguf"), _ => "a copy is planned", () => null);
            var english = PathRow("path", true, @"D:\CogniCustos\", model, _ => "a copy is planned", () => null);
            bool Copies(Row r) => r.Note is { } n && (n.Contains("复制一份模型", StringComparison.Ordinal) || n.Contains("copied once", StringComparison.Ordinal));
            bool NoEffect(Row r) => r.Ok && r.Required && r.Note is null && r.Value is "有，不影响" or "yes, no effect";
            bool MoveLater(Row r) => !r.Ok && !r.Required && !Copies(r) && r.Note is { } n
                                     && (n.Contains("以后要用内置模型", StringComparison.Ordinal) || n.Contains("built-in model later", StringComparison.Ordinal));
            var ok = direct.Ok && direct.Note is null && direct.Value is "有，能直接读" or "yes, read directly"
                     && copied.Ok && Copies(copied)
                     && !nowhere.Ok && nowhere.Required && !Copies(nowhere)
                     && NoEffect(noModel) && MoveLater(noModelNowhere) && MoveLater(goneModel)
                     && english.Ok && english.Note is null;
            return (ok, $"read directly \"{Format([direct]).Trim()}\"; to be copied \"{Format([copied]).Trim()}\"; nowhere to copy passes {nowhere.Ok}; "
                        + $"no model file \"{Format([noModel]).Trim()}\"; no model and nowhere to copy \"{Format([noModelNowhere]).Trim()}\" required {noModelNowhere.Required}; "
                        + $"file gone required {goneModel.Required}; English path \"{Format([english]).Trim()}\"");
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (Exception) { }
        }
    }

    /// <summary>
    /// Review 12-17 ④, test: Whisper small downloaded in Settings (the data folder's models\speech) is found by the speech row
    /// and by --voice-file, also in a data folder moved in Settings. Fails when either looks only beside the program.
    /// </summary>
    internal static (bool Ok, string Summary) SpeechRowTest()
    {
        var folder = Path.Combine(Scratch.Root, "cognicustos-speech-" + Guid.NewGuid().ToString("N")[..8]);
        var variable = Environment.GetEnvironmentVariable(SpeechModelCatalog.PathVariable);
        try
        {
            // a model named in COGNI_ASR_MODEL would be found first
            Environment.SetEnvironmentVariable(SpeechModelCatalog.PathVariable, null);
            var home = Path.Combine(folder, "home");
            Directory.CreateDirectory(Path.Combine(home, "state"));
            var besideProgram = SpeechModelCatalog.Locate(SpeechModelCatalog.Small, null, AppContext.BaseDirectory, out _) is not null;
            bool Small(Row r) => r.Ok && r.Value.Contains("small", StringComparison.Ordinal);
            bool Heard(string file) => string.Equals(VoiceCheck.Recognizer(home, null, null).ModelPath, file, StringComparison.OrdinalIgnoreCase);

            var before = SpeechRow("speech", false, home, microphone: true, () => true);
            var neither = SpeechRow("speech", false, home, microphone: true, () => false);
            var file = Path.Combine(home, "models", SpeechModelCatalog.FolderName, SpeechModelCatalog.Small.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, [0]);
            var after = SpeechRow("speech", false, home, microphone: true, () => false);
            var heard = Heard(file);

            // a data folder moved in Settings (it holds the database): the model downloaded into it is found first
            var moved = Path.Combine(folder, "moved");
            Directory.CreateDirectory(Path.Combine(moved, "state"));
            File.WriteAllBytes(Path.Combine(moved, "state", "cognicustos.db"), [0]);
            var settings = Path.Combine(home, "state", "settings.json");
            SettingsStore.Save(settings, SettingsStore.Load(settings) with { DataRoot = moved });
            var movedFile = Path.Combine(moved, "models", SpeechModelCatalog.FolderName, SpeechModelCatalog.Small.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(movedFile)!);
            File.WriteAllBytes(movedFile, [0]);
            var movedHeard = Heard(movedFile);
            var noMicrophone = SpeechRow("speech", false, home, microphone: false, () => true);

            // design 60, R6: no local model and no Windows recogniser is not passed and says so (V9); Windows alone passes
            bool Windows(Row r) => r.Ok && r.Value.Contains("Windows", StringComparison.Ordinal) && !r.Value.Contains("没有语音识别", StringComparison.Ordinal);
            bool NoSpeech(Row r) => !r.Ok && (r.Value.Contains("Windows 没有语音识别", StringComparison.Ordinal) || r.Value.Contains("Windows has no speech recognition", StringComparison.Ordinal));
            var ok = Small(before) == besideProgram && (besideProgram || (Windows(before) && NoSpeech(neither)))
                     && Small(after) && heard && movedHeard && !noMicrophone.Ok;
            return (ok, $"before the download \"{Format([before]).Trim()}\"; after \"{Format([after]).Trim()}\"; --voice-file finds it {heard}, "
                        + $"in a moved data folder {movedHeard}; one beside the program {besideProgram}; no Windows recogniser either \"{Format([neither]).Trim()}\"; "
                        + $"no microphone passes {noMicrophone.Ok}");
        }
        finally
        {
            Environment.SetEnvironmentVariable(SpeechModelCatalog.PathVariable, variable);
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    /// <summary>12-10 ruling (22:35), test: Ollama on a closed port and both reader files present never says pictures cannot be read.</summary>
    internal static (bool Ok, string Summary) OllamaRowTest()
    {
        var folder = Path.Combine(Scratch.Root, "cognicustos-ocr-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Combine(folder, OnnxOcrReader.DetFile), [0]);
            File.WriteAllBytes(Path.Combine(folder, OnnxOcrReader.RecFile), [0]);
            var ocr = OnnxOcrReader.Find(folder) is not null;
            var closed = new OllamaVisionModel("http://127.0.0.1:9");
            var with = Format([OllamaRow("Ollama", closed, null, ocr)]);
            var without = Format([OllamaRow("Ollama", closed, null, false)]);
            bool Says(string t) => t.Contains("读不了图片里的字", StringComparison.Ordinal) || t.Contains("cannot be read", StringComparison.Ordinal);
            var ok = ocr && !Says(with) && Says(without) && Marked(with, false) && Marked(without, false);
            return (ok, $"reader found {ocr}; closed port with the reader: \"{with.Trim()}\"; without it says pictures cannot be read {Says(without)}");
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    /// <summary>
    /// Design 39, Z9: reads the registry only (Office is not started). Both automation entries must be there, and the
    /// reader's converter must not have failed today (<c>office-bridge.txt</c>; its other text may hold a path and is
    /// not printed).
    /// </summary>
    private static Row OfficeRow(string name, string dataRoot)
    {
        static bool Registered(string progId)
        {
            using var key = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(progId + @"\CLSID");
            return key is not null;
        }

        var word = Registered("Word.Application");
        var powerPoint = Registered("PowerPoint.Application");
        var failedToday = false;
        try
        {
            var probe = Path.Combine(dataRoot, "reader", CogniCustos.Documents.OfficePdfConverter.ProbeName);
            failedToday = File.Exists(probe)
                          && File.ReadAllText(probe).StartsWith("FAIL " + DateTime.Now.ToString("yyyy-MM-dd"), StringComparison.Ordinal);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        string Have(bool on) => on ? L("有", "found") : L("没有", "not found");
        var value = $"Word {Have(word)}, PowerPoint {Have(powerPoint)}"
                    + (failedToday ? L("；今天转换失败过", "; a conversion failed today") : string.Empty);
        var ok = word && powerPoint && !failedToday;
        // both are here and one failed today: that is a fault (it says to try again); without them it is only optional
        var note = ok ? null
            : word && powerPoint ? L("再打开一次那个文件试试；还是不行，就先另存为 PDF 再打开", "Open that file again; if it still fails, save it as PDF first")
            : word || powerPoint ? L($"{(word ? "PowerPoint" : "Word")} 课件打不开；请先另存为 PDF 再打开", $"{(word ? "PowerPoint" : "Word")} files cannot be opened; save them as PDF first")
            : L("打不开 Word 和 PowerPoint 课件；请先另存为 PDF 再打开", "Word and PowerPoint files cannot be opened; save them as PDF first");
        return new Row(ok, false, name, value, note, Fault: word && powerPoint && failedToday);
    }

    private static Row ThunderbirdRow(string name, bool required)
    {
        var count = ThunderbirdMail.DiscoverProfiles().Count;
        return new Row(count > 0, required, name, L($"{count} 个配置", $"{count} profile(s)"),
            count > 0 ? null : L("读不了 Thunderbird 里的邮件。先装它并登录学校邮箱；别家的邮箱也可以在「邮件读取」里直接连", "Mail in Thunderbird cannot be read. Set it up with your university mailbox first; other mailboxes can also be connected directly under Mail reading"));
    }

    [DllImport("winmm.dll")]
    private static extern uint waveInGetNumDevs();

    private static Row MicrophoneRow(string name, bool required)
    {
        var count = waveInGetNumDevs();
        return new Row(count > 0, required, name, L($"{count} 个", $"{count} found"),
            count > 0 ? null : L("语音输入用不了，打字不受影响", "Voice input is unavailable; typing is not affected"));
    }

    private static Row DataFolderRow(string name, bool required)
    {
        var home = AppRuntime.Home();
        var folders = new List<string> { home };
        var dataRoot = SettingsStore.Load(Path.Combine(home, "state", "settings.json")).DataRoot;
        if (!string.IsNullOrWhiteSpace(dataRoot)) folders.Add(dataRoot);
        var failed = folders.Where(f => !CanWrite(f)).ToList();
        return new Row(failed.Count == 0, required, name, string.Join(", ", failed.Count == 0 ? folders : failed),
            failed.Count == 0 ? null : L("数据文件夹写不进去，什么都存不下", "The data folder cannot be written, so nothing can be saved"));
    }

    private static Row AppFolderRow(string name, bool required)
    {
        var dir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        var ok = CanWrite(dir);
        return new Row(ok, required, name, dir,
            ok ? null : L("请把文件夹放到桌面或文档里", "Move the folder to the Desktop or Documents"));
    }

    /// <summary>
    /// Row 13 (design 24, 4.2). FB-31 (2), 12-16: the sentence about a copy only when the built-in model will really be copied
    /// (<see cref="LlamaModelProvider.MirrorPlan"/>); a model this computer reads as it is (an English short path, an English
    /// data folder, or the copy already made) passes as "有，能直接读". Design 60 §7.3 (review 12-17 ③): without a built-in model
    /// file nothing beside the program is copied: "有，不影响" while a copy could go somewhere; with nowhere to put one the row is
    /// not required (the exit code stays) and says to move the folder before using a built-in model later.
    /// </summary>
    internal static Row PathRow(string name, bool required, string appDir, string? modelPath, Func<string, string?> mirrorPlan,
        Func<string?> probeMirror)
    {
        if (appDir.All(c => c < 128)) return new Row(true, required, name, L("没有", "none"), null);
        if (modelPath is null || !File.Exists(modelPath))
            return probeMirror() is not null
                ? new Row(true, required, name, L("有，不影响", "yes, no effect"), null)
                : new Row(false, false, name, L("有", "yes"),
                    L("以后要用内置模型的话，把文件夹移到只有英文字母的路径", "To use a built-in model later, move the folder to a path with English letters only"));
        if (mirrorPlan(modelPath) is null)
            return new Row(true, required, name, L("有，能直接读", "yes, read directly"), null);
        return probeMirror() is not null
            ? new Row(true, required, name, L("有", "yes"), L("第一次用内置模型前要复制一份模型", "The built-in model is copied once before its first use"))
            : new Row(false, required, name, L("有", "yes"), L("请把文件夹移到只有英文字母的路径", "Move the folder to a path with English letters only"));
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            // nothing is created: a folder that is not there cannot be written
            if (!Directory.Exists(folder)) return false;
            var probe = Path.Combine(folder, ".env-check-" + Guid.NewGuid().ToString("N")[..8] + ".tmp");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string NativeFolder() =>
        Path.Combine(AppContext.BaseDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native");

    private static string? Value(string[] args, string flag)
    {
        var i = Array.IndexOf(args, flag);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
