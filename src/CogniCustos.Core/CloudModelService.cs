using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// The primary inference model from the settings page: an OpenAI-compatible endpoint
/// (base URL + model name + API key). Configured here, it outranks the bundled model, which
/// in turn outranks standby — so "primary" means exactly what the settings page says.
///
/// The Core project cannot reference the HTTP adapter, so the provider is injected.
/// </summary>
public sealed class CloudModelService
{
    private readonly ModelRouter _router;
    private readonly string _settingsPath;
    private Func<string, string, string?, IModelProvider> _factory;
    private Func<IModelProvider, IModelProvider>? _guard;
    private IModelProvider? _registered;

    public CloudModelService(ModelRouter router, string settingsPath,
        Func<string, string, string?, IModelProvider>? factory = null)
    {
        _router = router;
        _settingsPath = settingsPath;
        _factory = factory ?? ((url, model, key) => new UnconfiguredCloudProvider(url, model));

        Settings = SettingsStore.Load(_settingsPath);
        // Register takes (model, baseUrl, key); this call used to pass the two the other way round
        if (IsConfigured && Enabled && !KeyUnreadable) Register(Settings.CloudModel!, Settings.CloudBaseUrl!, Settings.CloudApiKey);
    }

    /// <summary>
    /// Every provider this service registers is wrapped by <paramref name="guard"/> (the outbound
    /// check). Setting it re-registers a saved configuration so nothing stays unwrapped.
    /// </summary>
    public void SetGuard(Func<IModelProvider, IModelProvider> guard)
    {
        _guard = guard;
        if (IsConfigured && Enabled && !KeyUnreadable) Register(Settings.CloudModel!, Settings.CloudBaseUrl!, Settings.CloudApiKey);
    }

    /// <summary>
    /// Late binding: the desktop app injects the real HTTP adapter after construction.
    /// Registering again makes an already-saved configuration take effect immediately.
    /// </summary>
    public void SetFactory(Func<string, string, string?, IModelProvider> factory)
    {
        _factory = factory;
        if (IsConfigured && Enabled && !KeyUnreadable) Register(Settings.CloudModel!, Settings.CloudBaseUrl!, Settings.CloudApiKey);
    }

    public AppSettings Settings { get; private set; }

    /// <summary>A model name and a base URL are enough; the key is optional for local endpoints.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Settings.CloudBaseUrl) && !string.IsNullOrWhiteSpace(Settings.CloudModel);

    public string Model => Settings.CloudModel ?? string.Empty;

    public string BaseUrl => Settings.CloudBaseUrl ?? string.Empty;

    /// <summary>Design 39, Z2 (R5): a key was saved but cannot be opened on this computer; the cloud model is not registered this time.</summary>
    public bool KeyUnreadable => SettingsStore.KeyUnreadable(Settings);

    /// <summary>Never returns the key itself.</summary>
    public string KeyHint => string.IsNullOrWhiteSpace(Settings.CloudApiKey) ? "" : PromptLanguage.L("已填写", "filled in");

    /// <summary>
    /// The key that what the form holds stands for. The form shows dots for a saved key; the dots (or
    /// an empty box) mean "the saved one", and the saved key only ever goes to the address it was saved
    /// for, so changing the address cannot carry it to another server.
    /// </summary>
    public (bool Ok, string Key, string Message) ResolveKey(string baseUrl, string apiKey)
    {
        apiKey = (apiKey ?? string.Empty).Trim();
        var masked = apiKey.Length > 0 && apiKey.All(c => c == '\u2022');
        if (NeedsKeyAgain(baseUrl, apiKey))
            return (false, string.Empty, PromptLanguage.L(
                "这台电脑解不开保存的 API 密钥，云端模型没有保存。请重新填写密钥。",
                "The saved API key cannot be opened on this computer, so the cloud model was not saved. Enter the key again."));
        if (apiKey.Length > 0 && !masked) return (true, apiKey, string.Empty);

        var saved = Settings.CloudApiKey ?? string.Empty;
        if (saved.Length > 0 && SameAddress(baseUrl, Settings.CloudBaseUrl)) return (true, saved, string.Empty);
        if (masked && saved.Length > 0)
            return (false, string.Empty, PromptLanguage.L(
                "接口地址换了，请重新填写 API 密钥：原来的密钥只发给原来的地址。",
                "The address changed: enter the API key again. The saved key only goes to the address it was saved for."));
        return (true, string.Empty, string.Empty);
    }

    /// <summary>
    /// 12-11 review: the saved key cannot be opened here and the form sent only the dots (or, for the same address, nothing).
    /// Saving would register the cloud with an empty key, so every question would go out first and come back 401; the
    /// student is asked for the key instead. An empty box for a new address is a keyless endpoint and stays allowed.
    /// </summary>
    public bool NeedsKeyAgain(string baseUrl, string apiKey)
    {
        apiKey = (apiKey ?? string.Empty).Trim();
        var masked = apiKey.Length > 0 && apiKey.All(c => c == '\u2022');
        return KeyUnreadable && (masked || (apiKey.Length == 0 && SameAddress((baseUrl ?? string.Empty).Trim(), Settings.CloudBaseUrl)));
    }

