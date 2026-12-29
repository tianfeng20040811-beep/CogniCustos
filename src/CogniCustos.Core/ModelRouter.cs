using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Resolves a provider per role. Call sites never name a model; they ask for a role.
/// Providers are registered by adapters (local Ollama, cloud OpenAI-compatible, ...).
/// </summary>
public sealed class ModelRouter : IModelRouter
{
    private readonly List<IModelProvider> _providers = new();
    private readonly StandbyModelProvider _standby;
    private readonly Dictionary<string, DateTimeOffset> _resting = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    /// <summary>After a failed call the cloud model is skipped for this long, then tried again.</summary>
    public static readonly TimeSpan CloudRetryAfter = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Pre-push review ② (12-17): whether the built-in text reader can read pictures now; the runtime sets it. The standby's
    /// list says a scanned PDF is read only when this is true (unset: false).
    /// </summary>
    public Func<bool>? PicturesReadable { get; set; }

    public ModelRouter()
    {
        _standby = new StandbyModelProvider(() => NoModelCatalog.Text(PicturesReadable?.Invoke() == true));
    }

    /// <summary>Replaceable so the retry window can be tested without waiting.</summary>
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    /// <summary>A provider just failed: skip it for <see cref="CloudRetryAfter"/>.</summary>
    public void Rest(IModelProvider provider)
    {
        lock (_sync) _resting[provider.Id] = Clock() + CloudRetryAfter;
    }

    public bool IsResting(IModelProvider provider, out DateTimeOffset until)
    {
        lock (_sync)
        {
            if (_resting.TryGetValue(provider.Id, out until) && until > Clock()) return true;
            _resting.Remove(provider.Id);
            until = default;
            return false;
        }
    }

    /// <summary>A provider answered or passed a test: it is not skipped any more.</summary>
    public void ClearRest(string providerId)
    {
        lock (_sync) _resting.Remove(providerId);
    }

    /// <summary>What each model last did (a test or a real answer), in memory only (design 04, T1).</summary>
    public ModelEvidenceLog Evidence { get; } = new();

    /// <summary>Remove one provider (the cloud service replaces only what it registered itself).</summary>
    public void Remove(IModelProvider provider)
    {
        lock (_sync) _providers.Remove(provider);
    }

    public IReadOnlyList<IModelProvider> All
    {
        get
        {
            lock (_sync) return _providers.ToList();
        }
    }

    public void Add(IModelProvider provider)
    {
        lock (_sync) _providers.Add(provider);
    }

    /// <summary>Register at highest priority (a configured cloud model outranks local ones).</summary>
    public void AddFirst(IModelProvider provider)
    {
        lock (_sync) _providers.Insert(0, provider);
    }

    /// <summary>Replace every provider of one role (kept for older callers; switching local models uses <see cref="ReplaceLocal"/>).</summary>
    public void ReplaceRole(ModelRole role, IModelProvider? provider)
    {
        lock (_sync)
        {
            _providers.RemoveAll(p => p.Role == role);
            if (provider is not null) _providers.Add(provider);
        }
    }

    /// <summary>Replace the local models of one role in this order; the cloud model stays in front (design 04, M13).</summary>
    public void ReplaceLocal(ModelRole role, IReadOnlyList<IModelProvider> locals)
    {
        lock (_sync)
        {
            _providers.RemoveAll(p => p.Role == role && p is not ICloudModelProvider);
            _providers.AddRange(locals.Where(p => p.Role == role));
        }
    }

    /// <summary>
    /// The first available provider for the role. With two or more available the answer is a
    /// <see cref="FallbackModelProvider"/>: the first, then the local ones in order when it fails (plan F4; design 04, B2).
    /// </summary>
    public IModelProvider Resolve(ModelRole role)
    {
        List<IModelProvider> candidates;
        lock (_sync) candidates = _providers.Where(p => p.Role == role).ToList();
        var available = candidates.Where(p => p.IsAvailable).ToList();
        if (available.Count == 0) return _standby;

        var first = available[0];
        // design 21, X6: only models really on this computer catch a failure (an Ollama elsewhere is used only when chosen)
        var locals = available.Skip(1)
            .Where(p => p is not ICloudModelProvider && (p is not INetworkModel network || ModelPlacement.IsLoopback(network.BaseUrl)))
            .ToList();
        return locals.Count > 0 ? new FallbackModelProvider(first, locals, this) : first;
    }
}

/// <summary>
/// Always-present last resort so the application still answers when no model is
/// reachable. It never invents content: it describes what the system can do.
/// </summary>
public sealed class StandbyModelProvider : IModelProvider
{
    private readonly Func<string>? _catalog;

    /// <param name="catalog">What works without a model (the router gives <see cref="NoModelCatalog.Text"/>). Without one the
    /// answer is the first sentence only: it used to end with an English placeholder, "(tool catalog unavailable)", in both
    /// interface languages (coordinator's ruling 12-17, ①).</param>
    public StandbyModelProvider(Func<string>? catalog = null)
    {
        _catalog = catalog;
    }

    public string Id => "standby";
    public ModelRole Role => ModelRole.Reasoning;
    public bool IsAvailable => true;

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
        => Task.FromResult(Array.Empty<float>());

    public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
    {
        // design 04, G17: one sentence that says where to look, then what works without a model
        var first = PromptLanguage.L(
            "现在没有能回答的模型。打开 设置 › 模型配置，看每个角色的状态和下一步。",
            "Nothing can answer right now. Open Settings › Model configuration to see each role's state and what to do next.");
        var catalog = _catalog?.Invoke()?.Trim();
        if (string.IsNullOrEmpty(catalog)) return Task.FromResult(first);
        return Task.FromResult(first + PromptLanguage.L("\n不用模型也能做的事：\n\n", "\nWhat works without a model:\n\n") + catalog);
    }
}
