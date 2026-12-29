using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// The primary inference model from the settings page: an OpenAI-compatible endpoint
/// (base URL + model name + API key). Configured here, it outranks the bundled model, which
/// in turn outranks standby — so "primary" means exactly what the settings page says.
///
/// Design 45, 1-4: there can be several cloud accounts, one of them in use (<see cref="AppSettings.CloudAccounts"/>).
/// <see cref="Use"/>, <see cref="Add"/>, <see cref="Change"/> and <see cref="Remove"/> work on the list; <see cref="UseCloud"/> and
/// <see cref="ClearCloud"/> (the three-field form) work on the account in use, so their callers did not change. Switching
/// replaces the router's first model at once, without a restart, and the outbound check still wraps it (定下的事 3).
///
/// The Core project cannot reference the HTTP adapter, so the provider is injected.
/// </summary>
public sealed partial class CloudModelService
{
    /// <summary>Design 45, 1-4 (R2): at most this many cloud accounts.</summary>
    public const int MaxAccounts = 10;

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
    /// The key that what the form holds stands for, for the account in use. The form shows dots for a saved key; the dots (or
    /// an empty box) mean "the saved one", and the saved key only ever goes to the address it was saved
    /// for, so changing the address cannot carry it to another server (design 45, 1-4, 定下的事 2: the same for every account).
    /// </summary>
    public (bool Ok, string Key, string Message) ResolveKey(string baseUrl, string apiKey) => Resolve(Current, baseUrl, apiKey);

    /// <summary>
    /// 12-11 review: the saved key cannot be opened here and the form sent only the dots (or, for the same address, nothing).
    /// Saving would register the cloud with an empty key, so every question would go out first and come back 401; the
    /// student is asked for the key instead. An empty box for a new address is a keyless endpoint and stays allowed.
    /// </summary>
    public bool NeedsKeyAgain(string baseUrl, string apiKey) => NeedsKeyAgain(Current, baseUrl, apiKey);

    /// <summary>Design 45, 1-4: the account in use; null when there is none.</summary>
    private CloudAccount? Current => Settings.CloudAccounts?.FirstOrDefault(a => a.Id == Settings.CloudAccountId);

    private static (bool Ok, string Key, string Message) Resolve(CloudAccount? account, string baseUrl, string apiKey)
    {
        apiKey = (apiKey ?? string.Empty).Trim();
        var masked = apiKey.Length > 0 && apiKey.All(c => c == '•');
        if (NeedsKeyAgain(account, baseUrl, apiKey))
            return (false, string.Empty, PromptLanguage.L(
                "这台电脑解不开保存的 API 密钥，云端模型没有保存。请重新填写密钥。",
                "The saved API key cannot be opened on this computer, so the cloud model was not saved. Enter the key again."));
        if (apiKey.Length > 0 && !masked) return (true, apiKey, string.Empty);

        var saved = account?.ApiKey ?? string.Empty;
        if (saved.Length > 0 && CloudAccountFile.SameAddress(baseUrl, account!.BaseUrl)) return (true, saved, string.Empty);
        if (masked && saved.Length > 0)
            return (false, string.Empty, PromptLanguage.L(
                "接口地址换了，请重新填写 API 密钥：原来的密钥只发给原来的地址。",
                "The address changed: enter the API key again. The saved key only goes to the address it was saved for."));
        return (true, string.Empty, string.Empty);
    }

    private static bool NeedsKeyAgain(CloudAccount? account, string baseUrl, string apiKey)
    {
        apiKey = (apiKey ?? string.Empty).Trim();
        var masked = apiKey.Length > 0 && apiKey.All(c => c == '•');
        return account is not null && CloudAccountFile.Unreadable(account.ApiKey, account.ApiKeyStored)
               && (masked || (apiKey.Length == 0 && CloudAccountFile.SameAddress((baseUrl ?? string.Empty).Trim(), account.BaseUrl)));
    }

