using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// The roles table, the "answer locally" switch and the answer stamp for the interface (design 04, 6.3): translation only;
/// the probes, tests and states are worked out in Core's ModelRoleService.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    public async Task<IReadOnlyList<ModelRoleRow>> ModelRolesAsync(bool probe = true)
    {
        var rows = await _rt.ModelRoles.SnapshotAsync(probe).ConfigureAwait(false);
        return rows.Select(Row).ToList();
    }

    public async Task<string?> SetModelChoiceAsync(string role, string key)
    {
        var (ok, message) = await _rt.ModelRoles.ChooseAsync(RoleOf(role), key).ConfigureAwait(false);
        return ok ? null : message;
    }

    public string? SetCloudEnabled(bool enabled)
    {
        var (ok, message) = _rt.ModelRoles.SetCloudEnabled(enabled);
        return ok ? null : message;
    }

    public async Task<ModelTestResult> TestModelRoleAsync(string role, bool cloudLine, CancellationToken ct = default)
    {
        var result = await _rt.ModelRoles.TestAsync(RoleOf(role), cloudLine, ct).ConfigureAwait(false);
        return new ModelTestResult(result.Ok, result.ElapsedMs, result.Message);
    }

    public async Task<string?> InstallRoleModelAsync(string role, string key, IProgress<double> progress, CancellationToken ct = default)
    {
        var (ok, message) = await _rt.ModelRoles.InstallAsync(RoleOf(role), key, progress, ct).ConfigureAwait(false);
        return ok ? null : message;
    }

    public string OllamaAddress() => _rt.LocalModels.OllamaBaseUrl;

    /// <summary>One question with its cloud wait reported and 「改用本机模型回答」 wired to this question's turn (W4, W5).</summary>
    public async Task<AssistantReply?> AskReplyAsync(string instruction, AskProgress progress)
    {
        var turn = new ChatTurn();
        progress.SwitchToLocal = turn.AnswerLocally;
        turn.CloudCallChanged += call => progress.OnCloudWait?.Invoke(call is null
            ? null
            : new CloudWait(call.ModelId.StartsWith("cloud:", StringComparison.Ordinal) ? call.ModelId["cloud:".Length..] : call.ModelId,
                call.FirstSentAt.LocalDateTime, call.LocalId is null ? null : StampOf(call.LocalId).Name, call.CapSeconds));
        var reply = await _rt.ChatReplyAsync(instruction, turn).ConfigureAwait(false);
        var stamp = reply.ByProgram ? new AnswerStamp("program", string.Empty, false)
            : reply.ServedBy is "standby" ? new AnswerStamp("none", string.Empty, false)
            : reply.ServedBy is { } id ? StampOf(id) with { FellBack = reply.FellBack }
            : null;
        if (reply.StudyPlan is { } answer)
        {
            var plan = answer.Outcome == PlanOutcome.Status && answer.ProposalId is null ? null : SnapshotOf(answer);
            return new AssistantReply(reply.Answer.Trim(), reply.Notes, plan, answer.OfferPlan) { ClashLine = reply.ClashLine, Cards = reply.Cards, ChoiceIds = ChoiceIdsOf(reply), Stamp = stamp, Route = RouteOf(reply.Route), Sources = SourcesOf(reply), Unconfirmed = UnconfirmedOf(reply), Choices = reply.Choices, TranslateTo = reply.TranslateTo, AnsweredBy = reply.ServedBy, Chip = ChipOf(reply) };
        }

        // [C09] the panel calls this overload: the chip goes along (an empty answer with a chip still shows it, under the panel's own line)
        if (string.IsNullOrWhiteSpace(reply.Answer) && reply.Notes.Count == 0 && reply.Chip is null) return null;
        return new AssistantReply(reply.Answer.Trim(), reply.Notes) { ClashLine = reply.ClashLine, Cards = reply.Cards, ChoiceIds = ChoiceIdsOf(reply), Stamp = stamp, Route = RouteOf(reply.Route), Sources = SourcesOf(reply), Unconfirmed = UnconfirmedOf(reply), Choices = reply.Choices, TranslateTo = reply.TranslateTo, AnsweredBy = reply.ServedBy, Chip = ChipOf(reply) };
    }

    /// <summary>A provider Id as the stamp writes it: built-in · Qwen2.5 1.5B, Ollama · qwen2.5:3b, cloud · model.</summary>
    private AnswerStamp StampOf(string providerId)
    {
        if (providerId.StartsWith("builtin:", StringComparison.Ordinal))
        {
            var file = providerId["builtin:".Length..] + ".gguf";
            return new AnswerStamp("builtin", LocalModelCatalog.ByFileName(file)?.Name ?? providerId["builtin:".Length..], false);
        }

        if (providerId.StartsWith("ollama:", StringComparison.Ordinal))
            return new AnswerStamp(_rt.LocalModels.OllamaIsLocal ? "ollama" : "elsewhere", providerId["ollama:".Length..], false);
        if (providerId.StartsWith("cloud:", StringComparison.Ordinal)) return new AnswerStamp("cloud", providerId["cloud:".Length..], false);
        return new AnswerStamp("other", providerId, false);
    }

    private static ModelRole RoleOf(string role) => role switch
    {
        "embedding" => ModelRole.Embedding,
        "speech" => ModelRole.SpeechToText,
        "vision" => ModelRole.Vision,
        _ => ModelRole.Reasoning,
    };

    private static string RoleName(ModelRole role) => role switch
    {
        ModelRole.Embedding => "embedding",
        ModelRole.SpeechToText => "speech",
        ModelRole.Vision => "vision",
        _ => "reasoning",
    };

    private static string EngineName(ModelEngine engine) => engine switch
    {
        ModelEngine.BuiltIn => "builtin",
        ModelEngine.Ollama => "ollama",
        ModelEngine.OllamaElsewhere => "elsewhere",
        ModelEngine.Cloud => "cloud",
        ModelEngine.WindowsSpeech => "windows",
        ModelEngine.LocalSpeech => "whisper",
        _ => "none",
    };

    private static string StateName(ModelState state) => state switch
    {
        ModelState.Ready => "ready",
        ModelState.NotRunning => "not-running",
        ModelState.NotInstalled => "not-installed",
        ModelState.NotConfigured => "not-configured",
        ModelState.Untested => "untested",
        ModelState.NotLocal => "not-local",
        _ => "failed",
    };

    private ModelRoleRow Row(ModelRoleStatus s) => new(RoleName(s.Role), s.SelectedKey, EngineName(s.Engine), s.Name, StateName(s.State),
        s.Basis, s.BasisAt?.LocalDateTime, s.Detail,
        s.Options.Select(o => new ModelChoice(o.Key, EngineName(o.Engine), o.Name, o.Enabled, o.DisabledWhy)).ToList(),
        s.NextInLine.Select(id => StampText(StampOf(id))).ToList(),
        s.AnsweringInstead is { } instead ? StampText(StampOf(instead)) : null, s.Borrowed, s.InUse,
        s.Install is { } offer ? new ModelInstallOffer(offer.Key, offer.Name, offer.SizeGb, offer.SourceHost, offer.Via) { Reason = offer.Reason } : null,
        s.Cloud is { } c
            ? new ModelCloudLine(c.Configured, c.Enabled, c.Model, c.Host, StateName(c.State), c.Evidence?.Kind ?? "none", c.Evidence?.At.LocalDateTime,
                c.Evidence is { Ok: false } e ? e.Detail : c.Evidence is { } ok ? (ok.ElapsedMs / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : string.Empty,
                c.RestSeconds)
            : null,
        s.Notice);

    /// <summary>"built-in · Qwen2.5 1.5B" for the chain line; the UI words the engine.</summary>
    private static string StampText(AnswerStamp stamp) => stamp.Engine switch
    {
        "builtin" => PromptLanguage.L("内置 · ", "Built-in · ") + stamp.Name,
        "ollama" => "Ollama · " + stamp.Name,
        "cloud" => PromptLanguage.L("云端 · ", "Cloud · ") + stamp.Name,
        _ => stamp.Name,
    };
}
