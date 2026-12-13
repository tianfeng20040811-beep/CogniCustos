using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>A completion and who produced it; <see cref="FallbackReason"/> is set when the cloud was not used.</summary>
public sealed record ModelReply(string Text, IModelProvider ServedBy, string? FallbackReason)
{
    public bool FellBack => FallbackReason is not null;
}

/// <summary>
/// The cloud model first, the local model when the cloud cannot be reached (plan F4, defect 11:
/// "配了云端模型后断网，仍由本地模型回答，并有提示").
///
/// Whether the cloud is reachable is learned from a real call, not from a probe: the HTTP
/// adapter deliberately reports itself available because many endpoints do not serve a probe
/// path. After a failed call the cloud is skipped for <see cref="ModelRouter.CloudRetryAfter"/>,
/// so an offline machine does not wait for a timeout on every question.
///
/// Two things never fall back: the user's own "don't send" in the confirmation dialog (that is a
/// decision, not a failure) and a cancelled request.
/// </summary>
public sealed class FallbackModelProvider : IModelProvider
{
    private readonly ModelRouter _router;

    public FallbackModelProvider(IModelProvider primary, IReadOnlyList<IModelProvider> fallbacks, ModelRouter router)
    {
        Primary = primary;
        Fallbacks = fallbacks;
        _router = router;
    }

    public IModelProvider Primary { get; }

    /// <summary>Local models, in registration order.</summary>
    public IReadOnlyList<IModelProvider> Fallbacks { get; }

    public string Id => Primary.Id;

    public ModelRole Role => Primary.Role;

    public bool IsAvailable => true;

    public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) =>
        (await CompleteWithSourceAsync(system, user, ct).ConfigureAwait(false)).Text;

    /// <summary>The first model is a cloud one: the chain is a cloud call (the private notes stay out of its prompt).</summary>
    public bool CloudFirst => Primary is ICloudModelProvider;

    /// <summary>Like <see cref="CompleteAsync"/>, but says which model answered and why the first did not.</summary>
    public async Task<ModelReply> CompleteWithSourceAsync(string system, string user, CancellationToken ct = default)
    {
        string reason;
        Exception? firstFailure = null;
        var turn = ChatTurn.Current;
        var cloud = Primary is ICloudModelProvider;

        if (_router.IsResting(Primary, out var until))
        {
            var seconds = Math.Max(1, (int)Math.Ceiling((until - _router.Clock()).TotalSeconds));
            reason = cloud
                ? PromptLanguage.A($"云端模型 {Primary.Id} 刚才连不上，{seconds} 秒内先不再尝试",
                    $"the cloud model {Primary.Id} failed a moment ago and is not retried for {seconds} seconds")
                : PromptLanguage.A($"本机模型 {Primary.Id} 刚才没有回答，{seconds} 秒内先不再尝试",
                    $"the local model {Primary.Id} failed a moment ago and is not retried for {seconds} seconds");
        }
        else if (cloud && turn?.LocalRequested == true)
        {
            // the student chose the local model for this question (design 04, W5)
            reason = PromptLanguage.A("你选了改用本机模型回答这个问题（问题已经发给过云端）",
                "you chose to have the local model answer this question (it had already been sent to the cloud)");
        }
        else
        {
            using var link = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (cloud) turn?.BeginCloud(link, Primary.Id, Fallbacks.FirstOrDefault()?.Id);
            var started = DateTimeOffset.Now;
            try
            {
                var text = await Primary.CompleteAsync(system, user, cloud ? link.Token : ct).ConfigureAwait(false);
                _router.Evidence.Record(Primary.Id, new ModelEvidence(true, "answered", DateTimeOffset.Now, Elapsed(started), ""));
                return new ModelReply(text, Primary, null);
            }
            catch (OutboundRefusedException)
            {
                // the user said "don't send": answering anyway, even locally, would overrule them
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException) when (cloud && turn?.LocalRequested == true)
            {
                // not a failure of the cloud: no rest (W5)
                reason = PromptLanguage.A("你选了改用本机模型回答这个问题（问题已经发给过云端）",
                    "you chose to have the local model answer this question (it had already been sent to the cloud)");
            }
            catch (Exception ex)
            {
                firstFailure = ex;
                _router.Rest(Primary);
                _router.Evidence.Record(Primary.Id, new ModelEvidence(false, "answered", DateTimeOffset.Now, Elapsed(started), Short(ex.Message)));
                reason = cloud
                    ? ex is TimeoutException
                        ? PromptLanguage.A($"云端模型 {Primary.Id} 45 秒没有回答", $"the cloud model {Primary.Id} gave no answer in 45 seconds")
                        : PromptLanguage.A($"云端模型 {Primary.Id} 这次没有连上（" + Short(ex.Message) + "）",
                            $"the cloud model {Primary.Id} could not be reached this time (" + Short(ex.Message) + ")")
                    : PromptLanguage.A($"本机模型 {Primary.Id} 这次没有回答（" + Short(ex.Message) + "）",
                        $"the local model {Primary.Id} did not answer this time (" + Short(ex.Message) + ")");
            }
            finally
            {
                if (cloud) turn?.EndCloud();
            }
        }

        Exception? localFailure = null;
        foreach (var local in Fallbacks)
        {
            if (_router.IsResting(local, out _)) continue;
            var started = DateTimeOffset.Now;
            try
            {
                var text = await local.CompleteAsync(system, user, ct).ConfigureAwait(false);
                _router.Evidence.Record(local.Id, new ModelEvidence(true, "answered", DateTimeOffset.Now, Elapsed(started), ""));
                return new ModelReply(text, local, reason);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                localFailure = ex;
                // a local model that fails rests too, so the next question goes to the one after it (B2)
                _router.Rest(local);
                _router.Evidence.Record(local.Id, new ModelEvidence(false, "answered", DateTimeOffset.Now, Elapsed(started), Short(ex.Message)));
            }
        }

        // nothing answered: say what was tried, in one message
        throw new InvalidOperationException(PromptLanguage.L(
            reason + "，本地模型也没有回答" + (localFailure is null ? "" : "（" + Short(localFailure.Message) + "）") + "。",
            reason + ", and the local model did not answer either" + (localFailure is null ? "" : " (" + Short(localFailure.Message) + ")") + "."),
            firstFailure ?? localFailure);
    }

    private static long Elapsed(DateTimeOffset started) => (long)(DateTimeOffset.Now - started).TotalMilliseconds;

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        if (!_router.IsResting(Primary, out _))
        {
            try
            {
                return await Primary.EmbedAsync(text, ct).ConfigureAwait(false);
            }
            catch (OutboundRefusedException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                _router.Rest(Primary);
            }
        }

        foreach (var local in Fallbacks)
        {
            try
            {
                return await local.EmbedAsync(text, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // try the next one
            }
        }

        return [];
    }

    private static string Short(string message)
    {
        var line = (message ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        return line.Length <= 80 ? line : line[..80] + "…";
    }
}

