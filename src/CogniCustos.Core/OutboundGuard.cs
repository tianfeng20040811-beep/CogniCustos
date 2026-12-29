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
    string Redacted)
{
    /// <summary>Who raised it (design 05, 5.4): the rules, the local model, or nobody could check.</summary>
    public OutboundQuestionKind Kind { get; init; } = OutboundQuestionKind.RulesFlagged;
    public string? Category { get; init; }
    public string? ModelId { get; init; }
    /// <summary>For Unscreened: timeout, missing, error or long.</summary>
    public string? Why { get; init; }
    /// <summary>What the student typed, at most 400 characters.</summary>
    public string? Focus { get; init; }
    public int Seconds { get; init; }
    public int FocusLength { get; init; }
    public int CheckedChars { get; init; }
}

public enum OutboundQuestionKind { RulesFlagged, ModelFlagged, Unscreened }

public enum ScreenKind { Skipped, Clean, Flagged, TimedOut, NoLocalModel, Failed, TooLong }

public sealed record ScreenOutcome(ScreenKind Kind, string? Category, string? ModelId, int Milliseconds, int CheckedChars);

/// <summary>
/// What the student typed in this request (design 05, K2), carried like <see cref="ChatTurn"/>: entered where
/// the typing arrives, read by the gate, restored when disposed. Only this text is shown to the local model.
/// </summary>
public sealed class OutboundFocus : IDisposable
{
    private static readonly AsyncLocal<OutboundFocus?> Slot = new();
    private readonly OutboundFocus? _outer;

    private OutboundFocus(string text, OutboundFocus? outer)
    {
        Text = text;
        _outer = outer;
    }

    public static OutboundFocus? Current => Slot.Value;

    public static OutboundFocus Enter(string? typedText)
    {
        var focus = new OutboundFocus(string.IsNullOrWhiteSpace(typedText) ? string.Empty : typedText.Trim(), Slot.Value);
        Slot.Value = focus;
        return focus;
    }

    public string Text { get; }

    /// <summary>The gate really handed a request carrying this text to the cloud.</summary>
    public bool Sent { get; internal set; }

    /// <summary>rules, rules-flagged, model-flagged, unscreened or model-clean (the heaviest of the turn).</summary>
    public string? Check { get; internal set; }
    public int? CheckMs { get; internal set; }

    private static readonly string[] Weight = ["rules", "model-clean", "unscreened", "model-flagged", "rules-flagged"];

    internal void Mark(string check, int? ms)
    {
        Sent = true;
        if (Check is null || Array.IndexOf(Weight, check) >= Array.IndexOf(Weight, Check))
        {
            Check = check;
            CheckMs = ms;
        }
        if (_outer is not null && _outer.Text == Text) _outer.Mark(check, ms);
    }

