namespace CogniCustos.Ui.ViewModels;

// The roles table and the answer stamp as the interface sees them (design 04, 6.4). The names differ from Core's on purpose:
// the bridge sees both namespaces.

public sealed record ModelChoice(string Key, string Engine, string Name, bool Enabled, string? DisabledWhy, string Host = "");

public sealed record ModelInstallOffer(string Key, string Name, double SizeGb, string SourceHost, string Via)
{
    /// <summary>"thinking": only a thinking vision model is installed (user test 12-06, #18).</summary>
    public string? Reason { get; init; }
}

/// <param name="State">ready, not-running, not-installed, not-configured, untested, failed.</param>
public sealed record ModelCloudLine(bool Configured, bool Enabled, string Model, string Host, string State,
    string Basis, DateTime? BasisAt, string Detail, int RestSeconds);

/// <param name="Role">reasoning, embedding, speech, vision.</param>
/// <param name="Engine">builtin, ollama, elsewhere, cloud, windows, none.</param>
/// <param name="State">ready, not-running, not-installed, not-configured, untested, failed.</param>
/// <param name="Basis">file, bundled, tags, speech, tested, answered, elsewhere, none.</param>
public sealed record ModelRoleRow(string Role, string SelectedKey, string Engine, string Name, string State,
    string Basis, DateTime? BasisAt, string Detail, IReadOnlyList<ModelChoice> Choices, IReadOnlyList<string> NextInLine,
    string? AnsweringInstead, bool Borrowed, bool InUse, ModelInstallOffer? Install, ModelCloudLine? Cloud, string? Notice = null);

public sealed record ModelTestResult(bool Ok, long ElapsedMs, string Message);

/// <summary>Who really answered (design 04, T5).</summary>
/// <param name="Engine">builtin, ollama, elsewhere, cloud, program, none, other.</param>
public sealed record AnswerStamp(string Engine, string Name, bool FellBack);

/// <summary>A cloud request of this question is on its way (W4).</summary>
public sealed record CloudWait(string Model, DateTime FirstSentAt, string? LocalName, int CapSeconds);

/// <summary>What the assistant panel hands a question: where to report a cloud wait, and how to switch to the local model.</summary>
public sealed class AskProgress
{
    /// <summary>May be called on any thread.</summary>
    public Action<CloudWait?>? OnCloudWait { get; init; }

    /// <summary>Filled in by the data source at the start of the question; true when a cloud request was stopped.</summary>
    public Func<bool>? SwitchToLocal { get; set; }
}
