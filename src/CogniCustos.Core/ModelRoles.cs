using CogniCustos.Contracts;

namespace CogniCustos.Core;

public enum ModelEngine { None, BuiltIn, Ollama, OllamaElsewhere, Cloud, WindowsSpeech, LocalSpeech }

/// <summary>The state words (design 04, M7). NotFound (Fable 12-19, line 1166): nothing answers at this computer's Ollama address, and no Ollama was found on it.</summary>
public enum ModelState { Ready, NotRunning, NotInstalled, NotConfigured, Untested, Failed, NotLocal, NotFound }

public sealed record ModelOption(string Key, ModelEngine Engine, string Name, bool Enabled, string? DisabledWhy);

/// <param name="Via">"file" (a download into the data folder) or "ollama".</param>
public sealed record RoleInstallOffer(string Key, string Name, double SizeGb, string SourceHost, string Via)
{
    /// <summary>Why it is offered: null for "nothing installed", "thinking" when only a thinking vision model is (user test 12-06, #18).</summary>
    public string? Reason { get; init; }
}

public sealed record CloudLine(bool Configured, bool Enabled, string Model, string Host, ModelState State, ModelEvidence? Evidence, int RestSeconds);

/// <summary>One row of the roles table.</summary>
/// <param name="Basis">"file" "bundled" "tags" "speech" "tested" "answered" "elsewhere" "none".</param>
/// <param name="Detail">The fact the sentence needs: a file name, a failure's words, the missing model's name.</param>
/// <param name="NextInLine">The local models tried after this one, in order.</param>
/// <param name="AnsweringInstead">The chosen model cannot answer now and this one does.</param>
public sealed record ModelRoleStatus(ModelRole Role, string SelectedKey, ModelEngine Engine, string Name, ModelState State,
    string Basis, DateTimeOffset? BasisAt, string Detail,
    IReadOnlyList<ModelOption> Options, IReadOnlyList<string> NextInLine, string? AnsweringInstead, bool Borrowed, bool InUse,
    RoleInstallOffer? Install, CloudLine? Cloud, string? Notice = null);

public sealed record OllamaTags(bool Running, IReadOnlyList<string> Models);

public sealed record RoleTestResult(bool Ok, long ElapsedMs, string Message);

/// <summary>
/// Which model each role uses, and whether it works (design 04, G8): four rows in a fixed order, states only from a probe
/// on this computer, a test the student ran, or a real answer. Reading the table never contacts the cloud or another computer.
/// </summary>
public sealed class ModelRoleService
{
    public const string RecommendedVision = "qwen3-vl:2b-instruct";

    /// <summary>A vision tag that thinks before it answers: qwen3-vl without "instruct" in its tag (user test 12-06, #18).</summary>
    public static bool IsThinkingVision(string? model) =>
        model is { Length: > 0 } m && m.StartsWith("qwen3-vl", StringComparison.OrdinalIgnoreCase)
        && !m.Contains("instruct", StringComparison.OrdinalIgnoreCase);
    public static readonly TimeSpan LocalTestCap = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan VisionTestCap = TimeSpan.FromSeconds(120);

    private static readonly string[] NotChat = ["embed", "bge", "vl", "vision", "llava", "moondream", "whisper", "asr"];
    private static readonly string[] Seeing = ["vl", "vision", "llava", "moondream"];

    private readonly ModelRouter _router;
    private readonly LocalModelService _local;
    private readonly CloudModelService _cloud;
    private readonly string _settingsPath;
    private readonly SemaphoreSlim _download = new(1, 1);
    private OllamaTags? _tags;
    private OllamaTags? _visionTags;
    private SpeechInfo? _speech;
    private (string Code, bool Malay) _speechIn;   // the language its words were said in
    private DateTimeOffset? _probedAt;
    private bool _ollamaFound = true;

    public ModelRoleService(ModelRouter router, LocalModelService local, CloudModelService cloud, string settingsPath)
    {
        _router = router;
        _local = local;
        _cloud = cloud;
        _settingsPath = settingsPath;
    }

