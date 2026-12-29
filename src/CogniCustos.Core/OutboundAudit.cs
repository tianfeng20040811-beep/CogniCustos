using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Append-only record of every attempt to send text off the device, including the
/// ones the gate refused. The proposal requires exactly this ("every request,
/// including refused ones, recorded in an audit log").
/// </summary>
public sealed class OutboundAudit : IOutboundAudit
{
    private readonly string _path;
    private readonly object _sync = new();

    public OutboundAudit(string path)
    {
        _path = path;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }

    public void Record(OutboundRecord record)
    {
        var line = JsonSerializer.Serialize(record);
        lock (_sync)
        {
            File.AppendAllText(_path, line + "\n", Encoding.UTF8);
        }
    }

    public IReadOnlyList<OutboundRecord> Recent(int count = 20)
    {
        try
        {
            if (!File.Exists(_path)) return Array.Empty<OutboundRecord>();
            var lines = File.ReadAllLines(_path);
            var result = new List<OutboundRecord>();
            foreach (var line in lines.AsEnumerable().Reverse().Take(count).Reverse())
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var r = JsonSerializer.Deserialize<OutboundRecord>(line);
                    if (r is not null) result.Add(r);
                }
                catch { /* skip a malformed line rather than failing the whole log */ }
            }
            return result;
        }
        catch
        {
            return Array.Empty<OutboundRecord>();
        }
    }

    public static string Hash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes)[..16].ToLowerInvariant();
    }
}

/// <summary>Outcome of one attempt to use a cloud model.</summary>
public sealed record CloudSendResult(
    bool Sent,
    string Reply,
    SensitiveCheckResult Check,
    string? Refusal);

/// <summary>
/// The model's own way to ask the cloud (the cloud.ask tool). It goes through the same
/// <see cref="OutboundGuard"/> as every other cloud call: flagged text is sent only when the
/// user agrees in the confirmation dialog. The model can no longer release it itself — the
/// old allowFlagged argument was the model's to set (plan C3).
/// </summary>
public sealed class CloudGateway
{
    private readonly ICloudModelProvider _provider;
    private readonly ISensitiveContentChecker _checker;
    private readonly OutboundGuard _guard;

    public CloudGateway(ICloudModelProvider provider, ISensitiveContentChecker checker, OutboundGuard guard)
    {
        _provider = provider;
        _checker = checker;
        _guard = guard;
    }

    public string Endpoint => _provider.Endpoint;
    public bool IsAvailable => _provider.IsAvailable;

    public async Task<CloudSendResult> SendAsync(string system, string text, CancellationToken ct = default)
    {
        // the rules only: the local model's look happens once, in the gate, on what the student typed
        var check = SensitiveContentChecker.CheckRules(system + "\n" + text);
        // /cloud and cloud.ask: this text is what goes out as typed; it covers an outer turn and restores it after
        using var focus = OutboundFocus.Enter(text);

        try
        {
            var reply = await _guard.SendAsync(_provider.Endpoint, system, text,
                (s, u, token) => _provider.CompleteAsync(s, u, token), ct).ConfigureAwait(false);
            return new CloudSendResult(true, reply, check, null);
        }
        catch (OutboundRefusedException ex)
        {
            var refusal = ex.Message;
            if (check.Flagged)
            {
                refusal += "\n" + string.Join("\n", check.Reasons.Select(r => "  - " + r))
                         + PromptLanguage.L("\n\n打码预览：\n", "\n\nMasked preview:\n") + check.RedactedPreview;
            }

            return new CloudSendResult(false, "", check, refusal);
        }
        catch (Exception ex)
        {
            return new CloudSendResult(false, "", check, PromptLanguage.L("云端模型这次出错了：", "The cloud model failed this time: ") + PlainErrors.Say(ex));
        }
    }
}