    /// <summary>
    /// The three-field form. Design 45, 1-4: the account in use takes the model name, the address and the key; with none in use
    /// they become a new account in use (at most <see cref="MaxAccounts"/>).
    /// </summary>
    public (bool Ok, string Message) UseCloud(string model, string baseUrl, string apiKey)
    {
        model = (model ?? string.Empty).Trim();
        baseUrl = (baseUrl ?? string.Empty).Trim();
        apiKey = (apiKey ?? string.Empty).Trim();

        var (keyOk, resolved, keyProblem) = ResolveKey(baseUrl, apiKey);
        if (!keyOk) return (false, keyProblem);
        apiKey = resolved;

        if (Problem(model, baseUrl) is { } problem) return (false, problem);
        if (Current is null && (Settings.CloudAccounts?.Count ?? 0) >= MaxAccounts) return (false, TooMany());

        Settings = SettingsStore.Update(_settingsPath, s => s with
        {
            CloudModel = model, CloudBaseUrl = baseUrl, CloudApiKey = apiKey,
            // 39 Z2 R5: the file's old key text goes when the address changes, so it can never reach a new address
            CloudApiKeyStored = CloudAccountFile.SameAddress(baseUrl, s.CloudBaseUrl) ? s.CloudApiKeyStored : null,
            CloudEnabled = true,
        });
        Register(model, baseUrl, apiKey);

        return (true, PromptLanguage.L($"云端模型已保存：{model} @ {HostOf(baseUrl)}", $"Cloud model saved: {model} @ {HostOf(baseUrl)}", $"Model awan disimpan: {model} @ {HostOf(baseUrl)}"));
    }

    /// <summary>What the form must hold: a model name and a full http(s) address.</summary>
    private static string? Problem(string model, string baseUrl)
    {
        if (model.Length == 0) return PromptLanguage.L("请填写模型名称。", "Enter the model name.");
        if (baseUrl.Length == 0) return PromptLanguage.L("请填写接口地址（OpenAI 格式）。", "Enter the URL (OpenAI format).");
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return PromptLanguage.L("接口地址必须是 http(s) 的绝对地址。", "The URL must be a full http(s) address.");
        return null;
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
        // design 45, 1-4 (R4): the tick refuses what choosing the account in the panel refuses, for the same reason
        if (enabled && KeyUnreadable) return (false, UnreadableKey());
        try
        {
            Settings = SettingsStore.Load(_settingsPath) with { CloudEnabled = enabled };
            SettingsStore.Save(_settingsPath, Settings);
        }
        catch (Exception ex)
        {
            return (false, PlainErrors.Say(ex));
        }

        if (enabled && IsConfigured && !KeyUnreadable) Register(Settings.CloudModel!, Settings.CloudBaseUrl!, Settings.CloudApiKey);
        else Unregister();
        return (true, enabled
            ? PromptLanguage.L("先问云端，连不上时用本机", "The cloud is asked first; the local model when it cannot be reached")
            : PromptLanguage.L("不再问云端，只用本机模型", "The cloud is not asked; only the local model answers"));
    }

    /// <summary>
    /// Design 45, 1-4: the account in use goes, with its key (39 Z2 R5); no other account is chosen for the student. Emptying the
    /// three fields is what takes it out of the list (<see cref="CloudAccountFile"/>).
    /// </summary>
    public (bool Ok, string Message) ClearCloud()
    {
        Settings = SettingsStore.Update(_settingsPath, s => s with { CloudBaseUrl = null, CloudModel = null, CloudApiKey = null, CloudApiKeyStored = null });
        Unregister();

        return (true, PromptLanguage.L("已移除云端模型", "Cloud model removed"));
    }

    /// <summary>Design 45, 1-4 (R3): the accounts in the order they were added; never a key.</summary>
    public IReadOnlyList<CloudAccountView> Accounts => (Settings.CloudAccounts ?? [])
        .Select(a => new CloudAccountView(a.Id, a.DisplayName, a.Model, CloudAccountFile.HostOf(a.BaseUrl), KeyState(a), a.Id == Settings.CloudAccountId))
        .ToList();

    /// <summary>Design 45, 1-4: the account the cloud model is; null when there is none (the local model answers).</summary>
    public string? CurrentAccountId => Settings.CloudAccountId;