/// <summary>Calls a model and keeps the "who answered" information when there is any.</summary>
public static class ModelCalls
{
    public static async Task<ModelReply> CompleteAsync(IModelProvider provider, string system, string user,
        CancellationToken ct = default, ModelRouter? router = null)
    {
        if (provider is FallbackModelProvider chain) return await chain.CompleteWithSourceAsync(system, user, ct).ConfigureAwait(false);
        var started = DateTimeOffset.Now;
        try
        {
            string text;
            try
            {
                text = await provider.CompleteAsync(system, user, ct).ConfigureAwait(false);
            }
            catch (PromptTooLongException tooLong) when (Shorter(user, tooLong) is { } shorter)
            {
                // design 04, G13: the built-in model's window is small; the request part is cut once to fit and asked again
                text = await provider.CompleteAsync(system, shorter, ct).ConfigureAwait(false);
            }
            if (provider is not StandbyModelProvider)
                router?.Evidence.Record(provider.Id, new ModelEvidence(true, "answered", DateTimeOffset.Now, (long)(DateTimeOffset.Now - started).TotalMilliseconds, ""));
            return new ModelReply(text, provider, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutboundRefusedException)
        {
            router?.Evidence.Record(provider.Id, new ModelEvidence(false, "answered", DateTimeOffset.Now, (long)(DateTimeOffset.Now - started).TotalMilliseconds, ex.Message));
            throw;
        }
    }

    /// <summary>
    /// Design 04, G13: the request part shortened so the prompt fits: the share the window allows, with a margin; the start
    /// kept (it holds the context) and the last 400 characters (they hold the question). Null when nothing useful is left.
    /// </summary>
    public static string? Shorter(string user, PromptTooLongException tooLong)
    {
        if (tooLong.Tokens <= 0 || tooLong.Limit <= 0 || tooLong.Tokens <= tooLong.Limit) return null;
        var keep = (int)(user.Length * (double)tooLong.Limit / tooLong.Tokens * 0.8);
        if (keep < 200 || keep >= user.Length) return null;
        const int Tail = 400;
        var note = PromptLanguage.L("\n…（太长，中间省略了一部分）…\n", "\n…(too long; part of the middle was left out)…\n");
        return keep <= Tail + 50 ? user[^keep..] : user[..(keep - Tail)] + note + user[^Tail..];
    }

    /// <summary>The line put in front of an answer the local model gave instead of the cloud one.</summary>
    public static string FallbackNote(ModelReply reply) => PromptLanguage.A(
        $"（{reply.FallbackReason}，这次由本机模型 {reply.ServedBy.Id} 回答。）",
        $"({reply.FallbackReason}; the local model {reply.ServedBy.Id} answered instead.)");
}

/// <summary>One thing a model did that tells whether it works: a test the student asked for, or a real answer.</summary>
/// <param name="Kind">"tested" or "answered".</param>
public sealed record ModelEvidence(bool Ok, string Kind, DateTimeOffset At, long ElapsedMs, string Detail);

/// <summary>The newest evidence per model, in memory only: a restart starts without any (design 04, T1, M7).</summary>
public sealed class ModelEvidenceLog
{
    private readonly Dictionary<string, ModelEvidence> _latest = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    public void Record(string providerId, ModelEvidence evidence)
    {
        lock (_sync) _latest[providerId] = evidence;
    }

    public ModelEvidence? Latest(string providerId)
    {
        lock (_sync) return _latest.TryGetValue(providerId, out var e) ? e : null;
    }

    public void Forget(string providerId)
    {
        lock (_sync) _latest.Remove(providerId);
    }
}
