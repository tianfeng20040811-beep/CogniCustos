using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Resolves a provider per role. Call sites never name a model; they ask for a role.
/// Providers are registered by adapters (local Ollama, cloud OpenAI-compatible, ...).
/// </summary>
public sealed class ModelRouter : IModelRouter
{
    private readonly List<IModelProvider> _providers = new();
    private readonly StandbyModelProvider _standby = new();
    private readonly Dictionary<string, DateTimeOffset> _resting = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    /// <summary>After a failed call the cloud model is skipped for this long, then tried again.</summary>
    public static readonly TimeSpan CloudRetryAfter = TimeSpan.FromSeconds(60);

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
        var locals = available.Skip(1).Where(p => p is not ICloudModelProvider).ToList();
        return locals.Count > 0 ? new FallbackModelProvider(first, locals, this) : first;
    }
}

/// <summary>
/// Always-present last resort so the application still answers when no model is
/// reachable. It never invents content: it describes what the system can do.
/// </summary>
public sealed class StandbyModelProvider : IModelProvider
{
    private readonly Func<string> _catalog;

    public StandbyModelProvider(Func<string>? catalog = null)
    {
        _catalog = catalog ?? (() => "(tool catalog unavailable)");
    }

    public string Id => "standby";
    public ModelRole Role => ModelRole.Reasoning;
    public bool IsAvailable => true;

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
        => Task.FromResult(Array.Empty<float>());

    public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
    {
        var reply = $"""
            当前没有可用的推理模型（本地 Ollama 未连接，且未配置云端模型）。
            系统仍在运行，可直接调用的能力如下：

            {_catalog()}

            你可以直接让我建立任务提议、写入沙箱、检索知识库——这些不需要模型。
            配置模型后（模型设置 -> Ollama 地址 / 模型名），对话即可由模型接管。
            """;
        return Task.FromResult(reply);
    }
}