    /// <summary>
    /// Design 45, 1-4 (定下的事 3, R4): use this account: 先问云端 is on, and the router's first model is this account's at once,
    /// without a restart; the outbound check still wraps it. A key this computer cannot open is not used (39 Z2 R5): it is entered
    /// again first.
    /// </summary>
    public (bool Ok, string Message) Use(string id)
    {
        string? problem = null;
        Settings = SettingsStore.Update(_settingsPath, s =>
        {
            var account = s.CloudAccounts?.FirstOrDefault(a => a.Id == id);
            problem = account is null ? NoSuchAccount()
                : CloudAccountFile.Unreadable(account.ApiKey, account.ApiKeyStored) ? UnreadableKey()
                : Problem(account.Model, account.BaseUrl);
            return problem is null ? s with { CloudAccountId = id, CloudEnabled = true } : null;
        });
        if (problem is not null) return (false, problem);

        Register(Model, BaseUrl, Settings.CloudApiKey);
        var name = Current?.DisplayName ?? HostOf(BaseUrl);
        return (true, PromptLanguage.L($"现在用：{name}（{Model}）", $"Now using {name} ({Model})", $"Kini menggunakan {name} ({Model})"));
    }

    /// <summary>
    /// Design 45, 1-4 (R2): a new account, at most <see cref="MaxAccounts"/>; the account in use stays as it is (<see cref="Use"/>
    /// changes it). The name is the student's own; left empty, the host of the address is shown. A key box with only dots has no
    /// saved key behind it here, so it is refused. <paramref name="useWhenFirst"/>: the very first account is in use at once (待定 631 (1)).
    /// </summary>
    public (bool Ok, string Message, string? Id) Add(string? name, string model, string baseUrl, string apiKey, bool useWhenFirst = false)
    {
        name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        model = (model ?? string.Empty).Trim();
        baseUrl = (baseUrl ?? string.Empty).Trim();
        apiKey = (apiKey ?? string.Empty).Trim();
        if (apiKey.Length > 0 && apiKey.All(c => c == '•')) return (false, PromptLanguage.L("请填写 API 密钥。", "Enter the API key."), null);
        if (Problem(model, baseUrl) is { } problem) return (false, problem, null);

        string? id = null;
        var used = false;
        Settings = SettingsStore.Update(_settingsPath, s =>
        {
            var list = (s.CloudAccounts ?? []).ToList();
            if (list.Count >= MaxAccounts) return null;
            used = useWhenFirst && list.Count == 0;
            id = CloudAccountFile.NextId(s, list);
            list.Add(new CloudAccount { Id = id, Name = name, BaseUrl = baseUrl, Model = model, ApiKey = apiKey.Length == 0 ? null : apiKey });
            return used ? s with { CloudAccounts = list, CloudAccountId = id, CloudEnabled = true } : s with { CloudAccounts = list };
        });
        if (id is null) return (false, TooMany(), null);

        var added = Settings.CloudAccounts!.First(a => a.Id == id);
        if (used)
        {
            // the key as typed: with no way to seal it here (39 Z2 R6) the file does not have it
            Register(model, baseUrl, apiKey);
            return (true, PromptLanguage.L($"已添加，现在用：{added.DisplayName}（{model}）", $"Added. Now using {added.DisplayName} ({model})", $"Ditambah. Kini menggunakan {added.DisplayName} ({model})"), id);
        }

        return (true, PromptLanguage.L($"已添加：{added.DisplayName}", $"Added: {added.DisplayName}", $"Ditambah: {added.DisplayName}"), id);
    }

