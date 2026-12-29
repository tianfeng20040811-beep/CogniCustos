using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 08, 6.2: <c>--measure</c> times the local model (first piece of text, cold and warm, and the
/// whole answer) and the knowledge-base search, and writes a results folder for chapter 6 of the report:
///
///   CogniCustos.Sample.exe --measure [--model ollama:&lt;name&gt; | builtin] [--runs N]
///                          [--only machine|model|retrieval|storage|round2|evidence-cross] [--out &lt;folder&gt;] [--label &lt;label&gt;]
///                          [--lang zh|en] [--summarise &lt;results folder&gt;]
///
/// Everything asked and searched is made up here; the real settings are only read (M9). The results
/// hold no computer name, user name or path (M10).
/// </summary>
internal static partial class Measure
{
    public const int SampleTimeoutSeconds = 120;
    private const int FailuresInARow = 3;

    /// <summary>The five fixed questions (design 08, 6.2).</summary>
    public static readonly (string Id, string Text)[] Sentences =
    [
        ("S1", "用一句话介绍你能帮我做什么。"),
        ("S2", "Explain in two sentences what a use case diagram is."),
        ("S3", "帮我在下周三下午两点到四点安排复习数据库。"),
        ("S4", "函数依赖和多值依赖有什么区别？举一个例子。"),
        ("S5", "Add a task: submit the SDLC group report by Friday."),
    ];

    /// <summary>Twenty fixed searches: Q01-Q14 use corpus words, Q15-Q17 the topics in other words, Q18-Q20 nothing of it (M8).</summary>
    public static readonly (string Id, string Kind, string Text)[] Queries =
    [
        ("Q01", "corpus", "第三范式 传递依赖"),
        ("Q02", "corpus", "BCNF candidate key"),
        ("Q03", "corpus", "用例图 参与者"),
        ("Q04", "corpus", "include extend use case"),
        ("Q05", "corpus", "round robin time quantum"),
        ("Q06", "corpus", "上下文切换 寄存器"),
        ("Q07", "corpus", "三次握手 SYN"),
        ("Q08", "corpus", "TIME_WAIT ACK"),
        ("Q09", "corpus", "需求追踪矩阵 测试用例"),
        ("Q10", "corpus", "in-order traversal binary search tree"),
        ("Q11", "corpus", "matrix organisation project manager"),
        ("Q12", "corpus", "COCOMO effort lines of code"),
        ("Q13", "corpus", "mock objects dependencies"),
        ("Q14", "corpus", "guard condition transition"),
        ("Q15", "rephrased", "电脑同时开着好几个软件时谁先用处理器"),
        ("Q16", "rephrased", "两台机器开始说话之前要先打招呼吗"),
        ("Q17", "rephrased", "怎么知道自己写的小功能没出错"),
        ("Q18", "unrelated", "今晚吃什么"),
        ("Q19", "unrelated", "明天天气怎么样"),
        ("Q20", "unrelated", "推荐一部电影"),
    ];

    /// <summary>Ten made-up topics, each a set of sentences the lecture pages are drawn from (M8, M9).</summary>
    private static readonly string[][] Topics =
    [
        ["第一范式要求每个属性都是原子值。", "Second normal form removes partial dependency on a composite key.", "第三范式消除传递依赖，函数依赖决定了表怎么拆分。",
         "BCNF requires every determinant to be a candidate key.", "多值依赖出现时要考虑第四范式。", "Normalisation reduces update anomalies in a relational schema."],
        ["用例图描述参与者和系统之间的交互。", "An actor is a role outside the system boundary.", "include 关系表示一个用例总会调用另一个用例。",
         "Extend relationships add optional behaviour at an extension point.", "系统边界用一个矩形表示。", "Use case descriptions list the main flow and alternative flows."],
        ["Round robin scheduling gives each process a fixed time quantum.", "最短作业优先可以降低平均等待时间。", "Priority scheduling may cause starvation of low priority processes.",
         "上下文切换会保存寄存器和程序计数器。", "The ready queue holds processes waiting for the CPU.", "多级反馈队列根据进程的行为调整优先级。"],
        ["TCP 连接建立需要三次握手。", "The client sends SYN, the server answers SYN-ACK, and the client replies ACK.", "四次挥手用于关闭连接。",
         "Sequence numbers let the receiver reorder segments.", "TIME_WAIT 状态保证最后一个 ACK 能够到达。", "Flow control uses the receive window advertised by the peer."],
        ["需求追踪矩阵把需求和测试用例对应起来。", "Forward traceability links each requirement to design and code.", "Backward traceability shows why a component exists.",
         "需求变更时要更新追踪矩阵。", "Non-functional requirements also need acceptance criteria.", "每条需求要有唯一编号。"],
        ["二叉查找树的左子树的值都小于根节点。", "In-order traversal of a binary search tree visits keys in sorted order.", "插入和查找的平均时间复杂度是 O(log n)。",
         "A degenerate tree behaves like a linked list.", "AVL 树通过旋转保持平衡。", "Deleting a node with two children uses its in-order successor."],
        ["职能型组织按部门划分职责。", "A matrix organisation gives staff both a functional and a project manager.", "项目型组织中项目经理拥有最大的权力。",
         "Span of control is the number of people a manager supervises.", "扁平结构减少管理层级。", "Organisational culture affects how projects are run."],
        ["功能点分析根据输入、输出和文件数量估算规模。", "COCOMO estimates effort from thousands of lines of code.", "类比估算参考以前相似项目的数据。",
         "Bottom-up estimation sums the cost of each work package.", "估算要留出风险储备。", "Earned value compares planned cost with actual cost."],
        ["单元测试检查一个函数在给定输入下的输出。", "A test fixture prepares the state a test needs.", "Mock objects replace dependencies that are slow or hard to control.",
         "边界值分析选取输入范围的边缘。", "Code coverage reports which lines the tests executed.", "测试先行开发先写失败的测试再写实现。"],
        ["状态机由状态、事件和转换组成。", "A guard condition must be true for a transition to fire.", "初始状态用实心圆表示。",
         "Entry and exit actions run when a state is entered or left.", "复合状态可以包含子状态。", "A state machine diagram models the life cycle of one object."],
    ];

    private static readonly string[] SampleColumns =
        ["model_id", "backend", "state", "sentence", "run", "ok", "ttft_ms", "total_ms", "output_chars", "eval_tokens", "tokens_per_s", "load_ms", "error"];
    private static readonly string[] SummaryColumns =
        ["model_id", "backend", "state", "sentence", "samples_ok", "samples_failed", "ttft_median_ms", "ttft_p90_ms", "ttft_min_ms", "ttft_max_ms", "total_median_ms", "total_p90_ms", "note"];
    private static readonly string[] RetrievalColumns = ["passages", "mode", "query", "kind", "run", "ms", "hits"];
    private static readonly string[] RetrievalSummaryColumns = ["passages", "mode", "samples", "median_ms", "p90_ms", "max_ms", "first_query_ms", "queries_with_hits"];

    /// <summary>The words the note must never use (M11).</summary>
    public static readonly string[] JudgingWords = ["fast", "slow", "only", "just", "smooth", "quick", "快", "慢", "仅", "只需", "流畅"];

    // ------------------------------------------------------------------ entry points

    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        if (Arg("--summarise") is { } existing)
        {
            if (!Directory.Exists(existing)) { Console.Error.WriteLine("summarise: the folder does not exist"); return 2; }
            Summarise(existing);
            Console.WriteLine("done: " + Path.GetFileName(existing.TrimEnd('\\', '/')));
            return 0;
        }

        // --kbfind-try "q1|q2|...": the first two retrieval passes on library E for each question, no model (picks the kbkeys question)
        if (Arg("--kbfind-try") is { } tries) return KbFindTry(tries.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        var only = Arg("--only");
        if (only is not null && only is not ("machine" or "model" or "retrieval" or "storage" or "round2" or "evidence-cross"))
        {
            Console.Error.WriteLine("--only takes machine, model, retrieval, storage, round2 or evidence-cross");
            return 2;
        }

        var runs = int.TryParse(Arg("--runs"), out var r) && r is > 0 and <= 100 ? r : 10;
        var label = CleanLabel(Arg("--label"));

        // the real settings are only read (M9): the configuration folder as the app finds it, never prepared or migrated
        var configRoot = DataHome.Resolve();
        var settings = SettingsStore.Load(Path.Combine(configRoot, "state", "settings.json"));
        var dataRoot = DataHome.ResolveDataRoot(configRoot, settings.DataRoot);
        var language = Arg("--lang") is "en" or "zh" ? Arg("--lang")! : settings.UiLanguage is { } ui && ui.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
        PromptCatalog.ConfigureLanguage(language);

        var parent = Arg("--out") ?? Path.Combine(Environment.CurrentDirectory, "measure-results");
        string folder;
        try
        {
            folder = NewFolder(parent, label);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("cannot write the results folder: " + ex.Message);
            return 2;
        }

        var session = new Session(folder);
        var exit = 0;
        try
        {
            var machine = Machine(label, language, runs);
            var power = machine.First(kv => kv.Key == "power").Value;
            if (power == "battery") session.Log("power: battery (plug in for steadier numbers)");

            var work = Path.Combine(folder, "work");
            Directory.CreateDirectory(work);

            if (only is null or "model")
            {
                var skipped = MeasureModel(session, settings, dataRoot, Arg("--model"), runs, language, work, machine);
                if (skipped && only == "model") exit = 1;
            }
            else
            {
                Fill(machine, ("model_id", "not measured"), ("backend", "not measured"), ("model_file_mb", ""), ("ollama_version", ""), ("model_in_vram_percent", ""));
            }

            WriteKeyValues(Path.Combine(folder, "machine.csv"), machine);

            if (only is null or "retrieval")
                foreach (var passages in new[] { 200, 2000 }) MeasureRetrieval(session, work, passages, runs);

            if (only is null or "storage") WriteStorage(folder, configRoot, dataRoot);
            if (only is null or "round2" or "evidence-cross")
                MeasureRound2(session.Log, folder, settings, Arg("--model"), language, work, crossOnly: only == "evidence-cross");   // design 34, 5.3; design 43, 7.5

            DeleteWork(work);
            Summarise(folder);
            session.Log("done: " + Path.GetFileName(folder));
        }
        catch (Exception ex)
        {
            session.Log("stopped: " + ex.GetType().Name + ": " + Shorten(ex.Message));
            exit = exit == 0 ? 1 : exit;
        }

        return exit;
    }

    /// <summary><c>--measure-one</c>: one cold sample of the built-in model in its own process (M4); the result goes to <c>--result</c>.</summary>
    public static int RunOne(string[] args)
    {
        string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var file = Arg("--model-file");
        var result = Arg("--result");
        var sentence = Sentences.FirstOrDefault(s => s.Id == Arg("--sentence")).Text;
        var systemFile = Arg("--system-file");
        if (file is null || result is null || sentence is null || systemFile is null) return 2;
        PromptCatalog.ConfigureLanguage(Arg("--lang") ?? "zh");
        var gpu = args.Contains("--gpu");
        var system = File.ReadAllText(systemFile, Encoding.UTF8);
        var provider = new LlamaModelProvider(file, gpuLayers: gpu ? 99 : 0, preferVulkan: gpu);
        var sample = TimeFirstPiece(provider, system, sentence, () => null);
        File.WriteAllText(result, sample.Ok ? "ok," + sample.TtftMs.ToString("0", CultureInfo.InvariantCulture) : "fail," + Shorten(sample.Error ?? "error"), Encoding.UTF8);
        provider.Dispose();
        return 0;
    }

    /// <summary>
    /// For <c>--check</c>: the whole pipeline with a made-up streaming model and a 20-passage corpus. No network,
    /// no real model; the results folder is written under <paramref name="folder"/>.
    /// </summary>
    public static bool DryRun(string folder, out string summary)
    {
        summary = string.Empty;
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            var session = new Session(folder) { Quiet = true };
            var machine = Machine("check", "zh", 2);
            var fake = new MadeUpStreaming();
            Fill(machine, ("model_id", fake.Id), ("backend", "made-up"), ("model_file_mb", ""), ("ollama_version", ""), ("model_in_vram_percent", ""));
            WriteKeyValues(Path.Combine(folder, "machine.csv"), machine);
            TimeModel(session, fake, fake.Id, "made-up", "system", 2, (_, _) => TimeFirstPiece(fake, "system", "q", () => null), () => null);
            var work = Path.Combine(folder, "work");
            Directory.CreateDirectory(work);
            MeasureRetrieval(session, work, 20, 2);
            var round2 = DryRunRound2(folder, out var round2Summary);   // design 34, 5.3
            // 12-11: as in the package, where eval\ is not shipped: the evidence row says why and the check stays green
            var bare = Path.Combine(Scratch.Root, "cc-round2-bare-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(bare);
            bool round2Bare;
            string bareSummary;
            try { round2Bare = DryRunRound2(bare, out bareSummary, [bare]); }
            finally { try { Directory.Delete(bare, true); } catch (IOException) { } }
            round2 &= round2Bare;
            round2Summary += $"; without eval\\: {bareSummary}";
            DeleteWork(work);
            Summarise(folder);
            var rows = MeasureStats.ReadCsv(Path.Combine(folder, "ttft_samples.csv")).Count
                       + MeasureStats.ReadCsv(Path.Combine(folder, "retrieval_samples.csv")).Count;
            var files = Directory.GetFiles(folder).Length;
            var readme = File.ReadAllText(Path.Combine(folder, "README.md"));
            var words = JudgingWords.Where(w => ContainsWord(readme, w)).ToList();
            var workLeft = Directory.Exists(work);
            var clean = words.Count == 0 && !workLeft;
            summary = $"dry run rows {rows}, files {files}, {round2Summary}" + (words.Count > 0 ? $", note uses {string.Join("/", words)}" : "") + (workLeft ? ", work folder left" : "");
            // 2 states x 5 sentences x 2 runs = 20 model rows; 20 queries x 2 runs + 1 first query = 41 search rows
            return rows == 20 + 41 && files >= 9 && clean && round2;
        }
        catch (Exception ex)
        {
            summary = "failed: " + ex.Message;
            return false;
        }
    }

    // ------------------------------------------------------------------ the model

    /// <summary>Times the model the settings name (or <c>--model</c>); returns true when the model part was skipped (M1).</summary>
    private static bool MeasureModel(Session session, AppSettings settings, string dataRoot, string? choice, int runs, string language, string work,
        List<KeyValuePair<string, string>> machine)
    {
        void Skip(string why)
        {
            session.Log($"model: skipped ({why})");
            Fill(machine, ("model_id", "skipped"), ("backend", ""), ("model_file_mb", ""), ("ollama_version", ""), ("model_in_vram_percent", ""));
        }

        // the system prompt a real turn sends (M2), from a throwaway runtime in the work folder
        var promptHome = Path.Combine(work, "prompt-home");
        var system = CogniCustosRuntime.Create(promptHome).ChatSystemPromptText();

        var useOllama = choice is not null ? choice.StartsWith("ollama:", StringComparison.OrdinalIgnoreCase) : settings.LocalModelSource == "ollama";
        var useBuiltin = choice is not null ? choice == "builtin" : !useOllama && !string.IsNullOrWhiteSpace(settings.LocalModelFile);
        if (choice is not null && !useOllama && !useBuiltin)
        {
            Skip("--model takes ollama:<name> or builtin");
            return true;
        }

        if (useOllama)
        {
            var model = choice is not null ? choice["ollama:".Length..] : settings.OllamaModel;
            if (string.IsNullOrWhiteSpace(model)) { Skip("no local model is set up; use --model ollama:<name> or --model builtin"); return true; }
            var url = settings.OllamaBaseUrl.TrimEnd('/');
            if (!IsThisComputer(url)) { Skip("the Ollama address in the settings is not this computer"); return true; }
            using var http = new HttpClient { BaseAddress = new Uri(url + "/"), Timeout = TimeSpan.FromSeconds(20) };
            var version = OllamaVersion(http);
            if (version is null) { Skip("Ollama does not answer on " + new Uri(url).Host); return true; }
            var size = OllamaModelBytes(http, model);
            if (size is null) { Skip($"Ollama has no model called {model}"); return true; }

            var provider = new OllamaModelProvider(url, model);
            Fill(machine, ("model_id", provider.Id), ("backend", "ollama"), ("model_file_mb", (size.Value / 1024d / 1024d).ToString("0", CultureInfo.InvariantCulture)),
                ("ollama_version", version), ("model_in_vram_percent", ""));
            session.Log($"model: {provider.Id} on Ollama {version}, {runs} run(s) per sentence");

            TimeModel(session, provider, provider.Id, "ollama", system, runs, (_, _) =>
            {
                if (!Unload(http, model)) return Sample.Failed("the model did not unload within 20 s");
                return TimeFirstPiece(provider, system, null, () => provider.LastRun);
            }, () => provider.LastRun);

            var vram = OllamaVramPercent(http, model);
            Fill(machine, ("model_in_vram_percent", vram is null ? "unknown" : vram.Value.ToString("0", CultureInfo.InvariantCulture)));
            return false;
        }

        if (useBuiltin)
        {
            var file = string.IsNullOrWhiteSpace(settings.LocalModelFile) ? null : Path.Combine(dataRoot, "models", "builtin", settings.LocalModelFile!);
            if (file is null || !File.Exists(file)) { Skip("no local model is set up; use --model ollama:<name> or --model builtin"); return true; }
            var provider = new LlamaModelProvider(file, gpuLayers: settings.UseGpu ? 99 : 0, preferVulkan: settings.UseGpu);
            Fill(machine, ("model_id", provider.Id), ("backend", settings.UseGpu ? "builtin-vulkan" : "builtin-cpu"),
                ("model_file_mb", (new FileInfo(file).Length / 1024d / 1024d).ToString("0", CultureInfo.InvariantCulture)), ("ollama_version", ""), ("model_in_vram_percent", ""));
            session.Log($"model: {provider.Id} built in ({provider.Backend}), {runs} run(s) per sentence");
            var systemFile = Path.Combine(work, "system.txt");
            File.WriteAllText(systemFile, system, Encoding.UTF8);

            TimeModel(session, provider, provider.Id, settings.UseGpu ? "builtin-vulkan" : "builtin-cpu", system, runs,
                (sentence, _) => ColdInOwnProcess(file, sentence, systemFile, language, settings.UseGpu, work), () => null);
            provider.Dispose();
            return false;
        }

        Skip("no local model is set up; use --model ollama:<name> or --model builtin");
        return true;
    }

    /// <summary>
    /// Cold first (one per sentence and run, M4), then warm after one untimed question, the sentences taken
    /// in turn (M5). A group stops after three failures in a row (M7). Every sample is appended at once (M12).
    /// </summary>
    private static void TimeModel(Session session, IStreamingModelProvider provider, string modelId, string backend, string system, int runs,
        Func<string, int, Sample> cold, Func<ModelRunStats?> lastRun)
    {
        var failures = new Dictionary<string, int>();
        var stopped = new HashSet<string>();

        void Record(string state, string id, int run, Sample s)
        {
            var key = state + " " + id;
            session.Sample(modelId, backend, state, id, run, s);
            session.Log(s.Ok
                ? $"{state} {id} run {run}/{runs}  ttft {s.TtftMs:0} ms" + (s.TotalMs is { } t ? $"  total {t:0} ms" : "")
                : $"{state} {id} run {run}/{runs}  failed: {s.Error}");
            failures[key] = s.Ok ? 0 : failures.GetValueOrDefault(key) + 1;
            if (failures[key] >= FailuresInARow)
            {
                stopped.Add(key);
                session.Log($"{state} {id}: stopped after {FailuresInARow} failures in a row");
            }
        }

        for (var run = 1; run <= runs; run++)
            foreach (var (id, text) in Sentences)
            {
                if (stopped.Contains("cold " + id)) continue;
                var sample = cold(id, run);
                // the cold function times the question itself when it can (Ollama); give it the sentence
                if (sample.NeedsQuestion) sample = TimeFirstPiece(provider, system, text, lastRun, prepared: true);
                Record("cold", id, run, sample);
            }

        // one question that is not timed, so the model is loaded (M5)
        try
        {
            using var warmUp = new CancellationTokenSource(TimeSpan.FromSeconds(SampleTimeoutSeconds));
            provider.CompleteAsync(system, "你好", _ => { }, warmUp.Token).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            session.Log("warm-up failed: " + Shorten(ex.Message));
        }

        for (var run = 1; run <= runs; run++)
            foreach (var (id, text) in Sentences)
            {
                if (stopped.Contains("warm " + id)) continue;
                Record("warm", id, run, TimeWhole(provider, system, text, lastRun));
            }
    }

    /// <summary>A result of one timed question.</summary>
    private sealed record Sample(bool Ok, double TtftMs, double? TotalMs, int OutputChars, int? EvalTokens, double? TokensPerSecond, double? LoadMs, string? Error)
    {
        public bool NeedsQuestion { get; init; }
        public static Sample Failed(string why) => new(false, 0, null, 0, null, null, null, why);
    }

    /// <summary>
    /// From handing the prompt to the model until the first non-empty piece; then stops (a cold sample, M4).
    /// With a null <paramref name="question"/> it only says the model is ready to be asked.
    /// </summary>
    private static Sample TimeFirstPiece(IStreamingModelProvider provider, string system, string? question, Func<ModelRunStats?> lastRun, bool prepared = false)
    {
        if (question is null && !prepared) return new Sample(true, 0, null, 0, null, null, null, null) { NeedsQuestion = true };
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(SampleTimeoutSeconds));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
        double? first = null;
        var clock = Stopwatch.StartNew();
        try
        {
            provider.CompleteAsync(system, question ?? "", piece =>
            {
                if (first is null && !string.IsNullOrWhiteSpace(piece))
                {
                    first = clock.Elapsed.TotalMilliseconds;
                    stop.Cancel();
                }
            }, stop.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (first is not null)
        {
        }
        catch (OperationCanceledException)
        {
            return Sample.Failed("timeout");
        }
        catch (Exception ex)
        {
            return Sample.Failed(Shorten(ex.Message));
        }

        return first is { } ms ? new Sample(true, ms, null, 0, null, null, lastRun()?.LoadMs, null) : Sample.Failed("no text");
    }

    /// <summary>A warm sample: the first piece and the whole answer, with Ollama's counters when it gives them (M3).</summary>
    private static Sample TimeWhole(IStreamingModelProvider provider, string system, string question, Func<ModelRunStats?> lastRun)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(SampleTimeoutSeconds));
        double? first = null;
        var clock = Stopwatch.StartNew();
        string answer;
        try
        {
            answer = provider.CompleteAsync(system, question, piece =>
            {
                if (first is null && !string.IsNullOrWhiteSpace(piece)) first = clock.Elapsed.TotalMilliseconds;
            }, limit.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            return Sample.Failed("timeout");
        }
        catch (Exception ex)
        {
            return Sample.Failed(Shorten(ex.Message));
        }

        var total = clock.Elapsed.TotalMilliseconds;
        if (first is null) return Sample.Failed("no text");
        var stats = lastRun();
        return new Sample(true, first.Value, total, answer.Trim().Length, stats?.EvalTokens, stats?.TokensPerSecond, stats?.LoadMs, null);
    }

    /// <summary>The built-in model's cold sample: a new process of this program, timed inside it from before the model call (M4).</summary>
    private static Sample ColdInOwnProcess(string modelFile, string sentence, string systemFile, string language, bool gpu, string work)
    {
        var result = Path.Combine(work, "one-" + Guid.NewGuid().ToString("N")[..8] + ".txt");
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "CogniCustos.Sample.exe");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "--measure-one", "--model-file", modelFile, "--sentence", sentence, "--system-file", systemFile, "--lang", language, "--result", result })
            info.ArgumentList.Add(a);
        if (gpu) info.ArgumentList.Add("--gpu");
        try
        {
            using var process = Process.Start(info)!;
            if (!process.WaitForExit(TimeSpan.FromSeconds(SampleTimeoutSeconds + 60)))
            {
                try { process.Kill(true); } catch { }
                return Sample.Failed("timeout");
            }

            if (!File.Exists(result)) return Sample.Failed("the measuring process wrote nothing");
            var text = File.ReadAllText(result, Encoding.UTF8);
            File.Delete(result);
            return text.StartsWith("ok,", StringComparison.Ordinal) && double.TryParse(text[3..], NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)
                ? new Sample(true, ms, null, 0, null, null, null, null)
                : Sample.Failed(text.StartsWith("fail,", StringComparison.Ordinal) ? text[5..] : "unreadable result");
        }
        catch (Exception ex)
        {
            return Sample.Failed(Shorten(ex.Message));
        }
    }

    private static bool IsThisComputer(string url)
    {
        try
        {
            var host = new Uri(url).Host.Trim('[', ']');
            return host is "127.0.0.1" or "localhost" or "::1";
        }
        catch (UriFormatException)
        {
            return false;
        }
    }

    private static string? OllamaVersion(HttpClient http)
    {
        try
        {
            using var doc = JsonDocument.Parse(http.GetStringAsync("api/version").GetAwaiter().GetResult());
            return doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() : "unknown";
        }
        catch
        {
            return null;
        }
    }

    private static string Full(string name) => name.Contains(':') ? name : name + ":latest";

    private static long? OllamaModelBytes(HttpClient http, string model)
    {
        try
        {
            using var doc = JsonDocument.Parse(http.GetStringAsync("api/tags").GetAwaiter().GetResult());
            foreach (var m in doc.RootElement.GetProperty("models").EnumerateArray())
                if (string.Equals(Full(m.GetProperty("name").GetString() ?? ""), Full(model), StringComparison.OrdinalIgnoreCase))
                    return m.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
        }
        catch
        {
        }

        return null;
    }

    /// <summary>The model's entry in /api/ps, or null when it is not loaded.</summary>
    private static (long Size, long Vram)? Loaded(HttpClient http, string model)
    {
        using var doc = JsonDocument.Parse(http.GetStringAsync("api/ps").GetAwaiter().GetResult());
        foreach (var m in doc.RootElement.GetProperty("models").EnumerateArray())
            if (string.Equals(Full(m.GetProperty("name").GetString() ?? ""), Full(model), StringComparison.OrdinalIgnoreCase))
                return (m.TryGetProperty("size", out var s) ? s.GetInt64() : 0, m.TryGetProperty("size_vram", out var v) ? v.GetInt64() : 0);
        return null;
    }

    /// <summary>Asks Ollama to drop the model (<c>keep_alive: 0</c>) and waits until /api/ps no longer lists it, at most 20 s (M4).</summary>
    private static bool Unload(HttpClient http, string model)
    {
        try
        {
            using var _ = http.PostAsJsonAsync("api/generate", new { model, keep_alive = 0 }).GetAwaiter().GetResult();
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < TimeSpan.FromSeconds(20))
            {
                if (Loaded(http, model) is null) return true;
                Thread.Sleep(250);
            }
        }
        catch
        {
        }

        return false;
    }

    private static double? OllamaVramPercent(HttpClient http, string model)
    {
        try
        {
            return Loaded(http, model) is { Size: > 0 } m ? m.Vram * 100d / m.Size : null;
        }
        catch
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ the knowledge base

    /// <summary>Made-up lecture pages, one paragraph each, from a fixed seed (M8).</summary>
    public static List<(string Name, List<string> Pages)> Corpus(int passages)
    {
        var random = new Random(304);
        var files = new List<(string, List<string>)>();
        var perFile = Math.Max(1, passages / 10);
        for (var f = 0; f < 10; f++)
        {
            var topic = Topics[f];
            var pages = new List<string>();
            for (var p = 0; p < perFile; p++)
            {
                var count = random.Next(3, 6);
                var lines = Enumerable.Range(0, count).Select(_ => topic[random.Next(topic.Length)]);
                pages.Add($"Made-up lecture {f + 1:00}, page {p + 1}. " + string.Join(" ", lines));
            }

            files.Add(($"Made-up lecture {f + 1:00}.txt", pages));
        }

        return files;
    }

    private static void MeasureRetrieval(Session session, string work, int passages, int runs)
    {
        var home = Path.Combine(work, "kb-" + passages);
        var importer = CogniCustosRuntime.Create(home);
        var stored = 0;
        foreach (var (name, pages) in Corpus(passages))
            stored += importer.Knowledge.Import(new MaterialImport(name, "material", null, pages)).Passages;
        var mode = importer.KnowledgeStore?.RetrievalMode ?? "keyword";
        session.Log($"retrieval: {stored} passages stored ({mode})");

        // the first search after the database is opened again
        var reopened = CogniCustosRuntime.Create(home);
        var clock = Stopwatch.StartNew();
        var firstHits = reopened.Knowledge.SearchAsync(Queries[0].Text, 3).GetAwaiter().GetResult().Count;
        session.Retrieval(stored, mode, Queries[0].Id, "first-after-open", 0, clock.Elapsed.TotalMilliseconds, firstHits);

        foreach (var (_, _, text) in Queries) reopened.Knowledge.SearchAsync(text, 3).GetAwaiter().GetResult();   // one round not timed
        for (var run = 1; run <= runs; run++)
            foreach (var (id, kind, text) in Queries)
            {
                clock.Restart();
                var hits = reopened.Knowledge.SearchAsync(text, 3).GetAwaiter().GetResult().Count;
                session.Retrieval(stored, mode, id, kind, run, clock.Elapsed.TotalMilliseconds, hits);
            }

        session.Log($"retrieval {stored}: {Queries.Length * runs} searches timed");
    }

    private static void DeleteWork(string work)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        for (var attempt = 0; attempt < 5 && Directory.Exists(work); attempt++)
        {
            try { Directory.Delete(work, true); }
            catch (IOException) { Thread.Sleep(300); }
            catch (UnauthorizedAccessException) { Thread.Sleep(300); }
        }
    }

    // ------------------------------------------------------------------ the computer and where data is written

    private static List<KeyValuePair<string, string>> Machine(string label, string language, int runs)
    {
        var list = new List<KeyValuePair<string, string>>();
        void Add(string k, string v) => list.Add(new(k, string.IsNullOrWhiteSpace(v) ? "unknown" : v.Trim()));
        Add("label", label);
        Add("measured_at", DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture));
        Add("app_version", UpdateService.CurrentVersion());
        Add("build", BuildId());
        Add("os", RuntimeInformation.OSDescription);
        Add("cpu", Registry(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString"));
        Add("logical_cores", Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture));
        Add("ram_gb", (LocalModelCatalog.AvailableRamBytes() / 1024d / 1024d / 1024d).ToString("0.0", CultureInfo.InvariantCulture));
        Add("gpu", Gpus());
        Add("power", Power());
        Add("prompt_language", language);
        Add("runs_per_sentence", runs.ToString(CultureInfo.InvariantCulture));
        return list;
    }

    private static void Fill(List<KeyValuePair<string, string>> list, params (string Key, string Value)[] values)
    {
        foreach (var (key, value) in values)
        {
            var i = list.FindIndex(kv => kv.Key == key);
            if (i >= 0) list[i] = new(key, value);
            else list.Add(new(key, value));
        }
    }

    /// <summary>The build's informational version without anything after '+' that could be a path; the commit when the SDK added one.</summary>
    internal static string BuildId()
    {
        var info = typeof(Measure).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "";
        return new string(info.Where(c => char.IsLetterOrDigit(c) || c is '.' or '+' or '-').ToArray());
    }

    /// <summary>
    /// FB-21 (12-16): the line after build, model and time (design 34, 5.5): the version of the Ollama on this computer that the run
    /// met (GET /api/version). Ollama updates itself (0.40.19 became 0.40.22 between two runs in December), so a tier whose runs met
    /// two versions during 18-21 December is run again whole. Only an Ollama on this computer is asked; its address is not printed.
    /// </summary>
    internal static string OllamaLine(string? baseUrl = null)
    {
        string url;
        try { url = baseUrl ?? SettingsStore.Load(Path.Combine(DataHome.Resolve(), "state", "settings.json")).OllamaBaseUrl; }
        catch { url = new AppSettings().OllamaBaseUrl; }
        url = url.TrimEnd('/');
        if (!IsThisComputer(url)) return "ollama: not on this computer, not asked";
        using var http = new HttpClient { BaseAddress = new Uri(url + "/"), Timeout = TimeSpan.FromSeconds(3) };
        return "ollama: " + (OllamaVersion(http) ?? "not answering");
    }

    private static string Registry(string key, string value)
    {
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key);
            return k?.GetValue(value) as string ?? "unknown";
        }
        catch
        {
            return "unknown";
        }
    }

    internal static string Gpus()
    {
        try
        {
            using var cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls is null) return "unknown";
            var names = new List<string>();
            foreach (var sub in cls.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit)))
            {
                try
                {
                    using var k = cls.OpenSubKey(sub);
                    if (k?.GetValue("DriverDesc") is string d && !names.Contains(d)) names.Add(d);
                }
                catch
                {
                }
            }

            return names.Count == 0 ? "unknown" : string.Join(" + ", names);
        }
        catch
        {
            return "unknown";
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    private static string Power()
    {
        try
        {
            return GetSystemPowerStatus(out var s) ? s.ACLineStatus switch { 1 => "mains", 0 => "battery", _ => "unknown" } : "unknown";
        }
        catch
        {
            return "unknown";
        }
    }

    /// <summary>F-M6: what the program keeps where, as first-level entries with counts; locations by a short name, never a path.</summary>
    private static void WriteStorage(string folder, string configRoot, string dataRoot)
    {
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CogniCustos");
        var places = new List<(string Name, string Path)> { ("config", configRoot) };
        if (!string.Equals(Path.GetFullPath(dataRoot), Path.GetFullPath(configRoot), StringComparison.OrdinalIgnoreCase)) places.Add(("data", dataRoot));
        places.Add(("portal-profile", Path.Combine(local, "portal-profile")));
        places.Add(("model-copies", Path.Combine(local, "models")));
        var lines = new List<string> { MeasureStats.CsvLine(["location", "entry", "files", "bytes"]) };
        foreach (var (name, path) in places)
        {
            if (!Directory.Exists(path))
            {
                lines.Add(MeasureStats.CsvLine([name, "(none)", "0", "0"]));
                continue;
            }

            foreach (var entry in Directory.EnumerateFileSystemEntries(path).OrderBy(e => e, StringComparer.OrdinalIgnoreCase))
            {
                long files = 0, bytes = 0;
                try
                {
                    if (File.Exists(entry)) { files = 1; bytes = new FileInfo(entry).Length; }
                    else
                        foreach (var f in Directory.EnumerateFiles(entry, "*", SearchOption.AllDirectories))
                        {
                            files++;
                            try { bytes += new FileInfo(f).Length; } catch { }
                        }
                }
                catch
                {
                }

                lines.Add(MeasureStats.CsvLine([name, Path.GetFileName(entry), files.ToString(CultureInfo.InvariantCulture), bytes.ToString(CultureInfo.InvariantCulture)]));
            }
        }

        WriteCsv(Path.Combine(folder, "storage.csv"), lines);
    }

    // ------------------------------------------------------------------ files

    /// <summary>Letters, digits, '-' and '_' only, at most 20; "pc" when nothing is left (M10).</summary>
    public static string CleanLabel(string? label)
    {
        var clean = new string((label ?? "").Where(c => c < 128 && (char.IsLetterOrDigit(c) || c is '-' or '_')).Take(20).ToArray());
        return clean.Length == 0 ? "pc" : clean;
    }

    private static string NewFolder(string parent, string label)
    {
        Directory.CreateDirectory(parent);
        var name = DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + "-" + label;
        var folder = Path.Combine(parent, name);
        for (var n = 2; Directory.Exists(folder); n++) folder = Path.Combine(parent, name + "-" + n);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "progress.log"), "", new UTF8Encoding(false));
        return folder;
    }

    private static readonly Encoding CsvEncoding = new UTF8Encoding(true);

    private static void WriteCsv(string path, IEnumerable<string> lines) => File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", CsvEncoding);

    private static void WriteKeyValues(string path, IEnumerable<KeyValuePair<string, string>> values) =>
        WriteCsv(path, new[] { MeasureStats.CsvLine(["key", "value"]) }.Concat(values.Select(kv => MeasureStats.CsvLine([kv.Key, kv.Value]))));

    private static string F(double? v) => v is { } x ? x.ToString("0", CultureInfo.InvariantCulture) : "";

    private static string Shorten(string s)
    {
        var one = s.Replace('\r', ' ').Replace('\n', ' ');
        return one.Length <= 160 ? one : one[..160];
    }

    private static bool ContainsWord(string text, string word) =>
        word.All(c => c < 128)
            ? System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{word}\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            : text.Contains(word, StringComparison.Ordinal);

    /// <summary>The results folder being written: samples are appended one by one, so an interrupted run keeps them (M12).</summary>
    private sealed class Session
    {
        private readonly string _folder;
        public bool Quiet { get; init; }

        public Session(string folder)
        {
            _folder = folder;
            Start("ttft_samples.csv", SampleColumns);
            Start("retrieval_samples.csv", RetrievalColumns);
        }

        private void Start(string file, string[] columns) =>
            File.WriteAllText(Path.Combine(_folder, file), MeasureStats.CsvLine(columns) + "\r\n", CsvEncoding);

        private void Append(string file, IEnumerable<string> cells) =>
            File.AppendAllText(Path.Combine(_folder, file), MeasureStats.CsvLine(cells) + "\r\n", new UTF8Encoding(false));

        public void Log(string line)
        {
            if (!Quiet) Console.WriteLine(line);
            File.AppendAllText(Path.Combine(_folder, "progress.log"), line + "\r\n", new UTF8Encoding(false));
        }

        public void Sample(string modelId, string backend, string state, string sentence, int run, Sample s) =>
            Append("ttft_samples.csv", [modelId, backend, state, sentence, run.ToString(CultureInfo.InvariantCulture), s.Ok ? "1" : "0",
                s.Ok ? F(s.TtftMs) : "", F(s.TotalMs), s.Ok && s.TotalMs is not null ? s.OutputChars.ToString(CultureInfo.InvariantCulture) : "",
                s.EvalTokens?.ToString(CultureInfo.InvariantCulture) ?? "", s.TokensPerSecond is { } tps ? tps.ToString("0.0", CultureInfo.InvariantCulture) : "",
                F(s.LoadMs), s.Error ?? ""]);

        public void Retrieval(int passages, string mode, string query, string kind, int run, double ms, int hits) =>
            Append("retrieval_samples.csv", [passages.ToString(CultureInfo.InvariantCulture), mode, query, kind, run.ToString(CultureInfo.InvariantCulture),
                ms.ToString("0.00", CultureInfo.InvariantCulture), hits.ToString(CultureInfo.InvariantCulture)]);
    }

    /// <summary>A made-up streaming model for the dry run: three pieces, the first one empty.</summary>
    private sealed class MadeUpStreaming : IStreamingModelProvider
    {
        public string Id => "made-up:stream";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => CompleteAsync(system, user, _ => { }, ct);

        public async Task<string> CompleteAsync(string system, string user, Action<string> onText, CancellationToken ct = default)
        {
            var text = new StringBuilder();
            foreach (var piece in new[] { "", "made-up ", "answer" })
            {
                await Task.Delay(2, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                text.Append(piece);
                if (piece.Length > 0) onText(piece);
            }

            return text.ToString();
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    // ------------------------------------------------------------------ summaries and the note

    /// <summary>Summaries and the one-page note, computed only from the raw sample files (M12).</summary>
    public static void Summarise(string folder)
    {
        var machine = File.Exists(Path.Combine(folder, "machine.csv"))
            ? MeasureStats.ReadCsv(Path.Combine(folder, "machine.csv")).ToDictionary(r => r["key"], r => r["value"])
            : new Dictionary<string, string>();
        var runs = int.TryParse(machine.GetValueOrDefault("runs_per_sentence"), out var n) ? n : 10;

        var samples = File.Exists(Path.Combine(folder, "ttft_samples.csv")) ? MeasureStats.ReadCsv(Path.Combine(folder, "ttft_samples.csv")) : [];
        var summary = new List<string> { MeasureStats.CsvLine(SummaryColumns) };
        var summaryRows = new List<string[]>();
        foreach (var group in samples.GroupBy(s => (s["model_id"], s["backend"], s["state"])))
        {
            var bySentence = group.GroupBy(s => s["sentence"]).OrderBy(g => g.Key).Select(g => (g.Key, Rows: g.ToList(), Expected: runs)).ToList();
            bySentence.Add(("ALL", group.ToList(), runs * Sentences.Length));
            foreach (var (sentence, rows, expected) in bySentence)
            {
                var ok = rows.Where(r => r["ok"] == "1").ToList();
                var ttft = ok.Select(r => double.Parse(r["ttft_ms"], CultureInfo.InvariantCulture)).ToList();
                var total = ok.Where(r => r["total_ms"].Length > 0).Select(r => double.Parse(r["total_ms"], CultureInfo.InvariantCulture)).ToList();
                var notes = new List<string>();
                if (ok.Count < 0.8 * expected) notes.Add("incomplete");
                var p90 = MeasureStats.P90(ttft);
                if (p90 is null && ttft.Count > 0) notes.Add("p90 withheld under 10 samples");
                var cells = new[]
                {
                    group.Key.Item1, group.Key.Item2, group.Key.Item3, sentence, ok.Count.ToString(CultureInfo.InvariantCulture),
                    (rows.Count - ok.Count).ToString(CultureInfo.InvariantCulture),
                    ttft.Count > 0 ? F(MeasureStats.Median(ttft)) : "", F(p90), ttft.Count > 0 ? F(ttft.Min()) : "", ttft.Count > 0 ? F(ttft.Max()) : "",
                    total.Count > 0 ? F(MeasureStats.Median(total)) : "", F(MeasureStats.P90(total)), string.Join("; ", notes),
                };
                summary.Add(MeasureStats.CsvLine(cells));
                summaryRows.Add(cells);
            }
        }

        WriteCsv(Path.Combine(folder, "ttft_summary.csv"), summary);

        var retrieval = File.Exists(Path.Combine(folder, "retrieval_samples.csv")) ? MeasureStats.ReadCsv(Path.Combine(folder, "retrieval_samples.csv")) : [];
        var rsummary = new List<string> { MeasureStats.CsvLine(RetrievalSummaryColumns) };
        var rRows = new List<string[]>();
        foreach (var group in retrieval.GroupBy(r => (r["passages"], r["mode"])).OrderBy(g => int.Parse(g.Key.Item1, CultureInfo.InvariantCulture)))
        {
            var timed = group.Where(r => r["run"] != "0").ToList();
            var ms = timed.Select(r => double.Parse(r["ms"], CultureInfo.InvariantCulture)).ToList();
            var first = group.FirstOrDefault(r => r["run"] == "0")?["ms"] ?? "";
            var withHits = timed.Where(r => r["hits"] != "0").Select(r => r["query"]).Distinct().Count();
            string D(double? v) => v is { } x ? x.ToString("0.00", CultureInfo.InvariantCulture) : "";
            var cells = new[]
            {
                group.Key.Item1, group.Key.Item2, ms.Count.ToString(CultureInfo.InvariantCulture), D(ms.Count > 0 ? MeasureStats.Median(ms) : null),
                D(MeasureStats.P90(ms)), D(ms.Count > 0 ? ms.Max() : null), first, $"{withHits}/{Queries.Length}",
            };
            rsummary.Add(MeasureStats.CsvLine(cells));
            rRows.Add(cells);
        }

        WriteCsv(Path.Combine(folder, "retrieval_summary.csv"), rsummary);
        File.WriteAllText(Path.Combine(folder, "README.md"), Note(machine, summaryRows, rRows, samples) + Round2Note(SummariseRound2(folder)), new UTF8Encoding(false));
    }

    private static string Note(Dictionary<string, string> machine, List<string[]> ttft, List<string[]> retrieval, List<Dictionary<string, string>> samples)
    {
        static string Cell(string s) => s.Replace("|", "/");
        var md = new StringBuilder();
        md.AppendLine("# Performance measurements");
        md.AppendLine();
        md.AppendLine("Measured with `CogniCustos.Sample.exe --measure` on the computer described below. The questions, the lecture text and the searches were all made up for the measurement; no real course material or personal data was used, and the settings were read and not changed.");
        md.AppendLine();
        md.AppendLine("## Computer");
        md.AppendLine();
        md.AppendLine("| Item | Value |");
        md.AppendLine("|---|---|");
        foreach (var (k, v) in machine) md.AppendLine($"| {Cell(k)} | {Cell(v)} |");
        md.AppendLine();
        md.AppendLine("## Definitions");
        md.AppendLine();
        md.AppendLine("- **First-token latency (TTFT)**: from the moment the prompt is handed to the local model (for Ollama, before the HTTP request is sent; for the built-in model, before inference is called) until the first non-empty piece of answer text arrives. The prompt is the system prompt a real conversation sends (with the tool list and today's date) plus one fixed question. It does not include the on-device sensitivity check, the consent dialog, knowledge-base retrieval or the program's own planning. Answer content counts; a model's thinking field does not.");
        md.AppendLine("- **Cold**: the first request while the model is not in process memory. For Ollama the model is unloaded with `keep_alive: 0` before each cold sample and `/api/ps` is checked before timing; for the built-in model each cold sample runs in a new process of the program, timed from the moment before the model call (process start-up is not included). A cold sample stops at the first piece. The operating system's file cache is not cleared, so the first request after switching the computer on can take longer than the cold figure here; that case is not measured automatically.");
        md.AppendLine("- **Warm**: the model is already loaded. One untimed question is asked first; then the five questions are asked in turn (S1, S2, S3, S4, S5, S1, ...) until each has its runs, so the prompt cache does not hold a whole repeated prompt.");
        md.AppendLine("- **Statistics**: median = the middle value after sorting (the mean of the middle two for an even count). 90th percentile = nearest rank, the ceil(0.9 x n)-th value after sorting; it is not reported for fewer than 10 valid samples, where the minimum and maximum are given instead. A sample waits at most 120 s; a timeout or error is a failure and is not included in the statistics. A group stops after 3 failures in a row; a row with fewer than 80% of its samples valid is marked `incomplete`.");
        md.AppendLine("- **Retrieval response time**: one `SearchAsync(query, 3)` call on the knowledge base, from the call until it returns. The corpus is generated from a fixed seed (made-up lectures on ten topics, one paragraph per page) at two sizes; the table gives the passages actually stored. Each round asks the 20 fixed queries; one round is not timed, then the rounds are timed. The first search after the database is opened again is reported separately. Queries Q15-Q17 describe a topic in other words, so with full-text search no hit is expected for them; Q18-Q20 are unrelated.");
        md.AppendLine();
        md.AppendLine("The application shows an answer when it is complete, so the full-answer time is what a student waits for.");
        md.AppendLine();
        md.AppendLine("## First-token latency and full-answer time (ms)");
        md.AppendLine();
        if (ttft.Count == 0) md.AppendLine("The model part was not measured (see progress.log).");
        else
        {
            md.AppendLine("| Model | Backend | State | Question | Valid | Failed | TTFT median | TTFT p90 | TTFT min | TTFT max | Full median | Full p90 | Note |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (var row in ttft) md.AppendLine("| " + string.Join(" | ", row.Select(Cell)) + " |");
        }

        md.AppendLine();
        md.AppendLine("## Retrieval response time (ms)");
        md.AppendLine();
        if (retrieval.Count == 0) md.AppendLine("Retrieval was not measured.");
        else
        {
            md.AppendLine("| Passages | Search | Samples | Median | p90 | Max | First search after opening | Queries with a hit |");
            md.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var row in retrieval) md.AppendLine("| " + string.Join(" | ", row.Select(Cell)) + " |");
            md.AppendLine();
            md.AppendLine("`keyword` means full-text search, with no vector search.");
        }

        md.AppendLine();
        md.AppendLine("## Failures and incomplete rows");
        md.AppendLine();
        var failed = samples.Where(s => s["ok"] != "1").ToList();
        var incomplete = ttft.Where(r => r[^1].Contains("incomplete", StringComparison.Ordinal)).ToList();
        if (failed.Count == 0 && incomplete.Count == 0) md.AppendLine("None.");
        foreach (var f in failed) md.AppendLine($"- {f["state"]} {f["sentence"]} run {f["run"]}: {Cell(f["error"])}");
        foreach (var r in incomplete) md.AppendLine($"- {r[2]} {r[3]}: incomplete ({r[4]} valid, {r[5]} failed)");
        md.AppendLine();
        md.AppendLine("## The questions");
        md.AppendLine();
        foreach (var (id, text) in Sentences) md.AppendLine($"- {id}: {text}");
        md.AppendLine();
        md.AppendLine("## The searches");
        md.AppendLine();
        foreach (var (id, kind, text) in Queries) md.AppendLine($"- {id} ({kind}): {text}");
        md.AppendLine();
        md.AppendLine("## Files");
        md.AppendLine();
        md.AppendLine("`machine.csv` (the computer), `ttft_samples.csv` and `retrieval_samples.csv` (every sample, appended as it was taken; run 0 in the retrieval file is the first search after opening), `ttft_summary.csv` and `retrieval_summary.csv` (computed from the sample files alone; `--measure --summarise <folder>` recomputes them), `storage.csv` (first-level entries the program keeps in each place, with file counts and bytes, named by place, not by path), `progress.log`.");
        return md.ToString();
    }
}
