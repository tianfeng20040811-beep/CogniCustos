using System.Net.Http.Json;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Adapters;

/// <summary>
/// Ollama's vision endpoint, same REST style as <see cref="OllamaModelProvider"/>.
///
/// The point-read reader uses this only when the selected rectangle has no text layer
/// (a scanned page, a chart, a photo of a slide). Everything else stays text: it is cheaper,
/// it keeps the image on this machine either way, and a 4B vision model is a better
/// describer than an explainer.
/// </summary>
public sealed class OllamaVisionModel : IVisionModel
{
    private readonly HttpClient _http;
    private readonly string _model;
    private bool? _available;

    public OllamaVisionModel(string baseUrl, string model = "qwen3-vl:2b-instruct",
        double temperature = 0.1, int numPredict = 500)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _model = model;
        Temperature = temperature;
        NumPredict = numPredict;
        // design 45, 1-7 C: every request stamps the time for Settings > Offline and network
        _http = new HttpClient(CogniCustos.Core.NetworkContacts.Counting(CogniCustos.Core.NetworkContacts.Ollama)) { BaseAddress = new Uri(BaseUrl + "/"), Timeout = TimeSpan.FromMinutes(3) };
    }

    public string BaseUrl { get; }
    public double Temperature { get; }
    public int NumPredict { get; }
    public string Id => $"ollama-vision:{_model}";
    public string Model => _active ?? _model;

    /// <summary>The tag the settings asked for (Model may be an installed size of the same name, design 07 R6).</summary>
    public string ConfiguredModel => _model;

    public string ActiveModel => Model;

    private string? _active;

    /// <summary>Whether Ollama is on this computer, asked only after nothing answered there (Fable 12-19, line 1166); a check gives its own answer.</summary>
    public Func<bool> Installed { get; init; } = CogniCustos.Core.OllamaInstall.OnThisComputer;

    /// <summary>
    /// Design 07, R4, R6, R7: only an Ollama on this computer and a tag that is not hosted (no request otherwise);
    /// not running (or not found on this computer); the tag itself, else an installed size of the same name; else not installed.
    /// Asked fresh.
    /// </summary>
    public VisionAvailability Probe()
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || !uri.IsLoopback || CogniCustos.Core.LocalModelService.IsHostedModel(_model))
        {
            _available = false;
            return VisionAvailability.NotLocal;
        }

        string raw;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var resp = _http.GetAsync("api/tags", cts.Token).GetAwaiter().GetResult();
            if (!resp.IsSuccessStatusCode) { _available = false; return VisionAvailability.NotRunning; }
            raw = resp.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
        }
        catch
        {
            _available = false;
            return Installed() ? VisionAvailability.NotRunning : VisionAvailability.NotFound;
        }

        if (OllamaModelProvider.Lists(raw, _model))
        {
            _active = _model;
            _available = true;
            return VisionAvailability.Ready;
        }

        // another size of the same model, not a hosted one: the first by name (the same choice as the Settings row, review 3 #16c)
        var names = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("models", out var models))
                foreach (var m in models.EnumerateArray())
                    if (m.TryGetProperty("name", out var n) && n.GetString() is { } name) names.Add(name);
        }
        catch (JsonException) { }

        var other = CogniCustos.Core.ModelRoleService.PickVisionTag(_model, names);
        _active = other;
        _available = other is not null;
        return other is null ? VisionAvailability.NotInstalled : VisionAvailability.Ready;
    }

    /// <summary>One picture with an output limit (R8); Truncated when Ollama stopped at the limit.</summary>
    public async Task<VisionReading> ReadAsync(string prompt, byte[] png, int maxTokens, CancellationToken ct = default)
    {
        if (png.Length == 0) throw new ArgumentException("empty image", nameof(png));
        var body = new
        {
            model = Model,
            prompt,
            stream = false,
            images = new[] { Convert.ToBase64String(png) },
            think = false, // user test 12-06 (#18): a thinking model otherwise spends the whole budget thinking
            options = new { temperature = Temperature, num_predict = maxTokens }
        };

        using var resp = await _http.PostAsJsonAsync("api/generate", body, ct).ConfigureAwait(false);
        var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw CogniCustos.Core.PlainErrors.Ollama((int)resp.StatusCode, Trim(text));

        using var doc = JsonDocument.Parse(text);
        var answer = doc.RootElement.TryGetProperty("response", out var response) ? response.GetString() ?? string.Empty
            : throw CogniCustos.Core.PlainErrors.Ollama((int)resp.StatusCode, "no response");
        var cut = doc.RootElement.TryGetProperty("done_reason", out var reason)
            ? reason.GetString() == "length"
            : doc.RootElement.TryGetProperty("eval_count", out var count) && count.TryGetInt32(out var n) && n >= maxTokens;
        var thinking = doc.RootElement.TryGetProperty("thinking", out var thought) && thought.ValueKind == JsonValueKind.String
            ? thought.GetString()?.Length ?? 0 : 0;
        return new VisionReading(answer.Trim(), cut) { ThinkingChars = thinking };
    }

    public bool IsAvailable
    {
        get
        {
            // remembered until asked again (the reader uses it); the picture path calls Probe() each time
            _available ??= Probe() == VisionAvailability.Ready;
            return _available.Value;
        }
    }

    public void ResetAvailability() => _available = null;

    public async Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default)
    {
        if (png.Length == 0) throw new ArgumentException("empty image", nameof(png));

        // Ollama takes base64 in the "images" array of /api/generate.
        var body = new
        {
            model = Model,
            prompt,
            stream = false,
            images = new[] { Convert.ToBase64String(png) },
            options = new { temperature = Temperature, num_predict = NumPredict }
        };

        using var resp = await _http.PostAsJsonAsync("api/generate", body, ct).ConfigureAwait(false);
        var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw CogniCustos.Core.PlainErrors.Ollama((int)resp.StatusCode, Trim(text));

        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.TryGetProperty("response", out var response))
            return (response.GetString() ?? string.Empty).Trim();

        throw CogniCustos.Core.PlainErrors.Ollama((int)resp.StatusCode, "no response");
    }

    private static string Trim(string s) => s.Length <= 300 ? s : s[..300];
}
