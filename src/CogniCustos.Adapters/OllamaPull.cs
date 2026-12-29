using System.Text;
using System.Text.Json;

namespace CogniCustos.Adapters;

/// <summary>
/// Design 04, G14: <c>POST /api/pull</c> with <c>stream: true</c>. Each line may carry <c>completed</c> and <c>total</c>
/// (reported as progress); only a line with <c>"status":"success"</c> counts as done. An <c>error</c> line fails it.
/// </summary>
public static class OllamaPull
{
    public static async Task<(bool Ok, string Message)> PullAsync(string baseUrl, string model, IProgress<double>? progress,
        CancellationToken ct, HttpMessageHandler? handler = null)
    {
        using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = Timeout.InfiniteTimeSpan; // a 2 GB pull takes minutes; cancel is the student's button
        var body = JsonSerializer.Serialize(new { model, stream = true });
        using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + "/api/pull")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        CogniCustos.Core.NetworkContacts.Touch(CogniCustos.Core.NetworkContacts.Download); // design 45, 1-7 C: Ollama fetches the model; the time is ours to show
        // the file comes to Ollama, not through here: its size is not counted
        var first = model.Split('/')[0];
        using var connection = CogniCustos.Core.ConnectionLog.Begin(CogniCustos.Core.NetworkContacts.Download,
            model.Contains('/') && first.Contains('.') ? first.Split(':')[0] : "registry.ollama.ai");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return (false, $"Ollama: HTTP {(int)response.StatusCode}");
        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (Read(line) is not { } step) continue;
            if (step.Error is { } error) return (false, "Ollama: " + error);
            if (step.Fraction is { } fraction) progress?.Report(fraction);
            if (step.Success) { connection?.End(true, counted: false); progress?.Report(1); return (true, string.Empty); }
        }

        return (false, "Ollama: the pull ended without success");
    }

    /// <summary>One line of the stream: an error, a fraction (completed / total), or success.</summary>
    public static (string? Error, double? Fraction, bool Success)? Read(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var e)) return (e.GetString() ?? "error", null, false);
            var status = root.TryGetProperty("status", out var s) ? s.GetString() : null;
            double? fraction = null;
            if (root.TryGetProperty("total", out var t) && t.TryGetInt64(out var total) && total > 0
                && root.TryGetProperty("completed", out var c) && c.TryGetInt64(out var done))
                fraction = Math.Clamp(done / (double)total, 0, 1);
            return (null, fraction, string.Equals(status, "success", StringComparison.Ordinal));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