    // adapters live outside Core and are injected by the app; without them the rows say "not running" / "not installed"
    public Func<string, CancellationToken, Task<OllamaTags>> OllamaList { get; set; } = (_, _) => Task.FromResult(new OllamaTags(false, []));

    /// <summary>Whether Ollama is on this computer, asked only after nothing answered at its address here (Fable 12-19, line 1166).</summary>
    public Func<bool> OllamaInstalled { get; set; } = OllamaInstall.OnThisComputer;

    public Func<SpeechInfo>? SpeechStatus { get; set; }

    /// <summary>Design 29, R19: the local speech model is the chosen engine (it may be falling back to Windows).</summary>
    public Func<bool>? SpeechWantsModel { get; set; }

    /// <summary>R19: choose the local model (true) or Windows (false); saved in the settings. Null on success, else why.</summary>
    public Func<bool, string?>? SpeechChoose { get; set; }

    /// <summary>Design 60, R2: Whisper small is here. Without it Windows is the choice and the local model is greyed (not set: here).</summary>
    public Func<bool>? SpeechModelHere { get; set; }

    public Func<string, CancellationToken, Task<RoleTestResult>>? VisionTest { get; set; }

    /// <summary>Design 04, G14: pull a model through the Ollama on this computer, with progress (0..1). Injected by the app.</summary>
    public Func<string, IProgress<double>?, CancellationToken, Task<(bool Ok, string Message)>>? OllamaPull { get; set; }

    /// <summary>The download size the Ollama library lists for the recommended vision model (checked 2026-12-06).</summary>
    public const double RecommendedVisionGb = 1.9;

    public Action<string>? VisionChanged { get; set; }

    public Func<string, string, string?, CancellationToken, Task<CloudTestResult>>? CloudTest { get; set; }

    /// <summary>The local reasoning model changed: the runtime wires its judge and summaries to it.</summary>
    public event Action<IModelProvider?, bool>? LocalReasoningChanged;

    /// <summary>True once vector search uses an embedding model (batch 3); until then the row is locked (M9).</summary>
    public bool EmbeddingInUse { get; set; }

    public IReadOnlyList<ModelRoleStatus>? Last { get; private set; }

    /// <summary>The table. <paramref name="probe"/>: look again on this computer (Ollama, files, speech); never the cloud.</summary>
    public async Task<IReadOnlyList<ModelRoleStatus>> SnapshotAsync(bool probe, CancellationToken ct = default)
    {
        if (probe || _probedAt is null)
        {
            var reasoningUrl = _local.OllamaBaseUrl;
            var tags = _local.OllamaIsLocal ? SafeList(reasoningUrl, ct) : Task.FromResult<OllamaTags?>(null);
            // review 3 #16b: pictures go to the same Ollama address as the picture path (the one in the settings), only when it is this computer
            var vision = tags;
            _speech = SafeSpeech();
            _tags = await tags.ConfigureAwait(false);
            _visionTags = await vision.ConfigureAwait(false);
            _ollamaFound = _tags is not { Running: false } || OllamaInstalled();
            _probedAt = DateTimeOffset.Now;
        }

        Last = [Reasoning(), Embedding(), Speech(), Vision()];
        return Last;
    }