    /// <summary>
    /// Design 45, 1-4 (R3 改): an account's name, model name, address or key. The key box works as the three-field form's: the
    /// dots or an empty box keep the saved key, but only for the address it was saved for, and a new address needs the key again
    /// (定下的事 2); a key this computer cannot open is asked for again (39 Z2 R5). The account in use is registered again at once.
    /// </summary>
    public (bool Ok, string Message) Change(string id, string? name, string model, string baseUrl, string apiKey)
    {
        name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        model = (model ?? string.Empty).Trim();
        baseUrl = (baseUrl ?? string.Empty).Trim();

        string? problem = null;
        var inUse = false;
        Settings = SettingsStore.Update(_settingsPath, s =>
        {
            var list = (s.CloudAccounts ?? []).ToList();
            var account = list.FirstOrDefault(a => a.Id == id);
            if (account is null)
            {
                problem = NoSuchAccount();
                return null;
            }

            var (keyOk, key, keyProblem) = Resolve(account, baseUrl, apiKey);
            problem = keyOk ? Problem(model, baseUrl) : keyProblem;
            if (problem is not null) return null;

            list[list.IndexOf(account)] = account with
            {
                Name = name, BaseUrl = baseUrl, Model = model, ApiKey = key.Length == 0 ? null : key,
                // 39 Z2 R5: the file's old key text goes when the address changes, so it can never reach a new address
                ApiKeyStored = CloudAccountFile.SameAddress(baseUrl, account.BaseUrl) ? account.ApiKeyStored : null,
            };
            inUse = s.CloudAccountId == id;
            return s with { CloudAccounts = list };
        });
        if (problem is not null) return (false, problem);

        if (inUse && Enabled && IsConfigured && !KeyUnreadable) Register(Model, BaseUrl, Settings.CloudApiKey);
        var changed = Settings.CloudAccounts!.First(a => a.Id == id);
        return (true, PromptLanguage.L($"已保存：{changed.DisplayName}", $"Saved: {changed.DisplayName}", $"Disimpan: {changed.DisplayName}"));
    }

    /// <summary>
    /// Design 45, 1-4 (R3 删; the page asks twice): the account and its key go. When it was the account in use, none is in use
    /// afterwards and the local model answers; no other account is chosen for the student.
    /// </summary>
    public (bool Ok, string Message) Remove(string id)
    {
        var found = false;
        var wasInUse = false;
        Settings = SettingsStore.Update(_settingsPath, s =>
        {
            var list = (s.CloudAccounts ?? []).ToList();
            var account = list.FirstOrDefault(a => a.Id == id);
            if (account is null) return null;
            found = true;
            list.Remove(account);
            if (s.CloudAccountId != id) return s with { CloudAccounts = list };
            wasInUse = true;
            // as clearing the cloud model always did: the three fields empty too (39 Z2 R5)
            return s with { CloudAccounts = list, CloudAccountId = null, CloudBaseUrl = null, CloudModel = null, CloudApiKey = null, CloudApiKeyStored = null };
        });
        if (!found) return (false, NoSuchAccount());
        if (wasInUse) Unregister();

        return (true, PromptLanguage.L("已删除这个账户和它的 API 密钥", "The account and its API key were removed"));
    }

    private static CloudKeyState KeyState(CloudAccount account) =>
        CloudAccountFile.Unreadable(account.ApiKey, account.ApiKeyStored) ? CloudKeyState.Unreadable
        : string.IsNullOrEmpty(account.ApiKey) ? CloudKeyState.None
        : CloudKeyState.Saved;

    private static string UnreadableKey() => PromptLanguage.L(
        "这台电脑解不开这个账户的 API 密钥，请先改这个账户，重新填写密钥。",
        "This computer cannot open this account's API key. Edit the account and enter the key again first.");

    private static string NoSuchAccount() => PromptLanguage.L("没有这个账户。", "There is no such account.");

    private static string TooMany() =>
        PromptLanguage.L($"最多 {MaxAccounts} 个账户，先删掉一个再加。", $"At most {MaxAccounts} accounts: remove one first.", $"Paling banyak {MaxAccounts} akaun: buang satu dahulu.");

    /// <summary>What the settings page shows under the three fields.</summary>
    public string StatusText() => IsConfigured
        ? PromptLanguage.L($"已保存：{Model} @ {HostOf(BaseUrl)}", $"Saved: {Model} @ {HostOf(BaseUrl)}", $"Disimpan: {Model} @ {HostOf(BaseUrl)}")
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
        StartAfresh(model, baseUrl, apiKey);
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