    private static bool SameAddress(string? one, string? other) =>
        Uri.TryCreate(one, UriKind.Absolute, out var a) && Uri.TryCreate(other, UriKind.Absolute, out var b)
        && a.Scheme == b.Scheme && a.Port == b.Port && a.Host.Equals(b.Host, StringComparison.OrdinalIgnoreCase);

    public (bool Ok, string Message) UseCloud(string model, string baseUrl, string apiKey)
    {
        model = (model ?? string.Empty).Trim();
        baseUrl = (baseUrl ?? string.Empty).Trim();
        apiKey = (apiKey ?? string.Empty).Trim();

        var (keyOk, resolved, keyProblem) = ResolveKey(baseUrl, apiKey);
        if (!keyOk) return (false, keyProblem);
        apiKey = resolved;

        if (model.Length == 0) return (false, PromptLanguage.L("请填写模型名称。", "Enter the model name."));
        if (baseUrl.Length == 0) return (false, PromptLanguage.L("请填写接口地址（OpenAI 格式）。", "Enter the URL (OpenAI format)."));
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return (false, PromptLanguage.L("接口地址必须是 http(s) 的绝对地址。", "The URL must be a full http(s) address."));

        Settings = SettingsStore.Load(_settingsPath) with { CloudModel = model, CloudBaseUrl = baseUrl, CloudApiKey = apiKey,
            // 39 Z2 R5: the file's old key text goes when the address changes, so it can never reach a new address
            CloudApiKeyStored = SameAddress(baseUrl, Settings.CloudBaseUrl) ? Settings.CloudApiKeyStored : null, CloudEnabled = true };
        SettingsStore.Save(_settingsPath, Settings);
        Register(model, baseUrl, apiKey);

        return (true, PromptLanguage.L($"云端模型已保存：{model} @ {uri.Host}", $"Cloud model saved: {model} @ {uri.Host}"));
    }

    /// <summary>
    /// Stop using the cloud model without forgetting the configuration (the user may be
    /// trying the local one for a while; the fields stay filled).
    /// </summary>
    public void Unregister()
    {
        if (_registered is not null) _router.Remove(_registered);
        _registered = null;
    }

    /// <summary>"先问云端": off keeps the saved model but does not ask it; saved, so a restart keeps it (design 04, G9).</summary>
    public bool Enabled => Settings.CloudEnabled;

    public (bool Ok, string Message) SetEnabled(bool enabled)
    {
        try
        {
            Settings = SettingsStore.Load(_settingsPath) with { CloudEnabled = enabled };
            SettingsStore.Save(_settingsPath, Settings);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }

        if (enabled && IsConfigured && !KeyUnreadable) Register(Settings.CloudModel!, Settings.CloudBaseUrl!, Settings.CloudApiKey);
        else Unregister();
        return (true, enabled
            ? PromptLanguage.L("先问云端，连不上时用本机", "The cloud is asked first; the local model when it cannot be reached")
            : PromptLanguage.L("不再问云端，只用本机模型", "The cloud is not asked; only the local model answers"));
    }

    public (bool Ok, string Message) ClearCloud()
    {
        Settings = SettingsStore.Load(_settingsPath) with { CloudBaseUrl = null, CloudModel = null, CloudApiKey = null, CloudApiKeyStored = null };   // 39 Z2 R5
        SettingsStore.Save(_settingsPath, Settings);
        Unregister();

        return (true, PromptLanguage.L("已移除云端模型", "Cloud model removed"));
    }

    /// <summary>What the settings page shows under the three fields.</summary>
    public string StatusText() => IsConfigured
        ? PromptLanguage.L($"已保存：{Model} @ {HostOf(BaseUrl)}", $"Saved: {Model} @ {HostOf(BaseUrl)}")
        : PromptLanguage.L("还没设置：由本机模型回答", "Not set up: the local model answers");

    private static string HostOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;

    /// <summary>
    /// Put the cloud model first. Only the provider this service registered before is replaced:
    /// local models stay registered behind it, so the router can fall back to them when the cloud
    /// cannot be reached (plan F4). This used to remove every reasoning model.
    /// </summary>
    private void Register(string model, string baseUrl, string? apiKey)
    {
        Unregister();
        var provider = _factory(baseUrl, model, apiKey);
        _registered = _guard is null ? provider : _guard(provider);
        _router.AddFirst(_registered);
    }
}

/// <summary>Placeholder when no HTTP adapter is injected: it reports unavailable, honestly.</summary>
internal sealed class UnconfiguredCloudProvider : IModelProvider
{
    public UnconfiguredCloudProvider(string baseUrl, string model)
    {
        BaseUrl = baseUrl;
        Model = model;
    }

    public string BaseUrl { get; }
    public string Model { get; }

    public string Id => $"cloud:{Model}";
    public ModelRole Role => ModelRole.Reasoning;
    public bool IsAvailable => false;

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
        => Task.FromResult(Array.Empty<float>());

    public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        => Task.FromResult("(cloud provider not wired in this process)");
}
