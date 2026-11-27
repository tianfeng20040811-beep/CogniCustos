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

    /// <summary>Like <see cref="CompleteAsync"/>, but says which model answered and why the cloud did not.</summary>
    public async Task<ModelReply> CompleteWithSourceAsync(string system, string user, CancellationToken ct = default)
    {
        string reason;
        Exception? cloudFailure = null;

        if (_router.IsResting(Primary, out var until))
        {
            var seconds = Math.Max(1, (int)Math.Ceiling((until - _router.Clock()).TotalSeconds));
            reason = PromptLanguage.L(
                $"云端模型 {Primary.Id} 刚才连不上，{seconds} 秒内先不再尝试",
                $"the cloud model {Primary.Id} failed a moment ago and is not retried for {seconds} s");
        }
        else
        {
            try
            {
                var text = await Primary.CompleteAsync(system, user, ct).ConfigureAwait(false);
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
            catch (Exception ex)
            {
                cloudFailure = ex;
                _router.Rest(Primary);
                reason = PromptLanguage.L($"云端模型 {Primary.Id} 这次没有连上（" + Short(ex.Message) + "）",
                    $"the cloud model {Primary.Id} could not be reached this time (" + Short(ex.Message) + ")");
            }
        }

        Exception? localFailure = null;
        foreach (var local in Fallbacks)
        {
            try
            {
                var text = await local.CompleteAsync(system, user, ct).ConfigureAwait(false);
                return new ModelReply(text, local, reason);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                localFailure = ex;
            }
        }

        // nothing answered: say what was tried, in one message
        throw new InvalidOperationException(PromptLanguage.L(
            reason + "，本地模型也没有回答" + (localFailure is null ? "" : "（" + Short(localFailure.Message) + "）") + "。",
            reason + ", and the local model did not answer either" + (localFailure is null ? "" : " (" + Short(localFailure.Message) + ")") + "."),
            cloudFailure ?? localFailure);
    }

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
        CancellationToken ct = default) =>
        provider is FallbackModelProvider chain
            ? await chain.CompleteWithSourceAsync(system, user, ct).ConfigureAwait(false)
            : new ModelReply(await provider.CompleteAsync(system, user, ct).ConfigureAwait(false), provider, null);

    /// <summary>The line put in front of an answer the local model gave instead of the cloud one.</summary>
    public static string FallbackNote(ModelReply reply) => PromptLanguage.L(
        $"（{reply.FallbackReason}，这次由本地模型 {reply.ServedBy.Id} 回答。）",
        $"({reply.FallbackReason}; the local model {reply.ServedBy.Id} answered instead.)");
}
