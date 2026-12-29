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
public sealed class OllamaModelProvider : IStreamingModelProvider, IConstrainedModelProvider, INetworkModel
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

    /// <param name="handler">Only for tests: answers the HTTP calls instead of a real Ollama.</param>
    public OllamaModelProvider(string baseUrl, string model, double temperature = 0.2, int numPredict = 700,
        HttpMessageHandler? handler = null)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _model = model;
        Temperature = temperature;
        NumPredict = numPredict;
        // design 45, 1-7 C: every request stamps the time for Settings > Offline and network
        _http = new HttpClient(CogniCustos.Core.NetworkContacts.Counting(CogniCustos.Core.NetworkContacts.Ollama, handler));
        _http.BaseAddress = new Uri(BaseUrl + "/");
        _http.Timeout = TimeSpan.FromSeconds(120);
    }

    /// <summary>Ollama's own counters from the last streamed answer (design 08, M3); null before one finished.</summary>
    public ModelRunStats? LastRun { get; private set; }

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

    public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) =>
        PostAsync(ChatBody(_model, system, user, Temperature, NumPredict, null), ct);

    /// <summary>Design 22, R2: the answer held to a JSON schema (Ollama's <c>format</c>), temperature 0.</summary>
    public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) =>
        PostAsync(ChatBody(_model, system, user, 0, output.MaxTokens, output.JsonSchema), ct);

    /// <summary>
    /// Room for the instruction, the examples and the talk: 4,096, which is what Ollama gives by itself, was too little for them, and the call was refused (12-26).
    /// The same for every call: with another number the model would be loaded anew.
    /// </summary>
    public const int Context = 6144;

    /// <summary>The non-streamed <c>api/chat</c> body; <paramref name="jsonSchema"/> becomes <c>format</c> when given (design 22, R2).</summary>
    public static Dictionary<string, object> ChatBody(string model, string system, string user, double temperature, int numPredict, string? jsonSchema)
    {
        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(system)) messages.Add(new { role = "system", content = system });
        messages.Add(new { role = "user", content = user });
        var body = new Dictionary<string, object>
        {
            ["model"] = model,
            ["stream"] = false,
            ["messages"] = messages,
            ["think"] = false,   // a model that can think aloud (Qwen3.5) answers at once; one that cannot takes no notice
            // qwen3.5 comes from Ollama with a presence penalty of 1.5: names and days that stand in the prompt are then avoided, 83 % of 170 sentences understood instead of 88 % (12-26)
            ["options"] = new { temperature, num_predict = numPredict, presence_penalty = 0, num_ctx = Context },
        };
        if (jsonSchema is not null)
        {
            using var schema = JsonDocument.Parse(jsonSchema);
            body["format"] = schema.RootElement.Clone();
        }

        return body;
    }

    private async Task<string> PostAsync(Dictionary<string, object> body, CancellationToken ct)
    {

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
            throw CogniCustos.Core.PlainErrors.Ollama((int)resp.StatusCode, Trim(text));
        }

        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.TryGetProperty("message", out var msg) && msg.TryGetProperty("content", out var content))
            return content.GetString() ?? "";
        throw CogniCustos.Core.PlainErrors.Ollama((int)resp.StatusCode, "no message.content");
    }

    /// <summary>
    /// The same request with <c>stream = true</c>: every non-empty <c>message.content</c> piece goes to
    /// <paramref name="onText"/> as it arrives; the last line's counters are kept in <see cref="LastRun"/>.
    /// Only <c>content</c> counts: a thinking field is not an answer (design 08, M2).
    /// </summary>
    public async Task<string> CompleteAsync(string system, string user, Action<string> onText, CancellationToken ct = default)
    {
        LastRun = null;
        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(system)) messages.Add(new { role = "system", content = system });
        messages.Add(new { role = "user", content = user });
        var body = new
        {
            model = _model,
            stream = true,
            messages,
            think = false,
            options = new { temperature = Temperature, num_predict = NumPredict, presence_penalty = 0, num_ctx = Context }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat") { Content = JsonContent.Create(body) };
        HttpResponseMessage resp;
        try
        {
            resp = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _available = null;
            throw;
        }

        using var _ = resp;
        if (!resp.IsSuccessStatusCode)
        {
            _available = null;
            var error = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw CogniCustos.Core.PlainErrors.Ollama((int)resp.StatusCode, Trim(error));
        }

        var answer = new StringBuilder();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (line.Length == 0) continue;
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var err)) throw CogniCustos.Core.PlainErrors.Ollama(0, Trim(err.ToString()));
            if (root.TryGetProperty("message", out var msg) && msg.TryGetProperty("content", out var content)
                && content.GetString() is { Length: > 0 } piece)
            {
                answer.Append(piece);
                onText(piece);
            }

            if (root.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True)
            {
                static double Ms(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetInt64(out var ns) ? ns / 1_000_000d : 0;
                static int Count(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out var n) ? n : 0;
                LastRun = new ModelRunStats(Ms(root, "load_duration"), Count(root, "prompt_eval_count"), Ms(root, "prompt_eval_duration"),
                    Count(root, "eval_count"), Ms(root, "eval_duration"));
                // review 12-23, 6: it stopped at num_predict, not at its end
                if (root.TryGetProperty("done_reason", out var reason) && reason.GetString() == "length" && AnswerMarks.Current is { } marks && answer.Length > 0) marks.Stopped.Add(answer.ToString());
                break;
            }
        }

        return answer.ToString();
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
    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct = default) =>
        await TryListModelsAsync(ct).ConfigureAwait(false) ?? Array.Empty<string>();

    /// <summary>
    /// The installed models, or null when Ollama did not answer: not running or not installed, a wrong address, an error
    /// status, an answer that is not Ollama's, or the timeout. An empty list means Ollama answered and has no models.
    /// Review 12-07: the roles table took "no answer" for "running with nothing installed", so on a computer without Ollama
    /// the vision row said not installed and offered a download that could not work.
    /// </summary>
    public async Task<IReadOnlyList<string>?> TryListModelsAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync("api/tags", ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("models", out var models)) return null;
            return models.EnumerateArray()
                .Select(m => m.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "")
                .Where(s => s.Length > 0)
                .ToArray();
        }
        catch
        {
            return null;
        }
    }
}
