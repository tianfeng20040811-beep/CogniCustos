using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>What the user decided about one outbound request the local check flagged.</summary>
public enum OutboundChoice
{
    /// <summary>Send nothing.</summary>
    Cancel,

    /// <summary>Send the text with every detected value replaced by a placeholder.</summary>
    SendRedacted,

    /// <summary>Send the text as it is: the user looked at it and agreed.</summary>
    SendOriginal,
}

/// <summary>
/// One place the local check found, as the user sees it: the kind (student_id, email, …), the
/// value, the placeholder that would replace it, and a short stretch of text around it before
/// and after redaction.
/// </summary>
public sealed record OutboundFinding(string Kind, string Value, string Placeholder, string Before, string After);

/// <summary>The question put to the user before flagged text leaves the device.</summary>
public sealed record OutboundQuestion(
    string Endpoint,
    IReadOnlyList<OutboundFinding> Findings,
    string Original,
    string Redacted);

/// <summary>
/// The only party that may release flagged text: the user, through the interface. The model
/// has no way to answer this (docs/PARTITION-MODEL.md §3.3: consent is not the model's).
/// </summary>
public interface IOutboundConsent
{
    Task<OutboundChoice> AskAsync(OutboundQuestion question, CancellationToken ct = default);
}

/// <summary>Thrown when a request was not sent. The message says why, in words a person can act on.</summary>
public sealed class OutboundRefusedException : Exception
{
    public OutboundRefusedException(string message, string decision) : base(message) => Decision = decision;

    /// <summary>The audit word: refused-by-user or refused-no-consent.</summary>
    public string Decision { get; }
}

/// <summary>
/// The one gate every request to a cloud model passes (plan task C2). The local rules look at
/// what is about to leave; clean text goes out at once; flagged text goes out only after the
/// user chose "send redacted" or "send as it is" (C3, C10). With nobody to ask, flagged text is
/// not sent. Every attempt — sent, redacted, refused — is written to the outbound audit.
///
/// A decision is remembered for <see cref="RememberFor"/> for exactly the same findings, so one
/// conversation turn that sends the same sentence several times (the tool loop resends the
/// question with each tool result) asks once, not once per round trip. Nothing is persisted.
/// </summary>
public sealed class OutboundGuard
{
    public static readonly TimeSpan RememberFor = TimeSpan.FromMinutes(10);

    private readonly IOutboundAudit _audit;
    private readonly Func<DateTimeOffset> _now;
    private readonly object _sync = new();
    private readonly Dictionary<string, (OutboundChoice Choice, DateTimeOffset At)> _remembered = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _oneQuestionAtATime = new(1, 1);

    public OutboundGuard(IOutboundAudit audit, Func<DateTimeOffset>? now = null)
    {
        _audit = audit;
        _now = now ?? (() => DateTimeOffset.Now);
    }

    /// <summary>Set by the interface. Null in a headless process: flagged text is then never sent.</summary>
    public IOutboundConsent? Consent { get; set; }

    /// <summary>Forget remembered decisions (tests, and a future "ask me again" button).</summary>
    public void Forget()
    {
        lock (_sync) _remembered.Clear();
    }

    /// <summary>
    /// Check, ask if needed, record, then call <paramref name="send"/> with the text that may go out.
    /// Throws <see cref="OutboundRefusedException"/> when nothing was sent.
    /// </summary>
    public async Task<string> SendAsync(string endpoint, string system, string user,
        Func<string, string, CancellationToken, Task<string>> send, CancellationToken ct = default)
    {
        system ??= string.Empty;
        user ??= string.Empty;

        var findings = Describe(system).Concat(Describe(user)).ToList();
        var hash = OutboundAudit.Hash(system + "\n" + user);
        var length = system.Length + user.Length;

        if (findings.Count == 0)
        {
            return await SendAndRecordAsync(endpoint, hash, length, flagged: false, "sent", [],
                () => send(system, user, ct)).ConfigureAwait(false);
        }

        var reasons = findings.Select(f => $"{f.Kind}: {Mask(f.Value)}").Distinct().ToList();
        var key = string.Join("|", findings.Select(f => f.Kind + ":" + f.Value).Distinct().OrderBy(k => k, StringComparer.Ordinal));

        var choice = Remembered(key);
        if (choice is null)
        {
            if (Consent is not { } consent)
            {
                Record(endpoint, hash, length, flagged: true, "refused-no-consent", reasons);
                throw new OutboundRefusedException(PromptLanguage.L(
                    "本地检查发现要发往云端的内容里有敏感信息（" + string.Join("、", reasons) + "），而这里没有人能确认，所以没有发送。",
                    "The local check found sensitive information in what was about to go to the cloud ("
                    + string.Join(", ", reasons) + "), and nobody is here to confirm, so nothing was sent."),
                    "refused-no-consent");
            }

            await _oneQuestionAtATime.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                // a request that waited behind another question may already be answered
                choice = Remembered(key);
                if (choice is null)
                {
                    var question = new OutboundQuestion(endpoint, Distinct(findings), Truncate(user, 4000),
                        Truncate(SensitiveContentChecker.RedactForSending(user), 4000));
                    choice = await consent.AskAsync(question, ct).ConfigureAwait(false);
                    if (choice != OutboundChoice.Cancel) Remember(key, choice.Value);
                }
            }
            finally
            {
                _oneQuestionAtATime.Release();
            }
        }

