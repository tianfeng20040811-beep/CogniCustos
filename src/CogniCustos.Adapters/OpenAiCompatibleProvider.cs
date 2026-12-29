using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Adapters;

/// <summary>
/// Any OpenAI-compatible endpoint. This is the interface the proposal commits to
/// ("external models will be reached through the OpenAI-compatible API"), so the
/// same class talks to a real cloud provider, to a local llama.cpp server, or to
/// Ollama's /v1 shim — which is how the outbound gate can be demonstrated without
/// spending money.
/// </summary>
public sealed class OpenAiCompatibleProvider : ICloudModelProvider
{
    private readonly HttpClient _http;
    private readonly string? _apiKey;
    private readonly string _model;

    /// <param name="replyCap">The whole request, both paths included, ends after this long (design 04, W2; tests pass a short one).</param>
    public OpenAiCompatibleProvider(string baseUrl, string model, string? apiKey, double temperature = 0.2, TimeSpan? replyCap = null)
    {
        var normalized = BaseOf(baseUrl);
        Endpoint = normalized;
        _model = model;
        Temperature = temperature;
        ReplyCap = replyCap ?? CloudTiming.Reply;
        _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey;
        // 5 s to connect (W1); the reply cap is enforced per call below, so the client itself never times out
        var handler = new SocketsHttpHandler { ConnectTimeout = CloudTiming.Connect };
        _http = new HttpClient(NetworkContacts.Counting(NetworkContacts.Cloud, handler)) { // design 45, 1-7 C: what went out is in the outbound record
            BaseAddress = new Uri(normalized + "/"), Timeout = Timeout.InfiniteTimeSpan };
        if (_apiKey is not null)
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
    }

    /// <summary>
    /// The address without the path this class puts behind it. Providers print the whole one ("https://…/v1/chat/completions"), and pasted as it stands the path was there twice: every call was a 404
    /// (12-28, found by a student who tried it).
    /// </summary>
    public static string BaseOf(string typed)
    {
        var address = typed.Trim().TrimEnd('/');
        foreach (var path in new[] { "/chat/completions", "/completions" })
            if (address.EndsWith(path, StringComparison.OrdinalIgnoreCase)) return address[..^path.Length].TrimEnd('/');
        return address;
    }

    public string Endpoint { get; }

    /// <summary>How long one request may wait for its whole answer.</summary>
    public TimeSpan ReplyCap { get; }

    /// <summary>Sampling temperature this instance sends (was a literal in the request body).</summary>
    public double Temperature { get; }
    public string Id => $"cloud:{_model}";
    public ModelRole Role => ModelRole.Reasoning;

    /// <summary>
    /// A configured provider is *usable*; whether the key and the URL are right is the job of a
    /// real request, not of a probe.
    ///
    /// This used to probe <c>GET /models</c> and cache the answer. Plenty of OpenAI-compatible
    /// endpoints do not serve that path (or need a <c>/v1</c> prefix), so a perfectly good
    /// configuration was declared unavailable and the router silently fell back to standby —
    /// which the user saw as "配置完反而说找不到模型". A wrong key now surfaces as the provider's
    /// own HTTP error on the first call, and the settings page's test button says so up front.
    /// </summary>
    public bool IsAvailable => true;

    public void ResetAvailability()
    {
        // kept for the callers that used to invalidate the probe cache
    }

    /// <summary>
    /// One real round trip, for the settings page's "test" button: it reports what actually
    /// happened (status, latency, or the endpoint's own error text) instead of a cached guess.
    /// </summary>
    public async Task<CloudTestResult> TestAsync(CancellationToken ct = default)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var reply = await CompleteAsync("你是连通性测试器。", "只回复两个字：可以。", ct)
                .ConfigureAwait(false);
            return new CloudTestResult(true, Clock(reply, clock.ElapsedMilliseconds), clock.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            return new CloudTestResult(false, PlainErrors.Say(ex), clock.ElapsedMilliseconds);
        }
    }

    private static string Clock(string reply, long ms) =>
        ms + " ms · " + (reply.Length > 60 ? reply[..60] + "…" : reply);

    public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
    {
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(ReplyCap);
        try
        {
            return await CompleteCoreAsync(system, user, cap.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && cap.IsCancellationRequested)
        {
            // the cap fired, not the caller: no answer in time (W2)
            throw new TimeoutException(PromptLanguage.L($"云端 {(int)ReplyCap.TotalSeconds} 秒没有回答（{Endpoint}）",
                $"The cloud gave no answer in {(int)ReplyCap.TotalSeconds} s ({Endpoint})",
                $"Awan tidak memberikan jawapan dalam {(int)ReplyCap.TotalSeconds} saat ({Endpoint})"));
        }
    }

    private async Task<string> CompleteCoreAsync(string system, string user, CancellationToken ct)
    {
        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(system)) messages.Add(new { role = "system", content = system });
        messages.Add(new { role = "user", content = user });

        var body = new { model = _model, messages, stream = false, temperature = Temperature };

        // Some endpoints expect the base URL to include /v1, others to exclude it. Instead of
        // making the user guess, try the plain path and, on a 404 only, the /v1 one.
        var (resp, raw) = await PostAsync("chat/completions", body, ct).ConfigureAwait(false);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            resp.Dispose();
            (resp, raw) = await PostAsync("v1/chat/completions", body, ct).ConfigureAwait(false);
        }

        using var _ = resp;
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException(
                PromptLanguage.L($"云端 HTTP {(int)resp.StatusCode}（{Endpoint}）：{(raw.Length > 200 ? raw[..200] : raw)}",
                    $"Cloud HTTP {(int)resp.StatusCode} ({Endpoint}): {(raw.Length > 200 ? raw[..200] : raw)}",
                    $"HTTP awan {(int)resp.StatusCode} ({Endpoint}): {(raw.Length > 200 ? raw[..200] : raw)}")
                + (resp.StatusCode == System.Net.HttpStatusCode.NotFound ? PromptLanguage.L("。接口地址或模型名称可能不对，地址一般填到 /v1 为止。",
                    ". The address or the model name may be wrong; an address usually ends at /v1.", ". Alamat atau nama model mungkin salah; alamat biasanya berakhir pada /v1.") : string.Empty));

        using var doc = JsonDocument.Parse(raw);
        if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
        {
            var first = choices[0];
            if (first.TryGetProperty("message", out var msg) && msg.TryGetProperty("content", out var content))
                return content.GetString() ?? "";
        }

        throw new InvalidOperationException(PromptLanguage.L("云端响应没有 choices[0].message.content",
            "The cloud reply has no choices[0].message.content"));
    }

    private async Task<(HttpResponseMessage Response, string Raw)> PostAsync(string path, object body,
        CancellationToken ct)
    {
        var response = await _http.PostAsJsonAsync(path, body, ct).ConfigureAwait(false);
        var raw = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        // design 39, Z2 (R8): some servers echo the key in an error; it never goes further than the request header
        if (_apiKey is not null) raw = raw.Replace(_apiKey, "***", StringComparison.Ordinal);
        return (response, raw);
    }

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
}
