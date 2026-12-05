using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Adapters;

/// <summary>
/// Talks the Ollama REST contract directly (127.0.0.1:11434). This is the interface
/// that dsh-plugin-ollama-bridge also speaks, so the two can coexist and either can
/// be swapped: the design is reused, not the JavaScript.
/// </summary>
public sealed class OllamaModelProvider : IModelProvider, INetworkModel
{
    private readonly HttpClient _http;
    private readonly string _model;
    private bool? _available;
    private DateTimeOffset _probedAt;

    /// <summary>A probe answers within this long or Ollama counts as not running.</summary>
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);

    /// <summary>A probe is believed for this long, then asked again (design 04, T4).</summary>
    public static readonly TimeSpan ProbeCacheFor = TimeSpan.FromSeconds(15);

    /// <summary>Replaceable so the 15 s can be tested without waiting.</summary>
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    public OllamaModelProvider(string baseUrl, string model, double temperature = 0.2, int numPredict = 700)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _model = model;
        Temperature = temperature;
        NumPredict = numPredict;
        _http = new HttpClient { BaseAddress = new Uri(BaseUrl + "/"), Timeout = TimeSpan.FromSeconds(120) };
    }

    public string BaseUrl { get; }

    /// <summary>Sampling temperature this instance sends (was a literal in the request body).</summary>
    public double Temperature { get; }

    /// <summary>Hard cap on generated tokens (Ollama's num_predict).</summary>
    public int NumPredict { get; }
    public string Id => $"ollama:{_model}";
    public ModelRole Role => ModelRole.Reasoning;
    public bool IsAvailable
    {
        get
        {
            if (_available is { } known && Clock() - _probedAt < ProbeCacheFor) return known;
            return Probe();
        }
    }

    /// <summary>Ollama answers /api/tags and lists this model ("x" and "x:latest" are the same, T2).</summary>
    private bool Probe()
    {
        try
        {
            using var cts = new CancellationTokenSource(ProbeTimeout);
            using var resp = _http.GetAsync("api/tags", cts.Token).GetAwaiter().GetResult();
            if (!resp.IsSuccessStatusCode)
            {
                _available = false;
            }
            else
            {
                var json = resp.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
                _available = Lists(json, _model);
            }
        }
        catch
        {
            _available = false;
        }

        _probedAt = Clock();
        return _available.Value;
    }

    /// <summary>The model's name is in an /api/tags answer, exactly; a missing ":tag" means ":latest".</summary>
    public static bool Lists(string tagsJson, string model)
    {
        static string Full(string name) => name.Contains(':') ? name : name + ":latest";
        try
        {
            using var doc = JsonDocument.Parse(tagsJson);
            if (!doc.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array) return false;
            foreach (var m in models.EnumerateArray())
            {
                var name = m.TryGetProperty("name", out var n) ? n.GetString() : m.TryGetProperty("model", out var n2) ? n2.GetString() : null;
                if (name is not null && string.Equals(Full(name), Full(model), StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch (JsonException)
        {
        }

        return false;
    }

    /// <summary>Re-probe after the user changes settings.</summary>
    public void ResetAvailability() => _available = null;

    public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
    {
        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(system)) messages.Add(new { role = "system", content = system });
        messages.Add(new { role = "user", content = user });

        var body = new
        {
            model = _model,
            stream = false,
            messages,
            options = new { temperature = Temperature, num_predict = NumPredict }
        };

        HttpResponseMessage resp;
        string text;
        try
        {
            resp = await _http.PostAsJsonAsync("api/chat", body, ct).ConfigureAwait(false);
            text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // a failed call forgets the last probe (T4)
            _available = null;
            throw;
        }

        using var _ = resp;
        if (!resp.IsSuccessStatusCode)
        {
            _available = null;
            throw new InvalidOperationException($"Ollama HTTP {(int)resp.StatusCode}: {Trim(text)}");
        }

        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.TryGetProperty("message", out var msg) && msg.TryGetProperty("content", out var content))
            return content.GetString() ?? "";
        throw new InvalidOperationException("Ollama response carried no message.content");
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        var body = new { model = _model, prompt = text };
        using var resp = await _http.PostAsJsonAsync("api/embeddings", body, ct).ConfigureAwait(false);
        var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return Array.Empty<float>();
        using var doc = JsonDocument.Parse(raw);
        if (!doc.RootElement.TryGetProperty("embedding", out var emb)) return Array.Empty<float>();
        return emb.EnumerateArray().Select(e => (float)e.GetDouble()).ToArray();
    }

    private static string Trim(string s) => s.Length <= 300 ? s : s[..300];

    /// <summary>Lists installed models, useful for the settings pane.</summary>
    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync("api/tags", ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return Array.Empty<string>();
            var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("models", out var models)) return Array.Empty<string>();
            return models.EnumerateArray()
                .Select(m => m.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "")
                .Where(s => s.Length > 0)
                .ToArray();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }
}