        switch (choice)
        {
            case OutboundChoice.SendRedacted:
                return await SendAndRecordAsync(endpoint, hash, length, flagged: true, "sent-redacted", reasons,
                    () => send(SensitiveContentChecker.RedactForSending(system),
                        SensitiveContentChecker.RedactForSending(user), ct)).ConfigureAwait(false);

            case OutboundChoice.SendOriginal:
                return await SendAndRecordAsync(endpoint, hash, length, flagged: true, "sent-after-consent", reasons,
                    () => send(system, user, ct)).ConfigureAwait(false);

            default:
                Record(endpoint, hash, length, flagged: true, "refused-by-user", reasons);
                throw new OutboundRefusedException(PromptLanguage.L(
                    "没有发送：你在发送前的确认里选择了取消。",
                    "Not sent: you cancelled it when asked before sending."),
                    "refused-by-user");
        }
    }

    /// <summary>
    /// Send, then record what happened. A call that fails (no network, the endpoint refused the
    /// connection, an HTTP error) is recorded as "send-failed" with what had been decided and why it
    /// failed — it used to be recorded as "sent" before the request was even made.
    /// </summary>
    private async Task<string> SendAndRecordAsync(string endpoint, string hash, int length, bool flagged,
        string decision, IReadOnlyList<string> reasons, Func<Task<string>> send)
    {
        string reply;
        // the cloud wait counts from here: the local check and any question are over (design 04, W3)
        ChatTurn.Current?.MarkSent();
        try
        {
            reply = await send().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            // it had left the device but no answer came: no reply in time, or the request was stopped (W6)
            var detail = reasons.Concat(["attempted: " + decision,
                "error: " + (ex is TimeoutException ? "no reply within the time limit" : "stopped before a reply")]).ToList();
            Record(endpoint, hash, length, flagged, "sent-no-reply", detail);
            throw;
        }
        catch (Exception ex)
        {
            var detail = reasons.Concat(["attempted: " + decision, "error: " + OneLine(ex.Message)]).ToList();
            Record(endpoint, hash, length, flagged, "send-failed", detail);
            throw;
        }
        finally
        {
            ChatTurn.Current?.MarkDone();
        }

        Record(endpoint, hash, length, flagged, decision, reasons);
        return reply;
    }

    // ---------- findings ----------

    /// <summary>Each detected value with a short stretch of text around it, before and after redaction.</summary>
    private static IEnumerable<OutboundFinding> Describe(string text)
    {
        foreach (var span in SensitiveContentChecker.Find(text))
        {
            var from = Math.Max(0, span.Start - 24);
            var to = Math.Min(text.Length, span.Start + span.Length + 24);
            var head = (from > 0 ? "…" : string.Empty) + text[from..span.Start];
            var tail = text[(span.Start + span.Length)..to] + (to < text.Length ? "…" : string.Empty);
            var placeholder = SensitiveContentChecker.Placeholder(span.Kind);
            yield return new OutboundFinding(span.Kind, span.Value, placeholder,
                OneLine(head + span.Value + tail), OneLine(head + placeholder + tail));
        }
    }

    private static IReadOnlyList<OutboundFinding> Distinct(IEnumerable<OutboundFinding> findings) =>
        findings.GroupBy(f => f.Kind + "\u0001" + f.Value).Select(g => g.First()).ToList();

    private OutboundChoice? Remembered(string key)
    {
        lock (_sync)
        {
            if (!_remembered.TryGetValue(key, out var entry)) return null;
            if (_now() - entry.At <= RememberFor) return entry.Choice;
            _remembered.Remove(key);
            return null;
        }
    }

    private void Remember(string key, OutboundChoice choice)
    {
        lock (_sync) _remembered[key] = (choice, _now());
    }

    private void Record(string endpoint, string hash, int length, bool flagged, string decision, IReadOnlyList<string> reasons) =>
        _audit.Record(new OutboundRecord(_now(), endpoint, hash, length, flagged, decision, reasons));

    /// <summary>The audit never holds the value itself: the last two characters at most.</summary>
    private static string Mask(string value) =>
        value.Length <= 4 ? new string('*', value.Length) : new string('*', Math.Min(8, value.Length - 2)) + value[^2..];

    private static string OneLine(string text) =>
        string.Join(' ', text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max] + "…";
}

/// <summary>
/// A cloud model as the rest of the application sees it: the same id, role and availability,
/// but every completion goes through the <see cref="OutboundGuard"/> first. The settings page's
/// primary model is registered in this form, so chat, the point-read window and the review
/// sheet cannot reach the cloud around the check (plan C2: the 11-27 test sent a student id
/// straight through).
/// </summary>
public sealed class GuardedModelProvider : ICloudModelProvider
{
    private readonly IModelProvider _inner;
    private readonly OutboundGuard _guard;

    public GuardedModelProvider(IModelProvider inner, OutboundGuard guard)
    {
        _inner = inner;
        _guard = guard;
    }

    public IModelProvider Inner => _inner;

    public string Id => _inner.Id;

    public ModelRole Role => _inner.Role;

    public bool IsAvailable => _inner.IsAvailable;

    public string Endpoint => _inner is ICloudModelProvider cloud ? cloud.Endpoint : _inner.Id;

    public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) =>
        _guard.SendAsync(Endpoint, system, user, (s, u, token) => _inner.CompleteAsync(s, u, token), ct);

    /// <summary>
    /// Embedding text leaves the device too. There is no one to show it to in the middle of an
    /// index run, so flagged text is not embedded remotely at all.
    /// </summary>
    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        if (SensitiveContentChecker.Find(text ?? string.Empty).Count > 0)
            throw new OutboundRefusedException(PromptLanguage.L(
                "这段文字含有敏感信息，不送到云端做向量。", "This text holds sensitive information and is not sent to the cloud for embedding."),
                "refused-no-consent");
        return _inner.EmbedAsync(text ?? string.Empty, ct);
    }
}