    public void Dispose()
    {
        if (ReferenceEquals(Slot.Value, this)) Slot.Value = _outer;
    }
}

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

    /// <summary>Whether the local model looks at what the student typed (K9); null or false: rules only.</summary>
    public Func<bool>? ModelCheckOn { get; set; }

    /// <summary>The local model's look (wired to <see cref="SensitiveContentChecker.ScreenAsync"/>).</summary>
    public Func<string, CancellationToken, Task<ScreenOutcome>>? Screen { get; set; }

    private readonly Dictionary<string, (ScreenOutcome Outcome, DateTimeOffset At)> _screened = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _oneScreenAtATime = new(1, 1);

    /// <summary>One look per text in ten minutes (K7): the tool loop resends the same words several times.</summary>
    private async Task<ScreenOutcome> ScreenOnceAsync(string text, CancellationToken ct)
    {
        var key = OutboundAudit.Hash(text);
        lock (_sync)
        {
            if (_screened.TryGetValue(key, out var seen) && _now() - seen.At <= RememberFor) return seen.Outcome;
        }

        await _oneScreenAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_sync)
            {
                if (_screened.TryGetValue(key, out var seen) && _now() - seen.At <= RememberFor) return seen.Outcome;
            }
            var outcome = await Screen!(text, ct).ConfigureAwait(false);
            lock (_sync) _screened[key] = (outcome, _now());
            return outcome;
        }
        finally
        {
            _oneScreenAtATime.Release();
        }
    }

    private static string WhyOf(ScreenKind kind) => kind switch
    {
        ScreenKind.TimedOut => "timeout",
        ScreenKind.NoLocalModel => "missing",
        ScreenKind.TooLong => "long",
        _ => "error",
    };

    private static string CheckOf(ScreenKind kind) => kind switch
    {
        ScreenKind.TimedOut => "model-timeout",
        ScreenKind.NoLocalModel => "model-missing",
        ScreenKind.TooLong => "model-partial",
        _ => "model-error",
    };

    /// <summary>Six categories in words, for the refusal sentences (the interface has its own).</summary>
    public static string CategoryName(string? category) => category switch
    {
        "password" => PromptLanguage.L("密码、口令或验证码", "a password, passphrase or code"),
        "id_number" => PromptLanguage.L("证件号码或学号", "an ID or student number"),
        "contact" => PromptLanguage.L("电话、邮箱或住址", "a phone number, email or home address"),
        "bank" => PromptLanguage.L("银行卡号或账户", "a bank card or account number"),
        "health" => PromptLanguage.L("健康信息", "health information"),
        _ => PromptLanguage.L("其他个人敏感内容", "other personal information"),
    };

    /// <summary>K1, K6–K8: the rules found nothing; the local model looks at what the student typed, if that applies.</summary>
    private async Task<string> SendCleanAsync(string endpoint, string hash, int length, string system, string user,
        Func<string, string, CancellationToken, Task<string>> send, CancellationToken ct)
    {
        var focus = OutboundFocus.Current;
        if (focus is null || focus.Text.Length == 0 || ModelCheckOn?.Invoke() != true || Screen is null)
            return await SendAndRecordAsync(endpoint, hash, length, flagged: false, "sent", [],
                () => send(system, user, ct), "rules", null).ConfigureAwait(false);

        var outcome = await ScreenOnceAsync(focus.Text, ct).ConfigureAwait(false);
        if (outcome.Kind == ScreenKind.Clean)
            return await SendAndRecordAsync(endpoint, hash, length, flagged: false, "sent", [],
                () => send(system, user, ct), "model-clean", outcome.Milliseconds).ConfigureAwait(false);

        var flagged = outcome.Kind == ScreenKind.Flagged;
        var check = flagged ? "model-flagged" : CheckOf(outcome.Kind);
        var reasons = flagged ? new List<string> { "local-model: " + (outcome.Category ?? "other") } : [];
        var key = flagged ? $"model:{outcome.Category}:{OutboundAudit.Hash(focus.Text)}" : "unscreened:" + WhyOf(outcome.Kind);

        var choice = Remembered(key);
        if (choice is null)
        {
            if (Consent is not { } consent)
            {
                Record(endpoint, hash, length, flagged, "refused-no-consent", reasons, check, outcome.Milliseconds);
                var reason = outcome.Kind switch
                {
                    ScreenKind.TimedOut => PromptLanguage.L("超时", "it timed out"),
                    ScreenKind.NoLocalModel => PromptLanguage.L("没有能用的本机模型", "no local model could be used"),
                    ScreenKind.TooLong => PromptLanguage.L("内容太长，只看了开头", "the text is long and only its start was checked"),
                    _ => PromptLanguage.L("模型没有给出结论", "the model gave no verdict"),
                };
                throw new OutboundRefusedException(flagged
                    ? PromptLanguage.L($"本机模型认为要发往云端的这段话可能含有{CategoryName(outcome.Category)}，而这里没有人能确认，所以没有发送。",
                        $"The local model thinks what was about to go to the cloud may contain {CategoryName(outcome.Category)}, and nobody is here to confirm, so nothing was sent.",
                        $"Menurut model tempatan, kandungan yang hendak dihantar ke awan mungkin mengandungi {CategoryName(outcome.Category)}, dan tiada sesiapa di sini untuk mengesahkannya, jadi tiada apa-apa dihantar.")
                    : PromptLanguage.L($"发云端前的本机模型检查这次没做成（{reason}），而这里没有人能确认，所以没有发送。",
                        $"The local-model check before the cloud could not run this time ({reason}), and nobody is here to confirm, so nothing was sent.",
                        $"Semakan model tempatan sebelum penghantaran ke awan tidak dapat dijalankan kali ini ({reason}), dan tiada sesiapa di sini untuk mengesahkannya, jadi tiada apa-apa dihantar."),
                    "refused-no-consent");
            }

            await _oneQuestionAtATime.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                choice = Remembered(key);
                if (choice is null)
                {
                    var shown = focus.Text.Length <= SensitiveContentChecker.ScreenChars ? focus.Text : focus.Text[..SensitiveContentChecker.ScreenChars];
                    var question = new OutboundQuestion(endpoint, [], Truncate(user, 4000), Truncate(user, 4000))
                    {
                        Kind = flagged ? OutboundQuestionKind.ModelFlagged : OutboundQuestionKind.Unscreened,
                        Category = outcome.Category,
                        ModelId = outcome.ModelId,
                        Why = flagged ? null : WhyOf(outcome.Kind),
                        Focus = shown,
                        Seconds = (int)Math.Round(outcome.Milliseconds / 1000.0),
                        FocusLength = focus.Text.Length,
                        CheckedChars = outcome.CheckedChars,
                    };
                    choice = await consent.AskAsync(question, ct).ConfigureAwait(false);
                    if (choice == OutboundChoice.SendRedacted) choice = OutboundChoice.SendOriginal; // there is no redacted version here
                    if (choice != OutboundChoice.Cancel) Remember(key, choice.Value);
                }
            }
            finally
            {
                _oneQuestionAtATime.Release();
            }
        }

        if (choice == OutboundChoice.Cancel)
        {
            Record(endpoint, hash, length, flagged, "refused-by-user", reasons, check, outcome.Milliseconds);
            throw new OutboundRefusedException(PromptLanguage.L(
                "没有发送：你在发送前的确认里选择了不发送。",
                "Not sent: you chose not to send it when asked before sending."), "refused-by-user");
        }

        return await SendAndRecordAsync(endpoint, hash, length, flagged, flagged ? "sent-after-consent" : "sent-unscreened", reasons,
            () => send(system, user, ct), check, outcome.Milliseconds, flagged ? "model-flagged" : "unscreened").ConfigureAwait(false);
    }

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

        // design 26, R23: web addresses are masked before anything else, so what is hashed, checked, shown in a question and
        // sent is the masked text (a meeting address keeps only its host; another loses what follows ? or #). R24: each host
        // masked is one "link: host" reason in the record, never its path or query.
        var (maskedSystem, systemHosts) = MeetingLinks.MaskForCloud(system);
        var (maskedUser, userHosts) = MeetingLinks.MaskForCloud(user);
        (system, user) = (maskedSystem, maskedUser);
        MaskedLinks.Value = systemHosts.Concat(userHosts).Distinct(StringComparer.OrdinalIgnoreCase).Select(h => "link: " + h).ToList();

        var findings = Describe(system).Concat(Describe(user)).ToList();
        var hash = OutboundAudit.Hash(system + "\n" + user);
        var length = system.Length + user.Length;

        if (findings.Count == 0)
            return await SendCleanAsync(endpoint, hash, length, system, user, send, ct).ConfigureAwait(false);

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
                    + string.Join(", ", reasons) + "), and nobody is here to confirm, so nothing was sent.",
                    "Semakan tempatan menemui maklumat sensitif dalam kandungan yang hendak dihantar ke awan (" + string.Join(", ", reasons) + "), dan tiada sesiapa di sini untuk mengesahkannya, jadi tiada apa-apa dihantar."),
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
                        SensitiveContentChecker.RedactForSending(user), ct), "rules", null, "rules-flagged").ConfigureAwait(false);

            case OutboundChoice.SendOriginal:
                return await SendAndRecordAsync(endpoint, hash, length, flagged: true, "sent-after-consent", reasons,
                    () => send(system, user, ct), "rules", null, "rules-flagged").ConfigureAwait(false);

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
        string decision, IReadOnlyList<string> reasons, Func<Task<string>> send, string? check = null, int? checkMs = null,
        string? turnCheck = null)
    {
        string reply;
        // the turn knows it went to the cloud, and how it was checked (design 05, K11, L1)
        OutboundFocus.Current?.Mark(turnCheck ?? check ?? "rules", checkMs);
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
            Record(endpoint, hash, length, flagged, "sent-no-reply", detail, check, checkMs);
            throw;
        }
        catch (Exception ex)
        {
            var detail = reasons.Concat(["attempted: " + decision, "error: " + OneLine(ex.Message)]).ToList();
            Record(endpoint, hash, length, flagged, "send-failed", detail, check, checkMs);
            throw;
        }
        finally
        {
            ChatTurn.Current?.MarkDone();
        }

        Record(endpoint, hash, length, flagged, decision, reasons, check, checkMs);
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

    private void Record(string endpoint, string hash, int length, bool flagged, string decision, IReadOnlyList<string> reasons,
        string? check = null, int? checkMs = null) =>
        _audit.Record(new OutboundRecord(_now(), endpoint, hash, length, flagged, decision,
            MaskedLinks.Value is { Count: > 0 } links ? [.. reasons, .. links] : reasons, check, checkMs));

    /// <summary>
    /// Design 26, R24: the "link: host" reasons of the send in progress. Several sends may be in flight at once, so this
    /// follows each send's own flow (set at the start of <see cref="SendAsync"/>) instead of living in a field.
    /// </summary>
    private static readonly AsyncLocal<IReadOnlyList<string>?> MaskedLinks = new();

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

    /// <summary>Design 45, 1-4 (R5): what the student agreed to send went to the account before; another account asks again.</summary>
    public void ForgetDecisions() => _guard.Forget();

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
        // design 26, R23: addresses are masked before the check, and only the masked text leaves
        text = MeetingLinks.MaskForCloud(text).Text;
        if (SensitiveContentChecker.Find(text).Count > 0)
            throw new OutboundRefusedException(PromptLanguage.L(
                "这段文字含有敏感信息，不送到云端做向量。", "This text holds sensitive information and is not sent to the cloud for embedding."),
                "refused-no-consent");
        return _inner.EmbedAsync(text, ct);
    }
}
