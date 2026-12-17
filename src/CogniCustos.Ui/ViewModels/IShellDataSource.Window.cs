namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 24 (line B): the window layout and the environment check. Every member has a default, so sources without them keep working.</summary>
public partial interface IShellDataSource
{
    /// <summary>R2c: "adaptive" (the default) or "fixed"; anything else reads as adaptive.</summary>
    string WindowLayout() => ShellViewModel.LayoutAdaptive;

    /// <summary>Keep the layout choice for the next start. Null on success; failing to keep it never breaks the window.</summary>
    string? SetWindowLayout(string layout) => null;

    /// <summary>Design 21, Y5: the main window stays in front of other windows.</summary>
    bool KeepOnTop() => false;

    /// <summary>Keep the pin for the next start. Null on success; failing to keep it never breaks the window.</summary>
    string? SetKeepOnTop(bool on) => null;

    /// <summary>Design 54, R4: the parts of a card the student opened (true) or folded (false); a part never touched is not in it.</summary>
    IReadOnlyDictionary<string, bool> PartsOpen() => new Dictionary<string, bool>();

    /// <summary>Keep one part's state for the next start. Null on success; failing to keep it never breaks the window.</summary>
    string? SetPartOpen(string part, bool open) => null;

    /// <summary>
    /// Design 24, R4a: 「检查这台电脑」, one line per row. The real app runs <c>--env-check</c> in its own process; this
    /// default is the sample's fourteen made-up rows (design 39, Z9 adds Office).
    /// </summary>
    Task<IReadOnlyList<string>> RunEnvCheckAsync() => Task.FromResult(EnvCheckSample.Lines());

    /// <summary>Design 24, R7: the WebView2 Runtime the portal sign-in window needs is installed.</summary>
    bool WebView2Installed() => true;
}

/// <summary>The sample's fourteen rows (made up; no real computer in them).</summary>
public static class EnvCheckSample
{
    public static IReadOnlyList<string> Lines()
    {
        var zh = CogniCustos.Ui.Localization.Localizer.Current == CogniCustos.Ui.Localization.Localizer.Chinese;
        string L(string z, string e) => zh ? z : e;
        return
        [
            L("[通过] Windows 版本：Windows 10.0.22631, 64 位", "[Passed] Windows version: Windows 10.0.22631, 64-bit"),
            L("[通过] 处理器指令集：avx2", "[Passed] CPU instruction set: avx2"),
            L("[没通过] 显卡和 Vulkan：Sample Graphics 100。没有显卡加速，内置模型会慢一些", "[Failed] Graphics card and Vulkan: Sample Graphics 100. No graphics acceleration; the built-in model is slower"),
            L("[通过] VC++ 运行库：5 个文件都在", "[Passed] VC++ runtime files: all 5 files found"),
            L("[通过] 内置模型：qwen2.5-1.5b-instruct-q4_k_m.gguf，能运行", "[Passed] Built-in model: qwen2.5-1.5b-instruct-q4_k_m.gguf, runs"),
            L("[通过] 语音：本机模型 small，可用", "[Passed] Speech: local model small, ready"),
            L("[通过] WebView2：已装", "[Passed] WebView2: installed"),
            L("[通过] Ollama 和识图模型：没连上 Ollama。内置模型照常用，图片里的字本机也能读；想换更大的模型再装", "[Passed] Ollama and a vision model: Ollama is not reachable. The built-in model works as usual and text in pictures is read on this computer; install it only for a larger model"),
            L("[通过] Thunderbird：1 个配置", "[Passed] Thunderbird: 1 profile(s)"),
            L("[通过] 麦克风：1 个", "[Passed] Microphone: 1 found"),
            L("[通过] 数据文件夹可写：%USERPROFILE%\\AppData\\Local\\CogniCustos", "[Passed] Data folder writable: %USERPROFILE%\\AppData\\Local\\CogniCustos"),
            L("[通过] 程序文件夹可写：D:\\CogniCustos", "[Passed] App folder writable: D:\\CogniCustos"),
            L("[通过] 路径里的非英文字符：没有", "[Passed] Non-English characters in the path: none"),
            L("[通过] Office（打开 Word 和 PowerPoint 文件）：Word 有, PowerPoint 有", "[Passed] Office (to open Word and PowerPoint files): Word found, PowerPoint found"),
        ];
    }
}