    private async Task<OllamaTags?> SafeList(string url, CancellationToken ct)
    {
        try
        {
            return await OllamaList(url, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return new OllamaTags(false, []);
        }
    }

    private SpeechInfo? SafeSpeech()
    {
        _speechIn = (PromptLanguage.Code, PromptLanguage.Malay);
        try
        {
            return SpeechStatus?.Invoke();
        }
        catch
        {
            return SpeechInfo.None;
        }
    }

    // ---------- the four rows ----------

    private static string Full(string name) => name.Contains(':') ? name : name + ":latest";

    private static bool Has(OllamaTags? tags, string model) =>
        tags is { Running: true } && tags.Models.Any(m => string.Equals(Full(m), Full(model), StringComparison.OrdinalIgnoreCase));

    private string? SelectedProviderId()
    {
        if (_local.Source == LocalModelSource.Ollama && !string.IsNullOrWhiteSpace(_local.OllamaModel)) return "ollama:" + _local.OllamaModel;
        return _local.FindBuiltIn() is { } file ? "builtin:" + Path.GetFileNameWithoutExtension(file.Path) : null;
    }

    private ModelRoleStatus Reasoning()
    {
        var options = new List<ModelOption>();
        foreach (var file in _local.InstalledBuiltIns())
            options.Add(new ModelOption("builtin:" + file.Choice.Id, ModelEngine.BuiltIn, file.Choice.Name, true, null));
        var elsewhere = !_local.OllamaIsLocal;
        if (_tags is { Running: true })
            foreach (var tag in _tags.Models.Where(n => !LocalModelService.IsHostedModel(n)
                                                        && !NotChat.Any(w => n.Contains(w, StringComparison.OrdinalIgnoreCase))))
                options.Add(new ModelOption("ollama:" + tag, ModelEngine.Ollama, tag, true, null));

        string key, name;
        ModelEngine engine;
        if (_local.Source == LocalModelSource.Ollama && !string.IsNullOrWhiteSpace(_local.OllamaModel))
        {
            key = "ollama:" + _local.OllamaModel;
            name = _local.OllamaModel;
            engine = elsewhere ? ModelEngine.OllamaElsewhere : ModelEngine.Ollama;
        }
        else
        {
            var choice = _local.ActiveChoice;
            key = "builtin:" + choice.Id;
            name = choice.Name;
            engine = ModelEngine.BuiltIn;
        }

        // the saved choice is listed even when it cannot be used now (M3)
        if (options.All(o => o.Key != key))
            options.Insert(0, new ModelOption(key, engine, name, true, engine == ModelEngine.BuiltIn ? "not-installed" : null));

        ModelState state;
        string basis;
        var detail = string.Empty;
        RoleInstallOffer? install = null;
        if (engine == ModelEngine.BuiltIn)
        {
            var file = _local.InstalledBuiltIns().FirstOrDefault(f => "builtin:" + f.Choice.Id == key);
            if (file is null)
            {
                state = ModelState.NotInstalled;
                basis = "none";
                var offer = LocalModelCatalog.Default;
                install = new RoleInstallOffer("builtin:" + offer.Id, offer.Name, offer.SizeGb, new Uri(offer.Url).Host, "file");
            }
            else
            {
                state = ModelState.Ready;
                basis = file.Bundled ? "bundled" : "file";
                detail = Path.GetFileName(file.Path);
            }
        }
        else if (engine == ModelEngine.OllamaElsewhere)
        {
            state = ModelState.Untested;
            basis = "elsewhere";
            detail = Uri.TryCreate(_local.OllamaBaseUrl, UriKind.Absolute, out var u) ? u.Host : _local.OllamaBaseUrl;
        }
        else if (_tags is not { Running: true })
        {
            state = NoOllama;
            basis = "none";
        }
        else if (!Has(_tags, name))
        {
            state = ModelState.NotInstalled;
            basis = "none";
            detail = name;
        }
        else
        {
            state = ModelState.Ready;
            basis = "tags";
        }

        var providerId = engine == ModelEngine.BuiltIn
            ? _local.InstalledBuiltIns().FirstOrDefault(f => "builtin:" + f.Choice.Id == key) is { } f2 ? "builtin:" + Path.GetFileNameWithoutExtension(f2.Path) : null
            : "ollama:" + name;
        var basisAt = _probedAt;
        (state, basis, basisAt, detail) = WithEvidence(providerId, state, basis, basisAt, detail);

        var locals = _router.All.Where(p => p.Role == ModelRole.Reasoning && p is not ICloudModelProvider).ToList();
        var next = locals.Where(p => p.Id != providerId).Select(p => p.Id).ToList();
        var builtInIds = _local.InstalledBuiltIns().Select(f => "builtin:" + Path.GetFileNameWithoutExtension(f.Path)).ToHashSet();
        var borrowed = locals.Any(p => p.Id != providerId && !builtInIds.Contains(p.Id));
        string? instead = null;
        if (state != ModelState.Ready)
            instead = locals.FirstOrDefault(p => p.Id != providerId && SafeAvailable(p))?.Id;

        return new ModelRoleStatus(ModelRole.Reasoning, key, engine, name, state, basis, basisAt, detail, options, next, instead, borrowed, true,
            install, CloudRow());
    }

    /// <summary>Nothing answers at this computer's Ollama address: it is not running, or there is none here.</summary>
    private ModelState NoOllama => _ollamaFound ? ModelState.NotRunning : ModelState.NotFound;

    private static bool SafeAvailable(IModelProvider provider)
    {
        try
        {
            return provider.IsAvailable;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>A probe that says "missing" wins; otherwise the newest evidence decides: a failure is "failed last time".</summary>
    private (ModelState, string, DateTimeOffset?, string) WithEvidence(string? providerId, ModelState state, string basis, DateTimeOffset? at, string detail)
    {
        if (providerId is null || state is ModelState.NotInstalled or ModelState.NotRunning or ModelState.NotFound or ModelState.NotConfigured) return (state, basis, at, detail);
        if (_router.Evidence.Latest(providerId) is not { } evidence) return (state, basis, at, detail);
        return evidence.Ok
            ? (ModelState.Ready, evidence.Kind, evidence.At, evidence.Kind == "tested" ? (evidence.ElapsedMs / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : detail)
            : (ModelState.Failed, evidence.Kind, evidence.At, evidence.Detail);
    }

    private CloudLine CloudRow()
    {
        var model = _cloud.Model;
        var host = Uri.TryCreate(_cloud.BaseUrl, UriKind.Absolute, out var uri) ? uri.Host : _cloud.BaseUrl;
        if (!_cloud.IsConfigured) return new CloudLine(false, _cloud.Enabled, model, host, ModelState.NotConfigured, null, 0);
        var id = "cloud:" + model;
        var evidence = _router.Evidence.Latest(id);
        var rest = 0;
        var registered = _router.All.FirstOrDefault(p => p is ICloudModelProvider);
        if (registered is not null && _router.IsResting(registered, out var until))
            rest = Math.Max(1, (int)Math.Ceiling((until - _router.Clock()).TotalSeconds));
        var state = evidence is null ? ModelState.Untested : evidence.Ok ? ModelState.Ready : ModelState.Failed;
        // design 45, 1-4 (R4): on means it is asked: with a key this computer cannot open it is not
        return new CloudLine(true, _cloud.On, model, host, state, evidence, rest);
    }

    private ModelRoleStatus Embedding() =>
        new(ModelRole.Embedding, "none", ModelEngine.None, string.Empty, ModelState.NotInstalled, "none", null, string.Empty,
            [new ModelOption("none", ModelEngine.None, string.Empty, false, "embedding-unused")], [], null, false, EmbeddingInUse, null, null);

    /// <summary>Design 29, R22: the next speech download offered in the speech row (small first, then turbo; null when both are here).</summary>
    public Func<RoleInstallOffer?>? SpeechInstallOffer { get; set; }

    /// <summary>Design 29, R22: downloads the chosen speech model (its id, e.g. "whisper-small") into the speech folder.</summary>
    public Func<string, IProgress<double>?, CancellationToken, Task<(bool Ok, string Message)>>? SpeechInstall { get; set; }

    private ModelRoleStatus Speech()
    {
        // its line on the page is a sentence of the source: after the language was switched it is asked for once more (12-29: it stayed English on the Malay page)
        if (_speech is not null && _speechIn != (PromptLanguage.Code, PromptLanguage.Malay)) _speech = SafeSpeech() ?? _speech;
        var info = _speech;
        var ready = info is { Available: true };
        // design 29, R19: two choices, the local model first (the default); the row follows what really answers.
        // Design 60, R2: without Whisper small the local model is not installed (greyed) and Windows is the choice; a missing
        // model is no fallback, so AnsweringInstead is only set when small is here and does not load (29 R5, T9)
        var here = SpeechModelHere?.Invoke() ?? true;
        var options = new List<ModelOption>
        {
            new("speech-model", ModelEngine.LocalSpeech, string.Empty, here, here ? null : "not-installed"),
            new("windows", ModelEngine.WindowsSpeech, string.Empty, true, null),
        };
        var wants = here && (SpeechWantsModel?.Invoke() ?? false);
        var answering = info?.Engine.StartsWith("model:", StringComparison.Ordinal) == true ? ModelEngine.LocalSpeech : ModelEngine.WindowsSpeech;
        var (state, basis, at, detail) = ready
            ? (ModelState.Ready, "speech", _probedAt, info!.Detail)
            : (ModelState.NotInstalled, "none", _probedAt, info?.Detail ?? string.Empty);
        return new ModelRoleStatus(ModelRole.SpeechToText, wants ? "speech-model" : "windows", answering, string.Empty, state, basis, at, detail,
            options, [], wants && answering == ModelEngine.WindowsSpeech ? "windows" : null, false, true,
            // design 60, R1: the download is offered whatever is chosen; the offer itself decides small, turbo or none
            SpeechInstallOffer?.Invoke(), null);
    }

    private ModelRoleStatus Vision()
    {
        var saved = SettingsStore.Load(_settingsPath).VisionModel;
        // design 21, X4: a saved vision model that runs in the cloud, or is no longer in this computer's Ollama, counts as not
        // set: the recommended local one is used, and for a cloud one the row says so
        var savedCloud = !string.IsNullOrWhiteSpace(saved) && LocalModelService.IsHostedModel(saved);
        var savedGone = !savedCloud && !string.IsNullOrWhiteSpace(saved) && _visionTags is { Running: true }
                        && PickVisionTag(saved, _visionTags.Models) is null;
        var configured = string.IsNullOrWhiteSpace(saved) || savedCloud || savedGone ? RecommendedVision : saved!;
        var options = new List<ModelOption>();
        if (_visionTags is { Running: true })
            // review round 3 (rows-ui-1): a hosted (cloud) tag is never offered, as in the reasoning row; pictures stay on this computer
            foreach (var name in _visionTags.Models.Where(n => Seeing.Any(w => n.Contains(w, StringComparison.OrdinalIgnoreCase)) && !LocalModelService.IsHostedModel(n)))
                options.Add(new ModelOption("ollama:" + name, ModelEngine.Ollama, name, true, null));
        // review 3 #16c: the same choice the picture path makes (PickVisionTag), so a Ready row is a model pictures really use
        var notLocal = !_local.OllamaIsLocal;
        var picked = !notLocal && _visionTags is { Running: true } ? PickVisionTag(configured, _visionTags.Models) : null;
        var model = picked ?? configured;
        var key = "ollama:" + model;
        if (options.All(o => o.Key != key)) options.Insert(0, new ModelOption(key, ModelEngine.Ollama, model, true, "not-installed"));

        ModelState state;
        string basis;
        var detail = model;
        // review 3 #16d: another computer's Ollama is refused by the picture path; the row says the same
        if (notLocal) { state = ModelState.NotLocal; basis = "none"; detail = _local.OllamaBaseUrl; }
        else if (_visionTags is not { Running: true }) { state = NoOllama; basis = "none"; }
        else if (picked is null) { state = ModelState.NotInstalled; basis = "none"; detail = RecommendedVision; }
        else { state = ModelState.Ready; basis = "tags"; }
        var at = _probedAt;
        if (!notLocal) (state, basis, at, detail) = WithEvidence("vision:" + model, state, basis, at, detail);
        // G14: with Ollama running here and the recommended model missing, offer to pull it
        // #18: only a thinking model is in use: it still works, but the row says so and offers the instruct one
        var thinking = state == ModelState.Ready && IsThinkingVision(model);
        var offer = !notLocal && OllamaPull is not null && _visionTags is { Running: true } && !Has(_visionTags, RecommendedVision) && (state == ModelState.NotInstalled || thinking)
            ? new RoleInstallOffer("ollama:" + RecommendedVision, RecommendedVision, RecommendedVisionGb, "ollama.com", "ollama") { Reason = thinking ? "thinking" : null }
            : null;
        return new ModelRoleStatus(ModelRole.Vision, key, ModelEngine.Ollama, model, state, basis, at, detail, options, [], null, false, true, offer, null,
            savedCloud ? "vision-cloud-replaced" : null);
    }

    /// <summary>Design 21, X4: the vision model the picture path uses for what Settings saved (a cloud name means the recommended one).</summary>
    public static string EffectiveVision(string? saved, string fallback)
    {
        return string.IsNullOrWhiteSpace(saved) || LocalModelService.IsHostedModel(saved) ? fallback : saved;
    }

    /// <summary>
    /// Review 3 #16c: the vision tag that runs for <paramref name="wanted"/> (the saved one, else the recommended one): the tag
    /// itself when installed, else an installed size of the same name (design 07, R6), not a hosted one; null: none. The Settings
    /// row and OllamaVisionModel.Probe both use this, so they never disagree.
    /// </summary>
    public static string? PickVisionTag(string wanted, IEnumerable<string> installed)
    {
        var names = installed.ToList();
        if (names.Any(n => string.Equals(Full(n), Full(wanted), StringComparison.OrdinalIgnoreCase))) return wanted;
        var stem = wanted.Split(':')[0];
        return names.Where(n => n.Split(':')[0].Equals(stem, StringComparison.OrdinalIgnoreCase) && !LocalModelService.IsHostedModel(n))
            .Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    // ---------- choosing, the cloud switch, tests, installing ----------

    /// <summary>Saved and in use at once (M4); no file is deleted (M5). A refusal keeps the old choice.</summary>
    public async Task<(bool Ok, string Message)> ChooseAsync(ModelRole role, string optionKey, CancellationToken ct = default)
    {
        (bool Ok, string Message) result;
        switch (role)
        {
            case ModelRole.Reasoning when optionKey.StartsWith("builtin:", StringComparison.Ordinal):
                result = _local.ChooseBuiltIn(optionKey["builtin:".Length..]);
                if (result.Ok) LocalReasoningChanged?.Invoke(Chosen(), true);
                break;
            case ModelRole.Reasoning when optionKey.StartsWith("ollama:", StringComparison.Ordinal):
                result = _local.ChooseOllama(optionKey["ollama:".Length..]);
                if (result.Ok) LocalReasoningChanged?.Invoke(Chosen(), false);
                break;
            case ModelRole.Vision when optionKey.StartsWith("ollama:", StringComparison.Ordinal)
                                       && LocalModelService.IsHostedModel(optionKey["ollama:".Length..]):
                // review round 3 (rows-ui-1): a hosted model would send pictures away; the old choice is kept
                result = (false, PromptLanguage.L("这个识图模型在云端；识图只在这台电脑上做，没有换。", "This vision model is hosted in the cloud; pictures are only read on this computer, so it was not chosen."));
                break;
            case ModelRole.Vision when optionKey.StartsWith("ollama:", StringComparison.Ordinal):
                var model = optionKey["ollama:".Length..];
                SettingsStore.Save(_settingsPath, SettingsStore.Load(_settingsPath) with { VisionModel = model });
                VisionChanged?.Invoke(model);
                result = (true, model);
                break;
            case ModelRole.SpeechToText when optionKey is "windows" or "speech-model":
                // design 29, R19: saved, and the one VoiceInput switches at once
                var refused = SpeechChoose?.Invoke(optionKey == "speech-model");
                result = refused is null ? (true, string.Empty) : (false, refused);
                break;
            default:
                result = (false, PromptLanguage.L("这一项现在不能选。", "This cannot be chosen now."));
                break;
        }

        // the changed row is looked at again on this computer only (M4)
        await SnapshotAsync(probe: true, ct).ConfigureAwait(false);
        return result;
    }

    private IModelProvider? Chosen() =>
        SelectedProviderId() is { } id ? _router.All.FirstOrDefault(p => p.Id == id) : null;

    public (bool Ok, string Message) SetCloudEnabled(bool enabled) => _cloud.SetEnabled(enabled);

    /// <summary>
    /// A test the student asked for (M8): one real call to the chosen model itself, not through the router; the cloud gets one
    /// fixed sentence. A pass ends the model's rest and becomes its evidence; so does a failure.
    /// </summary>
    public async Task<RoleTestResult> TestAsync(ModelRole role, bool cloudLine, CancellationToken ct = default)
    {
        var started = DateTimeOffset.Now;
        RoleTestResult result;
        string? evidenceId = null;
        try
        {
            switch (role)
            {
                case ModelRole.Reasoning when cloudLine:
                    if (CloudTest is null || !_cloud.IsConfigured)
                        return new RoleTestResult(false, 0, PromptLanguage.L("没有配置云端模型。", "No cloud model is set up."));
                    var settings = SettingsStore.Load(_settingsPath);
                    var cloud = await CloudTest(settings.CloudBaseUrl!, settings.CloudModel!, settings.CloudApiKey, ct).ConfigureAwait(false);
                    evidenceId = "cloud:" + settings.CloudModel;
                    result = new RoleTestResult(cloud.Ok, cloud.ElapsedMs, cloud.Message);
                    break;
                case ModelRole.Reasoning:
                    var provider = Chosen();
                    if (provider is null) return new RoleTestResult(false, 0, PromptLanguage.L("先装好再测试。", "Install it first, then test."));
                    evidenceId = provider.Id;
                    using (var cap = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        cap.CancelAfter(LocalTestCap);
                        var answer = await provider.CompleteAsync("你是连通性测试器。", "只回复两个字：可以。", cap.Token).ConfigureAwait(false);
                        result = string.IsNullOrWhiteSpace(answer)
                            ? new RoleTestResult(false, Ms(started), PromptLanguage.L("回答是空的", "the answer was empty"))
                            : new RoleTestResult(true, Ms(started), answer.Trim());
                    }
                    break;
                case ModelRole.SpeechToText:
                    var speech = SafeSpeech() ?? SpeechInfo.None;
                    _speech = speech;
                    result = new RoleTestResult(speech.Available, 0, speech.Detail);
                    break;
                case ModelRole.Vision when !_local.OllamaIsLocal:
                    // review 3 #16d: no test picture goes to another computer either
                    return new RoleTestResult(false, 0, PromptLanguage.L("识图只在这台电脑上做，设置里的 Ollama 地址不是本机。", "Pictures are only read on this computer, and the Ollama address in Settings is another machine."));
                case ModelRole.Vision when VisionTest is not null:
                    var vision = Last?.FirstOrDefault(r => r.Role == ModelRole.Vision)?.Name ?? RecommendedVision;
                    evidenceId = "vision:" + vision;
                    using (var cap = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        cap.CancelAfter(VisionTestCap);
                        result = await VisionTest(vision, cap.Token).ConfigureAwait(false);
                    }
                    break;
                default:
                    return new RoleTestResult(false, 0, PromptLanguage.L("这一行现在不能测试。", "This row cannot be tested now."));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            result = new RoleTestResult(false, Ms(started), PlainErrors.Say(ex));
        }

        if (evidenceId is not null)
        {
            _router.Evidence.Record(evidenceId, new ModelEvidence(result.Ok, "tested", DateTimeOffset.Now, result.ElapsedMs, result.Ok ? "" : result.Message));
            if (result.Ok) _router.ClearRest(evidenceId);
        }

        await SnapshotAsync(probe: role != ModelRole.Reasoning || !cloudLine, ct).ConfigureAwait(false);
        return result;
    }

    /// <summary>
    /// Design 04, G14: the recommended vision model through the Ollama on this computer. Only on the student's press,
    /// one download at a time; when it is in, it becomes the vision model. Cancel stops the pull.
    /// </summary>
    private async Task<(bool Ok, string Message)> PullVisionAsync(
        Func<string, IProgress<double>?, CancellationToken, Task<(bool Ok, string Message)>> pull, IProgress<double>? progress, CancellationToken ct)
    {
        if (!_download.Wait(0)) return (false, PromptLanguage.L("正在下载另一个模型。", "Another model is being downloaded."));
        try
        {
            (bool Ok, string Message) result;
            try { result = await pull(RecommendedVision, progress, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { result = (false, PromptLanguage.L("已取消下载。", "The download was cancelled.")); }
            catch (Exception ex) { result = (false, PlainErrors.Say(ex)); }
            if (result.Ok)
            {
                SettingsStore.Save(_settingsPath, SettingsStore.Load(_settingsPath) with { VisionModel = RecommendedVision });
                VisionChanged?.Invoke(RecommendedVision);
            }

            await SnapshotAsync(probe: true, CancellationToken.None).ConfigureAwait(false);
            return result;
        }
        finally
        {
            _download.Release();
        }
    }

    private static long Ms(DateTimeOffset started) => (long)(DateTimeOffset.Now - started).TotalMilliseconds;

    /// <summary>A built-in model, downloaded only on the student's press (I1); one download at a time (I3). Then it is in use (I6).</summary>
    public async Task<(bool Ok, string Message)> InstallAsync(ModelRole role, string optionKey, IProgress<double>? progress, CancellationToken ct = default)
    {
        if (role == ModelRole.Vision && optionKey == "ollama:" + RecommendedVision && OllamaPull is { } pull)
            return await PullVisionAsync(pull, progress, ct).ConfigureAwait(false);
        if (role == ModelRole.SpeechToText && optionKey.StartsWith("speech:", StringComparison.Ordinal)
            && (optionKey == "speech:" + SpeechModelCatalog.Small.Id || optionKey == "speech:" + SpeechModelCatalog.Turbo.Id)
            && SpeechInstall is { } speechInstall)
        {
            if (!_download.Wait(0)) return (false, PromptLanguage.L("正在下载另一个模型。", "Another model is being downloaded."));
            try
            {
                var result = await speechInstall(optionKey["speech:".Length..], progress, ct).ConfigureAwait(false);
                await SnapshotAsync(probe: true, ct).ConfigureAwait(false);
                return result;
            }
            finally
            {
                _download.Release();
            }
        }

        if (role != ModelRole.Reasoning || !optionKey.StartsWith("builtin:", StringComparison.Ordinal)
            || LocalModelCatalog.ById(optionKey["builtin:".Length..]) is not { } choice)
            return (false, PromptLanguage.L("这一项这一版不能安装。", "This cannot be installed in this version."));
        if (!_download.Wait(0)) return (false, PromptLanguage.L("正在下载另一个模型。", "Another model is being downloaded."));
        try
        {
            var (ok, message) = await _local.InstallModelAsync(choice, progress, ct).ConfigureAwait(false);
            if (ok)
            {
                var chosen = _local.ChooseBuiltIn(choice.Id);
                if (chosen.Ok) LocalReasoningChanged?.Invoke(Chosen(), true);
            }

            await SnapshotAsync(probe: true, ct).ConfigureAwait(false);
            return (ok, message);
        }
        finally
        {
            _download.Release();
        }
    }
}
